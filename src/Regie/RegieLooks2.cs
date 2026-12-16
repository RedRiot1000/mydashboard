using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace MyDashboard.RegieApp
{
    /// <summary>Nouvelles présentations : heures, dates, mesures, ciel, concentration, jeux et cartes d'info.</summary>
    public partial class RegieBoard
    {
        // ---------------------------------------------------------------- heure

        Action<DrawingContext, double, double, Face> ClockPaint(BlockPlace b, string how, Func<DateTime> now, string name)
        {
            bool sec = Widgets.Get(b, "sec") == "1";
            if (now == null) now = () => DateTime.Now;
            return (dc, w, full, f) =>
            {
                var ink = Ink.Of(b); var d = now(); double t = Time_, h = full;
                if (!string.IsNullOrEmpty(name)) { double low = Math.Min(24, h * .16); Pen2.Text(dc, name, w / 2, h - low * .55, w * .94, low, ink.Soft, ink.Bold, 16); h -= low; }
                double cx = w / 2, cy = h / 2, r = Math.Min(w, h) / 2 - 3, exact = d.Second + d.Millisecond / 1000.0; if (Frozen) exact = d.Second;
                string text = d.ToString(sec ? "HH:mm:ss" : "HH:mm");
                if (how == "seg")
                {
                    string s = d.ToString(sec ? "HHmmss" : "HHmm"); int n = s.Length; double colon = .5, units = n * 1.18 + (n / 2 - 1) * colon, dw = Math.Min(w * .96 / units, h * .86 / 1.75), dh = dw * 1.75, x = cx - units * dw / 2 + dw * .09;
                    dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromArgb(0xE0, 0x0B, 0x0D, 0x14), Color.FromArgb(0xE0, 0x14, 0x18, 0x23), 90), new Pen(Fx.B(ink.A, .22), 1), new Rect(1, cy - dh * .64, w - 2, dh * 1.28), dw * .22, dw * .22);
                    for (int i = 0; i < n; i++)
                    {
                        Fx.Digit(dc, s[i] - '0', new Rect(x, cy - dh / 2, dw, dh), i < 2 ? ink.A : i < 4 ? Ink.Mix(ink.A, ink.B, .5) : ink.B); x += dw * 1.18;
                        if (i % 2 == 1 && i < n - 1) { var c = Fx.B(ink.A, exact % 1 < .5 || Frozen ? 1 : .25); foreach (int k in new[] { -1, 1 }) dc.DrawEllipse(c, null, new Point(x + dw * .16, cy + k * dh * .18), dw * .08, dw * .08); x += dw * colon; }
                    }
                    return;
                }
                if (how == "orb")
                {
                    Fx.Glow(dc, cx, cy, r * .5, ink.A, .5);
                    double[] part = { (d.Hour % 12 + d.Minute / 60.0) / 12, (d.Minute + exact / 60) / 60, exact / 60 }, size = { .085, .062, .04 };
                    for (int i = 0; i < 3; i++)
                    {
                        double rr = r * (.6 + i * .16), a = part[i] * 360; var c = i == 0 ? ink.A : i == 1 ? ink.B : Fx.Spin(ink.A, 70);
                        dc.DrawEllipse(null, new Pen(ink.Rail, 1.2), new Point(cx, cy), rr, rr);
                        for (int k = 0; k < 14; k++) Pen2.Arc(dc, cx, cy, rr, a - (k + 1) * 5, 5.6, Pen2.Round(Fx.B(c, .6 * (1 - k / 14.0)), Math.Max(1.2, r * .028)));
                        var p = Pen2.At(cx, cy, rr, a); Fx.Glow(dc, p.X, p.Y, r * size[i] * 2.6, c, .7);
                        dc.DrawEllipse(new RadialGradientBrush(Fx.Lighter(c, .7), c) { GradientOrigin = new Point(.35, .3) }, null, p, r * size[i], r * size[i]);
                    }
                    Pen2.Text(dc, d.ToString("HH:mm"), cx, cy, r * .98, r * .42, ink.Main, ink.Bold);
                    return;
                }
                if (how == "jour")
                {
                    // vingt-quatre heures : la nuit en bas, le jour en haut, et le soleil ou la lune à l'heure qu'il est
                    var ring = new[] { "#14193A", "#1B2250", "#2A2F6B", "#6A4C93", "#FF8A5C", "#FFC15E", "#8FD3FF", "#5BB8FF", "#4AA8FF", "#5BB8FF", "#8FD3FF", "#FFC15E", "#FF7A59", "#8E4C93", "#2A2F6B", "#1B2250" };
                    double th = r * .2, rr = r - th / 2 - 1; Color c1, c2;
                    for (int i = 0; i < 96; i++) { double q = i / 96.0 * ring.Length; Look.Hex(ring[(int)q], out c1); Look.Hex(ring[((int)q + 1) % ring.Length], out c2); Pen2.Arc(dc, cx, cy, rr, 180 + i * 3.75, 4.4, new Pen(new SolidColorBrush(Ink.Mix(c1, c2, q - (int)q)), th)); }
                    for (int i = 0; i < 24; i++) if (i % 6 != 0) { var p = Pen2.At(cx, cy, r - th * 1.35, 180 + i * 15); dc.DrawEllipse(i % 3 == 0 ? ink.Soft : ink.Faint, null, p, Math.Max(.8, r * .012), Math.Max(.8, r * .012)); } else { var p = Pen2.At(cx, cy, r - th * 1.5, 180 + i * 15); Pen2.Text(dc, i.ToString(), p.X, p.Y, r * .2, r * .15, ink.Soft, ink.Bold); }
                    var o = Pen2.At(cx, cy, rr, 180 + (d.Hour * 60 + d.Minute) / 1440.0 * 360); bool day = d.Hour >= 7 && d.Hour < 20; var sun = day ? Color.FromRgb(0xFF, 0xD2, 0x4A) : Color.FromRgb(0xE4, 0xEA, 0xFA);
                    Fx.Glow(dc, o.X, o.Y, th * (1.2 + .25 * Fx.Breath(t, 3)), sun, .9); dc.DrawEllipse(new SolidColorBrush(sun), new Pen(Brushes.White, 1.4), o, th * .42, th * .42);
                    if (!day) dc.DrawEllipse(Fx.B(Color.FromRgb(0x2A, 0x2F, 0x6B), .9), null, new Point(o.X + th * .16, o.Y - th * .1), th * .32, th * .32);
                    Pen2.Text(dc, text, cx, cy, r * 1.06, r * .5, ink.Main, ink.Bold);
                    return;
                }
                if (how == "rad")
                {
                    var c = ink.A; double a = exact * 6;
                    dc.DrawEllipse(new RadialGradientBrush(Ink.Fade(c, .18), Ink.Fade(c, .04)), new Pen(Fx.B(c, .6), 1.6), new Point(cx, cy), r, r);
                    for (int i = 1; i < 4; i++) dc.DrawEllipse(null, new Pen(Fx.B(c, .22), 1), new Point(cx, cy), r * i / 4, r * i / 4);
                    dc.DrawLine(new Pen(Fx.B(c, .22), 1), new Point(cx - r, cy), new Point(cx + r, cy)); dc.DrawLine(new Pen(Fx.B(c, .22), 1), new Point(cx, cy - r), new Point(cx, cy + r));
                    for (int i = 0; i < 24; i++) dc.DrawGeometry(Fx.B(c, .3 * (1 - i / 24.0)), null, Fx.Poly(new[] { new Point(cx, cy), Pen2.At(cx, cy, r, a - i * 3), Pen2.At(cx, cy, r, a - (i + 1) * 3 - .4) }));
                    dc.DrawLine(Pen2.Round(Fx.B(Fx.Lighter(c, .5)), 2), new Point(cx, cy), Pen2.At(cx, cy, r, a));
                    Action<double, double, double, Color> blip = (an, rr, z, col) => { double old = ((a - an) % 360 + 360) % 360 / 360; var p = Pen2.At(cx, cy, rr, an); Fx.Glow(dc, p.X, p.Y, z * 2.6, col, 1 - old * .7); dc.DrawEllipse(Fx.B(Fx.Lighter(col, .5)), null, p, z * .7, z * .7); };
                    blip((d.Hour % 12 + d.Minute / 60.0) * 30, r * .55, r * .07, ink.B); blip(d.Minute * 6, r * .84, r * .05, c);
                    dc.DrawRoundedRectangle(Fx.B(Color.FromRgb(8, 12, 18), .62), null, new Rect(cx - r * .56, cy - r * .22, r * 1.12, r * .44), r * .12, r * .12);
                    Pen2.Text(dc, text, cx, cy, r, r * .42, Brushes.White, ink.Bold);
                    return;
                }
                if (how == "vag")
                {
                    // les chiffres se remplissent au fil de l'heure
                    var ft = Fx.Fit(text, ink.Bold, w * .97, h * 1.15, 400, Brushes.White); var g = ft.BuildGeometry(new Point(cx - ft.Width / 2, cy - ft.Height / 2)); g.Freeze(); var box = g.Bounds;
                    dc.DrawGeometry(ink.Rail, new Pen(Fx.B(ink.A, .5), 1.2), g); Fx.Water(dc, g, box, .06 + .94 * (d.Minute + exact / 60) / 60, t, ink.A, ink.B);
                    return;
                }
                DrawSay(dc, w, h, how, ink, text, "", t, null);
            };
        }

        Action<DrawingContext, double, double, Face> DatePaint(BlockPlace b, string how)
        {
            return (dc, w, h, f) =>
            {
                var ink = Ink.Of(b); var d = DateTime.Now; double t = Time_;
                if (how == "sem")
                {
                    var mon = d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7)); double head = h * .3, cw = w / 7, y = head + 2, ch = h - head - 4, s = Math.Min(cw * .9, ch);
                    string m = d.ToString("MMMM yyyy", FrC); Pen2.Text(dc, char.ToUpper(m[0]) + m.Substring(1), w / 2, head * .46, w * .9, head * .84, ink.Main, ink.Bold, 30);
                    for (int i = 0; i < 7; i++)
                    {
                        var x = mon.AddDays(i); bool on = x == d.Date; var r = new Rect(cw * (i + .5) - Math.Min(cw * .45, s * .5), y, Math.Min(cw * .9, s), Math.Min(ch, s * 1.5)); r.Y = y + (ch - r.Height) / 2;
                        if (on) { Fx.Glow(dc, r.X + r.Width / 2, r.Y + r.Height / 2, r.Height * (.8 + .12 * Fx.Breath(t, 3)), ink.A, .55); dc.DrawRoundedRectangle(Flowing(ink.A, ink.B, t, r.Width * 3), null, r, r.Width * .26, r.Width * .26); } else dc.DrawRoundedRectangle(ink.Rail, null, r, r.Width * .26, r.Width * .26);
                        Pen2.Text(dc, "LMMJVSD"[i].ToString(), r.X + r.Width / 2, r.Y + r.Height * .26, r.Width * .7, r.Height * .26, on ? Brushes.White : ink.Faint, ink.Bold, 15);
                        Pen2.Text(dc, x.Day.ToString(), r.X + r.Width / 2, r.Y + r.Height * .62, r.Width * .82, r.Height * .5, on ? Brushes.White : x < d.Date ? ink.Faint : ink.Main, ink.Bold, 34);
                    }
                    return;
                }
                if (how == "mois")
                {
                    int n = DateTime.DaysInMonth(d.Year, d.Month); double cx = w / 2, cy = h / 2, r = Math.Min(w, h) / 2 - 4;
                    for (int i = 1; i <= n; i++)
                    {
                        var p = Pen2.At(cx, cy, r * .9, (i - 1) * 360.0 / n); bool on = i == d.Day; double z = r * (on ? .075 : .038);
                        if (on) Fx.Glow(dc, p.X, p.Y, r * (.2 + .06 * Fx.Breath(t, 2.4)), ink.A, .95);
                        dc.DrawEllipse(on ? Brushes.White : i < d.Day ? Fx.B(Ink.Mix(ink.A, ink.B, i / (double)n)) : ink.Rail, null, p, z, z);
                    }
                    Pen2.Text(dc, d.ToString("dddd", FrC), cx, cy - r * .42, r * 1.1, r * .22, ink.Soft, ink.Bold);
                    Pen2.Text(dc, d.Day.ToString(), cx, cy, r * 1.1, r * .84, ink.Line(new Rect(cx - r, cy - r, r * 2, r * 2)), ink.Bold);
                    Pen2.Text(dc, d.ToString("MMMM", FrC), cx, cy + r * .44, r * 1.1, r * .22, ink.Main, ink.Bold);
                    return;
                }
                DrawSay(dc, w, h, how, ink, how == "volets" || how == "mat" ? d.ToString("ddd", FrC).TrimEnd('.') + " " + d.Day : d.ToString("dddd d", FrC), d.ToString("MMMM yyyy", FrC), t, null);
            };
        }

        Action<DrawingContext, double, double, Face> ReboursPaint(BlockPlace b, string how)
        {
            return (dc, w, full, f) =>
            {
                var ink = Ink.Of(b); double t = Time_; string nm = Widgets.Get(b, "nom"); double top = nm.Length > 0 ? full * .2 : 0, h = full - top;
                if (top > 0) Pen2.Text(dc, nm, w / 2, top * .5, w * .94, top * .85, ink.Soft, ink.Bold, 22);
                var d = still ? DateTime.Now.AddHours(52).AddMinutes(14) : WidgetTime.ParseDate(Widgets.Get(b, "date"), DateTime.Now);
                if (d == null) { Pen2.Text(dc, "À régler", w / 2, full / 2, w * .9, full * .4, ink.Faint, ink.Bold, 30); return; }
                var left = d.Value - DateTime.Now; bool over = left.TotalSeconds <= 0; if (over) left = TimeSpan.Zero;
                int[] v = { (int)left.TotalDays, left.Hours, left.Minutes, left.Seconds }; string[] u = { "jours", "heures", "min", "sec" }; double[] part = { Math.Min(1, left.TotalDays / 30), left.Hours / 24.0, left.Minutes / 60.0, left.Seconds / 60.0 };
                dc.PushTransform(new TranslateTransform(0, top));
                if (over) DrawSay(dc, w, h, how == "ann" || how == "sab" ? "halo" : how, ink, "C'est l'heure !", "", t, null);
                else if (how == "sab")
                {
                    double s = Math.Min(h * .96, w * .44); Fx.Hourglass(dc, s * .46, h / 2, s, Math.Max(.06, Math.Min(1, left.TotalDays / 7)), t, ink); double x = s * .98;
                    string big = v[0] > 0 ? v[0] + " j " + v[1] + " h" : v[1] > 0 ? v[1] + " h " + v[2].ToString("00") : v[2] + " min " + v[3].ToString("00");
                    double fs = Pen2.Text(dc, big, x, h * .42, w - x - 4, h * .5, ink.Line(new Rect(x, 0, w - x, h)), ink.Bold, 80, System.Windows.TextAlignment.Left); Snug(dc, d.Value.ToString("dddd d MMMM", FrC), x, h * .74, w - x - 4, Math.Max(9, Math.Min(16, fs * .4)), ink.Soft, ink.Face, TextAlignment.Left);
                }
                else if (how == "ann")
                {
                    bool two = w < h * 2.2; double cw = two ? w / 2 : w / 4, ch = two ? h / 2 : h, r = Math.Min(cw, ch) / 2 - 3;
                    for (int i = 0; i < 4; i++)
                    {
                        double cx = cw * ((two ? i % 2 : i) + .5), cy = ch * ((two ? i / 2 : 0) + .5), th = r * .13; var c = Ink.Mix(ink.A, Fx.Spin(ink.B, 50), i / 3.0); Pen2.Gauge(dc, cx, cy, r - th, th, 0, 360, part[i], Fx.B(c), c, Fx.B(c, .15));
                        var p = Pen2.At(cx, cy, r - th, part[i] * 360); Fx.Glow(dc, p.X, p.Y, th * 1.8, Colors.White, .7); Pen2.Text(dc, v[i].ToString(), cx, cy - r * .08, r * 1.15, r * .74, ink.Main, ink.Bold); Pen2.Text(dc, u[i], cx, cy + r * .42, r, r * .24, ink.Soft, ink.Face, 14);
                    }
                }
                else DrawSay(dc, w, h, how, ink, v[0] > 0 ? v[0] + "j " + v[1].ToString("00") + "h" + v[2].ToString("00") : v[1].ToString("00") + ":" + v[2].ToString("00") + ":" + v[3].ToString("00"), "", t, null);
                dc.Pop();
            };
        }

        // ---------------------------------------------------------------- mesures

        static Geometry Hexagon(double x, double y, double r) { return Fx.Poly(Enumerable.Range(0, 6).Select(i => Pen2.At(x, y, r, i * 60))); }

        bool DrawMeter2(DrawingContext dc, double w, double h, BlockPlace b, Ink ink, string how, string text, string label, Brush value, double lv)
        {
            double t = Time_, cx = w / 2, cy = h / 2;
            if (how == "vag")
            {
                var box = new Rect(1, 1, w - 2, h - 2); double rad = Math.Min(w, h) * .18; var g = Fx.Box(box, rad);
                dc.DrawGeometry(ink.Rail, null, g); Fx.Water(dc, g, box, Math.Max(.04, lv), t, ink.A, ink.B); dc.DrawGeometry(null, new Pen(Fx.B(ink.A, .55), 1.4), g);
                Pen2.Text(dc, text, cx, h * .44, w * .86, h * .46, Brushes.White, ink.Bold); Pen2.Text(dc, label, cx, h * .76, w * .86, h * .18, Fx.B(Colors.White, .82), ink.Bold, 17);
                return true;
            }
            if (how == "arc")
            {
                double r = Math.Min(w / 2, h * .84) - 3, y = h / 2 + r * .42; int n = 28;
                for (int i = 0; i < n; i++)
                {
                    double k = (i + .5) / n, a = -90 + 180 * k; bool on = k <= lv; var c = Ink.Mix(ink.A, Fx.Spin(ink.B, 30), k); var p1 = Pen2.At(cx, y, r * .76, a); var p2 = Pen2.At(cx, y, r * .97, a);
                    if (on) dc.DrawLine(Pen2.Round(Fx.B(c, .22), r * .12), p1, p2); dc.DrawLine(Pen2.Round(on ? Fx.B(c) : ink.Rail, Math.Max(1.6, r * .055)), p1, p2);
                }
                var head = Pen2.At(cx, y, r * .865, -90 + 180 * lv); Fx.Glow(dc, head.X, head.Y, r * (.2 + .07 * Fx.Breath(t, 2)), Fx.Lighter(ink.B, .4), .9);
                Pen2.Text(dc, text, cx, y - r * .24, r * 1.24, r * .5, value, ink.Bold); Pen2.Text(dc, label, cx, y + r * .12, r * 1.5, r * .22, ink.Soft, ink.Face, 16);
                return true;
            }
            if (how == "neon")
            {
                double p = Fx.Flicker(t, text.Length); Fx.Glow(dc, cx, h * .4, Math.Min(w, h) * .62, ink.A, .2 * p); Fx.Neon(dc, text, cx, h * .38, w * .92, h * .6, ink.A, ink.Bold, p); Pen2.Text(dc, label, cx, h * .72, w * .9, h * .17, ink.Soft, ink.Bold, 16);
                double th = Math.Max(2.4, h * .03), y = h - th * 2.6, x0 = w * .1, x1 = w * .9, xe = x0 + (x1 - x0) * lv; dc.DrawLine(Pen2.Round(ink.Rail, th), new Point(x0, y), new Point(x1, y));
                if (lv > .01) { dc.DrawLine(Pen2.Round(Fx.B(ink.B, .2), th * 3.4), new Point(x0, y), new Point(xe, y + .01)); dc.DrawLine(Pen2.Round(Fx.B(Fx.Lighter(ink.B, .5)), th), new Point(x0, y), new Point(xe, y + .01)); }
                return true;
            }
            if (how == "pouls")
            {
                // un battement d'autant plus rapide et haut que la valeur est forte
                double top = h * .42, base_ = top + (h - top) * .62, amp = (h - top) * (.28 + .42 * lv), beats = 1.5 + 3 * lv, pace = .16; Pen2.Text(dc, text, 3, top * .52, w * .6, top, value, ink.Bold, 60, TextAlignment.Left); Pen2.Text(dc, label, w - 3, top * .55, w * .36, top * .5, ink.Soft, ink.Face, 15, TextAlignment.Right);
                var p = new List<Point>(); int n = (int)Math.Max(40, Math.Min(160, w / 3)); double run = Fx.Wrap(t * pace * (1 + lv));
                for (int i = 0; i <= n; i++) { double q = Fx.Wrap(i / (double)n * beats), v = q > .3 && q < .36 ? .22 * Math.Sin((q - .3) / .06 * Math.PI) : q > .42 && q < .46 ? -.3 * (q - .42) / .04 : q >= .46 && q < .5 ? -.3 + 1.3 * (q - .46) / .04 : q >= .5 && q < .55 ? 1 - 1.5 * (q - .5) / .05 : q >= .55 && q < .6 ? -.5 + .5 * (q - .55) / .05 : q > .68 && q < .8 ? .28 * Math.Sin((q - .68) / .12 * Math.PI) : 0; p.Add(new Point(w * i / n, base_ - amp * v)); }
                for (int i = 1; i <= n; i++) { double age = Fx.Wrap(run - i / (double)n); if (age > .93) continue; double k = Math.Pow(1 - age, 1.6); dc.DrawLine(Pen2.Round(Fx.B(ink.A, .2 * k), 7), p[i - 1], p[i]); dc.DrawLine(Pen2.Round(Fx.B(Fx.Lighter(Ink.Mix(ink.A, ink.B, i / (double)n), .25 * k), .12 + .88 * k), 2.2), p[i - 1], p[i]); }
                var head = p[Math.Min(n, (int)(run * n))]; Fx.Glow(dc, head.X, head.Y, 13, ink.A, .9); dc.DrawEllipse(Brushes.White, null, head, 2.6, 2.6);
                return true;
            }
            if (how == "hex")
            {
                double s = Math.Max(5, Math.Sqrt(w * h / 78)), dx = s * 1.732, dy = s * 1.5; int cols = (int)(w / dx) + 2, rows = (int)(h / dy) + 2;
                for (int j = 0; j < rows; j++) for (int i = 0; i < cols; i++)
                {
                    double x = i * dx + (j % 2) * dx / 2, y = j * dy + s * .2; double up = 1 - y / h + (Fx.Dice(i * 7 + j * 31) - .5) * .14; bool on = up <= lv; if (x - s < -s * .4 || x + s > w + s * .4 || y + s > h + s * .5) continue;
                    var c = Ink.Mix(ink.A, ink.B, Math.Max(0, Math.Min(1, up))); dc.DrawGeometry(on ? Fx.B(c, .5 + .4 * Math.Abs(Math.Sin(t * .9 + Fx.Dice(i + j * 13) * 6))) : ink.Rail, null, Hexagon(x, y, s * .9));
                }
                dc.DrawRectangle(new RadialGradientBrush(Color.FromArgb(0xB8, 8, 10, 18), Color.FromArgb(0, 8, 10, 18)), null, new Rect(w * .04, h * .1, w * .92, h * .8));
                Pen2.Text(dc, text, cx, h * .45, w * .84, h * .42, Brushes.White, ink.Bold); Pen2.Text(dc, label, cx, h * .74, w * .8, h * .17, Fx.B(Colors.White, .85), ink.Bold, 16);
                return true;
            }
            if (how == "therm")
            {
                bool tall = h > w * 1.1; double len = tall ? h * .62 : w - 8, r = tall ? Math.Min(w * .13, h * .09) : h * .13, tube = r * .58;
                Point bulb = tall ? new Point(w * .28, h - r - 3) : new Point(r + 3, h - r - 4), end = tall ? new Point(w * .28, r + 2) : new Point(w - tube - 4, h - r - 4); double full = tall ? bulb.Y - end.Y : end.X - bulb.X;
                Func<double, Point> at = k => tall ? new Point(bulb.X, bulb.Y - full * k) : new Point(bulb.X + full * k, bulb.Y); var hot = Ink.Mix(ink.A, ink.B, lv);
                dc.DrawLine(Pen2.Round(ink.Rail, tube * 2), bulb, end); dc.DrawEllipse(ink.Rail, null, bulb, r, r); Fx.Glow(dc, bulb.X, bulb.Y, r * (2 + .3 * Fx.Breath(t, 2.2)), hot, .5);
                dc.DrawLine(Pen2.Round(new LinearGradientBrush(tall ? ink.B : ink.A, tall ? ink.A : ink.B, tall ? 90 : 0) { MappingMode = BrushMappingMode.Absolute, StartPoint = tall ? end : bulb, EndPoint = tall ? bulb : end }, tube * 1.2), bulb, at(Math.Max(.03, lv)));
                dc.DrawEllipse(new RadialGradientBrush(Fx.Lighter(ink.A, .4), ink.A) { GradientOrigin = new Point(.35, .3) }, null, bulb, r * .78, r * .78);
                for (int i = 1; i < 10; i++) { var p = at(.1 + i * .09); double k = tube * (i % 5 == 0 ? 2.2 : 1.7); dc.DrawLine(new Pen(ink.Faint, 1), tall ? new Point(p.X + tube * 1.25, p.Y) : new Point(p.X, p.Y - tube * 1.25), tall ? new Point(p.X + k, p.Y) : new Point(p.X, p.Y - k)); }
                if (tall) { Pen2.Text(dc, text, w * .7, h * .42, w * .5, h * .3, value, ink.Bold, 60); Pen2.Text(dc, label, w * .7, h * .6, w * .5, h * .12, ink.Soft, ink.Face, 15); }
                else { Pen2.Text(dc, text, 3, h * .3, w * .6, h * .56, value, ink.Bold, 80, TextAlignment.Left); Pen2.Text(dc, label, w - 3, h * .34, w * .34, h * .24, ink.Soft, ink.Face, 16, TextAlignment.Right); }
                return true;
            }
            if (how == "orbe")
            {
                double r = Math.Min(w, h) / 2 * .7; DrawOrb(dc, cx, cy, r, ink.A, ink.B, lv, t); Pen2.Text(dc, text, cx, cy - r * .06, r * 1.5, r * .62, Brushes.White, ink.Bold); Pen2.Text(dc, label, cx, cy + r * .42, r * 1.2, r * .26, Fx.B(Colors.White, .85), ink.Bold, 16);
                return true;
            }
            return false;
        }

        /// <summary>Une boule d'énergie : plus « k » monte, plus elle brille et plus ses grains tournent vite.</summary>
        static void DrawOrb(DrawingContext dc, double cx, double cy, double r, Color a, Color b, double k, double t)
        {
            Fx.Glow(dc, cx, cy, r * (1.3 + .12 * Math.Sin(t * 2)), a, .3 + .5 * k);
            dc.DrawEllipse(new RadialGradientBrush(new GradientStopCollection { new GradientStop(Fx.Lighter(a, .25 + .3 * k), 0), new GradientStop(a, .5), new GradientStop(Fx.Darker(b, .55), 1) }) { GradientOrigin = new Point(.38, .32) }, null, new Point(cx, cy), r, r);
            for (int i = 0; i < 3; i++) { dc.PushTransform(new RotateTransform(i * 60 + t * 12, cx, cy)); dc.DrawEllipse(null, new Pen(Fx.B(Fx.Lighter(b, .5), .32), 1.2), new Point(cx, cy), r * .98, r * (.28 + .12 * Math.Sin(t * .8 + i))); dc.Pop(); }
            for (int i = 0; i < 12; i++) { double an = i * 30 + t * (24 + 130 * k) * (i % 2 == 0 ? 1 : .7), rr = r * (1.1 + .22 * Fx.Dice(i)); var p = Pen2.At(cx, cy, rr, an); dc.DrawEllipse(Fx.B(Fx.Lighter(i % 2 == 0 ? a : b, .5), .35 + .6 * k), null, p, Math.Max(1, r * .03), Math.Max(1, r * .03)); }
        }

        // ---------------------------------------------------------------- volume

        bool DrawVolume2(DrawingContext dc, double w, double h, Ink ink, string how, double vol, double peak, bool muted, string text, string name)
        {
            double t = Time_, loud = muted ? 0 : Math.Min(1, peak) * vol, cx = w / 2; bool tall = h > w;
            if (how == "vag")
            {
                var box = new Rect(1, 1, w - 2, h - 2); var g = Fx.Box(box, Math.Min(w, h) * .24); dc.DrawGeometry(ink.Rail, null, g); Fx.Water(dc, g, box, vol, t * (1 + loud * 2), ink.A, ink.B); dc.DrawGeometry(null, new Pen(Fx.B(ink.A, .35 + .6 * loud), 1.6), g);
                Pen2.Text(dc, text, cx, h * (tall ? .16 : .36), w * .84, h * (tall ? .15 : .46), Brushes.White, ink.Bold, 30); Pen2.Text(dc, name, cx, h * (tall ? .9 : .76), w * .86, h * (tall ? .12 : .28), Brushes.White, ink.Bold, 16);
                return true;
            }
            if (how == "pts")
            {
                double head = Math.Min(24, h * .24), s = Math.Max(7, Math.Min(16, Math.Sqrt(w * (h - head) / 90))); int cols = Math.Max(3, (int)(w / s)), rows = Math.Max(2, (int)((h - head) / s)); double x0 = (w - cols * s) / 2, y0 = head + (h - head - rows * s) / 2;
                Pen2.Text(dc, name, 3, head * .48, w * .62, head * .9, ink.Main, ink.Bold, 15, TextAlignment.Left); Pen2.Text(dc, text, w - 3, head * .48, w * .32, head * .9, ink.Soft, ink.Bold, 15, TextAlignment.Right);
                for (int i = 0; i < cols; i++) for (int j = 0; j < rows; j++)
                {
                    double k = tall ? 1 - (j + .5) / rows : (i + .5) / cols; bool on = k <= vol, hot = on && loud > .02 && k <= loud + .05 * Math.Sin(t * 6 + (tall ? i : j)); var c = Ink.Mix(ink.A, ink.B, k);
                    dc.DrawEllipse(hot ? Fx.B(Fx.Lighter(c, .55)) : on ? Fx.B(c, .8) : ink.Rail, null, new Point(x0 + s * (i + .5), y0 + s * (j + .5)), s * (hot ? .42 : on ? .33 : .2), s * (hot ? .42 : on ? .33 : .2));
                }
                return true;
            }
            if (how == "neon")
            {
                double th = Math.Max(4, Math.Min(w, h) * .12), p = muted ? .4 : .8 + .2 * loud; var a = tall ? new Point(cx, h * .84) : new Point(th * 1.6, h * .7); var z = tall ? new Point(cx, h * .16) : new Point(w - th * 1.6, h * .7); var e = new Point(a.X + (z.X - a.X) * vol, a.Y + (z.Y - a.Y) * vol + .01);
                dc.DrawLine(Pen2.Round(ink.Rail, th), a, z);
                if (vol > .01) { foreach (var q in new[] { new[] { 3.4 + loud, .1 }, new[] { 2.1, .2 }, new[] { 1, .85 } }) dc.DrawLine(Pen2.Round(new LinearGradientBrush(Ink.Fade(ink.A, q[1] * p), Ink.Fade(ink.B, q[1] * p), 0) { MappingMode = BrushMappingMode.Absolute, StartPoint = a, EndPoint = z }, th * (1 + (q[0] - 1) * .55)), a, e); dc.DrawLine(Pen2.Round(Fx.B(Colors.White, .5 + .5 * loud), th * .32), a, e); }
                if (tall) { Fx.Neon(dc, text, cx, h * .06, w * .94, h * .1, ink.B, ink.Bold, p, 20); Pen2.Text(dc, name, cx, h * .95, w * .94, h * .08, ink.Soft, ink.Bold, 14); } else { Pen2.Text(dc, name, 4, h * .26, w * .6, h * .38, ink.Main, ink.Bold, 18, TextAlignment.Left); Fx.Neon(dc, text, w - 4, h * .26, w * .34, h * .4, ink.B, ink.Bold, p, 22, TextAlignment.Right); }
                return true;
            }
            if (how == "orbe")
            {
                double foot = Math.Min(22, h * .16), r = Math.Min(w, h - foot) / 2 * .68, cy = (h - foot) / 2; DrawOrb(dc, cx, cy, r * (1 + .08 * loud), ink.A, ink.B, loud, t); Pen2.Arc(dc, cx, cy, r * 1.34, -135, 270, Pen2.Round(ink.Rail, r * .07)); Pen2.Arc(dc, cx, cy, r * 1.34, -135, 270 * vol, Pen2.Round(Fx.B(Fx.Lighter(ink.B, .3)), r * .07));
                Pen2.Text(dc, text, cx, cy, r * 1.4, r * .6, Brushes.White, ink.Bold); Pen2.Text(dc, name, cx, h - foot * .5, w * .96, foot, ink.Soft, ink.Bold, 15);
                return true;
            }
            if (how == "arc" || how == "aiguille")
            {
                double foot = Math.Min(22, h * .17), r = Math.Min(w / 2, (h - foot) * .93) - 4, y = (h - foot) / 2 + r * .47;
                if (how == "arc")
                {
                    double th = r * .16; Pen2.Gauge(dc, cx, y, r - th, th, -90, 180, vol, ink.Line(new Rect(cx - r, y - r, r * 2, r)), ink.A, ink.Rail); if (loud > .02) Pen2.Arc(dc, cx, y, r - th, -90, 180 * loud, Pen2.Round(Fx.B(Colors.White, .55), th * .3));
                    var p = Pen2.At(cx, y, r - th, -90 + 180 * vol); dc.DrawEllipse(Brushes.White, null, p, th * .62, th * .62); dc.DrawEllipse(Fx.B(ink.A), null, p, th * .34, th * .34); Pen2.Text(dc, text, cx, y - r * .28, r * 1.1, r * .46, ink.Main, ink.Bold);
                }
                else
                {
                    // un vieux VU-mètre : l'aiguille suit le son, le point de couleur dit le volume
                    var box = new Rect(cx - r, y - r * 1.04, r * 2, r * 1.2); dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(0xFB, 0xF0, 0xCF), Color.FromRgb(0xE6, 0xC9, 0x86), 90), new Pen(Fx.B(Color.FromRgb(0x2A, 0x22, 0x14)), Math.Max(2, r * .05)), box, r * .1, r * .1); dc.PushClip(Fx.Box(box, r * .1));
                    for (int i = 0; i <= 20; i++) { var c = i > 15 ? Color.FromRgb(0xC8, 0x2B, 0x2B) : Color.FromRgb(0x2A, 0x22, 0x14); dc.DrawLine(Pen2.Round(Fx.B(c), Math.Max(1, r * (i % 5 == 0 ? .025 : .013))), Pen2.At(cx, y, r * .8, -50 + i * 5), Pen2.At(cx, y, r * (i % 5 == 0 ? .93 : .87), -50 + i * 5)); }
                    Pen2.Arc(dc, cx, y, r * .8, 25, 25, new Pen(Fx.B(Color.FromRgb(0xC8, 0x2B, 0x2B)), Math.Max(1.5, r * .03))); var v = Pen2.At(cx, y, r * .72, -50 + 100 * vol); dc.DrawEllipse(Fx.B(ink.A), null, v, r * .04, r * .04);
                    Pen2.Text(dc, text, cx - r * .66, y - r * .02, r * .5, r * .2, Fx.B(Color.FromRgb(0x2A, 0x22, 0x14), .8), ink.Bold); double na = -50 + 100 * Math.Min(1, loud * 1.1 + .01 * Math.Sin(t * 7)); dc.DrawLine(Pen2.Round(Fx.B(Colors.Black, .18), r * .03), Pen2.At(cx + r * .03, y + r * .04, r * .1, na), Pen2.At(cx + r * .03, y + r * .04, r * .88, na)); dc.DrawLine(Pen2.Round(Fx.B(Color.FromRgb(0x1B, 0x15, 0x0D)), Math.Max(1.4, r * .022)), Pen2.At(cx, y, r * .05, na), Pen2.At(cx, y, r * .9, na));
                    dc.DrawEllipse(Fx.B(Color.FromRgb(0x1B, 0x15, 0x0D)), null, new Point(cx, y + r * .06), r * .13, r * .13); dc.Pop();
                }
                Pen2.Text(dc, name, cx, h - foot * .5, w * .96, foot, ink.Soft, ink.Bold, 15);
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- mois, lune, soleil

        Action<DrawingContext, double, double, Face> MonthPaint(BlockPlace b, string how)
        {
            return (dc, w, h, f) =>
            {
                var ink = Ink.Of(b); var today = DateTime.Today; double t = Time_; int lead = ((int)new DateTime(today.Year, today.Month, 1).DayOfWeek + 6) % 7, days = DateTime.DaysInMonth(today.Year, today.Month), rows = (lead + days + 6) / 7; string title = today.ToString("MMMM", FrC); title = char.ToUpper(title[0]) + title.Substring(1);
                if (how == "rond")
                {
                    double cx = w / 2, cy = h / 2, r = Math.Min(w, h) / 2 - 3;
                    for (int d = 1; d <= days; d++)
                    {
                        double a = (d - .5) * 360.0 / days; bool on = d == today.Day, we = new DateTime(today.Year, today.Month, d).DayOfWeek == DayOfWeek.Saturday || new DateTime(today.Year, today.Month, d).DayOfWeek == DayOfWeek.Sunday; var p = Pen2.At(cx, cy, r * .9, a);
                        if (on) { Fx.Glow(dc, p.X, p.Y, r * (.24 + .05 * Fx.Breath(t, 2.6)), ink.A, .9); dc.DrawEllipse(new LinearGradientBrush(ink.A, ink.B, 45), null, p, r * .1, r * .1); }
                        Pen2.Text(dc, d.ToString(), p.X, p.Y, r * .16, r * (on ? .15 : .12), on ? Brushes.White : d < today.Day ? ink.Faint : we ? Fx.B(ink.A) : ink.Main, ink.Bold);
                        dc.DrawLine(Pen2.Round(d <= today.Day ? Fx.B(Ink.Mix(ink.A, ink.B, d / (double)days)) : ink.Rail, Math.Max(2, r * .035)), Pen2.At(cx, cy, r * .68, a), Pen2.At(cx, cy, r * .76, a));
                    }
                    Pen2.Text(dc, title, cx, cy - r * .12, r * 1.1, r * .34, ink.Main, ink.Bold); Pen2.Text(dc, "encore " + (days - today.Day) + " j", cx, cy + r * .2, r * .9, r * .18, ink.Soft, ink.Face);
                    return;
                }
                double head = h * .18, cw = w / 7, ch = (h - head) / rows, z = Math.Min(cw, ch); if (how == "neon") Fx.Neon(dc, title, w / 2, head * .48, w * .9, head * .9, ink.A, ink.Bold, Fx.Flicker(t)); else Pen2.Text(dc, title, w / 2, head * .46, w * .9, head * .8, ink.Main, ink.Bold, 28);
                for (int d = 1; d <= days; d++)
                {
                    int at = lead + d - 1; double x = cw * (at % 7 + .5), y = head + ch * (at / 7 + .5), r = z * .4; bool on = d == today.Day, past = d < today.Day; var c = Ink.Mix(ink.A, Fx.Spin(ink.B, 40), at / 7 / (double)rows);
                    if (how == "neon") { if (on) { foreach (var q in new[] { 7.0, 3.5, 1.6 }) dc.DrawEllipse(null, new Pen(Fx.B(q < 2 ? Fx.Lighter(c, .6) : c, q < 2 ? 1 : .22), q), new Point(x, y), r, r); } Pen2.Text(dc, d.ToString(), x, y, r * 1.5, r * 1.3, on ? Brushes.White : past ? ink.Faint : Fx.B(Fx.Lighter(c, .45)), ink.Bold, 20); continue; }
                    double wave = Math.Max(0, 1 - Math.Abs(Fx.Wrap(t / 5) * 14 - at % 7 - at / 7) / 1.6); if (on) Fx.Glow(dc, x, y, r * (1.7 + .3 * Fx.Breath(t, 2.4)), ink.A, .8);
                    dc.DrawEllipse(on ? Brushes.White : past ? Fx.B(Fx.Lighter(c, .4 * wave), .9) : ink.Rail, null, new Point(x, y), r * (on ? 1 : .86), r * (on ? 1 : .86)); Pen2.Text(dc, d.ToString(), x, y, r * 1.3, r * 1.15, on ? Fx.B(Fx.Darker(ink.A, .25)) : past ? Fx.B(Colors.White, .92) : ink.Main, ink.Bold, 18);
                }
            };
        }

        static void DrawMoon(DrawingContext dc, double cx, double cy, double r, double angle)
        {
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x23, 0x28, 0x3A)), null, new Point(cx, cy), r, r); dc.PushClip(MoonShape(cx, cy, r, angle));
            dc.DrawEllipse(new RadialGradientBrush(Color.FromRgb(0xFF, 0xFD, 0xF2), Color.FromRgb(0xC2, 0xC6, 0xD6)) { GradientOrigin = new Point(.38, .34) }, null, new Point(cx, cy), r, r);
            double[] s = { -.34, -.3, .24, .18, -.42, .2, -.12, .16, .15, .33, .12, .1, -.2, .5, .13, .5, .2, .09 }; for (int i = 0; i < s.Length; i += 3) dc.DrawEllipse(Fx.B(Color.FromRgb(0x55, 0x5C, 0x7A), .18), null, new Point(cx + s[i] * r, cy + s[i + 1] * r), s[i + 2] * r, s[i + 2] * r); dc.Pop();
        }

        Action<DrawingContext, double, double, Face> MoonPaint(BlockPlace b, string how)
        {
            return (dc, w, h, f) =>
            {
                var ink = Ink.Of(b); var now = still ? new DateTime(2026, 12, 20, 20, 0, 0, DateTimeKind.Utc) : DateTime.UtcNow; double angle = Sky.Moon(now), t = Time_; bool text = Widgets.Get(b, "leg") != "0";
                if (how == "pha")
                {
                    double foot = text ? Math.Min(24, h * .24) : 0, r0 = Math.Min(w / 7.4, (h - foot) / 2.2);
                    for (int i = -3; i <= 3; i++) { double r = r0 * (i == 0 ? .95 : .62 - Math.Abs(i) * .06), x = w / 2 + i * r0 * 1.02 + Math.Sign(i) * r0 * .16, y = (h - foot) / 2; if (i == 0) Fx.Glow(dc, x, y, r * (1.5 + .12 * Fx.Breath(t, 4)), Color.FromRgb(0xE6, 0xEC, 0xFF), .5); dc.PushOpacity(i == 0 ? 1 : .8 - Math.Abs(i) * .14); DrawMoon(dc, x, y, r, (Sky.Moon(now.AddDays(i * 3)) + 360) % 360); dc.Pop(); }
                    if (text) Snug(dc, Sky.MoonName(angle) + "  ·  " + Math.Round(Sky.Lit(angle) * 100) + " %", w / 2, h - foot * .5, w * .96, Math.Min(16, foot * .66), ink.Main, ink.Bold, TextAlignment.Center);
                    return;
                }
                var g = Fx.Box(new Rect(0, 0, w, h), 14); dc.PushClip(g); dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x07, 0x0A, 0x1E), Color.FromRgb(0x25, 0x2C, 0x5C), 90), null, new Rect(0, 0, w, h)); int n = (int)Math.Max(20, Math.Min(70, w * h / 1500));
                for (int i = 0; i < n; i++) { double k = .25 + .75 * Math.Abs(Math.Sin(t * (.4 + Fx.Dice(i)) + i)); dc.DrawEllipse(Fx.B(Colors.White, k * .9), null, new Point(w * Fx.Dice(i + 10), h * .86 * Fx.Dice(i + 80)), .5 + Fx.Dice(i + 30), .5 + Fx.Dice(i + 30)); }
                double sh = Fx.Wrap(t / 8); if (sh < .09) { double k = sh / .09; var p = new Point(w * (.2 + .6 * k), h * (.08 + .3 * k)); dc.DrawLine(Pen2.Round(new LinearGradientBrush(Ink.Fade(Colors.White, 0), Ink.Fade(Colors.White, .9 * (1 - k)), 25), 1.6), new Point(p.X - w * .16, p.Y - h * .08), p); }
                double mr = Math.Min(w, h) * .27, mx = w * .66, my = h * .4; Fx.Glow(dc, mx, my, mr * (1.9 + .1 * Fx.Breath(t, 5)), Color.FromRgb(0xDD, 0xE6, 0xFF), .45); DrawMoon(dc, mx, my, mr, angle);
                for (int k = 0; k < 2; k++) { var p = new List<Point>(); for (int i = 0; i <= 10; i++) p.Add(new Point(w * i / 10.0, h * (.82 + k * .08) - h * .07 * Fx.Dice(i + k * 20))); dc.DrawGeometry(Fx.B(k == 0 ? Color.FromRgb(0x15, 0x1A, 0x3C) : Color.FromRgb(0x0B, 0x0E, 0x24)), null, Pen2.Smooth(p, h + 2)); }
                if (text) Snug(dc, Sky.MoonName(angle), 11, h - Math.Min(16, h * .1), w - 20, Math.Max(9, Math.Min(17, h * .1)), Brushes.White, ink.Bold, TextAlignment.Left); dc.Pop();
            };
        }

        Action<DrawingContext, double, double, Face> SunPaint(BlockPlace b, string how)
        {
            var at = (Widgets.Get(b, "coin").Length > 0 ? Widgets.Get(b, "coin") : "48.85,2.35").Split(','); double lat = 48.85, lon = 2.35; var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (at.Length == 2) { double.TryParse(at[0], System.Globalization.NumberStyles.Float, inv, out lat); double.TryParse(at[1], System.Globalization.NumberStyles.Float, inv, out lon); }
            return (dc, w, h, f) =>
            {
                var ink = Ink.Of(b); var now = still ? DateTime.Today.AddHours(15.2) : DateTime.Now; DateTime rise, set; double t = Time_; if (!Sky.Sun(now.Date, lat, lon, out rise, out set)) { Pen2.Text(dc, "Pas de lever aujourd'hui", w / 2, h / 2, w * .9, h * .4, ink.Soft, ink.Face, 18); return; }
                rise = rise.ToLocalTime(); set = set.ToLocalTime(); double share = (now - rise).TotalSeconds / (set - rise).TotalSeconds; bool day = share >= 0 && share <= 1; var gold = Color.FromRgb(0xFF, 0xC8, 0x45);
                if (how == "cad")
                {
                    double cx = w / 2, cy = h / 2, r = Math.Min(w, h) / 2 - 4, a0 = 180 + rise.TimeOfDay.TotalDays * 360, a1 = (set - rise).TotalDays * 360, an = 180 + now.TimeOfDay.TotalDays * 360, th = r * .13; Pen2.Arc(dc, cx, cy, r * .88, 0, 360, new Pen(Fx.B(Color.FromRgb(0x3A, 0x46, 0x8C), .55), th)); Pen2.Arc(dc, cx, cy, r * .88, a0, a1, Pen2.Round(new LinearGradientBrush(Color.FromRgb(0xFF, 0x8A, 0x3D), gold, 0), th));
                    var p = Pen2.At(cx, cy, r * .88, an); Fx.Glow(dc, p.X, p.Y, r * (.28 + .05 * Fx.Breath(t, 3)), day ? gold : Color.FromRgb(0xC9, 0xD6, 0xFF), .95); dc.DrawEllipse(Brushes.White, null, p, r * .075, r * .075); var left = day ? set - now : (now > set ? rise.AddDays(1) : rise) - now;
                    Pen2.Text(dc, (int)left.TotalHours + " h " + left.Minutes.ToString("00"), cx, cy - r * .14, r * 1.1, r * .4, ink.Main, ink.Bold); Pen2.Text(dc, day ? "de jour restant" : "avant le jour", cx, cy + r * .14, r * 1.1, r * .17, ink.Soft, ink.Face); Pen2.Text(dc, rise.ToString("HH:mm") + "  –  " + set.ToString("HH:mm"), cx, cy + r * .38, r * 1.1, r * .16, ink.Soft, ink.Bold);
                    return;
                }
                // un horizon : la couleur du ciel et la hauteur du soleil suivent l'heure, la mer scintille
                dc.PushClip(Fx.Box(new Rect(0, 0, w, h), 14)); double up = day ? Math.Sin(share * Math.PI) : 0, sea = h * .68; var top = day ? Ink.Mix(Color.FromRgb(0x3B, 0x3F, 0x8F), Color.FromRgb(0x3C, 0x9A, 0xF0), up) : Color.FromRgb(0x08, 0x0B, 0x22); var low = day ? Ink.Mix(Color.FromRgb(0xFF, 0x7E, 0x5A), Color.FromRgb(0xBF, 0xE5, 0xFF), up) : Color.FromRgb(0x2B, 0x2F, 0x62);
                dc.DrawRectangle(new LinearGradientBrush(top, low, 90), null, new Rect(0, 0, w, sea)); double sx = w * (.12 + .76 * (day ? share : .7)), sy = day ? sea - up * sea * .72 + h * .02 : h * .26, sr = Math.Min(w, h) * .09; var sun = day ? Ink.Mix(Color.FromRgb(0xFF, 0x9A, 0x4D), Color.FromRgb(0xFF, 0xF0, 0xB8), up) : Color.FromRgb(0xE4, 0xEA, 0xFA);
                Fx.Glow(dc, sx, sy, sr * (3.6 + .3 * Fx.Breath(t, 4)), sun, .75); dc.DrawEllipse(new SolidColorBrush(sun), null, new Point(sx, sy), sr, sr); dc.DrawRectangle(new LinearGradientBrush(Fx.Darker(low, .35), Fx.Darker(top, .55), 90), null, new Rect(0, sea, w, h - sea));
                for (int i = 0; i < 26; i++) { double k = i / 26.0, y = sea + 2 + (h - sea) * k, len = sr * (1 + 2.4 * k) * (.3 + .7 * Math.Abs(Math.Sin(t * 1.6 + i * 1.3))); dc.DrawLine(Pen2.Round(Fx.B(Fx.Lighter(sun, .3), .55 * (1 - k * .7)), 1.5), new Point(sx - len + 4 * Math.Sin(t + i), y), new Point(sx + len + 4 * Math.Sin(t + i), y)); }
                double fs = Math.Max(9, Math.Min(16, h * .1)); Snug(dc, "↑ " + rise.ToString("HH:mm"), 10, h - fs * .9, w * .45, fs, Brushes.White, ink.Bold, TextAlignment.Left); Snug(dc, "↓ " + set.ToString("HH:mm"), w - 10, h - fs * .9, w * .45, fs, Brushes.White, ink.Bold, TextAlignment.Right); dc.Pop();
            };
        }

        // ---------------------------------------------------------------- concentration et rappel

        Action<DrawingContext, double, double, Face> PomoPaint(BlockPlace b, string how)
        {
            return (dc, w, h, f) =>
            {
                Pomo p; if (still || !pomos.TryGetValue(b.Id, out p)) { p = new Pomo { Work = Int(b, "trav", 25), Done = 2 }; p.Left = TimeSpan.FromSeconds(p.Work * 42.5); }
                var ink = Ink.Of(b); var left = p.Running ? p.End - DateTime.Now : p.Left; if (left < TimeSpan.Zero) left = TimeSpan.Zero; if (p.Rest) { ink.A = Color.FromRgb(0x2F, 0xD8, 0xA0); ink.B = Color.FromRgb(0x4C, 0xB8, 0xFF); }
                double share = Math.Max(0, Math.Min(1, left.TotalMinutes / Math.Max(1, p.Minutes))), t = p.Running || still ? Time_ : 0, cx = w / 2, r = Math.Min(w, h) / 2, body = h / 2 + r * .42; string clock = ((int)left.TotalMinutes).ToString("00") + ":" + left.Seconds.ToString("00"), word = p.Rest ? "Pause" : "Concentration";
                if (how == "sab") { double s = body * .98, x = w > h * 1.25 ? w * .28 : w * .24; Fx.Hourglass(dc, x, body * .52, Math.Min(s, w * .56), share, t, ink); Pen2.Text(dc, clock, w * .7, body * .46, w * .52, body * .44, ink.Main, ink.Bold); Pen2.Text(dc, word, w * .7, body * .76, w * .5, body * .16, ink.Soft, ink.Face, 16); }
                else if (how == "pts")
                {
                    int n = p.Minutes, cols = Math.Max(5, (int)Math.Ceiling(Math.Sqrt(n * w / Math.Max(1, body * .56)))), rows = (n + cols - 1) / cols; double top = body * .42, s = Math.Min(w * .96 / cols, (body - top) / rows), x0 = (w - s * cols) / 2, gone = n * (1 - share);
                    Pen2.Text(dc, clock, cx, top * .46, w * .8, top * .9, ink.Main, ink.Bold); for (int i = 0; i < n; i++) { bool now = (int)gone == i; var c = Ink.Mix(ink.A, ink.B, i / (double)n); var q = new Point(x0 + s * (i % cols + .5), top + s * (i / cols + .5)); if (now) Fx.Glow(dc, q.X, q.Y, s * (.6 + .3 * Fx.Breath(t, 1.6)), c, .9); dc.DrawEllipse(i < gone ? ink.Rail : Fx.B(c), null, q, s * .36, s * .36); }
                }
                else if (how == "vag") { var g = Fx.Box(new Rect(2, 2, w - 4, h - 4), Math.Min(w, h) * .16); dc.DrawGeometry(ink.Rail, null, g); Fx.Water(dc, g, new Rect(2, 2, w - 4, h - 4), share, t, ink.A, ink.B); Pen2.Text(dc, word, cx, body * .26, w * .8, body * .16, Fx.B(Colors.White, .85), ink.Bold, 17); Pen2.Text(dc, clock, cx, body * .62, w * .8, body * .52, Brushes.White, ink.Bold); }
                else { double k = Fx.Flicker(t); Pen2.Text(dc, word, cx, body * .16, w * .8, body * .16, ink.Soft, ink.Bold, 17); Fx.Neon(dc, clock, cx, body * .54, w * .9, body * .6, ink.A, ink.Bold, k); double x0 = w * .14, x1 = w * .86, y = body * .94; dc.DrawLine(Pen2.Round(ink.Rail, 4), new Point(x0, y), new Point(x1, y)); if (share > .01) { dc.DrawLine(Pen2.Round(Fx.B(ink.B, .22), 12), new Point(x0, y), new Point(x0 + (x1 - x0) * share, y + .01)); dc.DrawLine(Pen2.Round(Fx.B(Fx.Lighter(ink.B, .5)), 4), new Point(x0, y), new Point(x0 + (x1 - x0) * share, y + .01)); } }
                double by = h / 2 + r * .72, bs = Math.Max(4, r * .11), a1 = cx - r * .2, a2 = cx + r * .2; var on = how == "vag" ? Brushes.White : ink.Main;
                if (p.Running) { dc.DrawRectangle(on, null, new Rect(a1 - bs * .7, by - bs, bs * .5, bs * 2)); dc.DrawRectangle(on, null, new Rect(a1 + bs * .2, by - bs, bs * .5, bs * 2)); } else dc.DrawGeometry(on, null, Triangle(a1 - bs * .6, by, bs));
                dc.DrawGeometry(ink.Soft, null, Triangle(a2 - bs * .7, by, bs * .85)); dc.DrawRectangle(ink.Soft, null, new Rect(a2 + bs * .6, by - bs * .85, bs * .28, bs * 1.7));
            };
        }

        Action<DrawingContext, double, double, Face> NudgePaint(BlockPlace b, string how)
        {
            return (dc, w, h, f) =>
            {
                var ink = Ink.Of(b); double every = Int(b, "min", 60), t = Time_; bool waits = !still && Widgets.Get(b, "quand") == "jeu" && liveGame == null; DateTime from; double gone = still || editing ? every * .35 : !waits && reminded.TryGetValue(b.Id, out from) ? (DateTime.Now - from).TotalMinutes : 0, share = Math.Max(0, Math.Min(1, 1 - gone / every)); string left = waits ? "seulement en partie" : "dans " + Span2(Math.Max(1, Math.Ceiling(every - gone)));
                if (how == "vag") { var g = Fx.Box(new Rect(1, 1, w - 2, h - 2), Math.Min(w, h) * .18); dc.DrawGeometry(ink.Rail, null, g); Fx.Water(dc, g, new Rect(1, 1, w - 2, h - 2), share, t, ink.A, ink.B); Pen2.Text(dc, NudgeText(b), w / 2, h * .4, w * .88, h * .34, Brushes.White, ink.Bold, 30); Snug(dc, left, w / 2, h * .7, w * .9, Math.Max(9, Math.Min(16, h * .13)), Fx.B(Colors.White, .85), ink.Bold, TextAlignment.Center); return; }
                bool side = w > h * 1.35; double s = side ? Math.Min(h * .92, w * .4) : Math.Min(w * .8, h * .62), cx = side ? s * .52 : w / 2, cy = side ? h / 2 : s * .52;
                if (how == "ann") { double r = s / 2 - 3, th = r * .16; Pen2.Gauge(dc, cx, cy, r - th, th, 0, 360, share, ink.Line(new Rect(cx - r, cy - r, r * 2, r * 2)), ink.A, ink.Rail); var p = Pen2.At(cx, cy, r - th, 360 * share); Fx.Glow(dc, p.X, p.Y, th * (1.6 + .6 * Fx.Breath(t, 1.8)), Colors.White, .8); Pen2.Text(dc, Span2(Math.Max(1, Math.Ceiling(every - gone))), cx, cy, r * 1.2, r * .5, ink.Main, ink.Bold); }
                else
                {
                    double r = s * .34; var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new Point(cx, cy - s * .47), true, true); c.BezierTo(new Point(cx + r * .3, cy - s * .18), new Point(cx + r, cy - r * .1), new Point(cx + r, cy + s * .12), true, true); c.ArcTo(new Point(cx - r, cy + s * .12), new Size(r, r), 0, true, SweepDirection.Clockwise, true, true); c.BezierTo(new Point(cx - r, cy - r * .1), new Point(cx - r * .3, cy - s * .18), new Point(cx, cy - s * .47), true, true); } g.Freeze();
                    Fx.Glow(dc, cx, cy, s * .56, ink.A, .3); dc.DrawGeometry(ink.Rail, null, g); Fx.Water(dc, g, g.Bounds, share, t, ink.A, ink.B); dc.DrawGeometry(null, new Pen(Fx.B(Fx.Lighter(ink.A, .4), .8), Math.Max(1.4, s * .02)), g); dc.DrawEllipse(Fx.B(Colors.White, .4), null, new Point(cx - r * .45, cy + s * .05), r * .13, r * .26);
                }
                if (side) { double x = cx + s * .56, fs = Pen2.Text(dc, NudgeText(b), x, h * .38, w - x - 4, h * .34, ink.Main, ink.Bold, 26, TextAlignment.Left); Snug(dc, left, x, h * .66, w - x - 4, Math.Max(9, fs * .74), ink.Soft, ink.Face, TextAlignment.Left); } else { double y0 = s * 1.04, lh = h - y0, fs = Pen2.Text(dc, NudgeText(b), w / 2, y0 + lh * .36, w * .94, lh * .42, ink.Main, ink.Bold, 22); Snug(dc, left, w / 2, y0 + lh * .76, w * .94, Math.Max(9, fs * .76), ink.Soft, ink.Face, TextAlignment.Center); }
            };
        }

        // ---------------------------------------------------------------- habitude, score, gâteau

        Action<DrawingContext, double, double, Face> HabitPaint(BlockPlace b, string how)
        {
            return (dc, w, h, f) =>
            {
                var ink = Ink.Of(b); var days = HabitDays(Widgets.Get(b, "js")); var mon = DateTime.Today.AddDays(-(((int)DateTime.Today.DayOfWeek + 6) % 7)); int run = Streak(days, DateTime.Today); double t = Time_, head = Math.Max(16, Math.Min(h * .3, 30)), cw = w / 7, all = h - head - 14, body = how == "esc" ? all : Math.Min(all, cw * 1.9); string nm = Widgets.Get(b, "nom");
                Snug(dc, nm.Length > 0 ? nm : "Mon habitude", 2, head * .45, w * .56, Math.Min(16, head * .62), ink.Main, ink.Bold, TextAlignment.Left); Snug(dc, run > 0 ? run + (run > 1 ? " jours d'affilée" : " jour") : "à commencer", w - 2, head * .45, w * .4, Math.Min(13, head * .5), run > 0 ? Fx.B(how == "fla" ? Color.FromRgb(0xFF, 0x9A, 0x3D) : ink.A) : ink.Faint, ink.Bold, TextAlignment.Right); int chain = 0;
                for (int i = 0; i < 7; i++)
                {
                    var d = mon.AddDays(i); bool on = days.Contains(d), today = d == DateTime.Today; double x = cw * (i + .5), s = Math.Min(cw * .78, body), up = head + (all - body) / 2, y = up + body / 2; chain = on ? chain + 1 : 0;
                    if (how == "fla") { double yb = up + body * .94; if (on) Fx.Flame(dc, x, yb, Math.Min(cw * .95, body * .86), t, i, Color.FromRgb(0xFF, 0x5A, 0x1F), Color.FromRgb(0xFF, 0xD0, 0x4A)); else dc.DrawEllipse(ink.Rail, today ? new Pen(Fx.B(Color.FromRgb(0xFF, 0x9A, 0x3D), .4 + .6 * Fx.Breath(t, 2)), 1.6) : null, new Point(x, yb - s * .2), s * .2, s * .2); }
                    else if (how == "esc") { double bh = Math.Max(6, body * (.14 + .86 * (on ? chain : 0) / 7.0)); var r = new Rect(x - cw * .38, head + body - bh, cw * .76, bh); var c = Ink.Mix(ink.A, Fx.Spin(ink.B, 40), i / 6.0); dc.DrawRoundedRectangle(on ? new LinearGradientBrush(Fx.Lighter(c, .2), Ink.Fade(c, .55), 90) : ink.Rail, today ? new Pen(Fx.B(ink.A, .4 + .6 * Fx.Breath(t, 2)), 1.6) : null, r, Math.Min(7, bh / 2), Math.Min(7, bh / 2)); if (on) Fx.Shine(dc, Fx.Box(r, 7), r, t - i * .25, .35, 4); }
                    else { var c = Ink.Mix(ink.A, Fx.Spin(ink.B, 60), i / 6.0); double r = Math.Min(cw, body) * .34, p = on ? Fx.Flicker(t, i) : 0; if (on) foreach (var q in new[] { 10.0, 5 }) dc.DrawEllipse(null, new Pen(Fx.B(c, .18 * p), q), new Point(x, y), r, r); dc.DrawEllipse(null, new Pen(on ? Fx.B(Fx.Lighter(c, .55), p) : today ? ink.Faint : ink.Rail, 2.2), new Point(x, y), r, r); if (on) { var pen = Pen2.Round(Fx.B(Fx.Lighter(c, .7), p), 2.2); dc.DrawLine(pen, new Point(x - r * .4, y), new Point(x - r * .08, y + r * .34)); dc.DrawLine(pen, new Point(x - r * .08, y + r * .34), new Point(x + r * .42, y - r * .3)); } }
                    Snug(dc, "LMMJVSD"[i].ToString(), x, up + body + 8, cw, Math.Max(8, Math.Min(13, cw * .3)), today ? ink.Main : ink.Faint, ink.Bold, TextAlignment.Center);
                }
            };
        }

        Action<DrawingContext, double, double, Face> ScorePaint(BlockPlace b, string how)
        {
            return (dc, w, h, f) =>
            {
                var ink = Ink.Of(b); var l = ScoreOf(Widgets.Get(b, "eq"), Widgets.Get(b, "pts")); string title = Widgets.Get(b, "nom"); double t = Time_, top = title.Length > 0 ? Head5(dc, ink, title, w, h) : 0, cw = w / l.Count, hh = h - top, fs = Math.Max(9, Math.Min(18, Math.Min(hh * .16, cw * .17))); int max = l.Max(x => x.Value), min = Math.Min(0, l.Min(x => x.Value)); bool tie = l.Count(x => x.Value == max) > 1;
                for (int i = 0; i < l.Count; i++)
                {
                    double cx = cw * (i + .5); bool lead = !tie && l[i].Value == max; var c = Ink.Mix(ink.A, Fx.Spin(ink.B, 70), l.Count < 2 ? 0 : i / (l.Count - 1.0));
                    if (how == "col")
                    {
                        double full = hh - fs * 3.6, v = full * Math.Max(.05, (l[i].Value - min) / (double)Math.Max(1, max - min)), y0 = top + fs * 1.9; var r = new Rect(cx - cw * .34, y0 + full - v, cw * .68, v); dc.DrawRoundedRectangle(ink.Rail, null, new Rect(r.X, y0, r.Width, full), 9, 9); dc.DrawRoundedRectangle(new LinearGradientBrush(Fx.Lighter(c, .2), Fx.Darker(c, .25), 90), null, r, Math.Min(9, v / 2), Math.Min(9, v / 2)); Fx.Shine(dc, Fx.Box(r, 9), r, t - i * .5, .3, 5);
                        Pen2.Text(dc, l[i].Value.ToString(), cx, r.Y - fs * .95, cw * .7, fs * 2, lead ? Fx.B(c) : ink.Main, ink.Bold, 34);
                    }
                    else { double cy = top + (hh - fs * 1.8) / 2, z = hh - fs * 2; if (how == "neon") Fx.Neon(dc, l[i].Value.ToString(), cx, cy, cw * .8, z, c, ink.Bold, lead ? Fx.Flicker(t, i) : .62); else Fx.Flaps(dc, Math.Abs(l[i].Value).ToString("00"), cx, cy, cw * .86, z * .92, ink.Bold, Brushes.White, t + i * 4); if (l[i].Value < 0 && how != "neon") Snug(dc, "−", cx - cw * .46, cy, 20, fs * 1.6, ink.Main, ink.Bold, TextAlignment.Left); }
                    Snug(dc, (lead ? "★ " : "") + l[i].Key, cx, h - fs * .8, cw * .96, fs, lead ? ink.Main : ink.Soft, ink.Bold, TextAlignment.Center);
                }
            };
        }

        Action<DrawingContext, double, double, Face> CakePaint(Widget wd)
        {
            return (dc, w, h, f) =>
            {
                var b = wd.Place; var ink = Ink.Of(b); var l = wd.Items(); double t = Time_; if (l.Count == 0) { Pen2.Text(dc, wd.Empty, w / 2, h / 2, w * .94, h * .3, ink.Faint, ink.Face, 14); return; }
                var it = l[0]; bool side = w > h * 1.3; double s = side ? Math.Min(h, w * .48) : Math.Min(w, h * .66), cx = side ? s * .5 : w / 2, yb = (side ? h / 2 + s * .42 : s * .94), cw = s * .74; var cream = Color.FromRgb(0xFF, 0xF3, 0xE3);
                dc.DrawEllipse(ink.Rail, null, new Point(cx, yb), cw * .64, s * .05); var low = new Rect(cx - cw / 2, yb - s * .27, cw, s * .27); var top = new Rect(cx - cw * .36, low.Y - s * .19, cw * .72, s * .2);
                foreach (var r in new[] { low, top }) { dc.DrawRoundedRectangle(new LinearGradientBrush(ink.A, Fx.Darker(ink.A, .35), 90), null, r, s * .03, s * .03); var p = new List<Point>(); for (int i = 0; i <= 12; i++) p.Add(new Point(r.X + r.Width * i / 12, r.Y + s * (i % 2 == 0 ? .04 : .085))); dc.PushClip(Fx.Box(r, s * .03)); dc.DrawGeometry(Fx.B(cream), null, Pen2.Smooth(p, r.Y - 1)); dc.Pop(); }
                for (int i = 0; i < 5; i++) { double x = cx + (i - 2) * cw * .14; dc.DrawRoundedRectangle(Fx.B(i % 2 == 0 ? Fx.Lighter(ink.B, .3) : Colors.White), null, new Rect(x - s * .014, top.Y - s * .12, s * .028, s * .13), 2, 2); Fx.Flame(dc, x, top.Y - s * .125, s * .1, t, i, Color.FromRgb(0xFF, 0x8A, 0x2E), Color.FromRgb(0xFF, 0xE0, 0x7A)); }
                if (it.Share >= .999) Fx.Sparks(dc, w, h, t, 24, ink.A, Color.FromRgb(0xFF, 0xD0, 0x4A), true); double x0 = side ? s * 1.02 : w / 2, tw = side ? w - x0 - 4 : w * .94; var al = side ? TextAlignment.Left : TextAlignment.Center; double y = side ? h * .34 : s + (h - s) * .3, lh = side ? h * .26 : (h - s) * .42;
                double fs = Pen2.Text(dc, it.Name + (it.Sub.Length > 0 ? ", " + it.Sub : ""), x0, y, tw, lh, ink.Main, ink.Bold, 28, al); Snug(dc, it.Value, x0, y + lh * .9, tw, Math.Max(9, fs * .78), Fx.B(Fx.Lighter(ink.A, .25)), ink.Bold, al); if (side && l.Count > 1) Snug(dc, "puis " + l[1].Name + ", " + l[1].Value, x0, y + lh * 1.7, tw, Math.Max(9, Math.Min(14, fs * .6)), ink.Faint, ink.Face, al);
            };
        }

        // ---------------------------------------------------------------- jeu et infos

        Action<DrawingContext, double, double, Face> WeekPaint(Widget wd, string how)
        {
            return (dc, w, h, f) =>
            {
                var ink = Ink.Of(wd.Place); var l = wd.Items(); double t = Time_; if (how == "cer" || how == "tube") { if (how == "cer" && l.Count > 7) l = l.Skip(l.Count - 7).ToList(); if (how == "tube") l = Enumerable.Reverse(l).ToList(); DrawItems(dc, w, h, how, ink, wd.Title, l, "", t, new List<KeyValuePair<Rect, LookItem>>()); return; }
                double max = Math.Max(60, l.Max(x => x.Share)); string sum = Span2(l.Sum(x => x.Share)); int n = l.Count;
                if (how == "rad")
                {
                    int m = Math.Min(7, n); l = l.Skip(n - m).ToList(); double cx = w / 2, cy = h / 2, r = Math.Min(w, h) / 2 * .8; for (int k = 1; k <= 3; k++) dc.DrawGeometry(null, new Pen(ink.Rail, 1.2), Fx.Poly(Enumerable.Range(0, m).Select(i => Pen2.At(cx, cy, r * k / 3, i * 360.0 / m))));
                    var g = Fx.Poly(Enumerable.Range(0, m).Select(i => Pen2.At(cx, cy, r * (.08 + .92 * l[i].Share / max) * (1 + .015 * Math.Sin(t * 2 + i)), i * 360.0 / m))); dc.DrawGeometry(new RadialGradientBrush(Ink.Fade(ink.A, .2), Ink.Fade(ink.B, .55)), Pen2.Round(Fx.B(ink.A), 2.2), g); double an = t * 40 % 360; dc.DrawLine(Pen2.Round(new LinearGradientBrush(Ink.Fade(ink.A, 0), Ink.Fade(Fx.Lighter(ink.A, .5), .8), 0) { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(cx, cy), EndPoint = Pen2.At(cx, cy, r, an) }, 1.6), new Point(cx, cy), Pen2.At(cx, cy, r, an));
                    for (int i = 0; i < m; i++) { var p = Pen2.At(cx, cy, r * 1.13, i * 360.0 / m); Snug(dc, l[i].Name, p.X, p.Y, 46, Math.Max(8, Math.Min(13, r * .15)), i == m - 1 ? ink.Main : ink.Soft, ink.Bold, TextAlignment.Center); } Pen2.Text(dc, sum, cx, cy, r * .9, r * .28, ink.Main, ink.Bold, 30);
                    return;
                }
                double top = Math.Max(18, Math.Min(h * .24, 40)), y0 = h - 16; Pen2.Text(dc, sum, 2, top * .46, w * .45, top * .9, ink.Main, ink.Bold, 30, TextAlignment.Left); Snug(dc, "joué en " + n + " jours", w - 2, top * .5, w * .5, Math.Max(9, Math.Min(14, top * .4)), ink.Soft, ink.Face, TextAlignment.Right);
                var pts = Enumerable.Range(0, n).Select(i => new Point(w * (i + .5) / n, y0 - 6 - (y0 - top - 14) * l[i].Share / max)).ToList(); GlowLine(dc, pts, y0, ink.A, ink.B, t); for (int i = 0; i < n; i++) { if (n > 10 && (n - 1 - i) % 5 != 0) continue; Snug(dc, l[i].Name, pts[i].X, h - 6, n > 10 ? 40 : w / n, Math.Max(8, Math.Min(12, h * .08)), i == n - 1 ? ink.Main : ink.Faint, ink.Bold, TextAlignment.Center); }
            };
        }

        /// <summary>Une courbe lumineuse qui se remplit, avec un point de lumière qui la parcourt.</summary>
        static void GlowLine(DrawingContext dc, List<Point> p, double floor, Color a, Color b, double t)
        {
            if (p.Count < 2) return;
            dc.DrawGeometry(new LinearGradientBrush(Ink.Fade(a, .45), Ink.Fade(a, 0), 90), null, Pen2.Smooth(p, floor)); var line = Pen2.Smooth(p, double.NaN); foreach (var q in new[] { new[] { 11.0, .1 }, new[] { 6, .2 } }) dc.DrawGeometry(null, Pen2.Round(Fx.B(a, q[1]), q[0]), line); dc.DrawGeometry(null, Pen2.Round(new LinearGradientBrush(a, b, 0), 2.6), line);
            double k = Fx.Wrap(t / 4) * (p.Count - 1), u = k - (int)k; int i = (int)k; double s = u * u * u * (u * (u * 6 - 15) + 10); var at = new Point(p[i].X + (p[i + 1].X - p[i].X) * u, p[i].Y + (p[i + 1].Y - p[i].Y) * s); Fx.Glow(dc, at.X, at.Y, 14, Fx.Lighter(b, .4), .9); dc.DrawEllipse(Brushes.White, null, at, 2.8, 2.8);
        }

        Action<DrawingContext, double, double, Face> LastPaint(Widget wd, string how)
        {
            return (dc, w, h, f) =>
            {
                var ink = Ink.Of(wd.Place); var l = wd.Items(); double t = Time_; if (l.Count == 0) { Pen2.Text(dc, wd.Empty, w / 2, h / 2, w * .9, h * .4, ink.Faint, ink.Face, 16); return; } var it = l[0];
                if (how != "aff") { DrawSay(dc, w, h * .8, how, ink, it.Name, "", t, null); Snug(dc, it.When + "  ·  " + it.Value + "  ·  " + it.Sub, w / 2, h * .9, w * .97, Math.Max(9, Math.Min(15, h * .13)), ink.Soft, ink.Bold, TextAlignment.Center); return; }
                var box = new Rect(0, 0, w, h); var g = Fx.Box(box, 14); dc.DrawGeometry(Flowing(Fx.Darker(ink.A, .25), Fx.Darker(ink.B, .3), t, w * 1.3), null, g); dc.PushClip(g); for (int i = 0; i < 5; i++) dc.DrawEllipse(Fx.B(Colors.White, .05), null, new Point(w * (.75 + .1 * Math.Sin(t * .4 + i)), h * (.3 + .08 * Math.Cos(t * .3 + i * 2))), h * (.2 + i * .17), h * (.2 + i * .17)); Fx.Shine(dc, g, box, t, .2, 6); dc.Pop();
                double m = Math.Max(8, w * .045); Snug(dc, it.When, m, h * .17, w - 2 * m, Math.Max(9, Math.Min(14, h * .12)), Fx.B(Colors.White, .8), ink.Bold, TextAlignment.Left); Pen2.Text(dc, it.Name, m, h * .48, w - 2 * m, h * .42, Brushes.White, ink.Bold, 52, TextAlignment.Left); Snug(dc, it.Value + "  ·  " + it.Sub, m, h * .82, w - 2 * m, Math.Max(9, Math.Min(15, h * .13)), Fx.B(Colors.White, .92), ink.Bold, TextAlignment.Left);
            };
        }

        Action<DrawingContext, double, double, Face> PricePaint(Widget wd, string how)
        {
            return (dc, w, h, f) =>
            {
                var ink = Ink.Of(wd.Place); var l = wd.Items(); double t = Time_; if (l.Count == 0) { Pen2.Text(dc, wd.Empty, w / 2, h / 2, w * .94, h * .3, ink.Faint, ink.Face, 15); return; } var it = l[0]; var sub = it.Tint != null ? Fx.B(it.Tint.Value) : ink.Soft;
                if (how == "eti")
                {
                    dc.PushTransform(new RotateTransform(2.4 * Math.Sin(t * 1.4), w * .12, h * .5)); double nose = Math.Min(h * .34, w * .16); var g = Fx.Poly(new[] { new Point(4, h / 2), new Point(nose, h * .1), new Point(w - 6, h * .1), new Point(w - 6, h * .9), new Point(nose, h * .9) }); dc.DrawGeometry(new LinearGradientBrush(ink.A, Fx.Darker(ink.B, .2), 35), null, g); Fx.Shine(dc, g, g.Bounds, t, .28, 5); dc.DrawEllipse(Fx.B(Color.FromRgb(0x0C, 0x10, 0x18)), new Pen(Fx.B(Colors.White, .6), 1.6), new Point(nose * .82, h / 2), h * .055, h * .055);
                    double x = Math.Max(nose + w * .03, nose * .82 + h * .055 + 9), tw = w - x - 14; Snug(dc, it.Name, x, h * .25, tw, Math.Max(9, Math.Min(16, h * .12)), Fx.B(Colors.White, .88), ink.Bold, TextAlignment.Left); Pen2.Text(dc, it.Value, x, h * .52, tw, h * .4, Brushes.White, ink.Bold, 60, TextAlignment.Left); Snug(dc, it.Sub, x, h * .78, tw, Math.Max(9, Math.Min(14, h * .1)), Fx.B(Colors.White, .9), ink.Bold, TextAlignment.Left); dc.Pop();
                    return;
                }
                double head = Head5(dc, ink, it.Name, w, h); var s = wd.Series == null ? null : wd.Series(); bool curve = how == "aire" && s != null && s.Count > 1 && h > 80; double body = h - head, vh = curve ? body * .42 : body * .72; dc.PushTransform(new TranslateTransform(0, head)); if (how == "aire") Pen2.Text(dc, it.Value, 3, vh * .48, w * .54, vh, ink.Line(new Rect(0, 0, w, vh)), ink.Bold, 60, TextAlignment.Left); else DrawSay(dc, w, vh, how, ink, it.Value, "", t, null);
                if (curve) { Snug(dc, it.Sub, w - 3, vh * .5, w * .4, Math.Max(9, Math.Min(13, body * .1)), sub, ink.Bold, TextAlignment.Right); double lo = s.Min(), hi = Math.Max(s.Max(), lo + .01), y1 = body - 8; GlowLine(dc, s.Select((v, i) => new Point(5 + (w - 10) * i / (s.Count - 1.0), y1 - (body - vh - 16) * (v - lo) / (hi - lo))).ToList(), body, ink.A, ink.B, t); } else Snug(dc, it.Sub, w / 2, body * .88, w * .96, Math.Max(9, Math.Min(15, body * .15)), sub, ink.Bold, TextAlignment.Center); dc.Pop();
            };
        }

        Action<DrawingContext, double, double, Face> ChatPaint(Widget wd)
        {
            return (dc, w, h, f) =>
            {
                var ink = Ink.Of(wd.Place); var l = wd.Items(); double t = Time_, y = 4, fs = Math.Max(10, Math.Min(15, w * .05)); if (l.Count == 0) { double bw = 54; var r0 = new Rect(w / 2 - bw / 2, h * .34, bw, 26); dc.DrawRoundedRectangle(ink.Rail, null, r0, 13, 13); for (int i = 0; i < 3; i++) dc.DrawEllipse(ink.Soft, null, new Point(w / 2 + (i - 1) * 12, r0.Y + 13 - 4 * Math.Max(0, Math.Sin(t * 5 - i * .8))), 3, 3); Snug(dc, wd.Empty, w / 2, h * .34 + 44, w * .94, 12, ink.Faint, ink.Face, TextAlignment.Center); return; }
                for (int i = 0; i < l.Count && y < h - fs * 3; i++)
                {
                    var c = l[i].Tint ?? Look.Hsv((l[i].Name.Sum(ch => ch) * 47) % 360, .55, .9); double av = fs * 1.15, x = av * 2 + 10, tw = w - x - 10; var body = new FormattedText(l[i].Sub.Length > 0 ? l[i].Sub : l[i].Name, FrC, FlowDirection.LeftToRight, ink.Face, fs * .95, Brushes.White) { MaxTextWidth = Math.Max(20, tw - 20), MaxLineCount = 3, Trimming = TextTrimming.CharacterEllipsis }; double bh = body.Height + fs * 1.4 + 12, drift = i == 0 ? 1.6 * Math.Sin(t * 1.6) : 0;
                    dc.DrawEllipse(new LinearGradientBrush(Fx.Lighter(c, .25), Fx.Darker(c, .25), 60), null, new Point(av + 2, y + av + 2), av, av); Snug(dc, l[i].Name.Substring(0, Math.Min(1, l[i].Name.Length)).ToUpper(), av + 2, y + av + 2, av * 2, fs, Brushes.White, ink.Bold, TextAlignment.Center);
                    var r = new Rect(x, y + drift, Math.Min(tw, Math.Max(body.Width + 24, fs * 9)), bh); if (i == 0) Fx.Glow(dc, r.X + r.Width / 2, r.Y + bh / 2, r.Width * .5, ink.A, .18 + .16 * Fx.Breath(t, 2.6)); dc.DrawRoundedRectangle(new LinearGradientBrush(Ink.Fade(i == 0 ? ink.A : Color.FromRgb(0x3A, 0x42, 0x54), .92), Ink.Fade(i == 0 ? ink.B : Color.FromRgb(0x2A, 0x31, 0x40), .92), 30), null, r, 13, 13);
                    Snug(dc, l[i].Name, x + 11, r.Y + 6 + fs * .55, r.Width * .6, fs * .84, Fx.B(Colors.White, .82), ink.Bold, TextAlignment.Left); Snug(dc, l[i].When, r.Right - 10, r.Y + 6 + fs * .55, r.Width * .35, fs * .72, Fx.B(Colors.White, .6), ink.Face, TextAlignment.Right); dc.DrawText(body, new Point(x + 11, r.Y + 6 + fs * 1.2)); y += bh + 8;
                }
            };
        }

        Action<DrawingContext, double, double, Face> ServerPaint(Widget wd, string how)
        {
            return (dc, w, h, f) =>
            {
                var ink = Ink.Of(wd.Place); var l = wd.Items(); double t = Time_; if (l.Count == 0) { Pen2.Text(dc, wd.Empty, w / 2, h / 2, w * .92, h * .3, ink.Faint, ink.Face, 14); return; } var it = l[0]; var c = it.Tint ?? ink.A; bool on = it.Share > 0;
                if (how == "con") { DrawItems(dc, w, h, "con", ink, it.Name, new List<LookItem> { new LookItem { Name = "état", Value = it.Value, Tint = c }, new LookItem { Name = "joueurs", Value = it.Sub.Length > 0 ? it.Sub : "personne" } }, "", t, new List<KeyValuePair<Rect, LookItem>>()); return; }
                if (how == "neon") { Fx.Neon(dc, it.Name, w / 2, h * .36, w * .94, h * .5, c, ink.Bold, on ? Fx.Flicker(t) : .3, 60); Snug(dc, it.Value, w / 2, h * .72, w * .95, Math.Max(9, Math.Min(15, h * .14)), ink.Soft, ink.Bold, TextAlignment.Center); Snug(dc, it.Sub, w / 2, h * .9, w * .95, Math.Max(8, Math.Min(13, h * .12)), ink.Faint, ink.Face, TextAlignment.Center); return; }
                double r = Math.Min(h * .46, w * .2), cx = r + 4, cy = h / 2, a = t * 110 % 360; dc.DrawEllipse(new RadialGradientBrush(Ink.Fade(c, .28), Ink.Fade(c, .06)), new Pen(Fx.B(c, .7), 1.6), new Point(cx, cy), r, r); dc.DrawEllipse(null, new Pen(Fx.B(c, .3), 1), new Point(cx, cy), r * .55, r * .55);
                if (on) { for (int i = 0; i < 18; i++) dc.DrawGeometry(Fx.B(c, .34 * (1 - i / 18.0)), null, Fx.Poly(new[] { new Point(cx, cy), Pen2.At(cx, cy, r, a - i * 4), Pen2.At(cx, cy, r, a - (i + 1) * 4 - .5) })); int who = it.Sub.Length == 0 ? 0 : it.Sub.Split(',').Length; for (int i = 0; i < Math.Min(8, who); i++) { double pa = 40 + i * 137; var p = Pen2.At(cx, cy, r * (.35 + .5 * Fx.Dice(i)), pa); double old = ((a - pa) % 360 + 360) % 360 / 360; Fx.Glow(dc, p.X, p.Y, r * .2, c, 1 - old * .75); dc.DrawEllipse(Brushes.White, null, p, 2, 2); } }
                double x = cx + r + 10, tw = w - x - 3, fs = Pen2.Text(dc, it.Name, x, h * .28, tw, h * .34, ink.Main, ink.Bold, 24, TextAlignment.Left); Snug(dc, it.Value, x, h * .56, tw, Math.Max(9, Math.Min(14, fs * .7)), Fx.B(Fx.Lighter(c, .2)), ink.Bold, TextAlignment.Left); Snug(dc, it.Sub, x, h * .78, tw, Math.Max(9, Math.Min(13, fs * .62)), ink.Soft, ink.Face, TextAlignment.Left);
            };
        }
    }
}
