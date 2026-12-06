using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace MyDashboard.CaptureApp
{
    // ------------------------------------------------------------------ DXGI : les écrans tels que ddagrab les numérote

    [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDXGIFactory1
    {
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        [PreserveSig] int EnumAdapters(uint i, out IDXGIAdapter a);
    }

    [ComImport, Guid("2411e7e1-12ac-4ccf-bd14-9798e8534dc0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDXGIAdapter
    {
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        [PreserveSig] int EnumOutputs(uint i, out IDXGIOutput o);
    }

    [ComImport, Guid("ae02eedb-c735-4690-8d52-5a8dc20213aa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDXGIOutput
    {
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        [PreserveSig] int GetDesc(out DxgiOutputDesc d);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DxgiOutputDesc
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public int L, T, R, B;
        public int Attached, Rotation;
        public IntPtr Monitor;
    }

    /// <summary>Un écran, avec le numéro que ddagrab attend (sorties de la première carte graphique).</summary>
    public class Output
    {
        public int Index;
        public string Device;
        public Rectangle Bounds;      // pixels du bureau
        public bool Primary;
        public string Label(int n) { return "Écran " + n + "  ·  " + Bounds.Width + "×" + Bounds.Height + (Primary ? " (principal)" : ""); }
    }

    /// <summary>Ce que ffmpeg doit filmer : un écran, éventuellement recadré, et la taille de sortie.</summary>
    public class Target
    {
        public int Output;
        public int X, Y, W, H;        // dans l'écran (recadrage) ; W = 0 : tout l'écran
        public int OutW, OutH;        // 0 : taille d'origine
        public string Note;           // ex. « fenêtre introuvable : tout l'écran »
        public string Describe { get { return (W > 0 ? W + "×" + H : "écran entier") + (OutH > 0 ? " → " + OutW + "×" + OutH : ""); } }
    }

    public static class Screens
    {
        [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid iid, out IDXGIFactory1 f);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, int flags);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE dm);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        /// <summary>Fréquence de l'écran (Hz) : filmer plus vite ne ferait que doubler les images. 60 si on ne sait pas.</summary>
        public static int Refresh(int outputIndex)
        {
            try
            {
                var o = List().FirstOrDefault(x => x.Index == outputIndex) ?? List().FirstOrDefault();
                var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                if (o != null && EnumDisplaySettings(o.Device, -1, ref dm) && dm.dmDisplayFrequency > 1) return dm.dmDisplayFrequency;
            }
            catch { }
            return 60;
        }

        /// <summary>Les écrans de la carte graphique principale, dans l'ordre de ddagrab.</summary>
        public static List<Output> List()
        {
            var l = new List<Output>();
            try
            {
                var iid = typeof(IDXGIFactory1).GUID;
                IDXGIFactory1 f;
                if (CreateDXGIFactory1(ref iid, out f) != 0 || f == null) return Fallback();
                IDXGIAdapter a;
                if (f.EnumAdapters(0, out a) == 0 && a != null)
                {
                    for (uint i = 0; i < 16; i++)
                    {
                        IDXGIOutput o;
                        if (a.EnumOutputs(i, out o) != 0 || o == null) break;
                        DxgiOutputDesc d;
                        if (o.GetDesc(out d) == 0)
                            l.Add(new Output { Index = (int)i, Device = d.DeviceName, Bounds = new Rectangle(d.L, d.T, d.R - d.L, d.B - d.T), Primary = d.L == 0 && d.T == 0 });
                        Marshal.ReleaseComObject(o);
                    }
                    Marshal.ReleaseComObject(a);
                }
                Marshal.ReleaseComObject(f);
            }
            catch { }
            return l.Count > 0 ? l : Fallback();
        }

        static List<Output> Fallback()
        {
            var s = System.Windows.Forms.Screen.AllScreens;
            return s.Select((x, i) => new Output { Index = i, Device = x.DeviceName, Bounds = x.Bounds, Primary = x.Primary }).ToList();
        }

        static Output Containing(List<Output> outs, Rectangle r)
        {
            var c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
            return outs.FirstOrDefault(o => o.Bounds.Contains(c)) ?? outs.OrderByDescending(o => { var i = Rectangle.Intersect(o.Bounds, r); return (long)i.Width * i.Height; }).FirstOrDefault();
        }

        // ------------------------------------------------------------------ fenêtres

        static string ImageOf(int pid)
        {
            var h = OpenProcess(0x1000, false, pid);   // PROCESS_QUERY_LIMITED_INFORMATION
            if (h == IntPtr.Zero) return null;
            try { var sb = new StringBuilder(1024); int n = sb.Capacity; return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null; }
            finally { CloseHandle(h); }
        }

        public class Win { public IntPtr Handle; public int Pid; public string Exe, Path; public Rectangle Rect; }

        /// <summary>Les grandes fenêtres visibles (une par programme : la plus grande).</summary>
        public static List<Win> Windows()
        {
            var l = new List<Win>();
            int own = Process.GetCurrentProcess().Id;
            try
            {
                EnumWindows((h, x) =>
                {
                    if (!IsWindowVisible(h) || IsIconic(h)) return true;
                    if ((GetWindowLong(h, -20) & 0x80) != 0) return true;      // WS_EX_TOOLWINDOW
                    RECT r;
                    if (DwmGetWindowAttribute(h, 9, out r, 16) != 0 && !GetWindowRect(h, out r)) return true;
                    if (r.R - r.L < 320 || r.B - r.T < 200) return true;
                    int pid; GetWindowThreadProcessId(h, out pid);
                    if (pid == 0 || pid == own) return true;
                    l.Add(new Win { Handle = h, Pid = pid, Rect = new Rectangle(r.L, r.T, r.R - r.L, r.B - r.T) });
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            foreach (var w in l)
            {
                w.Path = ImageOf(w.Pid);
                w.Exe = w.Path != null ? System.IO.Path.GetFileNameWithoutExtension(w.Path) : null;
            }
            return l.Where(w => w.Exe != null)
                    .GroupBy(w => w.Pid).Select(g => g.OrderByDescending(w => (long)w.Rect.Width * w.Rect.Height).First()).ToList();
        }

        /// <summary>Le programme dont la fenêtre est sous ce point (pixels du bureau).</summary>
        public static string ExeAt(int x, int y)
        {
            try
            {
                var h = GetAncestor(WindowFromPoint(new POINT { X = x, Y = y }), 2);   // GA_ROOT
                int pid; GetWindowThreadProcessId(h, out pid);
                if (pid == 0 || pid == Process.GetCurrentProcess().Id) return null;
                var p = ImageOf(pid);
                return p != null ? System.IO.Path.GetFileNameWithoutExtension(p) : null;
            }
            catch { return null; }
        }

        /// <summary>Nom lisible d'un programme (nom du produit, sinon nom du fichier).</summary>
        public static string Pretty(string exe)
        {
            try
            {
                var p = Process.GetProcessesByName(exe).FirstOrDefault();
                if (p != null)
                {
                    string name = null;
                    try { name = FileVersionInfo.GetVersionInfo(ImageOf(p.Id)).ProductName; } catch { }
                    if (!string.IsNullOrWhiteSpace(name) && name.Length <= 40 && !name.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase)) return name.Replace("™", "").Replace("®", "").Trim();
                }
            }
            catch { }
            return exe;
        }

        // ------------------------------------------------------------------ cible

        static int Even(int v) { return Math.Max(2, v - (v & 1)); }

        public static Target Resolve(CapSettings s)
        {
            var outs = List();
            var t = new Target();
            var scr = outs.FirstOrDefault(o => o.Index == s.Screen) ?? outs.FirstOrDefault();
            Rectangle want = Rectangle.Empty;
            if (s.Source == "region" && s.Region != null && s.Region.Length == 4 && s.Region[2] > 16 && s.Region[3] > 16)
                want = new Rectangle(s.Region[0], s.Region[1], s.Region[2], s.Region[3]);
            else if (s.Source == "window" && !string.IsNullOrEmpty(s.WindowExe))
            {
                var w = Windows().Where(x => string.Equals(x.Exe, s.WindowExe, StringComparison.OrdinalIgnoreCase)).OrderByDescending(x => (long)x.Rect.Width * x.Rect.Height).FirstOrDefault();
                if (w != null) want = w.Rect;
                else t.Note = "fenêtre de « " + s.WindowExe + " » introuvable : tout l'écran est filmé";
            }
            if (want != Rectangle.Empty)
            {
                var o = Containing(outs, want) ?? scr;
                if (o != null)
                {
                    scr = o;
                    var r = Rectangle.Intersect(want, o.Bounds);
                    if (r.Width >= 16 && r.Height >= 16 && (r.Width < o.Bounds.Width || r.Height < o.Bounds.Height))
                    {
                        t.X = r.X - o.Bounds.X; t.Y = r.Y - o.Bounds.Y; t.W = Even(r.Width); t.H = Even(r.Height);
                    }
                }
            }
            t.Output = scr != null ? scr.Index : 0;
            int sw = t.W > 0 ? t.W : scr != null ? scr.Bounds.Width : 1920, sh = t.H > 0 ? t.H : scr != null ? scr.Bounds.Height : 1080;
            if (s.Scale > 0 && sh > s.Scale)
            {
                t.OutH = Even(s.Scale);
                t.OutW = Even((int)Math.Round(sw * (double)s.Scale / sh));
            }
            return t;
        }

        /// <summary>L'entrée ddagrab de ffmpeg pour cette cible.</summary>
        public static string Ddagrab(Target t, int fps)
        {
            var a = "ddagrab=output_idx=" + t.Output + ":framerate=" + fps + ":draw_mouse=1";
            if (t.W > 0) a += ":offset_x=" + t.X + ":offset_y=" + t.Y + ":video_size=" + t.W + "x" + t.H;
            return a;
        }
    }
}
