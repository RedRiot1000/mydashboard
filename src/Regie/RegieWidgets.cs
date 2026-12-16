using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyDashboard.RegieApp
{
    /// <summary>Les petits widgets du tableau : un widget, une chose. Chacun peut être posé en plusieurs exemplaires.</summary>
    public partial class RegieBoard
    {
        /// <summary>Un exemplaire affiché : sa vue, ce qu'il rafraîchit chaque seconde, et ce qu'il montre en exemple dans l'éditeur.</summary>
        class Widget { public BlockPlace Place; public FrameworkElement View; public Action Tick, Demo, Peak; public bool Voice; public FrameworkElement Screen; public Action<List<string>, List<StreamTiler.RECT>, double, double> Wall;
            // ce que le widget montre, pour qu'une autre présentation puisse le redessiner
            public TextBlock Value, Caption; public Func<List<LookItem>> Items; public Func<List<double>> Series; public Func<DateTime> Now; public string Title, Empty; public FrameworkElement[] Keep; public bool Bare; public Action Repaint; }

        readonly Dictionary<string, Widget> widgets = new Dictionary<string, Widget>();
        /// <summary>Nombre de widgets qui n'ont pas pu se construire (pour les tests).</summary>
        public int WidgetFailures { get; private set; }
        static readonly CultureInfo FrC = CultureInfo.GetCultureInfo("fr-FR");

        // ---------------------------------------------------------------- données partagées

        RustDiagApp.RustDiagPage.LiveGame liveGame;   // la partie suivie (null = aucune), relue toutes les 2 s
        double liveCpuTemp = -1;
        List<SrvRow> srvCache = new List<SrvRow>();
        DateTime srvRead = DateTime.MinValue;
        bool srvReading;

        bool AnyWidget(string kind) { return widgets.Keys.Any(k => Blocks.KindOf(k) == kind); }

        /// <summary>Chaque seconde : les widgets visibles se mettent à jour (dans l'éditeur, ceux qui ont un exemple le gardent).</summary>
        void TickWidgets()
        {
            if (still || widgets.Count == 0 || !Seen) return;   // pas à l'écran : rien à rafraîchir
            bool needSrv = AllWidgets().Any(w => Blocks.KindOf(w.Place.Id) == Widgets.Serveur || Blocks.KindOf(w.Place.Id) == Widgets.SrvList || Widgets.Get(w.Place, "a").StartsWith("srv"));
            if (needSrv && !srvReading && (DateTime.Now - srvRead).TotalSeconds >= 3)
            {
                srvReading = true;
                Task.Run(() => { try { return ReadServers(); } catch { return new List<SrvRow>(); } })
                    .ContinueWith(t => Ui_(() => { srvCache = t.Result; srvRead = DateTime.Now; srvReading = false; }));
            }
            foreach (var w in widgets.Values.ToList())
            {
                if (editing && w.Demo != null) continue;
                try { if (w.Tick != null) w.Tick(); } catch { }
            }
        }

        /// <summary>Les alarmes sonnent même si leur widget n'est pas affiché (autre disposition, « Organiser », Régie rangée).</summary>
        void CheckAlarms()
        {
            if (still) return;
            var due = Alarms.Check(config, DateTime.Now, layoutKey);
            if (due.Count == 0) return;
            SaveConfig();
            PlayRing();
            foreach (var d in due)
            {
                string body = "Il est " + DateTime.Now.ToString("HH:mm") + ".";
                Toast(new DiscordNotification { Title = d.Name, Body = body });
                if (!IsVisible) Shell.Current.Notify(d.Name, body, "regie");
            }
        }

        /// <summary>Enregistre ce qu'un widget a changé lui-même (chrono, alarme éteinte…), y compris quand il est rangé dans un groupe.</summary>
        void SaveWidgets()
        {
            foreach (var kv in groupKids)
            {
                Widget w;
                if (widgets.TryGetValue(kv.Key, out w) && ReferenceEquals(w.Place, Blocks.Find(layout, kv.Key))) w.Place.Opt["items"] = Groups.Format(kv.Value.Select(k => k.Place).ToList());
            }
            SaveLayout();
        }

        void DemoWidgets()
        {
            foreach (var w in widgets.Values.ToList()) { try { if (w.Demo != null) w.Demo(); else if (w.Tick != null) w.Tick(); } catch { } }
        }

        // ---------------------------------------------------------------- briques

        static Border Shell_(UIElement child, double pad = 10)
        {
            return new Border { Background = Ui.Panel, BorderBrush = Ui.PanelLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(pad), Child = child, ClipToBounds = true };
        }

        /// <summary>Le contenu grandit avec le widget (jusqu'à « max » fois sa taille).</summary>
        static Viewbox Fit(UIElement child, double max = 4)
        {
            var host = new Border { Child = child, HorizontalAlignment = HorizontalAlignment.Center };
            var v = new Viewbox { Child = host, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.Both };
            v.SizeChanged += (s, e) =>
            {
                // sans limite, un seul chiffre dans un grand widget deviendrait énorme
                if (host.ActualHeight <= 0) return;
                v.MaxHeight = host.ActualHeight * max;
            };
            return v;
        }

        /// <summary>La taille du texte suit la case du widget (et la longueur de la valeur, pour qu'elle tienne en largeur).</summary>
        static Border Scaled(StackPanel sp, TextBlock value, TextBlock label, double share = 0.44)
        {
            sp.VerticalAlignment = VerticalAlignment.Center;
            sp.HorizontalAlignment = HorizontalAlignment.Stretch;
            var box = Shell_(sp, 8);
            int lastLen = -1;
            Action fit = () =>
            {
                double w = box.ActualWidth - 20, h = box.ActualHeight - 16;
                if (w <= 0 || h <= 0) return;
                int n = Math.Max(3, (value.Text ?? "").Length);
                lastLen = n;
                value.FontSize = Math.Max(11, Math.Min(72, Math.Min(h * share, w / (n * 0.6))));
                if (label != null) label.FontSize = Math.Max(9.5, Math.Min(16, value.FontSize * 0.44));
            };
            box.SizeChanged += (s, e) => fit();
            value.TargetUpdated += (s, e) => fit();
            box.LayoutUpdated += (s, e) => { if (Math.Max(3, (value.Text ?? "").Length) != lastLen) fit(); };
            return box;
        }

        static StackPanel Big(out TextBlock value, out TextBlock label, string labelText)
        {
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            value = Ui.Label("—", 22, Ui.Text, FontWeights.SemiBold);
            value.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(value);
            label = Ui.Label(labelText ?? "", 10.5, Ui.Dim, FontWeights.Normal);
            label.HorizontalAlignment = HorizontalAlignment.Center; label.TextTrimming = TextTrimming.CharacterEllipsis; label.TextAlignment = TextAlignment.Center;
            if (!string.IsNullOrEmpty(labelText)) sp.Children.Add(label);
            return sp;
        }

        Widget Simple(BlockPlace b, string label, Func<string> text, Func<string> demo = null, Func<Brush> color = null)
        {
            TextBlock v, l;
            var sp = Big(out v, out l, label);
            var w = new Widget { Place = b, View = Scaled(sp, v, l), Value = v, Caption = l };
            w.Tick = () => { v.Text = text() ?? "—"; v.Foreground = color != null ? color() : Ui.Text; };
            if (demo != null) w.Demo = () => { v.Text = demo(); v.Foreground = Ui.Text; };
            return w;
        }

        static Border Mini(string text, Action click, bool accent, string tip = null)
        {
            var t = Ui.Label(text, 11.5, accent ? Brushes.White : Ui.Text, FontWeights.SemiBold);
            t.Margin = new Thickness(8, 4, 8, 4);
            var bt = Ui.Button(t, click, accent ? Ui.Accent : Ui.Hover, accent ? Ui.AccentHover : Ui.Track, 7);
            bt.Margin = new Thickness(0, 0, 5, 0);
            if (tip != null) bt.ToolTip = tip;
            return bt;
        }

        // ---------------------------------------------------------------- construction

        Widget BuildWidget(BlockPlace b)
        {
            Widget w;
            try { w = BuildWidgetCore(b); }
            catch (Exception ex) { WidgetFailures++; w = new Widget { Place = b, View = Shell_(new TextBlock { Text = "Widget en panne : " + ex.Message, Foreground = Ui.Dim, FontSize = 11, TextWrapping = TextWrapping.Wrap }) }; }
            w.Place = b;
            try { ApplyLook(w); } catch { }
            try { React(w); } catch { }
            try { if (still && w.Demo != null) w.Demo(); else if (w.Tick != null) w.Tick(); } catch { }
            return w;
        }

        Widget BuildWidgetPlain(BlockPlace b)
        {
            switch (Blocks.KindOf(b.Id))
            {
                case Widgets.Act: return BuildAct(b);
                case Widgets.Groupe: return Widgets.Get(b, "pile") == "1" ? BuildPile(b) : BuildGroup(b);
                case Widgets.Lanceur: return BuildLauncher(b);
                case Widgets.Bilan: return BuildWeek(b);
                case Widgets.Heure:
                    if (Allure(b).Length > 0) return FaceClock(b, () => DateTime.Now, null);
                    return Simple(b, null, () => DateTime.Now.ToString(Widgets.Get(b, "sec") == "1" ? "HH:mm:ss" : "HH:mm"));
                case Widgets.Date:
                    if (Allure(b).Length > 0) return FaceDate(b);
                    return Simple(b, null, () => DateText(DateTime.Now));
                case Widgets.Chrono: return BuildChrono(b);
                case Widgets.Rebours: return Allure(b).Length > 0 ? FaceRebours(b) : BuildRebours(b);
                case Widgets.Alarme: return BuildAlarme(b);
                case Widgets.Minuteurs: return BuildTimerList(b);
                case Widgets.TempsJeu: return BuildPlayTime(b);
                case Widgets.Jeu: return BuildGameName(b);
                case Widgets.Mesure: return BuildMeasure(b);
                case Widgets.Courbe: return Allure(b).Length > 0 ? FaceCurve(b) : BuildCurve(b);
                case Widgets.VolGen: return Allure(b).Length > 0 ? FaceVolume(b, null) : BuildVolume(b, null);
                case Widgets.VolApp: return Allure(b).Length > 0 ? FaceVolume(b, Widgets.Get(b, "app")) : BuildVolume(b, Widgets.Get(b, "app"));
                case Widgets.Debit: return BuildNetSpeed(b);
                case Widgets.Disque: return Allure(b).Length > 0 ? FaceDisk(b) : BuildDisk(b);
                case Widgets.Batteries: return BuildBatteries(b);
                case Widgets.Temoin:
                    return Simple(b, "Témoin de blocage", () => { try { return PcAJourApp.Witness.On ? "Allumé" : "Éteint"; } catch { return "—"; } }, () => "Allumé");
                case Widgets.Serveur: return BuildServer(b);
                case Widgets.SrvList: return BuildServerList(b);
                case Widgets.Note: return BuildNote(b);
                case Widgets.Veille: return BuildVeille(b);
                case Widgets.Meteo: return BuildMeteo(b);
                case Widgets.Poste: return BuildPoste(b);
                case Widgets.Texte: return BuildText(b);
                case Widgets.Image: return BuildImage(b);
                case Widgets.Forme: return BuildShape(b);
                case Widgets.Cadre: return BuildFrame(b);
                case Widgets.Morceau: return Allure(b).Length > 0 ? FaceMusic(b) : BuildNowPlaying(b);
                case Widgets.Salon: return BuildSalon(b);
                case Widgets.Personne: return BuildPerson(b);
                case Widgets.Stream: return BuildStream(b);
                case Widgets.Mur: return BuildWall(b);
                case Widgets.Msgs: return BuildMsgs(b);
                case Widgets.Logo: return BuildLogo(b);
                case Widgets.Onde: return BuildWave(b);
                case Widgets.Anneaux: return BuildRings(b);
                case Widgets.Mois: return BuildMonth(b);
                case Widgets.Progres: return BuildElapsed(b);
                case Widgets.Compteur: return BuildCounter(b);
                case Widgets.Tirage: return BuildLuck(b);
                case Widgets.Ciel: return BuildSky(b);
                case Widgets.Ailleurs: return BuildElsewhere(b);
                case Widgets.Lune: return BuildMoon(b);
                case Widgets.Soleil: return BuildSun(b);
                case Widgets.Pomodoro: return BuildPomo(b);
                case Widgets.Rappel: return BuildNudge(b);
                case Widgets.Liste: return BuildTodo(b);
                case Widgets.Diapo: return BuildSlides(b);
                case Widgets.SemaineJeu: return BuildWeekPlay(b);
                case Widgets.TopJeux: return BuildTopGames(b);
                case Widgets.Derniere: return BuildLastGame(b);
                case Widgets.Prix: return BuildPrice(b);
                case Widgets.Score: return BuildScore(b);
                case Widgets.Roue: return BuildWheel(b);
                case Widgets.Habitude: return BuildHabit(b);
                case Widgets.Records: return BuildRecords(b);
                case Widgets.Memo: return BuildMemo(b);
                case Widgets.Parole: return BuildTalk(b);
                case Widgets.Ecoutes: return BuildSongs(b);
                case Widgets.Journal: return BuildJournal(b);
                case Widgets.Lumiere: return BuildLight(b);
                case Widgets.Gourmands: return BuildEaters(b);
                case Widgets.Clips: return BuildClips(b);
                case Widgets.Anniv: return BuildBirthdays(b);
                case Widgets.Heures: return BuildHours(b);
                case Widgets.Reflexe: return BuildReflex(b);
            }
            return new Widget { Place = b, View = Shell_(new TextBlock { Text = b.Id, Foreground = Ui.Dim }) };
        }

        /// <summary>Un widget dont un réglage indispensable manque encore (le serveur à suivre, la note à afficher…).</summary>
        static bool NeedsSetup(BlockPlace b)
        {
            switch (Blocks.KindOf(b.Id))
            {
                case Widgets.Act:
                    var d = Acts.Def(Widgets.Get(b, "a"));
                    if (d == null) return false;
                    if (d.Id == Acts.Chain) return Acts.ParseSteps(Widgets.Get(b, "steps")).Count == 0;
                    return d.Pick != null && Widgets.Get(b, "p").Length == 0;
                case Widgets.Groupe: return Groups.Parse(Widgets.Get(b, "items")).Count == 0;
                case Widgets.VolApp: return Widgets.Get(b, "app").Length == 0;
                case Widgets.Personne: return Widgets.Get(b, "qui").Length == 0;
                case Widgets.Serveur: return Widgets.Get(b, "srv").Length == 0;
                case Widgets.Note: return Widgets.Get(b, "note").Length == 0;
                case Widgets.Meteo: case Widgets.Heures: return Widgets.Get(b, "ville").Length == 0;
                case Widgets.Anniv: case Widgets.Roue: return Widgets.Get(b, "liste").Length == 0;
                case Widgets.Rebours: return Widgets.Get(b, "date").Length == 0;
                case Widgets.Alarme: return Widgets.Get(b, "h").Length == 0;
                case Widgets.Texte: return Widgets.Get(b, "nom").Length == 0;
                case Widgets.Image: return Widgets.Get(b, "img").Length == 0;
                case Widgets.Diapo: return Widgets.Get(b, "dos").Length == 0;
                case Widgets.Tirage: return Widgets.Get(b, "quoi") == "liste" && Widgets.Get(b, "liste").Length == 0;
                case Widgets.Logo: return Widgets.Get(b, "lklogo") == "fichier" && Widgets.Get(b, "lklogof").Length == 0;
            }
            return false;
        }

        static TextBlock Hint(string text)
        {
            return new TextBlock { Text = text, Foreground = Ui.Faint, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }

        // ---------------------------------------------------------------- temps

        Widget BuildChrono(BlockPlace b)
        {
            var time = Ui.Label("0:00,0", 26, Ui.Text, FontWeights.SemiBold);
            time.HorizontalAlignment = HorizontalAlignment.Center;
            var name = Ui.Label(Widgets.Get(b, "nom"), 10.5, Ui.Dim, FontWeights.Normal);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            var top = new StackPanel();
            if (name.Text.Length > 0) top.Children.Add(name);
            top.Children.Add(time);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
            var laps = new TextBlock { Foreground = Ui.Dim, FontSize = 11, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 5, 0, 0), TextWrapping = TextWrapping.Wrap };
            Border go = null;
            Action paint = () =>
            {
                time.Text = Stopwatches.Format(Stopwatches.Elapsed(b, DateTime.Now));
                ((TextBlock)go.Child).Text = Stopwatches.Running(b) ? "Pause" : "Départ";
                var l = Stopwatches.Laps(b);
                laps.Text = string.Join("   ", l.Take(3).Select((x, i) => "T" + (l.Count - i) + " " + Stopwatches.Format(x)));
                laps.Visibility = l.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            };
            go = Mini("Départ", () => { if (still || editing) return; Stopwatches.Toggle(b, DateTime.Now); SaveWidgets(); paint(); }, true);
            row.Children.Add(go);
            row.Children.Add(Mini("Tour", () => { if (still || editing || !Stopwatches.Running(b)) return; Stopwatches.Lap(b, DateTime.Now); SaveWidgets(); paint(); }, false, "Note le temps du tour"));
            row.Children.Add(Mini("Zéro", () => { if (still || editing) return; Stopwatches.Reset(b); SaveWidgets(); paint(); }, false, "Remet à zéro"));
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(top); sp.Children.Add(row); sp.Children.Add(laps);
            var w = new Widget { Place = b, View = Shell_(Fit(sp, 2.5)), Value = time, Caption = name, Keep = new FrameworkElement[] { row } };
            w.Tick = paint;
            return w;
        }

        /// <summary>Les chronos en marche avancent dix fois par seconde.</summary>
        void TickChronos()
        {
            if (still || editing || chronos.Count == 0 || !Seen) return;
            foreach (var w in chronos) if (Stopwatches.Running(w.Place)) { try { w.Tick(); } catch { } }
        }

        Widget BuildRebours(BlockPlace b)
        {
            string nm = Widgets.Get(b, "nom");
            return Simple(b, nm.Length > 0 ? nm : "Compte à rebours", () =>
            {
                var d = WidgetTime.ParseDate(Widgets.Get(b, "date"), DateTime.Now);
                return d == null ? "À régler" : WidgetTime.Until(d.Value - DateTime.Now);
            }, () => "2 j 4 h");
        }

        Widget BuildAlarme(BlockPlace b)
        {
            TextBlock v, l;
            var sp = Big(out v, out l, "Alarme");
            var view = Scaled(sp, v, l);
            view.Cursor = Cursors.Hand;
            view.ToolTip = "Clic : allumer ou éteindre l'alarme";
            var w = new Widget { Place = b, View = view, Value = v, Caption = l };
            Action paint = () =>
            {
                int min = WidgetTime.ParseClock(Widgets.Get(b, "h"));
                bool on = Widgets.Get(b, "on") != "0";
                v.Text = min < 0 ? "À régler" : (min / 60).ToString("00") + ":" + (min % 60).ToString("00");
                v.Foreground = on ? Ui.Text : Ui.Faint;
                string nm = Widgets.Get(b, "nom");
                l.Text = (nm.Length > 0 ? nm : "Alarme") + (on ? "" : " · éteinte");
            };
            view.MouseLeftButtonUp += (s, e) =>
            {
                if (still || editing) return;
                b.Opt["on"] = Widgets.Get(b, "on") == "0" ? "" : "0";
                SaveWidgets(); paint();
            };
            w.Tick = paint;   // la sonnerie ne dépend pas de l'affichage : voir CheckAlarms
            w.Demo = paint;
            return w;
        }

        Widget BuildTimerList(BlockPlace b)
        {
            var list = new StackPanel();
            var texts = new Dictionary<RTimer, TextBlock>();
            string sig = null;
            var dock = new DockPanel();
            var head = Ui.SectionTitle("MINUTEURS"); DockPanel.SetDock(head, Dock.Top); dock.Children.Add(head);
            dock.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            var w = new Widget { Place = b, View = Shell_(dock, 12), Title = "Minuteurs", Empty = "Aucun minuteur lancé" };
            w.Items = () => still && rtimers.Count == 0
                ? new[] { "Pizza|12:40|.7", "Four|3:05|.25", "Pause|24:10|.9" }.Select(x => new LookItem { Name = x.Split('|')[0], Value = x.Split('|')[1], Share = double.Parse(x.Split('|')[2], CultureInfo.InvariantCulture) }).ToList()
                : rtimers.Select(t => new LookItem
                {
                    Name = Timers.Label(t), Value = t.Ringing ? "Terminé" : Countdown.Format(Timers.Left(t, DateTime.Now)), Share = t.Ringing ? 1 : Math.Max(0.0, Math.Min(1.0, Timers.Left(t, DateTime.Now) / (double)Math.Max(1, t.Seconds))), Alert = t.Ringing,
                    Tint = t.Ringing ? Color.FromRgb(0xFF, 0x9A, 0x3D) : (Color?)null, Sub = t.Ringing ? "clic : vu" : "",
                    Click = t.Ringing ? () => { Timers.Seen(rtimers, t); SaveTimers(); RenderTimers(); } : (Action)null, Right = () => { rtimers.Remove(t); SaveTimers(); RenderTimers(); },
                }).ToList();
            if (Shows.Is(b)) w.View.ToolTip = "Clic sur un minuteur terminé : vu. Clic droit : le retirer";
            w.Tick = () =>
            {
                var now = DateTime.Now;
                string s = string.Join("|", rtimers.Select(t => t.Name + t.Seconds + t.Ringing + t.End.Length));
                if (s != sig)
                {
                    sig = s;
                    list.Children.Clear(); texts.Clear();
                    if (rtimers.Count == 0) list.Children.Add(new TextBlock { Text = "Aucun minuteur lancé. Pose un bouton « Lancer un minuteur ».", Foreground = Ui.Faint, FontSize = 11.5, TextWrapping = TextWrapping.Wrap });
                    foreach (var timer in rtimers.ToList())
                    {
                        var t = timer;
                        var g = new Grid { Margin = new Thickness(0, 0, 0, 5) };
                        g.ColumnDefinitions.Add(new ColumnDefinition());
                        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        var nm = Ui.Label(Timers.Label(t), 12.5, Ui.Text, FontWeights.SemiBold);
                        nm.TextTrimming = TextTrimming.CharacterEllipsis; nm.VerticalAlignment = VerticalAlignment.Center;
                        g.Children.Add(nm);
                        var time = Ui.Label("", 15, t.Ringing ? Orange : Ui.Text, FontWeights.SemiBold);
                        time.VerticalAlignment = VerticalAlignment.Center; time.Margin = new Thickness(6, 0, 6, 0);
                        Grid.SetColumn(time, 1); g.Children.Add(time);
                        texts[t] = time;
                        var act = t.Ringing
                            ? Mini("Vu", () => { Timers.Seen(rtimers, t); SaveTimers(); RenderTimers(); }, true)
                            : Mini("×", () => { rtimers.Remove(t); SaveTimers(); RenderTimers(); }, false, "Retirer ce minuteur");
                        Grid.SetColumn(act, 2); g.Children.Add(act);
                        list.Children.Add(g);
                    }
                }
                foreach (var kv in texts) kv.Value.Text = kv.Key.Ringing ? "Terminé" : Countdown.Format(Timers.Left(kv.Key, now));
            };
            return w;
        }

        Widget BuildPlayTime(BlockPlace b)
        {
            double minutes = -1;
            DateTime read = DateTime.MinValue;
            bool busy = false;
            return Simple(b, "Joué aujourd'hui", () =>
            {
                if (!busy && (DateTime.Now - read).TotalSeconds > 600)
                {
                    busy = true;
                    Task.Run(() =>
                    {
                        try
                        {
                            int shortOnes;
                            var today = DateTime.Today;
                            return RustDiagApp.LagHistory.All(out shortOnes).Where(x => x.End >= today).Sum(x => (x.End - (x.Start < today ? today : x.Start)).TotalMinutes);
                        }
                        catch { return -1.0; }
                    }).ContinueWith(t => Ui_(() => { minutes = t.Result; read = DateTime.Now; busy = false; }));
                }
                double m = Math.Max(0, minutes);
                var g = liveGame;
                if (g != null) m += (DateTime.Now - (g.Started < DateTime.Today ? DateTime.Today : g.Started)).TotalMinutes;
                return minutes < 0 && g == null ? "…" : Countdown.Span(TimeSpan.FromMinutes(m));
            }, () => "2 h 40");
        }

        // ---------------------------------------------------------------- jeu

        Widget BuildGameName(BlockPlace b)
        {
            TextBlock v, l;
            var sp = Big(out v, out l, " ");
            var w = new Widget { Place = b, View = Scaled(sp, v, l, 0.36), Value = v, Caption = l };
            w.Tick = () =>
            {
                var g = liveGame;
                v.Text = g == null ? "Aucune partie" : g.Game ?? "Jeu";
                l.Text = g == null ? "Lance un jeu : il est repéré tout seul" : "Depuis " + Countdown.Span(DateTime.Now - g.Started) + "  ·  " + (g.Lags == 0 ? "aucun lag" : g.Lags == 1 ? "1 lag" : g.Lags + " lags");
            };
            w.Demo = () => { v.Text = "Rust"; l.Text = "Depuis 1 h 12  ·  2 lags"; };
            return w;
        }

        static DateTime sensorsAsked = DateTime.MinValue, sensorsChecked = DateTime.MinValue;
        static bool sensorsOn, sensorsBusy;

        /// <summary>Garde éveillés les capteurs de « Mon PC » (température du processeur) tant qu'un widget les affiche, sans avoir à ouvrir ce module.
        /// Ne fait rien s'ils n'ont jamais été activés dans Mon PC.</summary>
        static void KeepSensors()
        {
            if (sensorsBusy || (DateTime.Now - sensorsAsked).TotalSeconds < 2) return;
            sensorsAsked = DateTime.Now; sensorsBusy = true;
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    if ((DateTime.Now - sensorsChecked).TotalSeconds > 60) { sensorsChecked = DateTime.Now; sensorsOn = MonPcApp.Sensors.IsActive(); }
                    if (sensorsOn) MonPcApp.Sensors.Ping();
                }
                catch { }
                finally { sensorsBusy = false; }
            });
        }

        Widget BuildMeasure(BlockPlace b)
        {
            string m = Widgets.Get(b, "m", "ping");
            TextBlock v, l;
            var sp = Big(out v, out l, Widgets.MeasureShort(m));
            var w = new Widget { Place = b, View = Scaled(sp, v, l) };
            w.View.ToolTip = Widgets.MeasureLabel(m);
            w.Tick = () =>
            {
                var g = liveGame;
                var s = g != null ? g.Last : null;
                string text = "—"; int level = 0;
                if (m == "fps")
                {
                    if (still) text = "144";
                    else
                    {
                        TraficApp.Frames.Want();
                        double f = TraficApp.Frames.Now(g == null ? null : g.Exe);
                        var why = TraficApp.Frames.Why();
                        if (f >= 0) { text = Math.Round(f).ToString(); level = f < 30 ? 2 : f < 50 ? 1 : 0; }
                        l.Text = f >= 0 ? Widgets.MeasureShort(m) : why[0];
                        w.View.ToolTip = f >= 0 || why[1].Length == 0 ? Widgets.MeasureLabel(m) : why[1];
                    }
                }
                else if (m == "cpuc")
                {
                    if (!still) KeepSensors();   // les capteurs de « Mon PC » s'endorment quand personne ne les regarde
                    double c = liveCpuTemp;
                    if (g == null || c <= 0) { try { var sn = MonPcApp.Sensors.Latest(); c = sn != null ? sn.CpuTemp : -1; } catch { c = -1; } }
                    text = GameText.Deg(c); level = GameText.TempLevel(c, true);
                }
                else if (s != null)
                    switch (m)
                    {
                        case "ping": if (s.HasNet) { text = GameText.Ms(s.NetMs, s.NetLost); level = GameText.PingLevel(s.NetMs, s.NetLost); } break;
                        case "box": if (s.HasNet) { text = GameText.Ms(s.BoxMs, s.BoxLost); level = GameText.PingLevel(s.BoxMs * 3, s.BoxLost); } break;
                        case "gpu": if (s.HasGpu) text = GameText.Pct(s.Gpu); break;
                        case "gpuc": if (s.HasGpu) { text = GameText.Deg(s.GpuC); level = GameText.TempLevel(s.GpuC, false); } break;
                        case "ram": text = GameText.Go(s.RamFreeMo); level = s.RamFreeMo < 1024 ? 2 : s.RamFreeMo < 2048 ? 1 : 0; break;
                        case "vram": if (s.HasGpu && s.VramTotalMo > 0) { text = GameText.Pct(s.VramPct); level = s.VramPct > 95 ? 2 : s.VramPct > 85 ? 1 : 0; } break;
                        case "cpu": text = GameText.Pct(s.CpuTotal); break;
                    }
                if (g == null && m != "cpuc" && m != "fps" && !still)
                {
                    // aucune partie suivie : la Régie mesure elle-même, tant que ce widget est affiché
                    IdleProbe.Want(m);
                    var idle = IdleProbe.Latest;
                    if (idle != null)
                        switch (m)
                        {
                            case "ping": if (idle.HasNet) { text = idle.NetLost ? "perdu" : Math.Round(idle.NetMs) + " ms"; level = idle.NetLost || idle.NetMs >= 150 ? 2 : idle.NetMs >= 80 ? 1 : 0; } break;
                            case "box": if (idle.HasBox) { text = idle.BoxLost ? "perdu" : Math.Round(idle.BoxMs) + " ms"; level = idle.BoxLost || idle.BoxMs >= 50 ? 2 : idle.BoxMs >= 20 ? 1 : 0; } break;
                            case "gpu": if (idle.Gpu >= 0) text = GameText.Pct(idle.Gpu); break;
                            case "gpuc": if (idle.GpuC > 0) { text = GameText.Deg(idle.GpuC); level = GameText.TempLevel(idle.GpuC, false); } break;
                            case "ram": if (idle.RamFreeMo >= 0) { text = GameText.Go(idle.RamFreeMo); level = idle.RamFreeMo < 1024 ? 2 : idle.RamFreeMo < 2048 ? 1 : 0; } break;
                            case "vram": if (idle.VramPct >= 0) { text = GameText.Pct(idle.VramPct); level = idle.VramPct > 95 ? 2 : idle.VramPct > 85 ? 1 : 0; } break;
                            case "cpu": if (idle.Cpu >= 0) text = GameText.Pct(idle.Cpu); break;
                        }
                    else text = "…";
                }
                v.Text = text;
                v.Foreground = level >= 2 ? Ui.Red : level == 1 ? Orange : text == "—" ? Ui.Faint : Ui.Text;
            };
            w.Demo = () =>
            {
                v.Foreground = Ui.Text;
                switch (m)
                {
                    case "ping": v.Text = "34 ms"; break; case "box": v.Text = "2 ms"; break; case "gpu": v.Text = "91 %"; break; case "gpuc": v.Text = "71 °C"; break;
                    case "cpuc": v.Text = "83 °C"; v.Foreground = Orange; break; case "ram": v.Text = "6,2 Go"; break; case "vram": v.Text = "78 %"; break; case "fps": v.Text = "144"; break; default: v.Text = "46 %"; break;
                }
            };
            return DressMeter(w, v, l, () => Share01(m, Number(v.Text)));
        }

        Widget BuildCurve(BlockPlace b)
        {
            bool temp = Widgets.Get(b, "m") == "temp";
            var spark = MakeSpark();
            var empty = Hint(temp ? "Courbe de température : pendant une partie" : "Courbe du ping : pendant une partie");
            var g0 = new Grid();
            g0.Children.Add(empty);
            var holder = new Viewbox { Child = spark.Box, Stretch = Stretch.Uniform };
            g0.Children.Add(holder);
            var w = new Widget { Place = b, View = Shell_(g0) };
            Action<IList<double>> show = vals =>
            {
                if (temp)
                {
                    double hot = Spark.Worst(vals);
                    int heat = GameText.TempLevel(hot, false);
                    ShowSpark(spark, vals, heat >= 2 ? Ui.Red : heat == 1 ? Orange : Ui.Green, "Carte graphique  ·  max " + Math.Round(hot) + " °C");
                }
                else
                {
                    int lost = Spark.Lost(vals);
                    double worst = Spark.Worst(vals);
                    ShowSpark(spark, vals, lost > 0 ? Ui.Red : worst >= 150 ? Orange : Ui.Accent, "Ping  ·  pire " + Math.Round(worst) + " ms" + (lost == 0 ? "" : "  ·  " + lost + " perdue(s)"));
                }
                empty.Visibility = spark.Box.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            };
            w.Tick = () => { var g = liveGame; show(g == null ? new List<double>() : temp ? g.Temps : g.Pings); };
            w.Demo = () => show(temp
                ? Enumerable.Range(0, 60).Select(i => 66.0 + i / 12.0 + (i * 5 % 3)).ToList()
                : Enumerable.Range(0, 60).Select(i => i == 41 ? 143.0 : i == 42 ? 96.0 : 31.0 + (i * 7 % 9)).ToList());
            return w;
        }

        // ---------------------------------------------------------------- son

        /// <summary>Volume général (app = null) ou d'une seule appli.</summary>
        Widget BuildVolume(BlockPlace b, string app)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var icon = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(8), Background = app == null ? Ui.AccentFill : Ui.Hover, Child = Ui.Glyph(app == null ? "" : "", 13, Brushes.White), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Couper ou remettre le son" };
            g.Children.Add(icon);
            var mid = new Grid { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 0) };
            mid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            mid.ColumnDefinitions.Add(new ColumnDefinition());
            mid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            mid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var name = Ui.Label(app == null ? "Général" : app.Length == 0 ? "Appli à choisir" : char.ToUpper(app[0]) + app.Substring(1), 12.5, Ui.Text, FontWeights.SemiBold);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            var bar = new VolumeBar { Margin = new Thickness(0, 4, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            mid.Children.Add(name); mid.Children.Add(bar);
            Grid.SetColumnSpan(name, 2); Grid.SetRow(bar, 1); Grid.SetColumnSpan(bar, 2);
            Grid.SetColumn(mid, 1); g.Children.Add(mid);
            var pct = Ui.Label("", 12, Ui.Dim, FontWeights.SemiBold);
            pct.VerticalAlignment = VerticalAlignment.Center; pct.MinWidth = 38; pct.TextAlignment = TextAlignment.Right;
            Grid.SetColumn(pct, 2); g.Children.Add(pct);
            Color ownAccent;
            if (Look.Vivid(b) && !Look.Hex(Widgets.Get(b, "lkacc"), out ownAccent)) bar.OnColor();
            Func<AppAudio> find = () => { AppRow r; return app != null && app.Length > 0 && apps.TryGetValue(app, out r) ? r.Data : null; };
            // la vraie icône de l'appli, dès qu'elle a été vue ; fermée, celle de Discord ou Spotify se trouve quand même
            bool iconSet = false;
            Action<FrameworkElement> wear = v => { iconSet = true; icon.Background = Brushes.Transparent; icon.Child = v; };
            if (app != null) { string known = Mix.Family(app); if (known == "discord" || known == "spotify") { wear(Look.View(known, null)); iconSet = false; } }
            bar.ValueChanged += v =>
            {
                if (still || editing) return;
                try { if (app == null) { mixer.MasterVolume = (float)v; SyncMaster(); } else { var a = find(); if (a != null) a.Volume = (float)v; } } catch { }
                pct.Text = Pct(v);
            };
            icon.MouseLeftButtonUp += (s, e) =>
            {
                if (still || editing) return;
                try { if (app == null) { mixer.MasterMuted = !mixer.MasterMuted; SyncMaster(); } else { var a = find(); if (a != null) a.Muted = !a.Muted; } } catch { }
            };
            var volBox = Shell_(g, 12);
            volBox.MouseWheel += (s, e) => { if (still || editing || (app != null && find() == null)) return; bar.Wheel(e.Delta); e.Handled = true; };   // partout sur la carte, pas seulement sur la barre
            // le widget s'adapte à sa taille : petit, le nom passe à gauche de la barre (ou disparaît), et tout rétrécit
            volBox.SizeChanged += (s, e) =>
            {
                double bw = volBox.ActualWidth, bh = volBox.ActualHeight;
                if (bw <= 0 || bh <= 0) return;
                double pad = Math.Max(3, Math.Min(12, bh * 0.16));
                volBox.Padding = new Thickness(Math.Min(12, pad * 1.4), pad, Math.Min(12, pad * 1.4), pad);
                double inner = bh - 2 * pad - 2;
                bool compact = inner < 40;
                double side = Math.Max(14, Math.Min(Math.Min(34, bw * 0.24), compact ? inner : inner * 0.72));
                icon.Width = icon.Height = side; icon.CornerRadius = new CornerRadius(side * 0.27);
                var gl = icon.Child as TextBlock; if (gl != null) gl.FontSize = Math.Max(8, side * 0.44);
                double f = Math.Max(9, Math.Min(14, compact ? inner * 0.55 : inner * 0.3));
                name.FontSize = f; pct.FontSize = Math.Max(9, f * 0.95); pct.MinWidth = f * 3;
                mid.Margin = new Thickness(Math.Min(10, side * 0.35), 0, Math.Min(8, side * 0.3), 0);
                // le petit logo du coin a sa place : il ne recouvre ni le pourcentage, ni l'icône
                double corner = Widgets.Get(b, "lklogo").Length == 0 ? 0 : Math.Max(0, LogoSize(b, bw, bh) + 8 - volBox.Padding.Right);
                bool logoLeft = Widgets.Get(b, "lkpos") == "hg" || Widgets.Get(b, "lkpos") == "bg";
                icon.Margin = new Thickness(logoLeft ? corner : 0, 0, 0, 0); pct.Margin = new Thickness(0, 0, logoLeft ? 0 : corner, 0);
                if (compact)
                {
                    Grid.SetColumnSpan(name, 1); Grid.SetRow(bar, 0); Grid.SetColumn(bar, 1); Grid.SetColumnSpan(bar, 1);
                    bar.Margin = new Thickness(0);
                    bool roomForName = bw > 190;
                    name.Visibility = roomForName ? Visibility.Visible : Visibility.Collapsed;
                    name.MaxWidth = Math.Max(30, bw * 0.3); name.Margin = new Thickness(0, 0, 8, 0); name.VerticalAlignment = VerticalAlignment.Center;
                    pct.Visibility = bw > 110 ? Visibility.Visible : Visibility.Collapsed;
                }
                else
                {
                    Grid.SetColumnSpan(name, 2); Grid.SetRow(bar, 1); Grid.SetColumn(bar, 0); Grid.SetColumnSpan(bar, 2);
                    bar.Margin = new Thickness(0, 4, 0, 0);
                    name.Visibility = bw < 96 ? Visibility.Collapsed : Visibility.Visible; name.MaxWidth = double.PositiveInfinity; name.Margin = new Thickness(0);
                    pct.Visibility = bw < 150 ? Visibility.Collapsed : Visibility.Visible;   // étroit : la barre d'abord
                }
                volBox.ToolTip = name.Visibility == Visibility.Visible ? null : name.Text;
            };
            var w = new Widget { Place = b, View = volBox };
            w.Tick = () =>
            {
                try
                {
                    bool muted; double vol; bool there = true;
                    if (app == null) { muted = mixer.MasterMuted; vol = mixer.MasterVolume; }
                    else { var a = find(); there = a != null; muted = there && a.Muted; vol = there ? a.Volume : 0; if (there && !string.IsNullOrEmpty(a.Name)) name.Text = a.Name;
                        if (!iconSet && there) { var real = AppIcon(a.ExePath); if (real != null) wear(new Image { Source = real, Stretch = Stretch.Uniform }); } }
                    if (!bar.Dragging) bar.Value = vol;
                    bar.Muted = muted;
                    bar.Opacity = there ? 1 : 0.35;
                    icon.Opacity = muted ? 0.4 : 1;
                    pct.Text = !there ? "fermée" : muted ? "muet" : Pct(vol);
                }
                catch { }
            };
            w.Peak = () => { if (editing) return; if (app == null) bar.Peak = mixer.MasterPeak; else { var a = find(); bar.Peak = a == null ? 0 : a.Peak; } };
            w.Demo = () => { bar.Value = app == null ? 0.8 : 0.55; bar.Muted = false; bar.Opacity = 1; icon.Opacity = 1; pct.Text = app == null ? "80 %" : "55 %"; if (app != null && app.Length == 0) name.Text = "Discord"; };
            return w;
        }

        // ---------------------------------------------------------------- PC

        static string Rate(double bytesPerSec)
        {
            double mb = bytesPerSec * 8 / 1000000;
            return mb >= 10 ? Math.Round(mb).ToString(FrC) + " Mb/s" : mb >= 0.1 ? mb.ToString("0.0", FrC) + " Mb/s" : Math.Round(bytesPerSec * 8 / 1000).ToString(FrC) + " kb/s";
        }

        Widget BuildNetSpeed(BlockPlace b)
        {
            TextBlock v, l;
            var sp = Big(out v, out l, "reçu  ·  envoyé");
            var w = new Widget { Place = b, View = Scaled(sp, v, l, 0.3), Value = v, Caption = l };
            w.Tick = () =>
            {
                NetRate.Want();
                if (NetRate.In >= 0) v.Text = "↓ " + Rate(NetRate.In) + "   ↑ " + Rate(NetRate.Out);
            };
            w.Demo = () => v.Text = "↓ 12,4 Mb/s   ↑ 1,2 Mb/s";
            return w;
        }

        Widget BuildDisk(BlockPlace b)
        {
            string letter = (Widgets.Get(b, "d", "C") + "C").Substring(0, 1).ToUpperInvariant();
            string text = "…";
            DateTime read = DateTime.MinValue;
            bool busy = false;
            return Simple(b, "libres sur " + letter + ":", () =>
            {
                if (!busy && (DateTime.Now - read).TotalSeconds > 60)
                {
                    busy = true;   // dans une tâche : un disque fatigué peut mettre du temps à répondre
                    Task.Run(() =>
                    {
                        try { var d = new DriveInfo(letter); return d.IsReady ? (d.AvailableFreeSpace / 1073741824.0).ToString(d.AvailableFreeSpace < 10737418240L ? "0.0" : "0", FrC) + " Go" : "absent"; }
                        catch { return "—"; }
                    }).ContinueWith(t => Ui_(() => { text = t.Result; read = DateTime.Now; busy = false; }));
                }
                return text;
            }, () => "412 Go");
        }

        Widget BuildBatteries(BlockPlace b)
        {
            var list = new StackPanel();
            var dock = new DockPanel();
            var head = Ui.SectionTitle("BATTERIES"); DockPanel.SetDock(head, Dock.Top); dock.Children.Add(head);
            dock.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            var w = new Widget { Place = b, View = Shell_(dock, 12) };
            string sig = null;
            var lastRows = new List<KeyValuePair<string, string>>();
            Action<List<KeyValuePair<string, string>>> show = rows =>
            {
                lastRows = rows;
                string s = string.Join("|", rows.Select(r => r.Key + r.Value));
                if (s == sig) return;
                sig = s;
                list.Children.Clear();
                if (rows.Count == 0) list.Children.Add(new TextBlock { Text = "Rien de relevé pour l'instant : ouvre « Batteries » une fois.", Foreground = Ui.Faint, FontSize = 11.5, TextWrapping = TextWrapping.Wrap });
                foreach (var r in rows)
                {
                    var g = new Grid { Margin = new Thickness(0, 0, 0, 4) };
                    g.ColumnDefinitions.Add(new ColumnDefinition());
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var nm = Ui.Label(r.Key, 12.5, Ui.Text, FontWeights.Normal); nm.TextTrimming = TextTrimming.CharacterEllipsis;
                    g.Children.Add(nm);
                    var val = Ui.Label(r.Value, 12.5, Ui.Dim, FontWeights.SemiBold); val.Margin = new Thickness(8, 0, 0, 0);
                    Grid.SetColumn(val, 1); g.Children.Add(val);
                    list.Children.Add(g);
                }
            };
            w.Tick = () =>
            {
                var rows = new List<KeyValuePair<string, string>>();
                try
                {
                    var latest = BatteriesApp.Store.Latest;
                    if (latest != null)
                        foreach (var r in latest.ToList())
                            rows.Add(new KeyValuePair<string, string>(r.Name, r.Off ? "éteint" : r.Percent < 0 ? "—" : r.Percent + " %" + (r.Charging ? " ⚡" : "")));
                }
                catch { }
                show(rows);
            };
            w.Title = "Batteries"; w.Empty = "Ouvre « Batteries » une fois";
            w.Items = () => lastRows.Select(r =>
            {
                double pc = Number(r.Value); bool known = !double.IsNaN(pc);
                return new LookItem { Name = r.Key, Value = r.Value, Share = known ? pc / 100 : 0, Tint = !known ? Color.FromRgb(0x78, 0x82, 0x94) : pc < 20 ? Bad5 : pc < 45 ? Color.FromRgb(0xFF, 0xB8, 0x4A) : Good5 };
            }).ToList();
            w.Demo = () => show(new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("Arctis Nova 3P", "64 %"), new KeyValuePair<string, string>("Manette Xbox", "éteint"), new KeyValuePair<string, string>("Souris", "38 % ⚡") });
            return w;
        }

        // ---------------------------------------------------------------- serveurs

        Widget BuildServer(BlockPlace b)
        {
            string id = Widgets.Get(b, "srv");
            var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = Ui.Faint, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 8, 0) };
            var name = Ui.Label(Widgets.Get(b, "pn", "Serveur à choisir"), 13.5, Ui.Text, FontWeights.SemiBold);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            var info = Ui.Label("", 11.5, Ui.Dim, FontWeights.Normal);
            var players = new TextBlock { Foreground = Ui.Dim, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) };
            var note = Note();
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 7, 0, 0) };
            DateTime armed = DateTime.MinValue;
            Border stop = null;
            var start = Mini("Démarrer", () => { if (still || editing) return; ServerAct(id, "srvstart", (t, bad) => Say(note, t, bad)); }, true);
            stop = Mini("Arrêter", () =>
            {
                if (still || editing) return;
                if ((DateTime.Now - armed).TotalSeconds > 4) { armed = DateTime.Now; ((TextBlock)stop.Child).Text = "Confirmer ?"; return; }
                armed = DateTime.MinValue; ((TextBlock)stop.Child).Text = "Arrêter";
                ServerAct(id, "srvstop", (t, bad) => Say(note, t, bad));
            }, false, "Arrêt propre, en deux clics");
            buttons.Children.Add(start); buttons.Children.Add(stop);
            var headRow = new StackPanel { Orientation = Orientation.Horizontal };
            headRow.Children.Add(dot); headRow.Children.Add(name);
            var sp = new StackPanel();
            sp.Children.Add(headRow); sp.Children.Add(info); sp.Children.Add(players); sp.Children.Add(buttons); sp.Children.Add(note);
            var w = new Widget { Place = b, View = Shell_(new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 12) };
            w.Keep = new FrameworkElement[] { buttons, note }; w.Empty = id.Length == 0 ? "Roue dentée : choisis le serveur" : "Serveur introuvable";
            SrvRow last = null;
            w.Items = () => last == null ? new List<LookItem>() : new List<LookItem> { ServerItem(last) };
            Action<SrvRow> show = r =>
            {
                last = r;
                if (r == null) { info.Text = id.Length == 0 ? "Roue dentée : choisis le serveur" : "Introuvable"; dot.Fill = Ui.Faint; players.Text = ""; start.Visibility = stop.Visibility = Visibility.Collapsed; return; }
                name.Text = r.Name; info.Text = r.Info;
                dot.Fill = r.Off ? Ui.Faint : r.Busy ? Orange : Ui.Green;
                players.Text = r.Players != null && r.Players.Count > 0 ? string.Join(", ", r.Players.Select(p => p.Name)) : "";
                players.Visibility = players.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                start.Visibility = r.Off ? Visibility.Visible : Visibility.Collapsed;
                stop.Visibility = !r.Off && !r.Busy ? Visibility.Visible : Visibility.Collapsed;
                if ((DateTime.Now - armed).TotalSeconds > 4) ((TextBlock)stop.Child).Text = "Arrêter";
            };
            w.Tick = () => show(srvCache.FirstOrDefault(x => x.Id == id));
            w.Demo = () => show(new SrvRow { Id = "a", Name = "Valheim des potes", Info = ServerPlayers(3, 10) + "  ·  2,4 Go", Players = new List<ServeursApp.PlayerInfo> { new ServeursApp.PlayerInfo { Name = "Kévin" }, new ServeursApp.PlayerInfo { Name = "Léa" }, new ServeursApp.PlayerInfo { Name = "Max" } } });
            return w;
        }

        static LookItem ServerItem(SrvRow r)
        {
            return new LookItem { Name = r.Name, Value = r.Info, Sub = r.Players == null ? "" : string.Join(", ", r.Players.Select(p => p.Name)), Share = r.Off ? 0 : 1, Tint = r.Off ? Color.FromRgb(0x78, 0x82, 0x94) : r.Busy ? Color.FromRgb(0xFF, 0xB8, 0x4A) : Good5 };
        }

        Widget BuildServerList(BlockPlace b)
        {
            bool onlyOn = Widgets.Get(b, "vus") == "on", buttons = Widgets.Get(b, "btn") != "0";
            var list = new StackPanel();
            var note = Note();
            var dock = new DockPanel();
            DockPanel.SetDock(note, Dock.Bottom);
            dock.Children.Add(note);
            dock.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            var w = new Widget { Place = b, View = Shell_(dock, 10) };
            string armed = null, sig = null;
            DateTime armedWhen = DateTime.MinValue;
            var lastRows = new List<SrvRow>();
            w.Title = "Serveurs"; w.Empty = "Aucun serveur en route";
            w.Items = () => lastRows.Select(r => { var it = ServerItem(r); it.Click = () => { try { Shell.Current.BringToFront(); Shell.Current.Navigate("serveurs"); } catch { } }; return it; }).ToList();
            if (Shows.Is(b)) w.View.ToolTip = "Clic : ouvrir les Serveurs dans MyDashboard";
            Action<List<SrvRow>> show = null;
            show = rows =>
            {
                if (armed != null && (DateTime.Now - armedWhen).TotalSeconds > 4) armed = null;
                var seen = rows.Where(r => !onlyOn || !r.Off).ToList();
                lastRows = seen;
                string s = armed + "|" + (int)(w.View.ActualWidth / 30) + "|" + string.Join(";", seen.Select(r => r.Id + r.Name + r.Info));
                if (s == sig) return;      // rien de neuf : les boutons ne sont pas refaits sous la souris
                sig = s;
                list.Children.Clear();
                if (seen.Count == 0) { list.Children.Add(new TextBlock { Text = onlyOn && rows.Count > 0 ? "Aucun serveur en route" : "Aucun serveur installé", Foreground = Ui.Faint, FontSize = 12, TextWrapping = TextWrapping.Wrap }); return; }
                foreach (var row in seen)
                {
                    var r = row;
                    var line = new DockPanel { Margin = new Thickness(0, 0, 0, 7) };
                    var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = r.Off ? Ui.Faint : r.Busy ? Orange : Ui.Green, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                    line.Children.Add(dot);
                    if (buttons && !r.Busy && (still || w.View.ActualWidth > 170))
                    {
                        Action<string, bool> say = (t, bad) => Say(note, r.Name + " : " + t, bad);
                        var press = r.Off
                            ? Mini("Démarrer", () => { if (!still && !editing) ServerAct(r.Id, "srvstart", say); }, true)
                            : Mini(armed == r.Id ? "Confirmer ?" : "Arrêter", () =>
                            {
                                if (still || editing) return;
                                if (armed != r.Id || (DateTime.Now - armedWhen).TotalSeconds > 4) { armed = r.Id; armedWhen = DateTime.Now; show(srvCache); return; }
                                armed = null; ServerAct(r.Id, "srvstop", say); show(srvCache);
                            }, false, "Arrêt propre, en deux clics");
                        press.VerticalAlignment = VerticalAlignment.Center;
                        DockPanel.SetDock(press, Dock.Right);
                        line.Children.Add(press);
                    }
                    var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    var nm = Ui.Label(r.Name, 12.5, r.Off ? Ui.Dim : Ui.Text, FontWeights.SemiBold); nm.TextTrimming = TextTrimming.CharacterEllipsis;
                    var info = Ui.Label(r.Info, 11, Ui.Dim, FontWeights.Normal); info.TextTrimming = TextTrimming.CharacterEllipsis;
                    mid.Children.Add(nm); mid.Children.Add(info);
                    if (r.Players != null && r.Players.Count > 0) mid.ToolTip = string.Join(", ", r.Players.Select(p => p.Name));
                    line.Children.Add(mid);
                    list.Children.Add(line);
                }
            };
            w.Tick = () => show(srvCache);
            w.Demo = () => { sig = null; show(new List<SrvRow> {
                new SrvRow { Id = "a", Name = "Valheim des potes", Info = ServerPlayers(3, 10) + "  ·  2,4 Go" }, new SrvRow { Id = "b", Name = "Zomboid B42", Info = "Démarrage…", Busy = true }, new SrvRow { Id = "c", Name = "Factorio", Info = "Éteint", Off = true } }); };
            return w;
        }

        /// <summary>Une action sur un serveur, en fond : démarrer, arrêter, redémarrer, sauvegarder, message.</summary>
        void ServerAct(string id, string act, Action<string, bool> say, string text = null)
        {
            ServeursApp.ServerEntry e = null;
            try { e = ServeursApp.Servers.Find(id); } catch { }
            if (e == null) { say("Serveur introuvable.", true); return; }
            say(act == "srvstart" ? "Démarrage demandé…" : act == "srvstop" ? "Arrêt demandé…" : act == "srvrestart" ? "Redémarrage demandé…" : act == "srvsave" ? "Sauvegarde en cours…" : "Envoi…", false);
            Task.Run(() =>
            {
                try
                {
                    switch (act)
                    {
                        case "srvstart": return ServeursApp.Servers.Start(e);
                        case "srvstop": return ServeursApp.Servers.Stop(e);
                        case "srvsave": return ServeursApp.Maintenance.Backup(e, "regie");
                        case "srvsay": ServeursApp.Maintenance.Say(e, text ?? ""); return null;
                        case "srvrestart":
                            var err = ServeursApp.Servers.Stop(e);
                            if (!string.IsNullOrEmpty(err)) return err;
                            for (int i = 0; i < 120; i++)
                            {
                                var st = ServeursApp.Servers.Rt(e.Id).State;
                                if (st == ServeursApp.ServerState.Stopped || st == ServeursApp.ServerState.Crashed) break;
                                System.Threading.Thread.Sleep(1000);
                            }
                            return ServeursApp.Servers.Start(e);
                    }
                    return null;
                }
                catch (Exception ex) { return ex.Message; }
            }).ContinueWith(t => Ui_(() =>
            {
                srvRead = DateTime.MinValue;
                if (!string.IsNullOrEmpty(t.Result)) say(t.Result, true);
                else say(act == "srvsave" ? "Sauvegarde faite." : act == "srvsay" ? "Message envoyé." : "Fait.", false);
            }));
        }

        // ---------------------------------------------------------------- infos

        /// <summary>Ajoute une ligne à une note, comme la note rapide. Si elle est ouverte dans MyDashboard, ce qui y est tapé est d'abord enregistré. Rend le problème, ou null.</summary>
        public static string AddToNote(string id, string line)
        {
            try
            {
                var p = NotesApp.Store.Pages.FirstOrDefault(x => x.Id == id);
                if (p == null || p.IsBoard) return "Note introuvable.";
                var mod = Shell.Current == null ? null : Shell.Current.AllModules.OfType<NotesApp.NotesModule>().FirstOrDefault();
                var page = mod != null && mod.Built ? mod.View as NotesApp.NotesPage : null;
                if (page != null) page.Flush();
                NotesApp.NoteEditor.Append(p, line);
                NotesApp.Store.Save();
                if (page != null) page.Reload(p);
                return null;
            }
            catch (Exception ex) { return "Ligne pas ajoutée : " + ex.Message; }
        }

        Widget BuildNote(BlockPlace b)
        {
            string id = Widgets.Get(b, "note");
            var title = Ui.Label("Note à choisir", 13.5, Ui.Text, FontWeights.SemiBold);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            var body = new TextBlock { Foreground = Ui.Dim, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), LineHeight = 18 };
            var sp = new StackPanel();
            sp.Children.Add(title); sp.Children.Add(body);
            DateTime read = DateTime.MinValue;
            Action refresh = null;
            var scroll = new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var dock = new DockPanel();
            var add = SmallBox(double.NaN, "Ajoute cette ligne à la fin de la note");
            add.Margin = new Thickness(0, 6, 0, 0);
            var addRow = Hinted(add, "+ Ajouter une ligne, puis Entrée");
            addRow.Cursor = Cursors.IBeam;
            add.PreviewMouseLeftButtonDown += (s, e) => WantKeyboard();
            addRow.MouseLeftButtonUp += (s, e) => e.Handled = true;   // écrire n'ouvre pas la note
            add.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                string line = add.Text.Trim();
                if (still || editing || line.Length == 0) return;
                string problem = AddToNote(id, line);
                if (problem != null) { Toast(new DiscordNotification { Title = "Note", Body = problem }); return; }   // le texte reste dans le champ
                add.Text = "";
                read = DateTime.MinValue; refresh();
                scroll.ScrollToEnd();
            };
            DockPanel.SetDock(addRow, Dock.Bottom);
            bool canAdd = id.Length > 0 && Widgets.Get(b, "ajout") != "0";
            if (canAdd) dock.Children.Add(addRow);
            dock.Children.Add(scroll);
            var view = Shell_(dock, 12);
            view.SizeChanged += (s, e) => addRow.Visibility = view.ActualHeight >= 110 ? Visibility.Visible : Visibility.Collapsed;
            view.Cursor = Cursors.Hand; view.ToolTip = "Clic : ouvrir la note dans MyDashboard";
            view.MouseLeftButtonUp += (s, e) =>
            {
                if (still || editing) return;
                try
                {
                    var p = NotesApp.Store.Pages.FirstOrDefault(x => x.Id == id);
                    if (p == null) return;
                    Shell.Current.BringToFront(); Shell.Current.Navigate("notes");
                    var m = Shell.Current.VisibleModules.OfType<NotesApp.NotesModule>().FirstOrDefault();
                    if (m != null) m.OpenPage(p);
                }
                catch { }
            };
            var w = new Widget { Place = b, View = view };
            w.Tick = refresh = () =>
            {
                if ((DateTime.Now - read).TotalSeconds < 10) return;
                read = DateTime.Now;
                try
                {
                    var p = id.Length == 0 ? null : NotesApp.Store.Pages.FirstOrDefault(x => x.Id == id);
                    title.Text = p == null ? (id.Length == 0 ? "Roue dentée : choisis la note" : "Note introuvable") : string.IsNullOrEmpty(p.Title) ? "Sans titre" : p.Title;
                    body.Text = p == null ? "" : p.Preview ?? "";
                }
                catch { }
            };
            w.Demo = () => { title.Text = "Courses"; body.Text = "Pâtes, sauce tomate, fromage râpé\nPiles pour la manette\nRappeler le garage avant samedi"; };
            return w;
        }

        Widget BuildVeille(BlockPlace b)
        {
            var list = new StackPanel();
            var dock = new DockPanel();
            var head = Ui.SectionTitle("VEILLE DE SITES"); DockPanel.SetDock(head, Dock.Top); dock.Children.Add(head);
            dock.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            var view = Shell_(dock, 12);
            view.Cursor = Cursors.Hand; view.ToolTip = "Clic : ouvrir la Veille de sites";
            view.MouseLeftButtonUp += (s, e) => { if (still || editing) return; try { Shell.Current.BringToFront(); Shell.Current.Navigate("veille"); } catch { } };
            var w = new Widget { Place = b, View = view };
            string sig = null;
            var lastRows = new List<string[]>();
            w.Title = "Veille de sites"; w.Empty = "Aucune page surveillée";
            w.Items = () => lastRows.Select(r => new LookItem { Name = r[0], Value = r[1], Sub = r[2], Alert = r[3] == "1", Tint = r[3] == "1" ? Color.FromRgb(0xFF, 0xB8, 0x4A) : (Color?)null }).ToList();
            Action<List<string[]>> show = rows =>
            {
                lastRows = rows;
                string s = string.Join("|", rows.Select(r => string.Join("~", r)));
                if (s == sig) return;
                sig = s;
                list.Children.Clear();
                if (rows.Count == 0) list.Children.Add(new TextBlock { Text = "Aucune page surveillée.", Foreground = Ui.Faint, FontSize = 11.5 });
                foreach (var r in rows)
                {
                    var box = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
                    var nm = Ui.Label(r[0], 12.5, r[3] == "1" ? Orange : Ui.Text, FontWeights.SemiBold); nm.TextTrimming = TextTrimming.CharacterEllipsis;
                    box.Children.Add(nm);
                    var sub = Ui.Label(r[1] + (r[2].Length > 0 ? "  ·  " + r[2] : ""), 11.5, Ui.Dim, FontWeights.Normal); sub.TextTrimming = TextTrimming.CharacterEllipsis;
                    box.Children.Add(sub);
                    list.Children.Add(box);
                }
            };
            DateTime read = DateTime.MinValue;
            w.Tick = () =>
            {
                if ((DateTime.Now - read).TotalSeconds < 20) return;
                read = DateTime.Now;
                var rows = new List<string[]>();
                try
                {
                    foreach (var x in VeilleApp.Watcher.All.ToList().OrderByDescending(z => z.LastChange).Take(6))
                        rows.Add(new[] { x.Name ?? "", x.Value ?? "", x.LastChange > DateTime.MinValue.AddYears(1) ? "changé le " + x.LastChange.ToString("d MMM à HH:mm", FrC) : "", x.Unseen ? "1" : "0" });
                }
                catch { }
                show(rows);
            };
            w.Demo = () => show(new List<string[]> { new[] { "Carte graphique", "489 €", "changé le 12 déc. à 18:02", "1" }, new[] { "Billets concert", "absent", "", "0" }, new[] { "Patch notes Rust", "42 lignes", "changé le 5 déc. à 20:00", "0" } });
            return w;
        }

        static string WeatherText(int code)
        {
            if (code == 0) return "Ciel dégagé";
            if (code <= 2) return "Peu nuageux";
            if (code == 3) return "Couvert";
            if (code == 45 || code == 48) return "Brouillard";
            if (code >= 51 && code <= 57) return "Bruine";
            if (code >= 61 && code <= 67) return "Pluie";
            if (code >= 71 && code <= 77) return "Neige";
            if (code >= 80 && code <= 82) return "Averses";
            if (code == 85 || code == 86) return "Averses de neige";
            if (code >= 95) return "Orage";
            return "";
        }

        /// <summary>Où est cette ville (open-meteo.com, sans compte) : seul son nom est envoyé. Faux si elle est inconnue.</summary>
        static bool FindTown(string city, out string lat, out string lon, out string name)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            lat = lon = null; name = city;
            using (var wc = new WebClient { Encoding = System.Text.Encoding.UTF8 })
            {
                var geo = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(wc.DownloadString("https://geocoding-api.open-meteo.com/v1/search?count=1&language=fr&name=" + Uri.EscapeDataString(city)));
                object res;
                if (!geo.TryGetValue("results", out res) || !(res is System.Collections.ArrayList) || ((System.Collections.ArrayList)res).Count == 0) return false;
                var place = (Dictionary<string, object>)((System.Collections.ArrayList)res)[0];
                lat = Convert.ToDouble(place["latitude"], CultureInfo.InvariantCulture).ToString("0.###", CultureInfo.InvariantCulture);
                lon = Convert.ToDouble(place["longitude"], CultureInfo.InvariantCulture).ToString("0.###", CultureInfo.InvariantCulture);
                name = Convert.ToString(place["name"]);
                return true;
            }
        }

        /// <summary>Météo d'une ville par open-meteo.com (sans compte) : seul le nom de la ville est envoyé.</summary>
        static Forecast FetchWeather(string city)
        {
            string lat, lon, name;
            if (!FindTown(city, out lat, out lon, out name)) return new Forecast { Now = "?", Sky = "Ville introuvable", City = city };
            using (var wc = new WebClient { Encoding = System.Text.Encoding.UTF8 })
                return ParseForecast(wc.DownloadString("https://api.open-meteo.com/v1/forecast?timezone=auto&current=temperature_2m,weather_code&daily=weather_code,temperature_2m_max,temperature_2m_min&forecast_days=5&latitude=" + lat + "&longitude=" + lon), name);
        }

        public class WeatherDay { public DateTime Day; public int Code, Min, Max; }
        public class Forecast { public string Now = "", Sky = "", City = ""; public int Code = -1; public List<WeatherDay> Days = new List<WeatherDay>(); }

        /// <summary>La réponse d'open-meteo : le temps du moment et jusqu'à cinq jours. Un jour incomplet arrête la liste.</summary>
        public static Forecast ParseForecast(string json, string city)
        {
            var fc = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
            var cur = (Dictionary<string, object>)fc["current"];
            var day = (Dictionary<string, object>)fc["daily"];
            Func<string, System.Collections.ArrayList> col = k => { object x; return day.TryGetValue(k, out x) ? x as System.Collections.ArrayList ?? new System.Collections.ArrayList() : new System.Collections.ArrayList(); };
            var f = new Forecast { City = city, Code = Convert.ToInt32(cur["weather_code"], CultureInfo.InvariantCulture), Now = Math.Round(Convert.ToDouble(cur["temperature_2m"], CultureInfo.InvariantCulture)) + " °C" };
            var dates = col("time"); var codes = col("weather_code"); var maxs = col("temperature_2m_max"); var mins = col("temperature_2m_min");
            for (int i = 0; i < dates.Count && i < codes.Count && i < maxs.Count && i < mins.Count; i++)
            {
                DateTime d;
                if (codes[i] == null || maxs[i] == null || mins[i] == null || !DateTime.TryParseExact(Convert.ToString(dates[i]), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) break;
                f.Days.Add(new WeatherDay { Day = d, Code = Convert.ToInt32(codes[i], CultureInfo.InvariantCulture), Max = (int)Math.Round(Convert.ToDouble(maxs[i], CultureInfo.InvariantCulture)), Min = (int)Math.Round(Convert.ToDouble(mins[i], CultureInfo.InvariantCulture)) });
            }
            f.Sky = WeatherText(f.Code) + (f.Days.Count > 0 ? "  ·  " + f.Days[0].Min + " / " + f.Days[0].Max + " °C" : "");
            return f;
        }

        static string WeatherSign(int code)
        {
            if (code == 0) return "\u2600";
            if (code >= 0 && code <= 2) return "\u26C5";
            if (code == 3) return "\u2601";
            if (code == 45 || code == 48) return "\U0001F32B";
            if (code >= 95) return "\u26C8";
            if ((code >= 71 && code <= 77) || code == 85 || code == 86) return "\u2744";
            return code > 50 ? "\U0001F327" : "";
        }

        Widget BuildMeteo(BlockPlace b)
        {
            string city = Widgets.Get(b, "ville").Trim();
            int days; int.TryParse(Widgets.Get(b, "jours"), out days);
            TextBlock v, l;
            var sp = Big(out v, out l, " ");
            var where = Ui.Label(city.Length > 0 ? city : "Météo", 10.5, Ui.Faint, FontWeights.Normal);
            where.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(where);
            var next = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(0, 8, 0, 0) };
            FrameworkElement view;
            if (days > 1)
            {
                v.FontSize = 24; l.FontSize = 11.5;
                sp.Children.Add(next);
                view = Shell_(Fit(sp, 2.6), 8);
            }
            else view = Scaled(sp, v, l, 0.34);
            Forecast seen = null;
            Face skyFace = null;
            if (Allure(b).Length > 0) { skyFace = new Face((dc, aw, ah, f0) => DrawWeather(dc, aw, ah, b, seen, l.Text)); view = skyFace; }
            Action<Forecast> show = f =>
            {
                seen = f;
                if (skyFace != null) skyFace.InvalidateVisual();
                v.Text = f.Now; l.Text = f.Sky; where.Text = f.City;
                next.Children.Clear();
                if (days < 2) return;
                foreach (var d in f.Days.Take(days))
                {
                    var one = new StackPanel { Margin = new Thickness(7, 0, 7, 0), ToolTip = WeatherText(d.Code) };
                    var name = Ui.Label(d.Day.Date == DateTime.Today ? "auj." : d.Day.ToString("ddd", FrC), 10.5, Ui.Dim, FontWeights.SemiBold); name.HorizontalAlignment = HorizontalAlignment.Center;
                    var sign = new TextBlock { Text = WeatherSign(d.Code), FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 17, Foreground = Ui.Text, HorizontalAlignment = HorizontalAlignment.Center };
                    var temp = Ui.Label(d.Max + "°", 12, Ui.Text, FontWeights.SemiBold); temp.HorizontalAlignment = HorizontalAlignment.Center;
                    var low = Ui.Label(d.Min + "°", 10.5, Ui.Faint, FontWeights.Normal); low.HorizontalAlignment = HorizontalAlignment.Center;
                    one.Children.Add(name); one.Children.Add(sign); one.Children.Add(temp); one.Children.Add(low);
                    next.Children.Add(one);
                }
            };
            var w = new Widget { Place = b, View = view };
            DateTime read = DateTime.MinValue;
            bool busy = false;
            w.Tick = () =>
            {
                if (city.Length == 0) { v.Text = "—"; l.Text = "Roue dentée : choisis la ville"; if (skyFace != null) skyFace.InvalidateVisual(); return; }
                if (busy || (DateTime.Now - read).TotalMinutes < 30) return;
                busy = true;
                Task.Run(() => { try { return FetchWeather(city); } catch { return null; } }).ContinueWith(t => Ui_(() =>
                {
                    busy = false; read = DateTime.Now;
                    if (t.Result == null) { if (v.Text == "—") { l.Text = "Météo injoignable"; if (skyFace != null) skyFace.InvalidateVisual(); } read = DateTime.Now.AddMinutes(-25); return; }
                    show(t.Result);
                }));
            };
            w.Demo = () =>
            {
                var f = new Forecast { Now = "7 °C", Sky = "Peu nuageux  ·  3 / 9 °C", City = city.Length == 0 ? "Lyon" : city };
                int[] sky = { 2, 61, 0, 3, 71 };
                for (int i = 0; i < sky.Length; i++) f.Days.Add(new WeatherDay { Day = DateTime.Today.AddDays(i), Code = sky[i], Min = 3 - i, Max = 9 - i });
                show(f);
            };
            return w;
        }

        Widget BuildPoste(BlockPlace b)
        {
            TextBlock v, l;
            var sp = Big(out v, out l, " ");
            var w = new Widget { Place = b, View = Scaled(sp, v, l, 0.38), Value = v, Caption = l };
            w.Tick = () =>
            {
                if (WidgetTime.ShiftRef(b) == null && !still) { WidgetTime.Rebase(b, DateTime.Today); SaveWidgets(); }   // posé sans passer par les réglages
                int shift; int.TryParse(Widgets.Get(b, "cette", "0"), out shift);
                DateTime refDay = WidgetTime.ShiftRef(b) ?? DateTime.Today;
                bool rev = Widgets.Get(b, "sens") == "1";
                v.Text = WidgetTime.Shift(shift, refDay, rev, DateTime.Today);
                l.Text = "Ensuite : " + WidgetTime.Shift(shift, refDay, rev, DateTime.Today.AddDays(7)).ToLower();
            };
            return w;
        }

        Widget BuildText(BlockPlace b)
        {
            string t = Widgets.Get(b, "nom");
            var tb = FreeText(b, t.Length > 0 ? t : "Texte libre");
            if (t.Length == 0) tb.Foreground = Ui.Faint;
            return new Widget { Place = b, View = Shell_(Fit(tb, TextScale(b))) };
        }

        /// <summary>L'image elle-même est dessinée par LookPlate (forme, cadre, opacité).</summary>
        Widget BuildImage(BlockPlace b)
        {
            string path = Widgets.Get(b, "img");
            return new Widget { Place = b, View = Shell_(Look.Picture(path) != null ? null : Hint(path.Length == 0 ? "Roue dentée : choisis une image" : "Image introuvable"), 0) };
        }
    }
}
