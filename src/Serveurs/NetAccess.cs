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
                    if (n.Box != null) n.WanIp = ExternalIp(n.Box);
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
            foreach (var p in g.Ports)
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
            var n = Info ?? Refresh();
            if (n.Box == null) n = Refresh();
            if (n.Box == null) return "ta box ne répond pas à l'UPnP (désactivé ou pas pris en charge)";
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
