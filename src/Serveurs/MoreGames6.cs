using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Media;

namespace MyDashboard.ServeursApp
{
    /// <summary>Astroneer.</summary>
    public static partial class MoreGames
    {
        // ================================================================== Astroneer

        public const string AstroIni = "Astro\\Saved\\Config\\WindowsServer\\AstroServerSettings.ini";
        const string AstroSection = "/Script/Astro.AstroServerSettings";

        public static void AstroPrepare(ServerEntry e)
        {
            string cfg = Path.Combine(e.Dir, "Astro", "Saved", "Config", "WindowsServer");
            var items = new List<string[]> {
                new[] { AstroSection, "ServerName", Catalog.Clean(e.Name) },
                new[] { AstroSection, "ServerPassword", Catalog.Clean(e.Password ?? "") },
                new[] { AstroSection, "MaximumPlayerCount", e.MaxPlayers.ToString() },
                new[] { AstroSection, "ConsolePort", e.RconPort.ToString() },
                new[] { AstroSection, "ConsolePassword", Regex.Replace(e.RconPassword ?? "", "[^A-Za-z0-9]", "") } };
            string owner = Catalog.Clean(Catalog.O(e, "owner")).Trim();
            if (owner.Length > 0) items.Add(new[] { AstroSection, "OwnerName", owner });
            string ip = Regex.Replace(Catalog.O(e, "publicip"), "[^0-9.]", "");
            if (ip.Length > 0) items.Add(new[] { AstroSection, "PublicIP", ip });
            string save = Regex.Replace(Catalog.Clean(e.World ?? ""), "[^A-Za-z0-9_\\-]", "");
            if (save.Length > 0) items.Add(new[] { AstroSection, "ActiveSaveFileDescriptiveName", save });
            DstIni(Path.Combine(cfg, "AstroServerSettings.ini"), items.ToArray());
            DstIni(Path.Combine(cfg, "Engine.ini"), new[] { "URL", "Port", e.Port.ToString() });
        }

        /// <summary>Réponse de DSListPlayers : seulement ceux qui sont en jeu.</summary>
        public static List<PlayerInfo> ParseAstro(string s)
        {
            var l = new List<PlayerInfo>();
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            foreach (var line in (s ?? "").Replace("\r", "").Split('\n'))
            {
                int i = line.IndexOf("{\"playerInfo\"", StringComparison.Ordinal);
                if (i < 0) continue;
                try
                {
                    var root = js.DeserializeObject(line.Substring(i)) as Dictionary<string, object>;
                    foreach (var p in ((object[])root["playerInfo"]).OfType<Dictionary<string, object>>())
                    {
                        if (!(p.ContainsKey("inGame") && p["inGame"] is bool && (bool)p["inGame"])) continue;
                        string name = Convert.ToString(p.ContainsKey("playerName") ? p["playerName"] : "");
                        string guid = Convert.ToString(p.ContainsKey("playerGuid") ? p["playerGuid"] : "");
                        if (guid.Length == 0) continue;
                        string cat = Convert.ToString(p.ContainsKey("playerCategory") ? p["playerCategory"] : "");
                        l.Add(new PlayerInfo { Id = guid, BanId = name, Name = name + (cat == "Owner" ? " (propriétaire)" : cat == "Admin" ? " (admin)" : "") });
                    }
                }
                catch { }
            }
            return l;
        }

