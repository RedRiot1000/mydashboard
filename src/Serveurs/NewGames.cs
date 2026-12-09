using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Media;

namespace MyDashboard.ServeursApp
{
    /// <summary>Jeux hors SteamCMD : Minecraft (Paper + Java fourni) et Factorio (repris du jeu installé).</summary>
    public static class NewGames
    {
        static Color C(string h) { return Modules.C(h); }
        static string Q(string s) { return "\"" + Catalog.Clean(s) + "\""; }

        // ================================================================== téléchargements

        static Dictionary<string, object> GetJson(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var rq = (HttpWebRequest)WebRequest.Create(url);
            rq.Timeout = 20000; rq.UserAgent = "MyDashboard/" + AppInfo.Version;
            using (var rs = rq.GetResponse()) using (var sr = new StreamReader(rs.GetResponseStream()))
                return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(sr.ReadToEnd()) as Dictionary<string, object>;
        }

        static object GetAny(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var rq = (HttpWebRequest)WebRequest.Create(url);
            rq.Timeout = 20000; rq.UserAgent = "MyDashboard/" + AppInfo.Version;
            using (var rs = rq.GetResponse()) using (var sr = new StreamReader(rs.GetResponseStream()))
                return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(sr.ReadToEnd());
        }

        /// <summary>Télécharge un fichier avec la progression dans la page. Renvoie null ou le problème.</summary>
        public static string Download(string url, string dest, string what, Runtime r, Action<string> log)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            string tmp = dest + ".part";
            try
            {
                var rq = (HttpWebRequest)WebRequest.Create(url);
                rq.Timeout = 30000; rq.UserAgent = "MyDashboard/" + AppInfo.Version;
                using (var rs = rq.GetResponse())
                using (var src = rs.GetResponseStream())
                using (var dst = new FileStream(tmp, FileMode.Create))
                {
                    long total = rs.ContentLength, done = 0; var buf = new byte[1 << 16]; int n;
                    DateTime shown = DateTime.MinValue;
                    while ((n = src.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (r != null && r.CancelInstall) return "annulé";
                        dst.Write(buf, 0, n); done += n;
                        if (r != null && total > 0 && (DateTime.Now - shown).TotalMilliseconds > 250)
                        {
                            shown = DateTime.Now;
                            r.Progress = done * 100.0 / total;
                            r.ProgressText = "Téléchargement de " + what + " : " + r.Progress.ToString("0") + " % (" + Servers.Gb(done) + " sur " + Servers.Gb(total) + ")";
                        }
                    }
                }
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(tmp, dest);
                return null;
            }
            catch (Exception ex) { try { File.Delete(tmp); } catch { } return what + " : " + ex.Message; }
        }

        static string Sha256(string file)
        {
            using (var s = File.OpenRead(file)) using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }

        // ================================================================== Minecraft (Paper)

        public class PaperBuild { public string Version, Url, Sha256; public int Build; public bool Stable; public string Id { get { return Version + "-" + Build; } } }

        /// <summary>
        /// La version de Paper à installer : celle demandée, sinon la plus récente qui a une version stable.
        /// (Les toutes dernières versions de Minecraft sont souvent encore en « alpha » chez Paper.)
        /// </summary>
        public static PaperBuild PaperLatest(string wanted)
        {
            var p = GetJson("https://fill.papermc.io/v3/projects/paper");
            var versions = new List<string>();
            var groups = p["versions"] as Dictionary<string, object>;
            if (groups != null) foreach (var gv in groups.Values) foreach (var v in (gv as object[]) ?? new object[0]) versions.Add(Convert.ToString(v));
            versions = versions.Where(v => Regex.IsMatch(v, @"^\d+(\.\d+)+$")).ToList();
            if (!string.IsNullOrWhiteSpace(wanted)) versions = versions.Where(v => v == wanted.Trim()).ToList();
            PaperBuild fallback = null;
            foreach (var v in versions.Take(6))
            {
                var arr = GetAny("https://fill.papermc.io/v3/projects/paper/versions/" + v + "/builds") as object[];
                if (arr == null) continue;
                foreach (var o in arr)
                {
                    var b = ParseBuild(v, o as Dictionary<string, object>);
                    if (b == null) continue;
                    if (b.Stable) return b;
                    if (fallback == null) fallback = b;
                }
                if (!string.IsNullOrWhiteSpace(wanted)) break;
            }
            return fallback;
        }

