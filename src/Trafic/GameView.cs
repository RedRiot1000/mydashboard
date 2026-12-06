using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MyDashboard.MonPcApp;

namespace MyDashboard.TraficApp
{
    /// <summary>Onglet « En partie » de Trafic réseau : surveillance pendant les jeux, rapports de partie, trajet vers le serveur.</summary>
    public class GameView : StackPanel
    {
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        static readonly Color BoxC = Modules.C("#34D399"), NetC = Modules.C("#22D3EE"), SrvC = Modules.C("#F472B6"), Green = Modules.C("#34D399"), Red = Modules.C("#F87171"), Amber = Modules.C("#FBBF24");
        readonly bool still;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        CheckBox onToggle;
        TextBlock status, serverLabel, liveTitle;
        TextBox serverBox;
        StackPanel live, list, detail;
        TextBlock lBox, lBoxS, lNet, lNetS, lSrv, lSrvS, lSpk, lSpkS;
        LineChart liveChart;
        List<GSession> sessions;
        GSession selected;
        // trajet
        TextBox routeBox; Button routeBtn; TextBlock routeStatus; StackPanel routeHops; Border routeVerdict;
        volatile bool routeCancel; bool routing;
        // rendus de vérification
        GSession demoLive; List<Hop> demoHops;

        public GameView(bool still)
        {
            this.still = still;
            var ctl = new StackPanel();
            onToggle = Ui.Toggle("Surveiller mes parties automatiquement", GameNet.Settings.Enabled, on =>
            {
                GameNet.Settings.Enabled = on; GameNet.SaveSettings();
                if (on) GameNet.Start(); else GameNet.Stop();
                Refresh();
            });
            onToggle.IsEnabled = !still;
            ctl.Children.Add(onToggle);
            var why = Ui.Text("Dès qu'un jeu passe en plein écran, MyDashboard envoie chaque seconde un ping à ta box, à Internet et au serveur du jeu, et note la charge de ta connexion. "
                + "À la fin de la partie, un rapport dit d'où venaient les lags : chez toi, ta ligne, ou le serveur. Rien n'est envoyé au jeu, rien ne touche l'anti-triche.", 12, FontWeights.Normal, "FaintText", new Thickness(0, 10, 0, 0));
            why.TextWrapping = TextWrapping.Wrap;
            ctl.Children.Add(why);
            status = Ui.Text("", 13, FontWeights.SemiBold, "SubText", new Thickness(0, 12, 0, 0));
            status.TextWrapping = TextWrapping.Wrap;
            ctl.Children.Add(status);

            serverLabel = Ui.Text("Adresse du serveur", 12.5, FontWeights.SemiBold, "Text", new Thickness(0, 14, 0, 6));
            ctl.Children.Add(serverLabel);
            var srow = new StackPanel { Orientation = Orientation.Horizontal };
            serverBox = new TextBox { Width = 260, Tag = "ex. 51.89.12.34:28015", Margin = new Thickness(0, 0, 8, 0) };
            serverBox.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            srow.Children.Add(serverBox);
            var save = Ui.Button("Ghost", Ui.IconLabel("", "Enregistrer pour ce jeu"), SaveServer);
            save.IsEnabled = !still;
            srow.Children.Add(save);
            ctl.Children.Add(srow);
            var hint = Ui.Text("Facultatif. Laissée vide, l'adresse est trouvée toute seule si « Programmes » tourne sans la pause pendant les jeux. Sinon, copie-la depuis le jeu (Rust : console F1, ligne « Connecting… » ; Steam : Afficher › Serveurs › Historique).", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 6, 0, 0));
            hint.TextWrapping = TextWrapping.Wrap;
            ctl.Children.Add(hint);
            Children.Add(Ui.Card(ctl, new Thickness(18, 14, 18, 14)));

