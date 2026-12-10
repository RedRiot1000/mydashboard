using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;

namespace MyDashboard.RustDiagApp
{
    public class Sample
    {
        public DateTime Time;
        public bool HasGpu;
        public double Gpu, GpuMhz, MemMhz, GpuC, VramMo, VramTotalMo, SharedMo;
        public string Pstate = "";
        public ulong Reasons;
        public double Main, RustTotal, CpuFreq, RustGo, RamFreeMo, PagesIn, DiskMo, CpuTotal;
        public string Other = "";
        public double OtherPct;
        public string Mark = "";
        public bool HasNet;
        public double BoxMs, BoxLost, NetMs, NetLost;

        public double VramPct { get { return VramTotalMo > 0 ? VramMo / VramTotalMo * 100 : 0; } }
    }

    /// <summary>
    /// Mesure l'état du PC pendant une partie de n'importe quel jeu. Lit seulement les compteurs de Windows :
    /// ne touche jamais à la mémoire du jeu (rien que l'anti-triche puisse voir).
    /// Le jeu : un programme rangé dans un dossier de jeux (Steam, Epic, Riot…) ou une appli plein écran depuis ~6 s.
    /// </summary>
    public class Sampler
    {
        int gamePid, candidatePid, candidateSeen;
        string gameExe;
        Dictionary<int, double> lastThreads;
        Dictionary<int, KeyValuePair<string, double>> lastOthers;
        readonly HashSet<int> denied = new HashSet<int>();
        readonly Stopwatch clock = new Stopwatch();

        public bool Running { get; private set; }
        public bool WallpaperOpen { get; private set; }
        /// <summary>Nom lisible du jeu suivi (null : aucun).</summary>
        public string GameName { get; private set; }
        /// <summary>Nom du programme du jeu suivi (sans .exe).</summary>
        public string GameExe { get { return gameExe; } }
        /// <summary>Chemin du programme du jeu suivi, quand Windows le donne (sinon null).</summary>
        public string GamePath { get; private set; }

        /// <summary>Pour les tests : impose le programme à suivre.</summary>
        public int ForcePid;

        static bool Alive(int pid)
        {
            if (pid <= 0) return false;
            try { using (var p = Process.GetProcessById(pid)) return !p.HasExited; } catch { return false; }
        }

        /// <summary>Trouve le jeu en cours : on garde le même tant qu'il tourne (passer sur le bureau ne coupe pas la partie).</summary>
        void FindGame()
        {
            if (gamePid != 0 && Alive(gamePid)) return;
            gamePid = 0; gameExe = null; GameName = null; GamePath = null;
            int pid = 0; string label = null, path = null;
            if (ForcePid > 0 && Alive(ForcePid)) pid = ForcePid;
            if (pid == 0)
                try
                {
                    var w = CaptureApp.GameWatch.Find(CaptureApp.CapSettings.Get());
                    if (w != null) { pid = w.Pid; label = CaptureApp.Screens.Pretty(w.Exe); path = w.Path; }
                }
                catch { }
            if (pid == 0)
            {
                // une appli plein écran (hors navigateurs, vidéo…) : il faut la voir 3 fois de suite
                int fp; string fl;
                if (MonPcApp.TempRecorder.FullscreenApp(out fl, out fp) && fp > 0)
                {
                    if (fp == candidatePid) candidateSeen++; else { candidatePid = fp; candidateSeen = 1; }
                    if (candidateSeen >= 3) { pid = fp; label = fl; }
                }
                else { candidatePid = 0; candidateSeen = 0; }
            }
            if (pid == 0) return;
            try
            {
                using (var p = Process.GetProcessById(pid))
                {
                    gamePid = pid; gameExe = p.ProcessName;
                    GameName = string.IsNullOrWhiteSpace(label) ? p.ProcessName : label;
                    if (gameExe.Equals("RustClient", StringComparison.OrdinalIgnoreCase)) GameName = "Rust";
                    if (string.IsNullOrEmpty(path)) { try { path = p.MainModule.FileName; } catch { } }   // refusé pour certains jeux protégés : tant pis
                    GamePath = path;
                }
            }
            catch { gamePid = 0; }
        }

        static bool Exists(string name)
        {
            var found = Process.GetProcessesByName(name);
            foreach (var p in found) p.Dispose();
            return found.Length > 0;
        }