        public static GameDef Astroneer()
        {
            return new GameDef
            {
                SaveDirs = new[] { "Astro\\Saved\\SaveGames", "Astro\\Saved\\Config\\WindowsServer" }, SaveCommand = "DSSaveGame", SaveWaitSeconds = 3,
                Id = "astroneer", SteamGame = 361420, Name = "Astroneer", Short = "AS", Colors = new[] { C("#7C3AED"), C("#0891B2") },
                Blurb = "Exploration et construction sur des planètes, jusqu'à 8 joueurs.",
                JoinOffset = 0, JoinHow = "Menu principal → Serveurs dédiés → Ajouter un serveur : {a}",
                AppId = 728470, SizeGo = 4, Ram = "2 à 4 Go",
                DefaultPort = 8777, DefaultRcon = 1234, DefaultPlayers = 8, MaxPlayersLimit = 8,
                Ports = new[] { new PortDef("Jeu", 0, true, false) },
                Rcon = RconKind.Plain, Stop = StopKind.Telnet, StopCommands = new[] { "DSSaveGame", "DSServerShutdown" }, StopWaitSeconds = 60,
                HasPassword = true,
                WorldLabel = "Nom de la partie", WorldDefault = "SAVE_1",
                Options = new[] {
                    OptionDef.Text("owner", "Ton nom Steam (propriétaire du serveur)", "", "Le premier joueur qui se connecte avec ce nom devient propriétaire et peut gérer le serveur en jeu. Écris-le exactement comme sur Steam."),
                    OptionDef.Text("publicip", "Adresse IP publique", "", "Vide = le serveur la trouve tout seul. À remplir seulement si tes potes n'arrivent pas à rejoindre.") },
                ConfigFiles = new[] { AstroIni, "Astro\\Saved\\Config\\WindowsServer\\Engine.ini" },
                ModsFolder = "Astro\\Saved\\Paks",
                ModsNote = "Les mods sont des fichiers .pak. Poser les .pak ne suffit pas toujours : beaucoup de mods demandent le fichier « intégré » fabriqué par AstroModLoader. Le plus sûr : règle tes mods dans AstroModLoader sur ton jeu, puis copie ici tout le contenu de %localappdata%\\Astro\\Saved\\Paks, fichier 999-AstroModIntegrator_P.pak compris. À refaire à chaque mise à jour du jeu. Les joueurs doivent avoir les mêmes mods.",
                Exe = "AstroServer.exe", NetExes = new[] { "Astro\\Binaries\\Win64\\AstroServer-Win64-Shipping.exe" },
                Note = "Change les réglages serveur arrêté : le serveur réécrit ses fichiers en s'éteignant. Ne mets pas « net.AllowEncryption=False » chez les joueurs : ce vieux contournement empêche de rejoindre un serveur Windows.",
                Log = e => Path.Combine(e.Dir, "Astro", "Saved", "Logs", "Astro.log"),
                Prepare = AstroPrepare,
                Args = e => "-log" + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim())
            };
        }

        public static void Tests4(string root, Action<bool, string> check)
        {
            var a = new ServerEntry { Id = "t-astro", Game = "astroneer", Name = "Base Sylva", Dir = Path.Combine(root, "astro-t"), Port = 8777, RconPort = 1234, RconPassword = "Rc-0n!", Password = "pw", MaxPlayers = 6, World = "SAVE_1",
                Options = new Dictionary<string, string> { { "owner", "scotty" } } };
            string cfg = Path.Combine(a.Dir, "Astro", "Saved", "Config", "WindowsServer");
            Directory.CreateDirectory(cfg);
            File.WriteAllText(Path.Combine(cfg, "AstroServerSettings.ini"), "[/Script/Astro.AstroServerSettings]\r\nPublicIP=1.2.3.4\r\nServerGuid=ABC\r\nPlayerProperties=(PlayerFirstJoinName=\"scotty\",PlayerCategory=Owner)\r\n");
            AstroPrepare(a);
            string ini = File.ReadAllText(Path.Combine(cfg, "AstroServerSettings.ini"));
            check(SettingsReader.IniGet(ini, AstroSection, "ServerName") == "Base Sylva" && SettingsReader.IniGet(ini, AstroSection, "ConsolePort") == "1234" && SettingsReader.IniGet(ini, AstroSection, "ConsolePassword") == "Rc0n"
                && SettingsReader.IniGet(ini, AstroSection, "OwnerName") == "scotty" && SettingsReader.IniGet(ini, AstroSection, "PublicIP") == "1.2.3.4" && ini.Contains("ServerGuid=ABC") && ini.Contains("PlayerCategory=Owner")
                && SettingsReader.IniGet(File.ReadAllText(Path.Combine(cfg, "Engine.ini")), "URL", "Port") == "8777",
                "Astroneer : réglages du serveur écrits, identifiant et liste des joueurs gardés");
            var pl = ParseAstro("{\"playerInfo\":[{\"playerGuid\":\"403858294871376674\",\"playerCategory\":\"Owner\",\"playerName\":\"scotty\",\"inGame\":true,\"index\":0},{\"playerGuid\":\"5\",\"playerCategory\":\"Unlisted\",\"playerName\":\"ancien\",\"inGame\":false,\"index\":1}]}\r\n");
            check(pl.Count == 1 && pl[0].Id == "403858294871376674" && pl[0].BanId == "scotty" && pl[0].Name.StartsWith("scotty"), "Astroneer : liste des joueurs lue (seulement ceux en jeu)");
        }
    }
}
