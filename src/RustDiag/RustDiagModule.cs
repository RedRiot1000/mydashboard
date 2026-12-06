using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.RustDiagApp
{
    public static class RUi
    {
        static readonly Brush CardBrush = Frozen(new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x0B, 0xFF, 0xFF, 0xFF)));
        static Brush Frozen(Brush b) { b.Freeze(); return b; }

        /// <summary>Couleurs du thème de MyDashboard (noms de l'ancienne appli conservés).</summary>
        public static Brush Res(string key)
        {
            if (key == "Card") return CardBrush;
            if (key == "Faint") key = "FaintText";
            return (Brush)Application.Current.FindResource(key);
        }
        public static SolidColorBrush Color(string hex) { return (SolidColorBrush)new BrushConverter().ConvertFromString(hex); }
        public static TextBlock Text(string text, double size, string brush, FontWeight? weight = null)
        {
            var t = new TextBlock { Text = text, FontSize = size, Foreground = Res(brush), TextWrapping = TextWrapping.Wrap };
            if (weight != null) t.FontWeight = weight.Value;
            return t;
        }
        public static Border Card(UIElement child, Thickness margin)
        {
            return new Border { Background = Res("Card"), BorderBrush = Color("#14FFFFFF"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 13, 16, 13), Margin = margin, Child = child };
        }
    }

    /// <summary>Une case de mesure en direct.</summary>
    public class Tile
    {
        public readonly Border Root;
        readonly TextBlock value, sub;

        public Tile(string label)
        {
            var p = new StackPanel();
            value = RUi.Text("—", 25, "Text", FontWeights.SemiBold);
            value.TextTrimming = TextTrimming.CharacterEllipsis; value.TextWrapping = TextWrapping.NoWrap;
            sub = RUi.Text(" ", 11.5, "Faint");
            sub.TextTrimming = TextTrimming.CharacterEllipsis; sub.TextWrapping = TextWrapping.NoWrap;
            p.Children.Add(RUi.Text(label, 12, "SubText"));
            p.Children.Add(value);
            p.Children.Add(sub);
            Root = RUi.Card(p, new Thickness(0, 0, 10, 10));
        }

        public void Set(string v, string s, bool alert)
        {
            value.Text = v; sub.Text = s;
            value.Foreground = alert ? RUi.Color("#F87171") : RUi.Res("Text");
        }
    }

    /// <summary>Courbes de la session, avec les chutes en bandes rouges.</summary>
    public class Chart : FrameworkElement
    {
        public List<Sample> Samples = new List<Sample>();
        public List<Drop> Drops = new List<Drop>();
        public static readonly string[] Colors = { "#34D399", "#38BDF8", "#FBBF24" };

        static FormattedText Label(string s, Brush b)
        {
            return new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 10.5, b);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double l = 36, r = 8, t = 6, b = 20, w = ActualWidth - l - r, h = ActualHeight - t - b;
            if (w <= 0 || h <= 0) return;
            var faint = RUi.Res("Faint");
            var grid = new Pen(RUi.Color("#14FFFFFF"), 1);
            foreach (int v in new[] { 0, 50, 100 })
            {
                double y = t + h - v / 100.0 * h;
                dc.DrawLine(grid, new Point(l, y), new Point(l + w, y));
                dc.DrawText(Label(v + " %", faint), new Point(0, y - 7));
            }
            if (Samples.Count < 2) return;

            DateTime last = Samples[Samples.Count - 1].Time;
            double span = Math.Max(300, Math.Min(1800, (last - Samples[0].Time).TotalSeconds));
            DateTime first = last.AddSeconds(-span);
            Func<DateTime, double> X = d => l + Math.Max(0, (d - first).TotalSeconds) / span * w;

            var lossPen = RUi.Color("#F87171");
            foreach (var s in Samples.Where(x => x.Time >= first && x.BoxLost + x.NetLost > 0))
                dc.DrawRectangle(lossPen, null, new Rect(X(s.Time) - 1.5, t + h - 8, 3, 8));

            foreach (var d in Drops)
            {
                DateTime end = d.End ?? last;
                if (end < first) continue;
                double x0 = X(d.Start), x1 = Math.Max(X(end), x0 + 3);
                dc.DrawRectangle(RUi.Color("#33EF4444"), null, new Rect(x0, t, x1 - x0, h));
            }

            var series = new Func<Sample, double>[] { s => s.Gpu, s => s.Main, s => s.VramPct };
            var shown = Samples.Where(s => s.Time >= first).ToList();
            for (int i = 0; i < series.Length; i++)
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    bool start = true;
                    foreach (var s in shown)
                    {
                        var p = new Point(X(s.Time), t + h - Math.Min(100, series[i](s)) / 100 * h);
                        if (start) { c.BeginFigure(p, false, false); start = false; }
                        else c.LineTo(p, true, false);
                    }
                }
                g.Freeze();
                dc.DrawGeometry(null, new Pen(RUi.Color(Colors[i]), 1.6) { LineJoin = PenLineJoin.Round }, g);
            }
            dc.DrawText(Label(first.ToString("HH:mm"), faint), new Point(l, t + h + 4));
            var end2 = Label(last.ToString("HH:mm"), faint);
            dc.DrawText(end2, new Point(l + w - end2.Width, t + h + 4));
        }
    }

    /// <summary>
    /// Surveille Rust : mesure le PC et la connexion pendant une partie de Rust ; Ctrl+F9 marque une chute
    /// ou un rollback, comparé ensuite aux deux minutes d'avant. Outil perso : page masquée par défaut.
    /// </summary>
    public class RustDiagModule : Module
    {
        RustDiagPage page;

        public override string Id { get { return "rustdiag"; } }
        public override string Title { get { return "Surveille Rust"; } }
        public override string Blurb { get { return "Enregistre le PC et la connexion pendant tes parties de Rust ; un raccourci (Ctrl+F9 au départ) marque un lag."; } }
        public override string Glyph { get { return ""; } }
        public override Color[] Colors { get { return new[] { Modules.C("#C2410C"), Modules.C("#EA580C"), Modules.C("#FB923C") }; } }
        public override bool HiddenByDefault { get { return true; } }

        public override bool Busy { get { return page != null && page.Recording; } }
        public override HomeStatus GetHomeStatus()
        {
            if (page == null) return new HomeStatus("Arrêtée", HomeStatus.Tone.Neutral);
            return page.Recording ? new HomeStatus("Partie en cours d'enregistrement", HomeStatus.Tone.Live) : new HomeStatus("En attente de Rust", HomeStatus.Tone.Good);
        }
        public override string BusyText { get { return "Une partie de Rust est en cours d'enregistrement (Surveille Rust)."; } }

        protected override FrameworkElement Build()
        {
            page = new RustDiagPage(Shell.Current.Still);
            return page;
        }

        public override void OnShown() { page.StartWatching(); }
        public override void OnEnabled() { var v = View; page.StartWatching(); }
        public override void OnDisabled() { if (page != null) page.StopWatching(); }
        public override void Cancel() { if (page != null) page.StopWatching(); }

        /// <summary>Au lancement de MyDashboard : la surveillance démarre si la page est activée (le jeu peut être lancé sans l'ouvrir).</summary>
        public static void AtStartup(Shell shell)
        {
            if (shell.Still) return;
            var m = shell.VisibleModules.OfType<RustDiagModule>().FirstOrDefault();
            if (m != null) m.OnEnabled();
        }

        // ------------------------------------------------------------ tests sans fenêtre

        /// <summary>--rustdiag-selftest fichier : vérifie l'analyse sur des parties inventées.</summary>
        public static void SelfTest(string path)
        {
            var cases = new Dictionary<string, Action<Sample>>
            {
                { "video", s => { s.SharedMo = 900; s.Gpu = 58; } },
                { "logiciel", s => { s.Other = "AUEPMaster"; s.OtherPct = 99; } },
                { "chaleur", s => { s.GpuC = 88; s.GpuMhz = 1500; } },
                { "frequence", s => { s.GpuMhz = 1400; } },
                { "processeur", s => { s.Main = 97; s.Gpu = 55; } },
                { "cpu-lent", s => { s.CpuFreq = 70; } },
                { "ram", s => { s.RamFreeMo = 900; s.PagesIn = 2000; } },
                { "rien", s => { } },
                { "gpu-attend", s => { s.Gpu = 50; } }
            };
            var o = new StringBuilder();
            foreach (var c in cases)
            {
                var l = Fake(70, 50, 8, c.Value);
                var d = new Drop { Start = l[70].Time, End = l[119].Time };
                Analysis.Run(d, l, new List<Drop> { d }, FakePings(l, -1, false));
                o.AppendLine(c.Key + " -> " + (d.Findings.Count == 0 ? "(rien)" : string.Join(" | ", d.Findings.Select(f => f.Title))));
            }
            var early = Fake(1, 20, 0, s => { });
            var e = new Drop { Start = early[1].Time, End = early[20].Time };
            Analysis.Run(e, early, new List<Drop> { e }, null);
            o.AppendLine("trop-tot -> NoBaseline=" + e.NoBaseline);
            foreach (var box in new[] { true, false })
            {
                var l = Fake(70, 3, 8, s => { });
                var d = new Drop { Start = l[70].Time, End = l[72].Time };
                Analysis.Run(d, l, new List<Drop> { d }, FakePings(l, 70, box));
                o.AppendLine((box ? "coupure-box" : "coupure-internet") + " -> " + string.Join(" | ", d.Findings.Select(f => f.Title)) + " / " + string.Join(", ", d.Rows.Skip(7).Select(x => x.Label + " " + x.Before + ">" + x.During)));
            }
            File.WriteAllText(path, o.ToString(), new UTF8Encoding(true));
        }

        /// <summary>Une partie inventée : mesures normales, puis une chute, puis retour à la normale.</summary>
        internal static List<Sample> Fake(int normal, int fall, int after, Action<Sample> change)
        {
            var l = new List<Sample>();
            var t = DateTime.Now.AddSeconds(-3 * (normal + fall + after));
            var r = new Random(4);
            for (int i = 0; i < normal + fall + after; i++)
            {
                var s = new Sample
                {
                    Time = t.AddSeconds(3 * i), HasGpu = true, Gpu = 92 + r.Next(6), GpuMhz = 2700 + r.Next(40), MemMhz = 8501, GpuC = 66,
                    VramMo = 7300 + r.Next(100), VramTotalMo = 8188, SharedMo = 150, Pstate = "P0", Main = 55 + r.Next(10), RustTotal = 200,
                    CpuFreq = 107, RustGo = 12.6, RamFreeMo = 8000, DiskMo = 3, Other = "Discord", OtherPct = 4
                };
                if (i >= normal && i < normal + fall) change(s);
                l.Add(s);
            }
            return l;
        }

        /// <summary>Pings inventés, deux par seconde vers la box et vers Internet. cut : index de mesure où la connexion coupe.</summary>
        internal static List<PingResult> FakePings(List<Sample> l, int cut, bool atBox)
        {
            var res = new List<PingResult>();
            var r = new Random(7);
            for (var t = l[0].Time.AddSeconds(-3); t <= l[l.Count - 1].Time; t = t.AddMilliseconds(500))
            {
                bool down = cut >= 0 && t >= l[cut].Time.AddSeconds(-12) && t < l[cut].Time.AddSeconds(-9);
                res.Add(new PingResult { Time = t, Box = true, Ms = r.Next(2), Lost = down && atBox });
                res.Add(new PingResult { Time = t, Box = false, Ms = 5 + r.Next(5), Lost = down });
            }
            foreach (var p in res.Where(p => p.Lost)) p.Ms = 1000;
            return res;
        }
    }

    /// <summary>La page : mesures en direct, courbes, et un bilan par problème marqué.</summary>
    public class RustDiagPage : Grid
    {
        public const int HotkeyId = 0x5253;
        public const string DefaultKey = "Ctrl+F9";
        public static string KeyCombo { get { return Hotkeys.Stored("rust", DefaultKey); } }
        /// <summary>« Ctrl + F9 », ou « » sans raccourci.</summary>
        static string KeyText { get { var c = KeyCombo; return c.Length == 0 ? "" : Hotkeys.Display(c); } }
        static string WithKey(string t) { return KeyText.Length == 0 ? t : t + "   " + KeyText; }
        public static RustDiagPage Live;

        /// <summary>Nouveau raccourci choisi (ici ou dans les Réglages).</summary>
        public static void SetKey(string combo)
        {
            Hotkeys.Store("rust", combo);
            var p = Live;
            if (p == null) return;
            if (p.recording) { p.UnregisterKey(); p.RegisterKey(); }
            p.markText.Text = WithKey(p.open != null ? "C'est revenu" : "Marquer un problème");
            p.RenderDrops();
        }
        const string Game = "RustClient";

        readonly bool still;
        readonly Sampler sampler = new Sampler(Game);
        NetWatch net;
        DateTime lastSample = DateTime.Now;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        readonly List<Sample> samples = new List<Sample>();
        readonly List<Drop> drops = new List<Drop>();
        readonly Chart chart = new Chart { Height = 170 };
        readonly StackPanel dropList = new StackPanel();
        readonly TextBlock title, status;
        readonly Border warning;
        readonly Button markBtn;
        readonly TextBlock markText;
        readonly Tile gpu = new Tile("Carte graphique"), vram = new Tile("Mémoire vidéo"), main = new Tile("Fil principal de Rust"),
                      ram = new Tile("RAM disponible"), temp = new Tile("Température graphique"), other = new Tile("Autre logiciel le plus actif"),
                      inet = new Tile("Ping Internet"), box = new Tile("Ping box");
        Recorder recorder;
        Drop open;
        DateTime started;
        bool busy, recording, hotkey, hotkeyTried, watching;
        string pendingMark = "";
        HwndSource hookSource;

        public bool Recording { get { return recording; } }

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

            var top = new StackPanel();

            // en-tête : icône, titre (état), boutons
            var head = new Grid { Margin = new Thickness(0, 0, 0, 16) };
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            var tile = MyDashboard.Ui.GlyphTile("", 42, 19, 13, null);
            tile.VerticalAlignment = VerticalAlignment.Center;
            left.Children.Add(tile);
            var titles = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            title = RUi.Text("En attente de Rust", 21, "Text", FontWeights.Bold);
            status = RUi.Text("Lance le jeu : l'enregistrement démarre tout seul.", 12.5, "SubText");
            status.Margin = new Thickness(0, 1, 0, 0);
            titles.Children.Add(title); titles.Children.Add(status);
            left.Children.Add(titles);
            head.Children.Add(left);

            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            right.Children.Add(MyDashboard.Ui.Button("Ghost", MyDashboard.Ui.IconLabel("", "Enregistrements"), () =>
            {
                Directory.CreateDirectory(Recorder.Folder);
                try { Process.Start("explorer.exe", "\"" + Recorder.Folder + "\""); } catch { }
            }));
            markText = new TextBlock { Text = WithKey("Marquer un problème") };
            var keyBox = new HotkeyBox(KeyCombo, DefaultKey, HotkeyId, v => { if (!still) SetKey(v); }, true, true);
            keyBox.VerticalAlignment = VerticalAlignment.Center; keyBox.Margin = new Thickness(12, 0, 0, 0);
            keyBox.ToolTip = "Touche pour marquer un problème sans quitter le jeu";
            right.Children.Add(keyBox);
            markBtn = MyDashboard.Ui.Button("Primary", markText, ToggleDrop);
            markBtn.Margin = new Thickness(10, 0, 0, 0);
            markBtn.IsEnabled = false;
            right.Children.Add(markBtn);
            Grid.SetColumn(right, 1);
            head.Children.Add(right);
            top.Children.Add(head);

            var warnText = RUi.Text("Wallpaper Engine est ouvert. Quitte-le avant de jouer pour vérifier s'il cause les chutes.", 12.5, "Text");
            warning = new Border { Background = RUi.Color("#33F59E0B"), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 9, 14, 9), Margin = new Thickness(0, 0, 0, 12), Child = warnText, Visibility = Visibility.Collapsed };
            top.Children.Add(warning);

            var tiles = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, -10, 0) };
            foreach (var x in new[] { gpu, vram, main, inet, ram, temp, other, box }) tiles.Children.Add(x.Root);
            top.Children.Add(tiles);

            var chartBox = new StackPanel();
            var legend = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            string[] names = { "Carte graphique", "Fil principal", "Mémoire vidéo" };
            for (int i = 0; i < names.Length; i++)
            {
                legend.Children.Add(new Border { Width = 12, Height = 3, CornerRadius = new CornerRadius(2), Background = RUi.Color(Chart.Colors[i]), Margin = new Thickness(i == 0 ? 0 : 16, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
                legend.Children.Add(RUi.Text(names[i], 11.5, "SubText"));
            }
            legend.Children.Add(new Border { Width = 12, Height = 10, Background = RUi.Color("#55EF4444"), Margin = new Thickness(16, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            legend.Children.Add(RUi.Text("Problème marqué", 11.5, "SubText"));
            legend.Children.Add(new Border { Width = 3, Height = 10, Background = RUi.Color("#F87171"), Margin = new Thickness(16, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            legend.Children.Add(RUi.Text("Ping perdu", 11.5, "SubText"));
            chartBox.Children.Add(legend);
            chart.Samples = samples; chart.Drops = drops;
            chartBox.Children.Add(chart);
            top.Children.Add(RUi.Card(chartBox, new Thickness(0, 0, 0, 14)));
            Children.Add(top);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = dropList };
            Grid.SetRow(scroll, 1);
            Children.Add(scroll);

            RenderDrops();
            timer.Tick += (s, e) => Tick();
            if (still) LoadDemo();
        }

        // ------------------------------------------------------------ surveillance

        /// <summary>Regarde toutes les 3 s si Rust tourne (rien d'autre tant qu'il n'est pas lancé).</summary>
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

                if (sampler.Running && !recording) BeginSession();
                if (!sampler.Running && recording) EndSession();
                if (s == null) { UpdateHeader(); return; }

                if (net != null) { net.Fill(s, lastSample); }
                lastSample = s.Time;
                s.Mark = pendingMark; pendingMark = "";
                samples.Add(s);
                recorder.Add(s);
                Show(s);
                UpdateHeader();
                chart.InvalidateVisual();
            }
            catch (Exception e) { status.Text = "Mesure impossible : " + e.Message; }
            finally { busy = false; }
        }

        void BeginSession()
        {
            samples.Clear(); drops.Clear(); open = null; pendingMark = "";
            recorder = new Recorder();
            net = new NetWatch();   // pings seulement pendant une partie
            recording = true; started = DateTime.Now; lastSample = started;
            markBtn.IsEnabled = true;
            RegisterKey();
            RenderDrops();
        }

        void EndSession()
        {
            recording = false;
            if (open != null) CloseDrop();
            if (net != null) net.Stop();
            UnregisterKey();
            markBtn.IsEnabled = false;
            markText.Text = WithKey("Marquer un problème");
            UpdateHeader();
        }

        // le raccourci n'est pris que pendant une partie
        void RegisterKey()
        {
            hotkeyTried = true;
            hotkey = KeyCombo.Length > 0 && Hotkeys.Set(HotkeyId, "Surveille Rust : marquer un problème", KeyCombo, () => { if (recording) ToggleDrop(); }) == null;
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
                title.Text = open != null ? "Problème en cours" : "Enregistrement en cours";
                var t = DateTime.Now - (open != null ? open.Start : started);
                status.Text = open != null
                    ? string.Format("Depuis {0:0}:{1:00}. " + (KeyText.Length > 0 ? "Rappuie sur " + KeyText : "Reclique sur le bouton") + " quand tout est revenu.", Math.Floor(t.TotalMinutes), t.Seconds)
                    : string.Format("Depuis {0:0} min. Tu peux rester en jeu, tout est noté toutes les 3 secondes.", Math.Floor(t.TotalMinutes));
            }
            else if (recorder != null)
            {
                title.Text = "Partie terminée";
                status.Text = string.Format("{0} mesures et {1} problème{2} marqué{2}.", samples.Count, drops.Count, drops.Count > 1 ? "s" : "");
            }
        }

        void Show(Sample s)
        {
            if (s.HasGpu)
            {
                gpu.Set(s.Gpu.ToString("0") + " %", s.GpuMhz.ToString("0") + " MHz · " + s.Pstate, false);
                vram.Set((s.VramMo / 1024).ToString("0.0") + " / " + (s.VramTotalMo / 1024).ToString("0") + " Go",
                    s.SharedMo >= 1 ? s.SharedMo.ToString("0") + " Mo débordés dans la RAM" : "Pas de débordement", s.SharedMo >= 500);
                temp.Set(s.GpuC.ToString("0") + " °C", s.GpuC >= 85 ? "Trop chaud" : "Normal", s.GpuC >= 85);
            }
            main.Set(s.Main.ToString("0") + " %", "Fréquence processeur " + s.CpuFreq.ToString("0") + " %", s.Main >= 90);
            ram.Set((s.RamFreeMo / 1024).ToString("0.0") + " Go", "Rust utilise " + s.RustGo.ToString("0.0") + " Go", s.RamFreeMo < 1500);
            other.Set(s.Other == "" ? "—" : s.Other, s.OtherPct.ToString("0") + " % d'un cœur", s.OtherPct >= 50);
            if (s.HasNet)
            {
                inet.Set(s.NetLost > 0 ? "Coupé" : s.NetMs + " ms", "Vers " + NetWatch.Internet + (s.NetLost > 0 ? " · " + s.NetLost + " perdu(s)" : ""), s.NetLost > 0 || s.NetMs >= 150);
                if (net == null || net.Gateway == null) box.Set("—", "Box introuvable", false);
                else box.Set(s.BoxLost > 0 ? "Coupé" : s.BoxMs + " ms", "Vers " + net.Gateway + (s.BoxLost > 0 ? " · " + s.BoxLost + " perdu(s)" : ""), s.BoxLost > 0 || s.BoxMs >= 100);
            }
        }

        void ToggleDrop()
        {
            if (!recording) return;
            if (open == null)
            {
                open = new Drop { Start = DateTime.Now };
                drops.Add(open);
                pendingMark = "debut";
                markText.Text = WithKey("C'est revenu");
                Beep(880);
            }
            else
            {
                pendingMark = "fin";
                CloseDrop();
                markText.Text = WithKey("Marquer un problème");
                Beep(520);
            }
            UpdateHeader();
            chart.InvalidateVisual();
        }

        void CloseDrop()
        {
            open.End = DateTime.Now;
            Analysis.Run(open, samples, drops, net != null ? net.Between(open.Start.AddSeconds(-160), open.End.Value.AddSeconds(3)) : null);
            open = null;
            RenderDrops();
        }

        static void Beep(int hz) { Task.Run(() => { try { Console.Beep(hz, 140); } catch { } }); }

        void RenderDrops()
        {
            dropList.Children.Clear();
            if (drops.All(d => d.End == null))
            {
                var p = new StackPanel();
                p.Children.Add(RUi.Text("Chute de FPS, lag ou rollback ?", 15, "Text", FontWeights.SemiBold));
                var help = RUi.Text(KeyText.Length == 0
                    ? "Clique sur « Marquer un problème » en haut quand ça arrive, puis quand tout est revenu (aucune touche choisie). MyDashboard compare alors ce moment aux deux minutes d'avant, côté PC et côté connexion."
                    : !hotkeyTried || hotkey
                    ? "Appuie sur " + KeyText + " sans quitter le jeu : un bip confirme. Rappuie quand tout est revenu. MyDashboard compare alors ce moment aux deux minutes d'avant, côté PC et côté connexion. Pour un rollback, appuie juste après : il regarde aussi les 20 secondes d'avant."
                    : "Le raccourci " + KeyText + " est déjà pris (" + (Hotkeys.Problem(HotkeyId) ?? "par un autre logiciel") + "). Choisis-en un autre en haut, ou utilise le bouton.", 13, "SubText");
                help.Margin = new Thickness(0, 4, 0, 0);
                p.Children.Add(help);
                dropList.Children.Add(RUi.Card(p, new Thickness(0, 0, 0, 10)));
                return;
            }
            foreach (var d in Enumerable.Reverse(drops).Where(x => x.End != null)) dropList.Children.Add(DropCard(d));
        }

        static UIElement DropCard(Drop d)
        {
            var p = new StackPanel();
            var len = d.End.Value - d.Start;
            var when = RUi.Text(string.Format("Problème marqué de {0:HH:mm:ss} à {1:HH:mm:ss} · {2:0} min {3:00} s", d.Start, d.End.Value, Math.Floor(len.TotalMinutes), len.Seconds), 12, "Faint");
            p.Children.Add(when);

            if (d.Findings.Count == 0)
            {
                var none = RUi.Text("Rien n'a changé sur le PC", 16, "Text", FontWeights.SemiBold);
                none.Margin = new Thickness(0, 3, 0, 0);
                p.Children.Add(none);
                p.Children.Add(RUi.Text(d.NoBaseline
                    ? "Il manquait des mesures avant la chute pour comparer : elle a commencé trop tôt dans la partie."
                    : "Aucune mesure n'a bougé. La cause vient sans doute du jeu ou du serveur, pas de ce PC.", 13, "SubText"));
            }
            for (int i = 0; i < d.Findings.Count; i++)
            {
                var f = RUi.Text(d.Findings[i].Title, i == 0 ? 16 : 13.5, "Text", FontWeights.SemiBold);
                f.Margin = new Thickness(0, i == 0 ? 3 : 8, 0, 0);
                p.Children.Add(f);
                p.Children.Add(RUi.Text(d.Findings[i].Detail, 13, "SubText"));
            }
            if (d.Findings.Count > 0 && d.NoBaseline)
            {
                var n = RUi.Text("Peu de mesures avant la chute : ce résultat est moins fiable.", 12, "Faint");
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

        /// <summary>Rendus de vérification : une fausse partie avec une chute analysée.</summary>
        void LoadDemo()
        {
            var demo = RustDiagModule.Fake(70, 50, 8, s => { s.SharedMo = 900; s.VramMo = 8100; s.Gpu = 58; s.GpuMhz = 2300; });
            var d = new Drop { Start = demo[70].Time, End = demo[120].Time };
            Analysis.Run(d, demo, new List<Drop> { d }, RustDiagModule.FakePings(demo, -1, false));
            samples.AddRange(demo); drops.Add(d);
            title.Text = "Partie terminée";
            status.Text = "Exemple de démonstration";
            Show(demo.Last());
            inet.Set("9 ms", "Vers " + NetWatch.Internet, false);
            box.Set("1 ms", "Vers la box", false);
            RenderDrops();
        }
    }
}
