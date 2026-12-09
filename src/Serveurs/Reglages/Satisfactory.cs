namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        /// <summary>Satisfactory 1.x : options de lancement + Game.ini / Engine.ini (satisfactory.wiki.gg « Dedicated servers » et guides d'hébergeurs).
        /// Pause auto, sauvegarde auto (intervalle), qualité réseau : rangés dans ServerSettings.&lt;port&gt;.sav (binaire),
        /// réglés dans le Gestionnaire de serveurs du jeu, donc absents ici.
        /// Débits : valeurs par défaut = celles du moteur Unreal (le jeu peut les changer de son côté).</summary>
        static void Game_satisfactory(SetBuilder b)
        {
            b.DeclareFile("arg", "arg", "");
            b.DeclareFile("game", "ini", "FactoryGame\\Saved\\Config\\WindowsServer\\Game.ini");
            b.DeclareFile("engine", "ini", "FactoryGame\\Saved\\Config\\WindowsServer\\Engine.ini");

            b.Cat("Essentiel");
            b.In("engine", "/Script/FactoryGame.FGSaveSession");
            b.Int("mNumRotatingAutosaves", "Sauvegardes automatiques gardées", 3, 1, 100, "Au-delà, la plus vieille est écrasée. L'écart entre deux sauvegardes se règle dans le Gestionnaire de serveurs du jeu.");
            b.In("arg");
            b.Bool("DisableSeasonalEvents", "Pas d'événements saisonniers (FICSMAS…)", false).Arg("-DisableSeasonalEvents");
            b.In("engine", "/Script/OnlineSubsystemUtils.IpNetDriver");
            b.Num("InitialConnectTimeout", "Temps laissé pour se connecter (secondes)", 30, 5, 3600, "Monte-le (ex. 120) si les joueurs sont éjectés pendant le chargement d'une grosse usine.");
            b.Num("ConnectionTimeout", "Joueur déconnecté après un silence de (secondes)", 30, 5, 3600, "Monte-le si des joueurs sont éjectés « Timeout » en pleine partie.");

            b.Cat("Fréquence réseau");
            b.Int("NetServerMaxTickRate", "Mises à jour par seconde (connexions directes)", 30, 10, 120, "Plus haut = plus fluide pour les joueurs, mais plus de processeur. Le serveur ne l'atteint que si le PC suit.");
            b.Int("LanServerMaxTickRate", "Mises à jour par seconde en réseau local (connexions directes)", 30, 10, 120);
            b.In("engine", "/Script/SocketSubsystemEpic.EpicNetDriver");
            b.Int("NetServerMaxTickRate", "Mises à jour par seconde (connexions via Epic)", 30, 10, 120, "Mets la même valeur que pour les connexions directes.");
            b.Int("LanServerMaxTickRate", "Mises à jour par seconde en réseau local (connexions via Epic)", 30, 10, 120);
            b.In("engine", "/Script/Engine.Engine");
            b.Int("NetClientTicksPerSecond", "Joueurs mis à jour par seconde", 30, 10, 120, "À monter avec les deux réglages ci-dessus.");

            b.Cat("Débit réseau");
            b.In("game", "/Script/Engine.GameNetworkManager");
            b.Int("TotalNetBandwidth", "Débit total du serveur (octets/s)", 32000, 1000, 1000000000, "Partagé entre tous les joueurs. 104857600 = 100 Mo/s.");
            b.Int("MaxDynamicBandwidth", "Débit maximum par joueur (octets/s)", 7000, 1000, 1000000000);
            b.Int("MinDynamicBandwidth", "Débit minimum par joueur (octets/s)", 4000, 1000, 1000000000);
            b.In("engine", "/Script/OnlineSubsystemUtils.IpNetDriver");
            b.Int("MaxClientRate", "Débit max vers un joueur en réseau local (octets/s, connexions directes)", 100000, 1000, 1000000000);
            b.Int("MaxInternetClientRate", "Débit max vers un joueur par Internet (octets/s, connexions directes)", 100000, 1000, 1000000000,
                "Monte-le si les joueurs voient les machines « sauter » dans une grosse usine.");
            b.In("engine", "/Script/SocketSubsystemEpic.EpicNetDriver");
            b.Int("MaxClientRate", "Débit max vers un joueur en réseau local (octets/s, connexions via Epic)", 100000, 1000, 1000000000);
            b.Int("MaxInternetClientRate", "Débit max vers un joueur par Internet (octets/s, connexions via Epic)", 100000, 1000, 1000000000);

            b.Cat("Lancement");
            b.In("arg");
            b.Text("multihome", "Adresse IP à écouter (multihome)", "", "Seulement si le PC a plusieurs cartes réseau : l'IP locale à utiliser. Vide = toutes.").Arg("-multihome={v}");
            b.Bool("DisablePacketRouting", "Désactiver le routage des paquets", false, "À n'allumer qu'en cas de souci de connexion. Coupé tout seul avec multihome.").Arg("-DisablePacketRouting");
        }
    }
}
