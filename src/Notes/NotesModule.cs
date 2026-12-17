using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MyDashboard.NotesApp
{
    /// <summary>« Notes » : un carnet de notes (texte mis en forme) et de tableaux blancs (dessin, formes, post-it, plans), avec dossiers, recherche, export et note rapide.</summary>
    public class NotesModule : Module
    {
        NotesPage page;
        public static readonly Color[] Palette = { Modules.C("#D97706"), Modules.C("#F59E0B"), Modules.C("#FCD34D") };
        public override string Id { get { return "notes"; } }
        public override string Title { get { return "Notes"; } }
        public override string Blurb { get { return "Prends des notes, fais des listes, dessine des plans et des schémas : tout est rangé et cherchable."; } }
        public override string Glyph { get { return ""; } }
        public override Color[] Colors { get { return Palette; } }
        protected override FrameworkElement Build() { page = new NotesPage(Shell.Current.Still); return page; }
        public override void OnShown() { page.Shown(); }
        public override void OnHidden() { if (page != null) page.Flush(); }
        /// <summary>Rendus : 0 = carnet avec une note ouverte, 10 = carnet vide, 20 = tableau blanc d'exemple, 30 = note rapide, 40 = recherche + rappels, 50 = lecture sur le téléphone.</summary>
        public override void SelectTab(int i) { var v = View; page.Demo(i); }

        public override HomeStatus GetHomeStatus()
        {
            var n = Store.Pages.Count;
            if (n == 0) return new HomeStatus("Carnet vide", HomeStatus.Tone.Neutral);
            var next = Store.Pages.Where(p => p.RemindTime() != null).OrderBy(p => p.RemindTime().Value).FirstOrDefault();
            if (next != null) return new HomeStatus("Rappel " + Reminders.Label(next.RemindTime().Value, DateTime.Now) + " : " + next.Title, HomeStatus.Tone.Live);
            var last = Store.Pages.OrderByDescending(p => p.ModifiedTime()).First();
            return new HomeStatus(n + " page" + (n > 1 ? "s" : "") + "  ·  dernière : " + last.Title, HomeStatus.Tone.Neutral);
        }

        public void OpenPage(NotePage p) { var v = View; page.Open(p); }
        /// <summary>Depuis la recherche partout : une page neuve, « note » ou « board ».</summary>
        public void NewPage(string kind) { var v = View; page.New(kind); }

        // =============================================================== note rapide (Ctrl+Alt+N)

        public const int HotId = 0xC0DE;
        public const string DefaultKey = "Ctrl+Alt+N";
        public static string HotkeyProblem;
        public static string HotkeyCombo { get { return Hotkeys.Stored("notes", DefaultKey); } }
        /// <summary>Nom du raccourci, « » s'il n'y en a pas.</summary>
        public static string HotkeyName { get { var c = HotkeyCombo; return c.Length == 0 ? "" : Hotkeys.Display(c); } }

        public static void AtStartup(Shell shell)
        {
            if (shell.Still || !shell.VisibleModules.Any(m => m.Id == "notes")) return;
            ApplyHotkey();
            Reminders.Init();
        }

        public static void ApplyHotkey()
        {
            HotkeyProblem = Hotkeys.Set(HotId, "Notes : note rapide", HotkeyCombo, QuickNote.ShowIt);
        }

        public static void SetHotkey(string combo) { Hotkeys.Store("notes", combo); ApplyHotkey(); }
    }

    /// <summary>La page du carnet : la liste à gauche, la page ouverte à droite.</summary>
    public class NotesPage : Grid
    {
        static readonly string[] Swatches = { "", "#F87171", "#FB923C", "#FACC15", "#4ADE80", "#38BDF8", "#A78BFA", "#F472B6" };
        readonly bool demo;
        readonly TextBox search = new TextBox();
        readonly WrapPanel filters = new WrapPanel { Margin = new Thickness(0, 10, 0, 6) };
        readonly StackPanel list = new StackPanel();
        readonly Grid right = new Grid();
        readonly DispatcherTimer saveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
        string filter = "*";            // "*" tout, "!" épinglées, sinon nom du dossier
        NotePage current;
        NoteEditor note;
        BoardView board;
        TextBox titleBox;
        TextBlock metaText;
        bool dirty, loaded;

        public NotesPage(bool demo)
        {
            this.demo = demo;
            if (demo) Store.IsDemo = true;
            Margin = new Thickness(28, 22, 28, 18);
            SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, Application.Current.FindResource("Ui"));
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(280) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            ColumnDefinitions.Add(new ColumnDefinition());

            // ---------- colonne de gauche
            var left = new Grid();
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            left.RowDefinitions.Add(new RowDefinition());
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var phone = Ui.Button("Link", Ui.IconLabel("\uE8EA", "Lire mes notes sur le téléphone"), ShowPhone);
            phone.HorizontalAlignment = HorizontalAlignment.Left; phone.Margin = new Thickness(0, 8, 0, 0);
            Grid.SetRow(phone, 4); left.Children.Add(phone);
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            head.Children.Add(Ui.GlyphTile("", 42, 20, 13, NotesModule.Palette));
            var ht = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            ht.Children.Add(Ui.Text("Notes", 22, FontWeights.Bold, "Text", new Thickness(0)));
            var hkRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
            var hkLbl = Ui.Text("Note rapide", 12, FontWeights.Normal, "FaintText", new Thickness(0, 0, 8, 0)); hkLbl.VerticalAlignment = VerticalAlignment.Top; hkLbl.Margin = new Thickness(0, 5, 8, 0);
            hkRow.Children.Add(hkLbl);
            hkRow.Children.Add(new HotkeyBox(NotesModule.HotkeyCombo, NotesModule.DefaultKey, NotesModule.HotId, v => { if (!demo) NotesModule.SetHotkey(v); }, true, true));
            ht.Children.Add(hkRow);
            head.Children.Add(ht);
            left.Children.Add(head);

            var newRow = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 10) };
            var nn = Ui.Button("Primary", Ui.IconLabel("", "Note"), () => New("note"));
            nn.Margin = new Thickness(0, 0, 5, 0); nn.ToolTip = "Nouvelle note : texte, listes, cases à cocher";
            var nb = Ui.Button("Ghost", Ui.IconLabel("", "Tableau"), () => New("board"));
            nb.Margin = new Thickness(5, 0, 0, 0); nb.ToolTip = "Nouveau tableau blanc : dessin, formes, flèches, post-it, plans";
            newRow.Children.Add(nn); newRow.Children.Add(nb);
            Grid.SetRow(newRow, 1); left.Children.Add(newRow);

            var sb = new StackPanel();
            search.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            search.Tag = "Chercher dans les notes…";
            search.TextChanged += (s, e) => RenderList();
            sb.Children.Add(search);
            sb.Children.Add(filters);
            Grid.SetRow(sb, 2); left.Children.Add(sb);

            var ls = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, -8, 0) };
            ls.Resources.Add(typeof(ScrollBar), new Style(typeof(ScrollBar), (Style)Application.Current.FindResource("ThinScroll")));
            Grid.SetRow(ls, 3); left.Children.Add(ls);
            Children.Add(left);

            Grid.SetColumn(right, 2);
            Children.Add(right);

            saveTimer.Tick += (s, e) => { saveTimer.Stop(); Flush(); };
            Store.Changed += () => { if (loaded) RenderList(); };
        }

        public void Shown()
        {
            if (loaded) return;
            loaded = true;
            RenderFilters();
            RenderList();
            var first = Store.Sorted(Store.Pages).FirstOrDefault();
            if (first != null) Open(first); else ShowEmpty();
        }

        // =============================================================== liste

        void RenderFilters()
        {
            filters.Children.Clear();
            filters.Children.Add(Chip("Tout", "*"));
            if (Store.Pages.Any(p => p.Pinned)) filters.Children.Add(Chip("Épinglées", "!"));
            if (Store.Pages.Any(p => p.RemindTime() != null)) filters.Children.Add(Chip("Rappels", "@"));
            if (Store.Pages.Any(p => p.Checks()[1] > p.Checks()[0])) filters.Children.Add(Chip("À faire", "?"));
            foreach (var f in Store.Folders.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase)) filters.Children.Add(Chip(f, f));
            var add = new Button { Content = new TextBlock { Text = "+ Dossier", FontSize = 12 }, ToolTip = "Créer un dossier", Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(9, 3, 9, 4) };
            add.SetResourceReference(FrameworkElement.StyleProperty, "Ghost");
            add.Click += (s, e) => { var n = Prompt.Ask(Window.GetWindow(this), "Nouveau dossier", "Nom du dossier :", ""); if (AddFolder(n)) { filter = n.Trim(); RenderFilters(); RenderList(); } };
            filters.Children.Add(add);
        }

        bool AddFolder(string n)
        {
            if (string.IsNullOrWhiteSpace(n)) return false;
            n = n.Trim();
            if (!Store.Folders.Any(x => string.Equals(x, n, StringComparison.CurrentCultureIgnoreCase))) { Store.Folders.Add(n); Store.Save(); }
            return true;
        }

        UIElement Chip(string text, string key)
        {
            var rb = new RadioButton { GroupName = "notesfilter", Content = text, IsChecked = filter == key, Margin = new Thickness(0, 0, 6, 6) };
            rb.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
            rb.Checked += (s, e) => { if (filter != key) { filter = key; RenderList(); } };
            if (key != "*" && key != "!" && key != "@" && key != "?")
            {
                var cm = new ContextMenu();
                cm.Items.Add(Menu("Renommer le dossier", () =>
                {
                    var n = Prompt.Ask(Window.GetWindow(this), "Renommer le dossier", "Nouveau nom :", key);
                    if (string.IsNullOrWhiteSpace(n) || n.Trim() == key) return;
                    n = n.Trim();
                    Store.Folders.Remove(key); if (!Store.Folders.Contains(n)) Store.Folders.Add(n);
                    foreach (var p in Store.Pages.Where(p => p.Folder == key)) p.Folder = n;
                    filter = n; Store.Save(); RenderFilters(); RenderList(); RefreshHeader();
                }));
                cm.Items.Add(Menu("Supprimer le dossier (les pages restent)", () =>
                {
                    Store.Folders.Remove(key);
                    foreach (var p in Store.Pages.Where(p => p.Folder == key)) p.Folder = "";
                    filter = "*"; Store.Save(); RenderFilters(); RenderList(); RefreshHeader();
                }));
                rb.ContextMenu = cm;
            }
            return rb;
        }

        static MenuItem Menu(string text, Action a)
        {
            var mi = new MenuItem { Header = text };
            mi.Click += (s, e) => a();
            return mi;
        }

        void RenderList()
        {
            list.Children.Clear();
            var q = search.Text;
            Func<NotePage, bool> inFilter = p => filter == "*" || (filter == "!" ? p.Pinned : filter == "@" ? p.RemindTime() != null : filter == "?" ? p.Checks()[1] > p.Checks()[0] : p.Folder == filter);
            var pages = Store.Sorted(Store.Pages.Where(p => inFilter(p) && Store.Matches(p, q)));
            if (filter == "@") pages = pages.OrderBy(p => p.RemindTime().Value).ToList();
            if (pages.Count == 0)
            {
                list.Children.Add(Ui.Text(Store.Pages.Count == 0 ? "Aucune page pour l'instant." : "Rien ne correspond.", 12.5, FontWeights.Normal, "FaintText", new Thickness(4, 10, 0, 0)));
                return;
            }
            foreach (var p in pages) list.Children.Add(Row(p));
        }

        UIElement Row(NotePage p)
        {
            bool sel = current == p;
            var b = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 9, 10, 10), Margin = new Thickness(0, 0, 8, 4), Cursor = Cursors.Hand };
            if (sel) b.SetResourceReference(Border.BackgroundProperty, "NavSel");
            else b.Background = Brushes.Transparent;
            b.MouseEnter += (s, e) => { if (current != p) b.Background = new SolidColorBrush(Color.FromArgb(0x10, 255, 255, 255)); };
            b.MouseLeave += (s, e) => { if (current != p) b.Background = Brushes.Transparent; };
            var g = new DockPanel();
            var icon = Ui.Icon(p.IsBoard ? "" : "", 14, "SubText");
            icon.Margin = new Thickness(0, 2, 10, 0); icon.VerticalAlignment = VerticalAlignment.Top;
            if (!string.IsNullOrEmpty(p.Color)) icon.Foreground = new SolidColorBrush(Modules.C(p.Color));
            DockPanel.SetDock(icon, Dock.Left);
            g.Children.Add(icon);
            var st = new StackPanel();
            var top = new DockPanel();
            if (p.Pinned) { var pin = Ui.Icon("", 11, "FaintText"); pin.Margin = new Thickness(6, 2, 0, 0); DockPanel.SetDock(pin, Dock.Right); top.Children.Add(pin); }
            if (p.RemindTime() != null) { var bell = Ui.Icon("\uEA8F", 11); bell.Foreground = new SolidColorBrush(Modules.C("#F472B6")); bell.Margin = new Thickness(6, 2, 0, 0); bell.ToolTip = "Rappel " + Reminders.Label(p.RemindTime().Value, DateTime.Now); DockPanel.SetDock(bell, Dock.Right); top.Children.Add(bell); }
            var t = Ui.Text(string.IsNullOrWhiteSpace(p.Title) ? "Sans titre" : p.Title, 13.5, FontWeights.SemiBold, "Text", new Thickness(0));
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            top.Children.Add(t);
            st.Children.Add(top);
            var pv = (p.Preview ?? "").Replace("\n", "  ").Replace(NoteEditor.Unchecked, "").Replace(NoteEditor.Checked, "").Trim();
            if (pv.StartsWith(p.Title ?? "\u0001")) pv = pv.Substring((p.Title ?? "").Length).Trim();
            var ck = p.Checks();
            var snip = Store.Snippet(p, search.Text);
            var meta = (p.RemindTime() != null ? "⏰ " + Reminders.Label(p.RemindTime().Value, DateTime.Now) : When(p.ModifiedTime())) + (ck[1] > 0 ? "  ·  ☑ " + ck[0] + "/" + ck[1] : "")
                + (p.Folder != "" && filter == "*" ? "  ·  " + p.Folder : "") + (snip == null && pv.Length > 0 ? "  ·  " + pv : "");
            var m = Ui.Text(meta, 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0));
            m.TextTrimming = TextTrimming.CharacterEllipsis;
            st.Children.Add(m);
            if (snip != null)
            {
                var sn = Ui.Text(snip, 11.5, FontWeights.Normal, "SubText", new Thickness(0, 3, 0, 0));
                sn.TextWrapping = TextWrapping.Wrap; sn.MaxHeight = 34; sn.TextTrimming = TextTrimming.CharacterEllipsis;
                sn.Foreground = new SolidColorBrush(Modules.C("#FCD34D"));
                st.Children.Add(sn);
            }
            g.Children.Add(st);
            b.Child = g;
            b.MouseLeftButtonUp += (s, e) => Open(p);
            b.ContextMenu = PageMenu(p);
            return b;
        }

        static string When(DateTime t)
        {
            if (t == DateTime.MinValue) return "";
            if (t.Date == DateTime.Today) return t.ToString("HH:mm");
            if (t.Date == DateTime.Today.AddDays(-1)) return "hier";
            if (t.Year == DateTime.Today.Year) return t.ToString("d MMM", new CultureInfo("fr-FR"));
            return t.ToString("dd/MM/yyyy");
        }

        ContextMenu PageMenu(NotePage p)
        {
            var cm = new ContextMenu();
            cm.Items.Add(Menu(p.Pinned ? "Désépingler" : "Épingler en haut", () => { p.Pinned = !p.Pinned; Store.Save(); RenderFilters(); RenderList(); RefreshHeader(); }));
            var col = new MenuItem { Header = "Couleur" };
            foreach (var c in Swatches) { var cc = c; col.Items.Add(Menu(cc == "" ? "Aucune" : ColorName(cc), () => { p.Color = cc; Store.Save(); RenderList(); RefreshHeader(); })); }
            cm.Items.Add(col);
            var fol = new MenuItem { Header = "Ranger dans" };
            fol.Items.Add(Menu("Aucun dossier", () => Move(p, "")));
            foreach (var f in Store.Folders) { var ff = f; fol.Items.Add(Menu(ff, () => Move(p, ff))); }
            fol.Items.Add(Menu("Nouveau dossier…", () => { var n = Prompt.Ask(Window.GetWindow(this), "Nouveau dossier", "Nom du dossier :", ""); if (AddFolder(n)) { Move(p, n.Trim()); RenderFilters(); } }));
            cm.Items.Add(fol);
            cm.Items.Add(new Separator());
            cm.Items.Add(Menu("Dupliquer", () => Duplicate(p)));
            cm.Items.Add(Menu("Supprimer…", () => Delete(p)));
            return cm;
        }

        static string ColorName(string c)
        {
            switch (c) { case "#F87171": return "Rouge"; case "#FB923C": return "Orange"; case "#FACC15": return "Jaune"; case "#4ADE80": return "Vert"; case "#38BDF8": return "Bleu"; case "#A78BFA": return "Violet"; case "#F472B6": return "Rose"; default: return c; }
        }

        void Move(NotePage p, string folder) { p.Folder = folder; Store.Save(); RenderList(); RefreshHeader(); }

        // =============================================================== pages

        public void New(string kind)
        {
            Flush();
            var p = Store.Create(kind, filter != "*" && filter != "!" ? filter : "");
            Open(p);
            if (titleBox != null) { titleBox.Focus(); titleBox.SelectAll(); }
        }

        void Duplicate(NotePage p)
        {
            Flush();
            var c = Store.Create(p.Kind, p.Folder);
            c.Title = p.Title + " (copie)"; c.Color = p.Color; c.Preview = p.Preview;
            if (!demo)
            {
                try { if (File.Exists(Store.ContentFile(p))) File.Copy(Store.ContentFile(p), Store.ContentFile(c), true); } catch { }
                try
                {
                    var from = Store.ImagesDir(p);
                    if (Directory.Exists(from))
                    {
                        Directory.CreateDirectory(Store.ImagesDir(c));
                        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(Store.ImagesDir(c), Path.GetFileName(f)), true);
                        // le tableau désigne ses images par chemin : on le fait pointer vers la copie
                        var bf = Store.ContentFile(c);
                        if (File.Exists(bf)) File.WriteAllText(bf, File.ReadAllText(bf).Replace(p.Id + "-images", c.Id + "-images"));
                    }
                }
                catch { }
            }
            Store.Save();
            Open(c);
        }

        void Delete(NotePage p)
        {
            if (MessageBox.Show(Window.GetWindow(this), "Supprimer « " + p.Title + " » ?\n\nElle part dans la corbeille de Windows : tu peux encore la récupérer de là.", "Notes",
                    MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            if (current == p) { saveTimer.Stop(); dirty = false; current = null; note = null; board = null; }
            Store.Delete(p);
            RenderFilters();
            var next = Store.Sorted(Store.Pages).FirstOrDefault();
            if (current == null) { if (next != null) Open(next); else ShowEmpty(); }
        }

        public void Open(NotePage p)
        {
            if (current == p && (note != null || board != null)) return;
            Flush();
            current = p;
            right.Children.Clear();
            right.RowDefinitions.Clear();
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            right.RowDefinitions.Add(new RowDefinition());
            note = null; board = null;

            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            DockPanel.SetDock(tools, Dock.Right);
            var pin = IconButton(p.Pinned ? "" : "", p.Pinned ? "Désépingler" : "Épingler en haut de la liste", () => { p.Pinned = !p.Pinned; Store.Save(); RenderFilters(); RenderList(); RefreshHeader(); });
            var bellBtn = IconButton(p.RemindTime() != null ? "\uEA8F" : "\uEA8F", p.RemindTime() != null ? "Rappel " + Reminders.Label(p.RemindTime().Value, DateTime.Now) + " : changer ou retirer" : "Me le rappeler à une heure choisie", null);
            if (p.RemindTime() != null) bellBtn.Foreground = new SolidColorBrush(Modules.C("#F472B6"));
            bellBtn.Click += (s, e) => { var cm = RemindMenu(p); cm.PlacementTarget = bellBtn; cm.IsOpen = true; };
            tools.Children.Add(bellBtn);
            tools.Children.Add(pin);
            var more = IconButton("", "Couleur, dossier, dupliquer, supprimer", null);
            more.Click += (s, e) => { var cm = PageMenu(p); cm.PlacementTarget = more; cm.IsOpen = true; };
            var export = Ui.Button("Ghost", Ui.IconLabel("", "Exporter"), null);
            export.Margin = new Thickness(6, 0, 6, 0);
            export.Click += (s, e) => { var cm = ExportMenu(p); cm.PlacementTarget = export; cm.IsOpen = true; };
            tools.Children.Add(export);
            tools.Children.Add(more);
            head.Children.Add(tools);

            var tl = new StackPanel();
            titleBox = new TextBox { Text = p.Title, FontSize = 24, FontWeight = FontWeights.Bold, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), Margin = new Thickness(-2, 0, 12, 0) };
            titleBox.SetResourceReference(Control.ForegroundProperty, "Text");
            titleBox.CaretBrush = (Brush)Application.Current.FindResource("Text");
            titleBox.TextChanged += (s, e) => { if (current == p && p.Title != titleBox.Text) { p.Title = titleBox.Text; Changed(); } };
            titleBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) { if (note != null) note.Box.Focus(); e.Handled = true; } };
            tl.Children.Add(titleBox);
            metaText = Ui.Text("", 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0));
            tl.Children.Add(metaText);
            head.Children.Add(tl);
            right.Children.Add(head);

            FrameworkElement body;
            if (p.IsBoard)
            {
                board = new BoardView(p, demo);
                board.Changed += Changed;
                body = board;
            }
            else
            {
                note = new NoteEditor(p, demo);
                note.Changed += Changed;
                body = note;
            }
            Grid.SetRow(body, 1);
            right.Children.Add(body);
            RefreshHeader();
            RenderList();
        }

        static Button IconButton(string glyph, string tip, Action a)
        {
            var b = new Button { Content = Ui.Icon(glyph, 14), ToolTip = tip, Width = 38, Height = 36, Margin = new Thickness(4, 0, 0, 0) };
            b.SetResourceReference(FrameworkElement.StyleProperty, "Ghost");
            b.Padding = new Thickness(0);
            if (a != null) b.Click += (s, e) => a();
            return b;
        }

        void RefreshHeader()
        {
            if (current == null || metaText == null) return;
            var parts = new List<string>();
            parts.Add(current.IsBoard ? "Tableau blanc" : "Note");
            if (current.Folder != "") parts.Add("dossier " + current.Folder);
            if (current.Pinned) parts.Add("épinglée");
            if (current.RemindTime() != null) parts.Add("rappel " + Reminders.Label(current.RemindTime().Value, DateTime.Now));
            var cks = current.Checks();
            if (cks[1] > 0) parts.Add(cks[0] + " case" + (cks[0] > 1 ? "s" : "") + " cochée" + (cks[0] > 1 ? "s" : "") + " sur " + cks[1]);
            var t = current.ModifiedTime();
            if (t != DateTime.MinValue) parts.Add("modifiée " + (t.Date == DateTime.Today ? "à " + t.ToString("HH:mm") : "le " + t.ToString("dd/MM à HH:mm")));
            metaText.Text = string.Join("  ·  ", parts);
            if (!string.IsNullOrEmpty(current.Color)) metaText.Foreground = new SolidColorBrush(Modules.C(current.Color));
            else metaText.SetResourceReference(TextBlock.ForegroundProperty, "FaintText");
        }

        ContextMenu RemindMenu(NotePage p)
        {
            var cm = new ContextMenu();
            var now = DateTime.Now;
            foreach (var kv in Reminders.Presets(now))
            {
                var when = kv.Value;
                cm.Items.Add(Menu(kv.Key + "  (" + Reminders.Label(when, now) + ")", () => SetRemind(p, when)));
            }
            cm.Items.Add(Menu("Autre moment…", () =>
            {
                var s = Prompt.Ask(Window.GetWindow(this), "Rappel", "Quand ? (ex. « demain 18h », « vendredi 14:30 », « 25/12 10h », « dans 2 h »)", "");
                if (s == null) return;
                var t = Reminders.Parse(s, DateTime.Now);
                if (t == null || t.Value <= DateTime.Now) { MessageBox.Show(Window.GetWindow(this), "Pas compris : « " + s + " ». Essaie par exemple « demain 18h » ou « 25/12 10h ».", "Rappel", MessageBoxButton.OK, MessageBoxImage.Information); return; }
                SetRemind(p, t);
            }));
            if (p.RemindTime() != null) { cm.Items.Add(new Separator()); cm.Items.Add(Menu("Retirer le rappel", () => SetRemind(p, null))); }
            return cm;
        }

        void SetRemind(NotePage p, DateTime? when)
        {
            Reminders.Set(p, when);
            if (!demo && when != null) Shell.Current.Toast("Rappel " + Reminders.Label(when.Value, DateTime.Now), "\uEA8F");
            var keep = current; current = null; Open(keep);
            RenderFilters(); RenderList();
        }

        // =============================================================== téléphone

        void ShowPhone()
        {
            Flush();
            current = null; note = null; board = null;
            right.Children.Clear();
            right.RowDefinitions.Clear();
            var st = new StackPanel { MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            head.Children.Add(Ui.GlyphTile("\uE8EA", 42, 20, 13, NotesModule.Palette));
            var ht = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            ht.Children.Add(Ui.Text("Mes notes sur le téléphone", 22, FontWeights.Bold, "Text", new Thickness(0)));
            ht.Children.Add(Ui.Text("En lecture, sur le même Wi-Fi que le PC", 12, FontWeights.Normal, "FaintText", new Thickness(0, -2, 0, 0)));
            head.Children.Add(ht);
            st.Children.Add(head);
            var body = new StackPanel();
            bool on = demo || NotesWeb.On;
            if (on)
            {
                string url = demo ? "http://192.168.1.23:8765/k7Hq2mXa9pLw/notes" : NotesWeb.Url;
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                var qr = new Border { Background = Brushes.White, Padding = new Thickness(10), CornerRadius = new CornerRadius(10), Child = new Image { Source = ColisApp.Qr.Image(ColisApp.Qr.Encode(url), 6), Width = 200, Height = 200, SnapsToDevicePixels = true } };
                RenderOptions.SetBitmapScalingMode(qr.Child, BitmapScalingMode.NearestNeighbor);
                row.Children.Add(qr);
                var tx = new StackPanel { Margin = new Thickness(20, 4, 0, 0), MaxWidth = 340 };
                tx.Children.Add(Ui.Text("Vise ce code avec l'appareil photo du téléphone.", 14, FontWeights.SemiBold, "Text", new Thickness(0)));
                var exp = Ui.Text("Tu verras la liste de tes notes, rangées par dossier, avec les cases à cocher, les images et les tableaux blancs. C'est une page de lecture : les changements se font sur le PC. Recharge la page pour voir les dernières modifications.", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 8, 0, 0));
                exp.TextWrapping = TextWrapping.Wrap;
                tx.Children.Add(exp);
                var u = new TextBox { Text = url, IsReadOnly = true, Margin = new Thickness(0, 12, 0, 0) };
                u.SetResourceReference(FrameworkElement.StyleProperty, "Field");
                tx.Children.Add(u);
                var stop = Ui.Button("Ghost", Ui.IconLabel("\uE71A", "Arrêter"), () => { NotesWeb.Stop(); ShowPhone(); });
                stop.HorizontalAlignment = HorizontalAlignment.Left; stop.Margin = new Thickness(0, 12, 0, 0); stop.IsEnabled = !demo;
                tx.Children.Add(stop);
                row.Children.Add(tx);
                body.Children.Add(row);
                body.Children.Add(Ui.Text("Seuls les appareils de ton réseau peuvent l'ouvrir, avec l'adresse secrète du QR code. Ça s'arrête tout seul après 30 minutes sans visite.", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 14, 0, 0)));
            }
            else
            {
                var exp = Ui.Text("MyDashboard affiche un QR code : vise-le avec le téléphone (même Wi-Fi que le PC) et tu lis tes notes, avec leurs cases à cocher, leurs images et les tableaux blancs. Rien ne passe par Internet.", 13, FontWeights.Normal, "SubText", new Thickness(0, 0, 0, 12));
                exp.TextWrapping = TextWrapping.Wrap;
                body.Children.Add(exp);
                var err = Ui.Text("", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 10, 0, 0)); err.TextWrapping = TextWrapping.Wrap; err.Foreground = new SolidColorBrush(Modules.C("#F87171"));
                var go = Ui.Button("Primary", Ui.IconLabel("\uE8EA", "Afficher le QR code"), () =>
                {
                    try { NotesWeb.Start(); ShowPhone(); }
                    catch (Exception ex) { err.Text = "Impossible : " + ex.Message; }
                });
                go.HorizontalAlignment = HorizontalAlignment.Left;
                body.Children.Add(go);
                body.Children.Add(err);
                if (!ColisApp.PhoneShare.FirewallReady())
                    body.Children.Add(Ui.Text("Si le téléphone n'arrive pas à ouvrir la page : autorise une fois MyDashboard dans le pare-feu, depuis Colis › Téléphone (même réglage).", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 10, 0, 0)));
            }
            st.Children.Add(Ui.Card(body, new Thickness(20, 16, 20, 16)));
            right.Children.Add(st);
            RenderList();
        }

        void ShowEmpty()
        {
            current = null; note = null; board = null;
            right.Children.Clear();
            right.RowDefinitions.Clear();
            var st = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 520 };
            var tile = Ui.GlyphTile("", 64, 30, 18, NotesModule.Palette); tile.HorizontalAlignment = HorizontalAlignment.Center;
            st.Children.Add(tile);
            st.Children.Add(Ui.Text("Ton carnet est vide", 22, FontWeights.Bold, "Text", new Thickness(0, 18, 0, 6), TextAlignment.Center));
            var d = Ui.Text("Une note pour écrire (listes, cases à cocher, titres), ou un tableau blanc pour dessiner, faire un schéma ou le plan d'une pièce. Tout s'enregistre tout seul.",
                13, FontWeights.Normal, "SubText", new Thickness(0, 0, 0, 18), TextAlignment.Center);
            d.TextWrapping = TextWrapping.Wrap;
            st.Children.Add(d);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var a = Ui.Button("Primary", Ui.IconLabel("", "Nouvelle note"), () => New("note")); a.Margin = new Thickness(0, 0, 10, 0);
            row.Children.Add(a);
            row.Children.Add(Ui.Button("Ghost", Ui.IconLabel("", "Nouveau tableau blanc"), () => New("board")));
            st.Children.Add(row);
            if (NotesModule.HotkeyName.Length > 0) st.Children.Add(Ui.Text("Astuce : " + NotesModule.HotkeyName + " ouvre une note rapide de n'importe où.", 12, FontWeights.Normal, "FaintText", new Thickness(0, 18, 0, 0), TextAlignment.Center));
            right.Children.Add(st);
            RenderList();
        }

        // =============================================================== enregistrement

        void Changed()
        {
            dirty = true;
            saveTimer.Stop();
            saveTimer.Start();
        }

        /// <summary>Enregistre tout de suite la page ouverte si elle a changé.</summary>
        public void Flush()
        {
            saveTimer.Stop();
            if (!dirty || current == null) return;
            dirty = false;
            try
            {
                if (note != null) note.Save();
                if (board != null) board.Save();
                Store.Save();
                RefreshHeader();
            }
            catch (Exception e) { Program.LogError("notes", e); Shell.Current.Toast("Note pas enregistrée : " + e.Message, ""); }
        }

        /// <summary>Recharge la page ouverte (après une note rapide ajoutée à elle).</summary>
        public void Reload(NotePage p)
        {
            if (current != p) { RenderList(); return; }
            Flush();
            current = null;
            Open(p);
        }

        // =============================================================== export

        ContextMenu ExportMenu(NotePage p)
        {
            var cm = new ContextMenu();
            cm.Items.Add(Menu("Image PNG…", () => ExportTo(p, "png", null)));
            cm.Items.Add(Menu("PDF…", () => ExportTo(p, "pdf", null)));
            if (!p.IsBoard) cm.Items.Add(Menu("Texte (.txt)…", () => ExportTo(p, "txt", null)));
            if (Shell.Current.VisibleModules.Any(m => m.Id == "colis"))
            {
                cm.Items.Add(new Separator());
                cm.Items.Add(Menu("Envoyer avec Colis", () =>
                {
                    var dir = Path.Combine(Path.GetTempPath(), "MyDashboard-notes");
                    Directory.CreateDirectory(dir);
                    var f = Path.Combine(dir, Export.SafeName(p.Title) + (p.IsBoard ? ".png" : ".pdf"));
                    if (ExportTo(p, p.IsBoard ? "png" : "pdf", f))
                    {
                        var colis = Shell.Current.AllModules.First(m => m.Id == "colis");
                        Shell.Current.Navigate("colis");
                        colis.ReceiveFiles(new List<string> { f });
                    }
                }));
            }
            return cm;
        }

        bool ExportTo(NotePage p, string ext, string path)
        {
            Flush();
            if (path == null)
            {
                var dlg = new Microsoft.Win32.SaveFileDialog
                {
                    FileName = Export.SafeName(p.Title) + "." + ext, DefaultExt = "." + ext,
                    Filter = ext == "png" ? "Image PNG (*.png)|*.png" : ext == "pdf" ? "Document PDF (*.pdf)|*.pdf" : "Texte (*.txt)|*.txt",
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                };
                if (dlg.ShowDialog(Window.GetWindow(this)) != true) return false;
                path = dlg.FileName;
            }
            try
            {
                if (ext == "txt")
                {
                    File.WriteAllText(path, (p.Title ?? "") + "\r\n\r\n" + NoteEditor.PlainText(note.Box.Document).Replace("\n", "\r\n"), new System.Text.UTF8Encoding(true));
                }
                else if (board != null)
                {
                    Rect bounds;
                    var el = board.ExportVisual(out bounds);
                    var img = Export.Render(el, bounds, 2, new SolidColorBrush(Modules.C("#14161F")));
                    if (ext == "png") Export.Png(img, path); else Export.Pdf(new List<BitmapSource> { img }, 192, path);
                }
                else if (note != null)
                {
                    var pages = note.RenderPages(144);
                    if (ext == "png") Export.Png(Export.Stack(pages), path); else Export.Pdf(pages, 144, path);
                }
                Shell.Current.Toast("Exporté : " + Path.GetFileName(path), "");
                return true;
            }
            catch (Exception e)
            {
                MessageBox.Show(Window.GetWindow(this), "Export impossible : " + e.Message, "Notes", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
        }

        // =============================================================== rendus

        public void Demo(int tab)
        {
            Store.IsDemo = true;
            var n = DateTime.Now;
            Func<string, string, string, string, bool, double, string, NotePage> mk = (title, kind, folder, color, pin, hoursAgo, preview) =>
                new NotePage { Id = Guid.NewGuid().ToString("N").Substring(0, 12), Title = title, Kind = kind, Folder = folder, Color = color, Pinned = pin, Preview = preview,
                    Created = n.AddHours(-hoursAgo - 5).ToString("o"), Modified = n.AddHours(-hoursAgo).ToString("o") };
            Store.Index.Folders = tab == 10 ? new List<string>() : new List<string> { "Jeux", "Projets", "Maison" };
            Store.Index.Pages = tab == 10 ? new List<NotePage>() : new List<NotePage>
            {
                mk("Soirée Rust samedi", "note", "Jeux", "#FB923C", true, 0.3, "Wipe à 20h sur le serveur onegrid. À faire avant : mettre à jour le serveur…"),
                mk("Plan de la base", "board", "Jeux", "", false, 2, "Entrée Atelier Coffres Lits"),
                mk("Notes rapides", "note", "", "", true, 26, "Racheter de la pâte thermique · appeler Léo pour le serveur"),
                mk("Idées MyDashboard", "note", "Projets", "#A78BFA", false, 30, "Notes et tableau blanc, sauvegarde auto des réglages…"),
                mk("Aménagement du bureau", "board", "Maison", "#4ADE80", false, 75, "Bureau 160 cm Étagère Fenêtre"),
                mk("Courses PC", "note", "", "", false, 200, "Clé USB 32 Go pour le BIOS, ventilateurs 140 mm"),
            };
            loaded = true;
            if (tab == 30) { RenderFilters(); RenderList(); Open(Store.Pages[0]); QuickNote.ShowDemo(this); return; }
            RenderFilters();
            if (tab == 10) { RenderList(); ShowEmpty(); return; }
            if (tab == 40)
            {
                Store.Pages[0].Remind = n.Date.AddDays(1).AddHours(18).ToString("o");
                Store.Pages[3].Remind = n.Date.AddDays(3).AddHours(9).ToString("o");
                Store.Pages[0].Preview = "Wipe à 20h sur le serveur onegrid. " + NoteEditor.Checked + " Mettre à jour le serveur " + NoteEditor.Unchecked + " Prévenir les 7 sur Discord " + NoteEditor.Unchecked + " Tester la nouvelle rad avec le Banc d'Essai";
                Store.Pages[5].Preview = "Clé USB 32 Go pour le BIOS, ventilateurs 140 mm, pâte thermique Arctic MX-6 pour le serveur";
                RenderFilters();
                search.Text = "serveur";
                Open(Store.Pages[0]);
                return;
            }
            if (tab == 50) { RenderList(); ShowPhone(); return; }
            Open(tab == 20 ? Store.Pages[1] : Store.Pages[0]);
        }
    }

    /// <summary>Une petite boîte pour demander un nom.</summary>
    public static class Prompt
    {
        public static string Ask(Window owner, string title, string label, string value)
        {
            var w = new Window
            {
                Title = title, Owner = owner, Width = 380, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen, ShowInTaskbar = false,
                Background = Ui.Res("Pop")
            };
            w.SetResourceReference(Window.FontFamilyProperty, "Ui");
            var st = new StackPanel { Margin = new Thickness(20, 16, 20, 18) };
            st.Children.Add(Ui.Text(label, 13, FontWeights.SemiBold, "Text", new Thickness(0, 0, 0, 8)));
            var tb = new TextBox { Text = value ?? "" };
            tb.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            st.Children.Add(tb);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            string result = null;
            var ok = Ui.Button("Primary", "OK", () => { result = tb.Text; w.Close(); });
            ok.IsDefault = true;
            var cancel = Ui.Button("Ghost", "Annuler", () => w.Close());
            cancel.IsCancel = true; cancel.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(cancel); row.Children.Add(ok);
            st.Children.Add(row);
            w.Content = st;
            w.Loaded += (s, e) => { Anim.Pop(st); tb.Focus(); tb.SelectAll(); };
            w.ShowDialog();
            return result;
        }
    }

    /// <summary>La note rapide : une petite fenêtre au-dessus de tout (Ctrl+Alt+N), le texte s'ajoute à la page « Notes rapides ».</summary>
    public class QuickNote : Window
    {
        static QuickNote open;
        readonly TextBox box = new TextBox();

        public static void ShowIt()
        {
            if (open != null) { open.Activate(); open.box.Focus(); return; }
            open = new QuickNote();
            open.Closed += (s, e) => open = null;
            open.Show();
            open.Activate();
        }

        /// <summary>Rendu : la fenêtre de note rapide posée sur la page.</summary>
        public static void ShowDemo(Grid host)
        {
            var q = new QuickNote();
            var content = (FrameworkElement)q.Content;
            q.Content = null;
            var frame = new Border { Child = content, Width = 460, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Modules.C("#1B1F2B")), BorderBrush = new SolidColorBrush(Color.FromArgb(0x50, 0xF5, 0x9E, 0x0B)), BorderThickness = new Thickness(1),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 40, ShadowDepth = 8, Opacity = 0.6 } };
            q.box.Text = "Racheter de la pâte thermique\nDemander à Léo l'IP du serveur";
            Grid.SetColumnSpan(frame, 3);
            host.Children.Add(frame);
        }

        QuickNote()
        {
            Title = "Note rapide";
            Width = 460; SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            SetResourceReference(FontFamilyProperty, "Ui");
            var st = new StackPanel { Margin = new Thickness(18, 14, 18, 16) };
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var close = new Button { Content = Ui.Icon("", 11), Width = 28, Height = 28, Padding = new Thickness(0), ToolTip = "Fermer (Échap)" };
            close.SetResourceReference(FrameworkElement.StyleProperty, "IconBtn");
            close.Click += (s, e) => Close();
            DockPanel.SetDock(close, Dock.Right);
            top.Children.Add(close);
            var t = new StackPanel { Orientation = Orientation.Horizontal };
            t.Children.Add(Ui.GlyphTile("", 28, 14, 8, NotesModule.Palette));
            t.Children.Add(Ui.Text("Note rapide", 15, FontWeights.SemiBold, "Text", new Thickness(10, 3, 0, 0)));
            top.Children.Add(t);
            st.Children.Add(top);
            box.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            box.AcceptsReturn = true; box.TextWrapping = TextWrapping.Wrap; box.MinHeight = 96; box.MaxHeight = 260;
            box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            box.Tag = "Une idée, un truc à faire, un numéro…";
            st.Children.Add(box);
            var row = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            var add = Ui.Button("Primary", Ui.IconLabel("", "Ajouter"), Add);
            DockPanel.SetDock(add, Dock.Right);
            row.Children.Add(add);
            var hint = Ui.Text("Ctrl+Entrée pour ajouter à « Notes rapides »  ·  Échap pour fermer", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 0, 10, 0));
            hint.VerticalAlignment = VerticalAlignment.Center; hint.TextWrapping = TextWrapping.Wrap;
            row.Children.Add(hint);
            st.Children.Add(row);
            var frame = new Border { Child = st, CornerRadius = new CornerRadius(14), Margin = new Thickness(16), Background = new SolidColorBrush(Modules.C("#1B1F2B")),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x50, 0xF5, 0x9E, 0x0B)), BorderThickness = new Thickness(1),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.55 } };
            frame.MouseLeftButtonDown += (s, e) => { if (e.OriginalSource == frame || e.OriginalSource is StackPanel || e.OriginalSource is TextBlock) try { DragMove(); } catch { } };
            Content = frame;
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { Close(); e.Handled = true; }
                else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { Add(); e.Handled = true; }
            };
            Loaded += (s, e) => box.Focus();
        }

        void Add()
        {
            var text = (box.Text ?? "").Trim();
            if (text.Length == 0) { Close(); return; }
            try
            {
                var shell = Shell.Current;
                var mod = shell == null ? null : shell.AllModules.OfType<NotesModule>().FirstOrDefault();
                var page = mod != null && mod.Built ? mod.View as NotesPage : null;
                if (page != null) page.Flush();
                var p = Store.QuickPage();
                NoteEditor.Append(p, text);
                Store.Save();
                if (page != null) page.Reload(p);
                if (shell != null) shell.Toast("Ajouté à « Notes rapides »", "");
                Close();
            }
            catch (Exception e) { MessageBox.Show(this, "Note pas enregistrée : " + e.Message, "Notes", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }
}
