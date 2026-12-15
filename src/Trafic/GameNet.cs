using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using MyDashboard.MonPcApp;

namespace MyDashboard.TraficApp
{
    /// <summary>Un pic pendant une partie : quelques secondes où ça a lagué.</summary>
    public class GSpike
    {
        public int At, Seconds = 1;      // seconde depuis le début de la partie
        public int Ms;                    // pire temps de réponse (-1 = paquets perdus seulement)
        public bool Lost;
        public string Where = "";         // "box", "ligne", "serveur"
        public double Load;               // octets/s sur la carte réseau à ce moment
        public List<string> Procs = new List<string>();   // programmes qui chargeaient la connexion
    }

    /// <summary>Une partie surveillée : une mesure par seconde (-1 = perdu, -2 = pas mesuré).</summary>
    public class GSession
    {
        public string Game = "", Server = "", Target = "", TargetNote = "";
        public bool TargetIsHop;
        public DateTime Start, End;
        public List<int> Box = new List<int>(), Net = new List<int>(), Srv = new List<int>(), Load = new List<int>();   // Load en ko/s
        public List<GSpike> Spikes = new List<GSpike>();
        [ScriptIgnore] public string File;
        [ScriptIgnore] public TimeSpan Length { get { return End - Start; } }
    }

    public class GSettings
    {
        public bool Enabled = true;
        public Dictionary<string, string> Servers = new Dictionary<string, string>();   // jeu → adresse donnée à la main
    }

    /// <summary>Avis sur une partie.</summary>
    public class GReport
    {
        public int Level;
        public string Title = "", Text = "";
        public QVerdict Line;              // box + Internet
        public double SrvAvg = -1, SrvLoss, SrvMax;
        public int SrvSpikes, LoadedSpikes;
        public List<string> Culprits = new List<string>();
    }

    /// <summary>
    /// « En partie » : quand un jeu plein écran tourne, ping chaque seconde de la box, d'Internet et du serveur du jeu,
    /// avec la charge de la carte réseau ; à la fin, un rapport qui dit d'où venaient les lags.
    /// </summary>
    public static class GameNet
    {
        public static string Dir { get { return Path.Combine(Quality.Dir, "parties"); } }
        static string PrefsFile { get { return Path.Combine(Dir, "reglages.json"); } }
        static GSettings settings;
        public static GSettings Settings { get { if (settings == null) settings = Json.Load<GSettings>(PrefsFile) ?? new GSettings(); if (settings.Servers == null) settings.Servers = new Dictionary<string, string>(); return settings; } }
        public static void SaveSettings() { Json.Save(PrefsFile, Settings); }

        static Thread worker;
        static volatile bool stop;
        static readonly object gate = new object();
        static GSession current;
        static int currentPid;
        public static string LastGame;          // dernier jeu vu (pour l'adresse à la main)
        public static event Action Ended;
        public static bool NoSave;

        public static bool Running { get { return worker != null && worker.IsAlive && !stop; } }
        public static GSession Current { get { lock (gate) return current; } }

        /// <summary>Copie de la partie en cours (pour l'affichage).</summary>
        public static GSession Snapshot()
        {
            lock (gate)
            {
                if (current == null) return null;
                var c = current;
                return new GSession { Game = c.Game, Server = c.Server, Target = c.Target, TargetNote = c.TargetNote, TargetIsHop = c.TargetIsHop, Start = c.Start, End = c.End,
                    Box = c.Box.ToList(), Net = c.Net.ToList(), Srv = c.Srv.ToList(), Load = c.Load.ToList(), Spikes = c.Spikes.Select(Copy).ToList() };
            }
        }
        static GSpike Copy(GSpike s) { return new GSpike { At = s.At, Seconds = s.Seconds, Ms = s.Ms, Lost = s.Lost, Where = s.Where, Load = s.Load, Procs = s.Procs.ToList() }; }

        public static void Start()
        {
            if (Running) return;
            stop = false;
            worker = new Thread(Loop) { IsBackground = true, Name = "Réseau en partie", Priority = ThreadPriority.BelowNormal };
            worker.Start();
        }

