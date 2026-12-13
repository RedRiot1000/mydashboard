using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MyDashboard.PcAJourApp
{
    /// Test sans fenêtre des diagnostics de PC à Jour : MyDashboard.exe --pc-diag-test rapport.txt
    /// Les cas sont fabriqués ; à la fin, une lecture seule du vrai PC est ajoutée pour contrôle (lignes « réel »).
    public static class DiagTest
    {
        public static void Run(string report)
        {
            var lines = new List<string>(); int ok = 0, ko = 0;
            Action<bool, string> check = (c, n) => { if (c) ok++; else ko++; lines.Add((c ? "OK    " : "ÉCHEC ") + n); };
            Action<string, Action<Action<bool, string>>> part = (name, run) =>
            {
                lines.Add("-- " + name);
                try { run(check); } catch (Exception e) { ko++; lines.Add("ÉCHEC " + name + " : exception " + e.Message); }
            };
            part("Son", Sound.Test);
            part("Périphériques", Devices.Test);
            part("Micro", Mic.Test);
            part("Bluetooth", Bluetooth.Test);
            part("Écrans", ScreenCheck.Test);
            part("Chauffe", Heat.Test);
            part("Disques", DiskCheck.Test);
            part("Témoin de blocage", Witness.Test);
            part("Ligne de l'accueil", ck =>
            {
                var plan = new List<Item> { new Item(Sections.Health, "Blocages, étape 2 sur 6 : empêcher Windows de mettre les disques en veille", St.Tune, ""), new Item(Sections.Drivers, "Pilote", St.Update, "") };
                ck(PcAJourPage.HomeLine(plan).Text == "PC qui se fige : étape 2 sur 6 à faire" && PcAJourPage.HomeLine(plan).Kind == HomeStatus.Tone.Warn, "plan de blocage en cours : c'est lui que l'accueil annonce");
                var done = new List<Item> { new Item(Sections.Health, "Blocages, étape 1 sur 5 : fait", St.Ok, ""), new Item(Sections.Drivers, "Pilote", St.Update, ""), new Item(Sections.Perf, "Réglage", St.Tune, "") };
                ck(PcAJourPage.HomeLine(done).Text == "2 points à traiter", "étapes déjà faites : le décompte habituel");
                ck(PcAJourPage.HomeLine(new List<Item> { new Item(Sections.Health, "Tout va bien", St.Ok, "") }).Kind == HomeStatus.Tone.Good, "rien à faire : PC à jour");
            });

            lines.Add(ok + "/" + (ok + ko));

            Action<string, Func<List<Item>>> real = (name, read) =>
            {
                try { foreach (var it in read()) lines.Add("réel  " + name + " [" + it.StatusName + "] " + it.Title + " : " + it.Detail); }
                catch (Exception e) { lines.Add("réel  " + name + " : lecture impossible, " + e.Message); }
            };
            real("son", Sound.Check);
            real("périphériques", () => Devices.Check(null, false));
            real("micro", Mic.Check);
            real("bluetooth", Bluetooth.Check);
            try { foreach (var sc in ScreenCheck.ReadScreens()) lines.Add("réel  écran " + sc.Number + " : " + sc.W + "x" + sc.H + ", max " + sc.BestW + "x" + sc.BestH + ", HDR possible " + sc.HdrCapable + ", HDR allumé " + sc.HdrOn); } catch (Exception e) { lines.Add("réel  écrans : " + e.Message); }
            real("écrans", ScreenCheck.Check);
            real("chauffe", () => Heat.Diagnose(Heat.Read(false)));
            real("disques", DiskCheck.Check);
            try { lines.Add("réel  témoin (un relevé, rien n'est écrit) : " + Witness.Line(Witness.Probe())); } catch (Exception e) { lines.Add("réel  témoin : " + e.Message); }
            File.WriteAllLines(report, lines);
        }
    }
}
