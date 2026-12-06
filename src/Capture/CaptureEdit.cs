using System;
using System.Collections.Generic;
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
    /// <summary>Montage : couper un passage, mettre plusieurs clips bout à bout, faire un GIF.</summary>
    public partial class CapturePage
    {
        bool editing;
        StackPanel editRoot;
        List<Piece> pieces = new List<Piece>();
        int sel;
        double pos;                              // tête de lecture (secondes dans la vidéo du morceau choisi)
        bool playing, precise;
        string loadedPath;                       // vidéo déjà dans le lecteur et la frise
        int gifW = 480, gifFps = 15;
        MediaElement player;
        Border previewBox;
        UniformGrid strip;
        Canvas overlay;
        TextBlock timeText, rangeText;
        Button playBtn;
        StackPanel piecesBox, outBox;
        DispatcherTimer playTimer;
        // travail en cours (vidéo ou GIF)
        bool working; volatile bool editCancel;
        string workText, donePath; double workProgress = -1; bool workFailed;

        static string T(double x)
        {
            if (x < 0) x = 0;
            int m = (int)(x / 60);
            return m + ":" + (x - m * 60).ToString("00.0", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"));
        }

        Piece Cur { get { return sel >= 0 && sel < pieces.Count ? pieces[sel] : null; } }

        void OpenEditor(string path)
        {
            if (still && !demo) return;
            Task.Run(() => Piece.Of(path)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (t.IsFaulted || t.Result == null || t.Result.Duration <= 0) { Shell.Current.Toast("Vidéo illisible", ""); return; }
                pieces = new List<Piece> { t.Result }; sel = 0; pos = 0;
                donePath = null; workText = null; workFailed = false;
                editing = true; editRoot = null;
                BuildLib();
            })));
        }

        void CloseEditor()
        {
            if (working) { Shell.Current.Toast("Attends la fin (ou annule)", ""); return; }
            StopPlayer();
            if (player != null) { try { player.Close(); } catch { } }
            player = null; editing = false; editRoot = null;
            BuildLib();
        }

        void StopPlayer()
        {
            playing = false;
            if (player != null) try { player.Pause(); } catch { }
            if (playTimer != null) playTimer.Stop();
            if (playBtn != null) playBtn.Content = Ui.IconLabel("", "Lire");
        }

        /// <summary>Appelé par BuildLib quand le montage est ouvert : on garde la page telle quelle (le lecteur ne repart pas de zéro).</summary>
        void ShowEditor()
        {
            if (editRoot == null) BuildEditor();
            if (!libView.Children.Contains(editRoot)) { libView.Children.Clear(); libView.Children.Add(editRoot); }
        }

        void BuildEditor()
        {
            editRoot = new StackPanel();
            var p = Cur;

            // ---- en-tête
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var back = Ui.Button("Ghost", Ui.IconLabel("", "Mes vidéos"), CloseEditor); back.Margin = new Thickness(0, 0, 14, 0);
            DockPanel.SetDock(back, Dock.Left); head.Children.Add(back);
            var ht = Ui.Text("Montage", 17, FontWeights.SemiBold, "Text", new Thickness(0, 6, 0, 0));
            head.Children.Add(ht);
            editRoot.Children.Add(head);

            // ---- aperçu + frise
            var sp = new StackPanel();
            previewBox = new Border { Height = 360, CornerRadius = new CornerRadius(10), ClipToBounds = true, Background = new SolidColorBrush(Color.FromRgb(0, 0, 0)) };
            if (!demo)
            {
                player = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, ScrubbingEnabled = true, Stretch = Stretch.Uniform };
                player.MediaOpened += (o, e) => Seek(pos);
                player.MediaEnded += (o, e) => StopPlayer();
                previewBox.Child = player;
                playTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
                playTimer.Tick += (o, e) => OnPlayTick();
            }
            else
            {
                previewBox.Background = new LinearGradientBrush(Modules.C("#1E293B"), Modules.C("#3B1D2E"), 30);
                var dt = Ui.Text("Aperçu de la vidéo", 14, FontWeights.Normal, "SubText", new Thickness(0)); dt.HorizontalAlignment = HorizontalAlignment.Center; dt.VerticalAlignment = VerticalAlignment.Center;
                previewBox.Child = dt;
            }
            sp.Children.Add(previewBox);

            var tl = new Grid { Height = 62, Margin = new Thickness(0, 12, 0, 0), Cursor = Cursors.Hand };
            strip = new UniformGrid { Rows = 1, Columns = 12 };
            tl.Children.Add(new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, Background = new SolidColorBrush(Color.FromArgb(0x22, 255, 255, 255)), Child = strip });
            overlay = new Canvas { Background = Brushes.Transparent, ClipToBounds = false };
            tl.Children.Add(overlay);
            overlay.SizeChanged += (o, e) => DrawTimeline();
            HookTimeline();
            sp.Children.Add(tl);

            var ctl = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            playBtn = Ui.Button("Primary", Ui.IconLabel("", "Lire"), TogglePlay); playBtn.Margin = new Thickness(0, 0, 8, 0);
            var setA = Ui.Button("Ghost", Ui.IconLabel("", "Début ici"), () => { var c = Cur; if (c == null) return; c.Start = Math.Max(0, Math.Min(pos, c.End - 0.2)); Changed(); });
            var setB = Ui.Button("Ghost", Ui.IconLabel("", "Fin ici"), () => { var c = Cur; if (c == null) return; c.End = Math.Min(c.Duration, Math.Max(pos, c.Start + 0.2)); Changed(); });
            var reset = Ui.Button("Link", "Tout garder", () => { var c = Cur; if (c == null) return; c.Start = 0; c.End = c.Duration; Changed(); });
            var split = Ui.Button("Ghost", Ui.IconLabel("", "Couper ici"), SplitHere);
            setA.Margin = new Thickness(0, 0, 6, 0); setB.Margin = new Thickness(0, 0, 6, 0); split.Margin = new Thickness(0, 0, 10, 0); reset.VerticalAlignment = VerticalAlignment.Center;
            setA.ToolTip = "Le passage gardé commence à la tête de lecture"; setB.ToolTip = "Le passage gardé s'arrête à la tête de lecture";
            split.ToolTip = "Coupe le morceau en deux à la tête de lecture (X) : tu peux ensuite raccourcir ou retirer l'un des deux";
            foreach (var x in new UIElement[] { playBtn, setA, setB, split, reset }) left.Children.Add(x);
            DockPanel.SetDock(left, Dock.Left); ctl.Children.Add(left);
            var right = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            timeText = Ui.Text("", 13, FontWeights.SemiBold, "Text", new Thickness(0)); timeText.HorizontalAlignment = HorizontalAlignment.Right;
            rangeText = Ui.Text("", 12, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0)); rangeText.HorizontalAlignment = HorizontalAlignment.Right;
            right.Children.Add(timeText); right.Children.Add(rangeText);
            ctl.Children.Add(right);
            sp.Children.Add(ctl);
            sp.Children.Add(Small("Glisse les deux poignées de la frise (ou « Début ici » / « Fin ici ») pour choisir le passage gardé. Pour enlever un passage au milieu : « Couper ici » à son début, puis avance la poignée de début du morceau suivant jusqu'à sa fin. Clique dans la frise pour te placer, Espace lit ou met en pause, ← → avancent d'un dixième de seconde, X coupe."));
            editRoot.Children.Add(Section(System.IO.Path.GetFileNameWithoutExtension(p.Path), null, sp));

            // ---- morceaux
            piecesBox = new StackPanel();
            editRoot.Children.Add(Section("Morceaux", "Les morceaux sont mis bout à bout dans l'ordre de la liste. Coupe ce clip en plusieurs, ou ajoute d'autres clips.", piecesBox));

            // ---- enregistrer
            outBox = new StackPanel();
            editRoot.Children.Add(Section("Enregistrer", null, outBox));

            editRoot.Focusable = true;
            editRoot.KeyDown += (o, e) =>
            {
                if (e.OriginalSource is TextBox) return;
                var c = Cur; if (c == null) return;
                if (e.Key == Key.Space) { TogglePlay(); e.Handled = true; }
                else if (e.Key == Key.Left) { StopPlayer(); Seek(Math.Max(0, pos - 0.1)); e.Handled = true; }
                else if (e.Key == Key.Right) { StopPlayer(); Seek(Math.Min(c.Duration, pos + 0.1)); e.Handled = true; }
                else if (e.Key == Key.X) { SplitHere(); e.Handled = true; }
            };
            LoadPiece();
        }

        /// <summary>Le morceau choisi change : nouvelle vidéo dans le lecteur, nouvelle frise.</summary>
        void LoadPiece()
        {
            var p = Cur;
            if (p == null) return;
            StopPlayer();
            pos = p.Start;
            if (p.Path == loadedPath && strip.Children.Count == 12) { Seek(pos); Changed(); return; }   // même vidéo (morceau coupé) : rien à recharger
            loadedPath = p.Path;
            strip.Children.Clear();
            for (int i = 0; i < 12; i++) strip.Children.Add(new Image { Stretch = Stretch.UniformToFill });
            if (!demo)
            {
                try { player.Source = new Uri(p.Path); player.Pause(); } catch { }
                var path = p.Path; double dur = p.Duration;
                Task.Run(() => Montage.Frames(path, dur, 12)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (t.IsFaulted || Cur == null || Cur.Path != path) return;
                    for (int i = 0; i < t.Result.Count && i < strip.Children.Count; i++)
                        if (t.Result[i] != null) ((Image)strip.Children[i]).Source = ColisApp.Capture.LoadImage(t.Result[i], 192);
                })));
            }
            else
            {
                for (int i = 0; i < 12; i++)
                    ((Image)strip.Children[i]).Source = null;
                strip.Background = new LinearGradientBrush(Modules.C("#334155"), Modules.C("#4C1D2E"), 0);
            }
            Changed();
        }

        /// <summary>Passage, morceaux ou réglages modifiés : on redessine ce qui en dépend.</summary>
        void Changed()
        {
            DrawTimeline();
            DrawPieces();
            DrawOut();
        }

        void Seek(double t)
        {
            var p = Cur; if (p == null) return;
            pos = Math.Max(0, Math.Min(p.Duration, t));
            if (player != null) try { player.Position = TimeSpan.FromSeconds(pos); } catch { }
            DrawTimeline();
        }

        void TogglePlay()
        {
            var p = Cur; if (p == null || player == null) return;
            if (playing) { StopPlayer(); return; }
            if (pos < p.Start || pos >= p.End - 0.05) Seek(p.Start);
            try { player.Play(); } catch { return; }
            playing = true;
            playBtn.Content = Ui.IconLabel("", "Pause");
            playTimer.Start();
            editRoot.Focus();
        }

        void OnPlayTick()
        {
            var p = Cur; if (p == null || player == null || !playing) return;
            pos = player.Position.TotalSeconds;
            if (pos >= p.End) { StopPlayer(); Seek(p.End); return; }
            DrawTimeline();
        }

        // ---- frise

        int dragWhat;      // 0 rien, 1 début, 2 fin, 3 tête de lecture

        void HookTimeline()
        {
            overlay.MouseLeftButtonDown += (o, e) =>
            {
                var p = Cur; if (p == null || p.Duration <= 0) return;
                double w = overlay.ActualWidth, x = e.GetPosition(overlay).X;
                double xa = p.Start / p.Duration * w, xb = p.End / p.Duration * w;
                dragWhat = Math.Abs(x - xa) <= 10 ? 1 : Math.Abs(x - xb) <= 10 ? 2 : 3;
                if (dragWhat == 3) { StopPlayer(); Seek(x / w * p.Duration); }
                overlay.CaptureMouse();
                editRoot.Focus();
                e.Handled = true;
            };
            overlay.MouseMove += (o, e) =>
            {
                var p = Cur; if (p == null || p.Duration <= 0) return;
                double w = overlay.ActualWidth, x = e.GetPosition(overlay).X;
                double t = Math.Max(0, Math.Min(p.Duration, x / w * p.Duration));
                if (dragWhat == 0)
                {
                    double xa = p.Start / p.Duration * w, xb = p.End / p.Duration * w;
                    overlay.Cursor = Math.Abs(x - xa) <= 10 || Math.Abs(x - xb) <= 10 ? Cursors.SizeWE : Cursors.Hand;
                    return;
                }
                if (dragWhat == 1) { p.Start = Math.Min(t, p.End - 0.2); StopPlayer(); Seek(p.Start); }
                else if (dragWhat == 2) { p.End = Math.Max(t, p.Start + 0.2); StopPlayer(); Seek(p.End); }
                else { StopPlayer(); Seek(t); }
                if (dragWhat != 3) { DrawPieces(); DrawOut(); }
            };
            overlay.MouseLeftButtonUp += (o, e) => { dragWhat = 0; overlay.ReleaseMouseCapture(); };
        }

        void DrawTimeline()
        {
            if (overlay == null) return;
            overlay.Children.Clear();
            var p = Cur;
            double w = overlay.ActualWidth, h = overlay.ActualHeight;
            if (p == null || p.Duration <= 0 || w <= 0) return;
            double xa = p.Start / p.Duration * w, xb = p.End / p.Duration * w, xp = pos / p.Duration * w;
            var dim = new SolidColorBrush(Color.FromArgb(0xB0, 8, 10, 18));
            Action<double, double> shade = (x0, x1) =>
            {
                if (x1 - x0 < 0.5) return;
                var r = new Rectangle { Width = x1 - x0, Height = h, Fill = dim }; Canvas.SetLeft(r, x0); overlay.Children.Add(r);
            };
            shade(0, xa); shade(xb, w);
            // les autres morceaux pris dans la même vidéo : une barre fine en bas de la frise, avec leur numéro
            for (int i = 0; i < pieces.Count; i++)
            {
                var o = pieces[i];
                if (i == sel || o.Path != p.Path) continue;
                double x0 = o.Start / p.Duration * w, x1 = o.End / p.Duration * w;
                var bar = new Rectangle { Width = Math.Max(2, x1 - x0), Height = 5, RadiusX = 2, RadiusY = 2, Fill = new SolidColorBrush(Color.FromArgb(0xC0, 255, 255, 255)) };
                Canvas.SetLeft(bar, x0); Canvas.SetTop(bar, h - 7); overlay.Children.Add(bar);
                var num = new TextBlock { Text = (i + 1).ToString(), FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Brushes.White };
                Canvas.SetLeft(num, x0 + 3); Canvas.SetTop(num, h - 21); overlay.Children.Add(num);
            }
            var accent = Palette[1];
            var frame = new Rectangle { Width = Math.Max(2, xb - xa), Height = h, Stroke = new SolidColorBrush(accent), StrokeThickness = 2, RadiusX = 4, RadiusY = 4 };
            Canvas.SetLeft(frame, xa); overlay.Children.Add(frame);
            foreach (var x in new[] { xa, xb })
            {
                var hd = new Border { Width = 10, Height = h + 8, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(accent),
                    Child = new Rectangle { Width = 2, Height = 16, Fill = Brushes.White, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center } };
                Canvas.SetLeft(hd, x - 5); Canvas.SetTop(hd, -4); overlay.Children.Add(hd);
            }
            var ph = new Rectangle { Width = 2, Height = h + 12, Fill = Brushes.White };
            Canvas.SetLeft(ph, xp - 1); Canvas.SetTop(ph, -6); overlay.Children.Add(ph);
            if (timeText != null)
            {
                timeText.Text = T(pos) + " / " + T(p.Duration);
                rangeText.Text = "Gardé : " + T(p.Start) + " → " + T(p.End) + "  (" + T(p.Length) + ")";
            }
        }

        // ---- morceaux

        void DrawPieces()
        {
            if (piecesBox == null) return;
            piecesBox.Children.Clear();
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i]; int k = i;
                var dp = new DockPanel();
                var acts = new StackPanel { Orientation = Orientation.Horizontal };
                if (pieces.Count > 1)
                {
                    var up = Ui.Button("IconBtn", Ui.Icon("", 12), () => MovePiece(k, -1)); up.ToolTip = "Monter"; up.IsEnabled = k > 0;
                    var dn = Ui.Button("IconBtn", Ui.Icon("", 12), () => MovePiece(k, 1)); dn.ToolTip = "Descendre"; dn.IsEnabled = k < pieces.Count - 1;
                    var rm = Ui.Button("IconBtn", Ui.Icon("", 12), () => { pieces.RemoveAt(k); if (sel >= pieces.Count) sel = pieces.Count - 1; LoadPiece(); }); rm.ToolTip = "Retirer"; rm.Tag = "danger";
                    foreach (var b in new[] { up, dn, rm }) acts.Children.Add(b);
                }
                DockPanel.SetDock(acts, Dock.Right); dp.Children.Add(acts);
                var tx = Ui.Text((i + 1) + ".  " + System.IO.Path.GetFileNameWithoutExtension(p.Path), 13, i == sel ? FontWeights.SemiBold : FontWeights.Normal, i == sel ? "Text" : "SubText", new Thickness(0, 5, 10, 0));
                tx.TextTrimming = TextTrimming.CharacterEllipsis;
                var meta = Ui.Text(T(p.Start) + " → " + T(p.End) + "   ·   " + T(p.Length), 12, FontWeights.Normal, "FaintText", new Thickness(0, 6, 14, 0));
                DockPanel.SetDock(meta, Dock.Right); dp.Children.Add(meta);
                dp.Children.Add(tx);
                var row = new Border { Child = dp, Padding = new Thickness(10, 4, 6, 4), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 0, 4), Cursor = Cursors.Hand,
                    Background = new SolidColorBrush(i == sel ? Color.FromArgb(0x24, 255, 255, 255) : Color.FromArgb(0x0A, 255, 255, 255)) };
                if (i == sel) { row.BorderBrush = new SolidColorBrush(Ui.Alpha(Palette[1], 0x90)); row.BorderThickness = new Thickness(1); }
                row.MouseLeftButtonUp += (o, e) => { if (sel != k && !working) { sel = k; LoadPiece(); } };
                piecesBox.Children.Add(row);
            }
            Button add = null;
            add = Ui.Button("Ghost", Ui.IconLabel("", "Ajouter un clip"), () => AddMenu(add));
            add.HorizontalAlignment = HorizontalAlignment.Left; add.Margin = new Thickness(0, 6, 0, 0); add.IsEnabled = !working && !still;
            piecesBox.Children.Add(add);
        }

        /// <summary>Coupe le morceau choisi en deux à la tête de lecture ; le second devient le morceau choisi.</summary>
        void SplitHere()
        {
            var c = Cur;
            if (c == null || working) return;
            StopPlayer();
            if (pos <= c.Start + 0.2 || pos >= c.End - 0.2)
            {
                Shell.Current.Toast("Place la tête de lecture à l'intérieur du passage gardé", "");
                return;
            }
            var second = new Piece { Path = c.Path, Start = pos, End = c.End, Duration = c.Duration, W = c.W, H = c.H, Fps = c.Fps, HasAudio = c.HasAudio };
            c.End = pos;
            pieces.Insert(sel + 1, second);
            sel++;
            Changed();
            editRoot.Focus();
        }

        void MovePiece(int i, int d)
        {
            int j = i + d; if (j < 0 || j >= pieces.Count) return;
            var x = pieces[i]; pieces[i] = pieces[j]; pieces[j] = x;
            if (sel == i) sel = j; else if (sel == j) sel = i;
            Changed();
        }

        void AddMenu(FrameworkElement anchor)
        {
            var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
            var items = Library.List(25);
            if (items.Count == 0) menu.Items.Add(new MenuItem { Header = "Aucune vidéo", IsEnabled = false });
            foreach (var it in items)
            {
                var path = it.Path;
                var mi = new MenuItem { Header = System.IO.Path.GetFileNameWithoutExtension(path) + (it.Duration > 0 ? "   ·   " + ColisApp.Video.Clock(it.Duration) : "") };
                mi.Click += (o, e) => Task.Run(() => Piece.Of(path)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (t.IsFaulted || t.Result == null) { Shell.Current.Toast("Vidéo illisible", ""); return; }
                    pieces.Add(t.Result); sel = pieces.Count - 1; LoadPiece();
                })));
                menu.Items.Add(mi);
            }
            var other = new MenuItem { Header = "Une autre vidéo du PC…" };
            other.Click += (o, e) =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Vidéos|*.mp4;*.mkv;*.mov;*.webm;*.avi|Tous les fichiers|*.*" };
                if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
                var path = dlg.FileName;
                Task.Run(() => Piece.Of(path)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (t.IsFaulted || t.Result == null || t.Result.Duration <= 0) { Shell.Current.Toast("Vidéo illisible", ""); return; }
                    pieces.Add(t.Result); sel = pieces.Count - 1; LoadPiece();
                })));
            };
            menu.Items.Add(new Separator()); menu.Items.Add(other);
            menu.IsOpen = true;
        }

        // ---- enregistrer

        void DrawOut()
        {
            if (outBox == null) return;
            outBox.Children.Clear();
            var p = Cur; if (p == null) return;
            double total = pieces.Sum(x => x.Length);
            if (pieces.Count == 1)
            {
                outBox.Children.Add(Row("Coupe", Chips("ed-precise", new[] { new[] { "0", "Rapide, sans perte" }, new[] { "1", "À l'image près" } }, precise ? "1" : "0", v => { precise = v == "1"; DrawOut(); }),
                    Small(precise ? "La vidéo est réencodée : la coupe tombe exactement où tu l'as mise. Un peu plus long." : "Copie directe, en quelques secondes et sans perte. La coupe se cale sur l'image clé la plus proche (à une seconde près).")));
            }
            else
                outBox.Children.Add(Row("Bout à bout", Small(pieces.Count + " morceaux, " + T(total) + " en tout. Ils sont réencodés à la taille du premier (" + p.W + "×" + p.H + ")" + (pieces.All(x => x.HasAudio) ? "" : ", sans le son (un des morceaux n'en a pas)") + ".", "SubText")));
            var vb = Ui.Button("Primary", Ui.IconLabel("", pieces.Count > 1 ? "Enregistrer le montage" : "Enregistrer le passage"), SaveVideo);
            vb.HorizontalAlignment = HorizontalAlignment.Left; vb.Margin = new Thickness(150, 4, 0, 14); vb.IsEnabled = !working && !still;
            outBox.Children.Add(vb);

            outBox.Children.Add(Row("GIF", Chips("ed-gifw", new[] { new[] { "360", "360 px" }, new[] { "480", "480 px" }, new[] { "640", "640 px" }, new[] { "800", "800 px" } }, gifW.ToString(), v => { gifW = int.Parse(v); DrawOut(); }),
                Chips("ed-giff", new[] { new[] { "10", "10 images/s" }, new[] { "15", "15 images/s" }, new[] { "20", "20 images/s" }, new[] { "25", "25 images/s" } }, gifFps.ToString(), v => { gifFps = int.Parse(v); DrawOut(); }),
                Small("Du passage du morceau " + (pieces.Count > 1 ? (sel + 1) + " " : "") + "(" + T(p.Length) + ") : environ " + Library.Size(Montage.GifEstimate(p, gifW, gifFps)) + "."
                    + (p.Length > 15 ? " Un GIF devient vite lourd : garde plutôt moins de 15 secondes." : ""), p.Length > 15 ? "SubText" : "FaintText")));
            var gb = Ui.Button("Ghost", Ui.IconLabel("", "Faire le GIF"), SaveGif);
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
                    var cp = Ui.Button("Ghost", Ui.IconLabel("", "Copier le fichier"), () => { if (ShareJob.CopyFile(donePath)) Shell.Current.Toast("Copié : colle-le avec Ctrl+V", ""); }); cp.Margin = new Thickness(0, 0, 6, 0);
                    var dir = Ui.Button("Ghost", Ui.IconLabel("", ""), () => Library.Reveal(donePath)); dir.ToolTip = "Montrer dans le dossier";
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
            if (working || pieces.Count == 0) return;
            var list = pieces.Select(x => new Piece { Path = x.Path, Start = x.Start, End = x.End, Duration = x.Duration, W = x.W, H = x.H, Fps = x.Fps, HasAudio = x.HasAudio }).ToList();
            var first = list[0];
            bool whole = list.Count == 1 && first.Start <= 0.01 && first.End >= first.Duration - 0.01;
            if (whole) { workText = "Rien à couper : déplace une poignée de la frise."; workFailed = true; donePath = null; DrawOut(); return; }
            var output = Montage.OutName(first.Path, list.Count > 1 ? "montage" : "coupé", ".mp4");
            bool prec = precise;
            Work("Enregistrement", output, (prog, cancel) =>
            {
                if (list.Count == 1) Montage.Trim(first, prec, output, prog, cancel);
                else Montage.Join(list, output, prog, cancel);
                // le jeu et la date suivent l'original
                var g = LibIndex.Get(first.Path).Game;
                LibIndex.Get(output).Game = g;
                LibIndex.Save();
            });
        }

        void SaveGif()
        {
            if (working) return;
            var p = Cur; if (p == null) return;
            var copy = new Piece { Path = p.Path, Start = p.Start, End = p.End, Duration = p.Duration, W = p.W, H = p.H, Fps = p.Fps };
            var output = Montage.OutName(p.Path, "GIF", ".gif");
            int w = gifW, f = gifFps;
            Work("GIF", output, (prog, cancel) => Montage.Gif(copy, w, f, output, prog, cancel));
        }

        void Work(string what, string output, Action<Action<double>, Func<bool>> job)
        {
            StopPlayer();
            working = true; editCancel = false; workFailed = false; donePath = null;
            workText = what + "…"; workProgress = 0;
            DrawPieces(); DrawOut();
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
                DrawPieces(); DrawOut();
            })));
        }
    }
}
