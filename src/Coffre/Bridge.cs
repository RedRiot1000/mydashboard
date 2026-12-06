using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace MyDashboard.CoffreApp
{
    /// <summary>
    /// Pont entre l'extension du navigateur et MyDashboard :
    /// extension --(messagerie native)--> MyDashboard.exe lancé par le navigateur (hôte) --(tube nommé)--> MyDashboard ouvert.
    /// Garde-fous : le tube n'est ouvert qu'à l'utilisateur, et chaque bout vérifie que l'autre est bien MyDashboard.exe ;
    /// le coffre ne répond qu'ouvert et à une extension associée (empreinte du jeton DANS le coffre), un mot de passe
    /// n'est donné que pour un compte dont l'adresse correspond au site de l'onglet, et jamais de « tout lister ».
    /// </summary>
    public static class Bridge
    {
        public static string PipeName
        {
            get
            {
                // les tests prennent un tube à eux (jamais celui de MyDashboard ouvert pour de vrai)
                var t = Environment.GetEnvironmentVariable(TestPipeVar);
                if (t != null && t.StartsWith("mydashboard-coffre-test-")) return t;
                using (var s = SHA256.Create())
                    return "mydashboard-coffre-" + BitConverter.ToString(s.ComputeHash(Encoding.UTF8.GetBytes(Environment.UserName))).Replace("-", "").Substring(0, 12).ToLowerInvariant();
            }
        }
        public const string TestPipeVar = "MYDASHBOARD_COFFRE_TEST_PIPE";
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
        const int MaxMessage = 1 << 20;
        static Thread thread;
        static volatile bool stop;
        /// <summary>Qui traite une demande : le coffre (fil de l'interface) en vrai, une fonction directe dans les tests.</summary>
        public static Action<Dictionary<string, object>, Action<Dictionary<string, object>>> Handler;
        /// <summary>Tests : accepte un client qui n'est pas MyDashboard.exe (pour vérifier qu'il est refusé, mettre false).</summary>
        public static bool CheckPeer = true;

        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetNamedPipeClientProcessId(IntPtr pipe, out uint pid);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetNamedPipeServerProcessId(IntPtr pipe, out uint pid);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder name, ref uint size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        public static string ProcessPath(uint pid)
        {
            var h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return null;
            try { var sb = new StringBuilder(1024); uint n = 1024; return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null; }
            finally { CloseHandle(h); }
        }

        static bool SameExe(string path)
        {
            return path != null && string.Equals(Path.GetFullPath(path), Path.GetFullPath(ExtHost.ExePath), StringComparison.OrdinalIgnoreCase);
        }

        // ------------------------------------------------------------------ messages : longueur (4 octets) + JSON UTF-8

        public static void Write(Stream s, object obj)
        {
            var data = Encoding.UTF8.GetBytes(Json.Serialize(obj));
            s.Write(BitConverter.GetBytes(data.Length), 0, 4);
            s.Write(data, 0, data.Length);
            s.Flush();
        }

        static byte[] ReadExactly(Stream s, int n)
        {
            var b = new byte[n]; int got = 0;
            while (got < n) { int r = s.Read(b, got, n - got); if (r <= 0) return null; got += r; }
            return b;
        }

        public static Dictionary<string, object> Read(Stream s)
        {
            var len = ReadExactly(s, 4);
            if (len == null) return null;
            int n = BitConverter.ToInt32(len, 0);
            if (n <= 0 || n > MaxMessage) return null;
            var data = ReadExactly(s, n);
            if (data == null) return null;
            try { return Json.DeserializeObject(Encoding.UTF8.GetString(data)) as Dictionary<string, object>; } catch { return null; }
        }

        // ------------------------------------------------------------------ côté MyDashboard ouvert

        public static void Start()
        {
            if (thread != null) return;
            if (Handler == null)
                Handler = (req, respond) => CoffreCore.Ui.BeginInvoke(new Action(() =>
                {
                    Dictionary<string, object> r;
                    try { r = CoffreCore.Handle(req, respond); }
                    catch (Exception ex) { r = new Dictionary<string, object> { { "error", "internal" }, { "message", ex.Message } }; }
                    if (r != null) respond(r);
                }));
            stop = false;
            thread = new Thread(Serve) { IsBackground = true, Name = "Coffre : pont du navigateur" };
            thread.Start();
        }

        public static void Stop()
        {
            stop = true;
            // débloque l'attente de connexion
            try { using (var c = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut)) c.Connect(200); } catch { }
            if (thread != null) thread.Join(2000);
            thread = null;
        }

        static PipeSecurity Security()
        {
            var ps = new PipeSecurity();
            ps.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
            return ps;
        }

        static void Serve()
        {
            while (!stop)
            {
                NamedPipeServerStream server = null;
                try
                {
                    server = new NamedPipeServerStream(PipeName, PipeDirection.InOut, 8, PipeTransmissionMode.Byte, PipeOptions.None, 65536, 65536, Security());
                    server.WaitForConnection();
                    if (stop) { server.Dispose(); return; }
                    var s = server; server = null;
                    new Thread(() => HandleClient(s)) { IsBackground = true }.Start();
                }
                catch (IOException) { if (server != null) server.Dispose(); Thread.Sleep(500); }   // tube déjà pris (autre instance) : on réessaie
                catch (UnauthorizedAccessException) { if (server != null) server.Dispose(); Thread.Sleep(2000); }
                catch (Exception) { if (server != null) server.Dispose(); Thread.Sleep(500); }
            }
        }

        static void HandleClient(NamedPipeServerStream s)
        {
            using (s)
            {
                try
                {
                    uint pid;
                    if (CheckPeer && (!GetNamedPipeClientProcessId(s.SafePipeHandle.DangerousGetHandle(), out pid) || !SameExe(ProcessPath(pid)))) return;   // pas MyDashboard : on raccroche
                    var req = Read(s);
                    if (req == null) return;
                    Dictionary<string, object> reply = null;
                    var done = new ManualResetEvent(false);
                    Handler(req, r => { reply = r; done.Set(); });
                    if (!done.WaitOne(TimeSpan.FromSeconds(180))) reply = new Dictionary<string, object> { { "error", "timeout" } };
                    Write(s, reply);
                    s.WaitForPipeDrain();
                }
                catch { }
            }
        }

        // ------------------------------------------------------------------ côté hôte (lancé par le navigateur)

        /// <summary>Le navigateur lance MyDashboard.exe avec « chrome-extension://…/ » en premier argument.</summary>
        public static bool IsHostLaunch(string[] args)
        {
            return args.Length > 0 && args[0].StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Un message de l'extension sur l'entrée standard, la réponse sur la sortie standard. Ne lit jamais le coffre lui-même.</summary>
        public static int RunHost(string[] args)
        {
            try
            {
                var origin = args[0].TrimEnd('/');
                if (!string.Equals(origin, "chrome-extension://" + ExtHost.ExtensionId, StringComparison.OrdinalIgnoreCase)) return 1;
                var stdin = Console.OpenStandardInput();
                var stdout = Console.OpenStandardOutput();
                var msg = Read(stdin);
                if (msg == null) return 0;
                Write(stdout, Ask(msg));
                return 0;
            }
            catch { return 1; }
        }

        /// <summary>Transmet un message à MyDashboard ouvert et renvoie sa réponse (ou l'erreur que l'extension sait afficher).</summary>
        public static Dictionary<string, object> Ask(Dictionary<string, object> msg)
        {
            object type; msg.TryGetValue("type", out type);
            if (Convert.ToString(type) == "launch")
            {
                try { Process.Start(new ProcessStartInfo(ExtHost.ExePath, "--open coffre") { UseShellExecute = false }); } catch { }
                return new Dictionary<string, object> { { "ok", true } };
            }
            using (var c = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut))
            {
                try { c.Connect(1500); }
                catch (TimeoutException) { return new Dictionary<string, object> { { "error", "not_running" } }; }
                catch (IOException ex) { return new Dictionary<string, object> { { "error", "bridge" }, { "message", ex.Message } }; }
                uint pid;
                if (CheckPeer && (!GetNamedPipeServerProcessId(c.SafePipeHandle.DangerousGetHandle(), out pid) || !SameExe(ProcessPath(pid))))
                    return new Dictionary<string, object> { { "error", "bridge" }, { "message", "le tube n'est pas tenu par MyDashboard" } };
                Write(c, msg);
                var r = Read(c);
                return r ?? new Dictionary<string, object> { { "error", "empty" } };
            }
        }
    }
}
