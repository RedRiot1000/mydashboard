using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace MyDashboard.NotesApp
{
    /// <summary>Un élément du tableau : forme, trait, flèche, texte, post-it ou image. Coordonnées dans l'espace du tableau.</summary>
    public class BoardItem
    {
        public string Id { get; set; }
        public string Type { get; set; }      // rect, ellipse, line, arrow, text, postit, image
        public double X { get; set; }
        public double Y { get; set; }
        public double W { get; set; }
        public double H { get; set; }
        public double X2 { get; set; }        // fin d'un trait ou d'une flèche
        public double Y2 { get; set; }
        public string Color { get; set; }
        public double Thick { get; set; }
        public double Size { get; set; }      // taille du texte
        public string Text { get; set; }
        public string Image { get; set; }     // nom du fichier dans le dossier d'images de la page
        public string From { get; set; }      // forme où la flèche est accrochée (départ)
        public string To { get; set; }        // forme où la flèche est accrochée (arrivée)

        public bool IsLine { get { return Type == "line" || Type == "arrow"; } }
        public BoardItem Clone() { return (BoardItem)MemberwiseClone(); }
    }

    public class BoardData
    {
        public List<BoardItem> Items { get; set; }
        public string Ink { get; set; }       // traits à main levée, format ISF en base64
        public bool Grid { get; set; }
        public bool Snap { get; set; }
        public bool Dims { get; set; }
        public double Scale { get; set; }     // mètres par carreau
        public double ViewX { get; set; }
        public double ViewY { get; set; }
        public double Zoom { get; set; }
    }

    /// <summary>
    /// Le tableau blanc d'une page du carnet : dessin à main levée (stylo, surligneur, gomme), formes et flèches accrochables,
    /// texte, post-it, images collées ou glissées, grille avec aimant et cotes en mètres, toile infinie avec zoom, annuler / rétablir.
    /// </summary>
    public class BoardView : Grid
    {
        const double Area = 40000, Off = 20000, Cell = 40;
        static readonly string[] Palette = { "#E5E7EB", "#F87171", "#FB923C", "#FACC15", "#34D399", "#60A5FA", "#A78BFA", "#F472B6" };
        static readonly string[] Pastel = { "#F3F4F6", "#FECACA", "#FED7AA", "#FEF08A", "#BBF7D0", "#BFDBFE", "#DDD6FE", "#FBCFE8" };
        static readonly Color BoardBg = Color.FromRgb(0x13, 0x15, 0x1D);
        static readonly Color SelColor = Color.FromRgb(0x81, 0x8C, 0xF8);
        static readonly CultureInfo Fr = new CultureInfo("fr-FR");
        static readonly JavaScriptSerializer Js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        readonly NotePage page;
        readonly bool demo;
        readonly string fileOverride, imagesOverride;
        BoardData data;
        readonly InkCanvas ink;
        readonly Canvas host;
        readonly Border viewport;
        readonly WrapPanel bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        readonly Dictionary<string, RadioButton> toolButtons = new Dictionary<string, RadioButton>();
        readonly List<Border> swatches = new List<Border>();
        readonly List<RadioButton> thickButtons = new List<RadioButton>();
        CheckBox gridBox, snapBox, dimsBox;
        TextBox scaleBox;
        TextBlock zoomText;

        string tool = "select";
        string color = Palette[0];
        double thick = 3;
        double viewX = Off - 40, viewY = Off - 40, zoom = 1;
        bool fitPending, syncing;

        readonly HashSet<string> selected = new HashSet<string>();
        readonly List<string> undo = new List<string>(), redo = new List<string>();
        string last;

        // glisser
        enum Drag { None, Pan, Move, Marquee, Create, Handle }
        Drag drag = Drag.None;
        Point dragStart, panScreen;
        double panX, panY;
        bool moved;
        BoardItem creating, handleItem;
        int handleIndex;
        Rect handleRect;
        Dictionary<string, BoardItem> moveOrig;
        Rect marquee;

        BoardItem editing;
        TextBox editor;

        public event Action Changed;

        public BoardView(NotePage page, bool demo) : this(page, demo, null, null) { }

        BoardView(NotePage page, bool demo, string file, string images)
        {
            this.page = page;
            this.demo = demo;
            fileOverride = file;
            imagesOverride = images;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());

            BuildToolbar();
            Children.Add(bar);

            ink = new InkCanvas { Width = Area, Height = Area, Background = Brushes.Transparent, EditingMode = InkCanvasEditingMode.None, ClipToBounds = false };
            ink.StrokeCollected += (s, e) => Commit();
            ink.StrokeErased += (s, e) => Commit();
            host = new Canvas { ClipToBounds = true };
            host.Children.Add(ink);
            viewport = new Border { ClipToBounds = true, Focusable = true, AllowDrop = true, CornerRadius = new CornerRadius(12), Child = host, FocusVisualStyle = null };
            viewport.SetResourceReference(Border.BorderBrushProperty, "Line");
            viewport.BorderThickness = new Thickness(1);
            SetRow(viewport, 1);
            Children.Add(viewport);

            viewport.PreviewMouseDown += PreviewDown;
            viewport.MouseDown += Down;
            viewport.MouseMove += MoveMouse;
            viewport.MouseUp += Up;
            viewport.PreviewMouseWheel += Wheel;
            viewport.Drop += DropFiles;
            viewport.DragOver += (s, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            viewport.SizeChanged += (s, e) => { if (fitPending && viewport.ActualWidth > 50) { fitPending = false; FitAll(); } };
            PreviewKeyDown += Key;

            Load();
        }

        string FilePath { get { return fileOverride ?? Store.ContentFile(page); } }
        string ImagesDir { get { return imagesOverride ?? Store.ImagesDir(page); } }

        // =============================================================== chargement / enregistrement

        void Load()
        {
            if (demo) data = DemoData();
            else data = Json.Load<BoardData>(FilePath);
            bool fresh = data == null;
            if (data == null) data = new BoardData();
            if (data.Items == null) data.Items = new List<BoardItem>();
            if (data.Scale <= 0) data.Scale = 0.5;
            if (fresh) data.Grid = true;
            ink.Strokes = FromBase64(data.Ink);
            if (data.Zoom > 0) { zoom = data.Zoom; viewX = data.ViewX; viewY = data.ViewY; }
            else if (data.Items.Count > 0 || ink.Strokes.Count > 0) fitPending = true;
            SyncToolbar();
            ApplyView();
            Rebuild();
            last = Snapshot();
        }

        /// <summary>Écrit le tableau (.board.json), met à jour l'aperçu de recherche de la page. N'enregistre pas l'index du carnet.</summary>
        public void Save()
        {
            if (data == null) return;
            if (editing != null) EndEdit();
            data.Ink = ToBase64(ink.Strokes);
            data.ViewX = viewX; data.ViewY = viewY; data.Zoom = zoom;
            page.Preview = string.Join(" ", data.Items.Where(i => !string.IsNullOrWhiteSpace(i.Text)).Select(i => i.Text.Replace("\r", " ").Replace("\n", " ").Trim()));
            page.Touch();
            if (demo) return;
            Json.Save(FilePath, data);
        }

        static string ToBase64(StrokeCollection s)
        {
            if (s == null || s.Count == 0) return null;
            using (var ms = new MemoryStream()) { s.Save(ms, true); return Convert.ToBase64String(ms.ToArray()); }
        }

        static StrokeCollection FromBase64(string b)
        {
            if (string.IsNullOrEmpty(b)) return new StrokeCollection();
            try { using (var ms = new MemoryStream(Convert.FromBase64String(b))) return new StrokeCollection(ms); }
            catch { return new StrokeCollection(); }
        }

        string Snapshot()
        {
            data.Ink = ToBase64(ink.Strokes);
            return Js.Serialize(new BoardData { Items = data.Items, Ink = data.Ink, Grid = data.Grid, Snap = data.Snap, Dims = data.Dims, Scale = data.Scale });
        }

        /// <summary>Après chaque modification : point d'annulation, et prévient la page (sauvegarde différée).</summary>
        void Commit()
        {
            var now = Snapshot();
            if (now == last) return;
            undo.Add(last);
            if (undo.Count > 150) undo.RemoveAt(0);
            redo.Clear();
            last = now;
            var h = Changed; if (h != null) h();
        }

        void Restore(string snap)
        {
            var d = Js.Deserialize<BoardData>(snap);
            data.Items = d.Items ?? new List<BoardItem>();
            data.Grid = d.Grid; data.Snap = d.Snap; data.Dims = d.Dims; data.Scale = d.Scale > 0 ? d.Scale : 0.5;
            data.Ink = d.Ink;
            ink.Strokes = FromBase64(d.Ink);
            selected.RemoveWhere(id => Find(id) == null);
            last = snap;
            SyncToolbar();
            ApplyView();
            Rebuild();
            var h = Changed; if (h != null) h();
        }

        void Undo() { if (editing != null) EndEdit(); if (undo.Count == 0) return; redo.Add(last); var s = undo[undo.Count - 1]; undo.RemoveAt(undo.Count - 1); Restore(s); }
        void Redo() { if (redo.Count == 0) return; undo.Add(last); var s = redo[redo.Count - 1]; redo.RemoveAt(redo.Count - 1); Restore(s); }

        // =============================================================== barre d'outils

        static TextBlock Glyph(string g, double size)
        {
            var t = new TextBlock { Text = g, FontSize = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            t.SetResourceReference(TextBlock.FontFamilyProperty, "Glyph");
            return t;
        }

        RadioButton ToolButton(string id, string glyph, string tip)
        {
            var rb = new RadioButton { GroupName = "boardtool-" + GetHashCode(), Content = Glyph(glyph, 14), ToolTip = tip, IsChecked = id == tool, Focusable = false, Margin = new Thickness(0, 0, 4, 4) };
            rb.SetResourceReference(FrameworkElement.StyleProperty, "Seg");
            rb.Checked += (s, e) => { if (!syncing) SetTool(id); };
            toolButtons[id] = rb;
            return rb;
        }

        static FrameworkElement Sep()
        {
            var r = new Rectangle { Width = 1, Height = 26, Margin = new Thickness(6, 2, 10, 6), VerticalAlignment = VerticalAlignment.Center };
            r.SetResourceReference(Shape.FillProperty, "Line");
            return r;
        }

        Button IconButton(string glyph, string tip, Action a)
        {
            var b = new Button { Content = glyph, ToolTip = tip, Margin = new Thickness(0, 0, 2, 4) };
            b.SetResourceReference(FrameworkElement.StyleProperty, "IconBtn");
            b.Click += (s, e) => { a(); viewport.Focus(); };
            return b;
        }

        void BuildToolbar()
        {
            bar.Children.Add(ToolButton("select", "", "Sélection : cliquer, glisser, double-clic pour écrire (V)"));
            bar.Children.Add(ToolButton("pen", "", "Stylo (P)"));
            bar.Children.Add(ToolButton("marker", "", "Surligneur (H)"));
            bar.Children.Add(ToolButton("eraser", "", "Gomme : efface les traits à main levée (E)"));
            bar.Children.Add(Sep());
            bar.Children.Add(ToolButton("rect", "", "Rectangle (R)"));
            bar.Children.Add(ToolButton("ellipse", "", "Ellipse (O)"));
            bar.Children.Add(ToolButton("line", "", "Trait (L)"));
            bar.Children.Add(ToolButton("arrow", "", "Flèche : part d'une forme et arrive sur une autre pour s'y accrocher (A)"));
            bar.Children.Add(ToolButton("text", "", "Texte (T)"));
            bar.Children.Add(ToolButton("postit", "", "Post-it (N)"));
            var img = new RadioButton { Content = Glyph("", 14), ToolTip = "Image : choisir un fichier (ou Ctrl+V, ou glisser depuis l'Explorateur)", Focusable = false, Margin = new Thickness(0, 0, 4, 4), GroupName = "boardimg-" + GetHashCode() };
            img.SetResourceReference(FrameworkElement.StyleProperty, "Seg");
            img.Checked += (s, e) => { img.IsChecked = false; PickImage(); };
            bar.Children.Add(img);
            bar.Children.Add(Sep());

            for (int i = 0; i < Palette.Length; i++)
            {
                var c = Palette[i];
                var dot = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = Br(c), Margin = new Thickness(0, 5, 6, 9), Cursor = Cursors.Hand, BorderThickness = new Thickness(2), Tag = c, ToolTip = "Couleur" };
                dot.MouseLeftButtonUp += (s, e) => { SetColor(c); e.Handled = true; };
                swatches.Add(dot);
                bar.Children.Add(dot);
            }
            bar.Children.Add(Sep());
            foreach (var t in new[] { 2.0, 4.0, 8.0 })
            {
                var th = t;
                var rb = new RadioButton { GroupName = "boardthick-" + GetHashCode(), Focusable = false, Margin = new Thickness(0, 0, 4, 4), IsChecked = Math.Abs(th - thick) < 1.5, Tag = th,
                    Content = new Ellipse { Width = 3 + th, Height = 3 + th, Fill = Brushes.White, VerticalAlignment = VerticalAlignment.Center }, ToolTip = th < 3 ? "Trait fin" : th < 6 ? "Trait moyen" : "Trait épais" };
                rb.SetResourceReference(FrameworkElement.StyleProperty, "Seg");
                rb.MinHeight = 32; rb.MinWidth = 38;
                rb.Checked += (s, e) => { if (syncing) return; thick = th; ApplyInk(); ApplyToSelection(it => { if (it.Type != "text" && it.Type != "postit" && it.Type != "image") it.Thick = th; }); };
                thickButtons.Add(rb);
                bar.Children.Add(rb);
            }
            bar.Children.Add(Sep());

            gridBox = Toggle("Grille", v => { data.Grid = v; ApplyView(); Commit(); });
            snapBox = Toggle("Aimant", v => { data.Snap = v; Commit(); });
            dimsBox = Toggle("Cotes", v => { data.Dims = v; Rebuild(); Commit(); });
            gridBox.ToolTip = "Fond quadrillé";
            snapBox.ToolTip = "Les formes s'alignent sur la grille";
            dimsBox.ToolTip = "Affiche les longueurs et les surfaces en mètres";
            bar.Children.Add(gridBox); bar.Children.Add(snapBox); bar.Children.Add(dimsBox);
            var scaleRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 6, 4), VerticalAlignment = VerticalAlignment.Center };
            var l1 = new TextBlock { Text = "1 carreau =", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            l1.SetResourceReference(TextBlock.ForegroundProperty, "SubText");
            scaleBox = new TextBox { Width = 48, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Échelle des cotes, en mètres par carreau" };
            scaleBox.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            scaleBox.LostKeyboardFocus += (s, e) => ReadScale();
            scaleBox.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) { ReadScale(); viewport.Focus(); e.Handled = true; } };
            var l2 = new TextBlock { Text = "m", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            l2.SetResourceReference(TextBlock.ForegroundProperty, "SubText");
            scaleRow.Children.Add(l1); scaleRow.Children.Add(scaleBox); scaleRow.Children.Add(l2);
            bar.Children.Add(scaleRow);
            bar.Children.Add(Sep());

            bar.Children.Add(IconButton("", "Annuler (Ctrl+Z)", Undo));
            bar.Children.Add(IconButton("", "Rétablir (Ctrl+Y)", Redo));
            bar.Children.Add(IconButton("", "Supprimer la sélection (Suppr)", DeleteSelected));
            bar.Children.Add(IconButton("", "Dézoomer (Ctrl+molette)", () => ZoomAt(1 / 1.25, Center())));
            zoomText = new TextBlock { Text = "100 %", FontSize = 12, Width = 46, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) };
            zoomText.SetResourceReference(TextBlock.ForegroundProperty, "SubText");
            bar.Children.Add(zoomText);
            bar.Children.Add(IconButton("", "Zoomer (Ctrl+molette)", () => ZoomAt(1.25, Center())));
            bar.Children.Add(IconButton("", "Tout voir", FitAll));
        }

        static CheckBox Toggle(string text, Action<bool> changed)
        {
            var c = new CheckBox { Content = text, Focusable = false, Margin = new Thickness(2, 0, 12, 4), VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 };
            c.SetResourceReference(FrameworkElement.StyleProperty, "Toggle");
            c.Checked += (s, e) => { var b = (CheckBox)s; if (!(b.Tag is string)) changed(true); };
            c.Unchecked += (s, e) => { var b = (CheckBox)s; if (!(b.Tag is string)) changed(false); };
            return c;
        }

        void SyncToolbar()
        {
            syncing = true;
            foreach (var b in new[] { gridBox, snapBox, dimsBox }) b.Tag = "sync";
            gridBox.IsChecked = data.Grid; snapBox.IsChecked = data.Snap; dimsBox.IsChecked = data.Dims;
            foreach (var b in new[] { gridBox, snapBox, dimsBox }) b.Tag = null;
            scaleBox.Text = data.Scale.ToString("0.##", Fr);
            foreach (var kv in toolButtons) kv.Value.IsChecked = kv.Key == tool;
            foreach (var rb in thickButtons) rb.IsChecked = Math.Abs((double)rb.Tag - thick) < 0.1;
            foreach (var s in swatches) s.BorderBrush = (string)s.Tag == color ? Brushes.White : Brushes.Transparent;
            syncing = false;
        }

        void ReadScale()
        {
            double v;
            if (double.TryParse((scaleBox.Text ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0 && v < 100000)
            {
                if (Math.Abs(v - data.Scale) > 1e-9) { data.Scale = v; Rebuild(); Commit(); }
            }
            scaleBox.Text = data.Scale.ToString("0.##", Fr);
        }

        void SetTool(string t)
        {
            if (editing != null) EndEdit();
            tool = t;
            if (t != "select") { selected.Clear(); Rebuild(); }
            ApplyInk();
            syncing = true;
            foreach (var kv in toolButtons) kv.Value.IsChecked = kv.Key == tool;
            syncing = false;
            viewport.Cursor = t == "select" ? Cursors.Arrow : (t == "pen" || t == "marker" || t == "eraser") ? null : t == "text" ? Cursors.IBeam : Cursors.Cross;
        }

        void SetColor(string c)
        {
            color = c;
            SyncToolbar();
            ApplyInk();
            ApplyToSelection(it => { if (it.Type != "image") it.Color = c; });
        }

        void ApplyToSelection(Action<BoardItem> a)
        {
            if (tool != "select" || selected.Count == 0) return;
            foreach (var it in data.Items.Where(i => selected.Contains(i.Id))) a(it);
            Rebuild();
            Commit();
        }

        void ApplyInk()
        {
            var c = C(color);
            if (tool == "pen") { ink.EditingMode = InkCanvasEditingMode.Ink; ink.DefaultDrawingAttributes = new DrawingAttributes { Color = c, Width = thick, Height = thick, FitToCurve = true }; }
            else if (tool == "marker") { ink.EditingMode = InkCanvasEditingMode.Ink; ink.DefaultDrawingAttributes = new DrawingAttributes { Color = c, Width = thick * 4 + 6, Height = thick * 4 + 6, IsHighlighter = true, StylusTip = StylusTip.Rectangle, FitToCurve = true }; }
            else if (tool == "eraser") { ink.EditingMode = InkCanvasEditingMode.EraseByStroke; }
            else ink.EditingMode = InkCanvasEditingMode.None;
        }

        // =============================================================== vue (déplacement, zoom, grille)

        Point Center() { return new Point(viewport.ActualWidth / 2, viewport.ActualHeight / 2); }

        void ApplyView()
        {
            ink.RenderTransform = new MatrixTransform(zoom, 0, 0, zoom, -viewX * zoom, -viewY * zoom);
            viewport.Background = BackBrush(data != null && data.Grid, zoom, viewX, viewY);
            if (zoomText != null) zoomText.Text = Math.Round(zoom * 100) + " %";
        }

        static Brush BackBrush(bool grid, double z, double vx, double vy)
        {
            if (!grid) return new SolidColorBrush(BoardBg);
            double T = Cell * 5;
            var dg = new DrawingGroup();
            dg.Children.Add(new GeometryDrawing(new SolidColorBrush(BoardBg), null, new RectangleGeometry(new Rect(0, 0, T, T))));
            var minor = new GeometryGroup();
            for (int i = 1; i < 5; i++)
            {
                minor.Children.Add(new LineGeometry(new Point(i * Cell, 0), new Point(i * Cell, T)));
                minor.Children.Add(new LineGeometry(new Point(0, i * Cell), new Point(T, i * Cell)));
            }
            dg.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)), 1 / z), minor));
            var major = new GeometryGroup();
            major.Children.Add(new LineGeometry(new Point(0, 0), new Point(0, T)));
            major.Children.Add(new LineGeometry(new Point(0, 0), new Point(T, 0)));
            dg.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromArgb(0x2C, 255, 255, 255)), 1.5 / z), major));
            var b = new DrawingBrush(dg)
            {
                TileMode = TileMode.Tile, Stretch = Stretch.Fill,
                Viewbox = new Rect(0, 0, T, T), ViewboxUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(-vx * z, -vy * z, T * z, T * z), ViewportUnits = BrushMappingMode.Absolute
            };
            b.Freeze();
            return b;
        }

        void ZoomAt(double factor, Point screen)
        {
            double nz = Math.Max(0.15, Math.Min(4, zoom * factor));
            double wx = screen.X / zoom + viewX, wy = screen.Y / zoom + viewY;
            zoom = nz;
            viewX = wx - screen.X / zoom; viewY = wy - screen.Y / zoom;
            ApplyView();
            if (selected.Count > 0) Rebuild();
        }

        Rect ContentBounds()
        {
            Rect r = Rect.Empty;
            foreach (var it in data.Items) r.Union(Bounds(it));
            if (ink.Strokes.Count > 0) r.Union(ink.Strokes.GetBounds());
            return r;
        }

        void FitAll()
        {
            var r = ContentBounds();
            double vw = viewport.ActualWidth, vh = viewport.ActualHeight;
            if (vw < 50 || vh < 50) { fitPending = true; return; }
            if (r.IsEmpty) { zoom = 1; viewX = Off - 40; viewY = Off - 40; ApplyView(); Rebuild(); return; }
            r.Inflate(50, 50);
            zoom = Math.Max(0.15, Math.Min(1.5, Math.Min(vw / r.Width, vh / r.Height)));
            viewX = r.X + r.Width / 2 - vw / 2 / zoom;
            viewY = r.Y + r.Height / 2 - vh / 2 / zoom;
            ApplyView();
            Rebuild();
        }

        // =============================================================== éléments

        BoardItem Find(string id) { return id == null ? null : data.Items.FirstOrDefault(i => i.Id == id); }

        static string NewId() { return Guid.NewGuid().ToString("N").Substring(0, 10); }

        static Color C(string hex)
        {
            try { return (Color)ColorConverter.ConvertFromString(hex); } catch { return Colors.White; }
        }

        static SolidColorBrush Br(string hex) { var b = new SolidColorBrush(C(hex)); b.Freeze(); return b; }

        static string PastelOf(string c)
        {
            int i = Array.IndexOf(Palette, c);
            return Pastel[i < 0 ? 3 : i];
        }

        Rect Bounds(BoardItem it)
        {
            if (it.IsLine) return new Rect(new Point(it.X, it.Y), new Point(it.X2, it.Y2));
            return new Rect(it.X, it.Y, Math.Max(1, it.W), Math.Max(1, it.H));
        }

        static Point CenterOf(Rect r) { return new Point(r.X + r.Width / 2, r.Y + r.Height / 2); }

        /// <summary>Le point du bord de la forme, dans la direction de p (pour accrocher une flèche).</summary>
        Point BorderPoint(BoardItem f, Point p)
        {
            var r = Bounds(f);
            var c = CenterOf(r);
            double dx = p.X - c.X, dy = p.Y - c.Y, hw = r.Width / 2, hh = r.Height / 2;
            if (Math.Abs(dx) < 1e-6 && Math.Abs(dy) < 1e-6) return c;
            double t;
            if (f.Type == "ellipse") t = 1 / Math.Sqrt((dx * dx) / (hw * hw) + (dy * dy) / (hh * hh));
            else t = Math.Min(Math.Abs(dx) < 1e-6 ? double.MaxValue : hw / Math.Abs(dx), Math.Abs(dy) < 1e-6 ? double.MaxValue : hh / Math.Abs(dy));
            double len = Math.Sqrt(dx * dx + dy * dy);
            double gap = Math.Min(6, len * t * 0.5);
            return new Point(c.X + dx * t + dx / len * gap, c.Y + dy * t + dy / len * gap);
        }

        /// <summary>Recalcule les extrémités des flèches accrochées à des formes.</summary>
        void ResolveLines()
        {
            foreach (var it in data.Items.Where(i => i.IsLine))
            {
                var f = Find(it.From); var t = Find(it.To);
                if (f != null && f.IsLine) { f = null; it.From = null; }
                if (t != null && t.IsLine) { t = null; it.To = null; }
                if (it.From != null && f == null) it.From = null;
                if (it.To != null && t == null) it.To = null;
                Point ca = f != null ? CenterOf(Bounds(f)) : new Point(it.X, it.Y);
                Point cb = t != null ? CenterOf(Bounds(t)) : new Point(it.X2, it.Y2);
                if (f != null) { var a = BorderPoint(f, cb); it.X = a.X; it.Y = a.Y; }
                if (t != null) { var b = BorderPoint(t, ca); it.X2 = b.X; it.Y2 = b.Y; }
            }
        }

        static TextBlock ItemText(BoardItem it, Brush fg)
        {
            return new TextBlock
            {
                Text = it.Text ?? "", Foreground = fg, FontSize = it.Size > 0 ? it.Size : 16, TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8)
            };
        }

        /// <summary>Hauteur d'un bloc de texte libre (il s'étire selon ce qui est écrit).</summary>
        static void MeasureText(BoardItem it)
        {
            var tb = new TextBlock { Text = string.IsNullOrEmpty(it.Text) ? " " : it.Text, FontSize = it.Size > 0 ? it.Size : 20, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
            tb.Measure(new Size(Math.Max(20, it.W), double.PositiveInfinity));
            it.H = Math.Max(it.Size > 0 ? it.Size * 1.4 : 28, tb.DesiredSize.Height);
        }

        ImageSource LoadImage(string name)
        {
            try
            {
                var path = System.IO.Path.IsPathRooted(name) ? name : System.IO.Path.Combine(ImagesDir, name);
                if (!File.Exists(path)) return null;
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.UriSource = new Uri(path);
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        FrameworkElement Visual(BoardItem it)
        {
            var col = Br(string.IsNullOrEmpty(it.Color) ? Palette[0] : it.Color);
            double th = it.Thick > 0 ? it.Thick : 3;
            FrameworkElement e;
            switch (it.Type)
            {
                case "rect":
                case "ellipse":
                {
                    var g = new Grid { Width = Math.Max(1, it.W), Height = Math.Max(1, it.H) };
                    Shape s = it.Type == "rect" ? (Shape)new Rectangle { RadiusX = 6, RadiusY = 6 } : new Ellipse();
                    s.Stroke = col; s.StrokeThickness = th;
                    s.Fill = new SolidColorBrush(Ui.Alpha(col.Color, 0x1E));
                    g.Children.Add(s);
                    if (!string.IsNullOrEmpty(it.Text) && editing != it) g.Children.Add(ItemText(it, Br("#F3F4F6")));
                    e = g; break;
                }
                case "postit":
                {
                    var b = new Border
                    {
                        Width = Math.Max(1, it.W), Height = Math.Max(1, it.H), Background = Br(PastelOf(it.Color)), CornerRadius = new CornerRadius(4), Padding = new Thickness(10),
                        Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = 0.45 }
                    };
                    if (editing != it)
                    {
                        var t = ItemText(it, Br("#1F2937"));
                        t.TextAlignment = TextAlignment.Left; t.HorizontalAlignment = HorizontalAlignment.Stretch; t.VerticalAlignment = VerticalAlignment.Top; t.Margin = new Thickness(0);
                        b.Child = t;
                    }
                    e = b; break;
                }
                case "text":
                {
                    var t = new TextBlock { Text = editing == it ? "" : (it.Text ?? ""), Width = Math.Max(20, it.W), Foreground = col, FontSize = it.Size > 0 ? it.Size : 20, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
                    e = t; break;
                }
                case "image":
                {
                    var src = LoadImage(it.Image ?? "");
                    if (src != null) e = new Image { Source = src, Width = Math.Max(1, it.W), Height = Math.Max(1, it.H), Stretch = Stretch.Fill };
                    else
                    {
                        var ph = new Border { Width = Math.Max(1, it.W), Height = Math.Max(1, it.H), Background = new SolidColorBrush(Color.FromArgb(0x20, 255, 255, 255)), BorderBrush = col, BorderThickness = new Thickness(1) };
                        ph.Child = new TextBlock { Text = "Image introuvable", Foreground = Br("#9CA3AF"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                        e = ph;
                    }
                    break;
                }
                default:     // line, arrow
                {
                    var a = new Point(it.X, it.Y); var b = new Point(it.X2, it.Y2);
                    var geo = new GeometryGroup();
                    geo.Children.Add(new LineGeometry(a, b));
                    var p = new System.Windows.Shapes.Path { Data = geo, Stroke = col, StrokeThickness = th, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
                    var cv = new Canvas();
                    cv.Children.Add(p);
                    if (it.Type == "arrow")
                    {
                        double dx = b.X - a.X, dy = b.Y - a.Y, len = Math.Sqrt(dx * dx + dy * dy);
                        if (len > 0.5)
                        {
                            double ux = dx / len, uy = dy / len, hl = 10 + th * 2.2, hw = 5 + th * 1.3;
                            var head = new Polygon { Fill = col, Points = new PointCollection { b, new Point(b.X - ux * hl - uy * hw, b.Y - uy * hl + ux * hw), new Point(b.X - ux * hl + uy * hw, b.Y - uy * hl - ux * hw) } };
                            cv.Children.Add(head);
                        }
                    }
                    InkCanvas.SetLeft(cv, 0); InkCanvas.SetTop(cv, 0);
                    return cv;
                }
            }
            InkCanvas.SetLeft(e, it.X); InkCanvas.SetTop(e, it.Y);
            return e;
        }

        string Meters(double px) { return (px / Cell * data.Scale).ToString("0.00", Fr) + " m"; }

        FrameworkElement DimLabel(string text, Point at, bool centered)
        {
            var b = new Border { Background = new SolidColorBrush(Color.FromArgb(0xD0, 0x11, 0x13, 0x1A)), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 1, 5, 2) };
            b.Child = new TextBlock { Text = text, FontSize = 12, Foreground = Br("#FDE68A") };
            b.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            InkCanvas.SetLeft(b, at.X - (centered ? b.DesiredSize.Width / 2 : 0));
            InkCanvas.SetTop(b, at.Y - b.DesiredSize.Height / 2);
            b.IsHitTestVisible = false;
            return b;
        }

        void AddDims(UIElementCollection target)
        {
            if (!data.Dims) return;
            foreach (var it in data.Items)
            {
                if (it.IsLine)
                {
                    double dx = it.X2 - it.X, dy = it.Y2 - it.Y, len = Math.Sqrt(dx * dx + dy * dy);
                    if (len < 4) continue;
                    // décalé sur le côté du trait pour ne pas le cacher
                    double nx = -dy / len, ny = dx / len;
                    target.Add(DimLabel(Meters(len), new Point((it.X + it.X2) / 2 + nx * 14, (it.Y + it.Y2) / 2 + ny * 14), true));
                }
                else if (it.Type == "rect" || it.Type == "ellipse")
                {
                    var t = Meters(it.W).Replace(" m", "") + " × " + Meters(it.H);
                    double area = (it.W / Cell * data.Scale) * (it.H / Cell * data.Scale) * (it.Type == "ellipse" ? Math.PI / 4 : 1);
                    t += "  ·  " + area.ToString("0.0", Fr) + " m²";
                    target.Add(DimLabel(t, new Point(it.X + it.W / 2, it.Y + it.H + 14), true));
                }
            }
        }

        /// <summary>Redessine tout le tableau (les éléments sont peu nombreux : c'est simple et sûr).</summary>
        void Rebuild()
        {
            foreach (var it in data.Items.Where(i => i.Type == "text")) MeasureText(it);
            ResolveLines();
            ink.Children.Clear();
            foreach (var it in data.Items) ink.Children.Add(Visual(it));
            AddDims(ink.Children);
            if (tool == "select") AddSelection();
            if (drag == Drag.Marquee)
            {
                var m = new Rectangle { Width = marquee.Width, Height = marquee.Height, Stroke = new SolidColorBrush(SelColor), StrokeThickness = 1 / zoom, StrokeDashArray = new DoubleCollection { 4, 3 }, Fill = new SolidColorBrush(Color.FromArgb(0x18, SelColor.R, SelColor.G, SelColor.B)), IsHitTestVisible = false };
                InkCanvas.SetLeft(m, marquee.X); InkCanvas.SetTop(m, marquee.Y);
                ink.Children.Add(m);
            }
            if (editing != null && editor != null) { PlaceEditor(); ink.Children.Add(editor); }
        }

        List<Point> Handles(BoardItem it)
        {
            if (it.IsLine) return new List<Point> { new Point(it.X, it.Y), new Point(it.X2, it.Y2) };
            var r = Bounds(it);
            double cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            return new List<Point> { r.TopLeft, new Point(cx, r.Top), r.TopRight, new Point(r.Right, cy), r.BottomRight, new Point(cx, r.Bottom), r.BottomLeft, new Point(r.Left, cy) };
        }

        void AddSelection()
        {
            var sel = data.Items.Where(i => selected.Contains(i.Id)).ToList();
            double hs = 9 / zoom;
            foreach (var it in sel)
            {
                if (!it.IsLine)
                {
                    var r = Bounds(it);
                    r.Inflate(3 / zoom, 3 / zoom);
                    var box = new Rectangle { Width = r.Width, Height = r.Height, Stroke = new SolidColorBrush(SelColor), StrokeThickness = 1.5 / zoom, StrokeDashArray = new DoubleCollection { 4, 3 }, IsHitTestVisible = false };
                    InkCanvas.SetLeft(box, r.X); InkCanvas.SetTop(box, r.Y);
                    ink.Children.Add(box);
                }
                if (sel.Count != 1) continue;
                foreach (var h in Handles(it))
                {
                    var hr = new Rectangle { Width = hs, Height = hs, Fill = Brushes.White, Stroke = new SolidColorBrush(SelColor), StrokeThickness = 1.5 / zoom, RadiusX = 2 / zoom, RadiusY = 2 / zoom, IsHitTestVisible = false };
                    InkCanvas.SetLeft(hr, h.X - hs / 2); InkCanvas.SetTop(hr, h.Y - hs / 2);
                    ink.Children.Add(hr);
                }
            }
        }

        // =============================================================== repérage sous la souris

        static double SegDist(Point p, Point a, Point b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, l2 = dx * dx + dy * dy;
            if (l2 < 1e-9) return (p - a).Length;
            double t = Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / l2));
            return (p - new Point(a.X + t * dx, a.Y + t * dy)).Length;
        }

        BoardItem HitItem(Point p, bool shapesOnly, string except)
        {
            for (int i = data.Items.Count - 1; i >= 0; i--)
            {
                var it = data.Items[i];
                if (it.Id == except) continue;
                if (it.IsLine)
                {
                    if (shapesOnly) continue;
                    if (SegDist(p, new Point(it.X, it.Y), new Point(it.X2, it.Y2)) <= Math.Max(7 / zoom, (it.Thick > 0 ? it.Thick : 3) / 2 + 2)) return it;
                }
                else
                {
                    var r = Bounds(it);
                    r.Inflate(3 / zoom, 3 / zoom);
                    if (r.Contains(p)) return it;
                }
            }
            return null;
        }

        int HitHandle(BoardItem it, Point p)
        {
            var hs = Handles(it);
            for (int i = 0; i < hs.Count; i++) if (Math.Abs(hs[i].X - p.X) <= 8 / zoom && Math.Abs(hs[i].Y - p.Y) <= 8 / zoom) return i;
            return -1;
        }

        double SnapV(double v) { return data.Snap ? Math.Round(v / Cell) * Cell : v; }
        Point SnapP(Point p) { return new Point(SnapV(p.X), SnapV(p.Y)); }

        // =============================================================== souris

        Point World(MouseEventArgs e) { return e.GetPosition(ink); }

        void PreviewDown(object s, MouseButtonEventArgs e)
        {
            if (!(e.OriginalSource is TextBox) || e.OriginalSource != editor) { if (editing != null && e.OriginalSource != editor) EndEdit(); }
            if (e.OriginalSource == editor) return;
            viewport.Focus();
            bool space = Keyboard.IsKeyDown(System.Windows.Input.Key.Space);
            if (e.ChangedButton == MouseButton.Middle || (e.ChangedButton == MouseButton.Left && space))
            {
                drag = Drag.Pan;
                panScreen = e.GetPosition(viewport);
                panX = viewX; panY = viewY;
                viewport.CaptureMouse();
                viewport.Cursor = Cursors.SizeAll;
                e.Handled = true;
            }
        }

        void Down(object s, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || drag != Drag.None) return;
            if (tool == "pen" || tool == "marker" || tool == "eraser") return;
            var p = World(e);
            dragStart = p;
            moved = false;

            if (tool == "select")
            {
                if (selected.Count == 1)
                {
                    var one = Find(selected.First());
                    int h = one == null ? -1 : HitHandle(one, p);
                    if (h >= 0)
                    {
                        drag = Drag.Handle; handleItem = one; handleIndex = h; handleRect = Bounds(one);
                        moveOrig = new Dictionary<string, BoardItem> { { one.Id, one.Clone() } };
                        viewport.CaptureMouse(); e.Handled = true; return;
                    }
                }
                var hit = HitItem(p, false, null);
                if (hit != null)
                {
                    if (e.ClickCount == 2 && !hit.IsLine && hit.Type != "image") { selected.Clear(); selected.Add(hit.Id); StartEdit(hit); e.Handled = true; return; }
                    bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                    if (shift) { if (!selected.Remove(hit.Id)) selected.Add(hit.Id); }
                    else if (!selected.Contains(hit.Id)) { selected.Clear(); selected.Add(hit.Id); }
                    drag = Drag.Move;
                    moveOrig = data.Items.Where(i => selected.Contains(i.Id)).ToDictionary(i => i.Id, i => i.Clone());
                    Rebuild();
                    viewport.CaptureMouse(); e.Handled = true; return;
                }
                if ((Keyboard.Modifiers & ModifierKeys.Shift) == 0) selected.Clear();
                drag = Drag.Marquee;
                marquee = new Rect(p, p);
                Rebuild();
                viewport.CaptureMouse(); e.Handled = true; return;
            }

            if (tool == "text" || tool == "postit")
            {
                var hit = HitItem(p, false, null);
                if (hit != null && hit.Type == tool) { StartEdit(hit); e.Handled = true; return; }
                var sp = SnapP(p);
                var it = tool == "text"
                    ? new BoardItem { Id = NewId(), Type = "text", X = sp.X, Y = sp.Y - 14, W = 280, Color = color, Size = 20, Text = "" }
                    : new BoardItem { Id = NewId(), Type = "postit", X = sp.X, Y = sp.Y, W = 200, H = 160, Color = color == Palette[0] ? Palette[3] : color, Size = 16, Text = "" };
                data.Items.Add(it);
                StartEdit(it);
                e.Handled = true;
                return;
            }

            // formes, traits, flèches
            var start = p;
            string from = null;
            if (tool == "line" || tool == "arrow")
            {
                var under = HitItem(p, true, null);
                if (under != null && tool == "arrow") from = under.Id;
                else start = SnapP(p);
            }
            else start = SnapP(p);
            creating = new BoardItem { Id = NewId(), Type = tool, X = start.X, Y = start.Y, X2 = start.X, Y2 = start.Y, Color = color, Thick = thick, From = from };
            data.Items.Add(creating);
            drag = Drag.Create;
            dragStart = start;
            viewport.CaptureMouse();
            e.Handled = true;
        }

        void MoveMouse(object s, MouseEventArgs e)
        {
            if (drag == Drag.None) return;
            if (drag == Drag.Pan)
            {
                var sp = e.GetPosition(viewport);
                viewX = panX - (sp.X - panScreen.X) / zoom;
                viewY = panY - (sp.Y - panScreen.Y) / zoom;
                ApplyView();
                return;
            }
            var p = World(e);
            if ((p - dragStart).Length > 2 / zoom) moved = true;
            if (drag == Drag.Marquee) { marquee = new Rect(dragStart, p); Rebuild(); return; }
            if (drag == Drag.Create && creating != null)
            {
                if (creating.IsLine)
                {
                    var q = (tool == "arrow" && HitItem(p, true, creating.From) != null) ? p : SnapP(p);
                    // Maj : trait droit (horizontal, vertical ou à 45°)
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) q = Straight(dragStart, q);
                    creating.X2 = q.X; creating.Y2 = q.Y;
                }
                else
                {
                    var q = SnapP(p);
                    var r = new Rect(dragStart, q);
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) { double side = Math.Max(r.Width, r.Height); r = new Rect(dragStart, new Point(dragStart.X + Math.Sign(q.X - dragStart.X + 1e-9) * side, dragStart.Y + Math.Sign(q.Y - dragStart.Y + 1e-9) * side)); }
                    creating.X = r.X; creating.Y = r.Y; creating.W = r.Width; creating.H = r.Height;
                }
                Rebuild();
                return;
            }
            if (drag == Drag.Move && moveOrig != null && moveOrig.Count > 0)
            {
                double dx = p.X - dragStart.X, dy = p.Y - dragStart.Y;
                if (data.Snap)
                {
                    var first = moveOrig.Values.First();
                    double ox = first.X, oy = first.Y;
                    dx = SnapV(ox + dx) - ox; dy = SnapV(oy + dy) - oy;
                }
                foreach (var kv in moveOrig)
                {
                    var it = Find(kv.Key); if (it == null) continue;
                    var o = kv.Value;
                    it.X = o.X + dx; it.Y = o.Y + dy;
                    if (it.IsLine)
                    {
                        it.X2 = o.X2 + dx; it.Y2 = o.Y2 + dy;
                        // une flèche déplacée seule se décroche des formes qui ne bougent pas
                        if (it.From != null && !moveOrig.ContainsKey(it.From)) it.From = null;
                        if (it.To != null && !moveOrig.ContainsKey(it.To)) it.To = null;
                    }
                }
                Rebuild();
                return;
            }
            if (drag == Drag.Handle && handleItem != null)
            {
                var it = handleItem;
                if (it.IsLine)
                {
                    var q = HitItem(p, true, it.Id) != null && it.Type == "arrow" ? p : SnapP(p);
                    if (handleIndex == 0) { it.From = null; it.X = q.X; it.Y = q.Y; }
                    else { it.To = null; it.X2 = q.X; it.Y2 = q.Y; }
                }
                else
                {
                    var q = SnapP(p);
                    double l = handleRect.Left, t = handleRect.Top, r = handleRect.Right, b = handleRect.Bottom;
                    int h = handleIndex;
                    if (h == 0 || h == 6 || h == 7) l = Math.Min(q.X, r - 10);
                    if (h == 2 || h == 3 || h == 4) r = Math.Max(q.X, l + 10);
                    if (h == 0 || h == 1 || h == 2) t = Math.Min(q.Y, b - 10);
                    if (h == 4 || h == 5 || h == 6) b = Math.Max(q.Y, t + 10);
                    it.X = l; it.Y = t; it.W = r - l; it.H = b - t;
                }
                Rebuild();
            }
        }

        static Point Straight(Point a, Point b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double ang = Math.Atan2(dy, dx), step = Math.PI / 4;
            ang = Math.Round(ang / step) * step;
            double len = Math.Sqrt(dx * dx + dy * dy);
            return new Point(a.X + Math.Cos(ang) * len, a.Y + Math.Sin(ang) * len);
        }

        void Up(object s, MouseButtonEventArgs e)
        {
            if (drag == Drag.None) return;
            var was = drag;
            drag = Drag.None;
            viewport.ReleaseMouseCapture();
            if (was == Drag.Pan) { viewport.Cursor = tool == "select" ? Cursors.Arrow : (tool == "pen" || tool == "marker" || tool == "eraser") ? null : Cursors.Cross; return; }
            var p = World(e);
            if (was == Drag.Marquee)
            {
                var m = new Rect(dragStart, p);
                if (m.Width > 2 / zoom || m.Height > 2 / zoom)
                    foreach (var it in data.Items) if (m.IntersectsWith(Bounds(it))) selected.Add(it.Id);
                Rebuild();
                return;
            }
            if (was == Drag.Create && creating != null)
            {
                var it = creating;
                creating = null;
                if (it.IsLine)
                {
                    if (it.Type == "arrow")
                    {
                        var under = HitItem(new Point(it.X2, it.Y2), true, it.From);
                        if (under != null) it.To = under.Id;
                    }
                    double len = Math.Sqrt((it.X2 - it.X) * (it.X2 - it.X) + (it.Y2 - it.Y) * (it.Y2 - it.Y));
                    if (len < 8 / zoom && it.To == null) { data.Items.Remove(it); Rebuild(); return; }
                }
                else if (it.W < 8 || it.H < 8)
                {
                    // un simple clic : une forme de taille par défaut
                    it.W = it.Type == "ellipse" ? 120 : 160; it.H = it.Type == "ellipse" ? 120 : 120;
                }
                selected.Clear(); selected.Add(it.Id);
                SetTool("select");
                selected.Add(it.Id);
                Rebuild();
                Commit();
                return;
            }
            if (was == Drag.Handle && handleItem != null)
            {
                var it = handleItem;
                if (it.Type == "arrow")
                {
                    var pt = handleIndex == 0 ? new Point(it.X, it.Y) : new Point(it.X2, it.Y2);
                    var other = handleIndex == 0 ? it.To : it.From;
                    var under = HitItem(pt, true, other);
                    if (under != null) { if (handleIndex == 0) it.From = under.Id; else it.To = under.Id; }
                }
                handleItem = null;
                Rebuild();
                if (moved) Commit();
                return;
            }
            if (was == Drag.Move) { Rebuild(); if (moved) Commit(); }
        }

        void Wheel(object s, MouseWheelEventArgs e)
        {
            if (e.OriginalSource == editor) return;
            var sp = e.GetPosition(viewport);
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) ZoomAt(Math.Pow(1.12, e.Delta / 120.0), sp);
            else if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) { viewX -= e.Delta / zoom * 0.6; ApplyView(); }
            else { viewY -= e.Delta / zoom * 0.6; ApplyView(); }
            e.Handled = true;
        }

        // =============================================================== écrire dans une forme

        void StartEdit(BoardItem it)
        {
            if (editing != null) EndEdit();
            SetToolSilently("select");
            editing = it;
            selected.Clear(); selected.Add(it.Id);
            bool post = it.Type == "postit";
            editor = new TextBox
            {
                Text = it.Text ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0),
                FontSize = it.Size > 0 ? it.Size : (it.Type == "text" ? 20 : 16), Background = Brushes.Transparent,
                Foreground = post ? Br("#1F2937") : it.Type == "text" ? Br(string.IsNullOrEmpty(it.Color) ? Palette[0] : it.Color) : Br("#F3F4F6"),
                CaretBrush = post ? Br("#1F2937") : Brushes.White, FontWeight = it.Type == "text" ? FontWeights.SemiBold : FontWeights.Normal,
                TextAlignment = (it.Type == "rect" || it.Type == "ellipse") ? TextAlignment.Center : TextAlignment.Left,
                VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(0)
            };
            editor.KeyDown += (s, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Escape || (e.Key == System.Windows.Input.Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0)) { EndEdit(); viewport.Focus(); e.Handled = true; }
            };
            editor.TextChanged += (s, e) => { if (editing != null && editing.Type == "text") { editing.Text = editor.Text; MeasureText(editing); PlaceEditor(); } };
            editor.LostKeyboardFocus += (s, e) => { if (editing != null && !editor.IsKeyboardFocusWithin) Dispatcher.BeginInvoke(new Action(() => { if (editing != null && editor != null && !editor.IsKeyboardFocusWithin) EndEdit(); })); };
            Rebuild();
            var ed = editor;
            Dispatcher.BeginInvoke(new Action(() => { ed.Focus(); ed.CaretIndex = ed.Text.Length; }), System.Windows.Threading.DispatcherPriority.Input);
        }

        void SetToolSilently(string t)
        {
            tool = t;
            ApplyInk();
            syncing = true;
            foreach (var kv in toolButtons) kv.Value.IsChecked = kv.Key == tool;
            syncing = false;
            viewport.Cursor = Cursors.Arrow;
        }

        void PlaceEditor()
        {
            if (editing == null || editor == null) return;
            var it = editing;
            var r = Bounds(it);
            if (it.Type == "postit") r = new Rect(r.X + 10, r.Y + 10, Math.Max(20, r.Width - 20), Math.Max(20, r.Height - 20));
            else if (it.Type == "rect" || it.Type == "ellipse") r = new Rect(r.X + 8, r.Y + 8, Math.Max(20, r.Width - 16), Math.Max(20, r.Height - 16));
            editor.Width = r.Width;
            if (it.Type == "text") { editor.Height = double.NaN; editor.MinHeight = r.Height; } else editor.Height = r.Height;
            InkCanvas.SetLeft(editor, r.X); InkCanvas.SetTop(editor, r.Y);
        }

        void EndEdit()
        {
            var it = editing;
            if (it == null) return;
            it.Text = editor != null ? editor.Text : it.Text;
            editing = null;
            if (editor != null && ink.Children.Contains(editor)) ink.Children.Remove(editor);
            editor = null;
            if (it.Type == "text" && string.IsNullOrWhiteSpace(it.Text)) { data.Items.Remove(it); selected.Remove(it.Id); }
            Rebuild();
            Commit();
        }

        // =============================================================== clavier

        void Key(object s, KeyEventArgs e)
        {
            if (editing != null || e.OriginalSource is TextBox) return;
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            var k = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
            if (ctrl)
            {
                switch (k)
                {
                    case System.Windows.Input.Key.Z: Undo(); e.Handled = true; return;
                    case System.Windows.Input.Key.Y: Redo(); e.Handled = true; return;
                    case System.Windows.Input.Key.D: Duplicate(); e.Handled = true; return;
                    case System.Windows.Input.Key.A: SetToolSilently("select"); selected.Clear(); foreach (var it in data.Items) selected.Add(it.Id); Rebuild(); e.Handled = true; return;
                    case System.Windows.Input.Key.V: Paste(); e.Handled = true; return;
                    case System.Windows.Input.Key.D0: case System.Windows.Input.Key.NumPad0: FitAll(); e.Handled = true; return;
                    case System.Windows.Input.Key.OemPlus: case System.Windows.Input.Key.Add: ZoomAt(1.25, Center()); e.Handled = true; return;
                    case System.Windows.Input.Key.OemMinus: case System.Windows.Input.Key.Subtract: ZoomAt(1 / 1.25, Center()); e.Handled = true; return;
                }
                return;
            }
            switch (k)
            {
                case System.Windows.Input.Key.Delete: case System.Windows.Input.Key.Back: DeleteSelected(); e.Handled = true; return;
                case System.Windows.Input.Key.Escape: selected.Clear(); SetTool("select"); Rebuild(); e.Handled = true; return;
                case System.Windows.Input.Key.Enter:
                    if (selected.Count == 1) { var it = Find(selected.First()); if (it != null && !it.IsLine && it.Type != "image") { StartEdit(it); e.Handled = true; } }
                    return;
                case System.Windows.Input.Key.Space: e.Handled = true; return;    // garde l'espace pour déplacer la vue
            }
            var map = new Dictionary<System.Windows.Input.Key, string>
            {
                { System.Windows.Input.Key.V, "select" }, { System.Windows.Input.Key.P, "pen" }, { System.Windows.Input.Key.H, "marker" }, { System.Windows.Input.Key.E, "eraser" },
                { System.Windows.Input.Key.R, "rect" }, { System.Windows.Input.Key.O, "ellipse" }, { System.Windows.Input.Key.L, "line" }, { System.Windows.Input.Key.A, "arrow" },
                { System.Windows.Input.Key.T, "text" }, { System.Windows.Input.Key.N, "postit" }
            };
            string t;
            if (map.TryGetValue(k, out t)) { SetTool(t); e.Handled = true; }
        }

        void DeleteSelected()
        {
            if (editing != null) return;
            if (selected.Count == 0) return;
            data.Items.RemoveAll(i => selected.Contains(i.Id));
            foreach (var l in data.Items.Where(i => i.IsLine))
            {
                if (l.From != null && selected.Contains(l.From)) l.From = null;
                if (l.To != null && selected.Contains(l.To)) l.To = null;
            }
            selected.Clear();
            Rebuild();
            Commit();
        }

        void Duplicate()
        {
            var src = data.Items.Where(i => selected.Contains(i.Id)).ToList();
            if (src.Count == 0) return;
            var ids = new Dictionary<string, string>();
            foreach (var it in src) ids[it.Id] = NewId();
            selected.Clear();
            foreach (var it in src)
            {
                var c = it.Clone();
                c.Id = ids[it.Id];
                c.X += Cell; c.Y += Cell; c.X2 += Cell; c.Y2 += Cell;
                // les flèches gardent leurs accroches si la forme est dupliquée avec elles
                c.From = it.From != null && ids.ContainsKey(it.From) ? ids[it.From] : null;
                c.To = it.To != null && ids.ContainsKey(it.To) ? ids[it.To] : null;
                data.Items.Add(c);
                selected.Add(c.Id);
            }
            Rebuild();
            Commit();
        }

        // =============================================================== images

        static readonly string[] ImageExt = { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff", ".ico" };

        void PickImage()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Choisis une image", Filter = "Images|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.tif;*.tiff|Tous les fichiers|*.*", Multiselect = true };
            if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
            var at = ViewCenterWorld();
            foreach (var f in dlg.FileNames) { AddImageFile(f, at); at = new Point(at.X + 30, at.Y + 30); }
        }

        Point ViewCenterWorld()
        {
            var c = Center();
            return new Point(c.X / zoom + viewX, c.Y / zoom + viewY);
        }

        /// <summary>Copie l'image dans le dossier de la page et la pose sur le tableau, centrée sur « at ».</summary>
        BoardItem AddImageFile(string file, Point at)
        {
            if (!ImageExt.Contains(System.IO.Path.GetExtension(file).ToLowerInvariant())) return null;
            string name;
            if (demo) name = file;
            else
            {
                Directory.CreateDirectory(ImagesDir);
                name = NewId() + System.IO.Path.GetExtension(file).ToLowerInvariant();
                File.Copy(file, System.IO.Path.Combine(ImagesDir, name), true);
            }
            return AddImageItem(name, at);
        }

        BoardItem AddImageItem(string name, Point at)
        {
            var src = LoadImage(name) as BitmapSource;
            double w = 320, h = 240;
            if (src != null && src.PixelWidth > 0)
            {
                w = Math.Min(480, src.PixelWidth); h = w * src.PixelHeight / src.PixelWidth;
                if (h > 480) { h = 480; w = h * src.PixelWidth / src.PixelHeight; }
            }
            var it = new BoardItem { Id = NewId(), Type = "image", Image = name, X = at.X - w / 2, Y = at.Y - h / 2, W = w, H = h };
            data.Items.Add(it);
            SetToolSilently("select");
            selected.Clear(); selected.Add(it.Id);
            Rebuild();
            Commit();
            return it;
        }

        void Paste()
        {
            try
            {
                var at = Mouse.DirectlyOver != null && viewport.IsMouseOver ? Mouse.GetPosition(ink) : ViewCenterWorld();
                if (Clipboard.ContainsFileDropList())
                {
                    foreach (string f in Clipboard.GetFileDropList()) { AddImageFile(f, at); at = new Point(at.X + 30, at.Y + 30); }
                    return;
                }
                if (Clipboard.ContainsImage())
                {
                    var bmp = Clipboard.GetImage();
                    if (bmp == null || demo) return;
                    Directory.CreateDirectory(ImagesDir);
                    var name = NewId() + ".png";
                    using (var fs = File.Create(System.IO.Path.Combine(ImagesDir, name)))
                    {
                        var enc = new PngBitmapEncoder();
                        enc.Frames.Add(BitmapFrame.Create(bmp));
                        enc.Save(fs);
                    }
                    AddImageItem(name, at);
                    return;
                }
                if (Clipboard.ContainsText())
                {
                    var t = Clipboard.GetText();
                    if (string.IsNullOrWhiteSpace(t)) return;
                    var it = new BoardItem { Id = NewId(), Type = "postit", X = at.X - 100, Y = at.Y - 80, W = 200, H = 160, Color = Palette[3], Size = 16, Text = t.Trim() };
                    data.Items.Add(it);
                    SetToolSilently("select");
                    selected.Clear(); selected.Add(it.Id);
                    Rebuild();
                    Commit();
                }
            }
            catch { }
        }

        void DropFiles(object s, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null) return;
            var at = e.GetPosition(ink);
            foreach (var f in files) { try { if (AddImageFile(f, at) != null) at = new Point(at.X + 30, at.Y + 30); } catch { } }
            e.Handled = true;
        }

        // =============================================================== export

        /// <summary>
        /// Le contenu du tableau, prêt à rendre en image (PNG / PDF) : un élément déjà mesuré et placé,
        /// qui commence en (0, 0). bounds = (0, 0, largeur, hauteur) : tout le contenu plus une marge, à l'échelle 1.
        /// </summary>
        public FrameworkElement ExportVisual(out Rect bounds)
        {
            if (editing != null) EndEdit();
            var r = ContentBounds();
            if (r.IsEmpty) r = new Rect(Off, Off, 400, 300);
            r.Inflate(40, 40);
            var exp = new InkCanvas { Width = Area, Height = Area, Background = Brushes.Transparent, EditingMode = InkCanvasEditingMode.None, Strokes = ink.Strokes.Clone() };
            foreach (var it in data.Items) exp.Children.Add(Visual(it));
            AddDims(exp.Children);
            exp.RenderTransform = new TranslateTransform(-r.X, -r.Y);
            var cv = new Canvas();
            cv.Children.Add(exp);
            var outer = new Border { Width = r.Width, Height = r.Height, ClipToBounds = true, Background = BackBrush(data.Grid, 1, r.X, r.Y), Child = cv };
            TextOptions.SetTextFormattingMode(outer, TextFormattingMode.Ideal);
            outer.Measure(new Size(r.Width, r.Height));
            outer.Arrange(new Rect(0, 0, r.Width, r.Height));
            outer.UpdateLayout();
            bounds = new Rect(0, 0, r.Width, r.Height);
            return outer;
        }

        // =============================================================== exemple (rendus)

        static BoardData DemoData()
        {
            double o = Off;
            var items = new List<BoardItem>
            {
                new BoardItem { Id = "titre", Type = "text", X = o, Y = o - 70, W = 520, Size = 26, Color = Palette[0], Text = "Plan de l'appartement" },
                new BoardItem { Id = "chambre", Type = "rect", X = o, Y = o, W = 320, H = 240, Color = Palette[5], Thick = 3, Text = "Chambre" },
                new BoardItem { Id = "salon", Type = "rect", X = o + 320, Y = o, W = 400, H = 240, Color = Palette[4], Thick = 3, Text = "Salon" },
                new BoardItem { Id = "cuisine", Type = "rect", X = o + 320, Y = o + 240, W = 200, H = 160, Color = Palette[2], Thick = 3, Text = "Cuisine" },
                new BoardItem { Id = "table", Type = "ellipse", X = o + 560, Y = o + 140, W = 120, H = 80, Color = Palette[3], Thick = 2, Text = "Table" },
                new BoardItem { Id = "mur", Type = "line", X = o, Y = o + 320, X2 = o + 280, Y2 = o + 320, Color = Palette[0], Thick = 2 },
                new BoardItem { Id = "p1", Type = "postit", X = o + 820, Y = o - 40, W = 220, H = 150, Color = Palette[3], Size = 16, Text = "À acheter :\n• 2 pots de peinture blanche\n• un rouleau\n• du scotch de masquage" },
                new BoardItem { Id = "p2", Type = "postit", X = o + 820, Y = o + 170, W = 220, H = 130, Color = Palette[7], Size = 16, Text = "Idée : le bureau contre la fenêtre de la chambre" },
                new BoardItem { Id = "f1", Type = "arrow", From = "p2", To = "chambre", Color = Palette[7], Thick = 3 },
                new BoardItem { Id = "f2", Type = "arrow", From = "p1", To = "salon", Color = Palette[3], Thick = 3 },
            };
            // un tour de stylo rouge autour de la cuisine
            var pts = new System.Windows.Input.StylusPointCollection();
            for (int i = 0; i <= 48; i++)
            {
                double a = i / 48.0 * Math.PI * 2.1;
                pts.Add(new System.Windows.Input.StylusPoint(o + 420 + Math.Cos(a) * (130 + i * 0.6), o + 320 + Math.Sin(a) * (105 + i * 0.4)));
            }
            var strokes = new StrokeCollection { new Stroke(pts, new DrawingAttributes { Color = C(Palette[1]), Width = 3, Height = 3, FitToCurve = true }) };
            var hl = new System.Windows.Input.StylusPointCollection { new System.Windows.Input.StylusPoint(o + 4, o - 30), new System.Windows.Input.StylusPoint(o + 330, o - 30) };
            strokes.Add(new Stroke(hl, new DrawingAttributes { Color = C(Palette[3]), Width = 18, Height = 18, IsHighlighter = true, StylusTip = StylusTip.Rectangle }));
            return new BoardData { Items = items, Ink = ToBase64(strokes), Grid = true, Snap = true, Dims = true, Scale = 0.5 };
        }

        // =============================================================== test sans fenêtre

        /// <summary>--notes-test rapport.txt : crée un tableau dans un dossier temporaire, l'enregistre, le relit, annule, exporte. Rien n'est gardé.</summary>
        public static void SelfTest(string report)
        {
            var log = new List<string>();
            int ok = 0, total = 0;
            Action<bool, string> check = (b, what) => { total++; if (b) ok++; log.Add((b ? "OK   " : "ÉCHEC ") + what); };
            var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "md-tableau-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                if (Application.Current == null)
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    try { app.Resources.MergedDictionaries.Add((ResourceDictionary)Program.LoadXaml("Theme.xaml")); } catch { }
                }
                Directory.CreateDirectory(dir);
                var file = System.IO.Path.Combine(dir, "test.board.json");
                var imgs = System.IO.Path.Combine(dir, "images");
                var page = new NotePage { Id = "test", Kind = "board", Title = "Test", Folder = "", Color = "" };

                var b = new BoardView(page, false, file, imgs);
                check(b.data.Items.Count == 0 && b.data.Grid, "Tableau neuf : vide, grille active");
                var demoData = DemoData();
                b.data.Items = demoData.Items; b.data.Dims = true; b.data.Snap = true; b.data.Scale = 0.5;
                b.ink.Strokes = FromBase64(demoData.Ink);
                b.Rebuild();
                b.Commit();
                check(b.undo.Count == 1, "Une modification = un point d'annulation");

                // une image (petit PNG fabriqué) copiée dans le dossier de la page
                var png = System.IO.Path.Combine(dir, "source.png");
                var wb = new WriteableBitmap(40, 20, 96, 96, PixelFormats.Bgra32, null);
                var px = new byte[40 * 20 * 4]; for (int i = 0; i < px.Length; i += 4) { px[i] = 255; px[i + 3] = 255; }
                wb.WritePixels(new Int32Rect(0, 0, 40, 20), px, 40 * 4, 0);
                using (var fs = File.Create(png)) { var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(wb)); enc.Save(fs); }
                var im = b.AddImageFile(png, new Point(Off + 1200, Off + 400));
                check(im != null && File.Exists(System.IO.Path.Combine(imgs, im.Image)), "Image copiée dans le dossier de la page");
                check(im != null && Math.Abs(im.W / im.H - 2) < 0.01, "Image posée à ses proportions");

                var arrow = b.data.Items.First(i => i.Id == "f1");
                var target = b.data.Items.First(i => i.Id == "chambre");
                var tr = new Rect(target.X, target.Y, target.W, target.H); tr.Inflate(8, 8);
                check(tr.Contains(new Point(arrow.X2, arrow.Y2)), "Flèche accrochée : sa pointe touche le bord de la forme");
                double oldX2 = arrow.X2;
                target.X += 200; b.Rebuild();
                check(Math.Abs(arrow.X2 - oldX2 - 200) < 60 && arrow.To == "chambre", "La flèche suit la forme déplacée");
                target.X -= 200; b.Rebuild();

                b.Save();
                check(File.Exists(file), "Fichier .board.json écrit");
                check((page.Preview ?? "").Contains("Chambre") && page.Preview.Contains("peinture"), "Aperçu de recherche rempli");

                var b2 = new BoardView(page, false, file, imgs);
                check(b2.data.Items.Count == b.data.Items.Count, "Relecture : même nombre d'éléments (" + b2.data.Items.Count + ")");
                check(b2.ink.Strokes.Count == 2, "Relecture : traits à main levée conservés");
                var a2 = b2.data.Items.FirstOrDefault(i => i.Id == "f1");
                check(a2 != null && a2.From == "p2" && a2.To == "chambre", "Relecture : accroches des flèches conservées");
                check(b2.data.Dims && b2.data.Snap && b2.data.Grid && Math.Abs(b2.data.Scale - 0.5) < 1e-9, "Relecture : grille, aimant, cotes et échelle");
                check(b2.data.Items.Any(i => i.Type == "postit" && i.Text.Contains("peinture")), "Relecture : texte des post-it");

                check(b2.Meters(160) == (2.0).ToString("0.00", Fr) + " m", "Cotes : 4 carreaux à 0,5 m = 2,00 m");

                int n = b2.data.Items.Count;
                b2.selected.Add("salon");
                b2.DeleteSelected();
                check(b2.data.Items.Count == n - 1 && b2.data.Items.First(i => i.Id == "f2").To == null, "Supprimer : la forme part, la flèche se décroche");
                b2.Undo();
                check(b2.data.Items.Count == n && b2.data.Items.First(i => i.Id == "f2").To == "salon", "Annuler : tout revient, accroche comprise");
                b2.Redo();
                check(b2.data.Items.Count == n - 1, "Rétablir");
                b2.Undo();
                b2.selected.Clear(); b2.selected.Add("chambre"); b2.selected.Add("f1"); b2.selected.Add("p2");
                b2.Duplicate();
                var dupArrow = b2.data.Items.Where(i => i.Type == "arrow" && i.Id != "f1" && i.Id != "f2").FirstOrDefault();
                check(dupArrow != null && dupArrow.To != null && dupArrow.To != "chambre" && dupArrow.From != "p2", "Dupliquer : la flèche copiée s'accroche aux copies");

                Rect bounds;
                var v = b2.ExportVisual(out bounds);
                check(bounds.Width > 1000 && bounds.Height > 300, "Export : contenu entier (" + (int)bounds.Width + " × " + (int)bounds.Height + ")");
                var rtb = new RenderTargetBitmap((int)bounds.Width, (int)bounds.Height, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(v);
                var buf = new byte[(int)bounds.Width * (int)bounds.Height * 4];
                rtb.CopyPixels(buf, (int)bounds.Width * 4, 0);
                int lit = 0; for (int i = 0; i < buf.Length; i += 4) if (buf[i] > 150 && buf[i + 1] > 150) lit++;
                check(lit > 500, "Export : l'image rendue contient le dessin");

                var demoBoard = new BoardView(new NotePage { Id = "demo", Kind = "board" }, true);
                demoBoard.Save();
                check(!File.Exists(Store.ContentFile(new NotePage { Id = "demo", Kind = "board" })), "Démo : rien n'est écrit");
            }
            catch (Exception ex) { total++; log.Add("ÉCHEC exception : " + ex); }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
            log.Add(ok + "/" + total + " contrôles réussis");
            File.WriteAllLines(report, log, new UTF8Encoding(false));
        }
    }
}