        public static PaperBuild ParseBuild(string version, Dictionary<string, object> d)
        {
            if (d == null) return null;
            object dl, ch, id;
            if (!d.TryGetValue("downloads", out dl) || !d.TryGetValue("id", out id)) return null;
            var s = (dl as Dictionary<string, object>);
            object def; if (s == null || !s.TryGetValue("server:default", out def)) return null;
            var f = def as Dictionary<string, object>; if (f == null) return null;
            string sha = null; object cs;
            if (f.TryGetValue("checksums", out cs)) { var c = cs as Dictionary<string, object>; object v; if (c != null && c.TryGetValue("sha256", out v)) sha = Convert.ToString(v); }
            d.TryGetValue("channel", out ch);
            return new PaperBuild { Version = version, Build = Convert.ToInt32(id), Url = Convert.ToString(f["url"]), Sha256 = sha, Stable = string.Equals(Convert.ToString(ch), "STABLE", StringComparison.OrdinalIgnoreCase) };
        }

        /// <summary>Version de Java demandée par cette version de Minecraft (lue chez Mojang), 21 si inconnue.</summary>
        public static int JavaFor(string mcVersion)
        {
            try
            {
                var man = GetJson("https://piston-meta.mojang.com/mc/game/version_manifest_v2.json");
                foreach (var o in (man["versions"] as object[]) ?? new object[0])
                {
                    var v = o as Dictionary<string, object>;
                    if (v == null || Convert.ToString(v["id"]) != mcVersion) continue;
                    var vj = GetJson(Convert.ToString(v["url"]));
                    object jv; if (vj.TryGetValue("javaVersion", out jv)) return Convert.ToInt32(((Dictionary<string, object>)jv)["majorVersion"]);
                }
            }
            catch { }
            return 21;
        }

        /// <summary>Java (JRE Temurin d'Adoptium) dans &lt;dossier&gt;\java, s'il n'y est pas déjà dans la bonne version.</summary>
        public static string EnsureJava(string dir, int major, Runtime r, Action<string> log)
        {
            string jdir = Path.Combine(dir, "java");
            string release = Path.Combine(jdir, "release");
            if (File.Exists(release) && Regex.IsMatch(File.ReadAllText(release), "JAVA_VERSION=\"" + major + "[.\"]") && File.Exists(Path.Combine(jdir, "bin", "java.exe"))) { log("Java " + major + " déjà là."); return null; }
            log("Recherche de Java " + major + " (Adoptium Temurin)…");
            var arr = GetAny("https://api.adoptium.net/v3/assets/latest/" + major + "/hotspot?architecture=x64&image_type=jre&os=windows&vendor=eclipse") as object[];
            if (arr == null || arr.Length == 0) return "Java " + major + " introuvable chez Adoptium";
            var pkg = ((Dictionary<string, object>)((Dictionary<string, object>)((Dictionary<string, object>)arr[0])["binary"])["package"]);
            string url = Convert.ToString(pkg["link"]); string sum = pkg.ContainsKey("checksum") ? Convert.ToString(pkg["checksum"]) : null;
            string zip = Path.Combine(dir, "java.zip");
            var err = Download(url, zip, "Java " + major, r, log);
            if (err != null) return err;
            if (sum != null && Sha256(zip) != sum.ToLowerInvariant()) { File.Delete(zip); return "Java : fichier abîmé (empreinte différente), réessaie"; }
            r.ProgressText = "Mise en place de Java…"; r.Progress = -1;
            string tmp = Path.Combine(dir, "java.extraction");
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            ZipFile.ExtractToDirectory(zip, tmp);
            File.Delete(zip);
            var inner = Directory.GetDirectories(tmp).FirstOrDefault(d => File.Exists(Path.Combine(d, "bin", "java.exe")));
            if (inner == null) { Directory.Delete(tmp, true); return "Java : archive inattendue"; }
            if (Directory.Exists(jdir)) Directory.Delete(jdir, true);
            Directory.Move(inner, jdir);
            Directory.Delete(tmp, true);
            log("Java " + major + " installé.");
            return null;
        }

