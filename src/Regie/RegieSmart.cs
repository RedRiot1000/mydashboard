using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows;

namespace MyDashboard.RegieApp
{
    // Les règles des alertes, de la veille, des volumes en douceur et du rangement : rien ici ne touche au PC ni au son.

    /// <summary>Des volumes qui glissent jusqu'à leur but au lieu de sauter.</summary>
    public class Glider
    {
        public const double Seconds = 0.5;
        class Run { public double From, To, Last; public DateTime Start; }
        readonly Dictionary<string, Run> runs = new Dictionary<string, Run>(StringComparer.OrdinalIgnoreCase);

        public bool Busy { get { return runs.Count > 0; } }
        public List<string> Keys { get { return runs.Keys.ToList(); } }
        public bool Has(string key) { return runs.ContainsKey(key); }
        public void Drop(string key) { runs.Remove(key); }
        public void Clear() { runs.Clear(); }

        public void Go(string key, double from, double to, DateTime now)
        {
            runs[key] = new Run { From = from, To = to, Last = from, Start = now };
        }

        /// <summary>Où va ce volume (le vrai volume s'il ne bouge pas) : c'est lui qui compte pour savoir quel bouton est allumé.</summary>
        public double Target(string key, double actual) { Run r; return runs.TryGetValue(key, out r) ? r.To : actual; }

        /// <summary>Le volume à mettre maintenant, ou -1 si on l'a bougé à la main entre-temps : la main gagne.</summary>
        public double Step(string key, double actual, DateTime now)
        {
            Run r;
            if (!runs.TryGetValue(key, out r)) return -1;
            if (Math.Abs(actual - r.Last) > 0.03) { runs.Remove(key); return -1; }
            double t = Math.Max(0, Math.Min(1, (now - r.Start).TotalSeconds / Seconds));
            if (t >= 1) { runs.Remove(key); return r.To; }
            r.Last = r.From + (r.To - r.From) * t * t * (3 - 2 * t);
            return r.Last;
        }
    }

    /// <summary>Qui arrive et qui part du salon, sans répéter quelqu'un dont la connexion saute.</summary>
    public class Arrivals
    {
        DateTime quiet = DateTime.MinValue;
        readonly Dictionary<string, DateTime> said = new Dictionary<string, DateTime>();

        /// <summary>On vient de changer de salon : les gens déjà là ne sont pas des arrivées.</summary>
        public void Entered(DateTime now) { quiet = now.AddSeconds(2); said.Clear(); }

        public bool Say(string id, DateTime now)
        {
            DateTime t;
            if (string.IsNullOrEmpty(id) || now < quiet) return false;
            if (said.TryGetValue(id, out t) && (now - t).TotalSeconds < 15) return false;
            said[id] = now;
            return true;
        }
    }

    /// <summary>Reconnaît une voix au seul niveau du micro (0 à 1), relevé dix fois par seconde.</summary>
    public class MicTalk
    {
        double floor = 0.02;
        readonly Queue<bool> last = new Queue<bool>();
        DateTime told = DateTime.MinValue;

        /// <summary>Vrai quand il faut prévenir : une bonne demi-seconde de voix en deux secondes, puis pas plus d'une fois par minute.</summary>
        public bool Update(double level, DateTime now)
        {
            bool loud = level > Math.Max(0.05, floor * 3);
            floor += (Math.Min(level, 0.3) - floor) * (level < floor ? 0.2 : 0.004);   // un ventilateur finit par compter comme du silence
            last.Enqueue(loud);
            while (last.Count > 20) last.Dequeue();
            if (last.Count(x => x) < 7 || (now - told).TotalSeconds < 60) return false;
            told = now; last.Clear();
            return true;
        }

        public void Reset() { last.Clear(); }
    }

    /// <summary>Une température trop haute depuis dix secondes. Prévient une fois, puis après dix minutes, ou si elle est redescendue entre-temps.</summary>
    public class HeatWatch
    {
        DateTime since = DateTime.MinValue, told = DateTime.MinValue;

