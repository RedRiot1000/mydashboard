using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MyDashboard.RustDiagApp
{
    /// <summary>Une tranche de la vue d'ensemble (une semaine, un moment de la journée) : temps joué et lags signalés.</summary>
    public class OverviewSlot
    {
        public string Label;
        public double Hours;
        public int Lags;
        public int Sessions;
        public double PerHour { get { return Hours > 0 ? Lags / Hours : 0; } }
    }

    /// <summary>Toutes les parties d'un jeu, vues de haut : tendance, moments où ça lag, causes qui reviennent.</summary>
    public class GameOverview
    {
        public string Game;
        public int Sessions, Lags, Net, Pc, Other;
        public double Hours;
        public DateTime First;
        public List<OverviewSlot> Weeks = new List<OverviewSlot>();    // 8 dernières semaines, la plus ancienne d'abord
        public List<OverviewSlot> Moments = new List<OverviewSlot>();  // matin, après-midi, soirée, nuit
        public OverviewSlot Week = new OverviewSlot { Label = "en semaine" }, Weekend = new OverviewSlot { Label = "le week-end" };
        public List<KeyValuePair<string, int>> Causes = new List<KeyValuePair<string, int>>();
        public List<OverviewSlot> Servers = new List<OverviewSlot>();  // les serveurs les plus joués, quand l'adresse est connue
        public double PerHour { get { return Hours > 0 ? Lags / Hours : 0; } }
    }

    public static class Overviews
    {
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public const double MinHours = 2;   // en dessous, une tranche ne dit rien de fiable

        static readonly string[] MomentNames = { "la nuit (minuit – 6 h)", "le matin (6 h – midi)", "l'après-midi (midi – 18 h)", "en soirée (18 h – minuit)" };

        static DateTime Monday(DateTime d) { var day = d.Date; return day.AddDays(-(((int)day.DayOfWeek + 6) % 7)); }

        public static GameOverview Build(string game, List<GameSession> all, DateTime now)
        {
            var of = all.Where(g => g.Game == game).OrderBy(g => g.Start).ToList();
            var o = new GameOverview { Game = game, Sessions = of.Count };
            if (of.Count == 0) return o;
            o.First = of[0].Start;
            o.Hours = of.Sum(g => g.Minutes) / 60;
            o.Lags = of.Sum(g => g.Lags);
            o.Net = of.Sum(g => g.Verdicts.Count(v => v == "net"));
            o.Pc = of.Sum(g => g.Verdicts.Count(v => v == "pc"));
            o.Other = o.Lags - o.Net - o.Pc;

            var thisWeek = Monday(now);
            for (int w = 7; w >= 0; w--)
            {
                var from = thisWeek.AddDays(-7 * w);
                o.Weeks.Add(new OverviewSlot { Label = w == 0 ? "cette sem." : from.ToString("d MMM", Fr) });
            }
            foreach (var n in MomentNames) o.Moments.Add(new OverviewSlot { Label = n });

            foreach (var g in of)
            {
                // le temps joué est réparti par pas de 5 minutes (une partie peut passer minuit ou changer de semaine)
                for (var t = g.Start; t < g.End; t = t.AddMinutes(5))
                {
                    double h = Math.Min(5, (g.End - t).TotalMinutes) / 60;
                    o.Moments[t.Hour / 6].Hours += h;
                    (t.DayOfWeek == DayOfWeek.Saturday || t.DayOfWeek == DayOfWeek.Sunday ? o.Weekend : o.Week).Hours += h;
                    int wi = 7 - (int)((thisWeek - Monday(t)).TotalDays / 7);
                    if (wi >= 0 && wi < 8) o.Weeks[wi].Hours += h;
                }
                // sans l'heure exacte du lag (anciennes mesures), il est compté au début de la partie
                for (int k = 0; k < g.Lags; k++)
                {
                    var t = g.LagTimes != null && k < g.LagTimes.Count ? g.LagTimes[k] : g.Start;
                    o.Moments[t.Hour / 6].Lags++;
                    (t.DayOfWeek == DayOfWeek.Saturday || t.DayOfWeek == DayOfWeek.Sunday ? o.Weekend : o.Week).Lags++;
                    int wi = 7 - (int)((thisWeek - Monday(t)).TotalDays / 7);
                    if (wi >= 0 && wi < 8) o.Weeks[wi].Lags++;
                }
            }
            o.Servers = of.Where(g => !string.IsNullOrEmpty(g.Server)).GroupBy(g => g.Server)
                .Select(x => new OverviewSlot { Label = x.Key, Hours = x.Sum(g => g.Minutes) / 60, Lags = x.Sum(g => g.Lags), Sessions = x.Count() })
                .OrderByDescending(x => x.Hours).Take(4).ToList();
            o.Causes = of.SelectMany(g => g.Causes ?? new List<string>()).Where(c => !string.IsNullOrEmpty(c)).GroupBy(c => c)
                .Select(x => new KeyValuePair<string, int>(x.Key, x.Count())).OrderByDescending(x => x.Value).ThenBy(x => x.Key).Take(4).ToList();
            return o;
        }

        static string N(double v) { return v.ToString("0.0", Fr); }
        static string Pct(int part, int total) { return Math.Round(part * 100.0 / total).ToString("0", Fr) + " %"; }

        /// <summary>Le total : « 42 h sur 23 parties depuis le 12 nov. : 1,4 lag signalé par heure. »</summary>
        public static string Headline(GameOverview o)
        {
            if (o.Sessions == 0) return "Pas encore de partie.";
            return LagHistory.Duration(o.Hours * 60) + " sur " + o.Sessions + " partie" + (o.Sessions > 1 ? "s" : "") + " depuis le " + o.First.ToString("d MMM", Fr) + " : "
                + (o.Lags == 0 ? "aucun lag signalé." : N(o.PerHour) + " lag" + (o.PerHour >= 2 ? "s" : "") + " signalé" + (o.PerHour >= 2 ? "s" : "") + " par heure.");
        }

        /// <summary>D'où viennent les lags, en parts.</summary>
        public static string Origin(GameOverview o)
        {
            if (o.Lags == 0) return null;
            var parts = new List<string>();
            if (o.Net > 0) parts.Add(Pct(o.Net, o.Lags) + " connexion");
            if (o.Pc > 0) parts.Add(Pct(o.Pc, o.Lags) + " PC");
            if (o.Other > 0) parts.Add(Pct(o.Other, o.Lags) + " jeu ou serveur");
            return "D'où ça vient (" + o.Lags + " lag" + (o.Lags > 1 ? "s" : "") + ") : " + string.Join(", ", parts) + ".";
        }

        /// <summary>Les deux dernières semaines contre les six d'avant. verdict : 1 mieux, -1 moins bien, 0 pareil ou pas assez joué.</summary>
        public static string Trend(GameOverview o, out int verdict)
        {
            verdict = 0;
            if (o.Weeks.Count < 8) return null;
            var recent = o.Weeks.Skip(6).ToList(); var before = o.Weeks.Take(6).ToList();
            double hr = recent.Sum(w => w.Hours), hb = before.Sum(w => w.Hours);
            if (hr < MinHours || hb < MinHours) return null;
            double r = recent.Sum(w => w.Lags) / hr, b = before.Sum(w => w.Lags) / hb;
            double gap = Math.Max(0.3, Math.Max(r, b) * 0.25);
            verdict = r < b - gap ? 1 : r > b + gap ? -1 : 0;
            return "Ces deux dernières semaines : " + N(r) + " lag par heure, contre " + N(b) + " les six d'avant"
                + (verdict > 0 ? " : ça s'améliore." : verdict < 0 ? " : ça se dégrade." : " : c'est stable.");
        }

        /// <summary>Une ligne par serveur : « 51.38.112.47  —  3 parties, 6 h 10, 2,1 lags par heure ».</summary>
        public static List<string> ServerLines(GameOverview o)
        {
            return o.Servers.Select(s => s.Label + "  —  " + s.Sessions + " partie" + (s.Sessions > 1 ? "s" : "") + ", " + LagHistory.Duration(s.Hours * 60) + ", "
                + (s.Lags == 0 ? "aucun lag signalé" : N(s.PerHour) + " lag" + (s.PerHour >= 2 ? "s" : "") + " par heure")).ToList();
        }

        /// <summary>Le serveur où ça lag nettement plus que sur les autres (assez joué, au moins 3 lags, moitié plus que le reste). null sinon.</summary>
        public static string WorstServer(GameOverview o)
        {
            foreach (var s in o.Servers.Where(x => x.Hours >= MinHours && x.Lags >= 3).OrderByDescending(x => x.PerHour))
            {
                double restH = o.Hours - s.Hours; int restL = o.Lags - s.Lags;
                if (restH < MinHours) continue;
                double rest = restL / restH;
                if (s.PerHour >= rest * 1.5 && s.PerHour - rest >= 0.5)
                    return "Ça lag surtout sur le serveur " + s.Label + " : " + N(s.PerHour) + " par heure, contre " + N(rest) + " ailleurs.";
            }
            return null;
        }

        /// <summary>Le moment où ça lag nettement plus que d'habitude (assez joué, au moins 3 lags, moitié plus que la moyenne). null sinon.</summary>
        public static string WorstMoment(GameOverview o)
        {
            if (o.Lags < 3) return null;
            var slots = o.Moments.Concat(new[] { o.Week, o.Weekend }).Where(s => s.Hours >= MinHours && s.Lags >= 3 && s.PerHour >= o.PerHour * 1.5).OrderByDescending(s => s.PerHour).ToList();
            if (slots.Count == 0) return null;
            var w = slots[0];
            return "Ça lag surtout " + w.Label + " : " + N(w.PerHour) + " par heure, contre " + N(o.PerHour) + " en moyenne.";
        }
    }
}
