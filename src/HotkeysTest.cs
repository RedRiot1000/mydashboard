using System;
using System.IO;
using System.Text;
using System.Windows.Input;

namespace MyDashboard
{
    /// <summary>--raccourcis-test rapport.txt : lecture, écriture et noms des combinaisons, règles de choix.</summary>
    public static class HotkeysTest
    {
        public static void Run(string report)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            try
            {
                check(Hotkeys.Normalize("ctrlprint") == "Ctrl+Snapshot", "Ancien réglage Colis « ctrlprint » → Ctrl+Snapshot");
                check(Hotkeys.Normalize("altf10") == "Alt+F10" && Hotkeys.Normalize("ctrlaltp") == "Ctrl+Alt+P", "Anciens réglages Capture repris");
                check(Hotkeys.Normalize("off") == "" && Hotkeys.Normalize(null) == "" && Hotkeys.Normalize("n'importe quoi") == "", "« off », vide ou illisible → aucun");
                check(Hotkeys.Normalize("alt+ctrl+f10") == "Ctrl+Alt+F10", "Ordre et casse remis au propre : " + Hotkeys.Normalize("alt+ctrl+f10"));
                check(Hotkeys.Normalize("Ctrl+LeftShift") == "", "Un modificateur seul n'est pas une touche");
                check(Hotkeys.Display("Ctrl+Snapshot") == "Ctrl + Impr. écran", "Nom : " + Hotkeys.Display("Ctrl+Snapshot"));
                check(Hotkeys.Display("Ctrl+Shift+Win+D5") == "Ctrl + Maj + Win + 5", "Nom : " + Hotkeys.Display("Ctrl+Shift+Win+D5"));
                check(Hotkeys.Display("") == "Aucun", "Nom de « aucun »");
                check(Hotkeys.Display("Alt+NumPad3") == "Alt + Pavé 3", "Pavé numérique : " + Hotkeys.Display("Alt+NumPad3"));
                var oem = Hotkeys.Display("Ctrl+Oem7");
                check(oem.StartsWith("Ctrl + ") && !oem.Contains("Oem"), "Touche de ponctuation nommée par son caractère : " + oem);
                ModifierKeys m; Key k;
                check(Hotkeys.TryParse(Hotkeys.Make(ModifierKeys.Control | ModifierKeys.Alt, Key.N), out m, out k) && m == (ModifierKeys.Control | ModifierKeys.Alt) && k == Key.N, "Aller-retour Ctrl+Alt+N");
                check(Hotkeys.Check(ModifierKeys.None, Key.A) != null, "A seul refusé : " + Hotkeys.Check(ModifierKeys.None, Key.A));
                check(Hotkeys.Check(ModifierKeys.Shift, Key.A) != null, "Maj + A refusé");
                check(Hotkeys.Check(ModifierKeys.None, Key.F8) == null && Hotkeys.Check(ModifierKeys.None, Key.Snapshot) == null, "F8 ou Impr. écran seuls acceptés");
                check(Hotkeys.Check(ModifierKeys.Alt, Key.A) == null && Hotkeys.Check(ModifierKeys.Windows, Key.Q) == null, "Alt + A et Win + Q acceptés");
            }
            catch (Exception e) { check(false, "Erreur : " + e); }
            sb.Insert(0, ok + "/" + (ok + ko) + " réussis" + Environment.NewLine + Environment.NewLine);
            File.WriteAllText(report, sb.ToString(), Encoding.UTF8);
        }
    }
}
