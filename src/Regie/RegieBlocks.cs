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
using System.Windows.Threading;

namespace MyDashboard.RegieApp
{
    /// <summary>
    /// Les blocs ajoutés au tableau : partie en cours, actions, serveurs, horloge et minuteur, alertes,
    /// préréglages de volume, contrôles du vocal. Et la mise en place des blocs (ordre, colonne, cachés).
    /// </summary>
    public partial class RegieBoard
    {
        static readonly Brush Orange = new SolidColorBrush(Ui.Rgb(0xFB, 0xBF, 0x24));

        // ===================== Petites briques =====================

        class Stat { public TextBlock Value; public Border Box; }

        static Stat MakeStat(string label)
        {
            var s = new Stat();
            var sp = new StackPanel();
            s.Value = Ui.Label("—", 15, Ui.Text, FontWeights.SemiBold);
            sp.Children.Add(new Viewbox { Child = s.Value, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left });
            // trop long pour la case : le texte rétrécit au lieu d'être coupé
            s.Value.TextTrimming = TextTrimming.None;
            var name = Ui.Label(label, 10.5, Ui.Dim, FontWeights.Normal); name.TextTrimming = TextTrimming.None;
            sp.Children.Add(new Viewbox { Child = name, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left });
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
            var b = Ui.Button(t, click, accent ? Ui.Accent : Ui.Hover, accent ? Ui.AccentHover : Ui.Track, 8);
            b.Margin = new Thickness(0, 0, 6, 6);
            if (tip != null) b.ToolTip = tip;
            return b;
        }

        /// <summary>Premier clic : « texte » demande confirmation (4 s) ; second clic : c'est fait. Rend l'action à brancher sur le clic.</summary>
        static Action TwoClicks(TextBlock label, string question, Action run)
        {
            DispatcherTimer timer = null;
            return () =>
            {
                if (timer != null) { timer.Stop(); timer = null; run(); return; }
                string text = label.Text; var font = label.FontFamily; double size = label.FontSize; var color = label.Foreground;
                label.Text = question; label.FontFamily = Ui.Font; label.FontSize = Math.Max(11, size); label.Foreground = Orange;
                var t = timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                t.Tick += (s, e) => { t.Stop(); timer = null; label.Text = text; label.FontFamily = font; label.FontSize = size; label.Foreground = color; };
                t.Start();
            };
        }

