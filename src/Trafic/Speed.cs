using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Web.Script.Serialization;

namespace MyDashboard.TraficApp
{
    /// <summary>Un test de débit : réception, envoi (Mbit/s) et temps de réponse du serveur (ms).</summary>
    public class SpeedResult
    {
        public DateTime When;
        public double Down = -1, Up = -1, Ping = -1;
        public string Kind = "", Link = "", Error;
        public int Signal = -1;
        public long Bytes;
    }

    /// <summary>
    /// Test de débit façon speedtest, sur le serveur Cloudflare le plus proche (speed.cloudflare.com, gratuit, sans compte).
    /// Plusieurs téléchargements en parallèle pendant ~10 s, puis des envois pendant ~8 s ; les 2 premières secondes ne comptent pas
    /// (le temps que la connexion prenne sa vitesse). Rien n'est écrit sur le disque, les données reçues sont jetées.
    /// </summary>
    public static class SpeedTest
    {
        public const string Host = "https://speed.cloudflare.com/";
        public static volatile bool Busy;
        static string FilePath { get { return Path.Combine(Quality.Dir, "debit.json"); } }
        static List<SpeedResult> history;
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        public static List<SpeedResult> History
        {
            get
            {
                if (history == null)
                {
                    try { if (File.Exists(FilePath)) history = Json.Deserialize<List<SpeedResult>>(File.ReadAllText(FilePath)); } catch { }
                    if (history == null) history = new List<SpeedResult>();
                    foreach (var h in history) h.When = h.When.ToLocalTime();
                }
                return history;
            }
        }

        static void Keep(SpeedResult r)
        {
            History.Insert(0, r);
            if (history.Count > 20) history.RemoveRange(20, history.Count - 20);
            if (Quality.NoSave) return;
            try { Directory.CreateDirectory(Quality.Dir); File.WriteAllText(FilePath, Json.Serialize(history)); } catch { }
        }

        /// <summary>
        /// Lance le test (bloquant : à appeler hors de l'interface). progress(étape, valeur, avancement 0..1) :
        /// étape "ping" (ms), "down" ou "up" (Mbit/s).
        /// </summary>
        public static SpeedResult Run(Action<string, double, double> progress, int downSec = 10, int upSec = 8, int streams = 6, bool keep = true)
        {
            var r = new SpeedResult { When = DateTime.Now };
            var a = Quality.ReadAdapter(false);
            if (a != null)
            {
                r.Kind = a.Kind; r.Signal = a.Signal;
                r.Link = a.Speed > 0 ? (a.Speed >= 1000000000 ? (a.Speed / 1e9).ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) + " Gbit/s" : (a.Speed / 1e6).ToString("0") + " Mbit/s") : "";
            }
            Busy = true;
            try
            {
                var sp = ServicePointManager.FindServicePoint(new Uri(Host));
                if (sp.ConnectionLimit < streams * 2 + 2) sp.ConnectionLimit = streams * 2 + 2;
                r.Ping = Ping(progress);
                if (r.Ping < 0) { r.Error = "le serveur de test ne répond pas (pas d'Internet, ou un pare-feu bloque speed.cloudflare.com)"; return r; }
                long got;
                r.Down = Transfer(false, downSec, streams, progress, out got); r.Bytes += got;
                r.Up = Transfer(true, upSec, Math.Max(1, streams - 2), progress, out got); r.Bytes += got;
                if (r.Down <= 0) r.Error = "le téléchargement n'a pas abouti";
            }
            catch (Exception ex) { r.Error = ex.Message; }
            finally
            {
                Busy = false;
                if (keep && r.Error == null) Keep(r);
            }
            return r;
        }

        static HttpWebRequest Request(string path)
        {
            var rq = (HttpWebRequest)WebRequest.Create(Host + path);
            rq.UserAgent = "MyDashboard";
            rq.Timeout = 15000; rq.ReadWriteTimeout = 15000;
            rq.AutomaticDecompression = DecompressionMethods.None;
            rq.Proxy = null;
            return rq;
        }

        /// <summary>
        /// Temps de réponse : la médiane de 10 pings vers 1.1.1.1 (Cloudflare) ; si le ping est bloqué, 8 petites requêtes web.
        /// Le serveur de test doit répondre dans tous les cas (sinon : -1).
        /// </summary>
        static double Ping(Action<string, double, double> progress)
        {
            try { using (var resp = Request("__down?bytes=0").GetResponse()) using (var s = resp.GetResponseStream()) s.ReadByte(); }
            catch { return -1; }
            var icmp = new List<double>();
            using (var p = new System.Net.NetworkInformation.Ping())
                for (int i = 0; i < 10; i++)
                {
                    try
                    {
                        var rep = p.Send(Quality.Internet[0], 1000);
                        if (rep.Status == System.Net.NetworkInformation.IPStatus.Success) icmp.Add(rep.RoundtripTime);
                    }
                    catch { }
                    if (icmp.Count > 0 && progress != null) progress("ping", icmp.OrderBy(x => x).ElementAt(icmp.Count / 2), (i + 1) / 10.0);
                    Thread.Sleep(100);
                }
            if (icmp.Count >= 3) { icmp.Sort(); return Math.Max(1, icmp[icmp.Count / 2]); }
            var l = new List<double>();
            for (int i = 0; i < 9; i++)
            {
                try
                {
                    var rq = Request("__down?bytes=0");
                    var sw = Stopwatch.StartNew();
                    using (var resp = rq.GetResponse()) using (var s = resp.GetResponseStream()) s.ReadByte();
                    sw.Stop();
                    if (i > 0) l.Add(sw.Elapsed.TotalMilliseconds);
                    if (l.Count > 0 && progress != null) progress("ping", l.OrderBy(x => x).ElementAt(l.Count / 2), (i + 1) / 9.0);
                }
                catch { if (i == 0) return -1; }
            }
            if (l.Count == 0) return -1;
            l.Sort();
            return l[l.Count / 2];
        }

