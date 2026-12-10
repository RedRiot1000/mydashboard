using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using MyDashboard.MonPcApp;
using MyDashboard.TraficApp;

namespace MyDashboard.RustDiagApp
{
    /// <summary>
    /// La fiche d'une partie : ce que « Pourquoi ça lag ? », Trafic réseau et le suivi des températures de Mon PC
    /// ont chacun enregistré de leur côté, rapproché par l'heure. Rien de plus n'est mesuré.
    /// </summary>
    public class GameSheet
    {
        public GameSession S;
        public List<Sample> Samples = new List<Sample>();
        public List<Drop> Drops = new List<Drop>();
        public GameNetLog Net;                                   // null : Trafic réseau n'a pas suivi cette partie
        public GSession Line;                                    // null : Trafic › En partie n'a pas mesuré cette partie (charge seconde par seconde, serveur)
        public List<KeyValuePair<DateTime, double>> CpuTemp = new List<KeyValuePair<DateTime, double>>();   // vide : pas de suivi des températures
        public List<LagMarker> Changes = new List<LagMarker>();  // ce qui avait changé sur le PC juste avant

        public double CpuTempMax { get { return CpuTemp.Count == 0 ? -1 : CpuTemp.Max(x => x.Value); } }
    }

    public static class Sheets
    {
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public const long BigDownload = 50L << 20;   // en dessous, un autre programme n'a pas vraiment pesé sur la connexion

        /// <summary>Parmi des relevés datés, celui qui recouvre le mieux la partie (au moins la moitié de la plus courte des deux).</summary>
        public static T Match<T>(IEnumerable<T> items, Func<T, DateTime> from, Func<T, DateTime> to, DateTime start, DateTime end) where T : class
        {
            T best = null; double bestSec = 0;
            foreach (var n in items ?? new List<T>())
            {
                if (n == null) continue;
                DateTime s = from(n), e = to(n);
                double over = ((e < end ? e : end) - (s > start ? s : start)).TotalSeconds;
                double shortest = Math.Min((e - s).TotalSeconds, (end - start).TotalSeconds);
                if (over <= 0 || shortest <= 0 || over < shortest * 0.5) continue;
                if (over > bestSec) { best = n; bestSec = over; }
            }
            return best;
        }

        public static GameNetLog MatchNet(List<GameNetLog> nets, DateTime start, DateTime end) { return Match(nets, n => n.Start, n => n.End, start, end); }
        public static GSession MatchLine(List<GSession> lines, DateTime start, DateTime end) { return Match(lines, n => n.Start, n => n.End, start, end); }

        /// <summary>Donne à chaque partie l'adresse de son serveur, relevée par Trafic › En partie.</summary>
        public static void AttachServers(List<GameSession> history, List<GSession> lines)
        {
            foreach (var g in history)
            {
                var l = MatchLine(lines, g.Start, g.End);
                g.Server = l == null || string.IsNullOrEmpty(l.Server) ? "" : l.Server;
            }
        }

        /// <summary>La charge habituelle de la connexion pendant la partie (médiane, en ko/s).</summary>
        public static int UsualLoad(GSession s)
        {
            if (s == null || s.Load.Count == 0) return 0;
            var l = s.Load.OrderBy(x => x).ToList();
            return l[l.Count / 2];
        }

        /// <summary>
        /// La connexion était-elle chargée pendant ce lag ? Pic de la carte réseau (ko/s) entre 10 s avant et 5 s après,
        /// comparé à l'habitude de la partie : il faut au moins 400 ko/s et quatre fois plus que d'habitude.
        /// </summary>
        public static bool Loaded(GSession s, Drop d, out int peak, out int usual, out List<string> procs)
        {
            peak = 0; usual = UsualLoad(s); procs = new List<string>();
            if (s == null || s.Load.Count == 0) return false;
            int a = (int)(d.Start - s.Start).TotalSeconds - 10, b = (int)((d.End ?? d.Start) - s.Start).TotalSeconds + 5;
            a = Math.Max(0, a); b = Math.Min(s.Load.Count - 1, b);
            if (b < a) return false;
            for (int i = a; i <= b; i++) peak = Math.Max(peak, s.Load[i]);
            // les programmes notés par Trafic à ce moment (seulement si sa surveillance des programmes tournait)
            foreach (var sp in s.Spikes.Where(x => x.At + x.Seconds >= a && x.At <= b)) foreach (var p in sp.Procs) if (!procs.Contains(p)) procs.Add(p);
            return peak >= 400 && peak >= usual * 4;
        }

