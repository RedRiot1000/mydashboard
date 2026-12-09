using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace MyDashboard.PcAJourApp
{
    /// <summary>
    /// Copie des réseaux Wi-Fi enregistrés, faite avant de réinstaller une carte réseau (voir Installer, réparation de la carte).
    /// Ces fichiers contiennent les mots de passe Wi-Fi en clair : ils ne restent que le temps de la remise, et au pire jusqu'au
    /// prochain démarrage de MyDashboard, qui les remet une dernière fois puis les efface quoi qu'il arrive.
    /// </summary>
    public static class WifiKeep
    {
        public static string Dir { get { return Path.Combine(AppInfo.Dir, "wifi-a-remettre"); } }

        /// <summary>Efface une copie : contenu écrasé d'abord (mot de passe en clair), puis fichier supprimé.</summary>
        public static void Erase(string file)
        {
            try
            {
                long n = new FileInfo(file).Length;
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Write)) { fs.Write(new byte[n], 0, (int)n); fs.Flush(true); }
            }
            catch { }
            try { File.Delete(file); } catch { }
        }

        /// <summary>Nom du réseau écrit dans une copie (« Livebox-1234 »).</summary>
        public static string NameOf(string xml)
        {
            var m = Regex.Match(xml ?? "", @"<name>(.*?)</name>", RegexOptions.Singleline);
            return m.Success ? System.Net.WebUtility.HtmlDecode(m.Groups[1].Value).Trim() : "";
        }

        /// <summary>
        /// Remet les réseaux restés dans le dossier, puis efface toutes les copies, remises ou non.
        /// add reçoit le chemin d'un fichier et rend vrai si Windows a repris le réseau. Rend les noms des réseaux qui n'ont pas pu être remis.
        /// </summary>
        public static List<string> Finish(string dir, Func<string, bool> add)
        {
            var lost = new List<string>();
            if (!Directory.Exists(dir)) return lost;
            foreach (var f in Directory.GetFiles(dir, "*.xml"))
            {
                bool ok = false;
                string name = "";
                try { name = NameOf(File.ReadAllText(f)); ok = add(f); } catch { }
                if (!ok) lost.Add(name.Length > 0 ? name : Path.GetFileNameWithoutExtension(f));
                Erase(f);
            }
            try { if (Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir); } catch { }
            return lost;
        }

        static bool Netsh(string file)
        {
            // « user=current » : pas besoin des droits administrateur
            var psi = new ProcessStartInfo("netsh.exe", "wlan add profile filename=\"" + file + "\" user=current") { UseShellExecute = false, CreateNoWindow = true };
            using (var p = Process.Start(psi))
            {
                if (!p.WaitForExit(30000)) { try { p.Kill(); } catch { } return false; }
                return p.ExitCode == 0;
            }
        }

        /// <summary>Au démarrage de MyDashboard : s'il reste des copies (remise ratée, fenêtre fermée en route), dernier essai puis effacement.</summary>
        public static void Later()
        {
            if (!Directory.Exists(Dir)) return;
            Task.Run(() =>
            {
                try
                {
                    Thread.Sleep(20000);   // le temps que Windows retrouve la carte après le redémarrage
                    var lost = Finish(Dir, Netsh);
                    if (lost.Count == 0) return;
                    var text = "Après la réparation de la carte réseau, " + (lost.Count > 1 ? "ces réseaux Wi-Fi n'ont pas pu être remis" : "ce réseau Wi-Fi n'a pas pu être remis")
                        + " : " + string.Join(", ", lost) + ". Reconnecte-toi avec le mot de passe (Paramètres › Wi-Fi).";
                    var app = System.Windows.Application.Current;
                    if (app != null) app.Dispatcher.BeginInvoke(new Action(() => Alerts.Add("Wi-Fi à reconnecter", text, "pcajour")));
                }
                catch { }
            });
        }
    }
}
