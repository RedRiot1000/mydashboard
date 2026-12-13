using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace MyDashboard.RegieApp
{
    /// <summary>Place d'un bloc du tableau : colonne (0 = gauche, 1 = droite), caché ou non, grand ou non.</summary>
    public class BlockPlace
    {
        public string Id = "";
        public int Col;
        public bool Hidden, Big;
    }

    /// <summary>Préréglage de volume : général, volume par appli (clé = nom du programme), applis coupées, et volume des autres.</summary>
    public class VolPreset
    {
        public string Name = "";
        public double Master = -1;      // -1 = ne pas toucher
        public double Others = -1;      // volume des applis absentes du préréglage ; -1 = ne pas toucher
        public Dictionary<string, double> Apps = new Dictionary<string, double>();
        public List<string> Muted = new List<string>();
    }

    /// <summary>Les blocs du tableau, leur ordre et leur colonne. Rien d'affiché ici : seulement des règles, testées par --regie-test.</summary>
    public static class Blocks
    {
        public const string Vocal = "vocal", Partie = "partie", Serveurs = "serveurs", Streams = "streams",
                            Actions = "actions", Volume = "volume", Minuteur = "minuteur", Alertes = "alertes";

        /// <summary>Ordre d'origine. Streams est toujours au centre et Alertes toujours en bas : ils se cachent mais ne se déplacent pas.</summary>
        public static readonly string[] All = { Vocal, Partie, Serveurs, Streams, Actions, Volume, Minuteur, Alertes };

        public static string Title(string id)
        {
            switch (id)
            {
                case Vocal: return "En vocal";
                case Partie: return "Partie en cours";
                case Serveurs: return "Mes serveurs";
                case Streams: return "Streams";
                case Actions: return "Actions";
                case Volume: return "Volume";
                case Minuteur: return "Horloge et minuteur";
                case Alertes: return "Alertes";
            }
            return id;
        }

        public static bool Movable(string id) { return id != Streams && id != Alertes; }
        /// <summary>Blocs qui prennent la place libre de leur colonne (les autres ont la hauteur de leur contenu).</summary>
        public static bool Grows(string id) { return id == Vocal || id == Volume; }
        static int DefaultCol(string id) { return id == Actions || id == Volume || id == Minuteur ? 1 : 0; }

        /// <summary>Remet la liste d'aplomb : chaque bloc connu une seule fois, les inconnus retirés, les nouveaux ajoutés à leur place d'origine.</summary>
        public static List<BlockPlace> Normalize(List<BlockPlace> saved)
        {
            var res = new List<BlockPlace>();
            var seen = new HashSet<string>();
            foreach (var b in saved ?? new List<BlockPlace>())
            {
                if (b == null || b.Id == null || !All.Contains(b.Id) || !seen.Add(b.Id)) continue;
                res.Add(new BlockPlace { Id = b.Id, Col = b.Col == 1 ? 1 : 0, Hidden = b.Hidden, Big = b.Big && Grows(b.Id) });
            }
            foreach (var id in All)
            {
                if (seen.Contains(id)) continue;
                // un bloc ajouté par une nouvelle version : après le dernier bloc de sa colonne d'origine
                var nb = new BlockPlace { Id = id, Col = DefaultCol(id) };
                int at = res.FindLastIndex(x => Movable(x.Id) && x.Col == nb.Col);
                res.Insert(at < 0 ? res.Count : at + 1, nb);
            }
            return res;
        }

        public static BlockPlace Find(List<BlockPlace> list, string id) { return list.FirstOrDefault(b => b.Id == id); }
        public static bool Shown(List<BlockPlace> list, string id) { var b = Find(list, id); return b != null && !b.Hidden; }

        /// <summary>Blocs visibles d'une colonne, dans l'ordre.</summary>
        public static List<BlockPlace> Column(List<BlockPlace> list, int col)
        {
            return list.Where(b => Movable(b.Id) && !b.Hidden && b.Col == col).ToList();
        }

        /// <summary>Monte (-1) ou descend (+1) un bloc parmi ceux de sa colonne. Faux s'il est déjà au bout.</summary>
        public static bool Move(List<BlockPlace> list, string id, int delta)
        {
            var b = Find(list, id);
            if (b == null || !Movable(id) || delta == 0) return false;
            var same = list.Where(x => Movable(x.Id) && x.Col == b.Col).ToList();
            int i = same.IndexOf(b), j = i + (delta < 0 ? -1 : 1);
            if (j < 0 || j >= same.Count) return false;
            int a = list.IndexOf(b), c = list.IndexOf(same[j]);
            list[a] = same[j]; list[c] = b;
            return true;
        }

        /// <summary>Change de colonne : le bloc arrive en bas de l'autre colonne.</summary>
        public static bool SetCol(List<BlockPlace> list, string id, int col)
        {
            var b = Find(list, id);
            col = col == 1 ? 1 : 0;
            if (b == null || !Movable(id) || b.Col == col) return false;
            list.Remove(b);
            b.Col = col;
            list.Add(b);
            return true;
        }
    }

    /// <summary>Préréglages de volume : ce qu'il faut régler, sans toucher au son (testé à part).</summary>
    public static class Presets
    {
        public class Target { public string Key; public double Volume = -1; public bool? Mute; }

        static string K(string key)
        {
            key = (key ?? "").Trim();
            if (key.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) key = key.Substring(0, key.Length - 4);
            return key.ToLowerInvariant();
        }

        /// <summary>Photographie de l'état actuel (général + chaque appli ouverte).</summary>
        public static VolPreset Capture(string name, double master, IEnumerable<KeyValuePair<string, double>> apps, IEnumerable<string> muted)
        {
            var p = new VolPreset { Name = (name ?? "").Trim(), Master = Clamp(master) };
            foreach (var a in apps ?? new KeyValuePair<string, double>[0]) p.Apps[K(a.Key)] = Clamp(a.Value);
            foreach (var m in muted ?? new string[0]) if (!p.Muted.Contains(K(m))) p.Muted.Add(K(m));
            return p;
        }

        /// <summary>Ce qu'un préréglage change pour les applis ouvertes en ce moment (les absentes sont ignorées).</summary>
        public static List<Target> Plan(VolPreset p, IEnumerable<string> open)
        {
            var res = new List<Target>();
            if (p == null) return res;
            foreach (var key in open ?? new string[0])
            {
                var t = new Target { Key = key };
                double v;
                if (p.Apps != null && p.Apps.TryGetValue(K(key), out v)) { t.Volume = Clamp(v); t.Mute = p.Muted != null && p.Muted.Contains(K(key)); }
                else if (p.Others >= 0) { t.Volume = Clamp(p.Others); t.Mute = false; }
                else continue;
                res.Add(t);
            }
            return res;
        }

        /// <summary>« Couper tout sauf le jeu » : les applis à couper (celles qui ne le sont pas déjà, hors jeu). Vide si le jeu ne fait pas de son.</summary>
        public static List<string> AllButGame(IEnumerable<KeyValuePair<string, bool>> openAndMuted, string gameExe)
        {
            var list = (openAndMuted ?? new KeyValuePair<string, bool>[0]).ToList();
            string game = K(gameExe);
            if (game.Length == 0 || !list.Any(a => K(a.Key) == game)) return new List<string>();
            return list.Where(a => K(a.Key) != game && !a.Value).Select(a => a.Key).ToList();
        }

        public static bool Same(string a, string b) { return K(a) == K(b); }
        static double Clamp(double v) { return double.IsNaN(v) ? 0 : Math.Max(0, Math.Min(1, v)); }

        /// <summary>Nom libre pour un nouveau préréglage.</summary>
        public static string FreeName(IEnumerable<VolPreset> existing)
        {
            var names = new HashSet<string>((existing ?? new VolPreset[0]).Select(p => p.Name ?? ""), StringComparer.OrdinalIgnoreCase);
            for (int i = 1; ; i++) if (!names.Contains("Préréglage " + i)) return "Préréglage " + i;
        }
    }

    /// <summary>Minuteur : lecture de la durée tapée et affichage du temps restant.</summary>
    public static class Countdown
    {
        public const int Max = 24 * 3600;

        /// <summary>« 5 » = 5 min ; « 5:30 » ; « 1:02:03 » ; « 1h », « 1h30 », « 90s », « 20min ». 0 si ce n'est pas une durée.</summary>
        public static int Parse(string s)
        {
            s = (s ?? "").Trim().ToLowerInvariant().Replace(" ", "");
            if (s.Length == 0) return 0;
            long total;
            var m = Regex.Match(s, @"\A(\d{1,3}):(\d{1,2})(?::(\d{1,2}))?\z");
            if (m.Success)
            {
                long a = long.Parse(m.Groups[1].Value), b = long.Parse(m.Groups[2].Value);
                if (m.Groups[3].Success) { long c = long.Parse(m.Groups[3].Value); if (b > 59 || c > 59) return 0; total = a * 3600 + b * 60 + c; }
                else { if (b > 59) return 0; total = a * 60 + b; }
            }
            else
            {
                m = Regex.Match(s, @"\A(?:(\d{1,3})h)?(?:(\d{1,4})(?:(?:min|mn|m)|(?!\d*s)))?(?:(\d{1,5})s)?\z");
                if (!m.Success || (!m.Groups[1].Success && !m.Groups[2].Success && !m.Groups[3].Success)) return 0;
                total = (m.Groups[1].Success ? long.Parse(m.Groups[1].Value) * 3600 : 0)
                      + (m.Groups[2].Success ? long.Parse(m.Groups[2].Value) * 60 : 0)
                      + (m.Groups[3].Success ? long.Parse(m.Groups[3].Value) : 0);
            }
            return total <= 0 || total > Max ? 0 : (int)total;
        }

        /// <summary>« 4:59 », « 1:02:03 ».</summary>
        public static string Format(int seconds)
        {
            if (seconds < 0) seconds = 0;
            int h = seconds / 3600, m = seconds % 3600 / 60, s = seconds % 60;
            return h > 0 ? h + ":" + m.ToString("00") + ":" + s.ToString("00") : m + ":" + s.ToString("00");
        }

        /// <summary>Durée d'une partie : « 12 min », « 1 h 05 ».</summary>
        public static string Span(TimeSpan t)
        {
            if (t.TotalMinutes < 1) return "moins d'une minute";
            int h = (int)t.TotalHours, m = t.Minutes;
            return h > 0 ? h + " h " + m.ToString("00") : m + " min";
        }
    }

    /// <summary>Rythme des échanges avec Discord : ne rien demander quand ça ne sert à rien.</summary>
    public static class Pace
    {
        /// <summary>Faut-il parcourir l'interface de Discord (coûteux pour lui) ? Seulement connecté et dans un salon vocal.</summary>
        public static bool ShouldScan(bool discordOpen, bool known, bool inVoice) { return discordOpen && known && inVoice; }

        /// <summary>Attente avant le prochain passage, en millisecondes.</summary>
        public static int WatchDelay(bool discordOpen, bool known, bool inVoice, bool autoWatch)
        {
            if (!discordOpen) return 15000;
            if (!known || !inVoice) return 8000;
            return autoWatch ? 2000 : 6000;
        }

        /// <summary>Attente avant de retenter la connexion : 5 s si Discord est ouvert, de plus en plus long (30 s au plus) s'il est fermé.</summary>
        public static int RetryDelay(int failures, bool discordOpen)
        {
            if (discordOpen) return 5000;
            return Math.Min(30000, 5000 * Math.Max(1, failures));
        }
    }

    /// <summary>Droits demandés à Discord. Couper le micro ou régler le volume de quelqu'un demande « rpc.voice.write ».</summary>
    public static class Scopes
    {
        public const string Write = "rpc.voice.write";
        /// <summary>Essais dans l'ordre : tout, puis sans les notifications, puis comme avant (sans le contrôle), puis le vocal seul.</summary>
        public static readonly string[][] Attempts =
        {
            new[] { "rpc", "identify", "rpc.voice.read", Write, "rpc.notifications.read" },
            new[] { "rpc", "identify", "rpc.voice.read", Write },
            new[] { "rpc", "identify", "rpc.voice.read", "rpc.notifications.read" },
            new[] { "rpc", "identify", "rpc.voice.read" },
        };

        public static bool CanWrite(string granted)
        {
            return (granted ?? "").Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries).Contains(Write);
        }
    }

    /// <summary>Petites mises en forme du bloc « Partie en cours ».</summary>
    public static class GameText
    {
        public static string Ms(double ms, double lost) { return lost > 0 ? "Coupé" : Math.Round(ms).ToString(CultureInfo.InvariantCulture) + " ms"; }
        public static string Deg(double c) { return c <= 0 ? "—" : Math.Round(c).ToString(CultureInfo.InvariantCulture) + " °C"; }
        public static string Pct(double p) { return Math.Round(Math.Max(0, Math.Min(100, p))).ToString(CultureInfo.InvariantCulture) + " %"; }
        public static string Go(double mo) { return (mo / 1024).ToString("0.0", CultureInfo.GetCultureInfo("fr-FR")) + " Go"; }
        /// <summary>0 = normal, 1 = à surveiller, 2 = mauvais.</summary>
        public static int PingLevel(double ms, double lost) { return lost > 0 || ms >= 150 ? 2 : ms >= 80 ? 1 : 0; }
        public static int TempLevel(double c, bool cpu) { return c <= 0 ? 0 : c >= (cpu ? 95 : 88) ? 2 : c >= (cpu ? 85 : 80) ? 1 : 0; }
    }
}