        public static string MinecraftInstall(ServerEntry e, Action<string> log, Runtime r)
        {
            log("Recherche de la version de Paper…");
            r.ProgressText = "Recherche de la dernière version de Paper…";
            var b = PaperLatest(Catalog.O(e, "mcversion"));
            if (b == null) return "aucune version de Paper trouvée" + (Catalog.O(e, "mcversion").Length > 0 ? " pour Minecraft " + Catalog.O(e, "mcversion") : "");
            log("Paper " + b.Version + " build " + b.Build + (b.Stable ? "" : " (pas encore marquée stable)") + ".");
            var err = EnsureJava(e.Dir, JavaFor(b.Version), r, log);
            if (err != null) return err;
            if (r.CancelInstall) return "annulé";
            string jar = Path.Combine(e.Dir, "server.jar");
            if (e.Build == b.Id && File.Exists(jar)) { log("Paper est déjà à jour."); return null; }
            string tmp = Path.Combine(e.Dir, "server.jar.neuf");
            err = Download(b.Url, tmp, "Paper " + b.Version, r, log);
            if (err != null) return err;
            if (b.Sha256 != null && Sha256(tmp) != b.Sha256.ToLowerInvariant()) { File.Delete(tmp); return "Paper : fichier abîmé (empreinte différente), réessaie"; }
            if (File.Exists(jar)) File.Delete(jar);
            File.Move(tmp, jar);
            e.Build = b.Id;
            log("Paper " + b.Id + " installé.");
            return null;
        }

        public static void MinecraftPrepare(ServerEntry e)
        {
            // CLUF accepté dans le formulaire (obligatoire pour tout serveur Minecraft)
            File.WriteAllText(Path.Combine(e.Dir, "eula.txt"), "# CLUF accepte dans MyDashboard (https://aka.ms/MinecraftEULA)\r\neula=true\r\n");
            string path = Path.Combine(e.Dir, "server.properties");
            var vals = new Dictionary<string, string> {
                { "server-port", e.Port.ToString() }, { "query.port", e.Port.ToString() }, { "enable-rcon", "true" }, { "rcon.port", e.RconPort.ToString() },
                { "rcon.password", e.RconPassword }, { "max-players", e.MaxPlayers.ToString() }, { "level-name", string.IsNullOrWhiteSpace(e.World) ? "world" : Catalog.Clean(e.World) },
                { "motd", Catalog.Clean(e.Name) } };
            foreach (var k in new[] { "difficulty", "gamemode", "pvp", "level-seed", "online-mode", "view-distance", "white-list" })
                if (Catalog.Set(e, k)) vals[k] = Catalog.O(e, k).Replace("\r", "").Replace("\n", " ");
            Catalog.IniSet(path, vals);
        }

