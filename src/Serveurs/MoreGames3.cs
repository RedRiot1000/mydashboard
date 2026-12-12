using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace MyDashboard.ServeursApp
{
    /// <summary>Core Keeper.</summary>
    public static partial class MoreGames
    {
        // ================================================================== Core Keeper

        // lettres et chiffres acceptés dans un identifiant de partie (sans Y, y, x, 0, O)
        const string CkAlphabet = "ABCDEFGHIJKLMNPQRSTUVWXZabcdefghijklmnopqrstuvwz123456789";

        public static bool CkValidId(string id)
        {
            return id != null && id.Length >= 15 && id.Length <= 28 && id.All(c => CkAlphabet.IndexOf(c) >= 0);
        }

        public static string CkNewId()
        {
            var bytes = new byte[28];
            using (var rng = new System.Security.Cryptography.RNGCryptoServiceProvider()) rng.GetBytes(bytes);
            var b = new StringBuilder();
            foreach (var x in bytes) b.Append(CkAlphabet[x % CkAlphabet.Length]);
            return b.ToString();
        }

        /// <summary>L'identifiant de partie du serveur : celui des réglages s'il est valable, sinon un neuf, gardé pour de bon.</summary>
        public static string CkGameId(ServerEntry e)
        {
            string id = Catalog.O(e, "gameid").Trim();
            if (CkValidId(id)) return id;
            id = CkNewId();
            Catalog.Put(e, "gameid", id);
            try { Servers.Save(); } catch { }
            return id;
        }

        public static void CkPrepare(ServerEntry e)
        {
            Directory.CreateDirectory(Path.Combine(e.Dir, "donnees"));
            CkGameId(e);
        }

        /// <summary>Zip d'un mod « dossier » : le dossier qui contient le fichier repère va dans le dossier des mods.</summary>
        public static string ExtractFolderMod(System.IO.Compression.ZipArchive z, string modsDir, string zipName, string marker)
        {
            var mk = z.Entries.Where(x => x.Name.Equals(marker, StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.FullName.Length).FirstOrDefault();
            if (mk == null) return "ce zip ne contient pas de " + marker + " : ce n'est pas un mod pour ce jeu";
            string prefix = mk.FullName.Replace('\\', '/');
            prefix = prefix.Substring(0, prefix.Length - mk.Name.Length);
            string name = prefix.TrimEnd('/');
            name = name.Length > 0 ? name.Substring(name.LastIndexOf('/') + 1) : zipName;
            name = Regex.Replace(name, "[^A-Za-z0-9 ._\\-]", "").Trim('.', ' ');
            if (name.Length == 0) name = "mod";
            int n = ExtractAll(z, Path.Combine(modsDir, name), prefix);
            return n > 0 ? null : "zip vide";
        }

        public static GameDef CoreKeeper()
        {
            return new GameDef
            {
                SaveDirs = new[] { "donnees" },
                Id = "corekeeper", SteamGame = 1621690, Name = "Core Keeper", Short = "CK", Colors = new[] { C("#0E7490"), C("#A16207") },
                Blurb = "Aventure et minage sous terre, jusqu'à 8 joueurs et plus.",
                JoinOffset = 0, JoinHow = "Rejoindre une partie → colle l'identifiant de partie : {g}",
                JoinCode = e => { string id = Catalog.O(e, "gameid").Trim(); return CkValidId(id) ? id : "(créé au premier démarrage, visible dans les réglages)"; },
                AppId = 1963720, SizeGo = 1, Ram = "2 à 4 Go",
                DefaultPort = 27015, DefaultPlayers = 8, MaxPlayersLimit = 100,
                Ports = new[] { new PortDef("Jeu (connexion directe seulement)", 0, true, false) },
                Rcon = RconKind.None, Stop = StopKind.Close, StopWaitSeconds = 45,
                HasPassword = true,
                Exe = "CoreKeeperServer.exe", NetExes = new[] { "CoreKeeperServer.exe" },
                ReadyPattern = @"Started session with info",
                Options = new[] {
                    OptionDef.Text("gameid", "Identifiant de partie", "", "C'est ce que tes potes collent pour rejoindre. Vide = créé tout seul au premier démarrage. Pour en choisir un : 15 à 28 lettres et chiffres, sans Y, y, x, 0 ni O. Le changer coupe l'accès à ceux qui ont l'ancien."),
                    OptionDef.Bool("direct", "Connexion directe par IP (pour les joueurs hors Steam)", false, "Éteint : tout passe par le relais de Steam, aucun port à ouvrir, joueurs Steam seulement. Allumé : le port du serveur doit être ouvert, les joueurs Epic, GOG et Microsoft Store peuvent rejoindre par IP avec le mot de passe, et ton adresse IP devient visible."),
                    OptionDef.Int("slot", "Emplacement du monde", 0, 0, 29, "Un numéro par monde. Changer de numéro ouvre un autre monde, l'ancien est gardé.") },
                ConfigFiles = new[] { "donnees\\ServerConfig.json", "donnees\\Admins.json", "GameInfo.txt" },
                ModsFolder = "CoreKeeperServer_Data\\StreamingAssets\\Mods",
                ModsNote = "Chaque mod est un dossier (avec son ModManifest.json) : ajoute le zip téléchargé sur mod.io, il est rangé au bon endroit. Pense aux mods dont il dépend (souvent CoreLib). Tous les joueurs doivent avoir les mêmes mods, aux mêmes versions. Un mod prévu seulement pour les joueurs peut empêcher le serveur de démarrer : mets-le de côté si ça arrive.",
                Note = "Le mot de passe ne sert qu'à la connexion directe par IP (28 caractères au plus). Avec l'identifiant de partie, garde-le pour tes potes : c'est lui qui ouvre la porte. Admin, expulsion et bannissement se font en jeu, dans le menu pause.",
                Log = e => Path.Combine(e.Dir, "CoreKeeperServerLog.txt"),
                Args = e =>
                {
                    int slot; if (!int.TryParse(Catalog.O(e, "slot"), out slot) || slot < 0 || slot > 29) slot = 0;
                    string pw = Catalog.Clean(e.Password); if (pw.Length > 28) pw = pw.Substring(0, 28);
                    string id = Catalog.O(e, "gameid").Trim();
                    return "-batchmode -logfile " + Q(Path.Combine(e.Dir, "CoreKeeperServerLog.txt")) + " -world " + slot + " -worldname " + Q(e.Name)
                        + " -maxplayers " + e.MaxPlayers + " -datapath " + Q(Path.Combine(e.Dir, "donnees"))
                        + (CkValidId(id) ? " -gameid " + id : "")
                        + (Catalog.B(e, "direct") ? " -port " + e.Port + " -ip 0.0.0.0" + (pw.Length > 0 ? " -password " + Q(pw) : "") : "")
                        + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim());
                },
                Prepare = CkPrepare
            };
        }
    }
}
