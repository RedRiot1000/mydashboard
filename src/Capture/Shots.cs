using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace MyDashboard.CaptureApp
{
    /// <summary>Captures d'image en plus de la zone de Colis : la fenêtre active d'un coup, et la capture défilante (page entière).</summary>
    public static class Shots
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy, mouseData, dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] struct INPUT { [FieldOffset(0)] public int type; [FieldOffset(8)] public MOUSEINPUT mi; }

        static Dispatcher D { get { return Application.Current.Dispatcher; } }
        static bool busy;
        public static bool Busy { get { return busy; } }

        // ------------------------------------------------------------------ fenêtre active

        /// <summary>Le cadre visible de la fenêtre au premier plan (sans l'ombre), null si c'est le bureau ou MyDashboard.</summary>
        public static Rectangle? ActiveWindowRect()
        {
            var h = GetForegroundWindow();
            if (h == IntPtr.Zero || h == GetShellWindow() || h == GetDesktopWindow()) return null;
            int pid; GetWindowThreadProcessId(h, out pid);
            if (pid == Process.GetCurrentProcess().Id) return null;
            RECT r;
            if (DwmGetWindowAttribute(h, 9, out r, 16) != 0 && !GetWindowRect(h, out r)) return null;
            var rc = Rectangle.Intersect(new Rectangle(r.L, r.T, r.R - r.L, r.B - r.T), System.Windows.Forms.SystemInformation.VirtualScreen);
            return rc.Width >= 40 && rc.Height >= 30 ? (Rectangle?)rc : null;
        }

        public static Bitmap GrabRect(Rectangle r)
        {
            var b = new Bitmap(r.Width, r.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.Left, r.Top, 0, 0, r.Size, CopyPixelOperation.SourceCopy);
            return b;
        }

        /// <summary>Capture la fenêtre au premier plan (l'écran sous la souris s'il n'y en a pas).</summary>
        public static void ActiveWindow(bool fromHotkey)
        {
            if (busy) return;
            try
            {
                var r = ActiveWindowRect();
                if (r == null)
                {
                    POINT p; GetCursorPos(out p);
                    r = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y)).Bounds;
                }
                string path;
                using (var b = GrabRect(r.Value)) path = ColisApp.Capture.Save(b);
                Taken(path, fromHotkey);
            }
            catch (Exception ex) { MessageBox.Show("La capture n'a pas pu être prise :\n\n" + ex.Message, "Capture"); }
        }

        static void Taken(string path, bool fromHotkey)
        {
            ColisApp.Capture.RaiseTaken(path);
            if (fromHotkey) ColisApp.Capture.AfterHotkey(path);
            else Annotate.Open(path);
        }

        // ------------------------------------------------------------------ défilante

        /// <summary>Choisir une zone (comme une capture normale), puis MyDashboard fait défiler ce qui est dessous et recolle les morceaux.
        /// Échap arrête. Le résultat s'ouvre dans l'annotation (ou suit le réglage du raccourci).</summary>
        public static void Scrolling(bool fromHotkey)
        {
            if (busy) return;
            busy = true;
            var shell = Shell.Current;
            bool hideShell = !fromHotkey && shell.IsVisible && shell.WindowState != WindowState.Minimized;
            if (hideShell) shell.Hide();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(hideShell ? 300 : 40) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                ColisApp.Frozen fr;
                try { fr = ColisApp.Capture.Grab(); }
                catch (Exception ex) { busy = false; if (hideShell) shell.Show(); MessageBox.Show("La capture n'a pas pu être prise :\n\n" + ex.Message, "Capture"); return; }
                var vs = fr.Virtual;
                Action<Rectangle?> done = rect =>
                {
                    fr.Dispose();
                    if (rect == null || rect.Value.Width < 40 || rect.Value.Height < 60) { busy = false; if (hideShell) shell.Show(); return; }
                    var r = new Rectangle(rect.Value.X + vs.X, rect.Value.Y + vs.Y, rect.Value.Width, rect.Value.Height);
                    Task.Run(() => ScrollGrab(r)).ContinueWith(task => D.BeginInvoke(new Action(() =>
                    {
                        busy = false;
                        if (hideShell) { shell.Show(); shell.Activate(); }
                        if (task.IsFaulted) { MessageBox.Show("La capture défilante a échoué :\n\n" + task.Exception.InnerException.Message, "Capture"); return; }
                        string path;
                        using (var b = task.Result) path = ColisApp.Capture.Save(b);
                        Taken(path, fromHotkey);
                    })));
                };
                try { new ColisApp.CaptureOverlay(fr, done).Show(); }
                catch (Exception ex) { done(null); MessageBox.Show("La sélection n'a pas pu s'ouvrir :\n\n" + ex.Message, "Capture"); }
            };
            t.Start();
        }

        static void Wheel(int delta)
        {
            var i = new INPUT { type = 0, mi = new MOUSEINPUT { mouseData = delta, dwFlags = 0x0800 } };
            SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT)));
        }

        static Bitmap ScrollGrab(Rectangle r)
        {
            POINT old; GetCursorPos(out old);
            Thread.Sleep(250);                       // la sélection se ferme
            var st = new Stitcher();
            try
            {
                SetCursorPos(r.X + r.Width / 2, r.Y + r.Height / 2);
                Thread.Sleep(60);
                st.Add(GrabRect(r));
                int notches = Math.Max(1, Math.Min(5, r.Height / 220));
                int still = 0;
                for (int i = 0; i < 80 && st.Height < 30000; i++)
                {
                    if ((GetAsyncKeyState(0x1B) & 0x8000) != 0) break;          // Échap
                    Wheel(-120 * notches);
                    Thread.Sleep(420);
                    if ((GetAsyncKeyState(0x1B) & 0x8000) != 0) break;
                    if (st.Add(GrabRect(r))) still = 0;
                    else if (++still >= 2) break;            // plus rien ne bouge : bas de la page
                }
            }
            finally { SetCursorPos(old.X, old.Y); }
            return st.Result();
        }

        // ------------------------------------------------------------------ lecture du texte (OCR de Windows)

        const string OcrScript = @"
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.Storage.StorageFile,Windows.Storage,ContentType=WindowsRuntime]
$null = [Windows.Media.Ocr.OcrEngine,Windows.Foundation,ContentType=WindowsRuntime]
$null = [Windows.Graphics.Imaging.BitmapDecoder,Windows.Graphics,ContentType=WindowsRuntime]
$asTask = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
function Await($op, [Type]$t) { $task = $asTask.MakeGenericMethod($t).Invoke($null, @($op)); $task.Wait(-1) | Out-Null; $task.Result }
$file = Await ([Windows.Storage.StorageFile]::GetFileFromPathAsync('%IMG%')) ([Windows.Storage.StorageFile])
$stream = Await ($file.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream])
$dec = Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder])
$bmp = Await ($dec.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])
$eng = [Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages()
if ($eng -eq $null) { throw 'aucune langue de reconnaissance installée' }
$res = Await ($eng.RecognizeAsync($bmp)) ([Windows.Media.Ocr.OcrResult])
foreach ($l in $res.Lines) { $l.Text }
";

        /// <summary>Le texte de l'image (lignes), par la reconnaissance intégrée à Windows. Rien ne sort du PC.</summary>
        public static string Ocr(string imagePath)
        {
            string tmp = null;
            try
            {
                // l'OCR de Windows refuse les images trop grandes : on réduit au besoin (captures défilantes)
                using (var img = Image.FromFile(imagePath))
                {
                    if (img.Width > 9000 || img.Height > 9000)
                    {
                        double k = 9000.0 / Math.Max(img.Width, img.Height);
                        using (var b = new Bitmap(img, (int)(img.Width * k), (int)(img.Height * k)))
                        {
                            tmp = Path.Combine(Path.GetTempPath(), "mydashboard-ocr-" + Guid.NewGuid().ToString("N") + ".png");
                            b.Save(tmp, ImageFormat.Png);
                        }
                    }
                }
                var script = OcrScript.Replace("%IMG%", (tmp ?? Path.GetFullPath(imagePath)).Replace("'", "''"));
                var enc = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
                var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -EncodedCommand " + enc)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
                };
                using (var p = Process.Start(psi))
                {
                    var o = p.StandardOutput.ReadToEndAsync();
                    var e = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(60000)) { try { p.Kill(); } catch { } throw new Exception("la lecture a pris trop de temps"); }
                    var text = (o.Result ?? "").Replace("\r\n", "\n").Trim('\n', ' ');
                    if (p.ExitCode != 0 && text.Length == 0)
                    {
                        var err = (e.Result ?? "").Trim();
                        int i = err.IndexOf('\n');
                        throw new Exception(i > 0 ? err.Substring(0, i).Trim() : err.Length > 0 ? err : "code " + p.ExitCode);
                    }
                    return text.Replace("\n", "\r\n");
                }
            }
            finally { if (tmp != null) try { File.Delete(tmp); } catch { } }
        }
    }

    /// <summary>Recolle les images d'une zone qui défile : trouve de combien la page a bougé (lignes identiques),
    /// garde l'en-tête et le pied fixes une seule fois.</summary>
    public class Stitcher
    {
        class Seg { public Bitmap Src; public int Y0, Y1; }
        readonly List<Seg> segs = new List<Seg>();
        readonly List<Bitmap> owned = new List<Bitmap>();
        Bitmap prev; ulong[] prevHash; bool[] prevPlain;
        int w, h, footer = -1;
        public int Height { get { return segs.Sum(s => s.Y1 - s.Y0) + Math.Max(0, footer); } }

        static void Hash(Bitmap b, out ulong[] hs, out bool[] plain)
        {
            int bw = b.Width, bh = b.Height;
            hs = new ulong[bh]; plain = new bool[bh];
            int skipR = bw > 200 ? 24 : 0;                        // la barre de défilement bouge d'une image à l'autre
            var data = b.LockBits(new Rectangle(0, 0, bw, bh), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                var row = new int[bw];
                for (int y = 0; y < bh; y++)
                {
                    Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, bw);
                    ulong x = 14695981039346656037UL;
                    bool same = true; int first = row[0];
                    for (int i = 0; i < bw - skipR; i++) { x = (x ^ (uint)row[i]) * 1099511628211UL; if (row[i] != first) same = false; }
                    hs[y] = x; plain[y] = same;
                }
            }
            finally { b.UnlockBits(data); }
        }

        /// <summary>Ajoute une image. Faux si rien n'a bougé (bas de la page atteint).</summary>
        public bool Add(Bitmap f)
        {
            ulong[] hs; bool[] plain;
            Hash(f, out hs, out plain);
            if (prev == null)
            {
                w = f.Width; h = f.Height;
                prev = f; prevHash = hs; prevPlain = plain; owned.Add(f);
                segs.Add(new Seg { Src = f, Y0 = 0, Y1 = h });
                return true;
            }
            if (f.Width != w || f.Height != h || hs.SequenceEqual(prevHash)) { f.Dispose(); return false; }
            owned.Add(f);
            // en-tête et pied fixes : mêmes lignes au même endroit
            int top = 0; while (top < h && hs[top] == prevHash[top]) top++;
            int bot = 0; while (bot < h - top && hs[h - 1 - bot] == prevHash[h - 1 - bot]) bot++;
            if (footer < 0 || bot < footer)
            {
                // la première image gardait le pied : on le retire de son morceau, il sera remis une fois en bas
                footer = bot;
                segs[0].Y1 = Math.Min(segs[0].Y1, h - footer);
                for (int i = 1; i < segs.Count; i++) segs[i].Y1 = Math.Min(segs[i].Y1, h - footer);
            }
            int b0 = top, b1 = h - footer, bh = b1 - b0;
            if (bh < 16) { owned.Remove(f); f.Dispose(); return false; }     // seul un détail a changé : la page ne défile plus
            int best = -1; double bestScore = 0;
            for (int dy = 1; dy < bh - 8; dy++)
            {
                int match = 0, count = 0;
                for (int y = b0; y + dy < b1; y++)
                {
                    if (prevPlain[y + dy]) continue;
                    count++;
                    if (hs[y] == prevHash[y + dy]) match++;
                }
                if (count < 8) continue;
                double sc = match / (double)count;
                if (sc > bestScore + 1e-9) { bestScore = sc; best = dy; }
            }
            int add = best > 0 && bestScore >= 0.6 ? best : bh;     // pas de correspondance : on colle tout le corps
            segs.Add(new Seg { Src = f, Y0 = b1 - add, Y1 = b1 });
            prev = f; prevHash = hs; prevPlain = plain;
            return true;
        }

        public Bitmap Result()
        {
            int total = Height;
            var outB = new Bitmap(w, Math.Max(1, total), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(outB))
            {
                int y = 0;
                foreach (var s in segs)
                {
                    if (s.Y1 <= s.Y0) continue;
                    g.DrawImage(s.Src, new Rectangle(0, y, w, s.Y1 - s.Y0), new Rectangle(0, s.Y0, w, s.Y1 - s.Y0), GraphicsUnit.Pixel);
                    y += s.Y1 - s.Y0;
                }
                if (footer > 0 && prev != null) g.DrawImage(prev, new Rectangle(0, y, w, footer), new Rectangle(0, h - footer, w, footer), GraphicsUnit.Pixel);
            }
            foreach (var b in owned) b.Dispose();
            owned.Clear(); segs.Clear(); prev = null;
            return outB;
        }
    }
}
