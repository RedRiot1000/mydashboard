using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace MyDashboard.TraficApp
{
    /// <summary>--qualite-test &lt;rapport&gt; : verdicts sur mesures fabriquées, détection des coupures, puis 15 s de vraies mesures (rien n'est enregistré).</summary>
    public static class QualityTest
    {
        public static void Run(string outFile)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            Quality.NoSave = true;
            try
            {
                var now = DateTime.Now;
                Func<Func<int, int>, Func<int, int>, List<QSample>> make = (box, net) =>
                {
                    var l = new List<QSample>();
                    for (int k = 0; k < 300; k++) l.Add(new QSample { T = now.AddSeconds(k), Box = box(k), Net = net(k) });
                    return l;
                };
                var wifi = new QAdapter { Kind = "Wi-Fi" }; var eth = new QAdapter { Kind = "Câble", DriverDate = new DateTime(2021, 3, 1) };
                var clean = Quality.Judge(Quality.Summarize(make(k => 1, k => 15 + k % 3)), eth, 0);
                check(clean.Level == 0 && clean.Title == "Connexion propre", "Mesures propres → « " + clean.Title + " »");
                var local = Quality.Judge(Quality.Summarize(make(k => k % 20 == 0 ? -1 : 4, k => k % 20 == 0 ? -1 : 18)), wifi, 0);
                check(local.Level == 2 && local.Title.Contains("chez toi") && local.Text.Contains("Wi-Fi"), "Box qui perd 5 % en Wi-Fi → souci chez toi, conseil câble");
                var drv = Quality.Judge(Quality.Summarize(make(k => k % 25 == 0 ? -1 : 1, k => k % 25 == 0 ? -1 : 15)), eth, 0);
                check(drv.Level == 2 && drv.Text.Contains("2021"), "En câble avec vieux pilote → le pilote est cité (« " + drv.Text.Substring(drv.Text.IndexOf("Tu es")) + " »)");
                var line = Quality.Judge(Quality.Summarize(make(k => 1, k => k % 30 == 0 ? -1 : 16)), eth, 0);
                check(line.Level == 2 && line.Title.Contains("ligne"), "Box OK, Internet perd 3 % → la ligne");
                var jit = Quality.Judge(Quality.Summarize(make(k => 1, k => k % 2 == 0 ? 15 : 50)), eth, 0);
                check(jit.Level == 1 && jit.Title == "Connexion irrégulière", "Temps de réponse qui saute → irrégulière (écart " + Quality.Ms(jit.Jitter) + ")");
                var none = Quality.Judge(Quality.Summarize(make(k => -1, k => -1)), eth, 0);
                check(none.Level == 2 && none.Title == "Pas de connexion", "Rien ne répond → pas de connexion");

                // coupures
                Quality.ResetForTest();
                int fired = 0; Action h = () => fired++;
                Quality.OutageStarted += h;
                var seq = new[] { 15, 15, -1, -1, 15, -1, -1, -1, -1, -1, 15, 15 };
                var boxSeq = new[] { 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1 };
                for (int k = 0; k < seq.Length; k++) Quality.Add(new QSample { T = now.AddSeconds(k), Box = boxSeq[k], Net = seq[k] });
                var outs = Quality.Outages;
                check(outs.Count == 1 && outs[0].Seconds == 5 && !outs[0].Local && fired == 1, "2 s perdues = pas une coupure ; 5 s perdues = 1 coupure de 5 s, côté ligne (" + outs.Count + ", " + (outs.Count > 0 ? outs[0].Seconds + " s" : "") + ")");
                Quality.ResetForTest();
                for (int k = 0; k < 6; k++) Quality.Add(new QSample { T = now.AddSeconds(k), Box = -1, Net = -1 });
                Quality.Add(new QSample { T = now.AddSeconds(6), Box = 1, Net = 14 });
                outs = Quality.Outages;
                check(outs.Count == 1 && outs[0].Local, "Box muette pendant la coupure → coupure « chez toi »");
                Quality.OutageStarted -= h;
                var mins = new List<QMinute> { new QMinute { BoxN = 60, NetN = 60, NetLost = 6, BoxAvg = 1, NetAvg = 15, Jitter = 2 }, new QMinute { BoxN = 60, NetN = 60, BoxAvg = 3, NetAvg = 17, Jitter = 4 } };
                var mv = Quality.Summarize(mins);
                check(Math.Abs(mv.NetLoss - 5) < 0.01 && Math.Abs(mv.BoxAvg - 2) < 0.01 && Math.Abs(mv.Jitter - 3) < 0.01, "Résumé de minutes pondéré (pertes 5 %, box 2 ms, écart 3 ms)");

                // vraies mesures
                Quality.ResetForTest();
                var a = Quality.ReadAdapter(true);
                check(a != null && a.Gateway.Length > 0, "Carte réseau : " + (a == null ? "aucune" : a.Name + " (" + a.Kind + ", " + (a.Speed / 1000000) + " Mbit/s, box " + a.Gateway + ", pilote " + a.Driver + " du " + a.DriverDate.ToString("dd/MM/yyyy") + ")"));
                Quality.Start(TimeSpan.FromSeconds(15));
                Thread.Sleep(16500);
                List<QSample> r; lock (Quality.Recent) r = Quality.Recent.ToList();
                var rv = Quality.Judge(Quality.Summarize(r), Quality.Adapter, 0);
                check(r.Count >= 13 && r.Count <= 17, r.Count + " mesures en 15 s");
                check(rv.BoxAvg >= 0 && rv.NetAvg >= 0, "Box " + Quality.Ms(rv.BoxAvg) + " (pertes " + Quality.Pct(rv.BoxLoss) + "), Internet " + Quality.Ms(rv.NetAvg) + " (pertes " + Quality.Pct(rv.NetLoss) + "), écart " + Quality.Ms(rv.Jitter));
                sb.AppendLine("(info) verdict réel (court) : " + rv.Title + " — " + rv.Text);
                check(!Quality.Running, "Le test de 15 s s'arrête tout seul");
            }
            catch (Exception ex) { ko++; sb.AppendLine("EXCEPTION " + ex); }
            File.WriteAllText(outFile, ok + " OK, " + ko + " échec(s)\r\n\r\n" + sb, new UTF8Encoding(false));
        }
    }
}
