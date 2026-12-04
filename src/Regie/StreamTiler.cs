using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace MyDashboard.RegieApp
{
    /// <summary>
    /// Repère les fenêtres « pop out » de Discord (streams sortis de la fenêtre principale)
    /// et les range en mosaïque dans un rectangle de l'écran (pixels physiques).
    /// Simple gestion de fenêtres : rien n'est lu ni modifié dans Discord.
    /// </summary>
    public class StreamTiler
    {
        public class Popout { public IntPtr Hwnd; public string Title; public RECT Assigned; public bool Released; public long Order; }
        long counter;

        readonly Dictionary<IntPtr, Popout> known = new Dictionary<IntPtr, Popout>();
        readonly HashSet<IntPtr> logged = new HashSet<IntPtr>();
        HashSet<uint> pids = new HashSet<uint>();
        DateTime pidsAt = DateTime.MinValue;
        IntPtr main = IntPtr.Zero;
        const int Gap = 8;
        readonly bool testMode = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("REGIE_TEST_PROCS"));

        public List<Popout> Managed { get { return known.Values.Where(p => !p.Released).ToList(); } }

        /// <summary>Relit les fenêtres de Discord et range celles qui sont gérées dans <paramref name="area"/>. Renvoie vrai si la liste a changé.</summary>
        public bool Update(RECT area, IntPtr regie)
        {
            if ((DateTime.Now - pidsAt).TotalSeconds > 4) RefreshPids();
            int before = Managed.Count;

            var candidates = new List<IntPtr>();
            if (pids.Count > 0)
                EnumWindows((h, l) =>
                {
                    uint pid; GetWindowThreadProcessId(h, out pid);
                    if (pids.Contains(pid) && IsWindowVisible(h) && (testMode || ClassOf(h) == "Chrome_WidgetWin_1")
                        && (GetWindowLong(h, -20 /*EXSTYLE*/) & 0x80 /*TOOLWINDOW*/) == 0)
                    {
                        RECT r; GetWindowRect(h, out r);
                        if (r.Width >= 240 && r.Height >= 160) candidates.Add(h);
                    }
                    return true;
                }, IntPtr.Zero);

            // Fenêtre principale : titre « … - Discord » (les pop-out portent juste le nom de l'appel)
            var titled = candidates.Where(DiscordWatcher.IsMainTitle).OrderByDescending(Area).ToList();
            if (titled.Count > 0) main = titled[0];
            else if (main == IntPtr.Zero || !IsWindow(main) || !candidates.Contains(main))
                main = candidates.Count == 1 ? candidates[0] : IntPtr.Zero;

            foreach (var h in candidates)
            {
                if (h == main) continue;
                if (logged.Add(h)) Log(h);
                if (!known.ContainsKey(h)) known[h] = new Popout { Hwnd = h, Title = TitleOf(h), Order = ++counter };
                known[h].Title = TitleOf(h);
            }
            foreach (var h in known.Keys.Where(k => !candidates.Contains(k) || k == main).ToList()) known.Remove(h);

            // Une fenêtre déplacée hors de la zone par l'utilisateur n'est plus gérée ; ramenée dedans, elle l'est de nouveau
            foreach (var p in known.Values.Where(p => p.Assigned.Width > 0))
            {
                RECT r; GetWindowRect(p.Hwnd, out r);
                int cx = (r.Left + r.Right) / 2, cy = (r.Top + r.Bottom) / 2;
                p.Released = cx < area.Left || cx > area.Right || cy < area.Top || cy > area.Bottom;
            }

            if ((GetAsyncKeyState(0x01 /*bouton gauche*/) & 0x8000) != 0) return Managed.Count != before; // pas pendant un glisser
            var managed = Managed.Where(p => !IsIconic(p.Hwnd) && !IsZoomed(p.Hwnd)).OrderBy(p => p.Order).ToList();
            var cells = Layout(area, managed.Count);
            for (int i = 0; i < managed.Count; i++)
            {
                var p = managed[i]; var c = cells[i];
                RECT r; GetWindowRect(p.Hwnd, out r);
                bool first = p.Assigned.Width == 0;
                p.Assigned = c;
                if (r.Left != c.Left || r.Top != c.Top || r.Width != c.Width || r.Height != c.Height)
                    SetWindowPos(p.Hwnd, IntPtr.Zero, c.Left, c.Top, c.Width, c.Height, 0x0004 /*NOZORDER*/ | 0x0010 /*NOACTIVATE*/);
                if (first && regie != IntPtr.Zero)
                {
                    // Nouveau stream : Régie passe devant (sans prendre le focus), puis le stream par-dessus
                    SetWindowPos(regie, IntPtr.Zero, 0, 0, 0, 0, TopFlags);
                    BringStreamsToTop();
                }
            }
            return Managed.Count != before;
        }

        const uint TopFlags = 0x0001 /*NOSIZE*/ | 0x0002 /*NOMOVE*/ | 0x0010 /*NOACTIVATE*/;

        /// <summary>Remet les fenêtres de stream par-dessus (appelé quand Régie passe au premier plan).</summary>
        public void BringStreamsToTop()
        {
            foreach (var p in Managed.OrderBy(p => p.Order))
                SetWindowPos(p.Hwnd, IntPtr.Zero, 0, 0, 0, 0, TopFlags);
        }

        /// <summary>Grille qui donne les plus grandes cases au format 16:9.</summary>
        static List<RECT> Layout(RECT a, int n)
        {
            var res = new List<RECT>();
            if (n == 0) return res;
            int bestCols = 1; double bestScore = -1;
            for (int cols = 1; cols <= n; cols++)
            {
                int rows = (n + cols - 1) / cols;
                double w = (a.Width - (cols - 1) * Gap) / (double)cols, h = (a.Height - (rows - 1) * Gap) / (double)rows;
                double fit = Math.Min(w, h * 16 / 9.0); // largeur d'une image 16:9 qui tient dans la case
                if (fit > bestScore) { bestScore = fit; bestCols = cols; }
            }
            int R = (n + bestCols - 1) / bestCols;
            int cw = (a.Width - (bestCols - 1) * Gap) / bestCols, ch = (a.Height - (R - 1) * Gap) / R;
            for (int i = 0; i < n; i++)
            {
                int row = i / bestCols, col = i % bestCols;
                int inRow = Math.Min(bestCols, n - row * bestCols);
                int offset = (bestCols - inRow) * (cw + Gap) / 2; // dernière ligne incomplète centrée
                int x = a.Left + offset + col * (cw + Gap), y = a.Top + row * (ch + Gap);
                res.Add(new RECT { Left = x, Top = y, Right = x + cw, Bottom = y + ch });
            }
            return res;
        }

        void RefreshPids()
        {
            pidsAt = DateTime.Now;
            var set = new HashSet<uint>();
            var names = new List<string> { "Discord", "DiscordPTB", "DiscordCanary" };
            var test = Environment.GetEnvironmentVariable("REGIE_TEST_PROCS"); // essais : autre appli à traiter comme Discord
            if (!string.IsNullOrEmpty(test)) { names = test.Split(',').ToList(); }
            foreach (var name in names)
                foreach (var p in Process.GetProcessesByName(name)) { set.Add((uint)p.Id); p.Dispose(); }
            pids = set;
        }

        static void Log(IntPtr h)
        {
            try
            {
                RECT r; GetWindowRect(h, out r);
                File.AppendAllText(Path.Combine(Config.Dir, "discord-fenetres.log"),
                    DateTime.Now.ToString("dd/MM HH:mm:ss") + " nouvelle fenêtre : [" + TitleOf(h) + "] " + r.Width + "x" + r.Height + Environment.NewLine);
            }
            catch { }
        }

        static long Area(IntPtr h) { RECT r; GetWindowRect(h, out r); return (long)r.Width * r.Height; }
        static string TitleOf(IntPtr h) { var sb = new StringBuilder(256); GetWindowText(h, sb, 256); return sb.ToString(); }
        static string ClassOf(IntPtr h) { var sb = new StringBuilder(64); GetClassName(h, sb, 64); return sb.ToString(); }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left, Top, Right, Bottom;
            public int Width { get { return Right - Left; } }
            public int Height { get { return Bottom - Top; } }
        }

        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int cy, uint flags);
    }
}
