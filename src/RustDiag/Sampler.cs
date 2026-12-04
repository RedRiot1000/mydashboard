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
        public double Main, RustTotal, CpuFreq, RustGo, RamFreeMo, PagesIn, DiskMo;
        public string Other = "";
        public double OtherPct;
        public string Mark = "";
        public bool HasNet;
        public double BoxMs, BoxLost, NetMs, NetLost;

        public double VramPct { get { return VramTotalMo > 0 ? VramMo / VramTotalMo * 100 : 0; } }
    }

    /// <summary>Mesure l'état du PC. Lit seulement les compteurs de Windows : ne touche jamais à la mémoire du jeu.</summary>
    public class Sampler
    {
        readonly string target;
        Dictionary<int, double> lastThreads;
        Dictionary<int, KeyValuePair<string, double>> lastOthers;
        readonly HashSet<int> denied = new HashSet<int>();
        readonly Stopwatch clock = new Stopwatch();

        public bool Running { get; private set; }
        public bool WallpaperOpen { get; private set; }

        public Sampler(string target) { this.target = target; }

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
            Running = Exists(target);
            if (!Running) { lastThreads = null; lastOthers = null; return null; }

            var all = Process.GetProcesses();
            try
            {
                var game = all.Where(p => p.ProcessName.Equals(target, StringComparison.OrdinalIgnoreCase))
                              .OrderByDescending(p => p.WorkingSet64).FirstOrDefault();
                if (game == null) { Running = false; return null; }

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

        public Recorder()
        {
            Directory.CreateDirectory(Folder);
            Path = System.IO.Path.Combine(Folder, "rust_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".csv");
            File.WriteAllText(Path, "Heure;Marque;GPU_pct;GPU_MHz;VRAM_MHz;GPU_C;VRAM_Mo;VRAM_debord_Mo;Pstate;GPU_raisons;Fil_principal_pct;Rust_total_pct;CPU_freq_pct;Rust_Go;RAM_dispo_Mo;Pages_lues_s;Disque_Mo_s;Autre_process;Autre_pct;Box_ms_max;Box_pertes;Internet_ms_max;Internet_pertes\r\n", new UTF8Encoding(true));
        }

        public void Add(Sample s)
        {
            var v = new object[] { s.Time.ToString("HH:mm:ss"), s.Mark, s.Gpu, s.GpuMhz, s.MemMhz, s.GpuC, s.VramMo, s.SharedMo, s.Pstate,
                "0x" + s.Reasons.ToString("X"), s.Main, s.RustTotal, s.CpuFreq, s.RustGo, s.RamFreeMo, s.PagesIn, s.DiskMo, s.Other, s.OtherPct, s.BoxMs, s.BoxLost, s.NetMs, s.NetLost };
            try { File.AppendAllText(Path, string.Join(";", v) + "\r\n", new UTF8Encoding(false)); } catch { }
        }
    }
}
