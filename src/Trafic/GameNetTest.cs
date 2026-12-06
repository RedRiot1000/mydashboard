using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace MyDashboard.TraficApp
{
    /// <summary>--gamenet-test &lt;rapport&gt; : pics et rapports sur des parties inventées, verdicts du trajet, puis un vrai trajet vers 1.1.1.1 (rien n'est enregistré).</summary>
    public static class GameNetTest
    {
        public static void Run(string outFile)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            GameNet.NoSave = true;
            try
            {
                // ---- adresses
                check(GameNet.CleanAddress("51.89.12.34:28015") == "51.89.12.34", "Port retiré de l'adresse");
                check(GameNet.CleanAddress("client.connect 51.89.12.34:28015") == "51.89.12.34", "Commande Rust collée telle quelle");
                check(GameNet.CleanAddress(" play.exemple.fr ") == "play.exemple.fr", "Nom d'hôte gardé");
                check(Route.IsPrivate("192.168.1.1") && Route.IsPrivate("100.70.1.1") && !Route.IsPrivate("51.89.12.34"), "Adresses privées reconnues");

                Func<int, Func<int, int[]>, Func<int, List<string>>, GSession> make = (secs, f, procs) =>
                {
                    var s = new GSession { Game = "Test", Start = DateTime.Now.AddSeconds(-secs), Server = "51.89.12.34", Target = "51.89.12.34" };
                    for (int k = 0; k < secs; k++) { var v = f(k); GameNet.Add(s, v[0], v[1], v[2], v[3], procs(k)); }
                    return s;
                };
                Func<int, List<string>> none = k => new List<string>();

                // ---- partie propre
                var clean = make(600, k => new[] { 1, 15 + k % 3, 30 + k % 4, 50 }, none);
                var rc = GameNet.Judge(clean);
                check(clean.Spikes.Count == 0 && rc.Level == 0, "Partie propre → « " + rc.Title + " », " + clean.Spikes.Count + " pic");

                // ---- serveur qui perd, ligne propre
                var srv = make(600, k => new[] { 1, 15, k % 25 == 0 ? -1 : 30, 50 }, none);
                var rs = GameNet.Judge(srv);
                check(rs.Level >= 1 && rs.Title.Contains("serveur") && srv.Spikes.All(x => x.Where == "serveur"), "Serveur qui perd 4 % → « " + rs.Title + " » (pics côté serveur : " + srv.Spikes.Count + ")");

                // ---- box qui perd → chez toi
                var box = make(600, k => new[] { k % 15 == 0 ? -1 : 3, k % 15 == 0 ? -1 : 18, k % 15 == 0 ? -1 : 33, 50 }, none);
                var rb = GameNet.Judge(box);
                check(rb.Level == 2 && box.Spikes.Count > 0 && box.Spikes.All(x => x.Where == "box"), "Box qui perd → « " + rb.Title + " », pics notés « box »");

                // ---- lags pendant un téléchargement
                Func<int, bool> dl = k => k % 300 > 200 && k % 300 < 215;
                var load = make(900, k => dl(k) ? new[] { 2, 120, 140, 6000 } : new[] { 1, 15, 30, 50 }, k => dl(k) ? new List<string> { "Steam 5,8 Mo/s" } : new List<string>());
                var rl = GameNet.Judge(load);
                check(load.Spikes.Count == 3 && load.Spikes.All(x => x.Seconds >= 10), "Pics fusionnés : " + load.Spikes.Count + " pics de " + string.Join("/", load.Spikes.Select(x => x.Seconds)) + " s");
                check(rl.LoadedSpikes == 3 && rl.Culprits.Contains("Steam") && rl.Text.Contains("Steam"), "Coupable trouvé : « " + rl.Title + " » — " + string.Join(", ", rl.Culprits));
                check(load.Spikes.All(x => x.Where == "ligne"), "Pics vus aussi vers Internet → « ligne »");

                // ---- sans serveur mesuré
                var nosrv = make(300, k => new[] { 1, 15, -2, 50 }, none);
                var rn = GameNet.Judge(nosrv);
                check(rn.Level == 0 && rn.Text.Contains("pas été mesuré"), "Serveur pas mesuré : le rapport le dit");

                // ---- verdicts du trajet
                Func<double[], int[], List<Hop>> hops = (ms, lost) =>
                {
                    var l = new List<Hop>();
                    string[] ips = { "192.168.1.254", "10.0.0.1", "80.10.1.1", "193.1.1.1", "62.1.1.1", "62.1.1.2", "91.1.1.1", "51.89.12.34" };
                    for (int i = 0; i < ms.Length; i++)
                    {
                        var h = new Hop { N = i + 1, Ip = ms[i] < 0 ? null : ips[i], Sent = ms[i] < 0 ? 0 : 20, Lost = lost[i] };
                        for (int j = 0; j < h.Sent - h.Lost; j++) { h.Sum += ms[i]; h.Min = Math.Min(h.Min, ms[i]); h.Max = Math.Max(h.Max, ms[i]); }
                        l.Add(h);
                    }
                    Route.Zones(l, ips[7], ips[0]);
                    return l;
                };
                var t1 = Route.Judge(hops(new double[] { 1, 6, 8, 10, 14, 20, 25, 27 }, new[] { 0, 0, 0, 6, 0, 0, 0, 0 }));
                check(t1.Level == 0 && t1.Reached && t1.Text.Contains("relais 4"), "Perte au milieu seulement → « " + t1.Title + " », relais 4 expliqué");
                var t2 = Route.Judge(hops(new double[] { 1, 6, 8, 10, 14, 20, 25, 27 }, new[] { 0, 0, 0, 0, 0, 3, 3, 4 }));
                check(t2.BadFrom == 6 && t2.Title.Contains("en chemin"), "Perte qui tient à partir du relais 6 → « " + t2.Title + " » (relais " + t2.BadFrom + ")");
                var t3 = Route.Judge(hops(new double[] { 1, 6, 8, 10, 14, 20, 25, 27 }, new[] { 0, 0, 2, 2, 3, 2, 2, 3 }));
                check(t3.BadFrom == 3 && t3.Title.Contains("opérateur"), "Perte dès l'opérateur → « " + t3.Title + " »");
                var t4 = Route.Judge(hops(new double[] { 1, 6, 8, 10, 14, 90, 95, 97 }, new[] { 0, 0, 0, 0, 0, 0, 0, 0 }));
                check(t4.Level == 0 && t4.Text.Contains("grimpe de 76 ms"), "Gros saut de temps signalé (" + t4.Text.Length + " caractères)");
                var t5 = Route.Judge(hops(new double[] { 1, 6, 8, 10, 14, 20, 25 }, new[] { 0, 0, 0, 0, 0, 0, 0 }));
                check(!t5.Reached && t5.Text.Contains("ne répond pas aux pings"), "Serveur muet : le relevé s'arrête au dernier relais, c'est dit");

                // ---- vrai trajet
                var a = Quality.ReadAdapter(false);
                var t0 = DateTime.Now;
                var real = Route.Trace("1.1.1.1", 5, a != null ? a.Gateway : "", null, () => false);
                var rv = Route.Judge(real);
                check(real.Count >= 2 && real.Last().Ip == "1.1.1.1" && real.Last().Sent == 5, "Vrai trajet vers 1.1.1.1 : " + real.Count + " relais en " + (DateTime.Now - t0).TotalSeconds.ToString("0") + " s → « " + rv.Title + " »");
                foreach (var h in real) sb.AppendLine("   " + h.N.ToString().PadLeft(2) + "  " + (h.Ip ?? "*").PadRight(16) + h.Zone.PadRight(16) + (h.Sent > 0 ? Quality.Pct(h.Loss).PadRight(8) + Quality.Ms(h.Avg) : ""));
                check(real[0].Zone == "Ta box", "Premier relais = la box (" + real[0].Ip + ", passerelle " + (a != null ? a.Gateway : "?") + ")");
            }
            catch (Exception ex) { ko++; sb.AppendLine("EXCEPTION " + ex); }
            File.WriteAllText(outFile, ok + " OK, " + ko + " échec(s)\r\n\r\n" + sb, new UTF8Encoding(false));
        }
    }
}
