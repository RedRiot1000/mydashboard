using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MyDashboard.RegieApp
{
    /// <summary>Quand un widget se montre : toujours, ou seulement à certains moments.</summary>
    public static class Moments
    {
        public const string Key = "mom";
        public static readonly string[] Choices = { "|Toujours", "jeu|Pendant une partie", "horsjeu|Hors partie", "vocal|En vocal", "musique|Quand de la musique joue", "soir|Le soir" };

        public static bool Ok(string when, bool game, bool voice, bool music, bool night)
        {
            switch (when)
            {
                case "jeu": return game;
                case "horsjeu": return !game;
                case "vocal": return voice;
                case "musique": return music;
                case "soir": return night;
            }
            return true;
        }
    }

    /// <summary>La couleur d'un widget selon sa valeur : vert, orange, rouge.</summary>
    public static class Reactions
    {
        public const string Key = "rea", Orange = "rea1", Red = "rea2";

        public static bool Can(string kind) { return kind == Widgets.Mesure || kind == Widgets.Disque || kind == Widgets.Batteries; }

        /// <summary>Vrai quand c'est une valeur basse qui est mauvaise (batterie, espace libre, images par seconde).</summary>
        public static bool Low(BlockPlace b)
        {
            string k = Blocks.KindOf(b.Id), m = Widgets.Get(b, "m", "ping");
            return k != Widgets.Mesure || m == "ram" || m == "fps";
        }

        static double[] Usual(BlockPlace b)
        {
            string k = Blocks.KindOf(b.Id);
            if (k == Widgets.Disque) return new double[] { 50, 15 };
            if (k == Widgets.Batteries) return new double[] { 40, 20 };
            switch (Widgets.Get(b, "m", "ping"))
            {
                case "ping": return new double[] { 60, 100 };
                case "box": return new double[] { 10, 30 };
                case "gpu": case "cpu": return new double[] { 85, 97 };
                case "gpuc": return new double[] { 75, 85 };
                case "cpuc": return new double[] { 80, 90 };
                case "vram": return new double[] { 85, 95 };
                case "ram": return new double[] { 4, 2 };
                case "fps": return new double[] { 60, 40 };
            }
            return new double[] { 60, 100 };
        }

        static string Unit(BlockPlace b)
        {
            string k = Blocks.KindOf(b.Id), m = Widgets.Get(b, "m", "ping");
            return k == Widgets.Disque || m == "ram" ? "Go" : k == Widgets.Batteries || m == "gpu" || m == "cpu" || m == "vram" ? "%" : m == "gpuc" || m == "cpuc" ? "°C" : m == "fps" ? "images par seconde" : "ms";
        }

        static bool Number(string s, out double v) { return double.TryParse((s ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= 0 && v < 100000; }

        public static void Limits(BlockPlace b, out double orange, out double red)
        {
            var u = Usual(b);
            if (!Number(Widgets.Get(b, Orange), out orange)) orange = u[0];
            if (!Number(Widgets.Get(b, Red), out red)) red = u[1];
        }

        /// <summary>0 vert, 1 orange, 2 rouge, -1 pas de valeur.</summary>
        public static int Level(BlockPlace b, double value)
        {
            if (value < 0 || double.IsNaN(value)) return -1;
            double o, r; Limits(b, out o, out r);
            return Low(b) ? (value <= r ? 2 : value <= o ? 1 : 0) : value >= r ? 2 : value >= o ? 1 : 0;
        }

        public static List<OptDef> Options(BlockPlace b)
        {
            var u = Usual(b);
            string side = Low(b) ? "à partir de, en descendant" : "à partir de", unit = Unit(b);
            return new List<OptDef>
            {
                new OptDef { Key = Key, Label = "Changer de couleur selon la valeur", Type = "choice", Hint = "Vert quand tout va bien, puis orange, puis rouge.", Choices = new[] { "|Non", "fond|Toute la carte", "bord|Le bord seulement" } },
                new OptDef { Key = Orange, Label = "Orange " + side, Type = "text", Hint = "En " + unit + ". Vide : " + u[0] + "." },
                new OptDef { Key = Red, Label = "Rouge " + side, Type = "text", Hint = "En " + unit + ". Vide : " + u[1] + "." },
            };
        }
    }

    /// <summary>Les chiffres d'une semaine de jeu, du lundi 5 h au lundi 5 h.</summary>
    public class WeekStats
    {
        public DateTime Monday;
        public double Total, Before, BestEvening, Ping = -1, Heat;
        public DateTime BestDay;
        public int Parties, Lags;
        public List<KeyValuePair<string, double>> Games = new List<KeyValuePair<string, double>>();

        /// <summary>Le lundi de la semaine où tombe cet instant.</summary>
        public static DateTime MondayOf(DateTime now) { var d = PlayClock.Evening(now); return d.AddDays(-(((int)d.DayOfWeek + 6) % 7)); }

        public static WeekStats Of(IEnumerable<RustDiagApp.GameSession> all, DateTime monday)
        {
            var w = new WeekStats { Monday = monday };
            DateTime from = monday.AddHours(5), to = from.AddDays(7);
            var src = (all ?? new List<RustDiagApp.GameSession>()).ToList();
            var l = src.Where(g => g.End > from && g.Start < to).ToList();
            w.Parties = l.Count; w.Lags = l.Sum(g => g.Lags);
            w.Total = RegieBoard.MinutesIn(l, from, to);
            w.Before = RegieBoard.MinutesIn(src, from.AddDays(-7), from);
            w.Games = l.GroupBy(g => g.Game).Select(g => new KeyValuePair<string, double>(g.Key, RegieBoard.MinutesIn(g, from, to))).OrderByDescending(x => x.Value).ToList();
            for (int i = 0; i < 7; i++)
            {
                double m = RegieBoard.MinutesIn(l, from.AddDays(i), from.AddDays(i + 1));
                if (m > w.BestEvening) { w.BestEvening = m; w.BestDay = monday.AddDays(i); }
            }
            var net = l.Where(g => g.HasNet && g.NetMs > 0 && g.Minutes >= 5).ToList();
            if (net.Count > 0) w.Ping = net.Sum(g => g.NetMs * g.Minutes) / net.Sum(g => g.Minutes);
            foreach (var g in l.Where(x => x.HasGpu)) w.Heat = Math.Max(w.Heat, g.GpuTempMax);
            return w;
        }

        /// <summary>« 2 h 10 de plus que la semaine d'avant », ou vide s'il n'y a rien à comparer.</summary>
        public string Compare()
        {
            if (Before < 1) return "";
            double d = Total - Before;
            return Math.Abs(d) < 10 ? "autant que la semaine d'avant" : RegieBoard.Span2(Math.Abs(d)) + (d > 0 ? " de plus" : " de moins") + " que la semaine d'avant";
        }
    }

    /// <summary>Ce qui peut gêner une partie qui commence.</summary>
    public static class PreGame
    {
        /// <param name="net">Octets reçus par seconde (-1 : inconnu).</param>
        /// <param name="apps">Les programmes qui travaillent, en % du processeur.</param>
        /// <param name="ram">Mémoire libre en Go (-1 : inconnue).</param>
        /// <param name="disks">Espace libre en Go, par disque.</param>
        public static List<string> Lines(double net, IEnumerable<Eater> apps, double ram, Eater hungry, IEnumerable<KeyValuePair<string, double>> disks, string game)
        {
            var l = new List<string>();
            if (net > 1500000) l.Add("Un téléchargement tourne : " + (net / 1000000).ToString("0.0", CultureInfo.GetCultureInfo("fr-FR")) + " Mo par seconde.");
            foreach (var a in (apps ?? new List<Eater>()).Where(x => x.Value >= 10 && !Own(x.Name, game)).OrderByDescending(x => x.Value).Take(2))
                l.Add(a.Name + " prend " + Math.Round(a.Value) + " % du processeur.");
            if (ram >= 0 && ram < 3)
                l.Add("Il reste " + ram.ToString("0.0", CultureInfo.GetCultureInfo("fr-FR")) + " Go de mémoire" + (hungry != null && hungry.Value >= 1 && !Own(hungry.Name, game) ? ", " + hungry.Name + " en prend " + hungry.Value.ToString("0.0", CultureInfo.GetCultureInfo("fr-FR")) + "." : "."));
            foreach (var d in disks ?? new List<KeyValuePair<string, double>>())
                if (d.Value >= 0 && d.Value < 10) l.Add("Le disque " + d.Key + ": est presque plein : " + d.Value.ToString("0.0", CultureInfo.GetCultureInfo("fr-FR")) + " Go libres.");
            return l;
        }

        static bool Own(string name, string game)
        {
            string n = (name ?? "").ToLowerInvariant();
            return n.Length == 0 || n == (game ?? "").ToLowerInvariant() || n.StartsWith("mydashboard") || n.Contains("anti-triche");
        }
    }

    /// <summary>Pendant une partie : les messages montrés, et ceux qui attendent.</summary>
    public static class QuietChat
    {
        public static List<string> Names(string s) { return Regex.Split(s ?? "", "[,;\n]").Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); }

        /// <summary>Le titre d'un message est « Léa », ou « Léa (#salon, serveur) ».</summary>
        public static bool Shown(string friends, string title)
        {
            string t = NotesApp.Store.Fold(title ?? "").Trim();
            return Names(friends).Select(x => NotesApp.Store.Fold(x).Trim()).Any(n => n.Length > 0 && t.StartsWith(n) && (t.Length == n.Length || t.Substring(n.Length).TrimStart().StartsWith("(")));
        }

        public static string Who(string title)
        {
            int i = (title ?? "").IndexOf(" (", StringComparison.Ordinal);
            return i > 0 ? title.Substring(0, i) : title ?? "";
        }

        /// <summary>« Kévin 3, Léa 2 »</summary>
        public static string Summary(IEnumerable<KeptMessage> l)
        {
            var g = l.GroupBy(m => Who(m.Title)).OrderByDescending(x => x.Count()).ToList();
            return string.Join(", ", g.Take(4).Select(x => x.Key + " " + x.Count())) + (g.Count > 4 ? "…" : "");
        }
    }

    /// <summary>La musique qui s'arrête en douceur à l'heure prévue.</summary>
    public class SleepTimer
    {
        public const double Fade = 45;   // secondes de descente
        public DateTime End = DateTime.MinValue;
        public bool On { get { return End != DateTime.MinValue; } }
        public bool Fading { get { return start >= 0; } }
        public double Start { get { return start; } }      // le volume d'avant, à remettre
        double start = -1, last;

        public void Go(DateTime end) { End = end; start = -1; }
        public void Stop() { End = DateTime.MinValue; start = -1; }

        /// <summary>Le volume à mettre. -1 : rien à faire ; -2 : c'est fini, on coupe ; -3 : le volume a été bougé à la main, on arrête tout.</summary>
        public double Step(double actual, DateTime now)
        {
            if (!On) return -1;
            double left = (End - now).TotalSeconds;
            if (left <= 0) return -2;
            if (left > Fade) return -1;
            if (start < 0) { start = last = actual; }
            else if (Math.Abs(actual - last) > 0.03) return -3;
            double t = left / Fade;
            last = start * t * t;
            return last;
        }

        public static int Minutes(string p) { int m; return int.TryParse(Regex.Match(p ?? "", "[0-9]+").Value, out m) && m > 0 ? Math.Min(600, m) : 30; }
    }

    /// <summary>Un jeu installé par Steam, lu dans ses fiches (rien n'est demandé à internet).</summary>
    public class SteamGame
    {
        public string Id, Name;
        public long LastPlayed;

        static string Value(string acf, string key)
        {
            var m = Regex.Match(acf, "\"" + key + "\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase);
            return m.Success ? Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1") : "";
        }

        static string ReadShared(string f)
        {
            using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(fs, Encoding.UTF8)) return r.ReadToEnd();
        }

        /// <summary>Une fiche « appmanifest ». Null si ce n'est pas un jeu.</summary>
        public static SteamGame Parse(string acf)
        {
            string id = Value(acf, "appid"), name = Value(acf, "name").Replace("™", "").Replace("®", "").Trim();
            if (!Regex.IsMatch(id, "^[0-9]{1,10}$") || name.Length == 0) return null;
            if (id == "228980" || Regex.IsMatch(name, @"^Proton |Steam Linux Runtime|Redistributable|\bSDK\b|Dedicated Server", RegexOptions.IgnoreCase)) return null;
            long t; long.TryParse(Value(acf, "LastPlayed"), out t);
            return new SteamGame { Id = id, Name = name.Length > 60 ? name.Substring(0, 60).Trim() : name, LastPlayed = t };
        }

        public static string Root()
        {
            try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) { var p = k == null ? null : k.GetValue("SteamPath") as string; return string.IsNullOrEmpty(p) ? null : p.Replace('/', '\\'); } }
            catch { return null; }
        }

        public static List<SteamGame> Installed(string root)
        {
            var l = new List<SteamGame>();
            if (string.IsNullOrEmpty(root)) return l;
            var libs = new List<string> { root };
            try { foreach (Match m in Regex.Matches(ReadShared(Path.Combine(root, "steamapps", "libraryfolders.vdf")), "\"path\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"")) libs.Add(Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1")); } catch { }
            foreach (var lib in libs.Select(x => x.TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    string dir = Path.Combine(lib, "steamapps");
                    if (!Directory.Exists(dir)) continue;
                    foreach (var f in Directory.GetFiles(dir, "appmanifest_*.acf"))
                        try { var g = Parse(ReadShared(f)); if (g != null && !l.Any(x => x.Id == g.Id)) l.Add(g); } catch { }
                }
                catch { }
            }
            return l;
        }

        /// <summary>L'affiche que Steam a déjà sur le PC, ou null.</summary>
        public static string Poster(string root, string id)
        {
            try
            {
                string cache = Path.Combine(root, "appcache", "librarycache"), old = Path.Combine(cache, id + "_library_600x900.jpg"), dir = Path.Combine(cache, id);
                if (File.Exists(old)) return old;
                return Directory.Exists(dir) ? Directory.GetFiles(dir, "library_600x900*.jpg", SearchOption.AllDirectories).Concat(Directory.GetFiles(dir, "library_capsule*.jpg", SearchOption.AllDirectories)).FirstOrDefault() : null;   // le nom a changé pour les jeux récents
            }
            catch { return null; }
        }
    }

    /// <summary>Un jeu à lancer d'un clic.</summary>
    public class LaunchItem
    {
        public string Name, Target, Poster, Exe;
        public double Minutes;

        /// <summary>Les plus joués d'abord, puis les derniers lancés dans Steam. « paths » : programme du jeu -> chemin, pour ceux qui ne viennent pas de Steam.</summary>
        public static List<LaunchItem> List(IEnumerable<RustDiagApp.GameSession> played, DateTime from, List<SteamGame> steam, Dictionary<string, string> names, Dictionary<string, string> paths, int max)
        {
            var res = new List<LaunchItem>();
            foreach (var g in (played ?? new List<RustDiagApp.GameSession>()).Where(x => x.End >= from).GroupBy(x => x.Game, StringComparer.OrdinalIgnoreCase)
                .Select(x => new KeyValuePair<string, double>(x.Key, RegieBoard.MinutesIn(x, from, DateTime.MaxValue))).OrderByDescending(x => x.Value))
            {
                var s = steam.FirstOrDefault(x => string.Equals(x.Name, g.Key, StringComparison.OrdinalIgnoreCase));
                if (s != null) { res.Add(Steam(s, g.Value)); continue; }
                string exe = names.Where(x => string.Equals(x.Value, g.Key, StringComparison.OrdinalIgnoreCase)).Select(x => x.Key).FirstOrDefault(x => paths.ContainsKey(x));
                if (exe != null) res.Add(new LaunchItem { Name = g.Key, Target = paths[exe], Exe = paths[exe], Minutes = g.Value });
            }
            foreach (var s in steam.Where(x => x.LastPlayed > 0).OrderByDescending(x => x.LastPlayed))
                if (!res.Any(x => x.Target == Address(s))) res.Add(Steam(s, 0));
            return res.Take(max).ToList();
        }

        static string Address(SteamGame s) { return "steam://rungameid/" + s.Id; }
        static LaunchItem Steam(SteamGame s, double m) { return new LaunchItem { Name = s.Name, Target = Address(s), Minutes = m }; }
    }
}