        static string Ko(int ko) { return Traffic.Rate(ko * 1024.0); }

        /// <summary>Température du processeur pendant la partie, relue dans le suivi de Mon PC (au plus ~600 points).</summary>
        public static List<KeyValuePair<DateTime, double>> CpuTemps(DateTime start, DateTime end)
        {
            var res = new List<KeyValuePair<DateTime, double>>();
            try
            {
                foreach (var f in TempRecorder.SessionFiles())
                {
                    DateTime st;
                    if (!DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f), "yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out st)) continue;
                    if (st > end || st < start.AddHours(-7)) continue;   // un suivi dure 6 h au plus
                    var s = TempRecorder.Load(f);
                    if (s == null) continue;
                    foreach (var p in s.Points)
                    {
                        var t = s.Start.AddSeconds(p.T);
                        double v;
                        if (t >= start && t <= end && p.V.TryGetValue("cpu.temp", out v) && v > 0) res.Add(new KeyValuePair<DateTime, double>(t, v));
                    }
                }
            }
            catch { }
            res = res.OrderBy(x => x.Key).ToList();
            if (res.Count > 600) { int step = res.Count / 600 + 1; res = res.Where((x, i) => i % step == 0).ToList(); }
            return res;
        }

        /// <summary>Assemble la fiche. nets / temps : donnés par les tests et la démo ; sinon les vrais fichiers sont relus.</summary>
        public static GameSheet Build(GameSession g, List<LagMarker> markers, List<GameNetLog> nets = null, List<KeyValuePair<DateTime, double>> temps = null, List<GSession> lines = null)
        {
            var sh = new GameSheet { S = g };
            if (!string.IsNullOrEmpty(g.Path) && File.Exists(g.Path))
            {
                string game; DateTime start;
                sh.Samples = LagHistory.ReadSamples(g.Path, out game, out start);
                sh.Drops = LagHistory.Drops(sh.Samples);
            }
            try { sh.Net = MatchNet(nets ?? Traffic.GameLogs(), g.Start, g.End); } catch { }
            try { sh.Line = MatchLine(lines ?? GameNet.Load(), g.Start, g.End); } catch { }
            sh.CpuTemp = temps ?? CpuTemps(g.Start, g.End);
            // un repère automatique est posé quelques secondes avant le début de la partie qui l'a déclenché
            sh.Changes = (markers ?? new List<LagMarker>()).Where(m => m.Auto && (m.Game == null || m.Game == g.Game) && m.When >= g.Start.AddMinutes(-3) && m.When <= g.Start.AddMinutes(2))
                .OrderBy(m => m.Text).ToList();
            return sh;
        }

        static string Other(NetProc o)
        {
            return o.Label + " a téléchargé " + Traffic.Size(o.TotDown) + " pendant la partie" + (o.Down > 0 ? " (jusqu'à " + Traffic.Rate(o.Down) + ")" : "");
        }

