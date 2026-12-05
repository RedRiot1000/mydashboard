using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace MyDashboard.ServeursApp
{
    /// <summary>Une redirection de ports de la box (lue par l'API de la Freebox).</summary>
    public class BoxRedirect
    {
        public string Proto, LanIp, Comment, Host;
        public int WanStart, WanEnd, LanPort;
        public bool Enabled;
    }

    /// <summary>
    /// API officielle de la Freebox (Freebox OS) : MyDashboard demande une autorisation une seule fois
    /// (à valider sur l'écran du Freebox Server), puis lit toutes les redirections de ports, y compris celles faites à la main.
    /// Lecture seule : MyDashboard ne modifie rien par cette API.
    /// </summary>
    public static class FreeboxApi
    {
        public const string AppId = "fr.mydashboard.serveurs";
        const string Host = "http://mafreebox.freebox.fr";

        public static string State = "inconnu";      // pas-freebox, a-autoriser, en-attente, autorise, refuse, droits, erreur
        public static string Error;
        public static List<BoxRedirect> Redirects;   // null tant que rien n'est lu
        public static DateTime ReadAt;
        public static string Model;

        static string TokenFile { get { return Path.Combine(Servers.DataDir, "freebox.bin"); } }

        // ================================================================== jeton (chiffré pour ce compte Windows)

        static string LoadToken()
        {
            try
            {
                if (!File.Exists(TokenFile)) return null;
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(TokenFile), Encoding.UTF8.GetBytes(AppId), DataProtectionScope.CurrentUser));
            }
            catch { return null; }
        }

        static void SaveToken(string token)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(TokenFile));
            File.WriteAllBytes(TokenFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes(AppId), DataProtectionScope.CurrentUser));
        }

        public static bool HasToken { get { return LoadToken() != null; } }

        public static void Forget()
        {
            try { if (File.Exists(TokenFile)) File.Delete(TokenFile); } catch { }
            Redirects = null; State = "a-autoriser";
        }

        // ================================================================== HTTP

        static Dictionary<string, object> Call(string method, string url, object body, string session)
        {
            var rq = (HttpWebRequest)WebRequest.Create(url);
            rq.Method = method; rq.Timeout = 6000; rq.ReadWriteTimeout = 6000;
            rq.UserAgent = "MyDashboard/" + AppInfo.Version;
            if (session != null) rq.Headers["X-Fbx-App-Auth"] = session;
            if (body != null)
            {
                var b = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(body));
                rq.ContentType = "application/json"; rq.ContentLength = b.Length;
                using (var s = rq.GetRequestStream()) s.Write(b, 0, b.Length);
            }
            string resp;
            try { using (var r = rq.GetResponse()) using (var sr = new StreamReader(r.GetResponseStream())) resp = sr.ReadToEnd(); }
            catch (WebException ex)
            {
                if (ex.Response == null) throw;
                using (var sr = new StreamReader(ex.Response.GetResponseStream())) resp = sr.ReadToEnd();
            }
            return new JavaScriptSerializer().DeserializeObject(resp) as Dictionary<string, object> ?? new Dictionary<string, object>();
        }

        static string Str(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : null; }
        static Dictionary<string, object> Result(Dictionary<string, object> d) { object v; return d.TryGetValue("result", out v) ? v as Dictionary<string, object> : null; }
        static bool Ok(Dictionary<string, object> d) { object v; return d.TryGetValue("success", out v) && v is bool && (bool)v; }

        /// <summary>« /api/v16/ » d'après la réponse de /api_version (null si ce n'est pas une Freebox).</summary>
        public static string ApiBase(string apiVersionJson, out string model)
        {
            model = null;
            var d = new JavaScriptSerializer().DeserializeObject(apiVersionJson) as Dictionary<string, object>;
            var v = Str(d, "api_version"); if (v == null) return null;
            model = Str(d, "box_model_name") ?? Str(d, "device_name");
            int major; if (!int.TryParse(v.Split('.')[0], out major)) return null;
            return (Str(d, "api_base_url") ?? "/api/") + "v" + major + "/";
        }

        static string apiBase;
        static string Base()
        {
            if (apiBase != null) return apiBase;
            var rq = (HttpWebRequest)WebRequest.Create(Host + "/api_version");
            rq.Timeout = 3000; rq.ReadWriteTimeout = 3000;
            using (var r = rq.GetResponse()) using (var sr = new StreamReader(r.GetResponseStream()))
            {
                string m; apiBase = ApiBase(sr.ReadToEnd(), out m); Model = m;
            }
            if (apiBase == null) throw new Exception("pas une Freebox");
            return apiBase;
        }

        /// <summary>Y a-t-il une Freebox sur ce réseau ? (une petite requête locale)</summary>
        public static bool Present()
        {
            try { Base(); return true; } catch { State = "pas-freebox"; return false; }
        }

        public static string Hmac(string key, string challenge)
        {
            using (var h = new HMACSHA1(Encoding.UTF8.GetBytes(key)))
                return string.Concat(h.ComputeHash(Encoding.UTF8.GetBytes(challenge)).Select(b => b.ToString("x2")));
        }

        // ================================================================== autorisation (une seule fois)

        /// <summary>
        /// Demande l'autorisation : la Freebox affiche une question sur son écran, Scotty appuie sur ►.
        /// Bloquant jusqu'à 2 minutes. progress reçoit les étapes. Renvoie null si c'est accordé.
        /// </summary>
        public static string Authorize(Action<string> progress)
        {
            try
            {
                var b = Base();
                var d = Call("POST", Host + b + "login/authorize/", new Dictionary<string, object> {
                    { "app_id", AppId }, { "app_name", "MyDashboard" }, { "app_version", AppInfo.Version }, { "device_name", Environment.MachineName } }, null);
                if (!Ok(d)) return "la Freebox a refusé la demande (" + (Str(d, "msg") ?? Str(d, "error_code")) + ")";
                var res = Result(d);
                string token = Str(res, "app_token"), track = Str(res, "track_id");
                State = "en-attente";
                progress("Regarde l'écran du Freebox Server : appuie sur la flèche droite pour autoriser MyDashboard.");
                var until = DateTime.Now.AddMinutes(2);
                while (DateTime.Now < until)
                {
                    System.Threading.Thread.Sleep(1500);
                    var st = Str(Result(Call("GET", Host + b + "login/authorize/" + track, null, null)), "status");
                    if (st == "granted") { SaveToken(token); State = "autorise"; return null; }
                    if (st == "denied") { State = "refuse"; return "autorisation refusée sur la Freebox"; }
                    if (st == "timeout") { State = "a-autoriser"; return "pas de réponse sur l'écran de la Freebox à temps"; }
                }
                State = "a-autoriser";
                return "pas de réponse sur l'écran de la Freebox à temps";
            }
            catch (Exception ex) { State = "erreur"; Error = ex.Message; return ex.Message; }
        }

        static string OpenSession(string token)
        {
            var b = Base();
            var ch = Str(Result(Call("GET", Host + b + "login/", null, null)), "challenge");
            if (ch == null) throw new Exception("la Freebox n'a pas donné de défi de connexion");
            var d = Call("POST", Host + b + "login/session/", new Dictionary<string, object> { { "app_id", AppId }, { "password", Hmac(token, ch) } }, null);
            if (!Ok(d))
            {
                var code = Str(d, "error_code");
                if (code == "invalid_token" || code == "pending_token") { Forget(); throw new Exception("autorisation retirée dans Freebox OS : redemande-la"); }
                throw new Exception(Str(d, "msg") ?? code ?? "connexion refusée");
            }
            return Str(Result(d), "session_token");
        }

        // ================================================================== lecture des redirections

        /// <summary>Relit les redirections de ports (si MyDashboard est autorisé). Bloquant, quelques dixièmes de seconde.</summary>
        public static void Refresh()
        {
            var token = LoadToken();
            if (token == null) { State = Present() ? "a-autoriser" : "pas-freebox"; return; }
            try
            {
                var session = OpenSession(token);
                var d = Call("GET", Host + Base() + "fw/redir/", null, session);
                if (!Ok(d))
                {
                    if (Str(d, "error_code") == "insufficient_rights") { State = "droits"; return; }
                    throw new Exception(Str(d, "msg") ?? Str(d, "error_code"));
                }
                Redirects = ParseRedirects(d);
                ReadAt = DateTime.Now; State = "autorise"; Error = null;
            }
            catch (Exception ex) { if (State != "a-autoriser") State = "erreur"; Error = ex.Message; }
        }

        public static List<BoxRedirect> ParseRedirects(Dictionary<string, object> d)
        {
            var l = new List<BoxRedirect>();
            object res; if (!d.TryGetValue("result", out res) || !(res is object[])) return l;   // pas de redirection : « result » absent
            foreach (var x in ((object[])res).OfType<Dictionary<string, object>>())
            {
                int a, b, lp;
                int.TryParse(Str(x, "wan_port_start"), out a);
                if (!int.TryParse(Str(x, "wan_port_end"), out b) || b < a) b = a;
                int.TryParse(Str(x, "lan_port"), out lp);
                object en; x.TryGetValue("enabled", out en);
                l.Add(new BoxRedirect { Proto = (Str(x, "ip_proto") ?? "").ToUpperInvariant(), LanIp = Str(x, "lan_ip"), Comment = Str(x, "comment") ?? "", Host = Str(x, "hostname") ?? "",
                    WanStart = a, WanEnd = b, LanPort = lp, Enabled = !(en is bool) || (bool)en });
            }
            return l;
        }

        public static List<BoxRedirect> ParseRedirects(string json) { return ParseRedirects(new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>); }
    }
}
