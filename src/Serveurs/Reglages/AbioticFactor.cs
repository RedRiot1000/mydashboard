namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // Abiotic Factor (AbioticFactorServer-Win64-Shipping.exe), serveur dédié 2857200.
        // Noms, valeurs par défaut et bornes vérifiés sur la doc officielle du serveur dédié
        // (github.com/DFJacob/AbioticFactorDedicatedServer : SandboxSettings.ini du dépôt, mis à jour le 26/10/2026,
        // et wiki « Technical - Sandbox Options » / « Technical - Launch Parameters »), recoupés avec
        // abioticfactor.wiki.gg (Sandbox Settings) pour les bornes de BonusPerkPoints et BaseInventorySize.
        // Le fichier officiel compte 49 clés, toutes simples : elles sont toutes ici. Aucun tableau à laisser de côté.
        // Laissés de côté (arguments) : -Mods / -ModioToken / -ModsDir / -ModInstallTimeout / -OverrideModWarnings /
        // -SideloadMods / -SideloadModsPath (mods mod.io, le jeton est un secret), -SandboxIniPath et -AdminIniPath
        // (déplaceraient les fichiers que cette page écrit), -AdminPassword (géré par MyDashboard).
        static void Game_abiotic(SetBuilder b)
        {
            b.DeclareFile("sandbox", "ini", "AbioticFactor\\Saved\\SaveGames\\Server\\Worlds\\Monde\\SandboxSettings.ini");
            b.DeclareFile("arg", "arg", "");

            const string S = "SandboxSettings";

            // ------------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.In("sandbox", S);
            b.Choice("GameDifficulty", "Difficulté", "1", "Change le nombre d'ennemis, leur agressivité et leur vitesse de réaction.",
                "1|Normale", "2|Difficile", "3|Apocalyptique");
            b.Choice("DeathPenalties", "Ce qu'on perd en mourant", "1", "Compte aussi quand on utilise « Se débloquer ».",
                "0|On garde tout", "1|On garde l'équipement porté et la barre rapide", "2|On garde seulement la barre rapide",
                "3|On garde seulement l'équipement porté", "4|On perd tout (à récupérer sur place)", "5|Tout est détruit");
            b.Num("PlayerXPGainMultiplier", "Expérience gagnée (×)", 1, 0, 3, "De 0 à 3. 0 = plus personne ne monte de niveau.");
            b.Num("ItemStackSizeMultiplier", "Taille des piles d'objets (×)", 1, 1, 30, "De 1 à 30. 2 = deux fois plus d'objets par case.");
            b.Num("ItemWeightMultiplier", "Poids des objets (×)", 1, 0, 5, "De 0 à 5. 0 = les objets ne pèsent rien.");
            b.Num("ItemDurabilityMultiplier", "Solidité des objets (×)", 1, 0.1, 10, "De 0,1 à 10. Plus haut = les objets s'usent moins vite.");
            b.Bool("LootRespawnEnabled", "Les ressources réapparaissent dans le complexe", false, "Ne concerne pas les meubles.");
            b.Bool("PowerSocketsOffAtNight", "Courant coupé la nuit (prises comprises)", true);
            b.Num("EnemySpawnRate", "Vitesse de réapparition des ennemis (×)", 1, 0.5, 3, "De 0,5 à 3. Plus haut = ils reviennent plus vite.");
            b.Num("DamageToAlliesMultiplier", "Dégâts entre joueurs (×)", 0.5, 0, 3, "De 0 à 3. 0 = on ne peut pas se blesser entre amis.");
            b.Choice("FirstTimeStartingWeapon", "Arme donnée à la première arrivée", "0", null,
                "0|Aucune", "1|Surin", "2|Pied de bureau", "3|Couteau de cuisine", "4|Matraque de départ", "5|Massue en tuyau", "6|Au hasard");
            b.Bool("HardcoreMode", "Mode hardcore (une seule vie par personnage)", false, "Force la difficulté Apocalyptique.");

            // ------------------------------------------------------------------ Monde
            b.Cat("Monde");
            b.In("sandbox", S);
            b.Choice("DayNightCycleState", "Cycle jour / nuit", "0", null,
                "0|Normal", "1|Toujours le jour", "2|Toujours la nuit");
            b.Num("DayNightCycleSpeedMultiplier", "Vitesse de l'horloge (×)", 1, 0.1, 3, "De 0,1 à 3. Plus bas = journées plus longues. Ne change que l'heure, pas les autres minuteries.");
            b.Choice("WeatherFrequency", "Fréquence des événements météo", "3", null,
                "1|Jamais", "2|Rare", "3|Normale", "4|Fréquente", "5|Tous les jours");
            b.Bool("HomeWorlds", "Mondes personnels (portail vers un monde à soi) autorisés", true);
            b.Bool("InvisibleRadiation", "Radiations invisibles à l'écran", false, "Il faut alors un compteur Geiger pour les repérer.");
            b.Bool("RadiationDealsDamage", "Les radiations font perdre de la vie", false);

            // ------------------------------------------------------------------ Eau et nourriture
            b.Cat("Eau et nourriture");
            b.In("sandbox", S);
            b.Num("SinkRefillRate", "Vitesse de remplissage des lavabos (×)", 1, 0, 10, "De 0 à 10. 0 = les lavabos ne se remplissent plus.");
            b.Bool("TaintedSinkWater", "L'eau des lavabos est contaminée", false, "L'eau normalement potable devient de l'eau souillée.");
            b.Num("FoodSpoilSpeedMultiplier", "Vitesse à laquelle la nourriture pourrit (×)", 1, 0, 2, "De 0 à 2. 0 = ne pourrit jamais.");
            b.Num("RefrigerationEffectivenessMultiplier", "Efficacité des frigos (×)", 1, 0, 2, "De 0 à 2. Joue aussi sur la chaleur gardée par les objets chauds.");

            // ------------------------------------------------------------------ Ennemis
            b.Cat("Ennemis");
            b.In("sandbox", S);
            b.Num("EnemyHealthMultiplier", "Vie des ennemis (×)", 1, 0.75, 3, "De 0,75 à 3.");
            b.Num("EnemyPlayerDamageMultiplier", "Dégâts des ennemis sur les joueurs (×)", 1, 0.25, 3, "De 0,25 à 3.");
            b.Num("EnemyDeployableDamageMultiplier", "Dégâts des ennemis sur la base (×)", 1, 0, 5, "De 0 à 5. Meubles, pièges et objets posés.");
            b.Num("DetectionSpeedMultiplier", "Vitesse à laquelle les ennemis te repèrent (×)", 1, 0.1, 3, "De 0,1 à 3. Plus bas = plus facile de se faufiler.");
            b.Choice("EnemyAccuracy", "Précision des ennemis", "2", null,
                "0|Lamentable", "1|Faible", "2|Normale", "3|Élevée", "4|Chirurgicale");
            b.Bool("ApocalypticAbilities", "Capacités « apocalyptiques » des ennemis dans toutes les difficultés", false);
            b.Bool("MaximizeEnemySpawns", "Tous les points d'apparition d'ennemis actifs", false, "Sans tenir compte de la difficulté ni du nombre de joueurs.");

            // ------------------------------------------------------------------ Survie et personnage
            b.Cat("Survie et personnage");
            b.In("sandbox", S);
            b.Num("HungerSpeedMultiplier", "Faim (×)", 1, 0, 2, "De 0 à 2. Plus bas = on a faim moins vite.");
            b.Num("ThirstSpeedMultiplier", "Soif (×)", 1, 0, 2, "De 0 à 2. Plus bas = on a soif moins vite.");
            b.Num("FatigueSpeedMultiplier", "Fatigue (×)", 1, 0, 2, "De 0 à 2. Plus bas = on se fatigue moins vite.");
            b.Num("ContinenceSpeedMultiplier", "Envie d'aller aux toilettes (×)", 1, 0, 2, "De 0 à 2. Plus bas = moins souvent.");
            b.Int("BonusPerkPoints", "Points de traits en plus à la création du personnage", 0, -20, 50, "S'ajoutent aux points du métier choisi. Négatif = on en retire.");
            b.Bool("AllowCharacterReset", "On peut refaire son métier, ses compétences et ses traits en cours de partie", true);
            b.Bool("AllowIronMode", "Métier « Iron Mode » disponible", true, "Demande le mode hardcore.");
            b.Bool("DisableResearchMinigame", "Pas de mini-jeu de recherche (recette débloquée tout de suite)", false);
            b.Bool("AllowRecipeSharing", "Partage de recettes entre joueurs", true);
            b.Bool("AllowPagers", "Bipeurs utilisables", true);
            b.Bool("AllowTransmog", "On peut changer l'apparence de son armure", true);
            b.Bool("ShowDeathMessages", "Message quand un joueur meurt", true);

            // ------------------------------------------------------------------ Objets et base
            b.Cat("Objets et base");
            b.In("sandbox", S);
            b.Int("BaseInventorySize", "Cases d'inventaire sans sac à dos", 12, 0, 42);
            b.Num("DurabilityLossOnDeathMultiplier", "Usure des objets à chaque mort", 0.1, 0, 1, "De 0 à 1. 0,1 = les objets portés perdent 10 % de leur solidité.");
            b.Bool("HostAccessPlayerCorpses", "L'hôte peut ouvrir les sacs laissés par les joueurs morts", true);
            b.Bool("StorageByTag", "Les rangements n'acceptent que leur type d'objet", true, "Éteint = on peut tout mettre partout.");
            b.Int("StructuralSupportLimit", "Hauteur d'empilement des meubles sans soutien", 5, 0, 100, "0 = pas de limite. Bien au-dessus de 5, ça peut poser des soucis.");
            b.Choice("BridgeSupports", "Soutiens demandés pour les ponts", "2", null,
                "0|Aucun", "1|Un soutien", "2|Deux soutiens");
            b.Bool("PlayerFurnitureDestruction", "Un meuble à zéro de solidité est détruit", false, "Éteint = il est remballé au lieu d'être perdu.");

            // ------------------------------------------------------------------ Serveur et réseau
            b.Cat("Serveur et réseau");
            b.In("sandbox", S);
            b.Bool("AllowLocalOnlyMods", "Les joueurs peuvent garder leurs mods cosmétiques personnels", true);
            b.In("arg");
            b.Text("PlatformLimited", "Limiter à une plateforme (pas de jeu croisé)", "", "PC, Playstation ou Xbox. Vide = tout le monde peut venir. Xbox accepte aussi le Microsoft Store.").Arg("-PlatformLimited={v}");
            b.Bool("LANOnly", "Serveur en réseau local seulement", false, "Visible dans la liste « LAN » du jeu. Le port 14001 ne doit pas être bloqué.").Arg("-LANOnly");
            b.Text("MultiHome", "Adresse IP à écouter", "", "Seulement si le PC a plusieurs cartes réseau : l'IP locale à utiliser. Vide = automatique.").Arg("-MultiHome={v}");
            b.Bool("UseLocalIPs", "Écouter aussi sur les adresses locales", false, "Pour dépanner une connexion en local. Peut empêcher de rejoindre par Internet.").Arg("-UseLocalIPs");
        }
    }
}
