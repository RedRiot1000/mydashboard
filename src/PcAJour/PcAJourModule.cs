using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace MyDashboard.PcAJourApp
{
    /// <summary>Le module PC à Jour dans MyDashboard.</summary>
    public class PcAJourModule : Module
    {
        PcAJourPage page;
        public override string Id { get { return "pcajour"; } }
        public override string Title { get { return "PC à Jour"; } }
        public override string Blurb { get { return "Pilotes, Windows, applis et réglages de perf : tout vérifié d'un coup."; } }
        public override string Glyph { get { return ""; } }
        public override Color[] Colors { get { return new[] { Modules.C("#15803D"), Modules.C("#22C55E"), Modules.C("#4ADE80") }; } }
        protected override FrameworkElement Build()
        {
            if (!Shell.Current.Still) Ignores.MigrateFromStandalone();
            page = new PcAJourPage(Shell.Current.Still);
            return page.Root;
        }
        /// <summary>Première visite : lance l'analyse (pas au démarrage de MyDashboard).</summary>
        public override void OnShown() { page.FirstShow(); }
        /// <summary>Analyse demandée d'ailleurs (bouton de la Régie). Sans effet si une analyse ou une installation tourne déjà.</summary>
        public void Rescan() { if (page != null) page.StartScan(); }
        public PcAJourModule()
        {
            // les profils par jeu surveillent même si la page n'a pas été ouverte
            if (Application.Current == null) return;
            Application.Current.Dispatcher.BeginInvoke(new Action(() => { if (Shell.Current != null && !Shell.Current.Still) GameWatch.Start(); }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            // MyDashboard fermé (ou mis à jour) pendant une partie : les applis ralenties et le jeu retrouvent leur priorité d'avant,
            // sinon Chrome, Spotify… resteraient en priorité basse jusqu'à leur prochain lancement
            Application.Current.Exit += (s, e) => { try { GameWatch.Stop(); } catch { } };
            // réparation de carte réseau interrompue : les réseaux Wi-Fi restés de côté sont remis, puis leur copie est effacée
            Application.Current.Dispatcher.BeginInvoke(new Action(() => { if (Shell.Current != null && !Shell.Current.Still) WifiKeep.Later(); }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
        public override bool Busy { get { return page != null && (page.StartupBusy || page.UninstallBusy || page.OptimBusy); } }
        public override string BusyText { get { return page != null && page.UninstallBusy ? "Une désinstallation est en cours." : "Un réglage du démarrage est en cours."; } }
        /// <summary>Rendus de vérification : 10 = Démarrage, 20 / 21 / 22 = Désinstaller (liste, en cours, restes), 30 / 31 = Réseau (avant / après test).</summary>
        public override void SelectTab(int i)
        {
            var v = View;
            if (i == 10) page.SetMode(1);
            if (i >= 20 && i <= 22) { page.SetMode(2); page.UninstallDemo(i - 20); }
            if (i >= 30 && i <= 31) { page.SetMode(3); page.NetworkDemo(i - 30); }
            if (i == 40) page.WifiDemo();
            if (i == 41) page.FreezeDemo();
            if (i == 50) page.SetMode(4);
            if (i == 60) page.SetMode(5);
        }
        public override HomeStatus GetHomeStatus()
        {
            var hs = page == null ? null : page.HomeLine();
            if (hs != null && hs.Text != PcAJourPage.NotYet) return hs;
            // pas analysé depuis l'ouverture : ce que la dernière analyse avait trouvé
            var memo = Json.Load<HomeMemo>(PcAJourPage.MemoFile);
            if (memo != null && !string.IsNullOrEmpty(memo.Text) && (DateTime.Now - memo.When).TotalDays < 30)
                return new HomeStatus(memo.Text + " (analyse du " + memo.When.ToString("dd/MM") + ")", memo.Warn ? HomeStatus.Tone.Warn : HomeStatus.Tone.Good);
            return new HomeStatus(PcAJourPage.NotYet, HomeStatus.Tone.Neutral);
        }
    }

    /// <summary>Ce que la dernière analyse a trouvé, pour l'accueil au prochain lancement.</summary>
    public class HomeMemo { public string Text = ""; public bool Warn; public DateTime When; }

    public class PcAJourPage
    {
        public const string NotYet = "Pas encore analysé";
        public static string MemoFile { get { return System.IO.Path.Combine(AppInfo.Dir, "pcajour-accueil.json"); } }

        public FrameworkElement Root { get { return root; } }

        readonly Grid root = new Grid();
        readonly bool demo;
        readonly StackPanel list = new StackPanel { Margin = new Thickness(0, 0, 10, 10) };
        readonly TextBlock summary, machine, status;
        readonly StackPanel counters = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        readonly Border barFill = new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        readonly Grid barHost = new Grid { Height = 4, Margin = new Thickness(0, 12, 0, 0) };
        readonly Button scanBtn, installBtn, hideBtn, copyBtn, selBtn;
        readonly StackPanel headRight;
        readonly Border sumCardRef;
        readonly ScrollViewer listScroll;
        readonly Grid mainGrid;
        readonly RadioButton modeCheck, modeStart, modeUninst, modeNet, modeOptim, modeAct;
        StartupView startup;
        UninstallView uninst;
        NetworkView net;
        OptimView optim;
        ActivationView act;
        public bool OptimBusy { get { return optim != null && optim.Busy; } }
        int mode;
        public bool StartupBusy { get { return startup != null && startup.Busy; } }
        public bool UninstallBusy { get { return uninst != null && uninst.Busy; } }
        public void UninstallDemo(int s) { if (uninst != null) uninst.DemoState(s); }
        public void NetworkDemo(int s) { if (net != null) net.DemoState(s); }

        /// <summary>0 = vérifier le PC, 1 = démarrage, 2 = désinstaller, 3 = réseau, 4 = optimisation, 5 = activation.</summary>
        public void SetMode(int m)
        {
            mode = m;
            if (m == 1 && startup == null)
            {
                startup = new StartupView(demo);
                Grid.SetRow(startup, 1); Grid.SetRowSpan(startup, 2);
                mainGrid.Children.Add(startup);
            }
            if (m == 2 && uninst == null)
            {
                uninst = new UninstallView(demo);
                Grid.SetRow(uninst, 1); Grid.SetRowSpan(uninst, 2);
                mainGrid.Children.Add(uninst);
            }
            if (m == 3 && net == null)
            {
                net = new NetworkView(demo);
                Grid.SetRow(net, 1); Grid.SetRowSpan(net, 2);
                mainGrid.Children.Add(net);
            }
            if (m == 4 && optim == null)
            {
                optim = new OptimView(demo);
                Grid.SetRow(optim, 1); Grid.SetRowSpan(optim, 2);
                mainGrid.Children.Add(optim);
            }
            if (m == 5 && act == null)
            {
                act = new ActivationView(demo);
                Grid.SetRow(act, 1); Grid.SetRowSpan(act, 2);
                mainGrid.Children.Add(act);
            }
            if (net != null && m != 3) net.Hidden();
            var chk = m == 0 ? Visibility.Visible : Visibility.Collapsed;
            headRight.Visibility = chk; sumCardRef.Visibility = chk; listScroll.Visibility = chk;
            if (startup != null) startup.Visibility = m == 1 ? Visibility.Visible : Visibility.Collapsed;
            if (uninst != null) uninst.Visibility = m == 2 ? Visibility.Visible : Visibility.Collapsed;
            if (net != null) net.Visibility = m == 3 ? Visibility.Visible : Visibility.Collapsed;
            if (optim != null) optim.Visibility = m == 4 ? Visibility.Visible : Visibility.Collapsed;
            if (act != null) act.Visibility = m == 5 ? Visibility.Visible : Visibility.Collapsed;
            var rb = m == 1 ? modeStart : m == 2 ? modeUninst : m == 3 ? modeNet : m == 4 ? modeOptim : m == 5 ? modeAct : modeCheck;
            if (rb.IsChecked != true) rb.IsChecked = true;
            if (m == 1) startup.Shown();
            if (m == 2) uninst.Shown();
            if (m == 3) net.Shown();
            if (m == 4) optim.Shown();
            if (m == 5) act.Shown();
        }

        static RadioButton ModeRadio(string glyph, string text, bool on)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = glyph, FontFamily = (FontFamily)Application.Current.FindResource("Glyph"), FontSize = 12, Margin = new Thickness(0, 1, 7, 0) });
            sp.Children.Add(new TextBlock { Text = text });
            var rb = new RadioButton { GroupName = "pcmode", Content = sp, IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
            rb.SetResourceReference(FrameworkElement.StyleProperty, "Seg");
            return rb;
        }
        readonly List<Item> items = new List<Item>();
        readonly HashSet<string> ignored;
        bool hideOk, scanning, started, installing;
        double progress;
        Hardware hw;

        public PcAJourPage(bool demo)
        {
            this.demo = demo;
            ignored = demo ? new HashSet<string>() : Ignores.Load();
            TextElement(root);

            var main = new Grid { Margin = new Thickness(28, 22, 28, 18) };
            mainGrid = main;
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            main.RowDefinitions.Add(new RowDefinition());
            root.Children.Add(main);

            // ---------- en-tête
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(Ui.GlyphTile("", 42, 20, 13));
            var tt = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            tt.Children.Add(Ui.Text("PC à Jour", 22, FontWeights.Bold, "Text", new Thickness(0)));
            machine = Ui.Text("Lecture de la configuration…", 12, FontWeights.Normal, "FaintText", new Thickness(0, -2, 0, 0));
            machine.TextTrimming = TextTrimming.CharacterEllipsis; machine.TextWrapping = TextWrapping.NoWrap;
            tt.Children.Add(machine);
            titleRow.Children.Add(tt);
            tt.Width = 150;
            var modes = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            modeCheck = ModeRadio("\uE895", "Vérifier", true);
            modeStart = ModeRadio("\uE7E8", "Démarrage", false);
            modeUninst = ModeRadio("\uE74D", "Désinstaller", false);
            modeNet = ModeRadio("\uE968", "Réseau", false);
            modeOptim = ModeRadio("", "Optimisation", false);
            modeAct = ModeRadio("", "Activation", false);
            modes.Children.Add(modeCheck); modes.Children.Add(modeStart); modes.Children.Add(modeUninst); modes.Children.Add(modeNet); modes.Children.Add(modeOptim); modes.Children.Add(modeAct);
            modeOptim.Checked += (s, e) => { if (mode != 4) SetMode(4); };
            modeAct.Checked += (s, e) => { if (mode != 5) SetMode(5); };
            modeCheck.Checked += (s, e) => { if (mode != 0) SetMode(0); };
            modeStart.Checked += (s, e) => { if (mode != 1) SetMode(1); };
            modeUninst.Checked += (s, e) => { if (mode != 2) SetMode(2); };
            modeNet.Checked += (s, e) => { if (mode != 3) SetMode(3); };
            titleRow.Children.Add(modes);

            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            headRight = right;
            DockPanel.SetDock(right, Dock.Right);
            scanBtn = Ui.Button("Ghost", Ui.IconLabel("", "Relancer"), StartScan);
            installBtn = Ui.Button("Primary", Ui.IconLabel("", "Installer"), InstallSelected);
            installBtn.Margin = new Thickness(10, 0, 0, 0);
            installBtn.IsEnabled = false;
            right.Children.Add(scanBtn);
            right.Children.Add(installBtn);
            head.Children.Add(titleRow);
            main.Children.Add(head);

            // ---------- résumé
            var sum = new StackPanel();
            var sumTop = new DockPanel();
            var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            DockPanel.SetDock(tools, Dock.Right);
            hideBtn = Small("Masquer ce qui est à jour", () => { hideOk = !hideOk; Render(); });
            selBtn = Small("Tout cocher", () =>
            {
                var inst = Active.Where(i => i.Installable).ToList();
                bool all = inst.All(i => i.Selected);
                foreach (var i in inst) i.Selected = !all;
                Render();
            });
            copyBtn = Small("Copier le rapport", CopyReport);
            copyBtn.IsEnabled = false;
            sumTop.Children.Add(right);
            right.VerticalAlignment = VerticalAlignment.Top;
            sumTop.Children.Add(summary = Ui.Text("Prêt à analyser", 20, FontWeights.Bold, "Text", new Thickness(0)));
            sum.Children.Add(sumTop);
            tools.VerticalAlignment = VerticalAlignment.Bottom;
            tools.Children.Add(selBtn);
            tools.Children.Add(hideBtn);
            tools.Children.Add(copyBtn);
            var countRow = new DockPanel();
            countRow.Children.Add(tools);
            countRow.Children.Add(counters);
            sum.Children.Add(countRow);
            barHost.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)) });
            barFill.SetResourceReference(Border.BackgroundProperty, "Accent");
            barHost.Children.Add(barFill);
            barHost.SizeChanged += (s, e) => UpdateBar();
            sum.Children.Add(barHost);
            status = Ui.Text("L'analyse se lance à la première ouverture de la page. Rien n'est installé sans ton clic.", 12, FontWeights.Normal, "FaintText", new Thickness(0, 8, 0, 0));
            status.TextWrapping = TextWrapping.Wrap;
            sum.Children.Add(status);
            var sumCard = Ui.Card(sum, new Thickness(20, 16, 20, 14));
            sumCard.Margin = new Thickness(0, 0, 0, 6);
            Grid.SetRow(sumCard, 1);
            sumCardRef = sumCard;
            main.Children.Add(sumCard);

            // ---------- liste
            var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, -10, 0) };
            Grid.SetRow(scroll, 2);
            listScroll = scroll;
            main.Children.Add(scroll);

            RenderHeader();
        }

        static void TextElement(Grid g)
        {
            g.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, Application.Current.FindResource("Ui"));
            TextOptions.SetTextFormattingMode(g, TextFormattingMode.Display);
            var sb = new Style(typeof(System.Windows.Controls.Primitives.ScrollBar), (Style)Application.Current.FindResource("ThinScroll"));
            g.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), sb);
        }

        /// <summary>Rendu de vérification : une carte Wi-Fi qui plante, avec sa réparation.</summary>
        public void WifiDemo()
        {
            started = true;
            items.Clear();
            var c = new NetFix.Card { Name = "Intel(R) Wi-Fi 6 AX201 160MHz", Pnp = @"PCI\VEN_8086&DEV_A0F0&SUBSYS_00748086&REV_20\3&11583659&0&A3", Maker = "Intel", Wifi = true, DriverVersion = "22.40.0.7", DriverDate = new DateTime(2023, 3, 1) };
            items.Add(NetFix.Decorate(new Item(Sections.Health, "Carte Wi-Fi qui plante : " + c.Name, St.Tune,
                "Elle a eu une erreur fatale 6 fois en 14 jours, la dernière le 05/12 à 21h14. Son pilote date du 01/03/2023 (" + Util.Months(c.DriverDate) + "). Coche-la puis « Réparer » : MyDashboard la répare tout seul. « Comment faire » explique la suite si ça revient."
                + " Si tu ne te sers pas du Wi-Fi (tu joues en câble), tu peux aussi le désactiver."), c));
            var c2 = new NetFix.Card { Name = "Realtek RTL8821CE 802.11ac PCIe Adapter", Pnp = @"PCI\VEN_10EC&DEV_C821\4&1", Maker = "Realtek", Wifi = true, ErrorCode = 43, DriverVersion = "2024.0.4.101", HwKey = "VEN_10EC&DEV_C821",
                Latest = new CatalogDriver { Id = "00000000-0000-0000-0000-000000000000", Version = "2024.10.230.4", Date = new DateTime(2026, 5, 12), Size = "6,1 Mo" } };
            items.Add(NetFix.Decorate(new Item(Sections.Drivers, "Carte Wi-Fi en panne : " + c2.Name, St.Tune, NetFix.Why(43) + ". Coche-la puis « Réparer » : MyDashboard la répare tout seul. « Comment faire » explique la suite si ça ne suffit pas."), c2));
            Render();
            UpdateInstallButton();
        }

        /// <summary>Rendu de vérification : un PC qui se fige, avec ses étapes.</summary>
        public void FreezeDemo()
        {
            started = true;
            items.Clear();
            var r = new Freeze.Report { Count = 6, Button = 2, Silent = 6, Cause = "silent", Last = new DateTime(2026, 12, 12, 0, 26, 0) };
            var head = Freeze.ToItem(r, 14);
            head.Detail = head.Detail.Replace("Sinon, « Comment faire » donne les tests à faire pendant le prochain blocage.", "Sauvegarde d'abord ce qui compte, puis fais les étapes ci-dessous dans l'ordre, en laissant deux ou trois jours entre chacune pour voir laquelle règle le problème.");
            head.Pin = 1;
            items.Add(head);
            items.AddRange(FreezePlan.Steps(r, false, null, true, "on"));
            Render();
            UpdateInstallButton();
        }

        public void FirstShow()
        {
            if (started) return;
            started = true;
            StartScan();
        }

        // =============================================================== analyse

        public async void StartScan()
        {
            if (scanning || installing) return;
            scanning = true;
            lock (items) items.Clear();
            scanBtn.IsEnabled = false; installBtn.IsEnabled = false; copyBtn.IsEnabled = false;
            summary.Text = "Analyse en cours…";
            status.Text = "";
            SetProgress(0.02);
            Render();

            if (demo)
            {
                // rendu hors écran : analyse complète, synchrone (rien n'est installé)
                try
                {
                    hw = Checks.ReadHardware();
                    machine.Text = hw.Summary; machine.ToolTip = hw.Summary;
                    var all = new List<Item>();
                    Scanner.Run(hw, (found, done, total) => { lock (all) all.AddRange(found); }).Wait();
                    lock (items) items.AddRange(all);
                }
                catch (Exception e) { status.Text = "Erreur : " + e.Message; }
                ScanEnded();
                return;
            }

            try
            {
                if (hw == null) hw = await Task.Run(() => Checks.ReadHardware());
                machine.Text = hw.Summary; machine.ToolTip = hw.Summary;
                await Scanner.Run(hw, (found, done, total) => root.Dispatcher.Invoke(new Action(() =>
                {
                    lock (items) items.AddRange(found);
                    SetProgress((double)done / total);
                    status.Text = "Vérification " + done + " sur " + total + "…";
                    Render();
                })));
            }
            catch (Exception e) { status.Text = "Erreur : " + e.Message; }
            ScanEnded();
            if (!Shell.Current.IsActive) Shell.Current.Toast("PC à Jour : analyse terminée", "");
        }

        void ScanEnded()
        {
            scanning = false;
            scanBtn.IsEnabled = true; copyBtn.IsEnabled = true;
            SetProgress(0);
            if (!status.Text.StartsWith("Erreur") && !demo && !Shell.Current.Still)
                try { var hl = HomeLine(); if (hl.Text != NotYet) Json.Save(MemoFile, new HomeMemo { Text = hl.Text, Warn = hl.Kind == HomeStatus.Tone.Warn, When = DateTime.Now }); } catch { }
            if (!status.Text.StartsWith("Erreur"))
                status.Text = "Analyse terminée à " + DateTime.Now.ToString("HH:mm") + ". Rien n'est installé sans ton clic.";
            Render();
        }

        void SetProgress(double v) { progress = v; UpdateBar(); }
        void UpdateBar() { barFill.Width = Math.Max(0, barHost.ActualWidth * progress); barHost.Opacity = progress > 0 ? 1 : 0.5; }

        // =============================================================== affichage

        bool IsIgnored(Item i) { return i.Status != St.Ok && ignored.Contains(i.Key); }
        IEnumerable<Item> Active { get { return items.Where(i => !IsIgnored(i)); } }
        int Count(St s) { return Active.Count(i => i.Status == s); }

        void Render()
        {
            list.Children.Clear();
            ((TextBlock)hideBtn.Content).Text = hideOk ? "Tout afficher" : "Masquer ce qui est à jour";
            var hidden = Active.Count(i => i.Status == St.Ok || i.Status == St.Info);
            foreach (var section in Sections.Order.Concat(new[] { "Ignorés" }))
            {
                var rows = (section == "Ignorés" ? items.Where(IsIgnored) : Active.Where(i => i.Section == section && (!hideOk || (i.Status != St.Ok && i.Status != St.Info))))
                    .OrderBy(i => i.Pin == 0 ? int.MaxValue : i.Pin).ThenBy(i => Rank(i.Status)).ThenBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
                if (rows.Count == 0) continue;
                list.Children.Add(Ui.Text((section == "Ignorés" ? "IGNORÉS (NON COMPTÉS)" : section.ToUpper()), 11.5, FontWeights.SemiBold, "FaintText", new Thickness(4, 16, 0, 8)));
                var inner = new StackPanel();
                for (int i = 0; i < rows.Count; i++) inner.Children.Add(Row(rows[i], i > 0));
                list.Children.Add(Ui.Card(inner, new Thickness(0)));
            }
            if (hideOk && hidden > 0 && !scanning)
                list.Children.Add(Ui.Text(hidden + " élément" + (hidden > 1 ? "s" : "") + " à jour masqué" + (hidden > 1 ? "s" : "") + ".", 12.5, FontWeights.Normal, "FaintText", new Thickness(4, 16, 0, 0)));
            if (items.Count == 0 && !scanning && !started)
                list.Children.Add(Ui.Text("Les résultats apparaîtront ici.", 13, FontWeights.Normal, "SubText", new Thickness(4, 20, 0, 0)));
            RenderHeader();
        }

        static int Rank(St s)
        {
            switch (s)
            {
                case St.Error: return 0;
                case St.Update: return 1;
                case St.Tune: return 2;
                case St.Check: return 3;
                case St.Info: return 4;
                default: return 5;
            }
        }

        /// <summary>Ligne de l'accueil (lue hors du fil de l'interface : liste recopiée).</summary>
        public HomeStatus HomeLine()
        {
            if (scanning) return new HomeStatus("Analyse en cours…", HomeStatus.Tone.Live);
            List<Item> copy;
            lock (items) copy = items.ToList();
            if (copy.Count == 0) return new HomeStatus(NotYet, HomeStatus.Tone.Neutral);
            return HomeLine(copy.Where(i => !IsIgnored(i)).ToList());
        }

        /// <summary>La ligne de l'accueil pour ces résultats, ceux mis de côté déjà retirés (pur).</summary>
        public static HomeStatus HomeLine(List<Item> copy)
        {
            // un plan de blocage en cours passe avant le simple décompte
            var step = copy.FirstOrDefault(i => i.Title.StartsWith("Blocages, étape ") && (i.Status == St.Tune || i.Status == St.Check || i.Status == St.Update));
            if (step != null)
            {
                int c = step.Title.IndexOf(" : ");
                return new HomeStatus("PC qui se fige : " + (c > 10 ? step.Title.Substring(10, c - 10) : "plan") + " à faire", HomeStatus.Tone.Warn);
            }
            int n = copy.Count(i => i.Status == St.Update || i.Status == St.Tune || i.Status == St.Check);
            int e = copy.Count(i => i.Status == St.Error);
            if (n > 0) return new HomeStatus(n + " point" + (n > 1 ? "s" : "") + " à traiter", HomeStatus.Tone.Warn);
            if (e > 0) return new HomeStatus(e + " élément" + (e > 1 ? "s" : "") + " non vérifié" + (e > 1 ? "s" : ""), HomeStatus.Tone.Warn);
            return new HomeStatus("Ton PC est à jour", HomeStatus.Tone.Good);
        }

        void RenderHeader()
        {
            int upd = Count(St.Update), tune = Count(St.Tune), chk = Count(St.Check), ok = Count(St.Ok), err = Count(St.Error);
            counters.Children.Clear();
            counters.Children.Add(Counter(upd, "mises à jour", St.Update));
            counters.Children.Add(Counter(tune, "réglages à corriger", St.Tune));
            counters.Children.Add(Counter(chk, "à vérifier", St.Check));
            counters.Children.Add(Counter(ok, "à jour", St.Ok));
            if (err > 0) counters.Children.Add(Counter(err, "non vérifiés", St.Error));
            if (!scanning && items.Count > 0)
            {
                int n = upd + tune + chk;
                summary.Text = n > 0 ? n + " point" + (n > 1 ? "s" : "") + " à traiter"
                             : err > 0 ? err + " élément" + (err > 1 ? "s" : "") + " non vérifié" + (err > 1 ? "s" : "") + " (relance l'analyse)"
                             : "Ton PC est à jour";
            }
            UpdateInstallButton();
        }

        UIElement Counter(int n, string label, St s)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 22, 0) };
            p.Children.Add(new TextBlock { Text = n.ToString(), FontSize = 16, FontWeight = FontWeights.Bold, Foreground = StatusBrush(s), VerticalAlignment = VerticalAlignment.Center });
            var lab = Ui.Text(label, 12.5, FontWeights.Normal, "SubText", new Thickness(7, 0, 0, 0));
            lab.VerticalAlignment = VerticalAlignment.Center;
            p.Children.Add(lab);
            return p;
        }

        void UpdateInstallButton()
        {
            int n = Active.Count(i => i.Installable && i.Selected);
            var lbl = installBtn.Content as StackPanel;
            var t = lbl != null ? lbl.Children.OfType<TextBlock>().LastOrDefault() : null;
            var sel = Active.Where(i => i.Installable && i.Selected).ToList();
            string verb = sel.Count > 0 && sel.All(i => i.Kind == "fix") ? "Réparer" : sel.Any(i => i.Kind == "fix") ? "Installer et réparer" : "Installer";
            if (t != null) t.Text = n > 0 ? verb + " (" + n + ")" : "Installer";
            installBtn.IsEnabled = n > 0 && !scanning && !installing;
            var installable = Active.Where(i => i.Installable).ToList();
            selBtn.Visibility = installable.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            selBtn.IsEnabled = !installing;
            ((TextBlock)selBtn.Content).Text = installable.Count > 0 && installable.All(i => i.Selected) ? "Tout décocher" : "Tout cocher";
        }

        static Color StatusColor(St s)
        {
            switch (s)
            {
                case St.Ok: return Modules.C("#34D399");
                case St.Update: return Modules.C("#38BDF8");
                case St.Check: return Modules.C("#FBBF24");
                case St.Tune: return Modules.C("#FB923C");
                case St.Error: return Modules.C("#F87171");
                default: return Modules.C("#9CA3B4");
            }
        }
        static SolidColorBrush StatusBrush(St s) { return new SolidColorBrush(StatusColor(s)); }

        static string StatusText(St s)
        {
            switch (s)
            {
                case St.Ok: return "À jour";
                case St.Update: return "Mise à jour";
                case St.Check: return "À vérifier";
                case St.Tune: return "À corriger";
                case St.Error: return "Non vérifié";
                default: return "Info";
            }
        }

        UIElement Row(Item it, bool separator)
        {
            var g = new Grid { Margin = new Thickness(16, 11, 14, 11) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MaxWidth = 230 });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            if (it.Installable)
            {
                var c = new CheckBox { Style = (Style)Application.Current.FindResource("Tick"), IsChecked = it.Selected, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
                c.Click += (s, e) => { it.Selected = c.IsChecked == true; UpdateInstallButton(); };
                g.Children.Add(c);
            }

            var col = StatusColor(it.Status);
            var badge = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 3, 9, 4), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(Color.FromArgb(0x26, col.R, col.G, col.B)) };
            badge.Child = new TextBlock { Text = StatusText(it.Status), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(col) };
            Grid.SetColumn(badge, 1); g.Children.Add(badge);

            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
            var title = Ui.Text(it.Title, 13.5, FontWeights.SemiBold, "Text", new Thickness(0));
            title.TextWrapping = TextWrapping.Wrap;
            mid.Children.Add(title);
            if (!string.IsNullOrEmpty(it.Detail))
            {
                var d = Ui.Text(it.Detail, 12, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0));
                d.TextWrapping = TextWrapping.Wrap;
                mid.Children.Add(d);
            }
            Grid.SetColumn(mid, 2); g.Children.Add(mid);

            if (it.Installed != null || it.Latest != null)
            {
                string v = (it.Installed ?? "?") + (it.Latest != null && it.Latest != it.Installed ? "  →  " + it.Latest : "");
                var ver = Ui.Text(v, 12, FontWeights.Normal, "SubText", new Thickness(0, 0, 12, 0), TextAlignment.Right);
                ver.VerticalAlignment = VerticalAlignment.Center;
                ver.TextWrapping = TextWrapping.Wrap;
                Grid.SetColumn(ver, 3); g.Children.Add(ver);
            }

            var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (it.Help != null) acts.Children.Add(Small("Comment faire", () => MessageBox.Show(Shell.Current, it.Help, it.Title, MessageBoxButton.OK, MessageBoxImage.Information)));
            if (it.LinkUrl != null) acts.Children.Add(Small(it.LinkText, () => Open(it.LinkUrl)));
            if (it.Status != St.Ok && it.Status != St.Info)
            {
                bool off = ignored.Contains(it.Key);
                acts.Children.Add(Small(off ? "Ne plus ignorer" : "Ignorer", () =>
                {
                    if (off) ignored.Remove(it.Key); else ignored.Add(it.Key);
                    if (!demo) Ignores.Save(ignored);
                    Render();
                }));
            }
            Grid.SetColumn(acts, 4); g.Children.Add(acts);

            var b = new Border { Child = g, BorderThickness = new Thickness(0, separator ? 1 : 0, 0, 0) };
            b.SetResourceReference(Border.BorderBrushProperty, "Line");
            return b;
        }

        static Button Small(string text, Action click)
        {
            var b = Ui.Button("Ghost", new TextBlock { Text = text }, click);
            b.Padding = new Thickness(11, 5, 11, 6);
            b.FontSize = 12;
            b.Margin = new Thickness(6, 0, 0, 0);
            return b;
        }

        static void Open(string target)
        {
            if (target != null && target.StartsWith("module:")) { Shell.Current.Navigate(target.Substring(7)); return; }
            if (target == Witness.OnUrl || target == Witness.OffUrl)
            {
                Witness.Set(target == Witness.OnUrl, true);
                Shell.Current.Toast(target == Witness.OnUrl ? "Témoin de blocage allumé" : "Témoin de blocage éteint", "Relance l'analyse pour mettre la page à jour.");
                return;
            }
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception e) { Shell.Current.Toast("Impossible d'ouvrir : " + e.Message, ""); }
        }

        void CopyReport()
        {
            var sb = new StringBuilder();
            sb.AppendLine("PC à Jour (MyDashboard " + AppInfo.Version + ") · " + DateTime.Now.ToString("dd/MM/yyyy HH:mm"));
            if (hw != null) sb.AppendLine(hw.Summary + "  ·  BIOS " + hw.BiosVersion);
            sb.AppendLine(summary.Text);
            foreach (var section in Sections.Order)
            {
                var rows = Active.Where(i => i.Section == section).OrderBy(i => i.Pin == 0 ? int.MaxValue : i.Pin).ThenBy(i => Rank(i.Status)).ToList();
                if (rows.Count == 0) continue;
                sb.AppendLine().AppendLine("== " + section + " ==");
                foreach (var i in rows)
                {
                    string v = i.Installed == null && i.Latest == null ? "" : "  [" + (i.Installed ?? "?") + (i.Latest != null && i.Latest != i.Installed ? " -> " + i.Latest : "") + "]";
                    sb.AppendLine("- " + StatusText(i.Status) + " : " + i.Title + v);
                    if (i.Status != St.Ok && !string.IsNullOrEmpty(i.Detail)) sb.AppendLine("    " + i.Detail.Replace("\n", " "));
                }
            }
            var ign = items.Where(IsIgnored).ToList();
            if (ign.Count > 0) sb.AppendLine().AppendLine("Ignorés : " + string.Join(", ", ign.Select(i => i.Title)));
            try
            {
                Clipboard.SetText(sb.ToString());
                Shell.Current.Toast("Rapport copié : colle-le avec Ctrl+V", "");
            }
            catch (Exception e) { status.Text = "Copie impossible : " + e.Message; }
        }

        async void InstallSelected()
        {
            var chosen = Active.Where(i => i.Installable && i.Selected).ToList();
            if (chosen.Count == 0) return;
            int fixes = chosen.Count(i => i.Kind == "fix");
            string text = (fixes == chosen.Count ? fixes + " réparation(s) vont être faites." : fixes > 0 ? (chosen.Count - fixes) + " mise(s) à jour vont être installées et " + fixes + " réparation(s) faites." : chosen.Count + " mise(s) à jour vont être installées.") + "\n\n"
                + "Windows va demander l'autorisation administrateur. Ferme les applis concernées, sinon elles peuvent échouer. "
                + "En validant, tu acceptes aussi les conditions de licence des logiciels mis à jour.";
            if (chosen.Any(i => i.Kind != "winget")) text += "\n\nUn point de restauration sera créé avant les pilotes et les mises à jour Windows.";
            if (MessageBox.Show(Shell.Current, text, "PC à Jour", MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) return;

            var args = AdminRun.Flag + " " + string.Join(" ", chosen.Select(i => "\"" + i.Kind + "=" + i.Payload + "\""));
            var psi = new ProcessStartInfo(Updater.ExePath, args) { UseShellExecute = true, Verb = "runas" };
            Process p;
            try { p = Process.Start(psi); }
            catch (Win32Exception) { return; }   // fenêtre de Windows refusée
            installing = true;
            installBtn.IsEnabled = false; scanBtn.IsEnabled = false;
            status.Text = "Installation en cours dans l'autre fenêtre…";
            await Task.Run(() => p.WaitForExit());
            installing = false;
            StartScan();
        }
    }

    /// <summary>Éléments que l'utilisateur a choisi d'ignorer, gardés d'une analyse à l'autre.</summary>
    public static class Ignores
    {
        static readonly string Dir = Path.Combine(MyDashboard.AppInfo.Dir, "pcajour");
        static string FilePath { get { return Path.Combine(Dir, "ignores.txt"); } }
        static readonly string OldFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PCaJour", "ignores.txt");

        /// <summary>Reprend une fois la liste de l'ancien PC à Jour (copie, l'original reste intact).</summary>
        public static void MigrateFromStandalone()
        {
            try
            {
                if (File.Exists(FilePath) || !File.Exists(OldFile)) return;
                Directory.CreateDirectory(Dir);
                File.Copy(OldFile, FilePath);
            }
            catch { }
        }

        public static HashSet<string> Load()
        {
            try { return new HashSet<string>(File.ReadAllLines(FilePath).Where(l => l.Trim() != "")); }
            catch { return new HashSet<string>(); }
        }

        public static void Save(HashSet<string> keys)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllLines(FilePath, keys.OrderBy(k => k));
            }
            catch { }
        }
    }

    /// <summary>
    /// Processus administrateur lancé pour installer : MyDashboard.exe --pcajour-do "wu=…" "winget=…" "nv=…"
    /// (--dry-run ne change rien au système, --log fichier écrit le journal et ferme la fenêtre à la fin).
    /// </summary>
    public static class AdminRun
    {
        public const string Flag = "--pcajour-do";
        public static string LogFile;

        public static void Run(List<string> a)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            app.DispatcherUnhandledException += (s, e) =>
            {
                MessageBox.Show("Erreur inattendue :\n\n" + e.Exception.Message, "PC à Jour", MessageBoxButton.OK, MessageBoxImage.Warning);
                e.Handled = true;
            };
            app.Resources.MergedDictionaries.Add((ResourceDictionary)MyDashboard.Program.LoadXaml("Theme.xaml"));
            bool dry = a.Contains("--dry-run");
            int log = a.IndexOf("--log");
            if (log >= 0 && log + 1 < a.Count) LogFile = a[log + 1];
            int run = a.IndexOf(Flag);
            // réglages d'Optimisation et clé d'Activation : sans fenêtre, le code de sortie donne le nombre d'échecs
            if (a.Contains(SilentAdmin.Flag)) { Environment.Exit(SilentAdmin.Run(a.Skip(run + 1).Where(j => j.StartsWith("tweak=") || j.StartsWith("key=")).ToList())); return; }
            var jobs = a.Skip(run + 1).Where(j => Array.IndexOf(new[] { "wu", "winget", "nv", "fix" }, j.Split('=')[0]) >= 0).ToList();
            app.Run(new RunWindow(jobs, dry, LogFile != null));
        }
    }

    /// <summary>Fenêtre du processus administrateur : déroule les installations et affiche le journal.</summary>
    public class RunWindow : Window
    {
        readonly TextBox box;
        readonly ProgressBar bar = new ProgressBar { Height = 4, BorderThickness = new Thickness(0), Background = Brushes.Transparent, IsIndeterminate = true, Maximum = 1 };
        readonly TextBlock head;

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public RunWindow(List<string> jobs, bool dryRun, bool autoClose)
        {
            Title = "PC à Jour : installation";
            Width = 760; Height = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = new SolidColorBrush(Modules.C("#0E1016"));
            SetResourceReference(FontFamilyProperty, "Ui");
            SourceInitialized += (s, e) => { int on = 1; try { DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref on, 4); } catch { } };
            bar.Foreground = new SolidColorBrush(Modules.C("#10B981"));

            head = Ui.Text(dryRun ? "Test à blanc en cours…" : "Installation en cours…", 20, FontWeights.SemiBold, "Text", new Thickness(22, 18, 22, 12));
            box = new TextBox
            {
                IsReadOnly = true, Background = new SolidColorBrush(Modules.C("#171A23")), Foreground = Ui.Res("Text"), BorderThickness = new Thickness(0),
                FontFamily = new FontFamily("Consolas"), FontSize = 12.5, Padding = new Thickness(12), Margin = new Thickness(22, 10, 22, 22),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.Wrap
            };
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());
            root.Children.Add(head);
            Grid.SetRow(bar, 1); root.Children.Add(bar);
            Grid.SetRow(box, 2); root.Children.Add(box);
            Content = root;

            var ins = new Installer(Log, v => Dispatcher.BeginInvoke(new Action(() => { bar.IsIndeterminate = false; bar.Value = v; })), dryRun);
            bool running = true;
            // fermer en pleine installation couperait winget ou Windows Update au milieu
            Closing += (s, e) =>
            {
                if (!running) return;
                if (MessageBox.Show(this, "L'installation est en cours. La couper maintenant peut laisser un programme à moitié mis à jour.\n\nFermer quand même ?",
                        "PC à Jour", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) e.Cancel = true;
            };
            ContentRendered += async (s, e) =>
            {
                await Task.Run(() => ins.Run(jobs));
                running = false;
                bar.IsIndeterminate = false; bar.Value = 0;
                head.Text = ins.Failures == 0 ? "Terminé" : "Terminé avec " + ins.Failures + " échec(s)";
                if (autoClose) Close();
            };
        }

        void Log(string line)
        {
            Dispatcher.BeginInvoke(new Action(() => { box.AppendText(line + "\n"); box.ScrollToEnd(); }));
            if (AdminRun.LogFile != null) try { File.AppendAllText(AdminRun.LogFile, line + "\n"); } catch { }
        }
    }
}
