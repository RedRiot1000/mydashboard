using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyDashboard.DisqueApp
{
    /// <summary>Choix gardés d'une fois sur l'autre (catégories cochées).</summary>
    public class CleanPrefs
    {
        public List<string> On { get; set; }
        public List<string> Off { get; set; }
        public CleanPrefs() { On = new List<string>(); Off = new List<string>(); }
        static string FilePath { get { return Path.Combine(AppInfo.Dir, "disque", "nettoyeur.json"); } }
        public static CleanPrefs Load() { return Json.Load<CleanPrefs>(FilePath) ?? new CleanPrefs(); }
        public void Save() { Json.Save(FilePath, this); }
    }

    /// <summary>L'écran « Nettoyer » d'Espace disque : catégories mesurées, cochées, puis vidées en un clic.</summary>
    public class CleanView : Grid
    {
        class Row
        {
            public CleanCat Cat;
            public CheckBox Check;
            public TextBlock Size, Status;
            public bool Selected { get { return Check.IsChecked == true; } }
        }

        readonly bool demo, isAdmin;
        readonly Action relaunchAdmin;
        readonly List<Row> rows = new List<Row>();
        readonly CleanPrefs prefs;
        readonly TextBlock bigText, bigSub, status;
        readonly Button cleanBtn, measureBtn;
        readonly TextBlock cleanText;
        readonly ProgressBar bar;
        readonly Border adminBar;
        volatile bool cancel;
        bool measuring, cleaning, measuredOnce;
        // registre orphelin et périphériques fantômes
        List<RegIssue> regs = new List<RegIssue>();
        List<GhostDevice> devs = new List<GhostDevice>();
        readonly StackPanel regPanel = new StackPanel();
        readonly TextBlock regStatus;
        readonly Button fixBtn, simBtn;
        readonly ScrollViewer listScroll;
        readonly FrameworkElement regAnchor;
        bool regScanning, fixing, regScanned;

        public bool Busy { get { return cleaning || fixing; } }
        public void Cancel() { cancel = true; }

        public CleanView(bool demo, bool isAdmin, Action relaunchAdmin)
        {
            this.demo = demo; this.isAdmin = isAdmin; this.relaunchAdmin = relaunchAdmin;
            prefs = demo ? new CleanPrefs() : CleanPrefs.Load();
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());

            // --- résumé + boutons ---
            var head = new DockPanel();
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(btns, Dock.Right);
            measureBtn = Ui.Button("Ghost", Ui.IconLabel("", "Remesurer"), () => StartMeasure(false));
            measureBtn.Margin = new Thickness(0, 0, 10, 0);
            btns.Children.Add(measureBtn);
            simBtn = Ui.Button("Ghost", Ui.IconLabel("\uE9D9", "Simuler"), Simulate);
            simBtn.Margin = new Thickness(0, 0, 10, 0);
            simBtn.ToolTip = "Montre ce que le nettoyage ferait (fichiers, registre, périphériques) sans rien toucher.";
            btns.Children.Add(simBtn);
            cleanText = new TextBlock { Text = "Nettoyer" };
            var cl = new StackPanel { Orientation = Orientation.Horizontal };
            var cg = Ui.Icon("", 13); cg.Margin = new Thickness(0, 1, 9, 0); cg.Foreground = Brushes.White;
            cl.Children.Add(cg); cl.Children.Add(cleanText);
            cleanBtn = Ui.Button("Primary", cl, OnCleanClick);
            btns.Children.Add(cleanBtn);
            head.Children.Add(btns);

            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            bigText = Ui.Text("…", 26, FontWeights.Bold, "Text", new Thickness(0));
            line.Children.Add(bigText);
            bigSub = Ui.Text("à libérer", 13.5, FontWeights.Normal, "SubText", new Thickness(10, 0, 0, 3));
            bigSub.VerticalAlignment = VerticalAlignment.Bottom;
            line.Children.Add(bigSub);
            left.Children.Add(line);
            status = Ui.Text("Mesure de ce qui peut être nettoyé…", 12.5, FontWeights.Normal, "FaintText", new Thickness(1, 3, 0, 0));
            status.TextTrimming = TextTrimming.CharacterEllipsis;
            left.Children.Add(status);
            head.Children.Add(left);

            var headStack = new StackPanel();
            headStack.Children.Add(head);
            bar = new ProgressBar { Height = 6, Margin = new Thickness(0, 12, 0, 0), Maximum = 1, Visibility = Visibility.Collapsed, BorderThickness = new Thickness(0), Background = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)) };
            bar.SetResourceReference(Control.ForegroundProperty, "AccentSolid");
            headStack.Children.Add(bar);
            var headCard = new Border { Child = headStack, Padding = new Thickness(20, 16, 20, 16), Margin = new Thickness(0, 0, 0, 12) };
            headCard.SetResourceReference(StyleProperty, "CardBox");
            Children.Add(headCard);

            // --- droits administrateur ---
            var adm = new DockPanel();
            var ab = new Button { Content = "Relancer en administrateur", VerticalAlignment = VerticalAlignment.Center };
            ab.SetResourceReference(StyleProperty, "Ghost");
            ab.Padding = new Thickness(12, 6, 12, 6);
            ab.Click += (s, e) => { if (relaunchAdmin != null) relaunchAdmin(); };
            DockPanel.SetDock(ab, Dock.Right);
            adm.Children.Add(ab);
            var ai = Ui.Icon("", 14); ai.Foreground = new SolidColorBrush(Modules.C("#FBBF24")); ai.Margin = new Thickness(0, 0, 10, 0); ai.VerticalAlignment = VerticalAlignment.Center;
            adm.Children.Add(ai);
            var at = new TextBlock { Text = "Mode normal : les fichiers de Windows (mises à jour, temporaires système, rapports de plantage) ne peuvent pas être nettoyés sans les droits administrateur.",
                FontSize = 12.5, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Modules.C("#E8DCC4")) };
            adm.Children.Add(at);
            adminBar = new Border { Child = adm, CornerRadius = new CornerRadius(11), Padding = new Thickness(14, 9, 14, 9), Margin = new Thickness(0, 0, 0, 12),
                Background = new SolidColorBrush(Color.FromArgb(0x1A, 0xF5, 0x9E, 0x0B)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xF5, 0x9E, 0x0B)),
                BorderThickness = new Thickness(1), Visibility = Visibility.Collapsed };
            SetRow(adminBar, 1);
            Children.Add(adminBar);

            // --- catégories ---
            var list = new StackPanel { Margin = new Thickness(6, 8, 6, 8) };
            bool first = true;
            foreach (var c in Cleaner.Categories())
            {
                var r = new Row { Cat = c };
                bool on = prefs.On.Contains(c.Id) || (c.DefaultOn && !prefs.Off.Contains(c.Id));
                var g = new Grid { Margin = new Thickness(10, 9, 14, 9) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
                var row = r;
                r.Check = Ui.Toggle("", on, v => { Remember(row.Cat.Id, v); UpdateTotals(); });
                r.Check.VerticalAlignment = VerticalAlignment.Center;
                r.Check.Margin = new Thickness(0, 0, 14, 0);
                g.Children.Add(r.Check);
                var tile = Ui.GlyphTile(c.Glyph, 34, 15, 10, c.Careful ? new[] { Modules.C("#64748B"), Modules.C("#475569"), Modules.C("#334155") } : null);
                tile.Effect = null;
                tile.Margin = new Thickness(0, 0, 14, 0);
                Grid.SetColumn(tile, 1);
                g.Children.Add(tile);
                var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
                var tl = new StackPanel { Orientation = Orientation.Horizontal };
                tl.Children.Add(Ui.Text(c.Title, 14, FontWeights.SemiBold, "Text", new Thickness(0)));
                if (c.Careful)
                {
                    var pill = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                        Background = new SolidColorBrush(Color.FromArgb(0x26, 0xF5, 0x9E, 0x0B)) };
                    pill.Child = new TextBlock { Text = "à savoir", FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Modules.C("#FCD34D")) };
                    tl.Children.Add(pill);
                }
                txt.Children.Add(tl);
                var d = Ui.Text(c.Desc, 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0));
                d.TextWrapping = TextWrapping.Wrap;
                txt.Children.Add(d);
                Grid.SetColumn(txt, 2);
                g.Children.Add(txt);
                var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
                r.Size = Ui.Text("…", 15, FontWeights.SemiBold, "Text", new Thickness(0), TextAlignment.Right);
                r.Status = Ui.Text("", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0), TextAlignment.Right);
                right.Children.Add(r.Size); right.Children.Add(r.Status);
                Grid.SetColumn(right, 3);
                g.Children.Add(right);

                UIElement item = g;
                if (!first)
                {
                    var b = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = g };
                    b.SetResourceReference(Border.BorderBrushProperty, "Line");
                    item = b;
                }
                first = false;
                list.Children.Add(item);
                rows.Add(r);
            }
            var foot = Ui.Text("Seuls des caches et des fichiers temporaires connus sont supprimés : jamais tes documents, photos, jeux ou sauvegardes. "
                + "Ce qui est en cours d'utilisation est laissé en place.", 11.5, FontWeights.Normal, "FaintText", new Thickness(16, 6, 16, 8));
            foot.TextWrapping = TextWrapping.Wrap;
            list.Children.Add(foot);

            // --- registre et périphériques ---
            var rh = new DockPanel { Margin = new Thickness(10, 14, 14, 4) };
            var rbtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(rbtns, Dock.Right);
            var openBk = Ui.Button("Ghost", Ui.IconLabel("\uE8B7", "Sauvegardes du registre"), OpenBackups);
            openBk.Margin = new Thickness(0, 0, 10, 0);
            rbtns.Children.Add(openBk);
            fixBtn = Ui.Button("Primary", Ui.IconLabel("\uE90F", "Corriger la sélection"), OnFixClick);
            rbtns.Children.Add(fixBtn);
            rh.Children.Add(rbtns);
            var rtitle = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            rtitle.Children.Add(Ui.Text("Registre et périphériques", 16, FontWeights.SemiBold, "Text", new Thickness(0)));
            regStatus = Ui.Text("Recherche…", 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0));
            regStatus.TextWrapping = TextWrapping.Wrap;
            rtitle.Children.Add(regStatus);
            rh.Children.Add(rtitle);
            var sep = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 8, 0, 0), Child = rh };
            sep.SetResourceReference(Border.BorderBrushProperty, "Line");
            regAnchor = sep;
            list.Children.Add(sep);
            list.Children.Add(regPanel);
            var rfoot = Ui.Text("Seules les entrées sûres sont proposées : un programme désinstallé dont le fichier n'existe plus sur un disque interne, "
                + "un périphérique débranché (USB, écran, casque, téléphone…) qui se réinstallera tout seul si tu le rebranches. "
                + "Chaque clé du registre est sauvegardée en .reg avant d'être retirée (double-clic dessus pour la remettre), et un point de restauration est créé.",
                11.5, FontWeights.Normal, "FaintText", new Thickness(16, 6, 16, 10));
            rfoot.TextWrapping = TextWrapping.Wrap;
            list.Children.Add(rfoot);

            var sv = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            listScroll = sv;
            var listCard = new Border { Child = sv, Padding = new Thickness(0) };
            listCard.SetResourceReference(StyleProperty, "CardBox");
            SetRow(listCard, 2);
            Children.Add(listCard);

            if (demo) FillDemo();
            UpdateTotals();
        }

        void Remember(string id, bool on)
        {
            prefs.On.Remove(id); prefs.Off.Remove(id);
            (on ? prefs.On : prefs.Off).Add(id);
            if (!demo) prefs.Save();
        }

        /// <summary>Page affichée : première mesure.</summary>
        public void Shown()
        {
            if (!measuredOnce && !demo) StartMeasure(false);
        }

        // =============================================================== registre et périphériques

        void StartRegScan()
        {
            if (regScanning || fixing || demo) return;
            regScanning = true;
            regStatus.Text = "Recherche des entrées orphelines et des périphériques débranchés…";
            SetButtons();
            List<RegIssue> r = null; List<GhostDevice> d = null;
            Task.Run(() => { try { r = RegClean.Scan(); } catch { } try { d = RegClean.ScanDevices(); } catch { } })
                .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    regs = r ?? new List<RegIssue>(); devs = d ?? new List<GhostDevice>();
                    regScanning = false; regScanned = true;
                    RenderReg(null);
                })));
        }

        void RenderReg(string after)
        {
            regPanel.Children.Clear();
            if (regs.Count > 0) regPanel.Children.Add(SubHead("Entrées du registre orphelines", regs.Count, () => regs.Cast<object>()));
            foreach (var i in regs)
            {
                var it = i;
                regPanel.Children.Add(PickRow(i.Selected, v => { it.Selected = v; SetButtons(); }, i.Title, i.Kind + "  ·  " + i.Detail, i.Machine ? "admin" : null));
            }
            if (devs.Count > 0) regPanel.Children.Add(SubHead("Périphériques fantômes", devs.Count, () => devs.Cast<object>()));
            foreach (var d in devs)
            {
                var dv = d;
                regPanel.Children.Add(PickRow(d.Selected, v => { dv.Selected = v; SetButtons(); }, d.Name, RegClean.ClassLabel(d.Class) + "  ·  débranché, Windows en garde la trace", "admin"));
            }
            if (after != null) regStatus.Text = after;
            else if (regs.Count + devs.Count == 0) regStatus.Text = "Rien à corriger : pas d'entrée orpheline ni de périphérique fantôme.";
            else regStatus.Text = regs.Count + " entrée" + (regs.Count > 1 ? "s" : "") + " du registre orpheline" + (regs.Count > 1 ? "s" : "") + ", "
                + devs.Count + " périphérique" + (devs.Count > 1 ? "s" : "") + " fantôme" + (devs.Count > 1 ? "s" : "") + ". Coche ce que tu veux retirer, puis « Corriger la sélection ».";
            SetButtons();
        }

        UIElement SubHead(string text, int count, Func<IEnumerable<object>> items)
        {
            var dp = new DockPanel { Margin = new Thickness(16, 10, 16, 2) };
            var all = new TextBlock { Text = "Tout cocher / décocher", FontSize = 11.5, Cursor = System.Windows.Input.Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
            all.SetResourceReference(TextBlock.ForegroundProperty, "AccentSolid");
            all.MouseLeftButtonUp += (s, e) =>
            {
                var l = items().ToList();
                bool any = l.Any(o => !IsSel(o));
                foreach (var o in l) { var ri = o as RegIssue; if (ri != null) ri.Selected = any; var gd = o as GhostDevice; if (gd != null) gd.Selected = any; }
                RenderReg(regStatus.Text);
            };
            DockPanel.SetDock(all, Dock.Right);
            dp.Children.Add(all);
            dp.Children.Add(Ui.Text(text + "  (" + count + ")", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0)));
            return dp;
        }

        static bool IsSel(object o) { var ri = o as RegIssue; if (ri != null) return ri.Selected; var gd = o as GhostDevice; return gd != null && gd.Selected; }

        UIElement PickRow(bool on, Action<bool> changed, string title, string detail, string pill)
        {
            var g = new Grid { Margin = new Thickness(16, 5, 16, 5) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var cb = new CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), IsEnabled = !fixing };
            cb.Checked += (s, e) => changed(true);
            cb.Unchecked += (s, e) => changed(false);
            g.Children.Add(cb);
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var t = Ui.Text(title, 13, FontWeights.Medium, "Text", new Thickness(0));
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            sp.Children.Add(t);
            var d = Ui.Text(detail, 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0));
            d.TextTrimming = TextTrimming.CharacterEllipsis; d.ToolTip = detail;
            sp.Children.Add(d);
            Grid.SetColumn(sp, 1); g.Children.Add(sp);
            if (pill != null && !isAdmin)
            {
                var b = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                    Background = new SolidColorBrush(Color.FromArgb(0x26, 0xF5, 0x9E, 0x0B)) };
                b.Child = new TextBlock { Text = pill, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Modules.C("#FCD34D")) };
                b.ToolTip = "Windows demandera l'autorisation au moment de corriger.";
                Grid.SetColumn(b, 2); g.Children.Add(b);
            }
            return g;
        }

        void OpenBackups()
        {
            try
            {
                Directory.CreateDirectory(RegClean.BackupRoot);
                System.Diagnostics.Process.Start("explorer.exe", "\"" + RegClean.BackupRoot + "\"");
            }
            catch { }
        }

        void OnFixClick()
        {
            var ri = regs.Where(x => x.Selected).ToList();
            var dv = devs.Where(x => x.Selected).ToList();
            if (ri.Count + dv.Count == 0 || demo || fixing) return;
            bool elevate = !isAdmin && RegClean.NeedsAdmin(ri, dv);
            var msg = "Retirer " + (ri.Count > 0 ? ri.Count + " entrée" + (ri.Count > 1 ? "s" : "") + " du registre" : "")
                + (ri.Count > 0 && dv.Count > 0 ? " et " : "") + (dv.Count > 0 ? dv.Count + " périphérique" + (dv.Count > 1 ? "s" : "") + " fantôme" + (dv.Count > 1 ? "s" : "") : "") + " ?\n\n"
                + "Un point de restauration est créé d'abord, et chaque clé est sauvegardée en .reg (bouton « Sauvegardes du registre »)."
                + (elevate ? "\n\nWindows va demander l'autorisation (droits administrateur)." : "");
            if (MessageBox.Show(Window.GetWindow(this), msg, "Espace disque", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            fixing = true;
            SetButtons();
            regStatus.Text = elevate ? "En attente de l'autorisation de Windows…" : "Correction en cours…";
            RegFixResult res = null;
            Task.Run(() =>
            {
                try
                {
                    res = elevate ? RegClean.RunElevated(ri, dv)
                        : RegClean.Fix(ri, dv, false, RegClean.NewBackupDir(), s => Dispatcher.BeginInvoke(new Action(() => regStatus.Text = s)));
                }
                catch (Exception e) { res = new RegFixResult { Error = e.Message }; }
            }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                fixing = false;
                string done;
                if (res == null) done = "Autorisation refusée : rien n'a été modifié.";
                else if (res.Error != null) done = "Échec : " + res.Error + ".";
                else done = ResultText(res);
                if (res != null && res.Error == null) Shell.Current.Toast(done, "");
                regScanned = false;
                StartRegScanThen(done);
            })));
        }

        void StartRegScanThen(string after)
        {
            regScanning = true; SetButtons();
            List<RegIssue> r = null; List<GhostDevice> d = null;
            Task.Run(() => { try { r = RegClean.Scan(); } catch { } try { d = RegClean.ScanDevices(); } catch { } })
                .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    regs = r ?? new List<RegIssue>(); devs = d ?? new List<GhostDevice>();
                    regScanning = false; regScanned = true;
                    RenderReg(after);
                })));
        }

        static string ResultText(RegFixResult r)
        {
            var parts = new List<string>();
            if (r.RegFixed > 0) parts.Add(r.RegFixed + " entrée" + (r.RegFixed > 1 ? "s" : "") + " du registre" + (r.Simulated ? (r.RegFixed > 1 ? " seraient retirées" : " serait retirée") : (r.RegFixed > 1 ? " retirées" : " retirée")));
            if (r.DevRemoved > 0) parts.Add(r.DevRemoved + " périphérique" + (r.DevRemoved > 1 ? "s" : "") + (r.Simulated ? (r.DevRemoved > 1 ? " seraient retirés" : " serait retiré") : (r.DevRemoved > 1 ? " retirés" : " retiré")));
            if (r.RegSkipped > 0) parts.Add(r.RegSkipped + " laissée" + (r.RegSkipped > 1 ? "s" : "") + " (le programme est revenu)");
            if (r.RegFailed + r.DevFailed > 0) parts.Add((r.RegFailed + r.DevFailed) + " échec" + (r.RegFailed + r.DevFailed > 1 ? "s" : ""));
            if (r.NeedAdmin > 0) parts.Add(r.NeedAdmin + " demande" + (r.NeedAdmin > 1 ? "nt" : "") + " les droits administrateur");
            if (parts.Count == 0) parts.Add("rien à faire");
            var s = string.Join(", ", parts) + ".";
            if (!r.Simulated && r.RegFixed + r.DevRemoved > 0) s += r.RestorePoint ? " Point de restauration créé." : " Pas de point de restauration (protection du système désactivée ?) : les .reg restent là.";
            return char.ToUpper(s[0]) + s.Substring(1);
        }

        // =============================================================== simulation

        void Simulate()
        {
            if (measuring || cleaning || fixing) return;
            var chosen = rows.Where(r => r.Selected && r.Cat.Measured && r.Cat.Size > 0).ToList();
            var ri = regs.Where(x => x.Selected).ToList();
            var dv = devs.Where(x => x.Selected).ToList();
            if (demo) { ShowSimulation(chosen, new RegFixResult { Simulated = true, RegFixed = ri.Count, DevRemoved = dv.Count }); return; }
            simBtn.IsEnabled = false;
            status.Tag = "sim";
            status.Text = "Simulation…";
            RegFixResult res = null;
            Task.Run(() => { try { res = RegClean.Fix(ri, dv, true, RegClean.NewBackupDir(), s => { }); } catch { res = new RegFixResult { Simulated = true }; } })
                .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => { ShowSimulation(chosen, res); SetButtons(); })));
        }

        void ShowSimulation(List<Row> chosen, RegFixResult res)
        {
            long total = chosen.Sum(r => r.Cat.Size);
            int files = chosen.Sum(r => r.Cat.RecycleBin ? 0 : r.Cat.Files);
            foreach (var r in rows) if (r.Cat.Measured) r.Status.Text = chosen.Contains(r) ? "serait vidé" : "laissé";
            status.Tag = "sim";
            status.Text = "Simulation (rien n'a été touché) : " + Fmt.Size(total) + " seraient libérés" + (files > 0 ? " (" + Fmt.Num(files) + " fichiers)" : "") + ".";
            if (regScanned || demo) RenderReg("Simulation : " + ResultText(res));
        }

        /// <summary>Rendu de vérification : la section du registre, après une simulation.</summary>
        public void DemoSimulation()
        {
            Simulate();
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
            {
                try { var p = regAnchor.TransformToAncestor((Visual)listScroll.Content).Transform(new Point(0, 0)); listScroll.ScrollToVerticalOffset(p.Y - 10); } catch { }
            }));
        }

        // =============================================================== mesure

        void StartMeasure(bool afterClean)
        {
            if (measuring || cleaning || demo) return;
            measuring = true; cancel = false; measuredOnce = true;
            SetButtons();
            if (!afterClean) { status.Tag = null; status.Text = "Mesure de ce qui peut être nettoyé…"; StartRegScan(); }
            foreach (var r in rows) { r.Size.Text = "…"; r.Status.Text = ""; r.Cat.Measured = false; }
            UpdateTotals();
            var list = rows.ToList();
            Task.Run(() =>
            {
                foreach (var r in list)
                {
                    if (cancel) break;
                    try { Cleaner.Measure(r.Cat, () => cancel); } catch { r.Cat.Measured = true; }
                    var row = r;
                    Dispatcher.BeginInvoke(new Action(() => { ShowRow(row); UpdateTotals(); }));
                }
            }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                measuring = false;
                SetButtons();
                UpdateTotals();
            })));
        }

        void ShowRow(Row r)
        {
            var c = r.Cat;
            r.Size.Text = c.Size > 0 ? Fmt.Size(c.Size) : "—";
            r.Size.Opacity = c.Size > 0 ? 1 : 0.5;
            if (c.RecycleBin) r.Status.Text = c.Files > 0 ? c.Files + " élément" + (c.Files > 1 ? "s" : "") : "vide";
            else if (c.Denied > 0 && !isAdmin) r.Status.Text = c.Size > 0 ? "en partie : admin requis" : "admin requis";
            else r.Status.Text = c.Files > 0 ? Fmt.Num(c.Files) + " fichier" + (c.Files > 1 ? "s" : "") : "rien à nettoyer";
        }

        void UpdateTotals()
        {
            long all = rows.Where(r => r.Cat.Measured).Sum(r => r.Cat.Size);
            long sel = rows.Where(r => r.Cat.Measured && r.Selected).Sum(r => r.Cat.Size);
            if (!cleaning)
            {
                bigText.Text = rows.Any(r => r.Cat.Measured) ? Fmt.Size(sel) : "…";
                bigSub.Text = "à libérer avec la sélection" + (all > sel ? "  ·  " + Fmt.Size(all) + " en tout" : "");
                if (!measuring && measuredOnce && status.Tag == null) status.Text = sel > 0 ? "Coche ce que tu veux nettoyer, puis clique sur « Nettoyer »." : "Rien à nettoyer dans la sélection.";
            }
            cleanText.Text = sel > 0 ? "Nettoyer  ·  " + Fmt.Size(sel) : "Nettoyer";
            adminBar.Visibility = !isAdmin && rows.Any(r => r.Cat.Measured && r.Cat.Denied > 0) ? Visibility.Visible : Visibility.Collapsed;
            SetButtons();
        }

        void SetButtons()
        {
            long sel = rows.Where(r => r.Cat.Measured && r.Selected).Sum(r => r.Cat.Size);
            cleanBtn.IsEnabled = !measuring && !cleaning && !fixing && sel > 0;
            measureBtn.IsEnabled = !measuring && !cleaning && !fixing && !regScanning;
            if (simBtn != null) simBtn.IsEnabled = !measuring && !cleaning && !fixing && !regScanning;
            if (fixBtn != null) fixBtn.IsEnabled = !cleaning && !fixing && !regScanning && (regs.Any(x => x.Selected) || devs.Any(x => x.Selected));
            foreach (var r in rows) r.Check.IsEnabled = !cleaning;
        }

        // =============================================================== nettoyage

        void OnCleanClick()
        {
            var chosen = rows.Where(r => r.Selected && r.Cat.Measured && r.Cat.Size > 0).ToList();
            if (chosen.Count == 0 || demo) return;
            long total = chosen.Sum(r => r.Cat.Size);
            var msg = "Nettoyer " + Fmt.Size(total) + " ?\n\n" + string.Join("\n", chosen.Select(r => "•  " + r.Cat.Title + "  (" + Fmt.Size(r.Cat.Size) + ")"))
                + "\n\nCes fichiers sont supprimés définitivement (pas de passage par la Corbeille). Ce qui est en cours d'utilisation reste en place.";
            if (MessageBox.Show(Window.GetWindow(this), msg, "Espace disque", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            cleaning = true; cancel = false;
            status.Tag = null;
            SetButtons();
            bar.Visibility = Visibility.Visible; bar.Value = 0;
            var tb = Shell.Current.TaskbarItemInfo;
            if (tb != null) tb.ProgressState = System.Windows.Shell.TaskbarItemProgressState.Normal;
            long freedTotal = 0; int locked = 0, deleted = 0;
            Task.Run(() =>
            {
                long before = 0;
                foreach (var r in chosen)
                {
                    if (cancel) break;
                    var row = r;
                    Dispatcher.BeginInvoke(new Action(() => { status.Text = "Nettoyage : " + row.Cat.Title + "…"; }));
                    long baseFreed = before;
                    CleanResult res;
                    try
                    {
                        res = Cleaner.Clean(r.Cat, () => cancel, f => Dispatcher.BeginInvoke(new Action(() =>
                        {
                            double v = total > 0 ? Math.Min(1, (double)(baseFreed + f) / total) : 1;
                            bar.Value = v;
                            if (tb != null) tb.ProgressValue = v;
                            bigText.Text = Fmt.Size(baseFreed + f);
                            bigSub.Text = "libérés";
                        })));
                    }
                    catch { res = new CleanResult(); }
                    before += res.Freed;
                    freedTotal += res.Freed; locked += res.Locked; deleted += res.Deleted;
                }
            }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                cleaning = false;
                bar.Visibility = Visibility.Collapsed;
                if (tb != null) tb.ProgressState = System.Windows.Shell.TaskbarItemProgressState.None;
                var done = Fmt.Size(freedTotal) + " libérés" + (cancel ? " (arrêté)" : "")
                    + (locked > 0 ? "  ·  " + Fmt.Num(locked) + " fichier" + (locked > 1 ? "s" : "") + " en cours d'utilisation laissé" + (locked > 1 ? "s" : "") + " en place" : "");
                Shell.Current.Toast(Fmt.Size(freedTotal) + " libérés", "");
                status.Text = "Terminé : " + done + ".";
                status.Tag = "done";
                StartMeasure(true);
            })));
        }

        // =============================================================== rendus de vérification

        void FillDemo()
        {
            var fake = new Dictionary<string, long> { { "temp", 3200L << 20 }, { "browsers", 1450L << 20 }, { "apps", 870L << 20 }, { "thumbs", 210L << 20 },
                { "crash", 1900L << 20 }, { "wu", 4100L << 20 }, { "drivers", 1300L << 20 }, { "shaders", 2600L << 20 }, { "recycle", 760L << 20 } };
            foreach (var r in rows)
            {
                long v; fake.TryGetValue(r.Cat.Id, out v);
                r.Cat.Size = v; r.Cat.Files = (int)(v >> 16); r.Cat.Measured = true;
                if (r.Cat.Id == "wu" || r.Cat.Id == "crash") r.Cat.Denied = 2;
                ShowRow(r);
            }
            measuredOnce = true;
            regs = new List<RegIssue>
            {
                new RegIssue { Kind = "Désinstallation orpheline", Title = "Ubisoft Connect", Machine = true, SubKey = "x", Target = @"C:\Program Files (x86)\Ubisoft\Ubisoft Game Launcher\Uninstall.exe",
                    Detail = @"Reste dans « Applications installées » mais son désinstalleur n'existe plus : C:\Program Files (x86)\Ubisoft\Ubisoft Game Launcher\Uninstall.exe" },
                new RegIssue { Kind = "Démarrage orphelin", Title = "Overwolf", SubKey = "x", Target = @"C:\Users\Moi\AppData\Local\Overwolf\OverwolfLauncher.exe",
                    Detail = @"Se lance avec Windows mais le programme n'existe plus : C:\Users\Moi\AppData\Local\Overwolf\OverwolfLauncher.exe" },
                new RegIssue { Kind = "Chemin d'application", Title = "Discord.exe", Machine = true, SubKey = "x", Target = @"D:\Discord\Discord.exe", Selected = false,
                    Detail = @"Raccourci de Windows vers un programme qui n'existe plus : D:\Discord\Discord.exe" },
            };
            devs = new List<GhostDevice>
            {
                new GhostDevice { Class = "HIDClass", Name = "Manette Xbox One", InstanceId = "x" },
                new GhostDevice { Class = "MEDIA", Name = "Casque HyperX Cloud II", InstanceId = "x" },
                new GhostDevice { Class = "DiskDrive", Name = "SanDisk Cruzer Blade USB Device", InstanceId = "x" },
                new GhostDevice { Class = "Monitor", Name = "Moniteur PnP générique", InstanceId = "x" },
            };
            regScanned = true;
            RenderReg(null);
        }
    }
}
