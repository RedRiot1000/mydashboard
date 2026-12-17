using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace MyDashboard.RegieApp
{
    /// <summary>Records, limite de temps, ping, temps de parole, morceaux, historique, sauvegardes, soir et luminosité : le branchement des règles de RegieLifeRules.cs.</summary>
    public partial class RegieBoard
    {
        // ---------------------------------------------------------------- ce qui est gardé d'une fois sur l'autre

        Diary diary = new Diary();
        bool diaryDirty;
        static string DiaryFile { get { return System.IO.Path.Combine(Config.Dir, "memoire.json"); } }
        static string CopiesDir { get { return System.IO.Path.Combine(Config.Dir, "tableaux"); } }

        void LifeStart()
        {
            diary = (Json.Load<Diary>(DiaryFile) ?? new Diary()).Clean();
            Every(TimeSpan.FromSeconds(5), HushTick);
            Every(TimeSpan.FromSeconds(4), HearSong);
            Every(TimeSpan.FromSeconds(20), WatchNight);
            Every(TimeSpan.FromSeconds(60), () => { DiaryFlush(); DayCopy(); });
            DayCopy(); WatchNight();
            overlay.IsVisibleChanged -= DimOnOverlay; overlay.IsVisibleChanged += DimOnOverlay;
        }

        void LifeStop()
        {
            DiaryFlush(); talk.Quiet(DateTime.Now); pingWatch.Reset();
            Themes.Night = false;
        }

        void DiaryFlush()
        {
            if (!diaryDirty || still) return;
            diaryDirty = false;
            Json.Save(DiaryFile, diary);
        }

        /// <summary>Note un message de la Régie dans l'historique (jamais ceux de Discord).</summary>
        void LogLine(string title, string text, int kind)
        {
            if (still) return;
            diary.Note(title, text, kind, DateTime.Now); diaryDirty = true;
        }

        // ---------------------------------------------------------------- pendant une partie : temps joué, ping, records

        readonly PlayClock playClock = new PlayClock();
        readonly PlayGuard playGuard = new PlayGuard();
        readonly PingWatch pingWatch = new PingWatch();
        DateTime pingGame = DateTime.MinValue;

        void WatchPlay(RustDiagApp.RustDiagPage.LiveGame g, DateTime now)
        {
            if (playClock.Tick(config, g != null, g == null ? now : g.Started, now)) SaveConfig();
            if (g == null) return;
            if (pingGame != g.Started) { pingGame = g.Started; pingWatch.Reset(); }
            var s = g.Last;
            if (s != null && s.HasNet)
            {
                var f = pingWatch.Update(s.Time, s.NetMs, s.NetLost > 0, s.BoxMs, s.BoxLost > 0, now);
                if (f != PingWatch.Fault.None && config.PingAlert) PingWarn(f, pingWatch.Now, pingWatch.Usual);
            }
            string eve = PlayClock.Evening(now).ToString("yyyy-MM-dd");
            if (config.PlayMax > 0)
            {
                int c = playGuard.Check("duree" + config.PlayMax + eve, config.PlayMax * 60 - config.PlayMinutes);
                if (c > 0) Warn(c == 1 ? "Encore 15 minutes de jeu" : "Ta limite de jeu est passée", "Tu as joué " + Span2(config.PlayMinutes) + " aujourd'hui, pour une limite de " + config.PlayMax + " h.", c == 1 ? Orange : Ui.Red);
            }
            int shift = PlayClock.Tomorrow(ShiftWidget(), now);
            var stop = PlayClock.Stop(config, shift, now);
            if (stop == null) return;
            int n = playGuard.Check("heure" + stop.Value.ToString("HHmm") + eve, (stop.Value - now).TotalMinutes);
            if (n > 0)
                Warn(n == 1 ? "Bientôt l'heure d'arrêter" : "C'est l'heure d'arrêter", "Tu avais prévu " + stop.Value.ToString("HH:mm") + (shift < 0 ? "." : ". Demain : " + new[] { "matin", "après-midi", "nuit" }[shift] + "."), n == 1 ? Orange : Ui.Red);
        }

        /// <summary>Le widget « Poste de la semaine », où qu'il soit, même dans un groupe.</summary>
        BlockPlace ShiftWidget()
        {
            return Pages.Keys(config, true).SelectMany(k => k == layoutKey ? layout : Pages.Load(config, k)).Where(b => !b.Hidden)
                .SelectMany(b => Blocks.KindOf(b.Id) == Widgets.Groupe ? Groups.Parse(Widgets.Get(b, "items")) : new List<BlockPlace> { b })
                .FirstOrDefault(b => Blocks.KindOf(b.Id) == Widgets.Poste);
        }

        void PingWarn(PingWatch.Fault f, double now, double usual)
        {
            bool near = f == PingWatch.Fault.BoxLost || f == PingWatch.Fault.BoxSlow, lost = f == PingWatch.Fault.BoxLost || f == PingWatch.Fault.NetLost;
            Warn(lost ? "Ta connexion perd des mesures" : "Ton ping grimpe : " + Math.Round(now) + " ms",
                 (lost ? "" : "D'habitude " + Math.Round(usual) + " ms. ") + (near ? "Ta box répond mal aussi : vois du côté du câble, du Wi-Fi ou de la box." : "Ta box répond bien : le souci est plus loin, chez l'opérateur ou sur Internet."), lost ? Ui.Red : Orange);
        }

        /// <summary>À la fin d'une partie : a-t-elle battu un record de ce jeu ?</summary>
        void CheckRecords(GameReport r)
        {
            if (still || !config.Records || !r.Worth) return;
            Task.Run(() => { int n; return RustDiagApp.LagHistory.All(out n); }).ContinueWith(t => Ui_(() =>
            {
                if (t.IsFaulted) { var ignored = t.Exception; return; }
                var won = GameRecords.Of(t.Result.Where(g => g.Start < r.Started.AddSeconds(-30)), r.Game).Beaten(r);
                if (won.Count > 0) Cheer(r.Game, won);
            }));
        }

        void Cheer(string game, List<string> won)
        {
            string title = won.Count == 1 ? "Nouveau record sur " + game : won.Count + " records sur " + game, text = string.Join(", ", won);
            text = char.ToUpper(text[0]) + text.Substring(1) + ".";
            LogLine(title, text, 0);
            if (onScreen || still) ToastCard(WarnView(title, text, Gold, ""), Gold, 20);
            else try { Shell.Current.Notify(title, text, "regie"); } catch { }
        }

        static readonly Brush Gold = new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x57));

        Widget BuildRecords(BlockPlace b)
        {
            List<RustDiagApp.GameSession> src = null;
            var wp = PlayedWidget(b, new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                var l = src ?? played ?? new List<RustDiagApp.GameSession>();
                string exe = Widgets.Get(b, "jeu"), game = src != null ? "Rust" : exe.Length > 0 ? Pages.GameName(config, exe) : liveGame != null ? liveGame.Game : l.OrderByDescending(x => x.Start).Select(x => x.Game).FirstOrDefault();
                var r = GameRecords.Of(l, game);
                double head = Math.Max(18, Math.Min(h * .2, 34));
                if (r.Count == 0) { Pen2.Text(dc, played == null ? "…" : game == null ? "Aucune partie suivie" : game + " : pas encore de partie", w / 2, h / 2, w * .9, h * .3, ink.Faint, ink.Face, 16); return; }
                Pen2.Text(dc, game, 2, head * .46, w * .62, head * .95, ink.Line(new Rect(0, 0, w, head)), ink.Bold, 26, TextAlignment.Left);
                Line(dc, r.Count + (r.Count > 1 ? " parties" : " partie"), w - 2, head * .5, w * .35, Math.Max(9, Math.Min(13, head * .42)), ink.Soft, ink.Face, TextAlignment.Right);
                var rows = new List<string[]> { new[] { "Plus longue partie", Span2(r.Long), r.LongAt.ToString("dd/MM") } };
                if (r.Ping > 0) rows.Add(new[] { "Meilleur ping moyen", Math.Round(r.Ping) + " ms", r.PingAt.ToString("dd/MM") });
                if (r.Heat > 0) rows.Add(new[] { "Carte la plus chaude", Math.Round(r.Heat) + " °C", r.HeatAt.ToString("dd/MM") });
                rows.Add(new[] { "Temps total", Span2(r.Total), "" });
                int n = Math.Max(1, Math.Min(rows.Count, (int)((h - head - 4) / 17)));
                double rh = (h - head - 4) / n, fs = Math.Max(9, Math.Min(17, Math.Min(rh * .52, w * .062)));
                bool dates = w > 210;
                for (int i = 0; i < n; i++)
                {
                    double y = head + 4 + rh * (i + .5);
                    dc.DrawRoundedRectangle(ink.Rail, null, new Rect(0, y - rh * .44, w, rh * .88), Math.Min(9, rh * .3), Math.Min(9, rh * .3));
                    dc.DrawRoundedRectangle(new SolidColorBrush(Ink.Mix(ink.A, ink.B, i / 3.0)), null, new Rect(0, y - rh * .22, 3, rh * .44), 1.5, 1.5);
                    Line(dc, rows[i][0], 10, y, w * .52, fs * .92, ink.Soft, ink.Face, TextAlignment.Left);
                    Line(dc, rows[i][1], w - (dates ? fs * 3.3 + 8 : 8), y, w * .34, fs, ink.Main, ink.Bold, TextAlignment.Right);
                    if (dates) Line(dc, rows[i][2], w - 8, y, fs * 3.2, fs * .78, ink.Faint, ink.Face, TextAlignment.Right);
                }
            }), () => src = FakeRecords());
            wp.Empty = "Aucune partie suivie"; wp.Title = "Records";
            wp.Items = () =>
            {
                var l = src ?? played ?? new List<RustDiagApp.GameSession>();
                string exe = Widgets.Get(b, "jeu"), game = src != null ? "Rust" : exe.Length > 0 ? Pages.GameName(config, exe) : liveGame != null ? liveGame.Game : l.OrderByDescending(x => x.Start).Select(x => x.Game).FirstOrDefault();
                var r = GameRecords.Of(l, game); var rows = new List<LookItem>(); wp.Title = game == null ? "Records" : "Records : " + game;
                if (r.Count == 0) return rows;
                rows.Add(new LookItem { Name = "Plus longue partie", Value = Span2(r.Long), When = r.LongAt.ToString("dd/MM") });
                if (r.Ping > 0) rows.Add(new LookItem { Name = "Meilleur ping moyen", Value = Math.Round(r.Ping) + " ms", When = r.PingAt.ToString("dd/MM") });
                if (r.Heat > 0) rows.Add(new LookItem { Name = "Carte la plus chaude", Value = Math.Round(r.Heat) + " °C", When = r.HeatAt.ToString("dd/MM") });
                rows.Add(new LookItem { Name = "Temps total", Value = Span2(r.Total), When = r.Count + (r.Count > 1 ? " parties" : " partie") });
                return rows;
            };
            return wp;
        }

        static List<RustDiagApp.GameSession> FakeRecords()
        {
            var l = FakePlayed();
            foreach (var g in l) { g.HasNet = g.HasGpu = true; g.NetMs = 27 + g.Minutes % 9; g.GpuTempMax = 70 + g.Minutes % 8; }
            return l;
        }

        // ---------------------------------------------------------------- aide-mémoire du jeu

        /// <summary>La note d'un jeu : celle qui porte son nom (« Rust »), sinon une qui commence par lui (« Rust : codes »).</summary>
        public static NotesApp.NotePage MemoFor(IEnumerable<NotesApp.NotePage> notes, string game)
        {
            if (string.IsNullOrEmpty(game)) return null;
            string g = NotesApp.Store.Fold(game).Trim();
            var l = notes.Where(p => p != null && !p.IsBoard).Select(p => new KeyValuePair<string, NotesApp.NotePage>(NotesApp.Store.Fold(p.Title ?? "").Trim(), p)).ToList();
            var same = l.FirstOrDefault(x => x.Key == g);
            return same.Value ?? l.FirstOrDefault(x => x.Key.Length > g.Length && x.Key.StartsWith(g) && !char.IsLetterOrDigit(x.Key[g.Length])).Value;
        }

        static void OpenNotePage(NotesApp.NotePage p)
        {
            Shell.Current.BringToFront(); Shell.Current.Navigate("notes");
            var m = Shell.Current.VisibleModules.OfType<NotesApp.NotesModule>().FirstOrDefault();
            if (m != null) m.OpenPage(p);
        }

        Widget BuildMemo(BlockPlace b)
        {
            var title = Ui.Label("", 13.5, Ui.Text, FontWeights.SemiBold);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            var text = new TextBlock { Foreground = Ui.Dim, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), LineHeight = 18 };
            string game = null;
            NotesApp.NotePage page = null;
            Action refresh = null;
            var create = Mini("Créer la note", () =>
            {
                if (still || editing || string.IsNullOrEmpty(game)) return;
                try
                {
                    var p = MemoFor(NotesApp.Store.Pages, game);
                    if (p == null) { p = NotesApp.Store.Create("note", ""); p.Title = game; NotesApp.Store.Save(); }
                    OpenNotePage(p);
                }
                catch (Exception ex) { Toast(new DiscordNotification { Title = "Aide-mémoire", Body = "Note pas créée : " + ex.Message }); }
            }, true);
            create.HorizontalAlignment = HorizontalAlignment.Left; create.Margin = new Thickness(0, 8, 0, 0);
            var sp = new StackPanel();
            sp.Children.Add(title); sp.Children.Add(text); sp.Children.Add(create);
            var dock = new DockPanel();
            var add = SmallBox(double.NaN, "Ajoute cette ligne à la fin de la note du jeu");
            add.Margin = new Thickness(0, 6, 0, 0);
            var addRow = Hinted(add, "+ Ajouter une ligne, puis Entrée");
            addRow.Cursor = Cursors.IBeam;
            add.PreviewMouseLeftButtonDown += (s, e) => WantKeyboard();
            addRow.MouseLeftButtonUp += (s, e) => e.Handled = true;
            DockPanel.SetDock(addRow, Dock.Bottom); dock.Children.Add(addRow);
            var scroll = new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            dock.Children.Add(scroll);
            string forPage = null;   // la note visée quand on a commencé à écrire : changer de jeu n'envoie pas la ligne ailleurs
            add.TextChanged += (s, e) => { if (add.Text.Length == 0) forPage = null; else if (forPage == null && page != null) forPage = page.Id; };
            add.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                string line = add.Text.Trim();
                if (still || editing || line.Length == 0 || forPage == null) return;
                string problem = AddToNote(forPage, line);
                if (problem != null) { Toast(new DiscordNotification { Title = "Aide-mémoire", Body = problem }); return; }
                add.Text = ""; refresh(); scroll.ScrollToEnd();
            };
            var view = Shell_(dock, 12);
            view.Cursor = Cursors.Hand; view.ToolTip = "La note qui porte le nom du jeu. Clic : l'ouvrir dans MyDashboard";
            view.MouseLeftButtonUp += (s, e) => { if (still || editing || page == null) return; try { OpenNotePage(page); } catch { } };
            var w = new Widget { Place = b, View = view };
            w.Tick = refresh = () =>
            {
                WantPlayed();
                game = liveGame != null ? liveGame.Game : played == null ? null : played.OrderByDescending(x => x.Start).Select(x => x.Game).FirstOrDefault();
                page = MemoFor(NotesApp.Store.Pages, game);
                title.Text = game == null ? "Aide-mémoire" : page == null || string.IsNullOrEmpty(page.Title) ? game : page.Title;
                text.Text = game == null ? (played == null ? "…" : "Lance un jeu : sa note s'affichera ici.") : page == null ? "Pas encore de note pour ce jeu. Codes, touches, recettes : tout ce que tu veux retrouver en jouant." : string.IsNullOrEmpty(page.Preview) ? "Note vide. Clique pour l'écrire." : page.Preview;
                create.Visibility = game != null && page == null ? Visibility.Visible : Visibility.Collapsed;
                addRow.Visibility = page != null && view.ActualHeight >= 110 ? Visibility.Visible : Visibility.Collapsed;
            };
            w.Demo = () => { title.Text = "Rust"; text.Text = "Code de la base : 1234\nPorte blindée : 150 métal + 5 engrenages\nWipe le jeudi à 15 h"; create.Visibility = Visibility.Collapsed; addRow.Visibility = Visibility.Visible; };
            return w;
        }

        // ---------------------------------------------------------------- temps de parole

        readonly TalkClock talk = new TalkClock();

        Widget BuildTalk(BlockPlace b)
        {
            List<KeyValuePair<string, double>> fake = null;
            var face = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                var top = fake ?? talk.Top(DateTime.Now);
                double head = Math.Max(16, Math.Min(h * .16, 26));
                Line(dc, w < 180 ? "Parole" : "Temps de parole ce soir", 2, head * .45, w - 4, Math.Min(15, head * .6), ink.Soft, ink.Bold, TextAlignment.Left);
                if (top.Count == 0) { Pen2.Text(dc, "Personne n'a encore parlé", w / 2, head + (h - head) / 2, w * .9, h * .3, ink.Faint, ink.Face, 16); return; }
                int n = Math.Min(top.Count, Math.Min(10, Math.Max(1, (int)((h - head) / 26))));
                double all = Math.Max(1, top.Sum(x => x.Value)), rh = (h - head) / Math.Max(n, 3), fs = Math.Max(9, Math.Min(17, rh * .4)), bar = Math.Max(3, Math.Min(9, rh * .18));
                for (int i = 0; i < n; i++)
                {
                    double y = head + rh * i + rh * .36, yb = y + fs * .76;
                    bool tight = w < fs * 14;   // étroit : le nom et la part, sans la durée
                    double rw = fs * (tight ? 2.8 : 8);
                    Line(dc, top[i].Key, 2, y, w - rw - 4, fs, ink.Main, i == 0 ? ink.Bold : ink.Face, TextAlignment.Left);
                    Line(dc, (tight ? "" : TalkClock.Text(top[i].Value) + "  ·  ") + Math.Round(top[i].Value / all * 100) + " %", w - 2, y, rw, fs * .86, ink.Soft, ink.Bold, TextAlignment.Right);
                    dc.DrawRoundedRectangle(ink.Rail, null, new Rect(2, yb, w - 4, bar), bar / 2, bar / 2);
                    dc.DrawRoundedRectangle(new SolidColorBrush(Ink.Mix(ink.A, ink.B, n == 1 ? 0 : i / (double)(n - 1))), null, new Rect(2, yb, Math.Max(bar, (w - 4) * top[i].Value / top[0].Value), bar), bar / 2, bar / 2);
                }
            });
            face.ToolTip = "Seules les durées sont comptées, rien n'est écouté ni gardé. Repart de zéro à 5 h, ou quand MyDashboard se ferme.";
            int wait = 0;
            var wd = Drawn(b, face);
            wd.Tick = () => { if (wait++ % 3 == 0) face.InvalidateVisual(); };
            wd.Title = "Temps de parole"; wd.Empty = "Personne n'a encore parlé";
            wd.Items = () => { var l = fake ?? talk.Top(DateTime.Now); double all = Math.Max(1, l.Sum(x => x.Value)); return l.Select(x => new LookItem { Name = x.Key, Value = TalkClock.Text(x.Value) + " · " + Math.Round(x.Value / all * 100) + " %", Share = x.Value }).ToList(); };
            wd.Demo = () => { fake = new List<KeyValuePair<string, double>> { P("Kévin", 2840), P("Alex", 1910), P("Léa", 1220), P("Max", 260) }; face.InvalidateVisual(); };
            return wd;
        }

        static KeyValuePair<string, double> P(string n, double v) { return new KeyValuePair<string, double>(n, v); }

        // ---------------------------------------------------------------- baisser quelqu'un un moment

        const int HushPercent = 40;
        readonly Dictionary<string, DateTime> hushUntil = new Dictionary<string, DateTime>();
        bool hushing;

        /// <summary>Baisse cette personne quelques minutes, ou lui rend son volume si c'était déjà fait.</summary>
        void HushUser(string id)
        {
            MemberRow r;
            if (still || editing || string.IsNullOrEmpty(id) || discord == null || id == discord.SelfId || !members.TryGetValue(id, out r) || r.Data == null) return;
            if (!discord.CanWrite) { NeedVoiceRight(); return; }
            if (config.Hushed.ContainsKey(id)) { HushEnd(id); Toast(new DiscordNotification { Title = r.Data.Name, Body = "Volume d'avant remis." }, Ui.Accent, 4); return; }
            int was = r.Data.Volume;
            if (was < 5) return;
            config.Hushed[id] = was; hushUntil[id] = DateTime.Now.AddMinutes(config.HushMinutes);
            QueueHush(id, Math.Max(1, was * HushPercent / 100));
            volumesDirty = true;   // gardé : si MyDashboard s'arrête net, le bon volume revient au prochain lancement
            Toast(new DiscordNotification { Title = r.Data.Name, Body = "Baissé pendant " + config.HushMinutes + " min. Un autre clic droit remet son volume." }, Ui.Accent, 5);
        }

        void QueueHush(string id, int volume) { hushing = true; try { QueueUser(id, volume, null); } finally { hushing = false; } }

        void HushEnd(string id)
        {
            int was;
            hushUntil.Remove(id);
            if (!config.Hushed.TryGetValue(id, out was)) return;
            config.Hushed.Remove(id); volumesDirty = true;
            QueueHush(id, was);
        }

        void HushTick()
        {
            if (config.Hushed.Count == 0 || discord == null || !discord.CanWrite) return;
            foreach (var id in config.Hushed.Keys.ToList()) if (HushLeft(id) <= 0 && members.ContainsKey(id)) HushEnd(id);   // parti : remis à son retour
        }

        /// <summary>Minutes restantes ; 0 si c'est fini, -1 si cette personne n'est pas baissée.</summary>
        int HushLeft(string id)
        {
            DateTime u;
            if (id == null || !config.Hushed.ContainsKey(id)) return -1;
            return hushUntil.TryGetValue(id, out u) && u > DateTime.Now ? (int)Math.Ceiling((u - DateTime.Now).TotalMinutes) : 0;
        }

        // ---------------------------------------------------------------- morceaux écoutés et historique

        void HearSong()
        {
            if (!AllWidgets().Any(x => Blocks.KindOf(x.Place.Id) == Widgets.Ecoutes)) return;
            MediaWatch.Want();
            var s = MediaWatch.Pick(MediaWatch.Latest(), "");
            if (s != null && diary.Hear(s.Title, s.Artist, s.App, s.Playing, DateTime.Now)) diaryDirty = true;
        }

        /// <summary>Une liste qui défile, refaite seulement quand son contenu change.</summary>
        Widget ListWidget(BlockPlace b, Func<bool, string> sign, Action<StackPanel, bool> fill)
        {
            var list = new StackPanel();
            var w = new Widget { Place = b, View = Shell_(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 12) };
            string seen = null;
            Action<bool> show = demo => { string s = demo + sign(demo); if (s == seen) return; seen = s; list.Children.Clear(); fill(list, demo); };
            w.Tick = () => show(false);
            w.Demo = () => show(true);
            return w;
        }

        static void ListRow(StackPanel list, string title, string text, string when, Brush mark, Action click, string tip)
        {
            var g = new DockPanel { Background = Brushes.Transparent };
            if (mark != null) { var bar = new Border { Width = 3, CornerRadius = new CornerRadius(1.5), Background = mark, Margin = new Thickness(0, 2, 8, 2) }; g.Children.Add(bar); }
            var at = Ui.Label(when, 10.5, Ui.Faint, FontWeights.Normal); at.Margin = new Thickness(8, 1, 2, 0); at.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(at, Dock.Right); g.Children.Add(at);
            var sp = new StackPanel();
            var t = Ui.Label(title, 12.5, Ui.Text, FontWeights.SemiBold); t.TextTrimming = TextTrimming.CharacterEllipsis;
            sp.Children.Add(t);
            if (!string.IsNullOrEmpty(text)) sp.Children.Add(new TextBlock { Text = text, Foreground = Ui.Dim, FontSize = 11.5, TextWrapping = TextWrapping.Wrap });
            g.Children.Add(sp);
            var row = new Border { Child = g, CornerRadius = new CornerRadius(7), Padding = new Thickness(4, 3, 2, 4), Margin = new Thickness(0, 0, 0, 4), Background = Brushes.Transparent };
            if (click != null)
            {
                row.Cursor = Cursors.Hand; row.ToolTip = tip;
                row.MouseEnter += (s, e) => row.Background = Ui.Hover; row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
                row.MouseLeftButtonUp += (s, e) => { e.Handled = true; click(); at.Text = "copié"; at.Foreground = Ui.Green; };
            }
            list.Children.Add(row);
        }

        static TextBlock ListEmpty(string text) { return new TextBlock { Text = text, Foreground = Ui.Faint, FontSize = 12, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(6, 10, 6, 0) }; }

        Widget BuildSongs(BlockPlace b)
        {
            bool onlySpotify = Widgets.Get(b, "src") == "spotify", asDemo = still;
            Func<bool, List<Diary.Song>> get = demo =>
            {
                if (demo) { long t = DateTime.Now.Ticks; return new[] { "Around the World|Daft Punk", "Stressed Out|Twenty One Pilots", "Feel Good Inc.|Gorillaz", "Take On Me|a-ha" }.Select((x, i) => new Diary.Song { Title = x.Split('|')[0], Artist = x.Split('|')[1], At = t - i * TimeSpan.TicksPerMinute * 4 }).ToList(); }
                return diary.Songs.Where(x => !onlySpotify || (x.App ?? "").IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0).Take(30).ToList();
            };
            var ws = ListWidget(b, demo => { asDemo = demo; var l = get(demo); return l.Count + "|" + (l.Count == 0 || demo ? 0 : l[0].At) + DateTime.Today.Day; }, (list, demo) =>
            {
                list.Children.Add(Ui.SectionTitle("MORCEAUX ÉCOUTÉS"));
                var l = get(demo);
                if (l.Count == 0) list.Children.Add(ListEmpty("Les morceaux écoutés plus de dix secondes s'ajouteront ici."));
                foreach (var x in l)
                {
                    string name = string.IsNullOrEmpty(x.Artist) ? x.Title : x.Artist + " - " + x.Title;
                    ListRow(list, x.Title, x.Artist, Diary.When(x.At, DateTime.Now), null, () => { if (still || editing) return; try { Clipboard.SetDataObject(name, true); } catch { } }, "Clic : copier « " + name + " »");
                }
            });
            ws.Title = "Morceaux écoutés"; ws.Empty = "Les morceaux écoutés s'ajouteront ici";
            ws.Items = () => get(asDemo).Select(x => new LookItem { Name = x.Title, Sub = x.Artist ?? "", When = Diary.When(x.At, DateTime.Now), Click = () => { try { Clipboard.SetDataObject(string.IsNullOrEmpty(x.Artist) ? x.Title : x.Artist + " - " + x.Title, true); Toast(new DiscordNotification { Title = "Copié", Body = x.Title }, Ui.Accent, 3); } catch { } } }).ToList();
            if (Shows.Is(b)) ws.View.ToolTip = "Clic sur un morceau : copier son nom";
            return ws;
        }

        Widget BuildJournal(BlockPlace b)
        {
            string what = Widgets.Get(b, "quoi"); bool asDemo = still;
            Func<bool, List<Diary.Line>> get = demo =>
            {
                long t = DateTime.Now.Ticks, m = TimeSpan.TicksPerMinute;
                var all = demo ? new List<Diary.Line>
                {
                    new Diary.Line { Title = "Carte graphique à 87 °C", Text = "Au-dessus de ta limite de 85 °C depuis dix secondes.", Kind = 1, At = t - 3 * m },
                    new Diary.Line { Title = "Léa", Text = "est dans ton salon", Kind = 2, At = t - 9 * m },
                    new Diary.Line { Title = "Partie commencée", Text = "« En jeu »", At = t - 12 * m },
                    new Diary.Line { Title = "Casque : 18 %", Text = "Plus beaucoup de batterie : pense à recharger.", Kind = 1, At = t - 40 * m },
                } : diary.Lines;
                return all.Where(x => what.Length == 0 || (what == "1" ? x.Kind == 1 : x.Kind != 2)).Take(40).ToList();
            };
            var ws = ListWidget(b, demo => { asDemo = demo; var l = get(demo); return l.Count + "|" + (l.Count == 0 || demo ? 0 : l[0].At) + DateTime.Today.Day; }, (list, demo) =>
            {
                list.Children.Add(Ui.SectionTitle("HISTORIQUE"));
                var l = get(demo);
                if (l.Count == 0) list.Children.Add(ListEmpty("Rien à signaler. Les alertes de la Régie resteront ici."));
                foreach (var x in l) ListRow(list, x.Title, x.Text, Diary.When(x.At, DateTime.Now), x.Kind == 1 ? Orange : x.Kind == 2 ? Ui.Green : Ui.Accent, null, null);
            });
            ws.Title = "Historique"; ws.Empty = "Rien à signaler";
            ws.Items = () => get(asDemo).Select(x => new LookItem { Name = x.Title, Sub = x.Text ?? "", When = Diary.When(x.At, DateTime.Now), Tint = x.Kind == 1 ? Color.FromRgb(0xFF, 0xB8, 0x4A) : x.Kind == 2 ? Good5 : (Color?)null }).ToList();
            return ws;
        }

        // ---------------------------------------------------------------- molette sur un bouton

        /// <summary>Change le volume visé d'un cran. Rend ce qu'il faut afficher en grand, ou null si ce bouton n'a pas de volume.</summary>
        string WheelVolume(string a, string p, int dir)
        {
            string target = Wheel.Target(a, p);
            if (target == null) return null;
            try
            {
                if (target.Length == 0)
                {
                    glider.Drop("");
                    if (dir > 0 && mixer.MasterMuted) mixer.MasterMuted = false;
                    mixer.MasterVolume = (float)Math.Max(0, Math.Min(1, Math.Round(mixer.MasterVolume + dir * .02, 2)));
                    SyncMaster();
                    return Pct(mixer.MasterVolume);
                }
                string key = target.StartsWith("app:") ? target.Substring(4) : null;
                var row = apps.Values.FirstOrDefault(r => key != null ? string.Equals(r.Data.Key, key, StringComparison.OrdinalIgnoreCase)
                    : target == "jeu" ? liveGame != null && Auto.SameGame(r.Data.Key, liveGame.Exe) : Mix.Family(r.Data.Key) == target);
                if (row == null) return target == "jeu" ? "Pas de jeu" : "Fermée";
                glider.Drop(row.Data.Key);
                if (dir > 0 && row.Data.Muted) row.Data.Muted = false;
                row.Data.Volume = (float)Math.Max(0, Math.Min(1, Math.Round(row.Data.Volume + dir * .02, 2)));
                SyncApp(row);
                return Pct(row.Data.Volume);
            }
            catch { return null; }
        }

        /// <summary>Le pourcentage en grand par-dessus le bouton, pendant qu'on tourne la molette.</summary>
        void WheelOn(Border box, Grid host, string a, Func<string> p)
        {
            if (Wheel.Target(a, p()) == null) return;
            var text = new TextBlock { Foreground = Brushes.White, FontWeight = FontWeights.Bold, FontSize = 20 };
            var big = new Border { Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x12, 0x16, 0x20)), CornerRadius = new CornerRadius(11), Padding = new Thickness(5), IsHitTestVisible = false, Visibility = Visibility.Collapsed, Child = new Viewbox { Child = text, MaxHeight = 60 } };
            host.Children.Add(big);
            DispatcherTimer off = null;
            box.MouseWheel += (s, e) =>
            {
                if (still || editing || !config.WheelButtons) return;
                string say = WheelVolume(a, p(), e.Delta > 0 ? 1 : -1);
                if (say == null) return;
                e.Handled = true;
                text.Text = say; big.Visibility = Visibility.Visible;
                if (off == null) { off = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.1) }; off.Tick += (o, x) => { off.Stop(); big.Visibility = Visibility.Collapsed; }; }
                off.Stop(); off.Start();
            };
        }

        // ---------------------------------------------------------------- le soir, la luminosité

        Border dimmer;
        Grid edgeGlow;
        DateTime themeTry = DateTime.MinValue;   // un thème vient d'être choisi : on le montre un moment, même si ce n'est pas son heure

        void BuildVeils()
        {
            dimmer = new Border { Background = Brushes.Black, Opacity = 0, IsHitTestVisible = false };
            Grid.SetRowSpan(dimmer, 3); Children.Add(dimmer);
            edgeGlow = new Grid { Opacity = 0, IsHitTestVisible = false };
            for (int i = 0; i < 4; i++)
            {
                var r = new Rectangle();
                if (i < 2) { r.Height = 70; r.VerticalAlignment = i == 0 ? VerticalAlignment.Top : VerticalAlignment.Bottom; }
                else { r.Width = 70; r.HorizontalAlignment = i == 2 ? HorizontalAlignment.Left : HorizontalAlignment.Right; }
                edgeGlow.Children.Add(r);
            }
            Grid.SetRowSpan(edgeGlow, 3); Children.Add(edgeGlow);
        }

        /// <summary>Les bords de l'écran 2 brillent trois fois : visible du coin de l'œil, sans quitter le jeu des yeux.</summary>
        void Glow(Brush color)
        {
            var c = color as SolidColorBrush;
            if (c == null || !config.EdgeGlow || (!onScreen && !still)) return;
            Point a0 = new Point(0, 0), right = new Point(1, 0), low = new Point(0, 1);
            Point[] from = { a0, low, a0, right }, to = { low, a0, right, a0 };
            for (int i = 0; i < 4; i++) ((Rectangle)edgeGlow.Children[i]).Fill = new LinearGradientBrush(Ink.Fade(c.Color, .85), Ink.Fade(c.Color, 0), from[i], to[i]);
            if (still) { edgeGlow.Opacity = .9; return; }
            var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            double[] at = { 0, .35, .8, 1.2, 1.65, 2.05, 3 }, v = { 0, 1, .25, 1, .25, 1, 0 };
            for (int i = 0; i < at.Length; i++) a.KeyFrames.Add(new LinearDoubleKeyFrame(v[i], KeyTime.FromTimeSpan(TimeSpan.FromSeconds(at[i]))));
            Timeline.SetDesiredFrameRate(a, 30);
            edgeGlow.BeginAnimation(OpacityProperty, a);
        }

        void DimOnOverlay(object s, DependencyPropertyChangedEventArgs e) { if (overlay.Visibility != Visibility.Visible) ApplyDim(); }

        int DimNow { get { return config.DimNight >= 0 && Themes.Night ? config.DimNight : config.Dim; } }

        void ApplyDim() { dimmer.Opacity = onScreen || still ? Math.Max(0, Math.Min(70, DimNow)) / 100.0 : 0; }

        void WatchNight()
        {
            if (still || DateTime.Now < themeTry) return;
            bool night = (config.NightThemeOn || config.DimNight >= 0) && NightTime.Is(config, DateTime.Now);
            if (night != Themes.Night) { Themes.Night = night; ApplyTheme(); }
            ApplyDim();
        }

        void TryTheme(bool night)
        {
            themeTry = DateTime.Now.AddSeconds(15); Themes.Night = night;
            SaveConfig(); ApplyTheme(); RenderEditBar(null);
        }

        void NightThemeTools(StackPanel sp)
        {
            var on = new WrapPanel();
            on.Children.Add(Chip(config.NightThemeOn ? "✓ Un autre thème le soir" : "Un autre thème le soir", () => { config.NightThemeOn = !config.NightThemeOn; TryTheme(config.NightThemeOn); }, false, "Le tableau change de couleurs le soir, et revient le matin"));
            if (config.NightThemeOn) on.Children.Add(Chip("Quand ?", () => OpenSettingsTab("Écran"), false, "Au coucher du soleil, ou à heures fixes"));
            sp.Children.Add(on);
            if (!config.NightThemeOn) return;
            sp.Children.Add(PanelTitle("Thème du soir"));
            sp.Children.Add(ThemeRow(config.NightTheme, id => { config.NightTheme = id; TryTheme(true); }));
        }

        /// <summary>Une pastille par thème, avec ses deux couleurs.</summary>
        static WrapPanel ThemeRow(string now, Action<string> pick)
        {
            var row = new WrapPanel();
            foreach (var th in Themes.All)
            {
                var t = th;
                var dots = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 5, 10, 5) };
                dots.Children.Add(new Border { Width = 22, Height = 14, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), BorderBrush = Ui.Faint, Margin = new Thickness(0, 0, 7, 0), Background = new LinearGradientBrush(new GradientStopCollection { new GradientStop(t.Bg, .5), new GradientStop(t.Accent, .5) }, 0) });
                dots.Children.Add(Ui.Label(t.Name, 12, Ui.Text, FontWeights.SemiBold));
                var c = Ui.Button(dots, () => pick(t.Id), Ui.Hover, Ui.Track, 8);
                c.BorderThickness = new Thickness(1.5); c.BorderBrush = t.Id == (now ?? "") ? Ui.Accent : Brushes.Transparent;
                c.Margin = new Thickness(0, 0, 6, 6);
                row.Children.Add(c);
            }
            return row;
        }

        /// <summary>Un curseur de 30 à 100 % ; rend l'assombrissement voulu.</summary>
        Func<int> LightBar(StackPanel p, string label, int dim)
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 6), Width = 420, HorizontalAlignment = HorizontalAlignment.Left };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) }); row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(54) });
            var name = Ui.Label(label, 12.5, Ui.Dim, FontWeights.Normal); name.VerticalAlignment = VerticalAlignment.Center;
            var bar = new VolumeBar { Value = LightValue(dim) };
            var pct = Ui.Label(100 - dim + " %", 12.5, Ui.Dim, FontWeights.SemiBold); pct.VerticalAlignment = VerticalAlignment.Center; pct.HorizontalAlignment = HorizontalAlignment.Right;
            Func<int> get = () => DimOf(bar.Value);
            bar.ValueChanged += v => { pct.Text = 100 - get() + " %"; dimmer.Opacity = get() / 100.0; };   // se voit tout de suite derrière la fenêtre
            Grid.SetColumn(bar, 1); Grid.SetColumn(pct, 2);
            row.Children.Add(name); row.Children.Add(bar); row.Children.Add(pct);
            p.Children.Add(row);
            return get;
        }

        static double LightValue(int dim) { return 1 - Math.Max(0, Math.Min(70, dim)) / 70.0; }
        static int DimOf(double bar) { return (int)Math.Round((1 - bar) * 70); }

        Widget BuildLight(BlockPlace b)
        {
            var g = new Grid { VerticalAlignment = VerticalAlignment.Center };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var sun = Ui.Glyph("", 18, Ui.Accent); sun.Margin = new Thickness(0, 0, 10, 0);
            var bar = new VolumeBar { VerticalAlignment = VerticalAlignment.Center };
            Color own;
            if (Look.Vivid(b) && !Look.Hex(Widgets.Get(b, "lkacc"), out own)) { bar.OnColor(); sun.Foreground = Brushes.White; }
            var pct = Ui.Label("100 %", 12, Ui.Dim, FontWeights.SemiBold); pct.VerticalAlignment = VerticalAlignment.Center; pct.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(bar, 1); Grid.SetColumn(pct, 2);
            g.Children.Add(sun); g.Children.Add(bar); g.Children.Add(pct);
            bar.ValueChanged += v =>
            {
                if (still || editing) return;
                int d = DimOf(v);
                if (config.DimNight >= 0 && Themes.Night) config.DimNight = d; else config.Dim = d;
                pct.Text = 100 - d + " %"; volumesDirty = true; ApplyDim();
            };
            var box = Shell_(g, 12);
            box.ToolTip = "Assombrit seulement la Régie, quand elle est sur l'écran 2. Les partages d'écran gardent leur luminosité.";
            box.MouseWheel += (s, e) => { if (!still && !editing) bar.Wheel(e.Delta); e.Handled = true; };
            box.SizeChanged += (s, e) => { sun.Visibility = box.ActualWidth < 110 ? Visibility.Collapsed : Visibility.Visible; pct.Visibility = box.ActualWidth < 150 ? Visibility.Collapsed : Visibility.Visible; };
            return new Widget { Place = b, View = box, Tick = () => { if (!bar.Dragging) { bar.Value = LightValue(DimNow); pct.Text = 100 - DimNow + " %"; } }, Demo = () => { bar.Value = .75; pct.Text = "82 %"; } };
        }

        Action BuildEveningSettings(StackPanel p)
        {
            var t = Ui.SectionTitle("LUMINOSITÉ DE LA RÉGIE"); t.Margin = new Thickness(0, 18, 0, 4); p.Children.Add(t);
            var day = LightBar(p, "Luminosité", config.Dim);
            var other = Toggle(p, "Une autre luminosité le soir", config.DimNight >= 0);
            var night = LightBar(p, "Le soir", config.DimNight >= 0 ? config.DimNight : 30);
            Explain(p, "Assombrit seulement la Régie, quand elle est sur l'écran 2. Le widget « Luminosité » met ce curseur sur le tableau. Les partages d'écran gardent leur luminosité.");
            var t2 = Ui.SectionTitle("LE SOIR COMMENCE"); t2.Margin = new Thickness(0, 4, 0, 4); p.Children.Add(t2);
            var mode = Choice(p, new[] { "Au coucher du soleil", "À heure fixe" }, config.NightMode);
            StackPanel sunBox = new StackPanel(), hourBox = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(sunBox); p.Children.Add(hourBox);
            var town = AddField(sunBox, new OptDef { Key = "coin", Label = "Ville la plus proche (tout est calculé sur ton PC)", Type = "choice", Choices = Widgets.Towns }, string.IsNullOrEmpty(config.NightTown) ? "48.85,2.35" : config.NightTown);
            var from = ClockField(hourBox, "De", config.NightFrom); var to = ClockField(hourBox, "À", config.NightTo);
            Action show = () => { sunBox.Visibility = mode() == 0 ? Visibility.Visible : Visibility.Collapsed; hourBox.Visibility = mode() == 1 ? Visibility.Visible : Visibility.Collapsed; };
            p.AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler((s, e) => show()), true);
            show();
            Explain(p, "Sert aussi au thème du soir, qui se choisit dans « Organiser », « Personnaliser ».");
            var t3 = Ui.SectionTitle("ANIMATIONS"); t3.Margin = new Thickness(0, 4, 0, 4); p.Children.Add(t3);
            var move = Choice(p, new[] { "Ralenties pendant une partie", "Toujours fluides", "Arrêtées" }, config.Motion == "v" ? 1 : config.Motion == "0" ? 2 : 0);
            Explain(p, "Néons, vagues, reflets… Ils ne tournent que si la Régie est à l'écran. Le réglage « Animations » de MyDashboard, s'il est sur « Arrêtées », les arrête aussi.");
            return () =>
            {
                config.Motion = move() == 1 ? "v" : move() == 2 ? "0" : "";
                Ui.Calm = config.Motion == "0";
                config.Dim = day(); config.DimNight = other() ? night() : -1;
                config.NightMode = mode(); config.NightTown = town()[0];
                if (WidgetTime.ParseClock(from.Text) >= 0) config.NightFrom = from.Text.Trim();
                if (WidgetTime.ParseClock(to.Text) >= 0) config.NightTo = to.Text.Trim();
                themeTry = DateTime.MinValue; WatchNight(); ApplyDim();
            };
        }

        TextBox ClockField(Panel p, string label, string value)
        {
            var col = new StackPanel { Margin = new Thickness(0, 4, 14, 4) };
            col.Children.Add(Ui.Label(label, 12, Ui.Dim, FontWeights.Normal));
            var box = new TextBox { Text = value ?? "", Width = 96, Background = Ui.Bg, Foreground = Ui.Text, BorderBrush = Ui.PanelLine, CaretBrush = Ui.Text, Padding = new Thickness(8, 5, 8, 5), FontSize = 13, Margin = new Thickness(0, 3, 0, 0) };
            box.PreviewMouseLeftButtonDown += (s, e) => WantKeyboard();
            // une heure mal écrite se voit tout de suite : elle ne sera pas enregistrée
            box.TextChanged += (s, e) => box.Foreground = box.Text.Trim().Length == 0 || WidgetTime.ParseClock(box.Text) >= 0 ? Ui.Text : Ui.Red;
            col.Children.Add(box); p.Children.Add(col);
            return box;
        }

        // ---------------------------------------------------------------- réglages « Jeu »

        Action BuildPlaySettings(StackPanel p)
        {
            var t = Ui.SectionTitle("PENDANT ET APRÈS UNE PARTIE"); t.Margin = new Thickness(0, 0, 0, 4); p.Children.Add(t);
            var rep = Toggle(p, "Montrer un bilan à la fin de chaque partie", config.GameReport);
            var rec = Toggle(p, "Me dire quand je bats un record", config.Records);
            var ping = Toggle(p, "Me prévenir si le ping grimpe ou si la connexion coupe", config.PingAlert);
            Explain(p, "D'après les parties suivies par « Pourquoi ça lag ? ». Pour le ping, la Régie dit si ça vient de ta box ou de plus loin.");
            var check = Toggle(p, "Au lancement d'un jeu, me dire ce qui peut gêner", config.GameCheck);
            var week = Toggle(p, "Le lundi, montrer le bilan de ma semaine de jeu", config.WeekReport);
            Explain(p, "Ce qui peut gêner : un téléchargement, un programme gourmand, peu de mémoire ou d'espace libre. Rien n'est fermé à ta place.");
            var t2 = Ui.SectionTitle("LIMITE DE TEMPS"); t2.Margin = new Thickness(0, 6, 0, 4); p.Children.Add(t2);
            var max = Levels(p, "Temps de jeu par jour", new[] { 0, 1, 2, 3, 4, 5, 6 }, " h", config.PlayMax);
            p.Children.Add(Ui.Label("Arrêter de jouer à (vide : pas de limite)", 12.5, Ui.Dim, FontWeights.Normal));
            var row = new WrapPanel(); p.Children.Add(row);
            var any = ClockField(row, "Chaque soir", config.StopAt);
            var m = ClockField(row, "Avant un matin", config.StopMorning); var a = ClockField(row, "Avant un après-midi", config.StopAfternoon); var n = ClockField(row, "Avant une nuit", config.StopNight);
            Explain(p, "Par exemple 23:00. Un message 15 minutes avant, puis à l'heure : le jeu n'est jamais fermé. Une case de poste vide prend l'heure de « Chaque soir »." + (ShiftWidget() == null ? " Pour que tes postes comptent, pose d'abord le widget « Poste de la semaine »." : " Les postes viennent de ton widget « Poste de la semaine »."));
            Func<TextBox, string, string> read = (box, old) => { string v = box.Text.Trim(); return v.Length == 0 || WidgetTime.ParseClock(v) >= 0 ? v : old; };
            return () =>
            {
                config.GameReport = rep(); config.Records = rec(); config.PingAlert = ping(); config.GameCheck = check(); config.WeekReport = week(); config.PlayMax = max();
                config.StopAt = read(any, config.StopAt); config.StopMorning = read(m, config.StopMorning); config.StopAfternoon = read(a, config.StopAfternoon); config.StopNight = read(n, config.StopNight);
            };
        }

        // ---------------------------------------------------------------- changer de disposition en douceur

        Image pageGhost;

        /// <summary>Fait le changement, puis fond l'ancien tableau dans le nouveau.</summary>
        void Smoothly(Action change)
        {
            if (still || !config.SmoothPages || !started || editing || !Seen || body.ActualWidth < 50 || body.ActualHeight < 50) { change(); return; }
            string before = layoutKey;
            RenderTargetBitmap shot = null;
            try
            {
                var src = PresentationSource.FromVisual(this);
                double k = src == null ? 1 : src.CompositionTarget.TransformToDevice.M11;
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen()) dc.DrawRectangle(new VisualBrush(body) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, 0, body.ActualWidth, body.ActualHeight));
                shot = new RenderTargetBitmap((int)(body.ActualWidth * k), (int)(body.ActualHeight * k), 96 * k, 96 * k, PixelFormats.Pbgra32);
                shot.Render(dv); shot.Freeze();
            }
            catch { shot = null; }
            change();
            if (shot == null || before == layoutKey) return;
            if (pageGhost != null) Children.Remove(pageGhost);
            var old = pageGhost = new Image { Source = shot, Stretch = Stretch.Fill, IsHitTestVisible = false, RenderTransform = new TranslateTransform() };
            Grid.SetRow(old, 1);
            Children.Insert(Children.IndexOf(body) + 1, old);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var time = TimeSpan.FromMilliseconds(280);
            var gone = new DoubleAnimation(1, 0, time);
            gone.Completed += (s, e) => { Children.Remove(old); if (pageGhost == old) pageGhost = null; StreamsSoon(); };
            old.BeginAnimation(OpacityProperty, gone);
            ((TranslateTransform)old.RenderTransform).BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, -36, time) { EasingFunction = ease });
            var move = new TranslateTransform();
            body.RenderTransform = move;
            body.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time) { FillBehavior = FillBehavior.Stop });
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(36, 0, time) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        }

        // ---------------------------------------------------------------- sauvegardes du tableau

        void DayCopy()
        {
            if (still || editing) return;
            try { Copies.Daily(CopiesDir, config, DateTime.Now); } catch { }
        }

        void ShowCopies()
        {
            overlay.Children.Clear();
            var sp = new StackPanel { Width = 480 };
            sp.Children.Add(Ui.Label("Sauvegardes du tableau", 20, Ui.Text, FontWeights.SemiBold));
            Explain(sp, "Une copie est gardée chaque jour où le tableau a changé, vingt au plus. Reprendre une copie remet les dispositions et le thème ; tes réglages de Discord, de son et d'alertes ne bougent pas.");
            var note = Note();
            var names = still ? new List<string> { Copies.Before, DateTime.Today.ToString("yyyy-MM-dd"), DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd"), DateTime.Today.AddDays(-5).ToString("yyyy-MM-dd") } : new List<string>();
            try { if (!still) names = Copies.Names(CopiesDir); } catch { }
            if (names.Count == 0) sp.Children.Add(ListEmpty("Pas encore de copie. La première se fait au démarrage de la Régie."));
            foreach (var x in names)
            {
                string name = x;
                BoardCopy copy = null;
                try { copy = still ? BoardCopy.Of(config) : Copies.Read(CopiesDir, name); } catch { }
                if (copy == null) continue;
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                var back = ConfirmChip("Reprendre", "Sûr ? Reclique", () => TakeBack(name, note), "Remet le tableau comme il était. L'actuel est gardé, en tête de cette liste");
                DockPanel.SetDock(back, Dock.Right); row.Children.Add(back);
                var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                txt.Children.Add(Ui.Label(Copies.Title(name, DateTime.Now), 13.5, Ui.Text, FontWeights.SemiBold));
                int n = 1 + (copy.Pages == null ? 0 : copy.Pages.Count), k = copy.Widgets_;
                txt.Children.Add(Ui.Label(n + (n > 1 ? " dispositions" : " disposition") + "  ·  " + k + (k > 1 ? " widgets" : " widget"), 11.5, Ui.Dim, FontWeights.Normal));
                row.Children.Add(txt);
                sp.Children.Add(new Border { Background = Ui.Hover, CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8, 8, 0), Margin = new Thickness(0, 0, 0, 8), Child = row });
            }
            sp.Children.Add(note);
            var close = Ui.TextButton("Fermer", () => overlay.Visibility = Visibility.Collapsed, false);
            close.HorizontalAlignment = HorizontalAlignment.Right; close.Margin = new Thickness(0, 10, 0, 0);
            sp.Children.Add(close);
            ShowCard(sp);
        }

        void TakeBack(string name, TextBlock note)
        {
            if (still) return;
            try
            {
                var copy = Copies.Read(CopiesDir, name);
                if (copy == null) { Say(note, "Cette copie n'a pas pu être lue.", true); return; }
                if (!Copies.Write(CopiesDir, Copies.Before, config)) { Say(note, "Le tableau actuel n'a pas pu être gardé : rien n'a changé.", true); return; }
                if (editing) ToggleEdit();
                copy.Put(config);
                undone.Clear(); redone.Clear(); manualKey = null;
                SaveConfig(); ApplyTheme(); LoadLayout();
                overlay.Visibility = Visibility.Collapsed;
            }
            catch (Exception ex) { Say(note, "Reprise impossible : " + ex.Message, true); }
        }

        // ---------------------------------------------------------------- rendus de vérification

        void DemoLife(int i)
        {
            if (i == 43)
            {
                var l = Blocks.Normalize(null);
                foreach (var z in l.Where(x => Blocks.OnGrid(x.Id))) z.Hidden = true;
                Action<string, int, int, int, int, string> put = (kind, x, y, w, h, opt) =>
                    l.Add(new BlockPlace { Id = kind + "#" + (l.Count + 1), X = x, Y = y, W = w, H = h, Opt = opt.Split(';').Where(o => o.Contains("=")).ToDictionary(o => o.Split('=')[0], o => o.Split('=')[1]) });
                put(Widgets.Records, 0, 0, 8, 7, ""); put(Widgets.Memo, 8, 0, 8, 7, ""); put(Widgets.Parole, 16, 0, 8, 7, "");
                put(Widgets.Ecoutes, 0, 7, 8, 8, ""); put(Widgets.Journal, 8, 7, 9, 8, ""); put(Widgets.Lumiere, 17, 7, 7, 3, "");
                put(Widgets.Records, 17, 10, 4, 5, "lkacc=#FF7A45"); put(Widgets.Parole, 21, 10, 3, 5, "lkacc=#1FD6A0");
                put(Widgets.Personne, 0, 15, 7, 3, "qui=2"); put(Widgets.Lumiere, 7, 15, 3, 3, "fond=#C07412"); put(Widgets.Act, 10, 15, 3, 3, "a=mutegen"); put(Widgets.Journal, 13, 15, 5, 5, "quoi=1"); put(Widgets.Memo, 18, 15, 6, 4, "");
                layout = l; ApplyLayout();
            }
            if (i == 44) OpenSettingsTab("Jeu");
            if (i == 45) { config.DimNight = 40; config.NightMode = 1; OpenSettingsTab("Écran"); }
            if (i == 46) ShowCopies();
            if (i == 47)
            {
                toasts.Children.Clear();
                PingWarn(PingWatch.Fault.NetSlow, 164, 31);
                Cheer("Rust", new List<string> { "ta plus longue partie, 5 h 12", "ton meilleur ping moyen, 27 ms" });
                Warn("C'est l'heure d'arrêter", "Tu avais prévu 22:30. Demain : matin.", Ui.Red);
            }
            if (i == 48) { config.NightThemeOn = true; config.NightTheme = "braise"; Themes.Night = true; ApplyTheme(); if (!editing) ToggleEdit(); panelTab = 1; RenderEditBar(null); }
            if (i == 49) ShowWidgetOptions(new BlockPlace { Id = Widgets.Act + "#l", W = 3, H = 3, Opt = new Dictionary<string, string> { { "a", "micro" }, { Acts.Long, "casque\t\t\t" } } });
            if (i == 49) foreach (var sv in overlay.Children.OfType<Border>().Select(x => x.Child).OfType<ScrollViewer>()) sv.ScrollToVerticalOffset(720);
        }
    }
}
