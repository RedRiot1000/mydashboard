using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyDashboard.RegieApp
{
    /// <summary>Nouvelles présentations : musique, onde, courbes, décors, météo, vocal.</summary>
    public partial class RegieBoard
    {
        // ---------------------------------------------------------------- musique

        static BitmapSource Tiny(ImageSource art, int side)
        {
            var bmp = art as BitmapSource;
            if (bmp == null || bmp.PixelWidth < 2) return null;
            try { var t = new TransformedBitmap(bmp, new ScaleTransform(side / (double)bmp.PixelWidth, side / (double)bmp.PixelHeight)); var c = new FormatConvertedBitmap(t, PixelFormats.Bgra32, null, 0); var w = new WriteableBitmap(c); w.Freeze(); return w; }
            catch { return null; }
        }

        /// <summary>Les deux couleurs qui ressortent le plus d'une pochette.</summary>
        static bool CoverTones(BitmapSource tiny, out Color a, out Color b)
        {
            a = b = Colors.White;
            if (tiny == null) return false;
            int n = tiny.PixelWidth, m = tiny.PixelHeight; var px = new byte[n * m * 4]; tiny.CopyPixels(px, n * 4, 0);
            double best = -1, second = -1, h0 = 0;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < px.Length; i += 4)
                {
                    var c = Color.FromRgb(px[i + 2], px[i + 1], px[i]); double h, s, v; Look.ToHsv(c, out h, out s, out v); double score = s * 1.4 + v * .5;
                    if (pass == 0) { if (score > best) { best = score; a = c; h0 = h; } }
                    else { double gap = Math.Abs(h - h0); gap = Math.Min(gap, 360 - gap); if (score + gap / 90 > second) { second = score + gap / 90; b = c; } }
                }
            foreach (int k in new[] { 0, 1 }) { double h, s, v; Look.ToHsv(k == 0 ? a : b, out h, out s, out v); var c = s < .12 ? Look.Hsv(h, s, .88) : Look.Hsv(h, Math.Max(.5, s), Math.Max(.82, v)); if (k == 0) a = c; else b = c; }
            return true;
        }

        Widget FaceMusic2(BlockPlace b)
        {
            string how = Allure(b), src = Widgets.Get(b, "src"), title = "", artist = "";
            bool showArtist = Widgets.Get(b, "art") != "0", showBar = Widgets.Get(b, "barre") != "0", showTime = Widgets.Get(b, "temps") != "0", playing = false, own = Widgets.Get(b, "lkacc").Length > 0, toned = false;
            long pos = 0, dur = 0; double run = 3.7, last = -1; ImageSource art = null; BitmapSource soft = null; Color toneA = Colors.White, toneB = Colors.White;
            Action<DrawingContext, Rect, double, double> cover = (dc, r, rad, turn) =>
            {
                var ink = Ink.Of(b); if (turn != 0) dc.PushTransform(new RotateTransform(turn, r.X + r.Width / 2, r.Y + r.Height / 2));
                dc.DrawRoundedRectangle(art == null ? (Brush)new LinearGradientBrush(toned ? toneA : ink.A, toned ? toneB : ink.B, 45) : new ImageBrush(art) { Stretch = Stretch.UniformToFill }, null, r, rad, rad); if (turn != 0) dc.Pop();
            };
            var face = new Face((dc, w, h, f) =>
            {
                double t = Time_; if (last >= 0 && playing) run += Math.Min(.5, Math.Max(0, t - last)); last = t;
                var ink = Ink.Of(b); if (!own && toned) { ink.A = toneA; ink.B = toneB; }
                Color barC; if (!Look.Pick(Widgets.Get(b, "cb"), Widgets.Get(b, "cbx"), out barC)) barC = ink.A;
                double ratio = dur > 0 ? Math.Max(0, Math.Min(1, pos / (double)dur)) : 0, beat = playing ? Sound01 : 0; bool side = w > h * 1.5; string who = showArtist ? artist : "", clock = dur > 0 && showTime ? MediaWatch.Clock(pos) + " / " + MediaWatch.Clock(dur) : "";
                // titre, artiste, barre et temps dans ce cadre
                Action<Rect, bool, bool> words = (r, left, white) =>
                {
                    var al = left ? TextAlignment.Left : TextAlignment.Center; double x = left ? r.X : r.X + r.Width / 2, tall = 1.25 + (who.Length > 0 ? 1.08 : 0) + (showBar && dur > 0 ? .98 : 0) + (clock.Length > 0 ? .75 : 0), fs = Math.Max(10, Math.Min(26, Math.Min(r.Height / tall, r.Width / 9))), y = r.Y + r.Height / 2 - fs * (tall / 2 - .62);
                    Snug(dc, title, x, y, r.Width, fs, white ? Brushes.White : ink.Main, ink.Bold, al); if (who.Length > 0) { y += fs * 1.08; Snug(dc, who, x, y, r.Width, fs * .76, white ? Fx.B(Colors.White, .78) : ink.Soft, ink.Face, al); }
                    if (dur <= 0) return; if (showBar) { y += fs * .98; double th = Math.Max(3, fs * .2); dc.DrawRoundedRectangle(white ? Fx.B(Colors.White, .22) : ink.Rail, null, new Rect(r.X, y - th / 2, r.Width, th), th / 2, th / 2); dc.DrawRoundedRectangle(new LinearGradientBrush(barC, Fx.Lighter(barC, .25), 0), null, new Rect(r.X, y - th / 2, Math.Max(th, r.Width * ratio), th), th / 2, th / 2); Fx.Glow(dc, r.X + r.Width * ratio, y, th * 2.6, Fx.Lighter(barC, .5), .8); }
                    if (clock.Length > 0 && y + fs * .7 < r.Bottom) Snug(dc, clock, x, y + fs * .72, r.Width, fs * .56, white ? Fx.B(Colors.White, .6) : ink.Faint, ink.Face, al);
                };
                var box = new Rect(0, 0, w, h); double cs = side ? h : Math.Min(w, h * .64);
                switch (how)
                {
                    case "flou":
                    {
                        var g = Fx.Box(box, Math.Min(20, h * .16)); dc.PushClip(g); double zoom = 1.25 + .08 * Math.Sin(run * .3); dc.PushTransform(new TranslateTransform(w * .05 * Math.Sin(run * .21), h * .05 * Math.Cos(run * .17))); double bs = Math.Max(w, h) * zoom; dc.DrawRectangle(soft != null ? (Brush)new ImageBrush(soft) { Stretch = Stretch.Fill } : new LinearGradientBrush(ink.A, ink.B, 40), null, new Rect((w - bs) / 2, (h - bs) / 2, bs, bs)); dc.Pop(); dc.DrawRectangle(Fx.B(Colors.Black, .42), null, box); dc.DrawRectangle(new LinearGradientBrush(Color.FromArgb(0x30, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 70), null, box); Fx.Shine(dc, g, box, t, .12, 7); dc.Pop(); dc.DrawGeometry(null, new Pen(Fx.B(Colors.White, .25), 1), g);
                        double m = Math.Min(w, h) * .09, s = side ? h - 2 * m : Math.Min(w - 2 * m, h * .58); var r = side ? new Rect(m, m, s, s) : new Rect((w - s) / 2, m, s, s); dc.DrawRoundedRectangle(Fx.B(Colors.Black, .3), null, new Rect(r.X - 2, r.Y + 3, s + 4, s + 3), s * .1, s * .1); cover(dc, r, s * .09, 0); words(side ? new Rect(r.Right + m * 1.4, m, Math.Max(10, w - r.Right - m * 2.8), s) : new Rect(m, r.Bottom + m * .4, w - 2 * m, Math.Max(10, h - r.Bottom - m)), side, true); break;
                    }
                    case "halo":
                    {
                        double s = cs * .62, cx = side ? h / 2 : w / 2, cy = cs / 2; for (int i = 0; i < 4; i++) { double a = run * (.5 + i * .13) + i * 1.6; Fx.Glow(dc, cx + Math.Cos(a) * s * .24, cy + Math.Sin(a) * s * .24, s * (.78 + .22 * beat), i % 2 == 0 ? ink.A : ink.B, .34 + .3 * beat); }
                        for (int i = 0; i < 2; i++) { double k = Fx.Wrap(run / 2.8 + i * .5); double z = s * (1 + .42 * k); dc.DrawRoundedRectangle(null, new Pen(Fx.B(Fx.Lighter(ink.A, .4), .5 * (1 - k)), 1.6), new Rect(cx - z / 2, cy - z / 2, z, z), z * .16, z * .16); }
                        s *= 1 + .035 * beat; cover(dc, new Rect(cx - s / 2, cy - s / 2, s, s), s * .16, 0); words(side ? new Rect(h + 6, 0, w - h - 12, h) : new Rect(8, cs, w - 16, h - cs), side, false); break;
                    }
                    case "anneau":
                    {
                        double r = cs / 2 * .86, cx = side ? h / 2 : w / 2, cy = cs / 2, rr = r * .7; var pic = new EllipseGeometry(new Point(cx, cy), rr, rr); Fx.Glow(dc, cx, cy, r * 1.15, ink.A, .25 + .3 * beat); for (int i = 0; i < 60; i++) { double k = i / 60.0, v = beat * (.3 + .7 * Math.Abs(Math.Sin(i * .7 + run * 5) * Math.Cos(i * .31 - run * 3))); bool on = k <= ratio; dc.DrawLine(Pen2.Round(on ? Fx.B(Ink.Mix(ink.A, ink.B, k)) : ink.Rail, Math.Max(1.6, r * .035)), Pen2.At(cx, cy, r * .8, i * 6), Pen2.At(cx, cy, r * (.88 + .2 * v), i * 6)); }
                        dc.PushClip(pic); cover(dc, new Rect(cx - rr, cy - rr, rr * 2, rr * 2), 0, run * 14 % 360); dc.Pop(); dc.DrawEllipse(null, new Pen(Fx.B(Colors.White, .5), 1.4), new Point(cx, cy), rr, rr); var p = Pen2.At(cx, cy, r * .84, ratio * 360); Fx.Glow(dc, p.X, p.Y, r * .16, Colors.White, .9); words(side ? new Rect(h + 6, 0, w - h - 12, h) : new Rect(8, cs, w - 16, h - cs), side, false); break;
                    }
                    case "cd":
                    {
                        double r = cs / 2 * .94, cx = side ? h / 2 : w / 2, cy = cs / 2; dc.PushTransform(new RotateTransform(run * 60 % 360, cx, cy)); dc.DrawEllipse(new RadialGradientBrush(Color.FromRgb(0xF2, 0xF5, 0xFA), Color.FromRgb(0xA8, 0xB2, 0xC4)), new Pen(Fx.B(Colors.White, .7), 1), new Point(cx, cy), r, r); for (int i = 0; i < 48; i++) { double k = Math.Pow(Math.Abs(Math.Sin(i * Math.PI / 24)), 3); dc.DrawGeometry(new SolidColorBrush(Ink.Fade(Look.Hsv(i * 15 % 360, .6, 1), .6 * k)), null, Fx.Poly(new[] { new Point(cx, cy), Pen2.At(cx, cy, r * .97, i * 7.5), Pen2.At(cx, cy, r * .97, i * 7.5 + 8) })); }
                        dc.PushClip(new EllipseGeometry(new Point(cx, cy), r * .52, r * .52)); cover(dc, new Rect(cx - r * .52, cy - r * .52, r * 1.04, r * 1.04), 0, 0); dc.Pop(); dc.DrawEllipse(Fx.B(Color.FromRgb(0xE8, 0xEC, 0xF3), .95), new Pen(Fx.B(Color.FromRgb(0x8A, 0x94, 0xA6)), 1), new Point(cx, cy), r * .15, r * .15); dc.DrawEllipse(Fx.B(Color.FromRgb(0x12, 0x15, 0x1D)), null, new Point(cx, cy), r * .06, r * .06); dc.Pop(); words(side ? new Rect(h + 6, 0, w - h - 12, h) : new Rect(8, cs, w - 16, h - cs), side, false); break;
                    }
                    case "cas":
                    {
                        double s = Math.Min(w / 1.58, h), cw = s * 1.56, ch = s * .98, x = (w - cw) / 2, y = (h - ch) / 2; var shell = new Rect(x, y, cw, ch); dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(0x34, 0x3A, 0x49), Color.FromRgb(0x15, 0x19, 0x23), 90), new Pen(Fx.B(Colors.White, .2), 1.2), shell, s * .06, s * .06); var lab = new Rect(x + cw * .06, y + ch * .07, cw * .88, ch * .64); dc.DrawRoundedRectangle(new LinearGradientBrush(ink.A, ink.B, 20), null, lab, s * .035, s * .035); dc.DrawRectangle(Fx.B(Color.FromRgb(0xFB, 0xF6, 0xEA)), null, new Rect(lab.X, lab.Y + lab.Height * .07, lab.Width, lab.Height * .36)); var dark = Fx.B(Color.FromRgb(0x20, 0x22, 0x2C)); Snug(dc, title, lab.X + lab.Width * .04, lab.Y + lab.Height * .18, lab.Width * .92, s * .085, dark, ink.Bold, TextAlignment.Left); Snug(dc, who, lab.X + lab.Width * .04, lab.Y + lab.Height * .34, lab.Width * .62, s * .06, Fx.B(Color.FromRgb(0x20, 0x22, 0x2C), .7), ink.Face, TextAlignment.Left); Snug(dc, clock, lab.Right - lab.Width * .04, lab.Y + lab.Height * .34, lab.Width * .32, s * .05, Fx.B(Color.FromRgb(0x20, 0x22, 0x2C), .6), ink.Face, TextAlignment.Right);
                        var win = new Rect(x + cw * .2, lab.Y + lab.Height * .5, cw * .6, lab.Height * .4); dc.DrawRoundedRectangle(Fx.B(Color.FromRgb(0x0E, 0x11, 0x19)), new Pen(Fx.B(Colors.White, .25), 1), win, win.Height / 2, win.Height / 2); dc.PushClip(Fx.Box(win, win.Height / 2)); for (int k = 0; k < 2; k++) { double cx = win.X + (k == 0 ? win.Height * .55 : win.Width - win.Height * .55), cy = win.Y + win.Height / 2, full = win.Height * (.46 + .62 * (k == 0 ? 1 - ratio : ratio)); dc.DrawEllipse(Fx.B(Color.FromRgb(0x4A, 0x36, 0x2C)), null, new Point(cx, cy), full, full); dc.DrawEllipse(Fx.B(Color.FromRgb(0xF1, 0xF3, 0xF8)), null, new Point(cx, cy), win.Height * .36, win.Height * .36); for (int i = 0; i < 6; i++) dc.DrawLine(Pen2.Round(Fx.B(Color.FromRgb(0x15, 0x19, 0x23)), Math.Max(1.4, win.Height * .08)), Pen2.At(cx, cy, win.Height * .2, i * 60 - run * 90), Pen2.At(cx, cy, win.Height * .3, i * 60 - run * 90)); } dc.Pop();
                        dc.DrawGeometry(Fx.B(Colors.White, .07), new Pen(Fx.B(Colors.White, .16), 1), Fx.Poly(new[] { new Point(x + cw * .2, shell.Bottom), new Point(x + cw * .24, y + ch * .78), new Point(x + cw * .76, y + ch * .78), new Point(x + cw * .8, shell.Bottom) })); foreach (double k in new[] { .34, .66 }) dc.DrawEllipse(Fx.B(Color.FromRgb(0x0A, 0x0C, 0x12)), null, new Point(x + cw * k, y + ch * .89), s * .03, s * .03); foreach (double k in new[] { .03, .97 }) foreach (double q in new[] { .05, .95 }) dc.DrawEllipse(Fx.B(Colors.White, .25), null, new Point(x + cw * k, y + ch * q), s * .012, s * .012); Fx.Shine(dc, Fx.Box(shell, s * .06), shell, t, .14, 6); break;
                    }
                    case "egal":
                    {
                        int n = Math.Max(10, Math.Min(48, (int)(w / 11))); double bw = w / n; for (int i = 0; i < n; i++) { double v = playing ? (.1 + .9 * beat) * (.25 + .75 * Math.Abs(Math.Sin(i * .63 + run * 4.1) * Math.Cos(i * .27 - run * 2.7) + .25 * Math.Sin(i * 1.7 + run * 7))) : .05, bh = Math.Max(3, (h - 4) * Math.Min(1, v)); var c = Ink.Mix(ink.A, ink.B, i / (double)n); dc.DrawRoundedRectangle(new LinearGradientBrush(Ink.Fade(c, .75), Ink.Fade(c, .12), 90), null, new Rect(i * bw + bw * .14, h - bh, bw * .72, bh), bw * .25, bw * .25); dc.DrawRoundedRectangle(Fx.B(Fx.Lighter(c, .5), .9), null, new Rect(i * bw + bw * .14, h - bh - 4, bw * .72, 2), 1, 1); }
                        dc.DrawRectangle(new LinearGradientBrush(Color.FromArgb(0x90, 8, 10, 18), Color.FromArgb(0x20, 8, 10, 18), 90), null, box); words(new Rect(w * .05, 0, w * .9, h * .86), true, true); break;
                    }
                    case "onde":
                    {
                        double m = h * .06, s = side ? Math.Min(h * .5, w * .2) : 0; if (s > 20) cover(dc, new Rect(m, m, s, s), s * .14, 0); double tx = s > 20 ? m * 2.2 + s : m, fs = Math.Max(10, Math.Min(24, Math.Min(h * .17, w / 11))); Snug(dc, title, tx, m + fs * .62, w - tx - m, fs, ink.Main, ink.Bold, TextAlignment.Left); Snug(dc, who, tx, m + fs * 1.72, w - tx - m - (clock.Length > 0 ? fs * 4.3 : 0), fs * .76, ink.Soft, ink.Face, TextAlignment.Left); Snug(dc, clock, w - m, m + fs * 1.72, fs * 5, fs * .62, ink.Faint, ink.Face, TextAlignment.Right);
                        double y0 = h * .6, half = h * .34; int n = Math.Max(16, (int)(w / 5)), seed = title.Sum(c => c) % 997; y0 = h - half * .62 - 4; for (int i = 0; i < n; i++) { double k = (i + .5) / n, v = .18 + .82 * Math.Abs(Math.Sin(i * .21 + seed) * Math.Cos(i * .083 + seed * 2)) * (.55 + .45 * Fx.Dice(i + seed)), near = playing ? Math.Max(0, 1 - Math.Abs(k - ratio) * 14) : 0; v = Math.Min(1.1, v + near * beat * .4); bool on = k <= ratio; dc.DrawLine(Pen2.Round(on ? Fx.B(Fx.Lighter(Ink.Mix(ink.A, ink.B, k), near * .6)) : ink.Rail, Math.Max(1.6, w / n * .52)), new Point(w * k, y0 - half * .62 * v), new Point(w * k, y0 + half * .5 * v)); } break;
                    }
                    case "radio":
                    {
                        dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(0x6B, 0x45, 0x2C), Color.FromRgb(0x3A, 0x23, 0x15), 90), new Pen(Fx.B(Color.FromRgb(0xE7, 0xC0, 0x8A), .6), 1.6), new Rect(1, 1, w - 2, h - 2), h * .12, h * .12); double m = h * .1; var dial = new Rect(m, m, w - 2 * m, h * .46); double warm = playing ? .85 + .15 * beat : .45; dc.DrawRoundedRectangle(new LinearGradientBrush(Ink.Mix(Color.FromRgb(0x40, 0x2E, 0x14), Color.FromRgb(0xFF, 0xE2, 0x9A), warm), Ink.Mix(Color.FromRgb(0x30, 0x20, 0x0C), Color.FromRgb(0xF0, 0xA8, 0x48), warm), 90), new Pen(Fx.B(Color.FromRgb(0x20, 0x13, 0x0A)), 2), dial, h * .05, h * .05); var brown = Color.FromRgb(0x4A, 0x2A, 0x10); for (int i = 0; i <= 40; i++) { double x = dial.X + dial.Width * (.04 + .92 * i / 40); dc.DrawLine(new Pen(Fx.B(brown, .8), 1), new Point(x, dial.Bottom - dial.Height * (i % 5 == 0 ? .36 : .24)), new Point(x, dial.Bottom - dial.Height * .1)); } Snug(dc, title, w / 2, dial.Y + dial.Height * .24, dial.Width * .92, dial.Height * .28, Fx.B(brown), ink.Bold, TextAlignment.Center); Snug(dc, who, w / 2, dial.Y + dial.Height * .49, dial.Width * .9, dial.Height * .18, Fx.B(brown, .85), ink.Face, TextAlignment.Center); double nx = dial.X + dial.Width * (.04 + .92 * ratio); dc.DrawLine(Pen2.Round(Fx.B(Color.FromRgb(0xD8, 0x2A, 0x1E)), 2.2), new Point(nx, dial.Y + dial.Height * .56), new Point(nx, dial.Bottom - 2));
                        var mesh = new Rect(w * .22, dial.Bottom + m * .8, w * .56, h - dial.Bottom - m * 1.7); for (double y = mesh.Y; y < mesh.Bottom; y += Math.Max(4, h * .045)) dc.DrawLine(Pen2.Round(Fx.B(Color.FromRgb(0x1C, 0x10, 0x08), .85), Math.Max(2, h * .02)), new Point(mesh.X, y + beat * Math.Sin(y + run * 30) * 1.2), new Point(mesh.Right, y + beat * Math.Sin(y + run * 30) * 1.2)); foreach (int k in new[] { 0, 1 }) { double kr = Math.Min(h * .13, w * .07), kx = k == 0 ? w * .11 : w * .89, ky = mesh.Y + mesh.Height / 2; dc.DrawEllipse(new LinearGradientBrush(Color.FromRgb(0xF6, 0xDE, 0xB0), Color.FromRgb(0x9A, 0x6A, 0x32), 70), new Pen(Fx.B(Color.FromRgb(0x20, 0x13, 0x0A)), 1.5), new Point(kx, ky), kr, kr); double an = k == 0 ? -135 + 270 * ratio : run * 20; dc.DrawLine(Pen2.Round(Fx.B(brown), 2), Pen2.At(kx, ky, kr * .35, an), Pen2.At(kx, ky, kr * .85, an)); } break;
                    }
                    case "neon":
                    {
                        double p = playing ? Fx.Flicker(t) : .5; Fx.Glow(dc, w / 2, h * .42, Math.Min(w, h * 2) * .6, ink.A, .14 + .2 * beat); Fx.Neon(dc, title, w / 2, h * (who.Length > 0 ? .36 : .46), w * .94, h * .5, ink.A, ink.Bold, p, 70); if (who.Length > 0) Fx.Neon(dc, who, w / 2, h * .68, w * .84, h * .22, ink.B, ink.Face, p * .9, 34); if (showBar && dur > 0) { double x0 = w * .08, x1 = w * .92, y = h * .9, xe = x0 + (x1 - x0) * ratio; dc.DrawLine(Pen2.Round(ink.Rail, 4), new Point(x0, y), new Point(x1, y)); dc.DrawLine(Pen2.Round(Fx.B(barC, .25), 12), new Point(x0, y), new Point(xe, y + .01)); dc.DrawLine(Pen2.Round(Fx.B(Fx.Lighter(barC, .55)), 4), new Point(x0, y), new Point(xe, y + .01)); } break;
                    }
                    default:
                    {
                        // le titre défile comme sur un autoradio
                        dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromArgb(0xE8, 0x0A, 0x0D, 0x16), Color.FromArgb(0xE8, 0x16, 0x1B, 0x29), 90), new Pen(Fx.B(ink.A, .4), 1.2), new Rect(1, 1, w - 2, h - 2), 12, 12); dc.PushClip(Fx.Box(new Rect(6, 2, w - 12, h - 4), 8)); string s = title + (who.Length > 0 ? "   •   " + who : "") + "   •   "; double fs = Math.Max(12, h * .5); var ft = new FormattedText(s, FrC, FlowDirection.LeftToRight, ink.Bold, fs, Flowing(ink.A, ink.B, t, w)); double x = -(run * fs * .9 % Math.Max(1, ft.WidthIncludingTrailingWhitespace)); for (int guard = 0; x < w && guard < 12; guard++, x += ft.WidthIncludingTrailingWhitespace) dc.DrawText(ft, new Point(x, h * .42 - ft.Height / 2)); dc.Pop();
                        if (showBar && dur > 0) { dc.DrawRoundedRectangle(ink.Rail, null, new Rect(14, h * .82, w * .7 - 14, 4), 2, 2); dc.DrawRoundedRectangle(Fx.B(barC), null, new Rect(14, h * .82, Math.Max(4, (w * .7 - 14) * ratio), 4), 2, 2); } Snug(dc, clock, w - 14, h * .83, w * .26, Math.Max(8, Math.Min(13, h * .13)), ink.Soft, ink.Face, TextAlignment.Right); break;
                    }
                }
            }) { Cursor = Cursors.Hand, ToolTip = "Clic : pause ou lecture" };
            RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.HighQuality);
            face.MouseLeftButtonUp += (s, e) => { if (still || editing) return; e.Handled = true; try { MediaKey(VkPlay); } catch { } };
            Action<ImageSource> put = img => { if (ReferenceEquals(img, art)) return; art = img; soft = Tiny(img, 12); toned = CoverTones(soft, out toneA, out toneB); };
            var wd = new Widget { Place = b, View = face };
            wd.Tick = () =>
            {
                if (still) return;
                MediaWatch.Want(); var s = MediaWatch.Pick(MediaWatch.Latest(), src); playing = s != null && s.Playing; put(s == null ? null : MediaWatch.Cover(s));
                title = s == null ? (src == "spotify" ? "Spotify ne joue rien" : "Rien ne joue") : s.Title ?? ""; artist = s == null ? "" : s.Artist ?? ""; pos = s == null ? 0 : s.PositionNow(DateTime.Now); dur = s == null ? 0 : s.DurMs; face.InvalidateVisual();
            };
            wd.Demo = () => { put(DemoCover()); title = "Stressed Out"; artist = "Twenty One Pilots"; pos = 83000; dur = 202000; playing = true; face.InvalidateVisual(); };
            Live(face);
            return wd;
        }

        // ---------------------------------------------------------------- onde du son

        void DrawWave2(DrawingContext dc, double w, double h, Ink ink, string how, Func<int, double> ago)
        {
            double t = Time_;
            if (how == "pts") { double s = Math.Max(6, Math.Min(15, Math.Sqrt(w * h / 170))); int cols = (int)(w / s), rows = Math.Max(3, (int)(h / s)); for (int i = 0; i < cols; i++) { int k = Math.Abs(i - cols / 2); double v = Math.Max(.06, ago(k * 2) * (1 - k / (double)cols * .5)); for (int j = 0; j < rows; j++) { double up = Math.Abs(j - (rows - 1) / 2.0) / (rows / 2.0); bool on = up <= v; dc.DrawEllipse(on ? Fx.B(Fx.Lighter(Ink.Mix(ink.A, ink.B, up), .2)) : ink.Rail, null, new Point((w - cols * s) / 2 + s * (i + .5), (h - rows * s) / 2 + s * (j + .5)), s * (on ? .4 : .16), s * (on ? .4 : .16)); } } return; }
            if (how == "mir") { double y = h * .62; int n = Math.Max(9, Math.Min(90, (int)(w / 8))); double bw = w / n; for (int i = 0; i < n; i++) { int k = Math.Abs(i - n / 2); double v = Math.Max(.02, ago(k) * (1 - k / (double)n * .5)), bh = v * y * .96; var c = Ink.Mix(ink.A, ink.B, k / (n / 2.0)); double x = i * bw + bw * .18; dc.DrawRoundedRectangle(new LinearGradientBrush(Fx.Lighter(c, .3), c, 90), null, new Rect(x, y - bh, bw * .64, bh), bw * .2, bw * .2); dc.DrawRoundedRectangle(new LinearGradientBrush(Ink.Fade(c, .42), Ink.Fade(c, 0), 90), null, new Rect(x, y + 2, bw * .64, bh * .55), bw * .2, bw * .2); } dc.DrawRectangle(new LinearGradientBrush(new GradientStopCollection { new GradientStop(Ink.Fade(ink.A, 0), 0), new GradientStop(Ink.Fade(Colors.White, .7), .5), new GradientStop(Ink.Fade(ink.A, 0), 1) }, 0), null, new Rect(0, y, w, 1.2)); return; }
            if (how == "mont") { for (int layer = 2; layer >= 0; layer--) { var p = new List<Point>(); for (int i = 0; i <= 26; i++) { double u = Math.Abs(i / 26.0 - .5) * 2; p.Add(new Point(w * i / 26.0, h - h * (.06 + ago((int)(u * 44) + layer * 9) * (1 - u * .4) * (1 - layer * .1) * (.6 + .4 * Math.Abs(Math.Sin(i * 1.3 + layer)))) * (1 + layer * .08) * .92)); } var c = Ink.Mix(ink.A, Fx.Spin(ink.B, 30), layer / 2.0); dc.DrawGeometry(new LinearGradientBrush(Ink.Fade(c, .85 - layer * .22), Ink.Fade(c, .1), 90), Pen2.Round(Fx.B(Fx.Lighter(c, .4), .8 - layer * .2), 1.6), Pen2.Smooth(p, h + 4)); } return; }
            if (how == "flam") { int n = Math.Max(5, Math.Min(26, (int)(w / 20))); for (int i = 0; i < n; i++) { int k = Math.Abs(i - n / 2); Fx.Flame(dc, w * (i + .5) / n, h - 1, Math.Max(6, h * .92 * Math.Max(.08, ago(k * 3)) * (1 - k / (double)n * .7)), t, i, ink.A, ink.B); } return; }
            double cx = w / 2, cy = h / 2, r = Math.Min(w, h) / 2 * .62; for (int layer = 0; layer < 3; layer++) { var p = new List<Point>(); int n = 72; for (int i = 0; i < n; i++) { int k = i < n / 2 ? i : n - i; double v = ago(k + layer * 4); p.Add(Pen2.At(cx, cy, r * (1 + .56 * v * Math.Abs(Math.Sin(k * .5 + layer)) + .03 * Math.Sin(i * .5 + t * 2 + layer)), i * 360.0 / n)); } var c = Ink.Mix(ink.A, ink.B, layer / 2.0); dc.DrawGeometry(layer == 0 ? Fx.B(c, .1) : null, Pen2.Round(Fx.B(Fx.Lighter(c, .2), .95 - layer * .28), 3 - layer * .7), Fx.Poly(p)); } Fx.Glow(dc, cx, cy, r * .9, ink.A, .12 + .6 * ago(0));
        }

        // ---------------------------------------------------------------- courbe du ping ou de la température

        void DrawCurve2(DrawingContext dc, double w, double h, Ink ink, string how, List<Point> p, Color c, double top)
        {
            double t = Time_;
            if (how == "bar") { int n = Math.Max(8, Math.Min(p.Count, (int)(w / 7))); double bw = w / n; for (int i = 0; i < n; i++) { double y = p[Math.Min(p.Count - 1, i * p.Count / n)].Y, wave = Math.Max(0, 1 - Math.Abs(Fx.Wrap(t / 4) * (n + 8) - 4 - i) / 4); var k = Ink.Mix(c, Fx.Lighter(c, .5), wave); dc.DrawRoundedRectangle(new LinearGradientBrush(k, Ink.Fade(c, .25), 90), null, new Rect(i * bw + bw * .16, y, bw * .68, Math.Max(2, h - y)), bw * .28, bw * .28); } return; }
            if (how == "mont") { for (int k = 2; k >= 0; k--) { double lift = k * (h - top) * .13; dc.DrawGeometry(new LinearGradientBrush(Ink.Fade(Ink.Mix(c, ink.B, k / 2.5), .75 - k * .2), Ink.Fade(c, .04), 90), Pen2.Round(Fx.B(Fx.Lighter(c, .35), .9 - k * .3), 1.6), Pen2.Smooth(p.Select((q, i) => new Point(q.X, Math.Max(top * .9, q.Y - lift - k * 3 * Math.Sin(t * .9 + i * .5 + k)))).ToList(), h + 2)); } return; }
            if (how == "pouls") { double run = Fx.Wrap(t / 4.5); int n = p.Count - 1; for (int i = 1; i <= n; i++) { double age = Fx.Wrap(run - i / (double)n), k = .22 + .78 * Math.Pow(1 - age, 2.2); dc.DrawLine(Pen2.Round(Fx.B(c, .16 * k), 8), p[i - 1], p[i]); dc.DrawLine(Pen2.Round(Fx.B(Fx.Lighter(c, .35 * k), k), 2.2), p[i - 1], p[i]); } var q = p[Math.Min(n, (int)(run * n))]; Fx.Glow(dc, q.X, q.Y, 15, c, .9); dc.DrawEllipse(Brushes.White, null, q, 3, 3); return; }
            double fl = Fx.Flicker(t); var g = Pen2.Smooth(p, double.NaN); foreach (var z in new[] { new[] { 16, .07 }, new[] { 9, .14 }, new[] { 5, .3 } }) dc.DrawGeometry(null, Pen2.Round(Fx.B(c, z[1] * fl), z[0]), g); dc.DrawGeometry(null, Pen2.Round(Fx.B(Fx.Lighter(c, .75), fl), 2.2), g); dc.PushOpacity(.25); dc.PushTransform(new ScaleTransform(1, -.35, 0, h * .99)); dc.DrawGeometry(null, Pen2.Round(Fx.B(c), 4), g); dc.Pop(); dc.Pop();
        }

        // ---------------------------------------------------------------- anneaux du PC

        bool DrawRings2(DrawingContext dc, double w, double h, Ink ink, string how, double[] v, string[] names, int n)
        {
            double t = Time_, hue, sat, val; Look.ToHsv(ink.A, out hue, out sat, out val); sat = Math.Max(.55, sat); val = Math.Max(.85, val); Func<int, Color> tone = i => Look.Hsv((hue + i * 48) % 360, sat, val); Func<int, string> pct = i => v[i] < 0 ? "…" : Math.Round(v[i]) + " %"; Func<int, double> part = i => Math.Max(0, Math.Min(1, v[i] / 100));
            if (how == "tube") { double rh = h / n, fs = Math.Max(9, Math.Min(16, rh * .3)); for (int i = 0; i < n; i++) { var c = tone(i); double y = rh * i + rh * .3, yb = rh * i + rh * .72, th = Math.Max(4, Math.Min(12, rh * .17)), x0 = th + 2, x1 = w - th - 2, xe = x0 + (x1 - x0) * part(i), p = Fx.Flicker(t, i); Snug(dc, names[i], 4, y, w * .66, fs, ink.Main, ink.Bold, TextAlignment.Left); Snug(dc, pct(i), w - 4, y, w * .3, fs, Fx.B(Fx.Lighter(c, .4)), ink.Bold, TextAlignment.Right); dc.DrawLine(Pen2.Round(ink.Rail, th), new Point(x0, yb), new Point(x1, yb)); if (part(i) < .01) continue; foreach (var q in new[] { new[] { 3.2, .1 }, new[] { 1.9, .2 }, new[] { 1, .95 } }) dc.DrawLine(Pen2.Round(Fx.B(c, q[1] * p), th * q[0]), new Point(x0, yb), new Point(xe, yb + .01)); dc.DrawLine(Pen2.Round(Fx.B(Colors.White, .85 * p), th * .32), new Point(x0, yb), new Point(xe, yb + .01)); } return true; }
            if (how == "orbe") { int cols = Enumerable.Range(1, n).OrderByDescending(c => Math.Min(w / c * .33, h / Math.Ceiling(n / (double)c) * .3)).First(), rows = (n + cols - 1) / cols; double cw = w / cols, ch = h / rows; for (int i = 0; i < n; i++) { int rest = i / cols == rows - 1 ? n - cols * (rows - 1) : cols; double cx = w / 2 + cw * (i % cols - (rest - 1) / 2.0), cy = ch * (i / cols + .46), r = Math.Min(cw * .33, ch * .3); DrawOrb(dc, cx, cy, r, tone(i), Fx.Spin(tone(i), 30), part(i), t + i * 3); Pen2.Text(dc, pct(i), cx, cy, r * 1.5, r * .62, Brushes.White, ink.Bold); Snug(dc, names[i], cx, cy + r * 1.62, cw * .98, Math.Max(8, Math.Min(13, r * .36)), ink.Soft, ink.Bold, TextAlignment.Center); } return true; }
            if (how == "rad") { string[] nm = { "Proc.", "Graph.", "Mém.", "VRAM" }; int m = 4; double cx = w / 2, cy = h / 2, r = Math.Min(w / 2 * .8, h / 2 * .8); for (int k = 1; k <= 4; k++) dc.DrawGeometry(null, new Pen(ink.Rail, 1.1), Fx.Poly(Enumerable.Range(0, m).Select(i => Pen2.At(cx, cy, r * k / 4, i * 90)))); for (int i = 0; i < m; i++) dc.DrawLine(new Pen(ink.Rail, 1.1), new Point(cx, cy), Pen2.At(cx, cy, r, i * 90)); var pts = Enumerable.Range(0, m).Select(i => Pen2.At(cx, cy, r * Math.Max(.06, part(i)) * (1 + .02 * Math.Sin(t * 2.4 + i)), i * 90)).ToList(); dc.DrawGeometry(new RadialGradientBrush(Ink.Fade(ink.A, .25), Ink.Fade(ink.B, .6)), Pen2.Round(Fx.B(ink.A), 2.2), Fx.Poly(pts)); for (int i = 0; i < m; i++) { Fx.Glow(dc, pts[i].X, pts[i].Y, r * .16, tone(i), .9); dc.DrawEllipse(Brushes.White, null, pts[i], 2.6, 2.6); var p = Pen2.At(cx, cy, r * 1.12, i * 90); double fs = Math.Max(8, Math.Min(13, r * .13)); Snug(dc, nm[i] + " " + pct(i), i == 1 ? w - 2 : i == 3 ? 2 : p.X, p.Y + (i % 2 == 1 ? -fs : 0), w * .4, fs, ink.Main, ink.Bold, i == 1 ? TextAlignment.Right : i == 3 ? TextAlignment.Left : TextAlignment.Center); } return true; }
            if (how == "arc")
            {
                double r = Math.Min(w / 2, h * .8) - 4, cx = w / 2, cy = h / 2 + r * .34, th = r * (n == 4 ? .13 : .16); for (int i = 0; i < n; i++) { var c = tone(i); double rr = r - th * .7 - i * th * 1.4; Pen2.Gauge(dc, cx, cy, rr, th, -90, 180, part(i), new LinearGradientBrush(c, Fx.Lighter(c, .35), 0), c, Fx.B(c, .15)); var p = Pen2.At(cx, cy, rr, -90 + 180 * part(i)); dc.DrawEllipse(Fx.B(Colors.White, .6 + .4 * Fx.Breath(t + i, 2)), null, p, th * .24, th * .24); }
                double fs2 = Math.Max(8, Math.Min(14, r * .15)), step = w / n; for (int i = 0; i < n; i++) { Snug(dc, pct(i), step * (i + .5), cy + r * .18, step, fs2 * 1.15, Fx.B(Fx.Lighter(tone(i), .25)), ink.Bold, TextAlignment.Center); Snug(dc, names[i], step * (i + .5), cy + r * .18 + fs2 * 1.3, step, fs2 * .8, ink.Soft, ink.Face, TextAlignment.Center); } return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- décors

        bool DrawSky2(DrawingContext dc, double w, double h, Ink ink, string how, double t)
        {
            if (how == "luc") { int n = (int)Math.Max(12, Math.Min(60, w * h / 9000)); for (int i = 0; i < n; i++) { double x = w * Fx.Wrap(Fx.Dice(i) + .06 * Math.Sin(t * .21 + i * 2.1) + .03 * Math.Sin(t * .5 + i)), y = h * Fx.Wrap(Fx.Dice(i + 90) + .07 * Math.Cos(t * .17 + i * 1.3)), k = Math.Pow(Math.Max(0, Math.Sin(t * (.5 + .5 * Fx.Dice(i + 40)) + i * 1.9)), 2); var c = Ink.Mix(Color.FromRgb(0xE8, 0xFF, 0x7A), ink.A, Fx.Dice(i + 200) * .5); Fx.Glow(dc, x, y, 15, c, .55 * k); dc.DrawEllipse(Fx.B(Fx.Lighter(c, .4), .15 + .85 * k), null, new Point(x, y), 1.7, 1.7); } return true; }
            if (how == "bra") { Fx.Glow(dc, w / 2, h * 1.1, Math.Max(w, h) * .6, Color.FromRgb(0xFF, 0x6A, 0x1F), .3 + .05 * Math.Sin(t * 2.3)); Fx.Sparks(dc, w, h, t, (int)Math.Max(20, Math.Min(90, w * h / 5200)), Color.FromRgb(0xFF, 0xA6, 0x3D), Color.FromRgb(0xFF, 0x45, 0x2E), true); return true; }
            if (how == "hyp") { int n = (int)Math.Max(40, Math.Min(140, w * h / 3000)); double far = Math.Sqrt(w * w + h * h) / 2; for (int i = 0; i < n; i++) { double k = Fx.Wrap(Fx.Dice(i) + t * .11), a = Fx.Dice(i + 300) * 360, r = far * k * k, r2 = far * Math.Pow(Math.Max(0, k - .05), 2); dc.DrawLine(Pen2.Round(Fx.B(Ink.Mix(Colors.White, i % 3 == 0 ? ink.A : ink.B, .25 + .4 * Fx.Dice(i + 60)), Math.Min(1, k * 1.6)), .7 + 1.8 * k), Pen2.At(w / 2, h / 2, r2, a), Pen2.At(w / 2, h / 2, r + .5, a)); } return true; }
            if (how != "syn") return false;
            double y0 = h * .56, sr = Math.Min(w, h) * .24, sx = w / 2, sy = y0 - sr * .35; var pink = Fx.Spin(ink.A, 70); dc.DrawRectangle(new LinearGradientBrush(Ink.Fade(Fx.Darker(ink.A, .7), .7), Ink.Fade(pink, .4), 90), null, new Rect(0, 0, w, y0)); for (int i = 0; i < 26; i++) dc.DrawEllipse(Fx.B(Colors.White, .3 + .6 * Math.Abs(Math.Sin(t * .7 + i * 2))), null, new Point(w * Fx.Dice(i), y0 * .7 * Fx.Dice(i + 60)), .9, .9); Fx.Glow(dc, sx, sy, sr * 2, pink, .55); dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, y0))); var stripes = new GeometryGroup(); double yy = sy - sr; stripes.Children.Add(new RectangleGeometry(new Rect(sx - sr, yy, sr * 2, sr * 1.02))); for (int i = 0; i < 6; i++) stripes.Children.Add(new RectangleGeometry(new Rect(sx - sr, sy + sr * (.06 + i * .17), sr * 2, sr * (.14 - i * .017)))); dc.PushClip(stripes); dc.DrawEllipse(new LinearGradientBrush(Color.FromRgb(0xFF, 0xD8, 0x5C), pink, 90), null, new Point(sx, sy), sr, sr); dc.Pop(); dc.Pop();
            dc.DrawRectangle(new LinearGradientBrush(Ink.Fade(Fx.Darker(ink.A, .72), .95), Ink.Fade(Fx.Darker(ink.A, .88), .95), 90), null, new Rect(0, y0, w, h - y0)); dc.PushClip(new RectangleGeometry(new Rect(0, y0, w, h - y0))); for (int i = -14; i <= 14; i++) dc.DrawLine(new Pen(Fx.B(Fx.Lighter(ink.A, .2), .6), 1.2), new Point(sx + i * w * .045, y0), new Point(sx + i * w * .24, h)); for (int i = 0; i < 12; i++) { double k = Math.Pow(Fx.Wrap(i / 12.0 + t * .05), 2.6); dc.DrawLine(new Pen(Fx.B(Fx.Lighter(ink.A, .2), .25 + .6 * k), .8 + 1.4 * k), new Point(0, y0 + (h - y0) * k), new Point(w, y0 + (h - y0) * k)); } dc.Pop(); dc.DrawRectangle(Fx.B(Fx.Lighter(pink, .5), .95), null, new Rect(0, y0 - .8, w, 1.6)); return true;
        }

        // ---------------------------------------------------------------- météo

        bool DrawWeather2(DrawingContext dc, double w, double h, BlockPlace b, Forecast fc, string note)
        {
            string how = Allure(b); if (how != "scene" && how != "neon") return false;
            var ink = Ink.Of(b); double t = Time_; if (fc == null) { Pen2.Text(dc, note, w / 2, h / 2, w * .92, h * .3, ink.Faint, ink.Face, 14); return true; }
            int days; int.TryParse(Widgets.Get(b, "jours"), out days); var list = days > 1 ? fc.Days.Take(days).ToList() : new List<WeatherDay>(); double strip = list.Count > 1 ? h * .34 : 0, hh = h - strip;
            int code = fc.Code >= 0 ? fc.Code : fc.Days.Count > 0 ? fc.Days[0].Code : 2; bool night = !still && (DateTime.Now.Hour >= 21 || DateTime.Now.Hour < 6), snow = (code >= 71 && code <= 77) || code == 85 || code == 86, storm = code >= 95, rain = storm || (!snow && code >= 51 && code <= 82), fog = code == 45 || code == 48, sun = code <= 2, grey = !sun; Brush main = Brushes.White, sub = Fx.B(Colors.White, .85);
            if (how == "neon") { Fx.Neon(dc, fc.Now, w / 2, hh * .38, w * .9, hh * .64, code == 0 ? Color.FromRgb(0xFF, 0xB8, 0x3D) : rain ? Color.FromRgb(0x3D, 0xA5, 0xFF) : ink.A, ink.Bold, Fx.Flicker(t)); Snug(dc, fc.Sky, w / 2, hh * .78, w * .95, Math.Max(9, Math.Min(16, hh * .12)), ink.Main, ink.Bold, TextAlignment.Center); Snug(dc, fc.City, w / 2, hh * .93, w * .95, Math.Max(8, Math.Min(13, hh * .09)), ink.Faint, ink.Face, TextAlignment.Center); main = ink.Main; sub = ink.Soft; }
            else
            {
                var box = new Rect(0, 0, w, h); dc.PushClip(Fx.Box(box, 14)); Color top = night ? Color.FromRgb(0x0A, 0x10, 0x2E) : storm ? Color.FromRgb(0x2A, 0x2F, 0x44) : grey ? Color.FromRgb(0x5C, 0x6E, 0x8A) : Color.FromRgb(0x2E, 0x86, 0xE6), low = night ? Color.FromRgb(0x2C, 0x36, 0x6B) : storm ? Color.FromRgb(0x55, 0x5B, 0x78) : grey ? Color.FromRgb(0x9A, 0xAB, 0xC2) : Color.FromRgb(0x8F, 0xD0, 0xFF); double flash = storm && Fx.Wrap(t / 5.3) > .965 ? .55 : 0; dc.DrawRectangle(new LinearGradientBrush(top, low, 90), null, box);
                if (sun || night) { double sx = w * .78, sy = hh * .3, sr = Math.Min(w, hh) * .14; var c = night ? Color.FromRgb(0xE4, 0xEA, 0xFA) : Color.FromRgb(0xFF, 0xD6, 0x55); Fx.Glow(dc, sx, sy, sr * 3.4, c, .6); if (!night) for (int i = 0; i < 12; i++) dc.DrawLine(Pen2.Round(Fx.B(c, .55), sr * .12), Pen2.At(sx, sy, sr * 1.35, i * 30 + t * 8), Pen2.At(sx, sy, sr * (1.65 + .14 * Math.Sin(t * 2 + i)), i * 30 + t * 8)); dc.DrawEllipse(new SolidColorBrush(c), null, new Point(sx, sy), sr, sr); if (night) { dc.DrawEllipse(new SolidColorBrush(top), null, new Point(sx + sr * .42, sy - sr * .25), sr * .82, sr * .82); for (int i = 0; i < 22; i++) dc.DrawEllipse(Fx.B(Colors.White, .3 + .6 * Math.Abs(Math.Sin(t + i * 2))), null, new Point(w * Fx.Dice(i), hh * .7 * Fx.Dice(i + 50)), .9, .9); } }
                if (code != 0) for (int i = 0; i < (grey ? 5 : 2); i++) { double s = hh * (.24 + .14 * Fx.Dice(i)), x = (Fx.Wrap(Fx.Dice(i + 10) + t * (.006 + .006 * Fx.Dice(i + 20))) * 1.5 - .25) * w, y = hh * (.14 + .26 * Fx.Dice(i + 30)); var c = Fx.B(storm ? Color.FromRgb(0x6C, 0x74, 0x8E) : grey ? Color.FromRgb(0xC6, 0xD0, 0xDF) : Colors.White, .55); var g = new GeometryGroup { FillRule = FillRule.Nonzero }; g.Children.Add(new EllipseGeometry(new Point(x - s * .5, y), s * .42, s * .34)); g.Children.Add(new EllipseGeometry(new Point(x, y - s * .2), s * .52, s * .48)); g.Children.Add(new EllipseGeometry(new Point(x + s * .52, y), s * .4, s * .32)); g.Children.Add(new RectangleGeometry(new Rect(x - s * .6, y - s * .06, s * 1.24, s * .4), s * .2, s * .2)); dc.DrawGeometry(c, null, g); }
                if (rain) for (int i = 0; i < Math.Max(16, Math.Min(70, w * h / 1800)); i++) { double z = Fx.Dice(i + 200), y = Fx.Wrap(Fx.Dice(i) + t * (.9 + z)) * (h + 24) - 20, x = Fx.Dice(i + 90) * (w + 20) - y * .07; dc.DrawLine(Pen2.Round(Fx.B(Color.FromRgb(0xCF, 0xE6, 0xFF), .35 + .35 * z), 1.2), new Point(x, y), new Point(x - 2, y + 10 + 8 * z)); } if (snow) for (int i = 0; i < Math.Max(16, Math.Min(60, w * h / 2000)); i++) { double z = Fx.Dice(i + 200); dc.DrawEllipse(Fx.B(Colors.White, .9), null, new Point(w * Fx.Wrap(Fx.Dice(i) + .03 * Math.Sin(t + i)), h * Fx.Wrap(Fx.Dice(i + 90) + t * (.06 + .08 * z))), 1.2 + 1.8 * z, 1.2 + 1.8 * z); } if (fog) for (int i = 0; i < 5; i++) dc.DrawRoundedRectangle(new LinearGradientBrush(new GradientStopCollection { new GradientStop(Ink.Fade(Colors.White, 0), 0), new GradientStop(Ink.Fade(Colors.White, .35), .5), new GradientStop(Ink.Fade(Colors.White, 0), 1) }, 0), null, new Rect(w * .14 * Math.Sin(t * .3 + i) - w * .1, hh * (.2 + i * .16), w * 1.2, hh * .1), 9, 9);
                if (flash > 0) dc.DrawRectangle(Fx.B(Colors.White, flash), null, box); dc.DrawRectangle(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0x78, 0, 0, 0), 90), null, box); double m = Math.Max(9, w * .045), fs = Pen2.Text(dc, fc.Now, m, hh * .44, w * .6, hh * .52, main, ink.Bold, 90, TextAlignment.Left); Snug(dc, fc.Sky, m, hh * .77, w - 2 * m, Math.Max(9, Math.Min(16, fs * .4)), sub, ink.Bold, TextAlignment.Left); Snug(dc, fc.City, m, hh * .12, w * .6, Math.Max(8, Math.Min(14, fs * .34)), sub, ink.Bold, TextAlignment.Left); dc.Pop();
            }
            for (int i = 0; i < list.Count && strip > 0; i++) { double cw = w / list.Count, x = cw * (i + .5); Snug(dc, list[i].Day.Date == DateTime.Today ? "auj." : list[i].Day.ToString("ddd", FrC), x, hh + strip * .12, cw, Math.Min(12, strip * .2), sub, ink.Bold, TextAlignment.Center); DrawSky(dc, list[i].Code, x, hh + strip * .46 + 1.5 * Math.Sin(t * 1.4 + i), Math.Min(cw * .95, strip * .62), false); Snug(dc, list[i].Max + "°  " + list[i].Min + "°", x, hh + strip * .86, cw, Math.Min(12, strip * .2), main, ink.Bold, TextAlignment.Center); }
            return true;
        }

        static Color Heat(double deg)
        {
            double[] at = { -5, 5, 14, 22, 30, 38 }; Color[] c = { Color.FromRgb(0x7A, 0xB8, 0xFF), Color.FromRgb(0x3D, 0xC3, 0xE8), Color.FromRgb(0x4B, 0xD8, 0x9A), Color.FromRgb(0xFF, 0xD2, 0x4A), Color.FromRgb(0xFF, 0x8A, 0x3D), Color.FromRgb(0xFF, 0x4B, 0x4B) };
            if (deg <= at[0]) return c[0]; for (int i = 1; i < at.Length; i++) if (deg <= at[i]) return Ink.Mix(c[i - 1], c[i], (deg - at[i - 1]) / (at[i] - at[i - 1])); return c[c.Length - 1];
        }

        void DrawHours2(DrawingContext dc, double w, double h, Ink ink, string how, string place, List<WeatherHour> s)
        {
            double t = Time_, head = Head5(dc, ink, place, w, h), body = h - head, cw = w / s.Count, lo = s.Min(x => x.Temp), hi = s.Max(x => x.Temp), span = Math.Max(4, hi - lo); int each = Math.Max(1, (int)Math.Ceiling(28 / cw));
            if (how == "col" && body > 74) { double ic = Math.Min(28, body * .22), foot = 15, full = body - ic - foot - 16; for (int i = 0; i < s.Count; i++) { var c = Heat(s[i].Temp); double v = full * (.3 + .7 * (s[i].Temp - lo) / span), x = cw * i + cw * .14, y = h - foot - v; var r = new Rect(x, y, cw * .72, v); dc.DrawRoundedRectangle(new LinearGradientBrush(c, Ink.Fade(c, .22), 90), null, r, Math.Min(7, cw * .25), Math.Min(7, cw * .25)); if (s[i].Rain >= 10) { double rh = v * s[i].Rain / 100; Fx.Water(dc, Fx.Box(r, Math.Min(7, cw * .25)), new Rect(x, r.Bottom - rh, r.Width, rh), 1, t, Color.FromRgb(0x2F, 0x8C, 0xFF), Color.FromRgb(0x55, 0xB4, 0xFF)); } if (i % each != 0) continue; if (ic > 14) DrawSky(dc, s[i].Code, cw * (i + .5), y - ic * .5 - 13 + 1.5 * Math.Sin(t * 1.5 + i), ic, s[i].At.Hour >= 21 || s[i].At.Hour < 7); Snug(dc, s[i].Temp + "°", cw * (i + .5), y - 7, cw * each, Math.Max(8, Math.Min(13, body * .09)), ink.Main, ink.Bold, TextAlignment.Center); Snug(dc, s[i].At.Hour + " h", cw * (i + .5), h - 6, cw * each, Math.Max(8, Math.Min(11, body * .08)), ink.Faint, ink.Face, TextAlignment.Center); } return; }
            var stops = new GradientStopCollection(); for (int i = 0; i < s.Count; i++) { int hr = s[i].At.Hour; var c = hr >= 21 || hr < 6 ? Color.FromRgb(0x17, 0x1E, 0x4D) : hr < 8 || hr >= 19 ? Color.FromRgb(0xE8, 0x7E, 0x6A) : s[i].Code >= 51 ? Color.FromRgb(0x6A, 0x7C, 0x99) : s[i].Code >= 3 ? Color.FromRgb(0x8F, 0xA6, 0xC4) : Color.FromRgb(0x4B, 0xA6, 0xF2); stops.Add(new GradientStop(c, (i + .5) / s.Count)); }
            var band = new Rect(0, head, w, body); dc.PushClip(Fx.Box(band, 12)); dc.DrawRectangle(new LinearGradientBrush(stops, 0), null, band); for (int i = 0; i < s.Count; i++) if (s[i].Rain >= 30) for (int k = 0; k < 4; k++) { double y = head + Fx.Wrap(Fx.Dice(i * 9 + k) + t * .9) * body, x = cw * (i + Fx.Dice(i * 5 + k)); dc.DrawLine(Pen2.Round(Fx.B(Colors.White, .5), 1.1), new Point(x, y), new Point(x - 1.5, y + 8)); }
            for (int i = 0; i < s.Count; i += each) { double x = cw * (i + each / 2.0); Snug(dc, i == 0 ? "maint." : s[i].At.Hour + " h", x, head + body * .14, cw * each, Math.Max(8, Math.Min(12, body * .12)), Fx.B(Colors.White, .85), ink.Bold, TextAlignment.Center); DrawSky(dc, s[i].Code, x, head + body * .47 + 2 * Math.Sin(t * 1.3 + i), Math.Min(cw * each * .95, body * .46), s[i].At.Hour >= 21 || s[i].At.Hour < 7); Snug(dc, s[i].Temp + "°", x, head + body * .83, cw * each, Math.Max(9, Math.Min(17, body * .17)), Brushes.White, ink.Bold, TextAlignment.Center); } dc.Pop();
        }

        // ---------------------------------------------------------------- les gens du vocal

        /// <summary>Le salon en scène : les photos restent de vraies photos, la lumière est dessinée derrière.</summary>
        void FillSalon2(Grid area, List<VoiceMember> people, string style, double aw, double ah, string self, Dictionary<string, Action<VoiceMember>> rings, BlockPlace b)
        {
            int n = people.Count; var at = new Point[n]; var size = new double[n]; var talk = people.Select(m => m.Speaking).ToArray(); var glow = new double[n]; var names = new TextBlock[n]; double cx = aw / 2, cy = ah / 2;
            if (style == "scene") { double foot = n > 1 ? Math.Min(ah * .3, 62) : 0, big = Math.Min(aw * .5, (ah - foot) * .72); for (int i = 0; i < n; i++) { at[i] = i == 0 ? new Point(cx, (ah - foot) * .45) : new Point(aw * (i - .5) / Math.Max(1, n - 1), ah - foot * .58); size[i] = i == 0 ? big : Math.Min(foot * .58, aw / Math.Max(1, n - 1) * .7); } }
            else if (style == "orb") { double r = Math.Min(aw, ah) / 2; for (int i = 0; i < n; i++) { size[i] = n == 1 ? r * .95 : Math.Min(r * .62, r * 2.6 / n); double rx = aw / 2 - size[i] * .74, ry = ah / 2 - size[i] * .84, an = (i * 360.0 / n - 90) * Math.PI / 180; at[i] = n == 1 ? new Point(cx, cy) : new Point(cx + rx * Math.Cos(an), cy - size[i] * .08 + ry * Math.Sin(an)); } }
            else { int cols = Math.Max(1, (int)Math.Round(Math.Sqrt(n * aw / Math.Max(1, ah)))); int rows = (n + cols - 1) / cols; double cw = aw / cols, ch = ah / rows; for (int i = 0; i < n; i++) { at[i] = new Point(cw * (i % cols + .5), ch * (i / cols + .44)); size[i] = Math.Min(cw * .72, ch * .62) * (.82 + .18 * Fx.Dice(i + 3)); } }
            var layer = new Canvas { IsHitTestVisible = true, Background = Brushes.Transparent }; var moves = new TranslateTransform[n]; var hosts = new FrameworkElement[n];
            var light = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b); double t = Time_; var green = Color.FromRgb(0x39, 0xE0, 0x8B); if (style == "orb" && n > 1) { dc.DrawEllipse(null, new Pen(ink.Rail, 1.4), new Point(cx, cy), Math.Max(1, aw / 2 - size[0] * .74), Math.Max(1, ah / 2 - size[0] * .84)); Fx.Glow(dc, cx, cy, Math.Min(aw, ah) * .3, ink.A, .18 + .4 * glow.DefaultIfEmpty(0).Max()); } if (style == "scene" && n > 0) dc.DrawGeometry(new LinearGradientBrush(Ink.Fade(Fx.Lighter(ink.A, .4), .02), Ink.Fade(ink.A, .3), 90), null, Fx.Poly(new[] { new Point(cx - size[0] * .12, 0), new Point(cx + size[0] * .12, 0), new Point(cx + size[0] * .9, at[0].Y + size[0] * .62), new Point(cx - size[0] * .9, at[0].Y + size[0] * .62) }));
                for (int i = 0; i < n; i++) { glow[i] += ((talk[i] ? 1 : 0) - glow[i]) * (still ? 1 : .25); double x = at[i].X + moves[i].X, y = at[i].Y + moves[i].Y, r = size[i] / 2; if (style == "bulles") dc.DrawEllipse(new RadialGradientBrush(Ink.Fade(Ink.Mix(ink.A, ink.B, i / (double)n), .1), Ink.Fade(Ink.Mix(ink.A, ink.B, i / (double)n), .55)), new Pen(Fx.B(Colors.White, .3), 1), new Point(x, y), r * 1.2, r * 1.2); if (glow[i] < .03) continue; Fx.Glow(dc, x, y, r * 1.8, green, .5 * glow[i]); for (int k = 0; k < 3; k++) { double z = Fx.Wrap(t / 1.7 + k / 3.0); dc.DrawEllipse(null, new Pen(Fx.B(green, .75 * glow[i] * (1 - z)), 2.2), new Point(x, y), r * (1 + .6 * z), r * (1 + .6 * z)); } }
            });
            area.Children.Add(light); area.Children.Add(layer);
            for (int i = 0; i < n; i++)
            {
                var m = people[i]; int ix = i; System.Windows.Shapes.Ellipse ring; double s = Math.Max(10, size[i]); var av = Ui.Avatar(m.Name, m.AvatarUrl, s, out ring); if (m.Muted || m.Deaf) av.Opacity = .5; var g = new Grid { Width = Math.Max(s + 12, Math.Min(aw, s * 1.9)), Background = Brushes.Transparent }; av.HorizontalAlignment = HorizontalAlignment.Center; av.VerticalAlignment = VerticalAlignment.Top; g.Children.Add(av);
                string who = m.Name + (m.Id == self ? " (toi)" : ""); g.ToolTip = who + (m.Deaf ? " · casque coupé" : m.Muted ? " · micro coupé" : "") + (m.Streaming ? " · en live" : ""); double fs = Math.Max(9, Math.Min(16, s * .22)); if (s >= 26) { var nm = Ui.Label(m.Name, fs, m.Muted || m.Deaf ? Ui.Dim : Ui.Text, FontWeights.SemiBold); nm.HorizontalAlignment = HorizontalAlignment.Center; nm.Margin = new Thickness(0, av.Width > 0 ? av.Height + 2 : s + 6, 0, 0); nm.TextTrimming = TextTrimming.CharacterEllipsis; g.Children.Add(nm); names[i] = nm; }
                if (m.Streaming) { var live = Badge("LIVE", Ui.Red); live.HorizontalAlignment = HorizontalAlignment.Right; live.VerticalAlignment = VerticalAlignment.Top; g.Children.Add(live); } string hushId = m.Id; if (m.Id != self) { g.ToolTip += "\nClic droit : le baisser quelques minutes"; g.MouseRightButtonUp += (o, e) => { if (editing) return; e.Handled = true; HushUser(hushId); }; }
                moves[i] = new TranslateTransform(); g.RenderTransform = moves[i]; double tall = double.IsNaN(av.Height) ? s : av.Height; Canvas.SetLeft(g, at[i].X - g.Width / 2); Canvas.SetTop(g, at[i].Y - tall / 2); layer.Children.Add(g); rings[m.Id] = x => { talk[ix] = x.Speaking; if (names[ix] != null) names[ix].Foreground = VoiceColor(x); };
            }
            Live(light, () => { double t = Time_; for (int i = 0; i < n; i++) { if (style == "bulles") { moves[i].X = 4 * Math.Sin(t * .7 + i * 2.1); moves[i].Y = 5 * Math.Sin(t * .9 + i * 1.3); } } light.InvalidateVisual(); });
        }
    }
}
