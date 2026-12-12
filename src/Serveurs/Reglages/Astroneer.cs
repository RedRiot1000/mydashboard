namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // Astroneer (serveur dédié 728470). Le jeu a très peu de réglages : ils sont tous ici.
        // Noms et valeurs par défaut vérifiés sur le code d'AstroLauncher (github ricky-davis/AstroLauncher et sa suite
        // JoeJoeTV/AstroLauncher, cogs/ValidateSettings.py : fichier de base complet), sur le guide officiel de System Era
        // (blog.astroneer.space, « Astroneer Dedicated Server Details ») et sur les fichiers d'exemple publiés par des
        // hébergeurs (nodecraft.com « General Settings Overview », xgamingserver.com « server-settings »).
        // Chiffrement : gameserverkings.com et nodecraft.com (net.AllowEncryption dans [SystemSettings]).
        // Laissés dans « Fichiers de config » : la liste des joueurs (lignes PlayerProperties=(...) : propriétaire, admins,
        // liste blanche, bannis), ServerGuid (identité du serveur, à ne pas toucher), HeartbeatInterval (signal envoyé
        // à la liste des serveurs : le mettre à 0 fait disparaître le serveur) et ExitSemaphore (usage interne).
        // Le mode créatif n'est pas un réglage de fichier : il se met par la console (DSCreativeMode) et marque la partie.
        static void Game_astroneer(SetBuilder b)
        {
            b.DeclareFile("server", "ini", "Astro\\Saved\\Config\\WindowsServer\\AstroServerSettings.ini");
            b.DeclareFile("engine", "ini", "Astro\\Saved\\Config\\WindowsServer\\Engine.ini");

            const string S = "/Script/Astro.AstroServerSettings";

            // ------------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.In("server", S);
            b.Int("AutoSaveGameInterval", "Sauvegarde automatique toutes les (secondes)", 900, 60, 86400, "900 = 15 minutes.");
            b.Int("BackupSaveGamesInterval", "Copie de secours de la partie toutes les (secondes)", 7200, 60, 604800, "7200 = 2 heures. Les copies vont dans le dossier des sauvegardes.");
            b.Bool("DenyUnlistedPlayers", "Seuls les joueurs de la liste blanche peuvent entrer", false, "Les joueurs se rangent dans la liste (Whitelisted, Admin) depuis le jeu par le propriétaire, ou dans le fichier de config.");
            b.Int("PlayerActivityTimeout", "Expulser un joueur inactif au bout de (secondes)", 0, 0, 86400, "0 = jamais.");
            b.Text("ServerAdvertisedName", "Nom affiché dans la liste des serveurs", "", "Vide = le nom du serveur.");

            // ------------------------------------------------------------------ Partie et arrêt
            b.Cat("Partie et arrêt");
            b.Bool("bLoadAutoSave", "Recharger la dernière partie au démarrage", true, "Éteint : le serveur démarre sans reprendre la sauvegarde la plus récente.");
            b.Bool("bWaitForPlayersBeforeShutdown", "Attendre que les joueurs soient partis avant de s'arrêter", false);
            b.Bool("bDisableServerTravel", "Interdire au serveur de changer de partie en cours de route", false, "Bloque le chargement d'une autre partie pendant que le serveur tourne.");
            b.Bool("VerbosePlayerProperties", "Noter le détail de chaque joueur dans le fichier de config", false, "Ajoute le nom à la première et à la dernière connexion dans la liste des joueurs. Pratique pour s'y retrouver.");

            // ------------------------------------------------------------------ Performances
            b.Cat("Performances");
            b.Num("MaxServerFramerate", "Cadence du serveur avec des joueurs (images par seconde)", 30, 5, 120, "Plus haut = jeu plus fluide, processeur plus chargé.");
            b.Num("MaxServerIdleFramerate", "Cadence du serveur quand il est vide (images par seconde)", 3, 1, 120, "Garde-la basse : le serveur ne consomme presque rien quand personne ne joue.");

            // ------------------------------------------------------------------ Réseau
            b.Cat("Réseau");
            b.In("engine", "SystemSettings");
            b.Bool("net.AllowEncryption", "Connexions chiffrées", true, "Éteint : chaque joueur doit aussi écrire la même ligne dans son propre Engine.ini, sinon il ne peut pas entrer. À laisser allumé sous Windows.");
            b.In("engine", "/Script/OnlineSubsystemUtils.IpNetDriver");
            b.Int("MaxClientRate", "Débit maximum par joueur (octets par seconde)", 1000000, 10000, 10000000, "1000000 est la valeur conseillée par AstroLauncher. Trop bas = le jeu saccade quand la base est grande.");
            b.Int("MaxInternetClientRate", "Débit maximum par joueur par Internet (octets par seconde)", 1000000, 10000, 10000000, "À régler comme la ligne du dessus.");
        }
    }
}
