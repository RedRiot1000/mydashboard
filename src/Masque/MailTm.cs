using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace MyDashboard.MasqueApp
{
    public class MailMsg
    {
        public string Id, FromName, FromAddr, Subject, Intro, Text, Html;
        public DateTime Date;
        public bool Full;
        public string Code, Link;
        public bool LinkIsConfirm;
    }

    public class MailBox
    {
        public string Address, Password, AccountId, Token;
    }

    // Client minimal de l'API publique mail.tm (boîtes e-mail jetables gratuites)
    public static class MailTm
    {
        const string Api = "https://api.mail.tm";
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };

        static MailTm()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }

        public class ApiError : Exception
        {
            public int Status;
            public ApiError(int status, string msg) : base(msg) { Status = status; }
        }

        static object Req(string method, string path, object body, string token)
        {
            for (int attempt = 0; ; attempt++)
            {
                var r = (HttpWebRequest)WebRequest.Create(Api + path);
                r.Method = method;
                r.Accept = "application/json";
                r.UserAgent = "Masque/" + MasqueInfo.Version;
                r.Timeout = 20000;
                if (token != null) r.Headers["Authorization"] = "Bearer " + token;
                if (body != null)
                {
                    var b = Encoding.UTF8.GetBytes(Json.Serialize(body));
                    r.ContentType = "application/json";
                    r.ContentLength = b.Length;
                    using (var s = r.GetRequestStream()) s.Write(b, 0, b.Length);
                }
                try
                {
                    using (var resp = (HttpWebResponse)r.GetResponse())
                    using (var rd = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        var txt = rd.ReadToEnd();
                        return string.IsNullOrWhiteSpace(txt) ? null : Json.DeserializeObject(txt);
                    }
                }
                catch (WebException ex)
                {
                    var resp = ex.Response as HttpWebResponse;
                    if (resp == null) throw new ApiError(0, "Pas de connexion à mail.tm (" + ex.Status + ")");
                    int code = (int)resp.StatusCode;
                    string txt = "";
                    try { using (var rd = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) txt = rd.ReadToEnd(); } catch { }
                    if (code >= 500 && attempt < 2) { Thread.Sleep(1500); continue; }
                    if (code == 429) throw new ApiError(429, "mail.tm limite le nombre de requêtes, patiente un peu");
                    throw new ApiError(code, "mail.tm a répondu " + code + (txt.Length > 0 && txt.Length < 300 ? " : " + txt : ""));
                }
            }
        }

        static Dictionary<string, object> D(object o) { return o as Dictionary<string, object> ?? new Dictionary<string, object>(); }
        static string S(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? v.ToString() : ""; }
        static IEnumerable<Dictionary<string, object>> Members(object o)
        {
            var arr = D(o).ContainsKey("hydra:member") ? D(o)["hydra:member"] as IEnumerable : o as IEnumerable;
            if (arr == null) yield break;
            foreach (var x in arr) { var d = x as Dictionary<string, object>; if (d != null) yield return d; }
        }

        static string domainCache;
        static DateTime domainAt;

        public static string Domain()
        {
            if (domainCache != null && DateTime.Now - domainAt < TimeSpan.FromMinutes(30)) return domainCache;
            foreach (var d in Members(Req("GET", "/domains", null, null)))
                if (S(d, "isActive") == "True" && S(d, "domain").Length > 0) { domainCache = S(d, "domain"); domainAt = DateTime.Now; return domainCache; }
            throw new ApiError(0, "Aucun domaine disponible sur mail.tm");
        }

        public static MailBox Create(Func<string> localPart)
        {
            var domain = Domain();
            var pw = Gen.Password(20, false);
            for (int i = 0; ; i++)
            {
                var addr = localPart() + "@" + domain;
                try
                {
                    var acc = D(Req("POST", "/accounts", new Dictionary<string, object> { { "address", addr }, { "password", pw } }, null));
                    var mb = new MailBox { Address = S(acc, "address"), Password = pw, AccountId = S(acc, "id") };
                    if (mb.Address.Length == 0) mb.Address = addr;
                    mb.Token = Token(mb.Address, pw);
                    return mb;
                }
                catch (ApiError e)
                {
                    if (e.Status == 422 && i < 4) continue;   // adresse déjà prise : on retente
                    throw;
                }
            }
        }

        public static string Token(string address, string password)
        {
            var t = D(Req("POST", "/token", new Dictionary<string, object> { { "address", address }, { "password", password } }, null));
            var tok = S(t, "token");
            if (tok.Length == 0) throw new ApiError(0, "Connexion à la boîte refusée");
            return tok;
        }

        public static List<MailMsg> List(string token)
        {
            var l = new List<MailMsg>();
            foreach (var m in Members(Req("GET", "/messages?page=1", null, token)))
            {
                var from = D(m.ContainsKey("from") ? m["from"] : null);
                var msg = new MailMsg { Id = S(m, "id"), Subject = S(m, "subject"), Intro = S(m, "intro"), FromName = S(from, "name"), FromAddr = S(from, "address") };
                DateTime d;
                msg.Date = DateTime.TryParse(S(m, "createdAt"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d) ? d.ToLocalTime() : DateTime.Now;
                l.Add(msg);
            }
            return l.OrderByDescending(x => x.Date).ToList();
        }

        public static void Fill(string token, MailMsg msg)
        {
            var m = D(Req("GET", "/messages/" + msg.Id, null, token));
            msg.Text = S(m, "text");
            var html = new StringBuilder();
            var arr = m.ContainsKey("html") ? m["html"] as IEnumerable : null;
            if (arr != null && !(arr is string)) foreach (var h in arr) html.Append(h);
            msg.Html = html.ToString();
            if (msg.Text.Trim().Length == 0 && msg.Html.Length > 0) msg.Text = HtmlToText(msg.Html);
            Analyse(msg);
            msg.Full = true;
        }

        public static void DeleteAccount(string address, string password, string accountId)
        {
            var tok = Token(address, password);
            if (string.IsNullOrEmpty(accountId))
                accountId = S(D(Req("GET", "/me", null, tok)), "id");
            Req("DELETE", "/accounts/" + accountId, null, tok);
        }

        // ---------------------------------------------------------- analyse du mail

        static readonly string[] ConfirmWords = { "verif", "confirm", "activ", "valid", "token", "register", "signup", "sign-up", "inscription", "welcome", "magic", "login", "auth" };

        internal static void Analyse(MailMsg m)
        {
            // Liens : ceux du HTML (href) et du texte
            var links = new List<string>();
            foreach (Match x in Regex.Matches(m.Html ?? "", "href\\s*=\\s*[\"']([^\"']+)[\"']", RegexOptions.IgnoreCase))
                links.Add(WebUtility.HtmlDecode(x.Groups[1].Value));
            foreach (Match x in Regex.Matches(m.Text ?? "", "https?://[^\\s<>\"')\\]]+"))
                links.Add(x.Value);
            links = links.Where(u => u.StartsWith("http", StringComparison.OrdinalIgnoreCase)).Distinct().ToList();
            var confirm = links.FirstOrDefault(u => ConfirmWords.Any(w => u.ToLowerInvariant().Contains(w))
                && !u.ToLowerInvariant().Contains("unsubscribe") && !u.ToLowerInvariant().Contains("desinscri"));
            m.LinkIsConfirm = confirm != null;
            m.Link = confirm ?? links.FirstOrDefault(u => !u.ToLowerInvariant().Contains("unsubscribe"));

            // Code de vérification : 6 chiffres en priorité, sinon 4 à 8 (en évitant les années)
            var hay = (m.Subject ?? "") + "\n" + (m.Text ?? "");
            var nums = Regex.Matches(hay, "(?<![\\d/#.,:-])(\\d{4,8})(?![\\d/.,:]\\d)").Cast<Match>().Select(x => x.Groups[1].Value).ToList();
            m.Code = nums.FirstOrDefault(n => n.Length == 6)
                ?? nums.FirstOrDefault(n => !(n.Length == 4 && (n.StartsWith("19") || n.StartsWith("20"))));
        }

        public static string HtmlToText(string html)
        {
            var s = Regex.Replace(html, "<(script|style|head)[^>]*>.*?</\\1>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            s = Regex.Replace(s, "<a [^>]*href\\s*=\\s*[\"']([^\"']+)[\"'][^>]*>(.*?)</a>", "$2 [$1]", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            s = Regex.Replace(s, "<(br|/p|/div|/tr|/h\\d|/li)[^>]*>", "\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, "<[^>]+>", "");
            s = WebUtility.HtmlDecode(s);
            s = Regex.Replace(s, "[ \\t\\u00A0]+", " ");
            s = Regex.Replace(s, "\\s*\\n\\s*(\\n\\s*)+", "\n\n");
            return s.Trim();
        }
    }
}

namespace MyDashboard.MasqueApp
{
    // Service de secours : Guerrilla Mail (pas de compte, adresse dispo tout de suite).
    // Le « jeton » est le sid_token de la session ; l'adresse se restaure à partir de sa partie locale.
    public static class Guerrilla
    {
        const string Api = "https://api.guerrillamail.com/ajax.php";
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };

        static Dictionary<string, object> Get(string query)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var r = (HttpWebRequest)WebRequest.Create(Api + "?" + query);
            r.Accept = "application/json";
            r.UserAgent = "Masque/" + MasqueInfo.Version;
            r.Timeout = 20000;
            try
            {
                using (var resp = (HttpWebResponse)r.GetResponse())
                using (var rd = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    return Json.DeserializeObject(rd.ReadToEnd()) as Dictionary<string, object> ?? new Dictionary<string, object>();
            }
            catch (WebException ex)
            {
                var resp = ex.Response as HttpWebResponse;
                throw new MailTm.ApiError(resp == null ? 0 : (int)resp.StatusCode, "Guerrilla Mail ne répond pas (" + ex.Status + ")");
            }
        }

        static string S(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? v.ToString() : ""; }

        // Ouvre une session et choisit l'adresse <local>@… ; renvoie l'adresse et le sid
        public static MailBox Open(string local)
        {
            var a = Get("f=get_email_address&lang=fr");
            var sid = S(a, "sid_token");
            if (sid.Length == 0) throw new MailTm.ApiError(0, "Guerrilla Mail : session refusée");
            var b = Get("f=set_email_user&lang=fr&email_user=" + Uri.EscapeDataString(local) + "&sid_token=" + Uri.EscapeDataString(sid));
            var addr = S(b, "email_addr");
            if (addr.Length == 0) addr = S(a, "email_addr");
            var sid2 = S(b, "sid_token");
            return new MailBox { Address = addr, Token = sid2.Length > 0 ? sid2 : sid, AccountId = local };
        }

        public static List<MailMsg> List(string sid)
        {
            var d = Get("f=check_email&seq=0&sid_token=" + Uri.EscapeDataString(sid));
            var l = new List<MailMsg>();
            var arr = d.ContainsKey("list") ? d["list"] as IEnumerable : null;
            if (arr == null) throw new MailTm.ApiError(401, "Session Guerrilla Mail expirée");
            foreach (var x in arr)
            {
                var m = x as Dictionary<string, object>;
                if (m == null) continue;
                var from = S(m, "mail_from");
                if (from.Equals("no-reply@guerrillamail.com", StringComparison.OrdinalIgnoreCase)) continue;   // mail de bienvenue
                long ts; long.TryParse(S(m, "mail_timestamp"), out ts);
                l.Add(new MailMsg
                {
                    Id = S(m, "mail_id"), FromAddr = from, FromName = "", Subject = WebUtility.HtmlDecode(S(m, "mail_subject")),
                    Intro = WebUtility.HtmlDecode(S(m, "mail_excerpt")),
                    Date = ts > 0 ? new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(ts).ToLocalTime() : DateTime.Now
                });
            }
            return l.OrderByDescending(x => x.Date).ToList();
        }

        public static void Fill(string sid, MailMsg msg)
        {
            var d = Get("f=fetch_email&email_id=" + Uri.EscapeDataString(msg.Id) + "&sid_token=" + Uri.EscapeDataString(sid));
            var body = S(d, "mail_body");
            bool html = body.IndexOf('<') >= 0 && Regex.IsMatch(body, "</?(html|body|div|p|br|a|table|pre|span)\\b", RegexOptions.IgnoreCase);
            msg.Html = html ? body : "";
            msg.Text = html ? MailTm.HtmlToText(body) : WebUtility.HtmlDecode(body);
            MailTm.Analyse(msg);
            msg.Full = true;
        }

        public static void Forget(string sid, string address)
        {
            try { Get("f=forget_me&email_addr=" + Uri.EscapeDataString(address) + "&sid_token=" + Uri.EscapeDataString(sid)); } catch { }
        }
    }

    // Aiguillage selon le service de la boîte : "tm" (mail.tm) ou "gm" (Guerrilla Mail)
    public static class Mail
    {
        public static List<MailMsg> List(string mode, string tok) { return mode == "gm" ? Guerrilla.List(tok) : MailTm.List(tok); }
        public static void Fill(string mode, string tok, MailMsg m) { if (mode == "gm") Guerrilla.Fill(tok, m); else MailTm.Fill(tok, m); }
        public static string Login(Identity id)
        {
            if (id.EmailMode == "gm")
            {
                var local = !string.IsNullOrEmpty(id.MailId) ? id.MailId : id.Email.Split('@')[0];
                return Guerrilla.Open(local).Token;
            }
            return MailTm.Token(id.Email, id.MailPw);
        }
        public static bool HasBox(Identity id) { return id.EmailMode == "gm" ? !string.IsNullOrEmpty(id.Email) : id.EmailMode == "tm" && !string.IsNullOrEmpty(id.MailPw); }
        public static void Delete(Identity id)
        {
            if (id.EmailMode == "gm") { var tok = Login(id); Guerrilla.Forget(tok, id.Email); }
            else if (id.EmailMode == "tm") MailTm.DeleteAccount(id.Email, id.MailPw, id.MailId);
        }
    }
}
