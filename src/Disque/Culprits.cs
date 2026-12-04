using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;

namespace MyDashboard.DisqueApp
{
    enum OpenKind { Folder, File, RecycleBin, SystemProtection, None }

    enum Safety { Yes, WindowsTool, Careful, No }

    class CulpritDef
    {
        public string Title;
        public string What;
        public string HowTo;
        public Safety Safe;
        public OpenKind Open = OpenKind.Folder;

        public CulpritDef(string title, Safety safe, string what, string howTo)
        {
            Title = title; Safe = safe; What = what; HowTo = howTo;
        }

        public static string SafetyText(Safety s)
        {
            switch (s)
            {
                case Safety.Yes: return "Oui";
                case Safety.WindowsTool: return "Oui, via l'outil Windows";
                case Safety.Careful: return "Avec précaution";
                default: return "Non, ne pas toucher";
            }
        }
    }

    class CulpritHit
    {
        public CulpritDef Def;
        public string Path;
        public long Size;
    }

    static class Culprits
    {
        const string TempHowTo = "Paramètres Windows → Système → Stockage → « Fichiers temporaires » → cocher ce qu'on veut → « Supprimer les fichiers ». Ou bouton « Nettoyage de disque » ci-dessous.";
        const string DiskCleanupSys = "Bouton « Nettoyage de disque » ci-dessous → « Nettoyer les fichiers système » → cocher la ligne correspondante → OK.";

        static readonly CulpritDef ShaderNvidia = new CulpritDef("Cache de shaders NVIDIA", Safety.Yes,
            "Petits fichiers que la carte graphique NVIDIA garde pour charger les jeux plus vite. Ils se recréent tout seuls.",
            "Fermer les jeux puis supprimer le contenu du dossier (les fichiers utilisés refuseront, c'est normal). Ou Nettoyage de disque → « Cache du nuanceur DirectX ».");
        static readonly CulpritDef ShaderAmd = new CulpritDef("Cache de shaders AMD", Safety.Yes,
            "Petits fichiers que la carte graphique AMD garde pour charger les jeux plus vite. Ils se recréent tout seuls.",
            "Logiciel AMD Adrenalin → Paramètres → Graphiques → Avancé → « Réinitialiser le cache des shaders ». Ou supprimer le contenu du dossier.");
        static readonly CulpritDef UpdateLeftovers = new CulpritDef("Restes d'une mise à jour de Windows", Safety.WindowsTool,
            "Fichiers laissés par l'installation d'une grosse mise à jour de Windows.", DiskCleanupSys + " (« Fichiers d'installation temporaires de Windows »)");
        static readonly CulpritDef Pagefile = new CulpritDef("Fichier d'échange (mémoire virtuelle)", Safety.No,
            "Indispensable à Windows : il sert de mémoire de secours quand la RAM est pleine.",
            "Ne pas y toucher. Windows gère sa taille tout seul.");
        static readonly CulpritDef Iphone = new CulpritDef("Sauvegardes iPhone / iPad (iTunes)", Safety.Careful,
            "Copies complètes de téléphones Apple faites par iTunes. Souvent plusieurs dizaines de Go, parfois de vieux téléphones.",
            "Ouvrir iTunes (ou « Appareils Apple ») → Préférences → Appareils → supprimer les vieilles sauvegardes. Garder celle du téléphone actuel !");

