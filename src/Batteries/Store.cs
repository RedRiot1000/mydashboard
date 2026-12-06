using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace MyDashboard.BatteriesApp
{
    /// <summary>Relevés gardés 48 h (pour estimer le temps restant), réglages de l'alerte, et dernier état lu.</summary>
    public static class Store
    {
        public class Point { public DateTime T; public int P; public bool C; }
        public class Track { public string Id = "", Name = "", Kind = ""; public List<Point> Points = new List<Point>(); public bool Warned; public DateTime Seen; }
        public class Prefs { public bool Alert = true; public int Threshold = 15; }

        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard", "batteries"); } }
        static string TrackFile { get { return Path.Combine(Dir, "suivi.json"); } }
        static string PrefsFile { get { return Path.Combine(Dir, "reglages.json"); } }
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        static readonly object gate = new object();

        public static Prefs Settings = LoadPrefs();
        public static List<Reading> Latest;
        public static DateTime LatestWhen;
        static List<Track> tracks;
        public static bool NoSave;

        static Prefs LoadPrefs()
        {
            try { if (File.Exists(PrefsFile)) return Json.Deserialize<Prefs>(File.ReadAllText(PrefsFile)) ?? new Prefs(); } catch { }
            return new Prefs();
        }
        public static void SavePrefs() { try { Directory.CreateDirectory(Dir); File.WriteAllText(PrefsFile, Json.Serialize(Settings)); } catch { } }

        public static List<Track> Tracks
        {
            get
            {
                lock (gate)
                {
                    if (tracks == null)
                    {
                        try { tracks = File.Exists(TrackFile) ? Json.Deserialize<List<Track>>(File.ReadAllText(TrackFile)) : null; } catch { }
                        if (tracks == null) tracks = new List<Track>();
                        foreach (var t in tracks) { t.Seen = t.Seen.ToLocalTime(); foreach (var p in t.Points) p.T = p.T.ToLocalTime(); }
                    }
                    return tracks.ToList();
                }
            }
        }

        public static Track TrackOf(string id) { return Tracks.FirstOrDefault(t => t.Id == id); }

        /// <summary>Lit toutes les batteries, garde les relevés, et renvoie celles qui viennent de passer sous le seuil.</summary>
        public static List<Reading> Poll()
        {
            var l = Readers.ReadAll();
            var warn = new List<Reading>();
            var now = DateTime.Now;
            var all = Tracks;
            lock (gate)
            {
                foreach (var r in l)
                {
                    var t = tracks.FirstOrDefault(x => x.Id == r.Id);
                    if (t == null) { t = new Track { Id = r.Id }; tracks.Add(t); }
                    t.Name = r.Name; t.Kind = r.Kind;
                    if (r.Off || r.Percent < 0) continue;
                    t.Seen = now;
                    var last = t.Points.LastOrDefault();
                    if (last == null || last.P != r.Percent || last.C != r.Charging || (now - last.T).TotalMinutes >= 10) t.Points.Add(new Point { T = now, P = r.Percent, C = r.Charging });
                    t.Points.RemoveAll(p => p.T < now.AddHours(-48));
                    if (r.Charging || r.Percent > Settings.Threshold + 10) t.Warned = false;
                    else if (r.Percent <= Settings.Threshold && !t.Warned) { t.Warned = true; warn.Add(r); }
                }
                tracks.RemoveAll(t => t.Seen < now.AddDays(-30) && t.Points.Count == 0);
            }
            Latest = l; LatestWhen = now;
            if (!NoSave) try { Directory.CreateDirectory(Dir); lock (gate) File.WriteAllText(TrackFile, Json.Serialize(tracks)); } catch { }
            return Settings.Alert ? warn : new List<Reading>();
        }

        /// <summary>Heures restantes estimées d'après la descente depuis la dernière recharge (-1 = pas assez de recul).</summary>
        public static double Remaining(Track t, int now)
        {
            if (t == null || t.Points.Count < 2 || now <= 0) return -1;
            var pts = t.Points;
            int start = 0;
            for (int i = pts.Count - 1; i > 0; i--) if (pts[i].P > pts[i - 1].P || pts[i].C) { start = i; break; }
            var seg = pts.Skip(start).Where(p => !p.C).ToList();
            if (seg.Count < 2) return -1;
            double hours = (seg.Last().T - seg[0].T).TotalHours;
            int drop = seg[0].P - seg.Last().P;
            if (hours < 0.5 || drop < 2) return -1;
            return now / (drop / hours);
        }

        public static string Hours(double h)
        {
            if (h < 0) return "";
            if (h < 1) return "moins d'une heure";
            if (h < 48) return "environ " + Math.Round(h) + " h";
            return "environ " + Math.Round(h / 24) + " jours";
        }
    }
}
