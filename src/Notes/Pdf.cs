using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyDashboard.NotesApp
{
    /// <summary>Export des pages : PNG, et PDF fait maison (une image JPEG par page, sans bibliothèque).</summary>
    public static class Export
    {
        /// <summary>Rend un élément en image (fond sombre ou clair), à l'échelle donnée.</summary>
        public static BitmapSource Render(FrameworkElement el, Rect bounds, double scale, Brush background)
        {
            int w = Math.Max(1, (int)Math.Ceiling(bounds.Width * scale)), h = Math.Max(1, (int)Math.Ceiling(bounds.Height * scale));
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(background, null, new Rect(0, 0, w, h));
                var vb = new VisualBrush(el) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = bounds };
                dc.PushTransform(new ScaleTransform(scale, scale));
                dc.DrawRectangle(vb, null, new Rect(0, 0, bounds.Width, bounds.Height));
                dc.Pop();
            }
            var bmp = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }

        public static void Png(BitmapSource img, string path)
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(img));
            using (var f = File.Create(path)) enc.Save(f);
        }

        /// <summary>Plusieurs images les unes sous les autres (les pages d'une note en un seul PNG).</summary>
        public static BitmapSource Stack(List<BitmapSource> pages)
        {
            if (pages.Count == 1) return pages[0];
            int w = 0, h = 0;
            foreach (var p in pages) { w = Math.Max(w, p.PixelWidth); h += p.PixelHeight; }
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                double y = 0;
                foreach (var p in pages) { dc.DrawImage(p, new Rect(0, y, p.PixelWidth, p.PixelHeight)); y += p.PixelHeight; }
            }
            var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }

        /// <summary>PDF : une page par image, à la taille de l'image (dpi = résolution de rendu).</summary>
        public static void Pdf(List<BitmapSource> pages, double dpi, string path)
        {
            var objs = new List<byte[]>();          // objets 1..n
            var ascii = Encoding.ASCII;
            var ci = CultureInfo.InvariantCulture;
            int n = pages.Count;
            // 1 = catalogue, 2 = arbre des pages, puis pour chaque page : page, contenu, image
            var kids = new StringBuilder();
            for (int i = 0; i < n; i++) kids.Append((3 + i * 3) + " 0 R ");
            objs.Add(ascii.GetBytes("<< /Type /Catalog /Pages 2 0 R >>"));
            objs.Add(ascii.GetBytes("<< /Type /Pages /Kids [" + kids.ToString().Trim() + "] /Count " + n + " >>"));
            for (int i = 0; i < n; i++)
            {
                var img = pages[i];
                double pw = img.PixelWidth * 72.0 / dpi, ph = img.PixelHeight * 72.0 / dpi;
                string w = pw.ToString("0.##", ci), h = ph.ToString("0.##", ci);
                int pageObj = 3 + i * 3, contentObj = pageObj + 1, imgObj = pageObj + 2;
                objs.Add(ascii.GetBytes("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 " + w + " " + h + "] /Resources << /XObject << /Im" + i + " " + imgObj + " 0 R >> >> /Contents " + contentObj + " 0 R >>"));
                var content = ascii.GetBytes("q " + w + " 0 0 " + h + " 0 0 cm /Im" + i + " Do Q");
                objs.Add(Join(ascii.GetBytes("<< /Length " + content.Length + " >>\nstream\n"), content, ascii.GetBytes("\nendstream")));
                // sans transparence : le JPEG n'en a pas
                var flat = new FormatConvertedBitmap(img, PixelFormats.Bgr24, null, 0);
                var enc = new JpegBitmapEncoder { QualityLevel = 92 };
                enc.Frames.Add(BitmapFrame.Create(flat));
                byte[] jpg;
                using (var ms = new MemoryStream()) { enc.Save(ms); jpg = ms.ToArray(); }
                objs.Add(Join(ascii.GetBytes("<< /Type /XObject /Subtype /Image /Width " + img.PixelWidth + " /Height " + img.PixelHeight
                    + " /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length " + jpg.Length + " >>\nstream\n"), jpg, ascii.GetBytes("\nendstream")));
            }
            using (var f = File.Create(path))
            {
                var offsets = new List<long>();
                Write(f, ascii.GetBytes("%PDF-1.4\n%\xE2\xE3\xCF\xD3\n"));
                for (int i = 0; i < objs.Count; i++)
                {
                    offsets.Add(f.Position);
                    Write(f, ascii.GetBytes((i + 1) + " 0 obj\n"));
                    Write(f, objs[i]);
                    Write(f, ascii.GetBytes("\nendobj\n"));
                }
                long xref = f.Position;
                var sb = new StringBuilder();
                sb.Append("xref\n0 " + (objs.Count + 1) + "\n0000000000 65535 f \n");
                foreach (var o in offsets) sb.Append(o.ToString("0000000000") + " 00000 n \n");
                sb.Append("trailer\n<< /Size " + (objs.Count + 1) + " /Root 1 0 R >>\nstartxref\n" + xref + "\n%%EOF\n");
                Write(f, ascii.GetBytes(sb.ToString()));
            }
        }

        static void Write(Stream s, byte[] b) { s.Write(b, 0, b.Length); }

        static byte[] Join(params byte[][] parts)
        {
            int len = 0; foreach (var p in parts) len += p.Length;
            var r = new byte[len]; int o = 0;
            foreach (var p in parts) { Buffer.BlockCopy(p, 0, r, o, p.Length); o += p.Length; }
            return r;
        }

        /// <summary>Un nom de fichier propre tiré du titre.</summary>
        public static string SafeName(string title)
        {
            var s = string.IsNullOrWhiteSpace(title) ? "Page" : title.Trim();
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '-');
            return s.Length > 80 ? s.Substring(0, 80) : s;
        }
    }
}
