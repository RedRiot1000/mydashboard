namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // Don't Starve Together (serveur dédié 343050) : cluster.ini + worldgenoverride.lua de chaque shard (Master = surface, Caves = grottes).
        // Noms, valeurs et valeurs par défaut des deux mondes vérifiés sur le code Lua du jeu (map/customize.lua, map/locations.lua,
        // map/levels/*.lua, worldsettings_overrides.lua, shardindex.lua), build 765779, miroir public github.com/zhuyifei1999/dst-scripts.
        // cluster.ini vérifié sur le « Dedicated Server Settings Guide » de Klei (repris par le guide Steam 2591712977 et dontstarve.wiki.gg/wiki/Dedicated_Server).
        // Les réglages « maître » (saisons, durée du jour, événements, règles des survivants) ne s'écrivent que côté surface : le Master les impose aux grottes.
        // Laissés de côté : les saisons de départ au hasard (valeurs « autumn|spring », « winter|summer », « autumn|winter|spring|summer » :
        // le « | » ne passe pas dans un b.Choice), task_set et start_location des grottes (une seule valeur possible), les réglages internes (layout_mode, wormhole_prefab, has_ocean…),
        // les listes (adminlist.txt, whitelist.txt, blocklist.txt) et les mods (modoverrides.lua).
        static void Game_dst(SetBuilder b)
        {
            b.DeclareFile("cluster", "ini", "donnees\\DoNotStarveTogether\\Cluster_1\\cluster.ini").Bools("true", "false");
            b.DeclareFile("foret", "dstworld", "donnees\\DoNotStarveTogether\\Cluster_1\\Master\\worldgenoverride.lua");
            b.DeclareFile("grottes", "dstworld", "donnees\\DoNotStarveTogether\\Cluster_1\\Caves\\worldgenoverride.lua");

            // Quantités à la création du monde (worldgen_frequency_descriptions).
            string[] gen = { "never|Aucun", "rare|Très peu", "uncommon|Peu", "default|Normal", "often|Plus", "mostly|Beaucoup", "always|Énormément", "insane|Démesuré" };
            string[] genMer = { "ocean_never|Aucun", "ocean_rare|Très peu", "ocean_uncommon|Peu", "ocean_default|Normal", "ocean_often|Plus", "ocean_mostly|Beaucoup", "ocean_always|Énormément", "ocean_insane|Démesuré" };
            // Fréquences en cours de partie (frequency_descriptions).
            string[] freq = { "never|Jamais", "rare|Rare", "default|Normal", "often|Souvent", "always|Tout le temps" };
            string[] vitesse = { "never|Jamais", "veryslow|Très lente", "slow|Lente", "default|Normale", "fast|Rapide", "veryfast|Très rapide" };
            string[] ouiNon = { "never|Non", "default|Oui" };
            string[] actif = { "none|Désactivé", "always|Activé" };
            string[] fete = { "default|Selon la date", "enabled|Toujours active" };
            string[] saison = { "noseason|Pas de saison", "veryshortseason|Très courte", "shortseason|Courte", "default|Normale", "longseason|Longue", "verylongseason|Très longue", "random|Au hasard" };
            string[] mortel = { "nonlethal|Ne tue pas", "default|Mortel" };
            string[] failles = { "never|Jamais", "default|Automatique", "always|Toujours" };

            // ------------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.In("cluster", "GAMEPLAY");
            b.Choice("game_mode", "Mode de jeu", "survival", "Sans fin : on ressuscite au portail. Nature sauvage : apparition au hasard, pas de fantôme.",
                "survival|Survie", "endless|Sans fin", "wilderness|Nature sauvage");
            b.Bool("pvp", "Les joueurs peuvent se blesser entre eux", false);
            b.Bool("pause_when_empty", "Le monde se met en pause quand il n'y a personne", false, "Éteint : les jours passent même serveur vide.");
            b.Bool("vote_enabled", "Les joueurs peuvent lancer des votes", true, "Expulsion, retour en arrière, nouveau monde.");
            b.In("cluster", "NETWORK");
            b.Text("cluster_description", "Description affichée dans la liste des serveurs", "");
            b.In("foret");
            b.Choice("world_size", "Taille du monde", "default", null, "small|Petit", "medium|Moyen", "default|Grand (normal)", "huge|Immense").NewWorld();
            b.Choice("season_start", "Saison de départ", "default", null,
                "default|Automne", "winter|Hiver", "spring|Printemps", "summer|Été").NewWorld();
            b.Choice("day", "Durée du jour", "default", null,
                "default|Normale", "longday|Jour long", "longdusk|Crépuscule long", "longnight|Nuit longue",
                "noday|Pas de jour", "nodusk|Pas de crépuscule", "nonight|Pas de nuit",
                "onlyday|Toujours le jour", "onlydusk|Toujours le crépuscule", "onlynight|Toujours la nuit");
            b.Choice("hounds", "Attaques de chiens", "default", null, freq);
            b.Choice("portalresurection", "Les fantômes ressuscitent au portail de départ", "none", null, actif);
            b.Choice("basicresource_regrowth", "Les ressources de base réapparaissent toutes seules", "none", "Herbe, brindilles, silex, rochers… pour ne jamais en manquer.", actif);

            // ------------------------------------------------------------------ Serveur
            b.Cat("Serveur");
            b.In("cluster", "GAMEPLAY");
            b.Bool("vote_kick_enabled", "Les joueurs peuvent voter pour expulser quelqu'un", true);
            b.In("cluster", "NETWORK");
            b.Choice("cluster_intention", "Style du serveur (affiché dans la liste)", "cooperative", null,
                "cooperative|Coopératif", "social|Détente", "competitive|Compétitif", "madness|Folie");
            b.Text("cluster_language", "Langue du serveur (code)", "en", "Code à deux lettres affiché dans la liste : en, fr, de, es…");
            b.Bool("lan_only_cluster", "Réservé au réseau local", false, "Allumé : les amis par Internet ne peuvent plus entrer.");
            b.Bool("offline_cluster", "Serveur hors ligne (pas dans la liste publique)", false, "Allumé : seuls les joueurs du réseau local peuvent entrer, sans compte Steam vérifié.");
            b.Bool("autosaver_enabled", "Sauvegarde automatique à la fin de chaque jour", true);
            b.Choice("tick_rate", "Mises à jour envoyées par seconde", "15", "Plus haut = plus fluide mais plus de débit. 15 est conseillé.", "15|15", "20|20", "30|30", "60|60");
            b.Int("whitelist_slots", "Places réservées aux joueurs de la liste blanche", 0, 0, 64, "Les joueurs sont à noter dans whitelist.txt.");
            b.In("cluster", "MISC");
            b.Bool("console_enabled", "Console de commandes du serveur", true);
            b.Int("max_snapshots", "Sauvegardes gardées pour revenir en arrière", 6, 1, 100);
            b.In("cluster", "STEAM");
            b.Text("steam_group_id", "Groupe Steam du serveur (numéro)", "0", "0 = aucun.");
            b.Bool("steam_group_only", "Seuls les membres du groupe Steam peuvent entrer", false);
            b.Bool("steam_group_admins", "Les responsables du groupe Steam sont administrateurs", false);

            // ------------------------------------------------------------------ Surface : monde
            b.Cat("Surface : monde");
            b.In("foret");
            b.Choice("task_set", "Biomes", "default", "Tout ce qui est dans cette catégorie ne compte que pour un monde neuf.",
                "default|Tous (normal)", "classic|Classique (sans les biomes de Reign of Giants)").NewWorld();
            b.Choice("start_location", "Zone de départ", "default", null, "default|Normale", "plus|Plus (coffres de départ)", "darkness|Dans le noir").NewWorld();
            b.Choice("branching", "Embranchements de la carte", "default", null, "never|Aucun", "least|Peu", "default|Normal", "most|Beaucoup", "random|Au hasard").NewWorld();
            b.Choice("loop", "Boucles (chemins qui se rejoignent)", "default", null, "never|Jamais", "default|Normal", "always|Toujours").NewWorld();
            b.Choice("roads", "Routes", "default", null, ouiNon).NewWorld();
            b.Choice("touchstone", "Pierres de résurrection", "default", null, gen).NewWorld();
            b.Choice("boons", "Restes d'anciens survivants (squelettes et butin)", "default", null, gen).NewWorld();
            b.Choice("prefabswaps_start", "Variété des ressources de départ", "default", "Herbe ou geckos, brindilles ou arbres à brindilles, etc.",
                "classic|Classique", "default|Normale", "highly random|Très variée").NewWorld();
            b.Choice("moon_fissure", "Fissures célestes (île lunaire)", "default", null, gen).NewWorld();
            b.Choice("terrariumchest", "Coffre du Terrarium", "default", null, ouiNon).NewWorld();
            b.Choice("stageplays", "Scène de théâtre", "default", null, ouiNon).NewWorld();
            b.Choice("junkyard", "Décharge", "default", null, ouiNon).NewWorld();
            b.Choice("balatro", "Machine de Jimbo", "default", null, ouiNon).NewWorld();
            b.Choice("meteorspawner", "Champs de météorites", "default", null, gen).NewWorld();
            b.Choice("ponds", "Mares", "default", null, gen).NewWorld();
            b.Choice("moon_hotspring", "Sources chaudes (île lunaire)", "default", null, gen).NewWorld();
            b.Choice("ocean_seastack", "Rochers en mer", "ocean_default", null, genMer).NewWorld();

            // ------------------------------------------------------------------ Surface : ressources
            b.Cat("Surface : ressources");
            b.Choice("flowers", "Fleurs et fleurs maléfiques", "default", "Les quantités ne comptent que pour un monde neuf. Les repousses se changent à tout moment.", gen).NewWorld();
            b.Choice("grass", "Herbe", "default", null, gen).NewWorld();
            b.Choice("sapling", "Arbustes à brindilles", "default", null, gen).NewWorld();
            b.Choice("marshbush", "Buissons épineux", "default", null, gen).NewWorld();
            b.Choice("tumbleweed", "Virevoltants", "default", null, gen).NewWorld();
            b.Choice("reeds", "Roseaux", "default", null, gen).NewWorld();
            b.Choice("trees", "Arbres (tous)", "default", null, gen).NewWorld();
            b.Choice("flint", "Silex", "default", null, gen).NewWorld();
            b.Choice("rock", "Rochers", "default", null, gen).NewWorld();
            b.Choice("rock_ice", "Petits glaciers", "default", null, gen).NewWorld();
            b.Choice("berrybush", "Buissons à baies", "default", null, gen).NewWorld();
            b.Choice("carrot", "Carottes", "default", null, gen).NewWorld();
            b.Choice("mushroom", "Champignons", "default", null, gen).NewWorld();
            b.Choice("cactus", "Cactus", "default", null, gen).NewWorld();
            b.Choice("palmconetree", "Palmiers à cônes", "default", null, gen).NewWorld();
            b.Choice("moon_tree", "Arbres lunaires", "default", null, gen).NewWorld();
            b.Choice("moon_sapling", "Arbustes lunaires", "default", null, gen).NewWorld();
            b.Choice("moon_berrybush", "Buissons à fruits de pierre", "default", null, gen).NewWorld();
            b.Choice("moon_rock", "Rochers lunaires", "default", null, gen).NewWorld();
            b.Choice("moon_starfish", "Anémones pièges (île lunaire)", "default", null, gen).NewWorld();
            b.Choice("moon_bullkelp", "Varech échoué (île lunaire)", "default", null, gen).NewWorld();
            b.Choice("ocean_bullkelp", "Varech en mer", "default", null, gen).NewWorld();
            b.Choice("regrowth", "Vitesse de repousse (toutes les ressources)", "default", null, vitesse);
            b.Choice("evergreen_regrowth", "Repousse des sapins", "default", null, vitesse);
            b.Choice("deciduoustree_regrowth", "Repousse des bouleaux", "default", null, vitesse);
            b.Choice("twiggytrees_regrowth", "Repousse des arbres à brindilles", "default", null, vitesse);
            b.Choice("moon_tree_regrowth", "Repousse des arbres lunaires", "default", null, vitesse);
            b.Choice("palmconetree_regrowth", "Repousse des palmiers à cônes", "default", null, vitesse);
            b.Choice("flowers_regrowth", "Repousse des fleurs", "default", null, vitesse);
            b.Choice("carrots_regrowth", "Repousse des carottes", "default", null, vitesse);
            b.Choice("reeds_regrowth", "Repousse des roseaux", "default", null, vitesse);
            b.Choice("cactus_regrowth", "Repousse des cactus", "default", null, vitesse);
            b.Choice("saltstack_regrowth", "Repousse des formations de sel", "default", null, vitesse);
            b.Choice("portal_spawnrate", "Activité du portail des singes (Quai lunaire)", "default", null, freq);
            b.Choice("bananabush_portalrate", "Portail des singes : bananiers", "default", null, freq);
            b.Choice("lightcrab_portalrate", "Portail des singes : crabes lumineux", "default", null, freq);
            b.Choice("monkeytail_portalrate", "Portail des singes : queues de singe (plante)", "default", null, freq);
            b.Choice("palmcone_seed_portalrate", "Portail des singes : pousses de palmier", "default", null, freq);
            b.Choice("powder_monkey_portalrate", "Portail des singes : singes pirates", "default", null, freq);

            // ------------------------------------------------------------------ Surface : créatures
            b.Cat("Surface : créatures");
            b.Choice("rabbits", "Terriers de lapins", "default", "Les « nids » et « maisons » ne comptent que pour un monde neuf. Le reste se change à tout moment.", gen).NewWorld();
            b.Choice("moles", "Terriers de taupes", "default", null, gen).NewWorld();
            b.Choice("buzzard", "Vautours", "default", null, gen).NewWorld();
            b.Choice("catcoon", "Souches de chatons-laveurs", "default", null, gen).NewWorld();
            b.Choice("pigs", "Maisons de cochons", "default", null, gen).NewWorld();
            b.Choice("lightninggoat", "Chèvres électriques", "default", null, gen).NewWorld();
            b.Choice("beefalo", "Troupeaux de bisons (beefalos)", "default", null, gen).NewWorld();
            b.Choice("bees", "Ruches d'abeilles", "default", null, gen).NewWorld();
            b.Choice("moon_carrot", "Carottes-rats (île lunaire)", "default", null, gen).NewWorld();
            b.Choice("moon_fruitdragon", "Salamandres à salade (île lunaire)", "default", null, gen).NewWorld();
            b.Choice("ocean_shoal", "Bancs de poissons en mer", "default", null, gen).NewWorld();
            b.Choice("ocean_wobsterden", "Repaires de homards", "default", null, gen).NewWorld();
            b.Choice("ocean_otterdens", "Tanières de loutres", "default", null, gen).NewWorld();
            b.Choice("spiders", "Nids d'araignées", "default", null, gen).NewWorld();
            b.Choice("houndmound", "Tanières de chiens", "default", null, gen).NewWorld();
            b.Choice("merm", "Cabanes d'hommes-poissons", "default", null, gen).NewWorld();
            b.Choice("tentacles", "Tentacules", "default", null, gen).NewWorld();
            b.Choice("chess", "Pièces d'échecs mécaniques", "default", null, gen).NewWorld();
            b.Choice("walrus", "Camps de MacTusk (morse)", "default", null, gen).NewWorld();
            b.Choice("moon_spiders", "Trous d'araignées de l'île lunaire", "default", null, gen).NewWorld();
            b.Choice("ocean_waterplant", "Algues de mer agressives", "ocean_default", null, genMer).NewWorld();
            b.Choice("angrybees", "Ruches d'abeilles tueuses", "default", null, gen).NewWorld();
            b.Choice("tallbirds", "Grands oiseaux", "default", null, gen).NewWorld();
            b.Choice("butterfly", "Papillons", "default", null, freq);
            b.Choice("birds", "Oiseaux", "default", null, freq);
            b.Choice("perd", "Dindons", "default", null, freq);
            b.Choice("penguins", "Pingouins", "default", null, freq);
            b.Choice("bees_setting", "Abeilles", "default", null, freq);
            b.Choice("catcoons", "Chatons-laveurs", "default", null, freq);
            b.Choice("rabbits_setting", "Lapins", "default", null, freq);
            b.Choice("moles_setting", "Taupes", "default", null, freq);
            b.Choice("pigs_setting", "Cochons", "default", null, freq);
            b.Choice("bunnymen_setting", "Hommes-lapins", "default", null, freq);
            b.Choice("grassgekkos", "Herbe qui se change en geckos", "default", null, freq);
            b.Choice("wobsters", "Homards", "default", null, freq);
            b.Choice("gnarwail", "Narvals", "default", null, freq);
            b.Choice("fishschools", "Bancs de poissons", "default", null, freq);
            b.Choice("otters_setting", "Loutres", "default", null, freq);
            b.Choice("lureplants", "Plantes-leurres", "default", null, freq);
            b.Choice("hound_mounds", "Chiens sortant des tanières", "default", null, freq);
            b.Choice("mosquitos", "Moustiques", "default", null, freq);
            b.Choice("frogs", "Grenouilles", "default", null, freq);
            b.Choice("wasps", "Abeilles tueuses", "default", null, freq);
            b.Choice("walrus_setting", "MacTusk (morse chasseur)", "default", null, freq);
            b.Choice("merms", "Hommes-poissons", "default", null, freq);
            b.Choice("spiders_setting", "Araignées", "default", null, freq);
            b.Choice("spider_warriors", "Araignées guerrières", "default", null, ouiNon);
            b.Choice("bats_setting", "Chauves-souris", "default", null, freq);
            b.Choice("sharks", "Requins", "default", null, freq);
            b.Choice("squid", "Calamars", "default", null, freq);
            b.Choice("cookiecutters", "Emporte-pièces (mangeurs de bateaux)", "default", null, freq);
            b.Choice("pirateraids", "Raids de singes pirates", "default", null, freq);

            // ------------------------------------------------------------------ Surface : géants et mutations
            b.Cat("Surface : géants et mutations");
            b.Choice("deerclops", "Deerclops (hiver)", "default", null, freq);
            b.Choice("bearger", "Bearger (automne)", "default", null, freq);
            b.Choice("goosemoose", "Oie-élan (printemps)", "default", null, freq);
            b.Choice("dragonfly", "Mouche-dragon", "default", null, freq);
            b.Choice("antliontribute", "Tribut du Fourmilion (été)", "default", null, freq);
            b.Choice("beequeen", "Reine des abeilles", "default", null, freq);
            b.Choice("klaus", "Klaus", "default", null, freq);
            b.Choice("crabking", "Roi des crabes", "default", null, freq);
            b.Choice("malbatross", "Malbatros", "default", null, freq);
            b.Choice("sharkboi", "Frostjaw (requin des glaces)", "default", null, freq);
            b.Choice("eyeofterror", "Œil de la terreur", "default", null, freq);
            b.Choice("daywalker2", "Cochon-garou de la décharge", "default", null, freq);
            b.Choice("spiderqueen", "Reine des araignées", "default", null, freq);
            b.Choice("liefs", "Gardiens des arbres", "default", null, freq);
            b.Choice("deciduousmonster", "Bouleaux empoisonnés", "default", null, freq);
            b.Choice("fruitfly", "Seigneur des mouches à fruits", "default", null, freq);
            b.Choice("mutated_hounds", "Mutation lunaire : chiens d'horreur", "default", null, ouiNon);
            b.Choice("penguins_moon", "Mutation lunaire : pingouins du permafrost", "default", null, ouiNon);
            b.Choice("moon_spider", "Mutation lunaire : araignées éclatées", "default", null, freq);
            b.Choice("mutated_birds", "Mutation lunaire : oiseaux", "default", null, ouiNon);
            b.Choice("mutated_merm", "Mutation lunaire : hommes-poissons", "default", null, ouiNon);
            b.Choice("mutated_spiderqueen", "Mutation lunaire : reine des araignées", "default", null, ouiNon);
            b.Choice("mutated_bird_gestalt", "Possession lunaire : oiseaux à bec brillant", "default", null, ouiNon);
            b.Choice("mutated_buzzard_gestalt", "Possession lunaire : vautours à crête de cristal", "default", null, ouiNon);
            b.Choice("mutated_deerclops", "Possession lunaire : Deerclops de cristal", "default", null, ouiNon);
            b.Choice("mutated_bearger", "Possession lunaire : Bearger cuirassé", "default", null, ouiNon);
            b.Choice("mutated_warg", "Possession lunaire : vargs possédés", "default", null, ouiNon);

            // ------------------------------------------------------------------ Surface : événements et saisons
            b.Cat("Surface : événements et saisons");
            b.Choice("autumn", "Durée de l'automne", "default", "Normale = 20 jours. Les saisons valent aussi pour les grottes.", saison);
            b.Choice("winter", "Durée de l'hiver", "default", "Normale = 15 jours.", saison);
            b.Choice("spring", "Durée du printemps", "default", "Normale = 20 jours.", saison);
            b.Choice("summer", "Durée de l'été", "default", "Normale = 15 jours.", saison);
            b.Choice("weather", "Pluie", "default", null, freq);
            b.Choice("lightning", "Foudre", "default", null, freq);
            b.Choice("frograin", "Pluies de grenouilles", "default", null, freq);
            b.Choice("wildfires", "Incendies spontanés en été", "default", null, freq);
            b.Choice("meteorshowers", "Pluies de météorites", "default", null, freq);
            b.Choice("lunarhail_frequency", "Grêle lunaire", "default", null, freq);
            b.Choice("petrification", "Forêts qui se pétrifient", "default", null, "none|Jamais", "few|Peu", "default|Normal", "many|Beaucoup", "max|Au maximum");
            b.Choice("winterhounds", "Chiens de glace dans les attaques d'hiver", "default", null, ouiNon);
            b.Choice("summerhounds", "Chiens de feu dans les attaques d'été", "default", null, ouiNon);
            b.Choice("hunt", "Pistes d'animaux à suivre (chasses)", "default", null, freq);
            b.Choice("alternatehunt", "Surprises au bout des pistes", "default", null, freq);
            b.Choice("rifts_enabled", "Failles lunaires", "default", "Automatique : après avoir vaincu le Champion céleste.", failles);
            b.Choice("rifts_frequency", "Fréquence des failles lunaires", "default", null, freq);
            b.Choice("wanderingtrader_enabled", "Marchand ambulant", "always", null, actif);
            b.Choice("beefaloheat", "Saison des amours des bisons", "default", null, freq);
            b.Choice("krampus", "Krampus (punit ceux qui tuent des animaux innocents)", "default", null, freq);
            b.Choice("specialevent", "Fête de saison", "default", null, "none|Aucune", "default|Selon la date");
            b.Choice("crow_carnival", "Fête foraine des corbeaux", "default", null, fete);
            b.Choice("hallowed_nights", "Halloween", "default", null, fete);
            b.Choice("winters_feast", "Festin d'hiver (Noël)", "default", null, fete);
            b.Choice("year_of_the_gobbler", "Année du dindon", "default", null, fete);
            b.Choice("year_of_the_varg", "Année du varg", "default", null, fete);
            b.Choice("year_of_the_pig", "Année du roi cochon", "default", null, fete);
            b.Choice("year_of_the_carrat", "Année de la carotte-rat", "default", null, fete);
            b.Choice("year_of_the_beefalo", "Année du bison", "default", null, fete);
            b.Choice("year_of_the_catcoon", "Année du chaton-laveur", "default", null, fete);
            b.Choice("year_of_the_bunnyman", "Année de l'homme-lapin", "default", null, fete);
            b.Choice("year_of_the_dragonfly", "Année de la mouche-dragon", "default", null, fete);
            b.Choice("year_of_the_snake", "Année du ver des profondeurs", "default", null, fete);
            b.Choice("year_of_the_knight", "Année du cavalier mécanique", "default", null, fete);

            // ------------------------------------------------------------------ Surface : survivants
            b.Cat("Surface : survivants");
            b.Choice("spawnmode", "Lieu d'apparition des nouveaux joueurs", "fixed", "Ces règles valent aussi pour les grottes.", "fixed|Au portail", "scatter|Au hasard sur la carte");
            b.Choice("ghostenabled", "À la mort", "always", null, "always|On devient un fantôme", "none|On choisit un nouveau survivant");
            b.Choice("ghostsanitydrain", "Les fantômes font baisser la santé mentale des autres", "always", null, actif);
            b.Choice("resettime", "Compte à rebours avant un nouveau monde quand tout le monde est mort", "default", null,
                "none|Désactivé", "slow|Lent", "default|Normal", "fast|Rapide", "always|Immédiat");
            b.Choice("healthpenalty", "Perte de vie maximum après une résurrection", "always", null, actif);
            b.Choice("lessdamagetaken", "Dégâts reçus par les survivants", "none", null, "always|Réduits", "none|Normaux", "more|Augmentés");
            b.Choice("temperaturedamage", "Froid et chaleur", "default", null, mortel);
            b.Choice("hunger", "Faim", "default", null, mortel);
            b.Choice("darkness", "Obscurité (Charlie)", "default", null, mortel);
            b.Choice("shadowcreatures", "Monstres de la folie", "default", null, freq);
            b.Choice("brightmarecreatures", "Monstres de l'illumination (île lunaire)", "default", null, freq);
            b.Choice("extrastartingitems", "Objets en plus pour ceux qui arrivent en cours de partie", "default", null,
                "0|Toujours", "5|Après le jour 5", "default|Après le jour 10", "15|Après le jour 15", "20|Après le jour 20", "none|Jamais");
            b.Choice("seasonalstartingitems", "Objets de saison donnés à l'arrivée", "default", "Par exemple un vêtement chaud en hiver.", ouiNon);
            b.Choice("spawnprotection", "Protection du portail contre les saboteurs", "default", null, failles);
            b.Choice("dropeverythingondespawn", "Objets lâchés quand un joueur se déconnecte", "default", null, "default|Normal", "always|Tout son inventaire");

            // ------------------------------------------------------------------ Grottes : monde et ressources
            b.Cat("Grottes : monde et ressources");
            b.In("grottes");
            b.Choice("world_size", "Taille des grottes", "default", "Taille, forme et quantités ne comptent que pour un monde neuf.",
                "small|Petit", "medium|Moyen", "default|Grand (normal)", "huge|Immense").NewWorld();
            b.Choice("branching", "Embranchements de la carte", "default", null, "never|Aucun", "least|Peu", "default|Normal", "most|Beaucoup", "random|Au hasard").NewWorld();
            b.Choice("loop", "Boucles (chemins qui se rejoignent)", "default", null, "never|Jamais", "default|Normal", "always|Toujours").NewWorld();
            b.Choice("touchstone", "Pierres de résurrection", "default", null, gen).NewWorld();
            b.Choice("boons", "Restes d'anciens survivants (squelettes et butin)", "default", null, gen).NewWorld();
            b.Choice("cavelight", "Puits de lumière", "default", null,
                "never|Aucun", "veryslow|Très peu", "slow|Peu", "default|Normal", "fast|Plus", "veryfast|Beaucoup").NewWorld();
            b.Choice("prefabswaps_start", "Variété des ressources de départ", "default", null, "classic|Classique", "default|Normale", "highly random|Très variée").NewWorld();
            b.Choice("cave_ponds", "Mares", "default", null, gen).NewWorld();
            b.Choice("grass", "Herbe", "default", null, gen).NewWorld();
            b.Choice("sapling", "Arbustes à brindilles", "default", null, gen).NewWorld();
            b.Choice("marshbush", "Buissons épineux", "default", null, gen).NewWorld();
            b.Choice("reeds", "Roseaux", "default", null, gen).NewWorld();
            b.Choice("trees", "Arbres (tous)", "default", null, gen).NewWorld();
            b.Choice("flint", "Silex", "default", null, gen).NewWorld();
            b.Choice("rock", "Rochers", "default", null, gen).NewWorld();
            b.Choice("berrybush", "Buissons à baies", "default", null, gen).NewWorld();
            b.Choice("mushroom", "Champignons", "default", null, gen).NewWorld();
            b.Choice("mushtree", "Arbres-champignons", "default", null, gen).NewWorld();
            b.Choice("fern", "Fougères", "default", null, gen).NewWorld();
            b.Choice("flower_cave", "Fleurs lumineuses", "default", null, gen).NewWorld();
            b.Choice("wormlights", "Baies lumineuses", "default", null, gen).NewWorld();
            b.Choice("banana", "Bananiers", "default", null, gen).NewWorld();
            b.Choice("lichen", "Lichen", "default", null, gen).NewWorld();
            b.Choice("tree_rock", "Arbres à rochers", "default", null, gen).NewWorld();
            b.Choice("regrowth", "Vitesse de repousse (toutes les ressources)", "default", null, vitesse);
            b.Choice("evergreen_regrowth", "Repousse des sapins", "default", null, vitesse);
            b.Choice("twiggytrees_regrowth", "Repousse des arbres à brindilles", "default", null, vitesse);
            b.Choice("reeds_regrowth", "Repousse des roseaux", "default", null, vitesse);
            b.Choice("flower_cave_regrowth", "Repousse des fleurs lumineuses", "default", null, vitesse);
            b.Choice("lightflier_flower_regrowth", "Repousse des fleurs à lucioles", "default", null, vitesse);
            b.Choice("mushtree_regrowth", "Repousse des arbres-champignons", "default", null, vitesse);
            b.Choice("mushtree_moon_regrowth", "Repousse des arbres-champignons lunaires", "default", null, vitesse);
            b.Choice("tree_rock_regrowth", "Repousse des arbres à rochers", "default", null, vitesse);
            b.Choice("weather", "Pluie", "default", null, freq);
            b.Choice("earthquakes", "Tremblements de terre", "default", null, freq);
            b.Choice("acidrain_enabled", "Pluie acide", "always", null, actif);
            b.Choice("atriumgate", "Vitesse de recharge du Portail ancien", "default", null,
                "veryslow|Très lente", "slow|Lente", "default|Normale", "fast|Rapide", "veryfast|Très rapide");
            b.Choice("rifts_enabled_cave", "Failles d'ombre", "default", "Automatique : après avoir vaincu le Champion céleste.", failles);
            b.Choice("rifts_frequency_cave", "Fréquence des failles d'ombre", "default", null, freq);

            // ------------------------------------------------------------------ Grottes : créatures et géants
            b.Cat("Grottes : créatures et géants");
            b.Choice("slurper", "Aspireurs", "default", "Les « nids » et « maisons » ne comptent que pour un monde neuf. Le reste se change à tout moment.", gen).NewWorld();
            b.Choice("bunnymen", "Maisons d'hommes-lapins", "default", null, gen).NewWorld();
            b.Choice("slurtles", "Monticules d'escargots", "default", null, gen).NewWorld();
            b.Choice("rocky", "Homards de pierre", "default", null, gen).NewWorld();
            b.Choice("monkey", "Nids de singes des cavernes", "default", null, gen).NewWorld();
            b.Choice("spiders", "Nids d'araignées", "default", null, gen).NewWorld();
            b.Choice("cave_spiders", "Stalagmites à araignées", "default", null, gen).NewWorld();
            b.Choice("tentacles", "Tentacules", "default", null, gen).NewWorld();
            b.Choice("chess", "Pièces d'échecs mécaniques", "default", null, gen).NewWorld();
            b.Choice("bats", "Grottes à chauves-souris", "default", null, gen).NewWorld();
            b.Choice("fissure", "Fissures de cauchemar", "default", null, gen).NewWorld();
            b.Choice("worms", "Vers des profondeurs", "default", null, gen).NewWorld();
            b.Choice("pigs_setting", "Cochons", "default", null, freq);
            b.Choice("bunnymen_setting", "Hommes-lapins", "default", null, freq);
            b.Choice("moles_setting", "Taupes", "default", null, freq);
            b.Choice("grassgekkos", "Herbe qui se change en geckos", "default", null, freq);
            b.Choice("slurtles_setting", "Escargots à carapace", "default", null, freq);
            b.Choice("snurtles", "Escargots à coquille ronde", "default", null, freq);
            b.Choice("rocky_setting", "Homards de pierre (naissances)", "default", null, freq);
            b.Choice("monkey_setting", "Singes des cavernes", "default", null, freq);
            b.Choice("dustmoths", "Mites à poussière", "default", null, freq);
            b.Choice("lightfliers", "Lucioles à bulbe", "default", null, freq);
            b.Choice("mushgnome", "Gnomes-champignons", "default", null, freq);
            b.Choice("merms", "Hommes-poissons", "default", null, freq);
            b.Choice("spiders_setting", "Araignées", "default", null, freq);
            b.Choice("spider_warriors", "Araignées guerrières", "default", null, ouiNon);
            b.Choice("spider_hider", "Araignées des cavernes", "default", null, freq);
            b.Choice("spider_spitter", "Araignées cracheuses", "default", null, freq);
            b.Choice("spider_dropper", "Araignées suspendues au plafond", "default", null, freq);
            b.Choice("bats_setting", "Chauves-souris", "default", null, freq);
            b.Choice("molebats", "Chauves-souris taupes", "default", null, freq);
            b.Choice("nightmarecreatures", "Cauchemars des ruines", "default", null, freq);
            b.Choice("itemmimics", "Objets imitateurs", "default", null, freq);
            b.Choice("chest_mimics", "Coffres vivants", "default", null, freq);
            b.Choice("bat_boss", "Chauves-souris géantes (chefs)", "default", null, freq);
            b.Choice("rocky_boss", "Maîtres homards de pierre", "default", null, freq);
            b.Choice("wormattacks", "Attaques de vers des profondeurs", "default", null, freq);
            b.Choice("wormattacks_boss", "Grand ver dans les attaques", "default", null, "never|Jamais", "rare|Rare", "default|Normal", "often|Souvent", "always|Toujours");
            b.Choice("toadstool", "Crapaud-champignon", "default", null, freq);
            b.Choice("daywalker", "Cochon-garou du cauchemar", "default", null, freq);
            b.Choice("spiderqueen", "Reine des araignées", "default", null, freq);
            b.Choice("liefs", "Gardiens des arbres", "default", null, freq);
            b.Choice("fruitfly", "Seigneur des mouches à fruits", "default", null, freq);
            b.Choice("moon_spider", "Mutation lunaire : araignées éclatées", "default", null, freq);
            b.Choice("mutated_birds", "Mutation lunaire : oiseaux", "default", null, ouiNon);
            b.Choice("mutated_merm", "Mutation lunaire : hommes-poissons", "default", null, ouiNon);
            b.Choice("mutated_spiderqueen", "Mutation lunaire : reine des araignées", "default", null, ouiNon);
        }
    }
}
