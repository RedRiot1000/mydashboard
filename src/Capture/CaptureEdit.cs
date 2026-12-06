using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace MyDashboard.CaptureApp
{
    /// <summary>
    /// Montage sur une frise, comme les logiciels habituels : ciseaux pour couper d'un clic, morceaux qu'on choisit,
    /// supprime, déplace ou raccourcit en tirant leurs bords, une piste par son (son du PC, micro, Discord, musique), volume par morceau.
    /// </summary>
    public partial class CapturePage
    {
        bool editing;
        StackPanel editRoot;
        Timeline tl = new Timeline();
        readonly List<Timeline> undoList = new List<Timeline>(), redoList = new List<Timeline>();
        int selId;
        double playT;                       // tête de lecture, en secondes de la frise
        bool playing;
        int tool;                           // 0 sélection, 1 ciseaux
        double pps = 40;                    // zoom : pixels par seconde
        bool fitPending = true;
        int gifW = 480, gifFps = 15;
        // aperçu
        MediaElement player;
        Border previewBox;
        string videoLoaded; bool videoRunning;
        readonly Dictionary<int, MediaPlayer> sounds = new Dictionary<int, MediaPlayer>();
        readonly HashSet<int> soundRunning = new HashSet<int>();
        readonly Dictionary<string, string> soundFiles = new Dictionary<string, string>();
        readonly Dictionary<string, float[]> peaks = new Dictionary<string, float[]>();
        readonly Dictionary<string, List<BitmapSource>> frames = new Dictionary<string, List<BitmapSource>>();
        int preparing;
        DispatcherTimer playTimer;
        readonly Stopwatch playClock = new Stopwatch();
        double playFrom;
        // frise
        Canvas tlCanvas; ScrollViewer tlScroll; StackPanel tlHeads;
        Rectangle playLine; System.Windows.Shapes.Path playHead;
        TextBlock timeText, prepText;
        Button playBtn, undoBtn, redoBtn, splitBtn, delBtn, detachBtn;
        RadioButton toolSel, toolCut;
        StackPanel selBox, outBox;
        double hoverX = -1; int hoverTrack = -1;
        // glisser
        int dragMode;                       // 1 tête de lecture, 2 image (réordonner), 3 son, 4 bord gauche, 5 bord droit
        TClip dragClip; Timeline dragBefore; bool dragChanged;
        double dragT0, dragIn0, dragOut0, dragAt0;
        // travail en cours (vidéo ou GIF)
        bool working; volatile bool editCancel;
        string workText, donePath; double workProgress = -1; bool workFailed;

        const double RulerH = 26, VideoH = 66, AudioH = 44, RowGap = 5;
        static readonly Color VideoC = Modules.C("#3B82F6"), SoundC = Modules.C("#10B981"), MusicC = Modules.C("#A855F7"), CutC = Modules.C("#FBBF24");

        static string T(double x)
        {
            if (x < 0) x = 0;
            int m = (int)(x / 60);
            return m + ":" + (x - m * 60).ToString("00.0", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"));
        }

        TClip Sel { get { return selId == 0 ? null : tl.Find(selId); } }

        // =============================================================== ouvrir / fermer

        void OpenEditor(string path)
        {
            if (still && !demo) return;
            Task.Run(() => TSource.Of(path)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (t.IsFaulted || t.Result == null || !t.Result.HasVideo) { Shell.Current.Toast("Vidéo illisible", ""); return; }
                tl = new Timeline(); tl.AddVideo(t.Result);
                undoList.Clear(); redoList.Clear();
                selId = 0; playT = 0; tool = 0; fitPending = true;
                donePath = null; workText = null; workFailed = false;
                editing = true; editRoot = null;
                BuildLib();
                Prepare(t.Result);
            })));
        }

        void CloseEditor()
        {
            if (working) { Shell.Current.Toast("Attends la fin (ou annule)", ""); return; }
            StopPlayer();
            if (player != null) { try { player.Close(); } catch { } }
            foreach (var mp in sounds.Values) try { mp.Close(); } catch { }
            sounds.Clear(); soundRunning.Clear();
            player = null; videoLoaded = null; editing = false; editRoot = null;
            BuildLib();
        }

        /// <summary>Images de la frise, forme d'onde et sons à part, préparés en fond.</summary>
        void Prepare(TSource s)
        {
            if (demo) return;
            preparing++; UpdatePrep();
            Task.Run(() =>
            {
                if (s.HasVideo && !frames.ContainsKey(s.Path))
                {
                    var l = Montage.Frames(s.Path, s.Duration, Montage.FrameCount(s.Duration)).Select(f => f == null ? null : ColisApp.Capture.LoadImage(f, 160)).ToList();
                    Dispatcher.BeginInvoke(new Action(() => { frames[s.Path] = l; DrawTL(); }));
                }
                for (int i = 0; i < s.Audio.Count; i++)
                {
                    var key = s.Path + "|" + i;
                    if (!peaks.ContainsKey(key))
                    {
                        float[] p = null;
                        try { p = Montage.Peaks(s, i); } catch { }
                        // affichage à pleine hauteur même si le son est faible (un silence reste plat)
                        float mx = p == null || p.Length == 0 ? 0 : p.Max();
                        if (mx > 0.02f) for (int j = 0; j < p.Length; j++) p[j] /= mx;
                        Dispatcher.BeginInvoke(new Action(() => { peaks[key] = p; DrawTL(); }));
                    }
                }
                for (int i = 0; i < s.Audio.Count; i++)
                {
                    var key = s.Path + "|" + i;
                    if (soundFiles.ContainsKey(key)) continue;
                    string f = null; try { f = Montage.SoundFile(s, i); } catch { }
                    Dispatcher.BeginInvoke(new Action(() => { soundFiles[key] = f; }));
                }
            }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => { preparing--; UpdatePrep(); })));
        }

        void UpdatePrep() { if (prepText != null) prepText.Text = preparing > 0 ? "Préparation des images et du son…" : ""; }

        /// <summary>Appelé par BuildLib quand le montage est ouvert : on garde la page telle quelle (le lecteur ne repart pas de zéro).</summary>
        void ShowEditor()
        {
            if (editRoot == null) BuildEditor();
            if (!libView.Children.Contains(editRoot)) { libView.Children.Clear(); libView.Children.Add(editRoot); }
        }

        // =============================================================== construction

        void BuildEditor()
        {
            editRoot = new StackPanel();

            // ---- en-tête
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var back = Ui.Button("Ghost", Ui.IconLabel("", "Mes vidéos"), CloseEditor); back.Margin = new Thickness(0, 0, 14, 0);
            DockPanel.SetDock(back, Dock.Left); head.Children.Add(back);
            Button add = null;
            add = Ui.Button("Ghost", Ui.IconLabel("", "Ajouter"), () => AddMenu(add));
            add.IsEnabled = !still; DockPanel.SetDock(add, Dock.Right); head.Children.Add(add);
            head.Children.Add(Ui.Text("Montage", 17, FontWeights.SemiBold, "Text", new Thickness(0, 6, 0, 0)));
            editRoot.Children.Add(head);

            var sp = new StackPanel();
            // ---- aperçu
            previewBox = new Border { Height = 340, CornerRadius = new CornerRadius(10), ClipToBounds = true, Background = Brushes.Black };
            if (!demo)
            {
                player = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, ScrubbingEnabled = true, Stretch = Stretch.Uniform, IsMuted = true, Volume = 0 };
                player.MediaOpened += (o, e) => { var v = tl.VideoAt(Math.Min(playT, tl.Duration - 0.001)); if (v != null) try { player.Position = TimeSpan.FromSeconds(v.In + playT - v.At); } catch { } if (playing) { player.Play(); videoRunning = true; } else player.Pause(); };
                previewBox.Child = player;
                playTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(30) };
                playTimer.Tick += (o, e) => OnPlayTick();
            }
            else
            {
                previewBox.Background = new LinearGradientBrush(Modules.C("#1E293B"), Modules.C("#3B1D2E"), 30);
                var dt = Ui.Text("Aperçu de la vidéo", 14, FontWeights.Normal, "SubText", new Thickness(0)); dt.HorizontalAlignment = HorizontalAlignment.Center; dt.VerticalAlignment = VerticalAlignment.Center;
                previewBox.Child = dt;
            }
            sp.Children.Add(previewBox);

            // ---- lecture
            var transport = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            playBtn = Ui.Button("Primary", Ui.IconLabel("", "Lire"), TogglePlay); playBtn.MinWidth = 96;
            DockPanel.SetDock(playBtn, Dock.Left); transport.Children.Add(playBtn);
            timeText = Ui.Text("", 14, FontWeights.SemiBold, "Text", new Thickness(14, 7, 0, 0));
            DockPanel.SetDock(timeText, Dock.Left); transport.Children.Add(timeText);
            prepText = Ui.Text("", 12, FontWeights.Normal, "FaintText", new Thickness(0, 9, 0, 0)); prepText.HorizontalAlignment = HorizontalAlignment.Right;
            transport.Children.Add(prepText);
            sp.Children.Add(transport);

            // ---- outils
            var bar = new DockPanel { Margin = new Thickness(0, 14, 0, 8) };
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            toolSel = ToolChip("", "Sélection", "Choisir, déplacer, raccourcir en tirant les bords (V)", 0);
            toolCut = ToolChip("", "Ciseaux", "Clique sur un morceau pour le couper à cet endroit (C)", 1);
            tools.Children.Add(toolSel); tools.Children.Add(toolCut);
            tools.Children.Add(new Border { Width = 1, Height = 22, Background = Ui.Res("Line"), Margin = new Thickness(6, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
            splitBtn = Ui.Button("Ghost", Ui.IconLabel("", "Couper ici"), SplitAtHead); splitBtn.ToolTip = "Coupe à la tête de lecture (S)";
            delBtn = Ui.Button("Ghost", Ui.IconLabel("", "Supprimer"), DeleteSel); delBtn.ToolTip = "Supprime le morceau choisi (Suppr). Sur l'image, la suite se recolle toute seule.";
            detachBtn = Ui.Button("Ghost", Ui.IconLabel("", "Détacher le son"), DetachSel); detachBtn.ToolTip = "Le son ne suit plus l'image : tu peux le déplacer, le couper ou le supprimer seul";
            foreach (var b in new[] { splitBtn, delBtn, detachBtn }) { b.Margin = new Thickness(0, 0, 6, 0); tools.Children.Add(b); }
            DockPanel.SetDock(tools, Dock.Left); bar.Children.Add(tools);
            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            undoBtn = Ui.Button("IconBtn", Ui.Icon("", 13), Undo); undoBtn.ToolTip = "Annuler (Ctrl+Z)";
            redoBtn = Ui.Button("IconBtn", Ui.Icon("", 13), Redo); redoBtn.ToolTip = "Rétablir (Ctrl+Y)";
            var zo = Ui.Button("IconBtn", Ui.Icon("", 13), () => Zoom(1 / 1.5, -1)); zo.ToolTip = "Dézoomer (Ctrl + molette)";
            var zi = Ui.Button("IconBtn", Ui.Icon("", 13), () => Zoom(1.5, -1)); zi.ToolTip = "Zoomer (Ctrl + molette)";
            var fit = Ui.Button("IconBtn", Ui.Icon("", 13), () => { fitPending = true; Fit(); }); fit.ToolTip = "Tout voir";
            foreach (var b in new[] { undoBtn, redoBtn }) right.Children.Add(b);
            right.Children.Add(new Border { Width = 1, Height = 22, Background = Ui.Res("Line"), Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            foreach (var b in new[] { zo, zi, fit }) right.Children.Add(b);
            bar.Children.Add(right);
            sp.Children.Add(bar);

            // ---- frise : noms des pistes à gauche, morceaux à droite
            var tlGrid = new Grid();
            tlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(124) });
            tlGrid.ColumnDefinitions.Add(new ColumnDefinition());
            tlHeads = new StackPanel { Margin = new Thickness(0, RulerH + 4, 8, 0) };
            tlGrid.Children.Add(tlHeads);
            tlCanvas = new Canvas { Background = new SolidColorBrush(Color.FromArgb(0x0C, 255, 255, 255)), ClipToBounds = true, Focusable = false };
            tlScroll = new ScrollViewer { Content = tlCanvas, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
            var clip = new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = tlScroll };
            Grid.SetColumn(clip, 1); tlGrid.Children.Add(clip);
            tlScroll.SizeChanged += (o, e) => { if (fitPending) Fit(); else DrawTL(); };
            HookTimeline();
            sp.Children.Add(tlGrid);
            sp.Children.Add(Small("Ciseaux : clique sur un morceau pour le couper là. Sélection : clique pour choisir, glisse pour déplacer, tire un bord pour raccourcir, Suppr pour supprimer, clic droit pour le volume. "
                + "Clique sur la règle pour te placer. Espace lit, S coupe à la tête de lecture, Ctrl+Z annule, Ctrl + molette zoome."));
            editRoot.Children.Add(Section(tl.Video.Count > 0 ? tl.Video[0].Src.Name : "Montage", null, sp));

            // ---- morceau choisi
            selBox = new StackPanel();
            editRoot.Children.Add(Section("Morceau choisi", null, selBox));

            // ---- enregistrer
            outBox = new StackPanel();
            editRoot.Children.Add(Section("Enregistrer", null, outBox));

            editRoot.Focusable = true;
            editRoot.FocusVisualStyle = null;
            editRoot.PreviewKeyDown += OnEditKey;
            Changed();
            ShowFrame();
        }

        RadioButton ToolChip(string glyph, string text, string tip, int value)
        {
            var rb = new RadioButton { Content = Ui.IconLabel(glyph, text), GroupName = "ed-tool", IsChecked = tool == value, Margin = new Thickness(0, 0, 6, 0), ToolTip = tip, VerticalAlignment = VerticalAlignment.Center };
            rb.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
            rb.Checked += (s, e) => { tool = value; hoverX = -1; DrawTL(); editRoot.Focus(); };
            return rb;
        }

        void SetTool(int t) { tool = t; (t == 0 ? toolSel : toolCut).IsChecked = true; }

        void OnEditKey(object o, KeyEventArgs e)
        {
            if (e.OriginalSource is TextBox) return;
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            var k = e.Key == Key.System ? e.SystemKey : e.Key;
            bool done = true;
            if (ctrl && k != Key.Z && k != Key.Y) return;
            if (k == Key.Space) TogglePlay();
            else if (k == Key.Left) Seek(playT - (shift ? 1 : 0.1));
            else if (k == Key.Right) Seek(playT + (shift ? 1 : 0.1));
            else if (k == Key.Home) Seek(0);
            else if (k == Key.End) Seek(tl.Duration);
            else if (ctrl && (k == Key.Z) && shift) Redo();
            else if (ctrl && k == Key.Z) Undo();
            else if (ctrl && k == Key.Y) Redo();
            else if (k == Key.S || k == Key.X) SplitAtHead();
            else if (k == Key.Delete || k == Key.Back) DeleteSel();
            else if (k == Key.V) SetTool(0);
            else if (k == Key.C) SetTool(1);
            else if (k == Key.Escape) { selId = 0; Changed(); }
            else if (k == Key.Add || k == Key.OemPlus) Zoom(1.5, -1);
            else if (k == Key.Subtract || k == Key.OemMinus) Zoom(1 / 1.5, -1);
            else done = false;
            if (done) e.Handled = true;
        }

        // =============================================================== modifications

        void Snapshot()
        {
            undoList.Add(tl.Clone());
            if (undoList.Count > 100) undoList.RemoveAt(0);
            redoList.Clear();
        }

        void Undo()
        {
            if (undoList.Count == 0 || working) return;
            redoList.Add(tl.Clone());
            tl = undoList[undoList.Count - 1]; undoList.RemoveAt(undoList.Count - 1);
            Changed(); ShowFrame();
        }

        void Redo()
        {
            if (redoList.Count == 0 || working) return;
            undoList.Add(tl.Clone());
            tl = redoList[redoList.Count - 1]; redoList.RemoveAt(redoList.Count - 1);
            Changed(); ShowFrame();
        }

        /// <summary>Coupe à t le morceau visé (ou, à défaut, l'image sous la tête de lecture).</summary>
        void SplitAt(TClip c, double t)
        {
            if (working) return;
            if (c == null) c = tl.VideoAt(t);
            if (c == null) return;
            Snapshot();
            var r = tl.Split(c, t);
            if (r == null) { undoList.RemoveAt(undoList.Count - 1); Shell.Current.Toast("Trop près du bord du morceau pour couper", ""); return; }
            selId = r.Id;
            Changed();
        }

        void SplitAtHead()
        {
            var s = Sel;
            SplitAt(s != null && playT > s.At && playT < s.End ? s : null, playT);
        }

        void DeleteSel()
        {
            var s = Sel;
            if (s == null || working) return;
            if (s.IsVideo && tl.Video.Count == 1) { Shell.Current.Toast("C'est le dernier morceau d'image : ajoute une autre vidéo avant de le supprimer", ""); return; }
            Snapshot();
            if (!s.IsVideo) s.Link = 0;   // un son seul part seul, l'image reste
            tl.Delete(s);
            tl.Tidy();
            selId = 0;
            Changed(); ShowFrame();
        }

        void DetachSel()
        {
            var s = Sel;
            if (s == null || !tl.Linked(s) || working) return;
            Snapshot();
            tl.Detach(s);
            if (s.IsVideo) { var a = tl.Clips.FirstOrDefault(x => !x.IsVideo && x.Src == s.Src && Math.Abs(x.At - s.At) < 0.001 && Math.Abs(x.In - s.In) < 0.001); if (a != null) selId = a.Id; }
            Changed();
        }

        void SetVolume(TClip c, double v)
        {
            if (c == null) return;
            Snapshot();
            foreach (var x in c.IsVideo ? tl.Group(c) : new List<TClip> { c }) if (!x.IsVideo) x.Volume = v;
            Changed();
        }

        /// <summary>Après chaque modification : on redessine ce qui en dépend.</summary>
        void Changed()
        {
            if (playT > tl.Duration) playT = tl.Duration;
            if (selId != 0 && tl.Find(selId) == null) selId = 0;
            DrawHeads();
            DrawTL();
            DrawSel();
            DrawOut();
            if (undoBtn != null)
            {
                undoBtn.IsEnabled = undoList.Count > 0 && !working; redoBtn.IsEnabled = redoList.Count > 0 && !working;
                var s = Sel;
                delBtn.IsEnabled = s != null && !working; detachBtn.IsEnabled = s != null && tl.Linked(s) && !working; splitBtn.IsEnabled = !working;
            }
            if (playing) SyncMedia(true);
        }

        // =============================================================== frise : dessin

        double X(double t) { return t * pps; }
        double TimeAt(double x) { return Math.Max(0, x / pps); }

        double RowTop(int track) { return track == 0 ? RulerH + 4 : RulerH + 4 + VideoH + RowGap + (track - 1) * (AudioH + RowGap); }
        double RowH(int track) { return track == 0 ? VideoH : AudioH; }

        /// <summary>Piste sous y : -2 la règle, -1 rien.</summary>
        int TrackAt(double y)
        {
            if (y < RulerH) return -2;
            for (int i = 0; i < tl.Tracks.Count; i++) if (y >= RowTop(i) - RowGap / 2 && y < RowTop(i) + RowH(i) + RowGap / 2) return i;
            return -1;
        }

        /// <summary>Morceau sous le point ; part 1 = bord gauche, 2 = bord droit, 0 = milieu.</summary>
        TClip HitClip(Point p, out int part)
        {
            part = 0;
            int tr = TrackAt(p.Y);
            if (tr < 0) return null;
            foreach (var c in tl.Clips.Where(x => x.Track == tr).OrderByDescending(x => x.Id == selId))
            {
                double x0 = X(c.At), x1 = X(c.End);
                if (p.X < x0 - 4 || p.X > x1 + 4) continue;
                double edge = Math.Min(8, (x1 - x0) / 4);
                if (p.X <= x0 + edge) part = 1; else if (p.X >= x1 - edge) part = 2;
                return c;
            }
            return null;
        }

        void Fit()
        {
            if (tlScroll == null || tlScroll.ViewportWidth <= 0 && tlScroll.ActualWidth <= 0) return;
            double w = (tlScroll.ViewportWidth > 0 ? tlScroll.ViewportWidth : tlScroll.ActualWidth) - 24;
            double end = Math.Max(tl.Duration, tl.Clips.Count == 0 ? 0 : tl.Clips.Max(c => c.End));
            pps = Math.Max(1, Math.Min(400, w / Math.Max(5, end)));
            fitPending = false;
            DrawTL();
            tlScroll.ScrollToHorizontalOffset(0);
        }

        void Zoom(double k, double anchorX)
        {
            if (tlScroll == null) return;
            if (anchorX < 0) anchorX = X(playT) - tlScroll.HorizontalOffset;
            double tAnchor = TimeAt(tlScroll.HorizontalOffset + anchorX);
            pps = Math.Max(1, Math.Min(400, pps * k));
            fitPending = false;
            DrawTL();
            tlScroll.ScrollToHorizontalOffset(Math.Max(0, X(tAnchor) - anchorX));
        }

        void DrawHeads()
        {
            if (tlHeads == null) return;
            tlHeads.Children.Clear();
            for (int i = 0; i < tl.Tracks.Count; i++)
            {
                var tr = tl.Tracks[i]; int k = i;
                var dp = new DockPanel { Height = RowH(i), Margin = new Thickness(0, 0, 0, RowGap) };
                if (!tr.Video)
                {
                    var mute = Ui.Button("IconBtn", Ui.Icon(tr.Muted ? "" : "", 12, tr.Muted ? null : "SubText"), () => { Snapshot(); tl.Tracks[k].Muted = !tl.Tracks[k].Muted; Changed(); });
                    mute.ToolTip = tr.Muted ? "Remettre le son de cette piste" : "Couper toute cette piste";
                    if (tr.Muted) ((TextBlock)mute.Content).Foreground = new SolidColorBrush(Modules.C("#F87171"));
                    mute.VerticalAlignment = VerticalAlignment.Center;
                    DockPanel.SetDock(mute, Dock.Right); dp.Children.Add(mute);
                }
                var col = tr.Video ? VideoC : tr.Name.StartsWith("Musique") ? MusicC : SoundC;
                var ic = Ui.Icon(tr.Video ? "" : tr.Name.StartsWith("Musique") ? "" : tr.Name == "Micro" ? "" : "", 13);
                ic.Foreground = new SolidColorBrush(col); ic.VerticalAlignment = VerticalAlignment.Center; ic.Margin = new Thickness(2, 0, 8, 0);
                DockPanel.SetDock(ic, Dock.Left); dp.Children.Add(ic);
                var name = Ui.Text(tr.Name, 12.5, FontWeights.SemiBold, tr.Muted ? "FaintText" : "SubText", new Thickness(0)); name.VerticalAlignment = VerticalAlignment.Center; name.TextTrimming = TextTrimming.CharacterEllipsis;
                dp.Children.Add(name);
                tlHeads.Children.Add(dp);
            }
        }

        void DrawTL()
        {
            if (tlCanvas == null) return;
            tlCanvas.Children.Clear();
            double end = Math.Max(tl.Duration, tl.Clips.Count == 0 ? 0 : tl.Clips.Max(c => c.End));
            double view = tlScroll.ViewportWidth > 0 ? tlScroll.ViewportWidth : tlScroll.ActualWidth;
            double w = Math.Max(view, X(end) + 60);
            int last = tl.Tracks.Count - 1;
            double h = RowTop(last) + RowH(last) + 8;
            tlCanvas.Width = w; tlCanvas.Height = h;

            // ---- règle
            var ruler = new Rectangle { Width = w, Height = RulerH, Fill = new SolidColorBrush(Color.FromArgb(0x10, 255, 255, 255)) };
            tlCanvas.Children.Add(ruler);
            double step = new[] { 0.5, 1, 2, 5, 10, 15, 30, 60, 120, 300, 600 }.FirstOrDefault(s => s * pps >= 64);
            if (step <= 0) step = 600;
            var tickB = new SolidColorBrush(Color.FromArgb(0x50, 255, 255, 255));
            for (double t = 0; X(t) < w; t += step)
            {
                var ln = new Rectangle { Width = 1, Height = 8, Fill = tickB }; Canvas.SetLeft(ln, X(t)); Canvas.SetTop(ln, RulerH - 8); tlCanvas.Children.Add(ln);
                var lb = Ui.Text(Label(t, step), 10.5, FontWeights.Normal, "FaintText", new Thickness(0)); Canvas.SetLeft(lb, X(t) + 4); Canvas.SetTop(lb, 4); tlCanvas.Children.Add(lb);
                for (int q = 1; q < 4 && step * pps >= 100; q++) { var sm = new Rectangle { Width = 1, Height = 4, Fill = tickB }; Canvas.SetLeft(sm, X(t + step * q / 4)); Canvas.SetTop(sm, RulerH - 4); tlCanvas.Children.Add(sm); }
            }

            // ---- pistes
            for (int i = 0; i < tl.Tracks.Count; i++)
            {
                var bg = new Rectangle { Width = w, Height = RowH(i), Fill = new SolidColorBrush(Color.FromArgb(tl.Tracks[i].Muted ? (byte)0x04 : (byte)0x09, 255, 255, 255)) };
                Canvas.SetTop(bg, RowTop(i)); tlCanvas.Children.Add(bg);
            }
            var fin = new Rectangle { Width = 1, Height = h - RulerH, Fill = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)) };
            Canvas.SetLeft(fin, X(tl.Duration)); Canvas.SetTop(fin, RulerH); tlCanvas.Children.Add(fin);

            // ---- morceaux
            var sel = Sel;
            var selGroup = tl.Group(sel);
            foreach (var c in tl.Clips.OrderBy(x => selGroup.Contains(x)))
                tlCanvas.Children.Add(ClipBox(c, selGroup.Contains(c), c == sel));

            // ---- ligne des ciseaux
            if (tool == 1 && hoverX >= 0 && hoverTrack >= 0)
            {
                var hc = tl.Clips.FirstOrDefault(c => c.Track == hoverTrack && X(c.At) <= hoverX && X(c.End) >= hoverX);
                var rows = hc == null ? new List<int>() : tl.Group(hc).Select(x => x.Track).Distinct().ToList();
                foreach (var r in rows)
                {
                    var cut = new Line { X1 = hoverX, X2 = hoverX, Y1 = RowTop(r) - 2, Y2 = RowTop(r) + RowH(r) + 2, Stroke = new SolidColorBrush(CutC), StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 3, 2 }, IsHitTestVisible = false };
                    tlCanvas.Children.Add(cut);
                }
                if (hc != null)
                {
                    var sc = Ui.Icon("", 14); sc.Foreground = new SolidColorBrush(CutC); sc.IsHitTestVisible = false;
                    Canvas.SetLeft(sc, hoverX + 5); Canvas.SetTop(sc, RowTop(hoverTrack) - 1); tlCanvas.Children.Add(sc);
                }
            }

            // ---- tête de lecture
            playLine = new Rectangle { Width = 2, Height = h, Fill = Brushes.White, IsHitTestVisible = false };
            playHead = new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,0 L12,0 L12,8 L6,14 L0,8 Z"), Fill = Brushes.White, IsHitTestVisible = false };
            tlCanvas.Children.Add(playLine); tlCanvas.Children.Add(playHead);
            PlaceHead();
        }

        static string Label(double t, double step)
        {
            int m = (int)(t / 60); double s = t - m * 60;
            return step < 1 ? m + ":" + s.ToString("00.0", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) : m + ":" + ((int)Math.Round(s)).ToString("00");
        }

        void PlaceHead()
        {
            if (playLine == null) return;
            Canvas.SetLeft(playLine, X(playT) - 1); Canvas.SetLeft(playHead, X(playT) - 6); Canvas.SetTop(playHead, RulerH - 14);
            if (timeText != null) timeText.Text = T(playT) + "  /  " + T(tl.Duration);
        }

        UIElement ClipBox(TClip c, bool inSel, bool main)
        {
            double x0 = X(c.At), wd = Math.Max(3, X(c.Length)), hh = RowH(c.Track), top = RowTop(c.Track);
            var col = c.IsVideo ? VideoC : c.Src.HasVideo ? SoundC : MusicC;
            bool silent = !c.IsVideo && (c.Volume <= 0 || tl.Tracks[c.Track].Muted);
            bool after = !c.IsVideo && c.At >= tl.Duration - 0.01;
            var inner = new Grid { ClipToBounds = true };
            if (c.IsVideo)
            {
                List<BitmapSource> fr;
                if (frames.TryGetValue(c.Src.Path, out fr) && fr.Count > 0)
                {
                    double slotW = Math.Max(24, hh * 16 / 9.0);
                    int k = Math.Max(1, (int)Math.Ceiling(wd / slotW));
                    var cv = new Canvas();
                    for (int j = 0; j < k; j++)
                    {
                        double t = c.In + (j + 0.5) * slotW / pps;
                        int idx = Math.Max(0, Math.Min(fr.Count - 1, (int)(t / c.Src.Duration * fr.Count)));
                        if (fr[idx] == null) continue;
                        var im = new Image { Source = fr[idx], Width = slotW, Height = hh, Stretch = Stretch.UniformToFill, Opacity = 0.85 };
                        Canvas.SetLeft(im, j * slotW); cv.Children.Add(im);
                    }
                    inner.Children.Add(cv);
                }
                else inner.Background = new LinearGradientBrush(Ui.Alpha(col, 0x70), Ui.Alpha(Modules.C("#6366F1"), 0x50), 0);
            }
            else
            {
                inner.Background = new SolidColorBrush(Ui.Alpha(col, silent ? (byte)0x18 : (byte)0x38));
                float[] pk; peaks.TryGetValue(c.Src.Path + "|" + c.Stream, out pk);
                var wave = Wave(c, pk, wd, hh, Math.Min(1.6, Math.Max(0.15, c.Volume)));
                if (wave != null) inner.Children.Add(new System.Windows.Shapes.Path { Data = wave, Stroke = new SolidColorBrush(Ui.Alpha(Ui.Lighten(col, 0.35), silent ? (byte)0x50 : (byte)0xD0)), StrokeThickness = 1 });
            }
            // nom
            string label = (c.IsVideo ? c.Src.Name : c.Src.HasVideo ? c.Src.Audio[c.Stream] : c.Src.Name) + "  ·  " + T(c.Length).Replace(",0", "")
                + (!c.IsVideo && Math.Abs(c.Volume - 1) > 0.001 ? "  ·  " + (c.Volume <= 0 ? "muet" : Math.Round(c.Volume * 100) + " %") : "")
                + (!c.IsVideo && c.Link == 0 && c.Src.HasVideo ? "  ·  détaché" : "");
            if (wd > 40)
            {
                var lb = new Border { Background = new SolidColorBrush(Color.FromArgb(0x99, 8, 10, 18)), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 1, 5, 2), Margin = new Thickness(4, 4, 4, 0),
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                    Child = new TextBlock { Text = label, FontSize = 10.5, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis } };
                lb.MaxWidth = Math.Max(30, wd - 8);
                inner.Children.Add(lb);
            }
            var b = new Border
            {
                Width = wd, Height = hh, CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = inner, IsHitTestVisible = false,
                BorderBrush = new SolidColorBrush(main ? Colors.White : inSel ? Color.FromArgb(0xB0, 255, 255, 255) : Ui.Alpha(col, 0xA0)),
                BorderThickness = new Thickness(main || inSel ? 2 : 1), Opacity = after ? 0.35 : 1,
                ToolTip = after ? "Après la fin de l'image : ce son ne sera pas dans la vidéo" : null
            };
            Canvas.SetLeft(b, x0); Canvas.SetTop(b, top);
            return b;
        }

        Geometry Wave(TClip c, float[] pk, double wd, double hh, double gain)
        {
            var g = new StreamGeometry();
            double mid = hh / 2 + 6, amp = (hh - 14) / 2;
            using (var ctx = g.Open())
            {
                if (pk == null || pk.Length == 0)
                {
                    if (!demo) return null;
                    var r = new Random(c.Id * 31 + c.Stream);
                    for (double x = 1; x < wd; x += 2) { double v = 0.2 + 0.6 * Math.Abs(Math.Sin((c.In + x / pps) * 1.7 + c.Stream)) * r.NextDouble(); ctx.BeginFigure(new Point(x, mid - v * amp * gain), false, false); ctx.LineTo(new Point(x, mid + v * amp * gain), true, false); }
                }
                else
                    for (double x = 1; x < wd; x += 2)
                    {
                        double t0 = c.In + (x - 1) / pps, t1 = c.In + (x + 1) / pps;
                        int i0 = Math.Max(0, (int)(t0 * Montage.PeaksPerSecond)), i1 = Math.Min(pk.Length - 1, (int)(t1 * Montage.PeaksPerSecond));
                        float v = 0; for (int i = i0; i <= i1; i++) if (pk[i] > v) v = pk[i];
                        double a = Math.Max(0.5, Math.Min(1, v * gain) * amp);
                        ctx.BeginFigure(new Point(x, mid - a), false, false); ctx.LineTo(new Point(x, mid + a), true, false);
                    }
            }
            g.Freeze();
            return g;
        }

        // =============================================================== frise : souris

        void HookTimeline()
        {
            tlCanvas.MouseLeftButtonDown += (o, e) =>
            {
                editRoot.Focus();
                if (working) return;
                var p = e.GetPosition(tlCanvas);
                int part = 0;
                var hit = TrackAt(p.Y) == -2 ? null : HitClip(p, out part);
                if (hit == null) part = 0;
                double t = TimeAt(p.X);
                if (TrackAt(p.Y) == -2 || hit == null)
                {
                    if (hit == null && TrackAt(p.Y) != -2) selId = 0;
                    dragMode = 1; Seek(t); Changed();
                }
                else if (tool == 1)
                {
                    SplitAt(hit, Snap(t, null, true));
                    return;
                }
                else
                {
                    selId = hit.Id;
                    dragBefore = tl.Clone(); dragChanged = false;
                    dragClip = hit; dragT0 = t; dragIn0 = hit.In; dragOut0 = hit.Out; dragAt0 = hit.At;
                    bool linked = tl.Linked(hit);
                    if (part == 1) dragMode = 4;
                    else if (part == 2) dragMode = 5;
                    else if (hit.IsVideo || linked) { dragMode = 2; dragClip = tl.Group(hit).First(x => x.IsVideo); }
                    else dragMode = 3;
                    Changed();
                }
                tlCanvas.CaptureMouse();
                e.Handled = true;
            };
            tlCanvas.MouseMove += (o, e) =>
            {
                var p = e.GetPosition(tlCanvas);
                double t = TimeAt(p.X);
                if (dragMode == 0)
                {
                    int part = 0;
                    var hit = TrackAt(p.Y) == -2 ? null : HitClip(p, out part);
                    if (hit == null) part = 0;
                    tlCanvas.Cursor = tool == 1 ? (hit != null ? Cursors.Cross : Cursors.Arrow)
                        : hit == null ? Cursors.Arrow : part != 0 ? Cursors.SizeWE : Cursors.SizeAll;
                    if (tool == 1)
                    {
                        double nx = hit != null ? X(Snap(t, null, true)) : -1;
                        int nt = hit != null ? hit.Track : -1;
                        if (Math.Abs(nx - hoverX) > 0.5 || nt != hoverTrack) { hoverX = nx; hoverTrack = nt; DrawTL(); }
                    }
                    return;
                }
                if (dragMode == 1) { Seek(t); return; }
                var c = dragClip;
                if (c == null || tl.Find(c.Id) == null) return;
                if (dragMode == 2)
                {
                    var others = tl.Video.Where(v => v != c).ToList();
                    int idx = others.Count(v => (v.At + v.End) / 2 < t);
                    int cur = tl.Video.IndexOf(c);
                    if (idx != cur) { tl.MoveVideo(c, idx); dragChanged = true; Changed(); }
                    return;
                }
                double d = t - dragT0;
                if (dragMode == 3)
                {
                    double at = Snap(dragAt0 + d, c, false);
                    double atEnd = Snap(dragAt0 + d + c.Length, c, false) - c.Length;
                    if (Math.Abs(atEnd - (dragAt0 + d)) < Math.Abs(at - (dragAt0 + d))) at = atEnd;
                    int tr = TrackAt(p.Y);
                    tl.MoveSound(c, at, tr > 0 ? tr : c.Track);
                }
                else if (dragMode == 4)
                {
                    double newIn = dragIn0 + d;
                    if (!tl.Group(c).Any(x => x.IsVideo)) { double edge = Snap(dragAt0 + d, c, false); newIn = dragIn0 + (edge - dragAt0); }
                    tl.TrimLeft(c, newIn);
                }
                else if (dragMode == 5)
                {
                    bool vid = tl.Group(c).Any(x => x.IsVideo);
                    double edge = Snap(dragAt0 + (dragOut0 - dragIn0) + d, c, vid);
                    tl.TrimRight(c, c.In + (edge - c.At));
                }
                dragChanged = true;
                Changed();
            };
            tlCanvas.MouseLeftButtonUp += (o, e) => EndDrag();
            tlCanvas.LostMouseCapture += (o, e) => EndDrag();
            tlCanvas.MouseLeave += (o, e) => { if (hoverX >= 0) { hoverX = -1; DrawTL(); } };
            tlCanvas.MouseRightButtonUp += (o, e) =>
            {
                if (working || still) return;
                var p = e.GetPosition(tlCanvas);
                int part = 0;
                var hit = TrackAt(p.Y) == -2 ? null : HitClip(p, out part);
                if (hit == null) return;
                selId = hit.Id; Changed();
                ClipMenu(hit, TimeAt(p.X));
                e.Handled = true;
            };
            tlScroll.PreviewMouseWheel += (o, e) =>
            {
                if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) { Zoom(e.Delta > 0 ? 1.25 : 0.8, e.GetPosition(tlScroll).X); e.Handled = true; }
                else if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) { tlScroll.ScrollToHorizontalOffset(tlScroll.HorizontalOffset - e.Delta); e.Handled = true; }
                else
                {
                    e.Handled = true;   // la frise ne défile pas en hauteur : la molette revient à la page
                    var up = VisualTreeHelper.GetParent(tlScroll) as UIElement;
                    if (up != null) up.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = tlScroll });
                }
            };
        }

        void EndDrag()
        {
            if (dragMode == 0) return;
            int m = dragMode; dragMode = 0;
            if (tlCanvas.IsMouseCaptured) tlCanvas.ReleaseMouseCapture();
            if (m >= 2 && dragChanged && dragBefore != null)
            {
                undoList.Add(dragBefore); redoList.Clear();
                if (dragClip != null && !dragClip.IsVideo) tl.Unstack(dragClip);
                tl.Tidy();
                Changed(); ShowFrame();
            }
            dragBefore = null; dragClip = null;
        }

        /// <summary>Aimant : la tête de lecture et les bords des autres morceaux attirent à 8 pixels près.</summary>
        double Snap(double t, TClip except, bool headOnly)
        {
            double best = t, bd = 8 / pps;
            var pts = new List<double> { playT, 0 };
            if (!headOnly)
            {
                var g = tl.Group(except);
                foreach (var c in tl.Clips) if (!g.Contains(c)) { pts.Add(c.At); pts.Add(c.End); }
                pts.Add(tl.Duration);
            }
            foreach (var x in pts) if (Math.Abs(x - t) < bd) { bd = Math.Abs(x - t); best = x; }
            return best;
        }

        void ClipMenu(TClip c, double t)
        {
            var menu = new ContextMenu { PlacementTarget = tlCanvas, Placement = PlacementMode.MousePoint };
            Action<string, Action, bool> item = (h, a, en) => { var mi = new MenuItem { Header = h, IsEnabled = en }; mi.Click += (o, e) => a(); menu.Items.Add(mi); };
            double ct = Snap(t, null, true);
            item("Couper ici", () => SplitAt(c, ct), ct > c.At + Timeline.MinLen && ct < c.End - Timeline.MinLen);
            item(c.IsVideo && tl.Linked(c) ? "Supprimer (image et son)" : c.IsVideo ? "Supprimer" : "Supprimer ce son", DeleteSel, !(c.IsVideo && tl.Video.Count == 1));
            if (tl.Linked(c)) item("Détacher le son", DetachSel, true);
            bool hasSound = tl.Group(c).Any(x => !x.IsVideo);
            if (hasSound)
            {
                menu.Items.Add(new Separator());
                var cur = (c.IsVideo ? tl.Group(c).First(x => !x.IsVideo) : c).Volume;
                var vm = new MenuItem { Header = c.IsVideo ? "Volume du son" : "Volume de « " + tl.Tracks[c.Track].Name + " »" };
                foreach (var v in new[] { 0, 25, 50, 75, 100, 150, 200 })
                {
                    double val = v / 100.0;
                    var mi = new MenuItem { Header = v == 0 ? "Muet" : v + " %", IsCheckable = true, IsChecked = Math.Abs(cur - val) < 0.001 };
                    mi.Click += (o, e) => SetVolume(c, val);
                    vm.Items.Add(mi);
                }
                menu.Items.Add(vm);
            }
            menu.IsOpen = true;
        }

        // =============================================================== ajouter

        void AddMenu(FrameworkElement anchor)
        {
            var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
            var head = new MenuItem { Header = "Mettre une vidéo au bout", IsEnabled = false };
            menu.Items.Add(head);
            var items = Library.List(20);
            foreach (var it in items)
            {
                var path = it.Path;
                var mi = new MenuItem { Header = System.IO.Path.GetFileNameWithoutExtension(path) + (it.Duration > 0 ? "   ·   " + ColisApp.Video.Clock(it.Duration) : "") };
                mi.Click += (o, e) => AddFile(path, false);
                menu.Items.Add(mi);
            }
            var other = new MenuItem { Header = "Une autre vidéo du PC…" };
            other.Click += (o, e) =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Vidéos|*.mp4;*.mkv;*.mov;*.webm;*.avi|Tous les fichiers|*.*" };
                if (dlg.ShowDialog(Window.GetWindow(this)) == true) AddFile(dlg.FileName, false);
            };
            menu.Items.Add(other);
            menu.Items.Add(new Separator());
            var music = new MenuItem { Header = "Une musique ou un son (à la tête de lecture)…" };
            music.Click += (o, e) =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Sons|*.mp3;*.wav;*.m4a;*.aac;*.ogg;*.opus;*.flac;*.wma|Vidéos (le son seulement)|*.mp4;*.mkv;*.mov;*.webm|Tous les fichiers|*.*" };
                if (dlg.ShowDialog(Window.GetWindow(this)) == true) AddFile(dlg.FileName, true);
            };
            menu.Items.Add(music);
            menu.IsOpen = true;
        }

        void AddFile(string path, bool soundOnly)
        {
            if (working) return;
            Task.Run(() => TSource.Of(path)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (t.IsFaulted || t.Result == null) { Shell.Current.Toast("Fichier illisible", ""); return; }
                var s = t.Result;
                if (soundOnly && s.Audio.Count == 0) { Shell.Current.Toast("Ce fichier n'a pas de son", ""); return; }
                if (!soundOnly && !s.HasVideo) soundOnly = true;
                Snapshot();
                if (soundOnly)
                {
                    if (s.HasVideo) { var keep = s; s = new TSource { Path = keep.Path, Duration = keep.Duration, HasVideo = false, Audio = keep.Audio.Select(x => "Musique").ToList() }; }
                    var c = tl.AddSound(s, playT); if (c != null) selId = c.Id;
                }
                else { tl.AddVideo(s); selId = tl.Video.Last().Id; }
                fitPending = true;
                Changed(); Fit();
                Prepare(s);
            })));
        }

        // =============================================================== aperçu

        void StopPlayer()
        {
            playing = false;
            if (playTimer != null) playTimer.Stop();
            playClock.Stop();
            if (player != null) try { player.Pause(); } catch { }
            videoRunning = false;
            foreach (var mp in sounds.Values) try { mp.Pause(); } catch { }
            soundRunning.Clear();
            if (playBtn != null) playBtn.Content = Ui.IconLabel("", "Lire");
        }

        /// <summary>La page Capture est quittée : la lecture s'arrête.</summary>
        public void PausePreview() { if (playing) StopPlayer(); }

        void TogglePlay()
        {
            if (player == null) return;
            if (playing) { StopPlayer(); ShowFrame(); return; }
            if (playT >= tl.Duration - 0.05) playT = 0;
            playing = true; playFrom = playT; playClock.Restart();
            playBtn.Content = Ui.IconLabel("", "Pause");
            playTimer.Start();
            SyncMedia(true);
            editRoot.Focus();
        }

        void OnPlayTick()
        {
            if (!playing) return;
            playT = playFrom + playClock.Elapsed.TotalSeconds;
            if (playT >= tl.Duration) { playT = tl.Duration; StopPlayer(); PlaceHead(); return; }
            SyncMedia(false);
            PlaceHead();
            // la frise suit la lecture
            double x = X(playT), left = tlScroll.HorizontalOffset, vw = tlScroll.ViewportWidth;
            if (vw > 0 && (x > left + vw - 30 || x < left)) tlScroll.ScrollToHorizontalOffset(Math.Max(0, x - 40));
        }

        /// <summary>Met l'image et chaque son à l'endroit voulu (force = repositionner même s'ils tournent déjà).</summary>
        void SyncMedia(bool force)
        {
            if (player == null) return;
            var v = tl.VideoAt(playT);
            if (v == null) { if (videoRunning) { player.Pause(); videoRunning = false; } }
            else
            {
                double want = v.In + playT - v.At;
                if (videoLoaded != v.Src.Path)
                {
                    videoLoaded = v.Src.Path; videoRunning = false;
                    try { player.Source = new Uri(v.Src.Path); player.Play(); } catch { }
                }
                else if (!videoRunning || force)
                {
                    try { player.Position = TimeSpan.FromSeconds(want); player.Play(); videoRunning = true; } catch { }
                }
                else if (Math.Abs(player.Position.TotalSeconds - want) > 0.3) try { player.Position = TimeSpan.FromSeconds(want); } catch { }
            }
            // sons
            var live = new HashSet<int>(tl.Clips.Select(c => c.Id));
            foreach (var id in sounds.Keys.Where(k => !live.Contains(k)).ToList()) { try { sounds[id].Close(); } catch { } sounds.Remove(id); soundRunning.Remove(id); }
            foreach (var c in tl.Clips.Where(x => !x.IsVideo))
            {
                bool active = playing && playT >= c.At && playT < c.End && c.Volume > 0 && !tl.Tracks[c.Track].Muted && c.At < tl.Duration;
                MediaPlayer mp;
                sounds.TryGetValue(c.Id, out mp);
                if (!active) { if (mp != null && soundRunning.Remove(c.Id)) try { mp.Pause(); } catch { } continue; }
                string file;
                if (!soundFiles.TryGetValue(c.Src.Path + "|" + c.Stream, out file) || file == null) continue;
                double want = c.In + playT - c.At;
                if (mp == null)
                {
                    mp = new MediaPlayer();
                    int id = c.Id;
                    mp.MediaOpened += (o, e) =>
                    {
                        var cc = tl.Find(id);
                        if (!playing || cc == null) return;
                        try { ((MediaPlayer)o).Position = TimeSpan.FromSeconds(cc.In + playT - cc.At); ((MediaPlayer)o).Play(); soundRunning.Add(id); } catch { }
                    };
                    sounds[c.Id] = mp;
                    try { mp.Open(new Uri(file)); } catch { }
                    mp.Volume = Math.Min(1, c.Volume);
                    continue;
                }
                mp.Volume = Math.Min(1, c.Volume);
                if (!soundRunning.Contains(c.Id) || force)
                {
                    try { mp.Position = TimeSpan.FromSeconds(want); mp.Play(); soundRunning.Add(c.Id); } catch { }
                }
                else if (Math.Abs(mp.Position.TotalSeconds - want) > 0.25) try { mp.Position = TimeSpan.FromSeconds(want); } catch { }
            }
        }

        void Seek(double t)
        {
            playT = Math.Max(0, Math.Min(tl.Duration, t));
            if (playing) { playFrom = playT; playClock.Restart(); SyncMedia(true); }
            else ShowFrame();
            PlaceHead();
        }

        /// <summary>À l'arrêt : l'image sous la tête de lecture.</summary>
        void ShowFrame()
        {
            if (player == null || playing) return;
            var v = tl.VideoAt(Math.Min(playT, tl.Duration - 0.001));
            if (v == null) return;
            double want = v.In + Math.Min(playT, tl.Duration - 0.001) - v.At;
            if (videoLoaded != v.Src.Path)
            {
                videoLoaded = v.Src.Path;
                try { player.Source = new Uri(v.Src.Path); player.Pause(); } catch { }
                return;   // MediaOpened se place
            }
            try { player.Position = TimeSpan.FromSeconds(want); } catch { }
        }

        // =============================================================== morceau choisi

        void DrawSel()
        {
            if (selBox == null) return;
            selBox.Children.Clear();
            var c = Sel;
            if (c == null)
            {
                selBox.Children.Add(Small("Clique sur un morceau de la frise pour le choisir. Les ciseaux coupent, Suppr supprime, et tu peux glisser les morceaux pour changer leur ordre.", "SubText"));
                return;
            }
            string what = c.IsVideo ? "Image" + (tl.Linked(c) ? " et son lié" : " (son détaché)") : (c.Src.HasVideo ? c.Src.Audio[c.Stream] : "Musique") + (tl.Linked(c) ? " (lié à l'image)" : "");
            selBox.Children.Add(Row("Morceau", Small(c.Src.Name + "  ·  " + what, "Text")));
            selBox.Children.Add(Row("Passage gardé", Small("de " + T(c.In) + " à " + T(c.Out) + " dans l'original (" + T(c.Length) + "), placé à " + T(c.At) + " dans le montage", "SubText")));
            var snd = c.IsVideo ? tl.Group(c).Where(x => !x.IsVideo).ToList() : new List<TClip> { c };
            if (snd.Count > 0)
            {
                string cur = Math.Round(snd[0].Volume * 100).ToString();
                selBox.Children.Add(Row("Volume du son", Chips("ed-vol", new[] { new[] { "0", "Muet" }, new[] { "25", "25 %" }, new[] { "50", "50 %" }, new[] { "75", "75 %" }, new[] { "100", "100 %" }, new[] { "150", "150 %" }, new[] { "200", "200 %" } }, cur,
                    v => { var cc = Sel; if (cc != null) SetVolume(cc, int.Parse(v) / 100.0); }),
                    Small(snd.Count > 1 ? "S'applique aux " + snd.Count + " pistes son liées à cette image." : "Au-delà de 100 %, l'aperçu reste à 100 % mais la vidéo enregistrée est bien plus forte.")));
            }
            var acts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(150, 4, 0, 0) };
            var del = Ui.Button("Ghost", Ui.IconLabel("", "Supprimer"), DeleteSel); del.Margin = new Thickness(0, 0, 6, 0); del.IsEnabled = !working && !(c.IsVideo && tl.Video.Count == 1);
            acts.Children.Add(del);
            if (tl.Linked(c)) { var dt = Ui.Button("Ghost", Ui.IconLabel("", "Détacher le son"), DetachSel); dt.IsEnabled = !working; acts.Children.Add(dt); }
            selBox.Children.Add(acts);
        }

        // =============================================================== enregistrer

        void DrawOut()
        {
            if (outBox == null) return;
            outBox.Children.Clear();
            var vids = tl.Video;
            if (vids.Count == 0) return;
            var first = vids[0].Src;
            int sounds = tl.Audible().Count;
            outBox.Children.Add(Row("Vidéo", Small(T(tl.Duration) + " au total, en " + first.W + "×" + first.H + " à " + Math.Round(first.Fps > 0 ? first.Fps : 30) + " images/s"
                + (sounds == 0 ? ", sans son." : ", " + (tl.Tracks.Count(x => !x.Video && !x.Muted) > 1 ? "toutes les pistes son mélangées en une." : "avec le son.")), "SubText")));
            var vb = Ui.Button("Primary", Ui.IconLabel("", "Enregistrer la vidéo"), SaveVideo);
            vb.HorizontalAlignment = HorizontalAlignment.Left; vb.Margin = new Thickness(150, 4, 0, 14); vb.IsEnabled = !working && !still;
            outBox.Children.Add(vb);

            outBox.Children.Add(Row("GIF", Chips("ed-gifw", new[] { new[] { "360", "360 px" }, new[] { "480", "480 px" }, new[] { "640", "640 px" }, new[] { "800", "800 px" } }, gifW.ToString(), v => { gifW = int.Parse(v); DrawOut(); }),
                Chips("ed-giff", new[] { new[] { "10", "10 images/s" }, new[] { "15", "15 images/s" }, new[] { "20", "20 images/s" }, new[] { "25", "25 images/s" } }, gifFps.ToString(), v => { gifFps = int.Parse(v); DrawOut(); }),
                Small("Tout le montage (" + T(tl.Duration) + "), sans le son : environ " + Library.Size(Montage.GifEstimate(tl, gifW, gifFps)) + "."
                    + (tl.Duration > 15 ? " Un GIF devient vite lourd : garde plutôt moins de 15 secondes." : ""), tl.Duration > 15 ? "SubText" : "FaintText")));
            var gb = Ui.Button("Ghost", Ui.IconLabel("", "Faire le GIF"), SaveGif);
            gb.HorizontalAlignment = HorizontalAlignment.Left; gb.Margin = new Thickness(150, 4, 0, 0); gb.IsEnabled = !working && !still;
            outBox.Children.Add(gb);

            if (workText != null)
            {
                var st = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
                var line = new DockPanel();
                if (working)
                {
                    var stop = Ui.Button("Link", "Annuler", () => editCancel = true); DockPanel.SetDock(stop, Dock.Right); line.Children.Add(stop);
                }
                else if (donePath != null && !workFailed)
                {
                    var acts = new StackPanel { Orientation = Orientation.Horizontal };
                    var see = Ui.Button("Ghost", Ui.IconLabel("", "Voir"), () => Library.Open(donePath)); see.Margin = new Thickness(0, 0, 6, 0);
                    var cp = Ui.Button("Ghost", Ui.IconLabel("", "Copier le fichier"), () => { if (ShareJob.CopyFile(donePath)) Shell.Current.Toast("Copié : colle-le avec Ctrl+V", ""); }); cp.Margin = new Thickness(0, 0, 6, 0);
                    var dir = Ui.Button("Ghost", Ui.Icon("", 13), () => Library.Reveal(donePath)); dir.ToolTip = "Montrer dans le dossier";
                    foreach (var b in new[] { see, cp, dir }) acts.Children.Add(b);
                    DockPanel.SetDock(acts, Dock.Right); line.Children.Add(acts);
                }
                var t = Ui.Text(workText, 13, FontWeights.Normal, "Text", new Thickness(0, 6, 10, 0)); t.TextTrimming = TextTrimming.CharacterEllipsis; t.ToolTip = workText;
                if (!working) t.Foreground = new SolidColorBrush(workFailed ? Modules.C("#FBBF24") : Modules.C("#34D399"));
                line.Children.Add(t);
                st.Children.Add(line);
                if (working && workProgress >= 0)
                    st.Children.Add(new ProgressBar { Height = 4, Maximum = 1, Value = workProgress, Margin = new Thickness(0, 8, 0, 0), BorderThickness = new Thickness(0), Background = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)) });
                outBox.Children.Add(st);
            }
        }

        void SaveVideo()
        {
            if (working || tl.Video.Count == 0) return;
            var copy = tl.Clone();
            var src = copy.Video[0].Src.Path;
            var output = Montage.OutName(src, "montage", ".mp4");
            Work("Enregistrement", output, (prog, cancel) =>
            {
                Montage.Render(copy, output, prog, cancel);
                LibIndex.Get(output).Game = LibIndex.Get(src).Game;   // le jeu suit l'original
                LibIndex.Save();
            });
        }

        void SaveGif()
        {
            if (working || tl.Video.Count == 0) return;
            var copy = tl.Clone();
            var output = Montage.OutName(copy.Video[0].Src.Path, "GIF", ".gif");
            int w = gifW, f = gifFps;
            Work("GIF", output, (prog, cancel) => Montage.Gif(copy, w, f, output, prog, cancel));
        }

        void Work(string what, string output, Action<Action<double>, Func<bool>> job)
        {
            StopPlayer();
            working = true; editCancel = false; workFailed = false; donePath = null;
            workText = what + "…"; workProgress = 0;
            Changed();
            DateTime last = DateTime.MinValue;
            Action<double> prog = x =>
            {
                if ((DateTime.Now - last).TotalMilliseconds < 150 && x < 1) return;
                last = DateTime.Now;
                Dispatcher.BeginInvoke(new Action(() => { workProgress = x; workText = what + "…  " + (int)(x * 100) + " %"; if (working) DrawOut(); }));
            };
            Task.Run(() => job(prog, () => editCancel)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                working = false;
                if (t.IsFaulted)
                {
                    var ex = t.Exception.InnerException;
                    workFailed = true;
                    workText = ex is OperationCanceledException ? "Annulé" : what + " raté : " + ex.Message;
                }
                else
                {
                    donePath = output;
                    long size = 0; try { size = new FileInfo(output).Length; } catch { }
                    workText = "Prêt : " + System.IO.Path.GetFileName(output) + "  ·  " + Library.Size(size);
                    Capturer.Refresh();
                }
                Changed();
            })));
        }

        // =============================================================== rendu de vérification

        void DemoTimeline(string clipA, string clipB)
        {
            var a = new TSource { Path = clipA, Duration = 30, W = 1920, H = 1080, Fps = 60, HasVideo = true, Audio = new List<string> { "Son du PC", "Micro", "Discord" } };
            var b = new TSource { Path = clipB, Duration = 60, W = 1920, H = 1080, Fps = 60, HasVideo = true, Audio = new List<string> { "Son du PC", "Micro", "Discord" } };
            var m = new TSource { Path = @"C:\Users\x\Music\Musique épique.mp3", Duration = 40, Audio = new List<string> { "Musique" } };
            tl = new Timeline();
            tl.AddVideo(a);
            tl.Split(tl.Video[0], 9.8);
            var mid = tl.Split(tl.Video[1], 15.2);
            tl.Delete(tl.Video[1]);                        // passage du milieu enlevé
            tl.TrimLeft(tl.Video[0], 2.4);
            tl.AddVideo(b);
            tl.TrimLeft(tl.Video[2], 12); tl.TrimRight(tl.Video[2], 40);
            var disc = tl.Clips.First(c => c.Src == b && c.Stream == 2);
            tl.Detach(disc); tl.TrimRight(disc, 30); tl.MoveSound(disc, 24, disc.Track);
            var mic = tl.Clips.First(c => c.Src == a && c.Stream == 1 && c.At < 1);
            mic.Volume = 0;
            var mu = tl.AddSound(m, 4); mu.Volume = 0.5; tl.TrimRight(mu, 30);
            selId = tl.Video[1].Id; playT = 11.2; tool = 1; hoverX = -1;
            undoList.Clear(); redoList.Clear(); undoList.Add(tl.Clone());
            fitPending = true;
        }
    }
}
