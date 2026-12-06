using System;
using System.IO;
using System.Linq;
using System.Text;

namespace MyDashboard.BatteriesApp
{
    /// <summary>--batteries-test &lt;rapport&gt; : lit tout ce qui donne sa batterie, avec le détail des échanges HID.</summary>
    public static class SelfTest
    {
        public static void Run(string outFile)
        {
            var sb = new StringBuilder();
            var log = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            try
            {
                var t = DateTime.Now;
                var l = Readers.ReadAll(log);
                check(true, l.Count + " appareil(s) lus en " + (int)(DateTime.Now - t).TotalMilliseconds + " ms");
                foreach (var r in l) sb.AppendLine("(info) " + r.Name + " [" + r.Kind + "] : " + (r.Off ? "éteint" : r.Percent < 0 ? "?" : r.Percent + " %") + (r.Charging ? ", en charge" : "") + (r.Detail.Length > 0 ? " (" + r.Detail + ")" : ""));
                var arc = l.FirstOrDefault(r => r.Id.StartsWith("arctis:"));
                check(arc != null, "Récepteur du casque Arctis trouvé");
                if (arc != null) check(arc.Off || (arc.Percent >= 0 && arc.Percent <= 100), "Réponse du casque cohérente");
                // estimations
                var h = new Store.Track { Id = "x" };
                var now = DateTime.Now;
                for (int i = 0; i <= 12; i++) h.Points.Add(new Store.Point { T = now.AddMinutes(-120 + i * 10), P = 80 - i });   // -6 %/h
                double hours = Store.Remaining(h, 68);
                check(Math.Abs(hours - 68.0 / 6) < 0.5, "Estimation : 68 % à 6 %/h → " + hours.ToString("0.0") + " h restantes");
                var c = new Store.Track { Id = "y" };
                c.Points.Add(new Store.Point { T = now.AddMinutes(-60), P = 40 }); c.Points.Add(new Store.Point { T = now.AddMinutes(-10), P = 60 }); c.Points.Add(new Store.Point { T = now, P = 59 });
                check(Store.Remaining(c, 59) < 0, "Pas d'estimation juste après une recharge");
            }
            catch (Exception ex) { ko++; sb.AppendLine("EXCEPTION " + ex); }
            File.WriteAllText(outFile, ok + " OK, " + ko + " échec(s)\r\n\r\n" + sb + "\r\n--- échanges\r\n" + log, new UTF8Encoding(false));
        }
    }
}
