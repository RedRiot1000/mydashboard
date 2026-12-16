using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace MyDashboard.RegieApp
{
    /// <summary>Cinq couleurs qui vont ensemble, à répartir sur plusieurs éléments.</summary>
    public class Palette5 { public string Name; public string[] Colors; }

    /// <summary>L'apparence, encore plus loin : motifs, filtres d'image, formes dessinées d'un trait, icônes, palettes.</summary>
    public static partial class Look
    {
        // ---------------------------------------------------------------- motifs (dessinés dans un carré de 20)

        static readonly Dictionary<string, string> Patterns = new Dictionary<string, string>
        {
            { "ray", "S4 M-5,5 L5,-5 M0,20 L20,0 M15,25 L25,15" }, { "lig", "S3 M0,10 H20" }, { "col", "S3 M10,0 V20" }, { "gri", "S2 M0,0 H20 M0,0 V20" },
            { "poi", "F M10,6 A4,4 0 1 1 9.99,6 Z" }, { "dam", "F M0,0 H10 V10 H0 Z M10,10 H20 V20 H10 Z" }, { "cro", "S2 M10,5 V15 M5,10 H15" }, { "zig", "S2 M0,10 L5,5 L15,15 L20,10" },
            { "vag", "S2 M0,10 C5,0 5,0 10,10 S15,20 20,10" }, { "eca", "S1.5 M0,10 A10,10 0 0 0 20,10 M-10,0 A10,10 0 0 0 10,0 M10,0 A10,10 0 0 0 30,0" },
            { "bri", "S1.5 M0,0.8 H20 M0,10 H20 M5,0 V10 M15,10 V20" }, { "los", "S1.5 M10,0 L20,10 L10,20 L0,10 Z" }, { "tri", "F M10,4 L17,16 H3 Z" },
            { "con", "F M2,3 l4,1 l-1,3 l-4,-1 Z M13,2 l3,3 l-2,2 l-3,-3 Z M6,13 h3 v4 h-3 Z M15,13 l4,-1 l1,3 l-4,1 Z" },
            { "eto", "F M10,3 L11.7,8 L17,8 L12.7,11.2 L14.3,16.3 L10,13.2 L5.7,16.3 L7.3,11.2 L3,8 L8.3,8 Z" },
        };

        /// <summary>Le pinceau d'un motif répété, ou null.</summary>
        public static Brush Pattern(string name, Color c, string size)
        {
            string d;
            if (!Patterns.TryGetValue(name ?? "", out d)) return null;
            int sp = d.IndexOf(' ');
            var g = Geometry.Parse(d.Substring(sp + 1));
            var ink = new SolidColorBrush(c);
            double w;
            var draw = d[0] == 'F' ? new GeometryDrawing(ink, null, g) : new GeometryDrawing(null, new Pen(ink, double.TryParse(d.Substring(1, sp - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out w) ? w : 2), g);
            double s = size == "p" ? 9 : size == "g" ? 34 : 18;
            return new DrawingBrush(draw) { TileMode = TileMode.Tile, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 20, 20), ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, s, s), Opacity = 0.45 };
        }

        // ---------------------------------------------------------------- formes dessinées d'un trait, ajustées à leur case

        static readonly Dictionary<string, string> Drawn = new Dictionary<string, string>
        {
            { "lune", "M60,0 A50,50 0 1 0 100,70 A42,42 0 0 1 60,0 Z" }, { "goutte", "M50,0 C60,25 90,45 90,68 A40,32 0 0 1 10,68 C10,45 40,25 50,0 Z" },
            { "nuage", "M22,80 A20,20 0 0 1 20,41 A24,24 0 0 1 66,30 A25,25 0 1 1 80,80 Z" },
            { "anneau", "F0 M50,0 A50,50 0 1 1 49.99,0 Z M50,20 A30,30 0 1 1 49.99,20 Z" }, { "cible", "F0 M50,0 A50,50 0 1 1 49.99,0 Z M50,16 A34,34 0 1 1 49.99,16 Z M50,32 A18,18 0 1 1 49.99,32 Z" },
            { "couronne", "M0,20 L25,55 L50,5 L75,55 L100,20 L88,95 H12 Z" }, { "maison", "M50,0 L100,45 H86 V100 H14 V45 H0 Z" }, { "coche", "M8,52 L24,36 L42,56 L78,12 L94,26 L43,88 Z" },
            { "chevron", "M0,0 H60 L100,50 L60,100 H0 L40,50 Z" }, { "ruban", "M0,0 H100 L92,50 L100,100 H0 L8,50 Z" }, { "trapeze", "M14,0 H86 L100,100 H0 Z" }, { "penche", "M14,0 H100 L86,100 H0 Z" },
            { "fleche2", "M0,50 L25,10 V32 H75 V10 L100,50 L75,90 V68 H25 V90 Z" }, { "pentagone", "M50,0 L100,38 L81,100 H19 L0,38 Z" },
            { "flamme", "M50,0 C55,25 85,35 85,65 C85,88 68,100 50,100 C32,100 15,88 15,65 C15,50 25,42 30,30 C36,40 40,44 44,44 C50,32 48,15 50,0 Z" },
            { "scintille", "M50,0 C54,36 64,46 100,50 C64,54 54,64 50,100 C46,64 36,54 0,50 C36,46 46,36 50,0 Z" },
            { "ticket", "M0,0 H100 V34 A16,16 0 0 0 100,66 V100 H0 V66 A16,16 0 0 0 0,34 Z" }, { "onglet", "M8,0 H92 Q100,0 100,16 V100 H0 V16 Q0,0 8,0 Z" },
        };

        static Geometry DrawnShape(string name, Rect r)
        {
            if (name == "soleil" || name == "engrenage")
            {
                // une étoile à douze branches ; une roue à huit dents
                var pts = new List<double>();
                int n = name == "soleil" ? 24 : 32;
                for (int i = 0; i < n; i++)
                {
                    double a = Math.PI * 2 * i / n - Math.PI / 2, k = name == "soleil" ? (i % 2 == 0 ? .5 : .36) : (i % 4 < 2 ? .5 : .38);
                    pts.Add(.5 + k * Math.Cos(a)); pts.Add(.5 + k * Math.Sin(a));
                }
                return Poly(pts.ToArray(), r);
            }
            string d;
            if (!Drawn.TryGetValue(name ?? "", out d)) return null;
            var g = Geometry.Parse(d).Clone();
            var b = g.Bounds;
            g.Transform = new MatrixTransform(r.Width / b.Width, 0, 0, r.Height / b.Height, r.X - b.X * r.Width / b.Width, r.Y - b.Y * r.Height / b.Height);
            return g;
        }

        static Thickness? DrawnInset(string shape, double w, double h)
        {
            switch (shape)
            {
                case "ruban": case "ticket": return new Thickness(w * .08, 0, w * .08, 0);
                case "trapeze": case "penche": return new Thickness(w * .11, 0, w * .11, 0);
                case "nuage": return new Thickness(w * .12, h * .24, w * .12, h * .06);
                case "chevron": return new Thickness(w * .3, 0, w * .22, 0);
                case "pentagone": return new Thickness(w * .14, h * .28, w * .14, h * .06);
                case "maison": return new Thickness(w * .16, h * .4, w * .16, h * .03);
                case "goutte": case "flamme": return new Thickness(w * .18, h * .42, w * .18, h * .1);
                case "soleil": case "engrenage": case "anneau": case "cible": return new Thickness(w * .2, h * .2, w * .2, h * .2);
                case "couronne": return new Thickness(w * .14, h * .5, w * .14, h * .06);
                case "scintille": return new Thickness(w * .32, h * .32, w * .32, h * .32);
                case "fleche2": return new Thickness(w * .18, h * .3, w * .18, h * .3);
                case "lune": return new Thickness(w * .06, h * .4, w * .36, h * .16);
            }
            return null;
        }

        // ---------------------------------------------------------------- filtres d'image

        static readonly Dictionary<string, ImageSource> filtered = new Dictionary<string, ImageSource>();

        /// <summary>L'image avec son filtre. Elle est calculée une fois, puis gardée.</summary>
        public static ImageSource Picture(string path, string filter)
        {
            var src = Picture(path) as BitmapSource;
            if (src == null || string.IsNullOrEmpty(filter)) return src;
            string key = filter + "|" + path + "|" + File.GetLastWriteTimeUtc(path).Ticks;
            ImageSource done;
            if (filtered.TryGetValue(key, out done)) return done;
            var made = Filter(src, filter);
            if (filtered.Count > 20) filtered.Clear();
            filtered[key] = made;
            return made;
        }

        /// <summary>g gris, s sépia, i négatif, f flou, ff très flou, c contrasté, p gros pixels.</summary>
        public static BitmapSource Filter(BitmapSource src, string f)
        {
            try
            {
                if (f == "f" || f == "ff" || f == "p")
                {
                    double k = Math.Min(1, (f == "f" ? 70.0 : f == "ff" ? 22.0 : 48.0) / Math.Max(1, src.PixelWidth));
                    BitmapSource small = src;
                    while (small.PixelWidth * .5 > src.PixelWidth * k) { small = new WriteableBitmap(new TransformedBitmap(small, new ScaleTransform(.5, .5))); }
                    if (f != "p") { small.Freeze(); return small; }          // agrandie en douceur à l'affichage : c'est le flou
                    int big = 10, w0 = small.PixelWidth, h0 = small.PixelHeight;
                    var a = Pixels(small); var o = new byte[w0 * big * h0 * big * 4];
                    for (int y = 0; y < h0 * big; y++) for (int x = 0; x < w0 * big; x++) Buffer.BlockCopy(a, (y / big * w0 + x / big) * 4, o, (y * w0 * big + x) * 4, 4);
                    return Image(o, w0 * big, h0 * big);
                }
                var p = Pixels(src);
                for (int i = 0; i + 3 < p.Length; i += 4)
                {
                    double b = p[i], g = p[i + 1], r = p[i + 2], l = .114 * b + .587 * g + .299 * r;
                    if (f == "g") b = g = r = l;
                    else if (f == "s") { r = l * 1.12 + 18; g = l * .95 + 6; b = l * .72; }
                    else if (f == "i") { r = 255 - r; g = 255 - g; b = 255 - b; }
                    else if (f == "c") { r = (r - 128) * 1.5 + 128; g = (g - 128) * 1.5 + 128; b = (b - 128) * 1.5 + 128; }
                    p[i] = Byte(b); p[i + 1] = Byte(g); p[i + 2] = Byte(r);
                }
                return Image(p, src.PixelWidth, src.PixelHeight);
            }
            catch { return src; }
        }

        static byte Byte(double v) { return (byte)Math.Max(0, Math.Min(255, v)); }
        static byte[] Pixels(BitmapSource s)
        {
            var c = new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0);
            var p = new byte[c.PixelWidth * c.PixelHeight * 4];
            c.CopyPixels(p, c.PixelWidth * 4, 0);
            return p;
        }
        static BitmapSource Image(byte[] p, int w, int h) { var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, p, w * 4); b.Freeze(); return b; }

        // ---------------------------------------------------------------- icônes

        public static readonly string[] Icons =
        {
            "|Étoile", "|Cœur", "|Éclair", "|Manette", "|Musique", "|Vidéo", "|Appareil photo", "|Micro", "|Casque", "|Son", "|Sourdine", "|Maison",
            "|Roue dentée", "|Marche", "|Message", "|Courrier", "|Personne", "|Groupe", "|Calendrier", "|Horloge", "|Attention", "|Info", "|Question",
            "|Coche", "|Croix", "|Cadenas", "|Cadenas ouvert", "|Globe", "|Wi-Fi", "|Écran", "|Dossier", "|Document", "|Épingle", "|Repère", "|Soleil",
            "|Lune", "|Nuage", "|Compteur", "|Disque", "|Puce", "|Étiquette", "|Drapeau", "|Panier", "|Voiture", "|Avion", "|Pouce", "|Clé", "|Insecte",
            "|Ampoule", "|Lecture", "|Pause", "|Précédent", "|Suivant", "|Actualiser", "|Corbeille", "|Télécharger",
        };
        public static bool IsIcon(string g) { return !string.IsNullOrEmpty(g) && Icons.Any(x => x.Split('|')[0] == g); }

        // ---------------------------------------------------------------- réglages ajoutés

        public static readonly OptDef Aura = Ch("lkaura", "Lumière", "|Aucune", "h|En haut", "o|En bas", "c|Dans un coin", "a|Aurore", "m|Au centre", "v|Vagues"),
            Motif = Ch("lkmotif", "Motif", "|Aucun", "ray|Rayures", "lig|Lignes", "col|Colonnes", "gri|Grille", "poi|Points", "dam|Damier", "cro|Croix", "zig|Zigzag", "vag|Vagues", "eca|Écailles", "bri|Briques", "los|Losanges", "tri|Triangles", "con|Confettis", "eto|Étoiles"),
            MotifTaille = Ch("lkmott", "Taille du motif", "p|Petit", "|Normal", "g|Grand"), Filtre = Ch("lkfiltre", "Filtre de l'image", "|Aucun", "g|Noir et blanc", "s|Sépia", "c|Contrasté", "i|Négatif", "f|Flou", "ff|Très flou", "p|Gros pixels"),
            Voile = Ch("lkvoile", "Assombrir l'image", "|Non", "25|Un peu", "50|Moitié", "70|Beaucoup"), Miroir = Ch("lkret", "Retourner l'image", "|Non", "h|Gauche-droite", "v|Haut-bas"),
            Double = Ch("lkdouble", "Dessin du cadre", "|Simple", "1|Double", "c|Coins seulement", "b|En bas seulement", "g|À gauche seulement"),
            TexteEffet = Ch("lkto", "Effet du texte", "|Aucun", "1|Ombre", "2|Ombre forte", "n|Lueur"), Relief = Ch("lkrel", "Matière", "|Plate", "g|Verre", "b|Brillante", "r|En relief", "c|En creux", "v|Assombrie en bas"),
            Anim = Ch("lkanim", "Animation", "|Aucune", "r|Respire", "c|Clignote", "a|Arc-en-ciel", "t|Tirets qui tournent"), Vis = Ch("lkvis", "Transparence de l'élément", "|Aucune", "80|Légère", "60|Moyenne", "35|Forte"),
            Vie = Ch("lkvie", "Effet animé", "|Aucun", "com|Comètes", "cou|Arc-en-ciel", "ref|Reflet", "hal|Halo", "bra|Braises", "eti|Étincelles", "nei|Neige", "sca|Balayage", "ond|Ondes", "son|Suit le son", "flo|Flotte", "bal|Se balance", "bat|Bat comme un cœur"),
            Clic = Ch("clic", "Effet au clic", "|Aucun", "ond|Onde", "ecl|Éclats", "reb|Rebond", "fla|Flash"), Surv = Ch("surv", "Sous la souris", "|Contour", "gro|Grossit", "lue|Lueur", "pen|Penche"),
            Incl = Ch("lkincl", "Incliner", "|Droit", "-6|-6°", "-3|-3°", "3|3°", "6|6°"), Marge = Ch("lkmarge", "Marge autour du contenu", "|Normale", "5|Petite", "12|Moyenne", "22|Grande"),
            TitreTaille = Ch("lktitt", "Taille du titre", "p|Petite", "|Normale", "g|Grande", "gg|Très grande");

        static IEnumerable<OptDef> Extra2()
        {
            return new[] { O("lktxt2", "Texte : seconde couleur", "text"), Aura, O("lkaurc", "Couleur du halo", "text"), O("lkaurc2", "Seconde couleur du halo", "text"), O("lkgrad3", "Troisième couleur du dégradé", "text"), Motif, O("lkmotc", "Couleur du motif", "text"), MotifTaille, Filtre, Voile, Miroir, Double, O("lkcadre2", "Cadre : seconde couleur", "text"),
                           TexteEffet, O("lkacc", "Couleur des barres et courbes", "text"), Relief, Anim, Vie, Vis, Incl, Marge, TitreTaille, O("lktitc", "Couleur du titre", "text") };
        }

        /// <summary>Les réglages qui n'existent que dans l'onglet « Personnaliser » (la fenêtre d'un widget de groupe reste courte).</summary>
        public static readonly HashSet<string> PanelOnly = new HashSet<string>(More().Concat(Extra2()).Select(o => o.Key));

        // ---------------------------------------------------------------- d'autres styles tout prêts

        public static readonly string[] StyleKinds = { "Sobres", "Verre", "Lumières", "Dégradés", "Néons", "Sans carte", "Ambiances" };

        static LookPreset F(string kind, string name, params string[] kv) { var p = S(name, kv); p.Kind = kind; return p; }

        static void AddStyles(List<LookPreset> l)
        {
            l.AddRange(new[]
            {
                F("Sobres", "Ardoise", "fond", "#1E2533", "cadre", "#3A4252", "lkcoin", "6"), F("Sobres", "Craie", "fond", "#F2F4F8", "cadre", "0", "lkcoin", "22", "lkombre", "1", "lktxt", "#1E2533"),
                F("Sobres", "Minuit", "fond", "#151A28", "lkgrad", "#0A0D15", "lkdir", "v", "cadre", "#2A3245", "lkcoin", "22", "lktxt", "#E6E9EF"), F("Sobres", "Graphite", "fond", "#2A2D34", "lkgrad", "#17191E", "lkdir", "v", "cadre", "0", "lkcoin", "22", "lktxt", "#F2F4F8", "lkombre", "1"),
                F("Sobres", "Soulignée", "fond", "0", "cadre", "#3DA9FF", "lkep", "3", "lkdouble", "b"), F("Sobres", "Liseré", "fond", "#1E2533", "cadre", "#1DB954", "lkep", "5", "lkdouble", "g", "lkcoin", "0"),
                F("Sobres", "Viseur", "fond", "0", "cadre", "#F2F4F8", "lkep", "2", "lkdouble", "c", "lkcoin", "0"), F("Sobres", "Discord", "fond", "#5865F2", "cadre", "0", "lktxt", "#FFFFFF", "lkacc", "#FFFFFF"),

                F("Verre", "Verre fumé", "fond", "#08090E", "lkop", "45", "cadre", "0", "lkcoin", "22", "lkrel", "g", "lktxt", "#F2F4F8", "lkombre", "1"),
                F("Verre", "Verre bleu", "fond", "#3DA9FF", "lkop", "25", "cadre", "0", "lkcoin", "22", "lkrel", "g", "lktxt", "#E6F4FF", "lkacc", "#7CC7FF", "lkombre", "1"),
                F("Verre", "Verre rose", "fond", "#FF5FA8", "lkop", "25", "cadre", "0", "lkcoin", "22", "lkrel", "g", "lktxt", "#FFEAF4", "lkacc", "#FF9CCB", "lkombre", "1"),
                F("Verre", "Verre menthe", "fond", "#2FD6A4", "lkop", "25", "cadre", "0", "lkcoin", "22", "lkrel", "g", "lktxt", "#E4FFF6", "lkacc", "#7CF0CC", "lkombre", "1"),
                F("Verre", "Verre violet", "fond", "#8A5CFF", "lkgrad", "#3DA9FF", "lkop", "25", "cadre", "0", "lkcoin", "22", "lkrel", "g", "lktxt", "#F0EAFF", "lkacc", "#B79CFF", "lkombre", "1"),
                F("Verre", "Verre ambre", "fond", "#FFB84D", "lkop", "25", "cadre", "0", "lkcoin", "22", "lkrel", "g", "lktxt", "#FFF4E0", "lkacc", "#FFD08A", "lkombre", "1"),

                F("Lumières", "Aurore boréale", "fond", "#08111C", "cadre", "0", "lkcoin", "22", "lkaura", "a", "lkaurc", "#1FD6A0", "lkaurc2", "#7A4DFF", "lktxt", "#F0FFFA", "lkacc", "#4FE8BC"),
                F("Lumières", "Nébuleuse", "fond", "#0B0817", "cadre", "0", "lkcoin", "22", "lkaura", "a", "lkaurc", "#E0409A", "lkaurc2", "#3A5BFF", "lktxt", "#FFFFFF", "lkacc", "#FF7CC4"),
                F("Lumières", "Plafonnier", "fond", "#0F131D", "cadre", "0", "lkcoin", "22", "lkaura", "h", "lkaurc", "#6C8CFF", "lktxt", "#F2F4F8", "lkacc", "#8FA8FF"),
                F("Lumières", "Feu de camp", "fond", "#140B08", "cadre", "0", "lkcoin", "22", "lkaura", "o", "lkaurc", "#FF6A2B", "lktxt", "#FFEFE2", "lkacc", "#FF9A5C"),
                F("Lumières", "Coin doré", "fond", "#13110C", "cadre", "0", "lkcoin", "22", "lkaura", "c", "lkaurc", "#E8B04A", "lktxt", "#FFF6E2", "lkacc", "#F0C878"),
                F("Lumières", "Lagon", "fond", "#06141A", "cadre", "0", "lkcoin", "22", "lkaura", "v", "lkaurc", "#1FB8D6", "lkaurc2", "#1F6FD6", "lktxt", "#E8FBFF", "lkacc", "#5CD8EE"),
                F("Lumières", "Marée rose", "fond", "#170A1C", "cadre", "0", "lkcoin", "22", "lkaura", "v", "lkaurc", "#FF6FB5", "lkaurc2", "#7A4DFF", "lktxt", "#FFF0F8", "lkacc", "#FF9CD0"),
                F("Lumières", "Cœur de plasma", "fond", "#0A0716", "cadre", "0", "lkcoin", "22", "lkaura", "m", "lkaurc", "#8A4DFF", "lktxt", "#FFFFFF", "lkacc", "#B79CFF"),

                F("Dégradés", "Océan", "fond", "#1B87C9", "lkgrad", "#0B2F5E", "cadre", "0", "lktxt", "#FFFFFF", "lkacc", "#A6DCFF"), F("Dégradés", "Forêt", "fond", "#2A9258", "lkgrad", "#0F3324", "cadre", "0", "lktxt", "#EAFBF0", "lkacc", "#A6F0C4"),
                F("Dégradés", "Aurore", "fond", "#6C4AD0", "lkgrad", "#1FA39A", "cadre", "0", "lktxt", "#FFFFFF", "lkdir", "h", "lkacc", "#C8FFF4"), F("Dégradés", "Bonbon", "fond", "#FF5FD2", "lkgrad", "#6C4AD0", "cadre", "0", "lkcoin", "22", "lktxt", "#FFFFFF", "lkacc", "#FFE0F7"),
                F("Dégradés", "Menthe", "fond", "#22B3C4", "lkgrad", "#1F8A4C", "cadre", "0", "lktxt", "#FFFFFF", "lkacc", "#D4FFEE"), F("Dégradés", "Braise", "fond", "#E0622E", "lkgrad", "#3A0B0B", "lkdir", "r", "cadre", "0", "lktxt", "#FFF1E6", "lkacc", "#FFD0A6"),
                F("Dégradés", "Pêche", "fond", "#FFB08A", "lkgrad", "#F2688C", "cadre", "0", "lkcoin", "22", "lktxt", "#3A0F1C", "lkacc", "#7A1F3C"), F("Dégradés", "Ultraviolet", "fond", "#4A1FB8", "lkgrad", "#12063A", "cadre", "0", "lkcoin", "22", "lktxt", "#F0E8FF", "lkacc", "#B79CFF"),
                F("Dégradés", "Crépuscule", "fond", "#1B2A6B", "lkgrad", "#6B2A7A", "lkgrad3", "#E0705A", "lkdir", "v", "cadre", "0", "lkcoin", "22", "lktxt", "#FFFFFF", "lkacc", "#FFC2A6"),
                F("Dégradés", "Lavande", "fond", "#D9CCFF", "lkgrad", "#A9C8FF", "cadre", "0", "lkcoin", "22", "lktxt", "#231B45", "lkacc", "#5B3FC4"),

                F("Néons", "Néon vert", "fond", "#06140C", "cadre", "#4CFF7A", "lkep", "2", "lkombre", "n", "lkluc", "#4CFF7A", "lktxt", "#D6FFE2", "lkacc", "#4CFF7A"),
                F("Néons", "Néon orange", "fond", "#1A0E06", "cadre", "#FF7A45", "lkep", "2", "lkombre", "n", "lkluc", "#FF7A45", "lktxt", "#FFE3D6", "lkacc", "#FF7A45"),
                F("Néons", "Néon violet", "fond", "#120A20", "cadre", "#9B6CFF", "lkep", "2", "lkombre", "n", "lkluc", "#9B6CFF", "lktxt", "#E9DFFF", "lkacc", "#9B6CFF"),
                F("Néons", "Fil de lumière", "fond", "#0A0C14", "cadre", "#FF5FD2", "lkcadre2", "#3DA9FF", "lkep", "2", "lkcoin", "22", "lkombre", "nd", "lkluc", "#8A6CFF", "lktxt", "#FFFFFF", "lkacc", "#C08CFF"),
                F("Néons", "Fil d'or", "fond", "#0E0C08", "cadre", "#FFE0A0", "lkcadre2", "#A8741C", "lkep", "2", "lkcoin", "22", "lkombre", "nd", "lkluc", "#E8B04A", "lktxt", "#FFF1D0", "lkacc", "#F0C878"),
                F("Néons", "Cyber", "fond", "#080C14", "cadre", "#22E0F0", "lkcadre2", "#FF3D9A", "lkep", "2", "lkforme", "biseau", "lktxt", "#DFFBFF", "lkpol", "Bahnschrift", "lkacc", "#22E0F0"),
                F("Néons", "Arc-en-ciel", "fond", "#08090E", "cadre", "#FF4D6D", "lkcadre2", "#3DA9FF", "lkep", "3", "lkcoin", "22", "lkanim", "a", "lktxt", "#FFFFFF"),

                F("Sans carte", "Texte lumineux", "fond", "0", "cadre", "0", "lktxt", "#BFE4FF", "lkto", "n", "lkacc", "#3DA9FF"), F("Sans carte", "Texte glacier", "fond", "0", "cadre", "0", "lktxt", "#7CE0FF", "lktxt2", "#8A6CFF", "lkgras", "1", "lkacc", "#7CC7FF"),
                F("Sans carte", "Texte brasier", "fond", "0", "cadre", "0", "lktxt", "#FFD45C", "lktxt2", "#FF4D5E", "lkgras", "1", "lkacc", "#FF8A4D"), F("Sans carte", "Texte bonbon", "fond", "0", "cadre", "0", "lktxt", "#FF8AD0", "lktxt2", "#8A6CFF", "lkgras", "1", "lkacc", "#FF8AD0"),
                F("Sans carte", "Texte menthe", "fond", "0", "cadre", "0", "lktxt", "#C8FF8A", "lktxt2", "#1FD6A0", "lkgras", "1", "lkacc", "#5CE8B0"), F("Sans carte", "Texte argent", "fond", "0", "cadre", "0", "lktxt", "#FFFFFF", "lktxt2", "#7F8AA0", "lkpol", "Bahnschrift", "lkacc", "#C9D1DE"),

                F("Ambiances", "Or", "fond", "#2A1F0A", "lkgrad", "#120D04", "cadre", "#F0D28A", "lkcadre2", "#8A6420", "lkep", "2", "lktxt", "#FFE9B0", "lktxt2", "#E0A840", "lkacc", "#E2B94B"),
                F("Ambiances", "Terminal", "fond", "#050A06", "cadre", "#1F6B35", "lkcoin", "0", "lktxt", "#4CFF7A", "lkpol", "Consolas", "lkacc", "#4CFF7A"),
                F("Ambiances", "Papier", "fond", "#F4EFE2", "cadre", "0", "lkcoin", "6", "lkombre", "1", "lktxt", "#2A2620", "lkpol", "Georgia", "lkacc", "#8A5A2E"),
                F("Ambiances", "Encre", "fond", "#F7F7F5", "cadre", "#111318", "lkep", "2", "lkcoin", "0", "lktxt", "#111318", "lkpol", "Bahnschrift", "lkacc", "#111318"),
                F("Ambiances", "Espace", "fond", "#05060D", "lkgrad", "#10163A", "lkdir", "v", "cadre", "0", "lkcoin", "22", "lkaura", "c", "lkaurc", "#5B4DFF", "lkmotif", "eto", "lkmotc", "#FFFFFF", "lkmott", "p", "lkop", "85", "lktxt", "#E8ECFF", "lkacc", "#9CA8FF"),
                F("Ambiances", "Alerte", "fond", "#5A1218", "lkgrad", "#26070A", "cadre", "#FF5A5E", "lkep", "2", "lkcoin", "22", "lkombre", "nd", "lkluc", "#FF3D44", "lktxt", "#FFE6E6", "lkacc", "#FF8A8C"),
            });
        }

        /// <summary>Les taches de lumière posées sur un fond : des ronds flous, ou des vagues. Rien de flouté pour de vrai, donc rien à payer pendant un jeu.</summary>
        public static void DrawAura(DrawingContext dc, string kind, Rect r, Color a, Color b)
        {
            Action<double, double, double, double, Color, byte> spot = (x, y, rx, ry, c, alpha) =>
            {
                var g = new RadialGradientBrush(new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(alpha, c.R, c.G, c.B), 0), new GradientStop(Color.FromArgb((byte)(alpha * .62), c.R, c.G, c.B), .35), new GradientStop(Color.FromArgb((byte)(alpha * .2), c.R, c.G, c.B), .7), new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1)
                });
                dc.DrawEllipse(g, null, new Point(r.X + r.Width * x, r.Y + r.Height * y), r.Width * rx, r.Height * ry);
            };
            if (kind == "h") spot(.5, -.05, .8, .85, a, 0xB0);
            else if (kind == "o") spot(.5, 1.08, .85, .95, a, 0xC0);
            else if (kind == "c") { spot(0, 0, .85, 1.1, a, 0xA0); spot(1, 1.05, .6, .7, b, 0x50); }
            else if (kind == "m") { spot(.5, .5, .62, .75, a, 0xA8); spot(.5, .5, .95, 1.1, b, 0x40); }
            else if (kind == "a") { spot(.12, .1, .75, 1.0, a, 0xB8); spot(.95, .85, .8, 1.05, b, 0xC0); spot(.6, -.1, .5, .6, b, 0x60); }
            else if (kind == "v")
            {
                for (int i = 0; i < 3; i++)
                {
                    double top = .5 + i * .16, amp = .1 - i * .015, shift = i * .21;
                    var fig = new StreamGeometry();
                    using (var s = fig.Open())
                    {
                        s.BeginFigure(new Point(r.Left, r.Bottom), true, true);
                        for (int k = 0; k <= 24; k++)
                        {
                            double u = k / 24.0;
                            s.LineTo(new Point(r.Left + r.Width * u, r.Top + r.Height * (top + amp * Math.Sin((u * 1.25 + shift) * Math.PI * 2))), false, true);
                        }
                        s.LineTo(new Point(r.Right, r.Bottom), false, false);
                    }
                    fig.Freeze();
                    Color c = i == 0 ? b : i == 1 ? a : b;
                    dc.DrawGeometry(new LinearGradientBrush(Color.FromArgb((byte)(0x60 + i * 0x18), c.R, c.G, c.B), Color.FromArgb(0x20, c.R, c.G, c.B), 90), null, fig);
                }
            }
        }

        // ---------------------------------------------------------------- palettes

        static Palette5 Pal(string name, string colors) { return new Palette5 { Name = name, Colors = colors.Split(' ').Select(x => "#" + x).ToArray() }; }

        public static readonly List<Palette5> Palettes = new List<Palette5>
        {
            Pal("Nuit", "14213D 1F3A66 2B5FC7 5865F2 22303F"), Pal("Océan", "0B2F5E 145A8A 1B87C9 22A0B0 0F3D4C"), Pal("Forêt", "16382A 245C3C 2A9258 5C7F33 3B4428"), Pal("Coucher de soleil", "5B1F57 8E2B86 C23F5E DB5A3C C07412"),
            Pal("Bonbon", "C23F8E 9B4FD0 6C4AD0 3F7FD8 D05A86"), Pal("Feu", "5A1414 8F2020 B83235 D2552B C07412"), Pal("Menthe", "0F4A4A 17706A 1F8A7C 2FA07A 245C5C"), Pal("Automne", "5A2E16 8A4A1C A9671F 6B5A20 7A2E24"),
            Pal("Pastel", "F4C7D0 CFE0F7 D5F0DC F9E6B8 DDD0F5"), Pal("Noir et blanc", "08090E 1E2533 3A4252 F2F4F8 5A6475"), Pal("Rétro", "2B1A4A 7A2E6E C2557A D98A3A 2A6F7A"), Pal("Militaire", "2B321C 3B4428 566038 6B6340 2A2E26"),
            Pal("Cyber", "0A1020 14304F 0F6E7C 8A1F6A 3A1A66"), Pal("Discord et Spotify", "5865F2 1C9C4A 2B2F3A 4650C4 14703A"),
        };

        /// <summary>Répartit des couleurs sur des éléments, de haut en bas et de gauche à droite. Le reste de leur style ne change pas, sauf ce qui cacherait la couleur.</summary>
        public static void Spread(IEnumerable<BlockPlace> places, string[] colors)
        {
            int i = 0;
            foreach (var b in places.OrderBy(p => p.Y).ThenBy(p => p.X))
            {
                foreach (var k in new[] { "lkgrad", "lkgrad3", "lkfimg", "lktxt", "lkmotc" }) Set(b, k, "");
                if (Value(b, "cadre").Length > 1) Set(b, "cadre", "0");
                Set(b, "fond", colors[i++ % colors.Length]);
            }
        }

        static readonly Random dice = new Random();

        /// <summary>Un style tiré au hasard, mais dont les couleurs vont ensemble et dont le texte reste lisible.</summary>
        public static Dictionary<string, string> Surprise()
        {
            // une teinte et une voisine : elles vont toujours ensemble. Pas de motif ni de police au hasard, c'est ce qui rendait le résultat laid.
            double h = dice.Next(360), h2 = (h + new[] { 25, 40, 320, 335 }[dice.Next(4)]) % 360;
            string deep = Code(Hsv(h, .6, .14)), strong = Code(Hsv(h, .68, .82)), near = Code(Hsv(h2, .62, .9)), soft = Code(Hsv(h2, .35, 1)), dark = Code(Hsv(h2, .75, .34));
            var d = new Dictionary<string, string> { { "lktxt", "#FFFFFF" }, { "lkacc", soft }, { "cadre", "0" }, { "lkcoin", "22" } };
            switch (dice.Next(4))
            {
                case 0: d["fond"] = strong; d["lkop"] = "25"; d["lkrel"] = "g"; d["lkombre"] = "1"; break;
                case 1: d["fond"] = deep; d["lkaura"] = Aura.Choices[1 + dice.Next(Aura.Choices.Length - 1)].Split('|')[0]; d["lkaurc"] = strong; d["lkaurc2"] = near; break;
                case 2: d["fond"] = Code(Hsv(h, .7, .62)); d["lkgrad"] = dark; string dir = new[] { "", "h", "v" }[dice.Next(3)]; if (dir.Length > 0) d["lkdir"] = dir; break;
                default: d["fond"] = deep; d["cadre"] = strong; d["lkcadre2"] = near; d["lkep"] = "2"; d["lkombre"] = "nd"; d["lkluc"] = strong; break;
            }
            return d;
        }

        public static Color Hsv(double h, double s, double v)
        {
            Func<double, byte> f = n => { double k = (n + h / 60) % 6; return Byte(255 * (v - v * s * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1)))); };
            return Color.FromRgb(f(5), f(3), f(1));
        }

        public static void ToHsv(Color c, out double h, out double s, out double v)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, max = Math.Max(r, Math.Max(g, b)), d = max - Math.Min(r, Math.Min(g, b));
            h = d == 0 ? 0 : max == r ? 60 * (((g - b) / d + 6) % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
            s = max == 0 ? 0 : d / max; v = max;
        }
    }

    public partial class RegieBoard
    {
        string styleKind = "";

        /// <summary>Les palettes : un clic colore chaque élément choisi, ou tout le tableau.</summary>
        void PalettePart(StackPanel sp, string[] ids)
        {
            sp.Children.Add(new TextBlock { Text = ids.Length == 1 ? "Une palette donne une couleur à chaque élément choisi. Avec un seul, elle en prend une au passage : reclique pour la suivante." : "Un clic répartit ces couleurs sur les éléments.", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12, Margin = new Thickness(0, 2, 0, 6) });
            var row = new WrapPanel();
            foreach (var pl in Look.Palettes)
            {
                var p = pl;
                var body = new StackPanel { Width = 144, Margin = new Thickness(5, 5, 5, 4) };
                var dots = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Height = 22 };
                foreach (var c in p.Colors) { Color col; Look.Hex(c, out col); dots.Children.Add(new Border { Background = new SolidColorBrush(col) }); }
                body.Children.Add(dots);
                var t = Ui.Label(p.Name, 11, Ui.Dim, FontWeights.Normal); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 3, 0, 0);
                body.Children.Add(t);
                var b = Ui.Button(body, () => ApplyPalette(ids, p.Colors), Ui.Hover, Ui.Track, 8);
                b.Margin = new Thickness(0, 0, 5, 5);
                row.Children.Add(b);
            }
            sp.Children.Add(row);
        }

        public void ApplyPalette(string[] ids, string[] colors)
        {
            var places = ids.Select(x => Blocks.Find(layout, x)).Where(x => x != null && Blocks.KindOf(x.Id) != Widgets.Cadre).ToList();
            if (places.Count == 1) { int at = Array.IndexOf(colors, Look.Value(places[0], "fond")); colors = new[] { colors[(at + 1) % colors.Length] }; }
            Look.Spread(places, colors);
            foreach (var b in places) if (Blocks.IsWidget(b.Id)) RebuildWidget(b.Id);
            SaveLayout(); ApplyLayout();
        }

        /// <summary>Tout ce qui est posé devant : à quoi s'appliquent une palette ou un style quand rien n'est choisi.</summary>
        string[] WholeBoard() { return Blocks.Placed(layout).Where(b => !Blocks.Back(b) && b.Id != Blocks.Streams).Select(b => b.Id).ToArray(); }

        void IconRow(StackPanel sp, string now, Action<string> set, bool none)
        {
            sp.Children.Add(PanelTitle("Icône"));
            var row = new WrapPanel();
            if (none) { var n = Mini(none ? "Sans" : "", () => set(""), now.Length == 0); n.Margin = new Thickness(0, 0, 5, 5); row.Children.Add(n); }
            foreach (var x in Look.Icons)
            {
                string g = x.Split('|')[0];
                var ic = Ui.Glyph(g, 15, Ui.Text); ic.Margin = new Thickness(6, 5, 6, 5);
                var t = Ui.Button(ic, () => set(g), Ui.Hover, Ui.Track, 7);
                t.BorderThickness = new Thickness(1.5); t.BorderBrush = g == now ? Brushes.White : Brushes.Transparent;
                t.Margin = new Thickness(0, 0, 4, 4); t.ToolTip = x.Split('|')[1];
                row.Children.Add(t);
            }
            sp.Children.Add(row);
        }

        // ---------------------------------------------------------------- n'importe quelle couleur

        /// <summary>Garde les dernières couleurs choisies à la main, pour les reprendre ailleurs.</summary>
        public void RememberColor(string code)
        {
            config.LastColors.Remove(code);
            config.LastColors.Insert(0, code);
            while (config.LastColors.Count > 10) config.LastColors.RemoveAt(10);
        }

        /// <summary>Un carré de nuances et une bande de teintes. La couleur s'applique quand on lâche la souris.</summary>
        FrameworkElement ColorPicker(string now, Action<string> set)
        {
            Color c;
            double h, s, v;
            if (!Look.Hex(now, out c)) c = ((SolidColorBrush)Ui.Accent).Color;
            Look.ToHsv(c, out h, out s, out v);
            const double W = 250, H = 120;
            var hue = new SolidColorBrush(Look.Hsv(h, 1, 1));
            var square = new Grid { Width = W, Height = H, Cursor = Cursors.Cross, Background = hue, ClipToBounds = true };
            square.Children.Add(new Border { Background = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0) });
            square.Children.Add(new Border { Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90) });
            var dot = new System.Windows.Shapes.Ellipse { Width = 12, Height = 12, Stroke = Brushes.White, StrokeThickness = 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
            square.Children.Add(dot);
            var rainbow = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            for (int i = 0; i <= 6; i++) rainbow.GradientStops.Add(new GradientStop(Look.Hsv(i * 60 % 360, 1, 1), i / 6.0));
            var band = new Grid { Width = W, Height = 16, Margin = new Thickness(0, 6, 0, 0), Background = rainbow, Cursor = Cursors.Hand, ClipToBounds = true };
            var mark = new Border { Width = 4, Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false };
            band.Children.Add(mark);
            var show = new Border { Width = 44, CornerRadius = new CornerRadius(8), Margin = new Thickness(8, 0, 0, 0) };
            Action paint = () =>
            {
                hue.Color = Look.Hsv(h, 1, 1);
                show.Background = new SolidColorBrush(Look.Hsv(h, s, v));
                dot.Margin = new Thickness(s * W - 6, (1 - v) * H - 6, 0, 0);
                mark.Margin = new Thickness(h / 360 * (W - 4), 0, 0, 0);
            };
            Action<FrameworkElement, Action<Point>> track = (el, move) =>
            {
                el.MouseLeftButtonDown += (o, e) => { e.Handled = true; el.CaptureMouse(); move(e.GetPosition(el)); paint(); };
                el.MouseMove += (o, e) => { if (el.IsMouseCaptured) { move(e.GetPosition(el)); paint(); } };
                el.MouseLeftButtonUp += (o, e) => { if (!el.IsMouseCaptured) return; e.Handled = true; el.ReleaseMouseCapture(); string code = Look.Code(Look.Hsv(h, s, v)); RememberColor(code); set(code); };
            };
            track(square, p => { s = Math.Max(0, Math.Min(1, p.X / W)); v = 1 - Math.Max(0, Math.Min(1, p.Y / H)); });
            track(band, p => h = Math.Max(0, Math.Min(359.9, p.X / W * 360)));
            paint();
            var left = new StackPanel(); left.Children.Add(square); left.Children.Add(band);
            var all = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 6) };
            all.Children.Add(left); all.Children.Add(show);
            return all;
        }
    }
}
