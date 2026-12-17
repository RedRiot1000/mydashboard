using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace MyDashboard
{
    /// <summary>Petits constructeurs d'interface partagés par les modules (UI écrite en code).</summary>
    public static class Ui
    {
        public static Brush Res(string key) { return (Brush)Application.Current.FindResource(key); }

        public static LinearGradientBrush Gradient(Color[] c)
        {
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            g.GradientStops.Add(new GradientStop(c[0], 0));
            g.GradientStops.Add(new GradientStop(c[1], 0.5));
            g.GradientStops.Add(new GradientStop(c[2], 1));
            g.Freeze();
            return g;
        }

        public static TextBlock Text(string text, double size, FontWeight weight, string colorKey, Thickness margin, TextAlignment align = TextAlignment.Left)
        {
            var t = new TextBlock { Text = text, FontSize = size, FontWeight = weight, Margin = margin, TextAlignment = align, TextWrapping = TextWrapping.Wrap };
            if (colorKey != null) t.SetResourceReference(TextBlock.ForegroundProperty, colorKey);
            return t;
        }

        public static TextBlock Icon(string glyph, double size, string colorKey = null)
        {
            var t = new TextBlock { Text = glyph, FontSize = size, VerticalAlignment = VerticalAlignment.Center };
            t.SetResourceReference(TextBlock.FontFamilyProperty, "Glyph");
            if (colorKey != null) t.SetResourceReference(TextBlock.ForegroundProperty, colorKey);
            return t;
        }

        /// <summary>Carré arrondi en dégradé avec une icône blanche (couleurs du module affiché, ou fixées).</summary>
        public static Border GlyphTile(string glyph, double size, double glyphSize, double radius, Color[] colors = null)
        {
            var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(radius) };
            if (colors != null && Skin.Paint(b, colors, size)) { }
            else if (colors != null)
            {
                b.Background = Gradient(colors);
                b.Effect = new DropShadowEffect { Color = colors[1], BlurRadius = size * 0.45, ShadowDepth = 0, Opacity = 0.55 };
            }
            else
            {
                b.SetResourceReference(Border.BackgroundProperty, "Accent");
                var fx = new DropShadowEffect { BlurRadius = size * 0.45, ShadowDepth = 0, Opacity = 0.55 };
                fx.Color = Color.FromRgb(0x63, 0x66, 0xF1);
                b.Effect = fx;
            }
            var ic = Icon(glyph, glyphSize);
            ic.Foreground = Brushes.White;
            ic.HorizontalAlignment = HorizontalAlignment.Center;
            b.Child = ic;
            return b;
        }

        public static Border Card(UIElement child, Thickness padding)
        {
            var b = new Border { Child = child, Padding = padding };
            b.SetResourceReference(FrameworkElement.StyleProperty, "CardBox");
            return b;
        }

        /// <summary>Contenu de bouton : icône + texte.</summary>
        public static StackPanel IconLabel(string glyph, string text)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Icon(glyph, 13);
            ic.Margin = new Thickness(0, 1, 8, 0);
            sp.Children.Add(ic);
            sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            return sp;
        }

        public static Button Button(string styleKey, object content, Action click)
        {
            var b = new Button { Content = content };
            b.SetResourceReference(FrameworkElement.StyleProperty, styleKey);
            if (click != null) b.Click += (s, e) => click();
            return b;
        }

        public static CheckBox Toggle(string text, bool on, Action<bool> changed)
        {
            var c = new CheckBox { Content = text, IsChecked = on };
            c.SetResourceReference(FrameworkElement.StyleProperty, "Toggle");
            c.Checked += (s, e) => changed(true);
            c.Unchecked += (s, e) => changed(false);
            return c;
        }

        public static Color Lighten(Color c, double k)
        {
            return Color.FromRgb((byte)(c.R + (255 - c.R) * k), (byte)(c.G + (255 - c.G) * k), (byte)(c.B + (255 - c.B) * k));
        }

        public static Color Alpha(Color c, byte a) { return Color.FromArgb(a, c.R, c.G, c.B); }
    }
}
