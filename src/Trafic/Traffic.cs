using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using MyDashboard.MonPcApp;

namespace MyDashboard.TraficApp
{
    public class NetRemote { public string Ip; public int Port; public long Bytes; }

    public class NetProc
    {
        public int Pid;
        public string Name, Desc;
        public double Down, Up;          // octets par seconde (dernière seconde)
        public long TotDown, TotUp;      // depuis le début de la surveillance
        public List<NetRemote> Remotes = new List<NetRemote>();
        public string Key { get { return Pid + "|" + Name; } }
        public string Label { get { return string.IsNullOrEmpty(Desc) ? Name : Desc; } }
    }

    public class NetSnapshot
    {
        public DateTime Time, Since;
        public string Error;
        public double Down, Up;
        public long TotDown, TotUp;
        public List<NetProc> Procs = new List<NetProc>();
    }

    /// <summary>Ce que les autres programmes ont fait sur la connexion pendant une partie.</summary>
    public class GameNetLog
    {
        public string Game;
        public DateTime Start, End;
        public long GameDown, GameUp;
        public List<NetProc> Others = new List<NetProc>();   // TotDown/TotUp = pendant la partie, Down/Up = pic par seconde
    }

    /// <summary>
    /// « Qui utilise ma connexion » : un lecteur lancé en administrateur (tâche planifiée créée une fois avec l'accord de Windows)
    /// écoute les compteurs réseau de Windows (ETW, fournisseur Microsoft-Windows-Kernel-Network, comme le Gestionnaire des tâches
    /// et le Moniteur de ressources) et écrit chaque seconde le débit de chaque programme. Aucun pilote, rien n'est bloqué ni modifié.
    /// </summary>
    public static class Traffic
    {
        public const string HelperFlag = "--trafic-lecteur";
        public const string ActivateFlag = "--trafic-activer";
        public const string DeactivateFlag = "--trafic-desactiver";
        const string TaskName = @"\MyDashboard\Trafic";

        internal static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard", "trafic"); } }
        public static string DataFile { get { return Path.Combine(Dir, "trafic.json"); } }
        static string PingFile { get { return Path.Combine(Dir, "trafic.ping"); } }
        static string LogFile { get { return Path.Combine(Dir, "parties.json"); } }
        static string PrefsFile { get { return Path.Combine(Dir, "reglages.json"); } }

        internal static void Wake() { Sensors.RunTask(TaskName); }
        public static bool TaskReady() { return Sensors.TaskExists(TaskName); }

        public static int RunActivate()
        {
            try { return Sensors.CreateTask(TaskName, HelperFlag, "MyDashboard : lit le débit réseau de chaque programme (page Trafic réseau), seulement quand la surveillance est allumée.") ? 0 : 3; }
            catch (Exception ex) { Program.LogError("Trafic : activation", ex); return 1; }
        }

        public static int RunDeactivate()
        {
            try { Sensors.DeleteTask(TaskName); return Sensors.TaskExists(TaskName) ? 2 : 0; }
            catch (Exception ex) { Program.LogError("Trafic : désactivation", ex); return 1; }
        }

        public static int RunHelper()
        {
            bool created;
            using (var m = new Mutex(true, @"Global\MyDashboard.Trafic", out created))
            {
                if (!created) return 0;
                return EtwReader.Loop(DataFile, PingFile, Frames.DataFile, Frames.PingFile, 15, -1);
            }
        }

        // ----------------------------------------------------------------- réglages

        public class Prefs
        {
            public bool Enabled { get; set; }
            public bool PauseInGames { get; set; }
            public bool Frames { get; set; }      // compter les images par seconde (widget de la Régie) ; éteint d'origine
            public Prefs() { PauseInGames = true; }
        }
        static Prefs prefs;
        public static Prefs Settings { get { if (prefs == null) prefs = Json.Load<Prefs>(PrefsFile) ?? new Prefs(); return prefs; } }
        public static void SaveSettings() { Json.Save(PrefsFile, Settings); }

        // ----------------------------------------------------------------- surveillance (dans MyDashboard, sans droits)

