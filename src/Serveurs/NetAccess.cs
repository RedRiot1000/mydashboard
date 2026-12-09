using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml.Linq;

namespace MyDashboard.ServeursApp
{
    /// <summary>La box trouvée en UPnP (Internet Gateway Device).</summary>
    public class Igd
    {
        public string ControlUrl, ServiceType, Name, Location;
    }

    public class UpnpException : Exception
    {
        public int Code;
        public UpnpException(int code, string msg) : base(msg) { Code = code; }
    }

    /// <summary>Ce qu'on sait de la connexion : IP publique, box, CGNAT.</summary>
    public class NetInfo
    {
        public string PublicIp, LocalIp, Gateway, WanIp;
        public Igd Box;
        public bool Cgnat;
        public DateTime CheckedAt;
        public string BoxError;
        public List<string[]> Mappings = new List<string[]>();   // redirections UPnP de la box : port, protocole, machine, description
    }

    /// <summary>Accès depuis Internet : UPnP (fait maison : SSDP + SOAP), IP publique, CGNAT.</summary>
    public static class NetAccess
    {
        static NetInfo info;
        static readonly object gate = new object();
        static int refreshing;
        public static NetInfo Info { get { lock (gate) return info; } }
        public static bool Refreshing { get { return refreshing == 1; } }

        /// <summary>Vérifie la connexion (3 à 6 secondes). Bloquant.</summary>
        public static NetInfo Refresh()
        {
            if (Interlocked.Exchange(ref refreshing, 1) == 1)
            {
                while (refreshing == 1) Thread.Sleep(100);
                return Info;
            }
            try
            {
                var n = new NetInfo { LocalIp = Servers.LocalIp(), CheckedAt = DateTime.Now };
                n.Gateway = Gateway(n.LocalIp);
                var pub = new Thread(() => n.PublicIp = PublicIp()) { IsBackground = true };
                pub.Start();
                try
                {
                    n.Box = Discover(n.LocalIp, 2500);
                    if (n.Box != null) { n.WanIp = ExternalIp(n.Box); try { n.Mappings = AllMappings(n.Box); } catch { } }
                }
                catch (Exception ex) { n.BoxError = ex.Message; }
                pub.Join(8000);
                // CGNAT ou double box : l'adresse de la box côté Internet n'est pas une vraie adresse publique
                if (n.WanIp != null && (IsPrivate(n.WanIp) || (n.PublicIp != null && n.WanIp != n.PublicIp))) n.Cgnat = true;
                lock (gate) info = n;
                return n;
            }
            finally { Interlocked.Exchange(ref refreshing, 0); }
        }

        public static bool IsPrivate(string ip)
        {
            IPAddress a;
            if (!IPAddress.TryParse(ip ?? "", out a) || a.AddressFamily != AddressFamily.InterNetwork) return false;
            var b = a.GetAddressBytes();
            return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168)
                || (b[0] == 100 && b[1] >= 64 && b[1] <= 127) || (b[0] == 169 && b[1] == 254) || b[0] == 0;
        }

