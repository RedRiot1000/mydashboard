using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace MyDashboard
{
    /// <summary>--bienvenue-test rapport : l'accueil de la première ouverture (montré une seule fois, chaque étape agit sur les vrais réglages, sans rien enregistrer).</summary>
    public static class WelcomeTest
    {
        public static void Run(string report)
        {
            var sb = new StringBuilder(); int ok = 0, n = 0;
            Action<bool, string> check = (c, name) => { n++; if (c) ok++; sb.AppendLine((c ? "OK    " : "ÉCHEC ") + name); };
            var th = new System.Threading.Thread(() =>
            {
                try
                {
                    // qui voit l'accueil : seulement sans aucun fichier de réglages
                    string dir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report)), "bienvenue-test");
                    if (Directory.Exists(dir)) Directory.Delete(dir, true);
                    Directory.CreateDirectory(dir);
                    string f = Path.Combine(dir, "settings.json");
                    check(Settings.Load(f).Welcome, "Toute première ouverture (aucun fichier) : l'accueil est prévu");
                    File.WriteAllText(f, "{\"Style\":\"neon\"}", new UTF8Encoding(false));
                    check(!Settings.Load(f).Welcome, "Quelqu'un qui a déjà des réglages ne le voit pas");
                    File.WriteAllText(f, "{abîmé", new UTF8Encoding(false));
                    check(!Settings.Load(f).Welcome, "Réglages abîmés : pas d'accueil à la place");
                    File.WriteAllText(f, "{\"Welcome\":true}", new UTF8Encoding(false));
                    check(Settings.Load(f).Welcome, "Accueil fermé en cours de route (PC éteint) : il revient au lancement suivant");

                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    app.Resources.MergedDictionaries.Add((ResourceDictionary)Program.LoadXaml("Theme.xaml"));
                    var shell = new Shell(true);
                    var w = shell.WelcomePanel;
                    check(!w.IsOpen, "Rendu ou test : l'accueil ne s'ouvre pas tout seul");

                    shell.OpenWelcome();
                    check(w.IsOpen && w.Step == 0, "Ouvert : étape 1, le style");
                    var other = Skin.All.First(s => Skin.Get(shell.Settings.Style) != s);
                    w.PickStyle(other.Id);
                    check(shell.Settings.Style == other.Id && w.IsOpen && w.Step == 0, "Un clic sur un style l'applique tout de suite, on reste sur l'étape");

                    var next = Find<Button>(w).First(b => (b.Content as string) == "Suivant");
                    next.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    check(w.Step == 1, "Suivant : étape 2, les outils");
                    var garage = shell.Find("garage");
                    w.SetTool("garage", true);
                    check(shell.IsShown(garage), "Cocher un outil le remet dans la barre");
                    w.SetTool("garage", false);
                    check(!shell.IsShown(garage), "Le décocher le retire");

                    next.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    check(w.Step == 2 && Find<CheckBox>(w).Count() == 3, "Étape 3 : trois interrupteurs (Windows, la croix, mises à jour)");
                    var back = Find<Button>(w).First(b => (b.Content as string) == "Retour");
                    back.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    check(w.Step == 1, "Retour : étape précédente");
                    shell.OpenWelcome(3);
                    check(w.Step == 3 && Find<Button>(w).Any(b => (b.Content as string) == "C'est parti"), "Dernière étape : « C'est parti »");

                    shell.Settings.Welcome = true;
                    Find<Button>(w).First(b => (b.Content as string) == "C'est parti").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    check(!w.IsOpen && !shell.Settings.Welcome, "C'est parti : l'accueil se ferme et ne reviendra plus");

                    shell.Settings.Welcome = true;
                    shell.OpenWelcome(1);
                    w.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, new FakeSource(), 0, Key.Escape) { RoutedEvent = UIElement.PreviewKeyDownEvent });
                    check(!w.IsOpen && !shell.Settings.Welcome, "Échap (comme « Passer ») : fermé pour de bon, réglages d'origine gardés");

                    var mods = shell.AllModules.Concat(new[] { shell.Find("settings") }).ToList();
                    var hits = Search.Find(Search.Catalogue(mods, m => true), "bienvenue", 3);
                    check(hits.Count > 0 && hits[0].Label == "Revoir l'accueil", "La recherche Ctrl+K le retrouve : « Revoir l'accueil »");
                }
                catch (Exception ex) { check(false, "EXCEPTION " + ex); }
            });
            th.SetApartmentState(System.Threading.ApartmentState.STA); th.Start(); th.Join();
            sb.AppendLine(ok + "/" + n);
            File.WriteAllText(report, sb.ToString(), new UTF8Encoding(true));
        }

        static System.Collections.Generic.IEnumerable<T> Find<T>(DependencyObject d) where T : DependencyObject
        {
            foreach (var x in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>())
            {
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
