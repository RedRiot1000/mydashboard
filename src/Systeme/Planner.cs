using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace MyDashboard.SystemeApp
{
    public enum PowerAction { Shutdown, Restart, Sleep, Hibernate }
    public enum Trigger { Delay, AtTime, NetworkCalm, ProcessGone }

    /// <summary>Ce qui est programmé (une seule chose à la fois).</summary>
    public class Plan
    {
        public PowerAction Action = PowerAction.Shutdown;
        public Trigger Trigger = Trigger.Delay;
        public DateTime Armed, Due;                 // Due : pour Delay et AtTime
        public string ProcessName, ProcessLabel;    // ProcessGone
        public double CalmKBps = 150;               // NetworkCalm : sous ce débit…
        public int CalmMinutes = 5;                 // … pendant ce temps
        public bool Force;                          // fermer les programmes sans attendre (pour éteindre / redémarrer)
    }

    /// <summary>Programmateur d'extinction : surveille la condition, puis laisse 60 s pour annuler avant d'agir.</summary>
    public static class Planner
    {
        public static Plan Current;                 // null = rien de programmé
        public static DateTime? CalmSince;          // depuis quand le réseau est calme
        public static double LastKBps;              // dernier débit reçu mesuré
        public static bool ProcessSeen;             // le programme a bien été vu tourner

        public static string ActionName(PowerAction a, bool infinitive = true)
        {
            switch (a)
            {
                case PowerAction.Restart: return infinitive ? "Redémarrer" : "redémarrage";
                case PowerAction.Sleep: return infinitive ? "Mettre en veille" : "mise en veille";
                case PowerAction.Hibernate: return infinitive ? "Mettre en veille prolongée" : "veille prolongée";
                default: return infinitive ? "Éteindre" : "extinction";
            }
        }

        /// <summary>Phrase courte : « Extinction à 23:30 », « Redémarrage quand Steam se ferme »…</summary>
        public static string Describe(Plan p, DateTime now)
        {
            var a = ActionName(p.Action, false);
            a = char.ToUpper(a[0]) + a.Substring(1);
            switch (p.Trigger)
            {
                case Trigger.Delay:
                case Trigger.AtTime:
                    var left = p.Due - now;
                    return a + " à " + p.Due.ToString("HH:mm") + (p.Due.Date != now.Date ? " (demain)" : "") + " · dans " + Left(left);
                case Trigger.NetworkCalm:
                    return a + " quand les téléchargements sont finis";
                default:
                    return a + " quand « " + (p.ProcessLabel ?? p.ProcessName) + " » se ferme";
            }
        }

        public static string Left(TimeSpan t)
        {
            if (t.TotalSeconds < 0) t = TimeSpan.Zero;
            if (t.TotalHours >= 1) return (int)t.TotalHours + " h " + t.Minutes.ToString("00");
            if (t.TotalMinutes >= 1) return (int)Math.Ceiling(t.TotalSeconds / 60) + " min";
            return (int)t.TotalSeconds + " s";
        }

        /// <summary>Prochaine fois qu'il sera cette heure-là (aujourd'hui ou demain).</summary>
        public static DateTime NextAt(int h, int m, DateTime now)
        {
            var d = now.Date.AddHours(h).AddMinutes(m);
            return d <= now.AddSeconds(30) ? d.AddDays(1) : d;
        }

        public static bool ParseTime(string s, out int h, out int m)
        {
            h = m = 0;
            s = (s ?? "").Trim().ToLowerInvariant().Replace("h", ":").Replace(".", ":");
            var parts = s.Split(':');
            if (parts.Length == 1 && parts[0].Length > 0) return int.TryParse(parts[0], out h) && h >= 0 && h < 24;
            if (parts.Length != 2) return false;
            if (!int.TryParse(parts[0], out h)) return false;
            if (parts[1].Length == 0) m = 0; else if (!int.TryParse(parts[1], out m)) return false;
            return h >= 0 && h < 24 && m >= 0 && m < 60;
        }

        /// <summary>
        /// La condition est-elle remplie ? Appelée toutes les secondes. kbps : débit reçu actuel ; running : le programme tourne-t-il ?
        /// </summary>
        public static bool IsDue(Plan p, DateTime now, double kbps, bool running)
        {
            switch (p.Trigger)
            {
                case Trigger.Delay:
                case Trigger.AtTime:
                    return now >= p.Due;
                case Trigger.NetworkCalm:
                    LastKBps = kbps;
                    if (kbps >= p.CalmKBps) { CalmSince = null; return false; }
                    if (CalmSince == null) CalmSince = now;
                    return (now - CalmSince.Value).TotalMinutes >= p.CalmMinutes;
                default:
                    if (running) { ProcessSeen = true; return false; }
                    return ProcessSeen;   // fermé après avoir été vu (pas s'il n'a jamais tourné)
            }
        }

        public static void Arm(Plan p)
        {
            p.Armed = DateTime.Now;
            CalmSince = null; ProcessSeen = false; LastKBps = 0;
            Current = p;
        }

        public static void Disarm() { Current = null; CalmSince = null; }

        // ================================================================== mesures

        static long lastBytes = -1;
        static DateTime lastAt;

        /// <summary>Débit reçu sur toutes les cartes réseau (Ko/s), depuis l'appel précédent.</summary>
        public static double DownloadKBps()
        {
            long total = 0;
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    try { total += ni.GetIPv4Statistics().BytesReceived; } catch { }
                }
            }
            catch { return 0; }
            var now = DateTime.Now;
            double r = 0;
            if (lastBytes >= 0 && total >= lastBytes) { var s = (now - lastAt).TotalSeconds; if (s > 0.2) r = (total - lastBytes) / 1024.0 / s; }
            lastBytes = total; lastAt = now;
            return r;
        }

        public static bool Running(string processName)
        {
            if (string.IsNullOrEmpty(processName)) return false;
            var ps = Process.GetProcessesByName(processName);
            foreach (var p in ps) p.Dispose();
            return ps.Length > 0;
        }

        /// <summary>Programmes avec une fenêtre (pour « quand ce programme se ferme ») : nom du processus, libellé.</summary>
        public static List<string[]> WindowedPrograms()
        {
            var l = new List<string[]>();
            var self = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == self || p.MainWindowHandle == IntPtr.Zero || string.IsNullOrWhiteSpace(p.MainWindowTitle)) continue;
                    string label = p.ProcessName;
                    try { var d = p.MainModule.FileVersionInfo.FileDescription; if (!string.IsNullOrWhiteSpace(d)) label = d.Trim(); } catch { }
                    if (string.Equals(p.ProcessName, "explorer", StringComparison.OrdinalIgnoreCase) || string.Equals(p.ProcessName, "TextInputHost", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!l.Any(x => string.Equals(x[0], p.ProcessName, StringComparison.OrdinalIgnoreCase))) l.Add(new[] { p.ProcessName, label, p.MainWindowTitle });
                }
                catch { }
                finally { p.Dispose(); }
            }
            return l.OrderBy(x => x[1], StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        // ================================================================== agir

        [DllImport("powrprof.dll", SetLastError = true)] static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);
        [DllImport("powrprof.dll")] static extern bool IsPwrHibernateAllowed();

        public static bool HibernateAvailable { get { try { return IsPwrHibernateAllowed(); } catch { return false; } } }

        /// <summary>Ligne de commande utilisée pour éteindre / redémarrer (pour les tests).</summary>
        public static string ShutdownArgs(PowerAction a, bool force)
        {
            return (a == PowerAction.Restart ? "/r" : "/s") + " /t 0" + (force ? " /f" : "");
        }

        /// <summary>Fait l'action pour de bon. Renvoie null si c'est lancé, sinon la raison.</summary>
        public static string Execute(PowerAction a, bool force)
        {
            try
            {
                if (a == PowerAction.Sleep || a == PowerAction.Hibernate)
                    return SetSuspendState(a == PowerAction.Hibernate, false, false) ? null : "Windows a refusé (code " + Marshal.GetLastWin32Error() + ")";
                var psi = new ProcessStartInfo(Environment.ExpandEnvironmentVariables(@"%SystemRoot%\System32\shutdown.exe"), ShutdownArgs(a, force)) { UseShellExecute = false, CreateNoWindow = true };
                using (var p = Process.Start(psi)) { p.WaitForExit(10000); return p.ExitCode == 0 ? null : "shutdown.exe a répondu " + p.ExitCode; }
            }
            catch (Exception ex) { return ex.Message; }
        }
    }
}