        static readonly object gate = new object();
        static Timer timer;
        static DateTime lastStart = DateTime.MinValue;
        public static NetSnapshot Latest;
        public static string PausedFor;          // nom du jeu si en pause
        public static readonly List<double[]> History = new List<double[]>();   // { secondes, réception, envoi } sur 2 min
        static GameNetLog game; static int gamePid; static Dictionary<string, long[]> gameBase; static DateTime lastGameSeen;
        public static event Action Changed;
        public static bool Running { get { return timer != null; } }

        public static void Start()
        {
            lock (gate) { if (timer == null) timer = new Timer(Tick, null, 0, 1000); }
        }

        public static void Stop()
        {
            lock (gate)
            {
                if (timer != null) { timer.Dispose(); timer = null; }
                Latest = null; PausedFor = null; lock (History) History.Clear();
                CloseGame(DateTime.Now);
            }
            try { File.Delete(PingFile); } catch { }   // le lecteur s'arrête seul dans les 15 s
            Raise();
        }

        static void Raise() { var h = Changed; if (h != null) try { h(); } catch { } }

        static void Tick(object _)
        {
            try
            {
                string label; int pid;
                bool isGame = TempRecorder.FullscreenApp(out label, out pid);
                if (isGame && Settings.PauseInGames)
                {
                    // prudence anti-triche : rien ne tourne pendant le jeu (le lecteur s'arrête seul faute de nouvelles)
                    lock (gate) { PausedFor = label; Latest = null; lock (History) History.Clear(); CloseGame(DateTime.Now); }
                    Raise();
                    return;
                }
                PausedFor = null;
                var snap = Pull();
                lock (gate)
                {
                    Latest = snap;
                    if (snap != null)
                    {
                        double t = (DateTime.Now - DateTime.Today).TotalSeconds;
                        lock (History)
                        {
                            History.Add(new[] { t, snap.Down, snap.Up });
                            while (History.Count > 0 && t - History[0][0] > 120) History.RemoveAt(0);
                        }
                        TrackGame(snap, isGame, label, pid, DateTime.Now);
                    }
                }
                Raise();
            }
            catch (Exception ex) { Program.LogError("Trafic : surveillance", ex); }
        }