        static readonly Dictionary<string, CulpritDef> RootRules = new Dictionary<string, CulpritDef>
        {
            { "windows\\winsxs", new CulpritDef("Magasin de composants Windows (WinSxS)", Safety.No,
                "Composants et anciennes mises à jour de Windows. ATTENTION : la taille affichée est exagérée, beaucoup de fichiers y sont partagés avec C:\\Windows.",
                "NE RIEN SUPPRIMER À LA MAIN (Windows ne démarrerait plus). " + DiskCleanupSys + " (« Nettoyage de Windows Update »)") { Open = OpenKind.None } },
            { "windows.old", new CulpritDef("Ancienne installation de Windows (Windows.old)", Safety.WindowsTool,
                "Copie de l'ancien Windows gardée après une grosse mise à jour, au cas où on voudrait revenir en arrière. Souvent 10 à 30 Go.",
                DiskCleanupSys + " (« Installation(s) précédente(s) de Windows »). Ou Paramètres → Stockage → Fichiers temporaires.") },
            { "$windows.~bt", UpdateLeftovers },
            { "$windows.~ws", UpdateLeftovers },
            { "$getcurrent", UpdateLeftovers },
            { "$sysreset", UpdateLeftovers },
            { "windows\\temp", new CulpritDef("Fichiers temporaires de Windows", Safety.Yes,
                "Fichiers de travail laissés par Windows et les installations de programmes.", TempHowTo) },
            { "windows\\softwaredistribution\\download", new CulpritDef("Téléchargements de Windows Update", Safety.WindowsTool,
                "Mises à jour déjà téléchargées (et souvent déjà installées).", TempHowTo) },
            { "windows\\installer", new CulpritDef("Cache des installeurs (Windows Installer)", Safety.No,
                "Nécessaire pour désinstaller ou réparer les programmes installés.",
                "Ne pas supprimer à la main. Désinstaller les programmes inutiles (Paramètres → Applications) réduit ce dossier.") },
            { "$recycle.bin", new CulpritDef("Corbeille", Safety.Yes,
                "Fichiers supprimés mais pas encore effacés pour de bon : ils prennent toujours de la place !",
                "Clic droit sur la Corbeille (bureau) → « Vider la Corbeille ».") { Open = OpenKind.RecycleBin } },
            { "system volume information", new CulpritDef("Points de restauration (System Volume Information)", Safety.WindowsTool,
                "Sauvegardes automatiques de Windows pour revenir en arrière.",
                "Bouton « Protection du système » ci-dessous → choisir le disque → Configurer → baisser le curseur (ex. 5 %) ou « Supprimer ».") { Open = OpenKind.SystemProtection } },
            { "programdata\\nvidia corporation\\downloader", new CulpritDef("Anciens installeurs de pilotes NVIDIA", Safety.Yes,
                "Pilotes NVIDIA téléchargés, déjà installés.", "Supprimer le contenu du dossier.") },
            { "nvidia", new CulpritDef("Fichiers d'installation de pilote NVIDIA (C:\\NVIDIA)", Safety.Yes,
                "Fichiers décompressés lors de l'installation d'un pilote. Plus utiles ensuite.", "Supprimer le dossier.") },
            { "amd", new CulpritDef("Fichiers d'installation de pilote AMD (C:\\AMD)", Safety.Yes,
                "Fichiers décompressés lors de l'installation d'un pilote. Plus utiles ensuite.", "Supprimer le dossier.") },
            { "programdata\\package cache", new CulpritDef("Cache d'installeurs (Visual C++, Visual Studio…)", Safety.Careful,
                "Copies d'installeurs utilisées pour réparer ou désinstaller certains programmes.",
                "Mieux vaut ne pas y toucher. Désinstaller les programmes inutiles réduit ce dossier.") },
            { "windows\\livekernelreports", new CulpritDef("Rapports de plantage (LiveKernelReports)", Safety.Yes,
                "Rapports créés quand le pilote graphique ou Windows plante. Peuvent peser plusieurs Go.", "Supprimer le contenu du dossier (droits administrateur nécessaires).") },
            { "windows\\minidump", new CulpritDef("Mini-rapports de plantage", Safety.Yes,
                "Rapports d'écrans bleus.", TempHowTo) },
            { "programdata\\microsoft\\windows\\wer", new CulpritDef("Rapports d'erreurs Windows", Safety.Yes,
                "Rapports envoyés à Microsoft quand un programme plante.", TempHowTo) },
            { "windows\\logs", new CulpritDef("Journaux de Windows", Safety.Careful,
                "Historique technique de Windows. Normalement petit ; s'il est énorme, c'est souvent un bug des fichiers CBS.",
                "Nettoyage de disque → Nettoyer les fichiers système. Ne supprimer à la main que les vieux fichiers .log / .cab du sous-dossier CBS.") },
        };

