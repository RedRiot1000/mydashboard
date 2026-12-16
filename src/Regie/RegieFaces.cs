using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MyDashboard.RegieApp
{
    /// <summary>Une surface dessinée : le widget n'est plus une carte avec du texte, il a sa propre forme.
    /// « Level » (0 à 1) glisse doucement d'une valeur à l'autre.</summary>
    public class Face : FrameworkElement
    {
        public static readonly DependencyProperty LevelProperty = DependencyProperty.Register("Level", typeof(double), typeof(Face), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public double Level { get { return (double)GetValue(LevelProperty); } }

        /// <summary>Le dessin. Une autre présentation peut le remplacer sans toucher à la souris ni aux données.</summary>
        public Action<DrawingContext, double, double, Face> Paint;
        public static int Failed; public static string LastError;   // pour les tests
        double goal = double.NaN;

        public Face(Action<DrawingContext, double, double, Face> draw) { Paint = draw; ClipToBounds = true; }

        public void Go(double to, bool still)
        {
            to = double.IsNaN(to) ? 0 : Math.Max(0, Math.Min(1, to));
            if (Math.Abs(to - goal) < .004) return;
            bool first = double.IsNaN(goal);
            goal = to;
            if (still || first || !IsVisible) { BeginAnimation(LevelProperty, null); SetValue(LevelProperty, to); return; }
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(450)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
            Timeline.SetDesiredFrameRate(a, 30);
            BeginAnimation(LevelProperty, a);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 6 || h < 6) return;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));   // pour que la souris le trouve partout
            // un dessin raté laisse la case vide : il ne doit jamais arrêter MyDashboard
            try { Paint(dc, w, h, this); } catch (Exception ex) { Failed++; LastError = ex.Message + " | " + (ex.StackTrace ?? "").Split('\n').Skip(1).FirstOrDefault(x => x.Contains("RegieBoard")); }
        }
    }

    /// <summary>Les couleurs et la police d'un widget dessiné, d'après son apparence.</summary>
    public class Ink
    {
        public Brush Main, Soft, Faint;
        public Color A, B, Ground;
        public Typeface Face, Bold;

        public static Ink Of(BlockPlace b)
        {
            var i = new Ink { Main = Ui.Text, Soft = Ui.Dim, Faint = Ui.Faint };
            Color c, c2;
            if (Look.TextColor(b, out c))
            {
                i.Main = new SolidColorBrush(c); i.Soft = new SolidColorBrush(Color.FromArgb(0xC8, c.R, c.G, c.B)); i.Faint = new SolidColorBrush(Color.FromArgb(0x90, c.R, c.G, c.B));
            }
            if (Look.Hex(Widgets.Get(b, "lktxt2"), out c2)) i.Main = new LinearGradientBrush(i.Main is SolidColorBrush && Look.TextColor(b, out c) ? c : Colors.White, c2, new Point(0, 0), new Point(1, .6));
            if (Look.Hex(Widgets.Get(b, "lkacc"), out c)) { i.A = c; double h, s, v; Look.ToHsv(c, out h, out s, out v); i.B = Look.Hsv((h + 16) % 360, s, v); }
            else
            {
                i.A = ((SolidColorBrush)Ui.Accent).Color;
                var g = Ui.AccentFill as LinearGradientBrush;
                i.B = g != null && g.GradientStops.Count > 1 ? g.GradientStops[g.GradientStops.Count - 1].Color : i.A;
            }
            string font = Widgets.Get(b, "lkpol"), gr = Widgets.Get(b, "lkgras");
            var fam = font.Length > 0 && Look.Fonts.Any(x => x.Split('|')[0] == font) ? new FontFamily(font + ", Segoe UI") : new FontFamily("Segoe UI Variable Display, Segoe UI");
            var slant = gr == "i" || gr == "gi" ? FontStyles.Italic : FontStyles.Normal;
            i.Face = new Typeface(fam, slant, gr == "1" || gr == "gi" ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
            i.Bold = new Typeface(fam, slant, gr == "n" || gr == "i" ? FontWeights.Normal : FontWeights.SemiBold, FontStretches.Normal);
            return i;
        }

        public static Color Fade(Color c, double a) { return Color.FromArgb((byte)Math.Max(0, Math.Min(255, a * 255)), c.R, c.G, c.B); }
        public static Color Mix(Color a, Color b, double t) { return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t)); }
        /// <summary>Le rail vide derrière une jauge : clair sur un fond sombre, sombre sur un fond clair.</summary>
        public Brush Rail { get { var s = Main as SolidColorBrush; bool dark = s != null && Themes.Light(s.Color) < .45; return new SolidColorBrush(Color.FromArgb(dark ? (byte)0x22 : (byte)0x1C, dark ? (byte)0 : (byte)255, dark ? (byte)0 : (byte)255, dark ? (byte)0 : (byte)255)); } }
        public Brush Line(Rect r) { var g = new LinearGradientBrush(A, B, new Point(r.Left, r.Bottom), new Point(r.Right, r.Top)) { MappingMode = BrushMappingMode.Absolute }; return g; }
    }

    /// <summary>De quoi dessiner : texte ajusté, arcs, jauges.</summary>
    public static class Pen2
    {
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        /// <summary>Un texte centré sur ce point, aussi grand que la place le permet. Rend sa taille de police.</summary>
        public static double Text(DrawingContext dc, string s, double cx, double cy, double maxW, double maxH, Brush color, Typeface face, double biggest = 400, TextAlignment al = TextAlignment.Center)
        {
            if (string.IsNullOrEmpty(s) || maxW < 4 || maxH < 4) return 0;
            var probe = new FormattedText(s, Fr, FlowDirection.LeftToRight, face, 100, color);
            double size = Math.Min(biggest, Math.Min(maxW / Math.Max(1, probe.WidthIncludingTrailingWhitespace), maxH / Math.Max(1, probe.Height)) * 100);
            if (size < 8)
            {
                size = Math.Min(8, maxH / 1.3);
                probe = new FormattedText(s, Fr, FlowDirection.LeftToRight, face, size, color) { MaxTextWidth = maxW, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            }
            else probe.SetFontSize(size);
            double x = al == TextAlignment.Left ? cx : al == TextAlignment.Right ? cx - probe.Width : cx - probe.Width / 2;
            dc.DrawText(probe, new Point(x, cy - probe.Height / 2));
            return size;
        }

        public static Point At(double cx, double cy, double r, double deg) { double a = (deg - 90) * Math.PI / 180; return new Point(cx + r * Math.Cos(a), cy + r * Math.Sin(a)); }

        /// <summary>Un arc de cercle. 0° est en haut, dans le sens des aiguilles d'une montre.</summary>
        public static void Arc(DrawingContext dc, double cx, double cy, double r, double from, double sweep, Pen pen)
        {
            if (r < 1 || sweep <= .2) return;
            if (sweep >= 359.8) { dc.DrawEllipse(null, pen, new Point(cx, cy), r, r); return; }
            var g = new StreamGeometry();
            using (var s = g.Open())
            {
                s.BeginFigure(At(cx, cy, r, from), false, false);
                s.ArcTo(At(cx, cy, r, from + sweep), new Size(r, r), 0, sweep > 180, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }

        public static Pen Round(Brush b, double t) { return new Pen(b, t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; }

        /// <summary>Une jauge en arc, avec un halo léger autour de la partie remplie.</summary>
        public static void Gauge(DrawingContext dc, double cx, double cy, double r, double thick, double from, double span, double level, Brush fill, Color glow, Brush rail)
        {
            Arc(dc, cx, cy, r, from, span, Round(rail, thick));
            if (level <= .003) return;
            Arc(dc, cx, cy, r, from, span * level, Round(new SolidColorBrush(Ink.Fade(glow, .16)), thick * 2.1));
            Arc(dc, cx, cy, r, from, span * level, Round(new SolidColorBrush(Ink.Fade(glow, .2)), thick * 1.5));
            Arc(dc, cx, cy, r, from, span * level, Round(fill, thick));
        }

        public static Geometry Smooth(IList<Point> p, double floor)
        {
            var g = new StreamGeometry();
            using (var s = g.Open())
            {
                bool closed = !double.IsNaN(floor);
                if (closed) { s.BeginFigure(new Point(p[0].X, floor), true, true); s.LineTo(p[0], false, true); } else s.BeginFigure(p[0], false, false);
                for (int i = 1; i < p.Count; i++)
                {
                    double mx = (p[i - 1].X + p[i].X) / 2;
                    s.BezierTo(new Point(mx, p[i - 1].Y), new Point(mx, p[i].Y), p[i], true, true);
                }
                if (closed) s.LineTo(new Point(p[p.Count - 1].X, floor), false, true);
            }
            g.Freeze();
            return g;
        }
    }

    public partial class RegieBoard
    {
        static string Allure(BlockPlace b) { return Widgets.Get(b, "allure"); }

        /// <summary>Le nombre au début d'un texte (« 34 ms », « 6,2 Go »), ou NaN.</summary>
        public static double Number(string s)
        {
            var m = Regex.Match(s ?? "", @"-?\d+(?:[,.]\d+)?");
            double v;
            return m.Success && double.TryParse(m.Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN;
        }

        /// <summary>Où en est une mesure sur son échelle, de 0 à 1.</summary>
        public static double Share01(string m, double v)
        {
            if (double.IsNaN(v)) return 0;
            double lo = 0, hi = 100;
            if (m == "ping") hi = 150; else if (m == "box") hi = 50; else if (m == "fps") hi = 240; else if (m == "gpuc" || m == "cpuc") { lo = 25; hi = 100; } else if (m == "ram") hi = RamTotal();
            return Math.Max(0, Math.Min(1, (v - lo) / (hi - lo)));
        }

        static double ramTotal;
        static double RamTotal()
        {
            if (ramTotal > 0) return ramTotal;
            try { var mi = new MemInfo(); if (GlobalMemoryStatusEx(mi)) ramTotal = mi.Total / 1073741824.0; } catch { }
            if (ramTotal < 1) ramTotal = 16;
            return ramTotal;
        }

        // ---------------------------------------------------------------- heure et date

        static readonly string[] Units = { "minuit", "une", "deux", "trois", "quatre", "cinq", "six", "sept", "huit", "neuf", "dix", "onze", "midi", "treize", "quatorze", "quinze", "seize", "dix-sept", "dix-huit", "dix-neuf", "vingt", "vingt et une", "vingt-deux", "vingt-trois" };

        /// <summary>L'heure en toutes lettres, en deux lignes : « vingt et une heures » puis « quarante-deux ».</summary>
        public static string[] InWords(DateTime t)
        {
            int h = t.Hour, m = t.Minute;
            string top = h == 0 ? "minuit" : h == 12 ? "midi" : Units[h] + (h == 1 ? " heure" : " heures");
            if (m == 0) return new[] { top, "pile" };
            string[] small = { "", "une", "deux", "trois", "quatre", "cinq", "six", "sept", "huit", "neuf", "dix", "onze", "douze", "treize", "quatorze", "quinze", "seize" }, tens = { "", "dix", "vingt", "trente", "quarante", "cinquante" };
            string low = m <= 16 ? small[m] : tens[m / 10] + (m % 10 == 0 ? "" : m % 10 == 1 && m > 20 ? " et une" : "-" + small[m % 10]);
            return new[] { top, low };
        }

        /// <summary>Une heure dessinée : aiguilles, anneaux, volets, chiffres géants ou toutes lettres. « now » donne l'heure (d'ici, ou d'ailleurs), « name » la légende.</summary>
        Widget FaceClock(BlockPlace b, Func<DateTime> now, string name)
        {
            string how = Allure(b);
            bool sec = Widgets.Get(b, "sec") == "1";
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                var t = now();
                double low = string.IsNullOrEmpty(name) ? 0 : Math.Min(24, h * .16);
                if (low > 0) Pen2.Text(dc, name, w / 2, h - low * .55, w * .94, low, ink.Soft, ink.Bold, 16);
                h -= low;
                double cx = w / 2, cy = h / 2, r = Math.Min(w, h) / 2 - 3;
                if (how == "aig")
                {
                    for (int i = 0; i < 60; i++)
                    {
                        bool big = i % 5 == 0;
                        if (!big && r < 60) continue;
                        dc.DrawLine(Pen2.Round(big ? ink.Soft : ink.Rail, big ? Math.Max(1.4, r * .022) : 1), Pen2.At(cx, cy, r * (big ? .88 : .93), i * 6), Pen2.At(cx, cy, r * .97, i * 6));
                    }
                    double hh = (t.Hour % 12 + t.Minute / 60.0) * 30, mm = (t.Minute + t.Second / 60.0) * 6;
                    dc.DrawLine(Pen2.Round(ink.Main, Math.Max(2.4, r * .07)), Pen2.At(cx, cy, r * .1, hh), Pen2.At(cx, cy, r * .5, hh));
                    dc.DrawLine(Pen2.Round(ink.Main, Math.Max(1.8, r * .045)), Pen2.At(cx, cy, r * .1, mm), Pen2.At(cx, cy, r * .76, mm));
                    var acc = new SolidColorBrush(ink.A);
                    if (sec) dc.DrawLine(Pen2.Round(acc, Math.Max(1, r * .018)), Pen2.At(cx, cy, r * .16, t.Second * 6 + 180), Pen2.At(cx, cy, r * .84, t.Second * 6));
                    dc.DrawEllipse(acc, null, new Point(cx, cy), Math.Max(2.5, r * .055), Math.Max(2.5, r * .055));
                }
                else if (how == "ann")
                {
                    double th = Math.Max(3, r * .1), r1 = r - th;
                    var line = ink.Line(new Rect(cx - r, cy - r, r * 2, r * 2));
                    Pen2.Gauge(dc, cx, cy, r1, th, 0, 360, (t.Hour * 60 + t.Minute) / 1440.0, line, ink.A, ink.Rail);
                    Pen2.Gauge(dc, cx, cy, r1 - th * 1.7, th * .7, 0, 360, (t.Minute * 60 + t.Second) / 3600.0, new SolidColorBrush(ink.B), ink.B, ink.Rail);
                    if (sec) Pen2.Gauge(dc, cx, cy, r1 - th * 2.9, th * .4, 0, 360, t.Second / 60.0, ink.Soft, Colors.Transparent, ink.Rail);
                    Pen2.Text(dc, t.ToString("HH:mm"), cx, cy, r * (sec ? .96 : 1.12), r * .7, ink.Main, ink.Bold);
                }
                else if (how == "vol")
                {
                    string d = t.ToString(sec ? "HHmmss" : "HHmm");
                    int n = d.Length;
                    double gap = Math.Min(w, h * 2) * .02, between = gap * 4, cw = (w - gap * (n - 1) - (n / 2 - 1) * between) / n, ch = Math.Min(h * .96, cw * 1.55);
                    cw = Math.Min(cw, ch / 1.2);
                    double x = (w - (cw * n + gap * (n - 1) + (n / 2 - 1) * between)) / 2, y = (h - ch) / 2, rad = cw * .13;
                    for (int i = 0; i < n; i++)
                    {
                        var card = new Rect(x, y, cw, ch);
                        dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(0x2B, 0x31, 0x3F), Color.FromRgb(0x14, 0x18, 0x22), 90), null, card, rad, rad);
                        dc.PushClip(new RectangleGeometry(new Rect(x, y, cw, ch / 2)));
                        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x12, 255, 255, 255)), null, card, rad, rad);
                        dc.Pop();
                        Pen2.Text(dc, d.Substring(i, 1), x + cw / 2, y + ch / 2, cw * .8, ch * 1.02, Widgets.Get(b, "lktxt").Length > 0 ? ink.Main : Brushes.White, ink.Bold);
                        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xC0, 5, 7, 12)), null, new Rect(x, y + ch / 2 - Math.Max(1, ch * .01), cw, Math.Max(2, ch * .02)));
                        x += cw + gap + (i % 2 == 1 ? between : 0);
                    }
                }
                else if (how == "let")
                {
                    var lines = InWords(t);
                    double s = Pen2.Text(dc, lines[0], cx, h * .32, w * .94, h * .42, ink.Main, ink.Bold);
                    Pen2.Text(dc, lines[1], cx, h * .7, w * .94, h * .42, new SolidColorBrush(ink.A), ink.Face, s * 1.05);
                }
                else if (how == "pile")
                {
                    // les heures au-dessus des minutes, comme sur un téléphone
                    Pen2.Text(dc, t.ToString("HH"), cx, h * .27, w * .95, h * .62, ink.Main, ink.Bold);
                    Pen2.Text(dc, t.ToString("mm"), cx, h * .73, w * .95, h * .62, ink.Line(new Rect(0, h * .5, w, h * .5)), ink.Bold);
                }
                else
                {
                    var light = new Typeface(ink.Face.FontFamily, ink.Face.Style, FontWeights.Light, FontStretches.Normal);
                    Pen2.Text(dc, t.ToString(sec ? "HH:mm:ss" : "HH:mm"), cx, cy, w * .98, h * 1.25, ink.Main, Widgets.Get(b, "lkgras").Length > 0 ? ink.Bold : light);
                }
            });
            return new Widget { Place = b, View = face, Tick = () => face.InvalidateVisual(), Demo = () => face.InvalidateVisual() };
        }

        Widget FaceDate(BlockPlace b)
        {
            bool leaf = Allure(b) == "feu";
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                var t = DateTime.Now;
                string day = t.ToString("dddd", FrC), month = t.ToString("MMMM", FrC);
                if (leaf)
                {
                    double s = Math.Min(w, h * .95), x = (w - s) / 2, y = (h - s * 1.04) / 2, head = s * .27, rad = s * .12;
                    var page = new Rect(x + 2, y + 2, s - 4, s * 1.04 - 4);
                    dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(0xFB, 0xFB, 0xFD), Color.FromRgb(0xDF, 0xE3, 0xEB), 90), null, page, rad, rad);
                    dc.PushClip(new RectangleGeometry(new Rect(page.X, page.Y, page.Width, head)));
                    dc.DrawRoundedRectangle(new LinearGradientBrush(ink.A, ink.B, 0), null, page, rad, rad);
                    dc.Pop();
                    Pen2.Text(dc, month.ToUpper(FrC), w / 2, page.Y + head / 2, page.Width * .84, head * .74, Brushes.White, ink.Bold);
                    Pen2.Text(dc, t.Day.ToString(), w / 2, page.Y + head + (page.Height - head) * .4, page.Width * .8, (page.Height - head) * .95, new SolidColorBrush(Color.FromRgb(0x1B, 0x20, 0x2C)), ink.Bold);
                    Pen2.Text(dc, day, w / 2, page.Bottom - page.Height * .1, page.Width * .8, page.Height * .15, new SolidColorBrush(Color.FromRgb(0x6A, 0x73, 0x86)), ink.Bold);
                    return;
                }
                // le quantième géant, le jour et le mois à côté
                bool wide = w > h * 1.5;
                if (wide)
                {
                    double left = Math.Min(w * .42, h * 1.25);
                    Pen2.Text(dc, t.Day.ToString(), left / 2, h / 2, left * .94, h * 1.25, ink.Line(new Rect(0, 0, left, h)), ink.Bold);
                    double s2 = Pen2.Text(dc, day, left + w * .03, h * .34, w - left - w * .05, h * .4, ink.Main, ink.Bold, 400, TextAlignment.Left);
                    Pen2.Text(dc, month + " " + t.Year, left + w * .03, h * .68, w - left - w * .05, h * .3, ink.Soft, ink.Face, Math.Max(9, s2 * .8), TextAlignment.Left);
                    return;
                }
                Pen2.Text(dc, day, w / 2, h * .12, w * .92, h * .2, ink.Soft, ink.Bold);
                Pen2.Text(dc, t.Day.ToString(), w / 2, h * .5, w * .95, h * .78, ink.Line(new Rect(0, 0, w, h)), ink.Bold);
                Pen2.Text(dc, month, w / 2, h * .88, w * .92, h * .2, ink.Main, ink.Bold);
            });
            return new Widget { Place = b, View = face, Tick = () => face.InvalidateVisual(), Demo = () => face.InvalidateVisual() };
        }

        /// <summary>Le compte à rebours en grands chiffres : jours, heures, minutes, secondes.</summary>
        Widget FaceRebours(BlockPlace b)
        {
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                string nm = Widgets.Get(b, "nom");
                double top = nm.Length > 0 ? h * .22 : 0;
                if (top > 0) Pen2.Text(dc, nm, w / 2, top * .5, w * .94, top * .85, ink.Soft, ink.Bold, 22);
                var d = still ? DateTime.Now.AddHours(52).AddMinutes(14) : WidgetTime.ParseDate(Widgets.Get(b, "date"), DateTime.Now);
                if (d == null) { Pen2.Text(dc, "À régler", w / 2, h / 2, w * .9, h * .4, ink.Faint, ink.Bold, 30); return; }
                var left = d.Value - DateTime.Now;
                if (left.TotalSeconds <= 0) { Pen2.Text(dc, "C'est l'heure !", w / 2, top + (h - top) / 2, w * .94, (h - top) * .8, new SolidColorBrush(ink.A), ink.Bold); return; }
                int[] v = { (int)left.TotalDays, left.Hours, left.Minutes, left.Seconds };
                string[] u = { "jours", "heures", "min", "sec" };
                double cw = w / 4, ch = h - top;
                double size = 400;
                for (int i = 0; i < 4; i++) size = Math.Min(size, Math.Min(cw * .84 / Math.Max(2, v[i].ToString().Length) * 1.7, ch * .62 / 1.33));
                for (int i = 0; i < 4; i++)
                {
                    Pen2.Text(dc, i == 0 ? v[i].ToString() : v[i].ToString("00"), cw * (i + .5), top + ch * .38, cw, ch, i == 3 ? (Brush)new SolidColorBrush(ink.A) : ink.Main, ink.Bold, size);
                    Pen2.Text(dc, i == 0 && v[0] < 2 ? "jour" : i == 1 && v[1] < 2 ? "heure" : u[i], cw * (i + .5), top + ch * .83, cw * .8, ch * .2, ink.Soft, ink.Face, Math.Max(9, size * .34));
                }
            });
            return new Widget { Place = b, View = face, Tick = () => face.InvalidateVisual(), Demo = () => face.InvalidateVisual() };
        }

        // ---------------------------------------------------------------- mesures

        /// <summary>Une jauge dessinée à partir d'une valeur, de son texte et de sa couleur d'alerte (null : celles du widget).</summary>
        void DrawMeter(DrawingContext dc, double w, double h, Face f, BlockPlace b, string how, string text, string label, Brush alert)
        {
            var ink = Ink.Of(b);
            var warn = alert as SolidColorBrush;
            if (warn != null) { ink.A = warn.Color; ink.B = Ink.Mix(warn.Color, Colors.White, .25); }
            double cx = w / 2, lv = f.Level;
            Brush value = warn ?? ink.Main;
            if (DrawMeter2(dc, w, h, b, ink, how, text, label, value, lv)) return;
            if (how == "ann")
            {
                double r = Math.Min(w, h) / 2 - 2, th = Math.Max(4, r * .15);
                r -= th * 1.05;
                Pen2.Gauge(dc, cx, h / 2, r, th, 0, 360, lv, ink.Line(new Rect(cx - r, h / 2 - r, r * 2, r * 2)), ink.A, ink.Rail);
                Pen2.Text(dc, text, cx, h / 2 - r * .1, r * 1.35, r * .62, value, ink.Bold);
                Pen2.Text(dc, label, cx, h / 2 + r * .42, r * 1.2, r * .3, ink.Soft, ink.Face, 18);
            }
            else if (how == "cad")
            {
                // un compteur de voiture : arc de 240°, graduations, aiguille
                double r = Math.Min(w / 2, h / 1.8) - 3, cy = r + 3 + (h - r * 1.8) / 2 * .6, th = Math.Max(3, r * .09);
                double rr = r - th;
                Pen2.Gauge(dc, cx, cy, rr, th, -120, 240, lv, ink.Line(new Rect(cx - r, cy - r, r * 2, r * 2)), ink.A, ink.Rail);
                for (int i = 0; i <= 10; i++) dc.DrawLine(Pen2.Round(i / 10.0 <= lv + .001 ? ink.Soft : ink.Rail, Math.Max(1, r * .018)), Pen2.At(cx, cy, rr - th * 1.3, -120 + i * 24), Pen2.At(cx, cy, rr - th * (i % 5 == 0 ? 2.5 : 1.9), -120 + i * 24));
                double a = -120 + 240 * lv;
                var needle = new StreamGeometry();
                using (var s = needle.Open()) { s.BeginFigure(Pen2.At(cx, cy, rr * .68, a), true, true); s.LineTo(Pen2.At(cx, cy, r * .055, a + 90), true, true); s.LineTo(Pen2.At(cx, cy, r * .055, a - 90), true, true); }
                dc.DrawGeometry(new SolidColorBrush(ink.A), null, needle);
                dc.DrawEllipse(new SolidColorBrush(ink.A), null, new Point(cx, cy), r * .08, r * .08);
                Pen2.Text(dc, text, cx, cy + r * .4, r * .95, r * .36, value, ink.Bold);
                Pen2.Text(dc, label, cx, cy + r * .64, r * .85, r * .2, ink.Soft, ink.Face, 16);
            }
            else if (how == "liq")
            {
                // une bulle qui se remplit
                double r = Math.Min(w, h) / 2 - 4, cy = h / 2;
                var globe = new EllipseGeometry(new Point(cx, cy), r, r);
                dc.DrawGeometry(new RadialGradientBrush(Ink.Fade(ink.A, .05), Ink.Fade(ink.A, .2)), null, globe);
                dc.PushClip(globe);
                double y = cy + r - 2 * r * Math.Max(.04, lv);
                for (int k = 0; k < 2; k++)
                {
                    var p = new List<Point>();
                    for (int i = 0; i <= 16; i++) p.Add(new Point(cx - r + 2 * r * i / 16.0, y + (k == 0 ? -1 : 1) * r * .06 * Math.Sin(i / 16.0 * Math.PI * 2.6 + k * 1.4)));
                    dc.DrawGeometry(k == 0 ? (Brush)new SolidColorBrush(Ink.Fade(ink.B, .5)) : new LinearGradientBrush(ink.A, Ink.Mix(ink.A, Colors.Black, .35), 90), null, Pen2.Smooth(p, cy + r + 2));
                }
                dc.Pop();
                dc.DrawEllipse(null, new Pen(new SolidColorBrush(Ink.Fade(ink.A, .7)), Math.Max(1.5, r * .035)), new Point(cx, cy), r, r);
                dc.DrawEllipse(new LinearGradientBrush(Color.FromArgb(0x2C, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90), null, new Point(cx, cy - r * .6), r * .55, r * .28);
                Pen2.Text(dc, text, cx, cy - r * .02, r * 1.4, r * .6, Brushes.White, ink.Bold);
                Pen2.Text(dc, label, cx, cy + r * .42, r * 1.15, r * .26, new SolidColorBrush(Color.FromArgb(0xD8, 255, 255, 255)), ink.Bold, 16);
            }
            else if (how == "led")
            {
                // une rangée de barres lumineuses qui montent
                double top = h * .46, y = top + h * .06, bh = h - y - 2;
                int n = Math.Max(8, Math.Min(26, (int)(w / 9)));
                double bw = w / n;
                Pen2.Text(dc, text, 2, top * .52, w * .56, top, value, ink.Bold, 400, TextAlignment.Left);
                Pen2.Text(dc, label, w - 2, top * .62, w * .32, top * .5, ink.Soft, ink.Face, 15, TextAlignment.Right);
                for (int i = 0; i < n; i++)
                {
                    double share = (i + 1.0) / n, lh = bh * (.35 + .65 * share);
                    bool on = share <= lv + .5 / n;
                    var r = new Rect(i * bw + bw * .16, y + bh - lh, bw * .68, lh);
                    if (on) dc.DrawRoundedRectangle(new SolidColorBrush(Ink.Fade(Ink.Mix(ink.A, ink.B, share), .22)), null, new Rect(r.X - bw * .14, r.Y - 2, r.Width + bw * .28, r.Height + 4), bw * .4, bw * .4);
                    dc.DrawRoundedRectangle(on ? (Brush)new SolidColorBrush(Ink.Mix(ink.A, ink.B, share)) : ink.Rail, null, r, bw * .3, bw * .3);
                }
            }
            else
            {
                // chiffre géant et trait fin
                double foot = Math.Max(3, h * .035);
                Pen2.Text(dc, text, cx, h * .38, w * .97, h * .78, value, ink.Bold);
                Pen2.Text(dc, label, cx, h * .78, w * .9, h * .18, ink.Soft, ink.Face, 18);
                dc.DrawRoundedRectangle(ink.Rail, null, new Rect(w * .1, h - foot - 1, w * .8, foot), foot / 2, foot / 2);
                if (lv > .01) dc.DrawRoundedRectangle(ink.Line(new Rect(w * .1, 0, w * .8, h)), null, new Rect(w * .1, h - foot - 1, w * .8 * lv, foot), foot / 2, foot / 2);
            }
        }

        /// <summary>Donne une forme dessinée à un widget qui affiche une valeur (v) et sa légende (l) : il garde ses calculs, seul le dessin change.</summary>
        Widget DressMeter(Widget w, TextBlock v, TextBlock l, Func<double> level)
        {
            var b = w.Place;
            string how = Allure(b);
            if (how.Length == 0) return w;
            Face face = null;
            face = new Face((dc, aw, ah, f) => DrawMeter(dc, aw, ah, f, b, how, v.Text, l.Text, ReferenceEquals(v.Foreground, Ui.Red) || ReferenceEquals(v.Foreground, Orange) ? v.Foreground : null));
            face.ToolTip = w.View.ToolTip;
            w.View = face;
            Action tick = w.Tick, demo = w.Demo;
            string shown = null;
            Action after = () =>
            {
                face.Go(level(), still);
                string now = v.Text + "|" + l.Text + "|" + (ReferenceEquals(v.Foreground, Ui.Red) ? "r" : ReferenceEquals(v.Foreground, Orange) ? "o" : "");
                if (now != shown) { shown = now; face.InvalidateVisual(); }
            };
            w.Tick = () => { tick(); after(); };
            w.Demo = () => { if (demo != null) demo(); else tick(); after(); };
            return w;
        }

        Widget FaceCurve(BlockPlace b)
        {
            bool temp = Widgets.Get(b, "m") == "temp";
            IList<double> vals = new List<double>();
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                var ok = vals.Where(x => x >= 0).ToList();
                string label = temp ? "Carte graphique" : "Ping";
                if (ok.Count < 2)
                {
                    var flat = Enumerable.Range(0, 9).Select(i => new Point(w * i / 8.0, h * (.62 + .05 * Math.Sin(i * 1.1)))).ToList();
                    dc.DrawGeometry(null, Pen2.Round(ink.Rail, 2), Pen2.Smooth(flat, double.NaN));
                    Pen2.Text(dc, label + " : pendant une partie", w / 2, h * .34, w * .9, h * .24, ink.Faint, ink.Face, 13);
                    return;
                }
                double worst = ok.Max(), lo = temp ? Math.Max(0, ok.Min() - 5) : 0, hi = Math.Max(temp ? lo + 15 : 60, worst * 1.08), top = h * .34;
                int lost = vals.Count(x => x < 0);
                int heat = temp ? GameText.TempLevel(worst, false) : lost > 0 ? 2 : worst >= 150 ? 1 : 0;
                var c = heat >= 2 ? ((SolidColorBrush)Ui.Red).Color : heat == 1 ? ((SolidColorBrush)Orange).Color : ink.A;
                var p = new List<Point>();
                for (int i = 0; i < vals.Count; i++) p.Add(new Point(w * i / (vals.Count - 1.0), vals[i] < 0 ? top : h - 3 - (h - 3 - top) * Math.Max(0, Math.Min(1, (vals[i] - lo) / (hi - lo)))));
                if (Shows.Is(b)) DrawCurve2(dc, w, h, ink, Allure(b), p, c, top);
                else
                {
                    dc.DrawGeometry(new LinearGradientBrush(Ink.Fade(c, .5), Ink.Fade(c, 0), 90), null, Pen2.Smooth(p, h));
                    var line = Pen2.Smooth(p, double.NaN);
                    dc.DrawGeometry(null, Pen2.Round(new SolidColorBrush(Ink.Fade(c, .22)), 7), line);
                    dc.DrawGeometry(null, Pen2.Round(new LinearGradientBrush(Ink.Fade(c, .55), c, 0), 2.4), line);
                    var end = p[p.Count - 1];
                    dc.DrawEllipse(new SolidColorBrush(Ink.Fade(c, .3)), null, new Point(end.X - 5, end.Y), 7, 7);
                    dc.DrawEllipse(Brushes.White, null, new Point(end.X - 5, end.Y), 2.6, 2.6);
                }
                Pen2.Text(dc, Math.Round(ok[ok.Count - 1]) + (temp ? " °C" : " ms"), 4, top * .5, w * .4, top * .95, ink.Main, ink.Bold, 40, TextAlignment.Left);
                Pen2.Text(dc, label + "  ·  pire " + Math.Round(worst) + (lost > 0 ? "  ·  " + lost + " perdue(s)" : ""), w - 4, top * .5, w * .52, top * .6, ink.Soft, ink.Face, 13, TextAlignment.Right);
            });
            var wd = new Widget { Place = b, View = face };
            wd.Tick = () => { var g = liveGame; vals = g == null ? new List<double>() : (temp ? g.Temps : g.Pings).ToList(); face.InvalidateVisual(); };
            wd.Demo = () => { vals = temp ? Enumerable.Range(0, 60).Select(i => 66.0 + i / 12.0 + (i * 5 % 3)).ToList() : Enumerable.Range(0, 40).Select(i => i == 27 ? 96.0 : i == 28 ? 71.0 : 31.0 + (i * 7 % 13)).ToList(); face.InvalidateVisual(); };
            return wd;
        }

        Widget FaceDisk(BlockPlace b)
        {
            string letter = (Widgets.Get(b, "d", "C") + "C").Substring(0, 1).ToUpperInvariant();
            double free = -1, total = 0;
            DateTime read = DateTime.MinValue;
            bool busy = false, failed = false;
            string how = Allure(b);
            var face = new Face((dc, w, h, f) =>
            {
                string text = free >= 0 ? free.ToString(free < 10 ? "0.0" : "0", FrC) + " Go" : failed ? "—" : "…";
                double used = total > 0 ? 1 - free / total : 0;
                DrawMeter(dc, w, h, f, b, how, text, "libres sur " + letter + ":", used > .95 ? Ui.Red : used > .88 ? Orange : null);
            });
            face.ToolTip = "La jauge montre la part du disque " + letter + ": déjà remplie";
            Action show = () => { face.Go(total > 0 ? 1 - free / total : 0, still); face.InvalidateVisual(); };
            var wd = new Widget { Place = b, View = face };
            wd.Tick = () =>
            {
                if (busy || (DateTime.Now - read).TotalSeconds <= 60) return;
                busy = true;   // dans une tâche : un disque fatigué peut mettre du temps à répondre
                Task.Run(() =>
                {
                    try { var d = new DriveInfo(letter); return d.IsReady ? new[] { d.AvailableFreeSpace / 1073741824.0, d.TotalSize / 1073741824.0 } : null; }
                    catch { return null; }
                }).ContinueWith(t => Ui_(() => { failed = t.Result == null; free = failed ? -1 : t.Result[0]; total = failed ? 0 : t.Result[1]; read = DateTime.Now; busy = false; show(); }));
            };
            wd.Demo = () => { free = 412; total = 930; show(); };
            return wd;
        }

        // ---------------------------------------------------------------- volume

        /// <summary>Le volume en bouton rotatif, en colonne lumineuse ou en remplissage. Glisser ou molette : régler. Double-clic : couper ou remettre.</summary>
        Widget FaceVolume(BlockPlace b, string app)
        {
            string how = Allure(b), name = app == null ? "Général" : app.Length == 0 ? "Appli à choisir" : app;
            double vol = 0, peak = 0, drawn = 0; bool muted = false, there = true;
            Func<AppAudio> find = () => { AppRow r; return app != null && app.Length > 0 && apps.TryGetValue(app, out r) ? r.Data : null; };
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                if (muted || !there) { ink.A = Color.FromRgb(0x6A, 0x73, 0x86); ink.B = Color.FromRgb(0x8A, 0x93, 0xA6); }
                string text = !there ? "fermée" : muted ? "muet" : Pct(vol);
                if (DrawVolume2(dc, w, h, ink, how, vol, peak, muted, text, name)) return;
                if (how == "rond")
                {
                    double foot = Math.Min(22, h * .16), r = Math.Min(w, h - foot) / 2 - 2, cx = w / 2, cy = (h - foot) / 2 + 1, th = Math.Max(3, r * .11), rr = r - th * 1.05;
                    Pen2.Gauge(dc, cx, cy, rr, th, -135, 270, vol, ink.Line(new Rect(cx - r, cy - r, r * 2, r * 2)), ink.A, ink.Rail);
                    if (peak > .02 && !muted) Pen2.Arc(dc, cx, cy, rr - th * 1.15, -135, 270 * Math.Min(1, peak) * vol, Pen2.Round(new SolidColorBrush(Ink.Fade(ink.B, .8)), Math.Max(1.5, th * .28)));
                    double k = rr - th * 1.9;
                    dc.DrawEllipse(new LinearGradientBrush(Color.FromRgb(0x3A, 0x42, 0x54), Color.FromRgb(0x14, 0x18, 0x22), 90), new Pen(new LinearGradientBrush(Color.FromArgb(0x70, 255, 255, 255), Color.FromArgb(0x10, 255, 255, 255), 90), 1), new Point(cx, cy), k, k);
                    dc.DrawEllipse(new LinearGradientBrush(Color.FromRgb(0x1A, 0x1F, 0x2B), Color.FromRgb(0x2A, 0x31, 0x40), 90), null, new Point(cx, cy), k * .86, k * .86);
                    dc.DrawEllipse(new SolidColorBrush(ink.A), null, Pen2.At(cx, cy, k * .7, -135 + 270 * vol), Math.Max(2, k * .07), Math.Max(2, k * .07));
                    Pen2.Text(dc, text, cx, cy, k * 1.05, k * .5, Brushes.White, ink.Bold);
                    Pen2.Text(dc, name, cx, Math.Min(h - foot * .5, cy + r * .9 + foot * .6), w * .96, foot, ink.Soft, ink.Bold, 15);
                    return;
                }
                bool tall = h > w;
                if (how == "led")
                {
                    double head = tall ? Math.Min(40, h * .16) : Math.Min(22, h * .36), span = tall ? h - head : w;
                    int n = Math.Max(8, Math.Min(32, (int)(span / 9)));
                    double step = span / n;
                    if (tall) { Pen2.Text(dc, text, w / 2, head * .3, w * .95, head * .56, ink.Main, ink.Bold, 18); Pen2.Text(dc, name, w / 2, head * .76, w * .95, head * .4, ink.Soft, ink.Face, 12); }
                    else { Pen2.Text(dc, name, 2, head * .48, w * .66, head * .95, ink.Main, ink.Bold, 15, TextAlignment.Left); Pen2.Text(dc, text, w - 2, head * .48, w * .3, head * .95, ink.Soft, ink.Bold, 15, TextAlignment.Right); }
                    double loud = Math.Min(1, peak) * vol;
                    for (int i = 0; i < n; i++)
                    {
                        double share = (i + 1.0) / n;
                        var r = tall ? new Rect(w * .1, h - (i + 1) * step + step * .16, w * .8, step * .68) : new Rect(i * step + step * .16, head + 3, step * .68, h - head - 5);
                        bool on = share <= vol + .5 / n, hot = on && !muted && share <= loud;
                        var c = Ink.Mix(ink.A, ink.B, share);
                        dc.DrawRoundedRectangle(hot ? new SolidColorBrush(Ink.Mix(c, Colors.White, .45)) : on ? (Brush)new SolidColorBrush(c) : ink.Rail, null, r, step * .25, step * .25);
                    }
                    return;
                }
                // plein : toute la surface se remplit, comme sur un téléphone
                double rad = Math.Min(w, h) * .3;
                var shape = new RectangleGeometry(new Rect(1, 1, w - 2, h - 2), rad, rad);
                dc.DrawGeometry(ink.Rail, null, shape);
                dc.PushClip(shape);
                var fillR = tall ? new Rect(0, h * (1 - vol), w, h * vol) : new Rect(0, 0, w * vol, h);
                if (vol > .002) dc.DrawRectangle(new LinearGradientBrush(ink.A, ink.B, tall ? 270 : 0), null, fillR);
                if (peak > .02 && !muted && vol > .002) dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x38, 255, 255, 255)), null, tall ? new Rect(0, h - h * vol * Math.Min(1, peak), w, h * vol * Math.Min(1, peak)) : new Rect(0, 0, w * vol * Math.Min(1, peak), h));
                dc.Pop();
                if (tall) { Pen2.Text(dc, text, w / 2, h * .12, w * .86, h * .13, Brushes.White, ink.Bold, 24); Pen2.Text(dc, name, w / 2, h * .91, w * .84, h * .12, Brushes.White, ink.Bold, 14); }
                else { Pen2.Text(dc, name, rad * .7 + 2, h / 2, w * .58, h * .56, Brushes.White, ink.Bold, 22, TextAlignment.Left); Pen2.Text(dc, text, w - rad * .7 - 2, h / 2, w * .26, h * .56, Brushes.White, ink.Bold, 22, TextAlignment.Right); }
            });
            face.Cursor = Cursors.Hand;
            face.ToolTip = "Glisse ou tourne la molette : régler le volume. Double-clic : couper ou remettre le son";
            Action<double> put = v =>
            {
                v = Math.Max(0, Math.Min(1, v));
                try { if (app == null) { mixer.MasterVolume = (float)v; SyncMaster(); } else { var a = find(); if (a == null) return; a.Volume = (float)v; } } catch { return; }
                vol = v; face.InvalidateVisual();
            };
            Point from = new Point(); double start = 0; bool drag = false, moved = false;
            face.MouseLeftButtonDown += (s, e) =>
            {
                if (still || editing || !there) return;
                e.Handled = true;
                if (e.ClickCount == 2)
                {
                    drag = false; face.ReleaseMouseCapture();
                    try { if (app == null) { mixer.MasterMuted = !mixer.MasterMuted; muted = mixer.MasterMuted; SyncMaster(); } else { var a = find(); if (a != null) { a.Muted = !a.Muted; muted = a.Muted; } } } catch { }
                    face.InvalidateVisual();
                    return;
                }
                from = e.GetPosition(face); start = vol; moved = false; drag = face.CaptureMouse();
            };
            face.MouseMove += (s, e) =>
            {
                if (!drag) return;
                var p = e.GetPosition(face);
                // un petit tremblement n'est pas un réglage : il faut vraiment glisser
                if (!moved && Math.Abs(p.X - from.X) + Math.Abs(p.Y - from.Y) < 5) return;
                moved = true;
                double w = Math.Max(20, face.ActualWidth), h = Math.Max(20, face.ActualHeight);
                if (how == "rond" || how == "arc" || how == "aiguille" || how == "orbe") put(start + ((from.Y - p.Y) + (p.X - from.X)) / Math.Max(120, Math.Min(w, h) * 1.2));
                else put(start + (h > w ? (from.Y - p.Y) / h : (p.X - from.X) / w));
            };
            face.MouseLeftButtonUp += (s, e) => { if (!drag) return; drag = false; face.ReleaseMouseCapture(); e.Handled = true; };
            face.LostMouseCapture += (s, e) => drag = false;
            face.MouseWheel += (s, e) => { if (still || editing || !there) return; put(vol + (e.Delta > 0 ? .02 : -.02)); e.Handled = true; };
            var wd = new Widget { Place = b, View = face };
            wd.Tick = () =>
            {
                try
                {
                    double v; bool m, t = true;
                    if (app == null) { m = mixer.MasterMuted; v = mixer.MasterVolume; }
                    else { var a = find(); t = a != null; m = t && a.Muted; v = t ? a.Volume : 0; if (t && !string.IsNullOrEmpty(a.Name)) name = a.Name; }
                    if (drag) return;
                    if (Math.Abs(v - vol) < .001 && m == muted && t == there) return;
                    vol = v; muted = m; there = t; face.InvalidateVisual();
                }
                catch { }
            };
            wd.Peak = () =>
            {
                if (editing) return;
                double p; if (app == null) p = mixer.MasterPeak; else { var a = find(); p = a == null ? 0 : a.Peak; }
                peak = p > peak ? p : peak * .85 + p * .15;
                if (Math.Abs(peak - drawn) < .02) return;
                drawn = peak; face.InvalidateVisual();
            };
            wd.Demo = () => { vol = app == null ? .8 : .55; peak = .6; muted = false; there = true; if (app != null && app.Length == 0) name = "Discord"; face.InvalidateVisual(); };
            return wd;
        }

        // ---------------------------------------------------------------- musique

        /// <summary>La musique en vinyle qui tourne, ou la pochette en plein cadre. Un clic sur le disque ou l'image : pause ou lecture.</summary>
        Widget FaceMusic(BlockPlace b)
        {
            bool vinyl = Allure(b) == "vin";
            string src = Widgets.Get(b, "src"), title = "", artist = "";
            bool showArtist = Widgets.Get(b, "art") != "0", showBar = Widgets.Get(b, "barre") != "0", showTime = Widgets.Get(b, "temps") != "0", playing = false, spinning = false;
            long pos = 0, dur = 0;
            ImageSource art = null;
            var turn = new RotateTransform();
            Func<double, double, double> discOf = (w, h) => w > h * 1.5 ? h : Math.Min(w, h * .68);

            var disc = new Face((dc, w, h, f) =>
            {
                double r = Math.Min(w, h) / 2 - 1, cx = w / 2, cy = h / 2;
                dc.DrawEllipse(new RadialGradientBrush(Color.FromRgb(0x1E, 0x20, 0x27), Color.FromRgb(0x07, 0x08, 0x0B)), null, new Point(cx, cy), r, r);
                var groove = new Pen(new SolidColorBrush(Color.FromArgb(0x16, 255, 255, 255)), 1);
                for (double g = r * .5; g < r * .97; g += Math.Max(2.5, r * .045)) dc.DrawEllipse(null, groove, new Point(cx, cy), g, g);
                // deux reflets opposés : c'est eux qu'on voit tourner, avec la pochette
                for (int k = 0; k < 2; k++)
                {
                    var wedge = new StreamGeometry();
                    using (var s = wedge.Open()) { s.BeginFigure(new Point(cx, cy), true, true); s.LineTo(Pen2.At(cx, cy, r, 30 + k * 180), true, false); s.ArcTo(Pen2.At(cx, cy, r, 62 + k * 180), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false); }
                    dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)), null, wedge);
                }
                var ink = Ink.Of(b);
                double c = r * .44;
                dc.DrawEllipse(art == null ? (Brush)new LinearGradientBrush(ink.A, ink.B, 45) : new ImageBrush(art) { Stretch = Stretch.UniformToFill }, null, new Point(cx, cy), c, c);
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x0C, 0x0F, 0x16)), new Pen(new SolidColorBrush(Color.FromArgb(0x50, 255, 255, 255)), 1), new Point(cx, cy), Math.Max(2, r * .045), Math.Max(2, r * .045));
            }) { RenderTransform = turn, RenderTransformOrigin = new Point(.5, .5), Cursor = Cursors.Hand, ClipToBounds = false };

            var words = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                Color bar;
                if (!Look.Pick(Widgets.Get(b, "cb"), Widgets.Get(b, "cbx"), out bar)) bar = Widgets.Get(b, "lkacc").Length > 0 ? ink.A : Color.FromRgb(0x1D, 0xB9, 0x54);
                double ratio = dur > 0 ? Math.Max(0, Math.Min(1, pos / (double)dur)) : 0;
                string clock = dur > 0 ? MediaWatch.Clock(pos) + " / " + MediaWatch.Clock(dur) : "";
                if (vinyl)
                {
                    double d = discOf(w, h);
                    bool side = w > h * 1.5;
                    double x = side ? d + w * .035 : w * .04, tw = w - x - w * .03, y0 = side ? 0 : d, th = h - y0;
                    var al = side ? TextAlignment.Left : TextAlignment.Center;
                    double ax = side ? x : w / 2;
                    if (showBar && dur > 0) Pen2.Arc(dc, side ? d / 2 : w / 2, d / 2, d * .484, 0, 360 * ratio, Pen2.Round(new SolidColorBrush(bar), Math.Max(2, d * .022)));
                    double f1 = Math.Min(26, Math.Max(11, Math.Min(th * .26, tw / 9)));
                    Line(dc, title, ax, y0 + th / 2 - (showArtist && artist.Length > 0 ? f1 * 1.05 : f1 * .5), tw, f1, ink.Main, ink.Bold, al);
                    if (showArtist) Line(dc, artist, ax, y0 + th / 2 + f1 * .15, tw, f1 * .78, ink.Soft, ink.Face, al);
                    if (showTime) Line(dc, clock, ax, y0 + th / 2 + f1 * 1.2, tw, f1 * .62, ink.Faint, ink.Face, al);
                    return;
                }
                var box = new Rect(0, 0, w, h);
                double rad = Math.Min(22, Math.Min(w, h) * .14);
                dc.PushClip(new RectangleGeometry(box, rad, rad));
                dc.DrawRectangle(art == null ? (Brush)new LinearGradientBrush(ink.A, Ink.Mix(ink.A, Colors.Black, .7), 60) : new ImageBrush(art) { Stretch = Stretch.UniformToFill }, null, box);
                dc.DrawRectangle(new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(0x10, 0, 0, 0), 0), new GradientStop(Color.FromArgb(0x50, 0, 0, 0), .4), new GradientStop(Color.FromArgb(0xE0, 0, 0, 0), 1) }, 90), null, box);
                double fs = Math.Min(30, Math.Max(11, Math.Min(h * .15, w / 12))), m = Math.Max(8, fs * .7);
                double by = h - m;
                if (showBar && dur > 0)
                {
                    dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)), null, new Rect(0, h - 4, w, 4));
                    dc.DrawRectangle(new SolidColorBrush(bar), null, new Rect(0, h - 4, w * ratio, 4));
                }
                if (showTime && w > 190) Line(dc, clock, w - m, by - fs * .4, w * .4, fs * .58, new SolidColorBrush(Color.FromArgb(0xB0, 255, 255, 255)), ink.Face, TextAlignment.Right);
                if (showArtist && artist.Length > 0) { Line(dc, artist, m, by - fs * .45, w * (showTime && w > 190 ? .6 : .92) - m, fs * .78, new SolidColorBrush(Color.FromArgb(0xD0, 255, 255, 255)), ink.Face, TextAlignment.Left); by -= fs * 1.15; }
                Line(dc, title, m, by - fs * .55, w - 2 * m, fs, Brushes.White, ink.Bold, TextAlignment.Left);
                dc.Pop();
            });

            var g0 = new Grid();
            g0.Children.Add(words);
            if (vinyl)
            {
                disc.HorizontalAlignment = HorizontalAlignment.Left; disc.VerticalAlignment = VerticalAlignment.Top;
                g0.Children.Insert(0, disc);
                words.IsHitTestVisible = false;
            }
            else words.Cursor = Cursors.Hand;
            g0.SizeChanged += (s, e) =>
            {
                double w = g0.ActualWidth, h = g0.ActualHeight, full = discOf(w, h), d = Math.Max(8, full * .93);
                disc.Width = disc.Height = d;
                disc.Margin = new Thickness(w > h * 1.5 ? (full - d) / 2 : (w - d) / 2, (full - d) / 2, 0, 0);
            };
            Action<bool> spin = on =>
            {
                if (on == spinning || !vinyl || still) return;
                spinning = on;
                if (!on) { double at = turn.Angle; turn.BeginAnimation(RotateTransform.AngleProperty, null); turn.Angle = at % 360; return; }
                var a = new DoubleAnimation(turn.Angle, turn.Angle + 360, TimeSpan.FromSeconds(6)) { RepeatBehavior = RepeatBehavior.Forever };
                Timeline.SetDesiredFrameRate(a, 30);
                turn.BeginAnimation(RotateTransform.AngleProperty, a);
            };
            MouseButtonEventHandler toggle = (s, e) => { if (still || editing) return; e.Handled = true; try { MediaKey(VkPlay); } catch { } };
            (vinyl ? disc : words).MouseLeftButtonUp += toggle;
            (vinyl ? disc : words).ToolTip = "Clic : pause ou lecture";
            g0.IsVisibleChanged += (s, e) => spin(g0.IsVisible && playing);
            g0.Unloaded += (s, e) => spin(false);

            Action<ImageSource> cover = img => { if (!ReferenceEquals(img, art)) { art = img; disc.InvalidateVisual(); } };
            var wd = new Widget { Place = b, View = g0 };
            wd.Tick = () =>
            {
                if (still) return;
                MediaWatch.Want();
                var s = MediaWatch.Pick(MediaWatch.Latest(), src);
                playing = s != null && s.Playing;
                cover(s == null ? null : MediaWatch.Cover(s));
                title = s == null ? (src == "spotify" ? "Spotify ne joue rien" : "Rien ne joue") : s.Title; artist = s == null ? "" : s.Artist;
                pos = s == null ? 0 : s.PositionNow(DateTime.Now); dur = s == null ? 0 : s.DurMs;
                words.InvalidateVisual();
                spin(playing && g0.IsVisible);
            };
            wd.Demo = () => { cover(DemoCover()); title = "Stressed Out"; artist = "Twenty One Pilots"; pos = 83000; dur = 202000; words.InvalidateVisual(); };
            return wd;
        }

        /// <summary>Une ligne de texte à cette taille, coupée par « … » si elle est trop longue.</summary>
        /// <summary>Une ligne qui rapetisse un peu avant d'être coupée.</summary>
        static void Snug(DrawingContext dc, string s, double x, double cy, double maxW, double size, Brush c, Typeface face, TextAlignment al)
        {
            if (string.IsNullOrEmpty(s) || maxW < 8 || size < 4) return;
            double wide = new FormattedText(s, FrC, FlowDirection.LeftToRight, face, size, c).WidthIncludingTrailingWhitespace;
            if (wide > maxW) size = Math.Max(Math.Min(size, 9), Math.Max(size * .68, size * maxW / wide * .985));
            Line(dc, s, x, cy, maxW, size, c, face, al);
        }
        static void Line(DrawingContext dc, string s, double x, double cy, double maxW, double size, Brush c, Typeface face, TextAlignment al)
        {
            if (string.IsNullOrEmpty(s) || maxW < 8 || size < 4) return;
            var t = new FormattedText(s, FrC, FlowDirection.LeftToRight, face, size, c) { MaxTextWidth = maxW, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            dc.DrawText(t, new Point(al == TextAlignment.Left ? x : al == TextAlignment.Right ? x - t.Width : x - t.Width / 2, cy - t.Height / 2));
        }

        // ---------------------------------------------------------------- météo

        /// <summary>Le temps qu'il fait, dessiné : soleil, lune, nuage, pluie, neige, orage, brouillard.</summary>
        static void DrawSky(DrawingContext dc, int code, double cx, double cy, double s, bool night)
        {
            bool sun = code >= 0 && code <= 2, cloud = code != 0, storm = code >= 95, snow = (code >= 71 && code <= 77) || code == 85 || code == 86, rain = !snow && !storm && ((code >= 51 && code <= 67) || (code >= 80 && code <= 82)), fog = code == 45 || code == 48;
            if (sun)
            {
                double r = s * (cloud ? .2 : .27), x = cloud ? cx + s * .17 : cx, y = cloud ? cy - s * .17 : cy;
                var gold = night ? Color.FromRgb(0xDD, 0xE4, 0xF5) : Color.FromRgb(0xFF, 0xC8, 0x45);
                dc.DrawEllipse(new RadialGradientBrush(Ink.Fade(gold, .4), Ink.Fade(gold, 0)), null, new Point(x, y), r * 2.1, r * 2.1);
                if (night)
                {
                    var moon = new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(new Point(x, y), r, r), new EllipseGeometry(new Point(x + r * .48, y - r * .3), r * .86, r * .86));
                    dc.DrawGeometry(new SolidColorBrush(gold), null, moon);
                }
                else
                {
                    for (int i = 0; i < 8; i++) dc.DrawLine(Pen2.Round(new SolidColorBrush(gold), s * .035), Pen2.At(x, y, r * 1.35, i * 45), Pen2.At(x, y, r * 1.62, i * 45));
                    dc.DrawEllipse(new LinearGradientBrush(Color.FromRgb(0xFF, 0xDF, 0x70), Color.FromRgb(0xFF, 0xA5, 0x2E), 90), null, new Point(x, y), r, r);
                }
            }
            if (!cloud) return;
            double up = rain || snow || storm || fog ? s * .12 : 0, bx = cx - (sun ? s * .06 : 0), yb = cy + s * .2 - up;
            var puff = new GeometryGroup { FillRule = FillRule.Nonzero };
            puff.Children.Add(new EllipseGeometry(new Point(bx - s * .17, yb - s * .07), s * .15, s * .14));
            puff.Children.Add(new EllipseGeometry(new Point(bx + s * .02, yb - s * .17), s * .2, s * .2));
            puff.Children.Add(new EllipseGeometry(new Point(bx + s * .21, yb - s * .05), s * .13, s * .12));
            puff.Children.Add(new RectangleGeometry(new Rect(bx - s * .18, yb - s * .1, s * .4, s * .17), s * .06, s * .06));
            bool grey = rain || storm || code == 3;
            dc.DrawGeometry(new LinearGradientBrush(grey ? Color.FromRgb(0xC9, 0xD2, 0xE0) : Colors.White, grey ? Color.FromRgb(0x7C, 0x89, 0x9E) : Color.FromRgb(0xC4, 0xD2, 0xE6), 90), null, puff);
            double low = yb + s * .14;
            for (int i = 0; i < 3; i++)
            {
                double x = bx + (i - 1) * s * .15;
                if (rain) dc.DrawLine(Pen2.Round(new SolidColorBrush(Color.FromRgb(0x5C, 0xB8, 0xFF)), s * .032), new Point(x + s * .03, low), new Point(x - s * .03, low + s * .13));
                if (snow) dc.DrawEllipse(Brushes.White, null, new Point(x, low + s * (i == 1 ? .1 : .03)), s * .026, s * .026);
                if (fog) dc.DrawLine(Pen2.Round(new SolidColorBrush(Color.FromArgb(0xA0, 0xDD, 0xE4, 0xF0)), s * .028), new Point(bx - s * (.22 - i * .04), low + i * s * .065), new Point(bx + s * (.24 - i * .05), low + i * s * .065));
            }
            if (storm)
            {
                var bolt = new StreamGeometry();
                using (var g = bolt.Open()) { g.BeginFigure(new Point(bx + s * .05, low - s * .05), true, true); g.PolyLineTo(new[] { new Point(bx - s * .08, low + s * .1), new Point(bx + s * .005, low + s * .1), new Point(bx - s * .04, low + s * .25), new Point(bx + s * .11, low + s * .05), new Point(bx + s * .02, low + s * .05) }, true, true); }
                dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0xFF, 0xD2, 0x3D)), null, bolt);
            }
        }

        /// <summary>La météo en dessin. « last » rend la dernière lecture (null : pas encore), « note » ce qu'il y a à dire en attendant.</summary>
        void DrawWeather(DrawingContext dc, double w, double h, BlockPlace b, Forecast fc, string note)
        {
            if (DrawWeather2(dc, w, h, b, fc, note)) return;
            var ink = Ink.Of(b);
            if (fc == null) { DrawSky(dc, 2, w / 2, h * .38, Math.Min(w, h) * .7, false); Line(dc, note, w / 2, h * .84, w * .96, 12, ink.Faint, ink.Face, TextAlignment.Center); return; }
            int days; int.TryParse(Widgets.Get(b, "jours"), out days);
            var list = days > 1 ? fc.Days.Take(days).ToList() : new List<WeatherDay>();
            double strip = list.Count > 1 ? h * .4 : 0, hh = h - strip;
            int code = fc.Code >= 0 ? fc.Code : fc.Days.Count > 0 ? fc.Days[0].Code : 2;
            bool night = DateTime.Now.Hour >= 21 || DateTime.Now.Hour < 6;
            if (still) night = false;
            if (w > hh * 1.35)
            {
                double s = Math.Min(hh * .98, w * .46), x = s * 1.04;
                DrawSky(dc, code, s * .48, hh * .52, s, night);
                double f1 = Pen2.Text(dc, fc.Now, x, hh * .36, w - x - 4, hh * .62, ink.Main, ink.Bold, 90, TextAlignment.Left);
                Line(dc, fc.Sky, x, hh * .68, w - x - 2, Math.Max(9, Math.Min(15, f1 * .4)), ink.Soft, ink.Face, TextAlignment.Left);
                Line(dc, fc.City, x, hh * .85, w - x - 2, Math.Max(8, Math.Min(13, f1 * .34)), ink.Faint, ink.Face, TextAlignment.Left);
            }
            else
            {
                DrawSky(dc, code, w / 2, hh * .36, Math.Min(w, hh * .68), night);
                Pen2.Text(dc, fc.Now, w / 2, hh * .7, w * .8, hh * .25, ink.Main, ink.Bold);
                Line(dc, fc.Sky, w / 2, hh * .9, w * .96, Math.Max(9, Math.Min(13, hh * .08)), ink.Soft, ink.Face, TextAlignment.Center);
            }
            for (int i = 0; i < list.Count && strip > 0; i++)
            {
                double cw = w / list.Count, x = cw * (i + .5);
                Line(dc, list[i].Day.Date == DateTime.Today ? "auj." : list[i].Day.ToString("ddd", FrC), x, hh + strip * .12, cw, Math.Min(12, strip * .18), ink.Soft, ink.Bold, TextAlignment.Center);
                DrawSky(dc, list[i].Code, x, hh + strip * .46, Math.Min(cw * .95, strip * .62), false);
                Line(dc, list[i].Max + "°  " + list[i].Min + "°", x, hh + strip * .87, cw, Math.Min(12, strip * .18), ink.Main, ink.Bold, TextAlignment.Center);
            }
        }
    }
}
