namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // Palworld : ligne OptionSettings=(…) de PalWorldSettings.ini.
        // Sources : docs.palworldgame.com (Configuration), valeurs par défaut de DefaultPalWorldSettings.ini (1.0).
        static void Game_palworld(SetBuilder b)
        {
            b.DeclareFile("pal", "pal", "Pal\\Saved\\Config\\WindowsServer\\PalWorldSettings.ini");

            // ------------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.Old("ServerDescription");
            b.Old("ExpRate");
            b.Old("PalCaptureRate");
            b.Old("DeathPenalty");
            b.Old("bEnableInvaderEnemy");
            b.Old("DayTimeSpeedRate");
            b.Old("NightTimeSpeedRate");
            b.In("pal");
            b.Num("PalSpawnNumRate", "Nombre de Pals sauvages (×)", 1, 0.5, 3, "Plus haut = plus de Pals dans la nature, mais le serveur rame davantage.");
            b.Num("WorkSpeedRate", "Vitesse de travail des Pals (×)", 1, 0, 100, "1 = normal, 2 = deux fois plus vite.");
            b.Num("CollectionDropRate", "Ressources récoltées (×)", 1, 0, 100, "Arbres, rochers, minerais : plus haut = plus de matériaux.");
            b.Num("EnemyDropItemRate", "Butin des ennemis (×)", 1, 0, 100);
            b.Num("PalEggDefaultHatchingTime", "Temps d'éclosion d'un énorme œuf (heures)", 72, 0, 240, "0 = éclosion immédiate. Les autres œufs sont plus courts.");
            b.Bool("bIsPvP", "PvP activé", false);
            b.Bool("bHardcore", "Mode hardcore (pas de réapparition)", false, "Un personnage mort ne revient pas.");
            b.Bool("bEnableFastTravel", "Voyage rapide autorisé", true);

            // ------------------------------------------------------------------ Joueurs
            b.Cat("Joueurs");
            b.Num("PlayerDamageRateAttack", "Dégâts infligés par les joueurs (×)", 1, 0.1, 100);
            b.Num("PlayerDamageRateDefense", "Dégâts subis par les joueurs (×)", 1, 0.1, 100, "Plus bas = les joueurs encaissent mieux.");
            b.Num("PlayerStomachDecreaceRate", "Vitesse de la faim des joueurs (×)", 1, 0, 100, "0 = jamais faim.");
            b.Num("PlayerStaminaDecreaceRate", "Consommation d'endurance des joueurs (×)", 1, 0, 100);
            b.Num("PlayerAutoHPRegeneRate", "Régénération de vie des joueurs (×)", 1, 0, 100);
            b.Num("PlayerAutoHpRegeneRateInSleep", "Régénération de vie en dormant (×)", 1, 0, 100);
            b.Num("ItemWeightRate", "Poids des objets (×)", 1, 0, 100, "Plus bas = on porte plus.");
            b.Bool("bAllowEnhanceStat_Health", "Points de niveau possibles en Vie", true);
            b.Bool("bAllowEnhanceStat_Attack", "Points de niveau possibles en Attaque", true);
            b.Bool("bAllowEnhanceStat_Stamina", "Points de niveau possibles en Endurance", true);
            b.Bool("bAllowEnhanceStat_Weight", "Points de niveau possibles en Poids portable", true);
            b.Bool("bAllowEnhanceStat_WorkSpeed", "Points de niveau possibles en Vitesse de travail", true);
            b.Num("BlockRespawnTime", "Attente avant de réapparaître (secondes)", 5, 0, 3600);
            b.Num("RespawnPenaltyDurationThreshold", "Survie qui déclenche la pénalité de réapparition (secondes)", 0, 0, 86400, "0 = pas de pénalité.");
            b.Num("RespawnPenaltyTimeScale", "Pénalité sur l'attente de réapparition (×)", 2, 1, 100);
            b.Bool("bCharacterRecreateInHardcore", "Recréer son personnage après une mort en hardcore", false);
            b.Bool("bIsStartLocationSelectByMap", "Choix du point de départ sur la carte", true);
            b.Bool("bExistPlayerAfterLogout", "Le personnage reste endormi dans le monde après déconnexion", false);
            b.Bool("bEnableAimAssistPad", "Aide à la visée à la manette", true);
            b.Bool("bEnableAimAssistKeyboard", "Aide à la visée au clavier-souris", false);

            // ------------------------------------------------------------------ Pals
            b.Cat("Pals");
            b.Num("PalDamageRateAttack", "Dégâts infligés par les Pals (×)", 1, 0.1, 100);
            b.Num("PalDamageRateDefense", "Dégâts subis par les Pals (×)", 1, 0.1, 100, "Plus bas = les Pals encaissent mieux.");
            b.Num("PalStomachDecreaceRate", "Vitesse de la faim des Pals (×)", 1, 0, 100);
            b.Num("PalStaminaDecreaceRate", "Consommation d'endurance des Pals (×)", 1, 0, 100);
            b.Num("PalAutoHPRegeneRate", "Régénération de vie des Pals (×)", 1, 0, 100);
            b.Num("PalAutoHpRegeneRateInSleep", "Régénération des Pals rangés dans la Palbox (×)", 1, 0, 100);
            b.Num("MonsterFarmActionSpeedRate", "Production du ranch (×)", 1, 0, 100, "Objets produits par les Pals au ranch.");
            b.Bool("EnablePredatorBossPal", "Pals prédateurs (boss errants) activés", true);
            b.Choice("RandomizerType", "Pals sauvages mélangés au hasard", "None", "Change quels Pals apparaissent où.",
                "None|Non", "Region|Par région", "All|Partout");
            b.Text("RandomizerSeed", "Graine du mélange des Pals", "", "Même graine = même mélange. Vide = au hasard.");
            b.Bool("bIsRandomizerPalLevelRandom", "Niveau des Pals mélangés complètement au hasard", false, "Sinon le niveau suit la zone.");
            b.Bool("bAllowGlobalPalboxExport", "Envoyer des Pals vers la Palbox globale", true, "Pour échanger des Pals entre mondes.");
            b.Bool("bAllowGlobalPalboxImport", "Récupérer des Pals depuis la Palbox globale", false);

            // ------------------------------------------------------------------ Récolte et objets
            b.Cat("Récolte et objets");
            b.Num("CollectionObjectHpRate", "Solidité des arbres et rochers (×)", 1, 0.1, 100, "Plus bas = ils cassent plus vite.");
            b.Num("CollectionObjectRespawnSpeedRate", "Délai de repousse des ressources (×)", 1, 0, 100, "Plus bas = les ressources reviennent plus vite.");
            b.Num("EquipmentDurabilityDamageRate", "Usure de l'équipement (×)", 1, 0, 100, "0 = l'équipement ne s'use pas.");
            b.Num("ItemCorruptionMultiplier", "Vitesse de pourrissement des objets (×)", 1, 0, 100, "0 = la nourriture ne pourrit pas.");
            b.Num("FishingDifficultyRate", "Difficulté de la pêche", 1, 0.1, 1, "Entre 0,1 (facile) et 1 (normal).");
            b.Int("DropItemMaxNum", "Objets posés au sol au maximum", 3000, 0, 100000);
            b.Num("DropItemAliveMaxHours", "Durée de vie des objets au sol (heures)", 1, 0, 1000);
            b.Int("SupplyDropSpan", "Intervalle entre les largages et météorites (minutes)", 180, 1, 10000);
            b.Bool("bActiveUNKO", "Les Pals font leurs besoins", false);
            b.Int("DropItemMaxNum_UNKO", "Crottes de Pals au sol au maximum", 100, 0, 10000);

            // ------------------------------------------------------------------ Bases et constructions
            b.Cat("Bases et constructions");
            b.Num("BuildObjectHpRate", "Solidité des constructions (×)", 1, 0.1, 100);
            b.Num("BuildObjectDamageRate", "Dégâts subis par les constructions (×)", 1, 0, 100, "0 = constructions indestructibles.");
            b.Num("BuildObjectDeteriorationDamageRate", "Usure des constructions avec le temps (×)", 1, 0, 100, "0 = pas d'usure.");
            b.Int("BaseCampMaxNum", "Bases au maximum sur le serveur", 128, 1, 10000);
            b.Int("BaseCampMaxNumInGuild", "Bases au maximum par guilde", 4, 1, 10, "Plus haut = plus de charge pour le serveur.");
            b.Int("BaseCampWorkerMaxNum", "Pals au travail au maximum par base", 15, 1, 50, "Plus haut = plus de charge pour le serveur.");
            b.Int("MaxBuildingLimitNum", "Constructions au maximum par joueur", 0, 0, 1000000, "0 = pas de limite.");
            b.Bool("bBuildAreaLimit", "Interdit de construire près des points de voyage", false);
            b.Bool("bAllowEnemyCampSpawnNearBaseCamp", "Camps ennemis possibles près des bases", false);
            b.Bool("bInvisibleOtherGuildBaseCampAreaFX", "Cacher les limites des bases des autres guildes", false);
            b.Bool("bEnableBuildingPlayerUIdDisplay", "Afficher l'auteur de chaque construction", false);

            // ------------------------------------------------------------------ Guildes
            b.Cat("Guildes");
            b.Int("GuildPlayerMaxNum", "Joueurs au maximum par guilde", 20, 1, 100);
            b.Int("GuildRejoinCooldownMinutes", "Attente pour rejoindre une guilde après l'avoir quittée (minutes)", 0, 0, 100000);
            b.Bool("bAutoResetGuildNoOnlinePlayers", "Effacer les guildes inactives", false, "Bases et Pals supprimés si personne de la guilde ne se connecte.");
            b.Num("AutoResetGuildTimeNoOnlinePlayers", "Inactivité avant effacement d'une guilde (heures)", 72, 1, 10000);
            b.Bool("bEnableNonLoginPenalty", "Pénalité pour les joueurs longtemps absents", true, "Les Pals de la base perdent de la santé mentale pendant l'absence.");

            // ------------------------------------------------------------------ PvP
            b.Cat("PvP");
            b.Bool("bEnablePlayerToPlayerDamage", "Les joueurs peuvent se blesser entre eux", false);
            b.Bool("bEnableFriendlyFire", "Tir ami (dans la même guilde)", false);
            b.Bool("bCanPickupOtherGuildDeathPenaltyDrop", "Ramasser le butin de mort des autres guildes", false);
            b.Bool("bEnableDefenseOtherGuildPlayer", "Les Pals de base défendent contre les autres guildes", false);
            b.Bool("bAdditionalDropItemWhenPlayerKillingInPvPMode", "Objet spécial lâché quand un joueur est tué en PvP", false);
            b.Text("AdditionalDropItemWhenPlayerKillingInPvPMode", "Identifiant de cet objet spécial", "PlayerDropItem");
            b.Int("AdditionalDropItemNumWhenPlayerKillingInPvPMode", "Quantité de cet objet spécial", 1, 0, 1000);
            b.Bool("bDisplayPvPItemNumOnWorldMap_BaseCamp", "Carte : objets PvP de chaque base", false);
            b.Bool("bDisplayPvPItemNumOnWorldMap_Player", "Carte : position des joueurs et leurs objets PvP", false);

            // ------------------------------------------------------------------ Monde
            b.Cat("Monde et déplacements");
            b.Bool("bEnableFastTravelOnlyBaseCamp", "Voyage rapide seulement entre les bases", false);

            // ------------------------------------------------------------------ Chat et communication
            b.Cat("Chat et communication");
            b.Bool("bShowPlayerList", "Liste des joueurs dans le menu Échap", false);
            b.Bool("bIsShowJoinLeftMessage", "Annoncer les arrivées et départs", true);
            b.Int("ChatPostLimitPerMinute", "Messages de chat au maximum par minute", 30, 1, 1000);
            b.Bool("bEnableVoiceChat", "Chat vocal de proximité", false);
            b.Num("VoiceChatMaxVolumeDistance", "Distance où la voix reste à plein volume", 3000, 0, 100000, "En centimètres du jeu.");
            b.Num("VoiceChatZeroVolumeDistance", "Distance où la voix ne s'entend plus", 15000, 0, 100000, "En centimètres du jeu.");

            // ------------------------------------------------------------------ Serveur et performances
            b.Cat("Serveur et performances");
            b.Num("AutoSaveSpan", "Intervalle des sauvegardes auto (secondes)", 30, 1, 3600);
            b.Bool("bIsUseBackupSaveData", "Copies de secours du monde", true, "Demande un peu plus au disque.");
            b.Choice("LogFormatType", "Format du journal", "Text", null, "Text|Texte", "Json|JSON");
            b.Text("Region", "Région affichée", "", null);
            b.Bool("bAllowClientMod", "Accepter les joueurs qui ont des mods", true);
            b.Text("BanListURL", "Adresse de la liste de bannis", "https://api.palworldgame.com/api/banlist.txt", "Liste officielle de Pocketpair par défaut.");
            b.Bool("RESTAPIEnabled", "API REST activée", false, "Pour des outils d'administration. À ne pas ouvrir sur Internet.");
            b.Int("RESTAPIPort", "Port de l'API REST", 8212, 1, 65535);
            b.Num("ServerReplicatePawnCullDistance", "Distance d'affichage des Pals autour des joueurs", 15000, 5000, 15000, "En centimètres du jeu. Plus bas = serveur plus léger.");
            b.Num("ItemContainerForceMarkDirtyInterval", "Rafraîchissement des coffres ouverts (secondes)", 1, 0.1, 60);
            b.Int("PhysicsActiveDropItemMaxNum", "Objets au sol avec physique au maximum", -1, -1, 100000, "-1 = pas de limite.");
        }
    }
}
