using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.RegieApp
{
    /// <summary>Une ligne d'un widget en liste, donnée à toutes les présentations : nom, valeur, détail, part (0 à 1), moment.</summary>
    public class LookItem
    {
        public string Name = "", Value = "", Sub = "", When = "";
        public double Share;
        public Color? Tint;
        public bool Alert;
        public Action Click, Right;
    }

    /// <summary>Les présentations ajoutées à chaque widget (en plus de celles d'origine).</summary>
    public static class Shows
    {
        static readonly string[] Say = { "neon|Néon", "deg|Dégradé vivant", "halo|Halo", "volets|Volets", "mat|Points lumineux", "holo|Hologramme" };
        static readonly string[] Meter = { "vag|Vague", "arc|Demi-cercle", "neon|Néon", "pouls|Pouls", "hex|Ruche", "therm|Thermomètre", "orbe|Orbe" };
        static readonly string[] Shares = { "pod|Podium", "bul|Bulles", "cer|Cercles", "col|Colonnes", "tube|Tubes", "car|Un par un" };
        static readonly string[] Lines = { "fil|Fil lumineux", "car|Un par un", "gare|Panneau de gare", "con|Console", "tui|Tuiles" };
        static readonly string[] Volume = { "vag|Vague", "arc|Demi-cercle", "aiguille|Aiguille", "pts|Points", "neon|Tube néon", "orbe|Orbe" };

        static string[] J(params object[] parts) { return parts.SelectMany(p => p is string ? new[] { (string)p } : (string[])p).ToArray(); }

        static readonly Dictionary<string, string[]> Extra = new Dictionary<string, string[]>
        {
            { Widgets.Morceau, new[] { "flou|Verre", "halo|Halo", "anneau|Anneau", "cas|Cassette", "egal|Égaliseur", "onde|Onde", "cd|Disque irisé", "radio|Radio", "neon|Enseigne", "defil|Défilant" } },
            { Widgets.VolGen, Volume }, { Widgets.VolApp, Volume },
            { Widgets.Onde, new[] { "pts|Points", "mir|Miroir", "mont|Montagnes", "flam|Flammes", "ann|Anneau lisse" } },
            { Widgets.Ecoutes, Lines },
            { Widgets.Heure, J("neon|Néon", "seg|Réveil", "mat|Points lumineux", "orb|Orbites", "jour|Cadran du jour", "rad|Radar", "vag|Remplie", "deg|Dégradé vivant", "halo|Halo", "holo|Hologramme") },
            { Widgets.Ailleurs, J("neon|Néon", "seg|Réveil", "mat|Points lumineux", "orb|Orbites", "jour|Cadran du jour", "rad|Radar", "vag|Remplie", "deg|Dégradé vivant", "halo|Halo", "holo|Hologramme") },
            { Widgets.Date, J("sem|Semaine", "mois|Mois en rond", Say) },
            { Widgets.Rebours, new[] { "ann|Anneaux", "volets|Volets", "neon|Néon", "sab|Sablier", "holo|Hologramme" } },
            { Widgets.Chrono, J("ann|Cadran", Say) }, { Widgets.Alarme, J("cloche|Cloche", Say) }, { Widgets.TempsJeu, Say }, { Widgets.Jeu, Say }, { Widgets.Debit, J("flux|Flux", Say) },
            { Widgets.Temoin, J("voy|Voyant", Say) }, { Widgets.Poste, Say }, { Widgets.Texte, Say }, { Widgets.Compteur, Say },
            { Widgets.Minuteurs, new[] { "cer|Cercles", "tube|Tubes", "car|Un par un", "tui|Tuiles" } },
            { Widgets.Mesure, Meter }, { Widgets.Disque, Meter }, { Widgets.Progres, J(Meter, "led|Barres") },
            { Widgets.Courbe, new[] { "neon|Néon", "bar|Barres", "pouls|Pouls", "mont|Montagnes" } },
            { Widgets.Anneaux, new[] { "arc|Arcs", "tube|Tubes", "rad|Radar", "orbe|Orbes" } },
            { Widgets.Mois, new[] { "pas|Pastilles", "rond|En rond", "neon|Néon" } },
            { Widgets.Lune, new[] { "nuit|Nuit étoilée", "pha|Les phases" } }, { Widgets.Soleil, new[] { "hor|Horizon", "cad|Cadran" } },
            { Widgets.Pomodoro, new[] { "sab|Sablier", "vag|Vague", "pts|Minutes", "neon|Néon" } }, { Widgets.Rappel, new[] { "gou|Goutte", "ann|Anneau", "vag|Vague" } },
            { Widgets.SemaineJeu, new[] { "aire|Courbe", "rad|Radar", "tube|Tubes", "cer|Cercles" } },
            { Widgets.TopJeux, Shares }, { Widgets.Gourmands, Shares }, { Widgets.Parole, Shares }, { Widgets.Bilan, Shares },
            { Widgets.Batteries, new[] { "cer|Cercles", "col|Colonnes", "tube|Tubes", "bul|Bulles", "car|Un par un" } },
            { Widgets.Records, new[] { "tro|Trophées", "car|Un par un", "con|Console", "gare|Panneau de gare" } },
            { Widgets.Derniere, new[] { "aff|Affiche", "neon|Néon", "holo|Hologramme" } },
            { Widgets.Score, new[] { "volets|Volets", "neon|Néon", "col|Colonnes" } }, { Widgets.Roue, new[] { "neon|Néon", "amp|Ampoules" } },
            { Widgets.Habitude, new[] { "fla|Flammes", "neon|Néon", "esc|Escalier" } }, { Widgets.Reflexe, new[] { "cible|Cible", "feu|Feu tricolore" } },
            { Widgets.Tirage, new[] { "neon|Néon", "verre|Verre" } },
            { Widgets.Anniv, new[] { "gat|Gâteau", "car|Un par un", "fil|Fil lumineux", "tui|Tuiles" } },
            { Widgets.Prix, new[] { "eti|Étiquette", "neon|Néon", "aire|Lumineux", "holo|Hologramme" } },
            { Widgets.Heures, new[] { "col|Colonnes", "ciel|Bande de ciel" } }, { Widgets.Meteo, new[] { "scene|Scène animée", "neon|Néon" } },
            { Widgets.Journal, Lines }, { Widgets.Veille, Lines }, { Widgets.Msgs, J("chat|Bulles", Lines) }, { Widgets.SrvList, J("voy|Voyants", Lines) },
            { Widgets.Serveur, new[] { "rad|Radar", "neon|Néon", "con|Console" } },
            { Widgets.Salon, new[] { "orb|En cercle", "bulles|Bulles", "scene|Scène" } }, { Widgets.Personne, new[] { "onde|Ondes", "jauge|Jauge" } },
            { Widgets.Note, new[] { "pap|Papier", "con|Console", "neon|Néon" } }, { Widgets.Memo, new[] { "pap|Papier", "con|Console", "neon|Néon" } },
            { Widgets.Liste, new[] { "ann|Anneau", "pas|Pastilles", "pap|Papier", "con|Console" } },
            { Widgets.Diapo, new[] { "zoom|Zoom lent", "glis|Glissement", "pola|Polaroid" } }, { Widgets.Clips, new[] { "une|À l'affiche", "film|Pellicule" } },
            { Widgets.Lanceur, new[] { "rond|Ronds", "dock|Barre", "une|À l'affiche" } }, { Widgets.Lumiere, new[] { "sol|Soleil", "arc|Demi-cercle", "vag|Vague" } },
            { Widgets.Ciel, new[] { "luc|Lucioles", "bra|Braises", "syn|Horizon néon", "hyp|Hyperespace" } },
            { Widgets.Act, new[] { "neon|Néon", "verre|Verre", "touche|Touche", "rond|Rond", "deg|Dégradé vivant", "orbite|Orbite", "pouls|Pouls", "liq|Liquide", "holo|Hologramme", "barre|Languette" } },
        };

        /// <summary>Le premier choix, pour les widgets qui n'avaient qu'une présentation.</summary>
        static string First(string kind) { return kind == Widgets.Diapo ? "|Fondu" : kind == Widgets.Clips ? "|Mosaïque" : kind == Widgets.Lanceur ? "|Affiches" : "|Normale"; }

        /// <summary>Le réglage qui porte la présentation : quelques widgets avaient déjà le leur.</summary>
        public static string Key(string kind) { return kind == Widgets.Onde || kind == Widgets.Progres || kind == Widgets.Ciel ? "s" : kind == Widgets.Salon ? "style" : "allure"; }
        public static string Of(BlockPlace b) { return Widgets.Get(b, Key(Blocks.KindOf(b.Id))); }
        public static string[] For(string kind) { string[] l; return Extra.TryGetValue(kind, out l) ? l : new string[0]; }
        /// <summary>Cette présentation fait-elle partie des nouvelles ?</summary>
        public static bool Is(BlockPlace b) { string how = Of(b); return how.Length > 0 && For(Blocks.KindOf(b.Id)).Any(x => x.Split('|')[0] == how); }
        /// <summary>Toutes les nouvelles présentations, une par une : genre, valeur et nom.</summary>
        public static List<string[]> All() { return Extra.SelectMany(x => x.Value.Select(v => new[] { x.Key, v.Split('|')[0], v.Split('|')[1] })).ToList(); }
        public static int Count { get { return Extra.Values.Sum(x => x.Length); } }

        public static void Extend(string kind, List<OptDef> l)
        {
            var more = For(kind);
            if (more.Length == 0) return;
            var o = l.FirstOrDefault(x => x.Key == Key(kind));
            if (o != null) o.Choices = o.Choices.Concat(more).ToArray();
            else l.Insert(0, new OptDef { Key = "allure", Label = "Présentation", Type = "choice", Hint = "Dans « Organiser », onglet « Personnaliser », les présentations se choisissent en image.", Choices = new[] { First(kind) }.Concat(more).ToArray() });
        }
    }

    /// <summary>Les effets de lumière communs : néon, eau, reflet, comète, étincelles. « t » est le temps en secondes.</summary>
    public static class Fx
    {
        public static double Dice(int i) { double x = Math.Sin(i * 127.1 + 11.7) * 43758.5453; return x - Math.Floor(x); }
        public static double Wrap(double x) { return x - Math.Floor(x); }
        /// <summary>De 0 à 1 et retour, en douceur.</summary>
        public static double Breath(double t, double period) { return .5 - .5 * Math.Cos(t / period * Math.PI * 2); }
        public static Brush B(Color c, double a = 1) { return new SolidColorBrush(Ink.Fade(c, a)); }
        public static Color Lighter(Color c, double k) { return Ink.Mix(c, Colors.White, k); }
        public static Color Darker(Color c, double k) { return Ink.Mix(c, Colors.Black, k); }
        public static Color Spin(Color c, double deg) { double h, s, v; Look.ToHsv(c, out h, out s, out v); return Look.Hsv(((h + deg) % 360 + 360) % 360, s, v); }

        public static void Glow(DrawingContext dc, double x, double y, double r, Color c, double a)
        {
            if (r < 1) return;
            dc.DrawEllipse(new RadialGradientBrush(new GradientStopCollection { new GradientStop(Ink.Fade(c, a), 0), new GradientStop(Ink.Fade(c, a * .35), .45), new GradientStop(Ink.Fade(c, 0), 1) }), null, new Point(x, y), r, r);
        }

        /// <summary>Un texte aussi grand que la place le permet, sans le dessiner.</summary>
        public static FormattedText Fit(string s, Typeface face, double maxW, double maxH, double biggest, Brush c)
        {
            if (string.IsNullOrEmpty(s)) s = " ";
            var f = new FormattedText(s, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 100, c);
            double size = Math.Min(biggest, Math.Min(maxW / Math.Max(1, f.WidthIncludingTrailingWhitespace), maxH / Math.Max(1, f.Height)) * 100);
            if (size < 8) { size = 8; f.MaxTextWidth = Math.Max(8, maxW * 100 / 8); f.MaxLineCount = 1; f.Trimming = TextTrimming.CharacterEllipsis; }
            f.SetFontSize(size);
            if (f.MaxLineCount == 1) f.MaxTextWidth = Math.Max(8, maxW);
            return f;
        }

        /// <summary>Un texte en tube de néon : halo large, halo serré, cœur presque blanc. Rend sa taille.</summary>
        public static double Neon(DrawingContext dc, string s, double cx, double cy, double maxW, double maxH, Color c, Typeface face, double power = 1, double biggest = 400, TextAlignment al = TextAlignment.Center)
        {
            if (maxW < 6 || maxH < 6 || string.IsNullOrEmpty(s)) return 0;
            var f = Fit(s, face, maxW * .96, maxH, biggest, Brushes.White);
            double size = f.Height / 1.33, x = al == TextAlignment.Left ? cx : al == TextAlignment.Right ? cx - f.Width : cx - f.Width / 2;
            var g = f.BuildGeometry(new Point(x, cy - f.Height / 2));
            g.Freeze();
            foreach (var k in new[] { new[] { .34, .07 }, new[] { .2, .12 }, new[] { .1, .24 }, new[] { .04, .6 } }) dc.DrawGeometry(null, Pen2.Round(B(c, k[1] * power), Math.Max(1, size * k[0])), g);
            dc.DrawGeometry(B(Ink.Mix(Darker(c, .5), Lighter(c, .82), Math.Min(1, power))), null, g);
            return size;
        }

        /// <summary>Un vieux néon : allumé, avec de rares tremblements.</summary>
        public static double Flicker(double t, int seed = 0) { double k = Wrap(t / 7.3 + Dice(seed)); return k > .93 && Dice((int)(t * 18) + seed) > .5 ? .45 : .92 + .08 * Math.Sin(t * 9 + seed); }

        /// <summary>De l'eau qui monte jusqu'à « level » dans cette forme, avec deux vagues.</summary>
        public static void Water(DrawingContext dc, Geometry shape, Rect box, double level, double t, Color a, Color b)
        {
            level = Math.Max(0, Math.Min(1, level));
            dc.PushClip(shape);
            double amp = Math.Min(box.Height * .035, 9) * (level > .985 || level < .004 ? 0 : 1), y = box.Bottom - box.Height * level;
            for (int k = 0; k < 2 && level > .003; k++)
            {
                var p = new List<Point>();
                for (int i = 0; i <= 18; i++) p.Add(new Point(box.X + box.Width * i / 18.0, y - (1 - k) * amp * .6 + amp * Math.Sin(i / 18.0 * Math.PI * (2.4 + k) + t * (k == 0 ? 1.3 : -1.9) + k * 2)));
                dc.DrawGeometry(k == 0 ? B(b, .45) : new LinearGradientBrush(Lighter(a, .12), Darker(b, .18), 90), null, Pen2.Smooth(p, box.Bottom + 2));
            }
            for (int i = 0; i < 7 && level > .12; i++)
            {
                double up = Wrap(Dice(i) + t * (.07 + .06 * Dice(i + 9))), r = 1.2 + 2.6 * Dice(i + 40);
                dc.DrawEllipse(B(Colors.White, .3 * (1 - up)), null, new Point(box.X + box.Width * (.08 + .84 * Dice(i + 20)), box.Bottom - box.Height * level * .94 * up), r, r);
            }
            dc.Pop();
        }

        /// <summary>Un reflet en biais qui traverse la forme de temps en temps.</summary>
        public static void Shine(DrawingContext dc, Geometry shape, Rect box, double t, double a = .22, double every = 4.5)
        {
            double k = Wrap(t / every) * 2.6 - .5;
            if (k < -.4 || k > 1.5) return;
            double x = box.X + box.Width * k, band = Math.Max(14, box.Width * .22);
            dc.PushClip(shape);
            var g = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(x - band, box.Y), EndPoint = new Point(x + band, box.Y + band * .7) };
            g.GradientStops.Add(new GradientStop(Ink.Fade(Colors.White, 0), 0)); g.GradientStops.Add(new GradientStop(Ink.Fade(Colors.White, a), .5)); g.GradientStops.Add(new GradientStop(Ink.Fade(Colors.White, 0), 1));
            dc.DrawRectangle(g, null, box);
            dc.Pop();
        }

        /// <summary>Le contour d'une forme en points régulièrement espacés : le chemin d'une lumière qui en fait le tour.</summary>
        public static Point[] Path(Geometry g, int n)
        {
            var p = PathGeometry.CreateFromGeometry(g).GetFlattenedPathGeometry();
            var r = new Point[n]; Point q;
            for (int i = 0; i < n; i++) { p.GetPointAtFractionLength(i / (double)n, out r[i], out q); }
            return r;
        }

        public static void Comet(DrawingContext dc, Point[] path, double at, double tail, Color c, double thick)
        {
            int n = path.Length, len = Math.Max(3, (int)(n * tail));
            int head = (int)(Wrap(at) * n);
            for (int i = len; i >= 1; i--)
            {
                double k = 1 - i / (double)len;
                var a = path[((head - i) % n + n) % n]; var b = path[((head - i + 1) % n + n) % n];
                if (Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) > 400) continue;
                dc.DrawLine(Pen2.Round(B(c, k * .16), thick * 4), a, b);
                dc.DrawLine(Pen2.Round(B(Lighter(c, k * .5), k), thick * (.4 + .6 * k)), a, b);
            }
            Glow(dc, path[head % n].X, path[head % n].Y, thick * 5, c, .8);
        }

        public static void Sparks(DrawingContext dc, double w, double h, double t, int n, Color a, Color b, bool up)
        {
            for (int i = 0; i < n; i++)
            {
                double life = Wrap(Dice(i) + t * (.09 + .12 * Dice(i + 60))), x = w * (Dice(i + 120) + .05 * Math.Sin(t * 1.3 + i)), y = up ? h * (1 - life) : h * Dice(i + 240), k = up ? Math.Sin(life * Math.PI) : Math.Pow(Math.Max(0, Math.Sin(life * Math.PI * 2 + i)), 5);
                double r = .8 + 1.8 * Dice(i + 300);
                if (k < .03) continue;
                dc.DrawEllipse(B(Ink.Mix(a, b, Dice(i + 400)), k * .2), null, new Point(x, y), r * 2.8, r * 2.8);
                dc.DrawEllipse(B(Lighter(Ink.Mix(a, b, Dice(i + 400)), .4), k * .95), null, new Point(x, y), r, r);
            }
        }

        /// <summary>Un texte sur des volets de gare, une lettre par carte.</summary>
        public static void Flaps(DrawingContext dc, string s, double cx, double cy, double maxW, double maxH, Typeface face, Brush ink, double t, int most = 18)
        {
            if (string.IsNullOrEmpty(s)) return;
            s = s.ToUpper(); if (s.Length > most) s = s.Substring(0, most - 1) + "…";
            int n = s.Length;
            double cw = Math.Min(maxW / n, maxH / 1.5), ch = cw * 1.5, x = cx - cw * n / 2;
            int flip = (int)(t * 1.1) % (n * 5);
            // la même taille pour toutes les lettres : la plus large décide
            double size = s.Where(c => c != ' ').Select(c => Fit(c.ToString(), face, cw * .84, ch * .98, 400, ink).Height).DefaultIfEmpty(8).Min() / 1.33;
            for (int i = 0; i < n; i++, x += cw)
            {
                if (s[i] == ' ') continue;
                var r = new Rect(x + cw * .05, cy - ch / 2, cw * .9, ch);
                double rad = cw * .12;
                dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(0x2E, 0x34, 0x43), Color.FromRgb(0x12, 0x16, 0x1F), 90), null, r, rad, rad);
                Pen2.Text(dc, s.Substring(i, 1), x + cw / 2, cy, cw * 2, ch * 2, ink, face, Math.Max(8, size));
                if (i == flip) { double k = Wrap(t * 1.1); dc.DrawRectangle(B(Color.FromRgb(0x3A, 0x42, 0x55), .9 * (1 - k)), null, new Rect(r.X, r.Y + ch / 2 * k, r.Width, ch / 2 * (1 - k))); }
                dc.DrawRectangle(B(Color.FromRgb(5, 7, 12), .8), null, new Rect(r.X, cy - Math.Max(.6, ch * .011), r.Width, Math.Max(1.2, ch * .022)));
            }
        }

        static readonly Dictionary<string, bool[,]> dots = new Dictionary<string, bool[,]>();
        const int DotRows = 11;
        static readonly Typeface DotFace = new Typeface(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

        static bool[,] Dots(string s)
        {
            bool[,] d;
            if (dots.TryGetValue(s, out d)) return d;
            var f = new FormattedText(s, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, DotFace, 14, Brushes.White);
            var g = f.BuildGeometry(new Point(0, 0));
            int cols = Math.Max(1, (int)Math.Ceiling(f.WidthIncludingTrailingWhitespace));
            d = new bool[cols, DotRows];
            for (int x = 0; x < cols; x++) for (int y = 0; y < DotRows; y++) d[x, y] = g.FillContains(new Point(x + .5, y + 2.2 + .5));
            if (dots.Count > 400) dots.Clear();
            dots[s] = d;
            return d;
        }

        /// <summary>Un texte en points lumineux, comme un vieux panneau d'affichage.</summary>
        public static void Matrix(DrawingContext dc, string s, double cx, double cy, double maxW, double maxH, Color a, Color b, Brush off, double t)
        {
            if (string.IsNullOrEmpty(s)) return;
            var d = Dots(s.Replace('j', 'J'));   // les points dessinent mal les lettres qui descendent
            int n = d.GetLength(0);
            double step = Math.Min(maxW / n, maxH / DotRows), x0 = cx - step * n / 2, y0 = cy - step * DotRows / 2, wave = Wrap(t / 3.5) * (n + 24) - 12;
            for (int x = 0; x < n; x++)
            {
                double near = Math.Max(0, 1 - Math.Abs(x - wave) / 5);
                var on = B(Lighter(Ink.Mix(a, b, x / (double)n), .12 + .6 * near));
                for (int y = 0; y < DotRows; y++) dc.DrawEllipse(d[x, y] ? on : off, null, new Point(x0 + step * (x + .5), y0 + step * (y + .5)), step * (d[x, y] ? .42 : .2), step * (d[x, y] ? .42 : .2));
            }
        }

        static readonly int[] Seven = { 0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F };
        /// <summary>Un chiffre de radio-réveil, avec les barres éteintes qu'on devine.</summary>
        public static void Digit(DrawingContext dc, int v, Rect r, Color c)
        {
            double t = r.Width * .17, l = r.X + t / 2, ri = r.Right - t / 2, to = r.Y + t / 2, bo = r.Bottom - t / 2, m = r.Y + r.Height / 2, g = t * .62;
            var s = new[] { new Point(l + g, to), new Point(ri - g, to), new Point(ri, to + g), new Point(ri, m - g), new Point(ri, m + g), new Point(ri, bo - g), new Point(l + g, bo), new Point(ri - g, bo), new Point(l, m + g), new Point(l, bo - g), new Point(l, to + g), new Point(l, m - g), new Point(l + g, m), new Point(ri - g, m) };
            for (int i = 0; i < 7; i++)
            {
                bool on = v >= 0 && (Seven[v] >> i & 1) == 1;
                if (on) dc.DrawLine(Pen2.Round(B(c, .2), t * 2.1), s[i * 2], s[i * 2 + 1]);
                dc.DrawLine(Pen2.Round(on ? B(Lighter(c, .25)) : B(c, .08), t), s[i * 2], s[i * 2 + 1]);
            }
        }

        public static Geometry Poly(IEnumerable<Point> p, bool closed = true)
        {
            var l = p.ToList(); var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(l[0], closed, closed); c.PolyLineTo(l.Skip(1).ToList(), true, true); }
            g.Freeze();
            return g;
        }

        public static Geometry Box(Rect r, double rad) { return new RectangleGeometry(r, rad, rad); }

        /// <summary>Un sablier : « left » est la part qui reste en haut.</summary>
        public static void Hourglass(DrawingContext dc, double cx, double cy, double s, double left, double t, Ink ink)
        {
            double hw = s * .34, hh = s * .46, neck = s * .03;
            var top = Poly(new[] { new Point(cx - hw, cy - hh), new Point(cx + hw, cy - hh), new Point(cx + neck, cy), new Point(cx - neck, cy) });
            var low = Poly(new[] { new Point(cx - neck, cy), new Point(cx + neck, cy), new Point(cx + hw, cy + hh), new Point(cx - hw, cy + hh) });
            foreach (var g in new[] { top, low }) dc.DrawGeometry(ink.Rail, null, g);
            left = Math.Max(0, Math.Min(1, left));
            var sand = new LinearGradientBrush(Lighter(ink.A, .2), ink.B, 90);
            dc.PushClip(top); double up = hh * .92 * Math.Sqrt(left); dc.DrawRectangle(sand, null, new Rect(cx - hw, cy - up, hw * 2, up)); dc.Pop();
            dc.PushClip(low);
            double lo = hh * .86 * Math.Sqrt(1 - left);
            dc.DrawGeometry(sand, null, Poly(new[] { new Point(cx, cy + hh - lo), new Point(cx + hw * 1.15, cy + hh - lo * .45), new Point(cx + hw * 1.15, cy + hh), new Point(cx - hw * 1.15, cy + hh), new Point(cx - hw * 1.15, cy + hh - lo * .45) }));
            dc.Pop();
            if (left > .002) for (int i = 0; i < 9; i++) { double k = Wrap(i / 9.0 + t * .9); dc.DrawEllipse(B(Lighter(ink.A, .3), .9), null, new Point(cx + Math.Sin(i * 2.3) * neck * .6, cy + k * Math.Max(2, hh - lo)), Math.Max(.8, s * .011), Math.Max(.8, s * .011)); }
            var frame = Pen2.Round(ink.Soft, Math.Max(1.6, s * .022));
            foreach (var g in new[] { top, low }) dc.DrawGeometry(null, frame, g);
            var bar = Pen2.Round(ink.Main, Math.Max(2.4, s * .045));
            foreach (int k in new[] { -1, 1 }) dc.DrawLine(bar, new Point(cx - hw * 1.14, cy + k * hh), new Point(cx + hw * 1.14, cy + k * hh));
        }

        /// <summary>Une flamme qui danse, posée sur ce point.</summary>
        public static void Flame(DrawingContext dc, double x, double y, double s, double t, int seed, Color outer, Color inner)
        {
            Glow(dc, x, y - s * .5, s * .95, outer, .3);
            for (int k = 0; k < 2; k++)
            {
                double z = s * (k == 0 ? 1 : .56), lean = z * .16 * Math.Sin(t * 5.1 + seed * 1.7 + k), tall = z * (1 + .1 * Math.Sin(t * 8.3 + seed * 2.9));
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new Point(x, y), true, true);
                    c.BezierTo(new Point(x - z * .52, y), new Point(x - z * .4, y - tall * .5), new Point(x + lean, y - tall), true, true);
                    c.BezierTo(new Point(x + z * .12, y - tall * .62), new Point(x + z * .56, y - tall * .42), new Point(x, y), true, true);
                }
                g.Freeze();
                dc.DrawGeometry(new LinearGradientBrush(k == 0 ? outer : inner, k == 0 ? inner : Colors.White, 90), null, g);
            }
        }
    }

    public partial class RegieBoard
    {
        // ---------------------------------------------------------------- un seul battement pour tout ce qui bouge

        readonly List<Action> alive = new List<Action>();
        readonly DateTime bornAt = DateTime.Now;
        DispatcherTimer pulse;
        int pulseStep;
        double soundNow;

        /// <summary>Arrêtées ici, ou dans les Réglages de MyDashboard pour tout le logiciel.</summary>
        bool NoMotion { get { return config.Motion == "0" || !still && MyDashboard.Anim.Choice == MyDashboard.Anim.Off; } }
        bool Frozen { get { return still || NoMotion; } }
        /// <summary>Le temps des animations, en secondes. Fixe dans un rendu, ou quand les animations sont arrêtées.</summary>
        double Time_ { get { return Frozen ? 3.7 : (DateTime.Now - bornAt).TotalSeconds; } }
        double Sound01 { get { return still ? .62 : soundNow; } }

        /// <summary>Redessine quinze fois par seconde, seulement si on le voit. Pendant une partie : cinq fois, sauf réglage contraire.</summary>
        void Live(Face f) { Live(f, () => f.InvalidateVisual()); }
        void Live(FrameworkElement el, Action step)
        {
            if (still) return;
            Action one = () => { if (el.IsVisible) step(); };
            el.Loaded += (s, e) => { if (alive.Contains(one)) return; alive.Add(one); Pulse(); };
            el.Unloaded += (s, e) => { alive.Remove(one); if (alive.Count == 0 && pulse != null) pulse.Stop(); };
        }

        void Pulse()
        {
            if (pulse == null)
            {
                pulse = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(66) };
                pulse.Tick += (s, e) =>
                {
                    pulseStep++;
                    if (NoMotion || !Seen || (config.Motion.Length == 0 && liveGame != null && pulseStep % 3 != 0)) return;
                    double p = 0; try { p = mixer == null ? 0 : Math.Max(0, Math.Min(1, mixer.MasterPeak)); } catch { }
                    soundNow = p > soundNow ? soundNow + (p - soundNow) * .6 : soundNow * .86;
                    foreach (var a in alive.ToArray()) { try { a(); } catch { } }
                };
            }
            pulse.Start();
        }

        // ---------------------------------------------------------------- effets animés, par-dessus n'importe quel élément

        static readonly string[] Moves = { "flo", "bal", "bat" };

        /// <summary>L'effet choisi dans « Personnaliser », onglet Effets : une lumière par-dessus l'élément, ou un mouvement de l'élément entier.</summary>
        void Enliven(Grid wrap, BlockPlace b, string shape, double radius)
        {
            string how = Widgets.Get(b, "lkvie");
            if (how.Length == 0) return;
            if (Moves.Contains(how))
            {
                if (still) return;
                var shift = new TranslateTransform(); var turn = new RotateTransform(); var grow = new ScaleTransform(1, 1);
                var all = new TransformGroup(); all.Children.Add(grow); all.Children.Add(turn); all.Children.Add(shift);
                if (wrap.RenderTransform != null) all.Children.Add(wrap.RenderTransform);
                wrap.RenderTransformOrigin = new Point(.5, .5); wrap.RenderTransform = all;
                int seed = (b.Id ?? "").Sum(c => c) % 100;
                Live(wrap, () =>
                {
                    double t = editing ? 0 : Time_ + seed;
                    if (how == "flo") shift.Y = editing ? 0 : 3.5 * Math.Sin(t * 1.5);
                    if (how == "bal") turn.Angle = editing ? 0 : 1.6 * Math.Sin(t * 1.7);
                    if (how == "bat") { double k = Math.Pow(Math.Max(0, Math.Sin(t * 3.2)), 6); grow.ScaleX = grow.ScaleY = editing ? 1 : 1 + .025 * k; }
                });
                return;
            }
            Point[] path = null; Size had = new Size();
            var over = new Face((dc, w, h, f) =>
            {
                var ink = Ink.Of(b);
                double t = Time_, m = 1.5;
                var box = new Rect(m, m, Math.Max(2, w - 2 * m), Math.Max(2, h - 2 * m));
                var g = shape == null ? Fx.Box(box, Math.Min(12, Math.Min(w, h) / 3)) : Look.Shape(shape, box, radius);
                if (how == "com" || how == "cou") { if (path == null || Math.Abs(had.Width - w) + Math.Abs(had.Height - h) > .5) { path = Fx.Path(g, 180); had = new Size(w, h); } }
                switch (how)
                {
                    case "com": Fx.Comet(dc, path, t * .16, .3, ink.A, 2.2); Fx.Comet(dc, path, t * .16 + .5, .3, ink.B, 2.2); break;
                    case "cou":
                        for (int i = 0; i < path.Length; i += 2) dc.DrawLine(Pen2.Round(new SolidColorBrush(Look.Hsv(((i * 2 - t * 70) % 360 + 360) % 360, .72, 1)), 2.4), path[i], path[(i + 2) % path.Length]);
                        break;
                    case "ref": Fx.Shine(dc, g, box, t, .3, 4); break;
                    case "hal": { double k = .25 + .75 * Fx.Breath(t, 3.6); foreach (var z in new[] { 9.0, 5, 2 }) dc.DrawGeometry(null, new Pen(Fx.B(ink.A, k * (z > 8 ? .12 : z > 4 ? .22 : .8)), z), g); break; }
                    case "bra": dc.PushClip(g); Fx.Sparks(dc, w, h, t, (int)Math.Max(8, Math.Min(34, w * h / 2600)), Color.FromRgb(0xFF, 0x8A, 0x2E), Color.FromRgb(0xFF, 0x4D, 0x3D), true); dc.Pop(); break;
                    case "eti": dc.PushClip(g); Fx.Sparks(dc, w, h, t, (int)Math.Max(8, Math.Min(40, w * h / 2200)), Colors.White, ink.A, false); dc.Pop(); break;
                    case "nei":
                        dc.PushClip(g);
                        for (int i = 0; i < Math.Max(8, Math.Min(36, w * h / 2600)); i++) { double z = Fx.Dice(i + 50); dc.DrawEllipse(Fx.B(Colors.White, .3 + .5 * z), null, new Point(w * Fx.Wrap(Fx.Dice(i) + .02 * Math.Sin(t + i)), h * Fx.Wrap(Fx.Dice(i + 90) + t * (.05 + .07 * z))), .9 + 1.4 * z, .9 + 1.4 * z); }
                        dc.Pop(); break;
                    case "sca":
                        dc.PushClip(g);
                        double y = h * (Fx.Wrap(t / 3.4) * 1.5 - .25);
                        dc.DrawRectangle(new LinearGradientBrush(Ink.Fade(ink.A, 0), Ink.Fade(ink.A, .3), 90), null, new Rect(0, y - h * .25, w, h * .25));
                        dc.DrawRectangle(Fx.B(Fx.Lighter(ink.A, .4), .8), null, new Rect(0, y, w, 1.4));
                        dc.Pop(); break;
                    case "ond":
                        dc.PushClip(g);
                        for (int i = 0; i < 3; i++) { double k = Fx.Wrap(t / 3.6 + i / 3.0), r = Math.Sqrt(w * w + h * h) / 2 * k; dc.DrawEllipse(null, new Pen(Fx.B(Ink.Mix(ink.A, ink.B, i / 2.0), .5 * (1 - k)), 2), new Point(w / 2, h / 2), r, r); }
                        dc.Pop(); break;
                    case "son": { double k = Sound01; foreach (var z in new[] { 14.0, 7, 2 }) dc.DrawGeometry(null, new Pen(Fx.B(Ink.Mix(ink.A, ink.B, k), (.1 + .9 * k) * (z > 10 ? .14 : z > 4 ? .26 : .95)), z * (.5 + .8 * k)), g); break; }
                }
            }) { IsHitTestVisible = false };
            wrap.Children.Add(over);
            Live(over);
        }
    }
}
