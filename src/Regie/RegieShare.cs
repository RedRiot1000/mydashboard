using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyDashboard.RegieApp
{
    /// <summary>« Partager » : envoyer une disposition à un ami (texte à coller ou fichier), et ajouter celle qu'on a reçue.</summary>
    public partial class RegieBoard
    {
        const int DiscordMax = 2000;         // longueur d'un message Discord sans abonnement
        const int FileMax = 400000;

        List<BlockPlace> BlocksOf(string key) { return key == layoutKey ? layout : Pages.Load(config, key); }

        /// <summary>Les couleurs qui partent avec : celles de la disposition, sinon le thème commun.</summary>
        string ShareTheme(string key) { return Pages.ThemeOf(config, key) ?? config.Theme ?? ""; }

        /// <summary>Le cadre de la fenêtre de partage : un titre, une croix, et de la place dessous.</summary>
        StackPanel SharePanel(string title)
        {
            overlay.Children.Clear();
            var p = new StackPanel { Width = 600 };
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var close = Ui.TextButton("Fermer", () => overlay.Visibility = Visibility.Collapsed, false);
            DockPanel.SetDock(close, Dock.Right); top.Children.Add(close);
            top.Children.Add(Ui.Label(title, 21, Ui.Text, FontWeights.SemiBold));
            p.Children.Add(top);
            overlay.Children.Add(new Border
            {
                Background = Ui.Raised, BorderBrush = Ui.PanelLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(26, 22, 26, 20),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20),
                Child = new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }
            });
            overlay.Visibility = Visibility.Visible;
            return p;
        }

        static Border Picture(ImageSource image)
        {
            return new Border { Height = 600 * ShotH / (double)ShotW, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 8, 0, 12), Background = image == null ? (Brush)Ui.Track : new ImageBrush(image) { Stretch = Stretch.UniformToFill } };
        }

        /// <summary>La fenêtre « Partager ». Sans disposition précisée : celle qui est ouverte.</summary>
        public void ShowShare(string key)
        {
            if (key == null || !Pages.Exists(config, key)) key = layoutKey;
            string shown = key, name = Pages.Name(config, key), theme = ShareTheme(key);
            var p = SharePanel("Partager une disposition");

            p.Children.Add(Ui.SectionTitle("ENVOYER À UN AMI"));
            var keys = Pages.Keys(config, config.AutoLayout);
            if (keys.Count > 1)
            {
                var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                foreach (var k in keys) { string one = k; row.Children.Add(Chip(Pages.Name(config, one), () => ShowShare(one), one == shown, "Partager celle-ci")); }
                p.Children.Add(row);
            }
            // l'image montre ce qui part vraiment : la disposition telle que l'ami la relira
            p.Children.Add(Picture(Photo(Share.Import(Share.Export(BlocksOf(shown))) ?? new List<BlockPlace>(), theme, 1200)));
            string message = Share.Message(BlocksOf(shown), name, theme);
            var said = Note();
            var send = new WrapPanel();
            send.Children.Add(Chip("Copier le code", () =>
            {
                try
                {
                    Clipboard.SetText(message);
                    Say(said, message.Length <= DiscordMax ? "Copié : colle-le à ton ami, par exemple dans Discord." : "Copié. Il est trop long pour un seul message Discord : « Enregistrer un fichier » sera plus simple.", false);
                }
                catch { Say(said, "Le presse-papiers est occupé : réessaie.", true); }
            }, message.Length <= DiscordMax, "Un texte à coller dans un message"));
            send.Children.Add(Chip("Enregistrer un fichier", () => SaveShare(message, name, said), message.Length > DiscordMax, "Un petit fichier à envoyer, par exemple dans Discord"));
            p.Children.Add(send);
            p.Children.Add(said);
            Explain(p, "Ton ami doit avoir MyDashboard. Il reçoit les widgets, leurs couleurs, les titres et les textes que tu as écrits dessus. Ta ville, tes notes, tes serveurs, tes fichiers et Discord restent chez toi : l'image est remplie d'exemples.");

            var t = Ui.SectionTitle("AJOUTER CELLE D'UN AMI"); t.Margin = new Thickness(0, 10, 0, 8);
            p.Children.Add(t);
            var got = Note();
            var take = new WrapPanel();
            take.Children.Add(Chip("Coller le code reçu", () =>
            {
                string text = "";
                try { text = Clipboard.GetText(); } catch { }
                Receive(text, got, "Pas de disposition dans ce que tu as copié. Copie tout le message de ton ami, puis reclique ici.");
            }, false, "Copie d'abord le message de ton ami"));
            take.Children.Add(Chip("Ouvrir un fichier reçu", () => OpenShare(got), false, "Un fichier « .regie »"));
            p.Children.Add(take);
            p.Children.Add(got);
            Explain(p, "Tu la vois en image avant de l'ajouter.");
        }

        void SaveShare(string message, string name, TextBlock said)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { FileName = Share.FileName(name), Filter = "Disposition de la Régie|*" + Share.Extension, AddExtension = true };
            if (dlg.ShowDialog() != true) return;
            try { File.WriteAllText(dlg.FileName, message, new UTF8Encoding(true)); Say(said, "Enregistré : " + dlg.FileName, false); }
            catch { Say(said, "Impossible d'écrire ici : choisis un autre dossier.", true); }
        }

        void OpenShare(TextBlock said)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { CheckFileExists = true, Filter = "Disposition de la Régie|*" + Share.Extension + ";*.txt" };
            if (dlg.ShowDialog() != true) return;
            string text = "";
            try { if (new FileInfo(dlg.FileName).Length <= FileMax) text = File.ReadAllText(dlg.FileName); } catch { }
            Receive(text, said, "Ce fichier ne contient pas de disposition de la Régie, ou il est abîmé.");
        }

        void Receive(string text, TextBlock said, string problem)
        {
            var got = Share.Read(text);
            if (got == null) Say(said, problem, true); else ShowReceived(got);
        }

        /// <summary>Ce qu'on a reçu, en image, avant de le prendre.</summary>
        void ShowReceived(Share.Got got)
        {
            var p = SharePanel(got.Name.Length > 0 ? "Reçue : « " + got.Name + " »" : "Disposition reçue");
            p.Children.Add(Picture(Photo(Blocks.Copy(got.Blocks), got.Theme, 1200)));
            var said = Note();
            var row = new WrapPanel();
            row.Children.Add(Chip("Ajouter dans un nouvel onglet", () =>
            {
                if (config.Pages.Count >= Pages.Max) { Say(said, "Seize dispositions de plus au maximum : supprimes-en une d'abord.", true); return; }
                TakeShared(got, true);
            }, true, "Tes dispositions ne bougent pas"));
            row.Children.Add(ConfirmChip("Remplacer « " + Short(Pages.Name(config, layoutKey), 14) + " »", "Remplacer ? Reclique", () => TakeShared(got, false), "Prend la place de la disposition ouverte. « Annuler », dans « Organiser », la remet"));
            row.Children.Add(Chip("Revenir", () => ShowShare(null), false));
            p.Children.Add(row);
            p.Children.Add(said);
            Explain(p, "Ce qui est personnel (ta ville, tes notes, tes serveurs…) sera à régler dans chaque widget concerné. L'image est remplie d'exemples.");
        }

        public void TakeShared(Share.Got got, bool add)
        {
            overlay.Visibility = Visibility.Collapsed;
            if (add) AddPage(got.Blocks, got.Name.Length > 0 ? got.Name : "Reçue", got.Theme);
            else PutBoard(got.Blocks, "Disposition posée. « Annuler », plus bas, remet la tienne. Ce qui est personnel (ville, serveur…) est à régler.", got.Theme);
        }
    }
}
