using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.MonPcApp
{
    /// <summary>« Mon PC » : la fiche complète du PC (façon Speccy), avec mesures en direct et conseils.</summary>
    public class MonPcModule : Module
    {
        MonPcPage page;
        public override string Id { get { return "monpc"; } }
        public override string Title { get { return "Mon PC"; } }
        public override string Blurb { get { return "Tout ce qu'il y a dans ton PC, pièce par pièce, avec ce qui mérite un coup d'œil."; } }
        public override string Glyph { get { return ""; } }
        public override Color[] Colors { get { return new[] { Modules.C("#4338CA"), Modules.C("#6366F1"), Modules.C("#818CF8") }; } }
        protected override FrameworkElement Build() { page = new MonPcPage(Shell.Current.Still); return page; }
        public override void OnShown() { page.Shown(); }
        public override void OnHidden() { if (page != null) page.Hidden(); }
        /// <summary>Rendus de vérification : 0 = résumé, 1… = sections dans l'ordre.</summary>
        public override void SelectTab(int i) { var v = View; page.Shown(); page.Select(i); }
        public MonPcModule()
        {
            // enregistrement automatique des températures : surveille le jeu au premier plan dès le lancement de MyDashboard
            if (TempRecorder.AutoRecord && Application.Current != null)
                Application.Current.Dispatcher.BeginInvoke(new Action(() => { if (Shell.Current != null && !Shell.Current.Still) TempRecorder.EnsureWatch(); }), DispatcherPriority.ApplicationIdle);
        }
        public override bool Busy { get { return TempRecorder.Recording; } }
        public override string BusyText { get { return "Les températures sont en cours d'enregistrement (Mon PC)."; } }
        public override void Cancel() { TempRecorder.Stop(); }
        // un enregistrement lancé tout seul par le jeu reprend au démarrage (EnsureWatch) ; un enregistrement lancé à la main, non
        public override bool ResumesAfterRestart { get { return TempRecorder.AutoRecord && TempRecorder.CurrentIsAuto; } }
        public override HomeStatus GetHomeStatus()
        {
            if (TempRecorder.Recording) return new HomeStatus("Enregistrement des températures en cours", HomeStatus.Tone.Neutral);
            var p = page;
            if (p != null && p.Report != null)
            {
                int n = p.Report.Advice.Count(a => a.Tone == SpecTone.Fix || a.Tone == SpecTone.Check);
                return n > 0 ? new HomeStatus(n + " point" + (n > 1 ? "s" : "") + " à voir", HomeStatus.Tone.Warn) : new HomeStatus("Rien à signaler", HomeStatus.Tone.Good);
            }
            return new HomeStatus("Pas encore regardé", HomeStatus.Tone.Neutral);
        }
    }

    public class MonPcPage : Grid
    {
        readonly bool still;
        readonly StackPanel content = new StackPanel { Margin = new Thickness(0, 0, 10, 16) };
        readonly ScrollViewer scroll;
        readonly StackPanel nav = new StackPanel();
        readonly TextBlock subtitle;
        readonly Button healthBtn, refreshBtn;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        public SpecReport Report;
        LiveSample live;
        SensorSnapshot sensors;
        bool sensorsActive, activating;
        int current;
        bool loading, sampling, shown;
        static readonly CultureInfo Fr = new CultureInfo("fr-FR");

        // éléments mis à jour en direct
        readonly List<Action> liveUpdaters = new List<Action>();

        static readonly string[] Order = { "summary", "cpu", "board", "ram", "gpu", "screens", "disks", "windows", "network", "devices", "sensors", "track" };

        public MonPcPage(bool still)
        {
            this.still = still;
            System.Windows.Documents.TextElement.SetFontFamily(this, (FontFamily)Application.Current.FindResource("Ui"));
            var main = new Grid { Margin = new Thickness(28, 22, 28, 18) };
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            main.RowDefinitions.Add(new RowDefinition());
            Children.Add(main);

            // ---------- en-tête
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(right, Dock.Right);
            healthBtn = Ui.Button("Ghost", Ui.IconLabel("", "Santé des disques"), ReadDiskHealth);
            healthBtn.ToolTip = "Température, usure et heures d'utilisation des disques. Windows demandera ton accord (droits administrateur).";
            var copy = Ui.Button("Ghost", Ui.IconLabel("", "Copier la fiche"), CopyReport);
            copy.ToolTip = "Toute la fiche en texte, pour demander de l'aide ou vendre une pièce.";
            var save = Ui.Button("Ghost", Ui.IconLabel("", "Enregistrer"), SaveReport);
            refreshBtn = Ui.Button("Ghost", Ui.IconLabel("", "Actualiser"), () => Load());
            foreach (var b in new[] { healthBtn, copy, save, refreshBtn }) { b.Margin = new Thickness(8, 0, 0, 0); right.Children.Add(b); }
            head.Children.Add(right);
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            var tile = Ui.GlyphTile("", 42, 20, 13, new[] { Modules.C("#6366F1"), Modules.C("#8B5CF6"), Modules.C("#06B6D4") });
            titleRow.Children.Add(tile);
            var tt = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            tt.Children.Add(Ui.Text("Mon PC", 22, FontWeights.Bold, "Text", new Thickness(0)));
            subtitle = Ui.Text("Lecture du matériel…", 12, FontWeights.Normal, "FaintText", new Thickness(0, -2, 0, 0));
            subtitle.TextTrimming = TextTrimming.CharacterEllipsis;
            tt.Children.Add(subtitle);
            titleRow.Children.Add(tt);
            head.Children.Add(titleRow);
            main.Children.Add(head);

            // ---------- corps : catégories à gauche, détail à droite
            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
            body.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetRow(body, 1);
            main.Children.Add(body);
            var navScroll = new ScrollViewer { Content = nav, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, 18, 0) };
            body.Children.Add(navScroll);
            scroll = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, -10, 0) };
            Grid.SetColumn(scroll, 1);
            body.Children.Add(scroll);

            timer.Tick += (s, e) => Sample();
        }

        public void Shown()
        {
            shown = true;
            if (Report == null && !loading) Load();
            else if (!still) timer.Start();
        }

        public void Hidden() { shown = false; timer.Stop(); }

        void Load()
        {
            if (loading) return;
            loading = true;
            refreshBtn.IsEnabled = false;
            if (still)
            {
                Report = Specs.Read();
                Makers.Merge(Report, Makers.ReadPeripherals());
                sensorsActive = Sensors.IsActive();
                if (sensorsActive)
                {
                    for (int i = 0; i < 12 && sensors == null; i++) { Sensors.Ping(); sensors = Sensors.Latest(); if (sensors == null) System.Threading.Thread.Sleep(500); }
                }
                live = Specs.Live(Report.BaseMhz, Report.HasNvidia);
                System.Threading.Thread.Sleep(800);
                live = Specs.Live(Report.BaseMhz, Report.HasNvidia);
                loading = false;
                Loaded2();
                return;
            }
            content.Children.Clear();
            content.Children.Add(Ui.Text("Lecture de toutes les pièces du PC… (quelques secondes)", 13, FontWeights.Normal, "SubText", new Thickness(4, 8, 0, 0)));
            Task.Run(() => { var r = Specs.Read(); sensorsActive = Sensors.IsActive(); return r; }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                loading = false;
                refreshBtn.IsEnabled = true;
                if (t.IsFaulted) { content.Children.Clear(); content.Children.Add(Ui.Text("Lecture impossible : " + t.Exception.GetBaseException().Message, 13, FontWeights.Normal, "SubText", new Thickness(4, 8, 0, 0))); return; }
                Report = t.Result;
                Loaded2();
                if (shown) { timer.Start(); Sample(); }
                LoadPeripherals(t.Result);
            })));
        }

        /// <summary>La liste détaillée des périphériques (USB, Bluetooth) prend 15 à 30 s : elle arrive après le reste.</summary>
        void LoadPeripherals(SpecReport r)
        {
            Task.Run(() => Makers.ReadPeripherals()).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (Report != r) return;
                var l = t.IsFaulted ? null : t.Result;
                if (l != null && l.Count > 0) Makers.Merge(r, l);
                else { var s = r["devices"]; var g = s == null ? null : s.Groups.FirstOrDefault(x => x.Title == "Périphériques"); if (g != null) g.Sub = null; }
                if (Order[current] == "devices") { var y = scroll.VerticalOffset; Select(current); scroll.ScrollToVerticalOffset(y); }
            })));
        }

        void Loaded2()
        {
            refreshBtn.IsEnabled = true;
            var parts = new[] { "cpu", "gpu", "ram" }.Select(id => Report[id]).Where(s => s != null && !string.IsNullOrEmpty(s.Headline)).Select(s => s.Headline);
            subtitle.Text = string.Join("  ·  ", parts);
            BuildNav();
            Select(current);
            if (!still) Anim.Arrive(content);
        }

        void BuildNav()
        {
            nav.Children.Clear();
            for (int i = 0; i < Order.Length; i++)
            {
                int idx = i;
                string glyph, title;
                if (Order[i] == "track") { glyph = "\uE9D2"; title = "Suivi en jeu"; }
                else if (Order[i] == "sensors") { glyph = "\uE9D9"; title = "Capteurs"; }
                else if (i == 0) { glyph = ""; title = "Résumé"; }
                else { var s = Report[Order[i]]; if (s == null) continue; glyph = s.Glyph; title = s.Title; }
                int issues = i == 0 ? 0 : Report.Advice.Count(a => a.Section == Order[i] && (a.Tone == SpecTone.Fix || a.Tone == SpecTone.Check));
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(new TextBlock { Text = glyph, FontFamily = (FontFamily)Application.Current.FindResource("Glyph"), FontSize = 14, Margin = new Thickness(2, 2, 11, 0), VerticalAlignment = VerticalAlignment.Center });
                sp.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center });
                if (issues > 0)
                {
                    var worst = Report.Advice.Any(a => a.Section == Order[i] && a.Tone == SpecTone.Fix) ? SpecTone.Fix : SpecTone.Check;
                    sp.Children.Add(new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Margin = new Thickness(9, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(ToneColor(worst)) });
                }
                var rb = new RadioButton { Content = sp, GroupName = "monpcnav", IsChecked = i == current };
                rb.SetResourceReference(StyleProperty, "Nav");
                rb.Checked += (o, e) => { if (current != idx) { Select(idx); Anim.Arrive(content); } };
                rb.Tag = idx;
                nav.Children.Add(rb);
            }
        }

        public void Select(int i)
        {
            if (Report == null) { current = i; return; }
            current = Math.Max(0, Math.Min(Order.Length - 1, i));
            foreach (RadioButton rb in nav.Children) if ((int)rb.Tag == current && rb.IsChecked != true) rb.IsChecked = true;
            liveUpdaters.Clear();
            content.Children.Clear();
            if (current == 0) Summary(); else if (Order[current] == "sensors") SensorsView(); else if (Order[current] == "track") { var tv = new TrackView(still, sensorsActive, l => AdviceCard(l, false), ActivateCard); content.Children.Add(tv); liveUpdaters.Add(tv.Tick); } else Section(Report[Order[current]]);
            scroll.ScrollToTop();
            UpdateLive();
        }

        // =============================================================== couleurs, petits éléments

        static Color ToneColor(SpecTone t)
        {
            return t == SpecTone.Good ? Modules.C("#34D399") : t == SpecTone.Fix ? Modules.C("#F87171") : t == SpecTone.Check ? Modules.C("#FBBF24") : Modules.C("#38BDF8");
        }
        static string ToneLabel(SpecTone t) { return t == SpecTone.Fix ? "À corriger" : t == SpecTone.Check ? "À vérifier" : t == SpecTone.Good ? "Bon" : "Info"; }

        static Border Bar(double v, Color a, Color b, double height = 5)
        {
            var g = new Grid { Height = height };
            g.Children.Add(new Border { CornerRadius = new CornerRadius(height / 2), Background = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)) });
            var fill = new Border { CornerRadius = new CornerRadius(height / 2), HorizontalAlignment = HorizontalAlignment.Left, Background = new LinearGradientBrush(a, b, 0) };
            g.Children.Add(fill);
            g.SizeChanged += (s, e) => { fill.BeginAnimation(FrameworkElement.WidthProperty, null); fill.Width = Math.Max(0, Math.Min(1, (double)fill.Tag)) * g.ActualWidth; };
            fill.Tag = v;
            return new Border { Child = g };
        }

        static void SetBar(Border bar, double v)
        {
            var g = (Grid)bar.Child; var fill = (Border)g.Children[1];
            fill.Tag = v;
            Anim.Width(fill, Math.Max(0, Math.Min(1, v)) * g.ActualWidth);
        }

        // =============================================================== résumé

        void Summary()
        {
            // mesures en direct
            var tiles = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, -10, 0) };
            tiles.Children.Add(LiveTile("", "Processeur", l => l.CpuLoad >= 0 ? Math.Round(l.CpuLoad) + " %" : "—",
                l => l.CpuMhz > 0 ? (l.CpuMhz / 1000).ToString("0.00", Fr) + " GHz" : "", l => l.CpuLoad / 100, "#6366F1", "#06B6D4"));
            tiles.Children.Add(LiveTile("", "Mémoire", l => l.RamUsedPct >= 0 ? Math.Round(l.RamUsedPct) + " %" : "—",
                l => l.RamUsedGb >= 0 ? l.RamUsedGb.ToString("0.0", Fr) + " sur " + l.RamTotalGb.ToString("0", Fr) + " Go" : "", l => l.RamUsedPct / 100, "#8B5CF6", "#EC4899"));
            if (Report.HasNvidia)
            {
                tiles.Children.Add(LiveTile("", "Carte graphique", l => l.GpuLoad >= 0 ? Math.Round(l.GpuLoad) + " %" : "—",
                    l => l.GpuClock > 0 ? (l.GpuClock / 1000).ToString("0.00", Fr) + " GHz" + (l.GpuPower >= 0 ? " · " + Math.Round(l.GpuPower) + " W" : "") : "", l => l.GpuLoad / 100, "#22C55E", "#06B6D4"));
                tiles.Children.Add(LiveTile("", "Temp. GPU", l => l.GpuTemp > 0 ? Math.Round(l.GpuTemp) + " °C" : "—",
                    l => l.GpuTemp <= 0 ? "" : l.GpuTemp >= 83 ? "chaud : vérifie l'aération" : l.GpuTemp >= 75 ? "chaud, normal en jeu" : "tout va bien", l => l.GpuTemp / 100, "#FBBF24", "#EF4444"));
            }
            if (sensorsActive)
                tiles.Children.Add(LiveTile("\uE9CA", "Temp. CPU", l => sensors != null && sensors.CpuTemp > 0 ? Math.Round(sensors.CpuTemp) + " °C" : "—",
                    l => sensors == null ? "lecture des capteurs…" : sensors.CpuTemp <= 0 ? "pas lue" : CpuTempWord(sensors.CpuTemp) + (sensors.CpuPower > 0 ? " · " + Math.Round(sensors.CpuPower) + " W" : ""),
                    l => sensors != null ? sensors.CpuTemp / 100 : 0, "#FBBF24", "#EF4444"));
            content.Children.Add(tiles);

            // à voir
            var adv = Report.Advice.Where(a => a.Tone == SpecTone.Fix || a.Tone == SpecTone.Check).OrderBy(a => a.Tone == SpecTone.Fix ? 0 : 1).ToList();
            content.Children.Add(Ui.Text(adv.Count > 0 ? "À VOIR" : "TOUT VA BIEN", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(4, 18, 0, 8)));
            if (adv.Count == 0)
            {
                var ok = Ui.Card(Ui.Text("Rien à signaler : RAM à pleine vitesse, écrans à leur fréquence, disques en bonne santé d'après Windows.", 13, FontWeights.Normal, "SubText", new Thickness(0)), new Thickness(18, 14, 18, 14));
                content.Children.Add(ok);
            }
            else content.Children.Add(AdviceCard(adv, true));

            // pièces
            content.Children.Add(Ui.Text("TON PC", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(4, 18, 0, 8)));
            var inner = new StackPanel();
            for (int i = 1; i < Order.Length; i++)
            {
                var s = Report[Order[i]];
                if (s == null) continue;
                inner.Children.Add(PartRow(s, i, inner.Children.Count > 0));
            }
            content.Children.Add(Ui.Card(inner, new Thickness(0)));
            if (!sensorsActive) content.Children.Add(ActivateCard());
        }

        UIElement LiveTile(string glyph, string label, Func<LiveSample, string> value, Func<LiveSample, string> sub, Func<LiveSample, double> bar, string c1, string c2)
        {
            var p = new StackPanel();
            var h = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Ui.Icon(glyph, 12, "FaintText"); ic.Margin = new Thickness(0, 1, 7, 0);
            h.Children.Add(ic);
            h.Children.Add(Ui.Text(label, 12, FontWeights.Normal, "FaintText", new Thickness(0)));
            p.Children.Add(h);
            var v = Ui.Text("—", 24, FontWeights.Bold, "Text", new Thickness(0, 6, 0, 0));
            var s = Ui.Text("", 11.5, FontWeights.Normal, "SubText", new Thickness(0, 1, 0, 8));
            s.TextTrimming = TextTrimming.CharacterEllipsis;
            var b = Bar(0, Modules.C(c1), Modules.C(c2), 4);
            p.Children.Add(v); p.Children.Add(s); p.Children.Add(b);
            liveUpdaters.Add(() => { if (live == null) return; v.Text = value(live); s.Text = sub(live); SetBar(b, Math.Max(0, bar(live))); });
            var card = Ui.Card(p, new Thickness(16, 12, 16, 14));
            card.Margin = new Thickness(0, 0, 10, 0);
            return card;
        }

        UIElement PartRow(SpecSection s, int idx, bool separator)
        {
            var g = new Grid { Margin = new Thickness(16, 10, 16, 10), Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var t = Ui.GlyphTile(s.Glyph, 32, 15, 9, new[] { Modules.C("#6366F1"), Modules.C("#8B5CF6"), Modules.C("#06B6D4") }); t.Effect = null; t.HorizontalAlignment = HorizontalAlignment.Left;
            g.Children.Add(t);
            var name = Ui.Text(s.Title, 12.5, FontWeights.Normal, "FaintText", new Thickness(0)); name.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(name, 1); g.Children.Add(name);
            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var hl = Ui.Text(s.Headline, 14, FontWeights.SemiBold, "Text", new Thickness(0)); hl.TextTrimming = TextTrimming.CharacterEllipsis;
            mid.Children.Add(hl);
            if (!string.IsNullOrEmpty(s.Sub)) { var sb = Ui.Text(s.Sub, 11.5, FontWeights.Normal, "SubText", new Thickness(0, 1, 0, 0)); sb.TextTrimming = TextTrimming.CharacterEllipsis; mid.Children.Add(sb); }
            Grid.SetColumn(mid, 2); g.Children.Add(mid);
            var chev = Ui.Icon("", 11, "FaintText"); chev.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(chev, 3); g.Children.Add(chev);
            g.MouseLeftButtonUp += (o, e) => { Select(idx); Anim.Arrive(content); };
            g.MouseEnter += (o, e) => g.Background = new SolidColorBrush(Color.FromArgb(0x08, 0xFF, 0xFF, 0xFF));
            g.MouseLeave += (o, e) => g.Background = Brushes.Transparent;
            return Sep(g, separator);
        }

        static UIElement Sep(UIElement g, bool separator)
        {
            if (!separator) return g;
            var b = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = g };
            b.SetResourceReference(Border.BorderBrushProperty, "Line");
            return b;
        }

        UIElement AdviceCard(List<SpecAdvice> adv, bool links)
        {
            var inner = new StackPanel();
            for (int i = 0; i < adv.Count; i++)
            {
                var a = adv[i];
                var g = new Grid { Margin = new Thickness(16, 11, 16, 11) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var c = ToneColor(a.Tone);
                g.Children.Add(new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 2, 8, 3), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 1, 0, 0),
                    Background = new SolidColorBrush(Color.FromArgb(0x26, c.R, c.G, c.B)), Child = new TextBlock { Text = ToneLabel(a.Tone), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(c) } });
                var mid = new StackPanel();
                mid.Children.Add(Ui.Text(a.Title, 14, FontWeights.SemiBold, "Text", new Thickness(0)));
                var d = Ui.Text(a.Detail, 12, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0)); d.TextWrapping = TextWrapping.Wrap;
                mid.Children.Add(d);
                Grid.SetColumn(mid, 1); g.Children.Add(mid);
                int idx = Array.IndexOf(Order, a.Section);
                if (links && idx > 0)
                {
                    var go = Ui.Button("Link", Ui.IconLabel("", "Voir"), () => Select(idx));
                    go.VerticalAlignment = VerticalAlignment.Top; go.Margin = new Thickness(12, 0, 0, 0);
                    Grid.SetColumn(go, 2); g.Children.Add(go);
                }
                inner.Children.Add(Sep(g, i > 0));
            }
            return Ui.Card(inner, new Thickness(0));
        }

        // =============================================================== section

        void Section(SpecSection s)
        {
            var head = new StackPanel { Margin = new Thickness(4, 0, 0, 4) };
            head.Children.Add(Ui.Text(s.Title.ToUpperInvariant(), 11.5, FontWeights.SemiBold, "FaintText", new Thickness(0)));
            head.Children.Add(Ui.Text(s.Headline, 22, FontWeights.Bold, "Text", new Thickness(0, 4, 0, 0)));
            if (!string.IsNullOrEmpty(s.Sub)) head.Children.Add(Ui.Text(s.Sub, 13, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0)));
            content.Children.Add(head);

            var adv = Report.Advice.Where(a => a.Section == s.Id).OrderBy(a => a.Tone == SpecTone.Fix ? 0 : 1).ToList();
            if (adv.Count > 0) { var ac = AdviceCard(adv, false); ((FrameworkElement)ac).Margin = new Thickness(0, 12, 0, 0); content.Children.Add(ac); }

            if (s.Id == "cpu") CpuLive();
            if (s.Id == "ram") RamLive();
            if (s.Id == "gpu" && Report.HasNvidia) GpuLive();
            if (s.Id == "disks")
            {
                var hb = Ui.Button("Primary", Ui.IconLabel("", File.Exists(Specs.HealthFile) ? "Relire la santé des disques" : "Lire la santé des disques"), ReadDiskHealth);
                hb.HorizontalAlignment = HorizontalAlignment.Left; hb.Margin = new Thickness(0, 12, 0, 0);
                hb.ToolTip = healthBtn.ToolTip;
                content.Children.Add(hb);
            }

            foreach (var g in s.Groups) content.Children.Add(GroupCard(g));
        }

        UIElement GroupCard(SpecGroup g)
        {
            bool volume = g.Title.StartsWith("  ");
            var p = new StackPanel();
            var top = new DockPanel();
            if (!string.IsNullOrEmpty(g.Sub))
            {
                var sub = Ui.Text(g.Sub, 12, FontWeights.Normal, "FaintText", new Thickness(12, 2, 0, 0)); DockPanel.SetDock(sub, Dock.Right);
                top.Children.Add(sub);
            }
            var t = Ui.Text(g.Title.Trim(), volume ? 13.5 : 15, FontWeights.SemiBold, "Text", new Thickness(0)); t.TextTrimming = TextTrimming.CharacterEllipsis;
            top.Children.Add(t);
            p.Children.Add(top);
            if (g.Bar >= 0)
            {
                var b = Bar(g.Bar, g.Bar > 0.92 ? Modules.C("#F87171") : g.Bar > 0.85 ? Modules.C("#FBBF24") : Modules.C("#6366F1"), g.Bar > 0.92 ? Modules.C("#EF4444") : g.Bar > 0.85 ? Modules.C("#F59E0B") : Modules.C("#06B6D4"));
                b.Margin = new Thickness(0, 8, 0, 2);
                p.Children.Add(b);
            }
            var grid = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < g.Items.Count; i++)
            {
                var it = g.Items[i];
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var k = Ui.Text(it.Key, 12.5, FontWeights.Normal, "FaintText", new Thickness(0, 3, 12, 3));
                Grid.SetRow(k, i); grid.Children.Add(k);
                var vp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3) };
                if (it.Tone != SpecTone.None)
                    vp.Children.Add(new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 1, 8, 0), VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(ToneColor(it.Tone)) });
                var v = Ui.Text(it.Value, 13, FontWeights.Normal, "Text", new Thickness(0)); v.TextWrapping = TextWrapping.Wrap;
                if (it.Tip != null) { v.ToolTip = it.Tip; k.ToolTip = it.Tip; }
                vp.Children.Add(v);
                Grid.SetRow(vp, i); Grid.SetColumn(vp, 1); grid.Children.Add(vp);
            }
            if (g.Items.Count > 0) p.Children.Add(grid);
            if (g.Links.Count > 0)
            {
                var lw = new WrapPanel { Margin = new Thickness(-2, 6, 0, 0) };
                foreach (var l in g.Links)
                {
                    var url = l.Url;
                    var lb = Ui.Button("Link", Ui.IconLabel("", l.Text), () => { if (still) return; try { Process.Start(url); } catch { } });
                    lb.Margin = new Thickness(0, 0, 14, 0); lb.ToolTip = url;
                    lw.Children.Add(lb);
                }
                p.Children.Add(lw);
            }
            var card = Ui.Card(p, new Thickness(18, 14, 18, 12));
            card.Margin = new Thickness(volume ? 24 : 0, volume ? 6 : 12, 0, 0);
            return card;
        }

        // ---------- en direct dans les sections

        void CpuLive()
        {
            var p = new StackPanel();
            var top = new DockPanel();
            var big = Ui.Text("—", 15, FontWeights.SemiBold, "Text", new Thickness(0));
            var sub = Ui.Text("", 12, FontWeights.Normal, "SubText", new Thickness(12, 2, 0, 0)); DockPanel.SetDock(sub, Dock.Right);
            top.Children.Add(sub); top.Children.Add(big);
            p.Children.Add(top);
            var bars = new UniformGrid { Rows = 1, Height = 70, Margin = new Thickness(0, 12, 0, 0) };
            p.Children.Add(bars);
            var lbl = Ui.Text("Charge de chaque thread (2 par cœur)", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 6, 0, 0));
            p.Children.Add(lbl);
            var card = Ui.Card(p, new Thickness(18, 14, 18, 12)); card.Margin = new Thickness(0, 12, 0, 0);
            content.Children.Add(card);
            liveUpdaters.Add(() =>
            {
                if (live == null) return;
                big.Text = "En direct : " + Math.Round(live.CpuLoad) + " %" + (sensors != null && sensors.CpuTemp > 0 ? "  ·  " + Math.Round(sensors.CpuTemp) + " °C" : "");
                sub.Text = live.CpuMhz > 0 ? "fréquence réelle " + (live.CpuMhz / 1000).ToString("0.00", Fr) + " GHz" : "";
                if (bars.Children.Count != live.Cores.Count)
                {
                    bars.Children.Clear();
                    foreach (var c in live.Cores)
                    {
                        var col = new Grid { Margin = new Thickness(1.5, 0, 1.5, 0) };
                        col.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)) });
                        col.Children.Add(new Border { CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Bottom, Background = new LinearGradientBrush(Modules.C("#06B6D4"), Modules.C("#6366F1"), 90) });
                        bars.Children.Add(col);
                    }
                }
                for (int i = 0; i < live.Cores.Count; i++) ((Border)((Grid)bars.Children[i]).Children[1]).Height = Math.Max(2, live.Cores[i] / 100 * 70);
            });
        }

        void RamLive()
        {
            var p = new StackPanel();
            var big = Ui.Text("—", 15, FontWeights.SemiBold, "Text", new Thickness(0));
            p.Children.Add(big);
            var b = Bar(0, Modules.C("#8B5CF6"), Modules.C("#EC4899"), 6); b.Margin = new Thickness(0, 10, 0, 0);
            p.Children.Add(b);
            var card = Ui.Card(p, new Thickness(18, 14, 18, 14)); card.Margin = new Thickness(0, 12, 0, 0);
            content.Children.Add(card);
            liveUpdaters.Add(() =>
            {
                if (live == null || live.RamUsedGb < 0) return;
                big.Text = "En direct : " + live.RamUsedGb.ToString("0.0", Fr) + " Go utilisés sur " + live.RamTotalGb.ToString("0.0", Fr) + " (" + Math.Round(live.RamUsedPct) + " %)";
                SetBar(b, live.RamUsedPct / 100);
            });
        }

        void GpuLive()
        {
            var g = new UniformGrid { Columns = 3, Margin = new Thickness(0, 12, -10, 0) };
            Func<string, Func<LiveSample, string>, UIElement> cell = (label, val) =>
            {
                var p = new StackPanel();
                p.Children.Add(Ui.Text(label, 12, FontWeights.Normal, "FaintText", new Thickness(0)));
                var v = Ui.Text("—", 18, FontWeights.SemiBold, "Text", new Thickness(0, 4, 0, 0));
                p.Children.Add(v);
                liveUpdaters.Add(() => { if (live != null) v.Text = val(live); });
                var c = Ui.Card(p, new Thickness(16, 10, 16, 12)); c.Margin = new Thickness(0, 0, 10, 10);
                return c;
            };
            g.Children.Add(cell("Température", l => l.GpuTemp > 0 ? Math.Round(l.GpuTemp) + " °C" : "—"));
            g.Children.Add(cell("Charge", l => l.GpuLoad >= 0 ? Math.Round(l.GpuLoad) + " %" : "—"));
            g.Children.Add(cell("Mémoire vidéo utilisée", l => l.GpuMemUsed >= 0 ? (l.GpuMemUsed / 1024).ToString("0.0", Fr) + " / " + (l.GpuMemTotal / 1024).ToString("0", Fr) + " Go" : "—"));
            g.Children.Add(cell("Fréquence", l => l.GpuClock > 0 ? l.GpuClock + " MHz" : "—"));
            g.Children.Add(cell("Consommation", l => l.GpuPower >= 0 ? Math.Round(l.GpuPower) + " W" : "non donnée par la carte"));
            g.Children.Add(cell("Ventilateurs", l => l.GpuFan >= 0 ? Math.Round(l.GpuFan) + " %" + (l.GpuFan == 0 ? " (à l'arrêt, normal au repos)" : "") : "—"));
            content.Children.Add(g);
        }

        // =============================================================== en direct

        void Sample()
        {
            if (sampling || Report == null) return;
            sampling = true;
            double mhz = Report.BaseMhz; bool nv = Report.HasNvidia;
            bool sa = sensorsActive;
            SensorSnapshot snap = null;
            Task.Run(() => { if (sa) { Sensors.Ping(); snap = Sensors.Latest(); } return Specs.Live(mhz, nv); }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                sampling = false;
                if (sa) sensors = snap;
                if (!t.IsFaulted) { live = t.Result; UpdateLive(); }
            })));
        }

        void UpdateLive() { foreach (var u in liveUpdaters) try { u(); } catch { } }

        // =============================================================== actions

        void ReadDiskHealth()
        {
            if (still || Report == null) return;
            healthBtn.IsEnabled = false;
            Process p;
            try { p = Process.Start(new ProcessStartInfo(Updater.ExePath, Specs.AdminFlag) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }); }
            catch (Win32Exception) { healthBtn.IsEnabled = true; Shell.Current.Toast("Accord de Windows refusé : santé des disques pas lue", ""); return; }
            catch (Exception ex) { healthBtn.IsEnabled = true; MessageBox.Show(Window.GetWindow(this), ex.Message, "Mon PC"); return; }
            Task.Run(() => { p.WaitForExit(90000); return p.HasExited ? p.ExitCode : -1; }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                healthBtn.IsEnabled = true;
                if (t.Result != 0) { Shell.Current.Toast("La santé des disques n'a pas pu être lue", ""); return; }
                Shell.Current.Toast("Santé des disques lue", "");
                current = Array.IndexOf(Order, "disks");
                Load();
            })));
        }

        void CopyReport()
        {
            if (Report == null) return;
            try { Clipboard.SetText(FullText()); Shell.Current.Toast("Fiche du PC copiée", ""); } catch { }
        }

        void SaveReport()
        {
            if (Report == null || still) return;
            var dlg = new Microsoft.Win32.SaveFileDialog { FileName = "Fiche PC " + DateTime.Now.ToString("yyyy-MM-dd") + ".txt", Filter = "Texte (*.txt)|*.txt", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) };
            if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
            try { File.WriteAllText(dlg.FileName, FullText(), new System.Text.UTF8Encoding(true)); Shell.Current.Toast("Fiche enregistrée", ""); }
            catch (Exception ex) { MessageBox.Show(Window.GetWindow(this), ex.Message, "Mon PC"); }
        }

        string FullText()
        {
            var t = Specs.Text(Report);
            if (sensors != null && sensors.Values.Count > 0) t += Sensors.SensorsText(sensors);
            return t;
        }

        // =============================================================== capteurs (LibreHardwareMonitor)

        static string CpuTempWord(double t)
        {
            return t >= 90 ? "très chaud" : t >= 80 ? "chaud, normal en jeu" : t >= 65 ? "tiède" : "tout va bien";
        }

        UIElement ActivateCard()
        {
            var p = new StackPanel();
            p.Children.Add(Ui.Text("Température du processeur, ventilateurs, tensions", 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            var d = Ui.Text("Windows ne donne pas ces mesures. Pour les lire, MyDashboard installe une seule fois le petit pilote PawnIO (celui de LibreHardwareMonitor) "
                + "et prépare un lecteur de capteurs qui ne tourne que pendant que cette page est ouverte. Windows te demandera ton accord une fois, ensuite plus rien.", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 4, 0, 12));
            d.TextWrapping = TextWrapping.Wrap;
            p.Children.Add(d);
            var b = Ui.Button("Primary", Ui.IconLabel("\uE9CA", activating ? "Activation…" : "Activer les capteurs"), Activate);
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.IsEnabled = !activating && !still;
            p.Children.Add(b);
            var card = Ui.Card(p, new Thickness(18, 14, 18, 16));
            card.Margin = new Thickness(0, 12, 0, 0);
            return card;
        }

        void SensorsView()
        {
            var head = new StackPanel { Margin = new Thickness(4, 0, 0, 4) };
            head.Children.Add(Ui.Text("CAPTEURS", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(0)));
            head.Children.Add(Ui.Text(sensorsActive ? "Températures, ventilateurs, tensions" : "Capteurs pas activés", 22, FontWeights.Bold, "Text", new Thickness(0, 4, 0, 0)));
            var sub = Ui.Text(sensorsActive ? "Mesures en direct, lues par LibreHardwareMonitor · la colonne de droite garde la valeur la plus haute depuis l'ouverture" : "Il faut les activer une fois (accord de Windows).", 13, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0));
            sub.TextWrapping = TextWrapping.Wrap;
            head.Children.Add(sub);
            content.Children.Add(head);
            if (!sensorsActive) { content.Children.Add(ActivateCard()); return; }

            var host = new StackPanel();
            content.Children.Add(host);
            var cells = new Dictionary<string, TextBlock[]>();
            string shape = null;
            liveUpdaters.Add(() =>
            {
                if (sensors == null)
                {
                    if (shape != "") { host.Children.Clear(); host.Children.Add(Ui.Text(still ? "Le lecteur de capteurs n'a pas répondu." : "Démarrage du lecteur de capteurs…", 13, FontWeights.Normal, "SubText", new Thickness(4, 12, 0, 0))); shape = ""; }
                    return;
                }
                if (!string.IsNullOrEmpty(sensors.Error) && sensors.Values.Count == 0)
                {
                    host.Children.Clear(); shape = "err";
                    var e = Ui.Text("Les capteurs n'ont pas pu être lus : " + sensors.Error, 13, FontWeights.Normal, "SubText", new Thickness(4, 12, 0, 0)); e.TextWrapping = TextWrapping.Wrap;
                    host.Children.Add(e);
                    return;
                }
                string sig = string.Join(";", sensors.Values.Select(v => v.Hw + "|" + v.Type + "|" + v.Name));
                if (sig != shape)
                {
                    shape = sig; cells.Clear(); host.Children.Clear();
                    foreach (var g in Sensors.Grouped(sensors)) host.Children.Add(SensorCard(g.Key, g.Value, cells));
                }
                foreach (var v in sensors.Values)
                {
                    TextBlock[] tb;
                    if (!cells.TryGetValue(v.Hw + "|" + v.Type + "|" + v.Name, out tb)) continue;
                    tb[0].Text = Sensors.Format(v);
                    if (!double.IsNaN(v.Max)) tb[1].Text = Sensors.Format(new SensorValue { Type = v.Type, Value = v.Max });
                }
            });

            var off = Ui.Button("Link", Ui.IconLabel("\uE711", "Désactiver les capteurs (désinstalle le pilote)"), Deactivate);
            off.HorizontalAlignment = HorizontalAlignment.Left; off.Margin = new Thickness(0, 14, 0, 0);
            off.IsEnabled = !still;
            content.Children.Add(off);
        }

        UIElement SensorCard(string hw, List<SensorValue> list, Dictionary<string, TextBlock[]> cells)
        {
            var p = new StackPanel();
            p.Children.Add(Ui.Text(hw, 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            foreach (var grp in list.GroupBy(v => v.Type))
            {
                p.Children.Add(Ui.Text(Sensors.TypeLabel(grp.Key).ToUpperInvariant(), 10.5, FontWeights.SemiBold, "FaintText", new Thickness(0, 10, 0, 2)));
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                int r = 0;
                foreach (var v in grp)
                {
                    grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var k = Ui.Text(v.Name, 12.5, FontWeights.Normal, "FaintText", new Thickness(0, 2, 12, 2)); k.TextTrimming = TextTrimming.CharacterEllipsis;
                    Grid.SetRow(k, r); grid.Children.Add(k);
                    var val = Ui.Text(Sensors.Format(v), 13, FontWeights.SemiBold, "Text", new Thickness(0, 2, 0, 2));
                    Grid.SetRow(val, r); Grid.SetColumn(val, 1); grid.Children.Add(val);
                    var mx = Ui.Text(double.IsNaN(v.Max) ? "" : Sensors.Format(new SensorValue { Type = v.Type, Value = v.Max }), 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 2));
                    mx.ToolTip = "La plus haute depuis l'ouverture de la page";
                    Grid.SetRow(mx, r); Grid.SetColumn(mx, 2); grid.Children.Add(mx);
                    cells[v.Hw + "|" + v.Type + "|" + v.Name] = new[] { val, mx };
                    r++;
                }
                p.Children.Add(grid);
            }
            var card = Ui.Card(p, new Thickness(18, 14, 18, 12));
            card.Margin = new Thickness(0, 12, 0, 0);
            return card;
        }

        void RunAdminStep(string flag, Action<int> done)
        {
            Process p;
            try { p = Process.Start(new ProcessStartInfo(Updater.ExePath, flag) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }); }
            catch (Win32Exception) { done(-2); return; }
            catch (Exception ex) { MessageBox.Show(Window.GetWindow(this), ex.Message, "Mon PC"); done(-3); return; }
            Task.Run(() => { p.WaitForExit(180000); return p.HasExited ? p.ExitCode : -1; }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => done(t.Result))));
        }

        void Activate()
        {
            if (still || activating) return;
            activating = true; Select(current);
            RunAdminStep(Sensors.ActivateFlag, code =>
            {
                activating = false;
                if (code == 0) { sensorsActive = true; Shell.Current.Toast("Capteurs activés", "La température du processeur arrive dans quelques secondes."); Sample(); }
                else if (code == -2) Shell.Current.Toast("Accord de Windows refusé : capteurs pas activés", "");
                else if (code == 2) Shell.Current.Toast("Le pilote PawnIO n'a pas pu s'installer", "Détails dans le journal des erreurs.");
                else if (code == 3) Shell.Current.Toast("La tâche du lecteur de capteurs n'a pas pu être créée", "");
                else if (code != -3) Shell.Current.Toast("Activation impossible", "Détails dans le journal des erreurs.");
                Select(current);
            });
        }

        void Deactivate()
        {
            if (still) return;
            if (MessageBox.Show(Window.GetWindow(this), "Désactiver les capteurs ?\n\nMyDashboard supprime son lecteur de capteurs et désinstalle le pilote PawnIO. "
                + "Si un autre logiciel s'en sert (LibreHardwareMonitor, FanControl…), il ne pourra plus lire les capteurs.", "Mon PC", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            RunAdminStep(Sensors.DeactivateFlag, code =>
            {
                if (code == 0) { sensorsActive = false; sensors = null; Shell.Current.Toast("Capteurs désactivés", "Pilote PawnIO désinstallé."); }
                else if (code == -2) Shell.Current.Toast("Accord de Windows refusé", "");
                else Shell.Current.Toast("Désactivation incomplète", "Détails dans le journal des erreurs.");
                Select(current);
            });
        }
    }
}
