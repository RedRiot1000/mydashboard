using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.RegieApp
{
    /// <summary>Un anniversaire de la liste. Année 0 : pas donnée.</summary>
    public class Birthday
    {
        public string Name; public int Day, Month, Year;

        /// <summary>La prochaine date, aujourd'hui compris (un 29 février se fête le 28 les autres années).</summary>
        public DateTime Next(DateTime today)
        {
            for (int y = today.Year; ; y++)
            {
                var d = new DateTime(y, Month, Math.Min(Day, DateTime.DaysInMonth(y, Month)));
                if (d >= today.Date) return d;
            }
        }
    }

    /// <summary>Un programme et ce qu'il consomme.</summary>
    public class Eater { public string Name; public double Value; }

    /// <summary>Widgets dessinés : prix suivi, score, roue, habitude, programmes gourmands, derniers clips, anniversaires, météo des heures, réflexes.</summary>
    public partial class RegieBoard
    {
        static readonly Color Good5 = Color.FromRgb(0x2F, 0xD8, 0xA0), Bad5 = Color.FromRgb(0xFF, 0x6B, 0x6B);

        /// <summary>Le titre d'un widget dessiné, en haut à gauche. Rend la hauteur prise.</summary>
        static double Head5(DrawingContext dc, Ink ink, string text, double w, double h)
        {
            double head = Math.Max(15, Math.Min(h * .17, 26));
            Line(dc, text, 2, head * .45, w - 4, Math.Min(15, head * .62), ink.Soft, ink.Bold, TextAlignment.Left);
            return head;
        }

        static Brush Dash5(Ink ink, double w, double h) { return new LinearGradientBrush(ink.A, ink.B, 0); }

        // ---------------------------------------------------------------- un prix suivi par la Veille

        Widget BuildPrice(BlockPlace b)
        {
            string id = Widgets.Get(b, "vw");
            string name = null, money = "", shop = "", gap = "";
            bool down = false, fresh = false;
            var pts = new List<VeilleApp.PricePoint>();
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                if (name == null) { Pen2.Text(dc, "Aucun prix suivi. Clic : ouvrir la Veille", w / 2, h / 2, w * .94, h * .3, ink.Faint, ink.Face, 15); return; }
                double head = Head5(dc, ink, name, w, h), curve = h >= 96 && pts.Count > 1 ? h * .34 : 0, mid = h - head - curve;
                string under = shop + (shop.Length > 0 && gap.Length > 0 ? "  ·  " : "") + gap;
                double fs = Pen2.Text(dc, money, 2, head + mid * (under.Length > 0 ? .38 : .5), w - 4, mid * (under.Length > 0 ? .7 : .95), ink.Line(new Rect(0, head, w, mid)), ink.Bold, 64, TextAlignment.Left);
                if (under.Length > 0) Line(dc, under, 2, head + mid * .84, w - 4, Math.Max(9, Math.Min(14, Math.Min(mid * .25, fs * .6))), down ? new SolidColorBrush(Good5) : ink.Soft, ink.Bold, TextAlignment.Left);
                if (fresh) dc.DrawEllipse(new SolidColorBrush(Good5), null, new Point(w - 6, head * .45), 4, 4);
                if (curve == 0) return;
                // la courbe en marches : un prix dure jusqu'au suivant
                double lo = pts.Min(p => p.V), hi = pts.Max(p => p.V), span = Math.Max(hi - lo, hi * .02), y0 = h - 5, yh = curve - 12;
                var t0 = pts[0].T; double all = Math.Max(1, (DateTime.Now - t0).TotalMinutes);
                Func<DateTime, double> px = t => 2 + (w - 10) * Math.Min(1, (t - t0).TotalMinutes / all);
                Func<double, double> py = v => y0 - yh * (v - lo) / span;
                var line = new StreamGeometry(); var area = new StreamGeometry();
                using (var c = line.Open()) using (var a = area.Open())
                {
                    c.BeginFigure(new Point(2, py(pts[0].V)), false, false);
                    a.BeginFigure(new Point(2, h), true, true); a.LineTo(new Point(2, py(pts[0].V)), false, false);
                    for (int i = 1; i <= pts.Count; i++)
                    {
                        double x = i < pts.Count ? px(pts[i].T) : w - 8, y = py(pts[i - 1].V);
                        c.LineTo(new Point(x, y), true, true); a.LineTo(new Point(x, y), false, false);
                        if (i == pts.Count) break;
                        c.LineTo(new Point(x, py(pts[i].V)), true, true); a.LineTo(new Point(x, py(pts[i].V)), false, false);
                    }
                    a.LineTo(new Point(w - 8, h), false, false);
                }
                dc.DrawGeometry(new LinearGradientBrush(Ink.Fade(ink.A, .34), Ink.Fade(ink.A, 0), 90), null, area);
                dc.DrawGeometry(null, Pen2.Round(Dash5(ink, w, h), 2), line);
                dc.DrawEllipse(Brushes.White, Pen2.Round(new SolidColorBrush(ink.B), 2), new Point(w - 8, py(pts[pts.Count - 1].V)), 3.4, 3.4);
            });
            face.Cursor = Cursors.Hand; face.ToolTip = "Clic : ouvrir la Veille de sites";
            face.MouseLeftButtonUp += (s, e) => { if (still || editing) return; e.Handled = true; try { Shell.Current.BringToFront(); Shell.Current.Navigate("veille"); } catch { } };
            Action<VeilleApp.Watch> show = x =>
            {
                name = x == null ? null : x.Name ?? "";
                if (x != null)
                {
                    money = string.IsNullOrEmpty(x.Value) ? "—" : x.Value; fresh = x.Unseen; shop = ""; gap = ""; down = false;
                    var best = x.Shop == null ? null : VeilleApp.Shops.Good(x).FirstOrDefault();
                    if (x.Mode == "produit") { if (best != null) shop = "chez " + best.Site; }
                    else if (best != null && VeilleApp.Shops.Less(best.Total(), x.Number)) { shop = VeilleApp.Watcher.Money(best.Total()) + " chez " + best.Site; down = true; }
                    pts = VeilleApp.Watcher.PriceSeries(x);
                    if (!down && pts.Count > 1)
                    {
                        double d = pts[pts.Count - 1].V - pts[0].V;
                        if (Math.Abs(d) >= .5) { gap = (d < 0 ? "−" : "+") + VeilleApp.Watcher.Money(Math.Abs(d)) + " depuis le " + pts[0].T.ToString("d MMM", FrC); down = d < 0; }
                    }
                }
                face.InvalidateVisual();
            };
            var wd = Drawn(b, face);
            wd.Empty = "Aucun prix suivi. Clic : ouvrir la Veille";
            wd.Items = () => name == null ? new List<LookItem>() : new List<LookItem> { new LookItem { Name = name, Value = money, Sub = shop + (shop.Length > 0 && gap.Length > 0 ? "  ·  " : "") + gap, Alert = fresh, Tint = down ? Good5 : (Color?)null } };
            wd.Series = () => pts.Select(p => p.V).ToList();
            int wait = 0;
            wd.Tick = () =>
            {
                if (wait++ % 20 != 0) return;
                List<VeilleApp.Watch> l; lock (VeilleApp.Watcher.All) l = VeilleApp.Watcher.All.Where(x => x.Mode == "prix" || x.Mode == "produit").ToList();
                show(l.FirstOrDefault(x => x.Id == id) ?? (id.Length == 0 ? l.FirstOrDefault() : null));
            };
            wd.Demo = () =>
            {
                var x = new VeilleApp.Watch { Mode = "produit", Name = "Casque Sony WH-1000XM5", Value = "249,90 €", Number = 249.9, Unseen = true, Shop = new VeilleApp.ShopSearch { Query = "Sony WH-1000XM5" } };
                x.Shop.Offers.Add(new VeilleApp.ShopOffer { Site = "Cdiscount", Title = "Sony WH-1000XM5", Url = "", Source = "x", Price = 249.9, Sure = true });
                foreach (var p in new[] { new[] { -18.0, 289.9 }, new[] { -12.0, 279 }, new[] { -8.0, 284 }, new[] { -5.0, 269.99 }, new[] { -1.0, 249.9 } }) x.Prices.Add(new VeilleApp.PricePoint { T = DateTime.Now.AddDays(p[0]), V = p[1] });
                show(x);
            };
            return wd;
        }

        // ---------------------------------------------------------------- tableau de score

        /// <summary>Les noms du tableau de score (deux au minimum, six au plus) et leurs points, dans le même ordre.</summary>
        public static List<KeyValuePair<string, int>> ScoreOf(string names, string points)
        {
            var n = (names ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).Take(6).ToList();
            for (int i = n.Count; i < 2; i++) n.Add("Équipe " + (i + 1));
            var p = (points ?? "").Split(',');
            int v;
            return n.Select((x, i) => new KeyValuePair<string, int>(x, i < p.Length && int.TryParse(p[i].Trim(), out v) ? v : 0)).ToList();
        }

        Widget BuildScore(BlockPlace b)
        {
            string title = Widgets.Get(b, "nom");
            int over = -1;
            Func<List<KeyValuePair<string, int>>> read = () => ScoreOf(Widgets.Get(b, "eq"), Widgets.Get(b, "pts"));
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                var l = read();
                double top = title.Length > 0 ? Head5(dc, ink, title, w, h) : 0, cw = w / l.Count, hh = h - top, pad = Math.Min(6, cw * .05);
                int max = l.Max(x => x.Value); bool tie = l.Count(x => x.Value == max) > 1;
                for (int i = 0; i < l.Count; i++)
                {
                    double x = cw * i; bool lead = !tie && l[i].Value == max;
                    var r = new Rect(x + pad / 2, top, Math.Max(4, cw - pad), hh);
                    dc.DrawRoundedRectangle(lead ? new LinearGradientBrush(Ink.Fade(ink.A, .34), Ink.Fade(ink.B, .14), 60) : ink.Rail, lead ? new Pen(new SolidColorBrush(Ink.Fade(ink.A, .75)), 1.4) : null, r, 12, 12);
                    if (over == i) dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x16, 255, 255, 255)), null, r, 12, 12);
                    Line(dc, l[i].Key, x + cw / 2, top + hh * .2, cw - pad * 4, Math.Max(9, Math.Min(17, Math.Min(hh * .17, cw * .17))), lead ? ink.Main : ink.Soft, ink.Bold, TextAlignment.Center);
                    Pen2.Text(dc, l[i].Value.ToString(), x + cw / 2, top + hh * .62, cw * .74, hh * .78, lead ? ink.Line(r) : ink.Main, ink.Bold, 120);
                }
            });
            Func<double, int> at = x => Math.Max(0, Math.Min(read().Count - 1, (int)(x / Math.Max(1, face.ActualWidth) * read().Count)));
            Action<int, int> change = (i, d) =>
            {
                var l = read();
                b.Opt["pts"] = string.Join(",", l.Select((x, k) => Math.Max(-999, Math.Min(9999, x.Value + (k == i ? d : 0)))));
                SaveWidgets(); face.InvalidateVisual();
            };
            face.Cursor = Cursors.Hand; face.ToolTip = "Clic sur un nom : un point. Clic droit : un de moins. Les noms et la remise à zéro : ses réglages.";
            face.MouseMove += (s, e) => { int i = editing ? -1 : at(e.GetPosition(face).X); if (i != over) { over = i; face.InvalidateVisual(); } };
            face.MouseLeave += (s, e) => { over = -1; face.InvalidateVisual(); };
            face.MouseLeftButtonUp += (s, e) => { if (still || editing) return; e.Handled = true; change(at(e.GetPosition(face).X), 1); };
            face.MouseRightButtonUp += (s, e) => { if (still || editing) return; e.Handled = true; change(at(e.GetPosition(face).X), -1); };
            var wd = Drawn(b, face);
            wd.Tick = () => { };
            wd.Demo = () => { if (Widgets.Get(b, "eq").Length == 0) { b.Opt["eq"] = "Kévin, Léa, Max"; b.Opt["pts"] = "3,5,2"; } face.InvalidateVisual(); };
            return wd;
        }

        // ---------------------------------------------------------------- roue à tourner

        /// <summary>La part sous la flèche (en haut) quand la roue a tourné de cet angle.</summary>
        public static int WheelAt(double angle, int count)
        {
            if (count < 1) return -1;
            double under = ((360 - angle) % 360 + 360) % 360;
            return Math.Min(count - 1, (int)(under / (360.0 / count)));
        }

        Widget BuildWheel(BlockPlace b)
        {
            var pool = LuckOf("liste", Widgets.Get(b, "liste"));
            double angle = 0; bool turning = false, done = false;
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                if (pool.Length == 0) { Pen2.Text(dc, "Roue dentée : écris les choix", w / 2, h / 2, w * .94, h * .3, ink.Faint, ink.Face, 15); return; }
                bool wide = w > h * 1.5;
                double foot = wide ? 0 : Math.Min(34, h * .16), r = Math.Min(wide ? h : h - foot, wide ? w * .6 : w) / 2 - 6, cx = wide ? r + 6 : w / 2, cy = (h - foot) / 2 + 3, part = 360.0 / pool.Length;
                if (r < 10) return;
                string how = Allure(b);
                if (how == "amp") { DrawBulbs(dc, cx, cy, r * .93, turning); r *= .85; }
                double hu, sa, va; Look.ToHsv(ink.A, out hu, out sa, out va);
                for (int i = 0; i < pool.Length; i++)
                {
                    // des teintes voisines de l'accent, qui alternent
                    var col = Look.Hsv((hu + i * Math.Min(300.0 / pool.Length, 42)) % 360, Math.Max(.45, sa * .8), i % 2 == 0 ? .86 : .66);
                    double a0 = angle + i * part;
                    var fill = how == "neon" ? Ink.Mix(Look.Hsv((hu + i * Math.Min(300.0 / pool.Length, 42)) % 360, .8, 1), Color.FromRgb(0x0A, 0x0C, 0x16), .82) : col; var rim = how == "neon" ? Look.Hsv((hu + i * Math.Min(300.0 / pool.Length, 42)) % 360, .7, 1) : Color.FromArgb(0x50, 0, 0, 0);
                    if (pool.Length == 1) dc.DrawEllipse(new SolidColorBrush(fill), null, new Point(cx, cy), r, r);
                    else
                    {
                        var g = new StreamGeometry();
                        using (var c = g.Open())
                        {
                            c.BeginFigure(new Point(cx, cy), true, true);
                            c.LineTo(Pen2.At(cx, cy, r, a0), true, false);
                            c.ArcTo(Pen2.At(cx, cy, r, a0 + part), new Size(r, r), 0, part > 180, SweepDirection.Clockwise, true, false);
                        }
                        g.Freeze();
                        if (how == "neon") dc.DrawGeometry(null, new Pen(Fx.B(rim, .22), 6), g);
                        dc.DrawGeometry(new SolidColorBrush(fill), new Pen(new SolidColorBrush(rim), how == "neon" ? 1.6 : 1), g);
                    }
                    dc.PushTransform(new RotateTransform(a0 + part / 2 - 90, cx, cy));
                    Line(dc, pool[i], cx + r * .93, cy, r * .62, Math.Max(8, Math.Min(r * .15, r * part * .011)), Brushes.White, ink.Bold, TextAlignment.Right);
                    dc.Pop();
                }
                if (how == "neon") foreach (var z in new[] { 10.0, 5 }) dc.DrawEllipse(null, new Pen(Fx.B(ink.A, .22 * Fx.Flicker(Time_)), z), new Point(cx, cy), r, r);
                dc.DrawEllipse(null, new Pen(how == "neon" ? Fx.B(Fx.Lighter(ink.A, .6)) : new SolidColorBrush(Color.FromArgb(0x60, 255, 255, 255)), Math.Max(1.5, r * .025)), new Point(cx, cy), r, r);
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x24)), new Pen(Brushes.White, Math.Max(1.5, r * .03)), new Point(cx, cy), r * .16, r * .16);
                var tip = new StreamGeometry();
                using (var c = tip.Open()) { c.BeginFigure(new Point(cx, cy - r + r * .17), true, true); c.LineTo(new Point(cx - r * .09, cy - r - 4), true, true); c.LineTo(new Point(cx + r * .09, cy - r - 4), true, true); }
                dc.DrawGeometry(Brushes.White, new Pen(new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0)), 1), tip);
                string say = done ? pool[WheelAt(angle, pool.Length)] : turning ? "…" : "Clique pour tourner";
                if (wide) { double x = cx + r + 14; Pen2.Text(dc, say, x, h / 2, w - x - 4, h * .4, done ? ink.Line(new Rect(x, 0, Math.Max(1, w - x), h)) : ink.Soft, ink.Bold, done ? 40 : 15, TextAlignment.Left); }
                else Pen2.Text(dc, say, w / 2, h - foot * .45, w * .94, foot * .9, done ? ink.Main : ink.Soft, ink.Bold, done ? 24 : 14);
            });
            face.Cursor = Cursors.Hand; face.ToolTip = "Clique pour tourner la roue";
            face.MouseLeftButtonUp += (s, e) =>
            {
                if (still || editing || turning || pool.Length == 0) return;
                e.Handled = true;
                turning = true; done = false;
                double from = angle, way; lock (luckDice) way = 360 * 5 + luckDice.NextDouble() * 360;
                var clock = Stopwatch.StartNew();
                var t = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(25) };
                t.Tick += (s2, e2) =>
                {
                    double k = Math.Min(1, clock.Elapsed.TotalSeconds / 4.2);
                    angle = (from + way * (1 - Math.Pow(1 - k, 3.2))) % 360;
                    if (k >= 1) { t.Stop(); turning = false; done = true; }
                    face.InvalidateVisual();
                };
                t.Start();
            };
            var wd = Drawn(b, face);
            wd.Tick = () => { };
            wd.Demo = () => { if (pool.Length == 0) pool = new[] { "Rust", "CS2", "Valheim", "Zomboid", "Factorio", "Film" }; angle = 200; done = true; face.InvalidateVisual(); };
            return wd;
        }

        // ---------------------------------------------------------------- habitude

        /// <summary>Les jours cochés d'une habitude : « 2026-12-14,2026-12-15 ».</summary>
        public static HashSet<DateTime> HabitDays(string s)
        {
            var h = new HashSet<DateTime>(); DateTime d;
            foreach (var x in (s ?? "").Split(',')) if (DateTime.TryParseExact(x.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) h.Add(d);
            return h;
        }
        /// <summary>Combien de jours d'affilée. Aujourd'hui pas encore coché ne casse pas la série.</summary>
        public static int Streak(HashSet<DateTime> days, DateTime today)
        {
            int n = 0;
            for (var d = days.Contains(today.Date) ? today.Date : today.Date.AddDays(-1); days.Contains(d); d = d.AddDays(-1)) n++;
            return n;
        }

        Widget BuildHabit(BlockPlace b)
        {
            int over = -1;
            Func<DateTime> monday = () => DateTime.Today.AddDays(-(((int)DateTime.Today.DayOfWeek + 6) % 7));
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                var days = HabitDays(Widgets.Get(b, "js")); var mon = monday();
                int run = Streak(days, DateTime.Today);
                string nm = Widgets.Get(b, "nom"), say = run > 0 ? run + (run > 1 ? " jours d'affilée" : " jour") : "à commencer";
                double head = Math.Max(16, Math.Min(h * .3, 28)), cw = w / 7, r = Math.Min(cw * .4, (h - head) * .34), cy = head + (h - head) * .42;
                Line(dc, nm.Length > 0 ? nm : "Mon habitude", 2, head * .45, w * .56, Math.Min(16, head * .62), ink.Main, ink.Bold, TextAlignment.Left);
                Line(dc, say, w - 2, head * .45, w * .4, Math.Min(13, head * .5), run > 0 ? new SolidColorBrush(ink.A) : ink.Faint, ink.Bold, TextAlignment.Right);
                for (int i = 0; i < 7; i++)
                {
                    var d = mon.AddDays(i); bool on = days.Contains(d), today = d == DateTime.Today, later = d > DateTime.Today;
                    var c = new Point(cw * (i + .5), cy);
                    // un trait relie les jours qui se suivent
                    if (on && i > 0 && days.Contains(d.AddDays(-1))) dc.DrawLine(new Pen(new SolidColorBrush(Ink.Fade(ink.A, .45)), Math.Max(2, r * .3)), new Point(c.X - cw + r, cy), new Point(c.X - r, cy));
                    dc.DrawEllipse(on ? new LinearGradientBrush(ink.A, ink.B, 45) : ink.Rail, today ? new Pen(new SolidColorBrush(ink.A), 1.8) : over == i && !later ? new Pen(ink.Faint, 1.4) : null, c, r, r);
                    if (on)
                    {
                        var pen = Pen2.Round(Brushes.White, Math.Max(1.6, r * .17));
                        dc.DrawLine(pen, new Point(c.X - r * .36, cy + r * .02), new Point(c.X - r * .08, cy + r * .32)); dc.DrawLine(pen, new Point(c.X - r * .08, cy + r * .32), new Point(c.X + r * .4, cy - r * .28));
                    }
                    Line(dc, "LMMJVSD"[i].ToString(), c.X, Math.Min(h - 6, cy + r + Math.Max(8, (h - head) * .13)), cw, Math.Max(8, Math.Min(13, r * .6)), today ? ink.Main : ink.Faint, ink.Bold, TextAlignment.Center);
                }
            });
            Func<double, int> at = x => Math.Max(0, Math.Min(6, (int)(x / Math.Max(1, face.ActualWidth) * 7)));
            face.Cursor = Cursors.Hand; face.ToolTip = "Clique sur un jour de la semaine pour le cocher";
            face.MouseMove += (s, e) => { int i = editing ? -1 : at(e.GetPosition(face).X); if (i != over) { over = i; face.InvalidateVisual(); } };
            face.MouseLeave += (s, e) => { over = -1; face.InvalidateVisual(); };
            face.MouseLeftButtonUp += (s, e) =>
            {
                if (still || editing) return;
                e.Handled = true;
                var d = monday().AddDays(at(e.GetPosition(face).X));
                if (d > DateTime.Today) return;
                var days = HabitDays(Widgets.Get(b, "js"));
                if (!days.Remove(d)) days.Add(d);
                b.Opt["js"] = string.Join(",", days.OrderByDescending(x => x).Take(400).Select(x => x.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                SaveWidgets(); face.InvalidateVisual();
            };
            var wd = Drawn(b, face);
            var shown = DateTime.Today;
            wd.Tick = () => { if (shown == DateTime.Today) return; shown = DateTime.Today; face.InvalidateVisual(); };
            wd.Demo = () => { if (Widgets.Get(b, "js").Length == 0) b.Opt["js"] = string.Join(",", Enumerable.Range(0, 5).Select(i => DateTime.Today.AddDays(-i).ToString("yyyy-MM-dd"))); face.InvalidateVisual(); };
            return wd;
        }

        // ---------------------------------------------------------------- programmes gourmands

        static readonly Dictionary<string, string> eaterNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Les programmes dont le nom ne dit rien.</summary>
        static readonly Dictionary<string, string> PlainNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "svchost", "Services de Windows" }, { "msedgewebview2", "Pages web des applis" }, { "audiodg", "Son de Windows" }, { "MsMpEng", "Antivirus de Windows" }, { "explorer", "Bureau et dossiers" }, { "dwm", "Affichage de Windows" },
            { "SearchIndexer", "Recherche de Windows" }, { "SearchHost", "Recherche de Windows" }, { "TiWorker", "Mises à jour de Windows" }, { "Memory Compression", "Mémoire compressée" }, { "msedge", "Edge" }, { "steamwebhelper", "Steam (fenêtres)" }, { "Taskmgr", "Gestionnaire des tâches" },
        };
        static readonly HashSet<int> eaterDenied = new HashSet<int>();
        class EatState { public Dictionary<int, double> Cpu = new Dictionary<int, double>(); public DateTime At; }

        static string EaterName(int pid, string exe)
        {
            string n;
            lock (eaterNames) if (eaterNames.TryGetValue(exe, out n)) return n;
            if (!PlainNames.TryGetValue(exe, out n)) n = GameNames.Label(GameNames.PathOf(pid), exe.Length > 1 ? char.ToUpper(exe[0]) + exe.Substring(1) : exe);
            lock (eaterNames) eaterNames[exe] = n;
            return n;
        }

        /// <summary>Les programmes qui consomment le plus, regroupés par nom : % du processeur depuis la lecture d'avant, ou mémoire en Go. Lecture seule, hors du fil de l'écran.</summary>
        static List<Eater> ReadEaters(bool memory, EatState st)
        {
            var sum = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); var first = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var now = DateTime.UtcNow; double secs = (now - st.At).TotalSeconds;
            var next = new Dictionary<int, double>();
            foreach (var p in Process.GetProcesses())
            {
                using (p)
                {
                    try
                    {
                        if (p.Id <= 4) continue;
                        double v = 0;
                        if (memory) v = p.WorkingSet64 / 1073741824.0;
                        else
                        {
                            lock (eaterDenied) if (eaterDenied.Contains(p.Id)) continue;
                            double t, was;
                            try { t = p.TotalProcessorTime.TotalSeconds; } catch { lock (eaterDenied) { if (eaterDenied.Count > 2000) eaterDenied.Clear(); eaterDenied.Add(p.Id); } continue; }
                            next[p.Id] = t;
                            if (!st.Cpu.TryGetValue(p.Id, out was) || t < was || secs <= 0) continue;
                            v = (t - was) / secs / Environment.ProcessorCount * 100;
                        }
                        double had; sum.TryGetValue(p.ProcessName, out had); sum[p.ProcessName] = had + v;
                        if (!first.ContainsKey(p.ProcessName)) first[p.ProcessName] = p.Id;
                    }
                    catch { }
                }
            }
            bool ready = memory || st.Cpu.Count > 0;
            st.Cpu = next; st.At = now;
            return !ready ? null : sum.OrderByDescending(x => x.Value).Take(10).Select(x => new Eater { Name = EaterName(first[x.Key], x.Key), Value = x.Value }).ToList();
        }

        Widget BuildEaters(BlockPlace b)
        {
            bool mem = Widgets.Get(b, "m") == "ram", busy = false;
            var st = new EatState();
            List<Eater> l = null;
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                double head = Head5(dc, ink, mem ? "Qui prend la mémoire" : "Qui fait travailler le processeur", w, h);
                if (l == null || l.Count == 0) { Line(dc, "…", w / 2, head + (h - head) / 2, w, 18, ink.Faint, ink.Face, TextAlignment.Center); return; }
                int n = Math.Min(l.Count, Math.Min(8, Math.Max(1, (int)((h - head) / 25))));
                double rh = (h - head) / Math.Max(n, 3), fs = Math.Max(9, Math.Min(16, rh * .42)), bar = Math.Max(3, Math.Min(8, rh * .17)), max = Math.Max(mem ? 1 : 8, l[0].Value);
                for (int i = 0; i < n; i++)
                {
                    double y = head + rh * i + rh * .36, yb = y + fs * .76;
                    Line(dc, l[i].Name, 2, y, w - fs * 5, fs, ink.Main, i == 0 ? ink.Bold : ink.Face, TextAlignment.Left);
                    Line(dc, mem ? (l[i].Value >= 1 ? l[i].Value.ToString("0.0", FrC) + " Go" : Math.Round(l[i].Value * 1024) + " Mo") : (l[i].Value < 10 ? l[i].Value.ToString("0.0", FrC) : Math.Round(l[i].Value).ToString()) + " %", w - 2, y, fs * 5, fs * .9, ink.Soft, ink.Bold, TextAlignment.Right);
                    dc.DrawRoundedRectangle(ink.Rail, null, new Rect(2, yb, w - 4, bar), bar / 2, bar / 2);
                    dc.DrawRoundedRectangle(new SolidColorBrush(Ink.Mix(ink.A, ink.B, n == 1 ? 0 : i / (double)(n - 1))), null, new Rect(2, yb, Math.Max(bar, (w - 4) * Math.Min(1, l[i].Value / max)), bar), bar / 2, bar / 2);
                }
            });
            var wd = Drawn(b, face);
            wd.Title = mem ? "Qui prend la mémoire" : "Qui occupe le processeur"; wd.Empty = "…";
            wd.Items = () => l == null ? new List<LookItem>() : l.Select(x => new LookItem { Name = x.Name, Share = x.Value, Value = mem ? (x.Value >= 1 ? x.Value.ToString("0.0", FrC) + " Go" : Math.Round(x.Value * 1024) + " Mo") : (x.Value < 10 ? x.Value.ToString("0.0", FrC) : Math.Round(x.Value).ToString()) + " %" }).ToList();
            var read = DateTime.MinValue;
            wd.Tick = () =>
            {
                if (busy || !face.IsVisible || (DateTime.Now - read).TotalSeconds < (l == null ? 2 : mem ? 10 : 4)) return;
                busy = true; read = DateTime.Now;
                Task.Run(() => { try { return ReadEaters(mem, st); } catch { return null; } }).ContinueWith(t => Ui_(() => { busy = false; if (t.Result != null) { l = t.Result; face.InvalidateVisual(); } }));
            };
            wd.Demo = () =>
            {
                string[] n = { "Rust", "Discord", "Brave", "Spotify", "Steam", "Explorer" };
                double[] v = mem ? new[] { 11.4, 1.3, 2.9, .5, .62, .21 } : new[] { 38, 2.4, 6.1, 1.2, .8, .3 };
                l = n.Select((x, i) => new Eater { Name = x, Value = v[i] }).OrderByDescending(x => x.Value).ToList();
                face.InvalidateVisual();
            };
            return wd;
        }

        // ---------------------------------------------------------------- derniers clips

        class ClipTile { public string Path, Title, Note; public ImageSource Img; }

        Widget BuildClips(BlockPlace b)
        {
            bool onlyClips = Widgets.Get(b, "quoi") == "clips";
            var grid = new System.Windows.Controls.Primitives.UniformGrid();
            var empty = Hint("Aucune vidéo pour l'instant. Elles viennent du module Capture."); empty.Visibility = Visibility.Collapsed;
            var root = new Grid(); root.Children.Add(grid); root.Children.Add(empty);
            var view = Shell_(root, 8);
            var tiles = new List<ClipTile>(); string sig = null; bool busy = false; DateTime read = DateTime.MinValue;
            int cols = 1, rows = 1, turn = 0;
            string how = Allure(b); DateTime turned = DateTime.Now;
            if (how == "film") { var strip = new Face((dc, w, h, f) => DrawFilm(dc, w, h)); root.Children.Insert(0, strip); grid.Margin = new Thickness(0, 13, 0, 13); Live(strip); }
            Func<int> fits = () =>
            {
                double w = Math.Max(40, view.ActualWidth - 16), h = Math.Max(30, view.ActualHeight - 16);
                if (how == "une") { cols = rows = 1; return 6; }
                if (how == "film") { rows = 1; cols = Math.Max(1, Math.Min(6, (int)Math.Round(w / Math.Max(60, (h - 26) * 1.55)))); return cols; }
                cols = Math.Max(1, Math.Min(6, (int)Math.Round(w / 190))); rows = Math.Max(1, Math.Min(6, (int)Math.Round(h / (w / cols * .6))));
                return cols * rows;
            };
            Action draw = () =>
            {
                int n = fits();
                grid.Children.Clear();
                grid.Columns = cols; grid.Rows = rows;
                empty.Visibility = tiles.Count == 0 && sig != null ? Visibility.Visible : Visibility.Collapsed;
                foreach (var x in how == "une" && tiles.Count > 0 ? new[] { tiles[turn % tiles.Count] } : tiles.Take(n))
                {
                    var tile = x;
                    var g = new Grid();
                    if (tile.Img != null) g.Background = new ImageBrush(tile.Img) { Stretch = Stretch.UniformToFill };
                    var foot = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
                    var t = Ui.Label(tile.Title, 12, Brushes.White, FontWeights.SemiBold); t.TextTrimming = TextTrimming.CharacterEllipsis;
                    var m = Ui.Label(tile.Note, 10.5, new SolidColorBrush(Color.FromArgb(0xC8, 255, 255, 255)), FontWeights.Normal); m.TextTrimming = TextTrimming.CharacterEllipsis;
                    foot.Children.Add(t); foot.Children.Add(m);
                    g.Children.Add(new Border { VerticalAlignment = VerticalAlignment.Bottom, Padding = new Thickness(9, 16, 9, 7), CornerRadius = new CornerRadius(0, 0, 10, 10), Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0xD0, 0, 0, 0), 90), Child = foot });
                    var box = new Border { Margin = new Thickness(4), CornerRadius = new CornerRadius(10), Background = Ui.Hover, Child = g, Cursor = Cursors.Hand, ToolTip = "Clic : regarder cette vidéo" };
                    g.SizeChanged += (s, e) => g.Clip = new RectangleGeometry(new Rect(0, 0, g.ActualWidth, g.ActualHeight), 10, 10);
                    box.MouseLeftButtonUp += (s, e) => { if (still || editing) return; e.Handled = true; CaptureApp.Library.Open(tile.Path); };
                    if (how == "film") { box.Margin = new Thickness(3); Magnify(box, 1.05, .5); }
                    if (how == "une") { t.FontSize = Math.Max(13, Math.Min(26, view.ActualHeight * .1)); m.FontSize = Math.Max(10.5, t.FontSize * .62); if (tile.Img == null) g.Background = new LinearGradientBrush(Fx.Darker(Ink.Of(b).A, .25), Fx.Darker(Ink.Of(b).B, .35), 45); FadeIn(g); }
                    grid.Children.Add(box);
                }
            };
            view.SizeChanged += (s, e) => { int had = cols * rows; if (fits() != had || grid.Columns != cols) { draw(); read = DateTime.MinValue; } };
            var wd = new Widget { Place = b, View = view };
            wd.Tick = () =>
            {
                if (how == "une" && tiles.Count > 1 && !Frozen && !view.IsMouseOver && (DateTime.Now - turned).TotalSeconds >= 7) { turned = DateTime.Now; turn++; draw(); }
                if (busy || !view.IsVisible || view.ActualWidth < 10 || (DateTime.Now - read).TotalSeconds < 30) return;
                busy = true; read = DateTime.Now;
                int n = fits(); string was = sig;
                Task.Run(() =>
                {
                    var l = CaptureApp.Library.List(400).Where(x => x.Clip || !onlyClips).Take(n).ToList();
                    string now = string.Join("|", l.Select(x => x.Path + x.Size));
                    if (now == was) return null;
                    return Tuple.Create(now, l.Select(x =>
                    {
                        var img = CaptureApp.Library.Thumb(x.Path, 416); if (img != null && !img.IsFrozen && img.CanFreeze) img.Freeze();
                        string file = System.IO.Path.GetFileNameWithoutExtension(x.Path), day = x.When.Date == DateTime.Today ? "aujourd'hui" : x.When.Date == DateTime.Today.AddDays(-1) ? "hier" : x.When.ToString("d MMM", FrC);
                        return new ClipTile { Path = x.Path, Title = string.IsNullOrEmpty(x.Game) ? Regex.Replace(file, @"\s+\d{4}-\d{2}-\d{2} \d{2}-\d{2}-\d{2}.*$", "") : x.Game, Note = day + " à " + x.When.ToString("HH:mm") + (x.Duration > 0 ? "  ·  " + ColisApp.Video.Clock(x.Duration) : ""), Img = img };
                    }).ToList());
                }).ContinueWith(t => Ui_(() => { busy = false; if (t.IsFaulted || t.Result == null) return; sig = t.Result.Item1; tiles = t.Result.Item2; draw(); }));
            };
            wd.Demo = () => { sig = "x"; tiles = new[] { "Rust|aujourd'hui à 21:44  ·  0:30", "Rust|aujourd'hui à 21:12  ·  0:30", "Valheim|hier à 22:03  ·  1:00", "CS2|12 déc. à 18:40  ·  0:45", "Rust|11 déc. à 23:05  ·  0:30", "Factorio|9 déc. à 20:18  ·  2:10" }.Select(x => new ClipTile { Title = x.Split('|')[0], Note = x.Split('|')[1], Img = DemoSlide() }).ToList(); draw(); };
            return wd;
        }

        // ---------------------------------------------------------------- anniversaires

        /// <summary>« Léa 12/03, Max 04/11/1998 » : les lignes abîmées sont ignorées.</summary>
        public static List<Birthday> ParseBirthdays(string s)
        {
            var l = new List<Birthday>();
            foreach (var x in Regex.Split(s ?? "", @"[,;\n]"))
            {
                var m = Regex.Match(x.Trim(), @"^(.+?)[\s:]+(\d{1,2})/(\d{1,2})(?:/(\d{4}))?$");
                if (!m.Success) continue;
                int d = int.Parse(m.Groups[2].Value), mo = int.Parse(m.Groups[3].Value), y = m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : 0;
                if (mo < 1 || mo > 12 || d < 1 || d > DateTime.DaysInMonth(2024, mo)) continue;
                l.Add(new Birthday { Name = m.Groups[1].Value.Trim(), Day = d, Month = mo, Year = y >= 1900 && y <= DateTime.Today.Year ? y : 0 });
            }
            return l;
        }

        Widget BuildBirthdays(BlockPlace b)
        {
            var all = ParseBirthdays(Widgets.Get(b, "liste"));
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b); var today = DateTime.Today;
                double head = Head5(dc, ink, "Anniversaires", w, h);
                if (all.Count == 0) { Pen2.Text(dc, "Roue dentée : Léa 12/03, Max 04/11", w / 2, head + (h - head) / 2, w * .94, h * .3, ink.Faint, ink.Face, 14); return; }
                var l = all.OrderBy(x => x.Next(today)).ToList();
                int n = Math.Min(l.Count, Math.Max(1, (int)((h - head) / 34)));
                double rh = Math.Min(54, (h - head) / n);
                for (int i = 0; i < n; i++)
                {
                    var next = l[i].Next(today); int left = (int)(next - today).TotalDays; double y = head + rh * i, fs = Math.Max(9, Math.Min(16, rh * .34));
                    if (left == 0) dc.DrawRoundedRectangle(new LinearGradientBrush(Ink.Fade(ink.A, .4), Ink.Fade(ink.B, .16), 0), null, new Rect(0, y + 1, w, rh - 2), 10, 10);
                    var cal = new Rect(4, y + rh * .12, rh * .76, rh * .76);
                    dc.DrawRoundedRectangle(i == 0 ? new LinearGradientBrush(ink.A, ink.B, 45) : ink.Rail, null, cal, rh * .18, rh * .18);
                    var on = i == 0 ? Brushes.White : ink.Main;
                    Line(dc, next.Day.ToString(), cal.X + cal.Width / 2, cal.Y + cal.Height * .38, cal.Width, rh * .33, on, ink.Bold, TextAlignment.Center);
                    Line(dc, next.ToString("MMM", FrC).TrimEnd('.'), cal.X + cal.Width / 2, cal.Y + cal.Height * .76, cal.Width, Math.Max(7, rh * .18), on, ink.Face, TextAlignment.Center);
                    double tx = cal.Right + 9, rw = Math.Max(fs * 5, w * .26);
                    Line(dc, l[i].Name, tx, y + rh * (l[i].Year > 0 ? .34 : .5), w - tx - rw - 4, fs, ink.Main, ink.Bold, TextAlignment.Left);
                    if (l[i].Year > 0) Line(dc, next.Year - l[i].Year + " ans", tx, y + rh * .7, w - tx - rw - 4, fs * .78, ink.Faint, ink.Face, TextAlignment.Left);
                    Line(dc, left == 0 ? "aujourd'hui !" : left == 1 ? "demain" : "dans " + left + " j", w - 6, y + rh * .5, rw, fs * .88, left < 8 ? new SolidColorBrush(ink.A) : ink.Soft, ink.Bold, TextAlignment.Right);
                }
            });
            var wd = Drawn(b, face);
            wd.Title = "Anniversaires"; wd.Empty = "Roue dentée : Léa 12/03, Max 04/11";
            wd.Items = () => all.OrderBy(x => x.Next(DateTime.Today)).Select(x =>
            {
                var next = x.Next(DateTime.Today); int left = (int)(next - DateTime.Today).TotalDays;
                return new LookItem { Name = x.Name, Value = left == 0 ? "aujourd'hui !" : left == 1 ? "demain" : "dans " + left + " j", Sub = x.Year > 0 ? next.Year - x.Year + " ans" : "", When = next.ToString("d MMM", FrC), Share = 1 - left / 366.0 };
            }).ToList();
            var shown = DateTime.Today;
            wd.Tick = () => { if (shown == DateTime.Today) return; shown = DateTime.Today; face.InvalidateVisual(); };
            wd.Demo = () =>
            {
                if (all.Count == 0) { var t = DateTime.Today; all = new List<Birthday> { new Birthday { Name = "Léa", Day = t.Day, Month = t.Month, Year = 1999 } }; foreach (var x in new[] { 5, 41, 96, 170 }) { var d = t.AddDays(x); all.Add(new Birthday { Name = x == 5 ? "Kévin" : x == 41 ? "Maman" : x == 96 ? "Max" : "Papa", Day = d.Day, Month = d.Month, Year = x == 5 ? 1997 : 0 }); } }
                face.InvalidateVisual();
            };
            return wd;
        }

        // ---------------------------------------------------------------- météo des prochaines heures

        public class WeatherHour { public DateTime At; public int Temp, Code, Rain; }

        /// <summary>Les heures à venir dans une réponse d'open-meteo, à partir de l'heure en cours.</summary>
        public static List<WeatherHour> ParseHours(string json, DateTime now)
        {
            var l = new List<WeatherHour>();
            var hour = (Dictionary<string, object>)new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json)["hourly"];
            Func<string, System.Collections.ArrayList> col = k => { object x; return hour.TryGetValue(k, out x) ? x as System.Collections.ArrayList ?? new System.Collections.ArrayList() : new System.Collections.ArrayList(); };
            var time = col("time"); var temp = col("temperature_2m"); var code = col("weather_code"); var rain = col("precipitation_probability");
            for (int i = 0; i < time.Count && i < temp.Count && i < code.Count; i++)
            {
                DateTime d;
                if (temp[i] == null || code[i] == null || !DateTime.TryParseExact(Convert.ToString(time[i]), "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) break;
                if (d < now.Date.AddHours(now.Hour)) continue;
                l.Add(new WeatherHour { At = d, Temp = (int)Math.Round(Convert.ToDouble(temp[i], CultureInfo.InvariantCulture)), Code = Convert.ToInt32(code[i], CultureInfo.InvariantCulture), Rain = i < rain.Count && rain[i] != null ? Convert.ToInt32(rain[i], CultureInfo.InvariantCulture) : 0 });
            }
            return l;
        }

        Widget BuildHours(BlockPlace b)
        {
            string city = Widgets.Get(b, "ville").Trim(), place = city, note = city.Length == 0 ? "Roue dentée : choisis la ville" : "…";
            int want = Int(b, "n", 12);
            List<WeatherHour> l = null;
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                if (l == null || l.Count < 2) { Pen2.Text(dc, note, w / 2, h / 2, w * .94, h * .3, ink.Faint, ink.Face, 15); return; }
                var now = DateTime.Now;
                var s = l.Where(x => x.At.AddHours(1) > now || still).Take(want).ToList();
                if (s.Count < 2) return;
                if (Shows.Is(b)) { DrawHours2(dc, w, h, ink, Allure(b), place, s); return; }
                double head = Head5(dc, ink, place, w, h), top = head, cw = w / s.Count;
                var wet = s.FirstOrDefault(x => x.Rain >= 50);
                Line(dc, wet == null ? "Pas de pluie prévue" : wet == s[0] ? "Pluie en ce moment" : "Pluie vers " + wet.At.Hour + " h", w - 2, head * .45, w * .55, Math.Min(13, head * .52), wet == null ? ink.Faint : new SolidColorBrush(Color.FromRgb(0x5C, 0xB4, 0xFF)), ink.Bold, TextAlignment.Right);
                double body = h - top, ic = Math.Min(Math.Min(cw * 1.9, body * .3), 40), y1 = top + body * .5, y2 = h - 20, lo = s.Min(x => x.Temp), hi = s.Max(x => x.Temp), span = Math.Max(3, hi - lo);
                int each = Math.Max(1, (int)Math.Ceiling(Math.Max(ic * .95, 30) / cw));
                Func<int, Point> pt = i => new Point(cw * (i + .5), y2 - 12 - (y2 - 12 - y1) * (s[i].Temp - lo) / span);
                // la pluie en colonnes, derrière la courbe
                for (int i = 0; i < s.Count; i++) if (s[i].Rain >= 10) { double rh = (y2 - y1 + 10) * s[i].Rain / 100; dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x46, 0x5C, 0xB4, 0xFF)), null, new Rect(cw * i + cw * .16, y2 - rh, cw * .68, rh), 3, 3); }
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(pt(0), false, false);
                    for (int i = 1; i < s.Count; i++) { Point p = pt(i - 1), q = pt(i); double mx = (p.X + q.X) / 2; c.BezierTo(new Point(mx, p.Y), new Point(mx, q.Y), q, true, true); }
                }
                dc.DrawGeometry(null, Pen2.Round(Dash5(ink, w, h), 2.4), g);
                for (int i = 0; i < s.Count; i += each)
                {
                    var p = pt(i); bool night = s[i].At.Hour >= 21 || s[i].At.Hour < 7;
                    if (body > 80) DrawSky(dc, s[i].Code, p.X, top + body * .17, ic, night);
                    dc.DrawEllipse(Brushes.White, null, p, 2.4, 2.4);
                    Line(dc, s[i].Temp + "°", p.X + 1, p.Y - 11, cw * each, Math.Max(9, Math.Min(13, body * .1)), ink.Main, ink.Bold, TextAlignment.Center);
                    Line(dc, i == 0 ? "maint." : s[i].At.Hour + " h", p.X, h - 8, cw * each, Math.Max(8, Math.Min(12, body * .09)), ink.Faint, ink.Face, TextAlignment.Center);
                }
            });
            face.ToolTip = "La courbe : la température. Les colonnes bleues : le risque de pluie (open-meteo.com)";
            var wd = Drawn(b, face);
            var read = DateTime.MinValue; bool busy = false;
            wd.Tick = () =>
            {
                if (city.Length == 0 || busy) return;
                if ((DateTime.Now - read).TotalMinutes < 30) { if (DateTime.Now.Second == 0) face.InvalidateVisual(); return; }
                busy = true;
                Task.Run(() =>
                {
                    try
                    {
                        string lat, lon, name;
                        if (!FindTown(city, out lat, out lon, out name)) return Tuple.Create("", (List<WeatherHour>)null);
                        using (var wc = new WebClient { Encoding = System.Text.Encoding.UTF8 })
                            return Tuple.Create(name, ParseHours(wc.DownloadString("https://api.open-meteo.com/v1/forecast?timezone=auto&hourly=temperature_2m,weather_code,precipitation_probability&forecast_days=3&latitude=" + lat + "&longitude=" + lon), DateTime.Now));
                    }
                    catch { return null; }
                }).ContinueWith(t => Ui_(() =>
                {
                    busy = false; read = t.Result == null ? DateTime.Now.AddMinutes(-25) : DateTime.Now;
                    if (t.Result == null) { if (l == null) note = "Météo injoignable"; }
                    else if (t.Result.Item2 == null) note = "Ville introuvable";
                    else { place = t.Result.Item1; l = t.Result.Item2; }
                    face.InvalidateVisual();
                }));
            };
            wd.Demo = () =>
            {
                if (place.Length == 0) place = "Lyon";
                int[] sky = { 1, 1, 2, 3, 3, 61, 61, 80, 3, 2, 1, 0 };
                l = Enumerable.Range(0, 48).Select(i => new WeatherHour { At = DateTime.Today.AddHours(9 + i), Temp = (int)Math.Round(8 + 5 * Math.Sin((i - 1) * .33)), Code = sky[i % 12], Rain = i % 12 >= 4 && i % 12 <= 8 ? new[] { 30, 65, 80, 55, 20 }[i % 12 - 4] : 0 }).ToList();
                face.InvalidateVisual();
            };
            return wd;
        }

        // ---------------------------------------------------------------- réflexes

        public static string ReflexWord(int ms) { return ms < 180 ? "Surhumain" : ms < 230 ? "Très rapide" : ms < 280 ? "Rapide" : ms < 350 ? "Dans la moyenne" : ms < 500 ? "Un peu endormi" : "Va te coucher"; }

        Widget BuildReflex(BlockPlace b)
        {
            int step = 0, last = 0;        // 0 repos, 1 attends, 2 clique !, 3 trop tôt
            var clock = new Stopwatch();
            var wait = new DispatcherTimer(DispatcherPriority.Send);
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b); int best = Int(b, "best", 0);
                if (Shows.Is(b)) { DrawReflex2(dc, w, h, ink, Allure(b), step, last, best); return; }
                if (step == 1 || step == 2)
                {
                    var c = step == 2 ? Good5 : Color.FromRgb(0xC8, 0x3E, 0x4E);
                    dc.DrawRoundedRectangle(new LinearGradientBrush(c, Ink.Mix(c, Colors.Black, .25), 90), null, new Rect(0, 0, w, h), 12, 12);
                    Pen2.Text(dc, step == 2 ? "Clique !" : "Attends le vert…", w / 2, h / 2, w * .84, h * .42, Brushes.White, ink.Bold, 44);
                    return;
                }
                string big = step == 3 ? "Trop tôt !" : last > 0 ? last + " ms" : "Réflexes", low = step == 3 ? "Clique pour recommencer" : last > 0 ? ReflexWord(last) : "Clique, puis attends le vert";
                Pen2.Text(dc, big, w / 2, h * .36, w * .9, h * .5, step == 3 ? new SolidColorBrush(Bad5) : ink.Line(new Rect(0, h * .1, w, h * .5)), ink.Bold, 64);
                Line(dc, low, w / 2, h * .68, w * .96, Math.Max(9, Math.Min(15, h * .13)), ink.Soft, ink.Bold, TextAlignment.Center);
                if (best > 0) Line(dc, "Record : " + best + " ms", w / 2, h * .87, w * .96, Math.Max(8, Math.Min(13, h * .11)), ink.Faint, ink.Face, TextAlignment.Center);
            });
            wait.Tick += (s, e) => { wait.Stop(); if (step != 1) return; step = 2; face.InvalidateVisual(); clock.Restart(); };
            face.Cursor = Cursors.Hand; face.ToolTip = "Teste tes réflexes : clique dès que ça passe au vert";
            // à l'appui, pas au relâchement : c'est le geste qu'on mesure
            face.MouseLeftButtonDown += (s, e) =>
            {
                if (still || editing) return;
                e.Handled = true;
                if (step == 1) { wait.Stop(); step = 3; }
                else if (step == 2)
                {
                    last = (int)Math.Max(1, clock.ElapsedMilliseconds); step = 0;
                    int best = Int(b, "best", 0);
                    if (last >= 80 && (best == 0 || last < best)) { b.Opt["best"] = last.ToString(); SaveWidgets(); }
                }
                else { step = 1; double secs; lock (luckDice) secs = 1.4 + luckDice.NextDouble() * 2.8; wait.Interval = TimeSpan.FromSeconds(secs); wait.Start(); }
                face.InvalidateVisual();
            };
            face.Unloaded += (s, e) => { wait.Stop(); if (step != 0) { step = 0; face.InvalidateVisual(); } };
            var wd = Drawn(b, face);
            wd.Tick = () => { if (step == 2 && clock.Elapsed.TotalSeconds > 8) { step = 0; face.InvalidateVisual(); } };
            wd.Demo = () => { last = 214; if (Widgets.Get(b, "best").Length == 0) b.Opt["best"] = "198"; face.InvalidateVisual(); };
            return wd;
        }
    }
}
