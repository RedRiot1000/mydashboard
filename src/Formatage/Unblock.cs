using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace MyDashboard.FormatageApp
{
    /// <summary>
    /// Débloquer un lecteur que Formatage refuse :
    /// - MyDashboard est dessus → il se recopie sur C: (dans le dossier des programmes de l'utilisateur) et s'y relance ;
    /// - Windows y garde sa mémoire virtuelle → on la remet sur le lecteur de Windows (administrateur, puis redémarrage).
    /// Le lecteur de Windows, lui, ne se formate pas depuis Windows : la page propose « Réinitialiser ce PC » ou la clé USB.
    /// </summary>
    public static class Unblock
    {
        public const string OpenFormatFlag = "--formatage-formater";

        // ================================================================ MyDashboard sur C:

        /// <summary>Le nouvel emplacement de MyDashboard sur le lecteur de Windows.</summary>
        public static string HomeExe
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "MyDashboard", "MyDashboard.exe"); }
        }

        /// <summary>
        /// Copie MyDashboard sur C:, fait pointer les raccourcis (bureau, menu Démarrer) vers la copie, et renvoie son chemin.
        /// Le lancement avec Windows suit tout seul (il est réécrit au démarrage si l'exe a changé de place).
        /// </summary>
        public static string CopyHome(out int shortcuts)
        {
            shortcuts = 0;
            var old = Updater.ExePath;
            var dst = HomeExe;
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(old, dst, true);
            foreach (var dir in new[] {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.StartMenu) })
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                IEnumerable<string> files;
                try { files = Directory.EnumerateFiles(dir, "*.lnk", dir.EndsWith("Desktop", StringComparison.OrdinalIgnoreCase) ? SearchOption.TopDirectoryOnly : SearchOption.AllDirectories).ToList(); }
                catch { continue; }
                foreach (var f in files)
                    try
                    {
                        dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                        dynamic lnk = sh.CreateShortcut(f);
                        string target = lnk.TargetPath;
                        if (!string.Equals(target, old, StringComparison.OrdinalIgnoreCase)) continue;
                        lnk.TargetPath = dst;
                        lnk.WorkingDirectory = Path.GetDirectoryName(dst);
                        lnk.IconLocation = dst + ",0";
                        lnk.Save();
                        shortcuts++;
                    }
                    catch { }
            }
            return dst;
        }

        // ================================================================ mémoire virtuelle

        const string MemKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";

        /// <summary>Les fichiers d'échange réglés (ce qui s'appliquera au prochain démarrage), ex. « D:\pagefile.sys 0 0 ».</summary>
        public static List<string> PagingFiles()
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(MemKey))
                {
                    var v = k == null ? null : k.GetValue("PagingFiles") as string[];
                    return v == null ? new List<string>() : v.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
                }
            }
            catch { return new List<string>(); }
        }

        /// <summary>Le déplacement est fait mais pas encore appliqué : Windows l'utilise encore jusqu'au redémarrage.</summary>
        public static bool PagefileMovePending(string letter)
        {
            var l = PagingFiles();
            if (l.Count == 0) return false;
            return !l.Any(x => OnLetter(x, letter));
        }

        static bool OnLetter(string entry, string letter)
        {
            var e = entry.Trim();
            if (e.StartsWith("?:", StringComparison.Ordinal)) return false;   // « tous les lecteurs, gérés par Windows »
            return e.StartsWith(letter.TrimEnd(':') + ":", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Calcule la nouvelle liste : sans le lecteur donné ; s'il ne reste rien, un fichier géré par Windows sur le lecteur de Windows.
        /// </summary>
        public static string[] WithoutLetter(IEnumerable<string> current, string letter, string systemLetter)
        {
            var keep = current.Where(x => !OnLetter(x, letter)).ToList();
            if (keep.Count == 0 || keep.All(x => x.Trim().Length == 0)) keep = new List<string> { systemLetter.TrimEnd(':') + @":\pagefile.sys 0 0" };
            return keep.ToArray();
        }

        /// <summary>(administrateur) Retire la mémoire virtuelle du lecteur ; appliqué au prochain démarrage.</summary>
        public static void MovePagefile(AdminTask t, Action<string, double> step)
        {
            step("Réglage de la mémoire virtuelle…", -1);
            using (var k = Registry.LocalMachine.OpenSubKey(MemKey, true))
            {
                if (k == null) throw new Exception("réglage de la mémoire virtuelle introuvable");
                var cur = k.GetValue("PagingFiles") as string[] ?? new string[0];
                var nw = WithoutLetter(cur, t.Letter, Disks.SystemLetter);
                k.SetValue("PagingFiles", nw, RegistryValueKind.MultiString);
            }
            // (si Windows gère tout seul la mémoire virtuelle, il la met sur son propre lecteur : rien d'autre à changer)
            step("Fait : redémarre le PC pour l'appliquer.", 1);
        }

        // ================================================================ Windows

        /// <summary>Ouvre « Réinitialiser ce PC » dans les Paramètres de Windows.</summary>
        public static void OpenReset()
        {
            try { Process.Start("ms-settings:recovery"); } catch { }
        }
    }
}
