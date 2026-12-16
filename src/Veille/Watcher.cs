using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace MyDashboard.VeilleApp
{
    public class WatchChange
    {
        public DateTime When;
        public string Before, After;          // prix / texte : ancienne et nouvelle valeur
        public List<string> Added = new List<string>(), Removed = new List<string>();   // page entière
        public bool Alert;                    // a déclenché une alerte
        public string Where;                  // produit : la boutique où ce prix a été trouvé (vide : sur la page suivie)
    }

    /// <summary>Un relevé de prix (pour la courbe).</summary>
    public class PricePoint
    {
        public DateTime T;
        public double V;
    }

    /// <summary>Une page surveillée.</summary>
    public class Watch
    {
        public string Id, Name, Url;
        public string Link;                   // page à ouvrir quand Url est un flux ou une source technique (sinon vide)
        public string Mode = "page";          // prix, texte, page, flux, produit (pas de page : seulement les boutiques)
        public ShopSearch Shop;               // prix et produit : le même produit cherché ailleurs (null = pas demandé)
        public string Text = "";              // texte : ce qu'on cherche
        public bool WhenAppears = true;       // texte : prévenir quand il apparaît (sinon quand il disparaît)
        public string PriceContext = "";      // prix : texte juste avant le prix choisi
        public int PriceIndex;
        public double Below;                  // prix : prévenir seulement sous ce prix (0 = à chaque changement)
        public bool IgnoreNumbers = true;     // page : ignorer les chiffres (heures, compteurs)
        public int Minutes = 60;
        public bool Paused;
        public DateTime LastCheck, LastChange, Added;
        public string Value = "";             // prix affiché, « présent » / « absent », ou « N lignes »
        public double Number;                 // prix en nombre
        public string Hash = "";
        public List<string> Lines = new List<string>();
        public string Error;
        public int Fails;
        public bool Unseen;                   // un changement pas encore regardé
        public List<WatchChange> History = new List<WatchChange>();
        public List<PricePoint> Prices = new List<PricePoint>();   // prix : un point à chaque changement (et au moins un par jour)
    }

    public class PriceHit
    {
        public double Value;
        public string Text, Context;
        public int Index;
        public bool Structured;               // donnée produit de la page (la plus fiable)
        public bool Likely;                   // pas de donnée produit : le montant qui revient le plus
        public bool Side;                     // assurance, livraison, filtre, paiement en plusieurs fois…
        public int Count;                     // nombre de fois où ce montant est écrit sur la page
    }

    public class PageInfo
    {
        public string Title = "", FinalUrl;
        public List<string> Lines = new List<string>();
        public List<PriceHit> Prices = new List<PriceHit>();
        public string Html;
        public List<FeedItem> Feed;           // flux RSS / Atom / versions d'un mod : ses entrées (null si la page n'en est pas un)
    }

    public static class Watcher
    {
        public const string Structured = "données produit de la page";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture, Fr = CultureInfo.GetCultureInfo("fr-FR");

        // ================================================================== stockage

        public static List<Watch> All = new List<Watch>();
        static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard", "veille"); } }
        static string FilePath { get { return Path.Combine(Dir, "veille.json"); } }
        static readonly object fileLock = new object();

        public static void Load()
        {
            try
            {
                // fichier occupé ou abîmé : la copie de secours sert à sa place, et il ne sera pas écrasé par une liste vide (voir SafeFile)
                var l = SafeFile.Load(FilePath, b => new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<List<Watch>>(SafeFile.Text(b)));
                if (l != null) All = l;
                foreach (var w in All)
                {
                    w.LastCheck = w.LastCheck.ToLocalTime(); w.LastChange = w.LastChange.ToLocalTime(); w.Added = w.Added.ToLocalTime();
                    foreach (var h in w.History) h.When = h.When.ToLocalTime();
                    if (w.Prices == null) w.Prices = new List<PricePoint>();
                    foreach (var q in w.Prices) q.T = q.T.ToLocalTime();
                    if (w.Shop != null) { w.Shop.Last = w.Shop.Last.ToLocalTime(); foreach (var o in w.Shop.Offers) o.Seen = o.Seen.ToLocalTime(); }
                }
            }
            catch { }
        }

        public static void Save()
        {
            lock (fileLock)
            {
                List<Watch> copy; lock (All) copy = All.ToList();
                // Json.Save : remplacement d'un coup (plus de moment sans fichier), copie de secours, second essai si la ronde
                // de fond modifie une veille pendant la mise en texte, et échec signalé au lieu d'être avalé
                Json.Save(FilePath, copy);
            }
        }

        // ================================================================== lecture d'une page

        public static string Fetch(string url, out string finalUrl)
        {
            var rq = (HttpWebRequest)WebRequest.Create(url);
            rq.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36";
            rq.Accept = "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8";
            rq.Headers["Accept-Language"] = "fr-FR,fr;q=0.9,en;q=0.7";
            rq.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            rq.AllowAutoRedirect = true; rq.MaximumAutomaticRedirections = 8;
            rq.Timeout = 20000; rq.ReadWriteTimeout = 20000;
            rq.CookieContainer = new CookieContainer();
            HttpWebResponse r;
            try { r = (HttpWebResponse)rq.GetResponse(); }
            catch (WebException ex)
            {
                var er = ex.Response as HttpWebResponse;
                if (er != null) throw new Exception("le site répond « " + (int)er.StatusCode + " " + er.StatusDescription + " »" + ((int)er.StatusCode == 403 || (int)er.StatusCode == 503 ? " (il bloque peut-être les robots)" : ""));
                throw new Exception(ex.Status == WebExceptionStatus.Timeout ? "le site ne répond pas" : ex.Message);
            }
            using (r)
            {
                finalUrl = r.ResponseUri.ToString();
                using (var s = r.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    var buf = new byte[65536]; int n; long total = 0;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0) { ms.Write(buf, 0, n); total += n; if (total > 8 << 20) break; }
                    var bytes = ms.ToArray();
                    var enc = Encoding.UTF8;
                    var cs = r.CharacterSet;
                    if (string.IsNullOrEmpty(cs) || cs.Equals("ISO-8859-1", StringComparison.OrdinalIgnoreCase))
                    {
                        var head = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 4096));
                        var m = Regex.Match(head, @"charset=[""']?([\w\-]+)", RegexOptions.IgnoreCase);
                        if (m.Success) cs = m.Groups[1].Value;
                    }
                    try { if (!string.IsNullOrEmpty(cs)) enc = Encoding.GetEncoding(cs.Trim('"')); } catch { }
                    return enc.GetString(bytes);
                }
            }
        }

        public static PageInfo Read(string url)
        {
            string final;
            var html = Fetch(url, out final);
            var p = Parse(html);
            p.FinalUrl = final;
            return p;
        }

        public static PageInfo Parse(string html)
        {
            var p = new PageInfo { Html = html };
            string feedTitle;
            p.Feed = Feeds.Parse(html, out feedTitle);
            if (p.Feed != null)
            {
                // un flux n'est pas une page : pas de prix ni de lignes de texte à y chercher
                p.Title = feedTitle;
                p.Lines = p.Feed.Select(i => i.Title).ToList();
                return p;
            }
            var tm = Regex.Match(html, @"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (tm.Success) p.Title = Squash(WebUtility.HtmlDecode(tm.Groups[1].Value));
            p.Lines = TextLines(html);
            p.Prices = FindPrices(html, p.Lines);
            return p;
        }

        static string Squash(string s) { return Regex.Replace(s ?? "", @"[\s  ]+", " ").Trim(); }

        /// <summary>Remplace par un espace chaque bloc « open … close ». tag = vrai : « open » doit être un nom de balise entier
        /// (« &lt;head » ne prend pas « &lt;header ») et « close » va jusqu'au « &gt; » suivant. Un bloc jamais refermé est gardé tel quel.</summary>
        public static string CutBlocks(string s, string open, string close, bool tag)
        {
            if (s.IndexOf(open, StringComparison.OrdinalIgnoreCase) < 0) return s;
            var sb = new StringBuilder(s.Length);
            int pos = 0;
            while (pos < s.Length)
            {
                int a = s.IndexOf(open, pos, StringComparison.OrdinalIgnoreCase);
                if (a < 0) break;
                int afterOpen = a + open.Length;
                if (tag && afterOpen < s.Length && (char.IsLetterOrDigit(s[afterOpen]) || s[afterOpen] == '-' || s[afterOpen] == '_'))
                { sb.Append(s, pos, afterOpen - pos); pos = afterOpen; continue; }   // une autre balise qui commence pareil
                int b = s.IndexOf(close, afterOpen, StringComparison.OrdinalIgnoreCase);
                while (tag && b >= 0)
                {
                    // « </script   > » : la fermeture va jusqu'au « > », sans autre chose que des espaces entre
                    int e = b + close.Length;
                    while (e < s.Length && char.IsWhiteSpace(s[e])) e++;
                    if (e < s.Length && s[e] == '>') break;
                    b = s.IndexOf(close, b + close.Length, StringComparison.OrdinalIgnoreCase);
                }
                if (b < 0) break;   // jamais refermé : plus aucune fermeture après, on garde le reste
                sb.Append(s, pos, a - pos).Append(' ');
                pos = b + close.Length;
                if (tag) { while (pos < s.Length && s[pos] != '>') pos++; pos++; }
            }
            if (pos < s.Length) sb.Append(s, pos, s.Length - pos);
            return sb.ToString();
        }

        /// <summary>Le texte visible de la page, ligne par ligne (sans scripts, styles, balises).</summary>
        public static List<string> TextLines(string html)
        {
            // sans regex : sur une page piégée (des milliers de « <!-- » jamais refermés), la regex repartait du début
            // à chaque fois et bloquait la veille pendant des heures
            var s = CutBlocks(html ?? "", "<!--", "-->", false);
            foreach (var tag in new[] { "script", "style", "noscript", "svg", "template", "head" }) s = CutBlocks(s, "<" + tag, "</" + tag, true);
            s = Regex.Replace(s, @"(\d)\s*<sup[^>]*>\s*(\d{2})\s*</sup>", "$1,$2", RegexOptions.IgnoreCase);   // 139<sup>99</sup> €
            s = Regex.Replace(s, @"<(br|/p|/div|/li|/h[1-6]|/tr|/td|/th|/section|/article|/header|/footer|/button|/a|/span|/option|/label|/dt|/dd)\b[^>]*>", "\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<[^>]+>", " ");
            s = WebUtility.HtmlDecode(s);
            var l = new List<string>();
            foreach (var raw in s.Split('\n'))
            {
                var t = Squash(raw);
                if (t.Length == 0) continue;
                if (l.Count > 0 && l[l.Count - 1] == t) continue;
                l.Add(t.Length > 400 ? t.Substring(0, 400) : t);
            }
            return l;
        }

        static readonly Regex PriceEuro = new Regex(@"(?<![\d.,])(\d{1,3}(?:[   .]\d{3})+|\d+)(?:[.,](\d{1,2}))?\s?(?:€|EUR\b)(?:\s?(\d{2})\b)?", RegexOptions.Compiled);
        static readonly Regex PriceBefore = new Regex(@"(?:€|\$|£)\s?(\d{1,3}(?:[,  ]\d{3})+|\d+)(?:[.,](\d{1,2}))?(?![\d])", RegexOptions.Compiled);

        public static double ToNumber(string whole, string cents)
        {
            var w = Regex.Replace(whole ?? "", @"[^\d]", "");
            double v; double.TryParse(w + (string.IsNullOrEmpty(cents) ? "" : "." + cents.PadRight(2, '0')), NumberStyles.Float, Inv, out v);
            return v;
        }

        public static string Money(double v) { return v.ToString(v == Math.Floor(v) ? "#,0" : "#,0.00", Fr) + " €"; }

        public static List<PriceHit> FindPrices(string html, List<string> lines)
        {
            // 1) les prix écrits dans le texte, avec ce qui est écrit juste avant
            var text = new List<PriceHit>();
            int idx = 0;
            for (int i = 0; i < lines.Count && text.Count < 200; i++)
            {
                var line = lines[i];
                foreach (Match m in PriceEuro.Matches(line))
                {
                    string cents = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Success ? m.Groups[3].Value : null;
                    var v = ToNumber(m.Groups[1].Value, cents);
                    if (v <= 0) continue;
                    text.Add(new PriceHit { Value = v, Text = Money(v), Context = ContextOf(lines, i, m.Index), Index = idx++ });
                }
                foreach (Match m in PriceBefore.Matches(line))
                {
                    var v = ToNumber(m.Groups[1].Value, m.Groups[2].Success ? m.Groups[2].Value : null);
                    if (v <= 0) continue;
                    text.Add(new PriceHit { Value = v, Text = line.Substring(m.Index, m.Length), Context = ContextOf(lines, i, m.Index), Index = idx++ });
                }
            }
            // doublons (même prix, même contexte)
            var hits = text.GroupBy(h => h.Text + "|" + h.Context).Select(g => g.First()).ToList();
            // 2) le prix du produit lui-même (encadré d'achat, données produit) : en tête de liste
            var main = MainPrice(html, hits);
            if (main > 0) hits.Insert(0, new PriceHit { Value = main, Text = Money(main), Context = Structured, Structured = true });
            return hits;
        }

        static double ParseLoose(string s)
        {
            s = WebUtility.HtmlDecode(s ?? "");
            var m = PriceEuro.Match(s);
            if (m.Success) return ToNumber(m.Groups[1].Value, m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Success ? m.Groups[3].Value : null);
            m = PriceBefore.Match(s);
            if (m.Success) return ToNumber(m.Groups[1].Value, m.Groups[2].Success ? m.Groups[2].Value : null);
            double v; return double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.Float, Inv, out v) ? v : 0;
        }

        /// <summary>
        /// Le prix du produit, pas celui des assurances, de la livraison ou des articles proposés à côté :
        /// encadré d'achat d'Amazon, puis données produit (JSON-LD), puis balises meta.
        /// </summary>
        static double MainPrice(string html, List<PriceHit> text)
        {
            // Amazon : le prix à payer de l'encadré d'achat
            foreach (Match m in Regex.Matches(html, @"(?:priceToPay|apexPriceToPay|corePriceDisplay_desktop_feature_div|corePrice_feature_div|corePrice_desktop)", RegexOptions.IgnoreCase))
            {
                var zone = html.Substring(m.Index, Math.Min(3000, html.Length - m.Index));
                foreach (Match o in Regex.Matches(zone, @"class=[""'][^""']*a-offscreen[^""']*[""'][^>]*>([^<]{1,40})<"))
                {
                    var v = ParseLoose(o.Groups[1].Value);
                    if (v > 0) return v;
                }
            }
            // données produit (JSON-LD)
            foreach (Match js in Regex.Matches(html, @"<script[^>]*application/ld\+json[^>]*>(.*?)</script>", RegexOptions.IgnoreCase | RegexOptions.Singleline))
            {
                var j = js.Groups[1].Value;
                if (j.IndexOf("offer", StringComparison.OrdinalIgnoreCase) < 0 && j.IndexOf("price", StringComparison.OrdinalIgnoreCase) < 0) continue;
                foreach (Match m in Regex.Matches(j, @"""(?:price|lowPrice)""\s*:\s*""?(\d+(?:[.,]\d{1,2})?)""?"))
                {
                    double v; if (double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, Inv, out v) && v > 0) return v;
                }
            }
            // balises meta / microdonnées
            foreach (Match m in Regex.Matches(html, @"(?:product:price:amount|og:price:amount|itemprop=[""']price[""'])[^>]*content=[""'](\d+(?:[.,]\d{1,2})?)[""']|content=[""'](\d+(?:[.,]\d{1,2})?)[""'][^>]*(?:product:price:amount|og:price:amount|itemprop=[""']price[""'])", RegexOptions.IgnoreCase))
            {
                var g = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                double v; if (double.TryParse(g.Replace(',', '.'), NumberStyles.Float, Inv, out v) && v > 0) return v;
            }
            // dernier recours : un « price » dans les données de la page, seulement s'il est aussi écrit dans le texte
            foreach (Match m in Regex.Matches(html, @"""price""\s*:\s*""?(\d+(?:\.\d{1,2})?)""?"))
            {
                double v; if (double.TryParse(m.Groups[1].Value, NumberStyles.Float, Inv, out v) && v > 0 && (text.Count == 0 || text.Any(h => Math.Abs(h.Value - v) < 0.001))) return v;
                break;
            }
            return 0;
        }

        static readonly Regex Junk = new Regex(@"moins de|plus de|jusqu|à partir|entre |assurance|protection|garantie|extension|livraison|expédi|frais|retour|application|abonnement|par mois|/ ?mois|mensualit|fois|\b\d+ ?x\b|économ|coupon|remise|cashback|reprise|recycl|éco-?part|d'occasion|reconditionn|filtre|trier|prix conseillé|prix initial|ancien prix|était", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>Ce prix vient-il d'ailleurs que le produit (assurance, livraison, filtre « moins de 10 € », paiement en 4 fois…) ?</summary>
        public static bool IsSide(PriceHit h)
        {
            if (h.Structured) return false;
            var parts = (h.Context ?? "").Split(new[] { " · " }, StringSplitOptions.None);   // le texte le plus proche du prix seulement
            return Junk.IsMatch(parts[parts.Length - 1]);
        }

        /// <summary>
        /// Les choix montrés à Scotty : le prix du produit d'abord (données produit, sinon le montant qui revient le plus),
        /// un seul choix par montant, puis les autres prix et en dernier ceux d'à côté (assurance, livraison…).
        /// </summary>
        public static List<PriceHit> Choices(List<PriceHit> hits)
        {
            var res = new List<PriceHit>();
            var main = hits.FirstOrDefault(h => h.Structured);
            var groups = hits.Where(h => !h.Structured).GroupBy(h => Math.Round(h.Value, 2))
                .Select(g => { var keep = g.FirstOrDefault(x => !IsSide(x)) ?? g.First(); keep.Count = g.Count(); keep.Side = g.All(IsSide); return keep; })
                .OrderBy(h => h.Index).ToList();
            if (main != null)
            {
                main.Count = hits.Count(h => !h.Structured && Math.Abs(h.Value - main.Value) < 0.001);
                res.Add(main);
                groups.RemoveAll(h => Math.Abs(h.Value - main.Value) < 0.001);
            }
            else
            {
                var best = groups.Where(h => !h.Side).OrderByDescending(h => h.Count).ThenBy(h => h.Index).FirstOrDefault();
                if (best != null) { best.Likely = true; res.Add(best); groups.Remove(best); }
            }
            res.AddRange(groups.Where(h => !h.Side));
            res.AddRange(groups.Where(h => h.Side));
            return res;
        }

        static string ContextOf(List<string> lines, int i, int pos)
        {
            var before = lines[i].Substring(0, pos).Trim();
            if (before.Length < 25 && i > 0) before = lines[i - 1] + " · " + before;
            if (before.Length < 25 && i > 1) before = lines[i - 2] + " · " + before;
            before = before.Trim(' ', '·');
            return before.Length > 70 ? "…" + before.Substring(before.Length - 70) : before;
        }

        static string Norm(string s) { return Regex.Replace((s ?? "").ToLowerInvariant(), @"[\d\s .,€$£·…]+", " ").Trim(); }

        /// <summary>Retrouve le prix choisi au départ : même contexte (texte juste avant), sinon même position.</summary>
        public static PriceHit Pick(List<PriceHit> hits, string context, int index)
        {
            if (hits.Count == 0) return null;
            if (context == Structured) return hits.FirstOrDefault(h => h.Structured);
            var cands = hits.Where(x => !x.Structured).ToList();
            if (cands.Count == 0) return null;
            var want = Norm(context);
            PriceHit best = null; int bestScore = int.MinValue, bestK = 0;
            foreach (var h in cands)
            {
                var c = Norm(h.Context);
                int k = 0;
                while (k < c.Length && k < want.Length && c[c.Length - 1 - k] == want[want.Length - 1 - k]) k++;
                int score = k * 10 - Math.Min(5, Math.Abs(h.Index - index));
                if (score > bestScore) { bestScore = score; best = h; bestK = k; }
            }
            if (want.Length >= 3 && bestK >= Math.Min(want.Length, 6)) return best;
            return cands.FirstOrDefault(h => h.Index == index) ?? best;
        }

        static string Hash(IEnumerable<string> lines)
        {
            using (var sha = SHA1.Create())
                return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", lines))).Select(b => b.ToString("x2")));
        }

        static List<string> PageLines(Watch w, List<string> lines)
        {
            return w.IgnoreNumbers ? lines.Select(l => Regex.Replace(l, @"\d+", "#")).ToList() : lines;
        }

        public static bool Contains(List<string> lines, string text)
        {
            var t = Squash(text).ToLowerInvariant();
            if (t.Length == 0) return false;
            return string.Join("\n", lines).ToLowerInvariant().Contains(t);
        }

        // ================================================================== vérifier

        /// <summary>Première lecture : enregistre l'état de départ (aucune alerte).</summary>
        public static void Baseline(Watch w, PageInfo p)
        {
            Apply(w, p, true);
        }

        /// <summary>Vérifie la page, puis les autres boutiques si c'est demandé et que c'est l'heure (« now » : tout de suite, au plus toutes les dix minutes).</summary>
        public static List<WatchChange> CheckFull(Watch w, bool now)
        {
            var l = new List<WatchChange>();
            if (w.Mode != "produit") { var c = Check(w); if (c != null) l.Add(c); }
            if (w.Shop != null && (DateTime.Now - w.Shop.Last).TotalMinutes >= (now ? 10 : Shops.EveryMinutes))
            {
                try { var c = Shops.Refresh(w, false); if (c != null) l.Add(c); }
                catch (Exception ex) { if (w.Mode == "produit") { w.Error = ex.Message; w.Fails++; w.LastCheck = DateTime.Now; } }
            }
            return l;
        }

        /// <summary>Vérifie une page. Renvoie le changement (null si rien n'a changé ou en cas d'erreur).</summary>
        public static WatchChange Check(Watch w)
        {
            PageInfo p;
            try { p = Read(w.Url); }
            catch (Exception ex)
            {
                w.Error = ex.Message; w.Fails++; w.LastCheck = DateTime.Now;
                return null;
            }
            return Apply(w, p, false);
        }

        /// <summary>Compare la page lue à l'état connu (séparé pour les tests).</summary>
        public static WatchChange Apply(Watch w, PageInfo p, bool first)
        {
            w.LastCheck = DateTime.Now;
            w.Error = null; w.Fails = 0;
            WatchChange ch = null;
            switch (w.Mode)
            {
                case "prix":
                    {
                        var h = Pick(p.Prices, w.PriceContext, w.PriceIndex);
                        if (h == null) { w.Error = "le prix n'est plus trouvé sur la page (produit retiré, ou page changée)"; return null; }
                        if (!first && Math.Abs(h.Value - w.Number) > 0.004)
                        {
                            ch = new WatchChange { When = DateTime.Now, Before = w.Value, After = h.Text };
                            ch.Alert = PriceAlert(w.Below, w.Number, h.Value);
                        }
                        RecordPrice(w, h.Value, DateTime.Now);
                        w.Number = h.Value; w.Value = h.Text; w.PriceIndex = h.Index;
                        break;
                    }
                case "texte":
                    {
                        bool present = Contains(p.Lines, w.Text);
                        var v = present ? "présent" : "absent";
                        if (!first && v != w.Value)
                        {
                            ch = new WatchChange { When = DateTime.Now, Before = w.Value, After = v };
                            ch.Alert = present == w.WhenAppears;
                        }
                        w.Value = v;
                        break;
                    }
                case "flux":
                    {
                        if (p.Feed == null) { w.Error = "ce n'est plus un flux (l'adresse a changé ?)"; return null; }
                        List<string> known;
                        var fresh = Feeds.Fresh(p.Feed, w.Lines, out known);
                        if (!first && fresh.Count > 0)
                        {
                            ch = new WatchChange { When = DateTime.Now, Alert = true, After = fresh[0].Link };
                            ch.Added = fresh.Take(6).Select(i => i.Title).ToList();
                            if (fresh.Count > 6) ch.Added.Add("… et " + (fresh.Count - 6) + " de plus");
                        }
                        w.Lines = known;
                        w.Value = p.Feed.Count > 0 ? p.Feed[0].Title : "";
                        break;
                    }
                default:
                    {
                        var norm = PageLines(w, p.Lines);
                        var hash = Hash(norm);
                        if (!first && hash != w.Hash)
                        {
                            var old = new HashSet<string>(w.Lines);
                            var now = new HashSet<string>(norm);
                            ch = new WatchChange { When = DateTime.Now, Alert = true };
                            for (int i = 0; i < norm.Count && ch.Added.Count < 6; i++) if (!old.Contains(norm[i])) ch.Added.Add(p.Lines[i]);
                            foreach (var l in w.Lines) { if (ch.Removed.Count >= 6) break; if (!now.Contains(l)) ch.Removed.Add(l); }
                            if (ch.Added.Count == 0 && ch.Removed.Count == 0) ch = null;   // seulement l'ordre a bougé
                        }
                        w.Hash = hash;
                        w.Lines = norm.Take(1500).ToList();
                        w.Value = p.Lines.Count + " lignes de texte";
                        break;
                    }
            }
            if (ch != null) Keep(w, ch);
            return ch;
        }

        /// <summary>Note un changement dans l'historique de la veille.</summary>
        public static void Keep(Watch w, WatchChange ch)
        {
            w.LastChange = ch.When;
            if (ch.Alert) w.Unseen = true;
            w.History.Insert(0, ch);
            if (w.History.Count > 50) w.History.RemoveRange(50, w.History.Count - 50);
        }

        /// <summary>
        /// Faut-il prévenir ? Sans seuil : à chaque changement. Avec un seuil : quand le prix passe dessous,
        /// ou baisse encore une fois dessous (pas quand il remonte tout en restant dessous).
        /// </summary>
        public static bool PriceAlert(double below, double before, double now)
        {
            if (below <= 0) return true;
            if (now > below + 0.004) return false;
            return before > below + 0.004 || now < before - 0.004;
        }

        public const int MaxPrices = 500;

        /// <summary>Note un prix pour la courbe : à chaque changement, et au moins un point par jour.</summary>
        public static void RecordPrice(Watch w, double v, DateTime t)
        {
            if (w.Prices == null) w.Prices = new List<PricePoint>();
            var last = w.Prices.Count > 0 ? w.Prices[w.Prices.Count - 1] : null;
            if (last != null && Math.Abs(last.V - v) < 0.004 && (t - last.T).TotalHours < 24) return;
            w.Prices.Add(new PricePoint { T = t, V = v });
            if (w.Prices.Count > MaxPrices) w.Prices.RemoveRange(0, w.Prices.Count - MaxPrices);
        }

        /// <summary>Les points de la courbe ; pour une veille d'avant la courbe, refaits depuis l'historique.</summary>
        public static List<PricePoint> PriceSeries(Watch w)
        {
            var l = new List<PricePoint>();
            if (w.Prices != null && w.Prices.Count > 0) l.AddRange(w.Prices);
            else
            {
                var hist = w.History.Where(c => c.After != null && (w.Mode == "produit" || c.Where == null)).OrderBy(c => c.When).ToList();
                double a, b;
                if (hist.Count > 0 && TryMoney(hist[0].Before, out a)) l.Add(new PricePoint { T = w.Added != DateTime.MinValue && w.Added < hist[0].When ? w.Added : hist[0].When.AddHours(-1), V = a });
                foreach (var c in hist) if (TryMoney(c.After, out b)) l.Add(new PricePoint { T = c.When, V = b });
                if (l.Count == 0 && w.Number > 0) l.Add(new PricePoint { T = w.Added != DateTime.MinValue ? w.Added : w.LastCheck, V = w.Number });
            }
            return l.OrderBy(x => x.T).ToList();
        }

        /// <summary>Ce qui s'affiche dans l'alerte.</summary>
        public static string Describe(Watch w, WatchChange c)
        {
            if (w.Mode == "prix" && c.Where != null) return "moins cher ailleurs : " + c.After + " chez " + c.Where + " (ta page : " + c.Before + ")";
            if (w.Mode == "prix" || w.Mode == "produit")
            {
                double a, b;
                string arrow = TryMoney(c.Before, out a) && TryMoney(c.After, out b) ? (b < a ? " (baisse de " + Money(a - b) + ")" : " (hausse de " + Money(b - a) + ")") : "";
                return c.Before + " → " + c.After + arrow + (c.Where != null ? " chez " + c.Where : "");
            }
            if (w.Mode == "texte") return "« " + w.Text + " » " + (c.After == "présent" ? "est apparu" : "a disparu");
            if (w.Mode == "flux")
            {
                var f0 = c.Added.FirstOrDefault() ?? "";
                int more = c.Added.Count - 1;
                return "nouveau : « " + (f0.Length > 90 ? f0.Substring(0, 90) + "…" : f0) + " »" + (more > 0 ? " et " + more + " autre" + (more > 1 ? "s" : "") : "");
            }
            var l = c.Added.FirstOrDefault() ?? c.Removed.FirstOrDefault() ?? "";
            return "la page a changé" + (l.Length > 0 ? " : « " + (l.Length > 80 ? l.Substring(0, 80) + "…" : l) + " »" : "");
        }

        static bool TryMoney(string s, out double v)
        {
            v = 0;
            var m = Regex.Match(s ?? "", @"(\d[\d\s  .]*)(?:,(\d{1,2}))?");
            if (!m.Success) return false;
            v = ToNumber(m.Groups[1].Value.Replace(".", ""), m.Groups[2].Success ? m.Groups[2].Value : null);
            return v > 0;
        }

        // ================================================================== en fond

        public static event Action<Watch, WatchChange> Changed;
        public static event Action Refreshed;
        static Timer loop;
        static int busy;

        public static void Start()
        {
            if (loop != null) return;
            loop = new Timer(_ => Round(), null, TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(60));
        }

        public static bool Due(Watch w, DateTime now)
        {
            if (w.Paused) return false;
            int min = Math.Max(w.Mode == "produit" ? Shops.EveryMinutes : 15, w.Minutes);
            if (w.Fails > 0) min = Math.Min(min * (1 << Math.Min(w.Fails, 4)), 24 * 60);   // site en panne : on espace
            return (now - w.LastCheck).TotalMinutes >= min;
        }

        static void Round()
        {
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            List<Watch> todo; lock (All) todo = All.Where(w => Due(w, DateTime.Now)).ToList();
            Run(todo);
        }

        /// <summary>Vérifie les sites donnés, un par un, puis libère la place (« busy » est déjà pris). Rend combien ont changé.</summary>
        static int Run(List<Watch> todo)
        {
            int changed = 0;
            try
            {
                if (todo.Count == 0) return 0;
                foreach (var w in todo)
                {
                    var l = CheckFull(w, false);
                    if (l.Count > 0) changed++;
                    foreach (var c in l) if (c.Alert && Changed != null) Changed(w, c);
                    Thread.Sleep(1500);
                }
                Save();
                if (Refreshed != null) Refreshed();
            }
            catch { }
            finally { Interlocked.Exchange(ref busy, 0); }
            return changed;
        }

        /// <summary>Vérifie tout de suite tous les sites qui ne sont pas en pause, en tâche de fond. Rend leur nombre (-1 : une vérification tourne déjà) ; « done » reçoit combien ont changé.</summary>
        public static int CheckAll(Action<int> done)
        {
            List<Watch> todo; lock (All) todo = All.Where(w => !w.Paused).ToList();
            if (todo.Count == 0) return 0;
            if (Interlocked.Exchange(ref busy, 1) == 1) return -1;
            ThreadPool.QueueUserWorkItem(_ => { int n = Run(todo); if (done != null) done(n); });
            return todo.Count;
        }

        public static string NewId() { return Guid.NewGuid().ToString("N").Substring(0, 10); }
    }
}
