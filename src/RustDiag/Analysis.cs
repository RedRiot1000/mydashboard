using System;
using System.Collections.Generic;
using System.Linq;

namespace MyDashboard.RustDiagApp
{
    public class Finding
    {
        public int Score;
        public string Title, Detail;
        public bool Net;        // la cause est la connexion (sinon le PC)
    }

    public class Row
    {
        public string Label, Before, During;
    }

    public class Drop
    {
        public DateTime Start;
        public DateTime? End;
        public List<Finding> Findings = new List<Finding>();
        public List<Row> Rows = new List<Row>();
        public bool NoBaseline;

        /// <summary>Le verdict en une ligne : d'où vient le lag.</summary>
        public string Verdict
        {
            get
            {
                var top = Findings.FirstOrDefault(f => f.Score >= 40);
                if (top == null) return "Ni ton PC ni ta connexion : sans doute le jeu ou son serveur";
                return top.Net ? "C'est la connexion (lag réseau, téléportations)" : "C'est le PC (saccades d'image)";
            }
        }
    }

    /// <summary>Compare les mesures pendant une chute à celles des deux minutes d'avant.</summary>
    public static class Analysis
    {
        const ulong ThermalBits = 0x20 | 0x40 | 0x80;   // limitation thermique logicielle, matérielle, frein d'alimentation

        static double Avg(List<Sample> l, Func<Sample, double> f) { return l.Count == 0 ? 0 : l.Average(f); }

