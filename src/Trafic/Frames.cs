using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using MyDashboard.MonPcApp;

namespace MyDashboard.TraficApp
{
    public class FrameRate { public int Pid; public string Name; public double Fps; }
    public class FrameSnapshot { public DateTime Time; public string Error; public List<FrameRate> Rates = new List<FrameRate>(); }

    /// <summary>
    /// Images par seconde des jeux DirectX (9 à 12). Windows signale lui-même chaque image affichée (ETW, fournisseurs Microsoft-Windows-DXGI
    /// et D3D9) ; le lecteur de « Trafic réseau », déjà en administrateur, ne fait que compter ces signaux.
    /// Rien n'entre dans le jeu : pas d'incrustation, pas de lecture de sa mémoire. Éteint tant que l'utilisateur ne l'allume pas.
    /// </summary>
    public static class Frames
    {
        public static string DataFile { get { return Path.Combine(Traffic.Dir, "images.json"); } }
        public static string PingFile { get { return Path.Combine(Traffic.Dir, "images.ping"); } }

        static FrameSnapshot last;
        static DateTime asked = DateTime.MinValue, checkedAt = DateTime.MinValue, started = DateTime.MinValue, since = DateTime.MinValue;
        static bool ready;
        static int busy;

        /// <summary>À appeler tant qu'un widget en a besoin : réveille le lecteur et relit ses mesures, en tâche de fond.</summary>
        public static void Want()
        {
            if (!Traffic.Settings.Frames || (DateTime.Now - asked).TotalSeconds < 0.9 || Interlocked.Exchange(ref busy, 1) == 1) return;
            if ((DateTime.Now - asked).TotalSeconds > 10) since = DateTime.Now;
            asked = DateTime.Now;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if ((DateTime.Now - checkedAt).TotalSeconds > 60) { ready = Traffic.TaskReady(); checkedAt = DateTime.Now; }
                    if (!ready) { last = null; return; }
                    Directory.CreateDirectory(Traffic.Dir);
                    File.WriteAllText(PingFile, DateTime.UtcNow.ToString("o"));
                    bool fresh = File.Exists(DataFile) && (DateTime.Now - File.GetLastWriteTime(DataFile)).TotalSeconds < 4;
                    if (!fresh)
                    {
                        last = null;
                        if ((DateTime.Now - started).TotalSeconds > 12) { started = DateTime.Now; Traffic.Wake(); }
                        return;
                    }
                    last = new JavaScriptSerializer().Deserialize<FrameSnapshot>(File.ReadAllText(DataFile, Encoding.UTF8));
                }
                catch { }   // fichier en cours d'écriture : la mesure d'avant reste une seconde de plus
                finally { Interlocked.Exchange(ref busy, 0); }
            });
        }

        /// <summary>La mesure du jeu : par le nom de son programme, sinon par son numéro. Moins de zéro s'il n'y en a pas.</summary>
        public static double Pick(FrameSnapshot s, string exe, int pid)
        {
            if (s == null || s.Rates == null) return -1;
            var r = string.IsNullOrEmpty(exe) ? null : s.Rates.Where(x => string.Equals(x.Name, exe, StringComparison.OrdinalIgnoreCase)).OrderByDescending(x => x.Fps).FirstOrDefault();
            if (r == null && pid > 0) r = s.Rates.FirstOrDefault(x => x.Pid == pid);
            return r == null ? -1 : r.Fps;
        }

        /// <summary>Les images par seconde du jeu suivi, sinon de la fenêtre plein écran au premier plan.</summary>
        public static double Now(string exe)
        {
            var s = last;
            if (s == null) return -1;
            double v = Pick(s, exe, 0);
            string label; int pid;
            if (v < 0 && TempRecorder.FullscreenApp(out label, out pid)) v = Pick(s, null, pid);
            return v;
        }

        /// <summary>Pourquoi rien ne s'affiche, en quelques mots, puis en détail.</summary>
        public static string[] Why()
        {
            if (!Traffic.Settings.Frames) return new[] { "à allumer", "Réglages de la Régie, onglet « Tableau » : allume « Compter les images par seconde »." };
            if (checkedAt == DateTime.MinValue) return new[] { "Images/s", "" };
            if (!ready) return new[] { "Trafic à activer", "Le compteur utilise le lecteur de « Trafic réseau » : ouvre ce module et active la surveillance." };
            if (last != null && !string.IsNullOrEmpty(last.Error)) return new[] { "en panne", last.Error };
            if (last == null && (DateTime.Now - since).TotalSeconds > 30) return new[] { "Trafic à réactiver", "Le lecteur ne répond pas. Après une mise à jour de MyDashboard, désactive puis réactive la surveillance dans « Trafic réseau »." };
            return new[] { "Images/s", "S'affiche pendant un jeu DirectX. Les jeux Vulkan ou OpenGL peuvent ne rien donner." };
        }
    }
}