        public static GameDef Minecraft()
        {
            return new GameDef
            {
                Id = "minecraft", SteamGame = 0, Name = "Minecraft (Java)", Short = "MC", Colors = new[] { C("#16A34A"), C("#78350F") },
                Blurb = "Le Minecraft Java de tes potes, avec Paper (plus rapide) et ses plugins.",
                JoinOffset = 0, JoinHow = "Multijoueur → Ajouter un serveur : {a}",
                AppId = 0, SizeGo = 1, Ram = "2 à 6 Go",
                DefaultPort = 25565, DefaultRcon = 25575, DefaultPlayers = 10, MaxPlayersLimit = 200,
                Ports = new[] { new PortDef("Jeu", 0, false, true) },
                Rcon = RconKind.Source, Stop = StopKind.SourceRcon, StopCommands = new[] { "save-all", "stop" }, StopWaitSeconds = 60,
                SaveCommand = "save-all", SayCommand = "say {m}", SaveWaitSeconds = 3,
                SaveDirs = new[] { "mondes", "server.properties", "whitelist.json", "ops.json", "banned-players.json" },
                HasRam = true, WorldLabel = "Nom du monde", WorldDefault = "world", WorldOptions = new[] { "level-seed" },
                Exe = "server.jar", NetExes = new[] { "java\\bin\\java.exe" },
                StdoutLog = true, ReadyPattern = @"Done \(\d",
                Options = new[] {
                    OptionDef.Choice("difficulty", "Difficulté", "easy", null, new[] { "peaceful", "Paisible" }, new[] { "easy", "Facile" }, new[] { "normal", "Normale" }, new[] { "hard", "Difficile" }),
                    OptionDef.Choice("gamemode", "Mode de jeu", "survival", null, new[] { "survival", "Survie" }, new[] { "creative", "Créatif" }, new[] { "adventure", "Aventure" }),
                    OptionDef.Bool("pvp", "Les joueurs peuvent se blesser entre eux (PvP)", true, "Versions plus anciennes que 1.21.9 seulement. Ensuite, c'est une règle de jeu : dans la console, /gamerule pvp false."),
                    OptionDef.Text("level-seed", "Graine du monde", "", "Vide = au hasard. Sert à la création d'un nouveau monde."),
                    OptionDef.Int("view-distance", "Distance d'affichage (tronçons)", 10, 3, 32, "Plus bas = moins de mémoire et de processeur."),
                    OptionDef.Text("mcversion", "Version de Minecraft", "", "Vide = la plus récente qui a une version stable de Paper. Mets celle de tes potes si elle est plus ancienne (ex. 26.3), puis « Mettre à jour »."),
                    OptionDef.Bool("online-mode", "Comptes Minecraft officiels seulement", true, "Éteint, n'importe qui peut prendre le nom de quelqu'un d'autre : à éviter.") },
                ConfigFiles = new[] { "server.properties", "bukkit.yml", "spigot.yml", "config\\paper-global.yml", "ops.json" },
                ModsFolder = "plugins", ModsNote = "Les plugins Paper sont des fichiers .jar : trouve-les sur hangar.papermc.io ou modrinth.com (version « Paper »). Les joueurs n'ont rien à installer.",
                Note = "Installer un serveur Minecraft veut dire accepter le CLUF de Minecraft (aka.ms/MinecraftEULA). Pour devenir admin dans le jeu : op TonPseudo dans la console.",
                InstallNote = "MyDashboard télécharge Paper (papermc.io, ~55 Mo) et Java (Adoptium Temurin, ~60 Mo) dans le dossier du serveur.",
                Launch = e => Path.Combine(e.Dir, "java", "bin", "java.exe"),
                Args = e => "-Xms1G -Xmx" + (e.RamGo > 0 ? e.RamGo : 4) + "G -jar server.jar --nogui --world-container mondes" + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim()),
                Prepare = MinecraftPrepare,
                Installer = MinecraftInstall,
                LatestVersion = e => { var b = PaperLatest(Catalog.O(e, "mcversion")); return b == null ? null : b.Id; }
            };
        }

        // ================================================================== Factorio (repris du jeu installé)

