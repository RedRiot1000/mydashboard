using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using MyDashboard.ColisApp;

namespace MyDashboard.FichiersApp
{
    /// <summary>« Fichiers » : renommage en masse, convertisseur, et qui bloque un fichier.</summary>
    public class FichiersModule : Module
    {
        FichiersPage page;
        public override string Id { get { return "fichiers"; } }
        public override string Title { get { return "Fichiers"; } }
        public override string Blurb { get { return "Retrouver un fichier sur tous les disques en un instant, renommer en masse, convertir, et trouver qui bloque un fichier."; } }
        public override string Glyph { get { return "\uE8B7"; } }
        public override Color[] Colors { get { return FichiersPage.Palette; } }
        protected override FrameworkElement Build() { page = new FichiersPage(Shell.Current.Still); return page; }
        public override bool AcceptsFiles { get { return true; } }
        public override void ReceiveFiles(IList<string> paths) { var v = View; page.Receive(paths); }
        public override bool Busy { get { return page != null && page.Converting; } }
        public override string BusyText { get { return "Une conversion est en cours dans « Fichiers »."; } }
        public override void Cancel() { if (page != null) page.StopConvert(); }
        /// <summary>Rendus : 0 renommer, 1 convertir, 2 fichier bloqué (programmes trouvés), 3 fichier libéré, 5 rechercher, 6 rechercher + disques.</summary>
        public override void SelectTab(int i) { var v = View; page.Demo(i); }

        /// <summary>Depuis la recherche partout : onglet « Rechercher » avec ce texte.</summary>
        public void FindFile(string q) { var v = View; page.FindFile(q); }
    }

    public partial class FichiersPage : Grid
    {
        public static readonly Color[] Palette = { Modules.C("#A16207"), Modules.C("#CA8A04"), Modules.C("#EAB308") };
        static readonly Color Green = Modules.C("#34D399"), Red = Modules.C("#F87171"), Amber = Modules.C("#FBBF24");
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        readonly bool still;
        readonly StackPanel renameView = new StackPanel(), convertView = new StackPanel(), lockView = new StackPanel();
        readonly RadioButton tabRename, tabConvert, tabLock, tabSearch;
        ScrollViewer mainScroll;
        int tab;

        public FichiersPage(bool still)
        {
            this.still = still;
            System.Windows.Documents.TextElement.SetFontFamily(this, (FontFamily)Application.Current.FindResource("Ui"));
            var outer = new DockPanel { Margin = new Thickness(28, 22, 18, 0) };
            Children.Add(outer);

            var head = new DockPanel { Margin = new Thickness(0, 0, 10, 14) };
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            tabSearch = Seg("\uE721", "Rechercher", false); tabRename = Seg("\uE8AC", "Renommer", true); tabConvert = Seg("\uE8AB", "Convertir", false); tabLock = Seg("\uE72E", "Fichier bloqué", false);
            tabs.Children.Add(tabSearch); tabs.Children.Add(tabRename); tabs.Children.Add(tabConvert); tabs.Children.Add(tabLock);
            tabRename.Checked += (s, e) => SetTab(0); tabConvert.Checked += (s, e) => SetTab(1); tabLock.Checked += (s, e) => SetTab(2); tabSearch.Checked += (s, e) => SetTab(3);
            DockPanel.SetDock(tabs, Dock.Right); head.Children.Add(tabs);
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(Ui.GlyphTile("\uE8B7", 42, 20, 13, Palette));
            var tt = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            tt.Children.Add(Ui.Text("Fichiers", 22, FontWeights.Bold, "Text", new Thickness(0)));
            tt.Children.Add(Ui.Text("Rechercher, renommer, convertir, débloquer", 12, FontWeights.Normal, "FaintText", new Thickness(0, -2, 0, 0)));
            titleRow.Children.Add(tt);
            head.Children.Add(titleRow);
            DockPanel.SetDock(head, Dock.Top); outer.Children.Add(head);

            var host = new Grid();
            foreach (var v in new[] { renameView, convertView, lockView }) { v.Margin = new Thickness(0, 0, 10, 18); host.Children.Add(v); }
            mainScroll = new ScrollViewer { Content = host, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            BuildSearch();
            var mainGrid = new Grid();
            mainGrid.Children.Add(mainScroll); mainGrid.Children.Add(searchView);
            outer.Children.Add(mainGrid);

            BuildRename(); BuildConvert(); BuildLock();
            SetTab(0);
            debounce.Tick += (s, e) => { debounce.Stop(); RefreshPreview(); };
        }

        static RadioButton Seg(string glyph, string text, bool on)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = glyph, FontFamily = (FontFamily)Application.Current.FindResource("Glyph"), FontSize = 12, Margin = new Thickness(0, 1, 7, 0) });
            sp.Children.Add(new TextBlock { Text = text });
            var rb = new RadioButton { GroupName = "fichiers-tab", Content = sp, IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
            rb.SetResourceReference(FrameworkElement.StyleProperty, "Seg");
            return rb;
        }

        void SetTab(int t)
        {
            tab = t;
            renameView.Visibility = t == 0 ? Visibility.Visible : Visibility.Collapsed;
            convertView.Visibility = t == 1 ? Visibility.Visible : Visibility.Collapsed;
            lockView.Visibility = t == 2 ? Visibility.Visible : Visibility.Collapsed;
            mainScroll.Visibility = t == 3 ? Visibility.Collapsed : Visibility.Visible;
            searchView.Visibility = t == 3 ? Visibility.Visible : Visibility.Collapsed;
            var rb = t == 0 ? tabRename : t == 1 ? tabConvert : t == 2 ? tabLock : tabSearch;
            if (rb.IsChecked != true) rb.IsChecked = true;
            if (t == 0) RefreshUndo();
            if (t == 3) EnterSearch();
        }

