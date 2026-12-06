using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using DRect = System.Drawing.Rectangle;

namespace MyDashboard.ColisApp
{
    /// <summary>Le dessin de la sélection : image figée, voile sombre, trou sur la zone choisie, taille, aide.
    /// Séparé de la fenêtre pour pouvoir être rendu hors écran.</summary>
    public class SelectionCanvas : Grid
    {
        readonly int pxW, pxH;
        readonly Path veil;
        readonly Border frame, sizeTag, hint;
        readonly TextBlock sizeText;
        readonly Line hLine, vLine;
        readonly Canvas layer;
        DRect? hole;
        bool isWindow;
        Point cursorPx = new Point(-1, -1);
        DRect hintScreen;

        public SelectionCanvas(BitmapSource image, int pxW, int pxH, DRect hintScreen)
        {
            this.pxW = pxW; this.pxH = pxH; this.hintScreen = hintScreen;
            Children.Add(new Image { Source = image, Stretch = Stretch.Fill });
            layer = new Canvas { ClipToBounds = true };
            Children.Add(layer);

            veil = new Path { Fill = new SolidColorBrush(Color.FromArgb(0x96, 6, 8, 16)) };
            layer.Children.Add(veil);
            var line = new SolidColorBrush(Color.FromArgb(0x70, 255, 255, 255));
            hLine = new Line { Stroke = line, StrokeThickness = 1, IsHitTestVisible = false };
            vLine = new Line { Stroke = line, StrokeThickness = 1, IsHitTestVisible = false };
            layer.Children.Add(hLine); layer.Children.Add(vLine);
            frame = new Border { BorderThickness = new Thickness(2), BorderBrush = new SolidColorBrush(Color.FromRgb(0x22, 0xD3, 0xEE)), Visibility = Visibility.Collapsed };
            layer.Children.Add(frame);
            sizeText = new TextBlock { Foreground = Brushes.White, FontSize = 12.5, FontWeight = FontWeights.SemiBold };
            sizeTag = new Border { Child = sizeText, CornerRadius = new CornerRadius(7), Padding = new Thickness(9, 4, 9, 5), Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x0F, 0x14, 0x22)), Visibility = Visibility.Collapsed };
            layer.Children.Add(sizeTag);

