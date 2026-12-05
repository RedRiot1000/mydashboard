using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MyDashboard.ColisApp
{
    /// <summary>Réglages de la capture d'écran (fichier à part : capture.json).</summary>
    public class CaptureSettings
    {
        public string Hotkey { get; set; }     // "ctrlprint", "ctrlaltc" ou "off"
        public string After { get; set; }      // après une capture au raccourci : "copy", "link" ou "none"
        public CaptureSettings() { Hotkey = "ctrlprint"; After = "copy"; }

        static string PathOf { get { return System.IO.Path.Combine(ColisInfo.Dir, "capture.json"); } }
        public static CaptureSettings Load()
        {
            try { if (File.Exists(PathOf)) return new JavaScriptSerializer().Deserialize<CaptureSettings>(File.ReadAllText(PathOf, Encoding.UTF8)) ?? new CaptureSettings(); }
            catch { }
            return new CaptureSettings();
        }
        public void Save()
        {
            try
            {
                Directory.CreateDirectory(ColisInfo.Dir);
                var tmp = PathOf + ".tmp";
                File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false));
                if (File.Exists(PathOf)) File.Replace(tmp, PathOf, null); else File.Move(tmp, PathOf);
            }
            catch { }
        }
    }

    /// <summary>Une image de tout le bureau, figée au moment du déclenchement, avec les fenêtres et écrans visibles.</summary>
    public class Frozen : IDisposable
    {
        public Bitmap Image;
        public Rectangle Virtual;                          // coordonnées du bureau virtuel (pixels)
        public List<Rectangle> Windows = new List<Rectangle>();   // relatives à l'image, de la plus haute à la plus basse
        public List<Rectangle> Screens = new List<Rectangle>();   // relatives à l'image
        public void Dispose() { if (Image != null) Image.Dispose(); Image = null; }
    }

    public static class Capture
    {
        // =============================================================== prise de l'écran

        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }

        public static Frozen Grab()
        {
            var vs = System.Windows.Forms.SystemInformation.VirtualScreen;
            var f = new Frozen { Virtual = vs, Image = new Bitmap(vs.Width, vs.Height, PixelFormat.Format32bppArgb) };
            using (var g = Graphics.FromImage(f.Image)) g.CopyFromScreen(vs.Left, vs.Top, 0, 0, vs.Size, CopyPixelOperation.SourceCopy);
            foreach (var s in System.Windows.Forms.Screen.AllScreens)
                f.Screens.Add(new Rectangle(s.Bounds.X - vs.X, s.Bounds.Y - vs.Y, s.Bounds.Width, s.Bounds.Height));
            try
            {
                int own = Process.GetCurrentProcess().Id;
                EnumWindows((h, l) =>
                {
                    if (!IsWindowVisible(h) || IsIconic(h) || GetWindowTextLength(h) == 0) return true;
                    if ((GetWindowLong(h, -20) & 0x80) != 0) return true;                 // WS_EX_TOOLWINDOW
                    int cloaked; if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;   // fenêtre d'un autre bureau, appli UWP cachée
                    RECT r;
                    if (DwmGetWindowAttribute(h, 9, out r, 16) != 0 && !GetWindowRect(h, out r)) return true;          // cadre visible, sans l'ombre
                    var rc = Rectangle.Intersect(new Rectangle(r.L - vs.X, r.T - vs.Y, r.R - r.L, r.B - r.T), new Rectangle(0, 0, vs.Width, vs.Height));
                    if (rc.Width >= 40 && rc.Height >= 30) f.Windows.Add(rc);
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return f;
        }

        public static Bitmap Crop(Bitmap src, Rectangle r)
        {
            r = Rectangle.Intersect(r, new Rectangle(0, 0, src.Width, src.Height));
            var b = new Bitmap(Math.Max(1, r.Width), Math.Max(1, r.Height), PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b)) g.DrawImage(src, new Rectangle(0, 0, b.Width, b.Height), r, GraphicsUnit.Pixel);
            return b;
        }

        // =============================================================== fichiers

        public static string Folder { get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Captures"); } }

        public static string Save(Bitmap b)
        {
            Directory.CreateDirectory(Folder);
            var name = "Capture " + DateTime.Now.ToString("yyyy-MM-dd HH'h'mm'm'ss");
            var path = System.IO.Path.Combine(Folder, name + ".png");
            for (int i = 2; File.Exists(path); i++) path = System.IO.Path.Combine(Folder, name + " " + i + ".png");
            b.Save(path, ImageFormat.Png);
            return path;
        }

        /// <summary>Les dernières captures du dossier, de la plus récente à la plus ancienne.</summary>
        public static List<string> Recent(int max)
        {
            try
            {
                if (!Directory.Exists(Folder)) return new List<string>();
                return new DirectoryInfo(Folder).GetFiles("*.png").OrderByDescending(f => f.LastWriteTimeUtc).Take(max).Select(f => f.FullName).ToList();
            }
            catch { return new List<string>(); }
        }

        /// <summary>Image chargée sans garder le fichier verrouillé.</summary>
        public static BitmapSource LoadImage(string path, int decodeWidth = 0)
        {
            var bi = new BitmapImage();
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                if (decodeWidth > 0) bi.DecodePixelWidth = decodeWidth;
                bi.StreamSource = fs;
                bi.EndInit();
            }
            bi.Freeze();
            return bi;
        }

        /// <summary>Met l'image dans le presse-papiers (image + PNG, pour Discord, Word, Paint…).</summary>
        public static bool CopyImage(string path)
        {
            try
            {
                var data = new DataObject();
                data.SetImage(LoadImage(path));
                var png = new MemoryStream(File.ReadAllBytes(path));
                data.SetData("PNG", png);
                Clipboard.SetDataObject(data, true);
                return true;
            }
            catch { return false; }
        }

        /// <summary>Envoie l'image sur Litterbox (lien direct, effacé au bout de 3 jours) et l'ajoute à l'historique de Colis.</summary>
        public static Task<string> UploadLink(string path)
        {
            return Task.Run(() =>
            {
                var svc = Uploader.Get("litterbox");
                var url = Uploader.Upload(svc, path, "72h", (a, b) => { }, new UploadHandle());
                var entry = new Sent
                {
                    When = Fmt.Iso(DateTime.Now), FileName = System.IO.Path.GetFileName(path), Size = new FileInfo(path).Length,
                    Service = svc.Id, Url = url, Expires = Fmt.Iso(DateTime.Now.AddHours(72)), LocalPath = path,
                };
                Application.Current.Dispatcher.BeginInvoke(new Action(() => ColisModule.AddSent(entry)));
                return url;
            });
        }

        // =============================================================== déroulé

        public static event Action<string> Taken;     // chemin de la nouvelle capture
        static bool running;

        /// <summary>Lance une capture : zone / fenêtre au choix, ou directement l'écran sous la souris.
        /// fromHotkey : l'action réglée (copier, lien) est faite et une petite vignette s'affiche.</summary>
        public static void Start(bool wholeScreen, bool fromHotkey, int delaySeconds = 0)
        {
            if (running) return;
            running = true;
            var shell = Shell.Current;
            bool hideShell = !fromHotkey && shell.IsVisible && shell.WindowState != WindowState.Minimized;
            if (hideShell) shell.Hide();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(hideShell ? 280 + delaySeconds * 1000 : 30 + delaySeconds * 1000) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                Frozen fr = null;
                try { fr = Grab(); }
                catch (Exception ex) { running = false; if (hideShell) shell.Show(); MessageBox.Show("La capture n'a pas pu être prise :\n\n" + ex.Message, "Colis"); return; }
                Action<Rectangle?> done = rect =>
                {
                    running = false;
                    if (hideShell) { shell.Show(); shell.Activate(); }
                    if (rect == null) { fr.Dispose(); return; }
                    string path;
                    try { using (var b = Crop(fr.Image, rect.Value)) path = Save(b); }
                    catch (Exception ex) { fr.Dispose(); MessageBox.Show("La capture n'a pas pu être enregistrée :\n\n" + ex.Message, "Colis"); return; }
                    fr.Dispose();
                    var h = Taken; if (h != null) h(path);
                    if (fromHotkey) AfterHotkey(path);
                };
                if (wholeScreen)
                {
                    var cur = System.Windows.Forms.Cursor.Position;
                    var scr = fr.Screens.FirstOrDefault(r => r.Contains(cur.X - fr.Virtual.X, cur.Y - fr.Virtual.Y));
                    done(scr.Width > 0 ? scr : (fr.Screens.Count > 0 ? fr.Screens[0] : new Rectangle(0, 0, fr.Image.Width, fr.Image.Height)));
                    return;
                }
                try { new CaptureOverlay(fr, done).Show(); }
                catch (Exception ex) { done(null); MessageBox.Show("La sélection n'a pas pu s'ouvrir :\n\n" + ex.Message, "Colis"); }
            };
            t.Start();
        }

        static void AfterHotkey(string path)
        {
            var cs = CaptureSettings.Load();
            if (cs.After == "link")
            {
                CapturePopup.Show(path, "Envoi de la capture…", "Le lien sera copié tout seul");
                UploadLink(path).ContinueWith(t => Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (t.IsFaulted) { CapturePopup.Show(path, "Envoi impossible", "La capture est quand même enregistrée dans Images › Captures"); return; }
                    try { Clipboard.SetText(t.Result); CapturePopup.Show(path, "Lien copié", "Colle-le où tu veux (Ctrl+V)  ·  valable 3 jours"); }
                    catch { CapturePopup.Show(path, "Lien prêt", t.Result); }
                })));
            }
            else if (cs.After == "copy")
            {
                bool ok = CopyImage(path);
                CapturePopup.Show(path, ok ? "Capture copiée" : "Capture enregistrée", ok ? "Colle-la (Ctrl+V) dans Discord ou ailleurs" : "Le presse-papiers était occupé");
            }
            else CapturePopup.Show(path, "Capture enregistrée", "Dans Images › Captures");
        }

        // =============================================================== raccourci global

        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        const int HotId = 0xC011;
        static IntPtr hwnd;
        static bool hooked, registered;
        public static string HotkeyProblem;      // null si tout va bien

        public static string HotkeyName(string id)
        {
            return id == "ctrlaltc" ? "Ctrl + Alt + C" : id == "off" ? "désactivé" : "Ctrl + Impr. écran";
        }

        public static void AtStartup(Shell shell)
        {
            if (shell.Still) return;
            if (!shell.VisibleModules.Any(m => m.Id == "colis")) return;
            ApplyHotkey();
        }

        /// <summary>(Ré)enregistre le raccourci selon les réglages. Renvoie faux s'il est pris par un autre logiciel.</summary>
        public static bool ApplyHotkey()
        {
            var shell = Shell.Current;
            if (shell == null || shell.Still) return true;
            if (hwnd == IntPtr.Zero) hwnd = new WindowInteropHelper(shell).EnsureHandle();
            if (!hooked) { HwndSource.FromHwnd(hwnd).AddHook(Hook); hooked = true; }
            RemoveHotkey();
            HotkeyProblem = null;
            var id = CaptureSettings.Load().Hotkey;
            if (id == "off") return true;
            uint mods = 0x4000 | 0x2;            // MOD_NOREPEAT | MOD_CONTROL
            uint vk = 0x2C;                      // Impr. écran
            if (id == "ctrlaltc") { mods |= 0x1; vk = 0x43; }
            registered = RegisterHotKey(hwnd, HotId, mods, vk);
            if (!registered) HotkeyProblem = HotkeyName(id) + " est déjà utilisé par un autre logiciel : choisis l'autre raccourci.";
            return registered;
        }

        public static void RemoveHotkey()
        {
            if (registered && hwnd != IntPtr.Zero) UnregisterHotKey(hwnd, HotId);
            registered = false;
        }

        static IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x0312 && w.ToInt32() == HotId) { handled = true; Start(false, true); }
            return IntPtr.Zero;
        }

        // =============================================================== test sans fenêtre

        /// <summary>--capture-test rapport.txt : prend l'écran, découpe, enregistre dans un dossier temporaire puis efface. Rien n'est affiché ni gardé.</summary>
        public static void SelfTest(string report)
        {
            var sb = new StringBuilder();
            try
            {
                var sw = Stopwatch.StartNew();
                using (var fr = Grab())
                {
                    sb.AppendLine("bureau virtuel : " + fr.Virtual + " en " + sw.ElapsedMilliseconds + " ms");
                    sb.AppendLine("image : " + fr.Image.Width + "x" + fr.Image.Height);
                    sb.AppendLine("écrans : " + string.Join(" ; ", fr.Screens.Select(x => x.ToString())));
                    sb.AppendLine("fenêtres repérées : " + fr.Windows.Count);
                    var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MyDashboard-capture-test");
                    Directory.CreateDirectory(dir);
                    var r = new Rectangle(fr.Screens[0].X + 10, fr.Screens[0].Y + 10, 300, 200);
                    using (var c = Crop(fr.Image, r))
                    {
                        var p = System.IO.Path.Combine(dir, "zone.png");
                        c.Save(p, ImageFormat.Png);
                        using (var back = new Bitmap(p)) sb.AppendLine("zone enregistrée et relue : " + back.Width + "x" + back.Height + ", " + new FileInfo(p).Length + " o");
                        File.Delete(p);
                    }
                    Directory.Delete(dir);
                    sb.AppendLine("fichier de test effacé");
                }
                sb.AppendLine("dossier des captures : " + Folder);
                sb.AppendLine("raccourci par défaut : " + HotkeyName(new CaptureSettings().Hotkey));
            }
            catch (Exception ex) { sb.AppendLine("ERREUR : " + ex); }
            File.WriteAllText(report, sb.ToString(), new UTF8Encoding(true));
        }
    }
}
