using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace MyDashboard.MonPcApp
{
    /// <summary>Un instant enregistré : secondes depuis le début, valeurs par clé (cpu.temp, gpu.temp, fan.CPU Fan…).</summary>
    public class TempPoint
    {
        public double T;
        public Dictionary<string, double> V = new Dictionary<string, double>();
        public string App;
    }

    /// <summary>Un enregistrement (une partie) : fichier .jsonl dans monpc\suivi.</summary>
    public class TempSession
    {
        public string File;
        public DateTime Start;
        public string Label = "";
        public bool Auto;
        public List<TempPoint> Points = new List<TempPoint>();
        public double Duration { get { return Points.Count == 0 ? 0 : Points[Points.Count - 1].T; } }
        public string Name
        {
            get
            {
                var fr = CultureInfo.GetCultureInfo("fr-FR");
                string d = Start.Date == DateTime.Today ? "Aujourd'hui" : Start.Date == DateTime.Today.AddDays(-1) ? "Hier" : Start.ToString("ddd d MMM", fr);
                return d + " " + Start.ToString("HH:mm") + (string.IsNullOrEmpty(Label) ? "" : " · " + Label) + " · " + TempRecorder.Dur(Duration);
            }
        }
    }

    public class TempStats
    {
        public double CpuMax = -1, CpuAvg = -1, CpuP95 = -1, CpuOver85 = 0, CpuOver90 = 0, CpuPowerMax = -1;
        public double GpuMax = -1, GpuAvg = -1, HotMax = -1, HotGap = -1, GpuPowerMax = -1;
        public double CaseAvg = -1, CaseMax = -1, VrmMax = -1, RamMax = -1, SsdMax = -1;
        public double CpuFanHot = -1, CpuFanMax = -1, DegPerWatt = -1;
        public string CpuFanName;
        public List<SpecAdvice> Advice = new List<SpecAdvice>();
    }

    /// <summary>
    /// Enregistre les températures (et ventilateurs, consommation) toutes les 2 s, même page fermée ou MyDashboard rangé.
    /// Peut démarrer tout seul quand un jeu plein écran est au premier plan, et s'arrêter quand on le quitte.
    /// </summary>
    public static class TempRecorder
    {
        public static string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard", "monpc", "suivi");
        static string SettingsFile { get { return Path.Combine(Path.GetDirectoryName(Dir), "suivi-reglages.json"); } }

        public class Prefs { public bool AutoRecord { get; set; } }
        static Prefs prefs;
        public static bool AutoRecord
        {
            get { if (prefs == null) prefs = Json.Load<Prefs>(SettingsFile) ?? new Prefs(); return prefs.AutoRecord; }
            set { if (prefs == null) prefs = new Prefs(); prefs.AutoRecord = value; Json.Save(SettingsFile, prefs); EnsureWatch(); }
        }

        static readonly object gate = new object();
        static Timer timer, watch;
        static TempSession current;
        static DateTime startedAt, lastGame = DateTime.MinValue, gameSince = DateTime.MinValue;
        static int idleNoData;
        const double MaxHours = 6;

        /// <summary>Appelé (sur un fil quelconque) à chaque nouveau point, au début et à la fin.</summary>
        public static event Action Changed;

        public static bool Recording { get { return current != null; } }
        public static TempSession Current { get { return current; } }
        public static bool CurrentIsAuto { get { var c = current; return c != null && c.Auto; } }

        public static void Start(bool auto, string label)
        {
            lock (gate)
            {
                if (current != null) return;
                Directory.CreateDirectory(Dir);
                startedAt = DateTime.Now;
                current = new TempSession { Start = startedAt, Auto = auto, Label = label ?? "", File = Path.Combine(Dir, startedAt.ToString("yyyy-MM-dd_HH-mm-ss") + ".jsonl") };
                var head = new Dictionary<string, object> { { "start", startedAt.ToString("o") }, { "label", current.Label }, { "auto", auto } };
                File.AppendAllText(current.File, new JavaScriptSerializer().Serialize(head) + "\n", Encoding.UTF8);
                idleNoData = 0;
                timer = new Timer(Tick, null, 0, 2000);
            }
            Raise();
        }

        public static void Stop()
        {
            TempSession done;
            lock (gate)
            {
                if (current == null) return;
                if (timer != null) { timer.Dispose(); timer = null; }
                done = current;
                current = null;
                // trop court pour servir à quelque chose : pas gardé
                try { if (done.Points.Count < 5) File.Delete(done.File); } catch { }
            }
            Raise();
        }

        static void Raise() { var h = Changed; if (h != null) try { h(); } catch { } }

        // ----------------------------------------------------------------- alerte de surchauffe

        public const double CpuHot = 96, GpuHot = 88;   // au-dessus de ce que les puces tiennent normalement en jeu
        const double HotSeconds = 60;
        static TempSession hotSession; static double cpuHotFrom = -1, gpuHotFrom = -1; static bool cpuWarned, gpuWarned;

        /// <summary>Une minute d'affilée trop chaude pendant l'enregistrement : une alerte par composant et par séance.</summary>
        static void CheckHot(TempSession s, TempPoint p)
        {
            if (hotSession != s) { hotSession = s; cpuHotFrom = gpuHotFrom = -1; cpuWarned = gpuWarned = false; }
            double v;
            bool cpu = p.V.TryGetValue("cpu.temp", out v) && v >= CpuHot; double cpuV = cpu ? v : 0;
            bool gpu = p.V.TryGetValue("gpu.temp", out v) && v >= GpuHot; double gpuV = gpu ? v : 0;
            cpuHotFrom = cpu ? (cpuHotFrom < 0 ? p.T : cpuHotFrom) : -1;
            gpuHotFrom = gpu ? (gpuHotFrom < 0 ? p.T : gpuHotFrom) : -1;
            string during = string.IsNullOrEmpty(s.Label) ? "" : "Pendant " + s.Label + ", d";
            if (cpu && !cpuWarned && p.T - cpuHotFrom >= HotSeconds) { cpuWarned = true; Hot("Processeur à " + Math.Round(cpuV) + " °C", (during.Length > 0 ? during : "D") + "epuis plus d'une minute. Regarde « Mon PC » › « Suivi en jeu »."); }
            if (gpu && !gpuWarned && p.T - gpuHotFrom >= HotSeconds) { gpuWarned = true; Hot("Carte graphique à " + Math.Round(gpuV) + " °C", (during.Length > 0 ? during : "D") + "epuis plus d'une minute. Regarde « Mon PC » › « Suivi en jeu »."); }
        }

        static void Hot(string title, string text)
        {
            var app = System.Windows.Application.Current;
            if (app == null) return;
            app.Dispatcher.BeginInvoke(new Action(() => { if (Shell.Current != null && !Shell.Current.Still) Shell.Current.Notify(title, text, "monpc"); }));
        }

        static void Tick(object _)
        {
            TempSession s = current;
            if (s == null) return;
            try
            {
                Sensors.Ping();
                var snap = Sensors.Latest();
                if (snap == null || snap.Values.Count == 0)
                {
                    // lecteur de capteurs absent depuis 2 minutes : on arrête proprement
                    if (++idleNoData > 60) { Stop(); }
                    return;
                }
                idleNoData = 0;
                var p = new TempPoint { T = Math.Round((DateTime.Now - s.Start).TotalSeconds, 1), V = Extract(snap) };
                string fg; bool game = FullscreenApp(out fg);
                p.App = game ? fg : null;
                if (p.V.Count == 0) return;
                var line = new Dictionary<string, object> { { "t", p.T }, { "v", p.V } };
                if (p.App != null) line["app"] = p.App;
                lock (gate)
                {
                    if (current != s) return;
                    s.Points.Add(p);
                    if (string.IsNullOrEmpty(s.Label) && p.App != null)
                    {
                        s.Label = p.App;
                        line["label"] = p.App;
                    }
                    File.AppendAllText(s.File, new JavaScriptSerializer().Serialize(line) + "\n", Encoding.UTF8);
                }
                CheckHot(s, p);
                if ((DateTime.Now - s.Start).TotalHours >= MaxHours) Stop();
                Raise();
            }
            catch (Exception ex) { Program.LogError("Mon PC : enregistrement des températures", ex); }
        }

        // ----------------------------------------------------------------- démarrage automatique

        /// <summary>Lance (ou arrête) la surveillance du jeu au premier plan selon le réglage.</summary>
        public static void EnsureWatch()
        {
            lock (gate)
            {
                bool want = AutoRecord;
                if (want && watch == null) watch = new Timer(Watch, null, 5000, 5000);
                if (!want && watch != null) { watch.Dispose(); watch = null; }
            }
        }

        static bool? activeCache; static DateTime activeAt;

        static void Watch(object _)
        {
            try
            {
                if (activeCache == null || (DateTime.Now - activeAt).TotalMinutes > 10) { activeCache = Sensors.IsActive(); activeAt = DateTime.Now; }
                if (activeCache != true) return;
                string app; bool game = FullscreenApp(out app);
                if (game) { lastGame = DateTime.Now; if (gameSince == DateTime.MinValue) gameSince = DateTime.Now; }
                else gameSince = DateTime.MinValue;
                // un jeu plein écran depuis 30 s : on enregistre
                if (!Recording && game && (DateTime.Now - gameSince).TotalSeconds >= 30) Start(true, app);
                // enregistrement automatique : plus de jeu depuis 3 minutes, on arrête
                else if (Recording && CurrentIsAuto && (DateTime.Now - lastGame).TotalMinutes >= 3) Stop();
            }
            catch { }
        }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

        static readonly string[] NotGames = { "explorer", "mydashboard", "chrome", "msedge", "firefox", "opera", "opera_gx", "brave", "vivaldi", "vlc", "mpc-hc64", "mpc-hc", "mpc-be64",
            "potplayermini64", "wmplayer", "video.ui", "applicationframehost", "discord", "obs64", "powerpnt", "searchhost", "startmenuexperiencehost", "lockapp", "shellexperiencehost", "textinputhost" };

        /// <summary>Vrai si la fenêtre au premier plan couvre tout son écran (jeu plein écran ou sans bordure) et n'est pas un navigateur, un lecteur vidéo…</summary>
        public static bool FullscreenApp(out string label) { int pid; return FullscreenApp(out label, out pid); }

        public static bool FullscreenApp(out string label, out int gamePid)
        {
            label = null; gamePid = 0;
            var h = GetForegroundWindow();
            if (h == IntPtr.Zero || h == GetShellWindow() || h == GetDesktopWindow()) return false;
            RECT r; if (!GetWindowRect(h, out r)) return false;
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!GetMonitorInfo(MonitorFromWindow(h, 2), ref mi)) return false;
            if (r.L > mi.rcMonitor.L || r.T > mi.rcMonitor.T || r.R < mi.rcMonitor.R || r.B < mi.rcMonitor.B) return false;
            uint pid; GetWindowThreadProcessId(h, out pid);
            gamePid = (int)pid;
            try
            {
                using (var p = Process.GetProcessById((int)pid))
                {
                    string n = p.ProcessName;
                    if (NotGames.Contains(n.ToLowerInvariant())) return false;
                    string t = null;
                    try { t = p.MainModule.FileVersionInfo.FileDescription; } catch { }
                    if (string.IsNullOrWhiteSpace(t)) t = p.MainWindowTitle;
                    if (string.IsNullOrWhiteSpace(t)) t = n;
                    label = t.Trim();
                    if (label.Length > 40) label = label.Substring(0, 40);
                    return true;
                }
            }
            catch { return false; }
        }

        // ----------------------------------------------------------------- des capteurs aux séries

        /// <summary>Les valeurs utiles d'une mesure des capteurs, rangées par clé stable.</summary>
        public static Dictionary<string, double> Extract(SensorSnapshot s)
        {
            var d = new Dictionary<string, double>();
            Action<string, double> put = (k, v) => { if (v > 0 && !double.IsNaN(v) && !double.IsInfinity(v)) d[k] = Math.Round(v, 1); };
            put("cpu.temp", s.CpuTemp);
            put("cpu.power", s.CpuPower);
            var load = s.Values.FirstOrDefault(v => v.Kind == "Cpu" && v.Type == "Load" && v.Name == "CPU Total");
            if (load != null) put("cpu.load", load.Value);

            // la carte graphique qui compte : NVIDIA, sinon une AMD / Intel qui n'est pas la puce du processeur
            var gpus = s.Values.Where(v => v.Kind.StartsWith("Gpu")).GroupBy(v => v.Hw).ToList();
            var gpu = gpus.FirstOrDefault(g => g.First().Kind == "GpuNvidia")
                ?? gpus.FirstOrDefault(g => !IsIntegrated(g.Key)) ?? gpus.FirstOrDefault();
            if (gpu != null)
            {
                var core = gpu.FirstOrDefault(v => v.Type == "Temperature" && v.Name.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0) ?? gpu.FirstOrDefault(v => v.Type == "Temperature");
                if (core != null) put("gpu.temp", core.Value);
                var hot = gpu.FirstOrDefault(v => v.Type == "Temperature" && v.Name.IndexOf("Hot", StringComparison.OrdinalIgnoreCase) >= 0);
                if (hot != null) put("gpu.hot", hot.Value);
                var gl = gpu.FirstOrDefault(v => v.Type == "Load" && v.Name == "GPU Core");
                if (gl != null) put("gpu.load", gl.Value);
                var gp = gpu.FirstOrDefault(v => v.Type == "Power");
                if (gp != null) put("gpu.power", gp.Value);
                foreach (var f in gpu.Where(v => v.Type == "Fan")) put("fan." + (f.Name.StartsWith("GPU") ? f.Name : "GPU " + f.Name), f.Value + 0.0001);
            }
            var sio = s.Values.Where(v => v.Kind == "SuperIO").ToList();
            var cs = sio.FirstOrDefault(v => v.Type == "Temperature" && v.Name == "System") ?? sio.FirstOrDefault(v => v.Type == "Temperature" && v.Name.IndexOf("System", StringComparison.OrdinalIgnoreCase) >= 0);
            if (cs != null) put("case.temp", cs.Value);
            var vrm = sio.FirstOrDefault(v => v.Type == "Temperature" && v.Name.IndexOf("VRM", StringComparison.OrdinalIgnoreCase) >= 0);
            if (vrm != null) put("vrm.temp", vrm.Value);
            foreach (var f in sio.Where(v => v.Type == "Fan")) put("fan." + f.Name, f.Value + 0.0001);   // 0 tr/min gardé (ventilateur arrêté)
            var ram = s.Values.Where(v => v.Kind == "Memory" && v.Type == "Temperature").Select(v => v.Value).DefaultIfEmpty(0).Max();
            put("ram.temp", ram);
            var ssd = s.Values.Where(v => v.Kind == "Storage" && v.Type == "Temperature").Select(v => v.Value).DefaultIfEmpty(0).Max();
            put("ssd.temp", ssd);
            return d;
        }

        static bool IsIntegrated(string name)
        {
            return name.IndexOf("(TM) Graphics", StringComparison.OrdinalIgnoreCase) >= 0 || name.EndsWith("Radeon Graphics", StringComparison.OrdinalIgnoreCase)
                || name.IndexOf("UHD Graphics", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Iris", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // ----------------------------------------------------------------- fichiers

        public static List<string> SessionFiles()
        {
            try { return Directory.Exists(Dir) ? Directory.GetFiles(Dir, "*.jsonl").OrderByDescending(f => f).ToList() : new List<string>(); }
            catch { return new List<string>(); }
        }

        public static TempSession Load(string file)
        {
            var c = current;
            if (c != null && string.Equals(c.File, file, StringComparison.OrdinalIgnoreCase))
                lock (gate) return new TempSession { File = c.File, Start = c.Start, Label = c.Label, Auto = c.Auto, Points = c.Points.ToList() };
            var s = new TempSession { File = file };
            var js = new JavaScriptSerializer();
            string[] lines;
            try
            {
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var r = new StreamReader(fs, Encoding.UTF8)) lines = r.ReadToEnd().Split('\n');
            }
            catch { return null; }
            foreach (var l in lines)
            {
                if (l.Trim().Length == 0) continue;
                Dictionary<string, object> o;
                try { o = js.Deserialize<Dictionary<string, object>>(l); } catch { continue; }   // dernière ligne coupée (PC éteint) : ignorée
                object x;
                if (o.TryGetValue("start", out x)) { DateTime st; if (DateTime.TryParse((string)x, null, DateTimeStyles.RoundtripKind, out st)) s.Start = st; }
                if (o.TryGetValue("label", out x) && x is string && ((string)x).Length > 0) s.Label = (string)x;
                if (o.TryGetValue("auto", out x) && x is bool) s.Auto = (bool)x;
                if (o.TryGetValue("t", out x))
                {
                    var p = new TempPoint { T = Convert.ToDouble(x, CultureInfo.InvariantCulture) };
                    object v;
                    if (o.TryGetValue("v", out v) && v is Dictionary<string, object>)
                        foreach (var kv in (Dictionary<string, object>)v) p.V[kv.Key] = Convert.ToDouble(kv.Value, CultureInfo.InvariantCulture);
                    if (o.TryGetValue("app", out x)) p.App = x as string;
                    s.Points.Add(p);
                }
            }
            if (s.Start == default(DateTime))
            {
                DateTime st;
                if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file), "yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out st)) s.Start = st;
            }
            return s;
        }

        public static string Dur(double sec)
        {
            var t = TimeSpan.FromSeconds(Math.Max(0, sec));
            return t.TotalHours >= 1 ? (int)t.TotalHours + " h " + t.Minutes.ToString("00") : t.TotalMinutes >= 1 ? (int)Math.Round(t.TotalMinutes) + " min" : (int)t.TotalSeconds + " s";
        }

        // ----------------------------------------------------------------- analyse

        static double Pct(List<double> l, double p)
        {
            if (l.Count == 0) return -1;
            var o = l.OrderBy(x => x).ToList();
            return o[Math.Min(o.Count - 1, (int)Math.Floor(p * o.Count))];
        }

        static List<double> Col(TempSession s, string k) { return s.Points.Where(p => p.V.ContainsKey(k)).Select(p => p.V[k]).ToList(); }

        /// <summary>Chiffres clés et conseils d'un enregistrement.</summary>
        public static TempStats Analyse(TempSession s)
        {
            var st = new TempStats();
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            Func<double, string> deg = v => Math.Round(v) + " °C";
            var cpu = Col(s, "cpu.temp");
            if (cpu.Count > 0)
            {
                st.CpuMax = cpu.Max(); st.CpuAvg = cpu.Average(); st.CpuP95 = Pct(cpu, 0.95);
                st.CpuOver85 = cpu.Count(x => x >= 85) / (double)cpu.Count; st.CpuOver90 = cpu.Count(x => x >= 90) / (double)cpu.Count;
            }
            var cpw = Col(s, "cpu.power"); if (cpw.Count > 0) st.CpuPowerMax = cpw.Max();
            var gpu = Col(s, "gpu.temp"); if (gpu.Count > 0) { st.GpuMax = gpu.Max(); st.GpuAvg = gpu.Average(); }
            var hot = Col(s, "gpu.hot"); if (hot.Count > 0) st.HotMax = hot.Max();
            var gaps = s.Points.Where(p => p.V.ContainsKey("gpu.hot") && p.V.ContainsKey("gpu.temp")).Select(p => p.V["gpu.hot"] - p.V["gpu.temp"]).ToList();
            if (gaps.Count > 0) st.HotGap = Pct(gaps, 0.9);
            var gpw = Col(s, "gpu.power"); if (gpw.Count > 0) st.GpuPowerMax = gpw.Max();
            var cas = Col(s, "case.temp"); if (cas.Count > 0) { st.CaseAvg = cas.Average(); st.CaseMax = cas.Max(); }
            var vrm = Col(s, "vrm.temp"); if (vrm.Count > 0) st.VrmMax = vrm.Max();
            var ram = Col(s, "ram.temp"); if (ram.Count > 0) st.RamMax = ram.Max();
            var ssd = Col(s, "ssd.temp"); if (ssd.Count > 0) st.SsdMax = ssd.Max();

            // ventilateur du processeur : « CPU Fan », sinon « Pump »
            var fanKeys = s.Points.SelectMany(p => p.V.Keys).Where(k => k.StartsWith("fan.")).Distinct().ToList();
            var cpuFan = fanKeys.FirstOrDefault(k => k.IndexOf("CPU", StringComparison.OrdinalIgnoreCase) >= 0 && Col(s, k).Max() > 100)
                ?? fanKeys.FirstOrDefault(k => k.IndexOf("Pump", StringComparison.OrdinalIgnoreCase) >= 0 && Col(s, k).Max() > 100);
            if (cpuFan != null)
            {
                st.CpuFanName = cpuFan.Substring(4);
                st.CpuFanMax = Col(s, cpuFan).Max();
                var hotMoments = s.Points.Where(p => p.V.ContainsKey(cpuFan) && p.V.ContainsKey("cpu.temp") && p.V["cpu.temp"] >= Math.Max(75, st.CpuP95 - 3)).Select(p => p.V[cpuFan]).ToList();
                if (hotMoments.Count > 0) st.CpuFanHot = hotMoments.Average();
            }
            // degrés au-dessus de l'air du boîtier par watt consommé : qualité du refroidissement du processeur
            var dpw = s.Points.Where(p => p.V.ContainsKey("cpu.power") && p.V["cpu.power"] >= 40 && p.V.ContainsKey("cpu.temp") && p.V.ContainsKey("case.temp"))
                .Select(p => (p.V["cpu.temp"] - p.V["case.temp"]) / p.V["cpu.power"]).ToList();
            if (dpw.Count >= 5) st.DegPerWatt = Pct(dpw, 0.5);

            var a = st.Advice;
            Action<SpecTone, string, string> add = (t, ti, de) => a.Add(new SpecAdvice(t, "track", ti, de));
            if (st.CpuMax > 0)
            {
                if (st.CpuMax >= 95)
                    add(SpecTone.Fix, "Le processeur touche sa limite (" + deg(st.CpuMax) + ")", "À cette température il ralentit pour se protéger : tu perds des images par seconde. Il faut mieux le refroidir (voir les points dessous).");
                else if (st.CpuP95 >= 88 || st.CpuOver90 > 0.05)
                    add(SpecTone.Check, "Processeur très chaud en jeu (" + deg(st.CpuP95) + " la plupart du temps)", "Il est " + Math.Round(st.CpuOver85 * 100) + " % du temps au-dessus de 85 °C. Pas dangereux, mais il est près de sa limite (95 °C) : par grosse chaleur l'été, il ralentira.");
                else if (st.CpuP95 >= 75)
                    add(SpecTone.Info, "Processeur chaud mais dans les clous (" + deg(st.CpuP95) + ")", "Normal pour un processeur récent en jeu, il reste de la marge avant sa limite.");
                else
                    add(SpecTone.Good, "Processeur bien refroidi (" + deg(st.CpuP95) + " au plus fort)", "Rien à faire de ce côté.");
            }
            if (st.CaseAvg >= 45)
                add(SpecTone.Check, "Air chaud dans le boîtier (" + deg(st.CaseAvg) + " en moyenne)", "L'air autour des pièces est trop chaud, donc tout chauffe plus. Pistes : dépoussiérer les filtres, ajouter un ventilateur qui souffle à l'avant, vérifier que ceux de l'arrière et du haut aspirent bien vers l'extérieur.");
            else if (st.CaseAvg > 0 && st.CaseAvg < 38)
                add(SpecTone.Good, "Boîtier bien aéré (" + deg(st.CaseAvg) + " en moyenne)", "L'air du boîtier reste frais.");
            if (st.CpuP95 >= 85 && st.CpuFanHot > 0)
            {
                if (st.CpuFanHot < 1500)
                    add(SpecTone.Check, "Le ventilateur du processeur ne force pas (" + Math.Round(st.CpuFanHot) + " tr/min quand ça chauffe)", "Il pourrait tourner plus vite. Dans le BIOS (MSI : Hardware Monitor / Smart Fan), règle sa courbe pour qu'il accélère dès 70 °C.");
                else if (st.DegPerWatt >= 0.45)
                    add(SpecTone.Check, "Le ventirad n'arrive pas à suivre", "Le ventilateur tourne déjà vite (" + Math.Round(st.CpuFanHot) + " tr/min) et le processeur monte de " + st.DegPerWatt.ToString("0.00", fr) + " °C par watt au-dessus de l'air du boîtier. "
                        + "Pistes, dans l'ordre : vérifier le serrage du ventirad, refaire la pâte thermique, puis passer à un ventirad plus gros (double tour) ou un watercooling.");
            }
            if (st.GpuMax > 0)
            {
                if (st.GpuMax >= 85) add(SpecTone.Check, "Carte graphique chaude (" + deg(st.GpuMax) + ")", "Au-dessus de 83 °C elle baisse sa fréquence. Aération du boîtier et poussière dans ses ventilateurs à vérifier.");
                else add(SpecTone.Good, "Carte graphique au frais (" + deg(st.GpuMax) + " au plus)", "Rien à faire de ce côté.");
            }
            if (st.HotGap >= 22)
                add(SpecTone.Check, "Point chaud de la carte graphique loin du reste (+" + Math.Round(st.HotGap) + " °C)", "Un écart de plus de 20 °C entre le cœur et le point chaud montre souvent une pâte thermique sèche sur la carte graphique.");
            if (st.VrmMax >= 100) add(SpecTone.Check, "Étage d'alimentation de la carte mère chaud (" + deg(st.VrmMax) + ")", "Les VRM supportent la chaleur, mais un peu d'air sur la zone autour du processeur aide.");
            if (st.RamMax >= 60) add(SpecTone.Check, "RAM chaude (" + deg(st.RamMax) + ")", "La DDR5 devient instable vers 65-70 °C. Un peu de flux d'air sur les barrettes aide.");
            if (st.SsdMax >= 70) add(SpecTone.Check, "SSD chaud (" + deg(st.SsdMax) + ")", "Au-dessus de 70 °C un SSD NVMe ralentit. Un dissipateur sur le SSD règle ça.");
            return st;
        }

        // ----------------------------------------------------------------- tests

        /// <summary>--suivi-test f : analyse sur des données inventées, fichier aller-retour, lecture réelle des capteurs, jeu au premier plan.</summary>
        public static void SelfTest(string file)
        {
            var sb = new StringBuilder();
            int fails = 0;
            Action<bool, string> check = (ok, what) => { sb.AppendLine((ok ? "OK    " : "ÉCHEC ") + what); if (!ok) fails++; };
            Func<double, double, double, double, double, TempSession> fake = (cpuT, gpuT, fan, caseT, gap) =>
            {
                var s = new TempSession { Start = DateTime.Now };
                for (int i = 0; i < 300; i++)
                {
                    var p = new TempPoint { T = i * 2 };
                    double w = 0.85 + 0.15 * Math.Sin(i / 9.0);
                    p.V["cpu.temp"] = cpuT * w + 5; p.V["cpu.power"] = 85 * w; p.V["cpu.load"] = 40;
                    p.V["gpu.temp"] = gpuT * w; p.V["gpu.hot"] = gpuT * w + gap; p.V["case.temp"] = caseT;
                    p.V["fan.CPU Fan"] = fan; p.V["fan.System Fan #1"] = 900;
                    s.Points.Add(p);
                }
                return s;
            };
            Func<TempStats, string, bool> has = (st, word) => st.Advice.Any(x => x.Title.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0);
            var hotLowFan = Analyse(fake(88, 70, 1100, 40, 10));
            check(has(hotLowFan, "ne force pas"), "chaud + ventilateur lent → conseil sur la courbe du ventilateur");
            var hotFastFan = Analyse(fake(88, 70, 2300, 40, 10));
            check(has(hotFastFan, "ventirad"), "chaud + ventilateur rapide → conseil sur le ventirad (" + hotFastFan.DegPerWatt.ToString("0.00") + " °C/W)");
            var hotCase = Analyse(fake(80, 75, 1800, 50, 12));
            check(has(hotCase, "boîtier"), "boîtier à 50 °C → conseil d'aération");
            var cool = Analyse(fake(62, 60, 1200, 33, 10));
            check(cool.Advice.All(x => x.Tone == SpecTone.Good), "PC au frais → que des bonnes nouvelles");
            var gapS = Analyse(fake(70, 70, 1500, 35, 26));
            check(has(gapS, "point chaud"), "point chaud +26 °C → conseil pâte de la carte graphique");
            var limit = Analyse(fake(96, 70, 2000, 40, 10));
            check(limit.Advice.Any(x => x.Tone == SpecTone.Fix), "96 °C → à corriger");

            // fichier aller-retour (dossier de test), ligne coupée à la fin
            string keep = Dir;
            Dir = Path.Combine(Path.GetTempPath(), "MyDashboard-suivi-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                Directory.CreateDirectory(Dir);
                var src = fake(80, 70, 1500, 40, 10);
                string f = Path.Combine(Dir, "2026-01-02_03-04-05.jsonl");
                var js = new JavaScriptSerializer();
                var lines = new List<string> { js.Serialize(new Dictionary<string, object> { { "start", new DateTime(2026, 1, 2, 3, 4, 5).ToString("o") }, { "label", "" }, { "auto", true } }) };
                foreach (var p in src.Points) lines.Add(js.Serialize(new Dictionary<string, object> { { "t", p.T }, { "v", p.V }, { "app", "Rust" } }));
                lines.Add(js.Serialize(new Dictionary<string, object> { { "label", "Rust" } }));
                File.WriteAllText(f, string.Join("\n", lines) + "\n{\"t\":602,\"v\":{\"cpu.te", Encoding.UTF8);
                var back = Load(f);
                check(back != null && back.Points.Count == 300 && back.Label == "Rust" && back.Auto && back.Start.Hour == 3, "enregistrement relu (300 points, nom du jeu, ligne coupée ignorée)");
                check(back != null && Math.Abs(Analyse(back).CpuMax - Analyse(src).CpuMax) < 0.2, "mêmes chiffres après relecture");
                check(SessionFiles().Count == 1, "liste des enregistrements");
            }
            finally { try { Directory.Delete(Dir, true); } catch { } Dir = keep; }

            // capteurs réels (lecteur lancé par la tâche, si les capteurs sont activés)
            if (Sensors.IsActive())
            {
                SensorSnapshot snap = null;
                for (int i = 0; i < 16 && snap == null; i++) { Sensors.Ping(); snap = Sensors.Latest(); if (snap == null) Thread.Sleep(500); }
                check(snap != null, "lecteur de capteurs joint");
                if (snap != null)
                {
                    var v = Extract(snap);
                    sb.AppendLine("      " + string.Join(" · ", v.Select(kv => kv.Key + " " + kv.Value.ToString("0.#", CultureInfo.InvariantCulture))));
                    check(v.ContainsKey("cpu.temp"), "température du processeur extraite");
                    check(v.ContainsKey("gpu.temp"), "température de la carte graphique extraite");
                    check(v.Keys.Any(k => k.StartsWith("fan.")), "ventilateurs extraits");
                    check(v.ContainsKey("case.temp"), "température du boîtier extraite");
                }
            }
            else sb.AppendLine("--    capteurs pas activés : lecture réelle sautée");
            string app; bool g = FullscreenApp(out app);
            sb.AppendLine("--    premier plan : " + (g ? "jeu plein écran « " + app + " »" : "pas de jeu plein écran"));
            File.WriteAllText(file, (fails == 0 ? "TOUT BON" : fails + " ÉCHEC(S)") + Environment.NewLine + sb, Encoding.UTF8);
        }

        /// <summary>--suivi-record n : enregistre n secondes pour de vrai (sans fenêtre), pour vérifier.</summary>
        public static void RecordFor(int seconds, string label, string outFile)
        {
            Start(false, label);
            Thread.Sleep(seconds * 1000);
            var c = current;
            string f = c != null ? c.File : null;
            int n = c != null ? c.Points.Count : 0;
            Stop();
            File.WriteAllText(outFile, f + " " + n, Encoding.UTF8);
        }
    }
}
