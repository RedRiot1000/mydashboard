using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace MyDashboard.CaptureApp
{
    public class TextRead
    {
        public DateTime When;
        public string Text = "";
    }

    /// <summary>
    /// « Texte à l'écran » : on trace une zone, Windows lit le texte qui s'y trouve, il est copié. Aucune image n'est gardée,
    /// rien ne sort du PC. Les derniers textes lus restent dans une courte liste.
    /// </summary>
    public static class ScreenText
    {
        public const int Keep = 20;
        public static event Action Changed;
        static bool busy;

        public static string HistoryPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MyDashboard", "capture", "textes-lus.json"); }
        }

        /// <summary>Le texte rendu propre : espaces de fin retirés, lignes vides du début et de la fin retirées.</summary>
        public static string Clean(string text)
        {
            var lines = (text ?? "").Replace("\r\n", "\n").Split('\n').Select(l => l.TrimEnd()).ToList();
            while (lines.Count > 0 && lines[0].Trim().Length == 0) lines.RemoveAt(0);
            while (lines.Count > 0 && lines[lines.Count - 1].Trim().Length == 0) lines.RemoveAt(lines.Count - 1);
            return string.Join("\r\n", lines);
        }

        public static List<TextRead> History(string path = null)
        {
            return Json.Load<List<TextRead>>(path ?? HistoryPath) ?? new List<TextRead>();
        }

        /// <summary>Range un texte lu en tête de liste (un texte déjà présent remonte, la liste garde les 20 derniers). Faux si rien n'a été enregistré.</summary>
        public static bool Remember(string text, DateTime when, string path = null)
        {
            path = path ?? HistoryPath;
            text = Clean(text);
            if (text.Length == 0) return false;
            var list = Json.Load<List<TextRead>>(path);
            if (list == null && File.Exists(path)) return false;   // liste illisible ou occupée : on ne l'écrase pas
            list = list ?? new List<TextRead>();
            list.RemoveAll(x => x == null || x.Text == text);
            list.Insert(0, new TextRead { When = when, Text = text });
            if (list.Count > Keep) list.RemoveRange(Keep, list.Count - Keep);
            try { Directory.CreateDirectory(Path.GetDirectoryName(path)); } catch { }
            return Json.Save(path, list);
        }

        public static bool Forget(TextRead r, string path = null)
        {
            path = path ?? HistoryPath;
            var list = Json.Load<List<TextRead>>(path);
            if (list == null) return false;
            list.RemoveAll(x => x == null || (x.When == r.When && x.Text == r.Text));
            return Json.Save(path, list);
        }

        /// <summary>De combien agrandir une zone avant la lecture : Windows lit mal les petits caractères.</summary>
        public static int Zoom(int width, int height)
        {
            int big = Math.Max(width, height);
            if (big <= 0) return 1;
            return height < 60 && big * 3 <= 4000 ? 3 : big * 2 <= 4000 ? 2 : 1;
        }

        /// <summary>Lit le texte d'une image en mémoire (agrandie au besoin). L'image temporaire est effacée aussitôt.</summary>
        public static string ReadBitmap(Bitmap b)
        {
            var tmp = Path.Combine(Path.GetTempPath(), "mydashboard-texte-" + Guid.NewGuid().ToString("N") + ".png");
            try
            {
                int k = Zoom(b.Width, b.Height);
                if (k == 1) b.Save(tmp, ImageFormat.Png);
                else using (var big = new Bitmap(b.Width * k, b.Height * k, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(big))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(b, new Rectangle(0, 0, big.Width, big.Height), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel);
                    }
                    big.Save(tmp, ImageFormat.Png);
                }
                return Clean(Shots.Ocr(tmp));
            }
            finally { try { File.Delete(tmp); } catch { } }
        }

        /// <summary>Ce qui est dit après une lecture.</summary>
        public static string Said(string text)
        {
            if (string.IsNullOrEmpty(text)) return "Aucun texte trouvé dans cette zone";
            int n = text.Split('\n').Length;
            return "Texte copié (" + n + " ligne" + (n > 1 ? "s" : "") + ")";
        }

        /// <summary>Adresse d'une recherche web sur ce texte (les 200 premiers caractères, sur une ligne).</summary>
        public static string SearchUrl(string text)
        {
            var q = string.Join(" ", (text ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()));
            if (q.Length > 200) q = q.Substring(0, 200);
            return "https://www.google.com/search?q=" + Uri.EscapeDataString(q);
        }

        static void Done(Task<string> task, bool fromHotkey)
        {
            busy = false;
            var shell = Shell.Current;
            if (task.IsFaulted) { shell.Toast("Lecture impossible : " + task.Exception.InnerException.Message, ""); return; }
            var text = task.Result;
            if (text.Length == 0) { shell.Toast(Said(text), ""); return; }
            bool copied = true;
            try { Clipboard.SetText(text); } catch { copied = false; }
            Remember(text, DateTime.Now);
            var h = Changed; if (h != null) h();
            shell.Toast(copied ? Said(text) : "Texte lu, mais le presse-papiers était occupé : il est dans Capture › Images", "");
            if (!fromHotkey) TextWindow.Show(shell.IsVisible ? shell : null, text);
        }

        /// <summary>Choisir une zone de l'écran, lire son texte, le copier. Depuis le raccourci, rien ne s'ouvre : une bulle confirme.</summary>
        public static void Read(bool fromHotkey)
        {
            if (busy || Shots.Busy) return;
            busy = true;
            var shell = Shell.Current;
            var d = Application.Current.Dispatcher;
            bool hideShell = !fromHotkey && shell.IsVisible && shell.WindowState != WindowState.Minimized;
            if (hideShell) shell.Hide();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(hideShell ? 300 : 40) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                ColisApp.Frozen fr;
                try { fr = ColisApp.Capture.Grab(); }
                catch (Exception ex) { busy = false; if (hideShell) shell.Show(); MessageBox.Show("L'écran n'a pas pu être lu :\n\n" + ex.Message, "Capture"); return; }
                Action<Rectangle?> done = rect =>
                {
                    Bitmap crop = null;
                    try
                    {
                        if (rect != null && rect.Value.Width >= 8 && rect.Value.Height >= 8)
                        {
                            var r = Rectangle.Intersect(rect.Value, new Rectangle(0, 0, fr.Image.Width, fr.Image.Height));
                            if (r.Width >= 8 && r.Height >= 8) crop = fr.Image.Clone(r, PixelFormat.Format32bppArgb);
                        }
                    }
                    catch { crop = null; }
                    fr.Dispose();
                    if (hideShell) { shell.Show(); shell.Activate(); }
                    if (crop == null) { busy = false; return; }
                    shell.Toast("Lecture du texte…", "");
                    Task.Run(() => { using (crop) return ReadBitmap(crop); }).ContinueWith(task => d.BeginInvoke(new Action(() => Done(task, fromHotkey))));
                };
                try { new ColisApp.CaptureOverlay(fr, done).Show(); }
                catch (Exception ex) { done(null); MessageBox.Show("La sélection n'a pas pu s'ouvrir :\n\n" + ex.Message, "Capture"); }
            };
            t.Start();
        }

        /// <summary>Lit le texte d'une image choisie sur le disque.</summary>
        public static void ReadFile(string file)
        {
            if (busy) return;
            busy = true;
            var d = Application.Current.Dispatcher;
            Shell.Current.Toast("Lecture du texte…", "");
            Task.Run(() => { using (var img = new Bitmap(file)) return ReadBitmap(img); }).ContinueWith(task => d.BeginInvoke(new Action(() => Done(task, false))));
        }

        public static void Search(string text)
        {
            try { Process.Start(SearchUrl(text)); } catch { }
        }
    }
}
