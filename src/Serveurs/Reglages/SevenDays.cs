namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        /// <summary>7 Days to Die : propriétés de serverconfig.xml (copié en mydashboard_config.xml), version stable 3.x.
        /// Depuis la V3.0 (« Dead Hot Summer », juin 2026), 30 règles de jeu ont quitté serverconfig.xml pour le seul « SandboxCode »
        /// (GameDifficulty, BlockDamage*, XPMultiplier, DayNightLength, DayLightLength, BiomeProgression, StormFreq, DeathPenalty,
        /// DropOnDeath, DropOnQuit, JarRefund, EnemySpawnMode, EnemyDifficulty, ZombieFeralSense, ZombieMove*, ZombieFeralMove, ZombieBMMove,
        /// AISmellMode, BloodMoon*, LootAbundance, LootRespawnDays, AirDropFrequency, AirDropMarker, QuestProgressionDailyLimit) :
        /// le serveur les ignore sans rien dire, donc elles ne sont pas ici.</summary>
        static void Game_7dtd(SetBuilder b)
        {
            b.DeclareFile("xml", "xml7", "mydashboard_config.xml");

            b.Cat("Essentiel");
            b.Old("GameWorld");
            b.Old("WorldGenSeed");
            b.Old("WorldGenSize");
            b.Old("GameName");
            b.Old("ServerVisibility");
            b.In("xml");
            b.Text("SandboxCode", "Code des règles de jeu (SandboxCode)", "AAAJABJACJADJARFBNC",
                "Depuis la V3, difficulté, expérience, butin, hordes, vitesse des zombies… tiennent dans ce code. Crée-le dans le jeu (Nouvelle partie → Options du bac à sable) et colle-le ici.");
            b.Text("ServerDescription", "Description dans la liste des serveurs", "A 7 Days to Die server");
            b.Choice("PlayerKillingMode", "Joueurs contre joueurs (PvP)", "3", null,
                "0|Personne ne peut tuer un joueur", "1|Seulement ses alliés", "2|Seulement les inconnus", "3|Tout le monde");
            b.Int("LandClaimCount", "Blocs de terrain (Land Claim) par joueur", 5, 0, 100, "Nombre de zones protégées qu'un joueur peut poser.");
            b.Int("MaxSpawnedZombies", "Zombies sur la carte au maximum", 64, 1, 500, "Gros effet sur les performances du serveur.");
            b.Bool("ServerAllowCrossplay", "Crossplay (joueurs console)", false, "Demande l'anti-triche (EAC) allumé et 8 joueurs au plus.");
            b.Bool("EACEnabled", "Anti-triche EasyAntiCheat", true, "Éteint : les joueurs avec des mods côté client peuvent entrer, mais plus de crossplay.");
            b.Bool("BuildCreate", "Mode créatif (triche)", false, "Allumé : menu de création et objets gratuits pour tous.");

            b.Cat("Liste des serveurs");
            b.Text("ServerWebsiteURL", "Lien vers un site web", "", "Affiché (cliquable) dans la liste des serveurs.");
            b.Text("ServerLoginConfirmationText", "Message à accepter avant d'entrer", "", "Vide = pas de message. Ex. le règlement du serveur.");
            b.Choice("Region", "Région du serveur", "NorthAmericaEast", null,
                "NorthAmericaEast|Amérique du Nord (est)", "NorthAmericaWest|Amérique du Nord (ouest)", "CentralAmerica|Amérique centrale",
                "SouthAmerica|Amérique du Sud", "Europe|Europe", "Russia|Russie", "Asia|Asie", "MiddleEast|Moyen-Orient", "Africa|Afrique", "Oceania|Océanie");
            b.Text("Language", "Langue des joueurs", "English", "Nom de la langue en anglais, ex. French.");

            b.Cat("Places et accès");
            b.Int("ServerReservedSlots", "Places réservées", 0, 0, 64, "Places gardées pour les joueurs ayant le niveau de permission ci-dessous.");
            b.Int("ServerReservedSlotsPermission", "Permission pour les places réservées", 100, 0, 1000, "0 = admin le plus haut, 1000 = tout le monde.");
            b.Int("ServerAdminSlots", "Places en plus pour les admins", 0, 0, 64, "Les admins entrent même quand le serveur est plein.");
            b.Int("ServerAdminSlotsPermission", "Permission pour les places admin", 0, 0, 1000, "0 = admin le plus haut, 1000 = tout le monde.");
            b.Bool("PersistentPlayerProfiles", "Garder le même personnage d'une connexion à l'autre", false, "Allumé : chaque joueur revient toujours avec le dernier profil utilisé.");
            b.Bool("IgnoreEOSSanctions", "Ignorer les bannissements Epic (EOS)", false, "Allumé : les joueurs sanctionnés par Epic peuvent quand même entrer.");

            b.Cat("Joueurs et apparition");
            b.Int("PlayerSafeZoneLevel", "Zone sans zombies à l'apparition jusqu'au niveau", 5, 0, 300, "Un joueur de ce niveau ou moins apparaît dans une zone protégée.");
            b.Int("PlayerSafeZoneHours", "Durée de la zone sans zombies (heures du jeu)", 5, 0, 240);
            b.Int("BedrollDeadZoneSize", "Rayon sans zombies autour d'un sac de couchage (blocs)", 15, 0, 200);
            b.Int("BedrollExpiryTime", "Sac de couchage actif encore (jours réels sans connexion)", 45, 0, 3650);
            b.Choice("AllowSpawnNearFriend", "Réapparaître près d'un ami", "2", null,
                "0|Non", "1|Toujours", "2|Seulement si l'ami est en forêt");
            b.Choice("CameraRestrictionMode", "Vue de la caméra", "0", null,
                "0|Libre (1re et 3e personne)", "1|1re personne seulement", "2|3e personne seulement");
            b.Int("PartySharedKillRange", "Distance de partage de l'expérience en groupe (blocs)", 100, 0, 10000, "Les membres du groupe à cette distance gagnent l'expérience des ennemis tués.");

            b.Cat("Terrains protégés (Land Claim)");
            b.Int("LandClaimSize", "Taille d'une zone protégée (blocs)", 41, 1, 501);
            b.Int("LandClaimDeadZone", "Écart minimum entre deux zones (blocs)", 30, 0, 501, "Sauf entre amis.");
            b.Int("LandClaimExpiryTime", "Zone perdue après (jours réels hors ligne)", 7, 0, 3650);
            b.Choice("LandClaimDecayMode", "Affaiblissement de la protection hors ligne", "0", null,
                "0|Progressif (lent)", "1|Rapide (exponentiel)", "2|Aucun jusqu'à expiration");
            b.Int("LandClaimOnlineDurabilityModifier", "Solidité des blocs protégés, propriétaire en ligne (×)", 4, 0, 1000, "0 = indestructibles.");
            b.Int("LandClaimOfflineDurabilityModifier", "Solidité des blocs protégés, propriétaire hors ligne (×)", 4, 0, 1000, "0 = indestructibles.");
            b.Int("LandClaimOfflineDelay", "Délai avant la solidité « hors ligne » (minutes)", 0, 0, 10080, "Après la déconnexion du propriétaire.");

            b.Cat("Monde et performances");
            b.Int("MaxSpawnedAnimals", "Animaux sur la carte au maximum", 50, 0, 500);
            b.Int("ServerMaxAllowedViewDistance", "Distance de vue maximum des joueurs", 12, 6, 12, "Plus bas = serveur plus léger.");
            b.Int("MaxQueuedMeshLayers", "Morceaux de terrain générés en même temps", 1000, 100, 10000, "Plus haut = carte chargée plus vite, mais plus de mémoire.");
            b.Int("MaxUncoveredMapChunksPerPlayer", "Carte découverte au maximum par joueur (morceaux)", 131072, 0, 10000000, "131072 = 32 km².");
            b.Int("MaxChunkAge", "Les zones jamais revisitées se réinitialisent après (jours du jeu)", -1, -1, 10000, "-1 = jamais.");
            b.Int("SaveDataLimit", "Taille max d'une sauvegarde (Mo)", -1, -1, 1000000, "-1 = pas de limite.");
            b.Int("ServerMaxWorldTransferSpeedKiBs", "Vitesse d'envoi du monde aux nouveaux joueurs (Kio/s)", 512, 64, 1300, "Au-delà d'environ 1300, ça ne va plus plus vite.");
            b.Choice("ServerDisabledNetworkProtocols", "Protocoles réseau désactivés", "SteamNetworking", null,
                "SteamNetworking|Steam Networking (normal)", "|Aucun");

            b.Cat("Maillage dynamique (bâtiments vus de loin)");
            b.Bool("DynamicMeshEnabled", "Afficher de loin les constructions modifiées", true);
            b.Bool("DynamicMeshLandClaimOnly", "Seulement autour des terrains protégés", true);
            b.Int("DynamicMeshLandClaimBuffer", "Rayon autour des terrains protégés (morceaux)", 3, 0, 20);
            b.Int("DynamicMeshMaxItemCache", "Éléments traités en même temps", 3, 1, 50, "Plus haut = plus de mémoire.");

            b.Cat("Administration et Twitch");
            b.Choice("HideCommandExecutionLog", "Cacher les commandes admin dans le journal", "0", null,
                "0|Tout montrer", "1|Cacher sur Telnet et le panneau web", "2|Cacher aussi aux joueurs", "3|Tout cacher");
            b.Int("TelnetFailedLoginLimit", "Essais de mot de passe Telnet avant blocage", 10, 1, 100);
            b.Int("TelnetFailedLoginsBlocktime", "Durée du blocage Telnet (secondes)", 10, 1, 86400);
            b.Bool("EnableMapRendering", "Dessiner la carte pour le tableau de bord web", false, "Crée des images de la carte au fil de l'exploration.");
            b.Int("TwitchServerPermission", "Permission pour l'intégration Twitch", 90, 0, 1000, "0 = admin le plus haut, 1000 = tout le monde.");
            b.Bool("TwitchBloodMoonAllowed", "Actions Twitch pendant la horde", false);

        }
    }
}
