using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace MyDashboard.PcAJourApp
{
    public class ProgEntry
    {
        public string Name, Publisher, Version, InstallLocation, UninstallString, IconPath;
        public long Size = -1;                // octets, -1 = inconnu
        public bool SizeMeasured;             // taille mesurée sur le disque (pas annoncée par le programme)
        public DateTime? Installed;
        public bool Machine;                  // installé pour tous les comptes (HKLM)
        public RegistryKey Hive;
        public string RegPath;                // clé Uninstall du programme
        public bool Store;
        public string PackageFullName, PackageFamily;
        public string ProductCode;            // MSI
        public string Kind { get { return Store ? "Appli du Store" : Machine ? "Tous les comptes" : "Ton compte"; } }
    }

    public class Leftover
    {
        public string Path;
        public long Size;
        public string Why;
    }

    /// <summary>Programmes installés : lecture (registre + applis du Store), désinstallation par leur propre désinstalleur, restes.</summary>
    public static class Programs
    {
        const string Uninst = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        const string Uninst32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";

        // =============================================================== lecture

        public static List<ProgEntry> List(bool withStore = true)
        {
            var all = new List<ProgEntry>();
            Read(all, Registry.LocalMachine, Uninst, true);
            Read(all, Registry.LocalMachine, Uninst32, true);
            Read(all, Registry.CurrentUser, Uninst, false);
            Read(all, Registry.CurrentUser, Uninst32, false);
            // un même programme inscrit deux fois (64 / 32 bits, compte / machine)
            all = all.GroupBy(p => (p.Name + "|" + p.Version).ToLowerInvariant()).Select(g => g.OrderByDescending(p => p.Size).First()).ToList();
            if (withStore) try { all.AddRange(StoreApps()); } catch { }
            return all.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static void Read(List<ProgEntry> all, RegistryKey hive, string path, bool machine)
        {
            try
            {
                using (var root = hive.OpenSubKey(path))
                {
                    if (root == null) return;
                    foreach (var sub in root.GetSubKeyNames())
                    {
                        try
                        {
                            using (var k = root.OpenSubKey(sub))
                            {
                                if (k == null) continue;
                                var name = (k.GetValue("DisplayName") as string ?? "").Trim();
                                var un = (k.GetValue("UninstallString") as string ?? "").Trim();
                                if (name.Length == 0 || un.Length == 0) continue;
                                if (Int(k.GetValue("SystemComponent")) == 1) continue;
                                if (k.GetValue("ParentKeyName") != null) continue;                       // mise à jour d'un autre programme
                                var rt = k.GetValue("ReleaseType") as string ?? "";
                                if (rt.IndexOf("update", StringComparison.OrdinalIgnoreCase) >= 0 || rt.IndexOf("hotfix", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                                if (Regex.IsMatch(name, @"\(KB\d{6,}\)")) continue;
                                var e = new ProgEntry
                                {
                                    Name = name, Publisher = Clean(k.GetValue("Publisher") as string), Version = Clean(k.GetValue("DisplayVersion") as string),
                                    InstallLocation = Clean(k.GetValue("InstallLocation") as string), UninstallString = un, IconPath = Clean(k.GetValue("DisplayIcon") as string),
                                    Machine = machine, Hive = hive, RegPath = path + "\\" + sub,
                                };
                                int kb = Int(k.GetValue("EstimatedSize"));
                                if (kb > 0) e.Size = kb * 1024L;
                                var d = k.GetValue("InstallDate") as string;
                                DateTime dt;
                                if (d != null && DateTime.TryParseExact(d.Trim(), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) e.Installed = dt;
                                if (Int(k.GetValue("WindowsInstaller")) == 1 && Regex.IsMatch(sub, @"^\{[0-9A-Fa-f\-]{36}\}$")) e.ProductCode = sub;
                                else
                                {
                                    var m = Regex.Match(un, @"msiexec(\.exe)?\s.*?(\{[0-9A-Fa-f\-]{36}\})", RegexOptions.IgnoreCase);
                                    if (m.Success) e.ProductCode = m.Groups[2].Value;
                                }
                                all.Add(e);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        static int Int(object o) { return o is int ? (int)o : 0; }
        static string Clean(string s) { s = (s ?? "").Trim().Trim('"'); return s.Length == 0 ? null : s; }

        /// <summary>Applis du Store désinstallables qui ont une entrée dans le menu Démarrer (les autres sont des briques internes).</summary>
        static List<ProgEntry> StoreApps()
        {
            const string ps = "$ErrorActionPreference='SilentlyContinue'; $s=@{}; Get-StartApps | % { $f=$_.AppID.Split('!')[0]; if(-not $s.ContainsKey($f)){$s[$f]=$_.Name} }; " +
                "@(Get-AppxPackage -PackageTypeFilter Main | ? { -not $_.NonRemovable -and $_.SignatureKind -ne 'System' -and -not $_.IsFramework -and $s.ContainsKey($_.PackageFamilyName) } | " +
                "% { [pscustomobject]@{N=$s[$_.PackageFamilyName];F=$_.PackageFamilyName;P=$_.PackageFullName;V=[string]$_.Version;L=$_.InstallLocation;S=[string]$_.SignatureKind} }) | ConvertTo-Json -Compress";
            var outp = Util.Capture("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + ps.Replace("\"", "\\\"") + "\"", 60000).Trim();
            var list = new List<ProgEntry>();
            if (outp.Length == 0) return list;
            object parsed = new JavaScriptSerializer().DeserializeObject(outp);
            var arr = parsed as object[] ?? new[] { parsed };
            foreach (var o in arr)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                Func<string, string> g = key => d.ContainsKey(key) && d[key] != null ? d[key].ToString() : null;
                var fam = g("F") ?? "";
                list.Add(new ProgEntry
                {
                    Name = g("N") ?? fam, Version = g("V"), Store = true, PackageFullName = g("P"), PackageFamily = fam, InstallLocation = g("L"),
                    Publisher = fam.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) ? "Microsoft" : null,
                });
            }
            return list;
        }

        /// <summary>Mesure sur le disque la taille des programmes qui ne l'annoncent pas (dossier d'installation).</summary>
        public static void MeasureMissing(IEnumerable<ProgEntry> list, Func<bool> cancelled, Action<ProgEntry> measured)
        {
            foreach (var p in list.Where(x => x.Size < 0 && !x.Store && SafeFolder(x.InstallLocation)).ToList())
            {
                if (cancelled()) return;
                long s = FolderSize(p.InstallLocation, cancelled, 2000000);
                if (s > 0) { p.Size = s; p.SizeMeasured = true; measured(p); }
            }
        }

        public static long FolderSize(string dir, Func<bool> cancelled, int maxFiles)
        {
            long total = 0; int n = 0;
            var stack = new Stack<string>(); stack.Push(dir);
            while (stack.Count > 0 && n < maxFiles)
            {
                if (cancelled()) break;
                var d = stack.Pop();
                try
                {
                    var di = new DirectoryInfo(d);
                    foreach (var f in di.GetFiles()) { total += f.Length; n++; }
                    foreach (var s in di.GetDirectories()) if ((s.Attributes & FileAttributes.ReparsePoint) == 0) stack.Push(s.FullName);
                }
                catch { }
            }
            return total;
        }

        // =============================================================== désinstallation

        /// <summary>Lance le désinstalleur du programme (sa propre fenêtre). Renvoie le processus, ou null pour un lien (steam://…).</summary>
        public static Process StartUninstall(ProgEntry e)
        {
            if (e.Store)
            {
                var cmd = "Remove-AppxPackage -Package '" + e.PackageFullName.Replace("'", "''") + "'";
                return Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + cmd + "\"") { UseShellExecute = false, CreateNoWindow = true });
            }
            string file, args;
            SplitCommand(e, out file, out args);
            if (file.Contains("://")) { Process.Start(file); return null; }
            var psi = new ProcessStartInfo(file, args) { UseShellExecute = true };
            if (e.Machine) psi.Verb = "runas";     // installé pour tous : il faut les droits administrateur
            return Process.Start(psi);
        }

        /// <summary>Exécutable + arguments ; pour MSI, toujours « msiexec /x {code} » (jamais /i, qui réparerait).</summary>
        public static void SplitCommand(ProgEntry e, out string file, out string args)
        {
            if (e.ProductCode != null) { file = "msiexec.exe"; args = "/x " + e.ProductCode; return; }
            var cmd = Environment.ExpandEnvironmentVariables(e.UninstallString.Trim());
            if (Regex.IsMatch(cmd, @"^[a-z][a-z0-9+.\-]*://", RegexOptions.IgnoreCase)) { file = cmd; args = ""; return; }
            file = Startup.ExeOf(cmd);
            string rest;
            if (cmd.StartsWith("\"")) { int q = cmd.IndexOf('"', 1); rest = q > 0 ? cmd.Substring(q + 1) : ""; }
            else rest = cmd.Length > file.Length && cmd.StartsWith(file, StringComparison.OrdinalIgnoreCase) ? cmd.Substring(file.Length) : cmd.Substring(Math.Min(cmd.Length, cmd.IndexOf(' ') < 0 ? cmd.Length : cmd.IndexOf(' ')));
            args = rest.Trim();
        }

        /// <summary>Le programme est-il toujours inscrit ?</summary>
        public static bool StillInstalled(ProgEntry e)
        {
            if (e.Store)
            {
                try
                {
                    var o = Util.Capture("powershell.exe", "-NoProfile -NonInteractive -Command \"if (Get-AppxPackage -Name '" + e.PackageFamily.Split('_')[0].Replace("'", "''") + "') { 'oui' }\"", 30000);
                    return o.Contains("oui");
                }
                catch { return true; }
            }
            try { using (var k = e.Hive.OpenSubKey(e.RegPath)) return k != null; }
            catch { return true; }
        }

        // =============================================================== restes

        static readonly string[] Generic = { "microsoft", "google", "common files", "temp", "packages", "programs", "windows", "intel", "nvidia", "amd", "apple", "adobe", "mozilla", "steam", "data", "app", "apps", "games", "software", "tools", "cache", "logs", "user data", "crashdumps", "installer", "updater", "update" };

        /// <summary>Dossiers laissés après la désinstallation : son dossier d'installation, et les dossiers à son nom dans AppData / ProgramData.</summary>
        public static List<Leftover> Leftovers(ProgEntry e, List<ProgEntry> stillInstalled)
        {
            var found = new List<Leftover>();
            // chemins utilisés par les programmes encore installés : un dossier partagé (ex. Program Files\Adobe) n'est jamais proposé
            var used = new List<string>();
            foreach (var o in stillInstalled ?? new List<ProgEntry>())
            {
                if (o == e || (o.Name == e.Name && o.Version == e.Version)) continue;
                foreach (var x in new[] { o.InstallLocation, o.IconPath, o.Store ? null : Startup.ExeOf(o.UninstallString ?? "") })
                    if (!string.IsNullOrEmpty(x) && x.Contains("\\")) try { used.Add(Path.GetFullPath(x.Split(',')[0].Trim().Trim('"')).TrimEnd('\\')); } catch { }
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string, string> add = (path, why) =>
            {
                if (string.IsNullOrEmpty(path)) return;
                try { path = Path.GetFullPath(path).TrimEnd('\\'); } catch { return; }
                if (!Directory.Exists(path) || !SafeFolder(path) || !seen.Add(path)) return;
                if (used.Any(u => u.Equals(path, StringComparison.OrdinalIgnoreCase) || u.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase))) return;
                found.Add(new Leftover { Path = path, Why = why, Size = FolderSize(path, () => false, 300000) });
            };
            if (!e.Store) add(e.InstallLocation, "Dossier d'installation");
            var names = new List<string> { e.Name, Regex.Replace(e.Name, @"[\s\-_]*(v?\d+([.\-]\d+)*|\(.*?\)|x64|x86|64-bit|32-bit)\s*$", "", RegexOptions.IgnoreCase).Trim() };
            var roots = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            };
            foreach (var n in names.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var clean = (n ?? "").Trim();
                if (clean.Length < 4 || Generic.Contains(clean.ToLowerInvariant()) || clean.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
                foreach (var r in roots)
                {
                    add(Path.Combine(r, clean), "Réglages / données à son nom");
                    if (e.Publisher != null && e.Publisher.Length >= 3 && e.Publisher.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
                        add(Path.Combine(r, e.Publisher.Trim(), clean), "Réglages / données à son nom");
                }
            }
            return found;
        }

        /// <summary>Jamais un disque, un dossier de Windows ou un dossier « racine » (Program Files, AppData…) : seulement un dossier en dessous.</summary>
        public static bool SafeFolder(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string full;
            try { full = Path.GetFullPath(path.Trim().Trim('"')).TrimEnd('\\'); } catch { return false; }
            if (full.Length <= 3) return false;
            var forbidden = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
                Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
            };
            foreach (var f in forbidden)
            {
                if (string.IsNullOrEmpty(f)) continue;
                var ff = f.TrimEnd('\\');
                if (string.Equals(full, ff, StringComparison.OrdinalIgnoreCase)) return false;
                // jamais un dossier qui contient l'un d'eux
                if (ff.StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase)) return false;
            }
            if (full.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\", StringComparison.OrdinalIgnoreCase)) return false;
            if (full.IndexOf("\\WindowsApps", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            // dossier de MyDashboard lui-même
            if (full.StartsWith(AppInfo.Dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        public static void Trash(string dir)
        {
            if (!SafeFolder(dir)) throw new Exception("dossier protégé");
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(dir, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }

        // =============================================================== test sans fenêtre

        /// <summary>--desinstall-test rapport.txt : liste (lecture seule), puis désinstalle une fausse appli créée pour l'occasion et cherche ses restes.</summary>
        public static void SelfTest(string report)
        {
            var sb = new StringBuilder();
            int fails = 0;
            Action<bool, string> check = (ok, what) => { sb.AppendLine((ok ? "OK    " : "ÉCHEC ") + what); if (!ok) fails++; };
            const string key = Uninst + @"\MyDashboard-test-desinstall";
            const string name = "MyDashboard Test Desinstall";
            var inst = Path.Combine(Path.GetTempPath(), "MyDashboard-test-desinstall");
            var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), name);
            try
            {
                var sw = Stopwatch.StartNew();
                var list = List();
                sb.AppendLine(list.Count + " programmes lus en " + sw.ElapsedMilliseconds + " ms (dont " + list.Count(p => p.Store) + " applis du Store)");
                foreach (var p in list.OrderByDescending(p => p.Size).Take(12)) sb.AppendLine("  " + (p.Size > 0 ? (p.Size >> 20) + " Mo" : "?") + "  " + p.Name + "  ·  " + (p.Publisher ?? "?") + "  ·  " + p.Kind);
                check(list.Count > 5, "la liste n'est pas vide");
                check(!list.Any(p => Regex.IsMatch(p.Name, @"\(KB\d{6,}\)")), "pas de mises à jour Windows (KB…) dans la liste");

                string f, a;
                SplitCommand(new ProgEntry { UninstallString = "MsiExec.exe /I{12345678-1234-1234-1234-123456789012}", ProductCode = "{12345678-1234-1234-1234-123456789012}" }, out f, out a);
                check(f == "msiexec.exe" && a == "/x {12345678-1234-1234-1234-123456789012}", "MSI : /I devient /x (désinstaller, pas réparer)");
                SplitCommand(new ProgEntry { UninstallString = "\"C:\\Program Files\\X\\unins000.exe\" /SILENT" }, out f, out a);
                check(f == "C:\\Program Files\\X\\unins000.exe" && a == "/SILENT", "commande entre guillemets + arguments");
                SplitCommand(new ProgEntry { UninstallString = "steam://uninstall/730" }, out f, out a);
                check(f == "steam://uninstall/730", "lien steam:// gardé tel quel");
                check(!SafeFolder("C:\\") && !SafeFolder(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)) && !SafeFolder(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData))
                      && !SafeFolder(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)) && !SafeFolder("C:\\Users"), "dossiers racine refusés");
                check(SafeFolder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Truc")), "un dossier de programme est accepté");

                // fausse appli : une clé Uninstall dans ton compte, un dossier d'installation et un dossier de données
                Directory.CreateDirectory(inst); File.WriteAllText(Path.Combine(inst, "truc.txt"), "essai");
                Directory.CreateDirectory(data); File.WriteAllText(Path.Combine(data, "reglages.json"), "{}");
                using (var k = Registry.CurrentUser.CreateSubKey(key))
                {
                    k.SetValue("DisplayName", name); k.SetValue("Publisher", "Essai");
                    k.SetValue("InstallLocation", inst);
                    k.SetValue("UninstallString", "cmd.exe /c reg delete \"HKCU\\" + key + "\" /f");
                }
                var fake = List(false).FirstOrDefault(p => p.Name == name);
                check(fake != null && !fake.Machine, "la fausse appli apparaît (ton compte)");
                if (fake != null)
                {
                    var proc = StartUninstall(fake);
                    if (proc != null) proc.WaitForExit(20000);
                    var until = DateTime.Now.AddSeconds(10);
                    while (StillInstalled(fake) && DateTime.Now < until) System.Threading.Thread.Sleep(300);
                    check(!StillInstalled(fake), "désinstallée : sa clé a disparu");
                    var left = Leftovers(fake, List(false));
                    // un autre programme qui utiliserait le même dossier le protège
                    var other = new ProgEntry { Name = "Autre", Version = "1", InstallLocation = Path.Combine(inst, "sous-dossier") };
                    check(!Leftovers(fake, new List<ProgEntry> { other }).Any(l => l.Path.Equals(inst, StringComparison.OrdinalIgnoreCase)), "dossier partagé avec un programme encore installé : pas proposé");
                    check(left.Any(l => l.Path.Equals(inst, StringComparison.OrdinalIgnoreCase)), "reste trouvé : dossier d'installation");
                    check(left.Any(l => l.Path.Equals(data, StringComparison.OrdinalIgnoreCase)), "reste trouvé : dossier à son nom dans AppData\\Local");
                    check(left.All(l => SafeFolder(l.Path)), "aucun dossier protégé proposé");
                }
            }
            catch (Exception ex) { sb.AppendLine("ERREUR : " + ex); fails++; }
            finally
            {
                try { Registry.CurrentUser.DeleteSubKeyTree(key, false); } catch { }
                try { if (Directory.Exists(inst)) Directory.Delete(inst, true); } catch { }
                try { if (Directory.Exists(data)) Directory.Delete(data, true); } catch { }
                sb.AppendLine("fausse appli et ses dossiers effacés : " + (!Directory.Exists(inst) && !Directory.Exists(data) && Registry.CurrentUser.OpenSubKey(key) == null));
            }
            sb.Insert(0, (fails == 0 ? "TOUT BON" : fails + " échec(s)") + "\r\n");
            File.WriteAllText(report, sb.ToString(), new UTF8Encoding(true));
        }
    }
}
