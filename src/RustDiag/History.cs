using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MyDashboard.RustDiagApp
{
    /// <summary>Résumé d'une partie enregistrée (relu dans son fichier CSV).</summary>
    public class GameSession
    {
        public string Path, Game;
        public DateTime Start, End;
        public int Count;
        public double Minutes { get { return (End - Start).TotalMinutes; } }
        public List<string> Verdicts = new List<string>();   // un par lag signalé : pc, net, autre
        public List<DateTime> LagTimes = new List<DateTime>();   // l'heure de chaque lag (même ordre)
        public string Server = "";                               // adresse du serveur de jeu, si Trafic › En partie l'a trouvée
        public List<string> Causes = new List<string>();         // sa cause principale (vide : ni le PC ni la connexion)
        public bool HasGpu, HasNet, HasCpuTotal;
        public bool NoMain;                                      // le lanceur de l'anti-triche avait été mesuré à la place du jeu : fil principal inconnu
        // moyennes et extrêmes
        public double Gpu, GpuFull, Main, MainFull, CpuTotal, RamFreeMin, VramMax, SharedMax, GpuTempMax, NetMs, NetHigh, NetLossPct, BoxLossPct;

        public int Lags { get { return Verdicts.Count; } }
        public double LagsPerHour { get { return Minutes > 0 ? Lags * 60.0 / Minutes : 0; } }
    }

    /// <summary>Un repère « j'ai changé quelque chose » (pilote, réglage…) pour comparer avant / après.</summary>
    public class LagMarker
    {
        public DateTime When;
        public string Text;
        public bool Auto;      // posé tout seul (pilote, Windows, mise à jour du jeu)
        public string Game;    // ne concerne que ce jeu (null : tous)
        public bool Judged;    // repère automatique : la comparaison a déjà été faite pour l'alerte
    }

    /// <summary>Une ligne de comparaison avant / après.</summary>
    public class CompareRow
    {
        public string Label, Before, After, Unit;
        public double B, A;
        public int Better;   // 1 : plus haut = mieux, -1 : plus bas = mieux, 0 : neutre
        /// <summary>1 mieux, -1 moins bien, 0 pareil ou neutre.</summary>
        public int Verdict
        {
            get
            {
                if (Better == 0) return 0;
                double diff = A - B, scale = Math.Max(Math.Abs(B), Math.Abs(A));
                if (scale < 1e-9 || Math.Abs(diff) < Math.Max(scale * 0.1, Threshold)) return 0;
                return Math.Sign(diff) == Better ? 1 : -1;
            }
        }
        public double Threshold;   // écart minimal qui compte (ex. 2 °C, 5 ms)
    }

    /// <summary>Historique des parties suivies par « Pourquoi ça lag ? » et comparaison avant / après un changement.</summary>
    public static class LagHistory
    {
        /// <summary>Parties plus courtes : ignorées (lanceurs, menus).</summary>
        public const double MinMinutes = 3;
        static readonly Dictionary<string, KeyValuePair<long, GameSession>> cache = new Dictionary<string, KeyValuePair<long, GameSession>>();

        public static string MarkersPath { get { return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Recorder.Folder), "reperes.json"); } }

        static double Num(string s)
        {
            double d;
            return double.TryParse((s ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : 0;
        }

        /// <summary>Relit un enregistrement : mesures + date de début (nom du fichier).</summary>
        public static List<Sample> ReadSamples(string path, out string game, out DateTime start)
        {
            var name = System.IO.Path.GetFileNameWithoutExtension(path);
            var m = Regex.Match(name, @"^(.*)_(\d{4}-\d{2}-\d{2})_(\d{2})-(\d{2})-(\d{2})$");
            game = m.Success ? m.Groups[1].Value : name;
            start = m.Success ? DateTime.ParseExact(m.Groups[2].Value + " " + m.Groups[3].Value + ":" + m.Groups[4].Value + ":" + m.Groups[5].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : File.GetCreationTime(path);
            var res = new List<Sample>();
            string[] lines;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(fs, Encoding.UTF8)) lines = r.ReadToEnd().Replace("\r\n", "\n").Split('\n');
            if (lines.Length < 2) return res;
            bool hasCpu = lines[0].Contains("CPU_total");
            DateTime day = start.Date; TimeSpan prev = start.TimeOfDay - TimeSpan.FromMinutes(1);
            foreach (var l in lines.Skip(1))
            {
                var c = l.Split(';');
                if (c.Length < 23) continue;
                TimeSpan t;
                if (!TimeSpan.TryParseExact(c[0], "hh\\:mm\\:ss", CultureInfo.InvariantCulture, out t)) continue;
                if (t < prev - TimeSpan.FromHours(1)) day = day.AddDays(1);   // passage de minuit
                prev = t;
                ulong reasons = 0;
                try { reasons = Convert.ToUInt64(c[9].Replace("0x", ""), 16); } catch { }
                var s = new Sample
                {
                    Time = day + t, Mark = c[1], Gpu = Num(c[2]), GpuMhz = Num(c[3]), MemMhz = Num(c[4]), GpuC = Num(c[5]), VramMo = Num(c[6]), SharedMo = Num(c[7]), Pstate = c[8],
                    Reasons = reasons, Main = Num(c[10]), RustTotal = Num(c[11]), CpuFreq = Num(c[12]), RustGo = Num(c[13]), RamFreeMo = Num(c[14]), PagesIn = Num(c[15]), DiskMo = Num(c[16]),
                    Other = c[17], OtherPct = Num(c[18]), BoxMs = Num(c[19]), BoxLost = Num(c[20]), NetMs = Num(c[21]), NetLost = Num(c[22]),
                    CpuTotal = hasCpu && c.Length > 23 ? Num(c[23]) : 0
                };
                s.HasGpu = s.GpuMhz > 0 || s.Gpu > 0 || s.VramMo > 0;
                s.HasNet = s.NetMs > 0 || s.NetLost > 0 || s.BoxMs > 0;
                res.Add(s);
            }
            game = RealGame(game, res);
            return res;
        }

        /// <summary>
        /// Les versions d'avant pouvaient suivre le lanceur de l'anti-triche (« start_protected_game ») au lieu du jeu. Le vrai jeu se voit alors
        /// dans la colonne « autre programme », loin devant tous les autres : on lui rend son nom et sa charge. Le fichier n'est pas modifié.
        /// </summary>
        static string RealGame(string game, List<Sample> l)
        {
            if (!GameNames.IsLauncher(game)) return GameNames.Canon(game);
            var top = l.Where(s => !string.IsNullOrEmpty(s.Other)).GroupBy(s => s.Other).OrderByDescending(x => x.Sum(s => s.OtherPct)).FirstOrDefault();
            if (top == null || top.Count() < 3 || top.Sum(s => s.OtherPct) < l.Sum(s => s.OtherPct) * .6) return GameNames.Canon(game);
            foreach (var s in top) { s.RustTotal = s.OtherPct; s.Other = ""; s.OtherPct = 0; }
            return GameNames.Canon(top.Key);
        }

        /// <summary>Résumé d'une partie à partir de ses mesures (les lags signalés sont réanalysés comme pendant la partie).</summary>
        public static GameSession Summarize(string path, string game, DateTime start, List<Sample> l, bool hasCpuTotal)
        {
            var g = new GameSession { Path = path, Game = game, Start = l.Count > 0 ? l[0].Time : start, End = l.Count > 0 ? l[l.Count - 1].Time : start, Count = l.Count, HasCpuTotal = hasCpuTotal };
            if (l.Count == 0) return g;
            var gl = l.Where(s => s.HasGpu).ToList();
            g.HasGpu = gl.Count > 0;
            if (g.HasGpu)
            {
                g.Gpu = gl.Average(s => s.Gpu);
                g.GpuFull = gl.Count(s => s.Gpu >= 97) * 100.0 / gl.Count;
                g.VramMax = gl.Max(s => s.VramMo);
                g.SharedMax = gl.Max(s => s.SharedMo);
                g.GpuTempMax = gl.Max(s => s.GpuC);
            }
            g.Main = l.Average(s => s.Main);
            g.MainFull = l.Count(s => s.Main >= 90) * 100.0 / l.Count;
            g.CpuTotal = hasCpuTotal ? l.Average(s => s.CpuTotal) : 0;
            g.RamFreeMin = l.Where(s => s.RamFreeMo > 0).Select(s => s.RamFreeMo).DefaultIfEmpty(0).Min();   // une lecture ratée (0) n'est pas « 0 Go de libre »
            var nl = l.Where(s => s.HasNet).ToList();
            g.HasNet = nl.Count > 0;
            if (g.HasNet)
            {
                var ok = nl.Where(s => s.NetLost == 0).ToList();
                g.NetMs = ok.Count > 0 ? ok.Average(s => s.NetMs) : 0;
                g.NetHigh = nl.Count(s => s.NetMs >= 100 || s.NetLost > 0) * 100.0 / nl.Count;
                g.NetLossPct = nl.Count(s => s.NetLost > 0) * 100.0 / nl.Count;
                g.BoxLossPct = nl.Count(s => s.BoxLost > 0) * 100.0 / nl.Count;
            }
            foreach (var d in Drops(l))
            {
                var top = d.Findings.FirstOrDefault(f => f.Score >= 40);
                g.Verdicts.Add(top == null ? "autre" : top.Net ? "net" : "pc");
                g.LagTimes.Add(d.End ?? d.Start);
                g.Causes.Add(top == null ? "" : top.Title);
            }
            return g;
        }

        /// <summary>Les lags signalés d'une partie, analysés : mêmes règles que pendant la partie (2e appui rapproché = même lag).</summary>
        public static List<Drop> Drops(List<Sample> l)
        {
            var drops = new List<Drop>();
            Drop open = null;   // ancienne version de Surveille Rust : « debut » puis « fin »
            foreach (var s in l.Where(x => !string.IsNullOrEmpty(x.Mark)))
            {
                if (s.Mark == "debut") { open = new Drop { Start = s.Time, End = s.Time }; drops.Add(open); continue; }
                if (s.Mark == "fin") { if (open != null) open.End = s.Time; open = null; continue; }
                var last = drops.LastOrDefault();
                if (last != null && (s.Time - last.End.Value).TotalSeconds < 30) last.End = s.Time;
                else drops.Add(new Drop { Start = s.Time.AddSeconds(-20), End = s.Time });
            }
            foreach (var d in drops) Analysis.Run(d, l, drops, null);
            return drops;
        }

        public static GameSession Load(string path)
        {
            var fi = new FileInfo(path);
            long key = fi.Length ^ fi.LastWriteTimeUtc.Ticks;
            lock (cache)
            {
                KeyValuePair<long, GameSession> c;
                if (cache.TryGetValue(path, out c) && c.Key == key) { c.Value.Game = GameNames.Canon(c.Value.Game); return c.Value; }
            }
            string game; DateTime start;
            var l = ReadSamples(path, out game, out start);
            bool cpu;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(fs, Encoding.UTF8)) cpu = (r.ReadLine() ?? "").Contains("CPU_total");
            var g = Summarize(path, game, start, l, cpu);
            g.NoMain = GameNames.IsLauncher(Regex.Replace(System.IO.Path.GetFileNameWithoutExtension(path), @"_\d{4}-\d{2}-\d{2}_.*$", ""));
            lock (cache) cache[path] = new KeyValuePair<long, GameSession>(key, g);
            return g;
        }

        /// <summary>Toutes les parties d'au moins MinMinutes, de la plus récente à la plus ancienne.</summary>
        public static List<GameSession> All(out int shortOnes, string folder = null)
        {
            shortOnes = 0;
            var res = new List<GameSession>();
            folder = folder ?? Recorder.Folder;
            if (!Directory.Exists(folder)) return res;
            foreach (var f in Directory.GetFiles(folder, "*.csv"))
            {
                try
                {
                    var g = Load(f);
                    if (g.Minutes < MinMinutes) { shortOnes++; continue; }
                    if (g.Game == "SnippingTool") continue;   // la capture d'écran de Windows, prise pour un jeu par les versions d'avant
                    res.Add(g);
                }
                catch { }
            }
            return res.OrderByDescending(g => g.Start).ToList();
        }

        // ------------------------------------------------------------------ repères

        static readonly object markLock = new object();

        public static List<LagMarker> Markers(string path = null)
        {
            // Json.Load : fichier occupé ou abîmé → copie de secours, et jamais écrasé par une liste vide
            var l = Json.Load<List<LagMarker>>(path ?? MarkersPath) ?? new List<LagMarker>();
            return l.Where(m => m != null).Select(m => { m.When = m.When.ToLocalTime(); return m; }).OrderByDescending(m => m.When).ToList();
        }

        /// <summary>
        /// Un repère posé maintenant. L'heure est arrondie à la seconde : le fichier ne garde pas plus fin que la milliseconde,
        /// et le repère choisi pour la comparaison est retrouvé par son heure exacte après relecture.
        /// </summary>
        public static LagMarker NewMarker(string text, DateTime now)
        {
            return new LagMarker { When = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerSecond, now.Kind), Text = text };
        }

        public static void SaveMarkers(List<LagMarker> l, string path = null)
        {
            path = path ?? MarkersPath;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            Json.Save(path, l);
        }

        public static bool Same(LagMarker a, LagMarker b) { return a.When.Ticks == b.When.Ticks && a.Text == b.Text; }

        /// <summary>Relit, modifie, enregistre d'un bloc : l'écran et les repères automatiques ne s'écrasent pas l'un l'autre.</summary>
        public static void EditMarkers(Action<List<LagMarker>> edit, string path = null)
        {
            lock (markLock)
            {
                var l = Markers(path);
                edit(l);
                SaveMarkers(l, path);
            }
        }

        public static void AddMarker(LagMarker m, string path = null) { EditMarkers(l => { if (!l.Any(x => Same(x, m))) l.Add(m); }, path); }
        public static void RemoveMarker(LagMarker m, string path = null) { EditMarkers(l => l.RemoveAll(x => Same(x, m)), path); }

        // ------------------------------------------------------------------ comparaison

        /// <summary>Moyenne pondérée par la durée des parties.</summary>
        static double W(List<GameSession> l, Func<GameSession, double> f, Func<GameSession, bool> has = null)
        {
            var x = l.Where(g => has == null || has(g)).ToList();
            double total = x.Sum(g => g.Minutes);
            return total > 0 ? x.Sum(g => f(g) * g.Minutes) / total : 0;
        }

        static string F(double v, string fmt) { return v.ToString(fmt, CultureInfo.GetCultureInfo("fr-FR")); }

        public static List<CompareRow> Compare(List<GameSession> before, List<GameSession> after)
        {
            var rows = new List<CompareRow>();
            Action<string, double, double, string, string, int, double> add = (label, b, a, fmt, unit, better, thr) =>
                rows.Add(new CompareRow { Label = label, B = b, A = a, Before = F(b, fmt), After = F(a, fmt), Unit = unit, Better = better, Threshold = thr });
            double hb = before.Sum(g => g.Minutes) / 60, ha = after.Sum(g => g.Minutes) / 60;
            add("Lags signalés (par heure de jeu)", hb > 0 ? before.Sum(g => g.Lags) / hb : 0, ha > 0 ? after.Sum(g => g.Lags) / ha : 0, "0.0", "", -1, 0.3);
            if (before.Any(g => !g.NoMain) && after.Any(g => !g.NoMain))
            {
                add("Fil principal du jeu saturé", W(before, g => g.MainFull, g => !g.NoMain), W(after, g => g.MainFull, g => !g.NoMain), "0", " % du temps", -1, 3);
                add("Fil principal du jeu (moyenne)", W(before, g => g.Main, g => !g.NoMain), W(after, g => g.Main, g => !g.NoMain), "0", " %", -1, 5);
            }
            if (before.Any(g => g.HasCpuTotal) && after.Any(g => g.HasCpuTotal))
                add("Processeur au total (moyenne)", W(before, g => g.CpuTotal, g => g.HasCpuTotal), W(after, g => g.CpuTotal, g => g.HasCpuTotal), "0", " %", -1, 5);
            if (before.Any(g => g.HasGpu) && after.Any(g => g.HasGpu))
            {
                add("Carte graphique (moyenne)", W(before, g => g.Gpu, g => g.HasGpu), W(after, g => g.Gpu, g => g.HasGpu), "0", " %", 0, 0);
                add("Débordement de la mémoire vidéo (pire)", before.Where(g => g.HasGpu).Max(g => g.SharedMax), after.Where(g => g.HasGpu).Max(g => g.SharedMax), "0", " Mo", -1, 200);
                add("Température graphique (pire)", before.Where(g => g.HasGpu).Max(g => g.GpuTempMax), after.Where(g => g.HasGpu).Max(g => g.GpuTempMax), "0", " °C", -1, 3);
            }
            add("RAM disponible (au plus bas)", before.Min(g => g.RamFreeMin) / 1024, after.Min(g => g.RamFreeMin) / 1024, "0.0", " Go", 1, 0.5);
            if (before.Any(g => g.HasNet) && after.Any(g => g.HasNet))
            {
                add("Ping Internet (moyenne)", W(before, g => g.NetMs, g => g.HasNet), W(after, g => g.NetMs, g => g.HasNet), "0", " ms", -1, 5);
                add("Ping trop haut ou perdu", W(before, g => g.NetHigh, g => g.HasNet), W(after, g => g.NetHigh, g => g.HasNet), "0.0", " % du temps", -1, 1);
                add("Pertes vers la box", W(before, g => g.BoxLossPct, g => g.HasNet), W(after, g => g.BoxLossPct, g => g.HasNet), "0.0", " % du temps", -1, 0.5);
            }
            return rows;
        }

        /// <summary>Phrase de bilan d'une comparaison.</summary>
        public static string Summary(List<CompareRow> rows)
        {
            int up = rows.Count(r => r.Verdict > 0), down = rows.Count(r => r.Verdict < 0);
            if (up == 0 && down == 0) return "Pas de différence nette entre avant et après.";
            if (down == 0) return "C'est mieux après : " + string.Join(", ", rows.Where(r => r.Verdict > 0).Select(r => r.Label.ToLowerInvariant()).Take(3)) + ".";
            if (up == 0) return "C'est moins bien après : " + string.Join(", ", rows.Where(r => r.Verdict < 0).Select(r => r.Label.ToLowerInvariant()).Take(3)) + ".";
            return "Mieux sur " + up + " point" + (up > 1 ? "s" : "") + ", moins bien sur " + down + " : regarde le détail.";
        }

        /// <summary>« 1 h 25 », « 42 min ».</summary>
        public static string Duration(double minutes)
        {
            int m = (int)Math.Round(minutes);
            return m >= 60 ? (m / 60) + " h " + (m % 60).ToString("00") : m + " min";
        }

        /// <summary>« 2 lags : 1 PC, 1 connexion ».</summary>
        public static string LagText(GameSession g)
        {
            if (g.Lags == 0) return "aucun lag signalé";
            var parts = new List<string>();
            int pc = g.Verdicts.Count(v => v == "pc"), net = g.Verdicts.Count(v => v == "net"), other = g.Verdicts.Count(v => v == "autre");
            if (pc > 0) parts.Add(pc + " PC");
            if (net > 0) parts.Add(net + " connexion");
            if (other > 0) parts.Add(other + " jeu ou serveur");
            return g.Lags + " lag" + (g.Lags > 1 ? "s" : "") + " signalé" + (g.Lags > 1 ? "s" : "") + " : " + string.Join(", ", parts);
        }
    }
}
