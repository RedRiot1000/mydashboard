using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace MyDashboard.RegieApp
{
    /// <summary>Couleurs et petites briques d'interface construites en code.</summary>
    public static class Ui
    {
        public static readonly Color BgColor = Rgb(0x0C, 0x0F, 0x16);
        public static readonly Brush Bg = new SolidColorBrush(BgColor);
        public static readonly Brush Panel = new SolidColorBrush(Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF));   // comme les cartes de MyDashboard
        public static readonly Brush PanelLine = new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF));
        public static readonly Brush Hover = new SolidColorBrush(Rgb(0x1E, 0x25, 0x33));
        public static readonly Brush Track = new SolidColorBrush(Rgb(0x23, 0x2A, 0x38));
        public static readonly Brush Text = new SolidColorBrush(Rgb(0xE6, 0xE9, 0xEF));
        public static readonly Brush Dim = new SolidColorBrush(Rgb(0x8A, 0x93, 0xA6));
        public static readonly Brush Faint = new SolidColorBrush(Rgb(0x5A, 0x63, 0x76));
        public static readonly Brush Accent = new SolidColorBrush(Rgb(0x6C, 0x72, 0xF7));
        public static readonly Brush AccentHover = new SolidColorBrush(Rgb(0x83, 0x88, 0xFF));
        public static readonly Brush Raised = new SolidColorBrush(Rgb(0x16, 0x1A, 0x27));   // panneaux et fenêtres posés sur le tableau
        public static readonly Brush AccentFill = new LinearGradientBrush(Rgb(0x58, 0x65, 0xF2), Rgb(0x9B, 0x6C, 0xFF), 0);
        public static readonly Brush Green = new SolidColorBrush(Rgb(0x3B, 0xC4, 0x6A));
        public static readonly Brush Red = new SolidColorBrush(Rgb(0xEF, 0x48, 0x4B));
        public static readonly FontFamily Font = new FontFamily("Segoe UI Variable Text, Segoe UI");
        public static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        static readonly Brush[] AvatarColors =
        {
            new SolidColorBrush(Rgb(0x58, 0x65, 0xF2)), new SolidColorBrush(Rgb(0x3B, 0xA5, 0x5D)), new SolidColorBrush(Rgb(0xFA, 0xA6, 0x1A)),
            new SolidColorBrush(Rgb(0xEB, 0x45, 0x9E)), new SolidColorBrush(Rgb(0x00, 0xA8, 0xC6)), new SolidColorBrush(Rgb(0x9B, 0x6C, 0xFF)),
        };

        public static Color Rgb(byte r, byte g, byte b) { return Color.FromRgb(r, g, b); }

        public static TextBlock Label(string text, double size, Brush color, FontWeight weight)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = color, FontWeight = weight, FontFamily = Font, TextTrimming = TextTrimming.CharacterEllipsis };
        }

        public static TextBlock Glyph(string code, double size, Brush color)
        {
            return new TextBlock { Text = code, FontFamily = Icons, FontSize = size, Foreground = color, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        }

        public static TextBlock SectionTitle(string text)
        {
            var t = Label(text, 11.5, Dim, FontWeights.SemiBold);
            t.Margin = new Thickness(0, 0, 0, 12);
            return t;
        }

        public static Border Card(UIElement child)
        {
            return new Border { Background = Panel, BorderBrush = PanelLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(16), Child = child };
        }

        /// <summary>Bouton plat (Border) avec survol et clic.</summary>
        /// <summary>Animations arrêtées dans les réglages de la Régie.</summary>
        public static bool Calm;

        public static Border Button(UIElement content, Action click, Brush normal, Brush hover, double radius)
        {
            var b = new Border { Background = normal, CornerRadius = new CornerRadius(radius), Child = content, Cursor = Cursors.Hand };
            b.MouseEnter += (s, e) => b.Background = hover;
            b.MouseLeave += (s, e) => { b.Background = normal; MyDashboard.Anim.Press(b, false); };
            b.MouseLeftButtonDown += (s, e) => { e.Handled = true; if (!Calm) MyDashboard.Anim.Press(b, true); };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; MyDashboard.Anim.Press(b, false); if (click != null) click(); };
            return b;
        }

        public static Border TextButton(string text, Action click, bool primary)
        {
            var t = Label(text, 13, primary ? Brushes.White : Text, FontWeights.SemiBold);
            t.Margin = new Thickness(16, 8, 16, 8);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            return Button(t, click, primary ? Accent : Hover, primary ? AccentHover : Track, 8);
        }

        public static Border IconButton(string glyph, Action click, string tooltip)
        {
            var g = Glyph(glyph, 13, Dim);
            var b = Button(g, click, Brushes.Transparent, Hover, 8);
            b.Width = 36; b.Height = 32;
            b.ToolTip = tooltip;
            return b;
        }

        /// <summary>Avatar rond : initiale colorée, remplacée par l'image dès qu'elle est chargée.</summary>
        public static Grid Avatar(string name, string url, double size, out Ellipse ring)
        {
            var g = new Grid { Width = size + 6, Height = size + 6 };
            int h = 0; foreach (char c in name ?? "") h = h * 31 + c;
            var baseCircle = new Ellipse { Width = size, Height = size, Fill = AvatarColors[Math.Abs(h) % AvatarColors.Length] };
            var initial = Label(string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpperInvariant(), size * 0.42, Brushes.White, FontWeights.SemiBold);
            initial.HorizontalAlignment = HorizontalAlignment.Center; initial.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(baseCircle);
            g.Children.Add(initial);
            if (!string.IsNullOrEmpty(url))
            {
                try
                {
                    var img = new BitmapImage();
                    img.BeginInit();
                    img.UriSource = new Uri(url);
                    img.DecodePixelWidth = (int)(size * 2);
                    img.CacheOption = BitmapCacheOption.OnLoad;
                    img.EndInit();
                    var pic = new Ellipse { Width = size, Height = size, Fill = new ImageBrush(img) { Stretch = Stretch.UniformToFill } };
                    pic.Opacity = img.IsDownloading ? 0 : 1;
                    img.DownloadCompleted += (s, e) => pic.Opacity = 1;
                    g.Children.Add(pic);
                }
                catch { }
            }
            ring = new Ellipse { Width = size + 6, Height = size + 6, Stroke = Green, StrokeThickness = 2.5, Opacity = 0 };
            g.Children.Add(ring);
            return g;
        }
    }

    /// <summary>Barre de volume : clic/glisser pour régler, molette ±2 %, petite jauge de niveau en dessous.</summary>
    public class VolumeBar : Grid
    {
        readonly Border track, fill, meter;
        readonly Ellipse knob;
        double value, peak;
        bool muted;
        public bool Dragging { get; private set; }
        public event Action<double> ValueChanged;

        public VolumeBar()
        {
            Height = 20;
            Background = Brushes.Transparent; // zone cliquable
            Cursor = Cursors.Hand;
            track = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Ui.Track, VerticalAlignment = VerticalAlignment.Center };
            fill = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Ui.AccentFill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            meter = new Border { Height = 2, CornerRadius = new CornerRadius(1), Background = Ui.Green, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Opacity = 0.85 };
            knob = new Ellipse { Width = 14, Height = 14, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            Children.Add(track); Children.Add(fill); Children.Add(meter); Children.Add(knob);
            SizeChanged += (s, e) => Layout();

            MouseLeftButtonDown += (s, e) => { Dragging = true; CaptureMouse(); SetFromMouse(e.GetPosition(this).X); e.Handled = true; };
            MouseMove += (s, e) => { if (Dragging) SetFromMouse(e.GetPosition(this).X); };
            MouseLeftButtonUp += (s, e) => { Dragging = false; ReleaseMouseCapture(); };
            LostMouseCapture += (s, e) => Dragging = false;
            MouseWheel += (s, e) => { SetValue(value + (e.Delta > 0 ? 0.02 : -0.02), true); e.Handled = true; };
        }

        /// <summary>Posée sur une carte colorée : blanc sur rail sombre, l'accent du thème s'y verrait mal.</summary>
        public void OnColor()
        {
            track.Background = new SolidColorBrush(Color.FromArgb(0x60, 0, 0, 0));
            fill.Background = Brushes.White; meter.Background = new SolidColorBrush(Color.FromArgb(0xB0, 255, 255, 255));
            knob.Stroke = new SolidColorBrush(Color.FromArgb(0x50, 0, 0, 0)); knob.StrokeThickness = 1;
        }

        public void Wheel(int delta) { SetValue(value + (delta > 0 ? 0.02 : -0.02), true); }

        void SetFromMouse(double x)
        {
            double w = Math.Max(1, ActualWidth - 14);
            SetValue((x - 7) / w, true);
        }

        public double Value { get { return value; } set { SetValue(value, false); } }

        void SetValue(double v, bool fromUser)
        {
            v = Math.Max(0, Math.Min(1, Math.Round(v, 2)));
            if (Math.Abs(v - value) < 0.0001 && !fromUser) return;
            value = v;
            Layout();
            if (fromUser) { var h = ValueChanged; if (h != null) h(v); }
        }

        public bool Muted
        {
            get { return muted; }
            set { muted = value; fill.Opacity = muted ? 0.25 : 1; knob.Opacity = muted ? 0.5 : 1; }
        }

        public double Peak
        {
            set
            {
                // descente douce de la jauge
                peak = value > peak ? value : peak * 0.85 + value * 0.15;
                meter.Width = Math.Max(0, (ActualWidth - 14) * Math.Min(1, peak) * (muted ? 0 : 1));
            }
        }

        void Layout()
        {
            double w = Math.Max(0, ActualWidth - 14);
            fill.Width = 7 + w * value;
            knob.Margin = new Thickness(w * value, 0, 0, 0);
            meter.Margin = new Thickness(7, 0, 0, 0);
        }
    }
}
