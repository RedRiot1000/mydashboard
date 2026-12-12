using System;
using System.Collections.Generic;
using System.Linq;
using MyDashboard.SanteApp;

namespace MyDashboard.PcAJourApp
{
    /// État détaillé des disques : reprend le verdict de « Santé des disques » (usure, secteurs abîmés, erreurs du journal).
    public static class DiskCheck
    {
        public static List<Item> Diagnose(List<DiskInfo> disks)
        {
            var res = new List<Item>();
            foreach (var d in disks.Where(x => x.Level > 0).OrderByDescending(x => x.Level))
                res.Add(new Item(Sections.Storage, (d.Level == 2 ? "Disque en danger : " : "Disque à surveiller : ") + d.Name, d.Level == 2 ? St.Tune : St.Check,
                    d.Advice + " Le détail est dans Santé des disques.").Link("Santé des disques", "module:sante"));

            foreach (var d in disks.Where(x => x.Level == 0 && x.Smart != null))
            {
                var bits = new List<string>();
                int life = SanteApp.Health.Life(d), temp = SanteApp.Health.Temp(d), hours = SanteApp.Health.Hours(d);
                if (life >= 0) bits.Add("vie restante " + life + " %");
                if (temp > 0) bits.Add(temp + " °C");
                if (hours > 0) bits.Add(hours >= 48 ? (hours / 24) + " jours allumé" : hours + " h allumé");
                if (temp >= 65)
                    res.Add(new Item(Sections.Storage, "Disque chaud : " + d.Name, St.Check,
                        "Il est à " + temp + " °C. Au-delà de 70 °C un SSD ralentit pour se protéger. Vérifie qu'il a son dissipateur et qu'un ventilateur souffle dans la tour.").Link("Santé des disques", "module:sante"));
                else if (bits.Count > 0)
                    res.Add(new Item(Sections.Storage, "État détaillé : " + d.Name, St.Ok, "Relevé du " + d.SmartWhen.ToString("dd/MM/yyyy") + " : " + string.Join(", ", bits) + ", aucun secteur abîmé.").Link("Santé des disques", "module:sante"));
            }

            var unknown = disks.Where(x => x.Smart == null).Select(x => x.Name).ToList();
            if (unknown.Count > 0)
                res.Add(new Item(Sections.Storage, "État détaillé des disques : pas encore relevé", St.Info,
                    "Windows dit seulement « santé OK ou non », ce qui rate un disque qui commence à fatiguer. Ouvre Santé des disques et lance la vérification détaillée (elle demande l'autorisation administrateur) : usure, secteurs abîmés, température, heures de fonctionnement. Concerne : " + string.Join(", ", unknown.Take(4)) + ".")
                    .Link("Santé des disques", "module:sante"));
            return res;
        }

        public static List<Item> Check() { return Diagnose(SanteApp.Health.Load(false)); }

        // ---------- test sans fenêtre ----------
        public static void Test(Action<bool, string> check)
        {
            var bad = new DiskInfo { Model = "ST2000DX001", Level = 2, Advice = "Copie dès maintenant ce qui compte." }; bad.Letters.Add("D:");
            var warn = new DiskInfo { Model = "WDC WD10", Level = 1, Advice = "Change le câble SATA." };
            var l = Diagnose(new List<DiskInfo> { warn, bad });
            check(l.Count == 3 && l[0].Status == St.Tune && l[0].Title == "Disque en danger : ST2000DX001 (D:)" && l[0].Detail.StartsWith("Copie") && l[0].LinkUrl == "module:sante" && l[1].Status == St.Check, "disque en danger en premier, puis disque à surveiller, avec le conseil");
            check(l[2].Status == St.Info && l[2].Title.Contains("pas encore relevé") && l[2].Detail.Contains("ST2000DX001"), "sans relevé détaillé : invite à le lancer dans Santé des disques");
            var ok = new DiskInfo { Model = "Samsung SSD 990", Media = "SSD", Smart = new SmartRaw { Temp = 41, Hours = 2400, Wear = 3, HasCounters = true }, SmartWhen = new DateTime(2026, 12, 1) };
            var o = Diagnose(new List<DiskInfo> { ok });
            check(o.Count == 1 && o[0].Status == St.Ok && o[0].Detail.Contains("vie restante 97 %") && o[0].Detail.Contains("41 °C") && o[0].Detail.Contains("100 jours"), "disque sain avec relevé : usure, température et temps allumé");
            var hot = new DiskInfo { Model = "SSD chaud", Media = "SSD", Smart = new SmartRaw { Temp = 72, HasCounters = true } };
            check(Diagnose(new List<DiskInfo> { hot })[0].Status == St.Check && Diagnose(new List<DiskInfo> { hot })[0].Title.StartsWith("Disque chaud"), "SSD trop chaud signalé");
        }
    }
}
