using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MyDashboard.CoffreApp
{
    /// <summary>
    /// Saisie automatique dans les applis Windows (Steam, Battle.net, Epic, Riot…), comme dans CoffreFort.
    /// Ctrl+Alt+L : MyDashboard note la fenêtre au premier plan, puis tape l'identifiant, Tab et le mot de passe dans CETTE fenêtre
    /// uniquement. La frappe s'arrête net si une autre fenêtre passe au premier plan entre-temps.
    /// </summary>
    public static class AutoType
    {
        public const int HotId = 0xC0F1;
        public const string DefaultKey = "Ctrl+Alt+L";
        public static string Combo { get { return Hotkeys.Stored("coffre_autotype", DefaultKey); } }
        public static string KeyName { get { var c = Combo; return c.Length == 0 ? "(aucun raccourci)" : Hotkeys.Display(c); } }
        public static string Problem;

        public static void Apply() { Problem = Hotkeys.Set(HotId, "Coffre-fort : remplir l'appli au premier plan", Combo, OnHotkey); }
        public static void SetKey(string combo) { Hotkeys.Store("coffre_autotype", combo); Apply(); }

        public class Target { public IntPtr Hwnd; public string Title = "", Exe = ""; public int Pid; }

        // ------------------------------------------------------------------ Windows

        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] struct UNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public UNION u; }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

        const uint KeyUp = 0x0002, Unicode = 0x0004;
        const ushort VkTab = 0x09, VkControl = 0x11, VkA = 0x41;
        public const string TAB = "\t", SELECT_ALL = "\u0001";
        static readonly int[] Modifiers = { 0x10, 0x11, 0x12, 0x5B, 0x5C };
        public static readonly string[] Browsers = { "chrome.exe", "brave.exe", "opera.exe", "msedge.exe", "firefox.exe", "vivaldi.exe" };

        public static Target Info(IntPtr hwnd)
        {
            var sb = new StringBuilder(512);
            GetWindowText(hwnd, sb, 512);
            uint pid; GetWindowThreadProcessId(hwnd, out pid);
            var path = Bridge.ProcessPath(pid);
            return new Target { Hwnd = hwnd, Title = sb.ToString(), Pid = (int)pid, Exe = path == null ? "" : Path.GetFileName(path).ToLowerInvariant() };
        }

        static INPUT Key(ushort vk, ushort scan, uint flags) { return new INPUT { type = 1, u = new UNION { ki = new KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = flags } } }; }
        static bool Send(params INPUT[] k) { return SendInput((uint)k.Length, k, Marshal.SizeOf(typeof(INPUT))) == k.Length; }

        static bool WaitModifiersReleased(double seconds)
        {
            var end = DateTime.Now.AddSeconds(seconds);
            while (DateTime.Now < end) { if (!Modifiers.Any(vk => (GetAsyncKeyState(vk) & 0x8000) != 0)) return true; Thread.Sleep(20); }
            return false;
        }

        static bool Focus(IntPtr hwnd)
        {
            if (GetForegroundWindow() == hwnd) return true;
            if (IsIconic(hwnd)) ShowWindow(hwnd, 9);
            SetForegroundWindow(hwnd);
            var end = DateTime.Now.AddSeconds(1);
            while (DateTime.Now < end) { if (GetForegroundWindow() == hwnd) { Thread.Sleep(150); return true; } Thread.Sleep(20); }
            return false;
        }

        /// <summary>Tape les étapes (texte, TAB ou SELECT_ALL) dans la fenêtre. "ok", "no_window", "modifiers", "focus_lost" ou "blocked".</summary>
        public static string TypeInto(IntPtr hwnd, IList<string> steps)
        {
            if (!IsWindow(hwnd)) return "no_window";
            if (!WaitModifiersReleased(3)) return "modifiers";
            if (!Focus(hwnd)) return "focus_lost";
            Thread.Sleep(250);   // juste après Ctrl+Alt ou un changement de fenêtre, certaines applis (Steam…) avalent la première touche
            foreach (var step in steps)
            {
                var batches = new List<INPUT[]>();
                if (step == TAB) batches.Add(new[] { Key(VkTab, 0, 0), Key(VkTab, 0, KeyUp) });
                else if (step == SELECT_ALL) batches.Add(new[] { Key(VkControl, 0, 0), Key(VkA, 0, 0), Key(VkA, 0, KeyUp), Key(VkControl, 0, KeyUp) });
                else foreach (var ch in step) batches.Add(new[] { Key(0, ch, Unicode), Key(0, ch, Unicode | KeyUp) });
                foreach (var b in batches)
                {
                    if (GetForegroundWindow() != hwnd) return "focus_lost";   // on n'écrit jamais ailleurs
                    if (!Send(b)) return "blocked";                            // appli lancée en administrateur
                    Thread.Sleep(12);
                }
                if (step == TAB || step == SELECT_ALL) Thread.Sleep(120);
            }
            return "ok";
        }

        // ------------------------------------------------------------------ demande

        static Target pending;
        static DateTime pendingAt;
        static bool typing;

        public static List<string> Apps(Entry e) { return e.Apps.Select(a => a.ToLowerInvariant()).ToList(); }

        static void OnHotkey()
        {
            var h = GetForegroundWindow();
            if (h == IntPtr.Zero) return;
            Request(Info(h));
        }

        public static void Forget() { pending = null; if (Picker.Current != null) Picker.Current.Close(); }

        public static void Request(Target t)
        {
            var v = CoffreCore.Vault;
            if (v == null || typing) return;
            if (t.Pid == Process.GetCurrentProcess().Id) { CoffreCore.Toast("Clique d'abord dans le champ identifiant de l'appli, puis " + KeyName + " dans l'appli"); return; }
            if (t.Exe.Length == 0) return;
            if (!v.Unlocked)
            {
                pending = t; pendingAt = DateTime.Now;
                CoffreCore.Show();
                CoffreCore.Toast("Ouvre le coffre : " + (t.Title.Length > 0 ? "« " + t.Title + " »" : t.Exe) + " sera rempli juste après");
                return;
            }
            try { v.Sync(); } catch { }
            var matches = v.Entries.Where(e => Apps(e).Contains(t.Exe)).ToList();
            if (matches.Count == 1) { Type(t, matches[0], false, false); return; }
            Picker.Open(t, matches);
        }

        /// <summary>Après l'ouverture du coffre : reprend un Ctrl+Alt+L fait pendant qu'il était verrouillé (90 s au plus).</summary>
        public static void ResumePending()
        {
            var t = pending; pending = null;
            if (t != null && (DateTime.Now - pendingAt).TotalSeconds < 90 && IsWindow(t.Hwnd)) Request(t);
        }

        /// <summary>Comptes pas encore associés qui ressemblent à l'appli (nom du programme ou titre de la fenêtre).</summary>
        public static List<Entry> Guesses(Target t)
        {
            var stem = Path.GetFileNameWithoutExtension(t.Exe).Replace("webhelper", "").Replace("launcher", "").Trim();
            var words = Regex.Split((stem + " " + t.Title).ToLowerInvariant(), "[^a-z0-9]+").Where(w => w.Length >= 3).Distinct().ToList();
            if (words.Count == 0) return new List<Entry>();
            return CoffreCore.Vault.Entries.Where(e => { var hay = (e.Site + " " + e.Url).ToLowerInvariant(); return words.Any(hay.Contains); }).OrderBy(e => e.Site, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public static void Type(Target t, Entry e, bool passwordOnly, bool remember)
        {
            var login = e.Login;
            var steps = login.Length > 0 && !passwordOnly ? new List<string> { SELECT_ALL, login, TAB, SELECT_ALL, e.Password } : new List<string> { SELECT_ALL, e.Password };
            typing = true;
            var id = e.Id; var site = e.Site;
            Task.Run(() => TypeInto(t.Hwnd, steps)).ContinueWith(r => CoffreCore.Ui.BeginInvoke(new Action(() =>
            {
                typing = false;
                var res = r.IsFaulted ? "blocked" : r.Result;
                var msg = res == "ok" ? "« " + site + " » rempli dans " + t.Exe
                    : res == "focus_lost" ? "Saisie interrompue : une autre fenêtre est passée au premier plan"
                    : res == "blocked" ? "Windows bloque la saisie dans " + t.Exe + " : elle est sans doute lancée en administrateur. Relance MyDashboard en administrateur (Coffre-fort › Réglages)"
                    : res == "modifiers" ? "Saisie annulée : relâche Ctrl et Alt puis recommence"
                    : "La fenêtre de l'appli a été fermée";
                if (res != "ok" && Shell.Current != null) Shell.Current.Notify("Coffre-fort", msg, "coffre"); else CoffreCore.Toast(msg);
                if (res == "ok" && remember) Link(id, t.Exe, true);
            })));
        }

        /// <summary>Associe (ou dissocie) un compte à un programme : il sera proposé directement la prochaine fois.</summary>
        public static void Link(string entryId, string exe, bool linked)
        {
            var v = CoffreCore.Vault;
            if (v == null || !v.Unlocked) return;
            var e = v.Entries.FirstOrDefault(x => x.Id == entryId);
            if (e == null) return;
            var apps = e.Apps.Where(a => !string.Equals(a, exe, StringComparison.OrdinalIgnoreCase)).ToList();
            if (linked) apps.Add(exe);
            try { v.Update(e, x => x.Apps = apps); CoffreCore.RaiseChanged(); } catch (Exception ex) { CoffreCore.Toast(ex.Message); }
        }
    }

    /// <summary>Petite fenêtre « Remplir dans… » : choisir le compte quand l'appli n'en a pas (ou en a plusieurs).</summary>
    public class Picker : Window
    {
        public static Picker Current;
        readonly AutoType.Target target;
        readonly List<Entry> matches;
        readonly List<Entry> guesses;
        readonly TextBox search;
        readonly StackPanel list = new StackPanel();
        readonly TextBlock hint, notes;
        readonly CheckBox remember;
        bool showAll;
        List<Entry> shown = new List<Entry>();
        int sel;

        public static void Open(AutoType.Target t, List<Entry> matches)
        {
            if (Current != null) Current.Close();
            Current = new Picker(t, matches);
            Current.Show();
            Current.Activate();
        }

        Picker(AutoType.Target t, List<Entry> m)
        {
            target = t; matches = m;
            guesses = m.Count == 0 ? AutoType.Guesses(t) : new List<Entry>();
            Title = "Coffre-fort — remplir une appli";
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; Topmost = true; ShowInTaskbar = false;
            AllowsTransparency = true; Background = Brushes.Transparent;
            Width = 480; SizeToContent = SizeToContent.Height;
            System.Windows.Documents.TextElement.SetFontFamily(this, (FontFamily)Application.Current.FindResource("Ui"));
            var sp = new StackPanel();
            var head = new DockPanel();
            var close = Ui.Button("IconBtn", Ui.Icon("", 13), Close); DockPanel.SetDock(close, Dock.Right); head.Children.Add(close);
            head.Children.Add(Ui.Text("Remplir dans « " + (t.Title.Length > 0 ? t.Title : t.Exe) + " »", 15, FontWeights.SemiBold, "Text", new Thickness(0, 3, 0, 0)));
            sp.Children.Add(head);
            sp.Children.Add(Ui.Text("Programme : " + t.Exe, 12, FontWeights.Normal, "FaintText", new Thickness(0, 0, 0, 10)));
            search = new TextBox { Tag = "Chercher un compte…", Margin = new Thickness(0, 0, 0, 8) };
            search.SetResourceReference(StyleProperty, "Field");
            search.TextChanged += (s, e) => { sel = 0; Fill(); };
            search.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Down) { Move(1); e.Handled = true; }
                else if (e.Key == Key.Up) { Move(-1); e.Handled = true; }
            };
            sp.Children.Add(search);
            sp.Children.Add(new ScrollViewer { Content = list, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            hint = Ui.Text("", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 6, 0, 0));
            sp.Children.Add(hint);
            notes = Ui.Text("", 12, FontWeights.Normal, "SubText", new Thickness(0, 6, 0, 0));
            sp.Children.Add(notes);
            var all = Ui.Toggle("Afficher tous mes comptes", false, v => { showAll = v; sel = 0; Fill(); }); all.Margin = new Thickness(0, 8, 0, 4);
            sp.Children.Add(all);
            remember = Ui.Toggle("Associer ce compte à " + t.Exe + " (proposé directement la prochaine fois)", m.Count == 0, v => { }); remember.Margin = new Thickness(0, 0, 0, 4);
            sp.Children.Add(remember);
            sp.Children.Add(Ui.Text("Clique d'abord dans le champ identifiant de l'appli. Entrée = remplir.", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 4, 0, 10)));
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            var go = Ui.Button("Primary", Ui.IconLabel("", "Remplir"), () => Go(false)); go.Margin = new Thickness(0, 0, 8, 0);
            var pw = Ui.Button("Ghost", "Mot de passe seul", () => Go(true)); pw.Margin = new Thickness(0, 0, 8, 0);
            btns.Children.Add(go); btns.Children.Add(pw);
            sp.Children.Add(btns);
            var card = new Border { Child = sp, Padding = new Thickness(20, 16, 20, 18), CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x1E, 0x2C)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), BorderThickness = new Thickness(1) };
            Content = card;
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { Close(); e.Handled = true; }
                else if (e.Key == Key.Enter) { Go(false); e.Handled = true; }
            };
            Loaded += (s, e) =>
            {
                var p = System.Windows.Forms.Control.MousePosition;
                var src = PresentationSource.FromVisual(this);
                double k = src != null ? src.CompositionTarget.TransformFromDevice.M11 : 1;
                var wa = SystemParameters.WorkArea;
                Left = Math.Max(wa.Left, Math.Min(p.X * k - Width / 2, wa.Right - Width));
                Top = Math.Max(wa.Top, Math.Min(p.Y * k - 40, wa.Bottom - ActualHeight));
                search.Focus();
            };
            Closed += (s, e) => { if (Current == this) Current = null; };
            Fill();
        }

        void Fill()
        {
            var v = CoffreCore.Vault;
            if (v == null || !v.Unlocked) { Close(); return; }
            var q = search.Text.Trim();
            if (q.Length > 0) { shown = v.Search(q); hint.Text = "Résultats dans tous tes comptes."; }
            else if (showAll) { shown = v.Search(""); hint.Text = "Tous tes comptes."; }
            else if (matches.Count > 0) { shown = matches.OrderBy(e => e.Site, StringComparer.CurrentCultureIgnoreCase).ToList(); hint.Text = "★ Comptes associés à " + target.Exe + ". Tape pour chercher un autre compte."; }
            else if (guesses.Count > 0) { shown = guesses; hint.Text = "Comptes qui semblent correspondre. Tape pour chercher un autre compte."; }
            else { shown = v.Search(""); hint.Text = "Aucun compte associé à cette appli : choisis-le une fois, il sera retenu."; }
            if (sel >= shown.Count) sel = Math.Max(0, shown.Count - 1);
            list.Children.Clear();
            for (int i = 0; i < shown.Count && i < 200; i++)
            {
                var e = shown[i]; int idx = i;
                var row = new DockPanel();
                if (AutoType.Apps(e).Contains(target.Exe))
                {
                    var un = Ui.Button("Link", "Retirer de cette appli", () => { AutoType.Link(e.Id, target.Exe, false); matches.RemoveAll(x => x.Id == e.Id); Fill(); });
                    un.FontSize = 11; DockPanel.SetDock(un, Dock.Right); row.Children.Add(un);
                }
                var t = new StackPanel { Orientation = Orientation.Horizontal };
                t.Children.Add(Ui.Text((AutoType.Apps(e).Contains(target.Exe) ? "★ " : "") + e.Site, 13, FontWeights.SemiBold, "Text", new Thickness(0)));
                if (e.Login.Length > 0) t.Children.Add(Ui.Text("  " + e.Login, 12.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)));
                row.Children.Add(t);
                var b = new Border { Child = row, Padding = new Thickness(10, 6, 10, 6), CornerRadius = new CornerRadius(8), Cursor = Cursors.Hand,
                    Background = new SolidColorBrush(i == sel ? Color.FromArgb(0x28, 0xF5, 0x9E, 0x0B) : Colors.Transparent) };
                b.MouseLeftButtonUp += (s, ev) => { sel = idx; Fill(); };
                b.MouseLeftButtonDown += (s, ev) => { if (ev.ClickCount == 2) { sel = idx; Go(false); } };
                list.Children.Add(b);
            }
            if (shown.Count == 0) list.Children.Add(Ui.Text("Aucun compte.", 12.5, FontWeights.Normal, "FaintText", new Thickness(4)));
            var cur = Selected();
            notes.Text = cur != null && cur.Notes.Length > 0 ? "\U0001F4DD " + cur.Notes : "";
            notes.Visibility = notes.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (cur != null) remember.IsChecked = !AutoType.Apps(cur).Contains(target.Exe) && matches.Count == 0;
        }

        Entry Selected() { return sel >= 0 && sel < shown.Count ? shown[sel] : null; }

        void Move(int d) { if (shown.Count == 0) return; sel = Math.Max(0, Math.Min(shown.Count - 1, sel + d)); Fill(); }

        void Go(bool passwordOnly)
        {
            var e = Selected();
            if (e == null) return;
            bool rem = remember.IsChecked == true;
            Close();
            AutoType.Type(target, e, passwordOnly, rem);
        }
    }
}
