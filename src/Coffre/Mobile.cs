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
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;

namespace MyDashboard.CoffreApp
{
    /// <summary>
    /// Synchro Wi-Fi avec l'appli Android CoffreFort (consultation seule), même protocole que mobile.py :
    /// le téléphone reçoit le fichier du coffre CHIFFRÉ (il faut le mot de passe maître pour l'ouvrir).
    /// Association par ECDH P-256 + code à 6 chiffres comparé par Scotty, puis chaque demande est signée
    /// (HMAC-SHA256) et datée. Les secrets des téléphones sont dans settings.json, chiffrés par Windows (DPAPI) :
    /// un téléphone associé à l'ancien CoffreFort marche tel quel avec MyDashboard, et inversement.
    /// TCP : une ligne JSON de demande, une ligne JSON de réponse, puis « size » octets bruts.
    /// UDP (même port) : le téléphone diffuse « COFFREFORT? », le PC répond son nom et son port.
    /// </summary>
    public static class Mobile
    {
        public const int FirstPort = 47321, LastPort = 47330;
        const int MaxSkew = 600, PairSeconds = 180, ConfirmSeconds = 120, MaxLine = 16384;
        public const string ApkUrl = "https://github.com/RedRiot1000/CoffreFort/raw/main/mobile/CoffreFort.apk";
        public const string FirewallFlag = "--coffre-parefeu";
        public const string RuleName = "MyDashboard - Coffre-fort (téléphone)";
        static readonly byte[] Discover = Encoding.ASCII.GetBytes("COFFREFORT?");
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 1 << 20 };

        public static int Port;
        public static string Error;
        public static DateTime PairingUntil;
        /// <summary>Quelque chose a changé (association, synchro) — appelé hors du fil de l'interface.</summary>
        public static event Action Changed;
        /// <summary>Tests : décide de l'association à la place de Scotty (sinon : carte dans la page du coffre).</summary>
        public static Func<PairInfo, bool> ConfirmHook;
        /// <summary>Tests : dossier de l'APK à la place du vrai.</summary>
        public static string ApkDirOverride;

        static TcpListener tcp;
        static int live;
        static UdpClient udp;
        static int pairBusy;
        static readonly Dictionary<string, DateTime> seen = new Dictionary<string, DateTime>();
        static readonly object gate = new object();

        public class PairInfo { public string Name, Code, Address, Id; public byte[] Secret; }

        public static bool Running { get { return tcp != null; } }
        public static bool Pairing { get { return DateTime.Now < PairingUntil; } }
        public static void StartPairing() { PairingUntil = DateTime.Now.AddSeconds(PairSeconds); Raise(); }
        public static void StopPairing() { PairingUntil = DateTime.MinValue; Raise(); }
        static void Raise() { var h = Changed; if (h != null) try { h(); } catch { } }

        public static string PcName { get { return Environment.GetEnvironmentVariable("COMPUTERNAME") ?? Dns.GetHostName(); } }

        /// <summary>Identifiant de ce PC pour les téléphones (le même que l'ancien CoffreFort : réglages partagés).</summary>
        public static string PcId
        {
            get
            {
                var id = CoffreSettings.Str("mobile_pc_id");
                if (id.Length == 0) { id = Hex(Random(8)); CoffreSettings.Set("mobile_pc_id", id); }
                return id;
            }
        }

        // ================================================================ démarrage

