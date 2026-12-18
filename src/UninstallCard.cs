using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyDashboard
{
    /// <summary>Carte « Désinstaller MyDashboard » de la page Réglages : montre tout ce qui sera retiré, puis le fait.</summary>
    public class UninstallCard : StackPanel
    {
        readonly StackPanel panel = new StackPanel();
        readonly Button start;
        static readonly Brush Red = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));

        public UninstallCard()
        {
            Children.Add(Ui.Text("Retire MyDashboard de ce PC : ses réglages et données, le lancement avec Windows, ce qu'il a ajouté à Windows, ses fichiers temporaires et le logiciel lui-même. Tu vois tout avant que quoi que ce soit soit effacé.",
                13, FontWeights.Normal, "SubText", new Thickness(0, 0, 0, 12)));
            start = Ui.Button("Ghost", Ui.IconLabel("\uE74D", "Désinstaller MyDashboard…"), Open);
            start.HorizontalAlignment = HorizontalAlignment.Left;
            Children.Add(start);
            Children.Add(panel);
        }

        void Open()
        {
            start.IsEnabled = false;
            panel.Children.Clear();
            panel.Children.Add(Ui.Text("Je regarde ce que MyDashboard a mis sur ce PC…", 13, FontWeights.Normal, "SubText", new Thickness(0, 12, 0, 0)));
            var r = Uninstall.Roots.Real();
            Task.Factory.StartNew(() => Uninstall.Plan(r)).ContinueWith(t =>
            {
                if (t.IsFaulted) { panel.Children.Clear(); start.IsEnabled = true; Shell.Current.Toast("Impossible de préparer la désinstallation", "\uE7BA"); return; }
                Show(t.Result, r, HasVault(r));
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        static bool HasVault(Uninstall.Roots r)
        {
            try { var d = Path.Combine(r.AppData, "MyDashboard", "Coffre"); return Directory.Exists(d) && Directory.EnumerateFiles(d).Any(); } catch { return false; }
        }

        /// <summary>La liste de ce qui part, avec les cases des fichiers à soi et la confirmation.</summary>
        public void Show(List<Uninstall.Item> items, Uninstall.Roots r, bool vault)
        {
            start.IsEnabled = false;
            panel.Children.Clear();
            panel.Margin = new Thickness(0, 14, 0, 0);
            foreach (var g in items.GroupBy(i => i.Group))
            {
                panel.Children.Add(Ui.Text(g.Key, 13.5, FontWeights.SemiBold, "Text", new Thickness(0, 10, 0, 4)));
                foreach (var it in g)
                {
                    var item = it;
                    string size = Uninstall.Mo(it.Bytes);
                    string label = it.Label + (size.Length > 0 ? "  ·  " + size : "");
                    if (it.Personal)
                    {
                        var tg = Ui.Toggle(label, it.Checked, on => item.Checked = on);
                        tg.Margin = new Thickness(0, 2, 0, 2);
                        panel.Children.Add(tg);
                    }
                    else panel.Children.Add(Ui.Text("•  " + label, 12.5, FontWeights.Normal, "SubText", new Thickness(6, 1, 0, 1)));
                }
                if (g.Key == "Mes fichiers")
                    panel.Children.Add(Ui.Text("Décochés : ils restent sur ton PC. Pour Garage, remets d'abord le jeu propre dans Garage.", 12, FontWeights.Normal, "SubText", new Thickness(0, 4, 0, 0)));
                if (g.Key == "Administrateur")
                    panel.Children.Add(Ui.Text("Windows te demandera l'autorisation pour ces lignes.", 12, FontWeights.Normal, "SubText", new Thickness(0, 4, 0, 0)));
            }

            if (vault)
            {
                var warn = new Border { Background = new SolidColorBrush(Color.FromArgb(0x26, 0xF8, 0x71, 0x71)), BorderBrush = Red, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 14, 0, 0) };
                var tb = Ui.Text("Ton Coffre-fort sera effacé, avec tous les mots de passe qu'il contient. Personne ne pourra les récupérer : note ceux dont tu as besoin avant.", 13, FontWeights.SemiBold, "Text", new Thickness(0));
                tb.Foreground = Red;
                warn.Child = tb;
                panel.Children.Add(warn);
            }
            panel.Children.Add(Ui.Text("Restent comme ils sont : les réglages de Windows changés par PC à Jour, et l'extension du Coffre-fort dans ton navigateur (à retirer depuis le navigateur).",
                12, FontWeights.Normal, "SubText", new Thickness(0, 12, 0, 0)));

            Button go = null;
            var sure = Ui.Toggle("J'ai compris : c'est définitif", false, on => { if (go != null) go.IsEnabled = on; });
            sure.Margin = new Thickness(0, 14, 0, 0);
            panel.Children.Add(sure);
            var row = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            go = Ui.Button("Primary", Ui.IconLabel("\uE74D", "Tout supprimer et fermer MyDashboard"), () => Run(items, r));
            go.Background = Red;
            go.IsEnabled = false;
            row.Children.Add(go);
            var cancel = Ui.Button("Ghost", "Annuler", () => { panel.Children.Clear(); start.IsEnabled = true; });
            cancel.Margin = new Thickness(10, 0, 0, 0);
            row.Children.Add(cancel);
            panel.Children.Add(row);
        }

        void Run(List<Uninstall.Item> items, Uninstall.Roots r)
        {
            var shell = Shell.Current;
            if (shell == null || shell.Still) return;
            if (!Uninstall.RunAdminPart(items))
            {
                shell.Toast("Windows n'a pas donné l'autorisation : rien n'a été effacé", "\uE7BA");
                return;
            }
            if (!Uninstall.Launch(items, r, Process.GetCurrentProcess().Id))
            {
                shell.Toast("Impossible de lancer la désinstallation", "\uE7BA");
                return;
            }
            shell.Quit();
            if (shell.IsLoaded && shell.IsVisible)
                shell.Toast("Ferme d'abord ce qui est en cours, puis recommence : rien n'a été effacé", "\uE7BA");
        }
    }
}
