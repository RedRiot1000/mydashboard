using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace MyDashboard.SystemeApp
{
    /// <summary>Un programme (tous ses processus regroupés) dans le gestionnaire des tâches.</summary>
    public class ProcRow
    {
        public string Name = "", Label = "", Path;
        public List<int> Pids = new List<int>();
        public double Cpu;          // % de tout le processeur
        public long Ram;            // octets
        public double Disk;         // octets/s lus + écrits
        public double Net = -1;     // octets/s (-1 = inconnu : Trafic réseau ne tourne pas)
        public bool Protected;      // processus de Windows : pas de bouton Fermer
        public bool Window;
    }

    /// <summary>Lecture légère des processus : processeur, mémoire, disque, réseau (si Trafic réseau tourne). Droits normaux.</summary>
    public static class TaskSampler
    {
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long creation, out long exit, out long kernel, out long user);
        [StructLayout(LayoutKind.Sequential)] struct IO_COUNTERS { public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes; }
        [DllImport("kernel32.dll")] static extern bool GetProcessIoCounters(IntPtr h, out IO_COUNTERS io);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
        const uint QueryLimited = 0x1000;

        class Prev { public long Cpu; public ulong Io; public string Path, Label; }
        static Dictionary<int, Prev> prev = new Dictionary<int, Prev>();
        static DateTime prevAt;
        static readonly int Me = Process.GetCurrentProcess().Id;
        static readonly int MySession = Process.GetCurrentProcess().SessionId;
        static readonly string MyTools = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard") + "\\";   // ffmpeg de Capture, etc.

        public static readonly HashSet<string> Critical = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "idle", "system", "registry", "memory compression", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "lsaiso", "svchost", "dwm", "fontdrvhost",
            "explorer", "sihost", "ctfmon", "audiodg", "conhost", "msmpeng", "nissrv", "securityhealthservice", "searchhost", "startmenuexperiencehost", "shellexperiencehost",
            "runtimebroker", "taskhostw", "dllhost", "textinputhost", "applicationframehost", "lockapp", "wudfhost", "spoolsv", "securityhealthsystray", "mydashboard"
        };

        /// <summary>Une mesure (la première ne donne pas encore de processeur ni de disque).</summary>
        public static List<ProcRow> Sample()
        {
            var now = DateTime.Now;
            double secs = prevAt == DateTime.MinValue ? 0 : (now - prevAt).TotalSeconds;
            int cores = Environment.ProcessorCount;
            var next = new Dictionary<int, Prev>();
            var rows = new Dictionary<string, ProcRow>(StringComparer.OrdinalIgnoreCase);
            var net = new Dictionary<int, double>();
            var snap = TraficApp.Traffic.Running ? TraficApp.Traffic.Latest : null;
            if (snap != null) foreach (var np in snap.Procs) net[np.Pid] = (net.ContainsKey(np.Pid) ? net[np.Pid] : 0) + np.Down + np.Up;
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    int pid = p.Id;
                    if (pid == 0) continue;
                    string name = p.ProcessName;
                    Prev old; prev.TryGetValue(pid, out old);
                    var cur = new Prev();
                    if (old != null) { cur.Path = old.Path; cur.Label = old.Label; }
                    var h = OpenProcess(QueryLimited, false, pid);
                    if (h != IntPtr.Zero)
                    {
                        try
                        {
                            long c, e, k, u; if (GetProcessTimes(h, out c, out e, out k, out u)) cur.Cpu = k + u;
                            IO_COUNTERS io; if (GetProcessIoCounters(h, out io)) cur.Io = io.ReadBytes + io.WriteBytes;
                            if (old == null)
                            {
                                var sb = new StringBuilder(1024); int size = sb.Capacity;
                                if (QueryFullProcessImageName(h, 0, sb, ref size)) cur.Path = sb.ToString();
                            }
                        }
                        finally { CloseHandle(h); }
                    }
                    if (cur.Label == null)
                    {
                        cur.Label = name;
                        try { if (cur.Path != null) { var d = FileVersionInfo.GetVersionInfo(cur.Path).FileDescription; if (!string.IsNullOrWhiteSpace(d)) cur.Label = d.Trim(); } } catch { }
                        cur.Label = GameNames.Label(cur.Path, cur.Label);
                    }
                    next[pid] = cur;
                    ProcRow r;
                    if (!rows.TryGetValue(name, out r))
                    {
                        r = new ProcRow { Name = name, Label = cur.Label, Path = cur.Path };
                        r.Protected = p.SessionId != MySession || Critical.Contains(name) || pid == Me || (cur.Path != null && cur.Path.StartsWith(MyTools, StringComparison.OrdinalIgnoreCase));
                        rows[name] = r;
                    }
                    r.Pids.Add(pid);
                    try { r.Ram += p.WorkingSet64; } catch { }
                    try { if (p.MainWindowHandle != IntPtr.Zero) { r.Window = true; if (r.Label == r.Name) r.Label = cur.Label; } } catch { }
                    if (old != null && secs > 0.2)
                    {
                        if (cur.Cpu >= old.Cpu) r.Cpu += (cur.Cpu - old.Cpu) / 1e7 / secs / cores * 100;
                        if (cur.Io >= old.Io) r.Disk += (cur.Io - old.Io) / secs;
                    }
                    if (snap != null) { double n; if (net.TryGetValue(pid, out n)) r.Net = Math.Max(0, r.Net) + n; else if (r.Net < 0) r.Net = 0; }
                }
                catch { }
                finally { p.Dispose(); }
            }
            prev = next; prevAt = now;
            return rows.Values.ToList();
        }

        /// <summary>Ferme proprement (comme la croix de la fenêtre). Renvoie le nombre de fenêtres prévenues.</summary>
        public static int CloseGently(IEnumerable<int> pids)
        {
            int n = 0;
            foreach (var pid in pids)
                try { using (var p = Process.GetProcessById(pid)) if (p.MainWindowHandle != IntPtr.Zero && p.CloseMainWindow()) n++; } catch { }
            return n;
        }

        /// <summary>Arrête de force. Renvoie le nombre de processus arrêtés.</summary>
        public static int Kill(IEnumerable<int> pids)
        {
            int n = 0;
            foreach (var pid in pids)
                try { using (var p = Process.GetProcessById(pid)) { p.Kill(); n++; } } catch { }
            return n;
        }

        public static bool AnyAlive(IEnumerable<int> pids)
        {
            foreach (var pid in pids)
                try { using (var p = Process.GetProcessById(pid)) if (!p.HasExited) return true; } catch { }
            return false;
        }

        public static string Size(double b)
        {
            var fr = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
            if (b < 1024 * 1024) return (b / 1024).ToString("0", fr) + " Ko";
            if (b < 1024L * 1024 * 1024) return (b / 1048576).ToString("0", fr) + " Mo";
            return (b / 1073741824).ToString("0.0", fr) + " Go";
        }
        public static string Rate(double bps) { return bps < 1024 ? "0" : Size(bps) + "/s"; }
    }

    // ==================================================================== mode jeu

    public class GmApp { public string Name = "", Label = "", Path = ""; }
    public class GmSettings
    {
        public List<GmApp> Apps = new List<GmApp>();   // applis cochées
        public bool AutoRestore = true;                // remettre tout seul quand le jeu se ferme
        public bool Force = true;                      // arrêter aussi ce qui n'a pas de fenêtre
    }

    /// <summary>
    /// Mode jeu : ferme d'un clic les applis gourmandes choisies, retient où elles étaient, et les relance après
    /// (à la main, ou tout seul quand le jeu plein écran se ferme).
    /// </summary>
    public static class GameMode
    {
        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard", "systeme"); } }
        static string PrefsFile { get { return Path.Combine(Dir, "modejeu.json"); } }
        static string ActiveFile { get { return Path.Combine(Dir, "modejeu-actif.json"); } }
        static GmSettings settings;
        public static GmSettings Settings { get { if (settings == null) settings = Json.Load<GmSettings>(PrefsFile) ?? new GmSettings(); if (settings.Apps == null) settings.Apps = new List<GmApp>(); return settings; } }
        public static void SaveSettings() { Json.Save(PrefsFile, Settings); }

        static List<GmApp> closed;
        public static List<GmApp> Closed { get { if (closed == null) closed = Json.Load<List<GmApp>>(ActiveFile) ?? new List<GmApp>(); return closed; } }
        public static bool Active { get { return Closed.Count > 0; } }
        public static DateTime Since;
        public static long Freed;
        public static event Action Changed;
        public static bool NoSave;

        /// <summary>Applis connues pour manger de la mémoire ou de la connexion en fond.</summary>
        public static readonly string[][] Known =
        {
            new[] { "chrome", "Google Chrome" }, new[] { "msedge", "Microsoft Edge" }, new[] { "firefox", "Firefox" }, new[] { "opera", "Opera" }, new[] { "opera_gx", "Opera GX" }, new[] { "brave", "Brave" },
            new[] { "Spotify", "Spotify" }, new[] { "ms-teams", "Microsoft Teams" }, new[] { "Teams", "Microsoft Teams" }, new[] { "OneDrive", "OneDrive" }, new[] { "Dropbox", "Dropbox" },
            new[] { "GoogleDriveFS", "Google Drive" }, new[] { "EpicGamesLauncher", "Epic Games" }, new[] { "EADesktop", "EA app" }, new[] { "Battle.net", "Battle.net" },
            new[] { "Creative Cloud", "Adobe Creative Cloud" }, new[] { "iCUE", "Corsair iCUE" }, new[] { "Overwolf", "Overwolf" }, new[] { "Slack", "Slack" }, new[] { "WhatsApp", "WhatsApp" },
            new[] { "Telegram", "Telegram" }, new[] { "qbittorrent", "qBittorrent" }, new[] { "uTorrent", "µTorrent" }, new[] { "AdobeCollabSync", "Adobe Acrobat (synchro)" }
        };

        static void Raise() { var h = Changed; if (h != null) try { h(); } catch { } }

        /// <summary>Ferme les applis cochées qui tournent. Renvoie un résumé.</summary>
        public static string Activate()
        {
            var done = new List<GmApp>();
            long freed = 0;
            var groups = new List<List<int>>();
            foreach (var a in Settings.Apps)
            {
                var ps = Process.GetProcessesByName(a.Name);
                if (ps.Length == 0) continue;
                var pids = new List<int>();
                string path = a.Path;
                foreach (var p in ps)
                {
                    try { freed += p.WorkingSet64; pids.Add(p.Id); } catch { }
                    if (string.IsNullOrEmpty(path)) try { path = p.MainModule.FileName; } catch { }
                    p.Dispose();
                }
                if (!string.IsNullOrEmpty(path)) a.Path = path;
                done.Add(new GmApp { Name = a.Name, Label = a.Label, Path = a.Path });
                TaskSampler.CloseGently(pids);
                groups.Add(pids);
            }
            if (done.Count == 0) return "Aucune des applis cochées n'est ouverte.";
            // 5 s pour se fermer proprement, puis on arrête ce qui reste (applis de la zone de notification)
            for (int i = 0; i < 50 && groups.Any(TaskSampler.AnyAlive); i++) Thread.Sleep(100);
            int left = 0;
            foreach (var g in groups) if (TaskSampler.AnyAlive(g)) { if (Settings.Force) TaskSampler.Kill(g); else left++; }
            lock (Closed) { foreach (var d in done) if (!Closed.Any(c => c.Name.Equals(d.Name, StringComparison.OrdinalIgnoreCase))) Closed.Add(d); }
            Since = DateTime.Now; Freed = freed; gameSeen = false;
            if (!NoSave) { Json.Save(ActiveFile, Closed); SaveSettings(); }
            Raise();
            return done.Count + " appli" + (done.Count > 1 ? "s" : "") + " coupée" + (done.Count > 1 ? "s" : "") + " (" + string.Join(", ", done.Select(d => d.Label)) + "), environ " + TaskSampler.Size(freed) + " de mémoire libérée."
                + (left > 0 ? " " + left + " ne s'est pas fermée (sans fenêtre) : coche « Arrêter aussi les applis sans fenêtre »." : "");
        }

        /// <summary>Lance un programme comme un double-clic (remplaçable pour les tests).</summary>
        public static Action<string> Launch = path => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = System.IO.Path.GetDirectoryName(path) }).Dispose();

        /// <summary>Relance ce qui a été coupé. Renvoie un résumé.</summary>
        public static string Restore()
        {
            List<GmApp> list;
            lock (Closed) { list = Closed.ToList(); Closed.Clear(); }
            if (!NoSave) try { File.Delete(ActiveFile); } catch { }
            var failed = new List<string>();
            int ok = 0;
            foreach (var a in list)
            {
                if (Process.GetProcessesByName(a.Name).Length > 0) { ok++; continue; }   // déjà relancée à la main
                try
                {
                    if (string.IsNullOrEmpty(a.Path) || !File.Exists(a.Path)) throw new Exception();
                    Launch(a.Path);
                    ok++;
                }
                catch { failed.Add(a.Label); }
            }
            Raise();
            return ok + " appli" + (ok > 1 ? "s" : "") + " relancée" + (ok > 1 ? "s" : "") + "." + (failed.Count > 0 ? " À relancer à la main : " + string.Join(", ", failed) + "." : "");
        }

        // ---- remise automatique à la fin de la partie
        static Timer watch;
        static bool gameSeen;
        static DateTime lastGame;

        public static void Init()
        {
            if (watch != null) return;
            watch = new Timer(_ => Watch(), null, 5000, 5000);
        }

        static void Watch()
        {
            try
            {
                if (!Active || !Settings.AutoRestore) return;
                string label;
                if (MonPcApp.TempRecorder.FullscreenApp(out label)) { gameSeen = true; lastGame = DateTime.Now; return; }
                if (gameSeen && (DateTime.Now - lastGame).TotalSeconds >= 90)
                {
                    gameSeen = false;
                    var msg = Restore();
                    var app = System.Windows.Application.Current;
                    if (app != null) app.Dispatcher.BeginInvoke(new Action(() => { if (Shell.Current != null && !Shell.Current.Still) Shell.Current.Notify("Fin du mode jeu", msg, "systeme"); }));
                }
            }
            catch { }
        }
    }
}
