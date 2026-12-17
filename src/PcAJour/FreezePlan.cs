using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Linq;
using System.Text.RegularExpressions;

namespace MyDashboard.PcAJourApp
{
    /// PC qui se fige : ce qu'il faut faire, une étape par ligne, dans l'ordre.
    public static class FreezePlan
    {
        public const string PowerFix = "freeze:power";
        public const string ScanFix = "freeze:scan";

        /// Résultat du dernier « Diagnostic de mémoire Windows » : null = jamais fait, true = aucune erreur, false = erreurs.
        public class MemTest { public bool? Clean; public DateTime When; }

        /// Sortie de « powercfg /query … ASPM » : vrai si l'économie d'énergie de la liaison est coupée sur secteur.
        /// Les deux dernières valeurs hexadécimales sont le réglage sur secteur puis sur batterie, quelle que soit la langue.
        public static bool PowerOff(string output)
        {
            var m = Regex.Matches(output ?? "", "0x[0-9a-fA-F]{8}");
            if (m.Count < 2) return false;
            return Convert.ToInt32(m[m.Count - 2].Value, 16) == 0;
        }

        public static List<Item> Steps(Freeze.Report r, bool powerDone, MemTest mem, bool expoOn, string clips = null, string others = null)
        {
            var res = new List<Item>();
            var steps = new List<Item>();

            // le tampon de clips filme et écrit sur le disque sans arrêt : il peut révéler un disque ou un pilote fragile
            if (clips != null)
                steps.Add(new Item(Sections.Health, "éteindre le tampon de clips pendant trois jours", St.Tune,
                    (clips == "game" ? "Le tampon de clips de Capture s'allume tout seul pendant tes parties." : "Le tampon de clips de Capture est allumé.")
                    + " Il filme l'écran et écrit sur le disque en continu : sur un PC sain ça ne gêne pas, mais ça peut déclencher le gel si le disque ou le pilote graphique est fragile. Ouvre Capture, éteins le tampon et décoche « Allumer tout seul pendant mes parties », puis attends trois jours sans rien changer d'autre. Plus de blocage : c'était le déclencheur, garde-le éteint et continue quand même les étapes pour trouver ce qui est fragile.")
                    .Link("Ouvrir Capture", "module:capture"));

            // les logiciels de clips des cartes graphiques (AMD, NVIDIA) filment aussi en continu, même sans Capture
            if (!string.IsNullOrEmpty(others))
                steps.Add(new Item(Sections.Health, "couper l'enregistrement " + ("AEIOU".IndexOf(others[0]) >= 0 ? "d'" : "de ") + others + " pendant trois jours", St.Tune,
                    (others.Contains("AMD")
                        ? "Ta carte graphique est une AMD : son logiciel (AMD Software, Alt+R) peut garder les dernières minutes de jeu avec « Instant Replay » et filmer le bureau. Ouvre-le, onglet Enregistrement, et coupe « Instant Replay », « Enregistrer le bureau » et l'enregistrement en arrière-plan."
                        : "Ce logiciel garde les dernières minutes de jeu en filmant l'écran en continu. Coupe son enregistrement en arrière-plan (« Instant Replay », « Captures en arrière-plan »).")
                    + " Si les blocages s'arrêtent pendant trois jours, c'était lui : laisse-le coupé ou mets à jour le pilote graphique avant de le rallumer."));

            if (r.Cause == "gpu")
                steps.Add(new Item(Sections.Health, "réinstaller le pilote graphique", St.Tune,
                    "C'est lui qui a planté avant les blocages. Télécharge le dernier pilote chez NVIDIA ou AMD et coche « installation propre » (ou « réinitialisation d'usine »). Retire tout overclock de la carte.")
                    .Link("Section Pilotes", "ms-settings:windowsupdate-optionalupdates"));

            steps.Add(powerDone
                ? new Item(Sections.Health, "disques et cartes jamais mis en veille", St.Ok, "Déjà fait : Windows ne met plus en veille la liaison des disques et des cartes.")
                : new Item(Sections.Health, "empêcher Windows de mettre les disques en veille", St.Tune,
                    "Cause fréquente d'un PC figé : un SSD mis en veille par Windows qui ne se réveille pas. " + (clips == null && string.IsNullOrEmpty(others) ? "Laisse cette ligne cochée" : "Une fois l'essai sans le tampon terminé, coche cette ligne") + " et clique sur « Réparer » en haut : MyDashboard coupe la mise en veille de la liaison des disques et des cartes, et l'arrêt des disques au repos. Rien d'autre n'est touché, et ça se remet dans les options d'alimentation.")
                    .Install("fix", PowerFix, clips == null && string.IsNullOrEmpty(others)));   // une seule chose à la fois : pas cochée pendant l'essai sans le tampon

            steps.Add(new Item(Sections.Health, "vérifier le disque système", St.Tune,
                "Laisse cette ligne cochée et clique sur « Réparer » : Windows contrôle le disque C: sans rien effacer (quelques minutes) et dit s'il a trouvé des erreurs. Mets aussi à jour le firmware du SSD avec l'outil indiqué dans la section Disques.")
                .Install("fix", ScanFix, true));

            if (mem != null && mem.Clean == false)
                steps.Add(new Item(Sections.Health, "mémoire défectueuse", St.Tune,
                    "Le test de mémoire du " + mem.When.ToString("dd/MM") + " a trouvé des erreurs : c'est très probablement la cause. Désactive EXPO / XMP dans le BIOS et refais le test. S'il échoue encore, teste les barrettes une par une et remplace celle qui est en faute.")
                    .Link("Refaire le test", "mdsched.exe"));
            else if (mem != null && mem.Clean == true)
                steps.Add(new Item(Sections.Health, "mémoire testée", St.Ok, "Test de mémoire du " + mem.When.ToString("dd/MM") + " : aucune erreur.").Link("Refaire le test", "mdsched.exe"));
            else
                steps.Add(new Item(Sections.Health, "tester la mémoire", St.Tune,
                    "Clique sur « Lancer le test » puis « Redémarrer maintenant » : le PC redémarre, teste la mémoire pendant 10 à 20 minutes et revient tout seul sous Windows. Relance ensuite l'analyse : le résultat s'affichera ici.")
                    .Link("Lancer le test", "mdsched.exe"));

            steps.Add(new Item(Sections.Health, expoOn ? "essayer sans EXPO / XMP" : "régler la mémoire au plus sûr", St.Check,
                (expoOn ? "Ta mémoire tourne en profil rapide (EXPO / XMP). " : "") + "Si les blocages continuent après les étapes d'avant : dans le BIOS, désactive EXPO / XMP pendant trois jours. Si ça s'arrête, la mémoire ne tient pas ce profil : garde-le désactivé ou baisse la fréquence d'un cran.")
                .WithHelp("1. Redémarre le PC et appuie sur Suppr (ou F2) au démarrage pour entrer dans le BIOS.\n\n2. Cherche « EXPO », « XMP » ou « DOCP » (souvent sur la première page, ou dans le menu d'overclocking) et mets-le sur Désactivé.\n\n3. Enregistre et quitte (F10).\n\nLe PC sera un peu moins rapide pendant l'essai, c'est normal. Pour revenir en arrière, réactive le même réglage."));

            steps.Add(new Item(Sections.Health, "si ça continue malgré tout", St.Check,
                "Pendant le prochain blocage, fais les trois tests de « Comment faire » avant d'éteindre : ils disent si c'est le disque, la carte graphique ou plus profond. Ensuite : disque SATA, change le câble ; SSD, déplace-le sur un autre emplacement ou remplace-le ; en dernier, l'alimentation.")
                .WithHelp(Freeze.Help));

            for (int i = 0; i < steps.Count; i++)
            {
                steps[i].Title = "Blocages, étape " + (i + 1) + " sur " + steps.Count + " : " + steps[i].Title;
                steps[i].Pin = 2 + i;
                res.Add(steps[i]);
            }
            return res;
        }

