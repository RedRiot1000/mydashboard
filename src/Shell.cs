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

            BuildNav();
            var start = AllModules.FirstOrDefault(m => m.Id == Settings.LastModule && IsShown(m));
            // juste après une mise à jour : on ouvre l'accueil, qui montre les nouveautés
            if (Changelog.Unseen(Settings).Count > 0) start = null;
            Navigate(start != null ? start.Id : "home");
        }

        // =============================================================== navigation

        public IEnumerable<Module> VisibleModules { get { return AllModules.Where(IsShown); } }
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
            foreach (var m in VisibleModules) host.Children.Add(NavItem(m));
            var bottom = F<StackPanel>("NavBottom");
            bottom.Children.Clear();
            bottom.Children.Add(NavItem(settingsModule));
            if (current != null && navs.ContainsKey(current.Id)) navs[current.Id].IsChecked = true;
        }

        RadioButton NavItem(Module m)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = Ui.Icon(m.Glyph, 15);
            g.Children.Add(ic);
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
            rb.Checked += (s, e) => { if (current == null || current.Id != m.Id) Navigate(m.Id); };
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
                Navigate(target.Id);
                target.ReceiveFiles(files);
            }
            else if (open != null) Navigate(open);
        }

        public void BringToFront()
        {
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
            var busy = AllModules.Where(m => m.Built && m.Busy).ToList();
            if (busy.Count > 0 && !forceClose)
            {
                var r = MessageBox.Show(this, string.Join("\n", busy.Select(m => m.BusyText)) + "\n\nTout arrêter et fermer ?",
                    "MyDashboard", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (r != MessageBoxResult.Yes) { e.Cancel = true; return; }
                foreach (var m in busy) m.Cancel();
            }
            Settings.Maximized = WindowState == WindowState.Maximized;
            if (WindowState == WindowState.Normal) { Settings.Width = Width; Settings.Height = Height; }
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
