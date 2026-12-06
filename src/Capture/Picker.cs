using System;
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
using DColor = System.Drawing.Color;

namespace MyDashboard.CaptureApp
{
    /// <summary>Pipette, loupe et règle : une couche plein écran posée sur une photo figée de l'écran.
    /// Clic = copier la couleur sous la souris · glisser = mesurer (pixels) · flèches = bouger d'un pixel · Échap = fermer.</summary>
    public class Picker : Window
    {
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);

        public static event Action<string> Picked;    // couleur copiée (#RRGGBB)
        static bool open;

        const int Zoom = 8, Span = 21;                // loupe : 21 × 21 pixels grossis 8 fois
        readonly ColisApp.Frozen fr;
        readonly Action closed;
        readonly Canvas root = new Canvas();
        readonly Canvas lens = new Canvas { Width = Zoom * Span, Height = Zoom * Span, ClipToBounds = true };
        readonly Image lensImg;
        readonly TranslateTransform lensMove = new TranslateTransform();
        readonly Border lensBox, swatch = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, 255, 255, 255)) };
        readonly TextBlock hex = new TextBlock { Foreground = Brushes.White, FontSize = 15, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Consolas") };
        readonly TextBlock rgb = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(0xA5, 0xAE, 0xC0)), FontSize = 11.5, FontFamily = new FontFamily("Consolas") };
        readonly TextBlock pos = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(0x7C, 0x86, 0x9C)), FontSize = 11 };
        readonly Line ruler = new Line { Stroke = new SolidColorBrush(Color.FromRgb(0x22, 0xD3, 0xEE)), StrokeThickness = 2, Visibility = Visibility.Collapsed };
        readonly Rectangle box = new Rectangle { Stroke = new SolidColorBrush(Color.FromArgb(0xC0, 0x22, 0xD3, 0xEE)), StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 4, 3 }, Fill = new SolidColorBrush(Color.FromArgb(0x18, 0x22, 0xD3, 0xEE)), Visibility = Visibility.Collapsed };
        readonly Border measure;
        readonly TextBlock measureText = new TextBlock { Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeights.SemiBold };
        bool finished, dragging, moved;
        Point startPx, curPx;

        /// <summary>Ouvre la pipette. fromPage : MyDashboard est caché le temps de choisir.</summary>
        public static void Open(bool fromPage)
        {
            if (open) return;
            var shell = Shell.Current;
            if (shell == null || shell.Still) return;
            open = true;
            bool hide = fromPage && shell.IsVisible && shell.WindowState != WindowState.Minimized;
            if (hide) shell.Hide();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(hide ? 280 : 30) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                ColisApp.Frozen f = null;
                Action back = () => { open = false; if (hide) { shell.Show(); shell.Activate(); } };
                try { f = ColisApp.Capture.Grab(); new Picker(f, () => { f.Dispose(); back(); }).Show(); }
                catch (Exception ex) { if (f != null) f.Dispose(); back(); MessageBox.Show("La pipette n'a pas pu s'ouvrir :\n\n" + ex.Message, "Capture"); }
            };
            t.Start();
        }

        Picker(ColisApp.Frozen fr, Action closed)
        {
            this.fr = fr; this.closed = closed;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; Topmost = true; ShowInTaskbar = false;
            Background = Brushes.Black; Cursor = Cursors.Cross; Title = "Pipette";
            var hb = fr.Image.GetHbitmap();
            BitmapSource src;
            try { src = Imaging.CreateBitmapSourceFromHBitmap(hb, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); }
            finally { DeleteObject(hb); }
            src.Freeze();

            double k = 1;
            try { using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96.0; } catch { }
            Left = fr.Virtual.X / k; Top = fr.Virtual.Y / k; Width = fr.Virtual.Width / k; Height = fr.Virtual.Height / k;

            var bg = new Image { Source = src, Stretch = Stretch.Fill, Width = Width, Height = Height };
            RenderOptions.SetBitmapScalingMode(bg, BitmapScalingMode.NearestNeighbor);
            root.Children.Add(bg);
            root.Children.Add(box);
            root.Children.Add(ruler);

            // loupe
            lensImg = new Image { Source = src, Stretch = Stretch.Fill, Width = fr.Image.Width, Height = fr.Image.Height };
            RenderOptions.SetBitmapScalingMode(lensImg, BitmapScalingMode.NearestNeighbor);
            var tg = new TransformGroup(); tg.Children.Add(new ScaleTransform(Zoom, Zoom)); tg.Children.Add(lensMove);
            lensImg.RenderTransform = tg;
            lens.Children.Add(lensImg);
            var center = new Rectangle { Width = Zoom + 2, Height = Zoom + 2, Stroke = Brushes.White, StrokeThickness = 1.5 };
            Canvas.SetLeft(center, Zoom * (Span / 2) - 1); Canvas.SetTop(center, Zoom * (Span / 2) - 1);
            lens.Children.Add(center);
            var center2 = new Rectangle { Width = Zoom + 4, Height = Zoom + 4, Stroke = Brushes.Black, StrokeThickness = 1, Opacity = 0.6 };
            Canvas.SetLeft(center2, Zoom * (Span / 2) - 2); Canvas.SetTop(center2, Zoom * (Span / 2) - 2);
            lens.Children.Add(center2);
            var info = new DockPanel { Margin = new Thickness(10, 8, 10, 9) };
            DockPanel.SetDock(swatch, Dock.Left); swatch.Margin = new Thickness(0, 0, 10, 0); swatch.VerticalAlignment = VerticalAlignment.Center;
            info.Children.Add(swatch);
            var txt = new StackPanel(); txt.Children.Add(hex); txt.Children.Add(rgb); txt.Children.Add(pos);
            info.Children.Add(txt);
            var lensStack = new StackPanel();
            lensStack.Children.Add(new Border { Child = lens, CornerRadius = new CornerRadius(10, 10, 0, 0), ClipToBounds = true });
            lensStack.Children.Add(info);
            var hint = new TextBlock { Text = "Clic : copier · Glisser : mesurer\nFlèches : 1 px (Maj : 10) · Échap", TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0x7C, 0x86, 0x9C)), FontSize = 10.5, Margin = new Thickness(10, 0, 10, 8) };
            lensStack.Children.Add(hint);
            lensBox = new Border { Child = lensStack, Width = Zoom * Span + 2, CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x70, 0x22, 0xD3, 0xEE)), Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x14, 0x19, 0x2A)), IsHitTestVisible = false,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 0, Opacity = 0.6 } };
            root.Children.Add(lensBox);

            measure = new Border { Child = measureText, CornerRadius = new CornerRadius(7), Padding = new Thickness(9, 4, 9, 5), Background = new SolidColorBrush(Color.FromArgb(0xE8, 0x0E, 0x74, 0x90)), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            root.Children.Add(measure);
            Content = root;

            SourceInitialized += (s, e) => SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), fr.Virtual.X, fr.Virtual.Y, fr.Virtual.Width, fr.Virtual.Height, 0x0040);
            Loaded += (s, e) =>
            {
                Activate(); Focus();
                var cur = System.Windows.Forms.Cursor.Position;
                Update(new Point(cur.X - fr.Virtual.X, cur.Y - fr.Virtual.Y));
            };
            Deactivated += (s, e) => { if (!finished) Dispatcher.BeginInvoke(new Action(() => { if (!finished) Activate(); })); };
            KeyDown += (s, e) =>
            {
                int step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 10 : 1;
                int dx = e.Key == Key.Left ? -step : e.Key == Key.Right ? step : 0, dy = e.Key == Key.Up ? -step : e.Key == Key.Down ? step : 0;
                if (e.Key == Key.Escape) Finish(null);
                else if (e.Key == Key.Enter || e.Key == Key.Space) Finish(curPx);
                else if (dx != 0 || dy != 0)
                {
                    var c = System.Windows.Forms.Cursor.Position;
                    SetCursorPos(c.X + dx, c.Y + dy);
                    Update(new Point(c.X + dx - fr.Virtual.X, c.Y + dy - fr.Virtual.Y));
                    e.Handled = true;
                }
            };
            MouseRightButtonDown += (s, e) => Finish(null);
            MouseLeftButtonDown += (s, e) => { startPx = ToPx(e.GetPosition(this)); dragging = true; moved = false; CaptureMouse(); };
            MouseMove += (s, e) =>
            {
                var p = ToPx(e.GetPosition(this));
                if (dragging && !moved && (Math.Abs(p.X - startPx.X) > 3 || Math.Abs(p.Y - startPx.Y) > 3)) moved = true;
                Update(p);
            };
            MouseLeftButtonUp += (s, e) =>
            {
                if (!dragging) return;
                dragging = false; ReleaseMouseCapture();
                if (!moved) Finish(ToPx(e.GetPosition(this)));
                // après une mesure, elle reste affichée jusqu'au prochain clic
            };
        }

        double Scale { get { return root.ActualWidth > 0 ? fr.Image.Width / root.ActualWidth : 1; } }

        Point ToPx(Point dip)
        {
            double s = Scale;
            return new Point(Math.Max(0, Math.Min(fr.Image.Width - 1, Math.Floor(dip.X * s))), Math.Max(0, Math.Min(fr.Image.Height - 1, Math.Floor(dip.Y * s))));
        }

        public static string Hex(DColor c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        void Update(Point px)
        {
            curPx = px;
            int x = (int)px.X, y = (int)px.Y;
            if (x < 0 || y < 0 || x >= fr.Image.Width || y >= fr.Image.Height) return;
            var c = fr.Image.GetPixel(x, y);
            hex.Text = Hex(c);
            rgb.Text = "rgb(" + c.R + ", " + c.G + ", " + c.B + ")";
            pos.Text = "x " + x + "  ·  y " + y;
            swatch.Background = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
            lensMove.X = Zoom * (Span / 2) - x * Zoom;
            lensMove.Y = Zoom * (Span / 2) - y * Zoom;

            double s = Scale;
            double cx = (x + 0.5) / s, cy = (y + 0.5) / s;
            lensBox.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double lw = lensBox.DesiredSize.Width, lh = lensBox.DesiredSize.Height;
            double lx = cx + 26, ly = cy + 26;
            if (lx + lw > root.ActualWidth - 4) lx = cx - 26 - lw;
            if (ly + lh > root.ActualHeight - 4) ly = cy - 26 - lh;
            Canvas.SetLeft(lensBox, Math.Max(4, lx)); Canvas.SetTop(lensBox, Math.Max(4, ly));

            if (dragging && moved)
            {
                double sx = (startPx.X + 0.5) / s, sy = (startPx.Y + 0.5) / s;
                ruler.X1 = sx; ruler.Y1 = sy; ruler.X2 = cx; ruler.Y2 = cy; ruler.Visibility = Visibility.Visible;
                Canvas.SetLeft(box, Math.Min(sx, cx)); Canvas.SetTop(box, Math.Min(sy, cy));
                box.Width = Math.Abs(cx - sx); box.Height = Math.Abs(cy - sy); box.Visibility = Visibility.Visible;
                int w = (int)Math.Abs(px.X - startPx.X) + 1, h = (int)Math.Abs(px.Y - startPx.Y) + 1;
                double len = Math.Sqrt((px.X - startPx.X) * (px.X - startPx.X) + (px.Y - startPx.Y) * (px.Y - startPx.Y));
                measureText.Text = w + " × " + h + " px   ·   " + len.ToString("0") + " px" + (Math.Abs(px.X - startPx.X) > 0.5 ? "   ·   " + (Math.Atan2(-(px.Y - startPx.Y), px.X - startPx.X) * 180 / Math.PI).ToString("0") + "°" : "");
                measure.Visibility = Visibility.Visible;
                measure.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(measure, (sx + cx) / 2 - measure.DesiredSize.Width / 2);
                Canvas.SetTop(measure, Math.Min(sy, cy) - measure.DesiredSize.Height - 6 < 0 ? Math.Max(sy, cy) + 6 : Math.Min(sy, cy) - measure.DesiredSize.Height - 6);
            }
            else if (dragging)
            {
                ruler.Visibility = Visibility.Collapsed; box.Visibility = Visibility.Collapsed; measure.Visibility = Visibility.Collapsed;
            }
        }

        void Finish(Point? px)
        {
            if (finished) return;
            finished = true;
            string h = null;
            if (px != null)
            {
                var c = fr.Image.GetPixel((int)px.Value.X, (int)px.Value.Y);
                h = Hex(c);
                Remember(h);
                try { Clipboard.SetText(h); } catch { }
            }
            Close();
            closed();
            if (h != null)
            {
                var c = FromHex(h);
                Capturer.Popup(null, "Couleur " + h + " copiée", "rgb(" + c.R + ", " + c.G + ", " + c.B + ")  ·  colle-la avec Ctrl+V");
                var ev = Picked; if (ev != null) ev(h);
            }
        }

        /// <summary>Rendu de vérification : la pipette sur un faux écran, avec une mesure en cours (rien ne s'ouvre).</summary>
        public static BitmapSource RenderDemo(int w, int h)
        {
            var bmp = new System.Drawing.Bitmap(w, h);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.Clear(DColor.FromArgb(0x0F, 0x17, 0x2A));
                g.FillRectangle(new System.Drawing.SolidBrush(DColor.FromArgb(0x1E, 0x29, 0x3B)), 60, 50, 560, 380);
                g.FillRectangle(new System.Drawing.SolidBrush(DColor.FromArgb(0x33, 0x41, 0x55)), 60, 50, 560, 34);
                var cols = new[] { DColor.FromArgb(0xE1, 0x1D, 0x48), DColor.FromArgb(0x22, 0xD3, 0xEE), DColor.FromArgb(0xFB, 0xBF, 0x24), DColor.FromArgb(0x34, 0xD3, 0x99), DColor.FromArgb(0x7C, 0x3A, 0xED) };
                for (int i = 0; i < cols.Length; i++) g.FillRectangle(new System.Drawing.SolidBrush(cols[i]), 100 + i * 96, 130, 80, 80);
                using (var f = new System.Drawing.Font("Segoe UI", 18)) g.DrawString("Bouton", f, System.Drawing.Brushes.White, 110, 260);
                g.FillRectangle(new System.Drawing.SolidBrush(DColor.FromArgb(0xE1, 0x1D, 0x48)), 100, 300, 180, 44);
            }
            var fr = new ColisApp.Frozen { Virtual = new System.Drawing.Rectangle(0, 0, w, h), Image = bmp };
            var p = new Picker(fr, () => { });
            var root = p.root;
            p.Content = null;
            root.Width = w; root.Height = h;
            root.Measure(new Size(w, h)); root.Arrange(new Rect(0, 0, w, h)); root.UpdateLayout();
            p.startPx = new Point(100, 300); p.dragging = true; p.moved = true;
            p.Update(new Point(279, 343));
            root.UpdateLayout();
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(root);
            rtb.Freeze();
            p.Close();
            fr.Dispose();
            return rtb;
        }

        public static void Remember(string h)
        {
            var s = CapSettings.Get();
            s.Colors.RemoveAll(x => string.Equals(x, h, StringComparison.OrdinalIgnoreCase));
            s.Colors.Insert(0, h);
            if (s.Colors.Count > 16) s.Colors.RemoveRange(16, s.Colors.Count - 16);
            s.Save();
        }

        public static Color FromHex(string h)
        {
            try { return (Color)ColorConverter.ConvertFromString(h); } catch { return Colors.Black; }
        }

        public static string Hsl(Color c)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), l = (max + min) / 2, h = 0, s = 0;
            if (max != min)
            {
                double d = max - min;
                s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
                h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
                h *= 60;
            }
            return "hsl(" + Math.Round(h) + ", " + Math.Round(s * 100) + "%, " + Math.Round(l * 100) + "%)";
        }
    }
}
