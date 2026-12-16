using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace MyDashboard.VeilleApp
{
    /// <summary>--veille-test &lt;fichier&gt; [url] : tests sans fenêtre (rien n'est enregistré dans la liste de Scotty).</summary>
    public static class SelfTest
    {
        const string Product = @"<html><head><title>Clavier Logitech G915 TKL - LDLC</title>
<script type=""application/ld+json"">{""@type"":""Product"",""offers"":{""@type"":""Offer"",""price"":""{P}"",""priceCurrency"":""EUR""}}</script>
<style>.a{color:red}</style></head><body>
<div>Clavier Logitech G915 TKL</div><div>Prix <span>{P2} €</span></div>
<div>Prix conseillé 229,99 €</div><p>Livraison à domicile 5,99&nbsp;€</p>
<div>Vous aimerez aussi</div><div>Logitech G PRO X TKL</div><div>139<sup>99</sup>€</div>
<div>{STOCK}</div><div>Mis à jour il y a {N} minutes</div>
</body></html>";

        static string Page(string p, string p2, string stock, int n)
        {
            return Product.Replace("{P}", p).Replace("{P2}", p2).Replace("{STOCK}", stock).Replace("{N}", n.ToString());
        }

        public static void Run(string outFile, string url)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            var t0 = DateTime.Now;
            try
            {
                // ------------------------------------------------------------------ lecture
                var p = Watcher.Parse(Page("169.99", "169,99", "En stock", 5));
                check(p.Title == "Clavier Logitech G915 TKL - LDLC", "Titre : « " + p.Title + " »");
                check(!p.Lines.Any(l => l.Contains("color:red") || l.Contains("@type")), "Scripts et styles ignorés");
                check(p.Lines.Contains("En stock") && p.Lines.Contains("Prix conseillé 229,99 €"), "Texte visible ligne par ligne");
                sb.AppendLine("(info) prix : " + string.Join(" | ", p.Prices.Select(h => h.Text + " ← " + h.Context)));
                check(p.Prices.Count > 0 && p.Prices[0].Structured && Math.Abs(p.Prices[0].Value - 169.99) < 0.001, "Prix des données produit trouvé en premier");
                check(p.Prices.Any(h => !h.Structured && h.Value == 229.99 && h.Context.Contains("Prix conseillé")), "Prix conseillé avec son contexte");
                check(p.Prices.Any(h => Math.Abs(h.Value - 5.99) < 0.001), "Prix avec espace insécable (5,99 €)");
                check(p.Prices.Any(h => Math.Abs(h.Value - 139.99) < 0.001) && !p.Prices.Any(h => h.Value == 99), "Centimes en exposant (139<sup>99</sup> €)");
                check(Watcher.ToNumber("1 299", "9") == 1299.9 && Watcher.ToNumber("1.299", null) == 1299 && Watcher.ToNumber("49", "") == 49, "Nombres : 1 299,9 / 1.299 / 49");
                check(Watcher.Money(1299.9) == "1 299,90 €".Replace(' ', ' ') || Watcher.Money(1299.9).Replace(' ', ' ').Replace(' ', ' ') == "1 299,90 €", "Format : « " + Watcher.Money(1299.9) + " »");
                var dollars = Watcher.Parse("<div>Price</div><div>$1,049.50</div>");
                check(dollars.Prices.Any(h => Math.Abs(h.Value - 1049.5) < 0.001), "Prix en dollars ($1,049.50)");

                // ------------------------------------------------------------------ page type Amazon (31 prix sur la capture de Scotty)
                var amz = Watcher.Parse(@"<html><head><title>CORSAIR Vengeance DDR5</title></head><body>
<div>Vêtements</div><div>Moins de 10 €</div><div>Plus de 500 €</div>
<div id=""corePriceDisplay_desktop_feature_div""><span class=""a-price priceToPay""><span class=""a-offscreen"">549,99&nbsp;€</span><span aria-hidden=""true"">549<sup>99</sup>€</span></span></div>
<div>Prix : 549,99 €</div><div>Ajouter une protection</div><div>Assurance casse 2 ans 6,69 €</div>
<div>Payer en 4 fois 137,49 € (Application en ligne)</div><div>Livraison 8,59 €</div><div>Autres vendeurs</div><div>Neuf 549,99 €</div>
<div>Produits similaires</div><div>Kingston Fury 187,64 €</div></body></html>");
                var ch = Watcher.Choices(amz.Prices);
                sb.AppendLine("(info) choix Amazon : " + string.Join(" | ", ch.Select(h => h.Text + (h.Side ? " [à côté]" : "") + " ← " + h.Context)));
                check(ch.Count > 0 && ch[0].Structured && Math.Abs(ch[0].Value - 549.99) < 0.001, "Amazon : prix de l'encadré d'achat en premier");
                check(ch.Count(h => Math.Abs(h.Value - 549.99) < 0.001) == 1, "Un seul choix par montant (549,99 € n'apparaît qu'une fois)");
                check(new[] { 10, 500, 6.69, 137.49, 8.59 }.All(v => ch.Any(h => Math.Abs(h.Value - v) < 0.001 && h.Side)), "Filtres, assurance, 4 fois, livraison marqués « à côté du produit »");
                check(ch.Any(h => Math.Abs(h.Value - 187.64) < 0.001 && !h.Side) && ch.Last().Side, "Autres produits gardés, les « à côté » à la fin");
                var noData = Watcher.Choices(Watcher.Parse("<div>Moins de 10 €</div><div>Écran 199 €</div><div>Livraison 5 €</div><div>Total 199 €</div><div>Câble 9 €</div>").Prices);
                check(noData.Count > 0 && noData[0].Likely && noData[0].Value == 199, "Sans données produit : le montant le plus écrit proposé en premier");
                var fake = Watcher.Parse(@"<script>var x={""price"":6.69}</script><div>Prix 549,99 €</div>");
                check(!fake.Prices.Any(h => h.Structured), "Un « price » caché qui n'est pas dans le texte est ignoré");

                // ------------------------------------------------------------------ retrouver le bon prix
                var conseil = p.Prices.First(h => h.Context.Contains("Prix conseillé"));
                var p2 = Watcher.Parse("<div>Nouveau : promo de Noël 10 €</div>" + Page("149.99", "149,99", "En stock", 5).Replace("229,99", "219,99"));
                var again = Watcher.Pick(p2.Prices, conseil.Context, conseil.Index);
                check(again != null && Math.Abs(again.Value - 219.99) < 0.001, "Prix retrouvé par son contexte même si la page a bougé (" + (again == null ? "rien" : again.Text) + ")");
                check(Math.Abs(Watcher.Pick(p2.Prices, Watcher.Structured, 0).Value - 149.99) < 0.001, "Prix des données produit retrouvé");

                // ------------------------------------------------------------------ mode prix
                var w = new Watch { Mode = "prix", PriceContext = Watcher.Structured };
                Watcher.Baseline(w, p);
                check(w.Value == Watcher.Money(169.99) && w.History.Count == 0 && !w.Unseen, "Départ : " + w.Value + ", pas d'alerte");
                check(Watcher.Apply(w, Watcher.Parse(Page("169.99", "169,99", "En stock", 9)), false) == null, "Même prix → rien");
                var c = Watcher.Apply(w, p2, false);
                check(c != null && c.Alert && w.Unseen && w.Number == 149.99, "Baisse détectée");
                check(c != null && Watcher.Describe(w, c).Contains("baisse de 20 €"), "Alerte : « " + (c == null ? "" : Watcher.Describe(w, c)) + " »");
                var wb = new Watch { Mode = "prix", PriceContext = Watcher.Structured, Below = 150 };
                Watcher.Baseline(wb, p);
                var c1 = Watcher.Apply(wb, Watcher.Parse(Page("159.99", "159,99", "", 1)), false);
                var c2 = Watcher.Apply(wb, p2, false);
                check(c1 != null && !c1.Alert && c2 != null && c2.Alert, "Seuil 150 € : 159,99 noté sans alerte, 149,99 alerte");
                check(wb.Prices.Count == 3 && wb.Prices[0].V == 169.99 && wb.Prices[2].V == 149.99, "Courbe : 3 relevés (départ, 159,99, 149,99)");
                check(Watcher.PriceAlert(150, 149.99, 145) && !Watcher.PriceAlert(150, 145, 148) && !Watcher.PriceAlert(150, 148, 160) && Watcher.PriceAlert(150, 160, 140), "Seuil : rebaisse dessous → alerte ; remonte en restant dessous → rien ; repasse dessous → alerte");
                check(Watcher.PriceAlert(0, 100, 120) && Watcher.PriceAlert(150, 151, 150), "Sans seuil : chaque changement ; pile au seuil compte");
                var wr = new Watch { Mode = "prix" };
                var d0 = new DateTime(2026, 12, 1, 10, 0, 0);
                Watcher.RecordPrice(wr, 99, d0); Watcher.RecordPrice(wr, 99, d0.AddHours(5)); Watcher.RecordPrice(wr, 99, d0.AddHours(25)); Watcher.RecordPrice(wr, 89, d0.AddHours(26));
                check(wr.Prices.Count == 3, "Courbe : même prix pas répété, sauf un point par jour");
                for (int i = 0; i < 600; i++) Watcher.RecordPrice(wr, 100 + i % 2, d0.AddDays(2).AddMinutes(i));
                check(wr.Prices.Count == Watcher.MaxPrices && wr.Prices[wr.Prices.Count - 1].V == 101, "Courbe limitée à " + Watcher.MaxPrices + " points (les plus anciens partent)");
                var old = new Watch { Mode = "prix", Number = 219.99, Value = "219,99 €", Added = d0 };
                old.Prices = null;
                old.History.Add(new WatchChange { When = d0.AddDays(5), Before = "249,99 €", After = "219,99 €" });
                old.History.Add(new WatchChange { When = d0.AddDays(2), Before = "1 259,99 €", After = "249,99 €" });
                var ser = Watcher.PriceSeries(old);
                check(ser.Count == 3 && ser[0].V == 1259.99 && ser[0].T == d0 && ser[2].V == 219.99, "Veille d'avant la courbe : refaite depuis l'historique (" + string.Join(" → ", ser.Select(x => x.V)) + ")");
                var js = new System.Web.Script.Serialization.JavaScriptSerializer();
                var back = js.Deserialize<Watch>(js.Serialize(wb));
                check(back.Prices.Count == 3 && Math.Abs(back.Prices[1].V - 159.99) < 0.001 && back.Below == 150, "Relevés et seuil enregistrés (JSON)");
                check(PriceChart.NiceStep(37) == 10 && PriceChart.NiceStep(180) == 50 && PriceChart.NiceStep(3) == 1, "Axe des prix : pas ronds (10, 50, 1)");
                var gone = Watcher.Apply(wb, Watcher.Parse("<div>Produit retiré</div>"), false);
                check(gone == null && wb.Error != null, "Prix disparu → erreur affichée, pas d'alerte");

                // ------------------------------------------------------------------ mode texte
                var wt = new Watch { Mode = "texte", Text = "rupture de STOCK", WhenAppears = false };
                Watcher.Baseline(wt, Watcher.Parse(Page("1", "1", "Rupture de stock", 1)));
                check(wt.Value == "présent", "Texte trouvé sans tenir compte des majuscules");
                var ct = Watcher.Apply(wt, p, false);
                check(ct != null && ct.Alert && Watcher.Describe(wt, ct) == "« rupture de STOCK » a disparu", "Disparition → alerte");
                var ct2 = Watcher.Apply(wt, Watcher.Parse(Page("1", "1", "Rupture de stock", 1)), false);
                check(ct2 != null && !ct2.Alert, "Réapparition notée sans alerte (on attendait la disparition)");

                // ------------------------------------------------------------------ mode page
                var wp = new Watch { Mode = "page", IgnoreNumbers = true };
                Watcher.Baseline(wp, p);
                check(Watcher.Apply(wp, Watcher.Parse(Page("169.99", "169,99", "En stock", 42)), false) == null, "Seuls des chiffres changent → ignoré");
                var cp = Watcher.Apply(wp, Watcher.Parse(Page("169.99", "169,99", "Plus que 2 en stock", 5)), false);
                check(cp != null && cp.Alert && cp.Added.Contains("Plus que 2 en stock") && cp.Removed.Contains("En stock"), "Ligne ajoutée et enlevée montrées");
                var wn = new Watch { Mode = "page", IgnoreNumbers = false };
                Watcher.Baseline(wn, p);
                check(Watcher.Apply(wn, Watcher.Parse(Page("169.99", "169,99", "En stock", 42)), false) != null, "Sans « ignorer les chiffres », le compteur compte");

                // ------------------------------------------------------------------ rythme
                var now = DateTime.Now;
                var d = new Watch { Minutes = 5, LastCheck = now.AddMinutes(-10) };
                check(!Watcher.Due(d, now) && Watcher.Due(new Watch { Minutes = 60, LastCheck = now.AddMinutes(-61) }, now), "Jamais plus d'une fois par quart d'heure");
                check(!Watcher.Due(new Watch { Minutes = 15, LastCheck = now.AddMinutes(-20), Fails = 2 }, now) && !Watcher.Due(new Watch { Minutes = 15, Paused = true }, now), "Site en panne espacé, pause respectée");

                // ------------------------------------------------------------------ vraie page (lecture seule)
                // ---------------------------------------------------------------- flux et adresses reconnues
                string atom = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<feed xmlns=""http://www.w3.org/2005/Atom""><title>Release notes from godot</title>
<link type=""text/html"" rel=""alternate"" href=""https://github.com/godotengine/godot/releases""/>
<entry><id>tag:github.com,2008:Repository/1/4.7.2</id><link rel=""alternate"" type=""text/html"" href=""https://github.com/godotengine/godot/releases/tag/4.7.2""/><title>4.7.2 &amp; correctifs</title></entry>
<entry><id>tag:github.com,2008:Repository/1/4.7.1</id><link rel=""alternate"" type=""text/html"" href=""https://github.com/godotengine/godot/releases/tag/4.7.1""/><title>4.7.1</title></entry>
</feed>";
                string ft;
                var fa = Feeds.Parse(atom, out ft);
                check(fa != null && fa.Count == 2 && fa[0].Title == "4.7.2 & correctifs" && fa[0].Link.EndsWith("/tag/4.7.2") && ft == "Release notes from godot", "Flux Atom (versions GitHub) lu : " + (fa == null ? "rien" : fa.Count + " entrées, « " + fa[0].Title + " »"));
                string rss = @"<?xml version=""1.0""?><!-- commentaire --><rss version=""2.0""><channel><title>Actus</title>
<item><title>SKIN DEEP</title><link><![CDATA[https://exemple.test/news/2]]></link><guid isPermaLink=""false"">n2</guid><description>&lt;p&gt;texte&lt;/p&gt;</description></item>
<item><title>Avant</title><link>https://exemple.test/news/1</link></item></channel></rss>";
                var fr = Feeds.Parse(rss, out ft);
                check(fr != null && fr.Count == 2 && fr[0].Id == "n2" && fr[0].Link == "https://exemple.test/news/2" && fr[1].Id == "https://exemple.test/news/1", "Flux RSS (actualités Steam) lu, l'identifiant manquant est remplacé par le lien");
                string fmod = @"{""name"":""flib"",""title"":""Factorio Library"",""releases"":[{""version"":""0.17.1"",""info_json"":{""factorio_version"":""2.0""}},{""version"":""0.17.2"",""info_json"":{""factorio_version"":""2.0""}}]}";
                var fm = Feeds.Parse(fmod, out ft);
                check(fm != null && fm.Count == 2 && fm[0].Id == "0.17.2" && fm[0].Title == "Factorio Library 0.17.2 (Factorio 2.0)" && ft == "Factorio Library", "Versions d'un mod Factorio lues, la plus récente d'abord : " + (fm == null ? "rien" : fm[0].Title));
                check(Feeds.Parse(Page("179.99", "179,99", "En stock", 3), out ft) == null && Feeds.Parse("{\"autre\":1}", out ft) == null && Feeds.Parse("", out ft) == null, "Une page ordinaire n'est pas prise pour un flux");

                var pg = Feeds.Recognize("https://github.com/godotengine/godot/tree/master/core");
                check(pg != null && pg.Url == "https://github.com/godotengine/godot/releases.atom" && pg.Mode == "flux", "Page GitHub → flux des versions du projet");
                var ps = Feeds.Recognize("https://store.steampowered.com/app/252490/Rust/");
                check(ps != null && ps.Url == "https://store.steampowered.com/feeds/news/app/252490/" && ps.Name == "Actualités de Rust", "Fiche Steam → actualités du jeu (" + (ps == null ? "" : ps.Name) + ")");
                var pf = Feeds.Recognize("https://mods.factorio.com/mod/flib?from=search");
                check(pf != null && pf.Url == "https://mods.factorio.com/api/mods/flib", "Mod Factorio → liste de ses versions");
                var pw = Feeds.Recognize("https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077");
                check(pw != null && pw.Url.EndsWith("/changelog/2009463077") && pw.Mode == "page", "Objet du Workshop → sa page des changements");
                check(Feeds.Recognize("https://www.ldlc.com/fiche/PB1.html") == null && Feeds.Recognize("https://github.com/") == null && Feeds.Recognize("pas une adresse") == null, "Une adresse ordinaire n'est pas détournée");

                var wf = new Watch { Mode = "flux", Name = "godot" };
                Watcher.Baseline(wf, Watcher.Parse(atom));
                check(wf.History.Count == 0 && wf.Lines.Count == 2 && wf.Value == "4.7.2 & correctifs", "Flux : état de départ noté sans alerte");
                check(Watcher.Apply(wf, Watcher.Parse(atom), false) == null, "Flux inchangé : rien");
                string atom2 = atom.Replace("<entry><id>tag:github.com,2008:Repository/1/4.7.2</id>", "<entry><id>tag:github.com,2008:Repository/1/4.8</id><link rel=\"alternate\" href=\"https://github.com/godotengine/godot/releases/tag/4.8\"/><title>4.8 stable</title></entry><entry><id>tag:github.com,2008:Repository/1/4.7.2</id>");
                var cf = Watcher.Apply(wf, Watcher.Parse(atom2), false);
                check(cf != null && cf.Alert && cf.Added.Count == 1 && cf.After.EndsWith("/tag/4.8") && Watcher.Describe(wf, cf) == "nouveau : « 4.8 stable »" && wf.Unseen, "Nouvelle entrée : alerte avec son titre (" + (cf == null ? "rien" : Watcher.Describe(wf, cf)) + ")");
                // le flux ne montre plus que la dernière entrée : les anciennes ne redeviennent pas « nouvelles » si elles reviennent
                string atomShort = atom2.Substring(0, atom2.IndexOf("<entry><id>tag:github.com,2008:Repository/1/4.7.2")) + "</feed>";
                check(Watcher.Apply(wf, Watcher.Parse(atomShort), false) == null && Watcher.Apply(wf, Watcher.Parse(atom2), false) == null, "Entrées sorties du flux puis revenues : pas de fausse alerte");
                check(Watcher.Apply(wf, Watcher.Parse(Page("1", "1", "x", 1)), false) == null && wf.Error != null, "Le flux devient une page ordinaire : erreur signalée, pas d'alerte");

                // ---------------------------------------------------------------- le même produit ailleurs (pages inventées, aucun réseau)
                check(Shops.Num("1 227,66 €") == 1227.66 && Shops.Num("268,99€") == 268.99 && Shops.Num("1.299,00 €") == 1299 && Shops.Num("rien") <= 0, "Prix lus : milliers, virgule, rien");
                Func<string, string, int> mt = Shops.Match;
                check(mt("Sony WH-1000XM5", "Casque audio Sony WH1000XM5 NOIR Bluetooth") == 2, "Même produit malgré le tiret et la couleur");
                check(mt("Sony WH-1000XM5", "Sony WH-1000XM4 Noir") == 0, "Autre modèle : écarté");
                check(mt("Sony WH-1000XM5", "Okuli Coussinets pour Sony WH-1000XM5 - Noir") < 2 && mt("Dyson V8 Absolute", "Filtres HEPA pour aspirateur Dyson V8 Absolute") < 2 && mt("PlayStation 5 Slim", "Sony PlayStation 5 Slim Vertical Stand") < 2, "Accessoires : jamais pris pour le produit");
                check(mt("Logitech G915 TKL", "Logitech G G915 TKL clavier") == 2 && mt("Logitech G915 TKL", "Logitech G915 X Lightspeed TKL") < 2 && mt("Logitech G915 TKL", "Logitech G - G915 TKL X") < 2, "G915 et G915 X ne sont pas confondus");
                check(mt("ASUS Prime Radeon RX 9070 XT", "ASUS Prime Radeon RX 9070 XT OC Edition 16GB") == 2 && mt("ASUS Prime Radeon RX 9070 XT", "ASUS Prime Radeon RX 9070 GRE OC") < 2, "9070 XT et 9070 GRE ne sont pas confondues");

                string card = "<p class=\"product-category\">11 e-boutiques</p><h4 class=\"product-name\"> <a onclick=\"ia(1);\" href=\"/comparateur-de-prix-Casque/x.html\" >SONY Casque WH1000XM5 Noir </a></h4><p class=\"product-price\">269,79€</p>";
                var cl = Shops.ComparatorList(card);
                check(cl.Count == 1 && cl[0].Price == 269.79 && cl[0].Title == "SONY Casque WH1000XM5 Noir" && cl[0].Url == "https://www.achatmoinscher.com/comparateur-de-prix-Casque/x.html", "Comparateur : liste des fiches lue");
                Func<string, string, string, string> shopHtml = (site, pr, all) => "<form method=\"post\" action=\"/voir_produit.php\"><span class=\"site\"><img class=\"lazy\" alt=\"" + site + "\"/></span><p class=\"prix\">" + pr + "</p><p class=\"text-dark h6 liv_incl\">" + all + " livraison incluse</p></form><h3 class=\"titreMarchand\"> Sony WH-1000XM5</h3>";
                var cs = Shops.ComparatorShops(shopHtml("darty", "269,99€", "269,99€") + shopHtml("Fnac", "209,00€", "217,29€"), "x", "https://exemple.test/");
                check(cs.Count == 2 && cs[0].Site == "Darty" && cs[0].Ship == 0 && cs[1].Ship == 8.29 && cs[1].Total() == 217.29, "Comparateur : boutiques, prix et livraison lus");
                string real = Convert.ToBase64String(Encoding.UTF8.GetBytes("https%3a%2f%2fwww.amazon.fr%2fdp%2fX1")).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                var bi = Shops.Bing("<div data-offerId=\"1\"><a href=\"https://www.bing.com/aclick?ld=a&amp;u=" + real + "&amp;n=1\"><div class=\"br-offTtl b\"><span title=\"Sony WH-1000XM5\">Sony…</span></div><div class=\"br-price\">268,99 €</div><span class=\"br-offSlrTxt\">Amazon FR</span></a></div>");
                check(bi.Count == 1 && bi[0].Site == "Amazon" && bi[0].Price == 268.99 && bi[0].Url == "https://www.amazon.fr/dp/X1", "Bing Shopping : boutique, prix et vraie adresse (sans passer par la publicité)");
                check(Shops.RealLink("https://exemple.test/a?u=pas-du-base64!") == "https://exemple.test/a?u=pas-du-base64!", "Lien bizarre : laissé tel quel");
                var le = Shops.Leclerc("<article data-x=\"1\" data-product-card class=\"c\"><a tabindex=\"0\" href=\"/fp/abc?offerId=2\" class=\"t\" title=\"Logitech G915\">L</a><span>Prix barré 210,39€, nouveau prix 187,89€, remise</span></article>");
                check(le.Count == 1 && le[0].Price == 187.89 && le[0].Url == "https://www.e.leclerc/fp/abc?offerId=2", "Leclerc : le nouveau prix, pas le prix barré");
                check(Shops.ComparatorList("<html>").Count + Shops.ComparatorShops("", "", "").Count + Shops.Bing(null).Count + Shops.Leclerc("x").Count + Shops.Ldlc("", "a", "b").Count + Shops.Alternate("").Count + Shops.DenicheurShops("", "").Count == 0, "Page vide ou changée : rien, sans erreur");

                Func<string, string, double, ShopOffer> offer = (src, site, v) => new ShopOffer { Source = src, Site = site, Title = "Sony WH-1000XM5", Price = v, Ship = 0, Url = "https://exemple.test/", Sure = true, Seen = t0 };
                var rk = Shops.Rank("Sony WH-1000XM5", new List<ShopOffer> { offer("Bing Shopping", "Fnac", 209), offer("Bing Shopping", "Boutique Inconnue", 99), offer("achatmoinscher.com", "Rebuy Boutique", 150) });
                check(rk.First(x => x.Site == "Fnac").Sure && !rk.First(x => x.Site == "Boutique Inconnue").Sure && rk.First(x => x.Site == "Rebuy Boutique").Note.StartsWith("occasion"), "Vendeur inconnu et occasion : à vérifier, pas comptés d'office");
                var none = new List<string>();
                var sw = new Watch { Mode = "produit", Name = "Casque", Shop = new ShopSearch { Query = "Sony WH-1000XM5" } };
                var sc0 = Shops.Update(sw, new List<ShopOffer> { offer("LDLC", "LDLC", 280), offer("Alternate", "Alternate", 270) }, none, true, t0);
                check(sc0 == null && sw.Number == 270 && Shops.Good(sw).Count == 2, "Produit : premier relevé sans alerte, le moins cher gardé");
                var sc1 = Shops.Update(sw, new List<ShopOffer> { offer("LDLC", "LDLC", 240), offer("Alternate", "Alternate", 270) }, none, false, t0.AddHours(12));
                check(sc1 != null && sc1.Alert && sc1.Where == "LDLC" && sw.Number == 240 && sw.Unseen && Watcher.Describe(sw, sc1).EndsWith("chez LDLC"), "Baisse dans une boutique : alerte avec son nom (" + (sc1 == null ? "rien" : Watcher.Describe(sw, sc1)) + ")");
                var sc2 = Shops.Update(sw, new List<ShopOffer> { offer("Alternate", "Alternate", 270) }, new List<string> { "LDLC" }, false, t0.AddHours(24));
                check(sc2 == null && sw.Number == 240 && sw.Error == null, "Un site en panne : son dernier prix est gardé, pas de fausse hausse");
                var sc3 = Shops.Update(sw, new List<ShopOffer> { offer("LDLC", "LDLC", 260) }, none, false, t0.AddHours(36));
                check(sc3 != null && !sc3.Alert && sw.Number == 260, "Le prix remonte : noté sans alerte");
                sw.Shop.No.Add(offer("LDLC", "LDLC", 1).Key()); sw.Shop.Offers.Add(offer("Alternate", "Alternate", 300)); Shops.Recount(sw);
                check(sw.Number == 300 && Shops.Good(sw).All(x => x.Site != "LDLC"), "« Ce n'est pas lui » : la boutique ne compte plus");
                Shops.Update(sw, new List<ShopOffer>(), none, false, t0.AddHours(48));
                check(sw.Number == 300 && sw.Error != null, "Plus vendu nulle part : dernier prix gardé, et c'est dit");

                var pwatch = new Watch { Mode = "prix", Name = "Casque", Value = "300,00 €", Number = 300, Shop = new ShopSearch { Query = "Sony WH-1000XM5" } };
                check(Shops.Update(pwatch, new List<ShopOffer> { offer("LDLC", "LDLC", 299.5) }, none, false, t0) == null, "Moins d'un euro d'écart : pas dérangé pour rien");
                var e1 = Shops.Update(pwatch, new List<ShopOffer> { offer("LDLC", "LDLC", 250) }, none, false, t0);
                check(e1 != null && e1.Alert && pwatch.Number == 300 && Watcher.Describe(pwatch, e1).StartsWith("moins cher ailleurs : 250"), "Page suivie, moins cher ailleurs : " + (e1 == null ? "rien" : Watcher.Describe(pwatch, e1)));
                check(Shops.Update(pwatch, new List<ShopOffer> { offer("LDLC", "LDLC", 250) }, none, false, t0) == null, "Même bonne affaire : annoncée une seule fois");
                pwatch.Below = 200;
                check(Shops.Update(pwatch, new List<ShopOffer> { offer("LDLC", "LDLC", 220) }, none, false, t0) == null && Shops.Update(pwatch, new List<ShopOffer> { offer("LDLC", "LDLC", 190) }, none, false, t0) != null, "Avec un seuil : prévenu seulement en dessous");

                if (!string.IsNullOrEmpty(url))
                {
                    var t = DateTime.Now;
                    try
                    {
                        var r = Watcher.Read(url);
                        check(r.Lines.Count > 0, "Vraie page lue en " + (int)(DateTime.Now - t).TotalMilliseconds + " ms : « " + r.Title + " », " + r.Lines.Count + " lignes, " + r.Prices.Count + " prix");
                        foreach (var h in r.Prices.Take(6)) sb.AppendLine("   " + h.Text + "  ← " + h.Context);
                    }
                    catch (Exception ex) { check(false, "Vraie page : " + ex.Message); }
                }
            }
            catch (Exception ex) { ko++; sb.AppendLine("EXCEPTION " + ex); }
            sb.AppendLine("Durée : " + (int)(DateTime.Now - t0).TotalMilliseconds + " ms");
            File.WriteAllText(outFile, ok + " OK, " + ko + " échec(s)\r\n\r\n" + sb, new UTF8Encoding(false));
        }
    }
}
