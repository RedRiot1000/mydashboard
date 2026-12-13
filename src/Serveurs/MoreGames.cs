using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Media;

namespace MyDashboard.ServeursApp
{
    /// <summary>Taper une commande dans la console cachée d'un serveur qui n'a pas de console à distance (Terraria : « exit » sauvegarde et arrête).</summary>
    public static class ConsoleTyper
    {
        public const string Flag = "--serveur-tape";

        [StructLayout(LayoutKind.Explicit, CharSet = CharSet.Unicode)]
        struct KeyRecord
        {
            [FieldOffset(0)] public ushort EventType;
            [FieldOffset(4)] public int KeyDown;
            [FieldOffset(8)] public ushort Repeat;
            [FieldOffset(10)] public ushort VirtualKey;
            [FieldOffset(12)] public ushort ScanCode;
            [FieldOffset(14)] public char Char;
            [FieldOffset(16)] public uint Control;
        }

        [DllImport("kernel32.dll")] static extern bool AttachConsole(uint pid);
        [DllImport("kernel32.dll")] static extern bool FreeConsole();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool WriteConsoleInput(IntPtr h, [In] KeyRecord[] records, uint count, out uint written);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        /// <summary>Tape chaque ligne (suivie d'Entrée) dans la console du processus, via une petite instance de MyDashboard. Vrai si c'est parti.</summary>
        public static bool Send(int pid, params string[] lines)
        {
            try
            {
                string text = string.Join("\r", lines) + "\r";
                string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
                using (var p = Process.Start(new ProcessStartInfo(Updater.ExePath, Flag + " " + pid + " " + b64) { UseShellExecute = false, CreateNoWindow = true }))
                {
                    if (!p.WaitForExit(8000)) return false;
                    return p.ExitCode == 0;
                }
            }
            catch { return false; }
        }

        /// <summary>Les consoles du serveur (une par processus du jeu), la première lancée d'abord.</summary>
        public static List<int> Targets(ServerEntry e, GameDef g)
        {
            string want = g.StdoutLog ? "cmd.exe" : Path.GetFileName(g.Exe);
            var l = new List<KeyValuePair<DateTime, int>>();
            foreach (var pid in Servers.Alive(e))
            {
                var path = Servers.ImagePath(pid);
                if (path == null || !string.Equals(Path.GetFileName(path), want, StringComparison.OrdinalIgnoreCase)) continue;
                DateTime st = DateTime.MaxValue;
                try { using (var p = Process.GetProcessById(pid)) st = p.StartTime; } catch { }
                l.Add(new KeyValuePair<DateTime, int>(st, pid));
            }
            return l.OrderBy(x => x.Key).Select(x => x.Value).ToList();
        }

        /// <summary>Tape les commandes dans toutes les consoles du serveur (arrêt). Vrai si au moins une l'a reçue.</summary>
        public static bool SendAll(ServerEntry e, GameDef g, params string[] lines)
        {
            bool any = false;
            foreach (var pid in Targets(e, g)) if (Send(pid, lines)) any = true;
            return any;
        }

        /// <summary>Console « tapée » : le serveur est retrouvé par son port, la commande part dans sa première console. Pas de réponse : elle s'écrit dans le journal.</summary>
        public static string SendToServer(int port, params string[] commands)
        {
            ServerEntry e = null; GameDef g = null;
            foreach (var s in Servers.Data.Servers)
            {
                var sg = Catalog.Get(s.Game);
                if (sg != null && sg.Rcon == RconKind.Typed && s.RconPort == port) { e = s; g = sg; break; }
            }
            if (e == null) throw new InvalidOperationException("Serveur introuvable.");
            var t = Targets(e, g);
            if (t.Count == 0) throw new InvalidOperationException("Le serveur ne tourne pas.");
            var clean = commands.Select(c => (c ?? "").Replace("\r", " ").Replace("\n", " ")).Where(c => c.Trim().Length > 0).ToArray();
            if (clean.Length == 0) return "";
            if (!Send(t[0], clean)) throw new InvalidOperationException("La console du serveur ne répond pas.");
            return "Envoyé. La réponse s'affiche dans le journal du serveur.";
        }

