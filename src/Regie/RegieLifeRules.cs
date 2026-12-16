using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace MyDashboard.RegieApp
{
    /// <summary>Les records d'un jeu, d'après ses parties enregistrées.</summary>
    public class GameRecords
    {
        public int Count;
        public double Total, Long, Ping = -1, Heat;
        public DateTime LongAt, PingAt, HeatAt;

        public static GameRecords Of(IEnumerable<RustDiagApp.GameSession> all, string game)
        {
            var r = new GameRecords();
            foreach (var g in (all ?? new List<RustDiagApp.GameSession>()).Where(x => string.Equals(x.Game, game, StringComparison.OrdinalIgnoreCase)))
            {
                r.Count++; r.Total += g.Minutes;
                if (g.Minutes > r.Long) { r.Long = g.Minutes; r.LongAt = g.Start; }
                if (g.HasNet && g.NetMs > 0 && g.Minutes >= 15 && (r.Ping < 0 || g.NetMs < r.Ping)) { r.Ping = g.NetMs; r.PingAt = g.Start; }
                if (g.HasGpu && g.GpuTempMax > r.Heat) { r.Heat = g.GpuTempMax; r.HeatAt = g.Start; }
            }
            return r;
        }

        /// <summary>Ce que cette partie vient de battre. Rien avant trois parties : tout serait un record.</summary>
        public List<string> Beaten(GameReport p)
        {
            var l = new List<string>();
            double min = (p.Last - p.Started).TotalMinutes;
            if (Count < 3) return l;
            if (min >= 30 && min > Long + 1) l.Add("ta plus longue partie, " + RegieBoard.Span2(min));
            if (min >= 15 && Ping > 0 && p.Ping >= 0 && p.Pings >= 100 && p.Ping < Ping - 0.5) l.Add("ton meilleur ping moyen, " + Math.Round(p.Ping) + " ms");
            if (Heat > 0 && p.MaxGpu > Heat + 0.5) l.Add("la carte graphique la plus chaude, " + Math.Round(p.MaxGpu) + " °C");
            return l;
        }
    }

    /// <summary>Le temps joué dans la journée (elle change à 5 h du matin) et l'heure où s'arrêter.</summary>
    public class PlayClock
    {
        DateTime last = DateTime.MinValue, saved = DateTime.MinValue;

        /// <summary>La soirée à laquelle appartient cet instant : 2 h du matin compte encore pour la veille.</summary>
        public static DateTime Evening(DateTime now) { return now.AddHours(-5).Date; }

        /// <summary>Compte le temps de jeu dans les réglages. Vrai quand il faut les enregistrer.</summary>
        public bool Tick(Config c, bool playing, DateTime started, DateTime now)
        {
            string day = Evening(now).ToString("yyyy-MM-dd");
            if (c.PlayDay != day) { c.PlayDay = day; c.PlayMinutes = 0; c.PlayUntil = ""; }
            if (!playing) { bool end = last != DateTime.MinValue; last = DateTime.MinValue; return end; }
            DateTime from = last, until;
            if (last == DateTime.MinValue)
            {
                // partie déjà commencée : ce qui n'a pas encore été compté, sans remonter avant ce matin
                from = started;
                if (DateTime.TryParseExact(c.PlayUntil ?? "", "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out until) && until > from) from = until;
                if (from < Evening(now).AddHours(5)) from = Evening(now).AddHours(5);
            }
            else if ((now - last).TotalMinutes > 5) from = now;   // le PC dormait
            if (now > from) c.PlayMinutes += (now - from).TotalMinutes;
            last = now; c.PlayUntil = now.ToString("s");
            if ((now - saved).TotalMinutes < 5) return false;
            saved = now;
            return true;
        }

        /// <summary>L'heure de fin de cette soirée, ou null. « shift » : le poste du lendemain (0 matin, 1 après-midi, 2 nuit), -1 si on ne travaille pas.</summary>
        public static DateTime? Stop(Config c, int shift, DateTime now)
        {
            string own = shift == 0 ? c.StopMorning : shift == 1 ? c.StopAfternoon : shift == 2 ? c.StopNight : "";
            int m = WidgetTime.ParseClock(string.IsNullOrEmpty(own) ? c.StopAt : own);
            if (m < 0) return null;
            return Evening(now).AddMinutes(m).AddDays(m < 300 ? 1 : 0);
        }

        /// <summary>Le poste de demain, d'après le widget « Poste de la semaine » ; -1 le week-end ou sans ce widget.</summary>
        public static int Tomorrow(BlockPlace poste, DateTime now)
        {
            var day = Evening(now).AddDays(1);
            var at = poste == null ? null : WidgetTime.ShiftRef(poste);
            if (at == null || day.DayOfWeek == DayOfWeek.Saturday || day.DayOfWeek == DayOfWeek.Sunday) return -1;
            int shift; int.TryParse(Widgets.Get(poste, "cette", "0"), out shift);
            return WidgetTime.ShiftIndex(shift, at.Value, Widgets.Get(poste, "sens") == "1", day);
        }
    }

    /// <summary>Prévient une fois 15 minutes avant, puis une fois à la fin.</summary>
    public class PlayGuard
    {
        readonly HashSet<string> told = new HashSet<string>();

        /// <summary>0 rien, 1 bientôt, 2 c'est fini. « key » : la limite et la soirée.</summary>
        public int Check(string key, double minutesLeft)
        {
            if (minutesLeft > 15) return 0;
            if (minutesLeft <= 0) return told.Add(key + "|fin") ? 2 : 0;
            return told.Contains(key + "|fin") || !told.Add(key + "|avant") ? 0 : 1;
        }
    }

    /// <summary>Un ping qui grimpe ou des mesures perdues, comparés au début de la partie.</summary>
    public class PingWatch
    {
        public enum Fault { None, BoxSlow, NetSlow, BoxLost, NetLost }
        class P { public double Net, Box; public bool Lost, BoxLost; }
        readonly Queue<P> last = new Queue<P>();
        readonly Queue<double> usual = new Queue<double>();
        DateTime seen = DateTime.MinValue, told = DateTime.MinValue;

        public double Usual { get { return usual.Count < 15 ? -1 : usual.OrderBy(x => x).ElementAt(usual.Count / 2); } }
        public double Now { get { var l = last.Where(x => !x.Lost).Select(x => x.Net).OrderBy(x => x).ToList(); return l.Count == 0 ? -1 : l[l.Count / 2]; } }

        public void Reset() { last.Clear(); usual.Clear(); seen = DateTime.MinValue; }

        /// <summary>Une mesure (toutes les deux secondes environ). Rend la panne à annoncer, au plus une fois toutes les cinq minutes.</summary>
        public Fault Update(DateTime at, double net, bool lost, double box, bool boxLost, DateTime now)
        {
            if (at == seen) return Fault.None;
            seen = at;
            last.Enqueue(new P { Net = net, Box = box, Lost = lost, BoxLost = boxLost });
            if (last.Count > 10)
            {
                var old = last.Dequeue();
                if (!old.Lost) usual.Enqueue(old.Net);
                if (usual.Count > 150) usual.Dequeue();
            }
            double u = Usual;
            if (last.Count < 10 || u < 0 || (now - told).TotalMinutes < 5) return Fault.None;
            double limit = Math.Max(90, Math.Max(u * 2, u + 50));
            int gone = last.Count(x => x.Lost), slow = last.Count(x => !x.Lost && x.Net > limit);
            if (gone < 3 && slow < 6) return Fault.None;
            told = now;
            // la box répond mal elle aussi : le souci est entre le PC et elle
            bool near = last.Count(x => x.BoxLost) >= 2 || last.Count(x => x.Box > 25) >= 4;
            return gone >= 3 ? (near ? Fault.BoxLost : Fault.NetLost) : near ? Fault.BoxSlow : Fault.NetSlow;
        }
    }

    /// <summary>Qui a parlé combien de temps ce soir. Des durées seulement, en mémoire.</summary>
    public class TalkClock
    {
        public class Row { public string Id, Name; public double Seconds; internal DateTime Since = DateTime.MinValue; }
        readonly Dictionary<string, Row> rows = new Dictionary<string, Row>();
        DateTime day = DateTime.MinValue;

        public void Set(string id, string name, bool on, DateTime now)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (PlayClock.Evening(now) != day) { day = PlayClock.Evening(now); rows.Clear(); }
            Row r;
            if (!rows.TryGetValue(id, out r)) { if (!on) return; rows[id] = r = new Row { Id = id }; }
            if (!string.IsNullOrEmpty(name)) r.Name = name;
            if (on) { if (r.Since == DateTime.MinValue) r.Since = now; return; }
            if (r.Since != DateTime.MinValue) r.Seconds += Math.Max(0, (now - r.Since).TotalSeconds);
            r.Since = DateTime.MinValue;
        }

        /// <summary>On quitte le salon, ou on en change : plus personne ne parle.</summary>
        public void Quiet(DateTime now) { foreach (var r in rows.Values.ToList()) Set(r.Id, null, false, now); }
        public void Clear() { rows.Clear(); }

        public List<KeyValuePair<string, double>> Top(DateTime now)
        {
            return rows.Values.Select(r => new KeyValuePair<string, double>(r.Name ?? "?", r.Seconds + (r.Since == DateTime.MinValue ? 0 : (now - r.Since).TotalSeconds)))
                .Where(x => x.Value >= 1).OrderByDescending(x => x.Value).ToList();
        }

        public static string Text(double s) { return s < 60 ? (int)s + " s" : RegieBoard.Span2(Math.Floor(s / 60)); }
    }

    /// <summary>Ce que la Régie garde d'une fois sur l'autre : les morceaux écoutés et ses propres messages (jamais ceux de Discord).</summary>
    public class Diary
    {
        public class Song { public string Title = "", Artist = "", App = ""; public long At; }
        public class Line { public string Title = "", Text = ""; public int Kind; public long At; }   // 0 info, 1 alerte, 2 arrivée ou départ
        public List<Song> Songs = new List<Song>();
        public List<Line> Lines = new List<Line>();
        public const int Max = 60;

        public Diary Clean()
        {
            Songs = (Songs ?? new List<Song>()).Where(x => x != null && !string.IsNullOrEmpty(x.Title) && Ok(x.At)).Take(Max).ToList();
            Lines = (Lines ?? new List<Line>()).Where(x => x != null && !string.IsNullOrEmpty(x.Title) && Ok(x.At)).Take(Max).ToList();
            return this;
        }

        static bool Ok(long t) { return t > 0 && t <= DateTime.MaxValue.Ticks; }

        public void Note(string title, string text, int kind, DateTime now)
        {
            Lines.Insert(0, new Line { Title = title ?? "", Text = text ?? "", Kind = kind, At = now.Ticks });
            if (Lines.Count > Max) Lines.RemoveAt(Max);
        }

        string cand; double heard; DateTime tick = DateTime.MinValue;

        /// <summary>Le morceau en cours : gardé après dix secondes d'écoute, donc pas ceux qu'on passe. Vrai quand un morceau s'ajoute.</summary>
        public bool Hear(string title, string artist, string app, bool playing, DateTime now)
        {
            double step = (now - tick).TotalSeconds; tick = now;
            if (string.IsNullOrEmpty(title)) return false;
            string key = title + "\n" + artist;
            if (key != cand) { cand = key; heard = 0; return false; }
            if (playing && step > 0 && step < 15) heard += step;
            if (heard < 10 || (Songs.Count > 0 && Songs[0].Title + "\n" + Songs[0].Artist == key)) return false;
            Songs.Insert(0, new Song { Title = title, Artist = artist ?? "", App = app ?? "", At = now.Ticks });
            if (Songs.Count > Max) Songs.RemoveAt(Max);
            return true;
        }

        public static string When(long at, DateTime now)
        {
            var d = new DateTime(at);
            return d.Date == now.Date ? d.ToString("HH:mm") : d.Date == now.Date.AddDays(-1) ? "hier " + d.ToString("HH:mm") : d.ToString("dd/MM");
        }
    }

    /// <summary>Une copie des dispositions et des couleurs, sans rien de Discord ni des volumes.</summary>
    public class BoardCopy
    {
        public List<BlockPlace> Layout, LayoutGame;
        public List<LayoutPage> Pages;
        public List<string> MainIds, DispoHidden;
        public Dictionary<string, string> PageThemes;
        public string PageAt, MainPage, Theme, ThemeAccent, ThemeBg;
        public int ThemeCards;
        public bool AutoLayout;

        public static BoardCopy Of(Config c)
        {
            return new BoardCopy { Layout = c.Layout, LayoutGame = c.LayoutGame, Pages = c.Pages, MainIds = c.MainIds, DispoHidden = c.DispoHidden, PageAt = c.PageAt, MainPage = c.MainPage,
                                   PageThemes = c.PageThemes, Theme = c.Theme, ThemeAccent = c.ThemeAccent, ThemeBg = c.ThemeBg, ThemeCards = c.ThemeCards, AutoLayout = c.AutoLayout };
        }

        public void Put(Config c)
        {
            c.Layout = Layout ?? new List<BlockPlace>(); c.LayoutGame = LayoutGame ?? new List<BlockPlace>(); c.Pages = Pages ?? new List<LayoutPage>();
            c.MainIds = MainIds ?? new List<string>(); c.DispoHidden = DispoHidden ?? new List<string>();
            c.PageAt = PageAt ?? ""; c.MainPage = MainPage ?? ""; c.Theme = Theme ?? ""; c.ThemeAccent = ThemeAccent ?? ""; c.ThemeBg = ThemeBg ?? "";
            c.ThemeCards = ThemeCards; c.AutoLayout = AutoLayout; c.PageThemes = PageThemes ?? new Dictionary<string, string>();
            RegieApp.Pages.Clean(c);
        }

        [ScriptIgnore]
        public int Widgets_
        {
            get { return new[] { Layout }.Concat((Pages ?? new List<LayoutPage>()).Where(p => p != null).Select(p => p.Blocks)).Where(l => l != null).Sum(l => l.Count(b => b != null && !b.Hidden && b.W > 0)); }
        }
    }

    /// <summary>Les copies du tableau, une par jour au plus.</summary>
    public static class Copies
    {
        public const string Before = "avant-reprise";
        const int Max = 20;

        static string Text(BoardCopy c) { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(c); }
        static string File_(string dir, string name) { return Path.Combine(dir, name + ".json"); }

        /// <summary>Les jours gardés, du plus récent au plus ancien ; « avant-reprise » en tête s'il existe.</summary>
        public static List<string> Names(string dir)
        {
            if (!Directory.Exists(dir)) return new List<string>();
            DateTime d;
            var all = Directory.GetFiles(dir, "*.json").Select(Path.GetFileNameWithoutExtension).ToList();
            return all.Where(x => x == Before).Concat(all.Where(x => DateTime.TryParseExact(x, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)).OrderByDescending(x => x)).ToList();
        }

        public static BoardCopy Read(string dir, string name) { return Json.Load<BoardCopy>(File_(dir, name)); }

        public static bool Write(string dir, string name, Config c)
        {
            Directory.CreateDirectory(dir);
            return Json.Save(File_(dir, name), BoardCopy.Of(c));
        }

        /// <summary>La copie du jour, si elle n'existe pas et si le tableau a changé depuis la dernière. Vrai si elle a été faite.</summary>
        public static bool Daily(string dir, Config c, DateTime now)
        {
            string today = now.ToString("yyyy-MM-dd");
            var days = Names(dir).Where(x => x != Before).ToList();
            if (days.Contains(today)) return false;
            if (days.Count > 0) { var old = Read(dir, days[0]); if (old != null && Text(old) == Text(BoardCopy.Of(c))) return false; }
            if (!Write(dir, today, c)) return false;
            foreach (var gone in days.Skip(Max - 1)) foreach (var f in new[] { File_(dir, gone), File_(dir, gone) + ".bak" }) try { if (File.Exists(f)) File.Delete(f); } catch { }
            return true;
        }

        public static string Title(string name, DateTime now)
        {
            if (name == Before) return "Juste avant ta dernière reprise";
            DateTime d;
            if (!DateTime.TryParseExact(name, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return name;
            string t = d.ToString("dddd d MMMM", CultureInfo.GetCultureInfo("fr-FR"));
            return d == now.Date ? "Aujourd'hui, au démarrage" : d == now.Date.AddDays(-1) ? "Hier" : char.ToUpper(t[0]) + t.Substring(1);
        }
    }

    /// <summary>Fait-il nuit ? Au coucher du soleil, ou à heures fixes.</summary>
    public static class NightTime
    {
        public static bool Is(Config c, DateTime now)
        {
            if (c.NightMode == 0)
            {
                double lat = 48.85, lon = 2.35;
                var at = (c.NightTown ?? "").Split(',');
                if (at.Length == 2) { double.TryParse(at[0], NumberStyles.Float, CultureInfo.InvariantCulture, out lat); double.TryParse(at[1], NumberStyles.Float, CultureInfo.InvariantCulture, out lon); }
                DateTime rise, set;
                if (Sky.Sun(now.Date, lat, lon, out rise, out set)) return now < rise.ToLocalTime() || now >= set.ToLocalTime();
            }
            int from = WidgetTime.ParseClock(c.NightFrom), to = WidgetTime.ParseClock(c.NightTo), m = now.Hour * 60 + now.Minute;
            if (from < 0) from = 21 * 60;
            if (to < 0) to = 7 * 60;
            return from <= to ? m >= from && m < to : m >= from || m < to;
        }
    }

    /// <summary>Le volume que la molette change au-dessus d'un bouton.</summary>
    public static class Wheel
    {
        /// <summary>Vide : le volume général. « jeu », « spotify », « discord » ou « app:… ». Null : ce bouton n'a pas de volume.</summary>
        public static string Target(string a, string p)
        {
            switch (a)
            {
                case "volplus": case "volmoins": case "mutegen": case "sortie": case "preset": case Mix.Id: return "";
                case "muteapp": return string.IsNullOrEmpty(p) ? null : "app:" + p;
                case "lecture": case "suivant": case "precedent": case Auto.Duck: return "spotify";
                case "casque": case "tous100": return "discord";
                case "seul": return "jeu";
            }
            return null;
        }
    }
}
