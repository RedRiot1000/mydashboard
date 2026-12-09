namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        /// <summary>Minecraft Java (Paper) : server.properties (vérifié sur minecraft.wiki, version 26.x).
        /// Retirés du fichier par Mojang, donc absents ici : allow-nether, enable-command-block, spawn-monsters (règles de jeu depuis 25w35a),
        /// spawn-animals, spawn-npcs (supprimés en 1.21.2).</summary>
        static void Game_minecraft(SetBuilder b)
        {
            b.DeclareFile("props", "props", "server.properties");

            b.Cat("Essentiel");
            b.Old("difficulty");
            b.Old("gamemode");
            b.Old("pvp");
            b.Old("level-seed");
            b.Old("view-distance");
            b.Old("online-mode");
            b.Old("mcversion");
            b.In("props");
            b.Bool("hardcore", "Mode hardcore (une seule vie)", false, "Difficulté forcée sur Difficile, et un joueur mort devient spectateur. Choisi à la création du monde.").NewWorld();
            b.Int("simulation-distance", "Distance de simulation (tronçons)", 10, 3, 32, "Jusqu'où autour des joueurs les plantes poussent, les animaux bougent et les machines tournent. Plus bas = serveur plus léger.");
            b.Int("spawn-protection", "Protection autour du point d'apparition (blocs)", 16, 0, 1000, "Seuls les opérateurs peuvent construire ou casser dans ce rayon. 0 = pas de protection. Inactif tant qu'il n'y a aucun opérateur.");
            b.Bool("allow-flight", "Autoriser le vol en survie (mods de vol)", false, "Éteint, un joueur qui vole trop longtemps en survie est expulsé (anti-triche).");
            b.Bool("force-gamemode", "Remettre le mode de jeu par défaut à chaque connexion", false, "Allumé, chaque joueur revient au mode de jeu du serveur en se connectant.");
            b.Int("player-idle-timeout", "Expulser les joueurs inactifs après (minutes)", 0, 0, 1440, "0 = jamais.");
            b.Int("pause-when-empty-seconds", "Mettre le monde en pause quand le serveur est vide après (secondes)", 60, -1, 86400, "-1 = ne jamais mettre en pause (les fermes continuent de tourner sans joueur).");

            b.Cat("Création du monde");
            b.Choice("level-type", "Type de monde", "minecraft:normal", "Ne compte que pour un monde neuf.",
                "minecraft:normal|Normal", "minecraft:flat|Plat", "minecraft:large_biomes|Grands biomes", "minecraft:amplified|Amplifié (montagnes géantes)", "minecraft:single_biome_surface|Un seul biome").NewWorld();
            b.Bool("generate-structures", "Générer les structures (villages, temples, forteresses…)", true).NewWorld();
            b.Int("max-world-size", "Taille max du monde (blocs depuis le centre)", 29999984, 1, 29999984, "Place la bordure du monde. Ex. 5000 = monde de 10 000 × 10 000 blocs.");
            b.Text("initial-enabled-packs", "Packs de données activés à la création", "vanilla", "Liste séparée par des virgules. Ex. vanilla,minecraft:trade_rebalance pour les fonctions expérimentales.").NewWorld();
            b.Text("initial-disabled-packs", "Packs de données désactivés à la création", "", "Liste séparée par des virgules.").NewWorld();

            b.Cat("Accès et sécurité");
            b.Bool("enforce-whitelist", "Expulser tout de suite ceux qui ne sont pas sur la liste blanche", false, "Quand la liste blanche est rechargée, les joueurs connectés qui n'y sont pas sont expulsés.");
            b.Bool("enforce-secure-profile", "Exiger un profil de chat signé par Mojang", true, "Éteins-le si des potes avec certains lanceurs ou mods n'arrivent pas à se connecter.");
            b.Bool("prevent-proxy-connections", "Bloquer les connexions par proxy / VPN", false, "Expulse un joueur dont la connexion ne vient pas du même fournisseur que celle vue par Mojang.");
            b.Bool("log-ips", "Noter les adresses IP des joueurs dans le journal", true);
            b.Int("rate-limit", "Paquets max par seconde avant expulsion", 0, 0, 100000, "Anti-spam réseau. 0 = pas de limite.");
            b.Int("chat-spam-threshold-seconds", "Anti-spam du chat (secondes)", 10, 0, 3600, "Expulse un joueur qui envoie trop de messages. 0 = désactivé.");
            b.Int("command-spam-threshold-seconds", "Anti-spam des commandes (secondes)", 10, 0, 3600, "Expulse un joueur qui envoie trop de commandes. 0 = désactivé.");
            b.Bool("accepts-transfers", "Accepter les joueurs transférés depuis un autre serveur", false, "Pour la commande /transfer entre serveurs.");

            b.Cat("Liste des serveurs");
            b.Bool("enable-status", "Apparaître « en ligne » dans la liste des serveurs", true, "Éteint, le serveur paraît hors ligne dans la liste, mais on peut quand même s'y connecter.");
            b.Bool("hide-online-players", "Cacher la liste des joueurs connectés", false, "Les pseudos n'apparaissent plus au survol dans la liste des serveurs.");
            b.Bool("enable-legacy-status", "Visible depuis les très vieilles versions (avant 1.7)", true);
            b.Text("bug-report-link", "Lien pour signaler un bug", "", "Adresse web proposée aux joueurs dans le menu « Signaler un bug ». Vide = aucun lien.");
            b.Bool("enable-code-of-conduct", "Afficher un code de conduite à la connexion", false, "Lit les fichiers du dossier « codeofconduct » (un par langue, ex. fr_fr.txt).");

            b.Cat("Opérateurs (admins)");
            b.Choice("op-permission-level", "Pouvoirs des opérateurs", "4", null,
                "0|Aucun pouvoir", "1|Ignorer la protection du point d'apparition", "2|Commandes de triche et blocs de commande", "3|Modération (expulser, bannir, op)", "4|Toutes les commandes (arrêt, sauvegarde…)");
            b.Choice("function-permission-level", "Pouvoirs des fonctions (packs de données)", "2", null,
                "1|Ignorer la protection du point d'apparition", "2|Commandes de triche et blocs de commande", "3|Modération (expulser, bannir, op)", "4|Toutes les commandes");
            b.Bool("broadcast-console-to-ops", "Montrer aux opérateurs les commandes tapées dans la console", true);
            b.Bool("broadcast-rcon-to-ops", "Montrer aux opérateurs les commandes envoyées à distance (RCON)", true);

            b.Cat("Pack de ressources");
            b.Text("resource-pack", "Lien de téléchargement du pack de ressources", "", "Lien direct vers un .zip (250 Mo max). Vide = aucun pack.");
            b.Text("resource-pack-sha1", "Empreinte SHA-1 du pack", "", "En minuscules. Facultative, mais permet aux joueurs de garder le pack en cache.");
            b.Text("resource-pack-id", "Identifiant (UUID) du pack", "", "Facultatif.");
            b.Bool("require-resource-pack", "Pack de ressources obligatoire", false, "Les joueurs qui le refusent sont déconnectés.");
            b.Text("resource-pack-prompt", "Message affiché avec la demande du pack", "", null);

            b.Cat("Performances");
            b.Int("entity-broadcast-range-percentage", "Distance d'affichage des créatures et objets (%)", 100, 10, 1000, "Plus bas = moins de réseau, mais les mobs apparaissent plus près.");
            b.Int("network-compression-threshold", "Compresser les paquets à partir de (octets)", 256, -1, 65535, "-1 = jamais compresser (réseau local), 0 = tout compresser.");
            b.Bool("sync-chunk-writes", "Écriture sûre du monde sur le disque", true, "Évite de perdre des morceaux de monde en cas de plantage, au prix d'un peu de vitesse.");
            b.Choice("region-file-compression", "Compression des fichiers du monde", "deflate", null,
                "deflate|Normale (deflate)", "lz4|Rapide, fichiers plus gros (lz4)", "none|Aucune");
            b.Int("max-chained-neighbor-updates", "Mises à jour de blocs en chaîne au maximum", 1000000, -1, 100000000, "Protège des machines de redstone géantes qui font ramer. Négatif = pas de limite.");
            b.Choice("max-tick-time", "Arrêter le serveur s'il reste bloqué pendant", "60000", "Coupe un serveur figé. « Jamais » évite les arrêts pendant la génération de très grands mondes.",
                "30000|30 secondes", "60000|1 minute", "120000|2 minutes", "300000|5 minutes", "-1|Jamais");
        }
    }
}