        static readonly Dictionary<string, CulpritDef> UserRules = new Dictionary<string, CulpritDef>
        {
            { "appdata\\local\\temp", new CulpritDef("Fichiers temporaires de l'utilisateur", Safety.Yes,
                "Fichiers de travail laissés par les programmes. Souvent plusieurs Go oubliés.",
                "Touche Windows + R → taper %temp% → Entrée → Ctrl+A → Suppr (cliquer « Ignorer » pour les fichiers en cours d'utilisation).") },
            { "downloads", new CulpritDef("Dossier Téléchargements", Safety.Careful,
                "Tout ce qui a été téléchargé : vieux installeurs (.exe, .msi), .zip, vidéos… souvent oubliés.",
                "Ouvrir le dossier, Affichage → Détails, trier par Taille, et supprimer ce qui ne sert plus (puis vider la Corbeille).") },
            { "appdata\\local\\crashdumps", new CulpritDef("Rapports de plantage des programmes", Safety.Yes,
                "Copies mémoire de programmes qui ont planté.", "Supprimer le contenu du dossier.") },
            { "appdata\\local\\d3dscache", new CulpritDef("Cache de shaders DirectX", Safety.Yes,
                "Cache graphique des jeux, se recrée tout seul.", "Nettoyage de disque → « Cache du nuanceur DirectX ».") },
            { "appdata\\local\\nvidia\\dxcache", ShaderNvidia },
            { "appdata\\local\\nvidia\\glcache", ShaderNvidia },
            { "appdata\\locallow\\nvidia\\perdriverversion", ShaderNvidia },
            { "appdata\\local\\nvidia corporation\\nv_cache", ShaderNvidia },
            { "appdata\\local\\amd\\dxcache", ShaderAmd },
            { "appdata\\local\\amd\\dxccache", ShaderAmd },
            { "appdata\\local\\amd\\glcache", ShaderAmd },
            { "appdata\\local\\amd\\vkcache", ShaderAmd },
            { "appdata\\roaming\\apple computer\\mobilesync\\backup", Iphone },
            { "apple\\mobilesync\\backup", Iphone },
            { "appdata\\local\\microsoft\\windows\\inetcache", new CulpritDef("Cache Internet (anciennes applis)", Safety.Yes,
                "Fichiers Internet temporaires.", TempHowTo) },
            { "appdata\\local\\spotify\\data", new CulpritDef("Cache Spotify", Safety.Yes,
                "Musiques gardées en cache par Spotify.", "Spotify → Paramètres → Stockage → « Vider le cache ».") },
            { "appdata\\local\\steam\\htmlcache", new CulpritDef("Cache du navigateur intégré à Steam", Safety.Yes,
                "Pages web gardées en cache par Steam.", "Fermer Steam puis supprimer le contenu du dossier.") },
            { "appdata\\local\\docker", new CulpritDef("Données Docker", Safety.Careful,
                "Images et conteneurs Docker (outil de développeur).", "Utiliser Docker Desktop → Troubleshoot → « Clean / Purge data », ou désinstaller Docker s'il ne sert pas.") },
        };

        static readonly HashSet<string> CacheNames = new HashSet<string>
        {
            "cache", "code cache", "gpucache", "cachestorage", "cache2", "shadercache", "grshadercache",
            "dawncache", "dawngraphitecache", "dawnwebgpucache", "media cache", "startupcache"
        };

        static CulpritDef Browser(string name)
        {
            return new CulpritDef("Cache " + name, Safety.Yes,
                "Pages et images gardées par " + name + " pour aller plus vite. Se recrée tout seul.",
                "Dans " + name + " : Ctrl+Maj+Suppr → période « Toutes les données » → cocher SEULEMENT « Images et fichiers en cache » → Effacer.");
        }

        static CulpritDef App(string name)
        {
            return new CulpritDef("Cache " + name, Safety.Yes,
                "Fichiers temporaires gardés par " + name + ". Se recrée tout seul.",
                "Quitter complètement " + name + " (icône près de l'horloge → Quitter), puis supprimer le contenu des dossiers Cache, Code Cache et GPUCache.");
        }

        // Dossiers (relatifs au profil) dans lesquels les sous-dossiers de cache sont regroupés
        static readonly Dictionary<string, CulpritDef> CacheContexts = new Dictionary<string, CulpritDef>
        {
            { "appdata\\local\\google\\chrome\\user data", Browser("Google Chrome") },
            { "appdata\\local\\microsoft\\edge\\user data", Browser("Microsoft Edge") },
            { "appdata\\local\\bravesoftware\\brave-browser\\user data", Browser("Brave") },
            { "appdata\\local\\vivaldi\\user data", Browser("Vivaldi") },
            { "appdata\\local\\opera software", Browser("Opera") },
            { "appdata\\roaming\\opera software", Browser("Opera") },
            { "appdata\\local\\mozilla\\firefox\\profiles", Browser("Firefox") },
            { "appdata\\roaming\\discord", App("Discord") },
            { "appdata\\roaming\\microsoft\\teams", App("Teams") },
            { "appdata\\roaming\\slack", App("Slack") },
            { "appdata\\roaming\\spotify", App("Spotify") },
            { "appdata\\roaming\\epic games launcher", App("Epic Games") },
            { "appdata\\local\\epicgameslauncher\\saved", App("Epic Games") },
        };

