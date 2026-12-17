using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace MyDashboard
{
    /// <summary>
    /// Le style visuel de tout MyDashboard : fond, halos, cartes, coins, couleurs d'accent.
    /// Les valeurs vont dans les ressources de l'application : tout ce qui s'y réfère change aussitôt, sans relancer.
    /// </summary>
    public static class Skin
    {
        public class Def
        {
            public string Id, Name, Blurb;
            public Color[] Bg;                    // dégradé du fond, du coin haut gauche au coin bas droit
            public Color[] Accent;                // null : chaque outil garde sa couleur
            public Color[] Halo;                  // null : les couleurs de l'accent
            public double Glow = 1;               // force des halos (0 : aucun)
            public Color Pop;                     // menus, bulles, petites fenêtres
            public Color Sub, Faint;              // textes secondaires
            public byte Fill = 0x0B, Line = 0x14, Side = 0x0C;
            public bool Glass, Neon;              // cartes en verre ; bord des cartes aux couleurs de l'accent
            public double Card = 16, Btn = 12;
        }

        static Color C(int v) { return Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v); }
        static Color[] L(params int[] v) { return v.Select(C).ToArray(); }

        static Def D(string id, string name, string blurb, Color[] bg, Color[] accent, double glow, int pop, int sub, int faint)
        {
            return new Def { Id = id, Name = name, Blurb = blurb, Bg = bg, Accent = accent, Glow = glow, Pop = C(pop), Sub = C(sub), Faint = C(faint) };
        }

        public static readonly List<Def> All = Make();

        static List<Def> Make()
        {
            var l = new List<Def>
            {
                D("", "Origine", "Bleu nuit, une couleur par outil", L(0x0C0F1A, 0x10132A, 0x0B121C), null, 1, 0x1D1B2E, 0x9AA0B4, 0x6B7086),
                D("verre", "Verre", "Cartes de verre, grands halos", L(0x0E1730, 0x1C1640, 0x0B2236), null, 2.1, 0x1F2240, 0xAEB5CE, 0x7F87A6),
                D("aurore", "Aurore", "Vert et violet, comme une nuit polaire", L(0x061A1C, 0x0D1530, 0x1C0F36), L(0x0D9488, 0x3B82F6, 0x8B5CF6), 1.7, 0x14203A, 0x9DB3BE, 0x6B8190),
                D("neon", "Néon", "Presque noir, traits fins lumineux", L(0x07050E, 0x0D0718, 0x060A14), L(0xC026D3, 0x7C3AED, 0x0891B2), 1.1, 0x150D22, 0xA99FC0, 0x756B8C),
                D("couchant", "Couchant", "Prune et orange de fin de journée", L(0x1D0D26, 0x2A1024, 0x24120F), L(0xBE185D, 0xDB4B4B, 0xD97706), 1.5, 0x2B1526, 0xC0A5B0, 0x8D717C),
                D("ocean", "Océan", "Bleu profond et turquoise", L(0x04121F, 0x061D33, 0x04202A), L(0x1D6FD1, 0x0891B2, 0x0D9488), 1.3, 0x0B2338, 0x96AFC2, 0x657F93),
                D("foret", "Forêt", "Sapin et mousse", L(0x07130E, 0x0C1D16, 0x0D180C), L(0x15803D, 0x0F9466, 0x65A30D), 1.1, 0x12251C, 0x9DB5A6, 0x6C8476),
                D("cerisier", "Cerisier", "Rose doux sur nuit violette", L(0x170E1C, 0x23112A, 0x1A0F22), L(0xBE4B86, 0xD1568F, 0x9B6BD6), 1.3, 0x2A1730, 0xC2A9BC, 0x8D7588),
                D("ornoir", "Or noir", "Noir et doré, sobre", L(0x0B0A08, 0x14110B, 0x0A0908), L(0x86601A, 0xA1761C, 0xB58524), .8, 0x1D1810, 0xB5AC98, 0x827A68),
                D("noir", "Noir", "Vrai noir, sans halo", L(0x000000, 0x000000, 0x000000), null, 0, 0x141418, 0x9C9FA8, 0x6C6F79),
                D("graphite", "Graphite", "Gris neutre, très calme", L(0x16181C, 0x1A1C21, 0x15171A), L(0x566579, 0x64748B, 0x74859C), 0, 0x24272E, 0xA2A7B1, 0x757B87),
                D("terminal", "Terminal", "Vert sur noir, coins droits", L(0x020503, 0x040A06, 0x020503), L(0x15803D, 0x16933F, 0x2C9E4B), .6, 0x0B160E, 0x86B394, 0x5C8268),
            };
            Func<string, Def> f = id => l.First(x => x.Id == id);
            f("verre").Glass = true; f("verre").Card = 20; f("verre").Btn = 14; f("verre").Side = 0x14;
            f("neon").Neon = true; f("neon").Fill = 0x07; f("neon").Side = 0x06;
            f("noir").Fill = 0x10; f("noir").Line = 0x1C; f("noir").Side = 0x0A;
            f("graphite").Card = 10; f("graphite").Btn = 8; f("graphite").Fill = 0x0A;
            f("terminal").Card = 4; f("terminal").Btn = 4; f("terminal").Neon = true; f("terminal").Fill = 0x06; f("terminal").Side = 0x05;
            f("ornoir").Neon = true; f("ornoir").Card = 12; f("ornoir").Btn = 9;
            return l;
        }

        public static Def Get(string id) { return All.FirstOrDefault(x => x.Id == (id ?? "")) ?? All[0]; }

        // ---------------------------------------------------------------- le style en cours et ses retouches

        public const string PerTool = "outil";

        public static Def Now = All[0];
        static string accent = "", halo = "", corners = "";

        public static Color Mix(Color a, Color b, double t)
        {
            return Color.FromRgb((byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));
        }

        static double Linear(byte v) { double x = v / 255.0; return x <= .03928 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4); }
        static double Lum(Color c) { return .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B); }
        /// <summary>Contraste entre deux couleurs, de 1 (pareilles) à 21 (noir et blanc).</summary>
        public static double Contrast(Color a, Color b) { double x = Lum(a), y = Lum(b); return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05); }

        public static Color? Parse(string hex)
        {
            int v;
            return hex != null && hex.Length == 7 && hex[0] == '#' && int.TryParse(hex.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) ? C(v) : (Color?)null;
        }

        /// <summary>Trois couleurs autour d'une seule : assombries s'il le faut pour que le texte blanc des boutons reste lisible, éclaircies si elles se perdent dans le noir.</summary>
        public static Color[] From(Color c)
        {
            while (Contrast(c, Colors.White) < 3.2) c = Mix(c, Colors.Black, .06);
            while (Contrast(c, Colors.Black) < 2.6) c = Mix(c, Colors.White, .06);
            return new[] { Mix(c, Colors.Black, .15), c, Mix(c, Colors.White, .12) };
        }

        /// <summary>Les couleurs à utiliser pour un outil : les siennes, celles du style, ou celle choisie à la main.</summary>
        public static Color[] Pick(Color[] tool) { return Pick(Now, accent, tool); }

        static Color[] Pick(Def d, string choice, Color[] tool)
        {
            if (choice == PerTool) return tool;
            var own = Parse(choice);
            return own != null ? From(own.Value) : d.Accent ?? tool;
        }

        /// <summary>Force des halos : celle du style, ou le choix de l'utilisateur.</summary>
        public static double Glow { get { return halo == "0" ? 0 : halo == "1" ? .8 : halo == "2" ? 2.2 : Now.Glow; } }

        public static Color[] Halos(Color[] a) { return accent == "" && Now.Halo != null ? Now.Halo : a; }

        static Brush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        static Brush White(byte a) { return Solid(Color.FromArgb(a, 255, 255, 255)); }
        static Brush Fade(Color a, Color b) { var g = new LinearGradientBrush(a, b, new Point(0, 0), new Point(1, 1)); g.Freeze(); return g; }

        static Brush Ground(Def d)
        {
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            g.GradientStops.Add(new GradientStop(d.Bg[0], 0)); g.GradientStops.Add(new GradientStop(d.Bg[1], .55)); g.GradientStops.Add(new GradientStop(d.Bg[2], 1));
            g.Freeze(); return g;
        }

        static Brush CardFill(Def d) { return d.Glass ? Fade(Color.FromArgb(0x26, 255, 255, 255), Color.FromArgb(0x0A, 255, 255, 255)) : White(d.Fill); }
        static Brush CardLine(Def d) { return d.Glass ? Fade(Color.FromArgb(0x55, 255, 255, 255), Color.FromArgb(0x12, 255, 255, 255)) : White(d.Line); }
        static Brush NeonLine(Color[] a) { return Fade(Ui.Alpha(Ui.Lighten(a[0], .2), 0xB0), Ui.Alpha(Ui.Lighten(a[2], .2), 0x48)); }

        /// <summary>Le bord des cartes quand il prend la couleur de la page affichée ; null : celui du style suffit.</summary>
        public static Brush PageLine(Color[] a) { return Now.Neon ? NeonLine(a) : null; }

        /// <summary>Applique le style des réglages à toute l'application.</summary>
        public static void Apply(Settings s)
        {
            Now = Get(s.Style); accent = s.StyleAccent ?? ""; halo = s.StyleHalo ?? ""; corners = s.StyleCorners ?? "";
            if (accent != "" && accent != PerTool && Parse(accent) == null) accent = "";
            var r = Application.Current.Resources;
            r["ShellBg"] = Ground(Now);
            r["Pop"] = Solid(Now.Pop);
            r["SubText"] = Solid(Now.Sub); r["FaintText"] = Solid(Now.Faint);
            r["SideFill"] = White(Now.Side);
            r["CardFill"] = CardFill(Now); r["CardLine"] = CardLine(Now);
            double card = corners == "d" ? 5 : corners == "r" ? 24 : Now.Card, btn = corners == "d" ? 4 : corners == "r" ? 18 : Now.Btn;
            r["CardRadius"] = new CornerRadius(card); r["TileRadius"] = new CornerRadius(card > 6 ? card + 2 : card);
            r["BtnRadius"] = new CornerRadius(btn); r["SegRadius"] = new CornerRadius(Math.Max(3, btn - 3)); r["NavRadius"] = new CornerRadius(Math.Max(3, btn - 2));
            foreach (var kv in made.ToList()) r[kv.Key] = kv.Value();
        }

        // ---------------------------------------------------------------- pastilles des outils : elles suivent le style même déjà dessinées

        static readonly HashSet<string> palettes = new HashSet<string>();
        static readonly Dictionary<string, Func<object>> made = new Dictionary<string, Func<object>>();
        static string Key(Color[] c) { return string.Join("", c.Select(x => x.ToString())); }

        /// <summary>Retient les couleurs des outils : les autres (rouge d'une alerte, vert d'un bon état) ne changent jamais.</summary>
        public static void Know(IEnumerable<Module> modules) 
        {
            foreach (var m in modules) palettes.Add(Key(m.Colors));
            // en-têtes de Mon PC et de Trafic réseau, un peu différents de la couleur de leur outil
            palettes.Add(Key(L(0x6366F1, 0x8B5CF6, 0x06B6D4))); palettes.Add(Key(L(0x0EA5E9, 0x6366F1, 0x22D3EE)));
        }

        static void Bind(FrameworkElement e, DependencyProperty p, string key, Func<object> make)
        {
            if (!made.ContainsKey(key)) { made[key] = make; Application.Current.Resources[key] = make(); }
            e.SetResourceReference(p, key);
        }

        /// <summary>Colore une pastille. Vrai si c'est celle d'un outil (elle suivra le style).</summary>
        public static bool Paint(Border b, Color[] colors, double size)
        {
            string k = Key(colors);
            if (ReferenceEquals(colors, Modules.Alarm) || !palettes.Contains(k)) return false;
            Bind(b, Border.BackgroundProperty, "tile" + k, () => Ui.Gradient(Pick(colors)));
            Bind(b, UIElement.EffectProperty, "tileFx" + k + size.ToString(CultureInfo.InvariantCulture), () =>
            {
                var fx = new DropShadowEffect { Color = Pick(colors)[1], BlurRadius = size * .45, ShadowDepth = 0, Opacity = .55 }; fx.Freeze(); return fx;
            });
            return true;
        }

        /// <summary>Donne à un cadre fait en code le fond, le bord et les coins des cartes du style.</summary>
        public static void Dress(Border b, string radius = "CardRadius")
        {
            b.SetResourceReference(Border.BackgroundProperty, "CardFill");
            b.SetResourceReference(Border.BorderBrushProperty, "CardLine");
            b.SetResourceReference(Border.CornerRadiusProperty, radius);
        }

        // ---------------------------------------------------------------- aperçu d'un style, dessiné en petit

        static readonly Color[] SampleTool = { Modules.C("#3B82F6"), Modules.C("#6366F1"), Modules.C("#A855F7") };
        static readonly Color[][] SampleTools = { SampleTool, new[] { Modules.C("#047857"), Modules.C("#10B981"), Modules.C("#34D399") }, new[] { Modules.C("#DC2626"), Modules.C("#EF4444"), Modules.C("#F87171") }, new[] { Modules.C("#B45309"), Modules.C("#F59E0B"), Modules.C("#FBBF24") } };

        static void Put(Canvas c, FrameworkElement e, double x, double y, double w, double h) { e.Width = w; e.Height = h; Canvas.SetLeft(e, x); Canvas.SetTop(e, y); c.Children.Add(e); }
        static Border Box(Brush fill, double radius) { return new Border { Background = fill, CornerRadius = new CornerRadius(radius) }; }

        static Brush Halo(Color c, double a)
        {
            var b = new RadialGradientBrush(); byte x = (byte)Math.Min(255, a);
            b.GradientStops.Add(new GradientStop(Ui.Alpha(c, x), 0)); b.GradientStops.Add(new GradientStop(Ui.Alpha(c, 0), 1)); b.Freeze(); return b;
        }

        /// <summary>Une petite fenêtre MyDashboard aux couleurs d'un style (160 × 100).</summary>
        public static FrameworkElement Preview(Def d)
        {
            var main = Pick(d, "", SampleTool);
            var c = new Canvas { Width = 160, Height = 100, ClipToBounds = true, Background = Ground(d), IsHitTestVisible = false };
            if (d.Glow > 0)
            {
                var h = d.Halo ?? main;
                Put(c, new Ellipse { Fill = Halo(h[0], 0x50 * d.Glow) }, -30, -55, 120, 120);
                Put(c, new Ellipse { Fill = Halo(h[2], 0x38 * d.Glow) }, 90, -45, 100, 100);
                Put(c, new Ellipse { Fill = Halo(h[1], 0x40 * d.Glow) }, 80, 40, 130, 130);
            }
            Put(c, Box(White(d.Side), 0), 0, 0, 34, 100);
            for (int i = 0; i < 4; i++)
            {
                var t = Pick(d, "", SampleTools[i]);
                Put(c, Box(i == 0 ? Ui.Gradient(t) : Solid(Ui.Alpha(t[1], 0x90)), 2.5), 6, 12 + i * 13, 8, 8);
                Put(c, Box(White((byte)(i == 0 ? 0xD0 : 0x50)), 1.2), 17, 14.5 + i * 13, i % 2 == 0 ? 12 : 9, 2.6);
            }
            Put(c, Box(White(0xE6), 1.6), 43, 11, 38, 5);
            Put(c, Box(Solid(d.Faint), 1), 43, 19, 56, 2.4);
            double r = Math.Min(8, d.Card * .4);
            for (int i = 0; i < 2; i++)
            {
                double x = 43 + i * 56;
                var card = Box(CardFill(d), r); card.BorderThickness = new Thickness(1); card.BorderBrush = d.Neon ? NeonLine(main) : CardLine(d);
                Put(c, card, x, 28, 50, 38);
                Put(c, Box(Ui.Gradient(Pick(d, "", SampleTools[i + 1])), Math.Min(3.5, r)), x + 7, 35, 11, 11);
                Put(c, Box(White(0xC8), 1), x + 7, 51, 24, 2.8);
                Put(c, Box(Solid(d.Sub), 1), x + 7, 57, 34, 2);
            }
            Put(c, Box(Ui.Gradient(main), Math.Min(7, d.Btn * .5)), 43, 75, 36, 14);
            Put(c, Box(White(0xF0), 1), 52, 81, 18, 2.4);
            var ghost = Box(White(0x0B), Math.Min(7, d.Btn * .5)); ghost.BorderBrush = White(0x24); ghost.BorderThickness = new Thickness(1);
            Put(c, ghost, 84, 75, 30, 14);
            return c;
        }
    }
}