        public static void Stop() { stop = true; }

        /// <summary>Change l'adresse du serveur d'un jeu (vide = retrouvée toute seule).</summary>
        public static void SetServer(string game, string address)
        {
            if (string.IsNullOrEmpty(game)) return;
            address = CleanAddress(address);
            if (address.Length == 0) Settings.Servers.Remove(game); else Settings.Servers[game] = address;
            SaveSettings();
            lock (gate) if (current != null && current.Game == game) { current.Server = ""; current.Target = ""; current.TargetNote = ""; }
            retarget = true;
        }

        /// <summary>« 1.2.3.4:28015 » → « 1.2.3.4 » ; garde un nom d'hôte tel quel.</summary>
        public static string CleanAddress(string a)
        {
            a = (a ?? "").Trim();
            if (a.StartsWith("client.connect", StringComparison.OrdinalIgnoreCase)) a = a.Substring(14).Trim();
            a = a.Trim('"', '\'', ' ');
            if (a.StartsWith("[")) { int e = a.IndexOf(']'); if (e > 0) return a.Substring(1, e - 1); }
            if (a.Count(c => c == ':') == 1) a = a.Substring(0, a.IndexOf(':'));
            return a;
        }

        // ============================================================ boucle

        static volatile bool retarget;

        static void Loop()
        {
            var pings = new[] { new Ping(), new Ping(), new Ping() };
            var buf = new byte[32];
            var opts = new PingOptions(64, true);
            DateTime lastCheck = DateTime.MinValue, lastTarget = DateTime.MinValue;
            long lastRx = -1, lastTx = -1; DateTime lastBytes = DateTime.MinValue;
            NetworkInterface nic = null; DateTime nicAt = DateTime.MinValue;
            string gw = "";
            Task targetJob = null;
            try
            {
                while (!stop)
                {
                    var t0 = DateTime.Now;
                    // ---- un jeu ?
                    if ((t0 - lastCheck).TotalSeconds >= 2)
                    {
                        lastCheck = t0;
                        string label; int pid;
                        bool game = TempRecorder.FullscreenApp(out label, out pid);
                        GSession done = null;
                        lock (gate)
                        {
                            if (current != null && (!Alive(currentPid) || (game && pid != currentPid)))
                            { done = current; current = null; }
                            if (current == null && game)
                            {
                                current = new GSession { Game = label, Start = t0, End = t0 };
                                currentPid = pid; LastGame = label;
                                retarget = true; lastRx = -1;
                            }
                        }
                        if (done != null) Close(done);
                    }
                    GSession s;
                    lock (gate) s = current;
                    if (s == null) { Thread.Sleep(1000); continue; }

                    // ---- carte réseau et box (relues de temps en temps)
                    if ((t0 - nicAt).TotalSeconds > 30 || nic == null)
                    {
                        nicAt = t0;
                        try { nic = PcAJourApp.NetCheck.Outgoing(); } catch { nic = null; }
                        var a = Quality.ReadAdapter(false);
                        gw = a != null ? a.Gateway : "";
                    }

                    // ---- serveur du jeu
                    if ((retarget || (s.Target.Length == 0 && (t0 - lastTarget).TotalSeconds > 10)) && (targetJob == null || targetJob.IsCompleted))
                    {
                        retarget = false; lastTarget = t0;
                        var sess = s; int pid = currentPid;
                        targetJob = Task.Run(() => FindTarget(sess, pid));
                    }

                    // ---- mesures de la seconde
                    string target; lock (gate) target = s.Target;
                    var tasks = new[]
                    {
                        gw.Length > 0 ? One(pings[0], gw, buf, opts) : Task.FromResult(-2),
                        One(pings[1], Quality.Internet[0], buf, opts),
                        target.Length > 0 ? One(pings[2], target, buf, opts) : Task.FromResult(-2)
                    };
                    try { Task.WaitAll(tasks, 1500); } catch { }
                    Func<Task<int>, int> res = t => t.IsCompleted && !t.IsFaulted ? t.Result : -1;
                    int box = res(tasks[0]), net = res(tasks[1]), srv = res(tasks[2]);
                    int load = 0;
                    try
                    {
                        if (nic != null)
                        {
                            var st = nic.GetIPStatistics();
                            long rx = st.BytesReceived, tx = st.BytesSent;
                            var now = DateTime.Now;
                            if (lastRx >= 0 && rx >= lastRx && tx >= lastTx) load = (int)(((rx - lastRx) + (tx - lastTx)) / Math.Max(0.2, (now - lastBytes).TotalSeconds) / 1024);
                            lastRx = rx; lastTx = tx; lastBytes = now;
                        }
                    }
                    catch { }
                    Add(s, box, net, srv, load, Procs());
                    var wait = 1000 - (int)(DateTime.Now - t0).TotalMilliseconds;
                    if (wait > 0) Thread.Sleep(wait);
                }
            }
            catch (Exception ex) { Program.LogError("Trafic : réseau en partie", ex); }
            GSession last;
            lock (gate) { last = current; current = null; }
            if (last != null) Close(last);
            foreach (var p in pings) p.Dispose();
            stop = true;
        }

