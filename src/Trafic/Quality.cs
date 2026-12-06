using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace MyDashboard.TraficApp
{
    /// <summary>Une mesure par seconde : temps de réponse de la box et d'Internet (-1 = paquet perdu).</summary>
    public class QSample { public DateTime T; public int Box = -1, Net = -1; }

    /// <summary>Résumé d'une minute (gardé 7 jours).</summary>
    public class QMinute
    {
        public DateTime T;
        public int BoxN, BoxLost, NetN, NetLost, Spikes;
        public double BoxAvg, NetAvg, NetMax, Jitter;
    }

    /// <summary>Coupure : au moins 3 secondes sans réponse d'Internet.</summary>
    public class QOutage { public DateTime Start, End; public bool Local; public int Seconds { get { return (int)Math.Round((End - Start).TotalSeconds); } } }

    public class QSettings { public bool Enabled; }

    /// <summary>Résultat de l'analyse d'une période.</summary>
    public class QVerdict
    {
        public int Level;          // 0 propre, 1 moyen, 2 mauvais
        public string Title, Text;
        public double BoxAvg = -1, NetAvg = -1, BoxLoss, NetLoss, Jitter, NetMax;
        public int Count, Outages, Spikes;
        public bool BoxIgnores;    // la box laisse des pings sans réponse, mais Internet passe bien à travers elle
    }

    /// <summary>Adaptateur réseau utilisé pour sortir (celui qui a la passerelle).</summary>
    public class QAdapter { public string Name = "", Kind = "", Driver = ""; public long Speed; public string Gateway = ""; public DateTime DriverDate; public int Signal = -1; public string Band = ""; }

    /// <summary>
    /// « Qualité de connexion » : ping toutes les secondes vers la box et vers Internet (1.1.1.1 et 8.8.8.8),
    /// coupures notées, résumé par minute gardé 7 jours, et un verdict qui dit d'où vient le souci.
    /// Ping ordinaire (ICMP), sans droits administrateur, quelques octets par seconde.
    /// </summary>
    public static class Quality
    {
        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard", "qualite"); } }
        static string PrefsFile { get { return Path.Combine(Dir, "reglages.json"); } }
        static string MinutesFile { get { return Path.Combine(Dir, "minutes.json"); } }
        static string OutagesFile { get { return Path.Combine(Dir, "coupures.json"); } }
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        public static readonly string[] Internet = { "1.1.1.1", "8.8.8.8" };

        public static QSettings Settings = LoadSettings();
        public static readonly List<QSample> Recent = new List<QSample>();      // 10 dernières minutes
        static List<QMinute> minutes;
        static List<QOutage> outages;
        static readonly object gate = new object();
        static Thread worker;
        static volatile bool stop;
        public static DateTime RunUntil = DateTime.MaxValue;   // test de 30 s : arrêt tout seul
        public static DateTime Since;
        public static QAdapter Adapter;
        public static string Error;
        public static event Action OutageStarted;
        static QOutage open;
        static int lostRun;
        static DateTime lostSince;
        static int lostBoxDuring;

        public static bool Running { get { return worker != null && worker.IsAlive && !stop; } }

        static QSettings LoadSettings()
        {
            try { if (File.Exists(PrefsFile)) return Json.Deserialize<QSettings>(File.ReadAllText(PrefsFile)) ?? new QSettings(); } catch { }
            return new QSettings();
        }
        public static void SaveSettings() { try { Directory.CreateDirectory(Dir); File.WriteAllText(PrefsFile, Json.Serialize(Settings)); } catch { } }

        public static List<QMinute> Minutes
        {
            get
            {
                lock (gate)
                {
                    if (minutes == null)
                    {
                        try { minutes = File.Exists(MinutesFile) ? Json.Deserialize<List<QMinute>>(File.ReadAllText(MinutesFile)) : null; } catch { }
                        if (minutes == null) minutes = new List<QMinute>();
                        foreach (var m in minutes) m.T = m.T.ToLocalTime();
                    }
                    return minutes.ToList();
                }
            }
        }

        public static List<QOutage> Outages
        {
            get
            {
                lock (gate)
                {
                    if (outages == null)
                    {
                        try { outages = File.Exists(OutagesFile) ? Json.Deserialize<List<QOutage>>(File.ReadAllText(OutagesFile)) : null; } catch { }
                        if (outages == null) outages = new List<QOutage>();
                        foreach (var o in outages) { o.Start = o.Start.ToLocalTime(); o.End = o.End.ToLocalTime(); }
                    }
                    var l = outages.ToList();
                    if (open != null) l.Add(new QOutage { Start = open.Start, End = DateTime.Now, Local = open.Local });
                    return l;
                }
            }
        }

        public static bool NoSave;   // tests : rien n'est écrit

        static void Persist()
        {
            if (NoSave) return;
            try
            {
                Directory.CreateDirectory(Dir);
                List<QMinute> m; List<QOutage> o;
                lock (gate)
                {
                    var cut = DateTime.Now.AddDays(-7);
                    minutes.RemoveAll(x => x.T < cut);
                    outages.RemoveAll(x => x.Start < DateTime.Now.AddDays(-30));
                    m = minutes.ToList(); o = outages.ToList();
                }
                File.WriteAllText(MinutesFile, Json.Serialize(m));
                File.WriteAllText(OutagesFile, Json.Serialize(o));
            }
            catch { }
        }

        // ============================================================ mesure

        internal static void ResetForTest() { lock (gate) { minutes = new List<QMinute>(); outages = new List<QOutage>(); open = null; lostRun = 0; Recent.Clear(); } }

        public static void Start(TimeSpan? only = null)
        {
            RunUntil = only.HasValue ? DateTime.Now + only.Value : DateTime.MaxValue;
            if (Running) return;
            var m = Minutes; var o = Outages;   // chargement
            stop = false; Error = null;
            Since = DateTime.Now;
            lock (gate) Recent.Clear();
            worker = new Thread(Loop) { IsBackground = true, Name = "Qualité de connexion", Priority = ThreadPriority.BelowNormal };
            worker.Start();
        }

        public static void Stop() { stop = true; }

        static void Loop()
        {
            Adapter = ReadAdapter(false);
            Task.Run(() => { var a = ReadAdapter(true); if (a != null) Adapter = a; });
            var pings = new[] { new Ping(), new Ping(), new Ping() };
            var buf = new byte[32];
            var opts = new PingOptions(64, true);
            DateTime minuteStart = DateTime.Now;
            var minute = new List<QSample>();
            DateTime lastSave = DateTime.Now, lastAdapter = DateTime.Now;
            try
            {
                while (!stop && DateTime.Now < RunUntil)
                {
                    var t0 = DateTime.Now;
                    if (SpeedTest.Busy) { Thread.Sleep(1000); continue; }   // le test de débit sature la ligne : ces secondes-là ne comptent pas
                    if ((t0 - lastAdapter).TotalSeconds > 30) { lastAdapter = t0; var a = ReadAdapter(false); if (a != null && Adapter != null) { a.Driver = Adapter.Driver; a.DriverDate = Adapter.DriverDate; } if (a != null) Adapter = a; }
                    var gw = Adapter != null ? Adapter.Gateway : "";
                    var s = new QSample { T = t0 };
                    var tasks = new List<Task<int>>();
                    tasks.Add(gw.Length > 0 ? One(pings[0], gw, buf, opts) : Task.FromResult(-1));
                    tasks.Add(One(pings[1], Internet[0], buf, opts));
                    tasks.Add(One(pings[2], Internet[1], buf, opts));
                    try { Task.WaitAll(tasks.ToArray(), 1500); } catch { }
                    s.Box = tasks[0].IsCompleted && !tasks[0].IsFaulted ? tasks[0].Result : -1;
                    int a1 = tasks[1].IsCompleted && !tasks[1].IsFaulted ? tasks[1].Result : -1, a2 = tasks[2].IsCompleted && !tasks[2].IsFaulted ? tasks[2].Result : -1;
                    s.Net = a1 < 0 ? a2 : a2 < 0 ? a1 : Math.Min(a1, a2);
                    if (gw.Length == 0) s.Box = -2;   // pas de box connue
                    Add(s);
                    minute.Add(s);
                    if ((t0 - minuteStart).TotalSeconds >= 60) { Close(minute, minuteStart); minute = new List<QSample>(); minuteStart = t0; }
                    if ((t0 - lastSave).TotalMinutes >= 10) { lastSave = t0; Persist(); }
                    var wait = 1000 - (int)(DateTime.Now - t0).TotalMilliseconds;
                    if (wait > 0) Thread.Sleep(wait);
                }
            }
            catch (Exception ex) { Error = ex.Message; }
            if (minute.Count >= 20) Close(minute, minuteStart);
            lock (gate) if (open != null) { open.End = DateTime.Now; outages.Add(open); open = null; }
            Persist();
            foreach (var p in pings) p.Dispose();
            stop = true;
        }

        static Task<int> One(Ping p, string host, byte[] buf, PingOptions opts)
        {
            return p.SendPingAsync(host, 1000, buf, opts).ContinueWith(t =>
            {
                if (t.IsFaulted || t.IsCanceled || t.Result.Status != IPStatus.Success) return -1;
                return (int)Math.Max(0, t.Result.RoundtripTime);
            });
        }

        internal static void Add(QSample s)
        {
            QOutage started = null;
            lock (gate)
            {
                Recent.Add(s);
                var cut = s.T.AddMinutes(-10);
                int k = 0; while (k < Recent.Count && Recent[k].T < cut) k++;
                if (k > 0) Recent.RemoveRange(0, k);
                if (s.Net < 0)
                {
                    if (lostRun == 0) { lostSince = s.T; lostBoxDuring = 0; }
                    lostRun++;
                    if (s.Box == -1) lostBoxDuring++;
                    if (lostRun == 3 && open == null) { open = new QOutage { Start = lostSince, End = s.T, Local = lostBoxDuring >= 2 }; started = open; }
                    if (open != null) { open.End = s.T; open.Local = lostBoxDuring * 2 >= lostRun; }
                }
                else
                {
                    if (open != null) { open.End = s.T; outages.Add(open); open = null; }
                    lostRun = 0;
                }
            }
            if (started != null) { var h = OutageStarted; if (h != null) try { h(); } catch { } }
        }

        static void Close(List<QSample> l, DateTime t)
        {
            var m = Summarize(l);
            var q = new QMinute { T = t, BoxN = l.Count(x => x.Box != -2), BoxLost = l.Count(x => x.Box == -1), NetN = l.Count, NetLost = l.Count(x => x.Net < 0), BoxAvg = m.BoxAvg, NetAvg = m.NetAvg, NetMax = m.NetMax, Jitter = m.Jitter, Spikes = m.Spikes };
            lock (gate) minutes.Add(q);
        }

        // ============================================================ analyse

        /// <summary>Chiffres d'une série de mesures à la seconde.</summary>
        public static QVerdict Summarize(List<QSample> l)
        {
            var v = new QVerdict { Count = l.Count };
            var box = l.Where(x => x.Box >= 0).Select(x => (double)x.Box).ToList();
            var net = l.Where(x => x.Net >= 0).Select(x => (double)x.Net).ToList();
            int boxN = l.Count(x => x.Box != -2);
            if (box.Count > 0) v.BoxAvg = box.Average();
            if (net.Count > 0) { v.NetAvg = net.Average(); v.NetMax = net.Max(); }
            v.BoxLoss = boxN == 0 ? 0 : 100.0 * l.Count(x => x.Box == -1) / boxN;
            v.NetLoss = l.Count == 0 ? 0 : 100.0 * l.Count(x => x.Net < 0) / l.Count;
            double jit = 0; int jn = 0;
            for (int i = 1; i < l.Count; i++) if (l[i].Net >= 0 && l[i - 1].Net >= 0) { jit += Math.Abs(l[i].Net - l[i - 1].Net); jn++; }
            v.Jitter = jn == 0 ? 0 : jit / jn;
            if (net.Count > 4)
            {
                var sorted = net.OrderBy(x => x).ToList();
                double med = sorted[sorted.Count / 2];
                v.Spikes = net.Count(x => x > med + 60);
            }
            return v;
        }

        /// <summary>Chiffres d'une série de minutes (pondérés par le nombre de mesures).</summary>
        public static QVerdict Summarize(List<QMinute> l)
        {
            var v = new QVerdict();
            int n = l.Sum(x => x.NetN), bn = l.Sum(x => x.BoxN);
            v.Count = n;
            if (n == 0) return v;
            int bOk = l.Sum(x => x.BoxN - x.BoxLost), nOk = l.Sum(x => x.NetN - x.NetLost);
            if (bOk > 0) v.BoxAvg = l.Sum(x => x.BoxAvg * (x.BoxN - x.BoxLost)) / bOk;
            if (nOk > 0) v.NetAvg = l.Sum(x => x.NetAvg * (x.NetN - x.NetLost)) / nOk;
            v.NetMax = l.Max(x => x.NetMax);
            v.BoxLoss = bn == 0 ? 0 : 100.0 * l.Sum(x => x.BoxLost) / bn;
            v.NetLoss = 100.0 * l.Sum(x => x.NetLost) / n;
            v.Jitter = l.Sum(x => x.Jitter * x.NetN) / n;
            v.Spikes = l.Sum(x => x.Spikes);
            return v;
        }

        /// <summary>D'où vient le souci : PC ↔ box, box ↔ Internet, ou rien.</summary>
        public static QVerdict Judge(QVerdict v, QAdapter a, int outages)
        {
            v.Outages = outages;
            bool wifi = a != null && a.Kind == "Wi-Fi";
            string sig = wifi && a.Signal >= 0 ? " (signal " + a.Signal + " %" + (string.IsNullOrEmpty(a.Band) ? "" : ", " + a.Band) + ")" : "";
            if (v.Count < 20) { v.Level = 0; v.Title = "Pas assez de mesures"; v.Text = "Laisse tourner au moins une minute pour avoir un avis."; return v; }
            if (v.Count > 0 && v.NetAvg < 0 && v.BoxAvg < 0) { v.Level = 2; v.Title = "Pas de connexion"; v.Text = "Ni la box ni Internet ne répondent : câble débranché, Wi-Fi coupé ou carte réseau désactivée."; return v; }
            double boxSlow = wifi ? 25 : 6;
            double boxLost = v.BoxLoss * v.Count / 100.0, netLost = v.NetLoss * v.Count / 100.0;
            // Beaucoup de box répondent aux pings « quand elles ont le temps » : une réponse manquante ou lente de la box
            // n'est un vrai souci que si Internet, qui passe forcément par elle, en souffre aussi.
            bool lossReal = boxLost >= 1.5 && v.BoxLoss >= 1 && v.NetLoss >= v.BoxLoss * 0.5;
            bool slowReal = v.BoxAvg > boxSlow * 2 && v.NetAvg >= v.BoxAvg * 0.8;
            bool boxBad = lossReal || slowReal;
            bool boxMeh = !boxBad && ((boxLost >= 1 && v.NetLoss > 0 && v.NetLoss >= v.BoxLoss * 0.5) || (v.BoxAvg > boxSlow && v.NetAvg >= v.BoxAvg * 0.8));
            v.BoxIgnores = !boxBad && !boxMeh && (boxLost >= 1 || v.BoxAvg > boxSlow * 2);
            bool netBad = (v.NetLoss >= 1 && netLost >= 1.5) || outages > 0;
            bool jittery = v.Jitter >= 15 || v.Spikes * 100.0 / Math.Max(1, v.Count) >= 2;
            string what = lossReal ? "perd " + Pct(v.BoxLoss) + " des paquets" : "met " + Ms(v.BoxAvg) + " à répondre";
            if (boxBad && wifi)
            {
                v.Level = 2; v.Title = "Le souci vient du Wi-Fi, pas de la ligne";
                v.Text = "Entre le PC et la box, c'est le Wi-Fi qui fait le lien, et il " + what + (a.Signal >= 0 ? ", avec un signal de " + a.Signal + " %" + (string.IsNullOrEmpty(a.Band) ? "" : " en " + a.Band) : "") + ". En câble, la box répondrait en 1 ms sans rien perdre : Internet n'y est pour rien. "
                    + (a.Signal >= 0 && a.Signal < 50 ? "Ton signal est faible : rapproche le PC de la box, ou enlève ce qui gêne entre les deux. " : a.Signal >= 0 && a.Signal < 70 ? "Ton signal est moyen : se rapprocher de la box aide déjà. " : "")
                    + "Le plus efficace : un câble Ethernet, ou un boîtier CPL si la box est loin. Sinon : choisir le réseau 5 GHz de la box, et mettre à jour le pilote Wi-Fi (PC à Jour, onglet Réseau).";
                return v;
            }
            if (boxBad)
            {
                v.Level = 2; v.Title = "Le souci est chez toi : le câble ou la carte réseau";
                v.Text = "La box elle-même " + what + ", alors qu'elle est reliée par câble : la ligne n'y est pour rien. "
                    + "Essaie un autre câble ou une autre prise de la box, puis le pilote de la carte réseau" + (a != null && a.DriverDate.Year > 2000 && a.DriverDate < DateTime.Now.AddYears(-2) ? " (il date de " + a.DriverDate.Year + ")" : "") + ".";
                return v;
            }
            if (netBad)
            {
                v.Level = 2; v.Title = "La box va bien, c'est la ligne qui flanche";
                v.Text = "Ton PC parle sans souci à la box" + (wifi ? " (le Wi-Fi tient le coup" + sig + ")" : "") + ", mais Internet " + (v.NetLoss >= 1 ? "perd " + Pct(v.NetLoss) + " des paquets" : "a coupé " + outages + " fois") + ". "
                    + "Ça vient de la ligne ou de l'opérateur : redémarre la box, et si ça continue, montre ce relevé à ton opérateur.";
                return v;
            }
            string ignores = v.BoxIgnores ? " Ta box ne répond pas à tous les pings, mais Internet passe à travers elle sans perte : c'est sa façon de faire, pas un souci." : "";
            if (jittery || boxMeh)
            {
                v.Level = 1; v.Title = "Connexion irrégulière";
                v.Text = jittery
                    ? "Rien ne se perd, mais le temps de réponse saute souvent (" + Ms(v.Jitter) + " d'écart en moyenne" + (v.Spikes > 0 ? ", " + v.Spikes + " pics" : "") + "). En jeu, ça donne des petits retours en arrière. Souvent : un téléchargement en cours sur le réseau (regarde l'onglet Programmes)" + (wifi ? ", ou le Wi-Fi" + sig + "." : ".") + ignores
                    : (wifi ? "Le Wi-Fi" + sig + " perd ou retarde quelques paquets entre le PC et la box" : "Quelques paquets se perdent entre le PC et la box") + " (" + Pct(v.BoxLoss) + ", " + Ms(v.BoxAvg) + "). Rien de grave pour l'instant, à surveiller.";
                return v;
            }
            v.Level = 0; v.Title = "Connexion propre";
            v.Text = "Aucun paquet perdu vers Internet, temps de réponse stable (" + Ms(v.NetAvg) + ")" + (wifi ? ", Wi-Fi qui tient le coup" + sig : "") + ". Si un jeu a des retours en arrière, le souci vient plutôt de son serveur." + ignores;
            return v;
        }

        public static string Ms(double ms) { return ms < 0 ? "—" : (ms < 10 ? ms.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) : Math.Round(ms).ToString()) + " ms"; }
        public static string Pct(double p) { return (p < 10 ? p.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) : Math.Round(p).ToString()) + " %"; }

        // ============================================================ carte réseau

        public static QAdapter ReadAdapter(bool withDriver)
        {
            try
            {
                var outNi = PcAJourApp.NetCheck.Outgoing();   // pas Radmin VPN, Hamachi… : la carte qui mène vraiment à la box
                foreach (var ni in outNi != null ? new[] { outNi } : NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    var p = ni.GetIPProperties();
                    var gw = p.GatewayAddresses.Select(g => g.Address).FirstOrDefault(x => x.AddressFamily == AddressFamily.InterNetwork && !x.Equals(IPAddress.Any));
                    if (gw == null) continue;
                    var a = new QAdapter
                    {
                        Name = ni.Description, Gateway = gw.ToString(), Speed = ni.Speed,
                        Kind = ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet || ni.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet ? "Câble" : ni.NetworkInterfaceType.ToString()
                    };
                    if (a.Kind == "Wi-Fi")
                        try { var nl = new PcAJourApp.NetLink(); PcAJourApp.NetCheck.ReadWifi(nl); a.Signal = nl.Signal; a.Band = nl.Band ?? ""; } catch { }
                    if (withDriver)
                        try
                        {
                            using (var s = new ManagementObjectSearcher("SELECT DriverVersion, DriverDate FROM Win32_PnPSignedDriver WHERE DeviceName = '" + ni.Description.Replace("'", "\\'") + "'"))
                                foreach (ManagementObject mo in s.Get())
                                {
                                    a.Driver = (mo["DriverVersion"] ?? "").ToString();
                                    var d = mo["DriverDate"] as string;
                                    if (!string.IsNullOrEmpty(d)) a.DriverDate = ManagementDateTimeConverter.ToDateTime(d);
                                    break;
                                }
                        }
                        catch { }
                    return a;
                }
            }
            catch { }
            return null;
        }
    }
}
