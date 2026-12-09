using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyDashboard.NotesApp
{
    /// <summary>Une note : texte mis en forme (titres, gras, listes, cases à cocher, surligneur), enregistré en XamlPackage.</summary>
    public class NoteEditor : Grid
    {
        public const string Unchecked = "☐", Checked = "☑";
        readonly NotePage page;
        readonly bool demo;
        readonly RichTextBox box = new RichTextBox();
        bool loading;
        public event Action Changed;

        public NoteEditor(NotePage page, bool demo)
        {
            this.page = page; this.demo = demo;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());

            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            bar.Children.Add(Tool("", "Titre", "Titre (gros)", () => Heading(24)));
            bar.Children.Add(Tool("", "Sous-titre", "Sous-titre", () => Heading(18)));
            bar.Children.Add(Tool("", "Texte", "Texte normal", () => Heading(0)));
            bar.Children.Add(Sep());
            bar.Children.Add(Tool("", null, "Gras (Ctrl+B)", () => EditingCommands.ToggleBold.Execute(null, box)));
            bar.Children.Add(Tool("", null, "Italique (Ctrl+I)", () => EditingCommands.ToggleItalic.Execute(null, box)));
            bar.Children.Add(Tool("", null, "Souligné (Ctrl+U)", () => EditingCommands.ToggleUnderline.Execute(null, box)));
            bar.Children.Add(Tool("", null, "Surligner", Highlight));
            bar.Children.Add(Sep());
            bar.Children.Add(Tool("", "Liste", "Liste à puces", () => EditingCommands.ToggleBullets.Execute(null, box)));
            bar.Children.Add(Tool("", "Numéros", "Liste numérotée", () => EditingCommands.ToggleNumbering.Execute(null, box)));
            bar.Children.Add(Tool("", "Case à cocher", "Ajoute une case à cocher au début de la ligne (clic dessus pour cocher)", AddCheckbox));
            bar.Children.Add(Tool("", "Image", "Insère une image (tu peux aussi la coller avec Ctrl+V ou la glisser ici)", PickImage));
            bar.Children.Add(Tool("", "Date", "Insère la date et l'heure", () => box.Selection.Text = DateTime.Now.ToString("dd/MM/yyyy HH:mm") + " "));
            Children.Add(bar);

            box.SetResourceReference(Control.ForegroundProperty, "Text");
            box.Background = Brushes.Transparent;
            box.BorderThickness = new Thickness(0);
            box.CaretBrush = (Brush)Application.Current.FindResource("Text");
            box.FontSize = 14.5;
            box.AcceptsTab = true;
            box.Padding = new Thickness(4, 6, 4, 40);
            box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            box.SpellCheck.IsEnabled = !demo;
            box.Language = System.Windows.Markup.XmlLanguage.GetLanguage("fr-FR");
            box.Document = new FlowDocument { PagePadding = new Thickness(0), LineHeight = double.NaN };
            box.TextChanged += (s, e) => { if (!loading) { var h = Changed; if (h != null) h(); } };
            box.PreviewMouseLeftButtonUp += ToggleCheckbox;
            box.PreviewKeyDown += KeyEnter;
            DataObject.AddPastingHandler(box, OnPaste);
            box.AddHandler(DragOverEvent, new DragEventHandler((s, e) => { if (DroppedImage(e.Data) != null) { e.Effects = DragDropEffects.Copy; e.Handled = true; } }), true);
            box.AddHandler(DropEvent, new DragEventHandler((s, e) => { var f = DroppedImage(e.Data); if (f != null) { e.Handled = true; var img = LoadImage(f); if (img != null) InsertImage(img); } }), true);
            var card = Ui.Card(box, new Thickness(18, 12, 10, 4));
            SetRow(card, 1);
            Children.Add(card);
            Load();
        }

        public RichTextBox Box { get { return box; } }

        // =============================================================== images

        static readonly string[] ImageExt = { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff" };

        static string DroppedImage(IDataObject d)
        {
            if (!d.GetDataPresent(DataFormats.FileDrop)) return null;
            var files = d.GetData(DataFormats.FileDrop) as string[];
            return files == null ? null : files.FirstOrDefault(f => ImageExt.Contains(Path.GetExtension(f).ToLowerInvariant()));
        }

        static BitmapSource LoadImage(string file)
        {
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.UriSource = new Uri(file); bi.EndInit(); bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        void OnPaste(object sender, DataObjectPastingEventArgs e)
        {
            var d = e.DataObject;
            BitmapSource img = null;
            var file = DroppedImage(d);
            if (file != null) img = LoadImage(file);
            else if (d.GetDataPresent(DataFormats.UnicodeText) || d.GetDataPresent(DataFormats.Rtf)) return;   // du texte : collage normal
            else if (d.GetDataPresent("PNG"))
            {
                try { var s = d.GetData("PNG") as Stream; if (s != null) img = BitmapDecoder.Create(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0]; } catch { }
            }
            if (img == null && d.GetDataPresent(DataFormats.Bitmap)) try { img = d.GetData(DataFormats.Bitmap) as BitmapSource; } catch { }
            if (img == null) return;
            e.CancelCommand();
            InsertImage(img);
        }

        void PickImage()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp;*.tif;*.tiff", Title = "Insérer une image" };
            if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
            var img = LoadImage(dlg.FileName);
            if (img != null) InsertImage(img);
        }

        /// <summary>Insère une image sous la ligne du curseur (réduite à 1600 px de large au plus, gardée dans la note).</summary>
        public void InsertImage(BitmapSource src)
        {
            if (src.PixelWidth > 1600) { double k = 1600.0 / src.PixelWidth; src = new TransformedBitmap(src, new ScaleTransform(k, k)); }
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(src));
            var ms = new MemoryStream();
            enc.Save(ms); ms.Position = 0;
            var bi = new BitmapImage();
            bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.StreamSource = ms; bi.EndInit(); bi.Freeze();
            var img = new Image { Source = bi, Stretch = Stretch.Uniform, MaxWidth = Math.Min(bi.PixelWidth, 640), HorizontalAlignment = HorizontalAlignment.Left };
            var block = new BlockUIContainer(img) { Margin = new Thickness(0, 6, 0, 6) };
            var cur = box.CaretPosition.Paragraph;
            if (cur != null) cur.SiblingBlocks.InsertAfter(cur, block); else box.Document.Blocks.Add(block);
            var next = new Paragraph();
            block.SiblingBlocks.InsertAfter(block, next);
            box.CaretPosition = next.ContentStart;
            box.Focus();
            var h = Changed; if (h != null) h();
        }

        static Button Tool(string glyph, string text, string tip, Action a)
        {
            var b = Ui.Button("Ghost", text == null ? (object)Ui.Icon(glyph, 13) : Ui.IconLabel(glyph, text), a);
            b.Padding = new Thickness(text == null ? 9 : 11, 6, text == null ? 9 : 12, 6);
            b.Margin = new Thickness(0, 0, 6, 6);
            b.ToolTip = tip;
            b.Focusable = false;
            return b;
        }

        static UIElement Sep() { var r = new Border { Width = 1, Height = 22, Margin = new Thickness(4, 0, 10, 6) }; r.SetResourceReference(Border.BackgroundProperty, "Line"); return r; }

        // =============================================================== chargement / enregistrement

        void Load()
        {
            loading = true;
            try
            {
                if (demo) { FillDemo(box.Document); return; }
                var f = Store.ContentFile(page);
                bool failed;
                SafeFile.Load(f, b =>
                {
                    box.Document.Blocks.Clear();
                    using (var s = new MemoryStream(b))
                        new TextRange(box.Document.ContentStart, box.Document.ContentEnd).Load(s, DataFormats.XamlPackage);
                    return "ok";
                }, out failed);
                if (failed)
                {
                    // la note existe mais ne se lit pas : on ne l'ouvre pas vide, sinon la première frappe enregistrerait ce vide par-dessus
                    unreadable = true;
                    box.IsReadOnly = true;
                    box.Document.Blocks.Clear();
                    box.Document.Blocks.Add(new Paragraph(new Run("Cette note n'a pas pu être lue. Elle n'est pas modifiée : ferme-la et rouvre-la un peu plus tard. Son fichier est gardé tel quel dans le dossier des notes.")));
                }
                Normalize(box.Document);
            }
            catch { }
            finally { loading = false; }
        }

        /// <summary>Vrai si le fichier de la note existe mais n'a pas pu être lu : rien n'est alors enregistré par-dessus.</summary>
        public bool Unreadable { get { return unreadable; } }
        bool unreadable;

        /// <summary>Le thème décide de la couleur du texte : on retire celle gravée par l'enregistrement.</summary>
        static void Normalize(FlowDocument d)
        {
            d.PagePadding = new Thickness(0);
            d.ClearValue(FlowDocument.ForegroundProperty);
            d.ClearValue(FlowDocument.BackgroundProperty);
        }

        public void Save()
        {
            if (unreadable) return;   // rien n'a été chargé : ne pas écraser la note par le message affiché
            page.Preview = PlainText(box.Document);
            page.Touch();
            if (demo) return;
            Directory.CreateDirectory(Store.PagesDir);
            using (var s = new MemoryStream())
            {
                new TextRange(box.Document.ContentStart, box.Document.ContentEnd).Save(s, DataFormats.XamlPackage);
                SafeFile.Write(Store.ContentFile(page), s.ToArray());   // d'un coup, l'ancienne version reste en .bak
            }
        }

        public static string PlainText(FlowDocument d)
        {
            var t = new TextRange(d.ContentStart, d.ContentEnd).Text ?? "";
            t = t.Replace("\r", "").Trim();
            return t.Length > 4000 ? t.Substring(0, 4000) : t;
        }

        /// <summary>Note rapide : ajoute un paragraphe daté à la fin d'une note, sans l'ouvrir.</summary>
        public static void Append(NotePage p, string text)
        {
            var d = new FlowDocument();
            var f = Store.ContentFile(p);
            bool failed;
            SafeFile.Load(f, b =>
            {
                d.Blocks.Clear();
                using (var s = new MemoryStream(b)) new TextRange(d.ContentStart, d.ContentEnd).Load(s, DataFormats.XamlPackage);
                return "ok";
            }, out failed);
            // note illisible : on n'ajoute rien, sinon elle serait réduite à cette seule ligne
            if (failed) throw new IOException("la note « " + p.Title + " » n'a pas pu être lue, rien n'a été ajouté.");
            var head = new Paragraph(new Run(DateTime.Now.ToString("dddd d MMMM, HH:mm", new System.Globalization.CultureInfo("fr-FR")))) { FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 2) };
            head.Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));
            d.Blocks.Add(head);
            foreach (var line in text.Replace("\r", "").Split('\n')) d.Blocks.Add(new Paragraph(new Run(line)) { Margin = new Thickness(0) });
            Directory.CreateDirectory(Store.PagesDir);
            using (var s = new MemoryStream())
            {
                new TextRange(d.ContentStart, d.ContentEnd).Save(s, DataFormats.XamlPackage);
                SafeFile.Write(f, s.ToArray());
            }
            p.Preview = PlainText(d);
            p.Touch();
        }

        // =============================================================== mise en forme

        IEnumerable<Paragraph> SelectedParagraphs()
        {
            var start = box.Selection.Start.Paragraph;
            var end = box.Selection.End.Paragraph;
            if (start == null) yield break;
            Block b = start;
            while (b != null)
            {
                var p = b as Paragraph;
                if (p != null) yield return p;
                if (b == end || end == null) yield break;
                b = b.NextBlock;
            }
        }

        void Heading(double size)
        {
            foreach (var p in SelectedParagraphs().ToList())
            {
                if (size <= 0) { p.ClearValue(TextElement.FontSizeProperty); p.ClearValue(TextElement.FontWeightProperty); p.Margin = new Thickness(0, 0, 0, 6); }
                else { p.FontSize = size; p.FontWeight = size >= 22 ? FontWeights.Bold : FontWeights.SemiBold; p.Margin = new Thickness(0, size >= 22 ? 14 : 10, 0, 6); }
            }
            box.Focus();
        }

        void Highlight()
        {
            var sel = box.Selection;
            if (sel.IsEmpty) return;
            var cur = sel.GetPropertyValue(TextElement.BackgroundProperty) as SolidColorBrush;
            sel.ApplyPropertyValue(TextElement.BackgroundProperty, cur != null && cur.Color.A > 0 ? null : new SolidColorBrush(Color.FromArgb(0x66, 0xFA, 0xCC, 0x15)));
            box.Focus();
        }

        void AddCheckbox()
        {
            foreach (var p in SelectedParagraphs().ToList())
            {
                var first = new TextRange(p.ContentStart, p.ContentEnd).Text;
                if (first.StartsWith(Unchecked) || first.StartsWith(Checked)) continue;
                p.ContentStart.InsertTextInRun(Unchecked + " ");
            }
            box.Focus();
        }

        /// <summary>Entrée sur une ligne à case à cocher : la ligne suivante en a une aussi (et Entrée sur une case vide la retire).</summary>
        void KeyEnter(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return;
            var p = box.CaretPosition.Paragraph;
            if (p == null) return;
            var text = new TextRange(p.ContentStart, p.ContentEnd).Text;
            if (!(text.StartsWith(Unchecked) || text.StartsWith(Checked))) return;
            if (text.Trim().Length <= 1)
            {
                new TextRange(p.ContentStart, p.ContentEnd).Text = "";
                e.Handled = true;
                return;
            }
            e.Handled = true;
            box.CaretPosition = box.CaretPosition.InsertParagraphBreak();
            var np = box.CaretPosition.Paragraph;
            if (np != null)
            {
                np.ContentStart.InsertTextInRun(Unchecked + " ");
                box.CaretPosition = np.ContentEnd;
            }
        }

        void ToggleCheckbox(object sender, MouseButtonEventArgs e)
        {
            if (!box.Selection.IsEmpty) return;
            var pos = box.GetPositionFromPoint(e.GetPosition(box), false);
            if (pos == null || pos.Paragraph == null) return;
            var p = pos.Paragraph;
            var start = p.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
            var after = start.GetPositionAtOffset(1, LogicalDirection.Forward);
            if (after == null) return;
            var r = new TextRange(start, after);
            if (r.Text != Unchecked && r.Text != Checked) return;
            // seulement un clic sur la case elle-même
            var rect = start.GetCharacterRect(LogicalDirection.Forward);
            var pt = e.GetPosition(box);
            if (pt.X > rect.Right + 18 || pt.X < rect.Left - 4) return;
            bool on = r.Text == Unchecked;
            r.Text = on ? Checked : Unchecked;
            var rest = new TextRange(r.End, p.ContentEnd);
            rest.ApplyPropertyValue(Inline.TextDecorationsProperty, on ? TextDecorations.Strikethrough : null);
            rest.ApplyPropertyValue(TextElement.ForegroundProperty, on ? (object)new SolidColorBrush(Color.FromRgb(0x8B, 0x93, 0xA7)) : Application.Current.FindResource("Text"));
            e.Handled = true;
        }

        // =============================================================== export

        /// <summary>Les pages de la note en images (fond blanc, texte noir, format A4 étroit).</summary>
        public List<BitmapSource> RenderPages(double dpi)
        {
            var copy = new FlowDocument();
            var range = new TextRange(box.Document.ContentStart, box.Document.ContentEnd);
            using (var ms = new MemoryStream())
            {
                range.Save(ms, DataFormats.XamlPackage);
                ms.Position = 0;
                new TextRange(copy.ContentStart, copy.ContentEnd).Load(ms, DataFormats.XamlPackage);
            }
            copy.Foreground = Brushes.Black;
            copy.Background = Brushes.White;
            copy.FontFamily = (FontFamily)Application.Current.FindResource("Ui");
            copy.FontSize = 14.5;
            copy.PageWidth = 794; copy.PageHeight = 1123;       // A4 à 96 ppp
            copy.PagePadding = new Thickness(64, 64, 64, 64);
            copy.ColumnWidth = double.PositiveInfinity;
            // titre en tête
            var title = new Paragraph(new Run(page.Title ?? "")) { FontSize = 26, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 14) };
            if (copy.Blocks.FirstBlock != null) copy.Blocks.InsertBefore(copy.Blocks.FirstBlock, title); else copy.Blocks.Add(title);
            foreach (var run in AllInlines(copy)) if (run.Foreground is SolidColorBrush && ((SolidColorBrush)run.Foreground).Color.R > 0xC0 && ((SolidColorBrush)run.Foreground).Color.G > 0xC0) run.Foreground = Brushes.Black;
            var pag = ((IDocumentPaginatorSource)copy).DocumentPaginator;
            pag.ComputePageCount();
            var res = new List<BitmapSource>();
            double k = dpi / 96.0;
            for (int i = 0; i < pag.PageCount && i < 60; i++)
            {
                var dp = pag.GetPage(i);
                var bmp = new RenderTargetBitmap((int)(794 * k), (int)(1123 * k), dpi, dpi, PixelFormats.Pbgra32);
                var bg = new DrawingVisual();
                using (var dc = bg.RenderOpen()) dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 794, 1123));
                bmp.Render(bg);
                bmp.Render(dp.Visual);
                bmp.Freeze();
                res.Add(bmp);
            }
            return res;
        }

        static IEnumerable<TextElement> AllInlines(FlowDocument d)
        {
            var nav = d.ContentStart;
            while (nav != null && nav.CompareTo(d.ContentEnd) < 0)
            {
                if (nav.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.ElementStart)
                {
                    var el = nav.GetAdjacentElement(LogicalDirection.Forward) as TextElement;
                    if (el != null) yield return el;
                }
                nav = nav.GetNextContextPosition(LogicalDirection.Forward);
            }
        }

        // =============================================================== démo

        static void FillDemo(FlowDocument d)
        {
            Func<string, double, Paragraph> h = (t, s) => new Paragraph(new Run(t)) { FontSize = s, FontWeight = s >= 22 ? FontWeights.Bold : FontWeights.SemiBold, Margin = new Thickness(0, s >= 22 ? 4 : 12, 0, 6) };
            Func<string, Paragraph> p = t => new Paragraph(new Run(t)) { Margin = new Thickness(0, 0, 0, 6) };
            d.Blocks.Add(h("Soirée Rust samedi", 24));
            var intro = new Paragraph { Margin = new Thickness(0, 0, 0, 6) };
            intro.Inlines.Add(new Run("Wipe à "));
            intro.Inlines.Add(new Bold(new Run("20h")));
            intro.Inlines.Add(new Run(" sur le serveur onegrid. On part sur la "));
            intro.Inlines.Add(new Run("map01") { Background = new SolidColorBrush(Color.FromArgb(0x66, 0xFA, 0xCC, 0x15)) });
            intro.Inlines.Add(new Run(", base près du Scrap Fort."));
            d.Blocks.Add(intro);
            d.Blocks.Add(h("À faire avant", 18));
            var done = p(Checked + " Mettre à jour le serveur");
            d.Blocks.Add(done);
            var rest = new TextRange(done.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetPositionAtOffset(1), done.ContentEnd);
            rest.ApplyPropertyValue(Inline.TextDecorationsProperty, TextDecorations.Strikethrough);
            rest.ApplyPropertyValue(TextElement.ForegroundProperty, new SolidColorBrush(Color.FromRgb(0x8B, 0x93, 0xA7)));
            d.Blocks.Add(p(Unchecked + " Prévenir les 7 sur Discord"));
            d.Blocks.Add(p(Unchecked + " Tester la nouvelle rad avec le Banc d'Essai"));
            d.Blocks.Add(h("Rôles", 18));
            var list = new List { MarkerStyle = TextMarkerStyle.Disc, Margin = new Thickness(0, 0, 0, 6) };
            foreach (var t in new[] { "Scotty : base et électricité", "Max : farm soufre", "Léo : PvP et recherche" }) list.ListItems.Add(new ListItem(new Paragraph(new Run(t)) { Margin = new Thickness(0) }));
            d.Blocks.Add(list);
        }
    }
}