        public static bool Start()
        {
            if (Running) return true;
            Exception last = null;
            var pcId = PcId;
            for (int p = FirstPort; p <= LastPort; p++)
            {
                TcpListener t = null;
                try
                {
                    t = new TcpListener(IPAddress.Any, p) { ExclusiveAddressUse = true };
                    t.Start();
                    var u = new UdpClient(AddressFamily.InterNetwork);
                    try
                    {
                        u.ExclusiveAddressUse = true; u.Client.Bind(new IPEndPoint(IPAddress.Any, p));
                        // Windows : sans ça, une réponse vers un téléphone parti (port fermé) fait échouer la lecture suivante
                        try { u.Client.IOControl(unchecked((int)0x9800000C), new byte[] { 0, 0, 0, 0 }, null); } catch { }
                    }
                    catch { u.Close(); throw; }
                    tcp = t; udp = u; Port = p;
                    break;
                }
                catch (Exception ex) { last = ex; if (t != null) try { t.Stop(); } catch { } }
            }
            if (tcp == null) { Error = "aucun port libre entre " + FirstPort + " et " + LastPort + (last != null ? " (" + last.Message + ")" : ""); return false; }
            Error = null;
            var myTcp = tcp; var myUdp = udp;
            new Thread(() => AcceptLoop(myTcp, pcId)) { IsBackground = true, Name = "Coffre : téléphone" }.Start();
            new Thread(() => DiscoveryLoop(myUdp, pcId)) { IsBackground = true, Name = "Coffre : découverte" }.Start();
            Raise();
            return true;
        }

        public static void Stop()
        {
            PairingUntil = DateTime.MinValue;
            var t = tcp; var u = udp;
            tcp = null; udp = null; Port = 0;
            if (t != null) try { t.Stop(); } catch { }
            if (u != null) try { u.Close(); } catch { }
            Raise();
        }

        static void DiscoveryLoop(UdpClient u, string pcId)
        {
            while (udp == u)
            {
                try
                {
                    var from = new IPEndPoint(IPAddress.Any, 0);
                    var data = u.Receive(ref from);
                    if (data.Length >= Discover.Length && data.Take(Discover.Length).SequenceEqual(Discover))
                    {
                        var r = Encoding.UTF8.GetBytes(Json.Serialize(Hello(pcId)));
                        u.Send(r, r.Length, from);
                    }
                }
                catch (SocketException) { if (udp != u) return; }
                catch (ObjectDisposedException) { return; }
                catch { }
            }
        }

        static Dictionary<string, object> Hello(string pcId)
        {
            return new Dictionary<string, object> { { "coffrefort", 1 }, { "pc", pcId }, { "name", PcName }, { "port", Port }, { "pairing", Pairing } };
        }

        static void AcceptLoop(TcpListener t, string pcId)
        {
            while (tcp == t)
            {
                TcpClient c;
                try { c = t.AcceptTcpClient(); }
                catch { if (tcp != t) return; Thread.Sleep(200); continue; }
                if (Interlocked.Increment(ref live) > 32) { Interlocked.Decrement(ref live); try { c.Close(); } catch { } continue; }
                var cl = c;
                new Thread(() => { try { Serve(cl, pcId); } finally { Interlocked.Decrement(ref live); } }) { IsBackground = true }.Start();
            }
        }

        static void Serve(TcpClient c, string pcId)
        {
            using (c)
            {
                try
                {
                    c.ReceiveTimeout = (ConfirmSeconds + 30) * 1000; c.SendTimeout = (ConfirmSeconds + 30) * 1000;
                    var s = c.GetStream();
                    var line = ReadLine(s);
                    if (line == null) return;
                    var req = Json.DeserializeObject(line) as Dictionary<string, object>;
                    if (req == null) return;
                    var addr = ((IPEndPoint)c.Client.RemoteEndPoint).Address.ToString();
                    Handle(req, addr, pcId, (reply, data) =>
                    {
                        var b = Encoding.UTF8.GetBytes(Json.Serialize(reply) + "\n");
                        s.Write(b, 0, b.Length);
                        if (data != null) s.Write(data, 0, data.Length);
                        s.Flush();
                    });
                }
                catch { }
            }
        }

        static string ReadLine(Stream s)
        {
            var buf = new MemoryStream();
            while (buf.Length < MaxLine)
            {
                int b = s.ReadByte();
                if (b < 0) break;
                if (b == '\n') return Encoding.UTF8.GetString(buf.ToArray());
                buf.WriteByte((byte)b);
            }
            return buf.Length > 0 ? Encoding.UTF8.GetString(buf.ToArray()) : null;
        }

        // ================================================================ demandes

        static Dictionary<string, object> Err(string e) { return new Dictionary<string, object> { { "error", e } }; }

