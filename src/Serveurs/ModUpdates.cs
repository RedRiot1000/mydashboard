using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MyDashboard.ServeursApp
{
    /// <summary>Un mod qui a une version plus récente.</summary>
    public class ModUpdate
    {
        public string Kind;      // ts (Thunderstore) ou umod
        public string Key;       // dossier « Auteur-Mod » ou nom du plugin
        public string Display, Have, Latest;
        public string Owner, Name;
        public ModHit Hit;       // uMod
        public string Line { get { return Display + "|" + Have + "|" + Latest; } }
    }

    /// <summary>Mises à jour des mods : vérifier, appliquer (en gardant l'ancienne version), revenir en arrière si le serveur ne démarre plus.</summary>
    public static class ModUpdates
    {
        /// <summary>Jeux dont MyDashboard sait mettre les mods à jour.</summary>
        public static bool Supported(string game) { return game == "valheim" || game == "vrising" || game == "rust"; }

        /// <summary>Mise à jour faite juste avant un démarrage : dossier de la copie de l'ancienne version, en attendant que le serveur soit en ligne.</summary>
        static readonly Dictionary<string, KeyValuePair<string, List<ModUpdate>>> justDone = new Dictionary<string, KeyValuePair<string, List<ModUpdate>>>();

        public static string BackupRoot(ServerEntry e) { return Path.Combine(Maintenance.BackupDir(e), "mods-avant-maj"); }

        // ------------------------------------------------------------------ versions

        /// <summary>« 1.10.2 » est-elle plus récente que « 1.9 » ? (morceaux numériques comparés un à un)</summary>
        public static bool Newer(string latest, string have)
        {
            if (string.IsNullOrEmpty(latest)) return false;
            if (string.IsNullOrEmpty(have)) return false;
            var a = Regex.Matches(latest, @"\d+").Cast<Match>().Select(m => long.Parse(m.Value.Length > 15 ? m.Value.Substring(0, 15) : m.Value)).ToList();
            var b = Regex.Matches(have, @"\d+").Cast<Match>().Select(m => long.Parse(m.Value.Length > 15 ? m.Value.Substring(0, 15) : m.Value)).ToList();
            for (int i = 0; i < Math.Max(a.Count, b.Count); i++)
            {
                long x = i < a.Count ? a[i] : 0, y = i < b.Count ? b[i] : 0;
                if (x != y) return x > y;
            }
            return false;
        }

        /// <summary>Version d'un plugin Oxide : [Info("Titre", "Auteur", "1.2.3")].</summary>
        public static string UmodVersion(string code)
        {
            var m = Regex.Match(code ?? "", @"\[\s*Info\s*\(\s*""[^""]*""\s*,\s*""[^""]*""\s*,\s*""?([0-9][0-9A-Za-z.\-]*)""?");
            return m.Success ? m.Groups[1].Value : null;
        }

        static bool Blocked(ServerEntry e, string display, string version)
        {
            return e.ModsBlocked != null && e.ModsBlocked.Contains(display + "|" + version);
        }

        // ------------------------------------------------------------------ vérifier (réseau)

        /// <summary>Cherche les mises à jour des mods actifs. Ne télécharge que les infos des paquets.</summary>
        public static List<ModUpdate> Check(ServerEntry e, Action<string> log)
        {
            var res = new List<ModUpdate>();
            if (!Supported(e.Game)) return res;
            foreach (var m in Mods.List(e).Where(x => x.Enabled))
            {
                try
                {
                    if (e.Game == "rust")
                    {
                        if (m.IsDir || !m.Name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) continue;
                        string name = Path.GetFileNameWithoutExtension(m.Name);
                        string have = UmodVersion(File.ReadAllText(m.Path));
                        if (have == null) continue;
                        if (log != null) log("uMod : " + name + "…");
                        var hit = Mods.SearchUmod(name).FirstOrDefault(h => string.Equals(h.Name, name, StringComparison.OrdinalIgnoreCase));
                        if (hit == null || !Newer(hit.Version, have) || Blocked(e, name, hit.Version)) continue;
                        res.Add(new ModUpdate { Kind = "umod", Key = name, Display = name, Have = have, Latest = hit.Version, Hit = hit });
                    }
                    else
                    {
                        string owner, name;
                        if (!m.IsDir || m.Version == null || !Mods.ParsePackage(m.Name, out owner, out name)) continue;
                        if (log != null) log("Thunderstore : " + m.Name + "…");
                        var info = Mods.PackageInfo(owner, name);
                        object v; string latest = info.TryGetValue("version_number", out v) ? Convert.ToString(v) : null;
                        if (!Newer(latest, m.Version) || Blocked(e, m.Display, latest)) continue;
                        res.Add(new ModUpdate { Kind = "ts", Key = m.Name, Display = m.Display, Have = m.Version, Latest = latest, Owner = owner, Name = name });
                    }
                }
                catch (Exception ex) { if (log != null) log(m.Display + " : " + ex.Message); }
            }
            lock (Servers.Gate)
            {
                e.ModsChecked = DateTime.Now;
                e.ModsPending = res.Select(u => u.Line).ToList();
            }
            Servers.Save();
            return res;
        }

        // ------------------------------------------------------------------ copie de l'ancienne version

        static string ModPath(ServerEntry e, ModUpdate u)
        {
            var dir = Mods.Folder(e);
            return u.Kind == "umod" ? Path.Combine(dir, u.Key + ".cs") : Path.Combine(dir, u.Key);
        }

        /// <summary>Copie les mods qui vont changer dans un dossier daté ; renvoie ce dossier.</summary>
        public static string Backup(ServerEntry e, List<ModUpdate> list)
        {
            string root = Path.Combine(BackupRoot(e), DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
            Directory.CreateDirectory(root);
            foreach (var u in list)
            {
                string p = ModPath(e, u);
                if (Directory.Exists(p)) CopyDir(p, Path.Combine(root, Path.GetFileName(p)));
                else if (File.Exists(p)) File.Copy(p, Path.Combine(root, Path.GetFileName(p)), true);
            }
            // on garde les 5 dernières copies
            try
            {
                foreach (var old in Directory.GetDirectories(BackupRoot(e)).OrderByDescending(x => x, StringComparer.Ordinal).Skip(5))
                    Directory.Delete(old, true);
            }
            catch { }
            return root;
        }

        /// <summary>Remet les mods copiés à leur place (l'ancienne version remplace la nouvelle).</summary>
        public static void Restore(ServerEntry e, string backup, List<ModUpdate> list)
        {
            foreach (var u in list)
            {
                string p = ModPath(e, u);
                string src = Path.Combine(backup, Path.GetFileName(p));
                if (Directory.Exists(src))
                {
                    if (Directory.Exists(p)) Directory.Delete(p, true);
                    CopyDir(src, p);
                }
                else if (File.Exists(src)) File.Copy(src, p, true);
            }
        }

        static void CopyDir(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
            foreach (var d in Directory.GetDirectories(from)) CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
        }

        // ------------------------------------------------------------------ appliquer

        /// <summary>Met à jour la liste (serveur arrêté). Renvoie les erreurs (vide = tout est passé) ; backup = dossier de la copie.</summary>
        public static List<string> Apply(ServerEntry e, List<ModUpdate> list, Action<string> log, out string backup)
        {
            var errs = new List<string>();
            backup = null;
            if (list.Count == 0) return errs;
            backup = Backup(e, list);
            foreach (var u in list)
            {
                if (log != null) log(u.Display + " : " + u.Have + " → " + u.Latest + "…");
                string err;
                try { err = u.Kind == "umod" ? Mods.InstallUmod(e, u.Hit) : Mods.InstallThunderstore(e, u.Owner, u.Name, log ?? (s => { })); }
                catch (Exception ex) { err = ex.Message; }
                if (err != null)
                {
                    errs.Add(u.Display + " : " + err);
                    try { Restore(e, backup, new List<ModUpdate> { u }); } catch { }
                }
            }
            lock (Servers.Gate)
            {
                var done = list.Where(u => !errs.Any(x => x.StartsWith(u.Display + " : ", StringComparison.Ordinal))).Select(u => u.Line).ToList();
                if (e.ModsPending != null) e.ModsPending.RemoveAll(done.Contains);
            }
            Servers.Save();
            return errs;
        }

        /// <summary>Juste avant le démarrage : si la mise à jour automatique est allumée, vérifier et appliquer.</summary>
        public static void BeforeStart(ServerEntry e)
        {
            if (!e.ModsAuto || !Supported(e.Game)) return;
            var r = Servers.Rt(e.Id);
            try
            {
                var list = Check(e, null);
                if (list.Count == 0) return;
                string backup;
                var errs = Apply(e, list, null, out backup);
                var ok = list.Where(u => !errs.Any(x => x.StartsWith(u.Display + " : ", StringComparison.Ordinal))).ToList();
                if (ok.Count > 0) lock (justDone) justDone[e.Id] = new KeyValuePair<string, List<ModUpdate>>(backup, ok);
                r.Message = (ok.Count > 0 ? "Mods mis à jour avant le démarrage : " + string.Join(", ", ok.Select(u => u.Display + " " + u.Latest)) + "." : "")
                    + (errs.Count > 0 ? " Pas mis à jour : " + string.Join(" ; ", errs) + "." : "");
                r.MessageBad = errs.Count > 0;
            }
            catch (Exception ex) { r.Message = "Vérification des mods impossible : " + ex.Message; r.MessageBad = true; }
        }

        /// <summary>Le serveur est en ligne : les mods mis à jour marchent, on oublie la copie.</summary>
        public static void Confirm(ServerEntry e)
        {
            lock (justDone) justDone.Remove(e.Id);
        }

        /// <summary>Le serveur s'est fermé pendant le démarrage juste après une mise à jour des mods : on remet les anciennes versions. Vrai si c'est fait.</summary>
        public static bool Rollback(ServerEntry e)
        {
            KeyValuePair<string, List<ModUpdate>> j;
            lock (justDone)
            {
                if (!justDone.TryGetValue(e.Id, out j)) return false;
                justDone.Remove(e.Id);
            }
            try
            {
                Restore(e, j.Key, j.Value);
                lock (Servers.Gate)
                {
                    if (e.ModsBlocked == null) e.ModsBlocked = new List<string>();
                    foreach (var u in j.Value) if (!e.ModsBlocked.Contains(u.Display + "|" + u.Latest)) e.ModsBlocked.Add(u.Display + "|" + u.Latest);
                }
                Servers.Save();
                Servers.Warn(e.Name + " : mods remis comme avant", "Le serveur ne démarrait plus après la mise à jour de " + string.Join(", ", j.Value.Select(u => u.Display + " " + u.Latest))
                    + ". Les anciennes versions sont remises et ces versions-là ne seront plus proposées.");
                return true;
            }
            catch (Exception ex)
            {
                Servers.Warn(e.Name + " : retour en arrière des mods raté", ex.Message + " — la copie est dans " + j.Key);
                return false;
            }
        }

        /// <summary>Pour les tests : retient une mise à jour faite comme si le serveur allait démarrer.</summary>
        public static void Remember(ServerEntry e, string backup, List<ModUpdate> list)
        {
            lock (justDone) justDone[e.Id] = new KeyValuePair<string, List<ModUpdate>>(backup, list);
        }
    }
}
