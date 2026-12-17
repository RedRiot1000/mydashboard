using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace MyDashboard.RegieApp
{
    /// <summary>
    /// Le tableau de Régie (vocal Discord, streams, volume). Il vit soit dans la page de MyDashboard,
    /// soit dans sa propre fenêtre plein écran sur l'écran choisi (RegieScreen).
    /// </summary>
    public partial class RegieBoard : Grid
    {
        readonly Config config;
        readonly bool still;
        readonly AudioMixer mixer = new AudioMixer();
        DiscordRpc discord;
        bool started, onScreen;

        /// <summary>Clic sur « Écran 2 » / « Revenir dans MyDashboard ».</summary>
        public event Action ToggleScreen;
        /// <summary>Réduire (fenêtre de l'écran 2).</summary>
        public event Action MinimizeRequested;
        /// <summary>Écran choisi changé dans les réglages.</summary>
        public event Action ScreenChanged;

        // en-tête
        TextBlock clock, statusText, screenLabel, screenGlyph;
        Ellipse statusDot;
        Border minimizeButton;
        Grid body;
        // vocal
        TextBlock channelName;
        StackPanel memberList;
        Border setupCard;
        readonly Dictionary<string, MemberRow> members = new Dictionary<string, MemberRow>();
        // streams
        StackPanel liveList;
        TextBlock streamsEmpty, streamsTitle, streamsHint;
        Grid streamArea;
        readonly StreamTiler tiler = new StreamTiler();
        readonly StreamMirror mirror = new StreamMirror();
        volatile bool streamsShown;   // le bloc Streams est sur le tableau (lu aussi par le fil qui surveille Discord)
        bool mirrorRefused;   // Windows a refusé la copie : on revient à la fenêtre collée
        DiscordWatcher watcher;
        readonly HashSet<string> liveUsers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // volume
        TextBlock deviceName, masterPct;
        VolumeBar masterBar;
        Border masterIcon;
        StackPanel appList;
        readonly Dictionary<string, AppRow> apps = new Dictionary<string, AppRow>(StringComparer.OrdinalIgnoreCase);
        // superpositions
        StackPanel toasts;
        Grid overlay;
        readonly List<DispatcherTimer> timers = new List<DispatcherTimer>();

        class MemberRow { public VoiceMember Data; public Grid Row; public Ellipse Ring; public StackPanel Badges; public TextBlock Name; public FrameworkElement Box, Extra; public VolumeBar Vol; public TextBlock VolPct, Cut; public bool LocalMute; }
        class AppRow { public AppAudio Data; public Grid Row; public VolumeBar Bar; public TextBlock Pct; public FrameworkElement Icon; public TextBlock MuteMark; }

        public RegieBoard(Config config, bool still)
        {
            this.config = config; this.still = still;
            Ui.Calm = config.Motion == "0";
            if (config.Presets == null) config.Presets = new List<VolPreset>();
            if (config.UserVolumes == null) config.UserVolumes = new Dictionary<string, int>();
            if (config.GamePaths == null) config.GamePaths = new Dictionary<string, string>();
            if (config.Hushed == null) config.Hushed = new Dictionary<string, int>();
            if (config.PartsOff == null) config.PartsOff = new List<string>();
            if (config.LayoutPresets == null) config.LayoutPresets = new List<LayoutPreset>();
            Color known;
            config.LastColors = (config.LastColors ?? new List<string>()).Where(x => Look.Hex(x, out known)).Distinct().Take(10).ToList();
            config.Looks = (config.Looks ?? new List<LookPreset>()).Where(x => x != null && x.Opt != null && !string.IsNullOrEmpty(x.Name)).ToList();
            Pages.Clean(config);
            if (config.DispoHidden == null) config.DispoHidden = new List<string>();
            if (config.Grid < 2)
            {
                // réglages d'avant la grille fine : chaque case en devient quatre
                Blocks.Upscale(config.Layout); Blocks.Upscale(config.LayoutGame);
                foreach (var lp in config.LayoutPresets) if (lp != null) Blocks.Upscale(lp.Blocks);
                config.Grid = 2;
                if (!still) config.Save();
            }
            if (Pages.TakeOver(config) && !still) config.Save();
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextElement.SetFontFamily(this, Ui.Font);
            ThinBars();
            BuildAll();
            SetOnScreen(false);
            clock.Text = DateTime.Now.ToString("HH:mm");
            RefreshApps();
            if (still) { LoadDemo(); LoadDemoBlocks(); }
        }

        /// <summary>Barres de défilement fines partout dans la Régie (les verticales : le modèle ne sait pas faire les autres).</summary>
        void ThinBars()
        {
            var thin = Application.Current == null ? null : Application.Current.TryFindResource("ThinScroll") as Style;
            if (thin == null) return;
            var st = new Style(typeof(System.Windows.Controls.Primitives.ScrollBar));
            var up = new Trigger { Property = System.Windows.Controls.Primitives.ScrollBar.OrientationProperty, Value = Orientation.Vertical };
            foreach (var s in thin.Setters.OfType<Setter>()) up.Setters.Add(new Setter(s.Property, s.Value));
            up.Setters.Add(new Setter(MinWidthProperty, 0.0));
            st.Triggers.Add(up);
            Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = st;
        }

        /// <summary>Lance le volume, l'horloge, Discord et le repérage des lives (une seule fois).</summary>
        public void Start()
        {
            if (started || still) return;
            started = true;

            Every(TimeSpan.FromSeconds(5), () => clock.Text = DateTime.Now.ToString("HH:mm"));
            // Volume : liste des applis toutes les 1,5 s, jauges 25 fois par seconde (seulement quand on les voit)
            // Sans bloc ni widget de volume affiché : plus de jauges, et la liste des applis quatre fois moins souvent (les boutons s'en servent encore)
            int appTurn = 0;
            Every(TimeSpan.FromSeconds(1.5), () => { if (Seen && volumeShown || ((Seen || mixOn.Length > 0 || config.Duck > 0) && appTurn++ % 4 == 0)) RefreshApps(); });   // réglage en cours : un jeu qui s'ouvre prend son volume même Régie cachée
            Every(TimeSpan.FromMilliseconds(40), () => { if (volumeShown && Seen) UpdateMeters(); });
            // Streams : fenêtres « pop out » de Discord rangées dans le panneau central (sur l'écran 2 seulement)
            Every(TimeSpan.FromMilliseconds(700), TileStreams);
            // Nouveaux blocs : la partie suivie, les serveurs, l'horloge et le minuteur, les alertes des autres outils
            Every(TimeSpan.FromSeconds(2), () => { if (IsVisible) RefreshGame(); });
            Every(TimeSpan.FromSeconds(3), () => { FlushVolumes(); if (IsVisible) { RefreshServers(); RefreshMusic(); } });
            Every(TimeSpan.FromSeconds(1), TickClock);
            Every(TimeSpan.FromSeconds(1), TickWidgets);
            Every(TimeSpan.FromSeconds(5), CheckAlarms);
            Every(TimeSpan.FromSeconds(2), WatchAuto);
            Every(TimeSpan.FromMilliseconds(100), TickChronos);
            Every(TimeSpan.FromMilliseconds(100), WatchMic);
            Every(TimeSpan.FromMilliseconds(300), WatchRest);
            Every(TimeSpan.FromSeconds(2), WatchCover);
            Every(TimeSpan.FromSeconds(30), () => { if (IsVisible) { RefreshAlerts(); RenderMessages(); } });
            LifeStart(); PlusStart();
            RefreshGame(); RefreshServers(); RefreshAlerts(); RefreshMusic();

            // Discord n'est fouillé (lives) que dans un salon vocal : hors vocal, on ne lui demande rien
            watcher = new DiscordWatcher(() => discord != null ? discord.SelfUsername : null, () => config.AutoWatch && onScreen && streamsShown, () => discord != null && discord.InVoice);
            watcher.HideMembers = () => config.HideStreamMembers;
            watcher.Mosaic = () => wallOn;
            watcher.LiveChanged += users => Ui_(() => OnLiveChanged(users));
            watcher.Start();
            StartDiscord();
            if (!config.Welcomed)
            {
                config.Welcomed = true; config.Save();
                if (!config.DiscordConfigured && config.Pages.Count == 0 && Blocks.Text(Pages.Load(config, "")) == Blocks.Text(Blocks.Normalize(null))) ShowWelcome();   // jamais par-dessus un tableau déjà rangé
            }
            SyncActKeys();
            if (!wokenHooked) { wokenHooked = true; IsVisibleChanged += (s, e) => { if (started && IsVisible) { RefreshApps(); TickWidgets(); } }; }   // de retour à l'écran : à jour tout de suite
        }

        public void Stop()
        {
            FlushVolumes(); GlideStop(); DuckStop(); MicClose(); PlusStop(); LifeStop();
            restVeil.Visibility = Visibility.Collapsed; gameLog = null; Themes.Cover = null; coverSeen = null;
            RemoveActKeys(); actKeySig = null; MediaWatch.Stop();
            foreach (var t in timers) t.Stop();
            timers.Clear();
            if (discord != null) discord.Stop();
            if (watcher != null) watcher.Stop();
            mirror.Clear(); tiler.ReleaseAll();
            discord = null; watcher = null; started = false;
        }

        /// <summary>Le tableau est-il vraiment à l'écran ? (page affichée, ou écran 2 sans être réduit)</summary>
        bool Seen
        {
            get
            {
                if (!IsVisible) return false;
                var host = Window.GetWindow(this);
                return host == null || host.WindowState != WindowState.Minimized;
            }
        }

        bool wokenHooked;
        bool volumeShown = true;                              // un bloc, un widget ou un bouton de volume est sur le tableau
        List<Widget> meters = new List<Widget>(), chronos = new List<Widget>();   // ceux qui bougent plus vite qu'une fois par seconde

        /// <summary>Après un changement du tableau : ce qui demande vraiment d'être rafraîchi souvent.</summary>
        void SortWidgets()
        {
            var all = AllWidgets().ToList();
            meters = all.Where(w => w.Peak != null).ToList();
            chronos = all.Where(w => Blocks.KindOf(w.Place.Id) == Widgets.Chrono).ToList();
            volumeShown = NeedsVolume(layout);
            voiceWidgets = all.Where(w => w.Voice).ToList();
            streamWidgets = all.Where(w => w.Screen != null).ToList();
        }

        /// <summary>Le tableau montre-t-il un volume (bloc, widget, ou bouton qui coupe une appli), y compris dans un groupe ?</summary>
        public static bool NeedsVolume(List<BlockPlace> layout)
        {
            foreach (var b in Blocks.Placed(layout))
            {
                string kind = Blocks.KindOf(b.Id);
                if (kind == Blocks.Volume) return true;
                var inside = kind == Widgets.Groupe ? Groups.Parse(Widgets.Get(b, "items")) : new List<BlockPlace> { b };
                foreach (var k in inside)
                {
                    string n = Blocks.KindOf(k.Id), a = Widgets.Get(k, "a");
                    if (n == Widgets.VolGen || n == Widgets.VolApp || n == Widgets.Onde || (n == Widgets.Act && (a == "muteapp" || a == "mutegen"))) return true;
                }
            }
            return false;
        }

        void Every(TimeSpan every, Action a)
        {
            var t = new DispatcherTimer { Interval = every };
            t.Tick += (s, e) => a();
            t.Start();
            timers.Add(t);
        }

        public void OpenSettings() { ShowSettings(); }
        public void OpenSettingsTab(string tab) { settingsTab = tab; ShowSettings(); }
        string settingsTab = "";   // l'onglet des réglages, gardé d'une ouverture à l'autre

        /// <summary>Remet les fenêtres de stream devant (la fenêtre de l'écran 2 vient d'être activée).</summary>
        public void BringStreamsToTop() { tiler.BringStreamsToTop(); }

        /// <summary>true = dans sa fenêtre sur l'écran 2 ; false = dans la page de MyDashboard.</summary>
        public void SetOnScreen(bool on)
        {
            onScreen = on;
            screenLabel.Text = on ? "Revenir dans MyDashboard" : "Mettre sur l'écran 2";
            screenGlyph.Text = on ? "" : "";
            minimizeButton.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            Margin = on ? new Thickness(16, 10, 16, 16) : new Thickness(28, 22, 28, 20);
            overlay.Margin = restVeil.Margin = dimmer.Margin = edgeGlow.Margin = backdrop.Margin = new Thickness(-Margin.Left, -Margin.Top, -Margin.Right, -Margin.Bottom);
            ApplyDim();
            streamsHint.Text = on
                ? "Quand quelqu'un de ton appel lance un live, Régie le regarde et le range ici tout seul.\nGarde la conversation de l'appel ouverte dans Discord pour qu'elle le repère."
                : "Mets Régie sur ton 2e écran : les lives de ton appel s'y ouvrent et se rangent ici tout seuls.";
        }

        // ===================== Construction de l'interface =====================

        void BuildAll()
        {
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });   // alertes des autres outils

            backdrop = new Border { Background = Ui.Bg, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
            Grid.SetRowSpan(backdrop, 3);
            Children.Add(backdrop);
            Children.Add(BuildHeader());
            BuildBody();   // blocs rangés selon les réglages (RegieBlocks.cs)

            Children.Add(BuildRest());   // sous les messages : une alerte se voit même en veille
            BuildVeils();                // sous les messages aussi : ils gardent toute leur lumière
            toasts = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 360, 70), Width = 360 };
            Grid.SetRowSpan(toasts, 3);
            Children.Add(toasts);
            ApplyToastPlace();

            overlay = new Grid { Visibility = Visibility.Collapsed, Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x05, 0x07, 0x0B)), Margin = new Thickness(-28, -22, -28, -20) };
            if (!still) MyDashboard.Anim.Overlay(overlay);
            Grid.SetRowSpan(overlay, 3);
            Children.Add(overlay);
            ApplyTheme();
            RenderTabs();
        }

        UIElement BuildHeader()
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 16) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // logo + titre + heure
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var logo = new Border
            {
                Width = 42, Height = 42, CornerRadius = new CornerRadius(13), Background = Ui.AccentFill, Child = Ui.Glyph("", 19, Brushes.White),
                Effect = logoGlow = new System.Windows.Media.Effects.DropShadowEffect { Color = Color.FromRgb(0x6C, 0x72, 0xF7), BlurRadius = 22, ShadowDepth = 0, Opacity = 0.55 },
            };
            left.Children.Add(logo);
            var titles = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(Ui.Label("Régie", 21, Ui.Text, FontWeights.Bold));
            clock = Ui.Label("", 16, Ui.Dim, FontWeights.Normal);
            clock.Margin = new Thickness(12, 0, 0, 0); clock.VerticalAlignment = VerticalAlignment.Center;
            titleRow.Children.Add(clock);
            titles.Children.Add(titleRow);
            var status = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
            statusDot = new Ellipse { Width = 7, Height = 7, Fill = Ui.Faint, Margin = new Thickness(0, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            statusText = Ui.Label("Démarrage…", 12, Ui.Dim, FontWeights.Normal);
            status.Children.Add(statusDot); status.Children.Add(statusText);
            titles.Children.Add(status);
            left.Children.Add(titles);
            g.Children.Add(left);

            // les pages, au milieu
            pageTabs = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 16, 0) };
            Grid.SetColumn(pageTabs, 1);
            g.Children.Add(pageTabs);

            // boutons
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 8, 16, 8) };
            screenGlyph = Ui.Glyph("", 13, Brushes.White); screenGlyph.Margin = new Thickness(0, 1, 8, 0);
            screenLabel = Ui.Label("", 13, Brushes.White, FontWeights.SemiBold);
            sp.Children.Add(screenGlyph); sp.Children.Add(screenLabel);
            var screenBtn = Ui.Button(sp, () => { if (ToggleScreen != null) ToggleScreen(); }, Ui.AccentFill, Ui.Accent, 10);
            screenBtn.Margin = new Thickness(0, 0, 6, 0);
            right.Children.Add(screenBtn);
            right.Children.Add(Ui.IconButton("\uE72D", () => ShowShare(null), "Partager une disposition avec un ami, ou ajouter celle qu'il t'a envoyée"));
            right.Children.Add(Ui.IconButton("", ShowSettings, "Réglages de Régie")); gearButton = (FrameworkElement)right.Children[right.Children.Count - 1];
            right.Children.Add(Ui.IconButton("\uF0E2", ToggleEdit, "Organiser les blocs : les déplacer, changer leur taille, en cacher")); gridButton = (FrameworkElement)right.Children[right.Children.Count - 1];
            minimizeButton = Ui.IconButton("", () => { if (MinimizeRequested != null) MinimizeRequested(); }, "Réduire");
            right.Children.Add(minimizeButton);
            Grid.SetColumn(right, 2);
            g.Children.Add(right);
            return g;
        }

        void TileStreams()
        {
            var host = Window.GetWindow(this);
            bool block = Blocks.Shown(layout, Blocks.Streams) && streamArea.IsVisible && streamArea.ActualWidth >= 50;
            // « Tous les streams » prend tout ; sinon les petits widgets d'abord, puis le grand bloc
            var wall = streamWidgets.FirstOrDefault(w => w.Wall != null && w.Screen.IsVisible && w.Screen.ActualWidth >= 50 && w.Screen.ActualHeight >= 40);
            bool big = block;
            if (wall != null) block = true;
            var screens = wall != null ? new List<Widget>() : streamWidgets.Where(w => w.Wall == null && w.Screen.IsVisible && w.Screen.ActualWidth >= 50 && w.Screen.ActualHeight >= 40).ToList();
            var src = !onScreen || !streamsShown || host == null || host.WindowState == WindowState.Minimized || !IsVisible || (!block && screens.Count == 0) ? null : PresentationSource.FromVisual(this);
            wallOn = src != null && block;
            if (src == null)
            {
                mirror.Clear(); tiler.ReleaseAll();   // les fenêtres cachées redeviennent de vraies fenêtres de Discord
                if (streamSlots.Count > 0) { streamSlots.Clear(); PaintStreams(); }
                return;
            }
            var m = src.CompositionTarget.TransformToDevice;
            Func<FrameworkElement, StreamTiler.RECT> place = z =>
            {
                Point p0 = z.PointToScreen(new Point(0, 0)), p1 = z.PointToScreen(new Point(z.ActualWidth, z.ActualHeight)); // déjà en pixels physiques
                return new StreamTiler.RECT { Left = (int)p0.X, Top = (int)p0.Y, Right = (int)p1.X, Bottom = (int)p1.Y };
            };
            var area = wall != null ? place(wall.Screen) : block ? place(streamArea) : new StreamTiler.RECT();
            streamSlots.Clear();
            foreach (var w in screens)
            {
                int rank; int.TryParse(Widgets.Get(w.Place, "n"), out rank);
                IntPtr picked; streamPicks.TryGetValue(w.Place.Id, out picked);
                streamSlots[w.Place.Id] = new StreamTiler.Slot { Id = w.Place.Id, Area = place(w.Screen), Want = rank, Pick = picked };
            }
            var hwnd = new WindowInteropHelper(host).Handle;
            var crop = StreamMirror.ParseCrop(config.StreamCrop);
            int mode = mirrorRefused || config.StreamMode == 2 ? 0 : config.StreamMode == 1 ? 2 : 1;
            var corner = host.PointToScreen(new Point(0, 0));
            tiler.Big = !block || liveUsers.Count < 2 ? new StreamTiler.RECT() : new StreamTiler.RECT { Left = (int)corner.X, Top = (int)corner.Y, Right = (int)(corner.X + host.ActualWidth * m.M11), Bottom = (int)(corner.Y + host.ActualHeight * m.M22) };
            tiler.Mode = mode; tiler.ExtraHeight = crop[0] + crop[1];
            try { tiler.Update(area, block, streamSlots.Values.ToList(), hwnd); } catch { }
            PaintStreams();
            // collée (pas de copie possible), une fenêtre ne peut pas être découpée : elle garde la case donnée par tiler
            var inWall = tiler.Managed.Where(p => block && p.Assigned.Width > 0 && !p.Parked && !streamSlots.Values.Any(x => x.Shown == p.Hwnd)).ToList();
            var shots = Shots(inWall.Select(p => p.Hwnd), mode != 0);
            if (mode == 0 && wall != null) wall.Wall(new List<string>(), new List<StreamTiler.RECT>(), 1, 1);
            var cells = mode == 0 ? new List<StreamTiler.RECT>() : WallCells(wall, area, shots, m.M11, m.M22);
            if (mode == 0) mirror.Clear();
            else
            {
                // la copie se dessine par-dessus tout : on l'éteint pendant « Organiser » et sous une fenêtre de réglages
                bool show = !editing && overlay.Visibility != Visibility.Visible;
                var origin = host.PointToScreen(new Point(0, 0));
                var items = tiler.Managed.Where(p => p.Assigned.Width > 0 && !p.Parked && !inWall.Contains(p)).Select(p => new StreamMirror.Item { Source = p.Hwnd, Cell = p.Assigned }).ToList();
                for (int i = 0; i < cells.Count && i < shots.Count; i++) items.Add(new StreamMirror.Item { Source = shots[i].Source, Part = shots[i].User, Crop = shots[i].Crop, Cell = cells[i] });
                bool ok = false;
                try { ok = mirror.Sync(hwnd, items, (int)origin.X, (int)origin.Y, crop, show, ToastArea(m)); } catch { }
                if (!ok) { mirrorRefused = true; mirror.Clear(); }
            }
            int n = tiler.Managed.Count;
            if (n == 0) mirrorRefused = false;   // plus de stream : la copie sera retentée au prochain
            n = wall != null ? 0 : big ? shots.Count : n - streamSlots.Values.Count(x => x.Shown != IntPtr.Zero);   // ceux des petits widgets ne sont pas dans le grand bloc
            streamsTitle.Text = n == 0 ? "STREAMS" : "STREAMS · " + n;
            streamArea.Children[0].Visibility = n == 0 ? Visibility.Visible : Visibility.Hidden;
        }

        /// <summary>La place prise par les notifications, en pixels d'écran (vide s'il n'y en a pas) : la copie du stream s'arrête à son bord.</summary>
        StreamTiler.RECT ToastArea(Matrix m)
        {
            if (toasts.Children.Count == 0 || toasts.ActualHeight < 4 || !toasts.IsVisible) return new StreamTiler.RECT();
            var p = toasts.PointToScreen(new Point(0, 0));
            return new StreamTiler.RECT { Left = (int)p.X - 8, Top = (int)p.Y - 4, Right = (int)(p.X + toasts.ActualWidth * m.M11) + 8, Bottom = (int)(p.Y + toasts.ActualHeight * m.M22) + 8 };
        }

        /// <summary>Une notification arrive ou part : la copie du stream lui laisse la place tout de suite.</summary>
        void StreamsSoon()
        {
            if (started && !still && mirror.Count > 0) Dispatcher.BeginInvoke(new Action(() => { if (started) TileStreams(); }), DispatcherPriority.Loaded);
        }

        void SetStatus(string text, bool ok)
        {
            statusText.Text = text;
            statusDot.Fill = ok ? Ui.Green : (text.StartsWith("Discord :") ? Ui.Red : Ui.Faint);
            RefreshSelfControls();
        }

        UIElement BuildVoicePanel()
        {
            var dock = new DockPanel();
            var head = Ui.SectionTitle("EN VOCAL"); DockPanel.SetDock(head, Dock.Top); dock.Children.Add(head);
            channelName = Ui.Label("Pas en vocal", 15, Ui.Text, FontWeights.SemiBold);
            channelName.Margin = new Thickness(0, 0, 0, 14);
            DockPanel.SetDock(channelName, Dock.Top); dock.Children.Add(channelName);
            var self = BuildSelfControls();   // micro, casque, autorisation
            DockPanel.SetDock(self, Dock.Top); dock.Children.Add(self);

            var inner = new StackPanel();
            setupCard = new Border { Background = Ui.Hover, CornerRadius = new CornerRadius(10), Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 10) };
            var sc = new StackPanel();
            var st = new TextBlock { Text = "Relie Régie à Discord pour voir qui est en vocal et recevoir tes messages ici.", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 12) };
            sc.Children.Add(st);
            sc.Children.Add(Ui.TextButton("Connecter Discord", () => OpenSettingsTab("Discord"), true));
            setupCard.Child = sc;
            setupCard.Visibility = config.DiscordConfigured || still ? Visibility.Collapsed : Visibility.Visible;
            inner.Children.Add(setupCard);
            memberList = new StackPanel();
            inner.Children.Add(memberList);

            dock.Children.Add(new ScrollViewer { Content = inner, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            return Ui.Card(dock);
        }

        UIElement BuildStreamsPanel()
        {
            var dock = new DockPanel();
            var head = Ui.SectionTitle("STREAMS"); DockPanel.SetDock(head, Dock.Top); dock.Children.Add(head);
            liveList = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(liveList, Dock.Top); dock.Children.Add(liveList);

            streamsTitle = head;
            var empty = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            var icon = Ui.Glyph("", 40, Ui.Faint); icon.Margin = new Thickness(0, 0, 0, 12);
            empty.Children.Add(icon);
            streamsEmpty = Ui.Label("Aucun stream ouvert", 15, Ui.Dim, FontWeights.Normal);
            streamsEmpty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Children.Add(streamsEmpty);
            var hint = streamsHint = new TextBlock
            {
                Text = "Quand quelqu'un de ton appel lance un live, Régie le regarde et le range ici tout seul.\nGarde la conversation de l'appel ouverte dans Discord pour qu'elle le repère.",
                Foreground = Ui.Faint, FontSize = 12.5, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 8, 0, 0), LineHeight = 19, TextWrapping = TextWrapping.Wrap, MaxWidth = 420
            };
            empty.Children.Add(Part("streams.aide", hint));
            streamArea = new Grid { Background = Brushes.Transparent };
            streamArea.Children.Add(empty);
            dock.Children.Add(streamArea);
            return Ui.Card(dock);
        }

        UIElement BuildVolumePanel()
        {
            var dock = new DockPanel();
            var head = Ui.SectionTitle("VOLUME"); DockPanel.SetDock(head, Dock.Top); dock.Children.Add(head);

            // Volume général
            var master = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            master.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            master.ColumnDefinitions.Add(new ColumnDefinition());
            master.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            masterIcon = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(9), Background = Ui.AccentFill, Child = Ui.Glyph("", 15, Brushes.White), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Couper / remettre le son", HorizontalAlignment = HorizontalAlignment.Left };
            masterIcon.MouseLeftButtonUp += (s, e) => { mixer.MasterMuted = !mixer.MasterMuted; SyncMaster(); };
            master.Children.Add(masterIcon);
            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var gen = Ui.Label("Général", 14, Ui.Text, FontWeights.SemiBold);
            deviceName = Ui.Label("", 11.5, Ui.Dim, FontWeights.Normal);
            masterBar = new VolumeBar { Margin = new Thickness(0, 4, 0, 0) };
            masterBar.ValueChanged += v => { mixer.MasterVolume = (float)v; masterPct.Text = Pct(v); };
            mid.Children.Add(gen); mid.Children.Add(deviceName); mid.Children.Add(masterBar);
            Grid.SetColumn(mid, 1); master.Children.Add(mid);
            masterPct = Ui.Label("", 13, Ui.Dim, FontWeights.SemiBold); masterPct.HorizontalAlignment = HorizontalAlignment.Right; masterPct.VerticalAlignment = VerticalAlignment.Bottom;
            Grid.SetColumn(masterPct, 2); master.Children.Add(masterPct);
            var masterPart = Part("volume.general", master);
            DockPanel.SetDock(masterPart, Dock.Top); dock.Children.Add(masterPart);
            var presets = Part("volume.presets", BuildPresetRow());
            DockPanel.SetDock(presets, Dock.Top); dock.Children.Add(presets);

            var sep = new Border { Height = 1, Background = Ui.PanelLine, Margin = new Thickness(0, 12, 0, 12) };
            var sepPart = Part("volume.applis", sep);
            DockPanel.SetDock(sepPart, Dock.Top); dock.Children.Add(sepPart);

            appList = new StackPanel();
            dock.Children.Add(Part("volume.applis", new ScrollViewer { Content = appList, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }));
            return Ui.Card(dock);
        }

        static string Pct(double v) { return Math.Round(v * 100) + " %"; }

        // ===================== Volume =====================

        void RefreshApps()
        {
            List<AppAudio> list;
            try { list = mixer.Refresh(); }
            catch { return; }

            deviceName.Text = mixer.DeviceName;
            SyncMaster();

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int index = 0;
            foreach (var a in list)
            {
                seen.Add(a.Key);
                AppRow row;
                if (!apps.TryGetValue(a.Key, out row)) { row = MakeAppRow(a); apps[a.Key] = row; UnmuteReturned(a); DuckRepair(a); SleepRepair(a); }
                row.Data = a;
                if (appList.Children.IndexOf(row.Row) != index)
                {
                    appList.Children.Remove(row.Row);
                    appList.Children.Insert(index, row.Row);
                }
                index++;
                SyncApp(row);
            }
            foreach (var key in apps.Keys.Where(k => !seen.Contains(k)).ToList())
            {
                appList.Children.Remove(apps[key].Row);
                apps.Remove(key);
            }
            MixNewcomers();
        }

        void SyncMaster()
        {
            if (!masterBar.Dragging) masterBar.Value = mixer.MasterVolume;
            masterBar.Muted = mixer.MasterMuted;
            masterIcon.Opacity = masterBar.Muted ? 0.4 : 1;
            masterPct.Text = masterBar.Muted ? "muet" : Pct(masterBar.Value);
        }

        void SyncApp(AppRow row)
        {
            try
            {
                if (!row.Bar.Dragging) row.Bar.Value = row.Data.Volume;
                bool m = row.Data.Muted;
                row.Bar.Muted = m;
                row.Icon.Opacity = m ? 0.35 : 1;
                row.MuteMark.Visibility = m ? Visibility.Visible : Visibility.Collapsed;
                row.Pct.Text = m ? "muet" : Pct(row.Bar.Value);
            }
            catch { }
        }

        AppRow MakeAppRow(AppAudio a)
        {
            var row = new AppRow { Data = a };
            var g = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });

            var iconHost = new Grid { Width = 32, Height = 32, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Cursor = System.Windows.Input.Cursors.Hand, Background = Brushes.Transparent, ToolTip = "Couper / remettre le son" };
            var src = AppIcon(a.ExePath);
            FrameworkElement icon = src != null
                ? (FrameworkElement)new Image { Source = src, Width = 28, Height = 28 }
                : new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(8), Background = Ui.Hover, Child = Ui.Glyph("", 14, Ui.Dim) };
            iconHost.Children.Add(icon);
            row.MuteMark = Ui.Glyph("", 13, Ui.Red);
            row.MuteMark.HorizontalAlignment = HorizontalAlignment.Right; row.MuteMark.VerticalAlignment = VerticalAlignment.Bottom;
            row.MuteMark.Visibility = Visibility.Collapsed;
            iconHost.Children.Add(row.MuteMark);
            iconHost.MouseLeftButtonUp += (s, e) => { try { row.Data.Muted = !row.Data.Muted; } catch { } SyncApp(row); };
            row.Icon = icon;
            g.Children.Add(iconHost);

            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            mid.Children.Add(Ui.Label(a.Name, 13.5, Ui.Text, FontWeights.Normal));
            row.Bar = new VolumeBar { Margin = new Thickness(0, 3, 0, 0) };
            row.Bar.ValueChanged += v => { try { row.Data.Volume = (float)v; } catch { } row.Pct.Text = Pct(v); };
            mid.Children.Add(row.Bar);
            Grid.SetColumn(mid, 1); g.Children.Add(mid);

            row.Pct = Ui.Label("", 12.5, Ui.Dim, FontWeights.Normal);
            row.Pct.HorizontalAlignment = HorizontalAlignment.Right; row.Pct.VerticalAlignment = VerticalAlignment.Bottom;
            Grid.SetColumn(row.Pct, 2); g.Children.Add(row.Pct);
            row.Row = g;
            return row;
        }

        void UpdateMeters()
        {
            foreach (var w in meters) { try { w.Peak(); } catch { } }
            if (!Blocks.Shown(layout, Blocks.Volume)) return;
            try { masterBar.Peak = mixer.MasterPeak; } catch { }
            foreach (var r in apps.Values) { try { r.Bar.Peak = r.Data.Peak; } catch { } }
        }

        static readonly Dictionary<string, ImageSource> iconCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        static ImageSource AppIcon(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return null;
            ImageSource src;
            if (iconCache.TryGetValue(exe, out src)) return src;
            try
            {
                using (var ico = System.Drawing.Icon.ExtractAssociatedIcon(exe))
                {
                    src = Imaging.CreateBitmapSourceFromHIcon(ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    src.Freeze();
                }
            }
            catch { src = null; }
            iconCache[exe] = src;
            return src;
        }

        // ===================== Discord =====================

        void StartDiscord()
        {
            if (discord != null) discord.Stop();
            members.Clear(); memberList.Children.Clear(); RefreshLive();
            channelName.Text = "Pas en vocal";
            VoiceChanged();
            setupCard.Visibility = config.DiscordConfigured ? Visibility.Collapsed : Visibility.Visible;
            if (!config.DiscordConfigured) { SetStatus("Discord à configurer", false); return; }

            var d = new DiscordRpc(config);
            d.Status += (t, ok) => Ui_(() => { if (discord == d) SetStatus(t, ok); });
            d.ChannelChanged += (name, list) => Ui_(() => { if (discord == d) ShowChannel(name, list); });
            d.MemberUpserted += m => Ui_(() => { if (discord != d) return; bool came = !members.ContainsKey(m.Id ?? ""); Upsert(m); if (came) VoiceNews(m.Id, m.Name, true); });
            d.MemberRemoved += id => Ui_(() => { if (discord != d) return; MemberRow gone; if (id != null && members.TryGetValue(id, out gone)) VoiceNews(id, gone.Data.Name, false); Remove(id); });
            d.Speaking += (id, on) => Ui_(() => { if (discord == d) SetSpeaking(id, on); });
            d.Notification += n => Ui_(() => { if (discord == d) ChatNews(n); });
            d.SelfVoice += (mute, deaf) => Ui_(() => { if (discord == d) ShowSelfVoice(mute, deaf); });
            discord = d;
            d.Start();
        }

        void Ui_(Action a) { Dispatcher.BeginInvoke(a); }

        void ShowChannel(string name, List<VoiceMember> list)
        {
            channelName.Text = name == null ? "Pas en vocal" : (name.Length > 0 ? name : "Appel privé");
            members.Clear(); talk.Quiet(DateTime.Now);
            arrivals.Entered(DateTime.Now);
            memberList.Children.Clear();
            foreach (var m in list) Upsert(m);
            RefreshLive();
            VoiceChanged();
        }

        void Upsert(VoiceMember m)
        {
            if (string.IsNullOrEmpty(m.Id)) return;
            MemberRow row;
            if (!members.TryGetValue(m.Id, out row))
            {
                row = new MemberRow();
                var g = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Ellipse ring;
                var av = Ui.Avatar(m.Name, m.AvatarUrl, 30, out ring);
                row.Ring = ring;
                g.Children.Add(av);
                row.Name = Ui.Label("", 13.5, Ui.Text, FontWeights.Normal);
                row.Name.VerticalAlignment = VerticalAlignment.Center; row.Name.Margin = new Thickness(10, 0, 6, 0);
                Grid.SetColumn(row.Name, 1); g.Children.Add(row.Name);
                row.Badges = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(row.Badges, 2); g.Children.Add(row.Badges);
                row.Row = g;
                row.Box = BuildMemberBox(row, g, m.Id);
                members[m.Id] = row;
                memberList.Children.Add(row.Box);
                RestoreVolume(m);   // son volume réglé ici une autre fois
            }
            bool speaking = row.Data != null && row.Data.Speaking;
            row.Data = m;
            m.Speaking = speaking;
            if (row.Vol != null && !row.Vol.Dragging) { row.Vol.Value = m.Volume / 200.0; row.VolPct.Text = m.Volume + " %"; }
            bool self = discord != null && m.Id == discord.SelfId;
            m.Streaming = !self && m.Username != null && liveUsers.Contains(m.Username);
            row.Name.Text = m.Name + (self ? " (toi)" : "");
            row.Name.Foreground = m.Deaf ? Ui.Dim : Ui.Text;
            row.Badges.Children.Clear();
            if (m.Streaming) row.Badges.Children.Add(Badge("LIVE", Ui.Red));
            if (m.Deaf) row.Badges.Children.Add(Ui.Glyph("", 13, Ui.Red));
            else if (m.Muted) row.Badges.Children.Add(Ui.Glyph("", 13, Ui.Red));
            SetSpeaking(m.Id, speaking);
            RefreshLive();
        }

        static Border Badge(string text, Brush color)
        {
            var t = Ui.Label(text, 9.5, Brushes.White, FontWeights.Bold);
            return new Border { Background = color, CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 1, 5, 1), Margin = new Thickness(0, 0, 6, 0), Child = t, VerticalAlignment = VerticalAlignment.Center };
        }

        void Remove(string id)
        {
            MemberRow row;
            if (id == null || !members.TryGetValue(id, out row)) return;
            talk.Set(id, null, false, DateTime.Now);
            memberList.Children.Remove(row.Box);
            members.Remove(id);
            RefreshLive();
            VoiceChanged();
        }

        void SetSpeaking(string id, bool on)
        {
            MemberRow row;
            if (id == null || !members.TryGetValue(id, out row)) return;
            if (on || row.Data.Speaking) spokeAt[id] = DateTime.Now;   // pas quand il arrive ou se coupe sans avoir parlé
            row.Data.Speaking = on;
            talk.Set(id, row.Data.Name, on, DateTime.Now);
            if (on) DuckKick();
            VoiceChanged();
            row.Ring.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 1 : 0, TimeSpan.FromMilliseconds(on ? 80 : 250)));
        }

        /// <summary>Lives repérés dans l'interface de Discord (pseudos d'utilisateur, hors moi).</summary>
        void OnLiveChanged(List<string> users)
        {
            liveUsers.Clear();
            foreach (var u in users) liveUsers.Add(u);
            foreach (var r in members.Values.ToList()) Upsert(r.Data);
            RefreshLive();
        }

        /// <summary>Pastilles « LIVE » au-dessus des streams.</summary>
        void RefreshLive()
        {
            liveList.Children.Clear();
            foreach (var u in liveUsers.OrderBy(x => x))
            {
                var member = members.Values.FirstOrDefault(r => u.Equals(r.Data.Username, StringComparison.OrdinalIgnoreCase));
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(Badge("LIVE", Ui.Red));
                sp.Children.Add(Ui.Label(member != null ? member.Data.Name : u, 13, Ui.Text, FontWeights.SemiBold));
                liveList.Children.Add(new Border { Background = Ui.Hover, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 12, 6), Margin = new Thickness(0, 0, 8, 10), Child = sp });
            }
        }

        // ===================== Pop-up de messages =====================

        void Toast(DiscordNotification n) { Toast(n, Ui.Accent, 8); }

        void Toast(DiscordNotification n, Brush edge, double seconds)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            Ellipse ring;
            var av = Ui.Avatar(n.Title, n.IconUrl, 36, out ring);
            av.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(av);
            var text = new StackPanel { Margin = new Thickness(10, 1, 0, 0) };
            text.Children.Add(Ui.Label(n.Title ?? "Discord", 13.5, Ui.Text, FontWeights.SemiBold));
            var body = n.Body ?? "";
            if (body.Length > 180) body = body.Substring(0, 180) + "…";
            text.Children.Add(new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12.5, MaxHeight = 52, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) });
            Grid.SetColumn(text, 1); g.Children.Add(text);
            ToastCard(g, edge, seconds);
        }

        /// <summary>Une carte qui arrive, reste ce temps-là, puis s'en va (ou d'un clic).</summary>
        void ToastCard(FrameworkElement g, Brush edge, double seconds)
        {
            var card = new Border
            {
                Background = Ui.Raised, BorderBrush = edge, BorderThickness = new Thickness(3, 0, 0, 0),
                CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 10, 14, 10), Margin = new Thickness(0, 8, 0, 0), Child = g,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.45 },
                RenderTransform = ToastStart(), Opacity = 0, Cursor = System.Windows.Input.Cursors.Hand,
            };
            toasts.Children.Add(card);
            if (still) { card.Opacity = 1; ((TranslateTransform)card.RenderTransform).X = 0; ((TranslateTransform)card.RenderTransform).Y = 0; }
            while (toasts.Children.Count > 4) toasts.Children.RemoveAt(0);
            StreamsSoon();

            if (!still) card.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(220)));
            if (!still) ((TranslateTransform)card.RenderTransform).BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase() });
            if (!still) ((TranslateTransform)card.RenderTransform).BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase() });

            Action dismiss = () =>
            {
                var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(300));
                fade.Completed += (s, e) => { toasts.Children.Remove(card); StreamsSoon(); };
                card.BeginAnimation(OpacityProperty, fade);
            };
            card.MouseLeftButtonUp += (s, e) => dismiss();
            if (!still)
            {
                var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
                t.Tick += (s, e) => { t.Stop(); dismiss(); };
                t.Start();
            }
        }

        // ===================== Réglages =====================

        void ShowSettings()
        {
            overlay.Children.Clear();
            // un onglet par sujet ; les réglages de tous les onglets sont enregistrés ensemble
            var tabs = new List<KeyValuePair<string, StackPanel>>();
            Func<string, StackPanel> tab = title => { var t = new StackPanel { Visibility = Visibility.Collapsed }; tabs.Add(new KeyValuePair<string, StackPanel>(title, t)); return t; };
            StackPanel boardTab = tab("Tableau"), discordTab = tab("Discord"), streamTab = tab("Streams"), screenTab = tab("Écran"), soundTab = tab("Minuteurs"), alertTab = tab("Son et alertes"), playTab = tab("Jeu"), noteTab = tab("Notifications");
            var p = discordTab;
            Func<bool> chosenAuto;
            Func<int> chosenPlace, chosenFrom;
            var blockSettings = BuildBlockSettings(noteTab, out chosenAuto, out chosenPlace, out chosenFrom);

            boardTab.Children.Add(blockSettings);
            var tourBtn = Ui.TextButton("Visite guidée", () => { overlay.Visibility = Visibility.Collapsed; Tour(0); }, false);
            tourBtn.HorizontalAlignment = HorizontalAlignment.Left; tourBtn.Margin = new Thickness(0, 12, 0, 0);
            boardTab.Children.Add(tourBtn);
            var saveQuiet = BuildQuietSettings(noteTab);
            var fTitle = Ui.SectionTitle("IMAGES PAR SECONDE"); fTitle.Margin = new Thickness(0, 18, 0, 4);
            boardTab.Children.Add(fTitle);
            bool framesWere = !still && TraficApp.Traffic.Settings.Frames;
            var countFrames = Toggle(boardTab, "Compter les images par seconde de mes jeux", framesWere);
            boardTab.Children.Add(new TextBlock
            {
                Text = "Pour le widget « Images par seconde » (famille « Jeu »). Windows signale chaque image affichée, MyDashboard les compte : rien n'entre dans le jeu. " +
                       "Aucun outil ne peut garantir l'avis de tous les anti-triche : laisse éteint si tu préfères zéro risque. Il faut avoir activé la surveillance dans « Trafic réseau ».",
                TextWrapping = TextWrapping.Wrap, Foreground = Ui.Faint, FontSize = 11.5, Margin = new Thickness(0, 4, 0, 0)
            });

            // --- Discord ---
            var dTitle = Ui.SectionTitle("CONNEXION DISCORD"); dTitle.Margin = new Thickness(0, 0, 0, 8);
            p.Children.Add(dTitle);
            p.Children.Add(new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12.5, LineHeight = 19,
                Text = "1. Ouvre le portail développeur Discord et crée une application (« New Application », nom : Régie).\n" +
                       "2. Onglet OAuth2 : copie le Client ID, clique « Reset Secret » pour obtenir le Client Secret, et ajoute la redirection http://localhost puis enregistre.\n" +
                       "3. Colle les deux ici, enregistre, et valide la fenêtre d'autorisation qui s'ouvre dans Discord."
            });
            var portal = Ui.TextButton("Ouvrir le portail développeur", () => { try { Process.Start("https://discord.com/developers/applications"); } catch { } }, false);
            portal.HorizontalAlignment = HorizontalAlignment.Left; portal.Margin = new Thickness(0, 10, 0, 14);
            p.Children.Add(portal);

            var idBox = Field(p, "Client ID");
            idBox.Text = config.ClientId;
            p.Children.Add(Ui.Label("Client Secret", 12, Ui.Dim, FontWeights.Normal));
            var secretBox = new PasswordBox { Background = Ui.Bg, Foreground = Ui.Text, BorderBrush = Ui.PanelLine, Padding = new Thickness(8, 6, 8, 6), FontSize = 13, Margin = new Thickness(0, 4, 0, 4), CaretBrush = Ui.Text };
            p.Children.Add(secretBox);
            p.Children.Add(Ui.Label(config.ClientSecret.Length > 0 ? "Un secret est déjà enregistré — laisse vide pour le garder." : "Le secret est chiffré avec ta session Windows.", 11, Ui.Faint, FontWeights.Normal));

            // --- Écran ---
            var sTitle = Ui.SectionTitle("ÉCRAN"); sTitle.Margin = new Thickness(0, 0, 0, 8); p = screenTab;
            p.Children.Add(sTitle);
            var screens = System.Windows.Forms.Screen.AllScreens;
            string chosenScreen = Screens.Pick(config.Screen).DeviceName;
            var screenRow = new WrapPanel();
            var screenButtons = new List<Border>();
            Action paint = null;
            for (int i = 0; i < screens.Length; i++)
            {
                var sc = screens[i];
                var lbl = Ui.Label(Screens.Label(sc, i), 12.5, Ui.Text, FontWeights.Normal);
                lbl.Margin = new Thickness(12, 7, 12, 7);
                var b = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.5), Margin = new Thickness(0, 0, 8, 8), Child = lbl, Cursor = System.Windows.Input.Cursors.Hand, Tag = sc.DeviceName };
                b.MouseLeftButtonUp += (s, e) => { chosenScreen = (string)b.Tag; paint(); };
                screenButtons.Add(b); screenRow.Children.Add(b);
            }
            paint = () => { foreach (var b in screenButtons) { bool on = (string)b.Tag == chosenScreen; b.BorderBrush = on ? Ui.Accent : Ui.PanelLine; b.Background = on ? Ui.Hover : Ui.Bg; } };
            paint();
            p.Children.Add(screenRow);

            var autoStart = Toggle(p, "Au démarrage du PC, mettre la Régie sur cet écran", config.AutoStart);
            Explain(p, "Éteint : la Régie ne s'ouvre pas toute seule quand tu allumes le PC. Allumé : MyDashboard se lance avec Windows et la met directement sur l'écran choisi ci-dessus.");
            var noFocus = Toggle(p, "Sur l'écran 2, cliquer sans quitter le jeu", config.NoFocus);
            var restAfter = BuildRestSettings(p);
            var smoothPages = Toggle(p, "Changer de disposition en douceur", config.SmoothPages);
            var saveEvening = BuildEveningSettings(p);
            var saveAlerts = BuildAlertSettings(alertTab);
            var savePlay = BuildPlaySettings(playTab);
            var oTitle = Ui.SectionTitle("STREAMS"); oTitle.Margin = new Thickness(0, 0, 0, 8); p = streamTab;
            p.Children.Add(oTitle);
            var autoWatch = Toggle(p, "Regarder les lives automatiquement et les ranger ici", config.AutoWatch);
            var hideMembers = Toggle(p, "Masquer les vignettes des membres sous le stream", config.HideStreamMembers);
            p.Children.Add(Ui.Label("Comment le stream s'affiche", 12, Ui.Dim, FontWeights.Normal));
            var streamMode = Choice(p, new[] { "Copie dans le widget", "Copie (fenêtre Discord derrière)", "Fenêtre Discord collée" }, config.StreamMode);
            var modeHelp = new TextBlock { Text = "« Copie » : la fenêtre de Discord est cachée et son image apparaît dans le widget. Si l'image reste noire ou figée, essaie le deuxième choix, puis le troisième (l'ancienne méthode).", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Faint, FontSize = 12, Margin = new Thickness(0, 2, 0, 10), MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left };
            p.Children.Add(modeHelp);
            var cropBox = Field(p, "Rogner la copie, en pixels : haut, bas, gauche, droite (le haut enlève la barre de titre de Discord)");
            cropBox.Text = StreamMirror.CropText(StreamMirror.ParseCrop(config.StreamCrop)); cropBox.Width = 160; cropBox.HorizontalAlignment = HorizontalAlignment.Left;
            var mTitle = Ui.SectionTitle("MINUTEURS"); mTitle.Margin = new Thickness(0, 0, 0, 8); p = soundTab;
            p.Children.Add(mTitle);
            var timerSound = Choice(p, SoundNames, config.TimerSound);
            var timerInsist = Toggle(p, "Refaire sonner toutes les 30 s tant que je n'ai pas cliqué « Vu »", config.TimerInsist);

            // --- Boutons ---
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) };
            var cancel = Ui.TextButton("Annuler", () => overlay.Visibility = Visibility.Collapsed, false);
            cancel.Margin = new Thickness(0, 0, 8, 0);
            buttons.Children.Add(cancel);
            buttons.Children.Add(Ui.TextButton("Enregistrer", () =>
            {
                bool discordChanged = idBox.Text.Trim() != config.ClientId || secretBox.Password.Length > 0;
                config.ClientId = idBox.Text.Trim();
                if (secretBox.Password.Length > 0) config.ClientSecret = secretBox.Password.Trim();
                if (discordChanged) config.RefreshToken = "";
                config.Screen = chosenScreen;
                config.AutoStart = autoStart();
                config.AutoWatch = autoWatch();
                config.HideStreamMembers = hideMembers();
                if (config.StreamMode != streamMode()) mirrorRefused = false;
                config.StreamMode = streamMode();
                config.StreamCrop = StreamMirror.CropText(StreamMirror.ParseCrop(cropBox.Text));
                config.NoFocus = noFocus();
                if (!still && countFrames() != framesWere) { TraficApp.Traffic.Settings.Frames = countFrames(); TraficApp.Traffic.SaveSettings(); }
                config.RestMinutes = restAfter(); saveAlerts(); savePlay(); saveQuiet(); saveEvening(); config.SmoothPages = smoothPages();
                config.TimerSound = timerSound();
                config.TimerInsist = timerInsist();
                config.AutoLayout = chosenAuto();
                bool toastMoved = config.ToastPlace != chosenPlace() || config.ToastFrom != chosenFrom();
                config.ToastPlace = chosenPlace(); config.ToastFrom = chosenFrom();
                ApplyToastPlace();
                if (toastMoved) Toast(new DiscordNotification { Title = "Régie", Body = "Les notifications apparaissent ici." });
                config.Save();
                if (editing) ToggleEdit(); else LoadLayout();
                RefreshGame(); RefreshServers(); RefreshAlerts(); RefreshMusic(); RenderMessages();
                config.ApplyAutoStart();
                overlay.Visibility = Visibility.Collapsed;
                if (ScreenChanged != null) ScreenChanged();
                if (discordChanged || discord == null) StartDiscord();
            }, true));
            if (settingsTab.Length == 0) settingsTab = config.DiscordConfigured || still ? "Tableau" : "Discord";
            var bar = new WrapPanel { Margin = new Thickness(0, 12, 0, 14) };
            Action paintTabs = null;
            paintTabs = () =>
            {
                bar.Children.Clear();
                foreach (var kv in tabs)
                {
                    string name = kv.Key;
                    kv.Value.Visibility = name == settingsTab ? Visibility.Visible : Visibility.Collapsed;
                    bar.Children.Add(Chip(name, () => { settingsTab = name; paintTabs(); }, name == settingsTab));
                }
            };
            paintTabs();
            var body = new Grid { MinHeight = 330 };
            foreach (var kv in tabs) body.Children.Add(kv.Value);
            var all = new StackPanel { Width = 560 };
            var found = new StackPanel { MinHeight = 330, Margin = new Thickness(0, 12, 0, 0) };
            var find = SettingsSearch(tabs, bar, body, found, name => { settingsTab = name; paintTabs(); });
            settingsFind = ((Grid)find).Children.OfType<TextBox>().First();
            find.HorizontalAlignment = HorizontalAlignment.Right;
            var head = new Grid();
            head.Children.Add(Ui.Label("Réglages", 20, Ui.Text, FontWeights.SemiBold)); head.Children.Add(find);
            all.Children.Add(head);
            all.Children.Add(bar); all.Children.Add(body); all.Children.Add(found); all.Children.Add(buttons);
            ShowCard(all);
        }

        /// <summary>Case à cocher maison ; renvoie de quoi lire sa valeur.</summary>
        static Func<bool> Toggle(StackPanel p, string text, bool initial)
        {
            bool on = initial;
            var lbl = Ui.Label("", 13, Ui.Text, FontWeights.Normal);
            lbl.Margin = new Thickness(12, 7, 12, 7);
            var b = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.5), Background = Ui.Bg, Child = lbl, Cursor = System.Windows.Input.Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
            Action paint = () => { lbl.Text = (on ? "✓  " : "") + text; b.BorderBrush = on ? Ui.Accent : Ui.PanelLine; };
            b.MouseLeftButtonUp += (s, e) => { on = !on; paint(); };
            paint();
            p.Children.Add(b);
            return () => on;
        }

        static TextBox Field(StackPanel p, string label)
        {
            p.Children.Add(Ui.Label(label, 12, Ui.Dim, FontWeights.Normal));
            var t = new TextBox { Background = Ui.Bg, Foreground = Ui.Text, BorderBrush = Ui.PanelLine, Padding = new Thickness(8, 6, 8, 6), FontSize = 13, Margin = new Thickness(0, 4, 0, 10), CaretBrush = Ui.Text };
            p.Children.Add(t);
            return t;
        }

        // ===================== Démo (capture d'écran) =====================

        void LoadDemo()
        {
            SetStatus("Connecté à Discord", true);
            ShowChannel("Salon des potes", new List<VoiceMember>
            {
                new VoiceMember { Id = "1", Name = "Alex" },
                new VoiceMember { Id = "2", Name = "Kévin", Streaming = true },
                new VoiceMember { Id = "3", Name = "Léa", Muted = true },
                new VoiceMember { Id = "4", Name = "Max" },
                new VoiceMember { Id = "5", Name = "Ju", Deaf = true },
            });
            SetSpeaking("4", true);
            Toast(new DiscordNotification { Title = "Léa", Body = "on lance une partie dans 5 min ?" });
            Toast(new DiscordNotification { Title = "Kévin (#général)", Body = "regardez mon stream, j'ai trouvé un truc de fou" });
        }
    }
}