        public static void Run(Drop d, List<Sample> all, List<Drop> drops, List<PingResult> pings)
        {
            DateTime end = d.End ?? DateTime.Now;
            // On réagit toujours après le début de la chute : les 10 dernières secondes avant le marquage ne servent pas de référence
            var before = all.Where(s => s.Time >= d.Start.AddSeconds(-150) && s.Time < d.Start.AddSeconds(-10)
                                     && !drops.Any(o => o != d && s.Time >= o.Start && s.Time <= (o.End ?? DateTime.MaxValue))).ToList();
            var during = all.Where(s => s.Time >= d.Start && s.Time <= end).ToList();
            if (during.Count == 0) during = all.Where(s => s.Time <= end).Reverse().Take(1).ToList();

            d.Findings.Clear(); d.Rows.Clear();
            d.NoBaseline = before.Count < 3;
            if (during.Count == 0) return;

            // Une mesure qui n'a pas pu être lue vaut 0 dans l'échantillon : elle ne doit pas compter comme « 0 % » ou « 0 Go de libre »,
            // sinon on accuse à tort la RAM, le processeur ou la carte graphique. Chaque moyenne ne prend que les mesures réellement lues.
            var gB = before.Where(s => s.HasGpu).ToList(); var gD = during.Where(s => s.HasGpu).ToList();
            var fB = before.Where(s => s.CpuFreq > 0).ToList(); var fD = during.Where(s => s.CpuFreq > 0).ToList();
            var rB = before.Where(s => s.RamFreeMo > 0).ToList(); var rD = during.Where(s => s.RamFreeMo > 0).ToList();
            bool gpuCmp = gB.Count >= 3 && gD.Count > 0;       // la carte graphique peut être comparée à avant
            bool freqCmp = fB.Count >= 3 && fD.Count > 0;
            double gpuB = Avg(gB, s => s.Gpu), gpuD = Avg(gD, s => s.Gpu);
            double mhzB = Avg(gB, s => s.GpuMhz), mhzD = Avg(gD, s => s.GpuMhz);
            double tempD = during.Max(s => s.GpuC);
            double sharedB = Avg(gB, s => s.SharedMo), sharedD = Avg(gD, s => s.SharedMo);
            double vramB = Avg(gB, s => s.VramMo), vramD = Avg(gD, s => s.VramMo);
            double mainB = Avg(before, s => s.Main), mainD = Avg(during, s => s.Main);
            double freqB = Avg(fB, s => s.CpuFreq), freqD = Avg(fD, s => s.CpuFreq);
            double ramD = rD.Count == 0 ? -1 : rD.Min(s => s.RamFreeMo), ramB = Avg(rB, s => s.RamFreeMo);
            double pagesB = Avg(before, s => s.PagesIn), pagesD = Avg(during, s => s.PagesIn);
            double diskB = Avg(before, s => s.DiskMo), diskD = Avg(during, s => s.DiskMo);

            d.Rows.Add(R("Carte graphique", gB, gpuB, gpuD, "0", " %", gD.Count > 0));
            d.Rows.Add(R("Fréquence graphique", gB, mhzB, mhzD, "0", " MHz", gD.Count > 0));
            d.Rows.Add(R("Mémoire vidéo", gB, vramB / 1024, vramD / 1024, "0.0", " Go", gD.Count > 0));
            d.Rows.Add(R("Débordement vidéo", gB, sharedB, sharedD, "0", " Mo", gD.Count > 0));
            d.Rows.Add(R("Fil principal du jeu", before, mainB, mainD, "0", " %"));
            double cpuB = Avg(before, s => s.CpuTotal), cpuD = Avg(during, s => s.CpuTotal);
            d.Rows.Add(R("Processeur (total)", before, cpuB, cpuD, "0", " %"));
            d.Rows.Add(R("Fréquence processeur", fB, freqB, freqD, "0", " %", fD.Count > 0));
            d.Rows.Add(R("RAM disponible", rB, ramB / 1024, ramD / 1024, "0.0", " Go", rD.Count > 0));

            bool hasBase = !d.NoBaseline;

            // Mémoire vidéo saturée : le jeu doit passer par la RAM, bien plus lente
            if ((hasBase && gpuCmp && sharedD - sharedB >= 200) || (!(hasBase && gpuCmp) && sharedD >= 500))
                Add(d, 90, "La mémoire vidéo a débordé",
                    string.Format("{0:0} Mo sont passés dans la RAM, contre {1:0} Mo avant. La carte graphique travaille alors beaucoup plus lentement.", sharedD, sharedB));

            // Fréquence de la carte graphique
            ulong reasons = during.Aggregate(0UL, (a, s) => a | s.Reasons);
            if ((reasons & ThermalBits) != 0 || tempD >= 85)
                Add(d, 95, "La carte graphique a limité sa puissance",
                    string.Format("Elle a atteint {0:0} °C ou son alimentation l'a freinée. Vérifie la ventilation du boîtier.", tempD));
            else if (hasBase && gpuCmp && mhzD < mhzB * 0.7 && gpuD >= 80)
                Add(d, 85, "La carte graphique a ralenti alors qu'elle était chargée",
                    string.Format("Sa fréquence est passée de {0:0} à {1:0} MHz avec {2:0} % d'utilisation.", mhzB, mhzD, gpuD));

            // Un autre logiciel
            var names = during.Where(s => s.Other != "").Select(s => s.Other).Distinct();
            string worst = null; double worstPct = 0, worstBase = 0;
            foreach (var n in names)
            {
                string name = n;
                double dur = during.Where(s => s.Other == name).Sum(s => s.OtherPct) / during.Count;
                double bas = before.Count == 0 ? 0 : before.Where(s => s.Other == name).Sum(s => s.OtherPct) / before.Count;
                if (dur - bas > worstPct - worstBase) { worst = name; worstPct = dur; worstBase = bas; }
            }
            if (worst != null && worstPct >= 50 && worstPct - worstBase >= 35)
                Add(d, 80, worst + " s'est mis à travailler pendant la chute",
                    string.Format("Il prenait en moyenne {0:0} % d'un cœur, contre {1:0} % avant.", worstPct, worstBase));

            // Processeur
            if (hasBase && freqCmp && freqD < freqB * 0.85)
                Add(d, 75, "Le processeur a baissé sa fréquence",
                    string.Format("Il est passé de {0:0} % à {1:0} % de sa vitesse normale : c'est souvent la chaleur.", freqB, freqD));
            if (mainD >= 85 && (!hasBase || (gpuCmp && gpuB - gpuD >= 15)))
                Add(d, 65, "Le processeur n'arrivait plus à suivre le jeu",
                    string.Format("Le fil principal du jeu était à {0:0} % et la carte graphique attendait. Une scène chargée (beaucoup de joueurs, de constructions) peut faire ça : baisse la distance d'affichage.", mainD));
            else if (cpuD >= 95 && (!hasBase || cpuD - cpuB >= 15))
                Add(d, 68, "Le processeur était à fond",
                    string.Format("Tout le processeur était occupé à {0:0} %. Ferme ce qui tourne à côté du jeu (navigateur, enregistrement, téléchargements).", cpuD));

            // Carte graphique au maximum : les images ne peuvent pas sortir plus vite
            if (gpuD >= 97 && (!hasBase || !gpuCmp || gpuD - gpuB >= 4) && !d.Findings.Any(f => f.Score >= 85))
                Add(d, 55, "La carte graphique était à fond",
                    string.Format("Elle tournait à {0:0} % : le jeu demande plus qu'elle ne peut donner. Baisse la qualité graphique, la résolution, ou active DLSS / FSR.", gpuD));

            // Mémoire et disque
            if ((ramD >= 0 && ramD < 1500) || (hasBase && pagesD - pagesB >= 500))
                Add(d, 70, "La RAM était presque pleine",
                    ramD >= 0 ? string.Format("Il restait {0:0.0} Go de libre et Windows relisait le disque ({1:0} pages/s).", ramD / 1024, pagesD)
                              : string.Format("Windows relisait beaucoup le disque ({0:0} pages/s), signe d'une mémoire saturée.", pagesD));
            else if (hasBase && diskD - diskB >= 100)
                Add(d, 45, "Le disque a beaucoup travaillé",
                    string.Format("{0:0} Mo/s en moyenne, contre {1:0} Mo/s avant.", diskD, diskB));

            // Carte graphique peu utilisée sans autre explication
            if (hasBase && gpuCmp && d.Findings.Count == 0 && gpuB - gpuD >= 20)
                Add(d, 30, "La carte graphique attendait quelque chose",
                    string.Format("Elle est passée de {0:0} % à {1:0} % sans que ce PC montre de surcharge. Regarde plutôt du côté du jeu ou du serveur.", gpuB, gpuD));

            Network(d, pings ?? new List<PingResult>(), end);
            d.Findings = d.Findings.OrderByDescending(f => f.Score).ToList();
        }

