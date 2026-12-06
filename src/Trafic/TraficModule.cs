using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using MyDashboard.MonPcApp;

namespace MyDashboard.TraficApp
{
    /// <summary>« Trafic réseau » : qui utilise la connexion, en direct, et ce qui a chargé pendant les parties.</summary>
    public class TraficModule : Module
    {
        TraficPage page;
        public override string Id { get { return "trafic"; } }
        public override string Title { get { return "Trafic réseau"; } }
        public override string Blurb { get { return "Qui utilise ta connexion, en direct, et ce qui a chargé pendant tes parties."; } }
        public override string Glyph { get { return ""; } }
        public override Color[] Colors { get { return new[] { Modules.C("#0369A1"), Modules.C("#0EA5E9"), Modules.C("#38BDF8") }; } }
        protected override FrameworkElement Build() { page = new TraficPage(Shell.Current.Still); return page; }
        public override void OnShown() { page.Shown(); }
        public override void OnHidden() { if (page != null) page.Hidden(); }
        /// <summary>Rendus : 0 programmes, 1 qualité (état réel), 2 qualité exemple Wi-Fi, 3 qualité exemple ligne qui coupe, 4 en partie (réel), 5 en partie (exemple).</summary>
        public override void SelectTab(int i) { var v = View; if (i >= 4) { page.Select(2); page.GameTab.Demo(i - 4); return; } page.Select(i == 0 ? 0 : 1); if (i > 0) page.QualTab.Demo(i - 1); }

        public TraficModule()
        {
            // surveillance allumée lors de la dernière session : elle reprend au lancement de MyDashboard
            if (Traffic.Settings.Enabled && Application.Current != null)
                Application.Current.Dispatcher.BeginInvoke(new Action(() => { if (Shell.Current != null && !Shell.Current.Still) Traffic.Start(); }), DispatcherPriority.ApplicationIdle);
            if (Quality.Settings.Enabled && Application.Current != null)
                Application.Current.Dispatcher.BeginInvoke(new Action(() => { if (Shell.Current != null && !Shell.Current.Still) Quality.Start(); }), DispatcherPriority.ApplicationIdle);
            if (GameNet.Settings.Enabled && Application.Current != null)
                Application.Current.Dispatcher.BeginInvoke(new Action(() => { if (Shell.Current != null && !Shell.Current.Still) GameNet.Start(); }), DispatcherPriority.ApplicationIdle);
        }

        public override HomeStatus GetHomeStatus()
        {
            if (Quality.Running && Quality.RunUntil == DateTime.MaxValue)
            {
                var cuts = Quality.Outages.Count(o => o.Start >= DateTime.Now.AddHours(-24));
                if (cuts > 0) return new HomeStatus(cuts + " coupure" + (cuts > 1 ? "s" : "") + " de connexion en 24 h", HomeStatus.Tone.Warn);
            }
            if (!Traffic.Settings.Enabled) return new HomeStatus("Surveillance éteinte", HomeStatus.Tone.Neutral);
            if (Traffic.PausedFor != null) return new HomeStatus("En pause pendant le jeu", HomeStatus.Tone.Neutral);
            var s = Traffic.Latest;
            return new HomeStatus(s == null ? "Surveillance allumée" : "↓ " + Traffic.Rate(s.Down) + "  ↑ " + Traffic.Rate(s.Up), HomeStatus.Tone.Good);
        }
    }

    public class TraficPage : Grid
    {
        readonly bool still;
        readonly StackPanel content = new StackPanel { Margin = new Thickness(0, 0, 10, 16) };
        readonly StackPanel progView = new StackPanel();
        public QualityView QualTab;
        public GameView GameTab;
        RadioButton tabProg, tabQual, tabGame;
        int tab;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        bool working;
        CheckBox onToggle, pauseToggle;
        TextBlock status, downV, upV, downS, upS, countV, countS;
        LineChart chart;
        StackPanel rows, games;
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        static readonly Color DownC = Modules.C("#22D3EE"), UpC = Modules.C("#A78BFA");

