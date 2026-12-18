using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace MyDashboard
{
    /// <summary>La fenêtre principale : barre latérale + page du module affiché.</summary>
    public class Shell : Window
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public static Shell Current;

        public readonly Settings Settings;
        public readonly List<Module> AllModules;
        readonly SettingsModule settingsModule = new SettingsModule();
        readonly FrameworkElement root;
        readonly Dictionary<string, RadioButton> navs = new Dictionary<string, RadioButton>();
        readonly DispatcherTimer toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
        readonly bool still;   // rendu hors écran : pas d'animation ni d'écriture
        public bool Still { get { return still; } }
        Module current;
        public string UpdatedTo;

        T F<T>(string name) where T : class { return (T)root.FindName(name); }

        public Shell(bool still)
        {
            Current = this;
            this.still = still;
            Settings = MyDashboard.Settings.Load();
            AllModules = Modules.CreateAll();
            Skin.Know(AllModules); Skin.Know(new Module[] { settingsModule });
            Skin.Apply(Settings);
            // nouveaux modules : ceux marqués « masqué par défaut » arrivent désactivés (à activer dans Réglages)
            bool changed = false;
            foreach (var m in AllModules)
            {
                if (Settings.Known.Contains(m.Id)) continue;
                Settings.Known.Add(m.Id);
                if (m.HiddenByDefault && !Settings.Hidden.Contains(m.Id)) Settings.Hidden.Add(m.Id);
                changed = true;
            }
            // Surveille Rust (masquée par défaut) est devenue « Pourquoi ça lag ? », pour tous les jeux : on la montre une fois
            if (!Settings.LagShown)
            {
                Settings.LagShown = true;
                Settings.Hidden.Remove("rustdiag");
                changed = true;
            }
            // pareil pour la Régie : elle n'est plus masquée par défaut. Ensuite, la masquer reste le choix de chacun
            if (!Settings.RegieShown)
            {
                Settings.RegieShown = true;
                Settings.Hidden.Remove("regie");
                changed = true;
            }
            if (changed && !still) Settings.Save();

            Title = "MyDashboard";
            Width = Settings.Width >= 900 ? Settings.Width : 1340;
            Height = Settings.Height >= 640 ? Settings.Height : 820;
            MinWidth = 1000; MinHeight = 680;
            if (Settings.Maximized) WindowState = WindowState.Maximized;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            // dernière position, si elle tombe encore sur un écran branché
            if (Settings.HasPos && !still
                && Settings.Left + 120 < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth
                && Settings.Left + Width - 120 > SystemParameters.VirtualScreenLeft
                && Settings.Top >= SystemParameters.VirtualScreenTop - 8
                && Settings.Top + 60 < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = Settings.Left; Top = Settings.Top;
            }
            Background = new SolidColorBrush(Skin.Now.Bg[0]);
            TaskbarItemInfo = new System.Windows.Shell.TaskbarItemInfo();
            try
            {
                Icon = Imaging.CreateBitmapSourceFromHIcon(System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location).Handle,
                    Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
            }
            catch { }

            root = (FrameworkElement)Program.LoadXaml("Shell.xaml");
            Content = root;

            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                int on = 1, round = 2;
                DwmSetWindowAttribute(h, 20, ref on, 4);
                DwmSetWindowAttribute(h, 33, ref round, 4);
                PaintCaption();
            };
            toastTimer.Tick += (s, e) => { toastTimer.Stop(); Anim.Toast(F<Border>("Toast"), false); };
            F<Button>("BtnRestart").Click += (s, e) => Restart();
            Closing += OnClosing;
            Closed += (s, e) => DisposeTray();
            PreviewKeyDown += OnShortcut;
            searchPanel = new SearchPanel(this);
            ((Panel)root).Children.Add(searchPanel);
            welcomePanel = new WelcomePanel(this);
            Light.Attach(this);
            ((Panel)root).Children.Add(welcomePanel);
            if (Settings.Welcome && !still) Loaded += (s0, e0) => Dispatcher.BeginInvoke(new Action(() => welcomePanel.Open()), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            SearchButton();
            // fichiers lâchés sur une page qui ne les prend pas elle-même : la page s'en sert si elle sait, sinon Colis
            root.AllowDrop = true;
            root.DragOver += (s, e) =>
            {
                if (e.Handled) return;
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) && DropTarget() != null ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            root.Drop += (s, e) =>
            {
                if (e.Handled || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                e.Handled = true;
                var target = DropTarget();
                var paths = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (target == null || paths == null || paths.Length == 0) return;
                Dispatcher.BeginInvoke(new Action(() => { Navigate(target.Id); target.ReceiveFiles(paths.ToList()); }));
            };

            BuildNav();
            F<TextBlock>("VersionText").Text = "MyDashboard " + AppInfo.Version + (IsAdmin ? "  ·  administrateur" : "");
            var start = AllModules.FirstOrDefault(m => m.Id == Settings.LastModule && IsShown(m));
            // juste après une mise à jour : on ouvre l'accueil, qui montre les nouveautés
            if (Changelog.Unseen(Settings).Count > 0) start = null;
            // une page qui plante au lancement ne doit jamais empêcher MyDashboard de s'ouvrir (ni de se mettre à jour)
            try { Navigate(start != null ? start.Id : "home"); }
            catch (Exception ex)
            {
                Program.LogError("page de départ", ex);
                if (start != null) { try { Navigate("home"); } catch (Exception ex2) { Program.LogError("accueil", ex2); } }
            }
            UpdateTray();
            if (!still)
            {
                ApplyStartWithWindows();
                BuildBell();
                Alerts.Changed += () => Dispatcher.BeginInvoke(new Action(() => { RefreshBell(); UpdateTrayText(); }));
                // un fichier de données illisible ou impossible à enregistrer : on le dit (cloche + bandeau), jamais en silence
                SafeFile.Problem += (sfPath, sfMsg) => Dispatcher.BeginInvoke(new Action(() => { Alerts.Add("Problème de fichier", sfMsg, null); Toast(sfMsg, ""); }));
                SafeFile.TellEarly();
                if (Carry.JustApplied > 0) Toast("Réglages remis : " + Carry.JustApplied + " fichier" + (Carry.JustApplied > 1 ? "s" : "") + ". Bienvenue chez toi !", "\uE73E");
                else if (Carry.ApplyError != null) Toast("Réglages pas remis : " + Carry.ApplyError, "\uE7BA");
            }
        }

        // =============================================================== cloche des alertes

        Border bellBadge; TextBlock bellCount; System.Windows.Controls.Primitives.Popup bellPopup; Border bellButton;

        void BuildBell()
        {
            var host = F<Border>("BellHost");
            var g = new Grid { Width = 34, Height = 34 };
            bellButton = new Border { CornerRadius = new CornerRadius(10), Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Alertes" };
            var icon = Ui.Icon("", 15, "SubText");
            icon.HorizontalAlignment = HorizontalAlignment.Center; icon.VerticalAlignment = VerticalAlignment.Center;
            bellButton.Child = icon;
            bellButton.MouseEnter += (s, e) => bellButton.Background = new SolidColorBrush(Color.FromArgb(0x1A, 255, 255, 255));
            bellButton.MouseLeave += (s, e) => bellButton.Background = Brushes.Transparent;
            bellButton.MouseLeftButtonUp += (s, e) => ToggleAlerts();
            g.Children.Add(bellButton);
            bellCount = new TextBlock { FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -1, 0, 0) };
            bellBadge = new Border { MinWidth = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44)), Padding = new Thickness(4, 0, 4, 0),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0), IsHitTestVisible = false, Child = bellCount,
                BorderBrush = new SolidColorBrush(Color.FromRgb(12, 15, 26)), BorderThickness = new Thickness(1.5) };
            g.Children.Add(bellBadge);
            host.Child = g;
            bellPopup = new System.Windows.Controls.Primitives.Popup { PlacementTarget = g, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, HorizontalOffset = -8, VerticalOffset = 6,
                StaysOpen = false, AllowsTransparency = true, PopupAnimation = System.Windows.Controls.Primitives.PopupAnimation.Fade };
            bellPopup.Closed += (s, e) => Alerts.MarkAllRead();
            RefreshBell();
        }

        void RefreshBell()
        {
            if (bellBadge == null) return;
            int n = Alerts.Unread;
            bellBadge.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
            bellCount.Text = n > 9 ? "9+" : n.ToString();
            ((TextBlock)bellButton.Child).Foreground = n > 0 ? Brushes.White : Ui.Res("SubText");
            bellButton.ToolTip = n > 0 ? n + " alerte" + (n > 1 ? "s" : "") + " pas encore vue" + (n > 1 ? "s" : "") : "Alertes";
            if (bellPopup != null && bellPopup.IsOpen) bellPopup.Child = AlertsPanel();
        }

        public void ToggleAlerts()
        {
            if (bellPopup == null) return;
            if (bellPopup.IsOpen) { bellPopup.IsOpen = false; return; }
            bellPopup.Child = AlertsPanel();
            bellPopup.IsOpen = true;
        }

        /// <summary>Le panneau des alertes : les plus récentes en haut, un clic ouvre l'outil concerné.</summary>
        FrameworkElement AlertsPanel()
        {
            var card = new Border { Width = 370, CornerRadius = new CornerRadius(14), Background = Ui.Res("Pop"),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), BorderThickness = new Thickness(1), Margin = new Thickness(10),
                Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.55, Color = Colors.Black } };
            System.Windows.Documents.TextElement.SetFontFamily(card, (FontFamily)Application.Current.FindResource("Ui"));
            var sp = new StackPanel();
            var head = new DockPanel { Margin = new Thickness(16, 14, 12, 8) };
            if (Alerts.All.Count > 0)
            {
                var clear = Ui.Button("Link", Ui.Text("Tout effacer", 12, FontWeights.Normal, "FaintText", new Thickness(0)), () => Alerts.Clear());
                DockPanel.SetDock(clear, Dock.Right); head.Children.Add(clear);
            }
            head.Children.Add(Ui.Text("Alertes", 15, FontWeights.Bold, "Text", new Thickness(0)));
            sp.Children.Add(head);
            if (Alerts.All.Count == 0)
            {
                var empty = new StackPanel { Margin = new Thickness(16, 18, 16, 26), HorizontalAlignment = HorizontalAlignment.Center };
                var ok = Ui.Icon("", 22, "FaintText"); ok.HorizontalAlignment = HorizontalAlignment.Center;
                empty.Children.Add(ok);
                empty.Children.Add(Ui.Text("Rien à signaler", 13, FontWeights.SemiBold, "SubText", new Thickness(0, 8, 0, 2), TextAlignment.Center));
                var sub = Ui.Text("Disques, sites surveillés, serveurs, batteries, températures : tout arrive ici.", 12, FontWeights.Normal, "FaintText", new Thickness(0), TextAlignment.Center);
                sub.TextWrapping = TextWrapping.Wrap;
                empty.Children.Add(sub);
                sp.Children.Add(empty);
            }
            else
            {
                var list = new StackPanel { Margin = new Thickness(6, 0, 6, 8) };
                foreach (var a in Alerts.All) list.Children.Add(AlertRow(a));
                sp.Children.Add(new ScrollViewer { Content = list, MaxHeight = 440, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            }
            card.Child = sp;
            return card;
        }

        FrameworkElement AlertRow(Alert a)
        {
            var mod = AllModules.FirstOrDefault(m => m.Id == a.Module);
            var row = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 9, 8, 10), Margin = new Thickness(0, 1, 0, 1), Background = Brushes.Transparent };
            if (mod != null) row.Cursor = System.Windows.Input.Cursors.Hand;
            if (!a.Read) row.Background = new SolidColorBrush(Color.FromArgb(0x10, 255, 255, 255));
            var bg = row.Background;
            row.MouseEnter += (s, e) => row.Background = new SolidColorBrush(Color.FromArgb(0x1E, 255, 255, 255));
            row.MouseLeave += (s, e) => row.Background = bg;
            var dp = new DockPanel();
            var tile = Ui.GlyphTile(mod != null ? mod.Glyph : "", 30, 13, 9, mod != null ? mod.Colors : Modules.Brand);
            tile.VerticalAlignment = VerticalAlignment.Top; tile.Margin = new Thickness(0, 1, 10, 0);
            DockPanel.SetDock(tile, Dock.Left); dp.Children.Add(tile);
            var x = Ui.Button("Link", Ui.Icon("", 9, "FaintText"), () => Alerts.Remove(a));
            x.VerticalAlignment = VerticalAlignment.Top; x.Margin = new Thickness(6, 2, 0, 0); x.ToolTip = "Effacer";
            DockPanel.SetDock(x, Dock.Right); dp.Children.Add(x);
            var tx = new StackPanel();
            var t1 = new DockPanel();
            if (!a.Read)
            {
                var dot = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44)), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(dot, Dock.Left); t1.Children.Add(dot);
            }
            var title = Ui.Text(a.Title, 13, FontWeights.SemiBold, "Text", new Thickness(0)); title.TextTrimming = TextTrimming.CharacterEllipsis;
            t1.Children.Add(title);
            tx.Children.Add(t1);
            if (!string.IsNullOrEmpty(a.Text)) { var b = Ui.Text(a.Text, 12, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0)); b.TextWrapping = TextWrapping.Wrap; tx.Children.Add(b); }
            tx.Children.Add(Ui.Text(Alerts.Ago(a.Time()) + (mod != null ? "  ·  " + mod.Title : ""), 11, FontWeights.Normal, "FaintText", new Thickness(0, 3, 0, 0)));
            dp.Children.Add(tx);
            row.Child = dp;
            if (mod != null) row.MouseLeftButtonUp += (s, e) => { if (e.Handled) return; bellPopup.IsOpen = false; if (IsShown(mod)) Navigate(mod.Id); };
            return row;
        }

        /// <summary>Rendu de vérification : le panneau ouvert, posé sous la cloche (pas de vraie fenêtre surgissante hors écran).</summary>
        public void ShowAlertsForRender()
        {
            Alerts.IsDemo = true;
            BuildBell();
            var p = AlertsPanel();
            p.HorizontalAlignment = HorizontalAlignment.Left; p.VerticalAlignment = VerticalAlignment.Top;
            p.Margin = new Thickness(176, 62, 0, 0);
            Panel.SetZIndex(p, 100);
            ((Panel)root).Children.Add(p);
        }

        // =============================================================== lancement avec Windows

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "MyDashboard";
        public const string BackgroundFlag = "--fond";

        /// <summary>Écrit (ou retire) le lancement avec Windows ; refait si l'exe a changé de place.</summary>
        public void ApplyStartWithWindows()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    if (Updater.ExePath.StartsWith(System.IO.Path.GetTempPath(), StringComparison.OrdinalIgnoreCase)) return;   // une version d'essai ne s'inscrit pas au démarrage de Windows
                    var want = "\"" + Updater.ExePath + "\" " + BackgroundFlag;
                    if (Settings.StartWithWindows) { if ((k.GetValue(RunName) as string) != want) k.SetValue(RunName, want); }
                    else if (k.GetValue(RunName) != null) k.DeleteValue(RunName);
                }
            }
            catch { }
        }

        /// <summary>Lancé avec Windows : la fenêtre se construit sans se montrer, seule l'icône près de l'horloge apparaît.</summary>
        public void StartHidden()
        {
            ShowInTaskbar = false;
            WindowState = WindowState.Minimized;
            Loaded += (s, e) =>
            {
                Hide();
                ShowInTaskbar = true;
                WindowState = Settings.Maximized ? WindowState.Maximized : WindowState.Normal;
                UpdateTray();
            };
        }

        bool KeepInTray { get { return Settings.CloseToTray || Settings.StartWithWindows; } }

        // =============================================================== navigation

        /// <summary>Outils actifs dans l'ordre d'affichage : l'accueil, puis les favoris, puis les autres (ordre choisi par l'utilisateur).</summary>
        public IEnumerable<Module> VisibleModules { get { return AllModules.Where(m => m.Id == "home").Concat(Arranged()); } }
        /// <summary>Ce qui est dans la barre latérale : l'accueil, les favoris, puis les outils cochés « dans la barre ».</summary>
        public List<Module> BarModules { get { return VisibleModules.Where(m => m.Id == "home" || InBar(m.Id)).ToList(); } }
        public bool IsFavorite(string id) { return Settings.Favorites.Contains(id); }
        public bool InBar(string id) { return IsFavorite(id) || !Settings.OffBar.Contains(id); }

        List<Module> Arranged()
        {
            var list = AllModules.Where(m => m.Id != "home" && IsShown(m)).ToList();
            var def = AllModules.Select(m => m.Id).ToList();
            Func<Module, int> rank = m => { int i = Settings.Order.IndexOf(m.Id); return i >= 0 ? i : 1000 + def.IndexOf(m.Id); };
            return list.OrderBy(m => IsFavorite(m.Id) ? 0 : 1).ThenBy(rank).ToList();
        }

        /// <summary>Change l'ordre, un favori ou la présence dans la barre d'un outil, puis enregistre et refait la barre.</summary>
        public void Arrange(List<string> order, string favId, bool? fav, string barId, bool? inBar)
        {
            if (order != null) Settings.Order = order.ToList();
            if (favId != null && fav.HasValue) { Settings.Favorites.Remove(favId); if (fav.Value) { Settings.Favorites.Add(favId); Settings.OffBar.Remove(favId); } }
            if (barId != null && inBar.HasValue) { Settings.OffBar.Remove(barId); if (!inBar.Value) { Settings.OffBar.Add(barId); Settings.Favorites.Remove(barId); } }
            if (!still) Settings.Save();
            BuildNav();
        }

        /// <summary>Remet l'ordre d'origine, sans favori, tout dans la barre.</summary>
        public void ResetLayout() { Settings.Order.Clear(); Settings.Favorites.Clear(); Settings.OffBar.Clear(); if (!still) Settings.Save(); BuildNav(); }
        public bool IsShown(Module m) { return m.Id == "home" || !Settings.Hidden.Contains(m.Id); }

        public Module Find(string id)
        {
            if (id == settingsModule.Id) return settingsModule;
            return AllModules.FirstOrDefault(m => m.Id == id);
        }

        void BuildNav()
        {
            var host = F<StackPanel>("NavHost");
            host.Children.Clear();
            navs.Clear();
            var bar = BarModules;
            bool favs = bar.Any(m => m.Id != "home" && IsFavorite(m.Id)), favLabel = false, toolLabel = false;
            foreach (var m in bar)
            {
                if (favs && m.Id != "home" && IsFavorite(m.Id) && !favLabel) { host.Children.Add(NavLabel("", "FAVORIS", true)); favLabel = true; }
                if (favs && m.Id != "home" && !IsFavorite(m.Id) && !toolLabel) { host.Children.Add(NavLabel(null, "OUTILS", false)); toolLabel = true; }
                host.Children.Add(NavSlot(m));
            }
            int off = VisibleModules.Count() - bar.Count;
            var custom = new Button { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 10, 0, 6), FontSize = 12, Opacity = 0.8 };
            custom.SetResourceReference(FrameworkElement.StyleProperty, "Link");
            custom.Content = Ui.IconLabel("", off > 0 ? "Personnaliser  ·  " + off + " caché" + (off > 1 ? "s" : "") : "Personnaliser la barre");
            custom.ToolTip = "Choisir les outils de la barre, leur ordre et les favoris";
            custom.Click += (s, e) => { Navigate("home"); var h = AllModules.OfType<HomeModule>().FirstOrDefault(); if (h != null) h.Customize(true); };
            host.Children.Add(custom);
            var bottom = F<StackPanel>("NavBottom");
            bottom.Children.Clear();
            bottom.Children.Add(NavItem(settingsModule));
            if (current != null && navs.ContainsKey(current.Id)) navs[current.Id].IsChecked = true;
        }

        // ---------------------------------------------------------- réorganiser depuis la barre : glisser, clic droit

        const string NavDrag = "mydashboard-barre";
        Point navDown; string navArmed;

        /// <summary>Un outil de la barre, avec un trait jaune (au-dessus ou en dessous) qui montre où il va tomber quand on en glisse un autre.</summary>
        FrameworkElement NavSlot(Module m)
        {
            var rb = NavItem(m);
            var g = new Grid { AllowDrop = true, Background = Brushes.Transparent };
            var gold = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24));
            var lineTop = new Border { Height = 2, CornerRadius = new CornerRadius(1), Background = gold, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, -1, 8, 0), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            var lineBottom = new Border { Height = 2, CornerRadius = new CornerRadius(1), Background = gold, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8, 0, 8, -1), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            g.Children.Add(rb); g.Children.Add(lineTop); g.Children.Add(lineBottom);
            Action clear = () => { lineTop.Visibility = Visibility.Collapsed; lineBottom.Visibility = Visibility.Collapsed; };
            Func<DragEventArgs, bool> below = e => m.Id != "home" && e.GetPosition(g).Y > g.ActualHeight / 2;

            if (m.Id != "home")
            {
                rb.PreviewMouseLeftButtonDown += (s, e) => { navDown = e.GetPosition(this); navArmed = m.Id; };
                rb.PreviewMouseMove += (s, e) =>
                {
                    if (navArmed != m.Id || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
                    var p = e.GetPosition(this);
                    if (Math.Abs(p.Y - navDown.Y) < 6 && Math.Abs(p.X - navDown.X) < 6) return;
                    navArmed = null;
                    rb.Opacity = 0.45;
                    try { DragDrop.DoDragDrop(rb, new DataObject(NavDrag, m.Id), DragDropEffects.Move); }
                    finally { rb.Opacity = 1; }
                };
                rb.ContextMenu = NavMenu(m);
            }
            g.DragOver += (s, e) =>
            {
                if (!e.Data.GetDataPresent(NavDrag)) return;
                e.Effects = DragDropEffects.Move; e.Handled = true;
                bool after = below(e);
                lineTop.Visibility = after ? Visibility.Collapsed : Visibility.Visible;
                lineBottom.Visibility = after ? Visibility.Visible : Visibility.Collapsed;
                if (m.Id == "home") { lineTop.Visibility = Visibility.Collapsed; lineBottom.Visibility = Visibility.Visible; }
            };
            g.DragLeave += (s, e) => clear();
            g.Drop += (s, e) =>
            {
                clear();
                if (!e.Data.GetDataPresent(NavDrag)) return;
                e.Handled = true;
                var id = (string)e.Data.GetData(NavDrag);
                bool after = below(e);
                Dispatcher.BeginInvoke(new Action(() => MoveTool(id, m.Id, after, 0)));
            };
            return g;
        }

        /// <summary>Déplace un outil avant/après un autre (ou d'un cran) ; tomber parmi les favoris le met en favori, et inversement.</summary>
        public void MoveTool(string id, string target, bool after, int step)
        {
            var ids = VisibleModules.Where(x => x.Id != "home").Select(x => x.Id).ToList();
            bool fav = IsFavorite(id);
            if (step != 0)
            {
                var group = ids.Where(x => IsFavorite(x) == fav).ToList();
                int gj = group.IndexOf(id) + step;
                if (gj < 0 || gj >= group.Count) return;
                target = group[gj]; after = step > 0;
            }
            if (target == "home") { if (ids.Count == 0) return; target = ids[0]; after = false; }
            if (target == id || !ids.Contains(target)) return;
            ids.Remove(id);
            int ti = ids.IndexOf(target);
            ids.Insert(after ? ti + 1 : ti, id);
            Arrange(ids, id, IsFavorite(target), null, null);
            RefreshHome();
        }

        void RefreshHome()
        {
            var h = AllModules.OfType<HomeModule>().FirstOrDefault();
            if (h != null && h.Built) h.Refresh();
        }

        ContextMenu NavMenu(Module m)
        {
            var cm = new ContextMenu();
            cm.Opened += (s, e) =>
            {
                cm.Items.Clear();
                bool fav = IsFavorite(m.Id);
                var group = VisibleModules.Where(x => x.Id != "home" && IsFavorite(x.Id) == fav).Select(x => x.Id).ToList();
                int gi = group.IndexOf(m.Id);
                cm.Items.Add(MenuEntry(fav ? "\uE8D9" : "\uE735", fav ? "Enlever des favoris" : "Mettre en favori", true, () => { Arrange(null, m.Id, !fav, null, null); RefreshHome(); }));
                cm.Items.Add(new Separator());
                cm.Items.Add(MenuEntry("\uE70E", "Monter", gi > 0, () => MoveTool(m.Id, null, false, -1)));
                cm.Items.Add(MenuEntry("\uE70D", "Descendre", gi >= 0 && gi < group.Count - 1, () => MoveTool(m.Id, null, false, 1)));
                cm.Items.Add(new Separator());
                cm.Items.Add(MenuEntry("\uE8A0", "Enlever de la barre (reste à l'accueil)", true, () => { Arrange(null, null, null, m.Id, false); RefreshHome(); }));
                cm.Items.Add(MenuEntry("\uE70F", "Personnaliser la barre…", true, () => { Navigate("home"); var h = AllModules.OfType<HomeModule>().FirstOrDefault(); if (h != null) h.Customize(true); }));
            };
            cm.Items.Add(new MenuItem { Header = "…" });
            return cm;
        }

        static MenuItem MenuEntry(string glyph, string text, bool enabled, Action act)
        {
            var mi = new MenuItem { Header = text, IsEnabled = enabled, Opacity = enabled ? 1 : 0.4 };
            var ic = Ui.Icon(glyph, 12); mi.Icon = ic;
            mi.Click += (s, e) => act();
            return mi;
        }

        static FrameworkElement NavLabel(string glyph, string text, bool first)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, first ? 10 : 14, 0, 4) };
            if (glyph != null) { var i = Ui.Icon(glyph, 10); i.Margin = new Thickness(0, 1, 6, 0); i.Foreground = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24)); sp.Children.Add(i); }
            sp.Children.Add(Ui.Text(text, 10.5, FontWeights.SemiBold, "FaintText", new Thickness(0)));
            return sp;
        }

        RadioButton NavItem(Module m)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            // pastille aux couleurs de l'outil : douce au repos, en dégradé quand la page est ouverte
            var chip = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(8), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-4, 0, 0, 0) };
            var ic = Ui.Icon(m.Glyph, 13.5);
            ic.HorizontalAlignment = HorizontalAlignment.Center;
            chip.Child = ic;
            var tint = Skin.Pick(m.Colors);
            var soft = new SolidColorBrush(Ui.Alpha(tint[0], 0x24)); soft.Freeze();
            var glyphSoft = new SolidColorBrush(Ui.Lighten(tint[1], 0.4)); glyphSoft.Freeze();
            var full = Ui.Gradient(tint);
            Action<bool> paint = on =>
            {
                chip.Background = on ? (Brush)full : soft;
                ic.Foreground = on ? (Brush)Brushes.White : glyphSoft;
                chip.Effect = on ? new DropShadowEffect { Color = tint[1], BlurRadius = 14, ShadowDepth = 0, Opacity = 0.6 } : null;
            };
            paint(false);
            g.Children.Add(chip);
            var t = new TextBlock { Text = m.Title, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            if (!m.Ready)
            {
                var soon = Ui.Text("bientôt", 10.5, FontWeights.Normal, "FaintText", new Thickness(6, 1, 0, 0));
                soon.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(soon, 2);
                g.Children.Add(soon);
            }
            var rb = new RadioButton { Content = g, GroupName = "nav" };
            rb.SetResourceReference(FrameworkElement.StyleProperty, "Nav");
            rb.Checked += (s, e) => { paint(true); if (current == null || current.Id != m.Id) Navigate(m.Id); };
            rb.Unchecked += (s, e) => paint(false);
            navs[m.Id] = rb;
            return rb;
        }

        public void Navigate(string id)
        {
            var m = Find(id);
            if (m == null) return;
            var host = F<Grid>("PageHost");
            if (current == m) { m.OnShown(); return; }

            if (current != null)
            {
                current.OnHidden();
                current.View.Visibility = Visibility.Collapsed;
            }
            current = m;
            SetAccent(m.Colors);

            var v = m.View;
            if (v.Parent == null) host.Children.Add(v);
            v.Visibility = Visibility.Visible;
            m.OnShown();
            if (!still)
            {
                if (IsLoaded) Enter(m);
                else { RoutedEventHandler first = null; first = (s, e) => { Loaded -= first; if (current == m) Enter(m); }; Loaded += first; }
            }

            RadioButton rb;
            if (navs.TryGetValue(m.Id, out rb) && rb.IsChecked != true) rb.IsChecked = true;
            if (m != settingsModule) { Settings.LastModule = m.Id; if (!still) Settings.Save(); }
        }

        /// <summary>L'arrivée d'une page. La Régie (streams, blocs vivants) glisse d'un seul morceau.</summary>
        void Enter(Module m)
        {
            if (!IsVisible) return;
            if (m.Id == "regie") Anim.Slide(m.View); else Anim.Arrive(m.View);
        }

        public void SetHidden(string id, bool hidden)
        {
            Settings.Hidden.Remove(id);
            if (hidden)
            {
                Settings.Hidden.Add(id);
                var m = Find(id);
                if (m != null && m.Built) m.OnDisabled();
            }
            else
            {
                var m = Find(id);
                if (m != null) m.OnEnabled();
            }
            Settings.Save();
            BuildNav();
        }

        /// <summary>Change toutes les couleurs d'accent (boutons, interrupteurs, fond…) pour la page affichée.</summary>
        /// <summary>Recopie les couleurs d'accent de la page affichée (fenêtres de dialogue des modules).</summary>
        public void CopyAccentTo(ResourceDictionary d)
        {
            foreach (var k in new[] { "Accent", "Glow", "AccentSolid", "AccentLight", "AccentSoft", "NavSel", "Blob1", "Blob2", "Blob3", "CardLine" })
                if (root.Resources.Contains(k)) d[k] = root.Resources[k];
        }

        /// <summary>Le style vient de changer dans les Réglages : tout se repeint sans relancer.</summary>
        public void Restyle()
        {
            Skin.Apply(Settings);
            Background = new SolidColorBrush(Skin.Now.Bg[0]);
            PaintCaption();
            if (current != null) SetAccent(current.Colors);
            BuildNav();
            var home = AllModules.OfType<HomeModule>().FirstOrDefault();
            if (home != null && home.Built) home.Refresh();
        }

        /// <summary>La barre de titre de Windows prend la couleur du fond (Windows 11 ; ailleurs, rien ne change).</summary>
        void PaintCaption()
        {
            var h = new WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero) return;
            var c = Skin.Now.Bg[0];
            int v = Skin.Now.Id == "" ? -1 : c.R | c.G << 8 | c.B << 16;   // -1 : la couleur de Windows
            try { DwmSetWindowAttribute(h, 35, ref v, 4); } catch { }
        }

        void SetAccent(Color[] c)
        {
            c = Skin.Pick(c);
            var r = root.Resources;
            var line = Skin.PageLine(c);
            if (line != null) r["CardLine"] = line; else r.Remove("CardLine");
            r["Accent"] = Ui.Gradient(c);
            r["Glow"] = c[1];
            r["AccentSolid"] = Frozen(new SolidColorBrush(c[0]));
            r["AccentLight"] = Frozen(new SolidColorBrush(Ui.Lighten(c[1], 0.45)));
            r["AccentSoft"] = Frozen(new SolidColorBrush(Ui.Alpha(c[0], 0x40)));
            var nav = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            nav.GradientStops.Add(new GradientStop(Ui.Alpha(c[0], 0x47), 0));
            nav.GradientStops.Add(new GradientStop(Ui.Alpha(c[2], 0x0A), 1));
            r["NavSel"] = Frozen(nav);
            var halo = Skin.Halos(c); double glow = Skin.Glow;
            r["Blob1"] = Blob(halo[0], (byte)Math.Min(0xB0, 0x40 * glow));
            r["Blob2"] = Blob(halo[2], (byte)Math.Min(0xB0, 0x26 * glow));
            r["Blob3"] = Blob(halo[1], (byte)Math.Min(0xB0, 0x30 * glow));
        }

        static Brush Frozen(Brush b) { b.Freeze(); return b; }
        static Brush Blob(Color c, byte a)
        {
            var b = new RadialGradientBrush();
            b.GradientStops.Add(new GradientStop(Ui.Alpha(c, a), 0));
            b.GradientStops.Add(new GradientStop(Ui.Alpha(c, 0), 1));
            return Frozen(b);
        }

        // =============================================================== fichiers reçus

        /// <summary>Arguments reçus (lancement, ou depuis une 2e instance) : « --open id » et/ou des fichiers.</summary>
        public void HandleArgs(IList<string> args)
        {
            if (args.Contains(RegieApp.RegieModule.ScreenFlag))
            {
                var regie = AllModules.OfType<RegieApp.RegieModule>().FirstOrDefault();
                if (regie != null && IsShown(regie)) regie.OpenOnScreen();
            }
            string open = null;
            var files = new List<string>();
            for (int i = 0; i < args.Count; i++)
            {
                if (args[i] == "--open" && i + 1 < args.Count) open = args[++i];
                else if (args[i] == ResumeFlag && i + 1 < args.Count)
                {
                    foreach (var id in args[++i].Split(','))
                    {
                        var rm = Find(id);
                        if (rm != null && rm != settingsModule && IsShown(rm)) { try { rm.Resume(); } catch { } }
                    }
                }
                else if (!args[i].StartsWith("--")) files.Add(args[i]);
            }
            if (files.Count > 0)
            {
                var target = Find(open ?? "colis");
                if (target == null || !target.Ready || !target.AcceptsFiles)
                {
                    Toast("Aucun outil ne sait encore recevoir ces fichiers", "");
                    return;
                }
                if (!IsShown(target)) { Toast("« " + target.Title + " » est désactivé dans les Réglages", ""); return; }
                Navigate(target.Id);
                target.ReceiveFiles(files);
            }
            else if (open != null)
            {
                var t = Find(open);
                if (t != null && t != settingsModule && !IsShown(t)) { Toast("« " + t.Title + " » est désactivé dans les Réglages", ""); return; }
                Navigate(open);
            }
        }

        Module DropTarget()
        {
            if (current != null && current.Ready && current.AcceptsFiles) return current;
            var colis = Find("colis");
            return colis != null && IsShown(colis) && colis.Ready ? colis : null;
        }

        /// <summary>Ctrl+1…9 (ou Alt, au choix dans les Réglages) : outils de la barre latérale dans l'ordre ; Ctrl+0 : Réglages.</summary>
        SearchPanel searchPanel;
        WelcomePanel welcomePanel;
        public WelcomePanel WelcomePanel { get { return welcomePanel; } }
        /// <summary>Accueil de la première ouverture (aussi depuis la recherche : « Revoir l'accueil »).</summary>
        public void OpenWelcome(int step = 0) { searchPanel.Close(); welcomePanel.Open(step); }

        /// <summary>Ouvre la recherche partout (Ctrl+K, ou le bouton de la barre de gauche).</summary>
        public void OpenSearch(string text = "") { searchPanel.Open(text); }
        public SearchPanel SearchPanel { get { return searchPanel; } }

        void SearchButton()
        {
            var b = new Button { HorizontalContentAlignment = HorizontalAlignment.Stretch, Height = 36, Margin = new Thickness(0, -12, 0, 16), ToolTip = "Trouver un outil, un onglet, un réglage ou une note" };
            b.SetResourceReference(FrameworkElement.StyleProperty, "Ghost");
            var g = new Grid { Width = 178 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = Ui.Icon("\uE721", 13, "FaintText"); ic.Margin = new Thickness(0, 0, 9, 0); ic.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(ic);
            var t = Ui.Text("Rechercher", 12.5, FontWeights.Normal, "SubText", new Thickness(0)); t.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(t, 1); g.Children.Add(t);
            var k = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(5, 0, 5, 1), Background = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Center };
            k.Child = Ui.Text("Ctrl K", 10.5, FontWeights.SemiBold, "FaintText", new Thickness(0));
            Grid.SetColumn(k, 2); g.Children.Add(k);
            b.Content = g;
            b.Click += (s, e) => OpenSearch();
            F<Border>("SearchHost").Child = b;
        }

        void OnShortcut(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.K && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control && !HotkeyBox.AnyListening && !welcomePanel.IsOpen)
            {
                if (searchPanel.IsOpen) searchPanel.Close(); else OpenSearch();
                e.Handled = true; return;
            }
            if (searchPanel.IsOpen || welcomePanel.IsOpen) return;
            if (HotkeyBox.AnyListening || Settings.NavKeys == "off") return;
            var want = Settings.NavKeys == "alt" ? System.Windows.Input.ModifierKeys.Alt : System.Windows.Input.ModifierKeys.Control;
            if ((System.Windows.Input.Keyboard.Modifiers & ~System.Windows.Input.ModifierKeys.Shift) != want) return;
            var k = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
            int n = -1;
            if (k >= System.Windows.Input.Key.D0 && k <= System.Windows.Input.Key.D9) n = k - System.Windows.Input.Key.D0;
            else if (k >= System.Windows.Input.Key.NumPad0 && k <= System.Windows.Input.Key.NumPad9) n = k - System.Windows.Input.Key.NumPad0;
            if (n < 0) return;
            if (n == 0) { Navigate(settingsModule.Id); e.Handled = true; return; }
            var list = BarModules;
            if (n <= list.Count) { Navigate(list[n - 1].Id); e.Handled = true; }
        }

        // =============================================================== zone de notification

        System.Windows.Forms.NotifyIcon tray;
        bool quitting, trayHintShown;

        /// <summary>Icône près de l'horloge quand « fermer = ranger » est activé.</summary>
        public void UpdateTray()
        {
            if (still) return;
            if (!KeepInTray) { DisposeTray(); return; }
            if (tray == null)
            {
                tray = new System.Windows.Forms.NotifyIcon { Text = "MyDashboard" };
                try { tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location); }
                catch { tray.Icon = System.Drawing.SystemIcons.Application; }
                tray.MouseClick += (s, e) => { if (e.Button == System.Windows.Forms.MouseButtons.Left) Dispatcher.BeginInvoke(new Action(BringToFront)); };
                tray.ContextMenuStrip = new System.Windows.Forms.ContextMenuStrip();
                tray.ContextMenuStrip.Opening += (s, e) => FillTrayMenu();
                FillTrayMenu();
            }
            tray.Visible = true;
            UpdateTrayText();
        }

        void UpdateTrayText()
        {
            if (tray == null) return;
            int n = Alerts.Unread;
            try { tray.Text = n > 0 ? "MyDashboard : " + n + " alerte" + (n > 1 ? "s" : "") : "MyDashboard"; } catch { }
        }

        void FillTrayMenu()
        {
            var menu = tray.ContextMenuStrip;
            menu.Items.Clear();
            var open = menu.Items.Add("Ouvrir MyDashboard", null, (s, e) => BringToFront());
            open.Font = new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold);
            int unread = Alerts.Unread;
            menu.Items.Add(unread > 0 ? "Alertes (" + unread + ")" : "Alertes", null, (s, e) => { BringToFront(); Dispatcher.BeginInvoke(new Action(ToggleAlerts), DispatcherPriority.ApplicationIdle); });
            if (VisibleModules.Any(x => x.Id == "notes")) menu.Items.Add("Note rapide" + (NotesApp.NotesModule.HotkeyName.Length > 0 ? " (" + NotesApp.NotesModule.HotkeyName + ")" : ""), null, (s, e) => Dispatcher.BeginInvoke(new Action(NotesApp.QuickNote.ShowIt)));
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            foreach (var m in VisibleModules.Where(x => x.Id != "home" && x.Ready).ToList())
            {
                var id = m.Id;
                menu.Items.Add(m.Title + (m.Built && m.Busy ? "  (en cours)" : ""), null, (s, e) => { BringToFront(); Navigate(id); });
            }
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add("Quitter", null, (s, e) => Quit());
        }

        void DisposeTray()
        {
            if (tray == null) return;
            tray.Visible = false;
            tray.Dispose();
            tray = null;
        }

        /// <summary>Quitte vraiment (menu de l'icône), même si « fermer = ranger » est activé.</summary>
        public void Quit()
        {
            BringToFront();
            quitting = true;
            Close();
            quitting = false;   // fermeture annulée (travail en cours refusé) : la croix range de nouveau
        }

        public void BringToFront()
        {
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate(); Topmost = true; Topmost = false; Focus();
        }

        // =============================================================== mises à jour

        public async void StartUpdateCheck()
        {
            if (!Settings.AutoUpdate) return;
            await System.Threading.Tasks.Task.Delay(4000);
            var v = await Updater.CheckAndInstallAsync();
            if (v != null) OnUpdated(v);
        }

        public void OnUpdated(string version)
        {
            UpdatedTo = version;
            F<TextBlock>("UpdateText").Text = "Version " + version + " prête";
            F<UIElement>("UpdateBanner").Visibility = Visibility.Visible;
        }

        public const string ResumeFlag = "--reprendre";

        /// <summary>Ce qui empêche de relancer sans demander : les modules occupés dont le travail ne reprend pas tout seul.</summary>
        public static List<Module> RestartBlockers(IEnumerable<Module> busy) { return busy.Where(m => !m.ResumesAfterRestart).ToList(); }

        /// <summary>Arguments de la relance : les modules occupés qui reprennent tout seuls sont nommés pour être relancés en fond.</summary>
        public static string RestartArgs(IEnumerable<Module> busy)
        {
            var ids = busy.Where(m => m.ResumesAfterRestart).Select(m => m.Id).ToList();
            return "--after-update" + (ids.Count > 0 ? " " + ResumeFlag + " " + string.Join(",", ids) : "");
        }

        void Restart()
        {
            var busy = AllModules.Where(m => m.Built && m.Busy).ToList();
            var blockers = RestartBlockers(busy);
            if (blockers.Count > 0)
            {
                // un suivi de partie reprend après la relance ; une compression, un envoi ou une installation serait perdu : on demande
                var r = MessageBox.Show(this, string.Join("\n", blockers.Select(m => m.BusyText)) + "\n\nTout arrêter et relancer pour la mise à jour ?",
                    "MyDashboard", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (r != MessageBoxResult.Yes) return;
            }
            string args = RestartArgs(busy);
            try { Process.Start(Updater.ExePath, args); } catch { return; }   // la nouvelle instance attend que celle-ci se ferme
            foreach (var m in busy) { try { m.Cancel(); } catch { } }
            quitting = true; forceClose = true;
            Application.Current.Shutdown();
        }

        /// <summary>Relance MyDashboard depuis un autre exe (Formatage : copie sur C:) et ferme celui-ci.</summary>
        public bool RelaunchFrom(string exe, string args)
        {
            if (AllModules.Any(m => m.Built && m.Busy)) { Toast("Attends la fin du travail en cours", ""); return false; }
            try { Process.Start(exe, "--after-update " + args); } catch { return false; }
            quitting = true;
            Application.Current.Shutdown();
            return true;
        }

        // =============================================================== divers

        public void Toast(string text, string glyph)
        {
            F<TextBlock>("ToastText").Text = text;
            F<TextBlock>("ToastGlyph").Text = glyph ?? "";
            Anim.Toast(F<Border>("Toast"), true);
            toastTimer.Stop(); toastTimer.Start();
        }

        /// <summary>
        /// Alerte qui doit se voir même si MyDashboard est réduit ou rangé près de l'horloge :
        /// bulle Windows (si l'icône de la zone de notification existe) + message dans la fenêtre. click : ouvre la bonne page.
        /// </summary>
        public void Notify(string title, string text, string moduleId)
        {
            if (still) return;
            Alerts.Add(title, text, moduleId);
            Toast(title + (string.IsNullOrEmpty(text) ? "" : " : " + text), "");
            bool visible = IsVisible && WindowState != WindowState.Minimized && IsActive;
            if (visible) return;
            if (tray != null)
            {
                try
                {
                    System.EventHandler h = null;
                    h = (s, e) => { tray.BalloonTipClicked -= h; Dispatcher.BeginInvoke(new Action(() => { BringToFront(); if (moduleId != null) Navigate(moduleId); })); };
                    tray.BalloonTipClicked += h;
                    tray.ShowBalloonTip(8000, title, string.IsNullOrEmpty(text) ? " " : text, System.Windows.Forms.ToolTipIcon.Info);
                }
                catch { }
            }
            else
            {
                // pas d'icône près de l'horloge : on fait clignoter MyDashboard dans la barre des tâches
                try { var fi = new FLASHWINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(FLASHWINFO)), hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle, dwFlags = 3 | 12, uCount = 5 }; FlashWindowEx(ref fi); } catch { }
            }
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct FLASHWINFO { public uint cbSize; public IntPtr hwnd; public uint dwFlags; public uint uCount; public uint dwTimeout; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool FlashWindowEx(ref FLASHWINFO fi);

        bool forceClose;

        /// <summary>MyDashboard tourne avec les droits administrateur ?</summary>
        public static bool IsAdmin
        {
            get { try { return new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator); } catch { return false; } }
        }

        /// <summary>Relance MyDashboard en administrateur, rouvert sur « openId ». Faux si Scotty a dit non (ici ou dans la fenêtre de Windows).</summary>
        public bool RestartAsAdmin(string openId, string extraArgs = null, string ignoreBusy = null)
        {
            if (IsAdmin) return false;
            var busy = AllModules.Where(m => m.Built && m.Busy && m.Id != ignoreBusy).ToList();
            if (busy.Count > 0)
            {
                var r = MessageBox.Show(this, string.Join("\n", busy.Select(m => m.BusyText)) + "\n\nMyDashboard va se relancer en administrateur : tout arrêter ?",
                    "MyDashboard", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (r != MessageBoxResult.Yes) return false;
            }
            try
            {
                Process.Start(new ProcessStartInfo(Updater.ExePath) { UseShellExecute = true, Verb = "runas",
                    Arguments = "--elevated" + (string.IsNullOrEmpty(openId) ? "" : " --open " + openId) + (string.IsNullOrEmpty(extraArgs) ? "" : " " + extraArgs) });
            }
            catch (Win32Exception) { return false; }   // fenêtre de Windows refusée : on reste en mode normal
            foreach (var m in AllModules.Where(x => x.Built)) { try { m.Cancel(); } catch { } }
            ForceClose();
            return true;
        }

        /// <summary>Bouton « Relancer en administrateur » à poser là où les droits manquent (rien si on les a déjà).</summary>
        public static FrameworkElement AdminButton(string openId, string label = "Relancer en administrateur")
        {
            if (IsAdmin) return new Border();
            var b = Ui.Button("Ghost", Ui.IconLabel("", label), () => { if (Current != null) Current.RestartAsAdmin(openId); });
            b.ToolTip = "Windows va demander ton accord. MyDashboard se rouvre ici, avec les droits administrateur.";
            b.HorizontalAlignment = HorizontalAlignment.Left;
            return b;
        }

        /// <summary>Ferme sans redemander (travaux déjà arrêtés : relance en administrateur…).</summary>
        public void ForceClose()
        {
            forceClose = true;
            Close();
        }

        void OnClosing(object sender, CancelEventArgs e)
        {
            SaveBounds();
            // la croix range MyDashboard près de l'horloge : Régie, Surveille Rust, la relève des mails… continuent
            if (KeepInTray && !quitting && !forceClose && !still)
            {
                e.Cancel = true;
                UpdateTray();
                Hide();
                if (!trayHintShown && tray != null)
                {
                    trayHintShown = true;
                    try { tray.ShowBalloonTip(3000, "MyDashboard continue en fond", "Clique sur l'icône pour le rouvrir, clic droit puis « Quitter » pour le fermer.", System.Windows.Forms.ToolTipIcon.None); } catch { }
                }
                return;
            }
            var busy = AllModules.Where(m => m.Built && m.Busy).ToList();
            if (busy.Count > 0 && !forceClose)
            {
                var r = MessageBox.Show(this, string.Join("\n", busy.Select(m => m.BusyText)) + "\n\nTout arrêter et fermer ?",
                    "MyDashboard", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (r != MessageBoxResult.Yes) { e.Cancel = true; return; }
                foreach (var m in busy) m.Cancel();
            }
        }

        bool discardSettings;

        /// <summary>Réglages remplacés sur le disque (restauration après formatage) : redémarre sans réécrire ceux d'avant.</summary>
        public void RestartFresh()
        {
            discardSettings = true;
            foreach (var m in AllModules.Where(x => x.Built && x.Busy)) m.Cancel();
            try { Process.Start(Updater.ExePath, "--after-update"); } catch { discardSettings = false; return; }
            quitting = true;
            Application.Current.Shutdown();
        }

        void SaveBounds()
        {
            if (still || discardSettings) return;
            if (IsVisible) Settings.Maximized = WindowState == WindowState.Maximized;
            var b = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            if (!b.IsEmpty && b.Width > 0 && !double.IsNaN(b.Left))
            {
                Settings.Width = b.Width; Settings.Height = b.Height;
                Settings.Left = b.Left; Settings.Top = b.Top; Settings.HasPos = true;
            }
            Settings.Save();
        }

        /// <summary>Rendu de la page dans une image, sans jamais afficher de fenêtre (vérifications).</summary>
        public void RenderTo(string path, int w, int h)
        {
            Content = null;
            root.Measure(new Size(w, h));
            root.Arrange(new Rect(0, 0, w, h));
            root.UpdateLayout();
            var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(root);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
            using (var fs = System.IO.File.Create(path)) enc.Save(fs);
        }
    }
}
