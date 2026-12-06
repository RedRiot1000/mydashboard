using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyDashboard.CaptureApp
{
    /// <summary>Une marque posée sur l'image.</summary>
    public class Mark
    {
        public string Kind;                 // arrow, rect, pen, marker, text, number, blur, crop
        public List<Point> Pts = new List<Point>();
        public Color Color;
        public double Size;                 // 1, 2 ou 3
        public string Text;
        public int Number;
        public BitmapSource Pix;            // flou : la zone pixelisée

        public Rect Box { get { var a = Pts[0]; var b = Pts[Pts.Count - 1]; return new Rect(a, b); } }
    }

    /// <summary>Dessin des marques : le même code sert à l'écran et à l'image finale.</summary>
    public static class Marks
    {
        static readonly Typeface Font = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        static readonly Typeface FontBold = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

        public static double Stroke(Mark m, double scale) { return (m.Size <= 1 ? 3 : m.Size <= 2 ? 5 : 8) * scale; }
        public static double TextSize(Mark m, double scale) { return (m.Size <= 1 ? 18 : m.Size <= 2 ? 26 : 38) * scale; }

        /// <summary>scale : épaisseur relative à la taille de l'image (une grande capture a des traits plus épais).</summary>
        public static void Draw(DrawingContext dc, BitmapSource img, List<Mark> marks, Mark live, bool editing, double scale)
        {
            int w = img.PixelWidth, h = img.PixelHeight;
            dc.DrawImage(img, new Rect(0, 0, w, h));
            Mark crop = null;
            foreach (var m in marks.Concat(live != null ? new[] { live } : new Mark[0]))
            {
                if (m.Kind == "crop") { crop = m; continue; }
                One(dc, img, m, m == live, scale);
            }
            if (crop != null && editing)
            {
                var r = crop.Box;
                var dim = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0));
                var g = new GeometryGroup { FillRule = FillRule.EvenOdd };
                g.Children.Add(new RectangleGeometry(new Rect(0, 0, w, h)));
                g.Children.Add(new RectangleGeometry(r));
                dc.DrawGeometry(dim, null, g);
                var pen = new Pen(Brushes.White, Math.Max(1.5, 2 * scale)) { DashStyle = DashStyles.Dash };
                dc.DrawRectangle(null, pen, r);
            }
        }

        static void One(DrawingContext dc, BitmapSource img, Mark m, bool live, double scale)
        {
            var br = new SolidColorBrush(m.Color);
            double s = Stroke(m, scale);
            switch (m.Kind)
            {
                case "arrow":
                {
                    Point a = m.Pts[0], b = m.Pts[m.Pts.Count - 1];
                    var v = b - a; double len = v.Length;
                    if (len < 1) return;
                    v /= len;
                    double head = Math.Min(len, Math.Max(16 * scale, s * 4.2));
                    var n = new Vector(-v.Y, v.X);
                    var baseP = b - v * head;
                    var geo = new StreamGeometry();
                    using (var g = geo.Open())
                    {
                        g.BeginFigure(b, true, true);
                        g.LineTo(baseP + n * head * 0.55, true, false);
                        g.LineTo(baseP - n * head * 0.55, true, false);
                    }
                    var shadow = new Pen(new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0)), s + 3 * scale) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                    dc.DrawLine(shadow, a, baseP + v * 2);
                    dc.DrawGeometry(null, shadow, geo);
                    dc.DrawLine(new Pen(br, s) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Flat }, a, baseP + v * 2);
                    dc.DrawGeometry(br, new Pen(br, 1.5 * scale) { LineJoin = PenLineJoin.Round }, geo);
                    break;
                }
                case "rect":
                {
                    var r = m.Box;
                    dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(0x60, 0, 0, 0)), s + 3 * scale), r, 4 * scale, 4 * scale);
                    dc.DrawRoundedRectangle(null, new Pen(br, s), r, 4 * scale, 4 * scale);
                    break;
                }
                case "pen":
                case "marker":
                {
                    if (m.Pts.Count < 2) return;
                    var geo = new StreamGeometry();
                    using (var g = geo.Open())
                    {
                        g.BeginFigure(m.Pts[0], false, false);
                        g.PolyLineTo(m.Pts.Skip(1).ToList(), true, true);
                    }
                    if (m.Kind == "pen")
                        dc.DrawGeometry(null, new Pen(br, s) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, geo);
                    else
                        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(0x80, m.Color.R, m.Color.G, m.Color.B)), s * 4.5) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat, LineJoin = PenLineJoin.Round }, geo);
                    break;
                }
                case "text":
                {
                    if (string.IsNullOrEmpty(m.Text)) return;
                    var ft = new FormattedText(m.Text, CultureInfo.GetCultureInfo("fr-FR"), FlowDirection.LeftToRight, Font, TextSize(m, scale), br);
                    var geo = ft.BuildGeometry(m.Pts[0]);
                    dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(0xD0, 0, 0, 0)), TextSize(m, scale) / 6) { LineJoin = PenLineJoin.Round }, geo);
                    dc.DrawGeometry(br, null, geo);
                    break;
                }
                case "number":
                {
                    double rad = TextSize(m, scale) * 0.62;
                    var c = m.Pts[0];
                    dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x60, 0, 0, 0)), null, c, rad + 2.5 * scale, rad + 2.5 * scale);
                    dc.DrawEllipse(br, new Pen(Brushes.White, 2 * scale), c, rad, rad);
                    var lum = m.Color.R * 0.3 + m.Color.G * 0.59 + m.Color.B * 0.11;
                    var ft = new FormattedText(m.Number.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, FontBold, rad * 1.15, lum > 160 ? Brushes.Black : Brushes.White);
                    dc.DrawText(ft, new Point(c.X - ft.Width / 2, c.Y - ft.Height / 2));
                    break;
                }
                case "blur":
                {
                    var r = Clip(m.Box, img);
                    if (r.Width < 2 || r.Height < 2) return;
                    if (live || m.Pix == null)
                    {
                        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x50, 255, 255, 255)), new Pen(Brushes.White, 1.5 * scale) { DashStyle = DashStyles.Dash }, r);
                        return;
                    }
                    var dg = new DrawingGroup();
                    RenderOptions.SetBitmapScalingMode(dg, BitmapScalingMode.NearestNeighbor);
                    dg.Children.Add(new ImageDrawing(m.Pix, r));
                    dc.DrawDrawing(dg);
                    break;
                }
            }
        }

        static Rect Clip(Rect r, BitmapSource img)
        {
            r.Intersect(new Rect(0, 0, img.PixelWidth, img.PixelHeight));
            return r.IsEmpty ? new Rect() : new Rect(Math.Floor(r.X), Math.Floor(r.Y), Math.Floor(r.Width), Math.Floor(r.Height));
        }

        /// <summary>La zone floutée (grosse pixelisation : illisible, contrairement à un flou léger).</summary>
        public static BitmapSource Pixelate(BitmapSource img, Rect r)
        {
            r = Clip(r, img);
            if (r.Width < 2 || r.Height < 2) return null;
            var crop = new CroppedBitmap(img, new Int32Rect((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height));
            double k = Math.Max(1, Math.Min(r.Width, r.Height) / 10.0);
            k = Math.Max(k, 8);
            var small = new TransformedBitmap(crop, new ScaleTransform(Math.Max(1 / r.Width, 1 / k), Math.Max(1 / r.Height, 1 / k)));
            var wb = new WriteableBitmap(small);
            wb.Freeze();
            return wb;
        }

        public static double ScaleFor(BitmapSource img) { return Math.Max(1, Math.Max(img.PixelWidth, img.PixelHeight) / 1600.0); }

        /// <summary>L'image finale, marques comprises, recadrée si demandé.</summary>
        public static BitmapSource Flatten(BitmapSource img, List<Mark> marks)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) Draw(dc, img, marks, null, false, ScaleFor(img));
            var rtb = new RenderTargetBitmap(img.PixelWidth, img.PixelHeight, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            BitmapSource result = rtb;
            var crop = marks.LastOrDefault(m => m.Kind == "crop");
            if (crop != null)
            {
                var r = Clip(crop.Box, img);
                if (r.Width >= 2 && r.Height >= 2) result = new CroppedBitmap(rtb, new Int32Rect((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height));
            }
            result.Freeze();
            return result;
        }

        public static void SavePng(BitmapSource b, string path)
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(b));
            var tmp = path + ".tmp";
            using (var fs = File.Create(tmp)) enc.Save(fs);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }
    }

    /// <summary>La surface de dessin : l'image en pixels, les marques par-dessus.</summary>
    class MarkSurface : FrameworkElement
    {
        public BitmapSource Img;
        public List<Mark> List = new List<Mark>();
        public Mark Live;
        public MarkSurface(BitmapSource img) { Img = img; Width = img.PixelWidth; Height = img.PixelHeight; }
        protected override void OnRender(DrawingContext dc) { Marks.Draw(dc, Img, List, Live, true, Marks.ScaleFor(Img)); }
    }

    /// <summary>Fenêtre d'annotation d'une capture : outils, couleurs, annuler, puis copier / enregistrer / lien / lire le texte.</summary>
    public class Annotate : Window
    {
        static readonly Color[] Colors = { Modules.C("#EF4444"), Modules.C("#FBBF24"), Modules.C("#22C55E"), Modules.C("#3B82F6"), Modules.C("#FFFFFF"), Modules.C("#111827") };
        static readonly string[][] Tools =
        {
            new[] { "arrow", "", "Flèche", "A" }, new[] { "rect", "", "Cadre", "R" }, new[] { "pen", "", "Crayon", "P" },
            new[] { "marker", "", "Surligneur", "S" }, new[] { "text", "", "Texte", "T" }, new[] { "number", "", "Numéro", "N" },
            new[] { "blur", "", "Flouter", "F" }, new[] { "crop", "", "Recadrer", "C" },
        };

        readonly string path;
        readonly BitmapSource img;
        readonly MarkSurface surface;
        readonly Canvas overlay;
        readonly List<Mark> redo = new List<Mark>();
        readonly TextBlock info;
        readonly Dictionary<string, RadioButton> toolBtns = new Dictionary<string, RadioButton>();
        string tool = "arrow";
        Color color = Colors[0];
        double size = 2;
        string savedPath;          // l'image annotée, une fois enregistrée
        bool dirtySinceSave = true;
        TextBox typing;

        /// <summary>Pour le rendu hors écran : le contenu de la fenêtre, avec des marques d'exemple.</summary>
        public static FrameworkElement DemoContent(string path)
        {
            var w = new Annotate(path);
            Func<string, double, double, double, double, Mark> mk = (k, x1, y1, x2, y2) => { var m = new Mark { Kind = k, Color = Colors[0], Size = 2 }; m.Pts.Add(new Point(x1, y1)); m.Pts.Add(new Point(x2, y2)); return m; };
            w.surface.List.Add(mk("arrow", 180, 520, 470, 300));
            var r = mk("rect", 500, 180, 820, 360); r.Color = Colors[1]; w.surface.List.Add(r);
            var b = mk("blur", 900, 420, 1180, 520); b.Pix = Marks.Pixelate(w.img, b.Box); w.surface.List.Add(b);
            var t = new Mark { Kind = "text", Color = Colors[4], Size = 2, Text = "Regarde ici !" }; t.Pts.Add(new Point(520, 120)); w.surface.List.Add(t);
            var n1 = new Mark { Kind = "number", Color = Colors[3], Size = 2, Number = 1 }; n1.Pts.Add(new Point(140, 560)); w.surface.List.Add(n1);
            var n2 = new Mark { Kind = "number", Color = Colors[3], Size = 2, Number = 2 }; n2.Pts.Add(new Point(860, 190)); w.surface.List.Add(n2);
            var hl = new Mark { Kind = "marker", Color = Colors[1], Size = 2 };
            for (int i = 0; i <= 20; i++) hl.Pts.Add(new Point(200 + i * 14, 640 + Math.Sin(i / 3.0) * 3));
            w.surface.List.Add(hl);
            var root = (FrameworkElement)w.Content;
            w.Content = null;
            return root;
        }

        public static void Open(string path)
        {
            try { var w = new Annotate(path); w.Show(); w.Activate(); }
            catch (Exception ex) { MessageBox.Show("L'image ne s'ouvre pas :\n\n" + ex.Message, "Capture"); }
        }

        Annotate(string path)
        {
            this.path = path;
            img = ColisApp.Capture.LoadImage(path);
            Title = "Annoter · " + System.IO.Path.GetFileName(path);
            Background = new SolidColorBrush(Modules.C("#0E111B"));
            System.Windows.Documents.TextElement.SetFontFamily(this, (FontFamily)Application.Current.FindResource("Ui"));
            try { Icon = Shell.Current != null ? Shell.Current.Icon : null; } catch { }
            var wa = SystemParameters.WorkArea;
            Width = Math.Min(wa.Width * 0.9, Math.Max(900, img.PixelWidth / 1.0 + 80));
            Height = Math.Min(wa.Height * 0.9, Math.Max(620, img.PixelHeight / 1.0 + 190));
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var root = new DockPanel();
            // ---- barre d'outils
            var bar = new WrapPanel { Margin = new Thickness(14, 12, 14, 8) };
            foreach (var t in Tools)
            {
                var id = t[0];
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(new TextBlock { Text = t[1], FontFamily = (FontFamily)Application.Current.FindResource("Glyph"), FontSize = 14, Margin = new Thickness(0, 1, 7, 0) });
                sp.Children.Add(new TextBlock { Text = t[2] });
                var rb = new RadioButton { GroupName = "ann-tool", Content = sp, IsChecked = id == tool, Margin = new Thickness(0, 0, 4, 4), ToolTip = t[2] + " (" + t[3] + ")" };
                rb.SetResourceReference(StyleProperty, "Seg");
                rb.Checked += (o, e) => { FinishTyping(); tool = id; };
                toolBtns[id] = rb;
                bar.Children.Add(rb);
            }
            bar.Children.Add(new Border { Width = 14 });
            foreach (var c in Colors)
            {
                var cc = c;
                var sw = new RadioButton { GroupName = "ann-col", IsChecked = c == color, Margin = new Thickness(0, 0, 4, 4), Cursor = Cursors.Hand, ToolTip = "Couleur" };
                sw.Template = SwatchTemplate(c);
                sw.Checked += (o, e) => { color = cc; if (typing != null) typing.Foreground = new SolidColorBrush(cc); };
                bar.Children.Add(sw);
            }
            bar.Children.Add(new Border { Width = 10 });
            foreach (var z in new[] { new[] { "1", "Fin" }, new[] { "2", "Moyen" }, new[] { "3", "Épais" } })
            {
                double v = double.Parse(z[0]);
                double d = 4 + v * 3;
                var dot = new System.Windows.Shapes.Ellipse { Width = d, Height = d, Fill = Brushes.White, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Stretch = Stretch.Uniform };
                var rb = new RadioButton { GroupName = "ann-size", Content = new Grid { Width = 18, Height = 18, Children = { dot } }, IsChecked = v == size, Margin = new Thickness(0, 0, 4, 4), ToolTip = "Trait " + z[1].ToLowerInvariant() };
                rb.SetResourceReference(StyleProperty, "Seg");
                rb.Checked += (o, e) => size = v;
                bar.Children.Add(rb);
            }
            var undo = Ui.Button("IconBtn", Ui.Icon("", 14), Undo); undo.ToolTip = "Annuler (Ctrl+Z)";
            var redoB = Ui.Button("IconBtn", Ui.Icon("", 14), Redo); redoB.ToolTip = "Rétablir (Ctrl+Y)";
            var ur = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 12, 12, 0) };
            ur.Children.Add(undo); ur.Children.Add(redoB);
            var top = new DockPanel();
            DockPanel.SetDock(ur, Dock.Right); top.Children.Add(ur);
            top.Children.Add(bar);
            DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);

            // ---- actions
            var foot = new DockPanel { Margin = new Thickness(14, 8, 14, 12) };
            var acts = new StackPanel { Orientation = Orientation.Horizontal };
            var ocr = Ui.Button("Ghost", Ui.IconLabel("", "Lire le texte"), ReadText); ocr.Margin = new Thickness(0, 0, 8, 0); ocr.ToolTip = "Reconnaît le texte de l'image (sur le PC, rien n'est envoyé)";
            var link = Ui.Button("Ghost", Ui.IconLabel("", "Lien"), ShareLink); link.Margin = new Thickness(0, 0, 8, 0); link.ToolTip = "Envoie l'image (Litterbox, 3 jours) et copie le lien";
            var save = Ui.Button("Ghost", Ui.IconLabel("", "Enregistrer"), () => SaveNow(true)); save.Margin = new Thickness(0, 0, 8, 0); save.ToolTip = "Ctrl+S";
            var copy = Ui.Button("Primary", Ui.IconLabel("", "Copier"), CopyNow); copy.ToolTip = "Ctrl+C : l'image annotée, prête à coller";
            foreach (var b in new[] { ocr, link, save, copy }) acts.Children.Add(b);
            DockPanel.SetDock(acts, Dock.Right); foot.Children.Add(acts);
            info = Ui.Text(img.PixelWidth + " × " + img.PixelHeight + " px", 12, FontWeights.Normal, "FaintText", new Thickness(0, 9, 0, 0));
            info.TextTrimming = TextTrimming.CharacterEllipsis;
            foot.Children.Add(info);
            DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);

            // ---- image
            surface = new MarkSurface(img) { Cursor = Cursors.Cross };
            overlay = new Canvas { Width = img.PixelWidth, Height = img.PixelHeight };
            var g = new Grid();
            g.Children.Add(surface); g.Children.Add(overlay);
            var vb = new Viewbox { Child = g, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
            var frame = new Border { Child = vb, Margin = new Thickness(14, 0, 14, 0), Background = new SolidColorBrush(Color.FromArgb(0x10, 255, 255, 255)), CornerRadius = new CornerRadius(8), Padding = new Thickness(8) };
            root.Children.Add(frame);
            Content = root;

            surface.MouseLeftButtonDown += Down;
            surface.MouseMove += Move;
            surface.MouseLeftButtonUp += Up;
            PreviewKeyDown += Key;
        }

        static ControlTemplate SwatchTemplate(Color c)
        {
            var t = new ControlTemplate(typeof(RadioButton));
            var outer = new FrameworkElementFactory(typeof(Border), "ring");
            outer.SetValue(Border.WidthProperty, 26.0); outer.SetValue(Border.HeightProperty, 26.0);
            outer.SetValue(Border.CornerRadiusProperty, new CornerRadius(13));
            outer.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            outer.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            outer.SetValue(Border.PaddingProperty, new Thickness(3));
            var inner = new FrameworkElementFactory(typeof(Border));
            inner.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            inner.SetValue(Border.BackgroundProperty, new SolidColorBrush(c));
            inner.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            inner.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(0x50, 255, 255, 255)));
            outer.AppendChild(inner);
            t.VisualTree = outer;
            var tr = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            tr.Setters.Add(new Setter(Border.BorderBrushProperty, Brushes.White, "ring"));
            t.Triggers.Add(tr);
            return t;
        }

        Mark New(Point p)
        {
            var m = new Mark { Kind = tool, Color = color, Size = size };
            m.Pts.Add(p); m.Pts.Add(p);
            return m;
        }

        void Changed()
        {
            dirtySinceSave = true;
            surface.InvalidateVisual();
        }

        void Down(object o, MouseButtonEventArgs e)
        {
            var p = e.GetPosition(surface);
            if (typing != null) { FinishTyping(); return; }
            if (tool == "text") { StartTyping(p); e.Handled = true; return; }
            if (tool == "number")
            {
                var m = New(p); m.Number = surface.List.Count(x => x.Kind == "number") + 1;
                surface.List.Add(m); redo.Clear(); Changed();
                return;
            }
            if (tool == "crop") surface.List.RemoveAll(x => x.Kind == "crop");
            surface.Live = New(p);
            surface.CaptureMouse();
        }

        void Move(object o, MouseEventArgs e)
        {
            var m = surface.Live; if (m == null) return;
            var p = e.GetPosition(surface);
            p = new Point(Math.Max(0, Math.Min(img.PixelWidth, p.X)), Math.Max(0, Math.Min(img.PixelHeight, p.Y)));
            if (m.Kind == "pen" || m.Kind == "marker") { if ((p - m.Pts[m.Pts.Count - 1]).Length >= 1.5) m.Pts.Add(p); }
            else
            {
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 && m.Kind == "arrow")
                {
                    // Maj : flèche droite (horizontale, verticale ou à 45°)
                    var v = p - m.Pts[0]; double ang = Math.Round(Math.Atan2(v.Y, v.X) / (Math.PI / 4)) * (Math.PI / 4);
                    p = m.Pts[0] + new Vector(Math.Cos(ang), Math.Sin(ang)) * v.Length;
                }
                m.Pts[m.Pts.Count - 1] = p;
            }
            surface.InvalidateVisual();
        }

        void Up(object o, MouseButtonEventArgs e)
        {
            var m = surface.Live; if (m == null) return;
            surface.Live = null; surface.ReleaseMouseCapture();
            var b = m.Box;
            bool tiny = m.Kind == "pen" || m.Kind == "marker" ? m.Pts.Count < 2 : (b.Width < 4 && b.Height < 4) || (m.Kind != "arrow" && (b.Width < 4 || b.Height < 4));
            if (tiny) { surface.InvalidateVisual(); return; }
            if (m.Kind == "blur") m.Pix = Marks.Pixelate(img, b);
            surface.List.Add(m); redo.Clear();
            Changed();
            if (m.Kind == "crop") info.Text = "Recadré à " + (int)b.Width + " × " + (int)b.Height + " px  ·  Ctrl+Z pour annuler";
        }

        void StartTyping(Point p)
        {
            var m = new Mark { Kind = "text", Color = color, Size = size };
            m.Pts.Add(p);
            typing = new TextBox
            {
                MinWidth = 60, Background = new SolidColorBrush(Color.FromArgb(0x60, 0, 0, 0)), Foreground = new SolidColorBrush(color), CaretBrush = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x90, 255, 255, 255)), BorderThickness = new Thickness(1), Padding = new Thickness(0),
                FontFamily = new FontFamily("Segoe UI"), FontWeight = FontWeights.SemiBold, FontSize = Marks.TextSize(m, Marks.ScaleFor(img)), Tag = m,
            };
            Canvas.SetLeft(typing, p.X); Canvas.SetTop(typing, p.Y);
            overlay.Children.Add(typing);
            typing.KeyDown += (o, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { FinishTyping(); e.Handled = true; }
                else if (e.Key == System.Windows.Input.Key.Escape) { overlay.Children.Clear(); typing = null; e.Handled = true; }
            };
            typing.LostKeyboardFocus += (o, e) => FinishTyping();
            Dispatcher.BeginInvoke(new Action(() => { if (typing != null) typing.Focus(); }));
        }

        void FinishTyping()
        {
            var t = typing; if (t == null) return;
            typing = null;
            overlay.Children.Clear();
            var m = (Mark)t.Tag;
            m.Text = t.Text; m.Color = ((SolidColorBrush)t.Foreground).Color;
            if (!string.IsNullOrWhiteSpace(m.Text)) { surface.List.Add(m); redo.Clear(); Changed(); }
        }

        void Undo()
        {
            FinishTyping();
            if (surface.List.Count == 0) return;
            var m = surface.List[surface.List.Count - 1];
            surface.List.RemoveAt(surface.List.Count - 1); redo.Add(m);
            Changed();
        }

        void Redo()
        {
            if (redo.Count == 0) return;
            var m = redo[redo.Count - 1];
            redo.RemoveAt(redo.Count - 1); surface.List.Add(m);
            Changed();
        }

        void Key(object o, KeyEventArgs e)
        {
            if (typing != null) return;
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (ctrl && e.Key == System.Windows.Input.Key.Z) { Undo(); e.Handled = true; }
            else if (ctrl && e.Key == System.Windows.Input.Key.Y) { Redo(); e.Handled = true; }
            else if (ctrl && e.Key == System.Windows.Input.Key.C) { CopyNow(); e.Handled = true; }
            else if (ctrl && e.Key == System.Windows.Input.Key.S) { SaveNow(true); e.Handled = true; }
            else if (e.Key == System.Windows.Input.Key.Escape) { Close(); e.Handled = true; }
            else if (!ctrl)
            {
                var t = Tools.FirstOrDefault(x => x[3] == e.Key.ToString());
                if (t != null) { toolBtns[t[0]].IsChecked = true; e.Handled = true; }
            }
        }

        /// <summary>Écrit l'image annotée (« … annotée.png » à côté de l'original) et renvoie son chemin ; l'original tel quel s'il n'y a rien dessus.</summary>
        string SaveNow(bool toast)
        {
            FinishTyping();
            if (surface.List.Count == 0) { if (toast) info.Text = "Rien à enregistrer : l'image est déjà dans " + System.IO.Path.GetDirectoryName(path); return path; }
            if (!dirtySinceSave && savedPath != null && File.Exists(savedPath)) return savedPath;
            try
            {
                if (savedPath == null)
                {
                    var dir = System.IO.Path.GetDirectoryName(path);
                    var b = System.IO.Path.GetFileNameWithoutExtension(path) + " annotée";
                    savedPath = System.IO.Path.Combine(dir, b + ".png");
                    for (int i = 2; File.Exists(savedPath); i++) savedPath = System.IO.Path.Combine(dir, b + " " + i + ".png");
                }
                Marks.SavePng(Marks.Flatten(img, surface.List), savedPath);
                dirtySinceSave = false;
                ColisApp.Capture.RaiseTaken(savedPath);
                if (toast) info.Text = "Enregistrée : " + System.IO.Path.GetFileName(savedPath);
                return savedPath;
            }
            catch (Exception ex) { info.Text = "Impossible d'enregistrer : " + ex.Message; return null; }
        }

        void CopyNow()
        {
            var p = SaveNow(false);
            if (p == null) return;
            info.Text = ColisApp.Capture.CopyImage(p) ? "Copiée : colle-la avec Ctrl+V (Discord, mail…)" : "Le presse-papiers était occupé, réessaie";
        }

        void ShareLink()
        {
            var p = SaveNow(false);
            if (p == null) return;
            info.Text = "Envoi de l'image…";
            ColisApp.Capture.UploadLink(p).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (t.IsFaulted) { info.Text = "Envoi impossible : " + t.Exception.InnerException.Message; return; }
                try { Clipboard.SetText(t.Result); info.Text = "Lien copié (valable 3 jours) : " + t.Result; }
                catch { info.Text = "Lien : " + t.Result; }
            })));
        }

        void ReadText()
        {
            info.Text = "Lecture du texte…";
            var p = path;
            Task.Run(() => Shots.Ocr(p)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (t.IsFaulted) { info.Text = "Lecture impossible : " + t.Exception.InnerException.Message; return; }
                info.Text = t.Result.Length == 0 ? "Aucun texte trouvé dans l'image" : "Texte lu";
                if (t.Result.Length > 0) TextWindow.Show(this, t.Result);
            })));
        }
    }

    /// <summary>Le texte lu dans une image, à relire, corriger et copier.</summary>
    public class TextWindow : Window
    {
        public static void Show(Window owner, string text)
        {
            var w = new TextWindow(text);
            if (owner != null && owner.IsVisible) w.Owner = owner;
            w.Show();
        }

        TextWindow(string text)
        {
            Title = "Texte de l'image";
            Width = 640; Height = 480;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = new SolidColorBrush(Modules.C("#0E111B"));
            System.Windows.Documents.TextElement.SetFontFamily(this, (FontFamily)Application.Current.FindResource("Ui"));
            var dp = new DockPanel { Margin = new Thickness(14) };
            var foot = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var tb = new TextBox
            {
                Text = text, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = new SolidColorBrush(Color.FromArgb(0x10, 255, 255, 255)), Foreground = Ui.Res("Text"), CaretBrush = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), Padding = new Thickness(10), FontSize = 13.5,
            };
            var note = Ui.Text("", 12, FontWeights.Normal, "FaintText", new Thickness(0, 8, 0, 0));
            var copy = Ui.Button("Primary", Ui.IconLabel("", "Tout copier"), () =>
            {
                try { Clipboard.SetText(tb.Text); note.Text = "Copié"; } catch { note.Text = "Le presse-papiers était occupé"; }
            });
            DockPanel.SetDock(copy, Dock.Right); foot.Children.Add(copy);
            note.Text = text.Split('\n').Length + " ligne(s) lues par Windows, à vérifier";
            foot.Children.Add(note);
            DockPanel.SetDock(foot, Dock.Bottom); dp.Children.Add(foot);
            dp.Children.Add(tb);
            Content = dp;
        }
    }
}
