using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace MyDashboard.RustDiagApp
{
    /// <summary>--lag-historique-test rapport dossier : historique des parties et comparaison avant / après (fichiers de test dans « dossier » ; les vrais enregistrements sont seulement lus).</summary>
    public static class HistoryTest
    {
        const string Header = "Heure;Marque;GPU_pct;GPU_MHz;VRAM_MHz;GPU_C;VRAM_Mo;VRAM_debord_Mo;Pstate;GPU_raisons;Fil_principal_pct;Jeu_total_pct;CPU_freq_pct;Jeu_Go;RAM_dispo_Mo;Pages_lues_s;Disque_Mo_s;Autre_process;Autre_pct;Box_ms_max;Box_pertes;Internet_ms_max;Internet_pertes;CPU_total_pct";

        static string Line(Sample s)
        {
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            var v = new object[] { s.Time.ToString("HH:mm:ss"), s.Mark, s.Gpu, s.GpuMhz, s.MemMhz, s.GpuC, s.VramMo, s.SharedMo, s.Pstate,
                "0x" + s.Reasons.ToString("X"), s.Main, s.RustTotal, s.CpuFreq, s.RustGo, s.RamFreeMo, s.PagesIn, s.DiskMo, s.Other, s.OtherPct, s.BoxMs, s.BoxLost, s.NetMs, s.NetLost, s.CpuTotal };
            return string.Join(";", v.Select(x => x is double ? ((double)x).ToString(fr) : Convert.ToString(x, fr)));
        }

        public static void Run(string outFile, string dir)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Directory.CreateDirectory(dir);

                // une partie inventée qui passe minuit, avec un lag « PC » signalé deux fois de suite (= un seul lag)
                var l = RustDiagModule.Fake(200, 40, 150, s => { s.Main = 97; s.Gpu = 55; });
                var start = new DateTime(2026, 12, 1, 23, 55, 0);
                for (int i = 0; i < l.Count; i++) { l[i].Time = start.AddSeconds(2 * i); l[i].HasNet = true; l[i].NetMs = 20; l[i].BoxMs = 1; l[i].GpuC = 66.5; }
                l[230].Mark = "lag"; l[236].Mark = "lag";
                string f1 = Path.Combine(dir, "Rust_2026-12-01_23-55-00.csv");
                File.WriteAllText(f1, Header + "\r\n" + string.Join("\r\n", l.Select(Line)) + "\r\n", new UTF8Encoding(true));
                var g = LagHistory.Load(f1);
                check(g.Game == "Rust" && g.Start == start && g.End == start.AddSeconds(2 * (l.Count - 1)) && g.End.Day == 2 && Math.Abs(g.Minutes - (l.Count - 1) * 2 / 60.0) < 0.01,
                    "Partie relue : jeu, début, fin après minuit, durée " + LagHistory.Duration(g.Minutes));
                check(g.Lags == 1 && g.Verdicts[0] == "pc", "Deux appuis rapprochés = un seul lag, réanalysé : « " + LagHistory.LagText(g) + " »");
                check(Math.Abs(g.GpuTempMax - 66.5) < 1e-9 && g.MainFull > 5 && g.MainFull < 15 && g.HasCpuTotal && g.HasNet && Math.Abs(g.NetMs - 20) < 1e-9, "Moyennes et extrêmes (virgules françaises lues)");

                // marques de l'ancienne version : « debut » puis « fin »
                foreach (var x in l) x.Mark = "";
                l[100].Mark = "debut"; l[103].Mark = "fin"; l[300].Mark = "debut"; l[301].Mark = "fin";
                string f3 = Path.Combine(dir, "vieux.csv");
                File.WriteAllText(f3, Header + "\r\n" + string.Join("\r\n", l.Select(Line)) + "\r\n", new UTF8Encoding(true));
                string gn; DateTime st;
                var g3 = LagHistory.Summarize(f3, "x", start, LagHistory.ReadSamples(f3, out gn, out st), true);
                check(g3.Lags == 2, "Ancienne façon de signaler (début puis fin) : 2 lags");
                File.Delete(f3);

                // ancien format (sans la colonne du processeur total)
                string f2 = Path.Combine(dir, "rust_2026-11-10_21-14-50.csv");
                File.WriteAllText(f2, "﻿Heure;Marque;GPU_pct;GPU_MHz;VRAM_MHz;GPU_C;VRAM_Mo;VRAM_debord_Mo;Pstate;GPU_raisons;Fil_principal_pct;Rust_total_pct;CPU_freq_pct;Rust_Go;RAM_dispo_Mo;Pages_lues_s;Disque_Mo_s;Autre_process;Autre_pct;Box_ms_max;Box_pertes;Internet_ms_max;Internet_pertes\r\n"
                    + "21:14:53;;8;675;810;46,58;7052;145;P5;0x1;4;14;96;12;7394;0;0;Discord;22;0;0;12;0\r\n21:14:55;;9;675;810;47;7052;145;P5;0x1;6;14;96;12;7300;0;0;Discord;22;0;0;14;0\r\n");
                var g2 = LagHistory.Load(f2);
                check(g2.Count == 2 && !g2.HasCpuTotal && Math.Abs(g2.GpuTempMax - 47) < 1e-9 && Math.Abs(g2.NetMs - 13) < 1e-9 && g2.Minutes < 1, "Ancien format relu (sans processeur total)");

                // liste : les parties trop courtes sont ignorées
                int shortOnes;
                var all = LagHistory.All(out shortOnes, dir);
                check(all.Count == 1 && shortOnes == 1 && all[0].Game == "Rust", "Historique : parties de moins de 3 minutes ignorées");

                // comparaison avant / après
                Func<double, double, int, double, GameSession> S = (mn, pg, lags, minutes) =>
                {
                    var x = new GameSession { Game = "Rust", Start = DateTime.Now, HasNet = true, HasGpu = true, HasCpuTotal = true, Main = mn, MainFull = mn / 10, NetMs = pg, RamFreeMin = 8000, GpuTempMax = 70, Gpu = 90 };
                    x.End = x.Start.AddMinutes(minutes);
                    for (int i = 0; i < lags; i++) x.Verdicts.Add("net");
                    return x;
                };
                var rows = LagHistory.Compare(new List<GameSession> { S(60, 40, 4, 60), S(62, 35, 2, 60) }, new List<GameSession> { S(61, 12, 0, 90) });
                var lagRow = rows.First(r => r.Label.StartsWith("Lags"));
                var ping = rows.First(r => r.Label.StartsWith("Ping Internet"));
                var main = rows.First(r => r.Label.StartsWith("Fil principal du jeu (moyenne)"));
                check(lagRow.B == 3 && lagRow.A == 0 && lagRow.Verdict == 1 && ping.Verdict == 1 && Math.Abs(ping.B - 37.5) < 1e-9 && main.Verdict == 0, "Comparaison : moyennes pondérées par la durée, mieux / pareil");
                check(LagHistory.Summary(rows).StartsWith("C'est mieux après"), "Comparaison : phrase de bilan « " + LagHistory.Summary(rows) + " »");
                var worse = LagHistory.Compare(new List<GameSession> { S(60, 12, 0, 60) }, new List<GameSession> { S(60, 60, 3, 60) });
                check(LagHistory.Summary(worse).StartsWith("C'est moins bien après") && rows.All(r => r.Label.Length > 0), "Comparaison : moins bien après");

                // repères
                string mp = Path.Combine(dir, "reperes.json");
                var marks = new List<LagMarker> { new LagMarker { When = new DateTime(2026, 12, 8, 19, 0, 0), Text = "Nouveau pilote « NVIDIA » é" } };
                LagHistory.SaveMarkers(marks, mp);
                var back = LagHistory.Markers(mp);
                check(back.Count == 1 && back[0].Text == marks[0].Text && back[0].When == marks[0].When, "Repères enregistrés et relus (heure locale gardée)");
                var posed = LagHistory.NewMarker("Câble", new DateTime(2026, 12, 9, 21, 4, 5).AddTicks(1234567));
                LagHistory.SaveMarkers(new List<LagMarker> { posed }, mp);
                check(LagHistory.Markers(mp)[0].When.Ticks == posed.When.Ticks && posed.When == new DateTime(2026, 12, 9, 21, 4, 5), "Repère posé : même heure exacte après relecture (le repère choisi pour comparer reste choisi)");
                check(LagHistory.Markers(Path.Combine(dir, "absent.json")).Count == 0, "Pas de fichier de repères : liste vide");

                // vrais enregistrements : seulement lus
                if (Directory.Exists(Recorder.Folder))
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    int sh;
                    var real = LagHistory.All(out sh);
                    int files = Directory.GetFiles(Recorder.Folder, "*.csv").Length;
                    var longest = real.OrderByDescending(x => x.Minutes).FirstOrDefault();
                    check(real.Count + sh <= files && real.Count > 0, "Tes enregistrements relus : " + real.Count + " parties gardées, " + sh + " trop courtes, sur " + files + " fichiers (" + sw.ElapsedMilliseconds + " ms)"
                        + (longest != null ? " — la plus longue : " + longest.Game + " " + LagHistory.Duration(longest.Minutes) + ", " + LagHistory.LagText(longest) : ""));
                }
            }
            catch (Exception ex) { ko++; sb.AppendLine("ÉCHEC exception : " + ex); }
            sb.Insert(0, "Historique des parties : " + ok + "/" + (ok + ko) + " réussis\r\n\r\n");
            File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(true));
        }
    }
}
