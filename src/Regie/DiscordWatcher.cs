using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;

namespace MyDashboard.RegieApp
{
    /// <summary>
    /// Lit l'interface de Discord via l'accessibilité Windows (comme un lecteur d'écran) pour :
    ///  1. repérer les lives des autres personnes de l'appel ;
    ///  2. cliquer « Regarder le stream » une fois par live ;
    ///  3. sortir le lecteur dans une fenêtre (« Passer en lecteur réduit »), que StreamTiler range ensuite.
    /// Se repère aux libellés français de Discord.
    /// </summary>
    public class DiscordWatcher
    {
        const string TilePrefix = "Vignette d'appel, stream, ";
        const string WatchLabel = "Regarder le stream";
        const string StopWatchLabel = "Arrêter de regarder";
        const string PopoutLabel = "Passer en lecteur réduit";
        const string ExitFullscreenLabel = "Quitter le mode plein écran";

        readonly Func<string> selfName;
        readonly Func<bool> enabled;
        readonly Func<bool> inVoice;
        Thread thread;
        volatile bool stopping;

        readonly HashSet<string> handled = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // lives déjà lancés une fois
        bool popoutDone;          // pop-out déjà ouverte pour cette série de lives
        DateTime lastAction = DateTime.MinValue;

        /// <summary>Pseudos (nom d'utilisateur Discord) des autres personnes actuellement en live.</summary>
        public event Action<List<string>> LiveChanged;
        string lastLive = "";

        public DiscordWatcher(Func<string> selfName, Func<bool> enabled, Func<bool> inVoice = null) { this.selfName = selfName; this.enabled = enabled; this.inVoice = inVoice; }

        public void Start()
        {
            thread = new Thread(Run) { IsBackground = true, Name = "Discord lives" };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }
        public void Stop() { stopping = true; }

        void Run()
        {
            while (!stopping)
            {
                // Parcourir les boutons de Discord le ralentit : on ne le fait que connecté et dans un salon vocal.
                // Hors vocal, il n'y a aucun live à repérer : on attend, sans rien lui demander.
                bool open = false, known = false, voice = false, auto = false;
                try
                {
                    open = DiscordRpc.DiscordOpen();
                    known = !string.IsNullOrEmpty(selfName());
                    voice = inVoice == null || inVoice();
                    auto = enabled();
                }
                catch { }
                try
                {
                    if (Pace.ShouldScan(open, known, voice)) Tick();
                    else Publish(new List<string>());
                }
                catch (Exception ex) { Log("erreur : " + ex.Message); }
                int wait = Pace.WatchDelay(open, known, voice, auto);
                for (int i = 0; i < wait / 100 && !stopping; i++) Thread.Sleep(100);
            }
        }

        class Btn { public string Name; public Rect Box; public AutomationElement El; }

        void Tick()
        {
            IntPtr main; List<IntPtr> popouts;
            FindWindows(out main, out popouts);
            if (main == IntPtr.Zero) { Publish(new List<string>()); return; }

            // pas encore connecté : impossible d'écarter mon propre live, inutile de parcourir Discord (ça le ralentit)
            string self = selfName();
            if (string.IsNullOrEmpty(self)) return;

            var mainBtns = Buttons(main);
            var popBtns = popouts.SelectMany(Buttons).ToList();
            var all = mainBtns.Concat(popBtns).ToList();
            var tiles = all.Where(b => b.Name.StartsWith(TilePrefix)).ToList();
            var live = tiles.Select(b => b.Name.Substring(TilePrefix.Length).Trim())
                            .Where(n => n.Length > 0 && !n.Equals(self, StringComparison.OrdinalIgnoreCase))
                            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            Publish(live);

            // Les lives terminés peuvent être relancés la prochaine fois
            handled.RemoveWhere(n => !live.Contains(n, StringComparer.OrdinalIgnoreCase));
            if (live.Count == 0) { popoutDone = false; return; }
            if (!enabled()) return;
            if ((DateTime.Now - lastAction).TotalSeconds < 2.5) return; // laisse Discord réagir

            // 1. Regarder chaque nouveau live une fois
            bool watching = all.Any(b => b.Name == StopWatchLabel);
            foreach (var name in live.Where(n => !handled.Contains(n)).ToList())
            {
                var tile = tiles.First(t => t.Name.Substring(TilePrefix.Length).Trim().Equals(name, StringComparison.OrdinalIgnoreCase));
                var watchBtn = all.FirstOrDefault(b => b.Name == WatchLabel && Inside(b.Box, tiles.Where(t => t.Name == tile.Name)));
                handled.Add(name);
                if (watchBtn != null) { Invoke(watchBtn, "regarder le live de " + name); return; }
                if (!watching) { Invoke(tile, "ouvrir le live de " + name); return; }
            }

            // 2. Sortir le lecteur dans sa propre fenêtre (une fois ; si tu la fermes, elle ne revient pas avant le prochain live)
            if (popouts.Count > 0) { popoutDone = true; return; }
            if (popoutDone || !mainBtns.Any(b => b.Name == StopWatchLabel)) return;
            var exitFs = mainBtns.FirstOrDefault(b => b.Name == ExitFullscreenLabel);
            if (exitFs != null) { Invoke(exitFs, "quitter le plein écran de Discord"); return; }
            var pop = mainBtns.FirstOrDefault(b => b.Name == PopoutLabel);
            if (pop != null) { Invoke(pop, "sortir le lecteur dans une fenêtre"); popoutDone = true; }
        }