        static bool Alive(int pid)
        {
            try { using (var p = Process.GetProcessById(pid)) return !p.HasExited; } catch { return false; }
        }

        static Task<int> One(Ping p, string host, byte[] buf, PingOptions opts)
        {
            return p.SendPingAsync(host, 1000, buf, opts).ContinueWith(t =>
            {
                if (t.IsFaulted || t.IsCanceled || t.Result.Status != IPStatus.Success) return -1;
                return (int)Math.Max(0, t.Result.RoundtripTime);
            });
        }

        /// <summary>Les programmes qui chargent la connexion en ce moment (si Trafic › Programmes tourne).</summary>
        static List<string> Procs()
        {
            var l = new List<string>();
            var snap = Traffic.Latest;
            if (snap == null || !Traffic.Running) return l;   // remis à null quand la surveillance est en pause ou arrêtée
            foreach (var p in snap.Procs.Where(p => p.Pid != currentPid && p.Down + p.Up > 50 * 1024).OrderByDescending(p => p.Down + p.Up).Take(3))
                l.Add(p.Label + " " + Traffic.Rate(p.Down + p.Up));
            return l;
        }

        // ============================================================ serveur du jeu

        static void FindTarget(GSession s, int pid)
        {
            try
            {
                string manual;
                string server = Settings.Servers.TryGetValue(s.Game, out manual) || (manual = Settings.Servers.Where(x => GameNames.Canon(x.Key) == s.Game).Select(x => x.Value).FirstOrDefault()) != null ? manual : null;
                string how = "donnée à la main";
                if (string.IsNullOrEmpty(server))
                {
                    server = FromTraffic(pid);
                    how = "trouvée par Trafic › Programmes";
                }
                if (string.IsNullOrEmpty(server)) return;
                IPAddress ip;
                if (!IPAddress.TryParse(server, out ip))
                {
                    try { ip = Dns.GetHostAddresses(server).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork); } catch { ip = null; }
                    if (ip == null) { lock (gate) { s.Server = server; s.TargetNote = "adresse introuvable : " + server; } return; }
                }
                // le serveur répond-il aux pings ?
                int ok = 0;
                using (var p = new Ping())
                    for (int i = 0; i < 3; i++) try { if (p.Send(ip, 1000).Status == IPStatus.Success) ok++; } catch { }
                if (ok > 0) { lock (gate) { s.Server = server; s.Target = ip.ToString(); s.TargetIsHop = false; s.TargetNote = "adresse " + how; } return; }
                // non : le dernier relais public qui répond, juste avant lui
                var hops = Route.Discover(ip.ToString(), () => stop);
                var last = hops.LastOrDefault(h => h.Ip != null && !Route.IsPrivate(h.Ip) && h.Ip != ip.ToString());
                lock (gate)
                {
                    s.Server = server;
                    if (last != null) { s.Target = last.Ip; s.TargetIsHop = true; s.TargetNote = "le serveur ne répond pas aux pings (courant pour les jeux) : on mesure le dernier relais avant lui, " + Traffic.Host(last.Ip) + " (relais n° " + last.N + ")"; }
                    else s.TargetNote = "le serveur ne répond pas aux pings, et aucun relais public avant lui non plus";
                }
            }
            catch { }
        }

