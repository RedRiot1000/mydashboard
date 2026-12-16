using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MyDashboard.RegieApp
{
    /// <summary>Les nouvelles présentations : le widget garde ses données, ses clics et ses réglages, seul son dessin change.</summary>
    public partial class RegieBoard
    {
        Widget BuildWidgetCore(BlockPlace b)
        {
            if (!Shows.Is(b)) return BuildWidgetPlain(b);
            switch (Blocks.KindOf(b.Id))
            {
                case Widgets.Morceau: return WithKeys(FaceMusic2(b));
                case Widgets.Lumiere: return FaceLight(b);
                case Widgets.Personne: return FacePerson(b);
            }
            var plain = BuildWidgetPlain(b); string kind = Blocks.KindOf(b.Id);
            return kind == Widgets.Note || kind == Widgets.Memo || kind == Widgets.Liste ? Skinned(plain) : Dress(plain);
        }

        /// <summary>Remplace le dessin d'un widget par celui de la présentation choisie, et l'anime.</summary>
        Widget Dress(Widget w)
        {
            var b = w.Place;
            string kind = Blocks.KindOf(b.Id), how = Shows.Of(b);
            var face = w.View as Face;
            var hits = new List<KeyValuePair<Rect, LookItem>>();
            var paint = Painter(w, kind, how, hits);
            if (paint != null)
            {
                if (face != null) face.Paint = paint;
                else
                {
                    face = new Face(paint);
                    var box = w.View as Border;
                    if (box == null) { face.ToolTip = w.View.ToolTip; w.View = face; }
                    else
                    {
                        box.Background = Brushes.Transparent; box.BorderThickness = new Thickness(0); box.Padding = new Thickness(0);
                        if (w.Keep == null) box.Child = face;
                        else
                        {
                            var g = new Grid();
                            g.RowDefinitions.Add(new RowDefinition()); g.Children.Add(face);
                            foreach (var k in w.Keep)
                            {
                                var host = k.Parent as Panel; if (host != null) host.Children.Remove(k);
                                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                                k.HorizontalAlignment = HorizontalAlignment.Center;
                                var vb = new Viewbox { Child = k, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center };   // étroit : les boutons rapetissent au lieu d'être coupés
                                g.SizeChanged += (s, e) => vb.Visibility = g.ActualHeight < 64 ? Visibility.Collapsed : Visibility.Visible;
                                Grid.SetRow(vb, g.RowDefinitions.Count - 1); g.Children.Add(vb);
                            }
                            box.Child = g;
                        }
                        w.Bare = true;
                    }
                }
                if (w.Items != null)
                {
                    Func<MouseEventArgs, LookItem> under = e => { var p = e.GetPosition(face); return hits.Where(x => x.Key.Contains(p)).Select(x => x.Value).FirstOrDefault(); };
                    face.MouseLeftButtonUp += (s, e) => { if (still || editing) return; var x = under(e); if (x == null || x.Click == null) return; e.Handled = true; x.Click(); };
                    face.MouseRightButtonUp += (s, e) => { if (still || editing) return; var x = under(e); if (x == null || x.Right == null) return; e.Handled = true; x.Right(); };
                }
                Action tick = w.Tick, demo = w.Demo;
                w.Tick = () => { if (tick != null) tick(); face.InvalidateVisual(); };
                if (demo != null) w.Demo = () => { demo(); face.InvalidateVisual(); };
            }
            if (face != null && kind != Widgets.Ciel) Live(face);   // un fond animé a déjà son propre battement
            return w;
        }

        Action<DrawingContext, double, double, Face> Painter(Widget w, string kind, string how, List<KeyValuePair<Rect, LookItem>> hits)
        {
            var b = w.Place;
            switch (kind)
            {
                case Widgets.Heure: case Widgets.Ailleurs: return ClockPaint(b, how, w.Now, w.Title);
                case Widgets.Date: return DatePaint(b, how);
                case Widgets.Rebours: return ReboursPaint(b, how);
                case Widgets.Chrono: case Widgets.Alarme: case Widgets.TempsJeu: case Widgets.Jeu: case Widgets.Debit: case Widgets.Temoin: case Widgets.Poste: case Widgets.Texte: case Widgets.Compteur:
                    return (dc, aw, ah, f) =>
                    {
                        var ink = Ink.Of(b);
                        string text = kind == Widgets.Compteur ? Widgets.Get(b, "n", "0") : kind == Widgets.Texte ? Widgets.Get(b, "nom", "Texte libre") : w.Value == null ? "" : w.Value.Text;
                        string low = kind == Widgets.Compteur ? Widgets.Get(b, "nom") : w.Caption == null ? "" : w.Caption.Text.Trim();
                        if (kind == Widgets.Compteur)
                        {
                            foreach (int side in new[] { -1, 1 })
                            {
                                double r = Math.Min(aw * .09, ah * .2), x = side < 0 ? r + 3 : aw - r - 3;
                                dc.DrawEllipse(ink.Rail, null, new Point(x, ah / 2), r, r);
                                dc.DrawLine(Pen2.Round(ink.Main, Math.Max(1.5, r * .14)), new Point(x - r * .4, ah / 2), new Point(x + r * .4, ah / 2));
                                if (side > 0) dc.DrawLine(Pen2.Round(ink.Main, Math.Max(1.5, r * .14)), new Point(x, ah / 2 - r * .4), new Point(x, ah / 2 + r * .4));
                            }
                            dc.PushTransform(new TranslateTransform(aw * .21, 0)); DrawSay(dc, aw * .58, ah, how, ink, text, low, Time_, null); dc.Pop();
                            return;
                        }
                        bool off = kind == Widgets.Alarme && Widgets.Get(b, "on") == "0";
                        if (off) dc.PushOpacity(.45);
                        if (how == "ann" && kind == Widgets.Chrono) DrawStopwatch(dc, aw, ah, ink, b, text, low);
                        else if (how == "cloche") DrawBell(dc, aw, ah, ink, text, low, off);
                        else if (how == "flux") DrawFlow(dc, aw, ah, ink, text);
                        else if (how == "voy") DrawLamp(dc, aw, ah, ink, text, low, text.StartsWith("All"));
                        else DrawSay(dc, aw, ah, how, ink, kind == Widgets.Debit && aw < ah * 6 ? text.Replace("   ", "\n") : text, low, Time_, null);
                        if (off) dc.Pop();
                    };
                case Widgets.Mois: return MonthPaint(b, how);
                case Widgets.Lune: return MoonPaint(b, how);
                case Widgets.Soleil: return SunPaint(b, how);
                case Widgets.Pomodoro: return PomoPaint(b, how);
                case Widgets.Rappel: return NudgePaint(b, how);
                case Widgets.Habitude: return HabitPaint(b, how);
                case Widgets.Score: return ScorePaint(b, how);
                case Widgets.Anniv: if (how == "gat") return CakePaint(w); break;
                case Widgets.Prix: return PricePaint(w, how);
                case Widgets.SemaineJeu: return WeekPaint(w, how);
                case Widgets.Derniere: return LastPaint(w, how);
                case Widgets.Msgs: if (how == "chat") return ChatPaint(w); break;
                case Widgets.Serveur: return ServerPaint(w, how);
            }
            if (w.Items == null) return null;
            return (dc, aw, ah, f) => { hits.Clear(); DrawItems(dc, aw, ah, how, Ink.Of(b), w.Title ?? "", w.Items(), w.Empty ?? "Rien pour l'instant", Time_, hits); };
        }

        // ---------------------------------------------------------------- un texte et sa légende

        static Brush Flowing(Color a, Color b, double t, double w)
        {
            var g = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, SpreadMethod = GradientSpreadMethod.Reflect, StartPoint = new Point(-w * Fx.Wrap(t * .12) * 2, 0), EndPoint = new Point(-w * Fx.Wrap(t * .12) * 2 + w, w * .25) };
            g.GradientStops.Add(new GradientStop(a, 0)); g.GradientStops.Add(new GradientStop(Fx.Spin(b, 34), .55)); g.GradientStops.Add(new GradientStop(Fx.Spin(a, -40), 1));
            return g;
        }

        /// <summary>Un texte mis en scène : néon, dégradé qui coule, halo, volets, points lumineux ou hologramme.</summary>
        static void DrawSay(DrawingContext dc, double w, double h, string how, Ink ink, string text, string label, double t, Color? alert)
        {
            if (alert != null) { ink.A = alert.Value; ink.B = Fx.Lighter(alert.Value, .25); }
            double low = string.IsNullOrEmpty(label) || h < 34 ? 0 : Math.Min(26, h * .22);
            var lines = (text ?? "").Replace("\r", "").Split('\n').Where(x => x.Trim().Length > 0).Take(5).ToArray();
            if (lines.Length == 0) lines = new[] { "—" };
            double body = h - low, lh = body / lines.Length;
            for (int i = 0; i < lines.Length; i++)
            {
                double cy = lh * (i + .5); string s = lines[i];
                switch (how)
                {
                    case "neon":
                        double p = Fx.Flicker(t, i);
                        Fx.Glow(dc, w / 2, cy, Math.Min(w, lh) * .5, ink.A, .2 * p);
                        Fx.Neon(dc, s, w / 2, cy, w * .9, lh * .82, i % 2 == 0 ? ink.A : ink.B, ink.Bold, p);
                        break;
                    case "deg": Pen2.Text(dc, s, w / 2, cy, w * .96, lh * 1.06, Flowing(ink.A, ink.B, t, Math.Max(40, w)), ink.Bold); break;
                    case "halo":
                        // les taches restent dans le cadre : pas de bord net quand le widget n'a pas de carte
                        for (int k = 0; k < 3 && i == 0; k++)
                        {
                            double a = t * (.35 + k * .12) + k * 2.1, rx = Math.Min(w * .37, body), ry = Math.Min(body * .37, w); var c = k == 1 ? ink.B : k == 2 ? Fx.Spin(ink.A, 40) : ink.A;
                            dc.DrawEllipse(new RadialGradientBrush(new GradientStopCollection { new GradientStop(Ink.Fade(c, .5), 0), new GradientStop(Ink.Fade(c, .2), .5), new GradientStop(Ink.Fade(c, 0), 1) }), null, new Point(w / 2 + Math.Cos(a) * w * .12, body / 2 + Math.Sin(a) * body * .12), rx, ry);
                        }
                        Pen2.Text(dc, s, w / 2, cy, w * .9, lh * .9, ink.Main, ink.Bold);
                        break;
                    case "volets": Fx.Flaps(dc, s, w / 2, cy, w * .98, lh * .9, ink.Bold, Brushes.White, t + i * 3); break;
                    case "mat": Fx.Matrix(dc, s.Length > 22 ? s.Substring(0, 21) + "…" : s, w / 2, cy, w * .98, lh * .8, ink.A, ink.B, ink.Rail, t); break;
                    default:
                        // un faisceau qui vient du bas, le texte en lignes de balayage
                        if (i == lines.Length - 1) dc.DrawGeometry(new LinearGradientBrush(Ink.Fade(ink.A, 0), Ink.Fade(ink.A, .34), 90), null, Fx.Poly(new[] { new Point(w * .04, 0), new Point(w * .96, 0), new Point(w * .62, body), new Point(w * .38, body) }));
                        double jump = Fx.Dice((int)(t * 6)) > .93 ? 2.5 : 0, slide = .9 + 1.1 * Math.Abs(Math.Sin(t * .9));
                        Pen2.Text(dc, s, w / 2 - slide, cy, w * .86, lh * .84, Fx.B(Fx.Spin(ink.A, -60), .5), ink.Bold);
                        Pen2.Text(dc, s, w / 2 + slide + jump, cy, w * .86, lh * .84, Fx.B(Fx.Spin(ink.A, 60), .5), ink.Bold);
                        Pen2.Text(dc, s, w / 2, cy, w * .86, lh * .84, Fx.B(Fx.Lighter(ink.A, .6), .9), ink.Bold);
                        for (double y = lh * i + Fx.Wrap(t * .8) * 4; y < lh * (i + 1); y += 4) dc.DrawRectangle(Fx.B(Colors.Black, .2), null, new Rect(0, y, w, 1.3));
                        break;
                }
            }
            if (low > 0) Snug(dc, label, w / 2, h - low * .55, w * .96, Math.Min(15, low * .62), ink.Soft, ink.Bold, TextAlignment.Center);
        }

        static void DrawCup(DrawingContext dc, double x, double y, double s, int i, double t)
        {
            var c = i == 0 ? Color.FromRgb(0xFF, 0xC8, 0x3D) : i == 1 ? Color.FromRgb(0xC9, 0xD3, 0xE2) : i == 2 ? Color.FromRgb(0xDE, 0x92, 0x56) : Color.FromRgb(0x8C, 0xB8, 0xFF); Fx.Glow(dc, x, y, s * .8, c, .25 + .25 * Fx.Breath(t + i, 3));
            var gold = new LinearGradientBrush(Fx.Lighter(c, .45), Fx.Darker(c, .25), 40); var ear = Pen2.Round(gold, s * .07); dc.DrawEllipse(null, ear, new Point(x - s * .27, y - s * .22), s * .13, s * .14); dc.DrawEllipse(null, ear, new Point(x + s * .27, y - s * .22), s * .13, s * .14);
            var g = new StreamGeometry(); using (var k = g.Open()) { k.BeginFigure(new Point(x - s * .28, y - s * .42), true, true); k.LineTo(new Point(x + s * .28, y - s * .42), true, true); k.BezierTo(new Point(x + s * .28, y), new Point(x + s * .12, y + s * .1), new Point(x, y + s * .12), true, true); k.BezierTo(new Point(x - s * .12, y + s * .1), new Point(x - s * .28, y), new Point(x - s * .28, y - s * .42), true, true); }
            dc.DrawRectangle(gold, null, new Rect(x - s * .045, y + s * .08, s * .09, s * .22)); dc.DrawRoundedRectangle(gold, null, new Rect(x - s * .22, y + s * .28, s * .44, s * .12), s * .04, s * .04); dc.DrawGeometry(gold, null, g);
        }

        static void DrawStopwatch(DrawingContext dc, double w, double h, Ink ink, BlockPlace b, string text, string low)
        {
            double cx = w / 2, cy = h / 2, r = Math.Min(w, h) / 2 - 3, secs = Stopwatches.Elapsed(b, DateTime.Now);
            for (int i = 0; i < 60; i++) dc.DrawLine(Pen2.Round(i <= secs % 60 ? Fx.B(Ink.Mix(ink.A, ink.B, i / 60.0)) : ink.Rail, Math.Max(1.2, r * .03)), Pen2.At(cx, cy, r * .88, i * 6), Pen2.At(cx, cy, r * (i % 5 == 0 ? 1 : .96), i * 6));
            var p = Pen2.At(cx, cy, r * .8, secs % 60 * 6);
            Fx.Glow(dc, p.X, p.Y, r * .17, ink.A, .9); dc.DrawEllipse(Brushes.White, null, p, Math.Max(1.6, r * .032), Math.Max(1.6, r * .032));
            Pen2.Text(dc, text, cx, cy, r * 1.4, r * .6, ink.Main, ink.Bold);
            Pen2.Text(dc, low, cx, cy + r * .42, r, r * .22, ink.Soft, ink.Face, 15);
        }

        void DrawBell(DrawingContext dc, double w, double h, Ink ink, string text, string low, bool off)
        {
            bool side = w > h * 1.3;
            double s = side ? Math.Min(h * .86, w * .36) : Math.Min(w * .6, h * .5), cx = side ? s * .56 : w / 2, cy = side ? h / 2 : s * .54, t = Time_;
            double swing = off ? 0 : 11 * Math.Sin(t * 9) * Math.Pow(Math.Max(0, Math.Sin(t * 1.1)), 4);
            if (!off) Fx.Glow(dc, cx, cy, s * .62, ink.A, .34);
            dc.PushTransform(new RotateTransform(swing, cx, cy - s * .4));
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(cx - s * .36, cy + s * .24), true, true);
                c.BezierTo(new Point(cx - s * .22, cy + s * .08), new Point(cx - s * .3, cy - s * .34), new Point(cx, cy - s * .34), true, true);
                c.BezierTo(new Point(cx + s * .3, cy - s * .34), new Point(cx + s * .22, cy + s * .08), new Point(cx + s * .36, cy + s * .24), true, true);
            }
            dc.DrawEllipse(new SolidColorBrush(ink.B), null, new Point(cx - swing * s * .004, cy + s * .29), s * .085, s * .085);
            dc.DrawEllipse(new SolidColorBrush(ink.A), null, new Point(cx, cy - s * .36), s * .05, s * .05);
            dc.DrawGeometry(new LinearGradientBrush(Fx.Lighter(ink.A, .3), ink.B, 60), null, g);
            dc.Pop();
            if (side) { double x = cx + s * .52, f1 = Pen2.Text(dc, text, x, h * .42, w - x - 3, h * .56, ink.Main, ink.Bold, 90, TextAlignment.Left); Snug(dc, low, x, h * .78, w - x - 3, Math.Max(9, Math.Min(15, f1 * .4)), ink.Soft, ink.Face, TextAlignment.Left); }
            else { Pen2.Text(dc, text, w / 2, h * .7, w * .92, h * .28, ink.Main, ink.Bold); Snug(dc, low, w / 2, h * .9, w * .95, Math.Max(9, Math.Min(14, h * .09)), ink.Soft, ink.Face, TextAlignment.Center); }
        }

        /// <summary>Le débit en deux courants de points : ce qui descend, ce qui monte.</summary>
        void DrawFlow(DrawingContext dc, double w, double h, Ink ink, string text)
        {
            var parts = text.Split(new[] { "   " }, StringSplitOptions.RemoveEmptyEntries);
            double t = Time_;
            for (int k = 0; k < 2; k++)
            {
                double cy = h * (.27 + .46 * k), v = k < parts.Length ? Number(parts[k]) : 0; if (double.IsNaN(v)) v = 0;
                if (k < parts.Length && parts[k].Contains("kb")) v /= 1000;
                var c = k == 0 ? ink.A : Fx.Spin(ink.B, 60);
                double pace = .12 + .5 * Math.Min(1, Math.Log10(1 + v) / 2.6);
                dc.DrawRoundedRectangle(Fx.B(c, .1), null, new Rect(0, cy - h * .2, w, h * .4), h * .1, h * .1);
                dc.PushClip(Fx.Box(new Rect(0, cy - h * .2, w, h * .4), h * .1));
                for (int i = 0; i < 26; i++)
                {
                    double x = Fx.Wrap(Fx.Dice(i + k * 50) + (k == 0 ? -1 : 1) * t * pace * (.6 + .8 * Fx.Dice(i + 90))), y = cy + (Fx.Dice(i + 200 + k * 9) - .5) * h * .34, len = w * .1 * (.4 + pace);
                    dc.DrawLine(Pen2.Round(new LinearGradientBrush(Ink.Fade(c, k == 0 ? .8 : 0), Ink.Fade(c, k == 0 ? 0 : .8), 0), 1.8), new Point(x * (w + len) - len, y), new Point(x * (w + len), y + .01));
                }
                dc.Pop();
                Pen2.Text(dc, k < parts.Length ? parts[k] : "…", w / 2, cy, w * .88, h * .28, ink.Main, ink.Bold, 60);
            }
        }

        void DrawLamp(DrawingContext dc, double w, double h, Ink ink, string text, string low, bool on)
        {
            bool side = w > h * 1.4;
            double r = side ? h * .3 : Math.Min(w * .3, h * .26), cx = side ? h * .48 : w / 2, cy = side ? h / 2 : h * .34, k = on ? .6 + .4 * Fx.Breath(Time_, 2.6) : 0;
            var c = on ? Color.FromRgb(0x39, 0xE0, 0x8B) : Color.FromRgb(0x5A, 0x63, 0x76);
            if (on) { Fx.Glow(dc, cx, cy, r * 1.6, c, .55 * k); double z = Fx.Wrap(Time_ / 2.6); dc.DrawEllipse(null, new Pen(Fx.B(c, .6 * (1 - z)), 2), new Point(cx, cy), r * (1 + .55 * z), r * (1 + .55 * z)); }
            dc.DrawEllipse(new LinearGradientBrush(Color.FromRgb(0x3A, 0x42, 0x54), Color.FromRgb(0x12, 0x16, 0x20), 90), null, new Point(cx, cy), r, r);
            dc.DrawEllipse(new RadialGradientBrush(Fx.Lighter(c, .5), Fx.Darker(c, on ? .1 : .5)) { GradientOrigin = new Point(.36, .3) }, null, new Point(cx, cy), r * .78, r * .78);
            if (side) { double x = cx + r * 1.5, f1 = Pen2.Text(dc, text, x, h * .4, w - x - 4, h * .46, ink.Main, ink.Bold, 60, TextAlignment.Left); Snug(dc, low, x, h * .72, w - x - 4, Math.Max(9, Math.Min(14, f1 * .5)), ink.Soft, ink.Face, TextAlignment.Left); }
            else { Pen2.Text(dc, text, w / 2, h * .74, w * .92, h * .24, ink.Main, ink.Bold, 50); Snug(dc, low, w / 2, h * .92, w * .96, Math.Max(9, Math.Min(13, h * .09)), ink.Soft, ink.Face, TextAlignment.Center); }
        }

        // ---------------------------------------------------------------- une liste

        static Typeface Mono_ = new Typeface(new FontFamily("Cascadia Mono, Consolas"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        static void DrawItems(DrawingContext dc, double w, double h, string how, Ink ink, string title, List<LookItem> l, string empty, double t, List<KeyValuePair<Rect, LookItem>> hits)
        {
            double head = title.Length == 0 || h < 60 ? 0 : how == "con" || how == "gare" ? 0 : Head5(dc, ink, title, w, h), hh = h - head;
            if (l == null || l.Count == 0) { Pen2.Text(dc, l == null ? "…" : empty, w / 2, head + hh / 2, w * .94, Math.Min(hh * .5, 40), ink.Faint, ink.Face, 14); return; }
            if (hh < 34 || w < 40)
            {
                // trop petit pour un dessin : le premier, en toutes lettres
                Pen2.Text(dc, l[0].Name + (l[0].Value.Length > 0 ? "  " + l[0].Value : ""), w / 2, head + hh / 2, w * .96, hh * .9, ink.Main, ink.Bold, 16);
                if (l[0].Click != null || l[0].Right != null) hits.Add(new KeyValuePair<Rect, LookItem>(new Rect(0, 0, w, h), l[0]));
                return;
            }
            if (how == "col" && hh < 72) how = "tube";   // trop bas pour des colonnes
            Func<int, int, Color> tone = (i, n) => l[i].Tint ?? Ink.Mix(ink.A, Fx.Spin(ink.B, 40), n < 2 ? 0 : i / (n - 1.0));
            Action<int, Rect> hit = (i, r) => { if (l[i].Click != null || l[i].Right != null) hits.Add(new KeyValuePair<Rect, LookItem>(r, l[i])); };
            double max = Math.Max(1e-6, l.Max(x => x.Share)), all1 = max <= 1 ? 1 : max;   // une part de 0 à 1, ou une quantité comparée à la plus grande
            if (how == "pod")
            {
                int n = Math.Min(3, l.Count); int[] seat = { 1, 0, 2 }; double[] tall = { 1, .74, .55 };
                double cw = w / 3, text = Math.Max(12, Math.Min(22, Math.Min(hh * .12, cw * .16))), full = hh - text * 2.4;
                for (int i = 0; i < n; i++)
                {
                    double x = cw * seat[i], bh = full * tall[i], y = h - bh; var c = i == 0 ? Color.FromRgb(0xFF, 0xC8, 0x3D) : i == 1 ? Color.FromRgb(0xC4, 0xCE, 0xDD) : Color.FromRgb(0xD8, 0x8A, 0x4E);
                    var r = new Rect(x + cw * .06, y, cw * .88, bh + 14);
                    if (i == 0) Fx.Glow(dc, x + cw / 2, y, cw * .8, c, .2 + .22 * Fx.Breath(t, 3));
                    dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
                    dc.DrawRoundedRectangle(new LinearGradientBrush(Ink.Fade(c, .95), Ink.Fade(Fx.Darker(c, .55), .55), 90), null, r, 9, 9);
                    if (i == 0) Fx.Shine(dc, Fx.Box(r, 9), r, t, .4);
                    dc.Pop();
                    Pen2.Text(dc, (i + 1).ToString(), x + cw / 2, y + Math.Min(bh / 2, cw * .4), cw * .5, Math.Min(bh * .8, cw * .55), Fx.B(Color.FromRgb(0x14, 0x12, 0x10), .72), ink.Bold);
                    Snug(dc, l[i].Name, x + cw / 2, y - text * 1.62, cw * .98, text * .86, ink.Main, ink.Bold, TextAlignment.Center);
                    Snug(dc, l[i].Value, x + cw / 2, y - text * .62, cw * .98, text * .72, ink.Soft, ink.Face, TextAlignment.Center);
                    hit(i, r);
                }
                return;
            }
            if (how == "bul")
            {
                int n = Math.Min(9, l.Count);
                var at = new List<double[]>();
                for (int i = 0; i < n; i++)
                {
                    double r = .34 + .66 * Math.Sqrt(Math.Max(0, l[i].Share / max)); double[] best = null;
                    if (i == 0) best = new[] { 0.0, 0, r };
                    for (double d = r; best == null; d += .12)
                        for (int a = 0; a < 24; a++)
                        {
                            double an = a * Math.PI / 12 + i, x = Math.Cos(an) * d * Math.Min(1.8, Math.Max(.8, w / hh)), y = Math.Sin(an) * d;
                            if (at.All(q => Math.Sqrt((q[0] - x) * (q[0] - x) + (q[1] - y) * (q[1] - y)) > q[2] + r + .05)) { best = new[] { x, y, r }; break; }
                        }
                    at.Add(best);
                }
                double x0 = at.Min(q => q[0] - q[2]), x1 = at.Max(q => q[0] + q[2]), y0 = at.Min(q => q[1] - q[2]), y1 = at.Max(q => q[1] + q[2]), k = Math.Min((w - 8) / (x1 - x0), (hh - 8) / (y1 - y0));
                for (int i = 0; i < n; i++)
                {
                    double r = at[i][2] * k * .97, x = w / 2 + (at[i][0] - (x0 + x1) / 2) * k, y = head + hh / 2 + (at[i][1] - (y0 + y1) / 2) * k + Math.Min(3, r * .06) * Math.Sin(t * 1.2 + i * 1.9); var c = tone(i, n);
                    dc.DrawEllipse(new RadialGradientBrush(Ink.Fade(Fx.Lighter(c, .25), .95), Ink.Fade(Fx.Darker(c, .35), .85)) { GradientOrigin = new Point(.34, .28), Center = new Point(.45, .42), RadiusX = .62, RadiusY = .62 }, new Pen(Fx.B(Fx.Lighter(c, .5), .5), 1), new Point(x, y), r, r);
                    dc.DrawEllipse(Fx.B(Colors.White, .2), null, new Point(x - r * .34, y - r * .5), r * .24, r * .13);
                    if (r > 15) Pen2.Text(dc, l[i].Name, x, y - r * .1, r * 1.72, r * .5, Brushes.White, ink.Bold, 22);
                    if (r > 22) Pen2.Text(dc, l[i].Value, x, y + r * .36, r * 1.2, r * .32, Fx.B(Colors.White, .85), ink.Face, 15);
                    hit(i, new Rect(x - r, y - r, r * 2, r * 2));
                }
                return;
            }
            if (how == "cer")
            {
                bool side = w > hh * 1.25; int n = Math.Min(6, l.Count);
                double box = side ? Math.Min(hh, w * .5) : Math.Min(w, hh * .62), r = box / 2 - 3, cx = side ? box / 2 : w / 2, cy = head + (side ? hh / 2 : box / 2), th = Math.Min(r * .16, r * .82 / n * .62);
                double lh = side ? Math.Min(30, hh / n) : Math.Min(34, (hh - box) / Math.Max(1, n)), top = side ? cy - lh * n / 2 : head + box, x = side ? box + 10 : 6, fs = Math.Max(9.5, Math.Min(15, lh * .58));
                for (int i = 0; i < n; i++)
                {
                    var c = tone(i, n); double rr = r - th * .7 - i * th * 1.5, share = Math.Max(.01, l[i].Share / all1 * (max > 1 ? .96 : 1));
                    if (rr > 2)
                    {
                        Pen2.Gauge(dc, cx, cy, rr, th, 0, 360, share, new LinearGradientBrush(c, Fx.Lighter(c, .35), 45), c, Fx.B(c, .15));
                        var p = Pen2.At(cx, cy, rr, Fx.Wrap(t * .12 + i * .13) * 360 * share); dc.DrawEllipse(Fx.B(Colors.White, .7), null, p, th * .24, th * .24);
                    }
                    if (lh < 9) continue;
                    double y = top + lh * (i + .5);
                    dc.DrawEllipse(Fx.B(c), null, new Point(x + fs * .3, y), fs * .28, fs * .28);
                    double vw = Math.Min((w - x) * .42, fs * Math.Max(3, l[i].Value.Length) * .62 + 6);
                    Snug(dc, l[i].Name, x + fs, y, w - x - fs - vw - 4, fs, ink.Main, ink.Face, TextAlignment.Left);
                    Snug(dc, l[i].Value, w - 3, y, vw, fs * .9, ink.Soft, ink.Bold, TextAlignment.Right);
                    hit(i, new Rect(x, y - lh / 2, w - x, lh));
                }
                return;
            }
            if (how == "col")
            {
                int n = Math.Min(l.Count, Math.Max(1, (int)(w / 50))); double cw = w / n, fs = Math.Max(10, Math.Min(14, cw * .2)), y0 = head + fs * 1.7, full = h - y0 - fs * 1.8;
                for (int i = 0; i < n; i++)
                {
                    var c = tone(i, n); double v = Math.Max(4, full * l[i].Share / all1), x = cw * i + cw * .16, bw = cw * .68; var r = new Rect(x, y0 + full - v, bw, v); double rad = Math.Min(bw * .25, 9);
                    dc.DrawRoundedRectangle(ink.Rail, null, new Rect(x, y0, bw, full), rad, rad);
                    Fx.Water(dc, Fx.Box(new Rect(x, y0, bw, full), rad), new Rect(x, y0, bw, full), v / full, t + i * 2, c, Fx.Lighter(c, .2));
                    Snug(dc, l[i].Value, cw * (i + .5), r.Y - fs * .8, cw * 1.02, fs * .88, ink.Main, ink.Bold, TextAlignment.Center);
                    Snug(dc, l[i].Name, cw * (i + .5), h - fs * .75, cw * .98, fs * .88, ink.Soft, ink.Face, TextAlignment.Center);
                    hit(i, new Rect(cw * i, head, cw, hh));
                }
                return;
            }
            if (how == "tube")
            {
                int n = Math.Min(l.Count, Math.Max(1, (int)(hh / 30))); double rh = hh / n, fs = Math.Max(9, Math.Min(16, rh * .36)), th = Math.Max(3, Math.Min(9, rh * .16));
                for (int i = 0; i < n; i++)
                {
                    var c = tone(i, n); double y = head + rh * i + rh * .34, yb = y + fs * .62 + th * 1.6, x0 = 4 + th, x1 = w - 4 - th, share = Math.Min(1, l[i].Share / all1), xe = x0 + (x1 - x0) * share, p = Fx.Flicker(t, i + 5);
                    Snug(dc, l[i].Name, 3, y, w * .64, fs, ink.Main, ink.Bold, TextAlignment.Left); Snug(dc, l[i].Value, w - 3, y, w * .34, fs * .9, Fx.B(Fx.Lighter(c, .45)), ink.Bold, TextAlignment.Right);
                    dc.DrawLine(Pen2.Round(ink.Rail, th), new Point(x0, yb), new Point(x1, yb));
                    if (share > .01)
                    {
                        foreach (var z in new[] { new[] { 3.6, .1 }, new[] { 2.1, .2 }, new[] { 1, .9 } }) dc.DrawLine(Pen2.Round(Fx.B(c, z[1] * p), th * z[0]), new Point(x0, yb), new Point(xe, yb + .01));
                        dc.DrawLine(Pen2.Round(Fx.B(Colors.White, .85 * p), th * .34), new Point(x0, yb), new Point(xe, yb + .01));
                        double go = x0 + (xe - x0) * Fx.Wrap(t * .3 + i * .17); Fx.Glow(dc, go, yb, th * 2.4, Colors.White, .5);
                    }
                    hit(i, new Rect(0, head + rh * i, w, rh));
                }
                return;
            }
            if (how == "car")
            {
                int n = Math.Min(l.Count, 12), i = (int)(t / 4.5) % n; double k = Math.Min(1, Fx.Wrap(t / 4.5) * 4.5 / .5), e = 1 - Math.Pow(1 - k, 3); if (n < 2) e = 1;
                double dots = n > 1 ? 14 : 0, body = hh - dots;
                dc.PushClip(new RectangleGeometry(new Rect(0, head, w, body)));
                for (int pass = n > 1 && e < 1 ? 0 : 1; pass < 2; pass++)
                {
                    int q = pass == 0 ? (i + n - 1) % n : i; double dx = pass == 0 ? -w * e : w * (1 - e); var it = l[q]; var c = tone(q, n);
                    dc.PushTransform(new TranslateTransform(dx, 0)); dc.PushOpacity(pass == 0 ? 1 - e : e);
                    Fx.Glow(dc, w * .5, head + body * .5, Math.Min(w, body * 1.6) * .55, c, .3);
                    bool more = it.Sub.Length > 0 || it.When.Length > 0, val = it.Value.Length > 0;
                    Pen2.Text(dc, it.Name, w / 2, head + body * (val && more ? .22 : val || more ? .3 : .5), w * .94, body * (val ? .28 : .42), ink.Main, ink.Bold, 34);
                    if (val) Pen2.Text(dc, it.Value, w / 2, head + body * (more ? .54 : .68), w * .9, body * .42, Flowing(Fx.Lighter(c, .2), c, t, w), ink.Bold, 64);
                    if (more) Snug(dc, it.Sub + (it.Sub.Length > 0 && it.When.Length > 0 ? "  ·  " : "") + it.When, w / 2, head + body * (val ? .85 : .72), w * .96, Math.Max(9, Math.Min(16, body * .13)), ink.Soft, ink.Face, TextAlignment.Center);
                    dc.Pop(); dc.Pop();
                }
                dc.Pop();
                for (int d = 0; d < n && n > 1; d++) { bool on = d == i; double x = w / 2 + (d - (n - 1) / 2.0) * 13; dc.DrawRoundedRectangle(on ? Fx.B(ink.A) : ink.Rail, null, new Rect(x - (on ? 5 : 2.5), h - 9, on ? 10 : 5, 5), 2.5, 2.5); }
                hit(i, new Rect(0, head, w, hh));
                return;
            }
            if (how == "gare" || how == "con")
            {
                bool term = how == "con"; var board = new Rect(0, 0, w, h);
                dc.DrawRoundedRectangle(term ? Fx.B(Color.FromRgb(0x07, 0x0C, 0x0A), .94) : new LinearGradientBrush(Color.FromRgb(0x1B, 0x1F, 0x29), Color.FromRgb(0x0B, 0x0D, 0x13), 90), new Pen(Fx.B(term ? ink.A : Colors.White, term ? .35 : .1), 1), board, 11, 11);
                int n = Math.Min(l.Count, Math.Max(1, (int)((h - 16) / (term ? 21 : 27)) - (title.Length > 0 ? 1 : 0))), rows = n + (title.Length > 0 ? 1 : 0); double rh = (h - 12) / Math.Max(rows, 3), fs = Math.Max(8, Math.Min(term ? 15 : 17, rh * (term ? .52 : .46))); int left = term ? (int)(t * 45) : int.MaxValue;
                var green = Fx.Lighter(ink.A, .35); int flip = (int)(t * .7) % (n + 3); double fk = Fx.Wrap(t * .7), y0 = 6 + rh / 2;
                if (title.Length > 0) { Snug(dc, term ? "$ " + title.ToLower() : title.ToUpper(), 11, y0, w - 22, fs * (term ? 1 : .74), term ? Fx.B(green, .6) : Fx.B(Color.FromRgb(0xFF, 0xC4, 0x3C), .75), term ? Mono_ : ink.Bold, TextAlignment.Left); y0 += rh; }
                for (int i = 0; i < n; i++, y0 += rh)
                {
                    string a = term ? "> " + l[i].Name : l[i].Name.ToUpper(), v = l[i].Value.Length > 0 ? l[i].Value : l[i].When, sub = term && l[i].Sub.Length > 0 ? "  " + l[i].Sub : "";
                    if (term) { string s = a + sub; if (left < s.Length) s = left <= 0 ? "" : s.Substring(0, left); left -= a.Length + sub.Length; a = s; if (left < 0) v = ""; }
                    else dc.DrawRoundedRectangle(Fx.B(Colors.White, .045), null, new Rect(6, y0 - rh * .44, w - 12, rh * .88), 5, 5);
                    double vw = v.Length == 0 ? 0 : Math.Min(w * .4, fs * v.Length * .64 + 10); double squash = !term && flip == i ? Math.Abs(1 - 2 * fk) : 1;
                    if (squash < 1) dc.PushTransform(new ScaleTransform(1, Math.Max(.05, squash), 0, y0));
                    Snug(dc, a, 12, y0, w - vw - 26, fs, term ? Fx.B(l[i].Tint ?? green) : Fx.B(Color.FromRgb(0xF6, 0xF1, 0xE2)), term ? Mono_ : ink.Bold, TextAlignment.Left);
                    Snug(dc, v, w - 12, y0, vw, fs * .94, term ? Fx.B(Fx.Lighter(ink.B, .4), .9) : Fx.B(Color.FromRgb(0xFF, 0xC4, 0x3C)), term ? Mono_ : ink.Bold, TextAlignment.Right);
                    if (squash < 1) dc.Pop();
                    if (!term) dc.DrawRectangle(Fx.B(Colors.Black, .55), null, new Rect(6, y0 - .6, w - 12, 1.2));
                    hit(i, new Rect(0, y0 - rh / 2, w, rh));
                }
                if (term)
                {
                    if (Fx.Wrap(t) < .55 && y0 < h) dc.DrawRectangle(Fx.B(green), null, new Rect(13, y0 - fs * .5, fs * .52, fs));
                    for (double y = Fx.Wrap(t * .6) * 4; y < h; y += 4) dc.DrawRectangle(Fx.B(Colors.Black, .18), null, new Rect(1, y, w - 2, 1.2));
                }
                return;
            }
            if (how == "fil")
            {
                int n = Math.Min(l.Count, Math.Max(1, (int)(hh / 38))); double rh = Math.Min(64, hh / n), x = 12, fs = Math.Max(9, Math.Min(15, rh * .32)), y1 = head + rh * n - rh * .5, y00 = head + rh * .5, run = y00 + (y1 - y00) * Fx.Wrap(t / 4.2);
                if (n > 1)
                {
                    dc.DrawLine(Pen2.Round(new LinearGradientBrush(Ink.Fade(ink.A, .75), Ink.Fade(ink.B, .15), 90), 2.4), new Point(x, y00), new Point(x + .01, y1));
                    Fx.Glow(dc, x, run, 11, ink.A, .9); dc.DrawEllipse(Brushes.White, null, new Point(x, run), 2, 2);
                }
                for (int i = 0; i < n; i++)
                {
                    double y = head + rh * (i + .5), near = n < 2 ? Fx.Breath(t, 2.4) : Math.Max(0, 1 - Math.Abs(run - y) / (rh * .6)); var c = tone(i, n); bool two = l[i].Sub.Length > 0 && rh > 30;
                    Fx.Glow(dc, x, y, 9 + 8 * near, c, .35 + .5 * near);
                    dc.DrawEllipse(Fx.B(Fx.Darker(c, .6)), new Pen(Fx.B(Fx.Lighter(c, .2 + .5 * near)), 2), new Point(x, y), 4.6, 4.6);
                    string v = l[i].Value.Length > 0 ? l[i].Value : l[i].When; double vw = v.Length == 0 ? 0 : Math.Min(w * .36, fs * v.Length * .56 + 8);
                    Snug(dc, l[i].Name, x + 16, two ? y - fs * .58 : y, w - x - 22 - vw, fs, ink.Main, ink.Bold, TextAlignment.Left);
                    if (two) Snug(dc, l[i].Sub, x + 16, y + fs * .68, w - x - 20, fs * .84, ink.Soft, ink.Face, TextAlignment.Left);
                    Snug(dc, v, w - 3, two ? y - fs * .58 : y, vw, fs * .84, ink.Faint, ink.Bold, TextAlignment.Right);
                    hit(i, new Rect(0, y - rh / 2, w, rh));
                }
                return;
            }
            // tuiles, voyants et trophées
            {
                int cols = Math.Max(1, Math.Min(4, (int)Math.Round(w / 165))), rows = Math.Max(1, (int)(hh / 46)), n = Math.Min(l.Count, cols * rows); rows = Math.Max(1, (n + cols - 1) / cols);
                double cw = w / cols, ch = Math.Min(78, hh / rows), fs = Math.Max(9, Math.Min(15, ch * .25));
                for (int i = 0; i < n; i++)
                {
                    var c = tone(i, n); var r = new Rect(i % cols * cw + 3, head + i / cols * ch + 3, cw - 6, ch - 6); double beat = Fx.Breath(t + i * .7, 2.8); bool lamp = how == "voy"; double lx = r.X + (lamp ? 18 : 0);
                    dc.DrawRoundedRectangle(new LinearGradientBrush(Ink.Fade(c, .26), Ink.Fade(c, .08), 20), new Pen(Fx.B(c, .2 + .3 * beat), 1), r, 10, 10);
                    Fx.Shine(dc, Fx.Box(r, 10), r, t - i * .45, .16, 6);
                    if (how == "tro") DrawCup(dc, r.X + 20, r.Y + r.Height / 2, Math.Min(30, r.Height * .7), i, t);
                    else if (lamp) { Fx.Glow(dc, lx, r.Y + r.Height / 2, 15, c, .3 + .6 * beat); dc.DrawEllipse(new RadialGradientBrush(Fx.Lighter(c, .7), c), null, new Point(lx, r.Y + r.Height / 2), 5.5, 5.5); }
                    else dc.DrawRoundedRectangle(Fx.B(c, .7 + .3 * beat), null, new Rect(r.X, r.Y + r.Height * .24, 3, r.Height * .52), 1.5, 1.5);
                    string v = l[i].Value.Length > 0 ? l[i].Value : l[i].Sub; if (l[i].Value.Length > 0 && l[i].Sub.Length > 0) v += "  ·  " + l[i].Sub; if (v.Length == 0) v = l[i].When;
                    double tx = lamp ? lx + 14 : how == "tro" ? r.X + 40 : r.X + 11;
                    Snug(dc, l[i].Name, tx, r.Y + r.Height * (v.Length > 0 && ch > 34 ? .34 : .5), r.Right - tx - 6, fs, ink.Main, ink.Bold, TextAlignment.Left);
                    if (ch > 34) Snug(dc, v, tx, r.Y + r.Height * .7, r.Right - tx - 6, fs * .84, ink.Soft, ink.Face, TextAlignment.Left);
                    hit(i, r);
                }
            }
        }
    }
}
