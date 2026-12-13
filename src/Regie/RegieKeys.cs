using System;
using System.Linq;

namespace MyDashboard.RegieApp
{
    /// <summary>Raccourcis clavier de la Régie (aucun d'origine : ils se choisissent dans Réglages › Raccourcis).</summary>
    public static class RegieKeys
    {
        public static readonly int[] Ids = { 0x5E01, 0x5E02, 0x5E03, 0x5E04, 0x5E05, 0x5E06, 0x5E07, 0x5E08 };
        static readonly string[] Names = { "regie-micro", "regie-casque", "regie-volume", "regie-minuteur", "regie-seul", "regie-preset1", "regie-preset2", "regie-preset3" };
        public static readonly string[] Labels =
        {
            "Couper / remettre mon micro (Discord)",
            "Couper / remettre mon casque (Discord)",
            "Préréglage de volume suivant",
            "Lancer le dernier minuteur, ou marquer « vu » celui qui sonne",
            "Couper tout sauf le jeu / remettre le son",
            "Préréglage de volume n° 1",
            "Préréglage de volume n° 2",
            "Préréglage de volume n° 3",
        };

        public static string Combo(int i) { return Hotkeys.Stored(Names[i], ""); }

        public static void Set(int i, string combo)
        {
            Hotkeys.Store(Names[i], combo ?? "");
            Apply();
        }

        /// <summary>(Ré)enregistre les raccourcis choisis ; ceux laissés vides sont retirés.</summary>
        public static void Apply()
        {
            for (int i = 0; i < Ids.Length; i++)
            {
                int k = i;
                var c = Combo(k);
                if (string.IsNullOrEmpty(c)) Hotkeys.Remove(Ids[k]);
                else Hotkeys.Set(Ids[k], "Régie : " + Labels[k], c, () => Run(k));
            }
        }

        public static void RemoveAll() { foreach (var id in Ids) Hotkeys.Remove(id); }

        static void Run(int i)
        {
            try
            {
                var m = Shell.Current.VisibleModules.OfType<RegieModule>().FirstOrDefault();
                if (m != null) m.RunKey(i);
            }
            catch { }
        }
    }
}
