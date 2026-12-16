using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace MyDashboard.RegieApp
{
    /// <summary>Nouvelles présentations : boutons, notes, listes, luminosité, personne du vocal, tirages, réflexes, images.</summary>
    public partial class RegieBoard
    {
        // ---------------------------------------------------------------- la forme d'un bouton

        /// <summary>Ce qui se passe sous le bouton : sa souris et son état (0 normal, 1 allumé, 2 alerte, 3 indisponible).</summary>
        class Press { public int State; public bool Over, Down; public Color? Own; }

        static void DrawSkin(DrawingContext dc, double w, double h, string how, Ink ink, Press s, double t)
        {
            Color a = s.Own ?? ink.A, z = s.Own != null ? Fx.Spin(s.Own.Value, 28) : ink.B;
            if (s.State == 2) { a = Color.FromRgb(0xFF, 0x4D, 0x5E); z = Color.FromRgb(0xFF, 0x8A, 0x5C); }
            bool on = s.State == 1 || s.State == 2; double hot = (s.Over ? .25 : 0) + (on ? .45 : 0), k = Math.Min(1, .45 + hot);
            var box = new Rect(3, 3, Math.Max(4, w - 6), Math.Max(4, h - 6)); double rad = Math.Min(w, h) * .2, cx = w / 2, cy = h / 2, r = Math.Min(w, h) / 2 - 4; var g = Fx.Box(box, rad);
            switch (how)
            {
                case "neon":
                    double p = (on || s.Over ? 1 : .72) * Fx.Flicker(t, (int)(a.R + w)); dc.DrawGeometry(Fx.B(a, .05 + .12 * hot), null, g);
                    foreach (var q in new[] { new[] { 9.0, .1 }, new[] { 5, .2 }, new[] { 1.8, 1 } }) dc.DrawGeometry(null, new Pen(Fx.B(q[0] < 2 ? Fx.Lighter(a, .5) : a, q[1] * p), q[0]), g);
                    break;
                case "verre":
                    dc.DrawGeometry(new LinearGradientBrush(Ink.Fade(Fx.Lighter(a, .3), .24 + .4 * hot), Ink.Fade(z, .1 + .3 * hot), 60), new Pen(new LinearGradientBrush(Color.FromArgb(0xB0, 255, 255, 255), Color.FromArgb(0x18, 255, 255, 255), 60), 1.3), g);
                    dc.PushClip(g); dc.DrawEllipse(Fx.B(Colors.White, .1), null, new Point(cx, box.Y), w * .62, h * .34); dc.Pop(); Fx.Shine(dc, g, box, t, .34, s.Over ? 2 : 5); break;
                case "touche":
                    double lift = Math.Max(3, h * .07) * (s.Down ? .25 : 1); var foot = new Rect(box.X, box.Y + h * .07, box.Width, box.Height - h * .07); var top = new Rect(box.X + 1, foot.Y - lift, box.Width - 2, foot.Height - 1);
                    dc.DrawRoundedRectangle(Fx.B(on ? Fx.Darker(a, .5) : Color.FromRgb(0x0D, 0x10, 0x18)), null, foot, rad, rad);
                    dc.DrawRoundedRectangle(new LinearGradientBrush(on || s.Own != null ? Fx.Lighter(a, .12) : Color.FromRgb(0x4A, 0x54, 0x69), on || s.Own != null ? Fx.Darker(a, .25) : Color.FromRgb(0x28, 0x2F, 0x3D), 90), new Pen(Fx.B(Colors.White, s.Over ? .35 : .16), 1), top, rad, rad);
                    dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromArgb(0x10, 0, 0, 0), Color.FromArgb(0x1E, 255, 255, 255), 90), null, new Rect(top.X + w * .06, top.Y + h * .04, Math.Max(2, top.Width - w * .12), Math.Max(2, top.Height - h * .13)), rad * .8, rad * .8);
                    if (on) Fx.Glow(dc, cx, top.Bottom, w * .5, a, .3 + .2 * Fx.Breath(t, 2.4)); break;
                case "rond":
                    Fx.Glow(dc, cx, cy, r * 1.14, a, .2 + .4 * hot + .08 * Fx.Breath(t, 3)); dc.DrawEllipse(new LinearGradientBrush(Fx.Lighter(a, .12 + .2 * hot), Fx.Darker(z, .3), 55), null, new Point(cx, cy), r * .92, r * .92);
                    dc.PushClip(new EllipseGeometry(new Point(cx, cy), r * .92, r * .92)); dc.DrawEllipse(Fx.B(Colors.White, .13), null, new Point(cx, cy - r * .75), r * .95, r * .62); dc.Pop(); Pen2.Arc(dc, cx, cy, r * .99, t * 50 % 360, 90, Pen2.Round(Fx.B(Colors.White, .25 + .5 * hot), 1.8)); break;
                case "deg": dc.DrawGeometry(Flowing(Fx.Darker(a, on ? 0 : .18), Fx.Darker(z, on ? 0 : .18), t * (s.Over ? 2.2 : 1), Math.Max(50, w * 1.2)), null, g); dc.DrawGeometry(null, new Pen(Fx.B(Colors.White, .14 + .4 * hot), 1.2), g); break;
                case "orbite":
                    dc.DrawEllipse(new RadialGradientBrush(Ink.Fade(a, .12 + .5 * hot), Ink.Fade(a, .03)), null, new Point(cx, cy), r, r); dc.DrawEllipse(null, new Pen(Fx.B(a, .28), 1.2), new Point(cx, cy), r * .94, r * .94);
                    for (int i = 0; i < 3; i++) { double an = t * (46 + 60 * hot) + i * 120; var c = Ink.Mix(a, z, i / 2.0); for (int j = 1; j < 9; j++) Pen2.Arc(dc, cx, cy, r * .94, an - j * 7, 7.5, Pen2.Round(Fx.B(c, .65 * (1 - j / 9.0)), 2.2)); var q = Pen2.At(cx, cy, r * .94, an); Fx.Glow(dc, q.X, q.Y, r * .2, c, .8); dc.DrawEllipse(Fx.B(Fx.Lighter(c, .6)), null, q, Math.Max(2, r * .055), Math.Max(2, r * .055)); } break;
                case "pouls":
                    dc.PushClip(g); for (int i = 0; i < 3; i++) { double q = Fx.Wrap(t / (on ? 1.6 : 3) + i / 3.0); dc.DrawEllipse(null, new Pen(Fx.B(Ink.Mix(a, z, q), (.75 + hot) * (1 - q) > 1 ? 1 : (.75 + hot) * (1 - q)), 2.4), new Point(cx, cy), w * .72 * q, w * .72 * q); } dc.Pop();
                    dc.DrawGeometry(new RadialGradientBrush(Ink.Fade(a, .3 + .35 * hot), Ink.Fade(a, .08)), new Pen(Fx.B(a, .35 + .4 * hot), 1.4), g); break;
                case "liq": dc.DrawGeometry(Fx.B(a, .13), null, g); Fx.Water(dc, g, box, on ? .9 : s.Over ? .66 : .42, t * (s.Over ? 1.8 : 1), a, z); dc.DrawGeometry(null, new Pen(Fx.B(Fx.Lighter(a, .3), .6), 1.4), g); break;
                case "holo":
                    dc.DrawRectangle(new LinearGradientBrush(Ink.Fade(a, .04), Ink.Fade(a, .2 + .3 * hot), 90), null, box); for (double y = box.Y + Fx.Wrap(t * .7) * 4; y < box.Bottom; y += 4) dc.DrawRectangle(Fx.B(Fx.Lighter(a, .4), .1), null, new Rect(box.X, y, box.Width, 1));
                    double sy = box.Y + box.Height * Fx.Wrap(t / 3.2); dc.DrawRectangle(Fx.B(Fx.Lighter(a, .5), .5), null, new Rect(box.X, sy, box.Width, 1.3)); var pen = new Pen(Fx.B(Fx.Lighter(a, .35), k + .2 > 1 ? 1 : k + .2), 2); double e = Math.Min(w, h) * .2;
                    foreach (int ix in new[] { 0, 1 }) foreach (int iy in new[] { 0, 1 }) { double x = ix == 0 ? box.X : box.Right, y = iy == 0 ? box.Y : box.Bottom; dc.DrawLine(pen, new Point(x, y), new Point(x + (ix == 0 ? e : -e), y)); dc.DrawLine(pen, new Point(x, y), new Point(x, y + (iy == 0 ? e : -e))); } break;
                default:
                    dc.DrawRoundedRectangle(Fx.B(a, .1 + .3 * hot), null, box, rad * .7, rad * .7); double bh = box.Height * (s.Over || on ? .78 : .42 + .05 * Math.Sin(t * 1.8)), bw = Math.Max(3.5, w * .045); Fx.Glow(dc, box.X + bw, cy, bh * .42, a, .4 + .3 * hot); dc.DrawRoundedRectangle(new LinearGradientBrush(Fx.Lighter(a, .2), z, 90), null, new Rect(box.X + 3, cy - bh / 2, bw, bh), bw / 2, bw / 2); break;
            }
        }

        /// <summary>La présentation, l'effet au clic et l'effet au passage de la souris d'un bouton. Rend de quoi suivre son état, ou null s'il garde son fond.</summary>
        Action<int> DressAct(BlockPlace b, Border box, Grid g, StackPanel content, Color? own)
        {
            string how = Allure(b), click = Widgets.Get(b, "clic"), hover = Widgets.Get(b, "surv");
            Press s = null; Face skin = null;
            if (Shows.Is(b))
            {
                s = new Press { Own = own };
                skin = new Face((dc, w, h, f) => DrawSkin(dc, w, h, how, Ink.Of(b), s, Time_)) { IsHitTestVisible = false, Margin = new Thickness(-5) };
                g.Children.Insert(0, skin); box.Background = Brushes.Transparent; box.BorderThickness = new Thickness(0);
                box.MouseEnter += (o, e) => { s.Over = true; skin.InvalidateVisual(); }; box.MouseLeave += (o, e) => { s.Over = s.Down = false; skin.InvalidateVisual(); };
                var push = new TranslateTransform(); if (how == "touche") content.RenderTransform = push;
                box.PreviewMouseLeftButtonDown += (o, e) => { if (editing) return; s.Down = true; push.Y = 2; skin.InvalidateVisual(); }; box.PreviewMouseLeftButtonUp += (o, e) => { s.Down = false; push.Y = 0; skin.InvalidateVisual(); };
                if (how == "neon" || how == "holo") content.Effect = new DropShadowEffect { Color = own ?? Ink.Of(b).A, BlurRadius = 14, ShadowDepth = 0, Opacity = 1 };
                Live(skin);
            }
            if (hover.Length > 0 || click == "reb")
            {
                var grow = new ScaleTransform(1, 1); var lean = new RotateTransform(); var all = new TransformGroup(); all.Children.Add(grow); all.Children.Add(lean); box.RenderTransformOrigin = new Point(.5, .5); box.RenderTransform = all;
                Action<double, double, int> go = (size, angle, ms) =>
                {
                    Action<Animatable, DependencyProperty, double> to = (x, prop, v) => { var an = new DoubleAnimation(v, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .6 } }; x.BeginAnimation(prop, an); };
                    to(grow, ScaleTransform.ScaleXProperty, size); to(grow, ScaleTransform.ScaleYProperty, size); to(lean, RotateTransform.AngleProperty, angle);
                };
                Func<double> rest = () => box.IsMouseOver && hover == "gro" && !editing ? 1.06 : 1;
                Func<double> slant = () => box.IsMouseOver && hover == "pen" && !editing ? -3 : 0;
                box.MouseEnter += (o, e) =>
                {
                    if (editing) return;
                    go(rest(), slant(), 180);
                    if (hover == "lue") box.Effect = new DropShadowEffect { Color = own ?? Ink.Of(b).A, BlurRadius = 24, ShadowDepth = 0, Opacity = .95 };
                };
                box.MouseLeave += (o, e) => { go(1, 0, 200); if (hover == "lue") box.Effect = null; };
                if (click == "reb") { box.PreviewMouseLeftButtonDown += (o, e) => { if (!editing) go(.9, slant(), 90); }; box.PreviewMouseLeftButtonUp += (o, e) => { if (!editing) go(rest(), slant(), 320); }; }
            }
            if (click == "ond" || click == "ecl" || click == "fla")
            {
                var at = new Point(); double age = 1; DateTime began = DateTime.MinValue;
                var burst = new Face((dc, w, h, f) =>
                {
                    if (age >= 1) return;
                    var ink = Ink.Of(b); var c = own == null ? ink.A : own.Value; double far = Math.Sqrt(w * w + h * h); dc.PushClip(Fx.Box(new Rect(0, 0, w, h), Math.Min(12, Math.Min(w, h) * .2)));
                    if (click == "fla") dc.DrawRectangle(Fx.B(Colors.White, .6 * (1 - age)), null, new Rect(0, 0, w, h));
                    else if (click == "ond") { dc.DrawEllipse(Fx.B(Colors.White, .34 * (1 - age)), null, at, far * age, far * age); dc.DrawEllipse(null, new Pen(Fx.B(Fx.Lighter(c, .5), 1 - age), 2.4), at, far * age, far * age); }
                    else for (int i = 0; i < 18; i++) { double d = far * .62 * Math.Sqrt(age) * (.45 + .55 * Fx.Dice(i)); var q = Pen2.At(at.X, at.Y, d, i * 20 + 12 * Fx.Dice(i + 30)); double z = (1 - age) * (1.6 + 2.4 * Fx.Dice(i + 60)); dc.DrawEllipse(Fx.B(i % 3 == 0 ? Colors.White : Ink.Mix(c, ink.B, Fx.Dice(i + 9)), 1 - age * .6), null, q, z, z); }
                    dc.Pop();
                }) { IsHitTestVisible = false, Margin = new Thickness(-5) };
                g.Children.Add(burst);
                DispatcherTimer beat = null;
                box.PreviewMouseLeftButtonDown += (o, e) =>
                {
                    if (still || editing || config.Motion == "0") return;
                    at = e.GetPosition(burst); began = DateTime.Now; age = 0;
                    if (beat == null) { beat = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(22) }; beat.Tick += (x, y) => { age = (DateTime.Now - began).TotalSeconds / .55; if (age >= 1) { age = 1; beat.Stop(); } burst.InvalidateVisual(); }; }
                    beat.Start();
                };
            }
            if (s == null) return null;
            return st => { if (s.State != st) { s.State = st; skin.InvalidateVisual(); } };
        }

        // ---------------------------------------------------------------- papier, console, néon : une matière derrière un texte

        static readonly string[] Papers = { "pap", "con", "neon" };

        Widget Skinned(Widget w)
        {
            var b = w.Place; string how = Allure(b); var box = w.View as Border;
            if (box == null || !Papers.Contains(how)) return w;
            var inner = box.Child as FrameworkElement; box.Child = null; var pad = box.Padding; box.Padding = new Thickness(0); box.BorderThickness = new Thickness(0); box.Background = Brushes.Transparent;
            var back = new Face((dc, aw, ah, f) => DrawSheet(dc, aw, ah, how, Ink.Of(b), Time_));
            inner.Margin = new Thickness(pad.Left + (how == "pap" ? 18 : 2), pad.Top + (how == "con" ? 16 : how == "pap" ? 4 : 0), pad.Right + 2, pad.Bottom + 2);
            var g = new Grid(); g.Children.Add(back); g.Children.Add(inner); box.Child = g;
            var ink = Ink.Of(b); Color own; var look = new TextLook();
            if (!Look.TextColor(b, out own))
            {
                var c = how == "pap" ? Color.FromRgb(0x3B, 0x30, 0x24) : Fx.Lighter(ink.A, how == "con" ? .4 : .72); look.Dark = false;
                look.Main = new SolidColorBrush(c); look.Soft = new SolidColorBrush(Color.FromArgb(0xDC, c.R, c.G, c.B)); look.Faint = new SolidColorBrush(Color.FromArgb(how == "pap" ? (byte)0xA8 : (byte)0x90, c.R, c.G, c.B));
            }
            if (Widgets.Get(b, "lkpol").Length == 0 && how != "neon") look.Font = new FontFamily(how == "con" ? "Cascadia Mono, Consolas" : "Segoe Print, Segoe UI");
            if (how == "pap") foreach (var tb in Boxes(inner)) { tb.Background = Fx.B(Colors.White, .45); tb.Foreground = look.Main; tb.CaretBrush = look.Main; tb.BorderBrush = Fx.B(Color.FromRgb(0x8A, 0x70, 0x48), .5); }
            if (how == "neon") inner.Effect = new DropShadowEffect { Color = ink.A, BlurRadius = 11, ShadowDepth = 0, Opacity = .8 };
            Action tick = w.Tick, demo = w.Demo; Action paint = () => Paint(inner, look, false);
            w.Tick = () => { if (tick != null) tick(); paint(); }; w.Demo = () => { if (demo != null) demo(); else if (tick != null) tick(); paint(); };
            w.Repaint = paint; paint(); Live(back);
            return w;
        }

        static IEnumerable<TextBox> Boxes(DependencyObject o)
        {
            foreach (var c in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) { var tb = c as TextBox; if (tb != null) yield return tb; else foreach (var x in Boxes(c)) yield return x; }
        }

        static void DrawSheet(DrawingContext dc, double w, double h, string how, Ink ink, double t)
        {
            var box = new Rect(1, 1, Math.Max(2, w - 2), Math.Max(2, h - 2));
            if (how == "pap")
            {
                double fold = Math.Min(26, Math.Min(w, h) * .16) * (1 + .12 * Math.Sin(t * 1.1)); var g = Fx.Poly(new[] { new Point(1, 1), new Point(w - 1, 1), new Point(w - 1, h - fold), new Point(w - fold, h - 1), new Point(1, h - 1) });
                dc.DrawGeometry(new LinearGradientBrush(Color.FromRgb(0xFF, 0xF8, 0xDF), Color.FromRgb(0xF3, 0xE3, 0xB6), 70), null, g); dc.PushClip(g); for (double y = 34; y < h; y += 18) dc.DrawRectangle(Fx.B(Color.FromRgb(0x5A, 0x8F, 0xC8), .26), null, new Rect(0, y, w, 1)); dc.DrawRectangle(Fx.B(Color.FromRgb(0xE0, 0x5A, 0x5A), .45), null, new Rect(20, 0, 1.3, h)); dc.Pop();
                dc.DrawGeometry(new LinearGradientBrush(Color.FromRgb(0xD9, 0xC4, 0x8C), Color.FromRgb(0xFB, 0xEF, 0xC8), 45), null, Fx.Poly(new[] { new Point(w - fold, h - 1), new Point(w - fold * .86, h - fold * .86), new Point(w - 1, h - fold) })); return;
            }
            if (how == "con")
            {
                dc.DrawRoundedRectangle(Fx.B(Color.FromRgb(0x07, 0x0C, 0x0E), .95), new Pen(Fx.B(ink.A, .4), 1), box, 11, 11); for (int i = 0; i < 3; i++) dc.DrawEllipse(Fx.B(i == 0 ? Color.FromRgb(0xFF, 0x5F, 0x57) : i == 1 ? Color.FromRgb(0xFE, 0xBC, 0x2E) : Color.FromRgb(0x28, 0xC8, 0x40)), null, new Point(15 + i * 13, 13), 3.8, 3.8);
                for (double y = Fx.Wrap(t * .6) * 4; y < h; y += 4) dc.DrawRectangle(Fx.B(Colors.Black, .2), null, new Rect(1, y, w - 2, 1.2)); double sy = h * (Fx.Wrap(t / 5) * 1.4 - .2); dc.PushClip(Fx.Box(box, 11)); dc.DrawRectangle(new LinearGradientBrush(Ink.Fade(ink.A, 0), Ink.Fade(ink.A, .13), 90), null, new Rect(0, sy - h * .2, w, h * .2)); dc.Pop(); if (Fx.Wrap(t) < .55) dc.DrawRectangle(Fx.B(Fx.Lighter(ink.A, .4)), null, new Rect(w - 20, h - 17, 7, 10)); return;
            }
            double p = Fx.Flicker(t); var edge = Fx.Box(new Rect(5, 5, Math.Max(2, w - 10), Math.Max(2, h - 10)), 12); dc.DrawGeometry(Fx.B(ink.A, .05), null, edge); foreach (var q in new[] { new[] { 12.0, .08 }, new[] { 6, .18 }, new[] { 2, .95 } }) dc.DrawGeometry(null, new Pen(Fx.B(q[0] < 3 ? Fx.Lighter(ink.A, .5) : ink.A, q[1] * p), q[0]), edge);
        }

        /// <summary>L'avancement d'une liste à cocher en anneau, avec le compte au milieu.</summary>
        void DrawTodoRing(DrawingContext dc, double w, double h, Ink ink, double share, string text)
        {
            double r = h / 2 - 3, th = r * .24, t = Time_; Pen2.Gauge(dc, w / 2, h / 2, r - th / 2, th, 0, 360, share, new LinearGradientBrush(ink.A, ink.B, 45), ink.A, ink.Rail); var p = Pen2.At(w / 2, h / 2, r - th / 2, 360 * share); Fx.Glow(dc, p.X, p.Y, th * (1.5 + .5 * Fx.Breath(t, 2)), Colors.White, .7);
            Pen2.Text(dc, share >= 1 ? "Fini !" : text.Replace(" ", ""), w / 2, h / 2, r * 1.3, r * .6, ink.Main, ink.Bold); if (share >= 1) Fx.Sparks(dc, w, h, t, 18, ink.A, Color.FromRgb(0xFF, 0xD0, 0x4A), true);
        }

        // ---------------------------------------------------------------- luminosité

        Widget FaceLight(BlockPlace b)
        {
            string how = Allure(b); double v = 1; bool drag = false; Point from = new Point(); double start = 0;
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b); double t = Time_, cx = w / 2, cy = h / 2; string text = (100 - DimOf(v)) + " %"; var sun = Ink.Mix(Color.FromRgb(0xB8, 0x5C, 0x2E), Color.FromRgb(0xFF, 0xD2, 0x4A), v);
                if (how == "vag") { var g = Fx.Box(new Rect(1, 1, w - 2, h - 2), Math.Min(w, h) * .22); dc.DrawGeometry(ink.Rail, null, g); Fx.Water(dc, g, new Rect(1, 1, w - 2, h - 2), .05 + .95 * v, t, sun, Fx.Spin(sun, -14)); Pen2.Text(dc, text, cx, h * .44, w * .84, h * .48, Brushes.White, ink.Bold, 60); Snug(dc, "Luminosité", cx, h * .78, w * .9, Math.Max(9, Math.Min(15, h * .14)), Fx.B(Colors.White, .9), ink.Bold, TextAlignment.Center); return; }
                if (how == "arc")
                {
                    double r = Math.Min(w / 2, h * .86) - 6, y = h / 2 + r * .44, th = r * .12; Pen2.Arc(dc, cx, y, r - th, -90, 180, Pen2.Round(ink.Rail, th)); Pen2.Arc(dc, cx, y, r - th, -90, 180 * Math.Max(.005, v), Pen2.Round(new LinearGradientBrush(Color.FromRgb(0x8A, 0x4A, 0x2E), Color.FromRgb(0xFF, 0xD2, 0x4A), 0), th));
                    var p = Pen2.At(cx, y, r - th, -90 + 180 * v); Fx.Glow(dc, p.X, p.Y, r * (.34 + .05 * Fx.Breath(t, 3)), sun, .9); dc.DrawEllipse(new SolidColorBrush(sun), new Pen(Brushes.White, 1.6), p, th * .9, th * .9); Pen2.Text(dc, text, cx, y - r * .28, r * 1.1, r * .42, ink.Main, ink.Bold); Pen2.Text(dc, "Luminosité", cx, y + r * .02, r * 1.2, r * .18, ink.Soft, ink.Face, 15); return;
                }
                double s = Math.Min(w, h) / 2 - 3, rr = s * .5; Fx.Glow(dc, cx, cy, s * (1.1 + .06 * Fx.Breath(t, 3)), sun, .15 + .6 * v); for (int i = 0; i < 12; i++) { double a = i * 30 + t * 8, len = s * (.12 + .26 * v) * (1 + .12 * Math.Sin(t * 2 + i)); dc.DrawLine(Pen2.Round(Fx.B(sun, .25 + .7 * v), s * .06), Pen2.At(cx, cy, rr * 1.22, a), Pen2.At(cx, cy, rr * 1.22 + len, a)); }
                dc.DrawEllipse(new RadialGradientBrush(Fx.Lighter(sun, .5 * v), Fx.Darker(sun, .25)) { GradientOrigin = new Point(.36, .32) }, null, new Point(cx, cy), rr, rr); Pen2.Text(dc, text, cx, cy, rr * 1.5, rr * .62, Fx.B(Color.FromRgb(0x3A, 0x1E, 0x08)), ink.Bold);
            }) { Cursor = Cursors.Hand, ToolTip = "Glisse ou tourne la molette : assombrir seulement la Régie, quand elle est sur l'écran 2" };
            Action<double> put = x =>
            {
                v = Math.Max(0, Math.Min(1, x)); int d = DimOf(v);
                if (config.DimNight >= 0 && Themes.Night) config.DimNight = d; else config.Dim = d;
                volumesDirty = true; ApplyDim(); face.InvalidateVisual();
            };
            face.MouseLeftButtonDown += (s, e) => { if (still || editing) return; e.Handled = true; from = e.GetPosition(face); start = v; drag = face.CaptureMouse(); };
            face.MouseMove += (s, e) => { if (!drag) return; var p = e.GetPosition(face); put(start + ((from.Y - p.Y) + (p.X - from.X)) / Math.Max(90, Math.Min(face.ActualWidth, face.ActualHeight))); };
            face.MouseLeftButtonUp += (s, e) => { if (!drag) return; drag = false; face.ReleaseMouseCapture(); e.Handled = true; }; face.LostMouseCapture += (s, e) => drag = false;
            face.MouseWheel += (s, e) => { if (still || editing) return; put(v + (e.Delta > 0 ? .04 : -.04)); e.Handled = true; };
            Live(face);
            return new Widget { Place = b, View = face, Tick = () => { if (!drag) { v = LightValue(DimNow); face.InvalidateVisual(); } }, Demo = () => { v = .75; face.InvalidateVisual(); } };
        }

        // ---------------------------------------------------------------- une personne du vocal

        Widget FacePerson(BlockPlace b)
        {
            string how = Allure(b), id = Widgets.Get(b, "qui"), shown = "", under = "", sig = null; double vol = .5, glow = 0, size = 0; bool talking = false, here = false, muted = false, demo = false; DateTime set = DateTime.MinValue;
            Point mid = new Point(); var g = new Grid { Background = Brushes.Transparent }; var host = new Grid { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b); double t = Time_, r = size / 2; var green = Color.FromRgb(0x39, 0xE0, 0x8B); glow += ((talking ? 1 : 0) - glow) * (still ? 1 : .25);
                if (glow > .03) Fx.Glow(dc, mid.X, mid.Y, r * 1.8, green, .5 * glow);
                if (how == "jauge") { double rr = r * 1.24, th = r * .13; var c = muted ? Color.FromRgb(0x7A, 0x82, 0x92) : ink.A; Pen2.Arc(dc, mid.X, mid.Y, rr, -135, 270, Pen2.Round(ink.Rail, th)); if (vol > .004) Pen2.Arc(dc, mid.X, mid.Y, rr, -135, 270 * Math.Min(1, vol), Pen2.Round(muted ? Fx.B(c) : new LinearGradientBrush(ink.A, ink.B, 0), th)); var p = Pen2.At(mid.X, mid.Y, rr, -135 + 270 * Math.Min(1, vol)); Fx.Glow(dc, p.X, p.Y, th * 2.2, c, .8); dc.DrawEllipse(Brushes.White, null, p, th * .62, th * .62); }
                else for (int k = 0; k < 4; k++) { double z = Fx.Wrap(t / 2 + k / 4.0), a = here ? Math.Max(.14, .8 * glow) : .08; dc.DrawEllipse(null, new Pen(Fx.B(glow > .1 ? green : ink.A, a * (1 - z)), 2.2), mid, r * (1.04 + .62 * z), r * (1.04 + .62 * z)); }
                bool side = w > h * 1.5; double x = side ? mid.X + r * 1.6 : w / 2, tw = side ? w - x - 4 : w * .96, fs = Math.Max(10, Math.Min(22, side ? h * .2 : h * .1)), y = side ? h * .4 : h - fs * 2; var al = side ? TextAlignment.Left : TextAlignment.Center;
                Snug(dc, shown, x, y, tw, fs, here ? ink.Main : ink.Soft, ink.Bold, al); Snug(dc, under, x, y + fs * 1.15, tw, fs * .76, glow > .4 ? Fx.B(green) : ink.Soft, ink.Face, al);
            });
            g.Children.Add(face); g.Children.Add(host); g.ToolTip = "Molette : son volume pour toi. Clic droit : le baisser quelques minutes";
            Action refresh = () =>
            {
                MemberRow r = null; if (!demo) members.TryGetValue(id, out r); var m = demo ? DemoVoice()[1] : r == null ? null : r.Data; here = m != null; shown = m != null && !demo ? m.Name : Widgets.Get(b, "pn", demo ? m.Name : "Personne à choisir"); talking = here && m.Speaking; muted = r != null && r.LocalMute;
                if (here && (DateTime.Now - set).TotalSeconds > 2) vol = m.Volume / 200.0; int left = demo ? -1 : HushLeft(id);
                under = !here ? (id.Length == 0 ? "à choisir dans ses réglages" : "pas dans ton salon") : muted ? "tu ne l'entends plus" : left > 0 ? "baissé encore " + left + " min" : m.Deaf ? "casque coupé" : m.Muted ? "micro coupé" : (int)Math.Round(vol * 200) + " %" + (m.Streaming ? "  ·  en live" : "");
                double w = g.ActualWidth, h = g.ActualHeight; if (w < 10 || h < 10) return; bool side = w > h * 1.5; size = Math.Max(16, side ? Math.Min(h * .58, w * .34) : Math.Min(w * .56, h * .5)); mid = side ? new Point(size * .92, h / 2) : new Point(w / 2, size * .88);
                string want = shown + "|" + (here ? m.AvatarUrl : "") + "|" + size.ToString("0"); if (want != sig) { sig = want; host.Children.Clear(); System.Windows.Shapes.Ellipse ring; var av = Ui.Avatar(shown, here ? m.AvatarUrl : null, size, out ring); host.Children.Add(av); double aw = double.IsNaN(av.Width) ? size : av.Width, ah = double.IsNaN(av.Height) ? size : av.Height; host.Margin = new Thickness(mid.X - aw / 2, mid.Y - ah / 2, 0, 0); }
                host.Opacity = here ? 1 : .5; face.InvalidateVisual();
            };
            g.SizeChanged += (s, e) => { try { refresh(); } catch { } };
            g.MouseRightButtonUp += (s, e) => { if (editing) return; e.Handled = true; HushUser(id); };
            g.MouseWheel += (s, e) => { if (still || editing || !members.ContainsKey(id)) return; e.Handled = true; if (discord == null || !discord.CanWrite) { NeedVoiceRight(); return; } vol = Math.Max(0, Math.Min(1, vol + (e.Delta > 0 ? .025 : -.025))); set = DateTime.Now; QueueUser(id, (int)Math.Round(vol * 200), null); refresh(); };
            Live(face);
            return new Widget { Place = b, View = g, Voice = true, Bare = true, Tick = () => { demo = false; refresh(); }, Demo = () => { demo = true; refresh(); } };
        }

        // ---------------------------------------------------------------- dé, pièce, tirage, roue, réflexes

        void DrawLuck2(DrawingContext dc, double w, double h, Ink ink, string how, string what, string[] pool, int at, bool known, bool rolling, double tilt)
        {
            double t = Time_, s = Math.Min(w, h) * .7, cx = w / 2, cy = h / 2 + (rolling ? 0 : 2.5 * Math.Sin(t * 1.5)); bool neon = how == "neon"; double p = rolling ? 1 : Fx.Flicker(t);
            if (what == "liste")
            {
                bool hint = pool.Length == 0 || (!known && !rolling); string say = pool.Length == 0 ? "Roue dentée : écris les choix" : hint ? "Clique pour tirer" : pool[at]; var box = new Rect(6, 6, w - 12, h - 12); var g = Fx.Box(box, 14);
                if (neon) { foreach (var q in new[] { new[] { 11.0, .08 }, new[] { 5, .2 }, new[] { 1.8, .9 } }) dc.DrawGeometry(null, new Pen(Fx.B(q[0] < 2 ? Fx.Lighter(ink.B, .4) : ink.B, q[1] * p), q[0]), g); Fx.Neon(dc, say, w / 2, h / 2, w * .84, h * (hint ? .3 : .52), ink.A, ink.Bold, rolling ? .6 : p, hint ? 22 : 90); }
                else { dc.DrawGeometry(new LinearGradientBrush(Ink.Fade(ink.A, .34), Ink.Fade(ink.B, .12), 50), new Pen(new LinearGradientBrush(Color.FromArgb(0xB0, 255, 255, 255), Color.FromArgb(0x18, 255, 255, 255), 60), 1.4), g); Fx.Shine(dc, g, box, t, .3, 4.5); Pen2.Text(dc, say, w / 2, h / 2, w * .84, h * (hint ? .28 : .5), Brushes.White, ink.Bold, hint ? 20 : 80); }
                return;
            }
            dc.PushTransform(new RotateTransform(tilt, cx, cy)); bool coin = what == "piece"; double r = s * .54; Geometry shape = coin ? (Geometry)new EllipseGeometry(new Point(cx, cy), r, r) : Fx.Box(new Rect(cx - s / 2, cy - s / 2, s, s), s * .2); Fx.Glow(dc, cx, cy, s * .86, ink.A, neon ? .22 * p : .3);
            if (neon) foreach (var q in new[] { new[] { .1, .1 }, new[] { .055, .22 }, new[] { .018, 1 } }) dc.DrawGeometry(q[1] < 1 ? null : Fx.B(ink.A, .05), new Pen(Fx.B(q[1] < 1 ? ink.A : Fx.Lighter(ink.A, .6), q[1] * p), Math.Max(1.4, s * q[0])), shape);
            else { dc.DrawGeometry(new LinearGradientBrush(Ink.Fade(Fx.Lighter(ink.A, .25), .62), Ink.Fade(ink.B, .25), 55), new Pen(new LinearGradientBrush(Color.FromArgb(0xE0, 255, 255, 255), Color.FromArgb(0x28, 255, 255, 255), 60), Math.Max(1.2, s * .018)), shape); dc.PushClip(shape); dc.DrawEllipse(Fx.B(Colors.White, .16), null, new Point(cx - s * .1, cy - s * .45), s * .6, s * .34); dc.Pop(); Fx.Shine(dc, shape, shape.Bounds, t, .4, 4); }
            if (coin) { if (neon) Fx.Neon(dc, pool[at].ToUpper(FrC), cx, cy, r * 1.4, r * .6, ink.B, ink.Bold, p); else Pen2.Text(dc, pool[at].ToUpper(FrC), cx, cy, r * 1.35, r * .6, Brushes.White, ink.Bold); }
            else
            {
                int n = at + 1; double d = s * .25, z = s * .075; Action<double, double> pip = (x, y) => { var q = new Point(cx + x * d, cy + y * d); if (neon) Fx.Glow(dc, q.X, q.Y, z * 2.8, ink.B, .9 * p); dc.DrawEllipse(neon ? Fx.B(Fx.Lighter(ink.B, .7)) : Brushes.White, null, q, z, z); };
                if (n % 2 == 1) pip(0, 0); if (n > 1) { pip(-1, -1); pip(1, 1); } if (n > 3) { pip(1, -1); pip(-1, 1); } if (n == 6) { pip(-1, 0); pip(1, 0); }
            }
            dc.Pop();
        }

        /// <summary>Les ampoules autour de la roue : une sur deux s'allume, plus vite quand elle tourne.</summary>
        void DrawBulbs(DrawingContext dc, double cx, double cy, double r, bool turning)
        {
            int step = (int)(Time_ * (turning ? 9 : 1.8)); dc.DrawEllipse(null, new Pen(new LinearGradientBrush(Color.FromRgb(0x9A, 0x2A, 0x3A), Color.FromRgb(0x5A, 0x12, 0x22), 70), r * .13), new Point(cx, cy), r, r);
            for (int i = 0; i < 24; i++) { var p = Pen2.At(cx, cy, r, i * 15); bool on = (i + step) % 2 == 0; if (on) Fx.Glow(dc, p.X, p.Y, r * .13, Color.FromRgb(0xFF, 0xD9, 0x7A), .9); dc.DrawEllipse(Fx.B(on ? Color.FromRgb(0xFF, 0xF4, 0xCF) : Color.FromRgb(0xA8, 0x74, 0x3A)), null, p, r * .038, r * .038); }
        }

        void DrawReflex2(DrawingContext dc, double w, double h, Ink ink, string how, int step, int last, int best)
        {
            double t = Time_; bool side = w > h * 1.3; double s = side ? h : Math.Min(w, h * .66), cx = side ? h / 2 : w / 2, cy = side ? h / 2 : s / 2, r = s * .44;
            if (how == "feu")
            {
                double bw = s * .38, bh = s * .94; dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(0x2B, 0x31, 0x3E), Color.FromRgb(0x0F, 0x12, 0x1A), 0), new Pen(Fx.B(Colors.White, .16), 1.2), new Rect(cx - bw / 2, cy - bh / 2, bw, bh), bw * .3, bw * .3); Color[] c = { Color.FromRgb(0xFF, 0x45, 0x4F), Color.FromRgb(0xFF, 0xB8, 0x2E), Good5 }; int lit = step == 1 ? 0 : step == 2 ? 2 : step == 3 ? 0 : 1;
                for (int i = 0; i < 3; i++) { double y = cy + (i - 1) * bh * .3, lr = bw * .34; bool on = i == lit && (step != 0 || Fx.Wrap(t * .7) < .6); if (on) Fx.Glow(dc, cx, y, lr * 2.4, c[i], .75); dc.DrawEllipse(new RadialGradientBrush(on ? Fx.Lighter(c[i], .5) : Fx.Darker(c[i], .72), on ? c[i] : Fx.Darker(c[i], .85)) { GradientOrigin = new Point(.38, .32) }, null, new Point(cx, y), lr, lr); }
            }
            else
            {
                var a = step == 2 ? Good5 : step == 1 || step == 3 ? Color.FromRgb(0xFF, 0x4B, 0x5C) : ink.A; double z = step == 1 ? 1 + .04 * Math.Sin(t * 6) : step == 2 ? 1.06 : 1; Fx.Glow(dc, cx, cy, r * 1.25, a, step == 2 ? .8 : .3);
                for (int i = 0; i < 5; i++) dc.DrawEllipse(i % 2 == 0 ? Fx.B(a, .95) : Fx.B(Color.FromRgb(0xFB, 0xFB, 0xFD)), null, new Point(cx, cy), r * z * (1 - i * .2), r * z * (1 - i * .2)); if (step == 0) { double q = Fx.Wrap(t / 2.2); dc.DrawEllipse(null, new Pen(Fx.B(a, .8 * (1 - q)), 2), new Point(cx, cy), r * (1 + .18 * q), r * (1 + .18 * q)); }
            }
            string big = step == 1 ? "Attends…" : step == 2 ? "Clique !" : step == 3 ? "Trop tôt !" : last > 0 ? last + " ms" : "Réflexes", low = step == 1 ? "jusqu'au vert" : step == 2 ? "vite !" : step == 3 ? "Clique pour recommencer" : last > 0 ? ReflexWord(last) : "Clique pour commencer"; var tone = step == 2 ? Fx.B(Good5) : step == 1 || step == 3 ? Fx.B(Bad5) : ink.Main;
            if (side) { double x = h + 4, tw = w - x - 4; Pen2.Text(dc, big, x, h * .36, tw, h * .4, tone, ink.Bold, 54, TextAlignment.Left); Snug(dc, low, x, h * .64, tw, Math.Max(9, Math.Min(15, h * .13)), ink.Soft, ink.Bold, TextAlignment.Left); if (best > 0) Snug(dc, "Record : " + best + " ms", x, h * .82, tw, Math.Max(8, Math.Min(13, h * .11)), ink.Faint, ink.Face, TextAlignment.Left); }
            else { double y = s, lh = h - s; Pen2.Text(dc, big, w / 2, y + lh * .3, w * .94, lh * .5, tone, ink.Bold, 46); Snug(dc, low, w / 2, y + lh * .64, w * .96, Math.Max(9, Math.Min(14, lh * .18)), ink.Soft, ink.Bold, TextAlignment.Center); if (best > 0) Snug(dc, "Record : " + best + " ms", w / 2, y + lh * .87, w * .96, Math.Max(8, Math.Min(12, lh * .15)), ink.Faint, ink.Face, TextAlignment.Center); }
        }

        // ---------------------------------------------------------------- pellicule, barre de jeux

        /// <summary>La bande noire d'une pellicule, avec ses trous qui défilent.</summary>
        void DrawFilm(DrawingContext dc, double w, double h)
        {
            dc.DrawRoundedRectangle(Fx.B(Color.FromRgb(0x0B, 0x0C, 0x11), .96), null, new Rect(0, 0, w, h), 8, 8); double step = 20, off = Fx.Wrap(Time_ * .25) * step; dc.PushClip(Fx.Box(new Rect(0, 0, w, h), 8));
            for (double x = -off; x < w; x += step) foreach (double y in new[] { 4.0, h - 12 }) dc.DrawRoundedRectangle(Fx.B(Colors.White, .78), null, new Rect(x + 5, y, 10, 8), 2, 2); dc.Pop();
        }

        /// <summary>Grossit sous la souris, comme une icône de barre.</summary>
        static void Magnify(FrameworkElement el, double size, double originY)
        {
            var k = new ScaleTransform(1, 1); el.RenderTransform = k; el.RenderTransformOrigin = new Point(.5, originY);
            Action<double> go = v => { foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) k.BeginAnimation(p, new DoubleAnimation(v, TimeSpan.FromMilliseconds(150)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } }); };
            el.MouseEnter += (s, e) => { go(size); Panel.SetZIndex(el, 5); }; el.MouseLeave += (s, e) => { go(1); Panel.SetZIndex(el, 0); };
        }

        void FadeIn(FrameworkElement el) { if (still || config.Motion == "0") return; el.BeginAnimation(OpacityProperty, new DoubleAnimation(.1, 1, TimeSpan.FromMilliseconds(600))); }

        // ---------------------------------------------------------------- musique : les boutons, si on les demande

        Widget WithKeys(Widget w)
        {
            var b = w.Place; if (Widgets.Get(b, "btn") != "1") return w;
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0) };
            foreach (var k in new[] { new[] { "", "Morceau précédent", "B1" }, new[] { "", "Pause ou lecture", "B3" }, new[] { "", "Morceau suivant", "B0" } })
            {
                byte code = Convert.ToByte(k[2], 16); var bt = Ui.Button(Ui.Glyph(k[0], 14, Ui.Text), () => { if (still || editing) return; try { MediaKey(code); } catch { } }, Brushes.Transparent, Ui.Hover, 8); bt.Width = 34; bt.Height = 26; bt.ToolTip = k[1]; row.Children.Add(bt);
            }
            var d = new DockPanel(); DockPanel.SetDock(row, Dock.Bottom); d.Children.Add(row); d.Children.Add(w.View); d.SizeChanged += (s, e) => row.Visibility = d.ActualHeight < 90 ? Visibility.Collapsed : Visibility.Visible;
            w.View = d; w.Bare = true; return w;
        }
    }
}