        public void FindFile(string q)
        {
            SetTab(3);
            searchBox.Text = q ?? "";
            searchBox.CaretIndex = searchBox.Text.Length;
            Dispatcher.BeginInvoke(new Action(() => searchBox.Focus()), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        /// <summary>Fichiers glissés sur la fenêtre ou envoyés depuis l'explorateur : vers l'onglet ouvert.</summary>
        public void Receive(IList<string> paths)
        {
            if (tab == 0) AddRename(paths);
            else if (tab == 1) AddConvert(paths);
            else if (tab == 3) { if (paths.Count > 0) searchBox.Text = Path.GetFileNameWithoutExtension(paths[0].TrimEnd('\\')); }
            else if (paths.Count > 0) CheckLock(paths[0]);
        }

        // =============================================================== petits outils d'interface

        static Border Section(string title, string sub, UIElement body, UIElement right = null)
        {
            var sp = new StackPanel();
            var h = new DockPanel();
            if (right != null) { DockPanel.SetDock(right, Dock.Right); h.Children.Add(right); }
            h.Children.Add(Ui.Text(title, 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            sp.Children.Add(h);
            if (sub != null) { var s = Ui.Text(sub, 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0)); s.TextWrapping = TextWrapping.Wrap; sp.Children.Add(s); }
            var bd = new Border { Margin = new Thickness(0, 12, 0, 0), Child = body };
            sp.Children.Add(bd);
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
            var t = new TextBox { Text = text, Tag = placeholder, Width = width, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 8, 6) };
            t.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            t.TextChanged += (s, e) => changed(t.Text);
            return t;
        }

        static UIElement Row(string label, params UIElement[] els)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var l = Ui.Text(label, 13, FontWeights.Normal, "SubText", new Thickness(0, 9, 10, 0)); l.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(l);
            var w = new WrapPanel();
            foreach (var e in els) w.Children.Add(e);
            Grid.SetColumn(w, 1); g.Children.Add(w);
            return g;
        }

        static TextBlock Small(string s, string key = "FaintText")
        {
            var t = Ui.Text(s, 12, FontWeights.Normal, key, new Thickness(0, 9, 8, 0)); t.TextWrapping = TextWrapping.Wrap; return t;
        }

        Window Owner { get { return Window.GetWindow(this); } }

        string[] PickFiles(string title)
        {
            var d = new OpenFileDialog { Multiselect = true, Title = title };
            return d.ShowDialog(Owner) == true ? d.FileNames : null;
        }

        static List<string> Expand(IEnumerable<string> paths, Func<string, bool> keep)
        {
            var l = new List<string>();
            foreach (var p in paths)
            {
                if (Directory.Exists(p))
                {
                    try { l.AddRange(Directory.GetFiles(p).Where(f => (File.GetAttributes(f) & FileAttributes.Hidden) == 0 && keep(f)).OrderBy(f => f, Natural.Instance)); } catch { }
                }
                else if (File.Exists(p) && keep(p)) l.Add(p);
            }
            return l;
        }

        // =============================================================== RENOMMER

        readonly List<RenameItem> renItems = new List<RenameItem>();
        RenameRules rules = new RenameRules();
        List<RenameItem> preview = new List<RenameItem>();
        readonly DispatcherTimer debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
        TextBlock renCount, renStatus;
        StackPanel renList, undoBox;
        Button renGo;
        Border rulesCard;
        bool renDemo;

        void BuildRename()
        {
            // fichiers
            var fb = new StackPanel();
            var btns = new WrapPanel();
            var add = Ui.Button("Ghost", Ui.IconLabel("\uE8E5", "Ajouter des fichiers"), () => { var f = PickFiles("Fichiers à renommer"); if (f != null) AddRename(f); });
            var addDir = Ui.Button("Ghost", Ui.IconLabel("\uE8B7", "Tout un dossier"), () => { var d = FolderPicker.Pick(Owner, "Dossier dont renommer les fichiers", null); if (d != null) AddRename(new[] { d }); });
            var clear = Ui.Button("Link", "Vider la liste", () => { renItems.Clear(); renDemo = false; RefreshPreview(); });
            add.Margin = new Thickness(0, 0, 8, 0); addDir.Margin = new Thickness(0, 0, 8, 0); clear.VerticalAlignment = VerticalAlignment.Center;
            foreach (var b in new[] { add, addDir }) b.IsEnabled = !still;
            btns.Children.Add(add); btns.Children.Add(addDir); btns.Children.Add(clear);
            fb.Children.Add(btns);
            renCount = Small("Ou glisse des fichiers (ou un dossier) sur la fenêtre.");
            fb.Children.Add(renCount);
            renameView.Children.Add(Section("Fichiers à renommer", null, fb));

            rulesCard = Section("Règles", "Elles s'appliquent dans cet ordre. L'aperçu en dessous se met à jour à chaque changement : rien n'est renommé avant d'appuyer sur le bouton.", BuildRules());
            renameView.Children.Add(rulesCard);

            // aperçu + action
            var pv = new StackPanel();
            renList = new StackPanel();
            pv.Children.Add(renList);
            var act = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
            renGo = Ui.Button("Primary", Ui.IconLabel("\uE8AC", "Renommer"), DoRename);
            renGo.Margin = new Thickness(0, 0, 12, 0);
            act.Children.Add(renGo);
            renStatus = Small(""); renStatus.Margin = new Thickness(0, 9, 0, 0);
            act.Children.Add(renStatus);
            pv.Children.Add(act);
            undoBox = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            pv.Children.Add(undoBox);
            renameView.Children.Add(Section("Aperçu", null, pv));
            RefreshPreview();
        }

        UIElement BuildRules()
        {
            var r = rules;
            Action ch = () => { debounce.Stop(); debounce.Start(); };
            var sp = new StackPanel();
            var regex = Ui.Toggle("Expression régulière", r.UseRegex, v => { r.UseRegex = v; ch(); }); regex.Margin = new Thickness(4, 8, 14, 0);
            var mcase = Ui.Toggle("Respecter majuscules", r.MatchCase, v => { r.MatchCase = v; ch(); }); mcase.Margin = new Thickness(0, 8, 0, 0);
            sp.Children.Add(Row("Remplacer", Field("texte à chercher", r.Find, 190, v => { r.Find = v; ch(); }), Small("par", "SubText"), Field("(rien = enlever)", r.Replace, 190, v => { r.Replace = v; ch(); }), regex, mcase));
            sp.Children.Add(Row("Ajouter", Field("au début", r.Prefix, 190, v => { r.Prefix = v; ch(); }), Field("à la fin", r.Suffix, 190, v => { r.Suffix = v; ch(); })));
            sp.Children.Add(Row("Majuscules", Chips("ren-case", new[] { new[] { "0", "Garder" }, new[] { "1", "minuscules" }, new[] { "2", "MAJUSCULES" }, new[] { "3", "Chaque Mot" }, new[] { "4", "Première lettre" } }, r.Case.ToString(), v => { r.Case = int.Parse(v); ch(); })));
            var clean = Ui.Toggle("Nettoyer : « _ » et « . » deviennent des espaces, espaces en double enlevés", r.Clean, v => { r.Clean = v; ch(); }); clean.Margin = new Thickness(0, 6, 0, 4);
            sp.Children.Add(Row("", clean));
            var start = Field("1", r.NumberStart.ToString(), 60, v => { int n; if (int.TryParse(v, out n) && n >= 0) { r.NumberStart = n; ch(); } });
            sp.Children.Add(Row("Numéroter", Chips("ren-num", new[] { new[] { "0", "Non" }, new[] { "1", "Avant" }, new[] { "2", "Après" }, new[] { "3", "À la place du nom" } }, r.Number.ToString(), v => { r.Number = int.Parse(v); ch(); }),
                Small("à partir de", "SubText"), start,
                Chips("ren-dig", new[] { new[] { "1", "1" }, new[] { "2", "01" }, new[] { "3", "001" }, new[] { "4", "0001" } }, r.NumberDigits.ToString(), v => { r.NumberDigits = int.Parse(v); ch(); })));
            sp.Children.Add(Row("Date", Chips("ren-date", new[] { new[] { "0", "Non" }, new[] { "1", "Avant" }, new[] { "2", "Après" } }, r.Date.ToString(), v => { r.Date = int.Parse(v); ch(); }),
                Chips("ren-dsrc", new[] { new[] { "1", "Prise de vue (photos)" }, new[] { "0", "Modification" } }, r.DateTaken ? "1" : "0", v => { r.DateTaken = v == "1"; ch(); }),
                Chips("ren-dfmt", new[] { new[] { "yyyy-MM-dd", "2026-12-05" }, new[] { "yyyy-MM-dd HH'h'mm", "2026-12-05 14h30" }, new[] { "yyyyMMdd", "20261205" }, new[] { "dd-MM-yyyy", "05-12-2026" } }, r.DateFormat, v => { r.DateFormat = v; ch(); })));
            sp.Children.Add(Row("Séparateur", Chips("ren-sep", new[] { new[] { " ", "nom 01" }, new[] { "_", "nom_01" }, new[] { " - ", "nom - 01" }, new[] { "-", "nom-01" }, new[] { "", "nom01" } }, r.Sep, v => { r.Sep = v; ch(); }),
                Small("entre le nom, le numéro et la date")));
            TextBox ne = null;
            ne = Field("ex. jpg", r.NewExt, 90, v => { r.NewExt = v; ch(); });
            sp.Children.Add(Row("Extension", Chips("ren-ext", new[] { new[] { "0", "Garder" }, new[] { "1", "minuscules" }, new[] { "2", "Changer en" } }, r.Ext.ToString(), v => { r.Ext = int.Parse(v); ch(); }), ne,
                Small("changer l'extension ne convertit pas le fichier")));
            sp.Children.Add(Row("Ordre", Chips("ren-order", new[] { new[] { "0", "Par nom" }, new[] { "1", "Par date de modification" }, new[] { "2", "Par date de prise de vue" } }, r.Order.ToString(), v => { r.Order = int.Parse(v); ch(); }),
                Small("utile pour la numérotation")));
            var reset = Ui.Button("Link", "Remettre les règles à zéro", () => { rules = new RenameRules(); rulesCard.Child = null; var i = renameView.Children.IndexOf(rulesCard); renameView.Children.Remove(rulesCard);
                rulesCard = Section("Règles", "Elles s'appliquent dans cet ordre. L'aperçu en dessous se met à jour à chaque changement : rien n'est renommé avant d'appuyer sur le bouton.", BuildRules()); renameView.Children.Insert(i, rulesCard); RefreshPreview(); });
            reset.HorizontalAlignment = HorizontalAlignment.Left; reset.Margin = new Thickness(0, 6, 0, 0);
            sp.Children.Add(reset);
            return sp;
        }

        void AddRename(IEnumerable<string> paths)
        {
            if (renDemo) { renItems.Clear(); renDemo = false; }
            var have = new HashSet<string>(renItems.Select(i => i.Path), StringComparer.OrdinalIgnoreCase);
            foreach (var f in Expand(paths, f => true)) if (have.Add(f)) renItems.Add(Renamer.Item(f));
            SetTab(0);
            RefreshPreview();
        }

        void RefreshPreview()
        {
            preview = Renamer.Preview(renItems, rules, renDemo ? (Func<string, bool>)(p => false) : null);
            int changed = preview.Count(i => i.Changed && i.Problem == null), problems = preview.Count(i => i.Problem != null);
            renCount.Text = renItems.Count == 0 ? "Ou glisse des fichiers (ou un dossier) sur la fenêtre." : renItems.Count + " fichier" + (renItems.Count > 1 ? "s" : "") + " dans la liste.";
            renList.Children.Clear();
            if (preview.Count == 0)
                renList.Children.Add(Ui.Text("Ajoute des fichiers pour voir leurs nouveaux noms ici.", 13, FontWeights.Normal, "SubText", new Thickness(0)));
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            int row = 0;
            foreach (var it in preview.Take(250))
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var a = Ui.Text(it.Name, 12.5, FontWeights.Normal, "SubText", new Thickness(0, 3, 8, 3)); a.TextTrimming = TextTrimming.CharacterEllipsis; a.ToolTip = it.Path;
                var arrow = Ui.Icon("\uE72A", 11, "FaintText"); arrow.VerticalAlignment = VerticalAlignment.Center; arrow.HorizontalAlignment = HorizontalAlignment.Center;
                var bsp = new StackPanel { Margin = new Thickness(0, 3, 0, 3) };
                var b = Ui.Text(it.Changed ? it.NewName : "(inchangé)", 12.5, it.Changed ? FontWeights.SemiBold : FontWeights.Normal, it.Changed ? "Text" : "FaintText", new Thickness(0)); b.TextTrimming = TextTrimming.CharacterEllipsis;
                if (it.Problem != null) b.Foreground = new SolidColorBrush(Red);
                bsp.Children.Add(b);
                if (it.Problem != null) { var p = Ui.Text(it.Problem, 11, FontWeights.Normal, null, new Thickness(0)); p.Foreground = new SolidColorBrush(Red); bsp.Children.Add(p); }
                Grid.SetRow(a, row); Grid.SetRow(arrow, row); Grid.SetColumn(arrow, 1); Grid.SetRow(bsp, row); Grid.SetColumn(bsp, 2);
                g.Children.Add(a); g.Children.Add(arrow); g.Children.Add(bsp);
                row++;
            }
            if (preview.Count > 0) renList.Children.Add(g);
            if (preview.Count > 250) renList.Children.Add(Small("… et " + (preview.Count - 250) + " autres."));
            ((StackPanel)renGo.Content).Children.OfType<TextBlock>().Last().Text = changed == 0 ? "Renommer" : "Renommer " + changed + " fichier" + (changed > 1 ? "s" : "");
            renGo.IsEnabled = changed > 0 && !still;
            renStatus.Text = problems > 0 ? problems + " fichier" + (problems > 1 ? "s" : "") + " en rouge ne " + (problems > 1 ? "seront" : "sera") + " pas renommé" + (problems > 1 ? "s" : "") + "." : "";
            renStatus.Foreground = new SolidColorBrush(Amber);
            RefreshUndo();
        }

