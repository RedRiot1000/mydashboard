using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MyDashboard.RegieApp
{
    /// <summary>Un style gardé par l'utilisateur : fond, cadre, texte, effets (voir Look.Copy).</summary>
    public class LookPreset
    {
        public string Name = "", Kind = "";
        public Dictionary<string, string> Opt = new Dictionary<string, string>();
    }

    /// <summary>L'apparence, suite : ce qui se copie, les formes, les styles tout prêts. « fond » et « cadre » sont des réglages communs,
    /// rangés sous d'autres noms selon le genre (un bouton a sa couleur à lui).</summary>
    public static partial class Look
    {
        public static readonly string[] PartFond = { "fond", "lkgrad", "lkdir", "lkfimg", "lkfaj", "lkop", "lkgrad3", "lkmotif", "lkmotc", "lkmott", "lkfiltre", "lkvoile", "lkret", "lkaura", "lkaurc", "lkaurc2" }, PartCadre = { "cadre", "lkep", "lktrait", "lkcoin", "lkforme", "lkdouble", "lkcadre2" },
                                        PartTexte = { "lktxt", "lktxt2", "lkpol", "lkgras", "lkto", "lkacc" }, PartEffet = { "lkombre", "lkluc", "lkrel", "lkanim", "lkvie", "lkvis", "lkincl", "lkmarge" };
        public static readonly string[] AllKeys = PartFond.Concat(PartCadre).Concat(PartTexte).Concat(PartEffet).ToArray();

        public static string[] Part(string name)
        {
            return name == "fond" ? PartFond : name == "cadre" ? PartCadre : name == "texte" ? PartTexte : name == "effets" ? PartEffet : AllKeys;
        }

        public static string Code(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        static string Stored(BlockPlace b, string name, string hex)
        {
            Color c;
            if (Hex(Widgets.Get(b, hex), out c)) return Code(c);
            string n = Widgets.Get(b, name);
            return n == "0" ? "0" : NamedColor(n, out c) ? Code(c) : "";
        }

        /// <summary>Un réglage d'apparence : « » d'origine, « 0 » aucun, sinon sa valeur (une couleur est toujours un code).</summary>
        public static string Value(BlockPlace b, string key)
        {
            bool act = Blocks.KindOf(b.Id) == Widgets.Act;
            if (key == "fond")
            {
                string own = act ? Stored(b, "coul", "coulx") : "";
                return own.Length > 0 ? own : Stored(b, "lkfond", act ? "" : "lkfondx");
            }
            return key == "cadre" ? Stored(b, "lkcadre", "lkcadrex") : Widgets.Get(b, key);
        }

        public static void Set(BlockPlace b, string key, string val)
        {
            if (b.Opt == null) b.Opt = new Dictionary<string, string>();
            val = val ?? "";
            bool act = Blocks.KindOf(b.Id) == Widgets.Act;
            string name = key, hex = null;
            if (key == "fond") { b.Opt.Remove("coul"); b.Opt.Remove("coulx"); name = "lkfond"; hex = act ? "coulx" : "lkfondx"; }
            if (key == "cadre") { name = "lkcadre"; hex = "lkcadrex"; }
            b.Opt.Remove(name);
            if (hex != null) b.Opt.Remove(hex);
            if (val.Length > 0) b.Opt[hex != null && val != "0" ? hex : name] = val;
        }

        /// <summary>Ce qui se copie d'un élément à l'autre : fond, cadre, texte, effets. Pas le logo ni le titre, qui disent ce qu'il est.</summary>
        public static Dictionary<string, string> Copy(BlockPlace b)
        {
            var d = new Dictionary<string, string>();
            foreach (var k in AllKeys) { string v = Value(b, k); if (v.Length > 0) d[k] = v; }
            return d;
        }

        /// <summary>Remplace l'apparence par celle copiée (rien de copié = allure d'origine), en entier ou une partie : fond, cadre, texte, effets.</summary>
        public static void Paste(BlockPlace b, Dictionary<string, string> look, string part = "")
        {
            foreach (var k in Part(part)) { string v; Set(b, k, look.TryGetValue(k, out v) ? v : ""); }
        }

        public static bool IsColor(string key) { return key == "cbx" || key == "lkaurc" || key == "lkaurc2" || key == "lktxt2" || key == "coulx" || key == "lkfondx" || key == "lkcadrex" || key == "lkgrad" || key == "lktxt" || key == "lkluc" || key == "lkgrad3" || key == "lkmotc" || key == "lkcadre2" || key == "lkacc" || key == "lktitc"; }

        /// <summary>L'élément a-t-il besoin d'un fond dessiné (couleur, image, forme, ombre…) ?</summary>
        public static bool Plated(BlockPlace b)
        {
            string k = Blocks.KindOf(b.Id);
            return k == Widgets.Cadre || k == Widgets.Forme || k == Widgets.Image || PartFond.Concat(PartCadre).Concat(PartEffet).Any(x => x != "lkvie" && Value(b, x).Length > 0);
        }

        /// <summary>La couleur du texte : celle choisie, sinon un texte sombre quand le fond choisi est clair.</summary>
        public static bool TextColor(BlockPlace b, out Color c)
        {
            if (Hex(Widgets.Get(b, "lktxt"), out c)) return true;
            Color f;
            if (!Hex(Value(b, "fond"), out f) || Themes.Light(f) < 0.6 || Opacity(b) < 0.5) return false;
            c = Color.FromRgb(0x15, 0x18, 0x1F);
            return true;
        }

        /// <summary>Un fond franchement coloré (vert, bleu, orange…) : les textes gris y deviennent illisibles.</summary>
        public static bool Vivid(BlockPlace b)
        {
            Color f;
            return Hex(Value(b, "fond"), out f) && Themes.Light(f) >= 0.2 && Themes.Light(f) < 0.6 && Opacity(b) >= 0.5;
        }

        public static double Opacity(BlockPlace b) { int n; return int.TryParse(Widgets.Get(b, "lkop"), out n) ? Math.Max(5, Math.Min(100, n)) / 100.0 : 1; }

        public static readonly string[] Fonts = { "|D'origine", "Bahnschrift|Bahnschrift", "Impact|Impact", "Arial Black|Arial Black", "Trebuchet MS|Trebuchet", "Georgia|Georgia", "Consolas|Consolas", "Courier New|Machine à écrire", "Comic Sans MS|Comic", "Segoe Print|Feutre", "Segoe Script|Manuscrite",
            "Calibri|Calibri", "Verdana|Verdana", "Candara|Candara", "Cambria|Cambria", "Times New Roman|Times", "Palatino Linotype|Palatino", "Gabriola|Gabriola", "Ink Free|Encre", "MV Boli|Marqueur", "Lucida Console|Console", "Cascadia Mono|Cascadia", "Sitka Banner|Sitka" };
        public static readonly string[] Boxes = { "|Rectangle", "cercle|Cercle", "rond|Ovale", "hexagone|Hexagone", "biseau|Coins coupés", "bulle|Bulle", "ecusson|Écusson", "fleche|Flèche", "losange|Losange", "onglet|Onglet", "ticket|Ticket", "ruban|Ruban", "penche|Penché", "trapeze|Trapèze", "nuage|Nuage", "coeur|Cœur", "etoile|Étoile" };
        public static readonly string[] Shapes = { "rond|Rond", "rect|Rectangle", "ligne|Ligne", "triangle|Triangle", "losange|Losange", "hexagone|Hexagone", "biseau|Coins coupés", "etoile|Étoile", "coeur|Cœur", "fleche|Flèche", "bulle|Bulle", "ecusson|Écusson", "eclair|Éclair", "croix|Croix",
            "lune|Lune", "soleil|Soleil", "nuage|Nuage", "goutte|Goutte", "flamme|Flamme", "scintille|Scintillement", "couronne|Couronne", "engrenage|Engrenage", "cible|Cible", "anneau|Anneau", "maison|Maison", "coche|Coche",
            "chevron|Chevron", "fleche2|Double flèche", "ruban|Ruban", "penche|Penché", "trapeze|Trapèze", "pentagone|Pentagone", "ticket|Ticket" };

        static OptDef Ch(string key, string label, params string[] choices) { return O(key, label, "choice", null, choices); }
        public static readonly OptDef Ep = Ch("lkep", "Épaisseur", "|Fine", "2|Moyenne", "3|Épaisse", "5|Très épaisse", "9|Énorme"), Trait = Ch("lktrait", "Trait", "|Plein", "t|Tirets", "p|Points"),
            Coin = Ch("lkcoin", "Coins", "|D'origine", "0|Droits", "6|Un peu ronds", "22|Ronds", "99|Pilule"), Dir = Ch("lkdir", "Sens du dégradé", "|En biais", "h|Gauche à droite", "v|Haut en bas", "r|Du centre"),
            Fit = Ch("lkfaj", "Image", "|Remplir", "e|Entière", "x|Étirée", "m|Mosaïque"), Op = Ch("lkop", "Opacité du fond", "|100 %", "85|85 %", "65|65 %", "45|45 %", "25|25 %", "10|10 %"),
            Gras = Ch("lkgras", "Style", "|D'origine", "n|Normal", "1|Gras", "i|Italique", "gi|Gras italique"), Ombre = Ch("lkombre", "Effet", "|Aucun", "1|Ombre douce", "2|Ombre forte", "n|Lueur", "nd|Lueur douce", "nf|Lueur forte"),
            TitrePos = Ch("lktitp", "Place du titre", "|À gauche", "c|Au centre", "d|À droite", "b|En bas à gauche", "bc|En bas au centre", "bd|En bas à droite"), Forme = O("lkforme", "Forme", "choice", null, Boxes), Police = O("lkpol", "Police", "choice", null, Fonts);

        /// <summary>Les réglages ajoutés à ceux d'origine : pour la fenêtre d'un widget rangé dans un groupe, et pour trier une disposition reçue.</summary>
        static IEnumerable<OptDef> More()
        {
            return new[] { O("lkgrad", "Dégradé vers", "text", "Code couleur."), Dir, O("lkfimg", "Image de fond", "file"), Fit, Op, Trait, Coin, Forme, O("lktxt", "Couleur du texte", "text", "Code couleur."), Police, Gras,
                           Ombre, O("lkluc", "Couleur de la lueur", "text", "Code couleur."), O("lktit", "Titre au-dessus", "text"), TitrePos };
        }

        // ---------------------------------------------------------------- styles tout prêts

        static LookPreset S(string name, params string[] kv)
        {
            var p = new LookPreset { Name = name };
            for (int i = 0; i + 1 < kv.Length; i += 2) p.Opt[kv[i]] = kv[i + 1];
            return p;
        }

        public static readonly List<LookPreset> Ready = MakeReady();

        static List<LookPreset> MakeReady() { var l = First(); AddStyles(l); return l; }

        static List<LookPreset> First() { return new List<LookPreset>
        {
            F("Sobres", "D'origine"), F("Sans carte", "Sans fond", "fond", "0", "cadre", "0"), F("Sobres", "Contour", "fond", "0", "cadre", "#F2F4F8", "lkep", "2"),
            F("Verre", "Verre", "fond", "#FFFFFF", "lkop", "10", "cadre", "0", "lkcoin", "22", "lktxt", "#F2F4F8", "lkrel", "g", "lkombre", "1"),
            F("Néons", "Néon bleu", "fond", "#0A1020", "cadre", "#3DA9FF", "lkep", "2", "lkombre", "n", "lkluc", "#3DA9FF", "lktxt", "#CFE9FF", "lkacc", "#3DA9FF"),
            F("Néons", "Néon rose", "fond", "#1A0A18", "cadre", "#FF5FD2", "lkep", "2", "lkombre", "n", "lkluc", "#FF5FD2", "lktxt", "#FFD9F4", "lkacc", "#FF5FD2"),
            F("Dégradés", "Coucher", "fond", "#FF7A45", "lkgrad", "#8E2B86", "cadre", "0", "lktxt", "#FFFFFF", "lkacc", "#FFE3B0"),
        }; }

        // ---------------------------------------------------------------- formes

        static readonly Dictionary<string, double[]> Points = new Dictionary<string, double[]>
        {
            { "triangle", new[] { .5, 0, 1, 1, 0, 1 } }, { "losange", new[] { .5, 0, 1, .5, .5, 1, 0, .5 } }, { "hexagone", new[] { .16, 0, .84, 0, 1, .5, .84, 1, .16, 1, 0, .5 } },
            { "fleche", new[] { 0, .24, .6, .24, .6, 0, 1, .5, .6, 1, .6, .76, 0, .76 } }, { "eclair", new[] { .58, 0, .1, .56, .44, .56, .34, 1, .9, .38, .54, .38 } },
            { "croix", new[] { .34, 0, .66, 0, .66, .34, 1, .34, 1, .66, .66, .66, .66, 1, .34, 1, .34, .66, 0, .66, 0, .34, .34, .34 } },
            { "etoile", new[] { .5, 0, .618, .363, 1, .382, .69, .6, .81, 1, .5, .764, .19, 1, .31, .6, 0, .382, .382, .363 } },
        };

        public static Geometry Shape(string name, Rect r, double radius)
        {
            if (name == "cercle") { double d = Math.Min(r.Width, r.Height); return new EllipseGeometry(new Point(r.X + r.Width / 2, r.Y + r.Height / 2), d / 2, d / 2); }
            double[] p;
            if (name == "biseau")
            {
                double cx = Math.Min(16, Math.Min(r.Width, r.Height) * 0.3) / Math.Max(1, r.Width), cy = Math.Min(16, Math.Min(r.Width, r.Height) * 0.3) / Math.Max(1, r.Height);
                return Poly(new[] { cx, 0, 1 - cx, 0, 1, cy, 1, 1 - cy, 1 - cx, 1, cx, 1, 0, 1 - cy, 0, cy }, r);
            }
            if (Points.TryGetValue(name ?? "", out p)) return Poly(p, r);
            var drawn = DrawnShape(name, r);
            if (drawn != null) return drawn;
            if (name == "rond") return new EllipseGeometry(r);
            if (name == "coeur") return Curves(r, .5, 1, new[] { .42, .88, 0, .62, 0, .3, 0, -.06, .4, -.08, .5, .2, .6, -.08, 1, -.06, 1, .3, 1, .62, .58, .88, .5, 1 });
            if (name == "ecusson") return Curves(r, .5, 1, new[] { .2, .9, 0, .7, 0, .42, 0, .28, 0, .18, 0, .1, .2, .1, .36, .08, .5, 0, .64, .08, .8, .1, 1, .1, 1, .18, 1, .28, 1, .42, 1, .7, .8, .9, .5, 1 });
            double cap = Math.Max(0, Math.Min(radius, Math.Min(r.Width, r.Height) / 2));
            if (name == "bulle")
            {
                double tail = Math.Min(18, r.Height * 0.2), left = r.X + Math.Min(26, r.Width * 0.2);
                var body = new Rect(r.X, r.Y, r.Width, Math.Max(1, r.Height - tail));
                var tip = new PathGeometry(new[] { new PathFigure(new Point(left, body.Bottom - 1), new PathSegment[] { new LineSegment(new Point(left - 4, r.Bottom), true), new LineSegment(new Point(left + tail * 1.4, body.Bottom - 1), true) }, true) });
                return Geometry.Combine(new RectangleGeometry(body, cap, cap), tip, GeometryCombineMode.Union, null);
            }
            return new RectangleGeometry(r, cap, cap);
        }

        static Geometry Poly(double[] p, Rect r)
        {
            var pts = new List<Point>();
            for (int i = 0; i + 1 < p.Length; i += 2) pts.Add(new Point(r.X + p[i] * r.Width, r.Y + p[i + 1] * r.Height));
            return new PathGeometry(new[] { new PathFigure(pts[0], new PathSegment[] { new PolyLineSegment(pts.Skip(1), true) }, true) });
        }

        static Geometry Curves(Rect r, double x, double y, double[] p)
        {
            var pts = new List<Point>();
            for (int i = 0; i + 1 < p.Length; i += 2) pts.Add(new Point(r.X + p[i] * r.Width, r.Y + p[i + 1] * r.Height));
            return new PathGeometry(new[] { new PathFigure(new Point(r.X + x * r.Width, r.Y + y * r.Height), new PathSegment[] { new PolyBezierSegment(pts, true) }, true) });
        }

        /// <summary>La place laissée au contenu pour qu'il ne sorte pas de la forme.</summary>
        public static Thickness Inset(string shape, double w, double h)
        {
            if (shape == "cercle") { double d = Math.Min(w, h) * .707; return new Thickness((w - d) / 2, (h - d) / 2, (w - d) / 2, (h - d) / 2); }
            var more = DrawnInset(shape, w, h);
            if (more != null) return more.Value;
            switch (shape)
            {
                case "rond": return new Thickness(w * .13, h * .13, w * .13, h * .13);
                case "losange": return new Thickness(w * .23, h * .23, w * .23, h * .23);
                case "hexagone": return new Thickness(w * .09, 0, w * .09, 0);
                case "triangle": return new Thickness(w * .24, h * .42, w * .24, h * .04);
                case "etoile": return new Thickness(w * .27, h * .32, w * .27, h * .28);
                case "coeur": return new Thickness(w * .15, h * .16, w * .15, h * .26);
                case "ecusson": return new Thickness(w * .06, h * .1, w * .06, h * .18);
                case "fleche": return new Thickness(w * .03, h * .25, w * .2, h * .25);
                case "bulle": return new Thickness(0, 0, 0, Math.Min(18, h * .2));
                case "croix": return new Thickness(w * .05, h * .34, w * .05, h * .34);
            }
            return new Thickness(0);
        }

        // ---------------------------------------------------------------- images

        static readonly Dictionary<string, ImageSource> pictures = new Dictionary<string, ImageSource>();

        /// <summary>Une image du PC, réduite à une taille d'écran (null si elle manque ou n'est pas lisible). Le fichier n'est pas gardé ouvert.</summary>
        public static ImageSource Picture(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                var info = new FileInfo(path);
                if (info.Length > 40 * 1024 * 1024) return null;
                string key = path + "|" + info.LastWriteTimeUtc.Ticks;
                ImageSource s;
                if (pictures.TryGetValue(key, out s)) return s;
                var ext = info.Extension.ToLowerInvariant();
                if (ext == ".exe" || ext == ".lnk" || ext == ".dll") s = FromFile(path);
                else
                {
                    int wide = BitmapDecoder.Create(new Uri(path), BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0].PixelWidth;
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    if (wide > 1920) bmp.DecodePixelWidth = 1920;
                    bmp.UriSource = new Uri(path);
                    bmp.EndInit();
                    bmp.Freeze();
                    s = bmp;
                }
                if (pictures.Count > 40) pictures.Clear();
                pictures[key] = s;
                return s;
            }
            catch { return null; }
        }

        /// <summary>Le dégradé d'un élément : deux ou trois couleurs.</summary>
        public static Brush Gradient(BlockPlace b, Color a, Color to)
        {
            var g = (GradientBrush)Gradient(a, to, Widgets.Get(b, "lkdir"));
            Color c3;
            if (Hex(Widgets.Get(b, "lkgrad3"), out c3)) { g.GradientStops[1].Offset = .5; g.GradientStops.Add(new GradientStop(c3, 1)); }
            return g;
        }

        public static Brush Gradient(Color a, Color b, string dir)
        {
            if (dir == "r") return new RadialGradientBrush(a, b) { RadiusX = .75, RadiusY = .75 };
            return new LinearGradientBrush(a, b, dir == "h" ? new Point(0, 0) : new Point(0, 0), dir == "h" ? new Point(1, 0) : dir == "v" ? new Point(0, 1) : new Point(1, 1));
        }

        /// <summary>Le pinceau d'une image. « natural » : mosaïque à une taille raisonnable.</summary>
        public static Brush ImageFill(ImageSource img, string fit)
        {
            var b = new ImageBrush(img) { Stretch = fit == "e" ? Stretch.Uniform : fit == "x" ? Stretch.Fill : Stretch.UniformToFill };
            if (fit == "m")
            {
                double w = Math.Min(140, img.Width), h = w * img.Height / Math.Max(1, img.Width);
                b.Stretch = Stretch.Fill; b.TileMode = TileMode.Tile; b.ViewportUnits = BrushMappingMode.Absolute; b.Viewport = new Rect(0, 0, w, Math.Max(4, h));
            }
            return b;
        }

        public static Effect Effects(BlockPlace b)
        {
            string e = Widgets.Get(b, "lkombre");
            if (e == "1") return new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = .5 };
            if (e == "2") return new DropShadowEffect { BlurRadius = 24, ShadowDepth = 7, Opacity = .85 };
            if (e != "n" && e != "nf" && e != "nd") return null;
            Color c;
            if (!Hex(Widgets.Get(b, "lkluc"), out c) && !Hex(Value(b, "cadre"), out c)) c = ((SolidColorBrush)Ui.Accent).Color;
            return new DropShadowEffect { Color = c, BlurRadius = e == "nf" ? 34 : e == "nd" ? 30 : 18, ShadowDepth = 0, Opacity = e == "nd" ? .5 : 1 };
        }
    }

    /// <summary>Le fond dessiné d'un élément : forme, couleur ou dégradé, image, trait, ombre. Le contenu du widget se pose dessus,
    /// donc l'ombre ne se recalcule pas à chaque seconde.</summary>
    public class LookPlate : FrameworkElement
    {
        readonly Brush fill, image, pattern, veil, gloss;
        readonly string aura;
        readonly Color auraA, auraB;
        readonly double auraOp = 1;
        readonly Pen pen, inner, bevel;
        readonly string parts, anim;
        public readonly string Shape;
        public readonly double Radius;
        readonly double turn;
        Brush state;

        /// <summary>Le fond d'un bouton allumé ou en alerte : il prend la forme du bouton. Null : son fond à lui.</summary>
        public void Show(Brush on) { if (ReferenceEquals(on, state)) return; state = on; InvalidateVisual(); }

        public LookPlate(BlockPlace b)
        {
            string kind = Blocks.KindOf(b.Id), fond = Look.Value(b, "fond"), cadre = Look.Value(b, "cadre"), ep = Widgets.Get(b, "lkep");
            bool frame = kind == Widgets.Cadre, shape = kind == Widgets.Forme, bare = shape || kind == Widgets.Logo || kind == Widgets.Image;
            IsHitTestVisible = false;
            Color c, c2;
            var pic = Look.Picture(Widgets.Get(b, kind == Widgets.Image ? "img" : "lkfimg"), Widgets.Get(b, "lkfiltre"));
            parts = Widgets.Get(b, "lkdouble"); anim = Widgets.Get(b, "lkanim");
            if (fond == "0") fill = null;
            else
            {
                bool own = Look.Hex(fond, out c);
                if (Look.Hex(Widgets.Get(b, "lkgrad"), out c2)) fill = Look.Gradient(b, own ? c : ((SolidColorBrush)Ui.Accent).Color, c2);
                else if (own) fill = new SolidColorBrush(c);
                else fill = shape ? (pic == null ? Ui.Accent : null) : frame || kind == Widgets.Logo || (kind == Widgets.Image && pic != null) ? null : kind == Widgets.Act ? Ui.Hover : Ui.Panel;
            }
            if (pic != null)
            {
                image = Look.ImageFill(pic, Widgets.Get(b, "lkfaj"));
                string flip = Widgets.Get(b, "lkret");
                if (flip.Length > 0) image.RelativeTransform = new ScaleTransform(flip == "h" ? -1 : 1, flip == "v" ? -1 : 1, .5, .5);
                int dark;
                if (int.TryParse(Widgets.Get(b, "lkvoile"), out dark)) veil = new SolidColorBrush(Color.FromArgb((byte)(Math.Max(0, Math.Min(100, dark)) * 2.55), 0, 0, 0));
            }
            pattern = Look.Pattern(Widgets.Get(b, "lkmotif"), Look.Hex(Widgets.Get(b, "lkmotc"), out c) ? c : Colors.White, Widgets.Get(b, "lkmott"));
            aura = Widgets.Get(b, "lkaura");
            auraA = Look.Hex(Widgets.Get(b, "lkaurc"), out c) ? c : ((SolidColorBrush)Ui.Accent).Color;
            auraB = Look.Hex(Widgets.Get(b, "lkaurc2"), out c) ? c : auraA;
            auraOp = Math.Max(.35, Look.Opacity(b));
            string rel = Widgets.Get(b, "lkrel");
            Color w0 = Color.FromArgb(0, 255, 255, 255), w1 = Color.FromArgb(0x78, 255, 255, 255), k1 = Color.FromArgb(0x90, 0, 0, 0);
            if (rel == "b") gloss = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(0x50, 255, 255, 255), 0), new GradientStop(Color.FromArgb(0x18, 255, 255, 255), .48), new GradientStop(w0, .5) }, 90);
            if (rel == "g")
            {
                // le verre : un reflet en biais, et un bord qui accroche la lumière en haut
                gloss = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(0x34, 255, 255, 255), 0), new GradientStop(Color.FromArgb(0x0C, 255, 255, 255), .42), new GradientStop(Color.FromArgb(0x02, 255, 255, 255), .6), new GradientStop(Color.FromArgb(0x14, 255, 255, 255), 1) }, 60);
                bevel = new Pen(new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(0xB0, 255, 255, 255), 0), new GradientStop(Color.FromArgb(0x18, 255, 255, 255), .45), new GradientStop(Color.FromArgb(0x50, 255, 255, 255), 1) }, 60), 1.2);
            }
            if (rel == "v") gloss = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), k1, 90);
            if (rel == "r" || rel == "c") bevel = new Pen(new LinearGradientBrush(rel == "r" ? w1 : k1, rel == "r" ? k1 : w1, 90), 3);
            double op = Look.Opacity(b);
            if (op < 1)
            {
                if (fill != null) { fill = fill.Clone(); fill.Opacity = op; }
                if (image != null) image.Opacity = op;
                if (pattern != null) pattern.Opacity *= op;
            }
            int n;
            double thick = int.TryParse(ep, out n) ? n : frame ? 2 : 1;
            Brush line = cadre == "0" ? null : Look.Hex(cadre, out c) ? new SolidColorBrush(c) : frame || (bare && ep.Length > 0) ? Ui.Accent : bare ? null : Ui.PanelLine;
            Shape = shape ? Widgets.Get(b, "f", "rond") : Widgets.Get(b, "lkforme");
            if (Shape == "ligne") { line = line ?? fill ?? Ui.Accent; thick = ep.Length > 0 ? Math.Max(3, thick * 2) : 3; }
            if (line != null && Look.Hex(Widgets.Get(b, "lkcadre2"), out c2)) line = new LinearGradientBrush(line is SolidColorBrush ? ((SolidColorBrush)line).Color : Colors.White, c2, 45);
            if (anim == "a")
            {
                // les couleurs tournent : sur le cadre s'il y en a un, sinon sur le fond
                if (line != null) line = line.CloneCurrentValue(); else if (fill != null) fill = fill.CloneCurrentValue();
            }
            if (line != null)
            {
                pen = new Pen(line, thick) { LineJoin = PenLineJoin.Round };
                if (parts == "1") inner = new Pen(line, Math.Max(1, thick / 2));
                string dash = Widgets.Get(b, "lktrait");
                if (anim == "t" && dash.Length == 0) dash = "t";
                if (dash == "t") pen.DashStyle = new DashStyle(new double[] { 4, 3 }, 0);
                if (dash == "p") { pen.DashStyle = new DashStyle(new double[] { 0, 2.2 }, 0); pen.DashCap = PenLineCap.Round; }
            }
            Radius = int.TryParse(Widgets.Get(b, "lkcoin"), out n) ? n : frame ? 16 : shape ? 6 : 12;
            if (shape && int.TryParse(Widgets.Get(b, "rot"), out n)) turn = n;
            Effect = Look.Effects(b);
        }

        /// <summary>Lance l'animation tant que l'élément est à l'écran. Quinze images par seconde : elle ne doit rien coûter au jeu.</summary>
        public void Live()
        {
            if (anim.Length == 0) return;
            Loaded += (s, e) => Run(true);
            Unloaded += (s, e) => Run(false);
        }

        void Run(bool on)
        {
            if (anim == "r" || anim == "c")
            {
                var a = new System.Windows.Media.Animation.DoubleAnimation(1, anim == "r" ? .55 : .15, TimeSpan.FromSeconds(anim == "r" ? 2.2 : .7)) { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever };
                System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(a, 15);
                BeginAnimation(OpacityProperty, on ? a : null);
            }
            if (anim == "t" && pen != null && !pen.DashStyle.IsFrozen && pen.DashStyle.Dashes.Count > 0)
            {
                var a = new System.Windows.Media.Animation.DoubleAnimation(0, -pen.DashStyle.Dashes.Sum(), TimeSpan.FromSeconds(1.2)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever };
                System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(a, 15);
                pen.DashStyle.BeginAnimation(DashStyle.OffsetProperty, on ? a : null);
            }
            if (anim != "a") return;
            var brush = pen != null ? pen.Brush : fill;
            Action<System.Windows.Media.Animation.Animatable, DependencyProperty, Color> turnHue = (target, prop, from) =>
            {
                if (target.IsFrozen) return;
                double h, s, v;
                Look.ToHsv(from, out h, out s, out v);
                var k = new System.Windows.Media.Animation.ColorAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(8), RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever };
                for (int i = 0; i <= 6; i++) k.KeyFrames.Add(new System.Windows.Media.Animation.LinearColorKeyFrame(Look.Hsv((h + i * 60) % 360, Math.Max(.6, s), Math.Max(.5, v)), System.Windows.Media.Animation.KeyTime.FromPercent(i / 6.0)));
                System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(k, 15);
                target.BeginAnimation(prop, on ? k : null);
            };
            var solid = brush as SolidColorBrush;
            if (solid != null) turnHue(solid, SolidColorBrush.ColorProperty, solid.Color);
            var grad = brush as GradientBrush;
            if (grad != null) foreach (var st in grad.GradientStops) turnHue(st, GradientStop.ColorProperty, st.Color);
        }

        static Rect In(Rect r, double by) { return new Rect(r.X + by, r.Y + by, Math.Max(1, r.Width - by * 2), Math.Max(1, r.Height - by * 2)); }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight, t = pen == null ? 0 : pen.Thickness;
            if (w < 2 || h < 2) return;
            bool side = turn == 90 || turn == 270;
            if (turn != 0) dc.PushTransform(new RotateTransform(turn, w / 2, h / 2));
            double rw = side ? h : w, rh = side ? w : h;
            var r = new Rect((w - rw) / 2 + t / 2, (h - rh) / 2 + t / 2, Math.Max(1, rw - t), Math.Max(1, rh - t));
            if (Shape == "ligne") dc.DrawLine(pen, new Point(r.Left, h / 2), new Point(r.Right, h / 2));
            else
            {
                var g = Look.Shape(Shape, r, Radius);
                if ((state ?? fill) != null) dc.DrawGeometry(state ?? fill, null, g);
                if (image != null && state == null) dc.DrawGeometry(image, null, g);
                if (veil != null && state == null) dc.DrawGeometry(veil, null, g);
                if (aura.Length > 0 && state == null) { dc.PushClip(g); dc.PushOpacity(auraOp); Look.DrawAura(dc, aura, r, auraA, auraB); dc.Pop(); dc.Pop(); }
                if (pattern != null) dc.DrawGeometry(pattern, null, g);
                if (gloss != null) dc.DrawGeometry(gloss, null, g);
                if (bevel != null) { double by = bevel.Thickness / 2 + t / 2; dc.DrawGeometry(null, bevel, Look.Shape(Shape, In(r, by), Math.Max(0, Radius - by))); }
                if (pen != null)
                {
                    double arm = Math.Min(26, Math.Min(rw, rh) * .3);
                    if (parts == "b") dc.DrawLine(pen, new Point(r.Left, r.Bottom), new Point(r.Right, r.Bottom));
                    else if (parts == "g") dc.DrawLine(pen, new Point(r.Left, r.Top), new Point(r.Left, r.Bottom));
                    else
                    {
                        if (parts == "c")
                        {
                            var corners = new GeometryGroup();
                            foreach (double cx in new[] { r.Left - t, r.Right + t - arm }) foreach (double cy in new[] { r.Top - t, r.Bottom + t - arm }) corners.Children.Add(new RectangleGeometry(new Rect(cx, cy, arm, arm)));
                            dc.PushClip(corners);
                        }
                        dc.DrawGeometry(null, pen, g);
                        if (parts == "c") dc.Pop();
                        if (inner != null) dc.DrawGeometry(null, inner, Look.Shape(Shape, In(r, t + 3), Math.Max(0, Radius - t - 3)));
                    }
                }
            }
            if (turn != 0) dc.Pop();
        }
    }

    public partial class RegieBoard
    {
        // ---------------------------------------------------------------- appliquer l'apparence

        /// <summary>Le côté du petit logo posé dans un coin, pour un widget de cette taille.</summary>
        static double LogoSize(BlockPlace b, double w, double h)
        {
            string size = Widgets.Get(b, "lktaille");
            return Math.Max(12, Math.Min(72, Math.Min(w, h) * (size == "p" ? 0.2 : size == "g" ? 0.42 : 0.3)));
        }

        /// <summary>Applique l'apparence choisie à un petit widget : fond dessiné derrière, titre, logo, couleur et police du texte.</summary>
        void ApplyLook(Widget w)
        {
            var b = w.Place;
            string kind = Blocks.KindOf(b.Id), logo = kind == Widgets.Logo ? "" : Widgets.Get(b, "lklogo"), title = Widgets.Get(b, "lktit");
            bool plated = Look.Plated(b);
            string soft = Widgets.Get(b, "lkto");
            int vis, tilt, pad;
            int.TryParse(Widgets.Get(b, "lkmarge"), out pad);
            bool lively = Widgets.Get(b, "lkvie").Length > 0;
            if (plated || lively || logo.Length > 0 || title.Length > 0 || soft.Length > 0)
            {
                var wrap = new Grid();
                var inner = w.View;
                var box = inner as Border;
                LookPlate plate = null;
                if (plated)
                {
                    plate = new LookPlate(b);
                    wrap.Children.Add(plate);
                    if (!still) plate.Live();
                    if (box != null)
                    {
                        if (kind != Widgets.Act) box.Background = Brushes.Transparent;
                        else
                        {
                            // le fond d'un bouton dit s'il est allumé : on le dessine dans sa forme
                            Action tick = w.Tick, demo = w.Demo;
                            Action move = () => { if (!ReferenceEquals(box.Background, Brushes.Transparent)) { plate.Show(box.Background); box.Background = Brushes.Transparent; } else plate.Show(null); };
                            if (tick != null) w.Tick = () => { tick(); move(); };
                            if (demo != null) w.Demo = () => { demo(); move(); };
                        }
                        box.BorderThickness = new Thickness(0);
                    }
                }
                wrap.Children.Add(inner);
                if (int.TryParse(Widgets.Get(b, "lkvis"), out vis)) wrap.Opacity = Math.Max(10, Math.Min(100, vis)) / 100.0;
                if (int.TryParse(Widgets.Get(b, "lkincl"), out tilt)) { wrap.RenderTransformOrigin = new Point(.5, .5); wrap.RenderTransform = new RotateTransform(Math.Max(-10, Math.Min(10, tilt))); }
                if (soft.Length > 0)
                {
                    Color glow;
                    if (!Look.TextColor(b, out glow)) glow = Colors.White;
                    inner.Effect = soft == "n" ? new DropShadowEffect { Color = glow, BlurRadius = 12, ShadowDepth = 0, Opacity = .9 } : new DropShadowEffect { Color = Colors.Black, BlurRadius = soft == "2" ? 5 : 4, ShadowDepth = soft == "2" ? 3 : 1.5, Opacity = soft == "2" ? 1 : .7 };
                }
                string tsize = Widgets.Get(b, "lktitt");
                double tfont = tsize == "p" ? 10.5 : tsize == "g" ? 17 : tsize == "gg" ? 24 : 12.5, top = title.Length > 0 ? tfont * 1.76 : 0;
                if (title.Length > 0)
                {
                    string at = Widgets.Get(b, "lktitp");
                    Color tc;
                    var t = Ui.Label(title, tfont, Look.Hex(Widgets.Get(b, "lktitc"), out tc) ? new SolidColorBrush(tc) : kind == Widgets.Cadre ? Ui.Text : Ui.Dim, FontWeights.SemiBold);
                    bool low = at.StartsWith("b");
                    at = at.TrimStart('b');
                    t.HorizontalAlignment = at == "c" ? HorizontalAlignment.Center : at == "d" ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                    t.VerticalAlignment = low ? VerticalAlignment.Bottom : VerticalAlignment.Top; t.Margin = new Thickness(12, low ? 0 : 6, 12, low ? 6 : 0); t.TextTrimming = TextTrimming.CharacterEllipsis; t.IsHitTestVisible = false;
                    wrap.Children.Add(t);
                }
                FrameworkElement badge = null;
                if (logo.Length > 0)
                {
                    badge = Look.View(logo, Widgets.Get(b, "lklogof"));
                    badge.IsHitTestVisible = false;
                    string pos = Widgets.Get(b, "lkpos");
                    badge.HorizontalAlignment = pos == "hg" || pos == "bg" ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                    badge.VerticalAlignment = pos == "bd" || pos == "bg" ? VerticalAlignment.Bottom : VerticalAlignment.Top;
                    badge.Margin = new Thickness(5); badge.Width = badge.Height = 18;
                    wrap.Children.Add(badge);
                }
                if (lively) Enliven(wrap, b, plate == null ? null : plate.Shape, plate == null ? 0 : plate.Radius);
                wrap.SizeChanged += (s, e) =>
                {
                    double least = Math.Min(wrap.ActualWidth, wrap.ActualHeight);
                    if (badge != null) badge.Width = badge.Height = LogoSize(b, wrap.ActualWidth, wrap.ActualHeight);
                    var m = plate == null ? new Thickness(0) : Look.Inset(plate.Shape, wrap.ActualWidth, wrap.ActualHeight);
                    bool under = Widgets.Get(b, "lktitp").StartsWith("b");
                    double more = Math.Min(pad, least * .3);
                    // un dessin ne touche pas les bords de sa carte
                    if (plate != null && kind != Widgets.Ciel && (inner is Face || w.Bare || (kind == Widgets.Morceau && Allure(b) == "vin")) && (Look.Value(b, "fond") != "0" || Look.Value(b, "cadre").Length > 1)) more += least * .08;
                    inner.Margin = new Thickness(m.Left + more, m.Top + more + (under ? 0 : top), m.Right + more, m.Bottom + more + (under ? top : 0));
                    if (box != null && plate != null) box.CornerRadius = new CornerRadius(Math.Max(0, Math.Min(plate.Radius, least / 2)));
                };
                w.View = wrap;
            }
            PaintText(w);
        }

        class TextLook { public Brush Main, Soft, Faint, Accent; public bool Dark; public FontFamily Font; public FontWeight? Weight; public FontStyle? Style; }

        /// <summary>Couleur, police et style du texte. Les widgets remettent leurs couleurs à chaque mise à jour : on repasse juste derrière.
        /// Seules les couleurs neutres changent : un ping rouge reste rouge.</summary>
        void PaintText(Widget w)
        {
            var b = w.Place;
            Color c;
            var t = new TextLook();
            if (Look.TextColor(b, out c))
            {
                t.Main = new SolidColorBrush(c); t.Dark = Themes.Light(c) < 0.45;
                t.Soft = new SolidColorBrush(Color.FromArgb(0xC8, c.R, c.G, c.B)); t.Faint = new SolidColorBrush(Color.FromArgb(0x90, c.R, c.G, c.B));
            }
            else if (Look.Vivid(b))
            {
                t.Soft = new SolidColorBrush(Color.FromArgb(0xE6, 255, 255, 255)); t.Faint = new SolidColorBrush(Color.FromArgb(0xC0, 255, 255, 255));
            }
            Color c2;
            if (Look.Hex(Widgets.Get(b, "lktxt2"), out c2))
            {
                if (t.Main == null) c = Colors.White;
                t.Main = new LinearGradientBrush(c, c2, new Point(0, 0), new Point(1, .6));
            }
            string font = Widgets.Get(b, "lkpol"), g = Widgets.Get(b, "lkgras");
            if (font.Length > 0 && Look.Fonts.Any(x => x.Split('|')[0] == font)) t.Font = new FontFamily(font + ", Segoe UI");
            if (g == "1" || g == "gi") t.Weight = FontWeights.Bold;
            if (g == "n" || g == "i") t.Weight = FontWeights.Normal;
            if (g == "i" || g == "gi") t.Style = FontStyles.Italic;
            if (Look.Hex(Widgets.Get(b, "lkacc"), out c)) t.Accent = new SolidColorBrush(c);
            if (t.Main == null && t.Soft == null && t.Font == null && t.Accent == null && g.Length == 0) return;
            var view = w.View;
            Action tick = w.Tick, demo = w.Demo;
            Action paint = () => Paint(view, t, false);
            w.Tick = () => { if (tick != null) tick(); paint(); };
            if (demo != null) w.Demo = () => { demo(); paint(); };
            paint();
        }

        static void Paint(DependencyObject o, TextLook t, bool onButton)
        {
            var tb = o as TextBlock;
            if (tb != null)
            {
                if (!(t.Dark && onButton))
                {
                    if (t.Main != null && ReferenceEquals(tb.Foreground, Ui.Text)) tb.Foreground = t.Main;
                    else if (t.Soft != null && ReferenceEquals(tb.Foreground, Ui.Dim)) tb.Foreground = t.Soft;
                    else if (t.Faint != null && ReferenceEquals(tb.Foreground, Ui.Faint)) tb.Foreground = t.Faint;
                }
                string f = tb.FontFamily == null ? "" : tb.FontFamily.Source ?? "";
                if (!f.Contains("MDL2") && !f.Contains("Icons"))
                {
                    if (t.Font != null) tb.FontFamily = t.Font;
                    if (t.Weight != null) tb.FontWeight = t.Weight.Value;
                    if (t.Style != null) tb.FontStyle = t.Style.Value;
                }
                return;
            }
            foreach (var child in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().ToList())
            {
                var box = child as Border;
                var curve = child as System.Windows.Shapes.Polyline;
                if (t.Accent != null)
                {
                    if (box != null && (ReferenceEquals(box.Background, Ui.Accent) || ReferenceEquals(box.Background, Ui.AccentFill))) box.Background = t.Accent;
                    if (curve != null && ReferenceEquals(curve.Stroke, Ui.Accent)) curve.Stroke = t.Accent;
                }
                var bg = box == null ? null : box.Background as SolidColorBrush;
                Paint(child, t, onButton || (box != null && box.Background != null && (bg == null || bg.Color.A > 0x40)));
            }
        }

        static readonly DependencyProperty[] CardProps = { Border.BackgroundProperty, Border.BorderBrushProperty, Border.BorderThicknessProperty, Border.CornerRadiusProperty, UIElement.EffectProperty };

        /// <summary>L'apparence d'un grand bloc : fond, cadre, coins et ombre de sa carte. Rien de choisi : sa carte d'origine.</summary>
        static void DressCard(Border card, BlockPlace b)
        {
            if (card == null || b == null) return;
            bool styled = Look.Plated(b);
            var first = card.Resources["carte-origine"] as object[];
            if (first == null)
            {
                if (!styled) return;
                card.Resources["carte-origine"] = first = CardProps.Select(p => card.ReadLocalValue(p)).ToArray();
            }
            for (int i = 0; i < CardProps.Length; i++) if (first[i] == DependencyProperty.UnsetValue) card.ClearValue(CardProps[i]); else card.SetValue(CardProps[i], first[i]);
            if (!styled) return;
            Color c, c2;
            string fond = Look.Value(b, "fond"), cadre = Look.Value(b, "cadre");
            var pic = Look.Picture(Widgets.Get(b, "lkfimg"), Widgets.Get(b, "lkfiltre"));
            bool own = Look.Hex(fond, out c);
            Brush fill = pic != null ? Look.ImageFill(pic, Widgets.Get(b, "lkfaj")) : Look.Hex(Widgets.Get(b, "lkgrad"), out c2) ? Look.Gradient(b, own ? c : ((SolidColorBrush)Ui.Accent).Color, c2)
                       : own ? new SolidColorBrush(c) : fond == "0" ? Brushes.Transparent.Clone() : null;
            if (fill != null) { fill.Opacity = Look.Opacity(b); card.Background = fill; }
            int n;
            if (cadre == "0") card.BorderThickness = new Thickness(0);
            else
            {
                if (Look.Hex(cadre, out c)) card.BorderBrush = new SolidColorBrush(c);
                if (int.TryParse(Widgets.Get(b, "lkep"), out n)) card.BorderThickness = new Thickness(n);
            }
            if (int.TryParse(Widgets.Get(b, "lkcoin"), out n)) card.CornerRadius = new CornerRadius(Math.Min(n, 40));
            card.Effect = Look.Effects(b);
        }

        // ---------------------------------------------------------------- les décors

        /// <summary>Une forme, avec un texte au milieu si on veut.</summary>
        Widget BuildShape(BlockPlace b)
        {
            string t = Widgets.Get(b, "nom");
            var box = new Border { Background = Brushes.Transparent, Padding = new Thickness(4) };
            string ico = Widgets.Get(b, "ico");
            if (Look.IsIcon(ico))
            {
                var both = new StackPanel();
                var g = Ui.Glyph(ico, 26, Ui.Text); g.HorizontalAlignment = HorizontalAlignment.Center;
                both.Children.Add(g);
                if (t.Length > 0) both.Children.Add(FreeText(b, t));
                box.Child = Fit(both, 8);
            }
            else if (t.Length > 0) box.Child = Fit(FreeText(b, t), TextScale(b));
            return new Widget { Place = b, View = box };
        }

        static double TextScale(BlockPlace b) { string size = Widgets.Get(b, "taille"); return size == "g" ? 6 : size == "p" ? 1.2 : 2.5; }

        static TextBlock FreeText(BlockPlace b, string t)
        {
            string al = Widgets.Get(b, "al");
            return new TextBlock
            {
                Text = t, Foreground = Ui.Text, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxWidth = 320,
                TextAlignment = al == "g" ? TextAlignment.Left : al == "d" ? TextAlignment.Right : TextAlignment.Center
            };
        }

        Widget BuildFrame(BlockPlace b) { return new Widget { Place = b, View = new Border { Background = Brushes.Transparent, IsHitTestVisible = false } }; }

        /// <summary>Ajoute un décor et le choisit. S'il n'y a plus de place, il passe derrière les widgets. Rend son identifiant.</summary>
        public string AddDecor(string kind, params string[] opt)
        {
            var d = new Dictionary<string, string>();
            for (int i = 0; i + 1 < opt.Length; i += 2) d[opt[i]] = opt[i + 1];
            var b = Blocks.Add(layout, kind, d);
            if (b == null) { RenderEditBar("Soixante widgets au plus : enlèves-en un d'abord."); return null; }
            if (d.ContainsKey("der") && (kind == Widgets.Image || kind == Widgets.Ciel)) { b.X = b.Y = 0; b.W = Blocks.Cols; b.H = Blocks.Rows; b.Hidden = false; }
            else if (!Blocks.Show(layout, b.Id)) { b.Opt["der"] = "1"; b.X = b.Y = 8; b.Hidden = false; }
            lookPart = kind == Widgets.Image || d.ContainsKey("ico") ? "image" : kind == Widgets.Texte ? "texte" : kind == Widgets.Cadre ? "cadre" : "fond";
            picked.Clear(); picked.Add(b.Id);
            SaveLayout(); ApplyLayout();
            return b.Id;
        }

        /// <summary>Entoure ces éléments d'un cadre, posé derrière eux. Rend son identifiant.</summary>
        public string FrameAround(string[] ids)
        {
            var r = Blocks.Around(layout, ids);
            if (r == null) return null;
            var b = Blocks.Add(layout, Widgets.Cadre, null);
            if (b == null) { RenderEditBar("Soixante widgets au plus : enlèves-en un d'abord."); return null; }
            b.X = r[0]; b.Y = r[1]; b.W = r[2]; b.H = r[3]; b.Hidden = false;
            lookPart = "cadre"; panelTab = 1;
            picked.Clear(); picked.Add(b.Id);
            SaveLayout(); ApplyLayout();
            return b.Id;
        }

        static readonly string[] PictureTypes = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".ico", ".tif", ".tiff" };

        static string AskPicture(bool programs)
        {
            try
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { CheckFileExists = true, Filter = "Images|" + string.Join(";", PictureTypes.Select(x => "*" + x)) + (programs ? "|Programmes (leur icône)|*.exe;*.lnk" : "") + "|Tous les fichiers|*.*" };
                return dlg.ShowDialog() == true ? dlg.FileName : null;
            }
            catch { return null; }
        }

        /// <summary>L'image du presse-papiers, gardée dans le dossier de la Régie. Null s'il n'y en a pas.</summary>
        static string ClipboardPicture()
        {
            try
            {
                if (Clipboard.ContainsFileDropList()) return Clipboard.GetFileDropList().Cast<string>().FirstOrDefault(f => PictureTypes.Contains(Path.GetExtension(f).ToLowerInvariant()));
                var img = Clipboard.ContainsImage() ? Clipboard.GetImage() : null;
                if (img == null) return null;
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(img));
                using (var ms = new MemoryStream())
                {
                    enc.Save(ms);
                    string dir = Path.Combine(Config.Dir, "images"), file = Path.Combine(dir, "image-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".png");
                    Directory.CreateDirectory(dir);
                    return SafeFile.TryWrite(file, ms.ToArray()) ? file : null;
                }
            }
            catch { return null; }
        }

        void HookDecor()
        {
            Focusable = true; FocusVisualStyle = null;
            PreviewKeyDown += StyleKeys;
            board.AllowDrop = true;
            board.DragOver += (s, e) => { if (!editing) return; e.Effects = DroppedPicture(e) != null ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            board.Drop += (s, e) =>
            {
                string f = editing ? DroppedPicture(e) : null;
                if (f == null) return;
                e.Handled = true;
                var b = Blocks.Add(layout, Widgets.Image, new Dictionary<string, string> { { "img", f } });
                if (b == null) return;
                double cw = board.ActualWidth / Blocks.Cols, ch = board.ActualHeight / Blocks.Rows;
                var at = e.GetPosition(board);
                var r = cw > 0 && ch > 0 ? Blocks.FitAt(layout, b.Id, (int)(at.X / cw), (int)(at.Y / ch)) : null;
                if (r != null) Blocks.PlaceAt(layout, b.Id, r[0], r[1], r[2], r[3]);
                else if (!Blocks.Show(layout, b.Id)) { Blocks.Remove(layout, b.Id); RenderEditBar("Plus de place sur le tableau pour cette image."); return; }
                lookPart = "image"; panelTab = 1; picked.Clear(); picked.Add(b.Id);
                SaveLayout(); ApplyLayout();
            };
            board.MouseLeftButtonDown += (s, e) => { if (editing && (e.OriginalSource == board || e.OriginalSource is Grid)) ClearPicked(); };
        }

        static string DroppedPicture(DragEventArgs e)
        {
            var files = e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null;
            return files == null ? null : files.FirstOrDefault(f => PictureTypes.Contains(Path.GetExtension(f).ToLowerInvariant()));
        }

        /// <summary>Dans « Organiser » : Ctrl+C et Ctrl+V pour le style, Ctrl+D pour dupliquer, Ctrl+A, Ctrl+Z, Ctrl+Y, Suppr.</summary>
        void StyleKeys(object sender, KeyEventArgs e)
        {
            if (!editing || overlay.Visibility == Visibility.Visible || Keyboard.FocusedElement is TextBox) return;
            bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
            var ids = picked.ToArray();
            if (e.Key == Key.Delete && ids.Length > 0) HidePicked();
            else if (e.Key == Key.Escape && ids.Length > 0) ClearPicked();
            else if (!ctrl) return;
            else if (e.Key == Key.C && ids.Length > 0) CopyLook(ids[0]);
            else if (e.Key == Key.V && ids.Length > 0 && lookClip != null) PasteLook(ids);
            else if (e.Key == Key.D && ids.Length == 1) Duplicate(ids[0]);
            else if (e.Key == Key.A) PickAll();
            else if (e.Key == Key.Z) { if (CanStep(undone)) StepLayout(undone, redone); }
            else if (e.Key == Key.Y) { if (CanStep(redone)) StepLayout(redone, undone); }
            else return;
            e.Handled = true;
        }

        // ---------------------------------------------------------------- l'onglet « Personnaliser »

        int panelTab;                      // 0 widgets, 1 personnaliser, 2 dispositions
        string lookPart = "styles";
        string openColor = "";      // le nuancier déplié
        bool namingStyle, holdPanel, sameStep;

        public void TestPanel(int tab, string part) { panelTab = tab; if (part != null) lookPart = part; RenderEditBar(null); }

        void PickAll() { foreach (var b in Blocks.Placed(layout)) picked.Add(b.Id); PickedChanged(); }

        /// <summary>Un clic sans glisser choisit un élément, et lui seul.</summary>
        public void SelectOnly(string id)
        {
            picked.Clear(); picked.Add(id);
            PickedChanged();
            if (!still) { WantKeyboard(); Focus(); }
        }

        void PickedChanged() { if (panelTab == 1) RenderEditBar(null); else PaintPicked(); }

        public void CopyLook(string id)
        {
            var b = Blocks.Find(layout, id);
            if (b == null) return;
            lookClip = Look.Copy(b);
            RenderEditBar(null);
            Say(editNote, "Style de « " + Blocks.TitleOf(b) + " » copié. Choisis d'autres éléments, puis Coller (Ctrl+V).", false);
        }

        /// <summary>Change l'apparence de ces éléments, l'enregistre et la montre aussitôt.</summary>
        public void Restyle(string[] ids, Action<BlockPlace> change)
        {
            foreach (var id in ids)
            {
                var b = Blocks.Find(layout, id);
                if (b == null) continue;
                if (b.Opt == null) b.Opt = new Dictionary<string, string>();
                change(b);
                if (Blocks.IsWidget(id)) RebuildWidget(id);
            }
            SaveLayout(); ApplyLayout();
        }

        void RenderStyleTools(StackPanel sp)
        {
            picked.RemoveWhere(id => !Blocks.Shown(layout, id));
            var ids = picked.ToArray();
            if (ids.Length == 0)
            {
                sp.Children.Add(new TextBlock
                {
                    Text = "Clique sur un élément du tableau pour changer ses couleurs, son cadre, son texte… Ctrl + clic pour en choisir plusieurs.",
                    TextWrapping = TextWrapping.Wrap, Foreground = Ui.Text, FontSize = 13, Margin = new Thickness(0, 2, 0, 8)
                });
                var all = new WrapPanel();
                all.Children.Add(Chip("Tout choisir", PickAll, true, "Ctrl+A : pour donner le même style à tout le tableau"));
                all.Children.Add(Chip("Enlever toutes les cartes", DropCards, false, "Plus de rectangle derrière les widgets : seul leur contenu reste. « Annuler » les remet"));
                sp.Children.Add(all);
                UniformTools(sp);
                RenderDecorTools(sp);
                RenderThemeTools(sp);
                sp.Children.Add(PanelTitle("Colorer tout le tableau"));
                PalettePart(sp, WholeBoard());
                return;
            }
            var first = Blocks.Find(layout, ids[0]);
            var places = ids.Select(x => Blocks.Find(layout, x)).Where(x => x != null).ToList();
            string kind = Blocks.KindOf(first.Id);
            bool one = ids.Length == 1, small = places.All(x => Blocks.IsWidget(x.Id)), frame = one && kind == Widgets.Cadre;
            var name = Ui.Label(one ? Blocks.TitleOf(first) : ids.Length + " éléments choisis", 15, Ui.Text, FontWeights.SemiBold);
            name.TextTrimming = TextTrimming.CharacterEllipsis; name.Margin = new Thickness(0, 2, 0, 8);
            sp.Children.Add(name);

            var tools = new WrapPanel();
            tools.Children.Add(Chip("Copier le style", () => CopyLook(ids[0]), false, "Ctrl+C. Le fond, le cadre, le texte et les effets" + (one ? "" : " du premier choisi")));
            if (lookClip != null) tools.Children.Add(Chip("Coller", () => PasteLook(ids), true, "Ctrl+V. Marche aussi d'une disposition à l'autre"));
            if (!frame) tools.Children.Add(Chip(one ? "Encadrer" : "Encadrer ensemble", () => FrameAround(ids), false, "Un cadre autour, avec un titre si tu veux. Le déplacer emmène ce qu'il entoure"));
            if (one && small) tools.Children.Add(Chip("Dupliquer", () => { string made = Duplicate(ids[0]); if (made != null) SelectOnly(made); }, false, "Ctrl+D"));
            if (one && small && kind != Widgets.Cadre && kind != Widgets.Forme && kind != Widgets.Image) tools.Children.Add(Chip("Réglages…", () => ShowBlockOptions(ids[0]), false, "Ce que ce widget affiche ou fait"));
            tools.Children.Add(Chip("Enlever", HidePicked, false, "Suppr. « Annuler » le remet"));
            tools.Children.Add(Chip("Ne plus choisir", ClearPicked, false, "Échap. Revient au thème du tableau et aux décors à ajouter"));
            sp.Children.Add(tools);
            if (lookClip != null)
            {
                var only = new WrapPanel();
                var lbl = Ui.Label("Coller seulement :", 11.5, Ui.Faint, FontWeights.Normal); lbl.Margin = new Thickness(0, 4, 7, 0);
                only.Children.Add(lbl);
                foreach (var p in new[] { "fond|le fond", "cadre|le cadre", "texte|le texte", "effets|l'effet" })
                {
                    string part = p.Split('|')[0];
                    var c = Mini(p.Split('|')[1], () => Restyle(ids, b => Look.Paste(b, lookClip, part)), false);
                    c.Margin = new Thickness(0, 0, 5, 6);
                    only.Children.Add(c);
                }
                sp.Children.Add(only);
            }

            if (places.Count > 0 && places.All(x => Blocks.KindOf(x.Id) == kind)) AllureRow(sp, first, v => Restyle(ids, b => Look.Set(b, Shows.Key(kind), v)));
            if (kind == "") PickRow(sp, "Décor", new[] { "|Étoiles", "part|Constellation", "aur|Aurore", "vag|Vagues", "bul|Bulles", "neige|Neige", "pluie|Pluie" }, Widgets.Get(first, "s"), v => Restyle(ids, b => Look.Set(b, "s", v)));

            var parts = new List<string> { "styles|Styles", "palettes|Palettes", "fond|Fond", "cadre|Cadre et forme" };
            if (small) parts.Add("texte|Texte");
            if (small) parts.Add("image|Image et logo"); else parts.Add("image|Image");
            parts.Add(small ? "effets|Effets" : "effets|Ombre");
            if (!parts.Any(x => x.Split('|')[0] == lookPart)) lookPart = "styles";
            var tabs = new WrapPanel { Margin = new Thickness(0, 4, 0, 6) };
            foreach (var p in parts)
            {
                string part = p.Split('|')[0];
                var c = Mini(p.Split('|')[1], () => { lookPart = part; namingStyle = false; RenderEditBar(null); }, part == lookPart);
                c.Margin = new Thickness(0, 0, 5, 5);
                tabs.Children.Add(c);
            }
            sp.Children.Add(new Border { Height = 1, Background = Ui.PanelLine, Margin = new Thickness(0, 4, 0, 4) });
            sp.Children.Add(tabs);

            Action<string, string> set = (key, val) => Restyle(ids, b => Look.Set(b, key, val));
            Func<string, string> now = key => Look.Value(first, key);
            Action<OptDef> pick = o => PickRow(sp, o.Label, o.Choices, now(o.Key), v => set(o.Key, v));
            switch (lookPart)
            {
                case "styles": StylePart(sp, ids, first); break;
                case "palettes": PalettePart(sp, ids); break;
                case "fond":
                    ColorRow(sp, "Couleur du fond", now("fond"), v => set("fond", v), "D'origine", "Transparent");
                    ColorRow(sp, "Dégradé vers une seconde couleur", now("lkgrad"), v => set("lkgrad", v), "Sans", null);
                    if (now("lkgrad").Length > 0)
                    {
                        ColorRow(sp, "Troisième couleur", now("lkgrad3"), v => set("lkgrad3", v), "Sans", null);
                        pick(Look.Dir);
                    }
                    pick(Look.Aura);
                    if (now("lkaura").Length > 0)
                    {
                        ColorRow(sp, "Couleur de la lumière", now("lkaurc"), v => set("lkaurc", v), "Celle du thème", null);
                        ColorRow(sp, "Seconde couleur de la lumière", now("lkaurc2"), v => set("lkaurc2", v), "La même", null);
                    }
                    if (small)
                    {
                        PatternRow(sp, now("lkmotif"), v => set("lkmotif", v));
                        if (now("lkmotif").Length > 0) { pick(Look.MotifTaille); ColorRow(sp, "Couleur du motif", now("lkmotc"), v => set("lkmotc", v), "Blanc", null); }
                    }
                    pick(Look.Op);
                    break;
                case "cadre":
                    ColorRow(sp, "Couleur du cadre", now("cadre"), v => set("cadre", v), "D'origine", "Aucun");
                    pick(Look.Ep);
                    if (small) { pick(Look.Double); pick(Look.Trait); ColorRow(sp, "Seconde couleur du cadre", now("lkcadre2"), v => set("lkcadre2", v), "Sans", null); }
                    if (one && kind == Widgets.Forme)
                    {
                        ShapeRow(sp, "Forme", Look.Shapes, Widgets.Get(first, "f", "rond"), v => set("f", v));
                        PickRow(sp, "Tourner", new[] { "|0°", "45|45°", "90|90°", "135|135°", "180|180°", "270|270°" }, Widgets.Get(first, "rot"), v => set("rot", v));
                    }
                    else if (small) ShapeRow(sp, "Forme", Look.Boxes, now("lkforme"), v => set("lkforme", v));
                    pick(Look.Coin);
                    if (frame) PickRow(sp, "Quand on déplace le cadre", new[] { "|Il emmène ce qu'il entoure", "0|Il bouge seul" }, Widgets.Get(first, "mob"), v => set("mob", v));
                    break;
                case "texte":
                    if (one && (kind == Widgets.Texte || kind == Widgets.Forme))
                    {
                        LiveText(sp, "Texte", Widgets.Get(first, "nom"), 300, true, v => set("nom", v));
                        PickRow(sp, "Taille", new[] { "|Normale", "p|Petite", "g|Grande" }, Widgets.Get(first, "taille"), v => set("taille", v));
                        PickRow(sp, "Alignement", new[] { "g|À gauche", "|Au centre", "d|À droite" }, Widgets.Get(first, "al"), v => set("al", v));
                    }
                    ColorRow(sp, "Couleur du texte", now("lktxt"), v => set("lktxt", v), "Automatique", null);
                    ColorRow(sp, "Dégradé du texte vers", now("lktxt2"), v => set("lktxt2", v), "Sans", null);
                    pick(Look.Police); pick(Look.Gras); pick(Look.TexteEffet);
                    ColorRow(sp, "Couleur des barres et des courbes", now("lkacc"), v => set("lkacc", v), "Celle du thème", null);
                    if (one)
                    {
                        LiveText(sp, "Titre au-dessus", now("lktit"), 40, false, v => set("lktit", v));
                        if (now("lktit").Length > 0)
                        {
                            pick(Look.TitrePos); pick(Look.TitreTaille);
                            ColorRow(sp, "Couleur du titre", now("lktitc"), v => set("lktitc", v), "Automatique", null);
                        }
                    }
                    break;
                case "image": PicturePart(sp, ids, first, small, set, now); break;
                case "effets":
                    pick(Look.Ombre);
                    if (now("lkombre").StartsWith("n")) ColorRow(sp, "Couleur de la lueur", now("lkluc"), v => set("lkluc", v), "Celle du cadre", null);
                    if (!small) break;
                    if (kind == Widgets.Act) { pick(Look.Clic); pick(Look.Surv); }
                    pick(Look.Vie); pick(Look.Relief); pick(Look.Anim); pick(Look.Vis); pick(Look.Incl); pick(Look.Marge);
                    break;
            }
            if (one && Blocks.Decor(first.Id))
                PickRow(sp, "Place", new[] { "|Avec les autres widgets", "1|Derrière les widgets" }, Widgets.Get(first, "der"), v => SetBehind(ids[0], v == "1"));
            RenderDecorTools(sp);
        }

        /// <summary>Passe un décor derrière les widgets, ou devant : là, il lui faut sa place, et ceux qui gênent se poussent.</summary>
        public bool SetBehind(string id, bool behind)
        {
            var b = Blocks.Find(layout, id);
            if (b == null || !Blocks.Decor(id)) return false;
            if (behind) b.Opt["der"] = "1"; else b.Opt.Remove("der");
            if (!behind && !Blocks.Push(layout, id, b.X, b.Y, b.W, b.H)) { b.Opt["der"] = "1"; RenderEditBar("Pas assez de place devant : rétrécis-le d'abord, ou laisse-le derrière."); return false; }
            SaveLayout(); ApplyLayout();
            return true;
        }

        void StylePart(StackPanel sp, string[] ids, BlockPlace first)
        {
            var now = Look.Copy(first);
            Func<Dictionary<string, string>, bool> same = o => o.Count == now.Count && o.All(kv => now.ContainsKey(kv.Key) && now[kv.Key] == kv.Value);
            var grid = new WrapPanel();
            var kinds = new WrapPanel();
            foreach (var kn in new[] { "" }.Concat(Look.StyleKinds))
            {
                string kd = kn;
                var c = Mini(kd.Length == 0 ? "Tous" : kd, () => { styleKind = kd; RenderEditBar(null); }, styleKind == kd);
                c.Margin = new Thickness(0, 0, 5, 5);
                kinds.Children.Add(c);
            }
            sp.Children.Add(kinds);
            var luck = Chip("Au hasard", () => Restyle(ids, b => Look.Paste(b, Look.Surprise())), false, "Un style tiré au sort, différent pour chaque élément choisi. Reclique tant que ça ne te plaît pas");
            luck.HorizontalAlignment = HorizontalAlignment.Left;
            sp.Children.Add(luck);
            foreach (var st in Look.Ready.Where(x => styleKind.Length == 0 || x.Kind == styleKind)) { var p = st; grid.Children.Add(StyleTile(p, same(p.Opt), () => Restyle(ids, b => Look.Paste(b, p.Opt)))); }
            sp.Children.Add(grid);
            sp.Children.Add(PanelTitle("Mes styles"));
            var mine = new WrapPanel();
            foreach (var st in config.Looks.ToList())
            {
                var p = st;
                var tile = StyleTile(p, same(p.Opt), () => Restyle(ids, b => Look.Paste(b, p.Opt)));
                tile.ContextMenu = new ContextMenu();
                MenuAdd(tile.ContextMenu, "Supprimer « " + p.Name + " »", () => { config.Looks.Remove(p); SaveConfig(); RenderEditBar(null); });
                tile.ToolTip = "Clic droit pour le supprimer";
                mine.Children.Add(tile);
            }
            sp.Children.Add(mine);
            if (!namingStyle) { var add = Chip("+ Garder le style de cet élément", () => { namingStyle = true; RenderEditBar(null); }, false, "Pour le redonner d'un clic à d'autres"); add.HorizontalAlignment = HorizontalAlignment.Left; sp.Children.Add(add); return; }
            var box = SmallBox(200, "Un nom, puis Entrée");
            box.MaxLength = 20;
            box.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { e.Handled = true; namingStyle = false; RenderEditBar(null); }
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                string problem = KeepStyle(ids[0], box.Text);
                if (problem == null) namingStyle = false;
                RenderEditBar(problem);
            };
            box.Loaded += (s, e) => { WantKeyboard(); box.Focus(); };
            sp.Children.Add(Hinted(box, "Nom du style, puis Entrée"));
        }

        /// <summary>Garde le style d'un élément sous un nom (un nom déjà pris est remplacé). Rend le problème, ou null.</summary>
        public string KeepStyle(string id, string name)
        {
            name = Layouts.Clean(name);
            var b = Blocks.Find(layout, id);
            if (b == null || name.Length == 0) return "Donne un nom au style.";
            var p = config.Looks.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            if (p == null && config.Looks.Count >= 30) return "Trente styles au plus : supprimes-en un d'abord (clic droit).";
            if (p == null) config.Looks.Add(p = new LookPreset { Name = name });
            p.Opt = Look.Copy(b);
            SaveConfig();
            return null;
        }

        Border StyleTile(LookPreset p, bool on, Action click)
        {
            var b = new BlockPlace { Id = Widgets.Heure + "#0", Opt = new Dictionary<string, string>() };
            Look.Paste(b, p.Opt);
            var t = Ui.Label(p.Name, 11.5, Ui.Text, FontWeights.SemiBold);
            t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; t.TextTrimming = TextTrimming.CharacterEllipsis; t.Margin = new Thickness(6, 0, 6, 0);
            var g = new Grid { Width = 92, Height = 42, Margin = new Thickness(5) };
            g.Children.Add(new LookPlate(b)); g.Children.Add(t);
            PaintText(new Widget { Place = b, View = g });
            var tile = Ui.Button(g, click, Brushes.Transparent, Ui.Hover, 10);
            tile.BorderThickness = new Thickness(1.5); tile.BorderBrush = on ? Brushes.White : Brushes.Transparent; tile.Margin = new Thickness(0, 0, 3, 3);
            return tile;
        }

        void PicturePart(StackPanel sp, string[] ids, BlockPlace first, bool small, Action<string, string> set, Func<string, string> now)
        {
            bool isImage = ids.Length == 1 && Blocks.KindOf(first.Id) == Widgets.Image;
            string key = isImage ? "img" : "lkfimg", path = Widgets.Get(first, key);
            sp.Children.Add(PanelTitle(isImage ? "Image" : "Image de fond"));
            var row = new WrapPanel();
            row.Children.Add(Chip(path.Length > 0 ? "Changer…" : "Choisir une image…", () => { var f = AskPicture(false); if (f != null) set(key, f); }, path.Length == 0));
            row.Children.Add(Chip("Coller une image", () => { var f = ClipboardPicture(); if (f != null) set(key, f); else RenderEditBar("Le presse-papiers ne contient pas d'image."); }, false, "Une image copiée d'un site, d'une capture…"));
            if (path.Length > 0 && !isImage) row.Children.Add(Chip("Enlever l'image", () => set(key, ""), false));
            sp.Children.Add(row);
            if (path.Length > 0)
            {
                var file = Ui.Label(Path.GetFileName(path) + (Look.Picture(path) == null ? "  (introuvable ou illisible)" : ""), 11.5, Look.Picture(path) == null ? Orange : Ui.Faint, FontWeights.Normal);
                file.TextTrimming = TextTrimming.CharacterEllipsis;
                sp.Children.Add(file);
                foreach (var od in small ? new[] { Look.Fit, Look.Filtre, Look.Voile, Look.Miroir } : new[] { Look.Fit, Look.Filtre }) { var o = od; PickRow(sp, o.Label, o.Choices, now(o.Key), v => set(o.Key, v)); }
            }
            if (!small) return;
            string own = Blocks.KindOf(first.Id);
            if (ids.Length == 1 && (own == Widgets.Forme || own == Widgets.Act)) IconRow(sp, Widgets.Get(first, "ico"), v => set("ico", v), true);
            string logo = Widgets.Get(first, "lklogo");
            bool alone = ids.Length == 1 && Blocks.KindOf(first.Id) == Widgets.Logo;
            PickRow(sp, alone ? "Logo" : "Petit logo dans un coin", (alone ? new string[0] : new[] { "|Aucun" }).Concat(new[] { "discord|Discord", "spotify|Spotify", "steam|Steam", "fichier|Au choix…" }).ToArray(), logo, v =>
            {
                if (v != "fichier") { set("lklogo", v); return; }
                var f = AskPicture(true);
                if (f != null) Restyle(ids, b => { Look.Set(b, "lklogo", "fichier"); Look.Set(b, "lklogof", f); });
            });
            if (alone || logo.Length == 0) return;
            PickRow(sp, "Coin", new[] { "hg|En haut à gauche", "|En haut à droite", "bg|En bas à gauche", "bd|En bas à droite" }, Widgets.Get(first, "lkpos"), v => set("lkpos", v));
            PickRow(sp, "Taille du logo", new[] { "p|Petite", "|Normale", "g|Grande" }, Widgets.Get(first, "lktaille"), v => set("lktaille", v));
        }

        /// <summary>Les décors à ajouter, et ceux posés derrière les widgets (difficiles à attraper à la souris).</summary>
        void RenderDecorTools(StackPanel sp)
        {
            sp.Children.Add(new Border { Height = 1, Background = Ui.PanelLine, Margin = new Thickness(0, 10, 0, 2) });
            sp.Children.Add(PanelTitle("Ajouter au tableau"));
            var row = new WrapPanel();
            row.Children.Add(Chip("+ Texte", () => AddDecor(Widgets.Texte, "nom", "Mon texte", "lkfond", "0", "lkcadre", "0"), false, "Un titre, une phrase, plusieurs lignes"));
            row.Children.Add(Chip("+ Image…", () => { var f = AskPicture(false); if (f != null) AddDecor(Widgets.Image, "img", f); }, false, "Tu peux aussi glisser une image depuis un dossier sur le tableau"));
            row.Children.Add(Chip("+ Logo…", () => { var f = AskPicture(true); if (f != null) AddDecor(Widgets.Logo, "lklogo", "fichier", "lklogof", f); }, false, "Une image ou l'icône d'un programme"));
            row.Children.Add(Chip("+ Icône", () => AddDecor(Widgets.Forme, "f", "rect", "ico", Look.Icons[0].Split('|')[0], "lkfond", "0", "lkcadre", "0"), false, "Plus de cinquante icônes au choix"));
            row.Children.Add(Chip("+ Cadre", () => AddDecor(Widgets.Cadre), false, "Un cadre vide, posé derrière les widgets"));
            row.Children.Add(Chip("+ Image derrière tout", () => { var f = AskPicture(false); if (f != null) AddDecor(Widgets.Image, "img", f, "der", "1", "lkcoin", "0"); }, false, "Un fond d'écran pour cette disposition"));
            row.Children.Add(Chip("+ Fond animé", () => AddDecor(Widgets.Ciel, "s", "aur", "der", "1"), false, "Aurore, étoiles, vagues, neige… derrière tous les widgets"));
            sp.Children.Add(row);
            ShapeRow(sp, null, Look.Shapes, null, v => AddDecor(Widgets.Forme, "f", v));
            var back = Blocks.Placed(layout).Where(Blocks.Back).ToList();
            if (back.Count == 0) return;
            sp.Children.Add(PanelTitle("Derrière les widgets"));
            var list = new WrapPanel();
            foreach (var b in back) { string id = b.Id; list.Children.Add(Chip(Blocks.TitleOf(b), () => SelectOnly(id), picked.Contains(id), "Le choisir")); }
            sp.Children.Add(list);
        }

        // ---------------------------------------------------------------- briques du panneau

        void PickRow(StackPanel sp, string label, string[] choices, string now, Action<string> set)
        {
            sp.Children.Add(PanelTitle(label));
            var row = new WrapPanel();
            foreach (var c in choices)
            {
                string val = c.Split('|')[0], text = c.Substring(c.IndexOf('|') + 1);
                var chip = Mini(text, () => set(val), val == (now ?? ""));
                chip.Margin = new Thickness(0, 0, 5, 5);
                if (choices == Look.Fonts && val.Length > 0) ((TextBlock)chip.Child).FontFamily = new FontFamily(val);
                row.Children.Add(chip);
            }
            sp.Children.Add(row);
        }

        void ShapeRow(StackPanel sp, string label, string[] shapes, string now, Action<string> set)
        {
            if (label != null) sp.Children.Add(PanelTitle(label));
            var row = new WrapPanel();
            foreach (var c in shapes)
            {
                string val = c.Split('|')[0];
                var mini = new LookPlate(new BlockPlace { Id = Widgets.Forme + "#0", Opt = new Dictionary<string, string> { { "f", val.Length == 0 ? "rect" : val }, { "lkfondx", Look.Code(((SolidColorBrush)Ui.Accent).Color) } } }) { Width = 24, Height = 20, Margin = new Thickness(6, 5, 6, 5) };
                var t = Ui.Button(mini, () => set(val), Ui.Hover, Ui.Track, 8);
                t.BorderThickness = new Thickness(1.5); t.BorderBrush = now != null && val == now ? Brushes.White : Brushes.Transparent;
                t.Margin = new Thickness(0, 0, 5, 5); t.ToolTip = c.Substring(c.IndexOf('|') + 1);
                row.Children.Add(t);
            }
            sp.Children.Add(row);
        }

        void PatternRow(StackPanel sp, string now, Action<string> set)
        {
            sp.Children.Add(PanelTitle(Look.Motif.Label));
            var row = new WrapPanel();
            foreach (var c in Look.Motif.Choices)
            {
                string val = c.Split('|')[0];
                var brush = Look.Pattern(val, Colors.White, "p");
                if (brush != null) brush.Opacity = .9;
                var t = Ui.Button(new Border { Width = 38, Height = 26, Margin = new Thickness(3), CornerRadius = new CornerRadius(5), Background = brush }, () => set(val), Ui.Hover, Ui.Track, 7);
                t.BorderThickness = new Thickness(1.5); t.BorderBrush = val == now ? Brushes.White : Brushes.Transparent;
                t.Margin = new Thickness(0, 0, 4, 4); t.ToolTip = c.Substring(c.IndexOf('|') + 1);
                row.Children.Add(t);
            }
            sp.Children.Add(row);
        }

        static readonly string[] Swatches = { "#08090E", "#1E2533", "#3A4252", "#8A93A6", "#F2F4F8", "#2B5FC7", "#3DA9FF", "#22B3C4", "#1F8A4C", "#1DB954", "#4CFF7A", "#FFE45E", "#E2B94B", "#C07412", "#FF7A45", "#B83235", "#FF4D6D", "#C23F8E", "#FF5FD2", "#6C4AD0", "#9B6CFF", "#5865F2" };

        /// <summary>Douze teintes en quatre clartés.</summary>
        static IEnumerable<string> Shades()
        {
            foreach (double l in new[] { .16, .32, .5, .74 })
                for (int h = 0; h < 12; h++)
                {
                    double a = .78 * Math.Min(l, 1 - l);
                    Func<int, byte> f = n => { double k = (n + h) % 12; return (byte)Math.Round(255 * (l - a * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1)))); };
                    yield return Look.Code(Color.FromRgb(f(0), f(8), f(4)));
                }
        }

        void ColorRow(StackPanel sp, string label, string now, Action<string> set, string origin, string none)
        {
            bool moreColors = openColor == label;
            sp.Children.Add(PanelTitle(label));
            var row = new WrapPanel();
            Action<string, string> word = (text, val) => { var c = Mini(text, () => set(val), now == val); c.Margin = new Thickness(0, 0, 5, 5); row.Children.Add(c); };
            word(origin, "");
            if (none != null) word(none, "0");
            sp.Children.Add(row);
            var dots = new WrapPanel();
            var codes = config.LastColors.Concat(Swatches).Concat(moreColors ? Shades() : new string[0]).Distinct().ToList();
            Color c0;
            if (Look.Hex(now, out c0) && !codes.Contains(now)) codes.Insert(0, now);
            foreach (var x in codes)
            {
                string code = x; Color col; Look.Hex(code, out col);
                var dot = new Border { Width = 23, Height = 23, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(col), BorderBrush = code == now ? Brushes.White : Ui.PanelLine, BorderThickness = new Thickness(code == now ? 2.5 : 1), Margin = new Thickness(0, 0, 4, 4), Cursor = Cursors.Hand, ToolTip = code };
                dot.MouseLeftButtonUp += (s, e) => { e.Handled = true; set(code); };
                dots.Children.Add(dot);
            }
            sp.Children.Add(dots);
            if (moreColors) sp.Children.Add(ColorPicker(now, set));
            var line = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            var box = SmallBox(96, "Un code couleur précis, puis Entrée");
            box.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                Color got;
                if (Look.Hex(box.Text, out got)) { RememberColor(Look.Code(got)); set(Look.Code(got)); } else Say(editNote, "Couleur non comprise : un code comme #1DB954.", true);
            };
            box.PreviewMouseLeftButtonDown += (s, e) => WantKeyboard();
            line.Children.Add(Hinted(box, "#1DB954"));
            var more = Mini(moreColors ? "Moins de couleurs" : "Choisir librement…", () => { openColor = moreColors ? "" : label; RenderEditBar(null); }, false);
            more.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(more);
            sp.Children.Add(line);
        }

        /// <summary>Un champ dont le texte s'applique pendant qu'on écrit. Une seule annulation remet le texte d'avant.</summary>
        void LiveText(StackPanel sp, string label, string value, int max, bool lines, Action<string> set)
        {
            sp.Children.Add(PanelTitle(label));
            var box = SmallBox(330, null);
            box.Text = value; box.MaxLength = max;
            if (lines) { box.AcceptsReturn = true; box.TextWrapping = TextWrapping.Wrap; box.MinHeight = 54; box.VerticalContentAlignment = VerticalAlignment.Top; }
            box.PreviewMouseLeftButtonDown += (s, e) => WantKeyboard();
            bool began = false;
            var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            string key = layoutKey;
            wait.Tick += (s, e) =>
            {
                wait.Stop();
                if (!editing || layoutKey != key) return;
                holdPanel = true; sameStep = began; began = true;
                try { set(box.Text.Trim()); } finally { holdPanel = false; sameStep = false; }
            };
            box.TextChanged += (s, e) => { wait.Stop(); wait.Start(); };
            sp.Children.Add(box);
        }

        /// <summary>Rendus de vérification : toutes les présentations (25), les widgets dessinés (26), les tableaux « Flottant » (27) et « Verre » (28), le choix en image (29).</summary>
        void DemoFaces(int mode)
        {
            if (mode == 27 || mode == 28) { layout = Boards.Make(mode == 27 ? "Flottant" : "Verre"); ApplyLayout(); return; }
            var l = Blocks.Normalize(null);
            foreach (var z in l.Where(x => Blocks.OnGrid(x.Id))) z.Hidden = true;
            int cx = 0, cy = 0, line = 0;
            Action<string, int, int, string> add = (kind, w, h, opt) =>
            {
                if (cx + w > Blocks.Cols) { cx = 0; cy += line; line = 0; }
                var b = Blocks.Add(l, kind, null);
                foreach (var kv in opt.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)) Look.Set(b, kv.Split('=')[0], kv.Substring(kv.IndexOf('=') + 1));
                b.X = cx; b.Y = cy; b.W = w; b.H = h; b.Hidden = false;
                cx += w; line = Math.Max(line, h);
            };
            if (mode == 26)
            {
                add(Widgets.Onde, 8, 4, ""); add(Widgets.Onde, 6, 4, "s=onde;lkacc=#1FD6A0"); add(Widgets.Onde, 4, 6, "s=cercle;lkacc=#FF5FA8"); add(Widgets.Tirage, 3, 4, ""); add(Widgets.Tirage, 3, 4, "quoi=piece");
                add(Widgets.Anneaux, 8, 5, ""); add(Widgets.Anneaux, 4, 5, "nb=4;lkacc=#FF7A45"); add(Widgets.Mois, 6, 7, ""); add(Widgets.Ailleurs, 3, 5, "allure=aig;sec=1"); add(Widgets.Ailleurs, 3, 5, "allure=ann;z=Tokyo Standard Time");
                add(Widgets.Compteur, 6, 4, "nom=Victoires"); add(Widgets.Progres, 6, 4, ""); add(Widgets.Progres, 6, 4, "p=annee;s=pts"); add(Widgets.Progres, 3, 4, "p=mois;s=ann"); add(Widgets.Tirage, 3, 4, "quoi=liste;liste=Rust, CS2, Valheim");
                string[] skies = { "", "part", "aur", "vag", "bul", "neige", "pluie" };
                for (int i = 0; i < skies.Length; i++) add(Widgets.Ciel, i == 0 ? 6 : 3, 5, "s=" + skies[i]);
            }
            else if (mode == 30)
            {
                add(Widgets.Lune, 4, 6, ""); add(Widgets.Lune, 6, 3, "lkacc=#FFD36B"); add(Widgets.Soleil, 7, 6, "coin=50.63,3.06"); add(Widgets.Pomodoro, 7, 6, "lkacc=#FF5FA8");
                add(Widgets.Rappel, 7, 4, ""); add(Widgets.Rappel, 4, 6, "nom=Étire-toi;lkacc=#1FD6A0"); add(Widgets.Liste, 7, 7, ""); add(Widgets.Diapo, 6, 7, "");
                add(Widgets.SemaineJeu, 8, 6, ""); add(Widgets.TopJeux, 8, 8, "lkacc=#FF7A45"); add(Widgets.Derniere, 8, 4, "");
                add(Widgets.SemaineJeu, 10, 3, "j=30"); add(Widgets.Lune, 3, 3, "leg=0"); add(Widgets.Soleil, 5, 3, ""); add(Widgets.Pomodoro, 3, 3, ""); add(Widgets.Rappel, 3, 3, "");
            }
            else if (mode == 31)
            {
                add(Widgets.Prix, 7, 5, ""); add(Widgets.Score, 8, 5, ""); add(Widgets.Habitude, 9, 5, "nom=Sport;lkacc=#1FD6A0");
                add(Widgets.Roue, 6, 8, "lkacc=#FF7A45"); add(Widgets.Gourmands, 6, 8, ""); add(Widgets.Anniv, 6, 8, "lkacc=#FF5FA8"); add(Widgets.Gourmands, 6, 8, "m=ram;lkacc=#1FD6A0");
                add(Widgets.Heures, 10, 6, ""); add(Widgets.Clips, 9, 6, ""); add(Widgets.Reflexe, 5, 6, "");
                add(Widgets.Roue, 7, 5, "lkacc=#6C4AD0"); add(Widgets.Heures, 7, 5, "n=24;lkacc=#FFD36B"); add(Widgets.Prix, 3, 3, ""); add(Widgets.Score, 4, 3, "nom=Soirée CS2"); add(Widgets.Habitude, 3, 2, "");
            }
            else if (mode == 25)
            {
                foreach (var a in "aig ann vol pile let geant".Split(' ')) add(Widgets.Heure, 4, 4, "sec=" + (a == "aig" || a == "ann" ? "1" : "") + ";allure=" + a);
                foreach (var a in "ann cad liq led num".Split(' ')) add(Widgets.Mesure, 3, 4, "m=gpuc;allure=" + a);
                add(Widgets.Mesure, 3, 4, "m=cpuc;allure=cad"); add(Widgets.Disque, 3, 4, "d=C;allure=ann"); add(Widgets.Date, 3, 4, "allure=feu");
                add(Widgets.Date, 6, 4, "allure=num"); add(Widgets.Rebours, 9, 4, "allure=num;nom=Wipe"); add(Widgets.Courbe, 9, 4, "m=ping;allure=aire");
                add(Widgets.VolGen, 4, 6, "allure=rond"); add(Widgets.VolGen, 2, 6, "allure=led;lkacc=#4CFF7A"); add(Widgets.VolApp, 2, 6, "allure=plein;app=Discord"); add(Widgets.Morceau, 10, 6, "allure=vin"); add(Widgets.Morceau, 6, 6, "allure=fond");
                add(Widgets.VolGen, 6, 2, "allure=plein;lkacc=#FF7A45"); add(Widgets.VolApp, 6, 3, "allure=led;app=Discord"); add(Widgets.Meteo, 7, 6, "ville=Lille;allure=dessin;jours=5"); add(Widgets.Meteo, 5, 6, "ville=Lille;allure=dessin");
            }
            else { add(Widgets.Heure, 8, 8, "allure=aig;sec=1"); add(Widgets.Mesure, 6, 8, "m=gpuc;allure=cad;lkacc=#FF7A45"); }
            layout = l;
            ApplyLayout();
            if (mode == 29) { panelTab = 1; ToggleEdit(); PickOne("mesure#1"); }
        }

        /// <summary>Rendus de vérification : un tableau personnalisé et le panneau sur un bouton (16), un cadre (17), une forme (18), rien de choisi (19).</summary>
        void DemoStyles(int mode)
        {
            var l = Blocks.Normalize(null);
            foreach (var z in l.Where(x => Blocks.OnGrid(x.Id))) z.Hidden = true;
            Func<string, int, int, int, int, string, BlockPlace> put = (kind, x, y, w, h, opt) =>
            {
                var b = Blocks.Add(l, kind, null);
                foreach (var kv in opt.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)) Look.Set(b, kv.Split('=')[0], kv.Substring(kv.IndexOf('=') + 1));
                b.X = x; b.Y = y; b.W = w; b.H = h; b.Hidden = false;
                return b;
            };
            Func<string, string> style = n => string.Join(";", Look.Ready.First(r => r.Name == n).Opt.Select(kv => kv.Key + "=" + kv.Value));
            put(Widgets.Heure, 1, 1, 5, 4, style("Néon bleu")); put(Widgets.Date, 6, 1, 6, 4, style("Coucher")); put(Widgets.Mesure, 1, 5, 3, 4, "m=ping;" + style("Océan"));
            put(Widgets.Mesure, 4, 5, 3, 4, "m=gpuc;lkforme=hexagone;fond=#6C4AD0"); put(Widgets.Act, 7, 5, 2, 4, "a=clip;" + style("Papier")); put(Widgets.Act, 9, 5, 3, 4, "a=micro;lkforme=ecusson;fond=#1F8A4C;lkgrad=#0B2F5E");
            put(Widgets.Cadre, 0, 0, 13, 10, "cadre=#3DA9FF;lkep=3;lktrait=t;fond=#3DA9FF;lkop=10");
            put(Widgets.Cadre, 0, 11, 13, 7, "lktit=Mes formes;lktitp=c;cadre=#E2B94B;lkep=2;lkombre=n");
            string[] sh = { "etoile", "coeur", "fleche", "bulle", "eclair", "triangle" };
            for (int i = 0; i < sh.Length; i++) put(Widgets.Forme, 1 + i * 2 - (i == 5 ? 0 : 0), 12, 2, 5, "f=" + sh[i] + ";fond=" + Swatches[5 + i * 2] + (i == 3 ? ";nom=GG" : ""));
            put(Widgets.Texte, 0, 19, 7, 4, "nom=Soirée\ndu samedi;taille=g;al=g;" + style("Nébuleuse")); put(Widgets.Texte, 7, 19, 6, 4, "nom=Feutre;" + style("Lagon"));
            put(Widgets.VolGen, 14, 11, 8, 3, style("Terminal")); put(Widgets.Morceau, 14, 14, 8, 5, style("Verre") + ";lktit=En ce moment");
            put(Widgets.Forme, 14, 19, 8, 2, "f=ligne;cadre=#FF5FD2;lktrait=p;lkep=3"); put(Widgets.Meteo, 14, 21, 8, 3, "ville=Lille;" + style("Forêt"));
            var part = Blocks.Find(l, Blocks.Partie);
            part.X = 14; part.Y = 0; part.W = 10; part.H = 11; part.Hidden = false;
            foreach (var kv in Look.Ready.First(r => r.Name == "Aurore").Opt) Look.Set(part, kv.Key, kv.Value);
            layout = l;
            panelTab = 1;
            if (!editing) ToggleEdit(); else ApplyLayout();
            lookPart = mode == 17 ? "cadre" : mode == 18 ? "texte" : "styles";
            if (mode == 16) PickOne("act#1");
            if (mode == 17) { lookClip = Look.Ready[4].Opt; PickOne("cadre#2"); }
            if (mode == 18) PickOne("forme#4");
            if (mode == 19) RenderEditBar(null);
            if (mode >= 20)
            {
                // les ajouts : motifs, filtres, formes, icônes, matières
                l.RemoveAll(x => Blocks.IsWidget(x.Id)); part.Hidden = true;
                int n = 0;
                if (mode < 22) foreach (var rd in Look.Ready.Skip(1).Take(56)) { put(Widgets.Mesure, n % 8 * 3, n / 8 * 3, 3, 3, "m=ping;" + style(rd.Name)); n++; }
                n = 0;
                if (mode == 22) foreach (var ss in Look.Shapes.Skip(14)) { put(Widgets.Forme, n % 8 * 2, n / 8 * 3, 2, 3, "f=" + ss.Split('|')[0] + ";fond=" + Swatches[5 + n % 16] + (n % 4 == 0 ? ";ico=" + Look.Icons[n].Split('|')[0] : "")); n++; }
                if (mode == 22) put(Widgets.VolGen, 15, 0, 8, 3, "lkacc=#FF7A45;lktit=Volume;lktitp=bc");
                if (mode == 22) put(Widgets.Courbe, 15, 4, 8, 4, "m=ping;lkacc=#4CFF7A;lkincl=-3");
                ApplyLayout();
                openColor = mode == 20 ? "Couleur du fond" : ""; lookPart = mode == 20 ? "fond" : mode == 21 ? "palettes" : "image";
                picked.Clear(); PickOne(mode == 22 ? "forme#1" : "mesure#13");
            }
            ShowSaved(true);
        }
    }
}
