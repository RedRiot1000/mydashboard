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
        class Widget { public BlockPlace Place; public FrameworkElement View; public Action Tick, Demo; }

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
            if (still || widgets.Count == 0) return;
            bool needSrv = AllWidgets().Any(w => Blocks.KindOf(w.Place.Id) == Widgets.Serveur || Widgets.Get(w.Place, "a").StartsWith("srv"));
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
            var w = new Widget { Place = b, View = Scaled(sp, v, l) };
            w.Tick = () => { v.Text = text() ?? "—"; v.Foreground = color != null ? color() : Ui.Text; };
            if (demo != null) w.Demo = () => { v.Text = demo(); v.Foreground = Ui.Text; };
            return w;
        }

        static Border Mini(string text, Action click, bool accent, string tip = null)
        {
            var t = Ui.Label(text, 11.5, accent ? Brushes.White : Ui.Text, FontWeights.SemiBold);
            t.Margin = new Thickness(8, 4, 8, 4);
            var bt = Ui.Button(t, click, accent ? Ui.Accent : Ui.Hover, accent ? (Brush)new SolidColorBrush(Ui.Rgb(0x83, 0x88, 0xFF)) : Ui.Track, 7);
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
            try { if (still && w.Demo != null) w.Demo(); else if (w.Tick != null) w.Tick(); } catch { }
            return w;
        }

        Widget BuildWidgetCore(BlockPlace b)
        {
            switch (Blocks.KindOf(b.Id))
            {
                case Widgets.Act: return BuildAct(b);
                case Widgets.Groupe: return BuildGroup(b);
                case Widgets.Heure:
                    return Simple(b, null, () => DateTime.Now.ToString(Widgets.Get(b, "sec") == "1" ? "HH:mm:ss" : "HH:mm"));
                case Widgets.Date:
                    return Simple(b, null, () => DateText(DateTime.Now));
                case Widgets.Chrono: return BuildChrono(b);
                case Widgets.Rebours: return BuildRebours(b);
                case Widgets.Alarme: return BuildAlarme(b);
                case Widgets.Minuteurs: return BuildTimerList(b);
                case Widgets.TempsJeu: return BuildPlayTime(b);
                case Widgets.Jeu: return BuildGameName(b);
                case Widgets.Mesure: return BuildMeasure(b);
                case Widgets.Courbe: return BuildCurve(b);
                case Widgets.VolGen: return BuildVolume(b, null);
                case Widgets.VolApp: return BuildVolume(b, Widgets.Get(b, "app"));
                case Widgets.Debit: return BuildNetSpeed(b);
                case Widgets.Disque: return BuildDisk(b);
                case Widgets.Batteries: return BuildBatteries(b);
                case Widgets.Temoin:
                    return Simple(b, "Témoin de blocage", () => { try { return PcAJourApp.Witness.On ? "Allumé" : "Éteint"; } catch { return "—"; } }, () => "Allumé");
                case Widgets.Serveur: return BuildServer(b);
                case Widgets.Note: return BuildNote(b);
                case Widgets.Veille: return BuildVeille(b);
                case Widgets.Meteo: return BuildMeteo(b);
                case Widgets.Poste: return BuildPoste(b);
                case Widgets.Texte: return BuildText(b);
                case Widgets.Image: return BuildImage(b);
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
                case Widgets.Serveur: return Widgets.Get(b, "srv").Length == 0;
                case Widgets.Note: return Widgets.Get(b, "note").Length == 0;
                case Widgets.Meteo: return Widgets.Get(b, "ville").Length == 0;
                case Widgets.Rebours: return Widgets.Get(b, "date").Length == 0;
                case Widgets.Alarme: return Widgets.Get(b, "h").Length == 0;
                case Widgets.Texte: return Widgets.Get(b, "nom").Length == 0;
                case Widgets.Image: return Widgets.Get(b, "img").Length == 0;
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
            go = Mini("Départ", () => { if (still || editing) return; Stopwatches.Toggle(b, DateTime.Now); SaveLayout(); paint(); }, true);
            row.Children.Add(go);
            row.Children.Add(Mini("Tour", () => { if (still || editing || !Stopwatches.Running(b)) return; Stopwatches.Lap(b, DateTime.Now); SaveLayout(); paint(); }, false, "Note le temps du tour"));
            row.Children.Add(Mini("Zéro", () => { if (still || editing) return; Stopwatches.Reset(b); SaveLayout(); paint(); }, false, "Remet à zéro"));
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(top); sp.Children.Add(row); sp.Children.Add(laps);
            var w = new Widget { Place = b, View = Shell_(Fit(sp, 2.5)) };
            w.Tick = paint;
            return w;
        }

        /// <summary>Les chronos en marche avancent dix fois par seconde.</summary>
        void TickChronos()
        {
            if (still || editing) return;
            foreach (var w in AllWidgets()) if (Blocks.KindOf(w.Place.Id) == Widgets.Chrono && Stopwatches.Running(w.Place)) { try { w.Tick(); } catch { } }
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
            var w = new Widget { Place = b, View = view };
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
                SaveLayout(); paint();
            };
            w.Tick = () =>
            {
                paint();
                int min = WidgetTime.ParseClock(Widgets.Get(b, "h"));
                if (Widgets.Get(b, "on") == "0" || !WidgetTime.AlarmDue(min, DateTime.Now, Widgets.Get(b, "jour"))) return;
                b.Opt["jour"] = DateTime.Now.ToString("yyyy-MM-dd");
                SaveLayout();
                PlayRing();
                string nm = Widgets.Get(b, "nom");
                Toast(new DiscordNotification { Title = nm.Length > 0 ? nm : "Alarme", Body = "Il est " + DateTime.Now.ToString("HH:mm") + "." });
            };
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
            var w = new Widget { Place = b, View = Shell_(dock, 12) };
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
            var w = new Widget { Place = b, View = Scaled(sp, v, l, 0.36) };
            w.Tick = () =>
            {
                var g = liveGame;
                v.Text = g == null ? "Aucune partie" : g.Game ?? "Jeu";
                l.Text = g == null ? "Lance un jeu : il est repéré tout seul" : "Depuis " + Countdown.Span(DateTime.Now - g.Started) + "  ·  " + (g.Lags == 0 ? "aucun lag" : g.Lags == 1 ? "1 lag" : g.Lags + " lags");
            };
            w.Demo = () => { v.Text = "Rust"; l.Text = "Depuis 1 h 12  ·  2 lags"; };
            return w;
        }

        Widget BuildMeasure(BlockPlace b)
        {
            string m = Widgets.Get(b, "m", "ping");
            TextBlock v, l;
            var sp = Big(out v, out l, Widgets.MeasureShort(m));
            var w = new Widget { Place = b, View = Scaled(sp, v, l) };
            w.View.ToolTip = Widgets.MeasureLabel(m) + " (pendant une partie suivie)";
            w.Tick = () =>
            {
                var g = liveGame;
                var s = g != null ? g.Last : null;
                string text = "—"; int level = 0;
                if (m == "cpuc")
                {
                    double c = liveCpuTemp;
                    if (g == null) { try { var sn = MonPcApp.Sensors.Latest(); c = sn != null ? sn.CpuTemp : -1; } catch { c = -1; } }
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
                v.Text = text;
                v.Foreground = level >= 2 ? Ui.Red : level == 1 ? Orange : text == "—" ? Ui.Faint : Ui.Text;
            };
            w.Demo = () =>
            {
                v.Foreground = Ui.Text;
                switch (m)
                {
                    case "ping": v.Text = "34 ms"; break; case "box": v.Text = "2 ms"; break; case "gpu": v.Text = "91 %"; break; case "gpuc": v.Text = "71 °C"; break;
                    case "cpuc": v.Text = "83 °C"; v.Foreground = Orange; break; case "ram": v.Text = "6,2 Go"; break; case "vram": v.Text = "78 %"; break; default: v.Text = "46 %"; break;
                }
            };
            return w;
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
            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 0) };
            var name = Ui.Label(app == null ? "Général" : app.Length == 0 ? "Appli à choisir" : app, 12.5, Ui.Text, FontWeights.SemiBold);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            var bar = new VolumeBar { Margin = new Thickness(0, 4, 0, 0) };
            mid.Children.Add(name); mid.Children.Add(bar);
            Grid.SetColumn(mid, 1); g.Children.Add(mid);
            var pct = Ui.Label("", 12, Ui.Dim, FontWeights.SemiBold);
            pct.VerticalAlignment = VerticalAlignment.Center; pct.MinWidth = 38; pct.TextAlignment = TextAlignment.Right;
            Grid.SetColumn(pct, 2); g.Children.Add(pct);
            Func<AppAudio> find = () => { AppRow r; return app != null && app.Length > 0 && apps.TryGetValue(app, out r) ? r.Data : null; };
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
            var w = new Widget { Place = b, View = Shell_(g, 12) };
            w.Tick = () =>
            {
                try
                {
                    bool muted; double vol; bool there = true;
                    if (app == null) { muted = mixer.MasterMuted; vol = mixer.MasterVolume; }
                    else { var a = find(); there = a != null; muted = there && a.Muted; vol = there ? a.Volume : 0; if (there && !string.IsNullOrEmpty(a.Name)) name.Text = a.Name; }
                    if (!bar.Dragging) bar.Value = vol;
                    bar.Muted = muted;
                    bar.Opacity = there ? 1 : 0.35;
                    icon.Opacity = muted ? 0.4 : 1;
                    pct.Text = !there ? "fermée" : muted ? "muet" : Pct(vol);
                }
                catch { }
            };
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
            long lastIn = -1, lastOut = -1;
            DateTime at = DateTime.MinValue;
            TextBlock v, l;
            var sp = Big(out v, out l, "reçu  ·  envoyé");
            var w = new Widget { Place = b, View = Scaled(sp, v, l, 0.3) };
            w.Tick = () =>
            {
                long i = 0, o = 0;
                try
                {
                    foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                    {
                        if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback || n.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                        var st = n.GetIPv4Statistics();
                        i += st.BytesReceived; o += st.BytesSent;
                    }
                }
                catch { return; }
                var now = DateTime.Now;
                double secs = (now - at).TotalSeconds;
                if (lastIn >= 0 && secs > 0.2 && i >= lastIn && o >= lastOut) v.Text = "↓ " + Rate((i - lastIn) / secs) + "   ↑ " + Rate((o - lastOut) / secs);
                lastIn = i; lastOut = o; at = now;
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
            Action<List<KeyValuePair<string, string>>> show = rows =>
            {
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
            Action<SrvRow> show = r =>
            {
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

        Widget BuildNote(BlockPlace b)
        {
            string id = Widgets.Get(b, "note");
            var title = Ui.Label("Note à choisir", 13.5, Ui.Text, FontWeights.SemiBold);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            var body = new TextBlock { Foreground = Ui.Dim, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), LineHeight = 18 };
            var sp = new StackPanel();
            sp.Children.Add(title); sp.Children.Add(body);
            var view = Shell_(new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 12);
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
            DateTime read = DateTime.MinValue;
            w.Tick = () =>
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
            Action<List<string[]>> show = rows =>
            {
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

        /// <summary>Météo d'une ville par open-meteo.com (sans compte) : seul le nom de la ville est envoyé.</summary>
        static string[] FetchWeather(string city)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var ser = new JavaScriptSerializer();
            using (var wc = new WebClient { Encoding = System.Text.Encoding.UTF8 })
            {
                var geo = ser.Deserialize<Dictionary<string, object>>(wc.DownloadString("https://geocoding-api.open-meteo.com/v1/search?count=1&language=fr&name=" + Uri.EscapeDataString(city)));
                object res;
                if (!geo.TryGetValue("results", out res) || !(res is System.Collections.ArrayList) || ((System.Collections.ArrayList)res).Count == 0) return new[] { "?", "Ville introuvable", city };
                var place = (Dictionary<string, object>)((System.Collections.ArrayList)res)[0];
                string lat = Convert.ToDouble(place["latitude"], CultureInfo.InvariantCulture).ToString("0.###", CultureInfo.InvariantCulture);
                string lon = Convert.ToDouble(place["longitude"], CultureInfo.InvariantCulture).ToString("0.###", CultureInfo.InvariantCulture);
                var fc = ser.Deserialize<Dictionary<string, object>>(wc.DownloadString("https://api.open-meteo.com/v1/forecast?timezone=auto&current=temperature_2m,weather_code&daily=temperature_2m_max,temperature_2m_min&forecast_days=1&latitude=" + lat + "&longitude=" + lon));
                var cur = (Dictionary<string, object>)fc["current"];
                var day = (Dictionary<string, object>)fc["daily"];
                double t = Convert.ToDouble(cur["temperature_2m"], CultureInfo.InvariantCulture);
                int code = Convert.ToInt32(cur["weather_code"], CultureInfo.InvariantCulture);
                double max = Convert.ToDouble(((System.Collections.ArrayList)day["temperature_2m_max"])[0], CultureInfo.InvariantCulture);
                double min = Convert.ToDouble(((System.Collections.ArrayList)day["temperature_2m_min"])[0], CultureInfo.InvariantCulture);
                return new[] { Math.Round(t) + " °C", WeatherText(code) + "  ·  " + Math.Round(min) + " / " + Math.Round(max) + " °C", Convert.ToString(place["name"]) };
            }
        }

        Widget BuildMeteo(BlockPlace b)
        {
            string city = Widgets.Get(b, "ville").Trim();
            TextBlock v, l;
            var sp = Big(out v, out l, " ");
            var where = Ui.Label(city.Length > 0 ? city : "Météo", 10.5, Ui.Faint, FontWeights.Normal);
            where.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(where);
            var w = new Widget { Place = b, View = Scaled(sp, v, l, 0.34) };
            DateTime read = DateTime.MinValue;
            bool busy = false;
            w.Tick = () =>
            {
                if (city.Length == 0) { v.Text = "—"; l.Text = "Roue dentée : choisis la ville"; return; }
                if (busy || (DateTime.Now - read).TotalMinutes < 30) return;
                busy = true;
                Task.Run(() => { try { return FetchWeather(city); } catch { return null; } }).ContinueWith(t => Ui_(() =>
                {
                    busy = false; read = DateTime.Now;
                    if (t.Result == null) { if (v.Text == "—") l.Text = "Météo injoignable"; read = DateTime.Now.AddMinutes(-25); return; }
                    v.Text = t.Result[0]; l.Text = t.Result[1]; where.Text = t.Result[2];
                }));
            };
            w.Demo = () => { v.Text = "7 °C"; l.Text = "Peu nuageux  ·  3 / 9 °C"; if (city.Length == 0) where.Text = "Lille"; };
            return w;
        }

        Widget BuildPoste(BlockPlace b)
        {
            TextBlock v, l;
            var sp = Big(out v, out l, " ");
            var w = new Widget { Place = b, View = Scaled(sp, v, l, 0.38) };
            w.Tick = () =>
            {
                int shift; int.TryParse(Widgets.Get(b, "cette", "0"), out shift);
                DateTime refDay;
                if (!DateTime.TryParseExact(Widgets.Get(b, "ref"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out refDay)) refDay = DateTime.Today;
                bool rev = Widgets.Get(b, "sens") == "1";
                v.Text = WidgetTime.Shift(shift, refDay, rev, DateTime.Today);
                l.Text = "Ensuite : " + WidgetTime.Shift(shift, refDay, rev, DateTime.Today.AddDays(7)).ToLower();
            };
            return w;
        }

        Widget BuildText(BlockPlace b)
        {
            string t = Widgets.Get(b, "nom");
            string size = Widgets.Get(b, "taille");
            var tb = new TextBlock
            {
                Text = t.Length > 0 ? t : "Texte libre", Foreground = t.Length > 0 ? Ui.Text : Ui.Faint, FontSize = 14, FontWeight = FontWeights.SemiBold,
                TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 320
            };
            return new Widget { Place = b, View = Shell_(Fit(tb, size == "g" ? 6 : size == "p" ? 1.2 : 2.5)) };
        }

        Widget BuildImage(BlockPlace b)
        {
            string path = Widgets.Get(b, "img");
            var view = Shell_(Hint(path.Length == 0 ? "Roue dentée : choisis une image" : "Image introuvable"), 0);
            try
            {
                if (path.Length > 0 && File.Exists(path) && new FileInfo(path).Length < 40 * 1024 * 1024)
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;   // le fichier n'est pas gardé ouvert
                    bmp.DecodePixelWidth = 900;
                    bmp.UriSource = new Uri(path);
                    bmp.EndInit();
                    bmp.Freeze();
                    view.Background = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
                    view.Child = null;
                }
            }
            catch { }
            return new Widget { Place = b, View = view };
        }
    }
}
