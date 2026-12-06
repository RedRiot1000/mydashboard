using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace MyDashboard.DisqueApp
{
    /// <summary>Une entrée du registre qui pointe vers un programme disparu.</summary>
    public class RegIssue
    {
        public string Kind, Title, Detail, SubKey, ValueName, Target;   // ValueName null = la clé entière est retirée
        public bool Machine, Selected = true;
        public string FullKey { get { return (Machine ? "HKEY_LOCAL_MACHINE\\" : "HKEY_CURRENT_USER\\") + SubKey; } }
        /// <summary>Identifiant stable (sert à retrouver l'entrée dans le processus administrateur).</summary>
        public string Id { get { return (Machine ? "HKLM" : "HKCU") + "|" + SubKey + "|" + (ValueName ?? ""); } }
    }

    /// <summary>Un périphérique débranché dont Windows garde encore la trace.</summary>
    public class GhostDevice
    {
        public string InstanceId, Class, Name;
        public bool Selected = true;
    }

    public class RegFixResult
    {
        public int RegFixed, RegSkipped, RegFailed, DevRemoved, DevFailed, NeedAdmin;
        public bool RestorePoint, Simulated;
        public string BackupDir, Error;
    }

    /// <summary>
    /// Registre orphelin et périphériques fantômes (repris du PC à Jour d'un ami).
    /// Ne propose que ce dont on est sûr : une entrée qui pointe vers un fichier absent d'un disque interne,
    /// un périphérique absent d'une classe sans risque (USB, écrans, disques externes, audio…).
    /// Chaque clé est exportée en .reg avant d'être retirée ; si l'export échoue, l'entrée n'est pas touchée.
    /// </summary>
    public static class RegClean
    {
        const string Win = @"SOFTWARE\Microsoft\Windows\CurrentVersion\";
        const string Win32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\";
        public const string AdminFlag = "--disque-admin";

        static readonly string[] DeviceClasses = { "USB", "WPD", "Monitor", "DiskDrive", "HIDClass", "MEDIA", "Image", "Ports", "Bluetooth" };

        static readonly Regex ExeRx = new Regex(
            "^\\s*(?:\"(?<p>[^\"]+)\"|(?<p>[A-Za-z]:\\\\.*?\\.(?:exe|bat|cmd|com)))(?:\\s|$)", RegexOptions.IgnoreCase);

        public static string BackupRoot
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard", "disque", "sauvegardes-registre"); }
        }

        public static bool IsAdmin
        {
            get { try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); } catch { return false; } }
        }

        // =============================================================== recherche

        public static string ExtractExe(string cmd)
        {
            if (string.IsNullOrWhiteSpace(cmd)) return null;
            var m = ExeRx.Match(Environment.ExpandEnvironmentVariables(cmd));
            return m.Success ? m.Groups["p"].Value.Trim() : null;
        }

        /// <summary>Vrai seulement si le chemin est sur un disque interne prêt et que le fichier (ou dossier) n'y est vraiment plus.</summary>
        public static bool Gone(string path, bool dir)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path)) return false;
                path = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
                if (path.Length < 3 || !char.IsLetter(path[0]) || path[1] != ':' || path[2] != '\\') return false;
                var d = new DriveInfo(path.Substring(0, 1));
                if (d.DriveType != DriveType.Fixed || !d.IsReady) return false;
                return dir ? !Directory.Exists(path) : !File.Exists(path);
            }
            catch { return false; }
        }

        static int IntVal(object o)
        {
            if (o == null) return 0;
            try { return Convert.ToInt32(o); } catch { return 0; }
        }

        static RegistryKey Open(bool machine, string sub, bool write)
        {
            return (machine ? Registry.LocalMachine : Registry.CurrentUser).OpenSubKey(sub, write);
        }

        public static List<RegIssue> Scan()
        {
            var res = new List<RegIssue>();
            try { ScanUninstall(res); } catch { }
            try { ScanAppPaths(res); } catch { }
            try { ScanRun(res); } catch { }
            return res;
        }

        static void ScanUninstall(List<RegIssue> res)
        {
            foreach (bool machine in new[] { true, false })
                foreach (var p in machine ? new[] { Win + "Uninstall", Win32 + "Uninstall" } : new[] { Win + "Uninstall" })
                    using (var root = Open(machine, p, false))
                    {
                        if (root == null) continue;
                        foreach (var name in root.GetSubKeyNames())
                            using (var k = root.OpenSubKey(name))
                            {
                                if (k == null) continue;
                                var display = k.GetValue("DisplayName") as string;
                                if (string.IsNullOrEmpty(display)) continue;
                                // composants système, paquets MSI et mises à jour d'un autre programme : jamais touchés
                                if (IntVal(k.GetValue("SystemComponent")) == 1 || IntVal(k.GetValue("WindowsInstaller")) == 1) continue;
                                if (k.GetValue("ParentKeyName") != null || k.GetValue("ParentDisplayName") != null) continue;
                                var exe = ExtractExe(k.GetValue("UninstallString") as string);
                                if (exe == null || !Gone(exe, false)) continue;
                                var loc = k.GetValue("InstallLocation") as string;
                                if (!string.IsNullOrWhiteSpace(loc) && !Gone(loc, true)) continue;
                                var icon = k.GetValue("DisplayIcon") as string;
                                if (!string.IsNullOrWhiteSpace(icon))
                                {
                                    var ico = icon.Trim().Trim('"');
                                    int comma = ico.LastIndexOf(',');
                                    if (comma > 2) ico = ico.Substring(0, comma).Trim('"');
                                    if (!Gone(ico, false)) continue;
                                }
                                res.Add(new RegIssue { Kind = "Désinstallation orpheline", Title = display, Machine = machine, SubKey = p + "\\" + name, Target = exe,
                                    Detail = "Reste dans « Applications installées » mais son désinstalleur n'existe plus : " + exe });
                            }
                    }
        }

        static void ScanAppPaths(List<RegIssue> res)
        {
            foreach (bool machine in new[] { true, false })
                foreach (var p in machine ? new[] { Win + "App Paths", Win32 + "App Paths" } : new[] { Win + "App Paths" })
                    using (var root = Open(machine, p, false))
                    {
                        if (root == null) continue;
                        foreach (var name in root.GetSubKeyNames())
                            using (var k = root.OpenSubKey(name))
                            {
                                if (k == null) continue;
                                var v = k.GetValue("") as string;
                                if (string.IsNullOrWhiteSpace(v)) continue;
                                var exe = ExtractExe(v) ?? v.Trim().Trim('"');
                                if (!Gone(exe, false)) continue;
                                res.Add(new RegIssue { Kind = "Chemin d'application", Title = name, Machine = machine, SubKey = p + "\\" + name, Target = exe,
                                    Detail = "Raccourci de Windows vers un programme qui n'existe plus : " + exe });
                            }
                    }
        }

        static void ScanRun(List<RegIssue> res)
        {
            foreach (bool machine in new[] { true, false })
                foreach (var p in machine ? new[] { Win + "Run", Win32 + "Run" } : new[] { Win + "Run" })
                    using (var k = Open(machine, p, false))
                    {
                        if (k == null) continue;
                        foreach (var name in k.GetValueNames())
                        {
                            if (name == "") continue;
                            var exe = ExtractExe(k.GetValue(name) as string);
                            if (exe == null || !Gone(exe, false)) continue;
                            res.Add(new RegIssue { Kind = "Démarrage orphelin", Title = name, Machine = machine, SubKey = p, ValueName = name, Target = exe,
                                Detail = "Se lance avec Windows mais le programme n'existe plus : " + exe });
                        }
                    }
        }

        public static List<GhostDevice> ScanDevices()
        {
            var res = new List<GhostDevice>();
            string csv = Capture("powershell", "-NoProfile -NonInteractive -Command \"[Console]::OutputEncoding=[Text.Encoding]::UTF8; Get-PnpDevice | Where-Object { -not $_.Present } | Select-Object InstanceId,Class,FriendlyName | ConvertTo-Csv -NoTypeInformation\"", 90000);
            foreach (var line in csv.Split('\n').Skip(1))
            {
                var f = new List<string>();
                foreach (Match m in Regex.Matches(line, "\"((?:[^\"]|\"\")*)\"")) f.Add(m.Groups[1].Value.Replace("\"\"", "\""));
                if (f.Count < 2) continue;
                string id = f[0].Trim(), cls = f[1].Trim(), name = f.Count > 2 ? f[2].Trim() : "";
                if (!ValidDevice(id) || !DeviceClasses.Contains(cls, StringComparer.OrdinalIgnoreCase)) continue;
                res.Add(new GhostDevice { InstanceId = id, Class = cls, Name = name.Length > 0 ? name : id });
            }
            return res.OrderBy(d => ClassLabel(d.Class)).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>Un identifiant de périphérique Windows, rien d'autre (il part dans une ligne de commande administrateur).</summary>
        public static bool ValidDevice(string id) { return !string.IsNullOrEmpty(id) && id.Length < 400 && Regex.IsMatch(id, @"^[A-Za-z0-9\\&_.\-{}#]+$"); }

        public static string ClassLabel(string cls)
        {
            switch ((cls ?? "").ToUpperInvariant())
            {
                case "USB": return "USB";
                case "WPD": return "Téléphone / appareil portable";
                case "MONITOR": return "Écran";
                case "DISKDRIVE": return "Disque / clé USB";
                case "HIDCLASS": return "Souris, clavier, manette";
                case "MEDIA": return "Son";
                case "IMAGE": return "Webcam / scanner";
                case "PORTS": return "Port série";
                case "BLUETOOTH": return "Bluetooth";
                default: return cls;
            }
        }

        static string Capture(string file, string args, int timeoutMs)
        {
            try
            {
                var psi = new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
                using (var p = Process.Start(psi))
                {
                    var o = p.StandardOutput.ReadToEndAsync();
                    p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return ""; }
                    return o.Result;
                }
            }
            catch { return ""; }
        }

        static int RunQuiet(string file, string args, int timeoutMs)
        {
            try
            {
                var psi = new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                using (var p = Process.Start(psi))
                {
                    p.StandardOutput.ReadToEndAsync(); p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return -1; }
                    return p.ExitCode;
                }
            }
            catch { return -1; }
        }

        // =============================================================== correction

        public static bool NeedsAdmin(IEnumerable<RegIssue> issues, IEnumerable<GhostDevice> devices)
        {
            return issues.Any(i => i.Machine) || devices.Any();
        }

        /// <summary>Corrige (ou simule). Toujours dans ce processus : appelé directement si on est administrateur, sinon par le processus élevé.</summary>
        public static RegFixResult Fix(List<RegIssue> issues, List<GhostDevice> devices, bool dryRun, string backupDir, Action<string> say)
        {
            var r = new RegFixResult { Simulated = dryRun, BackupDir = backupDir };
            if (issues.Count + devices.Count == 0) return r;
            bool admin = IsAdmin;
            if (!dryRun)
            {
                say("Création d'un point de restauration…");
                r.RestorePoint = admin && RunQuiet("powershell", "-NoProfile -Command \"Checkpoint-Computer -Description 'MyDashboard nettoyage' -RestorePointType MODIFY_SETTINGS\"", 120000) == 0;
                if (issues.Count > 0) Directory.CreateDirectory(backupDir);
            }
            var saved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int n = 0;
            foreach (var i in issues)
            {
                say((dryRun ? "Simulation : " : "Registre : ") + i.Title + "…");
                if (!Gone(i.Target, false)) { r.RegSkipped++; continue; }   // revérifie : le programme est peut-être revenu
                if (i.Machine && !admin && !dryRun) { r.NeedAdmin++; continue; }
                if (dryRun) { r.RegFixed++; continue; }
                if (i.SubKey.IndexOf('"') >= 0) { r.RegFailed++; continue; }
                var full = i.FullKey;
                if (saved.Add(full))
                {
                    n++;
                    var file = Path.Combine(backupDir, n.ToString("000") + ".reg");
                    if (RunQuiet("reg.exe", "export \"" + full + "\" \"" + file + "\" /y", 20000) != 0 || !File.Exists(file))
                    {
                        saved.Remove(full);
                        r.RegFailed++;   // pas de sauvegarde : on n'y touche pas
                        continue;
                    }
                }
                try
                {
                    var parentPath = i.ValueName == null ? i.SubKey.Substring(0, i.SubKey.LastIndexOf('\\')) : i.SubKey;
                    using (var parent = Open(i.Machine, parentPath, true))
                    {
                        if (parent == null) { r.RegSkipped++; continue; }
                        if (i.ValueName == null) parent.DeleteSubKeyTree(i.SubKey.Substring(i.SubKey.LastIndexOf('\\') + 1), false);
                        else parent.DeleteValue(i.ValueName, false);
                    }
                    r.RegFixed++;
                }
                catch (UnauthorizedAccessException) { r.NeedAdmin++; }
                catch (System.Security.SecurityException) { r.NeedAdmin++; }
                catch { r.RegFailed++; }
            }
            foreach (var d in devices)
            {
                say((dryRun ? "Simulation : " : "Périphérique : ") + d.Name + "…");
                if (dryRun) { r.DevRemoved++; continue; }
                if (!admin) { r.NeedAdmin++; continue; }
                if (!ValidDevice(d.InstanceId)) { r.DevFailed++; continue; }
                int code = RunQuiet("pnputil.exe", "/remove-device \"" + d.InstanceId + "\"", 30000);
                if (code == 0 || code == 3010) r.DevRemoved++; else r.DevFailed++;
            }
            if (!dryRun && Directory.Exists(backupDir) && !Directory.EnumerateFileSystemEntries(backupDir).Any()) { try { Directory.Delete(backupDir); } catch { } }
            return r;
        }

        public static string NewBackupDir() { return Path.Combine(BackupRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss")); }

        // =============================================================== processus administrateur

        public class Job
        {
            public List<string> Reg = new List<string>();
            public List<string> Devices = new List<string>();
            public string BackupDir, ResultFile;
        }

        static string JobDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard", "disque"); } }

        /// <summary>Lance le processus administrateur (Windows demande l'autorisation) et attend son résultat. null si l'autorisation est refusée.</summary>
        public static RegFixResult RunElevated(List<RegIssue> issues, List<GhostDevice> devices)
        {
            Directory.CreateDirectory(JobDir);
            var job = new Job { Reg = issues.Select(i => i.Id).ToList(), Devices = devices.Select(d => d.InstanceId).ToList(), BackupDir = NewBackupDir(),
                ResultFile = Path.Combine(JobDir, "admin-resultat.json") };
            var jobFile = Path.Combine(JobDir, "admin-travail.json");
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            if (File.Exists(job.ResultFile)) File.Delete(job.ResultFile);
            File.WriteAllText(jobFile, js.Serialize(job), new UTF8Encoding(false));
            Process p;
            try { p = Process.Start(new ProcessStartInfo(Updater.ExePath) { UseShellExecute = true, Verb = "runas", Arguments = AdminFlag + " \"" + jobFile + "\"" }); }
            catch (System.ComponentModel.Win32Exception) { return null; }
            if (p == null) return null;
            using (p) p.WaitForExit(30 * 60 * 1000);
            try { File.Delete(jobFile); } catch { }
            try { var res = js.Deserialize<RegFixResult>(File.ReadAllText(job.ResultFile, Encoding.UTF8)); File.Delete(job.ResultFile); return res; }
            catch { return new RegFixResult { Error = "le processus administrateur n'a pas rendu de résultat" }; }
        }

        /// <summary>
        /// MyDashboard.exe --disque-admin travail.json : refait sa propre recherche et ne retire QUE ce qu'elle retrouve
        /// parmi les identifiants demandés. Rien d'autre ne peut passer, quoi que contienne le fichier.
        /// </summary>
        public static void RunAdmin(string[] args)
        {
            int i = Array.IndexOf(args, AdminFlag);
            if (i < 0 || i + 1 >= args.Length) return;
            var jobFile = Path.GetFullPath(args[i + 1]);
            if (!string.Equals(Path.GetDirectoryName(jobFile), Path.GetFullPath(JobDir), StringComparison.OrdinalIgnoreCase)) return;
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            Job job;
            try { job = js.Deserialize<Job>(File.ReadAllText(jobFile, Encoding.UTF8)); } catch { return; }
            if (job == null) return;
            var result = Path.Combine(JobDir, "admin-resultat.json");
            RegFixResult r;
            if (!ValidBackupDir(job.BackupDir)) r = new RegFixResult { Error = "dossier de sauvegarde refusé" };
            else
            {
                var want = new HashSet<string>(job.Reg ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
                var wantDev = new HashSet<string>(job.Devices ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
                var issues = want.Count > 0 ? Scan().Where(x => want.Contains(x.Id)).ToList() : new List<RegIssue>();
                var devs = wantDev.Count > 0 ? ScanDevices().Where(x => wantDev.Contains(x.InstanceId)).ToList() : new List<GhostDevice>();
                try { r = Fix(issues, devs, false, job.BackupDir, s => { }); }
                catch (Exception e) { r = new RegFixResult { Error = e.Message }; }
                r.RegSkipped += want.Count - issues.Count;
                r.DevFailed += wantDev.Count - devs.Count;
            }
            try { File.WriteAllText(result, js.Serialize(r), new UTF8Encoding(false)); } catch { }
        }

        /// <summary>Les .reg ne s'écrivent que dans « sauvegardes-registre\aaaammjj-hhmmss ».</summary>
        public static bool ValidBackupDir(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return false;
            try
            {
                var full = Path.GetFullPath(dir);
                return string.Equals(Path.GetDirectoryName(full), Path.GetFullPath(BackupRoot), StringComparison.OrdinalIgnoreCase)
                    && Regex.IsMatch(Path.GetFileName(full), @"^\d{8}-\d{6}$");
            }
            catch { return false; }
        }

        // =============================================================== test sans fenêtre

        /// <summary>--registre-test f.txt : recherche + simulation (rien n'est modifié) et contrôles de la validation.</summary>
        public static void SelfTest(string outFile)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<string, bool> check = (n, c) => { sb.AppendLine((c ? "OK   " : "ÉCHEC ") + n); if (c) ok++; else ko++; };
            var sw = Stopwatch.StartNew();
            var issues = Scan();
            sb.AppendLine("Registre : " + issues.Count + " entrée(s) orpheline(s) en " + sw.ElapsedMilliseconds + " ms");
            foreach (var x in issues) sb.AppendLine("  [" + x.Kind + "] " + x.Title + " → " + x.FullKey + (x.ValueName != null ? " [" + x.ValueName + "]" : "") + " · " + x.Target);
            sw.Restart();
            var devs = ScanDevices();
            sb.AppendLine("Périphériques fantômes : " + devs.Count + " en " + sw.ElapsedMilliseconds + " ms");
            foreach (var d in devs.Take(40)) sb.AppendLine("  [" + ClassLabel(d.Class) + "] " + d.Name + " · " + d.InstanceId);
            var sim = Fix(issues, devs, true, NewBackupDir(), s => { });
            check("simulation : rien de sauvegardé", !Directory.Exists(sim.BackupDir));
            check("simulation : compte registre", sim.RegFixed + sim.RegSkipped == issues.Count);
            check("simulation : compte périphériques", sim.DevRemoved == devs.Count);
            check("ExtractExe guillemets", ExtractExe("\"C:\\Program Files\\X\\un.exe\" /S") == "C:\\Program Files\\X\\un.exe");
            check("ExtractExe sans guillemets", ExtractExe("C:\\Jeux\\a b\\setup.exe -u") == "C:\\Jeux\\a b\\setup.exe");
            check("ExtractExe MsiExec ignoré", ExtractExe("MsiExec.exe /X{1234}") == null);
            check("Gone : fichier présent", !Gone(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe"), false));
            check("Gone : fichier absent", Gone(@"C:\MyDashboard-n-existe-pas-" + Guid.NewGuid().ToString("N") + "\\x.exe", false));
            check("Gone : réseau ignoré", !Gone(@"\\serveur\partage\x.exe", false));
            check("Gone : chemin relatif ignoré", !Gone(@"x.exe", false));
            check("Périphérique valide", ValidDevice(@"USB\VID_046D&PID_C52B\5&2A0F3E6&0&2"));
            check("Périphérique refusé (guillemet)", !ValidDevice("USB\\X\" & calc"));
            check("Périphérique refusé (espace)", !ValidDevice("USB\\X /force"));
            check("Sauvegarde valide", ValidBackupDir(NewBackupDir()));
            check("Sauvegarde refusée (ailleurs)", !ValidBackupDir(@"C:\Windows\System32\20260101-000000"));
            check("Sauvegarde refusée (remontée)", !ValidBackupDir(Path.Combine(BackupRoot, "..", "20260101-000000")));
            check("Sauvegarde refusée (nom)", !ValidBackupDir(Path.Combine(BackupRoot, "x")));
            sb.AppendLine(ok + "/" + (ok + ko) + " contrôles réussis");
            File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(true));
        }
    }
}