        static string FromTraffic(int pid)
        {
            var snap = Traffic.Latest;
            if (snap == null) return null;
            var p = snap.Procs.FirstOrDefault(x => x.Pid == pid);
            if (p == null) return null;
            var r = p.Remotes.Where(x => !Route.IsPrivate(x.Ip)).OrderByDescending(x => x.Bytes).FirstOrDefault();
            return r == null ? null : r.Ip;
        }

        // ============================================================ mesures et pics

        /// <summary>Ajoute une seconde et repère les pics (perte, ou plus de 50 ms au-dessus de la normale de la dernière minute).</summary>
        internal static void Add(GSession s, int box, int net, int srv, int loadKo, List<string> procs)
        {
            lock (gate)
            {
                s.Box.Add(box); s.Net.Add(net); s.Srv.Add(srv); s.Load.Add(loadKo);
                int i = s.Box.Count - 1;
                s.End = s.Start.AddSeconds(i + 1);
                // ce qui compte pour le joueur : le serveur si on le mesure, sinon Internet
                var main = srv != -2 ? s.Srv : s.Net;
                int v = main[i];
                double med = Median(main, i, 60);
                bool spike = v == -1 || (med >= 0 && v > med + 50);
                if (!spike) return;
                double bmed = Median(s.Box, i, 60), nmed = Median(s.Net, i, 60);
                string where = box == -1 && net == -1 || (box >= 0 && bmed >= 0 && box > bmed + 40) ? "box"
                    : net == -1 || (net >= 0 && nmed >= 0 && net > nmed + 40) ? "ligne" : srv != -2 ? "serveur" : "ligne";
                var last = s.Spikes.LastOrDefault();
                if (last != null && last.At + last.Seconds >= i - 1)
                {
                    last.Seconds = i - last.At + 1;
                    if (v > last.Ms) last.Ms = v;
                    if (v == -1) last.Lost = true;
                    if (Rank(where) < Rank(last.Where)) last.Where = where;
                    last.Load = Math.Max(last.Load, loadKo * 1024.0);
                    foreach (var p in procs) if (!last.Procs.Any(x => Name(x) == Name(p)) && last.Procs.Count < 3) last.Procs.Add(p);
                }
                else s.Spikes.Add(new GSpike { At = i, Ms = v, Lost = v == -1, Where = where, Load = loadKo * 1024.0, Procs = procs.ToList() });
            }
        }

        static int Rank(string w) { return w == "box" ? 0 : w == "ligne" ? 1 : 2; }
        static string Name(string proc) { int k = proc.LastIndexOf(' '); k = k > 0 ? proc.LastIndexOf(' ', k - 1) : -1; return k > 0 ? proc.Substring(0, k) : proc; }

        /// <summary>Médiane des valeurs reçues sur les n secondes avant i (-1 si rien).</summary>
        static double Median(List<int> l, int i, int n)
        {
            var w = new List<int>();
            for (int k = Math.Max(0, i - n); k < i; k++) if (l[k] >= 0) w.Add(l[k]);
            if (w.Count < 5) return -1;
            w.Sort();
            return w[w.Count / 2];
        }

