using System;
using System.Collections.Generic;
using System.IO;

namespace MyDashboard.CaptureApp
{
    /// <summary>Les décrochages du tampon de clips pour une journée.</summary>
    public class BufDay
    {
        public string Day = "";      // aaaa-MM-jj
        public int Stalls;           // ffmpeg n'a plus rien écrit pendant plusieurs secondes
        public int Jerks;            // beaucoup d'images perdues d'un coup
        public int Crashes;          // le tampon s'est arrêté tout seul
        public string LastAt = "";   // HH:mm du dernier
    }

    /// <summary>Santé du tampon de clips : compte les moments où la capture ou le disque n'a pas suivi.</summary>
    public static class BufferHealth
    {
        /// <summary>Suit la progression que ffmpeg annonce chaque seconde (pur : l'heure est donnée).</summary>
        public class Tracker
        {
            public int Stalls, Jerks;
            public long Dup, Drop;
            DateTime last; int fed;
            long dupLine, dropLine;

            /// <summary>Renvoie "stall", "jerk" ou null.</summary>
            public string Feed(DateTime now, long dupFrames, long dropFrames, int fps)
            {
                string what = null;
                if (fed >= 3)      // les premières secondes servent à démarrer : on ne les juge pas
                {
                    double gap = (now - last).TotalSeconds;
                    // seules les images perdues comptent : une image répétée est normale quand l'écran ne bouge pas
                    long lost = Math.Max(0, dropFrames - Drop);
                    if (gap >= 4 && gap < 60) { Stalls++; what = "stall"; }      // au-delà d'une minute : le PC était en veille
                    else if (gap < 4 && lost >= Math.Max(8, fps / 2)) { Jerks++; what = "jerk"; }
                }
                fed++; last = now; Dup = dupFrames; Drop = dropFrames;
                return what;
            }

            /// <summary>Une ligne de « -progress » de ffmpeg (clé=valeur). Renvoie le décrochage constaté, ou null.</summary>
            public string Line(string line, DateTime now, int fps)
            {
                if (string.IsNullOrEmpty(line)) return null;
                int eq = line.IndexOf('=');
                if (eq <= 0) return null;
                string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                long n;
                if (k == "dup_frames") { if (long.TryParse(v, out n)) dupLine = n; }
                else if (k == "drop_frames") { if (long.TryParse(v, out n)) dropLine = n; }
                else if (k == "progress") return Feed(now, dupLine, dropLine, fps);
                return null;
            }
        }

        static BufDay day;
        static DateTime savedAt;
        static readonly object gate = new object();
        static string PathOf { get { return Path.Combine(CapSettings.Dir, "sante-tampon.json"); } }

        /// <summary>Les décrochages d'aujourd'hui (vide si aucun).</summary>
        public static BufDay Today
        {
            get
            {
                lock (gate)
                {
                    if (day == null) day = MyDashboard.Json.Load<BufDay>(PathOf) ?? new BufDay();
                    var d = DateTime.Now.ToString("yyyy-MM-dd");
                    if (day.Day != d) day = new BufDay { Day = d };
                    return day;
                }
            }
        }

        /// <summary>Note un décrochage du vrai tampon ("stall", "jerk", "crash").</summary>
        public static void Note(string what)
        {
            if (what == null) return;
            var d = Today;
            lock (gate)
            {
                if (what == "stall") d.Stalls++; else if (what == "jerk") d.Jerks++; else if (what == "crash") d.Crashes++; else return;
                d.LastAt = DateTime.Now.ToString("HH:mm");
                // un à-coup peut revenir chaque seconde : on n'écrit pas le fichier plus d'une fois toutes les 20 s
                if (what != "jerk" || (DateTime.Now - savedAt).TotalSeconds >= 20) { savedAt = DateTime.Now; MyDashboard.Json.Save(PathOf, d); }
            }
        }

        public static void Flush() { lock (gate) { if (day != null && day.Stalls + day.Jerks + day.Crashes > 0) MyDashboard.Json.Save(PathOf, day); } }

        /// <summary>Faut-il le signaler ? Un ou deux à-coups isolés (écran de chargement) ne comptent pas.</summary>
        public static bool Worth(BufDay d) { return d != null && (d.Stalls + d.Crashes > 0 || d.Jerks >= 3); }

        public static int Count(BufDay d) { return d == null ? 0 : d.Stalls + d.Crashes + d.Jerks; }

        /// <summary>La phrase à montrer dans Capture, ou rien.</summary>
        public static string Message(BufDay d)
        {
            if (!Worth(d)) return null;
            var parts = new List<string>();
            if (d.Stalls > 0) parts.Add("il s'est figé " + d.Stalls + " fois");
            if (d.Jerks > 0) parts.Add("il a perdu des images " + d.Jerks + " fois");
            if (d.Crashes > 0) parts.Add("il s'est arrêté tout seul " + d.Crashes + " fois");
            return "Le tampon de clips a décroché " + Count(d) + " fois aujourd'hui" + (d.LastAt.Length > 0 ? " (dernière fois à " + d.LastAt.Replace(":", "h") + ")" : "") + " : " + string.Join(", ", parts)
                + ". À ces moments-là, la carte graphique ou le disque ne suivait pas. Si ça revient : baisse la qualité ou les images par seconde, mets le tampon sur un autre disque, ou vérifie qu'un autre logiciel de clips ne tourne pas en même temps.";
        }
    }
}