        /// <summary>Le bilan en quelques phrases.</summary>
        public static string Summary(GameSheet sh)
        {
            var g = sh.S;
            var parts = new List<string>();
            parts.Add(LagHistory.Duration(g.Minutes) + " de " + g.Game + " : " + LagHistory.LagText(g) + ".");
            if (sh.Net != null)
            {
                var big = sh.Net.Others.Where(o => o.TotDown >= BigDownload).OrderByDescending(o => o.TotDown).ToList();
                if (big.Count == 0) parts.Add("Aucun autre programme n'a pesé sur la connexion.");
                else parts.Add(Other(big[0]) + (big.Count > 1 ? ", et " + (big.Count - 1) + " autre" + (big.Count > 2 ? "s" : "") + " programme" + (big.Count > 2 ? "s" : "") + " aussi" : "") + ".");
            }
            if (sh.Line != null)
            {
                int pk, us; List<string> pr;
                int loaded = sh.Drops.Count(d => Loaded(sh.Line, d, out pk, out us, out pr));
                if (loaded > 0) parts.Add(loaded == 1 ? "1 lag est tombé pendant que la connexion était chargée." : loaded + " lags sont tombés pendant que la connexion était chargée.");
            }
            var temps = new List<string>();
            if (g.HasGpu && g.GpuTempMax > 0) temps.Add("carte graphique jusqu'à " + g.GpuTempMax.ToString("0", Fr) + " °C");
            if (sh.CpuTempMax > 0) temps.Add("processeur jusqu'à " + sh.CpuTempMax.ToString("0", Fr) + " °C");
            if (temps.Count > 0) { var t = string.Join(", ", temps); parts.Add(char.ToUpper(t[0], Fr) + t.Substring(1) + "."); }
            if (sh.Changes.Count > 0) parts.Add("Nouveau depuis la partie d'avant : " + string.Join(" ; ", sh.Changes.Select(c => c.Text)) + ".");
            return string.Join(" ", parts);
        }

        /// <summary>Un lag par ligne : l'heure, le verdict et la cause principale.</summary>
        public static List<string> LagLines(GameSheet sh)
        {
            var l = new List<string>();
            foreach (var d in sh.Drops)
            {
                var top = d.Findings.FirstOrDefault(f => f.Score >= 40);
                var line = (d.End ?? d.Start).ToString("HH:mm") + "  —  " + (top == null ? "ni le PC ni la connexion (jeu ou serveur)" : (top.Net ? "connexion : " : "PC : ") + top.Title);
                int peak, usual; List<string> procs;
                if (Loaded(sh.Line, d, out peak, out usual, out procs))
                    line += "  ·  connexion chargée à ce moment : " + Ko(peak) + " (d'habitude " + Ko(usual) + ")" + (procs.Count > 0 ? ", par " + string.Join(", ", procs.Take(2)) : "");
                l.Add(line);
            }
            return l;
        }

        /// <summary>La cause qui revient le plus pendant la partie (« 3 lags sur 4 : … »), null s'il n'y a pas au moins deux lags de même cause.</summary>
        public static string MainCause(GameSheet sh)
        {
            var tops = sh.Drops.Select(d => d.Findings.FirstOrDefault(f => f.Score >= 40)).Where(f => f != null).GroupBy(f => f.Title).OrderByDescending(x => x.Count()).FirstOrDefault();
            if (tops == null || tops.Count() < 2) return null;
            return tops.Count() + " lags sur " + sh.Drops.Count + " ont la même cause : " + tops.Key + ". " + tops.First().Detail;
        }

        /// <summary>Le serveur de la partie, tel que Trafic › En partie l'a trouvé (null si inconnu).</summary>
        public static string ServerLine(GameSheet sh)
        {
            if (sh.Line == null || string.IsNullOrEmpty(sh.Line.Server)) return null;
            var srv = sh.Line.Srv.Where(x => x >= 0).ToList();
            int lost = sh.Line.Srv.Count(x => x == -1), measured = sh.Line.Srv.Count(x => x != -2);
            string ping = srv.Count == 0 ? "" : "  —  ping moyen " + Math.Round(srv.Average()) + " ms, pire " + srv.Max() + " ms"
                + (measured > 0 && lost > 0 ? ", " + (lost * 100.0 / measured).ToString("0.0", Fr) + " % de pertes" : "") + (sh.Line.TargetIsHop ? " (mesuré sur le dernier relais avant lui)" : "");
            return "Serveur : " + sh.Line.Server + ping;
        }

        /// <summary>Les autres programmes qui ont utilisé la connexion, du plus gros au plus petit.</summary>
        public static List<string> NetLines(GameSheet sh)
        {
            if (sh.Net == null) return new List<string>();
            return sh.Net.Others.OrderByDescending(o => o.TotDown + o.TotUp).Take(5)
                .Select(o => o.Label + "  —  " + Traffic.Size(o.TotDown) + " reçus, " + Traffic.Size(o.TotUp) + " envoyés" + (o.Down > 0 ? ", pic " + Traffic.Rate(o.Down) : "")).ToList();
        }
    }
}
