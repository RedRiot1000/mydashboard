using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using MyDashboard.RustDiagApp;

namespace MyDashboard.PcAJourApp
{
    /// <summary>Courbes du ping (box et Internet) sur les deux dernières minutes, pertes en rouge.</summary>
    public class PingChart : FrameworkElement
    {
        public List<PingResult> Data = new List<PingResult>();
        public DateTime Now = DateTime.Now;
        public const double Span = 120;
        public static readonly Color BoxColor = Modules.C("#34D399"), NetColor = Modules.C("#38BDF8"), LossColor = Modules.C("#F87171");

        static FormattedText Label(string s, Brush b)
        {
#pragma warning disable 618
            return new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 10.5, b);
#pragma warning restore 618
        }

        protected override void OnRender(DrawingContext dc)
        {
            double l = 44, r = 6, t = 6, b = 18, w = ActualWidth - l - r, h = ActualHeight - t - b;
            if (w <= 0 || h <= 0) return;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            var faint = Ui.Res("FaintText");
            var ok = Data.Where(d => !d.Lost).ToList();
            double top = Math.Max(20, ok.Count == 0 ? 20 : Math.Min(400, ok.Max(d => d.Ms) * 1.25));
            top = top <= 20 ? 20 : top <= 50 ? 50 : top <= 100 ? 100 : top <= 200 ? 200 : 400;
            var grid = new Pen(new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)), 1);
            foreach (var v in new[] { 0, top / 2, top })
            {
                double y = t + h - v / top * h;
                dc.DrawLine(grid, new Point(l, y), new Point(l + w, y));
                dc.DrawText(Label(v.ToString("0") + " ms", faint), new Point(0, y - 7));
            }
            var first = Now.AddSeconds(-Span);
            Func<DateTime, double> X = d => l + Math.Max(0, (d - first).TotalSeconds) / Span * w;
            var loss = new SolidColorBrush(Color.FromArgb(0x99, LossColor.R, LossColor.G, LossColor.B));
            foreach (var d in Data.Where(x => x.Lost && x.Time >= first))
                dc.DrawRectangle(loss, null, new Rect(X(d.Time) - 1.5, d.Box ? t + h / 2 : t, 3, h / 2));
            foreach (var box in new[] { false, true })
            {
                var pts = Data.Where(d => d.Box == box && d.Time >= first).OrderBy(d => d.Time).ToList();
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    bool start = true;
                    foreach (var d in pts)
                    {
                        if (d.Lost) { start = true; continue; }
                        var p = new Point(X(d.Time), t + h - Math.Min(top, d.Ms) / top * h);
                        if (start) { c.BeginFigure(p, false, false); start = false; }
                        else c.LineTo(p, true, false);
                    }
                }
                g.Freeze();
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(box ? BoxColor : NetColor), 1.6) { LineJoin = PenLineJoin.Round }, g);
            }
            dc.DrawText(Label("il y a 2 min", faint), new Point(l, t + h + 3));
            var nowL = Label("maintenant", faint);
            dc.DrawText(nowL, new Point(l + w - nowL.Width, t + h + 3));
        }
    }

    /// <summary>L'écran « Réseau » de PC à Jour : carte, test box / Internet / DNS, débit, ping en direct, conseils.</summary>
    public class NetworkView : Grid
    {
        readonly bool demo;
        readonly TextBlock bigText, subText, progText;
        readonly Border barFill = new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        readonly Grid barHost = new Grid { Height = 4, Margin = new Thickness(0, 12, 0, 0) };
        readonly Button testBtn, speedBtn, watchBtn;
        readonly TextBlock watchText, watchStats, watchGlyph;
        readonly Tile tBox, tNet, tDns, tSpeed;
        readonly StackPanel adviceHost = new StackPanel();
        readonly PingChart chart = new PingChart { Height = 170, Margin = new Thickness(0, 12, 0, 0) };
        NetResult result;
        NetLink link;
        bool loaded, testing, speeding;
        volatile bool cancel;
        NetWatch watch;
        DateTime watchStart;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };

        public bool Busy { get { return false; } }

        class Tile
        {
            public TextBlock Value, Sub;
            public Border Root;
            public Tile(string glyph, string label)
            {
                var p = new StackPanel();
                var h = new StackPanel { Orientation = Orientation.Horizontal };
                var ic = Ui.Icon(glyph, 12, "FaintText"); ic.Margin = new Thickness(0, 1, 7, 0);
                h.Children.Add(ic);
                h.Children.Add(Ui.Text(label, 12, FontWeights.Normal, "FaintText", new Thickness(0)));
                p.Children.Add(h);
                Value = Ui.Text("—", 22, FontWeights.Bold, "Text", new Thickness(0, 6, 0, 0));
                Sub = Ui.Text("", 11.5, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0));
                Sub.TextTrimming = TextTrimming.CharacterEllipsis;
                p.Children.Add(Value); p.Children.Add(Sub);
                Root = Ui.Card(p, new Thickness(16, 12, 16, 12));
                Root.Margin = new Thickness(0, 0, 8, 0);
            }
            public void Set(string v, string s, Color? c = null)
            {
                Value.Text = v; Sub.Text = s;
                if (c.HasValue) Value.Foreground = new SolidColorBrush(c.Value); else Value.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            }
        }

        public NetworkView(bool demo)
        {
            this.demo = demo;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());

            // ---------- résumé
            var sum = new StackPanel();
            var top = new DockPanel();
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(btns, Dock.Right);
            speedBtn = Ui.Button("Ghost", Ui.IconLabel("", "Mesurer le débit"), MeasureSpeed);
            speedBtn.ToolTip = "Télécharge puis envoie environ 35 Mo avec le service de test de Cloudflare (rien n'est gardé). Une quinzaine de secondes.";
            speedBtn.Margin = new Thickness(0, 0, 10, 0);
            btns.Children.Add(speedBtn);
            testBtn = Ui.Button("Primary", Ui.IconLabel("", "Tester"), RunTest);
            testBtn.ToolTip = "20 pings vers la box et vers Internet, puis le DNS : environ 10 secondes.";
            btns.Children.Add(testBtn);
            top.Children.Add(btns);
            var left = new StackPanel();
            bigText = Ui.Text("…", 20, FontWeights.Bold, "Text", new Thickness(0));
            subText = Ui.Text("", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 3, 0, 0));
            subText.TextWrapping = TextWrapping.Wrap;
            left.Children.Add(bigText); left.Children.Add(subText);
            top.Children.Add(left);
            sum.Children.Add(top);
            var track = new Border { CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)) };
            barHost.Children.Add(track);
            barFill.Background = Ui.Gradient(new[] { Modules.C("#22C55E"), Modules.C("#10B981"), Modules.C("#0EA5C9") });
            barHost.Children.Add(barFill);
            barHost.Visibility = Visibility.Collapsed;
            sum.Children.Add(barHost);
            progText = Ui.Text("", 12, FontWeights.Normal, "FaintText", new Thickness(0, 8, 0, 0));
            progText.Visibility = Visibility.Collapsed;
            sum.Children.Add(progText);
            var card = Ui.Card(sum, new Thickness(20, 16, 20, 14));
            card.Margin = new Thickness(0, 0, 0, 6);
            Children.Add(card);

            // ---------- contenu
            var content = new StackPanel { Margin = new Thickness(0, 4, 10, 10) };
            var tiles = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, -8, 0) };
            tBox = new Tile("", "Vers la box"); tNet = new Tile("", "Vers Internet"); tDns = new Tile("", "DNS"); tSpeed = new Tile("", "Débit");
            foreach (var t in new[] { tBox, tNet, tDns, tSpeed }) tiles.Children.Add(t.Root);
            content.Children.Add(tiles);

            // en direct
            var live = new StackPanel();
            var lh = new DockPanel();
            watchText = new TextBlock { Text = "Surveiller" };
            var wl = new StackPanel { Orientation = Orientation.Horizontal };
            var wg = Ui.Icon("", 12); watchGlyph = wg; wg.Margin = new Thickness(0, 1, 8, 0);
            wl.Children.Add(wg); wl.Children.Add(watchText);
            watchBtn = Ui.Button("Ghost", wl, ToggleWatch);
            watchBtn.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(watchBtn, Dock.Right);
            lh.Children.Add(watchBtn);
            var lt = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
            lt.Children.Add(Ui.Text("Ping en direct", 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            var ld = Ui.Text("Un ping à la box et un à Internet toutes les demi-secondes. Laisse tourner pendant une partie : si ça lag, tu vois tout de suite si la coupure vient du PC et de la box, ou d'après la box.",
                12, FontWeights.Normal, "SubText", new Thickness(0, 3, 0, 0));
            ld.TextWrapping = TextWrapping.Wrap;
            lt.Children.Add(ld);
            lh.Children.Add(lt);
            live.Children.Add(lh);
            live.Children.Add(chart);
            var legend = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(44, 8, 0, 0) };
            legend.Children.Add(Dot(PingChart.BoxColor, "Box"));
            legend.Children.Add(Dot(PingChart.NetColor, "Internet (1.1.1.1)"));
            legend.Children.Add(Dot(PingChart.LossColor, "Paquet perdu"));
            watchStats = Ui.Text("", 12, FontWeights.Normal, "SubText", new Thickness(24, 0, 0, 0));
            watchStats.VerticalAlignment = VerticalAlignment.Center;
            legend.Children.Add(watchStats);
            live.Children.Add(legend);
            var lc = Ui.Card(live, new Thickness(20, 16, 20, 14));
            lc.Margin = new Thickness(0, 10, 0, 0);
            content.Children.Add(lc);

            content.Children.Add(adviceHost);

            // actions
            var acts = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
            var flush = Ui.Button("Ghost", Ui.IconLabel("", "Vider le cache DNS"), FlushDns);
            flush.ToolTip = "Oublie les adresses des sites gardées en mémoire. Utile quand un site ne s'ouvre plus alors qu'il marche ailleurs.";
            var settings = Ui.Button("Ghost", Ui.IconLabel("", "Paramètres réseau"), () => { try { Process.Start("ms-settings:network"); } catch { } });
            var copy = Ui.Button("Ghost", Ui.IconLabel("", "Copier le résumé"), CopySummary);
            copy.ToolTip = "Pour l'envoyer à quelqu'un qui t'aide (ou à ton fournisseur).";
            foreach (var b in new[] { flush, settings, copy }) { b.Margin = new Thickness(0, 0, 10, 0); acts.Children.Add(b); }
            content.Children.Add(acts);

            var scroll = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, -10, 0) };
            SetRow(scroll, 1);
            Children.Add(scroll);

            timer.Tick += (s, e) => RefreshLive();
            bigText.Text = "Connexion pas encore testée";
        }

        static UIElement Dot(Color c, string text)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new Border { Width = 10, Height = 3, CornerRadius = new CornerRadius(1.5), Background = new SolidColorBrush(c), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 7, 0) });
            sp.Children.Add(Ui.Text(text, 12, FontWeights.Normal, "SubText", new Thickness(0)));
            return sp;
        }

        public void Shown()
        {
            if (loaded) return;
            loaded = true;
            if (demo) { link = DemoLink(); ShowLink(); return; }
            RunTest();
        }

        /// <summary>L'écran n'est plus affiché : on arrête les pings en direct.</summary>
        public void Hidden() { StopWatch(); }

        void ShowLink()
        {
            if (link == null) { subText.Text = "Aucune carte réseau reliée à une box."; return; }
            var parts = new List<string> { link.Kind };
            if (link.Wifi && !string.IsNullOrEmpty(link.Ssid)) parts.Add("« " + link.Ssid + " »" + (link.Signal >= 0 ? " " + link.Signal + " %" : "") + (link.Band != null ? " en " + link.Band : ""));
            else if (!link.Wifi) parts.Add(NetCheck.SpeedText(link.Speed));
            parts.Add(link.Description);
            parts.Add("IP " + link.Ip + " → box " + link.Gateway);
            if (link.Dns.Count > 0) parts.Add("DNS " + string.Join(", ", link.Dns.Take(2)));
            subText.Text = string.Join("  ·  ", parts);
        }

        void Progress(string text, double p)
        {
            barHost.Visibility = Visibility.Visible; progText.Visibility = Visibility.Visible;
            progText.Text = text;
            barFill.Width = Math.Max(0, Math.Min(1, p)) * Math.Max(0, barHost.ActualWidth);
        }

        void EndProgress() { barHost.Visibility = Visibility.Collapsed; progText.Visibility = Visibility.Collapsed; }

        // =============================================================== test

        void RunTest()
        {
            if (testing || speeding) return;
            if (demo) { result = DemoResult(); Render(); return; }
            testing = true; cancel = false;
            testBtn.IsEnabled = false; speedBtn.IsEnabled = false;
            bigText.Text = "Test de la connexion…";
            var keep = result;
            Task.Run(() => NetCheck.Test(() => cancel, (s, p) => Dispatcher.BeginInvoke(new Action(() => Progress(s, p))))).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                testing = false; testBtn.IsEnabled = true; speedBtn.IsEnabled = true;
                EndProgress();
                if (t.IsFaulted) { bigText.Text = "Test impossible"; subText.Text = t.Exception.GetBaseException().Message; return; }
                result = t.Result;
                // le débit d'un test précédent reste valable
                if (keep != null && keep.DownMbps >= 0) { result.DownMbps = keep.DownMbps; result.UpMbps = keep.UpMbps; }
                Render();
            })));
        }

        void MeasureSpeed()
        {
            if (testing || speeding) return;
            if (demo) return;
            speeding = true; cancel = false;
            testBtn.IsEnabled = false; speedBtn.IsEnabled = false;
            var r = result ?? new NetResult { Link = link, When = DateTime.Now };
            r.SpeedError = null; r.DownMbps = -1; r.UpMbps = -1;
            var fr = new CultureInfo("fr-FR");
            Task.Run(() => NetCheck.Speed(r, () => cancel, (k, m) => Dispatcher.BeginInvoke(new Action(() =>
            {
                Progress(k == "down" ? "Réception : " + m.ToString("0", fr) + " Mbit/s…" : "Envoi : " + m.ToString("0", fr) + " Mbit/s…", k == "down" ? 0.3 : 0.8);
                tSpeed.Set(m.ToString("0", fr), k == "down" ? "Mbit/s en réception…" : "Mbit/s en envoi…");
            })))).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                speeding = false; testBtn.IsEnabled = true; speedBtn.IsEnabled = true;
                EndProgress();
                result = r;
                Render();
            })));
        }

        static Color ToneColor(NetTone t) { return t == NetTone.Good ? Modules.C("#34D399") : t == NetTone.Fix ? Modules.C("#F87171") : t == NetTone.Check ? Modules.C("#FBBF24") : Modules.C("#38BDF8"); }
        static string ToneLabel(NetTone t) { return t == NetTone.Good ? "Bon" : t == NetTone.Fix ? "À corriger" : t == NetTone.Check ? "À vérifier" : "Info"; }

        void Render()
        {
            if (result == null) return;
            link = result.Link;
            ShowLink();
            var adv = NetCheck.Advise(result);
            var worst = NetCheck.Worst(adv);
            bigText.Text = link == null ? "Pas de connexion" : worst == NetTone.Fix ? "Connexion : problème trouvé" : worst == NetTone.Check ? "Connexion : à surveiller" : "Connexion : bonne";
            bigText.Foreground = new SolidColorBrush(worst == NetTone.Good ? Modules.C("#34D399") : ToneColor(worst));
            var fr = new CultureInfo("fr-FR");

            Func<PingStats, Tile, string, bool> ping = (p, tile, what) =>
            {
                if (p == null || p.Sent == 0) { tile.Set("—", what == "box" ? "box introuvable" : ""); return false; }
                if (p.Lost == p.Sent) { tile.Set("Rien", what == "box" ? "la box ne répond pas au ping" : "aucune réponse", what == "box" ? (Color?)null : ToneColor(NetTone.Fix)); return false; }
                var c = p.Lost > 0 ? ToneColor(NetTone.Fix) : (Color?)null;
                tile.Set(Math.Round(p.Avg).ToString("0") + " ms", (p.Lost > 0 ? p.Lost + " perdu" + (p.Lost > 1 ? "s" : "") + " sur " + p.Sent : "0 perte") + "  ·  max " + p.Max + " ms", c);
                return true;
            };
            ping(result.Box, tBox, "box");
            ping(result.Internet, tNet, "net");
            if (result.DnsMs >= 0) tDns.Set(result.DnsMs + " ms", "pour trouver un site", result.DnsMs > 200 ? ToneColor(NetTone.Check) : (Color?)null);
            else tDns.Set("Panne", "le DNS ne répond pas", ToneColor(NetTone.Fix));
            if (result.DownMbps >= 0) tSpeed.Set(result.DownMbps.ToString("0", fr) + " Mbit/s", result.UpMbps >= 0 ? result.UpMbps.ToString("0", fr) + " Mbit/s en envoi" : "en réception");
            else tSpeed.Set("—", result.SpeedError != null ? "pas mesuré" : "« Mesurer le débit »");

            adviceHost.Children.Clear();
            adviceHost.Children.Add(Ui.Text("CE QUE ÇA DONNE", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(4, 18, 0, 8)));
            var inner = new StackPanel();
            var sorted = adv.OrderBy(a => a.Tone == NetTone.Fix ? 0 : a.Tone == NetTone.Check ? 1 : a.Tone == NetTone.Info ? 2 : 3).ToList();
            for (int i = 0; i < sorted.Count; i++) inner.Children.Add(AdviceRow(sorted[i], i > 0));
            adviceHost.Children.Add(Ui.Card(inner, new Thickness(0)));
        }

        UIElement AdviceRow(NetAdvice a, bool separator)
        {
            var g = new Grid { Margin = new Thickness(16, 11, 16, 11) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var c = ToneColor(a.Tone);
            var pill = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 2, 8, 3), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 1, 0, 0),
                Background = new SolidColorBrush(Color.FromArgb(0x26, c.R, c.G, c.B)), Child = new TextBlock { Text = ToneLabel(a.Tone), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(c) } };
            g.Children.Add(pill);
            var mid = new StackPanel();
            mid.Children.Add(Ui.Text(a.Title, 14, FontWeights.SemiBold, "Text", new Thickness(0)));
            var d = Ui.Text(a.Detail, 12, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0)); d.TextWrapping = TextWrapping.Wrap;
            mid.Children.Add(d);
            Grid.SetColumn(mid, 1);
            g.Children.Add(mid);
            if (!separator) return g;
            var b = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = g };
            b.SetResourceReference(Border.BorderBrushProperty, "Line");
            return b;
        }

        // =============================================================== en direct

        void ToggleWatch() { if (watch != null) StopWatch(); else StartWatch(); }

        void StartWatch()
        {
            if (demo || watch != null) return;
            watch = new NetWatch();
            watchStart = DateTime.Now;
            watchText.Text = "Arrêter"; watchGlyph.Text = "";
            timer.Start();
        }

        void StopWatch()
        {
            if (watch == null) return;
            watch.Stop();
            watch = null;
            timer.Stop();
            watchText.Text = "Surveiller"; watchGlyph.Text = "";
        }

        void RefreshLive()
        {
            if (watch == null) return;
            var now = DateTime.Now;
            var all = watch.Between(watchStart, now);
            chart.Now = now;
            chart.Data = all.Where(r => r.Time >= now.AddSeconds(-PingChart.Span)).ToList();
            chart.InvalidateVisual();
            ShowWatchStats(all, now - watchStart);
        }

        void ShowWatchStats(List<PingResult> all, TimeSpan since)
        {
            var box = all.Where(r => r.Box).ToList(); var net = all.Where(r => !r.Box).ToList();
            Func<List<PingResult>, string> s = l => l.Count == 0 ? "—" : l.Count(r => r.Lost) + " perte" + (l.Count(r => r.Lost) > 1 ? "s" : "") + ", max " + (l.Any(r => !r.Lost) ? l.Where(r => !r.Lost).Max(r => r.Ms) + " ms" : "—");
            watchStats.Text = "Depuis " + (since.TotalMinutes >= 1 ? (int)since.TotalMinutes + " min " : "") + since.Seconds + " s  ·  box : " + s(box) + "  ·  Internet : " + s(net);
        }

        // =============================================================== actions

        void FlushDns()
        {
            if (demo) return;
            bool ok = NetCheck.FlushDns();
            Shell.Current.Toast(ok ? "Cache DNS vidé" : "Le cache DNS n'a pas pu être vidé", ok ? "" : "");
        }

        void CopySummary()
        {
            if (result == null) return;
            var l = result.Link;
            var lines = new List<string> { "Réseau — " + result.When.ToString("dd/MM/yyyy HH:mm") };
            if (l != null) lines.Add(l.Kind + " · " + l.Description + " · " + (l.Wifi ? "signal " + l.Signal + " % " + l.Band : NetCheck.SpeedText(l.Speed)) + " · box " + l.Gateway + " · DNS " + string.Join(", ", l.Dns));
            Action<string, PingStats> p = (n, s) => { if (s != null && s.Sent > 0) lines.Add(n + " : moyenne " + Math.Round(s.Avg) + " ms, max " + s.Max + " ms, " + s.Lost + "/" + s.Sent + " perdus, gigue " + Math.Round(s.Jitter, 1) + " ms"); };
            p("Box", result.Box); p("Internet (1.1.1.1)", result.Internet);
            lines.Add("DNS : " + (result.DnsMs >= 0 ? result.DnsMs + " ms" : "ne répond pas"));
            if (result.DownMbps >= 0) lines.Add("Débit : " + Math.Round(result.DownMbps) + " Mbit/s en réception, " + Math.Round(result.UpMbps) + " en envoi");
            foreach (var a in NetCheck.Advise(result).Where(a => a.Tone == NetTone.Fix || a.Tone == NetTone.Check)) lines.Add("• " + a.Title);
            try { Clipboard.SetText(string.Join(Environment.NewLine, lines)); Shell.Current.Toast("Résumé copié", ""); } catch { }
        }

        // =============================================================== rendus de vérification

        static NetLink DemoLink()
        {
            return new NetLink { Description = "Realtek PCIe 2.5GbE Family Controller", Speed = 1000000000, Ip = "192.168.1.23", Gateway = "192.168.1.254", Dns = new List<string> { "192.168.1.254" }, Dhcp = true, OtherUp = 1 };
        }

        static NetResult DemoResult()
        {
            var rnd = new Random(4);
            var box = new PingStats { Host = "192.168.1.254", Times = Enumerable.Range(0, 20).Select(i => (long)rnd.Next(0, 2)).ToList() };
            var net = new PingStats { Host = NetCheck.Internet, Times = Enumerable.Range(0, 20).Select(i => i == 13 ? -1L : (long)rnd.Next(6, 11)).ToList() };
            return new NetResult { Link = DemoLink(), Box = box, Internet = net, DnsMs = 18, DownMbps = 942, UpMbps = 611, When = DateTime.Now };
        }

        /// <summary>1 = test fait + ping en direct.</summary>
        public void DemoState(int s)
        {
            if (!loaded) Shown();
            if (s < 1) return;
            result = DemoResult();
            Render();
            var rnd = new Random(9);
            var now = DateTime.Now;
            var data = new List<PingResult>();
            for (int i = 0; i < 240; i++)
            {
                var t = now.AddSeconds(-120 + i * 0.5);
                data.Add(new PingResult { Time = t, Box = true, Ms = rnd.Next(0, 2) });
                bool lost = i == 150 || i == 151 || i == 152;
                data.Add(new PingResult { Time = t, Box = false, Lost = lost, Ms = lost ? 1000 : (i > 140 && i < 160 ? rnd.Next(30, 70) : rnd.Next(6, 11)) });
            }
            chart.Now = now; chart.Data = data;
            watchText.Text = "Arrêter"; watchGlyph.Text = "";
            ShowWatchStats(data, TimeSpan.FromSeconds(754));
        }
    }
}
