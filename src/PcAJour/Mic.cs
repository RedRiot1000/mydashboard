using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace MyDashboard.PcAJourApp
{
    /// Micro : pourquoi on ne t'entend pas.
    public static class Mic
    {
        public const string UnmuteFix = "sound:unmutemic";

        /// blocked : "pc" (accès au micro coupé pour tout le PC), "apps" (coupé pour les applications), "desktop" (coupé pour les logiciels classiques), ou null.
        public static List<Item> Diagnose(List<SoundOut> mics, string blocked)
        {
            var res = new List<Item>();
            var active = mics.Where(m => m.Active).ToList();
            var def = active.FirstOrDefault(m => m.Default);

            if (blocked != null)
                res.Add(new Item(Sections.Health, "Micro : Windows en bloque l'accès", St.Tune,
                    (blocked == "pc" ? "L'accès au micro est coupé pour tout le PC." : blocked == "apps" ? "L'accès au micro est coupé pour les applications." : "L'accès au micro est coupé pour les logiciels classiques (Discord, jeux, navigateur).")
                    + " Personne ne t'entendra tant que c'est coupé. Paramètres › Confidentialité et sécurité › Microphone : active « Accès au microphone », « Autoriser les applications » et « Autoriser les applications de bureau ».")
                    .Link("Confidentialité du micro", "ms-settings:privacy-microphone"));

            if (active.Count == 0)
            {
                var unplugged = mics.Where(m => m.State == 8).Select(m => m.Name).ToList();
                var off = mics.Where(m => m.State == 2).Select(m => m.Name).ToList();
                if (unplugged.Count + off.Count > 0)
                    res.Add(new Item(Sections.Health, "Micro : aucun micro utilisable", St.Check,
                        (unplugged.Count > 0 ? "Windows ne voit rien de branché sur : " + string.Join(", ", unplugged.Take(3)) + ". Sur une tour, le micro va dans la prise rose ; un casque à une seule fiche a besoin d'un adaptateur en Y. " : "")
                        + (off.Count > 0 ? "Micros désactivés : " + string.Join(", ", off.Take(3)) + ". Réactive-les dans les paramètres de son. " : "")
                        + "Si tu n'as pas de micro, ignore cette ligne.")
                        .Link("Son", "ms-settings:sound"));
                return res;
            }
            if (def == null)
            {
                res.Add(new Item(Sections.Health, "Micro : aucun micro par défaut", St.Tune,
                    "Windows n'a pas de micro choisi. Ouvre les paramètres de son, partie Entrée, et choisis-en un : " + string.Join(", ", active.Select(m => m.Name).Take(3)) + ".")
                    .Link("Son", "ms-settings:sound"));
                return res;
            }

            bool bad = blocked != null;
            if (def.Muted || def.Volume < 0.05)
            {
                bad = true;
                res.Add(new Item(Sections.Health, def.Muted ? "Micro : il est coupé" : "Micro : son volume est presque à zéro", St.Tune,
                    "« " + def.Name + " » est " + (def.Muted ? "en sourdine dans Windows" : "à " + Math.Round(def.Volume * 100) + " %") + ". Laisse cette ligne cochée et clique sur « Réparer » : MyDashboard retire la sourdine et remet le volume à 50 %. Vérifie aussi le bouton de sourdine du casque ou du micro lui-même.")
                    .Install("fix", UnmuteFix, true).Link("Son", "ms-settings:sound"));
            }

            var others = active.Where(m => !m.Default).Select(m => m.Name).ToList();
            if (!bad)
                res.Add(new Item(Sections.Health, "Micro", St.Ok,
                    "Micro utilisé : " + def.Name + ", volume " + Math.Round(def.Volume * 100) + " %."
                    + (others.Count > 0 ? " Autres micros branchés : " + string.Join(", ", others.Take(3)) + ". Si on ne t'entend pas, vérifie que c'est le bon ici et dans les réglages de Discord ou du jeu." : " Si on ne t'entend pas, vérifie le micro choisi dans les réglages de Discord ou du jeu, et le bouton de sourdine du casque."))
                    .Link("Tester", "ms-settings:sound"));
            else if (others.Count > 0 && blocked == null)
                res[res.Count - 1].Detail += " Autres micros branchés : " + string.Join(", ", others.Take(3)) + ".";
            return res;
        }

        // ---------- lecture de Windows ----------

        static string Consent(RegistryKey hive, string sub)
        {
            try
            {
                using (var k = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone" + sub))
                    return k == null ? null : k.GetValue("Value") as string;
            }
            catch { return null; }
        }

        public static string ReadBlocked()
        {
            if (string.Equals(Consent(Registry.LocalMachine, ""), "Deny", StringComparison.OrdinalIgnoreCase)) return "pc";
            if (string.Equals(Consent(Registry.CurrentUser, ""), "Deny", StringComparison.OrdinalIgnoreCase)) return "apps";
            if (string.Equals(Consent(Registry.CurrentUser, @"\NonPackaged"), "Deny", StringComparison.OrdinalIgnoreCase)) return "desktop";
            return null;
        }

        public static List<Item> Check()
        {
            return Diagnose(Sound.Endpoints(1), ReadBlocked());
        }

        // ---------- test sans fenêtre ----------
        public static void Test(Action<bool, string> check)
        {
            Func<string, int, bool, SoundOut> M = (n, state, def) => new SoundOut { Name = n, State = state, Default = def, Volume = 0.8 };
            var ok = Diagnose(new List<SoundOut> { M("Microphone (Arctis Nova)", 1, true), M("Microphone (HD Webcam)", 1, false) }, null);
            check(ok.Count == 1 && ok[0].Status == St.Ok && ok[0].Detail.Contains("Arctis") && ok[0].Detail.Contains("Autres micros branchés : Microphone (HD Webcam)"), "micro normal : ligne verte, avec les autres micros branchés");

            var muted = M("Microphone (Realtek)", 1, true); muted.Muted = true;
            var m = Diagnose(new List<SoundOut> { muted }, null);
            check(m.Count == 1 && m[0].Title.Contains("coupé") && m[0].Kind == "fix" && m[0].Payload == UnmuteFix && m[0].Selected, "micro en sourdine : réparable d'un clic");
            var low = M("Microphone", 1, true); low.Volume = 0.01;
            check(Diagnose(new List<SoundOut> { low }, null)[0].Title.Contains("presque à zéro"), "micro presque à zéro signalé");

            var b = Diagnose(new List<SoundOut> { M("Microphone", 1, true) }, "desktop");
            check(b.Count == 1 && b[0].Status == St.Tune && b[0].Detail.Contains("logiciels classiques") && b[0].LinkUrl == "ms-settings:privacy-microphone", "accès au micro bloqué par la confidentialité de Windows");
            check(Diagnose(new List<SoundOut> { M("Microphone", 1, true) }, "pc")[0].Detail.Contains("tout le PC"), "accès bloqué pour tout le PC");

            var none = Diagnose(new List<SoundOut> { M("Microphone (Realtek)", 8, false) }, null);
            check(none.Count == 1 && none[0].Status == St.Check && none[0].Detail.Contains("prise rose") && none[0].Detail.Contains("ignore cette ligne"), "aucun micro branché : simple vérification");
            check(Diagnose(new List<SoundOut>(), null).Count == 0, "PC sans aucun micro connu : rien à dire");
            var nodef = Diagnose(new List<SoundOut> { M("Microphone", 1, false) }, null);
            check(nodef.Count == 1 && nodef[0].Title.Contains("aucun micro par défaut"), "micro branché mais aucun par défaut");
        }
    }
}
