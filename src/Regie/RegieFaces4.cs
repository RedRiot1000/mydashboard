using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace MyDashboard.RegieApp
{
    /// <summary>Une ligne de la liste à cocher.</summary>
    public class TodoLine { public bool Done; public string Text; }

    /// <summary>Le diaporama d'un dossier et la liste à cocher.</summary>
    public partial class RegieBoard
    {
        // ---------------------------------------------------------------- diaporama

        static readonly string[] SlideTypes = { ".jpg", ".jpeg", ".png", ".bmp", ".webp", ".jfif" };

        /// <summary>Les images d'un dossier (pas de ses sous-dossiers), par nom.</summary>
        public static List<string> Slides(string folder)
        {
            try { return Directory.Exists(folder) ? Directory.EnumerateFiles(folder).Where(x => SlideTypes.Contains(Path.GetExtension(x).ToLowerInvariant())).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).Take(3000).ToList() : new List<string>(); }
            catch { return new List<string>(); }
        }

        static ImageSource Slide(string path)
        {
            try
            {
                if (new FileInfo(path).Length > 60 * 1024 * 1024) return null;
                int wide = BitmapDecoder.Create(new Uri(path), BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0].PixelWidth;
                var bmp = new BitmapImage();
                bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (wide > 1600) bmp.DecodePixelWidth = 1600;
                bmp.UriSource = new Uri(path); bmp.EndInit(); bmp.Freeze();
                return bmp;
            }
            catch { return null; }
        }

        class SlidePick { public List<string> Files; public int At; public ImageSource Img; }

        /// <summary>Choisit et lit l'image suivante (hors du fil de l'écran). Une image abîmée est sautée.</summary>
        static SlidePick NextSlide(string folder, List<string> known, int at, bool mix)
        {
            var r = new SlidePick { Files = known ?? Slides(folder), At = at };
            for (int tries = 0; tries < 5 && r.Img == null && r.Files.Count > 0; tries++)
            {
                if (!mix) r.At = (r.At + 1) % r.Files.Count;
                else { int p; lock (luckDice) p = luckDice.Next(r.Files.Count); r.At = p == r.At ? (p + 1) % r.Files.Count : p; }
                r.Img = Slide(r.Files[r.At]);
            }
            return r;
        }

        static ImageSource DemoSlide()
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x2B, 0x1B, 0x5A), Color.FromRgb(0xFF, 0x8E, 0x6B), 90), null, new Rect(0, 0, 640, 400));
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xFF, 0xE0, 0xA0)), null, new Point(420, 230), 46, 46);
                for (int k = 0; k < 3; k++)
                {
                    var g = new StreamGeometry();
                    using (var c = g.Open())
                    {
                        c.BeginFigure(new Point(0, 400), true, true);
                        for (int x = 0; x <= 640; x += 20) c.LineTo(new Point(x, 250 + k * 45 + 34 * Math.Sin(x * .012 + k * 2) + 14 * Math.Sin(x * .04 + k)), true, true);
                        c.LineTo(new Point(640, 400), true, true);
                    }
                    dc.DrawGeometry(new SolidColorBrush(Color.FromRgb((byte)(0x5A - k * 24), (byte)(0x33 - k * 12), (byte)(0x66 - k * 22))), null, g);
                }
            }
            var rt = new RenderTargetBitmap(640, 400, 96, 96, PixelFormats.Pbgra32);
            rt.Render(dv); rt.Freeze();
            return rt;
        }

        Widget BuildSlides(BlockPlace b)
        {
            string folder = Widgets.Get(b, "dos");
            var fit = Widgets.Get(b, "cadr") == "1" ? Stretch.Uniform : Stretch.UniformToFill;
            var back = new Image { Stretch = fit, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var front = new Image { Stretch = fit, Opacity = 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(back, BitmapScalingMode.HighQuality); RenderOptions.SetBitmapScalingMode(front, BitmapScalingMode.HighQuality);
            var note = Hint(folder.Length == 0 ? "Roue dentée : choisis un dossier d'images" : "");
            var g = new Grid { Background = Brushes.Transparent };
            g.Children.Add(note); g.Children.Add(back); g.Children.Add(front);
            string how = Allure(b); double round = how == "pola" ? 2 : 12;
            g.SizeChanged += (s, e) => g.Clip = new RectangleGeometry(new Rect(0, 0, g.ActualWidth, g.ActualHeight), round, round);
            var slide = new TranslateTransform(); var zoom = new ScaleTransform(1, 1); var drift = new TranslateTransform();
            if (how == "glis") front.RenderTransform = slide;
            if (how == "zoom")
            {
                // l'image avance et dérive tout doucement
                var both = new TransformGroup(); both.Children.Add(zoom); both.Children.Add(drift);
                foreach (var x in new[] { back, front }) { x.RenderTransformOrigin = new Point(.5, .5); x.RenderTransform = both; }
                Action pan = () => { double t = Time_; zoom.ScaleX = zoom.ScaleY = 1.12 + .08 * Math.Sin(t * .16); drift.X = g.ActualWidth * .035 * Math.Sin(t * .11); drift.Y = g.ActualHeight * .035 * Math.Cos(t * .13); };
                pan(); Live(g, pan);
            }
            List<string> files = null;
            int at = -1; bool busy = false;
            DateTime shown = DateTime.MinValue, listed = DateTime.MinValue;
            Action<ImageSource> show = img =>
            {
                note.Visibility = Visibility.Collapsed;
                if (still) { back.Source = img; return; }
                front.BeginAnimation(OpacityProperty, null);
                if (front.Source != null) back.Source = front.Source;   // clic pendant le fondu : il repart de la dernière image
                front.Source = img; front.Opacity = 0;
                if (how == "glis" && config.Motion != "0")
                {
                    front.Opacity = 1;
                    var sl = new DoubleAnimation(g.ActualWidth, 0, TimeSpan.FromMilliseconds(650)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } }; Timeline.SetDesiredFrameRate(sl, 40);
                    sl.Completed += (s, e) => { if (front.Source != img) return; back.Source = img; front.Opacity = 0; front.Source = null; };
                    slide.BeginAnimation(TranslateTransform.XProperty, sl);
                    return;
                }
                var a = new DoubleAnimation(1, TimeSpan.FromMilliseconds(700)); Timeline.SetDesiredFrameRate(a, 30);
                a.Completed += (s, e) => { if (front.Source != img) return; back.Source = img; front.BeginAnimation(OpacityProperty, null); front.Opacity = 0; front.Source = null; };
                front.BeginAnimation(OpacityProperty, a);
            };
            Action next = () =>
            {
                if (busy || folder.Length == 0) return;
                busy = true;
                bool fresh = files == null || (DateTime.Now - listed).TotalMinutes > 5, mix = Widgets.Get(b, "ord") != "nom";   // des photos ajoutées au dossier arrivent toutes seules
                var known = fresh ? null : files;
                int from = at;
                Task.Run(() => NextSlide(folder, known, from, mix)).ContinueWith(t => Ui_(() =>
                {
                    busy = false; shown = DateTime.Now;
                    if (t.IsFaulted) return;
                    if (fresh) listed = DateTime.Now;
                    files = t.Result.Files; at = t.Result.At;
                    if (t.Result.Img != null) show(t.Result.Img);
                    else if (back.Source == null) { note.Text = "Aucune image lisible dans ce dossier"; note.Visibility = Visibility.Visible; }
                }));
            };
            if (folder.Length > 0) { g.Cursor = Cursors.Hand; g.ToolTip = "Clic : image suivante"; }
            g.MouseLeftButtonUp += (s, e) => { if (still || editing || folder.Length == 0) return; e.Handled = true; next(); };
            FrameworkElement view = g;
            if (how == "pola")
            {
                var frame = new Border { Child = g, Background = new LinearGradientBrush(Colors.White, Color.FromRgb(0xEC, 0xEE, 0xF2), 70), Padding = new Thickness(9, 9, 9, 30), CornerRadius = new CornerRadius(4), RenderTransformOrigin = new Point(.5, .5), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 4, Opacity = .45 } };
                var lean = new RotateTransform(-2.2); frame.RenderTransform = lean;
                var room = new Grid(); room.Children.Add(frame); room.SizeChanged += (s, e) => { double m = Math.Min(room.ActualWidth, room.ActualHeight) * .06; frame.Margin = new Thickness(m); };
                Live(room, () => lean.Angle = -2.2 + 1.1 * Math.Sin(Time_ * .9)); view = room;
            }
            var wd = new Widget { Place = b, View = view };
            wd.Tick = () => { if (g.IsVisible && (DateTime.Now - shown).TotalSeconds >= Int(b, "t", 30)) next(); };
            if (still) wd.Demo = () => show(DemoSlide());
            return wd;
        }

        // ---------------------------------------------------------------- liste à cocher

        public static List<TodoLine> ParseTodo(string s)
        {
            return (s ?? "").Split('\n').Where(x => x.Length > 2 && x[1] == '|' && x.Substring(2).Trim().Length > 0).Select(x => new TodoLine { Done = x[0] == '1', Text = x.Substring(2).Trim() }).Take(40).ToList();
        }
        public static string FormatTodo(IEnumerable<TodoLine> l) { return string.Join("\n", l.Select(x => (x.Done ? "1|" : "0|") + x.Text.Replace('\n', ' ').Replace('\r', ' '))); }

        Widget BuildTodo(BlockPlace b)
        {
            var items = ParseTodo(Widgets.Get(b, "li"));
            var rows = new StackPanel();
            var scroll = new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var head = Ui.Label(Widgets.Get(b, "nom").Length > 0 ? Widgets.Get(b, "nom") : "À faire", 13.5, Ui.Text, FontWeights.SemiBold);
            head.TextTrimming = TextTrimming.CharacterEllipsis;
            var count = Ui.Label("", 11.5, Ui.Dim, FontWeights.SemiBold);
            count.VerticalAlignment = VerticalAlignment.Center; count.Cursor = Cursors.Hand; count.ToolTip = "Clic : enlever ce qui est coché";
            string how = Allure(b);
            Face bar = null;
            bar = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                if (how == "ann") { DrawTodoRing(dc, w, h, ink, f.Level, count.Text); return; }
                dc.DrawRoundedRectangle(ink.Rail, null, new Rect(0, 0, w, h), h / 2, h / 2);
                if (f.Level > .01) dc.DrawRoundedRectangle(new LinearGradientBrush(ink.A, ink.B, 0), null, new Rect(0, 0, Math.Max(h, w * f.Level), h), h / 2, h / 2);
                if (how == "pas" && f.Level > .01) Fx.Shine(dc, Fx.Box(new Rect(0, 0, w * f.Level, h), h / 2), new Rect(0, 0, w, h), Time_, .7, 3);
            }) { Height = how == "ann" ? 78 : 6, Margin = new Thickness(0, 7, 0, 7) };
            var add = SmallBox(double.NaN, "Écris une chose à faire, puis Entrée");
            add.Margin = new Thickness(0, 6, 0, 0); add.MaxLength = 120; OnCard(add, b);
            var addRow = Hinted(add, "+ À faire, puis Entrée");
            add.PreviewMouseLeftButtonDown += (s, e) => WantKeyboard();
            var dock = new DockPanel();
            var top = new DockPanel();
            DockPanel.SetDock(count, Dock.Right); top.Children.Add(count); top.Children.Add(head);
            DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(bar, Dock.Top); DockPanel.SetDock(addRow, Dock.Bottom);
            dock.Children.Add(top); dock.Children.Add(bar); dock.Children.Add(addRow); dock.Children.Add(scroll);
            var view = Shell_(dock, 12);
            view.SizeChanged += (s, e) => addRow.Visibility = view.ActualHeight >= 120 ? Visibility.Visible : Visibility.Collapsed;
            if (how == "ann" || how == "pas") Live(bar);
            Widget wd = null;
            Action render = null;
            Action keep = () => { b.Opt["li"] = FormatTodo(items); SaveWidgets(); render(); };
            render = () =>
            {
                int done = items.Count(x => x.Done);
                count.Text = items.Count == 0 ? "" : done + " / " + items.Count;
                bar.Go(items.Count == 0 ? 0 : done / (double)items.Count, still);
                rows.Children.Clear();
                if (items.Count == 0) { var none = Hint("Rien à faire pour l'instant"); none.Margin = new Thickness(0, 8, 0, 8); rows.Children.Add(none); }
                foreach (var one in items)
                {
                    var it = one;
                    var ink = Ink.Of(b);
                    var g = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 0, 2), MinHeight = 24 };
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var tick = new Border { Width = 17, Height = 17, CornerRadius = new CornerRadius(6), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(it.Done ? 0 : 1.6), BorderBrush = Ui.Faint, Background = it.Done ? (Brush)new LinearGradientBrush(ink.A, ink.B, 45) : Brushes.Transparent };
                    if (it.Done) tick.Child = new System.Windows.Shapes.Polyline { Points = new PointCollection { new Point(4, 9), new Point(7.4, 12.4), new Point(13, 5.4) }, Stroke = Brushes.White, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
                    var t = new TextBlock { Text = it.Text, FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = it.Done ? Ui.Faint : Ui.Text };
                    if (it.Done) t.TextDecorations = TextDecorations.Strikethrough;
                    var del = Ui.Label("×", 15, Ui.Faint, FontWeights.SemiBold);
                    del.Margin = new Thickness(8, 0, 4, 0); del.VerticalAlignment = VerticalAlignment.Center; del.Opacity = 0; del.ToolTip = "Enlever";
                    Grid.SetColumn(t, 1); Grid.SetColumn(del, 2);
                    g.Children.Add(tick); g.Children.Add(t); g.Children.Add(del);
                    g.MouseEnter += (s, e) => del.Opacity = 1; g.MouseLeave += (s, e) => del.Opacity = 0;
                    del.MouseLeftButtonUp += (s, e) => { if (still || editing) return; e.Handled = true; items.Remove(it); keep(); };
                    g.MouseLeftButtonUp += (s, e) => { if (still || editing || e.Handled) return; e.Handled = true; it.Done = !it.Done; keep(); };
                    if (how != "pas") { rows.Children.Add(g); continue; }
                    var tone = Ink.Mix(ink.A, Fx.Spin(ink.B, 30), items.Count < 2 ? 0 : items.IndexOf(it) / (items.Count - 1.0));
                    rows.Children.Add(new Border { Child = g, CornerRadius = new CornerRadius(13), Padding = new Thickness(10, 3, 6, 3), Margin = new Thickness(0, 0, 0, 5), Background = new LinearGradientBrush(Ink.Fade(tone, it.Done ? .1 : .42), Ink.Fade(tone, it.Done ? .05 : .16), 0), BorderBrush = new SolidColorBrush(Ink.Fade(tone, it.Done ? .15 : .5)), BorderThickness = new Thickness(1) });
                }
                if (how == "ann") bar.InvalidateVisual();
                if (wd != null && wd.Repaint != null) wd.Repaint();
            };
            count.MouseLeftButtonUp += (s, e) => { if (still || editing) return; e.Handled = true; if (items.RemoveAll(x => x.Done) > 0) keep(); };
            add.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                string line = add.Text.Trim();
                if (still || editing || line.Length == 0 || items.Count >= 40) return;
                items.Add(new TodoLine { Text = line }); add.Text = ""; keep(); scroll.ScrollToEnd();
            };
            render();
            wd = new Widget { Place = b, View = view };
            wd.Tick = () =>
            {
                string day = DateTime.Today.ToString("yyyy-MM-dd");
                if (Widgets.Get(b, "raz") != "jour" || Widgets.Get(b, "lij") == day) return;
                bool known = Widgets.Get(b, "lij").Length > 0;
                b.Opt["lij"] = day;
                if (known) foreach (var it in items) it.Done = false;   // un nouveau jour : tout se décoche
                keep();
            };
            if (still) wd.Demo = () =>
            {
                if (items.Count > 0) return;
                foreach (var x in new[] { "1|Sortir le chien", "1|Courses", "0|Wipe : farmer du soufre", "0|Appeler Max" }) items.AddRange(ParseTodo(x));
                render();
            };
            return wd;
        }
    }
}
