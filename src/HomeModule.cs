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

        protected override FrameworkElement Build()
        {
            root = new StackPanel { Margin = new Thickness(44, 40, 44, 36) };
            hello = Ui.Text("", 30, FontWeights.Bold, "Text", new Thickness(0));
            date = Ui.Text("", 13.5, FontWeights.Normal, "SubText", new Thickness(2, 4, 0, 30));
            root.Children.Add(hello);
            root.Children.Add(date);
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

            tiles.Children.Clear();
            foreach (var m in Shell.Current.VisibleModules.Where(x => x.Id != Id))
                tiles.Children.Add(Tile(m));
            if (tiles.Children.Count == 0)
                tiles.Children.Add(Ui.Text("Tous les modules sont masqués. Va dans Réglages pour en réafficher.", 13, FontWeights.Normal, "SubText", new Thickness(2, 0, 0, 0)));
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
