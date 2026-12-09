namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // V Rising : save-data\Settings\ServerHostSettings.json et ServerGameSettings.json (le jeu accepte un fichier
        // qui ne contient que les valeurs changées). Sources : instructions officielles Stunlock (GitHub, 1.1.x-pc)
        // et tableau des réglages de partie 1.1.8. Énumérations écrites en texte, sauf GameDifficulty et les durées
        // des incursions, que le fichier d'origine stocke en nombres.
        static void Game_vrising(SetBuilder b)
        {
            b.DeclareFile("host", "json", "save-data\\Settings\\ServerHostSettings.json");
            b.DeclareFile("game", "json", "save-data\\Settings\\ServerGameSettings.json");

            // ------------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.Old("GameModeType");
            b.Old("ClanSize");
            b.Old("Description");
            b.Old("ListOnSteam");
            b.In("game");
            b.Choice("GameDifficulty", "Difficulté des boss", "1", "Change les attaques des boss V Blood.",
                "0|Détendue", "1|Normale", "2|Brutale");
            b.Choice("CastleDamageMode", "Les châteaux des autres peuvent être abîmés", "Always", "Seulement en PvP.",
                "Never|Jamais", "Always|Toujours", "TimeRestricted|Aux horaires choisis");
            b.Choice("PlayerDamageMode", "Les joueurs peuvent se blesser", "Always", "Seulement en PvP.",
                "Always|Toujours", "TimeRestricted|Aux horaires choisis");
            b.Num("MaterialYieldModifier_Global", "Ressources récoltées (×)", 1, 0.25, 3, "Arbres, rochers, filons.");
            b.Num("DropTableModifier_General", "Butin trouvé (×)", 1, 0.25, 3);
            b.Num("InventoryStacksModifier", "Taille des piles dans l'inventaire (×)", 1, 0.25, 3);
            b.Num("CraftRateModifier", "Vitesse de fabrication (×)", 1, 0.25, 6);
            b.Num("RefinementRateModifier", "Vitesse de raffinage (×)", 1, 0.25, 6, "Fonderies, scieries, etc.");
            b.Num("BuildCostModifier", "Coût des constructions (×)", 1, 0, 3, "0 = gratuit.");
            b.Num("BloodDrainModifier", "Perte de sang avec le temps (×)", 1, 0, 3);
            b.Num("SunDamageModifier", "Dégâts du soleil (×)", 1, 0, 3);

            // ------------------------------------------------------------------ Vampires
            b.Cat("Vampires");
            b.In("game", "VampireStatModifiers");
            b.Num("MaxHealthModifier", "Vie des vampires (×)", 1, 0.01, 10);
            b.Num("PhysicalPowerModifier", "Puissance physique des vampires (×)", 1, 0.01, 10);
            b.Num("SpellPowerModifier", "Puissance des sorts des vampires (×)", 1, 0.01, 10);
            b.Num("ResourcePowerModifier", "Vitesse de récolte des vampires (×)", 1, 0.01, 10, "Vitesse à laquelle on abat arbres et rochers.");
            b.Num("DamageReceivedModifier", "Dégâts subis par les vampires (×)", 1, 0, 10);
            b.Num("ReviveCancelDelay", "Délai avant de pouvoir annuler une réanimation (secondes)", 5, 0, 60);
            b.In("game");
            b.Num("GarlicAreaStrengthModifier", "Effet de l'ail (×)", 1, 0, 3);
            b.Num("HolyAreaStrengthModifier", "Effet des zones sacrées (×)", 1, 0, 3);
            b.Num("SilverStrengthModifier", "Effet de l'argent porté sur soi (×)", 1, 0, 3);
            b.Num("PvPVampireRespawnModifier", "Attente de réapparition après une mort en PvP (×)", 1, 0, 3);
            b.Bool("AllWaypointsUnlocked", "Tous les points de téléportation débloqués", false);
            b.Bool("TeleportBoundItems", "Certains objets empêchent la téléportation", true, "Minerais, lingots, etc. comme dans le jeu normal.");
            b.Bool("BatBoundItems", "Certains objets empêchent de se changer en chauve-souris", false);
            b.Bool("BatBoundShards", "Les éclats empêchent de se changer en chauve-souris", false);

            // ------------------------------------------------------------------ Nouveaux joueurs
            b.Cat("Départ des nouveaux joueurs");
            b.Int("StartingProgressionLevel", "Niveau de progression au départ", 0, 0, 255);

            // ------------------------------------------------------------------ Équipement et mort
            b.Cat("Équipement et mort");
            b.Bool("BloodBoundEquipment", "On garde son équipement à la mort", true);
            b.Num("DurabilityDrainModifier", "Usure de l'équipement (×)", 1, 0, 3, "0 = l'équipement ne s'use pas.");
            b.Num("Death_DurabilityFactorLoss", "Usure de l'équipement à chaque mort", 0.125, 0, 1, "0,125 = 12,5 % de la solidité.");
            b.Num("Death_DurabilityLossFactorAsResources", "Part de cette usure lâchée en ressources", 1, 0, 1);
            b.Num("SoulShard_DurabilityLossRate", "Usure des éclats d'âme (×)", 1, 0, 3);
            b.Choice("RelicSpawnType", "Éclats d'âme des boss", "Unique", null,
                "Unique|Un seul exemplaire de chaque", "Plentiful|Sans limite d'exemplaires");
            b.In("game", "EquipmentStatModifiers_Global");
            b.Num("MaxHealthModifier", "Vie donnée par l'équipement (×)", 1, 0.01, 10);
            b.Num("PhysicalPowerModifier", "Puissance physique donnée par l'équipement (×)", 1, 0.01, 10);
            b.Num("SpellPowerModifier", "Puissance des sorts donnée par l'équipement (×)", 1, 0.01, 10);
            b.Num("ResourceYieldModifier", "Récolte donnée par l'équipement (×)", 1, 0.01, 10);
            b.Num("SiegePowerModifier", "Puissance de siège donnée par l'équipement (×)", 1, 0.01, 10);

            // ------------------------------------------------------------------ Récolte et artisanat
            b.Cat("Récolte et artisanat");
            b.In("game");
            b.Num("BloodEssenceYieldModifier", "Essence de sang gagnée (×)", 1, 0.25, 3);
            b.Num("DropTableModifier_Missions", "Butin des missions de serviteurs (×)", 1, 0.25, 3);
            b.Num("DropTableModifier_StygianShards", "Éclats stygiens des incursions (×)", 1, 0.25, 3);
            b.Num("RecipeCostModifier", "Coût de fabrication (×)", 1, 0, 3);
            b.Num("RefinementCostModifier", "Coût du raffinage (×)", 1, 0, 3);
            b.Num("ResearchCostModifier", "Coût des recherches (×)", 1, 0, 3);
            b.Num("RepairCostModifier", "Coût des réparations (×)", 1, 0, 3);
            b.Num("DismantleResourceModifier", "Ressources rendues au démontage", 0.75, 0, 1, "0,75 = 75 % rendus.");
            b.Num("ServantConvertRateModifier", "Vitesse de conversion des serviteurs (×)", 1, 0.25, 6);

            // ------------------------------------------------------------------ Monstres et boss
            b.Cat("Monstres et boss");
            b.In("game", "UnitStatModifiers_Global");
            b.Num("MaxHealthModifier", "Vie des monstres (×)", 1, 0.01, 10, "Hors boss V Blood.");
            b.Num("PowerModifier", "Puissance des monstres (×)", 1, 0.01, 10, "Hors boss V Blood.");
            b.Int("LevelIncrease", "Niveaux en plus pour les monstres", 0, 0, 100);
            b.In("game", "UnitStatModifiers_VBlood");
            b.Num("MaxHealthModifier", "Vie des boss V Blood (×)", 1, 0.01, 10);
            b.Num("PowerModifier", "Puissance des boss V Blood (×)", 1, 0.01, 10);
            b.Int("LevelIncrease", "Niveaux en plus pour les boss V Blood", 0, 0, 100);

            // ------------------------------------------------------------------ Château
            b.Cat("Château");
            b.In("game");
            b.Num("CastleDecayRateModifier", "Vitesse de délabrement d'un château sans sang (×)", 1, 0, 3);
            b.Num("CastleBloodEssenceDrainModifier", "Consommation d'essence de sang du cœur (×)", 1, 0, 3);
            b.Bool("CastleRelocationEnabled", "Déménager son château autorisé", true);
            b.Num("CastleRelocationCooldown", "Attente entre deux déménagements (secondes)", 10800, 0, 2592000, "10800 = 3 heures.");
            b.In("game", "CastleStatModifiers_Global");
            b.Int("CastleLimit", "Châteaux au maximum", 2, 0, 255);
            b.Choice("CastleHeartLimitType", "Limite de châteaux comptée", "User", null,
                "User|Par joueur", "Clan|Par clan");
            b.Num("TickPeriod", "Rafraîchissement du délabrement (secondes)", 5, 0.1, 600);
            b.Int("SafetyBoxLimit", "Coffres de vampire au maximum", 1, 0, 255);
            b.Int("EyeStructuresLimit", "Yeux du crépuscule au maximum", 1, 0, 255);
            b.Int("TombLimit", "Tombes au maximum", 12, 0, 255);
            b.Int("VerminNestLimit", "Nids de vermine au maximum", 4, 0, 255);
            b.Int("PrisonCellLimit", "Cellules de prison au maximum", 16, 0, 255);
            b.Int("NetherGateLimit", "Portails du Néant au maximum", 1, 0, 255);
            b.Int("ThroneOfDarknessLimit", "Trônes des ténèbres au maximum", 1, 0, 255);

            // ------------------------------------------------------------------ PvP et raids
            b.Cat("PvP et raids");
            b.In("game");
            b.Choice("CastleHeartDamageMode", "Cœurs de château des autres", "CanBeDestroyedByPlayers", null,
                "CanBeDestroyedOnlyWhenDecaying|Détruits seulement s'ils se délabrent", "CanBeDestroyedByPlayers|Peuvent être détruits",
                "CanBeSeizedOrDestroyedByPlayers|Peuvent être pris ou détruits");
            b.Choice("PvPProtectionMode", "Protection PvP des nouveaux joueurs", "Medium", null,
                "Disabled|Aucune", "VeryShort|15 minutes", "Short|30 minutes", "Medium|1 heure", "Long|2 heures");
            b.Choice("DeathContainerPermission", "Qui peut fouiller le corps d'un joueur mort", "Anyone", null,
                "Anyone|Tout le monde", "ClanMembers|Son clan", "OnlySelf|Lui seul");
            b.Bool("CanLootEnemyContainers", "Piller les coffres des châteaux ennemis", true);
            b.Choice("SiegeWeaponHealth", "Vie des golems de siège", "Normal", null,
                "VeryLow|750", "Low|1000", "Normal|1250 (normal)", "High|1750", "VeryHigh|2500",
                "MegaHigh|3250", "UltraHigh|4000", "CrazyHigh|5000", "Max|7500");
            b.Bool("AnnounceSiegeWeaponSpawn", "Annoncer l'arrivée d'un golem de siège", true);
            b.Bool("ShowSiegeWeaponMapIcon", "Golems de siège visibles sur la carte", false);
            b.Bool("FreeCastleRaid", "Raid de château gratuit", false);
            b.Bool("FreeCastleClaim", "Prise de château gratuite", false);
            b.Bool("FreeCastleDestroy", "Destruction de château gratuite", false);
            b.Num("CastleSiegeTimer", "Durée de l'état « assiégé » après une brèche (secondes)", 420, 60, 1800);
            b.Num("CastleUnderAttackTimer", "Durée de l'état « attaqué » (secondes)", 60, 0, 60);
            b.Num("CastleRaidTimer", "Durée sans défenses après un raid du cœur (secondes)", 600, 60, 3600);
            b.Num("CastleRaidProtectionTime", "Protection après un raid (secondes)", 1800, 0, 604800);
            b.Num("CastleExposedFreeClaimTimer", "Temps pour prendre un château abandonné (secondes)", 300, 0, 3600);

            // ------------------------------------------------------------------ Horaires PvP
            b.Cat("Horaires PvP");
            b.In("game", "PlayerInteractionSettings");
            b.Choice("TimeZone", "Fuseau horaire des horaires", "Local", "Utilisé quand les dégâts sont « aux horaires choisis ».",
                "Local|Celui du PC", "UTC|UTC", "PST|Pacifique (PST)", "EST|Est américain (EST)", "CET|Europe (CET)", "CST|Chine (CST)");
            b.In("game", "PlayerInteractionSettings.VSPlayerWeekdayTime");
            b.Int("StartHour", "Combats entre joueurs en semaine : début (heure)", 20, 0, 23);
            b.Int("EndHour", "Combats entre joueurs en semaine : fin (heure)", 22, 0, 23);
            b.In("game", "PlayerInteractionSettings.VSPlayerWeekendTime");
            b.Int("StartHour", "Combats entre joueurs le week-end : début (heure)", 20, 0, 23);
            b.Int("EndHour", "Combats entre joueurs le week-end : fin (heure)", 22, 0, 23);
            b.In("game", "PlayerInteractionSettings.VSCastleWeekdayTime");
            b.Int("StartHour", "Attaques de château en semaine : début (heure)", 20, 0, 23);
            b.Int("EndHour", "Attaques de château en semaine : fin (heure)", 22, 0, 23);
            b.In("game", "PlayerInteractionSettings.VSCastleWeekendTime");
            b.Int("StartHour", "Attaques de château le week-end : début (heure)", 20, 0, 23);
            b.Int("EndHour", "Attaques de château le week-end : fin (heure)", 22, 0, 23);

            // ------------------------------------------------------------------ Temps et lune de sang
            b.Cat("Temps et lune de sang");
            b.In("game", "GameTimeModifiers");
            b.Num("DayDurationInSeconds", "Durée d'un jour complet (secondes)", 1080, 60, 86400, "1080 = 18 minutes.");
            b.Int("DayStartHour", "Lever du soleil (heure du jeu)", 9, 0, 23);
            b.Int("DayEndHour", "Coucher du soleil (heure du jeu)", 17, 0, 23);
            b.Int("BloodMoonFrequency_Min", "Lune de sang : jours au minimum entre deux", 10, 1, 255);
            b.Int("BloodMoonFrequency_Max", "Lune de sang : jours au maximum entre deux", 18, 1, 255);
            b.Num("BloodMoonBuff", "Force du bonus de la lune de sang", 0.2, 0, 1);

            // ------------------------------------------------------------------ Marchands
            b.Cat("Marchands");
            b.In("game", "TraderModifiers");
            b.Num("StockModifier", "Stock des marchands (×)", 1, 0.25, 10);
            b.Num("PriceModifier", "Prix des marchands (×)", 1, 0.25, 10);
            b.Num("RestockTimerModifier", "Délai de réassort des marchands (×)", 1, 0.25, 10);

            // ------------------------------------------------------------------ Incursions
            b.Cat("Incursions (événements de guerre)");
            b.In("game", "WarEventGameSettings");
            b.Choice("Interval", "Temps entre deux incursions", "1", null,
                "0|30 minutes", "1|1 heure", "2|1 h 30", "3|2 heures", "4|4 heures", "5|8 heures", "6|12 heures", "7|24 heures");
            b.Choice("MajorDuration", "Durée des grandes incursions", "1", null,
                "0|15 minutes", "1|20 minutes", "2|25 minutes", "3|30 minutes", "4|35 minutes", "5|45 minutes", "6|1 heure", "7|2 heures");
            b.Choice("MinorDuration", "Durée des petites incursions", "1", null,
                "0|15 minutes", "1|20 minutes", "2|25 minutes", "3|30 minutes", "4|35 minutes", "5|45 minutes", "6|1 heure", "7|2 heures");
            b.In("game", "WarEventGameSettings.WeekdayTime");
            b.Int("StartHour", "Incursions en semaine : à partir de (heure)", 0, 0, 23);
            b.Int("EndHour", "Incursions en semaine : jusqu'à (heure)", 23, 0, 23);
            b.In("game", "WarEventGameSettings.WeekendTime");
            b.Int("StartHour", "Incursions le week-end : à partir de (heure)", 0, 0, 23);
            b.Int("EndHour", "Incursions le week-end : jusqu'à (heure)", 23, 0, 23);
            b.In("game", "WarEventGameSettings.ScalingPlayers1");
            b.Num("PointsModifier", "Incursion à 1 joueur : points (×)", 1, 0, 10);
            b.Num("DropModifier", "Incursion à 1 joueur : butin (×)", 1, 0, 10);
            b.In("game", "WarEventGameSettings.ScalingPlayers2");
            b.Num("PointsModifier", "Incursion à 2 joueurs : points (×)", 0.5, 0, 10);
            b.Num("DropModifier", "Incursion à 2 joueurs : butin (×)", 0.5, 0, 10);
            b.In("game", "WarEventGameSettings.ScalingPlayers3");
            b.Num("PointsModifier", "Incursion à 3 joueurs : points (×)", 0.25, 0, 10);
            b.Num("DropModifier", "Incursion à 3 joueurs : butin (×)", 0.25, 0, 10);
            b.In("game", "WarEventGameSettings.ScalingPlayers4");
            b.Num("PointsModifier", "Incursion à 4 joueurs : points (×)", 0.25, 0, 10);
            b.Num("DropModifier", "Incursion à 4 joueurs : butin (×)", 0.25, 0, 10);

            // ------------------------------------------------------------------ Inactivité et déconnexion
            b.Cat("Inactivité et déconnexion");
            b.In("game");
            b.Bool("InactivityKillEnabled", "Tuer les vampires des joueurs inactifs", true, "Libère la place des joueurs partis depuis longtemps.");
            b.Int("InactivityKillTimeMin", "Inactivité minimale avant d'être tué (secondes)", 3600, 0, 31536000, "3600 = 1 heure (joueurs de bas niveau).");
            b.Int("InactivityKillTimeMax", "Inactivité maximale avant d'être tué (secondes)", 604800, 0, 31536000, "604800 = 7 jours (joueurs de haut niveau).");
            b.Int("InactivityKillSafeTimeAddition", "Temps en plus si déconnecté au château (secondes)", 172800, 0, 31536000, "172800 = 2 jours.");
            b.Int("InactivityKillTimerMaxItemLevel", "Niveau d'équipement qui donne le délai maximal", 84, 0, 255);
            b.Bool("DisableDisconnectedDeadEnabled", "Retirer du monde les vampires morts déconnectés", true);
            b.Int("DisableDisconnectedDeadTimer", "Délai avant de les retirer (secondes)", 60, 0, 86400);
            b.Num("DisconnectedSunImmunityTime", "Immunité au soleil après déconnexion (secondes)", 300, 0, 3600);

            // ------------------------------------------------------------------ Chat
            b.Cat("Chat");
            b.Bool("AllowGlobalChat", "Chat global", true);

            // ------------------------------------------------------------------ Serveur (ServerHostSettings.json)
            b.Cat("Serveur et sauvegardes");
            b.In("host");
            b.Text("GameSettingsPreset", "Préréglage de partie", "",
                "Nom d'un fichier de VRisingServer_Data\\StreamingAssets\\GameSettingPresets (ex. StandardPvP). S'il est rempli, il remplace les réglages de partie de cette page.");
            b.Choice("GameDifficultyPreset", "Préréglage de difficulté", "", "S'il est choisi, il remplace la difficulté et la force des monstres de cette page.",
                "|Aucun", "Difficulty_Easy|Facile", "Difficulty_Normal|Normal", "Difficulty_Brutal|Brutal");
            b.Bool("ListOnEOS", "Visible dans la liste de serveurs du jeu (EOS)", false, "C'est la liste que le jeu affiche par défaut.");
            b.Bool("HideIPAddress", "Cacher l'adresse IP dans la liste", false, "Les joueurs passent alors par des relais.");
            b.Bool("Secure", "Protection anti-triche VAC", true);
            b.Bool("LanMode", "Mode réseau local uniquement", false, "Allumé, seuls les joueurs du même réseau peuvent entrer.");
            b.Int("MaxConnectedAdmins", "Places en plus réservées aux admins", 4, 0, 50);
            b.Int("ServerFps", "Images par seconde du serveur", 30, 10, 120, "Plus haut = plus fluide mais plus lourd.");
            b.Bool("LowerFPSWhenEmpty", "Ralentir le serveur quand il est vide", true, "Économise le processeur.");
            b.Int("AutoSaveCount", "Sauvegardes auto gardées", 20, 1, 1000);
            b.Int("AutoSaveInterval", "Intervalle des sauvegardes auto (secondes)", 120, 10, 86400);
            b.Bool("CompressSaveFiles", "Compresser les sauvegardes", true);
            b.Int("ResetDaysInterval", "Remise à zéro automatique tous les (jours)", 0, 0, 365, "0 = jamais. L'ancienne sauvegarde est gardée.");
            b.Choice("DayOfReset", "Jour de la remise à zéro", "Any", null,
                "Any|N'importe lequel", "Monday|Lundi", "Tuesday|Mardi", "Wednesday|Mercredi", "Thursday|Jeudi",
                "Friday|Vendredi", "Saturday|Samedi", "Sunday|Dimanche");
            b.Bool("AdminOnlyDebugEvents", "Événements de debug réservés aux admins", true);
            b.Bool("DisableDebugEvents", "Désactiver les événements de debug", false);
            b.In("host", "API");
            b.Bool("Enabled", "API web du serveur", false, "Pour des outils de statistiques. À ne pas ouvrir sur Internet.");
        }
    }
}
