using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;

namespace MyDashboard.ServeursApp
{
    /// <summary>État de « Ménager le PC » et du compte à rebours, par serveur (pas enregistré).</summary>
    public class CareState
    {
        public DateTime? CountdownAt;        // arrêt / redémarrage prévu
        public DateTime CountdownFrom;
        public bool CountdownRestart, CountdownUpdate;
        public string CountdownWhy;
        public readonly HashSet<int> Said = new HashSet<int>();      // secondes avant la fin déjà annoncées
        public readonly Dictionary<int, string> Applied = new Dictionary<int, string>();   // pid → priorité|masque posés
        public DateTime? RamOverSince;
        public string UpdateTried;           // version pour laquelle la mise à jour automatique a déjà été tentée
        public readonly HashSet<string> Warned = new HashSet<string>();   // « jour|minutes » déjà annoncés (redémarrage quotidien)
    }

    /// <summary>Ménager le PC (priorité, cœurs, mémoire max), compte à rebours avant un arrêt et messages automatiques aux joueurs.</summary>
    public static class Care
    {
        static readonly Dictionary<string, CareState> states = new Dictionary<string, CareState>();
        public static CareState Of(string id)
        {
            lock (states) { CareState s; if (!states.TryGetValue(id, out s)) states[id] = s = new CareState(); return s; }
        }

        // ================================================================== messages

        /// <summary>Texte sans accents (certaines consoles de jeu les abîment).</summary>
        public static string Plain(string s)
        {
            var d = (s ?? "").Normalize(NormalizationForm.FormD);
            var b = new StringBuilder();
            foreach (var c in d) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(c);
            return b.ToString().Replace('’', '\'').Replace(' ', ' ').Replace(' ', ' ').Replace("« ", "\"").Replace(" »", "\"").Replace("«", "\"").Replace("»", "\"");
        }

        public static bool CanSay(ServerEntry e)
        {
            var g = Catalog.Get(e.Game);
            return g != null && g.SayCommand != null && g.Rcon != RconKind.None;
        }

        public static void Say(ServerEntry e, string text) { Maintenance.Say(e, Plain(text)); }

        public static string Delay(int seconds)
        {
            if (seconds >= 60) { int m = seconds / 60; return m + (m > 1 ? " minutes" : " minute"); }
            return seconds + " secondes";
        }

        // ================================================================== compte à rebours

        static readonly int[] marks = { 900, 600, 300, 240, 180, 120, 60, 30, 10 };

        /// <summary>Prévoit un arrêt (ou un redémarrage) dans N minutes, en prévenant les joueurs régulièrement.</summary>
        public static void Countdown(ServerEntry e, int minutes, bool restart, bool update, string why)
        {
            var s = Of(e.Id);
            s.CountdownFrom = DateTime.Now;
            s.CountdownAt = DateTime.Now.AddMinutes(minutes);
            s.CountdownRestart = restart; s.CountdownUpdate = update; s.CountdownWhy = why;
            s.Said.Clear();
            var r = Servers.Rt(e.Id);
            r.Message = (restart ? "Redémarrage" : "Arrêt") + " prévu à " + s.CountdownAt.Value.ToString("HH:mm") + (why != null ? " (" + why + ")" : "") + " : les joueurs sont prévenus.";
            r.MessageBad = false;
        }

        public static void Cancel(ServerEntry e)
        {
            var s = Of(e.Id);
            if (s.CountdownAt == null) return;
            s.CountdownAt = null;
            if (CanSay(e)) Say(e, (s.CountdownRestart ? "Redemarrage" : "Arret") + " annule.");
            var r = Servers.Rt(e.Id);
            r.Message = (s.CountdownRestart ? "Redémarrage" : "Arrêt") + " prévu annulé."; r.MessageBad = false;
        }

