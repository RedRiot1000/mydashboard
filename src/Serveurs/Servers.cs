using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace MyDashboard.ServeursApp
{
    public enum ServerState { NotInstalled, Installing, Stopped, Starting, Online, Stopping, Crashed }

    /// <summary>Ce qui se passe en ce moment pour un serveur (pas enregistré).</summary>
    public class Runtime
    {
        public ServerState State = ServerState.Stopped;
        public double Progress = -1;
        public string ProgressText;
        public List<int> Pids = new List<int>();
        public double Cpu;
        public long Ram;
        public DateTime? Since;
        public bool Ready, Stopping, SeenRunning;
        public DateTime StartRequested;
        public readonly object StartGate = new object();   // un seul lancement à la fois par serveur
        public List<DateTime> Restarts = new List<DateTime>();
        public string Message;
        public bool MessageBad;
        public Process Installer;
        public bool CancelInstall;
        public volatile bool Backing, Maintaining;
        public string Warned5, Warned1;
        public volatile List<PlayerInfo> Players;   // null = pas encore lue
        public volatile List<PlayerInfo> LogPlayers;   // connectés lus dans le journal (Valheim)
        public DateTime PlayersAt;
        public string PlayersError;
        public volatile bool PlayersBusy;
        internal long logSize = -1;
        internal Dictionary<int, TimeSpan> cpuPrev = new Dictionary<int, TimeSpan>();
        internal DateTime cpuAt;
    }

    public class StoreData
    {
        public string Root;
        public string Reserved = "";     // ports déjà pris par d'autres appareils de la maison (ex. « 2456-2458, 27015 »)
        public List<ServerEntry> Servers = new List<ServerEntry>();
    }

    /// <summary>Installation, lancement, surveillance et arrêt des serveurs de jeux.</summary>
    public static class Servers
    {
        /// <summary>Alerte (cloche + bulle près de l'horloge) ; rien pendant les tests sans fenêtre.</summary>
        public static void Warn(string title, string text)
        {
            var app = System.Windows.Application.Current;
            if (app == null) return;
            app.Dispatcher.BeginInvoke(new Action(() => { if (Shell.Current != null && !Shell.Current.Still) Shell.Current.Notify(title, text, "serveurs"); }));
        }

        public const string CtrlCFlag = "--serveur-ctrlc";
        public const string FirewallFlag = "--serveur-parefeu";
        public const string FakeFlag = "--faux-serveur";
        const string SteamCmdUrl = "https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip";

        public static string DataDir = Environment.GetEnvironmentVariable("MYDASHBOARD_SERVEURS_DIR") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard", "serveurs");   // variable : rendus de vérification seulement
        static string StorePath { get { return Path.Combine(DataDir, "serveurs.json"); } }

        public static readonly object Gate = new object();
        static StoreData data;
        static readonly Dictionary<string, Runtime> runtimes = new Dictionary<string, Runtime>();
        static Timer timer;
        static bool firstTick = true;
        static int ticking;

        public static StoreData Data
        {
            get
            {
                lock (Gate)
                {
                    if (data == null)
                    {
                        data = Json.Load<StoreData>(StorePath) ?? new StoreData();
                        if (data.Servers == null) data.Servers = new List<ServerEntry>();
                    }
                    return data;
                }
            }
        }

        public static void Save() { lock (Gate) Json.Save(StorePath, Data); }

        /// <summary>Pour les tests : repartir d'un autre dossier de données.</summary>
        public static void UseDataDir(string dir) { lock (Gate) { DataDir = dir; data = null; runtimes.Clear(); firstTick = true; } }

        public static Runtime Rt(string id)
        {
            lock (Gate)
            {
                Runtime r;
                if (!runtimes.TryGetValue(id, out r)) { r = new Runtime(); runtimes[id] = r; }
                return r;
            }
        }

        public static ServerEntry Find(string id) { lock (Gate) return Data.Servers.FirstOrDefault(s => s.Id == id); }
        public static bool AnyInstalling { get { lock (Gate) return runtimes.Values.Any(r => r.State == ServerState.Installing); } }
        public static int OnlineCount { get { lock (Gate) return runtimes.Values.Count(r => r.State == ServerState.Online || r.State == ServerState.Starting); } }

        public static void EnsureTimer()
        {
            if (timer != null) return;
            timer = new Timer(_ => Tick(), null, 300, 2000);
        }

        // ================================================================== création

        public static string Secret(int n)
        {
            const string abc = "abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            var b = new byte[n];
            using (var r = RandomNumberGenerator.Create()) r.GetBytes(b);
            var sb = new StringBuilder();
            foreach (var x in b) sb.Append(abc[x % abc.Length]);
            return sb.ToString();
        }

        /// <summary>Lit « 2456-2458, 27015 » en liste de ports.</summary>
        public static HashSet<int> ParsePorts(string s)
        {
            var h = new HashSet<int>();
            foreach (var part in (s ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var ab = part.Split('-');
                int a, b;
                if (ab.Length == 1 && int.TryParse(ab[0], out a) && a > 0 && a < 65536) h.Add(a);
                else if (ab.Length == 2 && int.TryParse(ab[0], out a) && int.TryParse(ab[1], out b) && a > 0 && b < 65536 && b >= a && b - a < 1000)
                    for (int p = a; p <= b; p++) h.Add(p);
            }
            return h;
        }

        public static HashSet<int> ReservedPorts() { return ParsePorts(Data.Reserved); }

        /// <summary>Ports écoutés en ce moment sur ce PC (par n'importe quel programme).</summary>
        public static HashSet<int> LocalListeners()
        {
            var h = new HashSet<int>();
            try
            {
                var ip = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties();
                foreach (var x in ip.GetActiveUdpListeners()) h.Add(x.Port);
                foreach (var x in ip.GetActiveTcpListeners()) h.Add(x.Port);
            }
            catch { }
            return h;
        }

        public static HashSet<int> UsedPorts(ServerEntry e)
        {
            var h = new HashSet<int>();
            var g = Catalog.Get(e.Game);
            if (g != null) foreach (var p in g.AllPorts(e)) h.Add(e.Port + p.Offset);
            if (e.RconPort > 0) h.Add(e.RconPort);
            return h;
        }

        /// <summary>Nouveau serveur : ports libres choisis pour ne pas gêner les autres serveurs déjà ajoutés.</summary>
        public static ServerEntry Create(GameDef g, string name, string dir, string password, int players, string world, string branch, string token)
        {
            var e = new ServerEntry
            {
                Id = g.Id + "-" + Secret(6).ToLowerInvariant(), Game = g.Id, Name = name, Dir = dir, Password = password ?? "",
                MaxPlayers = players, World = world, Branch = branch, Token = token,
                RconPassword = Secret(16), AdminPassword = Secret(12), Created = DateTime.Now, RamGo = 8
            };
            lock (Gate)
            {
                var taken = new HashSet<int>();
                foreach (var o in Data.Servers) taken.UnionWith(UsedPorts(o));
                taken.UnionWith(NetAccess.ForeignPorts());   // box (UPnP vers une autre machine) + ports notés « pris »
                taken.UnionWith(LocalListeners());
                int port = g.DefaultPort;
                for (int i = 0; i < 50; i++)
                {
                    e.Port = port;
                    e.RconPort = g.Rcon == RconKind.None ? 0 : g.DefaultRcon == 0 ? port : g.DefaultRcon + i;
                    if (!UsedPorts(e).Overlaps(taken)) break;
                    port += 10;
                }
                Data.Servers.Add(e);
                if (string.IsNullOrEmpty(Data.Root)) Data.Root = Path.GetDirectoryName(dir);
            }
            Save();
            return e;
        }

        /// <summary>Dossier proposé : le disque fixe qui a le plus de place.</summary>
        public static string DefaultRoot()
        {
            if (!string.IsNullOrEmpty(Data.Root)) return Data.Root;
            try
            {
                var best = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).OrderByDescending(d => d.AvailableFreeSpace).FirstOrDefault();
                if (best != null) return Path.Combine(best.RootDirectory.FullName, "Serveurs de jeux");
            }
            catch { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Serveurs de jeux");
        }

        public static string Slug(string s)
        {
            var b = new StringBuilder();
            foreach (var ch in (s ?? "").Normalize(NormalizationForm.FormD))
            {
                if (char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
                if (char.IsLetterOrDigit(ch)) b.Append(char.ToLowerInvariant(ch));
                else if (b.Length > 0 && b[b.Length - 1] != '-') b.Append('-');
            }
            var r = b.ToString().Trim('-');
            return r.Length == 0 ? "serveur" : r.Length > 40 ? r.Substring(0, 40) : r;
        }

        public static long FreeBytes(string path)
        {
            try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))).AvailableFreeSpace; } catch { return -1; }
        }

        /// <summary>Retire un serveur de la liste ; supprime ses fichiers si demandé (définitif, confirmé avant).</summary>
        public static string Remove(ServerEntry e, bool deleteFiles)
        {
            var r = Rt(e.Id);
            if (r.Pids.Count > 0 || r.State == ServerState.Installing) return "Arrête d'abord le serveur.";
            if (deleteFiles && Directory.Exists(e.Dir))
            {
                var full = Path.GetFullPath(e.Dir).TrimEnd('\\');
                // garde-fous : jamais la racine d'un disque ni un dossier qui n'est pas celui du serveur
                if (full.Length <= 3 || Path.GetPathRoot(full).TrimEnd('\\') == full) return "Dossier refusé : " + full;
                try { Directory.Delete(full, true); }
                catch (Exception ex) { return "Fichiers pas tous supprimés : " + ex.Message; }
            }
            lock (Gate) { Data.Servers.Remove(e); runtimes.Remove(e.Id); }
            Save();
            return null;
        }

        // ================================================================== processus

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);

        public static string ImagePath(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024); int n = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString(0, n) : null;
            }
            finally { CloseHandle(h); }
        }

        class Proc { public int Pid; public string Path; public Process P; }

        static List<Proc> Snapshot()
        {
            var l = new List<Proc>();
            foreach (var p in Process.GetProcesses())
            {
                if (p.Id <= 4) { p.Dispose(); continue; }
                var path = ImagePath(p.Id);
                if (path == null) { p.Dispose(); continue; }
                l.Add(new Proc { Pid = p.Id, Path = path, P = p });
            }
            return l;
        }

        static bool Inside(string path, string dir)
        {
            var d = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
            return path.StartsWith(d, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Surveillance : qui tourne, mémoire, processeur, prêt ou pas, plantage → redémarrage.</summary>
        public static void Tick()
        {
            if (Interlocked.Exchange(ref ticking, 1) == 1) return;
            List<Proc> snap = null;
            try
            {
                List<ServerEntry> list;
                lock (Gate) list = Data.Servers.ToList();
                if (list.Count == 0) return;
                snap = Snapshot();
                bool first = firstTick; firstTick = false;
                foreach (var e in list) TickOne(e, snap, first);
                Watch.Tick(list);
            }
            catch (Exception ex) { Debug.WriteLine(ex); }
            finally
            {
                if (snap != null) foreach (var p in snap) p.P.Dispose();
                Interlocked.Exchange(ref ticking, 0);
            }
        }

        static void TickOne(ServerEntry e, List<Proc> snap, bool first)
        {
            var g = Catalog.Get(e.Game); if (g == null) return;
            var r = Rt(e.Id);
            var mine = snap.Where(p => Inside(p.Path, e.Dir)).ToList();
            r.Pids = mine.Select(p => p.Pid).ToList();

            // mémoire et processeur
            long ram = 0; TimeSpan cpu = TimeSpan.Zero; DateTime? since = null;
            var now = DateTime.UtcNow;
            var nowCpu = new Dictionary<int, TimeSpan>();
            foreach (var p in mine)
            {
                try
                {
                    ram += p.P.WorkingSet64;
                    var t = p.P.TotalProcessorTime; nowCpu[p.Pid] = t;
                    TimeSpan before;
                    if (r.cpuPrev.TryGetValue(p.Pid, out before)) cpu += t - before;
                    var st = p.P.StartTime; if (since == null || st < since) since = st;
                }
                catch { }
            }
            double secs = (now - r.cpuAt).TotalSeconds;
            r.Cpu = r.cpuAt == default(DateTime) || secs <= 0 ? 0 : Math.Max(0, Math.Min(100, cpu.TotalSeconds / secs / Environment.ProcessorCount * 100));
            r.cpuPrev = nowCpu; r.cpuAt = now;
            r.Ram = ram;

            if (r.State == ServerState.Installing) return;
            bool running = mine.Count > 0;
            if (running)
            {
                r.SeenRunning = true;
                if (r.Since == null) r.Since = since ?? DateTime.Now;
                if (first && !e.WantRunning) { e.WantRunning = true; Save(); }   // lancé avant l'ouverture de MyDashboard
                if (!r.Ready) r.Ready = CheckReady(e, g, r);
                r.State = r.Stopping ? ServerState.Stopping : r.Ready ? ServerState.Online : ServerState.Starting;
                if (r.State == ServerState.Online) ModUpdates.Confirm(e);
                if (!first) { Maintenance.Tick(e, r); Care.Tick(e, r, mine.Select(p => p.P)); }
                if (r.State == ServerState.Online && (DateTime.Now - r.PlayersAt).TotalSeconds >= 15) Players.RefreshAsync(e, r);
                if (e.Game == "valheim" && (DateTime.Now - r.PlayersAt).TotalSeconds >= 10)
                {
                    r.PlayersAt = DateTime.Now;
                    var vl = History.ReadValheim(e, r);
                    if (vl != null) { r.LogPlayers = vl; History.Update(e, vl, DateTime.Now); }
                }
                Watch.Sample(e, r);
                return;
            }

            if (r.Since != null) { Care.Stopped(e); History.CloseAll(e); History.ForgetLog(e); RustTools.StopHost(e); r.LogPlayers = null; }
            r.Since = null; r.Ready = false; r.logSize = -1; r.Players = null; r.PlayersError = null; r.PlayersAt = default(DateTime);
            if (r.Stopping)
            {
                r.Stopping = false; r.State = ServerState.Stopped;
                return;
            }
            if (e.WantRunning)
            {
                if (first)
                {
                    // MyDashboard était fermé (ou le PC éteint) : le serveur n'est plus là, on ne le relance pas tout seul
                    e.WantRunning = false; Save();
                    r.State = ServerState.Stopped;
                    return;
                }
                if (!r.SeenRunning && (DateTime.Now - r.StartRequested).TotalSeconds < 25) { r.State = ServerState.Starting; return; }
                // fermé au démarrage juste après une mise à jour des mods : anciennes versions remises, puis on relance
                if (!r.Ready && ModUpdates.Rollback(e))
                {
                    var rerr = Start(e);
                    r.Message = "Le serveur ne démarrait plus après la mise à jour des mods : anciennes versions remises" + (rerr == null ? ", relancé." : ". Relance impossible : " + rerr);
                    r.MessageBad = true;
                    return;
                }
                // plantage
                r.Restarts.RemoveAll(t => (DateTime.Now - t).TotalMinutes > 10);
                if (e.AutoRestart && r.SeenRunning && r.Restarts.Count < 3)
                {
                    r.Restarts.Add(DateTime.Now);
                    var err = Start(e);
                    r.Message = err == null ? "Le serveur s'est arrêté tout seul à " + DateTime.Now.ToString("HH:mm") + " : relancé automatiquement." : "Relance impossible : " + err;
                    r.MessageBad = true;
                    Warn(e.Name + (err == null ? " relancé" : " planté"), r.Message);
                    return;
                }
                e.WantRunning = false; Save();
                r.State = ServerState.Crashed;
                r.MessageBad = true;
                r.Message = !r.SeenRunning ? "Le serveur s'est fermé pendant le démarrage. Regarde la fin de la console."
                    : r.Restarts.Count >= 3 ? "Le serveur a planté 3 fois en 10 minutes : il reste arrêté. Regarde la console."
                    : "Le serveur s'est arrêté tout seul à " + DateTime.Now.ToString("HH:mm") + ".";
                if (r.SeenRunning) Warn(e.Name + " planté", r.Message);   // pas au lancement de MyDashboard pour un serveur éteint avec le PC
                return;
            }
            r.State = e.Installed || File.Exists(g.InstalledExe(e)) ? ServerState.Stopped : ServerState.NotInstalled;
            if (!e.Installed && r.State == ServerState.Stopped) { e.Installed = true; Save(); }
        }

        static bool CheckReady(ServerEntry e, GameDef g, Runtime r)
        {
            if (string.IsNullOrEmpty(g.ReadyPattern)) return r.Since != null && (DateTime.Now - r.Since.Value).TotalSeconds > 30;
            try
            {
                var path = g.LogPath(e);
                var fi = new FileInfo(path);
                if (!fi.Exists || fi.Length == r.logSize) return false;
                r.logSize = fi.Length;
                if (Regex.IsMatch(Tail(path, 256 * 1024), g.ReadyPattern)) return true;
            }
            catch { }
            // pas de phrase reconnue après 10 minutes : on le considère en ligne quand même
            return r.Since != null && (DateTime.Now - r.Since.Value).TotalMinutes > 10;
        }

        /// <summary>Fin d'un fichier journal, même s'il est ouvert par le serveur.</summary>
        public static string Tail(string path, int maxBytes)
        {
            if (!File.Exists(path)) return "";
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long start = Math.Max(0, fs.Length - maxBytes);
                fs.Seek(start, SeekOrigin.Begin);
                var b = new byte[fs.Length - start];
                int got = 0; while (got < b.Length) { int n = fs.Read(b, got, b.Length - got); if (n <= 0) break; got += n; }
                // la plupart des serveurs écrivent en UTF-8 ; certains (java, cmd) dans l'encodage Windows
                string s;
                try { s = new UTF8Encoding(false, true).GetString(b, 0, got); }
                catch (DecoderFallbackException) { s = Encoding.Default.GetString(b, 0, got); }
                if (start > 0) { int nl = s.IndexOf('\n'); if (nl >= 0) s = s.Substring(nl + 1); }
                return s;
            }
        }

        // ================================================================== démarrage

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct STARTUPINFO
        {
            public int cb; public string lpReserved, lpDesktop, lpTitle;
            public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
            public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CreateProcess(string app, StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);

        const uint CREATE_NEW_CONSOLE = 0x10, CREATE_UNICODE_ENVIRONMENT = 0x400;

        /// <summary>Lance le serveur dans une console cachée (réduite pour Rust). Renvoie un message d'erreur ou null.</summary>
        public static string Start(ServerEntry e)
        {
            // deux demandes en même temps (double clic, bouton + relance automatique) ne lancent pas deux fois le même serveur
            lock (Rt(e.Id).StartGate) return StartNow(e);
        }

        /// <summary>Relance après un arrêt : signale aussi le cas où rien n'a été lancé parce que l'ancien serveur tournait encore.</summary>
        public static string StartAgain(ServerEntry e)
        {
            string err = Start(e);
            if (err == null && !e.WantRunning) err = "l'ancien serveur ne s'est pas arrêté, rien n'a été relancé";
            return err;
        }

        static string StartNow(ServerEntry e)
        {
            var g = Catalog.Get(e.Game);
            if (g == null) return "Jeu inconnu.";
            var r = Rt(e.Id);
            if (r.State == ServerState.Installing) return "Installation en cours.";
            if (r.Pids.Count > 0) return null;
            // lancement tout juste demandé, processus pas encore vu par la surveillance : ne pas en lancer un second
            if (e.WantRunning && !r.SeenRunning && (DateTime.Now - r.StartRequested).TotalSeconds < 25) return null;
            // caractères que les jeux n'acceptent pas : retirés ici pour de bon, sinon le mot de passe du serveur ne serait plus celui affiché
            if (e.Password != null && e.Password != Catalog.Clean(e.Password))
            {
                e.Password = Catalog.Clean(e.Password); Save();
                Warn("Mot de passe de " + e.Name, "Des caractères refusés par les jeux (\" & | < > ^ % ?) ont été retirés du mot de passe : celui affiché dans les réglages du serveur est le bon.");
            }
            if (!File.Exists(g.InstalledExe(e))) return "Le serveur n'est pas installé.";
            ModUpdates.BeforeStart(e);
            if (Alive(e).Count == 0)
            {
                var busy = UsedPorts(e).Where(p => LocalListeners().Contains(p)).ToList();
                if (busy.Count > 0) return "Le port " + string.Join(", ", busy) + " est déjà utilisé par un autre programme de ce PC : change le port de ce serveur dans ses Réglages.";
            }
            string exe, args;
            try
            {
                if (e.Game == "rust") { var me = RustTools.StartHost(e); if (me != null) return "Carte personnalisée : " + me + "."; }
                if (e.Game == "valheim" && (e.Whitelist || (e.Allowed != null && e.Allowed.Count > 0))) History.ApplyNative(e);
                if (g.Prepare != null) g.Prepare(e);
                var sp = Settings.Apply(e);
                if (sp.Count > 0) Warn("Réglages de " + e.Name, string.Join("\n", sp));
                exe = g.ExePath(e);
                args = g.Args(e) + Settings.Args(e);
            }
            catch (Exception ex) { return ex.Message; }

            // journal de la séance précédente gardé à côté
            string log = g.LogPath(e);
            try
            {
                if (File.Exists(log))
                {
                    var old = Path.Combine(Path.GetDirectoryName(log), Path.GetFileNameWithoutExtension(log) + ".precedent" + Path.GetExtension(log));
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(log, old);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(log));
            }
            catch { }

            string cmd = g.StdoutLog
                ? "cmd.exe /S /C \"\"" + exe + "\" " + args + " >> \"" + log + "\" 2>&1\""
                : "\"" + exe + "\" " + args;

            // variables d'environnement : celles de Windows + celles du jeu
            var env = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (System.Collections.DictionaryEntry kv in Environment.GetEnvironmentVariables()) env[(string)kv.Key] = (string)kv.Value;
            foreach (var kv in g.Env) env[kv.Key] = kv.Value;
            var eb = new StringBuilder();
            foreach (var kv in env) eb.Append(kv.Key).Append('=').Append(kv.Value).Append('\0');
            eb.Append('\0');
            IntPtr envPtr = Marshal.StringToHGlobalUni(eb.ToString());
            try
            {
                var si = new STARTUPINFO { cb = Marshal.SizeOf(typeof(STARTUPINFO)), dwFlags = 1, wShowWindow = (short)(g.ShowMinimized ? 7 : 0) };
                PROCESS_INFORMATION pi;
                string workDir = g.WorkDir != null ? Path.Combine(e.Dir, g.WorkDir) : g.Launch != null || g.StdoutLog ? e.Dir : Path.GetDirectoryName(exe);
                if (!CreateProcess(null, new StringBuilder(cmd), IntPtr.Zero, IntPtr.Zero, false, CREATE_NEW_CONSOLE | CREATE_UNICODE_ENVIRONMENT, envPtr, workDir, ref si, out pi))
                    return "Windows refuse de lancer le serveur : " + new Win32Exception(Marshal.GetLastWin32Error()).Message;
                CloseHandle(pi.hThread); CloseHandle(pi.hProcess);
                // autres processus du même serveur (chacun sa console)
                if (g.MoreArgs != null)
                    foreach (var more in g.MoreArgs(e) ?? new string[0])
                    {
                        Thread.Sleep(1500);
                        PROCESS_INFORMATION pi2;
                        if (!CreateProcess(null, new StringBuilder("\"" + exe + "\" " + more), IntPtr.Zero, IntPtr.Zero, false, CREATE_NEW_CONSOLE | CREATE_UNICODE_ENVIRONMENT, envPtr, workDir, ref si, out pi2))
                            return "Windows refuse de lancer la deuxième partie du serveur : " + new Win32Exception(Marshal.GetLastWin32Error()).Message;
                        CloseHandle(pi2.hThread); CloseHandle(pi2.hProcess);
                    }
            }
            finally { Marshal.FreeHGlobal(envPtr); }

            r.StartRequested = DateTime.Now; r.SeenRunning = false; r.Ready = false; r.Since = null; r.Stopping = false;
            r.logSize = -1; r.State = ServerState.Starting;
            if (r.Message != null && !r.MessageBad) r.Message = null;
            e.WantRunning = true; Save();
            if (e.Upnp)
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string err;
                    try { err = NetAccess.Open(e); } catch (Exception ex) { err = ex.Message; }
                    if (err != null) { r.Message = "Ports pas ouverts sur la box : " + err; r.MessageBad = true; }
                });
            return null;
        }

        static void ClosePortsLater(ServerEntry e)
        {
            if (!e.Upnp) return;
            ThreadPool.QueueUserWorkItem(_ => { try { NetAccess.Close(e); } catch { } });
        }

        // ================================================================== arrêt

        /// <summary>Arrêt propre (sauvegarde du monde), puis arrêt forcé après le délai du jeu. Bloquant.</summary>
        public static string Stop(ServerEntry e)
        {
            var g = Catalog.Get(e.Game);
            var r = Rt(e.Id);
            r.Stopping = true; r.State = ServerState.Stopping;
            e.WantRunning = false; Save();
            var pids = Alive(e);
            if (pids.Count == 0) { r.Stopping = false; r.State = ServerState.Stopped; return null; }
            string how = null;
            bool sent = false;
            if (g.Stop == StopKind.SourceRcon || g.Stop == StopKind.WebRcon || g.Stop == StopKind.Telnet)
            {
                try { RemoteConsole.Send(g.Rcon, e.RconPort, e.RconPassword, g.StopCommands); sent = true; how = "commande d'arrêt"; }
                catch (Exception ex) { how = "console injoignable (" + ex.Message + "), Ctrl+C envoyé"; }
            }
            if (g.Stop == StopKind.Typed)
            {
                // pas de console à distance : la commande est tapée dans la console cachée du serveur
                if (ConsoleTyper.SendAll(e, g, g.StopCommands)) { sent = true; how = "commande d'arrêt"; }
                else how = "console injoignable, Ctrl+C envoyé";
            }
            if (g.Stop == StopKind.Close)
            {
                // demande de fermeture polie (comme le script officiel du jeu : taskkill sans /F)
                try
                {
                    using (var tk = Process.Start(new ProcessStartInfo("taskkill.exe", "/PID " + MainPid(e, g, pids)) { UseShellExecute = false, CreateNoWindow = true }))
                        tk.WaitForExit(8000);
                    sent = true; how = "demande de fermeture";
                }
                catch { how = "fermeture refusée, Ctrl+C envoyé"; }
            }
            if (!sent && g.Stop != StopKind.Kill) { SendCtrlC(MainPid(e, g, pids)); if (how == null) how = "Ctrl+C"; }
            var until = DateTime.Now.AddSeconds(g.StopWaitSeconds);
            while (DateTime.Now < until && Alive(e).Count > 0) Thread.Sleep(500);
            if (Alive(e).Count > 0) { KillAll(e); r.Message = "Le serveur ne s'arrêtait pas (" + how + ") : arrêt forcé."; r.MessageBad = true; }
            else
            {
                r.Message = "Arrêté proprement à " + DateTime.Now.ToString("HH:mm") + "."; r.MessageBad = false;
                if (e.BackupOnStop && g.SaveDirs != null)
                {
                    var berr = Maintenance.Backup(e, "arret");
                    if (berr == null) r.Message = "Arrêté proprement et sauvegardé à " + DateTime.Now.ToString("HH:mm") + ".";
                    else if (berr.StartsWith("sauvegarde faite")) r.Message += " Sauvegarde : " + berr + ".";
                    else if (!berr.StartsWith("le serveur n'a encore rien")) { r.Message += " Sauvegarde ratée : " + berr + "."; r.MessageBad = true; }
                }
            }
            ClosePortsLater(e);
            RustTools.StopHost(e);
            Tick();
            return null;
        }

        /// <summary>Le processus du jeu lui-même (pas UnityCrashHandler et compagnie), pour lui envoyer le Ctrl+C.</summary>
        static int MainPid(ServerEntry e, GameDef g, List<int> pids)
        {
            var names = new List<string> { Path.GetFileName(g.Exe) };
            if (g.NetExes != null) names.AddRange(g.NetExes.Select(Path.GetFileName));
            if (g.StdoutLog) names.Insert(0, "cmd.exe");
            foreach (var n in names)
                foreach (var pid in pids)
                {
                    var path = ImagePath(pid);
                    if (path != null && string.Equals(Path.GetFileName(path), n, StringComparison.OrdinalIgnoreCase)) return pid;
                }
            return pids[0];
        }

        public static void ForceStop(ServerEntry e)
        {
            var r = Rt(e.Id);
            r.Stopping = true; e.WantRunning = false; Save();
            KillAll(e);
            RustTools.StopHost(e);
            r.Message = "Arrêt forcé à " + DateTime.Now.ToString("HH:mm") + " (le monde n'a peut-être pas été sauvegardé)."; r.MessageBad = true;
            ClosePortsLater(e);
            Tick();
        }

        public static List<int> Alive(ServerEntry e)
        {
            var l = new List<int>();
            foreach (var p in Process.GetProcesses())
            {
                try { var path = ImagePath(p.Id); if (path != null && Inside(path, e.Dir)) l.Add(p.Id); }
                finally { p.Dispose(); }
            }
            return l;
        }

        static void KillAll(ServerEntry e)
        {
            foreach (var pid in Alive(e))
                try { using (var p = Process.GetProcessById(pid)) { p.Kill(); p.WaitForExit(5000); } } catch { }
        }

        /// <summary>Ctrl+C dans la console cachée du serveur, via une petite instance de MyDashboard (pour ne pas toucher à la nôtre).</summary>
        public static void SendCtrlC(int pid)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(Updater.ExePath, CtrlCFlag + " " + pid) { UseShellExecute = false, CreateNoWindow = true }))
                    p.WaitForExit(8000);
            }
            catch { }
        }

        [DllImport("kernel32.dll")] static extern bool AttachConsole(uint pid);
        [DllImport("kernel32.dll")] static extern bool FreeConsole();
        [DllImport("kernel32.dll")] static extern bool GenerateConsoleCtrlEvent(uint ev, uint group);
        delegate bool CtrlHandler(uint type);
        [DllImport("kernel32.dll")] static extern bool SetConsoleCtrlHandler(CtrlHandler h, bool add);
        [DllImport("kernel32.dll")] static extern bool SetConsoleCtrlHandler(IntPtr h, bool add);

        public static int RunCtrlC(string[] args)
        {
            int i = Array.IndexOf(args, CtrlCFlag);
            uint pid;
            if (i < 0 || i + 1 >= args.Length || !uint.TryParse(args[i + 1], out pid)) return 2;
            FreeConsole();
            if (!AttachConsole(pid)) return 3;
            SetConsoleCtrlHandler(IntPtr.Zero, true);   // nous-mêmes, on ignore le Ctrl+C
            bool ok = GenerateConsoleCtrlEvent(0, 0);
            Thread.Sleep(500);
            FreeConsole();
            return ok ? 0 : 4;
        }

        // ================================================================== installation (SteamCMD)

        public static string SteamCmdDir { get { return Path.Combine(string.IsNullOrEmpty(Data.Root) ? DefaultRoot() : Data.Root, "steamcmd"); } }

        static readonly Regex ProgressRx = new Regex(@"Update state \(0x[0-9a-fA-F]+\) ([a-zA-Z ]+), progress: ([\d.]+) \((\d+) / (\d+)\)");

        /// <summary>Lit une ligne de SteamCMD : progression (0-100) et étape, ou false.</summary>
        public static bool ParseProgress(string line, out double pct, out string step, out long done, out long total)
        {
            pct = 0; step = null; done = total = 0;
            var m = ProgressRx.Match(line ?? "");
            if (!m.Success) return false;
            pct = double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            done = long.Parse(m.Groups[3].Value); total = long.Parse(m.Groups[4].Value);
            var s = m.Groups[1].Value.Trim();
            step = s.StartsWith("download") ? "Téléchargement" : s.StartsWith("verif") ? "Vérification" : s.StartsWith("prealloc") ? "Réservation de la place" : s.StartsWith("commit") ? "Mise en place des fichiers" : s;
            return true;
        }

        public static string BuildId(ServerEntry e)
        {
            var g = Catalog.Get(e.Game);
            try
            {
                var acf = Path.Combine(e.Dir, "steamapps", "appmanifest_" + g.AppId + ".acf");
                if (!File.Exists(acf)) return null;
                var m = Regex.Match(File.ReadAllText(acf), "\"buildid\"\\s*\"(\\d+)\"");
                return m.Success ? m.Groups[1].Value : null;
            }
            catch { return null; }
        }

        /// <summary>Installe ou met à jour le serveur. Bloquant (à lancer dans une tâche). Renvoie un message d'erreur ou null.</summary>
        public static string Install(ServerEntry e, Action<string> log)
        {
            var g = Catalog.Get(e.Game);
            var r = Rt(e.Id);
            if (Alive(e).Count > 0) return "Arrête le serveur avant de le mettre à jour.";
            r.State = ServerState.Installing; r.Progress = -1; r.ProgressText = "Préparation…"; r.CancelInstall = false;
            if (g.Installer != null)
            {
                try
                {
                    Directory.CreateDirectory(e.Dir);
                    var ierr = g.Installer(e, log, r);
                    if (r.CancelInstall) return "Installation annulée.";
                    if (ierr == null && File.Exists(g.InstalledExe(e))) { e.Installed = true; if (e.LatestBuild != null && !Watch.Newer(e.LatestBuild, e.Build)) e.LatestBuild = e.Build; Save(); log("Serveur prêt" + (e.Build != null ? " (version " + e.Build + ")" : "") + "."); return null; }
                    return ierr ?? "L'installation n'a pas abouti : regarde la console.";
                }
                catch (Exception ex) { return ex.Message; }
                finally { r.Installer = null; r.Progress = -1; r.ProgressText = null; r.State = e.Installed ? ServerState.Stopped : ServerState.NotInstalled; }
            }
            try
            {
                Directory.CreateDirectory(e.Dir);
                string sc = SteamCmdDir;
                string exe = Path.Combine(sc, "steamcmd.exe");
                if (!File.Exists(exe))
                {
                    r.ProgressText = "Téléchargement de SteamCMD (l'outil officiel de Valve)…";
                    log(r.ProgressText);
                    Directory.CreateDirectory(sc);
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    var zip = Path.Combine(sc, "steamcmd.zip");
                    using (var wc = new WebClient()) wc.DownloadFile(SteamCmdUrl, zip);
                    ZipFile.ExtractToDirectory(zip, sc);
                    File.Delete(zip);
                }
                bool first = !e.Installed;
                for (int essai = 1; essai <= 3 && !r.CancelInstall; essai++)
                {
                    r.ProgressText = essai == 1 ? (first ? "Installation" : "Mise à jour") + " par SteamCMD…" : "SteamCMD s'est mis à jour, on relance (essai " + essai + ")…";
                    log(r.ProgressText);
                    string args = "+force_install_dir \"" + e.Dir + "\" +login anonymous +app_update " + g.AppId
                        + (string.IsNullOrWhiteSpace(e.Branch) ? "" : " -beta " + Catalog.Clean(e.Branch))
                        + (first ? " validate" : "") + " +quit";
                    int code = RunSteamCmd(exe, args, sc, r, log);
                    if (r.CancelInstall) break;
                    var build = BuildId(e);
                    if (File.Exists(g.InstalledExe(e)) && build != null && (code == 0 || essai == 3))
                    {
                        e.Installed = true; e.Build = build; Save();
                        log("Serveur prêt (version " + build + ").");
                        Mods.AfterUpdate(e, log);
                        return null;
                    }
                    if (code == 0 && File.Exists(g.InstalledExe(e))) { e.Installed = true; Save(); Mods.AfterUpdate(e, log); return null; }
                }
                return r.CancelInstall ? "Installation annulée." : "L'installation n'a pas abouti : regarde la console.";
            }
            catch (Exception ex) { return ex.Message; }
            finally
            {
                r.Installer = null; r.Progress = -1; r.ProgressText = null;
                r.State = e.Installed ? ServerState.Stopped : ServerState.NotInstalled;
            }
        }

        public static int RunSteamCmd(string exe, string args, string dir, Runtime r, Action<string> log)
        {
            using (var p = new Process
            {
                StartInfo = new ProcessStartInfo(exe, args)
                {
                    WorkingDirectory = dir, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8
                }
            })
            {
                DataReceivedEventHandler h = (s, ev) =>
                {
                    if (string.IsNullOrWhiteSpace(ev.Data)) return;
                    var line = ev.Data.Trim();
                    double pct; string step; long done, total;
                    if (ParseProgress(line, out pct, out step, out done, out total))
                    {
                        r.Progress = pct;
                        r.ProgressText = step + " : " + pct.ToString("0.0") + " %" + (total > 0 ? " (" + Gb(done) + " sur " + Gb(total) + ")" : "");
                    }
                    log(line);
                };
                p.OutputDataReceived += h; p.ErrorDataReceived += h;
                p.Start();
                r.Installer = p;
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                while (!p.WaitForExit(500))
                    if (r.CancelInstall) { try { p.Kill(); } catch { } }
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        public static void CancelInstall(ServerEntry e) { Rt(e.Id).CancelInstall = true; }

        public static string Gb(long bytes)
        {
            if (bytes >= 1L << 30) return (bytes / (double)(1L << 30)).ToString("0.0") + " Go";
            return (bytes / (double)(1L << 20)).ToString("0") + " Mo";
        }

        // ================================================================== pare-feu (en administrateur)

        /// <summary>Règle du pare-feu pour chaque programme réseau du serveur (évite la fenêtre de Windows en pleine partie).</summary>
        public static int RunFirewall(string[] args)
        {
            int i = Array.IndexOf(args, FirewallFlag);
            if (i < 0 || i + 1 >= args.Length) return 2;
            var e = Find(args[i + 1]); if (e == null) return 3;
            var g = Catalog.Get(e.Game); if (g == null) return 3;
            int bad = 0;
            if ((e.Dir ?? "").IndexOf('"') >= 0) return 3;   // serveurs.json est modifiable sans droits : pas de paramètre glissé dans la règle
            foreach (var rel in g.NetExes)
            {
                string prog = Path.Combine(e.Dir, rel);
                string name = "MyDashboard serveur - " + Catalog.Clean(e.Name) + " - " + Path.GetFileName(rel);
                Netsh("advfirewall firewall delete rule name=\"" + name + "\"");
                Netsh("advfirewall firewall add rule name=\"" + name + "\" dir=in action=allow program=\"" + prog + "\" enable=yes profile=any");
                // le code de retour de netsh n'est pas fiable : on vérifie que la règle existe
                if (Netsh("advfirewall firewall show rule name=\"" + name + "\"") != 0) bad++;
            }
            if (e.Game == "rust" && RustTools.LevelFile(e) != null && RustTools.LevelUrl(e) == null)
            {
                string name = "MyDashboard serveur - " + Catalog.Clean(e.Name) + " - carte";
                Netsh("advfirewall firewall delete rule name=\"" + name + "\"");
                Netsh("advfirewall firewall add rule name=\"" + name + "\" dir=in action=allow program=\"" + Updater.ExePath + "\" protocol=TCP localport=" + RustTools.MapPort(e) + " enable=yes profile=any");
            }
            return bad == 0 ? 0 : 1;
        }

        static int Netsh(string args)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe"), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
                { p.StandardOutput.ReadToEnd(); p.WaitForExit(15000); return p.ExitCode; }
            }
            catch { return -1; }
        }

        // ================================================================== réseau

        public static string LocalIp()
        {
            try
            {
                using (var u = new UdpClient())
                {
                    u.Connect("192.0.2.1", 9);   // aucune donnée envoyée : sert à connaître la carte réseau utilisée
                    return ((IPEndPoint)u.Client.LocalEndPoint).Address.ToString();
                }
            }
            catch { return "127.0.0.1"; }
        }

        // ================================================================== faux serveur (tests)

        static CtrlHandler fakeHandler;
        static volatile bool fakeStop;

        /// <summary>Se comporte comme un petit serveur de jeu : journal, console RCON, Ctrl+C, plantage sur demande.</summary>
        static int fakeSaves;
        static void FakeSave()
        {
            try
            {
                var d = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "monde");
                Directory.CreateDirectory(d);
                File.WriteAllText(Path.Combine(d, "monde.txt"), "sauvegarde " + (++fakeSaves) + " a " + DateTime.Now.ToString("HH:mm:ss"));
            }
            catch { }
        }

        public static int RunFake(string[] args)
        {
            int i = Array.IndexOf(args, FakeFlag);
            int port = int.Parse(args[i + 1]); string pw = args[i + 2];
            int crash = -1; int ci = Array.IndexOf(args, "--plante");
            if (ci >= 0) crash = int.Parse(args[ci + 1]);
            var o = Console.Out; o.WriteLine("Faux serveur : demarrage"); o.Flush();   // la sortie est fixée avant de rejoindre la console
            AttachConsole(0xFFFFFFFF);   // console de cmd.exe, pour recevoir le Ctrl+C
            fakeHandler = t => { o.WriteLine("Ctrl+C recu : sauvegarde du monde puis arret"); o.Flush(); fakeStop = true; return true; };
            SetConsoleCtrlHandler(fakeHandler, true);
            Thread.Sleep(800);
            o.WriteLine("*** PRET ***"); o.Flush();
            var players = new List<string> { "Alice", "Bob", "Charlie Dupont" };
            var banned = new List<string>();
            new Thread(() => RemoteConsole.ServeFake(port, pw, c =>
            {
                o.WriteLine("Commande recue : " + c); o.Flush();
                if (c == "save" || c == "quit") FakeSave();
                if (c == "quit") { o.WriteLine("Sauvegarde du monde puis arret"); o.Flush(); fakeStop = true; }
                lock (players)
                {
                    if (c == "joueurs") return "Players connected (" + players.Count + "):\n" + string.Join("", players.Select(n => "-" + n + "\n"));
                    if (c.StartsWith("kick ")) { players.Remove(c.Substring(5)); return "expulse"; }
                    if (c.StartsWith("ban ")) { players.Remove(c.Substring(4)); banned.Add(c.Substring(4)); return "banni"; }
                    if (c.StartsWith("unban ")) { banned.Remove(c.Substring(6)); return "debanni"; }
                    if (c == "bannis") return string.Join(",", banned);
                }
                return null;
            }, () => fakeStop)) { IsBackground = true }.Start();
            var t0 = DateTime.Now;
            while (!fakeStop)
            {
                Thread.Sleep(100);
                if (crash > 0 && (DateTime.Now - t0).TotalSeconds > crash) { o.WriteLine("Erreur fatale simulee"); o.Flush(); return 3; }
            }
            Thread.Sleep(300);
            return 0;
        }
    }
}