        /// <summary>Une demande du téléphone ; send(réponse, octets) peut être appelé deux fois (association).</summary>
        public static void Handle(Dictionary<string, object> req, string addr, string pcId, Action<Dictionary<string, object>, byte[]> send)
        {
            var kind = PyStr(Get(req, "type"));
            if (kind == "pair") { Pair(req, addr, pcId, send); return; }
            if (kind == "hello") { send(Hello(pcId), null); return; }
            string phone; byte[] secret;
            var err = Authenticate(req, kind, pcId, out phone, out secret);
            if (err != null) { send(Err(err), null); return; }
            var nonce = (string)req["nonce"];
            if (kind == "sync")
            {
                byte[] blob;
                try { blob = ReadShared(VaultFile.DefaultPath); }
                catch { send(Err("no_vault"), null); return; }
                var sha = Sha(blob);
                var apk = ApkInfo();
                bool give = sha != PyStr(Get(req, "have") ?? "");
                int size = give ? blob.Length : 0;
                int apkCode = apk != null ? apk.Code : 0;
                string apkName = apk != null ? apk.Name : "", apkSha = apk != null ? apk.Sha : "";
                var r = new Dictionary<string, object> { { "ok", true }, { "sha", sha }, { "size", size }, { "pc_name", PcName }, { "apk", apkCode }, { "apk_name", apkName }, { "apk_sha", apkSha } };
                r["mac"] = Mac(secret, "vault", nonce, sha, size, apkCode, apkSha);
                MarkSynced(phone);
                send(r, give ? blob : null);
                return;
            }
            if (kind == "apk")
            {
                var apk = ApkInfo();
                if (apk == null) { send(Err("no_apk"), null); return; }
                var data = File.ReadAllBytes(apk.Path);
                var sha = Sha(data);
                var r = new Dictionary<string, object> { { "ok", true }, { "size", data.Length }, { "sha", sha } };
                r["mac"] = Mac(secret, "apkdata", nonce, sha, data.Length);
                send(r, data);
                return;
            }
            send(Err("unknown"), null);
        }

