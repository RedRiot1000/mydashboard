using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml;

namespace MyDashboard.VeilleApp
{
    /// <summary>Une entrée d'un flux : un article, une version publiée…</summary>
    public class FeedItem
    {
        public string Id = "", Title = "", Link = "";
    }

    /// <summary>Une adresse reconnue : au lieu de surveiller la page elle-même, on suit la bonne source (flux des versions, des actualités…).</summary>
    public class Preset
    {
        public string Url, Mode, Name, What;   // What : phrase montrée à l'utilisateur (« Nouvelles versions de … »)
    }

    /// <summary>
    /// Mode « flux » de la Veille : flux RSS ou Atom (actualités d'un site, versions d'un projet GitHub, actualités d'un jeu Steam)
    /// et liste des versions d'un mod Factorio. Chaque nouvelle entrée est annoncée par son titre.
    /// </summary>
    public static class Feeds
    {
        /// <summary>Les entrées d'un flux, les plus récentes d'abord telles que le flux les donne. null si ce n'est pas un flux.</summary>
        public static List<FeedItem> Parse(string text, out string title)
        {
            title = "";
            if (string.IsNullOrWhiteSpace(text)) return null;
            var head = text.Length > 3000 ? text.Substring(0, 3000) : text;
            var t = head.TrimStart('﻿', ' ', '\r', '\n', '\t');
            if (t.StartsWith("{")) return FactorioMod(text, out title);
            if (head.IndexOf("<rss", StringComparison.OrdinalIgnoreCase) < 0 && head.IndexOf("<feed", StringComparison.OrdinalIgnoreCase) < 0
                && head.IndexOf("<rdf:RDF", StringComparison.OrdinalIgnoreCase) < 0) return null;
            try
            {
                var doc = new XmlDocument { XmlResolver = null };
                using (var r = XmlReader.Create(new StringReader(text.TrimStart('﻿', ' ', '\r', '\n', '\t')), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null }))
                    doc.Load(r);
                var root = doc.DocumentElement;
                if (root == null) return null;
                var items = new List<FeedItem>();
                bool atom = root.LocalName == "feed";
                XmlNode holder = atom ? root : Child(root, "channel") ?? root;
                title = Text(Child(holder, "title"));
                var nodes = new List<XmlNode>();
                foreach (XmlNode n in holder.ChildNodes) if (n.LocalName == (atom ? "entry" : "item")) nodes.Add(n);
                if (!atom && nodes.Count == 0) foreach (XmlNode n in root.ChildNodes) if (n.LocalName == "item") nodes.Add(n);   // RSS 1.0 : les articles sont à côté du canal
                foreach (var n in nodes)
                {
                    var it = new FeedItem { Title = Text(Child(n, "title")) };
                    if (atom)
                    {
                        XmlNode link = null;
                        foreach (XmlNode c in n.ChildNodes)
                            if (c.LocalName == "link" && c.Attributes != null && c.Attributes["href"] != null)
                            {
                                var rel = c.Attributes["rel"] == null ? "alternate" : c.Attributes["rel"].Value;
                                if (link == null || rel == "alternate") link = c;
                            }
                        if (link != null) it.Link = link.Attributes["href"].Value.Trim();
                        it.Id = Text(Child(n, "id"));
                    }
                    else
                    {
                        it.Link = Text(Child(n, "link"));
                        it.Id = Text(Child(n, "guid"));
                    }
                    if (it.Id.Length == 0) it.Id = it.Link.Length > 0 ? it.Link : it.Title;
                    if (it.Title.Length == 0) it.Title = it.Link;
                    if (it.Id.Length > 0) items.Add(it);
                }
                return items;
            }
            catch { return null; }
        }

        static XmlNode Child(XmlNode n, string name)
        {
            if (n == null) return null;
            foreach (XmlNode c in n.ChildNodes) if (c.LocalName == name) return c;
            return null;
        }

        static string Text(XmlNode n)
        {
            if (n == null) return "";
            var s = WebUtility.HtmlDecode(n.InnerText ?? "");
            return Regex.Replace(s, @"\s+", " ").Trim();
        }

