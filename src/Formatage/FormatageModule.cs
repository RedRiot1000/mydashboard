using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.FormatageApp
{
    /// <summary>« Formatage » : préparer une réinstallation de Windows, tout remettre après, créer la clé USB d'installation, formater un disque.</summary>
    public class FormatageModule : Module
    {
        FormatagePage page;
        public override string Id { get { return "formatage"; } }
        public override string Title { get { return "Formatage"; } }
        public override string Blurb { get { return "Préparer une réinstallation de Windows, tout remettre après, créer la clé USB, formater un disque."; } }
        public override string Glyph { get { return "\uE777"; } }
        public override Color[] Colors { get { return FormatagePage.Palette; } }
        protected override FrameworkElement Build() { page = new FormatagePage(Shell.Current.Still); return page; }
        public override void OnShown() { page.Shown(); }
        public override bool Busy { get { return page != null && page.Working; } }
        public override string BusyText { get { return "Un travail est en cours dans « Formatage » (copie, installation ou formatage)."; } }
        public override void Cancel() { if (page != null) page.CancelAll(); }
        /// <summary>Rendus : 0 avant (exemple), 1 après (exemple), 2 clé USB (exemple), 3 formater (disques réels), 4 formater avec un lecteur choisi.</summary>
        public override void SelectTab(int i) { var v = View; page.Demo(i); }
    }

    public class FormatagePage : Grid
    {
        long isoDemo;   // rendu de démonstration : taille affichée d'un ISO qui n'existe pas
        public static readonly Color[] Palette = { Modules.C("#6D28D9"), Modules.C("#8B5CF6"), Modules.C("#A78BFA") };
        static readonly Color Green = Modules.C("#34D399"), Red = Modules.C("#F87171"), Amber = Modules.C("#FBBF24"), Grey = Modules.C("#6B7280");
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        readonly bool still;
        readonly StackPanel beforeView = new StackPanel(), afterView = new StackPanel(), usbView = new StackPanel(), formatView = new StackPanel();
        readonly RadioButton[] tabs = new RadioButton[4];
        int tab;
        public static int StartTab;      // relancé depuis la copie sur C: : on revient sur « Formater un disque »
        bool cancel;
        bool winHelp;                    // aide « Réinstaller Windows proprement » ouverte
        string unblockMsg; bool unblockBusy;
        public bool Working { get { return bWorking || aWorking || uWorking || fWorking; } }
        public void CancelAll() { cancel = true; }

        // données partagées
        List<PDisk> disks; List<string> pagefiles;
        Dictionary<int, int> health = new Dictionary<int, int>();   // n° de disque → niveau Santé (2 = va lâcher)
        bool disksLoading;

        public FormatagePage(bool still)
        {
            this.still = still;
            System.Windows.Documents.TextElement.SetFontFamily(this, (FontFamily)Application.Current.FindResource("Ui"));
            var outer = new DockPanel { Margin = new Thickness(28, 22, 18, 0) };
            Children.Add(outer);
            var head = new DockPanel { Margin = new Thickness(0, 0, 10, 14) };
            var tp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            string[][] t = { new[] { "\uE896", "Avant" }, new[] { "\uE898", "Après" }, new[] { "\uE88E", "Clé USB" }, new[] { "\uEDA2", "Formater un disque" } };
            for (int i = 0; i < 4; i++) { int k = i; tabs[i] = Seg(t[i][0], t[i][1], i == 0); tabs[i].Checked += (s, e) => SetTab(k); tp.Children.Add(tabs[i]); }
            DockPanel.SetDock(tp, Dock.Right); head.Children.Add(tp);
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(Ui.GlyphTile("\uE777", 42, 20, 13, Palette));
            var tt = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            tt.Children.Add(Ui.Text("Formatage", 22, FontWeights.Bold, "Text", new Thickness(0)));
            tt.Children.Add(Ui.Text("Réinstaller Windows sans rien perdre", 12, FontWeights.Normal, "FaintText", new Thickness(0, -2, 0, 0)));
            titleRow.Children.Add(tt);
            head.Children.Add(titleRow);
            DockPanel.SetDock(head, Dock.Top); outer.Children.Add(head);
            var host = new Grid();
            foreach (var v in new[] { beforeView, afterView, usbView, formatView }) { v.Margin = new Thickness(0, 0, 10, 18); host.Children.Add(v); }
            outer.Children.Add(new ScrollViewer { Content = host, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            SetTab(StartTab); StartTab = 0;
            if (!still)
            {
                var watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                watch.Tick += (s, e) =>
                {
                    if (!IsVisible || demoMode || disksLoading) return;
                    string sig;
                    try { sig = string.Join(",", DriveInfo.GetDrives().Select(d => d.Name)); } catch { return; }
                    if (driveSig != null && sig != driveSig) LoadDisks();
                    driveSig = sig;
                };
                watch.Start();
            }
        }

        static RadioButton Seg(string glyph, string text, bool on)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = glyph, FontFamily = (FontFamily)Application.Current.FindResource("Glyph"), FontSize = 12, Margin = new Thickness(0, 1, 7, 0) });
            sp.Children.Add(new TextBlock { Text = text });
            var rb = new RadioButton { GroupName = "formatage-tab", Content = sp, IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
            rb.SetResourceReference(FrameworkElement.StyleProperty, "Seg");
            return rb;
        }

        void SetTab(int t)
        {
            tab = t;
            beforeView.Visibility = t == 0 ? Visibility.Visible : Visibility.Collapsed;
            afterView.Visibility = t == 1 ? Visibility.Visible : Visibility.Collapsed;
            usbView.Visibility = t == 2 ? Visibility.Visible : Visibility.Collapsed;
            formatView.Visibility = t == 3 ? Visibility.Visible : Visibility.Collapsed;
            if (tabs[t].IsChecked != true) tabs[t].IsChecked = true;
            Shown();
        }

        public void Shown()
        {
            if (demoMode) { Redraw(); return; }
            if (disks == null) LoadDisks();
            if (tab == 0 && !analysed && !analysing && !still) Analyse();
            if (tab == 1 && found == null && !searching && !still) SearchBackups();
            Redraw();
        }

        void Redraw()
        {
            if (tab == 0) DrawBefore(); else if (tab == 1) DrawAfter(); else if (tab == 2) DrawUsb(); else DrawFormat();
        }

        void LoadDisks()
        {
            if (disksLoading || still) return;
            disksLoading = true;
            Task.Run(() =>
            {
                var d = Disks.Read(); var pf = Disks.PagefileLetters();
                var h = new Dictionary<int, int>();
                try { foreach (var x in SanteApp.SanteModule.Cache ?? SanteApp.Health.Load(false)) h[x.Index] = x.Level; } catch { }
                return Tuple.Create(d, pf, h);
            }).ContinueWith(r => Dispatcher.BeginInvoke(new Action(() =>
            {
                disksLoading = false;
                if (!r.IsFaulted) { disks = r.Result.Item1; pagefiles = r.Result.Item2; health = r.Result.Item3; }
                if (dest == null || disks == null || !disks.SelectMany(d => d.Volumes).Any(x => x.Letter == dest)) dest = BestDest();
                Redraw();
            })));
        }

        // =============================================================== petits outils d'interface

        static Border Section(string title, string sub, UIElement body)
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text(title, 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            if (sub != null) sp.Children.Add(Ui.Text(sub, 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0)));
            sp.Children.Add(new Border { Margin = new Thickness(0, 12, 0, 0), Child = body });
            var c = Ui.Card(sp, new Thickness(20, 14, 20, 18)); c.Margin = new Thickness(0, 0, 0, 12);
            return c;
        }

        static TextBlock Small(string s, string key = "FaintText", double top = 6) { return Ui.Text(s, 12, FontWeights.Normal, key, new Thickness(0, top, 0, 0)); }
        static TextBlock Colored(string s, Color c, double size = 12.5, FontWeight? w = null, double top = 8) { var t = Ui.Text(s, size, w ?? FontWeights.SemiBold, "Text", new Thickness(0, top, 0, 0)); t.Foreground = new SolidColorBrush(c); return t; }

        static RadioButton Chip(string group, string text, bool on, bool enabled, Action pick)
        {
            var rb = new RadioButton { Content = text, GroupName = group, IsChecked = on, IsEnabled = enabled, Margin = new Thickness(0, 0, 6, 6) };
            rb.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
            rb.Checked += (s, e) => pick();
            return rb;
        }

        static CheckBox Check(string text, bool on, bool enabled, Action<bool> changed)
        {
            var c = new CheckBox { IsChecked = on, IsEnabled = enabled, Content = text, Margin = new Thickness(0, 3, 0, 3) };
            c.SetResourceReference(FrameworkElement.StyleProperty, "RowCheck");
            c.SetResourceReference(Control.ForegroundProperty, "Text");
            if (!enabled && !on) c.Opacity = 0.55;
            c.Checked += (s, e) => changed(true); c.Unchecked += (s, e) => changed(false);
            return c;
        }

        static UIElement Bar(double pct, Color[] colors)
        {
            var g = new Grid { Height = 6, Margin = new Thickness(0, 10, 0, 0) };
            g.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)) });
            if (pct >= 0)
            {
                var fill = new Border { CornerRadius = new CornerRadius(3), Background = Ui.Gradient(colors), HorizontalAlignment = HorizontalAlignment.Left };
                g.SizeChanged += (s, e) => fill.Width = Math.Max(4, e.NewSize.Width * Math.Min(1, pct));
                g.Children.Add(fill);
            }
            return g;
        }

        void OpenFolder(string p) { try { Process.Start("explorer.exe", "\"" + p + "\""); } catch { } }

        /// <summary>Avertissement « le démarrage du PC est sur un disque qui lâche ».</summary>
        UIElement BootWarning()
        {
            if (disks == null) return null;
            var esp = disks.FirstOrDefault(d => d.System);
            var boot = disks.FirstOrDefault(d => d.Boot);
            if (esp == null || boot == null || esp.Number == boot.Number) return null;
            int lv; health.TryGetValue(esp.Number, out lv);
            string where = esp.Volumes.Where(v => v.Letter.Length > 0).Select(v => v.Letter).FirstOrDefault();
            var sp = new StackPanel();
            sp.Children.Add(Colored((lv == 2 ? "Attention : le démarrage du PC est sur le disque qui lâche" : "Le démarrage du PC est sur un autre disque que Windows") + (where != null ? " (" + where + ", " + esp.Name + ")" : " (" + esp.Name + ")"), lv == 2 ? Red : Amber, 14, FontWeights.SemiBold, 0));
            var t = Small("Windows est sur " + Disks.SystemLetter + ", mais la petite partition qui lance le PC (EFI) est sur " + (where ?? "le disque n° " + esp.Number) + ". "
                + (lv == 2 ? "Si ce disque meurt, le PC ne démarrera plus, même avec " + Disks.SystemLetter + " en parfait état. " : "Si ce disque est débranché ou tombe en panne, le PC ne démarrera plus. ")
                + "Pendant la réinstallation : débranche tous les disques sauf celui où tu installes Windows (et la clé USB) ; Windows mettra alors son démarrage sur le bon disque.", "SubText");
            sp.Children.Add(t);
            var c = Ui.Card(sp, new Thickness(18, 14, 18, 14)); c.Margin = new Thickness(0, 0, 0, 12);
            c.BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, (lv == 2 ? Red : Amber).R, (lv == 2 ? Red : Amber).G, (lv == 2 ? Red : Amber).B)); c.BorderThickness = new Thickness(1);
            return c;
        }

        // =============================================================== AVANT

        bool analysed, analysing, bWorking;
        List<AppItem> apps = new List<AppItem>(); List<string> manual = new List<string>();
        string appsError;
        int driverCount = -1, wifiCount;
        List<SaveChoice> folders;
        bool saveDrivers = true, saveWifi = true, saveDash = true, showApps;
        long dashBytes = -1; int dashFiles;
        string dest;
        string bStep; double bPct = -1; string bDone, bError; List<string> bFailed = new List<string>();

        string BestDest()
        {
            if (disks == null) return null;
            string sys = Disks.SystemLetter;
            var cand = disks.Where(d => !(health.ContainsKey(d.Number) && health[d.Number] == 2))
                .SelectMany(d => d.Volumes.Select(v => new { d, v })).Where(x => x.v.Letter.Length > 0 && x.v.Letter != sys && x.v.FileSystem.Length > 0)
                .OrderBy(x => x.d.Boot ? 1 : 0).ThenByDescending(x => x.v.Free).Select(x => x.v).FirstOrDefault();
            return cand != null ? cand.Letter : null;
        }

        void Analyse()
        {
            analysing = true;
            folders = Backup.PersonalFolders();
            others = Backup.OtherFolders();
            var all = folders.Concat(others).ToList();
            Task.Run(() => { foreach (var f in all) MeasureOne(f); Dispatcher.BeginInvoke(new Action(Redraw)); });
            Task.Run(() => { driverCount = Backup.DriverCount(); wifiCount = Backup.WifiCount(); Dispatcher.BeginInvoke(new Action(Redraw)); });
            Task.Run(() => { int nf; long b = DashData.Size(out nf); dashFiles = nf; dashBytes = b; Dispatcher.BeginInvoke(new Action(Redraw)); });
            Task.Run(() =>
            {
                List<AppItem> a; List<string> m; Backup.Apps(out a, out m); var det = Backup.Details(m);
                // installées autrement mais connues du catalogue (Discord, Brave…) : elles passent dans « se réinstallent toutes seules »
                byName = Backup.FindAll(det);
                Promote(a, m, det);
                return Tuple.Create(a, m, det);
            }).ContinueWith(r => Dispatcher.BeginInvoke(new Action(() =>
            {
                analysing = false; analysed = true;
                if (r.IsFaulted) appsError = r.Exception.InnerException.Message; else { apps = r.Result.Item1; manual = r.Result.Item2; manualInfo = r.Result.Item3; }
                Redraw();
            })));
        }

        void DrawBefore()
        {
            var v = beforeView;
            v.Children.Clear();
            var w = BootWarning(); if (w != null) v.Children.Add(w);

            v.Children.Add(DestSection());
            v.Children.Add(WhatSection());

            // ---- 3. lancer
            var lp = new StackPanel();
            long need = Need();
            var dv = dest != null && disks != null ? disks.SelectMany(d => d.Volumes).FirstOrDefault(x => x.Letter == dest) : null;
            bool room = dv == null || dv.Free > need + (500L << 20);
            bool fatBlock = dv != null && dv.FileSystem == "FAT32" && Choices.Any(f => f.On && !f.Disabled && f.Largest >= 4L * 1024 * 1024 * 1024);
            if (bDone == null)
            {
                lp.Children.Add(Ui.Text(dest == null ? "Choisis d'abord où ranger la sauvegarde." : "Tout sera rangé dans « " + dest + "\\" + Backup.FolderPrefix + "… » (" + Disks.Gb(need) + " à copier" + (dv != null ? ", " + Disks.Gb(dv.Free) + " libres" : "") + "). Rien n'est effacé ni déplacé : ce sont des copies.", 13, FontWeights.Normal, room ? "SubText" : "Text", new Thickness(0)));
                if (!room) lp.Children.Add(Colored("Pas assez de place sur " + dest + " : décoche un dossier ou choisis un autre disque.", Red));
                if (fatBlock) lp.Children.Add(Colored(dest + " est en FAT32 : les fichiers de plus de 4 Go ne pourront pas y être copiés (ils seront listés à la fin). Choisis un disque en NTFS ou exFAT pour tout garder.", Amber, 12, FontWeights.Normal));
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
                var go = Ui.Button("Primary", Ui.IconLabel("\uE896", bWorking ? "Sauvegarde en cours…" : "Sauvegarder"), StartBackup);
                go.IsEnabled = !still && !bWorking && dest != null && room && analysed;
                go.Padding = new Thickness(18, 11, 18, 11);
                row.Children.Add(go);
                if (bWorking) { var st = Ui.Button("Ghost", Ui.IconLabel("\uE71A", "Arrêter"), () => cancel = true); st.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(st); }
                lp.Children.Add(row);
                if (bWorking) { lp.Children.Add(Small(bStep, "Text", 12)); lp.Children.Add(Bar(bPct, Palette)); }
                if (bError != null) lp.Children.Add(Colored(bError, Red));
            }
            else
            {
                lp.Children.Add(Colored("✓  Sauvegarde finie", Green, 15, FontWeights.SemiBold, 0));
                lp.Children.Add(Small(bDone, "SubText"));
                if (bFailed.Count > 0) lp.Children.Add(Colored(bFailed.Count + " fichier(s) illisible(s), pas copiés (ouverts par un programme ?) : " + string.Join(", ", bFailed.Take(5).Select(Path.GetFileName)) + (bFailed.Count > 5 ? "…" : ""), Amber, 12, FontWeights.Normal));
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
                var op = Ui.Button("Ghost", Ui.IconLabel("\uE838", "Ouvrir le dossier"), () => OpenFolder(lastDir)); op.Margin = new Thickness(0, 0, 8, 0);
                row.Children.Add(op);
                row.Children.Add(Ui.Button("Ghost", Ui.IconLabel("\uE88E", "Créer la clé USB"), () => SetTab(2)));
                lp.Children.Add(row);
                lp.Children.Add(Small("Après le formatage : réinstalle MyDashboard, onglet « Après ». Il retrouve cette sauvegarde tout seul.", "FaintText", 12));
            }
            v.Children.Add(Section("3.  Lancer la sauvegarde", null, lp));
        }

        string lastDir;

        // ---------------------------------------------------------------- 1. où ranger

        List<SaveChoice> others = new List<SaveChoice>(), added = new List<SaveChoice>();
        bool showOthers; string driveSig;
        IEnumerable<SaveChoice> Choices { get { return (folders ?? new List<SaveChoice>()).Concat(others).Concat(added); } }
        long Need() { return Choices.Where(f => f.On && !f.Disabled && f.Bytes > 0).Sum(f => f.Bytes); }

        void MeasureOne(SaveChoice f)
        {
            if (f.Disabled) { f.Measured = true; return; }
            long b; int n; long big;
            Backup.Measure(f.Path, out b, out n, out big);
            f.Bytes = b; f.Largest = big;
            if (f.Group == "fichiers") f.Detail = n + " fichiers";
            else if (f.Group != "ajoute") f.Detail = (f.Detail.Length > 0 ? f.Detail + "  ·  " : "") + n + " fichiers";
            if (f.Group == "autres" && b > 50L * 1000 * 1000 * 1000) { f.On = false; f.Detail += "  ·  très gros : coche-le si tu y tiens"; }
            f.Measured = true;
            if ((DateTime.Now - lastPaint).TotalMilliseconds > 300) { lastPaint = DateTime.Now; Dispatcher.BeginInvoke(new Action(Redraw)); }
        }

        UIElement DestSection()
        {
            var dp = new StackPanel();
            if (disks == null) { dp.Children.Add(Small("Lecture des disques…", "SubText", 0)); return Section("1.  Où ranger la sauvegarde", null, dp); }
            string sys = Disks.SystemLetter;
            long need = Need();
            long largest = Choices.Where(f => f.On && !f.Disabled).Select(f => f.Largest).DefaultIfEmpty(0).Max();
            var list = disks.SelectMany(d => d.Volumes.Where(x => x.Letter.Length > 0 && x.Letter != sys && x.FileSystem.Length > 0).Select(x => new { d, x }))
                .OrderBy(p => p.d.Bus == 7 ? 0 : 1).ThenBy(p => p.d.Boot ? 1 : 0).ToList();
            string best = BestDest();
            foreach (var p in list) dp.Children.Add(DestCard(p.d, p.x, need, largest, p.x.Letter == best));
            if (!list.Any(p => p.d.Bus == 7))
            {
                var hint = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 6, 0, 0) };
                var ic = Ui.Icon("\uE88E", 12, "FaintText"); ic.Margin = new Thickness(0, 1, 8, 0); hint.Children.Add(ic);
                hint.Children.Add(Ui.Text("Pas de clé USB ni de disque externe branché. Branche-en un : il apparaît ici tout seul.", 12, FontWeights.Normal, "FaintText", new Thickness(0)));
                dp.Children.Add(hint);
            }
            dp.Children.Add(Small("Jamais sur " + sys + " : c'est lui qui sera effacé.", "FaintText", 8));
            return Section("1.  Où ranger la sauvegarde", null, dp);
        }

        UIElement DestCard(PDisk d, PVolume vol, long need, long largest, bool best)
        {
            int lv; health.TryGetValue(d.Number, out lv);
            bool failing = lv == 2, sel = dest == vol.Letter, usb = d.Bus == 7;
            bool enabled = !failing && !bWorking && !still;
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
            Color[] tint = failing ? new[] { Modules.C("#7F1D1D"), Modules.C("#B91C1C"), Modules.C("#EF4444") } : sel ? Palette : new[] { Modules.C("#334155"), Modules.C("#475569"), Modules.C("#64748B") };
            var tile = Ui.GlyphTile(usb ? "\uE88E" : "\uEDA2", 38, 17, 11, tint); tile.VerticalAlignment = VerticalAlignment.Top; tile.Margin = new Thickness(0, 2, 14, 0);
            g.Children.Add(tile);

            var mid = new StackPanel();
            var title = new StackPanel { Orientation = Orientation.Horizontal };
            title.Children.Add(Ui.Text(vol.Letter + "  " + (vol.Label.Length > 0 ? vol.Label : usb ? "Clé USB" : "Disque"), 14, FontWeights.SemiBold, "Text", new Thickness(0)));
            if (usb) title.Children.Add(Tag(d.Size <= 300L * 1000 * 1000 * 1000 ? "clé USB" : "disque USB", Modules.C("#38BDF8")));
            if (best && !failing) title.Children.Add(Tag("conseillé", Green));
            if (failing) title.Children.Add(Tag("va lâcher", Red));
            mid.Children.Add(title);
            mid.Children.Add(Ui.Text(d.Name + "  ·  " + d.BusText + "  ·  " + vol.FileSystem, 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0)));
            Action<string, Color> warn = (t, c) => { var w = Ui.Text(t, 11.5, FontWeights.Normal, "Text", new Thickness(0, 4, 0, 0)); w.Foreground = new SolidColorBrush(c); w.TextWrapping = TextWrapping.Wrap; mid.Children.Add(w); };
            if (failing) warn("Ce disque lâche : y ranger ta sauvegarde, c'est risquer de tout perdre.", Red);
            else
            {
                if (vol.Free < need + (500L << 20)) warn("Pas assez de place : il faut " + Disks.Gb(need) + ".", Red);
                if (vol.FileSystem == "FAT32" && largest >= 4L * 1024 * 1024 * 1024) warn("En FAT32 : les fichiers de plus de 4 Go (le plus gros fait " + Disks.Gb(largest) + ") ne pourront pas y être copiés.", Amber);
                if (d.Boot) warn("Sur le même disque que Windows : sans risque seulement si, à l'installation, tu ne supprimes que la partition " + Disks.SystemLetter + ".", Amber);
                if (usb && sel) warn("Laisse-la branchée jusqu'à la fin, et débranche-la avant d'installer Windows pour ne pas l'effacer par erreur.", Modules.C("#7DD3FC"));
            }
            Grid.SetColumn(mid, 1); g.Children.Add(mid);

            var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
            var free = Ui.Text(Disks.Gb(vol.Free) + " libres", 13, FontWeights.SemiBold, "Text", new Thickness(0), TextAlignment.Right);
            right.Children.Add(free);
            right.Children.Add(Ui.Text("sur " + Disks.Gb(vol.Size), 11, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0), TextAlignment.Right));
            double used = vol.Size > 0 ? 1 - (double)vol.Free / vol.Size : 0;
            var bar = Bar(used, failing ? new[] { Red, Red, Red } : Palette); ((FrameworkElement)bar).Margin = new Thickness(0, 6, 0, 0);
            right.Children.Add(bar);
            Grid.SetColumn(right, 2); g.Children.Add(right);

            var card = new Border { Child = g, Padding = new Thickness(14, 12, 16, 12), Margin = new Thickness(0, 0, 0, 8), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(sel ? 1.5 : 1),
                Background = new SolidColorBrush(sel ? Ui.Alpha(Palette[1], 0x1E) : Color.FromArgb(0x08, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(sel ? Ui.Alpha(Palette[2], 0xCC) : Color.FromArgb(0x16, 255, 255, 255)) };
            if (failing) card.Opacity = 0.7;
            if (enabled)
            {
                card.Cursor = System.Windows.Input.Cursors.Hand;
                var letter = vol.Letter;
                card.MouseLeftButtonUp += (s, e) => { dest = letter; Redraw(); };
                if (!sel) { card.MouseEnter += (s, e) => card.Background = new SolidColorBrush(Color.FromArgb(0x12, 255, 255, 255)); card.MouseLeave += (s, e) => card.Background = new SolidColorBrush(Color.FromArgb(0x08, 255, 255, 255)); }
            }
            return card;
        }

        static UIElement Tag(string text, Color c)
        {
            var t = Ui.Text(text, 10.5, FontWeights.SemiBold, "Text", new Thickness(0)); t.Foreground = new SolidColorBrush(Ui.Lighten(c, 0.15));
            return new Border { Child = t, Margin = new Thickness(8, 1, 0, 0), Padding = new Thickness(7, 1, 7, 2), CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(Ui.Alpha(c, 0x26)) };
        }

        // ---------------------------------------------------------------- 2. quoi sauvegarder

        static readonly Color[] FilesTint = { Modules.C("#6D28D9"), Modules.C("#8B5CF6"), Modules.C("#A78BFA") };
        static readonly Color[] GamesTint = { Modules.C("#15803D"), Modules.C("#22C55E"), Modules.C("#4ADE80") };
        static readonly Color[] OtherTint = { Modules.C("#B45309"), Modules.C("#D97706"), Modules.C("#FBBF24") };
        static readonly Color[] PcTint = { Modules.C("#0369A1"), Modules.C("#0EA5E9"), Modules.C("#38BDF8") };

        UIElement WhatSection()
        {
            var wp = new StackPanel();
            var chosen = Choices.Where(f => f.On && !f.Disabled).ToList();
            bool measuring = Choices.Any(f => !f.Disabled && !f.Measured && !demoMode);

            // fichiers
            wp.Children.Add(GroupHead("\uE8B7", "Tes fichiers", "tes dossiers personnels sur " + Disks.SystemLetter, FilesTint, AllToggle(folders)));
            if (folders != null) foreach (var f in folders) wp.Children.Add(ChoiceRow(f, FilesTint, null));

            // jeux
            var games = others.Where(f => f.Group == "jeux" && (!f.Measured || f.Bytes > 0)).ToList();
            if (games.Count > 0)
            {
                wp.Children.Add(GroupHead("\uE7FC", "Sauvegardes de jeux", "beaucoup de jeux rangent tes parties ici, pas dans Documents", GamesTint, AllToggle(games)));
                foreach (var f in games) wp.Children.Add(ChoiceRow(f, GamesTint, null));
            }

            // autres dossiers de C: qui seraient perdus
            var rest = others.Where(f => f.Group == "autres" && (!f.Measured || f.Bytes > 0)).OrderByDescending(f => f.Bytes).ToList();
            var addBtn = Ui.Button("Link", Ui.IconLabel("\uE710", "Ajouter un dossier…"), AddFolder); addBtn.IsEnabled = !bWorking && !still;
            wp.Children.Add(GroupHead("\uE7BA", "Aussi effacés par le formatage", "des dossiers de " + Disks.SystemLetter + " en dehors de tes dossiers personnels : on y pense rarement", OtherTint, HeadButtons(AllToggle(rest.Concat(added).ToList()), addBtn)));
            if (rest.Count == 0 && added.Count == 0) wp.Children.Add(Small(measuring ? "Recherche…" : "Rien d'autre à signaler sur " + Disks.SystemLetter + ".", "FaintText", 0));
            int shown = showOthers ? rest.Count : Math.Min(5, rest.Count);
            foreach (var f in rest.Take(shown)) wp.Children.Add(ChoiceRow(f, OtherTint, null));
            if (rest.Count > 5)
            {
                var more = Ui.Button("Link", Ui.IconLabel(showOthers ? "\uE70E" : "\uE70D", showOthers ? "Moins" : "Voir les " + (rest.Count - 5) + " autres"), () => { showOthers = !showOthers; Redraw(); });
                more.Margin = new Thickness(46, 0, 0, 4); more.HorizontalAlignment = HorizontalAlignment.Left; wp.Children.Add(more);
            }
            foreach (var f in added) { var ff = f; wp.Children.Add(ChoiceRow(f, OtherTint, () => { added.Remove(ff); Redraw(); })); }

            // le PC
            wp.Children.Add(GroupHead("\uE7F8", "Pour retrouver ton PC", "réinstallé automatiquement dans l'onglet « Après »", PcTint));
            var appsRow = new SaveChoice { Title = "La liste de tes applis", Glyph = "\uE71D", On = true, Disabled = true, Measured = true,
                Detail = analysing ? "recherche des applis…" : appsError != null ? "liste impossible : " + appsError
                    : apps.Count(x => !skipApps.Contains(x.Id)) + " sur " + apps.Count + " se réinstallent toutes seules  ·  " + manual.Count(x => !skipManual.Contains(x)) + " sur " + manual.Count + " à réinstaller à la main  ·  « Choisir » pour trier" };
            Button seeApps = null;
            if (analysed && appsError == null) seeApps = Ui.Button("Link", Ui.IconLabel(showApps ? "\uE70E" : "\uE70D", showApps ? "Fermer" : "Choisir"), () => { showApps = !showApps; Redraw(); });
            wp.Children.Add(ChoiceRow(appsRow, PcTint, null, true, seeApps));
            if (showApps && analysed) wp.Children.Add(AppChooser());
            var drv = new SaveChoice { Title = "Les pilotes", Glyph = "\uE964", On = saveDrivers, Measured = true, Disabled = bWorking,
                Detail = (driverCount < 0 ? "comptage…" : driverCount + " pilotes ajoutés à Windows (carte graphique, réseau, son…)") + "  ·  Windows demandera l'autorisation" };
            wp.Children.Add(ChoiceRow(drv, PcTint, null, false, null, b => saveDrivers = b));
            if (wifiCount > 0)
            {
                var wf = new SaveChoice { Title = "Les réseaux Wi-Fi", Glyph = "\uE701", On = saveWifi, Measured = true, Disabled = bWorking, Detail = wifiCount + " réseau" + (wifiCount > 1 ? "x" : "") + " avec leur mot de passe" };
                wp.Children.Add(ChoiceRow(wf, PcTint, null, false, null, b => saveWifi = b));
            }
            var dash = new SaveChoice { Title = "Tes réglages MyDashboard", Glyph = "", On = saveDash, Measured = true, Disabled = bWorking, Bytes = Math.Max(0, dashBytes),
                Detail = (dashBytes < 0 ? "mesure…" : dashFiles + " fichiers") + "  ·  ta barre, tes sites surveillés, tes serveurs, Colis, Masque, Régie, Garage" };
            wp.Children.Add(ChoiceRow(dash, PcTint, null, false, null, b => saveDash = b));

            // à penser
            var note = new StackPanel();
            note.Children.Add(Ui.Text("À faire toi-même avant de formater", 12.5, FontWeights.SemiBold, "Text", new Thickness(0, 0, 0, 4)));
            foreach (var t in new[] {
                "Navigateurs (Chrome, Opera GX, Brave…) : vérifie que la synchronisation de ton compte est activée, pour retrouver favoris et mots de passe.",
                "Comptes : note ou vérifie les mots de passe de Steam, Epic, Discord, Riot… (et ta double authentification).",
                "Windows se réactive tout seul sur ce PC : rien à noter pour la licence." })
                note.Children.Add(HomeModule.Bullet(t));
            var nb = new Border { Child = note, Margin = new Thickness(0, 14, 0, 0), Padding = new Thickness(14, 10, 14, 6), CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromArgb(0x0A, 255, 255, 255)) };
            wp.Children.Add(nb);
            wp.Children.Add(Small("Ce qui est sur tes autres disques (" + string.Join(", ", (disks ?? new List<PDisk>()).SelectMany(d => d.Volumes).Where(x => x.Letter.Length > 0 && x.Letter != Disks.SystemLetter).Select(x => x.Letter)) + ") n'est pas touché par le formatage de " + Disks.SystemLetter + ".", "FaintText", 8));

            // total en haut à droite
            var total = Ui.Text((measuring ? "calcul…  ·  " : "") + Disks.Gb(Need()) + " à copier  ·  " + chosen.Count + " dossier" + (chosen.Count > 1 ? "s" : ""), 13, FontWeights.SemiBold, "Text", new Thickness(0));
            var sp = new StackPanel();
            var head = new DockPanel();
            DockPanel.SetDock(total, Dock.Right); total.VerticalAlignment = VerticalAlignment.Top; total.Margin = new Thickness(12, 2, 0, 0);
            head.Children.Add(total);
            var ht = new StackPanel();
            ht.Children.Add(Ui.Text("2.  Quoi sauvegarder", 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            ht.Children.Add(Ui.Text("Coche ce que tu veux garder. Ce sont des copies : rien n'est déplacé.", 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0)));
            head.Children.Add(ht);
            sp.Children.Add(head);
            sp.Children.Add(wp);
            var c = Ui.Card(sp, new Thickness(20, 14, 20, 18)); c.Margin = new Thickness(0, 0, 0, 12);
            return c;
        }

        /// <summary>Lien « Tout cocher » / « Tout décocher » pour un groupe (null s'il n'y a rien à cocher).</summary>
        UIElement AllToggle(List<SaveChoice> items)
        {
            var list = items == null ? new List<SaveChoice>() : items.Where(f => !f.Disabled).ToList();
            if (list.Count < 2) return null;
            bool all = list.All(f => f.On);
            var b = Ui.Button("Link", Ui.IconLabel(all ? "\uE739" : "\uE73A", all ? "Tout décocher" : "Tout cocher"), () => { foreach (var f in list) f.On = !all; Redraw(); });
            b.IsEnabled = !bWorking && !still;
            return b;
        }

        static UIElement HeadButtons(params UIElement[] items)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var e in items) if (e != null) { if (sp.Children.Count > 0) ((FrameworkElement)e).Margin = new Thickness(14, 0, 0, 0); sp.Children.Add(e); }
            return sp;
        }

        static UIElement GroupHead(string glyph, string title, string sub, Color[] tint, UIElement right = null)
        {
            var d = new DockPanel { Margin = new Thickness(0, 14, 0, 6) };
            if (right != null) { DockPanel.SetDock(right, Dock.Right); ((FrameworkElement)right).VerticalAlignment = VerticalAlignment.Center; d.Children.Add(right); }
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Ui.Icon(glyph, 12); ic.Foreground = new SolidColorBrush(Ui.Lighten(tint[2], 0.2)); ic.Margin = new Thickness(0, 1, 8, 0); ic.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(ic);
            sp.Children.Add(Ui.Text(title.ToUpperInvariant(), 11, FontWeights.SemiBold, "SubText", new Thickness(0)));
            var st = Ui.Text("  ·  " + sub, 11, FontWeights.Normal, "FaintText", new Thickness(0)); st.TextTrimming = TextTrimming.CharacterEllipsis;
            sp.Children.Add(st);
            d.Children.Add(sp);
            return d;
        }

        /// <summary>Une ligne cochable : case, icône, nom et détail, taille à droite.</summary>
        UIElement ChoiceRow(SaveChoice f, Color[] tint, Action remove, bool locked = false, UIElement extra = null, Action<bool> changed = null)
        {
            bool enabled = !f.Disabled && !bWorking && !still && !locked;
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var cb = new CheckBox { IsChecked = f.On, IsEnabled = enabled, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            cb.SetResourceReference(FrameworkElement.StyleProperty, "RowCheck");
            g.Children.Add(cb);
            var tile = Ui.GlyphTile(f.Glyph, 30, 14, 9, f.Disabled && !locked ? new[] { Modules.C("#374151"), Modules.C("#4B5563"), Modules.C("#6B7280") } : tint);
            tile.Margin = new Thickness(0, 0, 12, 0); tile.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(tile, 1); g.Children.Add(tile);
            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            mid.Children.Add(Ui.Text(f.Title, 13.5, FontWeights.SemiBold, "Text", new Thickness(0)));
            var det = Ui.Text(f.Detail.Length > 0 ? f.Detail : f.Measured ? "" : "calcul…", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)); det.TextTrimming = TextTrimming.CharacterEllipsis;
            if (f.Path != null && f.Group != "ajoute") det.ToolTip = f.Path;
            mid.Children.Add(det);
            Grid.SetColumn(mid, 2); g.Children.Add(mid);
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (extra != null) { ((FrameworkElement)extra).Margin = new Thickness(0, 0, 12, 0); right.Children.Add(extra); }
            if (f.Path != null && !f.Disabled) right.Children.Add(Ui.Text(!f.Measured ? "…" : SizeText(f.Bytes), 13, FontWeights.SemiBold, f.On ? "Text" : "FaintText", new Thickness(0)));
            if (remove != null) { var x = Ui.Button("IconBtn", Ui.Icon("\uE711", 11), remove); x.ToolTip = "Retirer"; x.Margin = new Thickness(8, 0, 0, 0); x.IsEnabled = !bWorking; right.Children.Add(x); }
            Grid.SetColumn(right, 3); g.Children.Add(right);

            var row = new Border { Child = g, Padding = new Thickness(8, 6, 10, 6), CornerRadius = new CornerRadius(10), Background = Brushes.Transparent };
            if (!f.On || (f.Disabled && !locked)) mid.Opacity = 0.6;
            Action<bool> set = on => { f.On = on; if (changed != null) changed(on); Redraw(); };
            cb.Checked += (s, e) => { if (!f.On) set(true); };
            cb.Unchecked += (s, e) => { if (f.On) set(false); };
            if (enabled)
            {
                row.Cursor = System.Windows.Input.Cursors.Hand;
                row.MouseEnter += (s, e) => row.Background = new SolidColorBrush(Color.FromArgb(0x0E, 255, 255, 255));
                row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
                row.MouseLeftButtonUp += (s, e) => { if (e.OriginalSource is DependencyObject && IsInside<System.Windows.Controls.Primitives.ButtonBase>((DependencyObject)e.OriginalSource)) return; set(!f.On); };
            }
            return row;
        }

        static bool IsInside<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null) { if (d is T) return true; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); }
            return false;
        }

        // ---------------------------------------------------------------- applis : choisir, installer, télécharger

        HashSet<string> skipApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase), skipManual = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<ManualApp> manualInfo = new List<ManualApp>();

        Dictionary<string, AppItem> byName = new Dictionary<string, AppItem>();

        /// <summary>Déplace les applis « à la main » retrouvées dans winget vers la liste des réinstallables.</summary>
        void Promote(List<AppItem> a, List<string> man, List<ManualApp> det)
        {
            foreach (var kv in byName)
            {
                if (!man.Contains(kv.Key) || a.Any(x => string.Equals(x.Id, kv.Value.Id, StringComparison.OrdinalIgnoreCase))) { man.Remove(kv.Key); det.RemoveAll(x => x.Name == kv.Key); continue; }
                a.Add(new AppItem { Id = kv.Value.Id, Name = kv.Value.Name, ByName = true });
                man.Remove(kv.Key); det.RemoveAll(x => x.Name == kv.Key);
                if (skipManual.Remove(kv.Key)) skipApps.Add(kv.Value.Id);
            }
        }

        ManualApp InfoOf(string name) { return manualInfo.FirstOrDefault(x => x.Name == name) ?? new ManualApp { Name = name }; }

        UIElement AppChooser()
        {
            var sp = new StackPanel { Margin = new Thickness(56, 2, 0, 8) };
            sp.Children.Add(Ui.Text("Clique sur une appli pour la garder ou non. La flèche ⤓ l'installe ou ouvre sa page de téléchargement tout de suite.", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 0, 0, 6)));
            Action<string, int, int, Action, Action> head = (t, on, all, every, none) =>
            {
                var d = new DockPanel { Margin = new Thickness(0, 8, 0, 6) };
                var links = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(links, Dock.Right);
                var a1 = Ui.Button("Link", "Tout", every); a1.FontSize = 12; a1.Margin = new Thickness(0, 0, 10, 0);
                var a2 = Ui.Button("Link", "Rien", none); a2.FontSize = 12;
                links.Children.Add(a1); links.Children.Add(a2); d.Children.Add(links);
                d.Children.Add(Ui.Text(t + "  ·  " + on + " sur " + all + " gardée" + (on > 1 ? "s" : ""), 12, FontWeights.SemiBold, "SubText", new Thickness(0)));
                sp.Children.Add(d);
            };
            bool en = !bWorking && !still;

            head("Se réinstallent toutes seules", apps.Count(x => !skipApps.Contains(x.Id)), apps.Count,
                () => { skipApps.Clear(); Redraw(); }, () => { foreach (var x in apps) skipApps.Add(x.Id); Redraw(); });
            var w1 = new WrapPanel();
            foreach (var a in apps.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                var aa = a;
                w1.Children.Add(AppPill(a.Name, !skipApps.Contains(a.Id), en, () => { if (!skipApps.Remove(aa.Id)) skipApps.Add(aa.Id); Redraw(); }, () => WingetMenu(aa), a.Id + (a.ByName ? "\ninstallée autrement, retrouvée dans le catalogue de Windows par son nom" : "")));
            }
            sp.Children.Add(w1);

            var groups = new[] { new { K = "steam", T = "Jeux Steam  ·  se retéléchargent depuis Steam" }, new { K = "pilote", T = "Pilotes et outils du matériel" }, new { K = "appli", T = "Autres applis à réinstaller à la main" } };
            foreach (var g in groups)
            {
                var items = manual.Where(n => InfoOf(n).Kind == g.K).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
                if (items.Count == 0) continue;
                head(g.T, items.Count(x => !skipManual.Contains(x)), items.Count,
                    () => { foreach (var x in items) skipManual.Remove(x); Redraw(); }, () => { foreach (var x in items) skipManual.Add(x); Redraw(); });
                var w = new WrapPanel();
                foreach (var n in items)
                {
                    var nn = n; var info = InfoOf(n);
                    w.Children.Add(AppPill(n, !skipManual.Contains(n), en, () => { if (!skipManual.Remove(nn)) skipManual.Add(nn); Redraw(); }, () => ManualMenu(info), info.Publisher.Length > 0 ? info.Publisher : null));
                }
                sp.Children.Add(w);
            }
            return sp;
        }

        /// <summary>Une appli : clic = garder ou non ; flèche = l'installer ou la télécharger maintenant.</summary>
        static UIElement AppPill(string name, bool on, bool enabled, Action toggle, Func<ContextMenu> menu, string tip)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Ui.Icon(on ? "" : "", 10); ic.Margin = new Thickness(0, 1, 7, 0); ic.VerticalAlignment = VerticalAlignment.Center;
            ic.Foreground = new SolidColorBrush(on ? Green : Grey);
            sp.Children.Add(ic);
            var t = Ui.Text(name, 12, FontWeights.Normal, on ? "Text" : "FaintText", new Thickness(0)); t.VerticalAlignment = VerticalAlignment.Center;
            if (!on) t.TextDecorations = TextDecorations.Strikethrough;
            sp.Children.Add(t);
            var dl = new Button { Content = Ui.Icon("", 11), Margin = new Thickness(8, 0, -4, 0), Padding = new Thickness(5, 2, 5, 2), ToolTip = "Installer ou télécharger maintenant" };
            dl.SetResourceReference(FrameworkElement.StyleProperty, "IconBtn");
            dl.Click += (s, e) => { var cm = menu(); cm.PlacementTarget = dl; cm.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; cm.IsOpen = true; };
            sp.Children.Add(dl);
            var b = new Border { Child = sp, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(10, 4, 8, 4), CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(on ? Ui.Alpha(Green, 0x1A) : Color.FromArgb(0x08, 255, 255, 255)),
                BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(on ? Ui.Alpha(Green, 0x55) : Color.FromArgb(0x14, 255, 255, 255)) };
            b.ToolTip = (on ? "Gardée : clique pour ne pas la réinstaller" : "Pas gardée : clique pour la garder") + (tip != null ? "\n" + tip : "");
            if (enabled)
            {
                b.Cursor = System.Windows.Input.Cursors.Hand;
                b.MouseLeftButtonUp += (s, e) => { if (e.OriginalSource is DependencyObject && IsInside<System.Windows.Controls.Primitives.ButtonBase>((DependencyObject)e.OriginalSource)) return; toggle(); };
            }
            return b;
        }

        static MenuItem Entry(string glyph, string text, Action act)
        {
            var mi = new MenuItem { Header = text, Icon = Ui.Icon(glyph, 12) };
            mi.Click += (s, e) => act();
            return mi;
        }

        static void OpenUrl(string u) { try { Process.Start(u); } catch { } }
        static void WebSearch(string name) { OpenUrl("https://www.bing.com/search?q=" + Uri.EscapeDataString(name + " télécharger site officiel")); }

        /// <summary>Appli du catalogue de Windows : l'installer tout de suite (winget, sans fenêtre).</summary>
        ContextMenu WingetMenu(AppItem a)
        {
            var cm = new ContextMenu();
            cm.Items.Add(Entry("", "Installer « " + a.Name + " » maintenant", () =>
            {
                Shell.Current.Toast("Installation de " + a.Name + "…", "");
                Task.Run(() => Restore.Install(a, () => false)).ContinueWith(r => Dispatcher.BeginInvoke(new Action(() =>
                    Shell.Current.Toast(r.IsFaulted ? a.Name + " : échec" : r.Result == null ? a.Name + " installée" : a.Name + " : " + r.Result, r.Result == null && !r.IsFaulted ? "" : ""))));
            }));
            cm.Items.Add(Entry("", "Page de l'appli (winstall.app)", () => OpenUrl("https://winstall.app/apps/" + Uri.EscapeDataString(a.Id))));
            cm.Items.Add(Entry("", "Chercher sur le web", () => WebSearch(a.Name)));
            return cm;
        }

        /// <summary>Appli hors catalogue : Steam pour les jeux, sinon le site de l'éditeur, sinon une recherche.</summary>
        static ContextMenu ManualMenu(ManualApp a)
        {
            var cm = new ContextMenu();
            if (a.SteamId > 0)
            {
                cm.Items.Add(Entry("", "Installer avec Steam", () => OpenUrl("steam://install/" + a.SteamId)));
                cm.Items.Add(Entry("", "Page Steam du jeu", () => OpenUrl("https://store.steampowered.com/app/" + a.SteamId)));
            }
            if (a.Url.Length > 0)
            {
                string host = a.Url; try { host = new Uri(a.Url).Host.Replace("www.", ""); } catch { }
                cm.Items.Add(Entry("", "Site de l'éditeur (" + host + ")", () => OpenUrl(a.Url)));
            }
            cm.Items.Add(Entry("", "Chercher où le télécharger", () => WebSearch(a.Name)));
            return cm;
        }

        static string SizeText(long b)
        {
            if (b <= 0) return "vide";
            if (b < 1000L * 1000) return Math.Max(1, b / 1000) + " Ko";
            return Disks.Gb(b);
        }

        static UIElement Pill(string text, bool faint)
        {
            var t = Ui.Text(text, 11.5, FontWeights.Normal, faint ? "FaintText" : "SubText", new Thickness(0));
            return new Border { Child = t, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(9, 3, 9, 4), CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromArgb(faint ? (byte)0x08 : (byte)0x12, 255, 255, 255)) };
        }

        void AddFolder()
        {
            var p = FolderPicker.Pick(Window.GetWindow(this), "Un dossier à sauvegarder en plus", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            if (string.IsNullOrEmpty(p) || !Directory.Exists(p)) return;
            if (Choices.Any(c => c.Path != null && (string.Equals(c.Path.TrimEnd('\\'), p.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))))
            { Shell.Current.Toast("Ce dossier est déjà dans la liste", "\uE946"); return; }
            var c2 = Backup.Custom(p);
            if (!p.StartsWith(Disks.SystemLetter, StringComparison.OrdinalIgnoreCase)) c2.Detail = p + "  ·  pas sur " + Disks.SystemLetter + " : le formatage n'y touche pas, mais tu peux quand même le copier";
            added.Add(c2);
            Redraw();
            Task.Run(() => MeasureOne(c2)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(Redraw)));
        }

        void StartBackup()
        {
            if (still || bWorking || dest == null) return;
            bWorking = true; cancel = false; bError = null; bDone = null; bFailed = new List<string>(); bStep = "Préparation…"; bPct = 0;
            var chosen = Choices.Where(f => f.On && !f.Disabled && f.Bytes != 0).ToList();
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool drv = saveDrivers && driverCount > 0, wifi = saveWifi && wifiCount > 0, dashOn = saveDash;
            string dir = Backup.NewDir(dest + "\\");
            lastDir = dir;
            Redraw();
            Task.Run(() =>
            {
                var m = new Manifest { When = DateTime.Now, Pc = Environment.MachineName, User = Environment.UserName, Windows = Windows(), Dir = dir };
                Directory.CreateDirectory(dir);
                Set("Liste des applis…", -1);
                List<AppItem> a; List<string> man;
                Directory.CreateDirectory(Path.Combine(dir, "applis"));
                // winget absent, bloqué ou en panne : la liste des applis manque, mais les dossiers sont sauvegardés quand même
                string appsWarn = null;
                try { Backup.Apps(out a, out man, Path.Combine(dir, "applis", "winget.json")); }
                catch (Exception exApps) { a = new List<AppItem>(); man = new List<string>(); appsWarn = "La liste des applis n'a pas pu être faite (" + exApps.Message.Trim() + "). Le reste est bien copié."; }
                var det2 = Backup.Details(man);
                Promote(a, man, det2);
                m.Apps = a.Where(x => !skipApps.Contains(x.Id)).ToList();
                m.Manual = man.Where(x => !skipManual.Contains(x)).ToList();
                m.ManualInfo = det2.Where(x => m.Manual.Contains(x.Name)).ToList();
                Backup.Save(m);
                long total = chosen.Sum(f => Math.Max(0, f.Bytes)), before = 0;
                foreach (var f in chosen)
                {
                    if (cancel) break;
                    string name = f.Title; int k2 = 2;
                    foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
                    string baseName = name; while (!usedNames.Add(name)) name = baseName + " (" + k2++ + ")";
                    var to = Path.Combine(dir, "Dossiers", name);
                    long b0 = before;
                    var failed = Backup.CopyTree(f.Path, to, (done, fname) => Set("Copie de « " + f.Title + " » : " + fname, total == 0 ? -1 : (double)(b0 + done) / total), () => cancel);
                    bFailed.AddRange(failed);
                    before += Math.Max(0, f.Bytes);
                    long fb; int fn; Backup.Measure(to, out fb, out fn);
                    m.Folders.Add(new FolderItem { Key = f.Key, Name = f.Title, Source = f.Path, Saved = Path.Combine("Dossiers", name), Bytes = fb, Files = fn });
                    Backup.Save(m);
                }
                if (cancel) throw new OperationCanceledException();
                if (dashOn) { Set("Réglages de MyDashboard…", -1); m.Dash = DashData.Save(dir); Backup.Save(m); }
                if (drv || wifi)
                {
                    Set("Pilotes et Wi-Fi : Windows demande l'autorisation…", -1);
                    var r = Admin.RunElevated(new AdminTask { Kind = "sauvegarde-admin", Dir = dir, Drivers = drv, Wifi = wifi }, s => { if (!s.Done) Set(s.Step, -1); }).Result;
                    if (r.Error != null) bError = "Pilotes / Wi-Fi pas sauvegardés : " + r.Error + ". Le reste est bien copié.";
                    else { m.Drivers = r.Count; int wc; int.TryParse(r.Result, out wc); m.Wifi = wc; }
                }
                Backup.Save(m);
                if (appsWarn != null) bError = bError == null ? appsWarn : appsWarn + " " + bError;
                return m;
            }).ContinueWith(r => Dispatcher.BeginInvoke(new Action(() =>
            {
                bWorking = false;
                if (r.IsFaulted)
                {
                    var ex = r.Exception.InnerException;
                    bError = ex is OperationCanceledException ? "Arrêté. Ce qui est déjà copié reste dans " + dir + " (relancer reprend où ça s'était arrêté)." : "Sauvegarde interrompue : " + ex.Message;
                }
                else
                {
                    var m = r.Result;
                    bDone = "Dans " + dir + " : " + m.Apps.Count + " applis listées, " + m.Folders.Count + " dossier" + (m.Folders.Count > 1 ? "s" : "") + " (" + Disks.Gb(m.Folders.Sum(f => f.Bytes)) + ")"
                        + (m.Drivers > 0 ? ", " + m.Drivers + " pilotes" : "") + (m.Wifi > 0 ? ", " + m.Wifi + " réseaux Wi-Fi" : "") + (m.Dash > 0 ? ", tes réglages MyDashboard" : "") + ". Un fichier LISEZ-MOI y résume tout.";
                    Shell.Current.Toast("Sauvegarde d'avant formatage finie", "\uE896");
                }
                found = null;
                Redraw();
            })));
        }

        void Set(string step, double pct)
        {
            bStep = step; bPct = pct;
            if ((DateTime.Now - lastPaint).TotalMilliseconds > 200) { lastPaint = DateTime.Now; Dispatcher.BeginInvoke(new Action(Redraw)); }
        }
        DateTime lastPaint;

        static string Windows()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                    return (k.GetValue("ProductName") ?? "Windows") + " " + (k.GetValue("DisplayVersion") ?? "");
            }
            catch { return "Windows"; }
        }

        // =============================================================== APRÈS

        List<Manifest> found; bool searching, aWorking;
        Manifest chosenM;
        List<Restore.AppJob> jobs;
        HashSet<string> already;
        string aStep, aMsg; bool aMsgBad;
        Dictionary<string, string> folderState = new Dictionary<string, string>();

        void SearchBackups()
        {
            searching = true;
            Task.Run(() => { var l = Backup.Find(); HashSet<string> inst = null; if (l.Count > 0) inst = Restore.Installed(); return Tuple.Create(l, inst); }).ContinueWith(r => Dispatcher.BeginInvoke(new Action(() =>
            {
                searching = false;
                found = r.IsFaulted ? new List<Manifest>() : r.Result.Item1;
                already = r.IsFaulted ? null : r.Result.Item2;
                if (found.Count > 0) Choose(found[0]);
                Redraw();
            })));
        }

        void Choose(Manifest m)
        {
            chosenM = m;
            jobs = m.Apps.Select(a => new Restore.AppJob { App = a, On = already == null || !already.Contains(a.Id), State = already != null && already.Contains(a.Id) ? "déjà installée" : "", Tone = already != null && already.Contains(a.Id) ? 4 : 0 }).ToList();
            folderState.Clear();
        }

        void DrawAfter()
        {
            var v = afterView;
            v.Children.Clear();
            if (found == null) { v.Children.Add(Ui.Card(Small(searching ? "Recherche des sauvegardes sur les disques…" : "", "SubText", 0), new Thickness(18, 14, 18, 14))); return; }
            if (found.Count == 0 || chosenM == null)
            {
                var sp = new StackPanel();
                sp.Children.Add(Ui.Text("Aucune sauvegarde d'avant formatage trouvée", 15, FontWeights.SemiBold, "Text", new Thickness(0)));
                sp.Children.Add(Small("Fais-la dans l'onglet « Avant ». Si tu l'as déjà faite, branche le disque où elle est rangée (un dossier « " + Backup.FolderPrefix + "… » à la racine), puis « Chercher à nouveau ».", "SubText"));
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
                var again = Ui.Button("Ghost", Ui.IconLabel("\uE72C", "Chercher à nouveau"), () => { found = null; SearchBackups(); Redraw(); }); again.Margin = new Thickness(0, 0, 8, 0); again.IsEnabled = !still;
                row.Children.Add(again);
                var pick = Ui.Button("Ghost", Ui.IconLabel("\uE8DA", "Choisir le dossier…"), PickBackup); pick.IsEnabled = !still;
                row.Children.Add(pick);
                sp.Children.Add(row);
                v.Children.Add(Ui.Card(sp, new Thickness(18, 14, 18, 16)));
                return;
            }
            var m = chosenM;
            // ---- en-tête
            var hp = new StackPanel();
            hp.Children.Add(Ui.Text("Sauvegarde du " + m.When.ToString("dddd d MMMM à HH:mm", Fr), 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            hp.Children.Add(Small("PC « " + m.Pc + " » (" + m.Windows.Trim() + ")  ·  rangée dans " + m.Dir, "SubText", 2));
            if (found.Count > 1)
            {
                var wrap = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
                foreach (var x in found.Take(6)) { var xx = x; wrap.Children.Add(Chip("f-backup", x.When.ToString("d MMM HH:mm", Fr) + " · " + x.Dir.Substring(0, 2), x == m, !aWorking, () => { Choose(xx); Redraw(); })); }
                hp.Children.Add(wrap);
            }
            var hc = Ui.Card(hp, new Thickness(18, 14, 18, 14)); hc.Margin = new Thickness(0, 0, 0, 12);
            v.Children.Add(hc);
            if (aMsg != null) { var mm = aMsgBad ? Colored(aMsg, Red, 12.5, FontWeights.SemiBold, 0) : Colored(aMsg, Green, 12.5, FontWeights.SemiBold, 0); mm.Margin = new Thickness(4, 0, 0, 12); v.Children.Add(mm); }

            // ---- applis
            var ap = new StackPanel();
            var top = new DockPanel();
            var acts = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(acts, Dock.Right);
            var all = Ui.Button("Link", Ui.IconLabel("\uE73A", "Tout cocher"), () => { foreach (var j in jobs.Where(j => j.Tone != 4 && j.Tone != 2)) j.On = true; Redraw(); }); all.Margin = new Thickness(0, 0, 14, 0); all.IsEnabled = !aWorking;
            var none = Ui.Button("Link", Ui.IconLabel("\uE739", "Tout décocher"), () => { foreach (var j in jobs) j.On = false; Redraw(); }); none.IsEnabled = !aWorking;
            acts.Children.Add(all); acts.Children.Add(none);
            top.Children.Add(acts);
            int todo = jobs.Count(j => j.On && j.Tone != 2 && j.Tone != 4);
            var go = Ui.Button("Primary", Ui.IconLabel("\uE896", aWorking ? "Installation…" : "Réinstaller " + todo + " appli" + (todo > 1 ? "s" : "")), InstallApps);
            go.IsEnabled = !still && !aWorking && todo > 0; go.HorizontalAlignment = HorizontalAlignment.Left;
            top.Children.Add(go);
            ap.Children.Add(top);
            if (aWorking && aStep != null) ap.Children.Add(Small(aStep, "Text", 10));
            var grid = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            foreach (var j in jobs)
            {
                var jj = j;
                var cell = new Grid { Width = 440, Margin = new Thickness(0, 0, 12, 0) };
                cell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                cell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var c = Check(j.App.Name, j.On, !aWorking && j.Tone != 2, b => { jj.On = b; Redraw(); });
                c.ToolTip = j.App.Id; c.VerticalAlignment = VerticalAlignment.Center;
                cell.Children.Add(c);
                if (j.State.Length > 0)
                {
                    var s = Ui.Text(j.Tone == 3 ? "échec (survole pour le détail)" : j.State, 11.5, FontWeights.Normal, "FaintText", new Thickness(10, 0, 0, 0));
                    s.TextWrapping = TextWrapping.NoWrap; s.TextTrimming = TextTrimming.CharacterEllipsis;
                    s.HorizontalAlignment = HorizontalAlignment.Right; s.VerticalAlignment = VerticalAlignment.Center;
                    if (j.Tone == 2 || j.Tone == 4) s.Foreground = new SolidColorBrush(Green); else if (j.Tone == 3) s.Foreground = new SolidColorBrush(Red); else if (j.Tone == 1) s.Foreground = new SolidColorBrush(Amber);
                    s.ToolTip = j.State;
                    Grid.SetColumn(s, 1); cell.Children.Add(s);
                }
                grid.Children.Add(cell);
            }
            ap.Children.Add(grid);
            v.Children.Add(Section("Applis", m.Apps.Count + " applis se réinstallent toutes seules, l'une après l'autre (sans fenêtre à valider la plupart du temps). Celles déjà présentes sont décochées.", ap));

            if (m.Manual.Count > 0)
            {
                var infos = m.ManualInfo != null && m.ManualInfo.Count > 0 ? m.ManualInfo : m.Manual.Select(n => new ManualApp { Name = n }).ToList();
                var mp = new StackPanel();
                foreach (var g in new[] { new { K = "steam", T = "Jeux Steam", G = "" }, new { K = "pilote", T = "Pilotes et outils du matériel", G = "" }, new { K = "appli", T = "Applis", G = "" } })
                {
                    var items = infos.Where(x => x.Kind == g.K).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                    if (items.Count == 0) continue;
                    mp.Children.Add(Ui.Text(g.T.ToUpperInvariant() + "  ·  " + items.Count, 11, FontWeights.SemiBold, "FaintText", new Thickness(0, mp.Children.Count == 0 ? 0 : 10, 0, 6)));
                    var wrap = new WrapPanel();
                    foreach (var a in items)
                    {
                        var aa = a;
                        string best = a.SteamId > 0 ? "" : a.Url.Length > 0 ? "" : "";
                        var b = Ui.Button("Ghost", Ui.IconLabel(best, a.Name), null);
                        b.Margin = new Thickness(0, 0, 6, 6); b.FontSize = 12.5; b.Padding = new Thickness(11, 6, 12, 7);
                        b.ToolTip = a.SteamId > 0 ? "Installer avec Steam, ou voir sa page" : a.Url.Length > 0 ? "Ouvrir le site de l'éditeur, ou chercher où le télécharger" : "Chercher où le télécharger";
                        b.Click += (s2, e2) => { var cm = ManualMenu(aa); cm.PlacementTarget = b; cm.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; cm.IsOpen = true; };
                        wrap.Children.Add(b);
                    }
                    mp.Children.Add(wrap);
                }
                v.Children.Add(Section("À réinstaller à la main", "Pas dans le catalogue de Windows : clique sur une appli pour l'installer avec Steam, ouvrir le site de l'éditeur ou chercher où la télécharger.", mp));
            }

            // ---- dossiers
            if (m.Folders.Count > 0)
            {
                var fp = new StackPanel();
                foreach (var f in m.Folders)
                {
                    var ff = f;
                    var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                    string st; folderState.TryGetValue(f.Key, out st);
                    var b = Ui.Button("Ghost", Ui.IconLabel("\uE777", "Remettre"), () => RestoreFolder(ff)); b.IsEnabled = !still && !aWorking && st == null;
                    DockPanel.SetDock(b, Dock.Right); row.Children.Add(b);
                    var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    tx.Children.Add(Ui.Text(f.Name + "  ·  " + Disks.Gb(f.Bytes) + ", " + f.Files + " fichiers", 13, FontWeights.SemiBold, "Text", new Thickness(0)));
                    var to = Restore.TargetOf(f);
                    var sub = Small(st ?? "vers " + to, st != null && st.StartsWith("✓") ? "Text" : "FaintText", 1);
                    if (st != null && st.StartsWith("✓")) sub.Foreground = new SolidColorBrush(Green);
                    tx.Children.Add(sub);
                    row.Children.Add(tx);
                    fp.Children.Add(row);
                }
                fp.Children.Add(Small("Rien n'est écrasé : si un fichier existe déjà et qu'il est plus récent, il est gardé ; sinon la copie de la sauvegarde arrive à côté, avec « (sauvegarde) » dans son nom.", "FaintText", 8));
                v.Children.Add(Section("Dossiers", null, fp));
            }

            // ---- pilotes / wifi
            if (m.Drivers > 0 || m.Wifi > 0)
            {
                var dp = new StackPanel();
                dp.Children.Add(Small((m.Drivers > 0 ? m.Drivers + " pilotes" : "") + (m.Drivers > 0 && m.Wifi > 0 ? " et " : "") + (m.Wifi > 0 ? m.Wifi + " réseaux Wi-Fi" : "") + " sauvegardés. Windows trouve souvent les pilotes tout seul : fais-le si une carte (son, réseau…) ne marche pas après la réinstallation.", "SubText", 0));
                var b = Ui.Button("Ghost", Ui.IconLabel("\uE7EF", "Remettre les pilotes" + (m.Wifi > 0 ? " et le Wi-Fi" : "")), RestoreAdmin);
                b.IsEnabled = !still && !aWorking; b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 10, 0, 0);
                dp.Children.Add(b);
                v.Children.Add(Section("Pilotes" + (m.Wifi > 0 ? " et Wi-Fi" : ""), null, dp));
            }

            // ---- MyDashboard lui-même
            if (m.Dash > 0)
            {
                var mp = new StackPanel();
                mp.Children.Add(Small(dashMsg ?? "Ta barre, tes favoris, tes sites surveillés, tes serveurs, l'historique de Colis, tes identités Masque, Régie et Garage, comme avant le formatage. MyDashboard redémarre ensuite.",
                    dashMsg != null && !dashMsgBad ? "Text" : "SubText", 0));
                if (dashMsg != null && !dashMsgBad) ((TextBlock)mp.Children[0]).Foreground = new SolidColorBrush(Green);
                var b = Ui.Button("Ghost", Ui.IconLabel("", "Remettre mes réglages"), () => RestoreDash(m));
                b.IsEnabled = !still && !aWorking; b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 10, 0, 0);
                mp.Children.Add(b);
                v.Children.Add(Section("Réglages de MyDashboard", null, mp));
            }
        }

        string dashMsg; bool dashMsgBad;

        void RestoreDash(Manifest m)
        {
            if (still) return;
            var r = MessageBox.Show(Window.GetWindow(this), "Remettre les réglages de MyDashboard sauvegardés le " + m.When.ToString("dd/MM/yyyy") + " ?\n\nCeux d'aujourd'hui sont remplacés, puis MyDashboard redémarre.",
                "MyDashboard", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
            var err = DashData.Restore(m.Dir);
            if (err != null) { dashMsg = "Réglages remis en partie : " + err + "."; dashMsgBad = true; Redraw(); return; }
            dashMsg = "Réglages remis."; dashMsgBad = false; Redraw();
            Shell.Current.RestartFresh();
        }

        void PickBackup()
        {
            var dir = FolderPicker.Pick(Window.GetWindow(this), "Le dossier « " + Backup.FolderPrefix + "… »", null);
            if (dir == null) return;
            if (!File.Exists(Path.Combine(dir, "formatage.json"))) { aMsg = "Ce dossier n'est pas une sauvegarde de MyDashboard (pas de formatage.json)."; aMsgBad = true; Redraw(); return; }
            try { var m = Backup.Load(dir); found = new List<Manifest> { m }; Choose(m); aMsg = null; } catch (Exception ex) { aMsg = ex.Message; aMsgBad = true; }
            Redraw();
        }

        void InstallApps()
        {
            if (still || aWorking) return;
            aWorking = true; cancel = false; aMsg = null;
            var list = jobs.Where(j => j.On && j.Tone != 2 && j.Tone != 4).ToList();
            Redraw();
            Task.Run(() =>
            {
                int k = 0, ok = 0;
                foreach (var j in list)
                {
                    if (cancel) break;
                    k++;
                    j.Tone = 1; j.State = "installation…"; aStep = "Installation " + k + " sur " + list.Count + " : " + j.App.Name;
                    Dispatcher.BeginInvoke(new Action(Redraw));
                    var err = Restore.Install(j.App, () => cancel);
                    if (err == null) { j.Tone = 2; j.State = "✓ installée"; j.On = false; ok++; } else { j.Tone = 3; j.State = err; }
                    Dispatcher.BeginInvoke(new Action(Redraw));
                }
                return ok;
            }).ContinueWith(r => Dispatcher.BeginInvoke(new Action(() =>
            {
                aWorking = false; aStep = null;
                int bad = list.Count(j => j.Tone == 3);
                aMsg = r.Result + " appli" + (r.Result > 1 ? "s" : "") + " installée" + (r.Result > 1 ? "s" : "") + (bad > 0 ? ", " + bad + " ratée" + (bad > 1 ? "s" : "") + " (le détail est à côté de chaque appli)" : "") + ".";
                aMsgBad = bad > 0;
                Redraw();
            })));
        }

        void RestoreFolder(FolderItem f)
        {
            if (still || aWorking) return;
            aWorking = true; cancel = false;
            var from = Path.Combine(chosenM.Dir, f.Saved); var to = Restore.TargetOf(f);
            folderState[f.Key] = "copie…";
            Redraw();
            Task.Run(() => Backup.CopyTree(from, to, (done, name) => { folderState[f.Key] = "copie : " + Disks.Gb(done) + " sur " + Disks.Gb(f.Bytes); if ((DateTime.Now - lastPaint).TotalMilliseconds > 300) { lastPaint = DateTime.Now; Dispatcher.BeginInvoke(new Action(Redraw)); } }, () => cancel, true))
                .ContinueWith(r => Dispatcher.BeginInvoke(new Action(() =>
                {
                    aWorking = false;
                    folderState[f.Key] = r.IsFaulted ? "raté : " + r.Exception.InnerException.Message : "✓ remis dans " + to + (r.Result.Count > 0 ? " (" + r.Result.Count + " fichiers illisibles)" : "");
                    Redraw();
                })));
        }

        void RestoreAdmin()
        {
            if (still || aWorking) return;
            aWorking = true; aMsg = null; aStep = "Windows demande l'autorisation…";
            Redraw();
            Admin.RunElevated(new AdminTask { Kind = "restauration-admin", Dir = chosenM.Dir, Drivers = chosenM.Drivers > 0, Wifi = chosenM.Wifi > 0 }, s => { aStep = s.Step; Dispatcher.BeginInvoke(new Action(Redraw)); })
                .ContinueWith(r => Dispatcher.BeginInvoke(new Action(() =>
                {
                    aWorking = false; aStep = null;
                    if (r.Result.Error != null) { aMsg = "Pilotes / Wi-Fi : " + r.Result.Error; aMsgBad = true; }
                    else { aMsg = "Pilotes remis" + (r.Result.Count > 0 ? " (" + r.Result.Count + " ajoutés)" : "") + (chosenM.Wifi > 0 ? ", réseaux Wi-Fi remis" : "") + ". Redémarre le PC pour finir."; aMsgBad = false; }
                    Redraw();
                })));
        }

        // =============================================================== CLÉ USB

        string iso; int usbDisk = -1; bool uWorking; string uStep; double uPct = -1; string uDone, uError;

        void DrawUsb()
        {
            var v = usbView;
            v.Children.Clear();
            // ---- 1. ISO
            var ip = new StackPanel();
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var pick = Ui.Button("Ghost", Ui.IconLabel("\uE8E5", iso == null ? "Choisir l'ISO de Windows…" : "Changer d'ISO…"), PickIso); pick.Margin = new Thickness(0, 0, 8, 0); pick.IsEnabled = !still && !uWorking;
            row.Children.Add(pick);
            var dl = Ui.Button("Link", Ui.IconLabel("\uE774", "Télécharger Windows 11 sur le site de Microsoft"), () => { try { Process.Start("https://www.microsoft.com/fr-fr/software-download/windows11"); } catch { } });
            row.Children.Add(dl);
            ip.Children.Add(row);
            if (iso != null && (File.Exists(iso) || isoDemo > 0)) ip.Children.Add(Colored("✓  " + Path.GetFileName(iso) + "  ·  " + Disks.Gb(isoDemo > 0 ? isoDemo : new FileInfo(iso).Length), Green, 12.5, FontWeights.SemiBold, 10));
            else if (iso != null) ip.Children.Add(Colored(Path.GetFileName(iso) + " introuvable (déplacé ou supprimé ?) : choisis-le à nouveau", Red, 12.5, FontWeights.SemiBold, 10));
            else ip.Children.Add(Small("Sur la page de Microsoft : « Télécharger l'image disque (ISO) de Windows 11 », choisis Windows 11 puis Français. Environ 6 Go.", "FaintText", 10));
            v.Children.Add(Section("1.  L'ISO de Windows", null, ip));

            // ---- 2. clé
            var kp = new StackPanel();
            var keys = disks == null ? new List<PDisk>() : Disks.UsbKeys(disks);
            var kr = new DockPanel();
            var rf = Ui.Button("Link", Ui.IconLabel("\uE72C", "Actualiser"), () => { disks = null; LoadDisks(); Redraw(); }); rf.IsEnabled = !still && !uWorking;
            DockPanel.SetDock(rf, Dock.Right); kr.Children.Add(rf);
            var wrap = new WrapPanel();
            if (disks == null) wrap.Children.Add(Small("Recherche des clés…", "SubText", 0));
            else if (keys.Count == 0) wrap.Children.Add(Small("Aucune clé USB branchée (8 Go minimum). Branche-la puis « Actualiser ».", "SubText", 0));
            foreach (var k in keys)
            {
                var kk = k;
                string lt = string.Join(" ", k.Volumes.Where(x => x.Letter.Length > 0).Select(x => x.Letter));
                wrap.Children.Add(Chip("f-usb", (lt.Length > 0 ? lt + " " : "") + k.Name + " · " + Disks.Gb(k.Size), usbDisk == k.Number, !uWorking, () => { usbDisk = kk.Number; Redraw(); }));
            }
            kr.Children.Add(wrap);
            kp.Children.Add(kr);
            v.Children.Add(Section("2.  La clé USB", "Seules les clés USB sont proposées : les disques du PC n'apparaissent jamais ici.", kp));

            // ---- 3. créer
            var cp = new StackPanel();
            var key = keys.FirstOrDefault(k => k.Number == usbDisk);
            if (uDone == null)
            {
                if (key != null) cp.Children.Add(Colored("Tout ce qu'il y a sur « " + key.Name + " » (" + Disks.Gb(key.Size) + ") sera effacé.", Amber, 13, FontWeights.SemiBold, 0));
                var go = Ui.Button("Primary", Ui.IconLabel("\uE88E", uWorking ? "Création…" : "Créer la clé"), MakeKey);
                go.IsEnabled = !still && !uWorking && iso != null && key != null; go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 12, 0, 0); go.Padding = new Thickness(18, 11, 18, 11);
                cp.Children.Add(go);
                cp.Children.Add(Small("Environ 10 à 20 minutes. Windows demande l'autorisation administrateur.", "FaintText", 8));
                if (uWorking) { cp.Children.Add(Small(uStep, "Text", 12)); cp.Children.Add(Bar(uPct, Palette)); }
                if (uError != null) cp.Children.Add(Colored(uError, Red));
            }
            else
            {
                cp.Children.Add(Colored("✓  " + uDone, Green, 15, FontWeights.SemiBold, 0));
                cp.Children.Add(Small("Pour t'en servir : clé branchée, redémarre le PC et appuie plusieurs fois sur la touche du menu de démarrage dès l'allumage (souvent F11, F12, F8 ou Échap selon la carte mère), puis choisis la clé. "
                    + "Pense à faire l'onglet « Avant » d'abord.", "SubText"));
                var again = Ui.Button("Link", Ui.IconLabel("\uE72C", "En créer une autre"), () => { uDone = null; Redraw(); }); again.HorizontalAlignment = HorizontalAlignment.Left; again.Margin = new Thickness(0, 10, 0, 0);
                cp.Children.Add(again);
            }
            v.Children.Add(Section("3.  Créer la clé", null, cp));
        }

        void PickIso()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Image ISO|*.iso", Title = "L'ISO de Windows" };
            var dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            if (Directory.Exists(dl)) d.InitialDirectory = dl;
            if (d.ShowDialog(Window.GetWindow(this)) == true) { iso = d.FileName; Redraw(); }
        }

        void MakeKey()
        {
            if (still || uWorking || iso == null || usbDisk < 0) return;
            var key = disks.First(k => k.Number == usbDisk);
            var ok = MessageBox.Show(Window.GetWindow(this), "Effacer complètement « " + key.Name + " » (" + Disks.Gb(key.Size) + ") pour y mettre Windows ?", "Clé USB d'installation", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
            if (ok != MessageBoxResult.OK) return;
            uWorking = true; uError = null; uStep = "Windows demande l'autorisation…"; uPct = -1;
            Redraw();
            Admin.RunElevated(new AdminTask { Kind = "cle-usb", Iso = iso, Disk = usbDisk }, s => { uStep = s.Step; uPct = s.Pct; Dispatcher.BeginInvoke(new Action(Redraw)); })
                .ContinueWith(r => Dispatcher.BeginInvoke(new Action(() =>
                {
                    uWorking = false;
                    if (r.Result.Error != null) uError = "Clé pas créée : " + r.Result.Error;
                    else { uDone = "Clé d'installation prête" + (r.Result.Result.Length > 0 ? " (" + r.Result.Result + ")" : ""); Shell.Current.Toast("Clé USB de Windows prête", "\uE88E"); }
                    disks = null; LoadDisks();
                    Redraw();
                })));
        }

        // =============================================================== FORMATER

        PDisk fDisk; PVolume fVol; bool fWhole; string fFs = "NTFS", fLabel = "", fConfirm = ""; bool fWorking; string fStep, fDone, fError;

        void DrawFormat()
        {
            var v = formatView;
            v.Children.Clear();
            if (disks == null) { v.Children.Add(Ui.Card(Small("Lecture des disques…", "SubText", 0), new Thickness(18, 14, 18, 14))); return; }
            var intro = Small("Choisis un lecteur à formater (son contenu est effacé, le disque reste partagé pareil) ou un disque à effacer entièrement (une seule partition à la fin). Ce qui fait marcher le PC est bloqué.", "SubText", 0);
            intro.Margin = new Thickness(4, 0, 0, 12);
            v.Children.Add(intro);
            foreach (var d in disks)
            {
                var sp = new StackPanel();
                int lv; health.TryGetValue(d.Number, out lv);
                var top = new DockPanel();
                var whyD = Disks.WhyNotDisk(d, pagefiles ?? new List<string>());
                var dd = d;
                if (whyD == null) { var wb = Ui.Button("Ghost", Ui.IconLabel("\uE74D", "Effacer tout le disque"), () => { fDisk = dd; fVol = null; fWhole = true; fConfirm = ""; fDone = null; fError = null; fLabel = ""; fFs = "NTFS"; Redraw(); }); wb.IsEnabled = !still && !fWorking; DockPanel.SetDock(wb, Dock.Right); top.Children.Add(wb); }
                var ic = Ui.GlyphTile(d.Usb ? "\uE88E" : "\uEDA2", 36, 16, 11, lv == 2 ? new[] { Modules.C("#DC2626"), Modules.C("#EF4444"), Modules.C("#F87171") } : Palette);
                ic.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(ic, Dock.Left); top.Children.Add(ic);
                var nm = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                nm.Children.Add(Ui.Text(d.Name + (lv == 2 ? "   ·   va lâcher" : ""), 14, FontWeights.SemiBold, "Text", new Thickness(0)));
                nm.Children.Add(Small(d.BusText + "  ·  " + Disks.Gb(d.Size) + "  ·  disque n° " + d.Number + (whyD != null ? "  ·  pas effaçable en entier : " + whyD : ""), "FaintText", 1));
                top.Children.Add(nm);
                sp.Children.Add(top);
                foreach (var vol in d.Volumes.Where(x => x.Letter.Length > 0))
                {
                    var vv = vol;
                    var row = new DockPanel { Margin = new Thickness(48, 8, 0, 0) };
                    var whyV = Disks.WhyNotVolume(d, vol, pagefiles ?? new List<string>());
                    if (whyV == null) { var b = Ui.Button("Ghost", Ui.IconLabel("\uE7A7", "Formater " + vol.Letter), () => { fDisk = dd; fVol = vv; fWhole = false; fConfirm = ""; fDone = null; fError = null; fLabel = vv.Label; fFs = vv.FileSystem == "FAT32" || vv.FileSystem == "exFAT" ? vv.FileSystem : "NTFS"; Redraw(); }); b.IsEnabled = !still && !fWorking; DockPanel.SetDock(b, Dock.Right); row.Children.Add(b); }
                    var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    tx.Children.Add(Ui.Text(vol.Letter + "  " + (vol.Label.Length > 0 ? vol.Label : "(sans nom)") + "  ·  " + vol.FileSystem + "  ·  " + Disks.Gb(vol.Size - vol.Free) + " utilisés sur " + Disks.Gb(vol.Size), 13, FontWeights.Normal, "Text", new Thickness(0)));
                    if (whyV != null) tx.Children.Add(Small("Bloqué : " + whyV, "FaintText", 1));
                    if (whyV != null) { var fix = UnblockRow(vol); if (fix != null) tx.Children.Add(fix); }
                    row.Children.Add(tx);
                    sp.Children.Add(row);
                }
                if (winHelp && d.Volumes.Any(x => x.Letter == Disks.SystemLetter)) sp.Children.Add(WindowsHelp());
                bool sel = fDisk != null && fDisk.Number == d.Number;
                if (sel) sp.Children.Add(FormatPanel(lv));
                var c = Ui.Card(sp, new Thickness(18, 14, 18, 14)); c.Margin = new Thickness(0, 0, 0, 10);
                if (sel) { c.BorderBrush = new SolidColorBrush(Color.FromArgb(0x90, Red.R, Red.G, Red.B)); c.BorderThickness = new Thickness(1); }
                v.Children.Add(c);
            }
        }

        UIElement FormatPanel(int level)
        {
            var p = new StackPanel { Margin = new Thickness(48, 14, 0, 2) };
            var line = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 12, 0, 0), Child = p };
            line.SetResourceReference(Border.BorderBrushProperty, "Line");
            string what = fWhole ? "tout le disque « " + fDisk.Name + " » (" + string.Join(" ", fDisk.Volumes.Where(x => x.Letter.Length > 0).Select(x => x.Letter)) + ")" : "le lecteur " + fVol.Letter;
            string code = fWhole ? fDisk.Number.ToString() : fVol.Letter.TrimEnd(':');
            if (fDone != null)
            {
                p.Children.Add(Colored("✓  " + fDone, Green, 14, FontWeights.SemiBold, 0));
                var ok = Ui.Button("Link", Ui.IconLabel("\uE73E", "Fermer"), () => { fDisk = null; fDone = null; Redraw(); }); ok.HorizontalAlignment = HorizontalAlignment.Left; ok.Margin = new Thickness(0, 8, 0, 0);
                p.Children.Add(ok);
                return new Border { Margin = new Thickness(0, 10, 0, 0), Child = line };
            }
            p.Children.Add(Ui.Text((fWhole ? "Effacer " : "Formater ") + what, 14, FontWeights.SemiBold, "Text", new Thickness(0)));
            if (level == 2) p.Children.Add(Colored("Ce disque lâche : le formater ne le répare pas, et ce que tu y remettras risque d'être perdu.", Amber, 12, FontWeights.Normal, 4));
            var fs = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            fs.Children.Add(Ui.Text("Format :", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 4, 10, 0)));
            long size = fWhole ? fDisk.Size : fVol.Size;
            foreach (var f in DiskTools.FileSystems)
            {
                var ff = f;
                bool can = f != "FAT32" || fWhole || size <= 32L * 1024 * 1024 * 1024;
                string hint = f == "NTFS" ? "NTFS (Windows, conseillé)" : f == "exFAT" ? "exFAT (Windows, Mac, consoles)" : "FAT32 (tout, fichiers < 4 Go" + (fWhole && size > 32L * 1024 * 1024 * 1024 ? ", 32 Go utilisés" : "") + ")";
                fs.Children.Add(Chip("f-fs", hint, fFs == f, can && !fWorking, () => { fFs = ff; Redraw(); }));
            }
            p.Children.Add(fs);
            var lr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            lr.Children.Add(Ui.Text("Nom :", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 6, 10, 0)));
            var lb = new TextBox { Text = fLabel, Width = 200, Tag = "Nom du lecteur", IsEnabled = !fWorking };
            lb.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            lb.TextChanged += (s, e) => fLabel = lb.Text;
            lr.Children.Add(lb);
            p.Children.Add(lr);
            p.Children.Add(Colored("Tout ce qu'il y a sur " + what + " sera effacé pour de bon.", Red, 12.5, FontWeights.SemiBold, 12));
            var cr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            cr.Children.Add(Ui.Text("Pour confirmer, tape « " + code + " » :", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 6, 10, 0)));
            var cb = new TextBox { Text = fConfirm, Width = 70, IsEnabled = !fWorking };
            cb.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            cr.Children.Add(cb);
            p.Children.Add(cr);
            var br = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            var go = Ui.Button("Primary", Ui.IconLabel("\uE74D", fWorking ? "En cours…" : (fWhole ? "Effacer le disque" : "Formater " + fVol.Letter)), DoFormat);
            go.IsEnabled = !still && !fWorking && string.Equals(fConfirm.Trim().TrimEnd(':'), code, StringComparison.OrdinalIgnoreCase);
            cb.TextChanged += (s, e) => { fConfirm = cb.Text; go.IsEnabled = !still && !fWorking && string.Equals(fConfirm.Trim().TrimEnd(':'), code, StringComparison.OrdinalIgnoreCase); };
            go.Margin = new Thickness(0, 0, 8, 0);
            br.Children.Add(go);
            var no = Ui.Button("Ghost", Ui.IconLabel("\uE711", "Annuler"), () => { fDisk = null; Redraw(); }); no.IsEnabled = !fWorking;
            br.Children.Add(no);
            p.Children.Add(br);
            if (fWorking) p.Children.Add(Small(fStep, "Text", 10));
            if (fError != null) p.Children.Add(Colored(fError, Red));
            return new Border { Margin = new Thickness(0, 10, 0, 0), Child = line };
        }

        // =============================================================== DÉBLOQUER

        /// <summary>Ce qu'on peut faire pour un lecteur bloqué (null = rien).</summary>
        UIElement UnblockRow(PVolume vol)
        {
            string me = Path.GetPathRoot(Updater.ExePath).TrimEnd('\\').ToUpperInvariant();
            bool isWin = vol.Letter == Disks.SystemLetter || vol.Boot;
            if (vol.System || vol.Esp) return null;
            var w = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            if (isWin)
            {
                var b = Ui.Button("Link", Ui.IconLabel("", winHelp ? "Masquer l'aide" : "Réinstaller Windows proprement (efface " + vol.Letter + ")"), () => { winHelp = !winHelp; Redraw(); });
                w.Children.Add(b);
                return w;
            }
            if (vol.Letter == me)
            {
                var b = Ui.Button("Link", Ui.IconLabel("", "Libérer ce lecteur : relancer MyDashboard depuis " + Disks.SystemLetter), MoveHome);
                b.IsEnabled = !still && !unblockBusy && !Working;
                b.ToolTip = "MyDashboard se recopie dans " + Path.GetDirectoryName(Unblock.HomeExe) + ", les raccourcis pointent sur la copie, puis il s'y relance. Tes réglages ne bougent pas.";
                w.Children.Add(b);
            }
            if (pagefiles != null && pagefiles.Contains(vol.Letter))
            {
                if (Unblock.PagefileMovePending(vol.Letter))
                    w.Children.Add(Colored("Mémoire virtuelle déplacée : redémarre le PC pour libérer " + vol.Letter + ".", Amber, 12, FontWeights.SemiBold, 0));
                else
                {
                    var b = Ui.Button("Link", Ui.IconLabel("", "Déplacer la mémoire virtuelle sur " + Disks.SystemLetter + " (redémarrage ensuite)"), () => MovePagefile(vol.Letter));
                    b.IsEnabled = !still && !unblockBusy && !Working;
                    w.Children.Add(b);
                }
            }
            if (w.Children.Count > 0 && unblockMsg != null) w.Children.Add(Small(unblockMsg, "SubText", 2));
            return w.Children.Count > 0 ? w : null;
        }

        void MoveHome()
        {
            if (still || unblockBusy) return;
            unblockBusy = true; unblockMsg = "Copie de MyDashboard sur " + Disks.SystemLetter + "…"; Redraw();
            Task.Run(() => { int n; var exe = Unblock.CopyHome(out n); return Tuple.Create(exe, n); }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                unblockBusy = false;
                if (t.IsFaulted) { unblockMsg = "Copie impossible : " + t.Exception.InnerException.Message; Redraw(); return; }
                unblockMsg = null;
                if (!Shell.Current.RelaunchFrom(t.Result.Item1, "--open formatage " + Unblock.OpenFormatFlag)) { unblockMsg = "Copie faite, mais pas de relance (un travail est en cours). Ferme MyDashboard et ouvre " + t.Result.Item1 + "."; Redraw(); }
            })));
        }

        void MovePagefile(string letter)
        {
            if (still || unblockBusy) return;
            unblockBusy = true; unblockMsg = "Windows demande l'autorisation…"; Redraw();
            Admin.RunElevated(new AdminTask { Kind = "memoire-virtuelle", Letter = letter }, s => { })
                .ContinueWith(r => Dispatcher.BeginInvoke(new Action(() =>
                {
                    unblockBusy = false;
                    unblockMsg = r.Result.Error != null ? "Pas fait : " + r.Result.Error : null;
                    if (r.Result.Error == null) Shell.Current.Toast("Mémoire virtuelle déplacée : redémarre le PC", "");
                    Redraw();
                })));
        }

        /// <summary>Le lecteur de Windows ne s'efface pas depuis Windows : les deux façons de repartir de zéro.</summary>
        UIElement WindowsHelp()
        {
            var p = new StackPanel { Margin = new Thickness(48, 14, 0, 2) };
            var line = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 12, 0, 0), Child = p, Margin = new Thickness(0, 10, 0, 0) };
            line.SetResourceReference(Border.BorderBrushProperty, "Line");
            p.Children.Add(Ui.Text("Réinstaller Windows proprement", 14, FontWeights.SemiBold, "Text", new Thickness(0)));
            p.Children.Add(Small("Windows ne peut pas effacer le lecteur sur lequel il tourne : aucun logiciel ne le peut. Il faut le faire « de l'extérieur », de l'une de ces deux façons.", "SubText", 4));

            p.Children.Add(Ui.Text("1.  D'abord, tout sauvegarder", 13, FontWeights.SemiBold, "Text", new Thickness(0, 12, 0, 0)));
            p.Children.Add(Small("Onglet « Avant » : tes fichiers, la liste de tes applis, les pilotes, le Wi-Fi et les réglages de MyDashboard, sur un autre disque. Après la réinstallation, l'onglet « Après » remet tout.", "SubText", 2));
            var b1 = Ui.Button("Ghost", Ui.IconLabel("", "Ouvrir « Avant »"), () => SetTab(0)); b1.HorizontalAlignment = HorizontalAlignment.Left; b1.Margin = new Thickness(0, 6, 0, 0);
            p.Children.Add(b1);

            p.Children.Add(Ui.Text("2a.  Sans clé USB : « Réinitialiser ce PC »", 13, FontWeights.SemiBold, "Text", new Thickness(0, 14, 0, 0)));
            p.Children.Add(Small("Dans la page qui s'ouvre : « Réinitialiser le PC » → « Supprimer tout » → « Téléchargement dans le cloud » → « Modifier les paramètres » → « Nettoyer le lecteur : Oui ». "
                + "Windows efface " + Disks.SystemLetter + " et se réinstalle tout neuf (environ 1 h, il télécharge environ 4 Go). Les autres disques ne sont pas touchés, sauf si tu choisis « Supprimer les fichiers de tous les lecteurs ».", "SubText", 2));
            var b2 = Ui.Button("Primary", Ui.IconLabel("", "Ouvrir « Réinitialiser ce PC »"), Unblock.OpenReset); b2.HorizontalAlignment = HorizontalAlignment.Left; b2.Margin = new Thickness(0, 6, 0, 0); b2.IsEnabled = !still;
            p.Children.Add(b2);

            long winSize = disks.Where(x => x.Volumes.Any(v => v.Letter == Disks.SystemLetter)).Select(x => x.Size).FirstOrDefault();
            p.Children.Add(Ui.Text("2b.  Avec une clé USB (le plus propre)", 13, FontWeights.SemiBold, "Text", new Thickness(0, 14, 0, 0)));
            p.Children.Add(Small("Onglet « Clé USB » : une clé d'installation de Windows (8 Go ou plus). Redémarre en appuyant sur la touche du menu de démarrage (F11 sur une carte mère MSI, F8 sur Asus, F12 sur Gigabyte), choisis la clé, "
                + "puis à « Où voulez-vous installer Windows ? », supprime seulement les partitions du disque de Windows (repère-le à sa taille : " + Disks.Gb(winSize) + ") et installe sur l'espace libre.", "SubText", 2));
            var b3 = Ui.Button("Ghost", Ui.IconLabel("", "Ouvrir « Clé USB »"), () => SetTab(2)); b3.HorizontalAlignment = HorizontalAlignment.Left; b3.Margin = new Thickness(0, 6, 0, 0);
            p.Children.Add(b3);
            return line;
        }

        void DoFormat()
        {
            if (still || fWorking || fDisk == null) return;
            var t = fWhole ? new AdminTask { Kind = "effacer-disque", Disk = fDisk.Number, FileSystem = fFs, Label = fLabel, Letter = fDisk.Volumes.Where(x => x.Letter.Length > 0).Select(x => x.Letter).FirstOrDefault() ?? "" }
                           : new AdminTask { Kind = "formater-volume", Letter = fVol.Letter, FileSystem = fFs, Label = fLabel };
            string what = fWhole ? "Disque « " + fDisk.Name + " » effacé" : fVol.Letter + " formaté";
            fWorking = true; fError = null; fStep = "Windows demande l'autorisation…";
            Redraw();
            Admin.RunElevated(t, s => { fStep = s.Step; Dispatcher.BeginInvoke(new Action(Redraw)); })
                .ContinueWith(r => Dispatcher.BeginInvoke(new Action(() =>
                {
                    fWorking = false;
                    if (r.Result.Error != null) fError = "Pas fait : " + r.Result.Error;
                    else { fDone = what + " (" + fFs + ")."; Shell.Current.Toast(what, "\uE7A7"); }
                    var keepDisk = fDisk.Number; disks = null; LoadDisks();
                    Redraw();
                })));
        }

        // =============================================================== rendus

        bool demoMode;

        public void Demo(int i)
        {
            demoMode = true;
            try { disks = Disks.Read(); pagefiles = Disks.PagefileLetters(); foreach (var x in SanteApp.Health.Load(false)) health[x.Index] = x.Level; } catch { disks = new List<PDisk>(); pagefiles = new List<string>(); }
            if (i == 0 || i == 5 || i == 6)
            {
                dest = BestDest(); analysed = true;
                apps = new[] { "Steam", "Discord", "Google Chrome", "7-Zip", "SteelSeries GG", "VLC media player", "Git", "Visual Studio Code", "OBS Studio", "Spotify", "WinRAR", "Speccy" }.Select(n => new AppItem { Name = n, Id = n }).ToList();
                manual = new List<string> { "NVIDIA Control Panel", "Samsung Notes", "MSI Center", "Rust", "Project Zomboid", "RimWorld", "Factorio", "AMD Chipset Software", "Overwolf" };
                manualInfo = new List<ManualApp> {
                    new ManualApp { Name = "Rust", Kind = "steam", SteamId = 252490 }, new ManualApp { Name = "Project Zomboid", Kind = "steam", SteamId = 108600 }, new ManualApp { Name = "RimWorld", Kind = "steam", SteamId = 294100 }, new ManualApp { Name = "Factorio", Kind = "steam", SteamId = 427520 },
                    new ManualApp { Name = "NVIDIA Control Panel", Kind = "pilote" }, new ManualApp { Name = "AMD Chipset Software", Kind = "pilote", Url = "https://www.amd.com" }, new ManualApp { Name = "MSI Center", Kind = "appli", Url = "https://www.msi.com" },
                    new ManualApp { Name = "Samsung Notes", Kind = "appli" }, new ManualApp { Name = "Overwolf", Kind = "appli", Url = "https://www.overwolf.com" } };
                skipApps.Add("Speccy"); skipManual.Add("Samsung Notes");
                driverCount = 42; wifiCount = 0; dashBytes = 1700L << 10; dashFiles = 25;
                folders = Backup.PersonalFolders();
                var sizes = new long[] { 1200L << 20, 8400L << 20, 23100L << 20, 61000L << 20, 900L << 20, 15300L << 20 };
                for (int k = 0; k < folders.Count; k++) { if (!folders[k].Disabled) { folders[k].Bytes = sizes[k % sizes.Length]; folders[k].Detail = (1200 + k * 731) + " fichiers"; } }
                foreach (var f in folders) f.Measured = true;
                others = new List<SaveChoice> {
                    new SaveChoice { Key = "jeux-saved", Title = "Saved Games", Path = "x", Group = "jeux", Glyph = "\uE7FC", Detail = "sauvegardes de certains jeux  ·  214 fichiers", Bytes = 380L << 20, Measured = true },
                    new SaveChoice { Key = "jeux-locallow", Title = "LocalLow", Path = "x", Group = "jeux", Glyph = "\uE7FC", Detail = "sauvegardes des jeux Unity (Phasmophobia, Lethal Company…)  ·  1 840 fichiers", Bytes = 2100L << 20, Measured = true },
                    new SaveChoice { Key = "autre:a", Title = "Projets", Path = "x", Group = "autres", Detail = "à la racine de C:  ·  12 480 fichiers", Bytes = 6400L << 20, Measured = true },
                    new SaveChoice { Key = "autre:b", Title = ".ssh", Path = "x", Group = "autres", Glyph = "\uE192", Detail = "dans ton dossier scott  ·  4 fichiers", Bytes = 12000, Measured = true },
                    new SaveChoice { Key = "autre:c", Title = "SteamLibrary", Path = "x", Group = "autres", Glyph = "\uE7FC", On = false, Detail = "à la racine de C: · des jeux : ils se retéléchargent  ·  9 300 fichiers", Bytes = 182000L << 20, Measured = true } };
                showApps = i == 6;
                if (i == 5)
                {
                    var key = new PDisk { Number = 9, Bus = 7, Name = "SanDisk Ultra USB 3.0", Size = 64L * 1000 * 1000 * 1000 };
                    key.Volumes.Add(new PVolume { Letter = "G:", Label = "", FileSystem = "FAT32", Size = key.Size, Free = 61L * 1000 * 1000 * 1000 });
                    disks.Insert(0, key); dest = "G:";
                    folders[3].Largest = 6L * 1024 * 1024 * 1024;
                }
                SetTab(0);
            }
            else if (i == 1)
            {
                var m = new Manifest { When = DateTime.Now.AddHours(-3), Pc = "PC-SCOTTY", Windows = "Windows 11 Famille 25H2", Dir = @"F:\Avant formatage 2026-12-06 03h40", Drivers = 42 };
                m.Apps = new[] { "Steam", "Discord", "Google Chrome", "7-Zip", "SteelSeries GG", "VLC media player", "Git", "OBS Studio", "Spotify", "WinRAR" }.Select(n => new AppItem { Name = n, Id = n.Replace(" ", ".") }).ToList();
                m.Manual = new List<string> { "NVIDIA Control Panel", "MSI Center", "Rust", "Project Zomboid", "Factorio" };
                m.ManualInfo = new List<ManualApp> { new ManualApp { Name = "Rust", Kind = "steam", SteamId = 252490 }, new ManualApp { Name = "Project Zomboid", Kind = "steam", SteamId = 108600 }, new ManualApp { Name = "Factorio", Kind = "steam", SteamId = 427520 },
                    new ManualApp { Name = "NVIDIA Control Panel", Kind = "pilote" }, new ManualApp { Name = "MSI Center", Kind = "appli", Url = "https://www.msi.com" } };
                m.Dash = 25;
                m.Folders = new List<FolderItem> { new FolderItem { Key = "documents", Name = "Documents", Bytes = 8400L << 20, Files = 3120 }, new FolderItem { Key = "images", Name = "Images", Bytes = 23100L << 20, Files = 9811 }, new FolderItem { Key = "bureau", Name = "Bureau", Bytes = 1200L << 20, Files = 214 } };
                found = new List<Manifest> { m };
                already = new HashSet<string> { "Steam" };
                Choose(m);
                jobs[1].Tone = 2; jobs[1].State = "✓ installée"; jobs[1].On = false;
                jobs[2].Tone = 2; jobs[2].State = "✓ installée"; jobs[2].On = false;
                jobs[3].Tone = 1; jobs[3].State = "installation…";
                jobs[5].Tone = 3; jobs[5].State = "échec (code -1978335212) : aucun paquet trouvé";
                aWorking = true; aStep = "Installation 3 sur 8 : 7-Zip";
                folderState["documents"] = "✓ remis dans " + Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                SetTab(1);
            }
            else if (i == 2)
            {
                iso = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "Win11_25H2_French_x64.iso"); isoDemo = 7900000000;
                var fake = new PDisk { Number = 9, Bus = 7, Name = "SanDisk Ultra USB 3.0", Size = 32L * 1000 * 1000 * 1000 };
                fake.Volumes.Add(new PVolume { Letter = "G:", Label = "CLÉ", FileSystem = "FAT32", Size = fake.Size });
                disks.Add(fake); usbDisk = 9;
                uWorking = true; uStep = "Copie de Windows sur la clé…"; uPct = 0.46;
                SetTab(2);
            }
            else
            {
                if (i == 7) winHelp = true;   // aide « Réinstaller Windows »
                if (i == 4)
                {
                    var d = disks.FirstOrDefault(x => x.Volumes.Any(v => Disks.WhyNotVolume(x, v, pagefiles) == null));
                    if (d != null) { fDisk = d; fVol = d.Volumes.First(v => v.Letter.Length > 0 && Disks.WhyNotVolume(d, v, pagefiles) == null); fWhole = false; fLabel = fVol.Label; fConfirm = "E"; }
                }
                SetTab(3);
            }
        }
    }
}