        static string PublicIp()
        {
            foreach (var url in new[] { "https://api.ipify.org", "https://icanhazip.com" })
            {
                try
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    var rq = (HttpWebRequest)WebRequest.Create(url);
                    rq.Timeout = 5000; rq.UserAgent = "MyDashboard";
                    using (var rs = rq.GetResponse())
                    using (var sr = new StreamReader(rs.GetResponseStream()))
                    {
                        var s = sr.ReadToEnd().Trim();
                        IPAddress a;
                        if (IPAddress.TryParse(s, out a)) return s;
                    }
                }
                catch { }
            }
            return null;
        }

        static string Gateway(string localIp)
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    var p = ni.GetIPProperties();
                    if (!p.UnicastAddresses.Any(u => u.Address.ToString() == localIp)) continue;
                    var g = p.GatewayAddresses.FirstOrDefault(x => x.Address.AddressFamily == AddressFamily.InterNetwork && !x.Address.Equals(IPAddress.Any));
                    if (g != null) return g.Address.ToString();
                }
            }
            catch { }
            return null;
        }

        // ================================================================== SSDP

        static readonly string[] Targets = {
            "urn:schemas-upnp-org:device:InternetGatewayDevice:1", "urn:schemas-upnp-org:device:InternetGatewayDevice:2",
            "urn:schemas-upnp-org:service:WANIPConnection:1", "urn:schemas-upnp-org:service:WANIPConnection:2", "urn:schemas-upnp-org:service:WANPPPConnection:1" };

        /// <summary>Cherche la box sur le réseau local. null si rien ne répond (UPnP éteint ou absent).</summary>
        public static Igd Discover(string localIp, int timeoutMs)
        {
            var locations = new List<string>();
            using (var udp = new UdpClient(new IPEndPoint(IPAddress.Parse(localIp), 0)))
            {
                var dest = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900);
                foreach (var st in Targets)
                {
                    var msg = Encoding.ASCII.GetBytes("M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: " + st + "\r\n\r\n");
                    udp.Send(msg, msg.Length, dest);
                }
                var until = DateTime.UtcNow.AddMilliseconds(timeoutMs);
                udp.Client.ReceiveTimeout = 300;
                while (DateTime.UtcNow < until)
                {
                    try
                    {
                        var from = new IPEndPoint(IPAddress.Any, 0);
                        var data = udp.Receive(ref from);
                        var loc = SsdpLocation(Encoding.ASCII.GetString(data));
                        if (loc != null && !locations.Contains(loc)) locations.Add(loc);
                    }
                    catch (SocketException) { }
                }
            }
            foreach (var loc in locations)
            {
                try
                {
                    var g = ParseDescription(Get(loc), loc);
                    if (g != null) return g;
                }
                catch { }
            }
            return null;
        }

        public static string SsdpLocation(string response)
        {
            var m = Regex.Match(response ?? "", @"^LOCATION:\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        static string Get(string url)
        {
            var rq = (HttpWebRequest)WebRequest.Create(url);
            rq.Timeout = 3000; rq.ReadWriteTimeout = 3000;
            using (var rs = rq.GetResponse())
            using (var sr = new StreamReader(rs.GetResponseStream())) return sr.ReadToEnd();
        }

        /// <summary>Lit la description XML de la box : service de connexion WAN et son adresse de contrôle.</summary>
        public static Igd ParseDescription(string xml, string location)
        {
            var doc = XDocument.Parse(xml);
            Func<XElement, string, string> child = (el, name) => { var c = el.Elements().FirstOrDefault(x => x.Name.LocalName == name); return c == null ? null : c.Value.Trim(); };
            var services = doc.Descendants().Where(x => x.Name.LocalName == "service").ToList();
            string[] prefer = { "urn:schemas-upnp-org:service:WANIPConnection:2", "urn:schemas-upnp-org:service:WANIPConnection:1", "urn:schemas-upnp-org:service:WANPPPConnection:1" };
            foreach (var want in prefer)
            {
                var s = services.FirstOrDefault(x => child(x, "serviceType") == want);
                if (s == null) continue;
                var ctl = child(s, "controlURL");
                if (string.IsNullOrEmpty(ctl)) continue;
                var baseEl = doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "URLBase");
                var baseUri = new Uri(baseEl != null && baseEl.Value.Trim().Length > 0 ? baseEl.Value.Trim() : location);
                var root = doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "device");
                string name = root == null ? null : child(root, "friendlyName");
                if (root != null)
                {
                    var model = ((child(root, "manufacturer") ?? "") + " " + (child(root, "modelName") ?? "")).Trim();
                    if (string.IsNullOrEmpty(name) || name.Length > 40) name = model.Length > 0 ? model : name;
                }
                return new Igd { ServiceType = want, ControlUrl = new Uri(baseUri, ctl).ToString(), Name = string.IsNullOrEmpty(name) ? "ta box" : name, Location = location };
            }
            return null;
        }

        // ================================================================== SOAP

        static Dictionary<string, string> Soap(Igd g, string action, params string[] kv)
        {
            var args = new StringBuilder();
            for (int i = 0; i + 1 < kv.Length; i += 2) args.Append("<" + kv[i] + ">" + SecurityElement.Escape(kv[i + 1]) + "</" + kv[i] + ">");
            string body = "<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\">"
                + "<s:Body><u:" + action + " xmlns:u=\"" + g.ServiceType + "\">" + args + "</u:" + action + "></s:Body></s:Envelope>";
            var rq = (HttpWebRequest)WebRequest.Create(g.ControlUrl);
            rq.Method = "POST"; rq.Timeout = 5000; rq.ReadWriteTimeout = 5000;
            rq.ContentType = "text/xml; charset=\"utf-8\"";
            rq.Headers.Add("SOAPAction", "\"" + g.ServiceType + "#" + action + "\"");
            var b = Encoding.UTF8.GetBytes(body);
            rq.ContentLength = b.Length;
            using (var s = rq.GetRequestStream()) s.Write(b, 0, b.Length);
            string resp;
            try
            {
                using (var rs = rq.GetResponse())
                using (var sr = new StreamReader(rs.GetResponseStream())) resp = sr.ReadToEnd();
            }
            catch (WebException ex)
            {
                if (ex.Response == null) throw;
                using (var sr = new StreamReader(ex.Response.GetResponseStream())) resp = sr.ReadToEnd();
                int code; string desc;
                if (ParseFault(resp, out code, out desc)) throw new UpnpException(code, desc);
                throw;
            }
            return ParseValues(resp);
        }

        public static bool ParseFault(string xml, out int code, out string desc)
        {
            code = 0; desc = null;
            try
            {
                var doc = XDocument.Parse(xml);
                var c = doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "errorCode");
                var d = doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "errorDescription");
                if (c == null) return false;
                int.TryParse(c.Value.Trim(), out code);
                desc = d == null ? "erreur " + code : d.Value.Trim();
                return true;
            }
            catch { return false; }
        }

        public static Dictionary<string, string> ParseValues(string xml)
        {
            var d = new Dictionary<string, string>();
            var doc = XDocument.Parse(xml);
            var body = doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "Body");
            var resp = body == null ? null : body.Elements().FirstOrDefault();
            if (resp != null) foreach (var e in resp.Elements()) d[e.Name.LocalName] = e.Value.Trim();
            return d;
        }

        public static string ExternalIp(Igd g)
        {
            string v;
            return Soap(g, "GetExternalIPAddress").TryGetValue("NewExternalIPAddress", out v) && v.Length > 0 ? v : null;
        }

        /// <summary>À qui la box envoie ce port ; null si aucune redirection.</summary>
        /// <summary>Toutes les redirections ouvertes par UPnP sur la box (celles faites à la main dans la box n'y sont souvent pas).</summary>
        public static List<string[]> AllMappings(Igd g)
        {
            var l = new List<string[]>();
            for (int i = 0; i < 256; i++)
            {
                Dictionary<string, string> d;
                try { d = Soap(g, "GetGenericPortMappingEntry", "NewPortMappingIndex", i.ToString()); }
                catch (UpnpException) { break; }       // 713 : plus rien
                string port, proto, to, desc;
                d.TryGetValue("NewExternalPort", out port); d.TryGetValue("NewProtocol", out proto);
                d.TryGetValue("NewInternalClient", out to); d.TryGetValue("NewPortMappingDescription", out desc);
                if (port == null) break;
                l.Add(new[] { port, proto ?? "", to ?? "", desc ?? "" });
            }
            return l;
        }

        /// <summary>Ports à ne pas prendre : redirigés vers une autre machine (UPnP, Freebox), vus en service ailleurs, ou notés « pris » par Scotty.</summary>
        public static HashSet<int> ForeignPorts()
        {
            var h = new HashSet<int>(Servers.ReservedPorts());
            var n = Info;
            string local = n != null ? n.LocalIp : Servers.LocalIp();
            var fb = FreeboxApi.Redirects;
            if (fb != null) foreach (var r in fb) if (r.Enabled && r.LanIp != local && r.WanEnd - r.WanStart < 2000) for (int p = r.WanStart; p <= r.WanEnd; p++) h.Add(p);
            lock (seen) foreach (var s in seen) if ((DateTime.Now - s.Value.Value).TotalMinutes < 15) h.Add(s.Key);
            if (n != null && n.Mappings != null)
                foreach (var m in n.Mappings) { int p; if (m[2] != n.LocalIp && int.TryParse(m[0], out p)) h.Add(p); }
            return h;
        }

        /// <summary>Les ports de ce serveur qui sont déjà pris par un autre appareil de la maison (null si aucun).</summary>
        public static string Conflict(ServerEntry e)
        {
            var reserved = Servers.ReservedPorts();
            var n = Info;
            var l = new List<string>();
            foreach (var p in PortList(e))
            {
                if (reserved.Contains(p.Key)) { l.Add(p.Key + " " + p.Value + " (noté comme pris par un autre appareil)"); continue; }
                var fb = FreeboxApi.Redirects;
                string local = n != null ? n.LocalIp : Servers.LocalIp();
                var fr = fb == null ? null : fb.FirstOrDefault(r => r.Enabled && r.LanIp != local && p.Key >= r.WanStart && p.Key <= r.WanEnd && string.Equals(r.Proto, p.Value, StringComparison.OrdinalIgnoreCase));
                if (fr != null) { l.Add(p.Key + " " + p.Value + " (la Freebox l'envoie déjà vers " + fr.LanIp + (fr.Host.Length > 0 ? " — " + fr.Host : "") + (fr.Comment.Length > 0 ? ", « " + fr.Comment + " »" : "") + ")"); continue; }
                if (p.Value == "UDP")
                {
                    var sn = SeenOn(p.Key);
                    if (sn != null && !(Servers.Alive(e).Count > 0 && sn.Contains("depuis Internet"))) { l.Add(p.Key + " UDP (un serveur " + sn + ")"); continue; }
                }
                if (n != null && n.Mappings != null)
                {
                    var m = n.Mappings.FirstOrDefault(x => x[0] == p.Key.ToString() && string.Equals(x[1], p.Value, StringComparison.OrdinalIgnoreCase) && x[2] != n.LocalIp);
                    if (m != null) l.Add(p.Key + " " + p.Value + " (la box l'envoie déjà vers " + m[2] + (m[3].Length > 0 ? ", « " + m[3] + " »" : "") + ")");
                }
            }
            return l.Count == 0 ? null : string.Join(", ", l.Distinct());
        }


        // ================================================================== serveurs qui répondent déjà (toutes les box)

        static readonly Dictionary<int, KeyValuePair<string, DateTime>> seen = new Dictionary<int, KeyValuePair<string, DateTime>>();

        /// <summary>Ce qu'on a vu répondre sur ce port lors des 15 dernières minutes (null si rien).</summary>
        public static string SeenOn(int port)
        {
            lock (seen)
            {
                KeyValuePair<string, DateTime> v;
                return seen.TryGetValue(port, out v) && (DateTime.Now - v.Value).TotalMinutes < 15 ? v.Key : null;
            }
        }

        static byte[] A2S(byte[] challenge)
        {
            var b = new List<byte> { 0xFF, 0xFF, 0xFF, 0xFF, 0x54 };
            b.AddRange(Encoding.ASCII.GetBytes("Source Engine Query")); b.Add(0);
            if (challenge != null) b.AddRange(challenge);
            return b.ToArray();
        }

        /// <summary>Nom du serveur dans une réponse A2S_INFO (null si ce n'en est pas une).</summary>
        public static string ParseA2S(byte[] r)
        {
            if (r == null || r.Length < 7 || r[0] != 0xFF || r[1] != 0xFF || r[2] != 0xFF || r[3] != 0xFF || r[4] != 0x49) return null;
            int i = 6, j = i; while (j < r.Length && r[j] != 0) j++;
            var name = Encoding.UTF8.GetString(r, i, j - i).Trim();
            return name.Length == 0 ? "sans nom" : name;
        }

        /// <summary>
        /// Envoie la question standard des serveurs Steam (A2S_INFO, celle des listes de serveurs) à chaque appareil du réseau local
        /// et à l'IP publique, sur ces ports UDP. Repère un autre serveur de jeu déjà là (celui d'un autre PC de la maison, par exemple).
        /// Ne marche que si ce serveur est allumé. Bloquant ~2 s. Les réponses venant de ce PC sont ignorées.
        /// </summary>
        public static Dictionary<int, string> ProbeSteam(IEnumerable<int> ports, bool includePublic)
        {
            var found = new Dictionary<int, string>();
            var n = Info;
            string local = n != null ? n.LocalIp : Servers.LocalIp();
            var parts = local.Split('.');
            if (parts.Length != 4) return found;
            var targets = new List<IPAddress>();
            for (int h = 1; h < 255; h++) { var ip = parts[0] + "." + parts[1] + "." + parts[2] + "." + h; if (ip != local) targets.Add(IPAddress.Parse(ip)); }
            IPAddress pub;
            if (includePublic && n != null && n.PublicIp != null && IPAddress.TryParse(n.PublicIp, out pub)) targets.Add(pub);
            var portList = ports.Distinct().Where(p => p > 0 && p < 65536).ToList();
            using (var u = new UdpClient(0))
            {
                u.Client.ReceiveTimeout = 300;
                foreach (var p in portList)
                    foreach (var t in targets)
                        try { u.Send(A2S(null), 25, new IPEndPoint(t, p)); } catch { }
                var until = DateTime.Now.AddMilliseconds(1800);
                while (DateTime.Now < until)
                {
                    try
                    {
                        var from = new IPEndPoint(IPAddress.Any, 0);
                        var r = u.Receive(ref from);
                        if (from.Address.ToString() == local) continue;
                        if (r.Length >= 9 && r[4] == 0x41)   // le serveur demande de répéter avec son code
                        {
                            try { var q = A2S(r.Skip(5).Take(4).ToArray()); u.Send(q, q.Length, from); } catch { }
                            continue;
                        }
                        var name = ParseA2S(r);
                        if (name == null) continue;
                        bool isPublic = n != null && from.Address.ToString() == n.PublicIp;
                        found[from.Port] = "« " + name + " » " + (isPublic ? "répond depuis Internet sur ton adresse" : "tourne sur " + from.Address);
                    }
                    catch (SocketException) { }
                }
            }
            lock (seen) foreach (var f in found) seen[f.Key] = new KeyValuePair<string, DateTime>(f.Value, DateTime.Now);
            return found;
        }

        /// <summary>Vérifie les ports d'un serveur : Freebox (si autorisée) + appareils qui répondent déjà. Bloquant ~2 s.</summary>
        public static void CheckAround(ServerEntry e)
        {
            try { if (FreeboxApi.HasToken && (FreeboxApi.Redirects == null || (DateTime.Now - FreeboxApi.ReadAt).TotalMinutes > 2)) FreeboxApi.Refresh(); } catch { }
            try
            {
                var udp = PortList(e).Where(p => p.Value == "UDP").Select(p => p.Key).ToList();
                bool mineRunning = Servers.Alive(e).Count > 0;
                // notre propre serveur répondrait depuis Internet : on ne regarde l'IP publique que s'il est arrêté
                var got = ProbeSteam(udp, !mineRunning);
                lock (seen) foreach (var p in udp) if (!got.ContainsKey(p)) seen.Remove(p);
            }
            catch { }
        }

        /// <summary>Où trouver les redirections faites à la main, selon la box (pour Scotty et ses potes).</summary>
        public static string BoxHelp(NetInfo n)
        {
            string name = n != null && n.Box != null ? n.Box.Name ?? "" : "";
            string gw = n != null && n.Gateway != null ? "http://" + n.Gateway : "l'adresse de ta box";
            if (name.IndexOf("Freebox", StringComparison.OrdinalIgnoreCase) >= 0) return "Freebox : Freebox OS (http://mafreebox.freebox.fr) → Paramètres de la Freebox → Gestion des ports.";
            if (name.IndexOf("Livebox", StringComparison.OrdinalIgnoreCase) >= 0) return "Livebox (Orange) : " + gw + " → Paramètres avancés → Réseau → NAT/PAT.";
            if (name.IndexOf("Bbox", StringComparison.OrdinalIgnoreCase) >= 0) return "Bbox (Bouygues) : https://mabbox.bytel.fr → Services de la box → Redirection de ports.";
            if (name.IndexOf("SFR", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("NB6", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("NB7", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Box SFR / RED : " + gw + " → Réseau v4 → NAT.";
            return "Dans l'interface de ta box (" + gw + "), cherche « redirection de ports », « NAT » ou « PAT ».";
        }

        public static string MappedTo(Igd g, int port, string proto)
        {
            try
            {
                var d = Soap(g, "GetSpecificPortMappingEntry", "NewRemoteHost", "", "NewExternalPort", port.ToString(), "NewProtocol", proto);
                string v; return d.TryGetValue("NewInternalClient", out v) ? v : null;
            }
            catch (UpnpException ex) { if (ex.Code == 714 || ex.Code == 402 || ex.Code == 501) return null; throw; }
        }

        public static void Map(Igd g, int port, string proto, string localIp, string desc)
        {
            string[] args = { "NewRemoteHost", "", "NewExternalPort", port.ToString(), "NewProtocol", proto, "NewInternalPort", port.ToString(),
                "NewInternalClient", localIp, "NewEnabled", "1", "NewPortMappingDescription", desc, "NewLeaseDuration", "0" };
            try { Soap(g, "AddPortMapping", args); }
            catch (UpnpException ex)
            {
                if (ex.Code == 718)
                {
                    var to = MappedTo(g, port, proto);
                    if (to == localIp) return;
                    throw new UpnpException(718, "le port " + port + " " + proto + " est déjà redirigé vers une autre machine (" + to + ")");
                }
                // certaines box refusent une redirection sans durée : on en demande une d'une semaine
                args[args.Length - 1] = "604800";
                Soap(g, "AddPortMapping", args);
            }
        }

        public static void Unmap(Igd g, int port, string proto)
        {
            try { Soap(g, "DeletePortMapping", "NewRemoteHost", "", "NewExternalPort", port.ToString(), "NewProtocol", proto); }
            catch (UpnpException ex) { if (ex.Code != 714) throw; }
        }

        // ================================================================== ports d'un serveur

        public static List<KeyValuePair<int, string>> PortList(ServerEntry e)
        {
            var l = new List<KeyValuePair<int, string>>();
            var g = Catalog.Get(e.Game);
            foreach (var p in g.AllPorts(e))
            {
                if (p.Udp) l.Add(new KeyValuePair<int, string>(e.Port + p.Offset, "UDP"));
                if (p.Tcp) l.Add(new KeyValuePair<int, string>(e.Port + p.Offset, "TCP"));
            }
            return l;
        }

        /// <summary>État des redirections : "open" (toutes vers ce PC), "partial", "closed", "nobox", ou un message d'erreur.</summary>
        public static string PortState(ServerEntry e, out string detail)
        {
            detail = null;
            var n = Info ?? Refresh();
            if (Conflict(e) != null) { detail = Conflict(e); return "conflict"; }
            if (n.Box == null) return "nobox";
            int ok = 0, total = 0;
            try
            {
                foreach (var p in PortList(e))
                {
                    total++;
                    var to = MappedTo(n.Box, p.Key, p.Value);
                    if (to == n.LocalIp) ok++;
                    else if (to != null) detail = "le port " + p.Key + " " + p.Value + " va vers une autre machine (" + to + ")";
                }
            }
            catch (Exception ex) { detail = ex.Message; return "error"; }
            return ok == total ? "open" : ok > 0 || detail != null ? "partial" : "closed";
        }

        /// <summary>Ouvre les ports du serveur sur la box. Renvoie null si tout va bien, sinon le problème.</summary>
        public static string Open(ServerEntry e)
        {
            var c0 = Conflict(e);   // ports notés « pris » : on ne demande même rien à la box
            if (c0 != null) return "rien n'a été ouvert : port déjà pris par un autre appareil — " + c0 + ". Change le port de ce serveur dans ses Réglages";
            var n = Info ?? Refresh();
            if (n.Box == null) n = Refresh();
            if (n.Box == null) return "ta box ne répond pas à l'UPnP (désactivé ou pas pris en charge)";
            // jamais toucher à un port déjà utilisé par un autre appareil de la maison
            try { n.Mappings = AllMappings(n.Box); } catch { }
            var conflict = Conflict(e);
            if (conflict != null) return "rien n'a été ouvert : port déjà pris par un autre appareil — " + conflict + ". Change le port de ce serveur dans ses Réglages";
            foreach (var p in PortList(e))
            {
                var to = MappedTo(n.Box, p.Key, p.Value);
                if (to != null && to != n.LocalIp) return "rien n'a été ouvert : le port " + p.Key + " " + p.Value + " va déjà vers " + to + ". Change le port de ce serveur dans ses Réglages";
            }
            var errs = new List<string>();
            foreach (var p in PortList(e))
            {
                try { Map(n.Box, p.Key, p.Value, n.LocalIp, "MyDashboard " + Catalog.Clean(e.Name)); }
                catch (Exception ex) { errs.Add(p.Key + " " + p.Value + " : " + ex.Message); }
            }
            return errs.Count == 0 ? null : string.Join(" ; ", errs);
        }

        public static string Close(ServerEntry e)
        {
            var n = Info ?? Refresh();
            if (n.Box == null) return null;
            var errs = new List<string>();
            foreach (var p in PortList(e))
            {
                try
                {
                    // on ne retire que nos propres redirections
                    var to = MappedTo(n.Box, p.Key, p.Value);
                    if (to == n.LocalIp) Unmap(n.Box, p.Key, p.Value);
                }
                catch (Exception ex) { errs.Add(p.Key + " " + p.Value + " : " + ex.Message); }
            }
            return errs.Count == 0 ? null : string.Join(" ; ", errs);
        }
    }
}
