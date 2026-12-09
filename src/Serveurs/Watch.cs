using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace MyDashboard.ServeursApp
{
    /// <summary>Un relevé du suivi des ressources (une minute).</summary>
    public class StatPoint
    {
        public DateTime When;
        public double Cpu;      // % de tout le processeur
        public double RamGo;
        public int Players = -1;
    }

    /// <summary>Surveillance en fond : alertes (mise à jour, disque), suivi des ressources, PC saturé pendant une partie.</summary>
    public static class Watch
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static DateTime nextDisk = DateTime.Now.AddMinutes(1), nextHealth = DateTime.Now.AddMinutes(2), nextUpdate = DateTime.Now.AddMinutes(3), nextSat;
        static readonly Dictionary<string, string> warnedDay = new Dictionary<string, string>();   // clé d'alerte → jour déjà prévenu
        static readonly Dictionary<string, DateTime> lastSample = new Dictionary<string, DateTime>();
        static int busyUpdate, busyHealth;
        static int satStreak;

        /// <summary>État des disques des serveurs (lettre « D: » → niveau 0/1/2 et verdict), pour la page.</summary>
        public static readonly Dictionary<string, KeyValuePair<int, string>> DiskState = new Dictionary<string, KeyValuePair<int, string>>();

        public static void Alert(string key, string title, string text)
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            lock (warnedDay) { string d; if (warnedDay.TryGetValue(key, out d) && d == today) return; warnedDay[key] = today; }
            Servers.Warn(title, text);
        }

        /// <summary>Appelé à chaque tour de surveillance (toutes les 2 s).</summary>
        public static void Tick(List<ServerEntry> list)
        {
            var now = DateTime.Now;
            if (now >= nextDisk) { nextDisk = now.AddMinutes(10); try { CheckSpace(list); } catch { } }
            if (now >= nextHealth && Interlocked.Exchange(ref busyHealth, 1) == 0)
            {
                nextHealth = now.AddHours(6);
                ThreadPool.QueueUserWorkItem(_ => { try { CheckHealth(list); } catch { } finally { busyHealth = 0; } });
            }
            if (now >= nextUpdate && !Servers.AnyInstalling && Interlocked.Exchange(ref busyUpdate, 1) == 0)
            {
                nextUpdate = now.AddHours(3);
                ThreadPool.QueueUserWorkItem(_ => { try { CheckUpdates(list); } catch { } finally { busyUpdate = 0; } });
            }
            if (now >= nextSat) { nextSat = now.AddMinutes(1); try { CheckSaturation(list); } catch { } }
        }

        // ================================================================== place sur le disque

        public static void CheckSpace(List<ServerEntry> list)
        {
            foreach (var grp in list.GroupBy(e => Mover.Drive(e.Dir)))
            {
                if (grp.Key.Length == 0) continue;
                long free = Servers.FreeBytes(grp.First().Dir), total = -1;
                try { total = new DriveInfo(grp.Key).TotalSize; } catch { }
                if (free < 0) continue;
                bool low = free < (5L << 30) || (total > 0 && free < total / 40);
                if (low) Alert("place-" + grp.Key, "Disque " + grp.Key + " presque plein",
                    "Il reste " + Servers.Gb(free) + " pour " + string.Join(", ", grp.Select(e => e.Name)) + ". Un serveur qui ne peut plus écrire perd sa sauvegarde : fais de la place ou déplace-le (page du serveur → Déplacer).");
            }
        }

        // ================================================================== santé des disques (Santé des disques)

        public static void CheckHealth(List<ServerEntry> list)
        {
            var disks = SanteApp.Health.Load(false);
            var state = new Dictionary<string, KeyValuePair<int, string>>();
            foreach (var d in disks)
                foreach (var l in d.Letters) state[l.TrimEnd('\\').ToUpperInvariant()] = new KeyValuePair<int, string>(d.Level, d.Verdict ?? "");
            lock (DiskState) { DiskState.Clear(); foreach (var kv in state) DiskState[kv.Key] = kv.Value; }
            foreach (var grp in list.GroupBy(e => Mover.Drive(e.Dir)))
            {
                KeyValuePair<int, string> s;
                if (!state.TryGetValue(grp.Key, out s) || s.Key < 2) continue;
                Alert("sante-" + grp.Key, "Le disque " + grp.Key + " de tes serveurs va lâcher",
                    string.Join(", ", grp.Select(e => e.Name)) + " : déplace-" + (grp.Count() > 1 ? "les" : "le") + " sur un autre disque (page du serveur → Déplacer) avant de perdre le monde.");
            }
        }

        public static int DiskLevel(string dir, out string verdict)
        {
            verdict = null;
            lock (DiskState) { KeyValuePair<int, string> s; if (DiskState.TryGetValue(Mover.Drive(dir), out s)) { verdict = s.Value; return s.Key; } }
            return -1;
        }

        // ================================================================== mises à jour du jeu

        /// <summary>Lit la version (buildid) d'une branche dans la sortie de « app_info_print » de SteamCMD.</summary>
        public static string ParseBuild(string vdf, string branch)
        {
            if (string.IsNullOrEmpty(vdf)) return null;
            int b = vdf.IndexOf("\"branches\"", StringComparison.Ordinal);
            if (b < 0) return null;
            string name = string.IsNullOrWhiteSpace(branch) ? "public" : branch.Trim();
            var m = Regex.Match(vdf.Substring(b), "\"" + Regex.Escape(name) + "\"\\s*\\{[^{}]*?\"buildid\"\\s*\"(\\d+)\"", RegexOptions.Singleline);
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>Demande à SteamCMD la dernière version d'une appli (sans rien télécharger du jeu). Bloquant, 10 à 60 s.</summary>
        public static string SteamLatest(int appId, string branch)
        {
            string exe = Path.Combine(Servers.SteamCmdDir, "steamcmd.exe");
            if (!File.Exists(exe)) return null;
            for (int essai = 0; essai < 2; essai++)
            {
                var psi = new ProcessStartInfo(exe, "+login anonymous +app_info_update 1 +app_info_print " + appId + " +quit")
                { WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
                using (var p = Process.Start(psi))
                {
                    var outp = p.StandardOutput.ReadToEndAsync();
                    p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(120000)) { try { p.Kill(); } catch { } return null; }
                    var b = ParseBuild(outp.Result, branch);
                    if (b != null) return b;
                }
            }
            return null;
        }

        public static bool Newer(string latest, string have)
        {
            long a, b;
            if (latest == null || have == null) return false;
            if (long.TryParse(latest, out a) && long.TryParse(have, out b)) return a > b;
            return latest != have;
        }

        public static void CheckUpdates(List<ServerEntry> list)
        {
            foreach (var e in list)
            {
                if (!e.Installed) continue;
                var g = Catalog.Get(e.Game); if (g == null || g.Hidden) continue;
                var r = Servers.Rt(e.Id);
                if (r.State == ServerState.Installing || Servers.AnyInstalling) continue;
                string latest = null;
                try { latest = g.LatestVersion != null ? g.LatestVersion(e) : g.AppId > 0 ? SteamLatest(g.AppId, e.Branch) : null; } catch { }
                lock (Servers.Gate) e.LatestCheck = DateTime.Now;
                if (latest == null) continue;
                bool was = Newer(e.LatestBuild, e.Build);
                lock (Servers.Gate) e.LatestBuild = latest;
                Servers.Save();
                if (Newer(latest, e.Build) && !was)
                    Alert("maj-" + e.Id + "-" + latest, "Mise à jour de " + g.Name + " disponible",
                        e.Name + " n'est plus à jour : tes potes à jour ne pourront pas entrer. " + (r.Pids.Count > 0 ? "Arrête-le puis « Mettre à jour »." : "Clique « Mettre à jour » sur sa page.")
                        + (e.UpdateOnRestart && !string.IsNullOrEmpty(e.RestartAt) && g.AppId > 0 ? " (Ou attends le redémarrage de " + e.RestartAt + ", qui le met à jour.)" : ""));
            }
        }

        public static bool UpdateAvailable(ServerEntry e) { return e.Installed && Newer(e.LatestBuild, e.Build); }

        // ================================================================== suivi des ressources

        public static string StatsDir(ServerEntry e) { return Path.Combine(Servers.DataDir, "suivi", e.Id); }

        /// <summary>Une ligne par minute et par serveur qui tourne : heure, processeur, mémoire, joueurs.</summary>
        public static void Sample(ServerEntry e, Runtime r)
        {
            var now = DateTime.Now;
            lock (lastSample)
            {
                DateTime last;
                if (lastSample.TryGetValue(e.Id, out last) && (now - last).TotalSeconds < 58) return;
                lastSample[e.Id] = now;
            }
            if (r.Pids.Count == 0) return;
            try
            {
                var dir = StatsDir(e);
                Directory.CreateDirectory(dir);
                var pl = r.Players;
                string line = now.ToString("HH:mm", Inv) + "," + r.Cpu.ToString("0.0", Inv) + "," + (r.Ram / (double)(1L << 30)).ToString("0.00", Inv) + "," + (pl != null ? pl.Count : -1) + "\r\n";
                File.AppendAllText(Path.Combine(dir, now.ToString("yyyy-MM-dd") + ".csv"), line);
                // on garde 8 jours
                foreach (var f in Directory.GetFiles(dir, "????-??-??.csv"))
                {
                    DateTime d;
                    if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f), "yyyy-MM-dd", Inv, DateTimeStyles.None, out d) && d < now.Date.AddDays(-8))
                        try { File.Delete(f); } catch { }
                }
            }
            catch { }
        }

        /// <summary>Les relevés des dernières heures.</summary>
        public static List<StatPoint> Load(ServerEntry e, double hours)
        {
            var l = new List<StatPoint>();
            var from = DateTime.Now.AddHours(-hours);
            var dir = StatsDir(e);
            if (!Directory.Exists(dir)) return l;
            for (var day = from.Date; day <= DateTime.Today; day = day.AddDays(1))
            {
                var f = Path.Combine(dir, day.ToString("yyyy-MM-dd") + ".csv");
                if (!File.Exists(f)) continue;
                string[] lines;
                try { using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (var sr = new StreamReader(fs)) lines = sr.ReadToEnd().Split('\n'); } catch { continue; }
                foreach (var raw in lines)
                {
                    var p = raw.Trim().Split(',');
                    TimeSpan t; double c, ram; int pl;
                    if (p.Length < 4 || !TimeSpan.TryParseExact(p[0], "hh\\:mm", Inv, out t) || !double.TryParse(p[1], NumberStyles.Float, Inv, out c)
                        || !double.TryParse(p[2], NumberStyles.Float, Inv, out ram) || !int.TryParse(p[3], out pl)) continue;
                    var when = day + t;
                    if (when < from) continue;
                    l.Add(new StatPoint { When = when, Cpu = c, RamGo = ram, Players = pl });
                }
            }
            return l.OrderBy(x => x.When).ToList();
        }

        // ================================================================== PC saturé pendant une partie

        static PerformanceCounter cpuTotal;

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        class MemStatus { public uint Length = 64, Load; public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirt, AvailVirt, AvailExt; }
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([System.Runtime.InteropServices.In, System.Runtime.InteropServices.Out] MemStatus m);

        public static void CheckSaturation(List<ServerEntry> list)
        {
            var running = list.Where(e => Servers.Rt(e.Id).Pids.Count > 0).ToList();
            if (running.Count == 0) { satStreak = 0; return; }
            string game; int gpid;
            if (!MonPcApp.TempRecorder.FullscreenApp(out game, out gpid)) { satStreak = 0; return; }
            if (running.Any(e => Servers.Rt(e.Id).Pids.Contains(gpid))) { satStreak = 0; return; }
            if (cpuTotal == null) { cpuTotal = new PerformanceCounter("Processor", "% Processor Time", "_Total"); cpuTotal.NextValue(); return; }
            float cpu = cpuTotal.NextValue();
            var m = new MemStatus();
            bool memOk = GlobalMemoryStatusEx(m);
            double freePct = memOk && m.TotalPhys > 0 ? m.AvailPhys * 100.0 / m.TotalPhys : 100;
            bool sat = cpu >= 90 || freePct < 8;
            satStreak = sat ? satStreak + 1 : 0;
            if (satStreak < 3) return;   // 3 minutes de suite
            var top = running.OrderByDescending(e => Servers.Rt(e.Id).Cpu).First();
            var rt = Servers.Rt(top.Id);
            string why = cpu >= 90 ? "le processeur est à " + cpu.ToString("0") + " %" : "il ne reste que " + freePct.ToString("0") + " % de mémoire libre";
            Alert("sature-" + DateTime.Now.ToString("HH"), "Ton PC sature pendant ta partie",
                why + " depuis 3 minutes. " + top.Name + " prend " + rt.Cpu.ToString("0") + " % du processeur et " + Servers.Gb(rt.Ram) + " de mémoire : si ça rame, arrête un serveur dont personne ne se sert.");
            satStreak = 0;
        }
    }
}
