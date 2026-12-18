using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace MyDashboard
{
    /// <summary>Désinstaller MyDashboard : retire tout ce qu'il a mis sur le PC (données, lancement avec Windows, menu
    /// « Envoyer vers », pont du navigateur, fichiers temporaires, tâches planifiées, règles du pare-feu, copie protégée,
    /// l'exe lui-même) et, si on le demande, les fichiers à soi (clips, mods de Garage, PasseMain).
    /// La partie administrateur se fait d'abord (une fenêtre de Windows), le reste par une copie de MyDashboard lancée juste
    /// avant de quitter, qui attend qu'il soit fermé : rien n'est effacé s'il reste ouvert. Pas de script PowerShell :
    /// Defender prenait ce motif (script caché qui efface) pour un virus.</summary>
    public static class Uninstall
    {
        public const string AdminFlag = "--desinstaller-admin";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static readonly string[] RunNames = { "MyDashboard", "MyDashboard.Regie" };
        static readonly string[] TaskNames = { @"\MyDashboard\Capteurs", @"\MyDashboard\Trafic" };
        static readonly string[] RuleNames = { "MyDashboard - Coffre-fort (téléphone)", "MyDashboard - envoi vers le téléphone" };
        static readonly string[] BrowserKeys =
        {
            @"Software\Google\Chrome\NativeMessagingHosts", @"Software\BraveSoftware\Brave-Browser\NativeMessagingHosts",
            @"Software\Opera Software\NativeMessagingHosts", @"Software\Microsoft\Edge\NativeMessagingHosts", @"Software\Chromium\NativeMessagingHosts",
        };
        static readonly string[] TempPrefixes =
        {
            "mydashboard-", "md-conv-", "md-office-", "md-pilote-", "md-coffre-demo", "md-fichiers-test-", "md-carnet-test-",
            "md-tableau-test-", "regie-note-",
        };
        static readonly string[] TempNames = { "Colis", "PCaJour" };

        /// <summary>Où chercher. Les tests les déplacent dans un dossier d'essai.</summary>
        public class Roots
        {
            public string AppData, LocalAppData, Temp, Videos, Desktop, SendTo, Exe, RegRoot = "";
            public bool System = true;   // tâches, pare-feu, copie protégée, registre des navigateurs
            public static Roots Real()
            {
                return new Roots
                {
                    AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    Temp = Path.GetTempPath().TrimEnd('\\'),
                    Videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
                    Desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    SendTo = Environment.GetFolderPath(Environment.SpecialFolder.SendTo),
                    Exe = Updater.ExePath,
                };
            }
            public string[] All { get { return new[] { AppData, LocalAppData, Temp, Videos, Desktop, SendTo, string.IsNullOrEmpty(Exe) ? null : Path.GetDirectoryName(Exe) }.Where(x => !string.IsNullOrEmpty(x)).ToArray(); } }
        }

        public enum Kind { Path, RunValue, BrowserKey, Admin }

        public class Item
        {
            public string Group, Label, Target;
            public Kind Kind;
            public bool Personal, Checked = true;
            public long Bytes;
        }

        // ------------------------------------------------------------------ ce qu'il y a à retirer

        public static List<Item> Plan(Roots r)
        {
            var list = new List<Item>();
            Action<string, string, string, bool> path = (group, label, p, personal) =>
            {
                if (string.IsNullOrEmpty(p) || (!File.Exists(p) && !Directory.Exists(p))) return;
                list.Add(new Item { Group = group, Label = label, Target = p, Kind = Kind.Path, Personal = personal, Checked = !personal, Bytes = Size(p) });
            };

            path("Réglages et données", "Réglages, Coffre-fort, notes, Régie, historiques…", Path.Combine(r.AppData, "MyDashboard"), false);
            path("Réglages et données", "Données des outils, ffmpeg, aperçus…", Path.Combine(r.LocalAppData, "MyDashboard"), false);

            // lancement avec Windows
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(r.RegRoot + RunKey))
                    if (k != null)
                        foreach (var n in RunNames)
                            if (k.GetValue(n) != null) list.Add(new Item { Group = "Windows", Label = "Lancement avec Windows (" + n + ")", Target = n, Kind = Kind.RunValue });
            }
            catch { }

            // menu « Envoyer vers » de Colis
            var lnk = Path.Combine(r.SendTo ?? "", "Colis.lnk");
            if (!string.IsNullOrEmpty(r.SendTo) && File.Exists(lnk) && PointsToUs(lnk, r.Exe)) path("Windows", "Menu « Envoyer vers › Colis »", lnk, false);

            // pont du Coffre-fort avec le navigateur : seulement s'il pointe chez nous
            if (r.System)
                foreach (var bk in BrowserKeys)
                    try
                    {
                        using (var k = Registry.CurrentUser.OpenSubKey(bk + @"\com.coffrefort.host"))
                        {
                            var v = k == null ? null : k.GetValue("") as string;
                            if (!string.IsNullOrEmpty(v) && v.StartsWith(Path.Combine(r.AppData, "MyDashboard"), StringComparison.OrdinalIgnoreCase))
                                list.Add(new Item { Group = "Windows", Label = "Lien du Coffre-fort avec le navigateur", Target = bk + @"\com.coffrefort.host", Kind = Kind.BrowserKey });
                        }
                    }
                    catch { }

            // fichiers temporaires
            try
            {
                foreach (var e in Directory.EnumerateFileSystemEntries(r.Temp))
                {
                    var n = Path.GetFileName(e);
                    if (TempPrefixes.Any(pre => n.StartsWith(pre, StringComparison.OrdinalIgnoreCase)) || TempNames.Any(t => string.Equals(n, t, StringComparison.OrdinalIgnoreCase))
                        || n.StartsWith("MyDashboard", StringComparison.OrdinalIgnoreCase))
                        path("Fichiers temporaires", n, e, false);
                }
            }
            catch { }

            // partie administrateur
            if (r.System)
            {
                foreach (var t in TaskNames)
                {
                    int code; Sensors().Invoke("schtasks.exe", "/query /tn \"" + t + "\"", out code);
                    if (code == 0) list.Add(new Item { Group = "Administrateur", Label = "Tâche planifiée " + t.TrimStart('\\'), Target = "task:" + t, Kind = Kind.Admin });
                }
                if (list.Any(i => i.Target == "task:" + TaskNames[0]) && PawnIo())
                    list.Add(new Item { Group = "Administrateur", Label = "Pilote PawnIO (installé pour lire les capteurs)", Target = "pawnio", Kind = Kind.Admin });
                foreach (var rule in RuleNames)
                {
                    int code; string o = Sensors().Invoke("netsh.exe", "advfirewall firewall show rule name=\"" + rule + "\"", out code);
                    if (code == 0 && o.IndexOf(rule, StringComparison.OrdinalIgnoreCase) >= 0)
                        list.Add(new Item { Group = "Administrateur", Label = "Règle du pare-feu « " + rule + " »", Target = "rule:" + rule, Kind = Kind.Admin });
                }
                if (Directory.Exists(MonPcApp.Sensors.HelperDir))
                    list.Add(new Item { Group = "Administrateur", Label = "Copie protégée (Program Files)", Target = "helper", Kind = Kind.Admin, Bytes = Size(MonPcApp.Sensors.HelperDir) });
            }

            // à soi : décochés au départ
            path("Mes fichiers", "Mes clips et vidéos (Vidéos › MyDashboard)", Path.Combine(r.Videos ?? "", "MyDashboard"), true);
            path("Mes fichiers", "Bibliothèque de mods de Garage", Path.Combine(r.LocalAppData, "Garage"), true);
            path("Mes fichiers", "PasseMain (installé depuis MyDashboard)", Path.Combine(r.LocalAppData, "Programs", "PasseMain"), true);
            var pm = Path.Combine(r.Desktop ?? "", "PasseMain.lnk");
            if (list.Any(i => i.Label.StartsWith("PasseMain")) && File.Exists(pm)) path("Mes fichiers", "Raccourci PasseMain du bureau", pm, true);

            // l'exe en dernier
            if (!string.IsNullOrEmpty(r.Exe) && File.Exists(r.Exe))
            {
                path("Le logiciel", "MyDashboard.exe", r.Exe, false);
                foreach (var ext in new[] { ".old", ".download" }) path("Le logiciel", Path.GetFileName(r.Exe) + ext, r.Exe + ext, false);
            }
            return list;
        }

        static Runner Sensors() { return new Runner(); }
        class Runner
        {
            public string Invoke(string exe, string args, out int code)
            {
                try { return MonPcApp.Sensors.Run(exe, args, 8000, out code) ?? ""; } catch { code = -1; return ""; }
            }
        }

        static bool PawnIo()
        {
            try
            {
                using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"))
                    return k != null;
            }
            catch { return false; }
        }

        static bool PointsToUs(string lnk, string exe)
        {
            try
            {
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                string target = sh.CreateShortcut(lnk).TargetPath;
                return !string.IsNullOrEmpty(target) && (string.Equals(target, exe, StringComparison.OrdinalIgnoreCase)
                    || Path.GetFileName(target).StartsWith("MyDashboard", StringComparison.OrdinalIgnoreCase));
            }
            catch { return false; }
        }

        public static long Size(string p)
        {
            try
            {
                if (File.Exists(p)) return new FileInfo(p).Length;
                long s = 0;
                foreach (var f in Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories)) try { s += new FileInfo(f).Length; } catch { }
                return s;
            }
            catch { return 0; }
        }

        /// <summary>Un chemin qu'on accepte d'effacer : sous un des dossiers connus, jamais un de ces dossiers eux-mêmes.</summary>
        public static bool SafeTarget(string p, Roots r)
        {
            if (string.IsNullOrEmpty(p)) return false;
            string full;
            try { full = Path.GetFullPath(p).TrimEnd('\\'); } catch { return false; }
            if (full.Length < 8) return false;
            foreach (var root in r.All)
            {
                var rr = Path.GetFullPath(root).TrimEnd('\\');
                if (string.Equals(full, rr, StringComparison.OrdinalIgnoreCase)) return false;
            }
            return r.All.Any(root => full.StartsWith(Path.GetFullPath(root).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
        }

        // ------------------------------------------------------------------ la fin, sans script

        public const string FinishFlag = "--desinstaller-fin";

        /// <summary>La liste de travail de la fin : ce qu'on efface, une ligne par chose. Un chemin hors des dossiers
        /// connus n'y entre jamais.</summary>
        public static string Job(IEnumerable<Item> items, Roots r, int pid)
        {
            var sb = new StringBuilder();
            sb.AppendLine("pid\t" + pid);
            sb.AppendLine("regroot\t" + r.RegRoot);
            foreach (var i in items.Where(x => x.Checked))
            {
                if (i.Kind == Kind.Path && SafeTarget(i.Target, r)) sb.AppendLine("path\t" + i.Target);
                else if (i.Kind == Kind.RunValue && RunNames.Contains(i.Target)) sb.AppendLine("run\t" + i.Target);
                else if (i.Kind == Kind.BrowserKey && BrowserKeys.Any(b => i.Target == b + @"\com.coffrefort.host")) sb.AppendLine("browser\t" + i.Target);
            }
            if (!string.IsNullOrEmpty(r.Exe))
            {
                var dir = Path.GetDirectoryName(r.Exe);
                if (string.Equals(Path.GetFileName(dir), "MyDashboard", StringComparison.OrdinalIgnoreCase)) sb.AppendLine("emptydir\t" + dir);
            }
            return sb.ToString();
        }

        /// <summary>--desinstaller-fin liste : attend que MyDashboard soit fermé, puis efface. S'il ne se ferme pas
        /// dans les 20 secondes, ne touche à rien. 0 = fait, 2 = MyDashboard toujours ouvert.</summary>
        public static int Finish(string jobFile)
        {
            string[] lines;
            try { lines = File.ReadAllLines(jobFile); } catch { return 1; }
            Func<string, IEnumerable<string>> get = k => lines.Where(l => l.StartsWith(k + "\t")).Select(l => l.Substring(k.Length + 1));
            int pid; int.TryParse(get("pid").FirstOrDefault(), out pid);
            try
            {
                var p = Process.GetProcessById(pid);
                if (!p.WaitForExit(20000)) return 2;
            }
            catch (ArgumentException) { }   // déjà fermé
            System.Threading.Thread.Sleep(800);

            var paths = get("path").ToList();
            // ce qui tourne encore depuis un de ces dossiers (ffmpeg du tampon, une autre fenêtre de MyDashboard…)
            int me = Process.GetCurrentProcess().Id;
            foreach (var pr in Process.GetProcesses())
                try
                {
                    if (pr.Id == me) continue;
                    var f = pr.MainModule.FileName;
                    if (paths.Any(x => string.Equals(f, x, StringComparison.OrdinalIgnoreCase) || f.StartsWith(x + "\\", StringComparison.OrdinalIgnoreCase))) { pr.Kill(); pr.WaitForExit(3000); }
                }
                catch { }

            string regroot = get("regroot").FirstOrDefault() ?? "";
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(regroot + RunKey, true))
                    if (k != null) foreach (var n in get("run")) if (k.GetValue(n) != null) k.DeleteValue(n, false);
            }
            catch { }
            foreach (var b in get("browser")) try { Registry.CurrentUser.DeleteSubKeyTree(b, false); } catch { }

            for (int i = 0; i < 5; i++)
            {
                var left = paths.Where(x => File.Exists(x) || Directory.Exists(x)).ToList();
                if (left.Count == 0) break;
                foreach (var x in left)
                    try
                    {
                        if (Directory.Exists(x)) { ClearReadOnly(x); Directory.Delete(x, true); }
                        else { File.SetAttributes(x, FileAttributes.Normal); File.Delete(x); }
                    }
                    catch { }
                System.Threading.Thread.Sleep(1000);
            }
            foreach (var d in get("emptydir")) try { if (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch { }
            try { File.Delete(jobFile); } catch { }
            return 0;
        }

        static void ClearReadOnly(string dir)
        {
            try { foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)) try { File.SetAttributes(f, FileAttributes.Normal); } catch { } } catch { }
        }

        /// <summary>Lance la fin : une copie de MyDashboard dans les fichiers temporaires de Windows (l'exe d'origine
        /// ne peut pas s'effacer lui-même tant qu'il tourne). Vrai si elle est partie.</summary>
        public static bool Launch(IEnumerable<Item> items, Roots r, int pid)
        {
            try
            {
                string id = Guid.NewGuid().ToString("N").Substring(0, 8);
                string job = Path.Combine(Path.GetTempPath(), "MyDashboard-desinstallation-" + id + ".txt");
                string copy = Path.Combine(Path.GetTempPath(), "MyDashboard-desinstallation-" + id + ".exe");
                File.WriteAllText(job, Job(items, r, pid), new UTF8Encoding(false));
                File.Copy(Updater.ExePath, copy, true);
                Process.Start(new ProcessStartInfo(copy, FinishFlag + " \"" + job + "\"") { UseShellExecute = false, CreateNoWindow = true });
                return true;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------ partie administrateur

        /// <summary>Demande les droits (fenêtre de Windows) et retire tâches, pare-feu, PawnIO et copie protégée.
        /// Faux si l'utilisateur a refusé.</summary>
        public static bool RunAdminPart(IEnumerable<Item> items)
        {
            var targets = items.Where(i => i.Checked && i.Kind == Kind.Admin).Select(i => i.Target).ToList();
            if (targets.Count == 0) return true;
            var job = Path.Combine(Path.GetTempPath(), "desinstaller-md-admin-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".txt");
            File.WriteAllLines(job, targets, new UTF8Encoding(false));
            try
            {
                var p = Process.Start(new ProcessStartInfo(Updater.ExePath, AdminFlag + " \"" + job + "\"") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
                if (p != null) p.WaitForExit(180000);
                return true;
            }
            catch (System.ComponentModel.Win32Exception) { return false; }   // refusé
            finally { try { File.Delete(job); } catch { } }
        }

        /// <summary>--desinstaller-admin liste (lancé en administrateur).</summary>
        public static int AdminMain(string jobFile)
        {
            List<string> targets;
            try { targets = File.ReadAllLines(jobFile).Where(t => t.Length > 0).ToList(); } catch { return 1; }
            int code;
            // les copies protégées en marche (lecteurs de capteurs ou de trafic)
            foreach (var p in Process.GetProcesses())
                try
                {
                    var f = p.MainModule.FileName;
                    if (f.StartsWith(MonPcApp.Sensors.HelperDir + "\\", StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(5000); }
                }
                catch { }
            foreach (var t in targets)
            {
                if (t.StartsWith("task:") && TaskNames.Contains(t.Substring(5)))
                    MonPcApp.Sensors.Run("schtasks.exe", "/delete /tn \"" + t.Substring(5) + "\" /f", 15000, out code);
                else if (t.StartsWith("rule:") && RuleNames.Contains(t.Substring(5)))
                    MonPcApp.Sensors.Run("netsh.exe", "advfirewall firewall delete rule name=\"" + t.Substring(5) + "\"", 15000, out code);
                else if (t == "pawnio")
                    try
                    {
                        using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"))
                        {
                            var loc = k == null ? null : k.GetValue("InstallLocation") as string;
                            if (!string.IsNullOrEmpty(loc) && File.Exists(Path.Combine(loc, "uninstall.exe")))
                                MonPcApp.Sensors.Run(Path.Combine(loc, "uninstall.exe"), "-uninstall -silent", 120000, out code);
                        }
                    }
                    catch { }
            }
            MonPcApp.Sensors.Run("schtasks.exe", "/delete /tn \"\\MyDashboard\" /f", 15000, out code);   // le dossier des tâches, vide
            if (targets.Contains("helper"))
                for (int i = 0; i < 5 && Directory.Exists(MonPcApp.Sensors.HelperDir); i++)
                {
                    try { Directory.Delete(MonPcApp.Sensors.HelperDir, true); } catch { System.Threading.Thread.Sleep(1000); }
                }
            return 0;
        }

        public static string Mo(long b)
        {
            if (b <= 0) return "";
            if (b < 1024 * 1024) return Math.Max(1, b / 1024) + " Ko";
            if (b < 1024L * 1024 * 1024) return (b / (1024 * 1024)) + " Mo";
            return (b / (1024.0 * 1024 * 1024)).ToString("0.0") + " Go";
        }
    }
}
