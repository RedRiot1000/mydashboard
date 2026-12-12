namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // Unturned (serveur dédié, appli Steam 1110390), identifiant de serveur « MyDashboard ».
        //
        // Deux fichiers :
        // - Servers\MyDashboard\Config.json (format « json ») : sections Browser, Server, UnityEvents et Normal.*
        //   ATTENTION : depuis la 3.25.8.0 le jeu lit Config.txt (format .dat) et non plus Config.json.
        //   Config.json n'est relu à chaque démarrage que si le serveur est lancé avec l'argument
        //   -UseLegacyJsonGameplayConfig (sinon il est converti une seule fois en Config_NormalDifficulty.txt puis ignoré).
        //   Avec cet argument, un Config.json partiel suffit : les clés absentes gardent leur valeur par défaut.
        // - Servers\MyDashboard\Server\Commands.dat (format « cfg ») : seulement les commandes à valeur simple
        //   (Perspective, Mode, Cycle, Queue_Size, Chatrate). Les lignes « // » sont ignorées par le jeu, donc le bloc
        //   de MyDashboard passe tel quel. Laissés de côté car le format « cfg » ne sait pas les écrire :
        //   les commandes sans valeur (PvE, Cheats, Filter, Gold, Hide_Admins, Sync, Whitelisted : la simple présence
        //   de la ligne les active, « PvE 0 » activerait quand même le PvE) et les commandes à texte, que « cfg » met
        //   entre guillemets (Welcome, Loadout, Votify, Log, Decay, Bind).
        //
        // Seule la section « Normal » (mode par défaut) est déclarée. Easy et Hard ont exactement les mêmes clés
        // (Items, Vehicles, Zombies, Animals, Barricades, Structures, Players, Objects, Events, Gameplay) et se règlent
        // pareil, à la main, dans Config.json. Les valeurs par défaut ci-dessous sont celles du mode Normal.
        // Avec le Config.json d'ancienne génération, une carte peut remplacer un réglage resté à sa valeur par défaut
        // (argument -NoLevelConfigOverrides pour l'empêcher).
        //
        // Laissés de côté (tableaux ou structures) : Browser.Links, Server.Scheduled_Shutdown_Warnings,
        // Server.Update_Shutdown_Warnings. Déjà gérés par MyDashboard : Name, Port, MaxPlayers, Password, Map, Owner,
        // Browser.Login_Token.
        //
        // Noms vérifiés sur : docs.smartlydressedgames.com (Server Configuration, Setting up a Server, Fake IP,
        // Game Server Login Tokens, dépôt SmartlyDressedGames/Unturned-Docs) et sur le dépôt
        // Unturned-Datamining/Unturned-Datamining (classes ConfigData, BrowserConfigData, ServerConfigData,
        // UnityEventConfigData, ItemsConfigData, VehiclesConfigData, ZombiesConfigData, AnimalsConfigData,
        // BarricadesConfigData, StructuresConfigData, PlayersConfigData, ObjectConfigData, EventsConfigData,
        // GameplayConfigData, Command*.cs et Localization\English\Server).
        static void Game_unturned(SetBuilder b)
        {
            b.DeclareFile("config", "json", "Servers\\MyDashboard\\Config.json");
            b.DeclareFile("commands", "cfg", "Servers\\MyDashboard\\Server\\Commands.dat");

            // ------------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.In("commands");
            b.Choice("Mode", "Difficulté", "Normal",
                "Tous les réglages de cette page règlent le mode Normal. En Facile ou Difficile ils ne comptent plus : il faut alors modifier les sections Easy ou Hard de Config.json à la main.",
                "Easy|Facile", "Normal|Normale", "Hard|Difficile");
            b.Choice("Perspective", "Vue des joueurs", "Both", null,
                "Both|Première et troisième personne", "First|Première personne seulement", "Third|Troisième personne seulement",
                "Vehicle|Troisième personne en véhicule seulement");
            b.Int("Cycle", "Durée d'un jour et d'une nuit (secondes)", 3600, 60, 1000000, "3600 = une heure pour un jour complet. Sans effet sur les cartes d'arène et de horde.");
            b.In("config", "Normal.Items");
            b.Num("Spawn_Chance", "Quantité d'objets à ramasser sur la carte", 0.35, 0, 1, "De 0 à 1 : part des emplacements d'objets qui sont remplis. 1 = du butin partout.");
            b.In("config", "Normal.Zombies");
            b.Num("Spawn_Chance", "Quantité de zombies", 0.25, 0, 1, "De 0 à 1 : part des emplacements de zombies utilisés.");
            b.Num("Damage_Multiplier", "Dégâts des zombies (×)", 1, 0, 100);
            b.In("config", "Normal.Players");
            b.Num("Experience_Multiplier", "Expérience gagnée (×)", 1, 0, 1000);
            b.Num("Lose_Items_PvE", "Chance de perdre chaque objet quand un zombie te tue", 1, 0, 1, "De 0 à 1. 0 = on garde tout son sac.");
            b.Bool("Lose_Clothes_PvE", "On perd ses vêtements quand un zombie te tue", true, "Perdre un sac ou une veste fait tomber ce qu'il y a dedans.");
            b.Bool("Lose_Weapons_PvE", "On perd ses armes en main quand un zombie te tue", true);
            b.In("config", "Normal.Gameplay");
            b.Bool("Friendly_Fire", "Tir ami dans un groupe", false);
            b.Bool("Chart", "Carte papier toujours disponible", false, "Sans avoir besoin de trouver l'objet en jeu.");
            b.Bool("Satellite", "Carte GPS toujours disponible", false, "Sans avoir besoin de trouver l'objet en jeu.");
            b.In("config", "Normal.Events");
            b.Bool("Use_Airdrops", "Largages de caisses par avion", true);

            // ------------------------------------------------------------------ Objets et butin
            b.Cat("Objets et butin");
            b.In("config", "Normal.Items");
            b.Num("Respawn_Time", "Délai de réapparition d'un objet (secondes)", 100, 1, 1000000, "Tant qu'il manque des objets sur la carte, un nouveau apparaît à peu près à ce rythme.");
            b.Num("Despawn_Dropped_Time", "Un objet jeté par un joueur disparaît après (secondes)", 600, 1, 1000000);
            b.Num("Despawn_Natural_Time", "Un objet que personne ne ramasse disparaît après (secondes)", 900, 1, 1000000);
            b.Num("Quality_Full_Chance", "Chance qu'un objet apparaisse en parfait état", 0.1, 0, 1, "De 0 à 1.");
            b.Num("Quality_Multiplier", "État des objets qui ne sont pas parfaits (×)", 1, 0, 1);
            b.Num("Gun_Bullets_Full_Chance", "Chance qu'une arme apparaisse chargée à fond", 0.05, 0, 1, "De 0 à 1.");
            b.Num("Gun_Bullets_Multiplier", "Munitions dans les armes pas pleines (×)", 0.25, 0, 1);
            b.Num("Magazine_Bullets_Full_Chance", "Chance qu'un chargeur apparaisse plein", 0.05, 0, 1, "De 0 à 1.");
            b.Num("Magazine_Bullets_Multiplier", "Munitions dans les chargeurs pas pleins (×)", 0.5, 0, 1);
            b.Num("Crate_Bullets_Full_Chance", "Chance qu'une boîte de munitions apparaisse pleine", 0.05, 0, 1, "De 0 à 1.");
            b.Num("Crate_Bullets_Multiplier", "Munitions dans les boîtes pas pleines (×)", 1, 0, 1);
            b.Bool("Has_Durability", "Les objets s'usent", true, "Éteint : tout apparaît en parfait état et ne s'abîme jamais. Les réglages d'usure plus bas ne comptent alors plus.");
            b.Bool("Food_Spawns_At_Full_Quality", "La nourriture apparaît toujours en parfait état", false);
            b.Bool("Water_Spawns_At_Full_Quality", "Les boissons apparaissent toujours en parfait état", false);
            b.Bool("Clothing_Spawns_At_Full_Quality", "Les vêtements apparaissent toujours en parfait état", false);
            b.Bool("Weapons_Spawn_At_Full_Quality", "Les armes apparaissent toujours en parfait état", false);
            b.Bool("Default_Spawns_At_Full_Quality", "Les autres objets apparaissent toujours en parfait état", false);
            b.Bool("Clothing_Has_Durability", "Les vêtements s'abîment quand on prend des coups", true);
            b.Bool("Weapons_Have_Durability", "Les armes s'usent quand on s'en sert", true);
            b.In("config", "Normal.Objects");
            b.Num("Resource_Drops_Multiplier", "Ressources données par les arbres et les rochers (×)", 1, 0, 100);
            b.Num("Resource_Reset_Multiplier", "Temps de repousse des arbres, rochers et buissons (×)", 1, 0, 100, "Plus haut = repousse plus lente.");
            b.Num("Fuel_Reset_Multiplier", "Temps de remplissage des pompes à essence (×)", 1, 0, 100, "Plus haut = plus lent.");
            b.Num("Water_Reset_Multiplier", "Temps de remplissage des points d'eau (×)", 1, 0, 100, "Plus haut = plus lent.");
            b.Num("Rubble_Reset_Multiplier", "Temps de réparation du décor cassable (×)", 1, 0, 100, "Clôtures, vitres, etc. Plus haut = plus lent.");
            b.Num("Binary_State_Reset_Multiplier", "Temps avant que les frigos et portes du décor se referment (×)", 1, 0, 100);
            b.Bool("Allow_Holiday_Drops", "Les objets de fête donnent du butin spécial", true, "Par exemple les cadeaux de Noël qui contiennent des armes.");
            b.Bool("Items_Obstruct_Tree_Respawns", "Une construction posée sur une souche empêche l'arbre de repousser", true);

            // ------------------------------------------------------------------ Zombies
            b.Cat("Zombies");
            b.In("config", "Normal.Zombies");
            b.Num("Armor_Multiplier", "Dégâts reçus par les zombies (×)", 1, 0, 100, "0,5 = ils encaissent deux fois mieux.");
            b.Num("Backstab_Multiplier", "Dégâts d'une attaque dans le dos (×)", 1.25, 0, 100);
            b.Num("NonHeadshot_Armor_Multiplier", "Dégâts hors de la tête (×)", 1, 0, 100, "0 = seuls les tirs à la tête tuent.");
            b.Num("Loot_Chance", "Chance qu'un zombie laisse un objet", 0.5, 0, 1, "De 0 à 1.");
            b.Int("Min_Drops", "Objets laissés par un zombie (minimum)", 1, 0, 100);
            b.Int("Max_Drops", "Objets laissés par un zombie (maximum)", 1, 0, 100);
            b.Int("Min_Mega_Drops", "Objets laissés par un méga zombie (minimum)", 5, 0, 100);
            b.Int("Max_Mega_Drops", "Objets laissés par un méga zombie (maximum)", 5, 0, 100);
            b.Int("Min_Boss_Drops", "Objets laissés par un boss (minimum)", 8, 0, 100);
            b.Int("Max_Boss_Drops", "Objets laissés par un boss (maximum)", 10, 0, 100);
            b.Num("Respawn_Day_Time", "Réapparition d'un zombie tué (secondes)", 360, 0, 1000000);
            b.Num("Respawn_Night_Time", "Réapparition pendant la pleine lune (secondes)", 30, 0, 1000000);
            b.Num("Respawn_Beacon_Time", "Réapparition pendant une balise de horde (secondes)", 0, 0, 1000000);
            b.Num("Quest_Boss_Respawn_Interval", "Délai entre deux boss de quête (secondes)", 600, 0, 1000000);
            b.Bool("Slow_Movement", "Zombies plus lents", false);
            b.Bool("Can_Stun", "On peut étourdir les zombies", true);
            b.Bool("Only_Critical_Stuns", "Seuls les coups critiques étourdissent", false, "Par exemple une attaque dans le dos.");
            b.Bool("Weapons_Use_Player_Damage", "Les armes font aux zombies les mêmes dégâts qu'aux joueurs", false);
            b.Bool("Can_Target_Barricades", "Les zombies attaquent les barricades qui les bloquent", true);
            b.Bool("Can_Target_Structures", "Les zombies attaquent les murs et planchers qui les bloquent", true);
            b.Bool("Can_Target_Vehicles", "Les zombies attaquent les véhicules qui les bloquent", true);
            b.Bool("Can_Target_Objects", "Les zombies attaquent le décor qui les bloque", true, "Clôtures, etc.");
            b.Num("Crawler_Chance", "Chance de zombie rampant", 0.15, 0, 1, "De 0 à 1.");
            b.Num("Sprinter_Chance", "Chance de zombie coureur", 0.15, 0, 1, "De 0 à 1.");
            b.Num("Flanker_Chance", "Chance de zombie furtif", 0.025, 0, 1, "De 0 à 1.");
            b.Num("Burner_Chance", "Chance de zombie enflammé", 0.025, 0, 1, "De 0 à 1.");
            b.Num("Acid_Chance", "Chance de zombie cracheur d'acide", 0.025, 0, 1, "De 0 à 1.");
            b.Num("Spirit_Chance", "Chance de zombie fantôme", 0, 0, 1, "De 0 à 1.");
            b.Num("Boss_Electric_Chance", "Chance de boss électrique", 0, 0, 1, "De 0 à 1.");
            b.Num("Boss_Wind_Chance", "Chance de boss qui frappe le sol", 0, 0, 1, "De 0 à 1.");
            b.Num("Boss_Fire_Chance", "Chance de boss cracheur de feu", 0, 0, 1, "De 0 à 1.");
            b.Num("DL_Red_Volatile_Chance", "Chance de Volatile rouge (Dying Light)", 0, 0, 1, "De 0 à 1.");
            b.Num("DL_Blue_Volatile_Chance", "Chance de Volatile bleu (Dying Light)", 0, 0, 1, "De 0 à 1.");
            b.Num("Boss_Elver_Stomper_Chance", "Chance du boss final d'Elver", 0, 0, 1, "De 0 à 1.");
            b.Num("Boss_Kuwait_Chance", "Chance du boss final de Kuwait", 0, 0, 1, "De 0 à 1.");
            b.Num("Full_Moon_Experience_Multiplier", "Expérience par zombie à la pleine lune (×)", 2, 0, 1000);
            b.Num("Beacon_Experience_Multiplier", "Expérience par zombie pendant une balise de horde (×)", 1, 0, 1000);
            b.Num("Beacon_Rewards_Multiplier", "Butin d'une balise de horde (×)", 1, 0, 100);
            b.Int("Beacon_Max_Rewards", "Butin maximum d'une balise de horde (objets)", 0, 0, 100000, "0 = pas de limite.");
            b.Int("Beacon_Max_Participants", "Joueurs comptés au maximum pour le butin d'une balise", 0, 0, 255, "0 = pas de limite.");

            // ------------------------------------------------------------------ Animaux et véhicules
            b.Cat("Animaux et véhicules");
            b.In("config", "Normal.Animals");
            b.Num("Respawn_Time", "Réapparition d'un animal tué (secondes)", 180, 0, 1000000);
            b.Num("Damage_Multiplier", "Dégâts des animaux (×)", 1, 0, 100);
            b.Num("Armor_Multiplier", "Dégâts reçus par les animaux (×)", 1, 0, 100);
            b.Bool("Weapons_Use_Player_Damage", "Les armes font aux animaux les mêmes dégâts qu'aux joueurs", false);
            b.Int("Max_Instances_Tiny", "Animaux au maximum sur une carte minuscule", 4, 0, 10000);
            b.Int("Max_Instances_Small", "Animaux au maximum sur une petite carte", 8, 0, 10000);
            b.Int("Max_Instances_Medium", "Animaux au maximum sur une carte moyenne", 16, 0, 10000);
            b.Int("Max_Instances_Large", "Animaux au maximum sur une grande carte", 32, 0, 10000);
            b.Int("Max_Instances_Insane", "Animaux au maximum sur une carte géante", 64, 0, 10000);
            b.In("config", "Normal.Vehicles");
            b.Num("Has_Battery_Chance", "Chance qu'un véhicule ait une batterie", 0.8, 0, 1, "De 0 à 1.");
            b.Num("Min_Battery_Charge", "Charge de la batterie (minimum)", 0.5, 0, 1, "De 0 à 1.");
            b.Num("Max_Battery_Charge", "Charge de la batterie (maximum)", 0.75, 0, 1, "De 0 à 1.");
            b.Num("Has_Tire_Chance", "Chance d'avoir un pneu sur chaque roue", 0.85, 0, 1, "De 0 à 1.");
            b.Num("Respawn_Time", "Un véhicule détruit ou noyé disparaît après (secondes)", 300, 0, 1000000);
            b.Num("Decay_Time", "Un véhicule abandonné commence à s'abîmer après (secondes)", 604800, 0, 100000000, "604800 = 7 jours.");
            b.Num("Decay_Damage_Per_Second", "Dégâts par seconde d'un véhicule abandonné", 0.1, 0, 1000);
            b.Num("Unlocked_After_Seconds_In_Safezone", "Un véhicule verrouillé laissé en zone sûre se déverrouille après (secondes)", 3600, 0, 100000000);
            b.Num("Armor_Multiplier", "Dégâts reçus par les véhicules (×)", 1, 0, 100);
            b.Num("Child_Explosion_Armor_Multiplier", "Dégâts d'explosion au véhicule quand une barricade fait écran (×)", 1, 0, 100);
            b.Num("Gun_Lowcal_Damage_Multiplier", "Dégâts des armes légères aux véhicules (×)", 1, 0, 100);
            b.Num("Gun_Highcal_Damage_Multiplier", "Dégâts des armes lourdes aux véhicules (×)", 1, 0, 100);
            b.Num("Melee_Damage_Multiplier", "Dégâts au corps à corps aux véhicules (×)", 1, 0, 100);
            b.Num("Melee_Repair_Multiplier", "Réparation des véhicules au chalumeau (×)", 1, 0, 100);
            b.Int("Min_Natural_Vehicles", "Véhicules de la carte au minimum", 16, 0, 10000, "En dessous, le jeu en fait réapparaître. Ne dépasse jamais le maximum de la carte.");
            b.Int("Max_Instances_Tiny", "Véhicules au maximum sur une carte minuscule", 4, 0, 10000);
            b.Int("Max_Instances_Small", "Véhicules au maximum sur une petite carte", 8, 0, 10000);
            b.Int("Max_Instances_Medium", "Véhicules au maximum sur une carte moyenne", 16, 0, 10000);
            b.Int("Max_Instances_Large", "Véhicules au maximum sur une grande carte", 32, 0, 10000);
            b.Int("Max_Instances_Insane", "Véhicules au maximum sur une carte géante", 64, 0, 10000);

            // ------------------------------------------------------------------ Survie des joueurs
            b.Cat("Survie des joueurs");
            b.In("config", "Normal.Players");
            b.Num("Armor_Multiplier", "Dégâts reçus par les joueurs (×)", 1, 0, 100, "0,5 = on encaisse deux fois mieux.");
            b.Num("Detect_Radius_Multiplier", "Distance à laquelle zombies et animaux te repèrent (×)", 1, 0, 100);
            b.Int("Health_Default", "Vie au départ", 100, 1, 100);
            b.Int("Food_Default", "Nourriture au départ", 100, 0, 100);
            b.Int("Water_Default", "Eau au départ", 100, 0, 100);
            b.Int("Virus_Default", "Immunité au départ", 100, 0, 100);
            b.Int("Health_Regen_Min_Food", "Nourriture minimum pour que la vie remonte", 90, 0, 100);
            b.Int("Health_Regen_Min_Water", "Eau minimum pour que la vie remonte", 90, 0, 100);
            b.Int("Health_Regen_Ticks", "Lenteur de la remontée de vie", 60, 1, 100000, "Plus haut = plus lent.");
            b.Int("Food_Use_Ticks", "Lenteur de la faim", 300, 1, 100000, "Plus haut = on a faim moins vite.");
            b.Int("Food_Damage_Ticks", "Lenteur de la mort de faim", 15, 1, 100000, "Plus haut = on meurt moins vite.");
            b.Int("Water_Use_Ticks", "Lenteur de la soif", 270, 1, 100000, "Plus haut = on a soif moins vite.");
            b.Int("Water_Damage_Ticks", "Lenteur de la mort de soif", 20, 1, 100000, "Plus haut = on meurt moins vite.");
            b.Int("Virus_Infect", "Immunité sous laquelle l'infection s'aggrave toute seule", 50, 0, 100);
            b.Int("Virus_Use_Ticks", "Lenteur de la baisse d'immunité", 125, 1, 100000, "Plus haut = plus lent.");
            b.Int("Virus_Damage_Ticks", "Lenteur de la mort par infection", 25, 1, 100000, "Plus haut = on meurt moins vite.");
            b.Bool("Can_Hurt_Legs", "Dégâts de chute", true);
            b.Bool("Can_Break_Legs", "On peut se casser les jambes en tombant", true);
            b.Bool("Can_Fix_Legs", "Les jambes cassées guérissent toutes seules", true);
            b.Int("Leg_Regen_Ticks", "Lenteur de la guérison des jambes", 750, 1, 100000, "Plus haut = plus lent.");
            b.Bool("Can_Start_Bleeding", "Les blessures font saigner", true);
            b.Bool("Can_Stop_Bleeding", "Le saignement s'arrête tout seul", true);
            b.Int("Bleed_Regen_Ticks", "Lenteur de l'arrêt du saignement", 750, 1, 100000, "Plus haut = plus lent.");
            b.Int("Bleed_Damage_Ticks", "Lenteur de la perte de vie en saignant", 10, 1, 100000, "Plus haut = on perd sa vie moins vite.");
            b.Bool("Allow_Instakill_Headshots", "Les fusils de précision tuent d'un tir à la tête malgré le casque", false);
            b.Num("Ray_Aggressor_Distance", "Distance d'un tir pour être compté comme agresseur (mètres)", 8, 0, 1000, "Une balle qui passe plus près que ça d'un joueur fait du tireur l'agresseur.");
            b.Bool("Allow_Per_Character_Saves", "Une sauvegarde différente par personnage", false);
            b.Bool("Enable_Terrain_Color_Kick", "Expulser les joueurs dont la couleur de peau imite le terrain", true, "Contre le camouflage abusif.");

            // ------------------------------------------------------------------ Mort et compétences
            b.Cat("Mort et compétences");
            b.Num("Lose_Items_PvP", "Chance de perdre chaque objet quand un joueur te tue", 1, 0, 1, "De 0 à 1. 0 = on garde tout son sac.");
            b.Bool("Lose_Clothes_PvP", "On perd ses vêtements quand un joueur te tue", true);
            b.Bool("Lose_Weapons_PvP", "On perd ses armes en main quand un joueur te tue", true);
            b.Num("Lose_Experience_PvP", "Part de l'expérience gardée quand un joueur te tue", 0.5, 0, 1, "De 0 à 1. 1 = on garde tout.");
            b.Num("Lose_Experience_PvE", "Part de l'expérience gardée quand un zombie te tue", 0.5, 0, 1, "De 0 à 1. 1 = on garde tout.");
            b.Num("Lose_Skills_PvP", "Part des compétences gardée quand un joueur te tue", 1, 0, 1, "De 0 à 1. 1 = on garde tout.");
            b.Num("Lose_Skills_PvE", "Part des compétences gardée quand un zombie te tue", 1, 0, 1, "De 0 à 1. 1 = on garde tout.");
            b.Int("Lose_Skill_Levels_PvP", "Niveaux de compétence perdus quand un joueur te tue", 1, 0, 10);
            b.Int("Lose_Skill_Levels_PvE", "Niveaux de compétence perdus quand un zombie te tue", 1, 0, 10);
            b.Num("Skill_Cost_Multiplier", "Prix des compétences (×)", 1, 0, 100);
            b.Bool("Spawn_With_Max_Skills", "Toutes les compétences au maximum dès le départ", false);
            b.Bool("Spawn_With_Stamina_Skills", "Compétences d'endurance au maximum dès le départ", false, "Cardio, plongée, exercice et parkour.");
            b.Bool("Skillset_Reduces_Skill_Cost", "Les compétences de sa spécialité coûtent moitié prix", true);
            b.Bool("Skillset_Prevents_Skill_Loss", "Les compétences de sa spécialité ne se perdent pas à la mort", true);
            b.Bool("Prevent_Level_Skill_Overrides", "Empêcher la carte de changer les compétences", false, "Niveaux de départ, prix et niveaux maximum.");
            b.In("config", "Normal.Gameplay");
            b.Int("Timer_Respawn", "Attente avant de réapparaître (secondes)", 10, 0, 3600);
            b.Int("Timer_Home", "Attente avant de réapparaître à son lit (secondes)", 30, 0, 3600);
            b.Int("Timer_Exit", "Attente pour quitter le serveur par le menu (secondes)", 10, 0, 60, "Empêche de fuir un combat en se déconnectant.");
            b.Bool("Can_Suicide", "On peut se suicider depuis le menu", true);

            // ------------------------------------------------------------------ Constructions
            b.Cat("Constructions");
            b.In("config", "Normal.Barricades");
            b.Int("Decay_Time", "Les barricades d'un joueur absent disparaissent après (secondes)", 604800, 0, 100000000, "604800 = 7 jours. 0 = jamais.");
            b.Num("Armor_Lowtier_Multiplier", "Dégâts reçus par les barricades fragiles (×)", 1, 0, 100);
            b.Num("Armor_Hightier_Multiplier", "Dégâts reçus par les barricades solides (×)", 0.5, 0, 100);
            b.Num("Gun_Lowcal_Damage_Multiplier", "Dégâts des armes légères aux barricades (×)", 1, 0, 100);
            b.Num("Gun_Highcal_Damage_Multiplier", "Dégâts des armes lourdes aux barricades (×)", 1, 0, 100);
            b.Num("Melee_Damage_Multiplier", "Dégâts au corps à corps aux barricades (×)", 1, 0, 100);
            b.Num("Melee_Repair_Multiplier", "Réparation des barricades au chalumeau (×)", 1, 0, 100);
            b.Bool("Allow_Item_Placement_On_Vehicle", "On peut construire sur son véhicule", true);
            b.Bool("Allow_Trap_Placement_On_Vehicle", "On peut poser des pièges sur son véhicule", true, "Barbelés, etc.");
            b.Num("Max_Item_Distance_From_Hull", "Distance maximum d'une construction par rapport au véhicule (mètres)", 64, 0, 1000);
            b.Num("Max_Trap_Distance_From_Hull", "Distance maximum d'un piège par rapport au véhicule (mètres)", 16, 0, 1000);
            b.In("config", "Normal.Structures");
            b.Int("Decay_Time", "Les murs et planchers d'un joueur absent disparaissent après (secondes)", 604800, 0, 100000000, "604800 = 7 jours. 0 = jamais.");
            b.Num("Armor_Lowtier_Multiplier", "Dégâts reçus par les murs fragiles (×)", 1, 0, 100);
            b.Num("Armor_Hightier_Multiplier", "Dégâts reçus par les murs solides (×)", 0.5, 0, 100);
            b.Num("Gun_Lowcal_Damage_Multiplier", "Dégâts des armes légères aux murs (×)", 1, 0, 100);
            b.Num("Gun_Highcal_Damage_Multiplier", "Dégâts des armes lourdes aux murs (×)", 1, 0, 100);
            b.Num("Melee_Damage_Multiplier", "Dégâts au corps à corps aux murs (×)", 1, 0, 100);
            b.Num("Melee_Repair_Multiplier", "Réparation des murs au chalumeau (×)", 1, 0, 100);
            b.In("config", "Normal.Gameplay");
            b.Bool("Bypass_Buildable_Mobility", "Tourelles et lits autorisés sur les véhicules", false);
            b.Bool("Bypass_No_Building_Zones", "On peut construire dans les zones interdites à la construction", false);
            b.Bool("Bypass_Building_In_Safezones", "On peut construire dans les zones sûres", false);
            b.Bool("Allow_Freeform_Buildables", "Constructions à placement libre autorisées", true);
            b.Bool("Allow_Freeform_Buildables_On_Vehicles", "Constructions à placement libre autorisées sur les véhicules", true);
            b.Int("Repair_Level_Max", "Niveau de réparation maximum utilisable", 3, 0, 10, "Les recettes de réparation qui demandent plus sont bloquées.");
            b.Bool("Enable_Workstation_Requirements", "Certaines recettes demandent un établi à proximité", true);

            // ------------------------------------------------------------------ Règles de jeu
            b.Cat("Règles de jeu");
            b.Bool("Hitmarkers", "Marqueur quand on touche une cible", true);
            b.Bool("Crosshair", "Viseur à l'écran avec une arme à feu", true);
            b.Bool("Ballistics", "Les balles tombent et mettent du temps à arriver", true);
            b.Bool("Compass", "Boussole toujours affichée", false, "Sans avoir besoin de trouver l'objet en jeu.");
            b.Bool("Group_Map", "Les membres du groupe se voient sur la carte", true);
            b.Bool("Group_HUD", "Le nom des membres du groupe se voit à travers les murs", true);
            b.Bool("Group_Player_List", "Les groupes apparaissent dans la liste des joueurs", true);
            b.Bool("Allow_Static_Groups", "Les groupes Steam servent de groupes en jeu", true);
            b.Bool("Allow_Dynamic_Groups", "Les joueurs peuvent créer des groupes en jeu", true);
            b.Bool("Allow_Lobby_Groups", "Groupe créé automatiquement pour les joueurs d'un même salon Steam", true, "Demande aussi les groupes créés en jeu.");
            b.Int("Max_Group_Members", "Membres au maximum dans un groupe créé en jeu", 0, 0, 255, "0 = pas de limite.");
            b.Int("Timer_Leave_Group", "Délai pour quitter un groupe (secondes)", 30, 0, 3600, "Laisse le temps aux autres de se mettre à l'abri.");
            b.Bool("Allow_Shoulder_Camera", "Caméra décalée sur l'épaule en troisième personne", true, "Éteint : la caméra reste centrée sur le personnage.");
            b.Bool("Allow_Holidays", "Décorations et tenues de fête (Halloween, Noël)", true);
            b.Bool("Enable_Damage_Flinch", "La visée sursaute quand on prend un coup", true);
            b.Bool("Enable_Explosion_Camera_Shake", "L'écran tremble près des explosions", true);
            b.Bool("Disable_Motion_Sickness_Options", "Ignorer les options de confort des joueurs", false, "Sursaut, tremblement d'écran et balancement de l'arme deviennent obligatoires.");
            b.Bool("Disable_Foliage_Off", "Obliger les joueurs à afficher l'herbe", false, "Empêche de couper la végétation pour mieux voir les autres.");
            b.Bool("Use_2D_Scope_Overlay", "Lunettes de visée à l'ancienne (image plate)", false, "Utile pour d'anciennes lunettes de mods.");
            b.Num("FirstPerson_RecoilMultiplier", "Recul en première personne (×)", 1, 0, 100);
            b.Num("FirstPerson_AimingRecoilMultiplier", "Recul en visant en première personne (×)", 1, 0, 100);
            b.Num("FirstPerson_AimingZoomRecoilReduction", "Baisse du recul avec le zoom de la lunette", 0, 0, 1);
            b.Num("ThirdPerson_RecoilMultiplier", "Recul en troisième personne (×)", 2, 0, 100);
            b.Num("ThirdPerson_SpreadMultiplier", "Imprécision des tirs en troisième personne (×)", 2, 0, 100);
            b.Num("Viewmodel_AimingJumpLandMultiplier", "Mouvement de l'arme en sautant pendant la visée", 1, 0, 1, "De 0 à 1.");
            b.Num("Viewmodel_AimingMisalignmentMultiplier", "Mouvement des bras pendant la visée", 0.5, 0, 1, "De 0 à 1.");
            b.Num("Explosion_Launch_Speed_Multiplier", "Projection des joueurs par les explosions (×)", 1, 0, 100);
            b.Num("AirStrafing_Acceleration_Multiplier", "Changement de direction en l'air (×)", 1, 0, 100);
            b.Num("AirStrafing_Deceleration_Multiplier", "Ralentissement en l'air (×)", 1, 0, 100);
            b.Bool("Enable_Fishing_Catch_Challenge", "Mini-jeu à réussir pour attraper un poisson", true, "Seulement sur les cartes et cannes qui le gèrent.");
            b.Num("Min_Fishing_Bite_Interval", "Attente avant qu'un poisson morde (minimum, secondes)", 48, 0, 100000);
            b.Num("Max_Fishing_Bite_Interval", "Attente avant qu'un poisson morde (maximum, secondes)", 60, 0, 100000);
            b.Num("Fishing_MaxStrength_Bite_Interval_Multiplier", "Attente du poisson avec un lancer à pleine force (×)", 0.3, 0, 10);

            // ------------------------------------------------------------------ Météo, largages et arène
            b.Cat("Météo, largages et arène");
            b.In("config", "Normal.Events");
            b.Num("Airdrop_Frequency_Min", "Jours de jeu entre deux largages (minimum)", 0.8, 0, 1000);
            b.Num("Airdrop_Frequency_Max", "Jours de jeu entre deux largages (maximum)", 6.5, 0, 1000);
            b.Num("Airdrop_Speed", "Vitesse de l'avion de largage (mètres par seconde)", 128, 1, 10000, "Plus lent = plus de temps pour le suivre.");
            b.Num("Airdrop_Force", "Freinage de la caisse en chute", 9.5, 0, 1000, "Plus haut = la caisse met plus longtemps à toucher le sol.");
            b.Num("Weather_Frequency_Multiplier", "Temps entre deux intempéries (×)", 1, 0, 1000, "Plus bas = il pleut plus souvent.");
            b.Num("Weather_Duration_Multiplier", "Durée des intempéries (×)", 1, 0, 1000, "0 = jamais de pluie ni de neige.");
            b.Num("Rain_Frequency_Min", "Jours de jeu entre deux pluies (minimum)", 2.3, 0, 1000, "Seulement pour les anciennes cartes.");
            b.Num("Rain_Frequency_Max", "Jours de jeu entre deux pluies (maximum)", 5.6, 0, 1000, "Seulement pour les anciennes cartes.");
            b.Num("Rain_Duration_Min", "Durée d'une pluie (minimum, jours de jeu)", 0.05, 0, 1000, "Seulement pour les anciennes cartes.");
            b.Num("Rain_Duration_Max", "Durée d'une pluie (maximum, jours de jeu)", 0.15, 0, 1000, "Seulement pour les anciennes cartes. 0 = pas de pluie.");
            b.Num("Snow_Frequency_Min", "Jours de jeu entre deux chutes de neige (minimum)", 1.3, 0, 1000, "Seulement pour les anciennes cartes.");
            b.Num("Snow_Frequency_Max", "Jours de jeu entre deux chutes de neige (maximum)", 4.6, 0, 1000, "Seulement pour les anciennes cartes.");
            b.Num("Snow_Duration_Min", "Durée d'une chute de neige (minimum, jours de jeu)", 0.2, 0, 1000, "Seulement pour les anciennes cartes.");
            b.Num("Snow_Duration_Max", "Durée d'une chute de neige (maximum, jours de jeu)", 0.5, 0, 1000, "Seulement pour les anciennes cartes. 0 = pas de neige.");
            b.Int("Arena_Min_Players", "Arène : équipes minimum pour lancer un match", 2, 1, 255);
            b.Int("Arena_Clear_Timer", "Arène : délai avant l'envoi des joueurs dans l'arène (secondes)", 5, 0, 3600);
            b.Int("Arena_Finale_Timer", "Arène : pause après l'annonce du gagnant (secondes)", 10, 0, 3600);
            b.Int("Arena_Restart_Timer", "Arène : entracte avant le match suivant (secondes)", 15, 0, 3600);
            b.Int("Arena_Compactor_Delay_Timer", "Arène : délai avant que le cercle commence à rétrécir (secondes)", 1, 0, 3600);
            b.Int("Arena_Compactor_Pause_Timer", "Arène : pause entre deux rétrécissements (secondes)", 5, 0, 3600);
            b.Bool("Arena_Use_Compactor_Pause", "Arène : le cercle rétrécit par étapes vers des zones plus petites", true, "Éteint : il rétrécit en continu vers son centre.");
            b.Num("Arena_Compactor_Shrink_Factor", "Arène : part du rayon gardée à chaque étape", 0.5, 0, 1, "De 0 à 1.");
            b.Int("Arena_Compactor_Damage", "Arène : dégâts par seconde hors du cercle", 9, 0, 1000);
            b.Num("Arena_Compactor_Extra_Damage_Per_Second", "Arène : dégâts en plus chaque seconde passée hors du cercle", 1, 0, 1000);
            b.Num("Arena_Compactor_Speed_Tiny", "Arène : vitesse du cercle sur une carte minuscule (mètres par seconde)", 0.5, 0, 1000);
            b.Num("Arena_Compactor_Speed_Small", "Arène : vitesse du cercle sur une petite carte (mètres par seconde)", 1.5, 0, 1000);
            b.Num("Arena_Compactor_Speed_Medium", "Arène : vitesse du cercle sur une carte moyenne (mètres par seconde)", 3, 0, 1000);
            b.Num("Arena_Compactor_Speed_Large", "Arène : vitesse du cercle sur une grande carte (mètres par seconde)", 4.5, 0, 1000);
            b.Num("Arena_Compactor_Speed_Insane", "Arène : vitesse du cercle sur une carte géante (mètres par seconde)", 6, 0, 1000);

            // ------------------------------------------------------------------ Serveur et liste des serveurs
            b.Cat("Serveur et liste des serveurs");
            b.In("config", "Browser");
            b.Text("Desc_Server_List", "Courte description dans la liste des serveurs", "");
            b.Text("Desc_Hint", "Courte description sous le nom, dans la fiche du serveur", "");
            b.Text("Desc_Full", "Longue description dans la fiche du serveur", "");
            b.Text("Icon", "Image de la fiche du serveur (adresse web)", "", "Image de 64 × 64 pixels.");
            b.Text("Thumbnail", "Petite image dans la liste des serveurs (adresse web)", "", "Image de 32 × 32 pixels.");
            b.Text("BookmarkHost", "Adresse fixe pour retrouver le serveur en favori", "", "Nom de domaine ou adresse IP. Utile quand l'adresse change à chaque démarrage (Fake IP).");
            b.Bool("Is_Using_Anycast_Proxy", "Prévenir que le ping affiché peut être plus bas que le vrai", false, "Pour un serveur derrière un relais.");
            b.Choice("Monetization", "Vente contre de l'argent réel", "Unspecified", "Affiché aux joueurs dans la liste des serveurs.",
                "Unspecified|Non précisé", "None|Rien n'est vendu", "NonGameplay|Boutique sans avantage en jeu", "Monetized|Boutique avec avantages en jeu");
            b.In("config", "Server");
            b.Bool("Use_FakeIP", "Adresse Steam sans ouvrir de ports (Fake IP)", false, "Les amis rejoignent par cette adresse sans redirection de ports sur la box. Elle change à chaque démarrage.");
            b.Bool("VAC_Secure", "Anti-triche de Steam (VAC)", true);
            b.Bool("BattlEye_Secure", "Anti-triche BattlEye", true);
            b.Int("Max_Ping_Milliseconds", "Ping maximum avant expulsion (millisecondes)", 750, 50, 10000);
            b.Num("Timeout_Queue_Seconds", "Sans nouvelles d'un joueur en file d'attente, il est sorti après (secondes)", 15, 1, 25);
            b.Num("Timeout_Game_Seconds", "Sans nouvelles d'un joueur en jeu, il est expulsé après (secondes)", 30, 1, 3600);
            b.In("commands");
            b.Int("Queue_Size", "Joueurs en file d'attente au maximum", 8, 0, 64);
            b.Num("Chatrate", "Temps minimum entre deux messages du chat (secondes)", 0.25, 0, 60, "Contre le spam.");
            b.In("config", "Server");
            b.Bool("Enable_Scheduled_Shutdown", "Arrêt automatique du serveur chaque jour", false);
            b.Text("Scheduled_Shutdown_Time", "Heure de l'arrêt automatique", "1:30 am", "Format anglais, par exemple 1:30 am ou 11:00 pm.");
            b.Bool("Enable_Update_Shutdown", "Arrêt automatique quand une mise à jour du jeu sort", false);
            b.Text("Update_Steam_Beta_Name", "Branche Steam surveillée pour les mises à jour", "public", "À changer seulement si le serveur est installé sur une branche bêta.");
            b.Num("Reset_Vehicles_Outside_Horizontal_Distance", "Ramener au centre les véhicules partis trop loin de la carte (mètres)", 40000, 0, 10000000, "0 = ne jamais les ramener.");
            b.Bool("Validate_EconInfo_Hash", "Vérifier le fichier des objets cosmétiques des joueurs", true);
            b.Int("Max_Clients_With_Same_IP_Address", "Connexions au maximum depuis la même adresse IP", 64, 1, 1000, "Ne compte pas avec le Fake IP.");
            b.Bool("Max_Clients_With_Same_IP_Address_Log_Warnings", "Noter dans le journal les refus pour trop de connexions de la même adresse", true);
            b.Num("Join_Rate_Limit_Window_Seconds", "Délai sous lequel des connexions répétées font expulser (secondes)", 40, 0, 3600, "Plus de deux demandes de connexion du même joueur dans ce délai.");
            b.Num("Bad_Packet_Rate_Limit_Window_Seconds", "Fenêtre de comptage des messages réseau invalides (secondes)", 2.5, 0, 3600);
            b.Int("Bad_Packet_Rate_Limit_Threshold", "Messages réseau invalides tolérés dans cette fenêtre", 10, 1, 100000);
            b.Int("Rate_Limit_Kick_Threshold", "Actions trop rapprochées tolérées avant expulsion", 10, 1, 100000);
            b.Num("Fake_Lag_Threshold_Seconds", "Silence réseau compté comme faux lag (secondes)", 3, 0, 3600, "Contre les joueurs qui coupent leur connexion exprès pour tricher.");
            b.Num("Fake_Lag_Damage_Penalty_Multiplier", "Dégâts d'un joueur pénalisé pour faux lag (×)", 0.1, 0, 1);
            b.Bool("Fake_Lag_Log_Warnings", "Noter les faux lags dans le journal", false);
            b.Bool("Enable_Kick_Input_Spam", "Expulser les joueurs qui envoient trop de commandes de mouvement", false);
            b.Bool("Enable_Kick_Input_Timeout", "Expulser les joueurs qui n'envoient plus de commandes de mouvement", false);
            b.In("config", "UnityEvents");
            b.Bool("Allow_Server_Messages", "Les cartes et mods peuvent écrire dans le chat", false);
            b.Bool("Allow_Server_Commands", "Les cartes et mods peuvent lancer des commandes du serveur", false, "À n'allumer que pour une carte de confiance.");
            b.Bool("Allow_Client_Messages", "Les cartes et mods peuvent faire écrire les joueurs dans le chat", false);
            b.Bool("Allow_Client_Commands", "Les cartes et mods peuvent faire lancer des commandes aux joueurs", false);
        }
    }
}
