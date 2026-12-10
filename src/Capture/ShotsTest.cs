using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyDashboard.CaptureApp
{
    /// <summary>--images-test rapport dossier : recollage d'une capture défilante, annotations (flou, recadrage), lecture du texte.
    /// --annotate-render f.png : dessine la fenêtre d'annotation avec des marques d'exemple. Rien ne s'affiche, rien n'est envoyé.</summary>
    public static class ShotsTest
    {
        public static void Run(string outFile, string dir)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            try
            {
                Directory.CreateDirectory(dir);
                // ---- défilante : une « page » de 3000 px vue par une fenêtre de 600 px, en-tête et pied fixes, barre de défilement qui bouge
                const int W = 800, PAGE = 3000, HEAD = 60, FOOT = 40, VIEW = 600, BODY = VIEW - HEAD - FOOT;
                var page = Noise(W, PAGE, 7);
                var frames = new List<Bitmap>();
                int offset = 0;
                for (int i = 0; ; i++)
                {
                    frames.Add(Frame(page, offset, W, HEAD, BODY, FOOT, i));
                    if (offset == PAGE - BODY) { frames.Add(Frame(page, offset, W, HEAD, BODY, FOOT, i)); break; }
                    offset = Math.Min(PAGE - BODY, offset + 233);
                }
                var st = new Stitcher();
                int added = 0;
                foreach (var f in frames) if (st.Add(f)) added++;
                var res = st.Result();
                check(res.Height == HEAD + PAGE + FOOT, "Défilante : " + (frames.Count) + " images recollées en " + res.Width + "×" + res.Height + " (attendu " + (HEAD + PAGE + FOOT) + ")");
                check(added == frames.Count - 1, "Défilante : la dernière image identique arrête (" + added + " gardées)");
                int bad = 0;
                for (int y = 0; y < PAGE; y += 37) if (!SameRow(res, HEAD + y, page, y, W - 24)) bad++;
                check(bad == 0, "Défilante : la page recollée est identique à l'originale (" + bad + " lignes fausses)");
                res.Save(Path.Combine(dir, "defilante.png"), ImageFormat.Png);
                res.Dispose(); page.Dispose();

                // ---- annotations
                var img = TestImage(1200, 700);
                var marks = new List<Mark>();
                Func<string, double, double, double, double, Mark> mk = (k, x1, y1, x2, y2) => { var m = new Mark { Kind = k, Color = Colors.Red, Size = 2 }; m.Pts.Add(new System.Windows.Point(x1, y1)); m.Pts.Add(new System.Windows.Point(x2, y2)); return m; };
                marks.Add(mk("arrow", 100, 100, 400, 300));
                var blur = mk("blur", 600, 100, 900, 300); blur.Pix = Marks.Pixelate(img, blur.Box); marks.Add(blur);
                var flat = Marks.Flatten(img, marks);
                check(flat.PixelWidth == 1200 && flat.PixelHeight == 700, "Annotation : image finale à la taille d'origine");
                var px = Pixels(flat);
                bool redFound = false;
                for (int t = 0; t <= 10 && !redFound; t++) { int x = 100 + t * 25, y = 100 + (int)(t * 25 * 200 / 300.0); var c = px[y * 1200 + x]; redFound = ((c >> 16) & 255) > 200 && ((c >> 8) & 255) < 90; }
                check(redFound, "Annotation : la flèche rouge est dessinée");
                var orig = Pixels(img);
                int changed = 0, blocks = 0;
                for (int y = 110; y < 290; y += 6) for (int x = 610; x < 890; x += 6) { if (orig[y * 1200 + x] != px[y * 1200 + x]) changed++; blocks++; }
                check(changed > blocks / 2, "Flou : la zone est bien pixelisée (" + changed + "/" + blocks + " points changés)");
                check(orig[650 * 1200 + 100] == px[650 * 1200 + 100], "Hors des marques, l'image ne change pas");
                marks.Add(mk("crop", 50, 60, 650, 460));
                var cropped = Marks.Flatten(img, marks);
                check(cropped.PixelWidth == 600 && cropped.PixelHeight == 400, "Recadrage : " + cropped.PixelWidth + "×" + cropped.PixelHeight);
                var ap = Path.Combine(dir, "annotee.png");
                Marks.SavePng(cropped, ap);
                check(File.Exists(ap) && new FileInfo(ap).Length > 1000, "Image annotée enregistrée en PNG");

                // ---- lecture du texte
                var tp = Path.Combine(dir, "texte.png");
                Marks.SavePng(TextImage("Bonjour, voici un essai de lecture : 12 345 €", "Deuxième ligne avec des accents : été, à côté"), tp);
                var t0 = DateTime.Now;
                var text = Shots.Ocr(tp);
                var flatText = text.Replace("\r\n", " ").ToLowerInvariant();
                check(flatText.Contains("bonjour") && flatText.Contains("essai") && flatText.Contains("deuxième"), "Lecture du texte en " + (DateTime.Now - t0).TotalSeconds.ToString("0.0") + " s : « " + text.Replace("\r\n", " / ") + " »");
                check(flatText.Contains("été") || flatText.Contains("côté"), "Lecture : les accents sont gardés");

                // ---- texte à l'écran : zone lue, texte copié, courte liste
                check(ScreenText.Clean("\r\n  \r\nligne 1   \r\nligne 2\r\n\r\n") == "ligne 1\r\nligne 2", "Texte à l'écran : le texte lu est nettoyé (lignes vides et espaces de fin)");
                check(ScreenText.Zoom(300, 40) == 3 && ScreenText.Zoom(900, 300) == 2 && ScreenText.Zoom(3000, 1500) == 1, "Texte à l'écran : une petite zone est agrandie avant la lecture");
                check(ScreenText.Said("a\r\nb") == "Texte copié (2 lignes)" && ScreenText.Said("a") == "Texte copié (1 ligne)" && ScreenText.Said("") == "Aucun texte trouvé dans cette zone", "Texte à l'écran : la bulle dit ce qui s'est passé");
                check(ScreenText.SearchUrl("erreur 0x80\r\nligne & deux") == "https://www.google.com/search?q=erreur%200x80%20ligne%20%26%20deux", "Texte à l'écran : recherche web sur une seule ligne (" + ScreenText.SearchUrl("erreur 0x80\r\nligne & deux") + ")");
                var hp = Path.Combine(dir, "textes-lus.json");
                var d0 = new DateTime(2026, 12, 10, 12, 0, 0);
                for (int i = 0; i < 23; i++) ScreenText.Remember("texte " + i, d0.AddMinutes(i), hp);
                ScreenText.Remember("texte 10", d0.AddHours(2), hp);
                var hist = ScreenText.History(hp);
                check(hist.Count == ScreenText.Keep && hist[0].Text == "texte 10" && hist.Count(x => x.Text == "texte 10") == 1 && hist[1].Text == "texte 22" && !ScreenText.Remember("  \r\n", d0, hp),
                    "Texte à l'écran : la liste garde les " + ScreenText.Keep + " derniers, un texte relu remonte, un texte vide n'est pas gardé");
                check(ScreenText.Forget(hist[1], hp) && ScreenText.History(hp).Count == ScreenText.Keep - 1 && ScreenText.History(hp)[1].Text == "texte 21", "Texte à l'écran : un texte se retire de la liste");
                File.WriteAllText(hp, "{ abîmé");
                check(!ScreenText.Remember("nouveau", d0, hp) || ScreenText.History(hp).Count > 1, "Texte à l'écran : une liste illisible n'est pas écrasée par une liste d'un seul texte");
                using (var small = new System.Drawing.Bitmap(360, 44))
                {
                    using (var g = System.Drawing.Graphics.FromImage(small))
                    {
                        g.Clear(System.Drawing.Color.FromArgb(24, 26, 38));
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                        using (var f = new System.Drawing.Font("Segoe UI", 9f)) g.DrawString("connect 51.38.112.47:28015", f, System.Drawing.Brushes.White, 8, 12);
                    }
                    var zt = ScreenText.ReadBitmap(small);
                    check(zt.Replace(" ", "").Contains("51.38.112.47:28015"), "Texte à l'écran : une petite zone sombre est lue (« " + zt + " »)");
                }
            }
            catch (Exception ex) { ko++; sb.AppendLine("ÉCHEC exception : " + ex); }
            sb.Insert(0, "Images : " + ok + "/" + (ok + ko) + " réussis\r\n\r\n");
            File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(true));
        }

        static Bitmap Noise(int w, int h, int seed)
        {
            var r = new Random(seed);
            var b = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var row = new int[w];
            for (int y = 0; y < h; y++)
            {
                bool gap = (y / 40) % 5 == 4 && y % 40 < 14;       // de temps en temps une bande blanche (comme entre deux paragraphes)
                for (int x = 0; x < w; x++) row[x] = gap ? unchecked((int)0xFFFFFFFF) : unchecked((int)0xFF000000) | (r.Next(256) << 16) | (r.Next(256) << 8) | r.Next(256);
                Marshal.Copy(row, 0, d.Scan0 + y * d.Stride, w);
            }
            b.UnlockBits(d);
            return b;
        }

        static Bitmap Frame(Bitmap page, int offset, int w, int head, int body, int foot, int i)
        {
            var f = new Bitmap(w, head + body + foot, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(f))
            {
                g.Clear(System.Drawing.Color.FromArgb(30, 34, 52));
                using (var hb = new SolidBrush(System.Drawing.Color.FromArgb(200, 40, 60))) g.FillRectangle(hb, 0, 0, w, head);
                g.DrawString("En-tête fixe", new Font("Segoe UI", 16), System.Drawing.Brushes.White, 10, 14);
                g.DrawImage(page, new Rectangle(0, head, w, body), new Rectangle(0, offset, w, body), GraphicsUnit.Pixel);
                using (var fb = new SolidBrush(System.Drawing.Color.FromArgb(20, 120, 90))) g.FillRectangle(fb, 0, head + body, w, foot);
                g.FillRectangle(System.Drawing.Brushes.Gray, w - 14, 0, 14, head + body + foot);                      // barre de défilement
                g.FillRectangle(System.Drawing.Brushes.White, w - 12, 10 + i * 30, 10, 60);
            }
            return f;
        }

        static bool SameRow(Bitmap a, int ya, Bitmap b, int yb, int w)
        {
            for (int x = 0; x < w; x += 7) if (a.GetPixel(x, ya) != b.GetPixel(x, yb)) return false;
            return true;
        }

        static BitmapSource TestImage(int w, int h)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(System.Windows.Media.Color.FromRgb(20, 40, 80), System.Windows.Media.Color.FromRgb(90, 30, 60), 30), null, new Rect(0, 0, w, h));
                var r = new Random(3);
                for (int i = 0; i < 400; i++) dc.DrawRectangle(new SolidColorBrush(System.Windows.Media.Color.FromRgb((byte)r.Next(256), (byte)r.Next(256), (byte)r.Next(256))), null, new Rect(r.Next(w), r.Next(h), 4 + r.Next(30), 4 + r.Next(30)));
            }
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv); rtb.Freeze();
            return rtb;
        }

        static BitmapSource TextImage(string l1, string l2)
        {
            var dv = new DrawingVisual();
            var tf = new Typeface("Segoe UI");
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 32, 40)), null, new Rect(0, 0, 1100, 220));
                dc.DrawText(new FormattedText(l1, System.Globalization.CultureInfo.GetCultureInfo("fr-FR"), FlowDirection.LeftToRight, tf, 34, System.Windows.Media.Brushes.White), new System.Windows.Point(24, 30));
                dc.DrawText(new FormattedText(l2, System.Globalization.CultureInfo.GetCultureInfo("fr-FR"), FlowDirection.LeftToRight, tf, 34, System.Windows.Media.Brushes.Gold), new System.Windows.Point(24, 120));
            }
            var rtb = new RenderTargetBitmap(1100, 220, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv); rtb.Freeze();
            return rtb;
        }

        static int[] Pixels(BitmapSource b)
        {
            var f = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
            var px = new int[f.PixelWidth * f.PixelHeight];
            f.CopyPixels(px, f.PixelWidth * 4, 0);
            return px;
        }

        /// <summary>--annotate-render f.png : la fenêtre d'annotation dessinée hors écran, avec des marques d'exemple.</summary>
        public static void Render(string outFile)
        {
            if (Application.Current == null)
            {
                var app = new Application();
                app.Resources.MergedDictionaries.Add((ResourceDictionary)Program.LoadXaml("Theme.xaml"));
            }
            var dir = Path.Combine(Path.GetTempPath(), "mydashboard-annoter");
            Directory.CreateDirectory(dir);
            var src = Path.Combine(dir, "exemple.png");
            Marks.SavePng(TestImage(1280, 720), src);
            var root = Annotate.DemoContent(src);
            root.Measure(new System.Windows.Size(1180, 820));
            root.Arrange(new Rect(0, 0, 1180, 820));
            root.UpdateLayout();
            var rtb = new RenderTargetBitmap(1180, 820, 96, 96, PixelFormats.Pbgra32);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) dc.DrawRectangle(new SolidColorBrush(Modules.C("#0E111B")), null, new Rect(0, 0, 1180, 820));
            rtb.Render(dv); rtb.Render(root);
            Marks.SavePng(rtb, outFile);
            try { File.Delete(src); } catch { }
        }
    }
}
