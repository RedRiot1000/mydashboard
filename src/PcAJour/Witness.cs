using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace MyDashboard.PcAJourApp
{
    /// Un relevé du témoin : l'état du PC à un instant.
    public class WSample
    {
        public DateTime T;
        public double Cpu = -1, Mem = -1, DiskBusy = -1, DiskMs = -1, CpuTemp = -1, GpuTemp = -1;
        public int Buf = -1;          // tampon de clips : 1 allumé, 0 éteint, -1 pas noté (anciens relevés)
        public string Front = "";     // programme au premier plan
        public string Clip = "";      // autres logiciels de clips ouverts
    }

    public class WFinding
    {
        public DateTime Last;      // dernier relevé avant le gel
        public string Cause;       // "disk", "mem", "heat", "sudden"
        public string Text;
        public int Buf = -1;       // tampon de clips dans la dernière minute : 1 allumé, 0 éteint, -1 pas noté
        public string Front = "";  // programme au premier plan
        public string Clip = "";   // autres logiciels de clips ouverts
    }

    /// Témoin de blocage : note l'état du PC toutes les 5 secondes, pour voir ce qui se passait juste avant un gel,
    /// même quand Windows n'a rien pu écrire dans son journal.
    public static class Witness
    {
        public const string OnUrl = "witness:on", OffUrl = "witness:off";
        public const int Every = 5;

        public class Store { public bool On, UserOff; }
        static Store store;
        static Thread thread;
        static volatile bool stop;
        static readonly object gate = new object();

        static string StoreFile { get { return Path.Combine(AppInfo.Dir, "pcajour-temoin.json"); } }
        public static string LogFile { get { return Path.Combine(AppInfo.Dir, "temoin-blocage.log"); } }

        static Store Data { get { if (store == null) store = Json.Load<Store>(StoreFile) ?? new Store(); return store; } }
        public static bool On { get { return Data.On; } }
        public static bool UserOff { get { return Data.UserOff; } }

        // ---------- analyse (pure) ----------

        public static string Line(WSample s)
        {
            Func<double, string> f = v => v < 0 ? "" : Math.Round(v, 1).ToString(CultureInfo.InvariantCulture);
            return s.T.ToString("yyyy-MM-ddTHH:mm:ss") + "|" + f(s.Cpu) + "|" + f(s.Mem) + "|" + f(s.DiskBusy) + "|" + f(s.DiskMs) + "|" + f(s.CpuTemp) + "|" + f(s.GpuTemp)
                + "|" + (s.Buf < 0 ? "" : s.Buf.ToString()) + "|" + Clean(s.Front) + "|" + Clean(s.Clip);
        }

        static string Clean(string s)
        {
            s = (s ?? "").Replace("|", " ").Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length > 60 ? s.Substring(0, 60) : s;
        }

        public static WSample Parse(string line)
        {
            var p = (line ?? "").Split('|');
            DateTime t;
            if (p.Length < 7 || !DateTime.TryParseExact(p[0], "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return null;
            Func<string, double> f = x => { double v; return double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : -1; };
            var w = new WSample { T = t, Cpu = f(p[1]), Mem = f(p[2]), DiskBusy = f(p[3]), DiskMs = f(p[4]), CpuTemp = f(p[5]), GpuTemp = f(p[6]) };
            if (p.Length >= 10)      // relevés récents : ce qui tournait
            {
                w.Buf = p[7] == "1" ? 1 : p[7] == "0" ? 0 : -1;
                w.Front = p[8]; w.Clip = p[9];
            }
            return w;
        }

        /// Pour chaque arrêt forcé couvert par le témoin : ce que montrait la dernière minute.
        public static List<WFinding> Analyze(List<WSample> all, List<Stop> stops)
        {
            var res = new List<WFinding>();
            foreach (var st in stops.OrderByDescending(x => x.Boot))
            {
                // derniers relevés avant le redémarrage ; le témoin devait tourner jusqu'au gel
                var before = all.Where(s => s.T < st.Boot).ToList();
                if (before.Count < 6) continue;
                var last = before[before.Count - 1];
                if (last.T < st.LastAlive.AddMinutes(-15) || (st.Boot - last.T).TotalHours > 12) continue;
                var min = before.Where(s => s.T > last.T.AddSeconds(-60)).ToList();
                if (min.Count < 3) continue;

                double ms = min.Max(s => s.DiskMs), busy = min.Max(s => s.DiskBusy), mem = min.Max(s => s.Mem), tc = min.Max(s => s.CpuTemp), tg = min.Max(s => s.GpuTemp);
                var f = new WFinding { Last = last.T };
                var facts = new List<string>();
                if (busy >= 0) facts.Add("disque occupé à " + Math.Round(busy) + " %");
                if (ms >= 0) facts.Add("temps de réponse du disque " + (ms >= 1000 ? Math.Round(ms / 1000, 1) + " s" : Math.Round(ms) + " ms"));
                if (mem >= 0) facts.Add("mémoire à " + Math.Round(mem) + " %");
                if (tc > 0) facts.Add("processeur à " + Math.Round(tc) + " °C");
                if (tg > 0) facts.Add("carte graphique à " + Math.Round(tg) + " °C");
                string seen = "Dans la dernière minute : " + string.Join(", ", facts) + ". ";
                // ce qui tournait à ce moment-là
                var ctx = min.Where(s => s.Buf >= 0).ToList();
                if (ctx.Count > 0)
                {
                    f.Buf = ctx.Any(s => s.Buf == 1) ? 1 : 0;
                    var fr = ctx.Where(s => s.Front.Length > 0).GroupBy(s => s.Front).OrderByDescending(g => g.Count()).FirstOrDefault();
                    f.Front = fr == null ? "" : fr.Key;
                    f.Clip = ctx.Select(s => s.Clip).LastOrDefault(c => c.Length > 0) ?? "";
                    seen += "À ce moment : " + (f.Front.Length > 0 ? f.Front + " au premier plan" : "aucun programme au premier plan") + ", tampon de clips " + (f.Buf == 1 ? "allumé" : "éteint")
                        + (f.Clip.Length > 0 ? ", " + f.Clip + " ouvert" : "") + ". ";
                }

                if (ms >= 500 || (busy >= 97 && min.Count(s => s.DiskBusy >= 97) >= 3))
                { f.Cause = "disk"; f.Text = seen + "Le disque ne suivait plus juste avant le gel : c'est lui le suspect. Fais d'abord les étapes sur le disque (mise en veille, contrôle de C:), et regarde son état dans Santé des disques."; }
                else if (mem >= 95)
                { f.Cause = "mem"; f.Text = seen + "La mémoire était pleine : Windows se fige quand il n'a plus de place. Ferme ce qui consomme le plus (navigateur, jeu, lanceurs) ou ajoute de la mémoire."; }
                else if (tc >= 95 || tg >= 90)
                { f.Cause = "heat"; f.Text = seen + "Le PC était trop chaud juste avant le gel : dépoussière-le et vérifie les ventilateurs avant de chercher ailleurs."; }
                else
                { f.Cause = "sudden"; f.Text = seen + "Rien d'anormal : le gel a été instantané. Un disque qui sature ou une mémoire pleine se seraient vus ici, donc ça pointe plutôt vers la mémoire instable (EXPO / XMP), le pilote graphique ou l'alimentation."; }
                res.Add(f);
            }
            return res;
        }

        /// Ce qui revient d'un gel à l'autre : le tampon de clips, le programme au premier plan, un autre logiciel de clips.
        public static string Pattern(List<WFinding> found)
        {
            var known = found.Where(x => x.Buf >= 0).ToList();
            if (known.Count == 0) return "";
            int n = known.Count, lit = known.Count(x => x.Buf == 1);
            string gels = n == 1 ? "ce gel" : "ces " + n + " gels";
            var sb = new StringBuilder(" ");
            if (lit == n) sb.Append(n == 1 ? "Le tampon de clips était allumé, mais un seul gel est relevé : trop tôt pour conclure."
                : "Le tampon de clips était allumé lors de " + gels + " : éteins-le quelques jours dans Capture pour voir si les gels s'arrêtent.");
            else if (lit == 0) sb.Append("Le tampon de clips était éteint lors de " + gels + " : il n'en est pas la cause.");
            else sb.Append("Le tampon de clips était allumé lors de " + lit + " gel" + (lit > 1 ? "s" : "") + " sur " + n + " : les gels arrivent aussi sans lui, il n'en est pas la cause.");
            var fronts = known.Select(x => x.Front).Distinct().ToList();
            if (n >= 2 && fronts.Count == 1) sb.Append(fronts[0].Length > 0 ? " À chaque fois, " + fronts[0] + " était au premier plan." : " À chaque fois, aucun programme n'était au premier plan.");
            else if (n >= 2) sb.Append(" Pas le même programme au premier plan d'un gel à l'autre (" + string.Join(", ", fronts.Select(x => x.Length > 0 ? x : "rien").Take(4)) + ").");
            var clips = known.Where(x => x.Clip.Length > 0).ToList();
            if (clips.Count > 0) sb.Append(" " + clips[0].Clip + " était ouvert lors de " + clips.Count + " gel" + (clips.Count > 1 ? "s" : "") + " sur " + n + ".");
            return sb.ToString();
        }

        public static List<Item> ToItems(bool on, bool userOff, List<WFinding> found, int stops)
        {
            var res = new List<Item>();
            if (found.Count > 0)
            {
                var f = found[0];
                var same = found.Count(x => x.Cause == f.Cause);
                var it = new Item(Sections.Health, "Témoin de blocage : gel du " + f.Last.ToString("dd/MM 'à' HH'h'mm"), f.Cause == "sudden" ? St.Check : St.Tune,
                    f.Text + (found.Count > 1 ? " Sur " + found.Count + " gels relevés, " + same + " montrent la même chose." : "") + Pattern(found));
                it.Pin = 2;
                res.Add(it.Link("Éteindre le témoin", OffUrl));
            }
            else if (on)
            {
                var it = new Item(Sections.Health, "Témoin de blocage : allumé", St.Info,
                    "Windows n'écrit rien avant ces gels, alors MyDashboard note lui-même l'état du PC toutes les " + Every + " secondes (disque, mémoire, processeur, températures, programme au premier plan, tampon de clips). Laisse MyDashboard ouvert, même rangé près de l'horloge. Après le prochain gel, relance l'analyse : cette ligne dira ce qui se passait juste avant.");
                it.Pin = 2;
                res.Add(it.Link("Éteindre le témoin", OffUrl));
            }
            else if (userOff && stops >= 2)
            {
                var it = new Item(Sections.Health, "Témoin de blocage : éteint", St.Info,
                    "Tu l'as éteint. Allumé, il note l'état du PC toutes les " + Every + " secondes pour montrer ce qui se passait juste avant un gel.");
                it.Pin = 2;
                res.Add(it.Link("Allumer le témoin", OnUrl));
            }
            return res;
        }

        /// Appelé par l'analyse : allume le témoin dès que le PC a été éteint de force au moins deux fois.
        public static List<Item> Check(List<Stop> stops)
        {
            if (stops.Count >= 2 && !On && !UserOff) Set(true, false);
            return ToItems(On, UserOff, On || File.Exists(LogFile) ? Analyze(ReadLog(), stops) : new List<WFinding>(), stops.Count);
        }

        // ---------- réglage ----------

        public static void Set(bool on, bool byUser)
        {
            Data.On = on; if (byUser) Data.UserOff = !on;
            try { Json.Save(StoreFile, Data); } catch { }
            if (on) Start(); else stop = true;
        }

        // ---------- enregistrement ----------

        public static List<WSample> ReadLog()
        {
            var res = new List<WSample>();
            try
            {
                using (var fs = new FileStream(LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var r = new StreamReader(fs, Utf8))
                {
                    string l;
                    while ((l = r.ReadLine()) != null) { var s = Parse(l); if (s != null) res.Add(s); }
                }
            }
            catch { }
            return res;
        }

        /// Démarre le relevé si le témoin est allumé (au lancement de MyDashboard, jamais pendant un rendu ou un test).
        public static void Start()
        {
            if (!On || Shell.Current == null || Shell.Current.Still) return;
            lock (gate)
            {
                if (thread != null && thread.IsAlive) { stop = false; return; }
                stop = false;
                thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Témoin de blocage" };
                thread.Start();
            }
        }

        static readonly Encoding Utf8 = new UTF8Encoding(false);   // noms de programmes avec accents ; pas de marque en tête de fichier

        /// Ce qui tourne en ce moment (lu depuis Capture, sans rien lancer).
        static void Context(WSample s, ref string clips, int n)
        {
            try { s.Buf = CaptureApp.Capturer.BufferOn ? 1 : 0; } catch { }
            try { s.Front = CaptureApp.Session.ForegroundName() ?? ""; } catch { }
            // la liste des programmes ouverts coûte un peu : une fois par minute suffit
            if (n % 12 == 0) try { clips = string.Join(", ", CaptureApp.Rivals.Running().ToArray()); } catch { }
            s.Clip = clips ?? "";
        }

        static PerformanceCounter Counter(string cat, string name, string inst)
        {
            try { var c = inst == null ? new PerformanceCounter(cat, name, true) : new PerformanceCounter(cat, name, inst, true); c.NextValue(); return c; }
            catch { return null; }
        }
        static double Val(PerformanceCounter c) { try { return c == null ? -1 : c.NextValue(); } catch { return -1; } }

        /// Un relevé d'essai, sans rien écrire : sert à vérifier que les compteurs de Windows répondent sur ce PC.
        public static WSample Probe()
        {
            var cpu = Counter("Processor", "% Processor Time", "_Total");
            var mem = Counter("Memory", "% Committed Bytes In Use", null);
            var idle = Counter("PhysicalDisk", "% Idle Time", "_Total");
            var sec = Counter("PhysicalDisk", "Avg. Disk sec/Transfer", "_Total");
            Thread.Sleep(1000);
            var s = new WSample { T = DateTime.Now, Cpu = Val(cpu), Mem = Val(mem) };
            double i = Val(idle), t = Val(sec);
            if (i >= 0) s.DiskBusy = Math.Max(0, Math.Min(100, 100 - i));
            if (t >= 0) s.DiskMs = t * 1000;
            return s;
        }

        static void Trim()
        {
            // garde environ deux jours : au-delà de 2 Mo, on ne conserve que la seconde moitié
            try
            {
                var fi = new FileInfo(LogFile);
                if (!fi.Exists || fi.Length < 2 * 1024 * 1024) return;
                var lines = File.ReadAllLines(LogFile, Utf8);
                File.WriteAllLines(LogFile, lines.Skip(lines.Length / 2).ToArray(), Utf8);
            }
            catch { }
        }

        static void Loop()
        {
            try
            {
                Directory.CreateDirectory(AppInfo.Dir);
                Trim();
                var cpu = Counter("Processor", "% Processor Time", "_Total");
                var mem = Counter("Memory", "% Committed Bytes In Use", null);
                var idle = Counter("PhysicalDisk", "% Idle Time", "_Total");
                var sec = Counter("PhysicalDisk", "Avg. Disk sec/Transfer", "_Total");
                int n = 0; string clips = "";
                // écriture directe sur le disque : la dernière ligne doit survivre à un arrêt forcé
                using (var fs = new FileStream(LogFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite, 256, FileOptions.WriteThrough))
                    while (!stop)
                    {
                        Thread.Sleep(Every * 1000);
                        var s = new WSample { T = DateTime.Now, Cpu = Val(cpu), Mem = Val(mem) };
                        double i = Val(idle), t = Val(sec);
                        if (i >= 0) s.DiskBusy = Math.Max(0, Math.Min(100, 100 - i));
                        if (t >= 0) s.DiskMs = t * 1000;
                        try
                        {
                            var snap = MonPcApp.Sensors.Latest();
                            if (snap != null)
                                foreach (var v in snap.Values.Where(x => x.Type == "Temperature" && x.Value > 0 && x.Value < 130))
                                {
                                    if (v.Kind == "Cpu") s.CpuTemp = Math.Max(s.CpuTemp, v.Value);
                                    else if ((v.Kind ?? "").StartsWith("Gpu") && (v.Name ?? "").IndexOf("Hot Spot", StringComparison.OrdinalIgnoreCase) < 0) s.GpuTemp = Math.Max(s.GpuTemp, v.Value);
                                }
                        }
                        catch { }
                        Context(s, ref clips, n);
                        var b = Utf8.GetBytes(Line(s) + "\r\n");
                        fs.Write(b, 0, b.Length); fs.Flush(true);
                        if (++n % 17280 == 0) break;   // une fois par jour : on rouvre pour raccourcir le fichier
                    }
            }
            catch { }
            if (!stop && On) { lock (gate) thread = null; Start(); }
        }

        // ---------- test sans fenêtre ----------
        public static void Test(Action<bool, string> check)
        {
            var s0 = new WSample { T = new DateTime(2026, 12, 12, 0, 25, 55), Cpu = 12.34, Mem = 61, DiskBusy = 3, DiskMs = 0.4, GpuTemp = 55 };
            var back = Parse(Line(s0));
            check(back != null && back.T == s0.T && back.Cpu == 12.3 && back.Mem == 61 && back.CpuTemp == -1 && back.GpuTemp == 55 && Parse("n'importe quoi") == null, "un relevé s'écrit et se relit, valeurs absentes comprises");

            var boot = new DateTime(2026, 12, 12, 0, 31, 0);
            var stops = new List<Stop> { new Stop(boot, new DateTime(2026, 12, 12, 0, 26, 0), true) };
            Func<Func<int, WSample>, List<WSample>> series = make => Enumerable.Range(0, 60).Select(k => { var s = make(k); s.T = new DateTime(2026, 12, 12, 0, 21, 0).AddSeconds(k * 5); return s; }).ToList();

            var disk = Analyze(series(k => new WSample { Cpu = 10, Mem = 60, DiskBusy = k > 54 ? 100 : 5, DiskMs = k > 56 ? 4200 : 1 }), stops);
            check(disk.Count == 1 && disk[0].Cause == "disk" && disk[0].Text.Contains("4,2 s") && disk[0].Last == new DateTime(2026, 12, 12, 0, 25, 55), "disque qui ne répond plus dans la dernière minute : désigné");
            var mem = Analyze(series(k => new WSample { Cpu = 10, Mem = k > 50 ? 97 : 70, DiskBusy = 5, DiskMs = 1 }), stops);
            check(mem.Count == 1 && mem[0].Cause == "mem", "mémoire pleine avant le gel : désignée");
            var heat = Analyze(series(k => new WSample { Cpu = 90, Mem = 60, DiskBusy = 5, DiskMs = 1, CpuTemp = 97 }), stops);
            check(heat.Count == 1 && heat[0].Cause == "heat", "PC trop chaud avant le gel : désigné");
            var sudden = Analyze(series(k => new WSample { Cpu = 10, Mem = 60, DiskBusy = 5, DiskMs = 1 }), stops);
            check(sudden.Count == 1 && sudden[0].Cause == "sudden" && sudden[0].Text.Contains("instantané"), "rien d'anormal avant le gel : gel instantané, le disque est écarté");

            // ce qui tournait
            var s9 = new WSample { T = s0.T, Cpu = 5, Buf = 1, Front = "Rust | Édition", Clip = "NVIDIA (Instant Replay)" };
            var b9 = Parse(Line(s9));
            check(b9 != null && b9.Buf == 1 && b9.Front == "Rust   Édition" && b9.Clip == "NVIDIA (Instant Replay)" && Parse(Line(s0)).Buf == -1
                && Parse("2026-12-12T00:25:55|1|2|3|4||").Buf == -1, "le tampon, le programme au premier plan et les logiciels de clips s'écrivent et se relisent ; anciens relevés acceptés");
            var withBuf = Analyze(series(k => new WSample { Cpu = 10, Mem = 60, DiskBusy = 5, DiskMs = 1, Buf = 1, Front = "Rust", Clip = k > 30 ? "SteelSeries Moments" : "" }), stops);
            check(withBuf.Count == 1 && withBuf[0].Buf == 1 && withBuf[0].Front == "Rust" && withBuf[0].Clip == "SteelSeries Moments"
                && withBuf[0].Text.Contains("Rust au premier plan, tampon de clips allumé, SteelSeries Moments ouvert"), "un gel relevé dit ce qui tournait à ce moment");
            Func<int, string, string, WFinding> wf = (bf, fr, cl) => new WFinding { Cause = "sudden", Buf = bf, Front = fr, Clip = cl, Text = "" };
            check(Pattern(new List<WFinding> { wf(-1, "", "") }) == "" && Pattern(new List<WFinding> { wf(1, "Rust", "") }).Contains("trop tôt pour conclure"), "un seul gel tampon allumé : pas de conclusion");
            var p3 = Pattern(new List<WFinding> { wf(1, "Rust", ""), wf(1, "Rust", ""), wf(1, "Rust", "") });
            check(p3.Contains("allumé lors de ces 3 gels") && p3.Contains("éteins-le") && p3.Contains("À chaque fois, Rust"), "tampon allumé à chaque gel : l'éteindre pour voir");
            var p2 = Pattern(new List<WFinding> { wf(1, "Rust", "OBS"), wf(0, "", ""), wf(-1, "", "") });
            check(p2.Contains("1 gel sur 2") && p2.Contains("pas la cause") && p2.Contains("OBS était ouvert lors de 1 gel sur 2") && p2.Contains("Pas le même programme"), "un gel tampon éteint : le tampon est écarté");
            check(Pattern(new List<WFinding> { wf(0, "", ""), wf(0, "", "") }).Contains("éteint lors de ces 2 gels") && ToItems(true, false, withBuf, 6)[0].Detail.Contains("trop tôt pour conclure"), "tampon toujours éteint : écarté ; la conclusion est dans la ligne");

            var old = series(k => new WSample { Cpu = 10 }); foreach (var s in old) s.T = s.T.AddHours(-3);
            check(Analyze(old, stops).Count == 0 && Analyze(new List<WSample>(), stops).Count == 0, "témoin arrêté bien avant le gel : aucune conclusion");

            var it = ToItems(true, false, disk, 6);
            check(it.Count == 1 && it[0].Status == St.Tune && it[0].Pin == 2 && it[0].Title.Contains("12/12 à 00h25") && it[0].LinkUrl == OffUrl, "un gel relevé : ligne à corriger, juste sous le diagnostic");
            check(ToItems(true, false, sudden, 6)[0].Status == St.Check && ToItems(true, false, new List<WFinding>(), 6)[0].Title.Contains("allumé")
                && ToItems(false, true, new List<WFinding>(), 6)[0].LinkUrl == OnUrl && ToItems(false, false, new List<WFinding>(), 1).Count == 0, "témoin allumé sans gel, éteint par l'utilisateur, ou inutile : la bonne ligne");
        }
    }
}
