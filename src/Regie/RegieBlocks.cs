using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MyDashboard.RegieApp
{
    /// <summary>
    /// Les blocs ajoutés au tableau : partie en cours, actions, serveurs, horloge et minuteur, alertes,
    /// préréglages de volume, contrôles du vocal. Et la mise en place des blocs (ordre, colonne, cachés).
    /// </summary>
    public partial class RegieBoard
    {
        static readonly Brush Orange = new SolidColorBrush(Ui.Rgb(0xFB, 0xBF, 0x24));

        // ===================== Mise en place des blocs =====================

        List<BlockPlace> layout;
        Grid leftCol, rightCol;
        FrameworkElement streamsCard;
        readonly Dictionary<string, FrameworkElement> blockViews = new Dictionary<string, FrameworkElement>();

        /// <summary>Blocs visibles, par colonne (pour les tests) : « vocal,partie | actions,volume ».</summary>
        public string LayoutText
        {
            get { return string.Join(",", Blocks.Column(layout, 0).Select(b => b.Id)) + " | " + string.Join(",", Blocks.Column(layout, 1).Select(b => b.Id)); }
        }
        public int BlockCount { get { return blockViews.Count; } }

        void BuildBody()
        {
            layout = Blocks.Normalize(config.Layout);
            body = new Grid();
            Grid.SetRow(body, 1);
            for (int i = 0; i < 5; i++) body.ColumnDefinitions.Add(new ColumnDefinition());
            leftCol = new Grid(); Grid.SetColumn(leftCol, 0); body.Children.Add(leftCol);
            streamsCard = (FrameworkElement)BuildStreamsPanel(); Grid.SetColumn(streamsCard, 2); body.Children.Add(streamsCard);
            rightCol = new Grid(); Grid.SetColumn(rightCol, 4); body.Children.Add(rightCol);

            blockViews[Blocks.Vocal] = (FrameworkElement)BuildVoicePanel();
            blockViews[Blocks.Partie] = (FrameworkElement)BuildGamePanel();
            blockViews[Blocks.Serveurs] = (FrameworkElement)BuildServersPanel();
            blockViews[Blocks.Actions] = (FrameworkElement)BuildActionsPanel();
            blockViews[Blocks.Volume] = (FrameworkElement)BuildVolumePanel();
            blockViews[Blocks.Minuteur] = (FrameworkElement)BuildTimerPanel();
            Children.Add(body);

            var strip = BuildAlertsStrip();
            Grid.SetRow(strip, 2);
            Children.Add(strip);
            ApplyLayout();
        }

        /// <summary>Range les blocs dans leurs colonnes, dans l'ordre choisi.</summary>
        void ApplyLayout()
        {
            leftCol.Children.Clear(); leftCol.RowDefinitions.Clear();
            rightCol.Children.Clear(); rightCol.RowDefinitions.Clear();
            for (int c = 0; c < 2; c++)
            {
                var grid = c == 0 ? leftCol : rightCol;
                var list = Blocks.Column(layout, c);
                int r = 0;
                foreach (var b in list)
                {
                    var v = blockViews[b.Id];
                    grid.RowDefinitions.Add(new RowDefinition { Height = Blocks.Grows(b.Id) ? new GridLength(b.Big ? 2 : 1, GridUnitType.Star) : GridLength.Auto });
                    v.Margin = new Thickness(0, 0, 0, r == list.Count - 1 ? 0 : 14);
                    Grid.SetRow(v, r++);
                    grid.Children.Add(v);
                }
                // aucun bloc qui s'étire : une ligne vide prend le reste, les blocs gardent la hauteur de leur contenu
                if (!list.Any(b => Blocks.Grows(b.Id))) grid.RowDefinitions.Add(new RowDefinition());
            }
            ApplyWidths();
            if (alertsStrip != null && !Blocks.Shown(layout, Blocks.Alertes)) alertsStrip.Visibility = Visibility.Collapsed;
        }

        void ApplyWidths()
        {
            if (body == null || layout == null) return;
            bool left = Blocks.Column(layout, 0).Count > 0, right = Blocks.Column(layout, 1).Count > 0, mid = Blocks.Shown(layout, Blocks.Streams);
            var star = new GridLength(1, GridUnitType.Star);
            var none = new GridLength(0);
            body.ColumnDefinitions[0].Width = !left ? none : mid ? new GridLength(onScreen ? 280 : 250) : star;
            body.ColumnDefinitions[1].Width = left && mid ? new GridLength(14) : none;
            body.ColumnDefinitions[2].Width = mid ? star : none;
            body.ColumnDefinitions[3].Width = right && (mid || left) ? new GridLength(14) : none;
            body.ColumnDefinitions[4].Width = !right ? none : mid ? new GridLength(onScreen ? 380 : 330) : star;
            streamsCard.Visibility = mid ? Visibility.Visible : Visibility.Collapsed;
        }

        // ===================== Petites briques =====================

        class Stat { public TextBlock Value; public Border Box; }

        static Stat MakeStat(string label)
        {
            var s = new Stat();
            var sp = new StackPanel();
            s.Value = Ui.Label("—", 15, Ui.Text, FontWeights.SemiBold);
            sp.Children.Add(s.Value);
            sp.Children.Add(Ui.Label(label, 10.5, Ui.Dim, FontWeights.Normal));
            s.Box = new Border { Background = Ui.Hover, CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 0, 6, 6), Child = sp };
            return s;
        }

        static void SetStat(Stat s, string value, int level)
        {
            s.Value.Text = value;
            s.Value.Foreground = level >= 2 ? Ui.Red : level == 1 ? Orange : Ui.Text;
        }

        static Border Chip(string text, Action click, bool accent, string tip = null)
        {
            var t = Ui.Label(text, 12, accent ? Brushes.White : Ui.Text, FontWeights.SemiBold);
            t.Margin = new Thickness(10, 5, 10, 5);
            var b = Ui.Button(t, click, accent ? Ui.Accent : Ui.Hover, accent ? (Brush)new SolidColorBrush(Ui.Rgb(0x83, 0x88, 0xFF)) : Ui.Track, 8);
            b.Margin = new Thickness(0, 0, 6, 6);
            if (tip != null) b.ToolTip = tip;
            return b;
        }

        static TextBlock Note()
        {
            return new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 11.5, Margin = new Thickness(0, 2, 0, 0), Visibility = Visibility.Collapsed };
        }

        static void Say(TextBlock note, string text, bool bad)
        {
            note.Text = text ?? "";
            note.Foreground = bad ? Orange : Ui.Dim;
            note.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        // ===================== Partie en cours =====================

        TextBlock gameTitle, gameSub;
        UniformGrid gameStats;
        Stat stPing, stBox, stGpu, stGpuC, stCpuC, stRam;

        UIElement BuildGamePanel()
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.SectionTitle("PARTIE EN COURS"));
            gameTitle = Ui.Label("Aucune partie suivie", 15, Ui.Text, FontWeights.SemiBold);
            sp.Children.Add(gameTitle);
            gameSub = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12, Margin = new Thickness(0, 3, 0, 0) };
            sp.Children.Add(gameSub);
            gameStats = new UniformGrid { Columns = 3, Margin = new Thickness(0, 10, -6, -6) };
            stPing = MakeStat("Internet"); stBox = MakeStat("Box"); stGpu = MakeStat("Graphique");
            stGpuC = MakeStat("T° graph."); stCpuC = MakeStat("T° proc."); stRam = MakeStat("RAM libre");
            foreach (var s in new[] { stPing, stBox, stGpu, stGpuC, stCpuC, stRam }) gameStats.Children.Add(s.Box);
            sp.Children.Add(gameStats);
            ShowGame(null, -1, false);
            return Ui.Card(sp);
        }

        void RefreshGame()
        {
            if (!Blocks.Shown(layout, Blocks.Partie)) return;
            RustDiagApp.RustDiagPage.LiveGame g = null;
            double cpu = -1;
            try { g = RustDiagApp.RustDiagPage.Snapshot(); } catch { }
            if (g != null) { try { var sn = MonPcApp.Sensors.Latest(); if (sn != null) cpu = sn.CpuTemp; } catch { } }
            ShowGame(g, cpu, RustDiagApp.RustDiagPage.Live != null);
        }

        /// <summary>Affiche la partie suivie par « Pourquoi ça lag ? » (null = aucune).</summary>
        void ShowGame(RustDiagApp.RustDiagPage.LiveGame g, double cpuTemp, bool watching)
        {
            if (g == null)
            {
                gameTitle.Text = "Aucune partie suivie";
                gameSub.Text = watching
                    ? "Lance un jeu : il est repéré tout seul, et ses mesures s'affichent ici."
                    : "Ouvre « Pourquoi ça lag ? » une fois : le suivi des parties démarre ensuite tout seul.";
                gameStats.Visibility = Visibility.Collapsed;
                return;
            }
            gameTitle.Text = g.Game ?? "Jeu";
            gameSub.Text = "Depuis " + Countdown.Span(DateTime.Now - g.Started) + "  ·  "
                         + (g.Lags == 0 ? "aucun lag signalé" : g.Lags == 1 ? "1 lag signalé" : g.Lags + " lags signalés");
            gameStats.Visibility = Visibility.Visible;
            var s = g.Last;
            if (s == null)
            {
                foreach (var st in new[] { stPing, stBox, stGpu, stGpuC, stRam }) SetStat(st, "…", 0);
            }
            else
            {
                if (s.HasNet)
                {
                    SetStat(stPing, GameText.Ms(s.NetMs, s.NetLost), GameText.PingLevel(s.NetMs, s.NetLost));
                    SetStat(stBox, GameText.Ms(s.BoxMs, s.BoxLost), GameText.PingLevel(s.BoxMs * 3, s.BoxLost));
                }
                else { SetStat(stPing, "—", 0); SetStat(stBox, "—", 0); }
                SetStat(stGpu, s.HasGpu ? GameText.Pct(s.Gpu) : "—", 0);
                SetStat(stGpuC, s.HasGpu ? GameText.Deg(s.GpuC) : "—", GameText.TempLevel(s.GpuC, false));
                SetStat(stRam, GameText.Go(s.RamFreeMo), s.RamFreeMo < 1024 ? 2 : s.RamFreeMo < 2048 ? 1 : 0);
            }
            SetStat(stCpuC, GameText.Deg(cpuTemp), GameText.TempLevel(cpuTemp, true));
        }

        // ===================== Actions =====================

        TextBlock actionNote;

        UIElement BuildActionsPanel()
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.SectionTitle("ACTIONS"));
            var wrap = new WrapPanel { Margin = new Thickness(0, 0, -6, -6) };
            wrap.Children.Add(ActionButton("", "Clip", "Garder les dernières secondes (tampon de clips de Capture)", DoClip));
            wrap.Children.Add(ActionButton("", "Capture", "Capture de l'écran principal", DoShot));
            wrap.Children.Add(ActionButton("", "Ça lag", "Signaler un lag dans la partie suivie", DoLag));
            wrap.Children.Add(ActionButton("", "Texte", "Lire le texte d'une zone de l'écran", DoText));
            wrap.Children.Add(ActionButton("", "Vidéo", "Lancer ou arrêter l'enregistrement vidéo", DoRecord));
            sp.Children.Add(wrap);
            actionNote = Note();
            actionNote.Margin = new Thickness(0, 8, 0, 0);
            sp.Children.Add(actionNote);
            return Ui.Card(sp);
        }

        Border ActionButton(string glyph, string text, string tip, Action run)
        {
            var sp = new StackPanel { Margin = new Thickness(6, 9, 6, 8), Width = 58 };
            sp.Children.Add(Ui.Glyph(glyph, 17, Ui.Text));
            var t = Ui.Label(text, 11.5, Ui.Dim, FontWeights.Normal);
            t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 5, 0, 0);
            sp.Children.Add(t);
            var b = Ui.Button(sp, () =>
            {
                if (still) return;
                try { run(); } catch (Exception ex) { Say(actionNote, "Impossible : " + ex.Message, true); }
            }, Ui.Hover, Ui.Track, 10);
            b.Margin = new Thickness(0, 0, 6, 6);
            b.ToolTip = tip;
            return b;
        }

        void DoClip()
        {
            if (!CaptureApp.Capturer.BufferOn) { Say(actionNote, "Le tampon de clips est éteint : allume-le dans Capture.", true); return; }
            CaptureApp.Capturer.SaveClip();
            Say(actionNote, "Clip demandé à " + DateTime.Now.ToString("HH:mm:ss") + ".", false);
        }

        void DoShot()
        {
            ColisApp.Capture.Start(true, true, 0, true);
            Say(actionNote, "Capture de l'écran principal prise à " + DateTime.Now.ToString("HH:mm:ss") + ".", false);
        }

        void DoLag()
        {
            if (RustDiagApp.RustDiagPage.MarkNow()) Say(actionNote, "Lag signalé à " + DateTime.Now.ToString("HH:mm:ss") + ".", false);
            else Say(actionNote, "Aucune partie suivie : rien à signaler.", true);
        }

        void DoText()
        {
            CaptureApp.ScreenText.Read(true);
            Say(actionNote, "Trace la zone à lire sur l'écran.", false);
        }

        void DoRecord()
        {
            bool was = CaptureApp.Capturer.Recording;
            var t = CaptureApp.Capturer.ToggleRecord();
            Say(actionNote, was ? "Arrêt de la vidéo demandé." : "Lancement de la vidéo demandé.", false);
        }

        // ===================== Mes serveurs =====================

        StackPanel serverList;
        string armedStop;
        DateTime armedAt;

        public class SrvRow { public string Id, Name, Info; public bool Busy; }

        UIElement BuildServersPanel()
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.SectionTitle("MES SERVEURS"));
            serverList = new StackPanel();
            sp.Children.Add(new ScrollViewer { Content = serverList, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 190 });
            ShowServers(new List<SrvRow>());
            return Ui.Card(sp);
        }

        /// <summary>Serveurs allumés (ou en train de démarrer / s'arrêter), avec joueurs et mémoire.</summary>
        static List<SrvRow> ReadServers()
        {
            var res = new List<SrvRow>();
            List<ServeursApp.ServerEntry> all;
            lock (ServeursApp.Servers.Gate) all = ServeursApp.Servers.Data.Servers.ToList();
            foreach (var e in all)
            {
                var rt = ServeursApp.Servers.Rt(e.Id);
                var st = rt.State;
                if (st != ServeursApp.ServerState.Online && st != ServeursApp.ServerState.Starting && st != ServeursApp.ServerState.Stopping) continue;
                var players = rt.Players ?? rt.LogPlayers;
                string info = st == ServeursApp.ServerState.Starting ? "Démarrage…" : st == ServeursApp.ServerState.Stopping ? "Arrêt en cours…"
                            : players != null ? ServerPlayers(players.Count, e.MaxPlayers) : "En ligne";
                if (rt.Ram > 0) info += "  ·  " + ServeursApp.Servers.Gb(rt.Ram);
                res.Add(new SrvRow { Id = e.Id, Name = e.Name, Info = info, Busy = st != ServeursApp.ServerState.Online });
            }
            return res;
        }

        public static string ServerPlayers(int n, int max)
        {
            return n + (max > 0 ? "/" + max : "") + (n > 1 ? " joueurs" : " joueur");
        }

        void RefreshServers()
        {
            if (!Blocks.Shown(layout, Blocks.Serveurs)) return;
            Task.Run(() => { try { return ReadServers(); } catch { return new List<SrvRow>(); } })
                .ContinueWith(t => Ui_(() => ShowServers(t.Result)));
        }

        void ShowServers(List<SrvRow> rows)
        {
            serverList.Children.Clear();
            if (rows.Count == 0)
            {
                serverList.Children.Add(new TextBlock { Text = "Aucun serveur allumé.", Foreground = Ui.Dim, FontSize = 12.5 });
                return;
            }
            foreach (var row in rows)
            {
                var r = row;
                var g = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = r.Busy ? Orange : Ui.Green, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) });
                var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                mid.Children.Add(Ui.Label(r.Name, 13.5, Ui.Text, FontWeights.SemiBold));
                mid.Children.Add(Ui.Label(r.Info, 11.5, Ui.Dim, FontWeights.Normal));
                Grid.SetColumn(mid, 1); g.Children.Add(mid);
                if (!r.Busy)
                {
                    bool armed = armedStop == r.Id && (DateTime.Now - armedAt).TotalSeconds < 5;
                    var stop = Chip(armed ? "Confirmer l'arrêt" : "Arrêter", () => StopServer(r), armed, "Arrêt propre : le monde est sauvegardé avant");
                    stop.Margin = new Thickness(8, 0, 0, 0); stop.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(stop, 2); g.Children.Add(stop);
                }
                serverList.Children.Add(g);
            }
        }

        /// <summary>Deux clics : le premier arme (5 s), le second arrête proprement.</summary>
        void StopServer(SrvRow r)
        {
            if (still) return;
            if (armedStop != r.Id || (DateTime.Now - armedAt).TotalSeconds >= 5)
            {
                armedStop = r.Id; armedAt = DateTime.Now;
                RefreshServers();
                return;
            }
            armedStop = null;
            var e = ServeursApp.Servers.Find(r.Id);
            if (e == null) return;
            Task.Run(() => { try { return ServeursApp.Servers.Stop(e); } catch (Exception ex) { return ex.Message; } })
                .ContinueWith(t => Ui_(() =>
                {
                    if (!string.IsNullOrEmpty(t.Result)) Toast(new DiscordNotification { Title = "Serveur « " + r.Name + " »", Body = t.Result });
                    RefreshServers();
                }));
        }

        // ===================== Horloge et minuteur =====================

        TextBlock bigClock, dateText, timerText;
        TextBox timerBox;
        FrameworkElement timerSetup, timerStop;
        Border timerCard;
        DateTime? timerEnd;
        bool ringing;

        UIElement BuildTimerPanel()
        {
            var sp = new StackPanel();
            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition());
            bigClock = Ui.Label(DateTime.Now.ToString("HH:mm"), 30, Ui.Text, FontWeights.SemiBold);
            top.Children.Add(bigClock);
            dateText = Ui.Label(DateText(DateTime.Now), 12.5, Ui.Dim, FontWeights.Normal);
            dateText.VerticalAlignment = VerticalAlignment.Bottom; dateText.Margin = new Thickness(12, 0, 0, 6);
            Grid.SetColumn(dateText, 1); top.Children.Add(dateText);
            sp.Children.Add(top);

            timerText = Ui.Label("", 22, Ui.Text, FontWeights.SemiBold);
            timerText.Margin = new Thickness(0, 8, 0, 6); timerText.Visibility = Visibility.Collapsed;
            sp.Children.Add(timerText);

            var setup = new WrapPanel { Margin = new Thickness(0, 10, -6, -6) };
            foreach (var min in new[] { 5, 10, 15, 30 }) { int m = min; setup.Children.Add(Chip(m + " min", () => StartTimer(m * 60), false)); }
            timerBox = new TextBox
            {
                Width = 74, Background = Ui.Bg, Foreground = Ui.Text, BorderBrush = Ui.PanelLine, CaretBrush = Ui.Text, FontSize = 12.5,
                Padding = new Thickness(7, 4, 7, 4), Margin = new Thickness(0, 0, 6, 6), VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = "Une durée : 20 (minutes), 2:30, 1h15, 90s"
            };
            timerBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) { StartTimer(Countdown.Parse(timerBox.Text)); e.Handled = true; } };
            setup.Children.Add(timerBox);
            setup.Children.Add(Chip("Lancer", () => StartTimer(Countdown.Parse(timerBox.Text)), true));
            timerSetup = setup;
            sp.Children.Add(setup);

            var stop = Chip("Arrêter le minuteur", StopTimer, false);
            stop.HorizontalAlignment = HorizontalAlignment.Left; stop.Visibility = Visibility.Collapsed;
            timerStop = stop;
            sp.Children.Add(stop);
            timerCard = Ui.Card(sp);
            return timerCard;
        }

        static string DateText(DateTime d)
        {
            var s = d.ToString("dddd d MMMM", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"));
            return char.ToUpper(s[0]) + s.Substring(1);
        }

        void TickClock()
        {
            var now = DateTime.Now;
            bigClock.Text = now.ToString("HH:mm");
            dateText.Text = DateText(now);
            if (timerEnd == null) return;
            int left = (int)Math.Ceiling((timerEnd.Value - now).TotalSeconds);
            if (left <= 0) Ring(); else timerText.Text = Countdown.Format(left);
        }

        void StartTimer(int seconds)
        {
            if (seconds <= 0)
            {
                timerText.Text = "Durée non comprise"; timerText.Foreground = Orange; timerText.FontSize = 13; timerText.Visibility = Visibility.Visible;
                return;
            }
            timerEnd = DateTime.Now.AddSeconds(seconds);
            ringing = false;
            timerText.Text = Countdown.Format(seconds);
            ShowTimerState();
        }

        void StopTimer()
        {
            timerEnd = null; ringing = false;
            ShowTimerState();
        }

        void Ring()
        {
            timerEnd = null; ringing = true;
            ShowTimerState();
            if (still) return;
            Task.Run(() => { try { for (int i = 0; i < 3; i++) { Console.Beep(988, 180); Thread.Sleep(90); } } catch { } });
            Toast(new DiscordNotification { Title = "Minuteur", Body = "Le temps est écoulé." });
        }

        void ShowTimerState()
        {
            bool on = timerEnd != null;
            timerText.FontSize = 22;
            timerText.Foreground = ringing ? Orange : Ui.Text;
            if (ringing) timerText.Text = "Temps écoulé";
            timerText.Visibility = on || ringing ? Visibility.Visible : Visibility.Collapsed;
            timerSetup.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            timerStop.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            timerCard.BorderBrush = ringing ? Orange : Ui.PanelLine;
        }

        // ===================== Alertes =====================

        Border alertsStrip;
        WrapPanel alertsRow;

        public class AlertItem { public string Id, Title, Text; }

        FrameworkElement BuildAlertsStrip()
        {
            alertsRow = new WrapPanel();
            alertsStrip = new Border
            {
                Background = Ui.Panel, BorderBrush = Ui.PanelLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 8, 6, 2), Margin = new Thickness(0, 14, 0, 0), Child = alertsRow, Visibility = Visibility.Collapsed
            };
            return alertsStrip;
        }

        /// <summary>Les outils de MyDashboard dont l'état demande une action (les mêmes que la carte « À faire » de l'accueil).</summary>
        void RefreshAlerts()
        {
            if (still) return;
            if (!Blocks.Shown(layout, Blocks.Alertes)) { ShowAlerts(new List<AlertItem>()); return; }
            List<Module> mods;
            try { mods = Shell.Current.VisibleModules.Where(m => m.Id != "regie" && m.Id != "home").ToList(); } catch { return; }
            Task.Run(() =>
            {
                var res = new List<AlertItem>();
                foreach (var m in mods)
                {
                    try
                    {
                        var st = m.GetHomeStatus();
                        if (st != null && st.Kind == HomeStatus.Tone.Warn && !string.IsNullOrEmpty(st.Text)) res.Add(new AlertItem { Id = m.Id, Title = m.Title, Text = st.Text });
                    }
                    catch { }
                }
                return res;
            }).ContinueWith(t => Ui_(() => ShowAlerts(t.Result)));
        }

        void ShowAlerts(List<AlertItem> items)
        {
            alertsRow.Children.Clear();
            alertsStrip.Visibility = items.Count > 0 && Blocks.Shown(layout, Blocks.Alertes) ? Visibility.Visible : Visibility.Collapsed;
            foreach (var item in items)
            {
                var a = item;
                var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 5, 12, 5) };
                sp.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = Orange, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 8, 0) });
                sp.Children.Add(Ui.Label(a.Title + " : ", 12.5, Ui.Text, FontWeights.SemiBold));
                sp.Children.Add(Ui.Label(a.Text, 12.5, Ui.Dim, FontWeights.Normal));
                var b = Ui.Button(sp, () =>
                {
                    if (still) return;
                    try { Shell.Current.BringToFront(); Shell.Current.Navigate(a.Id); } catch { }
                }, Ui.Hover, Ui.Track, 8);
                b.Margin = new Thickness(0, 0, 6, 6);
                b.ToolTip = "Ouvrir " + a.Title + " dans MyDashboard";
                alertsRow.Children.Add(b);
            }
        }

        // ===================== Préréglages de volume =====================

        WrapPanel presetRow;
        TextBlock volumeNote;
        VolPreset naming;
        List<string> mutedForGame;

        UIElement BuildPresetRow()
        {
            var sp = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            presetRow = new WrapPanel { Margin = new Thickness(0, 0, -6, -6) };
            sp.Children.Add(presetRow);
            volumeNote = Note();
            volumeNote.Margin = new Thickness(0, 8, 0, 0);
            sp.Children.Add(volumeNote);
            RenderPresets();
            return sp;
        }

        void RenderPresets()
        {
            presetRow.Children.Clear();
            foreach (var preset in config.Presets.ToList())
            {
                var p = preset;
                if (p == naming) { presetRow.Children.Add(NameBox(p)); continue; }
                var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 5, 4, 5) };
                sp.Children.Add(Ui.Label(p.Name, 12, Ui.Text, FontWeights.SemiBold));
                var x = Ui.Glyph("", 9, Ui.Faint);
                x.Margin = new Thickness(8, 1, 4, 0); x.Cursor = Cursors.Hand; x.ToolTip = "Supprimer ce préréglage";
                x.Background = Brushes.Transparent;
                x.MouseLeftButtonDown += (s, e) => e.Handled = true;
                x.MouseLeftButtonUp += (s, e) => { e.Handled = true; config.Presets.Remove(p); SaveConfig(); RenderPresets(); };
                sp.Children.Add(x);
                var chip = Ui.Button(sp, () => ApplyPreset(p), Ui.Hover, Ui.Track, 8);
                chip.Margin = new Thickness(0, 0, 6, 6);
                chip.ToolTip = "Appliquer ces volumes (clic droit : renommer)";
                chip.MouseRightButtonUp += (s, e) => { naming = p; RenderPresets(); };
                presetRow.Children.Add(chip);
            }
            presetRow.Children.Add(Chip("+ Garder ces volumes", SavePreset, false, "Enregistre les volumes actuels comme préréglage"));
            presetRow.Children.Add(Chip(mutedForGame != null ? "Remettre le son des applis" : "Couper tout sauf le jeu", ToggleOnlyGame, mutedForGame != null,
                "Coupe le son de toutes les applis sauf le jeu suivi ; un second clic les remet"));
        }

        FrameworkElement NameBox(VolPreset p)
        {
            var box = new TextBox
            {
                Text = p.Name, Width = 130, Background = Ui.Bg, Foreground = Ui.Text, BorderBrush = Ui.Accent, CaretBrush = Ui.Text, FontSize = 12,
                Padding = new Thickness(7, 4, 7, 4), Margin = new Thickness(0, 0, 6, 6), MaxLength = 24
            };
            bool done = false;
            Action commit = () =>
            {
                if (done) return;
                done = true;
                var n = box.Text.Trim();
                if (n.Length > 0) p.Name = n;
                naming = null;
                SaveConfig();
                RenderPresets();
            };
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter || e.Key == Key.Escape) { e.Handled = true; commit(); } };
            box.LostKeyboardFocus += (s, e) => commit();
            box.Loaded += (s, e) => { box.Focus(); box.SelectAll(); };
            return box;
        }

        void SaveConfig() { if (!still) config.Save(); }

        void SavePreset()
        {
            if (still) return;
            var vols = new List<KeyValuePair<string, double>>();
            var muted = new List<string>();
            foreach (var a in apps.Values)
            {
                try { vols.Add(new KeyValuePair<string, double>(a.Data.Key, a.Data.Volume)); if (a.Data.Muted) muted.Add(a.Data.Key); } catch { }
            }
            var p = Presets.Capture(Presets.FreeName(config.Presets), mixer.MasterVolume, vols, muted);
            config.Presets.Add(p);
            naming = p;   // le nom se tape tout de suite
            SaveConfig();
            RenderPresets();
            Say(volumeNote, "Préréglage gardé : " + vols.Count + (vols.Count > 1 ? " applis" : " appli") + " et le volume général.", false);
        }

        void ApplyPreset(VolPreset p)
        {
            if (still) return;
            int n = 0;
            foreach (var t in Presets.Plan(p, apps.Values.Select(a => a.Data.Key).ToList()))
            {
                var row = apps.Values.FirstOrDefault(a => a.Data.Key == t.Key);
                if (row == null) continue;
                try
                {
                    if (t.Volume >= 0) row.Data.Volume = (float)t.Volume;
                    if (t.Mute != null) row.Data.Muted = t.Mute.Value;
                    n++;
                }
                catch { }
            }
            if (p.Master >= 0) { try { mixer.MasterVolume = (float)p.Master; } catch { } }
            mutedForGame = null;
            RefreshApps();
            RenderPresets();
            Say(volumeNote, "« " + p.Name + " » appliqué" + (n == 0 ? " (aucune de ses applis n'est ouverte : seul le volume général a changé)." : "."), false);
        }

        void ToggleOnlyGame()
        {
            if (still) return;
            if (mutedForGame != null)
            {
                foreach (var key in mutedForGame)
                {
                    var row = apps.Values.FirstOrDefault(a => a.Data.Key == key);
                    if (row != null) { try { row.Data.Muted = false; } catch { } }
                }
                mutedForGame = null;
                RefreshApps(); RenderPresets();
                Say(volumeNote, "Son des applis remis.", false);
                return;
            }
            RustDiagApp.RustDiagPage.LiveGame g = null;
            try { g = RustDiagApp.RustDiagPage.Snapshot(); } catch { }
            if (g == null || string.IsNullOrEmpty(g.Exe)) { Say(volumeNote, "Aucun jeu suivi en ce moment : rien n'a été coupé.", true); return; }
            var state = new List<KeyValuePair<string, bool>>();
            foreach (var a in apps.Values) { try { state.Add(new KeyValuePair<string, bool>(a.Data.Key, a.Data.Muted)); } catch { } }
            var cut = Presets.AllButGame(state, g.Exe);
            if (cut.Count == 0) { Say(volumeNote, "Le jeu ne fait pas de son pour l'instant, ou il est déjà seul : rien n'a été coupé.", true); return; }
            foreach (var key in cut)
            {
                var row = apps.Values.FirstOrDefault(a => a.Data.Key == key);
                if (row != null) { try { row.Data.Muted = true; } catch { } }
            }
            mutedForGame = cut;
            RefreshApps(); RenderPresets();
            Say(volumeNote, cut.Count + (cut.Count > 1 ? " applis coupées" : " appli coupée") + " (Discord compris s'il était ouvert). Reclique pour remettre le son.", false);
        }

        // ===================== Vocal : agir =====================

        StackPanel selfRow;
        Border micBtn, deafBtn, grantBtn;
        TextBlock micGlyph, deafGlyph, voiceNote;
        bool selfMute, selfDeaf;

        UIElement BuildSelfControls()
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            selfRow = new StackPanel { Orientation = Orientation.Horizontal };
            micGlyph = Ui.Glyph("", 15, Ui.Text);
            micBtn = Ui.Button(micGlyph, () => ToggleSelf(true), Ui.Hover, Ui.Track, 9);
            micBtn.Width = 44; micBtn.Height = 34; micBtn.Margin = new Thickness(0, 0, 6, 0);
            deafGlyph = Ui.Glyph("", 15, Ui.Text);
            deafBtn = Ui.Button(deafGlyph, () => ToggleSelf(false), Ui.Hover, Ui.Track, 9);
            deafBtn.Width = 44; deafBtn.Height = 34;
            selfRow.Children.Add(micBtn); selfRow.Children.Add(deafBtn);
            sp.Children.Add(selfRow);
            grantBtn = Chip("Autoriser le contrôle du vocal", Reauthorize, true,
                "Discord redemande ton accord, cette fois avec le droit de couper ton micro et de régler le volume des autres");
            grantBtn.HorizontalAlignment = HorizontalAlignment.Left; grantBtn.Margin = new Thickness(0, 8, 0, 0);
            sp.Children.Add(grantBtn);
            voiceNote = Note();
            voiceNote.Margin = new Thickness(0, 6, 0, 0);
            sp.Children.Add(voiceNote);
            ShowSelfVoice(false, false);
            RefreshSelfControls();
            return sp;
        }

        /// <summary>Boutons micro et casque : visibles une fois connecté à Discord ; le bouton d'autorisation tant que le droit manque.</summary>
        void RefreshSelfControls()
        {
            if (selfRow == null) return;
            bool ready = still || (discord != null && discord.Ready);
            bool write = still || (discord != null && discord.CanWrite);
            selfRow.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
            grantBtn.Visibility = ready && !write ? Visibility.Visible : Visibility.Collapsed;
            if (!ready) Say(voiceNote, null, false);
        }

        void ShowSelfVoice(bool mute, bool deaf)
        {
            selfMute = mute; selfDeaf = deaf;
            micGlyph.Foreground = mute || deaf ? Ui.Red : Ui.Text;
            deafGlyph.Foreground = deaf ? Ui.Red : Ui.Text;
            micBtn.ToolTip = mute ? "Ton micro est coupé : cliquer pour le remettre" : "Couper ton micro";
            deafBtn.ToolTip = deaf ? "Ton casque est coupé : cliquer pour le remettre" : "Couper ton casque (tu n'entends plus personne)";
        }

        void ToggleSelf(bool mic)
        {
            if (still) return;
            var d = discord;
            if (d == null || !d.Ready) { Say(voiceNote, "Discord n'est pas connecté.", true); return; }
            if (!d.CanWrite) { Say(voiceNote, "Il manque l'accord de Discord : clique sur « Autoriser le contrôle du vocal ».", true); return; }
            bool target = mic ? !selfMute : !selfDeaf;
            Task.Run(() => mic ? d.SetSelf(target, null) : d.SetSelf(null, target)).ContinueWith(t => Ui_(() =>
            {
                if (discord != d) return;
                if (t.Result != null) { Say(voiceNote, "Discord a refusé : " + t.Result, true); return; }
                Say(voiceNote, null, false);
                // Discord renvoie aussi le nouvel état ; on l'affiche sans l'attendre
                if (mic) ShowSelfVoice(target, selfDeaf); else ShowSelfVoice(selfMute, target);
            }));
        }

        void Reauthorize()
        {
            if (still) return;
            config.RefreshToken = ""; config.Scopes = "";
            config.Save();
            Say(voiceNote, "Valide la fenêtre d'autorisation qui s'ouvre dans Discord.", false);
            StartDiscord();
        }

        /// <summary>Ligne d'une personne + réglage de son volume (0 à 200 %, pour moi seulement), déplié au clic.</summary>
        FrameworkElement BuildMemberBox(MemberRow row, Grid line, string id)
        {
            var box = new StackPanel { Margin = line.Margin };
            line.Margin = new Thickness(0);
            line.Background = Brushes.Transparent;
            line.Cursor = Cursors.Hand;
            var extra = new Grid { Visibility = Visibility.Collapsed, Margin = new Thickness(46, 4, 0, 4) };
            extra.ColumnDefinitions.Add(new ColumnDefinition());
            extra.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            extra.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            row.Vol = new VolumeBar();
            row.Vol.Value = 0.5;
            row.VolPct = Ui.Label("100 %", 12, Ui.Dim, FontWeights.Normal);
            row.VolPct.HorizontalAlignment = HorizontalAlignment.Right; row.VolPct.VerticalAlignment = VerticalAlignment.Center;
            row.Vol.ValueChanged += v => { int pct = (int)Math.Round(v * 200); row.VolPct.Text = pct + " %"; QueueUser(id, pct, null); };
            extra.Children.Add(row.Vol);
            Grid.SetColumn(row.VolPct, 1); extra.Children.Add(row.VolPct);
            var cutGlyph = Ui.Glyph("", 13, Ui.Dim);
            var cut = Ui.Button(cutGlyph, () =>
            {
                row.LocalMute = !row.LocalMute;
                cutGlyph.Foreground = row.LocalMute ? Ui.Red : Ui.Dim;
                row.Vol.Muted = row.LocalMute;
                QueueUser(id, null, row.LocalMute);
            }, Brushes.Transparent, Ui.Hover, 7);
            cut.Width = 26; cut.Height = 24; cut.HorizontalAlignment = HorizontalAlignment.Right;
            cut.ToolTip = "Ne plus entendre cette personne (pour toi seulement)";
            Grid.SetColumn(cut, 2); extra.Children.Add(cut);
            row.Extra = extra;
            line.MouseLeftButtonUp += (s, e) =>
            {
                if (still) return;
                if (discord == null || id == discord.SelfId) return;
                if (!discord.CanWrite) { Say(voiceNote, "Pour régler le volume de quelqu'un, clique d'abord sur « Autoriser le contrôle du vocal ».", true); return; }
                extra.Visibility = extra.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            };
            line.ToolTip = "Cliquer pour régler son volume";
            box.Children.Add(line);
            box.Children.Add(extra);
            return box;
        }

        // Les réglages glissés arrivent par dizaines : on n'envoie à Discord que le dernier de chaque personne, un à la fois.
        class UserChange { public int? Volume; public bool? Mute; }
        readonly Dictionary<string, UserChange> userQueue = new Dictionary<string, UserChange>();
        bool userSending;

        void QueueUser(string id, int? volume, bool? mute)
        {
            var d = discord;
            if (still || d == null) return;
            lock (userQueue)
            {
                UserChange c;
                if (!userQueue.TryGetValue(id, out c)) userQueue[id] = c = new UserChange();
                if (volume != null) c.Volume = volume;
                if (mute != null) c.Mute = mute;
                if (userSending) return;
                userSending = true;
            }
            Task.Run(() =>
            {
                while (true)
                {
                    string key; UserChange c;
                    lock (userQueue)
                    {
                        if (userQueue.Count == 0) { userSending = false; return; }
                        key = userQueue.Keys.First(); c = userQueue[key]; userQueue.Remove(key);
                    }
                    var err = d.SetUser(key, c.Volume, c.Mute);
                    if (err != null) Ui_(() => Say(voiceNote, "Discord a refusé : " + err, true));
                    Thread.Sleep(120);
                }
            });
        }

        // ===================== Réglages : les blocs =====================

        /// <summary>Colonne « Blocs » des réglages : afficher, colonne, ordre, taille. Travaille sur une copie rendue par <paramref name="result"/>.</summary>
        FrameworkElement BuildBlockSettings(out Func<List<BlockPlace>> result)
        {
            var work = layout.Select(b => new BlockPlace { Id = b.Id, Col = b.Col, Hidden = b.Hidden, Big = b.Big }).ToList();
            var host = new StackPanel { Width = 336 };
            Action draw = null;
            draw = () =>
            {
                host.Children.Clear();
                var title = Ui.SectionTitle("BLOCS DU TABLEAU"); title.Margin = new Thickness(0, 0, 0, 6);
                host.Children.Add(title);
                host.Children.Add(new TextBlock
                {
                    Text = "Choisis ce qui s'affiche, de quel côté et dans quel ordre. Les streams restent au centre, les alertes en bas.",
                    TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12, Margin = new Thickness(0, 0, 0, 10)
                });
                for (int col = 0; col <= 2; col++)
                {
                    List<BlockPlace> list = col < 2
                        ? work.Where(b => Blocks.Movable(b.Id) && b.Col == col).ToList()
                        : work.Where(b => !Blocks.Movable(b.Id)).ToList();
                    if (list.Count == 0) continue;
                    var head = Ui.Label(col == 0 ? "Colonne de gauche" : col == 1 ? "Colonne de droite" : "Places fixes", 11.5, Ui.Faint, FontWeights.SemiBold);
                    head.Margin = new Thickness(0, 6, 0, 6);
                    host.Children.Add(head);
                    foreach (var place in list)
                    {
                        var b = place;
                        var line = new Grid { Margin = new Thickness(0, 0, 0, 5) };
                        line.ColumnDefinitions.Add(new ColumnDefinition());
                        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        var name = Ui.Label((b.Hidden ? "" : "✓  ") + Blocks.Title(b.Id), 13, b.Hidden ? Ui.Faint : Ui.Text, FontWeights.Normal);
                        name.Margin = new Thickness(10, 6, 10, 6);
                        var show = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.5), Background = Ui.Bg, BorderBrush = b.Hidden ? Ui.PanelLine : Ui.Accent, Child = name, Cursor = Cursors.Hand, ToolTip = b.Hidden ? "Afficher ce bloc" : "Cacher ce bloc" };
                        show.MouseLeftButtonUp += (s, e) => { b.Hidden = !b.Hidden; draw(); };
                        line.Children.Add(show);
                        var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 0, 0) };
                        if (Blocks.Movable(b.Id))
                        {
                            if (Blocks.Grows(b.Id))
                            {
                                var big = Ui.IconButton("", () => { b.Big = !b.Big; draw(); }, b.Big ? "Taille normale" : "Deux fois plus haut que les autres blocs qui s'étirent");
                                ((TextBlock)big.Child).Foreground = b.Big ? Ui.Accent : Ui.Dim;
                                tools.Children.Add(big);
                            }
                            tools.Children.Add(Ui.IconButton("", () => { Blocks.Move(work, b.Id, -1); draw(); }, "Monter"));
                            tools.Children.Add(Ui.IconButton("", () => { Blocks.Move(work, b.Id, 1); draw(); }, "Descendre"));
                            tools.Children.Add(Ui.IconButton(b.Col == 0 ? "" : "", () => { Blocks.SetCol(work, b.Id, b.Col == 0 ? 1 : 0); draw(); }, b.Col == 0 ? "Passer à droite" : "Passer à gauche"));
                        }
                        Grid.SetColumn(tools, 1); line.Children.Add(tools);
                        host.Children.Add(line);
                    }
                }
                var reset = Ui.TextButton("Remettre la disposition d'origine", () => { work.Clear(); work.AddRange(Blocks.Normalize(null)); draw(); }, false);
                reset.HorizontalAlignment = HorizontalAlignment.Left; reset.Margin = new Thickness(0, 10, 0, 0);
                host.Children.Add(reset);
            };
            draw();
            result = () => work;
            return host;
        }

        // ===================== Démo (rendus et tests) =====================

        void LoadDemoBlocks()
        {
            ShowGame(new RustDiagApp.RustDiagPage.LiveGame
            {
                Game = "Rust", Exe = "RustClient", Started = DateTime.Now.AddMinutes(-72), Lags = 2,
                Last = new RustDiagApp.Sample { HasNet = true, NetMs = 34, BoxMs = 2, HasGpu = true, Gpu = 91, GpuC = 71, RamFreeMo = 6300 }
            }, 83, true);
            ShowServers(new List<SrvRow>
            {
                new SrvRow { Id = "a", Name = "Valheim des potes", Info = ServerPlayers(3, 10) + "  ·  2,4 Go" },
                new SrvRow { Id = "b", Name = "Zomboid B42", Info = "Démarrage…", Busy = true },
            });
            ShowAlerts(new List<AlertItem>
            {
                new AlertItem { Id = "disques", Title = "Santé des disques", Text = "D: va lâcher" },
                new AlertItem { Id = "pcajour", Title = "PC à Jour", Text = "PC qui se fige : étape 2 sur 6 à faire" },
            });
            Say(actionNote, "Clip demandé à 21:47:12.", false);
            if (config.Presets.Count == 0)
            {
                config.Presets.Add(new VolPreset { Name = "En jeu" });
                config.Presets.Add(new VolPreset { Name = "Stream" });
                RenderPresets();
            }
            ShowSelfVoice(false, false);
            RefreshSelfControls();
        }
    }
}