        void RefreshUndo()
        {
            if (undoBox == null) return;
            undoBox.Children.Clear();
            DateTime when = DateTime.MinValue;
            var steps = still ? null : Renamer.LastSteps(out when);
            if (steps == null || steps.Count == 0) return;
            var b = Ui.Button("Ghost", Ui.IconLabel("\uE7A7", "Annuler le dernier renommage (" + steps.Count + " fichier" + (steps.Count > 1 ? "s" : "") + ", " + Ago(when) + ")"), DoUndo);
            b.HorizontalAlignment = HorizontalAlignment.Left;
            undoBox.Children.Add(b);
        }

        static string Ago(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalMinutes < 1) return "à l'instant";
            if (d.TotalHours < 1) return "il y a " + (int)d.TotalMinutes + " min";
            if (t.Date == DateTime.Today) return "aujourd'hui à " + t.ToString("HH:mm");
            return "le " + t.ToString("d MMM à HH:mm", Fr);
        }

        void DoRename()
        {
            if (still) return;
            var errors = new List<string>();
            int n = Renamer.Apply(preview, errors);
            // la liste suit les nouveaux noms
            var map = preview.Where(i => i.Changed && i.Problem == null).ToDictionary(i => i.Path, i => Path.Combine(i.Dir, i.NewName), StringComparer.OrdinalIgnoreCase);
            foreach (var it in renItems) { string np; if (map.TryGetValue(it.Path, out np) && File.Exists(np)) { it.Path = np; it.TakenRead = it.Taken != null; } }
            rules = new RenameRules();
            var i0 = renameView.Children.IndexOf(rulesCard); renameView.Children.Remove(rulesCard);
            rulesCard = Section("Règles", "Elles s'appliquent dans cet ordre. L'aperçu en dessous se met à jour à chaque changement : rien n'est renommé avant d'appuyer sur le bouton.", BuildRules()); renameView.Children.Insert(i0, rulesCard);
            RefreshPreview();
            renStatus.Text = n + " fichier" + (n > 1 ? "s renommés" : " renommé") + (errors.Count > 0 ? " · " + errors.Count + " souci(s) : " + string.Join(" ; ", errors.Take(3)) : ".");
            renStatus.Foreground = new SolidColorBrush(errors.Count > 0 ? Amber : Green);
        }

        void DoUndo()
        {
            var errors = new List<string>();
            DateTime when;
            var steps = Renamer.LastSteps(out when) ?? new List<RenameStep>();
            int n = Renamer.Undo(errors);
            var map = steps.ToDictionary(s => s.To, s => s.From, StringComparer.OrdinalIgnoreCase);
            foreach (var it in renItems) { string op; if (map.TryGetValue(it.Path, out op) && File.Exists(op)) it.Path = op; }
            RefreshPreview();
            renStatus.Text = n + " nom" + (n > 1 ? "s" : "") + " remis comme avant" + (errors.Count > 0 ? " · " + string.Join(" ; ", errors.Take(3)) : ".");
            renStatus.Foreground = new SolidColorBrush(errors.Count > 0 ? Amber : Green);
        }

        // =============================================================== CONVERTIR

        readonly List<ConvJob> jobs = new List<ConvJob>();
        readonly ConvOptions opt = new ConvOptions();
        StackPanel convList, convOptions;
        TextBlock convStatus;
        Button convGo, convStop, convOpen;
        volatile bool stopFlag;
        bool demoNoOffice;   // rendus : montre la note sur LibreOffice
        public bool Converting { get; private set; }

        void AddConvert(IEnumerable<string> paths)
        {
            if (Converting) { Shell.Current.Toast("Une conversion est en cours : attends la fin pour en ajouter d'autres", ""); return; }
            jobs.RemoveAll(j => j.State == "fini" || j.State == "erreur" || j.State == "annule");
            var have = new HashSet<string>(jobs.Select(j => j.Source), StringComparer.OrdinalIgnoreCase);
            int skipped = 0;
            foreach (var f in Expand(paths, f => true))
            {
                var k = Converter.KindOf(f);
                if (k == Kind.Other) { skipped++; continue; }
                if (!have.Add(f)) continue;
                long size = 0; try { size = new FileInfo(f).Length; } catch { }
                jobs.Add(new ConvJob { Source = f, Kind = k, Size = size });
            }
            if (skipped > 0) Shell.Current.Toast(skipped + " fichier" + (skipped > 1 ? "s ignorés" : " ignoré") + " : ni image, ni vidéo, ni son, ni document", "");
            SetTab(1);
            RefreshConvert();
        }

        static string Size(long b) { return b >= 1L << 30 ? (b / 1073741824.0).ToString("0.0", Fr) + " Go" : b >= 1 << 20 ? (b / 1048576.0).ToString("0.0", Fr) + " Mo" : Math.Max(1, b / 1024) + " Ko"; }

        Border convStep2, convStep3;
        TextBlock convSummary;
        bool convMore;

        static readonly Dictionary<string, string> ConvHints = new Dictionary<string, string>
        {
            { "img:jpg", "photo légère, s'ouvre partout" }, { "img:png", "sans perte, garde la transparence" }, { "img:webp", "très léger, pour le web" },
            { "img:ico", "icône Windows" }, { "img:bmp", "brut, sans compression" }, { "img:gif", "ancien format, 256 couleurs" }, { "img:tiff", "impression, sans perte" },
            { "vid:mp4", "lisible partout (conseillé)" }, { "vid:mkv", "garde toutes les pistes" }, { "vid:webm", "pour le web" }, { "vid:gif", "petite animation sans son" },
            { "vid:mp3", "garder juste le son" }, { "vid:wav", "le son, sans perte" },
            { "aud:mp3", "lisible partout (conseillé)" }, { "aud:wav", "sans perte, gros fichier" }, { "aud:flac", "sans perte, plus léger" }, { "aud:ogg", "léger, jeux et web" },
            { "aud:m4a", "Apple, iPhone" }, { "aud:opus", "très léger, idéal pour la voix" },
            { "doc:pdf", "s'ouvre partout, à imprimer" }, { "doc:docx", "Word, modifiable" }, { "doc:odt", "Writer, modifiable" }, { "doc:doc", "Word 2003 et avant" },
            { "doc:rtf", "texte mis en forme, partout" }, { "doc:txt", "juste le texte" },
            { "xls:pdf", "pour lire ou imprimer" }, { "xls:xlsx", "Excel, avec les formules" }, { "xls:ods", "Calc, avec les formules" }, { "xls:xls", "Excel 2003 et avant" }, { "xls:csv", "le tableau brut (1re feuille)" },
            { "ppt:pdf", "pour lire ou imprimer" }, { "ppt:pptx", "PowerPoint, modifiable" }, { "ppt:odp", "Impress, modifiable" }, { "ppt:ppt", "PowerPoint 2003 et avant" },
            { "pdf:docx", "le PDF redevient modifiable" }, { "pdf:odt", "le PDF redevient modifiable" }, { "pdf:txt", "juste le texte" },
        };

        void BuildConvert()
        {
            // 1. les fichiers
            var fb = new StackPanel();
            fb.Children.Add(ConvDropZone());
            convList = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            fb.Children.Add(convList);
            convertView.Children.Add(Section("1.  Choisis les fichiers", "Des images, des vidéos, des sons ou des documents (Word, Excel, PowerPoint, PDF, LibreOffice), tu peux mélanger.", fb));

            // 2. le format
            convOptions = new StackPanel();
            convStep2 = Section("2.  Choisis le format voulu", null, convOptions);
            convertView.Children.Add(convStep2);

            // 3. convertir
            var act = new StackPanel();
            convSummary = Ui.Text("", 13, FontWeights.Normal, "SubText", new Thickness(0, 0, 0, 12)); convSummary.TextWrapping = TextWrapping.Wrap;
            act.Children.Add(convSummary);
            var btns = new WrapPanel();
            convGo = Ui.Button("Primary", Ui.IconLabel("", "Convertir"), StartConvert); convGo.Margin = new Thickness(0, 0, 8, 0);
            convStop = Ui.Button("Ghost", Ui.IconLabel("", "Arrêter"), StopConvert); convStop.Margin = new Thickness(0, 0, 8, 0);
            convOpen = Ui.Button("Ghost", Ui.IconLabel("", "Voir les fichiers convertis"), () => { var j = jobs.LastOrDefault(x => x.State == "fini"); if (j != null) ShowInExplorer(j.Output); }); convOpen.Margin = new Thickness(0, 0, 12, 0);
            btns.Children.Add(convGo); btns.Children.Add(convStop); btns.Children.Add(convOpen);
            convStatus = Small(""); convStatus.VerticalAlignment = VerticalAlignment.Center; btns.Children.Add(convStatus);
            act.Children.Add(btns);
            convStep3 = Section("3.  Lance la conversion", null, act);
            convertView.Children.Add(convStep3);
            RefreshConvert();
        }

        UIElement ConvDropZone()
        {
            var g = new Grid { MinHeight = 120 };
            var rect = new System.Windows.Shapes.Rectangle { RadiusX = 12, RadiusY = 12, StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 5, 4 }, Stroke = Ui.Res("FaintText"), Opacity = 0.7,
                Fill = new SolidColorBrush(Color.FromArgb(0x0C, 255, 255, 255)) };
            g.Children.Add(rect);
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16) };
            var ic = Ui.Icon("", 26, "SubText"); ic.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(ic);
            sp.Children.Add(Ui.Text("Glisse tes fichiers ici, sur la fenêtre", 15, FontWeights.SemiBold, "Text", new Thickness(0, 8, 0, 0), TextAlignment.Center));
            sp.Children.Add(Ui.Text("ou choisis-les :", 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0), TextAlignment.Center));
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
            var add = Ui.Button("Ghost", Ui.IconLabel("", "Choisir des fichiers"), () => { var f = PickFiles("Fichiers à convertir"); if (f != null) AddConvert(f); });
            var addDir = Ui.Button("Ghost", Ui.IconLabel("", "Tout un dossier"), () => { var d = FolderPicker.Pick(Owner, "Dossier à convertir", null); if (d != null) AddConvert(new[] { d }); });
            add.Margin = new Thickness(0, 0, 8, 0);
            add.IsEnabled = addDir.IsEnabled = !still;
            row.Children.Add(add); row.Children.Add(addDir);
            sp.Children.Add(row);
            g.Children.Add(sp);
            return g;
        }

        static string KindWord(Kind k, int n)
        {
            var w = k == Kind.Image ? "image" : k == Kind.Video ? "vidéo" : k == Kind.Doc ? "document" : k == Kind.Sheet ? "tableur" : k == Kind.Slides ? "présentation" : k == Kind.Pdf ? "PDF" : "son";
            return n + " " + w + (n > 1 && k != Kind.Pdf ? "s" : "");
        }

        static string Becomes(Kind k, int n)
        {
            if (n > 1) return "Tes " + KindWord(k, n) + " deviendront :";
            switch (k)
            {
                case Kind.Image: return "Ton image deviendra :";
                case Kind.Video: return "Ta vidéo deviendra :";
                case Kind.Doc: return "Ton document deviendra :";
                case Kind.Sheet: return "Ton tableur deviendra :";
                case Kind.Slides: return "Ta présentation deviendra :";
                case Kind.Pdf: return "Ton PDF deviendra :";
                default: return "Ton son deviendra :";
            }
        }

        static string KindGlyph(Kind k)
        {
            switch (k)
            {
                case Kind.Image: return "\uEB9F";
                case Kind.Video: return "\uE714";
                case Kind.Doc: return "\uE8A5";
                case Kind.Sheet: return "\uE80A";
                case Kind.Slides: return "\uE7F4";
                case Kind.Pdf: return "\uEA90";
                default: return "\uE8D6";
            }
        }

        static string TargetLabel(Kind k, string ext)
        {
            var list = Converter.Targets(k);
            var t = list.FirstOrDefault(x => x[0] == ext);
            return t != null ? t[1] : ext.ToUpperInvariant();
        }

        void RefreshConvert()
        {
            convList.Children.Clear();
            var waiting = jobs.Where(j => j.State == "attente").ToList();
            if (jobs.Count > 0)
            {
                var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                var clear = Ui.Button("Link", "Tout retirer", () => { if (Converting) return; jobs.Clear(); RefreshConvert(); });
                clear.Visibility = Converting ? Visibility.Collapsed : Visibility.Visible; clear.IsEnabled = !still;
                DockPanel.SetDock(clear, Dock.Right); head.Children.Add(clear);
                var counts = jobs.GroupBy(j => j.Kind).OrderBy(g => g.Key).Select(g => KindWord(g.Key, g.Count()));
                head.Children.Add(Ui.Text(string.Join(", ", counts), 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 4, 0, 0)));
                convList.Children.Add(head);
            }
            foreach (var j in jobs.Take(200))
            {
                var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                var ic = Ui.Icon(KindGlyph(j.Kind), 14, "SubText"); ic.Margin = new Thickness(0, 2, 10, 0); ic.VerticalAlignment = VerticalAlignment.Top;
                DockPanel.SetDock(ic, Dock.Left); row.Children.Add(ic);
                var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
                string st; Brush br = null;
                switch (j.State)
                {
                    case "encours": st = (int)(j.Progress * 100) + " %"; br = new SolidColorBrush(Amber); break;
                    case "fini": st = "✓ " + Path.GetFileName(j.Output) + (File.Exists(j.Output) ? " (" + Size(new FileInfo(j.Output).Length) + ")" : ""); br = new SolidColorBrush(Green); break;
                    case "erreur": st = "échec : " + j.Error; br = new SolidColorBrush(Red); break;
                    case "annule": st = "arrêté"; break;
                    default: st = "deviendra « " + Path.GetFileNameWithoutExtension(j.Source) + "." + Converter.TargetExt(j.Kind, opt) + " »"; break;
                }
                var stt = Ui.Text(st, 12, FontWeights.Normal, "FaintText", new Thickness(12, 0, 0, 0)); if (br != null) stt.Foreground = br;
                stt.MaxWidth = 380; stt.TextTrimming = TextTrimming.CharacterEllipsis; stt.ToolTip = j.Error ?? j.Output;
                right.Children.Add(stt);
                if (j.State == "fini")
                {
                    var jj = j;
                    var see = Ui.Button("Link", "Ouvrir", () => { try { Process.Start(new ProcessStartInfo(jj.Output) { UseShellExecute = true }); } catch { } });
                    see.Margin = new Thickness(8, -2, 0, 0); see.IsEnabled = !still; right.Children.Add(see);
                }
                if (j.State == "attente" && !Converting)
                {
                    var jj = j;
                    var rm = Ui.Button("Link", "✕", () => { jobs.Remove(jj); RefreshConvert(); });
                    rm.ToolTip = "Retirer de la liste"; rm.Margin = new Thickness(8, -2, 0, 0); rm.IsEnabled = !still; right.Children.Add(rm);
                }
                DockPanel.SetDock(right, Dock.Right); row.Children.Add(right);
                var nm = Ui.Text(Path.GetFileName(j.Source) + "   ", 12.5, FontWeights.Normal, "Text", new Thickness(0)); nm.TextTrimming = TextTrimming.CharacterEllipsis; nm.ToolTip = j.Source;
                var inner = new StackPanel();
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                line.Children.Add(nm); line.Children.Add(Ui.Text(Size(j.Size), 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)));
                inner.Children.Add(line);
                if (j.State == "encours")
                {
                    var bar = new Grid { Height = 3, Margin = new Thickness(0, 4, 0, 0) };
                    bar.Children.Add(new Border { CornerRadius = new CornerRadius(1.5), Background = new SolidColorBrush(Color.FromArgb(0x20, 255, 255, 255)) });
                    var fill = new Border { CornerRadius = new CornerRadius(1.5), Background = Ui.Gradient(Palette), HorizontalAlignment = HorizontalAlignment.Left };
                    bar.SizeChanged += (s, e) => fill.Width = Math.Max(0, bar.ActualWidth * j.Progress);
                    bar.Children.Add(fill);
                    inner.Children.Add(bar);
                }
                row.Children.Add(inner);
                convList.Children.Add(row);
            }
            if (jobs.Count > 200) convList.Children.Add(Small("… et " + (jobs.Count - 200) + " autres."));
            RefreshOptions();

            // étape 3 : ce qui va se passer
            int todo = waiting.Count;
            convStep2.Opacity = jobs.Count == 0 ? 0.5 : 1;
            convStep3.Opacity = todo == 0 && !Converting && !jobs.Any(j => j.State == "fini") ? 0.5 : 1;
            if (todo > 0)
            {
                var parts = waiting.GroupBy(j => j.Kind).OrderBy(g => g.Key).Select(g => KindWord(g.Key, g.Count()) + " en " + TargetLabel(g.Key, Converter.TargetExt(g.Key, opt)));
                var dirs = waiting.Select(j => Path.GetDirectoryName(j.Source)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                convSummary.Text = "On va convertir " + string.Join(", ", parts) + ". Chaque nouveau fichier est rangé à côté de l'original"
                    + (dirs.Count == 1 ? " (dans " + dirs[0] + ")" : "") + ", avec le même nom. Les originaux ne sont pas touchés.";
            }
            else if (Converting) convSummary.Text = "Conversion en cours… tu peux continuer à utiliser le PC.";
            else if (jobs.Any(j => j.State == "fini")) convSummary.Text = "C'est fait : les fichiers convertis sont à côté des originaux. Ajoute d'autres fichiers pour recommencer.";
            else convSummary.Text = "Ajoute d'abord des fichiers à l'étape 1.";
            convGo.IsEnabled = todo > 0 && !Converting && !still;
            convGo.Visibility = Converting ? Visibility.Collapsed : Visibility.Visible;
            convStop.Visibility = Converting ? Visibility.Visible : Visibility.Collapsed;
            convOpen.Visibility = jobs.Any(j => j.State == "fini") && !Converting ? Visibility.Visible : Visibility.Collapsed;
            ((StackPanel)convGo.Content).Children.OfType<TextBlock>().Last().Text = todo == 0 ? "Convertir" : "Convertir " + todo + " fichier" + (todo > 1 ? "s" : "");
        }

        WrapPanel Tiles(string group, string prefix, string[][] choices, string current, Action<string> set)
        {
            var w = new WrapPanel();
            foreach (var ch in choices)
            {
                var sp = new StackPanel { Margin = new Thickness(2, 1, 2, 2) };
                sp.Children.Add(new TextBlock { Text = ch[1], FontWeight = FontWeights.SemiBold, FontSize = 13 });
                string h;
                if (ConvHints.TryGetValue(prefix + ":" + ch[0], out h)) sp.Children.Add(new TextBlock { Text = h, FontSize = 11, Opacity = 0.65, Margin = new Thickness(0, 1, 0, 0) });
                var rb = new RadioButton { Content = sp, GroupName = group, IsChecked = ch[0] == current, Margin = new Thickness(0, 0, 8, 8), MinWidth = 150 };
                rb.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
                var val = ch[0];
                rb.Checked += (s, ev) => set(val);
                w.Children.Add(rb);
            }
            return w;
        }

        void RefreshOptions()
        {
            convOptions.Children.Clear();
            var kinds = jobs.Where(j => j.State == "attente" || j.State == "encours").GroupBy(j => j.Kind).ToDictionary(g => g.Key, g => g.Count());
            if (kinds.Count == 0)
            {
                convOptions.Children.Add(Ui.Text(jobs.Count == 0 ? "Les formats possibles apparaîtront ici dès que tu auras ajouté des fichiers." : "Rien à convertir pour l'instant.", 12.5, FontWeights.Normal, "FaintText", new Thickness(0)));
                return;
            }
            Action re = () => RefreshConvert();
            Func<string, TextBlock> head = t => Ui.Text(t, 13, FontWeights.SemiBold, "SubText", new Thickness(0, convOptions.Children.Count > 0 ? 8 : 0, 0, 8));
            if (kinds.ContainsKey(Kind.Image))
            {
                convOptions.Children.Add(head(Becomes(Kind.Image, kinds[Kind.Image])));
                convOptions.Children.Add(Tiles("cv-img", "img", Converter.ImageTargets, opt.ImageTo, v => { opt.ImageTo = v; re(); }));
            }
            if (kinds.ContainsKey(Kind.Video))
            {
                convOptions.Children.Add(head(Becomes(Kind.Video, kinds[Kind.Video])));
                convOptions.Children.Add(Tiles("cv-vid", "vid", Converter.VideoTargets, opt.VideoTo, v => { opt.VideoTo = v; re(); }));
            }
            if (kinds.ContainsKey(Kind.Audio))
            {
                convOptions.Children.Add(head(Becomes(Kind.Audio, kinds[Kind.Audio])));
                convOptions.Children.Add(Tiles("cv-aud", "aud", Converter.AudioTargets, opt.AudioTo, v => { opt.AudioTo = v; re(); }));
            }
            if (kinds.ContainsKey(Kind.Doc))
            {
                convOptions.Children.Add(head(Becomes(Kind.Doc, kinds[Kind.Doc])));
                convOptions.Children.Add(Tiles("cv-doc", "doc", Converter.DocTargets, opt.DocTo, v => { opt.DocTo = v; re(); }));
            }
            if (kinds.ContainsKey(Kind.Sheet))
            {
                convOptions.Children.Add(head(Becomes(Kind.Sheet, kinds[Kind.Sheet])));
                convOptions.Children.Add(Tiles("cv-xls", "xls", Converter.SheetTargets, opt.SheetTo, v => { opt.SheetTo = v; re(); }));
            }
            if (kinds.ContainsKey(Kind.Slides))
            {
                convOptions.Children.Add(head(Becomes(Kind.Slides, kinds[Kind.Slides])));
                convOptions.Children.Add(Tiles("cv-ppt", "ppt", Converter.SlidesTargets, opt.SlidesTo, v => { opt.SlidesTo = v; re(); }));
            }
            if (kinds.ContainsKey(Kind.Pdf))
            {
                convOptions.Children.Add(head(Becomes(Kind.Pdf, kinds[Kind.Pdf])));
                convOptions.Children.Add(Tiles("cv-pdf", "pdf", Converter.PdfTargets, opt.PdfTo, v => { opt.PdfTo = v; re(); }));
                convOptions.Children.Add(Small("Un PDF redevient modifiable, mais sa mise en page peut bouger un peu (surtout les PDF compliqués ou scannés)."));
            }

            // réglages fins, repliés par défaut (les valeurs de départ conviennent presque toujours)
            var more = Ui.Button("Link", (convMore ? "▾ Masquer" : "▸ Plus de réglages") + " (taille, qualité)", () => { convMore = !convMore; re(); });
            more.HorizontalAlignment = HorizontalAlignment.Left; more.Margin = new Thickness(-4, 4, 0, 0); more.IsEnabled = !still;
            convOptions.Children.Add(more);
            if (convMore)
            {
                var adv = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
                if (kinds.ContainsKey(Kind.Image))
                {
                    if (opt.ImageTo != "ico")
                        adv.Children.Add(Row("Taille des images", Chips("cv-imax", new[] { new[] { "0", "D'origine" }, new[] { "3840", "3840 px max" }, new[] { "1920", "1920 px" }, new[] { "1280", "1280 px" }, new[] { "800", "800 px" } }, opt.ImageMax.ToString(), v => opt.ImageMax = int.Parse(v))));
                    else adv.Children.Add(Row("Icône", Small("Icône Windows de 16 à 256 px, image centrée sur fond transparent.")));
                    if (opt.ImageTo == "jpg" || opt.ImageTo == "webp")
                        adv.Children.Add(Row("Qualité des images", Chips("cv-iq", new[] { new[] { "95", "Maximale" }, new[] { "90", "Haute" }, new[] { "80", "Normale" }, new[] { "65", "Légère" } }, opt.ImageQuality.ToString(), v => opt.ImageQuality = int.Parse(v))));
                }
                if (kinds.ContainsKey(Kind.Video))
                {
                    if (opt.VideoTo == "mp4" || opt.VideoTo == "mkv" || opt.VideoTo == "webm" || opt.VideoTo == "gif")
                        adv.Children.Add(Row("Taille des vidéos", Chips("cv-vh", new[] { new[] { "0", opt.VideoTo == "gif" ? "480p (conseillé)" : "D'origine" }, new[] { "1080", "1080p" }, new[] { "720", "720p" }, new[] { "480", "480p" } }, opt.VideoHeight.ToString(), v => { opt.VideoHeight = int.Parse(v); re(); })));
                    if (opt.VideoTo == "mp4" || opt.VideoTo == "mkv" || opt.VideoTo == "webm")
                    {
                        var q = new List<string[]>();
                        if (opt.VideoTo != "webm" && opt.VideoHeight == 0) q.Add(new[] { "0", "Sans réencoder (instantané)" });
                        q.Add(new[] { "1", "Haute" }); q.Add(new[] { "2", "Normale" }); q.Add(new[] { "3", "Légère" });
                        if (opt.VideoQuality == 0 && (opt.VideoTo == "webm" || opt.VideoHeight > 0)) opt.VideoQuality = 1;
                        adv.Children.Add(Row("Qualité des vidéos", Chips("cv-vq", q.ToArray(), opt.VideoQuality.ToString(), v => { opt.VideoQuality = int.Parse(v); re(); }),
                            Small(opt.VideoQuality == 0 ? "change juste l'emballage : aucune perte, quelques secondes" : "réencoder prend du temps (à peu près la durée de la vidéo)")));
                    }
                    if (opt.VideoTo == "gif") adv.Children.Add(Row("", Small("15 images par seconde. Un GIF devient vite lourd : garde-le court.")));
                }
                bool lossy = kinds.ContainsKey(Kind.Audio) && (opt.AudioTo == "mp3" || opt.AudioTo == "ogg" || opt.AudioTo == "m4a" || opt.AudioTo == "opus")
                    || kinds.ContainsKey(Kind.Video) && opt.VideoTo == "mp3";
                if (lossy)
                    adv.Children.Add(Row("Qualité du son", Chips("cv-ak", new[] { new[] { "320", "320 kb/s" }, new[] { "192", "192 kb/s" }, new[] { "128", "128 kb/s" } }, opt.AudioKbps.ToString(), v => opt.AudioKbps = int.Parse(v))));
                if (adv.Children.Count == 0) adv.Children.Add(Small("Rien à régler pour ce format."));
                convOptions.Children.Add(adv);
            }
            if (!still && jobs.Any(j => j.State == "attente" && Converter.NeedsFfmpeg(j.Source, opt)) && !Video.Ready)
                convOptions.Children.Add(Small("Les vidéos et les sons ont besoin de ffmpeg (outil libre, environ 90 Mo) : il sera téléchargé une seule fois au premier clic sur Convertir.", "SubText"));
            if (still ? demoNoOffice : jobs.Any(j => j.State == "attente" && Converter.NeedsOffice(j.Source)) && !Office.Ready)
                convOptions.Children.Add(Small("Les documents ont besoin de LibreOffice (gratuit, environ 350 Mo) : il sera installé une seule fois au premier clic sur Convertir, et Windows demandera l'autorisation. Tu pourras aussi t'en servir pour ouvrir et modifier tes documents.", "SubText"));
            foreach (var c in convOptions.Children.OfType<UIElement>()) c.IsEnabled = !Converting;
        }

        void StartConvert()
        {
            if (Converting || still) return;
            var todo = jobs.Where(j => j.State == "attente").ToList();
            if (todo.Count == 0) return;
            Converting = true; stopFlag = false;
            var o = new ConvOptions { ImageTo = opt.ImageTo, VideoTo = opt.VideoTo, AudioTo = opt.AudioTo, DocTo = opt.DocTo, SheetTo = opt.SheetTo, SlidesTo = opt.SlidesTo, PdfTo = opt.PdfTo, ImageMax = opt.ImageMax, ImageQuality = opt.ImageQuality, VideoHeight = opt.VideoHeight, VideoQuality = opt.VideoQuality, AudioKbps = opt.AudioKbps };
            RefreshConvert();
            var ui = Dispatcher;
            DateTime lastUi = DateTime.MinValue;
            Action<bool> refresh = force => { if (force || (DateTime.Now - lastUi).TotalMilliseconds > 250) { lastUi = DateTime.Now; ui.BeginInvoke(new Action(RefreshConvert)); } };
            Task.Run(() =>
            {
                if (todo.Any(j => Converter.NeedsFfmpeg(j.Source, o)) && !Video.Ready)
                {
                    try
                    {
                        Video.Install((d, t) => ui.BeginInvoke(new Action(() => convStatus.Text = "Téléchargement de ffmpeg… " + (t > 0 ? (int)(d * 100 / t) + " %" : Size(d)))), () => stopFlag);
                    }
                    catch (Exception ex)
                    {
                        ui.BeginInvoke(new Action(() => { convStatus.Text = stopFlag ? "Arrêté." : ex.Message; convStatus.Foreground = new SolidColorBrush(Red); }));
                        return;
                    }
                }
                if (todo.Any(j => Converter.NeedsOffice(j.Source)) && !Office.Ready)
                {
                    try
                    {
                        Office.Install(s => ui.BeginInvoke(new Action(() => { convStatus.Text = s; convStatus.Foreground = Ui.Res("SubText"); })), () => stopFlag);
                    }
                    catch (Exception ex)
                    {
                        // les documents passent en échec ; images, vidéos et sons se font quand même
                        foreach (var j in todo.Where(x => Converter.NeedsOffice(x.Source))) { j.State = "erreur"; j.Error = stopFlag ? "arrêté" : ex.Message; }
                        todo = todo.Where(x => !Converter.NeedsOffice(x.Source)).ToList();
                        if (stopFlag) return;
                    }
                }
                int ok = 0, ko = 0;
                foreach (var j in todo)
                {
                    if (stopFlag) { j.State = "annule"; continue; }
                    j.State = "encours"; j.Progress = 0;
                    refresh(true);
                    ui.BeginInvoke(new Action(() => { convStatus.Text = "Conversion " + (ok + ko + 1) + " sur " + todo.Count + "…"; convStatus.Foreground = Ui.Res("SubText"); }));
                    try { Converter.Convert(j, o, p => { j.Progress = p; refresh(false); }, () => stopFlag); j.State = "fini"; ok++; }
                    catch (OperationCanceledException) { j.State = "annule"; }
                    catch (Exception ex) { j.State = "erreur"; j.Error = ex.Message; ko++; }
                }
                ui.BeginInvoke(new Action(() =>
                {
                    convStatus.Text = stopFlag ? "Arrêté. " + ok + " fichier(s) converti(s)." : ok + " fichier" + (ok > 1 ? "s convertis" : " converti") + (ko > 0 ? ", " + ko + " échec(s)" : "") + ".";
                    convStatus.Foreground = new SolidColorBrush(ko > 0 || stopFlag ? Amber : Green);
                }));
            }).ContinueWith(t => ui.BeginInvoke(new Action(() => { Converting = false; RefreshConvert(); })));
        }

        public void StopConvert() { stopFlag = true; }

        static void ShowInExplorer(string path)
        {
            try { Process.Start("explorer.exe", "/select,\"" + path + "\""); } catch { }
        }

        // =============================================================== FICHIER BLOQUÉ

        StackPanel lockResult;
        string lockPath;

        void BuildLock()
        {
            var sp = new StackPanel();
            var t = Ui.Text("Windows refuse de supprimer, déplacer ou renommer un fichier parce qu'il est « ouvert dans un autre programme » ? Glisse-le ici (ou un dossier) : MyDashboard te dit quel programme le tient, et peut le fermer.", 13, FontWeights.Normal, "SubText", new Thickness(0));
            t.TextWrapping = TextWrapping.Wrap;
            sp.Children.Add(t);
            var btns = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            var f = Ui.Button("Primary", Ui.IconLabel("\uE8E5", "Choisir un fichier"), () => { var d = new OpenFileDialog { Title = "Fichier bloqué" }; if (d.ShowDialog(Owner) == true) CheckLock(d.FileName); });
            var d2 = Ui.Button("Ghost", Ui.IconLabel("\uE8B7", "Choisir un dossier"), () => { var d = FolderPicker.Pick(Owner, "Dossier bloqué", null); if (d != null) CheckLock(d); });
            f.Margin = new Thickness(0, 0, 8, 0); f.IsEnabled = d2.IsEnabled = !still;
            btns.Children.Add(f); btns.Children.Add(d2);
            sp.Children.Add(btns);
            lockView.Children.Add(Section("Qui bloque ce fichier ?", null, sp));
            lockResult = new StackPanel();
            lockView.Children.Add(lockResult);
            var note = Ui.Text("Windows sait dire quels programmes ont ouvert un fichier. Un antivirus ou un pilote peuvent aussi en bloquer un sans apparaître ici : dans ce cas, un redémarrage du PC règle le problème.", 11.5, FontWeights.Normal, "FaintText", new Thickness(4, 2, 0, 0));
            note.TextWrapping = TextWrapping.Wrap;
            lockView.Children.Add(note);
        }

        void CheckLock(string path)
        {
            SetTab(2);
            lockPath = path;
            lockResult.Children.Clear();
            lockResult.Children.Add(Ui.Card(Ui.Text("Recherche de ce qui tient « " + Path.GetFileName(path.TrimEnd('\\')) + " »…", 13, FontWeights.Normal, "SubText", new Thickness(0)), new Thickness(20, 14, 20, 14)));
            Task.Run(() => { int n; var l = Locks.Find(path, out n); return Tuple.Create(l, n); })
                .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (t.IsFaulted) ShowLocks(path, null, 0, t.Exception.InnerException.Message);
                    else ShowLocks(path, t.Result.Item1, t.Result.Item2, null);
                })));
        }

        void ShowLocks(string path, List<Locker> list, int scanned, string error)
        {
            lockResult.Children.Clear();
            var sp = new StackPanel();
            bool isDir = Directory.Exists(path) || (list == null && path.EndsWith("\\"));
            var h = new DockPanel();
            var again = Ui.Button("Link", Ui.IconLabel("\uE72C", "Vérifier à nouveau"), () => CheckLock(path)); again.IsEnabled = !still;
            DockPanel.SetDock(again, Dock.Right); h.Children.Add(again);
            var nm = Ui.Text(Path.GetFileName(path.TrimEnd('\\')), 15, FontWeights.SemiBold, "Text", new Thickness(0)); nm.TextTrimming = TextTrimming.CharacterEllipsis;
            h.Children.Add(nm);
            sp.Children.Add(h);
            var pth = Ui.Text(path + (isDir && scanned > 0 ? "  ·  " + scanned + " fichier" + (scanned > 1 ? "s" : "") + " vérifié" + (scanned > 1 ? "s" : "") : ""), 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 12));
            pth.TextTrimming = TextTrimming.CharacterEllipsis;
            sp.Children.Add(pth);
            if (error != null)
            {
                var e = Ui.Text("Impossible de vérifier : " + error, 13, FontWeights.Normal, null, new Thickness(0)); e.Foreground = new SolidColorBrush(Red); e.TextWrapping = TextWrapping.Wrap;
                sp.Children.Add(e);
            }
            else if (list.Count == 0)
            {
                var ok = Ui.Text("\u2713  Plus aucun programme ne le tient : tu peux le supprimer, le déplacer ou le renommer.", 13.5, FontWeights.SemiBold, null, new Thickness(0));
                ok.Foreground = new SolidColorBrush(Green); ok.TextWrapping = TextWrapping.Wrap;
                sp.Children.Add(ok);
                var b = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
                var del = Ui.Button("Ghost", Ui.IconLabel("\uE74D", "Mettre à la corbeille"), () => Recycle(path)); del.Margin = new Thickness(0, 0, 8, 0);
                var open = Ui.Button("Ghost", Ui.IconLabel("\uE838", "Ouvrir l'emplacement"), () => ShowInExplorer(path));
                del.IsEnabled = open.IsEnabled = !still;
                b.Children.Add(del); b.Children.Add(open);
                sp.Children.Add(b);
            }
            else
            {
                var w = Ui.Text(list.Count == 1 ? "1 programme le tient ouvert :" : list.Count + " programmes le tiennent ouvert :", 13.5, FontWeights.SemiBold, null, new Thickness(0, 0, 0, 6));
                w.Foreground = new SolidColorBrush(Amber);
                sp.Children.Add(w);
                foreach (var l in list) sp.Children.Add(LockRow(l));
            }
            lockResult.Children.Add(Ui.Card(sp, new Thickness(20, 14, 20, 16)));
            lockResult.Children[0].SetValue(MarginProperty, new Thickness(0, 0, 0, 10));
        }

        UIElement LockRow(Locker l)
        {
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
            var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (l.IsSelf) acts.Children.Add(Small("c'est MyDashboard : ferme ce que tu y as ouvert"));
            else if (l.IsService) acts.Children.Add(Small("service de Windows : redémarre le PC"));
            else if (l.IsExplorer)
            {
                var b = Ui.Button("Ghost", Ui.IconLabel("\uE72C", "Redémarrer l'Explorateur"), () => RestartExplorer());
                b.IsEnabled = !still; acts.Children.Add(b);
            }
            else
            {
                var close = Ui.Button("Ghost", "Fermer", () => CloseLocker(l, false)); close.Margin = new Thickness(0, 0, 8, 0);
                var kill = Ui.Button("Ghost", "Forcer la fermeture", () => CloseLocker(l, true));
                close.IsEnabled = kill.IsEnabled = !still;
                close.ToolTip = "Comme cliquer sur sa croix : il peut te demander d'enregistrer.";
                kill.ToolTip = "Il s'arrête net : ce qui n'est pas enregistré dedans est perdu.";
                acts.Children.Add(close); acts.Children.Add(kill);
            }
            DockPanel.SetDock(acts, Dock.Right); row.Children.Add(acts);
            var ic = Ui.GlyphTile(l.IsService ? "\uE912" : l.IsExplorer ? "\uEC50" : "\uE7C4", 34, 15, 10, Palette); ic.Margin = new Thickness(0, 0, 12, 0); ic.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(ic, Dock.Left); row.Children.Add(ic);
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            tx.Children.Add(Ui.Text(l.Name, 13.5, FontWeights.SemiBold, "Text", new Thickness(0)));
            var det = (l.Exe ?? "") + "  ·  n° " + l.Pid + (l.Service != null && l.Service.Length > 0 ? "  ·  service " + l.Service : "") + (l.Why != null ? "  ·  " + l.Why : "");
            var d = Ui.Text(det, 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 12, 0)); d.TextTrimming = TextTrimming.CharacterEllipsis; d.ToolTip = det;
            tx.Children.Add(d);
            row.Children.Add(tx);
            return row;
        }

        void CloseLocker(Locker l, bool force)
        {
            var p = lockPath;
            Task.Run(() =>
            {
                if (!force) return Locks.AskClose(l, 6000) ? null : "« " + l.Name + " » ne s'est pas fermé (une question attend peut-être dans sa fenêtre). Réessaie, ou force la fermeture.";
                return Locks.Kill(l);
            }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (t.Result != null && force && !Shell.IsAdmin && t.Result.Contains("relance MyDashboard en administrateur"))
                {
                    var r = MessageBox.Show(Window.GetWindow(this), "« " + l.Name + " » est lancé en administrateur : MyDashboard ne peut le fermer qu'avec les mêmes droits.\n\nRelancer MyDashboard en administrateur ? (Il se rouvre sur Fichiers, il faudra rechoisir le fichier.)",
                        "MyDashboard", MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (r == MessageBoxResult.Yes && Shell.Current.RestartAsAdmin("fichiers")) return;
                }
                if (t.Result != null) Shell.Current.Toast("Pas fermé : " + t.Result, "");
                CheckLock(p);
            })));
        }

        void RestartExplorer()
        {
            var p = lockPath;
            Task.Run(() =>
            {
                foreach (var pr in Process.GetProcessesByName("explorer")) try { pr.Kill(); pr.WaitForExit(4000); } catch { } finally { pr.Dispose(); }
                Thread.Sleep(1500);
                if (Process.GetProcessesByName("explorer").Length == 0) try { Process.Start("explorer.exe"); } catch { }
                Thread.Sleep(1500);
            }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => CheckLock(p))));
        }

        void Recycle(string path)
        {
            try
            {
                if (Directory.Exists(path)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                else Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                Shell.Current.Toast("« " + Path.GetFileName(path.TrimEnd('\\')) + " » mis à la corbeille", "");
                lockResult.Children.Clear();
            }
            catch (Exception ex) { Shell.Current.Toast("Toujours impossible : " + ex.Message, ""); CheckLock(path); }
        }

        // =============================================================== rendus de vérification

        public void Demo(int i)
        {
            if (i == 0)
            {
                renDemo = true;
                renItems.Clear();
                var d0 = new DateTime(2024, 6, 12, 14, 22, 33);
                string[] names = { "IMG_20240612_142233.jpg", "IMG_20240612_150812.JPG", "IMG_20240613_101045.jpg", "IMG_20240613_183002.jpg", "IMG_20240614_094417.jpg", "IMG_20240614_211530.jpg", "Plage du Sillon.jpg" };
                for (int k = 0; k < names.Length; k++)
                    renItems.Add(new RenameItem { Path = @"C:\Users\Toi\Images\Bretagne\" + names[k], Modified = d0.AddHours(k * 9.5), Taken = d0.AddHours(k * 9.5), TakenRead = true });
                rules = new RenameRules { Find = @"IMG_\d+_\d+", UseRegex = true, Replace = "Bretagne", Date = 1, Number = 2, Ext = 1, Order = 2 };
                var idx = renameView.Children.IndexOf(rulesCard); renameView.Children.Remove(rulesCard);
                rulesCard = Section("Règles", "Elles s'appliquent dans cet ordre. L'aperçu en dessous se met à jour à chaque changement : rien n'est renommé avant d'appuyer sur le bouton.", BuildRules()); renameView.Children.Insert(idx, rulesCard);
                SetTab(0); RefreshPreview();
            }
            else if (i == 4) { jobs.Clear(); SetTab(1); RefreshConvert(); }
            else if (i == 5 || i == 6) DemoSearch(i == 6);
            else if (i == 1)
            {
                jobs.Clear();
                jobs.Add(new ConvJob { Source = @"C:\Users\Toi\Images\capture.png", Kind = Kind.Image, Size = 2400000, State = "fini", Output = @"C:\Users\Toi\Images\capture.jpg" });
                jobs.Add(new ConvJob { Source = @"C:\Users\Toi\Vidéos\clip boss.mkv", Kind = Kind.Video, Size = 412000000, State = "encours", Progress = 0.42 });
                jobs.Add(new ConvJob { Source = @"C:\Users\Toi\Vidéos\fail.mov", Kind = Kind.Video, Size = 96000000 });
                jobs.Add(new ConvJob { Source = @"C:\Users\Toi\Musique\memo vocal.m4a", Kind = Kind.Audio, Size = 3100000 });
                jobs.Add(new ConvJob { Source = @"C:\Users\Toi\Documents\CV 2026.docx", Kind = Kind.Doc, Size = 48000 });
                jobs.Add(new ConvJob { Source = @"C:\Users\Toi\Documents\budget.xlsx", Kind = Kind.Sheet, Size = 31000 });
                jobs.Add(new ConvJob { Source = @"C:\Users\Toi\Téléchargements\facture.pdf", Kind = Kind.Pdf, Size = 210000 });
                demoNoOffice = true;
                SetTab(1); RefreshConvert();
                convStatus.Text = "Conversion 2 sur 4…";
            }
            else
            {
                SetTab(2);
                lockPath = @"C:\Users\Toi\Vidéos\montage final.mp4";
                if (i == 2)
                    ShowLocks(lockPath, new List<Locker> {
                        new Locker { Pid = 18452, Name = "VLC media player", Exe = @"C:\Program Files\VideoLAN\VLC\vlc.exe" },
                        new Locker { Pid = 7720, Name = "Explorateur Windows", Exe = @"C:\Windows\explorer.exe", IsExplorer = true },
                        new Locker { Pid = 2216, Name = "Service de recherche Windows", Exe = @"C:\Windows\System32\SearchIndexer.exe", IsService = true, Service = "WSearch" } }, 1, null);
                else ShowLocks(lockPath, new List<Locker>(), 1, null);
            }
        }
    }
}