        /// <summary>Réponse du portail des mods Factorio (mods.factorio.com/api/mods/nom) : une entrée par version, la plus récente d'abord.</summary>
        static List<FeedItem> FactorioMod(string json, out string title)
        {
            title = "";
            try
            {
                var d = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(json);
                if (d == null || !d.ContainsKey("releases") || !d.ContainsKey("name")) return null;
                string name = Convert.ToString(d["name"]);
                title = d.ContainsKey("title") ? Convert.ToString(d["title"]) : name;
                var items = new List<FeedItem>();
                foreach (var o in (System.Collections.IEnumerable)d["releases"])
                {
                    var r = o as Dictionary<string, object>;
                    if (r == null || !r.ContainsKey("version")) continue;
                    string v = Convert.ToString(r["version"]);
                    string fv = "";
                    object ij;
                    if (r.TryGetValue("info_json", out ij) && ij is Dictionary<string, object> && ((Dictionary<string, object>)ij).ContainsKey("factorio_version"))
                        fv = Convert.ToString(((Dictionary<string, object>)ij)["factorio_version"]);
                    items.Add(new FeedItem { Id = v, Title = title + " " + v + (fv.Length > 0 ? " (Factorio " + fv + ")" : ""), Link = "https://mods.factorio.com/mod/" + name + "/changelog" });
                }
                items.Reverse();
                return items;
            }
            catch { return null; }
        }

        /// <summary>
        /// Adresses connues : une page GitHub, la fiche d'un jeu Steam, un mod Factorio ou du Workshop mènent à la source qu'il faut vraiment suivre.
        /// null si l'adresse n'a rien de particulier.
        /// </summary>
        public static Preset Recognize(string url)
        {
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return null;
            string host = u.Host.ToLowerInvariant();
            if (host.StartsWith("www.")) host = host.Substring(4);
            var seg = u.AbsolutePath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (host == "github.com" && seg.Length >= 2 && !u.AbsolutePath.EndsWith(".atom", StringComparison.OrdinalIgnoreCase))
            {
                string repo = seg[0] + "/" + seg[1];
                return new Preset { Url = "https://github.com/" + repo + "/releases.atom", Mode = "flux", Name = "Versions de " + repo, What = "Nouvelles versions de " + repo + " sur GitHub" };
            }
            if (host == "store.steampowered.com" && seg.Length >= 2 && (seg[0] == "app" || (seg[0] == "news" && seg.Length >= 3 && seg[1] == "app")))
            {
                string id = seg[0] == "app" ? seg[1] : seg[2];
                if (Regex.IsMatch(id, @"^\d+$"))
                {
                    string game = seg[0] == "app" && seg.Length >= 3 ? Uri.UnescapeDataString(seg[2]).Replace('_', ' ') : "jeu " + id;
                    return new Preset { Url = "https://store.steampowered.com/feeds/news/app/" + id + "/", Mode = "flux", Name = "Actualités de " + game, What = "Actualités et mises à jour de " + game + " sur Steam" };
                }
            }
            if (host == "mods.factorio.com" && seg.Length >= 2 && seg[0] == "mod")
                return new Preset { Url = "https://mods.factorio.com/api/mods/" + seg[1], Mode = "flux", Name = "Mod Factorio " + Uri.UnescapeDataString(seg[1]), What = "Nouvelles versions du mod Factorio « " + Uri.UnescapeDataString(seg[1]) + " »" };
            if (host == "steamcommunity.com" && u.AbsolutePath.StartsWith("/sharedfiles/filedetails", StringComparison.OrdinalIgnoreCase) && u.AbsolutePath.IndexOf("changelog", StringComparison.OrdinalIgnoreCase) < 0)
            {
                var m = Regex.Match(u.Query, @"[?&]id=(\d+)");
                if (m.Success)
                    return new Preset { Url = "https://steamcommunity.com/sharedfiles/filedetails/changelog/" + m.Groups[1].Value, Mode = "page", Name = null, What = "Mises à jour de cet objet du Workshop (sa page des changements)" };
            }
            return null;
        }

        public const int MaxKnown = 400;

        /// <summary>Les entrées pas encore vues, puis la nouvelle liste des entrées connues (celles du flux d'abord, bornée).</summary>
        public static List<FeedItem> Fresh(List<FeedItem> items, List<string> known, out List<string> nowKnown)
        {
            var seen = new HashSet<string>(known ?? new List<string>());
            var fresh = items.Where(i => !seen.Contains(i.Id)).ToList();
            nowKnown = items.Select(i => i.Id).Concat(known ?? new List<string>()).Distinct().Take(MaxKnown).ToList();
            return fresh;
        }
    }
}
