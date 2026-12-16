using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace MyDashboard.RegieApp
{
    /// <summary>La lune et le soleil, calculés sur place : rien n'est demandé à internet.</summary>
    public static class Sky
    {
        const double Rad = Math.PI / 180;
        static readonly DateTime Zero = new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        static double Turn(double d) { d %= 360; return d < 0 ? d + 360 : d; }

        /// <summary>Où en est la lune : 0 nouvelle, 90 premier quartier, 180 pleine, 270 dernier quartier.</summary>
        public static double Moon(DateTime utc)
        {
            double t = (utc - Zero).TotalDays / 36525;
            double d = Turn(297.8501921 + 445267.1114034 * t), m = Turn(357.5291092 + 35999.0502909 * t), p = Turn(134.9633964 + 477198.8675055 * t);
            return Turn(d + 6.289 * Math.Sin(p * Rad) - 2.1 * Math.Sin(m * Rad) + 1.274 * Math.Sin((2 * d - p) * Rad) + .658 * Math.Sin(2 * d * Rad) + .214 * Math.Sin(2 * p * Rad) + .11 * Math.Sin(d * Rad));
        }

        /// <summary>La part éclairée (0 à 1).</summary>
        public static double Lit(double moon) { return (1 - Math.Cos(moon * Rad)) / 2; }

        public static string MoonName(double a)
        {
            if (a < 7 || a > 353) return "Nouvelle lune";
            if (a < 83) return "Premier croissant";
            if (a <= 97) return "Premier quartier";
            if (a < 173) return "Gibbeuse croissante";
            if (a <= 187) return "Pleine lune";
            if (a < 263) return "Gibbeuse décroissante";
            if (a <= 277) return "Dernier quartier";
            return "Dernier croissant";
        }

        /// <summary>La prochaine fois que la lune passe par cet angle (180 : pleine), à une heure près.</summary>
        public static DateTime NextMoon(DateTime utc, double angle)
        {
            double before = Turn(Moon(utc) - angle);
            for (int h = 1; h < 24 * 31; h++)
            {
                double now = Turn(Moon(utc.AddHours(h)) - angle);
                if (now < before - 180) return utc.AddHours(h);
                before = now;
            }
            return utc.AddDays(29.5);
        }

        /// <summary>Lever et coucher du soleil ce jour-là, en heure universelle. Faux s'il ne se lève ou ne se couche pas.</summary>
        public static bool Sun(DateTime day, double lat, double lon, out DateTime rise, out DateTime set)
        {
            double n = Math.Round((new DateTime(day.Year, day.Month, day.Day, 12, 0, 0, DateTimeKind.Utc) - Zero).TotalDays) - lon / 360, m = Turn(357.5291 + .98560028 * n);
            double c = 1.9148 * Math.Sin(m * Rad) + .02 * Math.Sin(2 * m * Rad) + .0003 * Math.Sin(3 * m * Rad), l = Turn(m + c + 180 + 102.9372);
            double transit = n + .0053 * Math.Sin(m * Rad) - .0069 * Math.Sin(2 * l * Rad), dec = Math.Asin(Math.Sin(l * Rad) * Math.Sin(23.4397 * Rad));
            double cos = (Math.Sin(-.833 * Rad) - Math.Sin(lat * Rad) * Math.Sin(dec)) / (Math.Cos(lat * Rad) * Math.Cos(dec));
            rise = set = Zero;
            if (cos < -1 || cos > 1) return false;
            double half = Math.Acos(cos) / Rad / 360;
            rise = Zero.AddDays(transit - half); set = Zero.AddDays(transit + half);
            return true;
        }
    }

    /// <summary>Une séance « concentration, pause » : où elle en est. Elle survit à une modification du widget.</summary>
    public class Pomo
    {
        public DateTime End;              // fin de l'étape en cours (si elle tourne)
        public TimeSpan Left;             // temps restant (si elle est arrêtée)
        public bool Running, Rest;
        public int Done, Work = 25, Pause = 5;

        /// <summary>La durée de l'étape : travail, petite pause, ou pause triple après la quatrième concentration.</summary>
        public int Minutes { get { return !Rest ? Work : Done > 0 && Done % 4 == 0 ? Pause * 3 : Pause; } }

        public void Next() { if (!Rest) Done++; Rest = !Rest; Left = TimeSpan.FromMinutes(Minutes); }
        public void Reset() { Running = Rest = false; Done = 0; Left = TimeSpan.FromMinutes(Work); }
    }

    /// <summary>Encore des widgets dessinés : lune, soleil, concentration, rappel et parties jouées.</summary>
    public partial class RegieBoard
    {
        static int Int(BlockPlace b, string key, int def) { int n; return int.TryParse(Widgets.Get(b, key), out n) && n > 0 ? n : def; }

        // ---------------------------------------------------------------- lune

        static Geometry MoonShape(double cx, double cy, double r, double angle)
        {
            double side = angle <= 180 ? 1 : -1, edge = side * Math.Cos(angle * Math.PI / 180);
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(cx, cy - r), true, true);
                var pts = new List<Point>();
                for (int i = 1; i <= 40; i++) { double a = (-90 + i * 4.5) * Math.PI / 180; pts.Add(new Point(cx + side * r * Math.Cos(a), cy + r * Math.Sin(a))); }
                for (int i = 1; i < 40; i++) { double a = (90 - i * 4.5) * Math.PI / 180; pts.Add(new Point(cx + edge * r * Math.Cos(a), cy + r * Math.Sin(a))); }
                c.PolyLineTo(pts, true, true);
            }
            g.Freeze();
            return g;
        }

        Widget BuildMoon(BlockPlace b)
        {
            DateTime read = DateTime.MinValue, full = DateTime.Now;
            double angle = 0;
            // les mers et les cratères : x, y, taille
            double[] spots = { -.34, -.3, .24, .18, -.42, .2, -.12, .16, .15, .33, .12, .1, -.2, .5, .13, .5, .2, .09, -.55, .25, .1 };
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                bool side = w > h * 1.5, text = Widgets.Get(b, "leg") != "0" && Math.Max(w, h) > 60;
                double box = !text ? Math.Min(w, h) : side ? Math.Min(h, w * .45) : Math.Min(w, h * .68), r = box / 2 * .86, cx = side && text ? box / 2 : w / 2, cy = side || !text ? h / 2 : box / 2;
                dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb((byte)(30 + 90 * Sky.Lit(angle)), 0xE6, 0xEC, 0xFF), Color.FromArgb(0, 0xE6, 0xEC, 0xFF)), null, new Point(cx, cy), r * 1.32, r * 1.32);
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x23, 0x28, 0x3A)), null, new Point(cx, cy), r, r);
                dc.PushClip(MoonShape(cx, cy, r, angle));
                dc.DrawEllipse(new RadialGradientBrush(Color.FromRgb(0xFF, 0xFD, 0xF2), Color.FromRgb(0xC2, 0xC6, 0xD6)) { GradientOrigin = new Point(.38, .34), Center = new Point(.45, .45), RadiusX = .62, RadiusY = .62 }, null, new Point(cx, cy), r, r);
                for (int i = 0; i + 2 < spots.Length; i += 3) dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x2C, 0x55, 0x5C, 0x7A)), null, new Point(cx + spots[i] * r, cy + spots[i + 1] * r), spots[i + 2] * r, spots[i + 2] * r * .88);
                dc.Pop();
                if (!text) return;
                string name = Sky.MoonName(angle), more = "pleine le " + full.ToString("d MMM", FrC);
                if (side)
                {
                    double x = box + w * .03, rw = w - x - 4, fs = Pen2.Text(dc, name, x, h * .34, rw, h * .26, ink.Main, ink.Bold, 26, TextAlignment.Left);
                    Line(dc, Math.Round(Sky.Lit(angle) * 100) + " % éclairée", x, h * .56, rw, Math.Max(9, fs * .72), ink.Soft, ink.Face, TextAlignment.Left);
                    Line(dc, more, x, h * .74, rw, Math.Max(9, fs * .72), ink.Faint, ink.Face, TextAlignment.Left);
                    return;
                }
                double left = h - box, s = Pen2.Text(dc, name, w / 2, box + left * .34, w * .94, left * .46, ink.Main, ink.Bold, 24);
                Line(dc, more, w / 2, box + left * .76, w * .94, Math.Max(9, s * .74), ink.Soft, ink.Face, TextAlignment.Center);
            });
            var wd = Drawn(b, face);
            Action<DateTime> set = t =>
            {
                angle = Sky.Moon(t); full = Sky.NextMoon(t, 180).ToLocalTime();
                face.ToolTip = Sky.MoonName(angle) + ", éclairée à " + Math.Round(Sky.Lit(angle) * 100) + " %\nProchaine pleine lune : " + full.ToString("dddd d MMMM", FrC);
                face.InvalidateVisual();
            };
            wd.Tick = () => { if ((DateTime.Now - read).TotalMinutes < 20) return; read = DateTime.Now; set(DateTime.UtcNow); };
            wd.Demo = () => set(new DateTime(2026, 12, 18, 20, 0, 0, DateTimeKind.Utc));
            return wd;
        }

        // ---------------------------------------------------------------- soleil

        Widget BuildSun(BlockPlace b)
        {
            var at = (Widgets.Get(b, "coin").Length > 0 ? Widgets.Get(b, "coin") : "48.85,2.35").Split(',');
            double lat = 48.85, lon = 2.35;
            if (at.Length == 2) { double.TryParse(at[0], NumberStyles.Float, CultureInfo.InvariantCulture, out lat); double.TryParse(at[1], NumberStyles.Float, CultureInfo.InvariantCulture, out lon); }
            DateTime? fake = null;
            int wait = 0;
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                var now = fake ?? DateTime.Now;
                DateTime rise, set, next, other;
                if (!Sky.Sun(now.Date, lat, lon, out rise, out set)) { Pen2.Text(dc, "Pas de lever aujourd'hui", w / 2, h / 2, w * .9, h * .4, ink.Soft, ink.Face, 18); return; }
                rise = rise.ToLocalTime(); set = set.ToLocalTime();
                double foot = Math.Min(h * .22, 30), ground = h - foot, rx = w * .42, ry = Math.Min(ground * .84, rx), cx = w / 2;
                double share = (now - rise).TotalSeconds / (set - rise).TotalSeconds;
                bool day = share >= 0 && share <= 1;
                Func<double, Geometry> arc = to =>
                {
                    var sg = new StreamGeometry();
                    using (var c = sg.Open()) { c.BeginFigure(new Point(cx - rx, ground), false, false); c.ArcTo(new Point(cx + rx * Math.Cos(Math.PI * (1 - to)), ground - ry * Math.Sin(Math.PI * (1 - to))), new Size(rx, ry), 0, false, SweepDirection.Clockwise, true, true); }
                    return sg;
                };
                dc.DrawGeometry(null, new Pen(ink.Rail, 2) { DashStyle = new DashStyle(new double[] { 2, 3 }, 0) }, arc(1));
                if (day)
                {
                    if (share > .01) dc.DrawGeometry(null, Pen2.Round(new LinearGradientBrush(Color.FromRgb(0xFF, 0x8A, 0x3D), Color.FromRgb(0xFF, 0xD3, 0x5C), 0), 3), arc(share));
                    double a = Math.PI * (1 - share), r = Math.Max(5, Math.Min(14, ry * .13));
                    var p = new Point(cx + rx * Math.Cos(a), ground - ry * Math.Sin(a));
                    dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(0x90, 0xFF, 0xC8, 0x4A), Color.FromArgb(0, 0xFF, 0xC8, 0x4A)), null, p, r * 2.6, r * 2.6);
                    dc.DrawEllipse(new RadialGradientBrush(Color.FromRgb(0xFF, 0xF2, 0xB8), Color.FromRgb(0xFF, 0xB0, 0x2E)), null, p, r, r);
                }
                dc.DrawLine(new Pen(ink.Rail, 1.5), new Point(w * .04, ground), new Point(w * .96, ground));
                next = rise;
                if (now > set && Sky.Sun(now.Date.AddDays(1), lat, lon, out next, out other)) next = next.ToLocalTime();
                var left = day ? set - now : next - now;
                string big = (int)left.TotalHours > 0 ? (int)left.TotalHours + " h " + left.Minutes.ToString("00") : left.Minutes + " min";
                Pen2.Text(dc, big, cx, ground - ry * .46, rx * 1.1, ry * .36, ink.Main, ink.Bold, 34);
                Line(dc, day ? "avant la nuit" : "avant le jour", cx, ground - ry * .17, rx * 1.5, Math.Max(8, Math.Min(15, ry * .15)), ink.Soft, ink.Face, TextAlignment.Center);
                double small = Math.Max(9, Math.Min(16, foot * .6));
                Line(dc, "↑ " + rise.ToString("HH:mm"), w * .05, ground + foot * .58, w * .45, small, ink.Soft, ink.Bold, TextAlignment.Left);
                Line(dc, "↓ " + set.ToString("HH:mm"), w * .95, ground + foot * .58, w * .45, small, ink.Soft, ink.Bold, TextAlignment.Right);
            });
            face.ToolTip = "Lever et coucher du soleil, calculés sur ton PC";
            var wd = Drawn(b, face);
            wd.Tick = () => { if (wait++ % 20 == 0) face.InvalidateVisual(); };
            wd.Demo = () => { fake = DateTime.Today.AddHours(14.5); face.InvalidateVisual(); };
            return wd;
        }

        // ---------------------------------------------------------------- concentration et rappel : ils sonnent même Régie rangée

        readonly Dictionary<string, Pomo> pomos = new Dictionary<string, Pomo>();
        readonly Dictionary<string, DateTime> reminded = new Dictionary<string, DateTime>();

        void Nudge(string title, string body, bool sound)
        {
            if (sound) PlayRing();
            Toast(new DiscordNotification { Title = title, Body = body });
            if (!IsVisible) Shell.Current.Notify(title, body, "regie");
        }

        void CheckNudges()
        {
            if (still) return;
            var now = DateTime.Now;
            foreach (var p in pomos.Values.Where(x => x.Running && now >= x.End).ToList())
            {
                p.Next();
                p.End = now + p.Left;
                Nudge(p.Rest ? "Pause !" : "On s'y remet", (p.Rest ? "Concentration terminée. Pause de " : "Pause terminée. Concentration de ") + p.Minutes + " min.", true);
            }
            foreach (var b in AllWidgets().Select(x => x.Place).Where(x => !x.Hidden && Blocks.KindOf(x.Id) == Widgets.Rappel).ToList())
            {
                DateTime t;
                if (!reminded.TryGetValue(b.Id, out t) || (Widgets.Get(b, "quand") == "jeu" && liveGame == null)) { reminded[b.Id] = now; continue; }
                int every = Int(b, "min", 60);
                if ((now - t).TotalMinutes < every) continue;
                reminded[b.Id] = now;
                Nudge(NudgeText(b), "Ton rappel, toutes les " + Span2(every) + ".", Widgets.Get(b, "son") != "0");
            }
        }

        static string NudgeText(BlockPlace b) { string t = Widgets.Get(b, "nom"); return t.Length > 0 ? t : "Bois un coup"; }

        /// <summary>« 45 min », « 3 h », « 3 h 06 ».</summary>
        public static string Span2(double minutes) { int m = (int)Math.Round(minutes); return m >= 60 ? m / 60 + " h" + (m % 60 > 0 ? " " + (m % 60).ToString("00") : "") : m + " min"; }

        static Geometry Triangle(double x, double cy, double s)
        {
            var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(new Point(x, cy - s), true, true); c.LineTo(new Point(x + s * 1.5, cy), true, true); c.LineTo(new Point(x, cy + s), true, true); }
            g.Freeze();
            return g;
        }

        Widget BuildPomo(BlockPlace b)
        {
            Pomo p;
            if (!pomos.TryGetValue(b.Id, out p)) { p = new Pomo(); if (!still) pomos[b.Id] = p; }
            p.Work = Int(b, "trav", 25); p.Pause = Int(b, "pau", 5);
            if (!p.Running && !p.Rest && (p.Done == 0 || p.Left == TimeSpan.Zero)) p.Left = TimeSpan.FromMinutes(p.Work);
            int hot = 0;
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                var left = p.Running ? p.End - DateTime.Now : p.Left;
                if (left < TimeSpan.Zero) left = TimeSpan.Zero;
                Color a = p.Rest ? Color.FromRgb(0x2F, 0xD8, 0xA0) : ink.A, z = p.Rest ? Color.FromRgb(0x4C, 0xB8, 0xFF) : ink.B;
                double cx = w / 2, cy = h / 2, r = Math.Min(w, h) / 2 - 4, th = Math.Max(4, r * .13);
                Pen2.Gauge(dc, cx, cy, r - th / 2, th, 0, 360, Math.Max(0, Math.Min(1, left.TotalMinutes / Math.Max(1, p.Minutes))), new LinearGradientBrush(a, z, 45), a, new SolidColorBrush(Ink.Fade(a, .16)));
                Line(dc, p.Rest ? "Pause" : "Concentration", cx, cy - r * .42, r * 1.3, Math.Max(8, r * .16), ink.Soft, ink.Bold, TextAlignment.Center);
                Pen2.Text(dc, ((int)left.TotalMinutes).ToString("00") + ":" + left.Seconds.ToString("00"), cx, cy - r * .04, r * 1.35, r * .62, ink.Main, ink.Bold);
                int set = p.Rest && p.Done > 0 && p.Done % 4 == 0 ? 4 : p.Done % 4;
                for (int i = 0; i < 4; i++) dc.DrawEllipse(i < set ? (Brush)new SolidColorBrush(Ink.Mix(ink.A, ink.B, i / 3.0)) : ink.Rail, null, new Point(cx + (i - 1.5) * r * .2, cy + r * .32), r * .055, r * .055);
                double by = cy + r * .58, bs = Math.Max(4, r * .12), x1 = cx - r * .2, x2 = cx + r * .2;
                Brush c1 = hot == 1 ? ink.Main : ink.Soft, c2 = hot == 2 ? ink.Main : ink.Faint;
                if (p.Running) { dc.DrawRectangle(c1, null, new Rect(x1 - bs * .7, by - bs, bs * .5, bs * 2)); dc.DrawRectangle(c1, null, new Rect(x1 + bs * .2, by - bs, bs * .5, bs * 2)); }
                else dc.DrawGeometry(c1, null, Triangle(x1 - bs * .6, by, bs));
                dc.DrawGeometry(c2, null, Triangle(x2 - bs * .7, by, bs * .85));
                dc.DrawRectangle(c2, null, new Rect(x2 + bs * .6, by - bs * .85, bs * .28, bs * 1.7));
            });
            face.Cursor = Cursors.Hand;
            face.ToolTip = "Clic : démarrer ou mettre en pause.\nLa petite flèche à droite : passer à l'étape suivante.\nClic avec la molette : tout recommencer.";
            Func<Point, int> zone = q => { double r = Math.Min(face.ActualWidth, face.ActualHeight) / 2; return q.Y > face.ActualHeight / 2 + r * .42 && q.X > face.ActualWidth / 2 + r * .02 ? 2 : 1; };
            face.MouseMove += (s, e) => { int z = editing ? 0 : zone(e.GetPosition(face)); if (z != hot) { hot = z; face.InvalidateVisual(); } };
            face.MouseLeave += (s, e) => { hot = 0; face.InvalidateVisual(); };
            face.MouseLeftButtonUp += (s, e) =>
            {
                if (still || editing) return;
                e.Handled = true;
                if (zone(e.GetPosition(face)) == 2) { p.Next(); if (p.Running) p.End = DateTime.Now + p.Left; }
                else if (p.Running) { p.Left = p.End - DateTime.Now; if (p.Left < TimeSpan.Zero) p.Left = TimeSpan.Zero; p.Running = false; }
                else { p.End = DateTime.Now + p.Left; p.Running = true; }
                face.InvalidateVisual();
            };
            face.MouseDown += (s, e) => { if (still || editing || e.ChangedButton != MouseButton.Middle) return; e.Handled = true; p.Reset(); face.InvalidateVisual(); };
            var wd = Drawn(b, face);
            wd.Tick = () => { if (p.Running) face.InvalidateVisual(); };
            wd.Demo = () =>
            {
                if (still) { p.Left = TimeSpan.FromSeconds(p.Work * 42.5); p.Done = 2; }   // « Organiser » ne doit pas toucher à une vraie séance
                face.InvalidateVisual();
            };
            return wd;
        }

        Widget BuildNudge(BlockPlace b)
        {
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                double every = Int(b, "min", 60);
                bool demo = still || editing, waits = !demo && Widgets.Get(b, "quand") == "jeu" && liveGame == null;
                DateTime t;
                double gone = demo ? every * .35 : !waits && reminded.TryGetValue(b.Id, out t) ? (DateTime.Now - t).TotalMinutes : 0, share = Math.Max(0, Math.Min(1, 1 - gone / every));
                // un verre qui se vide jusqu'au prochain rappel
                bool side = w > h * 1.35;
                double gh = side ? h * .84 : h * .58, gw = Math.Min(gh * .72, side ? w * .36 : w * .7), gx = side ? h * .08 : (w - gw) / 2, gy = side ? h * .08 : h * .03, slope = gw * .13;
                Func<double, double, Geometry> glass = (from, inset) =>
                {
                    var sg = new StreamGeometry();
                    using (var c = sg.Open())
                    {
                        c.BeginFigure(new Point(gx + slope * from + inset, gy + gh * from), true, true);
                        c.LineTo(new Point(gx + gw - slope * from - inset, gy + gh * from), true, true);
                        c.LineTo(new Point(gx + gw - slope - inset, gy + gh - inset), true, true);
                        c.LineTo(new Point(gx + slope + inset, gy + gh - inset), true, true);
                    }
                    return sg;
                };
                double level = .1 + .9 * (1 - share);
                if (share > .03)
                {
                    dc.DrawGeometry(new LinearGradientBrush(Ink.Fade(ink.A, .95), Ink.Fade(ink.B, .7), 90), null, glass(level, 3));
                    dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(0xB0, 255, 255, 255)), 1.4), new Point(gx + slope * level + 4, gy + gh * level), new Point(gx + gw - slope * level - 4, gy + gh * level));
                }
                dc.DrawGeometry(null, new Pen(ink.Soft, Math.Max(1.4, gh * .025)) { LineJoin = PenLineJoin.Round }, glass(0, 0));
                string left = waits ? "seulement en partie" : "dans " + Span2(Math.Max(1, Math.Ceiling(every - gone)));
                if (side)
                {
                    double x = gx + gw + w * .05, rw = w - x - 4, fs = Pen2.Text(dc, NudgeText(b), x, h * .36, rw, h * .3, ink.Main, ink.Bold, 24, TextAlignment.Left);
                    Line(dc, left, x, h * .66, rw, Math.Max(9, fs * .76), ink.Soft, ink.Face, TextAlignment.Left);
                    return;
                }
                double y0 = gy + gh, lh = h - y0, s0 = Pen2.Text(dc, NudgeText(b), w / 2, y0 + lh * .36, w * .94, lh * .42, ink.Main, ink.Bold, 22);
                Line(dc, left, w / 2, y0 + lh * .76, w * .94, Math.Max(9, s0 * .76), ink.Soft, ink.Face, TextAlignment.Center);
            });
            face.Cursor = Cursors.Hand; face.ToolTip = "Clic : c'est fait, le compte repart";
            face.MouseLeftButtonUp += (s, e) => { if (still || editing) return; e.Handled = true; reminded[b.Id] = DateTime.Now; face.InvalidateVisual(); };
            int wait = 0;
            var wd = Drawn(b, face);
            wd.Tick = () => { if (wait++ % 5 == 0) face.InvalidateVisual(); };
            return wd;
        }

        // ---------------------------------------------------------------- parties jouées (lues dans « Pourquoi ça lag ? »)

        static List<RustDiagApp.GameSession> played;      // partagé par tous les widgets, null tant que rien n'est lu
        static DateTime playedAt = DateTime.MinValue;
        static bool playedBusy;

        void WantPlayed()
        {
            if (still || playedBusy || (DateTime.Now - playedAt).TotalMinutes < 5) return;
            playedBusy = true;
            Task.Run(() => { try { int n; return RustDiagApp.LagHistory.All(out n); } catch { return null; } })
                .ContinueWith(t => Ui_(() => { playedBusy = false; playedAt = DateTime.Now; if (t.Result != null) played = t.Result; }));
        }

        /// <summary>Les minutes jouées entre deux instants : une partie à cheval sur minuit compte des deux côtés.</summary>
        public static double MinutesIn(IEnumerable<RustDiagApp.GameSession> l, DateTime from, DateTime to)
        {
            return l.Sum(g => Math.Max(0, ((g.End < to ? g.End : to) - (g.Start > from ? g.Start : from)).TotalMinutes));
        }

        /// <summary>Les parties finies, plus celle en cours.</summary>
        List<RustDiagApp.GameSession> PlayedNow()
        {
            var l = (played ?? new List<RustDiagApp.GameSession>()).ToList();
            var g = liveGame;
            if (g != null) { l.RemoveAll(x => x.Start >= g.Started.AddSeconds(-30)); l.Add(new RustDiagApp.GameSession { Game = g.Game, Start = g.Started, End = DateTime.Now }); }
            return l;
        }

        static List<RustDiagApp.GameSession> FakePlayed()
        {
            var l = new List<RustDiagApp.GameSession>();
            Action<string, int, double, double, int> add = (n, ago, hour, len, lags) =>
            {
                var x = new RustDiagApp.GameSession { Game = n, Start = DateTime.Today.AddDays(-ago).AddHours(hour), End = DateTime.Today.AddDays(-ago).AddHours(hour + len) };
                for (int i = 0; i < lags; i++) x.Verdicts.Add(i == 0 ? "pc" : "net");
                l.Add(x);
            };
            add("Rust", 0, 8, 2.4, 2); add("Terraria", 1, 20, 3.1, 0); add("Rust", 2, 20, 1.5, 0); add("Factorio", 3, 14, 4.2, 0); add("Counter-Strike 2", 4, 21, 1.2, 0); add("Phasmophobia", 5, 21, .9, 0); add("Factorio", 6, 18, 2.6, 0);
            return l;
        }

        /// <summary>Redessine dès que les parties sont relues, et de temps en temps pour celle en cours.</summary>
        Widget PlayedWidget(BlockPlace b, Face face, Action demo)
        {
            int wait = 0;
            DateTime seen = DateTime.MinValue;
            face.ToolTip = "D'après les parties suivies par « Pourquoi ça lag ? » (au moins trois minutes)";
            var wd = Drawn(b, face);
            wd.Tick = () => { WantPlayed(); if (seen != playedAt || ++wait % 30 == 0) { seen = playedAt; face.InvalidateVisual(); } };
            wd.Demo = () => { demo(); face.InvalidateVisual(); };
            return wd;
        }

        Widget BuildWeekPlay(BlockPlace b)
        {
            List<RustDiagApp.GameSession> src = null;
            int days = Int(b, "j", 7);
            var wp = PlayedWidget(b, new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                var l = src ?? PlayedNow();
                var mins = Enumerable.Range(0, days).Select(i => DateTime.Today.AddDays(i - days + 1)).Select(d => MinutesIn(l, d, d.AddDays(1))).ToArray();
                double top = Math.Max(18, Math.Min(h * .24, 40)), foot = Math.Max(12, Math.Min(h * .14, 20)), full = h - top - foot - 4, max = Math.Max(60, mins.Max()), cw = w / days;
                double fs = Pen2.Text(dc, Span2(mins.Sum()), 2, top * .46, w * .45, top * .9, ink.Main, ink.Bold, 30, TextAlignment.Left);
                Line(dc, "joué en " + days + " jours", w - 2, top * .5, w * .5, Math.Max(9, Math.Min(14, fs * .6)), ink.Soft, ink.Face, TextAlignment.Right);
                if (full < 4) return;
                for (int i = 0; i < days; i++)
                {
                    bool now = i == days - 1;
                    double bw = Math.Min(cw * .62, 46), x = cw * (i + .5) - bw / 2, v = full * mins[i] / max, rad = Math.Min(bw * .3, 8);
                    dc.DrawRoundedRectangle(ink.Rail, null, new Rect(x, top + 4, bw, full), rad, rad);
                    if (v >= 2) dc.DrawRoundedRectangle(new LinearGradientBrush(Ink.Fade(ink.A, now ? 1 : .72), Ink.Fade(ink.B, now ? 1 : .72), 90), null, new Rect(x, top + 4 + full - v, bw, v), Math.Min(rad, v / 2), Math.Min(rad, v / 2));
                    if (days > 10 && (days - 1 - i) % 5 != 0) continue;
                    var day = DateTime.Today.AddDays(i - days + 1);
                    Line(dc, days > 10 ? day.Day.ToString() : day.ToString("ddd", FrC).Substring(0, 1).ToUpper(FrC), cw * (i + .5), h - foot * .45, days > 10 ? 40 : cw, Math.Max(8, Math.Min(13, foot * .74)), now ? ink.Main : ink.Faint, ink.Bold, TextAlignment.Center);
                }
            }), () => src = FakePlayed());
            wp.Title = "Temps de jeu";
            wp.Items = () =>
            {
                var l = src ?? PlayedNow();
                return Enumerable.Range(0, days).Select(i => DateTime.Today.AddDays(i - days + 1)).Select(d => { double m = MinutesIn(l, d, d.AddDays(1)); return new LookItem { Name = days > 10 ? d.Day.ToString() : d.ToString("ddd", FrC).TrimEnd('.'), Value = m < 1 ? "—" : Span2(m), Share = m }; }).ToList();
            };
            return wp;
        }

        Widget BuildTopGames(BlockPlace b)
        {
            List<RustDiagApp.GameSession> src = null;
            string span = Widgets.Get(b, "p");
            var wp = PlayedWidget(b, new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                var from = span == "tout" ? DateTime.MinValue : DateTime.Today.AddDays(span == "mois" ? -29 : -6);
                var top = (src ?? PlayedNow()).Where(g => g.End >= from).GroupBy(g => g.Game).Select(g => new KeyValuePair<string, double>(g.Key, MinutesIn(g, from, DateTime.MaxValue))).Where(x => x.Value >= 1).OrderByDescending(x => x.Value).ToList();
                double head = Math.Max(16, Math.Min(h * .16, 26));
                Line(dc, span == "tout" ? "Mes jeux, depuis le début" : span == "mois" ? "Mes jeux sur 30 jours" : "Mes jeux sur 7 jours", 2, head * .45, w - 4, Math.Min(15, head * .6), ink.Soft, ink.Bold, TextAlignment.Left);
                if (top.Count == 0) { Pen2.Text(dc, played != null ? "Aucune partie suivie" : "…", w / 2, head + (h - head) / 2, w * .9, h * .3, ink.Faint, ink.Face, 16); return; }
                int n = Math.Min(top.Count, Math.Min(8, Math.Max(1, (int)((h - head) / 26))));
                double rh = (h - head) / Math.Max(n, 3), fs = Math.Max(9, Math.Min(17, rh * .4)), bar = Math.Max(3, Math.Min(9, rh * .18));
                for (int i = 0; i < n; i++)
                {
                    double y = head + rh * i + rh * .36, yb = y + fs * .76;
                    Line(dc, top[i].Key, 2, y, w - fs * 5, fs, ink.Main, i == 0 ? ink.Bold : ink.Face, TextAlignment.Left);
                    Line(dc, Span2(top[i].Value), w - 2, y, fs * 5, fs * .9, ink.Soft, ink.Bold, TextAlignment.Right);
                    dc.DrawRoundedRectangle(ink.Rail, null, new Rect(2, yb, w - 4, bar), bar / 2, bar / 2);
                    dc.DrawRoundedRectangle(new SolidColorBrush(Ink.Mix(ink.A, ink.B, n == 1 ? 0 : i / (double)(n - 1))), null, new Rect(2, yb, Math.Max(bar, (w - 4) * top[i].Value / top[0].Value), bar), bar / 2, bar / 2);
                }
            }), () => src = FakePlayed());
            wp.Title = span == "tout" ? "Mes jeux, depuis le début" : span == "mois" ? "Mes jeux sur 30 jours" : "Mes jeux sur 7 jours"; wp.Empty = "Aucune partie suivie";
            wp.Items = () =>
            {
                var from = span == "tout" ? DateTime.MinValue : DateTime.Today.AddDays(span == "mois" ? -29 : -6);
                return (src ?? PlayedNow()).Where(g => g.End >= from).GroupBy(g => g.Game).Select(g => new LookItem { Name = g.Key, Share = MinutesIn(g, from, DateTime.MaxValue) }).Where(x => x.Share >= 1).OrderByDescending(x => x.Share).Select(x => { x.Value = Span2(x.Share); return x; }).ToList();
            };
            return wp;
        }

        Widget BuildLastGame(BlockPlace b)
        {
            List<RustDiagApp.GameSession> src = null;
            var wp = PlayedWidget(b, new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                var last = (src ?? played ?? new List<RustDiagApp.GameSession>()).OrderByDescending(g => g.Start).FirstOrDefault();
                if (last == null) { Pen2.Text(dc, played != null ? "Aucune partie suivie" : "…", w / 2, h / 2, w * .9, h * .4, ink.Faint, ink.Face, 16); return; }
                var day = last.Start.Date;
                string when = day == DateTime.Today ? "Aujourd'hui" : day == DateTime.Today.AddDays(-1) ? "Hier" : last.Start.ToString("dddd d MMMM", FrC);
                Line(dc, char.ToUpper(when[0]) + when.Substring(1) + " à " + last.Start.ToString("HH:mm"), 2, h * .13, w - 4, Math.Max(9, Math.Min(15, h * .13)), ink.Soft, ink.Face, TextAlignment.Left);
                Pen2.Text(dc, last.Game, 2, h * .42, w - 4, h * .36, ink.Line(new Rect(0, h * .23, w, h * .36)), ink.Bold, 46, TextAlignment.Left);
                // la durée, puis les lags : vert s'il n'y en a pas eu
                var ok = last.Lags == 0 ? Color.FromRgb(0x2F, 0xD8, 0xA0) : last.LagsPerHour < 3 ? Color.FromRgb(0xFF, 0xB8, 0x4A) : Color.FromRgb(0xFF, 0x5C, 0x6C);
                double y = h * .81, ph = Math.Min(30, h * .25);
                string[] txt = { Span2(last.Minutes), last.Lags == 0 ? "aucun lag signalé" : last.Lags + (last.Lags > 1 ? " lags signalés" : " lag signalé") };
                for (int i = 0; i < 2; i++)
                {
                    double x = i == 0 ? 0 : w * .35, pw = i == 0 ? w * .33 : w * .65;
                    dc.DrawRoundedRectangle(new SolidColorBrush(Ink.Fade(i == 0 ? ink.A : ok, .22)), null, new Rect(x, y - ph / 2, pw, ph), ph / 2, ph / 2);
                    Line(dc, txt[i], x + pw / 2, y, pw - ph * .4, Math.Max(8, Math.Min(ph * .5, pw / txt[i].Length * 1.65)), ink.Main, ink.Bold, TextAlignment.Center);
                }
            }), () => src = FakePlayed());
            wp.Empty = "Aucune partie suivie";
            wp.Items = () =>
            {
                var last = (src ?? played ?? new List<RustDiagApp.GameSession>()).OrderByDescending(g => g.Start).FirstOrDefault();
                if (last == null) return new List<LookItem>();
                var day = last.Start.Date; string when = day == DateTime.Today ? "Aujourd'hui" : day == DateTime.Today.AddDays(-1) ? "Hier" : last.Start.ToString("dddd d MMMM", FrC);
                return new List<LookItem> { new LookItem { Name = last.Game, When = char.ToUpper(when[0]) + when.Substring(1) + " à " + last.Start.ToString("HH:mm"), Value = Span2(last.Minutes), Sub = last.Lags == 0 ? "aucun lag" : last.Lags + (last.Lags > 1 ? " lags" : " lag") } };
            };
            return wp;
        }
    }
}