        public static int Run(string[] args)
        {
            int i = Array.IndexOf(args, Flag);
            uint pid;
            if (i < 0 || i + 2 >= args.Length || !uint.TryParse(args[i + 1], out pid)) return 2;
            string text;
            try { text = Encoding.UTF8.GetString(Convert.FromBase64String(args[i + 2])); } catch { return 2; }
            FreeConsole();
            if (!AttachConsole(pid)) return 3;
            try
            {
                IntPtr h = CreateFile("CONIN$", 0x80000000 | 0x40000000, 1 | 2, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (h == IntPtr.Zero || h == new IntPtr(-1)) return 4;
                try
                {
                    var recs = new List<KeyRecord>();
                    foreach (char c in text)
                    {
                        ushort vk = c == '\r' ? (ushort)0x0D : (ushort)0;
                        recs.Add(new KeyRecord { EventType = 1, KeyDown = 1, Repeat = 1, VirtualKey = vk, Char = c });
                        recs.Add(new KeyRecord { EventType = 1, KeyDown = 0, Repeat = 1, VirtualKey = vk, Char = c });
                    }
                    uint written;
                    var arr = recs.ToArray();
                    if (!WriteConsoleInput(h, arr, (uint)arr.Length, out written) || written != arr.Length) return 5;
                    return 0;
                }
                finally { CloseHandle(h); }
            }
            finally { FreeConsole(); }
        }
    }

    /// <summary>Left 4 Dead 2, Sons of the Forest, Terraria : version de base (installer, lancer, arrêter, rejoindre).</summary>
    public static partial class MoreGames
    {
        static Color C(string h) { return Modules.C(h); }
        static string Q(string s) { return "\"" + Catalog.Clean(s) + "\""; }

        // ================================================================== Left 4 Dead 2

        public static string L4d2Mode(string m)
        {
            foreach (var ok in new[] { "coop", "realism", "versus", "survival", "scavenge" }) if (ok == m) return m;
            return "coop";
        }

        public static GameDef L4d2()
        {
            return new GameDef
            {
                SaveDirs = new[] { "left4dead2\\cfg" }, SayCommand = "say {m}",
                QueryOffset = 0, NoWorlds = true,
                Id = "l4d2", SteamGame = 550, Name = "Left 4 Dead 2", Short = "L4", Colors = new[] { C("#B91C1C"), C("#3F6212") },
                Blurb = "Coop à 4 contre les zombies, ou versus à 8.",
                JoinOffset = 0, JoinHow = "Console du jeu (touche ², à activer dans les options) : connect {a}",
                AppId = 222860, SizeGo = 9, Ram = "1 à 2 Go",
                DefaultPort = 27015, DefaultRcon = 0, DefaultPlayers = 8, MaxPlayersLimit = 8,
                Ports = new[] { new PortDef("Jeu", 0, true, false) },
                Rcon = RconKind.Source, Stop = StopKind.SourceRcon, StopCommands = new[] { "quit" }, StopWaitSeconds = 20,
                HasPassword = true,
                WorldLabel = "Campagne de départ", WorldDefault = "c1m1_hotel",
                WorldChoices = new[] { "c1m1_hotel", "c2m1_highway", "c3m1_plankcountry", "c4m1_milltown_a", "c5m1_waterfront", "c6m1_riverbank", "c7m1_docks",
                    "c8m1_apartment", "c9m1_alleys", "c10m1_caves", "c11m1_greenhouse", "c12m1_hilltop", "c13m1_alpinecreek", "c14m1_junkyard" },
                Options = new[] {
                    OptionDef.Choice("mode", "Mode de jeu", "coop", "Coop et réalisme : 4 joueurs. Versus et collecte : 8.",
                        new[] { "coop", "Coop (campagne)" }, new[] { "realism", "Réalisme" }, new[] { "versus", "Versus" }, new[] { "survival", "Survie" }, new[] { "scavenge", "Collecte" }),
                    OptionDef.Text("steamgroup", "Groupe Steam (numéro)", "", "Avec un groupe, seuls ses membres peuvent lancer une partie sur le serveur. Le numéro est sur la page d'administration du groupe.") },
                ConfigFiles = new[] { "left4dead2\\cfg\\server.cfg" },
                ModsFolder = "left4dead2\\addons", ModsNote = "Ajoute ici les addons (.vpk) : campagnes, cartes, scripts. Une campagne ou une carte doit aussi être chez les joueurs (abonnement sur le Workshop). Les plugins SourceMod (.smx) se posent dans left4dead2\\addons\\sourcemod\\plugins ; les joueurs n'ont rien à installer pour eux.",
                Exe = "srcds.exe", NetExes = new[] { "srcds.exe" },
                ReadyPattern = @"VAC secure mode is activated|Connection to Steam servers successful",
                Note = "Left 4 Dead 2 propose ses serveurs aux salons de n'importe qui. Pour le garder pour tes potes : un numéro de groupe Steam dans les réglages, et rejoignez-le par la console.",
                Log = e => Path.Combine(e.Dir, "left4dead2", "console.log"),
                Args = e =>
                {
                    string grp = Regex.Replace(Catalog.O(e, "steamgroup"), "[^0-9]", "");
                    return "-console -game left4dead2 -port " + e.Port + " +maxplayers " + e.MaxPlayers
                        + " +mp_gamemode " + L4d2Mode(Catalog.O(e, "mode"))
                        + " +map " + (string.IsNullOrWhiteSpace(e.World) ? "c1m1_hotel" : Catalog.Clean(e.World).Replace(" ", ""))
                        + " +sv_allow_lobby_connect_only 0"
                        + (grp.Length > 0 ? " +sv_steamgroup " + grp + " +sv_steamgroup_exclusive 1" : "")
                        + " +hostname " + Q(e.Name) + " +sv_password " + Q(e.Password) + " +rcon_password " + Q(e.RconPassword) + " -condebug"
                        + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim());
                }
            };
        }

