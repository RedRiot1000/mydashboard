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
        public static void Refresh() { Raise(); }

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

        static string BufferDir { get { return CapSettings.Get().BufferDir; } }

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
                    ses.Ended += x => { if (x.Error != null) { LastError = "Tampon de clips arrêté : " + x.Error; BufferHealth.Note("crash"); } if (Buffer == x) Buffer = null; Raise(); };
                    ses.Incident += inc => { bool was = BufferHealth.Worth(BufferHealth.Today); BufferHealth.Note(inc); if (!was && BufferHealth.Worth(BufferHealth.Today)) Raise(); };
                    Buffer = ses; LastWarning = ses.Warning ?? (s.BufferFolderLost ? "le dossier choisi pour le tampon (" + s.BufferFolder + ") est introuvable, le tampon écrit à son emplacement habituel" : null);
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
            var dir = b.Output;     // le dossier où CE tampon écrivait (le réglage a pu changer entre-temps)
            BufferHealth.Flush();
            return Task.Run(() => { b.Dispose(); try { Directory.Delete(dir, true); } catch { } Raise(); });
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
                        Cleanup.Soon();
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

        public static void SaveClip() { SaveClip(0); }

        /// <summary>Garde les dernières secondes du tampon (0 = la durée réglée dans Capture).</summary>
        public static void SaveClip(int seconds)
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
            int sec = seconds > 0 ? seconds : s.ClipSeconds;
            Task.Run(() => b.SaveClip(sec, path)).ContinueWith(t => D.BeginInvoke(new Action(() =>
            {
                saving = false;
                if (t.IsFaulted) { LastError = "Clip : " + t.Exception.InnerException.Message; Toast("Clip raté", t.Exception.InnerException.Message); Raise(); return; }
                try { System.Media.SystemSounds.Asterisk.Play(); } catch { }
                if (GameWatch.Current != null) Banner("Clip enregistré", Secs(sec) + "  ·  " + System.IO.Path.GetFileNameWithoutExtension(path));
                else Popup(path, "Clip enregistré", Library.Describe(path));
                Raise();
                Cleanup.Soon();
            })));
        }

        public static void StopAll()
        {
            if (Record != null) try { Record.Dispose(); } catch { }
            var dir = Buffer != null ? Buffer.Output : BufferDir;
            if (Buffer != null) try { Buffer.Dispose(); } catch { }
            Record = null; Buffer = null;
            try { Directory.Delete(dir, true); } catch { }
        }

        static string Secs(int s) { return s >= 60 ? (s / 60) + " min" : s + " s"; }

        // ================================================================== bandeau par-dessus le jeu

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        static Window banner;

        /// <summary>Petit bandeau en haut de l'écran du jeu : ne prend pas le clavier, les clics passent au travers.</summary>
        public static void Banner(string title, string sub)
        {
            if (Shell.Current == null || Shell.Current.Still) return;
            if (banner != null) try { banner.Close(); } catch { }
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
            var tx = new StackPanel();
            tx.Children.Add(new TextBlock { Text = title, Foreground = Brushes.White, FontSize = 14, FontWeight = FontWeights.SemiBold });
            tx.Children.Add(new TextBlock { Text = sub, Foreground = new SolidColorBrush(Color.FromRgb(0xA5, 0xAE, 0xC0)), FontSize = 12, Margin = new Thickness(0, 2, 0, 0) });
            row.Children.Add(tx);
            var card = new Border { Child = row, CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 10, 20, 11),
                Background = new SolidColorBrush(Color.FromArgb(0xE8, 0x14, 0x19, 0x2A)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 0x34, 0xD3, 0x99)), BorderThickness = new Thickness(1) };
            var w = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, Topmost = true, ShowInTaskbar = false, ShowActivated = false,
                SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, Content = card, Focusable = false };
            w.SourceInitialized += (o, e) =>
            {
                var h = new WindowInteropHelper(w).Handle;
                SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x20 | 0x80000 | 0x8000000 | 0x80);   // clics au travers, sans activation, hors Alt+Tab
            };
            w.Loaded += (o, e) =>
            {
                double k = 1;
                try { using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96.0; } catch { }
                var b = System.Windows.Forms.Screen.FromHandle(GetForegroundWindow()).Bounds;
                w.Left = (b.X + (b.Width - w.ActualWidth * k) / 2) / k;
                w.Top = b.Y / k + 28;
            };
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
            timer.Tick += (o, e) => { timer.Stop(); w.Close(); };
            w.Closed += (o, e) => { timer.Stop(); if (banner == w) banner = null; };
            banner = w;
            w.Show();
            timer.Start();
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

        public const int IdClip = 0xCA01, IdRecord = 0xCA02, IdPicker = 0xCA03;
        public static readonly Dictionary<string, string> HotkeyProblems = new Dictionary<string, string>();
        public const string DefClip = "Alt+F10", DefRecord = "Alt+F9", DefPicker = "Ctrl+Alt+P", DefShotWin = "Alt+Snapshot", DefShotScroll = "Ctrl+Alt+Snapshot";
        public const int IdShotWin = 0xCA04, IdShotScroll = 0xCA05, IdShotText = 0xCA06;
        public const string DefShotText = "Ctrl+Alt+T";

        public static string HotName(string id, bool any)
        {
            var c = Hotkeys.Normalize(id);
            return c.Length == 0 ? (any ? "le raccourci" : "Aucun") : Hotkeys.Display(c);
        }

        public static void AtStartup(Shell shell)
        {
            if (shell.Still) return;
            if (!shell.VisibleModules.Any(m => m.Id == "capture")) return;
            ApplyHotkeys();
            GameWatch.Start(shell);
            var s = CapSettings.Get();
            if (s.BufferOn && ColisApp.Video.Ready) shell.Dispatcher.BeginInvoke(new Action(() => StartBuffer()), DispatcherPriority.ApplicationIdle);
            shell.Dispatcher.BeginInvoke(new Action(() => Cleanup.Soon()), DispatcherPriority.ApplicationIdle);
            shell.Closed += (o, e) => StopAll();
            AppDomain.CurrentDomain.ProcessExit += (o, e) => StopAll();
        }

        public static void ApplyHotkeys()
        {
            var shell = Shell.Current;
            if (shell == null || shell.Still) return;
            HotkeyProblems.Clear();
            var s = CapSettings.Get();
            Note("clip", Hotkeys.Set(IdClip, "Capture : garder un clip", s.HotClip, SaveClip));
            Note("record", Hotkeys.Set(IdRecord, "Capture : lancer ou arrêter la vidéo", s.HotRecord, () => { var t = ToggleRecord(); }));
            Note("picker", Hotkeys.Set(IdPicker, "Capture : pipette et règle", s.HotPicker, () => Picker.Open(false)));
            Note("shotwin", Hotkeys.Set(IdShotWin, "Capture : la fenêtre active", s.HotShotWin, () => Shots.ActiveWindow(true)));
            Note("shotscroll", Hotkeys.Set(IdShotScroll, "Capture : capture défilante", s.HotShotScroll, () => Shots.Scrolling(true)));
            Note("shottext", Hotkeys.Set(IdShotText, "Capture : lire le texte d'une zone de l'écran", s.HotShotText, () => ScreenText.Read(true)));
        }

        static void Note(string what, string problem) { if (problem != null) HotkeyProblems[what] = problem; }
    }

    /// <summary>Les vidéos enregistrées (dossier Vidéos › MyDashboard et son sous-dossier Clips).</summary>
    public static class Library
    {
        public class Item
        {
            public string Path; public DateTime When; public long Size; public bool Clip;
            public string Game; public bool Fav; public double Duration;     // durée 0 : pas encore mesurée
        }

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
                    if (f.EndsWith(".en-cours.mkv", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".partiel.mp4", StringComparison.OrdinalIgnoreCase)) continue;
                    var fi = new FileInfo(f);
                    var e = LibIndex.Get(f);
                    l.Add(new Item { Path = f, When = fi.LastWriteTime, Size = fi.Length, Clip = dir == s.ClipFolder, Game = e.Game, Fav = e.Fav, Duration = e.Size == fi.Length ? e.Duration : 0 });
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

        /// <summary>Mesure les durées manquantes (ffprobe), les garde dans l'index. Renvoie vrai si quelque chose a changé.</summary>
        public static bool MeasureDurations(List<Item> items)
        {
            bool any = false;
            foreach (var it in items.Where(x => x.Duration <= 0))
            {
                try
                {
                    var v = ColisApp.Video.Probe(it.Path);
                    if (v == null || v.Duration <= 0) continue;
                    var e = LibIndex.Get(it.Path); e.Duration = v.Duration; e.Size = it.Size;
                    it.Duration = v.Duration; any = true;
                }
                catch { }
            }
            if (any) LibIndex.Save();
            return any;
        }

        public static void Open(string path) { try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { } }
        public static void Reveal(string path) { try { Process.Start("explorer.exe", "/select,\"" + path + "\""); } catch { } }
    }
}