        /// Le marquage arrive quelques secondes après le lag : on regarde le réseau dès 20 s avant.
        static void Network(Drop d, List<PingResult> pings, DateTime end)
        {
            var win = pings.Where(p => p.Time >= d.Start.AddSeconds(-20) && p.Time <= end.AddSeconds(2)).ToList();
            var before = pings.Where(p => p.Time >= d.Start.AddSeconds(-150) && p.Time < d.Start.AddSeconds(-20)).ToList();
            var box = win.Where(p => p.Box).ToList(); var net = win.Where(p => !p.Box).ToList();
            if (net.Count == 0) return;
            var boxB = before.Where(p => p.Box && !p.Lost).ToList(); var netB = before.Where(p => !p.Box && !p.Lost).ToList();

            int boxLost = box.Count(p => p.Lost), netLost = net.Count(p => p.Lost);
            long boxMax = box.Count == 0 ? 0 : box.Max(p => p.Ms), netMax = net.Max(p => p.Ms);
            double netAvgB = netB.Count == 0 ? 0 : netB.Average(p => p.Ms);

            d.Rows.Add(new Row { Label = "Ping box (pire)", Before = boxB.Count == 0 ? "—" : boxB.Max(p => p.Ms) + " ms", During = box.Count == 0 ? "—" : boxMax + " ms" });
            d.Rows.Add(new Row { Label = "Ping Internet (pire)", Before = netB.Count == 0 ? "—" : netB.Max(p => p.Ms) + " ms", During = netMax + " ms" });
            d.Rows.Add(new Row { Label = "Pings perdus", Before = before.Count == 0 ? "—" : before.Count(p => p.Lost).ToString(), During = (boxLost + netLost).ToString() });

            string figures = box.Count > 0 ? string.Format("box jusqu'à {0} ms, Internet jusqu'à {1} ms", boxMax, netMax)
                                           : string.Format("Internet jusqu'à {0} ms ; box non trouvée", netMax);
            if (boxLost > 0 || boxMax >= 100)
                AddNet(d, 92, "La liaison entre ton PC et ta box a lâché",
                    string.Format("{0} ping{1} perdu{1} vers la box ({2}). Le problème est chez toi : câble Ethernet, prise de la box ou carte réseau. Essaie un autre câble et un autre port de la box.", boxLost, boxLost > 1 ? "s" : "", figures));
            else if (netLost > 0 || (netMax >= 150 && netMax >= 3 * Math.Max(netAvgB, 10)))
                AddNet(d, 88, "Ta connexion Internet a coupé",
                    string.Format((box.Count > 0 ? "La box répondait bien, mais {0}" : "{0}") + " ping{1} vers Internet {2} perdu{1} ({3}). Le problème vient de la box ou de ton fournisseur : si ça se répète, redémarre la box, puis appelle ton fournisseur.", netLost, netLost > 1 ? "s" : "", netLost > 1 ? "ont été" : "a été", figures));
            else
                Add(d, 20, d.Findings.Count == 0 ? "Ni ton PC ni ta connexion n'ont bougé" : "Ta connexion était parfaite",
                    "Aucun ping perdu " + (box.Count > 0 ? "vers la box ni vers Internet" : "vers Internet") + " (" + figures + ")."
                    + (d.Findings.Count == 0 ? " Un lag ou un retour en arrière vient alors du serveur du jeu, pas de chez toi : regarde si les autres joueurs l'ont eu en même temps."
                                             : " Le problème vient donc de ton PC (voir au-dessus), pas du réseau."));
        }

        static Row R(string label, List<Sample> before, double b, double d, string format, string unit, bool hasDuring = true)
        {
            return new Row { Label = label, Before = before.Count == 0 ? "—" : b.ToString(format) + unit, During = hasDuring ? d.ToString(format) + unit : "—" };
        }

        static void Add(Drop d, int score, string title, string detail)
        {
            d.Findings.Add(new Finding { Score = score, Title = title, Detail = detail });
        }

        static void AddNet(Drop d, int score, string title, string detail)
        {
            d.Findings.Add(new Finding { Score = score, Title = title, Detail = detail, Net = true });
        }
    }
}