        static void RunCountdown(ServerEntry e, Runtime r, CareState s)
        {
            int left = (int)Math.Ceiling((s.CountdownAt.Value - DateTime.Now).TotalSeconds);
            int total = (int)Math.Round((s.CountdownAt.Value - s.CountdownFrom).TotalSeconds);
            if (left > 0)
            {
                if (!CanSay(e)) return;
                foreach (var m in marks)
                {
                    if (m > total + 5 || left > m || s.Said.Contains(m)) continue;
                    // une seule annonce par passage : la plus proche
                    foreach (var mm in marks) if (mm >= m) s.Said.Add(mm);
                    string what = s.CountdownUpdate ? "Mise a jour du serveur" : s.CountdownRestart ? "Redemarrage du serveur" : "Arret du serveur";
                    Say(e, what + " dans " + Delay(Math.Max(left, 1) >= 60 ? (int)Math.Round(left / 60.0) * 60 : left) + (s.CountdownRestart ? ", reconnectez-vous juste apres." : "."));
                    break;
                }
                return;
            }
            // c'est l'heure
            bool restart = s.CountdownRestart, update = s.CountdownUpdate; string why = s.CountdownWhy;
            s.CountdownAt = null;
            r.Maintaining = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    Servers.Stop(e);
                    if (!restart) { r.Message = "Arrêté à " + DateTime.Now.ToString("HH:mm") + " comme prévu" + (why != null ? " (" + why + ")" : "") + "."; r.MessageBad = false; return; }
                    string upd = null;
                    if (update) upd = Servers.Install(e, line => { });
                    string err = Servers.StartAgain(e);
                    r.Message = err != null ? "Le serveur n'a pas pu repartir (" + err + ")."
                        : "Redémarré à " + DateTime.Now.ToString("HH:mm") + (why != null ? " (" + why + ")" : "") + (update ? (upd == null ? ", à jour (version " + e.Build + ")" : ", mais la mise à jour a raté : " + upd) : "") + ".";
                    r.MessageBad = err != null || upd != null;
                    if (err != null) Servers.Warn(e.Name + " pas reparti", r.Message);
                }
                catch (Exception ex) { r.Message = "Arrêt prévu : " + ex.Message; r.MessageBad = true; }
                finally { r.Maintaining = false; }
            });
        }

        // ================================================================== ménager le PC

        static DateTime fsAt; static int fsPid = -1; static bool fsOn;

        /// <summary>Un jeu en plein écran (pas un serveur) ? Regardé au plus toutes les 10 s.</summary>
        static bool Gaming(Runtime r)
        {
            if ((DateTime.Now - fsAt).TotalSeconds >= 10)
            {
                fsAt = DateTime.Now;
                string game; int pid;
                try { fsOn = MonPcApp.TempRecorder.FullscreenApp(out game, out pid); fsPid = pid; } catch { fsOn = false; }
            }
            return fsOn && !r.Pids.Contains(fsPid);
        }

        public static long Mask(int cores, int count)
        {
            long full = count >= 63 ? long.MaxValue : (1L << count) - 1;
            if (cores <= 0 || cores >= count) return full;
            return full & ~((1L << cores) - 1);
        }

        /// <summary>Priorité et cœurs des programmes du serveur (posés seulement s'ils changent).</summary>
        public static void Apply(ServerEntry e, Runtime r, IEnumerable<Process> procs)
        {
            var s = Of(e.Id);
            string prio = e.Priority ?? "normal";
            bool low = prio == "basse" || prio == "jeu" && Gaming(r);
            long mask = Mask(e.CoresLeft, Environment.ProcessorCount);
            string want = (low ? "B" : "N") + "|" + mask;
            var seen = new HashSet<int>();
            foreach (var p in procs)
            {
                int pid; try { pid = p.Id; } catch { continue; }
                seen.Add(pid);
                string was;
                if (!s.Applied.TryGetValue(pid, out was)) was = "N|" + Mask(0, Environment.ProcessorCount);   // ce que Windows donne au départ
                if (was == want) continue;
                try
                {
                    p.PriorityClass = low ? ProcessPriorityClass.BelowNormal : ProcessPriorityClass.Normal;
                    p.ProcessorAffinity = new IntPtr(mask);
                }
                catch { }
                s.Applied[pid] = want;
            }
            foreach (var old in s.Applied.Keys.Where(k => !seen.Contains(k)).ToList()) s.Applied.Remove(old);
        }

        // ================================================================== à chaque tour (serveur qui tourne)

        public static void Tick(ServerEntry e, Runtime r, IEnumerable<Process> procs)
        {
            var s = Of(e.Id);
            Apply(e, r, procs);
            if (r.Stopping || r.Maintaining) return;
            if (s.CountdownAt != null) { RunCountdown(e, r, s); return; }
            if (r.State != ServerState.Online) return;
            var now = DateTime.Now;
            bool anyone = r.Players != null && r.Players.Count > 0 || r.LogPlayers != null && r.LogPlayers.Count > 0;

            // mémoire au-dessus de la limite pendant 2 minutes : redémarrage (prévenu 5 min avant s'il y a du monde)
            if (e.RamLimitGo > 0 && r.Ram > e.RamLimitGo * 1024L * 1024 * 1024)
            {
                if (s.RamOverSince == null) s.RamOverSince = now;
                else if ((now - s.RamOverSince.Value).TotalMinutes >= 2)
                {
                    s.RamOverSince = null;
                    string why = "mémoire au-dessus de " + e.RamLimitGo + " Go";
                    Countdown(e, anyone && CanSay(e) ? 5 : 0, true, false, why);
                    Servers.Warn(e.Name + " : trop de mémoire", "Il prenait plus de " + e.RamLimitGo + " Go depuis 2 minutes : redémarrage " + (anyone && CanSay(e) ? "dans 5 minutes, joueurs prévenus." : "maintenant."));
                    return;
                }
            }
            else s.RamOverSince = null;

            // mise à jour du jeu sortie : on prévient et on redémarre pour la faire
            if (e.SayUpdate && Watch.UpdateAvailable(e) && s.UpdateTried != e.LatestBuild)
            {
                s.UpdateTried = e.LatestBuild;
                Countdown(e, anyone && CanSay(e) ? 15 : 0, true, true, "mise à jour du jeu");
                return;
            }

            // messages répétés
            if (CanSay(e) && e.Announces != null)
                foreach (var a in e.Announces)
                {
                    if (string.IsNullOrWhiteSpace(a.Text) || a.Every <= 0) continue;
                    if (a.Last == null || a.Last > now) { a.Last = now; continue; }
                    if ((now - a.Last.Value).TotalMinutes < a.Every) continue;
                    a.Last = now;
                    if (anyone) Say(e, a.Text);
                }
        }

        /// <summary>Le serveur s'est arrêté : plus de compte à rebours ni de priorité à suivre.</summary>
        public static void Stopped(ServerEntry e)
        {
            var s = Of(e.Id);
            s.CountdownAt = null; s.Applied.Clear(); s.RamOverSince = null;
        }

        /// <summary>Annonces avant le redémarrage quotidien (minutes choisies par Scotty).</summary>
        public static void DailyWarnings(ServerEntry e, double before, string today)
        {
            if (before <= 0 || !CanSay(e)) return;
            var s = Of(e.Id);
            var list = (e.WarnBefore ?? new List<int>()).Where(m => m > 0).OrderByDescending(m => m).ToList();
            foreach (var m in list)
            {
                if (before > m) continue;
                string key = today + "|" + m;
                if (s.Warned.Contains(key)) continue;
                foreach (var mm in list.Where(x => x >= m)) s.Warned.Add(today + "|" + mm);
                Say(e, "Redemarrage du serveur dans " + Delay((int)Math.Max(1, Math.Round(before)) * 60) + ", reconnectez-vous juste apres.");
                break;
            }
        }
    }
}