        static readonly CulpritDef SteamShader = new CulpritDef("Cache de shaders Steam", Safety.Yes,
            "Cache graphique des jeux Steam. Se recrée tout seul (le premier lancement d'un jeu peut être un peu plus lent).",
            "Fermer Steam puis supprimer le contenu du dossier. Pour qu'il ne revienne pas : Steam → Paramètres → Téléchargements → désactiver « Pré-mise en cache des shaders ».");
        static readonly CulpritDef SteamDownloading = new CulpritDef("Téléchargements Steam en cours / abandonnés", Safety.Careful,
            "Jeux ou mises à jour en cours de téléchargement.", "Dans Steam, onglet Téléchargements : annuler les téléchargements qui ne servent plus.");
        static readonly CulpritDef SteamTemp = new CulpritDef("Fichiers temporaires Steam", Safety.Yes,
            "Fichiers de travail de Steam.", "Fermer Steam puis supprimer le contenu du dossier.");
        static readonly CulpritDef SteamGames = new CulpritDef("Jeux Steam installés", Safety.Careful,
            "Tous les jeux Steam installés. Un seul jeu récent peut peser 100 à 200 Go. Voir l'onglet « Dossiers » pour le détail jeu par jeu.",
            "Dans Steam : Bibliothèque → clic droit sur un jeu auquel on ne joue plus → Gérer → Désinstaller. (Les sauvegardes sont en général gardées dans le cloud Steam.) Ne pas supprimer les dossiers à la main.");
        static readonly CulpritDef SteamWorkshop = new CulpritDef("Contenu Workshop Steam (mods)", Safety.Careful,
            "Mods téléchargés depuis le Workshop, parfois pour des jeux désinstallés.",
            "Dans Steam : se désabonner des mods inutiles (page Workshop du jeu → Abonnements).");

        public static readonly CulpritDef Hiberfil = new CulpritDef("Fichier de veille prolongée (hiberfil.sys)", Safety.WindowsTool,
            "Copie de la mémoire vive utilisée par la veille prolongée et le « démarrage rapide ». Fait souvent 40 à 75 % de la RAM.",
            "Démarrer → taper « cmd » → clic droit « Exécuter en tant qu'administrateur » → taper :  powercfg /h off  → Entrée. Le fichier disparaît aussitôt (le PC démarrera juste un peu moins vite).") { Open = OpenKind.None };
        public static readonly CulpritDef VirtualDisk = new CulpritDef("Disque virtuel (WSL, Docker, machine virtuelle…)", Safety.Careful,
            "Un fichier qui contient tout un ordinateur virtuel (Linux WSL, Docker, VirtualBox…). Il grossit tout seul et ne rétrécit jamais.",
            "Ne pas supprimer sans savoir à quoi il sert ! Si le programme concerné n'est plus utilisé, le désinstaller (Paramètres → Applications).") { Open = OpenKind.File };
        public static readonly CulpritDef Dump = new CulpritDef("Vidage mémoire après plantage (.dmp)", Safety.Yes,
            "Copie de la mémoire faite lors d'un plantage ou d'un écran bleu. Inutile pour un particulier.",
            "Supprimer le fichier. Ou Nettoyage de disque → Nettoyer les fichiers système → « Fichiers de vidage mémoire ».") { Open = OpenKind.File };
        public static readonly CulpritDef Shadow = new CulpritDef("Points de restauration / clichés instantanés", Safety.WindowsTool,
            "Sauvegardes automatiques de Windows cachées dans « System Volume Information ». Totalement invisibles dans l'Explorateur, elles peuvent prendre des dizaines de Go.",
            "Bouton « Protection du système » ci-dessous → choisir le disque → Configurer → baisser le curseur « Utilisation maximale » (ex. 5 %) et/ou « Supprimer ». Ou Nettoyage de disque → Nettoyer les fichiers système → Autres options → Restauration du système.") { Open = OpenKind.SystemProtection };
        public static readonly CulpritDef Invisible = new CulpritDef("Espace invisible pour l'analyse", Safety.No,
            "Espace utilisé sur le disque mais que l'analyse n'a pas pu lire : dossiers protégés (autres comptes, dossiers système), points de restauration, fichiers système spéciaux.",
            "Si l'outil n'est pas en mode administrateur, cliquer « Relancer en administrateur » et refaire l'analyse : une grande partie deviendra visible. Le reste est souvent dû aux points de restauration (voir bouton « Protection du système »).") { Open = OpenKind.None };

