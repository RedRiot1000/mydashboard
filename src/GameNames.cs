using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace MyDashboard
{
    /// <summary>
    /// Le vrai nom d'un jeu, le même dans tous les modules. Le nom du fichier .exe trompe souvent : « cs2 », « HalfSwordUE5-Win64-Shipping »,
    /// ou « start_protected_game », le lanceur de l'anti-triche Easy Anti-Cheat, commun à des dizaines de jeux.
    /// L'ordre : le nom donné par Steam au dossier du jeu, puis celui écrit dans le programme, puis le nom du fichier nettoyé.
    /// </summary>
    public static class GameNames
    {
        const string SteamMark = @"\steamapps\common\";

        static readonly HashSet<string> Launchers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "start_protected_game", "EasyAntiCheat_launcher", "EasyAntiCheat_EOS", "EasyAntiCheat", "EasyAntiCheat_EOS_Setup", "EasyAntiCheat_Setup", "EACLauncher", "eac_launcher", "BELauncher", "BEService", "BEService_x64",
        };

        // des noms écrits dans le programme par le moteur du jeu ou par l'anti-triche : ils ne disent rien du jeu
        static readonly string[] Vague = { "bootstrappackagedgame", "easy anti-cheat", "easyanticheat", "battleye", "unreal engine", "unrealengine", "openjdk", "java(tm)", "electron", "unity playback", "godot engine", "gamemaker", "love2d", "microsoft" };
        static readonly HashSet<string> Empty = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "game", "launcher", "application", "app", "client", "unity", "shipping", "my project", "product name", "default" };
        static readonly string[] Helpers = { "crash", "cefsubprocess", "webhelper", "setup", "redist", "uninstall", "subprocess", "service", "updater" };

        static readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "RustClient", "Rust" }, { "rust", "Rust" }, { "cs2", "Counter-Strike 2" }, { "sbox", "s&box" }, { "GTA5", "Grand Theft Auto V" }, { "ProjectZomboid64", "Project Zomboid" }, { "ProjectZomboid32", "Project Zomboid" },
        };

        static readonly object gate = new object();
        static readonly Dictionary<string, KeyValuePair<DateTime, string>> steam = new Dictionary<string, KeyValuePair<DateTime, string>>(StringComparer.OrdinalIgnoreCase);
        static Dictionary<string, string> learned;

        static string FilePath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MyDashboard", "noms-jeux.json"); } }

        static string Bare(string exe)
        {
            exe = (exe ?? "").Trim();
            return exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe.Substring(0, exe.Length - 4) : exe;
        }

        /// <summary>Le programme de l'anti-triche qui lance le jeu : il reste ouvert à côté du jeu, mais ce n'est pas le jeu.</summary>
        public static bool IsLauncher(string exe)
        {
            string e = Bare(exe);
            return Launchers.Contains(e) || e.EndsWith("_BE", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Nom sans ™ ni ®, ou null s'il ne dit rien du jeu.</summary>
        static string Good(string s)
        {
            s = (s ?? "").Replace("™", "").Replace("®", "").Replace("©", "").Trim();
            if (s.Length < 2 || s.Length > 60 || Empty.Contains(s) || s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || IsLauncher(s)) return null;
            string low = s.ToLowerInvariant();
            return Vague.Any(low.Contains) || low.Contains("win64-shipping") ? null : s;
        }

        static string Cut(string s) { return s.Length > 60 ? s.Substring(0, 60).Trim() : s; }

        /// <summary>Le nom que Steam donne au jeu rangé dans ce dossier (null : pas un jeu Steam).</summary>
        public static string SteamName(string path)
        {
            int i = path == null ? -1 : path.IndexOf(SteamMark, StringComparison.OrdinalIgnoreCase);
            if (i < 0) return null;
            string rest = path.Substring(i + SteamMark.Length);
            int j = rest.IndexOf('\\');
            if (j <= 0) return null;
            string folder = rest.Substring(0, j), apps = path.Substring(0, i) + @"\steamapps", key = apps + "|" + folder;
            lock (gate)
            {
                KeyValuePair<DateTime, string> c;
                if (steam.TryGetValue(key, out c) && (c.Value != null || (DateTime.UtcNow - c.Key).TotalMinutes < 10)) return c.Value;
            }
            string name = null;
            try
            {
                foreach (var f in Directory.GetFiles(apps, "appmanifest_*.acf"))
                {
                    string t;
                    using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var r = new StreamReader(fs, Encoding.UTF8)) t = r.ReadToEnd();
                    if (!string.Equals(Value(t, "installdir"), folder, StringComparison.OrdinalIgnoreCase)) continue;
                    name = (Value(t, "name") ?? "").Replace("™", "").Replace("®", "").Trim();
                    if (name.Length == 0) name = null;
                    break;
                }
            }
            catch { }
            if (name == null) name = folder;   // fiche illisible : le dossier porte presque toujours le nom du jeu
            else lock (gate) steam[key] = new KeyValuePair<DateTime, string>(DateTime.UtcNow, name);
            return Cut(name);
        }

        static string Value(string acf, string key)
        {
            var m = Regex.Match(acf, "\"" + key + "\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1") : null;
        }

        /// <summary>Le nom d'un jeu d'après son programme. « title » : le titre de sa fenêtre, en dernier recours.</summary>
        public static string Of(string path, string exe, string title = null, bool descriptionFirst = false)
        {
            exe = Bare(string.IsNullOrEmpty(exe) && path != null ? Path.GetFileName(path) : exe);
            string s = SteamName(path);
            if (s != null) return s;
            string known;
            if (Known.TryGetValue(exe, out known)) return known;
            string product = null, desc = null;
            if (!string.IsNullOrEmpty(path))
                try { var v = FileVersionInfo.GetVersionInfo(path); product = Good(v.ProductName); desc = Good(v.FileDescription); } catch { }
            return Cut((descriptionFirst ? desc ?? product : product ?? desc) ?? Good(title) ?? Canon(exe));
        }

        /// <summary>Un nom déjà enregistré (souvent celui du fichier), remis au propre.</summary>
        public static string Canon(string name)
        {
            string n = Bare(name), k;
            if (n.Length == 0) return name ?? "";
            if (IsLauncher(n)) return "Jeu avec anti-triche";
            if (Known.TryGetValue(n, out k)) return k;
            lock (gate) if (Learned().TryGetValue(n, out k) && !string.IsNullOrEmpty(k)) return k;
            return Regex.Replace(n, @"-(Win64|WinGDK|Win32)(-Shipping)?$", "", RegexOptions.IgnoreCase);
        }

        /// <summary>Dans une liste de programmes : le nom du jeu si c'en est un de Steam, sinon le texte donné. Les programmes annexes gardent le leur.</summary>
        public static string Label(string path, string fallback)
        {
            if (string.IsNullOrEmpty(path)) return fallback;
            string exe = Bare(Path.GetFileName(path)), s = SteamName(path);
            if (s == null) return fallback;
            if (IsLauncher(exe)) return s + " (anti-triche)";
            string low = exe.ToLowerInvariant();
            return Helpers.Any(low.Contains) ? fallback : s;
        }

        // ---------------------------------------------------------------- noms appris

        static Dictionary<string, string> Learned()
        {
            if (learned != null) return learned;
            Dictionary<string, string> d = null;
            try { d = Json.Load<Dictionary<string, string>>(FilePath); } catch { }
            learned = d == null ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) : new Dictionary<string, string>(d, StringComparer.OrdinalIgnoreCase);
            return learned;
        }

        /// <summary>Retient que ces anciens noms désignent ce jeu : les parties enregistrées avant restent dans la même liste que les nouvelles.</summary>
        public static void Learn(string path, string exe)
        {
            string name = SteamName(path);
            if (name == null || IsLauncher(exe)) return;
            var old = new List<string> { Bare(exe) };
            try { var v = FileVersionInfo.GetVersionInfo(path); old.Add(v.ProductName); old.Add(v.FileDescription); } catch { }
            old = old.Select(Good).Where(x => x != null).ToList();
            old.Add(new string(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray()).Trim());   // tel qu'il est écrit dans un nom de fichier
            old.AddRange(old.Where(x => x.Length > 40).Select(x => x.Substring(0, 40)).ToList());
            lock (gate)
            {
                var d = Learned();
                bool changed = false;
                foreach (var o in old)
                {
                    string had;
                    if (string.Equals(o, name, StringComparison.Ordinal) || (d.TryGetValue(o, out had) && had == name)) continue;
                    d[o] = name; changed = true;
                }
                if (changed) try { Json.Save(FilePath, d); } catch { }
            }
        }

        // ---------------------------------------------------------------- programmes

        /// <summary>Le vrai programme du jeu, quand on a désigné le lanceur Easy Anti-Cheat : il est écrit dans ses réglages.</summary>
        public static string RealExe(string path)
        {
            if (path == null || !IsLauncher(Path.GetFileName(path))) return path;
            try
            {
                string dir = Path.GetDirectoryName(path), file = Path.Combine(dir, "EasyAntiCheat", "Settings.json");
                if (!File.Exists(file)) return path;
                var m = Regex.Match(File.ReadAllText(file), "\"executable\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                if (!m.Success) return path;
                string real = Path.Combine(dir, Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1").Replace('/', '\\'));
                return File.Exists(real) ? real : path;
            }
            catch { return path; }
        }

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        /// <summary>Le chemin d'un programme ouvert. Marche aussi pour les jeux protégés, que MainModule refuse.</summary>
        public static string PathOf(int pid)
        {
            var h = OpenProcess(0x1000, false, pid);   // PROCESS_QUERY_LIMITED_INFORMATION
            if (h == IntPtr.Zero) return null;
            try { var sb = new StringBuilder(1024); int n = sb.Capacity; return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null; }
            finally { CloseHandle(h); }
        }
    }
}
