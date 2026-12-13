using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.RustDiagApp
{
    /// <summary>
    /// La page « Pourquoi ça lag ? » : en haut le bilan « Vérifier maintenant », puis le suivi de la partie en cours
    /// (mesures en direct, courbes) et un verdict par lag signalé.
    /// </summary>
    public partial class RustDiagPage : Grid
    {
        public const int HotkeyId = 0x5253;
        public const string DefaultKey = "Ctrl+F9";
        public static string KeyCombo { get { return Hotkeys.Stored("rust", DefaultKey); } }
        /// <summary>« Ctrl + F9 », ou « » sans raccourci.</summary>
        static string KeyText { get { var c = KeyCombo; return c.Length == 0 ? "" : Hotkeys.Display(c); } }
        static string WithKey(string t) { return KeyText.Length == 0 ? t : t + "   " + KeyText; }
        public static RustDiagPage Live;

        /// <summary>La partie suivie en ce moment, pour la Régie : null hors partie.</summary>
        public class LiveGame { public string Game, Exe; public DateTime Started; public Sample Last; public int Lags;
            /// <summary>Ping Internet des deux dernières minutes, du plus ancien au plus récent ; -1 = mesure perdue.</summary>
            public List<double> Pings = new List<double>();
            /// <summary>Température de la carte graphique sur les mêmes mesures.</summary>
            public List<double> Temps = new List<double>(); }

        public static LiveGame Snapshot()
        {
            var p = Live;
            if (p == null || !p.recording) return null;
            var g = new LiveGame { Game = p.GameName, Exe = p.sampler.GameExe, Started = p.started, Last = p.samples.LastOrDefault(), Lags = p.drops.Count };
            for (int i = Math.Max(0, p.samples.Count - 60); i < p.samples.Count; i++) { var s = p.samples[i]; if (s.HasNet) g.Pings.Add(s.NetLost > 0 ? -1 : s.NetMs); if (s.HasGpu && s.GpuC > 0) g.Temps.Add(s.GpuC); }
            return g;
        }

        /// <summary>« Ça lag là » demandé d'ailleurs (bouton de la Régie). Faux s'il n'y a pas de partie suivie.</summary>
        public static bool MarkNow()
        {
            var p = Live;
            if (p == null || !p.recording) return false;
            p.Mark();
            return true;
        }

        /// <summary>Nouveau raccourci choisi (ici ou dans les Réglages).</summary>
        public static void SetKey(string combo)
        {
            Hotkeys.Store("rust", combo);
            var p = Live;
            if (p == null) return;
            if (p.recording) { p.UnregisterKey(); p.RegisterKey(); }
            p.markText.Text = WithKey("Ça lag là");
            p.RenderDrops();
            p.UpdateHeader();
        }

        /// <summary>Un 2e appui moins de 30 s après le précédent prolonge le même lag au lieu d'en créer un autre.</summary>
        const int MergeSeconds = 30;
        /// <summary>On réagit toujours un peu après le lag : on analyse les 20 secondes qui précèdent l'appui.</summary>
        const int LookBack = 20;

        readonly bool still;
        readonly Sampler sampler = new Sampler();
        NetWatch net;
        DateTime lastSample = DateTime.Now;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        readonly List<Sample> samples = new List<Sample>();
        readonly List<Drop> drops = new List<Drop>();
        readonly Chart chart = new Chart { Height = 170 };
        readonly StackPanel dropList = new StackPanel(), checkBox = new StackPanel(), liveBox = new StackPanel();
        readonly TextBlock title, status;
        readonly Border warning;
        readonly Button markBtn, checkBtn;
        readonly TextBlock markText;
        readonly Tile gpu = new Tile("Carte graphique"), vram = new Tile("Mémoire vidéo"), main = new Tile("Fil principal du jeu"),
                      ram = new Tile("RAM disponible"), temp = new Tile("Température graphique"), other = new Tile("Autre logiciel le plus actif"),
                      inet = new Tile("Ping Internet"), box = new Tile("Ping box");
        Recorder recorder;
        DateTime started;
        bool busy, recording, hotkey, hotkeyTried, watching, checking;
        string pendingMark = "", gameName;
        CheckResult lastCheck;
        System.Threading.CancellationTokenSource checkCancel;

        public bool Recording { get { return recording; } }
        public string GameName { get { return gameName ?? "jeu"; } }

        public RustDiagPage(bool still)
        {
            this.still = still;
            if (!still) Live = this;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            try { Resources.Add(typeof(ScrollBar), new Style(typeof(ScrollBar), (Style)Application.Current.FindResource("ThinScroll"))); } catch { }
            if (!still) CopyOldRecordings();
            Margin = new Thickness(28, 22, 28, 20);
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());

            // en-tête : icône, titre (état), boutons
            var head = new Grid { Margin = new Thickness(0, 0, 0, 16) };
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            var tile = MyDashboard.Ui.GlyphTile("\uE9D9", 42, 19, 13, null);
            tile.VerticalAlignment = VerticalAlignment.Center;
            left.Children.Add(tile);
            var titles = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            title = RUi.Text("Pourquoi ça lag ?", 21, "Text", FontWeights.Bold);
            status = RUi.Text(" ", 12.5, "SubText");
            status.Margin = new Thickness(0, 1, 0, 0);
            titles.Children.Add(title); titles.Children.Add(status);
            left.Children.Add(titles);
            head.Children.Add(left);

            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            right.Children.Add(MyDashboard.Ui.Button("Ghost", MyDashboard.Ui.IconLabel("\uE8B7", "Enregistrements"), () =>
            {
                Directory.CreateDirectory(Recorder.Folder);
                try { Process.Start("explorer.exe", "\"" + Recorder.Folder + "\""); } catch { }
            }));
            checkBtn = MyDashboard.Ui.Button("Ghost", MyDashboard.Ui.IconLabel("\uE721", "Vérifier maintenant"), StartCheck);
            checkBtn.Margin = new Thickness(10, 0, 0, 0);
            right.Children.Add(checkBtn);
            var keyBox = new HotkeyBox(KeyCombo, DefaultKey, HotkeyId, v => { if (!still) SetKey(v); }, true, true);
            keyBox.VerticalAlignment = VerticalAlignment.Center; keyBox.Margin = new Thickness(12, 0, 0, 0);
            keyBox.ToolTip = "Touche pour signaler un lag sans quitter le jeu";
            right.Children.Add(keyBox);
            markText = new TextBlock { Text = WithKey("Ça lag là") };
            markBtn = MyDashboard.Ui.Button("Primary", markText, Mark);
            markBtn.Margin = new Thickness(10, 0, 0, 0);
            markBtn.IsEnabled = false;
            right.Children.Add(markBtn);
            Grid.SetColumn(right, 1);
            head.Children.Add(right);
            Children.Add(head);

            // le reste défile
            var body = new StackPanel();
            var warnText = RUi.Text("Wallpaper Engine est ouvert. Quitte-le avant de jouer : un fond d'écran animé prend de la carte graphique.", 12.5, "Text");
            warning = new Border { Background = RUi.Color("#33F59E0B"), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 9, 14, 9), Margin = new Thickness(0, 0, 0, 12), Child = warnText, Visibility = Visibility.Collapsed };
            body.Children.Add(warning);
            body.Children.Add(checkBox);

            var tiles = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, -10, 0) };
            foreach (var x in new[] { gpu, vram, main, inet, ram, temp, other, box }) tiles.Children.Add(x.Root);
            liveBox.Children.Add(tiles);
            var chartBox = new StackPanel();
            var legend = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            string[] names = { "Carte graphique", "Fil principal du jeu", "Mémoire vidéo" };
            for (int i = 0; i < names.Length; i++)
            {
                legend.Children.Add(new Border { Width = 12, Height = 3, CornerRadius = new CornerRadius(2), Background = RUi.Color(Chart.Colors[i]), Margin = new Thickness(i == 0 ? 0 : 16, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
                legend.Children.Add(RUi.Text(names[i], 11.5, "SubText"));
            }
            legend.Children.Add(new Border { Width = 12, Height = 10, Background = RUi.Color("#55EF4444"), Margin = new Thickness(16, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            legend.Children.Add(RUi.Text("Lag signalé", 11.5, "SubText"));
            legend.Children.Add(new Border { Width = 3, Height = 10, Background = RUi.Color("#F87171"), Margin = new Thickness(16, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            legend.Children.Add(RUi.Text("Ping perdu", 11.5, "SubText"));
            chartBox.Children.Add(legend);
            chart.Samples = samples; chart.Drops = drops;
            chartBox.Children.Add(chart);
            liveBox.Children.Add(RUi.Card(chartBox, new Thickness(0, 0, 0, 14)));
            liveBox.Visibility = Visibility.Collapsed;
            body.Children.Add(liveBox);
            body.Children.Add(dropList);
            body.Children.Add(historyBox);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body, Padding = new Thickness(0, 0, 6, 0) };
            Grid.SetRow(scroll, 1);
            Children.Add(scroll);

            RenderCheck();
            RenderDrops();
            UpdateHeader();
            timer.Tick += (s, e) => Tick();
            if (still) { LoadDemo(); DemoHistory(); } else LoadHistory();
        }

        // ------------------------------------------------------------ « Vérifier maintenant »

        void StartCheck()
        {
            if (checking || still) return;
            checking = true;
            checkCancel = new System.Threading.CancellationTokenSource();
            var token = checkCancel.Token;
            checkBtn.IsEnabled = false;
            RenderCheck("Mesure en cours, une vingtaine de secondes…");
            Task.Run(() => QuickCheck.Run(t => Dispatcher.BeginInvoke(new Action(() => { if (checking) RenderCheck(t); })), () => token.IsCancellationRequested))
                .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    checking = false;
                    checkBtn.IsEnabled = true;
                    if (!t.IsFaulted && !t.Result.Cancelled) lastCheck = t.Result;
                    RenderCheck(t.IsFaulted ? "Vérification impossible : " + t.Exception.GetBaseException().Message : null);
                })));
        }

        static string ToneColor(CheckTone t)
        {
            return t == CheckTone.Bad ? "#F87171" : t == CheckTone.Warn ? "#FBBF24" : t == CheckTone.Info ? "#60A5FA" : "#34D399";
        }

        void RenderCheck(string progress = null)
        {
            checkBox.Children.Clear();
            var p = new StackPanel();
            if (lastCheck == null || progress != null)
            {
                p.Children.Add(RUi.Text(checking ? "Vérification en cours" : "Ça lag en ce moment ?", 15, "Text", FontWeights.SemiBold));
                var t = RUi.Text(progress ?? "« Vérifier maintenant » regarde le PC (processeur, mémoire, disques, chaleur, programmes en fond) et la connexion (câble ou Wi-Fi, ping vers la box et vers Internet, pertes). Rien n'est modifié.", 13, "SubText");
                t.Margin = new Thickness(0, 4, 0, 0);
                p.Children.Add(t);
                if (!checking && !still)
                {
                    var b = MyDashboard.Ui.Button("Primary", MyDashboard.Ui.IconLabel("\uE721", "Vérifier maintenant"), StartCheck);
                    b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 10, 0, 0);
                    p.Children.Add(b);
                }
                checkBox.Children.Add(RUi.Card(p, new Thickness(0, 0, 0, 14)));
                return;
            }
            var headRow = new DockPanel();
            var when = RUi.Text("Vérifié à " + lastCheck.When.ToString("HH'h'mm"), 12, "Faint");
            DockPanel.SetDock(when, Dock.Right); when.VerticalAlignment = VerticalAlignment.Center;
            headRow.Children.Add(when);
            headRow.Children.Add(RUi.Text(lastCheck.Summary, 15, "Text", FontWeights.SemiBold));
            p.Children.Add(headRow);
            var cols = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            cols.ColumnDefinitions.Add(new ColumnDefinition());
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            cols.ColumnDefinitions.Add(new ColumnDefinition());
            for (int c = 0; c < 2; c++)
            {
                bool netSide = c == 1;
                var col = new StackPanel();
                col.Children.Add(RUi.Text(netSide ? "CONNEXION" : "PC", 11, "Faint", FontWeights.SemiBold));
                foreach (var it in lastCheck.Items.Where(i => i.Net == netSide).OrderByDescending(i => i.Tone))
                {
                    var row = new Grid { Margin = new Thickness(0, 8, 0, 0) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
                    row.ColumnDefinitions.Add(new ColumnDefinition());
                    var dot = new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(5), Background = RUi.Color(ToneColor(it.Tone)), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
                    row.Children.Add(dot);
                    var txt = new StackPanel();
                    txt.Children.Add(RUi.Text(it.Title, 13, "Text", FontWeights.SemiBold));
                    txt.Children.Add(RUi.Text(it.Detail, 12, "SubText"));
                    Grid.SetColumn(txt, 1);
                    row.Children.Add(txt);
                    col.Children.Add(row);
                }
                Grid.SetColumn(col, netSide ? 2 : 0);
                cols.Children.Add(col);
            }
            p.Children.Add(cols);
            checkBox.Children.Add(RUi.Card(p, new Thickness(0, 0, 0, 14)));
        }

        // ------------------------------------------------------------ surveillance

        /// <summary>Regarde toutes les 2 s si un jeu tourne (rien d'autre tant qu'il n'y en a pas).</summary>
        public void StartWatching()
        {
            if (still || watching) return;
            watching = true;
            timer.Start();
            Tick();
        }

        /// <summary>Page désactivée ou MyDashboard fermé : on clôt la partie en cours (le fichier reste).</summary>
        public void StopWatching()
        {
            watching = false;
            timer.Stop();
            if (recording) EndSession();
            if (checkCancel != null) checkCancel.Cancel();
        }

        async void Tick()
        {
            if (busy) return;
            busy = true;
            try
            {
                var s = await Task.Run(() => sampler.Tick());
                if (!watching) return;
                warning.Visibility = sampler.WallpaperOpen ? Visibility.Visible : Visibility.Collapsed;

                if (recording && (!sampler.Running || sampler.GameName != gameName)) EndSession();
                if (sampler.Running && !recording) BeginSession(sampler.GameName);
                if (s == null) { UpdateHeader(); return; }

                if (net != null) { net.Fill(s, lastSample); }
                lastSample = s.Time;
                s.Mark = pendingMark; pendingMark = "";
                samples.Add(s);
                if (samples.Count > 4000) samples.RemoveRange(0, 1000);
                recorder.Add(s);
                Show(s);
                UpdateHeader();
                chart.InvalidateVisual();
            }
            catch (Exception e) { status.Text = "Mesure impossible : " + e.Message; }
            finally { busy = false; }
        }

        void BeginSession(string game)
        {
            samples.Clear(); drops.Clear(); pendingMark = "";
            gameName = game;
            recorder = new Recorder(game);
            AutoMarks.AtGameStart(game, sampler.GamePath);   // ce qui a changé sur le PC depuis la dernière partie devient un repère
            net = new NetWatch();   // pings seulement pendant une partie
            recording = true; started = DateTime.Now; lastSample = started;
            markBtn.IsEnabled = true;
            liveBox.Visibility = Visibility.Visible;
            RegisterKey();
            RenderDrops();
        }

        void EndSession()
        {
            recording = false;
            if (net != null) net.Stop();
            UnregisterKey();
            markBtn.IsEnabled = false;
            UpdateHeader();
            LoadHistory();
        }

        // le raccourci n'est pris que pendant une partie
        void RegisterKey()
        {
            hotkeyTried = true;
            hotkey = KeyCombo.Length > 0 && Hotkeys.Set(HotkeyId, "Pourquoi ça lag ? : signaler un lag", KeyCombo, () => { if (recording) Mark(); }) == null;
        }

        void UnregisterKey()
        {
            Hotkeys.Remove(HotkeyId);
            hotkey = false;
        }

        void UpdateHeader()
        {
            if (recording)
            {
                title.Text = "Partie suivie : " + GameName;
                var t = DateTime.Now - started;
                status.Text = string.Format("Depuis {0:0} min, tout est noté toutes les 2 secondes. ", Math.Floor(t.TotalMinutes))
                    + (KeyText.Length > 0 ? "Appuie sur " + KeyText + " dès que ça lag, sans quitter le jeu." : "Clique sur « Ça lag là » dès que ça lag.");
            }
            else if (recorder != null && !still)
            {
                title.Text = "Partie terminée : " + GameName;
                status.Text = string.Format("{0} mesures et {1} lag{2} signalé{2}. La prochaine partie sera suivie toute seule.", samples.Count, drops.Count, drops.Count > 1 ? "s" : "");
            }
            else if (!still)
            {
                title.Text = "Pourquoi ça lag ?";
                status.Text = "Lance un jeu : il est suivi tout seul. Ou vérifie le PC et la connexion maintenant.";
            }
        }

        void Show(Sample s)
        {
            if (s.HasGpu)
            {
                gpu.Set(s.Gpu.ToString("0") + " %", s.GpuMhz > 0 ? s.GpuMhz.ToString("0") + " MHz · " + s.Pstate : "Moteur 3D", s.Gpu >= 98);
                if (s.VramTotalMo > 0)
                    vram.Set((s.VramMo / 1024).ToString("0.0") + " / " + (s.VramTotalMo / 1024).ToString("0") + " Go",
                        s.SharedMo >= 1 ? s.SharedMo.ToString("0") + " Mo débordés dans la RAM" : "Pas de débordement", s.SharedMo >= 500);
                if (s.GpuC > 0) temp.Set(s.GpuC.ToString("0") + " °C", s.GpuC >= 85 ? "Trop chaud" : "Normal", s.GpuC >= 85);
            }
            main.Set(s.Main.ToString("0") + " %", "Processeur " + s.CpuTotal.ToString("0") + " % au total", s.Main >= 90 || s.CpuTotal >= 95);
            ram.Set((s.RamFreeMo / 1024).ToString("0.0") + " Go", "Le jeu utilise " + s.RustGo.ToString("0.0") + " Go", s.RamFreeMo < 1500);
            other.Set(s.Other == "" ? "—" : s.Other, s.OtherPct.ToString("0") + " % d'un cœur", s.OtherPct >= 50);
            if (s.HasNet)
            {
                inet.Set(s.NetLost > 0 ? "Coupé" : s.NetMs + " ms", "Vers " + NetWatch.Internet + (s.NetLost > 0 ? " · " + s.NetLost + " perdu(s)" : ""), s.NetLost > 0 || s.NetMs >= 150);
                if (net == null || net.Gateway == null) box.Set("—", "Box introuvable", false);
                else box.Set(s.BoxLost > 0 ? "Coupé" : s.BoxMs + " ms", "Vers " + net.Gateway + (s.BoxLost > 0 ? " · " + s.BoxLost + " perdu(s)" : ""), s.BoxLost > 0 || s.BoxMs >= 100);
            }
        }

        /// <summary>« Ça lag là » : analyse les 20 dernières secondes (un 2e appui rapproché prolonge le même lag).</summary>
        void Mark()
        {
            if (!recording) return;
            var now = DateTime.Now;
            var last = drops.LastOrDefault();
            if (last != null && last.End != null && (now - last.End.Value).TotalSeconds < MergeSeconds) last.End = now;
            else { last = new Drop { Start = now.AddSeconds(-LookBack), End = now }; drops.Add(last); }
            pendingMark = "lag";
            Analysis.Run(last, samples, drops, net != null ? net.Between(last.Start.AddSeconds(-160), now.AddSeconds(3)) : null);
            Beep(880);
            RenderDrops();
            UpdateHeader();
            chart.InvalidateVisual();
        }

        static void Beep(int hz) { Task.Run(() => { try { Console.Beep(hz, 140); } catch { } }); }

        void RenderDrops()
        {
            dropList.Children.Clear();
            if (drops.Count == 0)
            {
                var p = new StackPanel();
                p.Children.Add(RUi.Text("Ça lag en pleine partie ?", 15, "Text", FontWeights.SemiBold));
                var help = RUi.Text(KeyText.Length == 0
                    ? "Lance ton jeu : MyDashboard le repère tout seul (Steam, Epic, Riot… ou un jeu plein écran) et note le PC et la connexion toutes les 2 secondes. Quand ça lag, clique sur « Ça lag là » (aucune touche choisie) : il compare les dernières secondes aux deux minutes d'avant et te dit d'où ça vient."
                    : !hotkeyTried || hotkey
                    ? "Lance ton jeu : MyDashboard le repère tout seul (Steam, Epic, Riot… ou un jeu plein écran) et note le PC et la connexion toutes les 2 secondes. Quand ça lag, appuie sur " + KeyText + " sans quitter le jeu : un bip confirme. Il compare les 20 dernières secondes aux deux minutes d'avant et te dit d'où ça vient : saccades d'image (le PC) ou téléportations (la connexion)."
                    : "Le raccourci " + KeyText + " est déjà pris (" + (Hotkeys.Problem(HotkeyId) ?? "par un autre logiciel") + "). Choisis-en un autre en haut, ou utilise le bouton « Ça lag là ».", 13, "SubText");
                help.Margin = new Thickness(0, 4, 0, 0);
                p.Children.Add(help);
                p.Children.Add(RUi.Text("Tout se lit de l'extérieur du jeu (compteurs de Windows et pings) : rien n'entre dans le jeu, l'anti-triche n'y voit rien.", 12, "Faint"));
                ((FrameworkElement)p.Children[p.Children.Count - 1]).Margin = new Thickness(0, 8, 0, 0);
                dropList.Children.Add(RUi.Card(p, new Thickness(0, 0, 0, 10)));
                return;
            }
            foreach (var d in Enumerable.Reverse(drops).Where(x => x.End != null)) dropList.Children.Add(DropCard(d));
        }

        static UIElement DropCard(Drop d)
        {
            var p = new StackPanel();
            p.Children.Add(RUi.Text(string.Format("Lag signalé à {0:HH:mm:ss}", d.End.Value), 12, "Faint"));
            var top = d.Findings.FirstOrDefault(f => f.Score >= 40);
            var verdict = RUi.Text(d.Verdict, 16, "Text", FontWeights.Bold);
            verdict.Foreground = RUi.Color(top == null ? "#60A5FA" : top.Net ? "#38BDF8" : "#FBBF24");
            verdict.Margin = new Thickness(0, 3, 0, 2);
            p.Children.Add(verdict);

            if (d.Findings.Count == 0)
                p.Children.Add(RUi.Text(d.NoBaseline
                    ? "Il manquait des mesures avant le lag pour comparer : il est arrivé trop tôt dans la partie."
                    : "Aucune mesure n'a bougé. La cause vient sans doute du jeu ou du serveur, pas de ce PC.", 13, "SubText"));
            for (int i = 0; i < d.Findings.Count; i++)
            {
                var f = RUi.Text(d.Findings[i].Title, i == 0 ? 14.5 : 13.5, "Text", FontWeights.SemiBold);
                f.Margin = new Thickness(0, i == 0 ? 4 : 8, 0, 0);
                p.Children.Add(f);
                p.Children.Add(RUi.Text(d.Findings[i].Detail, 13, "SubText"));
            }
            if (d.Findings.Count > 0 && d.NoBaseline)
            {
                var n = RUi.Text("Peu de mesures avant le lag : ce résultat est moins fiable.", 12, "Faint");
                n.Margin = new Thickness(0, 6, 0, 0);
                p.Children.Add(n);
            }

            var g = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
            int row = 0;
            Action<string, string, string, string> line = (a, b, c, brush) =>
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var cells = new[] { a, b, c };
                for (int i = 0; i < 3; i++)
                {
                    var t = RUi.Text(cells[i], 12, i == 0 || brush == "Faint" ? (brush == "Faint" ? "Faint" : "SubText") : "Text");
                    t.Margin = new Thickness(0, 1, 0, 1);
                    Grid.SetRow(t, row); Grid.SetColumn(t, i);
                    g.Children.Add(t);
                }
                row++;
            };
            line("", "Avant", "Pendant", "Faint");
            foreach (var r in d.Rows) line(r.Label, r.Before, r.During, "Text");
            p.Children.Add(g);
            return RUi.Card(p, new Thickness(0, 0, 0, 10));
        }

        /// <summary>1re fois : copie les parties enregistrées par l'ancienne Surveille Rust (rien n'est supprimé).</summary>
        static void CopyOldRecordings()
        {
            try
            {
                var old = @"F:\CLAUDE CODE\RustDiag\dist\Enregistrements";
                if (!Directory.Exists(old) || Directory.Exists(Recorder.Folder)) return;
                Directory.CreateDirectory(Recorder.Folder);
                foreach (var f in Directory.GetFiles(old, "*.csv"))
                    File.Copy(f, Path.Combine(Recorder.Folder, Path.GetFileName(f)), false);
            }
            catch { }
        }

        /// <summary>Rendus de vérification : un bilan inventé et une fausse partie avec un lag analysé.</summary>
        void LoadDemo()
        {
            lastCheck = new CheckResult { When = DateTime.Now };
            lastCheck.Items.Add(new CheckItem(false, CheckTone.Warn, "Des programmes occupent le processeur en fond", "Google Chrome (18 %), OneDrive (9 %). Ça peut prendre des images au jeu : ferme-les, ou active le Mode jeu (Système)."));
            lastCheck.Items.Add(new CheckItem(false, CheckTone.Good, "Mémoire suffisante (17,8 Go libres sur 32 Go)", "De quoi faire tourner le jeu sans passer par le disque."));
            lastCheck.Items.Add(new CheckItem(false, CheckTone.Good, "Disques calmes", "Aucun disque n'est occupé en ce moment."));
            lastCheck.Items.Add(new CheckItem(false, CheckTone.Good, "Températures normales (processeur 48 °C, carte graphique 41 °C)", "Pas de chaleur qui pourrait faire ralentir le PC."));
            lastCheck.Items.Add(new CheckItem(true, CheckTone.Warn, "Tu joues en Wi-Fi (signal 82 %, 5 GHz)", "Même avec un bon signal, le Wi-Fi a des petits trous. Pour jouer, le câble Ethernet est bien plus stable."));
            lastCheck.Items.Add(new CheckItem(true, CheckTone.Good, "Liaison PC ↔ box parfaite (moyenne 2 ms, pire 6 ms, 0 perdu sur 30)", "Rien à reprocher entre ton PC et ta box."));
            lastCheck.Items.Add(new CheckItem(true, CheckTone.Good, "Connexion Internet stable (moyenne 7 ms, pire 11 ms, gigue 1 ms, 0 perdu sur 30)", "Le ping vers Internet est bas et régulier."));
            RenderCheck();

            var demo = RustDiagModule.Fake(70, 50, 8, s => { s.SharedMo = 900; s.VramMo = 8100; s.Gpu = 58; s.GpuMhz = 2300; });
            var d = new Drop { Start = demo[70].Time, End = demo[120].Time };
            Analysis.Run(d, demo, new List<Drop> { d }, RustDiagModule.FakePings(demo, -1, false));
            samples.AddRange(demo); drops.Add(d);
            gameName = "Rust";
            liveBox.Visibility = Visibility.Visible;
            title.Text = "Partie suivie : Rust";
            status.Text = "Exemple de démonstration";
            Show(demo.Last());
            inet.Set("9 ms", "Vers " + NetWatch.Internet, false);
            box.Set("1 ms", "Vers la box", false);
            RenderDrops();
        }
    }
}
