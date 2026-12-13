using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MyDashboard.ServeursApp
{
    /// <summary>Un mod installé (fichier ou dossier) dans le dossier des mods, ou mis de côté.</summary>
    public class ModItem
    {
        public string Name, Path, Version, Display;
        public bool Enabled, IsDir;
        public long Size;
        public DateTime When;
    }

    /// <summary>Un résultat de recherche (uMod).</summary>
    public class ModHit
    {
        public string Name, Title, Author, Description, Version, DownloadUrl, Downloads;
    }

    /// <summary>Chargeur de mods d'un jeu (Oxide, BepInEx, Metamod + CounterStrikeSharp).</summary>
    public class LoaderDef
    {
        public string Name, Blurb;
        public Func<ServerEntry, bool> IsInstalled;
        public Func<ServerEntry, Action<string>, string> Install;       // télécharge et installe ; null = ok
        public Func<ServerEntry, Action<string>, string> AfterUpdate;   // à refaire après chaque mise à jour du serveur (null = rien)
        public string AfterUpdateText;
        public string MissingText;      // phrase quand il n'est pas installé (défaut : « les mods ne seront pas chargés »)
    }

    /// <summary>Ce qu'on sait faire avec les mods d'un jeu.</summary>
    public class ModsDef
    {
        public LoaderDef Loader;
        public string[] Extensions;        // fichiers acceptés tels quels (en plus des .zip)
        public string Source;              // "umod", "thunderstore" ou null
        public string Community;           // communauté Thunderstore
        public bool HotLoad;               // pris en compte sans redémarrer
        public string FolderMarker;        // un mod est un dossier qui contient ce fichier (Core Keeper : ModManifest.json)
        public bool ZipAtRoot;             // le zip d'un mod se dézippe dans le dossier du serveur quand il contient déjà le dossier des mods
        public int WorkshopApp;            // numéro Steam du Workshop du jeu (0 = pas de Workshop)
        public bool WorkshopDownload;      // MyDashboard télécharge les mods par SteamCMD (sinon le serveur le fait tout seul)
        public bool WorkshopOrder;         // l'ordre de la liste compte
        public Action<ServerEntry> WorkshopApply;   // écrit la liste dans les fichiers du jeu
        public string WorkshopNote;
        public bool Thunderstore { get { return Source == "thunderstore"; } }
    }

    public static class Mods
    {
        public const string DisabledDir = "mods-desactives";

        static readonly Dictionary<string, ModsDef> defs = new Dictionary<string, ModsDef>
        {
            { "rust", new ModsDef { Source = "umod", Extensions = new[] { ".cs" }, HotLoad = true, Loader = new LoaderDef {
                Name = "Oxide (uMod)", Blurb = "Le chargeur de plugins de Rust. Une mise à jour de Rust l'efface : MyDashboard le remet après chaque mise à jour.",
                IsInstalled = e => File.Exists(Path.Combine(e.Dir, "RustDedicated_Data", "Managed", "Oxide.Rust.dll")),
                Install = InstallOxide, AfterUpdate = InstallOxide, AfterUpdateText = "Remettre Oxide après chaque mise à jour de Rust" } } },
            { "valheim", new ModsDef { Source = "thunderstore", Community = "valheim", Extensions = new[] { ".dll" }, Loader = new LoaderDef {
                Name = "BepInEx", Blurb = "Le chargeur de mods de Valheim (paquet BepInExPack_Valheim de Thunderstore).",
                IsInstalled = e => File.Exists(Path.Combine(e.Dir, "BepInEx", "core", "BepInEx.dll")) || File.Exists(Path.Combine(e.Dir, "BepInEx", "core", "BepInEx.Preloader.dll")),
                Install = (e, log) => InstallThunderstoreLoader(e, "denikson", "BepInExPack_Valheim", log) } } },
            { "vrising", new ModsDef { Source = "thunderstore", Community = "v-rising", Extensions = new[] { ".dll" }, Loader = new LoaderDef {
                Name = "BepInEx", Blurb = "Le chargeur de mods de V Rising (paquet BepInExPack_V_Rising de Thunderstore). Vérifie sur Thunderstore que les mods visés marchent avec la version actuelle du jeu.",
                IsInstalled = e => File.Exists(Path.Combine(e.Dir, "BepInEx", "core", "BepInEx.Core.dll")) || File.Exists(Path.Combine(e.Dir, "BepInEx", "core", "BepInEx.Unity.IL2CPP.dll")),
                Install = (e, log) => InstallThunderstoreLoader(e, "BepInEx", "BepInExPack_V_Rising", log) } } },
            { "cs2", new ModsDef { Extensions = new[] { ".dll" }, Loader = new LoaderDef {
                Name = "Metamod + CounterStrikeSharp", Blurb = "Metamod:Source charge CounterStrikeSharp, qui charge les plugins CS2. Une mise à jour de CS2 remet gameinfo.gi d'origine : MyDashboard le corrige après chaque mise à jour.",
                IsInstalled = e => Directory.Exists(Path.Combine(e.Dir, "game", "csgo", "addons", "metamod")) && Directory.Exists(Path.Combine(e.Dir, "game", "csgo", "addons", "counterstrikesharp")),
                Install = InstallCs2, AfterUpdate = (e, log) => PatchGameInfo(e, log), AfterUpdateText = "Corriger gameinfo.gi après chaque mise à jour de CS2" } } },
            { "7dtd", new ModsDef { Extensions = new string[0] } },
            { "gmod", new ModsDef { Extensions = new[] { ".gma" } } },
            { "palworld", new ModsDef { Extensions = new[] { ".pak" } } },
            { "sotf", new ModsDef { Extensions = new[] { ".dll" }, ZipAtRoot = true, Loader = new LoaderDef {
                Name = "RedLoader", Blurb = "Le chargeur de mods de Sons of the Forest, téléchargé sur GitHub. Il lui faut .NET 6 Desktop Runtime et Visual C++ 2015-2019 (x64) sur ce PC : s'il manque l'un des deux, le serveur ne démarre pas avec RedLoader.",
                IsInstalled = MoreGames.RedLoaderInstalled, Install = MoreGames.RedLoaderInstall } } },
            { "tmodloader", new ModsDef { Extensions = new[] { ".tmod" }, WorkshopApp = MoreGames.TmlApp, WorkshopDownload = true, WorkshopApply = MoreGames.TmlApplyMods,
                WorkshopNote = "MyDashboard télécharge chaque mod par SteamCMD (sans compte), puis l'active. Pense aux mods dont un mod dépend : leur page du Workshop les liste dans « Éléments requis »." } },
            { "corekeeper", new ModsDef { Extensions = new string[0], FolderMarker = "ModManifest.json" } },
            { "l4d2", new ModsDef { Extensions = new[] { ".vpk" }, Loader = new LoaderDef {
                Name = "Metamod + SourceMod", Blurb = "Le duo qui fait tourner les plugins de serveur (admin, votes, réglages cachés par sm_cvar…), téléchargé sur alliedmods.net. Rien à installer chez les joueurs.",
                MissingText = "Metamod + SourceMod n'est pas installé : les addons (.vpk) marchent sans lui, il ne sert qu'aux plugins.",
                IsInstalled = MoreGames.SourceModInstalled, Install = MoreGames.SourceModInstall } } },
            { "tf2", new ModsDef { Extensions = new[] { ".vpk" }, Loader = new LoaderDef {
                Name = "Metamod + SourceMod", Blurb = "Le duo qui fait tourner les plugins de serveur (admin, votes, réglages cachés par sm_cvar…), téléchargé sur alliedmods.net. Rien à installer chez les joueurs.",
                MissingText = "Metamod + SourceMod n'est pas installé : les cartes et les paquets .vpk marchent sans lui, il ne sert qu'aux plugins.",
                IsInstalled = MoreGames.SourceModInstalled, Install = MoreGames.SourceModInstall } } },
            { "css", new ModsDef { Extensions = new[] { ".vpk" }, Loader = new LoaderDef {
                Name = "Metamod + SourceMod", Blurb = "Le duo qui fait tourner les plugins de serveur (admin, votes, réglages cachés par sm_cvar…), téléchargé sur alliedmods.net. Rien à installer chez les joueurs.",
                MissingText = "Metamod + SourceMod n'est pas installé : les cartes et les paquets .vpk marchent sans lui, il ne sert qu'aux plugins.",
                IsInstalled = MoreGames.SourceModInstalled, Install = MoreGames.SourceModInstall } } },
            { "dods", new ModsDef { Extensions = new[] { ".vpk" }, Loader = new LoaderDef {
                Name = "Metamod + SourceMod", Blurb = "Le duo qui fait tourner les plugins de serveur (admin, votes, réglages cachés par sm_cvar…), téléchargé sur alliedmods.net. Rien à installer chez les joueurs.",
                MissingText = "Metamod + SourceMod n'est pas installé : les cartes et les paquets .vpk marchent sans lui, il ne sert qu'aux plugins.",
                IsInstalled = MoreGames.SourceModInstalled, Install = MoreGames.SourceModInstall } } },
            { "unturned", new ModsDef { WorkshopApp = 304930, WorkshopDownload = false, WorkshopApply = MoreGames.UntApplyMods,
                WorkshopNote = "Le serveur télécharge lui-même ces mods et ces cartes à son démarrage, avec ce dont ils dépendent, et les joueurs les reçoivent en se connectant. Pour jouer sur une carte du Workshop, ajoute-la ici puis écris son nom dans « Carte » (Réglages)." } },
            { "soulmask", new ModsDef { WorkshopApp = 2646460, WorkshopDownload = false,
                WorkshopNote = "Le serveur est censé télécharger ces mods à son démarrage. Si un mod ne se charge pas, copie son dossier depuis WS\\Mods de ton jeu vers WS\\Mods du serveur. Tes potes doivent être abonnés aux mêmes mods." } },
            { "arkse", new ModsDef { WorkshopApp = 346110, WorkshopDownload = false, WorkshopOrder = true, WorkshopApply = MoreGames.ArkSeApplyMods,
                WorkshopNote = "Le serveur télécharge lui-même ces mods à son démarrage (ça peut être long) et les charge dans l'ordre affiché. Une carte moddée se met en premier. Tes potes doivent être abonnés aux mêmes mods sur le Workshop : le jeu les installe en rejoignant." } },
            { "dst", new ModsDef { WorkshopApp = 322330, WorkshopDownload = false, WorkshopApply = MoreGames.DstApplyMods,
                WorkshopNote = "Le serveur télécharge lui-même ces mods à son démarrage, et les joueurs les reçoivent en rejoignant. Les options d'un mod se règlent dans modoverrides.lua (Réglages → Fichiers de config) : elles sont gardées." } },
            { "conan", new ModsDef { WorkshopApp = 440900, WorkshopDownload = true, WorkshopOrder = true, WorkshopApply = MoreGames.ConanApplyMods,
                WorkshopNote = "MyDashboard télécharge chaque mod par SteamCMD (sans compte) et écrit la liste dans l'ordre affiché : l'ordre compte. Prends les mods marqués « Enhanced » sur le Workshop, les anciens ne chargent plus. Tes potes doivent avoir les mêmes ; le jeu leur propose de les télécharger en rejoignant." } },
        };

        public static ModsDef Def(string game) { ModsDef d; return defs.TryGetValue(game, out d) ? d : null; }

        /// <summary>Dossier où vont les mods (plugins) de ce serveur.</summary>
        public static string Folder(ServerEntry e)
        {
            var g = Catalog.Get(e.Game);
            if (g.ModsFolder == null) return null;
            return Path.Combine(e.Dir, g.ModsFolder);
        }

        static string Disabled(ServerEntry e) { return Path.Combine(e.Dir, DisabledDir); }

        // ================================================================== liste, activer, retirer

        public static List<ModItem> List(ServerEntry e)
        {
            var l = new List<ModItem>();
            var dir = Folder(e);
            if (dir == null) return l;
            Collect(l, dir, true, e);
            Collect(l, Disabled(e), false, e);
            return l.OrderBy(m => m.Display, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static readonly HashSet<string> skipFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "readme.md", "readme.txt", "desktop.ini", "enabled.json", "enabled.json.bak", "metamod.vdf", "metamod_x64.vdf" };
        static readonly HashSet<string> skipDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "metamod", "sourcemod", "workshop" };

        static void Collect(List<ModItem> l, string dir, bool enabled, ServerEntry e)
        {
            if (!Directory.Exists(dir)) return;
            foreach (var d in Directory.GetDirectories(dir))
            {
                if (MoreGames.SourceGameDir(e.Game) != null && skipDirs.Contains(Path.GetFileName(d))) continue;
                var m = new ModItem { Name = Path.GetFileName(d), Path = d, IsDir = true, Enabled = enabled, When = Directory.GetLastWriteTime(d) };
                try { m.Size = Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length); } catch { }
                ReadManifest(m);
                l.Add(m);
            }
            foreach (var f in Directory.GetFiles(dir))
            {
                if (skipFiles.Contains(Path.GetFileName(f))) continue;
                var fi = new FileInfo(f);
                var m = new ModItem { Name = fi.Name, Path = f, Size = fi.Length, Enabled = enabled, When = fi.LastWriteTime };
                m.Display = Path.GetFileNameWithoutExtension(f);
                l.Add(m);
            }
        }

        static void ReadManifest(ModItem m)
        {
            m.Display = m.Name;
            try
            {
                var mf = Path.Combine(m.Path, "manifest.json");          // Thunderstore
                if (File.Exists(mf))
                {
                    var d = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(mf)) as Dictionary<string, object>;
                    object v;
                    if (d != null && d.TryGetValue("name", out v)) m.Display = Convert.ToString(v).Replace('_', ' ');
                    if (d != null && d.TryGetValue("version_number", out v)) m.Version = Convert.ToString(v);
                    return;
                }
                var mi = Path.Combine(m.Path, "ModInfo.xml");            // 7 Days
                if (File.Exists(mi))
                {
                    var x = File.ReadAllText(mi);
                    var dn = Regex.Match(x, "<DisplayName\\s+value=\"([^\"]*)\"");
                    var vn = Regex.Match(x, "<Version\\s+value=\"([^\"]*)\"");
                    if (dn.Success && dn.Groups[1].Value.Trim().Length > 0) m.Display = dn.Groups[1].Value;
                    if (vn.Success) m.Version = vn.Groups[1].Value;
                }
            }
            catch { }
        }

        /// <summary>Active ou met de côté un mod (déplacé dans « mods-desactives » du dossier du serveur, rien n'est effacé).</summary>
        public static string SetEnabled(ServerEntry e, ModItem m, bool on)
        {
            try
            {
                string target = Path.Combine(on ? Folder(e) : Disabled(e), m.Name);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                if (File.Exists(target) || Directory.Exists(target)) return "un mod du même nom existe déjà de l'autre côté";
                if (m.IsDir) Directory.Move(m.Path, target); else File.Move(m.Path, target);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        /// <summary>Retire un mod : il part à la corbeille.</summary>
        public static string Remove(ModItem m)
        {
            try
            {
                if (m.IsDir) Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(m.Path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                else Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(m.Path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        // ================================================================== ajouter depuis un fichier

        /// <summary>Ajoute un mod depuis un fichier choisi : zip (extrait au bon endroit) ou fichier accepté par le jeu.</summary>
        public static string AddFile(ServerEntry e, string file)
        {
            var d = Def(e.Game); var dir = Folder(e);
            if (d == null || dir == null) return "ce jeu n'a pas de dossier de mods";
            string ext = Path.GetExtension(file).ToLowerInvariant();
            try
            {
                Directory.CreateDirectory(dir);
                if (ext == ".zip")
                {
                    using (var z = ZipFile.OpenRead(file))
                    {
                        if (d.Thunderstore && z.GetEntry("manifest.json") != null)
                            return InstallThunderstoreZip(e, z, Path.GetFileNameWithoutExtension(file));
                        if (d.ZipAtRoot)
                        {
                            // archive faite pour être dézippée à la racine du serveur : elle contient déjà « Mods\… »
                            string top = Catalog.Get(e.Game).ModsFolder.Replace('\\', '/').TrimEnd('/') + "/";
                            if (z.Entries.Any(x => x.Name.Length > 0 && x.FullName.Replace('\\', '/').StartsWith(top, StringComparison.OrdinalIgnoreCase)))
                                return ExtractLoader(z, e.Dir, null);
                        }
                        if (d.FolderMarker != null) return MoreGames.ExtractFolderMod(z, dir, Path.GetFileNameWithoutExtension(file), d.FolderMarker);
                        return ExtractMod(z, dir, Path.GetFileNameWithoutExtension(file), d.Extensions);
                    }
                }
                if (d.Extensions.Contains(ext))
                {
                    File.Copy(file, Path.Combine(dir, Path.GetFileName(file)), true);
                    return null;
                }
                return "fichier pas reconnu pour " + Catalog.Get(e.Game).Name + " (attendu : .zip" + string.Concat(d.Extensions.Select(x => ", " + x)) + ")";
            }
            catch (Exception ex) { return ex.Message; }
        }

        /// <summary>Nom de dossier sûr pour un mod : lettres, chiffres, « _ . - » et espaces ; null si rien d'utilisable.</summary>
        public static string SafeModName(string n)
        {
            n = Regex.Replace(n ?? "", @"[^A-Za-z0-9_.\- ]", "_").Trim(' ', '.');
            if (n.Length == 0 || n.Length > 120 || n.Contains("..")) return null;
            return n;
        }

        static string Safe(string root, string rel)
        {
            var full = Path.GetFullPath(Path.Combine(root, rel.Replace('/', '\\')));
            var r = Path.GetFullPath(root).TrimEnd('\\') + "\\";
            return full.StartsWith(r, StringComparison.OrdinalIgnoreCase) ? full : null;   // pas de « ..\ » qui sort du dossier
        }

        static void Extract(ZipArchiveEntry z, string dest)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            z.ExtractToFile(dest, true);
        }

        /// <summary>
        /// Zip ordinaire : un seul dossier à la racine → extrait tel quel ; des fichiers à plat (ModInfo.xml…) → rangés dans un dossier au nom du zip ;
        /// que des fichiers acceptés (.cs, .dll…) → posés directement.
        /// </summary>
        public static string ExtractMod(ZipArchive z, string dir, string zipName, string[] exts)
        {
            var files = z.Entries.Where(x => x.Name.Length > 0).ToList();
            if (files.Count == 0) return "le zip est vide";
            var tops = files.Select(x => x.FullName.Replace('\\', '/').Split('/')).ToList();
            bool singleDir = tops.All(p => p.Length > 1) && tops.Select(p => p[0]).Distinct().Count() == 1;
            bool flatAccepted = tops.All(p => p.Length == 1 && exts.Contains(Path.GetExtension(p[0]).ToLowerInvariant()));
            string root = singleDir || flatAccepted ? dir : Path.Combine(dir, Regex.Replace(zipName, "[^A-Za-z0-9_.\\- ]", "_"));
            foreach (var f in files)
            {
                var dest = Safe(root, f.FullName); if (dest == null) continue;
                Extract(f, dest);
            }
            return null;
        }

        // ================================================================== Thunderstore (Valheim, V Rising)

        /// <summary>Lit « Auteur-Nom », « Auteur-Nom-1.2.3 » ou un lien thunderstore.io/c/…/p/Auteur/Nom/.</summary>
        public static bool ParsePackage(string s, out string owner, out string name)
        {
            owner = name = null;
            s = (s ?? "").Trim();
            var m = Regex.Match(s, @"thunderstore\.io/(?:c/[^/]+/)?(?:p|package)/([^/]+)/([^/?#]+)", RegexOptions.IgnoreCase);
            if (m.Success) { owner = m.Groups[1].Value; name = m.Groups[2].Value; return true; }
            m = Regex.Match(s, @"^([A-Za-z0-9_]+)-([A-Za-z0-9_]+?)(?:-\d+\.\d+\.\d+)?$");
            if (m.Success) { owner = m.Groups[1].Value; name = m.Groups[2].Value; return true; }
            return false;
        }

        static WebClient Client()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var wc = new WebClient { Encoding = Encoding.UTF8 };
            wc.Headers[HttpRequestHeader.UserAgent] = "MyDashboard/" + AppInfo.Version;
            return wc;
        }

        static string Temp(string ext) { return Path.Combine(Path.GetTempPath(), "md-mod-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ext); }

        /// <summary>Infos du paquet Thunderstore (dernière version) : url du zip, dépendances.</summary>
        public static Dictionary<string, object> PackageInfo(string owner, string name)
        {
            using (var wc = Client())
            {
                var json = wc.DownloadString("https://thunderstore.io/api/experimental/package/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(name) + "/");
                var d = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
                object latest;
                if (d == null || !d.TryGetValue("latest", out latest)) throw new Exception("paquet introuvable sur Thunderstore");
                return (Dictionary<string, object>)latest;
            }
        }

        /// <summary>Installe un mod Thunderstore et ses dépendances (BepInExPack exclu : c'est le chargeur).</summary>
        public static string InstallThunderstore(ServerEntry e, string owner, string name, Action<string> log, int depth = 0)
        {
            if (depth > 6) return null;
            if (name.StartsWith("BepInExPack", StringComparison.OrdinalIgnoreCase)) return null;
            var full = owner + "-" + name;
            var plugins = Path.Combine(e.Dir, "BepInEx", "plugins");
            if (depth > 0 && Directory.Exists(Path.Combine(plugins, full))) return null;   // dépendance déjà là
            log("Thunderstore : " + full + "…");
            var info = PackageInfo(owner, name);
            object deps;
            if (info.TryGetValue("dependencies", out deps) && deps is object[])
                foreach (var dep in (object[])deps)
                {
                    string o, n;
                    if (ParsePackage(Convert.ToString(dep), out o, out n))
                    {
                        var err = InstallThunderstore(e, o, n, log, depth + 1);
                        if (err != null) return "dépendance " + o + "-" + n + " : " + err;
                    }
                }
            string zip = Temp(".zip");
            try
            {
                using (var wc = Client()) wc.DownloadFile(Convert.ToString(info["download_url"]), zip);
                using (var z = ZipFile.OpenRead(zip)) return InstallThunderstoreZip(e, z, full);
            }
            finally { try { File.Delete(zip); } catch { } }
        }

        static readonly HashSet<string> tsRootSkip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "icon.png", "readme.md", "changelog.md", "license", "license.md", "license.txt" };

        /// <summary>Range un zip Thunderstore comme le font les gestionnaires de mods : plugins/, config/, patchers/, BepInEx/…</summary>
        public static string InstallThunderstoreZip(ServerEntry e, ZipArchive z, string fullName)
        {
            fullName = Regex.Replace(fullName, @"-\d+\.\d+\.\d+$", "");   // « Auteur-Mod-1.2.3.zip » → « Auteur-Mod »
            var mf = z.GetEntry("manifest.json");
            if (mf != null)
                try
                {
                    var d = new JavaScriptSerializer().DeserializeObject(new StreamReader(mf.Open()).ReadToEnd()) as Dictionary<string, object>;
                    object n;
                    if (d != null && d.TryGetValue("name", out n) && !fullName.Contains("-")) fullName = fullName + "-" + n;
                }
                catch { }
            // le nom vient du zip (fichier et manifeste) : jamais de « ..\ » ni de chemin dedans
            fullName = SafeModName(fullName);
            if (fullName == null) return "nom de mod refusé (caractères interdits)";
            string bep = Path.Combine(e.Dir, "BepInEx");
            string mine = Safe(Path.Combine(bep, "plugins"), fullName);
            if (mine == null) return "nom de mod refusé (il sortirait du dossier des plugins)";
            if (Directory.Exists(mine)) Directory.Delete(mine, true);   // mise à jour : on repart propre
            Directory.CreateDirectory(mine);
            foreach (var f in z.Entries.Where(x => x.Name.Length > 0))
            {
                var p = f.FullName.Replace('\\', '/');
                string dest;
                if (p.Equals("manifest.json", StringComparison.OrdinalIgnoreCase)) dest = Path.Combine(mine, "manifest.json");
                else if (!p.Contains("/") && tsRootSkip.Contains(p)) continue;
                else if (p.StartsWith("BepInEx/", StringComparison.OrdinalIgnoreCase)) dest = Safe(e.Dir, p);
                else if (p.StartsWith("plugins/", StringComparison.OrdinalIgnoreCase)) dest = Safe(mine, p.Substring(8));
                else if (p.StartsWith("config/", StringComparison.OrdinalIgnoreCase))
                {
                    dest = Safe(Path.Combine(bep, "config"), p.Substring(7));
                    if (dest != null && File.Exists(dest)) continue;   // ne pas écraser une config déjà réglée
                }
                else if (p.StartsWith("patchers/", StringComparison.OrdinalIgnoreCase)) dest = Safe(Path.Combine(bep, "patchers", fullName), p.Substring(9));
                else dest = Safe(mine, p);
                if (dest == null) continue;
                Extract(f, dest);
            }
            return null;
        }

        /// <summary>Le chargeur BepInEx : le contenu du dossier BepInExPack_* du zip va à la racine du serveur.</summary>
        static string InstallThunderstoreLoader(ServerEntry e, string owner, string name, Action<string> log)
        {
            log("Recherche de " + name + " sur Thunderstore…");
            var info = PackageInfo(owner, name);
            log("Téléchargement de " + name + " " + Convert.ToString(info["version_number"]) + "…");
            string zip = Temp(".zip");
            try
            {
                using (var wc = Client()) wc.DownloadFile(Convert.ToString(info["download_url"]), zip);
                using (var z = ZipFile.OpenRead(zip)) return ExtractLoader(z, e.Dir, name + "/");
            }
            finally { try { File.Delete(zip); } catch { } }
        }

        /// <summary>Extrait un zip de chargeur dans le dossier du serveur, en retirant éventuellement un dossier de tête.</summary>
        public static string ExtractLoader(ZipArchive z, string dir, string stripPrefix)
        {
            int n = 0;
            foreach (var f in z.Entries.Where(x => x.Name.Length > 0))
            {
                var p = f.FullName.Replace('\\', '/');
                if (stripPrefix != null)
                {
                    if (!p.StartsWith(stripPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                    p = p.Substring(stripPrefix.Length);
                }
                var dest = Safe(dir, p); if (dest == null) continue;
                Extract(f, dest); n++;
            }
            return n == 0 ? "rien d'utile dans le zip" : null;
        }

        // ================================================================== uMod (Rust)

        static string InstallOxide(ServerEntry e, Action<string> log)
        {
            log("Téléchargement d'Oxide (uMod) depuis GitHub…");
            string zip = Temp(".zip");
            try
            {
                using (var wc = Client()) wc.DownloadFile("https://github.com/OxideMod/Oxide.Rust/releases/latest/download/Oxide.Rust.zip", zip);
                log("Installation d'Oxide…");
                using (var z = ZipFile.OpenRead(zip)) return ExtractLoader(z, e.Dir, null);
            }
            finally { try { File.Delete(zip); } catch { } }
        }

        public static List<ModHit> SearchUmod(string query)
        {
            using (var wc = Client())
                return ParseUmod(wc.DownloadString("https://umod.org/plugins/search.json?query=" + Uri.EscapeDataString(query) + "&page=1&sort=downloads&sortdir=desc&categories%5B%5D=rust"));
        }

        public static List<ModHit> ParseUmod(string json)
        {
            var l = new List<ModHit>();
            var d = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json) as Dictionary<string, object>;
            object data;
            if (d == null || !d.TryGetValue("data", out data) || !(data is object[])) return l;
            foreach (Dictionary<string, object> p in ((object[])data).OfType<Dictionary<string, object>>())
            {
                Func<string, string> s = k => { object v; return p.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : null; };
                var h = new ModHit { Name = s("name"), Title = s("title") ?? s("name"), Author = s("author"), Description = s("description"),
                    Version = s("latest_release_version"), DownloadUrl = s("download_url"), Downloads = s("downloads_shortened") ?? s("downloads") };
                if (h.Name == null) continue;
                if (h.DownloadUrl == null) h.DownloadUrl = "https://umod.org/plugins/" + h.Name + ".cs";
                l.Add(h);
            }
            return l;
        }

        public static string InstallUmod(ServerEntry e, ModHit h)
        {
            try
            {
                var dir = Folder(e); Directory.CreateDirectory(dir);
                if (!Regex.IsMatch(h.Name ?? "", "^[A-Za-z0-9_]+$")) return "nom de plugin bizarre";
                using (var wc = Client()) wc.DownloadFile(h.DownloadUrl, Path.Combine(dir, h.Name + ".cs"));
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        // ================================================================== CS2 : Metamod + CounterStrikeSharp

        static string InstallCs2(ServerEntry e, Action<string> log)
        {
            string csgo = Path.Combine(e.Dir, "game", "csgo");
            if (!Directory.Exists(csgo)) return "installe d'abord le serveur CS2";
            string z1 = Temp(".zip"), z2 = Temp(".zip");
            try
            {
                // un client neuf par requête : WebClient perd ses en-têtes (dont l'identité) d'une requête à l'autre, et GitHub refuse alors (403)
                log("Metamod:Source : recherche de la dernière version…");
                string mm;
                using (var wc = Client()) mm = wc.DownloadString("https://mms.alliedmods.net/mmsdrop/2.0/mmsource-latest-windows").Trim();
                if (!Regex.IsMatch(mm, @"^mmsource-[\w.\-]+-windows\.zip$")) return "réponse inattendue du site de Metamod : " + mm;
                log("Téléchargement de " + mm + "…");
                using (var wc = Client()) wc.DownloadFile("https://mms.alliedmods.net/mmsdrop/2.0/" + mm, z1);
                log("CounterStrikeSharp : recherche de la dernière version sur GitHub…");
                Dictionary<string, object> rel;
                using (var wc = Client())
                {
                    wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                    rel = new JavaScriptSerializer().DeserializeObject(wc.DownloadString("https://api.github.com/repos/roflmuffin/CounterStrikeSharp/releases/latest")) as Dictionary<string, object>;
                }
                string url = null, aname = null;
                foreach (Dictionary<string, object> a in ((object[])rel["assets"]).OfType<Dictionary<string, object>>())
                {
                    var n = Convert.ToString(a["name"]);
                    if (n.Contains("with-runtime") && n.Contains("windows") && n.EndsWith(".zip")) { url = Convert.ToString(a["browser_download_url"]); aname = n; break; }
                }
                if (url == null) return "version Windows de CounterStrikeSharp introuvable";
                log("Téléchargement de " + aname + "…");
                using (var wc = Client()) wc.DownloadFile(url, z2);
                log("Installation…");
                string err;
                using (var z = ZipFile.OpenRead(z1)) err = ExtractLoader(z, csgo, null);
                if (err != null) return "Metamod : " + err;
                using (var z = ZipFile.OpenRead(z2)) err = ExtractLoader(z, csgo, null);
                if (err != null) return "CounterStrikeSharp : " + err;
                return PatchGameInfo(e, log);
            }
            finally { try { File.Delete(z1); File.Delete(z2); } catch { } }
        }

        const string MetamodLine = "Game\tcsgo/addons/metamod";

        /// <summary>Ajoute Metamod dans les SearchPaths de gameinfo.gi (après Game_LowViolence). Sans effet s'il y est déjà.</summary>
        public static string PatchGameInfoText(string text, out bool changed)
        {
            changed = false;
            if (Regex.IsMatch(text, @"^\s*Game\s+csgo/addons/metamod\s*$", RegexOptions.Multiline)) return text;
            var m = Regex.Match(text, @"^([ \t]*)Game_LowViolence[^\r\n]*\r?\n", RegexOptions.Multiline);
            if (!m.Success) return null;
            changed = true;
            string nl = m.Value.EndsWith("\r\n") ? "\r\n" : "\n";
            return text.Insert(m.Index + m.Length, m.Groups[1].Value + MetamodLine + nl);
        }

        static string PatchGameInfo(ServerEntry e, Action<string> log)
        {
            var p = Path.Combine(e.Dir, "game", "csgo", "gameinfo.gi");
            if (!File.Exists(p)) return "gameinfo.gi introuvable";
            bool changed;
            var t = PatchGameInfoText(File.ReadAllText(p), out changed);
            if (t == null) return "gameinfo.gi : ligne Game_LowViolence introuvable (format changé ?)";
            if (changed) { File.WriteAllText(p, t, new UTF8Encoding(false)); log("gameinfo.gi : Metamod ajouté."); }
            return null;
        }

        // ================================================================== après une mise à jour du serveur

        /// <summary>Appelé après chaque installation / mise à jour réussie par SteamCMD.</summary>
        public static void AfterUpdate(ServerEntry e, Action<string> log)
        {
            var d = Def(e.Game);
            if (d == null || d.Loader == null || d.Loader.AfterUpdate == null || !e.ModLoader || !e.ModsReapply) return;
            try
            {
                log("Mods : " + d.Loader.Name + " à remettre après la mise à jour…");
                var err = d.Loader.AfterUpdate(e, log);
                log(err == null ? "Mods : " + d.Loader.Name + " en place." : "Mods : " + d.Loader.Name + " pas remis (" + err + ").");
            }
            catch (Exception ex) { log("Mods : " + ex.Message); }
        }

        public static string InstallLoader(ServerEntry e, Action<string> log)
        {
            var d = Def(e.Game);
            if (d == null || d.Loader == null) return "pas de chargeur pour ce jeu";
            if (Servers.Alive(e).Count > 0) return "arrête d'abord le serveur";
            try
            {
                var err = d.Loader.Install(e, log);
                if (err == null) { e.ModLoader = true; Servers.Save(); }
                return err;
            }
            catch (Exception ex) { return ex.Message; }
        }
    }
}
