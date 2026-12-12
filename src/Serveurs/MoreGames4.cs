using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace MyDashboard.ServeursApp
{
    /// <summary>Don't Starve Together, Conan Exiles, et le chargeur de plugins de Left 4 Dead 2.</summary>
    public static partial class MoreGames
    {
        // ================================================================== Left 4 Dead 2 : Metamod + SourceMod

        public static bool SourceModInstalled(ServerEntry e)
        {
            string a = Path.Combine(e.Dir, SourceGameDir(e.Game) ?? "left4dead2", "addons");
            return Directory.Exists(Path.Combine(a, "metamod")) && Directory.Exists(Path.Combine(a, "sourcemod", "bin"));
        }

        /// <summary>Nom de fichier renvoyé par les adresses « latest » d'AlliedModders : accepté seulement s'il a la forme attendue.</summary>
        public static string AlliedName(string reply, string prefix)
        {
            string n = (reply ?? "").Trim();
            return Regex.IsMatch(n, "^" + prefix + "-[0-9A-Za-z.\\-]+-windows\\.zip$") ? n : null;
        }

        public static string SourceModInstall(ServerEntry e, Action<string> log)
        {
            string game = Path.Combine(e.Dir, SourceGameDir(e.Game) ?? "left4dead2");
            if (!Directory.Exists(game)) return "installe d'abord le serveur";
            var parts = new[] {
                new[] { "Metamod:Source", "https://mms.alliedmods.net/mmsdrop/1.12/", "mmsource-latest-windows", "mmsource" },
                new[] { "SourceMod", "https://sm.alliedmods.net/smdrop/1.12/", "sourcemod-latest-windows", "sourcemod" } };
            foreach (var p in parts)
            {
                string zip = TempFile(".zip");
                try
                {
                    string name;
                    using (var wc = Client()) name = AlliedName(wc.DownloadString(p[1] + p[2]), p[3]);
                    if (name == null) return p[0] + " : version introuvable sur alliedmods.net";
                    log("Téléchargement de " + name + "…");
                    using (var wc = Client()) wc.DownloadFile(p[1] + name, zip);
                    using (var z = ZipFile.OpenRead(zip)) ExtractAll(z, game, null);
                }
                finally { try { File.Delete(zip); } catch { } }
            }
            return SourceModInstalled(e) ? null : "les zips n'ont pas la forme attendue";
        }

        // ================================================================== Don't Starve Together

        public const string DstCluster = "donnees\\DoNotStarveTogether\\Cluster_1";

        static void DstIni(string path, params string[][] items)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string text = File.Exists(path) ? File.ReadAllText(path) : "";
            File.WriteAllText(path, Settings.IniWrite(text, items), new UTF8Encoding(false));
        }

        public static void DstPrepare(ServerEntry e)
        {
            string c = Path.Combine(e.Dir, DstCluster);
            bool caves = Catalog.B(e, "caves");
            DstIni(Path.Combine(c, "cluster.ini"),
                new[] { "GAMEPLAY", "max_players", e.MaxPlayers.ToString() },
                new[] { "NETWORK", "cluster_name", Catalog.Clean(e.Name) },
                new[] { "NETWORK", "cluster_password", Catalog.Clean(e.Password ?? "") },
                new[] { "MISC", "console_enabled", "true" },
                new[] { "SHARD", "shard_enabled", caves ? "true" : "false" },
                new[] { "SHARD", "bind_ip", "127.0.0.1" },
                new[] { "SHARD", "master_ip", "127.0.0.1" },
                new[] { "SHARD", "master_port", (e.Port - 111).ToString() },
                new[] { "SHARD", "cluster_key", Regex.Replace(e.RconPassword ?? "mydashboard", "[^A-Za-z0-9]", "") });
            DstIni(Path.Combine(c, "Master", "server.ini"),
                new[] { "NETWORK", "server_port", e.Port.ToString() },
                new[] { "SHARD", "is_master", "true" },
                new[] { "STEAM", "master_server_port", (e.Port + 200).ToString() },
                new[] { "STEAM", "authentication_port", (e.Port + 100).ToString() });
            DstIni(Path.Combine(c, "Caves", "server.ini"),
                new[] { "NETWORK", "server_port", (e.Port + 1).ToString() },
                new[] { "SHARD", "is_master", "false" },
                new[] { "SHARD", "name", "Caves" },
                new[] { "STEAM", "master_server_port", (e.Port + 201).ToString() },
                new[] { "STEAM", "authentication_port", (e.Port + 101).ToString() });
            string token = Regex.Replace(e.Token ?? "", "\\s", "");
            if (token.Length > 0) File.WriteAllText(Path.Combine(c, "cluster_token.txt"), token, new UTF8Encoding(false));
            DstApplyMods(e);
        }

        /// <summary>Le bloc { … } d'un mod dans un modoverrides.lua existant (pour garder ses options). null si absent.</summary>
        public static string DstModBlock(string text, string id)
        {
            if (string.IsNullOrEmpty(text)) return null;
            int i = text.IndexOf("[\"workshop-" + id + "\"]", StringComparison.Ordinal);
            if (i < 0) return null;
            int start = text.IndexOf('{', i);
            if (start < 0) return null;
            int depth = 0; bool inStr = false;
            for (int k = start; k < text.Length; k++)
            {
                char ch = text[k];
                if (ch == '"' && text[k - 1] != '\\') inStr = !inStr;
                if (inStr) continue;
                if (ch == '{') depth++;
                else if (ch == '}') { depth--; if (depth == 0) return text.Substring(start, k - start + 1); }
            }
            return null;
        }

        public static string DstOverrides(string old, IEnumerable<string> ids)
        {
            var b = new StringBuilder("return {\r\n");
            foreach (var id in ids)
            {
                string block = DstModBlock(old, id);
                if (block != null) block = new Regex("enabled\\s*=\\s*\\w+").Replace(block, "enabled = true", 1);
                b.Append("  [\"workshop-").Append(id).Append("\"] = ").Append(block ?? "{ enabled = true, configuration_options = { } }").Append(",\r\n");
            }
            return b.Append("}\r\n").ToString();
        }

        /// <summary>Écrit la liste des mods à télécharger (le serveur le fait lui-même) et les active dans les deux mondes.</summary>
        public static void DstApplyMods(ServerEntry e)
        {
            var ids = Workshop.Active(e).Select(m => m.Id).Where(id => Regex.IsMatch(id ?? "", "^[0-9]+$")).ToList();
            string mods = Path.Combine(e.Dir, "mods");
            if (Directory.Exists(e.Dir))
            {
                Directory.CreateDirectory(mods);
                File.WriteAllText(Path.Combine(mods, "dedicated_server_mods_setup.lua"),
                    "-- Écrit par MyDashboard (page Mods).\r\n" + string.Join("", ids.Select(id => "ServerModSetup(\"" + id + "\")\r\n")), new UTF8Encoding(false));
            }
            foreach (var shard in new[] { "Master", "Caves" })
            {
                string p = Path.Combine(e.Dir, DstCluster, shard, "modoverrides.lua");
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                string old = File.Exists(p) ? File.ReadAllText(p) : "";
                File.WriteAllText(p, DstOverrides(old, ids), new UTF8Encoding(false));
            }
        }

        static string DstArgs(ServerEntry e, string shard)
        {
            return "-console -persistent_storage_root " + Q(Path.Combine(e.Dir, "donnees")) + " -conf_dir DoNotStarveTogether -cluster Cluster_1 -shard " + shard
                + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim());
        }

        public static GameDef Dst()
        {
            return new GameDef
            {
                Id = "dst", SteamGame = 322330, Name = "Don't Starve Together", Short = "DS", Colors = new[] { C("#78350F"), C("#3F3F46") },
                Blurb = "Survie en coop dans un monde étrange, avec ou sans grottes.",
                JoinOffset = 0, JoinHow = "Parcourir les parties → cherche « {n} » (ou dans la console du jeu : c_connect(\"IP\", port, \"mot de passe\"))",
                AppId = 343050, SizeGo = 4, Ram = "2 à 4 Go",
                DefaultPort = 10999, DefaultRcon = 0, DefaultPlayers = 6, MaxPlayersLimit = 64,
                Ports = new[] { new PortDef("Jeu (surface)", 0, true, false), new PortDef("Jeu (grottes)", 1, true, false) },
                Rcon = RconKind.Typed, Stop = StopKind.Typed, StopCommands = new[] { "c_shutdown(true)" }, StopWaitSeconds = 60,
                SaveCommand = "c_save()", SayCommand = "c_announce(\"{m}\")", SaveWaitSeconds = 5,
                SaveDirs = new[] { DstCluster },
                HasPassword = true, HasToken = true,
                TokenLabel = "Jeton Klei (obligatoire)",
                TokenHint = "Sans lui le serveur ne démarre pas. À créer une fois sur accounts.klei.com : Jeux → Don't Starve Together → Serveurs de jeu → Ajouter un serveur, puis colle ici le jeton affiché. C'est un secret.",
                Exe = "bin64\\dontstarve_dedicated_server_nullrenderer_x64.exe", NetExes = new[] { "bin64\\dontstarve_dedicated_server_nullrenderer_x64.exe" },
                WorkDir = "bin64",
                Options = new[] { OptionDef.Bool("caves", "Avec les grottes", true, "Les grottes sont un second monde, lancé à côté de la surface : compte environ 1 Go de mémoire en plus.") },
                ConfigFiles = new[] { DstCluster + "\\cluster.ini", DstCluster + "\\adminlist.txt", DstCluster + "\\whitelist.txt", DstCluster + "\\blocklist.txt",
                    DstCluster + "\\Master\\modoverrides.lua", DstCluster + "\\Caves\\modoverrides.lua" },
                ModsFolder = null,
                Note = "Pour être admin : ton identifiant Klei (KU_…, visible sur accounts.klei.com) sur une ligne de adminlist.txt. Les réglages du monde se choisissent dans Réglages ; ceux marqués « nouveau monde » ne comptent qu'à sa création.",
                Log = e => Path.Combine(e.Dir, DstCluster, "Master", "server_log.txt"),
                Args = e => DstArgs(e, "Master"),
                MoreArgs = e => Catalog.B(e, "caves") ? new[] { DstArgs(e, "Caves") } : new string[0],
                Prepare = DstPrepare
            };
        }

        // ================================================================== Conan Exiles

        public static List<PlayerInfo> ParseConan(string s)
        {
            var l = new List<PlayerInfo>();
            foreach (var raw in (s ?? "").Replace("\r", "").Split('\n'))
            {
                var c = raw.Split('|').Select(x => x.Trim()).ToArray();
                int idx;
                if (c.Length < 5 || !int.TryParse(c[0], out idx)) continue;
                string id = c[4].Length > 0 ? c[4] : c[3];
                if (id.Length == 0) continue;
                l.Add(new PlayerInfo { Id = id, BanId = id, Name = c[1].Length > 0 && c[1] != c[2] ? c[1] + " (" + c[2] + ")" : c[2] });
            }
            return l;
        }

        /// <summary>Écrit ConanSandbox\Mods\modlist.txt : un .pak par ligne, dans l'ordre de la liste.</summary>
        public static void ConanApplyMods(ServerEntry e)
        {
            if (!Directory.Exists(e.Dir)) return;
            var lines = new List<string>();
            foreach (var m in Workshop.Active(e))
            {
                string dir = Workshop.ContentDir(440900, m.Id);
                try { if (Directory.Exists(dir)) lines.AddRange(Directory.GetFiles(dir, "*.pak").OrderBy(x => x, StringComparer.OrdinalIgnoreCase)); }
                catch { }
            }
            string mods = Path.Combine(e.Dir, "ConanSandbox", "Mods");
            Directory.CreateDirectory(mods);
            File.WriteAllText(Path.Combine(mods, "modlist.txt"), string.Join("", lines.Select(x => x + "\r\n")), new UTF8Encoding(false));
        }

        public static void ConanPrepare(ServerEntry e)
        {
            string p = Path.Combine(e.Dir, "ConanSandbox", "Saved", "Config", "WindowsServer", "ServerSettings.ini");
            if (!string.IsNullOrEmpty(e.AdminPassword))
                DstIni(p, new[] { "ServerSettings", "AdminPassword", Catalog.Clean(e.AdminPassword) });
            ConanApplyMods(e);
        }

        public static GameDef Conan()
        {
            return new GameDef
            {
                Id = "conan", SteamGame = 440900, Name = "Conan Exiles", Short = "CE", Colors = new[] { C("#B45309"), C("#7F1D1D") },
                Blurb = "Survie et construction dans les Terres de l'Exil, jusqu'à 40 joueurs.",
                JoinOffset = 0, JoinHow = "Liste des serveurs → cherche « {n} », ou connexion directe : {a}",
                AppId = 443030, SizeGo = 6, Ram = "8 à 16 Go",
                QueryOffset = AbioticQuery,
                DefaultPort = 7777, DefaultRcon = 25575, DefaultPlayers = 10, MaxPlayersLimit = 70,
                Ports = new[] { new PortDef("Jeu", 0, true, false), new PortDef("Ping", 1, true, false), new PortDef("Liste des serveurs", AbioticQuery, true, false) },
                Rcon = RconKind.Source, Stop = StopKind.SourceRcon, StopCommands = new[] { "shutdown" }, StopWaitSeconds = 60,
                SayCommand = "broadcast {m}",
                SaveDirs = new[] { "ConanSandbox\\Saved" },
                HasPassword = true,
                Exe = "ConanSandboxServer.exe", NetExes = new[] { "ConanSandbox\\Binaries\\Win64\\ConanSandboxServer-Win64-Shipping.exe" },
                ConfigFiles = new[] { "ConanSandbox\\Saved\\Config\\WindowsServer\\ServerSettings.ini", "ConanSandbox\\Saved\\Config\\WindowsServer\\Engine.ini",
                    "ConanSandbox\\Saved\\Config\\WindowsServer\\Game.ini", "ConanSandbox\\Mods\\modlist.txt" },
                ModsFolder = null,
                Note = "Le serveur est la nouvelle version « Enhanced » du jeu : tes potes doivent l'avoir aussi. Pour être admin en jeu : Échap → Paramètres → Paramètres du serveur → « Devenir admin », avec le mot de passe admin. Le serveur réécrit ses fichiers à l'arrêt : change les réglages serveur arrêté.",
                Log = e => Path.Combine(e.Dir, "ConanSandbox", "Saved", "Logs", "ConanSandbox.log"),
                Args = e => "-log -Port=" + e.Port + " -QueryPort=" + (e.Port + AbioticQuery) + " -MaxPlayers=" + e.MaxPlayers
                    + " -RconEnabled=1 -RconPort=" + e.RconPort + " -RconPassword=" + Q(e.RconPassword)
                    + " -ServerName=" + Q(e.Name) + (string.IsNullOrEmpty(e.Password) ? "" : " -ServerPassword=" + Q(e.Password))
                    + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim()),
                Prepare = ConanPrepare
            };
        }

        // ================================================================== contrôles (sans réseau)

        public static void Tests2(string root, Action<bool, string> check)
        {
            // Workshop : lecture des liens
            check(Workshop.ParseId("https://steamcommunity.com/sharedfiles/filedetails/?id=2824688072&searchtext=x") == "2824688072" && Workshop.ParseId("880768305") == "880768305" && Workshop.ParseId("bonjour") == null,
                "Workshop : numéro lu dans un lien ou tapé seul");

            // Don't Starve Together
            var d = new ServerEntry { Id = "t-dst", Game = "dst", Name = "Camp de Scotty", Dir = Path.Combine(root, "dst-t"), Port = 10999, MaxPlayers = 6, Password = "secret", RconPassword = "Abc123", Token = " pds-g^KU_xx^abc= \r\n",
                Options = new Dictionary<string, string> { { "caves", "true" } },
                Workshop = new List<WorkshopMod> { new WorkshopMod { Id = "378160973", Title = "Global Positions", On = true }, new WorkshopMod { Id = "666155465", Title = "Show Me", On = false } } };
            Directory.CreateDirectory(d.Dir);
            string over = Path.Combine(d.Dir, DstCluster, "Master", "modoverrides.lua");
            Directory.CreateDirectory(Path.GetDirectoryName(over));
            File.WriteAllText(over, "return {\r\n  [\"workshop-378160973\"] = { enabled = false, configuration_options = { SHOWPLAYERICONS = true, nested = { a = \"}\" } } },\r\n}\r\n");
            DstPrepare(d);
            string cl = File.ReadAllText(Path.Combine(d.Dir, DstCluster, "cluster.ini"));
            string cav = File.ReadAllText(Path.Combine(d.Dir, DstCluster, "Caves", "server.ini"));
            check(SettingsReader.IniGet(cl, "NETWORK", "cluster_name") == "Camp de Scotty" && SettingsReader.IniGet(cl, "SHARD", "master_port") == "10888" && SettingsReader.IniGet(cl, "SHARD", "shard_enabled") == "true"
                && SettingsReader.IniGet(cav, "NETWORK", "server_port") == "11000" && SettingsReader.IniGet(cav, "SHARD", "is_master") == "false",
                "Don't Starve Together : cluster.ini et les deux server.ini écrits (surface 10999, grottes 11000)");
            check(File.ReadAllText(Path.Combine(d.Dir, DstCluster, "cluster_token.txt")) == "pds-g^KU_xx^abc=", "Don't Starve Together : jeton Klei écrit sans espace ni saut de ligne");
            string setup = File.ReadAllText(Path.Combine(d.Dir, "mods", "dedicated_server_mods_setup.lua"));
            string ov = File.ReadAllText(over);
            check(setup.Contains("ServerModSetup(\"378160973\")") && !setup.Contains("666155465")
                && ov.Contains("enabled = true") && ov.Contains("SHOWPLAYERICONS = true") && ov.Contains("a = \"}\"") && !ov.Contains("666155465")
                && File.Exists(Path.Combine(d.Dir, DstCluster, "Caves", "modoverrides.lua")),
                "Don't Starve Together : mods actifs écrits dans les deux mondes, options d'un mod gardées");
            var dg = Catalog.Get("dst");
            check(dg.MoreArgs(d).Length == 1 && dg.MoreArgs(d)[0].Contains("-shard Caves") && dg.Args(d).Contains("-shard Master") && dg.PortsText(d).Contains("11000"),
                "Don't Starve Together : deux processus (surface et grottes)");
            d.Options["caves"] = "false";
            check(dg.MoreArgs(d).Length == 0, "Don't Starve Together : sans grottes, un seul processus");

            // Conan Exiles
            var pl = ParseConan("Idx | Char name | Player name | User ID | Platform ID | Platform Name\n  0 | Conan | scotty | 1A2B3C | 76561198000000001 | Steam\n");
            check(pl.Count == 1 && pl[0].Id == "76561198000000001" && pl[0].Name == "Conan (scotty)", "Conan Exiles : liste des joueurs lue");
            var c = new ServerEntry { Id = "t-conan", Game = "conan", Name = "Exil", Dir = Path.Combine(root, "conan-t"), Port = 7777, RconPort = 25575, RconPassword = "rc", AdminPassword = "adm1n", MaxPlayers = 10,
                Options = new Dictionary<string, string>(), Workshop = new List<WorkshopMod>() };
            Directory.CreateDirectory(c.Dir);
            ConanPrepare(c);
            check(SettingsReader.IniGet(File.ReadAllText(Path.Combine(c.Dir, "ConanSandbox", "Saved", "Config", "WindowsServer", "ServerSettings.ini")), "ServerSettings", "AdminPassword") == "adm1n"
                && File.Exists(Path.Combine(c.Dir, "ConanSandbox", "Mods", "modlist.txt")), "Conan Exiles : mot de passe admin et liste des mods écrits");
            string ca = Catalog.Get("conan").Args(c);
            check(ca.Contains("-Port=7777") && ca.Contains("-QueryPort=27015") && ca.Contains("-RconPort=25575"), "Conan Exiles : ports sur la ligne de commande");

            // Left 4 Dead 2 : noms de fichiers d'AlliedModders
            check(AlliedName("sourcemod-1.12.0-git7265-windows.zip\n", "sourcemod") == "sourcemod-1.12.0-git7265-windows.zip" && AlliedName("../evil.zip", "sourcemod") == null && AlliedName("<html>", "mmsource") == null,
                "Left 4 Dead 2 : nom du zip de SourceMod accepté seulement s'il a la bonne forme");

            // Core Keeper : un mod est un dossier
            string ckZip = Path.Combine(root, "ck-mod.zip"), ckMods = Path.Combine(root, "ck-mods");
            using (var zs = new FileStream(ckZip, FileMode.Create))
            using (var za = new ZipArchive(zs, ZipArchiveMode.Create))
            {
                using (var w = new StreamWriter(za.CreateEntry("paquet/CoreLib/ModManifest.json").Open())) w.Write("{}");
                using (var w = new StreamWriter(za.CreateEntry("paquet/CoreLib/Scripts/a.cs").Open())) w.Write("x");
                using (var w = new StreamWriter(za.CreateEntry("paquet/lisezmoi.txt").Open())) w.Write("x");
            }
            string ckErr; using (var zr = ZipFile.OpenRead(ckZip)) ckErr = ExtractFolderMod(zr, ckMods, "ck-mod", "ModManifest.json");
            check(ckErr == null && File.Exists(Path.Combine(ckMods, "CoreLib", "ModManifest.json")) && File.Exists(Path.Combine(ckMods, "CoreLib", "Scripts", "a.cs")) && !File.Exists(Path.Combine(ckMods, "CoreLib", "lisezmoi.txt")),
                "Core Keeper : le dossier du mod est sorti du zip et rangé sous son nom");

            // Core Keeper, tModLoader, GitHub
            string gid = CkNewId();
            check(CkValidId(gid) && gid.Length == 28 && !CkValidId("abc") && !CkValidId("AAAAAAAAAAAAAAAAAAAA0"), "Core Keeper : identifiant de partie valable (28 caractères, sans 0 ni O)");
            check(TmlDotnetVersion("{ \"runtimeOptions\": { \"framework\": { \"name\": \"Microsoft.NETCore.App\", \"version\": \"8.0.0\" } } }") == "8.0.0", "tModLoader : version de .NET lue");
            var ga = GithubAsset("{\"tag_name\":\"v1\",\"assets\":[{\"name\":\"a.txt\",\"browser_download_url\":\"u1\"},{\"name\":\"tModLoader.zip\",\"browser_download_url\":\"u2\"}]}", n => n == "tModLoader.zip");
            check(ga != null && ga[0] == "v1" && ga[1] == "u2", "GitHub : bon fichier choisi dans une version");
            var t = new ServerEntry { Id = "t-tml", Game = "tmodloader", Name = "Moddé", Dir = Path.Combine(root, "tml-t"), Port = 7777, MaxPlayers = 8, World = "monde", Options = new Dictionary<string, string>(), Workshop = new List<WorkshopMod>() };
            Directory.CreateDirectory(Path.Combine(t.Dir, "donnees", "Mods"));
            File.WriteAllText(Path.Combine(t.Dir, "donnees", "Mods", "BossChecklist.tmod"), "x");
            TmlPrepare(t);
            check(File.ReadAllText(Path.Combine(t.Dir, "donnees", "Mods", "enabled.json")).Contains("\"BossChecklist\""), "tModLoader : un .tmod posé à la main est activé (enabled.json)");
        }
    }
}
