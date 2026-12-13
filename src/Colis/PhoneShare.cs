using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace MyDashboard.ColisApp
{
    /// <summary>
    /// « Vers le téléphone » : petit serveur web sur le réseau local. Le téléphone ouvre l'adresse du QR code,
    /// télécharge les fichiers choisis et peut en envoyer vers le PC. Rien ne passe par Internet.
    /// Adresse avec un jeton au hasard, réponses seulement aux appareils du réseau local, arrêt tout seul après 30 min sans activité.
    /// </summary>
    public static class PhoneShare
    {
        public class Shared { public string Path = "", Name = ""; public long Size; public int Downloads; }
        public class Activity { public DateTime When; public string Text = ""; public bool Received; public string Path; }

        public const int FirstPort = 8765, LastPort = 8769;
        public const string FirewallFlag = "--telephone-parefeu";
        public const string RuleName = "MyDashboard - envoi vers le téléphone";
        public static readonly List<Shared> Files = new List<Shared>();
        public static readonly List<Activity> Log = new List<Activity>();
        public static string Url, Token, Ip;
        public static int Port;
        public static DateTime LastActivity;
        public static string Progress;   // transfert en cours (texte), ou null
        public static event Action Changed;
        public static string ReceiveDirOverride;
        static TcpListener listener;
        static int live;
        static Thread acceptor;
        static readonly object gate = new object();
        public static TimeSpan IdleStop = TimeSpan.FromMinutes(30);

        /// <summary>Pages en plus servies sous la même adresse (ex. Notes : « /notes »). Renvoie vrai si l'adresse est la sienne ; body null = introuvable.</summary>
        public delegate bool ExtraRoute(string sub, string query, out string type, out byte[] body);
        public static ExtraRoute Extra;

        public static bool Running { get { return listener != null; } }
        public static string ReceiveDir { get { return ReceiveDirOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "MyDashboard"); } }

        static void Fire() { var h = Changed; if (h != null) try { h(); } catch { } }

        static void Note(string text, bool received = false, string path = null)
        {
            lock (gate) { Log.Insert(0, new Activity { When = DateTime.Now, Text = text, Received = received, Path = path }); if (Log.Count > 50) Log.RemoveAt(50); }
            LastActivity = DateTime.Now;
            Fire();
        }

        public static void SetFiles(IEnumerable<string> paths)
        {
            lock (gate)
            {
                Files.Clear();
                foreach (var p in paths)
                    if (File.Exists(p)) Files.Add(new Shared { Path = p, Name = Path.GetFileName(p), Size = new FileInfo(p).Length });
            }
            Fire();
        }

        // ================================================================ démarrage

        public static void Start()
        {
            if (Running) return;
            Ip = ServeursApp.Servers.LocalIp();
            if (string.IsNullOrEmpty(Ip) || Ip.StartsWith("127.")) throw new Exception("pas de réseau local trouvé (le PC n'est relié à aucune box)");
            var rnd = new byte[9];
            using (var r = RandomNumberGenerator.Create()) r.GetBytes(rnd);
            Token = Convert.ToBase64String(rnd).Replace('+', 'k').Replace('/', 'm');
            Exception last = null;
            for (int p = FirstPort; p <= LastPort; p++)
            {
                try { var l = new TcpListener(IPAddress.Any, p); l.Start(); listener = l; Port = p; break; }
                catch (Exception ex) { last = ex; }
            }
            if (listener == null) throw new Exception("aucun port libre entre " + FirstPort + " et " + LastPort + (last != null ? " (" + last.Message + ")" : ""));
            Url = "http://" + Ip + ":" + Port + "/" + Token;
            LastActivity = DateTime.Now;
            lock (gate) Log.Clear();
            acceptor = new Thread(AcceptLoop) { IsBackground = true, Name = "Vers le téléphone" };
            acceptor.Start();
            Fire();
        }

        public static void Stop()
        {
            var l = listener; listener = null;
            if (l != null) try { l.Stop(); } catch { }
            Extra = null;   // les notes (ou autre page en plus) se réactivent à la main : pas de reste d'un partage d'avant
            Progress = null;
            Fire();
        }

        static void AcceptLoop()
        {
            var l = listener;
            while (l != null && listener == l)
            {
                try
                {
                    if (!l.Pending())
                    {
                        if (DateTime.Now - LastActivity > IdleStop) { Stop(); break; }
                        Thread.Sleep(100); continue;
                    }
                    var c = l.AcceptTcpClient();
                    if (Interlocked.Increment(ref live) > 32) { Interlocked.Decrement(ref live); try { c.Close(); } catch { } continue; }
                    new Thread(() => { try { Handle(c); } finally { Interlocked.Decrement(ref live); } }) { IsBackground = true }.Start();
                }
                catch { if (listener != l) break; Thread.Sleep(200); }
            }
        }

        public static bool LocalAddress(IPAddress a)
        {
            if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
            if (IPAddress.IsLoopback(a)) return true;
            if (a.AddressFamily != AddressFamily.InterNetwork) return a.IsIPv6LinkLocal || a.IsIPv6SiteLocal;
            var b = a.GetAddressBytes();
            return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
        }

        // ================================================================ requêtes

        static void Handle(TcpClient c)
        {
            using (c)
            {
                try
                {
                    c.ReceiveTimeout = 30000; c.SendTimeout = 60000;
                    if (!LocalAddress(((IPEndPoint)c.Client.RemoteEndPoint).Address)) return;
                    var s = c.GetStream();
                    var rd = new Reader(s);
                    var line = rd.Line(8192);
                    if (line == null) return;
                    var parts = line.Split(' ');
                    if (parts.Length < 2) return;
                    var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < 100; i++)
                    {
                        var h = rd.Line(8192);
                        if (h == null) return;
                        if (h.Length == 0) break;
                        int k = h.IndexOf(':');
                        if (k > 0) headers[h.Substring(0, k).Trim()] = h.Substring(k + 1).Trim();
                    }
                    string method = parts[0], path = parts[1];
                    int q = path.IndexOf('?'); string query = q >= 0 ? path.Substring(q + 1) : ""; if (q >= 0) path = path.Substring(0, q);
                    string root = "/" + Token;
                    if (Token == null || !(path == root || path.StartsWith(root + "/"))) { Send(s, 404, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Adresse inconnue : vise à nouveau le QR code affiché sur le PC.")); return; }
                    LastActivity = DateTime.Now;
                    string sub = path.Substring(root.Length);
                    if (method == "GET" && (sub == "" || sub == "/")) { Send(s, 200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(Page(query))); return; }
                    if (method == "GET" && sub.StartsWith("/f/")) { int idx; if (int.TryParse(sub.Substring(3), out idx)) { ServeFile(s, idx, headers); return; } }
                    if (method == "POST" && sub == "/up") { Upload(s, rd, headers); return; }
                    var extra = Extra;
                    if (method == "GET" && extra != null)
                    {
                        string type; byte[] body;
                        if (extra(sub, query, out type, out body)) { Send(s, body == null ? 404 : 200, body == null ? "text/plain; charset=utf-8" : type, body ?? Encoding.UTF8.GetBytes("Introuvable")); return; }
                    }
                    Send(s, 404, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Introuvable"));
                }
                catch (Exception ex) { Debug.WriteLine(ex); }
            }
        }

        static void Send(Stream s, int code, string type, byte[] body, string extra = "")
        {
            var head = "HTTP/1.1 " + code + " " + (code == 200 ? "OK" : code == 206 ? "Partial Content" : code == 303 ? "See Other" : code == 404 ? "Not Found" : "Error") + "\r\n"
                + "Content-Type: " + type + "\r\nContent-Length: " + body.Length + "\r\nCache-Control: no-store\r\nConnection: close\r\n" + extra + "\r\n";
            var hb = Encoding.UTF8.GetBytes(head);
            s.Write(hb, 0, hb.Length); s.Write(body, 0, body.Length); s.Flush();
        }

        static void ServeFile(Stream s, int idx, Dictionary<string, string> headers)
        {
            Shared f;
            lock (gate) f = idx >= 0 && idx < Files.Count ? Files[idx] : null;
            if (f == null || !File.Exists(f.Path)) { Send(s, 404, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Ce fichier n'est plus partagé.")); return; }
            using (var fs = new FileStream(f.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
            {
                long len = fs.Length, from = 0, to = len - 1;
                string range; bool partial = false;
                if (headers.TryGetValue("Range", out range) && range.StartsWith("bytes="))
                {
                    var r = range.Substring(6).Split(',')[0].Split('-');
                    long a, b;
                    if (long.TryParse(r[0], out a) && a < len) { from = a; partial = true; if (r.Length > 1 && long.TryParse(r[1], out b) && b >= a) to = Math.Min(b, len - 1); }
                }
                long count = to - from + 1;
                string enc = Uri.EscapeDataString(f.Name);
                string ascii = new string(f.Name.Select(ch => ch < 128 && ch != '"' && ch != '\\' ? ch : '_').ToArray());
                var head = "HTTP/1.1 " + (partial ? "206 Partial Content" : "200 OK") + "\r\nContent-Type: " + Mime(f.Name) + "\r\nContent-Length: " + count + "\r\nAccept-Ranges: bytes\r\n"
                    + (partial ? "Content-Range: bytes " + from + "-" + to + "/" + len + "\r\n" : "")
                    + "Content-Disposition: attachment; filename=\"" + ascii + "\"; filename*=UTF-8''" + enc + "\r\nConnection: close\r\n\r\n";
                var hb = Encoding.UTF8.GetBytes(head);
                s.Write(hb, 0, hb.Length);
                fs.Position = from;
                var buf = new byte[1 << 16];
                long left = count, sent = 0; var last = DateTime.MinValue;
                while (left > 0)
                {
                    int n = fs.Read(buf, 0, (int)Math.Min(buf.Length, left));
                    if (n <= 0) break;
                    s.Write(buf, 0, n); left -= n; sent += n;
                    LastActivity = DateTime.Now;
                    if ((DateTime.Now - last).TotalMilliseconds > 400) { last = DateTime.Now; Progress = "Envoi de « " + f.Name + " » : " + (int)(100.0 * (from + sent) / Math.Max(1, len)) + " %"; Fire(); }
                }
                s.Flush();
                Progress = null;
                if (left == 0 && to == len - 1) { lock (gate) f.Downloads++; Note("« " + f.Name + " » téléchargé par le téléphone"); }
                else Fire();
            }
        }

        static void Upload(Stream s, Reader rd, Dictionary<string, string> headers)
        {
            string ct, cl;
            headers.TryGetValue("Content-Type", out ct); headers.TryGetValue("Content-Length", out cl);
            long total;
            if (ct == null || !ct.StartsWith("multipart/form-data") || cl == null || !long.TryParse(cl, out total)) { Send(s, 400, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Envoi mal formé")); return; }
            int bi = ct.IndexOf("boundary=");
            if (bi < 0) { Send(s, 400, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Envoi mal formé")); return; }
            string boundary = ct.Substring(bi + 9).Trim().Trim('"');
            rd.Body(total);
            var delim = Encoding.ASCII.GetBytes("\r\n--" + boundary);
            string first = rd.Line(4096);
            if (first == null || first.Trim() != "--" + boundary) { Send(s, 400, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Envoi mal formé")); return; }
            Directory.CreateDirectory(ReceiveDir);
            int saved = 0;
            while (true)
            {
                string disp = null;
                for (int i = 0; i < 50; i++)
                {
                    var h = rd.Line(8192);
                    if (h == null) goto done;
                    if (h.Length == 0) break;
                    if (h.StartsWith("Content-Disposition", StringComparison.OrdinalIgnoreCase)) disp = h;
                }
                string name = FileNameOf(disp);
                if (name != null)
                {
                    string target = Unique(Path.Combine(ReceiveDir, name));
                    string tmp = target + ".partiel";
                    bool complete;
                    long got;
                    using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                        complete = rd.CopyUntil(delim, fs, total, n => { Progress = "Réception de « " + name + " » : " + (int)(100.0 * rd.Consumed / Math.Max(1, total)) + " %"; LastActivity = DateTime.Now; Fire(); }, out got);
                    if (!complete) { try { File.Delete(tmp); } catch { } Progress = null; Note("Réception de « " + name + " » interrompue"); return; }
                    if (got == 0 && name.Length == 0) { File.Delete(tmp); }
                    else { File.Move(tmp, target); saved++; Note("« " + Path.GetFileName(target) + " » reçu du téléphone", true, target); }
                }
                else
                {
                    long got;
                    if (!rd.CopyUntil(delim, Stream.Null, total, null, out got)) break;
                }
                // après le séparateur : "--" = fin, sinon "\r\n" puis la partie suivante
                var end = rd.Line(1024);
                if (end == null || end.StartsWith("--")) break;
            }
        done:
            Progress = null;
            Fire();
            Send(s, 303, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("OK"), "Location: /" + Token + "?recu=" + saved + "\r\n");
        }

        static string FileNameOf(string disp)
        {
            if (disp == null) return null;
            int i = disp.IndexOf("filename=\"");
            if (i < 0) return null;
            int j = disp.IndexOf('"', i + 10);
            if (j < 0) return null;
            var n = disp.Substring(i + 10, j - i - 10);
            n = Path.GetFileName(n.Replace('/', '\\'));
            foreach (var ch in Path.GetInvalidFileNameChars()) n = n.Replace(ch, '_');
            n = n.Trim().TrimEnd('.');
            if (n.Length == 0) return "";
            return n.Length > 150 ? n.Substring(n.Length - 150) : n;
        }

        static string Unique(string path)
        {
            if (Path.GetFileName(path).Length == 0) path = Path.Combine(Path.GetDirectoryName(path), "fichier du téléphone");
            if (!File.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path), stem = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
            for (int i = 2; ; i++) { var p = Path.Combine(dir, stem + " (" + i + ")" + ext); if (!File.Exists(p)) return p; }
        }

        static string Mime(string name)
        {
            switch (Path.GetExtension(name).ToLowerInvariant())
            {
                case ".jpg": case ".jpeg": return "image/jpeg";
                case ".png": return "image/png";
                case ".gif": return "image/gif";
                case ".mp4": return "video/mp4";
                case ".mp3": return "audio/mpeg";
                case ".pdf": return "application/pdf";
                case ".zip": return "application/zip";
                case ".apk": return "application/vnd.android.package-archive";
                default: return "application/octet-stream";
            }
        }

        public static string Size(long b)
        {
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            if (b >= 1L << 30) return (b / (double)(1L << 30)).ToString("0.0", fr) + " Go";
            if (b >= 1L << 20) return (b / (double)(1L << 20)).ToString("0.0", fr) + " Mo";
            return Math.Max(1, b / 1024) + " Ko";
        }

        static string Html(string s) { return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;"); }

        static string Page(string query)
        {
            List<Shared> files; lock (gate) files = Files.ToList();
            var sb = new StringBuilder();
            sb.Append("<!doctype html><html lang=fr><head><meta charset=utf-8><meta name=viewport content=\"width=device-width,initial-scale=1\"><title>MyDashboard</title><style>")
              .Append("body{margin:0;font-family:system-ui,-apple-system,Segoe UI,Roboto,sans-serif;background:#0f1320;color:#e8eaf2}main{max-width:560px;margin:0 auto;padding:22px 16px 40px}")
              .Append("h1{font-size:22px;margin:4px 0 2px}p.s{color:#9aa0b4;margin:0 0 18px;font-size:14px}h2{font-size:13px;letter-spacing:.06em;color:#9aa0b4;margin:26px 4px 10px;text-transform:uppercase}")
              .Append(".c{background:#181d2e;border:1px solid #262c42;border-radius:14px;padding:14px 16px;margin-bottom:10px;display:flex;align-items:center;gap:12px}.n{flex:1;min-width:0}.n b{display:block;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;font-weight:600}.n span{color:#9aa0b4;font-size:13px}")
              .Append("a.b,button{background:linear-gradient(135deg,#3b82f6,#6366f1);color:#fff;border:0;border-radius:10px;padding:11px 16px;font-size:15px;font-weight:600;text-decoration:none;white-space:nowrap}")
              .Append("label.f{display:block;border:1.5px dashed #3a4262;border-radius:14px;padding:22px;text-align:center;color:#c8cbe0;margin-bottom:12px}input[type=file]{display:none}#st{color:#34d399;margin-top:10px;font-size:14px}.ok{background:#11331f;border-color:#1f6b3f;color:#7ee2a8}</style></head><body><main>")
              .Append("<h1>MyDashboard</h1><p class=s>Fichiers partagés par le PC, par ton Wi-Fi.</p>");
            if (query.StartsWith("recu=")) { int n; int.TryParse(query.Substring(5), out n); sb.Append("<div class=\"c ok\">" + (n > 1 ? n + " fichiers bien reçus" : n == 1 ? "Fichier bien reçu" : "Rien de reçu") + " sur le PC.</div>"); }
            sb.Append("<h2>À télécharger</h2>");
            if (files.Count == 0) sb.Append("<div class=c><div class=n><span>Rien à télécharger pour l'instant.</span></div></div>");
            for (int i = 0; i < files.Count; i++)
                sb.Append("<div class=c><div class=n><b>" + Html(files[i].Name) + "</b><span>" + Size(files[i].Size) + "</span></div><a class=b href=\"/" + Token + "/f/" + i + "\">Télécharger</a></div>");
            sb.Append("<h2>Envoyer vers le PC</h2><form id=up method=post enctype=multipart/form-data action=\"/" + Token + "/up\"><label class=f>Touche ici pour choisir des photos ou des fichiers<input type=file name=f multiple onchange=\"go(this)\"></label></form><div id=st></div>")
              .Append("<script>function go(i){if(!i.files.length)return;var fd=new FormData();for(var k=0;k<i.files.length;k++)fd.append('f',i.files[k]);var x=new XMLHttpRequest();var st=document.getElementById('st');")
              .Append("x.upload.onprogress=function(e){if(e.lengthComputable)st.textContent='Envoi : '+Math.round(e.loaded*100/e.total)+' %'};x.onload=function(){location.href=x.responseURL||location.href};x.onerror=function(){st.style.color='#f87171';st.textContent='Envoi interrompu'};")
              .Append("x.open('POST','/" + Token + "/up');x.send(fd);st.textContent='Envoi : 0 %'}</script></main></body></html>");
            return sb.ToString();
        }

        // ================================================================ pare-feu

        /// <summary>La règle du pare-feu existe ? (lecture, sans droits administrateur)</summary>
        public static bool FirewallReady()
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo("netsh.exe", "advfirewall firewall show rule name=\"" + RuleName + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
                { p.StandardOutput.ReadToEnd(); p.WaitForExit(10000); return p.ExitCode == 0; }
            }
            catch { return false; }
        }

        /// <summary>En administrateur : autorise les ports du partage, seulement depuis le réseau local.</summary>
        public static int RunFirewall()
        {
            Netsh("advfirewall firewall delete rule name=\"" + RuleName + "\"");
            Netsh("advfirewall firewall add rule name=\"" + RuleName + "\" dir=in action=allow protocol=TCP localport=" + FirstPort + "-" + LastPort + " remoteip=localsubnet profile=any enable=yes");
            return FirewallReady() ? 0 : 1;
        }

        static void Netsh(string args)
        {
            try { using (var p = Process.Start(new ProcessStartInfo("netsh.exe", args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })) { p.StandardOutput.ReadToEnd(); p.WaitForExit(15000); } }
            catch { }
        }

        // ================================================================ lecture du flux

        /// <summary>Lecture tamponnée d'un flux réseau : lignes, puis copie jusqu'à un séparateur.</summary>
        class Reader
        {
            readonly Stream s;
            readonly byte[] buf = new byte[1 << 16];
            int pos, len;
            public long Limit = -1, Consumed;   // Limit : taille du corps (après les en-têtes) ; Consumed : octets du corps déjà lus
            bool limited;
            public Reader(Stream s) { this.s = s; }

            /// <summary>Le corps commence ici : ce qui est déjà dans le tampon en fait partie.</summary>
            public void Body(long total) { Limit = total; Consumed = len - pos; limited = true; }

            bool Fill()
            {
                if (pos < len) return true;
                pos = 0; len = 0;
                int want = buf.Length;
                if (limited) { long left = Limit - Consumed; if (left <= 0) return false; want = (int)Math.Min(want, left); }
                int n = s.Read(buf, 0, want);
                if (n <= 0) return false;
                len = n;
                if (limited) Consumed += n;
                return true;
            }

            public string Line(int max)
            {
                var b = new List<byte>();
                while (b.Count < max)
                {
                    if (!Fill()) return b.Count > 0 ? Encoding.UTF8.GetString(b.ToArray()) : null;
                    byte c = buf[pos++];
                    if (c == '\n') { if (b.Count > 0 && b[b.Count - 1] == '\r') b.RemoveAt(b.Count - 1); return Encoding.UTF8.GetString(b.ToArray()); }
                    b.Add(c);
                }
                return null;
            }

            /// <summary>Copie vers « sink » jusqu'au séparateur (exclu, consommé). false si le flux s'arrête avant.</summary>
            public bool CopyUntil(byte[] delim, Stream sink, long total, Action<long> progress, out long copied)
            {
                copied = 0;
                var hold = new byte[delim.Length];   // octets en attente qui pourraient être le début du séparateur
                int held = 0;
                var last = DateTime.MinValue;
                while (true)
                {
                    if (!Fill()) { return false; }
                    // parcourt le tampon disponible
                    int start = pos;
                    while (pos < len)
                    {
                        byte c = buf[pos++];
                        if (c == delim[held]) { hold[held++] = c; if (held == delim.Length) { return true; } continue; }
                        if (held > 0)
                        {
                            // échec de correspondance : réinjecte prudemment (le séparateur commence par \r, qui ne se répète pas à l'intérieur)
                            sink.Write(hold, 0, held); copied += held; held = 0;
                            if (c == delim[0]) { hold[held++] = c; continue; }
                        }
                        sink.WriteByte(c); copied++;
                    }
                    if (progress != null && (DateTime.Now - last).TotalMilliseconds > 400) { last = DateTime.Now; progress(copied); }
                }
            }
        }
    }
}
