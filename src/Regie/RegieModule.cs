using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace MyDashboard.RegieApp
{
    /// <summary>
    /// Régie : tableau de bord pour l'écran 2 (volume par appli, vocal Discord, streams rangés).
    /// Visible dans la page, ou en plein écran sur l'écran choisi (bouton « Mettre sur l'écran 2 »).
    /// </summary>
    public class RegieModule : Module
    {
        /// <summary>Lancement avec Windows : Régie sur son écran, MyDashboard réduit.</summary>
        public const string ScreenFlag = "--regie-ecran";

        RegiePage page;
        /// <summary>La Régie est affichée sur son écran (fenêtre à part).</summary>
        public bool OnScreen { get { return page != null && page.OnScreen; } }

        public override string Id { get { return "regie"; } }
        public override string Title { get { return "Régie"; } }
        public override string Blurb { get { return "Volume par appli, vocal Discord et streams rangés, sur ton 2e écran."; } }
        public override string Glyph { get { return ""; } }
        public override HomeStatus GetHomeStatus()
        {
            if (page == null) return new HomeStatus("En veille", HomeStatus.Tone.Neutral);
            return page.OnScreen ? new HomeStatus("Sur l'écran 2", HomeStatus.Tone.Live) : new HomeStatus("Prête", HomeStatus.Tone.Good);
        }
        public override Color[] Colors { get { return new[] { Modules.C("#4752C4"), Modules.C("#5865F2"), Modules.C("#7C85FF") }; } }

        protected override FrameworkElement Build()
        {
            page = new RegiePage(Shell.Current.Still);
            return page;
        }

        public override void OnShown() { page.Shown(); if (!Shell.Current.Still) RegieKeys.Apply(); }
        public override void OnDisabled() { page.Disable(); RegieKeys.RemoveAll(); }

        /// <summary>Raccourci clavier de la Régie : la page est construite et démarrée au besoin.</summary>
        public void RunKey(int i)
        {
            var v = View;
            page.RunKey(i);
        }
        public override void SelectTab(int i) { page.ShowState(i); }

        /// <summary>Met Régie sur son écran (lancement avec Windows, ou réouverture si elle y était).</summary>
        public void OpenOnScreen()
        {
            var v = View;   // construit la page si besoin
            page.OpenOnScreen();
        }

        /// <summary>Au démarrage de MyDashboard : Régie revient sur l'écran 2 si elle y était, ou si on est lancé avec Windows.</summary>
        public static void AtStartup(Shell shell, bool flag, bool boot = false)
        {
            var m = shell.VisibleModules.OfType<RegieModule>().FirstOrDefault();
            if (m == null || shell.Still) return;
            RegieKeys.Apply();
            WatchAlarms(shell, m);
            if (OpenAtStartup(flag, boot, Config.Load())) m.OpenOnScreen();
        }

        /// <summary>Tant que la Régie n'a pas été ouverte, elle ne tourne pas : ses alarmes sont surveillées d'ici, sans lancer le reste.</summary>
        static void WatchAlarms(Shell shell, RegieModule m)
        {
            string path = System.IO.Path.Combine(Config.Dir, "config.json");
            Config c = null;
            DateTime read = DateTime.MinValue;
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            timer.Tick += (s, e) =>
            {
                if (m.page != null) { timer.Stop(); return; }   // ouverte : c'est le tableau qui s'en charge
                try
                {
                    if (!shell.VisibleModules.Contains(m) || !System.IO.File.Exists(path)) return;
                    var at = System.IO.File.GetLastWriteTimeUtc(path);
                    if (c == null || at != read) { c = Config.Load(); read = at; }
                    if (RegieBoard.NeedsBackground(c)) { var v = m.View; m.page.RunInBackground(); return; }   // ses automatismes ont besoin d'elle, même jamais affichée
                    var due = Alarms.Check(c, DateTime.Now, false);
                    if (due.Count == 0) return;
                    c.Save();
                    RegieBoard.PlaySound(c.TimerSound);
                    foreach (var d in due) shell.Notify(d.Name, "Il est " + DateTime.Now.ToString("HH:mm") + ".", "regie");
                }
                catch { }
            };
            timer.Start();
        }

        /// <summary>La Régie va-t-elle sur l'écran 2 au lancement ? Au démarrage du PC (« flag », ou « boot » = en fond) : seulement si c'est coché
        /// dans ses réglages. MyDashboard ouvert à la main : si elle y était à la fermeture.</summary>
        public static bool OpenAtStartup(bool flag, bool boot, Config c)
        {
            return flag || boot ? c.AutoStart : c.OnScreen;
        }
    }

    /// <summary>La page : le tableau, ou un encart quand il est sur l'écran 2 ; verrou si l'ancienne Régie tourne.</summary>
    public class RegiePage : Grid
    {
        readonly bool still;
        readonly Config config;
        readonly RegieBoard board;
        readonly Grid placeholder, locked;
        RegieScreen screen;
        Mutex lockMutex;
        bool running;

        public RegiePage(bool still)
        {
            this.still = still;
            config = still ? new Config() : Config.Load();
            board = new RegieBoard(config, still);
            board.ToggleScreen += () => { if (screen == null) OpenOnScreen(); else ReturnToPage(); };
            board.MinimizeRequested += () => { if (screen != null) screen.WindowState = WindowState.Minimized; };
            board.ScreenChanged += () => { if (screen != null) { screen.PlaceOnScreen(); screen.ApplyFocusMode(); } };
            Children.Add(board);

            placeholder = BuildPlaceholder();
            placeholder.Visibility = Visibility.Collapsed;
            Children.Add(placeholder);

            locked = BuildLocked();
            locked.Visibility = Visibility.Collapsed;
            Children.Add(locked);

            // MyDashboard se ferme : on arrête tout en gardant « sur l'écran 2 » pour la prochaine fois
            if (!still) Shell.Current.Closing += (s, e) => { if (!e.Cancel) Shutdown(); };
        }

        public void Shown() { EnsureRunning(); }
        public void RunKey(int i) { if (EnsureRunning()) board.RunKey(i); }
        public bool OnScreen { get { return screen != null; } }

        /// <summary>Démarre Discord, le volume… sauf si l'ancienne Régie est ouverte (elle ferait tout en double).</summary>
        bool EnsureRunning()
        {
            if (still || running) return running;
            if (!TakeLock())
            {
                locked.Visibility = Visibility.Visible;
                return false;
            }
            locked.Visibility = Visibility.Collapsed;
            running = true;
            board.Start();
            if (config.AutoStart) config.ApplyAutoStart();   // remet le lancement avec Windows s'il était coupé par une désactivation
            return true;
        }

        bool TakeLock()
        {
            try
            {
                bool first;
                var m = new Mutex(true, "Regie.SingleInstance.v1", out first);
                if (!first) { m.Dispose(); return false; }
                lockMutex = m;   // gardé : l'ancienne Régie (lancée avec Windows) se ferme d'elle-même
                return true;
            }
            catch { return false; }
        }

        public void OpenOnScreen()
        {
            if (still || screen != null) return;
            if (!EnsureRunning()) { Shell.Current.Navigate("regie"); return; }
            if (Screens.PickOrNull(config.Screen) == null)
            {
                Shell.Current.Toast("Un seul écran branché : Régie reste dans MyDashboard", "\uE7F4");
                return;
            }
            Children.Remove(board);
            screen = new RegieScreen(board, config);
            screen.Closed += (s, e) => { if (screen != null) ReturnToPage(); };
            screen.ScreenLost += () =>
            {
                ReturnToPage(true);   // garde « sur l'écran 2 » : elle y retournera au prochain lancement
                Shell.Current.Toast("Écran 2 débranché : Régie revient dans MyDashboard", "\uE7F4");
            };
            board.SetOnScreen(true);
            placeholder.Visibility = Visibility.Visible;
            screen.Show();
            SaveOnScreen(true);
        }

        public void ReturnToPage() { ReturnToPage(false); }

        void ReturnToPage(bool keepFlag)
        {
            if (screen == null) return;
            var w = screen;
            screen = null;
            w.Content = null;
            try { w.Close(); } catch { }
            board.SetOnScreen(false);
            Children.Insert(0, board);
            placeholder.Visibility = Visibility.Collapsed;
            if (!keepFlag) SaveOnScreen(false);
        }

        public void RunInBackground() { EnsureRunning(); }

        void SaveOnScreen(bool on)
        {
            if (still) return;
            config.OnScreen = on;
            try { config.Save(); } catch { }
        }

        /// <summary>Page désactivée : Régie quitte l'écran 2 et s'arrête (Discord, volume, lives).</summary>
        public void Disable()
        {
            ReturnToPage();
            board.Stop();
            running = false;
            // plus de lancement avec Windows tant que la page est désactivée (le choix est gardé pour la réactivation)
            if (!still && config.AutoStart) { config.AutoStart = false; config.ApplyAutoStart(); config.AutoStart = true; }
            if (lockMutex != null) { try { lockMutex.ReleaseMutex(); } catch { } lockMutex.Dispose(); lockMutex = null; }
        }

        /// <summary>Fermeture de MyDashboard : on garde « sur l'écran 2 » pour la prochaine fois.</summary>
        public void Shutdown()
        {
            board.Stop();
            if (screen != null) { var w = screen; screen = null; w.Content = null; try { w.Close(); } catch { } }
        }

        /// <summary>Rendus de vérification : 0 = tableau, 1 = sur l'écran 2, 2 = verrou, 3 = réglages, 4 et 5 = éditeur, 6 à 8 = petits widgets.</summary>
        public void ShowState(int i)
        {
            placeholder.Visibility = i == 1 ? Visibility.Visible : Visibility.Collapsed;
            board.Visibility = i == 0 || (i >= 3 && i <= 99) ? Visibility.Visible : Visibility.Collapsed;
            if (i >= 6 && i <= 37) board.DemoWidgetLayout(i - 6);                 // petits widgets : tableau, éditeur, réglages d'un bouton
            if (i >= 38 && i <= 99) board.DemoSmart(i);
            if (i == 3) board.OpenSettings();
            if (i == 20) board.OpenSettingsTab("Discord");
            if ((i == 4 || i == 5) && !board.Editing) board.ToggleEdit();   // démo du mode « Organiser »
            if (i == 5) board.OpenBlockOptions(Blocks.Partie);               // … et de « Personnaliser » un bloc
            locked.Visibility = i == 2 ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---------------------------------------------------------------- encarts

        Grid BuildPlaceholder()
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 460 };
            var tile = MyDashboard.Ui.GlyphTile("", 88, 34, 26, null);
            tile.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(tile);
            sp.Children.Add(MyDashboard.Ui.Text("Régie est sur ton 2e écran", 22, FontWeights.Bold, "Text", new Thickness(0, 22, 0, 6), TextAlignment.Center));
            var sub = MyDashboard.Ui.Text("Elle y reste tant que MyDashboard est ouvert, et y revient au prochain lancement.", 13.5, FontWeights.Normal, "SubText", new Thickness(0, 0, 0, 20), TextAlignment.Center);
            sub.TextWrapping = TextWrapping.Wrap;
            sp.Children.Add(sub);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var back = MyDashboard.Ui.Button("Primary", MyDashboard.Ui.IconLabel("", "Revenir dans MyDashboard"), ReturnToPage);
            back.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(back);
            row.Children.Add(MyDashboard.Ui.Button("Ghost", MyDashboard.Ui.IconLabel("", "Montrer l'écran 2"), () =>
            {
                if (screen == null) return;
                if (screen.WindowState == WindowState.Minimized) screen.WindowState = WindowState.Normal;
                screen.Activate();
            }));
            sp.Children.Add(row);
            return new Grid { Background = Brushes.Transparent, Children = { sp } };
        }

        Grid BuildLocked()
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 480 };
            var tile = MyDashboard.Ui.GlyphTile("", 88, 34, 26, null);
            tile.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(tile);
            sp.Children.Add(MyDashboard.Ui.Text("L'ancienne Régie est ouverte", 22, FontWeights.Bold, "Text", new Thickness(0, 22, 0, 6), TextAlignment.Center));
            var sub = MyDashboard.Ui.Text("Les deux ne peuvent pas tourner en même temps (elles rangeraient les streams en double). Ferme-la, puis réessaie.", 13.5, FontWeights.Normal, "SubText", new Thickness(0, 0, 0, 20), TextAlignment.Center);
            sub.TextWrapping = TextWrapping.Wrap;
            sp.Children.Add(sub);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var close = MyDashboard.Ui.Button("Primary", MyDashboard.Ui.IconLabel("", "Fermer l'ancienne Régie"), CloseOldRegie);
            close.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(close);
            row.Children.Add(MyDashboard.Ui.Button("Ghost", MyDashboard.Ui.IconLabel("", "Réessayer"), () => EnsureRunning()));
            sp.Children.Add(row);
            var g = new Grid { Children = { sp } };
            g.Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x0C, 0x0F, 0x1A));
            return g;
        }

        async void CloseOldRegie()
        {
            foreach (var p in Process.GetProcessesByName("Regie"))
            {
                try { if (!p.CloseMainWindow()) p.Kill(); } catch { }
            }
            await System.Threading.Tasks.Task.Delay(1500);
            foreach (var p in Process.GetProcessesByName("Regie")) { try { p.Kill(); } catch { } }
            await System.Threading.Tasks.Task.Delay(500);
            if (EnsureRunning()) Shell.Current.Toast("Régie tourne maintenant dans MyDashboard", "");
        }
    }

    /// <summary>Fenêtre sans bord qui occupe l'écran choisi et accueille le tableau.</summary>
    public class RegieScreen : Window
    {
        readonly RegieBoard board;
        readonly Config config;

        public RegieScreen(RegieBoard board, Config config)
        {
            this.board = board; this.config = config;
            Title = "Régie";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Background = Ui.Bg;
            FontFamily = Ui.Font;
            ShowActivated = false;
            Width = 1600; Height = 900;
            try { Icon = Application.Current.MainWindow.Icon; } catch { }
            Content = board;
            SourceInitialized += (s, e) => { PlaceOnScreen(); ApplyFocusMode(); };
            // Un clic ne prend pas la main au jeu ; seuls les champs de texte la demandent, le temps d'écrire
            Action wanted = TakeKeyboard;
            board.KeyboardWanted += wanted;
            Closed += (s, e) => board.KeyboardWanted -= wanted;
            PreviewMouseDown += (s, e) => { if (NoFocusOn && IsTextField(e.OriginalSource as DependencyObject)) TakeKeyboard(); };
            Deactivated += (s, e) => ApplyFocusMode();
            EventHandler moved = (s, e) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (Screens.PickOrNull(config.Screen) == null) { var h = ScreenLost; if (h != null) h(); }
                else PlaceOnScreen();
            }));
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += moved;
            Closed += (s, e) => Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= moved;
            Activated += (s, e) => Dispatcher.BeginInvoke(new Action(board.BringStreamsToTop));
        }

        public event Action ScreenLost;

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int index, int value);
        const int GwlExStyle = -20, WsExNoActivate = 0x08000000, WsExAppWindow = 0x00040000;

        void SetNoActivate(bool on)
        {
            var h = new WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero) return;
            int ex = GetWindowLong(h, GwlExStyle);
            // AppWindow : la fenêtre garde son bouton dans la barre des tâches (sinon, réduite, on ne la retrouverait plus)
            int want = (on ? ex | WsExNoActivate : ex & ~WsExNoActivate) | WsExAppWindow;
            if (want != ex) SetWindowLong(h, GwlExStyle, want);
            // filet de sécurité : si Windows n'a pas pris le réglage, on revient au mode d'avant (la fenêtre prend la main)
            if (on && (GetWindowLong(h, GwlExStyle) & WsExNoActivate) == 0) noFocusFailed = true;
        }

        bool noFocusFailed;
        bool NoFocusOn { get { return config.NoFocus && !noFocusFailed; } }

        /// <summary>Remet le mode choisi dans les réglages (sauf pendant qu'on écrit dans la fenêtre).</summary>
        public void ApplyFocusMode() { if (!IsActive || !NoFocusOn) SetNoActivate(NoFocusOn); }

        void TakeKeyboard()
        {
            SetNoActivate(false);
            try { Activate(); } catch { }
        }

        static bool IsTextField(DependencyObject d)
        {
            for (int i = 0; d != null && i < 40; i++)
            {
                if (d is System.Windows.Controls.Primitives.TextBoxBase || d is PasswordBox) return true;
                var parent = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : null;
                d = parent ?? LogicalTreeHelper.GetParent(d);
            }
            return false;
        }

        public void PlaceOnScreen()
        {
            var h = new WindowInteropHelper(this).Handle;
            var s = Screens.PickOrNull(config.Screen);
            if (h != IntPtr.Zero && s != null) Screens.Place(h, s);
        }
    }
}
