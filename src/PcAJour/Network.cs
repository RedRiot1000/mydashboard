using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace MyDashboard.PcAJourApp
{
    /// <summary>La carte réseau qui sert à aller sur Internet.</summary>
    public class NetLink
    {
        public string Name, Description, Ip, Gateway, Mac;
        public bool Wifi;
        public long Speed;                       // bit/s annoncés par la carte
        public List<string> Dns = new List<string>();
        public bool Dhcp;
        public string Ssid, Band, Radio;
        public int Signal = -1;                  // %, Wi-Fi seulement
        public long RxErrors, TxErrors, RxPackets;
        public int OtherUp;                      // autres cartes branchées (Wi-Fi + câble en même temps…)
        public string Kind { get { return Wifi ? "Wi-Fi" : "Câble (Ethernet)"; } }
    }

    public class PingStats
    {
        public string Host;
        public List<long> Times = new List<long>();     // -1 = perdu
        public int Sent { get { return Times.Count; } }
        public int Lost { get { return Times.Count(t => t < 0); } }
        public double LossPct { get { return Sent == 0 ? 0 : Lost * 100.0 / Sent; } }
        IEnumerable<long> Ok { get { return Times.Where(t => t >= 0); } }
        public double Avg { get { return Ok.Any() ? Ok.Average() : -1; } }
        public long Max { get { return Ok.Any() ? Ok.Max() : -1; } }
        /// <summary>Gigue : écart moyen entre deux pings successifs.</summary>
        public double Jitter
        {
            get
            {
                var ok = Ok.ToList();
                if (ok.Count < 2) return 0;
                double s = 0;
                for (int i = 1; i < ok.Count; i++) s += Math.Abs(ok[i] - ok[i - 1]);
                return s / (ok.Count - 1);
            }
        }
    }

    public enum NetTone { Good, Info, Check, Fix }

    public class NetAdvice
    {
        public NetTone Tone;
        public string Title, Detail;
        public NetAdvice(NetTone t, string title, string detail) { Tone = t; Title = title; Detail = detail; }
    }

    public class NetResult
    {
        public NetLink Link;
        public PingStats Box, Internet;
        public long DnsMs = -1;
        public string DnsError;
        public double DownMbps = -1, UpMbps = -1;
        public string SpeedError;
        public DateTime When;
    }

    /// <summary>Mesures du mode « Réseau » de PC à Jour : carte, ping box / Internet, DNS, débit.</summary>
    public static class NetCheck
    {
        public const string Internet = "1.1.1.1";
        public const string SpeedHost = "https://speed.cloudflare.com";

        // =============================================================== carte

        static readonly string[] Virtual = { "virtual", "vpn", "tap-", "tap ", "wireguard", "hyper-v", "vmware", "virtualbox", "loopback", "zerotier", "tailscale", "radmin", "hamachi", "npcap", "wintun", "openvpn", "nordlynx", "proton" };

        static bool IsVirtual(NetworkInterface ni)
        {
            var d = (ni.Description + " " + ni.Name).ToLowerInvariant();
            return Virtual.Any(v => d.Contains(v)) || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Ppp;
        }

        static IPAddress GatewayOf(NetworkInterface ni)
        {
            try
            {
                return ni.GetIPProperties().GatewayAddresses.Select(g => g.Address)
                    .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));
            }
            catch { return null; }
        }

        [System.Runtime.InteropServices.DllImport("iphlpapi.dll")]
        static extern int GetBestInterface(uint destAddr, out uint bestIfIndex);

        static int IfIndex(NetworkInterface n) { try { var p = n.GetIPProperties().GetIPv4Properties(); return p == null ? -1 : p.Index; } catch { return -1; } }

        /// <summary>
        /// La vraie carte qui sort vers Internet : celle que Windows choisit pour joindre 1.1.1.1, sans les cartes virtuelles
        /// (Radmin VPN, Hamachi, ZeroTier, Hyper-V…) qui ont aussi une « passerelle » mais ne mènent pas à la box.
        /// Si Windows passe par un VPN, on prend la vraie carte (câble d'abord, puis Wi-Fi).
        /// </summary>
        public static NetworkInterface Outgoing()
        {
            try
            {
                var up = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && GatewayOf(n) != null).ToList();
                var real = up.Where(n => !IsVirtual(n)).ToList();
                try
                {
                    uint idx;
                    if (GetBestInterface(BitConverter.ToUInt32(new byte[] { 1, 1, 1, 1 }, 0), out idx) == 0)
                    {
                        var best = real.FirstOrDefault(n => IfIndex(n) == (int)idx);
                        if (best != null) return best;
                    }
                }
                catch { }
                var pool = real.Count > 0 ? real : up;
                return pool.OrderBy(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? 1 : 0).FirstOrDefault();
            }
            catch { return null; }
        }

        public static NetLink Current()
        {
            var up = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback).ToList();
            var real = up.Where(n => !IsVirtual(n)).ToList();
            var withGw = real.Where(n => GatewayOf(n) != null).ToList();
            if (withGw.Count == 0) withGw = up.Where(n => GatewayOf(n) != null).ToList();
            if (withGw.Count == 0) return null;
            var ni = Outgoing() ?? withGw.OrderBy(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? 1 : 0).First();
            var l = new NetLink
            {
                Name = ni.Name, Description = ni.Description,
                Wifi = ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211,
                Speed = ni.Speed,
                Gateway = GatewayOf(ni).ToString(),
                OtherUp = real.Count(n => n.Id != ni.Id && GatewayOf(n) != null),   // Outgoing() relit la liste : comparer par Id, pas par objet
            };
            try
            {
                var p = ni.GetIPProperties();
                var a = p.UnicastAddresses.FirstOrDefault(x => x.Address.AddressFamily == AddressFamily.InterNetwork);
                if (a != null) l.Ip = a.Address.ToString();
                l.Dns = p.DnsAddresses.Where(x => x.AddressFamily == AddressFamily.InterNetwork).Select(x => x.ToString()).Distinct().ToList();
                try { l.Dhcp = p.GetIPv4Properties().IsDhcpEnabled; } catch { }
            }
            catch { }
            try
            {
                var s = ni.GetIPStatistics();
                l.RxErrors = s.IncomingPacketsWithErrors; l.TxErrors = s.OutgoingPacketsWithErrors;
                l.RxPackets = s.UnicastPacketsReceived + s.NonUnicastPacketsReceived;
            }
            catch { }
            try { var m = ni.GetPhysicalAddress().ToString(); if (m.Length == 12) l.Mac = string.Join(":", Enumerable.Range(0, 6).Select(i => m.Substring(i * 2, 2))); } catch { }
            if (l.Wifi) ReadWifi(l);
            return l;
        }

        /// <summary>netsh wlan show interfaces : nom du réseau, signal, bande (textes en français ou en anglais).</summary>
        internal static void ReadWifi(NetLink l)
        {
            string o;
            try { o = Oem("netsh.exe", "wlan show interfaces", 8000); } catch { return; }
            foreach (var raw in o.Split('\n'))
            {
                int c = raw.IndexOf(':');
                if (c < 0) continue;
                var k = raw.Substring(0, c).Trim().ToLowerInvariant();
                var v = raw.Substring(c + 1).Trim();
                if (k == "ssid") l.Ssid = v;
                else if (k == "signal") { var n = Util.Numbers(v); if (n.Length > 0) l.Signal = (int)n[0]; }
                else if (k == "band" || k == "bande") l.Band = v;
                else if (k == "radio type" || k == "type de radio") l.Radio = v;
            }
        }

        static string Oem(string file, string args, int timeoutMs)
        {
            var psi = new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage) };
            using (var p = Process.Start(psi))
            {
                var read = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } throw new TimeoutException(file); }
                return read.Result;
            }
        }

        // =============================================================== ping, DNS

        public static PingStats PingMany(string host, int count, int intervalMs, Func<bool> cancelled, Action<int> progress)
        {
            var st = new PingStats { Host = host };
            using (var ping = new Ping())
                for (int i = 0; i < count; i++)
                {
                    if (cancelled != null && cancelled()) break;
                    var start = DateTime.Now;
                    try
                    {
                        var r = ping.Send(host, 1000);
                        st.Times.Add(r.Status == IPStatus.Success ? r.RoundtripTime : -1);
                    }
                    catch { st.Times.Add(-1); }
                    if (progress != null) progress(i + 1);
                    int wait = intervalMs - (int)(DateTime.Now - start).TotalMilliseconds;
                    if (wait > 0 && i < count - 1) Thread.Sleep(wait);
                }
            return st;
        }

        /// <summary>Temps de réponse du DNS : un nom inventé (jamais en cache), « n'existe pas » compte comme une réponse.</summary>
        public static long DnsMs(out string error)
        {
            error = null;
            var best = long.MaxValue;
            for (int i = 0; i < 3; i++)
            {
                var name = "md" + Guid.NewGuid().ToString("N").Substring(0, 12) + (i % 2 == 0 ? ".google.com" : ".cloudflare.com");
                var sw = Stopwatch.StartNew();
                try { Dns.GetHostAddresses(name); }
                catch (SocketException ex)
                {
                    if (ex.SocketErrorCode != SocketError.HostNotFound && ex.SocketErrorCode != SocketError.NoData) { error = ex.Message; continue; }
                }
                catch (Exception ex) { error = ex.Message; continue; }
                best = Math.Min(best, sw.ElapsedMilliseconds);
            }
            if (best == long.MaxValue) return -1;
            error = null;
            return best;
        }

        /// <summary>ipconfig /flushdns (pas besoin des droits administrateur).</summary>
        public static bool FlushDns()
        {
            try
            {
                var p = Process.Start(new ProcessStartInfo("ipconfig.exe", "/flushdns") { UseShellExecute = false, CreateNoWindow = true });
                p.WaitForExit(10000);
                return p.HasExited && p.ExitCode == 0;
            }
            catch { return false; }
        }

        // =============================================================== débit

        /// <summary>Débit descendant puis montant avec le service de test de Cloudflare (données jetées, rien d'enregistré).</summary>
        public static void Speed(NetResult r, Func<bool> cancelled, Action<string, double> progress)
        {
            try
            {
                r.DownMbps = Download(25000000, 12, cancelled, m => progress("down", m));
                if (cancelled()) return;
                r.UpMbps = Upload(10000000, 12, cancelled, m => progress("up", m));
            }
            catch (Exception ex) { r.SpeedError = ex.GetBaseException().Message; }
        }

        static double Download(long bytes, int maxSeconds, Func<bool> cancelled, Action<double> live)
        {
            var req = (HttpWebRequest)WebRequest.Create(SpeedHost + "/__down?bytes=" + bytes);
            req.UserAgent = Util.UserAgent; req.Timeout = 15000; req.ReadWriteTimeout = 15000;
            using (var resp = req.GetResponse())
            using (var s = resp.GetResponseStream())
            {
                var buf = new byte[65536];
                long got = 0;
                var sw = Stopwatch.StartNew();
                long lastShown = 0;
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    got += n;
                    if (sw.ElapsedMilliseconds - lastShown > 250) { lastShown = sw.ElapsedMilliseconds; live(got * 8 / sw.Elapsed.TotalSeconds / 1e6); }
                    if (cancelled() || sw.Elapsed.TotalSeconds > maxSeconds) break;
                }
                return got * 8 / Math.Max(0.001, sw.Elapsed.TotalSeconds) / 1e6;
            }
        }

        static double Upload(long bytes, int maxSeconds, Func<bool> cancelled, Action<double> live)
        {
            var req = (HttpWebRequest)WebRequest.Create(SpeedHost + "/__up");
            req.Method = "POST"; req.UserAgent = Util.UserAgent; req.Timeout = 20000; req.ReadWriteTimeout = 20000;
            req.ContentType = "application/octet-stream";
            req.AllowWriteStreamBuffering = false;
            req.ContentLength = bytes;
            var buf = new byte[65536];
            new Random().NextBytes(buf);
            var sw = Stopwatch.StartNew();
            long sent = 0, lastShown = 0;
            using (var s = req.GetRequestStream())
            {
                while (sent < bytes)
                {
                    int n = (int)Math.Min(buf.Length, bytes - sent);
                    s.Write(buf, 0, n);
                    sent += n;
                    if (sw.ElapsedMilliseconds - lastShown > 250) { lastShown = sw.ElapsedMilliseconds; live(sent * 8 / sw.Elapsed.TotalSeconds / 1e6); }
                    if (cancelled() || sw.Elapsed.TotalSeconds > maxSeconds) { req.Abort(); return sent * 8 / Math.Max(0.001, sw.Elapsed.TotalSeconds) / 1e6; }
                }
            }
            double mbps = sent * 8 / Math.Max(0.001, sw.Elapsed.TotalSeconds) / 1e6;
            try { using (req.GetResponse()) { } } catch { }
            return mbps;
        }

        // =============================================================== test complet + conseils

        public static NetResult Test(Func<bool> cancelled, Action<string, double> progress)
        {
            var r = new NetResult { When = DateTime.Now };
            progress("Lecture de la carte réseau…", 0.02);
            r.Link = Current();
            const int n = 20;
            PingStats box = null, net = null;
            int doneBox = 0, doneNet = 0;
            var tb = new Thread(() => { if (r.Link != null) box = PingMany(r.Link.Gateway, n, 400, cancelled, i => { doneBox = i; }); }) { IsBackground = true };
            var tn = new Thread(() => { net = PingMany(Internet, n, 400, cancelled, i => { doneNet = i; }); }) { IsBackground = true };
            tb.Start(); tn.Start();
            while (tb.IsAlive || tn.IsAlive)
            {
                Thread.Sleep(150);
                progress("Ping de la box et d'Internet…", 0.05 + 0.8 * (doneBox + doneNet) / (r.Link != null ? 2.0 * n : n));
            }
            r.Box = box; r.Internet = net;
            progress("Réponse du DNS…", 0.9);
            string err;
            r.DnsMs = DnsMs(out err);
            r.DnsError = err;
            progress("", 1);
            return r;
        }

        static string Ms(double v) { return Math.Round(v).ToString("0", CultureInfo.InvariantCulture) + " ms"; }
        public static string SpeedText(long bps)
        {
            if (bps <= 0) return "?";
            return bps >= 1000000000 ? (bps / 1e9).ToString("0.#", new CultureInfo("fr-FR")) + " Gbit/s" : (bps / 1e6).ToString("0", CultureInfo.InvariantCulture) + " Mbit/s";
        }

        public static List<NetAdvice> Advise(NetResult r)
        {
            var a = new List<NetAdvice>();
            var l = r.Link;
            if (l == null)
            {
                a.Add(new NetAdvice(NetTone.Fix, "Pas de connexion", "Aucune carte réseau n'est reliée à une box. Vérifie le câble ou le Wi-Fi."));
                return a;
            }
            // ---------- liaison
            if (l.Wifi)
            {
                if (l.Signal >= 0 && l.Signal < 50) a.Add(new NetAdvice(NetTone.Fix, "Signal Wi-Fi faible (" + l.Signal + " %)", "Rapproche le PC de la box, ou passe en câble : c'est la première cause de lag et de pertes en Wi-Fi."));
                else if (l.Signal >= 0 && l.Signal < 70) a.Add(new NetAdvice(NetTone.Check, "Signal Wi-Fi moyen (" + l.Signal + " %)", "Ça marche, mais un mur ou un micro-ondes peut suffire à faire perdre des paquets. Pour jouer, un câble reste plus stable."));
                else a.Add(new NetAdvice(NetTone.Info, "En Wi-Fi" + (l.Signal >= 0 ? " (signal " + l.Signal + " %)" : ""), "Le signal est bon. Pour jouer en ligne, un câble évite quand même les petites coupures du Wi-Fi."));
                if (l.Band != null && l.Band.Contains("2,4") || l.Band != null && l.Band.Contains("2.4"))
                    a.Add(new NetAdvice(NetTone.Check, "Wi-Fi en 2,4 GHz", "Plus lent et plus encombré que le 5 GHz. Si ta box a un réseau 5 GHz (souvent le même nom avec « 5G »), connecte-toi plutôt à celui-là."));
            }
            else
            {
                if (l.Speed > 0 && l.Speed < 1000000000)
                    a.Add(new NetAdvice(NetTone.Fix, "Câble limité à " + SpeedText(l.Speed), "La carte et la box devraient se parler à 1 Gbit/s. Câble abîmé, trop vieux ou mal enfoncé : change-le ou essaie un autre port de la box."));
                else a.Add(new NetAdvice(NetTone.Good, "Câble branché à " + SpeedText(l.Speed), "La liaison entre le PC et la box est à pleine vitesse."));
            }
            if (l.OtherUp > 0 && !l.Wifi)
                a.Add(new NetAdvice(NetTone.Info, "Une autre connexion est active", "Le PC est aussi connecté autrement (souvent le Wi-Fi en plus du câble). Windows utilise le câble ; tu peux couper le Wi-Fi si tu n'en as pas besoin."));
            // quelques paquets abîmés sur des millions : normal, on ne dit rien
            if (l.RxErrors + l.TxErrors > 0 && (l.RxPackets <= 0 || (l.RxErrors + l.TxErrors) * 100000 > l.RxPackets))
            {
                bool many = l.RxPackets > 0 && (l.RxErrors + l.TxErrors) * 1000 > l.RxPackets;
                a.Add(new NetAdvice(many ? NetTone.Fix : NetTone.Check, "Erreurs sur la carte réseau : " + (l.RxErrors + l.TxErrors),
                    "Paquets abîmés depuis le démarrage du PC. " + (l.Wifi ? "En Wi-Fi, c'est souvent des interférences." : "En câble, c'est souvent le câble ou le pilote de la carte : change le câble, puis mets le pilote à jour (onglet Vérifier).")));
            }

            // ---------- box
            if (r.Box != null && r.Box.Sent > 0)
            {
                if (r.Box.Lost == r.Box.Sent) a.Add(new NetAdvice(NetTone.Info, "La box ne répond pas au ping", "Certaines box refusent les pings : ce n'est pas grave si Internet répond."));
                else if (r.Box.Lost > 0) a.Add(new NetAdvice(NetTone.Fix, "Pertes entre le PC et la box (" + r.Box.Lost + " sur " + r.Box.Sent + ")",
                    l.Wifi ? "Le Wi-Fi perd des paquets : rapproche-toi de la box ou passe en câble." : "Ça ne devrait jamais arriver en câble : change le câble, essaie un autre port de la box, et mets à jour le pilote de la carte réseau."));
                else if (r.Box.Max > (l.Wifi ? 60 : 10)) a.Add(new NetAdvice(NetTone.Check, "Réponses irrégulières de la box (jusqu'à " + r.Box.Max + " ms)",
                    l.Wifi ? "Normal en Wi-Fi par moments, mais ça se sent en jeu." : "En câble, la box répond d'habitude en 1 ou 2 ms. Un téléchargement en cours sur le réseau peut l'expliquer."));
                else a.Add(new NetAdvice(NetTone.Good, "Liaison avec la box parfaite", "Aucune perte, réponse en " + Ms(r.Box.Avg) + " en moyenne."));
            }

            // ---------- Internet
            if (r.Internet != null && r.Internet.Sent > 0)
            {
                var i = r.Internet;
                bool boxOk = r.Box == null || r.Box.Lost == 0 || r.Box.Lost == r.Box.Sent;
                if (i.Lost == i.Sent) a.Add(new NetAdvice(NetTone.Fix, "Internet ne répond pas", boxOk ? "La box répond mais pas Internet : redémarre la box, ou regarde si ton fournisseur a une panne." : "Ni la box ni Internet ne répondent correctement."));
                else if (i.Lost > 0) a.Add(new NetAdvice(NetTone.Fix, "Pertes vers Internet (" + i.Lost + " sur " + i.Sent + ")",
                    boxOk ? "Aucune perte jusqu'à la box : le souci est après, sur la ligne ou chez le fournisseur. Redémarre la box ; si ça dure, appelle ton fournisseur." : "Les pertes commencent déjà entre le PC et la box : règle ça d'abord."));
                else if (i.Avg > 80) a.Add(new NetAdvice(NetTone.Check, "Ping élevé vers Internet (" + Ms(i.Avg) + ")", "Au-dessus de 80 ms, ça se sent en jeu. Un téléchargement ou une vidéo en cours sur le réseau peut l'expliquer."));
                else if (i.Jitter > 15) a.Add(new NetAdvice(NetTone.Check, "Ping irrégulier (écarts de " + Ms(i.Jitter) + ")", "Le ping change beaucoup d'une seconde à l'autre : c'est ce qui donne des à-coups en jeu. Souvent un téléchargement ou le Wi-Fi."));
                else a.Add(new NetAdvice(NetTone.Good, "Internet stable", "Aucune perte, " + Ms(i.Avg) + " en moyenne vers Cloudflare (1.1.1.1)."));
            }

            // ---------- DNS
            if (r.DnsMs < 0) a.Add(new NetAdvice(NetTone.Fix, "Le DNS ne répond pas", "Les sites ne s'ouvriront pas par leur nom. Essaie « Vider le cache DNS », sinon redémarre la box." + (r.DnsError != null ? " (" + r.DnsError + ")" : "")));
            else if (r.DnsMs > 200) a.Add(new NetAdvice(NetTone.Check, "DNS lent (" + r.DnsMs + " ms)", "Chaque nouveau site met un peu à s'ouvrir. Le DNS de Cloudflare (1.1.1.1) ou de Google (8.8.8.8) répond souvent plus vite que celui de la box : ça se change dans Paramètres > Réseau > ta connexion > Attribution du serveur DNS."));
            else a.Add(new NetAdvice(NetTone.Good, "DNS rapide (" + r.DnsMs + " ms)", "Les noms des sites sont trouvés vite."));

            // ---------- débit
            if (r.SpeedError != null) a.Add(new NetAdvice(NetTone.Info, "Débit pas mesuré", r.SpeedError));
            else if (r.DownMbps >= 0)
            {
                var fr = new CultureInfo("fr-FR");
                var txt = r.DownMbps.ToString("0", fr) + " Mbit/s en réception, " + (r.UpMbps >= 0 ? r.UpMbps.ToString("0", fr) + " en envoi" : "envoi pas mesuré");
                if (r.DownMbps < 10) a.Add(new NetAdvice(NetTone.Check, "Débit faible", txt + ". Assez pour jouer, juste pour une vidéo en HD, lent pour télécharger un jeu."));
                else a.Add(new NetAdvice(NetTone.Good, "Débit mesuré", txt + "."));
            }
            return a;
        }

        public static NetTone Worst(List<NetAdvice> a)
        {
            if (a.Any(x => x.Tone == NetTone.Fix)) return NetTone.Fix;
            if (a.Any(x => x.Tone == NetTone.Check)) return NetTone.Check;
            return NetTone.Good;
        }

        // =============================================================== test sans fenêtre

        /// <summary>--reseau-test rapport.txt [--debit] : lit la carte, pingue box et Internet, mesure le DNS (le débit seulement avec --debit).</summary>
        public static void SelfTest(string report, bool speed)
        {
            var sb = new StringBuilder();
            bool ok = true;
            Action<bool, string> check = (c, what) => { sb.AppendLine((c ? "OK    " : "ÉCHEC ") + what); if (!c) ok = false; };
            try
            {
                var sw = Stopwatch.StartNew();
                var r = Test(() => false, (s, p) => { });
                sb.AppendLine("Test en " + sw.ElapsedMilliseconds + " ms");
                var l = r.Link;
                check(l != null, "une carte reliée à une box est trouvée");
                if (l != null)
                {
                    sb.AppendLine("  " + l.Kind + " · " + l.Description + " · " + SpeedText(l.Speed) + " · IP " + l.Ip + " · box " + l.Gateway + " · DNS " + string.Join(", ", l.Dns) + (l.Wifi ? " · " + l.Ssid + " " + l.Signal + " % " + l.Band : "") + " · erreurs " + (l.RxErrors + l.TxErrors) + " sur " + l.RxPackets + " paquets reçus · autres " + l.OtherUp);
                    check(!string.IsNullOrEmpty(l.Gateway), "adresse de la box lue");
                }
                Action<PingStats> show = p => { if (p != null) sb.AppendLine("  " + p.Host + " : " + p.Sent + " pings, " + p.Lost + " perdus, moy " + Math.Round(p.Avg, 1) + " ms, max " + p.Max + " ms, gigue " + Math.Round(p.Jitter, 1) + " ms"); };
                show(r.Box); show(r.Internet);
                check(r.Internet != null && r.Internet.Sent == 20, "20 pings vers Internet");
                sb.AppendLine("  DNS : " + r.DnsMs + " ms" + (r.DnsError != null ? " (" + r.DnsError + ")" : ""));
                check(r.DnsMs >= 0, "le DNS répond");
                if (speed)
                {
                    Speed(r, () => false, (k, m) => { });
                    sb.AppendLine("  Débit : " + Math.Round(r.DownMbps) + " / " + Math.Round(r.UpMbps) + " Mbit/s" + (r.SpeedError != null ? " (" + r.SpeedError + ")" : ""));
                    check(r.SpeedError == null && r.DownMbps > 0, "débit mesuré");
                }
                sb.AppendLine("Conseils :");
                foreach (var x in Advise(r)) sb.AppendLine("  [" + x.Tone + "] " + x.Title + " — " + x.Detail);

                // conseils sur des cas inventés
                var fake = new NetResult { Link = new NetLink { Gateway = "192.168.1.254", Speed = 100000000 }, DnsMs = 20,
                    Box = new PingStats { Times = Enumerable.Repeat(1L, 18).Concat(new long[] { -1, -1 }).ToList() },
                    Internet = new PingStats { Times = Enumerable.Repeat(9L, 18).Concat(new long[] { -1, -1 }).ToList() } };
                var adv = Advise(fake);
                check(adv.Any(x => x.Tone == NetTone.Fix && x.Title.StartsWith("Câble limité")), "câble à 100 Mbit/s signalé");
                check(adv.Any(x => x.Tone == NetTone.Fix && x.Title.StartsWith("Pertes entre le PC et la box")), "pertes vers la box signalées");
                check(adv.Any(x => x.Title.StartsWith("Pertes vers Internet") && x.Detail.StartsWith("Les pertes commencent")), "pertes Internet rattachées à la box");
                fake.Box = new PingStats { Times = Enumerable.Repeat(1L, 20).ToList() };
                adv = Advise(fake);
                check(adv.Any(x => x.Title.StartsWith("Pertes vers Internet") && x.Detail.StartsWith("Aucune perte jusqu'à la box")), "pertes après la box : côté fournisseur");
                fake.Link = new NetLink { Gateway = "192.168.1.254", Wifi = true, Signal = 35, Band = "2,4 GHz" };
                adv = Advise(fake);
                check(adv.Any(x => x.Title.StartsWith("Signal Wi-Fi faible")) && adv.Any(x => x.Title.StartsWith("Wi-Fi en 2,4")), "Wi-Fi faible et 2,4 GHz signalés");
                check(Worst(adv) == NetTone.Fix, "verdict global « problème »");
            }
            catch (Exception ex) { ok = false; sb.AppendLine("ERREUR " + ex); }
            File.WriteAllText(report, (ok ? "TOUT BON" : "ÉCHEC") + Environment.NewLine + sb, new UTF8Encoding(true));
        }
    }
}
