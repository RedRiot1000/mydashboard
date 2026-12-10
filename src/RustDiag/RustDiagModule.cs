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
        public const string TempColor = "#F472B6";
        /// <summary>Fiche d'une partie : toute la partie (et pas seulement la dernière demi-heure).</summary>
        public bool Whole;
        /// <summary>Fiche d'une partie : température du processeur en °C, tracée sur la même échelle 0-100.</summary>
        public List<KeyValuePair<DateTime, double>> Temp;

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
            double span = Whole ? Math.Max(60, (last - Samples[0].Time).TotalSeconds) : Math.Max(300, Math.Min(1800, (last - Samples[0].Time).TotalSeconds));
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
            if (Temp != null && Temp.Count > 1)
            {
                var tg = new StreamGeometry();
                using (var c = tg.Open())
                {
                    bool start = true;
                    foreach (var p in Temp.Where(x => x.Key >= first && x.Key <= last))
                    {
                        var pt = new Point(X(p.Key), t + h - Math.Min(100, p.Value) / 100 * h);
                        if (start) { c.BeginFigure(pt, false, false); start = false; }
                        else c.LineTo(pt, true, false);
                    }
                }
                tg.Freeze();
                dc.DrawGeometry(null, new Pen(RUi.Color(TempColor), 1.3) { LineJoin = PenLineJoin.Round, DashStyle = DashStyles.Dash }, tg);
            }
            dc.DrawText(Label(first.ToString("HH:mm"), faint), new Point(l, t + h + 4));
            var end2 = Label(last.ToString("HH:mm"), faint);
            dc.DrawText(end2, new Point(l + w - end2.Width, t + h + 4));
        }
    }

    /// <summary>
    /// « Pourquoi ça lag ? » (ex-Surveille Rust, même id « rustdiag ») : un bilan immédiat du PC et de la connexion,
    /// et pendant une partie de n'importe quel jeu, Ctrl+F9 analyse les dernières secondes et dit d'où vient le lag.
    /// </summary>
    public class RustDiagModule : Module
    {
        RustDiagPage page;

        public override string Id { get { return "rustdiag"; } }
        public override string Title { get { return "Pourquoi ça lag ?"; } }
        public override string Blurb { get { return "Vérifie le PC et la connexion, et pendant une partie, un raccourci (Ctrl+F9 au départ) dit d'où vient le lag."; } }
        public override string Glyph { get { return ""; } }
        public override Color[] Colors { get { return new[] { Modules.C("#C2410C"), Modules.C("#EA580C"), Modules.C("#FB923C") }; } }

        public override bool Busy { get { return page != null && page.Recording; } }
        public override HomeStatus GetHomeStatus()
        {
            if (page == null) return new HomeStatus("Arrêtée", HomeStatus.Tone.Neutral);
            return page.Recording ? new HomeStatus("Partie suivie : " + page.GameName, HomeStatus.Tone.Live) : new HomeStatus("Prêt pour ta prochaine partie", HomeStatus.Tone.Good);
        }
        public override string BusyText { get { return "Une partie est en cours de suivi (Pourquoi ça lag ?)."; } }

        protected override FrameworkElement Build()
        {
            page = new RustDiagPage(Shell.Current.Still);
            return page;
        }

        public override void OnShown() { page.StartWatching(); }
        public override void OnEnabled() { var v = View; page.StartWatching(); }
        public override void OnDisabled() { if (page != null) page.StopWatching(); }
        public override void Cancel() { if (page != null) page.StopWatching(); }
        public override bool ResumesAfterRestart { get { return true; } }
        public override void Resume() { OnEnabled(); }   // la partie en cours est reprise (une nouvelle ligne dans l'historique)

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
                // mesures illisibles pendant la chute (0 partout) : aucun composant ne doit être accusé
                { "mesures-manquantes", s => { s.HasGpu = false; s.Gpu = 0; s.GpuMhz = 0; s.VramMo = 0; s.SharedMo = 0; s.CpuFreq = 0; s.RamFreeMo = 0; } },
                { "gpu-attend", s => { s.Gpu = 50; } }
            };
            var o = new StringBuilder();
            foreach (var c in cases)
            {
                var l = Fake(70, 50, 8, c.Value);
                var d = new Drop { Start = l[70].Time, End = l[119].Time };
                Analysis.Run(d, l, new List<Drop> { d }, FakePings(l, -1, false));
                o.AppendLine(c.Key + " -> " + (d.Findings.Count == 0 ? "(rien)" : string.Join(" | ", d.Findings.Select(f => f.Title))) + " => " + d.Verdict);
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
                o.AppendLine((box ? "coupure-box" : "coupure-internet") + " -> " + string.Join(" | ", d.Findings.Select(f => f.Title)) + " => " + d.Verdict + " / " + string.Join(", ", d.Rows.Skip(8).Select(x => x.Label + " " + x.Before + ">" + x.During)));
            }
            foreach (var c in new Dictionary<string, Action<Sample>> { { "gpu-a-fond", s => { s.Gpu = 99; } }, { "cpu-a-fond", s => { s.CpuTotal = 99; } } })
            {
                var l = Fake(70, 50, 8, c.Value);
                foreach (var x in l.Take(70)) x.CpuTotal = 45;
                if (c.Key == "gpu-a-fond") foreach (var x in l.Take(70)) x.Gpu = 90;
                var d = new Drop { Start = l[70].Time, End = l[119].Time };
                Analysis.Run(d, l, new List<Drop> { d }, FakePings(l, -1, false));
                o.AppendLine(c.Key + " -> " + string.Join(" | ", d.Findings.Select(f => f.Title)) + " => " + d.Verdict);
            }
            File.WriteAllText(path, o.ToString(), new UTF8Encoding(true));
        }

        /// <summary>--lag-test fichier : le vrai « Vérifier maintenant » et deux mesures réelles (MyDashboard joue le jeu). Rien n'est modifié.</summary>
        public static void LagTest(string path)
        {
            var o = new StringBuilder();
            var sw = Stopwatch.StartNew();
            var r = QuickCheck.Run(t => o.AppendLine("… " + t), null);
            o.AppendLine("Bilan en " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s : " + r.Summary);
            foreach (var i in r.Items) o.AppendLine((i.Net ? "[connexion] " : "[PC] ") + i.Tone + " | " + i.Title + " | " + i.Detail);
            var sp = new Sampler { ForcePid = Process.GetCurrentProcess().Id };
            Sample s = null;
            for (int k = 0; k < 3 && s == null; k++) { s = sp.Tick(); if (s == null) System.Threading.Thread.Sleep(2000); }
            o.AppendLine(s == null ? "ÉCHEC mesure : rien" : string.Format("Mesure OK : jeu={0} gpu={1}% ({2}) cpu total={3}% fil={4}% ram libre={5} Mo disque={6} Mo/s autre={7} {8}%",
                sp.GameName, s.Gpu, s.HasGpu ? (s.GpuMhz > 0 ? "nvidia-smi" : "compteurs Windows") : "aucune", s.CpuTotal, s.Main, s.RamFreeMo, s.DiskMo, s.Other, s.OtherPct));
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
                    CpuFreq = 107, CpuTotal = 40 + r.Next(8), RustGo = 12.6, RamFreeMo = 8000, DiskMo = 3, Other = "Discord", OtherPct = 4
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

}
