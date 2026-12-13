using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace MyDashboard.SuggestionsApp
{
    /// <summary>Une idée d'amélioration.</summary>
    public class Sugg
    {
        public long Id;
        public DateTime Created, Updated, LastComment;
        public string Author = "", Kind = "idee", Module = "", Title = "", Body = "", Image, Status = "nouvelle", Version = "", AdminNote = "";
        public int Votes, Comments;
        public bool Voted, Mine;

        /// <summary>Ce qui, s'il change, mérite d'être signalé (statut, commentaires, réponse de l'admin).</summary>
        public string Stamp { get { return Status + "|" + Version + "|" + Comments + "|" + AdminNote.Length; } }
    }

    public class SComment
    {
        public long Id;
        public DateTime Created;
        public string Author = "", Body = "";
        public bool IsAdmin, Mine;
    }

    /// <summary>Qui je suis : un pseudo et un identifiant secret propre à ce PC (pour voter et retrouver mes idées).</summary>
    public class Me
    {
        public string Pseudo = "";
        public string ClientId = "";
    }

    /// <summary>L'adresse de la base en ligne (Supabase) et sa clé publique.</summary>
    public class ServerConfig { public string Url = "", Key = ""; }

    /// <summary>
    /// Accès à la base « Suggestions » (Supabase). La clé publique ne peut qu'appeler les fonctions du script
    /// supabase\suggestions.sql (lire, proposer, voter, commenter) ; la clé secrète de l'admin, gardée chiffrée
    /// sur son PC seulement, permet de changer les statuts, répondre en admin et supprimer.
    /// </summary>
    public static class Api
    {
        // Rempli une fois le projet Supabase créé (l'URL et la clé « publishable » sont publiques par nature).
        public const string BuiltInUrl = "https://wvjrnsbkzkxsziyyvldf.supabase.co";
        public const string BuiltInKey = "sb_publishable_GVKT0vfvSYxtTTE_4gumYw_fOgbldAr";

        static readonly JavaScriptSerializer Js = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
        static string Dir { get { return Path.Combine(AppInfo.Dir, "suggestions"); } }
        static string MeFile { get { return Path.Combine(Dir, "moi.json"); } }
        static string ServerFile { get { return Path.Combine(Dir, "serveur.json"); } }
        static string AdminFile { get { return Path.Combine(Dir, "admin.bin"); } }
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("MyDashboard.Suggestions.Admin");

        public static string OverrideUrl, OverrideKey;   // tests : faux serveur local
        public static bool NoDisk;                       // tests : rien n'est écrit

        // ------------------------------------------------------------------ réglages locaux

        static Me me;
        public static Me Me
        {
            get
            {
                if (me == null) me = (NoDisk ? null : Json.Load<Me>(MeFile)) ?? new Me();
                if (string.IsNullOrEmpty(me.ClientId)) { me.ClientId = Guid.NewGuid().ToString(); SaveMe(); }
                return me;
            }
        }
        public static void SaveMe() { if (!NoDisk && me != null) Json.Save(MeFile, me); }

        static ServerConfig server;
        public static ServerConfig Server
        {
            get
            {
                if (server == null) server = (NoDisk ? null : Json.Load<ServerConfig>(ServerFile)) ?? new ServerConfig();
                return server;
            }
        }
        public static void SaveServer(string url, string key)
        {
            Server.Url = (url ?? "").Trim().TrimEnd('/'); Server.Key = (key ?? "").Trim();
            if (!NoDisk) Json.Save(ServerFile, server);
        }

        public static string Url { get { return OverrideUrl ?? (Server.Url.Length > 0 ? Server.Url : BuiltInUrl); } }
        public static string Key { get { return OverrideKey ?? (Server.Key.Length > 0 ? Server.Key : BuiltInKey); } }
        public static bool Configured { get { return Url.Length > 0 && Key.Length > 0; } }

        static string adminKey; static bool adminLoaded;
        public static string TestAdminKey;
        public static string AdminKey
        {
            get
            {
                if (TestAdminKey != null) return TestAdminKey;
                if (!adminLoaded)
                {
                    adminLoaded = true;
                    try { if (!NoDisk && File.Exists(AdminFile)) adminKey = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(AdminFile), Entropy, DataProtectionScope.CurrentUser)); } catch { adminKey = null; }
                }
                return adminKey;
            }
        }
        public static bool IsAdmin { get { return !string.IsNullOrEmpty(AdminKey); } }

        public static void SetAdminKey(string k)
        {
            adminKey = string.IsNullOrWhiteSpace(k) ? null : k.Trim(); adminLoaded = true;
            if (NoDisk) return;
            try
            {
                if (adminKey == null) { if (File.Exists(AdminFile)) File.Delete(AdminFile); }
                else { Directory.CreateDirectory(Dir); File.WriteAllBytes(AdminFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(adminKey), Entropy, DataProtectionScope.CurrentUser)); }
            }
            catch { }
        }

        // ------------------------------------------------------------------ HTTP

        static string Send(string method, string path, object body, string key, string contentType = "application/json", byte[] raw = null, string prefer = null)
        {
            var rq = (HttpWebRequest)WebRequest.Create(Url + path);
            rq.Method = method;
            rq.Timeout = 20000; rq.ReadWriteTimeout = 20000;
            rq.UserAgent = "MyDashboard/" + AppInfo.Version;
            rq.Headers["apikey"] = key;
            if (!key.StartsWith("sb_", StringComparison.Ordinal)) rq.Headers["Authorization"] = "Bearer " + key;   // anciennes clés (JWT)
            if (prefer != null) rq.Headers["Prefer"] = prefer;
            byte[] data = raw ?? (body != null ? Encoding.UTF8.GetBytes(Js.Serialize(body)) : null);
            try
            {
                if (data != null)
                {
                    rq.ContentType = contentType;
                    rq.ContentLength = data.Length;
                    using (var s = rq.GetRequestStream()) s.Write(data, 0, data.Length);
                }
                else if (method != "GET" && method != "DELETE") rq.ContentLength = 0;
                using (var r = (HttpWebResponse)rq.GetResponse())
                using (var sr = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch (WebException ex)
            {
                var er = ex.Response as HttpWebResponse;
                if (er == null) throw new Exception(ex.Status == WebExceptionStatus.Timeout ? "le serveur ne répond pas" : "pas de connexion au serveur (" + ex.Message + ")");
                string txt = "";
                try { using (var sr = new StreamReader(er.GetResponseStream(), Encoding.UTF8)) txt = sr.ReadToEnd(); } catch { }
                throw new Exception(ErrorText((int)er.StatusCode, txt));
            }
        }

        static string ErrorText(int code, string txt)
        {
            string msg = null;
            try
            {
                var d = Js.DeserializeObject(txt) as Dictionary<string, object>;
                if (d != null) foreach (var k in new[] { "message", "msg", "error_description", "error" }) if (d.ContainsKey(k) && d[k] != null) { msg = d[k].ToString(); break; }
            }
            catch { }
            if (code == 401 || code == 403) return "accès refusé par le serveur" + (msg != null ? " (" + msg + ")" : "");
            if (code == 404 && msg != null && msg.Contains("function")) return "la base n'est pas prête : le script supabase\\suggestions.sql n'a pas été lancé (" + msg + ")";
            return msg ?? ("erreur " + code);
        }

        /// <summary>Test seulement : lecture directe d'une table avec la clé publique (doit être refusée).</summary>
        internal static string RawGet(string path) { return Send("GET", path, null, Key); }

        static object Rpc(string fn, object args) { return Js.DeserializeObject(Send("POST", "/rest/v1/rpc/" + fn, args, Key)); }

        // ------------------------------------------------------------------ lire

        public static List<Sugg> List()
        {
            var arr = Rpc("list_suggestions", new Dictionary<string, object> { { "viewer", Me.ClientId } }) as IEnumerable;
            var l = new List<Sugg>();
            if (arr != null) foreach (var o in arr) { var d = o as Dictionary<string, object>; if (d != null) l.Add(ToSugg(d)); }
            return l;
        }

        public static List<SComment> Comments(long id)
        {
            var arr = Rpc("list_comments", new Dictionary<string, object> { { "sid", id }, { "viewer", Me.ClientId } }) as IEnumerable;
            var l = new List<SComment>();
            if (arr != null)
                foreach (var o in arr)
                {
                    var d = o as Dictionary<string, object>; if (d == null) continue;
                    l.Add(new SComment { Id = Long(d, "id"), Created = Date(d, "created_at"), Author = Str(d, "author"), Body = Str(d, "body"), IsAdmin = Bool(d, "is_admin"), Mine = Bool(d, "mine") });
                }
            return l;
        }

        public static Sugg ToSugg(Dictionary<string, object> d)
        {
            return new Sugg
            {
                Id = Long(d, "id"), Created = Date(d, "created_at"), Updated = Date(d, "updated_at"), LastComment = Date(d, "last_comment"),
                Author = Str(d, "author"), Kind = Str(d, "kind"), Module = Str(d, "module"), Title = Str(d, "title"), Body = Str(d, "body"),
                Image = d.ContainsKey("image") && d["image"] != null ? CleanImage(d["image"].ToString()) : null,
                Status = Str(d, "status"), Version = Str(d, "version"), AdminNote = Str(d, "admin_note"),
                Votes = (int)Long(d, "votes"), Comments = (int)Long(d, "comments"), Voted = Bool(d, "voted"), Mine = Bool(d, "mine")
            };
        }

        static string Str(Dictionary<string, object> d, string k) { object o; return d.TryGetValue(k, out o) && o != null ? o.ToString() : ""; }
        static long Long(Dictionary<string, object> d, string k) { object o; long v; return d.TryGetValue(k, out o) && o != null && long.TryParse(Convert.ToString(o, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0; }
        static bool Bool(Dictionary<string, object> d, string k) { object o; return d.TryGetValue(k, out o) && o is bool && (bool)o; }
        static DateTime Date(Dictionary<string, object> d, string k)
        {
            object o; DateTimeOffset t;
            if (d.TryGetValue(k, out o) && o != null && DateTimeOffset.TryParse(o.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return t.LocalDateTime;
            return DateTime.MinValue;
        }

        // ------------------------------------------------------------------ écrire

        public static long Add(string kind, string module, string title, string body, string image)
        {
            var r = Rpc("add_suggestion", new Dictionary<string, object> {
                { "p_author", Me.Pseudo }, { "p_author_id", Me.ClientId }, { "p_kind", kind }, { "p_module", module ?? "" },
                { "p_title", title }, { "p_body", body ?? "" }, { "p_image", image ?? "" } });
            return Convert.ToInt64(r, CultureInfo.InvariantCulture);
        }

        public static void Comment(long id, string body)
        {
            if (IsAdmin)
                Send("POST", "/rest/v1/comments", new Dictionary<string, object> { { "suggestion_id", id }, { "author", Me.Pseudo.Length > 0 ? Me.Pseudo : "Admin" }, { "author_id", Me.ClientId }, { "is_admin", true }, { "body", body } }, AdminKey, prefer: "return=minimal");
            else
                Rpc("add_comment", new Dictionary<string, object> { { "sid", id }, { "p_author", Me.Pseudo }, { "p_author_id", Me.ClientId }, { "p_body", body } });
        }

        /// <summary>true : je vote maintenant pour l'idée ; false : vote retiré.</summary>
        public static bool ToggleVote(long id)
        {
            var r = Rpc("toggle_vote", new Dictionary<string, object> { { "sid", id }, { "voter", Me.ClientId } });
            return r is bool && (bool)r;
        }

        public static bool DeleteOwn(long id)
        {
            var r = Rpc("delete_own_suggestion", new Dictionary<string, object> { { "sid", id }, { "p_author_id", Me.ClientId } });
            return r is bool && (bool)r;
        }

        public static bool DeleteOwnComment(long cid)
        {
            var r = Rpc("delete_own_comment", new Dictionary<string, object> { { "cid", cid }, { "p_author_id", Me.ClientId } });
            return r is bool && (bool)r;
        }

        /// <summary>Envoie une capture (JPEG ou PNG) ; renvoie son nom dans le stockage.</summary>
        public static string Upload(byte[] data, bool png)
        {
            var name = Guid.NewGuid().ToString("N") + (png ? ".png" : ".jpg");
            Send("POST", "/storage/v1/object/captures/" + name, null, Key, png ? "image/png" : "image/jpeg", data);
            return name;
        }

        public static string ImageUrl(string name) { name = CleanImage(name); return name == null ? null : Url + "/storage/v1/object/public/captures/" + name; }

        /// <summary>Le nom d'image d'une suggestion est écrit par celui qui la poste : seul le format fabriqué par l'appli
        /// (32 chiffres hexadécimaux + .jpg ou .png) est accepté. Sinon un nom comme « ../../rest/v1/suggestions?id=gt.0 »
        /// détournerait la suppression faite avec la clé d'administration vers une autre adresse du projet.</summary>
        public static string CleanImage(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            return System.Text.RegularExpressions.Regex.IsMatch(name, @"\A[0-9a-f]{32}\.(jpg|png)\z") ? name : null;
        }

        // ------------------------------------------------------------------ admin

        /// <summary>Vérifie qu'une clé est bien la clé secrète (elle seule peut lire les tables directement).</summary>
        public static bool CheckAdminKey(string key, out string error)
        {
            error = null;
            try { Send("GET", "/rest/v1/suggestions?select=id&limit=1", null, key.Trim()); return true; }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        public static void SetStatus(long id, string status, string version, string note)
        {
            Send("PATCH", "/rest/v1/suggestions?id=eq." + id, new Dictionary<string, object> {
                { "status", status }, { "version", version ?? "" }, { "admin_note", note ?? "" }, { "updated_at", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) } }, AdminKey, prefer: "return=minimal");
        }

        public static void Delete(Sugg s)
        {
            Send("DELETE", "/rest/v1/suggestions?id=eq." + s.Id, null, AdminKey, prefer: "return=minimal");
            if (CleanImage(s.Image) != null) try { Send("DELETE", "/storage/v1/object/captures/" + s.Image, null, AdminKey); } catch { }
        }

        public static void DeleteComment(long cid)
        {
            Send("DELETE", "/rest/v1/comments?id=eq." + cid, null, AdminKey, prefer: "return=minimal");
        }

        // ------------------------------------------------------------------ libellés

        public static readonly string[][] Statuses = {
            new[] { "nouvelle", "Nouvelle" }, new[] { "etude", "À l'étude" }, new[] { "prevue", "Prévue" }, new[] { "faite", "Faite" }, new[] { "refusee", "Pas retenue" } };
        public static readonly string[][] Kinds = { new[] { "idee", "Idée" }, new[] { "amelioration", "Amélioration" }, new[] { "bug", "Bug" } };

        public static string StatusLabel(string s) { var x = Statuses.FirstOrDefault(a => a[0] == s); return x != null ? x[1] : s; }
        public static string KindLabel(string s) { var x = Kinds.FirstOrDefault(a => a[0] == s); return x != null ? x[1] : s; }
    }
}