        public bool Update(double c, int limit, DateTime now)
        {
            if (limit <= 0 || c <= 0) { since = DateTime.MinValue; return false; }
            if (c < limit - 5) told = DateTime.MinValue;
            if (c < limit) { since = DateTime.MinValue; return false; }
            if (since == DateTime.MinValue) since = now;
            if ((now - since).TotalSeconds < 10 || (now - told).TotalMinutes < 10) return false;
            told = now;
            return true;
        }
    }

    /// <summary>Une batterie faible est dite une fois, puis seulement après une recharge.</summary>
    public class BatteryWatch
    {
        readonly HashSet<string> told = new HashSet<string>();

        public bool Update(string id, int percent, bool charging, bool off, int limit)
        {
            if (limit <= 0 || off || percent < 0) return false;
            if (charging || percent > limit + 5) { told.Remove(id); return false; }
            return percent < limit && told.Add(id);
        }
    }

    /// <summary>Le bilan d'une partie, relevé au fil de l'eau.</summary>
    public class GameReport
    {
        public string Game = "", Exe = "";
        public DateTime Started, Last;
        public double PingSum, MaxGpu, MaxCpu;
        public int Pings, Lags;
        DateTime sample = DateTime.MinValue;

        /// <summary>« ping » négatif : pas de mesure, ou mesure perdue.</summary>
        public void Add(DateTime now, DateTime sampleAt, double ping, double gpu, double cpu, int lags)
        {
            Last = now; Lags = Math.Max(Lags, lags);
            if (cpu > MaxCpu) MaxCpu = cpu;
            if (sampleAt == sample) return;   // la même mesure, relue
            sample = sampleAt;
            if (gpu > MaxGpu) MaxGpu = gpu;
            if (ping >= 0) { PingSum += ping; Pings++; }
        }

        public bool Worth { get { return (Last - Started).TotalMinutes >= 3; } }
        public double Ping { get { return Pings == 0 ? -1 : PingSum / Pings; } }

