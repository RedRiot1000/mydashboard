namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // Project Zomboid, Build 42 (branche stable depuis la 42.20 de juillet 2026).
        // Noms, bornes et valeurs par défaut relevés dans le code du jeu (ServerOptions / SandboxOptions)
        // et dans le préréglage « Apocalypse » (media/lua/shared/Sandbox/Apocalypse.lua), celui qu'un serveur neuf utilise.
        static void Game_zomboid(SetBuilder b)
        {
            b.DeclareFile("ini", "kv", "Zomboid\\Server\\mydashboard.ini");
            b.DeclareFile("sandbox", "lua", "Zomboid\\Server\\mydashboard_SandboxVars.lua");

            // ================================================================ Essentiel
            b.Cat("Essentiel");
            b.Old("PVP");
            b.Old("PauseEmpty");
            b.Old("Public");
            b.Old("ServerWelcomeMessage");
            b.Old("Mods");
            b.Old("WorkshopItems");
            b.In("sandbox");
            b.Choice("Zombies", "Nombre de zombies", "4", "Sert surtout de préréglage : c'est le « Multiplicateur de population » (catégorie Population des zombies) que le jeu utilise vraiment.",
                "1|Démentiel", "2|Très élevé", "3|Élevé", "4|Normal", "5|Faible", "6|Aucun");
            b.In("sandbox", "ZombieLore");
            b.Choice("Speed", "Vitesse des zombies", "4", "Aléatoire = un mélange, réglé par le « % de sprinteurs ».",
                "1|Sprinteurs", "2|Marcheurs rapides", "3|Marcheurs lents", "4|Aléatoire");
            b.Choice("Transmission", "Comment l'infection se transmet", "1", null,
                "1|Sang et salive", "2|Salive seulement", "3|Tout le monde est déjà infecté", "4|Pas d'infection");
            b.In("sandbox");
            b.Choice("DayLength", "Durée d'une journée en jeu (temps réel)", "4", null,
                "1|15 minutes", "2|30 minutes", "3|1 heure", "4|1 heure 30", "5|2 heures", "6|3 heures", "7|4 heures", "8|5 heures",
                "9|6 heures", "10|7 heures", "11|8 heures", "12|9 heures", "13|10 heures", "14|11 heures", "15|12 heures", "16|13 heures",
                "17|14 heures", "18|15 heures", "19|16 heures", "20|17 heures", "21|18 heures", "22|19 heures", "23|20 heures",
                "24|21 heures", "25|22 heures", "26|23 heures", "27|Temps réel (24 heures)");
            b.In("sandbox", "MultiplierConfig");
            b.Num("Global", "Vitesse d'apprentissage des compétences (×)", 1, 0, 1000, "1 = normal, 2 = deux fois plus vite. Vaut pour toutes les compétences si « Même vitesse pour toutes » est allumé.");
            b.In("sandbox");
            b.Choice("WaterShut", "Coupure de l'eau courante", "2", "Délai après le début de la partie.",
                "1|Tout de suite", "2|Entre 0 et 30 jours", "3|Entre 0 et 2 mois", "4|Entre 0 et 6 mois", "5|Entre 0 et 1 an",
                "6|Entre 0 et 5 ans", "7|Entre 2 et 6 mois", "8|Entre 6 et 12 mois", "9|Jamais");
            b.Choice("ElecShut", "Coupure de l'électricité", "2", "Délai après le début de la partie.",
                "1|Tout de suite", "2|Entre 14 et 30 jours", "3|Entre 14 jours et 2 mois", "4|Entre 14 jours et 6 mois", "5|Entre 14 jours et 1 an",
                "6|Entre 14 jours et 5 ans", "7|Entre 2 et 6 mois", "8|Entre 6 et 12 mois", "9|Jamais");
            b.In("ini");
            b.Bool("Open", "Tout le monde peut entrer (sans liste blanche)", true, "Éteint : l'admin doit créer chaque compte à la main.");
            b.Bool("SleepAllowed", "Les joueurs peuvent dormir", false, "Le temps avance plus vite quand tout le monde dort.");
            b.Bool("PlayerSafehouse", "Les joueurs peuvent revendiquer une maison (abri)", false);
            b.Bool("Faction", "Les joueurs peuvent créer des factions", true);

            // ================================================================ Joueurs et connexion (servertest.ini)
            b.Cat("Joueurs et connexion");
            b.In("ini");
            b.Text("PublicDescription", "Description dans la liste des serveurs", "", "256 caractères au plus.");
            b.Bool("AllowCoop", "Écran partagé autorisé (coop sur un même PC)", true);
            b.Bool("SleepNeeded", "Les joueurs ont besoin de dormir", false, "Ignoré si le sommeil est interdit.");
            b.Num("FastForwardMultiplier", "Accélération du temps pendant le sommeil (×)", 40, 1, 100);
            b.Text("SpawnPoint", "Point d'apparition forcé (x,y,z)", "0,0,0", "Coordonnées prises sur map.projectzomboid.com. 0,0,0 = choix normal.");
            b.Text("SpawnItems", "Objets donnés aux nouveaux joueurs", "", "Séparés par des virgules, ex. Base.Axe,Base.Bag_BigHikingBag");
            b.Bool("PlayerRespawnWithSelf", "Réapparaître là où on est mort", false);
            b.Bool("PlayerRespawnWithOther", "Réapparaître près d'un joueur en écran partagé", false);
            b.Bool("DropOffWhiteListAfterDeath", "Compte supprimé à la mort", false, "Empêche de refaire un personnage sur un serveur fermé (liste blanche).");
            b.Bool("KnockedDownAllowed", "Les joueurs peuvent se faire tomber entre eux", false, "Encore en travaux dans le jeu : peut décaler les positions.");
            b.Bool("PlayerBumpPlayer", "Les joueurs se bousculent en se rentrant dedans", false);
            b.Bool("SneakModeHideFromOtherPlayers", "Accroupi = caché aux autres joueurs", true);
            b.Bool("DisplayUserName", "Pseudo affiché au-dessus des joueurs", true);
            b.Bool("ShowFirstAndLastName", "Nom et prénom du personnage affichés", false);
            b.Bool("MouseOverToSeeDisplayName", "Pseudo visible seulement au survol de la souris", true);
            b.Bool("HidePlayersBehindYou", "Joueurs hors de vue cachés (comme les zombies)", true);
            b.Bool("UsernameDisguises", "Les déguisements masquent le pseudo", false);
            b.Bool("HideDisguisedUserName", "Pseudo caché pour les joueurs déguisés", false);
            b.Choice("MapRemotePlayerVisibility", "Autres joueurs visibles sur la carte", "1", null,
                "1|Personne", "2|Amis", "3|Amis et joueurs proches", "4|Tout le monde");
            b.Bool("ShowCoordinates", "Coordonnées affichées à l'écran", false);
            b.Bool("SteamScoreboard", "Pseudos et avatars Steam dans la liste des joueurs", false);
            b.Bool("DisableScoreboard", "Liste des joueurs désactivée", false);
            b.Bool("HideAdminsInPlayerList", "Admins cachés dans la liste des joueurs", false);
            b.Bool("AnnounceDeath", "Annoncer dans le chat la mort d'un joueur", false);
            b.Bool("AnnounceAnimalDeath", "Annoncer dans le chat la mort d'un animal", false);
            b.Int("MaxAccountsPerUser", "Comptes au maximum par compte Steam", 0, 0, 1000, "0 = pas de limite.");
            b.Bool("AllowNonAsciiUsername", "Pseudos avec accents ou cyrillique autorisés", false);
            b.Int("PingLimit", "Ping maximum avant expulsion (ms)", 0, 0, 10000, "0 = pas de limite.");
            b.Bool("DenyLoginOnOverloadedServer", "Refuser les connexions quand le serveur rame", true);
            b.Bool("LoginQueueEnabled", "File d'attente à la connexion", false);
            b.Int("LoginQueueConnectTimeout", "Attente maximum dans la file (secondes)", 60, 20, 1200);

            // ================================================================ PvP
            b.Cat("PvP, abris et factions");
            b.In("ini");
            b.Bool("SafetySystem", "Chacun choisit d'activer son PvP (tête de mort)", true, "Éteint : avec le PvP actif, tout le monde peut blesser tout le monde à tout moment.");
            b.Bool("ShowSafety", "Tête de mort au-dessus des joueurs en PvP", true);
            b.Int("SafetyToggleTimer", "Temps pour activer / couper son PvP (secondes)", 2, 0, 1000);
            b.Int("SafetyCooldownTimer", "Attente avant de rebasculer son PvP (secondes)", 3, 0, 1000);
            b.Int("SafetyDisconnectDelay", "Délai avant déconnexion en PvP (secondes)", 60, 0, 60);
            b.Num("PVPMeleeDamageModifier", "Dégâts en plus au corps à corps en PvP (%)", 30, 0, 500);
            b.Num("PVPFirearmDamageModifier", "Dégâts en plus aux armes à feu en PvP (%)", 50, 0, 500);
            b.Bool("PVPMeleeWhileHitReaction", "On peut riposter pendant qu'on est frappé", false);
            b.Bool("PVPLogToolChat", "PvP noté dans le chat admin", true);
            b.Bool("PVPLogToolFile", "PvP noté dans les fichiers de log", true);

            // ================================================================ Abris, factions et guerre
            b.In("ini");
            b.Bool("AdminSafehouse", "Seuls les admins peuvent créer des abris", false);
            b.Int("SafehouseDaySurvivedToClaim", "Jours de survie avant de pouvoir revendiquer un abri", 0, 0, 10000);
            b.Int("SafeHouseRemovalTime", "Retiré d'un abri après une absence de (heures réelles)", 144, 0, 100000);
            b.Bool("SafehouseAllowNonResidential", "Abris possibles dans les bâtiments non résidentiels", false);
            b.Bool("SafehouseAllowTrepass", "Les inconnus peuvent entrer dans un abri", true);
            b.Bool("SafehouseAllowLoot", "Les inconnus peuvent prendre des objets dans un abri", true);
            b.Bool("SafehouseAllowFire", "Le feu peut abîmer les abris", true);
            b.Bool("SafehouseAllowRespawn", "Réapparaître dans son abri après la mort", false);
            b.Bool("SafehouseDisableDisguises", "Pas de déguisement dans les abris", true);
            b.Bool("DisableSafehouseWhenOwnerConnected", "Abri protégé seulement quand le propriétaire est absent", false, "Quand il est connecté, l'abri redevient une maison normale.");
            b.Bool("SafehousePreventsLootRespawn", "Pas de réapparition du butin dans les abris", true);
            b.Int("MaxSafezoneSize", "Taille maximum d'un abri (cases)", 20000, 0, 1000000);
            b.Bool("AllowDestructionBySledgehammer", "La masse peut détruire les objets", true);
            b.Bool("SledgehammerOnlyInSafehouse", "La masse ne détruit que dans son propre abri", false);
            b.Int("FactionDaySurvivedToCreate", "Jours de survie avant de créer une faction", 0, 0, 10000);
            b.Int("FactionPlayersRequiredForTag", "Membres requis pour afficher le tag de faction", 1, 1, 1000);
            b.Bool("War", "Guerres entre abris autorisées", false);
            b.Int("WarStartDelay", "Délai avant le début d'une guerre (secondes)", 600, 60, 100000);
            b.Int("WarDuration", "Durée d'une guerre (secondes)", 3600, 60, 1000000);
            b.Int("WarSafehouseHitPoints", "Points de vie d'un abri en guerre", 3, 0, 1000);

            // ================================================================ Chat, voix et Discord
            b.Cat("Chat, voix et Discord");
            b.In("ini");
            b.Bool("GlobalChat", "Chat global (/all)", true);
            b.Text("ChatStreams", "Canaux de chat disponibles", "s,r,a,w,y,sh,f,all", "s = dire, r = radio, a = admin, w = chuchoter, y = crier, sh = abri, f = faction, all = global.");
            b.Int("ChatMessageCharacterLimit", "Longueur maximum d'un message (caractères)", 200, 64, 1024);
            b.Int("ChatMessageSlowModeTime", "Délai entre deux messages (secondes)", 3, 1, 30);
            b.Choice("BadWordPolicy", "Sanction pour un gros mot dans le chat", "3", "La liste des mots interdits se règle dans le fichier ini (BadWordListFile).",
                "1|Bannir", "2|Expulser", "3|Juste noter l'infraction");
            b.Text("BadWordReplacement", "Texte à la place d'un gros mot", "[HIDDEN]", null);
            b.Bool("BanKickGlobalSound", "Son pour tout le monde quand un joueur est banni ou expulsé", true);
            b.Bool("VoiceEnable", "Chat vocal", true);
            b.Num("VoiceMinDistance", "Voix : distance minimum (cases)", 10, 0, 100000);
            b.Num("VoiceMaxDistance", "Voix : distance maximum d'écoute (cases)", 100, 0, 100000);
            b.Bool("Voice3D", "Voix spatialisée (on entend d'où ça vient)", true);
            b.Bool("DisableRadioStaff", "Radio coupée pour toute l'équipe d'admin", false);
            b.Bool("DisableRadioAdmin", "Radio coupée pour les admins", true);
            b.Bool("DisableRadioGM", "Radio coupée pour les maîtres du jeu", true);
            b.Bool("DisableRadioOverseer", "Radio coupée pour les observateurs", false);
            b.Bool("DisableRadioModerator", "Radio coupée pour les modérateurs", false);
            b.Bool("DisableRadioInvisible", "Radio coupée pour les joueurs invisibles", true);
            b.Bool("DiscordEnable", "Relier le chat global à Discord", false);
            b.Text("DiscordToken", "Discord : jeton du bot", "", null);
            b.Text("DiscordChatChannel", "Discord : salon du chat", "", null);
            b.Text("DiscordLogChannel", "Discord : salon des logs", "", null);
            b.Text("DiscordCommandChannel", "Discord : salon des commandes", "", null);
            b.Text("WebhookAddress", "Discord : adresse du webhook entrant", "", null);

            // ================================================================ Serveur, sauvegardes et anti-triche
            b.Cat("Serveur, sauvegardes et anti-triche");
            b.In("ini");
            b.Int("SaveWorldEveryMinutes", "Sauvegarde du monde toutes les (minutes réelles)", 0, 0, 100000, "0 = seulement quand les joueurs quittent une zone.");
            b.Int("BackupsCount", "Nombre de copies de sauvegarde gardées", 5, 1, 300);
            b.Bool("BackupsOnStart", "Copie de sauvegarde à chaque démarrage", true);
            b.Bool("BackupsOnVersionChange", "Copie de sauvegarde à chaque nouvelle version du jeu", true);
            b.Int("BackupsPeriod", "Copie de sauvegarde toutes les (minutes)", 0, 0, 1500, "0 = jamais.");
            b.Bool("DoLuaChecksum", "Expulser les joueurs dont les fichiers diffèrent du serveur", true, "Évite les mods ou fichiers trafiqués.");
            b.Bool("SteamVAC", "Protection Steam VAC", true);
            b.Bool("UPnP", "Ouvrir les ports tout seul (UPnP) depuis le jeu", true);
            b.Text("server_browser_announced_ip", "Adresse IP annoncée dans la liste des serveurs", "", "Seulement si le PC a plusieurs adresses IP. Vide = automatique.");
            b.Int("MaxPacketsPerSecond", "Paquets réseau traités par joueur et par seconde", 300, 100, 1000);
            b.Int("MultiplayerStatisticsPeriod", "Statistiques réseau toutes les (secondes)", 1, 0, 10, "0 = désactivées.");
            b.Bool("PerkLogs", "Noter la progression des compétences dans les logs", true);
            b.Int("ItemNumbersLimitPerContainer", "Objets au maximum par conteneur", 0, 0, 9000, "0 = pas de limite. Chaque clou compte pour un.");
            b.Int("BloodSplatLifespanDays", "Taches de sang effacées après (jours, réglage serveur)", 0, 0, 365, "0 = jamais.");
            b.Bool("RemovePlayerCorpsesOnCorpseRemoval", "Les cadavres de joueurs disparaissent aussi", false, "Avec le délai de disparition des cadavres (Personnage et santé).");
            b.Bool("TrashDeleteAll", "Bouton « Tout supprimer » dans les poubelles", false);
            b.Bool("NoFire", "Aucun feu possible (sauf feux de camp)", false);
            b.Num("CarEngineAttractionModifier", "Distance d'attraction des zombies par les moteurs (×)", 0.5, 0, 10, "Plus bas = moins de zombies attirés, aide si le serveur rame.");
            b.Num("SpeedLimit", "Vitesse maximum tolérée d'un joueur (anti-triche)", 70, 10, 150);
            b.Bool("DisableVehicleTowing", "Remorquage des véhicules interdit", false);
            b.Bool("DisableTrailerTowing", "Remorquage des remorques interdit", false);
            b.Bool("DisableBurntTowing", "Remorquage des épaves brûlées interdit", false);

            b.In("ini");
            PzAntiCheat(b, "AntiCheatSafety", "Anti-triche : mode PvP (tête de mort)", "2");
            PzAntiCheat(b, "AntiCheatSpeed", "Anti-triche : vitesse des personnages", "2");
            PzAntiCheat(b, "AntiCheatNoClip", "Anti-triche : traverser les murs", "4");
            PzAntiCheat(b, "AntiCheatHit", "Anti-triche : coups portés", "2");
            PzAntiCheat(b, "AntiCheatPacketException", "Anti-triche : paquets réseau anormaux", "4");
            PzAntiCheat(b, "AntiCheatPermission", "Anti-triche : droits des joueurs", "2");
            PzAntiCheat(b, "AntiCheatXP", "Anti-triche : expérience", "2");
            PzAntiCheat(b, "AntiCheatSafeHouse", "Anti-triche : abris", "2");
            PzAntiCheat(b, "AntiCheatPlayer", "Anti-triche : joueur", "2");
            PzAntiCheat(b, "AntiCheatChecksum", "Anti-triche : vérification des fichiers", "2");

            // ================================================================ Population des zombies (SandboxVars)
            b.Cat("Population des zombies");
            b.In("sandbox", "ZombieConfig");
            b.Num("PopulationMultiplier", "Multiplicateur de population", 0.65, 0, 4, "Démentiel = 2,5 ; très élevé = 1,6 ; élevé = 1,2 ; normal = 0,65 ; faible = 0,15 ; aucun = 0.");
            b.Num("PopulationStartMultiplier", "Population au début de la partie (×)", 1, 0, 4);
            b.Num("PopulationPeakMultiplier", "Population au jour du pic (×)", 1.5, 0, 4);
            b.Int("PopulationPeakDay", "Jour du pic de population", 28, 1, 365);
            b.In("sandbox");
            b.Choice("Distribution", "Répartition des zombies", "1", null, "1|Surtout en ville", "2|Partout pareil");
            b.Bool("ZombieVoronoiNoise", "Répartition des zombies un peu aléatoire", true);
            b.Choice("ZombieRespawn", "Réapparition des zombies", "4", "Préréglage ; les heures exactes sont juste en dessous.",
                "1|Forte", "2|Normale", "3|Faible", "4|Aucune");
            b.In("sandbox", "ZombieConfig");
            b.Num("RespawnHours", "Réapparition : toutes les (heures)", 0, 0, 8760, "0 = pas de réapparition.");
            b.Num("RespawnUnseenHours", "Réapparition : zone non visitée depuis (heures)", 0, 0, 8760);
            b.Num("RespawnMultiplier", "Réapparition : part de la population qui revient", 0, 0, 1, "0,1 = 10 % de la population normale de la zone à chaque fois.");
            b.In("sandbox");
            b.Bool("ZombieMigrate", "Les zombies migrent vers les zones vides", true);
            b.In("sandbox", "ZombieConfig");
            b.Num("RedistributeHours", "Migration des zombies toutes les (heures)", 12, 0, 8760, "0 = pas de migration.");
            b.Int("FollowSoundDistance", "Distance parcourue vers un bruit (cases)", 100, 10, 1000);
            b.Int("RallyGroupSize", "Taille des groupes de zombies", 20, 0, 1000, "0 = pas de groupes.");
            b.Int("RallyGroupSizeVariance", "Variation de la taille des groupes (%)", 50, 0, 100);
            b.Int("RallyTravelDistance", "Distance parcourue pour former un groupe (cases)", 20, 5, 50);
            b.Int("RallyGroupSeparation", "Distance entre les groupes (cases)", 15, 5, 25);
            b.Int("RallyGroupRadius", "Rayon d'un groupe autour de son meneur (cases)", 3, 1, 10);
            b.Int("ZombiesCountBeforeDelete", "Zombies qui traquent au maximum avant nettoyage", 300, 0, 5000, "Laisser 300 : plus haut ou 0 peut faire ramer fort le serveur.");

            // ================================================================ Comportement des zombies (ZombieLore)
            b.Cat("Comportement des zombies");
            b.In("sandbox", "ZombieLore");
            b.Int("SprinterPercentage", "Part de sprinteurs si vitesse aléatoire (%)", 0, 0, 100);
            b.Choice("Strength", "Force des zombies (dégâts)", "2", null, "1|Surhumaine", "2|Normale", "3|Faible", "4|Aléatoire");
            b.Choice("Toughness", "Résistance des zombies", "4", null, "1|Coriaces", "2|Normale", "3|Fragiles", "4|Aléatoire");
            b.Choice("Mortality", "Temps avant de mourir de l'infection", "5", null,
                "1|Instantané", "2|0 à 30 secondes", "3|0 à 1 minute", "4|0 à 12 heures", "5|2 à 3 jours", "6|1 à 2 semaines", "7|Jamais");
            b.Choice("Reanimate", "Temps avant qu'un mort se relève", "3", null,
                "1|Instantané", "2|0 à 30 secondes", "3|0 à 1 minute", "4|0 à 12 heures", "5|2 à 3 jours", "6|1 à 2 semaines");
            b.Choice("Cognition", "Intelligence des zombies", "3", null,
                "1|Se déplacent et ouvrent les portes", "2|Se déplacent bien", "3|Déplacements simples", "4|Aléatoire");
            b.Int("DoorOpeningPercentage", "Part de zombies qui ouvrent les portes si aléatoire (%)", 0, 0, 100);
            b.Choice("CrawlUnderVehicle", "Zombies qui rampent sous les véhicules", "5", null,
                "1|Rampants seulement", "2|Presque aucun", "3|Très peu", "4|Quelques-uns", "5|Beaucoup", "6|Énormément", "7|Tous");
            b.Choice("Memory", "Mémoire des zombies", "2", "Combien de temps ils se souviennent d'un joueur vu ou entendu.",
                "1|Longue", "2|Normale", "3|Courte", "4|Aucune", "5|Aléatoire", "6|Aléatoire entre normale et aucune");
            b.Choice("Sight", "Vue des zombies", "5", null,
                "1|Perçante", "2|Normale", "3|Mauvaise", "4|Aléatoire", "5|Aléatoire entre normale et mauvaise");
            b.Choice("Hearing", "Ouïe des zombies", "5", null,
                "1|Fine", "2|Normale", "3|Mauvaise", "4|Aléatoire", "5|Aléatoire entre normale et mauvaise");
            b.Choice("ActiveOnly", "Moment où les zombies sont actifs", "1", "Inactifs = plus lents et suivent moins les joueurs.",
                "1|Jour et nuit", "2|La nuit", "3|Le jour");
            b.Bool("SpottedLogic", "Furtivité avancée (se cacher derrière les voitures, météo…)", true);
            b.Bool("ThumpNoChasing", "Les zombies errants tapent sur les portes et constructions", false);
            b.Bool("ThumpOnConstruction", "Les zombies peuvent détruire les constructions", true);
            b.Bool("TriggerHouseAlarm", "Les zombies déclenchent les alarmes des maisons", true);
            b.Bool("ZombiesDragDown", "Plusieurs zombies peuvent mettre un joueur à terre", true);
            b.Bool("ZombiesCrawlersDragDown", "Les rampants aident à mettre un joueur à terre", false);
            b.Bool("ZombiesFenceLunge", "Les zombies bondissent après une clôture ou une fenêtre", true);
            b.Num("ZombiesArmorFactor", "Efficacité des protections portées par les zombies (×)", 2, 0, 100);
            b.Int("ZombiesMaxDefense", "Protection maximum d'un zombie (%)", 85, 0, 100);
            b.Int("ChanceOfAttachedWeapon", "Zombies avec une arme plantée dans le corps (%)", 6, 0, 100);
            b.Num("ZombiesFallDamage", "Dégâts de chute des zombies (×)", 1, 0, 100);
            b.Choice("DisableFakeDead", "Faux morts qui se relèvent", "1", null,
                "1|Zombies du monde seulement", "2|Zombies du monde et ceux qu'on a tués", "3|Jamais");
            b.Choice("PlayerSpawnZombieRemoval", "Zombies retirés là où un joueur apparaît", "1", null,
                "1|Dans le bâtiment et autour", "2|Dans le bâtiment", "3|Dans la pièce", "4|Nulle part (ils peuvent être partout)");
            b.Int("FenceThumpersRequired", "Zombies nécessaires pour abîmer une grande clôture", 25, -1, 100, "-1 = les grandes clôtures ne cassent jamais.");
            b.Num("FenceDamageMultiplier", "Dégâts des zombies sur les grandes clôtures (×)", 1, 0.01, 100);

            // ================================================================ Temps et météo
            b.Cat("Temps et météo");
            b.In("sandbox");
            b.Choice("StartMonth", "Mois de départ", "7", null,
                "1|Janvier", "2|Février", "3|Mars", "4|Avril", "5|Mai", "6|Juin", "7|Juillet", "8|Août",
                "9|Septembre", "10|Octobre", "11|Novembre", "12|Décembre").NewWorld();
            b.Int("StartDay", "Jour de départ (dans le mois)", 9, 1, 31).NewWorld();
            b.Choice("StartTime", "Heure de départ", "2", null,
                "1|7 h", "2|9 h", "3|Midi", "4|14 h", "5|17 h", "6|21 h", "7|Minuit", "8|2 h", "9|5 h").NewWorld();
            b.Choice("TimeSinceApo", "Mois écoulés depuis l'épidémie", "1", "Abîme le monde et la nourriture comme si du temps avait passé.",
                "1|0", "2|1", "3|2", "4|3", "5|4", "6|5", "7|6", "8|7", "9|8", "10|9", "11|10", "12|11", "13|12").NewWorld();
            b.Choice("DayNightCycle", "Cycle jour / nuit", "1", null, "1|Normal", "2|Toujours le jour", "3|Toujours la nuit");
            b.Choice("NightDarkness", "Obscurité de la nuit", "3", null, "1|Noir complet", "2|Sombre", "3|Normale", "4|Claire");
            b.Choice("NightLength", "Durée de la nuit", "3", null, "1|Toujours la nuit", "2|Longue", "3|Normale", "4|Courte", "5|Toujours le jour");
            b.Choice("ClimateCycle", "Météo", "1", null,
                "1|Normale", "2|Ne change jamais", "3|Pluie permanente", "4|Orage permanent", "5|Neige permanente", "6|Blizzard permanent");
            b.Choice("Temperature", "Température", "3", null, "1|Très froide", "2|Froide", "3|Normale", "4|Chaude", "5|Très chaude");
            b.Choice("Rain", "Fréquence de la pluie", "3", null, "1|Très rare", "2|Rare", "3|Normale", "4|Fréquente", "5|Très fréquente");
            b.Choice("FogCycle", "Brouillard", "1", null, "1|Normal", "2|Jamais", "3|Permanent");
            b.Choice("MaxFogIntensity", "Brouillard : épaisseur maximum", "1", null, "1|Normale", "2|Modérée", "3|Faible", "4|Aucune");
            b.Choice("MaxRainFxIntensity", "Pluie : intensité maximum à l'écran", "1", null, "1|Normale", "2|Modérée", "3|Faible");
            b.Bool("EnableSnowOnGround", "La neige tient au sol", true);
            b.Choice("ErosionSpeed", "Vitesse à laquelle la nature reprend ses droits", "4", "Herbes hautes, lierre, arbres qui poussent.",
                "1|Très rapide (20 jours)", "2|Rapide (50 jours)", "3|Normale (100 jours)", "4|Lente (200 jours)", "5|Très lente (500 jours)");
            b.Int("ErosionDays", "Nature : jours pour tout envahir (personnalisé)", 0, -1, 36500, "0 = utiliser le choix au-dessus.");
            b.Choice("Helicopter", "Passages d'hélicoptère", "2", null, "1|Jamais", "2|Une fois", "3|De temps en temps", "4|Souvent");
            b.Choice("MetaEvent", "Bruits lointains qui attirent les zombies (coups de feu…)", "2", null, "1|Jamais", "2|De temps en temps", "3|Souvent");
            b.Choice("SleepingEvent", "Événements pendant le sommeil (cauchemars…)", "1", null, "1|Jamais", "2|De temps en temps", "3|Souvent");

            // ================================================================ Eau, électricité et générateurs
            b.Cat("Eau, électricité, générateurs");
            b.In("sandbox");
            b.Int("WaterShutModifier", "Coupure de l'eau : jour exact", 14, -1, 100000, "Tiré au hasard selon le choix « Coupure de l'eau courante » ; -1 = jamais.");
            b.Int("ElecShutModifier", "Coupure de l'électricité : jour exact", 14, -1, 100000, "Tiré au hasard selon le choix « Coupure de l'électricité » ; -1 = jamais.");
            b.Choice("AlarmDecay", "Durée des piles des alarmes de maison", "2", "Après la coupure de l'électricité.",
                "1|Aucune (s'arrêtent tout de suite)", "2|0 à 30 jours", "3|0 à 2 mois", "4|0 à 6 mois", "5|0 à 1 an", "6|0 à 5 ans");
            b.Int("AlarmDecayModifier", "Alarmes de maison : jour exact où elles s'éteignent", 14, -1, 100000);
            b.Choice("GeneratorSpawning", "Générateurs trouvables", "4", null,
                "1|Aucun", "2|Extrêmement rares", "3|Très rares", "4|Rares", "5|Normaux", "6|Courants", "7|Abondants");
            b.Num("GeneratorFuelConsumption", "Carburant brûlé par un générateur (par heure de jeu)", 0.1, 0, 100);
            b.Int("GeneratorTileRange", "Portée d'un générateur (cases)", 20, 1, 100);
            b.Int("GeneratorVerticalPowerRange", "Portée d'un générateur en étages", 3, 1, 15);
            b.Bool("AllowExteriorGenerator", "Les générateurs marchent dehors", true, "Permet par exemple d'alimenter les pompes à essence.");
            b.Num("LightBulbLifespan", "Durée de vie des ampoules (×)", 2, 0, 1000, "0 = elles ne grillent jamais.");

            // ================================================================ Butin
            b.Cat("Butin");
            b.In("sandbox");
            PzLoot(b, "FoodLootNew", "Butin : nourriture périssable", 0.8);
            PzLoot(b, "CannedFoodLootNew", "Butin : conserves, nourriture sèche, boissons", 0.6);
            PzLoot(b, "LiteratureLootNew", "Butin : livres, magazines, journaux", 0.6);
            PzLoot(b, "SkillBookLoot", "Butin : livres de compétence", 0.6);
            PzLoot(b, "RecipeResourceLoot", "Butin : magazines de recettes", 0.6);
            PzLoot(b, "MedicalLootNew", "Butin : soins (médicaments, bandages)", 0.6);
            PzLoot(b, "SurvivalGearsLootNew", "Butin : matériel de survie (pêche, camping)", 0.6);
            PzLoot(b, "WeaponLootNew", "Butin : armes de corps à corps", 0.6);
            PzLoot(b, "RangedWeaponLootNew", "Butin : armes à feu et accessoires", 1.2);
            PzLoot(b, "AmmoLootNew", "Butin : munitions et chargeurs", 0.6);
            PzLoot(b, "MechanicsLootNew", "Butin : pièces de véhicule", 0.6);
            PzLoot(b, "ClothingLootNew", "Butin : vêtements", 0.6);
            PzLoot(b, "ContainerLootNew", "Butin : sacs et contenants", 0.6);
            PzLoot(b, "KeyLootNew", "Butin : clés et cadenas", 0.4);
            PzLoot(b, "MediaLootNew", "Butin : cassettes VHS et CD", 0.6);
            PzLoot(b, "MementoLootNew", "Butin : souvenirs et peluches", 0.6);
            PzLoot(b, "CookwareLootNew", "Butin : ustensiles de cuisine", 0.6);
            PzLoot(b, "MaterialLootNew", "Butin : matériaux d'artisanat et de construction", 0.6);
            PzLoot(b, "FarmingLootNew", "Butin : agriculture et élevage", 0.6);
            PzLoot(b, "ToolLootNew", "Butin : outils", 0.6);
            PzLoot(b, "OtherLootNew", "Butin : tout le reste", 0.8);
            b.Num("RollsMultiplier", "Tirages de butin par conteneur (×)", 1, 0.1, 100, "Le jeu conseille de ne pas y toucher : trop haut fait ramer.");
            b.Int("ZombiePopLootEffect", "Plus de butin là où il y a beaucoup de zombies", 0, 0, 20, "0 = désactivé ; plus haut = effet plus fort.");
            b.Text("LootItemRemovalList", "Objets qui n'apparaissent jamais", "", "Types d'objets séparés par des virgules, ex. Base.Axe");
            b.Bool("RemoveStoryLoot", "Objets retirés aussi des lieux à histoire", false);
            b.Bool("RemoveZombieLoot", "Objets retirés aussi des zombies", false);
            b.Int("MaximumLooted", "Bâtiments déjà pillés au maximum (%)", 25, 0, 200);
            b.Int("DaysUntilMaximumLooted", "Jours pour atteindre ce maximum de pillage", 90, 0, 3650);
            b.Num("RuralLooted", "Pillage des bâtiments à la campagne (×)", 0.5, 0, 2);
            b.Int("MaximumLootedBuildingRooms", "Bâtiments jamais pillés au-delà de (pièces)", 50, 0, 200);
            b.Int("MaximumDiminishedLoot", "Butin en moins au maximum (%)", 20, 0, 100, "Le butin diminue petit à petit au fil des jours.");
            b.Int("DaysUntilMaximumDiminishedLoot", "Jours pour atteindre ce butin en moins", 3650, 0, 3650);
            b.Int("HoursForLootRespawn", "Réapparition du butin toutes les (heures de jeu)", 0, 0, 100000, "0 = pas de réapparition. Seuls les conteneurs déjà fouillés se remplissent.");
            b.Int("MaxItemsForLootRespawn", "Pas de réapparition si le conteneur a déjà (objets)", 5, 0, 100000);
            b.Int("SeenHoursPreventLootRespawn", "Pas de réapparition dans une zone visitée depuis (heures)", 0, 0, 100000, "0 = désactivé.");
            b.Bool("ConstructionPreventsLootRespawn", "Pas de réapparition là où on a construit ou barricadé", true);
            b.Num("HoursForWorldItemRemoval", "Objets au sol de la liste effacés après (heures)", 24, 0, 100000, "0 = jamais.");
            b.Text("WorldItemRemovalList", "Objets au sol à effacer", "Base.Hat, Base.Glasses, Base.Maggots, Base.Slug, Base.Slug2, Base.Snail, Base.Worm, Base.Dung_Mouse, Base.Dung_Rat", "Types d'objets séparés par des virgules.");
            b.Bool("ItemRemovalListBlacklistToggle", "Effacer au contraire tout ce qui n'est PAS dans la liste", false);
            b.Num("InsaneLootFactor", "Valeur de la rareté « démentiellement rare »", 0.05, 0, 0.2, "Réglage avancé : ce que vaut chaque niveau de rareté.");
            b.Num("ExtremeLootFactor", "Valeur de la rareté « extrêmement rare »", 0.2, 0.05, 0.6);
            b.Num("RareLootFactor", "Valeur de la rareté « rare »", 0.6, 0.2, 1);
            b.Num("NormalLootFactor", "Valeur de la rareté « normal »", 1, 0.6, 2);
            b.Num("CommonLootFactor", "Valeur de la rareté « courant »", 2, 1, 3);
            b.Num("AbundantLootFactor", "Valeur de la rareté « abondant »", 3, 2, 4);

            // ================================================================ Monde et bâtiments
            b.Cat("Monde et bâtiments");
            b.In("sandbox");
            b.Choice("Alarm", "Maisons avec alarme", "4", null, "1|Jamais", "2|Très rarement", "3|Rarement", "4|Parfois", "5|Souvent", "6|Très souvent");
            b.Choice("LockedHouses", "Maisons fermées à clé", "6", null, "1|Jamais", "2|Très rarement", "3|Rarement", "4|Parfois", "5|Souvent", "6|Très souvent");
            b.Choice("SurvivorHouseChance", "Lieux à histoire (maisons brûlées, cadavres…)", "3", null,
                "1|Jamais", "2|Très rares", "3|Rares", "4|Parfois", "5|Souvent", "6|Très souvent", "7|Le plus possible");
            b.Choice("VehicleStoryChance", "Scènes sur les routes (barrages de police…)", "3", null,
                "1|Jamais", "2|Très rares", "3|Rares", "4|Parfois", "5|Souvent", "6|Très souvent", "7|Le plus possible");
            b.Choice("ZoneStoryChance", "Scènes dans la nature (campements…)", "3", null,
                "1|Jamais", "2|Très rares", "3|Rares", "4|Parfois", "5|Souvent", "6|Très souvent", "7|Le plus possible");
            b.Choice("AnnotatedMapChance", "Cartes annotées sur les survivants morts", "4", null,
                "1|Jamais", "2|Très rares", "3|Rares", "4|Parfois", "5|Souvent", "6|Très souvent");
            b.In("sandbox", "Basement");
            b.Choice("SpawnFrequency", "Sous-sols", "4", null,
                "1|Jamais", "2|Extrêmement rares", "3|Rares", "4|Parfois", "5|Souvent", "6|Très souvent", "7|Le plus possible").NewWorld();
            b.In("sandbox");
            b.Int("MaximumRatIndex", "Rats et vermine dans les bâtiments infestés", 25, 0, 50, "0 = aucun.");
            b.Int("DaysUntilMaximumRatIndex", "Jours avant le maximum de vermine", 90, 0, 365);
            b.Choice("ConstructionBonusPoints", "Solidité des constructions des joueurs", "3", null,
                "1|Très faible", "2|Faible", "3|Normale", "4|Haute", "5|Très haute");
            b.Bool("FireSpread", "Le feu se propage", true);
            b.Int("MaximumFireFuelHours", "Combustible maximum dans un feu (heures)", 8, 1, 168);
            b.In("sandbox", "Map");
            b.Bool("AllowWorldMap", "Carte du monde disponible", true);
            b.Bool("AllowMiniMap", "Mini-carte disponible", false);
            b.Bool("MapAllKnown", "Carte entièrement découverte dès le début", false);
            b.Bool("MapNeedsLight", "Il faut de la lumière pour lire la carte", true);

            // ================================================================ Personnage et santé
            b.Cat("Personnage, santé et combat");
            b.In("sandbox");
            b.Int("CharacterFreePoints", "Points de traits en plus à la création", 0, -100, 100);
            b.Choice("NegativeTraitsPenalty", "Pénalité sur les traits négatifs", "1", null,
                "1|Aucune", "2|1 point de moins tous les 3 traits négatifs", "3|1 point de moins tous les 2 traits négatifs", "4|1 point de moins par trait négatif après le premier");
            b.Bool("StarterKit", "Kit de départ (chips, eau, sac, batte, marteau)", false);
            b.Bool("AllClothesUnlocked", "Tous les vêtements au choix à la création", false);
            b.Bool("NoBlackClothes", "Pas de vêtements teints tout noir", true);
            b.Choice("StatsDecrease", "Vitesse de la faim, de la soif et de la fatigue", "3", null,
                "1|Très rapide", "2|Rapide", "3|Normale", "4|Lente", "5|Très lente");
            b.Choice("EndRegen", "Récupération de l'endurance", "3", null,
                "1|Très rapide", "2|Rapide", "3|Normale", "4|Lente", "5|Très lente");
            b.Bool("Nutrition", "La nourriture fait grossir ou maigrir", true);
            b.Bool("BoneFracture", "Fractures possibles", true);
            b.Choice("InjurySeverity", "Gravité des blessures", "2", "Joue aussi sur le temps de guérison.", "1|Faible", "2|Normale", "3|Forte");
            b.Num("WoundInfectionFactor", "Dégâts des plaies infectées (×)", 1, 0, 10, "0 = les infections ne font pas de dégâts en plus.");
            b.Num("MuscleStrainFactor", "Courbatures (×)", 0.7, 0, 10, "Dues aux coups d'arme et aux charges lourdes.");
            b.Num("DiscomfortFactor", "Inconfort des tenues lourdes (×)", 0.8, 0, 10);
            b.Choice("DecayingCorpseHealthImpact", "Effet des cadavres en décomposition sur la santé", "3", null,
                "1|Aucun", "2|Faible", "3|Normal", "4|Fort", "5|Extrême");
            b.Bool("ZombieHealthImpact", "Les zombies vivants rendent malade aussi", false);
            b.Num("HoursForCorpseRemoval", "Les cadavres disparaissent après (heures de jeu)", 216, -1, 100000, "-1 = jamais. 0 = pas d'asticots.");
            b.Choice("MaggotSpawn", "Asticots", "1", null, "1|Dans les cadavres et autour", "2|Dans les cadavres seulement", "3|Aucun");
            b.Choice("BloodLevel", "Quantité de sang", "3", null, "1|Aucun", "2|Faible", "3|Normale", "4|Forte", "5|Ultra gore");
            b.Int("BloodSplatLifespanDays", "Taches de sang effacées après (jours)", 0, 0, 365, "0 = jamais.");
            b.Choice("ClothingDegradation", "Usure et saleté des vêtements", "3", null, "1|Désactivée", "2|Lente", "3|Normale", "4|Rapide");
            b.Bool("EasyClimbing", "Escalade toujours réussie (murs, cordes)", false);
            b.Bool("EnableTaintedWaterText", "Indiquer quand l'eau n'est pas potable", true);
            b.Choice("EnablePoisoning", "Empoisonner la nourriture", "1", null, "1|Possible", "2|Impossible", "3|Possible sauf à l'eau de Javel");

            // ================================================================ Combat et armes
            b.In("sandbox");
            b.Bool("MultiHitZombies", "Certaines armes touchent plusieurs zombies d'un coup", false);
            b.Choice("RearVulnerability", "Risque de morsure quand on est attaqué de dos", "3", null, "1|Faible", "2|Moyen", "3|Élevé");
            b.Bool("AttackBlockMovements", "Attaquer au corps à corps ralentit", true);
            b.Choice("FirearmUseDamageChance", "Armes à feu : la visée du joueur compte plus que le hasard", "2", "Remplace les « chances de toucher » par des « chances de faire des dégâts ».",
                "1|Désactivé", "2|Sur les zombies seulement", "3|Sur toutes les cibles");
            b.Num("FirearmNoiseMultiplier", "Bruit des armes à feu (×)", 1, 0.2, 2, "Distance à laquelle les zombies entendent les tirs.");
            b.Num("FirearmJamMultiplier", "Enrayement des armes à feu (×)", 1, 0, 10, "0 = jamais d'enrayement.");
            b.Num("FirearmMoodleMultiplier", "Effet de l'état du personnage sur la visée (×)", 1, 0, 10, "0 = aucun malus.");
            b.Num("FirearmWeatherMultiplier", "Effet de la météo sur la visée (×)", 1, 0, 10, "0 = aucun effet.");
            b.Bool("FirearmHeadGearEffect", "Masques et casques gênent la visée", true);

            // ================================================================ Expérience et compétences
            b.Cat("Expérience et compétences");
            b.In("sandbox", "MultiplierConfig");
            b.Bool("GlobalToggle", "Même vitesse pour toutes les compétences", true, "Éteint : les vitesses compétence par compétence ci-dessous sont utilisées.");
            PzXp(b, "Fitness", "Forme physique");
            PzXp(b, "Strength", "Force");
            PzXp(b, "Sprinting", "Course");
            PzXp(b, "Lightfoot", "Pas léger");
            PzXp(b, "Nimble", "Agilité");
            PzXp(b, "Sneak", "Discrétion");
            PzXp(b, "Axe", "Hache");
            PzXp(b, "Blunt", "Arme contondante longue");
            PzXp(b, "SmallBlunt", "Arme contondante courte");
            PzXp(b, "LongBlade", "Lame longue");
            PzXp(b, "SmallBlade", "Lame courte");
            PzXp(b, "Spear", "Lance");
            PzXp(b, "Maintenance", "Entretien");
            PzXp(b, "Aiming", "Visée");
            PzXp(b, "Reloading", "Rechargement");
            PzXp(b, "Woodwork", "Menuiserie");
            PzXp(b, "Carving", "Sculpture");
            PzXp(b, "Masonry", "Maçonnerie");
            PzXp(b, "Pottery", "Poterie");
            PzXp(b, "Glassmaking", "Verrerie");
            PzXp(b, "Blacksmith", "Forge");
            PzXp(b, "MetalWelding", "Travail du métal");
            PzXp(b, "FlintKnapping", "Taille de pierre");
            PzXp(b, "Electricity", "Électricité");
            PzXp(b, "Mechanics", "Mécanique");
            PzXp(b, "Tailoring", "Couture");
            PzXp(b, "Cooking", "Cuisine");
            PzXp(b, "Farming", "Agriculture");
            PzXp(b, "Doctor", "Premiers soins");
            PzXp(b, "Fishing", "Pêche");
            PzXp(b, "Trapping", "Piégeage");
            PzXp(b, "PlantScavenging", "Fouille de la nature");
            PzXp(b, "Husbandry", "Élevage");
            PzXp(b, "Tracking", "Pistage");
            PzXp(b, "Butchering", "Boucherie");
            b.In("sandbox");
            b.Num("MinutesPerPage", "Temps de lecture d'une page (minutes de jeu)", 2, 0, 60);
            b.Int("LiteratureCooldown", "Délai avant de profiter à nouveau d'un même livre (jours)", 45, 1, 365);
            b.Int("LevelForMediaXPCutoff", "Plus d'expérience par la télé / VHS à partir du niveau", 3, 0, 10);
            b.Int("LevelForDismantleXPCutoff", "Plus d'expérience en démontant à partir du niveau", 0, 0, 10, "0 = pas de limite. Ne compte pas pour l'électricité.");
            b.Choice("MetaKnowledge", "Médias pas encore lus ou vus", "3", null, "1|Tout affiché", "2|Affichés avec des ???", "3|Cachés");
            b.Bool("SeeNotLearntRecipe", "Voir les recettes pas encore apprises", true);

            // ================================================================ Nourriture, agriculture et nature
            b.Cat("Nourriture, agriculture et animaux");
            b.In("sandbox");
            b.Choice("FoodRotSpeed", "Vitesse de péremption de la nourriture", "3", null,
                "1|Très rapide", "2|Rapide", "3|Normale", "4|Lente", "5|Très lente");
            b.Choice("FridgeFactor", "Efficacité des frigos", "3", null,
                "1|Très faible", "2|Faible", "3|Normale", "4|Bonne", "5|Très bonne", "6|La nourriture ne pourrit jamais");
            b.Int("DaysForRottenFoodRemoval", "Nourriture pourrie effacée après (jours)", -1, -1, 100000, "-1 = jamais.");
            b.Choice("Farming", "Vitesse de pousse des cultures", "3", null,
                "1|Très rapide", "2|Rapide", "3|Normale", "4|Lente", "5|Très lente");
            b.Num("FarmingSpeedNew", "Vitesse de pousse des cultures (×)", 1, 0.1, 100);
            b.Num("FarmingAmountNew", "Quantité récoltée (×)", 1, 0.1, 10);
            b.Choice("PlantResilience", "Résistance des plantes (eau, maladies)", "3", null,
                "1|Très forte", "2|Forte", "3|Normale", "4|Faible", "5|Très faible");
            b.Choice("PlantAbundance", "Rendement des récoltes", "3", null,
                "1|Très pauvre", "2|Pauvre", "3|Normal", "4|Abondant", "5|Très abondant");
            b.Bool("PlantGrowingSeasons", "Les saisons comptent pour les cultures", true);
            b.Bool("KillInsideCrops", "Les cultures meurent à l'intérieur", true);
            b.Bool("PlaceDirtAboveground", "Cultiver en étage (terre posée en hauteur)", false, "Le jeu déconseille : peut faire ramer.");
            b.Choice("CompostTime", "Temps de compostage", "2", null,
                "1|1 semaine", "2|2 semaines", "3|3 semaines", "4|4 semaines", "5|6 semaines", "6|8 semaines", "7|10 semaines", "8|12 semaines");
            b.Choice("NatureAbundance", "Abondance de la cueillette", "3", null,
                "1|Très pauvre", "2|Pauvre", "3|Normale", "4|Abondante", "5|Très abondante");
            b.Choice("FishAbundance", "Abondance des poissons", "2", null,
                "1|Très pauvre", "2|Pauvre", "3|Normale", "4|Abondante", "5|Très abondante");
            b.Num("ClayLakeChance", "Argile au bord des lacs (chance)", 0.05, 0, 1, "0,05 = 5 %.");
            b.Num("ClayRiverChance", "Argile au bord des rivières (chance)", 0.05, 0, 1, "0,05 = 5 %.");

            // ================================================================ Animaux
            b.In("sandbox");
            b.Choice("AnimalRanchChance", "Animaux dans les fermes", "5", null,
                "1|Jamais", "2|Extrêmement rares", "3|Rares", "4|Parfois", "5|Souvent", "6|Très souvent", "7|Toujours");
            PzSpeed6(b, "AnimalStatsModifier", "Faim et soif des animaux d'élevage", "4");
            PzSpeed6(b, "AnimalMetaStatsModifier", "Faim et soif des animaux sauvages", "4");
            PzSpeed6(b, "AnimalPregnancyTime", "Durée de gestation", "4");
            PzSpeed6(b, "AnimalEggHatch", "Temps d'éclosion des œufs", "4");
            PzSpeed6(b, "AnimalAgeModifier", "Vitesse de vieillissement des animaux", "4");
            PzSpeed6(b, "AnimalMilkIncModifier", "Vitesse de production du lait", "4");
            PzSpeed6(b, "AnimalWoolIncModifier", "Vitesse de pousse de la laine", "4");
            b.Int("AnimalGrassRegrowTime", "Repousse de l'herbe broutée ou fauchée (heures)", 240, 1, 9999);
            b.Bool("AnimalMatingSeason", "Saisons de reproduction respectées", true);
            b.Bool("AnimalMetaPredator", "Les renards attaquent les poules si le poulailler reste ouvert la nuit", false);
            b.Bool("AnimalSoundAttractZombies", "Le bruit des animaux attire les zombies", true);
            b.Choice("AnimalTrackChance", "Traces d'animaux à pister", "4", null,
                "1|Jamais", "2|Très rarement", "3|Rarement", "4|Parfois", "5|Souvent", "6|Très souvent");
            b.Choice("AnimalPathChance", "Passages d'animaux à chasser", "4", null,
                "1|Jamais", "2|Très rarement", "3|Rarement", "4|Parfois", "5|Souvent", "6|Très souvent");

            // ================================================================ Véhicules
            b.Cat("Véhicules");
            b.In("sandbox");
            b.Bool("EnableVehicles", "Véhicules", true);
            b.Choice("CarSpawnRate", "Nombre de véhicules", "3", null, "1|Aucun", "2|Peu", "3|Normal", "4|Beaucoup", "5|Énormément");
            b.Bool("VehicleEasyUse", "Véhicules faciles (jamais fermés, pas besoin de clé)", false);
            b.Choice("LockedCar", "Véhicules fermés à clé", "4", null,
                "1|Jamais", "2|Très rarement", "3|Rarement", "4|Parfois", "5|Souvent", "6|Très souvent");
            b.Choice("CarGeneralCondition", "État des véhicules trouvés", "3", null,
                "1|Très mauvais", "2|Mauvais", "3|Correct", "4|Bon", "5|Très bon");
            b.Choice("ChanceHasGas", "Véhicules avec de l'essence", "2", null, "1|Peu", "2|Normal", "3|Beaucoup");
            b.Choice("InitialGas", "Essence dans les réservoirs", "2", null,
                "1|Très peu", "2|Peu", "3|Normal", "4|Beaucoup", "5|Énormément", "6|Plein");
            b.Choice("RecentlySurvivorVehicles", "Véhicules entretenus par des survivants", "2", null,
                "1|Aucun", "2|Peu", "3|Quelques-uns", "4|Beaucoup");
            b.Num("CarGasConsumption", "Consommation d'essence (×)", 1, 0, 100);
            b.Choice("CarDamageOnImpact", "Dégâts des véhicules en cas d'accident", "3", null,
                "1|Très faibles", "2|Faibles", "3|Normaux", "4|Forts", "5|Très forts");
            b.Bool("PlayerDamageFromCrash", "Le conducteur est blessé lors d'un accident", true);
            b.Choice("DamageToPlayerFromHitByACar", "Dégâts d'un joueur renversé par un véhicule", "1", null,
                "1|Aucun", "2|Faibles", "3|Normaux", "4|Forts", "5|Très forts");
            b.Bool("TrafficJam", "Embouteillages d'épaves sur les grands axes", true);
            b.Choice("CarAlarm", "Alarmes de voiture", "3", null,
                "1|Jamais", "2|Très rares", "3|Rares", "4|Parfois", "5|Souvent", "6|Très souvent");
            b.Num("SirenShutoffHours", "Les alarmes de voiture s'arrêtent après (heures de jeu)", 0, 0, 168, "0 = jamais.");
            b.Bool("SirenEffectsZombies", "Les sirènes attirent les zombies", true);
            b.Num("ZombieAttractionMultiplier", "Bruit des moteurs pour les zombies (×)", 1, 0, 100);
            b.Bool("FuelStationGasInfinite", "Pompes à essence inépuisables", false);
            b.Num("FuelStationGasMin", "Pompes à essence : remplissage minimum", 0, 0, 1, "0,5 = à moitié pleine.");
            b.Num("FuelStationGasMax", "Pompes à essence : remplissage maximum", 0.8, 0, 1, "0,8 = pleine à 80 %.");
            b.Int("FuelStationGasEmptyChance", "Pompes à essence vides (%)", 20, 0, 100);
        }

        static void PzLoot(SetBuilder b, string key, string label, double def)
        {
            b.Num(key, label + " (×)", def, 0, 4, "0 = aucun, 0,2 = très rare, 0,6 = rare, 1 = normal, 2 = courant, 3 = abondant, 4 = maximum.");
        }

        static void PzXp(SetBuilder b, string key, string skill)
        {
            b.Num(key, "Vitesse d'apprentissage : " + skill + " (×)", 1, 0, 1000);
        }

        static void PzSpeed6(SetBuilder b, string key, string label, string def)
        {
            b.Choice(key, label, def, null, "1|Ultra rapide", "2|Très rapide", "3|Rapide", "4|Normale", "5|Lente", "6|Très lente");
        }

        static void PzAntiCheat(SetBuilder b, string key, string label, string def)
        {
            b.Choice(key, label, def, "Ce que fait le serveur quand il détecte une triche de ce type.", "1|Bannir", "2|Expulser", "3|Noter dans les logs", "4|Désactivé");
        }
    }
}
