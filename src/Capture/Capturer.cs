using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MyDashboard.CaptureApp
{
    /// <summary>Pilote le tampon de clips, l'enregistrement et les raccourcis clavier globaux.</summary>
    public static class Capturer
    {
        public static Session Buffer, Record;
        public static string LastError, LastWarning;
        public static bool Starting;
        public static event Action Changed;

        static Dispatcher D { get { return Application.Current.Dispatcher; } }
        static void Raise() { var h = Changed; if (h != null) D.BeginInvoke(h); }

        public static bool BufferOn { get { return Buffer != null && Buffer.Running; } }
        public static bool Recording { get { return Record != null && Record.Running; } }

        static EncoderInfo Enc(CapSettings s)
        {
            var e = Session.Encoder(s);
            if (e != null) return e;
            e = Session.Detect(s, null);
            if (e != null) s.Save();
            return e;
        }

        static string BufferDir { get { return Path.Combine(CapSettings.Dir, "tampon"); } }

        public static Task StartBuffer()
        {
            if (BufferOn || Starting) return Task.FromResult(0);
            Starting = true; LastError = null; Raise();
            var s = CapSettings.Get();
            return Task.Run(() =>
            {
                try
                {
                    var ses = Session.Start(s, Enc(s), true, BufferDir);
                    ses.Ended += x => { if (x.Error != null) LastError = "Tampon de clips arrêté : " + x.Error; if (Buffer == x) Buffer = null; Raise(); };
                    Buffer = ses; LastWarning = ses.Warning;
                }
                catch (Exception ex) { LastError = "Le tampon de clips ne démarre pas : " + ex.Message; }
                finally { Starting = false; Raise(); }
            });
        }

        public static Task StopBuffer()
        {
            var b = Buffer; Buffer = null;
            if (b == null) return Task.FromResult(0);
            Raise();
            return Task.Run(() => { b.Dispose(); try { Directory.Delete(BufferDir, true); } catch { } Raise(); });
        }

        /// <summary>Redémarre le tampon (réglages changés).</summary>
        public static void RestartBuffer()
        {
            if (!BufferOn) return;
            StopBuffer().ContinueWith(t => D.BeginInvoke(new Action(() => StartBuffer())));
        }

        public static Task ToggleRecord()
        {
            if (Recording)
            {
                var r = Record;
                return Task.Run(() =>
                {
                    r.Stop();
                    D.BeginInvoke(new Action(() =>
                    {
                        Record = null; Raise();
                        if (r.Error == null || File.Exists(r.Output)) Popup(r.Output, "Enregistrement terminé", Library.Describe(r.Output));
                    }));
                });
            }
            if (Starting) return Task.FromResult(0);
            Starting = true; LastError = null; Raise();
            var s = CapSettings.Get();
            var name = Session.ForegroundName() ?? "Enregistrement";
            return Task.Run(() =>
            {
                try
                {
                    var ses = Session.Start(s, Enc(s), false, Session.NewName(s.VideoFolder, name));
                    ses.Ended += x => { if (x.Error != null) LastError = "Enregistrement : " + x.Error; Raise(); };
                    Record = ses; LastWarning = ses.Warning;
                    D.BeginInvoke(new Action(() => Toast("Enregistrement lancé", HotName(s.HotRecord, true) + " pour l'arrêter")));
                }
                catch (Exception ex) { LastError = "L'enregistrement ne démarre pas : " + ex.Message; }
                finally { Starting = false; Raise(); }
            });
        }

        static bool saving;

        public static void SaveClip()
        {
            var s = CapSettings.Get();
            var b = Buffer;
            if (b == null || !b.Running)
            {
                Toast("Tampon de clips éteint", "Allume-le dans MyDashboard › Capture");
                return;
            }
            if (saving) return;
            saving = true;
            var name = Session.ForegroundName() ?? "Clip";
            var path = Session.NewName(s.ClipFolder, name);
            int sec = s.ClipSeconds;
            Task.Run(() => b.SaveClip(sec, path)).ContinueWith(t => D.BeginInvoke(new Action(() =>
            {
                saving = false;
                if (t.IsFaulted) { LastError = "Clip : " + t.Exception.InnerException.Message; Toast("Clip raté", t.Exception.InnerException.Message); Raise(); return; }
                try { System.Media.SystemSounds.Asterisk.Play(); } catch { }
                Popup(path, "Clip enregistré", Library.Describe(path));
                Raise();
            })));
        }

        public static void StopAll()
        {
            if (Record != null) try { Record.Dispose(); } catch { }
            if (Buffer != null) try { Buffer.Dispose(); } catch { }
            Record = null; Buffer = null;
            try { Directory.Delete(BufferDir, true); } catch { }
        }

        // ================================================================== petite vignette

        static Window popup;

        static void Toast(string title, string sub) { Popup(null, title, sub); }

        public static void Popup(string video, string title, string sub)
        {
            if (Shell.Current == null || Shell.Current.Still) return;
            if (popup != null) try { popup.Close(); } catch { }
            BitmapSource thumb = video != null ? Library.Thumb(video, 200) : null;
            var tt = ColisApp.CapturePopup.TitleText(title); var st = ColisApp.CapturePopup.SubText(sub);
            Border card;
            if (thumb != null) card = ColisApp.CapturePopup.Card(thumb, tt, st);
            else
            {
                var sp = new StackPanel(); sp.Children.Add(tt); sp.Children.Add(st);
                card = new Border { Child = sp, CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 12, 16, 12), Width = 340,
                    Background = new SolidColorBrush(Color.FromRgb(0x14, 0x19, 0x2A)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x50, 0x22, 0xD3, 0xEE)), BorderThickness = new Thickness(1) };
            }
            card.Margin = new Thickness(18);
            var w = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, Topmost = true, ShowInTaskbar = false, ShowActivated = false,
                SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, Content = card };
            if (video != null) { card.Cursor = Cursors.Hand; card.ToolTip = "Ouvrir la vidéo"; card.MouseLeftButtonUp += (o, e) => { w.Close(); Library.Open(video); }; }
            w.Loaded += (o, e) => { var wa = SystemParameters.WorkArea; w.Left = wa.Right - w.ActualWidth; w.Top = wa.Bottom - w.ActualHeight; };
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(video != null ? 5 : 3) };
            timer.Tick += (o, e) => { timer.Stop(); if (w.IsMouseOver) { timer.Start(); return; } w.Close(); };
            w.Closed += (o, e) => { timer.Stop(); if (popup == w) popup = null; };
            popup = w;
            w.Show();
            timer.Start();
        }

        // ================================================================== raccourcis

        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        const int IdClip = 0xCA01, IdRecord = 0xCA02, IdPicker = 0xCA03;
        static IntPtr hwnd;
        static bool hooked;
        static readonly HashSet<int> registered = new HashSet<int>();
        public static readonly Dictionary<string, string> HotkeyProblems = new Dictionary<string, string>();

        public static readonly string[][] ClipKeys = { new[] { "altf10", "Alt + F10" }, new[] { "ctrlaltf10", "Ctrl + Alt + F10" }, new[] { "off", "Aucun" } };
        public static readonly string[][] RecordKeys = { new[] { "altf9", "Alt + F9" }, new[] { "ctrlaltf9", "Ctrl + Alt + F9" }, new[] { "off", "Aucun" } };
        public static readonly string[][] PickerKeys = { new[] { "ctrlaltp", "Ctrl + Alt + P" }, new[] { "off", "Aucun" } };

        public static string HotName(string id, bool any)
        {
            foreach (var l in new[] { ClipKeys, RecordKeys, PickerKeys }) foreach (var k in l) if (k[0] == id) return k[1];
            return any ? "le raccourci" : "Aucun";
        }

        public static void AtStartup(Shell shell)
        {
            if (shell.Still) return;
            if (!shell.VisibleModules.Any(m => m.Id == "capture")) return;
            ApplyHotkeys();
            var s = CapSettings.Get();
            if (s.BufferOn && ColisApp.Video.Ready) shell.Dispatcher.BeginInvoke(new Action(() => StartBuffer()), DispatcherPriority.ApplicationIdle);
            shell.Closed += (o, e) => StopAll();
            AppDomain.CurrentDomain.ProcessExit += (o, e) => StopAll();
        }

        public static void ApplyHotkeys()
        {
            var shell = Shell.Current;
            if (shell == null || shell.Still) return;
            if (hwnd == IntPtr.Zero) hwnd = new WindowInteropHelper(shell).EnsureHandle();
            if (!hooked) { HwndSource.FromHwnd(hwnd).AddHook(Hook); hooked = true; }
            foreach (var id in registered) UnregisterHotKey(hwnd, id);
            registered.Clear(); HotkeyProblems.Clear();
            var s = CapSettings.Get();
            Register(IdClip, s.HotClip, "clip");
            Register(IdRecord, s.HotRecord, "record");
            Register(IdPicker, s.HotPicker, "picker");
        }

        static void Register(int id, string key, string what)
        {
            if (key == "off" || string.IsNullOrEmpty(key)) return;
            uint mods = 0x4000, vk;
            switch (key)
            {
                case "altf10": mods |= 1; vk = 0x79; break;
                case "ctrlaltf10": mods |= 3; vk = 0x79; break;
                case "altf9": mods |= 1; vk = 0x78; break;
                case "ctrlaltf9": mods |= 3; vk = 0x78; break;
                case "ctrlaltp": mods |= 3; vk = 0x50; break;
                default: return;
            }
            if (RegisterHotKey(hwnd, id, mods, vk)) registered.Add(id);
            else HotkeyProblems[what] = HotName(key, true) + " est déjà pris par un autre logiciel (souvent l'appli NVIDIA ou la Xbox Game Bar) : choisis l'autre.";
        }

        static IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg != 0x0312) return IntPtr.Zero;
            int id = w.ToInt32();
            if (id == IdClip) { handled = true; SaveClip(); }
            else if (id == IdRecord) { handled = true; ToggleRecord(); }
            else if (id == IdPicker) { handled = true; Picker.Open(false); }
            return IntPtr.Zero;
        }
    }

    /// <summary>Les vidéos enregistrées (dossier Vidéos › MyDashboard et son sous-dossier Clips).</summary>
    public static class Library
    {
        public class Item { public string Path; public DateTime When; public long Size; public bool Clip; }

        public static List<Item> List(int max)
        {
            var s = CapSettings.Get();
            var l = new List<Item>();
            foreach (var dir in new[] { s.VideoFolder, s.ClipFolder })
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.GetFiles(dir))
                {
                    var ext = System.IO.Path.GetExtension(f).ToLowerInvariant();
                    if (ext != ".mp4" && ext != ".mkv") continue;
                    if (f.EndsWith(".en-cours.mkv", StringComparison.OrdinalIgnoreCase)) continue;
                    var fi = new FileInfo(f);
                    l.Add(new Item { Path = f, When = fi.LastWriteTime, Size = fi.Length, Clip = dir == s.ClipFolder });
                }
            }
            return l.OrderByDescending(x => x.When).Take(max).ToList();
        }

        static string ThumbDir { get { return System.IO.Path.Combine(CapSettings.Dir, "vignettes"); } }

        public static string ThumbPath(string video)
        {
            var fi = new FileInfo(video);
            var key = (video.ToLowerInvariant() + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks).GetHashCode().ToString("x8");
            return System.IO.Path.Combine(ThumbDir, key + ".jpg");
        }

        /// <summary>Vignette (créée par ffmpeg au besoin, puis gardée).</summary>
        public static BitmapSource Thumb(string video, int width)
        {
            try
            {
                if (!File.Exists(video)) return null;
                var t = ThumbPath(video);
                if (!File.Exists(t))
                {
                    Directory.CreateDirectory(ThumbDir);
                    var ff = ColisApp.Video.Tool("ffmpeg");
                    if (ff == null) return null;
                    string err;
                    Session.Run(ff, "-hide_banner -loglevel error -y -ss 0.7 -i \"" + video + "\" -frames:v 1 -vf scale=360:-2 -q:v 4 \"" + t + "\"", 15000, out err);
                    if (!File.Exists(t)) return null;
                }
                return ColisApp.Capture.LoadImage(t, width);
            }
            catch { return null; }
        }

        public static string Describe(string video)
        {
            try
            {
                var fi = new FileInfo(video);
                var info = ColisApp.Video.Probe(video);
                return (info != null ? ColisApp.Video.Clock(info.Duration) + "  ·  " : "") + Size(fi.Length) + "  ·  clique pour la voir";
            }
            catch { return System.IO.Path.GetFileName(video); }
        }

        public static string Size(long b)
        {
            if (b >= 1L << 30) return (b / (double)(1L << 30)).ToString("0.0") + " Go";
            if (b >= 1L << 20) return (b / (double)(1L << 20)).ToString("0") + " Mo";
            return Math.Max(1, b / 1024) + " Ko";
        }

        public static void Open(string path) { try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { } }
        public static void Reveal(string path) { try { Process.Start("explorer.exe", "/select,\"" + path + "\""); } catch { } }
    }
}
