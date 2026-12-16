using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace MyDashboard.VeilleApp
{
    /// <summary>Un prix trouvé dans une boutique.</summary>
    public class ShopOffer
    {
        public string Site, Title, Url;
        public string Source;                 // le site lu (leDénicheur en regroupe beaucoup)
        public double Price;
        public double Ship = -1;              // livraison (-1 : pas indiquée)
        public string Note = "";              // « rupture », « occasion », « avec Prime »
        public bool Sure;                     // le titre correspond bien au produit cherché
        public bool Out;                      // pas achetable (rupture) : montré, jamais compté
        public DateTime Seen;

        public double Total() { return Price + Math.Max(0, Ship); }
        /// <summary>Ce qui reste le même d'une recherche à l'autre, pour se souvenir d'un « ce n'est pas lui ».</summary>
        public string Key() { return Shops.Squeeze(Site) + "|" + Shops.Squeeze(Title); }
    }

    /// <summary>La recherche du même produit ailleurs, attachée à une veille.</summary>
    public class ShopSearch
    {
        public string Query = "";
        public DateTime Last;
        public List<ShopOffer> Offers = new List<ShopOffer>();
        public List<string> No = new List<string>(), Yes = new List<string>();   // choix de l'utilisateur
        public List<string> Failed = new List<string>();                         // sites qui n'ont pas répondu la dernière fois
        public string Sheet = "";                                                // sa fiche sur leDénicheur, si l'utilisateur l'a donnée
        public double Told;                                                      // dernier prix « moins cher ailleurs » annoncé
    }

    /// <summary>
    /// Cherche un produit chez d'autres marchands : un comparateur (achatmoinscher.com), Bing Shopping (Amazon, Fnac, Darty, Boulanger…)
    /// et quelques magasins lus directement. Un site qui refuse les programmes (Cdiscount, PcComponentes, la recherche de leDénicheur…)
    /// n'est pas forcé : ses prix viennent des deux premiers quand ils les ont. Une fiche de leDénicheur donnée par l'utilisateur se lit, elle.
    /// </summary>
    public static class Shops
    {
        public const int EveryMinutes = 720;       // jamais plus de deux recherches par jour et par produit
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        class Source { public string Name; public Func<ShopSearch, Func<string, string>, List<ShopOffer>> Find; }

        static readonly Source[] Sources =
        {
            new Source { Name = "achatmoinscher.com", Find = (s, get) => Comparator(s.Query, get) },
            new Source { Name = "Bing Shopping", Find = (s, get) => Bing(get("https://www.bing.com/shop?q=" + Plus(s.Query) + "&cc=fr")) },
            new Source { Name = "LDLC", Find = (s, get) => Ldlc(get("https://www.ldlc.com/recherche/" + Plus(s.Query) + "/"), "LDLC", "https://www.ldlc.com") },
            new Source { Name = "Rue du Commerce", Find = (s, get) => Ldlc(get("https://www.rueducommerce.fr/recherche/" + Plus(s.Query) + "/"), "Rue du Commerce", "https://www.rueducommerce.fr") },
            new Source { Name = "E.Leclerc", Find = (s, get) => Leclerc(get("https://www.e.leclerc/recherche?q=" + Plus(s.Query))) },
            new Source { Name = "Alternate", Find = (s, get) => Alternate(get("https://www.alternate.fr/listing.xhtml?q=" + Plus(s.Query))) },
            new Source { Name = Sheet, Find = (s, get) => s.Sheet.Length == 0 ? new List<ShopOffer>() : DenicheurShops(get(s.Sheet), s.Query) },
        };
        const string Sheet = "leDénicheur";
        /// <summary>Les sites où la fiche entière est celle du produit : on ne rejuge pas le titre de chaque boutique.</summary>
        static bool Whole(string source) { return source == Sheet || source == "achatmoinscher.com"; }
        public static string SourceNames(ShopSearch s) { return string.Join(", ", Sources.Where(x => x.Name != Sheet || s.Sheet.Length > 0).Select(x => x.Name)); }

        static string Plus(string q) { return string.Join("+", q.Split(new[] { ' ', '/', '+' }, StringSplitOptions.RemoveEmptyEntries).Select(Uri.EscapeDataString)); }

        static string Get(string url) { string f; return Watcher.Fetch(url, out f); }

        // ================================================================== chercher

        /// <summary>Interroge tous les sites. « failed » : ceux qui n'ont pas répondu.</summary>
        public static List<ShopOffer> Search(ShopSearch what, out List<string> failed)
        {
            var jobs = Sources.Select(s => Task.Run(() => s.Find(what, Get))).ToArray();
            try { Task.WaitAll(jobs, 90000); } catch { }
            var all = new List<ShopOffer>(); failed = new List<string>();
            for (int i = 0; i < jobs.Length; i++)
            {
                if (jobs[i].Status != TaskStatus.RanToCompletion) { failed.Add(Sources[i].Name); continue; }
                foreach (var o in jobs[i].Result) { o.Source = Sources[i].Name; o.Seen = DateTime.Now; all.Add(o); }
            }
            return Rank(what.Query, all);
        }

        /// <summary>Garde ce qui ressemble au produit, marque ce qui est sûr, enlève les doublons, le moins cher d'abord.</summary>
        public static List<ShopOffer> Rank(string query, List<ShopOffer> all)
        {
            var res = new List<ShopOffer>();
            foreach (var o in all)
            {
                if (o.Price <= 0 || !Links.IsWeb(o.Url)) continue;
                int m = Whole(o.Source) ? (o.Sure ? 2 : 1) : Match(query, o.Title);
                if (m == 0) continue;
                if ((UsedWords.IsMatch(Plain(o.Title)) || Regex.IsMatch(SiteRoot(o.Site), "^(backmarket|rebuy|certideal|easycash|cashconverters|recommerce)")) && o.Note.Length == 0) o.Note = "occasion ou reconditionné";
                if (m == 2 && o.Source == "Bing Shopping" && !Known.Contains(SiteRoot(o.Site))) { m = 1; if (o.Note.Length == 0) o.Note = "vendeur à vérifier"; }
                o.Sure = m == 2 && (!IsUsed(o) || UsedWords.IsMatch(Plain(query)));
                var twin = res.FirstOrDefault(x => SiteRoot(x.Site) == SiteRoot(o.Site) && Math.Abs(x.Price - o.Price) < .01);
                if (twin != null) { if (!twin.Sure && o.Sure) twin.Sure = true; if (twin.Ship < 0) twin.Ship = o.Ship; continue; }
                res.Add(o);
            }
            return res.OrderBy(x => x.Total()).Take(60).ToList();
        }

        /// <summary>Les enseignes connues. Bing affiche aussi des sites inconnus, d'autres comparateurs et des boutiques étrangères : ceux-là sont à vérifier.</summary>
        static readonly HashSet<string> Known = new HashSet<string>(("amazon fnac darty boulanger cdiscount ldlc materielnet topachat rueducommerce cybertek grosbill eleclerc leclerc carrefour auchan conforama but leroymerlin castorama manomano electrodepot ubaldi micromania cultura decathlon " +
            "zalando sony samsung apple dyson lego nike adidas intersport gosport hp lenovo dell logitech logitechg asus microsoft sephora nocibe marionnaud pccomponentes alternate bureauvallee joueclub kingjouet lagranderecre ikea maisonsdumonde laredoute galerieslafayette courir footlocker jdsports " +
            "sonvideo cobrason cobra thomann woodbrass baxmusic baxshop norauto feuvert oscaro villatech corsair razer steelseries delonghi philips bosch seb rowenta moulinex bricodepot gifi action lidl aldi bricomarche truffaut jardiland gamecash easycash philibert smythstoys").Split(' '));

        static bool IsUsed(ShopOffer o) { return o.Note.StartsWith("occasion"); }

        public static string SiteRoot(string site) { return Regex.Replace(Squeeze(site), "(marketplace|fr|com|mp)$", "").Replace("marketplace", "").Replace("france", ""); }

        // ================================================================== est-ce le même produit ?

        public static string Plain(string s)
        {
            var d = WebUtility.HtmlDecode(s ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (char c in d)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                sb.Append(char.IsLetterOrDigit(c) || ((c == '.' || c == ',') && sb.Length > 0 && char.IsDigit(sb[sb.Length - 1])) ? c : ' ');
            }
            var t = Regex.Replace(sb.ToString(), @"[.,](?!\d)", " ").Replace(',', '.');
            t = Regex.Replace(t, @"\b(blanche?s?|white)\b", "blanc"); t = Regex.Replace(t, @"\b(noire?s?|black)\b", "noir");
            t = Regex.Replace(t, @"\bplaystation ?(\d)\b", "ps$1"); t = Regex.Replace(t, @"\b(digitale?|numerique)\b", "digital");
            t = Regex.Replace(t, @"(\d) ?(?:gb|go|g)\b", "$1go"); t = Regex.Replace(t, @"(\d) ?(?:tb|to)\b", "$1to");
            t = Regex.Replace(t, @"(\d) (ml|cl|kg|w|hz|mah|mm|cm)\b", "$1$2");
            return Regex.Replace(t, @"\s+", " ").Trim();
        }

        public static string Squeeze(string s) { return Regex.Replace(Plain(s), @"[^a-z0-9]", ""); }

        const string UnitList = "go|to|ml|cl|kg|w|hz|mah|mm|cm";
        static readonly Regex Unit = new Regex(@"^([\d.]+)(" + UnitList + ")$", RegexOptions.Compiled);
        static readonly Regex UsedWords = new Regex(@"\b(occasion|reconditionnee?s?|refurbished|renewed|seconde main)\b", RegexOptions.Compiled);
        static readonly Regex Accessory = new Regex(@"\b(coque|housse|etui|compatible|compatibles|remplacement|waterblock|sticker|skin|autocollant|film|rechange|coussinets?|oreillettes|rouleaux?|facade|cover|stand|disc drive|refroidisseur|prefiltres?|couvre|earpads?|replacement)\b", RegexOptions.Compiled);
        static readonly Regex StartAccessory = new Regex(@"^(\w+ )?(support|cable|chargeur|adaptateur|protection|station|sac|sacoche|brosse|filtre|batterie|telecommande|bracelet|verre|filtres|hub|kit|accessoires?|ventilateurs?|dissipateur|manette|lecteur|tapis|boite)\b", RegexOptions.Compiled);
        /// <summary>Les mots qui changent le produit : « RTX 4070 » et « RTX 4070 Ti » ne sont pas le même.</summary>
        static readonly HashSet<string> Variants = new HashSet<string>("xt xtx ti super gre pro max plus mini ultra lite slim tkl oled evo blanc digital junior kids pack lot bundle".Split(' '));
        static readonly HashSet<string> Filler = new HashSet<string>(("le la les un une des de du d l a au aux et ou en avec sans pour sur par the of with and for carte cartes graphique graphiques gaming gamer edition jeu jeux console ordinateur portable pc noir gris clavier souris casque ecran moniteur " +
            "aspirateur balai fil machine cafe smartphone telephone chaussures baskets homme femme processeur disque ssd nvme interne externe neuf officiel nouveau modele version oc gddr6 gddr6x gddr7 pcie").Split(' '));

        static HashSet<string> Words(string plain)
        {
            var set = new HashSet<string>();
            foreach (var w in plain.Split(' '))
            {
                if (w.Length == 0) continue;
                set.Add(w);
                if (Unit.IsMatch(w)) continue;
                foreach (Match m in Regex.Matches(w, @"[a-z]+|\d+")) set.Add(m.Value);   // « rx9070xt » contient rx, 9070 et xt
            }
            return set;
        }

        static bool Has(HashSet<string> words, string squeezed, string w)
        {
            if (words.Contains(w)) return true;
            var parts = Regex.Matches(w, @"[a-z]+|\d+").Cast<Match>().Select(m => m.Value).ToList();
            if (parts.Count > 1 && parts.All(words.Contains)) return true;
            return w.Length >= 4 && Regex.IsMatch(squeezed, (char.IsDigit(w[0]) ? @"(?<!\d)" : "") + Regex.Escape(w) + (char.IsDigit(w[w.Length - 1]) ? @"(?!\d)" : ""));
        }

        /// <summary>0 : un autre produit. 1 : peut-être (une autre version, un titre vague). 2 : le même.</summary>
        public static int Match(string query, string title)
        {
            string q = Plain(query), t = Plain(title), sq = Regex.Replace(t, @"[^a-z0-9]", "");
            if (q.Length == 0 || t.Length == 0) return 0;
            if (Accessory.IsMatch(t) && !Accessory.IsMatch(q)) return 0;
            if (StartAccessory.IsMatch(t) && !StartAccessory.IsMatch(q)) return 0;
            var qw = Words(q); var tw = Words(t);
            var full = q.Split(' ').Distinct().ToList();
            int score = 2;
            // « filtres pour aspirateur Dyson V8 » : un accessoire, pas l'aspirateur
            var pour = Regex.Match(t, @"\b(?:pour|for|avec)((?: [\w.]+){1,4})");
            if (pour.Success && !Regex.IsMatch(q, @"\b(pour|for|avec)\b") && pour.Groups[1].Value.Trim().Split(' ').Any(w => w.Length > 1 && !Filler.Contains(w) && !Unit.IsMatch(w) && full.Contains(w))) score = 1;
            // les numéros (9070, V8, 42143) : ils désignent le modèle, il les faut tous
            var models = full.Where(w => w.Any(char.IsDigit) && !Unit.IsMatch(w) && !Filler.Contains(w)).ToList();
            foreach (var m in models)
            {
                if (!Has(tw, sq, m)) return 0;
                var x = new Regex(@"\b" + Regex.Escape(m) + @"(?: ?x|(?: tkl| pro| mini| plus) x)\b");        // « G915 X » n'est pas le « G915 »
                if (x.IsMatch(t) && !x.IsMatch(q)) score = 1;
            }
            // une capacité différente (8 Go au lieu de 16) : un autre modèle. Absente du titre : on ne sait pas, ça ne compte pas
            foreach (var g in full.Where(w => Unit.IsMatch(w)).GroupBy(w => Unit.Match(w).Groups[2].Value))
            {
                var mine = g.ToList(); string u = g.Key;
                var theirs = t.Split(' ').Where(w => Unit.IsMatch(w) && Unit.Match(w).Groups[2].Value == u).ToList();
                if (theirs.Count > 0 && !theirs.Any(mine.Contains)) return u == "go" || u == "to" ? 0 : 1;
            }
            // les autres mots
            var words = full.Where(w => !w.Any(char.IsDigit) && w.Length > 1 && !Filler.Contains(w) && !Variants.Contains(w)).ToList();
            if (words.Count > 0)
            {
                double share = words.Count(w => Has(tw, sq, w)) / (double)words.Count;
                if (share < .5 || (models.Count == 0 && share < .7)) return 0;
                if (share < .75) score = 1;
            }
            else if (models.Count == 0) return 0;
            foreach (var v in Variants) if (qw.Contains(v) != tw.Contains(v)) score = 1;
            return score;
        }

        // ================================================================== de la page d'un produit à ce qu'on cherche

        static readonly Regex Tail = new Regex(@"(\s+[|–—]\s+|\s+-\s+(?=[^-]*$)|\s*:\s*(?=[^:]*$)).*$", RegexOptions.Compiled);

        /// <summary>Ce qu'on cherche à partir du titre d'une page marchande : la marque et le modèle, sans le baratin.</summary>
        public static string Guess(string title)
        {
            var t = Regex.Replace(WebUtility.HtmlDecode(title ?? ""), @"\s+", " ").Trim();
            t = Regex.Replace(t, @"\s*:?\s*Amazon\.[a-z.]+\s*(:.*)?$", "", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"^(Amazon\.\w+\s*:\s*|Achat |Acheter )", "", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"\s*[\(\[][^\)\]]*[\)\]]", "");
            int cut = Regex.Split(t, @"\s+[|–—]\s+|,\s+|\s+-\s+|\s*:\s+|\s*…")[0].Length;
            if (t.Substring(0, cut).Split(' ').Length >= 3) t = t.Substring(0, cut);
            else t = Regex.Replace(t, @"\s+[|–—]\s+|,\s+|\s+-\s+|\s*:\s+|…", " ");
            var kept = new List<string>();
            foreach (var w in t.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = Plain(w);
                if (p.Length == 0 || (Filler.Contains(p) && p != "noir")) continue;
                kept.Add(w.Trim('"', '\'', '«', '»', ';'));
                if (kept.Count == 8) break;
            }
            return string.Join(" ", kept);
        }

        /// <summary>Le nom du produit dans l'adresse, quand la page refuse d'être lue (« /a123/Dyson-V8-Absolute »).</summary>
        public static string FromAddress(string url)
        {
            Uri u; if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return "";
            var best = u.AbsolutePath.Split('/').Select(s => Regex.Replace(Uri.UnescapeDataString(s), @"\.\w{2,5}$", "")).OrderByDescending(s => Regex.Matches(s, @"[-_+]").Count).First();
            return Regex.Matches(best, @"[-_+]").Count < 2 ? "" : Guess(Regex.Replace(best, @"[-_+]+", " "));
        }

        /// <summary>Le nom écrit dans les données produit de la page, sinon son titre.</summary>
        public static string NameOf(PageInfo p)
        {
            foreach (var d in JsonBlocks(p.Html ?? ""))
                foreach (var o in Walk(d)) if (Str(o, "@type") == "Product" && Str(o, "name").Length > 3) return WebUtility.HtmlDecode(Str(o, "name"));
            return p.Title ?? "";
        }

        // ================================================================== lecture des sites

        static IEnumerable<object> JsonBlocks(string html)
        {
            foreach (Match m in Regex.Matches(html, @"<script[^>]*application/ld\+json[^>]*>(.*?)</script>", RegexOptions.IgnoreCase | RegexOptions.Singleline))
            {
                object o = null;
                try { o = new JavaScriptSerializer { MaxJsonLength = 8 << 20, RecursionLimit = 60 }.DeserializeObject(m.Groups[1].Value.Trim()); } catch { }
                if (o != null) yield return o;
            }
        }

        static IEnumerable<IDictionary<string, object>> Walk(object o)
        {
            var d = o as IDictionary<string, object>;
            if (d != null)
            {
                yield return d;
                foreach (var v in d.Values) foreach (var x in Walk(v)) yield return x;
                yield break;
            }
            var l = o as object[];
            if (l != null) foreach (var v in l) foreach (var x in Walk(v)) yield return x;
        }

        static string Str(IDictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, Inv) : ""; }

        /// <summary>Les prix tels que les boutiques les écrivent : « 1 679€95 », « € 1.198,00 », « 1227,66 € », « 469.99 ».</summary>
        public static double Num(string s)
        {
            s = Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(s ?? "", "<[^>]+>", "")), @"[\s  ]", "");
            var m = Regex.Match(s, @"(\d[\d.,]*)(?:(?:€|EUR)(\d{2})(?!\d))?");
            if (!m.Success) return 0;
            var n = m.Groups[1].Value.TrimEnd('.', ',');
            if (m.Groups[2].Success && n.IndexOf(',') < 0) n = n.Replace(".", "") + "," + m.Groups[2].Value;
            if (n.IndexOf(',') >= 0) n = n.Replace(".", "").Replace(',', '.');
            else if (Regex.IsMatch(n, @"^\d{1,3}(\.\d{3})+$")) n = n.Replace(".", "");
            double v; return double.TryParse(n, NumberStyles.Float, Inv, out v) ? v : 0;
        }

        static string Clean(string html) { return Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html ?? "", "<[^>]+>", "")), @"\s+", " ").Trim(); }

        /// <summary>achatmoinscher.com : on cherche la fiche du produit, puis on lit les prix des boutiques qui le vendent.</summary>
        static List<ShopOffer> Comparator(string query, Func<string, string> get)
        {
            const string Root = "https://www.achatmoinscher.com";
            var ranked = ComparatorList(get(Root + "/recherche.php?q=" + Plus(query))).Select(o => new KeyValuePair<int, ShopOffer>(Match(query, o.Title), o)).Where(x => x.Key > 0).ToList();
            var take = ranked.Where(x => x.Key == 2).OrderBy(x => x.Value.Price).Take(3).ToList();   // souvent une fiche par couleur
            if (take.Count == 0) take = ranked.Take(2).ToList();
            var res = new List<ShopOffer>();
            foreach (var x in take)
            {
                Thread.Sleep(600);
                foreach (var o in ComparatorShops(get(x.Value.Url), x.Value.Title, x.Value.Url)) { o.Sure = x.Key == 2; res.Add(o); }
            }
            return res;
        }

        public static List<ShopOffer> ComparatorList(string html)
        {
            var res = new List<ShopOffer>();
            foreach (Match m in Regex.Matches(html ?? "", "class=\"product-name\">\\s*<a[^>]*href=\"(/comparateur-de-prix[^\"]+)\"[^>]*>(.*?)</a>.{0,200}?class=\"product-price\">(.*?)</p>", RegexOptions.Singleline))
                res.Add(new ShopOffer { Site = "achatmoinscher.com", Title = Clean(m.Groups[2].Value), Url = "https://www.achatmoinscher.com" + m.Groups[1].Value, Price = Num(m.Groups[3].Value) });
            return res;
        }

        /// <summary>Les boutiques d'une fiche. Le bouton de chaque boutique n'a pas d'adresse à lui : « Voir » ouvre la fiche.</summary>
        public static List<ShopOffer> ComparatorShops(string html, string product, string url)
        {
            var res = new List<ShopOffer>();
            foreach (var c in Regex.Split(html ?? "", "action=\"/voir_produit\\.php\"").Skip(1))
            {
                var site = Regex.Match(c, "class=\"site\">\\s*<img[^>]*alt=\"([^\"]+)\"");
                var price = Regex.Match(c, "class=\"prix\">(.*?)</p>", RegexOptions.Singleline);
                var all = Regex.Match(c, "liv_incl\">(.*?)</p>", RegexOptions.Singleline);
                var title = Regex.Match(c, "class=\"titreMarchand\">(.*?)</h3>", RegexOptions.Singleline);
                if (!site.Success || !price.Success) continue;
                string name = Clean(site.Groups[1].Value);
                double v = Num(price.Groups[1].Value), sum = all.Success ? Num(all.Groups[1].Value) : 0;
                res.Add(new ShopOffer { Site = name.Length > 0 && char.IsLower(name[0]) ? char.ToUpper(name[0]) + name.Substring(1) : name, Title = title.Success ? Clean(title.Groups[1].Value) : product, Url = url, Price = v, Ship = sum >= v && v > 0 ? Math.Round(sum - v, 2) : -1 });
            }
            return res;
        }

        public static List<ShopOffer> Bing(string html)
        {
            var res = new List<ShopOffer>(); var seen = new HashSet<string>();
            foreach (var c in Regex.Split(html ?? "", "data-offerId=").Skip(1))
            {
                var title = Regex.Match(c, "br-offTtl[^>]*><span title=\"([^\"]*)\"");
                var price = Regex.Match(c, "class=\"br-price\">([^<]*)<");
                var link = Regex.Match(c, "href=\"([^\"]+)\"");
                if (!title.Success || !price.Success || !link.Success || price.Groups[1].Value.IndexOf('€') < 0) continue;
                string url = RealLink(WebUtility.HtmlDecode(link.Groups[1].Value)), site = Clean(Regex.Match(c, "br-offSlrTxt\">([^<]*)").Groups[1].Value);
                if (site.Length == 0) { Uri u; if (Uri.TryCreate(url, UriKind.Absolute, out u)) site = u.Host.Replace("www.", ""); }
                site = Regex.Replace(site, @"[\s_]+(FR|MP)$", "");
                var t = Clean(title.Groups[1].Value);
                if (!seen.Add(site + t + price.Groups[1].Value)) continue;
                res.Add(new ShopOffer { Site = site, Title = t, Url = url, Price = Num(price.Groups[1].Value) });
            }
            return res;
        }

        /// <summary>L'adresse de la boutique cachée dans un lien de publicité (sinon le lien tel quel).</summary>
        public static string RealLink(string url)
        {
            try
            {
                var m = Regex.Match(url, @"[?&]u=([\w%-]+)");
                if (m.Success)
                {
                    var s = Uri.UnescapeDataString(m.Groups[1].Value).Replace('-', '+').Replace('_', '/');
                    var real = Uri.UnescapeDataString(Encoding.UTF8.GetString(Convert.FromBase64String(s.PadRight((s.Length + 3) / 4 * 4, '='))));
                    if (Links.IsWeb(real)) url = real;
                }
                // redirections de régies : l'adresse finale est souvent écrite en paramètre
                m = Regex.Match(url, @"^https?://(?:ad\.doubleclick\.net|delupe\.fr|s\.click\.aliexpress\.com)/.*?(?:ds_dest_url|uri|dl_target_url)=(https?(?::|%3A)[^&]+)", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    var real = m.Groups[1].Value.IndexOf("://", StringComparison.Ordinal) > 0 ? url.Substring(m.Groups[1].Index) : Uri.UnescapeDataString(m.Groups[1].Value);
                    if (Links.IsWeb(real)) url = real;
                }
            }
            catch { }
            return url;
        }

        public static List<ShopOffer> Leclerc(string html)
        {
            var res = new List<ShopOffer>();
            foreach (var c in Regex.Split(html ?? "", "<article[^>]*data-product-card").Skip(1).Take(40))
            {
                var link = Regex.Match(c, "href=\"(/fp/[^\"]+)\"[^>]*title=\"([^\"]+)\"");
                var price = Regex.Match(c, @"nouveau prix ([\d\s  .,]+)\s?€|>Prix ([\d\s  .,]+)\s?€");
                if (!link.Success || !price.Success) continue;
                res.Add(new ShopOffer { Site = "E.Leclerc", Title = Clean(link.Groups[2].Value), Url = "https://www.e.leclerc" + WebUtility.HtmlDecode(link.Groups[1].Value), Price = Num(price.Groups[1].Success ? price.Groups[1].Value : price.Groups[2].Value) });
            }
            return res;
        }

        /// <summary>Les boutiques d'une fiche de leDénicheur.</summary>
        public static List<ShopOffer> DenicheurShops(string html, string product)
        {
            var t = (html ?? "").Replace("\\\"", "\"");
            var cuts = Regex.Matches(t, "\"shopOfferId\"").Cast<Match>().Select(m => m.Index).ToList();
            var shops = new Dictionary<string, string>();
            var rows = new Dictionary<string, KeyValuePair<string, ShopOffer>>();
            const string S = "\"((?:[^\"\\\\]|\\\\.)*)\"";
            for (int i = 0; i < cuts.Count; i++)
            {
                int end = i + 1 < cuts.Count ? cuts[i + 1] : Math.Min(t.Length, cuts[i] + 6000);
                var c = t.Substring(cuts[i], end - cuts[i]);
                var link = Regex.Match(c, "\"clickoutUrl\":" + S);
                var price = Regex.Match(c, "\"price\":\\{\"amount\":([\\d.]+),\"currency\":\"EUR\"\\}");
                if (!link.Success || !price.Success) continue;
                string url = link.Groups[1].Value.Replace("\\\\u0026", "&").Replace("\\u0026", "&");
                var id = Regex.Match(url, @"/go-to-shop/(\d+)/");
                if (!id.Success || !url.StartsWith("https://ledenicheur.fr/", StringComparison.OrdinalIgnoreCase)) continue;
                var shop = Regex.Match(c, "\"shop\":\\{\"name\":" + S);
                if (shop.Success) shops[id.Groups[1].Value] = shop.Groups[1].Value;
                if (rows.ContainsKey(url)) continue;
                string state = Regex.Match(c, "\"stockStatus\":\"(\\w+)\"").Groups[1].Value, cond = Regex.Match(c, "\"condition\":\"(\\w+)\"").Groups[1].Value;
                var o = new ShopOffer { Title = product, Url = url, Price = Num(price.Groups[1].Value), Out = state == "OutOfStock" };
                var ship = Regex.Match(c, "\"shipping\":\\{\"nodes\":\\[\\{\"price\":\\{\"amount\":([\\d.]+)");
                if (ship.Success) o.Ship = Num(ship.Groups[1].Value);
                o.Note = o.Out ? "rupture" : cond.Length > 0 && cond != "New" && cond != "Unknown" ? "occasion ou reconditionné" : c.Contains("\"isPaidMembership\":true") ? "avec abonnement" : "";
                rows[url] = new KeyValuePair<string, ShopOffer>(id.Groups[1].Value, o);
            }
            foreach (var r in rows.Values) { string n; r.Value.Site = shops.TryGetValue(r.Key, out n) ? WebUtility.HtmlDecode(n) : "Une boutique"; }
            // la même boutique au même prix avec et sans abonnement : celle sans suffit
            return rows.Values.Select(r => r.Value).Where(o => o.Price > 0).OrderBy(o => o.Note == "avec abonnement" ? 1 : 0).ToList();
        }

        /// <summary>LDLC et Rue du Commerce ont la même page de résultats.</summary>
        public static List<ShopOffer> Ldlc(string html, string site, string root)
        {
            var res = new List<ShopOffer>();
            foreach (var c in Regex.Split(html ?? "", "class=\"pdt-item\"").Skip(1).Take(25))
            {
                var title = Regex.Match(c, "<h3[^>]*>(.*?)</h3>", RegexOptions.Singleline);
                var link = Regex.Match(c, "href=\"(/(?:fiche|p)/[^\"#]+)");
                var price = Regex.Match(c, "class=\"new-price\"[^>]*>(.*?)</div>", RegexOptions.Singleline);
                if (!price.Success) price = Regex.Match(c, "class=\"price\"[^>]*>((?:(?!<div).)*?)</div>", RegexOptions.Singleline);
                if (!title.Success || !link.Success || !price.Success) continue;
                bool none = Regex.IsMatch(c, @">\s*(Rupture|Indisponible)", RegexOptions.IgnoreCase);
                res.Add(new ShopOffer { Site = site, Title = Clean(title.Groups[1].Value), Url = root + link.Groups[1].Value, Price = Num(Regex.Replace(price.Groups[1].Value, "<span class=\"sr-only\">.*?</span>", "")), Out = none, Note = none ? "rupture" : "" });
            }
            return res;
        }

        public static List<ShopOffer> Alternate(string html)
        {
            var res = new List<ShopOffer>();
            foreach (Match m in Regex.Matches(html ?? "", "<a href=\"([^\"]+)\"[^>]*class=\"[^\"]*productBox[^\"]*\"(.*?)</a>", RegexOptions.Singleline))
            {
                var title = Regex.Match(m.Groups[2].Value, "class=\"product-name[^\"]*\">(.*?)</div>", RegexOptions.Singleline);
                var price = Regex.Match(m.Groups[2].Value, "class=\"price[^\"]*\">([^<]+)<");
                if (title.Success && price.Success) res.Add(new ShopOffer { Site = "Alternate", Title = Clean(title.Groups[1].Value), Url = (m.Groups[1].Value.StartsWith("/") ? "https://www.alternate.fr" : "") + m.Groups[1].Value, Price = Num(price.Groups[1].Value) });
                if (res.Count >= 25) break;
            }
            return res;
        }

        // ================================================================== avec une veille

        /// <summary>Les prix qui comptent : le bon produit, en vente, pas refusé par l'utilisateur, pas sur la page déjà suivie.</summary>
        public static List<ShopOffer> Good(Watch w)
        {
            if (w.Shop == null) return new List<ShopOffer>();
            var s = w.Shop; var offers = s.Offers;
            var l = offers.Where(o => !o.Out && !SameSite(w, o) && !s.No.Contains(o.Key()) && (o.Sure || s.Yes.Contains(o.Key()))).OrderBy(o => o.Total()).ToList();
            // un prix deux fois plus bas que les autres est presque toujours autre chose (accessoire, pièce, arnaque)
            double mid = w.Mode == "prix" && w.Number > 0 ? w.Number : l.Count > 0 ? l[l.Count / 2].Total() : 0;
            return l.Where(o => o.Total() >= mid * .45 || s.Yes.Contains(o.Key())).ToList();
        }

        /// <summary>Ce qui a été trouvé sans être sûr : montré à part.</summary>
        public static List<ShopOffer> Doubtful(Watch w)
        {
            if (w.Shop == null) return new List<ShopOffer>();
            var list = Good(w); var good = new HashSet<ShopOffer>(list); var s = w.Shop;
            double floor = (list.Count > 0 ? list[list.Count / 2].Total() : w.Number) * .25;      // quatre fois moins cher : un accessoire, inutile de le montrer
            return s.Offers.Where(o => o.Total() >= floor && !good.Contains(o) && !SameSite(w, o) && !s.No.Contains(o.Key())).OrderBy(o => o.Out ? 1 : 0).ThenBy(o => o.Total()).ToList();
        }

        static bool SameSite(Watch w, ShopOffer o)
        {
            if (w.Mode != "prix" || string.IsNullOrEmpty(w.Url)) return false;
            string host; try { host = new Uri(w.Url).Host; } catch { return false; }
            var root = SiteRoot(o.Site);
            return root.Length > 2 && Squeeze(host).Contains(root);
        }

        /// <summary>Un écart qui vaut la peine d'être signalé : au moins 1 € et 1 %.</summary>
        public static bool Less(double now, double before) { return before > 0 && now < before - Math.Max(1, before * .01) + .004; }

        /// <summary>Range les prix trouvés dans la veille, et rend ce qui mérite d'être annoncé (null : rien).</summary>
        public static WatchChange Update(Watch w, List<ShopOffer> found, List<string> failed, bool first, DateTime now)
        {
            var s = w.Shop;
            // un site qui ne répond pas garde ses prix d'avant pendant deux jours, sinon le meilleur prix sauterait sans raison
            var old = s.Offers.Where(o => failed.Contains(o.Source) && (now - o.Seen).TotalHours < 48).ToList();
            s.Offers = found.Concat(old).OrderBy(o => o.Total()).ToList();
            s.Failed = failed; s.Last = now;
            var best = Good(w).FirstOrDefault();
            WatchChange ch = null;
            if (w.Mode == "produit")
            {
                w.LastCheck = now;
                bool mute = failed.Count >= Sources.Length - (s.Sheet.Length > 0 ? 0 : 1);
                w.Error = mute ? "aucun site n'a répondu" : null;
                w.Fails = mute ? w.Fails + 1 : 0;
                if (best == null)
                {
                    if (mute) return null;
                    if (first) { w.Number = 0; w.Value = ""; }
                    else if (w.Number > 0) w.Error = "plus aucune boutique ne le propose (c'est le dernier prix connu)";
                    return null;
                }
                double v = best.Total();
                if (!first && w.Number > 0 && Math.Abs(v - w.Number) > .004)
                {
                    ch = new WatchChange { When = now, Before = w.Value, After = Watcher.Money(v), Where = best.Site };
                    // sans seuil, seule une vraie baisse prévient : entre quinze boutiques, les prix bougent tout le temps
                    ch.Alert = w.Below > 0 ? Watcher.PriceAlert(w.Below, w.Number, v) : Less(v, w.Number);
                }
                Watcher.RecordPrice(w, v, now);
                w.Number = v; w.Value = Watcher.Money(v);
            }
            else
            {
                bool cheaper = best != null && Less(best.Total(), w.Number);
                if (!cheaper) { s.Told = 0; return null; }
                if (w.Below > 0 && best.Total() > w.Below + .004) return null;
                if (s.Told > 0 && !Less(best.Total(), s.Told)) return null;      // déjà annoncé
                s.Told = best.Total();
                if (first) return null;                                           // il vient de le voir à l'écran
                ch = new WatchChange { When = now, Before = w.Value, After = Watcher.Money(best.Total()), Where = best.Site, Alert = true };
            }
            if (ch != null) Watcher.Keep(w, ch);
            return ch;
        }

        /// <summary>Après un « c'est lui » ou « ce n'est pas lui » : refait le compte avec les prix déjà trouvés, sans alerte.</summary>
        public static void Recount(Watch w)
        {
            var s = w.Shop; var failed = s.Failed;
            Update(w, s.Offers.Where(o => !failed.Contains(o.Source)).ToList(), failed, true, s.Last);
        }

        /// <summary>Cherche maintenant et met la veille à jour.</summary>
        public static WatchChange Refresh(Watch w, bool first)
        {
            List<string> failed;
            var found = Search(w.Shop, out failed);
            return Update(w, found, failed, first, DateTime.Now);
        }
    }
}
