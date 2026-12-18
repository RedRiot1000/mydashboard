using System;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace MyDashboard
{
    /// <summary>Légèreté : rangé près de l'horloge (ou réduit), MyDashboard rend à Windows la mémoire dont il n'a pas besoin.
    /// Rien n'est perdu : Windows la redonne dès qu'une page s'ouvre (un court instant de plus à la réouverture).</summary>
    public static class Light
    {
        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);

        public const int AfterSeconds = 30;
        static DispatcherTimer timer;
        static Shell shell;
        public static DateTime LastTrim = DateTime.MinValue;

        public static void Attach(Shell s)
        {
            shell = s;
            if (s.Still) return;
            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(AfterSeconds) };
            timer.Tick += (a, b) =>
            {
                timer.Interval = TimeSpan.FromMinutes(10);   // ensuite, de temps en temps tant qu'il reste rangé
                if (!Away(shell)) { timer.Stop(); return; }
                // la Régie affichée sur l'écran 2 reste vive : on n'y touche pas
                var regie = shell.Find("regie") as RegieApp.RegieModule;
                if (regie != null && regie.Built && regie.OnScreen) return;
                Trim();
            };
            s.IsVisibleChanged += (a, b) => Watch();
            s.StateChanged += (a, b) => Watch();
            Watch();
        }

        /// <summary>Rangé près de l'horloge ou réduit dans la barre des tâches.</summary>
        public static bool Away(Window w) { return !w.IsVisible || w.WindowState == WindowState.Minimized; }

        static void Watch()
        {
            if (timer == null) return;
            timer.Stop();
            if (Away(shell)) { timer.Interval = TimeSpan.FromSeconds(AfterSeconds); timer.Start(); }
        }

        /// <summary>Range la mémoire inutilisée et la rend à Windows. Renvoie la mémoire avant et après, en Mo.</summary>
        public static Tuple<long, long> Trim()
        {
            long before = Mine();
            try
            {
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                using (var p = Process.GetCurrentProcess()) SetProcessWorkingSetSize(p.Handle, (IntPtr)(-1), (IntPtr)(-1));
            }
            catch { }
            LastTrim = DateTime.Now;
            return Tuple.Create(before, Mine());
        }

        /// <summary>Mémoire de MyDashboard comme la montre le Gestionnaire des tâches (Mo).</summary>
        public static long Mine()
        {
            try { using (var p = Process.GetCurrentProcess()) { p.Refresh(); return p.WorkingSet64 / (1024 * 1024); } } catch { return -1; }
        }

        /// <summary>Processeur moyen depuis le lancement, en % du PC entier.</summary>
        public static double CpuAverage()
        {
            try
            {
                using (var p = Process.GetCurrentProcess())
                {
                    double up = (DateTime.Now - p.StartTime).TotalSeconds;
                    return up <= 1 ? 0 : p.TotalProcessorTime.TotalSeconds / up / Environment.ProcessorCount * 100;
                }
            }
            catch { return -1; }
        }

        /// <summary>Les programmes lancés par MyDashboard (ffmpeg du tampon de clips, assistants…) : nom et mémoire en Mo.</summary>
        public static System.Collections.Generic.List<Tuple<string, long>> Children()
        {
            var res = new System.Collections.Generic.List<Tuple<string, long>>();
            try
            {
                int me; using (var p = Process.GetCurrentProcess()) me = p.Id;
                using (var q = new ManagementObjectSearcher("SELECT Name, WorkingSetSize FROM Win32_Process WHERE ParentProcessId=" + me))
                    foreach (ManagementObject o in q.Get())
                        res.Add(Tuple.Create(((o["Name"] ?? "").ToString()), Convert.ToInt64(o["WorkingSetSize"] ?? 0L) / (1024 * 1024)));
            }
            catch { }
            return res;
        }
    }
}
