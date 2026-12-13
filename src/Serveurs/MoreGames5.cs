using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace MyDashboard.ServeursApp
{
    /// <summary>Team Fortress 2, Counter-Strike: Source, The Forest, Ark: Survival Evolved.</summary>
    public static partial class MoreGames
    {
        // ================================================================== jeux Source (srcds) : TF2 et CS:S

        /// <summary>Dossier du jeu dans un serveur srcds (là où vont cfg, addons, maps). null si ce n'est pas un jeu Source géré ici.</summary>
        public static string SourceGameDir(string game)
        {
            switch (game)
            {
                case "l4d2": return "left4dead2";
                case "tf2": return "tf";
                case "css": return "cstrike";
                case "dods": return "dod";
                default: return null;
            }
        }

        static GameDef Srcds(string id, int app, int steamGame, string dir, string name, string shortName, string blurb, Color[] colors, int sizeGo, int players, int maxPlayers,
            string map, string[] maps, int tokenApp, string note)
        {
            return new GameDef
            {
                SaveDirs = new[] { dir + "\\cfg" }, SayCommand = "say {m}",
                QueryOffset = 0, NoWorlds = true,
                Id = id, SteamGame = steamGame, Name = name, Short = shortName, Colors = colors,
                Blurb = blurb,
                JoinOffset = 0, JoinHow = "Console du jeu (touche ², à activer dans les options) : connect {a}",
                AppId = app, SizeGo = sizeGo, Ram = "1 à 2 Go",
                DefaultPort = 27015, DefaultRcon = 0, DefaultPlayers = players, MaxPlayersLimit = maxPlayers,
                Ports = new[] { new PortDef("Jeu", 0, true, false) },
                Rcon = RconKind.Source, Stop = StopKind.SourceRcon, StopCommands = new[] { "quit" }, StopWaitSeconds = 20,
                HasPassword = true, HasToken = true,
                TokenLabel = "Jeton GSLT (facultatif)",
                TokenHint = "Sans jeton le serveur marche, mais tes potes ne peuvent pas le garder en favori d'une fois sur l'autre. À créer sur steamcommunity.com/dev/managegameservers (appli " + tokenApp + ").",
                WorldLabel = "Carte de départ", WorldDefault = map, WorldChoices = maps,
                ConfigFiles = new[] { dir + "\\cfg\\server.cfg", dir + "\\cfg\\mapcycle.txt", dir + "\\cfg\\motd.txt", dir + "\\cfg\\banned_user.cfg" },
                ModsFolder = dir + "\\custom",
                ModsNote = "Ajoute ici les paquets de contenu (.vpk). Les cartes (.bsp) se posent dans " + dir + "\\maps : les joueurs doivent les avoir aussi, ou les recevoir par un téléchargement rapide (réglages « Téléchargements »). Les plugins SourceMod (.smx) se posent dans " + dir + "\\addons\\sourcemod\\plugins ; les joueurs n'ont rien à installer pour eux.",
                Exe = "srcds.exe", NetExes = new[] { "srcds.exe", "srcds_win64.exe" },
                ReadyPattern = @"VAC secure mode is activated|Connection to Steam servers successful",
                Note = note,
                Log = e => Path.Combine(e.Dir, dir, "console.log"),
                Args = e => "-console -game " + dir + " -port " + e.Port + " +maxplayers " + e.MaxPlayers
                    + " +map " + (string.IsNullOrWhiteSpace(e.World) ? map : Catalog.Clean(e.World).Replace(" ", ""))
                    + (string.IsNullOrWhiteSpace(e.Token) ? "" : " +sv_setsteamaccount " + Regex.Replace(e.Token, "[^0-9A-Za-z]", ""))
                    + " +hostname " + Q(e.Name) + " +sv_password " + Q(e.Password) + " +rcon_password " + Q(e.RconPassword) + " -condebug"
                    + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim())
            };
        }

        public static GameDef Tf2()
        {
            return Srcds("tf2", 232250, 440, "tf", "Team Fortress 2", "TF", "Deux équipes, neuf classes, des cartes à objectifs.", new[] { C("#B45309"), C("#1D4ED8") }, 12, 24, 100,
                "ctf_2fort", new[] { "ctf_2fort", "cp_dustbowl", "pl_badwater", "pl_upward", "koth_harvest_final", "koth_viaduct", "cp_badlands", "cp_granary", "cp_gorge", "ctf_turbine", "pl_goldrush", "plr_hightower", "mvm_decoy" },
                440, "Team Fortress 2 est gratuit : tes potes n'ont rien à acheter. Le mode se choisit par la carte (ctf_, cp_, pl_, koth_, mvm_…). Pour une carte du Workshop : une ligne workshop/NUMÉRO dans mapcycle.txt (Réglages → Fichiers de config), le serveur et les joueurs la téléchargent depuis Steam.");
        }

        public static GameDef Css()
        {
            return Srcds("css", 232330, 240, "cstrike", "Counter-Strike: Source", "CS", "Le Counter-Strike de 2004 : désamorçage, otages et cartes communautaires.", new[] { C("#CA8A04"), C("#334155") }, 3, 16, 64,
                "de_dust2", new[] { "de_dust2", "de_dust", "de_inferno", "de_nuke", "de_train", "de_aztec", "de_cbble", "de_piranesi", "de_prodigy", "de_tides", "de_port", "de_chateau",
                    "cs_office", "cs_italy", "cs_assault", "cs_militia", "cs_compound", "cs_havana" },
                240, "Les modes communautaires (surf, bhop, zombie, jailbreak…) passent par des cartes à poser dans cstrike\\maps et des plugins SourceMod.");
        }

        public static GameDef Dods()
        {
            return Srcds("dods", 232290, 300, "dod", "Day of Defeat: Source", "DD", "Seconde Guerre mondiale en équipes : Alliés contre Axe, capture de drapeaux.", new[] { C("#4D7C0F"), C("#57534E") }, 3, 24, 32,
                "dod_anzio", new[] { "dod_anzio", "dod_argentan", "dod_avalanche", "dod_colmar", "dod_donner", "dod_flash", "dod_jagd", "dod_kalt", "dod_palermo" },
                300, "Les cartes communautaires se posent dans dod\\maps, les plugins passent par SourceMod.");
        }

        // ================================================================== The Forest

        public static GameDef TheForest()
        {
            return new GameDef
            {
                SaveDirs = new[] { "donnees" },
                Id = "theforest", SteamGame = 242760, Name = "The Forest", Short = "FO", Colors = new[] { C("#166534"), C("#78350F") },
                Blurb = "Survie après un crash d'avion, sur une péninsule habitée par des cannibales.",
                JoinOffset = 0, JoinHow = "Multijoueur → Serveurs dédiés → cherche « {n} »",
                AppId = 556450, SizeGo = 4, Ram = "2 à 4 Go",
                DefaultPort = 27015, DefaultPlayers = 8, MaxPlayersLimit = 8,
                Ports = new[] { new PortDef("Jeu", 0, true, false), new PortDef("Liste des serveurs", 1, true, false), new PortDef("Steam", -18249, true, false) },
                QueryOffset = 1,
                Rcon = RconKind.None, Stop = StopKind.CtrlC, StopWaitSeconds = 30,
                HasPassword = true, HasToken = true,
                TokenLabel = "Jeton de serveur Steam (conseillé)",
                TokenHint = "À créer sur steamcommunity.com/dev/managegameservers (appli 242760). Le serveur démarre sans, mais plusieurs hébergeurs disent que sans jeton la progression n'est pas sauvegardée : mets-en un.",
                Exe = "TheForestDedicatedServer.exe", NetExes = new[] { "TheForestDedicatedServer.exe" },
                ReadyPattern = "Game autosave started",
                ConfigFiles = new[] { "donnees\\config.cfg" },
                ModsFolder = null,
                ModsNote = "Le serveur dédié de The Forest ne charge pas de mods : ModAPI ne s'installe que sur le jeu des joueurs, et seuls les mods prévus pour marcher sans le serveur fonctionnent.",
                Note = "Le serveur n'a pas de console. Un admin (celui qui rejoint avec le mot de passe admin, visible dans les réglages) tape dans le chat du jeu : /save pour sauvegarder, /shutdown pour arrêter proprement. Évite /restart : il efface la sauvegarde. Arrêté d'ici, le serveur perd ce qui a été fait depuis la dernière sauvegarde automatique.",
                Log = e => Path.Combine(e.Dir, "donnees", "serveur.log"),
                Prepare = e => Directory.CreateDirectory(Path.Combine(e.Dir, "donnees")),
                Args = e => "-batchmode -dedicated -nographics -nosteamclient -logfile " + Q(Path.Combine(e.Dir, "donnees", "serveur.log")) + " -serverip 0.0.0.0 -serversteamport " + (e.Port - 18249) + " -servergameport " + e.Port + " -serverqueryport " + (e.Port + 1)
                    + " -servername " + Q(e.Name) + " -serverplayers " + e.MaxPlayers
                    + (string.IsNullOrEmpty(e.Password) ? "" : " -serverpassword " + Q(e.Password))
                    + (string.IsNullOrEmpty(e.AdminPassword) ? "" : " -serverpassword_admin " + Q(e.AdminPassword))
                    + (string.IsNullOrWhiteSpace(e.Token) ? "" : " -serversteamaccount " + Regex.Replace(e.Token, "[^0-9A-Za-z]", ""))
                    + " -savefolderpath " + Q(Path.Combine(e.Dir, "donnees").Replace('\\', '/') + "/") + " -configfilepath " + Q(Path.Combine(e.Dir, "donnees", "config.cfg").Replace('\\', '/'))
                    + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim())
            };
        }

        // ================================================================== Ark: Survival Evolved

        public const string ArkSeIni = "ShooterGame\\Saved\\Config\\WindowsServer\\GameUserSettings.ini";

        /// <summary>Écrit ActiveMods dans GameUserSettings.ini : les numéros Workshop actifs, dans l'ordre de la liste.</summary>
        public static void ArkSeApplyMods(ServerEntry e)
        {
            if (!Directory.Exists(e.Dir)) return;
            var ids = Workshop.Active(e).Select(m => m.Id).Where(id => Regex.IsMatch(id ?? "", "^[0-9]+$")).ToList();
            string p = Path.Combine(e.Dir, ArkSeIni);
            if (ids.Count == 0 && !File.Exists(p)) return;
            DstIni(p, new[] { "ServerSettings", "ActiveMods", string.Join(",", ids) });

            // Game.ini [ModInstaller] : la liste que le serveur télécharge lui-même (-automanagedmods)
            string gp = Path.Combine(e.Dir, "ShooterGame", "Saved", "Config", "WindowsServer", "Game.ini");
            string old = File.Exists(gp) ? File.ReadAllText(gp) : "";
            string neu = ArkSeModInstaller(old, ids);
            if (neu != old) { Directory.CreateDirectory(Path.GetDirectoryName(gp)); File.WriteAllText(gp, neu, new UTF8Encoding(false)); }

            // le serveur cherche SteamCMD dans son propre dossier pour télécharger les mods
            try
            {
                string src = Path.Combine(Servers.SteamCmdDir, "steamcmd.exe");
                string dst = Path.Combine(e.Dir, "Engine", "Binaries", "ThirdParty", "SteamCMD", "Win64", "steamcmd.exe");
                if (ids.Count > 0 && File.Exists(src) && !File.Exists(dst) && Directory.Exists(Path.Combine(e.Dir, "Engine", "Binaries")))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Copy(src, dst);
                }
            }
            catch { }
        }

        /// <summary>Remplace la section [ModInstaller] d'un Game.ini : une ligne ModIDS par mod. Le reste du fichier ne bouge pas.</summary>
        public static string ArkSeModInstaller(string text, List<string> ids)
        {
            string rest = Regex.Replace(text ?? "", @"(?ms)^\[ModInstaller\][^\r\n]*\r?\n(?:(?!\[)[^\r\n]*(?:\r?\n|$))*", "");
            if (ids.Count == 0) return rest;
            if (rest.Length > 0 && !rest.EndsWith("\n")) rest += "\r\n";
            return rest + "[ModInstaller]\r\n" + string.Join("", ids.Select(id => "ModIDS=" + id + "\r\n"));
        }

        public static GameDef ArkSe()
        {
            return new GameDef
            {
                SaveDirs = new[] { "ShooterGame\\Saved\\SavedArks", "ShooterGame\\Saved\\Config\\WindowsServer" }, SaveCommand = "SaveWorld", SayCommand = "ServerChat {m}",
                Id = "arkse", SteamGame = 346110, Name = "Ark: Survival Evolved", Short = "AE", Colors = new[] { C("#0F766E"), C("#A16207") },
                Blurb = "L'Ark d'origine : survie avec dinosaures, douze cartes et les mods du Workshop.",
                JoinOffset = 0, JoinHow = "Rejoindre ARK → filtre « Serveurs non officiels » → cherche « {n} »",
                AppId = 376030, SizeGo = 20, Ram = "6 à 10 Go",
                QueryOffset = AbioticQuery,
                DefaultPort = 7777, DefaultRcon = 27020, DefaultPlayers = 20, MaxPlayersLimit = 70,
                Ports = new[] { new PortDef("Jeu", 0, true, false), new PortDef("Jeu (second)", 1, true, false), new PortDef("Liste des serveurs", AbioticQuery, true, false) },
                Rcon = RconKind.Source, Stop = StopKind.SourceRcon, StopCommands = new[] { "SaveWorld", "DoExit" }, StopWaitSeconds = 120,
                HasPassword = true,
                WorldLabel = "Carte", WorldDefault = "TheIsland",
                WorldChoices = new[] { "TheIsland", "TheCenter", "ScorchedEarth_P", "Ragnarok", "Aberration_P", "Extinction", "Valguero_P", "Genesis", "CrystalIsles", "Gen2", "LostIsland", "Fjordur", "Aquatica" },
                ConfigFiles = new[] { ArkSeIni, "ShooterGame\\Saved\\Config\\WindowsServer\\Game.ini" },
                ModsFolder = null,
                Exe = "ShooterGame\\Binaries\\Win64\\ShooterGameServer.exe", NetExes = new[] { "ShooterGame\\Binaries\\Win64\\ShooterGameServer.exe" },
                Note = "Le premier démarrage est long (plusieurs minutes), et encore plus avec des mods. Les cartes des extensions payantes demandent que les joueurs aient l'extension.",
                Log = e => Path.Combine(e.Dir, "ShooterGame", "Saved", "Logs", "ShooterGame.log"),
                Prepare = ArkSeApplyMods,
                Args = e =>
                {
                    string map = string.IsNullOrWhiteSpace(e.World) ? "TheIsland" : Catalog.Clean(e.World).Replace(" ", "");
                    string url = map + "?listen?SessionName=" + Catalog.Clean(e.Name) + (string.IsNullOrEmpty(e.Password) ? "" : "?ServerPassword=" + Catalog.Clean(e.Password))
                        + "?ServerAdminPassword=" + e.RconPassword + "?RCONEnabled=True?RCONPort=" + e.RconPort
                        + "?Port=" + e.Port + "?QueryPort=" + (e.Port + AbioticQuery) + "?MaxPlayers=" + e.MaxPlayers;
                    return "\"" + url + "\" -server -log -servergamelog" + (Workshop.Active(e).Any() ? " -automanagedmods" : "")
                        + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim());
                }
            };
        }

        // ================================================================== contrôles (sans réseau)

        public static void Tests3(string root, Action<bool, string> check)
        {
            var t = new ServerEntry { Id = "t-tf2", Game = "tf2", Name = "2Fort du vendredi", Dir = Path.Combine(root, "tf2-t"), Port = 27015, RconPort = 27015, RconPassword = "rc", Password = "pw", MaxPlayers = 24, World = "pl_upward", Token = "ABC-123",
                Options = new Dictionary<string, string>() };
            string ta = Catalog.Get("tf2").Args(t);
            check(ta.Contains("-game tf ") && ta.Contains("+map pl_upward") && ta.Contains("+sv_setsteamaccount ABC123") && ta.Contains("+maxplayers 24"), "Team Fortress 2 : dossier du jeu, carte, jeton et joueurs dans la ligne de commande");
            t.Game = "css"; t.World = ""; t.Token = "";
            string ca = Catalog.Get("css").Args(t);
            check(ca.Contains("-game cstrike ") && ca.Contains("+map de_dust2") && !ca.Contains("sv_setsteamaccount"), "Counter-Strike: Source : carte par défaut, pas de jeton quand il est vide");
            check(SourceGameDir("tf2") == "tf" && SourceGameDir("dods") == "dod" && Catalog.Get("dods").Args(t).Contains("-game dod ") && SourceGameDir("css") == "cstrike" && SourceGameDir("l4d2") == "left4dead2" && SourceGameDir("rust") == null, "Jeux Source : dossier de SourceMod trouvé pour chaque jeu");

            var f = new ServerEntry { Id = "t-forest", Game = "theforest", Name = "La péninsule", Dir = Path.Combine(root, "forest-t"), Port = 27015, MaxPlayers = 8, Password = "pw", AdminPassword = "adm", Options = new Dictionary<string, string>() };
            var fg = Catalog.Get("theforest");
            string fa = fg.Args(f);
            check(fa.Contains("-serversteamport 8766") && fa.Contains("-servergameport 27015") && fa.Contains("-serverqueryport 27016") && fa.Contains("-serverpassword_admin \"adm\"") && fa.Contains("-savefolderpath"),
                "The Forest : trois ports (8766, 27015, 27016), mots de passe et dossier de sauvegarde dans la ligne de commande");

            var a = new ServerEntry { Id = "t-arkse", Game = "arkse", Name = "Ile entre potes", Dir = Path.Combine(root, "arkse-t"), Port = 7777, RconPort = 27020, RconPassword = "rc", MaxPlayers = 20, World = "Ragnarok",
                Options = new Dictionary<string, string>(),
                Workshop = new List<WorkshopMod> { new WorkshopMod { Id = "731604991", Title = "Structures Plus", On = true }, new WorkshopMod { Id = "1404697612", Title = "Awesome SpyGlass", On = false }, new WorkshopMod { Id = "895711211", Title = "Classic Flyers", On = true } } };
            Directory.CreateDirectory(Path.Combine(a.Dir, "ShooterGame", "Saved", "Config", "WindowsServer"));
            File.WriteAllText(Path.Combine(a.Dir, ArkSeIni), "[ServerSettings]\r\nXPMultiplier=2.0\r\n");
            ArkSeApplyMods(a);
            string gus = File.ReadAllText(Path.Combine(a.Dir, ArkSeIni));
            string gi = ArkSeModInstaller("[/script/shootergame.shootergamemode]\r\nMatingIntervalMultiplier=0.5\r\n[ModInstaller]\r\nModIDS=111\r\nModIDS=222\r\n[Autre]\r\nA=1\r\n", new List<string> { "731604991", "895711211" });
            check(!gi.Contains("ModIDS=111") && gi.Contains("ModIDS=731604991\r\nModIDS=895711211") && gi.Contains("MatingIntervalMultiplier=0.5") && gi.Contains("[Autre]\r\nA=1")
                && File.ReadAllText(Path.Combine(a.Dir, "ShooterGame", "Saved", "Config", "WindowsServer", "Game.ini")).Contains("ModIDS=895711211"),
                "Ark: Survival Evolved : liste de téléchargement des mods refaite dans Game.ini, le reste gardé");
            check(SettingsReader.IniGet(gus, "ServerSettings", "ActiveMods") == "731604991,895711211" && SettingsReader.IniGet(gus, "ServerSettings", "XPMultiplier") == "2.0",
                "Ark: Survival Evolved : mods actifs écrits dans l'ordre, autres réglages gardés");
            string aa = Catalog.Get("arkse").Args(a);
            check(aa.Contains("Ragnarok?listen") && aa.Contains("?Port=7777") && aa.Contains("?QueryPort=27015") && aa.Contains("?RCONPort=27020") && aa.Contains("-automanagedmods"),
                "Ark: Survival Evolved : carte, ports et téléchargement des mods dans la ligne de commande");
            a.Workshop.Clear();
            check(!Catalog.Get("arkse").Args(a).Contains("-automanagedmods"), "Ark: Survival Evolved : sans mod, pas de téléchargement de mods au démarrage");
        }
    }
}