        static void Close(GSession s)
        {
            if (s.Box.Count < 120) return;   // moins de 2 minutes : on ne garde pas
            Save(s);
            var h = Ended; if (h != null) try { h(); } catch { }
            var r = Judge(s);
            if (r.Level > 0 && System.Windows.Application.Current != null)
                System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (Shell.Current != null && !Shell.Current.Still) Shell.Current.Notify("Rapport de partie : " + s.Game, r.Title, "trafic");
                }));
        }

        // ============================================================ fichiers

        public static void Save(GSession s)
        {
            if (NoSave) return;
            try
            {
                Directory.CreateDirectory(Dir);
                var f = Path.Combine(Dir, s.Start.ToString("yyyyMMdd-HHmmss") + ".json");
                Json.Save(f, s);
                s.File = f;
                var old = Directory.GetFiles(Dir, "2*.json").OrderByDescending(x => x).Skip(20).ToList();
                foreach (var o in old) try { System.IO.File.Delete(o); } catch { }
            }
            catch { }
        }

        public static List<GSession> Load()
        {
            var l = new List<GSession>();
            try
            {
                if (!Directory.Exists(Dir)) return l;
                foreach (var f in Directory.GetFiles(Dir, "2*.json").OrderByDescending(x => x).Take(20))
                {
                    var s = Json.Load<GSession>(f);
                    if (s == null) continue;
                    s.Game = GameNames.Canon(s.Game);
                    s.Start = s.Start.ToLocalTime(); s.End = s.End.ToLocalTime(); s.File = f;
                    l.Add(s);
                }
            }
            catch { }
            return l;
        }

        public static void Delete(GSession s) { try { if (s.File != null) System.IO.File.Delete(s.File); } catch { } }

        // ============================================================ rapport

        public static GReport Judge(GSession s)
        {
            var r = new GReport();
            var samples = new List<QSample>();
            for (int i = 0; i < s.Box.Count; i++) samples.Add(new QSample { T = s.Start.AddSeconds(i), Box = s.Box[i] == -2 ? -2 : s.Box[i], Net = s.Net[i] });
            var v = Quality.Summarize(samples);
            int cuts = 0, run = 0;
            foreach (var x in samples) { if (x.Net < 0) { run++; if (run == 3) cuts++; } else run = 0; }
            Quality.Judge(v, Quality.Adapter ?? Quality.ReadAdapter(false), cuts);
            r.Line = v;
            var srv = s.Srv.Where(x => x != -2).ToList();
            bool measured = srv.Count >= 20;
            if (measured)
            {
                var okv = srv.Where(x => x >= 0).ToList();
                if (okv.Count > 0) { r.SrvAvg = okv.Average(); r.SrvMax = okv.Max(); }
                r.SrvLoss = 100.0 * srv.Count(x => x == -1) / srv.Count;
            }
            r.SrvSpikes = s.Spikes.Count(x => x.Where == "serveur");
            // pics tombés pendant que la connexion était chargée (plus de 1 Mo/s, ou 4 fois la charge habituelle)
            var loads = s.Load.Where(x => x >= 0).OrderBy(x => x).ToList();
            double usual = loads.Count > 0 ? loads[loads.Count / 2] : 0;
            double heavy = Math.Max(1024 * 1024, usual * 1024 * 4);
            r.LoadedSpikes = s.Spikes.Count(x => x.Load >= heavy);
            r.Culprits = s.Spikes.SelectMany(x => x.Procs.Select(Name)).GroupBy(x => x).OrderByDescending(g => g.Count()).Select(g => g.Key).Take(3).ToList();
            string target = s.TargetIsHop ? "le dernier relais avant le serveur" : "le serveur du jeu";
            string loadedNote = "";
            if (s.Spikes.Count > 0 && r.LoadedSpikes * 100 >= s.Spikes.Count * 40)
                loadedNote = " " + r.LoadedSpikes + " pic" + (r.LoadedSpikes > 1 ? "s" : "") + " sur " + s.Spikes.Count + " sont tombés pendant que ta connexion était très chargée"
                    + (r.Culprits.Count > 0 ? " (" + string.Join(", ", r.Culprits) + ")" : " (allume Trafic › Programmes sans la pause en jeu pour savoir par qui)") + " : coupe ces téléchargements pendant que tu joues.";

            if (v.Level == 2) { r.Level = 2; r.Title = v.Title; r.Text = v.Text + loadedNote; return r; }
            bool srvLoss = measured && r.SrvLoss >= 1 && r.SrvLoss >= v.NetLoss + 0.5;
            bool srvJumpy = measured && r.SrvSpikes * 100.0 / Math.Max(1, srv.Count) >= 1;
            if (srvLoss || srvJumpy)
            {
                r.Level = srvLoss && r.SrvLoss >= 2 ? 2 : 1;
                r.Title = "Le souci vient du serveur du jeu (ou du trajet vers lui)";
                r.Text = "Ta box et Internet sont restés propres pendant la partie" + (v.NetAvg >= 0 ? " (" + Quality.Ms(v.NetAvg) + ", " + Quality.Pct(v.NetLoss) + " de pertes)" : "") + ", mais " + target + " "
                    + (srvLoss ? "a perdu " + Quality.Pct(r.SrvLoss) + " des paquets" : "a eu " + r.SrvSpikes + " pics de lag") + ". Ni ton PC ni ta ligne n'y sont pour rien : essaie un autre serveur, ou lance « Trajet vers le serveur » pour voir où ça se dégrade." + loadedNote;
                return r;
            }
            if (loadedNote.Length > 0) { r.Level = 1; r.Title = "Des lags quand ta connexion était chargée"; r.Text = loadedNote.Trim(); return r; }
            if (v.Level == 1) { r.Level = 1; r.Title = v.Title; r.Text = v.Text; return r; }
            r.Level = 0;
            r.Title = s.Spikes.Count == 0 ? "Partie propre" : "Partie propre, quelques pics isolés";
            r.Text = "Rien de perdu entre ton PC, ta box, Internet" + (measured ? " et " + target + " (" + Quality.Ms(r.SrvAvg) + " en moyenne)" : "") + "."
                + (s.Spikes.Count > 0 ? " " + s.Spikes.Count + " pic" + (s.Spikes.Count > 1 ? "s" : "") + " isolé" + (s.Spikes.Count > 1 ? "s" : "") + ", sans cause qui revient." : "")
                + (measured ? "" : " Le serveur du jeu n'a pas été mesuré : donne son adresse ci-dessus pour la prochaine fois.");
            return r;
        }
    }

    // ================================================================ trajet

    /// <summary>Un relais sur le trajet.</summary>
    public class Hop
    {
        public int N;
        public string Ip;                  // null = ne répond pas
        public int Sent, Lost;
        public double Sum, Min = double.MaxValue, Max;
        public string Zone = "";
        public double Avg { get { int ok = Sent - Lost; return ok > 0 ? Sum / ok : -1; } }
        public double Loss { get { return Sent == 0 ? 0 : 100.0 * Lost / Sent; } }
    }

    public class RouteVerdict { public int Level; public string Title = "", Text = ""; public int BadFrom = -1; public bool Reached; }

    /// <summary>Trajet vers un serveur, à la façon de pathping : on trouve les relais (TTL 1 à 30), puis on pingue chacun directement plusieurs fois.</summary>
    public static class Route
    {
        public static bool IsPrivate(string ip)
        {
            IPAddress a;
            if (ip == null || !IPAddress.TryParse(ip, out a) || a.AddressFamily != AddressFamily.InterNetwork) return true;
            var b = a.GetAddressBytes();
            return b[0] == 10 || b[0] == 127 || (b[0] == 172 && b[1] >= 16 && b[1] < 32) || (b[0] == 192 && b[1] == 168) || (b[0] == 100 && b[1] >= 64 && b[1] < 128) || (b[0] == 169 && b[1] == 254) || b[0] == 0;
        }

        /// <summary>Les relais jusqu'à la destination (une seule passe, deux essais pour ceux qui se taisent).</summary>
        public static List<Hop> Discover(string ip, Func<bool> cancel)
        {
            var found = new string[31];
            int reached = 0;
            var buf = new byte[32];
            for (int pass = 0; pass < 2 && !cancel(); pass++)
            {
                var tasks = new List<Task>();
                for (int ttl = 1; ttl <= 30; ttl++)
                {
                    if (found[ttl] != null) continue;
                    int t = ttl;
                    tasks.Add(Task.Run(() =>
                    {
                        try
                        {
                            using (var p = new Ping())
                            {
                                var rep = p.Send(ip, 1500, buf, new PingOptions(t, true));
                                if (rep.Status == IPStatus.TtlExpired || rep.Status == IPStatus.Success)
                                {
                                    found[t] = rep.Address.ToString();
                                    if (rep.Status == IPStatus.Success) lock (found) { if (reached == 0 || t < reached) reached = t; }
                                }
                            }
                        }
                        catch { }
                    }));
                }
                Task.WaitAll(tasks.ToArray(), 6000);
                if (reached > 0 && Enumerable.Range(1, reached).All(k => found[k] != null)) break;
            }
            int end = reached > 0 ? reached : Enumerable.Range(1, 30).Where(k => found[k] != null).DefaultIfEmpty(0).Max();
            var l = new List<Hop>();
            for (int k = 1; k <= end; k++)
            {
                // après la destination, des relais répondent parfois avec l'adresse de la destination elle-même
                l.Add(new Hop { N = k, Ip = found[k] });
                if (found[k] == ip) break;
            }
            return l;
        }

        /// <summary>Trajet complet : découverte puis « rounds » tours de ping sur chaque relais. progress reçoit la liste à chaque tour.</summary>
        public static List<Hop> Trace(string host, int rounds, string gateway, Action<List<Hop>, int> progress, Func<bool> cancel)
        {
            IPAddress ip;
            if (!IPAddress.TryParse(host, out ip))
            {
                ip = Dns.GetHostAddresses(host).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
                if (ip == null) throw new Exception("Adresse introuvable : " + host);
            }
            var hops = Discover(ip.ToString(), cancel);
            Zones(hops, ip.ToString(), gateway);
            if (progress != null) progress(hops, 0);
            var buf = new byte[32];
            for (int r = 1; r <= rounds && !cancel(); r++)
            {
                var t0 = DateTime.Now;
                var tasks = new List<Task>();
                foreach (var h in hops.Where(x => x.Ip != null))
                {
                    var hop = h;
                    tasks.Add(Task.Run(() =>
                    {
                        long ms = -1;
                        try
                        {
                            using (var p = new Ping())
                            {
                                var sw = Stopwatch.StartNew();
                                var rep = p.Send(hop.Ip, 1000, buf, new PingOptions(64, true));
                                if (rep.Status == IPStatus.Success) ms = rep.RoundtripTime > 0 ? rep.RoundtripTime : sw.ElapsedMilliseconds;
                            }
                        }
                        catch { }
                        lock (hop)
                        {
                            hop.Sent++;
                            if (ms < 0) hop.Lost++;
                            else { hop.Sum += ms; hop.Min = Math.Min(hop.Min, ms); hop.Max = Math.Max(hop.Max, ms); }
                        }
                    }));
                }
                Task.WaitAll(tasks.ToArray(), 3000);
                if (progress != null) progress(hops, r);
                var wait = 1000 - (int)(DateTime.Now - t0).TotalMilliseconds;
                if (wait > 0) Thread.Sleep(wait);
            }
            return hops;
        }

        /// <summary>Box, opérateur, trajet, serveur.</summary>
        public static void Zones(List<Hop> hops, string dest, string gateway)
        {
            int firstPublic = -1;
            foreach (var h in hops)
            {
                if (h.Ip != null && h.Ip == dest) h.Zone = "Serveur";
                else if (h.N == 1 || (h.Ip != null && h.Ip == gateway)) h.Zone = "Ta box";
                else if (h.Ip != null && IsPrivate(h.Ip)) h.Zone = "Ton opérateur";
                else
                {
                    if (firstPublic < 0 && h.Ip != null) firstPublic = h.N;
                    h.Zone = firstPublic < 0 || h.N <= firstPublic + 1 ? "Ton opérateur" : "Trajet";
                }
            }
            // les deux derniers relais avant le serveur : chez son hébergeur
            var resp = hops.Where(h => h.Ip != null && h.Zone == "Trajet").ToList();
            if (hops.Any(h => h.Zone == "Serveur")) foreach (var h in resp.Skip(Math.Max(0, resp.Count - 1))) h.Zone = "Près du serveur";
        }

        public static RouteVerdict Judge(List<Hop> hops)
        {
            var v = new RouteVerdict();
            var resp = hops.Where(h => h.Ip != null && h.Sent > 0).ToList();
            if (resp.Count == 0) { v.Level = 2; v.Title = "Aucun relais ne répond"; v.Text = "Même ta box ne répond pas : vérifie que tu es bien connecté."; return v; }
            var end = resp.Last();
            v.Reached = end.Zone == "Serveur";
            string reach = v.Reached ? "" : " Le serveur lui-même ne répond pas aux pings (c'est courant pour les serveurs de jeu) : le relevé s'arrête au dernier relais qui répond.";
            // gros saut de temps de réponse
            string jump = "";
            double best = 0; Hop ja = null, jb = null;
            for (int i = 1; i < resp.Count; i++)
                if (resp[i].Avg >= 0 && resp[i - 1].Avg >= 0 && resp[i].Avg - resp[i - 1].Avg > best) { best = resp[i].Avg - resp[i - 1].Avg; ja = resp[i - 1]; jb = resp[i]; }
            if (best >= 30 && end.Avg >= 50) jump = " Le temps de réponse grimpe de " + Math.Round(best) + " ms entre le relais " + ja.N + " et le " + jb.N + " : c'est là que le trajet est long (distance, câble sous la mer ou détour), rien d'anormal si le serveur est loin.";
            double endLoss = end.Loss;
            if (endLoss < 2)
            {
                v.Level = 0; v.Title = v.Reached ? "Aucune perte jusqu'au serveur" : "Aucune perte jusqu'au dernier relais";
                var mid = resp.Where(h => h != end && h.Loss >= 2).ToList();
                v.Text = "Tout arrive à bon port (" + Quality.Ms(end.Avg) + " au bout)." + (mid.Count > 0 ? " " + (mid.Count == 1 ? "Le relais " + mid[0].N + " ne répond" : "Les relais " + string.Join(", ", mid.Select(h => h.N)) + " ne répondent") + " pas à tout, mais comme les suivants ne perdent rien, c'est juste qu'ils traitent les pings en dernier : ce n'est pas un souci." : "") + jump + reach;
                return v;
            }
            // premier relais à partir duquel la perte tient jusqu'au bout
            double floor = Math.Max(2, endLoss * 0.5);
            int k = resp.Count - 1;
            while (k > 0 && resp[k - 1].Loss >= floor) k--;
            var bad = resp[k];
            v.BadFrom = bad.N;
            v.Level = endLoss >= 5 ? 2 : 1;
            string who = Traffic.Host(bad.Ip);
            if (bad.Zone == "Ta box")
            { v.Title = "Les pertes commencent chez toi"; v.Text = "Dès ta box, " + Quality.Pct(bad.Loss) + " des paquets se perdent, et ça continue jusqu'au bout : le souci est entre ton PC et la box (Wi-Fi, câble, carte réseau). Regarde l'onglet « Qualité de connexion »."; }
            else if (bad.Zone == "Ton opérateur")
            { v.Title = "Les pertes commencent chez ton opérateur"; v.Text = "Ta box va bien, mais à partir du relais " + bad.N + " (" + who + "), " + Quality.Pct(bad.Loss) + " des paquets se perdent jusqu'au bout. Redémarre la box ; si ça dure, montre ce relevé à ton opérateur."; }
            else if (bad.Zone == "Serveur" || bad.Zone == "Près du serveur")
            { v.Title = "Les pertes sont au bout, chez l'hébergeur du serveur"; v.Text = "Tout le trajet est propre jusqu'au relais " + bad.N + " (" + who + "), tout près du serveur, qui perd " + Quality.Pct(bad.Loss) + " : ni toi ni ton opérateur n'y pouvez rien. Change de serveur si ça dure."; }
            else
            { v.Title = "Les pertes commencent en chemin"; v.Text = "Ta box et ton opérateur vont bien ; c'est à partir du relais " + bad.N + " (" + who + "), sur le trajet vers le serveur, que " + Quality.Pct(bad.Loss) + " des paquets se perdent jusqu'au bout. Souvent passager ; sinon un serveur dans un autre pays ou chez un autre hébergeur passera par un autre chemin."; }
            v.Text += jump + reach;
            return v;
        }
    }
}
