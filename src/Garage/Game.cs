using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace MyDashboard.GarageApp
{
    /// Tout ce qui concerne le dossier du jeu : où il est, ce qui est d'origine, lancement.
    public static class Game
    {
        // Fichiers d'origine à la racine de GTA V Legacy (Rockstar, Steam ou Epic)
        static readonly HashSet<string> VanillaRoot = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "GTA5.exe", "GTA5_BE.exe", "GTAVLanguageSelect.exe", "GTAVLauncher.exe", "PlayGTAV.exe", "uninstall.exe",
            "bink2w64.dll", "d3dcompiler_46.dll", "d3dcsx_46.dll", "GFSDK_ShadowLib.win64.dll", "GFSDK_TXAA.win64.dll",
            "GFSDK_TXAA_AlphaResolve.win64.dll", "GPUPerfAPIDX11-x64.dll", "NvPmApi.Core.win64.dll", "XCurl.dll",
            "fvad.dll", "libcurl.dll", "libtox.dll", "opus.dll", "opusenc.dll", "zlib1.dll", "index.bin", "title.rgl",
            "version.txt", "versioninfo.txt", "common.rpf", "commandline.txt",
            // Steam / Epic
            "steam_api64.dll", "installscript.vdf", "EOSSDK-Win64-Shipping.dll", "GTAVLauncher_Epic.exe",
        };
        static readonly HashSet<string> VanillaDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "BattlEye", "Redistributables", "update", "x64", "_CommonRedist", ".egstore" };
        static readonly Regex VanillaRpf = new Regex(@"^x64[a-z]\.rpf$", RegexOptions.IgnoreCase);
        static readonly Regex VanillaDlc = new Regex(@"^(mp|patch|sp)", RegexOptions.IgnoreCase);

        public static string Detect()
        {
            foreach (var key in new[] { @"SOFTWARE\WOW6432Node\Rockstar Games\Grand Theft Auto V", @"SOFTWARE\Rockstar Games\Grand Theft Auto V" })
            {
                try
                {
                    using (var k = Registry.LocalMachine.OpenSubKey(key))
                    {
                        var v = k == null ? null : k.GetValue("InstallFolder") as string;
                        if (IsGameDir(v)) return v.TrimEnd('\\');
                    }
                }
                catch { }
            }
            foreach (var p in new[] {
                @"C:\Program Files\Rockstar Games\Grand Theft Auto V Legacy", @"C:\Program Files\Rockstar Games\Grand Theft Auto V",
                @"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V Legacy", @"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V",
                @"C:\Program Files\Epic Games\GTAV" })
                if (IsGameDir(p)) return p;
            return null;
        }

        public static bool IsGameDir(string p)
        {
            return !string.IsNullOrEmpty(p) && File.Exists(Path.Combine(p, "GTA5.exe"));
        }

        /// Est-ce un fichier d'origine du jeu ? (chemin relatif)
        public static bool IsVanilla(string rel)
        {
            var parts = rel.Split('\\');
            if (parts.Length == 1) return VanillaRoot.Contains(parts[0]) || VanillaRpf.IsMatch(parts[0]);
            if (!VanillaDirs.Contains(parts[0])) return false;
            // dlcpacks ajoutés à la main dans update\x64\dlcpacks ou x64\dlcpacks
            for (int i = 0; i + 1 < parts.Length - 1; i++)
                if (parts[i].Equals("dlcpacks", StringComparison.OrdinalIgnoreCase) && !VanillaDlc.IsMatch(parts[i + 1]))
                    return false;
            return true;
        }

        /// Tous les fichiers du jeu qui ne sont pas d'origine.
        public static List<string> NonVanillaFiles(string game)
        {
            var res = new List<string>();
            foreach (var f in Directory.EnumerateFiles(game))
            {
                var rel = Path.GetFileName(f);
                if (!IsVanilla(rel)) res.Add(rel);
            }
            foreach (var d in Directory.EnumerateDirectories(game))
            {
                var name = Path.GetFileName(d);
                if (VanillaDirs.Contains(name))
                {
                    // seuls les dossiers dlcpacks peuvent cacher des ajouts
                    foreach (var dp in new[] { Path.Combine(d, "x64", "dlcpacks"), Path.Combine(d, "dlcpacks") })
                    {
                        if (!Directory.Exists(dp)) continue;
                        foreach (var pack in Directory.EnumerateDirectories(dp))
                            if (!VanillaDlc.IsMatch(Path.GetFileName(pack)))
                                res.AddRange(AllFiles(pack).Select(x => Rel(game, x)));
                    }
                    continue;
                }
                res.AddRange(AllFiles(d).Select(x => Rel(game, x)));
            }
            return res;
        }

        public static IEnumerable<string> AllFiles(string dir)
        {
            try { return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).ToList(); }
            catch { return new List<string>(); }
        }

        public static string Rel(string root, string full)
        {
            root = root.TrimEnd('\\') + "\\";
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full.Substring(root.Length) : full;
        }

        // ------------------------------------------------------------- détection des dépendances

        /// Ce qu'un fichier fournit (pour les dépendances automatiques).
        public static IEnumerable<string> ProvidesOf(string rel)
        {
            var n = Path.GetFileName(rel).ToLowerInvariant();
            if (n == "scripthookv.dll") yield return "shv";
            if (n == "dinput8.dll" && !rel.Contains("\\")) yield return "asi";
            if (n == "scripthookvdotnet.asi") yield return "shvdn";
            if (n.StartsWith("lemonui.shvdn3") && n.EndsWith(".dll")) yield return "lemonui";
            if (n == "openiv.asi") yield return "openiv";
            if (rel.StartsWith("mods\\", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".rpf")) yield return "file:" + rel.ToLowerInvariant();
        }

        /// Ce dont un fichier a besoin. On lit les noms de DLL importées directement dans le binaire.
        public static IEnumerable<string> RequiresOf(string rel, string fullPath)
        {
            var low = rel.ToLowerInvariant();
            var ext = Path.GetExtension(low);
            if (low.StartsWith("mods\\")) { yield return "openiv"; yield break; }
            if (ext == ".asi")
            {
                yield return "asi";
                if (low == "openiv.asi") yield break;
                var s = ReadAscii(fullPath);
                if (s.IndexOf("ScriptHookV.dll", StringComparison.OrdinalIgnoreCase) >= 0) yield return "shv";
                if (low == "scripthookvdotnet.asi") yield return "shv";
            }
            else if (low.StartsWith("scripts\\") && (ext == ".cs" || ext == ".vb")) yield return "shvdn";
            else if (ext == ".dll")
            {
                var s = ReadAscii(fullPath);
                if (s.IndexOf("ScriptHookVDotNet", StringComparison.Ordinal) >= 0 && !low.StartsWith("scripthookvdotnet")) yield return "shvdn";
                if (s.IndexOf("LemonUI", StringComparison.Ordinal) >= 0 && !Path.GetFileName(low).StartsWith("lemonui")) yield return "lemonui";
            }
        }

        static string ReadAscii(string path)
        {
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists || fi.Length > 64L * 1024 * 1024) return "";
                return Encoding.ASCII.GetString(File.ReadAllBytes(path));
            }
            catch { return ""; }
        }

        public static string NeedLabel(string key)
        {
            if (key.StartsWith("file:")) return System.IO.Path.GetFileName(key.Substring(5)) + " (dossier mods)";
            switch (key)
            {
                case "shv": return "Script Hook V";
                case "asi": return "ASI Loader";
                case "shvdn": return "ScriptHookVDotNet";
                case "lemonui": return "LemonUI";
                case "openiv": return "OpenIV.asi";
            }
            return key;
        }

        // ------------------------------------------------------------- lancement

        public static bool IsRunning()
        {
            try { return Process.GetProcessesByName("GTA5").Length > 0 || Process.GetProcessesByName("GTA5_BE").Length > 0; }
            catch { return false; }
        }

        public static void Launch(string game)
        {
            var exe = Path.Combine(game, "PlayGTAV.exe");
            if (!File.Exists(exe)) exe = Path.Combine(game, "GTAVLauncher.exe");
            Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = game, UseShellExecute = true });
        }

        /// Arguments de lancement qui coupent BattlEye (bloquants pour le mode en ligne).
        public static List<string> OnlineBlockers(string game)
        {
            var res = new List<string>();
            foreach (var f in new[] { "commandline.txt", "args.txt" })
            {
                var p = Path.Combine(game, f);
                if (!File.Exists(p)) continue;
                try
                {
                    var t = File.ReadAllText(p);
                    if (Regex.IsMatch(t, @"-no(battleye|BE)\b", RegexOptions.IgnoreCase)) res.Add(f);
                }
                catch { }
            }
            return res;
        }
    }
}
