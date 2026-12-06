using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace MyDashboard
{
    /// <summary>
    /// Raccourcis clavier globaux (marchent même quand MyDashboard est en fond ou en jeu), choisis librement.
    /// Une combinaison s'écrit « Ctrl+Alt+F10 » : modificateurs Ctrl, Alt, Shift, Win puis le nom WPF de la touche.
    /// "" = aucun raccourci.
    /// </summary>
    public static class Hotkeys
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);

        const uint ModAlt = 1, ModCtrl = 2, ModShift = 4, ModWin = 8, ModNoRepeat = 0x4000;

        class Reg { public string Combo, Label; public Action Run; }
        static readonly Dictionary<int, Reg> regs = new Dictionary<int, Reg>();
        static readonly Dictionary<int, string> problems = new Dictionary<int, string>();
        static readonly HashSet<int> active = new HashSet<int>();
        static IntPtr hwnd;
        static bool hooked, paused;

        // ------------------------------------------------------------------ écriture, lecture, noms

        static readonly Dictionary<string, string> Legacy = new Dictionary<string, string>
        {
            { "ctrlprint", "Ctrl+Snapshot" }, { "ctrlaltc", "Ctrl+Alt+C" }, { "altf10", "Alt+F10" }, { "ctrlaltf10", "Ctrl+Alt+F10" },
            { "altf9", "Alt+F9" }, { "ctrlaltf9", "Ctrl+Alt+F9" }, { "ctrlaltp", "Ctrl+Alt+P" }, { "off", "" },
        };

        /// <summary>Forme propre d'une combinaison (accepte les anciens réglages « ctrlprint », « altf10 »…). "" si aucune ou illisible.</summary>
        public static string Normalize(string combo)
        {
            if (string.IsNullOrWhiteSpace(combo)) return "";
            string l;
            if (Legacy.TryGetValue(combo.Trim().ToLowerInvariant(), out l)) return l;
            var low = combo.Trim().ToLowerInvariant();
            if (low == "mouse4" || low == "mouse5") return low == "mouse4" ? "Mouse4" : "Mouse5";   // boutons latéraux de la souris (appuyer pour parler)
            ModifierKeys m; Key k;
            return TryParse(combo, out m, out k) ? Make(m, k) : "";
        }

        public static bool TryParse(string combo, out ModifierKeys mods, out Key key)
        {
            mods = ModifierKeys.None; key = Key.None;
            if (string.IsNullOrWhiteSpace(combo)) return false;
            var parts = combo.Split('+').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            if (parts.Count == 0) return false;
            for (int i = 0; i < parts.Count - 1; i++)
            {
                switch (parts[i].ToLowerInvariant())
                {
                    case "ctrl": case "control": mods |= ModifierKeys.Control; break;
                    case "alt": mods |= ModifierKeys.Alt; break;
                    case "shift": case "maj": mods |= ModifierKeys.Shift; break;
                    case "win": case "windows": mods |= ModifierKeys.Windows; break;
                    default: return false;
                }
            }
            if (!Enum.TryParse(parts[parts.Count - 1], true, out key) || key == Key.None || IsModifier(key)) return false;
            return true;
        }

        public static string Make(ModifierKeys m, Key k)
        {
            var sb = new StringBuilder();
            if ((m & ModifierKeys.Control) != 0) sb.Append("Ctrl+");
            if ((m & ModifierKeys.Alt) != 0) sb.Append("Alt+");
            if ((m & ModifierKeys.Shift) != 0) sb.Append("Shift+");
            if ((m & ModifierKeys.Windows) != 0) sb.Append("Win+");
            sb.Append(k.ToString());
            return sb.ToString();
        }

        public static bool IsModifier(Key k)
        {
            return k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftAlt || k == Key.RightAlt || k == Key.LeftShift || k == Key.RightShift
                || k == Key.LWin || k == Key.RWin || k == Key.System;
        }

        /// <summary>Nom affiché : « Ctrl + Alt + F10 », « Ctrl + Impr. écran »… ; « Aucun » si vide.</summary>
        public static string Display(string combo)
        {
            var n = Normalize(combo);
            if (n == "Mouse4") return "Souris : bouton latéral arrière";
            if (n == "Mouse5") return "Souris : bouton latéral avant";
            ModifierKeys m; Key k;
            if (!TryParse(Normalize(combo), out m, out k)) return "Aucun";
            var parts = new List<string>();
            if ((m & ModifierKeys.Control) != 0) parts.Add("Ctrl");
            if ((m & ModifierKeys.Alt) != 0) parts.Add("Alt");
            if ((m & ModifierKeys.Shift) != 0) parts.Add("Maj");
            if ((m & ModifierKeys.Windows) != 0) parts.Add("Win");
            parts.Add(KeyName(k));
            return string.Join(" + ", parts);
        }

        public static string KeyName(Key k)
        {
            if (k >= Key.A && k <= Key.Z) return k.ToString();
            if (k >= Key.F1 && k <= Key.F24) return k.ToString();
            if (k >= Key.D0 && k <= Key.D9) return ((int)(k - Key.D0)).ToString();
            if (k >= Key.NumPad0 && k <= Key.NumPad9) return "Pavé " + (int)(k - Key.NumPad0);
            switch (k)
            {
                case Key.Snapshot: return "Impr. écran";
                case Key.Space: return "Espace";
                case Key.Return: return "Entrée";
                case Key.Back: return "Retour arrière";
                case Key.Delete: return "Suppr";
                case Key.Insert: return "Inser";
                case Key.Home: return "Début";
                case Key.End: return "Fin";
                case Key.PageUp: return "Page préc.";
                case Key.Next: return "Page suiv.";
                case Key.Pause: return "Pause";
                case Key.Scroll: return "Arrêt défil.";
                case Key.Tab: return "Tab";
                case Key.Escape: return "Échap";
                case Key.Left: return "←";
                case Key.Right: return "→";
                case Key.Up: return "↑";
                case Key.Down: return "↓";
                case Key.Multiply: return "Pavé *";
                case Key.Add: return "Pavé +";
                case Key.Subtract: return "Pavé -";
                case Key.Divide: return "Pavé /";
                case Key.Decimal: return "Pavé .";
                case Key.MediaPlayPause: return "Lecture/Pause";
                case Key.MediaNextTrack: return "Piste suivante";
                case Key.MediaPreviousTrack: return "Piste précédente";
                case Key.VolumeMute: return "Muet";
            }
            try
            {
                uint ch = MapVirtualKey((uint)KeyInterop.VirtualKeyFromKey(k), 2) & 0x7FFFFFFF;   // le caractère de la touche (², ), =, ù… selon le clavier)
                if (ch > 32) return char.ToUpper((char)ch).ToString();
            }
            catch { }
            return k.ToString();
        }

        /// <summary>Une touche seule (sans Ctrl, Alt ni Win) gênerait la frappe : seules F1-F24, Impr. écran, Pause et Arrêt défil. sont permises seules.</summary>
        public static string Check(ModifierKeys m, Key k)
        {
            if ((m & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) != 0) return null;
            if ((k >= Key.F1 && k <= Key.F24) || k == Key.Snapshot || k == Key.Pause || k == Key.Scroll
                || k == Key.MediaPlayPause || k == Key.MediaNextTrack || k == Key.MediaPreviousTrack) return null;
            return "Ajoute Ctrl, Alt ou Win : " + (m == ModifierKeys.Shift ? "Maj + " : "") + KeyName(k) + " seul gênerait quand tu écris.";
        }

        // ------------------------------------------------------------------ réglages sans module (note rapide, Surveille Rust…)

        static string StoreFile { get { return Path.Combine(AppInfo.Dir, "raccourcis.json"); } }
        static Dictionary<string, string> store;

        public static string Stored(string name, string def)
        {
            if (store == null) store = Json.Load<Dictionary<string, string>>(StoreFile) ?? new Dictionary<string, string>();
            string v;
            return store.TryGetValue(name, out v) ? Normalize(v) : def;
        }

        public static void Store(string name, string combo)
        {
            Stored(name, "");
            store[name] = Normalize(combo);
            Json.Save(StoreFile, store);
        }

        // ------------------------------------------------------------------ enregistrement auprès de Windows

        /// <summary>(Ré)enregistre un raccourci. Renvoie null si tout va bien, sinon ce qui coince.</summary>
        public static string Set(int id, string label, string combo, Action run)
        {
            var shell = Shell.Current;
            if (shell == null || shell.Still) return null;
            Unregister(id);
            combo = Normalize(combo);
            regs[id] = new Reg { Combo = combo, Label = label, Run = run };
            if (!paused) Register(id);
            string p;
            return problems.TryGetValue(id, out p) ? p : null;
        }

        public static void Remove(int id)
        {
            Unregister(id);
            regs.Remove(id);
            problems.Remove(id);
        }

        public static string Problem(int id) { string p; return problems.TryGetValue(id, out p) ? p : null; }

        /// <summary>Pendant qu'on choisit une touche : plus aucun raccourci actif, pour que la combinaison arrive jusqu'à la case.</summary>
        public static void Pause()
        {
            if (paused) return;
            paused = true;
            foreach (var id in active.ToList()) Unregister(id, false);
        }

        public static void Resume()
        {
            if (!paused) return;
            paused = false;
            foreach (var id in regs.Keys.ToList()) Register(id);
        }

        static void Unregister(int id, bool forget = true)
        {
            if (active.Remove(id) && hwnd != IntPtr.Zero) UnregisterHotKey(hwnd, id);
            if (forget) problems.Remove(id);
        }

        static void Register(int id)
        {
            Reg r;
            if (!regs.TryGetValue(id, out r)) return;
            problems.Remove(id);
            ModifierKeys m; Key k;
            if (!TryParse(r.Combo, out m, out k)) return;
            var twin = regs.FirstOrDefault(x => x.Key != id && x.Value.Combo == r.Combo && active.Contains(x.Key));
            if (twin.Value != null) { problems[id] = Display(r.Combo) + " sert déjà dans MyDashboard (« " + twin.Value.Label + " ») : choisis-en un autre."; return; }
            if (hwnd == IntPtr.Zero)
            {
                try { hwnd = new WindowInteropHelper(Shell.Current).EnsureHandle(); } catch { return; }
            }
            if (!hooked) { HwndSource.FromHwnd(hwnd).AddHook(Hook); hooked = true; }
            uint mods = ModNoRepeat;
            if ((m & ModifierKeys.Alt) != 0) mods |= ModAlt;
            if ((m & ModifierKeys.Control) != 0) mods |= ModCtrl;
            if ((m & ModifierKeys.Shift) != 0) mods |= ModShift;
            if ((m & ModifierKeys.Windows) != 0) mods |= ModWin;
            uint vk = (uint)KeyInterop.VirtualKeyFromKey(k);
            if (RegisterHotKey(hwnd, id, mods, vk)) active.Add(id);
            else problems[id] = Display(r.Combo) + " est déjà pris par un autre logiciel (souvent l'appli NVIDIA, Discord, la Xbox Game Bar ou Windows lui-même) : choisis-en un autre.";
        }

        static IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg != 0x0312) return IntPtr.Zero;
            Reg r;
            if (regs.TryGetValue(w.ToInt32(), out r) && active.Contains(w.ToInt32()))
            {
                handled = true;
                try { r.Run(); } catch { }
            }
            return IntPtr.Zero;
        }
    }

    /// <summary>
    /// Case de choix d'un raccourci : clic, puis on appuie sur la combinaison voulue.
    /// Échap annule, Retour arrière ou Suppr retire le raccourci. La croix retire, « Par défaut » remet celui d'origine.
    /// </summary>
    public class HotkeyBox : StackPanel
    {
        readonly Button main;
        readonly TextBlock label, note;
        readonly Button clear, reset;
        readonly string def;
        readonly int id;
        readonly Action<string> changed;
        string combo;
        bool listening;
        /// <summary>Une case attend des touches : les raccourcis internes (Ctrl+1…) se taisent.</summary>
        public static bool AnyListening;
        /// <summary>Touche seule et boutons latéraux de souris permis (micro « appuyer pour parler »).</summary>
        public bool AllowSingle;

        public HotkeyBox(string combo, string def, int hotId, Action<string> changed, bool enabled = true, bool compact = false)
        {
            this.combo = Hotkeys.Normalize(combo); this.def = Hotkeys.Normalize(def); id = hotId; this.changed = changed;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var inner = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Ui.Icon("", compact ? 12 : 13); ic.Margin = new Thickness(0, 1, 8, 0); ic.VerticalAlignment = VerticalAlignment.Center;
            inner.Children.Add(ic);
            label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold };
            inner.Children.Add(label);
            main = Ui.Button("Ghost", inner, Start);
            main.ToolTip = "Clique, puis appuie sur la combinaison de touches voulue";
            main.MinWidth = compact ? 0 : 150;
            if (compact) { main.Padding = new Thickness(10, 4, 10, 5); main.FontSize = 12; }
            main.IsEnabled = enabled;
            main.Focusable = true;
            main.PreviewKeyDown += (s, e) => OnKey(e, false);
            main.PreviewKeyUp += (s, e) => OnKey(e, true);
            main.PreviewMouseDown += (s, e) =>
            {
                if (!listening || !AllowSingle) return;
                if (e.ChangedButton == MouseButton.XButton1) { e.Handled = true; Stop("Mouse4", true); }
                else if (e.ChangedButton == MouseButton.XButton2) { e.Handled = true; Stop("Mouse5", true); }
            };
            main.LostKeyboardFocus += (s, e) => { if (listening) Stop(null, false); };
            row.Children.Add(main);
            clear = Ui.Button("IconBtn", Ui.Icon("", 11), () => Finish(""));
            clear.ToolTip = "Aucun raccourci"; clear.Margin = new Thickness(6, 0, 0, 0); clear.IsEnabled = enabled; clear.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(clear);
            reset = Ui.Button("Link", "Par défaut", () => Finish(this.def));
            reset.Margin = new Thickness(8, 0, 0, 0); reset.IsEnabled = enabled; reset.VerticalAlignment = VerticalAlignment.Center;
            if (compact) reset.FontSize = 11.5;
            reset.ToolTip = "Remettre " + Hotkeys.Display(this.def);
            row.Children.Add(reset);
            Children.Add(row);
            note = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0), Foreground = new SolidColorBrush(Color.FromRgb(0xFC, 0xD3, 0x4D)), MaxWidth = 460, HorizontalAlignment = HorizontalAlignment.Left };
            Children.Add(note);
            Refresh(null);
        }

        void Refresh(string message)
        {
            label.Text = listening ? "Appuie sur les touches…" : Hotkeys.Display(combo);
            label.Opacity = !listening && combo.Length == 0 ? 0.6 : 1;
            clear.Visibility = combo.Length > 0 && !listening ? Visibility.Visible : Visibility.Collapsed;
            reset.Visibility = combo != def && !listening ? Visibility.Visible : Visibility.Collapsed;
            var msg = message ?? (listening ? "Échap pour annuler, Retour arrière pour n'en mettre aucun." : Hotkeys.Problem(id));
            note.Text = msg ?? "";
            note.Foreground = listening && message == null ? (Brush)Application.Current.FindResource("FaintText") : new SolidColorBrush(Color.FromRgb(0xFC, 0xD3, 0x4D));
            note.Visibility = string.IsNullOrEmpty(msg) ? Visibility.Collapsed : Visibility.Visible;
        }

        void Start()
        {
            if (listening) { Stop(null, false); return; }
            listening = true; AnyListening = true;
            Hotkeys.Pause();
            main.Focus(); Keyboard.Focus(main);
            Refresh(null);
        }

        void OnKey(KeyEventArgs e, bool up)
        {
            if (!listening) return;
            e.Handled = true;
            var k = e.Key == Key.System ? e.SystemKey : e.Key;
            if (k == Key.ImeProcessed || k == Key.DeadCharProcessed) k = e.DeadCharProcessedKey != Key.None ? e.DeadCharProcessedKey : e.ImeProcessedKey;
            var m = Keyboard.Modifiers;
            if (Hotkeys.IsModifier(k) || k == Key.None)
            {
                if (!up) label.Text = (m == ModifierKeys.None ? "Appuie sur les touches…" : Hotkeys.Display(Hotkeys.Make(m, Key.F1)).Replace("F1", "…"));
                return;
            }
            if (up && k != Key.Snapshot) return;      // Impr. écran n'arrive qu'au relâchement
            if (m == ModifierKeys.None && k == Key.Escape) { Stop(null, false); return; }
            if (m == ModifierKeys.None && (k == Key.Back || k == Key.Delete)) { Stop("", true); return; }
            var bad = AllowSingle ? null : Hotkeys.Check(m, k);
            if (bad != null) { Refresh(bad); return; }
            Stop(Hotkeys.Make(m, k), true);
        }

        void Stop(string value, bool apply)
        {
            listening = false; AnyListening = false;
            Hotkeys.Resume();
            if (apply) Finish(value); else Refresh(null);
        }

        void Finish(string value)
        {
            listening = false; AnyListening = false;
            Hotkeys.Resume();
            combo = Hotkeys.Normalize(value);
            if (changed != null) changed(combo);
            Refresh(null);
        }
    }
}
