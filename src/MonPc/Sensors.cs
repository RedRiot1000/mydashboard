using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace MyDashboard.MonPcApp
{
    /// <summary>Une mesure d'un capteur (température, ventilateur, tension, puissance…).</summary>
    public class SensorValue
    {
        public string Hw;      // nom de la pièce (« AMD Ryzen 7 9800X3D », « MSI MS-7E26 »…)
        public string Kind;    // type de pièce : Cpu, GpuNvidia, Motherboard, SuperIO, Memory, Storage…
        public string Name;    // nom du capteur
        public string Type;    // Temperature, Fan, Voltage, Power, Clock, Load, Control…
        public double Value;
        public double Max = double.NaN;
    }

    public class SensorSnapshot
    {
        public DateTime Time;
        public string Error;
        public double CpuTemp = -1, CpuPower = -1;
        public List<SensorValue> Values = new List<SensorValue>();
    }

    /// <summary>
    /// Les capteurs du PC (dont la température du processeur) via LibreHardwareMonitor, rangé dans l'exe.
    /// Il faut le pilote PawnIO et les droits administrateur : « Activer » (une fois, avec l'accord de Windows)
    /// installe PawnIO et crée une tâche planifiée qui lance le lecteur de capteurs en administrateur sans redemander.
    /// Le lecteur ne tourne que pendant que la page Mon PC est ouverte (il s'arrête seul sans nouvelles d'elle).
    /// </summary>
    public static class Sensors
    {
        public const string HelperFlag = "--monpc-capteurs";
        public const string ActivateFlag = "--monpc-activer";
        public const string DeactivateFlag = "--monpc-desactiver";
        const string TaskName = @"\MyDashboard\Capteurs";

        static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard", "monpc"); } }
        public static string DataFile { get { return Path.Combine(Dir, "capteurs.json"); } }
        static string PingFile { get { return Path.Combine(Dir, "capteurs.ping"); } }

        // ----------------------------------------------------------------- état

        public static bool PawnIoInstalled()
        {
            try
            {
                using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"))
                    return k != null;
            }
            catch { return false; }
        }

        public static bool TaskExists() { return TaskExists(TaskName); }

        /// <summary>La tâche existe ET lance la copie protégée. Une tâche d'avant, qui lançait l'exe du dossier de
        /// l'utilisateur (remplaçable par n'importe quel programme), ne compte plus : il faut réactiver.</summary>
        public static bool TaskExists(string name)
        {
            int code; string xml = Run("schtasks.exe", "/query /tn \"" + name + "\" /xml", 8000, out code);
            if (code != 0) return false;
            return TaskTargetsHelper(xml, HelperExe) && File.Exists(HelperExe);
        }

        public static bool TaskTargetsHelper(string xml, string helper)
        {
            if (string.IsNullOrEmpty(xml) || string.IsNullOrEmpty(helper)) return false;
            return xml.IndexOf("<Command>" + System.Security.SecurityElement.Escape(helper) + "</Command>", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Dossier où seuls les administrateurs peuvent écrire (Program Files) : la copie de MyDashboard.exe
        /// que les tâches planifiées lancent en administrateur. L'exe d'origine vit dans un dossier de l'utilisateur
        /// (pour se mettre à jour tout seul) : un programme ordinaire pourrait le remplacer et hériter des droits.</summary>
        public static string HelperDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MyDashboard"); } }
        public static string HelperExe { get { return Path.Combine(HelperDir, "MyDashboard.exe"); } }

        /// <summary>(administrateur) Copie l'exe courant dans le dossier protégé. Vrai si la copie est en place.</summary>
        public static bool InstallHelper()
        {
            try
            {
                Directory.CreateDirectory(HelperDir);
                string src = Updater.ExePath;
                if (string.Equals(Path.GetFullPath(src), Path.GetFullPath(HelperExe), StringComparison.OrdinalIgnoreCase)) return true;
                try { File.Copy(src, HelperExe, true); }
                catch (IOException)
                {
                    // la copie tourne (lecteur de capteurs ou de trafic) : on la met de côté, Windows le permet
                    string old = HelperExe + ".old";
                    try { File.Delete(old); } catch { }
                    File.Move(HelperExe, old);
                    File.Copy(src, HelperExe, false);
                }
                return File.Exists(HelperExe);
            }
            catch (Exception ex) { Program.LogError("Copie protégée de MyDashboard", ex); return false; }
        }

        public static void RunTask(string name)
        {
            int code; Run("schtasks.exe", "/run /tn \"" + name + "\"", 8000, out code);
        }

        public static void DeleteTask(string name)
        {
            int code; Run("schtasks.exe", "/delete /tn \"" + name + "\" /f", 15000, out code);
        }

        /// <summary>(administrateur) Tâche planifiée sans déclencheur qui lance MyDashboard.exe avec flag, en administrateur, à la demande de l'utilisateur sans redemander l'accord.</summary>
        public static bool CreateTask(string name, string flag, string description)
        {
            if (!InstallHelper()) return false;
            string sid = WindowsIdentity.GetCurrent().User.Value;
            string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                "  <RegistrationInfo><Description>" + System.Security.SecurityElement.Escape(description) + "</Description></RegistrationInfo>\r\n" +
                "  <Principals><Principal id=\"Author\"><UserId>" + sid + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
                "  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
                "<ExecutionTimeLimit>PT0S</ExecutionTimeLimit><AllowStartOnDemand>true</AllowStartOnDemand><Enabled>true</Enabled><Priority>7</Priority></Settings>\r\n" +
                "  <Actions Context=\"Author\"><Exec><Command>" + System.Security.SecurityElement.Escape(HelperExe) + "</Command><Arguments>" + flag + "</Arguments></Exec></Actions>\r\n" +
                "</Task>\r\n";
            string xf = Path.Combine(Path.GetTempPath(), "MyDashboard-tache-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".xml");
            File.WriteAllText(xf, xml, Encoding.Unicode);
            int c2; Run("schtasks.exe", "/create /tn \"" + name + "\" /xml \"" + xf + "\" /f", 15000, out c2);
            try { File.Delete(xf); } catch { }
            return c2 == 0;
        }

        /// <summary>Activé = pilote installé et tâche présente (lu une fois au chargement de la page : coûte ~100 ms).</summary>
        public static bool IsActive() { return PawnIoInstalled() && TaskExists(); }

        static DateTime lastStart = DateTime.MinValue;

        /// <summary>Appelé toutes les 2 s par la page ouverte : signale qu'on regarde, relance le lecteur s'il dort.</summary>
        public static void Ping()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(PingFile, DateTime.UtcNow.ToString("o"));
                bool fresh = File.Exists(DataFile) && (DateTime.Now - File.GetLastWriteTime(DataFile)).TotalSeconds < 6;
                if (!fresh && (DateTime.Now - lastStart).TotalSeconds > 15)
                {
                    lastStart = DateTime.Now;
                    int code; Run("schtasks.exe", "/run /tn \"" + TaskName + "\"", 8000, out code);
                }
            }
            catch { }
        }

        /// <summary>Dernières mesures si elles ont moins de 8 s, sinon null.</summary>
        public static SensorSnapshot Latest()
        {
            try
            {
                if (!File.Exists(DataFile) || (DateTime.Now - File.GetLastWriteTime(DataFile)).TotalSeconds > 8) return null;
                string json = null;
                for (int i = 0; i < 3 && json == null; i++) { try { json = File.ReadAllText(DataFile, Encoding.UTF8); } catch (IOException) { Thread.Sleep(40); } }
                if (json == null) return null;
                return new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 }.Deserialize<SensorSnapshot>(json);
            }
            catch { return null; }
        }

        // ----------------------------------------------------------------- processus administrateur

        /// <summary>--monpc-activer (administrateur) : installe PawnIO si besoin puis crée la tâche. 0 = bon, 2 = pilote, 3 = tâche.</summary>
        public static int RunActivate()
        {
            try
            {
                if (!PawnIoInstalled())
                {
                    // dans le dossier protégé, pas dans Temp : personne ne peut remplacer l'installateur avant qu'il soit lancé
                    string tmp = Path.Combine(HelperDir, "pawnio-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                    Directory.CreateDirectory(tmp);
                    string setup = Path.Combine(tmp, "PawnIO_setup.exe");
                    using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("MyDashboard.lib.PawnIO_setup.exe"))
                    using (var f = File.Create(setup)) s.CopyTo(f);
                    int code; Run(setup, "-install -silent", 120000, out code);
                    try { File.Delete(setup); Directory.Delete(tmp); } catch { }
                    if (!PawnIoInstalled()) return 2;
                }
                bool ok = CreateTask(TaskName, HelperFlag, "MyDashboard : lit les capteurs du PC (températures, ventilateurs) pour la page Mon PC, seulement quand elle est ouverte.");
                return ok ? 0 : 3;
            }
            catch (Exception ex) { Program.LogError("Mon PC : activation des capteurs", ex); return 1; }
        }

        /// <summary>--monpc-desactiver (administrateur) : supprime la tâche et désinstalle PawnIO.</summary>
        public static int RunDeactivate()
        {
            try
            {
                int code; Run("schtasks.exe", "/delete /tn \"" + TaskName + "\" /f", 15000, out code);
                using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"))
                {
                    var loc = k == null ? null : k.GetValue("InstallLocation") as string;
                    if (!string.IsNullOrEmpty(loc) && File.Exists(Path.Combine(loc, "uninstall.exe")))
                    {
                        int c2; Run(Path.Combine(loc, "uninstall.exe"), "-uninstall -silent", 120000, out c2);
                    }
                }
                try { File.Delete(DataFile); } catch { }
                return PawnIoInstalled() ? 2 : 0;
            }
            catch (Exception ex) { Program.LogError("Mon PC : désactivation des capteurs", ex); return 1; }
        }

        /// <summary>--monpc-capteurs (lancé par la tâche, en administrateur) : écrit les mesures chaque seconde tant que la page regarde.</summary>
        public static int RunHelper()
        {
            bool created;
            using (var m = new Mutex(true, @"Global\MyDashboard.Capteurs", out created))
            {
                if (!created) return 0;
                return LhmReader.Loop(DataFile, PingFile, 25, -1);
            }
        }

        /// <summary>Test : lit les capteurs pendant quelques secondes (il faut être administrateur).</summary>
        public static SensorSnapshot ReadOnce()
        {
            return LhmReader.Once();
        }

        /// <summary>Les capteurs en texte, ajoutés à la fiche copiée / enregistrée.</summary>
        public static string SensorsText(SensorSnapshot s)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== CAPTEURS (" + s.Time.ToString("HH:mm:ss") + ")");
            foreach (var g in Grouped(s))
            {
                sb.AppendLine("  " + g.Key);
                foreach (var v in g.Value) sb.AppendLine("    " + (TypeLabel(v.Type) + " · " + v.Name + " : ").PadRight(44) + Format(v));
            }
            sb.AppendLine();
            return sb.ToString();
        }

        /// <summary>--capteurs-test f : charge la bibliothèque rangée dans l'exe et lit ce qui est lisible (tout si administrateur).</summary>
        public static void SelfTest(string file)
        {
            var sb = new StringBuilder();
            int fails = 0;
            Action<bool, string> check = (ok, what) => { sb.AppendLine((ok ? "OK    " : "ÉCHEC ") + what); if (!ok) fails++; };
            bool admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
            sb.AppendLine("Administrateur : " + (admin ? "oui" : "non") + " · PawnIO installé : " + (PawnIoInstalled() ? "oui" : "non") + " · tâche : " + (TaskExists() ? "oui" : "non"));
            var sw = Stopwatch.StartNew();
            SensorSnapshot snap = null;
            try { snap = ReadOnce(); } catch (Exception ex) { sb.AppendLine("Exception : " + ex); }
            sb.AppendLine("Lecture en " + sw.ElapsedMilliseconds + " ms");
            check(snap != null && snap.Error == null, "bibliothèque LibreHardwareMonitor chargée depuis l'exe" + (snap != null && snap.Error != null ? " (" + snap.Error + ")" : ""));
            if (snap != null)
            {
                check(snap.Values.Count > 0, snap.Values.Count + " mesures lues");
                if (admin) check(snap.CpuTemp > 0, "température du processeur : " + snap.CpuTemp.ToString("0.0") + " °C");
                else sb.AppendLine("--    température du processeur : il faut être administrateur (" + (snap.CpuTemp > 0 ? snap.CpuTemp.ToString("0.0") + " °C" : "pas lue") + ")");
                var g = Grouped(snap);
                check(g.Count > 0, g.Count + " pièces avec des capteurs");
                // aller-retour JSON (comme entre le lecteur et la page)
                var js = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
                var back = js.Deserialize<SensorSnapshot>(js.Serialize(snap));
                check(back.Values.Count == snap.Values.Count && Math.Abs(back.CpuTemp - snap.CpuTemp) < 0.01, "mesures transmises en JSON sans perte");
            }
            // lecteur : boucle de 2 tours dans un dossier de test, s'arrête seul sans nouvelles de la page
            string dir = Path.Combine(Path.GetTempPath(), "MyDashboard-capteurs-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            string df = Path.Combine(dir, "capteurs.json"), pf = Path.Combine(dir, "capteurs.ping");
            File.WriteAllText(pf, DateTime.UtcNow.AddMinutes(-5).ToString("o"));
            sw.Restart();
            int rc = LhmReader.Loop(df, pf, 25, 5);
            check(rc == 0 && File.Exists(df), "lecteur : fichier de mesures écrit");
            check(sw.ElapsedMilliseconds < 8000, "lecteur : s'arrête seul quand la page ne donne plus de nouvelles (" + sw.ElapsedMilliseconds + " ms)");
            try { File.Delete(df); File.Delete(pf); Directory.Delete(dir); } catch { }
            if (snap != null && snap.Values.Count > 0) { sb.AppendLine(); sb.Append(SensorsText(snap)); }
            File.WriteAllText(file, (fails == 0 ? "TOUT BON" : fails + " ÉCHEC(S)") + Environment.NewLine + sb, Encoding.UTF8);
        }

        // ----------------------------------------------------------------- outils

        internal static string Run(string exe, string args, int timeout, out int code)
        {
            code = -1;
            try
            {
                var psi = new ProcessStartInfo(SysExe.Of(exe), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                using (var p = Process.Start(psi))
                {
                    var o = p.StandardOutput.ReadToEndAsync();
                    p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(timeout)) { try { p.Kill(); } catch { } return ""; }
                    code = p.ExitCode;
                    return o.Result;
                }
            }
            catch { return ""; }
        }

        /// <summary>Les mesures rangées pour l'affichage : (pièce, liste) dans un ordre lisible.</summary>
        public static List<KeyValuePair<string, List<SensorValue>>> Grouped(SensorSnapshot s)
        {
            var order = new[] { "Cpu", "Motherboard", "SuperIO", "Memory", "GpuNvidia", "GpuAmd", "GpuIntel", "Storage", "Psu", "Battery", "Cooler", "EmbeddedController" };
            var typeOrder = new[] { "Temperature", "Fan", "Control", "Power", "Voltage", "Clock", "Load", "Current", "Energy", "Data", "SmallData", "Throughput", "Factor", "Frequency", "Level", "TimeSpan", "Noise", "Conductivity", "Humidity", "Flow" };
            return s.Values.GroupBy(v => v.Hw + "|" + v.Kind)
                .OrderBy(g => { int i = Array.IndexOf(order, g.First().Kind); return i < 0 ? 99 : i; })
                .Select(g => new KeyValuePair<string, List<SensorValue>>(g.First().Hw,
                    g.OrderBy(v => { int i = Array.IndexOf(typeOrder, v.Type); return i < 0 ? 99 : i; }).ToList()))
                .ToList();
        }

        public static string TypeLabel(string t)
        {
            switch (t)
            {
                case "Temperature": return "Températures";
                case "Fan": return "Ventilateurs";
                case "Control": return "Réglage des ventilateurs";
                case "Power": return "Consommation";
                case "Voltage": return "Tensions";
                case "Clock": return "Fréquences";
                case "Load": return "Charge";
                case "Current": return "Courant";
                case "Data": case "SmallData": return "Données";
                case "Throughput": return "Débit";
                default: return t;
            }
        }

        public static string Format(SensorValue v)
        {
            var fr = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
            double x = v.Value;
            switch (v.Type)
            {
                case "Temperature": return x.ToString("0.0", fr) + " °C";
                case "Fan": return Math.Round(x) + " tr/min";
                case "Control": case "Load": case "Level": return x.ToString("0", fr) + " %";
                case "Power": return x.ToString(x < 10 ? "0.0" : "0", fr) + " W";
                case "Voltage": return x.ToString("0.000", fr) + " V";
                case "Clock": return Math.Round(x) + " MHz";
                case "Current": return x.ToString("0.0", fr) + " A";
                case "Data": return x.ToString("0.0", fr) + " Go";
                case "SmallData": return x.ToString("0", fr) + " Mo";
                case "Throughput": return (x / 1048576).ToString("0.0", fr) + " Mo/s";
                case "Frequency": return x.ToString("0", fr) + " Hz";
                default: return x.ToString("0.##", fr);
            }
        }
    }

    /// <summary>Le seul endroit qui touche aux types de LibreHardwareMonitor (chargés depuis l'exe au premier appel).</summary>
    static class LhmReader
    {
        static LibreHardwareMonitor.Hardware.Computer Open()
        {
            var c = new LibreHardwareMonitor.Hardware.Computer
            {
                IsCpuEnabled = true, IsMotherboardEnabled = true, IsMemoryEnabled = true, IsGpuEnabled = true,
                IsStorageEnabled = true, IsControllerEnabled = true, IsPsuEnabled = true, IsBatteryEnabled = true
            };
            c.Open();
            return c;
        }

        static SensorSnapshot Read(LibreHardwareMonitor.Hardware.Computer c)
        {
            var s = new SensorSnapshot { Time = DateTime.Now };
            foreach (var hw in c.Hardware) Collect(hw, s, 0);
            // température du processeur : Tctl/Tdie (AMD) ou Package (Intel), sinon la plus haute des cœurs
            var cpuT = s.Values.Where(v => v.Kind == "Cpu" && v.Type == "Temperature").ToList();
            var best = cpuT.FirstOrDefault(v => v.Name.IndexOf("Tctl", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? cpuT.FirstOrDefault(v => v.Name.IndexOf("Package", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? cpuT.FirstOrDefault(v => v.Name.IndexOf("Max", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? cpuT.OrderByDescending(v => v.Value).FirstOrDefault();
            if (best != null) s.CpuTemp = best.Value;
            var pw = s.Values.FirstOrDefault(v => v.Kind == "Cpu" && v.Type == "Power" && v.Name.IndexOf("Package", StringComparison.OrdinalIgnoreCase) >= 0);
            if (pw != null) s.CpuPower = pw.Value;
            return s;
        }

        static void Collect(LibreHardwareMonitor.Hardware.IHardware hw, SensorSnapshot s, int depth)
        {
            try { hw.Update(); } catch { }
            foreach (var sn in hw.Sensors)
            {
                if (!sn.Value.HasValue) continue;
                float v = sn.Value.Value;
                if (float.IsNaN(v) || float.IsInfinity(v)) continue;
                // pas des mesures : seuils et résolution des sondes de la RAM
                if (sn.Name.IndexOf("Limit", StringComparison.OrdinalIgnoreCase) >= 0 || sn.Name.IndexOf("Resolution", StringComparison.OrdinalIgnoreCase) >= 0
                    || sn.Name.StartsWith("Warning ", StringComparison.OrdinalIgnoreCase) || sn.Name.StartsWith("Critical ", StringComparison.OrdinalIgnoreCase)) continue;   // + seuils d'alerte des SSD NVMe
                // ventilateur pas branché, sonde absente : toujours à zéro
                var st = sn.SensorType.ToString();
                if ((st == "Fan" || st == "Temperature") && v == 0 && (!sn.Max.HasValue || sn.Max.Value == 0)) continue;
                var kind = hw.HardwareType.ToString();
                if (depth > 0 && hw.Parent != null && hw.Parent.HardwareType.ToString() == "Motherboard") kind = "SuperIO";
                s.Values.Add(new SensorValue
                {
                    Hw = hw.Name, Kind = kind, Name = sn.Name, Type = sn.SensorType.ToString(), Value = v,
                    Max = sn.Max.HasValue ? sn.Max.Value : double.NaN
                });
            }
            if (depth < 3) foreach (var sub in hw.SubHardware) Collect(sub, s, depth + 1);
        }

        public static SensorSnapshot Once()
        {
            LibreHardwareMonitor.Hardware.Computer c = null;
            try
            {
                c = Open();
                Read(c);
                Thread.Sleep(1200);   // certaines mesures (charge, puissance) ont besoin de deux lectures
                return Read(c);
            }
            catch (Exception ex) { return new SensorSnapshot { Time = DateTime.Now, Error = ex.GetBaseException().Message }; }
            finally { if (c != null) try { c.Close(); } catch { } }
        }

        /// <summary>Boucle du lecteur : s'arrête quand la page ne donne plus de nouvelles depuis idleSeconds.</summary>
        public static int Loop(string dataFile, string pingFile, int idleSeconds, int maxLoops)
        {
            LibreHardwareMonitor.Hardware.Computer c = null;
            var js = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dataFile));
                c = Open();
                for (int n = 0; maxLoops < 0 || n < maxLoops; n++)
                {
                    var s = Read(c);
                    string tmp = dataFile + ".tmp";
                    File.WriteAllText(tmp, js.Serialize(s), Encoding.UTF8);
                    try { if (File.Exists(dataFile)) File.Replace(tmp, dataFile, null); else File.Move(tmp, dataFile); }
                    catch { try { File.Copy(tmp, dataFile, true); File.Delete(tmp); } catch { } }
                    DateTime ping;
                    try { ping = DateTime.Parse(File.ReadAllText(pingFile), null, System.Globalization.DateTimeStyles.RoundtripKind).ToLocalTime(); }
                    catch { ping = DateTime.MinValue; }
                    if ((DateTime.Now - ping).TotalSeconds > idleSeconds) break;
                    Thread.Sleep(1000);
                }
                return 0;
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(dataFile, js.Serialize(new SensorSnapshot { Time = DateTime.Now, Error = ex.GetBaseException().Message }), Encoding.UTF8); } catch { }
                Program.LogError("Mon PC : lecteur de capteurs", ex);
                return 1;
            }
            finally { if (c != null) try { c.Close(); } catch { } }
        }
    }

    /// <summary>Les DLL de LibreHardwareMonitor sont rangées dans l'exe (ressources « MyDashboard.lib.&lt;nom&gt;.dll »).</summary>
    public static class EmbeddedLibs
    {
        static readonly Dictionary<string, Assembly> loaded = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);

        public static void Install() { AppDomain.CurrentDomain.AssemblyResolve += Resolve; }

        static Assembly Resolve(object sender, ResolveEventArgs e)
        {
            string name = new AssemblyName(e.Name).Name;
            lock (loaded)
            {
                Assembly a;
                if (loaded.TryGetValue(name, out a)) return a;
                using (var s = typeof(EmbeddedLibs).Assembly.GetManifestResourceStream("MyDashboard.lib." + name + ".dll"))
                {
                    if (s == null) return null;
                    var ms = new MemoryStream();
                    s.CopyTo(ms);
                    a = Assembly.Load(ms.ToArray());
                    loaded[name] = a;
                    return a;
                }
            }
        }
    }
}