        public TraficPage(bool still)
        {
            this.still = still;
            System.Windows.Documents.TextElement.SetFontFamily(this, (FontFamily)Application.Current.FindResource("Ui"));
            var outer = new DockPanel { Margin = new Thickness(28, 22, 18, 0) };
            Children.Add(outer);
            QualTab = new QualityView(still) { Margin = new Thickness(0, 0, 10, 16), Visibility = Visibility.Collapsed };
            var host = new Grid();
            GameTab = new GameView(still) { Margin = new Thickness(0, 0, 10, 16), Visibility = Visibility.Collapsed };
            host.Children.Add(content); host.Children.Add(QualTab); host.Children.Add(GameTab);
            var scroll = new ScrollViewer { Content = host, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

            // ---------- en-tête
            var head = new DockPanel { Margin = new Thickness(0, 0, 10, 16) };
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            tabProg = Seg("", "Programmes", true); tabQual = Seg("", "Qualité de connexion", false);
            tabGame = Seg("", "En partie", false);
            tabs.Children.Add(tabProg); tabs.Children.Add(tabQual); tabs.Children.Add(tabGame);
            tabProg.Checked += (s, e) => Select(0); tabQual.Checked += (s, e) => Select(1); tabGame.Checked += (s, e) => Select(2);
            DockPanel.SetDock(tabs, Dock.Right); head.Children.Add(tabs);
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(Ui.GlyphTile("", 42, 20, 13, new[] { Modules.C("#0EA5E9"), Modules.C("#6366F1"), Modules.C("#22D3EE") }));
            var tt = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            tt.Children.Add(Ui.Text("Trafic réseau", 22, FontWeights.Bold, "Text", new Thickness(0)));
            tt.Children.Add(Ui.Text("Qui utilise ta connexion, en direct", 12, FontWeights.Normal, "FaintText", new Thickness(0, -2, 0, 0)));
            titleRow.Children.Add(tt);
            head.Children.Add(titleRow);
            DockPanel.SetDock(head, Dock.Top); outer.Children.Add(head);
            outer.Children.Add(scroll);

            // ---------- commandes
            var ctl = new StackPanel();
            onToggle = Ui.Toggle("Surveiller ma connexion", Traffic.Settings.Enabled, on => SetEnabled(on));
            onToggle.IsEnabled = !still;
            ctl.Children.Add(onToggle);
            pauseToggle = Ui.Toggle("Se mettre en pause pendant les jeux plein écran (prudence anti-triche)", Traffic.Settings.PauseInGames, on => { Traffic.Settings.PauseInGames = on; Traffic.SaveSettings(); Refresh(); });
            pauseToggle.Margin = new Thickness(0, 10, 0, 0);
            pauseToggle.IsEnabled = !still;
            ctl.Children.Add(pauseToggle);
            var why = Ui.Text("MyDashboard lit seulement les compteurs réseau de Windows, comme le Gestionnaire des tâches : il ne touche pas aux jeux, n'installe aucun pilote et ne bloque rien. "
                + "La pause pendant les jeux évite tout doute avec les anti-triche ; enlève-la pour voir ce qui charge pendant tes parties.", 12, FontWeights.Normal, "FaintText", new Thickness(0, 10, 0, 0));
            why.TextWrapping = TextWrapping.Wrap;
            ctl.Children.Add(why);
            status = Ui.Text("", 13, FontWeights.SemiBold, "SubText", new Thickness(0, 12, 0, 0));
            ctl.Children.Add(status);
            content.Children.Add(Ui.Card(ctl, new Thickness(18, 14, 18, 14)));

            // ---------- en direct
            var tiles = new UniformGrid { Rows = 1, Margin = new Thickness(0, 12, -10, 0) };
            tiles.Children.Add(Tile("", "Réception", DownC, out downV, out downS));
            tiles.Children.Add(Tile("", "Envoi", UpC, out upV, out upS));
            tiles.Children.Add(Tile("", "Programmes connectés", Modules.C("#0EA5E9"), out countV, out countS));
            content.Children.Add(tiles);

            var cp = new StackPanel();
            var ch = new DockPanel();
            var legend = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(legend, Dock.Right);
            foreach (var l in new[] { new { N = "Réception", C = DownC }, new { N = "Envoi", C = UpC } })
            {
                legend.Children.Add(new Border { Width = 12, Height = 3, CornerRadius = new CornerRadius(1.5), Background = new SolidColorBrush(l.C), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 1, 6, 0) });
                legend.Children.Add(Ui.Text(l.N, 11.5, FontWeights.Normal, "SubText", new Thickness(0)));
            }
            ch.Children.Add(legend);
            ch.Children.Add(Ui.Text("Les 2 dernières minutes", 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            cp.Children.Add(ch);
            chart = new LineChart { Unit = "Mo/s", MinY = 0, Step = 1, Height = 170, Margin = new Thickness(0, 10, 0, 0) };
            cp.Children.Add(chart);
            var cc = Ui.Card(cp, new Thickness(18, 14, 18, 10)); cc.Margin = new Thickness(0, 12, 0, 0);
            content.Children.Add(cc);

            content.Children.Add(Ui.Text("PROGRAMMES", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(4, 18, 0, 8)));
            rows = new StackPanel();
            content.Children.Add(Ui.Card(rows, new Thickness(0, 4, 0, 4)));

            content.Children.Add(Ui.Text("PENDANT TES PARTIES", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(4, 18, 0, 8)));
            games = new StackPanel();
            content.Children.Add(games);

            var off = Ui.Button("Link", Ui.IconLabel("", "Retirer l'autorisation (supprime la tâche du lecteur)"), Deactivate);
            off.HorizontalAlignment = HorizontalAlignment.Left; off.Margin = new Thickness(0, 14, 0, 0);
            off.IsEnabled = !still;
            content.Children.Add(off);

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

        static RadioButton Seg(string glyph, string text, bool on)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = glyph, FontFamily = (FontFamily)Application.Current.FindResource("Glyph"), FontSize = 12, Margin = new Thickness(0, 1, 7, 0) });
            sp.Children.Add(new TextBlock { Text = text });
            var rb = new RadioButton { GroupName = "trafic-tab", Content = sp, IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
            rb.SetResourceReference(FrameworkElement.StyleProperty, "Seg");
            return rb;
        }

        public void Select(int t)
        {
            tab = t;
            content.Visibility = t == 0 ? Visibility.Visible : Visibility.Collapsed;
            QualTab.Visibility = t == 1 ? Visibility.Visible : Visibility.Collapsed;
            GameTab.Visibility = t == 2 ? Visibility.Visible : Visibility.Collapsed;
            var rb = t == 0 ? tabProg : t == 1 ? tabQual : tabGame;
            if (rb.IsChecked != true) rb.IsChecked = true;
            if (t == 1) QualTab.Shown(); else QualTab.Hidden();
            if (t == 2) GameTab.Shown(); else GameTab.Hidden();
        }

        public void Shown()
        {
            if (tab == 1) QualTab.Shown();
            if (tab == 2) GameTab.Shown();
            if (still)
            {
                // rendu de vérification : une lecture directe si le lecteur est autorisé
                if (Traffic.Settings.Enabled && Traffic.TaskReady())
                    for (int i = 0; i < 24 && (Traffic.Latest == null || Traffic.Latest.Procs.Count == 0 || i < 8); i++)
                    {
                        var x = Traffic.Pull(); if (x != null) Traffic.Latest = x;
                        if (x != null) lock (Traffic.History) Traffic.History.Add(new[] { (double)i, x.Down, x.Up });
                        System.Threading.Thread.Sleep(500);
                    }
                Refresh();
                return;
            }
            Refresh();
            timer.Start();
        }

        public void Hidden() { timer.Stop(); QualTab.Hidden(); GameTab.Hidden(); }

        void SetEnabled(bool on)
        {
            if (still || working) return;
            if (!on)
            {
                Traffic.Settings.Enabled = false; Traffic.SaveSettings();
                Traffic.Stop();
                Refresh();
                return;
            }
            working = true;
            Task.Run(() => Traffic.TaskReady()).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (t.Result) { working = false; Enable(); return; }
                // première fois : Windows demande l'accord pour créer la tâche du lecteur
                Process p;
                try { p = Process.Start(new ProcessStartInfo(Updater.ExePath, Traffic.ActivateFlag) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }); }
                catch (Win32Exception) { working = false; onToggle.IsChecked = false; Shell.Current.Toast("Accord de Windows refusé : surveillance pas allumée", ""); return; }
                catch (Exception ex) { working = false; onToggle.IsChecked = false; MessageBox.Show(Window.GetWindow(this), ex.Message, "Trafic réseau"); return; }
                Task.Run(() => { p.WaitForExit(60000); return p.HasExited ? p.ExitCode : -1; }).ContinueWith(t2 => Dispatcher.BeginInvoke(new Action(() =>
                {
                    working = false;
                    if (t2.Result == 0) Enable();
                    else { onToggle.IsChecked = false; Shell.Current.Toast("Le lecteur réseau n'a pas pu être préparé", "Détails dans le journal des erreurs."); }
                })));
            })));
        }

        void Enable()
        {
            Traffic.Settings.Enabled = true; Traffic.SaveSettings();
            Traffic.Start();
            Shell.Current.Toast("Surveillance allumée", "");
            Refresh();
        }

        void Deactivate()
        {
            if (still) return;
            Traffic.Settings.Enabled = false; Traffic.SaveSettings();
            Traffic.Stop();
            onToggle.IsChecked = false;
            Process p;
            try { p = Process.Start(new ProcessStartInfo(Updater.ExePath, Traffic.DeactivateFlag) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }); }
            catch (Win32Exception) { Shell.Current.Toast("Accord de Windows refusé", ""); return; }
            catch { return; }
            Task.Run(() => { p.WaitForExit(60000); return p.HasExited ? p.ExitCode : -1; }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                Shell.Current.Toast(t.Result == 0 ? "Autorisation retirée" : "Tâche pas supprimée", ""))));
            Refresh();
        }

        // =============================================================== affichage

        void Refresh()
        {
            var s = Traffic.Latest;
            bool on = Traffic.Settings.Enabled;
            pauseToggle.Visibility = Visibility.Visible;
            if (!on) { status.Text = "Surveillance éteinte : rien ne tourne."; status.Foreground = Ui.Res("SubText"); }
            else if (Traffic.PausedFor != null) { status.Text = "En pause : « " + Traffic.PausedFor + " » est en plein écran."; status.Foreground = new SolidColorBrush(Modules.C("#FBBF24")); }
            else if (s == null) { status.Text = "Démarrage du lecteur…"; status.Foreground = Ui.Res("SubText"); }
            else if (s.Error != null) { status.Text = "Le lecteur a un souci : " + s.Error; status.Foreground = new SolidColorBrush(Modules.C("#F87171")); }
            else
            {
                var g = Traffic.CurrentGame;
                status.Text = "● En cours depuis " + s.Since.ToString("HH:mm") + (g != null ? " · partie de « " + g.Game + " » suivie" : "");
                status.Foreground = new SolidColorBrush(Modules.C("#34D399"));
            }

            if (s == null || s.Error != null)
            {
                downV.Text = upV.Text = countV.Text = "—"; downS.Text = upS.Text = countS.Text = " ";
                chart.SetData(new double[0], new List<ChartSeries>());
                rows.Children.Clear();
                rows.Children.Add(Ui.Text(on ? "Les programmes apparaîtront ici dès les premières mesures." : "Allume la surveillance pour voir quels programmes utilisent la connexion.", 13, FontWeights.Normal, "SubText", new Thickness(18, 10, 18, 10)));
            }
            else
            {
                downV.Text = Traffic.Rate(s.Down); downS.Text = Traffic.Size(s.TotDown) + " depuis " + s.Since.ToString("HH:mm");
                upV.Text = Traffic.Rate(s.Up); upS.Text = Traffic.Size(s.TotUp) + " depuis " + s.Since.ToString("HH:mm");
                int active = s.Procs.Count(p => p.Down + p.Up > 512);
                countV.Text = active.ToString(); countS.Text = s.Procs.Count + " vus depuis le début";
                // courbe des 2 dernières minutes
                double[][] h;
                lock (Traffic.History) h = Traffic.History.ToArray();
                if (h.Length > 0)
                {
                    double t0 = h[0][0];
                    var x = h.Select(v => v[0] - t0).ToArray();
                    var dn = h.Select(v => v[1] / 1048576).ToArray();
                    var up = h.Select(v => v[2] / 1048576).ToArray();
                    double max = Math.Max(dn.Max(), up.Max());
                    chart.Step = max <= 0.4 ? 0.1 : max <= 2 ? 0.5 : max <= 8 ? 2 : max <= 40 ? 10 : 25;
                    chart.MaxY = chart.Step * 4;
                    chart.SetData(x, new List<ChartSeries> { new ChartSeries { Name = "Réception", Color = DownC, Values = dn }, new ChartSeries { Name = "Envoi", Color = UpC, Values = up } });
                }
                FillRows(s);
            }
            FillGames();
        }

        void FillRows(NetSnapshot s)
        {
            rows.Children.Clear();
            var g = new Grid { Margin = new Thickness(18, 6, 18, 4) };
            double[] widths = { -1, 92, 92, 100, 100, 220 };
            foreach (var w in widths) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
            string[] heads = { "Programme", "↓ reçu/s", "↑ envoyé/s", "Total reçu", "Total envoyé", "Vers (serveur principal)" };
            int r = 0;
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int c = 0; c < heads.Length; c++) { var t = Ui.Text(heads[c], 11.5, FontWeights.SemiBold, "FaintText", new Thickness(0, 0, 8, 6)); Grid.SetColumn(t, c); g.Children.Add(t); }
            var list = s.Procs.OrderByDescending(p => p.Down + p.Up).ThenByDescending(p => p.TotDown + p.TotUp).Take(16).ToList();
            foreach (var p in list)
            {
                r++;
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                bool live = p.Down + p.Up > 512;
                var name = new StackPanel { Margin = new Thickness(0, 4, 8, 4) };
                var n = Ui.Text(p.Label, 13, live ? FontWeights.SemiBold : FontWeights.Normal, live ? "Text" : "SubText", new Thickness(0)); n.TextTrimming = TextTrimming.CharacterEllipsis;
                name.Children.Add(n);
                if (!string.Equals(p.Label, p.Name, StringComparison.OrdinalIgnoreCase)) { var e = Ui.Text(p.Name + ".exe", 11, FontWeights.Normal, "FaintText", new Thickness(0)); name.Children.Add(e); }
                Grid.SetRow(name, r); g.Children.Add(name);
                Action<int, string, string, Brush> cell = (col, txt, key, br) =>
                {
                    var t = Ui.Text(txt, 12.5, FontWeights.Normal, key, new Thickness(0, 4, 8, 4)); t.VerticalAlignment = VerticalAlignment.Center;
                    if (br != null) t.Foreground = br;
                    t.TextTrimming = TextTrimming.CharacterEllipsis;
                    Grid.SetRow(t, r); Grid.SetColumn(t, col); g.Children.Add(t);
                };
                cell(1, p.Down > 512 ? Traffic.Rate(p.Down) : "—", "Text", p.Down > 1048576 ? new SolidColorBrush(DownC) : null);
                cell(2, p.Up > 512 ? Traffic.Rate(p.Up) : "—", "Text", p.Up > 1048576 ? new SolidColorBrush(UpC) : null);
                cell(3, Traffic.Size(p.TotDown), "SubText", null);
                cell(4, Traffic.Size(p.TotUp), "SubText", null);
                var rm = p.Remotes.FirstOrDefault();
                cell(5, rm == null ? "" : Traffic.Host(rm.Ip) + (rm.Port == 443 || rm.Port == 80 ? "" : " : " + rm.Port), "SubText", null);
            }
            rows.Children.Add(g);
        }

        void FillGames()
        {
            games.Children.Clear();
            var logs = Traffic.GameLogs();
            if (logs.Count == 0)
            {
                var t = Ui.Text(Traffic.Settings.PauseInGames
                    ? "Rien ici tant que la pause pendant les jeux est allumée. Enlève-la pour savoir quels programmes chargent pendant que tu joues (mises à jour, OneDrive, navigateur…)."
                    : "Joue une partie de plus de 2 minutes avec la surveillance allumée : tu verras ici ce que les autres programmes ont fait sur ta connexion pendant ce temps.", 13, FontWeights.Normal, "SubText", new Thickness(0));
                t.TextWrapping = TextWrapping.Wrap;
                games.Children.Add(Ui.Card(t, new Thickness(18, 14, 18, 14)));
                return;
            }
            var inner = new StackPanel();
            foreach (var l in logs.Take(10))
            {
                var p = new StackPanel { Margin = new Thickness(18, 12, 18, 12) };
                var top = new DockPanel();
                long others = l.Others.Sum(o => o.TotDown + o.TotUp);
                bool heavy = l.Others.Any(o => o.TotDown + o.TotUp > 200L << 20 || o.Down > 2 << 20);
                var badge = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 2, 8, 3), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                    Background = new SolidColorBrush(heavy ? Color.FromArgb(0x26, 0xFB, 0xBF, 0x24) : Color.FromArgb(0x26, 0x34, 0xD3, 0x99)),
                    Child = new TextBlock { Text = heavy ? "Ça a chargé à côté" : "Connexion tranquille", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(heavy ? Modules.C("#FBBF24") : Modules.C("#34D399")) } };
                DockPanel.SetDock(badge, Dock.Right);
                top.Children.Add(badge);
                string when = (l.Start.Date == DateTime.Today ? "Aujourd'hui" : l.Start.ToString("ddd d MMM", Fr)) + " " + l.Start.ToString("HH:mm") + "–" + l.End.ToString("HH:mm");
                top.Children.Add(Ui.Text(l.Game + "  ·  " + when, 14, FontWeights.SemiBold, "Text", new Thickness(0)));
                p.Children.Add(top);
                p.Children.Add(Ui.Text("Le jeu : " + Traffic.Size(l.GameDown) + " reçus, " + Traffic.Size(l.GameUp) + " envoyés  ·  les autres programmes : " + Traffic.Size(others), 12, FontWeights.Normal, "SubText", new Thickness(0, 3, 0, 0)));
                foreach (var o in l.Others.Take(4))
                    p.Children.Add(Ui.Text("•  " + o.Label + " : " + Traffic.Size(o.TotDown) + " reçus, " + Traffic.Size(o.TotUp) + " envoyés (pic " + Traffic.Rate(Math.Max(o.Down, o.Up)) + ")", 12, FontWeights.Normal, "FaintText", new Thickness(0, 3, 0, 0)));
                if (inner.Children.Count > 0) { var b = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = p }; b.SetResourceReference(Border.BorderBrushProperty, "Line"); inner.Children.Add(b); }
                else inner.Children.Add(p);
            }
            games.Children.Add(Ui.Card(inner, new Thickness(0)));
        }
    }
}
