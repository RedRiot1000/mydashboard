using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using MyDashboard.MonPcApp;

namespace MyDashboard.TraficApp
{
    /// <summary>Onglet « Qualité de connexion » de Trafic réseau.</summary>
    public class QualityView : StackPanel
    {
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        static readonly Color BoxC = Modules.C("#34D399"), NetC = Modules.C("#22D3EE"), Green = Modules.C("#34D399"), Red = Modules.C("#F87171"), Amber = Modules.C("#FBBF24");
        readonly bool still;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        CheckBox onToggle;
        Button quick;
        TextBlock status, boxV, boxS, netV, netS, jitV, jitS, cutV, cutS;
        Border verdictCard;
        LineChart chart;
        StackPanel cuts, days;
        // rendus de vérification
        List<QSample> demoRecent; List<QMinute> demoMinutes; List<QOutage> demoOutages; QAdapter demoAdapter;
        // test de débit
        Button speedBtn; TextBlock downV, downS, upV, upS, pingV, pingS, speedText; StackPanel speedHist; SpeedResult demoSpeed; bool speedRunning;

        public QualityView(bool still)
        {
            this.still = still;
            var ctl = new StackPanel();
            var row = new DockPanel();
            quick = Ui.Button("Ghost", Ui.IconLabel("", "Test de 30 secondes"), () => { if (!Quality.Running) { Quality.Start(TimeSpan.FromSeconds(30)); Refresh(); } });
            quick.IsEnabled = !still; DockPanel.SetDock(quick, Dock.Right); quick.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(quick);
            onToggle = Ui.Toggle("Surveiller la qualité en continu", Quality.Settings.Enabled, on =>
            {
                Quality.Settings.Enabled = on; Quality.SaveSettings();
                if (on) Quality.Start(); else Quality.Stop();
                Refresh();
            });
            onToggle.IsEnabled = !still; onToggle.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(onToggle);
            ctl.Children.Add(row);
            var why = Ui.Text("Toutes les secondes, MyDashboard envoie un « ping » (quelques octets) à ta box et à Internet. Si la box elle-même répond mal et qu'Internet en souffre aussi, le souci est chez toi (Wi-Fi, câble, carte réseau) ; "
                + "si la box répond bien mais pas Internet, c'est la ligne ou l'opérateur. Les coupures sont notées avec leur heure. Laisse-le tourner pendant que tu joues pour attraper les retours en arrière.", 12, FontWeights.Normal, "FaintText", new Thickness(0, 10, 0, 0));
            ctl.Children.Add(why);
            status = Ui.Text("", 13, FontWeights.SemiBold, "SubText", new Thickness(0, 12, 0, 0));
            ctl.Children.Add(status);
            Children.Add(Ui.Card(ctl, new Thickness(18, 14, 18, 14)));

            verdictCard = new Border { Margin = new Thickness(0, 12, 0, 0) };
            Children.Add(verdictCard);

            Children.Add(BuildSpeed());

            var tiles = new UniformGrid { Rows = 1, Margin = new Thickness(0, 12, -10, 0) };
            tiles.Children.Add(Tile("", "Ta box", BoxC, out boxV, out boxS));
            tiles.Children.Add(Tile("", "Internet", NetC, out netV, out netS));
            tiles.Children.Add(Tile("", "Irrégularité", Modules.C("#A78BFA"), out jitV, out jitS));
            tiles.Children.Add(Tile("", "Coupures (24 h)", Red, out cutV, out cutS));
            Children.Add(tiles);

            var cp = new StackPanel();
            var ch = new DockPanel();
            var legend = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(legend, Dock.Right);
            foreach (var l in new[] { new { N = "Box", C = BoxC }, new { N = "Internet", C = NetC } })
            {
                legend.Children.Add(new Border { Width = 12, Height = 3, CornerRadius = new CornerRadius(1.5), Background = new SolidColorBrush(l.C), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 1, 6, 0) });
                legend.Children.Add(Ui.Text(l.N, 11.5, FontWeights.Normal, "SubText", new Thickness(0)));
            }
            ch.Children.Add(legend);
            ch.Children.Add(Ui.Text("Temps de réponse, 5 dernières minutes", 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            cp.Children.Add(ch);
            cp.Children.Add(Ui.Text("Chaque point = une seconde. Les paquets perdus sont comptés dans les cases au-dessus.", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0)));
            chart = new LineChart { Unit = "ms", MinY = 0, Step = 10, Height = 170, Margin = new Thickness(0, 10, 0, 0) };
            cp.Children.Add(chart);
            var cc = Ui.Card(cp, new Thickness(18, 14, 18, 10)); cc.Margin = new Thickness(0, 12, 0, 0);
            Children.Add(cc);

            Children.Add(Ui.Text("COUPURES", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(4, 18, 0, 8)));
            cuts = new StackPanel();
            Children.Add(cuts);
            Children.Add(Ui.Text("7 DERNIERS JOURS", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(4, 18, 0, 8)));
            days = new StackPanel();
            Children.Add(days);

            timer.Tick += (s, e) => Refresh();
        }

