namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // ARK: Survival Evolved (ShooterGameServer.exe, appli Steam 376030).
        // Noms vérifiés sur ark.wiki.gg (Server configuration) ; seuls les réglages marqués valables pour ASE sont gardés,
        // avec les défauts d'ASE (ex. HairGrowthSpeedMultiplier = 1).
        // Les tableaux et structures (PerLevelStatsMultiplier_*, ConfigOverride*, LevelExperienceRampOverrides, OverrideEngramEntries,
        // ItemStatClamps, PlayerBaseStatMultipliers, DinoSpawnWeightMultipliers, [ModInstaller]...) restent dans « Fichiers de config ».
        // Laissés de côté aussi : les options « ? » de la ligne de lancement (AltSaveDirectoryName, EventColorsChanceOverride),
        // les réglages sans défaut connu (bForceCanRideFliers, ExtinctionEventTimeInterval, OverrideMaxExperiencePoints*, -imprintlimit),
        // les adresses web (BanListURL, CustomDynamicConfigUrl...), les options obsolètes et les options techniques du moteur.
        // Les mods (ActiveMods, -automanagedmods) sont gérés à part par MyDashboard.
        static void Game_arkse(SetBuilder b)
        {
            b.DeclareFile("gus", "ini", "ShooterGame\\Saved\\Config\\WindowsServer\\GameUserSettings.ini");
            b.DeclareFile("game", "ini", "ShooterGame\\Saved\\Config\\WindowsServer\\Game.ini");
            b.DeclareFile("arg", "arg", "");

            const string GM = "/script/shootergame.shootergamemode";

            // ------------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.In("gus", "ServerSettings");
            b.Bool("ServerPVE", "Mode PvE (les joueurs ne peuvent pas s'attaquer)", false);
            b.Num("XPMultiplier", "Expérience gagnée (×)", 1, 0, 1000);
            b.Num("TamingSpeedMultiplier", "Vitesse d'apprivoisement (×)", 1, 0, 1000, "Plus haut = on apprivoise plus vite.");
            b.Num("HarvestAmountMultiplier", "Quantité récoltée (×)", 1, 0, 1000, "Bois, pierre, viande, baies…");
            b.Num("DifficultyOffset", "Difficulté (niveau des créatures)", 1, 0, 1, "1 = créatures jusqu'au niveau maximum permis par la difficulté.");
            b.Num("OverrideOfficialDifficulty", "Difficulté forcée (niveau max = 30 × valeur)", 0, 0, 100, "0 = pas forcée. 5 = créatures jusqu'au niveau 150, comme sur les serveurs officiels.");
            b.Num("DayCycleSpeedScale", "Vitesse du cycle jour / nuit (×)", 1, 0, 100, "Plus bas = journées plus longues.");
            b.Num("ItemStackSizeMultiplier", "Taille des piles d'objets (×)", 1, 0, 1000, "2 = deux fois plus d'objets par case.");
            b.Bool("AllowThirdPersonPlayer", "Vue à la troisième personne autorisée", true);
            b.Bool("ServerCrosshair", "Viseur affiché", true);
            b.Bool("ShowMapPlayerLocation", "Sa propre position visible sur la carte", true);
            b.Bool("AllowFlyerCarryPvE", "Les volants peuvent porter des créatures en PvE", false);
            b.Num("AutoSavePeriodMinutes", "Sauvegarde automatique toutes les (minutes)", 15, 1, 1440);
            b.In("game", GM);
            b.Num("BabyMatureSpeedMultiplier", "Vitesse de croissance des bébés (×)", 1, 0, 10000, "Plus haut = les bébés deviennent adultes plus vite.");
            b.Num("EggHatchSpeedMultiplier", "Vitesse d'éclosion des œufs (×)", 1, 0, 10000, "Plus haut = éclosion plus rapide.");
            b.Num("MatingIntervalMultiplier", "Attente entre deux accouplements (×)", 1, 0, 1000, "Plus bas = on peut refaire des bébés plus vite.");
            b.Bool("bAllowFlyerSpeedLeveling", "On peut monter la vitesse des volants", false);
            b.In("gus", "MessageOfTheDay");
            b.Text("Message", "Message d'accueil", "", "Affiché aux joueurs à la connexion. \\n pour aller à la ligne.");
            b.Int("Duration", "Durée du message d'accueil (secondes)", 20, 1, 600);
            b.In("arg");
            b.Bool("NoBattlEye", "Sans l'anti-triche BattlEye", false, "Plus simple entre amis : les joueurs n'ont pas besoin de BattlEye.").Arg("-NoBattlEye");

            // ------------------------------------------------------------------ Joueurs
            b.Cat("Joueurs");
            b.In("gus", "ServerSettings");
            b.Num("PlayerDamageMultiplier", "Dégâts des joueurs (×)", 1, 0, 1000);
            b.Num("PlayerResistanceMultiplier", "Dégâts reçus par les joueurs (×)", 1, 0, 1000, "Plus bas = les joueurs encaissent mieux.");
            b.Num("PlayerCharacterHealthRecoveryMultiplier", "Récupération de vie des joueurs (×)", 1, 0, 1000);
            b.Num("PlayerCharacterFoodDrainMultiplier", "Faim des joueurs (×)", 1, 0, 1000, "Plus bas = on a faim moins vite.");
            b.Num("PlayerCharacterWaterDrainMultiplier", "Soif des joueurs (×)", 1, 0, 1000, "Plus bas = on a soif moins vite.");
            b.Num("PlayerCharacterStaminaDrainMultiplier", "Fatigue des joueurs (endurance) (×)", 1, 0, 1000, "Plus bas = l'endurance baisse moins vite.");
            b.Num("OxygenSwimSpeedStatMultiplier", "Vitesse de nage gagnée par point d'oxygène (×)", 1, 0, 100);
            b.Bool("AllowFlyingStaminaRecovery", "L'endurance revient debout sur un volant", false);
            b.Bool("ServerHardcore", "Mode hardcore (retour au niveau 1 à la mort)", false);
            b.Bool("PreventSpawnAnimations", "Pas d'animation de réveil à la réapparition", false);
            b.Bool("PreventDiseases", "Pas de maladies", false);
            b.Bool("NonPermanentDiseases", "Les maladies partent à la mort", false);
            b.In("game", GM);
            b.Num("MaxFallSpeedMultiplier", "Vitesse de chute avant dégâts (×)", 1, 0, 100, "Plus haut = on peut tomber de plus haut sans se blesser.");
            b.Num("HairGrowthSpeedMultiplier", "Pousse des cheveux et de la barbe (×)", 1, 0, 100, "0 = ne poussent pas.");
            b.Num("PoopIntervalMultiplier", "Envie d'aller aux toilettes (×)", 1, 0, 100, "Plus haut = moins souvent.");
            b.Bool("bUseCorpseLocator", "Rayon vert au-dessus de son cadavre", true);
            b.Num("BaseTemperatureMultiplier", "Température de la carte (×)", 1, 0, 10, "Plus bas = plus froid, plus haut = plus chaud.");

            // ------------------------------------------------------------------ Expérience et progression
            b.Cat("Expérience et progression");
            b.In("game", GM);
            b.Num("KillXPMultiplier", "Expérience des combats (×)", 1, 0, 1000);
            b.Num("HarvestXPMultiplier", "Expérience de la récolte (×)", 1, 0, 1000);
            b.Num("CraftXPMultiplier", "Expérience de la fabrication (×)", 1, 0, 1000);
            b.Num("GenericXPMultiplier", "Expérience gagnée avec le temps (×)", 1, 0, 1000);
            b.Num("SpecialXPMultiplier", "Expérience des actions spéciales (×)", 1, 0, 1000, "Notes d'exploration, événements…");
            b.Bool("bAllowUnlimitedRespecs", "Potion d'oubli (Mindwipe) utilisable sans limite", false);
            b.Bool("bAutoUnlockAllEngrams", "Tous les plans (engrammes) débloqués d'office", false);
            b.Bool("bOnlyAllowSpecifiedEngrams", "Cacher les plans qui ne sont pas listés dans Game.ini", false, "Ne sert que si tu as écrit des OverrideEngramEntries dans Game.ini.");
            b.Num("CraftingSkillBonusMultiplier", "Bonus de la compétence de fabrication (×)", 1, 0, 100);
            b.Bool("bUseSingleplayerSettings", "Équilibrage « solo » (élevage, apprivoisement plus rapides)", false, "Règle plein de multiplicateurs comme en partie solo.");

            // ------------------------------------------------------------------ Récolte, artisanat et objets
            b.Cat("Récolte et objets");
            b.In("gus", "ServerSettings");
            b.Num("HarvestHealthMultiplier", "Solidité des arbres et rochers (×)", 1, 0, 1000, "Plus haut = on récolte plus longtemps sur le même arbre.");
            b.Num("ResourcesRespawnPeriodMultiplier", "Délai de repousse des ressources (×)", 1, 0, 100, "Plus bas = les ressources repoussent plus vite.");
            b.Num("StructurePreventResourceRadiusMultiplier", "Distance sans repousse autour des constructions, bis (×)", 1, 0, 10, "Se multiplie avec le réglage du même nom plus bas.");
            b.Bool("ClampResourceHarvestDamage", "Limiter les dégâts des créatures sur les ressources", false);
            b.Bool("UseOptimizedHarvestingHealth", "Récolte optimisée (serveur plus fluide avec gros multiplicateurs)", false, "Donne moins d'objets rares.");
            b.Bool("ClampItemStats", "Limiter les stats des objets", false, "Les limites se règlent dans Game.ini (ItemStatClamps).");
            b.Bool("ClampItemSpoilingTimes", "Limiter la durée de conservation au maximum de l'objet", false);
            b.In("game", GM);
            b.Num("PlayerHarvestingDamageMultiplier", "Efficacité de récolte des joueurs (×)", 1, 0, 1000);
            b.Num("DinoHarvestingDamageMultiplier", "Efficacité de récolte des créatures", 3.2, 0, 1000, "3,2 = normal.");
            b.Num("ResourceNoReplenishRadiusPlayers", "Distance sans repousse autour des joueurs (×)", 1, 0, 10, "Plus bas = les ressources repoussent plus près des joueurs.");
            b.Num("ResourceNoReplenishRadiusStructures", "Distance sans repousse autour des constructions (×)", 1, 0, 10, "Plus bas = les ressources repoussent plus près des bases.");
            b.Num("GlobalSpoilingTimeMultiplier", "Durée de conservation de la nourriture (×)", 1, 0, 1000, "Plus haut = pourrit moins vite.");
            b.Num("GlobalItemDecompositionTimeMultiplier", "Durée avant disparition des objets au sol (×)", 1, 0, 1000);
            b.Num("GlobalCorpseDecompositionTimeMultiplier", "Durée avant disparition des cadavres (×)", 1, 0, 1000);
            b.Num("UseCorpseLifeSpanMultiplier", "Durée de vie des cadavres et sacs (×)", 1, 0, 1000);
            b.Num("CropGrowthSpeedMultiplier", "Vitesse de pousse des cultures (×)", 1, 0, 1000);
            b.Num("CropDecaySpeedMultiplier", "Vitesse à laquelle les cultures pourrissent (×)", 1, 0, 1000);
            b.Num("FuelConsumptionIntervalMultiplier", "Durée d'un carburant (×)", 1, 0, 1000, "Plus haut = le carburant dure plus longtemps.");
            b.Num("GlobalPoweredBatteryDurabilityDecreasePerSecond", "Usure des batteries par seconde", 3, 0, 100);
            b.Bool("bAllowCustomRecipes", "Recettes personnalisées autorisées", true);
            b.Num("CustomRecipeEffectivenessMultiplier", "Efficacité des recettes personnalisées (×)", 1, 0, 100);
            b.Num("CustomRecipeSkillMultiplier", "Effet de la compétence sur les recettes (×)", 1, 0, 100);
            b.Int("LimitNonPlayerDroppedItemsCount", "Objets au sol au maximum dans une zone", 0, 0, 100000, "0 = pas de limite (soulage le serveur).");
            b.Int("LimitNonPlayerDroppedItemsRange", "Taille de cette zone", 0, 0, 1000000, "En unités du jeu.");

            // ------------------------------------------------------------------ Butin
            b.Cat("Butin et caisses");
            b.In("game", GM);
            b.Num("SupplyCrateLootQualityMultiplier", "Qualité du butin des caisses (×)", 1, 1, 5, "De 1 à 5.");
            b.Num("FishingLootQualityMultiplier", "Qualité du butin de pêche (×)", 1, 1, 5, "De 1 à 5.");
            b.Bool("bDisableLootCrates", "Pas de caisses de butin", false);
            b.In("gus", "ServerSettings");
            b.Bool("RandomSupplyCratePoints", "Caisses à des endroits au hasard", false, "Peut rendre des artefacts inaccessibles sur Ragnarok.");
            b.Bool("AllowCrateSpawnsOnTopOfStructures", "Les caisses peuvent tomber sur les constructions", false);
            b.Bool("PvEAllowStructuresAtSupplyDrops", "Construire près des points de caisses en PvE", false);

            // ------------------------------------------------------------------ Créatures sauvages
            b.Cat("Créatures sauvages");
            b.In("gus", "ServerSettings");
            b.Num("DinoDamageMultiplier", "Dégâts des créatures sauvages (×)", 1, 0, 1000);
            b.Num("DinoResistanceMultiplier", "Dégâts reçus par les créatures sauvages (×)", 1, 0, 1000, "Plus bas = plus résistantes.");
            b.Num("DinoCountMultiplier", "Nombre de créatures sauvages (×)", 1, 0, 100);
            b.Num("DinoCharacterFoodDrainMultiplier", "Faim des créatures (×)", 1, 0, 1000, "Vaut pour toutes les créatures.");
            b.Num("DinoCharacterStaminaDrainMultiplier", "Fatigue des créatures (endurance) (×)", 1, 0, 1000);
            b.Num("DinoCharacterHealthRecoveryMultiplier", "Récupération de vie des créatures (×)", 1, 0, 1000);
            b.Num("ServerAutoForceRespawnWildDinosInterval", "Renouveler les créatures sauvages au redémarrage après (secondes)", 0, 0, 10000000, "0 = jamais.");
            b.In("game", GM);
            b.Num("WildDinoCharacterFoodDrainMultiplier", "Faim des créatures sauvages (×)", 1, 0, 1000);
            b.Num("WildDinoTorporDrainMultiplier", "Réveil des créatures sauvages assommées (×)", 1, 0, 1000, "Plus bas = restent endormies plus longtemps.");
            b.In("arg");
            b.Bool("ForceRespawnDinos", "Renouveler toutes les créatures sauvages au démarrage", false).Arg("-ForceRespawnDinos");
            b.Bool("NoDinos", "Aucune créature sauvage", false).Arg("-NoDinos");
            b.Bool("ForceAllowCaveFlyers", "Volants autorisés dans les grottes", false).Arg("-ForceAllowCaveFlyers");

            // ------------------------------------------------------------------ Créatures apprivoisées
            b.Cat("Créatures apprivoisées");
            b.In("gus", "ServerSettings");
            b.Num("TamedDinoDamageMultiplier", "Dégâts des créatures apprivoisées (×)", 1, 0, 1000);
            b.Num("TamedDinoResistanceMultiplier", "Dégâts reçus par les créatures apprivoisées (×)", 1, 0, 1000, "Plus bas = plus résistantes.");
            b.Int("MaxTamedDinos", "Créatures apprivoisées au maximum (serveur)", 5000, 0, 100000);
            b.Int("MaxPersonalTamedDinos", "Créatures apprivoisées au maximum par tribu", 0, 0, 100000, "0 = pas de limite.");
            b.Num("RaidDinoCharacterFoodDrainMultiplier", "Faim des créatures de raid (Titanosaure…) (×)", 1, 0, 1000);
            b.Bool("AllowRaidDinoFeeding", "On peut nourrir les créatures de raid (apprivoisement définitif)", false);
            b.Bool("EnableCryopodNerf", "Mal du cryopod (créature affaiblie à la sortie)", false);
            b.Bool("EnableCryoSicknessPVE", "Mal du cryopod aussi en PvE", false);
            b.Int("CryopodNerfDuration", "Durée du mal du cryopod (secondes)", 0, 0, 3600, "Les officiels utilisent 10.");
            b.Num("CryopodNerfDamageMult", "Dégâts infligés pendant le mal du cryopod (×)", 0.01, 0, 1);
            b.Num("CryopodNerfIncomingDamageMultPercent", "Dégâts reçus en plus pendant le mal du cryopod", 0, 0, 10, "0,25 = +25 %.");
            b.In("game", GM);
            b.Num("TamedDinoCharacterFoodDrainMultiplier", "Faim des créatures apprivoisées (×)", 1, 0, 1000);
            b.Num("TamedDinoTorporDrainMultiplier", "Réveil des créatures apprivoisées assommées (×)", 1, 0, 1000);
            b.Num("PassiveTameIntervalMultiplier", "Fréquence des demandes d'apprivoisement passif (×)", 1, 0, 100, "Plus bas = plus souvent.");
            b.Bool("bDisableDinoTaming", "Apprivoisement interdit", false);
            b.Bool("bDisableDinoRiding", "Monter les créatures interdit", false);
            b.Bool("bAllowUnclaimDinos", "On peut abandonner ses créatures", true);
            b.Bool("bUseDinoLevelUpAnimations", "Animation quand une créature monte de niveau", true);
            b.Bool("bUseTameLimitForStructuresOnly", "Limite de créatures comptée seulement pour les selles plateformes", false);
            b.Int("DestroyTamesOverLevelClamp", "Supprimer au démarrage les créatures au-dessus du niveau", 0, 0, 10000, "0 = jamais. Les officiels utilisent 450.");
            b.Num("DinoTurretDamageMultiplier", "Dégâts des tourelles sur les créatures (×)", 1, 0, 1000);
            b.In("arg");
            b.Bool("UseTameEffectivenessClamp", "Efficacité d'apprivoisement limitée à 100 %", false).Arg("-UseTameEffectivenessClamp");

            // ------------------------------------------------------------------ Élevage et bébés
            b.Cat("Élevage et bébés");
            b.In("game", GM);
            b.Num("MatingSpeedMultiplier", "Vitesse d'accouplement (×)", 1, 0, 1000);
            b.Num("LayEggIntervalMultiplier", "Attente entre deux pontes (×)", 1, 0, 1000, "Plus bas = pondent plus souvent.");
            b.Num("BabyFoodConsumptionSpeedMultiplier", "Appétit des bébés (×)", 1, 0, 1000, "Plus bas = mangent moins.");
            b.Num("BabyImprintAmountMultiplier", "Empreinte gagnée par câlin (×)", 1, 0, 1000);
            b.Num("BabyImprintingStatScaleMultiplier", "Bonus de stats donné par l'empreinte (×)", 1, 0, 100, "0 = l'empreinte ne donne rien.");
            b.Num("BabyCuddleIntervalMultiplier", "Attente entre deux câlins (×)", 1, 0, 1000, "Plus bas = câlins plus fréquents.");
            b.Num("BabyCuddleGracePeriodMultiplier", "Délai de grâce après un câlin manqué (×)", 1, 0, 1000);
            b.Num("BabyCuddleLoseImprintQualitySpeedMultiplier", "Perte d'empreinte après un câlin manqué (×)", 1, 0, 1000);
            b.Bool("bDisableDinoBreeding", "Élevage interdit", false);
            b.In("gus", "ServerSettings");
            b.Bool("AllowAnyoneBabyImprintCuddle", "Tout le monde peut câliner les bébés (pas que l'empreinteur)", false);
            b.Bool("DisableImprintDinoBuff", "Pas de bonus pour le cavalier empreinté", false);
            b.Bool("PreventMateBoost", "Pas de bonus d'accouplement (créatures côte à côte)", false);

            // ------------------------------------------------------------------ Constructions
            b.Cat("Constructions");
            b.In("gus", "ServerSettings");
            b.Num("StructureDamageMultiplier", "Dégâts des constructions (pièges, tourelles…) (×)", 1, 0, 1000);
            b.Num("StructureResistanceMultiplier", "Dégâts reçus par les constructions (×)", 1, 0, 1000, "Plus bas = plus solides.");
            b.Int("TheMaxStructuresInRange", "Constructions au maximum dans une zone", 10500, 0, 1000000);
            b.Bool("IgnoreLimitMaxStructuresInRangeTypeFlag", "Pas de limite de 150 décorations (drapeaux, panneaux…)", false);
            b.Int("MaxStructuresInSmallRadius", "Constructions au maximum autour du joueur", 0, 0, 100000, "0 = pas de limite. Les officiels utilisent 40.");
            b.Num("RadiusStructuresInSmallRadius", "Taille de cette zone autour du joueur", 0, 0, 100000, "En unités du jeu. Les officiels utilisent 225.");
            b.Num("PerPlatformMaxStructuresMultiplier", "Constructions max sur les selles plateformes (×)", 1, 0, 100);
            b.Num("PlatformSaddleBuildAreaBoundsMultiplier", "Zone de construction des selles plateformes (×)", 1, 0, 100);
            b.Int("MaxPlatformSaddleStructureLimit", "Selles plateformes et radeaux au maximum", 75, 0, 10000);
            b.Int("PersonalTamedDinosSaddleStructureCost", "Places de créature prises par une selle plateforme", 0, 0, 100);
            b.Int("MaxGateFrameOnSaddles", "Portails au maximum sur une selle plateforme", 0, 0, 100);
            b.Bool("OverrideStructurePlatformPrevention", "Tourelles autorisées sur les selles plateformes", false);
            b.Bool("AllowCaveBuildingPvE", "Construire dans les grottes en PvE", false);
            b.Bool("AllowCaveBuildingPvP", "Construire dans les grottes en PvP", true);
            b.Bool("EnableExtraStructurePreventionVolumes", "Construction interdite dans les zones riches (ex. volcan)", false);
            b.Bool("ForceAllStructureLocking", "Constructions verrouillées par défaut", false);
            b.Bool("PreventOutOfTribePinCodeUse", "Codes PIN réservés à la tribu", false);
            b.Bool("AlwaysAllowStructurePickup", "Ramasser ses constructions à tout moment", false);
            b.Num("StructurePickupTimeAfterPlacement", "Délai pour ramasser une construction posée (secondes)", 30, 0, 3600);
            b.Num("StructurePickupHoldDuration", "Temps d'appui pour ramasser (secondes)", 0.5, 0, 10, "0 = instantané.");
            b.Bool("AllowIntegratedSPlusStructures", "Constructions S+ intégrées au jeu (Tek, portes géantes…)", true, "À couper si tu préfères le mod S+ à la place.");
            b.Bool("DestroyUnconnectedWaterPipes", "Détruire les tuyaux reliés à rien après deux jours", false);
            b.In("game", GM);
            b.Bool("bDisableStructurePlacementCollision", "Constructions dans le décor autorisées (sans collision)", false);
            b.Bool("bIgnoreStructuresPreventionVolumes", "Construire dans les zones normalement interdites", false);
            b.Bool("bAllowPlatformSaddleMultiFloors", "Plusieurs étages sur les selles plateformes", false);
            b.Bool("bFlyerPlatformAllowUnalignedDinoBasing", "Créatures de toutes tribus sur les plateformes volantes", false);
            b.Int("StructureDamageRepairCooldown", "Délai avant réparation après des dégâts (secondes)", 180, 0, 86400, "0 = réparation immédiate.");
            b.Bool("bPassiveDefensesDamageRiderlessDinos", "Les pieux blessent les créatures sans cavalier", false);
            b.Bool("bLimitTurretsInRange", "Limiter le nombre de tourelles dans une zone", true);
            b.Int("LimitTurretsNum", "Tourelles au maximum dans la zone", 100, 0, 10000);
            b.Num("LimitTurretsRange", "Taille de la zone des tourelles", 10000, 0, 1000000, "En unités du jeu (100 = 1 mètre).");
            b.Bool("bHardLimitTurretsInRange", "Limite stricte des tourelles (aussi les anciennes)", false);
            b.In("arg");
            b.Bool("structurememopts", "Constructions plus légères en mémoire", false, "À éviter avec des mods de construction : peut casser leurs points d'accroche.").Arg("-structurememopts");
            b.Bool("UseStructureStasisGrid", "Grandes bases mieux gérées (grille de mise en veille)", false, "Aide le serveur sur les grosses bases avec beaucoup de joueurs.").Arg("-UseStructureStasisGrid");

            // ------------------------------------------------------------------ Usure et décomposition
            b.Cat("Usure et abandon");
            b.In("gus", "ServerSettings");
            b.Bool("DisableStructureDecayPvE", "Les constructions ne s'abîment pas avec le temps (PvE)", false);
            b.Num("PvEStructureDecayPeriodMultiplier", "Durée avant abandon des constructions en PvE (×)", 1, 0, 1000, "Plus haut = tiennent plus longtemps sans passage.");
            b.Bool("DisableDinoDecayPvE", "Les créatures ne s'abandonnent pas avec le temps (PvE)", false);
            b.Num("PvEDinoDecayPeriodMultiplier", "Durée avant abandon des créatures en PvE (×)", 1, 0, 1000);
            b.Bool("PvPStructureDecay", "Les constructions s'abîment en PvP", false);
            b.Bool("PvPDinoDecay", "Les créatures s'abandonnent en PvP", false);
            b.Bool("AutoDestroyDecayedDinos", "Supprimer les créatures abandonnées au démarrage", false);
            b.Num("AutoDestroyOldStructuresMultiplier", "Délai de destruction des vieilles constructions (×)", 0, 0, 1000, "Il faut aussi « Détruire les vieilles constructions » plus bas.");
            b.Bool("OnlyAutoDestroyCoreStructures", "Ne détruire que les fondations et murs", false);
            b.Bool("OnlyDecayUnsnappedCoreStructures", "Seules les fondations isolées s'abîment", false);
            b.Bool("FastDecayUnsnappedCoreStructures", "Les fondations isolées disparaissent vite", false);
            b.In("game", GM);
            b.Int("FastDecayInterval", "Délai de disparition rapide (secondes)", 43200, 0, 10000000, "43200 = 12 heures.");
            b.In("arg");
            b.Bool("AutoDestroyStructures", "Détruire les vieilles constructions abandonnées", false).Arg("-AutoDestroyStructures");

            // ------------------------------------------------------------------ PvP et raids
            b.Cat("PvP et raids");
            b.In("gus", "ServerSettings");
            b.Bool("PreventOfflinePvP", "Protection des bases hors ligne (pas de raid quand la tribu dort)", false);
            b.Num("PreventOfflinePvPInterval", "Délai avant la protection hors ligne (secondes)", 0, 0, 86400);
            b.Bool("AllowMultipleAttachedC4", "Plusieurs C4 sur une même créature", false);
            b.Bool("EnablePvPGamma", "Commande « gamma » autorisée en PvP", false);
            b.Bool("DisablePvEGamma", "Commande « gamma » interdite en PvE", false);
            b.In("game", GM);
            b.Bool("bDisableFriendlyFire", "Pas de tirs amis (PvP)", false);
            b.Bool("bPvEDisableFriendlyFire", "Pas de tirs amis (PvE)", false);
            b.Num("PvPZoneStructureDamageMultiplier", "Dégâts aux constructions dans les grottes en PvP (×)", 6, 0, 1000);
            b.Bool("bIncreasePvPRespawnInterval", "Réapparition plus longue après des morts en PvP", true);
            b.Num("IncreasePvPRespawnIntervalBaseAmount", "Temps de réapparition ajouté (secondes)", 60, 0, 3600);
            b.Num("IncreasePvPRespawnIntervalCheckPeriod", "Période de comptage des morts (secondes)", 300, 0, 86400);
            b.Num("IncreasePvPRespawnIntervalMultiplier", "Allongement à chaque mort (×)", 2, 0, 100);
            b.Num("PreventOfflinePvPConnectionInvincibleInterval", "Invincibilité à la connexion (secondes)", 5, 0, 600);
            b.Bool("bPvEAllowTribeWar", "Guerres de tribus permises en PvE", true);
            b.Bool("bPvEAllowTribeWarCancel", "Une guerre de tribus peut être annulée", false);
            b.Bool("bAutoPvETimer", "PvE à heures fixes (sur un serveur PvP)", false);
            b.Bool("bAutoPvEUseSystemTime", "Heures du PvE prises sur l'horloge du PC", false, "Sinon, sur l'heure du jeu.");
            b.Int("AutoPvEStartTimeSeconds", "Début du PvE (secondes depuis minuit)", 0, 0, 86400, "Ex. 72000 = 20 h.");
            b.Int("AutoPvEStopTimeSeconds", "Fin du PvE (secondes depuis minuit)", 0, 0, 86400);
            b.In("arg");
            b.Bool("DisableRailgunPVP", "Fusil à rail Tek interdit en PvP", false).Arg("-DisableRailgunPVP");

            // ------------------------------------------------------------------ Tribus et alliances
            b.Cat("Tribus et alliances");
            b.In("game", GM);
            b.Int("MaxNumberOfPlayersInTribe", "Joueurs au maximum par tribu", 0, 0, 1000, "0 = pas de limite.");
            b.Int("MaxAlliancesPerTribe", "Alliances au maximum par tribu", 0, 0, 1000, "N'est écrit que si tu le changes. Sans réglage, pas de limite.");
            b.Int("MaxTribesPerAlliance", "Tribus au maximum par alliance", 0, 0, 1000, "N'est écrit que si tu le changes. Sans réglage, pas de limite.");
            b.Int("MaxTribeLogs", "Lignes du journal de tribu", 400, 0, 100000);
            b.Num("TribeSlotReuseCooldown", "Délai avant de réutiliser une place de tribu (secondes)", 0, 0, 10000000);
            b.In("gus", "ServerSettings");
            b.Bool("PreventTribeAlliances", "Alliances interdites", false);
            b.Num("TribeNameChangeCooldown", "Délai entre deux changements de nom de tribu (minutes)", 15, 0, 100000);
            b.Bool("TribeMergeAllowed", "Fusion de tribus autorisée", true);
            b.Num("TribeMergeCooldown", "Délai entre deux fusions (secondes)", 0, 0, 10000000);
            b.Bool("TribeLogDestroyedEnemyStructures", "Le journal note les constructions ennemies détruites", false);
            b.Bool("AllowHideDamageSourceFromLogs", "Cacher l'auteur des dégâts dans le journal", true);
            b.In("arg");
            b.Bool("webalarm", "Alertes web de tribu (alarme déclenchée, bébé né)", false).Arg("-webalarm");

            // ------------------------------------------------------------------ Monde et temps
            b.Cat("Monde et temps");
            b.In("gus", "ServerSettings");
            b.Num("DayTimeSpeedScale", "Vitesse du jour (×)", 1, 0, 100, "Plus bas = journée plus longue.");
            b.Num("NightTimeSpeedScale", "Vitesse de la nuit (×)", 1, 0, 100, "Plus haut = nuit plus courte.");
            b.Bool("DisableWeatherFog", "Pas de brouillard", false);
            b.Bool("ShowFloatingDamageText", "Chiffres de dégâts affichés (style RPG)", false);
            b.Bool("AllowHitMarkers", "Marqueurs de touche à distance", true);
            b.Bool("ServerForceNoHUD", "Pas d'infos à l'écran sur les créatures sauvages", false);
            b.In("game", GM);
            b.Bool("bShowCreativeMode", "Bouton « mode créatif » dans le menu pause", false);
            b.In("arg");
            b.Choice("ActiveEvent", "Événement saisonnier", "", "Seul Winter Wonderland marche encore en entier. Les autres donnent surtout leurs couleurs aux créatures.",
                "|Réglage normal du jeu", "None|Aucun événement", "WinterWonderland|Noël (Winter Wonderland)", "FearEvolved|Halloween (Fear Evolved)",
                "Easter|Pâques", "Summer|Été (Summer Bash)", "TurkeyTrial|Thanksgiving (Turkey Trial)", "vday|Saint-Valentin", "PAX|PAX Party").Arg("-ActiveEvent={v}");

            // ------------------------------------------------------------------ Cartes et contenus d'extensions
            b.Cat("Contenus spéciaux");
            b.In("gus", "ServerSettings");
            b.Bool("AllowTekSuitPowersInGenesis", "Pouvoirs de l'armure Tek sur Genesis 1", false);
            b.Bool("UseFjordurTraversalBuff", "Téléportation entre biomes sur Fjordur", false, "En gardant la touche R appuyée.");
            b.Int("MaxHexagonsPerCharacter", "Hexagones au maximum par personnage", 2000000000, 0, 2000000000, "Les officiels utilisent 2500000.");
            b.Bool("FreezeReaperPregnancy", "Grossesse du Reaper mise en pause", false);
            b.In("game", GM);
            b.Num("BaseHexagonRewardMultiplier", "Hexagones gagnés en mission (×)", 1, 0, 1000);
            b.Num("HexagonCostMultiplier", "Prix de la boutique à hexagones (×)", 1, 0, 1000);
            b.Bool("bDisableHexagonStore", "Pas de boutique à hexagones", false);
            b.Bool("bHexStoreAllowOnlyEngramTradeOption", "Boutique à hexagones : seulement les plans", false);
            b.Bool("bDisableGenesisMissions", "Pas de missions sur Genesis", false);
            b.Bool("bGenesisUseStructuresPreventionVolumes", "Construction interdite dans les zones de mission (Genesis 1)", false);
            b.Bool("bDisableDefaultMapItemSets", "Pas d'armure Tek offerte à l'arrivée (Genesis 2)", false);
            b.Bool("bDisableWorldBuffs", "Pas d'effets mondiaux des missions (Genesis 2)", false);
            b.Bool("bEnableWorldBuffScaling", "Effets mondiaux calculés sur les réglages du serveur (Genesis 2)", false);
            b.Num("WorldBuffScalingEfficacy", "Force de ce calcul (×)", 1, 0, 100, "Demande le réglage du dessus.");
            b.Num("AdjustableMutagenSpawnDelayMultiplier", "Attente entre deux apparitions de mutagène (×)", 1, 0, 1000, "Genesis 2. Normal : toutes les 8 heures.");
            b.In("gus", "Ragnarok");
            b.Bool("EnableVolcano", "Ragnarok : le volcan entre en éruption", true);
            b.Num("VolcanoIntensity", "Ragnarok : douceur des éruptions", 1, 0, 100, "Plus bas = éruptions plus violentes. Conseillé : 1.");
            b.Int("VolcanoInterval", "Ragnarok : attente entre deux éruptions (secondes)", 0, 0, 10000000, "0 = au hasard entre 5000 et 15000 secondes.");
            b.Bool("AllowMultipleTamedUnicorns", "Ragnarok : plusieurs licornes apprivoisées", false, "Sinon, une seule licorne existe à la fois sur la carte.");
            b.Int("UnicornSpawnInterval", "Ragnarok : retour d'une licorne sauvage après (heures)", 24, 0, 10000);
            b.In("arg");
            b.Int("MinimumTimeBetweenInventoryRetrieval", "Fjordhawk : attente entre deux récupérations d'inventaire (secondes)", 3600, 0, 1000000).Arg("-MinimumTimeBetweenInventoryRetrieval={v}");

            // ------------------------------------------------------------------ Transferts et cluster
            b.Cat("Transferts entre serveurs");
            b.In("gus", "ServerSettings");
            b.Bool("PreventUploadSurvivors", "Envoi des personnages interdit", false);
            b.Bool("PreventUploadItems", "Envoi des objets interdit", false);
            b.Bool("PreventUploadDinos", "Envoi des créatures interdit", false);
            b.Bool("PreventDownloadSurvivors", "Récupération des personnages interdite", false);
            b.Bool("PreventDownloadItems", "Récupération des objets interdite", false);
            b.Bool("PreventDownloadDinos", "Récupération des créatures interdite", false);
            b.Bool("noTributeDownloads", "Aucune récupération depuis l'obélisque", false);
            b.Bool("CrossARKAllowForeignDinoDownloads", "Créatures d'autres cartes acceptées sur Aberration", false);
            b.Num("MinimumDinoReuploadInterval", "Délai entre deux envois d'une créature (secondes)", 0, 0, 10000000);
            b.Int("TributeItemExpirationSeconds", "Durée de garde des objets envoyés (secondes)", 86400, 0, 100000000, "86400 = 1 jour.");
            b.Int("TributeDinoExpirationSeconds", "Durée de garde des créatures envoyées (secondes)", 86400, 0, 100000000);
            b.Int("TributeCharacterExpirationSeconds", "Durée de garde des personnages envoyés (secondes)", 0, 0, 100000000, "0 = sans limite.");
            b.Int("MaxTributeItems", "Places pour les objets envoyés", 50, 50, 10000, "Trop haut peut abîmer les données du cluster.");
            b.Int("MaxTributeDinos", "Places pour les créatures envoyées", 20, 20, 10000, "Trop haut peut abîmer les données du cluster.");
            b.Int("MaxTributeCharacters", "Places pour les personnages envoyés", 10, 10, 10000);
            b.In("arg");
            b.Text("clusterid", "Nom du groupe de serveurs (cluster)", "", "Même nom sur tes serveurs Ark pour passer de l'un à l'autre.").Arg("-clusterid={v}");
            b.Text("ClusterDirOverride", "Dossier partagé du cluster", "", "Le même dossier pour tous les serveurs du groupe.").Arg("-ClusterDirOverride={v}");
            b.Bool("NoTransferFromFiltering", "Refuser les transferts venant d'hors du cluster", false).Arg("-NoTransferFromFiltering");
            b.Bool("DisableCustomFoldersInTributeInventories", "Pas de dossiers dans l'inventaire de l'obélisque", false).Arg("-DisableCustomFoldersInTributeInventories");

            // ------------------------------------------------------------------ Serveur et administration
            b.Cat("Serveur et administration");
            b.In("gus", "ServerSettings");
            b.Bool("AdminLogging", "Commandes d'admin affichées dans le chat", false);
            b.Bool("globalVoiceChat", "Chat vocal entendu partout", false);
            b.Bool("ProximityChat", "Chat écrit seulement entre joueurs proches", false);
            b.Bool("DontAlwaysNotifyPlayerJoined", "Pas d'annonce quand un joueur arrive", false);
            b.Bool("AlwaysNotifyPlayerLeft", "Annonce quand un joueur part", false);
            b.Num("KickIdlePlayersPeriod", "Expulser les joueurs inactifs après (secondes)", 3600, 60, 1000000, "Il faut aussi « Expulser les inactifs » plus bas.");
            b.Num("EnableAFKKickPlayerCountPercent", "N'expulser les inactifs que si le serveur est rempli à", 0, 0, 1, "Part des places prises. 0,8 = à partir de 80 %. 0 = toujours.");
            b.Bool("AllowSharedConnections", "Joueurs en partage familial Steam acceptés", false);
            b.Text("SpectatorPassword", "Mot de passe spectateur", "", "Pour regarder sans être admin : commande requestspectator suivie du mot de passe.");
            b.Bool("bFilterChat", "Filtrer les gros mots dans le chat", false);
            b.Bool("bFilterCharacterNames", "Filtrer les noms de personnages", false);
            b.Bool("bFilterTribeNames", "Filtrer les noms de tribus", false);
            b.Bool("LogChatMessages", "Garder le chat dans des fichiers", false, "Dans ShooterGame\\Saved\\Logs\\ChatLogs.");
            b.Int("ChatLogMaxAgeInDays", "Jours de chat gardés", 5, -1, 3650, "-1 = pour toujours.");
            b.Num("RCONServerGameLogBuffer", "Lignes du journal envoyées par RCON", 600, 0, 100000);
            b.In("arg");
            b.Bool("insecure", "Sans l'anti-triche de Steam (VAC)", false).Arg("-insecure");
            b.Bool("crossplay", "Joueurs Epic Games acceptés (jeu croisé)", false, "Il faut aussi donner l'adresse IP publique juste en dessous.").Arg("-crossplay");
            b.Text("PublicIPForEpic", "Adresse IP publique pour les joueurs Epic", "", "L'adresse Internet de ta box.").Arg("-PublicIPForEpic={v}");
            b.Bool("epiconly", "Seulement les joueurs Epic Games", false).Arg("-epiconly");
            b.Bool("UseVivox", "Chat vocal Vivox (celui des joueurs Epic)", false).Arg("-UseVivox");
            b.Bool("EnableIdlePlayerKick", "Expulser les joueurs inactifs", false).Arg("-EnableIdlePlayerKick");
            b.Bool("exclusivejoin", "Liste blanche (seuls les joueurs autorisés entrent)", false, "Liste : ShooterGame\\Binaries\\Win64\\PlayersExclusiveJoinList.txt.").Arg("-exclusivejoin");
            b.Bool("servergamelog", "Journal d'administration du serveur", false, "Écrit dans ShooterGame\\Saved\\Logs et lisible par RCON (getgamelog).").Arg("-servergamelog");
            b.Bool("servergamelogincludetribelogs", "Journaux de tribus dans le journal du serveur", false).Arg("-servergamelogincludetribelogs");
            b.Bool("ServerRCONOutputTribeLogs", "Journaux de tribus envoyés par RCON", false, "Demande le réglage du dessus.").Arg("-ServerRCONOutputTribeLogs");
            b.Bool("NotifyAdminCommandsInChat", "Commandes d'admin montrées aux seuls admins dans le chat", false).Arg("-NotifyAdminCommandsInChat");
            b.Bool("ServerAllowAnsel", "Photos NVIDIA Ansel autorisées", false).Arg("-ServerAllowAnsel");
            b.Bool("noantispeedhack", "Sans la détection de triche de vitesse", false).Arg("-noantispeedhack");
            b.Num("speedhackbias", "Tolérance de la détection de vitesse", 1, 0, 100, "Peut donner des retours en arrière aux joueurs qui ont une mauvaise connexion.").Arg("-speedhackbias={v}");
            b.Bool("noundermeshchecking", "Sans la protection contre les joueurs passés sous la carte", false).Arg("-noundermeshchecking");
            b.Bool("noundermeshkilling", "Sous la carte : téléporter sans tuer", false).Arg("-noundermeshkilling");
            b.Bool("UseItemDupeCheck", "Protection en plus contre la duplication d'objets", false, "Peut gêner certains mods.").Arg("-UseItemDupeCheck");
            b.Bool("SecureSendArKPayload", "Protection des envois de créatures", false, "Peut gêner certains mods.").Arg("-SecureSendArKPayload");
            b.Bool("UseSecureSpawnRules", "Protection en plus sur l'apparition d'objets et de créatures", false, "Coupée par défaut : a déjà fait planter des serveurs.").Arg("-UseSecureSpawnRules");
            b.Bool("nocombineclientmoves", "Sans l'optimisation des déplacements des joueurs", false, "À laisser éteint : l'optimisation aide le serveur.").Arg("-nocombineclientmoves");
            b.Bool("StasisKeepControllers", "Garder l'IA des créatures en mémoire (plus de RAM)", false).Arg("-StasisKeepControllers");
            b.Bool("NoHangDetection", "Ne pas couper un démarrage très long (plus de 45 minutes)", false, "Pour les très grosses sauvegardes ou les PC lents.").Arg("-NoHangDetection");
            b.Int("MaxNumOfSaveBackups", "Sauvegardes de secours gardées", 20, 1, 1000).Arg("-MaxNumOfSaveBackups={v}");
            b.Text("culture", "Langue du serveur", "", "Ex. fr, en, de.").Arg("-culture={v}");
        }
    }
}