        /// <summary>Téléchargements (ou envois) en parallèle pendant « seconds » secondes ; renvoie le débit en Mbit/s.</summary>
        static double Transfer(bool up, int seconds, int streams, Action<string, double, double> progress, out long bytes)
        {
            long total = 0;
            var sw = Stopwatch.StartNew();
            long end = seconds * 1000L;
            var threads = new List<Thread>();
            var payload = up ? new byte[65536] : null;
            if (up) new Random(1).NextBytes(payload);
            for (int i = 0; i < streams; i++)
            {
                var th = new Thread(() =>
                {
                    var buf = new byte[65536];
                    while (sw.ElapsedMilliseconds < end)
                    {
                        HttpWebRequest rq = null;
                        try
                        {
                            if (up)
                            {
                                const int size = 16 << 20;
                                rq = Request("__up");
                                rq.Method = "POST"; rq.ContentType = "application/octet-stream";
                                rq.ContentLength = size; rq.AllowWriteStreamBuffering = false; rq.SendChunked = false;
                                using (var s = rq.GetRequestStream())
                                    for (int sent = 0; sent < size && sw.ElapsedMilliseconds < end; sent += payload.Length)
                                    {
                                        s.Write(payload, 0, payload.Length);
                                        Interlocked.Add(ref total, payload.Length);
                                    }
                                if (sw.ElapsedMilliseconds < end) using (var resp = rq.GetResponse()) { }
                            }
                            else
                            {
                                rq = Request("__down?bytes=" + (50 << 20));
                                using (var resp = rq.GetResponse())
                                using (var s = resp.GetResponseStream())
                                {
                                    int n;
                                    while (sw.ElapsedMilliseconds < end && (n = s.Read(buf, 0, buf.Length)) > 0) Interlocked.Add(ref total, n);
                                    if (sw.ElapsedMilliseconds >= end) rq.Abort();
                                }
                            }
                        }
                        catch { if (sw.ElapsedMilliseconds < end) Thread.Sleep(300); }
                        finally { if (rq != null && sw.ElapsedMilliseconds >= end) try { rq.Abort(); } catch { } }
                    }
                }) { IsBackground = true, Name = "Test de débit" };
                threads.Add(th);
                th.Start();
            }
            double warmT = 0; long warmB = 0; bool warm = false; double rate = 0;
            while (sw.ElapsedMilliseconds < end)
            {
                Thread.Sleep(250);
                double t = sw.Elapsed.TotalSeconds; long b = Interlocked.Read(ref total);
                if (!warm && t >= Math.Min(2, seconds / 4.0)) { warm = true; warmT = t; warmB = b; }
                rate = warm && t - warmT > 0.4 ? (b - warmB) * 8 / 1e6 / (t - warmT) : b * 8 / 1e6 / Math.Max(0.1, t);
                if (progress != null) progress(up ? "up" : "down", rate, Math.Min(1, t / seconds));
            }
            foreach (var th in threads) th.Join(3000);
            bytes = Interlocked.Read(ref total);
            return bytes == 0 ? -1 : rate;
        }

        public static string Mbps(double v)
        {
            if (v < 0) return "—";
            return (v < 10 ? v.ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) : Math.Round(v).ToString()) + " Mbit/s";
        }

        /// <summary>Ce que veut dire le résultat, en clair.</summary>
        public static string Explain(SpeedResult r)
        {
            if (r.Error != null) return "Test impossible : " + r.Error + ".";
            string lvl = r.Down >= 300 ? "Très rapide : tout passe, même plusieurs téléchargements et du streaming en même temps."
                : r.Down >= 100 ? "Rapide : largement assez pour jouer, streamer et télécharger."
                : r.Down >= 30 ? "Correct : jeu en ligne et vidéo 4K OK, les gros téléchargements prennent un peu de temps."
                : r.Down >= 8 ? "Lent : le jeu en ligne passe, mais un téléchargement à côté le fera ramer."
                : "Très lent : même une vidéo risque de ramer.";
            string ping = r.Ping >= 0 ? (r.Ping <= 30 ? " Temps de réponse très bon pour jouer." : r.Ping <= 60 ? " Temps de réponse correct pour jouer." : " Temps de réponse élevé : ça se sentira dans les jeux rapides.") : "";
            string wifi = r.Kind == "Wi-Fi"
                ? " Tu es en Wi-Fi" + (r.Signal >= 0 ? " (signal " + r.Signal + " %)" : "") + " : le Wi-Fi donne souvent la moitié, voire moins, de ce que la ligne peut faire" + (r.Link.Length > 0 ? " (liaison Wi-Fi annoncée à " + r.Link + ")" : "") + ". Pour connaître le vrai débit de la ligne, refais le test en câble."
                : "";
            return lvl + ping + wifi;
        }
    }
}
