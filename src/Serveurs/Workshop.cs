using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MyDashboard.ServeursApp
{
    /// <summary>Un mod du Workshop Steam ajouté à un serveur (par son numéro).</summary>
    public class WorkshopMod
    {
        public string Id, Title;
        public bool On = true;
        public DateTime Added;
        public DateTime? Updated;   // dernier téléchargement (jeux où MyDashboard télécharge)
    }

    /// <summary>Mods du Workshop Steam : la liste est gardée par serveur, puis écrite dans les fichiers que le jeu attend.</summary>
    public static class Workshop
    {
        /// <summary>Numéro du mod dans un lien du Workshop ou un numéro tapé. null si pas reconnu.</summary>
        public static string ParseId(string text)
        {
            text = (text ?? "").Trim();
            var m = Regex.Match(text, @"[?&]id=(\d{6,})");
            if (m.Success) return m.Groups[1].Value;
            m = Regex.Match(text, @"^(?:workshop-)?(\d{6,})$");
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>Plusieurs numéros ou liens d'un coup (séparés par espaces, virgules, retours à la ligne).</summary>
        public static List<string> ParseIds(string text)
        {
            var l = new List<string>();
            foreach (var part in (text ?? "").Split(new[] { ' ', ',', ';', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var id = ParseId(part);
                if (id != null && !l.Contains(id)) l.Add(id);
            }
            return l;
        }

        /// <summary>Réponse de Steam (GetPublishedFileDetails) : titre et numéro du jeu. Faux si le mod n'existe pas.</summary>
        public static bool ParseInfo(string json, out string title, out int app)
        {
            title = null; app = 0;
            try
            {
                var d = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json) as Dictionary<string, object>;
                var resp = d == null ? null : d["response"] as Dictionary<string, object>;
                var arr = resp == null || !resp.ContainsKey("publishedfiledetails") ? null : resp["publishedfiledetails"] as object[];
                var f = arr == null || arr.Length == 0 ? null : arr[0] as Dictionary<string, object>;
                if (f == null || !f.ContainsKey("result") || Convert.ToInt32(f["result"]) != 1) return false;
                object v;
                if (f.TryGetValue("title", out v)) title = Convert.ToString(v);
                if (f.TryGetValue("consumer_app_id", out v)) app = Convert.ToInt32(v);
                return true;
            }
            catch { return false; }
        }

        /// <summary>Demande à Steam le titre du mod (sans compte). Renvoie null ou le problème.</summary>
        public static string FetchInfo(string id, out string title, out int app)
        {
            title = null; app = 0;
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var rq = (HttpWebRequest)WebRequest.Create("https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/");
                rq.Method = "POST"; rq.Timeout = 20000; rq.ContentType = "application/x-www-form-urlencoded"; rq.UserAgent = "MyDashboard/" + AppInfo.Version;
                var body = Encoding.ASCII.GetBytes("itemcount=1&publishedfileids%5B0%5D=" + id);
                using (var s = rq.GetRequestStream()) s.Write(body, 0, body.Length);
                string json;
                using (var rs = rq.GetResponse()) using (var sr = new StreamReader(rs.GetResponseStream())) json = sr.ReadToEnd();
                return ParseInfo(json, out title, out app) ? null : "ce numéro n'est pas un mod du Workshop";
            }
            catch (Exception ex) { return "Steam ne répond pas (" + ex.Message + ")"; }
        }

        /// <summary>Là où SteamCMD pose un mod téléchargé.</summary>
        public static string ContentDir(int app, string id) { return Path.Combine(Servers.SteamCmdDir, "steamapps", "workshop", "content", app.ToString(), id); }

        /// <summary>Télécharge (ou met à jour) des mods par SteamCMD, sans compte. Renvoie null ou le problème.</summary>
        public static string Download(ServerEntry e, int app, IEnumerable<string> ids, Action<string> log)
        {
            var list = ids.ToList();
            if (list.Count == 0) return null;
            string sc = Servers.SteamCmdDir, exe = Path.Combine(sc, "steamcmd.exe");
            if (!File.Exists(exe)) return "SteamCMD n'est pas encore là : installe d'abord le serveur";
            var r = Servers.Rt(e.Id);
            var missing = new List<string>();
            foreach (var id in list)
            {
                if (log != null) log("Téléchargement du mod " + id + "…");
                // un mod par appel : un échec n'arrête pas les autres, et SteamCMD se remet seul d'un délai dépassé au deuxième essai
                for (int essai = 1; essai <= 2; essai++)
                {
                    Servers.RunSteamCmd(exe, "+login anonymous +workshop_download_item " + app + " " + id + " +quit", sc, r, x => { });
                    if (HasFiles(ContentDir(app, id))) break;
                }
                if (!HasFiles(ContentDir(app, id))) missing.Add(id);
            }
            r.Progress = -1; r.ProgressText = null;
            return missing.Count == 0 ? null : "pas téléchargé : " + string.Join(", ", missing) + " (mod privé, retiré, ou Steam qui refuse sans compte)";
        }

        static bool HasFiles(string dir)
        {
            try { return Directory.Exists(dir) && Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Any(); } catch { return false; }
        }

        /// <summary>Écrit la liste dans les fichiers du jeu (rien si le jeu n'en a pas besoin).</summary>
        public static void Apply(ServerEntry e)
        {
            var d = Mods.Def(e.Game);
            if (d != null && d.WorkshopApply != null) d.WorkshopApply(e);
        }

        /// <summary>Ajoute un ou plusieurs mods (liens ou numéros). Renvoie null ou le problème ; « added » dit combien sont entrés.</summary>
        public static string Add(ServerEntry e, string text, Action<string> log, out int added)
        {
            added = 0;
            var d = Mods.Def(e.Game);
            if (d == null || d.WorkshopApp == 0) return "ce jeu n'a pas de mods du Workshop";
            var ids = ParseIds(text);
            if (ids.Count == 0) return "lien pas reconnu : colle l'adresse de la page du mod sur le Workshop Steam, ou son numéro";
            if (e.Workshop == null) e.Workshop = new List<WorkshopMod>();
            var problems = new List<string>();
            var fresh = new List<WorkshopMod>();
            foreach (var id in ids)
            {
                if (e.Workshop.Any(m => m.Id == id)) { problems.Add(id + " est déjà dans la liste"); continue; }
                string title; int app;
                var err = FetchInfo(id, out title, out app);
                if (err != null) { problems.Add(id + " : " + err); continue; }
                if (app != 0 && app != d.WorkshopApp) { problems.Add("« " + title + " » est un mod d'un autre jeu"); continue; }
                fresh.Add(new WorkshopMod { Id = id, Title = string.IsNullOrWhiteSpace(title) ? "Mod " + id : title.Trim(), Added = DateTime.Now });
            }
            if (fresh.Count > 0 && d.WorkshopDownload)
            {
                var derr = Download(e, d.WorkshopApp, fresh.Select(m => m.Id), log);
                if (derr != null) problems.Add(derr);
                fresh = fresh.Where(m => HasFiles(ContentDir(d.WorkshopApp, m.Id))).ToList();
                foreach (var m in fresh) m.Updated = DateTime.Now;
            }
            if (fresh.Count > 0)
            {
                e.Workshop.AddRange(fresh);
                added = fresh.Count;
                Servers.Save();
                try { Apply(e); } catch (Exception ex) { problems.Add("liste pas écrite : " + ex.Message); }
            }
            return problems.Count == 0 ? null : string.Join(" ; ", problems);
        }

        public static void Remove(ServerEntry e, WorkshopMod m)
        {
            if (e.Workshop == null) return;
            e.Workshop.Remove(m); Servers.Save();
            Apply(e);
        }

        public static void SetOn(ServerEntry e, WorkshopMod m, bool on)
        {
            m.On = on; Servers.Save();
            Apply(e);
        }

        /// <summary>Monte ou descend un mod (l'ordre de chargement compte pour certains jeux).</summary>
        public static void Move(ServerEntry e, WorkshopMod m, int delta)
        {
            int i = e.Workshop.IndexOf(m), j = i + delta;
            if (i < 0 || j < 0 || j >= e.Workshop.Count) return;
            e.Workshop.RemoveAt(i); e.Workshop.Insert(j, m);
            Servers.Save();
            Apply(e);
        }

        /// <summary>Retélécharge tous les mods actifs (jeux où MyDashboard télécharge). Renvoie null ou le problème.</summary>
        public static string UpdateAll(ServerEntry e, Action<string> log)
        {
            var d = Mods.Def(e.Game);
            if (d == null || !d.WorkshopDownload || e.Workshop == null) return null;
            if (Servers.Alive(e).Count > 0) return "arrête d'abord le serveur";
            var on = e.Workshop.Where(m => m.On).ToList();
            var err = Download(e, d.WorkshopApp, on.Select(m => m.Id), log);
            foreach (var m in on) if (HasFiles(ContentDir(d.WorkshopApp, m.Id))) m.Updated = DateTime.Now;
            Servers.Save();
            Apply(e);
            return err;
        }

        /// <summary>Les mods actifs, dans l'ordre.</summary>
        public static List<WorkshopMod> Active(ServerEntry e)
        {
            return e.Workshop == null ? new List<WorkshopMod>() : e.Workshop.Where(m => m.On && !string.IsNullOrEmpty(m.Id)).ToList();
        }
    }
}