        /// <summary>Signale qu'on regarde, relance le lecteur s'il dort, et lit ses dernières mesures (null si rien de frais).</summary>
        public static NetSnapshot Pull()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(PingFile, DateTime.UtcNow.ToString("o"));
                bool fresh = File.Exists(DataFile) && (DateTime.Now - File.GetLastWriteTime(DataFile)).TotalSeconds < 4;
                if (!fresh)
                {
                    if ((DateTime.Now - lastStart).TotalSeconds > 12) { lastStart = DateTime.Now; Sensors.RunTask(TaskName); }
                    return null;
                }
                string json = null;
                for (int i = 0; i < 3 && json == null; i++) { try { json = File.ReadAllText(DataFile, Encoding.UTF8); } catch (IOException) { Thread.Sleep(30); } }
                return json == null ? null : new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.Deserialize<NetSnapshot>(json);
            }
            catch { return null; }
        }

        // ----------------------------------------------------------------- pendant les parties

        /// <summary>Suit ce que les autres programmes font pendant qu'un jeu plein écran tourne (surveillance pas en pause).</summary>
        public static void TrackGame(NetSnapshot snap, bool isGame, string label, int pid, DateTime now)
        {
            if (isGame)
            {
                lastGameSeen = now;
                if (game == null || pid != gamePid)
                {
                    CloseGame(now);
                    game = new GameNetLog { Game = label, Start = now };
                    gamePid = pid;
                    gameBase = snap.Procs.ToDictionary(p => p.Key, p => new[] { p.TotDown, p.TotUp });
                }
            }
            if (game == null) return;
            foreach (var p in snap.Procs)
            {
                long[] b; if (!gameBase.TryGetValue(p.Key, out b)) { b = new long[] { 0, 0 }; gameBase[p.Key] = b; }
                if (p.Pid == gamePid) { game.GameDown = p.TotDown - b[0]; game.GameUp = p.TotUp - b[1]; continue; }
                var o = game.Others.FirstOrDefault(x => x.Key == p.Key);
                if (o == null) { o = new NetProc { Pid = p.Pid, Name = p.Name, Desc = p.Desc }; game.Others.Add(o); }
                o.TotDown = p.TotDown - b[0]; o.TotUp = p.TotUp - b[1];
                o.Down = Math.Max(o.Down, p.Down); o.Up = Math.Max(o.Up, p.Up);
            }
            game.End = now;
            if (!isGame && (now - lastGameSeen).TotalSeconds > 60) CloseGame(now);
        }

        static void CloseGame(DateTime now)
        {
            var g = game;
            game = null;
            if (g == null || (g.End - g.Start).TotalMinutes < 2) return;
            g.Others = g.Others.Where(o => o.TotDown + o.TotUp > 1 << 20).OrderByDescending(o => o.TotDown + o.TotUp).Take(8).ToList();
            var list = GameLogs();
            list.Insert(0, g);
            if (list.Count > 30) list.RemoveRange(30, list.Count - 30);
            Json.Save(LogFile, list);
        }

        public static List<GameNetLog> GameLogs() { return Json.Load<List<GameNetLog>>(LogFile) ?? new List<GameNetLog>(); }
        public static GameNetLog CurrentGame { get { return game; } }

        // ----------------------------------------------------------------- affichage

        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public static string Rate(double bps)
        {
            if (bps < 1024) return Math.Round(bps) + " o/s";
            if (bps < 1024 * 1024) return (bps / 1024).ToString(bps < 10240 ? "0.0" : "0", Fr) + " ko/s";
            return (bps / 1048576).ToString("0.0", Fr) + " Mo/s";
        }
        public static string Size(double b)
        {
            if (b < 1024 * 1024) return (b / 1024).ToString("0", Fr) + " ko";
            if (b < 1024L * 1024 * 1024) return (b / 1048576).ToString(b < 10485760 ? "0.0" : "0", Fr) + " Mo";
            return (b / 1073741824).ToString("0.00", Fr) + " Go";
        }

        static readonly Dictionary<string, string> hosts = new Dictionary<string, string>();
        /// <summary>Nom du serveur (DNS inverse, en fond, mis en cache) ; l'adresse en attendant.</summary>
        public static string Host(string ip)
        {
            lock (hosts)
            {
                string h;
                if (hosts.TryGetValue(ip, out h)) return h ?? ip;
                hosts[ip] = null;
            }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string name = null;
                try
                {
                    var t = Dns.GetHostEntryAsync(ip);
                    if (t.Wait(4000) && t.Result != null && !string.IsNullOrEmpty(t.Result.HostName) && t.Result.HostName != ip) name = Shorten(t.Result.HostName);
                }
                catch { }
                lock (hosts) hosts[ip] = name ?? ip;
            });
            return ip;
        }

        static string Shorten(string h)
        {
            var parts = h.TrimEnd('.').Split('.');
            if (parts.Length <= 3) return h.TrimEnd('.');
            return string.Join(".", parts.Skip(parts.Length - 3));
        }

        // ----------------------------------------------------------------- test

        /// <summary>--trafic-test f : journal des parties sur des données inventées, puis (si activé) lecture réelle avec un téléchargement de test.</summary>
        public static void SelfTest(string file, bool net = false)
        {
            var sb = new StringBuilder();
            int fails = 0;
            Action<bool, string> check = (ok, what) => { sb.AppendLine((ok ? "OK    " : "ÉCHEC ") + what); if (!ok) fails++; };

            // journal d'une partie : Steam télécharge pendant que le jeu tourne
            string keepLog = LogFile;
            var t0 = new DateTime(2026, 1, 1, 20, 0, 0);
            Func<int, NetSnapshot> snapAt = sec => new NetSnapshot
            {
                Procs = new List<NetProc>
                {
                    new NetProc { Pid = 100, Name = "RustClient", TotDown = sec * 50000L, TotUp = sec * 20000L, Down = 50000, Up = 20000 },
                    new NetProc { Pid = 200, Name = "steam", Desc = "Steam", TotDown = 5000000 + (sec > 60 ? (sec - 60) * 2000000L : 0), Down = sec > 60 ? 2000000 : 0 },
                    new NetProc { Pid = 300, Name = "Discord", TotDown = sec * 3000L, TotUp = sec * 3000L, Down = 3000, Up = 3000 },
                }
            };
            game = null;
            for (int sec = 0; sec <= 240; sec += 2) TrackGame(snapAt(sec), true, "Rust", 100, t0.AddSeconds(sec));
            var g = game;
            check(g != null && g.Game == "Rust", "partie suivie");
            if (g != null)
            {
                var steam = g.Others.FirstOrDefault(o => o.Name == "steam");
                check(steam != null && Math.Abs(steam.TotDown - 180 * 2000000L) < 3000000, "Steam : " + (steam == null ? "absent" : Size(steam.TotDown)) + " pendant la partie (attendu ~343 Mo)");
                check(steam != null && steam.Down >= 2000000, "pic de Steam retenu");
                check(Math.Abs(g.GameDown - 240 * 50000L) < 200000, "trafic du jeu à part : " + Size(g.GameDown));
                check(g.Others.All(o => o.Pid != 100), "le jeu n'est pas compté parmi les autres");
            }
            game = null;

            check(Rate(512) == "512 o/s" && Rate(3.5 * 1048576) == "3,5 Mo/s", "affichage des débits");

            // lecture réelle
            if (TaskReady())
            {
                NetSnapshot s0 = null;
                for (int i = 0; i < 24 && s0 == null; i++) { s0 = Pull(); if (s0 == null) Thread.Sleep(500); }
                check(s0 != null && s0.Error == null, "lecteur joint" + (s0 != null && s0.Error != null ? " (" + s0.Error + ")" : ""));
                // règle « pas de réseau dans les tests » : le téléchargement réel (20 Mo) ne se fait que sur demande, avec --reseau
                if (s0 != null && !net) sb.AppendLine("      téléchargement de test sauté (ajouter --reseau pour le faire)");
                if (s0 != null && net)
                {
                    int me = Process.GetCurrentProcess().Id;
                    long before = s0.Procs.Where(p => p.Pid == me).Select(p => p.TotDown).DefaultIfEmpty(0).Sum();
                    var sw = Stopwatch.StartNew();
                    long got = 0;
                    try
                    {
                        using (var wc = new WebClient())
                        {
                            got = wc.DownloadData("https://speed.cloudflare.com/__down?bytes=20000000").Length;
                            wc.UploadData("https://speed.cloudflare.com/__up", new byte[3000000]);
                        }
                    }
                    catch (Exception ex) { sb.AppendLine("      téléchargement de test impossible : " + ex.Message); }
                    sb.AppendLine("      test : " + Size(got) + " reçus et 2,9 Mo envoyés en " + sw.ElapsedMilliseconds + " ms");
                    NetSnapshot s1 = null;
                    for (int i = 0; i < 6; i++) { Thread.Sleep(1000); var x = Pull(); if (x != null) s1 = x; }
                    var mine = s1 == null ? null : s1.Procs.FirstOrDefault(p => p.Pid == me);
                    check(mine != null && mine.TotDown - before > 15000000, "téléchargement de test vu sur ce programme : " + (mine == null ? "rien" : Size(mine.TotDown - before)));
                    check(mine != null && mine.TotUp > 2000000, "envoi de test vu : " + (mine == null ? "rien" : Size(mine.TotUp)));
                    check(mine != null && mine.Remotes.Any(r => r.Port == 443), "destination trouvée (port 443) : " + (mine == null ? "" : string.Join(", ", mine.Remotes.Take(2).Select(r => r.Ip + ":" + r.Port))));
                    if (s1 != null)
                    {
                        sb.AppendLine();
                        sb.AppendLine("Programmes vus (" + s1.Procs.Count + ") depuis " + s1.Since.ToString("HH:mm:ss") + " :");
                        foreach (var p in s1.Procs.OrderByDescending(p => p.TotDown + p.TotUp).Take(12))
                            sb.AppendLine("  " + (p.Label + " (" + p.Pid + ")").PadRight(46) + "reçu " + Size(p.TotDown).PadRight(10) + " envoyé " + Size(p.TotUp).PadRight(10) + (p.Remotes.Count > 0 ? p.Remotes[0].Ip + ":" + p.Remotes[0].Port : ""));
                    }
                }
                try { File.Delete(PingFile); } catch { }
            }
            else sb.AppendLine("--    lecteur pas activé : lecture réelle sautée");
            File.WriteAllText(file, (fails == 0 ? "TOUT BON" : fails + " ÉCHEC(S)") + Environment.NewLine + sb, Encoding.UTF8);
        }
    }

    /// <summary>Lecture des événements réseau du noyau (ETW temps réel). Tourne dans le processus administrateur.</summary>
    static class EtwReader
    {
        const string SessionName = "MyDashboard-Trafic";
        static Guid KernelNetwork = new Guid("7DD42A49-5329-4832-8DFD-43D979153A88");
        static Guid Dxgi = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9"), D3D9 = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9");
        static readonly Dictionary<int, int> frames = new Dictionary<int, int>();   // images affichées par programme depuis le dernier relevé

        /// <summary>« Début d'affichage d'une image » : événement 42 de DXGI (DirectX 10 à 12), 1 de Direct3D 9.</summary>
        internal static bool IsFrame(Guid provider, int id) { return (provider == Dxgi && id == 42) || (provider == D3D9 && id == 1); }

        [StructLayout(LayoutKind.Sequential)]
        struct WNODE_HEADER { public uint BufferSize, ProviderId; public ulong HistoricalContext; public long TimeStamp; public Guid Guid; public uint ClientContext, Flags; }
        [StructLayout(LayoutKind.Sequential)]
        struct EVENT_TRACE_PROPERTIES
        {
            public WNODE_HEADER Wnode;
            public uint BufferSize, MinimumBuffers, MaximumBuffers, MaximumFileSize, LogFileMode, FlushTimer, EnableFlags;
            public int AgeLimit;
            public uint NumberOfBuffers, FreeBuffers, EventsLost, BuffersWritten, LogBuffersLost, RealTimeBuffersLost;
            public IntPtr LoggerThreadId;
            public uint LogFileNameOffset, LoggerNameOffset;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct EVENT_TRACE_HEADER { public ushort Size; public byte HeaderType, MarkerFlags; public uint Version, ThreadId, ProcessId; public long TimeStamp; public Guid Guid; public uint KernelTime, UserTime; }
        [StructLayout(LayoutKind.Sequential)]
        struct EVENT_TRACE { public EVENT_TRACE_HEADER Header; public uint InstanceId, ParentInstanceId; public Guid ParentGuid; public IntPtr MofData; public uint MofLength, ClientContext; }
        [StructLayout(LayoutKind.Sequential)]
        struct SYSTEMTIME { public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct TIME_ZONE_INFORMATION
        {
            public int Bias;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string StandardName;
            public SYSTEMTIME StandardDate; public int StandardBias;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DaylightName;
            public SYSTEMTIME DaylightDate; public int DaylightBias;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct TRACE_LOGFILE_HEADER
        {
            public uint BufferSize, Version, ProviderVersion, NumberOfProcessors;
            public long EndTime;
            public uint TimerResolution, MaximumFileSize, LogFileMode, BuffersWritten;
            public Guid LogInstanceGuid;
            public IntPtr LoggerName, LogFileName;
            public TIME_ZONE_INFORMATION TimeZone;
            public long BootTime, PerfFreq, StartTime;
            public uint ReservedFlags, BuffersLost;
        }
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate void EventRecordCallback(IntPtr record);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct EVENT_TRACE_LOGFILE
        {
            [MarshalAs(UnmanagedType.LPWStr)] public string LogFileName;
            [MarshalAs(UnmanagedType.LPWStr)] public string LoggerName;
            public long CurrentTime;
            public uint BuffersRead, ProcessTraceMode;
            public EVENT_TRACE CurrentEvent;
            public TRACE_LOGFILE_HEADER LogfileHeader;
            public IntPtr BufferCallback;
            public uint BufferSize, Filled, EventsLost;
            public EventRecordCallback EventCallback;
            public uint IsKernelTrace;
            public IntPtr Context;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint StartTrace(out ulong handle, string name, IntPtr props);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint ControlTrace(ulong handle, string name, IntPtr props, uint code);
        [DllImport("advapi32.dll")] static extern uint EnableTraceEx2(ulong handle, ref Guid provider, uint control, byte level, ulong any, ulong all, uint timeout, IntPtr parameters);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern ulong OpenTrace(ref EVENT_TRACE_LOGFILE logfile);
        [DllImport("advapi32.dll")] static extern uint ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);
        [DllImport("advapi32.dll")] static extern uint CloseTrace(ulong handle);

        class Acc { public long Down, Up, LastDown, LastUp; public Dictionary<string, long> Remotes = new Dictionary<string, long>(); }
        static readonly Dictionary<int, Acc> acc = new Dictionary<int, Acc>();
        static HashSet<string> local = new HashSet<string>();
        static EventRecordCallback callback;   // gardé en vie pour le code natif
        static int ptrSize = IntPtr.Size;

        static IntPtr Props(out int size)
        {
            int baseSize = Marshal.SizeOf(typeof(EVENT_TRACE_PROPERTIES));
            size = baseSize + 1024 * 2 * 2;
            var mem = Marshal.AllocHGlobal(size);
            for (int i = 0; i < size; i++) Marshal.WriteByte(mem, i, 0);
            var p = new EVENT_TRACE_PROPERTIES();
            p.Wnode.BufferSize = (uint)size;
            p.Wnode.Flags = 0x00020000;       // WNODE_FLAG_TRACED_GUID
            p.Wnode.ClientContext = 1;        // horloge QPC
            p.LogFileMode = 0x00000100;       // EVENT_TRACE_REAL_TIME_MODE
            p.FlushTimer = 1;
            p.BufferSize = 64;
            p.LoggerNameOffset = (uint)baseSize;
            Marshal.StructureToPtr(p, mem, false);
            return mem;
        }

        static void StopSession()
        {
            int size; var mem = Props(out size);
            try { ControlTrace(0, SessionName, mem, 1); } finally { Marshal.FreeHGlobal(mem); }   // EVENT_TRACE_CONTROL_STOP
        }

        static void OnEvent(IntPtr r)
        {
            try
            {
                var provider = (Guid)Marshal.PtrToStructure(r + 24, typeof(Guid));
                int id = Marshal.ReadInt16(r + 40);
                if (provider != KernelNetwork)
                {
                    if (!IsFrame(provider, id)) return;
                    int who = Marshal.ReadInt32(r + 12);      // le programme qui affiche
                    lock (frames) { int c; frames.TryGetValue(who, out c); frames[who] = c + 1; }
                    return;
                }
                bool send, v6;
                switch (id)
                {
                    case 10: case 42: send = true; v6 = false; break;    // TCP / UDP envoi IPv4
                    case 11: case 43: send = false; v6 = false; break;   // TCP / UDP réception IPv4
                    case 26: case 58: send = true; v6 = true; break;     // IPv6
                    case 27: case 59: send = false; v6 = true; break;
                    default: return;
                }
                int len = (ushort)Marshal.ReadInt16(r + 86);
                IntPtr d = Marshal.ReadIntPtr(r + (ptrSize == 8 ? 96 : 92));
                if (d == IntPtr.Zero || len < (v6 ? 44 : 20)) return;
                int pid = Marshal.ReadInt32(d, 0);
                long size = (uint)Marshal.ReadInt32(d, 4);
                string da, sa; int dp, sp;
                if (!v6)
                {
                    da = new IPAddress(BitConverter.GetBytes(Marshal.ReadInt32(d, 8))).ToString();
                    sa = new IPAddress(BitConverter.GetBytes(Marshal.ReadInt32(d, 12))).ToString();
                    dp = Port(d, 16); sp = Port(d, 18);
                }
                else
                {
                    var b = new byte[16];
                    Marshal.Copy(d + 8, b, 0, 16); da = new IPAddress(b).ToString();
                    Marshal.Copy(d + 24, b, 0, 16); sa = new IPAddress(b).ToString();
                    dp = Port(d, 40); sp = Port(d, 42);
                }
                // l'adresse distante est celle qui n'est pas une adresse de ce PC
                string remote = da; int rport = dp;
                if (local.Contains(da) && !local.Contains(sa)) { remote = sa; rport = sp; }
                if (remote.StartsWith("127.") || remote == "::1") return;   // trafic interne au PC
                lock (acc)
                {
                    Acc a; if (!acc.TryGetValue(pid, out a)) { a = new Acc(); acc[pid] = a; }
                    if (send) a.Up += size; else a.Down += size;
                    string key = remote + "|" + rport;
                    long v; a.Remotes.TryGetValue(key, out v); a.Remotes[key] = v + size;
                    if (a.Remotes.Count > 300)
                        foreach (var k in a.Remotes.OrderBy(x => x.Value).Take(100).Select(x => x.Key).ToList()) a.Remotes.Remove(k);
                }
            }
            catch { }
        }

        static int Port(IntPtr d, int off) { int v = (ushort)Marshal.ReadInt16(d, off); return ((v & 0xFF) << 8) | (v >> 8); }

        static readonly Dictionary<int, string[]> names = new Dictionary<int, string[]>();
        static string[] NameOf(int pid)
        {
            string[] n;
            if (names.TryGetValue(pid, out n)) return n;
            if (pid == 0) n = new[] { "Idle", "Système (inactif)" };
            else if (pid == 4) n = new[] { "System", "Windows (système)" };
            else
            {
                try
                {
                    using (var p = Process.GetProcessById(pid))
                    {
                        string desc = null;
                        try { desc = p.MainModule.FileVersionInfo.FileDescription; } catch { }
                        if (p.ProcessName.Equals("svchost", StringComparison.OrdinalIgnoreCase)) desc = "Services Windows (svchost)";
                        n = new[] { p.ProcessName, GameNames.Label(GameNames.PathOf(pid), string.IsNullOrWhiteSpace(desc) ? p.ProcessName : desc.Trim()) };
                    }
                }
                catch { n = new[] { "pid " + pid, "Programme fermé (" + pid + ")" }; }
            }
            names[pid] = n;
            return n;
        }

        static bool Fresh(string pingFile, int idleSeconds)
        {
            try { return (DateTime.Now - DateTime.Parse(File.ReadAllText(pingFile), null, DateTimeStyles.RoundtripKind).ToLocalTime()).TotalSeconds <= idleSeconds; }
            catch { return false; }
        }

        static void Put(string file, string text)
        {
            string tmp = file + ".tmp";
            File.WriteAllText(tmp, text, Encoding.UTF8);
            try { if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file); }
            catch { try { File.Copy(tmp, file, true); File.Delete(tmp); } catch { } }
        }

        /// <summary>Deux relevés dans la même session, chacun allumé seulement si on le demande (son fichier « ping » est frais) : le réseau, et les images.
        /// La pause du réseau pendant les jeux reste donc respectée quand seul le compteur d'images est demandé.</summary>
        public static int Loop(string dataFile, string pingFile, string framesFile, string framesPing, int idleSeconds, int maxLoops)
        {
            var js = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
            ulong session = 0, trace = ulong.MaxValue;
            IntPtr props = IntPtr.Zero;
            Thread worker = null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dataFile));
                try
                {
                    foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                        foreach (var ua in ni.GetIPProperties().UnicastAddresses) local.Add(ua.Address.ToString().Split('%')[0]);
                }
                catch { }
                StopSession();   // session restée d'un lecteur précédent qui aurait planté
                int size; props = Props(out size);
                uint rc = StartTrace(out session, SessionName, props);
                if (rc != 0) throw new Exception("StartTrace a échoué (code " + rc + (rc == 5 ? " : droits administrateur nécessaires" : "") + ")");
                ulong ses = session;
                bool netOn = false, imgOn = false;
                Action<bool, bool> tune = (net, img) =>
                {
                    uint code = 0;
                    if (net != netOn) { code = EnableTraceEx2(ses, ref KernelNetwork, net ? 1u : 0u, 5, 0, 0, 0, IntPtr.Zero); netOn = net; }   // tous les mots-clés, niveau détaillé
                    if (code != 0) throw new Exception("EnableTraceEx2 a échoué (code " + code + ")");
                    if (img == imgOn) return;
                    imgOn = img;
                    lock (frames) frames.Clear();
                    // mot-clé 2 = « affichage d'une image » : le reste de DirectX n'est pas demandé
                    EnableTraceEx2(ses, ref Dxgi, img ? 1u : 0u, 4, 2, 0, 0, IntPtr.Zero);
                    EnableTraceEx2(ses, ref D3D9, img ? 1u : 0u, 4, 2, 0, 0, IntPtr.Zero);
                };
                bool wantImg = Fresh(framesPing, idleSeconds), wantNet = Fresh(pingFile, idleSeconds) || !wantImg;
                tune(wantNet, wantImg);
                callback = OnEvent;
                var lf = new EVENT_TRACE_LOGFILE { LoggerName = SessionName, ProcessTraceMode = 0x00000100 | 0x10000000, EventCallback = callback };
                trace = OpenTrace(ref lf);
                if (trace == ulong.MaxValue || (IntPtr.Size == 4 && trace == 0xFFFFFFFF)) throw new Exception("OpenTrace a échoué (code " + Marshal.GetLastWin32Error() + ")");
                ulong th = trace;
                worker = new Thread(() => { try { ProcessTrace(new[] { th }, 1, IntPtr.Zero, IntPtr.Zero); } catch { } }) { IsBackground = true };
                worker.Start();

                var since = DateTime.Now;
                var last = Stopwatch.StartNew();
                for (int n = 0; maxLoops < 0 || n < maxLoops; n++)
                {
                    Thread.Sleep(1000);
                    double dt = Math.Max(0.2, last.Elapsed.TotalSeconds); last.Restart();
                    if (imgOn)
                    {
                        var fs = new FrameSnapshot { Time = DateTime.Now };
                        lock (frames)
                        {
                            foreach (var kv in frames.Where(z => z.Value / dt >= 2)) fs.Rates.Add(new FrameRate { Pid = kv.Key, Name = NameOf(kv.Key)[0], Fps = Math.Round(kv.Value / dt, 1) });
                            frames.Clear();
                        }
                        Put(framesFile, js.Serialize(fs));
                    }
                    if (netOn)
                    {
                    var snap = new NetSnapshot { Time = DateTime.Now, Since = since };
                    lock (acc)
                    {
                        foreach (var kv in acc)
                        {
                            var a = kv.Value;
                            var nm = NameOf(kv.Key);
                            var p = new NetProc
                            {
                                Pid = kv.Key, Name = nm[0], Desc = nm[1], TotDown = a.Down, TotUp = a.Up,
                                Down = (a.Down - a.LastDown) / dt, Up = (a.Up - a.LastUp) / dt,
                                Remotes = a.Remotes.OrderByDescending(x => x.Value).Take(5).Select(x => { var i = x.Key.LastIndexOf('|'); return new NetRemote { Ip = x.Key.Substring(0, i), Port = int.Parse(x.Key.Substring(i + 1)), Bytes = x.Value }; }).ToList()
                            };
                            a.LastDown = a.Down; a.LastUp = a.Up;
                            snap.Procs.Add(p);
                            snap.Down += p.Down; snap.Up += p.Up; snap.TotDown += p.TotDown; snap.TotUp += p.TotUp;
                        }
                    }
                    Put(dataFile, js.Serialize(snap));
                    }
                    wantNet = Fresh(pingFile, idleSeconds); wantImg = Fresh(framesPing, idleSeconds);
                    if (!wantNet && !wantImg) break;
                    tune(wantNet, wantImg);
                }
                return 0;
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(dataFile, js.Serialize(new NetSnapshot { Time = DateTime.Now, Error = ex.Message }), Encoding.UTF8); } catch { }
                try { if (Fresh(framesPing, idleSeconds)) File.WriteAllText(framesFile, js.Serialize(new FrameSnapshot { Time = DateTime.Now, Error = ex.Message }), Encoding.UTF8); } catch { }
                Program.LogError("Trafic : lecteur", ex);
                return 1;
            }
            finally
            {
                try { if (session != 0) StopSession(); } catch { }
                try { if (trace != ulong.MaxValue) CloseTrace(trace); } catch { }
                if (props != IntPtr.Zero) Marshal.FreeHGlobal(props);
                if (worker != null) worker.Join(3000);
            }
        }
    }
}
