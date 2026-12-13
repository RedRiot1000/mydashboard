using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;

namespace MyDashboard.ServeursApp
{
    /// <summary>Une sauvegarde (zip) d'un serveur.</summary>
    public class BackupInfo
    {
        public string Path, Label;
        public DateTime When;
        public long Size;
    }

    /// <summary>Entretien : sauvegardes du monde, restauration, redémarrage quotidien avec mise à jour.</summary>
    public static class Maintenance
    {
        public const string Manifest = "mydashboard-sauvegarde.txt";

        public static string BackupDir(ServerEntry e)
        {
            return Path.Combine(RootOf(e), "sauvegardes", e.Id);
        }

        /// <summary>Où ranger sauvegardes et mondes : la racine commune, ou celle choisie au déplacement du serveur.</summary>
        public static string RootOf(ServerEntry e)
        {
            if (!string.IsNullOrEmpty(e.BackupRoot)) return e.BackupRoot;
            return string.IsNullOrEmpty(Servers.Data.Root) ? Servers.DefaultRoot() : Servers.Data.Root;
        }

        /// <summary>Une cible lue dans un zip de sauvegarde est-elle légitime ? Oui si c'est un emplacement du jeu
        /// (SaveDirs / WorldDirs), ou un chemin relatif qui reste dans le dossier du serveur.</summary>
        public static bool TargetAllowed(ServerEntry e, string spec)
        {
            if (string.IsNullOrEmpty(spec)) return false;
            var g = Catalog.Get(e.Game);
            if (g != null)
            {
                foreach (var list in new[] { g.SaveDirs, g.WorldDirs })
                    if (list != null && list.Any(x => string.Equals(x, spec, StringComparison.OrdinalIgnoreCase))) return true;
            }
            if (spec.Contains("%") || System.IO.Path.IsPathRooted(spec)) return false;
            try
            {
                string root = System.IO.Path.GetFullPath(e.Dir).TrimEnd('\\') + "\\";
                string full = System.IO.Path.GetFullPath(System.IO.Path.Combine(e.Dir, spec)).TrimEnd('\\') + "\\";
                return full.Length > root.Length && full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        static string Expand(ServerEntry e, string spec)
        {
            var s = Environment.ExpandEnvironmentVariables(spec);
            return Path.IsPathRooted(s) ? s : Path.Combine(e.Dir, s);
        }

        // ================================================================== sauvegarde

        /// <summary>
        /// Zippe ce qui fait le monde du serveur. S'il tourne, on lui demande d'abord de sauvegarder (si le jeu le permet).
        /// Renvoie null si tout va bien, sinon le problème. Bloquant.
        /// </summary>
        public static string Backup(ServerEntry e, string label)
        {
            var g = Catalog.Get(e.Game);
            var r = Servers.Rt(e.Id);
            if (g.SaveDirs == null || g.SaveDirs.Length == 0) return "rien à sauvegarder pour ce jeu";
            lock (r)
            {
                if (r.Backing) return "une sauvegarde est déjà en cours";
                r.Backing = true;
            }
            try
            {
                if (r.Pids.Count > 0 && g.SaveCommand != null && g.Rcon != RconKind.None)
                {
                    try { RemoteConsole.Send(g.Rcon, e.RconPort, e.RconPassword, g.SaveCommand); Thread.Sleep(g.SaveWaitSeconds * 1000); } catch { }
                }
                string dir = BackupDir(e);
                Directory.CreateDirectory(dir);
                string name = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + "_" + label + ".zip";
                string path = Path.Combine(dir, name);
                string tmp = path + ".part";
                int files, skipped;
                ZipWorld(e, tmp, out files, out skipped);
                if (files == 0) { File.Delete(tmp); return "le serveur n'a encore rien sauvegardé (lance-le une première fois)"; }
                File.Move(tmp, path);
                e.LastBackup = DateTime.Now; Servers.Save();
                Prune(e);
                return skipped > 0 ? "sauvegarde faite, mais " + skipped + " fichier(s) bloqué(s) par le serveur n'y sont pas" : null;
            }
            catch (Exception ex) { return ex.Message; }
            finally { r.Backing = false; }
        }

        /// <summary>Zippe le monde du serveur (SaveDirs) avec son manifeste. Ne demande pas au serveur de sauvegarder.</summary>
        public static void ZipWorld(ServerEntry e, string path, out int files, out int skipped, string[] specs = null)
        {
            var g = Catalog.Get(e.Game);
            var sd = specs ?? g.SaveDirs;
            files = 0; skipped = 0;
            var man = new StringBuilder();
            man.AppendLine("MyDashboard " + AppInfo.Version + " · " + g.Name + " · " + e.Name + " · " + DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss"));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            using (var fs = new FileStream(path, FileMode.Create))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                for (int i = 0; i < sd.Length; i++)
                {
                    string src = Expand(e, sd[i]);
                    if (File.Exists(src))
                    {
                        man.AppendLine(i + "|fichier|" + sd[i]);
                        if (AddFile(zip, src, i + "/" + System.IO.Path.GetFileName(src))) files++; else skipped++;
                    }
                    else if (Directory.Exists(src))
                    {
                        man.AppendLine(i + "|dossier|" + sd[i]);
                        foreach (var f in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
                        {
                            string rel = f.Substring(src.TrimEnd('\\').Length + 1).Replace('\\', '/');
                            if (AddFile(zip, f, i + "/" + rel)) files++; else skipped++;
                        }
                    }
                    else man.AppendLine(i + "|absent|" + sd[i]);
                }
                var me = zip.CreateEntry(Manifest);
                using (var w = new StreamWriter(me.Open(), new UTF8Encoding(false))) w.Write(man.ToString());
            }
        }

        /// <summary>Efface le monde actuel (SaveDirs) : dossiers vidés, fichiers retirés. Serveur arrêté.</summary>
        public static void ClearWorld(ServerEntry e, string[] specs = null)
        {
            var g = Catalog.Get(e.Game);
            foreach (var spec in specs ?? g.SaveDirs)
            {
                string t = Expand(e, spec);
                if (t.TrimEnd('\\').Length <= 3) continue;
                if (!t.StartsWith(System.IO.Path.GetFullPath(e.Dir).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) && !spec.Contains("%")) continue;
                if (Directory.Exists(t)) Directory.Delete(t, true);
                else if (File.Exists(t)) File.Delete(t);
            }
        }

        static bool AddFile(ZipArchive zip, string file, string entry)
        {
            try
            {
                using (var src = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var z = zip.CreateEntry(entry, CompressionLevel.Fastest);
                    z.LastWriteTime = File.GetLastWriteTime(file);
                    using (var dst = z.Open()) src.CopyTo(dst);
                }
                return true;
            }
            catch { return false; }
        }

        public static List<BackupInfo> List(ServerEntry e)
        {
            var l = new List<BackupInfo>();
            var dir = BackupDir(e);
            if (!Directory.Exists(dir)) return l;
            foreach (var f in Directory.GetFiles(dir, "*.zip"))
            {
                var n = Path.GetFileNameWithoutExtension(f);
                DateTime when;
                if (n.Length < 19 || !DateTime.TryParseExact(n.Substring(0, 19), "yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out when)) continue;
                l.Add(new BackupInfo { Path = f, When = when, Label = n.Length > 20 ? n.Substring(20) : "", Size = new FileInfo(f).Length });
            }
            return l.OrderByDescending(b => b.When).ToList();
        }

        public static string Size(long b)
        {
            if (b >= 1L << 30) return (b / (double)(1L << 30)).ToString("0.0") + " Go";
            if (b >= 1L << 20) return (b / (double)(1L << 20)).ToString("0.0") + " Mo";
            return Math.Max(1, b / 1024) + " Ko";
        }

        public static string LabelText(string label)
        {
            switch (label)
            {
                case "auto": return "automatique";
                case "arret": return "à l'arrêt";
                case "manuelle": return "à la main";
                case "avant-restauration": return "avant une restauration";
                case "quotidien": return "redémarrage quotidien";
                case "avant-wipe": return "avant un wipe";
                case "avant-changement": return "avant un changement de monde";
                default: return label;
            }
        }

        /// <summary>Garde les N plus récentes (celles d'avant une restauration comptent à part et sont gardées 3 fois).</summary>
        public static void Prune(ServerEntry e)
        {
            int keep = Math.Max(1, e.BackupKeep);
            var all = List(e);
            foreach (var b in all.Where(x => x.Label != "avant-restauration").Skip(keep)) TryDelete(b.Path);
            foreach (var b in all.Where(x => x.Label == "avant-restauration").Skip(3)) TryDelete(b.Path);
        }

        static void TryDelete(string path) { try { File.Delete(path); } catch { } }

        // ================================================================== restauration

        /// <summary>Remet le monde d'une sauvegarde (serveur arrêté). L'état actuel est d'abord sauvegardé. Bloquant.</summary>
        public static string Restore(ServerEntry e, string zipPath)
        {
            var g = Catalog.Get(e.Game);
            if (Servers.Alive(e).Count > 0) return "arrête d'abord le serveur";
            if (!File.Exists(zipPath)) return "sauvegarde introuvable";
            string safety = Backup(e, "avant-restauration");
            if (safety != null && !safety.StartsWith("le serveur n'a encore rien")) { if (!safety.StartsWith("sauvegarde faite")) return "sauvegarde de sécurité impossible : " + safety; }
            return Extract(e, zipPath);
        }

        /// <summary>Remet le contenu d'un zip de monde à sa place (les dossiers du zip sont d'abord vidés). Serveur arrêté.</summary>
        public static string Extract(ServerEntry e, string zipPath)
        {
            try
            {
                using (var zip = ZipFile.OpenRead(zipPath))
                {
                    var manEntry = zip.GetEntry(Manifest);
                    if (manEntry == null) return "ce zip n'est pas une sauvegarde de MyDashboard";
                    var lines = new StreamReader(manEntry.Open()).ReadToEnd().Split('\n').Skip(1).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                    // tout vérifier avant de toucher à quoi que ce soit : le zip peut venir de quelqu'un d'autre
                    foreach (var line in lines)
                    {
                        var parts = line.Split('|');
                        if (parts.Length < 3) continue;
                        if (parts[1] != "fichier" && parts[1] != "dossier" && parts[1] != "absent") return "sauvegarde illisible (ligne inconnue) : rien n'a été restauré";
                        if (!TargetAllowed(e, parts[2])) return "cette sauvegarde veut écrire ailleurs que dans ce serveur (« " + parts[2] + " ») : rien n'a été restauré";
                    }
                    foreach (var line in lines)
                    {
                        var parts = line.Split('|');
                        if (parts.Length < 3) continue;
                        string idx = parts[0], kind = parts[1], spec = parts[2];
                        string target = Expand(e, spec);
                        // garde-fou : la cible doit être le dossier de sauvegarde du jeu, jamais au-dessus
                        if (kind == "dossier")
                        {
                            if (target.TrimEnd('\\').Length <= 3) continue;
                            if (Directory.Exists(target)) Directory.Delete(target, true);
                            Directory.CreateDirectory(target);
                        }
                        foreach (var z in zip.Entries.Where(x => x.FullName.StartsWith(idx + "/") && x.Name.Length > 0))
                        {
                            string rel = z.FullName.Substring(idx.Length + 1).Replace('/', '\\');
                            string dest = kind == "fichier" ? target : Path.GetFullPath(Path.Combine(target, rel));
                            if (kind == "dossier" && !dest.StartsWith(Path.GetFullPath(target).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) continue;
                            Directory.CreateDirectory(Path.GetDirectoryName(dest));
                            z.ExtractToFile(dest, true);
                        }
                    }
                }
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        // ================================================================== programmation

        /// <summary>Heure du redémarrage quotidien dépassée aujourd'hui et pas encore faite ?</summary>
        public static bool RestartDue(string at, DateTime now, string lastDay)
        {
            TimeSpan t;
            if (string.IsNullOrEmpty(at) || !TimeSpan.TryParseExact(at, "hh\\:mm", CultureInfo.InvariantCulture, out t)) return false;
            if (lastDay == now.ToString("yyyy-MM-dd")) return false;
            var target = now.Date + t;
            return now >= target && now < target.AddMinutes(30);   // fenêtre de 30 min (PC en veille, etc.)
        }

        /// <summary>Minutes avant le redémarrage du jour (pour prévenir les joueurs), ou -1.</summary>
        public static double MinutesBefore(string at, DateTime now)
        {
            TimeSpan t;
            if (string.IsNullOrEmpty(at) || !TimeSpan.TryParseExact(at, "hh\\:mm", CultureInfo.InvariantCulture, out t)) return -1;
            var d = (now.Date + t - now).TotalMinutes;
            return d > 0 ? d : -1;
        }

        public static void Say(ServerEntry e, string message)
        {
            var g = Catalog.Get(e.Game);
            if (g.SayCommand == null || g.Rcon == RconKind.None) return;
            try { RemoteConsole.Send(g.Rcon, e.RconPort, e.RconPassword, g.SayCommand.Replace("{m_}", message.Replace(' ', '_')).Replace("{m}", message)); } catch { }
        }

        /// <summary>Appelé à chaque tour de surveillance (toutes les 2 s) pour un serveur qui tourne.</summary>
        public static void Tick(ServerEntry e, Runtime r)
        {
            if (r.State != ServerState.Online || r.Stopping || r.Backing || r.Maintaining) return;
            var now = DateTime.Now;
            // sauvegarde automatique
            if (e.BackupHours > 0)
            {
                var last = e.LastBackup ?? (r.Since ?? now);
                if ((now - last).TotalHours >= e.BackupHours)
                {
                    e.LastBackup = now;   // évite de relancer pendant qu'elle se fait
                    if (e.SayBackup && Care.CanSay(e) && r.Players != null && r.Players.Count > 0) Care.Say(e, "Sauvegarde du monde en cours, petit ralentissement possible.");
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        var err = Backup(e, "auto");
                        if (err != null) { r.Message = "Sauvegarde automatique : " + err; r.MessageBad = true; }
                    });
                }
            }
            // redémarrage quotidien : on prévient 5 min et 1 min avant
            double before = MinutesBefore(e.RestartAt, now);
            string today = now.ToString("yyyy-MM-dd");
            Care.DailyWarnings(e, before, today);
            if (RestartDue(e.RestartAt, now, e.LastDailyRestart))
            {
                e.LastDailyRestart = today; Servers.Save();
                r.Maintaining = true;
                ThreadPool.QueueUserWorkItem(_ => DailyRestart(e, r));
            }
        }

        static void DailyRestart(ServerEntry e, Runtime r)
        {
            try
            {
                Servers.Stop(e);   // sauvegarde à l'arrêt comprise si elle est demandée
                string upd = null;
                bool tried = e.UpdateOnRestart && Catalog.Get(e.Game).AppId > 0;
                if (tried) upd = Servers.Install(e, line => { });
                string err = Servers.StartAgain(e);
                r.Message = err == null ? "Redémarrage quotidien fait à " + DateTime.Now.ToString("HH:mm") + (tried ? (upd == null ? " (serveur à jour, version " + e.Build + ")" : " (mise à jour ratée : " + upd + ")") : "") + "."
                    : "Redémarrage quotidien : le serveur n'a pas pu repartir (" + err + ").";
                r.MessageBad = err != null || upd != null;
            }
            catch (Exception ex) { r.Message = "Redémarrage quotidien : " + ex.Message; r.MessageBad = true; }
            finally { r.Maintaining = false; }
        }
    }
}
