using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MyDashboard
{
    /// <summary>--recherche-partout-test rapport : la recherche Ctrl+K trouve les bons endroits, et chaque endroit du catalogue existe vraiment.</summary>
    public static class SearchTest
    {
        public static void Run(string report)
        {
            var sb = new StringBuilder(); int ok = 0, n = 0;
            Action<bool, string> check = (c, name) => { n++; if (c) ok++; sb.AppendLine((c ? "OK    " : "ÉCHEC ") + name); };
            var th = new System.Threading.Thread(() =>
            {
                try
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    app.Resources.MergedDictionaries.Add((ResourceDictionary)Program.LoadXaml("Theme.xaml"));
                    var shell = new Shell(true);
                    var mods = shell.AllModules.Concat(new[] { shell.Find("settings") }).ToList();
                    var all = Search.Catalogue(mods, m => true);

                    // chaque onglet, titre ou bouton du catalogue existe dans sa page
                    var missing = all.Where(h => !string.IsNullOrEmpty(h.Target)).Where(h =>
                    {
                        try
                        {
                            shell.Navigate(h.ModuleId);
                            var v = shell.Find(h.ModuleId).View;
                            v.Measure(new Size(1000, 800)); v.Arrange(new Rect(0, 0, 1000, 800)); v.UpdateLayout();
                            return Search.Locate(v, h.Target, h.Click) == null;
                        }
                        catch { return true; }
                    }).Select(h => h.ModuleId + " › " + h.Target).ToList();
                    check(missing.Count == 0, "Les " + all.Count(h => !string.IsNullOrEmpty(h.Target)) + " endroits du catalogue existent dans leur page" + (missing.Count > 0 ? " (introuvables : " + string.Join(", ", missing) + ")" : ""));
                    check(all.Count(h => h.Kind == "Outil") == shell.AllModules.Count(m => m.Ready) + 1, "Chaque outil est trouvable, Réglages compris");
                    check(all.Select(h => h.Id).Distinct().Count() == all.Count, "Aucun résultat en double");

                    Func<string, string> top = q => { var f = Search.Find(all, q, 8); return f.Count == 0 ? "(rien)" : f[0].Label; };
                    Action<string, string> first = (q, want) => { var got = top(q); check(got == want, "« " + q + " » → " + want + (got != want ? " (donne : " + got + ")" : "")); };
                    first("temperature", "Températures et capteurs");
                    first("Température", "Températures et capteurs");
                    first("temperatrue", "Températures et capteurs");
                    first("eteindre", "Éteindre le PC plus tard");
                    first("clip", "Clips de jeu et vidéo");
                    first("mot de passe", "Coffre-fort");
                    first("mdp", "Coffre-fort");
                    first("lag", "Pourquoi ça lag ?");
                    first("ping", "Qualité de connexion");
                    first("style", "Changer de style");
                    first("ram", "Mémoire vive");
                    first("doublons", "Fichiers en double");
                    first("ecran bleu", "Plantages et écrans bleus");
                    first("mon pc", "Mon PC");
                    first("regie", "Régie");
                    check(Search.Find(all, "zzqx", 8).Count == 0 && Search.Find(all, "  ", 8).Count == 0, "Du charabia ou des espaces : aucun résultat");
                    check(Search.Near("temperatrue", "temperature") && Search.Near("captuers", "capteurs") && !Search.Near("capture", "clips"), "Une faute de frappe est pardonnée, pas deux");

                    // la petite fenêtre
                    var p = shell.SearchPanel;
                    shell.Navigate("home");
                    shell.OpenSearch("capteurs");
                    check(p.IsOpen && p.Shown.Count > 0 && p.Shown[0].Label == "Températures et capteurs" && p.Shown.Last().Id == "fichier", "Ctrl+K : résultats, et en dernier « chercher dans mes fichiers »");
                    p.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, new FakeSource(), 0, Key.Enter) { RoutedEvent = UIElement.PreviewKeyDownEvent });
                    var monpc = shell.Find("monpc");
                    var tab = Search.Locate(monpc.View, "Capteurs", false) as RadioButton;
                    check(!p.IsOpen && monpc.View.Visibility == Visibility.Visible && tab != null && tab.IsChecked == true, "Entrée : Mon PC s'ouvre directement sur l'onglet Capteurs");
                    check(shell.Settings.SearchRecent != null && shell.Settings.SearchRecent.FirstOrDefault() == "lieu:monpc:Températures et capteurs", "Le choix est gardé dans les récents");
                    shell.OpenSearch("");
                    check(p.Shown.Count > 0 && p.Shown[0].Id == "lieu:monpc:Températures et capteurs", "Sans rien taper : les récents d'abord");
                    p.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, new FakeSource(), 0, Key.Escape) { RoutedEvent = UIElement.PreviewKeyDownEvent });
                    check(!p.IsOpen, "Échap ferme");

                    shell.OpenSearch("changer de style");
                    p.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, new FakeSource(), 0, Key.Enter) { RoutedEvent = UIElement.PreviewKeyDownEvent });
                    check(shell.Find("settings").View.Visibility == Visibility.Visible, "Un réglage : la page Réglages s'ouvre");

                    // un outil désactivé : on est mené là où on l'active
                    shell.Settings.Hidden.Add("garage");
                    var off = Search.Catalogue(mods, shell.IsShown).First(h => h.Id == "outil:garage");
                    check(off.Off && off.Sub.Contains("Désactivé"), "Outil désactivé : c'est dit dans le résultat");
                    SearchPanel.Go(shell, off);
                    check(shell.Find("settings").View.Visibility == Visibility.Visible && shell.Find("garage").View.Visibility != Visibility.Visible, "Outil désactivé : Réglages s'ouvre au lieu de l'outil");
                    shell.Settings.Hidden.Remove("garage");

                    // chercher un fichier : l'onglet Rechercher de Fichiers avec le texte tapé
                    shell.OpenSearch("facture edf");
                    var lastHit = p.Shown.Last();
                    SearchPanel.Go(shell, lastHit);
                    var fv = shell.Find("fichiers").View;
                    var boxes = Find<TextBox>(fv).Where(t => t.IsVisible || t.Visibility == Visibility.Visible).ToList();
                    check(lastHit.Id == "fichier" && boxes.Any(t => t.Text == "facture edf"), "« Chercher dans mes fichiers » remplit la recherche de Fichiers");
                }
                catch (Exception ex) { check(false, "EXCEPTION " + ex); }
            });
            th.SetApartmentState(System.Threading.ApartmentState.STA); th.Start(); th.Join();
            sb.AppendLine(ok + "/" + n);
            File.WriteAllText(report, sb.ToString(), new UTF8Encoding(true));
        }

        static System.Collections.Generic.IEnumerable<T> Find<T>(DependencyObject d) where T : DependencyObject
        {
            int c = System.Windows.Media.VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < c; i++)
            {
                var x = System.Windows.Media.VisualTreeHelper.GetChild(d, i);
                if (x is T) yield return (T)x;
                foreach (var y in Find<T>(x)) yield return y;
            }
        }

        class FakeSource : PresentationSource
        {
            protected override System.Windows.Media.CompositionTarget GetCompositionTargetCore() { return null; }
            public override System.Windows.Media.Visual RootVisual { get { return null; } set { } }
            public override bool IsDisposed { get { return false; } }
        }
    }
}
