namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // Sons of the Forest : donnees\dedicatedserver.cfg (du JSON malgré l'extension).
        // Trois endroits : la racine, « GameSettings » (compte dans tous les modes) et « CustomGameModeSettings »
        // (lu seulement si GameMode vaut « Custom », et seulement à la création de la partie).
        // Les noms de clés contiennent des points (« GameSetting.Vail.EnemyHealth ») : format « jsonkey ».
        // Noms vérifiés sur le guide Steam d'Endnight « Dedicated Server Configuration Guide »
        // (steamcommunity.com/sharedfiles/filedetails/?id=2992700419, mis à jour le 15 janvier 2025) : fichier par défaut,
        // tableau des clés et bloc d'exemple CustomGameModeSettings, dont viennent la casse des valeurs et les valeurs par défaut.
        // Valeurs de GameSetting.Multiplayer.PvpDamage (absentes du tableau du guide) : low.ms/knowledgebase/sons-of-the-forest-server-configuration.
        // « OneHitToCutTrees » : écrit avec un s dans le bloc d'exemple du guide (le tableau du même guide l'écrit sans s).
        // Rien de laissé de côté : le fichier n'a ni tableau ni structure complexe. ownerswhitelist.txt (admins) est un fichier à part.
        static void Game_sotf(SetBuilder b)
        {
            b.DeclareFile("cfg", "jsonkey", "donnees\\dedicatedserver.cfg");

            // ------------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.Old("GameMode");
            b.Old("SaveInterval");
            b.Old("nettest");
            b.In("cfg", "GameSettings");
            b.Bool("Gameplay.TreeRegrowth", "Les arbres coupés repoussent", true, "Ils repoussent quand les joueurs dorment. Compte quelle que soit la difficulté.");
            b.Bool("Structure.Damage", "Les constructions peuvent être abîmées", true, "Compte quelle que soit la difficulté.");
            b.In("cfg", "CustomGameModeSettings");
            b.Bool("GameSetting.Vail.EnemySpawn", "Ennemis présents", true,
                "Ce réglage et tous ceux marqués « monde neuf » ne comptent que si la difficulté est « Personnalisée » (GameMode = Custom), et seulement à la création de la partie.").NewWorld();
            b.Choice("GameSetting.Vail.EnemyHealth", "Vie des ennemis", "Normal", null,
                "Low|Faible", "Normal|Normale", "High|Élevée").NewWorld();
            b.Choice("GameSetting.Vail.EnemyDamage", "Dégâts des ennemis", "Normal", null,
                "Low|Faibles", "Normal|Normaux", "High|Élevés").NewWorld();
            b.Choice("GameSetting.Multiplayer.PvpDamage", "Dégâts entre joueurs", "Normal", null,
                "Low|Faibles", "Normal|Normaux", "High|Élevés").NewWorld();
            b.Bool("GameSetting.Multiplayer.Cheats", "Triches autorisées", false, "Ouvre les commandes de triche de la console du jeu.").NewWorld();
            b.Choice("GameSetting.Environment.StartingSeason", "Saison de départ", "Summer", null,
                "Spring|Printemps", "Summer|Été", "Autumn|Automne", "Winter|Hiver").NewWorld();
            b.Choice("GameSetting.Environment.DayLength", "Durée des journées", "Default", null,
                "Short|Courte", "Default|Normale", "Long|Longue", "Realistic|Réaliste").NewWorld();

            // ------------------------------------------------------------------ Ennemis et animaux
            b.Cat("Ennemis et animaux");
            b.Choice("GameSetting.Vail.EnemyArmour", "Armure des ennemis", "Normal", null,
                "Low|Faible", "Normal|Normale", "High|Élevée").NewWorld();
            b.Choice("GameSetting.Vail.EnemyAggression", "Agressivité des ennemis", "Normal", null,
                "Low|Faible", "Normal|Normale", "High|Élevée").NewWorld();
            b.Choice("GameSetting.Vail.EnemySearchParties", "Fréquence des groupes d'ennemis qui te cherchent", "Normal", null,
                "Low|Rare", "Normal|Normale", "High|Fréquente").NewWorld();
            b.Choice("GameSetting.Vail.AnimalSpawnRate", "Quantité d'animaux", "Normal", null,
                "Low|Peu", "Normal|Normale", "High|Beaucoup").NewWorld();

            // ------------------------------------------------------------------ Environnement
            b.Cat("Saisons et météo");
            b.Choice("GameSetting.Environment.SeasonLength", "Durée des saisons", "Default", null,
                "Short|Courte", "Default|Normale", "Long|Longue", "Realistic|Réaliste").NewWorld();
            b.Choice("GameSetting.Environment.PrecipitationFrequency", "Fréquence de la pluie et de la neige", "Default", null,
                "Low|Rare", "Default|Normale", "High|Fréquente").NewWorld();

            // ------------------------------------------------------------------ Survie
            b.Cat("Survie");
            b.Choice("GameSetting.Survival.ConsumableEffects", "Dégâts quand on a faim ou soif", "Normal", null,
                "Normal|Normaux", "Hard|Sévères").NewWorld();
            b.Choice("GameSetting.Survival.PlayerStatsDamage", "Dégâts de la nourriture et des boissons avariées", "Off", null,
                "Off|Aucun", "Normal|Normaux", "Hard|Sévères").NewWorld();
            b.Choice("GameSetting.Survival.ColdPenalties", "Effets du froid", "Off", "Le froid ralentit la récupération de vie et d'endurance.",
                "Off|Aucun", "Normal|Normaux", "Hard|Sévères").NewWorld();
            b.Choice("GameSetting.Survival.StatRegenerationPenalty", "Récupération de vie et d'endurance ralentie", "Off", null,
                "Off|Non", "Normal|Un peu", "Hard|Beaucoup").NewWorld();
            b.Bool("GameSetting.Survival.ReducedFoodInContainers", "Moins de nourriture dans les caisses", false).NewWorld();
            b.Bool("GameSetting.Survival.SingleUseContainers", "Les caisses ne s'ouvrent qu'une fois", true, "Éteint : elles se remplissent à nouveau.").NewWorld();
            b.Bool("GameSetting.Survival.PlayersImmortalMode", "Tous les joueurs sont invincibles", false).NewWorld();

            // ------------------------------------------------------------------ Construction
            b.Cat("Construction");
            b.Choice("GameSetting.Survival.BuildingResistance", "Solidité des constructions face aux attaques", "Normal", null,
                "Low|Faible", "Normal|Normale", "High|Élevée").NewWorld();
            b.Bool("GameSetting.Survival.CreativeMode", "Mode créatif", false, "Construction libre, sans avoir à ramasser les matériaux.").NewWorld();
            b.Bool("GameSetting.Survival.OneHitToCutTrees", "Un seul coup pour abattre un arbre", false).NewWorld();
            b.Bool("GameSetting.FreeForm.ForcePlaceFullLoad", "Poser d'un clic tout ce qu'on porte", false, "Pierres, dalles de pierre, planchers de bois.").NewWorld();
            b.Bool("GameSetting.Construction.NoCuttingsSpawn", "Pas de chutes de bois quand on taille un rondin", false).NewWorld();

            // ------------------------------------------------------------------ Serveur
            b.Cat("Serveur");
            b.In("cfg");
            b.Bool("LanOnly", "Réseau local seulement", false, "Allumé : le serveur n'apparaît plus dans la liste publique, seulement chez toi.");
            b.Num("IdleDayCycleSpeed", "Vitesse du temps quand le serveur est vide (×)", 0, 0, 1, "0 = le temps s'arrête quand personne n'est connecté. 1 = il passe normalement.");
            b.Int("IdleTargetFramerate", "Images par seconde quand le serveur est vide", 5, 1, 60, "Plus bas = le PC travaille moins quand personne ne joue.");
            b.Int("ActiveTargetFramerate", "Images par seconde quand quelqu'un joue", 60, 10, 240, "Plus bas = moins de travail pour le PC, mais un jeu moins fluide.");
            b.Bool("TimestampLogEntries", "Heure devant chaque ligne du journal", true);
        }
    }
}
