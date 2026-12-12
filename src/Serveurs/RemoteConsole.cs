using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace MyDashboard.ServeursApp
{
    /// <summary>
    /// Console à distance des serveurs : RCON Source (Zomboid, Palworld, Ark, CS2, GMod, V Rising),
    /// WebRCON (Rust) et Telnet (7 Days to Die). Toujours vers 127.0.0.1.
    /// </summary>
    public static class RemoteConsole
    {
        /// <summary>Envoie les commandes une par une ; renvoie les réponses, ou lève une exception si la connexion échoue.</summary>
        public static string Send(RconKind kind, int port, string password, params string[] commands)
        {
            switch (kind)
            {
                case RconKind.Source: return Source(port, password, commands);
                case RconKind.Web: return Web(port, password, commands);
                case RconKind.Telnet: return Telnet(port, password, commands);
                case RconKind.Typed: return ConsoleTyper.SendToServer(port, commands);
                case RconKind.Plain: return Plain(port, password, commands);
            }
            throw new InvalidOperationException("Ce jeu n'a pas de console à distance.");
        }

        // ------------------------------------------------------------------ RCON Source
        // paquet : taille (int32), id (int32), type (int32), corps ASCII + \0, \0

        const int AuthType = 3, ExecType = 2, AuthReply = 2, ValueType = 0;

        static string Source(int port, string password, string[] commands)
        {
            using (var c = new TcpClient())
            {
                var ar = c.BeginConnect("127.0.0.1", port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(3000) || !c.Connected) throw new IOException("Le serveur ne répond pas sur le port " + port + ".");
                c.EndConnect(ar);
                var s = c.GetStream();
                s.ReadTimeout = 5000;
                Write(s, 1, AuthType, password);
                // la réponse d'authentification peut être précédée d'un paquet vide
                for (int i = 0; i < 3; i++)
                {
                    int id, type; string body;
                    Read(s, out id, out type, out body);
                    if (type == AuthReply)
                    {
                        if (id == -1) throw new UnauthorizedAccessException("Mot de passe de la console refusé.");
                        break;
                    }
                }
                var all = new StringBuilder();
                int next = 10;
                foreach (var cmd in commands)
                {
                    int myId = next++;
                    Write(s, myId, ExecType, cmd);
                    // une réponse peut venir en plusieurs paquets : on lit tant qu'il en arrive
                    s.ReadTimeout = 4000;
                    try
                    {
                        int id, type; string body;
                        Read(s, out id, out type, out body);
                        all.Append(body);
                        s.ReadTimeout = 300;
                        while (true) { Read(s, out id, out type, out body); all.Append(body); }
                    }
                    catch (IOException) { }
                    if (all.Length > 0 && all[all.Length - 1] != '\n') all.Append('\n');
                }
                return all.ToString().TrimEnd();
            }
        }

        static void Write(Stream s, int id, int type, string body)
        {
            var b = Encoding.UTF8.GetBytes(body ?? "");
            var p = new byte[14 + b.Length];
            BitConverter.GetBytes(10 + b.Length).CopyTo(p, 0);
            BitConverter.GetBytes(id).CopyTo(p, 4);
            BitConverter.GetBytes(type).CopyTo(p, 8);
            b.CopyTo(p, 12);
            s.Write(p, 0, p.Length);
            s.Flush();
        }

        static void Read(Stream s, out int id, out int type, out string body)
        {
            var head = ReadExact(s, 4);
            int size = BitConverter.ToInt32(head, 0);
            if (size < 10 || size > 1 << 20) throw new IOException("Réponse RCON illisible.");
            var rest = ReadExact(s, size);
            id = BitConverter.ToInt32(rest, 0);
            type = BitConverter.ToInt32(rest, 4);
            int n = size - 10;
            body = n > 0 ? Encoding.UTF8.GetString(rest, 8, n) : "";
        }

        static byte[] ReadExact(Stream s, int n)
        {
            var b = new byte[n]; int got = 0;
            while (got < n)
            {
                int r = s.Read(b, got, n - got);
                if (r <= 0) throw new IOException("Connexion fermée par le serveur.");
                got += r;
            }
            return b;
        }

        // ------------------------------------------------------------------ WebRCON (Rust)

        static string Web(int port, string password, string[] commands)
        {
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            using (var ws = new ClientWebSocket())
            {
                using (var cts = new CancellationTokenSource(4000))
                {
                    try { ws.ConnectAsync(new Uri("ws://127.0.0.1:" + port + "/" + Uri.EscapeDataString(password)), cts.Token).Wait(); }
                    catch { throw new IOException("Le serveur ne répond pas sur le port " + port + "."); }
                }
                var all = new StringBuilder();
                int id = 1000;
                foreach (var cmd in commands)
                {
                    int myId = ++id;
                    var msg = js.Serialize(new Dictionary<string, object> { { "Identifier", myId }, { "Message", cmd }, { "Name", "MyDashboard" } });
                    var b = Encoding.UTF8.GetBytes(msg);
                    ws.SendAsync(new ArraySegment<byte>(b), WebSocketMessageType.Text, true, CancellationToken.None).Wait();
                    // on attend la réponse qui porte notre numéro (le flux console passe aussi par là)
                    var until = DateTime.UtcNow.AddSeconds(cmd == "quit" ? 1 : 4);
                    var buf = new byte[1 << 16]; var ms = new MemoryStream();
                    while (DateTime.UtcNow < until && ws.State == WebSocketState.Open)
                    {
                        WebSocketReceiveResult r;
                        try
                        {
                            using (var c2 = new CancellationTokenSource(until - DateTime.UtcNow))
                            {
                                var t = ws.ReceiveAsync(new ArraySegment<byte>(buf), c2.Token);
                                t.Wait();
                                r = t.Result;
                            }
                        }
                        catch { break; }
                        if (r.MessageType == WebSocketMessageType.Close) break;
                        ms.Write(buf, 0, r.Count);
                        if (!r.EndOfMessage) continue;
                        var txt = Encoding.UTF8.GetString(ms.ToArray()); ms.SetLength(0);
                        try
                        {
                            var d = js.Deserialize<Dictionary<string, object>>(txt);
                            object rid, m;
                            d.TryGetValue("Identifier", out rid); d.TryGetValue("Message", out m);
                            if (rid != null && Convert.ToInt32(rid) == myId) { all.Append((m as string ?? "").TrimEnd()).Append('\n'); break; }
                        }
                        catch { }
                    }
                }
                try { ws.Abort(); } catch { }
                return all.ToString().TrimEnd();
            }
        }

        // ------------------------------------------------------------------ Telnet (7 Days to Die)

        static string Telnet(int port, string password, string[] commands)
        {
            using (var c = new TcpClient())
            {
                var ar = c.BeginConnect("127.0.0.1", port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(3000) || !c.Connected) throw new IOException("Le serveur ne répond pas sur le port " + port + ".");
                c.EndConnect(ar);
                var s = c.GetStream();
                string hello = ReadFor(s, 2500, "password");
                if (hello.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Line(s, password);
                    string ok = ReadFor(s, 2500, "Logon successful");
                    if (ok.IndexOf("incorrect", StringComparison.OrdinalIgnoreCase) >= 0) throw new UnauthorizedAccessException("Mot de passe de la console refusé.");
                }
                var all = new StringBuilder();
                foreach (var cmd in commands)
                {
                    Line(s, cmd);
                    all.Append(ReadFor(s, cmd == "shutdown" ? 800 : 1500, null).Trim()).Append('\n');
                }
                return all.ToString().TrimEnd();
            }
        }

        /// <summary>Console en texte brut (Astroneer) : le mot de passe d'abord, sans accusé de réception, puis une commande par ligne.</summary>
        static string Plain(int port, string password, string[] commands)
        {
            using (var c = new TcpClient())
            {
                var ar = c.BeginConnect("127.0.0.1", port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(3000) || !c.Connected) throw new IOException("Le serveur ne répond pas sur le port " + port + ".");
                c.EndConnect(ar);
                var s = c.GetStream();
                var pw = Encoding.UTF8.GetBytes(System.Text.RegularExpressions.Regex.Replace(password ?? "", "[^A-Za-z0-9]", "") + "\n");
                s.Write(pw, 0, pw.Length);
                Thread.Sleep(150);
                var all = new StringBuilder();
                foreach (var cmd in commands)
                {
                    var b = Encoding.UTF8.GetBytes(cmd + "\n");
                    s.Write(b, 0, b.Length);
                    all.Append(ReadFor(s, 1500, "\n").Trim()).Append('\n');
                }
                return all.ToString().TrimEnd();
            }
        }

        static void Line(NetworkStream s, string text)
        {
            var b = Encoding.UTF8.GetBytes(text + "\r\n");
            s.Write(b, 0, b.Length);
        }

        static string ReadFor(NetworkStream s, int ms, string stopAt)
        {
            var sb = new StringBuilder(); var buf = new byte[8192];
            var until = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < until)
            {
                if (s.DataAvailable)
                {
                    int n = s.Read(buf, 0, buf.Length);
                    if (n <= 0) break;
                    sb.Append(Encoding.UTF8.GetString(buf, 0, n));
                    if (stopAt != null && sb.ToString().IndexOf(stopAt, StringComparison.OrdinalIgnoreCase) >= 0) break;
                }
                else Thread.Sleep(40);
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ faux serveur RCON (tests)

        /// <summary>Petit serveur RCON Source pour le faux serveur des tests : « quit » ferme, le reste est renvoyé en écho.</summary>
        public static void ServeFake(int port, string password, Func<string, string> onCommand, Func<bool> stop)
        {
            var l = new TcpListener(System.Net.IPAddress.Loopback, port);
            l.Start();
            while (!stop())
            {
                if (!l.Pending()) { Thread.Sleep(50); continue; }
                var c = l.AcceptTcpClient();
                new Thread(() =>
                {
                    try
                    {
                        using (c)
                        {
                            var s = c.GetStream();
                            bool authed = false;
                            while (true)
                            {
                                int id, type; string body;
                                Read(s, out id, out type, out body);
                                if (type == AuthType)
                                {
                                    authed = body == password;
                                    Write(s, id, ValueType, "");
                                    Write(s, authed ? id : -1, AuthReply, "");
                                    if (!authed) return;
                                }
                                else if (authed)
                                {
                                    var rep = onCommand(body);
                                    Write(s, id, ValueType, rep ?? (body == "quit" ? "Au revoir" : "écho : " + body));
                                }
                            }
                        }
                    }
                    catch { }
                }) { IsBackground = true }.Start();
            }
            l.Stop();
        }
    }
}
