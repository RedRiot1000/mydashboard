using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyDashboard.ColisApp
{
    /// <summary>Le mode « Vidéo » de Colis : réduire une vidéo pour qu'elle passe sur Discord (10 Mo…), la couper, la partager.</summary>
    public class VideoView : Grid
    {
        static readonly long[] Targets = { 10, 50, 500 };
        static readonly string[] TargetNames = { "10 Mo", "50 Mo", "500 Mo" };
        static readonly string[] TargetHints = { "Discord sans Nitro", "Nitro Basic", "Nitro" };

        readonly bool demo;
        readonly Action<string> sendWithColis;
        VideoInfo info;
        string result;
        volatile bool cancel;
        bool working;

        readonly Border dropCard;
        readonly StackPanel emptyState, fileState;
        readonly TextBlock fileName, fileMeta;
        readonly List<RadioButton> targetRadios = new List<RadioButton>();
        readonly TextBox customBox, startBox, endBox;
        readonly CheckBox audioToggle;
        readonly TextBlock planText, planWarn;
        readonly Border settingsCard;
        readonly DockPanel readyPanel;
        readonly Border workPanel, donePanel, toolPanel;
        readonly Button goBtn;
        readonly TextBlock goHint, stageText, percentText, doneTitle, doneSub, toolText;
        readonly Border fill;
        readonly Grid fillHost;
        readonly Button toolBtn;

        public bool Busy { get { return working; } }
        public void Cancel() { cancel = true; }

        public VideoView(bool demo, Action<string> sendWithColis)
        {
            this.demo = demo; this.sendWithColis = sendWithColis;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // ---------- 1. la vidéo ----------
            emptyState = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 26, 0, 26) };
            var circle = new Grid { Width = 70, Height = 70, HorizontalAlignment = HorizontalAlignment.Center };
            var el = new System.Windows.Shapes.Ellipse(); el.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "AccentSoft");
            circle.Children.Add(el);
            var ic = Ui.Icon("\uE714", 28, "AccentLight"); ic.HorizontalAlignment = HorizontalAlignment.Center; ic.VerticalAlignment = VerticalAlignment.Center;
            circle.Children.Add(ic);
            emptyState.Children.Add(circle);
            emptyState.Children.Add(Ui.Text("Glisse une vidéo ici", 18, FontWeights.SemiBold, "Text", new Thickness(0, 14, 0, 4), TextAlignment.Center));
            emptyState.Children.Add(Ui.Text("Elle sera réduite pour passer sur Discord, sans toucher à l'originale.", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 0, 0, 14), TextAlignment.Center));
            var pick = Ui.Button("Ghost", Ui.IconLabel("\uE8E5", "Choisir une vidéo…"), PickFile);
            pick.HorizontalAlignment = HorizontalAlignment.Center;
            emptyState.Children.Add(pick);

            fileState = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(18, 16, 18, 16) };
            var fl = new DockPanel();
            var change = Ui.Button("Ghost", Ui.IconLabel("\uE8E5", "Autre vidéo…"), PickFile);
            change.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(change, Dock.Right);
            fl.Children.Add(change);
            var vt = Ui.GlyphTile("\uE714", 40, 17, 12, null); vt.Margin = new Thickness(0, 0, 14, 0); vt.Effect = null;
            fl.Children.Add(vt);
            var ft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            fileName = Ui.Text("", 15, FontWeights.SemiBold, "Text", new Thickness(0)); fileName.TextTrimming = TextTrimming.CharacterEllipsis;
            fileMeta = Ui.Text("", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0));
            ft.Children.Add(fileName); ft.Children.Add(fileMeta);
            fl.Children.Add(ft);
            fileState.Children.Add(fl);

            var dropInner = new Grid();
            dropInner.Children.Add(emptyState);
            dropInner.Children.Add(fileState);
            dropCard = new Border { Child = dropInner, CornerRadius = new CornerRadius(18), Background = new SolidColorBrush(Color.FromArgb(0x08, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x2E, 255, 255, 255)), BorderThickness = new Thickness(1.5) };
            Children.Add(dropCard);

            // ---------- 2. réglages ----------
            var set = new StackPanel();
            set.Children.Add(Label("TAILLE VISÉE"));
            var tr = new WrapPanel();
            for (int i = 0; i < Targets.Length; i++)
            {
                var rb = new RadioButton { GroupName = "vtarget", Margin = new Thickness(0, 0, 8, 8), IsChecked = i == 0, Tag = Targets[i] };
                rb.SetResourceReference(StyleProperty, "Seg");
                var c = new StackPanel { Orientation = Orientation.Horizontal };
                c.Children.Add(new TextBlock { Text = TargetNames[i], FontWeight = FontWeights.SemiBold });
                c.Children.Add(new TextBlock { Text = "  " + TargetHints[i], Opacity = 0.65 });
                rb.Content = c;
                rb.Checked += (s, e) => Replan();
                targetRadios.Add(rb);
                tr.Children.Add(rb);
            }
            var other = new RadioButton { GroupName = "vtarget", Margin = new Thickness(0, 0, 8, 8), Content = "Autre", Tag = -1L };
            other.SetResourceReference(StyleProperty, "Seg");
            other.Checked += (s, e) => { customBox.IsEnabled = true; customBox.Focus(); Replan(); };
            other.Unchecked += (s, e) => customBox.IsEnabled = false;
            targetRadios.Add(other);
            tr.Children.Add(other);
            customBox = Field("25", 64);
            customBox.IsEnabled = false;
            customBox.TextChanged += (s, e) => Replan();
            var cu = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 0, 8) };
            cu.Children.Add(customBox);
            var mo = Ui.Text("Mo", 12.5, FontWeights.Normal, "SubText", new Thickness(7, 0, 0, 0)); mo.VerticalAlignment = VerticalAlignment.Center;
            cu.Children.Add(mo);
            tr.Children.Add(cu);
            set.Children.Add(tr);

            set.Children.Add(Label("DÉCOUPER (laisse vide pour tout garder)"));
            var cut = new StackPanel { Orientation = Orientation.Horizontal };
            cut.Children.Add(Small("Début"));
            startBox = Field("0:00", 80); startBox.TextChanged += (s, e) => Replan();
            cut.Children.Add(startBox);
            cut.Children.Add(Small("Fin", 18));
            endBox = Field("", 80); endBox.TextChanged += (s, e) => Replan();
            cut.Children.Add(endBox);
            var ex = Ui.Text("ex. 1:05 ou 65", 11.5, FontWeights.Normal, "FaintText", new Thickness(12, 0, 0, 0)); ex.VerticalAlignment = VerticalAlignment.Center;
            cut.Children.Add(ex);
            set.Children.Add(cut);

            audioToggle = Ui.Toggle("Garder le son", true, on => Replan());
            audioToggle.Margin = new Thickness(0, 16, 0, 0);
            set.Children.Add(audioToggle);

            var planRow = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 16, 0, 0), Background = new SolidColorBrush(Color.FromArgb(0x0C, 255, 255, 255)) };
            var pr = new StackPanel();
            planText = Ui.Text("", 12.5, FontWeights.Normal, "SubText", new Thickness(0)); planText.TextWrapping = TextWrapping.Wrap;
            planWarn = Ui.Text("", 12.5, FontWeights.SemiBold, "Text", new Thickness(0, 4, 0, 0)); planWarn.TextWrapping = TextWrapping.Wrap;
            planWarn.Foreground = new SolidColorBrush(Modules.C("#FCD34D"));
            pr.Children.Add(planText); pr.Children.Add(planWarn);
            planRow.Child = pr;
            set.Children.Add(planRow);

            settingsCard = new Border { Child = new ScrollViewer { Content = set, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, Margin = new Thickness(0, 16, 0, 0) };
            settingsCard.SetResourceReference(StyleProperty, "CardBox");
            SetRow(settingsCard, 1);
            Children.Add(settingsCard);

            // ---------- 3. action ----------
            var act = new Grid { Margin = new Thickness(0, 16, 0, 0), MinHeight = 64 };
            SetRow(act, 2);
            Children.Add(act);

            readyPanel = new DockPanel();
            var gl = new StackPanel { Orientation = Orientation.Horizontal };
            var gg = Ui.Icon("\uE714", 15); gg.Foreground = Brushes.White; gg.Margin = new Thickness(0, 1, 10, 0); gg.VerticalAlignment = VerticalAlignment.Center;
            gl.Children.Add(gg);
            gl.Children.Add(new TextBlock { Text = "Compresser la vidéo", FontSize = 14.5 });
            goBtn = Ui.Button("Primary", gl, Go);
            goBtn.MinWidth = 250; goBtn.Padding = new Thickness(22, 15, 22, 15);
            DockPanel.SetDock(goBtn, Dock.Right);
            readyPanel.Children.Add(goBtn);
            goHint = Ui.Text("", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 0, 16, 0)); goHint.TextWrapping = TextWrapping.Wrap; goHint.VerticalAlignment = VerticalAlignment.Center;
            readyPanel.Children.Add(goHint);
            act.Children.Add(readyPanel);

            // travail en cours
            var wp = new DockPanel();
            var cancelBtn = Ui.Button("Ghost", "Annuler", () => cancel = true);
            cancelBtn.VerticalAlignment = VerticalAlignment.Center; cancelBtn.Margin = new Thickness(18, 0, 0, 0);
            DockPanel.SetDock(cancelBtn, Dock.Right);
            wp.Children.Add(cancelBtn);
            var ws = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var wl = new DockPanel();
            percentText = Ui.Text("", 13.5, FontWeights.SemiBold, "Text", new Thickness(0)); DockPanel.SetDock(percentText, Dock.Right);
            wl.Children.Add(percentText);
            stageText = Ui.Text("", 13.5, FontWeights.SemiBold, "Text", new Thickness(0));
            wl.Children.Add(stageText);
            ws.Children.Add(wl);
            fillHost = new Grid { Height = 6, Margin = new Thickness(0, 9, 0, 0) };
            fillHost.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)) });
            fill = new Border { CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            fill.SetResourceReference(Border.BackgroundProperty, "Accent");
            fillHost.Children.Add(fill);
            ws.Children.Add(fillHost);
            wp.Children.Add(ws);
            workPanel = new Border { Child = wp, Padding = new Thickness(18, 13, 18, 13), Visibility = Visibility.Collapsed };
            workPanel.SetResourceReference(StyleProperty, "CardBox");
            act.Children.Add(workPanel);

            // terminé
            var dp = new DockPanel();
            var db = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(db, Dock.Right);
            var copy = Ui.Button("Primary", Ui.IconLabel("\uE8C8", "Copier pour Discord"), CopyResult);
            copy.Padding = new Thickness(14, 9, 14, 9); copy.Margin = new Thickness(0, 0, 8, 0);
            copy.ToolTip = "Copie le fichier : colle-le (Ctrl+V) dans Discord";
            db.Children.Add(copy);
            var send = Ui.Button("Ghost", Ui.IconLabel("\uE724", "Envoyer avec Colis"), () => { if (result != null && sendWithColis != null) sendWithColis(result); });
            send.Padding = new Thickness(12, 9, 12, 9); send.Margin = new Thickness(0, 0, 8, 0);
            send.ToolTip = "Trop gros pour Discord ? Envoie-la en lien";
            db.Children.Add(send);
            var folder = Ui.Button("Ghost", Ui.Icon("\uE838", 14), () => { if (result != null) try { Process.Start("explorer.exe", "/select,\"" + result + "\""); } catch { } });
            folder.Padding = new Thickness(12, 9, 12, 9); folder.ToolTip = "Montrer dans le dossier";
            db.Children.Add(folder);
            dp.Children.Add(db);
            var dt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            doneTitle = Ui.Text("", 14, FontWeights.SemiBold, "Text", new Thickness(0)); doneTitle.Foreground = Brushes.White;
            doneSub = Ui.Text("", 12, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0)); doneSub.TextTrimming = TextTrimming.CharacterEllipsis;
            dt.Children.Add(doneTitle); dt.Children.Add(doneSub);
            dp.Children.Add(dt);
            donePanel = new Border { Child = dp, CornerRadius = new CornerRadius(16), Padding = new Thickness(18, 13, 18, 13), Visibility = Visibility.Collapsed,
                Background = new SolidColorBrush(Color.FromArgb(0x14, 0x10, 0xB9, 0x81)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0x10, 0xB9, 0x81)), BorderThickness = new Thickness(1) };
            act.Children.Add(donePanel);

            // ffmpeg à télécharger
            var tp = new DockPanel();
            toolBtn = Ui.Button("Primary", Ui.IconLabel("\uE896", "Télécharger ffmpeg"), InstallTool);
            toolBtn.Padding = new Thickness(16, 11, 16, 11); toolBtn.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(toolBtn, Dock.Right);
            tp.Children.Add(toolBtn);
            toolText = Ui.Text("Pour compresser des vidéos, Colis a besoin de ffmpeg, l'outil libre de référence (environ 150 Mo, téléchargé une seule fois depuis sa page officielle).",
                12.5, FontWeights.Normal, "SubText", new Thickness(0, 0, 16, 0));
            toolText.TextWrapping = TextWrapping.Wrap; toolText.VerticalAlignment = VerticalAlignment.Center;
            tp.Children.Add(toolText);
            toolPanel = new Border { Child = tp, Padding = new Thickness(18, 13, 18, 13), Visibility = Visibility.Collapsed };
            toolPanel.SetResourceReference(StyleProperty, "CardBox");
            act.Children.Add(toolPanel);

            if (demo) LoadDemo();
            ShowState("ready");
            Replan();
        }

        static TextBlock Label(string t)
        {
            var l = new TextBlock { Text = t, Margin = new Thickness(0, 14, 0, 7) };
            l.SetResourceReference(StyleProperty, "Label");
            return l;
        }

        static TextBlock Small(string t, double left = 0)
        {
            var l = Ui.Text(t, 12.5, FontWeights.Normal, "SubText", new Thickness(left, 0, 8, 0));
            l.VerticalAlignment = VerticalAlignment.Center;
            return l;
        }

        static TextBox Field(string text, double width)
        {
            var b = new TextBox { Text = text, Width = width };
            b.SetResourceReference(StyleProperty, "Field");
            return b;
        }

        // =============================================================== choix de la vidéo

        void PickFile()
        {
            if (working) return;
            var d = new Microsoft.Win32.OpenFileDialog { Title = "Choisir une vidéo", Filter = "Vidéos|" + string.Join(";", Video.Extensions.Select(x => "*" + x)) + "|Tous les fichiers|*.*" };
            if (d.ShowDialog(Window.GetWindow(this)) == true) Load(d.FileName);
        }

        /// <summary>Fichiers reçus (glisser-déposer, Envoyer vers) : on prend la première vidéo.</summary>
        public bool TryLoad(IEnumerable<string> paths)
        {
            var v = paths.FirstOrDefault(p => File.Exists(p) && Video.IsVideo(p));
            if (v == null) return false;
            Load(v);
            return true;
        }

        public void Load(string path)
        {
            if (working) return;
            if (!Video.Ready) { info = new VideoInfo { Path = path, Size = new FileInfo(path).Length }; ShowFile(); ShowState("tool"); pendingProbe = path; return; }
            var p = path;
            fileName.Text = Path.GetFileName(p);
            fileMeta.Text = "Lecture…";
            emptyState.Visibility = Visibility.Collapsed; fileState.Visibility = Visibility.Visible;
            Task.Run(() => Video.Probe(p)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (t.IsFaulted)
                {
                    info = null;
                    fileMeta.Text = "Impossible de lire cette vidéo : " + t.Exception.GetBaseException().Message;
                    Replan();
                    return;
                }
                info = t.Result;
                result = null;
                startBox.Text = "0:00"; endBox.Text = "";
                ShowFile();
                ShowState("ready");
                Replan();
            })));
        }

        string pendingProbe;

        void ShowFile()
        {
            emptyState.Visibility = Visibility.Collapsed; fileState.Visibility = Visibility.Visible;
            fileName.Text = Path.GetFileName(info.Path);
            fileMeta.Text = info.Width > 0
                ? Fmt.Size(info.Size) + "  ·  " + Video.Clock(info.Duration) + "  ·  " + info.Width + "×" + info.Height + (info.Fps > 0 ? "  ·  " + Math.Round(info.Fps) + " i/s" : "") + (info.HasAudio ? "" : "  ·  sans son")
                : Fmt.Size(info.Size);
        }

        // =============================================================== calcul en direct

        long TargetMb()
        {
            var rb = targetRadios.FirstOrDefault(r => r.IsChecked == true);
            long mb = rb != null ? (long)rb.Tag : 10;
            if (mb < 0) { long c; mb = long.TryParse((customBox.Text ?? "").Trim(), out c) && c > 0 ? c : 0; }
            return mb;
        }

        VideoPlan plan;

        void Replan()
        {
            if (planText == null || goBtn == null) return;
            plan = null;
            planWarn.Text = "";
            if (info == null || info.Width == 0)
            {
                planText.Text = info == null ? "Choisis une vidéo : le calcul de la qualité obtenue s'affichera ici." : "La vidéo sera lue une fois ffmpeg installé.";
                goHint.Text = "";
                goBtn.IsEnabled = false;
                return;
            }
            long mb = TargetMb();
            double s = Video.ParseClock(startBox.Text), e = Video.ParseClock(endBox.Text);
            if (mb <= 0) { planText.Text = "Indique une taille en Mo."; goBtn.IsEnabled = false; return; }
            if ((startBox.Text ?? "").Trim().Length > 0 && s < 0) { planText.Text = "Début illisible : écris par exemple 1:05."; goBtn.IsEnabled = false; return; }
            if ((endBox.Text ?? "").Trim().Length > 0 && e < 0) { planText.Text = "Fin illisible : écris par exemple 2:30."; goBtn.IsEnabled = false; return; }
            long target = mb * 1000 * 1000;
            plan = Video.Plan(info, target, Math.Max(0, s), e, audioToggle.IsChecked == true);
            if (plan.Error != null) { planText.Text = plan.Error; goBtn.IsEnabled = false; goHint.Text = ""; return; }

            int outH = plan.Height > 0 ? plan.Height : info.Height;
            int outW = (int)Math.Round((double)info.Width * outH / Math.Max(1, info.Height));
            planText.Text = "Résultat : " + Video.Clock(plan.Length) + " en " + outW + "×" + outH + (plan.Fps > 0 ? " à 30 i/s" : "")
                + ", " + (plan.VideoKbps >= 1000 ? (plan.VideoKbps / 1000.0).ToString("0.0") + " Mbit/s" : plan.VideoKbps + " kbit/s")
                + (plan.AudioKbps > 0 ? ", son " + plan.AudioKbps + " kbit/s" : ", sans son") + "  ·  qualité " + plan.Quality + ".";
            bool whole = plan.Start < 0.05 && plan.Length >= info.Duration - 0.05;
            if (whole && info.Size <= target) planWarn.Text = "Elle fait déjà moins de " + mb + " Mo : tu peux la copier telle quelle (ou la couper).";
            else if (plan.Quality == "faible") planWarn.Text = "C'est beaucoup pour " + mb + " Mo : coupe un passage ou vise plus gros pour une image plus nette.";
            goBtn.IsEnabled = !working;
            goHint.Text = "La vidéo d'origine n'est pas modifiée : une copie « (" + mb + " Mo) » est créée à côté.";
        }

        // =============================================================== compression

        void ShowState(string s)
        {
            readyPanel.Visibility = s == "ready" ? Visibility.Visible : Visibility.Collapsed;
            workPanel.Visibility = s == "work" ? Visibility.Visible : Visibility.Collapsed;
            donePanel.Visibility = s == "done" ? Visibility.Visible : Visibility.Collapsed;
            toolPanel.Visibility = s == "tool" ? Visibility.Visible : Visibility.Collapsed;
            settingsCard.IsEnabled = s != "work";
        }

        void SetProgress(double v, string stage)
        {
            stageText.Text = stage;
            percentText.Text = Math.Round(v * 100) + " %";
            fill.Width = Math.Max(0, fillHost.ActualWidth * v);
            var tb = Shell.Current.TaskbarItemInfo;
            if (tb != null) { tb.ProgressState = System.Windows.Shell.TaskbarItemProgressState.Normal; tb.ProgressValue = v; }
        }

        void EndProgress()
        {
            var tb = Shell.Current.TaskbarItemInfo;
            if (tb != null) tb.ProgressState = System.Windows.Shell.TaskbarItemProgressState.None;
        }

        void Go()
        {
            if (working || info == null || plan == null || plan.Error != null || demo) return;
            long mb = TargetMb();
            long target = mb * 1000 * 1000;
            var p = plan; var v = info;
            var output = Video.OutputPath(v.Path, mb + " Mo");
            working = true; cancel = false;
            ShowState("work");
            SetProgress(0, "Préparation…");
            var started = DateTime.Now;
            Task.Run(() => Video.Encode(v, p, target, output, (x, stage) => Dispatcher.BeginInvoke(new Action(() => SetProgress(x, stage))), () => cancel))
                .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    working = false;
                    EndProgress();
                    if (t.IsFaulted)
                    {
                        var ex = t.Exception.GetBaseException();
                        ShowState("ready");
                        if (ex is OperationCanceledException) { Shell.Current.Toast("Compression annulée", "\uE711"); return; }
                        MessageBox.Show(Window.GetWindow(this), "La compression n'a pas abouti :\n\n" + ex.Message, "Colis", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    result = output;
                    long size = t.Result;
                    doneTitle.Text = "Vidéo prête  ·  " + Fmt.Size(size) + (size > target ? "  (un peu au-dessus de " + mb + " Mo)" : "");
                    doneSub.Text = Path.GetFileName(output) + "  ·  " + Math.Max(1, (int)(DateTime.Now - started).TotalSeconds) + " s";
                    ShowState("done");
                    FlashTaskbar();
                })));
        }

        void CopyResult()
        {
            var f = result ?? (info != null ? info.Path : null);
            if (f == null || !File.Exists(f)) return;
            try
            {
                var list = new StringCollection { f };
                Clipboard.SetFileDropList(list);
                Shell.Current.Toast("Vidéo copiée : colle-la (Ctrl+V) dans Discord", "\uE8C8");
            }
            catch { Shell.Current.Toast("Le presse-papiers est occupé, réessaie", "\uE7BA"); }
        }

        void FlashTaskbar()
        {
            try
            {
                var w = Window.GetWindow(this);
                if (w != null && !w.IsActive) Shell.Current.Toast("Vidéo prête", "\uE714");
            }
            catch { }
        }

        // =============================================================== ffmpeg

        void InstallTool()
        {
            if (working) return;
            working = true; cancel = false;
            ShowState("work");
            SetProgress(0, "Téléchargement de ffmpeg…");
            Task.Run(() => Video.Install((done, total) => Dispatcher.BeginInvoke(new Action(() =>
                SetProgress(total > 0 ? (double)done / total : 0, "Téléchargement de ffmpeg…  " + Fmt.Size(done) + (total > 0 ? " sur " + Fmt.Size(total) : "")))), () => cancel))
                .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    working = false;
                    EndProgress();
                    if (t.IsFaulted)
                    {
                        var ex = t.Exception.GetBaseException();
                        ShowState("tool");
                        if (!(ex is OperationCanceledException))
                            MessageBox.Show(Window.GetWindow(this), ex.Message + "\n\nVérifie ta connexion et réessaie.", "Colis", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    Shell.Current.Toast("ffmpeg est prêt", "\uE73E");
                    ShowState("ready");
                    if (pendingProbe != null) { var p = pendingProbe; pendingProbe = null; Load(p); }
                })));
        }

        /// <summary>Page affichée : si ffmpeg manque et qu'une vidéo est choisie, on propose de le télécharger.</summary>
        public void Shown()
        {
            if (!demo && info != null && info.Width == 0 && !Video.Ready) ShowState("tool");
        }

        // =============================================================== rendus de vérification

        void LoadDemo()
        {
            info = new VideoInfo { Path = @"C:\Users\toi\Videos\clutch de fou.mp4", Duration = 94, Width = 2560, Height = 1440, Fps = 60, HasAudio = true, Size = 412L * 1000 * 1000 };
            ShowFile();
        }

        public void DemoState(int i)
        {
            if (i == 1) { ShowState("work"); stageText.Text = "Compression…"; percentText.Text = "62 %"; fill.Width = 300; }
            if (i == 2) { result = info.Path; doneTitle.Text = "Vidéo prête  ·  9,7 Mo"; doneSub.Text = "clutch de fou (10 Mo).mp4  ·  48 s"; ShowState("done"); }
            if (i == 3) ShowState("tool");
        }
    }
}
