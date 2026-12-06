using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Input;

namespace MyDashboard.CaptureApp
{
    /// <summary>Petits outils du son : trouver Discord, savoir si la touche « appuyer pour parler » est enfoncée.</summary>
    public static class AudioPlan
    {
        static readonly string[] DiscordNames = { "Discord", "DiscordPTB", "DiscordCanary" };

        [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr h, int cls, ref PBI info, int size, out int ret);
        [StructLayout(LayoutKind.Sequential)] struct PBI { public IntPtr R1, Peb, R2a, R2b, UniqueId, ParentId; }
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

        static int Parent(int pid)
        {
            var h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return 0;
            try { var p = new PBI(); int r; return NtQueryInformationProcess(h, 0, ref p, Marshal.SizeOf(p), out r) == 0 ? p.ParentId.ToInt32() : 0; }
            finally { CloseHandle(h); }
        }

        /// <summary>Le processus principal de Discord (celui dont les autres descendent), 0 s'il n'est pas lancé.</summary>
        public static int DiscordRoot()
        {
            try
            {
                var all = DiscordNames.SelectMany(n => Process.GetProcessesByName(n)).ToList();
                if (all.Count == 0) return 0;
                var ids = all.Select(p => p.Id).ToList();
                var root = all.FirstOrDefault(p => !ids.Contains(Parent(p.Id)));
                int id = (root ?? all[0]).Id;
                foreach (var p in all) p.Dispose();
                return id;
            }
            catch { return 0; }
        }

        public static bool DiscordRunning { get { return DiscordNames.Any(n => Process.GetProcessesByName(n).Length > 0); } }

        static bool Down(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }

        /// <summary>La touche (ou combinaison, ou bouton de souris latéral) est-elle tenue en ce moment ?</summary>
        public static bool Held(string combo)
        {
            combo = Hotkeys.Normalize(combo);
            if (combo == "Mouse4") return Down(0x05);
            if (combo == "Mouse5") return Down(0x06);
            ModifierKeys m; Key k;
            if (!Hotkeys.TryParse(combo, out m, out k)) return false;
            if (!Down(KeyInterop.VirtualKeyFromKey(k))) return false;
            if ((m & ModifierKeys.Control) != 0 && !Down(0x11)) return false;
            if ((m & ModifierKeys.Alt) != 0 && !Down(0x12)) return false;
            if ((m & ModifierKeys.Shift) != 0 && !Down(0x10)) return false;
            if ((m & ModifierKeys.Windows) != 0 && !Down(0x5B) && !Down(0x5C)) return false;
            return true;
        }
    }
}
