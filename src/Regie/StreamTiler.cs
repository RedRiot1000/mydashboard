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
        public class Popout { public IntPtr Hwnd; public string Title; public RECT Assigned; public bool Released; public long Order; public bool Ghost, WasLayered, WasTopmost, Parked; }
        /// <summary>Un petit widget qui montre un seul stream : sa place, son rang voulu (0 = le premier libre), le stream choisi avec les flèches, et celui qu'il montre.</summary>
        public class Slot { public string Id; public RECT Area; public int Want; public IntPtr Pick, Shown; }
        /// <summary>Les streams affichables, dans l'ordre où ils se sont ouverts.</summary>
        public List<IntPtr> Ready = new List<IntPtr>();
        /// <summary>0 = fenêtre collée par-dessus la Régie ; 1 = fenêtre rendue invisible (la Régie en montre une copie) ; 2 = fenêtre rangée derrière la Régie.</summary>
        public int Mode;
        /// <summary>Hauteur rognée en haut et en bas de la copie : la fenêtre cachée est agrandie d'autant pour que l'image reste en 16:9.</summary>
        public int ExtraHeight;
        /// <summary>Plusieurs lives dans une seule fenêtre : cachée, elle prend toute cette place (l'écran de la Régie) pour que chacun reste net. Vide = la taille de sa case.</summary>
        public RECT Big;
        IntPtr lastRegie;
        public StreamTiler() { AppDomain.CurrentDomain.ProcessExit += (s, e) => ReleaseAll(); }
        long counter;

        readonly Dictionary<IntPtr, Popout> known = new Dictionary<IntPtr, Popout>();
        readonly HashSet<IntPtr> logged = new HashSet<IntPtr>();
        HashSet<uint> pids = new HashSet<uint>();
        DateTime pidsAt = DateTime.MinValue;
        IntPtr main = IntPtr.Zero;
        const int Gap = 8;
        readonly bool testMode = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("REGIE_TEST_PROCS"));

        public List<Popout> Managed { get { return known.Values.Where(p => !p.Released).ToList(); } }

        /// <summary>Relit les fenêtres de Discord et range celles qui sont gérées : d'abord dans les petits widgets (<paramref name="slots"/>), le reste dans le grand bloc s'il est affiché. Renvoie vrai si la liste a changé.</summary>
        public bool Update(RECT area, bool block, List<Slot> slots, IntPtr regie)
        {
            if ((DateTime.Now - pidsAt).TotalSeconds > 4) RefreshPids();
            lastRegie = regie;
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
            foreach (var h in known.Keys.Where(k => !candidates.Contains(k) || k == main).ToList()) { if (known[h].Ghost) Restore(known[h]); known.Remove(h); }

            // Une fenêtre déplacée hors de la zone par l'utilisateur n'est plus gérée ; ramenée dedans, elle l'est de nouveau
            foreach (var p in known.Values.Where(p => p.Assigned.Width > 0))
            {
                RECT r; GetWindowRect(p.Hwnd, out r);
                int cx = (r.Left + r.Right) / 2, cy = (r.Top + r.Bottom) / 2;
                bool inside = (block && Holds(area, cx, cy)) || slots.Any(s => Holds(s.Area, cx, cy));
                // cachée, elle ne peut pas être déplacée à la main ; et là où la Régie l'a mise, ce n'est pas la main non plus (bloc déplacé)
                p.Released = Mode == 0 && !inside && (p.Released || !Holds(p.Assigned, cx, cy));
            }

            var managed = Managed.Where(p => !IsIconic(p.Hwnd) && !IsZoomed(p.Hwnd)).OrderBy(p => p.Order).ToList();
            Ready = managed.Select(p => p.Hwnd).ToList();
            var give = Assign(managed.Select(p => p.Hwnd.ToInt64()).ToList(), slots.Select(s => s.Pick.ToInt64()).ToList(), slots.Select(s => s.Want).ToList());
            for (int i = 0; i < slots.Count; i++) slots[i].Shown = give[i] < 0 ? IntPtr.Zero : managed[give[i]].Hwnd;

            if ((GetAsyncKeyState(0x01 /*bouton gauche*/) & 0x8000) != 0) return Managed.Count != before; // pas pendant un glisser
            var cells = Layout(area, managed.Count - give.Count(x => x >= 0));
            int inBlock = 0;
            for (int i = 0; i < managed.Count; i++)
            {
                var p = managed[i];
                int at = Array.IndexOf(give, i);
                // plus de place : le stream attend, pas montré, qu'une flèche l'appelle
                bool parked = at < 0 && !block;
                var c = at >= 0 ? slots[at].Area : block ? cells[inBlock++] : slots[0].Area;
                RECT r; GetWindowRect(p.Hwnd, out r);
                bool first = p.Assigned.Width == 0 || p.Parked;
                bool parking = parked && !p.Parked;
                p.Parked = parked;
                p.Assigned = c;
                var w = at < 0 && block && Mode != 0 && Big.Width > 0 && cells.Count == 1 ? Big : WindowFor(c, Mode, ExtraHeight);
                if (r.Left != w.Left || r.Top != w.Top || r.Width != w.Width || r.Height != w.Height)
                    SetWindowPos(p.Hwnd, IntPtr.Zero, w.Left, w.Top, w.Width, w.Height, 0x0004 /*NOZORDER*/ | 0x0010 /*NOACTIVATE*/);
                if (Mode == 1 && !p.Ghost) Hide(p);
                else if (Mode == 1 && (GetWindowLong(p.Hwnd, -20) & 0x8) == 0) SetWindowPos(p.Hwnd, new IntPtr(-1), 0, 0, 0, 0, TopFlags);   // Discord l'a remise dans l'ordre normal
                if (Mode != 1 && p.Ghost) Restore(p);
                if (Mode == 2 && regie != IntPtr.Zero) SetWindowPos(p.Hwnd, regie, 0, 0, 0, 0, TopFlags);   // juste derrière la Régie
                if (parking && Mode == 0 && regie != IntPtr.Zero) SetWindowPos(p.Hwnd, regie, 0, 0, 0, 0, TopFlags);
                if (first && !parked && regie != IntPtr.Zero && Mode != 2)
                {
                    // Nouveau stream : Régie passe devant (sans prendre le focus), puis le stream par-dessus
                    SetWindowPos(regie, IntPtr.Zero, 0, 0, 0, 0, TopFlags);
                    BringStreamsToTop();
                }
            }
            return Managed.Count != before;
        }

        static bool Holds(RECT r, int x, int y) { return x >= r.Left && x <= r.Right && y >= r.Top && y <= r.Bottom; }

        /// <summary>
        /// Quel stream va dans quel petit widget (-1 = aucun). Passent d'abord ceux choisis avec les flèches, puis les rangs fixés dans les réglages,
        /// puis les widgets « le premier libre ». Un stream n'est jamais à deux endroits.
        /// </summary>
        public static int[] Assign(List<long> streams, List<long> picks, List<int> wants)
        {
            var res = Enumerable.Repeat(-1, picks.Count).ToArray();
            var taken = new HashSet<int>();
            for (int i = 0; i < res.Length; i++) { int at = picks[i] == 0 ? -1 : streams.IndexOf(picks[i]); if (at >= 0 && taken.Add(at)) res[i] = at; }
            for (int i = 0; i < res.Length; i++) if (res[i] < 0 && wants[i] > 0 && wants[i] <= streams.Count && taken.Add(wants[i] - 1)) res[i] = wants[i] - 1;
            for (int i = 0; i < res.Length; i++)
            {
                // un rang fixe dont le stream est pris ailleurs (par les flèches) se rabat sur un autre ; s'il n'est pas ouvert, le widget attend
                if (res[i] >= 0 || wants[i] > streams.Count) continue;
                for (int k = 0; k < streams.Count; k++) if (taken.Add(k)) { res[i] = k; break; }
            }
            return res;
        }

        const uint TopFlags = 0x0001 /*NOSIZE*/ | 0x0002 /*NOMOVE*/ | 0x0010 /*NOACTIVATE*/;

        /// <summary>Remet les fenêtres de stream par-dessus (appelé quand Régie passe au premier plan).</summary>
        public void BringStreamsToTop()
        {
            foreach (var p in Managed.OrderBy(p => p.Order))
                if (Mode != 1 && !(Mode == 0 && p.Parked)) SetWindowPos(p.Hwnd, Mode == 2 ? lastRegie : IntPtr.Zero, 0, 0, 0, 0, TopFlags);
        }

        /// <summary>
        /// La place de la fenêtre de Discord pour une case. Collée : toute la case. Cachée : une image 16:9 qui tient dans la case,
        /// plus la hauteur qui sera rognée (barre de titre), pour que la copie n'ait pas de bandes noires.
        /// </summary>
        public static RECT WindowFor(RECT cell, int mode, int extraHeight)
        {
            if (mode == 0) return cell;
            int w = Math.Max(320, Math.Min(cell.Width, cell.Height * 16 / 9));
            int h = w * 9 / 16 + Math.Max(0, extraHeight);
            return new RECT { Left = cell.Left, Top = cell.Top, Right = cell.Left + w, Bottom = cell.Top + h };
        }

        const int ExLayered = 0x80000, ExTransparent = 0x20;

        /// <summary>Rend la fenêtre invisible et traversée par les clics : elle continue d'être dessinée, donc sa copie reste vivante.</summary>
        void Hide(Popout p)
        {
            int ex = GetWindowLong(p.Hwnd, -20);
            p.WasLayered = (ex & ExLayered) != 0 && (ex & ExTransparent) == 0;
            SetWindowLong(p.Hwnd, -20, ex | ExLayered | ExTransparent);
            SetLayeredWindowAttributes(p.Hwnd, 0, 1, 2 /*alpha*/);
            // Toujours devant : recouverte par une autre fenêtre, Discord arrête de la dessiner et la copie devient noire
            p.WasTopmost = (ex & 0x8) != 0;
            SetWindowPos(p.Hwnd, new IntPtr(-1) /*toujours devant*/, 0, 0, 0, 0, TopFlags);
            p.Ghost = true;
        }

        void Restore(Popout p)
        {
            p.Ghost = false;
            if (!IsWindow(p.Hwnd)) return;
            int ex = GetWindowLong(p.Hwnd, -20);
            if (p.WasLayered) { SetWindowLong(p.Hwnd, -20, ex & ~ExTransparent); SetLayeredWindowAttributes(p.Hwnd, 0, 255, 2); }
            else SetWindowLong(p.Hwnd, -20, ex & ~(ExLayered | ExTransparent));
            if (!p.WasTopmost) SetWindowPos(p.Hwnd, new IntPtr(-2) /*plus toujours devant*/, 0, 0, 0, 0, TopFlags);
        }

        /// <summary>Rend toutes les fenêtres cachées à Discord (Régie fermée, réduite ou revenue dans MyDashboard).</summary>
        public void ReleaseAll()
        {
            foreach (var p in known.Values.Where(x => x.Ghost).ToList()) { try { Restore(p); } catch { } }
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
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int cy, uint flags);
    }
}