        /// <summary>Renvoie une mesure, ou null si le jeu est fermé ou si c'est la toute première lecture.</summary>
        public Sample Tick()
        {
            WallpaperOpen = Exists("wallpaper64") || Exists("wallpaper32");
            FindGame();
            Running = gamePid != 0;
            if (!Running) { lastThreads = null; lastOthers = null; return null; }

            var all = Process.GetProcesses();
            try
            {
                var game = all.FirstOrDefault(p => p.Id == gamePid);
                if (game == null) { Running = false; gamePid = 0; return null; }

                var threads = ReadThreads(game);
                var others = ReadOthers(all, game.Id);
                double seconds = clock.Elapsed.TotalSeconds;
                bool first = lastThreads == null;
                var prevThreads = lastThreads; var prevOthers = lastOthers;
                lastThreads = threads; lastOthers = others;
                clock.Restart();
                if (first) return null;

                var s = new Sample { Time = DateTime.Now, RustGo = Math.Round(game.WorkingSet64 / 1073741824.0, 1) };

                var use = threads.Where(t => prevThreads.ContainsKey(t.Key))
                                 .Select(t => (t.Value - prevThreads[t.Key]) / seconds * 100).ToList();
                if (use.Count > 0) { s.Main = Math.Round(use.Max()); s.RustTotal = Math.Round(use.Sum()); }

                foreach (var o in others)
                {
                    KeyValuePair<string, double> before;
                    if (!prevOthers.TryGetValue(o.Key, out before)) continue;
                    double pct = (o.Value.Value - before.Value) / seconds * 100;
                    if (pct > s.OtherPct) { s.OtherPct = Math.Round(pct); s.Other = o.Value.Key; }
                }

                ReadGpu(s);
                if (!s.HasGpu) ReadGpuWindows(s);
                ReadWindows(s);
                return s;
            }
            finally { foreach (var p in all) p.Dispose(); }
        }

        static Dictionary<int, double> ReadThreads(Process game)
        {
            var h = new Dictionary<int, double>();
            try
            {
                foreach (ProcessThread t in game.Threads)
                    try { h[t.Id] = t.TotalProcessorTime.TotalSeconds; } catch { }
            }
            catch { }
            return h;
        }

        Dictionary<int, KeyValuePair<string, double>> ReadOthers(Process[] all, int gameId)
        {
            var h = new Dictionary<int, KeyValuePair<string, double>>();
            int self = Process.GetCurrentProcess().Id;
            foreach (var p in all)
            {
                if (p.Id == gameId || p.Id == self || p.Id == 0 || denied.Contains(p.Id)) continue;
                try { h[p.Id] = new KeyValuePair<string, double>(p.ProcessName, p.TotalProcessorTime.TotalSeconds); }
                catch { denied.Add(p.Id); }
            }
            return h;
        }

        static void ReadGpu(Sample s)
        {
            try
            {
                var info = new ProcessStartInfo("nvidia-smi",
                    "--query-gpu=utilization.gpu,clocks.gr,clocks.mem,temperature.gpu,memory.used,memory.total,pstate,clocks_event_reasons.active --format=csv,noheader,nounits")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                using (var p = Process.Start(info))
                {
                    // nvidia-smi peut se figer (pilote planté, justement ce qu'on cherche) : jamais plus de 3 s
                    var read = p.StandardOutput.ReadLineAsync();
                    if (!read.Wait(3000)) { try { p.Kill(); } catch { } return; }
                    string line = read.Result;
                    p.WaitForExit(3000);
                    var f = (line ?? "").Split(',').Select(x => x.Trim()).ToArray();
                    if (f.Length < 8) return;
                    var c = CultureInfo.InvariantCulture;
                    s.Gpu = double.Parse(f[0], c); s.GpuMhz = double.Parse(f[1], c); s.MemMhz = double.Parse(f[2], c);
                    s.GpuC = double.Parse(f[3], c); s.VramMo = double.Parse(f[4], c); s.VramTotalMo = double.Parse(f[5], c);
                    s.Pstate = f[6];
                    if (f[7].StartsWith("0x")) s.Reasons = Convert.ToUInt64(f[7].Substring(2), 16);
                    s.HasGpu = true;
                }
            }
            catch { }
        }