        static bool Inside(Rect r, IEnumerable<Btn> tiles)
        {
            var c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
            return tiles.Any(t => t.Box.Contains(c));
        }

        void Invoke(Btn b, string what)
        {
            lastAction = DateTime.Now;
            object p;
            if (b.El.TryGetCurrentPattern(InvokePattern.Pattern, out p)) { ((InvokePattern)p).Invoke(); Log(what); }
            else Log("impossible de " + what);
        }

        void Publish(List<string> live)
        {
            var key = string.Join("|", live.OrderBy(s => s));
            if (key == lastLive) return;
            lastLive = key;
            var h = LiveChanged; if (h != null) h(live);
        }

        static List<Btn> Buttons(IntPtr hwnd)
        {
            var res = new List<Btn>();
            try
            {
                var root = AutomationElement.FromHandle(hwnd);
                var cond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
                foreach (AutomationElement e in root.FindAll(TreeScope.Descendants, cond))
                {
                    try
                    {
                        var n = e.Current.Name;
                        if (string.IsNullOrEmpty(n)) continue;
                        if (n.StartsWith(TilePrefix) || n == WatchLabel || n == StopWatchLabel || n == PopoutLabel || n == ExitFullscreenLabel)
                            res.Add(new Btn { Name = n, Box = e.Current.BoundingRectangle, El = e });
                    }
                    catch { }
                }
            }
            catch { }
            return res;
        }

        // ---------- fenêtres de Discord ----------

        public static void FindWindows(out IntPtr main, out List<IntPtr> popouts)
        {
            var pids = new HashSet<uint>();
            foreach (var name in new[] { "Discord", "DiscordPTB", "DiscordCanary" })
                foreach (var p in Process.GetProcessesByName(name)) { pids.Add((uint)p.Id); p.Dispose(); }
            var wins = new List<IntPtr>();
            EnumWindows((h, l) =>
            {
                uint pid; GetWindowThreadProcessId(h, out pid);
                if (pids.Contains(pid) && IsWindowVisible(h) && ClassOf(h) == "Chrome_WidgetWin_1" && (GetWindowLong(h, -20) & 0x80) == 0)
                {
                    RECT r; GetWindowRect(h, out r);
                    if (r.Right - r.Left >= 240 && r.Bottom - r.Top >= 160) wins.Add(h);
                }
                return true;
            }, IntPtr.Zero);
            main = wins.Where(IsMainTitle).OrderByDescending(Area).FirstOrDefault();
            if (main == IntPtr.Zero && wins.Count > 0) main = wins.OrderByDescending(Area).First();
            var m = main;
            popouts = wins.Where(h => h != m).ToList();
        }

        public static bool IsMainTitle(IntPtr h)
        {
            var t = TitleOf(h);
            return t == "Discord" || t.EndsWith(" - Discord");
        }

        static long Area(IntPtr h) { RECT r; GetWindowRect(h, out r); return (long)(r.Right - r.Left) * (r.Bottom - r.Top); }
        static string TitleOf(IntPtr h) { var sb = new StringBuilder(256); GetWindowText(h, sb, 256); return sb.ToString(); }
        static string ClassOf(IntPtr h) { var sb = new StringBuilder(64); GetClassName(h, sb, 64); return sb.ToString(); }

        static void Log(string s)
        {
            try
            {
                var path = Path.Combine(Config.Dir, "discord-auto.log");
                if (File.Exists(path) && new FileInfo(path).Length > 256 * 1024) File.Delete(path);
                File.AppendAllText(path, DateTime.Now.ToString("dd/MM HH:mm:ss") + " " + s + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    }
}