            // ---- partie en cours
            live = new StackPanel { Visibility = Visibility.Collapsed };
            liveTitle = Ui.Text("", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(4, 18, 0, 8));
            live.Children.Add(liveTitle);
            var tiles = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, -10, 0) };
            tiles.Children.Add(Tile("", "Ta box", BoxC, out lBox, out lBoxS));
            tiles.Children.Add(Tile("", "Internet", NetC, out lNet, out lNetS));
            tiles.Children.Add(Tile("", "Serveur du jeu", SrvC, out lSrv, out lSrvS));
            tiles.Children.Add(Tile("", "Pics de lag", Amber, out lSpk, out lSpkS));
            live.Children.Add(tiles);
            var cp = new StackPanel();
            cp.Children.Add(ChartHead("Temps de réponse, 5 dernières minutes"));
            liveChart = new LineChart { Unit = "ms", MinY = 0, Step = 20, Height = 170, Margin = new Thickness(0, 10, 0, 0) };
            cp.Children.Add(liveChart);
            var cc = Ui.Card(cp, new Thickness(18, 14, 18, 10)); cc.Margin = new Thickness(0, 12, 0, 0);
            live.Children.Add(cc);
            Children.Add(live);

            // ---- rapports
            Children.Add(Ui.Text("RAPPORTS DE PARTIE", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(4, 18, 0, 8)));
            list = new StackPanel();
            Children.Add(list);
            detail = new StackPanel();
            Children.Add(detail);

            // ---- trajet
            Children.Add(Ui.Text("TRAJET VERS LE SERVEUR", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(4, 18, 0, 8)));
            Children.Add(BuildRoute());

            timer.Tick += (s, e) => RefreshLive();
        }

        UIElement ChartHead(string title)
        {
            var ch = new DockPanel();
            var legend = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(legend, Dock.Right);
            foreach (var l in new[] { new { N = "Box", C = BoxC }, new { N = "Internet", C = NetC }, new { N = "Serveur", C = SrvC } })
            {
                legend.Children.Add(new Border { Width = 12, Height = 3, CornerRadius = new CornerRadius(1.5), Background = new SolidColorBrush(l.C), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 1, 6, 0) });
                legend.Children.Add(Ui.Text(l.N, 11.5, FontWeights.Normal, "SubText", new Thickness(0)));
            }
            ch.Children.Add(legend);
            ch.Children.Add(Ui.Text(title, 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            return ch;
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

        string GameForServer()
        {
            var c = demoLive ?? GameNet.Current;
            if (c != null) return c.Game;
            if (!string.IsNullOrEmpty(GameNet.LastGame)) return GameNet.LastGame;
            var s = Sessions().FirstOrDefault();
            return s != null ? s.Game : null;
        }

        void SaveServer()
        {
            var g = GameForServer();
            if (g == null) { status.Text = "Lance d'abord le jeu une fois : l'adresse est rangée avec son nom."; return; }
            GameNet.SetServer(g, serverBox.Text);
            status.Text = serverBox.Text.Trim().Length == 0 ? "Adresse effacée pour « " + g + " » : elle sera cherchée toute seule." : "Adresse enregistrée pour « " + g + " ».";
            if (routeBox.Text.Trim().Length == 0) routeBox.Text = GameNet.CleanAddress(serverBox.Text);
        }

        public void Shown()
        {
            sessions = null;
            Refresh();
            if (!still) timer.Start();
        }
        public void Hidden() { timer.Stop(); }

        List<GSession> Sessions() { if (sessions == null) sessions = GameNet.Load(); return sessions; }

        public void Refresh()
        {
            var g = GameForServer();
            serverLabel.Text = g != null ? "Adresse du serveur pour « " + g + " »" : "Adresse du serveur";
            string addr;
            if (g != null && !serverBox.IsKeyboardFocusWithin) serverBox.Text = GameNet.Settings.Servers.TryGetValue(g, out addr) ? addr : "";
            if (routeBox.Text.Trim().Length == 0)
            {
                var last = demoLive ?? Sessions().FirstOrDefault();
                if (last != null && !string.IsNullOrEmpty(last.Server)) routeBox.Text = last.Server;
                else if (serverBox.Text.Trim().Length > 0) routeBox.Text = GameNet.CleanAddress(serverBox.Text);
            }
            RefreshLive();
            FillList();
        }

        void RefreshLive()
        {
            var s = demoLive ?? GameNet.Snapshot();
            if (onToggle.IsChecked != GameNet.Settings.Enabled && demoLive == null) onToggle.IsChecked = GameNet.Settings.Enabled;
            if (!GameNet.Settings.Enabled && demoLive == null) { status.Text = "Éteint : les parties ne sont pas surveillées."; status.Foreground = Ui.Res("SubText"); live.Visibility = Visibility.Collapsed; return; }
            if (s == null)
            {
                status.Text = "● En attente d'un jeu en plein écran." + (Traffic.Running && !Traffic.Settings.PauseInGames ? " Les programmes qui chargent la connexion seront notés." : "");
                status.Foreground = new SolidColorBrush(Green);
                live.Visibility = Visibility.Collapsed;
                return;
            }
            status.Text = "● Partie en cours : " + s.Game + " depuis " + s.Start.ToString("HH:mm") + (s.Server.Length > 0 ? "  ·  serveur " + s.Server : "  ·  serveur pas encore trouvé") + (s.TargetNote.Length > 0 ? " (" + s.TargetNote + ")" : "");
            status.Foreground = new SolidColorBrush(Green);
            live.Visibility = Visibility.Visible;
            liveTitle.Text = "PARTIE EN COURS · " + s.Game.ToUpperInvariant();
            int n = s.Box.Count;
            int from = Math.Max(0, n - 300);
            Fill(lBox, lBoxS, s.Box.Skip(from).ToList(), false);
            Fill(lNet, lNetS, s.Net.Skip(from).ToList(), false);
            Fill(lSrv, lSrvS, s.Srv.Skip(from).ToList(), true);
            lSpk.Text = s.Spikes.Count.ToString();
            var lastSpike = s.Spikes.LastOrDefault();
            lSpkS.Text = lastSpike == null ? "aucun" : "le dernier à " + s.Start.AddSeconds(lastSpike.At).ToString("HH:mm:ss");
            SetChart(liveChart, s, from, n);
        }

        static void Fill(TextBlock v, TextBlock sub, List<int> l, bool server)
        {
            var m = l.Where(x => x != -2).ToList();
            v.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            if (m.Count == 0) { v.Text = "—"; sub.Text = server ? "pas mesuré" : " "; return; }
            var ok = m.Where(x => x >= 0).ToList();
            double loss = 100.0 * (m.Count - ok.Count) / m.Count;
            v.Text = ok.Count > 0 ? Quality.Ms(ok.Average()) : "perdu";
            sub.Text = "pertes : " + Quality.Pct(loss) + (ok.Count > 0 ? "  ·  pic " + Quality.Ms(ok.Max()) : "");
            if (loss >= 1) v.Foreground = new SolidColorBrush(Red);
        }

        static void SetChart(LineChart chart, GSession s, int from, int to)
        {
            if (to - from <= 0) { chart.SetData(new double[0], new List<ChartSeries>()); return; }
            var x = new double[to - from];
            for (int i = 0; i < x.Length; i++) x[i] = i;
            Func<List<int>, double[]> vals = l => Enumerable.Range(from, to - from).Select(i => l[i] >= 0 ? (double)l[i] : double.NaN).ToArray();
            var series = new List<ChartSeries> { new ChartSeries { Name = "Box", Color = BoxC, Values = vals(s.Box) }, new ChartSeries { Name = "Internet", Color = NetC, Values = vals(s.Net) } };
            if (s.Srv.Skip(from).Take(to - from).Any(v => v != -2)) series.Add(new ChartSeries { Name = "Serveur", Color = SrvC, Values = vals(s.Srv) });
            double max = series.SelectMany(c => c.Values).Where(d => !double.IsNaN(d)).DefaultIfEmpty(0).Max();
            chart.Step = max <= 40 ? 10 : max <= 80 ? 20 : max <= 200 ? 50 : max <= 400 ? 100 : 250;
            chart.MaxY = chart.Step * Math.Max(4, Math.Ceiling(max / chart.Step));
            chart.SetData(x, series);
        }

        // ------------------------------------------------------------ rapports

        void FillList()
        {
            list.Children.Clear();
            var all = Sessions();
            if (all.Count == 0)
            {
                list.Children.Add(Ui.Card(Ui.Text("Aucune partie encore. Joue au moins 2 minutes avec la surveillance allumée : le rapport apparaît ici.", 13, FontWeights.Normal, "SubText", new Thickness(0)), new Thickness(18, 12, 18, 12)));
                detail.Children.Clear();
                return;
            }
            if (selected == null || !all.Contains(selected)) selected = all[0];
            var rows = new StackPanel { Margin = new Thickness(0, 4, 0, 4) };
            foreach (var s in all.Take(12))
            {
                var r = GameNet.Judge(s);
                var col = r.Level == 2 ? Red : r.Level == 1 ? Amber : Green;
                var g = new Grid { Margin = new Thickness(18, 7, 18, 7) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                var dot = new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(4.5), Background = new SolidColorBrush(col), VerticalAlignment = VerticalAlignment.Center };
                var a = Ui.Text(s.Game, 12.5, FontWeights.SemiBold, "Text", new Thickness(0, 0, 8, 0));
                var b = Ui.Text(When(s.Start), 12.5, FontWeights.Normal, "SubText", new Thickness(0, 0, 8, 0));
                var c = Ui.Text(Dur(s.Length), 12.5, FontWeights.Normal, "SubText", new Thickness(0, 0, 8, 0));
                var d = Ui.Text(r.Title, 12.5, FontWeights.Normal, "SubText", new Thickness(0)); d.Foreground = new SolidColorBrush(col);
                foreach (var t in new[] { a, b, c, d }) { t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; }
                Grid.SetColumn(a, 1); Grid.SetColumn(b, 2); Grid.SetColumn(c, 3); Grid.SetColumn(d, 4);
                g.Children.Add(dot); g.Children.Add(a); g.Children.Add(b); g.Children.Add(c); g.Children.Add(d);
                var host = new Border { Child = g, Background = s == selected ? new SolidColorBrush(Color.FromArgb(0x22, 0x0E, 0xA5, 0xE9)) : Brushes.Transparent, Cursor = Cursors.Hand, CornerRadius = new CornerRadius(8), Margin = new Thickness(4, 0, 4, 0) };
                var ses = s;
                host.MouseLeftButtonUp += (o, e) => { selected = ses; FillList(); };
                rows.Children.Add(host);
            }
            list.Children.Add(Ui.Card(rows, new Thickness(0)));
            ShowDetail(selected);
        }

        static string When(DateTime t) { return (t.Date == DateTime.Today ? "Aujourd'hui" : t.Date == DateTime.Today.AddDays(-1) ? "Hier" : t.ToString("ddd d MMM", Fr)) + " à " + t.ToString("HH:mm"); }
        static string Dur(TimeSpan d) { return d.TotalHours >= 1 ? (int)d.TotalHours + " h " + d.Minutes.ToString("00") : Math.Max(1, (int)d.TotalMinutes) + " min"; }

        void ShowDetail(GSession s)
        {
            detail.Children.Clear();
            var r = GameNet.Judge(s);
            var col = r.Level == 2 ? Red : r.Level == 1 ? Amber : Green;
            // verdict
            var vp = new StackPanel();
            var top = new DockPanel();
            var del = Ui.Button("Link", Ui.Icon("", 12, "FaintText"), () => { GameNet.Delete(s); sessions = null; selected = null; FillList(); });
            del.ToolTip = "Effacer ce rapport"; del.IsEnabled = !still;
            DockPanel.SetDock(del, Dock.Right); top.Children.Add(del);
            var per = Ui.Text(s.Game + " · " + When(s.Start) + " · " + Dur(s.Length), 11.5, FontWeights.Normal, "FaintText", new Thickness(10, 3, 10, 0)); DockPanel.SetDock(per, Dock.Right); top.Children.Add(per);
            var dot = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(col), Margin = new Thickness(0, 1, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(dot, Dock.Left); top.Children.Add(dot);
            var title = Ui.Text(r.Title, 16, FontWeights.SemiBold, "Text", new Thickness(0)); title.Foreground = new SolidColorBrush(col);
            top.Children.Add(title);
            vp.Children.Add(top);
            var txt = Ui.Text(r.Text, 13, FontWeights.Normal, "SubText", new Thickness(20, 6, 0, 0)); txt.TextWrapping = TextWrapping.Wrap;
            vp.Children.Add(txt);
            if (s.TargetNote.Length > 0 || s.Server.Length > 0)
                vp.Children.Add(Ui.Text("Serveur : " + (s.Server.Length > 0 ? s.Server : "inconnu") + (s.TargetNote.Length > 0 ? " — " + s.TargetNote : ""), 11.5, FontWeights.Normal, "FaintText", new Thickness(20, 6, 0, 0)) as UIElement);
            var vc = Ui.Card(vp, new Thickness(18, 14, 18, 14)); vc.Margin = new Thickness(0, 12, 0, 0);
            if (r.Level == 2) { vc.BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, Red.R, Red.G, Red.B)); vc.BorderThickness = new Thickness(1); }
            detail.Children.Add(vc);

            // chiffres
            TextBlock a1, a2, b1, b2, c1, c2, d1, d2;
            var tiles = new UniformGrid { Rows = 1, Margin = new Thickness(0, 12, -10, 0) };
            tiles.Children.Add(Tile("", "Ta box", BoxC, out a1, out a2));
            tiles.Children.Add(Tile("", "Internet", NetC, out b1, out b2));
            tiles.Children.Add(Tile("", s.TargetIsHop ? "Avant le serveur" : "Serveur du jeu", SrvC, out c1, out c2));
            tiles.Children.Add(Tile("", "Pics de lag", Amber, out d1, out d2));
            Fill(a1, a2, s.Box, false); Fill(b1, b2, s.Net, false); Fill(c1, c2, s.Srv, true);
            d1.Text = s.Spikes.Count.ToString();
            d2.Text = s.Spikes.Count == 0 ? "aucun" : r.LoadedSpikes + " avec la connexion chargée";
            detail.Children.Add(tiles);

            // courbe de toute la partie
            var cp = new StackPanel();
            cp.Children.Add(ChartHead("Toute la partie"));
            var ch = new LineChart { Unit = "ms", MinY = 0, Step = 20, Height = 170, Margin = new Thickness(0, 10, 0, 0) };
            SetChart(ch, s, 0, s.Box.Count);
            cp.Children.Add(ch);
            var cc = Ui.Card(cp, new Thickness(18, 14, 18, 10)); cc.Margin = new Thickness(0, 12, 0, 0);
            detail.Children.Add(cc);

            // pics
            if (s.Spikes.Count > 0)
            {
                var g = new Grid { Margin = new Thickness(18, 10, 18, 10) };
                double[] w = { 90, 70, 110, 130, 110, -1 };
                foreach (var x in w) g.ColumnDefinitions.Add(new ColumnDefinition { Width = x < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(x) });
                string[] heads = { "Heure", "Durée", "Pire", "D'où", "Connexion", "Ce qui chargeait" };
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (int c = 0; c < heads.Length; c++) { var t = Ui.Text(heads[c], 11.5, FontWeights.SemiBold, "FaintText", new Thickness(0, 0, 8, 6)); Grid.SetColumn(t, c); g.Children.Add(t); }
                int row = 0;
                var worst = s.Spikes.OrderByDescending(x => x.Lost ? 100000 + x.Seconds : x.Ms).Take(15).OrderBy(x => x.At).ToList();
                foreach (var p in worst)
                {
                    row++;
                    g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    string where = p.Where == "box" ? "chez toi (box)" : p.Where == "ligne" ? "ta ligne" : s.TargetIsHop ? "trajet / serveur" : "le serveur";
                    string[] cells = {
                        s.Start.AddSeconds(p.At).ToString("HH:mm:ss"),
                        p.Seconds + " s",
                        p.Lost ? (p.Ms > 0 ? Quality.Ms(p.Ms) + " + pertes" : "paquets perdus") : Quality.Ms(p.Ms),
                        where,
                        Traffic.Rate(p.Load),
                        p.Procs.Count > 0 ? string.Join(", ", p.Procs) : "—" };
                    for (int c = 0; c < cells.Length; c++)
                    {
                        var t = Ui.Text(cells[c], 12.5, FontWeights.Normal, c == 0 ? "Text" : "SubText", new Thickness(0, 3, 8, 3));
                        t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis;
                        if (c == 2 && p.Lost) t.Foreground = new SolidColorBrush(Red);
                        if (c == 3) t.Foreground = new SolidColorBrush(p.Where == "serveur" ? SrvC : p.Where == "box" ? Red : Amber);
                        Grid.SetRow(t, row); Grid.SetColumn(t, c); g.Children.Add(t);
                    }
                }
                var head = Ui.Text(s.Spikes.Count > worst.Count ? "Les " + worst.Count + " pires pics sur " + s.Spikes.Count : "Les pics", 13, FontWeights.SemiBold, "Text", new Thickness(18, 12, 18, 0));
                var sp = new StackPanel(); sp.Children.Add(head); sp.Children.Add(g);
                var pc = Ui.Card(sp, new Thickness(0)); pc.Margin = new Thickness(0, 12, 0, 0);
                detail.Children.Add(pc);
            }
        }

        // ------------------------------------------------------------ trajet

        UIElement BuildRoute()
        {
            var sp = new StackPanel();
            var row = new DockPanel();
            routeBtn = Ui.Button("Primary", Ui.IconLabel("", "Tracer le trajet"), StartRoute);
            routeBtn.IsEnabled = !still; DockPanel.SetDock(routeBtn, Dock.Right); routeBtn.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(routeBtn);
            routeBox = new TextBox { Tag = "adresse du serveur ou nom (ex. 51.89.12.34)", Margin = new Thickness(0, 0, 10, 0) };
            routeBox.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            routeBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) StartRoute(); };
            row.Children.Add(routeBox);
            sp.Children.Add(row);
            var why = Ui.Text("Environ 15 secondes. Trouve chaque relais entre toi et le serveur, puis les pingue chacun une dizaine de fois : on voit où les paquets commencent à se perdre (chez toi, chez ton opérateur, en chemin ou chez l'hébergeur du serveur).", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 8, 0, 0));
            why.TextWrapping = TextWrapping.Wrap;
            sp.Children.Add(why);
            routeStatus = Ui.Text("", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 10, 0, 0));
            sp.Children.Add(routeStatus);
            routeVerdict = new Border();
            sp.Children.Add(routeVerdict);
            routeHops = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            sp.Children.Add(routeHops);
            return Ui.Card(sp, new Thickness(18, 14, 18, 14));
        }

        void StartRoute()
        {
            if (still || routing) return;
            var host = GameNet.CleanAddress(routeBox.Text);
            if (host.Length == 0) { routeStatus.Text = "Donne l'adresse du serveur."; return; }
            routing = true; routeCancel = false; routeBtn.IsEnabled = false;
            routeStatus.Text = "Recherche des relais…"; routeVerdict.Child = null; routeHops.Children.Clear();
            var a = Quality.Adapter ?? Quality.ReadAdapter(false);
            string gw = a != null ? a.Gateway : "";
            System.Threading.Tasks.Task.Run(() => Route.Trace(host, 10, gw, (hops, round) =>
            {
                var copy = hops.Select(h => { lock (h) return new Hop { N = h.N, Ip = h.Ip, Sent = h.Sent, Lost = h.Lost, Sum = h.Sum, Min = h.Min, Max = h.Max, Zone = h.Zone }; }).ToList();
                Dispatcher.BeginInvoke(new Action(() => { routeStatus.Text = round == 0 ? copy.Count + " relais trouvés, mesure en cours…" : "Mesure en cours… tour " + round + " sur 10"; ShowHops(copy, false); }));
            }, () => routeCancel)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                routing = false; routeBtn.IsEnabled = true;
                if (t.IsFaulted) { routeStatus.Text = "Impossible : " + t.Exception.InnerException.Message; return; }
                routeStatus.Text = "Mesuré à " + DateTime.Now.ToString("HH:mm") + " vers " + host + ".";
                ShowHops(t.Result, true);
            })));
        }

        void ShowHops(List<Hop> hops, bool done)
        {
            RouteVerdict v = done ? Route.Judge(hops) : null;
            if (v != null)
            {
                var col = v.Level == 2 ? Red : v.Level == 1 ? Amber : Green;
                var p = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
                var top = new StackPanel { Orientation = Orientation.Horizontal };
                top.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(col), Margin = new Thickness(0, 1, 10, 0), VerticalAlignment = VerticalAlignment.Center });
                var tt = Ui.Text(v.Title, 15, FontWeights.SemiBold, "Text", new Thickness(0)); tt.Foreground = new SolidColorBrush(col);
                top.Children.Add(tt);
                p.Children.Add(top);
                var tx = Ui.Text(v.Text, 13, FontWeights.Normal, "SubText", new Thickness(20, 4, 0, 0)); tx.TextWrapping = TextWrapping.Wrap;
                p.Children.Add(tx);
                routeVerdict.Child = p;
            }
            routeHops.Children.Clear();
            if (hops.Count == 0) return;
            var g = new Grid();
            double[] w = { 34, 230, 130, 80, 80, 110, -1 };
            foreach (var x in w) g.ColumnDefinitions.Add(new ColumnDefinition { Width = x < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(x) });
            string[] heads = { "N°", "Relais", "Où", "Pertes", "Moyenne", "Min – max", "" };
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int c = 0; c < heads.Length; c++) { var t = Ui.Text(heads[c], 11.5, FontWeights.SemiBold, "FaintText", new Thickness(0, 0, 8, 6)); Grid.SetColumn(t, c); g.Children.Add(t); }
            double maxAvg = Math.Max(20, hops.Where(h => h.Avg >= 0).Select(h => h.Avg).DefaultIfEmpty(0).Max());
            int r = 0;
            foreach (var h in hops)
            {
                r++;
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                bool bad = v != null && v.BadFrom > 0 && h.N >= v.BadFrom && h.Ip != null;
                string[] cells = {
                    h.N.ToString(),
                    h.Ip == null ? "ne répond pas" : Traffic.Host(h.Ip) + (Traffic.Host(h.Ip) != h.Ip ? "  " + h.Ip : ""),
                    h.Zone,
                    h.Ip == null || h.Sent == 0 ? "—" : Quality.Pct(h.Loss),
                    h.Avg < 0 ? "—" : Quality.Ms(h.Avg),
                    h.Avg < 0 ? "" : Math.Round(h.Min) + " – " + Math.Round(h.Max) + " ms" };
                for (int c = 0; c < cells.Length; c++)
                {
                    var t = Ui.Text(cells[c], 12.5, FontWeights.Normal, c == 1 ? "Text" : "SubText", new Thickness(0, 3, 8, 3));
                    t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis;
                    if (h.Ip == null && c == 1) t.SetResourceReference(TextBlock.ForegroundProperty, "FaintText");
                    if (c == 3 && h.Sent > 0 && h.Loss >= 2) t.Foreground = new SolidColorBrush(bad ? Red : Amber);
                    Grid.SetRow(t, r); Grid.SetColumn(t, c); g.Children.Add(t);
                }
                if (h.Avg >= 0)
                {
                    var bar = new Border { Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                        Width = Math.Max(4, 160 * h.Avg / maxAvg), Background = new SolidColorBrush(bad ? Red : h.Zone == "Serveur" ? SrvC : NetC) };
                    Grid.SetRow(bar, r); Grid.SetColumn(bar, 6); g.Children.Add(bar);
                }
            }
            routeHops.Children.Add(g);
        }

        // ------------------------------------------------------------ rendus

        /// <summary>Rendus : 0 = état réel, 1 = exemple (partie en cours, rapports, trajet).</summary>
        public void Demo(int i)
        {
            if (i == 0) { demoLive = null; Refresh(); return; }
            var rnd = new Random(11);
            var now = DateTime.Now;
            Func<string, string, DateTime, int, bool, GSession> make = (game, server, start, minutes, bad) =>
            {
                var s = new GSession { Game = game, Server = server, Target = server, Start = start, TargetNote = "adresse donnée à la main" };
                for (int k = 0; k < minutes * 60; k++)
                {
                    int box = 1 + rnd.Next(2), net = 14 + rnd.Next(4), srv = 31 + rnd.Next(6), load = 40 + rnd.Next(30);
                    bool dl = bad && k % 600 > 420 && k % 600 < 470;
                    if (dl) { load = 5200 + rnd.Next(800); net += 60 + rnd.Next(80); srv = net + 18; }
                    if (bad && k % 433 == 200) srv = -1;
                    GameNet.Add(s, box, net, srv, load, dl ? new List<string> { "Steam " + Traffic.Rate((4.8 + rnd.NextDouble()) * 1048576) } : new List<string>());
                }
                return s;
            };
            sessions = new List<GSession>
            {
                make("Rust", "51.89.12.34", now.AddHours(-1).AddMinutes(-52), 38, true),
                make("Counter-Strike 2", "155.133.248.39", now.AddDays(-1).AddHours(-3), 51, false),
                make("Valheim", "192.168.1.20", now.AddDays(-2).AddHours(-1), 24, false),
            };
            selected = sessions[0];
            demoLive = make("Rust", "51.89.12.34", now.AddMinutes(-6), 6, false);
            demoLive.TargetIsHop = true; demoLive.TargetNote = "le serveur ne répond pas aux pings : on mesure le dernier relais avant lui, be-gra-ovh.net (relais n° 9)";
            routeBox.Text = "51.89.12.34";
            demoHops = new List<Hop>();
            string[] ips = { "192.168.1.254", "10.24.0.1", "80.10.237.205", "193.252.137.78", "193.251.133.1", "62.115.42.118", "62.115.120.8", "91.121.215.212", "178.32.135.98", "51.89.12.34" };
            for (int k = 0; k < ips.Length; k++)
            {
                var h = new Hop { N = k + 1, Ip = k == 4 ? null : ips[k], Sent = 10 };
                double baseMs = new[] { 1, 6, 8, 9, 0, 14, 22, 24, 25, 26 }[k];
                h.Lost = k == 3 ? 4 : k >= 7 ? (k == 9 ? 3 : 2) : 0;
                for (int j = 0; j < 10 - h.Lost; j++) { double m = baseMs + rnd.Next(3); h.Sum += m; h.Min = Math.Min(h.Min, m); h.Max = Math.Max(h.Max, m); }
                if (h.Ip == null) h.Sent = 0;
                demoHops.Add(h);
            }
            Route.Zones(demoHops, ips[9], ips[0]);
            routeStatus.Text = "Mesuré à " + now.ToString("HH:mm") + " vers 51.89.12.34.";
            ShowHops(demoHops, true);
            Refresh();
        }
    }
}