        /// <param name="relPrefix">chemin du dossier analysé depuis la racine du disque ("" pour un disque entier),
        /// pour que les règles « à la racine » (C:\AMD, Windows\Installer…) ne s'appliquent qu'au bon endroit</param>
        public static List<CulpritHit> Find(Scanner sc, string relPrefix)
        {
            var hits = new Dictionary<string, CulpritHit>(StringComparer.OrdinalIgnoreCase);
            Walk(sc.Root, (relPrefix ?? "").Trim('\\').ToLowerInvariant(), null, null, hits);

            foreach (var f in (relPrefix ?? "").Length == 0 ? sc.RootFiles : new List<FileEntry>())
            {
                string n = f.Name.ToLowerInvariant();
                CulpritDef def = null;
                if (n == "hiberfil.sys") def = Hiberfil;
                else if (n == "pagefile.sys" || n == "swapfile.sys") def = Pagefile;
                if (def != null) Add(hits, def, f.FullPath, f.Size);
            }
            foreach (var f in sc.SpecialFiles)
                Add(hits, f.Name.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase) ? Dump : VirtualDisk, f.FullPath, f.Size);

            return hits.Values.Where(h => h.Size >= 1024 * 1024).OrderByDescending(h => h.Size).ToList();
        }

        static void Add(Dictionary<string, CulpritHit> hits, CulpritDef def, string path, long size)
        {
            CulpritHit h;
            if (!hits.TryGetValue(path, out h)) { h = new CulpritHit { Def = def, Path = path }; hits[path] = h; }
            h.Size += size;
        }

        static void Walk(DirNode n, string rel, CulpritDef ctx, string ctxPath, Dictionary<string, CulpritHit> hits)
        {
            string parentLower = n.Parent == null ? "" : n.Name.ToLowerInvariant();
            foreach (var c in n.Children)
            {
                if (c.Size == 0 && c.Children.Count == 0 && !c.Denied) continue;
                string lower = c.Name.ToLowerInvariant();
                string crel = rel.Length == 0 ? lower : rel + "\\" + lower;
                CulpritDef def;

                if (ctx != null && CacheNames.Contains(lower)) { Add(hits, ctx, ctxPath, c.Size); continue; }
                if (RootRules.TryGetValue(crel, out def)) { Add(hits, def, c.FullPath, c.Size); continue; }

                string urest = UserRest(crel);
                if (urest != null)
                {
                    if (UserRules.TryGetValue(urest, out def)) { Add(hits, def, c.FullPath, c.Size); continue; }
                    if (CacheContexts.TryGetValue(urest, out def)) { Walk(c, crel, def, c.FullPath, hits); continue; }
                }

                if (parentLower == "steamapps")
                {
                    def = null;
                    if (lower == "shadercache") def = SteamShader;
                    else if (lower == "downloading") def = SteamDownloading;
                    else if (lower == "temp") def = SteamTemp;
                    else if (lower == "workshop") def = SteamWorkshop;
                    else if (lower == "common") def = SteamGames;
                    if (def != null) { Add(hits, def, c.FullPath, c.Size); continue; }
                }

                Walk(c, crel, ctx, ctxPath, hits);
            }
        }

        // "users\bob\appdata\local\temp" -> "appdata\local\temp"
        static string UserRest(string rel)
        {
            if (!rel.StartsWith("users\\")) return null;
            int i = rel.IndexOf('\\', 6);
            return i < 0 ? null : rel.Substring(i + 1);
        }

        // Taille occupée par les clichés instantanés sur ce disque (null si inconnue : il faut être administrateur)
        public static long? GetShadowStorage(string driveRoot)
        {
            try
            {
                string letter = driveRoot.Substring(0, 2);
                string guid = null;
                using (var s = new ManagementObjectSearcher("SELECT DeviceID FROM Win32_Volume WHERE DriveLetter='" + letter + "'"))
                    foreach (ManagementObject o in s.Get())
                    {
                        string id = Convert.ToString(o["DeviceID"]);
                        int a = id.IndexOf('{'), b = id.IndexOf('}');
                        if (a >= 0 && b > a) guid = id.Substring(a, b - a + 1).ToLowerInvariant();
                    }
                if (guid == null) return null;
                long total = 0;
                using (var s = new ManagementObjectSearcher("SELECT DiffVolume, UsedSpace FROM Win32_ShadowStorage"))
                    foreach (ManagementObject o in s.Get())
                        if (Convert.ToString(o["DiffVolume"]).ToLowerInvariant().Contains(guid))
                            total += Convert.ToInt64(o["UsedSpace"]);
                return total;
            }
            catch
            {
                return null;
            }
        }
    }
}
