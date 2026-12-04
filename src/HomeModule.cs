using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MyDashboard
{
    /// <summary>Page d'accueil : une tuile par module.</summary>
    public class HomeModule : Module
    {
        public override string Id { get { return "home"; } }
        public override string Title { get { return "Accueil"; } }
        public override string Blurb { get { return "Tous tes outils au même endroit."; } }
        public override string Glyph { get { return ""; } }
        public override Color[] Colors { get { return Modules.Brand; } }

        StackPanel root;
        TextBlock hello, date;
        WrapPanel tiles;
        Border news = new Border();

        protected override FrameworkElement Build()
        {
            root = new StackPanel { Margin = new Thickness(44, 40, 44, 36) };
            hello = Ui.Text("", 30, FontWeights.Bold, "Text", new Thickness(0));
            date = Ui.Text("", 13.5, FontWeights.Normal, "SubText", new Thickness(2, 4, 0, 30));
            root.Children.Add(hello);
            root.Children.Add(date);
            // colonne étoile plafonnée : la carte prend la largeur des tuiles, alignée à gauche
            var newsHost = new Grid();
            newsHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 852 });
            newsHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            newsHost.Children.Add(news);
            root.Children.Add(newsHost);
            root.Children.Add(Ui.Text("TES OUTILS", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(2, 0, 0, 12)));
            tiles = new WrapPanel();
            root.Children.Add(tiles);
            return new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        }

        public override void OnShown()
        {
            var now = DateTime.Now;
            hello.Text = now.Hour < 5 ? "Bonne nuit" : now.Hour < 18 ? "Salut" : "Bonsoir";
            var fr = new CultureInfo("fr-FR");
            var d = now.ToString("dddd d MMMM", fr);
            date.Text = char.ToUpper(d[0]) + d.Substring(1) + "  ·  tous tes outils au même endroit";

            ShowNews();

            tiles.Children.Clear();
            foreach (var m in Shell.Current.VisibleModules.Where(x => x.Id != Id))
                tiles.Children.Add(Tile(m));
            if (tiles.Children.Count == 0)
                tiles.Children.Add(Ui.Text("Tous les modules sont masqués. Va dans Réglages pour en réafficher.", 13, FontWeights.Normal, "SubText", new Thickness(2, 0, 0, 0)));
        }

        /// <summary>Carte « Nouveautés » tant que l'utilisateur n'a pas lu ce que la mise à jour a apporté.</summary>
        void ShowNews()
        {
            var settings = Shell.Current.Settings;
            var unseen = Changelog.Unseen(settings);
            news.Child = null;
            news.Visibility = unseen.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (unseen.Count == 0) return;

            var sp = new StackPanel();
            var head = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            Grid.SetColumn(btns, 1);
            var all = Ui.Button("Ghost", Ui.IconLabel("\uE81C", "Tout l'historique"), () => Shell.Current.Navigate("settings"));
            all.Padding = new Thickness(12, 7, 12, 8); all.FontSize = 12.5;
            var ok = Ui.Button("Primary", Ui.IconLabel("\uE73E", "Compris"), () => { Changelog.MarkSeen(settings); ShowNews(); });
            ok.Padding = new Thickness(14, 7, 14, 8); ok.FontSize = 12.5; ok.Margin = new Thickness(8, 0, 0, 0);
            btns.Children.Add(all);
            btns.Children.Add(ok);
            head.Children.Add(btns);

            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            var star = Ui.GlyphTile("\uE735", 34, 15, 11);
            star.Margin = new Thickness(0, 0, 12, 0);
            titleRow.Children.Add(star);
            var tt = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            var title = Ui.Text("MyDashboard est passé en version " + AppInfo.Version, 16, FontWeights.SemiBold, "Text", new Thickness(0));
            title.TextWrapping = TextWrapping.Wrap;
            tt.Children.Add(title);
            tt.Children.Add(Ui.Text("Voici ce qui a changé", 12, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)));
            titleRow.Children.Add(tt);
            head.Children.Add(titleRow);
            sp.Children.Add(head);

            foreach (var r in unseen)
            {
                if (unseen.Count > 1)
                    sp.Children.Add(Ui.Text("Version " + r.Name + (r.Date.Length > 0 ? "  ·  " + r.Date : ""), 12, FontWeights.SemiBold, "SubText", new Thickness(0, 6, 0, 4)));
                foreach (var it in r.Items) sp.Children.Add(Bullet(it));
            }

            news.Child = sp;
            news.Padding = new Thickness(22, 18, 22, 16);
            news.Margin = new Thickness(0, 0, 16, 28);
            news.HorizontalAlignment = HorizontalAlignment.Stretch;
            news.CornerRadius = new CornerRadius(18);
            news.BorderThickness = new Thickness(1);
            news.SetResourceReference(Border.BorderBrushProperty, "AccentSolid");
            news.Background = new SolidColorBrush(Color.FromArgb(0x10, 255, 255, 255));
        }

        /// <summary>Une ligne à puce (aussi utilisée par l'historique des Réglages).</summary>
        public static UIElement Bullet(string text)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var dot = new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 7, 0, 0) };
            dot.SetResourceReference(Border.BackgroundProperty, "AccentLight");
            g.Children.Add(dot);
            var t = Ui.Text(text, 13, FontWeights.Normal, "SubText", new Thickness(0));
            t.TextWrapping = TextWrapping.Wrap;
            t.LineHeight = 19;
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            return g;
        }

        UIElement Tile(Module m)
        {
            var sp = new StackPanel();
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
            if (!m.Ready)
            {
                var soon = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 2, 8, 3), VerticalAlignment = VerticalAlignment.Top, Background = new SolidColorBrush(Color.FromArgb(0x1C, 255, 255, 255)) };
                soon.Child = Ui.Text("Bientôt", 11, FontWeights.SemiBold, "SubText", new Thickness(0));
                DockPanel.SetDock(soon, Dock.Right);
                top.Children.Add(soon);
            }
            var tile = Ui.GlyphTile(m.Glyph, 46, 20, 14, m.Colors);
            tile.HorizontalAlignment = HorizontalAlignment.Left;
            top.Children.Add(tile);
            sp.Children.Add(top);
            sp.Children.Add(Ui.Text(m.Title, 16, FontWeights.SemiBold, "Text", new Thickness(0, 0, 0, 5)));
            var blurb = Ui.Text(m.Blurb, 12.5, FontWeights.Normal, "SubText", new Thickness(0));
            blurb.LineHeight = 18;
            sp.Children.Add(blurb);

            var normal = new SolidColorBrush(Color.FromArgb(0x0B, 255, 255, 255));
            var hover = new SolidColorBrush(Color.FromArgb(0x16, 255, 255, 255));
            var card = new Border
            {
                Child = sp, Width = 268, MinHeight = 172, Margin = new Thickness(0, 0, 16, 16), Padding = new Thickness(20, 18, 20, 18),
                CornerRadius = new CornerRadius(18), Background = normal, BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)), Cursor = Cursors.Hand,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1),
                Opacity = m.Ready ? 1 : 0.78,
            };
            var edge = new SolidColorBrush(Ui.Alpha(m.Colors[1], 0x88));
            card.MouseEnter += (s, e) => { card.Background = hover; card.BorderBrush = edge; Zoom(card, 1.025); };
            card.MouseLeave += (s, e) => { card.Background = normal; card.BorderBrush = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)); Zoom(card, 1); };
            card.MouseLeftButtonUp += (s, e) => Shell.Current.Navigate(m.Id);
            return card;
        }

        static void Zoom(UIElement e, double to)
        {
            var st = (ScaleTransform)e.RenderTransform;
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(160)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }
    }
}