        // ---------- lecture de l'état du PC ----------

        public static bool ReadPowerOff()
        {
            try { return PowerOff(Util.Capture("powercfg", "/query SCHEME_CURRENT SUB_PCIEXPRESS ASPM", 8000)); }
            catch { return false; }
        }

        /// La mémoire tourne-t-elle au-dessus de sa vitesse de base (profil EXPO / XMP activé) ?
        public static bool ReadExpoOn()
        {
            try
            {
                using (var s = new System.Management.ManagementObjectSearcher("SELECT ConfiguredClockSpeed, SMBIOSMemoryType FROM Win32_PhysicalMemory"))
                    foreach (System.Management.ManagementObject o in s.Get())
                    {
                        int speed = o["ConfiguredClockSpeed"] == null ? 0 : Convert.ToInt32(o["ConfiguredClockSpeed"]);
                        int type = o["SMBIOSMemoryType"] == null ? 0 : Convert.ToInt32(o["SMBIOSMemoryType"]);
                        if ((type == 34 && speed > 4800) || (type == 26 && speed > 2666)) return true;
                    }
            }
            catch { }
            return false;
        }

        /// Le tampon de clips de Capture : "on" s'il tourne ou se relance au démarrage, "game" s'il s'allume en jeu, sinon null.
        public static string ReadClips()
        {
            try
            {
                if (CaptureApp.Capturer.BufferOn) return "on";
                var s = CaptureApp.CapSettings.Get();
                if (s.BufferOn) return "on";
                if (s.AutoGame) return "game";
            }
            catch { }
            return null;
        }