        /// <summary>Carte graphique sans nvidia-smi (AMD, Intel) : occupation du moteur 3D d'après Windows.</summary>
        static void ReadGpuWindows(Sample s)
        {
            try
            {
                double sum = 0; bool any = false;
                foreach (var e in Wmi("SELECT Name, UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine"))
                {
                    var n = Convert.ToString(e["Name"]);
                    if (n == null || n.IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    sum += Convert.ToDouble(e["UtilizationPercentage"]); any = true;
                }
                if (any) { s.Gpu = Math.Min(100, Math.Round(sum)); s.HasGpu = true; }
            }
            catch { }
        }

        static IEnumerable<ManagementBaseObject> Wmi(string query)
        {
            using (var q = new ManagementObjectSearcher(query))
            using (var r = q.Get())
                return r.Cast<ManagementBaseObject>().ToList();
        }

        static void ReadWindows(Sample s)
        {
            try
            {
                var m = Wmi("SELECT AvailableMBytes, PagesInputPersec FROM Win32_PerfFormattedData_PerfOS_Memory").First();
                s.RamFreeMo = Convert.ToDouble(m["AvailableMBytes"]);
                s.PagesIn = Convert.ToDouble(m["PagesInputPersec"]);
            }
            catch { }
            try
            {
                var d = Wmi("SELECT DiskBytesPersec FROM Win32_PerfFormattedData_PerfDisk_PhysicalDisk WHERE Name='_Total'").First();
                s.DiskMo = Math.Round(Convert.ToDouble(d["DiskBytesPersec"]) / 1048576.0, 1);
            }
            catch { }
            try
            {
                var t = Wmi("SELECT PercentProcessorTime FROM Win32_PerfFormattedData_PerfOS_Processor WHERE Name='_Total'").First();
                s.CpuTotal = Convert.ToDouble(t["PercentProcessorTime"]);
            }
            catch { }
            try
            {
                var c = Wmi("SELECT PercentProcessorPerformance FROM Win32_PerfFormattedData_Counters_ProcessorInformation WHERE Name='_Total'").First();
                s.CpuFreq = Convert.ToDouble(c["PercentProcessorPerformance"]);
            }
            catch { }
            try
            {
                var g = Wmi("SELECT DedicatedUsage, SharedUsage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUAdapterMemory")
                    .OrderByDescending(x => Convert.ToDouble(x["DedicatedUsage"])).First();
                s.SharedMo = Math.Round(Convert.ToDouble(g["SharedUsage"]) / 1048576.0);
            }
            catch { }
        }
    }

    /// <summary>Écrit chaque mesure tout de suite dans un CSV, pour ne rien perdre si le PC plante.</summary>
    public class Recorder
    {
        public readonly string Path;

        public static string Folder
        {
            get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MyDashboard", "rustdiag", "Enregistrements"); }
        }

        public Recorder(string game)
        {
            Directory.CreateDirectory(Folder);
            var safe = new string((game ?? "jeu").Select(c => System.IO.Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray()).Trim();
            if (safe.Length == 0) safe = "jeu";
            if (safe.Length > 40) safe = safe.Substring(0, 40);
            Path = System.IO.Path.Combine(Folder, safe + "_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".csv");
            File.WriteAllText(Path, "Heure;Marque;GPU_pct;GPU_MHz;VRAM_MHz;GPU_C;VRAM_Mo;VRAM_debord_Mo;Pstate;GPU_raisons;Fil_principal_pct;Jeu_total_pct;CPU_freq_pct;Jeu_Go;RAM_dispo_Mo;Pages_lues_s;Disque_Mo_s;Autre_process;Autre_pct;Box_ms_max;Box_pertes;Internet_ms_max;Internet_pertes;CPU_total_pct\r\n", new UTF8Encoding(true));
        }

        public void Add(Sample s)
        {
            var v = new object[] { s.Time.ToString("HH:mm:ss"), s.Mark, s.Gpu, s.GpuMhz, s.MemMhz, s.GpuC, s.VramMo, s.SharedMo, s.Pstate,
                "0x" + s.Reasons.ToString("X"), s.Main, s.RustTotal, s.CpuFreq, s.RustGo, s.RamFreeMo, s.PagesIn, s.DiskMo, s.Other, s.OtherPct, s.BoxMs, s.BoxLost, s.NetMs, s.NetLost, s.CpuTotal };
            try { File.AppendAllText(Path, string.Join(";", v) + "\r\n", new UTF8Encoding(false)); } catch { }
        }
    }
}
