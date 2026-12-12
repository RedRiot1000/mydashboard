using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MyDashboard.PcAJourApp
{
    public class ScreenInfo
    {
        public int Number, W, H, BestW, BestH;
        public bool HdrCapable, HdrOn;
    }

    /// Écrans : résolution en dessous de ce que l'écran sait faire, HDR, pilote graphique qui redémarre.
    public static class ScreenCheck
    {
        public const int Days = 14;

        public static List<Item> Diagnose(List<ScreenInfo> screens, int gpuResets, DateTime lastReset, bool vrrOff)
        {
            var res = new List<Item>();
            foreach (var s in screens)
            {
                if ((long)s.BestW * s.BestH > (long)s.W * s.H)
                    res.Add(new Item(Sections.Perf, "Écran " + s.Number + " : résolution en dessous du maximum", St.Check,
                        "Il affiche " + s.W + "×" + s.H + " alors qu'il peut faire " + s.BestW + "×" + s.BestH + " : l'image est moins nette qu'elle pourrait. Si ce n'est pas voulu, remonte la résolution dans les paramètres d'affichage. Si " + s.BestW + "×" + s.BestH + " n'est pas proposé à la bonne fréquence, c'est souvent le câble : préfère le DisplayPort, ou un câble HDMI récent.")
                        .Versions(s.W + "×" + s.H, s.BestW + "×" + s.BestH).Link("Affichage", "ms-settings:display"));
                if (s.HdrCapable && !s.HdrOn)
                    res.Add(new Item(Sections.Perf, "Écran " + s.Number + " : HDR disponible, éteint", St.Info,
                        "Cet écran sait afficher le HDR et Windows ne l'utilise pas. Ce n'est pas un défaut : sur beaucoup d'écrans, le HDR rend le bureau terne. À essayer seulement pour les jeux et les films qui le gèrent.")
                        .Link("HDR", "ms-settings:display-hdr"));
            }
            if (gpuResets >= 2)
                res.Add(new Item(Sections.Health, "Écran : le pilote graphique a redémarré " + gpuResets + " fois", St.Tune,
                    "En " + Days + " jours, la dernière fois le " + lastReset.ToString("dd/MM 'à' HH'h'mm") + ". Ça donne un écran noir une ou deux secondes, un jeu qui se ferme ou une image figée. Réinstalle le pilote graphique proprement (case « installation propre » chez NVIDIA, « réinitialisation d'usine » chez AMD), retire tout overclocking de la carte, et vérifie sa température en jeu dans Mon PC.")
                    .Link("Mon PC", "module:monpc"));
            if (vrrOff)
                res.Add(new Item(Sections.Perf, "Fréquence variable de Windows : éteinte", St.Info,
                    "Le réglage « Fréquence de rafraîchissement variable » de Windows est éteint. Il ne sert qu'aux jeux en fenêtre qui ne gèrent pas G-Sync ou FreeSync eux-mêmes : à allumer si tu vois des déchirures d'image dans ces jeux-là.")
                    .Link("Graphiques", "ms-settings:display-advancedgraphics"));
            return res;
        }

        // ---------- lecture de Windows ----------

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Dd
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string device, uint index, ref Dd dd, uint flags);
        // DEVMODE lu à la main : taille 220, largeur à 172, hauteur à 176 (version Unicode)
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, byte[] dm);

        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint paths, byte[] pathArray, ref uint modes, byte[] modeArray, IntPtr topology);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte[] packet);

        static bool Mode(string dev, int i, out int w, out int h)
        {
            var b = new byte[220 + 64];
            BitConverter.GetBytes((short)220).CopyTo(b, 68);
            w = h = 0;
            if (!EnumDisplaySettings(dev, i, b)) return false;
            w = BitConverter.ToInt32(b, 172); h = BitConverter.ToInt32(b, 176);
            return true;
        }

        public static List<ScreenInfo> ReadScreens()
        {
            var res = new List<ScreenInfo>();
            int n = 0;
            for (uint i = 0; ; i++)
            {
                var dd = new Dd(); dd.cb = Marshal.SizeOf(dd);
                if (!EnumDisplayDevices(null, i, ref dd, 0)) break;
                if ((dd.StateFlags & 1) == 0) continue;
                n++;
                var s = new ScreenInfo { Number = n };
                if (!Mode(dd.DeviceName, -1, out s.W, out s.H)) continue;
                s.BestW = s.W; s.BestH = s.H;
                // même forme d'image seulement : un écran tourné ou un mode « ultra-large » ne compte pas
                for (int m = 0; m < 2000; m++)
                {
                    int w, h;
                    if (!Mode(dd.DeviceName, m, out w, out h)) break;
                    if ((long)w * h > (long)s.BestW * s.BestH && Math.Abs((double)w / h - (double)s.W / s.H) < 0.02) { s.BestW = w; s.BestH = h; }
                }
                res.Add(s);
            }
            // HDR : dans l'ordre des écrans actifs de Windows (même ordre que ci-dessus dans le cas courant)
            try
            {
                uint np, nm;
                if (GetDisplayConfigBufferSizes(2, out np, out nm) == 0 && np > 0)
                {
                    var paths = new byte[np * 72]; var modes = new byte[Math.Max(1, nm) * 64];
                    if (QueryDisplayConfig(2, ref np, paths, ref nm, modes, IntPtr.Zero) == 0)
                        for (int p = 0; p < np && p < res.Count; p++)
                        {
                            var pk = new byte[32];
                            BitConverter.GetBytes(9).CopyTo(pk, 0);          // GET_ADVANCED_COLOR_INFO
                            BitConverter.GetBytes(32).CopyTo(pk, 4);
                            Array.Copy(paths, p * 72 + 20, pk, 8, 12);       // carte + identifiant de la cible
                            if (DisplayConfigGetDeviceInfo(pk) != 0) continue;
                            uint v = BitConverter.ToUInt32(pk, 20);
                            res[p].HdrCapable = (v & 1) != 0; res[p].HdrOn = (v & 2) != 0;
                        }
                }
            }
            catch { }
            return res;
        }

        public static bool ReadVrrOff()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences"))
                {
                    var v = k == null ? null : k.GetValue("DirectXUserGlobalSettings") as string;
                    return v != null && v.Contains("VRROptimizeEnable=0");
                }
            }
            catch { return false; }
        }

        public static List<Item> Check()
        {
            // les plantages du pilote graphique ont déjà leur ligne dans « Journaux de Windows »
            return Diagnose(ReadScreens(), 0, DateTime.MinValue, ReadVrrOff());
        }

        // ---------- test sans fenêtre ----------
        public static void Test(Action<bool, string> check)
        {
            var fine = new ScreenInfo { Number = 1, W = 2560, H = 1440, BestW = 2560, BestH = 1440 };
            check(Diagnose(new List<ScreenInfo> { fine }, 0, DateTime.MinValue, false).Count == 0, "écran à sa résolution maximale : rien à dire (la fréquence a déjà sa ligne)");
            var low = Diagnose(new List<ScreenInfo> { new ScreenInfo { Number = 2, W = 1920, H = 1080, BestW = 2560, BestH = 1440 } }, 0, DateTime.MinValue, false);
            check(low.Count == 1 && low[0].Status == St.Check && low[0].Title.StartsWith("Écran 2") && low[0].Detail.Contains("2560×1440") && low[0].Detail.Contains("câble"), "résolution en dessous du maximum : à vérifier, avec la piste du câble");
            var hdr = Diagnose(new List<ScreenInfo> { new ScreenInfo { Number = 1, W = 1, H = 1, BestW = 1, BestH = 1, HdrCapable = true } }, 0, DateTime.MinValue, true);
            check(hdr.Count == 2 && hdr.All(i => i.Status == St.Info), "HDR éteint et fréquence variable éteinte : de simples informations");
            var on = new ScreenInfo { Number = 1, W = 1, H = 1, BestW = 1, BestH = 1, HdrCapable = true, HdrOn = true };
            check(Diagnose(new List<ScreenInfo> { on }, 1, DateTime.Now, false).Count == 0, "HDR allumé, un seul redémarrage du pilote : rien à dire");
            var gpu = Diagnose(new List<ScreenInfo>(), 4, new DateTime(2026, 12, 10, 22, 0, 0), false);
            check(gpu.Count == 1 && gpu[0].Status == St.Tune && gpu[0].Title.Contains("4 fois") && gpu[0].Detail.Contains("10/12") && gpu[0].LinkUrl == "module:monpc", "pilote graphique qui redémarre plusieurs fois : à corriger, avec quoi faire");
        }
    }
}
