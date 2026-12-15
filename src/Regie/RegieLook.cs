using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyDashboard.RegieApp
{
    /// <summary>L'apparence d'un widget : fond, cadre, logo. Réglages communs à tous les widgets (clés « lk… »).</summary>
    public static partial class Look
    {
        public static readonly string[] Named = { "bleu|Bleu", "vert|Vert", "rouge|Rouge", "orange|Orange", "violet|Violet", "rose|Rose", "gris|Gris", "noir|Noir", "blanc|Blanc", "discord|Bleu Discord", "spotify|Vert Spotify" };

        /// <summary>Un code couleur « #RRGGBB », « RRGGBB » ou « #RGB ». Faux si ce n'en est pas un.</summary>
        public static bool Hex(string s, out Color c)
        {
            c = Colors.Transparent;
            var t = (s ?? "").Trim().TrimStart('#');
            if (t.Length == 3) t = "" + t[0] + t[0] + t[1] + t[1] + t[2] + t[2];
            if (t.Length != 6) return false;
            int v;
            if (!int.TryParse(t, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out v)) return false;
            c = Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
            return true;
        }

        public static bool NamedColor(string name, out Color c)
        {
            c = Colors.Transparent;
            switch (name)
            {
                case "bleu": c = Color.FromRgb(0x2B, 0x5F, 0xC7); return true;
                case "vert": c = Color.FromRgb(0x1F, 0x8A, 0x4C); return true;
                case "rouge": c = Color.FromRgb(0xB8, 0x32, 0x35); return true;
                case "orange": c = Color.FromRgb(0xC0, 0x74, 0x12); return true;
                case "violet": c = Color.FromRgb(0x6C, 0x4A, 0xD0); return true;
                case "rose": c = Color.FromRgb(0xC2, 0x3F, 0x8E); return true;
                case "gris": c = Color.FromRgb(0x3A, 0x42, 0x52); return true;
                case "noir": c = Color.FromRgb(0x08, 0x09, 0x0E); return true;
                case "blanc": c = Color.FromRgb(0xF2, 0xF4, 0xF8); return true;
                case "discord": c = Color.FromRgb(0x58, 0x65, 0xF2); return true;
                case "spotify": c = Color.FromRgb(0x1D, 0xB9, 0x54); return true;
            }
            return false;
        }

        /// <summary>La couleur choisie : le code précis passe avant le nom. Faux si rien n'est choisi (ou si c'est incompris).</summary>
        public static bool Pick(string name, string hex, out Color c)
        {
            if (Hex(hex, out c)) return true;
            return NamedColor(name, out c);
        }

        static OptDef O(string key, string label, string type, string hint = null, params string[] choices) { return new OptDef { Key = key, Label = label, Type = type, Hint = hint, Choices = choices }; }

        /// <summary>Les réglages d'apparence d'un genre de widget.</summary>
        public static List<OptDef> Options(string kind)
        {
            var l = new List<OptDef>();
            bool act = kind == Widgets.Act, logo = kind == Widgets.Logo;
            if (act)
            {
                l.Add(O("coulx", "Couleur précise du bouton", "text", "Code couleur, par exemple #5865F2. Vide : la couleur choisie plus haut."));
                l.Add(O("lkfond", "Fond", "choice", null, "|D'origine", "0|Transparent"));
            }
            else
            {
                l.Add(O("lkfond", "Fond", "choice", null, new[] { "|D'origine", "0|Transparent" }.Concat(Named).ToArray()));
                l.Add(O("lkfondx", "Fond : couleur précise", "text", "Code couleur, par exemple #1DB954. Passe avant le choix du dessus."));
            }
            l.Add(O("lkcadre", "Cadre", "choice", null, new[] { "|D'origine", "0|Aucun" }.Concat(Named).ToArray()));
            l.Add(O("lkcadrex", "Cadre : couleur précise", "text", "Code couleur, par exemple #5865F2."));
            l.Add(O("lkep", "Épaisseur du cadre", "choice", null, Ep.Choices));
            l.Add(O("lklogo", logo ? "Logo" : "Petit logo dans un coin", "choice", null, logo
                ? new[] { "discord|Discord", "spotify|Spotify", "steam|Steam", "fichier|Image ou programme au choix" }
                : new[] { "|Aucun", "discord|Discord", "spotify|Spotify", "steam|Steam", "fichier|Image ou programme au choix" }));
            l.Add(O("lklogof", "Logo au choix", "file", "Une image (PNG, JPG, ICO) ou un programme (.exe) : son icône est utilisée."));
            if (!logo)
            {
                l.Add(O("lkpos", "Coin du logo", "choice", null, "|En haut à droite", "hg|En haut à gauche", "bd|En bas à droite", "bg|En bas à gauche"));
                l.Add(O("lktaille", "Taille du logo", "choice", null, "|Normale", "p|Petite", "g|Grande"));
            }
            l.AddRange(More());
            l.AddRange(Extra2());
            return l;
        }

        public static bool IsLookKey(string key) { return key != null && (key.StartsWith("lk") || key == "coulx"); }

        // ---------------------------------------------------------------- logos

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, uint[] ids, uint count, uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>();

        /// <summary>Où est le programme d'un logo connu (null si introuvable).</summary>
        static string FindExe(string name)
        {
            try
            {
                foreach (var p in Process.GetProcessesByName(name))
                {
                    try { var f = p.MainModule.FileName; if (File.Exists(f)) return f; } catch { } finally { p.Dispose(); }
                }
            }
            catch { }
            try
            {
                if (name == "discord")
                {
                    var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Discord");
                    if (Directory.Exists(root))
                        foreach (var d in Directory.GetDirectories(root, "app-*").OrderByDescending(x => x))
                            if (File.Exists(Path.Combine(d, "Discord.exe"))) return Path.Combine(d, "Discord.exe");
                }
                if (name == "spotify")
                {
                    var f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Spotify", "Spotify.exe");
                    if (File.Exists(f)) return f;
                }
                if (name == "steam")
                {
                    var f = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamExe", null) as string;
                    if (!string.IsNullOrEmpty(f) && File.Exists(f)) return f;
                }
            }
            catch { }
            return null;
        }

        static ImageSource FromFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".exe" || ext == ".dll" || ext == ".lnk")
            {
                var icons = new IntPtr[1];
                try
                {
                    if (ext != ".lnk" && PrivateExtractIcons(path, 0, 128, 128, icons, new uint[1], 1, 0) > 0 && icons[0] != IntPtr.Zero)
                    {
                        var src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icons[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        src.Freeze();
                        return src;
                    }
                }
                catch { }
                finally { if (icons[0] != IntPtr.Zero) DestroyIcon(icons[0]); }
                try
                {
                    using (var ico = System.Drawing.Icon.ExtractAssociatedIcon(path))
                    {
                        var src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        src.Freeze();
                        return src;
                    }
                }
                catch { return null; }
            }
            if (new FileInfo(path).Length > 40 * 1024 * 1024) return null;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 256;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }

        /// <summary>L'image d'un logo (null si rien n'a été trouvé : le widget affiche alors une pastille avec une lettre).</summary>
        public static ImageSource Source(string logo, string file)
        {
            string key = logo + "|" + (logo == "fichier" ? file : "");
            ImageSource s;
            lock (cache) if (cache.TryGetValue(key, out s)) return s;
            try { s = FromFile(logo == "fichier" ? file : FindExe(logo)); } catch { s = null; }
            lock (cache) if (s != null || logo == "fichier") cache[key] = s;
            return s;
        }

        /// <summary>Le logo, ou à défaut une pastille de la couleur de la marque avec son initiale.</summary>
        public static FrameworkElement View(string logo, string file)
        {
            var src = Source(logo, file);
            if (src != null) return new Image { Source = src, Stretch = Stretch.Uniform };
            Color c;
            if (!NamedColor(logo, out c)) c = Color.FromRgb(0x3A, 0x42, 0x52);
            string letter = logo == "discord" ? "D" : logo == "spotify" ? "S" : logo == "steam" ? "St" : "?";
            return new Viewbox
            {
                Stretch = Stretch.Uniform,
                Child = new Border
                {
                    Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Background = new SolidColorBrush(c),
                    Child = new TextBlock { Text = letter, Foreground = Brushes.White, FontWeight = FontWeights.Bold, FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                }
            };
        }
    }

    public partial class RegieBoard
    {
        /// <summary>Widget « Logo » : un logo seul, à poser entre les widgets. Sans fond ni cadre, sauf si on en choisit.</summary>
        Widget BuildLogo(BlockPlace b)
        {
            string logo = Widgets.Get(b, "lklogo", "discord");
            var view = Look.View(logo, Widgets.Get(b, "lklogof"));
            view.Margin = new Thickness(4);
            var box = new Border { Background = Brushes.Transparent, BorderBrush = Ui.PanelLine, BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(12), Child = view, ClipToBounds = true };
            return new Widget { Place = b, View = box };
        }

        /// <summary>Widget « Musique en cours » : titre, artiste, avancement et boutons, chacun affichable ou non.</summary>
        static ImageSource demoCover;

        /// <summary>Une fausse pochette pour l'éditeur : deux ronds sur un dégradé.</summary>
        static ImageSource DemoCover()
        {
            if (demoCover != null) return demoCover;
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(new LinearGradientBrush(Color.FromRgb(0xC2, 0x3F, 0x8E), Color.FromRgb(0x2B, 0x5F, 0xC7), 45), null, new RectangleGeometry(new Rect(0, 0, 100, 100))));
            g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(0x90, 0x08, 0x09, 0x0E)), null, new EllipseGeometry(new Point(50, 50), 32, 32)));
            g.Children.Add(new GeometryDrawing(Brushes.White, null, new EllipseGeometry(new Point(50, 50), 7, 7)));
            demoCover = new DrawingImage(g);
            demoCover.Freeze();
            return demoCover;
        }

        Widget BuildNowPlaying(BlockPlace b)
        {
            bool showArtist = Widgets.Get(b, "art") != "0", showBar = Widgets.Get(b, "barre") != "0", showTime = Widgets.Get(b, "temps") != "0";
            bool showKeys = Widgets.Get(b, "btn") == "1", showApp = Widgets.Get(b, "app") == "1", left = Widgets.Get(b, "al") == "g";
            string src = Widgets.Get(b, "src");
            Color barColor;
            if (!Look.Pick(Widgets.Get(b, "cb"), Widgets.Get(b, "cbx"), out barColor)) barColor = Color.FromRgb(0x1D, 0xB9, 0x54);
            var align = left ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            var talign = left ? TextAlignment.Left : TextAlignment.Center;

            var title = new TextBlock { Foreground = Ui.Text, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = align, TextAlignment = talign };
            var artist = new TextBlock { Foreground = Ui.Dim, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = align, TextAlignment = talign, Margin = new Thickness(0, 1, 0, 0) };
            var app = new TextBlock { Foreground = Ui.Faint, HorizontalAlignment = align, Margin = new Thickness(0, 1, 0, 0) };
            var fill = new Border { Background = new SolidColorBrush(barColor), CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            var track = new Grid { Height = 6, Margin = new Thickness(0, 8, 0, 0) };
            track.Children.Add(new Border { Background = Ui.Track, CornerRadius = new CornerRadius(3) });
            track.Children.Add(fill);
            var t1 = new TextBlock { Foreground = Ui.Faint, HorizontalAlignment = HorizontalAlignment.Left };
            var t2 = new TextBlock { Foreground = Ui.Faint, HorizontalAlignment = HorizontalAlignment.Right };
            var times = new Grid { Margin = new Thickness(0, 3, 0, 0) };
            times.Children.Add(t1); times.Children.Add(t2);
            var keys = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = align, Margin = new Thickness(0, 6, 0, 0) };
            var glyphs = new List<TextBlock>();
            foreach (var kv in new[] { new KeyValuePair<string, byte>("", VkPrev), new KeyValuePair<string, byte>("", VkPlay), new KeyValuePair<string, byte>("", VkNext) })
            {
                byte vk = kv.Value;
                var gl = Ui.Glyph(kv.Key, 14, Ui.Text);
                glyphs.Add(gl);
                var bt = Ui.Button(gl, () => { if (!still) { try { MediaKey(vk); } catch { } } }, Ui.Hover, Ui.Track, 8);
                bt.Padding = new Thickness(10, 5, 10, 5); bt.Margin = new Thickness(0, 0, 5, 0);
                keys.Children.Add(bt);
            }

            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(title);
            if (showArtist) sp.Children.Add(artist);
            if (showApp) sp.Children.Add(app);
            if (showBar) sp.Children.Add(track);
            if (showTime) sp.Children.Add(times);
            if (showKeys) sp.Children.Add(keys);
            bool wantCover = Widgets.Get(b, "poch") != "0";
            var cover = new Border { CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            var both = new DockPanel();
            DockPanel.SetDock(cover, Dock.Left);
            both.Children.Add(cover); both.Children.Add(sp);
            var box = Shell_(both, 12);
            ImageSource art = null;
            Action placeCover = () =>
            {
                double side = Math.Min(box.ActualHeight - 24, box.ActualWidth * 0.36);
                bool on = wantCover && art != null && side >= 34 && box.ActualWidth >= 170;
                cover.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                if (on) cover.Width = cover.Height = side;
            };
            Action<ImageSource> setCover = img =>
            {
                if (ReferenceEquals(img, art)) return;
                art = img;
                cover.Background = img == null ? null : new ImageBrush(img) { Stretch = Stretch.UniformToFill };
                placeCover();
            };

            double ratio = 0;
            Action bar = () => { fill.Width = Math.Max(0, track.ActualWidth * Math.Max(0, Math.Min(1, ratio))); };
            box.SizeChanged += (s, e) =>
            {
                int rows = 1 + (showArtist ? 1 : 0) + (showApp ? 1 : 0) + (showBar ? 1 : 0) + (showTime ? 1 : 0) + (showKeys ? 2 : 0);
                double h = Math.Max(10, box.ActualHeight - 24);
                placeCover();
                double wide = box.ActualWidth - (cover.Visibility == Visibility.Visible ? cover.Width + 12 : 0);
                double f = Math.Max(11, Math.Min(30, Math.Min(h / (rows * 1.25), wide / 13)));
                title.FontSize = f; artist.FontSize = Math.Max(10, f * 0.78); app.FontSize = Math.Max(9, f * 0.6);
                t1.FontSize = t2.FontSize = Math.Max(9, f * 0.6);
                track.Height = Math.Max(4, f * 0.3);
                foreach (var gl in glyphs) gl.FontSize = Math.Max(12, f * 0.85);
                bar();
            };
            track.SizeChanged += (s, e) => bar();

            Action<string, string, string, long, long> show = (ti, ar, ap, pos, dur) =>
            {
                title.Text = ti; artist.Text = ar; app.Text = ap;
                artist.Visibility = ar.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                app.Visibility = ap.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                bool timed = dur > 0;
                track.Visibility = timed ? Visibility.Visible : Visibility.Collapsed;
                times.Visibility = timed ? Visibility.Visible : Visibility.Collapsed;
                ratio = timed ? pos / (double)dur : 0;
                t1.Text = MediaWatch.Clock(pos); t2.Text = MediaWatch.Clock(dur);
                bar();
            };
            var w = new Widget { Place = b, View = box };
            w.Tick = () =>
            {
                if (still) return;
                MediaWatch.Want();
                var s = MediaWatch.Pick(MediaWatch.Latest(), src);
                if (s == null) { show(src == "spotify" ? "Spotify ne joue rien" : "Rien ne joue", "", "", 0, 0); title.Foreground = Ui.Faint; setCover(null); return; }
                setCover(MediaWatch.Cover(s));
                title.Foreground = s.Playing ? Ui.Text : Ui.Dim;
                show(s.Title, s.Artist, (s.Playing ? "" : "En pause  ·  ") + MediaWatch.AppName(s.App), s.PositionNow(DateTime.Now), s.DurMs);
            };
            w.Demo = () => { setCover(DemoCover()); title.Foreground = Ui.Text; show("Stressed Out", "Twenty One Pilots", "Spotify", 83000, 202000); };
            return w;
        }
    }
}