        /// Les logiciels de clips d'une carte graphique qui peuvent filmer en continu : ceux qui tournent, et AMD dès que la carte est une Radeon
        /// (son enregistrement passe par le pilote, on ne peut pas savoir s'il est allumé). Null s'il n'y en a pas.
        public static string ReadOthers()
        {
            var l = new List<string>();
            try { l.AddRange(CaptureApp.Rivals.Running().Where(x => x.StartsWith("NVIDIA") || x.StartsWith("Xbox"))); } catch { }
            try
            {
                using (var q = new System.Management.ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
                    foreach (System.Management.ManagementObject g in q.Get())
                    {
                        var n = (g["Name"] ?? "").ToString();
                        if (Regex.IsMatch(n, @"\bRadeon\b|\bAMD\b", RegexOptions.IgnoreCase) && !l.Contains("AMD")) l.Insert(0, "AMD");
                    }
            }
            catch { }
            return l.Count == 0 ? null : string.Join(" et ", l.Select(x => x.StartsWith("NVIDIA") ? "NVIDIA" : x.StartsWith("Xbox") ? "la Xbox Game Bar" : x).Distinct().ToArray());
        }

        public static MemTest ReadMemTest()
        {
            try
            {
                var q = new EventLogQuery("System", PathType.LogName,
                    "*[System[Provider[@Name='Microsoft-Windows-MemoryDiagnostics-Results'] and TimeCreated[timediff(@SystemTime) <= " + (60 * 86400000L) + "]]]") { ReverseDirection = true };
                using (var r = new EventLogReader(q))
                {
                    var e = r.ReadEvent();
                    if (e == null || e.TimeCreated == null) return null;
                    // 1201 : aucune erreur. 1202 : erreurs trouvées. Autre : résultat illisible, on ne conclut pas.
                    if (e.Id == 1201) return new MemTest { Clean = true, When = e.TimeCreated.Value };
                    if (e.Id == 1202) return new MemTest { Clean = false, When = e.TimeCreated.Value };
                }
            }
            catch { }
            return null;
        }

        public static List<Item> Build(Freeze.Report r, int days, bool expoOn)
        {
            var res = new List<Item>();
            var head = Freeze.ToItem(r, days);
            head.Detail = Regex.Replace(head.Detail, @"(Sauvegarde ce qui compte, mets à jour le firmware du SSD, puis suis « Comment faire »\.|Sinon, « Comment faire » donne les tests à faire pendant le prochain blocage\.)", "")
                .TrimEnd() + " Sauvegarde d'abord ce qui compte, puis fais les étapes ci-dessous dans l'ordre, en laissant deux ou trois jours entre chacune pour voir laquelle règle le problème.";
            head.Pin = 1;
            res.Add(head);
            res.AddRange(Steps(r, ReadPowerOff(), ReadMemTest(), expoOn, ReadClips(), ReadOthers()));
            return res;
        }

        // ---------- test sans fenêtre ----------
        public static void Test(Action<bool, string> check)
        {
            check(PowerOff("GUID du paramètre : ee12f906 (Gestion de l'alimentation)\r\n  Index possible : 000\r\n  Index du paramètre de courant alternatif actuel : 0x00000000\r\n  Index du paramètre de courant continu actuel : 0x00000002\r\n")
                && !PowerOff("  Current AC Power Setting Index: 0x00000002\r\n  Current DC Power Setting Index: 0x00000002\r\n") && !PowerOff(""), "l'économie d'énergie de la liaison est lue, en français comme en anglais");

            var silent = new Freeze.Report { Count = 6, Button = 2, Silent = 6, Cause = "silent", Last = new DateTime(2026, 12, 12, 0, 26, 0) };
            var s = Steps(silent, false, null, true);
            check(s.Count == 5 && s[0].Title.StartsWith("Blocages, étape 1 sur 5") && s[0].Kind == "fix" && s[0].Payload == PowerFix && s[0].Selected
                && s[1].Payload == ScanFix && s[2].LinkUrl == "mdsched.exe" && s[3].Title.Contains("sans EXPO") && s[3].Help != null && s[4].Help == Freeze.Help,
                "sans trace : cinq étapes dans l'ordre, les deux premières réparables d'un clic");
            var done = Steps(silent, true, new MemTest { Clean = true, When = new DateTime(2026, 12, 11) }, false);
            check(done[0].Status == St.Ok && !done[0].Installable && done[2].Status == St.Ok && done[2].Detail.Contains("aucune erreur"), "une étape déjà faite passe au vert");
            var bad = Steps(silent, true, new MemTest { Clean = false, When = new DateTime(2026, 12, 11) }, true);
            check(bad[2].Status == St.Tune && bad[2].Title.Contains("mémoire défectueuse") && bad[2].Detail.Contains("barrettes"), "un test de mémoire raté désigne la mémoire");
            var clip = Steps(silent, false, null, true, "on");
            check(clip.Count == 6 && clip[0].Title.StartsWith("Blocages, étape 1 sur 6 : éteindre le tampon de clips") && clip[0].LinkUrl == "module:capture" && clip[1].Payload == PowerFix && !clip[1].Selected && clip[2].Selected
                && Steps(silent, false, null, true, "game")[0].Detail.Contains("pendant tes parties") && !s.Any(i => i.Title.Contains("tampon")), "tampon de clips allumé : l'éteindre devient la première étape");
            var amd = Steps(silent, false, null, true, null, "AMD");
            check(amd.Count == 6 && amd[0].Title.StartsWith("Blocages, étape 1 sur 6 : couper l'enregistrement d'AMD") && amd[0].Detail.Contains("Instant Replay") && !amd[1].Selected
                && Steps(silent, false, null, true, "on", "NVIDIA")[1].Title.Contains("NVIDIA"), "carte AMD ou NVIDIA qui filme : couper son enregistrement, une chose à la fois");
            var gpu = Steps(new Freeze.Report { Count = 2, Gpu = 2, Cause = "gpu", Last = DateTime.Now }, false, null, false);
            check(gpu.Count == 6 && gpu[0].Title.Contains("pilote graphique") && gpu[1].Payload == PowerFix, "plantage graphique : le pilote passe en première étape");
        }
    }
}
