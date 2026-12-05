using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace MyDashboard.PcAJourApp
{
    public enum StartSource { RunUser, RunMachine, RunMachine32, FolderUser, FolderCommon, Store }
    public enum StartAdvice { Keep, Optional, Unknown }

    public class StartupEntry
    {
        public string Name, Command, Target, Publisher, Description;
        public StartSource Source;
        public bool Enabled, Missing;
        public StartAdvice Advice;
        public string AdviceText;
        public string ValueName;       // nom de la valeur Run, du raccourci, ou chemin de la tâche du Store
        public bool NeedsAdmin { get { return Source == StartSource.RunMachine || Source == StartSource.RunMachine32 || Source == StartSource.FolderCommon; } }
        public string Key { get { return Source + "|" + ValueName; } }
        public string Where
        {
            get
            {
                switch (Source)
                {
                    case StartSource.RunUser: return "Registre (ton compte)";
                    case StartSource.RunMachine: case StartSource.RunMachine32: return "Registre (tous les comptes)";
                    case StartSource.FolderUser: return "Dossier Démarrage";
                    case StartSource.FolderCommon: return "Dossier Démarrage (tous)";
                    default: return "Appli du Microsoft Store";
                }
            }
        }
    }

    /// <summary>Programmes lancés avec Windows. On ne supprime rien : on coche / décoche comme le Gestionnaire des tâches
    /// (valeurs « StartupApproved »), et pour les applis du Store la valeur State de leur tâche de démarrage.</summary>
    public static class Startup
    {
        const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Run32Path = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
        const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
        const string StoreTasks = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";

        public static string ApprovedKey(StartSource s)
        {
            switch (s)
            {
                case StartSource.RunUser: case StartSource.RunMachine: return Approved + "Run";
                case StartSource.RunMachine32: return Approved + "Run32";
                case StartSource.FolderUser: case StartSource.FolderCommon: return Approved + "StartupFolder";
            }
            return null;
        }

        static RegistryKey Hive(StartSource s) { return s == StartSource.RunUser || s == StartSource.FolderUser || s == StartSource.Store ? Registry.CurrentUser : Registry.LocalMachine; }

        // =============================================================== lecture

        public static List<StartupEntry> List()
        {
            var all = new List<StartupEntry>();
            ReadRun(all, Registry.CurrentUser, RunPath, StartSource.RunUser);
            ReadRun(all, Registry.LocalMachine, RunPath, StartSource.RunMachine);
            if (Environment.Is64BitOperatingSystem) ReadRun(all, Registry.LocalMachine, Run32Path, StartSource.RunMachine32);
            ReadFolder(all, Environment.GetFolderPath(Environment.SpecialFolder.Startup), StartSource.FolderUser);
            ReadFolder(all, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), StartSource.FolderCommon);
            ReadStore(all);
            foreach (var e in all)
            {
                if (e.Source != StartSource.Store) e.Enabled = ReadApproved(Hive(e.Source), ApprovedKey(e.Source), e.ValueName);
                Describe(e);
                Advise(e);
            }
            return all.OrderByDescending(e => e.Enabled).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static void ReadRun(List<StartupEntry> all, RegistryKey hive, string path, StartSource src)
        {
            try
            {
                using (var k = hive.OpenSubKey(path))
                {
                    if (k == null) return;
                    foreach (var n in k.GetValueNames())
                    {
                        if (string.IsNullOrEmpty(n)) continue;
                        var cmd = k.GetValue(n) as string;
                        if (string.IsNullOrWhiteSpace(cmd)) continue;
                        all.Add(new StartupEntry { Name = n, ValueName = n, Command = cmd, Target = ExeOf(cmd), Source = src });
                    }
                }
            }
            catch { }
        }

        static void ReadFolder(List<StartupEntry> all, string dir, StartSource src)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                foreach (var f in Directory.GetFiles(dir))
                {
                    var fn = Path.GetFileName(f);
                    if (fn.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    string target = f, args = "";
                    if (f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) { var t = ResolveShortcut(f, out args); if (t != null) target = t; }
                    all.Add(new StartupEntry { Name = Path.GetFileNameWithoutExtension(f), ValueName = fn, Command = target + (args.Length > 0 ? " " + args : ""), Target = target, Source = src });
                }
            }
            catch { }
        }

        static string ResolveShortcut(string lnk, out string args)
        {
            args = "";
            try
            {
                var t = Type.GetTypeFromProgID("WScript.Shell");
                dynamic sh = Activator.CreateInstance(t);
                dynamic sc = sh.CreateShortcut(lnk);
                args = (string)sc.Arguments ?? "";
                string target = sc.TargetPath;
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(sc);
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(sh);
                return string.IsNullOrEmpty(target) ? null : target;
            }
            catch { return null; }
        }

        static void ReadStore(List<StartupEntry> all)
        {
            try
            {
                using (var root = Registry.CurrentUser.OpenSubKey(StoreTasks))
                {
                    if (root == null) return;
                    foreach (var pkg in root.GetSubKeyNames())
                    {
                        using (var pk = root.OpenSubKey(pkg))
                        {
                            if (pk == null) continue;
                            foreach (var task in pk.GetSubKeyNames())
                            {
                                using (var tk = pk.OpenSubKey(task))
                                {
                                    if (tk == null) continue;
                                    var st = tk.GetValue("State");
                                    if (!(st is int)) continue;
                                    int s = (int)st;
                                    all.Add(new StartupEntry
                                    {
                                        Name = StoreName(pkg), ValueName = pkg + "\\" + task, Command = pkg, Target = null, Source = StartSource.Store,
                                        Enabled = s == 2 || s == 4, Publisher = StorePublisher(pkg),
                                    });
                                }
                            }
                        }
                    }
                }
            }
            catch { }
        }

        static string StoreName(string pkg)
        {
            var fam = pkg.Split('_')[0];
            var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "SpotifyAB.SpotifyMusic", "Spotify" }, { "MSTeams", "Microsoft Teams" }, { "Microsoft.SkypeApp", "Skype" }, { "5319275A.WhatsAppDesktop", "WhatsApp" },
                { "Microsoft.GamingApp", "Xbox" }, { "Microsoft.YourPhone", "Lien avec Windows (téléphone)" }, { "MicrosoftWindows.CrossDevice", "Appareils connectés (téléphone)" },
                { "9426MICRO-STARINTERNATION.MSICenter", "MSI Center" }, { "OpenAI.Codex", "Codex" }, { "Microsoft.WindowsTerminal", "Terminal Windows" }, { "SAMSUNGELECTRONICSCoLtd.SamsungNotes", "Samsung Notes" }, { "Microsoft.Windows.DevHome", "Dev Home" },
                { "Microsoft.Copilot", "Copilot" }, { "Microsoft.OutlookForWindows", "Outlook" }, { "Microsoft.Todos", "Microsoft To Do" },
                { "Microsoft.MicrosoftEdge.Stable", "Microsoft Edge" }, { "Disney.37853FC22B2CE", "Disney+" }, { "4DF9E0F8.Netflix", "Netflix" },
            };
            string n;
            if (known.TryGetValue(fam, out n)) return n;
            var dot = fam.LastIndexOf('.');
            n = dot >= 0 ? fam.Substring(dot + 1) : fam;
            // « SpotifyMusic » → « Spotify Music »
            var sb = new StringBuilder();
            for (int i = 0; i < n.Length; i++) { if (i > 0 && char.IsUpper(n[i]) && char.IsLower(n[i - 1])) sb.Append(' '); sb.Append(n[i]); }
            return sb.ToString();
        }

        static string StorePublisher(string pkg)
        {
            var fam = pkg.Split('_')[0];
            return fam.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase) ? "Microsoft" : null;
        }

        /// <summary>Le programme lancé par une ligne de commande (guillemets, chemins avec espaces, variables).</summary>
        public static string ExeOf(string cmd)
        {
            cmd = Environment.ExpandEnvironmentVariables(cmd.Trim());
            if (cmd.StartsWith("\""))
            {
                int q = cmd.IndexOf('"', 1);
                return q > 1 ? cmd.Substring(1, q - 1) : cmd.Trim('"');
            }
            // sans guillemets : on allonge jusqu'à trouver un fichier qui existe
            var parts = cmd.Split(' ');
            for (int i = 1; i <= parts.Length; i++)
            {
                var c = string.Join(" ", parts.Take(i));
                if (File.Exists(c)) return c;
                if (!c.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(c + ".exe")) return c + ".exe";
            }
            var first = parts[0];
            if (!first.Contains("\\"))
            {
                var sys = Path.Combine(Environment.SystemDirectory, first.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? first : first + ".exe");
                if (File.Exists(sys)) return sys;
                var win = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), first.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? first : first + ".exe");
                if (File.Exists(win)) return win;
            }
            var m = System.Text.RegularExpressions.Regex.Match(cmd, @"^(.+?\.(exe|cmd|bat|vbs|lnk))\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : first;
        }

        static void Describe(StartupEntry e)
        {
            if (e.Source == StartSource.Store) return;
            var t = e.Target;
            // rundll32 / wscript : le vrai fichier est dans les arguments
            if (t != null && (t.EndsWith("rundll32.exe", StringComparison.OrdinalIgnoreCase) || t.EndsWith("wscript.exe", StringComparison.OrdinalIgnoreCase) || t.EndsWith("cmd.exe", StringComparison.OrdinalIgnoreCase)))
            {
                var m = System.Text.RegularExpressions.Regex.Match(e.Command, "\"?([A-Za-z]:\\\\[^\",]+?\\.(dll|vbs|js|bat|cmd|exe))", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (m.Success) t = Environment.ExpandEnvironmentVariables(m.Groups[1].Value);
            }
            if (t == null || !(File.Exists(t) || Directory.Exists(t))) { e.Missing = t != null && t.Contains("\\"); return; }
            try
            {
                var v = FileVersionInfo.GetVersionInfo(t);
                e.Publisher = string.IsNullOrWhiteSpace(v.CompanyName) ? null : v.CompanyName.Trim();
                e.Description = string.IsNullOrWhiteSpace(v.FileDescription) ? null : v.FileDescription.Trim();
            }
            catch { }
            e.Target = t;
        }

        // =============================================================== conseil

        static readonly string[][] KeepRules =
        {
            new[] { "Sécurité de Windows", "securityhealth", "windows defender", "msmpeng" },
            new[] { "Antivirus : à garder", "avast", "avg", "kaspersky", "bitdefender", "norton", "eset nod", "ekrn", "egui", "malwarebytes", "mcafee", "sophos" },
            new[] { "Son de la carte mère : à garder", "realtek", "rtkaud", "waves", "maxxaudio", "nahimic", "dolby", "sonic studio", "dts audio", "dtsapo" },
            new[] { "Pilote graphique : à garder", "nvidia", "nvcontainer", "radeon", "amd software", "amdrsserv", "intel graphics", "igfx" },
            new[] { "Matériel (souris, clavier, casque, RGB) : à garder si tu le règles avec", "logitech", "lghub", "g hub", "razer synapse", "corsair", "icue", "steelseries", "hyperx", "wacom", "elgato", "nzxt", "asus armoury", "armoury crate", "msi center", "msicenter", "aurasync", "lightingservice", "openrgb", "signalrgb" },
            new[] { "Pavé tactile / Bluetooth : à garder", "synaptics", "elan", "touchpad", "bluetooth", "btray" },
            new[] { "Synchro de fichiers : à garder si tu t'en sers", "onedrive", "google drive", "googledrivefs", "dropbox", "icloud", "mega", "pcloud", "nextcloud", "proton drive" },
            new[] { "Outils maison : à garder", "mydashboard", "regie.exe" },
            new[] { "Fond d'écran animé : à garder si tu l'utilises", "wallpaperengine", "wallpaper64", "wallpaper engine", "lively" },
            new[] { "Réduction de bruit du micro (AMD) : à garder si tu t'en sers", "amdnoisesuppression", "noise suppression" },
            new[] { "Anti-triche de jeu : nécessaire pour ces jeux", "vanguard", "vgtray", "faceit", "easyanticheat", "battleye" },
        };

        static readonly string[][] OptionalRules =
        {
            new[] { "Télémétrie du fabricant : inutile au démarrage", "auepmaster", "startauep", "user experience program", "telemetry", "ceip" },
            new[] { "Lanceur de jeux : se lance quand tu ouvres un jeu", "steam.exe", "steamwebhelper", "valve corporation", "roblox", "epic games", "epicgameslauncher", "ea app", "eadesktop", "origin", "ubisoft", "uplay", "battle.net", "gog galaxy", "riot client", "rockstar", "xbox", "amazon games", "itch.io" },
            new[] { "Messagerie : tu peux l'ouvrir toi-même", "discord", "teams", "skype", "zoom", "slack", "whatsapp", "telegram", "signal", "messenger", "guilded", "element" },
            new[] { "Musique / vidéo : tu peux l'ouvrir toi-même", "spotify", "deezer", "itunes", "ituneshelper", "vlc", "netflix", "disney", "prime video", "apple music" },
            new[] { "Navigateur qui se pré-lance : inutile au démarrage", "microsoftedgeautolaunch", "msedge", "microsoft edge", "chrome", "opera", "brave", "firefox", "vivaldi" },
            new[] { "Mises à jour en fond : elles se font aussi quand tu ouvres le programme", "updater", "update", "jusched", "adobegcinvoker", "adobe", "acrobat", "creative cloud", "ccxprocess", "googleupdate", "officeclicktorun" },
            new[] { "Capture / overlay de jeu : à lancer quand tu joues", "overwolf", "medal", "outplayed", "obs64", "obs-studio", "shadowplay", "geforce experience", "nvbackend", "razer cortex", "playstv", "plays.tv", "blitz", "porofessor", "mobalytics" },
            new[] { "Utilitaire : tu peux l'ouvrir toi-même", "ccleaner", "utorrent", "bittorrent", "qbittorrent", "teamviewer", "anydesk", "parsec", "docker", "copilot", "cortana", "rainmeter", "filmora", "claude", "codex", "windowsterminal", "crossdevice", "phone link", "lien avec windows", "yourphone", "dev home", "to do", "outlook", "sticky" },
        };

        static void Advise(StartupEntry e)
        {
            var hay = (e.Name + " " + e.ValueName + " " + (e.Target ?? "") + " " + (e.Publisher ?? "") + " " + (e.Description ?? "")).ToLowerInvariant();
            foreach (var r in KeepRules) if (r.Skip(1).Any(hay.Contains)) { e.Advice = StartAdvice.Keep; e.AdviceText = r[0]; return; }
            foreach (var r in OptionalRules) if (r.Skip(1).Any(hay.Contains)) { e.Advice = StartAdvice.Optional; e.AdviceText = r[0]; return; }
            e.Advice = StartAdvice.Unknown;
            e.AdviceText = e.Missing ? "Programme introuvable (désinstallé ?) : tu peux le désactiver" : e.Publisher == null ? "Éditeur inconnu : regarde de quoi il s'agit avant de décider" : "Pas de conseil : à toi de voir si tu t'en sers";
            if (e.Missing) e.Advice = StartAdvice.Optional;
        }

        // =============================================================== cocher / décocher

        /// <summary>Lit l'état « approuvé » : absent ou octet pair = activé, octet impair = désactivé.</summary>
        public static bool ReadApproved(RegistryKey hive, string key, string value)
        {
            try
            {
                using (var k = hive.OpenSubKey(key))
                {
                    var b = k == null ? null : k.GetValue(value) as byte[];
                    return b == null || b.Length == 0 || (b[0] & 1) == 0;
                }
            }
            catch { return true; }
        }

        public static byte[] ApprovedBytes(bool on)
        {
            var b = new byte[12];
            b[0] = (byte)(on ? 2 : 3);
            if (!on) Array.Copy(BitConverter.GetBytes(DateTime.Now.ToFileTimeUtc()), 0, b, 4, 8);
            return b;
        }

        public static void WriteApproved(RegistryKey hive, string key, string value, bool on)
        {
            using (var k = hive.CreateSubKey(key)) k.SetValue(value, ApprovedBytes(on), RegistryValueKind.Binary);
        }

        /// <summary>Change l'état sans droits administrateur (ton compte et applis du Store). Pour les entrées « tous les comptes », voir SetElevated.</summary>
        public static void Set(StartupEntry e, bool on)
        {
            if (e.Source == StartSource.Store)
            {
                using (var k = Registry.CurrentUser.OpenSubKey(StoreTasks + "\\" + e.ValueName, true))
                {
                    if (k == null) throw new Exception("tâche de démarrage introuvable");
                    var cur = k.GetValue("State");
                    if (cur is int && ((int)cur == 3 || (int)cur == 4)) throw new Exception("réglée par une stratégie de l'entreprise");
                    k.SetValue("State", on ? 2 : 1, RegistryValueKind.DWord);
                }
            }
            else WriteApproved(Hive(e.Source), ApprovedKey(e.Source), e.ValueName, on);
            e.Enabled = on;
        }

        public const string AdminFlag = "--demarrage-admin";

        /// <summary>Argument pour le processus administrateur : « source|valeur|0 ou 1 ».</summary>
        public static string AdminArg(StartupEntry e, bool on) { return e.Source + "|" + e.ValueName + "|" + (on ? "1" : "0"); }

        /// <summary>Processus administrateur (MyDashboard.exe --demarrage-admin …) : n'écrit que des valeurs StartupApproved de la machine.</summary>
        public static int RunAdmin(string[] args)
        {
            int bad = 0;
            foreach (var a in args)
            {
                var p = a.Split('|');
                StartSource s;
                if (p.Length != 3 || !Enum.TryParse(p[0], out s) || (s != StartSource.RunMachine && s != StartSource.RunMachine32 && s != StartSource.FolderCommon) || p[1].Length == 0 || (p[2] != "0" && p[2] != "1")) { bad++; continue; }
                try { WriteApproved(Registry.LocalMachine, ApprovedKey(s), p[1], p[2] == "1"); } catch { bad++; }
            }
            return bad;
        }

        // =============================================================== test sans fenêtre

        /// <summary>--demarrage-test rapport.txt : liste (lecture seule) puis vérifie l'écriture « approuvé » dans une clé d'essai effacée ensuite.</summary>
        public static void SelfTest(string report)
        {
            var sb = new StringBuilder();
            int fails = 0;
            Action<bool, string> check = (ok, what) => { sb.AppendLine((ok ? "OK    " : "ÉCHEC ") + what); if (!ok) fails++; };
            try
            {
                var sw = Stopwatch.StartNew();
                var list = List();
                sb.AppendLine(list.Count + " entrées lues en " + sw.ElapsedMilliseconds + " ms");
                foreach (var e in list)
                    sb.AppendLine("  " + (e.Enabled ? "[actif]  " : "[coupé]  ") + e.Name + "  ·  " + e.Where + "  ·  " + (e.Publisher ?? "?") + "  ·  " + e.Advice + " : " + e.AdviceText + (e.Missing ? "  ·  INTROUVABLE" : "") + "\r\n           " + e.Command);

                check(ExeOf("\"C:\\Program Files\\X\\x.exe\" --min") == "C:\\Program Files\\X\\x.exe", "commande entre guillemets");
                check(ExeOf("rundll32.exe shell32.dll,Foo").EndsWith("rundll32.exe", StringComparison.OrdinalIgnoreCase), "commande système sans chemin");
                check(ExeOf("C:\\Windows\\System32\\cmd.exe /c echo").Equals(Path.Combine(Environment.SystemDirectory, "cmd.exe"), StringComparison.OrdinalIgnoreCase), "chemin sans guillemets suivi d'arguments");

                const string scratch = @"Software\MyDashboard-test-demarrage";
                try
                {
                    check(ReadApproved(Registry.CurrentUser, scratch, "Truc"), "absent = activé");
                    WriteApproved(Registry.CurrentUser, scratch, "Truc", false);
                    check(!ReadApproved(Registry.CurrentUser, scratch, "Truc"), "désactivé après écriture (octet 3 + date)");
                    WriteApproved(Registry.CurrentUser, scratch, "Truc", true);
                    check(ReadApproved(Registry.CurrentUser, scratch, "Truc"), "réactivé après écriture (octet 2)");
                    using (var k = Registry.CurrentUser.CreateSubKey(scratch)) k.SetValue("Six", new byte[] { 6, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
                    check(ReadApproved(Registry.CurrentUser, scratch, "Six"), "valeur 06 lue comme activée");
                    using (var k = Registry.CurrentUser.CreateSubKey(scratch)) k.SetValue("Sept", new byte[] { 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
                    check(!ReadApproved(Registry.CurrentUser, scratch, "Sept"), "valeur 07 lue comme désactivée");
                    check(RunAdmin(new[] { "RunUser|x|0", "Store|y|1", "RunMachine||1", "n'importe quoi" }) == 4, "le processus admin refuse tout sauf les entrées machine");
                }
                finally { Registry.CurrentUser.DeleteSubKeyTree(scratch, false); sb.AppendLine("clé d'essai effacée"); }
            }
            catch (Exception ex) { sb.AppendLine("ERREUR : " + ex); fails++; }
            sb.Insert(0, (fails == 0 ? "TOUT BON" : fails + " échec(s)") + "\r\n");
            File.WriteAllText(report, sb.ToString(), new UTF8Encoding(true));
        }
    }
}
