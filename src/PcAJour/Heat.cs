using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Linq;
using System.Management;

namespace MyDashboard.PcAJourApp
{
    public class HeatState
    {
        public int Throttles; public DateTime LastThrottle;   // « le processeur est bridé par le firmware » (Windows)
        public double CpuMax = -1, GpuMax = -1;                 // plus haute température vue par Mon PC, -1 si pas de capteurs
        public int BatteryPct = -1;                             // capacité restante de la batterie par rapport au neuf, -1 si pas de batterie
        public bool Laptop;
    }

    /// Chauffe et alimentation : processeur bridé, températures trop hautes, batterie usée.
    public static class Heat
    {
        public const int Days = 14;

        public static List<Item> Diagnose(HeatState s)
        {
            var res = new List<Item>();
            string clean = s.Laptop
                ? "Pose le portable sur une surface dure (pas un lit ni un canapé), dépoussière les grilles d'aération, et branche le chargeur d'origine."
                : "Dépoussière la tour et le ventirad, vérifie que tous les ventilateurs tournent, et que le PC n'est pas collé à un mur ou enfermé dans un meuble.";
            bool hot = s.CpuMax >= 95 || s.GpuMax >= 90;
            if (s.CpuMax >= 95)
                res.Add(new Item(Sections.Health, "Chauffe : processeur à " + Math.Round(s.CpuMax) + " °C", St.Tune,
                    "C'est sa limite : au-delà il ralentit tout seul pour se protéger, ce qui donne des saccades en jeu. " + clean + " Si ça ne suffit pas, la pâte thermique est à refaire.")
                    .Link("Mon PC", "module:monpc"));
            if (s.GpuMax >= 90)
                res.Add(new Item(Sections.Health, "Chauffe : carte graphique à " + Math.Round(s.GpuMax) + " °C", St.Tune,
                    "C'est trop chaud : elle baisse ses performances, et peut faire planter les jeux. " + clean + " Tu peux aussi limiter les images par seconde dans les jeux.")
                    .Link("Mon PC", "module:monpc"));
            if (s.Throttles >= 3)
                res.Add(new Item(Sections.Health, "Processeur bridé " + s.Throttles + " fois", hot ? St.Tune : St.Check,
                    "En " + Days + " jours, la dernière fois le " + s.LastThrottle.ToString("dd/MM 'à' HH'h'mm") + " : la carte mère a limité sa vitesse. Les causes habituelles sont la chauffe"
                    + (s.Laptop ? ", un chargeur trop faible ou une batterie presque vide. " : " ou une alimentation qui ne suit pas. ") + clean)
                    .Link("Mon PC", "module:monpc"));
            if (s.BatteryPct >= 0 && s.BatteryPct < 60)
                res.Add(new Item(Sections.Health, "Batterie usée : " + s.BatteryPct + " % de sa capacité d'origine", s.BatteryPct < 40 ? St.Tune : St.Check,
                    "Elle tient beaucoup moins longtemps que neuve" + (s.BatteryPct < 40 ? ", et le portable peut s'éteindre d'un coup quand elle est basse. Il est temps de la remplacer." : ". Rien d'urgent, mais elle sera à remplacer."))
                    .Link("Batterie", "ms-settings:batterysaver"));
            if (res.Count == 0 && (s.CpuMax > 0 || s.GpuMax > 0))
                res.Add(new Item(Sections.Health, "Chauffe", St.Ok,
                    "Rien d'anormal : " + string.Join(", ", new[] { s.CpuMax > 0 ? "processeur jusqu'à " + Math.Round(s.CpuMax) + " °C" : null, s.GpuMax > 0 ? "carte graphique jusqu'à " + Math.Round(s.GpuMax) + " °C" : null }.Where(x => x != null))
                    + " depuis que le suivi de Mon PC tourne. Le vrai test se fait en jeu.").Link("Mon PC", "module:monpc"));
            return res;
        }

        // ---------- lecture de Windows ----------

