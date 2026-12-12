using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace MyDashboard.ServeursApp
{
    /// <summary>Unturned et Soulmask.</summary>
    public static partial class MoreGames
    {
        // ================================================================== Unturned

        public const string UntDir = "Servers\\MyDashboard";

        static readonly string[] untManaged = { "name", "port", "maxplayers", "password", "map", "owner", "gslt", "pve", "cheats", "whitelisted", "hide_admins", "filter", "gold", "welcome" };

        /// <summary>Commands.dat : nos lignes sont refaites, toutes les autres (dont celles de la page Réglages) sont gardées.</summary>
        public static string UntCommands(string old, ServerEntry e)
        {
            var keep = (old ?? "").Replace("\r", "").Split('\n').Where(l =>
            {
                string w = l.Trim().Split(' ')[0].ToLowerInvariant();
                return !untManaged.Contains(w);
            }).ToList();
            while (keep.Count > 0 && keep[keep.Count - 1].Trim().Length == 0) keep.RemoveAt(keep.Count - 1);
            var l2 = new List<string>();
            l2.Add("Name " + Catalog.Clean(e.Name));
            l2.Add("Port " + e.Port);
            l2.Add("MaxPlayers " + e.MaxPlayers);
            if (!string.IsNullOrEmpty(e.Password)) l2.Add("Password " + Catalog.Clean(e.Password));
            l2.Add("Map " + (string.IsNullOrWhiteSpace(e.World) ? "PEI" : Catalog.Clean(e.World)));
            string owner = Regex.Replace(Catalog.O(e, "owner"), "[^0-9]", "");
            if (owner.Length == 17) l2.Add("Owner " + owner);
            string token = Regex.Replace(e.Token ?? "", "[^0-9A-Za-z]", "");
            if (token.Length > 0) l2.Add("GSLT " + token);
            if (Catalog.B(e, "pve")) l2.Add("PvE");
            if (Catalog.B(e, "cheats")) l2.Add("Cheats");
            if (Catalog.B(e, "whitelisted")) l2.Add("Whitelisted");
            if (Catalog.B(e, "hideadmins")) l2.Add("Hide_Admins");
            if (Catalog.B(e, "filter")) l2.Add("Filter");
            if (Catalog.B(e, "gold")) l2.Add("Gold");
            string welcome = Catalog.Clean(Catalog.O(e, "welcome")).Replace("/", " ").Trim();
            if (welcome.Length > 0) l2.Add("Welcome " + welcome);
            return string.Join("\r\n", l2.Concat(keep)) + "\r\n";
        }

        /// <summary>WorkshopDownloadConfig.json : la liste que le serveur télécharge lui-même. Les autres clés sont gardées.</summary>
        public static void UntApplyMods(ServerEntry e)
        {
            if (!Directory.Exists(e.Dir)) return;
            string p = Path.Combine(e.Dir, UntDir, "WorkshopDownloadConfig.json");
            var ids = Workshop.Active(e).Select(m => m.Id).Where(id => Regex.IsMatch(id ?? "", "^[0-9]{1,18}$")).Select(id => (object)long.Parse(id)).ToArray();
            if (ids.Length == 0 && !File.Exists(p)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            string old = File.Exists(p) ? File.ReadAllText(p) : "";
            File.WriteAllText(p, Settings.JsonWritePaths(old, new[] { new KeyValuePair<string[], object>(new[] { "File_IDs" }, ids) }), new UTF8Encoding(false));
        }

        public static void UntPrepare(ServerEntry e)
        {
            string p = Path.Combine(e.Dir, UntDir, "Server", "Commands.dat");
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllText(p, UntCommands(File.Exists(p) ? File.ReadAllText(p) : "", e), new UTF8Encoding(false));
            UntApplyMods(e);
        }

        public static GameDef Unturned()
        {
            return new GameDef
            {
                SaveDirs = new[] { UntDir },
                Id = "unturned", SteamGame = 304930, Name = "Unturned", Short = "UN", Colors = new[] { C("#15803D"), C("#365314") },
                Blurb = "Survie aux zombies en cubes, gratuit, avec les cartes et mods du Workshop.",
                JoinOffset = 0, JoinHow = "Jouer → Serveurs → Se connecter directement : {a}",
                AppId = 1110390, SizeGo = 4, Ram = "2 à 4 Go",
                DefaultPort = 27015, DefaultRcon = 0, DefaultPlayers = 12, MaxPlayersLimit = 48,
                Ports = new[] { new PortDef("Liste des serveurs", 0, true, false), new PortDef("Jeu", 1, true, false) },
                Rcon = RconKind.Typed, Stop = StopKind.Typed, StopCommands = new[] { "Save", "Shutdown" }, StopWaitSeconds = 45,
                SaveCommand = "Save", SayCommand = "Say {m}", SaveWaitSeconds = 3,
                HasPassword = true, HasToken = true,
                TokenLabel = "Jeton GSLT (pour apparaître dans la liste)",
                TokenHint = "Sans jeton, le serveur est caché de la liste Internet : tes potes rejoignent quand même par l'adresse. À créer sur steamcommunity.com/dev/managegameservers (appli 304930).",
                WorldLabel = "Carte", WorldDefault = "PEI", WorldChoices = new[] { "PEI", "Washington", "Yukon", "Russia", "Germany" },
                Options = new[] {
                    OptionDef.Text("owner", "Ton SteamID (propriétaire)", "", "Les 17 chiffres de ton compte Steam : tu es admin dès la première connexion."),
                    OptionDef.Bool("pve", "Mode PvE (pas de combat entre joueurs)", false, null),
                    OptionDef.Bool("cheats", "Commandes de triche pour les admins", false, "Donner des objets, des véhicules, de l'expérience…"),
                    OptionDef.Bool("whitelisted", "Liste blanche : seuls les joueurs autorisés entrent", false, "On autorise un joueur avec la commande Permit dans la console."),
                    OptionDef.Bool("hideadmins", "Cacher qui est admin", false, null),
                    OptionDef.Bool("filter", "Refuser les noms avec des caractères spéciaux", false, null),
                    OptionDef.Bool("gold", "Réservé aux joueurs « Gold »", false, null),
                    OptionDef.Text("welcome", "Message d'accueil", "", "Affiché dans le chat quand un joueur arrive.") },
                ConfigFiles = new[] { UntDir + "\\Server\\Commands.dat", UntDir + "\\Config.json", UntDir + "\\WorkshopDownloadConfig.json", UntDir + "\\Server\\Adminlist.dat" },
                ModsFolder = null,
                Exe = "Unturned.exe", NetExes = new[] { "Unturned.exe" },
                ReadyPattern = @"Loading level: 100%",
                Note = "Le serveur ne sauvegarde pas tout seul pendant la partie : sauvegarde d'ici de temps en temps (il sauvegarde aussi à l'arrêt). Les cartes hors des cinq de base (Elver, Arid, Kuwait, Buak, Hawaii…) viennent du Workshop : ajoute-les dans Mods, puis écris leur nom dans « Carte ». Les plugins (Rocket, OpenMod) se posent dans le dossier Modules du serveur.",
                Log = e => Path.Combine(e.Dir, "Logs", "Server_MyDashboard.log"),
                Prepare = UntPrepare,
                Args = e => "-batchmode -nographics -UseLegacyJsonGameplayConfig" + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim()) + " +InternetServer/MyDashboard"
            };
        }

        // ================================================================== Soulmask

        public static void SoulPrepare(ServerEntry e)
        {
            // le serveur a besoin de trois fichiers de Steam à côté de lui quand Steam n'est pas installé pour lui
            try
            {
                string dst = Path.Combine(e.Dir, "WS", "Binaries", "Win64");
                if (!Directory.Exists(dst)) return;
                foreach (var n in new[] { "steamclient64.dll", "tier0_s64.dll", "vstdlib_s64.dll" })
                {
                    string src = Path.Combine(Servers.SteamCmdDir, n);
                    if (File.Exists(src) && !File.Exists(Path.Combine(dst, n))) File.Copy(src, Path.Combine(dst, n));
                }
            }
            catch { }
        }

        public static GameDef Soulmask()
        {
            return new GameDef
            {
                SaveDirs = new[] { "WS\\Saved\\Worlds", "WS\\Saved\\GameplaySettings" }, SayCommand = "say {m}",
                QueryOffset = AbioticQuery - 1000,
                Id = "soulmask", SteamGame = 2646460, Name = "Soulmask", Short = "SM", Colors = new[] { C("#B45309"), C("#064E3B") },
                Blurb = "Survie tribale : masques, tribu à recruter et à faire travailler, jusqu'à 20 joueurs et plus.",
                JoinOffset = 0, JoinHow = "Jeu en ligne → Serveurs privés → cherche « {n} », ou connexion directe : {a}",
                AppId = 3017310, SizeGo = 20, Ram = "12 à 16 Go",
                DefaultPort = 8777, DefaultRcon = 18888, DefaultPlayers = 20, MaxPlayersLimit = 70,
                Ports = new[] { new PortDef("Jeu", 0, true, false), new PortDef("Liste des serveurs", AbioticQuery - 1000, true, false) },
                Rcon = RconKind.Telnet, Stop = StopKind.Telnet, StopCommands = new[] { "shutdown 5" }, StopWaitSeconds = 120,
                HasPassword = true,
                WorldLabel = "Carte", WorldDefault = "Level01_Main", WorldChoices = new[] { "Level01_Main", "DLC_Level01_Main" },
                ConfigFiles = new[] { "WS\\Saved\\GameplaySettings\\GameXishu.json", "WS\\Saved\\Config\\WindowsServer\\Engine.ini" },
                ModsFolder = null,
                Exe = "WS\\Binaries\\Win64\\WSServer-Win64-Shipping.exe", NetExes = new[] { "WS\\Binaries\\Win64\\WSServer-Win64-Shipping.exe" },
                Env = new Dictionary<string, string> { { "SteamAppId", "2646460" } },
                Note = "Level01_Main est la carte de base, DLC_Level01_Main celle de l'extension (les joueurs doivent l'avoir). Pour être admin en jeu : ouvre la console et tape gm key suivi du mot de passe admin (visible dans les réglages). Le démarrage prend plus de deux minutes. Les réglages de jeu (expérience, récolte, invasions…) n'apparaissent dans le fichier qu'après un premier démarrage.",
                Log = e => Path.Combine(e.Dir, "WS", "Saved", "Logs", "WS.log"),
                Prepare = SoulPrepare,
                Args = e =>
                {
                    string map = e.World == "DLC_Level01_Main" ? "DLC_Level01_Main" : "Level01_Main";
                    var ids = Workshop.Active(e).Select(m => m.Id).Where(id => Regex.IsMatch(id ?? "", "^[0-9]+$")).ToList();
                    return map + " -server -log -UTF8Output -forcepassthrough -MULTIHOME=0.0.0.0 -Port=" + e.Port + " -QueryPort=" + (e.Port + AbioticQuery - 1000) + " -EchoPort=" + e.RconPort
                        + " -SteamServerName=" + Q(e.Name) + " -MaxPlayers=" + e.MaxPlayers
                        + (string.IsNullOrEmpty(e.Password) ? "" : " -PSW=" + Q(e.Password))
                        + (string.IsNullOrEmpty(e.AdminPassword) ? "" : " -adminpsw=" + Q(e.AdminPassword))
                        + (ids.Count > 0 ? " -mod=\"" + string.Join(",", ids) + "\"" : "")
                        + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim());
                }
            };
        }

        public static void Tests5(string root, Action<bool, string> check)
        {
            var u = new ServerEntry { Id = "t-unt", Game = "unturned", Name = "Zombies en cubes", Dir = Path.Combine(root, "unt-t"), Port = 27015, MaxPlayers = 12, Password = "pw", World = "Washington", Token = "ABC123",
                Options = new Dictionary<string, string> { { "pve", "true" }, { "owner", "76561198000000001" }, { "welcome", "Salut / bienvenue" } },
                Workshop = new List<WorkshopMod> { new WorkshopMod { Id = "2136497468", Title = "Elver", On = true }, new WorkshopMod { Id = "2683620106", Title = "Arid", On = false } } };
            Directory.CreateDirectory(Path.Combine(u.Dir, UntDir, "Server"));
            File.WriteAllText(Path.Combine(u.Dir, UntDir, "Server", "Commands.dat"), "Name Ancien\r\nPvE\r\nCheats\r\n// MyDashboard\r\nMode Hard\r\nLoadout 255/15/15\r\n");
            File.WriteAllText(Path.Combine(u.Dir, UntDir, "WorkshopDownloadConfig.json"), "{\"File_IDs\":[1],\"Should_Monitor_Updates\":false}");
            UntPrepare(u);
            string cd = File.ReadAllText(Path.Combine(u.Dir, UntDir, "Server", "Commands.dat"));
            check(cd.Contains("Name Zombies en cubes\r\n") && !cd.Contains("Ancien") && cd.Contains("\r\nPvE\r\n") && !cd.Contains("Cheats") && cd.Contains("Map Washington") && cd.Contains("Owner 76561198000000001")
                && cd.Contains("GSLT ABC123") && cd.Contains("Welcome Salut   bienvenue") && cd.Contains("Mode Hard") && cd.Contains("Loadout 255/15/15"),
                "Unturned : Commands.dat refait (nom, carte, PvE, jeton), les autres lignes gardées");
            string wd = File.ReadAllText(Path.Combine(u.Dir, UntDir, "WorkshopDownloadConfig.json"));
            check(Regex.IsMatch(wd, "\"File_IDs\"\\s*:\\s*\\[\\s*2136497468\\s*\\]") && Regex.IsMatch(wd, "\"Should_Monitor_Updates\"\\s*:\\s*false"), "Unturned : liste des mods à télécharger écrite, autres clés gardées");
            string ua = Catalog.Get("unturned").Args(u);
            check(ua.EndsWith("+InternetServer/MyDashboard") && ua.Contains("-UseLegacyJsonGameplayConfig"), "Unturned : identifiant du serveur en dernier sur la ligne de commande");

            var s = new ServerEntry { Id = "t-soul", Game = "soulmask", Name = "Tribu du masque", Dir = Path.Combine(root, "soul-t"), Port = 8777, RconPort = 18888, MaxPlayers = 20, Password = "pw", AdminPassword = "adm", World = "DLC_Level01_Main",
                Options = new Dictionary<string, string>(), Workshop = new List<WorkshopMod> { new WorkshopMod { Id = "3300000001", Title = "A", On = true }, new WorkshopMod { Id = "3300000002", Title = "B", On = true } } };
            string sa = Catalog.Get("soulmask").Args(s);
            check(sa.StartsWith("DLC_Level01_Main -server") && sa.Contains("-Port=8777") && sa.Contains("-QueryPort=27015") && sa.Contains("-EchoPort=18888") && sa.Contains("-adminpsw=\"adm\"") && sa.Contains("-mod=\"3300000001,3300000002\""),
                "Soulmask : carte, ports, mot de passe admin et mods dans la ligne de commande");

            // réglages de jeu de Soulmask : la même clé dans les trois blocs
            string gx = "{\"0\":{\"ExpRatio\":1,\"RuQinKaiGuan\":1},\"1\":{\"ExpRatio\":1,\"RuQinKaiGuan\":1},\"2\":{\"ExpRatio\":1,\"RuQinKaiGuan\":1}}";
            string gx2 = Settings.JsonAll(gx, new[] { new KeyValuePair<string, object>("ExpRatio", 3.0), new KeyValuePair<string, object>("RuQinKaiGuan", 0) });
            check(Regex.Matches(gx2, "\"ExpRatio\"\\s*:\\s*3").Count == 3 && Regex.Matches(gx2, "\"RuQinKaiGuan\"\\s*:\\s*0").Count == 3, "Soulmask : un réglage de jeu est écrit dans les trois blocs du fichier");
        }
    }
}
