using System;
using System.IO;

namespace MyDashboard
{
    /// <summary>Chemin complet des programmes de Windows (netsh, schtasks, powershell…). Lancé par son seul nom,
    /// un programme est d'abord cherché à côté de MyDashboard.exe, dans un dossier que n'importe quel programme
    /// peut modifier : en administrateur, ce serait une porte d'entrée.</summary>
    public static class SysExe
    {
        public static string Of(string exe)
        {
            try
            {
                if (string.IsNullOrEmpty(exe) || exe.IndexOf('\\') >= 0 || exe.IndexOf('/') >= 0 || exe.IndexOf(':') >= 0) return exe;
                string name = exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe : exe + ".exe";
                string sys = Environment.SystemDirectory;
                foreach (var dir in new[] { sys, Path.Combine(sys, "WindowsPowerShell", "v1.0"), Path.Combine(sys, "wbem") })
                {
                    string full = Path.Combine(dir, name);
                    if (File.Exists(full)) return full;
                }
            }
            catch { }
            return exe;   // pas un programme de Windows (winget…) : comme avant
        }
    }
}
