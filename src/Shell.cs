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
            // nouveaux modules : ceux marqués « masqué par défaut » arrivent désactivés (à activer dans Réglages)
            bool changed = false;
            foreach (var m in AllModules)
            {
                if (Settings.Known.Contains(m.Id)) continue;
                Settings.Known.Add(m.Id);
                if (m.HiddenByDefault && !Settings.Hidden.Contains(m.Id)) Settings.Hidden.Add(m.Id);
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
            Background = new SolidColorBrush(Color.FromRgb(12, 15, 26));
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
            };
            toastTimer.Tick += (s, e) => { toastTimer.Stop(); Fade(F<Border>("Toast"), 0); };
            F<Button>("BtnRestart").Click += (s, e) => Restart();
            Closing += OnClosing;
            Closed += (s, e) => DisposeTray();
            PreviewKeyDown += OnShortcut;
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
            F<TextBlock>("VersionText").Text = "MyDashboard " + AppInfo.Version;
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
        }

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
        bool IsShown(Module m) { return m.Id == "home" || !Settings.Hidden.Contains(m.Id); }

        Module Find(string id)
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
            var soft = new SolidColorBrush(Ui.Alpha(m.Colors[0], 0x24)); soft.Freeze();
            var glyphSoft = new SolidColorBrush(Ui.Lighten(m.Colors[1], 0.4)); glyphSoft.Freeze();
            var full = Ui.Gradient(m.Colors);
            Action<bool> paint = on =>
            {
                chip.Background = on ? (Brush)full : soft;
                ic.Foreground = on ? (Brush)Brushes.White : glyphSoft;
                chip.Effect = on ? new DropShadowEffect { Color = m.Colors[1], BlurRadius = 14, ShadowDepth = 0, Opacity = 0.6 } : null;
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
                var tt = new TranslateTransform(0, 14);
                v.RenderTransform = tt;
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
                v.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
            }

            RadioButton rb;
            if (navs.TryGetValue(m.Id, out rb) && rb.IsChecked != true) rb.IsChecked = true;
            if (m != settingsModule) { Settings.LastModule = m.Id; if (!still) Settings.Save(); }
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
            foreach (var k in new[] { "Accent", "Glow", "AccentSolid", "AccentLight", "AccentSoft", "NavSel", "Blob1", "Blob2", "Blob3" })
                if (root.Resources.Contains(k)) d[k] = root.Resources[k];
        }

        void SetAccent(Color[] c)
        {
            var r = root.Resources;
            r["Accent"] = Ui.Gradient(c);
            r["Glow"] = c[1];
            r["AccentSolid"] = Frozen(new SolidColorBrush(c[0]));
            r["AccentLight"] = Frozen(new SolidColorBrush(Ui.Lighten(c[1], 0.45)));
            r["AccentSoft"] = Frozen(new SolidColorBrush(Ui.Alpha(c[0], 0x40)));
            var nav = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            nav.GradientStops.Add(new GradientStop(Ui.Alpha(c[0], 0x47), 0));
            nav.GradientStops.Add(new GradientStop(Ui.Alpha(c[2], 0x0A), 1));
            r["NavSel"] = Frozen(nav);
            r["Blob1"] = Blob(c[0], 0x40);
            r["Blob2"] = Blob(c[2], 0x26);
            r["Blob3"] = Blob(c[1], 0x30);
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

        /// <summary>Ctrl+1…9 : outils de la barre latérale dans l'ordre ; Ctrl+0 : Réglages.</summary>
        void OnShortcut(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if ((System.Windows.Input.Keyboard.Modifiers & ~System.Windows.Input.ModifierKeys.Shift) != System.Windows.Input.ModifierKeys.Control) return;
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
            if (!Settings.CloseToTray) { DisposeTray(); return; }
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
        }

        void FillTrayMenu()
        {
            var menu = tray.ContextMenuStrip;
            menu.Items.Clear();
            var open = menu.Items.Add("Ouvrir MyDashboard", null, (s, e) => BringToFront());
            open.Font = new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold);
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

        void Restart()
        {
            if (AllModules.Any(m => m.Built && m.Busy))
            {
                Toast("Attends la fin du travail en cours", "");
                return;
            }
            try { Process.Start(Updater.ExePath, "--after-update"); } catch { return; }
            quitting = true;
            Application.Current.Shutdown();
        }

        // =============================================================== divers

        public void Toast(string text, string glyph)
        {
            F<TextBlock>("ToastText").Text = text;
            F<TextBlock>("ToastGlyph").Text = glyph ?? "";
            Fade(F<Border>("Toast"), 1);
            toastTimer.Stop(); toastTimer.Start();
        }

        /// <summary>
        /// Alerte qui doit se voir même si MyDashboard est réduit ou rangé près de l'horloge :
        /// bulle Windows (si l'icône de la zone de notification existe) + message dans la fenêtre. click : ouvre la bonne page.
        /// </summary>
        public void Notify(string title, string text, string moduleId)
        {
            if (still) return;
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

        static void Fade(UIElement e, double to)
        {
            e.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(to > 0 ? 160 : 260)));
        }

        bool forceClose;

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
            if (Settings.CloseToTray && !quitting && !forceClose && !still)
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

        void SaveBounds()
        {
            if (still) return;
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
