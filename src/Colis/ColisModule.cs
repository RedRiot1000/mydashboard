using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;
using Ellipse = System.Windows.Shapes.Ellipse;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace MyDashboard.ColisApp
{
    class Pick
    {
        public string Path;
        public bool IsDir;
        public long Size = -1;   // -1 = calcul en cours
        public int Count;
    }

    /// <summary>Le module Colis dans MyDashboard (enveloppe la page).</summary>
    public class ColisModule : Module
    {
        ColisPage page;
        public override string Id { get { return "colis"; } }
        public override string Title { get { return "Colis"; } }
        public override string Blurb { get { return "Compresse tes fichiers et envoie-les en ligne : le lien est copié tout seul."; } }
        public override string Glyph { get { return ""; } }
        public override Color[] Colors { get { return new[] { Modules.C("#047857"), Modules.C("#10B981"), Modules.C("#34D399") }; } }
        public override bool Busy { get { return page != null && (page.Working || page.VideoBusy); } }
        public override HomeStatus GetHomeStatus()
        {
            if (page != null && page.Working) return new HomeStatus("Envoi en cours…", HomeStatus.Tone.Live);
            var hist = Store.LoadHistory();
            int alive = hist.Count(h => h.Url != null && !(h.ExpiresDate.HasValue && h.ExpiresDate.Value < DateTime.Now));
            if (alive > 0) return new HomeStatus(alive + " lien" + (alive > 1 ? "s" : "") + " en ligne", HomeStatus.Tone.Good);
            return new HomeStatus(hist.Count == 0 ? "Aucun envoi pour l'instant" : "Aucun lien actif", HomeStatus.Tone.Neutral);
        }
        public override string BusyText { get { return page != null && page.VideoBusy ? "Une vidéo est en cours de compression." : "Un colis est en cours de compression ou d'envoi."; } }
        public override void Cancel() { PhoneShare.Stop(); if (page != null) { page.CancelWork(); page.CancelVideo(); } }
        public override bool AcceptsFiles { get { return true; } }
        public override void ReceiveFiles(IList<string> paths) { var v = View; page.Receive(paths); }
        /// <summary>Rendus de vérification : 10 = mode vidéo, 11 = en cours, 12 = terminé, 13 = ffmpeg à télécharger.</summary>
        public override void SelectTab(int i) { var v = View; page.DemoTab(i); }
        protected override FrameworkElement Build()
        {
            if (!Shell.Current.Still) ColisInfo.MigrateFromStandalone();
            page = new ColisPage(Shell.Current.Still);
            return page.Root;
        }
        public override void OnShown() { page.RefreshHistory(); page.PageShown(); }
        public override void OnDisabled() { Capture.RemoveHotkey(); }
        public override void OnEnabled() { Capture.ApplyHotkey(); }

        static ColisModule Instance { get { return Shell.Current == null ? null : Shell.Current.AllModules.OfType<ColisModule>().FirstOrDefault(); } }

        /// <summary>Ajoute un envoi à l'historique (même si la page n'a jamais été ouverte).</summary>
        public static void AddSent(Sent entry)
        {
            var m = Instance;
            if (m != null && m.page != null) { m.page.AddSent(entry); return; }
            var h = Store.LoadHistory();
            h.Insert(0, entry);
            Store.Save(h);
        }

        /// <summary>Ouvre MyDashboard sur Colis, mode Capture (clic sur la vignette).</summary>
        public static void OpenCapture()
        {
            var m = Instance;
            if (m == null) return;
            Shell.Current.BringToFront();
            if (CaptureApp.CaptureModule.OpenImages()) return;      // la capture d'écran vit maintenant dans Capture › Images
            Shell.Current.Navigate("colis");
            var v = m.View;
            m.page.SetMode(2);
        }
    }

    public class ColisPage
    {
        readonly FrameworkElement root;
        public FrameworkElement Root { get { return root; } }
        public bool Working { get { return working; } }

        // ---------- modes : 0 = envoyer, 1 = vidéo pour Discord, 2 = capture d'écran ----------
        VideoView video;
        CaptureView capture;
        PhoneView phone;
        int mode;
        bool videoMode { get { return mode == 1; } }
        public bool VideoBusy { get { return video != null && video.Busy; } }
        public void CancelVideo() { if (video != null) video.Cancel(); }
        static readonly string[] ModeRadios = { "ModeSend", "ModeVideo", "ModeCapture", "ModePhone" };
        static readonly string[] ModeSubtitles = { "Compresse et partage en un glisser-déposer", "Réduis une vidéo pour Discord", "Zone, fenêtre ou écran entier", "Par le Wi-Fi, avec un QR code" };

        public void SetVideoMode(bool on) { SetMode(on ? 1 : 0); }

        public void SetMode(int m)
        {
            if (m == mode && (m != 0 || F<FrameworkElement>("SendDrop").Visibility == Visibility.Visible)) { Check(m); return; }
            if (m != 0 && working) { Toast("Attends la fin du colis en cours", "\uE7BA"); Check(mode); return; }
            if (mode == 1 && VideoBusy) { Toast("Attends la fin de la compression", "\uE7BA"); Check(mode); return; }
            if (m == 2 && !demo && CaptureApp.CaptureModule.OpenImages()) { Check(mode); return; }
            mode = m;
            if (m == 1 && video == null)
            {
                video = new VideoView(demo, path => { SetMode(0); AddPaths(new[] { path }); });
                F<Border>("VideoHost").Child = video;
            }
            if (m == 2 && capture == null)
            {
                capture = new CaptureView(demo, path => { SetMode(0); AddPaths(new[] { path }); });
                F<Border>("CaptureHost").Child = capture;
            }
            if (m == 3 && phone == null)
            {
                phone = new PhoneView(demo);
                F<Border>("PhoneHost").Child = phone;
            }
            var send = m == 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var n in new[] { "SendDrop", "SendOptions", "SendActions" }) F<FrameworkElement>(n).Visibility = send;
            F<Border>("VideoHost").Visibility = m == 1 ? Visibility.Visible : Visibility.Collapsed;
            F<Border>("CaptureHost").Visibility = m == 2 ? Visibility.Visible : Visibility.Collapsed;
            F<Border>("PhoneHost").Visibility = m == 3 ? Visibility.Visible : Visibility.Collapsed;
            F<Button>("BtnSendTo").Visibility = send;
            F<TextBlock>("SubTitle").Text = ModeSubtitles[m];
            Check(m);
            if (m == 1) video.Shown();
            if (m == 2) capture.Shown();
            if (m == 3) phone.Shown();
        }

        void Check(int m)
        {
            var rb = F<RadioButton>(ModeRadios[m]);
            if (rb.IsChecked != true) rb.IsChecked = true;
        }

        public void PageShown()
        {
            if (mode == 1 && video != null) video.Shown();
            if (mode == 2 && capture != null) capture.Shown();
        }

        /// <summary>Fichiers reçus : en mode vidéo, une vidéo est chargée ; sinon ils vont dans le colis.</summary>
        public void Receive(IList<string> paths)
        {
            if (videoMode && video != null && video.TryLoad(paths)) return;
            if (mode == 3 && phone != null) { phone.AddPaths(paths); return; }
            if (mode != 0 && !VideoBusy) SetMode(0);
            AddPaths(paths);
        }

        public void AddSent(Sent entry)
        {
            hist.Insert(0, entry);
            if (hist.Count > 300) hist.RemoveRange(300, hist.Count - 300);
            if (!demo) Store.Save(hist);
            RefreshHistory();
        }

        public void DemoTab(int i)
        {
            if (i >= 30) { SetMode(3); phone.DemoState(i - 30); return; }
            if (i >= 20) { SetMode(2); if (i > 20) capture.DemoState(i - 20); return; }
            if (i < 10) return;
            SetMode(1);
            if (i > 10) video.DemoState(i - 10);
        }
        Dispatcher Dispatcher { get { return root.Dispatcher; } }
        TaskbarItemInfo TaskbarItemInfo { get { return Shell.Current.TaskbarItemInfo ?? (Shell.Current.TaskbarItemInfo = new TaskbarItemInfo()); } }
        object FindResource(object key) { return root.FindResource(key); }
        static readonly DependencyProperty OpacityProperty = UIElement.OpacityProperty;
        readonly Settings st;
        readonly List<Sent> hist;
        readonly bool demo;
        readonly List<Pick> picks = new List<Pick>();
        bool loading = true;

        // --- travail en cours (partagé avec le fil de travail) ---
        volatile bool working, cancel;
        volatile int phase;                 // 0 préparation, 1 compression, 2 envoi
        long cur, tot;
        volatile string phaseLabel = "", curFile = "";
        UploadHandle upHandle;
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        readonly Queue<KeyValuePair<DateTime, long>> samples = new Queue<KeyValuePair<DateTime, long>>();
        int lastPhase = -1;
        string doneUrl, donePath;
        bool lastFailed;

        T F<T>(string name) where T : class { return (T)root.FindName(name); }

        public ColisPage(bool demo)
        {
            this.demo = demo;
            root = (FrameworkElement)MyDashboard.Program.LoadXaml("ColisView.xaml");
            root.AllowDrop = true;

            st = Store.LoadSettings();
            hist = Store.LoadHistory();

            Wire();
            for (int i = 0; i < ModeRadios.Length; i++) { int m = i; F<RadioButton>(ModeRadios[i]).Checked += (s, e) => SetMode(m); }
            ApplySettings();
            loading = false;
            RefreshItems();
            RefreshHistory();
            RefreshSendTo();

            tick.Tick += (s, e) => UpdateProgress();
            var minute = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            minute.Tick += (s, e) => RefreshHistory();
            minute.Start();

        }

        // =============================================================== câblage

        void Wire()
        {
            F<Button>("BtnAddFiles").Click += (s, e) => BrowseFiles();
            F<Button>("BtnAddFiles2").Click += (s, e) => BrowseFiles();
            F<Button>("BtnAddFolder").Click += (s, e) => BrowseFolder();
            F<Button>("BtnAddFolder2").Click += (s, e) => BrowseFolder();
            F<Button>("BtnClear").Click += (s, e) => { picks.Clear(); RefreshItems(); };
            F<Button>("BtnGo").Click += (s, e) => Go();
            F<Button>("BtnCancel").Click += (s, e) => CancelWork();
            F<Button>("BtnCopy").Click += (s, e) => { if (lastFailed) Go(); else if (doneUrl != null) CopyLink(doneUrl); };
            F<Button>("BtnOpen").Click += (s, e) => OpenUrl(doneUrl);
            F<Button>("BtnFolder").Click += (s, e) => ShowInExplorer(donePath);
            F<Button>("BtnNew").Click += (s, e) => { picks.Clear(); F<TextBox>("ArchiveName").Text = ""; F<PasswordBox>("Password").Password = ""; ShowState("ready"); RefreshItems(); };
            F<Button>("BtnBrowse").Click += (s, e) => BrowseOutput();
            F<Button>("BtnClearHist").Click += (s, e) => ClearHistory();
            F<Button>("BtnSendTo").Click += (s, e) => ToggleSendTo();

            foreach (var n in new[] { "LvlMax", "LvlFast", "LvlStore", "SvcGofile", "SvcLitterbox", "SvcCatbox", "Exp1h", "Exp12h", "Exp24h", "Exp72h" })
                F<RadioButton>(n).Checked += (s, e) => OptionsChanged();
            foreach (var n in new[] { "UploadToggle", "FallbackToggle", "KeepToggle", "RawToggle" })
            {
                F<CheckBox>(n).Checked += (s, e) => OptionsChanged();
                F<CheckBox>(n).Unchecked += (s, e) => OptionsChanged();
            }
            F<PasswordBox>("Password").PasswordChanged += (s, e) => UpdateHints();
            F<TextBox>("ArchiveName").TextChanged += (s, e) => UpdateHints();

            root.DragEnter += OnDragOver;
            root.DragOver += OnDragOver;
            root.DragLeave += (s, e) => F<Border>("DropOverlay").Visibility = Visibility.Collapsed;
            root.Drop += OnDrop;

            root.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control && !(Keyboard.FocusedElement is TextBox) && Clipboard.ContainsFileDropList())
                {
                    AddPaths(Clipboard.GetFileDropList().Cast<string>());
                    e.Handled = true;
                }
            };
        }

        void ApplySettings()
        {
            F<RadioButton>(st.Level == "Fast" ? "LvlFast" : st.Level == "Store" ? "LvlStore" : "LvlMax").IsChecked = true;
            var svc = Uploader.Get(st.Service).Id;
            F<RadioButton>(svc == "litterbox" ? "SvcLitterbox" : svc == "catbox" ? "SvcCatbox" : "SvcGofile").IsChecked = true;
            var exp = new[] { "1h", "12h", "24h", "72h" }.Contains(st.Expiry) ? st.Expiry : "72h";
            F<RadioButton>("Exp" + exp).IsChecked = true;
            F<CheckBox>("UploadToggle").IsChecked = st.Upload;
            F<CheckBox>("FallbackToggle").IsChecked = st.Fallback;
            F<CheckBox>("KeepToggle").IsChecked = st.KeepCopy;
        }

        bool On(string name) { return F<CheckBox>(name).IsChecked == true; }
        bool Sel(string name) { return F<RadioButton>(name).IsChecked == true; }

        void OptionsChanged()
        {
            if (loading) return;
            st.Level = Sel("LvlFast") ? "Fast" : Sel("LvlStore") ? "Store" : "Max";
            st.Service = Sel("SvcLitterbox") ? "litterbox" : Sel("SvcCatbox") ? "catbox" : "gofile";
            st.Expiry = Sel("Exp1h") ? "1h" : Sel("Exp12h") ? "12h" : Sel("Exp24h") ? "24h" : "72h";
            st.Upload = On("UploadToggle");
            st.Fallback = On("FallbackToggle");
            st.KeepCopy = On("KeepToggle");
            if (!demo) Store.Save(st);
            UpdateHints();
        }

        bool RawMode { get { return OneFile && On("RawToggle") && On("UploadToggle"); } }
        bool OneFile { get { return picks.Count == 1 && !picks[0].IsDir; } }

        void UpdateHints()
        {
            if (loading) return;
            bool up = On("UploadToggle");
            bool raw = RawMode;
            var svc = Uploader.Get(st.Service);

            F<UIElement>("SharePanel").Visibility = up ? Visibility.Visible : Visibility.Collapsed;
            F<UIElement>("ExpiryRow").Visibility = svc.Expiries != null ? Visibility.Visible : Visibility.Collapsed;
            F<TextBlock>("SvcBlurb").Text = svc.Blurb;

            var keep = F<CheckBox>("KeepToggle");
            keep.Visibility = up && !raw ? Visibility.Visible : Visibility.Collapsed;
            bool showDir = !raw && (!up || On("KeepToggle"));
            F<UIElement>("KeepRow").Visibility = showDir ? Visibility.Visible : Visibility.Collapsed;
            F<TextBlock>("OutDirText").Text = (up ? "" : "Enregistrer dans  ") + st.OutputDir;

            F<UIElement>("RawToggle").Visibility = OneFile && up ? Visibility.Visible : Visibility.Collapsed;
            foreach (var n in new[] { "LvlMax", "LvlFast", "LvlStore" }) F<UIElement>(n).IsEnabled = !raw;
            F<UIElement>("Password").IsEnabled = !raw;
            F<UIElement>("ArchiveName").IsEnabled = !raw;

            bool pw = F<PasswordBox>("Password").Password.Length > 0 && !raw;
            bool badPw = pw && !PasswordOk;
            var hint = F<TextBlock>("PwHint");
            hint.Text = raw && IsArchive(picks[0].Path) ? "Déjà compressé : il part tel quel, sans repasser par un ZIP. Décoche ci-dessous pour l'emballer quand même (avec mot de passe par ex.)."
                      : raw ? "Le fichier part tel quel : pas de mot de passe possible."
                      : badPw ? "Pas d'accents ni de caractères spéciaux hors clavier anglais : 7-Zip et WinRAR ne sauraient pas l'ouvrir."
                      : pw ? "Chiffré en AES-256. Pour l'ouvrir : 7-Zip, WinRAR ou PeaZip (l'explorateur Windows ne sait pas le faire)."
                      : "Sans mot de passe, l'archive s'ouvre partout, même avec l'explorateur Windows.";
            hint.Foreground = badPw ? new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5)) : pw ? (Brush)FindResource("AccentLight") : (Brush)FindResource("FaintText");

            F<TextBox>("ArchiveName").Tag = AutoName();

            F<TextBlock>("GoLabel").Text = !up ? "Compresser" : raw ? "Envoyer" : "Compresser et envoyer";
            F<TextBlock>("GoGlyph").Text = up ? "" : "";

            string h;
            if (picks.Count == 0) h = "Ajoute au moins un fichier ou un dossier pour commencer.";
            else
            {
                long total = picks.Sum(p => Math.Max(0, p.Size));
                bool counting = picks.Any(p => p.Size < 0);
                h = (counting ? "≈ " : "") + Fmt.Size(total) + " à " + (raw ? "envoyer" : "compresser");
                if (up)
                {
                    h += " → " + svc.Name;
                    if (svc.MaxBytes > 0 && total > svc.MaxBytes)
                        h += On("FallbackToggle") ? "  ·  trop lourd pour " + svc.Name + ", un autre service prendra peut-être le relais" : "  ·  attention : " + svc.Name + " limite à " + Fmt.Size(svc.MaxBytes);
                }
                if (pw) h += "  ·  🔒 protégé";
            }
            F<TextBlock>("GoHint").Text = h;
            bool can = picks.Count > 0 && !badPw;
            F<Button>("BtnGo").IsEnabled = can;
            F<Button>("BtnGo").Opacity = can ? 1 : 0.45;
        }

        // ZIP AES : 7-Zip n'accepte que l'ASCII imprimable
        bool PasswordOk { get { return F<PasswordBox>("Password").Password.All(c => c >= 32 && c < 127); } }

        string AutoName()
        {
            if (picks.Count == 1)
            {
                var p = picks[0];
                return p.IsDir ? Path.GetFileName(p.Path.TrimEnd('\\')) : Path.GetFileNameWithoutExtension(p.Path);
            }
            return "Colis du " + DateTime.Now.ToString("dd-MM-yyyy HH'h'mm");
        }

        static string Clean(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            name = name.Trim().TrimEnd('.');
            if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
            return name.Length == 0 ? "Colis" : name;
        }

        // =============================================================== sélection

        void OnDragOver(object s, DragEventArgs e)
        {
            bool ok = e.Data.GetDataPresent(DataFormats.FileDrop) && !working;
            e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
            F<Border>("DropOverlay").Visibility = ok ? Visibility.Visible : Visibility.Collapsed;
            e.Handled = true;
        }

        void OnDrop(object s, DragEventArgs e)
        {
            F<Border>("DropOverlay").Visibility = Visibility.Collapsed;
            e.Handled = true;
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var dropped = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (mode == 3 && phone != null) { phone.AddPaths(dropped); return; }
            if (mode == 2) { if (working) return; SetMode(0); AddPaths(dropped); return; }
            if (videoMode) { if (video != null && !video.Busy && !video.TryLoad(dropped)) Toast("Glisse un fichier vidéo (mp4, mkv, mov…)", ""); return; }
            if (working) return;
            AddPaths(dropped);
        }

        void BrowseFiles()
        {
            var d = new OpenFileDialog { Multiselect = true, Title = "Choisir les fichiers à mettre dans le colis" };
            if (d.ShowDialog(Shell.Current) == true) AddPaths(d.FileNames);
        }

        void BrowseFolder()
        {
            var p = FolderPicker.Pick(Shell.Current, "Choisir un dossier à mettre dans le colis", null);
            if (p != null) AddPaths(new[] { p });
        }

        void BrowseOutput()
        {
            var p = FolderPicker.Pick(Shell.Current, "Où ranger les archives ?", st.OutputDir);
            if (p == null) return;
            st.OutputDir = p;
            if (!demo) Store.Save(st);
            UpdateHints();
        }

        public void AddPaths(IEnumerable<string> paths)
        {
            if (working) { Toast("Attends la fin du colis en cours", ""); return; }
            if (F<UIElement>("DonePanel").Visibility == Visibility.Visible && !lastFailed)
            {
                picks.Clear(); F<TextBox>("ArchiveName").Text = ""; ShowState("ready");
            }
            int added = 0;
            foreach (var raw in paths)
            {
                string p;
                try { p = Path.GetFullPath(raw); } catch { continue; }
                bool dir = Directory.Exists(p);
                if (!dir && !File.Exists(p)) continue;
                if (picks.Any(x => string.Equals(x.Path, p, StringComparison.OrdinalIgnoreCase))) continue;
                var pick = new Pick { Path = p, IsDir = dir };
                if (!dir) { pick.Size = new FileInfo(p).Length; pick.Count = 1; }
                picks.Add(pick);
                added++;
                if (dir) MeasureAsync(pick);
            }
            if (added > 0 && F<UIElement>("DonePanel").Visibility == Visibility.Visible) ShowState("ready");
            RefreshItems();
        }

        void MeasureAsync(Pick p)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                long size = 0; int count = 0;
                try
                {
                    var stack = new Stack<DirectoryInfo>();
                    stack.Push(new DirectoryInfo(p.Path));
                    while (stack.Count > 0)
                    {
                        var d = stack.Pop();
                        FileSystemInfo[] kids;
                        try { kids = d.GetFileSystemInfos(); } catch { continue; }
                        foreach (var k in kids)
                        {
                            var sub = k as DirectoryInfo;
                            if (sub != null) { if ((sub.Attributes & FileAttributes.ReparsePoint) == 0) stack.Push(sub); }
                            else { size += ((FileInfo)k).Length; count++; }
                        }
                    }
                }
                catch { }
                Dispatcher.BeginInvoke(new Action(() => { p.Size = size; p.Count = count; RefreshItems(); }));
            });
        }

        void RefreshItems()
        {
            var host = F<StackPanel>("ItemsHost");
            host.Children.Clear();
            foreach (var p in picks) host.Children.Add(ItemRow(p));
            bool any = picks.Count > 0;
            F<UIElement>("EmptyState").Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            F<UIElement>("ListState").Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            F<Rectangle>("DropDash").Visibility = any ? Visibility.Collapsed : Visibility.Visible;

            int files = picks.Sum(p => p.Count);
            long size = picks.Sum(p => Math.Max(0, p.Size));
            bool counting = picks.Any(p => p.Size < 0);
            F<TextBlock>("SummaryText").Text = picks.Count + (picks.Count > 1 ? " éléments" : " élément") + "  ·  "
                + files + (files > 1 ? " fichiers" : " fichier") + "  ·  " + (counting ? "calcul…" : Fmt.Size(size));
            // Une seule archive (.zip, .rar, .7z…) : inutile de la remettre dans un ZIP, elle part telle quelle.
            // On ne le fait qu'une fois par fichier, pour que l'utilisateur puisse décocher.
            var rawBox = F<CheckBox>("RawToggle");
            string single = OneFile ? picks[0].Path : null;
            if (single != null && IsArchive(single))
            {
                if (!string.Equals(autoRawFor, single, StringComparison.OrdinalIgnoreCase))
                {
                    autoRawFor = single;
                    rawBox.IsChecked = true;
                }
            }
            else
            {
                if (autoRawFor != null || !any) rawBox.IsChecked = false;
                autoRawFor = null;
            }
            UpdateHints();
        }

        string autoRawFor;

        static readonly HashSet<string> ArchiveExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { ".zip", ".rar", ".7z", ".gz", ".tgz", ".tar", ".xz", ".bz2", ".zst", ".cab", ".iso" };

        static bool IsArchive(string path) { return ArchiveExt.Contains(Path.GetExtension(path)); }

        UIElement ItemRow(Pick p)
        {
            string glyph; Color col;
            Kind(p, out glyph, out col);

            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var ico = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromArgb(0x26, col.R, col.G, col.B)), Margin = new Thickness(0, 0, 13, 0) };
            ico.Child = new TextBlock { Text = glyph, FontFamily = (FontFamily)FindResource("Glyph"), FontSize = 16, Foreground = new SolidColorBrush(col), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(ico);

            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            txt.Children.Add(new TextBlock { Text = Path.GetFileName(p.Path.TrimEnd('\\')), Foreground = (Brush)FindResource("Text"), FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            string sub = p.IsDir
                ? "Dossier  ·  " + (p.Size < 0 ? "calcul de la taille…" : p.Count + (p.Count > 1 ? " fichiers" : " fichier") + "  ·  " + Fmt.Size(p.Size))
                : Fmt.Size(p.Size) + "  ·  " + Path.GetDirectoryName(p.Path);
            txt.Children.Add(new TextBlock { Text = sub, Foreground = (Brush)FindResource("FaintText"), FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) });
            Grid.SetColumn(txt, 1);
            g.Children.Add(txt);

            var rm = new Button { Content = "", Style = (Style)FindResource("IconBtn"), Tag = "danger", ToolTip = "Retirer", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            rm.Click += (s, e) => { if (!working) { picks.Remove(p); RefreshItems(); } };
            Grid.SetColumn(rm, 2);
            g.Children.Add(rm);

            var row = new Border { Child = g, Padding = new Thickness(10, 8, 8, 8), CornerRadius = new CornerRadius(12), Background = Brushes.Transparent, Margin = new Thickness(0, 0, 4, 2), ToolTip = p.Path };
            row.MouseEnter += (s, e) => row.Background = new SolidColorBrush(Color.FromArgb(0x10, 255, 255, 255));
            row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
            return row;
        }

        static void Kind(Pick p, out string glyph, out Color col)
        {
            if (p.IsDir) { glyph = ""; col = Color.FromRgb(0xFB, 0xBF, 0x24); return; }
            var ext = Path.GetExtension(p.Path).ToLowerInvariant();
            if (new[] { ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".heic", ".avif", ".tif", ".tiff" }.Contains(ext)) { glyph = ""; col = Color.FromRgb(0xF4, 0x72, 0xB6); }
            else if (new[] { ".mp4", ".mkv", ".avi", ".mov", ".webm", ".wmv", ".m4v" }.Contains(ext)) { glyph = ""; col = Color.FromRgb(0xA7, 0x8B, 0xFA); }
            else if (new[] { ".mp3", ".wav", ".flac", ".ogg", ".m4a", ".aac", ".opus", ".wma" }.Contains(ext)) { glyph = ""; col = Color.FromRgb(0x60, 0xA5, 0xFA); }
            else if (new[] { ".zip", ".7z", ".rar", ".gz", ".tar", ".xz", ".bz2" }.Contains(ext)) { glyph = ""; col = Color.FromRgb(0xF5, 0x9E, 0x0B); }
            else if (new[] { ".exe", ".msi", ".bat", ".cmd", ".ps1" }.Contains(ext)) { glyph = ""; col = Color.FromRgb(0x34, 0xD3, 0x99); }
            else { glyph = ""; col = Color.FromRgb(0x9A, 0xA0, 0xB4); }
        }

        // =============================================================== travail

        public void StartForTest() { Go(); }

        void Go()
        {
            if (working || picks.Count == 0) return;
            if (picks.Any(p => p.IsDir ? !Directory.Exists(p.Path) : !File.Exists(p.Path)))
            {
                picks.RemoveAll(p => p.IsDir ? !Directory.Exists(p.Path) : !File.Exists(p.Path));
                RefreshItems();
                Toast("Des éléments ont disparu, je les ai retirés", "");
                if (picks.Count == 0) return;
            }

            var job = new Job
            {
                Paths = picks.Select(p => p.Path).ToList(),
                Raw = RawMode,
                Upload = On("UploadToggle"),
                Keep = !On("UploadToggle") || On("KeepToggle"),
                Level = st.Level == "Fast" ? Level.Fast : st.Level == "Store" ? Level.Store : Level.Max,
                Password = F<PasswordBox>("Password").Password,
                Name = Clean(string.IsNullOrWhiteSpace(F<TextBox>("ArchiveName").Text) ? AutoName() : F<TextBox>("ArchiveName").Text),
                Service = Uploader.Get(st.Service),
                Expiry = st.Expiry,
                Fallback = st.Fallback,
                OutputDir = st.OutputDir,
            };
            if (job.Raw) job.Password = "";

            working = true; cancel = false; phase = 0; cur = 0; tot = 0; curFile = ""; phaseLabel = "Préparation…";
            upHandle = new UploadHandle();
            samples.Clear(); lastPhase = -1;
            ShowState("work");
            TaskbarItemInfo.ProgressState = TaskbarItemProgressState.Normal;
            tick.Start();
            UpdateProgress();

            var t = new Thread(() => Run(job)) { IsBackground = true, Name = "Colis" };
            t.Start();
        }

        class Job
        {
            public List<string> Paths; public bool Raw, Upload, Keep, Fallback;
            public Level Level; public string Password, Name, Expiry, OutputDir; public Service Service;
        }

        void Run(Job job)
        {
            string archive = null, partial = null, tempDir = null;
            try
            {
                string toSend;
                long origSize;
                if (job.Raw)
                {
                    toSend = job.Paths[0];
                    origSize = new FileInfo(toSend).Length;
                }
                else
                {
                    var items = ZipWriter.Collect(job.Paths, () => cancel);
                    origSize = items.Sum(i => i.Length);
                    string dir;
                    if (job.Keep) dir = job.OutputDir;
                    else
                    {
                        tempDir = Path.Combine(Path.GetTempPath(), "Colis", Guid.NewGuid().ToString("N").Substring(0, 8));
                        dir = tempDir;
                    }
                    Directory.CreateDirectory(dir);
                    archive = UniquePath(Path.Combine(dir, job.Name + ".zip"));
                    partial = archive + ".partiel";

                    Interlocked.Exchange(ref tot, origSize);
                    Interlocked.Exchange(ref cur, 0);
                    phaseLabel = "Compression";
                    phase = 1;
                    var names = new Dictionary<long, string>();
                    long acc = 0;
                    var bounds = new List<KeyValuePair<long, string>>();
                    foreach (var it in items) { acc += it.Length; bounds.Add(new KeyValuePair<long, string>(acc, it.Name)); }
                    int bi = 0;
                    var skipped = new List<string>();
                    skipNote = null;
                    ZipWriter.Create(partial, items, job.Password, job.Level, done =>
                    {
                        Interlocked.Exchange(ref cur, done);
                        while (bi < bounds.Count - 1 && bounds[bi].Key < done) bi++;
                        if (bounds.Count > 0) curFile = bounds[bi].Value;
                    }, () => cancel, skipped);
                    if (skipped.Count > 0)
                        skipNote = skipped.Count + " fichier" + (skipped.Count > 1 ? "s" : "") + " ignoré" + (skipped.Count > 1 ? "s" : "")
                            + " (ouvert" + (skipped.Count > 1 ? "s" : "") + " par un autre programme ou protégé" + (skipped.Count > 1 ? "s" : "") + ") : "
                            + string.Join(", ", skipped.Take(3).Select(Path.GetFileName)) + (skipped.Count > 3 ? "…" : "");
                    File.Move(partial, archive);
                    partial = null;
                    toSend = archive;
                }

                if (!job.Upload)
                {
                    Finish(job, null, null, archive, origSize, null);
                    return;
                }

                // --- envoi (avec bascule éventuelle) ---
                var order = new List<Service> { job.Service };
                // jamais de bascule d'un service éphémère vers un lien permanent (Catbox) sans que tu l'aies choisi
                if (job.Fallback) order.AddRange(Uploader.Services.Where(s => s != job.Service && (job.Service.Permanent || !s.Permanent)));
                long size = new FileInfo(toSend).Length;
                var errors = new List<string>();
                foreach (var svc in order)
                {
                    if (svc.MaxBytes > 0 && size > svc.MaxBytes)
                    {
                        errors.Add(svc.Name + " : fichier trop lourd (" + Fmt.Size(svc.MaxBytes) + " max)");
                        continue;
                    }
                    if (cancel) throw new OperationCanceledException();
                    phaseLabel = "Envoi vers " + svc.Name;
                    curFile = Path.GetFileName(toSend);
                    Interlocked.Exchange(ref tot, size);
                    Interlocked.Exchange(ref cur, 0);
                    phase = 2;
                    try
                    {
                        var url = Uploader.Upload(svc, toSend, job.Expiry, (sent, all) => Interlocked.Exchange(ref cur, sent), upHandle);
                        string keepPath = job.Raw ? toSend : (job.Keep ? archive : null);
                        Finish(job, svc, url, keepPath, size, errors.Count > 0 ? string.Join("\n", errors) : null);
                        if (!job.Keep && archive != null) TryDelete(archive);
                        return;
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex)
                    {
                        errors.Add(svc.Name + " : " + ex.Message);
                        if (cancel) throw new OperationCanceledException();
                    }
                }

                // tous les services ont échoué : on garde l'archive à l'abri
                string saved = null;
                if (archive != null && !job.Keep)
                {
                    try
                    {
                        Directory.CreateDirectory(job.OutputDir);
                        saved = UniquePath(Path.Combine(job.OutputDir, Path.GetFileName(archive)));
                        File.Move(archive, saved);
                    }
                    catch { saved = archive; }
                }
                else saved = archive;
                Fail("L'envoi a échoué", string.Join("\n", errors), saved);
            }
            catch (OperationCanceledException)
            {
                TryDelete(partial);
                if (archive != null && !job.Keep) TryDelete(archive);
                Dispatcher.BeginInvoke(new Action(() => { EndWork(); ShowState("ready"); Toast("Annulé", ""); }));
            }
            catch (Exception ex)
            {
                TryDelete(partial);
                Fail(phase == 1 ? "La compression a échoué" : "Quelque chose a coincé", ex.Message, null);
            }
            finally
            {
                if (tempDir != null) try { if (Directory.Exists(tempDir) && !Directory.EnumerateFileSystemEntries(tempDir).Any()) Directory.Delete(tempDir); } catch { }
            }
        }

        void Finish(Job job, Service svc, string url, string localPath, long size, string warnings)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                EndWork();
                var entry = new Sent
                {
                    When = Fmt.Iso(DateTime.Now),
                    FileName = job.Raw ? Path.GetFileName(job.Paths[0]) : Path.GetFileName(localPath ?? (job.Name + ".zip")),
                    Size = size,
                    Service = svc != null ? svc.Id : null,
                    Url = url,
                    Expires = svc != null && svc.Expiries != null ? Fmt.Iso(DateTime.Now + Fmt.ParseExpiry(job.Expiry)) : null,
                    LocalPath = localPath,
                    Encrypted = !string.IsNullOrEmpty(job.Password),
                };
                hist.Insert(0, entry);
                if (hist.Count > 300) hist.RemoveRange(300, hist.Count - 300);
                if (!demo) Store.Save(hist);
                RefreshHistory();

                lastFailed = false;
                doneUrl = url; donePath = localPath;
                ShowState("done");
                SetDoneLook(false);
                if (url != null)
                {
                    bool copied = SetClipboard(url);
                    F<TextBlock>("DoneTitle").Text = (copied ? "Lien prêt et copié" : "Lien prêt") + "  ·  " + svc.Name + "  ·  " + Fmt.Size(size)
                        + (entry.Expires != null ? "  ·  expire dans " + Fmt.Left(entry.ExpiresDate.Value - DateTime.Now) : "");
                    F<TextBox>("LinkText").Text = url;
                    if (warnings != null) Toast("Envoyé via " + svc.Name + " (le service choisi a échoué)", "");
                    else Flash();
                }
                else
                {
                    F<TextBlock>("DoneTitle").Text = "Archive prête  ·  " + Fmt.Size(size);
                    F<TextBox>("LinkText").Text = localPath;
                    Flash();
                }
                F<UIElement>("BtnCopy").Visibility = url != null ? Visibility.Visible : Visibility.Collapsed;
                F<UIElement>("BtnOpen").Visibility = url != null ? Visibility.Visible : Visibility.Collapsed;
                F<UIElement>("BtnFolder").Visibility = localPath != null && File.Exists(localPath) ? Visibility.Visible : Visibility.Collapsed;
                if (skipNote != null)
                {
                    F<TextBlock>("DoneTitle").Text += "  ·  incomplet";
                    MessageBox.Show(Shell.Current, "Le colis est prêt, mais " + skipNote + "\n\nFerme le programme qui les utilise puis refais le colis si tu en as besoin.",
                        "Colis", MessageBoxButton.OK, MessageBoxImage.Information);
                    skipNote = null;
                }
            }));
        }

        volatile string skipNote;   // fichiers sautés pendant la compression (montré à la fin)

        void Fail(string title, string message, string savedArchive)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                EndWork();
                TaskbarItemInfo.ProgressState = TaskbarItemProgressState.Error;
                TaskbarItemInfo.ProgressValue = 1;
                lastFailed = true;
                doneUrl = null; donePath = savedArchive;
                ShowState("done");
                SetDoneLook(true);
                F<TextBlock>("DoneTitle").Text = title + (savedArchive != null ? "  ·  l'archive est gardée sur le PC" : "");
                F<TextBox>("LinkText").Text = message.Replace("\n", "   |   ");
                F<TextBox>("LinkText").ToolTip = message;
                F<UIElement>("BtnCopy").Visibility = Visibility.Visible;
                F<UIElement>("BtnOpen").Visibility = Visibility.Collapsed;
                F<UIElement>("BtnFolder").Visibility = savedArchive != null && File.Exists(savedArchive) ? Visibility.Visible : Visibility.Collapsed;
            }));
        }

        void SetDoneLook(bool error)
        {
            var panel = F<Border>("DonePanel");
            panel.Background = new SolidColorBrush(error ? Color.FromArgb(0x1A, 0xEF, 0x44, 0x44) : Color.FromArgb(0x14, 0x10, 0xB9, 0x81));
            panel.BorderBrush = new SolidColorBrush(error ? Color.FromArgb(0x66, 0xEF, 0x44, 0x44) : Color.FromArgb(0x55, 0x10, 0xB9, 0x81));
            F<Ellipse>("DoneDot").Fill = error ? new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44)) : (Brush)FindResource("Accent");
            F<TextBlock>("DoneGlyph").Text = error ? "" : "";
            F<TextBox>("LinkText").Foreground = error ? new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5)) : (Brush)FindResource("AccentLight");
            F<TextBox>("LinkText").ToolTip = null;
            F<Button>("BtnCopy").Content = BtnContent(error ? "" : "", error ? "Réessayer" : "Copier");
        }

        UIElement BtnContent(string glyph, string text)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = glyph, FontFamily = (FontFamily)FindResource("Glyph"), FontSize = 13, Margin = new Thickness(0, 1, 7, 0) });
            sp.Children.Add(new TextBlock { Text = text });
            return sp;
        }

        void EndWork()
        {
            working = false;
            tick.Stop();
            TaskbarItemInfo.ProgressState = TaskbarItemProgressState.None;
        }

        public void CancelWork()
        {
            if (!working) return;
            cancel = true;
            if (upHandle != null) upHandle.Cancel();
            F<TextBlock>("StageText").Text = "Annulation…";
        }

        void UpdateProgress()
        {
            int ph = phase;
            long c = Interlocked.Read(ref cur), t = Interlocked.Read(ref tot);
            double frac = t > 0 ? Math.Min(1, (double)c / t) : 0;
            if (ph != lastPhase) { samples.Clear(); lastPhase = ph; }
            var now = DateTime.Now;
            samples.Enqueue(new KeyValuePair<DateTime, long>(now, c));
            while (samples.Count > 2 && (now - samples.Peek().Key).TotalSeconds > 4) samples.Dequeue();
            double speed = 0;
            var first = samples.Peek();
            double dt = (now - first.Key).TotalSeconds;
            if (dt > 0.4) speed = (c - first.Value) / dt;

            if (!cancel)
            {
                F<TextBlock>("StageText").Text = ph == 0 ? "Préparation…" : phaseLabel;
                F<TextBlock>("PercentText").Text = ph == 0 ? "" : ((int)(frac * 100)) + " %";
            }
            string detail = ph == 0 ? "Inventaire des fichiers…" : Fmt.Size(c) + " / " + Fmt.Size(t);
            if (ph > 0 && speed > 0)
            {
                detail += "  ·  " + Fmt.Speed(speed);
                if (t > c) detail += "  ·  reste " + Fmt.Duration(TimeSpan.FromSeconds((t - c) / speed));
            }
            if (ph > 0 && !string.IsNullOrEmpty(curFile)) detail += "  ·  " + curFile;
            F<TextBlock>("DetailText").Text = detail;

            var fill = F<Border>("ProgressFill");
            double w = ((FrameworkElement)fill.Parent).ActualWidth;
            fill.Width = Math.Max(ph == 0 ? 0 : 6, w * frac);

            // barre des tâches : compression puis envoi sur une seule jauge
            bool up = On("UploadToggle") && !RawMode;
            double overall = ph == 0 ? 0 : !up ? frac : ph == 1 ? frac * 0.5 : 0.5 + frac * 0.5;
            if (RawMode) overall = frac;
            TaskbarItemInfo.ProgressValue = overall;
        }

        void ShowState(string state)
        {
            F<UIElement>("ReadyPanel").Visibility = state == "ready" ? Visibility.Visible : Visibility.Collapsed;
            F<UIElement>("WorkPanel").Visibility = state == "work" ? Visibility.Visible : Visibility.Collapsed;
            F<UIElement>("DonePanel").Visibility = state == "done" ? Visibility.Visible : Visibility.Collapsed;
            bool lockUi = state == "work";
            foreach (var n in new[] { "BtnAddFiles", "BtnAddFiles2", "BtnAddFolder", "BtnAddFolder2", "BtnClear", "ArchiveName", "Password" })
                F<UIElement>(n).IsEnabled = !lockUi;
            if (!lockUi) UpdateHints();
            if (state == "ready") { lastFailed = false; TaskbarItemInfo.ProgressState = TaskbarItemProgressState.None; }
        }

        static string UniquePath(string path)
        {
            if (!File.Exists(path) && !File.Exists(path + ".partiel")) return path;
            string dir = Path.GetDirectoryName(path), n = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
            for (int i = 2; ; i++)
            {
                var p = Path.Combine(dir, n + " (" + i + ")" + ext);
                if (!File.Exists(p) && !File.Exists(p + ".partiel")) return p;
            }
        }

        static void TryDelete(string p)
        {
            if (p == null) return;
            try { if (File.Exists(p)) File.Delete(p); } catch { }
        }

        // =============================================================== historique

        public void RefreshHistory()
        {
            var host = F<StackPanel>("HistHost");
            host.Children.Clear();
            foreach (var h in hist) host.Children.Add(HistCard(h));
            F<UIElement>("HistEmpty").Visibility = hist.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            F<UIElement>("BtnClearHist").Visibility = hist.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            int alive = hist.Count(h => h.Url != null && !(h.ExpiresDate.HasValue && h.ExpiresDate.Value < DateTime.Now));
            F<TextBlock>("HistCount").Text = hist.Count == 0 ? "" : alive + (alive > 1 ? " liens actifs" : " lien actif") + "  ·  " + hist.Count + " au total";
        }

        UIElement HistCard(Sent h)
        {
            bool expired = h.ExpiresDate.HasValue && h.ExpiresDate.Value < DateTime.Now;
            var svc = h.Service != null ? Uploader.Get(h.Service) : null;

            var sp = new StackPanel();
            var top = new DockPanel();
            var size = new TextBlock { Text = Fmt.Size(h.Size), Foreground = (Brush)FindResource("FaintText"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            DockPanel.SetDock(size, Dock.Right);
            top.Children.Add(size);
            var nameRow = new StackPanel { Orientation = Orientation.Horizontal };
            if (h.Encrypted) nameRow.Children.Add(new TextBlock { Text = "", FontFamily = (FontFamily)FindResource("Glyph"), FontSize = 11, Foreground = (Brush)FindResource("AccentLight"), Margin = new Thickness(0, 2, 6, 0), ToolTip = "Protégé par mot de passe" });
            nameRow.Children.Add(new TextBlock { Text = h.FileName, Foreground = (Brush)FindResource("Text"), FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 210 });
            top.Children.Add(nameRow);
            sp.Children.Add(top);

            // ligne 2 : service + date
            var meta = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            var badge = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 1, 7, 2), Background = svc != null ? (Brush)FindResource("AccentSoft") : new SolidColorBrush(Color.FromArgb(0x22, 255, 255, 255)) };
            badge.Child = new TextBlock { Text = svc != null ? svc.Name : "Sur le PC", Foreground = Brushes.White, FontSize = 11 };
            meta.Children.Add(badge);
            meta.Children.Add(new TextBlock { Text = Fmt.Ago(h.WhenDate), Foreground = (Brush)FindResource("FaintText"), FontSize = 11.5, Margin = new Thickness(8, 1, 0, 0) });
            sp.Children.Add(meta);

            // ligne 3 : état du lien
            string status; Color dot;
            if (svc == null) { status = "Archive enregistrée"; dot = Color.FromRgb(0x9A, 0xA0, 0xB4); }
            else if (expired) { status = "Lien expiré"; dot = Color.FromRgb(0xEF, 0x44, 0x44); }
            else if (h.ExpiresDate.HasValue)
            {
                var left = h.ExpiresDate.Value - DateTime.Now;
                status = "Expire dans " + Fmt.Left(left);
                dot = left.TotalHours < 6 ? Color.FromRgb(0xF5, 0x9E, 0x0B) : Color.FromRgb(0x10, 0xB9, 0x81);
            }
            else if (svc.Permanent) { status = "Lien permanent"; dot = Color.FromRgb(0x10, 0xB9, 0x81); }
            else { status = "Actif tant qu'il est téléchargé"; dot = Color.FromRgb(0x10, 0xB9, 0x81); }

            var bottom = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Opacity = 0.0 };
            DockPanel.SetDock(actions, Dock.Right);
            if (h.Url != null && !expired)
            {
                actions.Children.Add(SmallBtn("", "Copier le lien", () => CopyLink(h.Url)));
                actions.Children.Add(SmallBtn("", "Ouvrir dans le navigateur", () => OpenUrl(h.Url)));
            }
            if (h.LocalPath != null && File.Exists(h.LocalPath))
                actions.Children.Add(SmallBtn("", "Montrer le fichier", () => ShowInExplorer(h.LocalPath)));
            var del = SmallBtn("", "Retirer de l'historique", () => { hist.Remove(h); if (!demo) Store.Save(hist); RefreshHistory(); });
            del.Tag = "danger";
            actions.Children.Add(del);
            bottom.Children.Add(actions);
            var stRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            stRow.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = new SolidColorBrush(dot), Margin = new Thickness(1, 1, 7, 0) });
            stRow.Children.Add(new TextBlock { Text = status, Foreground = (Brush)FindResource("SubText"), FontSize = 11.5 });
            bottom.Children.Add(stRow);
            sp.Children.Add(bottom);

            var card = new Border
            {
                Child = sp, Padding = new Thickness(14, 12, 10, 8), CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 0, 8),
                Background = new SolidColorBrush(Color.FromArgb(0x0D, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x12, 255, 255, 255)), BorderThickness = new Thickness(1),
                Opacity = expired ? 0.55 : 1,
                Cursor = h.Url != null && !expired ? Cursors.Hand : Cursors.Arrow,
                ToolTip = h.Url != null ? (expired ? h.Url + "\n(expiré)" : h.Url + "\nClic pour copier") : h.LocalPath,
            };
            card.MouseEnter += (s, e) => { card.Background = new SolidColorBrush(Color.FromArgb(0x17, 255, 255, 255)); actions.Opacity = 1; };
            card.MouseLeave += (s, e) => { card.Background = new SolidColorBrush(Color.FromArgb(0x0D, 255, 255, 255)); actions.Opacity = 0; };
            card.MouseLeftButtonUp += (s, e) =>
            {
                if (e.OriginalSource is DependencyObject && FindParent<Button>((DependencyObject)e.OriginalSource) != null) return;
                if (h.Url != null && !expired) CopyLink(h.Url);
            };
            return card;
        }

        static T FindParent<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null && !(d is T)) d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            return d as T;
        }

        Button SmallBtn(string glyph, string tip, Action a)
        {
            var b = new Button { Content = glyph, Style = (Style)FindResource("IconBtn"), ToolTip = tip, Width = 26, Height = 26, FontSize = 12 };
            b.Click += (s, e) => { a(); e.Handled = true; };
            return b;
        }

        void ClearHistory()
        {
            if (hist.Count == 0) return;
            var r = MessageBox.Show(Shell.Current, "Effacer tout l'historique des envois ?\n\nLes fichiers déjà envoyés restent en ligne ; seuls les liens notés ici sont oubliés.",
                "Colis", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
            hist.Clear();
            if (!demo) Store.Save(hist);
            RefreshHistory();
        }

        // =============================================================== utilitaires

        void CopyLink(string url)
        {
            if (url == null) return;
            Toast(SetClipboard(url) ? "Lien copié" : "Impossible d'accéder au presse-papiers", "");
        }

        static bool SetClipboard(string text)
        {
            for (int i = 0; i < 6; i++)
            {
                try { Clipboard.SetDataObject(text, true); return true; }
                catch { Thread.Sleep(60); }
            }
            return false;
        }

        static void OpenUrl(string url)
        {
            if (url == null) return;
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        static void ShowInExplorer(string path)
        {
            if (path == null) return;
            try
            {
                if (File.Exists(path)) Process.Start("explorer.exe", "/select,\"" + path + "\"");
                else if (Directory.Exists(Path.GetDirectoryName(path))) Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(path) + "\"");
            }
            catch { }
        }

        static void Toast(string text, string glyph) { Shell.Current.Toast(text, glyph); }

        void Flash()
        {
            var p = F<Border>("DonePanel");
            p.Opacity = 0;
            p.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
        }

        // --- menu « Envoyer vers » ---
        static string SendToPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "Colis.lnk"); } }

        void RefreshSendTo()
        {
            bool has = OursInSendTo();
            F<TextBlock>("SendToText").Text = has ? "Clic droit · retirer" : "Clic droit";
            F<Button>("BtnSendTo").ToolTip = has ? "Colis est dans le menu clic droit › Envoyer vers de l'explorateur. Clique pour l'en retirer."
                                                 : "Ajoute Colis au menu clic droit › Envoyer vers de l'explorateur.";
            F<TextBlock>("SendToGlyph").Text = has ? "" : "";
        }

        /// <summary>Le raccourci existe et pointe bien sur MyDashboard (un ancien Colis.exe sera remplacé).</summary>
        static bool OursInSendTo()
        {
            if (!File.Exists(SendToPath)) return false;
            try
            {
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                string target = sh.CreateShortcut(SendToPath).TargetPath;
                return string.Equals(Path.GetFullPath(target), Path.GetFullPath(System.Reflection.Assembly.GetExecutingAssembly().Location), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        void ToggleSendTo()
        {
            try
            {
                if (OursInSendTo())
                {
                    File.Delete(SendToPath);
                    Toast("Retiré du menu Envoyer vers", "");
                }
                else
                {
                    var exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                    var t = Type.GetTypeFromProgID("WScript.Shell");
                    dynamic sh = Activator.CreateInstance(t);
                    dynamic lnk = sh.CreateShortcut(SendToPath);
                    lnk.TargetPath = exe;
                    lnk.Arguments = "--open colis";
                    lnk.IconLocation = exe + ",0";
                    lnk.Description = "Compresser et partager avec Colis (MyDashboard)";
                    lnk.Save();
                    Toast("Clic droit › Envoyer vers › Colis", "");
                }
            }
            catch (Exception ex) { Toast("Impossible : " + ex.Message, ""); }
            RefreshSendTo();
        }
    }
}
