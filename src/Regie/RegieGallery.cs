using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MyDashboard.RegieApp
{
    /// <summary>La galerie des tableaux tout prêts : une image de chacun, en grand au clic, puis « Ajouter » ou « Remplacer ».</summary>
    public partial class RegieBoard
    {
        const int ShotW = 1600, ShotH = 860;
        static readonly Dictionary<string, ImageSource> shots = new Dictionary<string, ImageSource>();
        string galFamily = "";
        int galTurn;          // change à chaque page affichée : les images commandées pour la précédente sont abandonnées

        /// <summary>L'image d'un tableau tout prêt, avec des données d'exemple. Un second tableau est construit, photographié puis jeté.</summary>
        ImageSource BoardShot(Boards.Def d, int width)
        {
            string key = d.Name + "|" + width + "|" + config.ThemeCards + "|" + (d.Theme.Length > 0 ? d.Theme : config.Theme + "|" + config.ThemeBg + "|" + config.ThemeAccent);
            ImageSource had;
            if (shots.TryGetValue(key, out had)) return had;
            if (shots.Count > 130) shots.Clear();
            return shots[key] = Photo(Boards.Make(d.Name), d.Theme, width);
        }

        /// <summary>L'image d'une disposition, remplie d'exemples. Thème vide : les couleurs de ce tableau-ci.</summary>
        ImageSource Photo(List<BlockPlace> blocks, string theme, int width)
        {
            theme = theme ?? "";
            bool night = Themes.Night; var cover = Themes.Cover;
            ImageSource made = null;
            try
            {
                // les couleurs sont communes à toute l'appli : elles changent le temps de la photo, sans que l'écran ait le temps de se redessiner
                Themes.Night = false; Themes.Cover = null;
                var c = new Config { Layout = blocks, Theme = theme.Length > 0 ? theme : config.Theme, ThemeCards = config.ThemeCards, Grid = 2, DispoTabs = true };
                if (theme.Length == 0) { c.ThemeBg = config.ThemeBg; c.ThemeAccent = config.ThemeAccent; }
                var b = new RegieBoard(c, true);
                b.DemoWidgets();
                b.Children.Remove(b.body);
                var host = new Border { Width = ShotW, Height = ShotH, Padding = new Thickness(14), Background = Ui.Bg, Child = b.body };
                host.Resources.MergedDictionaries.Add(b.Resources);   // les barres de défilement de la Régie
                TextElement.SetFontFamily(host, Ui.Font); TextElement.SetForeground(host, Ui.Text);
                for (int pass = 0; pass < 2; pass++) { host.Measure(new Size(ShotW, ShotH)); host.Arrange(new Rect(0, 0, ShotW, ShotH)); host.UpdateLayout(); }
                double k = (double)width / ShotW;
                var rt = new RenderTargetBitmap(width, (int)(ShotH * k), 96 * k, 96 * k, PixelFormats.Pbgra32);
                rt.Render(host); rt.Freeze();
                made = rt;
            }
            catch { }
            finally { Themes.Night = night; Themes.Cover = cover; Themes.Apply(config); }
            return made;
        }

        /// <summary>Fabrique les images une à une, quand l'ordinateur souffle, pour que la galerie reste fluide.</summary>
        void ShootAll(List<Tuple<Image, Boards.Def>> todo, int width)
        {
            int turn = ++galTurn;
            if (still) { foreach (var t in todo.Take(12)) t.Item1.Source = BoardShot(t.Item2, width); return; }
            int at = 0;
            Action next = null;
            next = () =>
            {
                if (turn != galTurn || at >= todo.Count || overlay.Visibility != Visibility.Visible) return;
                var t = todo[at++];
                t.Item1.Source = BoardShot(t.Item2, width);
                Dispatcher.BeginInvoke(next, DispatcherPriority.ApplicationIdle);
            };
            Dispatcher.BeginInvoke(next, DispatcherPriority.ApplicationIdle);
        }

        Border GalleryCard()
        {
            overlay.Children.Clear();
            var card = Ui.Card(null);
            card.Margin = new Thickness(44, 34, 44, 34); card.Padding = new Thickness(24, 20, 16, 16); card.Background = Ui.Raised; card.MaxWidth = 1330;
            overlay.Children.Add(card);
            overlay.Visibility = Visibility.Visible;
            return card;
        }

        public void ShowGallery(string family = null)
        {
            if (family != null) galFamily = family;
            var card = GalleryCard();
            var dock = new DockPanel();
            var head = new StackPanel { Margin = new Thickness(0, 0, 8, 8) };
            var top = new DockPanel();
            var close = Ui.TextButton("Fermer", () => overlay.Visibility = Visibility.Collapsed, false);
            DockPanel.SetDock(close, Dock.Right); top.Children.Add(close);
            top.Children.Add(Ui.Label("Tableaux tout prêts", 21, Ui.Text, FontWeights.SemiBold));
            head.Children.Add(top);
            Explain(head, Boards.All.Length + " tableaux, remplis ici avec des exemples. « Ajouter » ouvre un nouvel onglet sans toucher aux tiens ; tout se déplace et se change ensuite avec « Organiser ».");
            var fams = new WrapPanel();
            foreach (var f in new[] { "" }.Concat(Models.Families))
            {
                string fam = f;
                int n = Boards.All.Count(d => fam.Length == 0 || d.Family == fam);
                fams.Children.Add(Chip((fam.Length == 0 ? "Tous" : fam) + "  " + n, () => ShowGallery(fam), fam == galFamily));
            }
            head.Children.Add(fams);
            var note = Note();
            head.Children.Add(note);
            DockPanel.SetDock(head, Dock.Top); dock.Children.Add(head);

            var grid = new WrapPanel();
            var todo = new List<Tuple<Image, Boards.Def>>();
            foreach (var x in GalleryList())
            {
                var d = x;
                var sp = new StackPanel { Width = 384 };
                var pic = new Image { Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
                var frame = new Border { Height = 206, CornerRadius = new CornerRadius(8), Background = Ui.Track, ClipToBounds = true, Cursor = Cursors.Hand, Child = pic, ToolTip = "Voir en grand" };
                frame.MouseLeftButtonUp += (s, e) => { e.Handled = true; ShowBoardBig(d); };
                sp.Children.Add(frame);
                sp.Children.Add(Ui.Label(d.Name, 14.5, Ui.Text, FontWeights.SemiBold));
                ((FrameworkElement)sp.Children[1]).Margin = new Thickness(2, 9, 0, 1);
                sp.Children.Add(new TextBlock { Text = d.Tip, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12, Height = 34, Margin = new Thickness(2, 0, 0, 8) });
                sp.Children.Add(GalleryButtons(d, note));
                grid.Children.Add(new Border { Background = Ui.Hover, CornerRadius = new CornerRadius(12), Padding = new Thickness(9, 9, 9, 3), Margin = new Thickness(0, 0, 10, 10), Child = sp });
                todo.Add(Tuple.Create(pic, d));
            }
            dock.Children.Add(new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
            card.Child = dock;
            ShootAll(todo, 576);
        }

        List<Boards.Def> GalleryList() { return Boards.All.Where(d => galFamily.Length == 0 || d.Family == galFamily).ToList(); }

        WrapPanel GalleryButtons(Boards.Def d, TextBlock note)
        {
            var row = new WrapPanel();
            row.Children.Add(Chip("Ajouter", () => TakeBoard(d, true, note), true, "Dans un nouvel onglet : tes dispositions ne bougent pas"));
            row.Children.Add(ConfirmChip("Remplacer « " + Short(Pages.Name(config, layoutKey), 14) + " »", "Remplacer ? Reclique", () => TakeBoard(d, false, note), "Prend la place de la disposition ouverte. « Annuler », dans « Organiser », la remet"));
            return row;
        }

        static string Short(string s, int max) { return s.Length > max ? s.Substring(0, max - 1) + "…" : s; }

        /// <summary>Un tableau en grand, avec le précédent et le suivant.</summary>
        void ShowBoardBig(Boards.Def d)
        {
            var list = GalleryList();
            int at = Math.Max(0, list.FindIndex(x => x.Name == d.Name));
            var card = GalleryCard();
            var dock = new DockPanel { Margin = new Thickness(0, 0, 8, 0) };
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var nav = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            nav.Children.Add(Chip("‹ Précédent", () => ShowBoardBig(list[(at + list.Count - 1) % list.Count]), false));
            nav.Children.Add(Chip("Suivant ›", () => ShowBoardBig(list[(at + 1) % list.Count]), false));
            nav.Children.Add(Chip("Revenir à la galerie", () => ShowGallery(), false));
            DockPanel.SetDock(nav, Dock.Right); top.Children.Add(nav);
            var names = new StackPanel();
            names.Children.Add(Ui.Label(d.Name, 21, Ui.Text, FontWeights.SemiBold));
            names.Children.Add(new TextBlock { Text = d.Tip, Foreground = Ui.Dim, FontSize = 13, TextWrapping = TextWrapping.Wrap });
            top.Children.Add(names);
            DockPanel.SetDock(top, Dock.Top); dock.Children.Add(top);
            var foot = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            var note = Note();
            foot.Children.Add(GalleryButtons(d, note)); foot.Children.Add(note);
            DockPanel.SetDock(foot, Dock.Bottom); dock.Children.Add(foot);
            var pic = new Image { Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
            dock.Children.Add(pic);
            card.Child = dock;
            ShootAll(new List<Tuple<Image, Boards.Def>> { Tuple.Create(pic, d) }, 1280);
        }

        /// <summary>Prend un tableau de la galerie, avec ses couleurs : dans un nouvel onglet, ou à la place de celui qui est ouvert.</summary>
        public void TakeBoard(Boards.Def d, bool add, TextBlock note)
        {
            if (add && config.Pages.Count >= Pages.Max)
            {
                if (note != null) Say(note, "Seize dispositions de plus au maximum : supprimes-en une d'abord.", true);
                return;
            }
            galTurn++;
            overlay.Visibility = Visibility.Collapsed;
            if (add) AddPage(Boards.Make(d.Name), d.Name, d.Theme);
            else PutBoard(Boards.Make(d.Name), "« " + d.Name + " » est en place. « Annuler », plus bas, remet ton tableau d'avant.", d.Theme);
        }

        /// <summary>Pour les tests : combien de dispositions en plus de la principale.</summary>
        public int Dispositions80 { get { return config.Pages.Count; } }

        // ---------------------------------------------------------------- le thème d'une seule disposition

        /// <summary>Le thème de la disposition affichée, s'il y en a un à elle.</summary>
        void PageTheme()
        {
            string t = Pages.ThemeOf(config, layoutKey);
            if (t == config.PageTheme) return;
            config.PageTheme = t;
            ApplyTheme();
        }

        void SetPageTheme(string theme)
        {
            Pages.SetTheme(config, layoutKey, theme);
            SaveConfig(); PageTheme();
        }
    }
}
