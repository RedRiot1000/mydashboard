using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace MyDashboard
{
    /// <summary>Les notes d'une version à l'écran : le résumé d'abord, puis les changements par genre, et le détail pour ceux que ça intéresse.</summary>
    public static class NotesView
    {
        /// <summary>Un texte avec ses **mots en gras** et ses `bouts de code`.</summary>
        public static TextBlock Rich(string text, double size, string color, string strong = "Text")
        {
            var t = Ui.Text("", size, FontWeights.Normal, color, new Thickness(0));
            t.LineHeight = Math.Round(size * 1.5);
            foreach (var part in Regex.Split(text ?? "", @"(\*\*.+?\*\*|`[^`]+`)"))
            {
                if (part.Length == 0) continue;
                if (part.StartsWith("**") && part.Length > 4)
                {
                    var b = new Run(part.Substring(2, part.Length - 4)) { FontWeight = FontWeights.SemiBold };
                    b.SetResourceReference(TextElement.ForegroundProperty, strong);
                    t.Inlines.Add(b);
                }
                else if (part.StartsWith("`") && part.Length > 2) t.Inlines.Add(new Run(part.Substring(1, part.Length - 2)) { FontFamily = new FontFamily("Consolas") });
                else t.Inlines.Add(new Run(part));
            }
            return t;
        }

        static Color Tint(string section)
        {
            string s = section.ToLowerInvariant();
            if (s.StartsWith("nouv")) return Color.FromRgb(0x2F, 0xD8, 0xA0);
            if (s.StartsWith("corr")) return Color.FromRgb(0xFF, 0xA2, 0x4A);
            if (s.StartsWith("bon") || s.StartsWith("à savoir")) return Color.FromRgb(0xA8, 0xAF, 0xC6);
            return Color.FromRgb(0x7C, 0x9B, 0xFF);
        }

        static UIElement Section(string name)
        {
            var c = Tint(name);
            var pill = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(9, 2, 9, 3), Margin = new Thickness(0, 10, 0, 8), HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Color.FromArgb(0x26, c.R, c.G, c.B)) };
            pill.Child = new TextBlock { Text = name, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(c) };
            return pill;
        }

        static UIElement Line(NoteLine n)
        {
            var g = new Grid { Margin = new Thickness((n.Level - 1) * 20, 0, 0, n.Level == 1 ? 7 : 5) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            bool main = n.Level == 1;
            var dot = new Border { Width = main ? 6 : 5, Height = main ? 6 : 5, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, main ? 7 : 6.5, 0, 0) };
            dot.SetResourceReference(Border.BackgroundProperty, main ? "AccentLight" : "FaintText");
            g.Children.Add(dot);
            var t = Rich(n.Text, main ? 13 : 12.5, "SubText");
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            return g;
        }

        /// <summary>Le corps des notes. « summary » : avec la phrase de résumé. Le détail est replié, sauf si « open ».</summary>
        public static StackPanel Body(Release r, bool summary, bool open)
        {
            var sp = new StackPanel();
            if (summary && r.Summary.Length > 0)
            {
                var s = Rich(r.Summary, 14, "Text");
                s.Margin = new Thickness(0, 0, 0, 10);
                sp.Children.Add(s);
            }
            var host = new StackPanel();
            sp.Children.Add(host);
            Action<bool> fill = all =>
            {
                host.Children.Clear();
                foreach (var n in r.Lines) if (n.Level == 0) host.Children.Add(Section(n.Text)); else if (n.Level == 1 || all) host.Children.Add(Line(n));
            };
            fill(open);
            if (r.Lines.Any(n => n.Level > 1))
            {
                bool shown = open;
                var more = new Button { Content = open ? "Cacher le détail" : "Voir le détail", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 4), FontSize = 12.5 };
                more.SetResourceReference(FrameworkElement.StyleProperty, "Link");
                more.SetResourceReference(Control.ForegroundProperty, "AccentLight");
                more.Click += (s, e) => { shown = !shown; fill(shown); more.Content = shown ? "Cacher le détail" : "Voir le détail"; };
                sp.Children.Add(more);
            }
            return sp;
        }

        /// <summary>Une version dans l'historique : son titre et son résumé ; un clic ouvre le reste.</summary>
        public static UIElement Row(Release r, bool open)
        {
            var box = new StackPanel();
            var head = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand };
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var words = new StackPanel();
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(Ui.Text("Version " + r.Name, 14, FontWeights.SemiBold, "Text", new Thickness(0)));
            if (r.Date.Length > 0) { var d = Ui.Text("  ·  " + r.Date, 12.5, FontWeights.Normal, "FaintText", new Thickness(0)); d.VerticalAlignment = VerticalAlignment.Center; line.Children.Add(d); }
            if (r.Name == AppInfo.Version)
            {
                var pill = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 2, 8, 3), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                pill.SetResourceReference(Border.BackgroundProperty, "AccentSoft");
                pill.Child = Ui.Text("installée", 11, FontWeights.SemiBold, "Text", new Thickness(0));
                line.Children.Add(pill);
            }
            words.Children.Add(line);
            var sum = Rich(r.Short, 13, "SubText", "SubText"); sum.Margin = new Thickness(0, 4, 0, 0);
            words.Children.Add(sum);
            head.Children.Add(words);
            var arrow = new TextBlock { Text = "›", FontSize = 20, Width = 24, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Top, RenderTransformOrigin = new Point(.5, .56) };
            arrow.SetResourceReference(TextBlock.ForegroundProperty, "FaintText");
            var turn = new RotateTransform(open ? 90 : 0); arrow.RenderTransform = turn;
            Grid.SetColumn(arrow, 1); head.Children.Add(arrow);
            box.Children.Add(head);
            var body = new Border { Margin = new Thickness(0, 8, 0, 0), Visibility = open ? Visibility.Visible : Visibility.Collapsed };
            if (open) body.Child = Body(r, false, false);
            box.Children.Add(body);
            head.MouseLeftButtonUp += (s, e) =>
            {
                bool show = body.Visibility != Visibility.Visible;
                if (show && body.Child == null) body.Child = Body(r, false, false);
                body.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                turn.Angle = show ? 90 : 0;
            };
            return box;
        }
    }
}
