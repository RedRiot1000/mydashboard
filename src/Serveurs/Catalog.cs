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
    /// <summary>Façon d'arrêter proprement un serveur (pour qu'il sauvegarde le monde).</summary>
    public enum StopKind { CtrlC, SourceRcon, WebRcon, Telnet, Kill, Typed, Close }

    /// <summary>Console à distance disponible pour envoyer des commandes.</summary>
    public enum RconKind { None, Source, Web, Telnet, Typed, Plain }

    /// <summary>Un port réseau du serveur, décalé du port de base.</summary>
    public class PortDef
    {
        public string Label; public int Offset; public bool Udp; public bool Tcp;
        public PortDef(string label, int offset, bool udp, bool tcp) { Label = label; Offset = offset; Udp = udp; Tcp = tcp; }
    }

    /// <summary>Un serveur ajouté par Scotty (enregistré dans serveurs.json).</summary>
    public class ServerEntry
    {
        public string Id;
        public string Game;
        public string Name;
        public string Dir;
        public int Port;
        public int RconPort;
        public string RconPassword;
        public string Password;
        public string AdminPassword;
        public int MaxPlayers;
        public string World;
        public string Branch;
        public string Token;
        public string Extra;
        public int RamGo;
        public Dictionary<string, string> Options = new Dictionary<string, string>();
        public bool AutoRestart = true;
        public bool WantRunning;
        public bool Upnp;                // ouvrir les ports sur la box au démarrage, les fermer à l'arrêt
        public bool FirewallDone;
        public bool Installed;
        public string Build;
        public DateTime Created;
        // entretien
        public DateTime? LastBackup;
        public int BackupHours = 6;          // sauvegarde automatique toutes les N heures (0 = jamais)
        public int BackupKeep = 10;
        public bool BackupOnStop = true;
        public string RestartAt = "";        // redémarrage quotidien « HH:mm » (vide = jamais)
        public bool UpdateOnRestart = true;
        public string LastDailyRestart;
        public List<BanEntry> Bans = new List<BanEntry>();   // bannis depuis MyDashboard
        public bool ModLoader;               // chargeur de mods installé par MyDashboard
        public bool ModsReapply = true;      // le remettre après chaque mise à jour
        // déplacement
        public string BackupRoot;            // sauvegardes et mondes rangés ailleurs que la racine commune (après un déplacement)
        public List<string> OldDirs = new List<string>();   // anciens dossiers gardés après un déplacement (à mettre à la corbeille)
        // mises à jour
        public string LatestBuild;           // version disponible chez Steam (vue par la surveillance)
        public DateTime? LatestCheck;
        // joueurs
        public bool Whitelist;               // seuls les joueurs de Allowed peuvent rester
        public List<AllowEntry> Allowed = new List<AllowEntry>();
        // mondes
        public List<WorldSlot> Worlds = new List<WorldSlot>();
        public string CurrentWorld;
        // Rust
        public DateTime? LastWipe;
        public string LastWipeKind;
        // ménager le PC
        public string Priority = "normal";   // normal, jeu (plus basse quand je joue), basse
        public int CoresLeft;                // cœurs logiques laissés libres pour mes jeux (les premiers), 0 = aucun
        public int RamLimitGo;               // redémarrage quand la mémoire dépasse (Go), 0 = jamais
        // messages aux joueurs
        public List<int> WarnBefore = new List<int> { 5, 1 };   // minutes avant un redémarrage prévu
        public bool SayBackup = true;        // prévenir pendant une sauvegarde automatique
        public bool SayUpdate;               // prévenir quand une mise à jour du jeu est sortie
        public List<TimedMessage> Announces = new List<TimedMessage>();
        // console
        public List<string> CmdHistory = new List<string>();
        // mods
        public bool ModsAuto;                // mettre les mods à jour tout seuls au démarrage
        public DateTime? ModsChecked;
        public List<string> ModsPending = new List<string>();   // « nom|version installée|dernière version »
        public List<string> ModsBlocked = new List<string>();   // « nom|version » qui empêchait le serveur de démarrer
        public List<WorkshopMod> Workshop = new List<WorkshopMod>();   // mods du Workshop Steam, dans l'ordre de chargement
    }

    /// <summary>Message répété aux joueurs.</summary>
    public class TimedMessage
    {
        public string Text;
        public int Every = 60;    // minutes
        public DateTime? Last;
    }

    /// <summary>Un joueur de la liste blanche.</summary>
    public class AllowEntry
    {
        public string Key, Name;
        public DateTime Added;
    }

    /// <summary>Un monde gardé de côté (zip dans « mondes ») ou le monde actuel.</summary>
    public class WorldSlot
    {
        public string Name;       // nom donné par Scotty
        public string Value;      // valeur du champ « monde » du jeu (graine, nom de sauvegarde, carte…)
        public Dictionary<string, string> Options;   // réglages propres à ce monde (taille de carte Rust…)
        public DateTime Created, LastUsed;
    }

    public enum OptKind { Bool, Int, Number, Text, Choice }

    /// <summary>Un réglage propre à un jeu (page Réglages du serveur).</summary>
    public class OptionDef
    {
        public string Key, Label, Default, Hint;
        public OptKind Kind;
        public int Min, Max;
        public string Group;             // catégorie de la page Réglages
        public string File, Section;     // où l'écrire (voir SetFile) ; null = écrit à la main par le jeu (Args / Prepare)
        public string Name;              // nom dans le fichier (sinon Key)
        public string Arg;               // fichier « arg » : modèle d'argument ({v} = valeur)
        public double DMin = 0, DMax = 1000;
        public bool NewWorld;            // ne compte que pour un monde neuf
        public string[][] Choices;   // { valeur, libellé }
        public static OptionDef Bool(string k, string label, bool def, string hint) { return new OptionDef { Key = k, Label = label, Kind = OptKind.Bool, Default = def ? "true" : "false", Hint = hint }; }
        public static OptionDef Int(string k, string label, int def, int min, int max, string hint) { return new OptionDef { Key = k, Label = label, Kind = OptKind.Int, Default = def.ToString(), Min = min, Max = max, Hint = hint }; }
        public static OptionDef Num(string k, string label, string def, string hint) { return new OptionDef { Key = k, Label = label, Kind = OptKind.Number, Default = def, Hint = hint }; }
        public static OptionDef Text(string k, string label, string def, string hint) { return new OptionDef { Key = k, Label = label, Kind = OptKind.Text, Default = def, Hint = hint }; }
        public static OptionDef Choice(string k, string label, string def, string hint, params string[][] choices) { return new OptionDef { Key = k, Label = label, Kind = OptKind.Choice, Default = def, Hint = hint, Choices = choices }; }

        /// <summary>Vérifie une valeur saisie ; renvoie un message d'erreur ou null.</summary>
        public string Check(string v)
        {
            if (Kind == OptKind.Int)
            {
                int n;
                if (!int.TryParse((v ?? "").Trim(), out n) || n < Min || n > Max) return "« " + Label + " » : un nombre entre " + Min + " et " + Max + ".";
            }
            if (Kind == OptKind.Number)
            {
                double d;
                if (!double.TryParse((v ?? "").Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d) || d < DMin || d > DMax)
                    return "« " + Label + " » : un nombre entre " + DMin.ToString(System.Globalization.CultureInfo.InvariantCulture) + " et " + DMax.ToString(System.Globalization.CultureInfo.InvariantCulture) + " (par exemple 1 ou 2.5).";
            }
            return null;
        }
    }

    /// <summary>Ce qu'il faut savoir pour installer et lancer le serveur d'un jeu.</summary>
    public class GameDef
    {
        public string Id, Name, Short, Blurb, Note;
        public Color[] Colors;
        public int AppId;
        public int SteamGame;   // appid du jeu lui-même (pour son icône Steam), pas celui du serveur
        public int SizeGo;
        public string Ram;               // « 2 à 4 Go »
        public int DefaultPort, DefaultRcon, DefaultPlayers, MaxPlayersLimit = 100;
        public PortDef[] Ports;
        public RconKind Rcon;
        public StopKind Stop;
        public string[] StopCommands = new string[0];
        public int StopWaitSeconds = 60;
        public bool HasPassword, PasswordRequired;
        public int PasswordMin;
        public string WorldLabel, WorldDefault;
        public string TokenLabel, TokenHint;   // libellé et aide du jeton (défaut : GSLT de CS2)
        public bool HasToken;
        public bool HasRam;              // mémoire maximale réglable (Zomboid : java)
        public int JoinOffset;           // port à donner aux potes = port + décalage
        public string JoinHow;           // comment rejoindre ({a} = adresse, {n} = nom, {g} = code de partie)
        public Func<ServerEntry, string> JoinCode;   // code à donner aux potes ({g})
        public bool PlayersInGame;       // nombre de joueurs réglé dans le jeu, pas ici
        public string[] WorldChoices;    // propositions sous le champ du monde / de la carte
        public OptionDef[] Options = new OptionDef[0];
        public SetFile[] SetFiles = new SetFile[0];   // fichiers où la page Réglages écrit (voir Settings.cs)
        public string[] ConfigFiles = new string[0];   // relatifs au dossier du serveur
        public string ModsFolder;        // dossier des mods (relatif), s'il y en a un
        public string[] SaveDirs;        // ce qui fait le monde : dossiers ou fichiers, relatifs au dossier du serveur (ou %VAR%)
        public string SaveCommand;       // commande console qui force la sauvegarde
        public string SayCommand;        // message à tous les joueurs ({m}, ou {m_} sans espaces)
        public int SaveWaitSeconds = 5;
        public string ModsNote;          // comment les mods marchent pour ce jeu
        public string[][] Branches;      // { valeur, libellé }
        public string Exe;               // relatif au dossier du serveur
        public string[] NetExes;         // programmes qui écoutent le réseau (pare-feu)
        public bool ShowMinimized;       // console réduite au lieu de cachée
        public bool StdoutLog;           // la sortie console est le journal
        public string ReadyPattern;
        public bool Hidden;              // jeu de test, pas dans la liste
        public int QueryOffset = -1;     // port qui répond à la question Steam A2S (port + décalage), -1 = aucun
        public bool NoWorlds;            // pas de « mondes » (CS2 : des cartes, pas de monde)
        public string[] WorldDirs;       // ce qui fait le monde (sinon SaveDirs) : changer de monde ne touche qu'à ça
        public string[] WorldOptions;    // réglages qui suivent le monde quand on change de monde (ex. taille de carte)
        public Func<ServerEntry, PortDef[]> MorePorts;   // ports en plus selon les réglages (carte Rust servie par MyDashboard)
        public Func<ServerEntry, Action<string>, Runtime, string> Installer;   // installation hors SteamCMD (Minecraft, Factorio)
        public Func<ServerEntry, string> LatestVersion;  // version disponible (hors SteamCMD), null si inconnue
        public string InstallNote;       // ce que fait l'installation (sous le bouton du formulaire)
        public Dictionary<string, string> Env = new Dictionary<string, string>();
        public Func<ServerEntry, string> Args;
        public Func<ServerEntry, string> Log;           // fichier journal (chemin complet)
        public Func<ServerEntry, string> Launch;        // exécutable réel si différent de Exe (Zomboid : java)
        public Func<ServerEntry, string[]> MoreArgs;    // autres processus du même exécutable à lancer avec (Don't Starve Together : les grottes)
        public string WorkDir;                          // dossier de travail imposé (relatif au dossier du serveur)
        public Action<ServerEntry> Prepare;             // écrit les réglages avant chaque démarrage

        public string ExePath(ServerEntry e) { return Launch != null ? Launch(e) : Path.Combine(e.Dir, Exe); }
        public string InstalledExe(ServerEntry e) { return Path.Combine(e.Dir, Exe); }
        public string LogPath(ServerEntry e) { return Log != null ? Log(e) : Path.Combine(e.Dir, "mydashboard-console.log"); }

        public PortDef[] AllPorts(ServerEntry e)
        {
            if (MorePorts == null || e == null) return Ports;
            var more = MorePorts(e);
            return more == null || more.Length == 0 ? Ports : Ports.Concat(more).ToArray();
        }

        public string PortsText(ServerEntry e)
        {
            var parts = new List<string>();
            foreach (var p in AllPorts(e))
                parts.Add((e.Port + p.Offset) + " " + (p.Udp && p.Tcp ? "UDP+TCP" : p.Udp ? "UDP" : "TCP"));
            return string.Join(", ", parts);
        }
    }

    public static class Catalog
    {
        static Color C(string h) { return Modules.C(h); }
        static string Q(string s) { return "\"" + Clean(s) + "\""; }

        /// <summary>Enlève ce qui casserait une ligne de commande.</summary>
        public static string Clean(string s)
        {
            if (s == null) return "";
            var b = new StringBuilder();
            foreach (var ch in s) if ("\"&|<>^%?\r\n\t".IndexOf(ch) < 0) b.Append(ch);
            return b.ToString().Trim();
        }

        /// <summary>Valeur d'un réglage du jeu (celle de Scotty, sinon celle par défaut).</summary>
        public static string O(ServerEntry e, string key)
        {
            string v;
            if (e.Options != null && e.Options.TryGetValue(key, out v) && v != null) return v;
            var g = Get(e.Game);
            var d = g == null ? null : g.Options.FirstOrDefault(o => o.Key == key);
            return d == null ? "" : d.Default;
        }
        public static bool B(ServerEntry e, string key) { return O(e, key) == "true"; }
        /// <summary>Réglage choisi par Scotty (les réglages dans des fichiers ne sont écrits que s'il les a changés).</summary>
        public static bool Set(ServerEntry e, string key) { return e.Options != null && e.Options.ContainsKey(key); }
        /// <summary>Change un réglage (vide = retiré).</summary>
        public static void Put(ServerEntry e, string key, string value)
        {
            if (e.Options == null) e.Options = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(value)) e.Options.Remove(key); else e.Options[key] = value;
        }
        /// <summary>Nombre décimal écrit à l'anglaise (1.5).</summary>
        public static string N(ServerEntry e, string key)
        {
            double d;
            if (double.TryParse(O(e, key).Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d))
                return d.ToString("0.0#####", System.Globalization.CultureInfo.InvariantCulture);
            return "1.0";
        }

        public static readonly List<GameDef> All = Build();

        public static GameDef Get(string id) { return All.FirstOrDefault(g => g.Id == id); }
        public static IEnumerable<GameDef> Visible { get { return All.Where(g => !g.Hidden); } }

        static List<GameDef> Build()
        {
            var l = new List<GameDef>();

            // ------------------------------------------------------------------ Rust
            l.Add(new GameDef
            {
                SaveDirs = new[] { "server\\mydashboard" }, SaveCommand = "server.save", SayCommand = "say {m}",
                QueryOffset = 2, WorldOptions = new[] { "worldsize", "levelfile", "levelurl" },
                MorePorts = e => RustTools.LevelFile(e) != null && RustTools.LevelUrl(e) == null ? new[] { new PortDef("Carte (téléchargement)", 5, false, true) } : null,
                Id = "rust", SteamGame = 252490, Name = "Rust", Short = "RU", Colors = new[] { C("#CE422B"), C("#7C2D12") },
                Blurb = "Survie et raids, monde généré à partir d'une graine.",
                JoinOffset = 0, JoinHow = "Dans Rust : touche F1, puis client.connect {a}",
                AppId = 258550, SizeGo = 12, Ram = "8 à 12 Go",
                DefaultPort = 28015, DefaultRcon = 28016, DefaultPlayers = 50, MaxPlayersLimit = 500,
                Ports = new[] { new PortDef("Jeu", 0, true, false), new PortDef("Liste des serveurs", 2, true, false) },
                Rcon = RconKind.Web, Stop = StopKind.WebRcon, StopCommands = new[] { "server.save", "quit" }, StopWaitSeconds = 90,
                WorldLabel = "Graine du monde (nombre)", WorldDefault = "",
                Exe = "RustDedicated.exe", NetExes = new[] { "RustDedicated.exe" },
                ShowMinimized = true,   // sans vraie console, il se bloque à « Spawning World » (vu sur le Banc d'Essai)
                ReadyPattern = "Server startup complete",
                Note = "Rust n'a pas de mot de passe : tout le monde peut entrer s'il trouve le serveur. La première génération du monde prend quelques minutes.",
                Options = new[] {
                    OptionDef.Int("worldsize", "Taille de la carte (mètres)", 3500, 1000, 6000, "3500 = carte moyenne ; plus grand = plus long à générer et plus de mémoire."),
                    OptionDef.Text("description", "Description", "", "Texte affiché dans la liste des serveurs."),
                    OptionDef.Bool("pve", "Mode PvE (les joueurs ne peuvent pas se blesser)", false, null),
                    OptionDef.Bool("decay", "Usure des constructions (decay)", true, "Éteint : les bases ne s'abîment plus avec le temps.") },
                ConfigFiles = new[] { "server\\mydashboard\\cfg\\server.cfg", "server\\mydashboard\\cfg\\users.cfg" },
                ModsFolder = "oxide\\plugins", ModsNote = "Les plugins Oxide sont des fichiers .cs : cherche-les sur uMod ci-dessus, ou ajoute un fichier. Les joueurs n'ont rien à installer.",
                Log = e => Path.Combine(e.Dir, "mydashboard.log"),
                Args = e =>
                {
                    string seed = string.IsNullOrWhiteSpace(e.World) ? "12345" : Regex.Replace(e.World, "[^0-9]", "");
                    if (seed.Length == 0) seed = "12345";
                    return "-batchmode -nographics -logfile " + Q(Path.Combine(e.Dir, "mydashboard.log"))
                        + " +server.identity \"mydashboard\" +server.port " + e.Port + " +server.queryport " + (e.Port + 2)
                        + " +rcon.port " + e.RconPort + " +rcon.password " + Q(e.RconPassword) + " +rcon.web 1 +rcon.ip 127.0.0.1"
                        + " +server.hostname " + Q(e.Name) + " +server.maxplayers " + e.MaxPlayers
                        + (RustTools.MapLink(e) != null ? " +server.levelurl \"" + RustTools.MapLink(e).Replace("\"", "") + "\"" : " +server.worldsize " + O(e, "worldsize") + " +server.seed " + seed) + " +server.saveinterval 300"
                        + (O(e, "description").Length > 0 ? " +server.description " + Q(O(e, "description")) : "")
                        + (B(e, "pve") ? " +server.pve true" : "") + (B(e, "decay") ? "" : " +decay.scale 0")
                        + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim());
                }
            });

            // ------------------------------------------------------------------ Project Zomboid
            l.Add(new GameDef
            {
                SaveDirs = new[] { "Zomboid\\Saves", "Zomboid\\Server", "Zomboid\\db" }, SaveCommand = "save", SayCommand = "servermsg \"{m}\"",
                Id = "zomboid", SteamGame = 108600, Name = "Project Zomboid", Short = "PZ", Colors = new[] { C("#B91C1C"), C("#1F2937") },
                Blurb = "Survie aux zombies, monde de Knox County.",
                JoinOffset = 0, JoinHow = "Rejoindre → ajouter un serveur avec l'IP et le port : {a}",
                AppId = 380870, SizeGo = 5, Ram = "4 à 8 Go",
                DefaultPort = 16261, DefaultRcon = 27015, DefaultPlayers = 16,
                Ports = new[] { new PortDef("Jeu", 0, true, false), new PortDef("Jeu (2e port)", 1, true, false) },
                Rcon = RconKind.Source, Stop = StopKind.SourceRcon, StopCommands = new[] { "save", "quit" }, StopWaitSeconds = 90,
                HasPassword = true,
                Branches = new[] { new[] { "", "Version stable" }, new[] { "unstable", "Bêta « unstable »" } },
                Exe = "StartServer64.bat", NetExes = new[] { "jre64\\bin\\java.exe" },
                HasRam = true,
                Options = new[] {
                    OptionDef.Bool("PVP", "Les joueurs peuvent se blesser entre eux (PvP)", true, null),
                    OptionDef.Bool("PauseEmpty", "Le temps s'arrête quand personne n'est connecté", true, null),
                    OptionDef.Bool("Public", "Visible dans la liste publique des serveurs", false, null),
                    OptionDef.Text("ServerWelcomeMessage", "Message de bienvenue", "", null),
                    OptionDef.Text("Mods", "Mods (identifiants)", "", "Séparés par des points-virgules, comme dans le fichier ini."),
                    OptionDef.Text("WorkshopItems", "Mods (numéros Workshop)", "", "Séparés par des points-virgules. Le serveur les télécharge au démarrage.") },
                ConfigFiles = new[] { "Zomboid\\Server\\mydashboard.ini", "Zomboid\\Server\\mydashboard_SandboxVars.lua", "Zomboid\\Server\\mydashboard_spawnregions.lua" },
                ModsFolder = null, ModsNote = "Mets les numéros Workshop et les identifiants des mods dans les options du serveur (Réglages) : le serveur les télécharge tout seul au démarrage, et les joueurs les reçoivent en se connectant.",
                StdoutLog = true,
                ReadyPattern = @"SERVER STARTED",
                Note = "Le monde et les réglages sont rangés dans le dossier du serveur (sous-dossier Zomboid). Compte admin du jeu : « admin ».",
                Launch = e => Path.Combine(e.Dir, "jre64", "bin", "java.exe"),
                Args = e => ZomboidArgs(e),
                Prepare = e =>
                {
                    var ini = Path.Combine(e.Dir, "Zomboid", "Server", "mydashboard.ini");
                    var vals = new Dictionary<string, string> {
                        { "PublicName", Clean(e.Name) }, { "Password", Clean(e.Password) }, { "MaxPlayers", e.MaxPlayers.ToString() },
                        { "DefaultPort", e.Port.ToString() }, { "UDPPort", (e.Port + 1).ToString() },
                        { "RCONPort", e.RconPort.ToString() }, { "RCONPassword", e.RconPassword } };
                    foreach (var k in new[] { "PVP", "PauseEmpty", "Public", "ServerWelcomeMessage", "Mods", "WorkshopItems" })
                        if (Set(e, k)) vals[k] = O(e, k).Replace("\r", "").Replace("\n", " ");
                    IniSet(ini, vals);
                }
            });

            // ------------------------------------------------------------------ Valheim
            l.Add(new GameDef
            {
                SaveDirs = new[] { "sauvegardes" },
                QueryOffset = 1,
                Id = "valheim", SteamGame = 892970, Name = "Valheim", Short = "VH", Colors = new[] { C("#0F766E"), C("#78350F") },
                Blurb = "Survie viking en coop, jusqu'à 10 joueurs.",
                JoinOffset = 0, JoinHow = "Rejoindre une partie → Ajouter un serveur : {a}",
                AppId = 896660, SizeGo = 2, Ram = "2 à 4 Go",
                DefaultPort = 2456, DefaultPlayers = 10, MaxPlayersLimit = 10,
                Ports = new[] { new PortDef("Jeu", 0, true, false), new PortDef("Liste des serveurs", 1, true, false) },
                Rcon = RconKind.None, Stop = StopKind.CtrlC,
                HasPassword = true, PasswordRequired = true, PasswordMin = 5,
                WorldLabel = "Nom du monde", WorldDefault = "Midgard",
                Exe = "valheim_server.exe", NetExes = new[] { "valheim_server.exe" },
                ReadyPattern = @"Opened Steam server|Loading: Done\. Total seconds",
                Note = "Le mot de passe fait au moins 5 caractères et ne doit pas contenir le nom du serveur (règle du jeu).",
                Env = new Dictionary<string, string> { { "SteamAppId", "892970" } },
                Options = new[] {
                    OptionDef.Bool("public", "Visible dans la liste des serveurs de la communauté", true, "Éteint : tes potes entrent par l'adresse du serveur."),
                    OptionDef.Bool("crossplay", "Crossplay (joueurs Game Pass / Xbox)", false, null),
                    OptionDef.Choice("preset", "Difficulté du monde", "", null, new[] { "", "Normale" }, new[] { "casual", "Détente" }, new[] { "easy", "Facile" },
                        new[] { "hard", "Difficile" }, new[] { "hardcore", "Hardcore" }, new[] { "immersive", "Immersive" }, new[] { "hammer", "Construction libre" }),
                    OptionDef.Int("saveinterval", "Sauvegarde du monde toutes les (secondes)", 1800, 300, 7200, null) },
                ConfigFiles = new[] { "sauvegardes\\adminlist.txt", "sauvegardes\\permittedlist.txt", "sauvegardes\\bannedlist.txt" },
                ModsFolder = "BepInEx\\plugins", ModsNote = "Les mods Valheim passent par BepInEx. La plupart doivent aussi être installés chez chaque joueur (mêmes versions que le serveur).",
                Log = e => Path.Combine(e.Dir, "mydashboard.log"),
                Args = e => "-nographics -batchmode -name " + Q(e.Name) + " -port " + e.Port + " -world " + Q(string.IsNullOrWhiteSpace(e.World) ? "Midgard" : e.World)
                    + " -password " + Q(e.Password) + " -public " + (B(e, "public") ? "1" : "0") + " -savedir " + Q(Path.Combine(e.Dir, "sauvegardes"))
                    + (B(e, "crossplay") ? " -crossplay" : "") + (O(e, "preset").Length > 0 ? " -preset " + Clean(O(e, "preset")) : "")
                    + " -saveinterval " + O(e, "saveinterval")
                    + " -logFile " + Q(Path.Combine(e.Dir, "mydashboard.log"))
                    + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim())
            });

            // ------------------------------------------------------------------ Palworld
            l.Add(new GameDef
            {
                SaveDirs = new[] { "Pal\\Saved\\SaveGames", "Pal\\Saved\\Config\\WindowsServer" }, SaveCommand = "Save", SayCommand = "Broadcast {m_}",
                Id = "palworld", SteamGame = 1623730, Name = "Palworld", Short = "PW", Colors = new[] { C("#0EA5E9"), C("#22C55E") },
                Blurb = "Survie et capture de Pals, jusqu'à 32 joueurs.",
                JoinOffset = 0, JoinHow = "Rejoindre une partie multijoueur → champ d'adresse en bas : {a}",
                AppId = 2394010, SizeGo = 5, Ram = "8 à 16 Go",
                DefaultPort = 8211, DefaultRcon = 25575, DefaultPlayers = 16, MaxPlayersLimit = 32,
                Ports = new[] { new PortDef("Jeu", 0, true, false) },
                Rcon = RconKind.Source, Stop = StopKind.SourceRcon, StopCommands = new[] { "Save", "DoExit" }, StopWaitSeconds = 90,
                HasPassword = true,
                Exe = "PalServer.exe", NetExes = new[] { "Pal\\Binaries\\Win64\\PalServer-Win64-Shipping-Cmd.exe" },
                Options = new[] {
                    OptionDef.Text("ServerDescription", "Description", "", "Texte affiché dans la liste des serveurs."),
                    OptionDef.Num("ExpRate", "Gain d'expérience (×)", "1", null),
                    OptionDef.Num("PalCaptureRate", "Chance de capture (×)", "1", null),
                    OptionDef.Choice("DeathPenalty", "À la mort, on perd", "All", null, new[] { "None", "Rien" }, new[] { "Item", "Les objets" },
                        new[] { "ItemAndEquipment", "Objets et équipement" }, new[] { "All", "Tout (avec les Pals)" }),
                    OptionDef.Bool("bEnableInvaderEnemy", "Raids d'ennemis sur les bases", true, null),
                    OptionDef.Num("DayTimeSpeedRate", "Vitesse du jour (×)", "1", null),
                    OptionDef.Num("NightTimeSpeedRate", "Vitesse de la nuit (×)", "1", null) },
                ConfigFiles = new[] { "Pal\\Saved\\Config\\WindowsServer\\PalWorldSettings.ini" },
                ModsFolder = "Pal\\Content\\Paks\\~mods", ModsNote = "Les mods Palworld en fichiers .pak vont dans Pal\\Content\\Paks\\~mods. Les mods à scripts (UE4SS) ne sont pas proposés : côté serveur, c'est encore expérimental.",
                StdoutLog = true,
                ReadyPattern = "Running Palworld dedicated server",
                Note = "Palworld prend beaucoup de mémoire et en reprend avec le temps : un redémarrage programmé chaque nuit est conseillé (arrive avec l'entretien).",
                Args = e => "-port=" + e.Port + " -players=" + e.MaxPlayers + " -useperfthreads -NoAsyncLoadingThread -UseMultithreadForDS"
                    + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim()),
                Prepare = e => PalworldPrepare(e)
            });

            // ------------------------------------------------------------------ Enshrouded
            l.Add(new GameDef
            {
                SaveDirs = new[] { "savegame", "enshrouded_server.json" },
                QueryOffset = 1, NoWorlds = false,
                Id = "enshrouded", SteamGame = 1203620, Name = "Enshrouded", Short = "EN", Colors = new[] { C("#7C3AED"), C("#0E7490") },
                Blurb = "Survie et construction en coop, jusqu'à 16 joueurs.",
                JoinOffset = 1, JoinHow = "Rejoindre → cherche « {n} » dans la liste, ou l'adresse {a}",
                AppId = 2278520, SizeGo = 3, Ram = "4 à 6 Go",
                DefaultPort = 15636, DefaultPlayers = 16, MaxPlayersLimit = 16,
                Ports = new[] { new PortDef("Jeu", 0, true, false), new PortDef("Liste des serveurs", 1, true, false) },
                Rcon = RconKind.None, Stop = StopKind.CtrlC,
                HasPassword = true,
                Exe = "enshrouded_server.exe", NetExes = new[] { "enshrouded_server.exe" },
                Options = new[] {
                    OptionDef.Choice("gameSettingsPreset", "Difficulté", "Default", "Le réglage fin se fait dans enshrouded_server.json (préréglage « Custom »).",
                        new[] { "Default", "Normale" }, new[] { "Relaxed", "Détente" }, new[] { "Hard", "Difficile" }, new[] { "Survival", "Survie" }, new[] { "Custom", "Personnalisée" }) },
                ConfigFiles = new[] { "enshrouded_server.json" },
                ModsFolder = null, ModsNote = "Enshrouded n'a pas de mods officiels côté serveur pour l'instant.",
                ReadyPattern = "HostOnline",
                Log = e => Path.Combine(e.Dir, "logs", "enshrouded_server.log"),
                Args = e => "",
                Prepare = e => EnshroudedPrepare(e)
            });

            // ------------------------------------------------------------------ 7 Days to Die
            l.Add(new GameDef
            {
                SaveDirs = new[] { "UserData", "mydashboard_config.xml" }, SaveCommand = "saveworld", SayCommand = "say \"{m}\"",
                QueryOffset = 0,
                Id = "7dtd", SteamGame = 251570, Name = "7 Days to Die", Short = "7D", Colors = new[] { C("#991B1B"), C("#57534E") },
                Blurb = "Survie aux zombies, une horde tous les 7 jours.",
                JoinOffset = 0, JoinHow = "Rejoindre une partie → Connexion à l'IP : {a}",
                AppId = 294420, SizeGo = 15, Ram = "4 à 8 Go",
                DefaultPort = 26900, DefaultRcon = 8081, DefaultPlayers = 8, MaxPlayersLimit = 64,
                Ports = new[] { new PortDef("Jeu", 0, true, true), new PortDef("Jeu (2e port)", 1, true, false), new PortDef("Jeu (3e port)", 2, true, false) },
                Rcon = RconKind.Telnet, Stop = StopKind.Telnet, StopCommands = new[] { "saveworld", "shutdown" }, StopWaitSeconds = 90,
                HasPassword = true,
                Exe = "7DaysToDieServer.exe", NetExes = new[] { "7DaysToDieServer.exe" },
                Options = new[] {
                    OptionDef.Choice("GameWorld", "Carte", "Navezgane", null, new[] { "Navezgane", "Navezgane (faite main)" }, new[] { "RWG", "Générée au hasard" }),
                    OptionDef.Text("WorldGenSeed", "Graine de la carte générée", "asdf", "Utilisée seulement avec une carte générée."),
                    OptionDef.Choice("WorldGenSize", "Taille de la carte générée", "6144", null, new[] { "6144", "6 km" }, new[] { "8192", "8 km" }, new[] { "10240", "10 km" }),
                    OptionDef.Text("GameName", "Nom de la sauvegarde", "MyGame", "Changer de nom = repartir sur un nouveau monde (l'ancien est gardé)."),
                    OptionDef.Choice("ServerVisibility", "Visibilité", "2", null, new[] { "2", "Publique" }, new[] { "1", "Amis Steam seulement" }, new[] { "0", "Cachée" }) },
                ConfigFiles = new[] { "mydashboard_config.xml", "UserData\\Saves\\serveradmin.xml" },
                ModsFolder = "Mods", ModsNote = "Ajoute le zip d'un mod, ou glisse son dossier (avec son ModInfo.xml) dans le dossier des mods. Les mods « côté serveur » n'ont rien à installer chez les joueurs ; les autres, si.",
                ReadyPattern = @"GameServer\.LogOn successful|StartGame done",
                Log = e => Path.Combine(e.Dir, "mydashboard.log"),
                Args = e => "-quit -batchmode -nographics -configfile=mydashboard_config.xml -dedicated -logfile " + Q(Path.Combine(e.Dir, "mydashboard.log"))
                    + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim()),
                Prepare = e => SevenDaysPrepare(e)
            });

            // ------------------------------------------------------------------ Satisfactory
            l.Add(new GameDef
            {
                SaveDirs = new[] { "%LOCALAPPDATA%\\FactoryGame\\Saved\\SaveGames\\server" },
                Id = "satisfactory", SteamGame = 526870, Name = "Satisfactory", Short = "SF", Colors = new[] { C("#F59E0B"), C("#B45309") },
                Blurb = "Usine géante en coop, jusqu'à 4 joueurs par défaut.",
                JoinOffset = 0, JoinHow = "Gestionnaire de serveurs → Ajouter un serveur : {a}",
                AppId = 1690800, SizeGo = 8, Ram = "8 à 12 Go",
                DefaultPort = 7777, DefaultPlayers = 4, MaxPlayersLimit = 16,
                Ports = new[] { new PortDef("Jeu", 0, true, true), new PortDef("Connexion fiable", 1111, false, true) },
                Rcon = RconKind.None, Stop = StopKind.CtrlC, StopWaitSeconds = 60,
                Exe = "FactoryServer.exe", NetExes = new[] { "Engine\\Binaries\\Win64\\FactoryServer-Win64-Shipping-Cmd.exe" },
                ReadyPattern = @"Server API listening|LogNet: Created socket",
                Note = "Le nom, le mot de passe et l'admin se règlent dans le jeu : menu Gestionnaire de serveurs, ajoute l'adresse du serveur, puis « revendique-le » au premier passage.",
                Log = e => Path.Combine(e.Dir, "FactoryGame", "Saved", "Logs", "FactoryGame.log"),
                ConfigFiles = new[] { "FactoryGame\\Saved\\Config\\WindowsServer\\Game.ini", "FactoryGame\\Saved\\Config\\WindowsServer\\Engine.ini" },
                ModsFolder = null, ModsNote = "Les mods Satisfactory s'installent avec Satisfactory Mod Manager (ficsit.app), sur ton PC : dans SMM, menu « Gérer les serveurs », ajoute le dossier de ce serveur (chemin local), puis installe le même profil de mods que les joueurs.",
                Args = e => "-unattended -Port=" + e.Port + " -ReliablePort=" + (e.Port + 1111) + " -ini:Game:[/Script/Engine.GameSession]:MaxPlayers=" + e.MaxPlayers
                    + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim())
            });

            // ------------------------------------------------------------------ Ark: Survival Ascended
            l.Add(new GameDef
            {
                SaveDirs = new[] { "ShooterGame\\Saved\\SavedArks", "ShooterGame\\Saved\\Config\\WindowsServer" }, SaveCommand = "SaveWorld", SayCommand = "ServerChat {m}",
                Id = "ark", SteamGame = 2399830, Name = "Ark: Survival Ascended", Short = "AR", Colors = new[] { C("#2563EB"), C("#15803D") },
                Blurb = "Survie avec dinosaures, carte au choix.",
                JoinOffset = 0, JoinHow = "Rejoindre → serveurs non officiels → cherche « {n} » (ou console : open {a})",
                AppId = 2430930, SizeGo = 15, Ram = "12 à 16 Go",
                DefaultPort = 7777, DefaultRcon = 27020, DefaultPlayers = 20, MaxPlayersLimit = 70,
                Ports = new[] { new PortDef("Jeu", 0, true, false) },
                Rcon = RconKind.Source, Stop = StopKind.SourceRcon, StopCommands = new[] { "SaveWorld", "DoExit" }, StopWaitSeconds = 120,
                HasPassword = true,
                WorldLabel = "Carte", WorldDefault = "TheIsland_WP",
                WorldChoices = new[] { "TheIsland_WP", "ScorchedEarth_WP", "TheCenter_WP", "Aberration_WP", "Extinction_WP", "Ragnarok_WP" },
                Options = new[] {
                    OptionDef.Bool("pve", "Mode PvE (pas de combat entre joueurs)", false, null),
                    OptionDef.Num("XPMultiplier", "Expérience (×)", "1", null),
                    OptionDef.Num("TamingSpeedMultiplier", "Vitesse d'apprivoisement (×)", "1", null),
                    OptionDef.Num("HarvestAmountMultiplier", "Récolte (×)", "1", null),
                    OptionDef.Text("mods", "Mods (numéros CurseForge)", "", "Séparés par des virgules."),
                    OptionDef.Bool("nobattleye", "Sans BattlEye", false, "L'anti-triche est inutile entre potes ; l'éteindre évite des soucis de connexion.") },
                ConfigFiles = new[] { "ShooterGame\\Saved\\Config\\WindowsServer\\GameUserSettings.ini", "ShooterGame\\Saved\\Config\\WindowsServer\\Game.ini" },
                ModsFolder = null, ModsNote = "Mets les numéros CurseForge des mods dans les options du serveur (Réglages) : le serveur les télécharge tout seul, et les joueurs aussi en se connectant.",
                Exe = "ShooterGame\\Binaries\\Win64\\ArkAscendedServer.exe", NetExes = new[] { "ShooterGame\\Binaries\\Win64\\ArkAscendedServer.exe" },
                ReadyPattern = "has successfully started",
                Note = "Le premier démarrage d'Ark est long (plusieurs minutes) et prend beaucoup de mémoire.",
                Log = e => Path.Combine(e.Dir, "ShooterGame", "Saved", "Logs", "ShooterGame.log"),
                Args = e =>
                {
                    string map = string.IsNullOrWhiteSpace(e.World) ? "TheIsland_WP" : Clean(e.World);
                    string url = map + "?listen?SessionName=" + Clean(e.Name) + (string.IsNullOrEmpty(e.Password) ? "" : "?ServerPassword=" + Clean(e.Password))
                        + "?ServerAdminPassword=" + e.RconPassword + "?RCONEnabled=True?RCONPort=" + e.RconPort + "?MaxPlayers=" + e.MaxPlayers
                        + (B(e, "pve") ? "?ServerPVE=True" : "") + "?XPMultiplier=" + N(e, "XPMultiplier") + "?TamingSpeedMultiplier=" + N(e, "TamingSpeedMultiplier")
                        + "?HarvestAmountMultiplier=" + N(e, "HarvestAmountMultiplier");
                    string mods = System.Text.RegularExpressions.Regex.Replace(O(e, "mods"), "[^0-9,]", "").Trim(',');
                    return "\"" + url + "\" -port=" + e.Port + " -WinLiveMaxPlayers=" + e.MaxPlayers + " -servergamelog"
                        + (mods.Length > 0 ? " -mods=" + mods : "") + (B(e, "nobattleye") ? " -NoBattlEye" : "")
                        + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim());
                }
            });

            // ------------------------------------------------------------------ Counter-Strike 2
            l.Add(new GameDef
            {
                SaveDirs = new[] { "game\\csgo\\cfg" }, SayCommand = "say {m}",
                QueryOffset = 0, NoWorlds = true,
                Id = "cs2", SteamGame = 730, Name = "Counter-Strike 2", Short = "CS", Colors = new[] { C("#EAB308"), C("#1E3A8A") },
                Blurb = "Parties privées entre potes, cartes et modes au choix.",
                JoinOffset = 0, JoinHow = "Console du jeu (touche ²) : connect {a}",
                AppId = 730, SizeGo = 60, Ram = "2 à 4 Go",
                DefaultPort = 27015, DefaultRcon = 0, DefaultPlayers = 10, MaxPlayersLimit = 64,
                Ports = new[] { new PortDef("Jeu", 0, true, false) },
                Rcon = RconKind.Source, Stop = StopKind.SourceRcon, StopCommands = new[] { "quit" }, StopWaitSeconds = 20,
                HasPassword = true, HasToken = true,
                WorldLabel = "Carte de départ", WorldDefault = "de_dust2",
                WorldChoices = new[] { "de_dust2", "de_mirage", "de_inferno", "de_nuke", "de_ancient", "de_anubis", "de_overpass", "de_train", "cs_office", "cs_italy" },
                Options = new[] {
                    OptionDef.Choice("mode", "Mode de jeu", "competitive", null, new[] { "competitive", "Compétitif" }, new[] { "casual", "Occasionnel" },
                        new[] { "deathmatch", "Match à mort" }, new[] { "armsrace", "Course à l'armement" }, new[] { "wingman", "Partenaires (2c2)" }),
                    OptionDef.Bool("bots", "Compléter les équipes avec des bots", true, null) },
                ConfigFiles = new[] { "game\\csgo\\cfg\\server.cfg" },
                ModsFolder = "game\\csgo\\addons\\counterstrikesharp\\plugins", ModsNote = "Chaque plugin CounterStrikeSharp est un dossier (avec sa .dll) : ajoute son zip. Les joueurs n'ont rien à installer.",
                Exe = "game\\bin\\win64\\cs2.exe", NetExes = new[] { "game\\bin\\win64\\cs2.exe" },
                ReadyPattern = @"Host activate|Connection to Steam servers successful",
                Note = "Sans jeton GSLT, le serveur n'accepte que ton réseau local. Crée-le sur steamcommunity.com/dev/managegameservers (numéro d'appli 730) et colle-le dans les réglages.",
                Log = e => Path.Combine(e.Dir, "game", "csgo", "console.log"),
                Args = e => "-dedicated -console -usercon -port " + e.Port + " -maxplayers " + e.MaxPlayers
                    + " +map " + (string.IsNullOrWhiteSpace(e.World) ? "de_dust2" : Clean(e.World)) + Cs2Mode(O(e, "mode")) + (B(e, "bots") ? "" : " +bot_quota 0")
                    + " +hostname " + Q(e.Name) + " +sv_password " + Q(e.Password) + " +rcon_password " + Q(e.RconPassword) + " -condebug"
                    + (string.IsNullOrWhiteSpace(e.Token) ? "" : " +sv_setsteamaccount " + Clean(e.Token))
                    + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim())
            });

            // ------------------------------------------------------------------ Garry's Mod
            l.Add(new GameDef
            {
                SaveDirs = new[] { "garrysmod\\data", "garrysmod\\cfg", "garrysmod\\sv.db" }, SayCommand = "say {m}",
                QueryOffset = 0,
                Id = "gmod", SteamGame = 4000, Name = "Garry's Mod", Short = "GM", Colors = new[] { C("#2563EB"), C("#0EA5E9") },
                Blurb = "Bac à sable, modes de jeu et contenu du Workshop.",
                JoinOffset = 0, JoinHow = "Console du jeu (touche ²) : connect {a}",
                AppId = 4020, SizeGo = 4, Ram = "1 à 2 Go",
                DefaultPort = 27015, DefaultRcon = 0, DefaultPlayers = 16, MaxPlayersLimit = 128,
                Ports = new[] { new PortDef("Jeu", 0, true, false) },
                Rcon = RconKind.Source, Stop = StopKind.SourceRcon, StopCommands = new[] { "quit" }, StopWaitSeconds = 20,
                HasPassword = true,
                WorldLabel = "Carte de départ", WorldDefault = "gm_construct",
                WorldChoices = new[] { "gm_construct", "gm_flatgrass" },
                Options = new[] {
                    OptionDef.Text("gamemode", "Mode de jeu", "sandbox", "sandbox, terrortown (TTT), prop_hunt, murder… Le mode doit être installé (par exemple via la collection Workshop)."),
                    OptionDef.Text("collection", "Collection Workshop (numéro)", "", "Le serveur la télécharge et les joueurs la reçoivent en se connectant."),
                    OptionDef.Text("authkey", "Clé Web API Steam", "", "Nécessaire pour la collection : steamcommunity.com/dev/apikey") },
                ConfigFiles = new[] { "garrysmod\\cfg\\server.cfg" },
                ModsFolder = "garrysmod\\addons", ModsNote = "Le plus simple : une collection Workshop dans les options du serveur (Réglages, avec la clé Web API). Les addons à la main (.gma ou dossier) s'ajoutent ici.",
                Exe = "srcds.exe", NetExes = new[] { "srcds.exe", "srcds_win64.exe" },
                ReadyPattern = @"VAC secure mode is activated|Connection to Steam servers successful",
                Log = e => Path.Combine(e.Dir, "garrysmod", "console.log"),
                Args = e => "-console -game garrysmod -port " + e.Port + " +maxplayers " + e.MaxPlayers
                    + " +map " + (string.IsNullOrWhiteSpace(e.World) ? "gm_construct" : Clean(e.World)) + " +gamemode " + (Clean(O(e, "gamemode")).Length > 0 ? Clean(O(e, "gamemode")).Replace(" ", "") : "sandbox")
                    + (Regex.Replace(O(e, "collection"), "[^0-9]", "").Length > 0 ? " +host_workshop_collection " + Regex.Replace(O(e, "collection"), "[^0-9]", "") : "")
                    + (Regex.Replace(O(e, "authkey"), "[^0-9A-Fa-f]", "").Length > 0 ? " -authkey " + Regex.Replace(O(e, "authkey"), "[^0-9A-Fa-f]", "") : "")
                    + " +hostname " + Q(e.Name) + " +sv_password " + Q(e.Password) + " +rcon_password " + Q(e.RconPassword) + " -condebug"
                    + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim())
            });

            // ------------------------------------------------------------------ V Rising
            l.Add(new GameDef
            {
                SaveDirs = new[] { "save-data" }, SayCommand = "announce {m}",
                QueryOffset = 1,
                Id = "vrising", SteamGame = 1604030, Name = "V Rising", Short = "VR", Colors = new[] { C("#9F1239"), C("#4C1D95") },
                Blurb = "Survie de vampires, château et boss.",
                JoinOffset = 0, JoinHow = "Jouer → Rejoindre en direct (Direct Connect) : {a}",
                AppId = 1829350, SizeGo = 3, Ram = "2 à 4 Go",
                DefaultPort = 9876, DefaultRcon = 25575, DefaultPlayers = 10, MaxPlayersLimit = 60,
                Ports = new[] { new PortDef("Jeu", 0, true, false), new PortDef("Liste des serveurs", 1, true, false) },
                Rcon = RconKind.Source, Stop = StopKind.CtrlC, StopWaitSeconds = 60,
                HasPassword = true,
                WorldLabel = "Nom de la sauvegarde", WorldDefault = "monde1",
                Exe = "VRisingServer.exe", NetExes = new[] { "VRisingServer.exe" },
                Options = new[] {
                    OptionDef.Choice("GameModeType", "Mode", "PvP", null, new[] { "PvP", "PvP" }, new[] { "PvE", "PvE (pas de combat entre joueurs)" }),
                    OptionDef.Int("ClanSize", "Joueurs par clan", 4, 1, 10, null),
                    OptionDef.Text("Description", "Description", "", "Texte affiché dans la liste des serveurs."),
                    OptionDef.Bool("ListOnSteam", "Visible dans la liste des serveurs", false, null) },
                ConfigFiles = new[] { "save-data\\Settings\\ServerHostSettings.json", "save-data\\Settings\\ServerGameSettings.json", "save-data\\Settings\\adminlist.txt" },
                ModsFolder = "BepInEx\\plugins", ModsNote = "Les mods V Rising passent par BepInEx. Certains doivent aussi être installés chez les joueurs : c'est indiqué sur leur page Thunderstore.",
                ReadyPattern = @"Startup Completed|Server Startup Sequence completed",
                Log = e => Path.Combine(e.Dir, "mydashboard.log"),
                Args = e => "-persistentDataPath " + Q(Path.Combine(e.Dir, "save-data")) + " -serverName " + Q(e.Name)
                    + " -saveName " + Q(string.IsNullOrWhiteSpace(e.World) ? "monde1" : e.World) + " -logFile " + Q(Path.Combine(e.Dir, "mydashboard.log"))
                    + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim()),
                Prepare = e => VRisingPrepare(e)
            });

            l.Add(NewGames.Minecraft());
            l.Add(NewGames.Factorio());
            l.Add(MoreGames.L4d2());
            l.Add(MoreGames.Sotf());
            l.Add(MoreGames.Terraria());
            l.Add(MoreGames.TModLoader());
            l.Add(MoreGames.Abiotic());
            l.Add(MoreGames.CoreKeeper());
            l.Add(MoreGames.Dst());
            l.Add(MoreGames.Conan());
            l.Add(MoreGames.Tf2());
            l.Add(MoreGames.Css());
            l.Add(MoreGames.Dods());
            l.Add(MoreGames.TheForest());
            l.Add(MoreGames.ArkSe());
            l.Add(MoreGames.Astroneer());
            l.Add(MoreGames.Unturned());
            l.Add(MoreGames.Soulmask());

            // ------------------------------------------------------------------ faux serveur (tests automatiques)
            l.Add(new GameDef
            {
                SaveDirs = new[] { "monde", "config.txt" }, SaveCommand = "save", SayCommand = "say {m}", SaveWaitSeconds = 1,
                QueryOffset = -1,
                Id = "test", Name = "Serveur de test", Short = "TE", Colors = new[] { C("#64748B"), C("#334155") }, Hidden = true,
                AppId = 0, SizeGo = 0, Ram = "—", DefaultPort = 39000, DefaultRcon = 39001, DefaultPlayers = 4,
                Ports = new[] { new PortDef("Jeu", 0, true, false) },
                Rcon = RconKind.Source, Stop = StopKind.SourceRcon, StopCommands = new[] { "save", "quit" }, StopWaitSeconds = 15,
                Exe = "fauxserveur.exe", NetExes = new[] { "fauxserveur.exe" },
                StdoutLog = true, ReadyPattern = @"\*\*\* PRET \*\*\*",
                Args = e => "--faux-serveur " + e.RconPort + " " + e.RconPassword + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim())
            });
            // ce qui fait « le monde » (changer de monde ne touche qu'à ça ; les sauvegardes prennent tout SaveDirs)
            var wd = new Dictionary<string, string[]> {
                { "valheim", new[] { "sauvegardes\\worlds_local", "sauvegardes\\worlds" } },
                { "zomboid", new[] { "Zomboid\\Saves", "Zomboid\\db" } },
                { "palworld", new[] { "Pal\\Saved\\SaveGames" } },
                { "enshrouded", new[] { "savegame" } },
                { "7dtd", new[] { "UserData" } },
                { "ark", new[] { "ShooterGame\\Saved\\SavedArks" } },
                { "arkse", new[] { "ShooterGame\\Saved\\SavedArks" } },
                { "astroneer", new[] { "Astro\\Saved\\SaveGames" } },
                { "unturned", new[] { MoreGames.UntDir + "\\Level", MoreGames.UntDir + "\\Players" } },
                { "soulmask", new[] { "WS\\Saved\\Worlds" } },
                { "theforest", new[] { "donnees\\Multiplayer", "donnees\\saves" } },
                { "vrising", new[] { "save-data\\Saves" } },
                { "minecraft", new[] { "mondes" } },
                { "factorio", new[] { "saves" } },
                { "sotf", new[] { "donnees\\Saves" } },
                { "terraria", new[] { "mondes" } },
                { "tmodloader", new[] { "donnees\\Worlds" } },
                { "dst", new[] { MoreGames.DstCluster + "\\Master\\save", MoreGames.DstCluster + "\\Caves\\save" } },
                { "abiotic", new[] { "AbioticFactor\\Saved\\SaveGames\\Server\\Worlds" } },
                { "corekeeper", new[] { "donnees\\worlds", "donnees\\worldgenparams" } },
                { "test", new[] { "monde" } } };
            foreach (var g in l)
            {
                string[] w; if (wd.TryGetValue(g.Id, out w)) g.WorldDirs = w;
                if (g.Id == "gmod") g.NoWorlds = true;
            }
            foreach (var g in l) SettingsData.Extend(g);
            return l;
        }

        static string Cs2Mode(string mode)
        {
            switch (mode)
            {
                case "casual": return " +game_type 0 +game_mode 0";
                case "deathmatch": return " +game_type 1 +game_mode 2";
                case "armsrace": return " +game_type 1 +game_mode 0";
                case "wingman": return " +game_type 0 +game_mode 2";
                default: return " +game_type 0 +game_mode 1";
            }
        }

        // ================================================================== réglages écrits par jeu

        /// <summary>Modifie (ou ajoute) des lignes clé=valeur d'un fichier .ini simple.</summary>
        public static void IniSet(string path, Dictionary<string, string> values)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
            foreach (var kv in values)
            {
                int i = lines.FindIndex(x => x.StartsWith(kv.Key + "=", StringComparison.Ordinal));
                if (i >= 0) lines[i] = kv.Key + "=" + kv.Value; else lines.Add(kv.Key + "=" + kv.Value);
            }
            File.WriteAllLines(path, lines, new UTF8Encoding(false));
        }

        /// <summary>Zomboid : on reprend la ligne java de StartServer64.bat (le classpath change selon la version).</summary>
        public static string ZomboidArgs(ServerEntry e)
        {
            string bat = Path.Combine(e.Dir, "StartServer64.bat");
            string line = null;
            if (File.Exists(bat))
                line = File.ReadAllLines(bat).FirstOrDefault(x => x.IndexOf("java.exe", StringComparison.OrdinalIgnoreCase) >= 0);
            if (line == null) throw new InvalidOperationException("StartServer64.bat introuvable ou inattendu : le serveur Zomboid est-il bien installé ?");
            var m = Regex.Match(line, @"java\.exe""?\s+(.*)$", RegexOptions.IgnoreCase);
            if (!m.Success) throw new InvalidOperationException("Ligne java de StartServer64.bat pas comprise.");
            string args = m.Groups[1].Value;
            args = Regex.Replace(args, @"%\*|%\d", "").Trim();
            int ram = e.RamGo > 0 ? e.RamGo : 8;
            args = Regex.Replace(args, @"-Xms\S+", "-Xms2g");
            args = Regex.Replace(args, @"-Xmx\S+", "-Xmx" + ram + "g");
            if (!args.Contains("-Xmx")) args = "-Xmx" + ram + "g " + args;
            args = "-Ddeployment.user.cachedir=" + Q(Path.Combine(e.Dir, "Zomboid")) + " " + args;
            return args + " -servername mydashboard -adminpassword " + Q(e.AdminPassword)
                + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim());
        }

        public static void PalworldPrepare(ServerEntry e)
        {
            string cfgDir = Path.Combine(e.Dir, "Pal", "Saved", "Config", "WindowsServer");
            string cfg = Path.Combine(cfgDir, "PalWorldSettings.ini");
            string def = Path.Combine(e.Dir, "DefaultPalWorldSettings.ini");
            string text = null;
            if (File.Exists(cfg)) { text = File.ReadAllText(cfg); if (!text.Contains("OptionSettings=")) text = null; }
            if (text == null && File.Exists(def)) text = File.ReadAllText(def);
            if (text == null) return;
            text = PalworldPatch(text, new Dictionary<string, string> {
                { "ServerName", "\"" + Clean(e.Name) + "\"" }, { "ServerPassword", "\"" + Clean(e.Password) + "\"" },
                { "AdminPassword", "\"" + e.RconPassword + "\"" }, { "RCONEnabled", "True" }, { "RCONPort", e.RconPort.ToString() },
                { "PublicPort", e.Port.ToString() }, { "ServerPlayerMaxNum", e.MaxPlayers.ToString() } });
            var extra = new Dictionary<string, string>();
            if (Set(e, "ServerDescription")) extra["ServerDescription"] = "\"" + Clean(O(e, "ServerDescription")) + "\"";
            foreach (var k in new[] { "ExpRate", "PalCaptureRate", "DayTimeSpeedRate", "NightTimeSpeedRate" }) if (Set(e, k)) extra[k] = N(e, k);
            if (Set(e, "DeathPenalty")) extra["DeathPenalty"] = Clean(O(e, "DeathPenalty"));
            if (Set(e, "bEnableInvaderEnemy")) extra["bEnableInvaderEnemy"] = B(e, "bEnableInvaderEnemy") ? "True" : "False";
            if (extra.Count > 0) text = PalworldPatch(text, extra);
            if (!text.Contains("[/Script/Pal.PalGameWorldSettings]"))
                text = "[/Script/Pal.PalGameWorldSettings]\r\n" + text;
            Directory.CreateDirectory(cfgDir);
            File.WriteAllText(cfg, text, new UTF8Encoding(false));
        }

        /// <summary>Change des clés dans la ligne OptionSettings=(Clé=valeur,…) de Palworld.</summary>
        public static string PalworldPatch(string text, Dictionary<string, string> values)
        {
            var m = Regex.Match(text, @"OptionSettings=\((.*)\)", RegexOptions.Singleline);
            if (!m.Success) return text;
            string inner = m.Groups[1].Value;
            foreach (var kv in values)
            {
                var rx = new Regex(@"(^|,)" + Regex.Escape(kv.Key) + @"=(""[^""]*""|[^,]*)");
                if (rx.IsMatch(inner)) inner = rx.Replace(inner, mm => mm.Groups[1].Value + kv.Key + "=" + kv.Value, 1);
                else inner = inner + (inner.Length > 0 ? "," : "") + kv.Key + "=" + kv.Value;
            }
            return text.Substring(0, m.Groups[1].Index) + inner + text.Substring(m.Groups[1].Index + m.Groups[1].Length);
        }

        public static void EnshroudedPrepare(ServerEntry e)
        {
            var js = new JavaScriptSerializer();
            string path = Path.Combine(e.Dir, "enshrouded_server.json");
            Dictionary<string, object> d = null;
            try { if (File.Exists(path)) d = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(path)); } catch { d = null; }
            if (d == null)
            {
                d = new Dictionary<string, object>();
                d["saveDirectory"] = "./savegame";
                d["logDirectory"] = "./logs";
                d["ip"] = "0.0.0.0";
                d["gameSettingsPreset"] = "Default";
                d["userGroups"] = new object[] {
                    Group("Admin", e.AdminPassword, true),
                    Group("Friend", string.IsNullOrEmpty(e.Password) ? "" : e.Password, false) };
            }
            d["name"] = Clean(e.Name);
            d["slotCount"] = e.MaxPlayers;
            if (Set(e, "gameSettingsPreset")) d["gameSettingsPreset"] = Clean(O(e, "gameSettingsPreset"));
            d["queryPort"] = e.Port + 1;
            if (d.ContainsKey("gamePort")) d["gamePort"] = e.Port;
            if (d.ContainsKey("password")) d["password"] = Clean(e.Password);
            var groups = d.ContainsKey("userGroups") ? d["userGroups"] as System.Collections.ArrayList : null;
            if (groups != null)
                foreach (var g in groups.OfType<Dictionary<string, object>>())
                {
                    object n; g.TryGetValue("name", out n);
                    if ("Admin".Equals(n as string)) g["password"] = e.AdminPassword;
                    else if ("Friend".Equals(n as string)) g["password"] = Clean(e.Password);
                }
            File.WriteAllText(path, Pretty(js.Serialize(d)), new UTF8Encoding(false));
        }

        static Dictionary<string, object> Group(string name, string pw, bool admin)
        {
            return new Dictionary<string, object> {
                { "name", name }, { "password", pw }, { "canKickBan", admin }, { "canAccessInventories", true },
                { "canEditBase", true }, { "canExtendBase", true }, { "reservedSlots", 0 } };
        }

        public static void SevenDaysPrepare(ServerEntry e)
        {
            string mine = Path.Combine(e.Dir, "mydashboard_config.xml");
            string orig = Path.Combine(e.Dir, "serverconfig.xml");
            if (!File.Exists(mine))
            {
                if (!File.Exists(orig)) return;
                File.Copy(orig, mine);
            }
            string x = File.ReadAllText(mine);
            var vals = new Dictionary<string, string> {
                { "ServerName", Clean(e.Name) }, { "ServerPassword", Clean(e.Password) }, { "ServerPort", e.Port.ToString() },
                { "ServerMaxPlayerCount", e.MaxPlayers.ToString() }, { "TelnetEnabled", "true" }, { "TelnetPort", e.RconPort.ToString() },
                { "TelnetPassword", e.RconPassword }, { "UserDataFolder", Path.Combine(e.Dir, "UserData") } };
            var g7 = Get("7dtd");
            foreach (var o in g7.Options) if (o.File == null && Set(e, o.Key)) vals[o.Key] = Clean(O(e, o.Key));
            foreach (var kv in vals) x = XmlProp(x, kv.Key, kv.Value);
            File.WriteAllText(mine, x, new UTF8Encoding(false));
        }

        /// <summary>Change &lt;property name="X" value="…"/&gt; (hors commentaires), ou l'ajoute.</summary>
        public static string XmlProp(string x, string name, string value)
        {
            string v = System.Security.SecurityElement.Escape(value);
            var rx = new Regex(@"<property\s+name=""" + Regex.Escape(name) + @"""\s+value=""[^""]*""");
            // on ignore les propriétés en commentaire
            var stripped = Regex.Replace(x, "<!--.*?-->", mm => new string(' ', mm.Length), RegexOptions.Singleline);
            var m = rx.Match(stripped);
            if (m.Success)
                return x.Substring(0, m.Index) + "<property name=\"" + name + "\" value=\"" + v + "\"" + x.Substring(m.Index + m.Length);
            int end = x.LastIndexOf("</ServerSettings>", StringComparison.Ordinal);
            string line = "\t<property name=\"" + name + "\" value=\"" + v + "\" />\r\n";
            return end >= 0 ? x.Substring(0, end) + line + x.Substring(end) : x + line;
        }

        public static void VRisingPrepare(ServerEntry e)
        {
            var js = new JavaScriptSerializer();
            string dir = Path.Combine(e.Dir, "save-data", "Settings");
            string path = Path.Combine(dir, "ServerHostSettings.json");
            string def = Path.Combine(e.Dir, "VRisingServer_Data", "StreamingAssets", "Settings", "ServerHostSettings.json");
            Dictionary<string, object> d = null;
            try
            {
                if (File.Exists(path)) d = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(path));
                else if (File.Exists(def)) d = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(def));
            }
            catch { d = null; }
            if (d == null) d = new Dictionary<string, object>();
            d["Name"] = Clean(e.Name);
            d["Port"] = e.Port;
            d["QueryPort"] = e.Port + 1;
            d["MaxConnectedUsers"] = e.MaxPlayers;
            d["Password"] = Clean(e.Password);
            d["SaveName"] = string.IsNullOrWhiteSpace(e.World) ? "monde1" : Clean(e.World);
            d["Rcon"] = new Dictionary<string, object> { { "Enabled", true }, { "Port", e.RconPort }, { "Password", e.RconPassword } };
            if (Set(e, "Description")) d["Description"] = Clean(O(e, "Description"));
            if (Set(e, "ListOnSteam")) { d["ListOnSteam"] = B(e, "ListOnSteam"); d["ListOnEOS"] = B(e, "ListOnSteam"); }
            Directory.CreateDirectory(dir);
            File.WriteAllText(path, Pretty(js.Serialize(d)), new UTF8Encoding(false));

            // réglages de partie : on part du fichier complet du jeu (la page Réglages y change ensuite ce que Scotty a choisi)
            string gpath = Path.Combine(dir, "ServerGameSettings.json");
            string gdef = Path.Combine(e.Dir, "VRisingServer_Data", "StreamingAssets", "Settings", "ServerGameSettings.json");
            try { if (!File.Exists(gpath) && File.Exists(gdef)) File.Copy(gdef, gpath); } catch { }
            if (!Set(e, "GameModeType") && !Set(e, "ClanSize")) return;
            Dictionary<string, object> gd = null;
            try
            {
                if (File.Exists(gpath)) gd = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(gpath));
                else if (File.Exists(gdef)) gd = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(gdef));
            }
            catch { gd = null; }
            if (gd == null) return;   // le jeu n'est pas encore installé : on ne crée pas un fichier incomplet
            if (Set(e, "GameModeType")) gd["GameModeType"] = Clean(O(e, "GameModeType"));
            if (Set(e, "ClanSize")) { int cs; if (int.TryParse(O(e, "ClanSize"), out cs)) gd["ClanSize"] = cs; }
            File.WriteAllText(gpath, Pretty(js.Serialize(gd)), new UTF8Encoding(false));
        }

        /// <summary>Remet en forme un JSON compact (lisible si Scotty ouvre le fichier).</summary>
        public static string Pretty(string json)
        {
            var b = new StringBuilder(); int ind = 0; bool str = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '"' && (i == 0 || json[i - 1] != '\\')) str = !str;
                if (str) { b.Append(c); continue; }
                if (c == '{' || c == '[') { b.Append(c).Append("\r\n").Append(new string(' ', ++ind * 2)); }
                else if (c == '}' || c == ']') { b.Append("\r\n").Append(new string(' ', --ind * 2)).Append(c); }
                else if (c == ',') { b.Append(",\r\n").Append(new string(' ', ind * 2)); }
                else if (c == ':') b.Append(": ");
                else b.Append(c);
            }
            return b.ToString();
        }
    }
}
