using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.DisqueApp
{
    /// <summary>Dossiers choisis d'une fois sur l'autre.</summary>
    public class DupePrefs
    {
        public List<string> On { get; set; }
        public List<string> Off { get; set; }
        public List<string> Extra { get; set; }
        public long MinSize { get; set; }
        public DupePrefs() { On = new List<string>(); Off = new List<string>(); Extra = new List<string>(); MinSize = 1L << 20; }
        static string FilePath { get { return Path.Combine(AppInfo.Dir, "disque", "doublons.json"); } }
        public static DupePrefs Load() { return Json.Load<DupePrefs>(FilePath) ?? new DupePrefs(); }
        public void Save() { Json.Save(FilePath, this); }
    }

    /// <summary>L'écran « Doublons » d'Espace disque : fichiers identiques, l'original proposé, le reste à la Corbeille.</summary>
    public class DupesView : Grid
    {
        class Place { public string Name, Path, Glyph; public bool DefaultOn, Extra; public Border Chip; public bool On; }
        class FileRow { public DupeFile File; public DupeGroup Group; public CheckBox Check; public Border Tag; }

        const int MaxShown = 150;
        readonly bool demo;
        readonly DupePrefs prefs;
        readonly List<Place> places = new List<Place>();
        readonly WrapPanel placeHost;
        readonly List<RadioButton> sizeRadios = new List<RadioButton>();
        readonly Button searchBtn;
        readonly TextBlock searchText;
        readonly StackPanel resultList, emptyState;
        readonly ScrollViewer resultScroll;
        readonly Border progressBox, actionBar;
        readonly TextBlock progStage, progDetail, resultHead, resultSub, emptyTitle, emptySub, selText;
        readonly ProgressBar progBar;
        readonly Button trashBtn;
        readonly TextBlock trashText;
        readonly List<FileRow> rows = new List<FileRow>();
        List<DupeGroup> groups;
        volatile bool cancel;
        bool searching, trashing;

        public bool Busy { get { return searching || trashing; } }
        public void Cancel() { cancel = true; }

        public DupesView(bool demo)
        {
            this.demo = demo;
            prefs = demo ? new DupePrefs() : DupePrefs.Load();
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // ---------- 1. où chercher ----------
            var top = new StackPanel();
            var head = new DockPanel();
            var sl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            searchText = new TextBlock { Text = "Chercher les doublons" };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var sg = Ui.Icon("\uE721", 13); sg.Foreground = Brushes.White; sg.Margin = new Thickness(0, 1, 9, 0);
            sp.Children.Add(sg); sp.Children.Add(searchText);
            searchBtn = Ui.Button("Primary", sp, OnSearchClick);
            searchBtn.Padding = new Thickness(18, 10, 18, 10);
            DockPanel.SetDock(searchBtn, Dock.Right);
            head.Children.Add(searchBtn);
            var lb = new TextBlock { Text = "OÙ CHERCHER", VerticalAlignment = VerticalAlignment.Center };
            lb.SetResourceReference(StyleProperty, "Label");
            head.Children.Add(lb);
            top.Children.Add(head);
            placeHost = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            top.Children.Add(placeHost);
            var sizeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            var sz = Ui.Text("Taille minimum", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 0, 12, 0)); sz.VerticalAlignment = VerticalAlignment.Center;
            sizeRow.Children.Add(sz);
            var sizes = new[] { 1L, 1L << 20, 100L << 20 };
            var sizeNames = new[] { "Tous les fichiers", "1 Mo et plus", "100 Mo et plus" };
            for (int i = 0; i < sizes.Length; i++)
            {
                long v = sizes[i];
                var rb = new RadioButton { GroupName = "dmin", Content = sizeNames[i], Tag = v, IsChecked = prefs.MinSize == v };
                rb.SetResourceReference(StyleProperty, "Seg");
                rb.Checked += (s, e) => { prefs.MinSize = v; SavePrefs(); };
                sizeRadios.Add(rb);
                sizeRow.Children.Add(rb);
            }
            if (!sizeRadios.Any(r => r.IsChecked == true)) sizeRadios[1].IsChecked = true;
            top.Children.Add(sizeRow);
            var topCard = new Border { Child = top, Margin = new Thickness(0, 0, 0, 12) };
            topCard.SetResourceReference(StyleProperty, "CardBox");
            Children.Add(topCard);
            BuildPlaces();

            // ---------- 2. résultats ----------
            var mid = new Grid();
            emptyState = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(30) };
            var circle = new Grid { Width = 70, Height = 70, HorizontalAlignment = HorizontalAlignment.Center };
            var el = new System.Windows.Shapes.Ellipse(); el.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "AccentSoft");
            circle.Children.Add(el);
            var ic = Ui.Icon("\uE8C8", 28, "AccentLight"); ic.HorizontalAlignment = HorizontalAlignment.Center; ic.VerticalAlignment = VerticalAlignment.Center;
            circle.Children.Add(ic);
            emptyState.Children.Add(circle);
            emptyTitle = Ui.Text("Trouve les fichiers en double", 17, FontWeights.SemiBold, "Text", new Thickness(0, 14, 0, 4), TextAlignment.Center);
            emptySub = Ui.Text("Photos téléchargées deux fois, vidéos copiées, installateurs en trois exemplaires… Le contenu complet de chaque fichier est comparé, pas seulement le nom : seuls les vrais doublons sortent. "
                + "Les dossiers de Windows, des programmes et des jeux ne sont jamais parcourus.", 12.5, FontWeights.Normal, "SubText", new Thickness(0), TextAlignment.Center);
            emptySub.TextWrapping = TextWrapping.Wrap; emptySub.MaxWidth = 460;
            emptyState.Children.Add(emptyTitle); emptyState.Children.Add(emptySub);
            mid.Children.Add(emptyState);

            var ps = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(40, 0, 40, 0) };
            var pl = new DockPanel();
            var pt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            progStage = Ui.Text("", 15, FontWeights.SemiBold, "Text", new Thickness(0));
            progDetail = Ui.Text("", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 3, 0, 0)); progDetail.TextTrimming = TextTrimming.CharacterEllipsis;
            pt.Children.Add(progStage); pt.Children.Add(progDetail);
            pl.Children.Add(pt);
            ps.Children.Add(pl);
            progBar = new ProgressBar { Height = 6, Margin = new Thickness(0, 14, 0, 0), Maximum = 1, BorderThickness = new Thickness(0), Background = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)) };
            progBar.SetResourceReference(Control.ForegroundProperty, "AccentSolid");
            ps.Children.Add(progBar);
            progressBox = new Border { Child = ps, Visibility = Visibility.Collapsed };
            mid.Children.Add(progressBox);

            var res = new DockPanel();
            var rh = new DockPanel { Margin = new Thickness(18, 14, 18, 8) };
            DockPanel.SetDock(rh, Dock.Top);
            var links = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(links, Dock.Right);
            var l1 = Ui.Button("Link", "Reprendre la proposition", () => SetAll(true)); l1.Margin = new Thickness(0, 0, 14, 0);
            l1.ToolTip = "Coche tout sauf l'exemplaire proposé à garder dans chaque groupe";
            links.Children.Add(l1);
            links.Children.Add(Ui.Button("Link", "Tout décocher", () => SetAll(false)));
            rh.Children.Add(links);
            var rt = new StackPanel();
            resultHead = Ui.Text("", 18, FontWeights.Bold, "Text", new Thickness(0));
            resultSub = Ui.Text("", 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0)); resultSub.TextWrapping = TextWrapping.Wrap;
            rt.Children.Add(resultHead); rt.Children.Add(resultSub);
            rh.Children.Add(rt);
            res.Children.Add(rh);
            resultList = new StackPanel { Margin = new Thickness(12, 0, 12, 12) };
            resultScroll = new ScrollViewer { Content = resultList, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            res.Children.Add(resultScroll);
            res.Visibility = Visibility.Collapsed;
            res.Name = "res";
            mid.Children.Add(res);
            resultsPanel = res;

            var midCard = new Border { Child = mid, Padding = new Thickness(0) };
            midCard.SetResourceReference(StyleProperty, "CardBox");
            SetRow(midCard, 1);
            Children.Add(midCard);

            // ---------- 3. action ----------
            var ab = new DockPanel();
            trashText = new TextBlock { Text = "Mettre à la Corbeille" };
            var tp = new StackPanel { Orientation = Orientation.Horizontal };
            var tg = Ui.Icon("\uE74D", 13); tg.Foreground = Brushes.White; tg.Margin = new Thickness(0, 1, 9, 0);
            tp.Children.Add(tg); tp.Children.Add(trashText);
            trashBtn = Ui.Button("Primary", tp, OnTrashClick);
            trashBtn.Padding = new Thickness(20, 13, 20, 13); trashBtn.MinWidth = 240;
            DockPanel.SetDock(trashBtn, Dock.Right);
            ab.Children.Add(trashBtn);
            selText = Ui.Text("", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 0, 16, 0)); selText.TextWrapping = TextWrapping.Wrap; selText.VerticalAlignment = VerticalAlignment.Center;
            ab.Children.Add(selText);
            actionBar = new Border { Child = ab, Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
            SetRow(actionBar, 2);
            Children.Add(actionBar);

            if (demo) FillDemo();
        }

        readonly DockPanel resultsPanel;

        void SavePrefs() { if (!demo) prefs.Save(); }

        // =============================================================== dossiers

        void BuildPlaces()
        {
            string prof = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            places.Add(new Place { Name = "Téléchargements", Path = Path.Combine(prof, "Downloads"), Glyph = "\uE896", DefaultOn = true });
            places.Add(new Place { Name = "Bureau", Path = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Glyph = "\uE8FC", DefaultOn = true });
            places.Add(new Place { Name = "Documents", Path = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Glyph = "\uE8A5", DefaultOn = true });
            places.Add(new Place { Name = "Images", Path = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Glyph = "\uEB9F", DefaultOn = true });
            places.Add(new Place { Name = "Vidéos", Path = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), Glyph = "\uE714", DefaultOn = true });
            places.Add(new Place { Name = "Musique", Path = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), Glyph = "\uE8D6", DefaultOn = false });
            string sys = Path.GetPathRoot(Environment.SystemDirectory);
            try
            {
                foreach (var d in DriveInfo.GetDrives())
                    if (d.DriveType == DriveType.Fixed && d.IsReady && !string.Equals(d.Name, sys, StringComparison.OrdinalIgnoreCase))
                        places.Add(new Place { Name = "Disque " + d.Name.TrimEnd('\\') + (string.IsNullOrEmpty(d.VolumeLabel) ? "" : " (" + d.VolumeLabel + ")"), Path = d.Name, Glyph = "\uEDA2", DefaultOn = false });
            }
            catch { }
            foreach (var x in prefs.Extra) places.Add(new Place { Name = Path.GetFileName(x.TrimEnd('\\')), Path = x, Glyph = "\uE8B7", DefaultOn = true, Extra = true });
            foreach (var p in places) p.On = prefs.On.Contains(p.Path) || (p.DefaultOn && !prefs.Off.Contains(p.Path));
            RefreshPlaces();
        }

        void RefreshPlaces()
        {
            placeHost.Children.Clear();
            foreach (var p in places) { if (!demo && !Directory.Exists(p.Path)) continue; placeHost.Children.Add(Chip(p)); }
            var add = Ui.Button("Ghost", Ui.IconLabel("\uE710", "Autre dossier…"), AddFolder);
            add.Padding = new Thickness(12, 7, 12, 7); add.Margin = new Thickness(0, 0, 8, 8);
            placeHost.Children.Add(add);
        }

        Border Chip(Place p)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var g = new TextBlock { Text = p.On ? "\uE73E" : p.Glyph, FontFamily = (FontFamily)Application.Current.FindResource("Glyph"), FontSize = 12, Margin = new Thickness(0, 1, 7, 0) };
            var t = new TextBlock { Text = p.Name, FontSize = 12.5 };
            sp.Children.Add(g); sp.Children.Add(t);
            var b = new Border { Child = sp, CornerRadius = new CornerRadius(9), Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 8, 8), BorderThickness = new Thickness(1), Cursor = Cursors.Hand, ToolTip = p.Path };
            Action paint = () =>
            {
                g.Text = p.On ? "\uE73E" : p.Glyph;
                if (p.On) { b.SetResourceReference(Border.BackgroundProperty, "AccentSoft"); b.SetResourceReference(Border.BorderBrushProperty, "AccentSolid"); t.Foreground = g.Foreground = Brushes.White; }
                else { b.Background = new SolidColorBrush(Color.FromArgb(0x0B, 255, 255, 255)); b.BorderBrush = new SolidColorBrush(Color.FromArgb(0x1A, 255, 255, 255)); t.Foreground = g.Foreground = (Brush)Application.Current.FindResource("SubText"); }
            };
            paint();
            b.MouseLeftButtonUp += (s, e) =>
            {
                if (searching || trashing) return;
                p.On = !p.On;
                prefs.On.Remove(p.Path); prefs.Off.Remove(p.Path);
                (p.On ? prefs.On : prefs.Off).Add(p.Path);
                if (p.Extra && !p.On) { prefs.Extra.Remove(p.Path); places.Remove(p); prefs.Off.Remove(p.Path); RefreshPlaces(); }
                SavePrefs();
                paint();
            };
            p.Chip = b;
            return b;
        }

        void AddFolder()
        {
            if (searching || trashing) return;
            var dir = FolderPicker.Pick(Window.GetWindow(this), "Chercher aussi dans ce dossier", null);
            if (dir == null) return;
            dir = Path.GetFullPath(dir);
            var known = places.FirstOrDefault(p => string.Equals(p.Path.TrimEnd('\\'), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
            if (known != null) { known.On = true; }
            else
            {
                places.Add(new Place { Name = Path.GetFileName(dir.TrimEnd('\\')), Path = dir, Glyph = "\uE8B7", DefaultOn = true, Extra = true, On = true });
                prefs.Extra.Add(dir);
            }
            prefs.Off.Remove(dir); if (!prefs.On.Contains(dir)) prefs.On.Add(dir);
            SavePrefs();
            RefreshPlaces();
        }

        // =============================================================== recherche

        void OnSearchClick()
        {
            if (searching) { cancel = true; return; }
            if (trashing || demo) return;
            var roots = places.Where(p => p.On && Directory.Exists(p.Path)).Select(p => p.Path).ToList();
            if (roots.Count == 0) { Shell.Current.Toast("Choisis au moins un dossier", "\uE8B7"); return; }
            long min = prefs.MinSize;
            searching = true; cancel = false;
            ShowState("progress");
            progStage.Text = "Inventaire des fichiers…"; progDetail.Text = ""; progBar.IsIndeterminate = true;
            searchText.Text = "Arrêter";
            var tb = Shell.Current.TaskbarItemInfo;
            var sw = Stopwatch.StartNew();
            Task.Run(() => Dupes.Find(roots, min, () => cancel, p =>
            {
                string stage = p.Stage; long files = p.Files, cand = p.Candidates, done = p.BytesDone, total = p.BytesTotal;
                Dispatcher.BeginInvoke(new Action(() => ShowProgress(stage, files, cand, done, total)));
            })).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                searching = false;
                searchText.Text = "Chercher les doublons";
                if (tb != null) tb.ProgressState = System.Windows.Shell.TaskbarItemProgressState.None;
                if (t.IsFaulted)
                {
                    var ex = t.Exception.GetBaseException();
                    if (ex is OperationCanceledException) { ShowState(groups != null ? "results" : "empty"); Shell.Current.Toast("Recherche arrêtée", "\uE711"); return; }
                    ShowState("empty");
                    MessageBox.Show(Window.GetWindow(this), "La recherche n'a pas abouti :\n\n" + ex.Message, "Espace disque", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                groups = t.Result;
                ShowResults(sw.Elapsed);
            })));
        }

        void ShowProgress(string stage, long files, long cand, long done, long total)
        {
            if (!searching) return;
            progStage.Text = stage + "…";
            var tb = Shell.Current.TaskbarItemInfo;
            if (total > 0 && stage != "Inventaire des fichiers")
            {
                progBar.IsIndeterminate = false;
                progBar.Value = Math.Min(1, (double)done / total);
                progDetail.Text = Fmt.Num(cand) + " fichiers de même taille à comparer  ·  " + Fmt.Size(done) + " lus sur " + Fmt.Size(total);
                if (tb != null) { tb.ProgressState = System.Windows.Shell.TaskbarItemProgressState.Normal; tb.ProgressValue = progBar.Value; }
            }
            else
            {
                progBar.IsIndeterminate = true;
                progDetail.Text = Fmt.Num(files) + " fichiers vus";
                if (tb != null) tb.ProgressState = System.Windows.Shell.TaskbarItemProgressState.Indeterminate;
            }
        }

        void ShowState(string s)
        {
            emptyState.Visibility = s == "empty" ? Visibility.Visible : Visibility.Collapsed;
            progressBox.Visibility = s == "progress" ? Visibility.Visible : Visibility.Collapsed;
            resultsPanel.Visibility = s == "results" ? Visibility.Visible : Visibility.Collapsed;
            actionBar.Visibility = s == "results" && groups != null && groups.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var r in sizeRadios) r.IsEnabled = s != "progress";
        }

        void ShowResults(TimeSpan took)
        {
            rows.Clear();
            resultList.Children.Clear();
            if (groups.Count == 0)
            {
                emptyTitle.Text = "Aucun doublon trouvé";
                emptySub.Text = "Rien en double dans ces dossiers" + (prefs.MinSize > 1 ? " (fichiers de " + Fmt.Size(prefs.MinSize) + " et plus)" : "") + ". Tu peux ajouter d'autres dossiers ou baisser la taille minimum.";
                ShowState("empty");
                return;
            }
            long wasted = groups.Sum(g => g.Wasted);
            int extra = groups.Sum(g => g.Files.Count - 1);
            resultHead.Text = Fmt.Size(wasted) + " en double";
            resultSub.Text = Fmt.Num(extra) + " fichier" + (extra > 1 ? "s" : "") + " en trop dans " + Fmt.Num(groups.Count) + " groupe" + (groups.Count > 1 ? "s" : "")
                + "  ·  pour chaque groupe, l'exemplaire marqué « garder » reste ; les autres sont cochés" + (took.TotalSeconds >= 1 ? "  ·  " + Math.Round(took.TotalSeconds) + " s" : "");
            foreach (var g in groups.Take(MaxShown)) resultList.Children.Add(GroupCard(g));
            if (groups.Count > MaxShown)
            {
                var rest = groups.Skip(MaxShown).ToList();
                var more = Ui.Text("… et " + Fmt.Num(rest.Count) + " autres groupes plus petits (" + Fmt.Size(rest.Sum(g => g.Wasted)) + "), non affichés : ils ne sont pas touchés. Relance avec « 1 Mo et plus » pour les voir à part.",
                    12, FontWeights.Normal, "FaintText", new Thickness(8, 6, 8, 4));
                more.TextWrapping = TextWrapping.Wrap;
                resultList.Children.Add(more);
            }
            resultScroll.ScrollToTop();
            ShowState("results");
            UpdateSelection();
        }

        UIElement GroupCard(DupeGroup g)
        {
            var sp = new StackPanel();
            var hd = new DockPanel { Margin = new Thickness(6, 0, 6, 6) };
            var w = Ui.Text(Fmt.Size(g.Wasted) + " récupérables", 12, FontWeights.SemiBold, "AccentLight", new Thickness(0)); w.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(w, Dock.Right);
            hd.Children.Add(w);
            var ext = Path.GetExtension(g.Files[0].Path);
            var tt = new StackPanel { Orientation = Orientation.Horizontal };
            tt.Children.Add(Ui.Text(Path.GetFileName(g.Files.First(f => f.Keep).Path), 13.5, FontWeights.SemiBold, "Text", new Thickness(0)));
            tt.Children.Add(Ui.Text("   " + Fmt.Size(g.Size) + " × " + g.Files.Count, 12.5, FontWeights.Normal, "SubText", new Thickness(0, 1, 0, 0)));
            ((TextBlock)tt.Children[0]).TextTrimming = TextTrimming.CharacterEllipsis;
            ((TextBlock)tt.Children[0]).MaxWidth = 330;
            hd.Children.Add(tt);
            sp.Children.Add(hd);
            foreach (var f in g.Files.OrderByDescending(x => x.Keep))
            {
                var r = new FileRow { File = f, Group = g };
                var line = new DockPanel { Margin = new Thickness(6, 3, 6, 3) };
                r.Check = new CheckBox { IsChecked = !f.Keep, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), ToolTip = "Coché = mis à la Corbeille" };
                r.Check.SetResourceReference(StyleProperty, "Tick");
                var row = r;
                r.Check.Checked += (s, e) => { Guard(row); UpdateSelection(); };
                r.Check.Unchecked += (s, e) => UpdateSelection();
                line.Children.Add(r.Check);
                var date = Ui.Text(f.Modified == DateTime.MaxValue ? "" : f.Modified.ToString("dd/MM/yyyy"), 11.5, FontWeights.Normal, "FaintText", new Thickness(12, 0, 0, 0));
                date.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(date, Dock.Right);
                line.Children.Add(date);
                r.Tag = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                    Background = new SolidColorBrush(Color.FromArgb(0x26, 0x22, 0xC5, 0x5E)), Child = new TextBlock { Text = "garder", FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Modules.C("#86EFAC")) } };
                DockPanel.SetDock(r.Tag, Dock.Right);
                line.Children.Add(r.Tag);
                var path = Ui.Text(f.Path, 12.5, FontWeights.Normal, "SubText", new Thickness(0));
                path.TextTrimming = TextTrimming.CharacterEllipsis; path.VerticalAlignment = VerticalAlignment.Center; path.Cursor = Cursors.Hand;
                path.ToolTip = "Montrer dans l'explorateur\n" + f.Path;
                var fp = f.Path;
                path.MouseLeftButtonUp += (s, e) => { if (!demo) try { Process.Start("explorer.exe", "/select,\"" + fp + "\""); } catch { } };
                line.Children.Add(path);
                sp.Children.Add(line);
                rows.Add(r);
            }
            var card = new Border { Child = sp, CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 10, 10, 8), Margin = new Thickness(0, 0, 0, 8),
                Background = new SolidColorBrush(Color.FromArgb(0x08, 255, 255, 255)), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x16, 255, 255, 255)) };
            return card;
        }

        /// <summary>Jamais tous les exemplaires d'un groupe : si on coche le dernier, l'exemplaire « garder » est décoché.</summary>
        void Guard(FileRow changed)
        {
            var mine = rows.Where(r => r.Group == changed.Group).ToList();
            if (mine.All(r => r.Check.IsChecked == true))
            {
                var keep = mine.FirstOrDefault(r => r != changed && r.File.Keep) ?? mine.First(r => r != changed);
                keep.Check.IsChecked = false;
                Shell.Current.Toast("Un exemplaire reste toujours : celui-ci est gardé", "\uE73E");
            }
        }

        void SetAll(bool suggestion)
        {
            foreach (var r in rows) r.Check.IsChecked = suggestion && !r.File.Keep;
            UpdateSelection();
        }

        void UpdateSelection()
        {
            foreach (var r in rows) r.Tag.Visibility = r.Check.IsChecked == true ? Visibility.Collapsed : Visibility.Visible;
            var chosen = rows.Where(r => r.Check.IsChecked == true).ToList();
            long size = chosen.Sum(r => r.Group.Size);
            trashText.Text = chosen.Count > 0 ? "Mettre à la Corbeille  ·  " + Fmt.Size(size) : "Mettre à la Corbeille";
            trashBtn.IsEnabled = chosen.Count > 0 && !trashing && !searching;
            selText.Text = chosen.Count == 0 ? "Coche les copies à enlever."
                : Fmt.Num(chosen.Count) + " fichier" + (chosen.Count > 1 ? "s" : "") + " coché" + (chosen.Count > 1 ? "s" : "") + ". Ils vont à la Corbeille : tu peux les récupérer tant qu'elle n'est pas vidée.";
        }

        // =============================================================== Corbeille

        void OnTrashClick()
        {
            if (trashing || searching || demo || groups == null) return;
            var chosen = rows.Where(r => r.Check.IsChecked == true).ToList();
            if (chosen.Count == 0) return;
            long size = chosen.Sum(r => r.Group.Size);
            var msg = "Mettre " + Fmt.Num(chosen.Count) + " fichier" + (chosen.Count > 1 ? "s" : "") + " à la Corbeille (" + Fmt.Size(size) + ") ?\n\n"
                + "Dans chaque groupe, au moins un exemplaire reste à sa place.\nL'espace sera vraiment libéré quand tu videras la Corbeille (mode « Nettoyer »).";
            if (MessageBox.Show(Window.GetWindow(this), msg, "Espace disque", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var set = new HashSet<DupeFile>(chosen.Select(r => r.File));
            var touched = groups.Where(g => g.Files.Any(set.Contains)).ToList();
            trashing = true; cancel = false;
            trashBtn.IsEnabled = false; searchBtn.IsEnabled = false;
            selText.Text = "Mise à la Corbeille…";
            long freed = 0; List<string> failed = null;
            Task.Run(() => Dupes.Trash(touched, set.Contains, (n, p) => Dispatcher.BeginInvoke(new Action(() => selText.Text = "Mise à la Corbeille… " + (n + 1) + " / " + chosen.Count)), out freed, out failed))
                .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    trashing = false; searchBtn.IsEnabled = true;
                    // on retire ce qui est parti ; les groupes réduits à un seul fichier disparaissent
                    foreach (var g in groups) g.Files.RemoveAll(f => set.Contains(f) && !File.Exists(f.Path));
                    groups.RemoveAll(g => g.Files.Count < 2);
                    foreach (var g in groups) if (!g.Files.Any(f => f.Keep)) Dupes.ChooseKeeper(g);
                    int ok = t.IsFaulted ? 0 : t.Result;
                    Shell.Current.Toast(Fmt.Num(ok) + " fichier" + (ok > 1 ? "s" : "") + " à la Corbeille  ·  " + Fmt.Size(freed), "\uE74D");
                    if (failed != null && failed.Count > 0)
                        MessageBox.Show(Window.GetWindow(this), "Certains fichiers n'ont pas pu être déplacés (ouverts dans un programme ?) :\n\n" + string.Join("\n", failed.Take(12)) + (failed.Count > 12 ? "\n…" : ""), "Espace disque", MessageBoxButton.OK, MessageBoxImage.Information);
                    ShowResults(TimeSpan.Zero);
                })));
        }

        // =============================================================== rendus de vérification

        /// <summary>1 = recherche en cours.</summary>
        public void DemoState(int i)
        {
            if (i == 1) { searching = true; ShowState("progress"); progStage.Text = "Vérification du contenu…"; progBar.IsIndeterminate = false; progBar.Value = 0.43; progDetail.Text = "1 284 fichiers de même taille à comparer  ·  3,1 Go lus sur 7,2 Go"; searchText.Text = "Arrêter"; }
            if (i == 2) { groups = null; ShowState("empty"); }
        }

        void FillDemo()
        {
            string u = @"C:\Users\toi\";
            Func<long, string[], DupeGroup> mk = (size, paths) =>
            {
                var g = new DupeGroup { Size = size };
                int k = 0;
                foreach (var p in paths) g.Files.Add(new DupeFile { Path = u + p, Modified = new DateTime(2025, 3, 2).AddDays(k++ * 40) });
                Dupes.ChooseKeeper(g);
                return g;
            };
            groups = new List<DupeGroup>
            {
                mk(4200L << 20, new[] { @"Videos\Montage\rush final.mp4", @"Downloads\rush final.mp4", @"Desktop\rush final - Copie.mp4" }),
                mk(1900L << 20, new[] { @"Downloads\Win11_24H2_French_x64.iso", @"Documents\ISO\Win11_24H2_French_x64.iso" }),
                mk(312L << 20, new[] { @"Documents\Jeux\setup_rust_v2.exe", @"Downloads\setup_rust_v2 (1).exe", @"Downloads\setup_rust_v2 (2).exe" }),
                mk(48L << 20, new[] { @"Pictures\Vacances 2025\IMG_4412.HEIC", @"Downloads\IMG_4412.HEIC" }),
            };
            places.ForEach(p => { });
            ShowResults(TimeSpan.FromSeconds(38));
        }
    }
}