        static object Get(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) ? v : null; }

        /// <summary>Comme str() de Python (les signatures sont calculées sur ce texte).</summary>
        static string PyStr(object v)
        {
            if (v == null) return "None";
            if (v is bool) return (bool)v ? "True" : "False";
            if (v is string) return (string)v;
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        static string Authenticate(Dictionary<string, object> req, string kind, string pcId, out string phone, out byte[] secret)
        {
            phone = null; secret = null;
            var pc = Get(req, "pc");
            if (pc != null && PyStr(pc) != pcId) return "other_pc";   // téléphone associé à un autre PC qui a eu cette adresse
            phone = Get(req, "phone") as string;
            var nonce = Get(req, "nonce") as string;
            var tsv = Get(req, "ts");
            var who = phone;
            var entry = who != null ? LoadPhones().FirstOrDefault(p => p.Id == who) : null;
            if (entry == null) return "unknown_phone";
            if (nonce == null || nonce.Length < 16 || nonce.Length > 64 || !(tsv is int || tsv is long)) return "bad_request";
            long ts = Convert.ToInt64(tsv);
            secret = entry.Secret;
            var fields = new List<object> { kind, phone, ts, nonce };
            if (kind == "sync") { fields.Add(Get(req, "have") ?? ""); fields.Add(Get(req, "app") ?? 0); }
            var expected = Mac(secret, fields.ToArray());
            if (!SameText(expected, PyStr(Get(req, "mac") ?? ""))) return "bad_mac";
            var now = DateTime.UtcNow;
            if (Math.Abs(UnixNow() - ts) > MaxSkew) return "clock";
            lock (gate)
            {
                foreach (var k in seen.Where(kv => (now - kv.Value).TotalSeconds >= 2 * MaxSkew).Select(kv => kv.Key).ToList()) seen.Remove(k);
                if (seen.ContainsKey(nonce)) return "replay";
                seen[nonce] = now;
            }
            return null;
        }

        static bool SameText(string a, string b)
        {
            var x = Encoding.UTF8.GetBytes(a); var y = Encoding.UTF8.GetBytes(b);
            int diff = x.Length ^ y.Length;
            for (int i = 0; i < Math.Min(x.Length, y.Length); i++) diff |= x[i] ^ y[i];
            return diff == 0;
        }

        static void Pair(Dictionary<string, object> req, string addr, string pcId, Action<Dictionary<string, object>, byte[]> send)
        {
            if (!Pairing) { send(Err("not_pairing"), null); return; }
            // une seule demande à la fois : un autre appareil du Wi-Fi ne peut pas glisser sa demande à côté de celle du vrai téléphone
            if (Interlocked.CompareExchange(ref pairBusy, 1, 0) != 0) { send(Err("busy"), null); return; }
            try
            {
                byte[] phonePub;
                try { phonePub = Convert.FromBase64String((string)req["pub"]); if (phonePub.Length != 65 || phonePub[0] != 4) throw new FormatException(); }
                catch { send(Err("bad_request"), null); return; }
                var nameObj = Get(req, "name");
                var name = nameObj == null || (nameObj is string && ((string)nameObj).Length == 0) ? "Téléphone" : PyStr(nameObj);
                if (name.Length > 60) name = name.Substring(0, 60);
                byte[] pcPub, shared;
                try { shared = Ecdh.Agree(phonePub, out pcPub); }
                catch { send(Err("bad_request"), null); return; }
                byte[] secret; string code;
                PairMaterial(shared, phonePub, pcPub, out secret, out code);
                send(new Dictionary<string, object> { { "pub", Convert.ToBase64String(pcPub) }, { "pc", pcId }, { "name", PcName }, { "port", Port } }, null);

                var info = new PairInfo { Name = name, Code = code, Address = addr, Id = Hex(Random(8)), Secret = secret };
                bool ok = ConfirmHook != null ? ConfirmHook(info) : CoffreCore.AskPhone(info, ConfirmSeconds);
                if (!ok) { send(Err("denied"), null); return; }
                PairingUntil = DateTime.MinValue;
                send(new Dictionary<string, object> { { "ok", true }, { "phone", info.Id }, { "mac", Mac(secret, "paired", info.Id) } }, null);
                Raise();
            }
            finally { Interlocked.Exchange(ref pairBusy, 0); }
        }

        // ================================================================ cryptographie (comme mobile.py)

        public static string Mac(byte[] secret, params object[] parts)
        {
            using (var h = new HMACSHA256(secret))
                return Hex(h.ComputeHash(Encoding.UTF8.GetBytes(string.Join("|", parts.Select(PyStr)))));
        }

        /// <summary>HKDF-SHA256(sel = clé du téléphone + clé du PC, info « coffrefort-pair ») : 32 octets de secret + 4 pour le code.</summary>
        public static void PairMaterial(byte[] shared, byte[] phonePub, byte[] pcPub, out byte[] secret, out string code)
        {
            var salt = phonePub.Concat(pcPub).ToArray();
            byte[] prk; using (var h = new HMACSHA256(salt)) prk = h.ComputeHash(shared);
            var info = Encoding.ASCII.GetBytes("coffrefort-pair");
            var okm = new List<byte>(); var t = new byte[0];
            for (byte i = 1; okm.Count < 36; i++)
                using (var h = new HMACSHA256(prk)) { t = h.ComputeHash(t.Concat(info).Concat(new[] { i }).ToArray()); okm.AddRange(t); }
            secret = okm.Take(32).ToArray();
            long n = ((long)okm[32] << 24) | ((long)okm[33] << 16) | ((long)okm[34] << 8) | okm[35];
            n %= 1000000;
            code = (n / 1000).ToString("000") + " " + (n % 1000).ToString("000");
        }

        public static string Sha(byte[] data) { using (var s = SHA256.Create()) return Hex(s.ComputeHash(data)); }
        static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }
        static byte[] Random(int n) { var b = new byte[n]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return b; }
        public static long UnixNow() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }

        static byte[] ReadShared(string path)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var m = new MemoryStream()) { f.CopyTo(m); return m.ToArray(); }
        }

        /// <summary>ECDH P-256 par Windows (CNG) ; le secret brut (coordonnée x), comme exchange() de Python.</summary>
        static class Ecdh
        {
            [DllImport("ncrypt.dll")] static extern int NCryptSecretAgreement(SafeNCryptKeyHandle priv, SafeNCryptKeyHandle pub, out SafeNCryptSecretHandle secret, int flags);
            [DllImport("ncrypt.dll", CharSet = CharSet.Unicode)] static extern int NCryptDeriveKey(SafeNCryptSecretHandle secret, string kdf, IntPtr parameters, byte[] derived, int cbDerived, out int cbResult, int flags);

            public static byte[] Agree(byte[] peerPoint, out byte[] myPoint)
            {
                using (var me = new ECDiffieHellmanCng(256))
                {
                    var blob = me.Key.Export(CngKeyBlobFormat.EccPublicBlob);   // « ECK1 », 32, X, Y
                    myPoint = new byte[65]; myPoint[0] = 4; Buffer.BlockCopy(blob, 8, myPoint, 1, 64);
                    var peerBlob = new byte[72];
                    Buffer.BlockCopy(BitConverter.GetBytes(0x314B4345), 0, peerBlob, 0, 4);
                    Buffer.BlockCopy(BitConverter.GetBytes(32), 0, peerBlob, 4, 4);
                    Buffer.BlockCopy(peerPoint, 1, peerBlob, 8, 64);
                    using (var peer = CngKey.Import(peerBlob, CngKeyBlobFormat.EccPublicBlob))
                    {
                        SafeNCryptSecretHandle s;
                        int st = NCryptSecretAgreement(me.Key.Handle, peer.Handle, out s, 0);
                        if (st != 0) throw new CryptographicException(st);
                        using (s)
                        {
                            var raw = new byte[32]; int got;
                            st = NCryptDeriveKey(s, "TRUNCATE", IntPtr.Zero, raw, raw.Length, out got, 0);   // BCRYPT_KDF_RAW_SECRET (Windows 10+)
                            if (st != 0 || got != 32) throw new CryptographicException(st);
                            Array.Reverse(raw);   // rendu en petit-boutiste
                            return raw;
                        }
                    }
                }
            }
        }

        // ================================================================ téléphones (settings.json, partagé avec CoffreFort)

        public class Phone { public string Id, Name; public byte[] Secret; public double LastSync; }

        /// <summary>Téléphones associés, relus sur le disque (CoffreFort a pu en associer un entre-temps).</summary>
        public static List<Phone> LoadPhones()
        {
            var list = new List<Phone>();
            try
            {
                var path = Path.Combine(VaultFile.DataDir, "settings.json");
                if (!File.Exists(path)) return list;
                var d = Json.DeserializeObject(File.ReadAllText(path, Encoding.UTF8)) as Dictionary<string, object>;
                var arr = d != null ? Get(d, "mobile_phones") as object[] : null;
                if (arr == null) return list;
                foreach (var o in arr.OfType<Dictionary<string, object>>())
                {
                    try
                    {
                        double last; double.TryParse(PyStr(Get(o, "last_sync") ?? 0), NumberStyles.Float, CultureInfo.InvariantCulture, out last);
                        list.Add(new Phone { Id = (string)o["id"], Name = Convert.ToString(Get(o, "name") ?? "Téléphone"), LastSync = last,
                            Secret = ProtectedData.Unprotect(Convert.FromBase64String((string)o["secret"]), null, DataProtectionScope.CurrentUser) });
                    }
                    catch { }
                }
            }
            catch { }
            return list;
        }

        static List<object> PhonesRaw()
        {
            CoffreSettings.Reload();
            var arr = CoffreSettings.Raw("mobile_phones") as object[];
            return arr != null ? arr.ToList() : new List<object>();
        }

        public static void StorePhone(string id, string name, byte[] secret)
        {
            lock (gate)
            {
                var list = PhonesRaw().Where(o => { var d = o as Dictionary<string, object>; return d == null || PyStr(Get(d, "id")) != id; }).ToList();
                list.Add(new Dictionary<string, object> {
                    { "id", id }, { "name", name }, { "secret", Convert.ToBase64String(ProtectedData.Protect(secret, null, DataProtectionScope.CurrentUser)) },
                    { "added", VaultFile.Now() }, { "last_sync", 0 } });
                CoffreSettings.Set("mobile_phones", list);
            }
        }

        public static void RemovePhone(string id)
        {
            lock (gate)
            {
                var list = PhonesRaw().Where(o => { var d = o as Dictionary<string, object>; return d == null || PyStr(Get(d, "id")) != id; }).ToList();
                CoffreSettings.Set("mobile_phones", list);
            }
            Raise();
        }

        static void MarkSynced(string id)
        {
            try
            {
                lock (gate)
                {
                    var list = PhonesRaw();
                    foreach (var d in list.OfType<Dictionary<string, object>>()) if (PyStr(Get(d, "id")) == id) d["last_sync"] = VaultFile.Now();
                    CoffreSettings.Set("mobile_phones", list);
                }
            }
            catch { }
            Raise();
        }

        // ================================================================ appli Android à transmettre

        public class Apk { public string Path, Name, Sha; public int Code; }

        /// <summary>L'appli que le téléphone peut récupérer par le Wi-Fi (celle déjà installée avec l'ancien CoffreFort).</summary>
        public static Apk ApkInfo()
        {
            var dirs = ApkDirOverride != null ? new[] { ApkDirOverride } : new[]
            {
                System.IO.Path.Combine(AppInfo.Dir, "Coffre", "mobile"),
                System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "CoffreFort", "mobile"),
            };
            foreach (var dir in dirs)
            {
                try
                {
                    var apk = System.IO.Path.Combine(dir, "CoffreFort.apk");
                    var info = System.IO.Path.Combine(dir, "version.json");
                    if (!File.Exists(apk) || !File.Exists(info)) continue;
                    var d = Json.DeserializeObject(File.ReadAllText(info, Encoding.UTF8)) as Dictionary<string, object>;
                    if (d == null) continue;
                    int code; int.TryParse(PyStr(Get(d, "version_code") ?? 0), out code);
                    return new Apk { Path = apk, Code = code, Name = Convert.ToString(Get(d, "version_name") ?? ""), Sha = Convert.ToString(Get(d, "sha256") ?? "") };
                }
                catch { }
            }
            return null;
        }

        // ================================================================ réseau

        /// <summary>Adresses IPv4 de ce PC sur le réseau local (à taper sur le téléphone s'il ne trouve pas le PC).</summary>
        public static List<string> LocalAddresses()
        {
            var out_ = new List<string>();
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    var props = ni.GetIPProperties();
                    if (!props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))) continue;   // VPN, machines virtuelles…
                    foreach (var a in props.UnicastAddresses)
                    {
                        var s = a.Address.ToString();
                        if (a.Address.AddressFamily == AddressFamily.InterNetwork && !s.StartsWith("127.") && !s.StartsWith("169.254.") && !out_.Contains(s)) out_.Add(s);
                    }
                }
            }
            catch { }
            return out_;
        }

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

        /// <summary>En administrateur : ouvre les ports du téléphone (TCP + UDP), seulement depuis le réseau local.</summary>
        public static int RunFirewall()
        {
            Netsh("advfirewall firewall delete rule name=\"" + RuleName + "\"");
            Netsh("advfirewall firewall add rule name=\"" + RuleName + "\" dir=in action=allow protocol=TCP localport=" + FirstPort + "-" + LastPort + " remoteip=localsubnet profile=any enable=yes");
            Netsh("advfirewall firewall add rule name=\"" + RuleName + "\" dir=in action=allow protocol=UDP localport=" + FirstPort + "-" + LastPort + " remoteip=localsubnet profile=any enable=yes");
            return FirewallReady() ? 0 : 1;
        }

        static void Netsh(string args)
        {
            try { using (var p = Process.Start(new ProcessStartInfo("netsh.exe", args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })) { p.StandardOutput.ReadToEnd(); p.WaitForExit(15000); } }
            catch { }
        }
    }
}
