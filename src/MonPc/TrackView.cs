using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace MyDashboard.MonPcApp
{
    /// <summary>Une courbe : nom, couleur, valeurs (NaN = trou).</summary>
    public class ChartSeries
    {
        public string Name;
        public Color Color;
        public double[] Values;
        public bool Dashed;
    }

    /// <summary>Graphique en lignes dessiné à la main (rapide même avec des milliers de points), avec survol.</summary>
    public class LineChart : FrameworkElement
    {
        public double[] X = new double[0];      // secondes
        public List<ChartSeries> Series = new List<ChartSeries>();
        public string Unit = "°C";
        public double MinY = double.NaN, MaxY = double.NaN, Step = 20;
        public Func<double, string> XLabel;     // texte d'un instant (ex. heure de la journée), sinon durée depuis le début
        public double XSpan;                    // largeur fixe de l'axe (secondes), 0 = jusqu'au dernier point
        double hoverX = -1;
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        const double Left = 46, Right = 10, Top = 10, Bottom = 24;

        public LineChart()
        {
            Height = 230;
            MouseMove += (s, e) => { hoverX = e.GetPosition(this).X; InvalidateVisual(); };
            MouseLeave += (s, e) => { hoverX = -1; InvalidateVisual(); };
            Cursor = Cursors.Cross;
        }

        public void SetData(double[] x, List<ChartSeries> series) { X = x; Series = series; InvalidateVisual(); }

        void Range(out double lo, out double hi)
        {
            var all = Series.SelectMany(s => s.Values).Where(v => !double.IsNaN(v)).ToList();
            lo = double.IsNaN(MinY) ? (all.Count > 0 ? Math.Floor(all.Min() / Step) * Step : 0) : MinY;
            hi = double.IsNaN(MaxY) ? (all.Count > 0 ? Math.Ceiling(all.Max() / Step) * Step : 100) : Math.Max(MaxY, all.Count > 0 ? Math.Ceiling(all.Max() / Step) * Step : MaxY);
            if (!double.IsNaN(MinY) && all.Count > 0) lo = Math.Min(lo, Math.Floor(all.Min() / Step) * Step);
            if (all.Count == 0) hi = double.IsNaN(MaxY) ? lo + 4 * Step : Math.Max(MaxY, lo + Step);   // pas de mesures : 4 lignes, pas 100
            if (hi <= lo) hi = lo + Step;
            while ((hi - lo) / Step > 10) Step *= 2;   // jamais plus de 10 lignes
        }

        static Brush B(string key) { return (Brush)Application.Current.FindResource(key); }

        static FormattedText Txt(string s, double size, Brush b)
        {
#pragma warning disable 618
            return new FormattedText(s, Fr, FlowDirection.LeftToRight, new Typeface((FontFamily)Application.Current.FindResource("Ui"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, b);
#pragma warning restore 618
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            double pw = w - Left - Right, ph = h - Top - Bottom;
            if (pw < 20 || ph < 20) return;
            double lo, hi; Range(out lo, out hi);
            double xmax = XSpan > 0 ? XSpan : X.Length > 0 ? Math.Max(X[X.Length - 1], 60) : 60;
            Func<double, double> px = t => Left + t / xmax * pw;
            Func<double, double> py = v => Top + ph - (v - lo) / (hi - lo) * ph;
            var faint = B("FaintText");
            var grid = new Pen(new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)), 1);
            for (double v = lo; v <= hi + 0.001; v += Step)
            {
                double y = Math.Round(py(v)) + 0.5;
                dc.DrawLine(grid, new Point(Left, y), new Point(w - Right, y));
                var t = Txt(v.ToString(Step < 1 ? "0.0" : "0", Fr) + (Unit == "°C" ? "°" : ""), 10.5, faint);
                dc.DrawText(t, new Point(Left - 8 - t.Width, y - t.Height / 2));
            }
            // repères de temps
            double[] steps = { 30, 60, 120, 300, 600, 900, 1800, 3600, 7200, 10800, 14400 };
            double ts = steps.FirstOrDefault(s => xmax / s <= 8); if (ts == 0) ts = 14400;
            for (double t = 0; t <= xmax + 0.1; t += ts)
            {
                var lab = XLabel != null ? Txt(XLabel(t), 10.5, faint) : Txt(t < 60 ? t + " s" : t < 3600 ? (t / 60).ToString("0", Fr) + " min" : (t / 3600).ToString("0.#", Fr) + " h", 10.5, faint);
                double x = px(t);
                dc.DrawText(lab, new Point(Math.Min(w - Right - lab.Width, Math.Max(Left, x - lab.Width / 2)), h - Bottom + 6));
            }
            if (X.Length == 0)
            {
                var e = Txt("Pas encore de mesures", 12, faint);
                dc.DrawText(e, new Point(Left + pw / 2 - e.Width / 2, Top + ph / 2 - e.Height / 2));
                return;
            }
            // regroupe les points par pixel (garde le plus haut : les pics restent visibles)
            int buckets = Math.Max(2, (int)pw);
            foreach (var s in Series)
            {
                var geo = new StreamGeometry();
                using (var g = geo.Open())
                {
                    bool open = false;
                    int i = 0;
                    for (int b = 0; b < buckets && i < X.Length; b++)
                    {
                        double end = (b + 1) * xmax / buckets;
                        double best = double.NaN, bt = 0;
                        while (i < X.Length && X[i] <= end) { var v = s.Values[i]; if (!double.IsNaN(v) && (double.IsNaN(best) || v > best)) { best = v; bt = X[i]; } i++; }
                        if (double.IsNaN(best)) { continue; }
                        var p = new Point(px(bt), py(best));
                        if (!open) { g.BeginFigure(p, false, false); open = true; } else g.LineTo(p, true, true);
                    }
                }
                geo.Freeze();
                var pen = new Pen(new SolidColorBrush(s.Color), s.Dashed ? 1.3 : 1.8) { LineJoin = PenLineJoin.Round };
                if (s.Dashed) pen.DashStyle = new DashStyle(new double[] { 3, 2 }, 0);
                dc.DrawGeometry(null, pen, geo);
            }
            // survol : ligne verticale + valeurs
            if (hoverX >= Left && hoverX <= w - Right)
            {
                double t = (hoverX - Left) / pw * xmax;
                int k = 0; double bestD = double.MaxValue;
                for (int i = 0; i < X.Length; i++) { double d = Math.Abs(X[i] - t); if (d < bestD) { bestD = d; k = i; } }
                double x = px(X[k]);
                dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF)), 1), new Point(x, Top), new Point(x, Top + ph));
                var lines = new List<KeyValuePair<FormattedText, Color>>();
                lines.Add(new KeyValuePair<FormattedText, Color>(Txt(XLabel != null ? XLabel(X[k]) : TempRecorder.Dur(X[k]), 11, faint), Colors.Transparent));
                foreach (var s in Series)
                {
                    var v = s.Values[k];
                    if (double.IsNaN(v)) continue;
                    dc.DrawEllipse(new SolidColorBrush(s.Color), null, new Point(x, py(v)), 3, 3);
                    lines.Add(new KeyValuePair<FormattedText, Color>(Txt(s.Name + " : " + v.ToString(Step < 1 ? "0.00" : "0", Fr) + " " + Unit, 11.5, B("Text")), s.Color));
                }
                double bw = lines.Max(l => l.Key.Width) + 30, bh = lines.Sum(l => l.Key.Height + 2) + 12;
                double bx = x + 12 + bw > w - Right ? x - 12 - bw : x + 12, by = Top + 4;
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0xEE, 0x16, 0x18, 0x2A)), new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), 1), new Rect(bx, by, bw, bh), 7, 7);
                double yy = by + 6;
                foreach (var l in lines)
                {
                    if (l.Value != Colors.Transparent) dc.DrawEllipse(new SolidColorBrush(l.Value), null, new Point(bx + 12, yy + l.Key.Height / 2), 3.5, 3.5);
                    dc.DrawText(l.Key, new Point(bx + 22, yy));
                    yy += l.Key.Height + 2;
                }
            }
        }
    }

    /// <summary>L'onglet « Suivi » de Mon PC : enregistrer une partie, revoir les courbes, conseils.</summary>
    public class TrackView : StackPanel
    {
        readonly bool still;
        readonly Func<List<SpecAdvice>, UIElement> adviceCard;
        readonly StackPanel body = new StackPanel();
        readonly Button recBtn;
        readonly TextBlock recInfo;
        string shownFile;
        int shownCount = -1;
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        static readonly Color CpuC = Modules.C("#F97316"), GpuC = Modules.C("#22C55E"), HotC = Modules.C("#86EFAC"), CaseC = Modules.C("#38BDF8"), RamC = Modules.C("#C084FC"), SsdC = Modules.C("#94A3B8");
        static readonly Color[] FanC = { Modules.C("#F97316"), Modules.C("#38BDF8"), Modules.C("#A78BFA"), Modules.C("#FACC15"), Modules.C("#F472B6"), Modules.C("#22C55E"), Modules.C("#94A3B8"), Modules.C("#2DD4BF") };

        public TrackView(bool still, bool sensorsActive, Func<List<SpecAdvice>, UIElement> adviceCard, Func<UIElement> activateCard)
        {
            this.still = still;
            this.adviceCard = adviceCard;
            var head = new StackPanel { Margin = new Thickness(4, 0, 0, 4) };
            head.Children.Add(Ui.Text("SUIVI DES TEMPÉRATURES", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(0)));
            head.Children.Add(Ui.Text("Enregistre une partie, regarde ce qui chauffe", 22, FontWeights.Bold, "Text", new Thickness(0, 4, 0, 0)));
            var sub = Ui.Text("Une mesure toutes les 2 secondes, même MyDashboard rangé. Lance l'enregistrement, joue, puis reviens ici voir les courbes et les conseils.", 13, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0));
            sub.TextWrapping = TextWrapping.Wrap;
            head.Children.Add(sub);
            Children.Add(head);
            if (!sensorsActive) { Children.Add(activateCard()); return; }

            // ---------- commandes
            var ctl = new StackPanel();
            var row = new DockPanel();
            recBtn = Ui.Button("Primary", Ui.IconLabel("", "Démarrer l'enregistrement"), Toggle);
            recBtn.IsEnabled = !still;
            DockPanel.SetDock(recBtn, Dock.Left);
            row.Children.Add(recBtn);
            recInfo = Ui.Text("", 13, FontWeights.Normal, "SubText", new Thickness(14, 0, 0, 0));
            recInfo.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(recInfo);
            ctl.Children.Add(row);
            var auto = Ui.Toggle("Démarrer tout seul quand un jeu plein écran tourne (et s'arrêter 3 min après l'avoir quitté)", TempRecorder.AutoRecord, on => TempRecorder.AutoRecord = on);
            auto.Margin = new Thickness(0, 12, 0, 0);
            auto.IsEnabled = !still;
            ctl.Children.Add(auto);
            var card = Ui.Card(ctl, new Thickness(18, 14, 18, 14)); card.Margin = new Thickness(0, 12, 0, 0);
            Children.Add(card);
            Children.Add(body);
            UpdateControls();
            ShowSession(TempRecorder.Recording ? TempRecorder.Current.File : TempRecorder.SessionFiles().FirstOrDefault());
        }

        void Toggle()
        {
            if (still) return;
            if (TempRecorder.Recording) TempRecorder.Stop(); else TempRecorder.Start(false, null);
            UpdateControls();
            ShowSession(TempRecorder.Recording ? TempRecorder.Current.File : TempRecorder.SessionFiles().FirstOrDefault());
        }

        void UpdateControls()
        {
            if (recBtn == null) return;
            var c = TempRecorder.Current;
            recBtn.Content = Ui.IconLabel(c != null ? "" : "", c != null ? "Arrêter l'enregistrement" : "Démarrer l'enregistrement");
            recInfo.Text = c != null ? "● Enregistrement en cours · " + TempRecorder.Dur(c.Duration) + (string.IsNullOrEmpty(c.Label) ? "" : " · " + c.Label) + (c.Auto ? " (lancé tout seul)" : "")
                : TempRecorder.SessionFiles().Count == 0 ? "Aucun enregistrement pour l'instant." : "";
            recInfo.Foreground = c != null ? new SolidColorBrush(Modules.C("#F87171")) : Ui.Res("SubText");
        }

        /// <summary>Appelé toutes les 2 s par la page : met à jour le bouton et la courbe en cours.</summary>
        public void Tick()
        {
            UpdateControls();
            var c = TempRecorder.Current;
            if (c != null && string.Equals(c.File, shownFile, StringComparison.OrdinalIgnoreCase) && c.Points.Count != shownCount) ShowSession(c.File);
            else if (c != null && shownFile == null) ShowSession(c.File);
        }

        void ShowSession(string file)
        {
            body.Children.Clear();
            shownFile = file;
            var files = TempRecorder.SessionFiles();
            if (file == null) { shownCount = -1; return; }
            var s = TempRecorder.Load(file);
            if (s == null) return;
            shownCount = s.Points.Count;
            var st = TempRecorder.Analyse(s);

            // ---------- titre de l'enregistrement
            var title = new DockPanel { Margin = new Thickness(4, 18, 0, 8) };
            if (!(TempRecorder.Recording && string.Equals(TempRecorder.Current.File, file, StringComparison.OrdinalIgnoreCase)))
            {
                var del = Ui.Button("Link", Ui.IconLabel("", "Mettre à la Corbeille"), () => Delete(file));
                del.IsEnabled = !still; DockPanel.SetDock(del, Dock.Right);
                title.Children.Add(del);
            }
            title.Children.Add(Ui.Text(s.Name.ToUpper(Fr), 11.5, FontWeights.SemiBold, "FaintText", new Thickness(0, 4, 0, 0)));
            body.Children.Add(title);

            if (s.Points.Count < 3)
            {
                body.Children.Add(Ui.Card(Ui.Text("Premières mesures dans quelques secondes…", 13, FontWeights.Normal, "SubText", new Thickness(0)), new Thickness(18, 14, 18, 14)));
            }
            else
            {
                // ---------- chiffres clés
                var tiles = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, -10, 0) };
                Func<string, string, string, Color, UIElement> tile = (label, value, subTxt, c) =>
                {
                    var p = new StackPanel();
                    var hr = new StackPanel { Orientation = Orientation.Horizontal };
                    hr.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(c), Margin = new Thickness(0, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center });
                    hr.Children.Add(Ui.Text(label, 12, FontWeights.Normal, "FaintText", new Thickness(0)));
                    p.Children.Add(hr);
                    p.Children.Add(Ui.Text(value, 22, FontWeights.Bold, "Text", new Thickness(0, 6, 0, 0)));
                    var sb = Ui.Text(subTxt, 11.5, FontWeights.Normal, "SubText", new Thickness(0, 1, 0, 0)); sb.TextWrapping = TextWrapping.NoWrap; sb.TextTrimming = TextTrimming.CharacterEllipsis; sb.ToolTip = subTxt;
                    p.Children.Add(sb);
                    var cd = Ui.Card(p, new Thickness(16, 12, 16, 12)); cd.Margin = new Thickness(0, 0, 10, 0);
                    return cd;
                };
                Func<double, string> deg = v => v > 0 ? Math.Round(v) + " °C" : "—";
                if (st.CpuMax > 0) tiles.Children.Add(tile("Processeur (max)", deg(st.CpuMax), "moyenne " + deg(st.CpuAvg) + (st.CpuPowerMax > 0 ? " · " + Math.Round(st.CpuPowerMax) + " W max" : ""), CpuC));
                if (st.GpuMax > 0) tiles.Children.Add(tile("Carte graphique (max)", deg(st.GpuMax), (st.HotMax > 0 ? "point chaud " + deg(st.HotMax) : "moyenne " + deg(st.GpuAvg)) + (st.GpuPowerMax > 0 ? " · " + Math.Round(st.GpuPowerMax) + " W" : ""), GpuC));
                if (st.CaseAvg > 0) tiles.Children.Add(tile("Air du boîtier", deg(st.CaseAvg), "moyenne · max " + deg(st.CaseMax), CaseC));
                if (st.CpuFanMax > 0) tiles.Children.Add(tile("Ventilateur processeur", Math.Round(st.CpuFanHot > 0 ? st.CpuFanHot : st.CpuFanMax) + " tr/min", "max " + Math.Round(st.CpuFanMax) + (st.CpuFanHot > 0 ? " · valeur quand ça chauffe" : ""), FanC[0]));
                body.Children.Add(tiles);

                // ---------- conseils
                if (st.Advice.Count > 0)
                {
                    var ac = adviceCard(st.Advice.OrderBy(a => a.Tone == SpecTone.Fix ? 0 : a.Tone == SpecTone.Check ? 1 : a.Tone == SpecTone.Info ? 2 : 3).ToList());
                    ((FrameworkElement)ac).Margin = new Thickness(0, 12, 0, 0);
                    body.Children.Add(ac);
                }

                // ---------- courbes
                var x = s.Points.Select(p => p.T).ToArray();
                Func<string, double[]> col = k => s.Points.Select(p => { double v; return p.V.TryGetValue(k, out v) ? v : double.NaN; }).ToArray();
                Func<string, bool> any = k => s.Points.Any(p => p.V.ContainsKey(k));
                var temps = new List<ChartSeries>();
                if (any("cpu.temp")) temps.Add(new ChartSeries { Name = "Processeur", Color = CpuC, Values = col("cpu.temp") });
                if (any("gpu.temp")) temps.Add(new ChartSeries { Name = "Carte graphique", Color = GpuC, Values = col("gpu.temp") });
                if (any("gpu.hot")) temps.Add(new ChartSeries { Name = "Point chaud carte gr.", Color = HotC, Values = col("gpu.hot"), Dashed = true });
                if (any("case.temp")) temps.Add(new ChartSeries { Name = "Boîtier", Color = CaseC, Values = col("case.temp") });
                if (any("ram.temp")) temps.Add(new ChartSeries { Name = "RAM", Color = RamC, Values = col("ram.temp"), Dashed = true });
                if (any("ssd.temp")) temps.Add(new ChartSeries { Name = "SSD", Color = SsdC, Values = col("ssd.temp"), Dashed = true });
                body.Children.Add(ChartCard("Températures", new LineChart { Unit = "°C", MinY = 20, MaxY = 100, Step = 20 }, x, temps));

                var fanKeys = s.Points.SelectMany(p => p.V.Keys).Where(k => k.StartsWith("fan.")).Distinct()
                    .Where(k => col(k).Where(v => !double.IsNaN(v)).DefaultIfEmpty(0).Max() > 50)
                    .OrderBy(k => k.IndexOf("CPU", StringComparison.OrdinalIgnoreCase) >= 0 ? 0 : k.IndexOf("Pump", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : k.IndexOf("GPU", StringComparison.OrdinalIgnoreCase) >= 0 ? 2 : 3).ThenBy(k => k).ToList();
                if (fanKeys.Count > 0)
                {
                    var fans = fanKeys.Select((k, i) => new ChartSeries { Name = k.Substring(4), Color = FanC[i % FanC.Length], Values = col(k) }).ToList();
                    body.Children.Add(ChartCard("Ventilateurs", new LineChart { Unit = "tr/min", MinY = 0, Step = 500 }, x, fans));
                }
                var power = new List<ChartSeries>();
                if (any("cpu.power")) power.Add(new ChartSeries { Name = "Processeur", Color = CpuC, Values = col("cpu.power") });
                if (any("gpu.power")) power.Add(new ChartSeries { Name = "Carte graphique", Color = GpuC, Values = col("gpu.power") });
                if (power.Count > 0) body.Children.Add(ChartCard("Consommation", new LineChart { Unit = "W", MinY = 0, Step = 25 }, x, power));
            }

            // ---------- autres enregistrements
            var others = files.Where(f => !string.Equals(f, file, StringComparison.OrdinalIgnoreCase)).Take(12).ToList();
            if (others.Count > 0)
            {
                body.Children.Add(Ui.Text("AUTRES ENREGISTREMENTS", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(4, 18, 0, 8)));
                var list = new StackPanel();
                foreach (var f in others)
                {
                    var o = TempRecorder.Load(f);
                    if (o == null) continue;
                    var ost = o.Points.Count > 2 ? TempRecorder.Analyse(o) : null;
                    var r = new DockPanel { Margin = new Thickness(16, 10, 16, 10), Background = Brushes.Transparent, Cursor = Cursors.Hand };
                    var right = Ui.Text(ost == null ? "" : "processeur " + (ost.CpuMax > 0 ? Math.Round(ost.CpuMax) + " °C" : "—") + "  ·  carte graphique " + (ost.GpuMax > 0 ? Math.Round(ost.GpuMax) + " °C" : "—"), 12, FontWeights.Normal, "SubText", new Thickness(12, 0, 0, 0));
                    DockPanel.SetDock(right, Dock.Right);
                    r.Children.Add(right);
                    var ic = Ui.Icon("", 13, "FaintText"); ic.Margin = new Thickness(0, 1, 10, 0); DockPanel.SetDock(ic, Dock.Left);
                    r.Children.Add(ic);
                    r.Children.Add(Ui.Text(o.Name, 13, FontWeights.Normal, "Text", new Thickness(0)));
                    string ff = f;
                    r.MouseLeftButtonUp += (a, e) => ShowSession(ff);
                    r.MouseEnter += (a, e) => r.Background = new SolidColorBrush(Color.FromArgb(0x08, 0xFF, 0xFF, 0xFF));
                    r.MouseLeave += (a, e) => r.Background = Brushes.Transparent;
                    if (list.Children.Count > 0) { var sep = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = r }; sep.SetResourceReference(Border.BorderBrushProperty, "Line"); list.Children.Add(sep); }
                    else list.Children.Add(r);
                }
                body.Children.Add(Ui.Card(list, new Thickness(0)));
            }
        }

        UIElement ChartCard(string title, LineChart chart, double[] x, List<ChartSeries> series)
        {
            var p = new StackPanel();
            var top = new DockPanel();
            var legend = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            foreach (var s in series)
            {
                var it = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0) };
                it.Children.Add(new Border { Width = 12, Height = 3, CornerRadius = new CornerRadius(1.5), Background = new SolidColorBrush(s.Color), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 6, 0), Opacity = s.Dashed ? 0.75 : 1 });
                it.Children.Add(Ui.Text(s.Name, 11.5, FontWeights.Normal, "SubText", new Thickness(0)));
                legend.Children.Add(it);
            }
            DockPanel.SetDock(legend, Dock.Right);
            top.Children.Add(legend);
            top.Children.Add(Ui.Text(title, 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            p.Children.Add(top);
            chart.Margin = new Thickness(0, 10, 0, 0);
            chart.SetData(x, series);
            p.Children.Add(chart);
            var card = Ui.Card(p, new Thickness(18, 14, 18, 10)); card.Margin = new Thickness(0, 12, 0, 0);
            return card;
        }

        void Delete(string file)
        {
            if (still) return;
            try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
            catch (Exception ex) { MessageBox.Show(Window.GetWindow(this), ex.Message, "Mon PC"); return; }
            Shell.Current.Toast("Enregistrement mis à la Corbeille", "");
            UpdateControls();
            ShowSession(TempRecorder.SessionFiles().FirstOrDefault());
        }
    }
}