        /// <summary>Ce qui s'affiche : valeur, puis légende.</summary>
        public List<KeyValuePair<string, string>> Lines()
        {
            var l = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(Countdown.Span(Last - Started), "de jeu") };
            if (Ping >= 0) l.Add(new KeyValuePair<string, string>(Math.Round(Ping) + " ms", "ping moyen"));
            if (MaxGpu > 0) l.Add(new KeyValuePair<string, string>(Math.Round(MaxGpu) + " °C", "max carte graphique"));
            if (MaxCpu > 0) l.Add(new KeyValuePair<string, string>(Math.Round(MaxCpu) + " °C", "max processeur"));
            l.Add(new KeyValuePair<string, string>(Lags == 0 ? "aucun" : Lags.ToString(CultureInfo.InvariantCulture), Lags > 1 ? "lags signalés" : "lag signalé"));
            return l;
        }
    }

    /// <summary>Quand l'écran 2 se met en veille.</summary>
    public static class Rest
    {
        public static bool Wants(int minutes, double idleSeconds, bool onScreen, bool playing, bool streams, bool editing)
        {
            return minutes > 0 && onScreen && !playing && !streams && !editing && idleSeconds >= minutes * 60;
        }

        /// <summary>L'heure se décale un peu chaque minute, pour ne pas marquer l'écran.</summary>
        public static Thickness Drift(DateTime now)
        {
            double a = Math.Floor(now.TimeOfDay.TotalMinutes) * 0.7;
            return new Thickness(Math.Round(Math.Cos(a) * 60), Math.Round(Math.Sin(a * 1.3) * 40), 0, 0);
        }
    }

    /// <summary>La couleur d'une pochette.</summary>
    public static class CoverColor
    {
        /// <summary>La teinte vive la plus présente, ou null si l'image est grise. Pixels : bleu, vert, rouge, alpha.</summary>
        public static Color? Of(byte[] px)
        {
            var w = new double[24]; var r = new double[24]; var g = new double[24]; var b = new double[24];
            double total = 0;
            for (int i = 0; i + 3 < px.Length; i += 4)
            {
                double blue = px[i], green = px[i + 1], red = px[i + 2], max = Math.Max(red, Math.Max(green, blue)), d = max - Math.Min(red, Math.Min(green, blue));
                total++;
                if (max < 40 || d < 35) continue;   // presque noir, ou presque gris
                double h = max == red ? (green - blue) / d : max == green ? 2 + (blue - red) / d : 4 + (red - green) / d, v = d / max * (max / 255);
                int k = ((int)Math.Floor((h + 6) * 4)) % 24;
                w[k] += v; r[k] += red * v; g[k] += green * v; b[k] += blue * v;
            }
            int best = 0; double top = 0;
            for (int k = 0; k < 24; k++)
            {
                double s = w[k] <= 0 ? 0 : w[k] + (w[(k + 1) % 24] + w[(k + 23) % 24]) * 0.5;
                if (s > top) { top = s; best = k; }
            }
            if (total == 0 || top / total < 0.03) return null;
            return Lift(r[best] / w[best], g[best] / w[best], b[best] / w[best]);
        }

        /// <summary>Assez claire pour se voir sur un fond sombre.</summary>
        static Color Lift(double r, double g, double b)
        {
            double f = Math.Max(1, 190 / Math.Max(1, Math.Max(r, Math.Max(g, b))));
            return Color.FromRgb((byte)Math.Min(255, r * f), (byte)Math.Min(255, g * f), (byte)Math.Min(255, b * f));
        }

        public static Color? Of(ImageSource img)
        {
            try
            {
                var src = img as BitmapSource;
                if (src == null || src.PixelWidth < 1 || src.PixelHeight < 1) return null;
                BitmapSource small = new TransformedBitmap(src, new ScaleTransform(Math.Min(1, 48.0 / src.PixelWidth), Math.Min(1, 48.0 / src.PixelHeight)));
                small = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
                var px = new byte[small.PixelWidth * small.PixelHeight * 4];
                small.CopyPixels(px, small.PixelWidth * 4, 0);
                return Of(px);
            }
            catch { return null; }
        }
    }

    /// <summary>Ranger plusieurs widgets d'un coup. Tout ou rien : si ça ne tient pas, rien ne bouge.</summary>
    public static class Tidy
    {
        static List<BlockPlace> Get(List<BlockPlace> list, IEnumerable<string> ids) { return ids.Select(i => Blocks.Find(list, i)).Where(b => b != null && !b.Hidden && b.W > 0).ToList(); }
        static BlockPlace At(BlockPlace b, int x, int y, int w, int h) { return new BlockPlace { Id = b.Id, X = x, Y = y, W = w, H = h }; }

        /// <summary>« g » à gauche, « d » à droite, « h » en haut, « b » en bas : sur le bord de celui qui est le plus loin.</summary>
        public static bool Align(List<BlockPlace> list, IEnumerable<string> ids, char side)
        {
            var l = Get(list, ids);
            if (l.Count < 2) return false;
            int left = l.Min(b => b.X), right = l.Max(b => b.X + b.W), top = l.Min(b => b.Y), bottom = l.Max(b => b.Y + b.H);
            return Blocks.PlaceMany(list, l.Select(b => At(b, side == 'g' ? left : side == 'd' ? right - b.W : b.X, side == 'h' ? top : side == 'b' ? bottom - b.H : b.Y, b.W, b.H)).ToList());
        }

        /// <summary>Tous à la taille du premier choisi, en gardant leur coin en haut à gauche (ou en rentrant dans le tableau).</summary>
        public static bool SameSize(List<BlockPlace> list, IEnumerable<string> ids)
        {
            var l = Get(list, ids);
            if (l.Count < 2) return false;
            int w = l[0].W, h = l[0].H;
            return Blocks.PlaceMany(list, l.Select(b => At(b, Math.Min(b.X, Blocks.Cols - w), Math.Min(b.Y, Blocks.Rows - h), w, h)).ToList());
        }

        /// <summary>Le même espace entre chacun (« tight » : aucun). Le sens est celui où ils sont rangés.</summary>
        public static bool Space(List<BlockPlace> list, IEnumerable<string> ids, bool tight)
        {
            var l = Get(list, ids);
            if (l.Count < (tight ? 2 : 3)) return false;
            bool row = l.Max(b => b.X) - l.Min(b => b.X) >= l.Max(b => b.Y) - l.Min(b => b.Y);
            l = l.OrderBy(b => row ? b.X : b.Y).ToList();
            int start = row ? l[0].X : l[0].Y, end = row ? l.Max(b => b.X + b.W) : l.Max(b => b.Y + b.H), gap = tight ? 0 : end - start - l.Sum(b => row ? b.W : b.H);
            if (gap < 0) return false;
            var res = new List<BlockPlace>();
            int at = start, n = l.Count - 1;
            for (int i = 0; i <= n; i++)
            {
                int p = at + (gap * i + n / 2) / n;
                res.Add(At(l[i], row ? p : l[i].X, row ? l[i].Y : p, l[i].W, l[i].H));
                at += row ? l[i].W : l[i].H;
            }
            return Blocks.PlaceMany(list, res);
        }

        static readonly int[][] Sides = { new[] { 0, 0, 1, 0 }, new[] { 0, 0, 0, 1 }, new[] { -1, 0, 1, 0 }, new[] { 0, -1, 0, 1 } };

        /// <summary>Agrandit les widgets pour occuper les cases vides, chacun son tour, les petits d'abord. Un widget posé dans un cadre n'en sort pas. Rend combien ont grandi.</summary>
        public static int Fill(List<BlockPlace> list)
        {
            var all = Blocks.Placed(list);
            var frames = all.Where(b => Blocks.KindOf(b.Id) == Widgets.Cadre).ToList();
            var go = all.Where(b => !Blocks.Back(b) && !Blocks.Decor(b.Id)).ToList();
            var room = go.ToDictionary(b => b.Id, b => frames.Where(f => f.X <= b.X && f.Y <= b.Y && f.X + f.W >= b.X + b.W && f.Y + f.H >= b.Y + b.H).OrderBy(f => f.W * f.H).FirstOrDefault());
            var grown = new HashSet<string>();
            for (bool moved = true; moved; )
            {
                moved = false;
                foreach (var b in go.OrderBy(q => q.W * q.H).ToList())
                    foreach (var d in Sides)
                    {
                        int x = b.X + d[0], y = b.Y + d[1], w = b.W + d[2], h = b.H + d[3];
                        var f = room[b.Id];
                        if (f != null && (x < f.X || y < f.Y || x + w > f.X + f.W || y + h > f.Y + f.H)) continue;
                        if (!Blocks.Free(list, x, y, w, h, b.Id)) continue;
                        b.X = x; b.Y = y; b.W = w; b.H = h;
                        grown.Add(b.Id); moved = true;
                    }
            }
            return grown.Count;
        }
    }

    /// <summary>Le même habillage pour tout le tableau : coins, cadre et police. Les fonds et les couleurs de texte ne changent pas.</summary>
    public static class Uniform
    {
        public static readonly string[] Names = { "Doux", "Net", "Liseré" };
        public static readonly string[] Tips = { "Coins bien ronds, pas de cadre, ombre légère", "Coins un peu ronds, cadre fin et discret", "Coins ronds, cadre fin de la couleur du thème" };

        /// <summary>La valeur la plus utilisée du tableau : c'est elle que tout le monde prend.</summary>
        public static string Common(IEnumerable<BlockPlace> places, string key)
        {
            return places.GroupBy(b => Widgets.Get(b, key)).OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Length).Select(g => g.Key).FirstOrDefault() ?? "";
        }

        public static void Put(BlockPlace b, int style, string font, string weight, string accent)
        {
            foreach (var k in Look.PartCadre) Look.Set(b, k, "");
            Look.Set(b, "lkcoin", style == 1 ? "6" : "22");
            Look.Set(b, "cadre", style == 0 ? "0" : style == 1 ? "#3A4150" : accent);
            Look.Set(b, "lkombre", style == 0 ? "1" : "");
            Look.Set(b, "lkluc", "");
            Look.Set(b, "lkpol", font); Look.Set(b, "lkgras", weight);
            if (Blocks.KindOf(b.Id) != Widgets.Groupe) return;
            var kids = Groups.Parse(Widgets.Get(b, "items"));   // ceux rangés dans un groupe suivent aussi
            foreach (var k in kids.Where(x => !Blocks.Decor(x.Id))) Put(k, style, font, weight, accent);
            if (kids.Count > 0) b.Opt["items"] = Groups.Format(kids);
        }
    }
}
