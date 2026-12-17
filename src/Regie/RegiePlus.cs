using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MyDashboard.RegieApp
{
    /// <summary>Piles, widgets selon le moment, couleurs selon la valeur, bilan de la semaine, contrôle avant partie, messages calmes, lanceur, arrêt de la musique, recherche et visite.</summary>
    public partial class RegieBoard
    {
        void PlusStart()
        {
            Every(TimeSpan.FromSeconds(1), WatchMoments);
            Every(TimeSpan.FromMilliseconds(500), SleepTick);
            Every(TimeSpan.FromSeconds(60), WeekCheck);
            if (!config.TourTold)
            {
                int wait = 0;
                Every(TimeSpan.FromSeconds(10), () =>
                {
                    if (config.TourTold || !Seen || liveGame != null || overlay.Visibility == Visibility.Visible || editing || wait++ < 1) return;
                    config.TourTold = true; SaveConfig(); TourInvite();
                });
            }
        }

        void PlusStop() { SleepStop(true); missed.Clear(); gameTintFor = null; }

        // ---------------------------------------------------------------- à certains moments seulement

        DateTime musicHeard = DateTime.MinValue;
        string momentSig;

        bool MomentOk(BlockPlace b)
        {
            string when = Widgets.Get(b, Moments.Key);
            if (when.Length == 0 || still || editing) return true;
            return Moments.Ok(when, liveGame != null, discord != null && discord.InVoice, (DateTime.Now - musicHeard).TotalSeconds < 8, when == "soir" && NightTime.Is(config, DateTime.Now));
        }

        void WatchMoments()
        {
            if (editing || !Seen) return;
            var all = layout.Where(b => Blocks.IsWidget(b.Id) && !b.Hidden).ToList();
            Func<string, bool> uses = v => all.Any(b => Widgets.Get(b, Moments.Key) == v) || AllWidgets().Any(x => Widgets.Get(x.Place, Moments.Key) == v);
            if (uses("musique"))
            {
                MediaWatch.Want();
                var s = MediaWatch.Pick(MediaWatch.Latest(), "");
                if (s != null && s.Playing) musicHeard = DateTime.Now;   // entre deux morceaux, le widget ne clignote pas
            }
            string sig = layoutKey + "|" + string.Concat(all.Select(b => MomentOk(b) ? "1" : "0"));
            if (sig == momentSig) return;
            momentSig = sig;
            foreach (var b in all)
            {
                Grid slot;
                if (b.W > 0 && slots.TryGetValue(b.Id, out slot)) slot.Visibility = MomentOk(b) ? Visibility.Visible : Visibility.Collapsed;
            }
            StreamsSoon();
        }

        // ---------------------------------------------------------------- une pile de widgets

        readonly Dictionary<string, string> pileAt = new Dictionary<string, string>();   // pile -> le widget montré

        Widget BuildPile(BlockPlace b)
        {
            var items = Groups.Parse(Widgets.Get(b, "items")).OrderBy(k => k.Y).ThenBy(k => k.X).ToList();
            var kids = new List<Widget>();
            var host = new Grid();
            foreach (var c in items)
            {
                var k = BuildWidget(c);
                k.View.Margin = new Thickness(0);
                host.Children.Add(k.View); kids.Add(k);
            }
            groupKids[b.Id] = kids;
            if (kids.Count == 0) return new Widget { Place = b, View = Shell_(Hint("Pile vide. Dans « Organiser », sa roue ouvre son contenu : ajoute des widgets, ils se montrent l'un après l'autre."), 10) };

            var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 1) };
            host.Children.Add(dots);
            int delay; int.TryParse(Widgets.Get(b, "piledef"), out delay);
            int at = 0;
            string was;
            if (pileAt.TryGetValue(b.Id, out was)) at = Math.Max(0, kids.FindIndex(k => k.Place.Id == was));
            var changed = DateTime.Now;
            var on = kids.Select(k => MomentOk(k.Place)).ToArray();
            Action show = () =>
            {
                for (int i = 0; i < kids.Count; i++) kids[i].View.Visibility = i == at && on[i] ? Visibility.Visible : Visibility.Collapsed;
                pileAt[b.Id] = kids[at].Place.Id; changed = DateTime.Now;
                dots.Visibility = on.Count(x => x) > 1 ? Visibility.Visible : Visibility.Collapsed;
                for (int i = 0; i < dots.Children.Count; i++)
                {
                    var hit = (Border)dots.Children[i];
                    hit.Visibility = on[i] ? Visibility.Visible : Visibility.Collapsed;
                    var d = (Border)hit.Child; d.Background = i == at ? Ui.Accent : Ui.Dim; d.Width = i == at ? 14 : 6; d.Opacity = i == at ? 1 : .55;
                }
                try { if (!still && kids[at].Tick != null) kids[at].Tick(); } catch { }
            };
            Action<int> go = dir =>
            {
                for (int n = 1; n <= kids.Count; n++)
                {
                    int to = ((at + dir * n) % kids.Count + kids.Count) % kids.Count;
                    if (!on[to]) continue;
                    if (to == at) return;
                    at = to; show(); StreamsSoon();
                    if (!still && config.SmoothPages) kids[at].View.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)) { FillBehavior = FillBehavior.Stop });
                    return;
                }
            };
            for (int i = 0; i < kids.Count; i++)
            {
                int k = i;
                var hit = new Border { Background = Brushes.Transparent, Padding = new Thickness(3, 4, 3, 4), Cursor = Cursors.Hand, ToolTip = Blocks.TitleOf(kids[i].Place), Child = new Border { Height = 6, Width = 6, CornerRadius = new CornerRadius(3) } };
                hit.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (editing) return; at = k; show(); StreamsSoon(); };
                dots.Children.Add(hit);
            }
            host.Background = Brushes.Transparent;
            // un curseur ou une liste garde sa molette : seuls les autres widgets font tourner la pile
            host.MouseWheel += (s, e) => { if (still || editing) return; e.Handled = true; go(e.Delta > 0 ? -1 : 1); };
            if (!on[at]) { int first = Array.IndexOf(on, true); if (first >= 0) at = first; }
            show();
            var w = new Widget { Place = b, View = host };
            w.Tick = () =>
            {
                bool moved = false;
                for (int i = 0; i < kids.Count; i++)
                {
                    bool ok = MomentOk(kids[i].Place);
                    if (ok == on[i]) continue;
                    on[i] = ok; moved = true;
                    if (ok && Widgets.Get(kids[i].Place, Moments.Key).Length > 0) at = i;   // son moment commence : il passe devant
                }
                if (moved) { if (!on[at]) { int first = Array.IndexOf(on, true); if (first >= 0) at = first; } show(); StreamsSoon(); }
                if (delay > 0 && !host.IsMouseOver && (DateTime.Now - changed).TotalSeconds >= delay) go(1);
                try { if (kids[at].Tick != null) kids[at].Tick(); } catch { }
            };
            w.Demo = () => { foreach (var k in kids) { try { if (k.Demo != null) k.Demo(); else if (k.Tick != null) k.Tick(); } catch { } } };
            return w;
        }

        /// <summary>Dans un groupe ordinaire : chaque widget suit aussi son moment.</summary>
        void GroupMoments(List<Widget> kids)
        {
            foreach (var k in kids) if (Widgets.Get(k.Place, Moments.Key).Length > 0) k.View.Visibility = MomentOk(k.Place) ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---------------------------------------------------------------- couleur selon la valeur

        static readonly Dictionary<string, KeyValuePair<DateTime, double>> diskFree = new Dictionary<string, KeyValuePair<DateTime, double>>();

        double ReactValue(BlockPlace b)
        {
            string kind = Blocks.KindOf(b.Id), m = Widgets.Get(b, "m", "ping");
            if (still || editing)
            {
                if (kind == Widgets.Disque) return 412;
                if (kind == Widgets.Batteries) return 64;
                return m == "ping" ? 34 : m == "box" ? 2 : m == "gpu" ? 91 : m == "cpu" ? 46 : m == "gpuc" ? 71 : m == "cpuc" ? 83 : m == "ram" ? 6.2 : m == "vram" ? 78 : 144;
            }
            if (kind == Widgets.Batteries)
            {
                var l = BatteriesApp.Store.Latest;
                var on = l == null ? null : l.ToList().Where(r => !r.Off && !r.Charging && r.Percent >= 0).ToList();
                return on == null || on.Count == 0 ? -1 : on.Min(r => r.Percent);
            }
            if (kind == Widgets.Disque)
            {
                string letter = (Widgets.Get(b, "d", "C") + "C").Substring(0, 1).ToUpperInvariant();
                KeyValuePair<DateTime, double> had;
                lock (diskFree) if (!diskFree.TryGetValue(letter, out had)) had = new KeyValuePair<DateTime, double>(DateTime.MinValue, -1);
                if ((DateTime.Now - had.Key).TotalSeconds > 60)
                {
                    lock (diskFree) diskFree[letter] = new KeyValuePair<DateTime, double>(DateTime.Now, had.Value);
                    Task.Run(() => { double v = FreeGo(letter); lock (diskFree) diskFree[letter] = new KeyValuePair<DateTime, double>(DateTime.Now, v); });
                }
                return had.Value;
            }
            var g = liveGame; var s = g == null ? null : g.Last;
            if (m == "fps") return TraficApp.Frames.Now(g == null ? null : g.Exe);
            if (m == "cpuc")
            {
                if (g != null && liveCpuTemp > 0) return liveCpuTemp;
                var sn = MonPcApp.Sensors.Latest(); return sn == null || sn.CpuTemp <= 0 ? -1 : sn.CpuTemp;
            }
            if (s != null)
                switch (m)
                {
                    case "ping": return !s.HasNet ? -1 : s.NetLost > 0 ? 9999 : s.NetMs;
                    case "box": return !s.HasNet ? -1 : s.BoxLost > 0 ? 9999 : s.BoxMs;
                    case "gpu": return s.HasGpu ? s.Gpu : -1;
                    case "gpuc": return s.HasGpu ? s.GpuC : -1;
                    case "vram": return s.HasGpu && s.VramTotalMo > 0 ? s.VramPct : -1;
                    case "ram": return s.RamFreeMo / 1024.0;
                    case "cpu": return s.CpuTotal;
                }
            var idle = IdleProbe.Latest;
            if (idle == null || g != null) return -1;
            switch (m)
            {
                case "ping": return !idle.HasNet ? -1 : idle.NetLost ? 9999 : idle.NetMs;
                case "box": return !idle.HasBox ? -1 : idle.BoxLost ? 9999 : idle.BoxMs;
                case "gpu": return idle.Gpu;
                case "gpuc": return idle.GpuC > 0 ? idle.GpuC : -1;
                case "vram": return idle.VramPct;
                case "ram": return idle.RamFreeMo < 0 ? -1 : idle.RamFreeMo / 1024;
                case "cpu": return idle.Cpu;
            }
            return -1;
        }

        static double FreeGo(string letter) { try { var d = new DriveInfo(letter); return d.IsReady ? d.AvailableFreeSpace / 1073741824.0 : -1; } catch { return -1; } }

        static readonly Color[] ReactColors = { Color.FromRgb(0x2F, 0xC8, 0x7A), Color.FromRgb(0xFF, 0xA5, 0x2E), Color.FromRgb(0xF2, 0x48, 0x4E) };

        void React(Widget w)
        {
            var b = w.Place;
            string how = Widgets.Get(b, Reactions.Key);
            if (how.Length == 0 || !Reactions.Can(Blocks.KindOf(b.Id))) return;
            var view = w.View;
            var dressed = view as Grid;
            var plate = dressed == null ? null : dressed.Children.OfType<LookPlate>().FirstOrDefault();
            var under = new Border { CornerRadius = new CornerRadius(12), IsHitTestVisible = false };
            var edge = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2), IsHitTestVisible = false };
            var wrap = new Grid();
            wrap.Children.Add(under); wrap.Children.Add(view); wrap.Children.Add(edge);
            int shown = -2, next = -2;
            Action<int> paint = level =>
            {
                if (level == shown) return;
                shown = level;
                if (level < 0) { under.Background = null; edge.BorderBrush = null; if (plate != null) plate.Show(null); return; }
                var c = ReactColors[level];
                edge.BorderBrush = new SolidColorBrush(c);
                if (how != "fond") return;
                var fill = new LinearGradientBrush(Ink.Fade(c, .42), Ink.Fade(c, .2), 90);
                if (plate != null) plate.Show(fill); else under.Background = fill;
            };
            Action<bool> look = now =>
            {
                int level; try { level = Reactions.Level(b, ReactValue(b)); } catch { level = -1; }
                if (now || level == next || shown == -2) paint(level);   // deux fois de suite : un pic seul ne fait pas clignoter
                next = level;
            };
            Action tick = w.Tick, demo = w.Demo;
            w.View = wrap;
            w.Tick = () => { if (tick != null) tick(); look(false); };
            if (demo != null) w.Demo = () => { demo(); look(true); };
        }

        // ---------------------------------------------------------------- le bilan de la semaine

        void WeekCheck()
        {
            if (still || !Seen || liveGame != null || editing) return;
            string monday = WeekStats.MondayOf(DateTime.Now).ToString("yyyy-MM-dd");
            if (config.WeekTold == monday) return;
            bool first = config.WeekTold.Length == 0 && PlayClock.Evening(DateTime.Now).DayOfWeek != DayOfWeek.Monday;   // installé en cours de semaine : on attend lundi
            config.WeekTold = monday; SaveConfig();
            if (first || !config.WeekReport) return;
            var last = WeekStats.MondayOf(DateTime.Now).AddDays(-7);
            Task.Run(() => { int n; return RustDiagApp.LagHistory.All(out n); }).ContinueWith(t => Ui_(() =>
            {
                if (t.IsFaulted) { var ignored = t.Exception; return; }
                var w = WeekStats.Of(t.Result, last);
                if (w.Total < 30) return;
                LogLine("Ta semaine de jeu : " + Span2(w.Total), string.Join(", ", w.Games.Take(3).Select(x => x.Key + " " + Span2(x.Value))), 0);
                Wake(); ToastCard(WeekView(w), Ui.Accent, 40);
            }));
        }

        static FrameworkElement WeekView(WeekStats w)
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Label("Ta semaine de jeu", 11.5, Ui.Dim, FontWeights.SemiBold));
            sp.Children.Add(Ui.Label(Span2(w.Total), 21, Ui.Text, FontWeights.Bold));
            string cmp = w.Compare();
            if (cmp.Length > 0) sp.Children.Add(Ui.Label(cmp, 12, Ui.Dim, FontWeights.Normal));
            var games = new StackPanel { Margin = new Thickness(0, 8, 0, 4) };
            foreach (var g in w.Games.Take(3))
            {
                var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
                var v = Ui.Label(Span2(g.Value), 12.5, Ui.Dim, FontWeights.SemiBold); DockPanel.SetDock(v, Dock.Right); v.Margin = new Thickness(14, 0, 0, 0); row.Children.Add(v);
                var n = Ui.Label(g.Key, 13, Ui.Text, FontWeights.SemiBold); n.TextTrimming = TextTrimming.CharacterEllipsis; row.Children.Add(n);
                games.Children.Add(row);
            }
            sp.Children.Add(games);
            sp.Children.Add(new TextBlock { Text = string.Join("  ·  ", WeekFacts(w)), TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12 });
            return sp;
        }

        static List<string> WeekFacts(WeekStats w)
        {
            var l = new List<string>();
            if (w.BestEvening > 0) l.Add("Plus grosse journée : " + w.BestDay.ToString("dddd", FrC) + ", " + Span2(w.BestEvening));
            if (w.Ping > 0) l.Add("Ping moyen " + Math.Round(w.Ping) + " ms");
            if (w.Heat > 0) l.Add("Carte à " + Math.Round(w.Heat) + " °C au plus");
            l.Add(w.Lags == 0 ? "Aucun lag signalé" : w.Lags + (w.Lags > 1 ? " lags signalés" : " lag signalé"));
            return l;
        }

        Widget BuildWeek(BlockPlace b)
        {
            List<RustDiagApp.GameSession> src = null;
            bool past = Widgets.Get(b, "s") == "1";
            var wp = PlayedWidget(b, new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                var st = WeekStats.Of(src ?? PlayedNow(), WeekStats.MondayOf(DateTime.Now).AddDays(past ? -7 : 0));
                double head = Head5(dc, ink, past ? "Ma semaine dernière" : "Ma semaine de jeu", w, h);
                if (st.Total < 1) { Pen2.Text(dc, src == null && played == null ? "…" : "Pas encore joué", w / 2, head + (h - head) / 2, w * .9, h * .3, ink.Faint, ink.Face, 16); return; }
                double big = Math.Max(22, Math.Min(46, h * .17)), y = head + big * .5;
                Pen2.Text(dc, Span2(st.Total), 2, y, w * .6, big, ink.Line(new Rect(0, head, w, big)), ink.Bold, 44, TextAlignment.Left);
                string cmp = st.Before < 1 ? "" : (st.Total >= st.Before ? "+ " : "− ") + Span2(Math.Abs(st.Total - st.Before));
                if (cmp.Length > 0 && w > 150) Line(dc, cmp, w - 2, y, w * .36, Math.Max(10, Math.Min(15, big * .4)), ink.Soft, ink.Bold, TextAlignment.Right);
                y = head + big + 6;
                var facts = WeekFacts(st);
                double line = Math.Max(13, Math.Min(19, h * .07));
                int nf = h - y > line * 5 ? Math.Min(facts.Count, 3) : h - y > line * 3.4 ? 1 : 0;
                double room = h - y - nf * line;
                int n = Math.Min(st.Games.Count, Math.Min(5, Math.Max(1, (int)(room / 24))));
                double rh = Math.Min(40, room / n), fs = Math.Max(9, Math.Min(15, rh * .42)), bar = Math.Max(3, Math.Min(7, rh * .16));
                for (int i = 0; i < n; i++)
                {
                    double cy = y + rh * i + rh * .34, yb = cy + fs * .74;
                    Line(dc, st.Games[i].Key, 2, cy, w - fs * 5 - 4, fs, ink.Main, i == 0 ? ink.Bold : ink.Face, TextAlignment.Left);
                    Line(dc, Span2(st.Games[i].Value), w - 2, cy, fs * 5, fs * .9, ink.Soft, ink.Bold, TextAlignment.Right);
                    dc.DrawRoundedRectangle(ink.Rail, null, new Rect(2, yb, w - 4, bar), bar / 2, bar / 2);
                    dc.DrawRoundedRectangle(new SolidColorBrush(Ink.Mix(ink.A, ink.B, n == 1 ? 0 : i / (double)(n - 1))), null, new Rect(2, yb, Math.Max(bar, (w - 4) * st.Games[i].Value / st.Games[0].Value), bar), bar / 2, bar / 2);
                }
                for (int i = 0; i < nf; i++) Line(dc, facts[i], 2, h - (nf - i - .5) * line, w - 4, Math.Max(9, line * .68), ink.Soft, ink.Face, TextAlignment.Left);
            }), () =>
            {
                src = FakeRecords();
                var mon = WeekStats.MondayOf(DateTime.Now).AddDays(past ? -7 : 0);
                for (int i = 0; i < src.Count; i++) { double len = src[i].Minutes; src[i].Start = mon.AddDays(i % 4).AddHours(20); src[i].End = src[i].Start.AddMinutes(len); }
                src.Add(new RustDiagApp.GameSession { Game = "Rust", Start = mon.AddDays(-3).AddHours(14), End = mon.AddDays(-3).AddHours(23.2) });
            });
            wp.Empty = "Pas encore joué"; wp.Title = "Ma semaine";
            wp.Items = () =>
            {
                var st = WeekStats.Of(src ?? PlayedNow(), WeekStats.MondayOf(DateTime.Now).AddDays(past ? -7 : 0));
                if (st.Total < 1) return new List<LookItem>();
                wp.Title = (past ? "Semaine dernière : " : "Ma semaine : ") + Span2(st.Total) + (st.Before < 1 ? "" : (st.Total >= st.Before ? "  (+ " : "  (− ") + Span2(Math.Abs(st.Total - st.Before)) + ")");
                return st.Games.Select(x => new LookItem { Name = x.Key, Value = Span2(x.Value), Share = x.Value }).ToList();
            };
            return wp;
        }

        // ---------------------------------------------------------------- avant la partie

        void PreCheck(string game, string exe)
        {
            if (still || !config.GameCheck) return;
            var began = gameLog;
            Task.Run(() =>
            {
                var st = new EatState();
                ReadEaters(false, st); NetRate.Want();
                Thread.Sleep(4000);
                var apps = ReadEaters(false, st); NetRate.Want();
                Thread.Sleep(600);
                var mem = (ReadEaters(true, new EatState()) ?? new List<Eater>()).Where(x => !string.Equals(x.Name, game, StringComparison.OrdinalIgnoreCase)).OrderByDescending(x => x.Value).FirstOrDefault();
                double ram = -1;
                try { using (var c = new PerformanceCounter("Memory", "Available MBytes")) ram = c.NextValue() / 1024; } catch { }
                var letters = new List<string> { "C" };
                string path = GamePath(exe);
                if (!string.IsNullOrEmpty(path) && path.Length > 1 && path[1] == ':' && char.ToUpperInvariant(path[0]) != 'C') letters.Add(path.Substring(0, 1).ToUpperInvariant());
                return PreGame.Lines(NetRate.In, apps, ram, mem, letters.Select(x => new KeyValuePair<string, double>(x, FreeGo(x))).ToList(), game);
            }).ContinueWith(t => Ui_(() =>
            {
                if (t.IsFaulted) { var ignored = t.Exception; return; }
                if (t.Result.Count == 0 || !ReferenceEquals(began, gameLog)) return;   // rien ne gêne, ou la partie est déjà finie
                Warn(t.Result.Count == 1 ? "Ça peut gêner ta partie" : t.Result.Count + " choses peuvent gêner ta partie", string.Join("\n", t.Result), Orange);
            }));
        }

        /// <summary>Le chemin du programme du jeu lancé.</summary>
        static string GamePath(string exe)
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(exe ?? "");
            if (name.Length == 0) return null;
            string path = null;
            foreach (var p in Process.GetProcessesByName(name)) using (p) if (path == null) try { path = GameNames.PathOf(p.Id); } catch { }
            return path;
        }

        // ---------------------------------------------------------------- un jeu commence ou finit

        Color? gameTint;
        string gameTintFor;

        void GameBegins(RustDiagApp.RustDiagPage.LiveGame g)
        {
            missed.Clear();
            if (still) return;
            if ((DateTime.Now - g.Started).TotalMinutes < 2) PreCheck(g.Game, g.Exe);
            string exe = Pages.Exe(g.Exe);
            Task.Run(() => GamePath(g.Exe)).ContinueWith(t => Ui_(() =>
            {
                string old;
                if (t.IsFaulted) { var ignored = t.Exception; return; }
                if (string.IsNullOrEmpty(t.Result) || exe.Length == 0 || (config.GamePaths.TryGetValue(exe, out old) && old == t.Result)) return;
                config.GamePaths[exe] = t.Result; SaveConfig();
            }));
        }

        void GameEnds()
        {
            gameTintFor = null;
            if (missed.Count == 0) return;
            var l = missed.ToList(); missed.Clear();
            string title = l.Count == 1 ? "Un message pendant ta partie" : l.Count + " messages pendant ta partie";
            if (!onScreen) { try { Shell.Current.Notify(title, QuietChat.Summary(l), "regie"); } catch { } return; }
            var view = WarnView(title, QuietChat.Summary(l) + ". Clique pour les lire.", Ui.Accent, "");
            view.MouseLeftButtonUp += (s, e) => ShowMissed(l);
            ToastCard(view, Ui.Accent, 30);
        }

        /// <summary>La couleur du jeu lancé : celle de son affiche Steam, sinon de son icône.</summary>
        Color? GameTint()
        {
            var g = liveGame;
            if (g == null || !config.GameAccent) return null;
            if (gameTintFor == g.Exe + g.Game) return gameTint;
            gameTintFor = g.Exe + g.Game; gameTint = null;
            string name = g.Game, exe = g.Exe, mine = gameTintFor;
            Task.Run(() =>
            {
                string root = SteamGame.Root();
                var s = SteamGame.Installed(root).FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
                var img = s == null ? null : LoadSmall(SteamGame.Poster(root, s.Id), 120);
                return (img == null ? null : CoverColor.Of(img)) ?? CoverColor.Of(ExeIcon(GamePath(exe)));
            }).ContinueWith(t => Ui_(() => { if (t.IsFaulted) { var ignored = t.Exception; return; } if (gameTintFor == mine) { gameTint = t.Result; WatchCover(); } }));
            return null;
        }

        static BitmapSource LoadSmall(string file, int width)
        {
            if (string.IsNullOrEmpty(file)) return null;
            try
            {
                var bi = new BitmapImage();
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = width; bi.StreamSource = fs; bi.EndInit();
                }
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        static BitmapSource ExeIcon(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return null;
            try
            {
                using (var ico = System.Drawing.Icon.ExtractAssociatedIcon(exe))
                {
                    var src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    src.Freeze();
                    return src;
                }
            }
            catch { return null; }
        }

        // ---------------------------------------------------------------- moins de messages en jeu

        readonly List<KeptMessage> missed = new List<KeptMessage>();

        /// <summary>Un message Discord : affiché, ou gardé pour la fin de la partie.</summary>
        void ChatNews(DiscordNotification n)
        {
            KeepMessage(n);
            if (config.QuietChat && liveGame != null && !QuietChat.Shown(config.QuietFriends, n.Title))
            {
                missed.Add(new KeptMessage { Title = n.Title ?? "Discord", Body = n.Body ?? "", IconUrl = n.IconUrl, When = DateTime.Now });
                if (missed.Count > 60) missed.RemoveAt(0);
                return;
            }
            Toast(n);
        }

        void ShowMissed(List<KeptMessage> l)
        {
            overlay.Children.Clear();
            var sp = new StackPanel { Width = 480 };
            sp.Children.Add(Ui.Label("Pendant ta partie", 20, Ui.Text, FontWeights.SemiBold));
            var list = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            foreach (var m in l.AsEnumerable().Reverse()) ListRow(list, m.Title, m.Body.Length > 400 ? m.Body.Substring(0, 400) + "…" : m.Body, m.When.ToString("HH:mm"), Ui.Accent, null, null);
            sp.Children.Add(list);
            var close = Ui.TextButton("Fermer", () => overlay.Visibility = Visibility.Collapsed, true);
            close.HorizontalAlignment = HorizontalAlignment.Right; close.Margin = new Thickness(0, 12, 0, 0);
            sp.Children.Add(close);
            ShowCard(sp);
        }

        Action BuildQuietSettings(StackPanel p)
        {
            var t = Ui.SectionTitle("PENDANT UNE PARTIE"); t.Margin = new Thickness(0, 18, 0, 4); p.Children.Add(t);
            var on = Toggle(p, "N'afficher que les messages de certaines personnes", config.QuietChat);
            var box = Field(p, "Leurs noms dans Discord, séparés par des virgules");
            box.Text = config.QuietFriends; box.MaxLength = 400;
            box.PreviewMouseLeftButtonDown += (s, e) => WantKeyboard();
            var row = new WrapPanel();
            var names = (still ? new[] { "Léa", "Kévin" } : kept.Select(m => QuietChat.Who(m.Title)).Concat(members.Values.Where(x => x.Data != null && (discord == null || x.Data.Id != discord.SelfId)).Select(x => x.Data.Name)))
                .Where(x => !string.IsNullOrEmpty(x)).Distinct().Take(10);
            foreach (var x in names)
            {
                string n = x;
                var c = Mini("+ " + n, () => { if (!QuietChat.Names(box.Text).Contains(n, StringComparer.OrdinalIgnoreCase)) box.Text = string.Join(", ", QuietChat.Names(box.Text).Concat(new[] { n })); }, false);
                c.Margin = new Thickness(0, 0, 5, 5); row.Children.Add(c);
            }
            p.Children.Add(row);
            Explain(p, "Les autres messages t'attendent dans une liste à la fin de la partie. Personne dans la case : aucun message pendant que tu joues. Le son et les bulles de Discord lui-même se règlent dans Discord.");
            return () => { config.QuietChat = on(); config.QuietFriends = string.Join(", ", QuietChat.Names(box.Text)); };
        }

        // ---------------------------------------------------------------- lancer un jeu

        class GameTile { public LaunchItem It; public ImageSource Img; }

        Widget BuildLauncher(BlockPlace b)
        {
            var grid = new System.Windows.Controls.Primitives.UniformGrid();
            var empty = Hint("Aucun jeu trouvé pour l'instant. Ceux de Steam arrivent tout seuls, les autres après une première partie suivie."); empty.Visibility = Visibility.Collapsed;
            var root = new Grid(); root.Children.Add(grid); root.Children.Add(empty);
            var view = Shell_(root, 8);
            string span = Widgets.Get(b, "p");
            bool names = Widgets.Get(b, "noms") != "0";
            var tiles = new List<GameTile>(); string sig = null; bool busy = false; DateTime read = DateTime.MinValue, launched = DateTime.MinValue;
            int cols = 1, rows = 1, turn = 0;
            string how = Allure(b); DateTime turned = DateTime.Now;
            if (how == "dock") { root.Children.Remove(grid); grid.HorizontalAlignment = HorizontalAlignment.Center; root.Children.Add(new Border { Child = grid, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, CornerRadius = new CornerRadius(20), Padding = new Thickness(7), Background = new LinearGradientBrush(Color.FromArgb(0x38, 255, 255, 255), Color.FromArgb(0x12, 255, 255, 255), 60), BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)), BorderThickness = new Thickness(1) }); }
            Func<int> fits = () =>
            {
                double w = Math.Max(40, view.ActualWidth - 16), h = Math.Max(40, view.ActualHeight - 16);
                if (how == "une") { cols = rows = 1; return 8; }
                if (how == "dock") { rows = 1; cols = Math.Max(1, Math.Min(12, (int)((w - 16) / Math.Max(34, Math.Min(84, h - 18))))); return cols; }
                if (how == "rond") { rows = Math.Max(1, Math.Min(4, (int)Math.Round(h / 120))); cols = Math.Max(1, Math.Min(12, (int)Math.Round(w / (h / rows * .86)))); return cols * rows; }
                rows = Math.Max(1, Math.Min(4, (int)Math.Round(h / 170))); cols = Math.Max(1, Math.Min(12, (int)Math.Round(w / (h / rows * .68))));
                return cols * rows;
            };
            Action draw = () =>
            {
                int n = fits();
                grid.Children.Clear(); grid.Columns = cols; grid.Rows = rows;
                empty.Visibility = tiles.Count == 0 && sig != null ? Visibility.Visible : Visibility.Collapsed;
                if (how == "dock") grid.Columns = Math.Max(1, Math.Min(cols, tiles.Count));
                foreach (var x in how == "une" && tiles.Count > 0 ? new[] { tiles[turn % tiles.Count] } : tiles.Take(n))
                {
                    var it = x.It;
                    var g = new Grid();
                    bool poster = x.Img != null && x.Img.Height > x.Img.Width * 1.2;
                    if (poster) g.Background = new ImageBrush(x.Img) { Stretch = Stretch.UniformToFill };
                    else if (x.Img != null) g.Children.Add(new Image { Source = x.Img, Stretch = Stretch.Uniform, MaxWidth = 56, MaxHeight = 56, Margin = new Thickness(8, 8, 8, 26) });
                    else g.Children.Add(new Viewbox { Child = Ui.Glyph("", 24, Ui.Dim), MaxHeight = 44, Margin = new Thickness(10, 8, 10, 26) });
                    var say = Ui.Label(it.Name, 11.5, Brushes.White, FontWeights.SemiBold); say.TextTrimming = TextTrimming.CharacterEllipsis; say.HorizontalAlignment = HorizontalAlignment.Center;
                    var foot = new Border { VerticalAlignment = VerticalAlignment.Bottom, Padding = new Thickness(6, 16, 6, 6), Child = say, Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0xD8, 0, 0, 0), 90), Visibility = names || !poster ? Visibility.Visible : Visibility.Collapsed };
                    g.Children.Add(foot);
                    var box = new Border { Margin = new Thickness(4), CornerRadius = new CornerRadius(9), Background = Ui.Hover, Child = g, Cursor = Cursors.Hand, ToolTip = "Lancer " + it.Name + (it.Minutes >= 1 ? "\n" + Span2(it.Minutes) + " de jeu" : "") };
                    if (how == "rond" || how == "dock")
                    {
                        // une pastille ronde ou une icône carrée, qui grossit sous la souris
                        double rad = how == "rond" ? 999 : 14; box.CornerRadius = new CornerRadius(rad); box.Background = Brushes.Transparent; box.HorizontalAlignment = HorizontalAlignment.Center; box.VerticalAlignment = VerticalAlignment.Center;
                        if (!poster) { g.Background = new LinearGradientBrush(Ink.Of(b).A, Ink.Of(b).B, 45); if (x.Img == null) { g.Children.Clear(); g.Children.Add(new Viewbox { Child = Ui.Label(it.Name.Substring(0, 1).ToUpper(), 24, Brushes.White, FontWeights.Bold), Margin = new Thickness(14) }); g.Children.Add(foot); } }
                        foot.Visibility = Visibility.Collapsed;
                        double tw = Math.Max(30, (view.ActualWidth - 32) / grid.Columns - 8), th = Math.Max(30, (view.ActualHeight - (how == "dock" ? 38 : 16)) / rows - 8 - (how == "rond" && names ? 18 : 0)), side = Math.Min(tw, Math.Min(th, how == "dock" ? 76 : 200)); box.Width = box.Height = side;
                        g.SizeChanged += (s, e) => g.Clip = how == "rond" ? (Geometry)new EllipseGeometry(new Rect(0, 0, g.ActualWidth, g.ActualHeight)) : new RectangleGeometry(new Rect(0, 0, g.ActualWidth, g.ActualHeight), rad, rad);
                        Magnify(box, how == "dock" ? 1.22 : 1.1, how == "dock" ? 1 : .5);
                    }
                    else
                    {
                        g.SizeChanged += (s, e) => g.Clip = new RectangleGeometry(new Rect(0, 0, g.ActualWidth, g.ActualHeight), 9, 9);
                        box.MouseEnter += (s, e) => g.Opacity = .82; box.MouseLeave += (s, e) => g.Opacity = 1;
                    }
                    if (how == "une")
                    {
                        say.FontSize = Math.Max(13, Math.Min(26, view.ActualHeight * .09)); foot.Visibility = Visibility.Visible; foot.Padding = new Thickness(10, 30, 10, 12);
                        if (!poster) { g.Background = new LinearGradientBrush(Fx.Darker(Ink.Of(b).A, .2), Fx.Darker(Ink.Of(b).B, .3), 45); }
                        FadeIn(g);
                    }
                    box.MouseLeftButtonUp += (s, e) =>
                    {
                        if (still || editing) return;
                        e.Handled = true;
                        if ((DateTime.Now - launched).TotalSeconds < 5) return;   // un double clic ne lance pas deux fois
                        launched = DateTime.Now; foot.Visibility = Visibility.Visible;
                        try { Shell_Open(it.Target); say.Text = "Lancement…"; } catch { say.Text = "Introuvable"; }
                        var back = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
                        back.Tick += (o, a) => { back.Stop(); say.Text = it.Name; foot.Visibility = how == "rond" || how == "dock" ? Visibility.Collapsed : how == "une" || names || !poster ? Visibility.Visible : Visibility.Collapsed; };
                        back.Start();
                    };
                    if (how == "rond" && names)
                    {
                        var under = Ui.Label(it.Name, 11, Ui.Text, FontWeights.SemiBold); under.TextTrimming = TextTrimming.CharacterEllipsis; under.HorizontalAlignment = HorizontalAlignment.Center; under.MaxWidth = Math.Max(40, (view.ActualWidth - 16) / cols - 6);
                        var cell = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; box.Margin = new Thickness(4, 2, 4, 2); cell.Children.Add(box); cell.Children.Add(under); grid.Children.Add(cell);
                    }
                    else grid.Children.Add(box);
                }
            };
            view.SizeChanged += (s, e) => { int had = cols * rows; if (fits() != had || grid.Columns != cols) { draw(); read = DateTime.MinValue; } };
            var wd = new Widget { Place = b, View = view };
            wd.Tick = () =>
            {
                WantPlayed();
                if (how == "une" && tiles.Count > 1 && !Frozen && !view.IsMouseOver && (DateTime.Now - turned).TotalSeconds >= 7) { turned = DateTime.Now; turn++; draw(); }
                if (played == null || busy || !view.IsVisible || view.ActualWidth < 10 || (DateTime.Now - read).TotalMinutes < 10) return;
                busy = true; read = DateTime.Now;
                int n = fits(); string was = sig;
                var src = played.ToList(); var seen = new Dictionary<string, string>(config.GamesSeen); var paths = new Dictionary<string, string>(config.GamePaths);
                var from = span == "tout" ? DateTime.MinValue : DateTime.Today.AddDays(span == "semaine" ? -6 : -29);
                Task.Run(() =>
                {
                    string steam = SteamGame.Root();
                    var l = LaunchItem.List(src, from, SteamGame.Installed(steam), seen, paths, n);
                    string now = string.Join("|", l.Select(x => x.Target));
                    if (now == was) return null;
                    return Tuple.Create(now, l.Select(x => new GameTile { It = x, Img = x.Exe != null ? ExeIcon(x.Exe) : LoadSmall(SteamGame.Poster(steam, x.Target.Substring(x.Target.LastIndexOf('/') + 1)), 240) }).ToList());
                }).ContinueWith(t => Ui_(() => { busy = false; if (t.IsFaulted) { var ignored = t.Exception; return; } if (t.Result == null) return; sig = t.Result.Item1; tiles = t.Result.Item2; draw(); }));
            };
            wd.Demo = () => { sig = "x"; tiles = new[] { "Rust", "Counter-Strike 2", "Factorio", "Valheim", "Phasmophobia", "RimWorld", "Project Zomboid", "Lethal Company" }.Select(x => new GameTile { It = new LaunchItem { Name = x, Target = "x" } }).ToList(); draw(); };
            return wd;
        }

        // ---------------------------------------------------------------- la musique qui s'arrête toute seule

        readonly SleepTimer sleeper = new SleepTimer();
        string sleepKey;

        /// <summary>L'appli dont la musique s'éteint : celle qui joue, sinon Spotify.</summary>
        AppRow SleepRow()
        {
            if (sleepKey != null) { AppRow had; return apps.TryGetValue(sleepKey, out had) ? had : null; }
            MediaWatch.Want();
            var s = MediaWatch.Pick(MediaWatch.Latest(), "");
            string name = s == null ? "" : MediaWatch.AppName(s.App);
            var row = name.Length == 0 ? null : apps.Values.FirstOrDefault(r => (r.Data.Key ?? "").IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 || (r.Data.Name ?? "").IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);
            return row ?? MusicRow();
        }

        string SleepPress(string p)
        {
            if (sleeper.On) { SleepStop(true); return "Annulé"; }
            int m = SleepTimer.Minutes(p);
            sleepKey = null; sleeper.Go(DateTime.Now.AddMinutes(m));
            return "Arrêt dans " + m + " min";
        }

        void SleepTick()
        {
            if (!sleeper.On) return;
            MediaWatch.Want();
            var row = SleepRow();
            try
            {
                double v = sleeper.Step(row == null ? 1 : row.Data.Volume, DateTime.Now);
                if (v == -1) return;
                if (v == -3) { SleepStop(false); Toast(new DiscordNotification { Title = "Musique", Body = "Tu as touché au volume : l'arrêt est annulé." }, Ui.Accent, 6); return; }
                if (v == -2)
                {
                    var s = MediaWatch.Pick(MediaWatch.Latest(), "");
                    if (s != null && s.Playing) MediaKey(VkPlay);   // cette touche relancerait une musique déjà en pause
                    var after = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                    after.Tick += (o, e) =>
                    {
                        after.Stop();
                        if (!sleeper.On) return;
                        var still_ = MediaWatch.Pick(MediaWatch.Latest(), "");
                        bool quiet = still_ != null && !still_.Playing;
                        SleepStop(quiet);   // le volume ne revient qu'une fois la musique vraiment arrêtée : jamais de réveil en fanfare
                        LogLine(quiet ? "Musique arrêtée" : "La musique ne s'est pas mise en pause", quiet ? "À l'heure que tu avais choisie." : "Elle reste tout en bas : remonte le volume à la main.", 0);
                    };
                    sleeper.End = DateTime.MaxValue; after.Start();
                    return;
                }
                if (row == null) return;
                if (sleepKey == null) { sleepKey = row.Data.Key; glider.Drop(sleepKey); config.SleepKey = sleepKey; config.SleepSaved = sleeper.Start; SaveConfig(); }
                row.Data.Volume = (float)v; SyncApp(row);
            }
            catch { }
        }

        /// <summary>Fin ou annulation. « restore » : le volume d'avant revient.</summary>
        void SleepStop(bool restore)
        {
            if (sleeper.Fading && restore && sleepKey != null)
            {
                AppRow row;
                if (apps.TryGetValue(sleepKey, out row)) try { row.Data.Volume = (float)sleeper.Start; SyncApp(row); } catch { }
            }
            sleeper.Stop(); sleepKey = null;
            if (config.SleepSaved > 0) { config.SleepSaved = 0; config.SleepKey = ""; SaveConfig(); }
        }

        /// <summary>MyDashboard s'est arrêté net pendant la descente : le bon volume revient.</summary>
        void SleepRepair(AppAudio a)
        {
            if (still || sleeper.On || config.SleepSaved <= 0 || a.Key != config.SleepKey) return;
            double want = config.SleepSaved;
            config.SleepSaved = 0; config.SleepKey = ""; SaveConfig();
            try { if (a.Volume < want) a.Volume = (float)want; } catch { }
        }

        // ---------------------------------------------------------------- recherche dans les réglages

        class Found { public string Tab, Label, Text; public FrameworkElement At; }
        List<Found> settingsIndex;

        static void Texts(DependencyObject o, List<string> l)
        {
            var t = o as TextBlock;
            if (t != null) { if (!(t.FontFamily.Source ?? "").Contains("Icons") && !string.IsNullOrWhiteSpace(t.Text)) l.Add(t.Text.Replace("✓", "").Trim()); return; }
            foreach (var c in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) Texts(c, l);
        }

        static void IndexTab(string tab, StackPanel p, List<Found> res)
        {
            string above = null;
            foreach (var c in p.Children.OfType<FrameworkElement>())
            {
                var inner = c as StackPanel;
                if (inner != null && inner.Orientation == Orientation.Vertical) { IndexTab(tab, inner, res); continue; }
                var l = new List<string>(); Texts(c, l);
                if (l.Count == 0) continue;
                var tb = c as TextBlock;
                if (tb != null && ReferenceEquals(tb.Foreground, Ui.Faint))   // une explication : elle aide à trouver le réglage du dessus
                {
                    var of = res.LastOrDefault(x => x.Tab == tab);
                    if (of != null) { of.Text += " " + l[0]; continue; }
                }
                if (l[0].Length > 2 && l[0] == l[0].ToUpper(FrC)) l[0] = l[0].Substring(0, 1) + l[0].Substring(1).ToLower(FrC);
                bool choices = c is WrapPanel;
                string label = choices && above != null ? above : l[0];
                if (choices && above != null) { var last = res.LastOrDefault(x => x.Tab == tab && x.Label == Cut(above)); if (last != null) { last.Text += " " + string.Join(" ", l); continue; } }
                res.Add(new Found { Tab = tab, Label = Cut(label), Text = string.Join(" ", l), At = c });
                if (c is TextBlock) above = l[0];
            }
        }

        static string Cut(string s) { return s.Length > 74 ? s.Substring(0, 72).TrimEnd() + "…" : s; }

        static List<Found> FindIn(List<Found> all, string words)
        {
            var w = Fold(words).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length == 0 || all == null) return new List<Found>();
            Func<string, bool> has = t => { string f = Fold(t); return w.All(f.Contains); };
            return all.Where(x => has(x.Label)).Concat(all.Where(x => !has(x.Label) && has(x.Text))).GroupBy(x => x.Tab + x.Label).Select(x => x.First()).Take(14).ToList();
        }

        /// <summary>La case « Chercher » des réglages : les résultats remplacent l'onglet tant qu'elle est remplie.</summary>
        FrameworkElement SettingsSearch(List<KeyValuePair<string, StackPanel>> tabs, Panel bar, Panel body, StackPanel found, Action<string> open)
        {
            settingsIndex = new List<Found>();
            foreach (var t in tabs) IndexTab(t.Key, t.Value, settingsIndex);
            var mine = settingsIndex;
            var box = SmallBox(230, "Un mot, par exemple « micro » ou « écran »");
            box.PreviewMouseLeftButtonDown += (s, e) => WantKeyboard();
            var host = Hinted(box, "Chercher un réglage");
            found.Visibility = Visibility.Collapsed;
            box.TextChanged += (s, e) =>
            {
                bool on = Fold(box.Text).Length > 0;
                found.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                body.Visibility = bar.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
                found.Children.Clear();
                if (!on) return;
                var l = FindIn(mine, box.Text);
                if (l.Count == 0) found.Children.Add(ListEmpty("Aucun réglage de ce nom. Essaie un autre mot."));
                foreach (var x in l)
                {
                    var f = x;
                    var row = new DockPanel { Margin = new Thickness(12, 8, 12, 8) };
                    var where = Ui.Label(f.Tab, 11.5, Ui.Dim, FontWeights.Normal); where.Margin = new Thickness(12, 0, 0, 0); where.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(where, Dock.Right); row.Children.Add(where);
                    row.Children.Add(new TextBlock { Text = f.Label, Foreground = Ui.Text, FontSize = 13, TextWrapping = TextWrapping.Wrap });
                    var hit = Ui.Button(row, () => { box.Text = ""; open(f.Tab); Dispatcher.BeginInvoke(new Action(() => Show_(f.At)), DispatcherPriority.Loaded); }, Ui.Hover, Ui.Track, 8);
                    hit.Margin = new Thickness(0, 0, 0, 6); row.HorizontalAlignment = HorizontalAlignment.Stretch;
                    found.Children.Add(hit);
                }
            };
            return host;
        }

        /// <summary>Amène un réglage à l'écran et le fait clignoter.</summary>
        static void Show_(FrameworkElement at)
        {
            at.BringIntoView();
            at.BeginAnimation(OpacityProperty, new DoubleAnimation(1, .25, TimeSpan.FromMilliseconds(260)) { AutoReverse = true, RepeatBehavior = new RepeatBehavior(3), FillBehavior = FillBehavior.Stop });
        }

        static readonly string[] PanelTools =
        {
            "1|Thème et couleurs du tableau", "1|Thème du soir", "1|Couleurs du jeu ou de la pochette", "1|Même style partout", "1|Motifs, formes, icônes et images", "1|Texte, cadre et fond d'un widget",
            "2|Tableaux tout prêts", "2|Sauvegardes : revenir à hier", "2|Partager une disposition", "2|Remplir les trous", "2|Onglets des dispositions", "2|Disposition pour un jeu", "2|Tout enlever",
        };

        /// <summary>Dans la recherche de « Organiser » : les réglages et les outils des autres onglets.</summary>
        void SearchElsewhere(WrapPanel host, string words)
        {
            var w = Fold(words).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length == 0 || Fold(words).Length < 3) return;
            foreach (var x in PanelTools.Where(t => w.All(Fold(t).Contains)))
            {
                int at = x[0] - '0';
                var c = Mini("› " + x.Substring(2), () => { palSearch = ""; panelTab = at; RenderEditBar(null); }, false, "Dans l'onglet « " + (at == 1 ? "Personnaliser" : "Disposition") + " »");
                c.Margin = new Thickness(0, 0, 5, 5); host.Children.Add(c);
            }
            if (settingsIndex == null && !settingsOpen) { ShowSettings(); overlay.Visibility = Visibility.Collapsed; overlay.Children.Clear(); }   // dans le même instant : rien ne se voit
            foreach (var x in FindIn(settingsIndex, words).Take(8))
            {
                var f = x;
                var c = Mini("› " + (f.Label.Length > 44 ? f.Label.Substring(0, 42) + "…" : f.Label), () => OpenSetting(f), false, "Réglage, onglet « " + f.Tab + " »");
                c.Margin = new Thickness(0, 0, 5, 5); host.Children.Add(c);
            }
        }

        bool settingsOpen { get { return overlay.Visibility == Visibility.Visible; } }

        void OpenSetting(Found f)
        {
            OpenSettingsTab(f.Tab);
            var now = settingsIndex.FirstOrDefault(x => x.Tab == f.Tab && x.Label == f.Label);
            if (now != null) Dispatcher.BeginInvoke(new Action(() => Show_(now.At)), DispatcherPriority.Loaded);
        }

        public int TestFind(string words)
        {
            ShowSettings(); overlay.Visibility = Visibility.Collapsed; overlay.Children.Clear();
            return FindIn(settingsIndex, words).Count;
        }

        // ---------------------------------------------------------------- la visite guidée

        FrameworkElement gearButton, gridButton;

        void TourInvite()
        {
            var view = WarnView("La Régie a appris des choses", "Clique ici pour une visite d'une minute. Elle reste dans les réglages, onglet « Tableau ».", Ui.Accent, "");
            view.MouseLeftButtonUp += (s, e) => Tour(0);
            ToastCard(view, Ui.Accent, 25);
        }

        class Stop_ { public Func<FrameworkElement> At; public string Title, Text; }

        FrameworkElement SlotOf(Func<BlockPlace, bool> pick)
        {
            var b = layout.FirstOrDefault(x => !x.Hidden && x.W > 0 && slots.ContainsKey(x.Id) && slots[x.Id].Visibility == Visibility.Visible && pick(x));
            return b == null ? null : slots[b.Id];
        }

        List<Stop_> TourStops()
        {
            return new List<Stop_>
            {
                new Stop_ { Title = "Ton tableau en une minute", Text = "Quelques gestes qui ne se devinent pas. Tu peux arrêter quand tu veux." },
                new Stop_ { At = () => gridButton, Title = "Organiser", Text = "Ajoute des widgets, déplace-les, change leurs couleurs. La case « Chercher » trouve aussi les réglages." },
                new Stop_ { At = () => SlotOf(b => Blocks.KindOf(b.Id) == Widgets.Act) ?? SlotOf(b => b.Id == Blocks.Actions), Title = "Un bouton a plusieurs gestes", Text = "Un clic lance son action. La molette règle le volume sur un bouton de son. En restant appuyé, il peut faire autre chose : ça se choisit dans ses réglages." },
                new Stop_ { At = () => SlotOf(b => Blocks.KindOf(b.Id) == Widgets.Salon || Blocks.KindOf(b.Id) == Widgets.Personne) ?? SlotOf(b => b.Id == Blocks.Vocal), Title = "Quelqu'un parle trop fort ?", Text = "Clic droit sur la personne : elle est baissée quelques minutes, puis son volume revient tout seul." },
                new Stop_ { At = () => pageTabs.Children.Count > 1 ? pageTabs : null, Title = "Tes dispositions", Text = "Chaque onglet est un tableau différent. L'un d'eux peut s'ouvrir tout seul quand tu lances un jeu. Le bouton Partager, en haut à droite, en envoie un à un ami." },
                new Stop_ { Title = "Gagner de la place", Text = "Une « Pile de widgets » en montre plusieurs au même endroit : la molette passe de l'un à l'autre. Et chaque widget peut n'apparaître qu'en jeu, en vocal ou quand la musique joue." },
                new Stop_ { At = () => gearButton, Title = "Les réglages", Text = "Alertes, limite de temps, luminosité, messages pendant une partie. La case « Chercher » t'y emmène en un mot." },
            };
        }

        void Tour(int at)
        {
            var stops = TourStops();
            if (editing) ToggleEdit();
            // une étape dont l'élément n'est pas sur ce tableau se montre au milieu
            if (at >= stops.Count) { TourEnd(); return; }
            var st = stops[at];
            overlay.Children.Clear();
            if (tourBack == null) { tourBack = overlay.Background; overlay.IsVisibleChanged += TourHidden; overlay.SizeChanged += TourResized; }
            tourAt = at;
            overlay.Background = Brushes.Transparent;
            overlay.Visibility = Visibility.Visible;
            overlay.UpdateLayout();
            var full = new Rect(0, 0, Math.Max(1, overlay.ActualWidth), Math.Max(1, overlay.ActualHeight));
            var el = st.At == null ? null : st.At();
            Rect hole = Rect.Empty;
            if (el != null && (el.IsVisible || still) && el.ActualWidth > 0) try { hole = el.TransformToVisual(overlay).TransformBounds(new Rect(0, 0, el.ActualWidth, el.ActualHeight)); hole.Inflate(5, 5); hole.Intersect(full); } catch { hole = Rect.Empty; }
            Geometry shade = new RectangleGeometry(full);
            if (!hole.IsEmpty) shade = new CombinedGeometry(GeometryCombineMode.Exclude, shade, new RectangleGeometry(hole, 12, 12));
            overlay.Children.Add(new System.Windows.Shapes.Path { Data = shade, Fill = new SolidColorBrush(Color.FromArgb(0xC8, 0x05, 0x07, 0x0B)) });
            if (!hole.IsEmpty) overlay.Children.Add(new Border { Width = hole.Width, Height = hole.Height, Margin = new Thickness(hole.X, hole.Y, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(12), BorderBrush = Ui.Accent, BorderThickness = new Thickness(2), IsHitTestVisible = false });

            var sp = new StackPanel { Width = 330 };
            sp.Children.Add(Ui.Label(st.Title, 17, Ui.Text, FontWeights.SemiBold));
            sp.Children.Add(new TextBlock { Text = st.Text, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 13, LineHeight = 19, Margin = new Thickness(0, 6, 0, 14) });
            var foot = new DockPanel();
            var n = Ui.Label(at + 1 + " sur " + stops.Count, 11.5, Ui.Faint, FontWeights.Normal); n.VerticalAlignment = VerticalAlignment.Center; foot.Children.Add(n);
            var next = Ui.TextButton(at + 1 < stops.Count ? "Suivant" : "Terminé", () => Tour(at + 1), true); DockPanel.SetDock(next, Dock.Right);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            if (at + 1 < stops.Count) { var quit = Ui.TextButton("Arrêter", TourEnd, false); quit.Margin = new Thickness(0, 0, 8, 0); buttons.Children.Add(quit); }
            buttons.Children.Add(next); foot.Children.Add(buttons);
            sp.Children.Add(foot);
            var card = new Border { Background = Ui.Raised, BorderBrush = Ui.PanelLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(20, 16, 20, 16), Child = sp };
            if (hole.IsEmpty) { card.HorizontalAlignment = HorizontalAlignment.Center; card.VerticalAlignment = VerticalAlignment.Center; }
            else
            {
                card.HorizontalAlignment = HorizontalAlignment.Left; card.VerticalAlignment = VerticalAlignment.Top;
                card.Measure(new Size(full.Width, full.Height));
                double cw = card.DesiredSize.Width, ch = card.DesiredSize.Height, gap = 12;
                double y = hole.Bottom + gap + ch <= full.Height ? hole.Bottom + gap : hole.Y - gap - ch >= 0 ? hole.Y - gap - ch : Math.Max(10, (full.Height - ch) / 2);
                double x = hole.X + hole.Width / 2 - cw / 2;
                if (y < hole.Bottom && y + ch > hole.Y) x = hole.Right + gap + cw <= full.Width ? hole.Right + gap : hole.X - gap - cw;   // ni dessous ni dessus : à côté
                card.Margin = new Thickness(Math.Max(10, Math.Min(full.Width - cw - 10, x)), y, 0, 0);
            }
            overlay.Children.Add(card);
        }

        Brush tourBack;
        int tourAt;

        void TourResized(object s, SizeChangedEventArgs e) { if (tourBack != null) Tour(tourAt); }

        void TourEnd() { overlay.Visibility = Visibility.Collapsed; }

        /// <summary>Le fond sombre des autres fenêtres revient, quelle que soit la façon dont la visite s'arrête.</summary>
        void TourHidden(object s, DependencyPropertyChangedEventArgs e)
        {
            if (overlay.Visibility == Visibility.Visible || tourBack == null) return;
            overlay.Background = tourBack; tourBack = null; overlay.IsVisibleChanged -= TourHidden; overlay.SizeChanged -= TourResized; overlay.Children.Clear();
        }

        // ---------------------------------------------------------------- rendus de vérification

        public int TestPile(string id, int turns)
        {
            return groupKids.ContainsKey(id) ? groupKids[id].Count(k => k.View.Visibility == Visibility.Visible) : -1;
        }

        void DemoPlus(int i)
        {
            Action<Action<Action<string, int, int, int, int, string>>> board_ = fill =>
            {
                var l = Blocks.Normalize(null);
                foreach (var z in l.Where(x => Blocks.OnGrid(x.Id))) z.Hidden = true;
                fill((kind, x, y, w, h, opt) =>
                    l.Add(new BlockPlace { Id = kind + "#" + (l.Count + 1), X = x, Y = y, W = w, H = h, Opt = opt.Split(';').Where(o => o.Contains("=")).ToDictionary(o => o.Split('=')[0], o => o.Split('=')[1]) }));
                layout = l; ApplyLayout();
            };
            if (i == 50)
            {
                board_(put =>
                {
                    put(Widgets.Lanceur, 0, 0, 12, 7, ""); put(Widgets.Lanceur, 0, 7, 12, 4, "noms=0"); put(Widgets.Bilan, 12, 0, 7, 11, ""); put(Widgets.Bilan, 19, 0, 5, 6, "s=1;lkacc=#FF7A45");
                    put(Widgets.Mesure, 0, 11, 3, 3, "m=ping;rea=fond"); put(Widgets.Mesure, 3, 11, 3, 3, "m=gpu;rea=fond;rea2=90"); put(Widgets.Mesure, 6, 11, 3, 3, "m=cpuc;rea=fond");
                    put(Widgets.Mesure, 9, 11, 3, 3, "m=gpuc;rea=bord;rea1=60"); put(Widgets.Mesure, 12, 11, 3, 3, "m=ping;rea=fond;lkfond=rouge;lkforme=pil"); put(Widgets.Mesure, 15, 11, 3, 4, "m=gpuc;allure=cad;rea=fond;rea1=60"); put(Widgets.Batteries, 18, 11, 6, 5, "rea=fond");
                    put(Widgets.Disque, 19, 6, 5, 3, "rea=bord"); put(Widgets.Act, 0, 14, 3, 3, "a=dodo;p=30"); put(Widgets.Act, 3, 14, 3, 3, "a=dodo;p=30;coul=violet");
                });
                var pile = new BlockPlace { Id = Widgets.Groupe + "#pile", X = 6, Y = 14, W = 9, H = 4, Opt = new Dictionary<string, string> { { "pile", "1" }, { "items", Groups.Format(Groups.Stack()) } } };
                layout.Add(pile); ApplyLayout();
            }
            if (i == 51) { var g = new BlockPlace { Id = Widgets.Groupe + "#p", W = 8, H = 6, Opt = new Dictionary<string, string> { { "pile", "1" }, { "items", Groups.Format(Groups.Stack()) } } }; layout.Add(g); ShowGroupEditor(g); }
            if (i == 52)
            {
                toasts.Children.Clear();
                var w = WeekStats.Of(FakePlayed(), WeekStats.MondayOf(DateTime.Now)); w.Before = w.Total + 130; w.Ping = 31; w.Heat = 79;
                ToastCard(WeekView(w), Ui.Accent, 40);
                Warn("2 choses peuvent gêner ta partie", "Un téléchargement tourne : 8,4 Mo par seconde.\nBrave prend 22 % du processeur.", Orange); edgeGlow.Opacity = 0;
                ToastCard(WarnView("5 messages pendant ta partie", "Kévin 3, Léa 2. Clique pour les lire.", Ui.Accent, ""), Ui.Accent, 30);
            }
            if (i == 53) { config.QuietFriends = "Léa"; OpenSettingsTab("Notifications"); }
            if (i == 54) { ShowSettings(); var box = settingsFind; box.Text = "ecran"; }
            if (i == 55) { if (!editing) ToggleEdit(); panelTab = 0; palSearch = "ping"; RenderEditBar(null); }
            if (i == 56) Tour(2);
            if (i == 92) { ShowShare(null); return; }
            if (i == 93) { ShowReceived(new Share.Got { Blocks = Share.Import(Share.Export(Boards.Make("Cockpit"))), Name = "Soirée Rust", Theme = "braise" }); return; }
            if (i >= 62) { DemoLooks(i); return; }
            if (i >= 58) DemoGallery(i);
            if (i == 57) ShowWidgetOptions(new BlockPlace { Id = Widgets.Mesure + "#r", W = 3, H = 3, Opt = new Dictionary<string, string> { { "m", "gpuc" }, { "rea", "fond" } } });
        }

        TextBox settingsFind;

        /// <summary>De quoi remplir un widget qui a besoin d'un réglage pour montrer quelque chose.</summary>
        public static Dictionary<string, string> LookDemo(string kind, string look)
        {
            var o = new Dictionary<string, string>();
            if (look.Length > 0) o[Shows.Key(kind)] = look;
            if (kind == Widgets.Rebours) { o["nom"] = "Wipe"; o["date"] = DateTime.Now.AddDays(2).AddHours(5).ToString("dd/MM/yyyy HH:mm"); }
            if (kind == Widgets.Texte) o["nom"] = "Bonne soirée";
            if (kind == Widgets.Note) o["t"] = "Penser au pain\nAppeler Max\nWipe jeudi";
            if (kind == Widgets.Compteur) { o["nom"] = "Victoires"; o["n"] = "12"; }
            if (kind == Widgets.Act) o["a"] = "clip";
            if (kind == Widgets.Mesure) o["m"] = "gpuc";
            if (kind == Widgets.Heure) o["sec"] = "1";
            if (kind == Widgets.Rappel) o["nom"] = "Boire";
            if (kind == Widgets.Habitude) o["nom"] = "Sport";
            return o;
        }

        /// <summary>Planches de contrôle : 62 à 80 les nouvelles présentations, 82 à 89 les mêmes en petit, 90 les effets animés.</summary>
        void DemoLooks(int i)
        {
            toasts.Children.Clear();
            var l = Blocks.Normalize(null);
            foreach (var z in l.Where(x => Blocks.OnGrid(x.Id))) z.Hidden = true;
            bool small = i >= 82 && i < 90; int cols = small ? 8 : 4, rows = small ? 8 : 4, cw = 24 / cols, ch = 24 / rows, at = 0;
            Action<string, Dictionary<string, string>, string> put = (kind, o, name) =>
            {
                var nb = Blocks.Add(l, kind, null); if (nb == null) return;
                foreach (var kv in o) nb.Opt[kv.Key] = kv.Value;
                if (!small) { nb.Opt["lktit"] = Widgets.Def(kind).Title + " : " + name; nb.Opt["lktitt"] = "p"; }
                nb.X = at % cols * cw; nb.Y = at / cols * ch; nb.W = cw; nb.H = ch; nb.Hidden = false; at++;
            };
            if (i >= 90) foreach (var c in Look.Vie.Choices.Where(x => x[0] != '|')) { var o = LookDemo(Widgets.Mesure, ""); o["lkvie"] = c.Split('|')[0]; if (at % 2 == 0) { o["fond"] = "#1B2440"; o["lktaille"] = "g"; } put(Widgets.Mesure, o, c.Split('|')[1]); }
            else foreach (var x in Shows.All().Skip((small ? i - 82 : i - 62) * cols * rows).Take(cols * rows)) put(x[0], LookDemo(x[0], x[1]), x[2]);
            layout = l; ApplyLayout();
        }

        void DemoGallery(int i)
        {
            if (i == 58) ShowGallery("");
            if (i == 59) ShowBoardBig(Boards.All.First(d => d.Name == "Cockpit"));
            if (i == 60) { SetPageTheme("foret"); if (!editing) ToggleEdit(); panelTab = 1; RenderEditBar(null); }
            if (i == 61) { if (!editing) ToggleEdit(); panelTab = 2; RenderEditBar(null); }
        }
    }
}
