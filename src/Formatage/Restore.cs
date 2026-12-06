using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MyDashboard.FormatageApp
{
    /// <summary>« Après le formatage » : réinstaller les applis (winget), remettre les dossiers, les pilotes et le Wi-Fi.</summary>
    public static class Restore
    {
        /// <summary>État d'une appli à réinstaller.</summary>
        public class AppJob { public AppItem App; public bool On = true; public string State = ""; public int Tone; }   // Tone : 0 en attente, 1 en cours, 2 fait, 3 raté, 4 déjà là

        /// <summary>Applis de la sauvegarde déjà présentes sur ce PC (ids winget).</summary>
        public static HashSet<string> Installed()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try { foreach (var k in Backup.ListNames().Keys) set.Add(k); } catch { }
            return set;
        }

        public static string InstallArgs(AppItem a)
        {
            return "install --id \"" + a.Id + "\" --exact --source winget --silent --accept-package-agreements --accept-source-agreements --disable-interactivity";
        }

        /// <summary>Installe une appli ; renvoie null si c'est bon, sinon la raison.</summary>
        public static string Install(AppItem a, Func<bool> cancelled)
        {
            var psi = new ProcessStartInfo("winget", InstallArgs(a)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
            using (var p = Process.Start(psi))
            {
                var err = p.StandardError.ReadToEndAsync();
                var outp = p.StandardOutput.ReadToEndAsync();
                while (!p.WaitForExit(500)) if (cancelled()) { try { p.Kill(); } catch { } return "arrêté"; }
                var o = outp.Result + err.Result;
                if (p.ExitCode == 0) return null;
                if (Regex.IsMatch(o, "déjà installé|already installed", RegexOptions.IgnoreCase)) return null;
                var last = o.Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 3 && !x.All(c => c == '-' || c == '█' || c == '▒' || c == ' ')).LastOrDefault() ?? "";
                return "échec (code " + p.ExitCode + ")" + (last.Length > 0 ? " : " + (last.Length > 120 ? last.Substring(0, 120) + "…" : last) : "");
            }
        }

        /// <summary>Où remettre un dossier personnel sur ce PC (même clé qu'à la sauvegarde).</summary>
        public static string TargetOf(FolderItem f)
        {
            foreach (var c in Backup.PersonalFolders()) if (c.Key == f.Key) return c.Path;
            return f.Source;
        }
    }
}
