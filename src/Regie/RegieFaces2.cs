using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.RegieApp
{
    /// <summary>Les widgets entièrement dessinés : onde du son, anneaux du PC, calendrier, progression, compteur, tirage au sort, fond animé, heure d'ailleurs.</summary>
    public partial class RegieBoard
    {
        [StructLayout(LayoutKind.Sequential)]
        class MemInfo { public uint Length = 64, Load; public ulong Total, Free, PageTotal, PageFree, VirtTotal, VirtFree, Ext; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] MemInfo m);

        static Widget Drawn(BlockPlace b, Face face)
        {
            return new Widget { Place = b, View = face, Tick = () => face.InvalidateVisual(), Demo = () => face.InvalidateVisual() };
        }

        // ---------------------------------------------------------------- onde du son

        Widget BuildWave(BlockPlace b)
        {
            string how = Widgets.Get(b, "s");
            const int N = 96;
            var past = new double[N];
            int head = 0, quiet = 0;
            Func<int, double> ago = k => past[((head - k) % N + N) % N];
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                if (Shows.Is(b)) { DrawWave2(dc, w, h, ink, how, ago); return; }
                if (how == "cercle")
                {
                    double r = Math.Min(w, h) / 2 - 2, inner = r * .52;
                    int n = 72;
                    for (int i = 0; i < n; i++)
                    {
                        int k = i < n / 2 ? i : n - 1 - i;   // symétrique : le dernier son est en haut
                        double v = Math.Max(.03, ago(k));
                        dc.DrawLine(Pen2.Round(new SolidColorBrush(Ink.Mix(ink.A, ink.B, k / (n / 2.0))), Math.Max(1.6, r * .035)), Pen2.At(w / 2, h / 2, inner, i * 360.0 / n + 2.5), Pen2.At(w / 2, h / 2, inner + (r - inner) * v, i * 360.0 / n + 2.5));
                    }
                    dc.DrawEllipse(new RadialGradientBrush(Ink.Fade(ink.A, .1 + .5 * ago(0)), Ink.Fade(ink.A, 0)), null, new Point(w / 2, h / 2), inner * .95, inner * .95);
                    return;
                }
                if (how == "onde")
                {
                    for (int layer = 0; layer < 3; layer++)
                    {
                        var p = new List<Point>();
                        int n = 24;
                        for (int i = 0; i <= n; i++)
                        {
                            double u = i / (double)n, env = Math.Sin(u * Math.PI), v = ago((int)(Math.Abs(u - .5) * 2 * 40) + layer * 2);
                            p.Add(new Point(u * w, h / 2 + (i % 2 == 0 ? -1 : 1) * env * (v * (1 - layer * .25) + .015) * h * .46));
                        }
                        dc.DrawGeometry(null, Pen2.Round(new SolidColorBrush(Ink.Fade(Ink.Mix(ink.A, ink.B, layer / 2.0), 1 - layer * .3)), 3.2 - layer * .7), Pen2.Smooth(p, double.NaN));
                    }
                    return;
                }
                int bars = Math.Max(9, Math.Min(95, (int)(w / 7))); if (bars % 2 == 0) bars--;
                double step = w / bars;
                bool low = how == "bas";
                for (int i = 0; i < bars; i++)
                {
                    int k = Math.Abs(i - bars / 2);
                    double bh = Math.Max(step * .55, (h - 4) * ago(k) * (1 - k / (double)bars * .5));
                    dc.DrawRoundedRectangle(new SolidColorBrush(Ink.Mix(ink.A, ink.B, k / (bars / 2.0))), null, new Rect(i * step + step * .2, low ? h - bh - 1 : (h - bh) / 2, step * .6, bh), step * .3, step * .3);
                }
            });
            face.ToolTip = "Le son qui sort du PC en ce moment";
            var wd = new Widget { Place = b, View = face };
            wd.Peak = () =>
            {
                if (editing || !face.IsVisible) return;
                double p = Math.Max(0, Math.Min(1, mixer.MasterPeak));
                double prev = past[head];
                p = p > prev ? p : prev * .72 + p * .28;
                quiet = p < .004 ? quiet + 1 : 0;
                if (quiet > N) return;   // silence complet : plus rien ne bouge, plus rien à redessiner
                head = (head + 1) % N; past[head] = p;
                face.InvalidateVisual();
            };
            wd.Demo = () => { for (int i = 0; i < N; i++) past[i] = .18 + .6 * Math.Abs(Math.Sin(i * .9) * Math.Cos(i * .23)); head = N - 1; face.InvalidateVisual(); };
            return wd;
        }

        // ---------------------------------------------------------------- anneaux du PC

        /// <summary>La charge d'une partie du PC, en pour cent (-1 : pas encore connue). Pendant une partie, la mesure vient du suivi de lag.</summary>
        double LoadOf(string m)
        {
            if (m == "ram")
            {
                var mi = new MemInfo();
                try { return GlobalMemoryStatusEx(mi) ? (double)mi.Load : -1; } catch { return -1; }
            }
            var g = liveGame;
            var s = g != null ? g.Last : null;
            if (s != null)
            {
                if (m == "cpu") return s.CpuTotal;
                if (!s.HasGpu) return -1;
                return m == "gpu" ? s.Gpu : s.VramTotalMo > 0 ? s.VramPct : -1;
            }
            IdleProbe.Want(m);
            var i = IdleProbe.Latest;
            return i == null ? -1 : m == "cpu" ? i.Cpu : m == "gpu" ? i.Gpu : i.VramPct;
        }

        Widget BuildRings(BlockPlace b)
        {
            string[] keys = { "cpu", "gpu", "ram", "vram" }, names = { "Processeur", "Graphique", "Mémoire", "Mém. graph." };
            int n = Widgets.Get(b, "nb") == "4" || Allure(b) == "rad" ? 4 : 3;
            var v = new double[] { -1, -1, -1, -1 };
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                if (DrawRings2(dc, w, h, ink, Allure(b), v, names, n)) return;
                double hue, sat, val;
                Look.ToHsv(ink.A, out hue, out sat, out val);
                sat = Math.Max(.55, sat); val = Math.Max(.85, val);
                bool legend = Widgets.Get(b, "leg") != "0" && w > h * 1.5, under = Widgets.Get(b, "leg") != "0" && !legend && h > w * 1.2;
                double box = under ? Math.Min(w, h * .68) : Math.Min(w, h), cx = legend ? box / 2 : w / 2, cy = under ? box / 2 : h / 2, r = box / 2 - 3, th = r * (n == 4 ? .15 : .19);
                for (int i = 0; i < n; i++)
                {
                    var c = Look.Hsv((hue + i * 48) % 360, sat, val);
                    double rr = r - th * .8 - i * th * 1.36, share = Math.Max(0, v[i]) / 100;
                    if (rr < 3) break;
                    Pen2.Gauge(dc, cx, cy, rr, th, 0, 360, Math.Min(1, share), new LinearGradientBrush(c, Ink.Mix(c, Colors.White, .35), 45), c, new SolidColorBrush(Ink.Fade(c, .16)));
                    if (!legend && !under) continue;
                    double rowH = legend ? h / (n + .6) : (h - box) / n, y = legend ? rowH * (i + .8) : box + rowH * (i + .5), x = legend ? box + w * .03 : w * .08, right = w - (legend ? 4 : w * .08), fs = Math.Max(9, Math.Min(19, Math.Min(rowH * .5, (right - x) / 9)));
                    dc.DrawEllipse(new SolidColorBrush(c), null, new Point(x + fs * .3, y), fs * .28, fs * .28);
                    Line(dc, names[i], x + fs * .95, y, right - x - fs * 3.6, fs * .86, ink.Soft, ink.Face, TextAlignment.Left);
                    Line(dc, v[i] < 0 ? "…" : Math.Round(v[i]) + " %", right, y, fs * 3.4, fs, ink.Main, ink.Bold, TextAlignment.Right);
                }
            });
            var wd = new Widget { Place = b, View = face };
            Action tip = () => face.ToolTip = string.Join("\n", Enumerable.Range(0, n).Select(i => names[i] + " : " + (v[i] < 0 ? "…" : Math.Round(v[i]) + " %")));
            wd.Tick = () =>
            {
                bool moved = false;
                for (int i = 0; i < n; i++) { double x = still ? -1 : LoadOf(keys[i]); if (Math.Abs(x - v[i]) >= .5) { v[i] = x; moved = true; } }
                if (moved) { tip(); face.InvalidateVisual(); }
            };
            wd.Demo = () => { v[0] = 46; v[1] = 82; v[2] = 61; v[3] = 74; face.InvalidateVisual(); };
            return wd;
        }

        // ---------------------------------------------------------------- calendrier

        Widget BuildMonth(BlockPlace b)
        {
            DateTime shown = DateTime.MinValue;
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                var today = DateTime.Today;
                var first = new DateTime(today.Year, today.Month, 1);
                int lead = ((int)first.DayOfWeek + 6) % 7, days = DateTime.DaysInMonth(today.Year, today.Month), rows = (lead + days + 6) / 7;
                double head = h * .15, names = h * .1, cw = w / 7, ch = (h - head - names) / rows, fs = Math.Min(22, Math.Min(cw * .46, ch * .58));
                string title = today.ToString("MMMM yyyy", FrC);
                Pen2.Text(dc, char.ToUpper(title[0]) + title.Substring(1), w / 2, head * .46, w * .9, head * .92, ink.Main, ink.Bold, 26);
                string[] d7 = { "L", "M", "M", "J", "V", "S", "D" };
                for (int i = 0; i < 7; i++) Line(dc, d7[i], cw * (i + .5), head + names * .5, cw, Math.Max(8, fs * .72), ink.Faint, ink.Bold, TextAlignment.Center);
                for (int d = 1; d <= days; d++)
                {
                    int at = lead + d - 1;
                    double x = cw * (at % 7 + .5), y = head + names + ch * (at / 7 + .5), r = Math.Min(cw, ch) * .46;
                    bool now = d == today.Day;
                    if (now)
                    {
                        dc.DrawEllipse(new SolidColorBrush(Ink.Fade(ink.A, .25)), null, new Point(x, y), r * 1.18, r * 1.18);
                        dc.DrawEllipse(new LinearGradientBrush(ink.A, ink.B, 45), null, new Point(x, y), r, r);
                    }
                    Line(dc, d.ToString(), x, y, cw, fs, now ? Brushes.White : d < today.Day ? ink.Faint : at % 7 >= 5 ? ink.Soft : ink.Main, now ? ink.Bold : ink.Face, TextAlignment.Center);
                }
            });
            var wd = Drawn(b, face);
            wd.Tick = () => { if (shown == DateTime.Today) return; shown = DateTime.Today; face.InvalidateVisual(); };
            return wd;
        }

        // ---------------------------------------------------------------- progression

        /// <summary>Où on en est dans la journée, la semaine, le mois ou l'année : la part passée (0 à 1), le nombre de cases et la case en cours.</summary>
        public static double Elapsed(string what, DateTime t, out int cells, out int at)
        {
            if (what == "semaine") { cells = 7; at = ((int)t.DayOfWeek + 6) % 7; return (at + t.TimeOfDay.TotalDays) / 7; }
            if (what == "mois") { cells = DateTime.DaysInMonth(t.Year, t.Month); at = t.Day - 1; return (at + t.TimeOfDay.TotalDays) / cells; }
            if (what == "annee") { int n = DateTime.IsLeapYear(t.Year) ? 366 : 365; cells = 12; at = t.Month - 1; return (t.DayOfYear - 1 + t.TimeOfDay.TotalDays) / n; }
            cells = 24; at = t.Hour; return t.TimeOfDay.TotalDays;
        }

        Widget BuildElapsed(BlockPlace b)
        {
            string what = Widgets.Get(b, "p"), how = Widgets.Get(b, "s");
            string label = what == "semaine" ? "de la semaine" : what == "mois" ? "du mois" : what == "annee" ? "de l'année" : "de la journée";
            var face = new Face((dc, w, h, f) =>
            {
                int cells, at;
                double share = Elapsed(what, DateTime.Now, out cells, out at);
                string pct = Math.Floor(share * 100) + " %";
                if (how == "ann" || Shows.Is(b)) { f.Go(share, true); DrawMeter(dc, w, h, f, b, how, pct, label, null); return; }
                var ink = Ink.Of(b);
                double top = h * .46;
                double fs = Pen2.Text(dc, pct, 2, top * .5, w * .4, top, ink.Main, ink.Bold, 60, TextAlignment.Left);
                Line(dc, label, w - 2, top * .58, w * .55, Math.Max(9, Math.Min(16, fs * .5)), ink.Soft, ink.Face, TextAlignment.Right);
                double y = top + h * .08, bh = h - y - 3;
                if (how == "pts")
                {
                    int rows = 1; double step = w / cells;
                    while (rows < 4 && w / Math.Ceiling(cells / (double)(rows + 1)) <= bh / (rows + 1)) { rows++; }
                    int cols = (int)Math.Ceiling(cells / (double)rows);
                    step = Math.Min(w / cols, bh / rows);
                    for (int i = 0; i < cells; i++)
                    {
                        var c = new Point(step * (i % cols + .5) + (w - step * cols) / 2, y + (bh - step * rows) / 2 + step * (i / cols + .5));
                        double r = step * .34;
                        if (i == at) dc.DrawEllipse(new SolidColorBrush(Ink.Fade(ink.A, .28)), null, c, r * 1.4, r * 1.4);
                        dc.DrawEllipse(i <= at ? (Brush)new SolidColorBrush(Ink.Mix(ink.A, ink.B, i / (double)cells)) : ink.Rail, null, c, r, r);
                    }
                    return;
                }
                double t = Math.Min(16, Math.Max(5, bh * .5)), by = y + (bh - t) / 2, gap = cells > 20 ? 1.5 : 3, cw = (w - gap * (cells - 1)) / cells;
                for (int i = 0; i < cells; i++)
                {
                    var r = new Rect(i * (cw + gap), by, cw, t);
                    double rad = Math.Min(cw, t) * .35;
                    dc.DrawRoundedRectangle(ink.Rail, null, r, rad, rad);
                    double part = i < at ? 1 : i > at ? 0 : Math.Max(.12, share * cells - at);
                    if (part > 0) dc.DrawRoundedRectangle(new SolidColorBrush(Ink.Mix(ink.A, ink.B, i / (double)cells)), null, new Rect(r.X, r.Y, cw * Math.Min(1, part), t), Math.Min(rad, cw * part / 2), rad);
                }
            });
            int wait = 0;
            var wd = Drawn(b, face);
            wd.Tick = () => { if (wait++ % 20 == 0) face.InvalidateVisual(); };   // rien ne change d'une seconde à l'autre
            return wd;
        }

        // ---------------------------------------------------------------- compteur

        Widget BuildCounter(BlockPlace b)
        {
            Func<int> value = () => { int n; return int.TryParse(Widgets.Get(b, "n"), out n) ? n : 0; };
            int over = 0;
            double pop = 0;
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                string nm = Widgets.Get(b, "nom");
                double top = nm.Length > 0 ? Math.Min(26, h * .24) : 0, cy = top + (h - top) / 2, r = Math.Min((h - top) * .28, w * .115), edge = r + Math.Max(3, w * .02);
                if (top > 0) Line(dc, nm, w / 2, top * .55, w * .94, Math.Min(16, top * .66), ink.Soft, ink.Bold, TextAlignment.Center);
                foreach (int side in new[] { -1, 1 })
                {
                    double x = side < 0 ? edge : w - edge;
                    bool hot = over == side;
                    dc.DrawEllipse(hot ? (Brush)new LinearGradientBrush(ink.A, ink.B, 45) : ink.Rail, null, new Point(x, cy), r, r);
                    var pen = Pen2.Round(hot ? Brushes.White : ink.Main, Math.Max(1.6, r * .13));
                    dc.DrawLine(pen, new Point(x - r * .38, cy), new Point(x + r * .38, cy));
                    if (side > 0) dc.DrawLine(pen, new Point(x, cy - r * .38), new Point(x, cy + r * .38));
                }
                Pen2.Text(dc, value().ToString(), w / 2, cy, w - edge * 4.2, (h - top) * (1.05 + pop), ink.Line(new Rect(0, top, w, h - top)), ink.Bold);
            });
            face.Cursor = Cursors.Hand;
            face.ToolTip = "À droite : un de plus. À gauche : un de moins. Le remettre à zéro : ses réglages.";
            var wd = Drawn(b, face);
            wd.Tick = () => { };
            face.MouseMove += (s, e) =>
            {
                double x = e.GetPosition(face).X, w = face.ActualWidth;
                int side = editing ? 0 : x < w * .3 ? -1 : x > w * .7 ? 1 : 0;
                if (side != over) { over = side; face.InvalidateVisual(); }
            };
            face.MouseLeave += (s, e) => { over = 0; face.InvalidateVisual(); };
            face.MouseLeftButtonUp += (s, e) =>
            {
                if (still || editing) return;
                e.Handled = true;
                double x = e.GetPosition(face).X, w = face.ActualWidth;
                int side = x < w * .3 ? -1 : x > w * .7 ? 1 : 0;
                if (side == 0) return;
                b.Opt["n"] = Math.Max(-99999, Math.Min(99999, value() + side)).ToString();
                SaveWidgets(); face.InvalidateVisual();
            };
            wd.Demo = () => { if (Widgets.Get(b, "n").Length == 0) b.Opt["n"] = "12"; face.InvalidateVisual(); };
            return wd;
        }

        // ---------------------------------------------------------------- tirage au sort

        static readonly Random luckDice = new Random();

        /// <summary>Les choix d'un tirage : ceux de la liste, ou les faces d'un dé ou d'une pièce.</summary>
        public static string[] LuckOf(string what, string list)
        {
            if (what == "piece") return new[] { "Pile", "Face" };
            if (what != "liste") return new[] { "1", "2", "3", "4", "5", "6" };
            return (list ?? "").Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).Take(60).ToArray();
        }

        Widget BuildLuck(BlockPlace b)
        {
            string what = Widgets.Get(b, "quoi");
            var pool = LuckOf(what, Widgets.Get(b, "liste"));
            int at = pool.Length == 0 ? -1 : luckDice.Next(pool.Length);
            bool known = what != "liste", rolling = false;
            double tilt = 0;
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                if (Shows.Is(b)) { DrawLuck2(dc, w, h, ink, Allure(b), what, pool, at, known, rolling, tilt); return; }
                double s = Math.Min(w, h) * .74, cx = w / 2, cy = h / 2;
                if (what == "liste")
                {
                    string t = pool.Length == 0 ? "Roue dentée : écris les choix" : !known && !rolling ? "Clique pour tirer" : pool[at];
                    bool hint = pool.Length == 0 || (!known && !rolling);
                    Pen2.Text(dc, t, cx, h * .44, w * .92, h * (hint ? .3 : .6), hint ? ink.Soft : rolling ? ink.Faint : ink.Line(new Rect(0, 0, w, h)), ink.Bold, hint ? 20 : 90);
                    Line(dc, pool.Length + " choix", cx, h * .88, w * .9, Math.Min(13, h * .13), ink.Faint, ink.Face, TextAlignment.Center);
                    return;
                }
                dc.PushTransform(new RotateTransform(tilt, cx, cy));
                var edge = new Pen(new LinearGradientBrush(Color.FromArgb(0xA0, 255, 255, 255), Color.FromArgb(0x10, 255, 255, 255), 60), Math.Max(1, s * .015));
                if (what == "piece")
                {
                    var gold = new LinearGradientBrush(Color.FromRgb(0xFF, 0xE0, 0x8A), Color.FromRgb(0xB8, 0x7A, 0x22), 60);
                    double r = s * .56;
                    dc.DrawEllipse(gold, edge, new Point(cx, cy), r, r);
                    dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(0x70, 0x6A, 0x42, 0x0C)), r * .035), new Point(cx, cy), r * .84, r * .84);
                    Pen2.Text(dc, pool[at].ToUpper(FrC), cx, cy, r * 1.35, r * .6, new SolidColorBrush(Color.FromRgb(0x4E, 0x31, 0x08)), ink.Bold);
                }
                else
                {
                    dc.DrawRoundedRectangle(new LinearGradientBrush(ink.A, ink.B, 45), edge, new Rect(cx - s / 2, cy - s / 2, s, s), s * .2, s * .2);
                    int n = at + 1;
                    double d = s * .25, p = s * .085;
                    Action<double, double> pip = (x, y) => dc.DrawEllipse(Brushes.White, null, new Point(cx + x * d, cy + y * d), p, p);
                    if (n % 2 == 1) pip(0, 0);
                    if (n > 1) { pip(-1, -1); pip(1, 1); }
                    if (n > 3) { pip(1, -1); pip(-1, 1); }
                    if (n == 6) { pip(-1, 0); pip(1, 0); }
                }
                dc.Pop();
            });
            face.Cursor = Cursors.Hand;
            face.ToolTip = "Clique pour tirer au sort";
            face.MouseLeftButtonUp += (s, e) =>
            {
                if (still || editing || rolling || pool.Length == 0) return;
                e.Handled = true;
                rolling = true; known = true;
                int turns = 0;
                var roll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
                roll.Tick += (s2, e2) =>
                {
                    at = luckDice.Next(pool.Length); tilt = luckDice.Next(-24, 25);
                    if (++turns >= 11) { roll.Stop(); rolling = false; tilt = 0; }
                    else roll.Interval = TimeSpan.FromMilliseconds(50 + turns * 9);
                    face.InvalidateVisual();
                };
                roll.Start();
            };
            var wd = Drawn(b, face);
            wd.Tick = () => { };
            wd.Demo = () => { if (pool.Length == 0) pool = new[] { "Kévin", "Léa", "Max" }; at = pool.Length - 1; known = true; face.InvalidateVisual(); };
            return wd;
        }

        // ---------------------------------------------------------------- fond animé

        /// <summary>Un décor qui bouge doucement. Tout se déduit de l'heure qui passe : rien à garder en mémoire, et rien ne tourne quand il n'est pas à l'écran.</summary>
        Widget BuildSky(BlockPlace b)
        {
            string how = Widgets.Get(b, "s"), speed = Widgets.Get(b, "vit");
            double pace = speed == "0" ? 0 : speed == "v" ? 2.2 : 1;
            var born = DateTime.Now;
            Func<int, double> dice = i => { double x = Math.Sin(i * 127.1 + 11.7) * 43758.5453; return x - Math.Floor(x); };
            Func<double, double> wrap = x => x - Math.Floor(x);
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                double t = Frozen || pace == 0 ? 37.4 : (DateTime.Now - born).TotalSeconds * pace;
                if (DrawSky2(dc, w, h, ink, how, t)) return;
                int many = (int)Math.Max(14, Math.Min(90, w * h / 9000));
                if (how == "vag")
                {
                    for (int k = 0; k < 4; k++)
                    {
                        var p = new List<Point>();
                        for (int i = 0; i <= 14; i++) p.Add(new Point(w * i / 14.0, h * (.45 + k * .14) + h * .07 * Math.Sin(i / 14.0 * Math.PI * (2 + k * .5) + t * (.35 - k * .05) + k * 1.7)));
                        var c = Ink.Mix(ink.A, ink.B, k / 3.0);
                        dc.DrawGeometry(new LinearGradientBrush(Ink.Fade(c, .38), Ink.Fade(c, .06), 90), null, Pen2.Smooth(p, h + 1));
                    }
                    return;
                }
                if (how == "aur")
                {
                    for (int k = 0; k < 4; k++)
                    {
                        var c = Ink.Mix(ink.A, ink.B, k / 3.0);
                        double x = w * (.5 + .42 * Math.Sin(t * .07 + k * 1.9)), y = h * (.45 + .38 * Math.Cos(t * .055 + k * 2.6));
                        dc.DrawEllipse(new RadialGradientBrush(new GradientStopCollection { new GradientStop(Ink.Fade(c, .5), 0), new GradientStop(Ink.Fade(c, .2), .5), new GradientStop(Ink.Fade(c, 0), 1) }), null, new Point(x, y), w * .48, h * .6);
                    }
                    return;
                }
                if (how == "pluie")
                {
                    var pen = Pen2.Round(new SolidColorBrush(Ink.Fade(Ink.Mix(ink.A, Colors.White, .45), .42)), 1.3);
                    for (int i = 0; i < many; i++)
                    {
                        double sp = .45 + dice(i + 500) * .5, y = wrap(dice(i) + t * sp) * (h + 40) - 30, x = dice(i + 900) * (w + 30) - y * .08, len = 12 + 14 * dice(i + 300);
                        dc.DrawLine(pen, new Point(x, y), new Point(x - len * .12, y + len));
                    }
                    return;
                }
                var tone = new SolidColorBrush[3];
                for (int k = 0; k < 3; k++) { tone[k] = new SolidColorBrush(how == "neige" ? Ink.Fade(Colors.White, .35 + k * .25) : how == "" ? Ink.Mix(Colors.White, ink.A, k * .25) : Ink.Mix(ink.A, ink.B, k / 2.0)); }
                for (int i = 0; i < many; i++)
                {
                    double a = dice(i), c = dice(i + 900), z = dice(i + 300);
                    if (how == "neige")
                    {
                        double y = wrap(a + t * (.025 + z * .04)) * (h + 12) - 6, x = wrap(c + .012 * Math.Sin(t * .6 + i)) * w;
                        dc.DrawEllipse(tone[i % 3], null, new Point(x, y), 1.2 + z * 2.4, 1.2 + z * 2.4);
                    }
                    else if (how == "bul")
                    {
                        if (i > many / 2) break;
                        double r = 5 + z * Math.Min(w, h) * .05, y = h + r - wrap(a + t * (.012 + z * .02)) * (h + 2 * r), x = c * w + 10 * Math.Sin(t * .4 + i);
                        var col = tone[i % 3].Color;
                        dc.DrawEllipse(new RadialGradientBrush(Ink.Fade(col, .04), Ink.Fade(col, .3)), new Pen(new SolidColorBrush(Ink.Fade(col, .5)), 1), new Point(x, y), r, r);
                        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x90, 255, 255, 255)), null, new Point(x - r * .35, y - r * .4), r * .14, r * .14);
                    }
                    else if (how == "part")
                    {
                        // des points reliés à leurs voisins
                        if (i >= 42) break;
                        Func<int, Point> where = n => new Point(w * wrap(dice(n) + t * .008 * (dice(n + 70) - .5)), h * wrap(dice(n + 900) + t * .01 * (dice(n + 140) - .5)));
                        var q = where(i);
                        for (int j = i + 1; j < Math.Min(42, many); j++)
                        {
                            var o = where(j);
                            double far = Math.Sqrt((o.X - q.X) * (o.X - q.X) + (o.Y - q.Y) * (o.Y - q.Y)), reach = Math.Min(170, Math.Max(w, h) * .22);
                            if (far < reach) dc.DrawLine(new Pen(new SolidColorBrush(Ink.Fade(ink.A, .42 * (1 - far / reach))), 1), q, o);
                        }
                        dc.DrawEllipse(tone[i % 3], null, q, 2.2, 2.2);
                    }
                    else
                    {
                        double shine = .25 + .75 * Math.Abs(Math.Sin(t * (.25 + z * .5) + i * 1.7)), r = .7 + z * 1.5;
                        dc.PushOpacity(shine);
                        dc.DrawEllipse(tone[i % 3], null, new Point(c * w, wrap(a + t * .0012) * h), r, r);
                        dc.Pop();
                    }
                }
            });
            var wd = new Widget { Place = b, View = face, Demo = () => face.InvalidateVisual() };
            if (!still && pace > 0)
            {
                // douze à vingt images par seconde, et seulement quand on le voit
                var beat = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(how == "pluie" ? 45 : 80) };
                beat.Tick += (s, e) => { if (Seen && !Frozen) face.InvalidateVisual(); };
                face.Loaded += (s, e) => beat.Start();
                face.Unloaded += (s, e) => beat.Stop();
            }
            return wd;
        }

        // ---------------------------------------------------------------- heure d'ailleurs

        Widget BuildElsewhere(BlockPlace b)
        {
            string id = Widgets.Get(b, "z", "Eastern Standard Time");
            TimeZoneInfo zone;
            try { zone = TimeZoneInfo.FindSystemTimeZoneById(id); } catch { zone = TimeZoneInfo.Local; }
            Func<DateTime> there = () => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone);
            var w = FaceClock(b, there, Widgets.ZoneName(id));
            w.Now = there; w.Title = Widgets.ZoneName(id);
            return w;
        }

        // ---------------------------------------------------------------- choisir une présentation

        /// <summary>Les présentations d'un widget, en petit : on voit ce qu'on choisit.</summary>
        void AllureRow(StackPanel sp, BlockPlace first, Action<string> set)
        {
            var o = Widgets.Options(first).FirstOrDefault(x => x.Key == Shows.Key(Blocks.KindOf(first.Id)));
            if (o == null) return;
            sp.Children.Add(PanelTitle("Présentation"));
            var row = new WrapPanel();
            string key = o.Key, now = Widgets.Get(first, key);
            foreach (var c in o.Choices)
            {
                string val = c.Split('|')[0];
                var copy = new BlockPlace { Id = first.Id, Opt = new Dictionary<string, string>(first.Opt) };
                copy.Opt[key] = val;
                FrameworkElement view;
                try { var w = BuildWidgetCore(copy); ApplyLook(w); if (w.Demo != null) w.Demo(); else if (w.Tick != null) w.Tick(); view = w.View; }
                catch { continue; }
                view.IsHitTestVisible = false; view.ToolTip = null;
                var name = Ui.Label(c.Substring(c.IndexOf('|') + 1), 11, Ui.Dim, FontWeights.Normal); name.HorizontalAlignment = HorizontalAlignment.Center;
                var cell = new StackPanel { Margin = new Thickness(4) };
                cell.Children.Add(new Border { Width = 96, Height = 70, Child = view, Margin = new Thickness(0, 0, 0, 3) });
                cell.Children.Add(name);
                var tile = Ui.Button(cell, () => set(val), Ui.Raised, Ui.Hover, 10);
                tile.BorderThickness = new Thickness(1.5); tile.BorderBrush = val == now ? Brushes.White : Brushes.Transparent; tile.Margin = new Thickness(0, 0, 4, 4);
                row.Children.Add(tile);
            }
            sp.Children.Add(row);
        }

        /// <summary>Enlève d'un coup le fond et le cadre de tous les widgets : il ne reste que leur contenu. « Annuler » les remet.</summary>
        public void DropCards()
        {
            Restyle(WholeBoard(), b => { foreach (var k in Look.PartFond.Concat(Look.PartCadre)) Look.Set(b, k, ""); Look.Set(b, "fond", "0"); Look.Set(b, "cadre", "0"); });
        }
    }
}
