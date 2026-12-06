using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace MyDashboard.VeilleApp
{
    /// <summary>
    /// Courbe d'un prix dans le temps : en escalier (le prix reste le même jusqu'au relevé suivant),
    /// prolongée jusqu'à maintenant, avec la ligne du seuil d'alerte, le prix le plus bas marqué, et le survol.
    /// </summary>
    public class PriceChart : FrameworkElement
    {
        List<PricePoint> pts = new List<PricePoint>();
        double below;
        DateTime end;
        double hoverX = -1;
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        static readonly Color Line = Modules.C("#22D3EE"), Thresh = Modules.C("#34D399"), Low = Modules.C("#FBBF24");
        const double Left = 64, Right = 12, Top = 10, Bottom = 22;

        public PriceChart()
        {
            Height = 150;
            MouseMove += (s, e) => { hoverX = e.GetPosition(this).X; InvalidateVisual(); };
            MouseLeave += (s, e) => { hoverX = -1; InvalidateVisual(); };
            Cursor = Cursors.Cross;
        }

        public void SetData(List<PricePoint> points, double threshold, DateTime now)
        {
            pts = (points ?? new List<PricePoint>()).OrderBy(p => p.T).ToList();
            below = threshold; end = now;
            InvalidateVisual();
        }

        static Brush B(string key) { return (Brush)Application.Current.FindResource(key); }

        static FormattedText Txt(string s, double size, Brush b, bool bold = false)
        {
#pragma warning disable 618
            return new FormattedText(s, Fr, FlowDirection.LeftToRight, new Typeface((FontFamily)Application.Current.FindResource("Ui"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, b);
#pragma warning restore 618
        }

        /// <summary>Un pas « rond » pour l'axe des prix (1, 2, 5, 10, 20, 50…).</summary>
        public static double NiceStep(double span)
        {
            if (span <= 0) return 1;
            double raw = span / 4, mag = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            foreach (var m in new[] { 1, 2, 2.5, 5, 10 }) if (m * mag >= raw) return m * mag;
            return 10 * mag;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            double pw = w - Left - Right, ph = h - Top - Bottom;
            if (pw < 40 || ph < 30) return;
            var faint = B("FaintText");
            if (pts.Count == 0)
            {
                var e0 = Txt("Pas encore de relevé de prix", 12, faint);
                dc.DrawText(e0, new Point(Left + pw / 2 - e0.Width / 2, Top + ph / 2 - e0.Height / 2));
                return;
            }
            // axes
            DateTime t0 = pts[0].T, t1 = end > pts[pts.Count - 1].T ? end : pts[pts.Count - 1].T;
            if ((t1 - t0).TotalHours < 24) t0 = t1.AddHours(-24);
            double total = (t1 - t0).TotalSeconds;
            var vals = pts.Select(p => p.V).ToList();
            if (below > 0) vals.Add(below);
            double vmin = vals.Min(), vmax = vals.Max();
            double pad = Math.Max((vmax - vmin) * 0.12, Math.Max(vmax * 0.02, 1));
            double step = NiceStep(vmax - vmin + 2 * pad);
            double lo = Math.Floor((vmin - pad) / step) * step, hi = Math.Ceiling((vmax + pad) / step) * step;
            if (lo < 0) lo = 0;
            if (hi <= lo) hi = lo + step;
            Func<DateTime, double> px = t => Left + (t - t0).TotalSeconds / total * pw;
            Func<double, double> py = v => Top + ph - (v - lo) / (hi - lo) * ph;

            var grid = new Pen(new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)), 1);
            for (double v = lo; v <= hi + step * 0.01; v += step)
            {
                double y = Math.Round(py(v)) + 0.5;
                dc.DrawLine(grid, new Point(Left, y), new Point(w - Right, y));
                var t = Txt(Watcher.Money(Math.Round(v, 2)), 10.5, faint);
                dc.DrawText(t, new Point(Left - 8 - t.Width, y - t.Height / 2));
            }
            // dates : 2 à 6 repères
            double days = total / 86400;
            double[] dsteps = { 0.25, 0.5, 1, 2, 7, 14, 30, 61, 91, 182, 365 };
            double ds = dsteps.FirstOrDefault(s => days / s <= 6); if (ds == 0) ds = 365;
            var first = ds >= 1 ? t0.Date.AddDays(1) : t0.Date.AddHours(Math.Ceiling(t0.Hour / (ds * 24)) * ds * 24);
            double lastRight = -1;
            for (var d = first; d <= t1; d = d.AddHours(ds * 24))
            {
                double x = px(d);
                if (x < Left || x > w - Right) continue;
                var lab = Txt(ds < 1 ? d.ToString("HH:mm", Fr) : ds >= 30 ? d.ToString("MMM yy", Fr) : d.ToString("d MMM", Fr), 10.5, faint);
                double lx = Math.Min(w - Right - lab.Width, Math.Max(Left, x - lab.Width / 2));
                if (lx < lastRight + 6) continue;
                dc.DrawLine(grid, new Point(Math.Round(x) + 0.5, Top), new Point(Math.Round(x) + 0.5, Top + ph));
                dc.DrawText(lab, new Point(lx, h - Bottom + 5));
                lastRight = lx + lab.Width;
            }
            // seuil
            if (below > 0)
            {
                double y = Math.Round(py(below)) + 0.5;
                var pen = new Pen(new SolidColorBrush(Color.FromArgb(0xC0, Thresh.R, Thresh.G, Thresh.B)), 1.2) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) };
                dc.DrawLine(pen, new Point(Left, y), new Point(w - Right, y));
                var tl = Txt("alerte sous " + Watcher.Money(below), 10.5, new SolidColorBrush(Thresh));
                dc.DrawText(tl, new Point(Left + 6, y - tl.Height - 1 < Top ? y + 2 : y - tl.Height - 1));
            }
            // courbe en escalier + remplissage
            var geo = new StreamGeometry();
            var fill = new StreamGeometry();
            using (var g = geo.Open())
            using (var f = fill.Open())
            {
                var p0 = new Point(px(pts[0].T), py(pts[0].V));
                g.BeginFigure(p0, false, false);
                f.BeginFigure(new Point(p0.X, Top + ph), true, true);
                f.LineTo(p0, false, false);
                double prevY = p0.Y;
                for (int i = 1; i < pts.Count; i++)
                {
                    double x = px(pts[i].T), y = py(pts[i].V);
                    g.LineTo(new Point(x, prevY), true, true); g.LineTo(new Point(x, y), true, true);
                    f.LineTo(new Point(x, prevY), false, false); f.LineTo(new Point(x, y), false, false);
                    prevY = y;
                }
                g.LineTo(new Point(px(t1), prevY), true, true);
                f.LineTo(new Point(px(t1), prevY), false, false);
                f.LineTo(new Point(px(t1), Top + ph), false, false);
            }
            geo.Freeze(); fill.Freeze();
            var grad = new LinearGradientBrush(Color.FromArgb(0x40, Line.R, Line.G, Line.B), Color.FromArgb(0x00, Line.R, Line.G, Line.B), 90);
            dc.DrawGeometry(grad, null, fill);
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(Line), 2) { LineJoin = PenLineJoin.Round }, geo);
            foreach (var p in pts) dc.DrawEllipse(new SolidColorBrush(Line), null, new Point(px(p.T), py(p.V)), 2.2, 2.2);
            // le plus bas
            if (pts.Count > 1)
            {
                var m = pts.OrderBy(p => p.V).ThenByDescending(p => p.T).First();
                var mp = new Point(px(m.T), py(m.V));
                dc.DrawEllipse(new SolidColorBrush(Low), new Pen(B("Text"), 1), mp, 4, 4);
                var ml = Txt("plus bas " + Watcher.Money(m.V), 10.5, new SolidColorBrush(Low));
                double mx = Math.Min(w - Right - ml.Width, Math.Max(Left + 2, mp.X - ml.Width / 2));
                double my = mp.Y + 6 + ml.Height > Top + ph ? mp.Y - 6 - ml.Height : mp.Y + 6;
                dc.DrawText(ml, new Point(mx, my));
            }
            // survol
            if (hoverX >= Left && hoverX <= w - Right)
            {
                var t = t0.AddSeconds((hoverX - Left) / pw * total);
                var cur = pts.LastOrDefault(p => p.T <= t) ?? pts[0];
                double x = hoverX;
                dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF)), 1), new Point(x, Top), new Point(x, Top + ph));
                dc.DrawEllipse(new SolidColorBrush(Line), null, new Point(x, py(cur.V)), 3.5, 3.5);
                var a = Txt(t.ToString("ddd d MMM, HH:mm", Fr), 11, faint);
                var b = Txt(Watcher.Money(cur.V), 12.5, B("Text"), true);
                double bw = Math.Max(a.Width, b.Width) + 20, bh = a.Height + b.Height + 12;
                double bx = x + 12 + bw > w - Right ? x - 12 - bw : x + 12, by = Top + 2;
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0xF0, 0x1B, 0x1E, 0x2A)), new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), 1), new Rect(bx, by, bw, bh), 6, 6);
                dc.DrawText(a, new Point(bx + 10, by + 6));
                dc.DrawText(b, new Point(bx + 10, by + 6 + a.Height + 1));
            }
        }
    }
}