            var hs = new StackPanel { Orientation = Orientation.Horizontal };
            hs.Children.Add(new TextBlock { Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 15, Foreground = new SolidColorBrush(Color.FromRgb(0x22, 0xD3, 0xEE)), Margin = new Thickness(0, 1, 10, 0) });
            hs.Children.Add(new TextBlock { Text = "Glisse pour choisir une zone   ·   clique sur une fenêtre   ·   Entrée : écran entier   ·   Échap : annuler", Foreground = Brushes.White, FontSize = 13 });
            hint = new Border { Child = hs, CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 10, 16, 11), Background = new SolidColorBrush(Color.FromArgb(0xEE, 0x0F, 0x14, 0x22)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)), BorderThickness = new Thickness(1), IsHitTestVisible = false };
            layer.Children.Add(hint);
            SizeChanged += (s, e) => Redraw();
        }

        double Scale { get { return ActualWidth > 0 ? ActualWidth / pxW : 1; } }

        public void SetHole(DRect? r, bool window) { hole = r; isWindow = window; Redraw(); }
        public void SetCursor(Point px) { cursorPx = px; Redraw(); }
        public void SetHintScreen(DRect r) { if (r != hintScreen) { hintScreen = r; Redraw(); } }

        void Redraw()
        {
            if (ActualWidth <= 0) return;
            double s = Scale, w = ActualWidth, h = ActualHeight;
            var full = new RectangleGeometry(new Rect(0, 0, w, h));
            if (hole.HasValue && hole.Value.Width > 0 && hole.Value.Height > 0)
            {
                var r = hole.Value;
                var hr = new Rect(r.X * s, r.Y * s, r.Width * s, r.Height * s);
                veil.Data = new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(hr));
                frame.Visibility = Visibility.Visible;
                frame.Width = hr.Width + 2; frame.Height = hr.Height + 2;
                Canvas.SetLeft(frame, hr.X - 1); Canvas.SetTop(frame, hr.Y - 1);
                sizeText.Text = (isWindow ? "Fenêtre   " : "") + r.Width + " × " + r.Height;
                sizeTag.Visibility = Visibility.Visible;
                sizeTag.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double ty = hr.Y - sizeTag.DesiredSize.Height - 6;
                if (ty < 4) ty = hr.Y + 6;
                Canvas.SetLeft(sizeTag, Math.Max(4, Math.Min(hr.X, w - sizeTag.DesiredSize.Width - 4)));
                Canvas.SetTop(sizeTag, ty);
            }
            else
            {
                veil.Data = full;
                frame.Visibility = Visibility.Collapsed;
                sizeTag.Visibility = Visibility.Collapsed;
            }
            bool showLines = cursorPx.X >= 0 && !isWindow;
            hLine.Visibility = vLine.Visibility = showLines ? Visibility.Visible : Visibility.Collapsed;
            if (showLines)
            {
                double cx = Math.Round(cursorPx.X * s) + 0.5, cy = Math.Round(cursorPx.Y * s) + 0.5;
                hLine.X1 = 0; hLine.X2 = w; hLine.Y1 = hLine.Y2 = cy;
                vLine.Y1 = 0; vLine.Y2 = h; vLine.X1 = vLine.X2 = cx;
            }
            hint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var hs = hintScreen.Width > 0 ? hintScreen : new DRect(0, 0, pxW, pxH);
            Canvas.SetLeft(hint, (hs.X + hs.Width / 2.0) * s - hint.DesiredSize.Width / 2);
            double top = hs.Y * s + 26;
            // l'aide s'efface vers le bas si la zone choisie passe dessous
            if (hole.HasValue && hole.Value.Y * s < top + hint.DesiredSize.Height + 10 && hole.Value.Bottom * s > top) top = (hs.Y + hs.Height) * s - hint.DesiredSize.Height - 34;
            Canvas.SetTop(hint, top);
        }
    }

    /// <summary>Fenêtre plein bureau (tous les écrans) pour choisir la zone à capturer.</summary>
    public class CaptureOverlay : Window
    {
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);

        readonly Frozen fr;
        readonly Action<DRect?> done;
        readonly SelectionCanvas canvas;
        bool finished, dragging, moved;
        Point startPx;
        DRect? hover;

        public CaptureOverlay(Frozen fr, Action<DRect?> done)
        {
            this.fr = fr; this.done = done;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; Topmost = true; ShowInTaskbar = false;
            Background = Brushes.Black; Cursor = Cursors.Cross; Title = "Capture";
            var hb = fr.Image.GetHbitmap();
            BitmapSource src;
            try { src = Imaging.CreateBitmapSourceFromHBitmap(hb, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); }
            finally { DeleteObject(hb); }
            src.Freeze();
            canvas = new SelectionCanvas(src, fr.Image.Width, fr.Image.Height, ScreenAt(new Point(fr.Image.Width / 2.0, fr.Image.Height / 2.0)));
            Content = canvas;

            // position exacte en pixels sur tout le bureau virtuel
            double k = 1;
            try { using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96.0; } catch { }
            Left = fr.Virtual.X / k; Top = fr.Virtual.Y / k; Width = fr.Virtual.Width / k; Height = fr.Virtual.Height / k;
            SourceInitialized += (s, e) => SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), fr.Virtual.X, fr.Virtual.Y, fr.Virtual.Width, fr.Virtual.Height, 0x0040);
            Loaded += (s, e) =>
            {
                Activate(); Focus();
                var cur = System.Windows.Forms.Cursor.Position;
                var p = new Point(cur.X - fr.Virtual.X, cur.Y - fr.Virtual.Y);
                canvas.SetHintScreen(ScreenAt(p));
                UpdateHover(p);
            };
            Deactivated += (s, e) => { if (!finished) Dispatcher.BeginInvoke(new Action(() => { if (!finished) Activate(); })); };
            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) Finish(null);
                else if (e.Key == Key.Enter)
                {
                    var cur = System.Windows.Forms.Cursor.Position;
                    Finish(ScreenAt(new Point(cur.X - fr.Virtual.X, cur.Y - fr.Virtual.Y)));
                }
            };
            MouseRightButtonDown += (s, e) => Finish(null);
            MouseLeftButtonDown += (s, e) => { startPx = ToPx(e.GetPosition(this)); dragging = true; moved = false; CaptureMouse(); };
            MouseMove += (s, e) =>
            {
                var p = ToPx(e.GetPosition(this));
                canvas.SetCursor(p);
                canvas.SetHintScreen(ScreenAt(p));
                if (dragging)
                {
                    if (!moved && (Math.Abs(p.X - startPx.X) > 4 || Math.Abs(p.Y - startPx.Y) > 4)) moved = true;
                    if (moved) canvas.SetHole(RectOf(startPx, p), false);
                }
                else UpdateHover(p);
            };
            MouseLeftButtonUp += (s, e) =>
            {
                if (!dragging) return;
                dragging = false; ReleaseMouseCapture();
                var p = ToPx(e.GetPosition(this));
                if (moved)
                {
                    var r = RectOf(startPx, p);
                    if (r.Width >= 3 && r.Height >= 3) Finish(r); else { moved = false; UpdateHover(p); }
                }
                else Finish(hover ?? ScreenAt(p));
            };
        }

        Point ToPx(Point dip)
        {
            double s = canvas.ActualWidth > 0 ? fr.Image.Width / canvas.ActualWidth : 1;
            return new Point(Math.Max(0, Math.Min(fr.Image.Width, dip.X * s)), Math.Max(0, Math.Min(fr.Image.Height, dip.Y * s)));
        }

        static DRect RectOf(Point a, Point b)
        {
            int x1 = (int)Math.Floor(Math.Min(a.X, b.X)), y1 = (int)Math.Floor(Math.Min(a.Y, b.Y));
            int x2 = (int)Math.Ceiling(Math.Max(a.X, b.X)), y2 = (int)Math.Ceiling(Math.Max(a.Y, b.Y));
            return new DRect(x1, y1, x2 - x1, y2 - y1);
        }

        DRect ScreenAt(Point p)
        {
            foreach (var r in fr.Screens) if (r.Contains((int)p.X, (int)p.Y)) return r;
            return fr.Screens.Count > 0 ? fr.Screens[0] : new DRect(0, 0, fr.Image.Width, fr.Image.Height);
        }

        void UpdateHover(Point p)
        {
            var w = fr.Windows.FirstOrDefault(r => r.Contains((int)p.X, (int)p.Y));
            hover = w.Width > 0 ? (DRect?)w : null;
            canvas.SetCursor(p);
            canvas.SetHole(hover, hover != null);
        }

        void Finish(DRect? r)
        {
            if (finished) return;
            finished = true;
            Close();
            done(r);
        }

        // ---------- rendu hors écran (vérification) ----------

        /// <summary>--capture-overlay-render f.png : dessine la sélection sur une image d'exemple (rien ne s'ouvre).</summary>
        public static void RenderDemo(string outFile, bool window)
        {
            int W = 1920, H = 1080;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x1E, 0x3A, 0x5F), Color.FromRgb(0x4C, 0x1D, 0x95), 35), null, new Rect(0, 0, W, H));
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0xF3, 0xF4, 0xF6)), null, new Rect(220, 140, 900, 620), 8, 8);
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB)), null, new Rect(220, 140, 900, 44));
                for (int i = 0; i < 9; i++) dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xD1, 0xD5, 0xDB)), null, new Rect(260, 220 + i * 52, 560 - (i % 3) * 120, 18));
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0x31, 0x33, 0x38)), null, new Rect(1180, 300, 560, 640), 8, 8);
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x58, 0x65, 0xF2)), null, new Rect(1180, 300, 560, 40));
            }
            var bg = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
            bg.Render(dv); bg.Freeze();
            if (outFile.EndsWith("vignette.png"))
            {
                var host = new Grid { Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x2D, 0x31)) };
                var card = CapturePopup.Card(bg, CapturePopup.TitleText("Capture copiée"), CapturePopup.SubText("Colle-la (Ctrl+V) dans Discord ou ailleurs"));
                card.Margin = new Thickness(18);
                host.Children.Add(card);
                host.Measure(new Size(416, 120)); host.Arrange(new Rect(0, 0, 416, 120)); host.UpdateLayout();
                var pr = new RenderTargetBitmap(416, 120, 96, 96, PixelFormats.Pbgra32);
                pr.Render(host);
                var pe = new PngBitmapEncoder(); pe.Frames.Add(BitmapFrame.Create(pr));
                using (var f = System.IO.File.Create(outFile)) pe.Save(f);
                return;
            }
            var c = new SelectionCanvas(bg, W, H, new DRect(0, 0, W, H));
            if (window) { c.SetCursor(new Point(600, 400)); c.SetHole(new DRect(220, 140, 900, 620), true); }
            else { c.SetCursor(new Point(1500, 760)); c.SetHole(new DRect(1240, 420, 260, 340), false); }
            int ow = 1240, oh = 698;
            c.Measure(new Size(ow, oh)); c.Arrange(new Rect(0, 0, ow, oh)); c.UpdateLayout();
            var rt = new RenderTargetBitmap(ow, oh, 96, 96, PixelFormats.Pbgra32);
            rt.Render(c);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rt));
            using (var f = System.IO.File.Create(outFile)) enc.Save(f);
        }
    }

    /// <summary>Petite vignette en bas à droite après une capture au raccourci (ne prend pas le focus).</summary>
    public class CapturePopup : Window
    {
        static CapturePopup currentPopup;
        readonly TextBlock title, sub;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.5) };

        public static Border Card(BitmapSource thumb, TextBlock title, TextBlock sub)
        {
            var dp = new DockPanel();
            var img = new Border { Width = 96, Height = 60, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 14, 0), ClipToBounds = true,
                Background = new ImageBrush(thumb) { Stretch = Stretch.UniformToFill } };
            dp.Children.Add(img);
            var st = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            st.Children.Add(title); st.Children.Add(sub);
            dp.Children.Add(st);
            return new Border { Child = dp, CornerRadius = new CornerRadius(14), Padding = new Thickness(12), Width = 380,
                Background = new SolidColorBrush(Color.FromRgb(0x14, 0x19, 0x2A)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x50, 0x22, 0xD3, 0xEE)), BorderThickness = new Thickness(1),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 0, Opacity = 0.5 } };
        }

        public static TextBlock TitleText(string t) { return new TextBlock { Text = t, Foreground = Brushes.White, FontSize = 14, FontWeight = FontWeights.SemiBold }; }
        public static TextBlock SubText(string t) { return new TextBlock { Text = t, Foreground = new SolidColorBrush(Color.FromRgb(0xA5, 0xAE, 0xC0)), FontSize = 12, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap }; }

        CapturePopup(string path, string t, string s)
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true;
            ShowInTaskbar = false; ShowActivated = false; SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize;
            title = TitleText(t); sub = SubText(s);
            BitmapSource thumb = null;
            try { thumb = Capture.LoadImage(path, 200); } catch { }
            var card = Card(thumb, title, sub);
            card.Margin = new Thickness(18);
            card.Cursor = Cursors.Hand;
            card.ToolTip = path != null && path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "Annoter la capture" : "Ouvrir les captures";
            card.MouseLeftButtonUp += (o, e) =>
            {
                Close();
                if (path != null && System.IO.File.Exists(path) && path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) CaptureApp.Annotate.Open(path);
                else ColisModule.OpenCapture();
            };
            Content = card;
            Loaded += (o, e) =>
            {
                var wa = SystemParameters.WorkArea;
                Left = wa.Right - ActualWidth; Top = wa.Bottom - ActualHeight;
            };
            timer.Tick += (o, e) => { timer.Stop(); if (IsMouseOver) { timer.Start(); return; } Close(); };
            Closed += (o, e) => { timer.Stop(); if (currentPopup == this) currentPopup = null; };
            timer.Start();
        }

        public static CapturePopup Show(string path, string t, string s)
        {
            if (currentPopup != null) try { currentPopup.Close(); } catch { }
            var p = new CapturePopup(path, t, s);
            currentPopup = p;
            p.Show();
            return p;
        }

        public void Update(string t, string s)
        {
            title.Text = t; sub.Text = s;
            timer.Stop(); timer.Start();
            if (!IsVisible) try { Show(); } catch { }
        }
    }
}
