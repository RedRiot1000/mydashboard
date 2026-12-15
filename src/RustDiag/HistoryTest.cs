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

                // le lanceur de l'anti-triche suivi à la place du jeu
                foreach (var x in l) { x.Mark = ""; x.Main = 0; x.RustTotal = 0; x.Other = "MON JEU"; x.OtherPct = 400; }
                l[5].Other = "Discord"; l[5].OtherPct = 20;
                string f4 = Path.Combine(dir, "start_protected_game_2026-12-03_20-00-00.csv");
                File.WriteAllText(f4, Header + "\r\n" + string.Join("\r\n", l.Select(Line)) + "\r\n", new UTF8Encoding(true));
                var g4 = LagHistory.Load(f4);
                string gn4; DateTime st4;
                var l4 = LagHistory.ReadSamples(f4, out gn4, out st4);
                check(g4.Game == "MON JEU" && g4.NoMain && l4[0].RustTotal == 400 && l4[0].Other == "" && l4[5].Other == "Discord", "Anti-triche suivi à la place du jeu : le vrai jeu est retrouvé dans l'enregistrement");
                File.Delete(f4);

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

                // repères automatiques
                var st0 = new Dictionary<string, string> { { "windows", "26100.2314" }, { "gpu|NVIDIA GeForce RTX 3070", "32.0.15.6094" }, { "net|Realtek Gaming 2.5GbE", "10.50.511.2021" }, { "jeu|Rust", "build 100" } };
                var st1 = new Dictionary<string, string> { { "windows", "26100.2605" }, { "gpu|NVIDIA GeForce RTX 3070", "32.0.15.6636" }, { "net|Realtek Gaming 2.5GbE", "10.50.511.2021" }, { "jeu|Rust", "build 101" }, { "jeu|cs2", "build 7" } };
                var df = AutoMarks.Diff(st0, st1, new DateTime(2026, 12, 9, 20, 0, 0));
                check(df.Count == 3 && df.All(x => x.Auto), "État du PC comparé : 3 changements (Windows, pilote graphique, jeu), le pilote réseau inchangé et le nouveau jeu ne comptent pas");
                check(df.Any(x => x.Text == "Pilote graphique 560.94 → 566.36 (NVIDIA GeForce RTX 3070)"), "Pilote NVIDIA dit avec son numéro habituel : " + string.Join(" | ", df.Select(x => x.Text)));
                check(df.Single(x => x.Text == "Mise à jour de Rust").Game == "Rust" && df.Count(x => x.Game == null) == 2, "Une mise à jour de jeu ne concerne que ce jeu");
                check(AutoMarks.Diff(null, st1, DateTime.Now).Count == 0 && AutoMarks.Diff(st1, st1, DateTime.Now).Count == 0, "Première fois ou rien de changé : aucun repère");
                string sp2 = Path.Combine(dir, "etat-pc.json"), mp2 = Path.Combine(dir, "reperes-auto.json");
                LagHistory.AddMarker(LagHistory.NewMarker("Posé à la main", new DateTime(2026, 12, 1, 10, 0, 0)), mp2);
                check(AutoMarks.Check("Rust", null, sp2, mp2, st0).Count == 0 && File.Exists(sp2), "Première partie : l'état est retenu, sans repère");
                var posedAuto = AutoMarks.Check("Rust", null, sp2, mp2, st1);
                var all2 = LagHistory.Markers(mp2);
                check(posedAuto.Count == 3 && all2.Count == 4 && all2.Any(x => x.Text == "Posé à la main"), "Partie suivante : 3 repères posés, celui posé à la main est toujours là");
                check(AutoMarks.Check("Rust", null, sp2, mp2, st1).Count == 0 && LagHistory.Markers(mp2).Count == 4, "Même état à la partie d'après : rien de nouveau");
                LagHistory.RemoveMarker(all2.First(x => x.Text == "Mise à jour de Rust"), mp2);
                check(LagHistory.Markers(mp2).Count == 3, "Un repère retiré : les autres restent");
                // jugement : 2 parties avant, 3 après, nettement plus de lags
                Func<int, int, GameSession> gs = (day, lags) =>
                {
                    var g0 = new GameSession { Game = "Rust", Start = new DateTime(2026, 12, day, 21, 0, 0), Main = 60, RamFreeMin = 9000 };
                    g0.End = g0.Start.AddMinutes(60);
                    for (int k = 0; k < lags; k++) g0.Verdicts.Add("pc");
                    return g0;
                };
                string mp3 = Path.Combine(dir, "reperes-juges.json");
                var jm = LagHistory.NewMarker("Pilote graphique", new DateTime(2026, 12, 5, 12, 0, 0)); jm.Auto = true;
                LagHistory.AddMarker(jm, mp3);
                var hist2 = new List<GameSession> { gs(3, 0), gs(4, 0), gs(6, 4), gs(7, 5) };
                check(AutoMarks.Judge(hist2, mp3).Count == 0 && !LagHistory.Markers(mp3)[0].Judged, "Deux parties après le repère : pas encore de jugement");
                hist2.Add(gs(8, 3));
                var judged = AutoMarks.Judge(hist2, mp3);
                check(judged.Count == 1 && judged[0].Value.StartsWith("Rust, 3 parties depuis : C'est moins bien après") && LagHistory.Markers(mp3)[0].Judged, "Trois parties après, nettement plus de lags : une alerte (" + (judged.Count > 0 ? judged[0].Value : "") + ")");
                check(AutoMarks.Judge(hist2, mp3).Count == 0, "L'alerte n'est donnée qu'une fois par repère");
                var real0 = AutoMarks.Read("test", null);
                check(real0.ContainsKey("windows"), "État réel de ce PC lu (lecture seule) : " + string.Join(" ; ", real0.Select(x => x.Key + " = " + x.Value)));

                // fiche d'une partie
                var fg = gs(6, 0); fg.HasGpu = true; fg.GpuTempMax = 81;
                var nets0 = new List<TraficApp.GameNetLog> {
                    new TraficApp.GameNetLog { Game = "Rust", Start = fg.Start.AddMinutes(-200), End = fg.Start.AddMinutes(-100) },
                    new TraficApp.GameNetLog { Game = "Rust", Start = fg.Start.AddMinutes(2), End = fg.End.AddMinutes(1) },
                    new TraficApp.GameNetLog { Game = "cs2", Start = fg.End.AddMinutes(-5), End = fg.End.AddMinutes(60) } };
                nets0[1].Others.Add(new TraficApp.NetProc { Name = "steam", Desc = "Steam", TotDown = 343L << 20, Down = 2 * 1048576 });
                nets0[1].Others.Add(new TraficApp.NetProc { Name = "Discord", TotDown = 9L << 20, TotUp = 8L << 20 });
                check(Sheets.MatchNet(nets0, fg.Start, fg.End) == nets0[1] && Sheets.MatchNet(nets0, fg.Start.AddDays(3), fg.End.AddDays(3)) == null, "Fiche : le bon journal de Trafic est retrouvé par l'heure (pas la partie d'avant, ni celle qui déborde à peine)");
                var auto0 = new LagMarker { When = fg.Start.AddSeconds(-5), Text = "Mise à jour de Rust", Auto = true, Game = "Rust" };
                var other0 = new LagMarker { When = fg.Start.AddSeconds(-5), Text = "Mise à jour de cs2", Auto = true, Game = "cs2" };
                var hand0 = new LagMarker { When = fg.Start.AddSeconds(-30), Text = "Posé à la main" };
                var temps0 = new List<KeyValuePair<DateTime, double>> { new KeyValuePair<DateTime, double>(fg.Start.AddMinutes(5), 70), new KeyValuePair<DateTime, double>(fg.Start.AddMinutes(9), 78.4) };
                var sheet = Sheets.Build(fg, new List<LagMarker> { auto0, other0, hand0 }, nets0, temps0);
                var bilan = Sheets.Summary(sheet);
                check(sheet.Changes.Count == 1 && sheet.Net == nets0[1] && bilan == "1 h 00 de Rust : aucun lag signalé. Steam a téléchargé 343 Mo pendant la partie (jusqu'à 2,0 Mo/s). Carte graphique jusqu'à 81 °C, processeur jusqu'à 78 °C. Nouveau depuis la partie d'avant : Mise à jour de Rust.", "Fiche : bilan complet (" + bilan + ")");
                check(Sheets.NetLines(sheet).Count == 2 && Sheets.NetLines(sheet)[0].StartsWith("Steam"), "Fiche : les autres programmes, du plus gros au plus petit");
                var bare = Sheets.Build(gs(6, 2), new List<LagMarker>(), new List<TraficApp.GameNetLog>(), new List<KeyValuePair<DateTime, double>>());
                check(Sheets.Summary(bare) == "1 h 00 de Rust : 2 lags signalés : 2 PC." && bare.Net == null && bare.CpuTempMax < 0, "Fiche sans trafic ni températures : seulement ce qui est connu (" + Sheets.Summary(bare) + ")");
                var same = new GameSheet { S = fg };
                foreach (var ti in new[] { "A", "A", "B" }) { var dr = new Drop { Start = fg.Start, End = fg.Start.AddMinutes(1) }; dr.Findings.Add(new Finding { Score = 80, Title = ti, Detail = "d" }); same.Drops.Add(dr); }
                check(Sheets.MainCause(same) == "2 lags sur 3 ont la même cause : A. d" && Sheets.LagLines(same).Count == 3 && Sheets.MainCause(bare) == null, "Fiche : la cause qui revient le plus est mise en avant");

                // vue d'ensemble par jeu
                var nowO = new DateTime(2026, 12, 10, 12, 0, 0);   // un jeudi
                Func<int, int, double, int, GameSession> og = (daysAgo, hour, minutes, lags) =>
                {
                    var g1 = new GameSession { Game = "Rust", Start = nowO.Date.AddDays(-daysAgo).AddHours(hour), Main = 60, RamFreeMin = 9000 };
                    g1.End = g1.Start.AddMinutes(minutes);
                    for (int k = 0; k < lags; k++) { g1.Verdicts.Add(k % 3 == 0 ? "pc" : "net"); g1.LagTimes.Add(g1.Start.AddMinutes(10 + k)); g1.Causes.Add(k % 3 == 0 ? "Processeur" : "Connexion"); }
                    return g1;
                };
                var oAll = new List<GameSession> { og(1, 21, 120, 0), og(3, 21, 120, 1), og(20, 21, 120, 6), og(27, 14, 120, 1), og(34, 21, 120, 6), og(5, 21, 60, 9) };
                oAll[5].Game = "cs2";
                var ov = Overviews.Build("Rust", oAll, nowO);
                check(ov.Sessions == 5 && Math.Abs(ov.Hours - 10) < 0.01 && ov.Lags == 14 && ov.Pc + ov.Net == 14 && ov.Other == 0, "Vue d'ensemble : 5 parties de Rust, 10 h, 14 lags (l'autre jeu n'est pas compté)");
                check(Overviews.Headline(ov) == "10 h 00 sur 5 parties depuis le 6 nov. : 1,4 lag signalé par heure.", "Vue d'ensemble : " + Overviews.Headline(ov));
                check(ov.Weeks.Count == 8 && ov.Weeks[7].Lags == 1 && Math.Abs(ov.Weeks[7].Hours - 4) < 0.01 && ov.Weeks.Sum(w => w.Lags) == 14, "Vue d'ensemble : lags et heures rangés par semaine (cette semaine : " + ov.Weeks[7].Lags + " lag en " + ov.Weeks[7].Hours.ToString("0.0") + " h)");
                int otv;
                var otr = Overviews.Trend(ov, out otv);
                check(otv == 1 && otr == "Ces deux dernières semaines : 0,3 lag par heure, contre 2,2 les six d'avant : ça s'améliore.", "Vue d'ensemble : " + otr);
                check(Overviews.WorstMoment(ov) == null && ov.Moments[3].Lags == 13 && ov.Moments[2].Lags == 1, "Vue d'ensemble : lags rangés par moment de la journée, pas de « pire moment » sans écart net");
                var ev = new List<GameSession> { og(1, 21, 180, 9), og(2, 9, 180, 0), og(3, 10, 180, 0) };
                check(Overviews.WorstMoment(Overviews.Build("Rust", ev, nowO)) == "Ça lag surtout en soirée (18 h – minuit) : 3,0 par heure, contre 1,0 en moyenne.", "Vue d'ensemble : " + Overviews.WorstMoment(Overviews.Build("Rust", ev, nowO)));
                check(ov.Causes.Count == 2 && ov.Causes[0].Key == "Connexion" && ov.Causes[0].Value == 8 && Overviews.Origin(ov) == "D'où ça vient (14 lags) : 57 % connexion, 43 % PC.", "Vue d'ensemble : causes qui reviennent et parts (" + Overviews.Origin(ov) + ")");
                var night = Overviews.Build("Rust", new List<GameSession> { og(1, 23, 120, 0) }, nowO);
                check(Math.Abs(night.Moments[3].Hours - 1) < 0.01 && Math.Abs(night.Moments[0].Hours - 1) < 0.01 && Overviews.Trend(night, out otv) == null, "Vue d'ensemble : une partie qui passe minuit est partagée entre soirée et nuit ; pas de tendance sans assez d'heures");

                // charge de la connexion pendant un lag, serveur de la partie (relevés de Trafic › En partie)
                var lg = gs(6, 0);
                var gline = new TraficApp.GSession { Game = "Rust", Server = "51.38.112.47", Start = lg.Start.AddSeconds(5), End = lg.End };
                for (int k = 0; k < 3600; k++) { bool dl = k >= 1200 && k < 1260; gline.Load.Add(dl ? 2800 : 120); gline.Srv.Add(dl ? 150 : 30); }
                gline.Spikes.Add(new TraficApp.GSpike { At = 1210, Seconds = 20, Procs = new List<string> { "Steam 2,7 Mo/s" } });
                var older = new TraficApp.GSession { Game = "Rust", Server = "1.2.3.4", Start = lg.Start.AddHours(-5), End = lg.Start.AddHours(-4) };
                var lsheet = Sheets.Build(lg, new List<LagMarker>(), new List<TraficApp.GameNetLog>(), new List<KeyValuePair<DateTime, double>>(), new List<TraficApp.GSession> { older, gline });
                var busyDrop = new Drop { Start = lg.Start.AddSeconds(1225), End = lg.Start.AddSeconds(1245) }; busyDrop.Findings.Add(new Finding { Score = 80, Net = true, Title = "Ping en hausse", Detail = "d" });
                var calmDrop = new Drop { Start = lg.Start.AddSeconds(2400), End = lg.Start.AddSeconds(2420) }; calmDrop.Findings.Add(new Finding { Score = 80, Title = "Processeur", Detail = "d" });
                lsheet.Drops.Add(busyDrop); lsheet.Drops.Add(calmDrop);
                int pk0, us0; List<string> pr0;
                bool busy0 = Sheets.Loaded(lsheet.Line, busyDrop, out pk0, out us0, out pr0);
                check(lsheet.Line == gline && busy0 && pk0 == 2800 && us0 == 120 && pr0.Count == 1 && !Sheets.Loaded(lsheet.Line, calmDrop, out pk0, out us0, out pr0),
                    "Fiche : la connexion était chargée pendant le premier lag (2800 ko/s contre 120 d'habitude), pas pendant le second");
                var ll = Sheets.LagLines(lsheet);
                check(ll[0].EndsWith("connexion chargée à ce moment : 2,7 Mo/s (d'habitude 120 ko/s), par Steam 2,7 Mo/s") && !ll[1].Contains("chargée") && Sheets.Summary(lsheet).Contains("1 lag est tombé pendant que la connexion était chargée."),
                    "Fiche : le lag dit ce qui chargeait la connexion (" + ll[0] + ")");
                check(Sheets.ServerLine(lsheet) == "Serveur : 51.38.112.47  —  ping moyen 32 ms, pire 150 ms" && Sheets.ServerLine(bare) == null, "Fiche : serveur de la partie et son ping (" + Sheets.ServerLine(lsheet) + ")");
                var srvHist = new List<GameSession> { og(1, 21, 180, 9), og(2, 9, 180, 1), og(3, 10, 180, 0) };
                Sheets.AttachServers(srvHist, new List<TraficApp.GSession> {
                    new TraficApp.GSession { Server = "51.38.112.47", Start = srvHist[0].Start, End = srvHist[0].End },
                    new TraficApp.GSession { Server = "92.222.14.9", Start = srvHist[1].Start, End = srvHist[1].End },
                    new TraficApp.GSession { Server = "92.222.14.9", Start = srvHist[2].Start.AddMinutes(3), End = srvHist[2].End } });
                var sov = Overviews.Build("Rust", srvHist, nowO);
                check(srvHist[0].Server == "51.38.112.47" && sov.Servers.Count == 2 && sov.Servers[0].Label == "92.222.14.9" && sov.Servers[0].Sessions == 2
                    && Overviews.ServerLines(sov)[0] == "92.222.14.9  —  2 parties, 6 h 00, 0,2 lag par heure",
                    "Vue d'ensemble : les parties sont rangées par serveur (" + Overviews.ServerLines(sov)[0] + ")");
                check(Overviews.WorstServer(sov) == "Ça lag surtout sur le serveur 51.38.112.47 : 3,0 par heure, contre 0,2 ailleurs." && Overviews.WorstServer(ov) == null,
                    "Vue d'ensemble : " + Overviews.WorstServer(sov));

                // relance pour une mise à jour : le suivi d'une partie ne la bloque pas et reprend après
                var lagMod = new RustDiagModule(); Module otherMod = new SanteApp.SanteModule();
                var busyMods = new List<Module> { lagMod, otherMod };
                check(Shell.RestartBlockers(new List<Module> { lagMod }).Count == 0 && Shell.RestartArgs(new List<Module> { lagMod }) == "--after-update --reprendre rustdiag",
                    "Relance : une partie suivie ne bloque pas la mise à jour, et le suivi est repris après (" + Shell.RestartArgs(new List<Module> { lagMod }) + ")");
                check(Shell.RestartBlockers(busyMods).Count == 1 && Shell.RestartBlockers(busyMods)[0] == otherMod && Shell.RestartArgs(new List<Module> { otherMod }) == "--after-update",
                    "Relance : un vrai travail en cours (test de disque…) demande toujours l'accord avant d'être arrêté");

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
