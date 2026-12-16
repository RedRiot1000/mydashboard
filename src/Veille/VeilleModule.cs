using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.VeilleApp
{
    /// <summary>« Veille de sites » : prévient quand une page change (un prix, un texte, ou toute la page).</summary>
    public class VeilleModule : Module
    {
        VeillePage page;
        public override string Id { get { return "veille"; } }
        public override string Title { get { return "Veille de sites"; } }
        public override string Blurb { get { return "Prévient quand une page change ou qu'un prix baisse, et cherche le même produit moins cher ailleurs."; } }
        public override string Glyph { get { return ""; } }
        public override Color[] Colors { get { return VeillePage.Palette; } }
        protected override FrameworkElement Build() { page = new VeillePage(Shell.Current.Still); return page; }
        public override void OnShown() { page.Refresh(); }
        public override void SelectTab(int i) { var v = View; page.Demo(i); }

        public VeilleModule()
        {
            Watcher.Load();
            if (Application.Current == null) return;
            var d = Application.Current.Dispatcher;
            Watcher.Changed += (w, c) => d.BeginInvoke(new Action(() =>
            {
                if (Shell.Current == null) return;
                var text = Watcher.Describe(w, c);
                if ((w.Mode == "prix" || w.Mode == "produit") && w.Below > 0) text += " · sous ton seuil de " + Watcher.Money(w.Below);
                Shell.Current.Notify(w.Name, text, Id);
                if (page != null) page.Refresh();
            }));
            Watcher.Refreshed += () => d.BeginInvoke(new Action(() => { if (page != null) page.Refresh(); }));
            d.BeginInvoke(new Action(() => { if (Shell.Current != null && !Shell.Current.Still && Watcher.All.Count > 0) Watcher.Start(); }), DispatcherPriority.ApplicationIdle);
        }

        public override HomeStatus GetHomeStatus()
        {
            List<Watch> l; lock (Watcher.All) l = Watcher.All.ToList();
            if (l.Count == 0) return null;
            int news = l.Count(w => w.Unseen);
            return new HomeStatus(l.Count + (l.Any(w => w.Mode == "produit") ? (l.Count > 1 ? " veilles" : " veille") : " page" + (l.Count > 1 ? "s" : "") + " surveillée" + (l.Count > 1 ? "s" : "")) + (news > 0 ? " · " + news + " changement" + (news > 1 ? "s" : "") + " à voir" : ""), news > 0 ? HomeStatus.Tone.Warn : HomeStatus.Tone.Good);
        }
    }

    public partial class VeillePage : Grid
    {
        public static readonly Color[] Palette = { Modules.C("#0E7490"), Modules.C("#06B6D4"), Modules.C("#22D3EE") };
        static readonly Color Green = Modules.C("#34D399"), Red = Modules.C("#F87171"), Amber = Modules.C("#FBBF24");
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        readonly bool still;
        readonly StackPanel content = new StackPanel { Margin = new Thickness(0, 0, 10, 18) };
        readonly StackPanel addBox = new StackPanel(), listBox = new StackPanel();
        List<Watch> demo;
        DateTime demoNow;
        readonly HashSet<string> open = new HashSet<string>();

        public VeillePage(bool still)
        {
            this.still = still;
            System.Windows.Documents.TextElement.SetFontFamily(this, (FontFamily)Application.Current.FindResource("Ui"));
            var outer = new DockPanel { Margin = new Thickness(28, 22, 18, 0) };
            Children.Add(outer);
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            titleRow.Children.Add(Ui.GlyphTile("", 42, 20, 13, Palette));
            var tt = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            tt.Children.Add(Ui.Text("Veille de sites", 22, FontWeights.Bold, "Text", new Thickness(0)));
            tt.Children.Add(Ui.Text("Prévenu quand une page change, ou quand un produit est moins cher ailleurs", 12, FontWeights.Normal, "FaintText", new Thickness(0, -2, 0, 0)));
            titleRow.Children.Add(tt);
            DockPanel.SetDock(titleRow, Dock.Top); outer.Children.Add(titleRow);
            content.Children.Add(addBox);
            content.Children.Add(listBox);
            var note = Ui.Text("MyDashboard vérifie les pages tant qu'il est ouvert (réduit près de l'horloge, ça suffit), sans jamais aller plus vite qu'une fois par quart d'heure par page, et deux fois par jour pour chercher un produit. Il lit la page comme un navigateur, sans compte ni connexion : une page qui demande d'être connecté, ou qui s'affiche entièrement en JavaScript, peut ne pas marcher.", 11.5, FontWeights.Normal, "FaintText", new Thickness(4, 4, 0, 0));
            note.TextWrapping = TextWrapping.Wrap;
            content.Children.Add(note);
            outer.Children.Add(new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            BuildAdd();
            Refresh();
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            t.Tick += (s, e) => { if (IsVisible) Refresh(); };
            t.Start();
        }

        // =============================================================== petits outils

        static Border Section(string title, string sub, UIElement body)
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text(title, 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            if (sub != null) { var s = Ui.Text(sub, 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0)); s.TextWrapping = TextWrapping.Wrap; sp.Children.Add(s); }
            sp.Children.Add(new Border { Margin = new Thickness(0, 12, 0, 0), Child = body });
            var c = Ui.Card(sp, new Thickness(20, 14, 20, 18)); c.Margin = new Thickness(0, 0, 0, 12);
            return c;
        }

        static WrapPanel Chips(string group, string[][] choices, string current, Action<string> set)
        {
            var w = new WrapPanel();
            foreach (var ch in choices)
            {
                var rb = new RadioButton { Content = ch[1], GroupName = group, IsChecked = ch[0] == current, Margin = new Thickness(0, 0, 6, 6) };
                rb.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
                var val = ch[0];
                rb.Checked += (s, ev) => set(val);
                w.Children.Add(rb);
            }
            return w;
        }

        static TextBox Field(string placeholder, string text, double width, Action<string> changed)
        {
            var t = new TextBox { Text = text, Tag = placeholder, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 8, 6) };
            if (width > 0) t.Width = width;
            t.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            t.TextChanged += (s, e) => changed(t.Text);
            return t;
        }

        static TextBlock Small(string s, string key = "FaintText")
        {
            var t = Ui.Text(s, 12, FontWeights.Normal, key, new Thickness(0, 6, 8, 0)); t.TextWrapping = TextWrapping.Wrap; return t;
        }

        static UIElement Row(string label, params UIElement[] els)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var l = Ui.Text(label, 13, FontWeights.Normal, "SubText", new Thickness(0, 7, 10, 0)); l.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(l);
            var sp = new StackPanel();
            foreach (var e in els) sp.Children.Add(e);
            Grid.SetColumn(sp, 1); g.Children.Add(sp);
            return g;
        }

        static string Ago(DateTime t)
        {
            if (t == DateTime.MinValue) return "jamais";
            var d = DateTime.Now - t;
            if (d.TotalMinutes < 1) return "à l'instant";
            if (d.TotalHours < 1) return "il y a " + (int)d.TotalMinutes + " min";
            if (d.TotalHours < 24) return "il y a " + (int)d.TotalHours + " h";
            return "le " + t.ToString("d MMM à HH:mm", Fr);
        }

        static string Every(int m) { return m >= 1440 ? "chaque jour" : m >= 60 ? "toutes les " + (m / 60) + " h" : "tous les " + m + " min"; }

        static string Host(string url) { try { return new Uri(url).Host.Replace("www.", ""); } catch { return url; } }

        /// <summary>Ce que « Ouvrir » montre : pour un flux, la nouveauté pas encore vue, sinon la page d'origine (jamais le fichier du flux).</summary>
        static string OpenTarget(Watch w)
        {
            if (w.Mode == "produit") { var b = Shops.Good(w).FirstOrDefault(); if (b != null) return b.Url; }
            if (w.Mode == "flux")
            {
                var last = w.History.FirstOrDefault();
                if (w.Unseen && last != null && !string.IsNullOrEmpty(last.After) && Links.IsWeb(last.After)) return last.After;
            }
            return string.IsNullOrEmpty(w.Link) ? w.Url : w.Link;
        }

        // =============================================================== ajouter

        string url = "";
        PageInfo info;
        Watch draft;
        Preset preset;        // l'adresse collée a été reconnue (GitHub, Steam, Factorio…)
        bool reading;
        TextBlock addStatus;

        void BuildAdd()
        {
            addBox.Children.Clear();
            var sp = new StackPanel();
            bool product = kind == "produit";
            var kinds = Chips("vw-kind", new[] { new[] { "page", "Une page" }, new[] { "produit", "Un produit, au meilleur prix" } }, kind, v => { if (kind == v) return; kind = v; info = null; draft = null; preset = null; Dispatcher.BeginInvoke(new Action(BuildAdd)); });
            kinds.Margin = new Thickness(0, 0, 0, 8); kinds.IsEnabled = !reading; sp.Children.Add(kinds);
            var line = new DockPanel();
            var go = product ? Ui.Button("Primary", Ui.IconLabel("\uE721", "Chercher les prix"), FindProduct) : Ui.Button("Primary", Ui.IconLabel("", "Lire la page"), ReadPage); go.Margin = new Thickness(0, 0, 0, 6); go.IsEnabled = !still && !reading;
            DockPanel.SetDock(go, Dock.Right); line.Children.Add(go);
            var f = Field(product ? "Nom du produit (marque et modèle), ou adresse de sa page" : "Colle l'adresse de la page (https://…)", url, 0, v => url = v.Trim());
            f.HorizontalAlignment = HorizontalAlignment.Stretch; f.Margin = new Thickness(0, 0, 8, 6);
            f.KeyDown += (s, e) => { if (e.Key == Key.Enter) { if (product) FindProduct(); else ReadPage(); } };
            line.Children.Add(f);
            sp.Children.Add(line);
            addStatus = Small(reading ? (product ? "Recherche dans les boutiques… (une dizaine de secondes)" : "Lecture de la page…") : "");
            if (!reading) addStatus.Visibility = Visibility.Collapsed;
            sp.Children.Add(addStatus);
            if (product && draft != null) sp.Children.Add(BuildProduct());
            else if (info != null && draft != null) sp.Children.Add(BuildSetup());
            addBox.Children.Add(Section(product ? "Suivre un produit" : "Surveiller une page", product ? (draft != null ? null : "MyDashboard cherche le même produit dans d'autres boutiques, compte la livraison quand elle est connue, et te prévient quand c'est moins cher.") : info == null ? "Une fiche produit, une page d'annonces, un site d'actualité… ou colle la page d'un projet GitHub, la fiche Steam d'un jeu, un mod Factorio ou du Workshop, un flux RSS : MyDashboard suit alors ses nouveautés." : null, sp));
        }

        void Status(string text) { addStatus.Text = text; addStatus.Foreground = new SolidColorBrush(Red); addStatus.Visibility = Visibility.Visible; }

        void ReadPage()
        {
            if (still || reading) return;
            var u = url;
            if (u.Length == 0) return;
            if (!u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) u = "https://" + u;
            Uri parsed;
            if (!Uri.TryCreate(u, UriKind.Absolute, out parsed)) { Status("Adresse pas valide."); return; }
            reading = true; info = null; draft = null;
            BuildAdd();
            // adresse connue (GitHub, fiche Steam, mod Factorio ou du Workshop) : on lit la source à suivre plutôt que la page elle-même
            var known = Feeds.Recognize(u);
            Task.Run(() =>
            {
                if (known != null)
                {
                    try
                    {
                        var pi = Watcher.Read(known.Url);
                        if (known.Mode != "flux" || (pi.Feed != null && pi.Feed.Count > 0)) return new KeyValuePair<Preset, PageInfo>(known, pi);
                    }
                    catch { }
                }
                return new KeyValuePair<Preset, PageInfo>(null, Watcher.Read(u));
            }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                reading = false;
                if (t.IsFaulted) { BuildAdd(); Status("Page illisible : " + t.Exception.InnerException.Message); return; }
                info = t.Result.Value;
                preset = t.Result.Key;
                url = u;
                if (info.Feed != null)
                {
                    string fname = preset != null && preset.Name != null ? preset.Name : info.Title.Length > 0 ? info.Title : Host(u);
                    draft = new Watch { Id = Watcher.NewId(), Url = preset != null ? preset.Url : u, Link = u, Name = fname.Length > 70 ? fname.Substring(0, 70) + "…" : fname, Mode = "flux" };
                    BuildAdd();
                    return;
                }
                if (preset != null)
                {
                    string pname = info.Title.Length > 0 ? info.Title : Host(u);
                    draft = new Watch { Id = Watcher.NewId(), Url = preset.Url, Link = u, Name = pname.Length > 70 ? pname.Substring(0, 70) + "…" : pname, Mode = preset.Mode };
                    BuildAdd();
                    return;
                }
                draft = new Watch { Id = Watcher.NewId(), Url = u, Name = info.Title.Length > 0 ? (info.Title.Length > 70 ? info.Title.Substring(0, 70) + "…" : info.Title) : Host(u), Mode = info.Prices.Count > 0 ? "prix" : "texte" };
                var first = Watcher.Choices(info.Prices).FirstOrDefault();
                if (first != null) { draft.PriceContext = first.Context; draft.PriceIndex = first.Index; }
                BuildAdd();
            })));
        }

        UIElement BuildSetup()
        {
            var d = draft;
            var sp = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var choices = Watcher.Choices(info.Prices);
            if (preset != null) sp.Children.Add(Small("Adresse reconnue : " + preset.What + ".", "SubText"));
            sp.Children.Add(Small(info.Feed != null
                ? "Flux lu : " + info.Feed.Count + " entrée" + (info.Feed.Count > 1 ? "s" : "") + (info.Feed.Count > 0 ? ". La plus récente : « " + (info.Feed[0].Title.Length > 90 ? info.Feed[0].Title.Substring(0, 90) + "…" : info.Feed[0].Title) + " »" : "") + "."
                : "Page lue : " + info.Lines.Count + " lignes de texte" + (choices.Count > 0 ? ", " + choices.Count + " montant" + (choices.Count > 1 ? "s différents" : "") : "") + ".", "SubText"));
            sp.Children.Add(new Border { Height = 10 });
            var name = Field("Nom", d.Name, 420, v => d.Name = v);
            sp.Children.Add(Row("Nom", name));
            var modeBody = new StackPanel();
            Action fill = null;
            if (info.Feed != null) sp.Children.Add(Row("Surveiller", Small("Chaque nouveauté du flux (article, version…) est annoncée avec son titre.", "SubText")));
            else sp.Children.Add(Row("Surveiller", Chips("vw-mode", new[] { new[] { "prix", "Un prix" }, new[] { "texte", "Un texte qui apparaît ou disparaît" }, new[] { "page", "Toute la page" } }, d.Mode, v => { d.Mode = v; fill(); }), modeBody));
            fill = () =>
            {
                modeBody.Children.Clear();
                if (d.Mode == "flux") return;
                if (d.Mode == "prix")
                {
                    if (choices.Count == 0) { modeBody.Children.Add(Small("Aucun prix trouvé dans le texte de la page (elle s'affiche peut-être en JavaScript). Essaie « un texte » ou « toute la page ».", "SubText")); return; }
                    var list = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
                    var others = new StackPanel { Visibility = Visibility.Collapsed };
                    Func<PriceHit, string, UIElement> choice = (h, label) =>
                    {
                        var c = new StackPanel { Orientation = Orientation.Horizontal };
                        c.Children.Add(new TextBlock { Text = h.Text, FontWeight = FontWeights.SemiBold, MinWidth = 90 });
                        var ctx = new TextBlock { Text = label, Opacity = 0.6, Margin = new Thickness(10, 0, 0, 0), MaxWidth = 520, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = h.Structured ? null : h.Context };
                        c.Children.Add(ctx);
                        var rb = new RadioButton { Content = c, GroupName = "vw-price", IsChecked = h.Context == d.PriceContext && (h.Structured || h.Index == d.PriceIndex), Margin = new Thickness(0, 0, 0, 4), HorizontalAlignment = HorizontalAlignment.Left };
                        rb.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
                        rb.Checked += (s, e) => { d.PriceContext = h.Context; d.PriceIndex = h.Index; };
                        return rb;
                    };
                    var top = choices[0];
                    bool sure = top.Structured || top.Likely;
                    if (sure)
                    {
                        modeBody.Children.Add(Small(top.Structured
                            ? "Le prix du produit, lu dans les données de la page : c'est celui-là qu'il faut en général."
                            : "Le prix du produit, sans doute : c'est le montant écrit le plus souvent (" + top.Count + " fois).", "SubText"));
                        list.Children.Add(choice(top, top.Structured ? "Prix du produit" : "Prix du produit (le plus probable)"));
                    }
                    else modeBody.Children.Add(Small("Lequel ? (le texte gris est écrit juste avant sur la page)", "SubText"));
                    foreach (var h in choices.Skip(sure ? 1 : 0).Take(40))
                        (sure ? others : list).Children.Add(choice(h, (h.Side ? "à côté du produit · " : "") + h.Context + (h.Count > 1 ? "  (" + h.Count + " fois)" : "")));
                    modeBody.Children.Add(list);
                    if (sure && others.Children.Count > 0)
                    {
                        Button more = null; int nOthers = others.Children.Count;
                        more = Ui.Button("Ghost", "Choisir un autre prix de la page (" + nOthers + ")", () =>
                        {
                            bool show = others.Visibility != Visibility.Visible;
                            others.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                            more.Content = show ? "Masquer les autres prix" : "Choisir un autre prix de la page (" + nOthers + ")";
                        });
                        more.HorizontalAlignment = HorizontalAlignment.Left; more.Margin = new Thickness(0, 2, 0, 4);
                        modeBody.Children.Add(more);
                        others.Children.Insert(0, Small("Ceux marqués « à côté du produit » sont des assurances, la livraison, des filtres ou un paiement en plusieurs fois.", "SubText"));
                        modeBody.Children.Add(others);
                        if (!(top.Context == d.PriceContext && (top.Structured || top.Index == d.PriceIndex))) { others.Visibility = Visibility.Visible; more.Content = "Masquer les autres prix"; }
                    }
                    var below = Field("ex. 40", d.Below > 0 ? d.Below.ToString(Fr) : "", 90, v => { double x; d.Below = double.TryParse(v.Replace('.', ','), NumberStyles.Float, Fr, out x) ? x : 0; });
                    var bl = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                    bl.Children.Add(Small("Prévenir seulement si le prix passe sous", "SubText")); bl.Children.Add(below); bl.Children.Add(Small("€ (vide = à chaque changement)"));
                    modeBody.Children.Add(bl);
                }
                else if (d.Mode == "texte")
                {
                    var live = Small("");
                    Action upd = () => { live.Text = d.Text.Trim().Length == 0 ? "Écris un texte de la page, par exemple « Rupture de stock » ou « Ajouter au panier »." : "En ce moment, ce texte est " + (Watcher.Contains(info.Lines, d.Text) ? "PRÉSENT" : "ABSENT") + " sur la page."; };
                    modeBody.Children.Add(Field("texte à chercher (majuscules sans importance)", d.Text, 360, v => { d.Text = v; upd(); }));
                    modeBody.Children.Add(Chips("vw-appear", new[] { new[] { "1", "Prévenir quand il apparaît" }, new[] { "0", "Prévenir quand il disparaît" } }, d.WhenAppears ? "1" : "0", v => d.WhenAppears = v == "1"));
                    modeBody.Children.Add(live);
                    upd();
                }
                else
                {
                    var ig = Ui.Toggle("Ignorer les chiffres (heures, compteurs de vues…)", d.IgnoreNumbers, v => d.IgnoreNumbers = v); ig.Margin = new Thickness(0, 4, 0, 0);
                    modeBody.Children.Add(ig);
                    modeBody.Children.Add(Small("Prévient à chaque changement du texte de la page et montre les lignes ajoutées ou enlevées. Sur une page qui bouge tout le temps (publicités, « il y a 5 minutes »…), préfère « un texte » ou « un prix »."));
                }
            };
            fill();
            sp.Children.Add(Row("Vérifier", Chips("vw-every", new[] { new[] { "15", "15 min" }, new[] { "60", "1 h" }, new[] { "180", "3 h" }, new[] { "720", "12 h" }, new[] { "1440", "1 jour" } }, d.Minutes.ToString(), v => d.Minutes = int.Parse(v))));
            var btns = new WrapPanel { Margin = new Thickness(130, 8, 0, 0) };
            var ok = Ui.Button("Primary", Ui.IconLabel("", "Surveiller"), AddWatch); ok.Margin = new Thickness(0, 0, 8, 0); ok.IsEnabled = !still;
            var cancel = Ui.Button("Ghost", "Annuler", () => { info = null; draft = null; preset = null; url = ""; BuildAdd(); });
            btns.Children.Add(ok); btns.Children.Add(cancel);
            sp.Children.Add(btns);
            return sp;
        }

        void AddWatch()
        {
            var d = draft;
            if (d == null || still) return;
            if (d.Mode == "texte" && d.Text.Trim().Length == 0) { Status("Écris le texte à surveiller."); return; }
            if (d.Mode == "prix" && info.Prices.Count == 0) { Status("Pas de prix sur cette page : choisis « un texte » ou « toute la page »."); return; }
            if (d.Name.Trim().Length == 0) d.Name = Host(d.Url);
            d.Added = DateTime.Now;
            Watcher.Baseline(d, info);
            lock (Watcher.All) Watcher.All.Insert(0, d);
            Watcher.Save();
            Watcher.Start();
            Shell.Current.Toast("« " + d.Name + " » est surveillée (" + Every(d.Minutes) + ")", "");
            info = null; draft = null; url = "";
            BuildAdd();
            Refresh();
        }

        // =============================================================== liste

        public void Refresh()
        {
            listBox.Children.Clear();
            List<Watch> l;
            if (demo != null) l = demo; else lock (Watcher.All) l = Watcher.All.ToList();
            if (l.Count == 0) return;
            listBox.Children.Add(Ui.Text("PAGES SURVEILLÉES", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(4, 6, 0, 8)));
            foreach (var w in l) listBox.Children.Add(WatchCard(w));
        }

        UIElement WatchCard(Watch w)
        {
            var sp = new StackPanel();
            var top = new DockPanel();
            var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            var check = Ui.Button("Ghost", Ui.IconLabel("", "Vérifier"), () => CheckNow(w)); check.Margin = new Thickness(0, 0, 6, 0);
            var openB = Ui.Button("Ghost", Ui.IconLabel("", "Ouvrir"), () => { Links.Open(OpenTarget(w)); w.Unseen = false; Watcher.Save(); Refresh(); }); openB.Margin = new Thickness(0, 0, 6, 0);
            var pause = Ui.Button("Ghost", Ui.IconLabel(w.Paused ? "" : "", w.Paused ? "Reprendre" : "Pause"), () => { w.Paused = !w.Paused; Watcher.Save(); Refresh(); }); pause.Margin = new Thickness(0, 0, 6, 0);
            var del = Ui.Button("Ghost", Ui.IconLabel("", ""), () => Remove(w)); del.ToolTip = "Arrêter de surveiller cette page";
            foreach (var b in new[] { check, openB, pause, del }) { b.IsEnabled = !still; acts.Children.Add(b); }
            DockPanel.SetDock(acts, Dock.Right); top.Children.Add(acts);
            var ic = Ui.GlyphTile(w.Mode == "produit" ? "\uE7BF" : w.Mode == "prix" ? "" : w.Mode == "texte" ? "" : w.Mode == "flux" ? "\uE789" : "", 38, 17, 11, Palette); ic.Margin = new Thickness(0, 0, 12, 0); ic.VerticalAlignment = VerticalAlignment.Top;
            if (w.Paused) ic.Opacity = 0.4;
            DockPanel.SetDock(ic, Dock.Left); top.Children.Add(ic);
            var tx = new StackPanel();
            var nl = new StackPanel { Orientation = Orientation.Horizontal };
            var nm = Ui.Text(w.Name, 14, FontWeights.SemiBold, "Text", new Thickness(0)); nm.TextTrimming = TextTrimming.CharacterEllipsis; nm.MaxWidth = 460;
            nl.Children.Add(nm);
            if (w.Unseen)
            {
                var badge = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                    Background = new SolidColorBrush(Color.FromArgb(0x30, 0x34, 0xD3, 0x99)), Child = new TextBlock { Text = "Changé !", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Green) } };
                nl.Children.Add(badge);
            }
            tx.Children.Add(nl);
            string what = w.Mode == "produit" ? "Meilleur prix" + (w.Below > 0 ? " (alerte sous " + Watcher.Money(w.Below) + ")" : "") : w.Mode == "prix" ? "Prix" + (w.Below > 0 ? " (alerte sous " + Watcher.Money(w.Below) + ")" : "") : w.Mode == "texte" ? "« " + w.Text + " » (alerte quand il " + (w.WhenAppears ? "apparaît" : "disparaît") + ")" : w.Mode == "flux" ? "Chaque nouveauté" : "Toute la page";
            var sub = Ui.Text((w.Mode == "produit" ? "Toutes les boutiques" : Host(string.IsNullOrEmpty(w.Link) ? w.Url : w.Link)) + "  ·  " + what + "  ·  " + (w.Paused ? "en pause" : Every(w.Minutes)), 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)); sub.TextTrimming = TextTrimming.CharacterEllipsis;
            tx.Children.Add(sub);
            top.Children.Add(tx);
            sp.Children.Add(top);

            // valeur actuelle
            var val = new WrapPanel { Margin = new Thickness(50, 10, 0, 0) };
            var big = Ui.Text(w.Mode == "texte" ? (w.Value == "présent" ? "Présent sur la page" : "Absent de la page") : w.Value, w.Mode == "prix" || w.Mode == "produit" ? 22 : 15, FontWeights.Bold, "Text", new Thickness(0, 0, 14, 0));
            if (w.Mode == "texte") big.Foreground = new SolidColorBrush((w.Value == "présent") == w.WhenAppears ? Green : Modules.C("#9AA0B4"));
            if (w.Value.Length > 0) val.Children.Add(big);
            var top1 = w.Mode == "produit" ? Shops.Good(w).FirstOrDefault() : null;
            if (top1 != null) val.Children.Add(Ui.Text("chez " + top1.Site, 14, FontWeights.SemiBold, "Text", new Thickness(-6, 7, 14, 0)));
            var last = w.History.FirstOrDefault();
            var meta = Ui.Text("Vérifié " + Ago(w.LastCheck) + (last != null ? "  ·  dernier changement " + Ago(last.When) : "  ·  pas de changement depuis le " + w.Added.ToString("d MMM", Fr)), 12, FontWeights.Normal, "SubText", new Thickness(0, w.Mode == "prix" || w.Mode == "produit" ? 9 : 2, 0, 0));
            val.Children.Add(meta);
            sp.Children.Add(val);
            if (w.Error != null) { var er = Small("Dernière vérification ratée : " + w.Error); er.Foreground = new SolidColorBrush(Amber); er.Margin = new Thickness(50, 6, 0, 0); sp.Children.Add(er); }

            // courbe du prix + seuil modifiable
            if (w.Mode == "prix" || w.Mode == "produit")
            {
                var series = Watcher.PriceSeries(w);
                if (series.Count > 0)
                {
                    var chart = new PriceChart { Margin = new Thickness(36, 12, 0, 0) };
                    chart.SetData(series, w.Below, demo != null ? demoNow : DateTime.Now);
                    sp.Children.Add(chart);
                    if (series.Count > 1)
                    {
                        var lo = series.OrderBy(x => x.V).First(); var hi = series.OrderByDescending(x => x.V).First();
                        var sum = Small("Depuis le " + series[0].T.ToString("d MMM", Fr) + " : le plus bas " + Watcher.Money(lo.V) + " (" + lo.T.ToString("d MMM", Fr) + "), le plus haut " + Watcher.Money(hi.V) + " (" + hi.T.ToString("d MMM", Fr) + ")", "SubText");
                        sum.Margin = new Thickness(50, 2, 0, 0); sp.Children.Add(sum);
                    }
                }
                var tr = new WrapPanel { Margin = new Thickness(50, 6, 0, 0) };
                tr.Children.Add(Small("Prévenir quand le prix passe sous", "SubText"));
                var bf = Field("aucun", w.Below > 0 ? w.Below.ToString(Fr) : "", 90, v => { });
                bf.IsEnabled = !still;
                Action saveBelow = () =>
                {
                    double x; var txt = bf.Text.Trim();
                    double nb = txt.Length == 0 ? 0 : double.TryParse(txt.Replace('.', ',').Replace("€", "").Trim(), NumberStyles.Float, Fr, out x) && x > 0 ? x : -1;
                    if (nb < 0) { Shell.Current.Toast("Seuil pas compris : écris un prix, par exemple 149,99", ""); return; }
                    if (Math.Abs(nb - w.Below) < 0.004) return;
                    w.Below = nb;
                    if (demo == null) Watcher.Save();
                    Shell.Current.Toast(nb > 0 ? "« " + w.Name + " » : alerte quand le prix passe sous " + Watcher.Money(nb) : "« " + w.Name + " » : alerte " + (w.Mode == "produit" ? "à chaque baisse" : "à chaque changement de prix"), "");
                    Dispatcher.BeginInvoke(new Action(Refresh));
                };
                bf.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) saveBelow(); };
                bf.LostFocus += (s, e) => saveBelow();
                bf.Margin = new Thickness(0, 0, 8, 0);
                tr.Children.Add(bf);
                tr.Children.Add(Small("€  (vide = prévenir à chaque " + (w.Mode == "produit" ? "baisse" : "changement") + " ; Entrée pour enregistrer)"));
                foreach (FrameworkElement el in tr.Children) { el.VerticalAlignment = VerticalAlignment.Center; if (el is TextBlock) el.Margin = new Thickness(0, 0, 8, 0); }
                sp.Children.Add(tr);
            }

            ShopPart(sp, w);

            // historique
            if (w.History.Count > 0)
            {
                bool isOpen = open.Contains(w.Id);
                var hb = Ui.Button("Link", (isOpen ? "Masquer" : "Voir") + " l'historique (" + w.History.Count + ")", () => { if (!open.Remove(w.Id)) open.Add(w.Id); w.Unseen = false; if (demo == null) Watcher.Save(); Refresh(); });
                hb.HorizontalAlignment = HorizontalAlignment.Left; hb.Margin = new Thickness(46, 6, 0, 0);
                sp.Children.Add(hb);
                if (isOpen)
                {
                    var hs = new StackPanel { Margin = new Thickness(50, 4, 0, 0) };
                    foreach (var c in w.History.Take(15))
                    {
                        var r = new StackPanel { Margin = new Thickness(0, 4, 0, 4) };
                        r.Children.Add(Ui.Text(c.When.ToString("ddd d MMM à HH:mm", Fr) + "  —  " + Watcher.Describe(w, c), 12.5, FontWeights.Normal, c.Alert ? "Text" : "SubText", new Thickness(0)));
                        foreach (var a in c.Added.Take(4)) { var t = Ui.Text("+ " + a, 11.5, FontWeights.Normal, null, new Thickness(12, 1, 0, 0)); t.Foreground = new SolidColorBrush(Green); t.TextTrimming = TextTrimming.CharacterEllipsis; r.Children.Add(t); }
                        foreach (var a in c.Removed.Take(4)) { var t = Ui.Text("− " + a, 11.5, FontWeights.Normal, null, new Thickness(12, 1, 0, 0)); t.Foreground = new SolidColorBrush(Red); t.TextTrimming = TextTrimming.CharacterEllipsis; r.Children.Add(t); }
                        hs.Children.Add(r);
                    }
                    sp.Children.Add(hs);
                }
            }
            var card = Ui.Card(sp, new Thickness(18, 14, 18, 14)); card.Margin = new Thickness(0, 0, 0, 10);
            if (w.Paused) card.Opacity = 0.7;
            return card;
        }

        void CheckNow(Watch w)
        {
            if (still) return;
            Shell.Current.Toast("Vérification de « " + w.Name + " »…", "");
            Task.Run(() => Watcher.CheckFull(w, true).OrderByDescending(x => x.Alert).FirstOrDefault()).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                Watcher.Save();
                var c = t.Result;
                if (w.Error != null) Shell.Current.Toast("« " + w.Name + " » : " + w.Error, "");
                else if (c == null) Shell.Current.Toast("« " + w.Name + " » : rien n'a changé", "");
                else Shell.Current.Toast("« " + w.Name + " » : " + Watcher.Describe(w, c), "");
                Refresh();
            })));
        }

        void Remove(Watch w)
        {
            if (MessageBox.Show(Window.GetWindow(this), "Arrêter de surveiller « " + w.Name + " » ? Son historique sera effacé.", "Veille de sites", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            lock (Watcher.All) Watcher.All.Remove(w);
            Watcher.Save();
            Refresh();
        }

        // =============================================================== rendus

        public void Demo(int i)
        {
            var now = DateTime.Now; demoNow = now;
            var a = new Watch { Id = "a", Name = "Écran Samsung Odyssey G5 27\"", Url = "https://www.ldlc.com/fiche/PB00512345.html", Mode = "prix", Value = "219,99 €", Number = 219.99, Below = 220, Minutes = 180, LastCheck = now.AddMinutes(-12), Added = now.AddDays(-28), Unseen = true };
            foreach (var pp in new[] { new[] { -28.0, 269.99 }, new[] { -21.0, 259.99 }, new[] { -15.0, 264.99 }, new[] { -11.0, 259.99 }, new[] { -4.0, 249.99 }, new[] { -5 / 24.0, 219.99 } })
                a.Prices.Add(new PricePoint { T = now.AddDays(pp[0]), V = pp[1] });
            a.History.Add(new WatchChange { When = now.AddHours(-5), Before = "249,99 €", After = "219,99 €", Alert = true });
            a.History.Add(new WatchChange { When = now.AddDays(-4), Before = "259,99 €", After = "249,99 €", Alert = true });
            var b = new Watch { Id = "b", Name = "Steam Deck OLED 1 To — reconditionné", Url = "https://store.steampowered.com/sale/steamdeckrefurbished", Mode = "texte", Text = "Ajouter au panier", WhenAppears = true, Value = "absent", Minutes = 15, LastCheck = now.AddMinutes(-3), Added = now.AddDays(-2) };
            var c = new Watch { Id = "c", Name = "Notes de mise à jour de Rust", Url = "https://rust.facepunch.com/changes", Mode = "page", Value = "412 lignes de texte", Minutes = 720, LastCheck = now.AddHours(-2), Added = now.AddDays(-20) };
            var ch = new WatchChange { When = now.AddDays(-1), Alert = true };
            ch.Added.Add("December Update — Christmas event, new vehicle, performance fixes"); ch.Added.Add("Published 5 December 2026"); ch.Removed.Add("November Update — Monument rework");
            c.History.Add(ch);
            var e = new Watch { Id = "e", Name = "Annonces RTX 4070 — Leboncoin", Url = "https://www.leboncoin.fr/recherche?text=rtx%204070", Mode = "page", Value = "", Minutes = 60, LastCheck = now.AddMinutes(-40), Added = now.AddDays(-1), Error = "le site répond « 403 Forbidden » (il bloque peut-être les robots)", Paused = false };
            var f = new Watch { Id = "f", Name = "Versions de godotengine/godot", Url = "https://github.com/godotengine/godot/releases.atom", Link = "https://github.com/godotengine/godot", Mode = "flux", Value = "4.8 stable", Minutes = 180, LastCheck = now.AddMinutes(-25), Added = now.AddDays(-20), Unseen = true };
            f.History.Add(new WatchChange { When = now.AddHours(-3), Alert = true, After = "https://github.com/godotengine/godot/releases/tag/4.8", Added = new List<string> { "4.8 stable" } });
            if (i == 3 || i == 4) { DemoProduct(i, now, a); return; }
            demo = new List<Watch> { f, a, b, c, e };
            if (i == 0) open.Add("c");
            if (i == 1 || i == 2)
            {
                url = "https://www.ldlc.com/fiche/PB00598765.html";
                info = new PageInfo { Title = "Clavier Logitech G915 TKL - LDLC", Lines = Enumerable.Range(0, 640).Select(x => "l" + x).ToList() };
                info.Prices.Add(new PriceHit { Value = 169.99, Text = "169,99 €", Context = Watcher.Structured, Structured = true });
                info.Prices.Add(new PriceHit { Value = 169.99, Text = "169,99 €", Context = "Clavier Logitech G915 TKL · Prix", Index = 0 });
                info.Prices.Add(new PriceHit { Value = 229.99, Text = "229,99 €", Context = "Prix conseillé", Index = 1 });
                info.Prices.Add(new PriceHit { Value = 5.99, Text = "5,99 €", Context = "Livraison à domicile", Index = 2 });
                info.Prices.Add(new PriceHit { Value = 139.99, Text = "139,99 €", Context = "Vous aimerez aussi · Logitech G PRO X TKL", Index = 3 });
                draft = new Watch { Id = "x", Url = url, Name = "Clavier Logitech G915 TKL", Mode = "prix", PriceContext = Watcher.Structured, Below = 150, Minutes = 180 };
                if (i == 2) { draft.PriceContext = "Livraison à domicile"; draft.PriceIndex = 2; }
                BuildAdd();
            }
            Refresh();
        }
    }
}
