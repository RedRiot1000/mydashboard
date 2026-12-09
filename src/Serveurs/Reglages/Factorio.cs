namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        /// <summary>Factorio 2.x (serveur --start-server). Noms et défauts repris des fichiers d'exemple du jeu 2.1
        /// (data\server-settings.example.json, map-gen-settings.example.json, map-settings.example.json) et des prototypes
        /// (data\base\prototypes\autoplace-controls.lua, map-gen-presets.lua, core\prototypes\noise-programs.lua).
        /// map-gen-settings.json et map-settings.json ne servent qu'à la création d'une nouvelle partie (--create).</summary>
        static void Game_factorio(SetBuilder b)
        {
            b.DeclareFile("srv", "json", "server-settings.json");
            b.DeclareFile("mapgen", "json", "map-gen-settings.json");
            b.DeclareFile("mapset", "json", "map-settings.json");

            const string neuve = "Ne compte que pour une nouvelle partie : la carte déjà créée ne change pas. Pour en profiter, crée un nouveau monde.";

            // ---------------------------------------------------------------- serveur (server-settings.json)
            b.Cat("Essentiel");
            b.Old("description");
            b.Old("autosave");
            b.Old("autopause");
            b.Old("syncmods");
            b.Old("gamedir");
            b.In("srv");
            b.Choice("allow_commands", "Commandes de console (/c) autorisées", "admins-only", "Les commandes Lua désactivent les succès de la partie.",
                "admins-only|Admins seulement", "true|Tout le monde", "false|Personne");
            b.Bool("only_admins_can_pause_the_game", "Seuls les admins peuvent mettre en pause", true);
            b.Int("afk_autokick_interval", "Expulser les joueurs inactifs après (minutes)", 0, 0, 1440, "0 = jamais.");
            b.Int("autosave_slots", "Nombre de sauvegardes auto gardées", 5, 1, 100, "Le serveur tourne sur ce nombre de fichiers de sauvegarde automatique.");
            b.Bool("require_user_verification", "Comptes Factorio officiels seulement", true, "Éteint, n'importe qui peut prendre le pseudo de quelqu'un d'autre : à éviter.");
            b.Bool("ignore_player_limit_for_returning_players", "Les joueurs déjà venus peuvent entrer même si c'est plein", false);
            b.In("srv", "visibility");
            b.Bool("public", "Partie visible dans la liste publique de Factorio", false, "Demande ton compte factorio.com (nom et jeton) dans les réglages du serveur.");
            b.Bool("lan", "Partie visible sur le réseau local", true);

            b.Cat("Réseau et sauvegardes");
            b.In("srv");
            b.Bool("auto_pause_when_players_connect", "Mettre en pause pendant qu'un joueur se connecte", false, "Évite qu'un joueur lent à charger la carte n'arrive jamais à rattraper la partie.");
            b.Bool("autosave_only_on_server", "Sauvegardes auto seulement sur le serveur", true, "Éteint, chaque joueur connecté garde aussi une sauvegarde de la partie.");
            b.Int("max_upload_in_kilobytes_per_second", "Débit d'envoi max du serveur (Ko/s)", 0, 0, 1000000, "0 = pas de limite.");
            b.Int("max_upload_slots", "Joueurs qui téléchargent la carte en même temps (max)", 5, 0, 64, "0 = pas de limite.");
            b.Int("minimum_latency_in_ticks", "Latence minimale imposée (ticks)", 0, 0, 120, "1 tick = 16 ms. 0 = aucune. Peut lisser le jeu pour les joueurs à la connexion instable.");
            b.Int("max_heartbeats_per_second", "Paquets réseau envoyés par seconde (max)", 60, 6, 240);
            b.Int("minimum_segment_size", "Taille minimale des morceaux de messages réseau", 25, 1, 10000, "Réglage fin de la bande passante : à laisser tel quel si tout va bien.");
            b.Int("minimum_segment_size_peer_count", "Joueurs à partir desquels la taille minimale s'applique", 20, 1, 1000);
            b.Int("maximum_segment_size", "Taille maximale des morceaux de messages réseau", 100, 1, 10000, "Plus haut = plus de débit demandé au serveur et aux joueurs.");
            b.Int("maximum_segment_size_peer_count", "Joueurs jusqu'auxquels la taille maximale s'applique", 10, 1, 1000);

            // ---------------------------------------------------------------- nouvelle carte : terrain (map-gen-settings.json)
            b.Cat("Nouvelle carte : terrain");
            b.In("mapgen");
            b.Int("seed", "Graine de la carte", 0, 0, int.MaxValue, "Laisse 0 pour une carte au hasard. " + neuve).NewWorld();
            b.Int("width", "Largeur de la carte (cases)", 0, 0, 2000000, "0 = infinie.").NewWorld();
            b.Int("height", "Hauteur de la carte (cases)", 0, 0, 2000000, "0 = infinie.").NewWorld();
            b.Num("starting_area", "Taille de la zone de départ sans ennemis (×)", 1, 0.1, 6, "1 = normale (100 %).").NewWorld();
            b.In("mapgen", "property_expression_names");
            b.Choice("elevation", "Type de carte", "elevation_nauvis", null,
                "elevation_nauvis|Normale", "elevation_island|Une grande île entourée d'océan", "elevation_lakes|Grands lacs").NewWorld();
            b.In("mapgen", "autoplace_controls.water");
            b.Num("frequency", "Eau : fréquence (×)", 1, 0.1, 10, "1 = normal (100 %).").NewWorld();
            b.Num("size", "Eau : taille des lacs (×)", 1, 0, 10, "0 = pas d'eau (hors lac de départ).").NewWorld();
            b.In("mapgen", "autoplace_controls.trees");
            b.Num("frequency", "Arbres : fréquence (×)", 1, 0.1, 10).NewWorld();
            b.Num("size", "Arbres : densité des forêts (×)", 1, 0, 10, "0 = pas d'arbres.").NewWorld();
            b.In("mapgen", "autoplace_controls.rocks");
            b.Num("frequency", "Rochers : fréquence (×)", 1, 0.1, 10).NewWorld();
            b.Num("size", "Rochers : taille (×)", 1, 0, 10, "0 = pas de rochers.").NewWorld();
            b.In("mapgen", "autoplace_controls.nauvis_cliff");
            b.Num("frequency", "Falaises : fréquence (×)", 1, 0.1, 10).NewWorld();
            b.Num("size", "Falaises : continuité (×)", 1, 0, 10, "0 = pas de falaises.").NewWorld();

            // ---------------------------------------------------------------- nouvelle carte : ressources
            b.Cat("Nouvelle carte : ressources");
            FactorioRessource(b, "iron-ore", "Fer", true);
            FactorioRessource(b, "copper-ore", "Cuivre", false);
            FactorioRessource(b, "coal", "Charbon", false);
            FactorioRessource(b, "stone", "Pierre", false);
            FactorioRessource(b, "uranium-ore", "Uranium", false);
            FactorioRessource(b, "crude-oil", "Pétrole", false);

            // ---------------------------------------------------------------- nouvelle carte : ennemis
            b.Cat("Nouvelle carte : ennemis");
            b.In("mapgen");
            b.Bool("peaceful_mode", "Mode paisible (les ennemis n'attaquent que si on les attaque)", false, neuve + " Désactive certains succès.").NewWorld();
            b.Bool("no_enemies_mode", "Aucun ennemi", false, "Aucune base ennemie sur la carte. Désactive certains succès.").NewWorld();
            b.In("mapgen", "autoplace_controls.enemy-base");
            b.Num("frequency", "Bases ennemies : fréquence (×)", 1, 0.1, 10, "1 = normal (100 %). « Monde de la mort » = 2.").NewWorld();
            b.Num("size", "Bases ennemies : taille (×)", 1, 0, 10, "0 = aucune base.").NewWorld();
            b.In("mapset", "enemy_evolution");
            b.Bool("enabled", "Les ennemis évoluent (deviennent plus forts)", true).NewWorld();
            b.Choice("time_factor", "Évolution avec le temps", "0.000004", null,
                "0|Aucune", "0.000002|Lente (×0,5)", "0.000004|Normale", "0.00001|Rapide (×2,5)", "0.00002|Très rapide (monde de la mort, ×5)", "0.00004|Extrême (×10)").NewWorld();
            b.Choice("destroy_factor", "Évolution quand on détruit leurs nids", "0.002", null,
                "0|Aucune", "0.001|Lente (×0,5)", "0.002|Normale", "0.004|Rapide (×2)", "0.01|Très rapide (×5)").NewWorld();
            b.Choice("pollution_factor", "Évolution avec la pollution", "0.0000009", null,
                "0|Aucune", "0.00000045|Lente (×0,5)", "0.0000009|Normale", "0.0000012|Rapide (monde de la mort)", "0.0000018|Très rapide (×2)", "0.0000045|Extrême (×5)").NewWorld();
            b.In("mapset", "enemy_expansion");
            b.Bool("enabled", "Les ennemis construisent de nouvelles bases", true).NewWorld();
            b.Choice("min_expansion_cooldown", "Délai minimum entre deux nouvelles bases", "36000", null,
                "3600|1 minute", "7200|2 minutes", "18000|5 minutes", "36000|10 minutes", "72000|20 minutes", "108000|30 minutes", "216000|1 heure", "432000|2 heures").NewWorld();
            b.Choice("max_expansion_cooldown", "Délai maximum entre deux nouvelles bases", "216000", null,
                "18000|5 minutes", "36000|10 minutes", "72000|20 minutes", "108000|30 minutes", "216000|1 heure", "432000|2 heures", "864000|4 heures", "1728000|8 heures").NewWorld();
            b.Int("max_expansion_distance", "Distance max des nouvelles bases (tronçons)", 5, 2, 20, "1 tronçon = 32 cases.").NewWorld();
            b.Int("min_expansion_distance", "Distance min des nouvelles bases (tronçons)", 3, 1, 20).NewWorld();
            b.Int("settler_group_min_size", "Taille min des groupes de colons", 5, 1, 100).NewWorld();
            b.Int("settler_group_max_size", "Taille max des groupes de colons", 10, 1, 200).NewWorld();
            b.Choice("build_base_unit_dispatch_cooldown", "Délai entre deux envois de colons", "1800", null,
                "600|10 secondes (monde de la mort)", "1800|30 secondes", "3600|1 minute", "7200|2 minutes").NewWorld();
            b.In("mapset", "unit_group");
            b.Int("max_unit_group_size", "Taille max d'un groupe d'attaque", 200, 1, 1000).NewWorld();
            b.Int("max_gathering_unit_groups", "Groupes d'attaque qui se rassemblent en même temps (max)", 30, 1, 500).NewWorld();
            b.Choice("min_group_gathering_time", "Temps de rassemblement min avant une attaque", "3600", null,
                "600|10 secondes", "1800|30 secondes", "3600|1 minute", "7200|2 minutes", "18000|5 minutes").NewWorld();
            b.Choice("max_group_gathering_time", "Temps de rassemblement max avant une attaque", "36000", null,
                "3600|1 minute", "7200|2 minutes", "18000|5 minutes", "36000|10 minutes", "72000|20 minutes").NewWorld();

            // ---------------------------------------------------------------- nouvelle carte : pollution (map-settings.json)
            b.Cat("Nouvelle carte : pollution");
            b.In("mapset", "pollution");
            b.Bool("enabled", "Pollution activée", true, neuve + " Sans pollution, les ennemis attaquent beaucoup moins.").NewWorld();
            b.Num("diffusion_ratio", "Vitesse de diffusion de la pollution", 0.02, 0, 0.25, "Part qui passe aux tronçons voisins chaque seconde. 0,02 = normal.").NewWorld();
            b.Num("min_to_diffuse", "Pollution minimum avant de se répandre", 15, 0, 10000).NewWorld();
            b.Num("ageing", "Absorption de la pollution par le sol (×)", 1, 0.01, 100, "Plus haut = la pollution disparaît plus vite. « Monde de la mort » = 0,5.").NewWorld();
            b.Num("enemy_attack_pollution_consumption_modifier", "Pollution absorbée par les attaques ennemies (×)", 1, 0.01, 100, "Plus bas = plus d'attaques pour la même pollution.").NewWorld();
            b.Num("min_pollution_to_damage_trees", "Pollution à partir de laquelle les arbres s'abîment", 60, 0, 10000).NewWorld();
            b.Num("pollution_with_max_forest_damage", "Pollution qui abîme les arbres au maximum", 150, 0, 10000).NewWorld();
            b.Num("pollution_per_tree_damage", "Pollution absorbée par un arbre qui s'abîme", 50, 0, 10000).NewWorld();
            b.Num("pollution_restored_per_tree_damage", "Pollution rendue par un arbre abîmé", 10, 0, 10000).NewWorld();

            // ---------------------------------------------------------------- nouvelle carte : recherche et divers
            b.Cat("Nouvelle carte : recherche et divers");
            b.In("mapset", "difficulty_settings");
            b.Num("technology_price_multiplier", "Coût des recherches (×)", 1, 0.001, 1000, neuve + " « Marathon » = 4.").NewWorld();
            b.Num("spoil_time_modifier", "Durée avant pourrissement (×)", 1, 0.01, 100, "Space Age : plus haut = les produits pourrissent moins vite.").NewWorld();
            b.In("mapset", "asteroids");
            b.Num("spawning_rate", "Quantité d'astéroïdes (×)", 1, 0.1, 10, "Space Age : astéroïdes autour des plateformes spatiales.").NewWorld();
        }

        /// <summary>Fréquence, taille et richesse d'une ressource de Nauvis (map-gen-settings.json).</summary>
        static void FactorioRessource(SetBuilder b, string id, string nom, bool premier)
        {
            b.In("mapgen", "autoplace_controls." + id);
            b.Num("frequency", nom + " : fréquence des gisements (×)", 1, 0.1, 10, premier ? "1 = normal (100 %). Ne compte que pour une nouvelle partie : la carte déjà créée ne change pas." : null).NewWorld();
            b.Num("size", nom + " : taille des gisements (×)", 1, 0, 10, "0 = aucun gisement.").NewWorld();
            b.Num("richness", nom + " : richesse des gisements (×)", 1, 0.1, 10, "Plus haut = plus de minerai par case.").NewWorld();
        }
    }
}
