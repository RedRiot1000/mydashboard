using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MyDashboard.ServeursApp
{
    /// <summary>Un joueur déjà venu sur un serveur.</summary>
    public class PlayerRec
    {
        public string Key, Name;
        public DateTime First, Last;
        public double Seconds;
        public int Visits;
    }

    /// <summary>Une venue (connexion → déconnexion).</summary>
    public class VisitRec
    {
        public string Key, Name;
        public DateTime Start;
        public DateTime? End;
    }

    public class HistoryData
    {
        public List<PlayerRec> Players = new List<PlayerRec>();
        public List<VisitRec> Visits = new List<VisitRec>();   // les 300 dernières
    }

    /// <summary>Historique des joueurs (qui, quand, combien de temps) et liste blanche.</summary>
    public static class History
    {
        static readonly Dictionary<string, HistoryData> cache = new Dictionary<string, HistoryData>();
        static readonly Dictionary<string, DateTime> kicked = new Dictionary<string, DateTime>();

        static string PathOf(ServerEntry e) { return Path.Combine(Servers.DataDir, "joueurs", e.Id + ".json"); }

        public static HistoryData Get(ServerEntry e)
        {
            lock (cache)
            {
                HistoryData h;
                if (!cache.TryGetValue(e.Id, out h))
                {
                    h = Json.Load<HistoryData>(PathOf(e)) ?? new HistoryData();
                    if (h.Players == null) h.Players = new List<PlayerRec>();
                    if (h.Visits == null) h.Visits = new List<VisitRec>();
                    // une venue restée ouverte (MyDashboard fermé) : on la ferme à sa dernière trace
                    foreach (var v in h.Visits.Where(x => x.End == null))
                    {
                        var p = h.Players.FirstOrDefault(x => x.Key == v.Key);
                        v.End = p != null && p.Last > v.Start ? p.Last : v.Start;
                    }
                    cache[e.Id] = h;
                }
                return h;
            }
        }

        static void Save(ServerEntry e, HistoryData h) { try { Json.Save(PathOf(e), h); } catch { } }

        /// <summary>La clé d'un joueur : son identifiant de compte s'il y en a un (SteamID…), sinon son nom.</summary>
        public static string KeyOf(ServerEntry e, PlayerInfo p)
        {
            if (e.Game == "cs2") return p.Name;   // le numéro de CS2 change à chaque connexion
            return !string.IsNullOrEmpty(p.BanId) ? p.BanId : !string.IsNullOrEmpty(p.Id) ? p.Id : p.Name;
        }

        /// <summary>Nouvelle liste des connectés : ouvre / ferme les venues et compte le temps.</summary>
        public static void Update(ServerEntry e, List<PlayerInfo> online, DateTime now)
        {
            if (online == null) return;
            var h = Get(e);
            bool changed = false;
            lock (h)
            {
                var keys = new HashSet<string>();
                foreach (var p in online)
                {
                    string k = KeyOf(e, p); if (string.IsNullOrEmpty(k)) continue;
                    keys.Add(k);
                    var rec = h.Players.FirstOrDefault(x => x.Key == k);
                    if (rec == null) { rec = new PlayerRec { Key = k, Name = p.Name, First = now, Last = now }; h.Players.Add(rec); changed = true; }
                    if (!string.IsNullOrEmpty(p.Name) && rec.Name != p.Name) { rec.Name = p.Name; changed = true; }
                    var open = h.Visits.LastOrDefault(v => v.Key == k && v.End == null);
                    if (open == null)
                    {
                        h.Visits.Add(new VisitRec { Key = k, Name = p.Name, Start = now });
                        rec.Visits++; changed = true;
                    }
                    else
                    {
                        double add = (now - rec.Last).TotalSeconds;
                        if (add > 0 && add < 600) rec.Seconds += add;
                    }
                    rec.Last = now;
                }
                foreach (var v in h.Visits.Where(x => x.End == null && !keys.Contains(x.Key)).ToList()) { v.End = now; changed = true; }
                if (h.Visits.Count > 300) { h.Visits.RemoveRange(0, h.Visits.Count - 300); changed = true; }
            }
            // on enregistre aux arrivées / départs, et sinon toutes les 5 minutes (temps de jeu)
            if (changed || (now.Minute % 5 == 0 && now.Second < 20)) lock (h) Save(e, h);
        }

        /// <summary>Serveur arrêté : toutes les venues ouvertes se ferment.</summary>
        public static void CloseAll(ServerEntry e)
        {
            HistoryData h;
            lock (cache) if (!cache.TryGetValue(e.Id, out h)) return;
            bool any = false;
            lock (h) foreach (var v in h.Visits.Where(x => x.End == null)) { v.End = DateTime.Now; any = true; }
            if (any) lock (h) Save(e, h);
        }

        public static List<string> OnlineKeys(ServerEntry e)
        {
            var h = Get(e);
            lock (h) return h.Visits.Where(v => v.End == null).Select(v => v.Key).Distinct().ToList();
        }

        // ================================================================== liste blanche

        public static bool Allowed(ServerEntry e, string key, string name)
        {
            var l = e.Allowed ?? new List<AllowEntry>();
            // le pseudo ne compte que pour une entrée tapée comme un nom : sinon il suffirait de s'appeler
            // comme le numéro de compte (public) d'un joueur autorisé
            return l.Any(a => a.Key == key || (!string.IsNullOrEmpty(name) && !LooksLikeId(a.Key) && string.Equals(a.Key, name, StringComparison.OrdinalIgnoreCase)));
        }

        static readonly System.Text.RegularExpressions.Regex idLike = new System.Text.RegularExpressions.Regex(
            @"^(\d{7,}|[0-9A-Fa-f]{16,}|[A-Za-z]{2,10}_[0-9A-Za-z]{8,}|STEAM_\d:\d:\d+|\[U:\d:\d+\])$", System.Text.RegularExpressions.RegexOptions.Compiled);
        /// <summary>La clé ressemble à un numéro de compte (SteamID, identifiant Epic, « Steam_7656… ») et pas à un pseudo.</summary>
        public static bool LooksLikeId(string k) { return !string.IsNullOrEmpty(k) && idLike.IsMatch(k.Trim()); }

        public static void Allow(ServerEntry e, string key, string name)
        {
            lock (Servers.Gate)
            {
                if (e.Allowed == null) e.Allowed = new List<AllowEntry>();
                if (!e.Allowed.Any(a => a.Key == key)) e.Allowed.Add(new AllowEntry { Key = key, Name = string.IsNullOrEmpty(name) ? key : name, Added = DateTime.Now });
            }
            Servers.Save();
            ApplyNative(e);
        }

        public static void Disallow(ServerEntry e, string key)
        {
            lock (Servers.Gate) { if (e.Allowed != null) e.Allowed.RemoveAll(a => a.Key == key); }
            Servers.Save();
            ApplyNative(e);
        }

        public static void SetWhitelist(ServerEntry e, bool on)
        {
            if (on && e.Game == "valheim") ImportValheim(e);
            lock (Servers.Gate) e.Whitelist = on;
            Servers.Save();
            ApplyNative(e);
        }

        /// <summary>Comment la liste blanche marche pour ce jeu (null : pas possible).</summary>
        public static string HowItWorks(ServerEntry e)
        {
            if (e.Game == "valheim") return "Valheim la gère lui-même (fichier permittedlist.txt) : marche même MyDashboard fermé. Ajoute les SteamID (le numéro à 17 chiffres, visible dans l'historique quand quelqu'un se connecte).";
            if (Players.Def(e.Game) != null && Players.Def(e.Game).Kick != null)
                return "MyDashboard regarde qui est connecté toutes les 15 secondes et expulse qui n'est pas dans la liste (seulement quand MyDashboard est ouvert). Ajoute les joueurs depuis l'historique.";
            return null;
        }

        /// <summary>Après une lecture des connectés : expulse ceux qui ne sont pas dans la liste (jeux avec console).</summary>
        public static void Enforce(ServerEntry e, List<PlayerInfo> online)
        {
            if (!e.Whitelist || online == null || e.Game == "valheim") return;
            var d = Players.Def(e.Game); if (d == null || d.Kick == null) return;
            if (e.Allowed == null || e.Allowed.Count == 0) return;   // liste vide : on n'expulse personne (sinon Scotty lui-même)
            foreach (var p in online)
            {
                string k = KeyOf(e, p);
                if (Allowed(e, k, p.Name)) continue;
                string tag = e.Id + "|" + k;
                lock (kicked) { DateTime t; if (kicked.TryGetValue(tag, out t) && (DateTime.Now - t).TotalSeconds < 30) continue; kicked[tag] = DateTime.Now; }
                var err = Players.Kick(e, p);
                if (err == null) Servers.Rt(e.Id).Message = p.Name + " a été expulsé à " + DateTime.Now.ToString("HH:mm") + " : il n'est pas dans la liste blanche.";
            }
        }

        // ------------------------------------------------------------------ Valheim : permittedlist.txt

        static string ValheimList(ServerEntry e) { return Path.Combine(e.Dir, "sauvegardes", "permittedlist.txt"); }

        /// <summary>Reprend les SteamID déjà écrits à la main dans permittedlist.txt.</summary>
        static void ImportValheim(ServerEntry e)
        {
            try
            {
                var f = ValheimList(e); if (!File.Exists(f)) return;
                foreach (var line in File.ReadAllLines(f))
                {
                    var t = line.Trim();
                    if (t.Length == 0 || t.StartsWith("//")) continue;
                    lock (Servers.Gate)
                    {
                        if (e.Allowed == null) e.Allowed = new List<AllowEntry>();
                        if (!e.Allowed.Any(a => a.Key == t)) e.Allowed.Add(new AllowEntry { Key = t, Name = t, Added = DateTime.Now });
                    }
                }
            }
            catch { }
        }

        /// <summary>Écrit la liste dans le fichier du jeu quand il en a un (Valheim). Liste coupée : les lignes sont gardées en commentaire.</summary>
        public static void ApplyNative(ServerEntry e)
        {
            if (e.Game != "valheim") return;
            try
            {
                var f = ValheimList(e);
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                var sb = new StringBuilder();
                sb.AppendLine("// Liste blanche gérée par MyDashboard (" + (e.Whitelist ? "active" : "coupée") + ")");
                foreach (var a in e.Allowed ?? new List<AllowEntry>())
                    sb.AppendLine((e.Whitelist ? "" : "// ") + a.Key + (a.Name != null && a.Name != a.Key ? "" : ""));
                File.WriteAllText(f, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        // ------------------------------------------------------------------ Valheim : qui est là, d'après son journal

        static readonly Regex vhIn = new Regex(@"Got connection SteamID (\d{15,20})", RegexOptions.Compiled);
        static readonly Regex vhOut = new Regex(@"Closing socket (\d{15,20})", RegexOptions.Compiled);
        static readonly Regex vhName = new Regex(@"Got character ZDOID from (.+?) : (-?\d+):", RegexOptions.Compiled);
        static readonly Dictionary<string, long> logPos = new Dictionary<string, long>();
        static readonly Dictionary<string, Dictionary<string, string>> vhOnline = new Dictionary<string, Dictionary<string, string>>();

        /// <summary>Lit les nouvelles lignes d'un journal Valheim et met à jour la liste des connectés (SteamID → nom).</summary>
        public static List<PlayerInfo> ParseValheim(string id, string text, bool reset)
        {
            Dictionary<string, string> on;
            lock (vhOnline)
            {
                if (reset || !vhOnline.TryGetValue(id, out on)) { on = new Dictionary<string, string>(); vhOnline[id] = on; }
            }
            string lastIn = null;
            foreach (var line in text.Replace("\r", "").Split('\n'))
            {
                var m = vhIn.Match(line);
                if (m.Success) { lastIn = m.Groups[1].Value; if (!on.ContainsKey(lastIn)) on[lastIn] = lastIn; continue; }
                m = vhOut.Match(line);
                if (m.Success) { on.Remove(m.Groups[1].Value); continue; }
                m = vhName.Match(line);
                if (m.Success && lastIn != null && on.ContainsKey(lastIn) && on[lastIn] == lastIn) on[lastIn] = m.Groups[1].Value.Trim();
            }
            return on.Select(kv => new PlayerInfo { Id = kv.Key, BanId = kv.Key, Name = kv.Value }).ToList();
        }

        /// <summary>Valheim : relit le journal depuis la dernière fois (appelé par la surveillance).</summary>
        public static List<PlayerInfo> ReadValheim(ServerEntry e, Runtime r)
        {
            var g = Catalog.Get(e.Game);
            string path = g.LogPath(e);
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists) return null;
                long pos; bool reset = false;
                lock (logPos) { if (!logPos.TryGetValue(e.Id, out pos) || pos > fi.Length) { pos = 0; reset = true; } }
                string text;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    fs.Seek(pos, SeekOrigin.Begin);
                    var b = new byte[fs.Length - pos];
                    int got = 0; while (got < b.Length) { int n = fs.Read(b, got, b.Length - got); if (n <= 0) break; got += n; }
                    text = Encoding.UTF8.GetString(b, 0, got);
                    int nl = text.LastIndexOf('\n');
                    if (nl < 0) return ParseValheim(e.Id, "", reset);
                    text = text.Substring(0, nl + 1);
                    pos += Encoding.UTF8.GetByteCount(text);
                }
                lock (logPos) logPos[e.Id] = pos;
                return ParseValheim(e.Id, text, reset);
            }
            catch { return null; }
        }

        public static void ForgetLog(ServerEntry e) { lock (logPos) logPos.Remove(e.Id); lock (vhOnline) vhOnline.Remove(e.Id); }
    }
}
