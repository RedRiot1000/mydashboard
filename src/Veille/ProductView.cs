using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MyDashboard.VeilleApp
{
    /// <summary>La partie « Un produit » de la Veille : le même produit, cherché dans d'autres boutiques.</summary>
    public partial class VeillePage
    {
        string kind = "page";      // ce qu'on ajoute : « page » ou « produit »
        readonly HashSet<string> busyShops = new HashSet<string>();

        static bool LooksLikeAddress(string s) { return s.IndexOf(' ') < 0 && (s.IndexOf("://", StringComparison.Ordinal) > 0 || s.StartsWith("www.", StringComparison.OrdinalIgnoreCase) || s.IndexOf('/') > 0); }

        // =============================================================== ajouter un produit

        void FindProduct()
        {
            if (still || reading) return;
            var typed = url.Trim();
            if (typed.Length < 3) { Status("Écris le nom du produit, ou colle l'adresse de sa page."); return; }
            string u = null;
            if (LooksLikeAddress(typed))
            {
                u = typed.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? typed : "https://" + typed;
                if (!Links.IsWeb(u)) { Status("Adresse pas valide."); return; }
            }
            reading = true; info = null; draft = null; preset = null;
            BuildAdd();
            Task.Run(() => PrepareProduct(u, typed)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                reading = false;
                if (t.IsFaulted) { BuildAdd(); Status(t.Exception.InnerException.Message); return; }
                draft = t.Result;
                BuildAdd();
            })));
        }

        /// <summary>Lit la page du produit si on en a une, trouve quoi chercher, puis interroge les boutiques.</summary>
        public static Watch PrepareProduct(string u, string typed)
        {
            var w = new Watch { Id = Watcher.NewId(), Url = u ?? "", Link = u, Mode = "produit", Minutes = 720, Added = DateTime.Now, Shop = new ShopSearch() };
            if (u == null) { w.Name = typed; w.Shop.Query = typed; }
            else
            {
                string name = "";
                try
                {
                    var p = Watcher.Read(u);
                    name = Shops.Guess(Shops.NameOf(p));
                    // une fiche de leDénicheur : toutes ses boutiques servent, et il n'y a pas de « ta page » à comparer
                    if (Regex.IsMatch(u, @"^https://ledenicheur\.fr/product\.php\?p=\d+")) { w.Shop.Sheet = Regex.Match(u, @"^[^&#]+").Value; p.Prices.Clear(); }
                    var first = p.Feed == null ? Watcher.Choices(p.Prices).FirstOrDefault() : null;
                    if (first != null && name.Split(' ').Length >= 2)
                    {
                        w.Mode = "prix"; w.Minutes = 180; w.PriceContext = first.Context; w.PriceIndex = first.Index;
                        Watcher.Baseline(w, p);
                        if (w.Number <= 0) { w.Mode = "produit"; w.Minutes = 720; w.Error = null; }
                    }
                }
                catch { }
                if (name.Split(' ').Length < 2) name = Shops.FromAddress(u);   // page qui refuse d'être lue : le nom est souvent dans l'adresse
                if (name.Length == 0) throw new Exception("Cette page ne se laisse pas lire. Écris plutôt le nom du produit : marque et modèle.");
                w.Name = name; w.Shop.Query = name;
            }
            Shops.Refresh(w, true);
            return w;
        }

        UIElement BuildProduct()
        {
            var d = draft;
            var sp = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            if (d.Mode == "prix") sp.Children.Add(Small("Sur ta page (" + Host(d.Url) + ") : " + d.Value + ".", "Text"));
            else if (d.Url.Length > 0 && d.Shop.Sheet.Length == 0) sp.Children.Add(Small("Ta page ne donne pas son prix à MyDashboard : il surveille donc seulement les autres boutiques.", "SubText"));
            sp.Children.Add(new Border { Height = 8 });
            sp.Children.Add(Row("Nom", Field("Nom", d.Name, 420, v => d.Name = v)));
            sp.Children.Add(Row("Recherché", QueryLine(d, BuildAdd), Small("Marque et modèle, rien de plus. Change ces mots si les résultats ne vont pas. Pour plus de boutiques, tu peux aussi coller en haut l'adresse de sa fiche sur ledenicheur.fr.")));
            sp.Children.Add(new Border { Height = 6 });
            var box = new StackPanel();
            FillShops(box, d, BuildAdd);
            sp.Children.Add(box);
            sp.Children.Add(new Border { Height = 10 });
            var below = Field("ex. 40", d.Below > 0 ? d.Below.ToString(Fr) : "", 90, v => { double x; d.Below = double.TryParse(v.Replace('.', ','), NumberStyles.Float, Fr, out x) && x > 0 ? x : 0; });
            var bl = new WrapPanel();
            bl.Children.Add(Small("sous", "SubText")); bl.Children.Add(below);
            bl.Children.Add(Small(d.Mode == "prix" ? "€ (vide = dès que c'est moins cher ailleurs, ou que ta page change de prix)" : "€ (vide = à chaque nouvelle baisse)"));
            sp.Children.Add(Row("Prévenir", bl));
            var btns = new WrapPanel { Margin = new Thickness(130, 8, 0, 0) };
            var ok = Ui.Button("Primary", Ui.IconLabel("", "Surveiller ce produit"), AddProduct); ok.Margin = new Thickness(0, 0, 8, 0); ok.IsEnabled = !still && !busyShops.Contains(d.Id);
            btns.Children.Add(ok); btns.Children.Add(Ui.Button("Ghost", "Annuler", () => { draft = null; url = ""; BuildAdd(); }));
            sp.Children.Add(btns);
            return sp;
        }

        void AddProduct()
        {
            var d = draft;
            if (d == null || still || busyShops.Contains(d.Id)) return;
            if (d.Name.Trim().Length == 0) d.Name = d.Shop.Query;
            lock (Watcher.All) Watcher.All.Insert(0, d);
            Watcher.Save();
            Watcher.Start();
            Shell.Current.Toast("« " + d.Name + " » : cherché dans les boutiques deux fois par jour", "");
            draft = null; url = "";
            BuildAdd();
            Refresh();
        }

        // =============================================================== chercher

        void Keep(Watch w) { if (demo == null && w != draft) Watcher.Save(); }

        /// <summary>Relance la recherche d'un produit, puis redessine.</summary>
        void SearchShops(Watch w, Action redraw)
        {
            if (still || !busyShops.Add(w.Id)) return;
            redraw();
            Task.Run(() => Shops.Refresh(w, true)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                busyShops.Remove(w.Id);
                if (t.IsFaulted) Shell.Current.Toast("Recherche impossible : " + t.Exception.InnerException.Message, "");
                else Keep(w);
                redraw();
            })));
        }

        UIElement QueryLine(Watch w, Action redraw)
        {
            var line = new WrapPanel();
            bool busy = busyShops.Contains(w.Id);
            string q = w.Shop.Query;
            Action run = () =>
            {
                q = q.Trim();
                if (q.Length < 3) { Shell.Current.Toast("Écris au moins la marque ou le modèle", ""); return; }
                // d'autres mots : les choix faits sur les anciens résultats ne valent plus
                if (q != w.Shop.Query) w.Shop = new ShopSearch { Query = q, Sheet = w.Shop.Sheet };
                SearchShops(w, redraw);
            };
            var f = Field("marque et modèle", q, 420, v => q = v);
            f.KeyDown += (s, e) => { if (e.Key == Key.Enter) run(); };
            f.IsEnabled = !still && !busy;
            var b = Ui.Button("Ghost", Ui.IconLabel("", busy ? "Recherche…" : "Chercher"), run); b.IsEnabled = !still && !busy; b.Margin = new Thickness(0, 0, 0, 6);
            line.Children.Add(f); line.Children.Add(b);
            return line;
        }

        // =============================================================== les prix trouvés

        static string ShipText(ShopOffer o) { return o.Ship > 0 ? "dont " + Watcher.Money(o.Ship) + " de livraison" : o.Ship == 0 ? "livraison offerte" : "livraison pas indiquée"; }

        UIElement OfferRow(Watch w, ShopOffer o, bool good, bool best, Action redraw)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 2), MinHeight = 30 };
            foreach (double wd in new double[] { 150, 0, 100, 160, 70, 110 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = wd == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(wd) });
            Action<int, FrameworkElement> put = (c, el) => { el.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(el, c); g.Children.Add(el); };
            Func<string, double, FontWeight, string, TextBlock> txt = (s, size, weight, color) =>
            {
                var t = Ui.Text(s, size, weight, color, new Thickness(0, 0, 8, 0));
                t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis;
                return t;
            };
            var site = txt(o.Site, 13, FontWeights.SemiBold, "Text"); if (o.Source != null && o.Source != o.Site) site.ToolTip = "Prix lu sur " + o.Source;
            put(0, site);
            var title = txt(o.Title, 12, FontWeights.Normal, "FaintText"); title.ToolTip = o.Title; put(1, title);
            var price = txt(Watcher.Money(o.Total()), 14, FontWeights.Bold, "Text"); if (best) price.Foreground = new SolidColorBrush(Green); put(2, price);
            var note = txt(o.Note.Length > 0 ? o.Note : ShipText(o), 11.5, FontWeights.Normal, "FaintText"); note.ToolTip = ShipText(o);
            if (o.Note.Length > 0 && o.Note != "avec abonnement") note.Foreground = new SolidColorBrush(Amber);
            put(3, note);
            double gap = w.Mode == "prix" ? o.Total() - w.Number : 0;
            if (Math.Abs(gap) >= 1)
            {
                var dg = txt((gap > 0 ? "+" : "−") + Math.Round(Math.Abs(gap)).ToString("#,0", Fr) + " €", 12, FontWeights.SemiBold, "FaintText");
                dg.ToolTip = "Par rapport à ta page"; if (gap < 0) dg.Foreground = new SolidColorBrush(Green);
                put(4, dg);
            }
            var acts = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var see = Ui.Button("Link", "Voir", () => Links.Open(o.Url)); see.IsEnabled = !still;
            acts.Children.Add(see);
            if (!o.Out)
            {
                var pick = Ui.Button("Link", good ? "×" : "C'est lui", () =>
                {
                    var key = o.Key();
                    w.Shop.Yes.Remove(key); w.Shop.No.Remove(key);
                    (good ? w.Shop.No : w.Shop.Yes).Add(key);
                    Shops.Recount(w); Keep(w); redraw();
                });
                pick.ToolTip = good ? "Ce n'est pas le même produit : ne plus le compter" : "C'est bien le même produit : le compter";
                pick.IsEnabled = !still; pick.Margin = new Thickness(6, 0, 0, 0);
                acts.Children.Add(pick);
            }
            put(5, acts);
            return g;
        }

        Button Small2(string text, Action click)
        {
            var b = Ui.Button("Link", text, click);
            b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(-4, 2, 14, 2);
            return b;
        }

        /// <summary>Les prix trouvés : les bons d'abord, puis ceux à vérifier, repliés.</summary>
        void FillShops(StackPanel box, Watch w, Action redraw)
        {
            var s = w.Shop;
            if (busyShops.Contains(w.Id)) { box.Children.Add(Small("Recherche dans les boutiques… (une dizaine de secondes)", "SubText")); return; }
            var good = Shops.Good(w); var maybe = Shops.Doubtful(w);
            double less = good.Count > 0 && w.Mode == "prix" ? Math.Round(w.Number - good[0].Total(), 2) : 0;
            string head = good.Count == 0 ? (maybe.Count > 0 ? "Rien de sûr. Regarde les résultats à vérifier et dis lesquels sont les bons." : "Rien trouvé. Essaie avec moins de mots, ou avec la référence écrite sur l'emballage.")
                : w.Mode != "prix" ? good.Count + (good.Count > 1 ? " prix trouvés, le moins cher d'abord." : " prix trouvé.")
                : less >= 1 ? "Moins cher ailleurs : " + Watcher.Money(good[0].Total()) + " chez " + good[0].Site + ", soit " + Watcher.Money(less) + " de moins que ta page."
                : "Pas mieux ailleurs (" + good.Count + (good.Count > 1 ? " autres prix comparés)." : " autre prix comparé).");
            var h = Ui.Text(head, 13, FontWeights.SemiBold, "Text", new Thickness(0, 0, 0, 8)); if (less >= 1) h.Foreground = new SolidColorBrush(Green);
            box.Children.Add(h);
            Func<string, bool> shown = key => open.Contains(w.Id + key);
            Action<string> flip = key => { if (!open.Remove(w.Id + key)) open.Add(w.Id + key); redraw(); };
            for (int i = 0; i < good.Count && (shown(":tout") || i < 4); i++) box.Children.Add(OfferRow(w, good[i], true, i == 0, redraw));
            if (good.Count > 4) box.Children.Add(Small2(shown(":tout") ? "Voir moins de prix" : good.Count == 5 ? "Voir l'autre prix" : "Voir les " + (good.Count - 4) + " autres prix", () => flip(":tout")));
            if (maybe.Count > 0)
            {
                box.Children.Add(Small2(shown(":peut") ? "Cacher les résultats à vérifier" : maybe.Count + (maybe.Count > 1 ? " résultats à vérifier" : " résultat à vérifier") + " (autre version, occasion, rupture…)", () => flip(":peut")));
                if (shown(":peut")) foreach (var o in maybe.Take(15)) box.Children.Add(OfferRow(w, o, false, false, redraw));
            }
            if (s.No.Count > 0)
            {
                var b = Small2(s.No.Count > 1 ? "Remettre les " + s.No.Count + " prix écartés" : "Remettre le prix écarté", () => { s.No.Clear(); Shops.Recount(w); Keep(w); redraw(); });
                b.IsEnabled = !still; box.Children.Add(b);
            }
            box.Children.Add(Small("Cherché " + Ago(s.Last) + " sur " + Shops.SourceNames(s) + "." + (s.Failed.Count > 0 ? " Pas de réponse : " + string.Join(", ", s.Failed) + "." : "")));
        }

        /// <summary>Sur la carte d'un prix : « Chercher moins cher ailleurs », ou la comparaison déjà lancée.</summary>
        void ShopPart(StackPanel sp, Watch w)
        {
            if (w.Shop == null)
            {
                if (w.Mode != "prix") return;
                var b = Ui.Button("Ghost", Ui.IconLabel("", "Chercher moins cher ailleurs"), () =>
                {
                    var q = Shops.Guess(w.Name);
                    w.Shop = new ShopSearch { Query = q.Length > 2 ? q : w.Name };
                    SearchShops(w, Refresh);
                });
                b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(50, 8, 0, 0); b.IsEnabled = !still;
                b.ToolTip = "Cherche le même produit dans d'autres boutiques, maintenant puis deux fois par jour";
                sp.Children.Add(b);
                return;
            }
            var box = new StackPanel { Margin = new Thickness(50, 12, 0, 0) };
            FillShops(box, w, Refresh);
            bool edit = open.Contains(w.Id + ":mots");
            var tools = new WrapPanel();
            tools.Children.Add(Small2(edit ? "Fermer la recherche" : "Changer les mots cherchés", () => { if (!open.Remove(w.Id + ":mots")) open.Add(w.Id + ":mots"); Refresh(); }));
            if (w.Mode == "prix") { var stop = Small2("Ne plus comparer", () => { w.Shop = null; Keep(w); Refresh(); }); stop.IsEnabled = !still; tools.Children.Add(stop); }
            box.Children.Add(tools);
            if (edit) box.Children.Add(QueryLine(w, Refresh));
            sp.Children.Add(box);
        }

        // =============================================================== rendus

        /// <summary>3 : un produit suivi par son nom et une page comparée aux autres. 4 : pendant l'ajout.</summary>
        void DemoProduct(int i, DateTime now, Watch page)
        {
            Func<string, double, double, string, bool, string, ShopOffer> of = (site, price, ship, note, sure, title) => new ShopOffer { Site = site, Price = price, Ship = ship, Note = note, Sure = sure, Out = note == "rupture", Title = title, Url = "https://exemple.fr/", Source = "achatmoinscher.com", Seen = now };
            var p = new Watch { Id = "p", Name = "Casque Sony WH-1000XM5", Url = "", Mode = "produit", Value = "249,90 €", Number = 249.9, Minutes = 720, LastCheck = now.AddHours(-3), Added = now.AddDays(-18), Unseen = true, Shop = new ShopSearch { Query = "Sony WH-1000XM5", Last = now.AddHours(-3) } };
            foreach (var pp in new[] { new[] { -18.0, 289.9 }, new[] { -12.0, 279 }, new[] { -6.0, 269.99 }, new[] { -.13, 249.9 } }) p.Prices.Add(new PricePoint { T = now.AddDays(pp[0]), V = pp[1] });
            p.History.Add(new WatchChange { When = now.AddHours(-3), Before = "269,99 €", After = "249,90 €", Where = "Cdiscount", Alert = true });
            string st = "Sony WH-1000XM5";
            p.Shop.Offers = new List<ShopOffer> { of("Cdiscount", 244.91, 4.99, "", true, "SONY WH-1000XM5 - Casque Bluetooth à réduction de bruit - Noir"), of("Amazon.fr", 259, 0, "", true, st), of("Rue du Commerce", 264.9, 5.99, "", true, st), of("Boulanger", 279, 0, "", true, st), of("LDLC", 289.95, -1, "", true, st), of("eBay", 179, 0, "occasion ou reconditionné", false, st + " reconditionné"), of("Alternate", 239, 6.9, "rupture", true, st) };
            page.Shop = new ShopSearch { Query = "Samsung Odyssey G5 27", Last = now.AddHours(-5) };
            page.Shop.Offers = new List<ShopOffer> { of("Cdiscount", 199.99, 0, "", true, "Écran PC Gamer SAMSUNG Odyssey G5 27''"), of("Amazon.fr", 224.9, 0, "", true, "Samsung Odyssey G5 27\""), of("Materiel.net", 229.9, 7.9, "", true, "Samsung Odyssey G5 27\"") };
            open.Add("p:peut");
            demo = new List<Watch> { p, page };
            if (i == 4) { kind = "produit"; draft = p; url = "Sony WH-1000XM5"; demo = new List<Watch> { page }; BuildAdd(); }
            Refresh();
        }
    }
}
