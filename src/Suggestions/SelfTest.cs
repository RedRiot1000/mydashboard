using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyDashboard.SuggestionsApp
{
    /// <summary>
    /// --suggestions-test rapport.txt : tout le parcours (proposer, voter, commenter, admin, captures, alertes)
    /// contre un faux Supabase local qui applique les mêmes règles que supabase\suggestions.sql. Rien n'est écrit sur le disque.
    /// </summary>
    public static class SelfTest
    {
        const string Pub = "sb_publishable_test", Secret = "sb_secret_test";

        class S { public long Id; public string Created, Updated, Author, AuthorId, Kind, Module, Title, Body, Image, Status = "nouvelle", Version = "", Note = ""; }
        class C { public long Id, Sid; public string Created, Author, AuthorId, Body; public bool Admin; }

        static readonly List<S> sugg = new List<S>();
        static readonly List<C> com = new List<C>();
        static readonly HashSet<string> votes = new HashSet<string>();
        static readonly Dictionary<string, int> uploads = new Dictionary<string, int>();
        static long nextS = 1, nextC = 1;
        static readonly List<string> log = new List<string>();
        static readonly JavaScriptSerializer Js = new JavaScriptSerializer();

        public static void Run(string report)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var th = new Thread(() => Serve(listener)) { IsBackground = true }; th.Start();
            try
            {
                Api.NoDisk = true;
                Api.OverrideUrl = "http://127.0.0.1:" + port; Api.OverrideKey = Pub;
                Api.Me.Pseudo = "Léo";
                var leo = Api.Me.ClientId;

                // ---- proposer
                long id1 = Api.Add("idee", "Notes", "Exporter les tableaux en PDF", "Avec la grille.", null);
                long id2 = Api.Add("bug", "Colis", "Barre bloquée à 99 %", "", null);
                var l = Api.List();
                check(l.Count == 2 && l.All(s => s.Mine && s.Voted && s.Votes == 1), "Deux idées proposées, on vote d'office pour les siennes");
                check(log.Any(x => x.StartsWith("POST /rest/v1/rpc/add_suggestion") && x.Contains("apikey=" + Pub) && x.Contains("auth=-")), "Clé publique envoyée dans « apikey » seulement (nouvelles clés sb_)");

                // ---- un autre pote
                Api.Me.ClientId = Guid.NewGuid().ToString(); Api.Me.Pseudo = "Mathis";
                l = Api.List();
                check(l.All(s => !s.Mine && !s.Voted), "Vu par un autre : pas « à moi », pas voté");
                check(Api.ToggleVote(id1) && Api.List().First(s => s.Id == id1).Votes == 2, "Vote ajouté (2 votes)");
                check(!Api.ToggleVote(id1) && Api.List().First(s => s.Id == id1).Votes == 1, "Re-clic : vote retiré");
                Api.ToggleVote(id1);
                check(!Api.DeleteOwn(id2) && Api.List().Any(s => s.Id == id2), "Impossible de retirer l'idée d'un autre");
                Api.Comment(id1, "Oui, et en PNG aussi !");
                var cm = Api.Comments(id1);
                check(cm.Count == 1 && cm[0].Author == "Mathis" && cm[0].Mine && !cm[0].IsAdmin, "Commentaire envoyé et relu");
                var mathis = Api.Me.ClientId;

                // ---- capture
                var bmp = new RenderTargetBitmap(2400, 1300, 96, 96, PixelFormats.Pbgra32);
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen()) { dc.DrawRectangle(new LinearGradientBrush(Colors.Orange, Colors.Purple, 30), null, new System.Windows.Rect(0, 0, 2400, 1300)); }
                bmp.Render(dv);
                var jpg = SuggPage.Jpeg(bmp);
                var dec = BitmapDecoder.Create(new MemoryStream(jpg), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                check(jpg.Length < 1900 * 1024 && dec.Frames[0].PixelWidth == 1600, "Capture réduite : " + dec.Frames[0].PixelWidth + " px, " + jpg.Length / 1024 + " Ko en JPEG");
                var name = Api.Upload(jpg, false);
                long id3 = Api.Add("amelioration", "Trafic réseau", "Historique du débit", "Graphique.", name);
                check(uploads.ContainsKey(name) && Api.List().First(s => s.Id == id3).Image == name && Api.ImageUrl(name).EndsWith("/storage/v1/object/public/captures/" + name), "Capture envoyée et liée à l'idée");

                // ---- alertes
                var known = new Dictionary<string, string>();
                Api.Me.ClientId = leo; Api.Me.Pseudo = "Léo";
                var first = Changes.Diff(known, Api.List(), false, true);
                check(first.Count == 0 && known.Count == 3, "Première lecture : rien signalé, état retenu");

                // ---- admin
                Api.TestAdminKey = null;
                string err;
                check(!Api.CheckAdminKey(Pub, out err), "La clé publique n'ouvre pas le mode admin (« " + err + " »)");
                check(Api.CheckAdminKey(Secret, out err), "La clé secrète ouvre le mode admin");
                Api.TestAdminKey = Secret;
                Api.SetStatus(id1, "prevue", "0.3.9", "Je le fais bientôt.");
                Api.Comment(id1, "C'est noté !");
                Api.TestAdminKey = null;
                var after = Api.List();
                var s1 = after.First(s => s.Id == id1);
                check(s1.Status == "prevue" && s1.Version == "0.3.9" && s1.AdminNote.Length > 0 && s1.Comments == 2, "Statut, version et réponse de l'admin enregistrés");
                check(Api.Comments(id1).Count(c => c.IsAdmin) == 1, "Réponse marquée « admin »");
                var notes = Changes.Diff(known, after, false, false);
                check(notes.Any(n => n.Title == "Ta suggestion a avancé" && n.Text.Contains("Prévue (version 0.3.9)")) && notes.Any(n => n.Title.Contains("commentaire")), "Alertes de Léo : « " + string.Join(" / ", notes.Select(n => n.Title + " " + n.Text)) + " »");
                check(Changes.Diff(known, after, false, false).Count == 0, "Pas d'alerte en double");
                var adminKnown = new Dictionary<string, string>();
                Api.Me.ClientId = Guid.NewGuid().ToString();   // l'admin n'est l'auteur d'aucune de ces idées
                var seenByAdmin = Api.List();
                Api.Me.ClientId = leo;
                Changes.Diff(adminKnown, seenByAdmin.Skip(2).ToList(), true, true);
                var an = Changes.Diff(adminKnown, seenByAdmin, true, false);
                check(an.Count(n => n.Title.StartsWith("Nouvelle suggestion")) == 2, "L'admin est prévenu des nouvelles idées (" + an.Count + ")");

                // ---- retirer / supprimer
                check(!Api.DeleteOwn(id1), "Idée déjà prise en main par l'admin : l'auteur ne peut plus la retirer");
                check(Api.DeleteOwn(id2) && !Api.List().Any(s => s.Id == id2), "Idée encore « nouvelle » retirée par son auteur");
                Api.Me.ClientId = mathis;
                var mine = Api.Comments(id1).First(c => c.Mine);
                check(Api.DeleteOwnComment(mine.Id) && Api.Comments(id1).Count == 1, "Commentaire retiré par son auteur");
                Api.TestAdminKey = Secret;
                Api.Delete(Api.List().First(s => s.Id == id3));
                Api.TestAdminKey = null;
                check(!Api.List().Any(s => s.Id == id3) && !uploads.ContainsKey(name), "L'admin supprime une idée et sa capture");

                // ---- erreurs
                Api.Me.ClientId = Guid.NewGuid().ToString();
                Exception boom = null;
                for (int k = 0; k < 11 && boom == null; k++) try { Api.Add("idee", "", "Spam " + k, "", null); } catch (Exception ex) { boom = ex; }
                check(boom != null && boom.Message.Contains("Trop de suggestions"), "Limite anti-spam : « " + (boom == null ? "" : boom.Message) + " »");
                Api.OverrideUrl = "http://127.0.0.1:1";
                try { Api.List(); check(false, "Serveur absent"); } catch (Exception ex) { check(ex.Message.StartsWith("pas de connexion"), "Serveur absent : « " + ex.Message + " »"); }
            }
            catch (Exception ex) { ko++; sb.AppendLine("EXCEPTION " + ex); }
            finally { try { listener.Stop(); } catch { } Api.OverrideUrl = null; Api.OverrideKey = null; Api.TestAdminKey = null; }
            File.WriteAllText(report, ok + " OK, " + ko + " échec(s)\r\n\r\n" + sb, new UTF8Encoding(false));
        }

        // ================================================================== faux Supabase

        static void Serve(TcpListener l)
        {
            while (true)
            {
                TcpClient c;
                try { c = l.AcceptTcpClient(); } catch { return; }
                try { using (c) Handle(c.GetStream()); } catch { }
            }
        }

        static void Handle(NetworkStream ns)
        {
            var head = new StringBuilder();
            int b; var last4 = "";
            while ((b = ns.ReadByte()) >= 0)
            {
                head.Append((char)b);
                last4 = (last4 + (char)b); if (last4.Length > 4) last4 = last4.Substring(1);
                if (last4 == "\r\n\r\n") break;
            }
            var lines = head.ToString().Split(new[] { "\r\n" }, StringSplitOptions.None);
            var first = lines[0].Split(' ');
            string method = first[0], path = first[1];
            var hd = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in lines.Skip(1)) { int i = x.IndexOf(':'); if (i > 0) hd[x.Substring(0, i).Trim()] = x.Substring(i + 1).Trim(); }
            int len = hd.ContainsKey("Content-Length") ? int.Parse(hd["Content-Length"]) : 0;
            var body = new byte[len]; int got = 0;
            while (got < len) { int n = ns.Read(body, got, len - got); if (n <= 0) break; got += n; }
            string key = hd.ContainsKey("apikey") ? hd["apikey"] : "";
            lock (log) log.Add(method + " " + path + " apikey=" + key + " auth=" + (hd.ContainsKey("Authorization") ? "oui" : "-"));
            int code = 200; string resp;
            try { resp = Route(method, path, key, body, out code); }
            catch (Exception ex) { code = 400; resp = Js.Serialize(new Dictionary<string, object> { { "message", ex.Message } }); }
            var rb = Encoding.UTF8.GetBytes(resp ?? "");
            var h = Encoding.ASCII.GetBytes("HTTP/1.1 " + code + " X\r\nContent-Type: application/json\r\nContent-Length: " + rb.Length + "\r\nConnection: close\r\n\r\n");
            ns.Write(h, 0, h.Length); ns.Write(rb, 0, rb.Length);
        }

        static string Now() { return DateTimeOffset.UtcNow.ToString("o", CultureInfo.InvariantCulture); }
        static string Q(Dictionary<string, object> d, string k) { return d.ContainsKey(k) && d[k] != null ? Convert.ToString(d[k], CultureInfo.InvariantCulture) : ""; }

        static string Route(string method, string path, string key, byte[] body, out int code)
        {
            code = 200;
            bool admin = key == Secret;
            if (key != Pub && key != Secret) { code = 401; return "{\"message\":\"Invalid API key\"}"; }
            if (path.StartsWith("/storage/v1/object/captures/"))
            {
                var name = path.Substring("/storage/v1/object/captures/".Length);
                lock (uploads)
                {
                    if (method == "POST") { if (body.Length > 2097152) { code = 413; return "{\"message\":\"too big\"}"; } uploads[name] = body.Length; return "{\"Key\":\"captures/" + name + "\"}"; }
                    if (method == "DELETE" && admin) { uploads.Remove(name); return "[]"; }
                }
                code = 403; return "{\"message\":\"denied\"}";
            }
            var d = body.Length > 0 ? Js.DeserializeObject(Encoding.UTF8.GetString(body)) as Dictionary<string, object> : new Dictionary<string, object>();
            lock (sugg)
            {
                if (path.StartsWith("/rest/v1/rpc/"))
                {
                    var fn = path.Substring(13);
                    if (fn == "list_suggestions")
                    {
                        var v = Q(d, "viewer");
                        return Js.Serialize(sugg.OrderByDescending(s => s.Id).Select(s => new Dictionary<string, object> {
                            { "id", s.Id }, { "created_at", s.Created }, { "updated_at", s.Updated }, { "author", s.Author }, { "kind", s.Kind }, { "module", s.Module },
                            { "title", s.Title }, { "body", s.Body }, { "image", s.Image }, { "status", s.Status }, { "version", s.Version }, { "admin_note", s.Note },
                            { "votes", votes.Count(x => x.StartsWith(s.Id + "|")) }, { "comments", com.Count(c => c.Sid == s.Id) }, { "last_comment", null },
                            { "voted", votes.Contains(s.Id + "|" + v) }, { "mine", s.AuthorId == v } }).ToList());
                    }
                    if (fn == "list_comments")
                    {
                        long sid = long.Parse(Q(d, "sid")); var v = Q(d, "viewer");
                        return Js.Serialize(com.Where(c => c.Sid == sid).Select(c => new Dictionary<string, object> { { "id", c.Id }, { "created_at", c.Created }, { "author", c.Author }, { "is_admin", c.Admin }, { "body", c.Body }, { "mine", c.AuthorId == v } }).ToList());
                    }
                    if (fn == "add_suggestion")
                    {
                        var aid = Q(d, "p_author_id");
                        if (sugg.Count(s => s.AuthorId == aid) >= 10) throw new Exception("Trop de suggestions d'un coup : réessaie dans une heure.");
                        var t = Q(d, "p_title").Trim();
                        if (t.Length < 3 || t.Length > 120) throw new Exception("new row violates check constraint");
                        var ns = new S { Id = nextS++, Created = Now(), Updated = Now(), Author = Q(d, "p_author"), AuthorId = aid, Kind = Q(d, "p_kind"), Module = Q(d, "p_module"), Title = t, Body = Q(d, "p_body"), Image = Q(d, "p_image").Length > 0 ? Q(d, "p_image") : null };
                        sugg.Add(ns); votes.Add(ns.Id + "|" + aid);
                        return ns.Id.ToString();
                    }
                    if (fn == "add_comment")
                    {
                        var c = new C { Id = nextC++, Sid = long.Parse(Q(d, "sid")), Created = Now(), Author = Q(d, "p_author"), AuthorId = Q(d, "p_author_id"), Body = Q(d, "p_body") };
                        com.Add(c); return c.Id.ToString();
                    }
                    if (fn == "toggle_vote")
                    {
                        var k = Q(d, "sid") + "|" + Q(d, "voter");
                        if (votes.Remove(k)) return "false";
                        votes.Add(k); return "true";
                    }
                    if (fn == "delete_own_suggestion")
                    {
                        long sid = long.Parse(Q(d, "sid"));
                        var s = sugg.FirstOrDefault(x => x.Id == sid && x.AuthorId == Q(d, "p_author_id") && x.Status == "nouvelle");
                        if (s == null) return "false";
                        sugg.Remove(s); com.RemoveAll(c => c.Sid == sid); votes.RemoveWhere(x => x.StartsWith(sid + "|"));
                        return "true";
                    }
                    if (fn == "delete_own_comment")
                    {
                        long cid = long.Parse(Q(d, "cid"));
                        return com.RemoveAll(c => c.Id == cid && c.AuthorId == Q(d, "p_author_id") && !c.Admin) > 0 ? "true" : "false";
                    }
                    code = 404; return "{\"message\":\"Could not find the function public." + fn + "\"}";
                }
                // accès direct aux tables : la clé secrète seulement
                if (!admin) { code = 401; return "{\"message\":\"permission denied for table suggestions\"}"; }
                if (path.StartsWith("/rest/v1/suggestions?select=id")) return "[]";
                if (path.StartsWith("/rest/v1/suggestions?id=eq."))
                {
                    long id = long.Parse(path.Substring(path.IndexOf("eq.") + 3));
                    var s = sugg.FirstOrDefault(x => x.Id == id);
                    if (method == "PATCH" && s != null) { s.Status = Q(d, "status"); s.Version = Q(d, "version"); s.Note = Q(d, "admin_note"); s.Updated = Now(); }
                    if (method == "DELETE" && s != null) { sugg.Remove(s); com.RemoveAll(c => c.Sid == id); }
                    code = 204; return "";
                }
                if (path == "/rest/v1/comments" && method == "POST")
                {
                    com.Add(new C { Id = nextC++, Sid = Convert.ToInt64(d["suggestion_id"]), Created = Now(), Author = Q(d, "author"), AuthorId = Q(d, "author_id"), Body = Q(d, "body"), Admin = d.ContainsKey("is_admin") && (bool)d["is_admin"] });
                    code = 201; return "";
                }
                if (path.StartsWith("/rest/v1/comments?id=eq.") && method == "DELETE")
                {
                    long id = long.Parse(path.Substring(path.IndexOf("eq.") + 3));
                    com.RemoveAll(c => c.Id == id); code = 204; return "";
                }
            }
            code = 404; return "{\"message\":\"not found\"}";
        }
    }
}
