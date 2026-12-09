using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace MyDashboard.ServeursApp
{
    /// <summary>Déplacer un serveur vers un autre disque, ou le dupliquer.</summary>
    public static class Mover
    {
        public const string OldSuffix = " (ancien emplacement)";

        /// <summary>Taille d'un dossier (fichiers illisibles ignorés).</summary>
        public static long Size(string dir)
        {
            long n = 0;
            try { foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)) try { n += new FileInfo(f).Length; } catch { } } catch { }
            return n;
        }

        /// <summary>
        /// Copie un dossier entier. skip(chemin relatif) = true pour laisser un fichier ou un dossier.
        /// Chaque fichier est relu (taille) après copie. Renvoie null, ou la liste des problèmes.
        /// </summary>
        public static string CopyTree(string src, string dst, Func<string, bool> skip, Action<string, double> progress, Func<bool> cancel)
        {
            src = Path.GetFullPath(src).TrimEnd('\\');
            var files = new List<string>();
            try { files = Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories).ToList(); }
            catch (Exception ex) { return "lecture du dossier impossible : " + ex.Message; }
            long total = 0;
            var sizes = new Dictionary<string, long>();
            foreach (var f in files) { long l = 0; try { l = new FileInfo(f).Length; } catch { } sizes[f] = l; total += l; }
            long done = 0;
            var bad = new List<string>();
            Directory.CreateDirectory(dst);
            foreach (var d in Directory.EnumerateDirectories(src, "*", SearchOption.AllDirectories))
            {
                string rel = d.Substring(src.Length + 1);
                if (skip != null && skip(rel)) continue;
                Directory.CreateDirectory(Path.Combine(dst, rel));
            }
            var buf = new byte[1 << 20];
            foreach (var f in files)
            {
                if (cancel != null && cancel()) return "annulé";
                string rel = f.Substring(src.Length + 1);
                if (skip != null && skip(rel)) { done += sizes[f]; continue; }
                string to = Path.Combine(dst, rel);
                bool ok = false; string why = null;
                for (int essai = 0; essai < 3 && !ok; essai++)
                {
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        long copied = 0;
                        using (var a = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        using (var b = new FileStream(to, FileMode.Create, FileAccess.Write))
                        {
                            int n;
                            while ((n = a.Read(buf, 0, buf.Length)) > 0)
                            {
                                b.Write(buf, 0, n); copied += n;
                                if (progress != null && total > 0) progress(rel, Math.Min(99.9, (done + copied) * 100.0 / total));
                            }
                        }
                        try { File.SetLastWriteTimeUtc(to, File.GetLastWriteTimeUtc(f)); } catch { }
                        ok = new FileInfo(to).Length == new FileInfo(f).Length;
                        if (!ok) why = "taille différente après copie";
                    }
                    catch (Exception ex) { why = ex.Message; System.Threading.Thread.Sleep(300); }
                }
                if (!ok) bad.Add(rel + " (" + why + ")");
                done += sizes[f];
                if (progress != null && total > 0) progress(rel, Math.Min(99.9, done * 100.0 / total));
            }
            if (bad.Count == 0) return null;
            return bad.Count + " fichier(s) pas copié(s) : " + string.Join(" ; ", bad.Take(5)) + (bad.Count > 5 ? "…" : "");
        }

        static bool Same(string a, string b) { return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
        static bool Under(string child, string parent) { return Path.GetFullPath(child).TrimEnd('\\').StartsWith(Path.GetFullPath(parent).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }
        public static string Drive(string path) { try { return Path.GetPathRoot(Path.GetFullPath(path)).TrimEnd('\\').ToUpperInvariant(); } catch { return ""; } }

        /// <summary>
        /// Déplace le dossier du serveur (et, si demandé, ses sauvegardes et ses mondes) dans newParent.
        /// L'ancien dossier n'est pas effacé : il est renommé « … (ancien emplacement) », à mettre à la corbeille ensuite.
        /// Serveur arrêté. Bloquant. Renvoie null ou le problème.
        /// </summary>
        public static string Move(ServerEntry e, string newParent, bool withBackups, Action<string, double> progress, Func<bool> cancel)
        {
            var r = Servers.Rt(e.Id);
            if (Servers.Alive(e).Count > 0) return "arrête d'abord le serveur";
            if (r.State == ServerState.Installing) return "une installation est en cours";
            if (string.IsNullOrWhiteSpace(newParent) || !Path.IsPathRooted(newParent)) return "choisis un dossier complet";
            string oldDir = Path.GetFullPath(e.Dir).TrimEnd('\\');
            string newDir = Path.Combine(Path.GetFullPath(newParent), Path.GetFileName(oldDir));
            if (Same(oldDir, newDir)) return "le serveur est déjà dans ce dossier";
            if (Under(newDir, oldDir)) return "impossible de le ranger dans son propre dossier";
            if (Directory.Exists(newDir) && Directory.EnumerateFileSystemEntries(newDir).Any()) return "il existe déjà un dossier « " + Path.GetFileName(newDir) + " » non vide à cet endroit";
            if (!Directory.Exists(oldDir)) return "le dossier du serveur est introuvable (" + oldDir + ")";
            string oldBk = Maintenance.BackupDir(e), oldWorlds = Worlds.Dir(e);
            long need = Size(oldDir) + (withBackups ? Size(oldBk) + Size(oldWorlds) : 0);
            long free = Servers.FreeBytes(newParent);
            if (free >= 0 && free < need + (200L << 20)) return "pas assez de place : il faut " + Servers.Gb(need) + ", il reste " + Servers.Gb(free);

            r.Maintaining = true;
            try
            {
                string tmp = newDir + ".copie-en-cours";
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                string err = CopyTree(oldDir, tmp, null, (f, p) => { if (progress != null) progress("Copie du serveur : " + f, withBackups ? p * 0.8 : p); }, cancel);
                if (err != null) { TryDelete(tmp); return err == "annulé" ? "déplacement annulé (rien n'a changé)" : "copie incomplète, rien n'a changé : " + err; }
                Directory.Move(tmp, newDir);

                string newRoot = Path.GetFullPath(newParent);
                if (withBackups)
                {
                    foreach (var pair in new[] { new[] { oldBk, Path.Combine(newRoot, "sauvegardes", e.Id) }, new[] { oldWorlds, Path.Combine(newRoot, "mondes", e.Id) } })
                    {
                        if (!Directory.Exists(pair[0]) || Same(pair[0], pair[1])) continue;
                        err = CopyTree(pair[0], pair[1], null, (f, p) => { if (progress != null) progress("Copie des sauvegardes : " + f, 80 + p * 0.2); }, cancel);
                        if (err != null) return "le serveur est copié, mais pas toutes ses sauvegardes (" + err + ") : il reste à l'ancien endroit, rien n'a changé. Le dossier copié est " + newDir;
                    }
                }

                // l'ancien dossier est gardé, renommé : Scotty le met à la corbeille quand il veut
                string kept = oldDir + OldSuffix;
                int i = 2; while (Directory.Exists(kept)) kept = oldDir + " (ancien emplacement " + (i++) + ")";
                try { Directory.Move(oldDir, kept); } catch { kept = oldDir; }
                lock (Servers.Gate)
                {
                    e.Dir = newDir;
                    e.OldDirs = (e.OldDirs ?? new List<string>()).Where(Directory.Exists).ToList();
                    e.OldDirs.Add(kept);
                    if (withBackups)
                    {
                        e.BackupRoot = newRoot;
                        foreach (var old in new[] { oldBk, oldWorlds }) if (Directory.Exists(old)) e.OldDirs.Add(old);
                    }
                    e.FirewallDone = false;   // la règle du pare-feu pointe vers l'ancien chemin : redemandée au prochain démarrage
                    // plus aucun serveur sur l'ancien disque : les nouveaux iront à côté de celui-ci (SteamCMD y sera remis tout seul)
                    string oldDrive = Drive(oldDir);
                    if (!string.IsNullOrEmpty(Servers.Data.Root) && Drive(Servers.Data.Root) == oldDrive && !Servers.Data.Servers.Any(s => s != e && Drive(s.Dir) == oldDrive))
                        Servers.Data.Root = newRoot;
                }
                Servers.Save();
                if (progress != null) progress("Terminé", 100);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
            finally { r.Maintaining = false; }
        }

        static void TryDelete(string dir) { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { } }

        /// <summary>Met à la corbeille les anciens dossiers laissés par un déplacement. Renvoie null ou le problème.</summary>
        public static string RecycleOld(ServerEntry e)
        {
            var errs = new List<string>();
            foreach (var d in (e.OldDirs ?? new List<string>()).ToList())
            {
                if (!Directory.Exists(d)) continue;
                var full = Path.GetFullPath(d).TrimEnd('\\');
                if (full.Length <= 3 || Same(full, e.Dir) || Under(e.Dir, full)) continue;   // jamais le dossier actuel ni la racine
                try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(full, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
                catch (Exception ex) { errs.Add(Path.GetFileName(full) + " : " + ex.Message); }
            }
            lock (Servers.Gate) e.OldDirs = (e.OldDirs ?? new List<string>()).Where(Directory.Exists).ToList();
            Servers.Save();
            return errs.Count == 0 ? null : string.Join(" ; ", errs);
        }

        // ================================================================== dupliquer

        /// <summary>Le dossier ou le fichier fait-il partie du monde (SaveDirs relatifs) ?</summary>
        public static bool IsWorld(GameDef g, string rel)
        {
            var dirs = g.WorldDirs ?? g.SaveDirs;
            if (dirs == null) return false;
            foreach (var s in dirs)
            {
                if (s.Contains("%") || Path.IsPathRooted(s)) continue;
                if (rel.Equals(s, StringComparison.OrdinalIgnoreCase) || rel.StartsWith(s.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>
        /// Copie un serveur (mêmes réglages, mods) dans un nouveau dossier, avec ou sans son monde. Ports, mots de passe de console
        /// et identifiant neufs. Bloquant. Renvoie le nouveau serveur, ou null avec err.
        /// </summary>
        public static ServerEntry Duplicate(ServerEntry e, string name, string newDir, bool withWorld, Action<string, double> progress, Func<bool> cancel, out string err)
        {
            err = null;
            var g = Catalog.Get(e.Game);
            if (Servers.Alive(e).Count > 0 && withWorld) { err = "arrête d'abord le serveur pour copier son monde"; return null; }
            newDir = Path.GetFullPath(newDir).TrimEnd('\\');
            if (Directory.Exists(newDir) && Directory.EnumerateFileSystemEntries(newDir).Any()) { err = "ce dossier existe déjà et n'est pas vide"; return null; }
            if (Under(newDir, e.Dir) || Same(newDir, e.Dir)) { err = "choisis un dossier en dehors du serveur d'origine"; return null; }
            long need = Size(e.Dir);
            long free = Servers.FreeBytes(Path.GetDirectoryName(newDir));
            if (free >= 0 && free < need + (200L << 20)) { err = "pas assez de place : il faut " + Servers.Gb(need) + ", il reste " + Servers.Gb(free); return null; }
            var logs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mydashboard.log", "mydashboard.precedent.log", "mydashboard-console.log", "mydashboard-console.precedent.log" };
            string tmp = newDir + ".copie-en-cours";
            try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
            err = CopyTree(e.Dir, tmp, rel => logs.Contains(rel) || (!withWorld && IsWorld(g, rel)), progress, cancel);
            if (err != null) { TryDelete(tmp); return null; }
            try { Directory.Move(tmp, newDir); } catch (Exception ex) { err = ex.Message; return null; }

            var js = new JavaScriptSerializer();
            var c = js.Deserialize<ServerEntry>(js.Serialize(e));
            var fresh = Servers.Create(g, Catalog.Clean(name), newDir, e.Password, e.MaxPlayers, e.World, e.Branch, e.Token);
            lock (Servers.Gate)
            {
                fresh.Options = c.Options ?? new Dictionary<string, string>();
                fresh.Extra = c.Extra; fresh.RamGo = c.RamGo; fresh.AutoRestart = c.AutoRestart;
                fresh.BackupHours = c.BackupHours; fresh.BackupKeep = c.BackupKeep; fresh.BackupOnStop = c.BackupOnStop;
                fresh.UpdateOnRestart = c.UpdateOnRestart; fresh.ModLoader = c.ModLoader; fresh.ModsReapply = c.ModsReapply;
                fresh.Installed = true; fresh.Build = c.Build; fresh.Whitelist = c.Whitelist; fresh.Allowed = c.Allowed ?? new List<AllowEntry>();
                fresh.Worlds = new List<WorldSlot>(); fresh.CurrentWorld = null;   // les autres mondes rangés restent au serveur d'origine
            }
            Servers.Save();
            return fresh;
        }
    }
}
