using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Media;

namespace MyDashboard.ServeursApp
{
    /// <summary>Abiotic Factor, Terraria avec mods (tModLoader), et les chargeurs de mods des jeux de MoreGames.</summary>
    public static partial class MoreGames
    {
        static WebClient Client()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var wc = new WebClient { Encoding = Encoding.UTF8 };
            wc.Headers[HttpRequestHeader.UserAgent] = "MyDashboard/" + AppInfo.Version;
            return wc;
        }

        static string TempFile(string ext) { return Path.Combine(Path.GetTempPath(), "md-jeu-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ext); }

        /// <summary>Dernière version publiée d'un dépôt GitHub : étiquette et adresse du premier fichier dont le nom convient. null si rien.</summary>
        public static string[] GithubAsset(string json, Func<string, bool> wanted)
        {
            try
            {
                var rel = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json) as Dictionary<string, object>;
                if (rel == null || !rel.ContainsKey("assets")) return null;
                string tag = rel.ContainsKey("tag_name") ? Convert.ToString(rel["tag_name"]) : "";
                foreach (var a in ((object[])rel["assets"]).OfType<Dictionary<string, object>>())
                {
                    var n = Convert.ToString(a["name"]);
                    if (wanted(n)) return new[] { tag, Convert.ToString(a["browser_download_url"]), n };
                }
            }
            catch { }
            return null;
        }

        static string[] GithubLatest(string repo, string tag, Func<string, bool> wanted)
        {
            using (var wc = Client())
            {
                wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                string url = "https://api.github.com/repos/" + repo + "/releases/" + (string.IsNullOrEmpty(tag) ? "latest" : "tags/" + tag);
                return GithubAsset(wc.DownloadString(url), wanted);
            }
        }

        /// <summary>Sort tout un zip dans un dossier (sans rien écrire en dehors). Renvoie le nombre de fichiers.</summary>
        public static int ExtractAll(ZipArchive z, string dir, string stripPrefix)
        {
            string root = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
            int n = 0;
            foreach (var f in z.Entries.Where(x => x.Name.Length > 0))
            {
                string p = f.FullName.Replace('\\', '/');
                if (stripPrefix != null)
                {
                    if (!p.StartsWith(stripPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                    p = p.Substring(stripPrefix.Length);
                }
                string dest = Path.GetFullPath(Path.Combine(dir, p.Replace('/', '\\')));
                if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                f.ExtractToFile(dest, true);
                n++;
            }
            return n;
        }

        // ================================================================== Sons of the Forest : RedLoader

        public static bool RedLoaderInstalled(ServerEntry e)
        {
            return Directory.Exists(Path.Combine(e.Dir, "_Redloader")) && File.Exists(Path.Combine(e.Dir, "version.dll"));
        }

        public static string RedLoaderInstall(ServerEntry e, Action<string> log)
        {
            if (!File.Exists(Path.Combine(e.Dir, "SonsOfTheForestDS.exe"))) return "installe d'abord le serveur";
            log("RedLoader : recherche de la dernière version sur GitHub…");
            var a = GithubLatest("ToniMacaroni/RedLoader", null, n => n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
            if (a == null) return "fichier de RedLoader introuvable sur GitHub";
            string zip = TempFile(".zip");
            try
            {
                log("Téléchargement de RedLoader " + a[0] + "…");
                using (var wc = Client()) wc.DownloadFile(a[1], zip);
                int n;
                using (var z = ZipFile.OpenRead(zip)) n = ExtractAll(z, e.Dir, null);
                if (n == 0 || !RedLoaderInstalled(e)) return "le zip de RedLoader n'a pas la forme attendue";
                Directory.CreateDirectory(Path.Combine(e.Dir, "Mods"));
                return null;
            }
            finally { try { File.Delete(zip); } catch { } }
        }

        // ================================================================== Abiotic Factor

        public const int AbioticQuery = 19238;   // 7777 → 27015

        public static GameDef Abiotic()
        {
            return new GameDef
            {
                SaveDirs = new[] { "AbioticFactor\\Saved\\SaveGames\\Server" },
                QueryOffset = AbioticQuery,
                Id = "abiotic", SteamGame = 427410, Name = "Abiotic Factor", Short = "AF", Colors = new[] { C("#EA580C"), C("#0F766E") },
                Blurb = "Survie en coop dans un labo souterrain, à 6 de préférence.",
                JoinOffset = 0, JoinHow = "Rejoindre un serveur → cherche « {n} » dans la liste",
                AppId = 2857200, SizeGo = 4, Ram = "4 à 8 Go",
                DefaultPort = 7777, DefaultPlayers = 6, MaxPlayersLimit = 24,
                Ports = new[] { new PortDef("Jeu", 0, true, false), new PortDef("Liste des serveurs", AbioticQuery, true, false) },
                Rcon = RconKind.None, Stop = StopKind.CtrlC, StopWaitSeconds = 30,
                HasPassword = true,
                Exe = "AbioticFactor\\Binaries\\Win64\\AbioticFactorServer-Win64-Shipping.exe", NetExes = new[] { "AbioticFactor\\Binaries\\Win64\\AbioticFactorServer-Win64-Shipping.exe" },
                Options = new[] {
                    OptionDef.Text("mods", "Mods (numéros mod.io)", "", "Les numéros des mods sur mod.io, séparés par des points-virgules, dépendances comprises."),
                    OptionDef.Text("modiotoken", "Jeton mod.io", "", "Facultatif : un jeton personnel créé sur mod.io (compte gratuit). Avec lui, les mods ne sont pas retéléchargés à chaque démarrage et les dépendances viennent toutes seules. C'est un secret, ne le partage pas."),
                    OptionDef.Bool("modswarn", "Démarrer même si un mod affiche un avertissement", false, null) },
                ConfigFiles = new[] { "AbioticFactor\\Saved\\SaveGames\\Server\\Worlds\\Monde\\SandboxSettings.ini", "AbioticFactor\\Saved\\SaveGames\\Server\\Admin.ini" },
                ModsFolder = null, ModsNote = "Les mods d'Abiotic Factor viennent de mod.io : mets leurs numéros dans les réglages du serveur (Essentiel → Mods). Le serveur les télécharge au démarrage. Vérifie sur la page de chaque mod s'il doit aussi être installé chez les joueurs.",
                Note = "Pour être admin en jeu : Échap → gestion des joueurs, avec le mot de passe admin (visible dans les réglages du serveur). Au-dessus de 6 joueurs, le jeu prévient que ce n'est pas prévu pour.",
                Log = e => Path.Combine(e.Dir, "AbioticFactor", "Saved", "Logs", "AbioticFactor.log"),
                Args = e =>
                {
                    string mods = Regex.Replace(Catalog.O(e, "mods").Replace(',', ';').Replace(' ', ';'), "[^0-9;]", "");
                    mods = string.Join(";", mods.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
                    string token = Regex.Replace(Catalog.O(e, "modiotoken"), "[^A-Za-z0-9._\\-]", "");
                    return "-log -newconsole -useperfthreads -NoAsyncLoadingThread -MaxServerPlayers=" + e.MaxPlayers + " -PORT=" + e.Port + " -QueryPort=" + (e.Port + AbioticQuery)
                        + (string.IsNullOrEmpty(e.Password) ? "" : " -ServerPassword=" + Q(e.Password))
                        + (string.IsNullOrEmpty(e.AdminPassword) ? "" : " -AdminPassword=" + Q(e.AdminPassword))
                        + " -SteamServerName=" + Q(e.Name) + " -WorldSaveName=Monde"
                        + (mods.Length > 0 ? " -Mods=" + mods : "")
                        + (mods.Length > 0 && token.Length > 0 ? " -ModioToken=" + token : "")
                        + (mods.Length > 0 && Catalog.B(e, "modswarn") ? " -OverrideModWarnings" : "")
                        + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim());
                }
            };
        }

        // ================================================================== Terraria avec mods (tModLoader)

        public const int TmlApp = 1281930;

        /// <summary>Version de .NET demandée par tModLoader (lue dans tModLoader.runtimeconfig.json). null si pas trouvée.</summary>
        public static string TmlDotnetVersion(string runtimeConfigJson)
        {
            var m = Regex.Match(runtimeConfigJson ?? "", "\"name\"\\s*:\\s*\"Microsoft\\.NETCore\\.App\"\\s*,\\s*\"version\"\\s*:\\s*\"([0-9][0-9A-Za-z.\\-]*)\"");
            if (!m.Success) m = Regex.Match(runtimeConfigJson ?? "", "\"version\"\\s*:\\s*\"([0-9]+\\.[0-9]+\\.[0-9][0-9A-Za-z.\\-]*)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        public static string TmlInstall(ServerEntry e, Action<string> log, Runtime r)
        {
            string want = Catalog.Clean(Catalog.O(e, "tversion")).Replace(" ", "");
            log("tModLoader : recherche de la version sur GitHub…");
            r.ProgressText = "Recherche de la version de tModLoader…";
            string[] a;
            try { a = GithubLatest("tModLoader/tModLoader", want.Length > 0 ? want : null, n => n == "tModLoader.zip"); }
            catch (Exception ex) { return "GitHub ne répond pas (" + ex.Message + ")" + (want.Length > 0 ? " : vérifie le numéro de version (" + want + ")" : ""); }
            if (a == null) return "tModLoader.zip introuvable sur GitHub";
            Directory.CreateDirectory(e.Dir);
            string dll = Path.Combine(e.Dir, "tModLoader.dll");
            if (e.Build != a[0] || !File.Exists(dll))
            {
                string zip = Path.Combine(e.Dir, "tModLoader.zip");
                var err = NewGames.Download(a[1], zip, "tModLoader " + a[0], r, log);
                if (err != null) return err;
                if (r.CancelInstall) { try { File.Delete(zip); } catch { } return "annulé"; }
                try { using (var z = ZipFile.OpenRead(zip)) ExtractAll(z, e.Dir, null); }
                catch (Exception ex) { return "zip illisible (" + ex.Message + "), réessaie"; }
                finally { try { File.Delete(zip); } catch { } }
                if (!File.Exists(dll)) return "tModLoader.dll absent du zip";
            }
            else log("tModLoader " + a[0] + " est déjà installé.");

            // .NET : la version exacte que tModLoader demande, dans le dossier du serveur (rien d'installé dans Windows)
            string cfg = Path.Combine(e.Dir, "tModLoader.runtimeconfig.json");
            string ver = File.Exists(cfg) ? TmlDotnetVersion(File.ReadAllText(cfg)) : null;
            if (ver == null) return "version de .NET demandée par tModLoader pas trouvée";
            string dotnet = Path.Combine(e.Dir, "dotnet", "dotnet.exe");
            string mark = Path.Combine(e.Dir, "dotnet", "mydashboard-version.txt");
            if (!File.Exists(dotnet) || !File.Exists(mark) || File.ReadAllText(mark).Trim() != ver)
            {
                string dz = Path.Combine(e.Dir, "dotnet-runtime.zip");
                string name = "dotnet-runtime-" + ver + "-win-x64.zip";
                string derr = null;
                foreach (var host in new[] { "https://builds.dotnet.microsoft.com/dotnet/Runtime/", "https://dotnetcli.azureedge.net/dotnet/Runtime/" })
                {
                    derr = NewGames.Download(host + ver + "/" + name, dz, ".NET " + ver, r, log);
                    if (derr == null || r.CancelInstall) break;
                }
                if (r.CancelInstall) { try { File.Delete(dz); } catch { } return "annulé"; }
                if (derr != null) return ".NET " + ver + " pas téléchargé : " + derr;
                try
                {
                    using (var z = ZipFile.OpenRead(dz)) ExtractAll(z, Path.Combine(e.Dir, "dotnet"), null);
                    File.WriteAllText(mark, ver);
                }
                catch (Exception ex) { return ".NET : zip illisible (" + ex.Message + "), réessaie"; }
                finally { try { File.Delete(dz); } catch { } }
                if (!File.Exists(dotnet)) return "dotnet.exe absent du zip de .NET";
            }
            e.Build = a[0];
            log("tModLoader " + a[0] + " installé (.NET " + ver + ").");
            return null;
        }

        /// <summary>Noms internes des mods à activer : ceux du Workshop (actifs) et les .tmod posés à la main.</summary>
        public static List<string> TmlEnabled(ServerEntry e)
        {
            var names = new List<string>();
            foreach (var m in Workshop.Active(e))
            {
                string dir = Workshop.ContentDir(TmlApp, m.Id);
                try
                {
                    if (!Directory.Exists(dir)) continue;
                    foreach (var f in Directory.EnumerateFiles(dir, "*.tmod", SearchOption.AllDirectories))
                    {
                        string n = Path.GetFileNameWithoutExtension(f);
                        if (!names.Contains(n)) names.Add(n);
                    }
                }
                catch { }
            }
            string local = Path.Combine(e.Dir, "donnees", "Mods");
            try
            {
                if (Directory.Exists(local))
                    foreach (var f in Directory.GetFiles(local, "*.tmod"))
                    {
                        string n = Path.GetFileNameWithoutExtension(f);
                        if (!names.Contains(n)) names.Add(n);
                    }
            }
            catch { }
            return names;
        }

        /// <summary>Écrit Mods\enabled.json : sans lui, tModLoader ne charge aucun mod.</summary>
        public static void TmlApplyMods(ServerEntry e)
        {
            string dir = Path.Combine(e.Dir, "donnees", "Mods");
            Directory.CreateDirectory(dir);
            var names = TmlEnabled(e);
            File.WriteAllText(Path.Combine(dir, "enabled.json"), "[" + string.Join(",", names.Select(n => "\r\n  \"" + n.Replace("\\", "").Replace("\"", "") + "\"")) + (names.Count > 0 ? "\r\n" : "") + "]\r\n", new UTF8Encoding(false));
        }

        public static void TmlPrepare(ServerEntry e)
        {
            string worlds = Path.Combine(e.Dir, "donnees", "Worlds");
            Directory.CreateDirectory(worlds);
            TerrariaWriteConfig(e, worlds);
            TmlApplyMods(e);
        }

        public static GameDef TModLoader()
        {
            return new GameDef
            {
                Id = "tmodloader", SteamGame = 1281930, Name = "Terraria avec mods (tModLoader)", Short = "TM", Colors = new[] { C("#7C3AED"), C("#15803D") },
                Blurb = "Terraria moddé : Calamity, Thorium et les autres mods du Workshop.",
                JoinOffset = 0, JoinHow = "Dans tModLoader : Multijoueur → Rejoindre via IP, l'adresse puis le port ({a})",
                AppId = 0, SizeGo = 1, Ram = "2 à 6 Go",
                DefaultPort = 7777, DefaultRcon = 0, DefaultPlayers = 8, MaxPlayersLimit = 255,
                Ports = new[] { new PortDef("Jeu", 0, false, true) },
                Rcon = RconKind.Typed, Stop = StopKind.Typed, StopCommands = new[] { "exit" }, StopWaitSeconds = 90,
                SaveCommand = "save", SayCommand = "say {m}", SaveWaitSeconds = 5,
                SaveDirs = new[] { "donnees\\Worlds", "donnees\\Mods", "donnees\\ModConfigs", TerrariaConfig, "banlist.txt" },
                HasPassword = true,
                WorldLabel = "Nom du monde", WorldDefault = "monde", WorldOptions = new[] { "autocreate", "difficulty", "seed" },
                Exe = "tModLoader.dll", NetExes = new[] { "dotnet\\dotnet.exe" },
                StdoutLog = true, ReadyPattern = @"Server started",
                Env = new Dictionary<string, string> { { "DOTNET_ROLL_FORWARD", "Disable" } },
                Options = new[] {
                    new OptionDef { Key = "autocreate", Label = "Taille du monde", Kind = OptKind.Choice, Default = "2", NewWorld = true,
                        Choices = new[] { new[] { "1", "Petit" }, new[] { "2", "Moyen" }, new[] { "3", "Grand" } } },
                    new OptionDef { Key = "difficulty", Label = "Difficulté", Kind = OptKind.Choice, Default = "0", NewWorld = true,
                        Choices = new[] { new[] { "0", "Classique" }, new[] { "1", "Expert" }, new[] { "2", "Maître" }, new[] { "3", "Voyage" } } },
                    new OptionDef { Key = "seed", Label = "Graine du monde", Kind = OptKind.Text, Default = "", NewWorld = true, Hint = "Vide = au hasard." },
                    OptionDef.Text("tversion", "Version de tModLoader", "", "Vide = la dernière version stable. Sinon l'étiquette exacte de la version sur GitHub (par exemple v2026.10.3.1), puis « Mettre à jour ».") },
                ConfigFiles = new[] { TerrariaConfig, "banlist.txt", "donnees\\Mods\\enabled.json" },
                ModsFolder = "donnees\\Mods", ModsNote = "Ajoute les mods par leur page du Workshop : MyDashboard les télécharge et les active. Un fichier .tmod posé à la main est activé aussi. Les joueurs reçoivent les mods du serveur en se connectant (réglage « Télécharger les mods des serveurs » de tModLoader, allumé par défaut).",
                Note = "Tes potes doivent lancer tModLoader (gratuit sur Steam si on a Terraria), pas le Terraria normal. tModLoader suit une version plus ancienne de Terraria (1.4.4) : un monde de la dernière version ne s'ouvrira pas.",
                InstallNote = "MyDashboard télécharge tModLoader sur GitHub (environ 60 Mo) et .NET chez Microsoft (environ 30 Mo), dans le dossier du serveur. Rien n'est installé dans Windows.",
                Launch = e => Path.Combine(e.Dir, "dotnet", "dotnet.exe"),
                Args = e => "tModLoader.dll -server -nosteam -config " + Q(Path.Combine(e.Dir, TerrariaConfig))
                    + " -tmlsavedirectory " + Q(Path.Combine(e.Dir, "donnees")) + " -steamworkshopfolder " + Q(Path.Combine(Servers.SteamCmdDir, "steamapps", "workshop"))
                    + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim()),
                Prepare = TmlPrepare,
                Installer = TmlInstall,
                LatestVersion = e => null
            };
        }
    }
}
