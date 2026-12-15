using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace MyDashboard.AutomateApp
{
    public static class Store
    {
        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard", "automate"); } }
        static string File_ { get { return Path.Combine(Dir, "regles.json"); } }
        public static bool NoSave;

        public static Data Load()
        {
            Data d = null;
            try { d = Json.Load<Data>(File_); } catch { }
            return Logic.Normalize(d);
        }

        public static void Save(Data d)
        {
            if (NoSave) return;
            try { Directory.CreateDirectory(Dir); } catch { }
            Json.Save(File_, d);
        }
    }

    /// <summary>
    /// Écoute le clavier et la souris (seulement s'il existe une règle activée), lance les règles et envoie clics et touches.
    /// Tout ce qu'un programme a envoyé est ignoré à l'écoute : une règle ne se relance pas elle-même.
    /// </summary>
    public static class Engine
    {
        public static Data Data = Logic.Normalize(null);
        public static event Action Changed;
        /// <summary>Jeu protégé au premier plan (l'écoute est alors retirée), ou null.</summary>
        public static volatile string GuardedExe;
        public static event Action<List<Step>> RecordingEnded; // arrêt par la touche d'urgence

        class Bound { public Rule R; public Trig T; }
        class Runner { public Rule R; public Thread Th; public volatile bool Stop; public IntPtr Hwnd; public DateTime At; public bool Once; public int Delay; }

        static readonly object gate = new object();
        static readonly Dictionary<string, Runner> runners = new Dictionary<string, Runner>();
        static volatile List<Bound> active = new List<Bound>();
        static volatile Trig panic;
        static Timer watch;
        static bool started;

        // ------------------------------------------------------------------ cycle de vie

        public static void Init(Data d)
        {
            Data = d;
            started = true;
            if (watch == null) watch = new Timer(s => { try { Watch(); } catch { } }, null, 300, 400);
            Apply();
        }

        /// <summary>À appeler après chaque changement des règles ou des réglages.</summary>
        public static void Apply()
        {
            if (!started) return;
            panic = Logic.ParseTrigger(Data.Panic);
            // une règle modifiée ou supprimée ne continue pas avec ses anciens réglages
            StopAll();
            try { Watch(); } catch { }
        }

        public static void Shutdown()
        {
            started = false;
            if (watch != null) { watch.Dispose(); watch = null; }
            StopAll();
            EnsureHook(false);
        }

        static bool AnyRule()
        {
            var d = Data;
            return d.Enabled && d.Profiles.Any(p => p.On && p.Rules.Any(r => r.On));
        }

        static string lastExe = null; static uint lastPid; static IntPtr lastFg;

        static void Watch()
        {
            if (!started) return;
            var d = Data;
            IntPtr fg = GetForegroundWindow();
            string exe = ExeOf(fg);
            bool guard = Logic.Guarded(d, exe);
            string g = guard ? exe : null;
            bool notify = g != GuardedExe;
            GuardedExe = g;
            // dans MyDashboard lui-même, aucune règle ne vaut : on peut y choisir ses touches et cliquer tranquille
            bool own = lastPid == (uint)Process.GetCurrentProcess().Id && fg != IntPtr.Zero;
            var list = guard || own ? new List<Rule>() : Logic.Active(d, exe);
            active = list.Select(r => new Bound { R = r, T = Logic.ParseTrigger(r.Trigger) }).ToList();

            List<Runner> run;
            lock (gate) run = runners.Values.ToList();
            foreach (var r in run)
            {
                if (r.Hwnd == IntPtr.Zero && !guard) continue; // pas encore partie (délai de lancement)
                bool gone = !list.Any(x => x.Id == r.R.Id);
                bool switched = d.StopOnSwitch && r.Hwnd != IntPtr.Zero && fg != r.Hwnd && fg != IntPtr.Zero;
                bool late = d.MaxMinutes > 0 && (DateTime.Now - r.At).TotalMinutes >= d.MaxMinutes;
                if (guard || gone || switched || late) r.Stop = true;
            }
            EnsureHook(recording != null || AnyRule() && !guard);
            if (notify) Raise();
        }

        static string ExeOf(IntPtr h)
        {
            if (h == IntPtr.Zero) return "";
            uint pid; GetWindowThreadProcessId(h, out pid);
            if (pid == lastPid && h == lastFg && lastExe != null) return lastExe;
            string n = "";
            try { using (var p = Process.GetProcessById((int)pid)) n = p.ProcessName; } catch { }
            lastPid = pid; lastFg = h; lastExe = n;
            return n;
        }

        public static string ForegroundExe() { return ExeOf(GetForegroundWindow()); }

        static void Raise() { var h = Changed; if (h != null) { try { h(); } catch { } } }

        // ------------------------------------------------------------------ règles en cours

        public static bool IsRunning(string id) { lock (gate) return runners.ContainsKey(id); }
        public static List<string> RunningNames() { lock (gate) return runners.Values.Select(r => string.IsNullOrWhiteSpace(r.R.Name) ? Logic.What(r.R) : r.R.Name).ToList(); }
        public static int RunningCount { get { lock (gate) return runners.Count; } }

        public static void StopAll()
        {
            lock (gate) foreach (var r in runners.Values) r.Stop = true;
        }

        public static void Stop(string id)
        {
            lock (gate) { Runner r; if (runners.TryGetValue(id, out r)) r.Stop = true; }
        }

        /// <summary>Lance une règle (delayMs : le temps de revenir dans le jeu quand on la lance depuis MyDashboard).</summary>
        public static bool Start(Rule rule, bool once, int delayMs = 0)
        {
            if (!started || Logic.Problem(rule) != null || rule.Kind == "remap") return false;
            if (GuardedExe != null) return false;
            var r = new Runner { R = rule.Copy(), Once = once, At = DateTime.Now, Delay = delayMs };
            lock (gate)
            {
                if (runners.ContainsKey(rule.Id)) return false;
                runners[rule.Id] = r;
            }
            r.Th = new Thread(() => Run(r)) { IsBackground = true, Name = "Automate " + rule.Id };
            r.Th.Start();
            Raise();
            return true;
        }

        public static void Toggle(Rule rule, int delayMs = 0)
        {
            if (IsRunning(rule.Id)) Stop(rule.Id); else Start(rule, rule.Mode == "une", delayMs);
        }

        public static Rule Find(string id)
        {
            foreach (var p in Data.Profiles) foreach (var r in p.Rules) if (r.Id == id) return r;
            return null;
        }

        // ------------------------------------------------------------------ exécution

        static bool Wait(Runner r, double ms)
        {
            if (ms <= 0) return !r.Stop;
            var sw = Stopwatch.StartNew();
            while (!r.Stop)
            {
                double left = ms - sw.Elapsed.TotalMilliseconds;
                if (left <= 0) return true;
                if (left > 2) Thread.Sleep(1); else Thread.SpinWait(200);
            }
            return false;
        }

        static void Run(Runner r)
        {
            var rule = r.R;
            var rnd = new Random();
            var held = new List<int>();
            timeBeginPeriod(1);
            try
            {
                if (!Wait(r, r.Delay + rule.StartMs)) return;
                r.Hwnd = GetForegroundWindow();
                r.At = DateTime.Now;
                var sw = Stopwatch.StartNew();
                Func<bool> late = () => rule.MaxSec > 0 && sw.Elapsed.TotalSeconds >= rule.MaxSec;
                int n = 0;

                if (rule.Kind == "clic")
                {
                    if (rule.Click == "maintenu")
                    {
                        if (rule.Where != "souris" && rule.Points.Count > 0) { var p = Logic.Jittered(rule.Points[0], rule.Jitter, rnd); SetCursorPos(p.X, p.Y); }
                        Key(rule.Button, true); held.Add(rule.Button);
                        while (!r.Stop && !late()) Thread.Sleep(5);
                        return;
                    }
                    int times = rule.Click == "double" ? 2 : rule.Click == "triple" ? 3 : 1;
                    // « tant que je garde le bouton enfoncé » sur le même bouton : mon propre appui est le premier clic
                    var trig = Logic.ParseTrigger(rule.Trigger);
                    if (rule.Mode == "maintien" && trig != null && trig.Vk == rule.Button && r.Delay == 0 && !Wait(r, Logic.NextDelay(rule, rnd))) return;
                    while (!r.Stop)
                    {
                        bool moved = false; POINT saved = new POINT();
                        if (rule.Where != "souris" && rule.Points.Count > 0)
                        {
                            var p = Logic.Jittered(rule.Points[rule.Where == "liste" ? n % rule.Points.Count : 0], rule.Jitter, rnd);
                            GetCursorPos(out saved); SetCursorPos(p.X, p.Y); moved = true;
                        }
                        for (int i = 0; i < times; i++)
                        {
                            Key(rule.Button, true);
                            Wait(r, Logic.NextPress(rule, rnd));
                            Key(rule.Button, false);
                            if (i + 1 < times) Wait(r, 45);
                        }
                        if (moved && rule.Return) SetCursorPos(saved.X, saved.Y);
                        n++;
                        if (rule.Count > 0 && n >= rule.Count || late() || r.Once && rule.Count == 0) return;
                        if (!Wait(r, Logic.NextDelay(rule, rnd))) return;
                    }
                }
                else if (rule.Kind == "touche")
                {
                    if (rule.KeyMode == "maintenir")
                    {
                        foreach (var k in rule.Keys) { Key(k, true); held.Add(k); }
                        while (!r.Stop && !late()) Thread.Sleep(5);
                        return;
                    }
                    while (!r.Stop)
                    {
                        var keys = rule.KeyMode == "suite" ? new List<int> { rule.Keys[n % rule.Keys.Count] } : rule.Keys;
                        foreach (var k in keys) Key(k, true);
                        Wait(r, Logic.NextPress(rule, rnd));
                        foreach (var k in Enumerable.Reverse(keys)) Key(k, false);
                        n++;
                        if (rule.Count > 0 && n >= rule.Count || late() || r.Once && rule.Count == 0) return;
                        if (!Wait(r, Logic.NextDelay(rule, rnd))) return;
                    }
                }
                else if (rule.Kind == "macro")
                {
                    for (int loop = 0; !r.Stop && (rule.Loops == 0 || loop < rule.Loops); loop++)
                    {
                        foreach (var s in rule.Steps)
                        {
                            if (r.Stop || late()) return;
                            Play(r, s, rule.Speed, held);
                        }
                    }
                }
            }
            catch { }
            finally
            {
                // rien ne reste enfoncé
                foreach (var k in Enumerable.Reverse(held)) { try { Key(k, false); } catch { } }
                timeEndPeriod(1);
                lock (gate) { Runner cur; if (runners.TryGetValue(rule.Id, out cur) && cur == r) runners.Remove(rule.Id); }
                Raise();
            }
        }

        static void Play(Runner r, Step s, double speed, List<int> held)
        {
            switch (s.T)
            {
                case "attente": Wait(r, s.Ms / Math.Max(0.1, speed)); break;
                case "touche+": Key(s.Vk, true); held.Add(s.Vk); break;
                case "touche-": Key(s.Vk, false); held.Remove(s.Vk); break;
                case "frappe": Key(s.Vk, true); Wait(r, Math.Max(s.Ms, 10)); Key(s.Vk, false); break;
                case "clic+": if (s.X >= 0) SetCursorPos(s.X, s.Y); Key(s.Vk, true); held.Add(s.Vk); break;
                case "clic-": if (s.X >= 0) SetCursorPos(s.X, s.Y); Key(s.Vk, false); held.Remove(s.Vk); break;
                case "clic": if (s.X >= 0) SetCursorPos(s.X, s.Y); Key(s.Vk, true); Wait(r, Math.Max(s.Ms, 10)); Key(s.Vk, false); break;
                case "bouge": if (s.X >= 0) SetCursorPos(s.X, s.Y); break;
                case "molette": Wheel(s.D); break;
                case "texte":
                    foreach (char c in s.Txt ?? "") { if (r.Stop) return; Unicode(c, true); Unicode(c, false); Thread.Sleep(8); }
                    break;
                case "pixel":
                    uint first = PixelAt(s.X, s.Y);
                    var sw = Stopwatch.StartNew();
                    while (!r.Stop && (s.Ms <= 0 || sw.ElapsedMilliseconds < s.Ms))
                    {
                        if (PixelAt(s.X, s.Y) != first) break;
                        Thread.Sleep(30);
                    }
                    break;
            }
        }

        static uint PixelAt(int x, int y)
        {
            IntPtr dc = GetDC(IntPtr.Zero);
            try { return GetPixel(dc, x, y); } finally { ReleaseDC(IntPtr.Zero, dc); }
        }

        /// <summary>Position de la souris et couleur dessous (pour choisir un point).</summary>
        public static Pt Cursor() { POINT p; GetCursorPos(out p); return new Pt { X = p.X, Y = p.Y }; }

        // ------------------------------------------------------------------ envoi

        const uint Extra = 0x4D594442; // marque de nos envois

        static void SendOne(INPUT i) { SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT))); }

        static void Key(int vk, bool down)
        {
            var i = new INPUT();
            if (Logic.IsMouse(vk))
            {
                i.type = 0;
                i.u.mi.dwExtraInfo = (IntPtr)Extra;
                if (vk == 1) i.u.mi.dwFlags = down ? 0x0002u : 0x0004u;
                else if (vk == 2) i.u.mi.dwFlags = down ? 0x0008u : 0x0010u;
                else if (vk == 4) i.u.mi.dwFlags = down ? 0x0020u : 0x0040u;
                else { i.u.mi.dwFlags = down ? 0x0080u : 0x0100u; i.u.mi.mouseData = vk == 5 ? 1u : 2u; }
                SendOne(i); return;
            }
            i.type = 1;
            i.u.ki.dwExtraInfo = (IntPtr)Extra;
            uint scan = MapVirtualKey((uint)vk, 0);
            bool ext = vk >= 0x21 && vk <= 0x28 || vk == 0x2D || vk == 0x2E || vk == 0xA3 || vk == 0xA5 || vk == 0x6F || vk == 0x5B || vk == 0x5D || vk == 0x2C || vk == 0x90;
            if (scan != 0 && vk != 0x13)
            {
                i.u.ki.wScan = (ushort)scan;
                i.u.ki.dwFlags = 0x0008u | (down ? 0u : 0x0002u) | (ext ? 0x0001u : 0u);
            }
            else
            {
                i.u.ki.wVk = (ushort)vk;
                i.u.ki.dwFlags = (down ? 0u : 0x0002u) | (ext ? 0x0001u : 0u);
            }
            SendOne(i);
        }

        static void Unicode(char c, bool down)
        {
            var i = new INPUT { type = 1 };
            i.u.ki.wScan = c; i.u.ki.dwFlags = 0x0004u | (down ? 0u : 0x0002u); i.u.ki.dwExtraInfo = (IntPtr)Extra;
            SendOne(i);
        }

        static void Wheel(int notches)
        {
            var i = new INPUT { type = 0 };
            i.u.mi.dwFlags = 0x0800; i.u.mi.mouseData = unchecked((uint)(notches * 120)); i.u.mi.dwExtraInfo = (IntPtr)Extra;
            SendOne(i);
        }

        // ------------------------------------------------------------------ enregistrement d'une macro

        static volatile Recording recording;
        static readonly Stopwatch clock = Stopwatch.StartNew();
        public static bool IsRecording { get { return recording != null; } }

        public static void StartRecording(bool moves)
        {
            StopAll();
            recording = new Recording { Moves = moves };
            EnsureHook(true);
        }

        public static List<Step> StopRecording(bool byButton)
        {
            var rec = recording; recording = null;
            if (rec == null) return new List<Step>();
            if (byButton) rec.DropLastClick();
            return rec.Steps;
        }

        // ------------------------------------------------------------------ écoute

        static Thread hookThread; static Dispatcher hookDisp; static IntPtr kbHook, msHook;
        static HookProc kbProc, msProc;
        static readonly HashSet<int> down = new HashSet<int>();
        static readonly HashSet<int> swallowed = new HashSet<int>();
        static readonly object hookGate = new object();
        public static bool Listening { get { return hookThread != null; } }

        static void EnsureHook(bool want)
        {
            lock (hookGate)
            {
                if (want && hookThread == null)
                {
                    var ready = new ManualResetEvent(false);
                    var th = new Thread(() =>
                    {
                        hookDisp = Dispatcher.CurrentDispatcher;
                        kbProc = KbProc; msProc = MsProc;
                        IntPtr mod = GetModuleHandle(null);
                        kbHook = SetWindowsHookEx(13, kbProc, mod, 0);
                        msHook = SetWindowsHookEx(14, msProc, mod, 0);
                        ready.Set();
                        Dispatcher.Run();
                        if (kbHook != IntPtr.Zero) UnhookWindowsHookEx(kbHook);
                        if (msHook != IntPtr.Zero) UnhookWindowsHookEx(msHook);
                        kbHook = msHook = IntPtr.Zero;
                    }) { IsBackground = true, Name = "Automate écoute" };
                    th.SetApartmentState(ApartmentState.STA);
                    hookThread = th;
                    th.Start();
                    ready.WaitOne(3000);
                }
                else if (!want && hookThread != null)
                {
                    try { if (hookDisp != null) hookDisp.BeginInvokeShutdown(DispatcherPriority.Send); } catch { }
                    hookThread = null; hookDisp = null;
                    down.Clear(); swallowed.Clear();
                }
            }
        }

        static IntPtr KbProc(int code, IntPtr w, IntPtr l)
        {
            try
            {
                if (code >= 0)
                {
                    var k = (KBDLL)Marshal.PtrToStructure(l, typeof(KBDLL));
                    if ((k.flags & 0x10) == 0)
                    {
                        int msg = (int)w;
                        bool dn = msg == 0x100 || msg == 0x104;
                        if (OnInput((int)k.vkCode, dn, 0, 0)) return (IntPtr)1;
                    }
                }
            }
            catch { }
            return CallNextHookEx(IntPtr.Zero, code, w, l);
        }

        static IntPtr MsProc(int code, IntPtr w, IntPtr l)
        {
            try
            {
                int msg = (int)w;
                if (code >= 0 && (msg != 0x200 || recording != null))
                {
                    var m = (MSLL)Marshal.PtrToStructure(l, typeof(MSLL));
                    if ((m.flags & 0x1) == 0)
                    {
                        int hi = (short)(m.mouseData >> 16);
                        int vk = 0; bool dn = false;
                        switch (msg)
                        {
                            case 0x201: vk = 1; dn = true; break;
                            case 0x202: vk = 1; break;
                            case 0x204: vk = 2; dn = true; break;
                            case 0x205: vk = 2; break;
                            case 0x207: vk = 4; dn = true; break;
                            case 0x208: vk = 4; break;
                            case 0x20B: vk = hi == 1 ? 5 : 6; dn = true; break;
                            case 0x20C: vk = hi == 1 ? 5 : 6; break;
                            case 0x200: { var rec = recording; if (rec != null) rec.Move(m.pt.X, m.pt.Y, clock.ElapsedMilliseconds); break; }
                            case 0x20A: { var rec = recording; if (rec != null) rec.Wheel(hi / 120, clock.ElapsedMilliseconds); break; }
                        }
                        if (vk != 0 && OnInput(vk, dn, m.pt.X, m.pt.Y)) return (IntPtr)1;
                    }
                }
            }
            catch { }
            return CallNextHookEx(IntPtr.Zero, code, w, l);
        }

        static int ModsDown(int except)
        {
            int m = 0;
            if (except != 0xA2 && except != 0xA3 && (down.Contains(0xA2) || down.Contains(0xA3))) m |= 1;
            if (except != 0xA0 && except != 0xA1 && (down.Contains(0xA0) || down.Contains(0xA1))) m |= 2;
            if (except != 0xA4 && except != 0xA5 && (down.Contains(0xA4) || down.Contains(0xA5))) m |= 4;
            return m;
        }

        /// <summary>Un vrai appui ou relâchement. Rend vrai s'il ne doit pas arriver au programme au premier plan.</summary>
        static bool OnInput(int vk, bool dn, int x, int y)
        {
            bool repeat = dn && down.Contains(vk);
            if (dn) down.Add(vk); else down.Remove(vk);
            int mods = ModsDown(vk);

            // arrêt d'urgence : toujours, et avant tout le reste
            var pk = panic;
            if (pk != null && pk.Vk == vk && (!dn || repeat || Logic.Matches(pk, vk, mods)))
            {
                if (dn && !repeat)
                {
                    StopAll();
                    if (recording != null)
                    {
                        var steps = StopRecording(false);
                        var h = RecordingEnded; if (h != null) h(steps);
                    }
                    swallowed.Add(vk);
                    return true;
                }
                if (swallowed.Contains(vk)) { if (!dn) swallowed.Remove(vk); return true; }
            }

            var rec = recording;
            if (rec != null)
            {
                long t = clock.ElapsedMilliseconds;
                if (Logic.IsMouse(vk)) rec.Button(vk, dn, x, y, t); else if (!repeat) rec.Key(vk, dn, t);
                return false;
            }

            if (repeat) return swallowed.Contains(vk);
            if (!dn && swallowed.Remove(vk)) { Release(vk); return true; }

            bool block = false;
            foreach (var b in active)
            {
                if (b.T == null || b.T.Vk != vk) continue;
                var r = b.R;
                if (r.Kind == "remap")
                {
                    if (dn && !Logic.Matches(b.T, vk, mods)) continue;
                    Key(r.To, dn);
                    if (dn) { swallowed.Add(vk); remapped[vk] = r.To; }
                    block = true;
                    continue;
                }
                if (dn)
                {
                    if (!Logic.Matches(b.T, vk, mods)) continue;
                    if (r.Mode == "bascule") Toggle(r);
                    else Start(r, r.Mode == "une");
                    if (r.Block) { block = true; swallowed.Add(vk); }
                }
                else if (r.Mode == "maintien") Stop(r.Id);
            }
            return block;
        }

        static readonly Dictionary<int, int> remapped = new Dictionary<int, int>();

        /// <summary>Relâchement d'une touche avalée : arrête les règles « tant que j'appuie » et relâche un remplacement.</summary>
        static void Release(int vk)
        {
            int to;
            if (remapped.TryGetValue(vk, out to)) { remapped.Remove(vk); Key(to, false); }
            foreach (var b in active)
                if (b.T != null && b.T.Vk == vk && b.R.Kind != "remap" && b.R.Mode == "maintien") Stop(b.R.Id);
        }

        // ------------------------------------------------------------------ Windows

        delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct KBDLL { public uint vkCode, scanCode, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct MSLL { public POINT pt; public uint mouseData, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Explicit)] struct UNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public UNION u; }

        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc, int x, int y);
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
    }
}