        /// <summary>Dossier du jeu Factorio installé (Steam, sinon les emplacements habituels). null si introuvable.</summary>
        public static string FactorioGame()
        {
            var roots = new List<string>();
            try
            {
                var steam = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
                if (!string.IsNullOrEmpty(steam))
                {
                    steam = steam.Replace('/', '\\');
                    roots.Add(steam);
                    var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                    if (File.Exists(vdf)) foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s*\"([^\"]+)\"")) roots.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
                }
            }
            catch { }
            foreach (var r in roots.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var d = Path.Combine(r, "steamapps", "common", "Factorio");
                if (File.Exists(Path.Combine(d, "bin", "x64", "factorio.exe"))) return d;
            }
            foreach (var d in new[] { @"C:\Program Files\Factorio", @"C:\Program Files (x86)\Factorio" })
                if (File.Exists(Path.Combine(d, "bin", "x64", "factorio.exe"))) return d;
            return null;
        }

        /// <summary>Version d'une installation de Factorio (data\base\info.json).</summary>
        public static string FactorioVersion(string dir)
        {
            try
            {
                var j = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(Path.Combine(dir, "data", "base", "info.json"))) as Dictionary<string, object>;
                return j == null ? null : Convert.ToString(j["version"]);
            }
            catch { return null; }
        }

        public static string FactorioInstall(ServerEntry e, Action<string> log, Runtime r)
        {
            string game = Catalog.O(e, "gamedir");
            if (game.Length == 0 || !File.Exists(Path.Combine(game, "bin", "x64", "factorio.exe"))) game = FactorioGame();
            if (game == null) return "Factorio n'est pas trouvé sur ce PC : installe-le (Steam ou factorio.com), ou indique son dossier dans les Réglages du serveur";
            string ver = FactorioVersion(game);
            log("Factorio trouvé : " + game + (ver != null ? " (version " + ver + ")" : "") + ".");
            log("Copie du jeu (bin et data) dans le dossier du serveur : le serveur Windows de Factorio, c'est le jeu lui-même.");
            foreach (var part in new[] { "bin", "data" })
            {
                string src = Path.Combine(game, part), dst = Path.Combine(e.Dir, part);
                if (Directory.Exists(dst)) Directory.Delete(dst, true);
                var err = Mover.CopyTree(src, dst, null, (f, p) => { r.Progress = p; r.ProgressText = "Copie de Factorio (" + part + ") : " + p.ToString("0") + " %"; }, () => r.CancelInstall);
                if (err != null) return "copie de Factorio : " + err;
            }
            WritePortable(e);
            e.Build = ver;
            return null;
        }

        static void WritePortable(ServerEntry e)
        {
            // tout (config, mods, sauvegardes, journal) reste dans le dossier du serveur, à part du Factorio de Scotty
            File.WriteAllText(Path.Combine(e.Dir, "config-path.cfg"), "config-path=__PATH__executable__/../../config\r\nuse-system-read-write-data-directories=false\r\n");
            Directory.CreateDirectory(Path.Combine(e.Dir, "config"));
            Directory.CreateDirectory(Path.Combine(e.Dir, "saves"));
            Directory.CreateDirectory(Path.Combine(e.Dir, "mods"));
        }

        public static string FactorioSave(ServerEntry e) { return Path.Combine(e.Dir, "saves", Servers.Slug(string.IsNullOrWhiteSpace(e.World) ? "usine" : e.World) + ".zip"); }

        /// <summary>Recopie les mods du Factorio de Scotty (%APPDATA%\Factorio\mods) : seulement ce qui a changé, rien n'est retiré.</summary>
        public static int SyncMods(ServerEntry e)
        {
            string src = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Factorio", "mods");
            string dst = Path.Combine(e.Dir, "mods");
            if (!Directory.Exists(src)) return 0;
            int n = 0;
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src))
            {
                string to = Path.Combine(dst, Path.GetFileName(f));
                var a = new FileInfo(f); var b = new FileInfo(to);
                if (b.Exists && b.Length == a.Length && b.LastWriteTimeUtc >= a.LastWriteTimeUtc) continue;
                try { File.Copy(f, to, true); n++; } catch { }
            }
            foreach (var d in Directory.GetDirectories(src))
            {
                string to = Path.Combine(dst, Path.GetFileName(d));
                if (Directory.Exists(to) && Directory.GetLastWriteTimeUtc(to) >= Directory.GetLastWriteTimeUtc(d)
                    && Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).All(f => File.Exists(Path.Combine(to, f.Substring(d.Length + 1))) && File.GetLastWriteTimeUtc(Path.Combine(to, f.Substring(d.Length + 1))) >= File.GetLastWriteTimeUtc(f))) continue;
                if (Mover.CopyTree(d, to, null, null, null) == null) n++;
            }
            return n;
        }

        public static void FactorioPrepare(ServerEntry e)
        {
            WritePortable(e);
            if (Catalog.O(e, "syncmods") != "false") SyncMods(e);
            // réglages du serveur : à partir de l'exemple fourni avec le jeu
            var js = new JavaScriptSerializer();
            string path = Path.Combine(e.Dir, "server-settings.json");
            Dictionary<string, object> d = null;
            try
            {
                if (File.Exists(path)) d = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(path));
                else
                {
                    var ex = Path.Combine(e.Dir, "data", "server-settings.example.json");
                    if (File.Exists(ex)) d = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(ex));
                }
            }
            catch { d = null; }
            if (d == null) d = new Dictionary<string, object>();
            d["name"] = Catalog.Clean(e.Name);
            d["max_players"] = e.MaxPlayers;
            d["game_password"] = Catalog.Clean(e.Password);
            d["visibility"] = new Dictionary<string, object> { { "public", false }, { "lan", true } };
            if (Catalog.Set(e, "description")) d["description"] = Catalog.Clean(Catalog.O(e, "description"));
            int ai; if (int.TryParse(Catalog.O(e, "autosave"), out ai)) d["autosave_interval"] = ai;
            d["auto_pause"] = Catalog.O(e, "autopause") != "false";
            File.WriteAllText(path, Catalog.Pretty(js.Serialize(d)), new UTF8Encoding(false));

            // première fois : créer la partie
            string save = FactorioSave(e);
            if (File.Exists(save)) return;
            string exe = Path.Combine(e.Dir, "bin", "x64", "factorio.exe");
            // réglages « monde neuf » de la page Réglages (génération de la carte, ennemis, pollution…)
            // map-settings.json doit être complet : on part de l'exemple du jeu si Scotty en a changé un réglage
            var gf = Catalog.Get("factorio");
            string msPath = Path.Combine(e.Dir, "map-settings.json"), msEx = Path.Combine(e.Dir, "data", "map-settings.example.json");
            if (!File.Exists(msPath) && File.Exists(msEx) && gf.Options.Any(o => o.File == "mapset" && Catalog.Set(e, o.Key)))
                try { File.Copy(msEx, msPath); } catch { }
            Settings.Apply(e);
            string gen = Path.Combine(e.Dir, "map-gen-settings.json"), mset = Path.Combine(e.Dir, "map-settings.json");
            string more = (File.Exists(gen) ? " --map-gen-settings \"" + gen + "\"" : "") + (File.Exists(mset) ? " --map-settings \"" + mset + "\"" : "");
            var psi = new System.Diagnostics.ProcessStartInfo(exe, "--create \"" + save + "\"" + more) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = e.Dir, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var p = System.Diagnostics.Process.Start(psi))
            {
                p.StandardOutput.ReadToEndAsync(); p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(300000)) { try { p.Kill(); } catch { } throw new InvalidOperationException("Factorio n'a pas réussi à créer la partie (trop long)."); }
            }
            if (!File.Exists(save)) throw new InvalidOperationException("Factorio n'a pas créé la partie : regarde factorio-current.log dans le dossier du serveur.");
        }

        public static GameDef Factorio()
        {
            return new GameDef
            {
                Id = "factorio", SteamGame = 427520, Name = "Factorio", Short = "FA", Colors = new[] { C("#EA580C"), C("#44403C") },
                Blurb = "Usine en coop avec tes potes, avec tes propres mods.",
                JoinOffset = 0, JoinHow = "Multijoueur → Se connecter à une adresse : {a}",
                AppId = 0, SizeGo = 4, Ram = "2 à 8 Go",
                DefaultPort = 34197, DefaultRcon = 27115, DefaultPlayers = 8, MaxPlayersLimit = 64,
                Ports = new[] { new PortDef("Jeu", 0, true, false) },
                Rcon = RconKind.Source, Stop = StopKind.SourceRcon, StopCommands = new[] { "/server-save", "/quit" }, StopWaitSeconds = 40,
                SaveCommand = "/server-save", SayCommand = "{m}", SaveWaitSeconds = 3,
                SaveDirs = new[] { "saves", "server-settings.json", "server-adminlist.json", "server-banlist.json" },
                HasPassword = true, WorldLabel = "Nom de la partie", WorldDefault = "usine",
                Exe = "bin\\x64\\factorio.exe", NetExes = new[] { "bin\\x64\\factorio.exe" },
                ReadyPattern = @"Hosting game at IP ADDR|changing state from\(CreatingGame\) to\(InGame\)",
                Options = new[] {
                    OptionDef.Bool("syncmods", "Reprendre les mods de mon jeu à chaque démarrage", true, "Recopie les mods de ton Factorio (%APPDATA%\\Factorio\\mods), tes mods maison compris. Tes potes doivent avoir les mêmes."),
                    OptionDef.Text("description", "Description", "", null),
                    OptionDef.Int("autosave", "Sauvegarde automatique toutes les (minutes)", 10, 1, 120, null),
                    OptionDef.Bool("autopause", "Pause quand personne n'est connecté", true, null),
                    OptionDef.Text("gamedir", "Dossier du jeu Factorio", "", "Vide = trouvé tout seul (Steam). Le serveur Windows de Factorio, c'est le jeu lui-même : il est recopié ici à l'installation.") },
                ConfigFiles = new[] { "server-settings.json", "server-adminlist.json", "mods\\mod-list.json" },
                ModsFolder = "mods", ModsNote = "Les mods vont dans « mods » (zips). Avec « Reprendre les mods de mon jeu », ceux de ton Factorio y sont recopiés à chaque démarrage. En se connectant, tes potes se voient proposer les mods du portail ; tes mods maison, ils doivent les avoir.",
                Note = "Le serveur utilise une copie de ton Factorio : il tourne à part, avec ses propres réglages et sauvegardes. Pour être admin : ajoute ton pseudo dans server-adminlist.json (Réglages → Fichiers de config), au format [\"TonPseudo\"].",
                InstallNote = "Rien n'est téléchargé : MyDashboard recopie ton jeu Factorio (environ 4 Go) dans le dossier du serveur.",
                Log = e => Path.Combine(e.Dir, "factorio-current.log"),
                Args = e => "--start-server \"" + FactorioSave(e) + "\" --server-settings \"" + Path.Combine(e.Dir, "server-settings.json") + "\" --port " + e.Port
                    + " --rcon-bind 127.0.0.1:" + e.RconPort + " --rcon-password " + e.RconPassword
                    + (File.Exists(Path.Combine(e.Dir, "server-adminlist.json")) ? " --server-adminlist \"" + Path.Combine(e.Dir, "server-adminlist.json") + "\"" : "")
                    + (string.IsNullOrWhiteSpace(e.Extra) ? "" : " " + e.Extra.Trim()),
                Prepare = FactorioPrepare,
                Installer = FactorioInstall,
                LatestVersion = e => { string g = Catalog.O(e, "gamedir"); if (g.Length == 0) g = FactorioGame(); return g == null ? null : FactorioVersion(g); }
            };
        }
    }
}
