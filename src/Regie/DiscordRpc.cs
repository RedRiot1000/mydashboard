using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace MyDashboard.RegieApp
{
    public class VoiceMember
    {
        public string Id, Name, Username, AvatarUrl;
        public int Volume = 100;   // volume de cette personne chez moi (0 à 200)
        public bool Muted, Deaf, Speaking, Streaming;
    }

    public class DiscordNotification
    {
        public string Title, Body, IconUrl;
    }

    /// <summary>
    /// Client de l'interface locale de Discord (RPC par tube nommé discord-ipc-N).
    /// Tout tourne sur des threads de fond : les événements sont levés hors du thread d'interface.
    /// </summary>
    public class DiscordRpc
    {
        const string RedirectUri = "http://localhost";

        readonly Config config;
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        readonly object writeLock = new object();
        readonly Dictionary<string, Pending> pending = new Dictionary<string, Pending>();
        NamedPipeClientStream pipe;
        Thread mainThread;
        volatile bool stopping;
        string currentChannel;
        public string SelfId { get; private set; }
        public volatile string SelfUsername;

        public event Action<string, bool> Status;                        // texte, connecté ?
        public event Action<string, List<VoiceMember>> ChannelChanged;   // nom du salon (null = pas en vocal), membres
        public event Action<VoiceMember> MemberUpserted;
        public event Action<string> MemberRemoved;
        public event Action<string, bool> Speaking;                      // id, parle ?
        public event Action<DiscordNotification> Notification;
        public event Action<bool, bool> SelfVoice;                       // mon micro coupé ?, mon casque coupé ?
        /// <summary>Dans un salon vocal ou un appel en ce moment (sinon inutile de fouiller l'interface de Discord).</summary>
        public volatile bool InVoice;
        /// <summary>Connecté et identifié.</summary>
        public volatile bool Ready;
        /// <summary>Discord a accordé le droit de couper le micro et de régler le volume des autres.</summary>
        public bool CanWrite { get { return Scopes.CanWrite(config.Scopes); } }

        class Pending { public ManualResetEvent Done = new ManualResetEvent(false); public Dictionary<string, object> Reply; }

        public DiscordRpc(Config config) { this.config = config; }

        public void Start()
        {
            stopping = false;
            mainThread = new Thread(Run) { IsBackground = true, Name = "Discord RPC" };
            mainThread.Start();
        }

        public void Stop()
        {
            stopping = true;
            try { if (pipe != null) pipe.Dispose(); } catch { }
            // libère une demande en attente (fenêtre d'autorisation ouverte…) pour que le fil s'arrête tout de suite
            lock (pending) { foreach (var p in pending.Values) p.Done.Set(); pending.Clear(); }
        }

        /// <summary>Discord a refusé (autorisation refusée, mauvais secret) : on ne redemande pas en boucle.</summary>
        class Refused : Exception { public Refused(string m) : base(m) { } }
        /// <summary>Jeton rejeté par Discord (et pas une simple coupure réseau).</summary>
        class TokenRejected : Exception { public TokenRejected(string m) : base(m) { } }

        void Say(string text, bool ok) { var h = Status; if (h != null) h(text, ok); }

        // ===================== Boucle de connexion =====================

        void Run()
        {
            int failures = 0;
            while (!stopping)
            {
                try
                {
                    if (!config.DiscordConfigured) { Say("Discord à configurer", false); return; }
                    // Discord fermé : on espace les essais (5 s, 10 s… 30 s) au lieu de frapper à sa porte toutes les 5 s
                    if (!Connect()) { failures++; Say("Discord n'est pas lancé", false); Sleep(Pace.RetryDelay(failures, DiscordOpen())); continue; }
                    failures = 0;
                    Session();
                }
                catch (Refused ex)
                {
                    if (stopping) return;
                    Say("Discord : " + ex.Message + ". Rouvre les réglages de Régie et enregistre pour réessayer.", false);
                    stopping = true;
                }
                catch (Exception ex)
                {
                    if (stopping) return;
                    Say("Discord : " + ex.Message, false);
                }
                finally
                {
                    try { if (pipe != null) pipe.Dispose(); } catch { }
                    pipe = null;
                    currentChannel = null;
                    InVoice = false; Ready = false;
                    lock (pending) { foreach (var p in pending.Values) p.Done.Set(); pending.Clear(); }
                }
                if (!stopping)
                {
                    var h = ChannelChanged; if (h != null) h(null, new List<VoiceMember>());
                    Sleep(5000);
                }
            }
        }

        void Sleep(int ms) { for (int i = 0; i < ms / 100 && !stopping; i++) Thread.Sleep(100); }

        public static bool DiscordOpen()
        {
            try
            {
                foreach (var name in new[] { "Discord", "DiscordPTB", "DiscordCanary" })
                {
                    var ps = System.Diagnostics.Process.GetProcessesByName(name);
                    foreach (var p in ps) p.Dispose();
                    if (ps.Length > 0) return true;
                }
            }
            catch { }
            return false;
        }

        bool Connect()
        {
            for (int i = 0; i < 10; i++)
            {
                var p = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut, PipeOptions.Asynchronous);
                try { p.Connect(300); pipe = p; return true; }
                catch { p.Dispose(); }
            }
            return false;
        }

        void Session()
        {
            Say("Connexion à Discord…", false);
            Write(0, new Dictionary<string, object> { { "v", 1 }, { "client_id", config.ClientId.Trim() } });

            // Premier message : READY (ou erreur si l'identifiant d'appli est faux)
            int op; var ready = ReadFrame(out op);
            if (op == 2 || ready == null || Str(ready, "evt") != "READY")
                throw new Exception("Discord a refusé la connexion (" + (ready != null ? (Str(ready, "message") ?? Str(ready, "evt")) : "fermé") + "). Vérifie l'ID d'application.");

            var reader = new Thread(ReadLoop) { IsBackground = true, Name = "Discord RPC lecture" };
            reader.Start();

            Authenticate();

            Request("SUBSCRIBE", null, "VOICE_CHANNEL_SELECT", 10000);
            Request("SUBSCRIBE", null, "NOTIFICATION_CREATE", 10000); // peut échouer si la permission n'a pas été accordée
            Request("SUBSCRIBE", null, "VOICE_SETTINGS_UPDATE", 10000);
            try { ReadSelfVoice(Obj(Request("GET_VOICE_SETTINGS", new Dictionary<string, object>(), null, 10000), "data")); } catch { }
            LoadSelectedChannel();
            Ready = true;
            Say("Connecté à Discord", true);

            reader.Join();
        }

        // ===================== Autorisation OAuth =====================

        void Authenticate()
        {
            string access = null;
            if (config.RefreshToken.Length > 0)
            {
                // jeton rejeté : on redemande l'autorisation ; coupure réseau : on garde le jeton et on réessaiera
                try { access = TokenRequest("refresh_token", "refresh_token", config.RefreshToken); }
                catch (TokenRejected) { access = null; }
            }

            if (access == null || !TryAuthenticate(access))
            {
                Say("Valide l'autorisation dans la fenêtre Discord…", false);
                // Du plus complet au plus simple : un droit refusé par Discord (notifications, contrôle du vocal) ne bloque pas le reste
                Dictionary<string, object> reply = null;
                foreach (var scopes in Scopes.Attempts)
                {
                    reply = Request("AUTHORIZE", new Dictionary<string, object> { { "client_id", config.ClientId.Trim() }, { "scopes", scopes } }, null, 300000);
                    if (stopping || !IsError(reply)) break;
                }
                if (stopping) return;
                if (IsError(reply)) throw new Refused("autorisation refusée (" + ErrorText(reply) + ")");
                var code = Str(Obj(reply, "data"), "code");
                try { access = TokenRequest("authorization_code", "code", code); }
                catch (TokenRejected ex) { throw new Refused(ex.Message + " — vérifie le Client Secret"); }
                if (!TryAuthenticate(access)) throw new Refused("authentification refusée par Discord");
            }
        }

        bool TryAuthenticate(string token)
        {
            var reply = Request("AUTHENTICATE", new Dictionary<string, object> { { "access_token", token } }, null, 15000);
            if (IsError(reply)) return false;
            SelfId = Str(Obj(Obj(reply, "data"), "user"), "id");
            SelfUsername = Str(Obj(Obj(reply, "data"), "user"), "username");
            return true;
        }

        /// <summary>Échange un code (ou un jeton de rafraîchissement) contre un jeton d'accès. Enregistre le nouveau refresh_token.</summary>
        string TokenRequest(string grant, string field, string value)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            var body = "client_id=" + Uri.EscapeDataString(config.ClientId.Trim())
                     + "&client_secret=" + Uri.EscapeDataString(config.ClientSecret.Trim())
                     + "&grant_type=" + grant
                     + "&" + field + "=" + Uri.EscapeDataString(value)
                     + "&redirect_uri=" + Uri.EscapeDataString(RedirectUri);
            var req = (HttpWebRequest)WebRequest.Create("https://discord.com/api/oauth2/token");
            req.Method = "POST";
            req.ContentType = "application/x-www-form-urlencoded";
            req.UserAgent = "Regie (desktop, 1.0)";
            var bytes = Encoding.UTF8.GetBytes(body);
            using (var s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
            string text;
            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var r = new StreamReader(resp.GetResponseStream())) text = r.ReadToEnd();
            }
            catch (WebException ex)
            {
                string detail = "";
                if (ex.Response != null) using (var r = new StreamReader(ex.Response.GetResponseStream())) detail = r.ReadToEnd();
                var hr = ex.Response as HttpWebResponse;
                bool rejected = hr != null && ((int)hr.StatusCode == 400 || (int)hr.StatusCode == 401);
                if (!rejected) throw new Exception("Discord injoignable pour le moment (" + ex.Message + ")");
                if (grant == "refresh_token") { config.RefreshToken = ""; config.Save(); }
                throw new TokenRejected("échange du jeton refusé : " + (detail.Length > 0 ? detail : ex.Message));
            }
            var d = (Dictionary<string, object>)json.DeserializeObject(text);
            var refresh = Str(d, "refresh_token");
            var scope = Str(d, "scope");
            if (scope != null) config.Scopes = scope;
            if (!string.IsNullOrEmpty(refresh)) { config.RefreshToken = refresh; config.Save(); }
            return Str(d, "access_token");
        }

        // ===================== Salon vocal =====================

        void LoadSelectedChannel()
        {
            var reply = Request("GET_SELECTED_VOICE_CHANNEL", new Dictionary<string, object>(), null, 10000);
            var ch = Obj(reply, "data");
            SwitchChannel(ch);
        }

        void SwitchChannel(Dictionary<string, object> ch)
        {
            string newId = ch != null ? Str(ch, "id") : null;
            if (currentChannel != null && currentChannel != newId)
                foreach (var e in VoiceEvents) Request("UNSUBSCRIBE", new Dictionary<string, object> { { "channel_id", currentChannel } }, e, 5000);

            var members = new List<VoiceMember>();
            string name = null;
            if (ch != null)
            {
                name = Str(ch, "name");
                var states = ch.ContainsKey("voice_states") ? ch["voice_states"] as object[] : null;
                if (states != null) foreach (var s in states) members.Add(ParseMember(s as Dictionary<string, object>));
                if (currentChannel != newId)
                    foreach (var e in VoiceEvents) Request("SUBSCRIBE", new Dictionary<string, object> { { "channel_id", newId } }, e, 5000);
            }
            currentChannel = newId;
            InVoice = newId != null;
            var h = ChannelChanged; if (h != null) h(name, members);
        }

        // ===================== Agir sur le vocal =====================

        void ReadSelfVoice(Dictionary<string, object> d)
        {
            if (d == null || (!d.ContainsKey("mute") && !d.ContainsKey("deaf"))) return;
            var h = SelfVoice; if (h != null) h(Bool(d, "mute"), Bool(d, "deaf"));
        }

        /// <summary>Coupe ou remet mon micro / mon casque. Rend null si c'est fait, sinon la raison. À appeler hors du fil d'interface.</summary>
        public string SetSelf(bool? mute, bool? deaf)
        {
            return Command("SET_VOICE_SETTINGS", SelfArgs(mute, deaf));
        }

        /// <summary>Volume (0 à 200) ou sourdine de quelqu'un, pour moi seulement.</summary>
        public string SetUser(string userId, int? volume, bool? mute)
        {
            return Command("SET_USER_VOICE_SETTINGS", UserArgs(userId, volume, mute));
        }

        public static Dictionary<string, object> SelfArgs(bool? mute, bool? deaf)
        {
            var a = new Dictionary<string, object>();
            if (mute != null) a["mute"] = mute.Value;
            if (deaf != null) a["deaf"] = deaf.Value;
            return a;
        }

        public static Dictionary<string, object> UserArgs(string userId, int? volume, bool? mute)
        {
            var a = new Dictionary<string, object> { { "user_id", userId ?? "" } };
            if (volume != null) a["volume"] = Math.Max(0, Math.Min(200, volume.Value));
            if (mute != null) a["mute"] = mute.Value;
            return a;
        }

        string Command(string cmd, Dictionary<string, object> args)
        {
            try
            {
                if (pipe == null || !Ready) return "Discord n'est pas connecté";
                var r = Request(cmd, args, null, 5000);
                return IsError(r) ? ErrorText(r) : null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        static readonly string[] VoiceEvents = { "VOICE_STATE_CREATE", "VOICE_STATE_UPDATE", "VOICE_STATE_DELETE", "SPEAKING_START", "SPEAKING_STOP" };

        public static VoiceMember ParseMember(Dictionary<string, object> s)
        {
            var user = Obj(s, "user");
            var vs = Obj(s, "voice_state");
            var m = new VoiceMember();
            m.Id = Str(user, "id");
            m.Username = Str(user, "username");
            m.Name = Str(s, "nick") ?? Str(user, "global_name") ?? Str(user, "username") ?? "?";
            var avatar = Str(user, "avatar");
            if (!string.IsNullOrEmpty(avatar))
                m.AvatarUrl = "https://cdn.discordapp.com/avatars/" + m.Id + "/" + avatar + ".png?size=64";
            else
            {
                ulong id; ulong.TryParse(m.Id, out id);
                m.AvatarUrl = "https://cdn.discordapp.com/embed/avatars/" + ((id >> 22) % 6) + ".png";
            }
            object vol;
            if (s != null && s.TryGetValue("volume", out vol) && vol != null) { try { m.Volume = Math.Max(0, Math.Min(200, (int)Math.Round(Convert.ToDouble(vol)))); } catch { } }
            m.Muted = Bool(vs, "self_mute") || Bool(vs, "mute") || Bool(s, "mute");
            m.Deaf = Bool(vs, "self_deaf") || Bool(vs, "deaf");
            return m;
        }

        // ===================== Lecture des événements =====================

        void ReadLoop()
        {
            try
            {
                while (!stopping)
                {
                    int op; var msg = ReadFrame(out op);
                    if (msg == null || op == 2) return;
                    if (op == 3) { Write(4, msg); continue; } // ping → pong

                    var nonce = Str(msg, "nonce");
                    if (nonce != null)
                    {
                        Pending p;
                        lock (pending) { if (pending.TryGetValue(nonce, out p)) pending.Remove(nonce); }
                        if (p != null) { p.Reply = msg; p.Done.Set(); }
                        continue;
                    }
                    if (Str(msg, "cmd") == "DISPATCH") Dispatch(Str(msg, "evt"), Obj(msg, "data"));
                }
            }
            catch { }
        }

        void Dispatch(string evt, Dictionary<string, object> data)
        {
            if (data == null) return;
            // journal brut : seulement sur demande (il écrivait sur le disque à chaque prise de parole)
            if (config.DebugVoice && evt != null && evt.StartsWith("VOICE_")) DebugLog(evt, data);
            switch (evt)
            {
                case "VOICE_CHANNEL_SELECT":
                    // On recharge le salon sur un autre thread (Request attend une réponse lue par ce thread-ci)
                    ThreadPool.QueueUserWorkItem(_ => { try { LoadSelectedChannel(); } catch { } });
                    break;
                case "VOICE_STATE_CREATE":
                case "VOICE_STATE_UPDATE":
                    { var h = MemberUpserted; if (h != null) h(ParseMember(data)); }
                    break;
                case "VOICE_STATE_DELETE":
                    { var h = MemberRemoved; if (h != null) h(Str(Obj(data, "user"), "id")); }
                    break;
                case "SPEAKING_START":
                case "SPEAKING_STOP":
                    { var h = Speaking; if (h != null) h(Str(data, "user_id"), evt == "SPEAKING_START"); }
                    break;
                case "VOICE_SETTINGS_UPDATE":
                    ReadSelfVoice(data);
                    break;
                case "NOTIFICATION_CREATE":
                    {
                        var h = Notification;
                        if (h != null) h(new DiscordNotification { Title = Str(data, "title"), Body = Str(data, "body"), IconUrl = Str(data, "icon_url") });
                    }
                    break;
            }
        }

        /// <summary>Journal des événements vocaux bruts (sert à repérer l'info « stream en cours »).</summary>
        void DebugLog(string evt, Dictionary<string, object> data)
        {
            try
            {
                var path = Path.Combine(Config.Dir, "discord-vocal.log");
                if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024) File.Delete(path);
                File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss") + " " + evt + " " + json.Serialize(data) + Environment.NewLine);
            }
            catch { }
        }

        // ===================== Protocole =====================

        Dictionary<string, object> Request(string cmd, Dictionary<string, object> args, string evt, int timeoutMs)
        {
            var nonce = Guid.NewGuid().ToString();
            var p = new Pending();
            lock (pending) pending[nonce] = p;
            var msg = new Dictionary<string, object> { { "cmd", cmd }, { "nonce", nonce } };
            if (args != null) msg["args"] = args;
            if (evt != null) msg["evt"] = evt;
            Write(1, msg);
            if (!p.Done.WaitOne(timeoutMs))
            {
                lock (pending) pending.Remove(nonce);
                throw new Exception("pas de réponse de Discord (" + cmd + ")");
            }
            if (p.Reply == null) throw new Exception("connexion à Discord perdue");
            return p.Reply;
        }

        void Write(int op, object payload)
        {
            var body = Encoding.UTF8.GetBytes(json.Serialize(payload));
            var frame = new byte[8 + body.Length];
            BitConverter.GetBytes(op).CopyTo(frame, 0);
            BitConverter.GetBytes(body.Length).CopyTo(frame, 4);
            body.CopyTo(frame, 8);
            lock (writeLock) { pipe.Write(frame, 0, frame.Length); pipe.Flush(); }
        }

        Dictionary<string, object> ReadFrame(out int op)
        {
            op = -1;
            var head = ReadExact(8);
            if (head == null) return null;
            op = BitConverter.ToInt32(head, 0);
            int len = BitConverter.ToInt32(head, 4);
            if (len < 0 || len > 16 * 1024 * 1024) return null;
            var body = ReadExact(len);
            if (body == null) return null;
            return json.DeserializeObject(Encoding.UTF8.GetString(body)) as Dictionary<string, object>;
        }

        byte[] ReadExact(int n)
        {
            var buf = new byte[n]; int got = 0;
            while (got < n)
            {
                int r = pipe.Read(buf, got, n - got);
                if (r <= 0) return null;
                got += r;
            }
            return buf;
        }

        // ---------- aides JSON ----------
        static Dictionary<string, object> Obj(Dictionary<string, object> d, string k)
        {
            object o; return d != null && d.TryGetValue(k, out o) ? o as Dictionary<string, object> : null;
        }
        static string Str(Dictionary<string, object> d, string k)
        {
            object o; return d != null && d.TryGetValue(k, out o) && o != null ? Convert.ToString(o) : null;
        }
        static bool Bool(Dictionary<string, object> d, string k)
        {
            object o; return d != null && d.TryGetValue(k, out o) && o is bool && (bool)o;
        }
        static bool IsError(Dictionary<string, object> reply) { return Str(reply, "evt") == "ERROR"; }
        static string ErrorText(Dictionary<string, object> reply) { return Str(Obj(reply, "data"), "message") ?? "erreur inconnue"; }
    }
}