        public static HeatState Read(bool laptop)
        {
            var s = new HeatState { Laptop = laptop };
            try
            {
                var q = new EventLogQuery("System", PathType.LogName,
                    "*[System[Provider[@Name='Microsoft-Windows-Kernel-Processor-Power'] and EventID=37 and TimeCreated[timediff(@SystemTime) <= " + (Days * 86400000L) + "]]]");
                var times = new HashSet<DateTime>();
                using (var r = new EventLogReader(q))
                {
                    EventRecord e;
                    while ((e = r.ReadEvent()) != null)
                        if (e.TimeCreated != null) times.Add(new DateTime(e.TimeCreated.Value.Ticks / TimeSpan.TicksPerMinute * TimeSpan.TicksPerMinute));   // une ligne par cœur : on compte par minute
                }
                s.Throttles = times.Count;
                if (times.Count > 0) s.LastThrottle = times.Max();
            }
            catch { }
            try
            {
                var snap = MonPcApp.Sensors.Latest();
                if (snap != null)
                    foreach (var v in snap.Values.Where(x => x.Type == "Temperature"))
                    {
                        double t = double.IsNaN(v.Max) ? v.Value : Math.Max(v.Max, v.Value);
                        if (t <= 0 || t > 130) continue;
                        if (v.Kind == "Cpu") s.CpuMax = Math.Max(s.CpuMax, t);
                        else if ((v.Kind ?? "").StartsWith("Gpu") && (v.Name ?? "").IndexOf("Hot Spot", StringComparison.OrdinalIgnoreCase) < 0) s.GpuMax = Math.Max(s.GpuMax, t);
                    }
            }
            catch { }
            try
            {
                long design = 0, full = 0;
                using (var q = new ManagementObjectSearcher(@"root\wmi", "SELECT DesignedCapacity FROM BatteryStaticData"))
                    foreach (ManagementObject o in q.Get()) design += Convert.ToInt64(o["DesignedCapacity"]);
                using (var q = new ManagementObjectSearcher(@"root\wmi", "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity"))
                    foreach (ManagementObject o in q.Get()) full += Convert.ToInt64(o["FullChargedCapacity"]);
                if (design > 0 && full > 0) s.BatteryPct = (int)Math.Min(100, full * 100 / design);
            }
            catch { }
            return s;
        }

        // ---------- test sans fenêtre ----------
        public static void Test(Action<bool, string> check)
        {
            check(Diagnose(new HeatState()).Count == 0, "sans capteurs ni alerte : rien à dire");
            var ok = Diagnose(new HeatState { CpuMax = 76, GpuMax = 71 });
            check(ok.Count == 1 && ok[0].Status == St.Ok && ok[0].Detail.Contains("76 °C") && ok[0].Detail.Contains("71 °C"), "températures normales : ligne verte avec les maximums");
            var hot = Diagnose(new HeatState { CpuMax = 98, GpuMax = 92, Throttles = 5, LastThrottle = new DateTime(2026, 12, 11, 21, 0, 0) });
            check(hot.Count == 3 && hot.All(i => i.Status == St.Tune) && hot[0].Detail.Contains("ventirad") && hot[2].Title.Contains("5 fois"), "processeur et carte trop chauds, processeur bridé : trois lignes à corriger");
            var lap = Diagnose(new HeatState { Laptop = true, Throttles = 4, LastThrottle = DateTime.Now, BatteryPct = 35 });
            check(lap.Count == 2 && lap[0].Status == St.Check && lap[0].Detail.Contains("chargeur") && lap[0].Detail.Contains("surface dure") && lap[1].Status == St.Tune && lap[1].Title.Contains("35 %"), "portable bridé et batterie très usée : conseils de portable");
            check(Diagnose(new HeatState { Laptop = true, BatteryPct = 82, Throttles = 2 }).Count == 0 && Diagnose(new HeatState { BatteryPct = 55 })[0].Status == St.Check, "batterie correcte ignorée, batterie moyenne à vérifier");
        }
    }
}
