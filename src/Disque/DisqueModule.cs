using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace MyDashboard.DisqueApp
{
    /// <summary>Le module Espace disque (ex-Analyse Disque) : analyse + nettoyeur.</summary>
    public class DisqueModule : Module
    {
        DisquePage page;
        public override string Id { get { return "disque"; } }
        public override string Title { get { return "Espace disque"; } }
        public override string Blurb { get { return "Trouve ce qui remplit tes disques et nettoie ce qui ne sert à rien, sans risque."; } }
        public override string Glyph { get { return "\uEDA2"; } }
        public override Color[] Colors { get { return new[] { Modules.C("#B45309"), Modules.C("#D97706"), Modules.C("#FBBF24") }; } }
        public override bool Busy { get { return page != null && (page.Scanning || page.Cleaning || page.Deduping); } }
        public override HomeStatus GetHomeStatus()
        {
            if (page != null && page.Scanning) return new HomeStatus("Analyse en cours…", HomeStatus.Tone.Live);
            if (page != null && page.Cleaning) return new HomeStatus("Nettoyage en cours…", HomeStatus.Tone.Live);
            if (page != null && page.Deduping) return new HomeStatus("Recherche de doublons…", HomeStatus.Tone.Live);
            var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
            if (!d.IsReady) return null;
            double free = (double)d.AvailableFreeSpace / d.TotalSize;
            return new HomeStatus(d.Name.TrimEnd('\\') + " " + Fmt.Size(d.AvailableFreeSpace) + " libres", free < 0.1 ? HomeStatus.Tone.Warn : HomeStatus.Tone.Good);
        }
        public override string BusyText { get { return page != null && page.Cleaning ? "Un nettoyage est en cours." : page != null && page.Deduping ? "Une recherche de doublons est en cours." : "Une analyse de disque est en cours."; } }
        public override void OnShown() { if (page != null) page.Shown(); }
        public override void Cancel() { if (page != null) page.Stop(); }
        public override void SelectTab(int i) { if (page != null) page.SelectTab(i); }
        public override bool AcceptsFiles { get { return true; } }
        public override void ReceiveFiles(IList<string> paths)
        {
            var dir = paths.FirstOrDefault(p => Directory.Exists(p));
            if (dir == null) { Shell.Current.Toast("Espace disque attend un dossier ou un disque", "\uEDA2"); return; }
            var v = View; // construit la page si besoin
            page.SetMode(false);
            page.ScanFolder(dir);
        }
        protected override FrameworkElement Build()
        {
            page = new DisquePage(Shell.Current.Still);
            return page.Root;
        }
    }

    // ------------------------------------------------------------------ lignes affichées dans les listes

    public class CulpritRow
    {
        internal CulpritHit Hit;
        public string SizeText { get; set; }
        public string Title { get; set; }
        public string Path { get; set; }
        public string SafeText { get; set; }
        public Brush SafeBack { get; set; }
        public Brush SafeFore { get; set; }
    }

    public class DirRow
    {
        internal DirNode Node;
        public string SizeText { get; set; }
        public string Glyph { get; set; }
        public string Name { get; set; }
        public string Remark { get; set; }
        public Visibility RemarkVis { get; set; }
        public double BarWidth { get; set; }
        public string Pct { get; set; }
        public string Count { get; set; }
        public double Fade { get; set; }
    }

    public class FileRow
    {
        internal FileEntry Entry;
        public string SizeText { get; set; }
        public string Name { get; set; }
        public string Folder { get; set; }
        public string Date { get; set; }
        public double Fade { get; set; }
    }

    public class TypeRow
    {
        public string SizeText { get; set; }
        public string Ext { get; set; }
        public string Desc { get; set; }
        public string Count { get; set; }
        public string Pct { get; set; }
    }

    // ------------------------------------------------------------------ la page

    public class DisquePage
    {
        public FrameworkElement Root { get { return root; } }
        public bool Scanning { get { return scanning; } }
        public bool Cleaning { get { return clean != null && clean.Busy; } }
        public bool Deduping { get { return dupes != null && dupes.Busy; } }
        DupesView dupes;
        int mode;
        static readonly string[] ModeRadios = { "ModeAnalyse", "ModeClean", "ModeDupes" };

        /// <summary>Relancé en administrateur depuis le Nettoyeur : on y revient directement.</summary>
        public const string CleanFlag = "--nettoyer";
        CleanView clean;
        bool cleanMode;

        /// <summary>Analyser (false) ou Nettoyer (true).</summary>
        public void SetMode(bool toClean) { SetMode(toClean ? 1 : 0); }

        /// <summary>0 = Analyser, 1 = Nettoyer, 2 = Doublons.</summary>
        public void SetMode(int m)
        {
            mode = m;
            cleanMode = m == 1;
            if (m == 1 && clean == null)
            {
                clean = new CleanView(demo, isAdmin, () => RelaunchAsAdmin(true));
                F<Border>("CleanHost").Child = clean;
            }
            if (m == 2 && dupes == null)
            {
                dupes = new DupesView(demo);
                F<Border>("DupesHost").Child = dupes;
            }
            var ana = m == 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var n in new[] { "AnaDrives", "AdminBar", "AnaSummary", "AnaTabs", "AnaButtons" }) F<FrameworkElement>(n).Visibility = ana;
            if (m == 0) ShowAdminState();
            F<Border>("CleanHost").Visibility = m == 1 ? Visibility.Visible : Visibility.Collapsed;
            F<Border>("DupesHost").Visibility = m == 2 ? Visibility.Visible : Visibility.Collapsed;
            F<TextBlock>("SubTitle").Text = m == 1 ? "Vide les caches et les fichiers temporaires inutiles, sans toucher à tes fichiers."
                                          : m == 2 ? "Retrouve les fichiers en double et garde un seul exemplaire."
                                          : "Où est passé ton espace ? L'analyse ne supprime rien, elle explique.";
            var rb = F<RadioButton>(ModeRadios[m]);
            if (rb.IsChecked != true) rb.IsChecked = true;
            if (m == 1) clean.Shown();
        }

        public void Shown() { if (cleanMode && clean != null) clean.Shown(); }

        static readonly Color CScanned = Modules.C("#3B82F6");
        static readonly Color CShadow = Modules.C("#F59E0B");
        static readonly Color CInvisible = Modules.C("#EF4444");
        static readonly Color CFree = Modules.C("#3A3F52");
        static readonly Color[] SafetyColors = { Modules.C("#22C55E"), Modules.C("#38BDF8"), Modules.C("#F59E0B"), Modules.C("#EF4444") };

        readonly FrameworkElement root;
        readonly bool demo;
        readonly bool isAdmin;
        readonly DispatcherTimer progressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };

        Scanner scanner;
        bool scanning;
        DriveInfo selDrive;        // disque choisi dans la liste
        DriveInfo scannedDrive;    // disque analysé (null = un dossier)
        string scannedTarget;
        DateTime scanStart;
        long? shadow;
        List<CulpritHit> hits = new List<CulpritHit>();
        DirNode currentDir;
        string summaryText = "", doneText = "";
        bool hasResults;

        T F<T>(string name) where T : class { return (T)root.FindName(name); }
        static SolidColorBrush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        public DisquePage(bool demo)
        {
            this.demo = demo;
            root = (FrameworkElement)MyDashboard.Program.LoadXaml("DisqueView.xaml");
            try { isAdmin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); } catch { }

            LoadDrives();
            ShowAdminState();
            BuildHelp();
            Wire();
            ShowTab();
            for (int i = 0; i < ModeRadios.Length; i++) { int m = i; F<RadioButton>(ModeRadios[i]).Checked += (s, e) => { if (mode != m) SetMode(m); }; }
            if (!demo && Environment.GetCommandLineArgs().Contains(CleanFlag)) SetMode(true);

            var bar = F<Grid>("Bar");
            bar.SizeChanged += (s, e) => { bar.Clip = new RectangleGeometry(new Rect(0, 0, bar.ActualWidth, bar.ActualHeight), 7, 7); };
            progressTimer.Tick += (s, e) => UpdateProgress();
        }

        // =============================================================== câblage

        void Wire()
        {
            F<Button>("BtnScan").Click += (s, e) => { if (scanning) Stop(); else if (selDrive != null) StartScan(selDrive.Name, selDrive); };
            F<Button>("BtnFolder").Click += (s, e) =>
            {
                if (scanning) return;
                var dir = FolderPicker.Pick(Window.GetWindow(root), "Choisir un dossier à analyser", null);
                if (dir != null) ScanFolder(dir);
            };
            F<Button>("BtnReport").Click += (s, e) => SaveReport();
            F<Button>("BtnAdmin").Click += (s, e) => RelaunchAsAdmin();

            foreach (var n in new[] { "TabCulprits", "TabDirs", "TabFiles", "TabTypes", "TabHelp" })
                F<RadioButton>(n).Checked += (s, e) => ShowTab();

            var lc = F<ListBox>("ListCulprits");
            lc.SelectionChanged += (s, e) => ShowExplain();
            lc.MouseDoubleClick += (s, e) => OpenCulprit();
            F<Button>("BtnOpenCulprit").Click += (s, e) => OpenCulprit();
            F<Button>("BtnCleanMgr").Click += (s, e) => Launch("cleanmgr.exe", scannedDrive != null ? "/d " + scannedDrive.Name.Substring(0, 1) : "");
            F<Button>("BtnStorage").Click += (s, e) => Launch("ms-settings:storagesense", null);
            F<Button>("BtnProtect").Click += (s, e) => Launch("SystemPropertiesProtection.exe", null);

            var ld = F<ListBox>("ListDirs");
            ld.MouseDoubleClick += (s, e) => EnterSelectedDir();
            ld.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { EnterSelectedDir(); e.Handled = true; }
                else if (e.Key == Key.Back) { GoUp(); e.Handled = true; }
            };
            F<Button>("BtnUp").Click += (s, e) => GoUp();
            F<Button>("BtnOpenDir").Click += (s, e) =>
            {
                if (currentDir == null) return;
                var r = ld.SelectedItem as DirRow;
                OpenPath((r != null && r.Node != null ? r.Node : currentDir).FullPath, false);
            };

            F<ListBox>("ListFiles").MouseDoubleClick += (s, e) =>
            {
                var r = F<ListBox>("ListFiles").SelectedItem as FileRow;
                if (r != null) OpenPath(r.Entry.FullPath, true);
            };
        }

        // =============================================================== disques

        void LoadDrives()
        {
            var panel = F<WrapPanel>("Drives");
            panel.Children.Clear();
            string sys = Path.GetPathRoot(Environment.SystemDirectory);
            RadioButton first = null, sysBtn = null;
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady || (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable)) continue;
                    var rb = DriveCard(d);
                    panel.Children.Add(rb);
                    if (first == null) first = rb;
                    if (string.Equals(d.Name, sys, StringComparison.OrdinalIgnoreCase)) sysBtn = rb;
                }
                catch { }
            }
            var pick = sysBtn ?? first;
            if (pick != null) pick.IsChecked = true;
        }

        RadioButton DriveCard(DriveInfo d)
        {
            string label = "";
            try { label = d.VolumeLabel; } catch { }
            if (string.IsNullOrEmpty(label)) label = d.DriveType == DriveType.Removable ? "Amovible" : "Disque local";
            long total = d.TotalSize, free = d.AvailableFreeSpace;
            double used = total > 0 ? 1 - free / (double)total : 0;

            var sp = new StackPanel { Width = 150, Margin = new Thickness(2, 3, 2, 3) };
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            top.Children.Add(new TextBlock { Text = "\uEDA2", FontFamily = (FontFamily)Application.Current.FindResource("Glyph"), FontSize = 14, Margin = new Thickness(0, 1, 8, 0), VerticalAlignment = VerticalAlignment.Center });
            top.Children.Add(new TextBlock { Text = d.Name.TrimEnd('\\'), FontWeight = FontWeights.Bold, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center });
            top.Children.Add(new TextBlock { Text = "  " + label, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 100 });
            sp.Children.Add(top);

            var barG = new Grid { Height = 6, Margin = new Thickness(0, 7, 0, 6) };
            barG.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = Solid(Color.FromArgb(0x1C, 255, 255, 255)) });
            var fill = new Border { CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(3, 150 * used) };
            fill.Background = Solid(used > 0.9 ? CInvisible : used > 0.75 ? CShadow : CScanned);
            barG.Children.Add(fill);
            sp.Children.Add(barG);
            sp.Children.Add(new TextBlock { Text = Fmt.Size(free) + " libres sur " + Fmt.Size(total), FontSize = 11.5, Opacity = 0.85 });

            var rb = new RadioButton { Style = (Style)Application.Current.FindResource("Seg"), GroupName = "drive", Content = sp, Margin = new Thickness(0, 0, 8, 8) };
            rb.HorizontalContentAlignment = HorizontalAlignment.Left;
            rb.Checked += (s, e) => { selDrive = d; };
            return rb;
        }

        void ShowAdminState()
        {
            if (!isAdmin) return;
            var bar = F<Border>("AdminBar");
            bar.Background = Solid(Color.FromArgb(0x1A, 0x22, 0xC5, 0x5E));
            bar.BorderBrush = Solid(Color.FromArgb(0x40, 0x22, 0xC5, 0x5E));
            F<TextBlock>("AdminIcon").Text = "\uE73E";
            F<TextBlock>("AdminIcon").Foreground = Solid(Modules.C("#4ADE80"));
            F<TextBlock>("AdminText").Text = "Mode administrateur : tous les dossiers système et les points de restauration seront analysés.";
            F<TextBlock>("AdminText").Foreground = Solid(Modules.C("#CDEBD6"));
            F<Button>("BtnAdmin").Visibility = Visibility.Collapsed;
        }

        // =============================================================== analyse

        public void ScanFolder(string dir)
        {
            if (scanning) { Shell.Current.Toast("Une analyse est déjà en cours", "\uEDA2"); return; }
            try { dir = Path.GetFullPath(dir); } catch { }
            var asDrive = DriveInfo.GetDrives().FirstOrDefault(x => string.Equals(x.Name, dir, StringComparison.OrdinalIgnoreCase) || string.Equals(x.Name, dir + "\\", StringComparison.OrdinalIgnoreCase));
            if (asDrive != null) StartScan(asDrive.Name, asDrive);
            else StartScan(dir.TrimEnd('\\'), null);
        }

        void StartScan(string target, DriveInfo drive)
        {
            if (scanning) return;
            scanner = new Scanner();
            scanning = true;
            scannedDrive = drive;
            scannedTarget = target;
            shadow = null;
            hits = new List<CulpritHit>();
            hasResults = false;
            currentDir = null;
            F<ListBox>("ListCulprits").ItemsSource = null;
            F<ListBox>("ListDirs").ItemsSource = null;
            F<ListBox>("ListFiles").ItemsSource = null;
            F<ListBox>("ListTypes").ItemsSource = null;
            F<Grid>("Bar").Children.Clear();
            F<Grid>("Bar").ColumnDefinitions.Clear();
            F<WrapPanel>("Legend").Children.Clear();
            F<Button>("BtnReport").IsEnabled = false;
            F<TextBlock>("EmptyText").Text = "Analyse en cours… les résultats apparaîtront ici.";
            SetScanButton(true);
            F<TextBlock>("StatusPath").Visibility = Visibility.Visible;
            scanStart = DateTime.Now;
            ShowTab();

            var sc = scanner;
            bool admin = isAdmin && drive != null;

            if (demo)
            {
                // rendu hors écran : analyse synchrone, pas de minuterie ni d'animation
                long? sh = null;
                Exception err = null;
                try { sc.Scan(target); } catch (Exception ex) { err = ex; }
                ScanDone(sc, sh, err);
                return;
            }

            StartSweep();
            progressTimer.Start();
            UpdateProgress();
            var t = new Thread(() =>
            {
                Exception err = null;
                long? sh = null;
                try
                {
                    sc.Scan(target);
                    if (!sc.Cancel && admin) sh = Culprits.GetShadowStorage(target);
                }
                catch (Exception ex) { err = ex; }
                try { root.Dispatcher.BeginInvoke(new Action(() => ScanDone(sc, sh, err))); } catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        public void Stop()
        {
            if (scanner != null) scanner.Cancel = true;
            if (clean != null) clean.Cancel();
            if (dupes != null) dupes.Cancel();
        }

        void SetScanButton(bool running)
        {
            F<TextBlock>("BtnScanGlyph").Text = running ? "\uE71A" : "\uE721";
            F<TextBlock>("BtnScanText").Text = running ? "Arrêter" : "Analyser";
            F<Button>("BtnFolder").IsEnabled = !running;
            foreach (var c in F<WrapPanel>("Drives").Children.OfType<UIElement>()) c.IsEnabled = !running;
        }

        void StartSweep()
        {
            var sweep = F<Border>("Sweep");
            sweep.Visibility = Visibility.Visible;
            var host = F<Grid>("BarHost");
            var tt = new TranslateTransform();
            sweep.RenderTransform = tt;
            double w = host.ActualWidth > 0 ? host.ActualWidth : 900;
            var anim = new DoubleAnimation(-160, w, TimeSpan.FromSeconds(1.5)) { RepeatBehavior = RepeatBehavior.Forever };
            tt.BeginAnimation(TranslateTransform.XProperty, anim);
        }

        void StopSweep()
        {
            var sweep = F<Border>("Sweep");
            var tt = sweep.RenderTransform as TranslateTransform;
            if (tt != null) tt.BeginAnimation(TranslateTransform.XProperty, null);
            sweep.Visibility = Visibility.Collapsed;
        }

        void UpdateProgress()
        {
            if (scanner == null || !scanning) return;
            F<TextBlock>("StatusText").Text = "Analyse de " + TargetName() + " en cours…  " + Fmt.Num(Interlocked.Read(ref scanner.FilesScanned)) + " fichiers, "
                + Fmt.Num(Interlocked.Read(ref scanner.DirsScanned)) + " dossiers";
            F<TextBlock>("StatusRight").Text = (int)(DateTime.Now - scanStart).TotalSeconds + " s";
            F<TextBlock>("StatusPath").Text = scanner.CurrentPath ?? "";
        }

        string TargetName()
        {
            return scannedDrive != null ? scannedDrive.Name.TrimEnd('\\') : "« " + Path.GetFileName(scannedTarget) + " »";
        }

        void ScanDone(Scanner sc, long? sh, Exception err)
        {
            if (sc != scanner) return;
            scanning = false;
            progressTimer.Stop();
            StopSweep();
            SetScanButton(false);
            F<TextBlock>("StatusPath").Visibility = Visibility.Collapsed;
            F<TextBlock>("StatusRight").Text = "";

            if (err != null)
            {
                F<TextBlock>("StatusText").Text = "Erreur pendant l'analyse : " + err.GetBaseException().Message;
                F<TextBlock>("EmptyText").Text = "L'analyse n'a pas pu aller au bout.";
                ShowTab();
                return;
            }
            if (sc.Cancel)
            {
                F<TextBlock>("StatusText").Text = "Analyse arrêtée. Clique sur « Analyser » pour recommencer.";
                F<TextBlock>("EmptyText").Text = "Analyse arrêtée.";
                ShowTab();
                return;
            }

            shadow = sh;
            long scanned = sc.Root.Size;
            long invisible = 0, sw = shadow ?? 0;
            var bar = F<Grid>("Bar");
            var legend = F<WrapPanel>("Legend");

            if (scannedDrive != null)
            {
                var d = scannedDrive;
                long total = 0, free = 0;
                try { total = d.TotalSize; free = d.TotalFreeSpace; } catch { }
                long used = total - free;
                invisible = Math.Max(0, used - scanned - sw);
                long bShadow = Math.Min(sw, Math.Max(0, used));
                long bScanned = Math.Min(scanned, Math.Max(0, used - bShadow));

                string shadowText = shadow.HasValue ? Fmt.Size(sw) : "inconnu (mode administrateur requis)";
                summaryText = "Disque " + d.Name + " : " + Fmt.Size(total) + " au total, " + Fmt.Size(used) + " utilisés, " + Fmt.Size(free) + " libres.\r\n"
                    + "  - Trouvé dans les dossiers : " + Fmt.Size(scanned) + "\r\n"
                    + "  - Points de restauration : " + shadowText + "\r\n"
                    + "  - Invisible pour l'analyse : " + Fmt.Size(invisible);

                F<TextBlock>("StatusText").Text = "Disque " + d.Name.TrimEnd('\\') + "  —  " + Fmt.Size(used) + " utilisés sur " + Fmt.Size(total) + "  ·  " + Fmt.Size(free) + " libres";
                AddSegment(bar, bScanned, CScanned);
                AddSegment(bar, bShadow, CShadow);
                AddSegment(bar, invisible, CInvisible);
                AddSegment(bar, free, CFree);
                AddLegend(legend, CScanned, "Trouvé dans les dossiers", Fmt.Size(scanned));
                AddLegend(legend, CShadow, "Points de restauration", shadow.HasValue ? Fmt.Size(sw) : "inconnu (admin requis)");
                AddLegend(legend, CInvisible, "Invisible pour l'analyse", Fmt.Size(invisible));
                AddLegend(legend, CFree, "Libre", Fmt.Size(free));
            }
            else
            {
                summaryText = "Dossier " + scannedTarget + " : " + Fmt.Size(scanned) + ".";
                F<TextBlock>("StatusText").Text = "Dossier « " + Path.GetFileName(scannedTarget) + " » : " + Fmt.Size(scanned);
                AddSegment(bar, Math.Max(1, scanned), CScanned);
                AddLegend(legend, CScanned, scannedTarget, Fmt.Size(scanned));
            }

            string relPrefix = "";
            if (scannedDrive == null)
            {
                try { var full = Path.GetFullPath(scannedTarget); relPrefix = full.Substring(Path.GetPathRoot(full).Length); }
                catch { relPrefix = "?"; }   // chemin bizarre : aucune règle « à la racine »
            }
            hits = Culprits.Find(sc, relPrefix);
            if (sw > 0 && scannedDrive != null) hits.Add(new CulpritHit { Def = Culprits.Shadow, Path = scannedDrive.Name + "System Volume Information", Size = sw });
            if (scannedDrive != null && invisible > 512L * 1024 * 1024)
                hits.Add(new CulpritHit { Def = Culprits.Invisible, Path = "(" + Fmt.Num(sc.DeniedDirs) + " dossiers n'ont pas pu être lus)", Size = invisible });
            hits = hits.OrderByDescending(h => h.Size).ToList();

            doneText = "Analyse terminée en " + Math.Max(1, (int)(DateTime.Now - scanStart).TotalSeconds) + " s : " + Fmt.Num(sc.FilesScanned) + " fichiers, "
                + Fmt.Num(sc.DirsScanned) + " dossiers" + (sc.DeniedDirs > 0 ? ", " + Fmt.Num(sc.DeniedDirs) + " dossiers inaccessibles" : "") + ".";
            F<TextBlock>("StatusRight").Text = doneText.Replace("Analyse terminée en ", "Terminé en ");

            hasResults = true;
            FillCulprits();
            ShowDir(sc.Root, null);
            FillFiles(sc);
            FillTypes(sc);
            F<Button>("BtnReport").IsEnabled = true;

            F<RadioButton>("TabCulprits").IsChecked = true;
            ShowTab();
            var lc = F<ListBox>("ListCulprits");
            if (lc.Items.Count > 0) lc.SelectedIndex = 0;
            else ShowExplain();

            if (!demo && !Shell.Current.IsActive) Shell.Current.Toast("Analyse terminée", "\uEDA2");
        }

        static void AddSegment(Grid bar, long value, Color c)
        {
            if (value <= 0) return;
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(value, GridUnitType.Star) });
            var r = new Border { Background = Solid(c) };
            Grid.SetColumn(r, bar.ColumnDefinitions.Count - 1);
            bar.Children.Add(r);
        }

        static void AddLegend(WrapPanel p, Color c, string label, string value)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 22, 2) };
            sp.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(3), Background = Solid(c), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 7, 0) });
            sp.Children.Add(Ui.Text(label + "  ", 12, FontWeights.Normal, "SubText", new Thickness(0)));
            sp.Children.Add(Ui.Text(value, 12, FontWeights.SemiBold, "Text", new Thickness(0)));
            p.Children.Add(sp);
        }

        // =============================================================== onglets

        void ShowTab()
        {
            string[] panes = { "PaneCulprits", "PaneDirs", "PaneFiles", "PaneTypes", "PaneHelp" };
            string[] tabs = { "TabCulprits", "TabDirs", "TabFiles", "TabTypes", "TabHelp" };
            int sel = 0;
            for (int i = 0; i < tabs.Length; i++) if (F<RadioButton>(tabs[i]).IsChecked == true) sel = i;
            bool help = sel == 4;
            for (int i = 0; i < panes.Length; i++)
                F<UIElement>(panes[i]).Visibility = i == sel && (help || hasResults) ? Visibility.Visible : Visibility.Collapsed;
            F<UIElement>("Empty").Visibility = help || hasResults ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>Pour les rendus de vérification : choisit l'onglet affiché.</summary>
        public void SelectTab(int i)
        {
            if (i == 11) { SetMode(true); clean.DemoSimulation(); return; }   // le Nettoyeur : registre et périphériques, après une simulation
            if (i == 10) { SetMode(true); return; }   // rendus de vérification : le Nettoyeur
            if (i >= 20) { SetMode(2); if (i > 20) dupes.DemoState(i - 20); return; }   // les doublons (21 = en cours, 22 = vide)
            string[] tabs = { "TabCulprits", "TabDirs", "TabFiles", "TabTypes", "TabHelp" };
            if (i >= 0 && i < tabs.Length) F<RadioButton>(tabs[i]).IsChecked = true;
            ShowTab();
        }

        // =============================================================== coupables cachés

        void FillCulprits()
        {
            var rows = new List<CulpritRow>();
            foreach (var h in hits)
            {
                var c = SafetyColors[(int)h.Def.Safe];
                rows.Add(new CulpritRow
                {
                    Hit = h,
                    SizeText = Fmt.Size(h.Size),
                    Title = h.Def.Title,
                    Path = h.Path,
                    SafeText = CulpritDef.SafetyText(h.Def.Safe),
                    SafeBack = Solid(Color.FromArgb(0x2C, c.R, c.G, c.B)),
                    SafeFore = Solid(Ui.Lighten(c, 0.35)),
                });
            }
            F<ListBox>("ListCulprits").ItemsSource = rows;
        }

        CulpritHit SelectedHit()
        {
            var r = F<ListBox>("ListCulprits").SelectedItem as CulpritRow;
            return r == null ? null : r.Hit;
        }

        void ShowExplain()
        {
            var p = F<StackPanel>("Explain");
            p.Children.Clear();
            var h = SelectedHit();
            var btn = F<Button>("BtnOpenCulprit");
            if (h == null)
            {
                btn.Visibility = Visibility.Collapsed;
                p.Children.Add(Ui.Text(hits.Count == 0
                    ? "Aucun coupable classique trouvé. Regarde les onglets « Dossiers » et « Plus gros fichiers »."
                    : "Clique sur une ligne pour savoir ce que c'est et comment libérer la place.", 13, FontWeights.Normal, "SubText", new Thickness(0)));
                foreach (var t in p.Children.OfType<TextBlock>()) t.TextWrapping = TextWrapping.Wrap;
                return;
            }

            var title = Ui.Text(h.Def.Title, 17, FontWeights.Bold, "Text", new Thickness(0, 0, 0, 4));
            title.TextWrapping = TextWrapping.Wrap;
            p.Children.Add(title);
            var size = Ui.Text(Fmt.Size(h.Size), 22, FontWeights.Bold, null, new Thickness(0, 0, 0, 2));
            size.SetResourceReference(TextBlock.ForegroundProperty, "AccentLight");
            p.Children.Add(size);
            var where = Ui.Text(h.Path, 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 0, 0, 14));
            where.TextWrapping = TextWrapping.Wrap;
            p.Children.Add(where);

            Section(p, "C'EST QUOI ?", h.Def.What);

            p.Children.Add(Ui.Text("PEUT-ON LE SUPPRIMER ?", 11, FontWeights.SemiBold, "FaintText", new Thickness(0, 4, 0, 6)));
            var c = SafetyColors[(int)h.Def.Safe];
            var pill = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 4, 10, 5), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12), Background = Solid(Color.FromArgb(0x2C, c.R, c.G, c.B)) };
            pill.Child = new TextBlock { Text = CulpritDef.SafetyText(h.Def.Safe), FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Solid(Ui.Lighten(c, 0.35)) };
            p.Children.Add(pill);

            Section(p, "COMMENT LIBÉRER LA PLACE", h.Def.HowTo);

            string label = null;
            switch (h.Def.Open)
            {
                case OpenKind.RecycleBin: label = "Ouvrir la Corbeille"; break;
                case OpenKind.SystemProtection: label = "Protection du système"; break;
                case OpenKind.File: label = "Montrer le fichier"; break;
                case OpenKind.Folder: label = "Ouvrir le dossier"; break;
                default: if (h.Def == Culprits.Invisible && !isAdmin) label = "Relancer en administrateur"; break;
            }
            btn.Visibility = label == null ? Visibility.Collapsed : Visibility.Visible;
            if (label != null) F<TextBlock>("BtnOpenCulpritText").Text = label;
        }

        static void Section(StackPanel p, string head, string body)
        {
            p.Children.Add(Ui.Text(head, 11, FontWeights.SemiBold, "FaintText", new Thickness(0, 4, 0, 4)));
            var t = Ui.Text(body, 13, FontWeights.Normal, "Text", new Thickness(0, 0, 0, 12));
            t.TextWrapping = TextWrapping.Wrap;
            t.LineHeight = 19;
            p.Children.Add(t);
        }

        void OpenCulprit()
        {
            var h = SelectedHit();
            if (h == null) return;
            switch (h.Def.Open)
            {
                case OpenKind.RecycleBin: Launch("explorer.exe", "shell:RecycleBinFolder"); break;
                case OpenKind.SystemProtection: Launch("SystemPropertiesProtection.exe", null); break;
                case OpenKind.File: OpenPath(h.Path, true); break;
                case OpenKind.Folder: OpenPath(h.Path, false); break;
                default:
                    if (h.Def == Culprits.Invisible && !isAdmin) RelaunchAsAdmin();
                    else Shell.Current.Toast("Cet élément ne s'ouvre pas dans l'Explorateur : suis l'explication", "\uE946");
                    break;
            }
        }

        // =============================================================== dossiers

        void ShowDir(DirNode dir, DirNode select)
        {
            currentDir = dir;
            F<TextBlock>("DirPath").Text = dir.FullPath + "   ·   " + Fmt.Size(dir.Size);
            F<Button>("BtnUp").IsEnabled = dir.Parent != null;

            var rows = new List<DirRow>();
            var kids = dir.Children.OrderByDescending(c => c.Size).ToList();
            foreach (var c in kids.Take(1000))
            {
                string remark = DirRemark(c);
                rows.Add(new DirRow
                {
                    Node = c,
                    SizeText = Fmt.Size(c.Size),
                    Glyph = "\uE8B7",
                    Name = c.Name,
                    Remark = remark,
                    RemarkVis = remark.Length > 0 ? Visibility.Visible : Visibility.Collapsed,
                    BarWidth = Bar(c.Size, dir.Size),
                    Pct = Fmt.Pct(c.Size, dir.Size),
                    Count = Fmt.Num(CountFiles(c)),
                    Fade = c.Denied ? 0.55 : 1,
                });
            }
            if (dir.FileCount > 0)
            {
                rows.Add(new DirRow
                {
                    SizeText = Fmt.Size(dir.FilesSize),
                    Glyph = "\uE7C3",
                    Name = "(fichiers directement dans ce dossier)",
                    Remark = "",
                    RemarkVis = Visibility.Collapsed,
                    BarWidth = Bar(dir.FilesSize, dir.Size),
                    Pct = Fmt.Pct(dir.FilesSize, dir.Size),
                    Count = Fmt.Num(dir.FileCount),
                    Fade = 0.75,
                });
            }
            rows = rows.OrderByDescending(r => r.Node != null ? r.Node.Size : dir.FilesSize).ToList();
            if (kids.Count > 1000)
                rows.Add(new DirRow { SizeText = "", Glyph = "", Name = "… et " + Fmt.Num(kids.Count - 1000) + " petits dossiers de plus", Remark = "", RemarkVis = Visibility.Collapsed, Pct = "", Count = "", Fade = 0.6 });

            var ld = F<ListBox>("ListDirs");
            ld.ItemsSource = rows;
            if (select != null)
            {
                var r = rows.FirstOrDefault(x => x.Node == select);
                if (r != null) { ld.SelectedItem = r; ld.ScrollIntoView(r); }
            }
        }

        static double Bar(long part, long total)
        {
            if (total <= 0 || part <= 0) return 0;
            return Math.Max(2, 110.0 * part / total);
        }

        static long CountFiles(DirNode n)
        {
            long c = n.FileCount;
            foreach (var k in n.Children) c += CountFiles(k);
            return c;
        }

        string DirRemark(DirNode c)
        {
            if (c.Denied) return "Accès refusé (relancer en administrateur)";
            string full = c.FullPath;
            foreach (var h in hits)
                if (string.Equals(h.Path, full, StringComparison.OrdinalIgnoreCase)) return "⚠ " + h.Def.Title;
            return "";
        }

        void EnterSelectedDir()
        {
            var r = F<ListBox>("ListDirs").SelectedItem as DirRow;
            if (r == null || r.Node == null) return;
            if (r.Node.Children.Count + r.Node.FileCount > 0) ShowDir(r.Node, null);
        }

        void GoUp()
        {
            if (currentDir != null && currentDir.Parent != null) ShowDir(currentDir.Parent, currentDir);
        }

        // =============================================================== fichiers et types

        void FillFiles(Scanner sc)
        {
            var rows = new List<FileRow>();
            foreach (var f in sc.BigFiles)
            {
                string folder = f.Dir.FullPath;
                string low = folder.ToLowerInvariant();
                bool system = low.Contains(":\\windows") || low.Contains(":\\program files") || f.Name.EndsWith(".sys", StringComparison.OrdinalIgnoreCase);
                rows.Add(new FileRow
                {
                    Entry = f,
                    SizeText = Fmt.Size(f.Size),
                    Name = f.Name,
                    Folder = folder,
                    Date = f.Modified == DateTime.MinValue ? "" : f.Modified.ToString("dd/MM/yyyy"),
                    Fade = system ? 0.55 : 1,
                });
            }
            F<ListBox>("ListFiles").ItemsSource = rows;
        }

        void FillTypes(Scanner sc)
        {
            var rows = new List<TypeRow>();
            foreach (var e in sc.Extensions.Values.OrderByDescending(x => x.Size).Take(200))
            {
                rows.Add(new TypeRow
                {
                    SizeText = Fmt.Size(e.Size),
                    Ext = e.Ext,
                    Desc = FileTypes.Describe(e.Ext),
                    Count = Fmt.Num(e.Count),
                    Pct = Fmt.Pct(e.Size, sc.Root.Size),
                });
            }
            F<ListBox>("ListTypes").ItemsSource = rows;
        }

        // =============================================================== aide

        void BuildHelp()
        {
            var p = F<StackPanel>("Help");
            HelpHead(p, "Comment s'en servir");
            HelpLine(p, "1.", "(Conseillé) Clique sur « Relancer en administrateur » et accepte la fenêtre de Windows : l'analyse verra aussi les dossiers système et les points de restauration.");
            HelpLine(p, "2.", "Choisis le disque (en général C:) et clique sur « Analyser ». Compte de 30 secondes à quelques minutes. « Un dossier… » analyse un seul dossier.");
            HelpLine(p, "3.", "Regarde d'abord « Coupables cachés » : c'est là que se trouvent les grosses surprises. Clique sur une ligne : l'explication à droite dit ce que c'est et COMMENT libérer la place sans risque.");
            HelpLine(p, "4.", "« Dossiers » montre les dossiers du plus gros au plus petit. Double-clic pour descendre dedans, Retour arrière pour remonter.");
            HelpLine(p, "5.", "« Plus gros fichiers » liste les 300 fichiers les plus lourds (double-clic pour le montrer dans l'Explorateur).");

            HelpHead(p, "La barre de couleur");
            HelpColor(p, CScanned, "Bleu", "ce que l'analyse a trouvé dans les dossiers");
            HelpColor(p, CShadow, "Orange", "points de restauration de Windows (visibles seulement en mode administrateur)");
            HelpColor(p, CInvisible, "Rouge", "espace utilisé mais invisible pour l'analyse (dossiers protégés…)");
            HelpColor(p, CFree, "Gris", "espace libre");

            HelpHead(p, "Règles de prudence");
            HelpLine(p, "•", "Cet outil ne supprime RIEN. C'est toi qui supprimes, dans l'Explorateur ou avec les outils de Windows.");
            HelpLine(p, "•", "Ne supprime jamais rien à la main dans C:\\Windows, C:\\Program Files ou C:\\ProgramData, sauf si l'explication dit « Oui ».");
            HelpLine(p, "•", "Quand l'explication propose un outil Windows (Nettoyage de disque, Paramètres → Stockage…), utilise-le : c'est la méthode sûre.");
            HelpLine(p, "•", "Après avoir supprimé des fichiers, vide la Corbeille, sinon la place n'est pas libérée.");
            HelpLine(p, "•", "Pour désinstaller un jeu ou un programme : Paramètres → Applications → Applications installées (ne supprime pas le dossier à la main).");

            HelpHead(p, "Besoin d'aide ?");
            HelpLine(p, "•", "Clique sur « Rapport » en haut : un fichier texte est créé sur le Bureau. Envoie-le à la personne qui t'aide.");
        }

        static void HelpHead(StackPanel p, string text)
        {
            p.Children.Add(Ui.Text(text, 15, FontWeights.Bold, "Text", new Thickness(0, p.Children.Count == 0 ? 0 : 18, 0, 8)));
        }

        static void HelpLine(StackPanel p, string bullet, string text)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var b = Ui.Text(bullet, 13, FontWeights.SemiBold, null, new Thickness(0));
            b.SetResourceReference(TextBlock.ForegroundProperty, "AccentLight");
            g.Children.Add(b);
            var t = Ui.Text(text, 13, FontWeights.Normal, "SubText", new Thickness(0));
            t.TextWrapping = TextWrapping.Wrap;
            t.LineHeight = 19;
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            p.Children.Add(g);
        }

        static void HelpColor(StackPanel p, Color c, string name, string text)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            sp.Children.Add(new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), Background = Solid(c), Margin = new Thickness(2, 1, 10, 0), VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(Ui.Text(name + "  ", 13, FontWeights.SemiBold, "Text", new Thickness(0)));
            sp.Children.Add(Ui.Text("= " + text, 13, FontWeights.Normal, "SubText", new Thickness(0)));
            p.Children.Add(sp);
        }

        // =============================================================== actions

        void OpenPath(string path, bool isFile)
        {
            try
            {
                if (isFile)
                {
                    if (File.Exists(path)) Process.Start("explorer.exe", "/select,\"" + path + "\"");
                    else Shell.Current.Toast("Ce fichier n'existe plus (déjà supprimé ?)", "\uE783");
                }
                else
                {
                    if (Directory.Exists(path)) Process.Start("explorer.exe", "\"" + path + "\"");
                    else Shell.Current.Toast("Ce dossier n'existe plus ou n'est pas accessible", "\uE783");
                }
            }
            catch (Exception ex) { Shell.Current.Toast("Impossible d'ouvrir l'Explorateur : " + ex.Message, "\uE783"); }
        }

        static void Launch(string exe, string args)
        {
            try
            {
                var psi = new ProcessStartInfo(exe) { UseShellExecute = true };
                if (!string.IsNullOrEmpty(args)) psi.Arguments = args;
                Process.Start(psi);
            }
            catch (Exception ex) { Shell.Current.Toast("Impossible de lancer « " + exe + " » : " + ex.Message, "\uE783"); }
        }

        void RelaunchAsAdmin() { RelaunchAsAdmin(false); }

        void RelaunchAsAdmin(bool toClean)
        {
            var shell = Shell.Current;
            var busy = shell.AllModules.Where(m => m.Built && m.Busy && m.Id != "disque").ToList();
            if (busy.Count > 0)
            {
                var r = MessageBox.Show(shell, string.Join("\n", busy.Select(m => m.BusyText)) + "\n\nMyDashboard va se relancer en administrateur : tout arrêter ?",
                    "MyDashboard", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (r != MessageBoxResult.Yes) return;
            }
            try
            {
                Process.Start(new ProcessStartInfo(Updater.ExePath) { UseShellExecute = true, Verb = "runas", Arguments = "--elevated --open disque" + (toClean ? " " + CleanFlag : "") });
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return; // fenêtre de Windows refusée : on reste en mode normal
            }
            foreach (var m in shell.AllModules.Where(x => x.Built)) { try { m.Cancel(); } catch { } }
            shell.ForceClose();
        }

        // =============================================================== rapport

        void SaveReport()
        {
            if (scanner == null || scanner.Root == null || !hasResults) return;
            var sc = scanner;
            var sb = new StringBuilder();
            sb.AppendLine("RAPPORT ANALYSE DISQUE — " + DateTime.Now.ToString("dd/MM/yyyy HH:mm"));
            sb.AppendLine("Ordinateur : " + Environment.MachineName + "    Mode administrateur : " + (isAdmin ? "oui" : "non"));
            sb.AppendLine(summaryText);
            sb.AppendLine(doneText);
            sb.AppendLine();
            sb.AppendLine("=== COUPABLES CACHÉS ===");
            foreach (var h in hits)
                sb.AppendLine(Fmt.Size(h.Size).PadLeft(10) + "  " + h.Def.Title + "  [" + CulpritDef.SafetyText(h.Def.Safe) + "]  " + h.Path);
            sb.AppendLine();
            sb.AppendLine("=== PLUS GROS DOSSIERS (3 niveaux) ===");
            ReportTree(sb, sc.Root, 0, new[] { 15, 8, 5 });
            sb.AppendLine();
            sb.AppendLine("=== 50 PLUS GROS FICHIERS ===");
            foreach (var f in sc.BigFiles.Take(50))
                sb.AppendLine(Fmt.Size(f.Size).PadLeft(10) + "  " + f.FullPath);
            sb.AppendLine();
            sb.AppendLine("=== TYPES DE FICHIERS ===");
            foreach (var e in sc.Extensions.Values.OrderByDescending(x => x.Size).Take(25))
                sb.AppendLine(Fmt.Size(e.Size).PadLeft(10) + "  " + e.Ext.PadRight(18) + Fmt.Num(e.Count).PadLeft(10) + " fichiers   " + FileTypes.Describe(e.Ext));

            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string what = scannedDrive != null ? "disque " + scannedDrive.Name.Substring(0, 1) : "dossier " + Safe(Path.GetFileName(scannedTarget));
            string file = Path.Combine(desktop, "Rapport " + what + " " + DateTime.Now.ToString("yyyy-MM-dd HH'h'mm") + ".txt");
            try
            {
                File.WriteAllText(file, sb.ToString(), Encoding.UTF8);
                Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
                Shell.Current.Toast("Rapport enregistré sur le Bureau", "\uE8A5");
            }
            catch (Exception ex) { Shell.Current.Toast("Impossible d'enregistrer le rapport : " + ex.Message, "\uE783"); }
        }

        static string Safe(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name;
        }

        static void ReportTree(StringBuilder sb, DirNode n, int depth, int[] limits)
        {
            if (depth >= limits.Length) return;
            foreach (var c in n.Children.OrderByDescending(x => x.Size).Take(limits[depth]))
            {
                if (c.Size < 100L * 1024 * 1024 && depth > 0) break;
                sb.AppendLine(Fmt.Size(c.Size).PadLeft(10) + "  " + new string(' ', depth * 4) + c.FullPath + (c.Denied ? "  (accès refusé)" : ""));
                ReportTree(sb, c, depth + 1, limits);
            }
        }
    }
}