        UIElement Tile(string glyph, string label, Color c, out TextBlock value, out TextBlock sub)
        {
            var p = new StackPanel();
            var h = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Ui.Icon(glyph, 12); ic.Foreground = new SolidColorBrush(c); ic.Margin = new Thickness(0, 1, 7, 0);
            h.Children.Add(ic);
            h.Children.Add(Ui.Text(label, 12, FontWeights.Normal, "FaintText", new Thickness(0)));
            p.Children.Add(h);
            value = Ui.Text("—", 24, FontWeights.Bold, "Text", new Thickness(0, 6, 0, 0));
            sub = Ui.Text(" ", 11.5, FontWeights.Normal, "SubText", new Thickness(0, 1, 0, 0));
            sub.TextWrapping = TextWrapping.NoWrap; sub.TextTrimming = TextTrimming.CharacterEllipsis;
            p.Children.Add(value); p.Children.Add(sub);
            var card = Ui.Card(p, new Thickness(16, 12, 16, 12)); card.Margin = new Thickness(0, 0, 10, 0);
            return card;
        }

        UIElement BuildSpeed()
        {
            var sp = new StackPanel();
            var head = new DockPanel();
            speedBtn = Ui.Button("Primary", Ui.IconLabel("\uE768", "Lancer le test de débit"), StartSpeed);
            speedBtn.IsEnabled = !still; DockPanel.SetDock(speedBtn, Dock.Right); speedBtn.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(speedBtn);
            var ht = new StackPanel();
            ht.Children.Add(Ui.Text("Test de débit", 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            ht.Children.Add(Ui.Text("Environ 20 secondes, sur le serveur Cloudflare le plus proche. Il utilise toute la connexion pendant ce temps : évite de le lancer en pleine partie.", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 2, 12, 0)));
            head.Children.Add(ht);
            sp.Children.Add(head);
            var g = new UniformGrid { Rows = 1, Margin = new Thickness(0, 12, 0, 0) };
            g.Children.Add(SpeedCell("\uE896", "Réception (descendant)", NetC, out downV, out downS));
            g.Children.Add(SpeedCell("\uE898", "Envoi (montant)", Modules.C("#A78BFA"), out upV, out upS));
            g.Children.Add(SpeedCell("\uE916", "Temps de réponse", BoxC, out pingV, out pingS));
            sp.Children.Add(g);
            speedText = Ui.Text("", 13, FontWeights.Normal, "SubText", new Thickness(0, 10, 0, 0));
            sp.Children.Add(speedText);
            speedHist = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            sp.Children.Add(speedHist);
            var c = Ui.Card(sp, new Thickness(18, 14, 18, 14)); c.Margin = new Thickness(0, 12, 0, 0);
            ShowSpeed(null);
            return c;
        }

        UIElement SpeedCell(string glyph, string label, Color col, out TextBlock value, out TextBlock sub)
        {
            var p = new StackPanel();
            var h = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Ui.Icon(glyph, 12); ic.Foreground = new SolidColorBrush(col); ic.Margin = new Thickness(0, 1, 7, 0);
            h.Children.Add(ic);
            h.Children.Add(Ui.Text(label, 12, FontWeights.Normal, "FaintText", new Thickness(0)));
            p.Children.Add(h);
            value = Ui.Text("—", 26, FontWeights.Bold, "Text", new Thickness(0, 4, 0, 0));
            sub = Ui.Text(" ", 11.5, FontWeights.Normal, "SubText", new Thickness(0, 1, 0, 0));
            p.Children.Add(value); p.Children.Add(sub);
            return p;
        }

        void StartSpeed()
        {
            if (still || speedRunning || SpeedTest.Busy) return;
            speedRunning = true; speedBtn.IsEnabled = false;
            downV.Text = upV.Text = pingV.Text = "…"; downS.Text = upS.Text = pingS.Text = " ";
            speedText.Text = "Mesure du temps de réponse…";
            System.Threading.Tasks.Task.Run(() => SpeedTest.Run((step, val, frac) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (step == "ping") { pingV.Text = Quality.Ms(val); speedText.Text = "Mesure du temps de réponse…"; }
                else if (step == "down") { downV.Text = SpeedTest.Mbps(val); downS.Text = "en cours… " + (int)(frac * 100) + " %"; speedText.Text = "Téléchargement en cours…"; }
                else { downS.Text = " "; upV.Text = SpeedTest.Mbps(val); upS.Text = "en cours… " + (int)(frac * 100) + " %"; speedText.Text = "Envoi en cours…"; }
            })))).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                speedRunning = false; speedBtn.IsEnabled = true;
                ShowSpeed(t.IsFaulted ? new SpeedResult { When = DateTime.Now, Error = t.Exception.InnerException.Message } : t.Result);
            })));
        }

        void ShowSpeed(SpeedResult r)
        {
            var hist = demoSpeed != null ? new List<SpeedResult> { demoSpeed } : SpeedTest.History;
            if (r == null) r = hist.FirstOrDefault();
            if (r == null)
            {
                downV.Text = upV.Text = pingV.Text = "—"; downS.Text = upS.Text = pingS.Text = " ";
                speedText.Text = "Pas encore de test. Lance-le pour voir le débit réel de ta connexion" + (Adapter() != null && Adapter().Kind == "Wi-Fi" ? " en Wi-Fi." : ".");
            }
            else
            {
                downV.Text = SpeedTest.Mbps(r.Down); upV.Text = SpeedTest.Mbps(r.Up); pingV.Text = Quality.Ms(r.Ping);
                string when = (r.When.Date == DateTime.Today ? "aujourd'hui" : r.When.Date == DateTime.Today.AddDays(-1) ? "hier" : "le " + r.When.ToString("d MMM", Fr)) + " à " + r.When.ToString("HH:mm") + (r.Kind.Length > 0 ? " · " + r.Kind : "");
                downS.Text = when;
                upS.Text = r.Bytes > 0 ? (r.Bytes / 1048576) + " Mo échangés" : " ";
                pingS.Text = "ping vers Internet (Cloudflare)";
                speedText.Text = SpeedTest.Explain(r);
            }
            speedHist.Children.Clear();
            var older = hist.Where(h => h != r).Take(4).ToList();
            if (older.Count > 0)
            {
                speedHist.Children.Add(Ui.Text("Tests précédents", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(0, 4, 0, 2)));
                foreach (var h in older)
                    speedHist.Children.Add(Ui.Text(h.When.ToString("dd/MM HH:mm") + "   ↓ " + SpeedTest.Mbps(h.Down) + "   ↑ " + SpeedTest.Mbps(h.Up) + "   " + Quality.Ms(h.Ping) + (h.Kind.Length > 0 ? "   · " + h.Kind + (h.Signal >= 0 ? " " + h.Signal + " %" : "") : ""), 12, FontWeights.Normal, "SubText", new Thickness(0, 1, 0, 1)));
            }
        }

        public void Shown() { Refresh(); if (!still) timer.Start(); }
        public void Hidden() { timer.Stop(); }

        List<QSample> Recent() { if (demoRecent != null) return demoRecent; lock (Quality.Recent) return Quality.Recent.ToList(); }
        List<QMinute> Minutes() { return demoMinutes ?? Quality.Minutes; }
        List<QOutage> Outages() { return demoOutages ?? Quality.Outages; }
        QAdapter Adapter() { return demoAdapter ?? Quality.Adapter; }

        public void Refresh()
        {
            bool run = demoRecent != null || Quality.Running;
            var recent = Recent();
            var a = Adapter();
            quick.IsEnabled = !still && !Quality.Running;
            if (onToggle.IsChecked != Quality.Settings.Enabled && demoRecent == null) onToggle.IsChecked = Quality.Settings.Enabled;
            string ad = a == null ? "" : "  ·  " + a.Kind + (a.Signal >= 0 ? " " + a.Signal + " %" : "") + " (" + a.Name + (a.Speed > 0 ? ", " + (a.Speed >= 1000000000 ? (a.Speed / 1e9).ToString("0.#", Fr) + " Gbit/s" : (a.Speed / 1e6).ToString("0") + " Mbit/s") : "") + ")"
                + (a.DriverDate.Year > 2000 ? ", pilote du " + a.DriverDate.ToString("d MMMM yyyy", Fr) : "");
            if (run)
            {
                bool test = demoRecent == null && Quality.RunUntil != DateTime.MaxValue;
                status.Text = (test ? "● Test en cours, encore " + Math.Max(0, (int)(Quality.RunUntil - DateTime.Now).TotalSeconds) + " s" : "● Mesure en cours depuis " + (demoRecent != null ? DateTime.Now.AddHours(-2) : Quality.Since).ToString("HH:mm")) + ad;
                status.Foreground = new SolidColorBrush(Green);
            }
            else
            {
                status.Text = (recent.Count > 0 ? "Arrêté. Dernière mesure à " + recent.Last().T.ToString("HH:mm") + "." : "Arrêté : rien ne tourne.") + ad;
                status.Foreground = Ui.Res("SubText");
            }
            if (Quality.Error != null && demoRecent == null) { status.Text = "Souci de mesure : " + Quality.Error; status.Foreground = new SolidColorBrush(Red); }

            // ---- verdict : mesures récentes si on mesure, sinon les 24 dernières heures
            var day = DateTime.Now.AddHours(-24);
            var mins = Minutes();
            var outs = Outages();
            int cuts24 = outs.Count(o => o.Start >= day);
            QVerdict v;
            string period;
            if (recent.Count >= 20) { v = Quality.Summarize(recent); period = "sur les " + Math.Max(1, (int)Math.Round((recent.Last().T - recent[0].T).TotalMinutes)) + " dernières minutes"; }
            else { v = Quality.Summarize(mins.Where(m => m.T >= day).ToList()); period = "sur les dernières 24 h"; }
            var lastCuts = outs.Count(o => recent.Count >= 20 ? o.Start >= recent[0].T : o.Start >= day);
            Quality.Judge(v, a, lastCuts);
            DrawVerdict(v, v.Count >= 20 ? period : null);

            boxV.Text = v.BoxAvg < 0 ? "—" : Quality.Ms(v.BoxAvg); boxS.Text = v.Count == 0 ? " " : "pertes : " + Quality.Pct(v.BoxLoss);
            netV.Text = v.NetAvg < 0 ? "—" : Quality.Ms(v.NetAvg); netS.Text = v.Count == 0 ? " " : "pertes : " + Quality.Pct(v.NetLoss) + (v.NetMax > 0 ? "  ·  pic " + Quality.Ms(v.NetMax) : "");
            jitV.Text = v.Count == 0 ? "—" : Quality.Ms(v.Jitter); jitS.Text = v.Count == 0 ? " " : v.Spikes + " pic" + (v.Spikes > 1 ? "s" : "") + " (+60 ms)";
            cutV.Text = cuts24.ToString(); cutS.Text = cuts24 == 0 ? "aucune" : "la dernière à " + outs.Where(o => o.Start >= day).Max(o => o.Start).ToString("HH:mm");
            foreach (var t in new[] { boxV, netV, jitV, cutV }) t.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            if (v.BoxLoss >= 1 && !v.BoxIgnores) boxV.Foreground = new SolidColorBrush(Red);
            if (v.BoxIgnores) boxS.Text += " (ne répond pas à tout, sans gêne)";
            if (v.NetLoss >= 1) netV.Foreground = new SolidColorBrush(Red);
            if (v.Jitter >= 15) jitV.Foreground = new SolidColorBrush(Amber);
            if (cuts24 > 0) cutV.Foreground = new SolidColorBrush(Red);

            // ---- courbe (5 dernières minutes)
            var five = recent.Where(s => s.T >= (recent.Count > 0 ? recent.Last().T : DateTime.Now).AddMinutes(-5)).ToList();
            if (five.Count > 0)
            {
                var t0 = five[0].T;
                var x = five.Select(s => (s.T - t0).TotalSeconds).ToArray();
                var bx = five.Select(s => s.Box >= 0 ? (double)s.Box : double.NaN).ToArray();
                var nx = five.Select(s => s.Net >= 0 ? (double)s.Net : double.NaN).ToArray();
                double max = nx.Concat(bx).Where(d => !double.IsNaN(d)).DefaultIfEmpty(0).Max();
                chart.Step = max <= 40 ? 10 : max <= 80 ? 20 : max <= 200 ? 50 : 100;
                chart.MaxY = chart.Step * 4;
                chart.SetData(x, new List<ChartSeries> { new ChartSeries { Name = "Box", Color = BoxC, Values = bx }, new ChartSeries { Name = "Internet", Color = NetC, Values = nx } });
            }
            else chart.SetData(new double[0], new List<ChartSeries>());

            FillCuts(outs);
            FillDays(mins, outs);
        }

        void DrawVerdict(QVerdict v, string period)
        {
            var col = period == null ? Modules.C("#6B7280") : v.Level == 2 ? Red : v.Level == 1 ? Amber : Green;
            var sp = new StackPanel();
            var top = new DockPanel();
            if (period != null) { var p = Ui.Text(period, 11.5, FontWeights.Normal, "FaintText", new Thickness(10, 3, 0, 0)); DockPanel.SetDock(p, Dock.Right); top.Children.Add(p); }
            var dot = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(col), Margin = new Thickness(0, 1, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(dot, Dock.Left); top.Children.Add(dot);
            var title = Ui.Text(v.Title, 16, FontWeights.SemiBold, "Text", new Thickness(0)); title.Foreground = new SolidColorBrush(period == null ? (Color)Ui.Lighten(Modules.C("#9AA0B4"), 0.2) : col);
            top.Children.Add(title);
            sp.Children.Add(top);
            sp.Children.Add(Ui.Text(period == null ? "Lance un test de 30 secondes, ou allume la surveillance et joue normalement : le verdict apparaît ici." : v.Text, 13, FontWeights.Normal, "SubText", new Thickness(20, 6, 0, 0)));
            var c = Ui.Card(sp, new Thickness(18, 14, 18, 14));
            if (v.Level == 2 && period != null) { c.BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, Red.R, Red.G, Red.B)); c.BorderThickness = new Thickness(1); }
            verdictCard.Child = c;
        }

        void FillCuts(List<QOutage> outs)
        {
            cuts.Children.Clear();
            var list = outs.OrderByDescending(o => o.Start).Take(12).ToList();
            if (list.Count == 0)
            {
                cuts.Children.Add(Ui.Card(Ui.Text("Aucune coupure notée. Une coupure = au moins 3 secondes sans réponse d'Internet.", 13, FontWeights.Normal, "SubText", new Thickness(0)), new Thickness(18, 12, 18, 12)));
                return;
            }
            var g = new Grid { Margin = new Thickness(18, 8, 18, 8) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            int r = 0;
            foreach (var o in list)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                string when = (o.Start.Date == DateTime.Today ? "Aujourd'hui" : o.Start.Date == DateTime.Today.AddDays(-1) ? "Hier" : o.Start.ToString("ddd d MMM", Fr)) + " à " + o.Start.ToString("HH:mm:ss");
                var a = Ui.Text(when, 12.5, FontWeights.Normal, "Text", new Thickness(0, 3, 8, 3));
                int s = Math.Max(3, o.Seconds);
                var b = Ui.Text(s < 60 ? s + " s" : (s / 60) + " min " + (s % 60).ToString("00"), 12.5, FontWeights.SemiBold, "Text", new Thickness(0, 3, 8, 3)); b.Foreground = new SolidColorBrush(Red);
                var c = Ui.Text(o.Local ? "la box ne répondait plus non plus (souci chez toi)" : "la box répondait (souci de ligne)", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 3, 0, 3));
                Grid.SetRow(a, r); Grid.SetRow(b, r); Grid.SetRow(c, r); Grid.SetColumn(b, 1); Grid.SetColumn(c, 2);
                g.Children.Add(a); g.Children.Add(b); g.Children.Add(c);
                r++;
            }
            cuts.Children.Add(Ui.Card(g, new Thickness(0)));
        }

        void FillDays(List<QMinute> mins, List<QOutage> outs)
        {
            days.Children.Clear();
            var groups = mins.GroupBy(m => m.T.Date).OrderByDescending(x => x.Key).Take(7).ToList();
            if (groups.Count == 0)
            {
                days.Children.Add(Ui.Card(Ui.Text("Le résumé de chaque journée apparaît ici quand la surveillance a tourné un moment.", 13, FontWeights.Normal, "SubText", new Thickness(0)), new Thickness(18, 12, 18, 12)));
                return;
            }
            var g = new Grid { Margin = new Thickness(18, 8, 18, 8) };
            double[] w = { 150, 110, 120, 120, 110, -1 };
            foreach (var x in w) g.ColumnDefinitions.Add(new ColumnDefinition { Width = x < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(x) });
            string[] heads = { "Jour", "Mesuré", "Box", "Internet", "Coupures", "Avis" };
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int c = 0; c < heads.Length; c++) { var t = Ui.Text(heads[c], 11.5, FontWeights.SemiBold, "FaintText", new Thickness(0, 0, 8, 6)); Grid.SetColumn(t, c); g.Children.Add(t); }
            int r = 0;
            foreach (var d in groups)
            {
                r++;
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var v = Quality.Summarize(d.ToList());
                int nc = outs.Count(o => o.Start.Date == d.Key);
                Quality.Judge(v, Adapter(), nc);
                int minutes = d.Count();
                var col = v.Level == 2 ? Red : v.Level == 1 ? Amber : Green;
                string[] cells = {
                    d.Key == DateTime.Today ? "Aujourd'hui" : d.Key.ToString("dddd d", Fr),
                    minutes >= 60 ? (minutes / 60) + " h " + (minutes % 60).ToString("00") : minutes + " min",
                    Quality.Ms(v.BoxAvg) + " · " + Quality.Pct(v.BoxLoss),
                    Quality.Ms(v.NetAvg) + " · " + Quality.Pct(v.NetLoss),
                    nc.ToString(),
                    v.Title };
                for (int c = 0; c < cells.Length; c++)
                {
                    var t = Ui.Text(cells[c], 12.5, c == 5 ? FontWeights.SemiBold : FontWeights.Normal, c == 0 ? "Text" : "SubText", new Thickness(0, 3, 8, 3));
                    t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis;
                    if (c == 5) t.Foreground = new SolidColorBrush(col);
                    if (c == 4 && nc > 0) t.Foreground = new SolidColorBrush(Red);
                    Grid.SetRow(t, r); Grid.SetColumn(t, c); g.Children.Add(t);
                }
            }
            days.Children.Add(Ui.Card(g, new Thickness(0)));
        }

        /// <summary>Rendus : 0 = état réel, 1 = exemple « Wi-Fi qui perd des paquets », 2 = exemple « ligne qui coupe ».</summary>
        public void Demo(int i)
        {
            if (i == 0) { demoRecent = null; Refresh(); return; }
            var rnd = new Random(7);
            var now = DateTime.Now;
            demoRecent = new List<QSample>();
            for (int k = 600; k > 0; k--)
            {
                var s = new QSample { T = now.AddSeconds(-k) };
                if (i == 1) { s.Box = rnd.Next(100) < 4 ? -1 : 3 + rnd.Next(rnd.Next(100) < 8 ? 90 : 12); s.Net = s.Box < 0 ? -1 : s.Box + 11 + rnd.Next(5); }
                else { s.Box = 1 + rnd.Next(2); s.Net = (k > 200 && k < 214) || (k > 470 && k < 476) ? -1 : 14 + rnd.Next(rnd.Next(100) < 5 ? 70 : 4); }
                demoRecent.Add(s);
            }
            demoSpeed = i == 1 ? new SpeedResult { When = now.AddMinutes(-3), Down = 212.4, Up = 48.7, Ping = 19, Kind = "Wi-Fi", Signal = 52, Link = "866 Mbit/s", Bytes = 412L << 20 }
                : new SpeedResult { When = now.AddMinutes(-8), Down = 928, Up = 694, Ping = 9, Kind = "Câble", Link = "1 Gbit/s", Bytes = 1800L << 20 };
            ShowSpeed(null);
            demoAdapter = i == 1 ? new QAdapter { Kind = "Wi-Fi", Name = "Wi-Fi 6 AX200", Speed = 866700000, Signal = 52, Band = "5 GHz" } : new QAdapter { Kind = "Câble", Name = "Realtek PCIe 2.5GbE Family Controller", Speed = 1000000000, DriverDate = new DateTime(2021, 3, 12) };
            demoOutages = new List<QOutage>();
            if (i == 2)
            {
                demoOutages.Add(new QOutage { Start = now.AddSeconds(-213), End = now.AddSeconds(-200) });
                demoOutages.Add(new QOutage { Start = now.AddSeconds(-475), End = now.AddSeconds(-470) });
                demoOutages.Add(new QOutage { Start = now.AddDays(-1).AddHours(-3), End = now.AddDays(-1).AddHours(-3).AddSeconds(42) });
            }
            demoMinutes = new List<QMinute>();
            for (int d = 0; d < 5; d++)
                for (int m = 0; m < 90 - d * 12; m++)
                    demoMinutes.Add(new QMinute { T = now.Date.AddDays(-d).AddHours(20).AddMinutes(m), BoxN = 60, NetN = 60, BoxLost = i == 1 && d % 2 == 0 ? 2 : 0, NetLost = i == 2 && d == 1 && m == 5 ? 42 : 0, BoxAvg = i == 1 ? 9 : 1.4, NetAvg = i == 1 ? 24 : 15.2, NetMax = 80, Jitter = i == 1 ? 9 : 2.1 });
            Refresh();
        }
    }
}