        static Border ConfirmChip(string text, string question, Action click, string tip)
        {
            Action press = null;
            var b = Chip(text, () => press(), false, tip);
            press = TwoClicks((TextBlock)b.Child, question, click);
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
        SparkView pingSpark, tempSpark;
        Stat stPing, stBox, stGpu, stGpuC, stCpuC, stRam;

        UIElement BuildGamePanel()
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.SectionTitle("PARTIE EN COURS"));
            gameTitle = Ui.Label("Aucune partie suivie", 15, Ui.Text, FontWeights.SemiBold);
            sp.Children.Add(gameTitle);
            gameSub = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12, Margin = new Thickness(0, 3, 0, 0) };
            sp.Children.Add(Part("partie.detail", gameSub));
            gameStats = new UniformGrid { Columns = 3, Margin = new Thickness(0, 10, -6, -6) };
            stPing = MakeStat("Internet"); stBox = MakeStat("Box"); stGpu = MakeStat("Graphique");
            stGpuC = MakeStat("T° graph."); stCpuC = MakeStat("T° proc."); stRam = MakeStat("RAM libre");
            var statKeys = new[] { "partie.ping", "partie.box", "partie.gpu", "partie.gpuc", "partie.cpuc", "partie.ram" };
            var statList = new[] { stPing, stBox, stGpu, stGpuC, stCpuC, stRam };
            for (int i = 0; i < statList.Length; i++) gameStats.Children.Add(Part(statKeys[i], statList[i].Box));
            sp.Children.Add(gameStats);
            // petites courbes : les dernières mesures, pour voir un pic et pas seulement une valeur
            pingSpark = MakeSpark(); sp.Children.Add(Part("partie.courbeping", pingSpark.Box));
            tempSpark = MakeSpark(); sp.Children.Add(Part("partie.courbetemp", tempSpark.Box));
            ShowGame(null, -1, false);
            return Ui.Card(sp);
        }

        void RefreshGame()
        {
            RustDiagApp.RustDiagPage.LiveGame g = null;
            double cpu = -1;
            try { g = RustDiagApp.RustDiagPage.Snapshot(); } catch { }
            GameSeen(g);
            WatchPageGames();
            PickLayout(g != null, g != null && g.Exe != null ? new[] { g.Exe }.Concat(runningGames) : runningGames);   // la page de ce jeu, « en jeu », ou celle d'avant
            if (g != null) { try { var sn = MonPcApp.Sensors.Latest(); if (sn != null) cpu = sn.CpuTemp; } catch { } }
            liveGame = g; liveCpuTemp = cpu;
            if (!Blocks.Shown(layout, Blocks.Partie)) return;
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
                pingSpark.Box.Visibility = Visibility.Collapsed; tempSpark.Box.Visibility = Visibility.Collapsed;
                return;
            }
            int lost = Spark.Lost(g.Pings);
            double worst = Spark.Worst(g.Pings);
            ShowSpark(pingSpark, g.Pings, lost > 0 ? Ui.Red : worst >= 150 ? Orange : Ui.Accent,
                "Ping : " + g.Pings.Count + " dernières mesures  ·  pire " + Math.Round(worst) + " ms" + (lost == 0 ? "" : lost == 1 ? "  ·  1 perdue" : "  ·  " + lost + " perdues"));
            double hot = Spark.Worst(g.Temps);
            int heat = GameText.TempLevel(hot, false);
            ShowSpark(tempSpark, g.Temps, heat >= 2 ? Ui.Red : heat == 1 ? Orange : Ui.Green,
                "Carte graphique : " + g.Temps.Count + " dernières mesures  ·  max " + Math.Round(hot) + " °C");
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
            wrap.Children.Add(Part("actions.clip", ActionButton("", "Clip", "Garder les dernières secondes (tampon de clips de Capture)", DoClip)));
            wrap.Children.Add(Part("actions.capture", ActionButton("", "Capture", "Capture de l'écran principal", DoShot)));
            wrap.Children.Add(Part("actions.lag", ActionButton("", "Ça lag", "Signaler un lag dans la partie suivie", DoLag)));
            wrap.Children.Add(Part("actions.texte", ActionButton("", "Texte", "Lire le texte d'une zone de l'écran", DoText)));
            wrap.Children.Add(Part("actions.video", ActionButton("", "Vidéo", "Lancer ou arrêter l'enregistrement vidéo", DoRecord)));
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
        /// <summary>Les applis coupées par « Couper tout sauf le jeu » (null = aucune). Gardées dans les réglages : fermer MyDashboard ne les fait pas oublier.</summary>
        List<string> mutedForGame
        {
            get { return config.MutedForGame != null && config.MutedForGame.Count > 0 ? config.MutedForGame : null; }
            set { config.MutedForGame = value ?? new List<string>(); SaveConfig(); }
        }

        /// <summary>Remet le son de ce qui a été coupé. Une appli fermée entre-temps le retrouvera à son retour (Windows la garde coupée).</summary>
        void UnmuteAfterGame()
        {
            var cut = mutedForGame;
            if (cut == null || still) return;
            if (config.UnmuteLater == null) config.UnmuteLater = new List<string>();
            foreach (var key in cut)
            {
                AppRow row;
                if (apps.TryGetValue(key, out row)) { try { row.Data.Muted = false; } catch { } }
                else if (!config.UnmuteLater.Contains(key, StringComparer.OrdinalIgnoreCase)) config.UnmuteLater.Add(key);
            }
            mutedForGame = null;
        }

        /// <summary>Une appli vient d'apparaître : si elle attendait qu'on lui remette le son, c'est fait.</summary>
        void UnmuteReturned(AppAudio a)
        {
            if (still || config.UnmuteLater == null || config.UnmuteLater.RemoveAll(k => string.Equals(k, a.Key, StringComparison.OrdinalIgnoreCase)) == 0) return;
            try { a.Muted = false; } catch { }
            SaveConfig();
        }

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
                var del = TwoClicks(x, "Supprimer ?", () => { config.Presets.Remove(p); SaveConfig(); RenderPresets(); });
                x.MouseLeftButtonUp += (s, e) => { e.Handled = true; del(); };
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
            box.Loaded += (s, e) => { WantKeyboard(); box.Focus(); box.SelectAll(); };
            return box;
        }

        void SaveConfig() { ShowSaved(still || config.Save()); }

        TextBlock savedMark;
        public string SavedText { get { return savedMark == null ? "" : savedMark.Text; } }

        /// <summary>Dans l'en-tête de « Organiser » : dit que le changement est écrit sur le disque, ou qu'il n'a pas pu l'être.</summary>
        void ShowSaved(bool ok)
        {
            if (savedMark == null || !editing) return;
            savedMark.Text = ok ? "✓ Enregistré " + DateTime.Now.ToString("HH:mm") : "Pas enregistré";
            savedMark.ToolTip = ok ? "Chaque changement s'enregistre tout seul" : "Le fichier des réglages est occupé ou protégé. Le prochain changement réessaiera.";
            savedMark.Foreground = ok ? new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99)) : Ui.Red;
            // bien visible au moment du changement, puis discret
            savedMark.BeginAnimation(OpacityProperty, ok && !still ? new System.Windows.Media.Animation.DoubleAnimation(1, 0.5, TimeSpan.FromSeconds(1.2)) { BeginTime = TimeSpan.FromSeconds(1.5) } : null);
        }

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
            mixOn = ""; glider.Clear();
            UnmuteAfterGame();   // d'abord tout remettre, puis les volumes du préréglage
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
            RefreshApps();
            RenderPresets();
            Say(volumeNote, "« " + p.Name + " » appliqué" + (n == 0 ? " (aucune de ses applis n'est ouverte : seul le volume général a changé)." : "."), false);
        }

        void ToggleOnlyGame()
        {
            if (still) return;
            if (mutedForGame != null)
            {
                UnmuteAfterGame();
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
            selfRow.Children.Add(BuildResetVolumes());
            sp.Children.Add(Part("vocal.boutons", selfRow));
            sp.Children.Add(Part("vocal.bandeau", BuildMutedBanner()));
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
            if (resetVol != null) resetVol.Visibility = ready && write ? Visibility.Visible : Visibility.Collapsed;
            if (!ready) Say(voiceNote, null, false);
            ShowMutedBanner();
        }

        void ShowSelfVoice(bool mute, bool deaf)
        {
            selfMute = mute; selfDeaf = deaf;
            micGlyph.Foreground = mute || deaf ? Ui.Red : Ui.Text;
            deafGlyph.Foreground = deaf ? Ui.Red : Ui.Text;
            micBtn.ToolTip = mute ? "Ton micro est coupé : cliquer pour le remettre" : "Couper ton micro";
            ShowMutedBanner();
            deafBtn.ToolTip = deaf ? "Ton casque est coupé : cliquer pour le remettre" : "Couper ton casque (tu n'entends plus personne)";
        }

        void ToggleSelf(bool mic, bool fromKey = false)
        {
            if (still) return;
            var d = discord;
            Action<string> bad = text => { Say(voiceNote, text, true); if (fromKey) KeySay("Régie : " + text); };
            if (d == null || !d.Ready) { bad("Discord n'est pas connecté."); return; }
            if (!d.CanWrite) { bad("Il manque l'accord de Discord : clique sur « Autoriser le contrôle du vocal » dans la Régie."); return; }
            bool target = mic ? !selfMute : !selfDeaf;
            Task.Run(() => mic ? d.SetSelf(target, null) : d.SetSelf(null, target)).ContinueWith(t => Ui_(() =>
            {
                if (discord != d) return;
                if (t.Result != null) { bad("Discord a refusé : " + t.Result); return; }
                Say(voiceNote, null, false);
                if (fromKey) KeySay(mic ? (target ? "Micro coupé" : "Micro remis") : (target ? "Casque coupé" : "Casque remis"));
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
            var cutGlyph = row.Cut = Ui.Glyph("", 13, Ui.Dim);
            var cut = Ui.Button(cutGlyph, () =>
            {
                row.LocalMute = !row.LocalMute;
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
            line.ToolTip = "Clic : régler son volume. Clic droit : le baisser quelques minutes";
            line.MouseRightButtonUp += (s, e) => { e.Handled = true; HushUser(id); };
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
            if (volume != null && !hushing)
            {
                RememberVolume(id, volume.Value);
                if (config.Hushed.Remove(id)) hushUntil.Remove(id);   // réglé à la main : il ne reviendra pas tout seul
            }
            MemberRow shown;
            if (members.TryGetValue(id, out shown) && shown.Data != null)
            {
                // le grand bloc et les petits widgets montrent le même volume
                if (volume != null) { shown.Data.Volume = volume.Value; if (!shown.Vol.Dragging) { shown.Vol.Value = volume.Value / 200.0; shown.VolPct.Text = volume.Value + " %"; } }
                if (mute != null) { shown.LocalMute = mute.Value; shown.Vol.Muted = mute.Value; shown.Cut.Foreground = mute.Value ? Ui.Red : Ui.Dim; }
                VoiceChanged();
            }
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

        // ===================== Démo (rendus et tests) =====================

        void LoadDemoBlocks()
        {
            ShowGame(new RustDiagApp.RustDiagPage.LiveGame
            {
                Game = "Rust", Exe = "RustClient", Started = DateTime.Now.AddMinutes(-72), Lags = 2,
                Temps = Enumerable.Range(0, 60).Select(i => 66.0 + i / 12.0 + (i * 5 % 3)).ToList(),
                Pings = Enumerable.Range(0, 60).Select(i => i == 41 ? 143.0 : i == 42 ? 96.0 : 31.0 + (i * 7 % 9)).ToList(),
                Last = new RustDiagApp.Sample { HasNet = true, NetMs = 34, BoxMs = 2, HasGpu = true, Gpu = 91, GpuC = 71, RamFreeMo = 6300 }
            }, 83, true);
            LoadDemoMore();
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
            RefreshSelfControls();
            ShowSelfVoice(true, false);   // la démo montre le bandeau « micro coupé »
        }
    }
}