        // ================================================================== Sons of the Forest

        public const int SotfQuery = 18250;   // 8766 → 27016
        public const int SotfBlob = 934;      // 8766 → 9700

        public static void SotfPrepare(ServerEntry e)
        {
            var js = new JavaScriptSerializer();
            string dir = Path.Combine(e.Dir, "donnees");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "dedicatedserver.cfg");
            Dictionary<string, object> d = null;
            bool unreadable = false;
            try { if (File.Exists(path)) d = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(path)); } catch { d = null; unreadable = true; }
            if (unreadable)
            {
                // fichier abîmé (souvent une virgule en trop après une retouche à la main) : gardé de côté, pas écrasé sans trace
                try { File.Copy(path, path + ".illisible", true); } catch { }
            }
            if (d == null)
            {
                d = new Dictionary<string, object>();
                d["IpAddress"] = "0.0.0.0";
                d["LanOnly"] = false;
                d["SaveSlot"] = 1;
                d["SaveMode"] = "Continue";
                d["GameMode"] = "Normal";
                d["SaveInterval"] = 300;
                d["IdleDayCycleSpeed"] = 0.0;
                d["IdleTargetFramerate"] = 5;
                d["ActiveTargetFramerate"] = 60;
                d["TimestampLogEntries"] = true;
                d["SkipNetworkAccessibilityTest"] = true;
                d["GameSettings"] = new Dictionary<string, object>();
                d["CustomGameModeSettings"] = new Dictionary<string, object>();
            }
            d["GamePort"] = e.Port;
            d["QueryPort"] = e.Port + SotfQuery;
            d["BlobSyncPort"] = e.Port + SotfBlob;
            d["ServerName"] = Catalog.Clean(e.Name);
            d["MaxPlayers"] = Math.Max(1, Math.Min(8, e.MaxPlayers));
            string pw = Catalog.Clean(e.Password);
            d["Password"] = pw.Length > 40 ? pw.Substring(0, 40) : pw;
            d["LogFilesEnabled"] = true;
            d["TimestampLogFilenames"] = false;
            if (Catalog.Set(e, "GameMode")) d["GameMode"] = Catalog.Clean(Catalog.O(e, "GameMode"));
            if (Catalog.Set(e, "SaveInterval")) { int n; if (int.TryParse(Catalog.O(e, "SaveInterval"), out n)) d["SaveInterval"] = n * 60; }
            if (Catalog.Set(e, "nettest")) d["SkipNetworkAccessibilityTest"] = !Catalog.B(e, "nettest");
            File.WriteAllText(path, Catalog.Pretty(js.Serialize(d)), new UTF8Encoding(false));
        }

        public static GameDef Sotf()
        {
            return new GameDef
            {
                SaveDirs = new[] { "donnees" },
                QueryOffset = SotfQuery,
                Id = "sotf", SteamGame = 1326470, Name = "Sons of the Forest", Short = "SO", Colors = new[] { C("#166534"), C("#1C1917") },
                Blurb = "Survie en forêt contre les cannibales, jusqu'à 8 joueurs.",
                JoinOffset = 0, JoinHow = "Multijoueur → Rejoindre → Serveurs dédiés → cherche « {n} »",
                AppId = 2465200, SizeGo = 8, Ram = "8 à 12 Go",
                DefaultPort = 8766, DefaultPlayers = 8, MaxPlayersLimit = 8,
                Ports = new[] { new PortDef("Jeu", 0, true, false), new PortDef("Liste des serveurs", SotfQuery, true, false), new PortDef("Synchronisation", SotfBlob, true, false) },
                Rcon = RconKind.None, Stop = StopKind.CtrlC, StopWaitSeconds = 30,
                HasPassword = true,
                Exe = "SonsOfTheForestDS.exe", NetExes = new[] { "SonsOfTheForestDS.exe" },
                Options = new[] {
                    new OptionDef { Key = "GameMode", Label = "Difficulté", Kind = OptKind.Choice, Default = "Normal", NewWorld = true,
                        Hint = "Ne compte qu'à la création de la partie.",
                        Choices = new[] { new[] { "Normal", "Normale" }, new[] { "Hard", "Difficile" }, new[] { "HardSurvival", "Survie difficile" }, new[] { "Peaceful", "Paisible (sans ennemis)" }, new[] { "Creative", "Créatif" }, new[] { "Custom", "Personnalisée (voir les catégories suivantes)" } } },
                    OptionDef.Int("SaveInterval", "Sauvegarde automatique (minutes)", 5, 1, 60, "Le serveur n'a pas de commande de sauvegarde : ce qui a été fait depuis la dernière sauvegarde automatique peut être perdu à l'arrêt."),
                    OptionDef.Bool("nettest", "Vérifier au démarrage que les ports sont ouverts sur Internet", false, "Allumé, le serveur refuse de démarrer tant que ses trois ports ne sont pas joignables de dehors.") },
                ConfigFiles = new[] { "donnees\\dedicatedserver.cfg", "donnees\\ownerswhitelist.txt" },
                ModsFolder = "Mods", ModsNote = "Les mods RedLoader se trouvent sur sotf-mods.com : ajoute le zip du mod, il est rangé au bon endroit. Chaque mod dit s'il est fait pour le serveur, pour les joueurs ou pour les deux : RedLoader refuse sur un serveur un mod prévu seulement pour les joueurs.",
                Note = "Pour être admin : ajoute ton SteamID (17 chiffres) dans ownerswhitelist.txt (Réglages → Fichiers de config), une ligne par personne. Le serveur sauvegarde tout seul à intervalle régulier, pas à l'arrêt.",
                Log = e => Path.Combine(e.Dir, "donnees", "logs", "sotf_log.txt"),
                Args = e => "-userdatapath " + Q(Path.Combine(e.Dir, "donnees")) + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim()),
                Prepare = SotfPrepare
            };
        }

        // ================================================================== Terraria (serveur officiel, hors Steam)

        public const string TerrariaKnown = "1462";   // 1.4.6.2, la plus récente connue à l'écriture
        public const string TerrariaConfig = "mydashboard-config.txt";

        public static string TerrariaVersion(ServerEntry e)
        {
            string v = Regex.Replace(Catalog.O(e, "tversion"), "[^0-9]", "");
            return v.Length >= 3 ? v : TerrariaKnown;
        }

        public static string TerrariaUrl(string version) { return "https://terraria.org/api/download/pc-dedicated-server/terraria-server-" + version + ".zip"; }

        /// <summary>Nom de monde sans rien qui change le nom du fichier (Terraria remplace les espaces).</summary>
        public static string TerrariaWorld(string name)
        {
            string w = Regex.Replace((name ?? "").Trim(), "[^A-Za-z0-9_-]", "_").Trim('_');
            return w.Length == 0 ? "monde" : w;
        }

        /// <summary>Sort du zip le dossier Windows du serveur (là où est TerrariaServer.exe), à plat dans le dossier. Renvoie null ou le problème.</summary>
        public static string TerrariaExtract(ZipArchive z, string dir)
        {
            var exes = z.Entries.Where(x => string.Equals(x.Name, "TerrariaServer.exe", StringComparison.OrdinalIgnoreCase)).ToList();
            var exe = exes.FirstOrDefault(x => x.FullName.Replace('\\', '/').IndexOf("/Windows/", StringComparison.OrdinalIgnoreCase) >= 0
                || x.FullName.StartsWith("Windows/", StringComparison.OrdinalIgnoreCase)) ?? exes.FirstOrDefault();
            if (exe == null) return "TerrariaServer.exe introuvable dans le zip";
            string full = exe.FullName.Replace('\\', '/');
            string prefix = full.Substring(0, full.Length - exe.Name.Length);
            string root = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
            int n = 0;
            foreach (var f in z.Entries.Where(x => x.Name.Length > 0))
            {
                string p = f.FullName.Replace('\\', '/');
                if (!p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                string dest = Path.GetFullPath(Path.Combine(dir, p.Substring(prefix.Length).Replace('/', '\\')));
                if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;   // chemin qui sortirait du dossier
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                f.ExtractToFile(dest, true);
                n++;
            }
            return n == 0 ? "rien d'utile dans le zip" : null;
        }

        public static string TerrariaInstall(ServerEntry e, Action<string> log, Runtime r)
        {
            string v = TerrariaVersion(e);
            string exe = Path.Combine(e.Dir, "TerrariaServer.exe");
            if (e.Build == v && File.Exists(exe)) { log("Terraria " + v + " est déjà installé."); return null; }
            Directory.CreateDirectory(e.Dir);
            string zip = Path.Combine(e.Dir, "terraria-server.zip");
            log("Téléchargement du serveur Terraria " + v + " sur terraria.org…");
            var err = NewGames.Download(TerrariaUrl(v), zip, "Terraria " + v, r, log);
            if (err != null) return err + " (version " + v + " : vérifie le numéro dans les réglages, par exemple " + TerrariaKnown + ")";
            if (r != null && r.CancelInstall) { try { File.Delete(zip); } catch { } return "annulé"; }
            try { using (var z = ZipFile.OpenRead(zip)) err = TerrariaExtract(z, e.Dir); }
            catch (Exception ex) { err = "zip illisible (" + ex.Message + "), réessaie"; }
            try { File.Delete(zip); } catch { }
            if (err != null) return err;
            e.Build = v;
            log("Terraria " + v + " installé.");
            return null;
        }

        static readonly string[] terrariaKeys = { "world", "autocreate", "worldname", "worldpath", "difficulty", "seed", "maxplayers", "port", "password", "motd", "upnp", "language" };

        public static void TerrariaPrepare(ServerEntry e)
        {
            string worlds = Path.Combine(e.Dir, "mondes");
            Directory.CreateDirectory(worlds);
            TerrariaWriteConfig(e, worlds);
        }

        /// <summary>Le fichier de config passé au serveur (Terraria et tModLoader ont le même).</summary>
        public static void TerrariaWriteConfig(ServerEntry e, string worlds)
        {
            string name = TerrariaWorld(e.World);
            string path = Path.Combine(e.Dir, TerrariaConfig);
            // les lignes ajoutées à la main (journeypermission_…, secure…) sont gardées ; les nôtres sont réécrites
            var lines = File.Exists(path) ? File.ReadAllLines(path).Where(x => !terrariaKeys.Any(k => x.StartsWith(k + "=", StringComparison.OrdinalIgnoreCase))).ToList() : new List<string>();
            lines.Add("world=" + Path.Combine(worlds, name + ".wld"));
            lines.Add("autocreate=" + (Regex.IsMatch(Catalog.O(e, "autocreate"), "^[123]$") ? Catalog.O(e, "autocreate") : "2"));
            lines.Add("worldname=" + name);
            lines.Add("worldpath=" + worlds);
            lines.Add("difficulty=" + (Regex.IsMatch(Catalog.O(e, "difficulty"), "^[0123]$") ? Catalog.O(e, "difficulty") : "0"));
            string seed = Catalog.O(e, "seed").Replace("\r", "").Replace("\n", " ").Trim();
            if (seed.Length > 0) lines.Add("seed=" + seed);
            lines.Add("maxplayers=" + Math.Max(1, Math.Min(255, e.MaxPlayers)));
            lines.Add("port=" + e.Port);
            string pw = (e.Password ?? "").Replace("\r", "").Replace("\n", "").Trim();
            if (pw.Length > 0) lines.Add("password=" + pw);
            lines.Add("motd=" + Catalog.Clean(e.Name));
            lines.Add("upnp=0");
            lines.Add("language=en-US");   // le journal reste en anglais : c'est là qu'on lit « Server started »
            File.WriteAllLines(path, lines, new UTF8Encoding(false));
        }

        public static GameDef Terraria()
        {
            return new GameDef
            {
                Id = "terraria", SteamGame = 105600, Name = "Terraria", Short = "TR", Colors = new[] { C("#15803D"), C("#1D4ED8") },
                Blurb = "Aventure et construction en 2D, monde créé tout seul.",
                JoinOffset = 0, JoinHow = "Multijoueur → Rejoindre via IP : l'adresse, puis le port ({a})",
                AppId = 0, SizeGo = 1, Ram = "1 à 2 Go",
                DefaultPort = 7777, DefaultRcon = 0, DefaultPlayers = 8, MaxPlayersLimit = 255,
                Ports = new[] { new PortDef("Jeu", 0, false, true) },
                Rcon = RconKind.Typed, Stop = StopKind.Typed, StopCommands = new[] { "exit" }, StopWaitSeconds = 60,
                SaveCommand = "save", SayCommand = "say {m}", SaveWaitSeconds = 5,
                SaveDirs = new[] { "mondes", TerrariaConfig, "banlist.txt" },
                HasPassword = true,
                WorldLabel = "Nom du monde", WorldDefault = "monde", WorldOptions = new[] { "autocreate", "difficulty", "seed" },
                Exe = "TerrariaServer.exe", NetExes = new[] { "TerrariaServer.exe" },
                StdoutLog = true, ReadyPattern = @"Server started",
                Options = new[] {
                    new OptionDef { Key = "autocreate", Label = "Taille du monde", Kind = OptKind.Choice, Default = "2", NewWorld = true,
                        Choices = new[] { new[] { "1", "Petit" }, new[] { "2", "Moyen" }, new[] { "3", "Grand" } } },
                    new OptionDef { Key = "difficulty", Label = "Difficulté", Kind = OptKind.Choice, Default = "0", NewWorld = true,
                        Choices = new[] { new[] { "0", "Classique" }, new[] { "1", "Expert" }, new[] { "2", "Maître" }, new[] { "3", "Voyage" } } },
                    new OptionDef { Key = "seed", Label = "Graine du monde", Kind = OptKind.Text, Default = "", NewWorld = true, Hint = "Vide = au hasard." },
                    OptionDef.Text("tversion", "Version du serveur (numéro)", "", "Vide = " + TerrariaKnown + " (1.4.6.2). Elle doit être la même que le jeu de tes potes : 1.4.6.2 s'écrit 1462. Change-la puis « Mettre à jour ».") },
                ConfigFiles = new[] { TerrariaConfig, "banlist.txt" },
                ModsFolder = null, ModsNote = "Le serveur Terraria officiel ne charge pas de mods. Pour jouer moddé (Calamity, Thorium…), ajoute un serveur « Terraria avec mods (tModLoader) » : c'est un serveur à part, avec ses propres mondes.",
                Note = "Les mondes sont dans le dossier « mondes » du serveur. Un nom de monde qui n'existe pas encore en crée un neuf au démarrage (une à deux minutes).",
                InstallNote = "MyDashboard télécharge le serveur officiel sur terraria.org (environ 57 Mo) dans le dossier du serveur.",
                Args = e => "-config " + Q(Path.Combine(e.Dir, TerrariaConfig)) + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim()),
                Prepare = TerrariaPrepare,
                Installer = TerrariaInstall,
                LatestVersion = e => TerrariaVersion(e)
            };
        }

        // ================================================================== contrôles (sans réseau)

        public static void Tests(string root, Action<bool, string> check)
        {
            // ---------- Left 4 Dead 2
            var l4 = Servers.Data.Servers.First(s => s.Game == "l4d2");
            l4.Options = new Dictionary<string, string> { { "mode", "versus" }, { "steamgroup", "groupe 1234567" } };
            string l4a = Catalog.Get("l4d2").Args(l4);
            check(l4a.Contains("-game left4dead2") && l4a.Contains("+mp_gamemode versus") && l4a.Contains("+map c1m1_hotel") && l4a.Contains("+sv_steamgroup 1234567 +sv_steamgroup_exclusive 1")
                && l4a.Contains("+rcon_password \"" + l4.RconPassword + "\"") && l4a.Contains("+sv_password \"secret123\""), "Left 4 Dead 2 : mode, campagne, groupe Steam et mots de passe dans la ligne de commande");
            l4.Options = new Dictionary<string, string> { { "mode", "n'importe; quoi" } };
            l4a = Catalog.Get("l4d2").Args(l4);
            check(l4a.Contains("+mp_gamemode coop") && !l4a.Contains("sv_steamgroup") && l4.RconPort == l4.Port, "Left 4 Dead 2 : mode inconnu → coop, pas de groupe, console sur le port du jeu");
            var l4p = Players.ParseGmod("# userid name uniqueid connected ping loss state rate adr\n# 2 1 \"Zoey la pro\" STEAM_1:0:12345 12:34 48 0 active 30000 192.168.1.20:27005\n# 3 2 \"Coach\" BOT active\n");
            check(l4p.Count == 1 && l4p[0].Name == "Zoey la pro" && l4p[0].Id == "2" && l4p[0].BanId == "STEAM_1:0:12345" && l4p[0].Ping == 48, "Left 4 Dead 2 : liste des joueurs lue (numéro d'emplacement en plus, bots ignorés)");

            // ---------- Sons of the Forest
            var so = Servers.Data.Servers.First(s => s.Game == "sotf");
            var sg = Catalog.Get("sotf");
            string cfg = Path.Combine(so.Dir, "donnees", "dedicatedserver.cfg");
            var js = new JavaScriptSerializer();
            var d = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(cfg));
            check(Convert.ToInt32(d["GamePort"]) == so.Port && Convert.ToInt32(d["QueryPort"]) == so.Port + 18250 && Convert.ToInt32(d["BlobSyncPort"]) == so.Port + 934
                && (string)d["ServerName"] == "Serveur de Scotty  co" && (string)d["Password"] == "secret123" && Convert.ToInt32(d["MaxPlayers"]) == 8
                && (bool)d["SkipNetworkAccessibilityTest"] && (bool)d["LogFilesEnabled"] && !(bool)d["TimestampLogFilenames"] && (string)d["SaveMode"] == "Continue",
                "Sons of the Forest : fichier de config écrit (ports, nom, mot de passe, journal)");
            check(so.Port == 8766 && sg.PortsText(so) == "8766 UDP, 27016 UDP, 9700 UDP" && sg.Args(so).Contains("-userdatapath \"" + Path.Combine(so.Dir, "donnees") + "\"")
                && sg.LogPath(so).EndsWith("donnees\\logs\\sotf_log.txt"), "Sons of the Forest : trois ports (8766, 27016, 9700) et dossier de données dans le dossier du serveur");
            d["GameSettings"] = new Dictionary<string, object> { { "Gameplay.TreeRegrowth", true } };
            d["SaveSlot"] = 3;
            File.WriteAllText(cfg, js.Serialize(d));
            so.Options = new Dictionary<string, string> { { "GameMode", "Hard" }, { "SaveInterval", "10" }, { "nettest", "true" } };
            so.MaxPlayers = 20; so.Password = new string('a', 50);
            sg.Prepare(so);
            d = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(cfg));
            var gs = d["GameSettings"] as Dictionary<string, object>;
            check(Convert.ToInt32(d["SaveSlot"]) == 3 && gs != null && gs.ContainsKey("Gameplay.TreeRegrowth") && (string)d["GameMode"] == "Hard" && Convert.ToInt32(d["SaveInterval"]) == 600
                && !(bool)d["SkipNetworkAccessibilityTest"] && Convert.ToInt32(d["MaxPlayers"]) == 8 && ((string)d["Password"]).Length == 40,
                "Sons of the Forest : retouches à la main gardées, réglages posés, 8 joueurs et 40 caractères au plus");
            File.WriteAllText(cfg, "{ \"GamePort\": 8766,, }");
            so.Password = "secret123";
            sg.Prepare(so);
            d = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(cfg));
            check(File.Exists(cfg + ".illisible") && File.ReadAllText(cfg + ".illisible").Contains(",,") && Convert.ToInt32(d["GamePort"]) == so.Port, "Sons of the Forest : config abîmée gardée de côté, puis refaite");

            // ---------- Terraria
            var te = Servers.Data.Servers.First(s => s.Game == "terraria");
            var tg = Catalog.Get("terraria");
            string tc = Path.Combine(te.Dir, TerrariaConfig);
            var tl = File.ReadAllLines(tc);
            check(tl.Contains("world=" + Path.Combine(te.Dir, "mondes", "monde.wld")) && tl.Contains("autocreate=2") && tl.Contains("worldname=monde") && tl.Contains("difficulty=0")
                && tl.Contains("port=" + te.Port) && tl.Contains("maxplayers=8") && tl.Contains("password=secret123") && tl.Contains("motd=Serveur de Scotty  co") && !tl.Any(x => x.StartsWith("seed=")),
                "Terraria : fichier de config écrit (monde créé tout seul, port, joueurs, mot de passe)");
            File.AppendAllText(tc, "journeypermission_godmode=1\r\n");
            te.World = "Le monde d'été !"; te.Password = ""; te.Options = new Dictionary<string, string> { { "autocreate", "3" }, { "difficulty", "2" }, { "seed", "celebrationmk10" } };
            tg.Prepare(te);
            tl = File.ReadAllLines(tc);
            check(tl.Contains("worldname=Le_monde_d__t") && tl.Contains("world=" + Path.Combine(te.Dir, "mondes", "Le_monde_d__t.wld")) && tl.Contains("autocreate=3") && tl.Contains("difficulty=2")
                && tl.Contains("seed=celebrationmk10") && !tl.Any(x => x.StartsWith("password=")) && tl.Contains("journeypermission_godmode=1") && tl.Count(x => x.StartsWith("port=")) == 1,
                "Terraria : nom de monde sans caractère gênant, mot de passe retiré, ligne ajoutée à la main gardée");
            check(tg.Args(te) == "-config \"" + tc + "\"" && tg.Stop == StopKind.Typed && tg.StopCommands[0] == "exit" && tg.Rcon == RconKind.Typed && tg.PortsText(te) == te.Port + " TCP",
                "Terraria : lancé avec son fichier de config, arrêté par « exit », port TCP");
            check(TerrariaVersion(te) == "1462" && TerrariaUrl("1462") == "https://terraria.org/api/download/pc-dedicated-server/terraria-server-1462.zip", "Terraria : version et adresse de téléchargement par défaut");
            te.Options["tversion"] = "1.4.4.9";
            check(TerrariaVersion(te) == "1449" && tg.LatestVersion(te) == "1449", "Terraria : version choisie (1.4.4.9 → 1449)");

            string zdir = Path.Combine(root, "terraria-zip");
            Directory.CreateDirectory(zdir);
            string zp = Path.Combine(zdir, "serveur.zip");
            if (File.Exists(zp)) File.Delete(zp);
            using (var fs = new FileStream(zp, FileMode.Create))
            using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                foreach (var kv in new[] { new[] { "1462/Linux/TerrariaServer.exe", "linux" }, new[] { "1462/Windows/TerrariaServer.exe", "windows" }, new[] { "1462/Windows/Content/Images/a.xnb", "image" },
                    new[] { "1462/Windows/../../dehors.txt", "dehors" }, new[] { "1462/Mac/Terraria Server.app/x", "mac" } })
                {
                    var en = z.CreateEntry(kv[0]);
                    using (var w = new StreamWriter(en.Open())) w.Write(kv[1]);
                }
            }
            string outDir = Path.Combine(zdir, "sortie");
            string xerr;
            using (var z = ZipFile.OpenRead(zp)) xerr = TerrariaExtract(z, outDir);
            check(xerr == null && File.ReadAllText(Path.Combine(outDir, "TerrariaServer.exe")) == "windows" && File.Exists(Path.Combine(outDir, "Content", "Images", "a.xnb"))
                && !File.Exists(Path.Combine(zdir, "dehors.txt")) && !File.Exists(Path.Combine(root, "dehors.txt")) && Directory.GetFiles(outDir, "*", SearchOption.AllDirectories).Length == 2,
                "Terraria : seul le dossier Windows du zip est sorti, rien en dehors du dossier" + (xerr != null ? " — " + xerr : ""));

            // ---------- taper une commande dans une console cachée (arrêt de Terraria)
            string tlog = Path.Combine(zdir, "console.log");
            if (File.Exists(tlog)) File.Delete(tlog);
            using (var p = Process.Start(new ProcessStartInfo("cmd.exe", "/S /C \"cmd.exe /Q /K >> \"" + tlog + "\" 2>&1\"") { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden }))
            {
                Thread.Sleep(700);
                bool sent = ConsoleTyper.Send(p.Id, "echo tape-ok", "exit");
                bool gone = p.WaitForExit(8000);
                if (!gone) try { p.Kill(); } catch { }
                Thread.Sleep(200);
                string seen = File.Exists(tlog) ? File.ReadAllText(tlog) : "";
                check(sent && gone && seen.Contains("tape-ok"), "Commande tapée dans une console cachée dont la sortie va dans un journal : reçue, et « exit » la ferme");
            }
        }
    }
}
