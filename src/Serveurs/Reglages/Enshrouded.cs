namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // Enshrouded : enshrouded_server.json. Les réglages fins sont dans « gameSettings »
        // et ne comptent que si gameSettingsPreset vaut « Custom ».
        // Durées en nanosecondes (proposées en minutes).
        static void Game_enshrouded(SetBuilder b)
        {
            b.DeclareFile("json", "json", "enshrouded_server.json");

            // ------------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.Old("gameSettingsPreset");
            b.In("json", "gameSettings");
            b.Num("playerHealthFactor", "Vie des joueurs (×)", 1, 0.25, 4,
                "Tous les réglages de cette page sauf le chat ne comptent que si la difficulté est « Personnalisée ».");
            b.Num("enemyDamageFactor", "Dégâts des ennemis (×)", 1, 0.25, 2.5, "Hors boss.");
            b.Num("enemyHealthFactor", "Vie des ennemis (×)", 1, 0.25, 4, "Hors boss.");
            b.Num("resourceDropStackAmountFactor", "Ressources récoltées (×)", 1, 0.25, 2);
            b.Num("experienceCombatFactor", "Expérience des combats (×)", 1, 0.25, 2);
            b.Choice("dayTimeDuration", "Durée du jour", "1800000000000", null,
                "120000000000|2 minutes", "300000000000|5 minutes", "600000000000|10 minutes", "900000000000|15 minutes",
                "1200000000000|20 minutes", "1500000000000|25 minutes", "1800000000000|30 minutes (normal)",
                "2400000000000|40 minutes", "2700000000000|45 minutes", "3600000000000|60 minutes");
            b.Choice("nightTimeDuration", "Durée de la nuit", "720000000000", null,
                "120000000000|2 minutes", "300000000000|5 minutes", "480000000000|8 minutes", "600000000000|10 minutes",
                "720000000000|12 minutes (normal)", "900000000000|15 minutes", "1200000000000|20 minutes",
                "1800000000000|30 minutes", "2700000000000|45 minutes", "3600000000000|60 minutes");
            b.Choice("tombstoneMode", "À la mort, on perd", "AddBackpackMaterials", "Ce qui reste dans la tombe à récupérer.",
                "AddBackpackMaterials|Les matériaux du sac", "Everything|Tout", "NoTombstone|Rien (pas de tombe)");

            // ------------------------------------------------------------------ Joueurs
            b.Cat("Joueurs");
            b.Num("playerManaFactor", "Mana des joueurs (×)", 1, 0.25, 4);
            b.Num("playerStaminaFactor", "Endurance des joueurs (×)", 1, 0.25, 4);
            b.Num("playerBodyHeatFactor", "Résistance au froid (×)", 1, 0.5, 2, "Plus haut = on tient plus longtemps au froid.");
            b.Num("playerDivingTimeFactor", "Temps de plongée (×)", 1, 0.5, 2);
            b.Bool("enableGliderTurbulences", "Turbulences en planeur", true);

            // ------------------------------------------------------------------ Survie
            b.Cat("Survie");
            b.Bool("enableDurability", "L'équipement s'use", true, "Désactivé = l'équipement ne casse jamais.");
            b.Bool("enableStarvingDebuff", "Malus de famine", false, "Sans manger, on finit par être affaibli.");
            b.Num("foodBuffDurationFactor", "Durée des bonus de nourriture (×)", 1, 0.5, 2);
            b.Choice("fromHungerToStarving", "Temps avant la famine", "600000000000", "Temps entre la faim et la famine.",
                "300000000000|5 minutes", "450000000000|7 minutes 30", "600000000000|10 minutes (normal)",
                "900000000000|15 minutes", "1200000000000|20 minutes");
            b.Num("shroudTimeFactor", "Temps de survie dans le Voile (×)", 1, 0.5, 2, "Plus haut = on reste plus longtemps dans le brouillard.");
            b.Choice("curseModifier", "Malédictions du Voile", "Normal", "Risque d'être maudit dans le Voile.",
                "Easy|Faibles", "Normal|Normales", "Hard|Fortes");
            b.Choice("weatherFrequency", "Fréquence des intempéries", "Normal", null,
                "Disabled|Jamais", "Rare|Rare", "Normal|Normale", "Often|Souvent");

            // ------------------------------------------------------------------ Récolte et artisanat
            b.Cat("Récolte et artisanat");
            b.Num("miningDamageFactor", "Efficacité du minage (×)", 1, 0.5, 2);
            b.Num("plantGrowthSpeedFactor", "Vitesse de pousse des plantes (×)", 1, 0.25, 2);
            b.Num("factoryProductionSpeedFactor", "Vitesse des ateliers (×)", 1, 0.25, 2, "Fours, métiers à tisser, etc.");

            // ------------------------------------------------------------------ Expérience et progression
            b.Cat("Expérience et progression");
            b.Num("experienceMiningFactor", "Expérience du minage (×)", 1, 0, 2);
            b.Num("experienceExplorationQuestsFactor", "Expérience de l'exploration et des quêtes (×)", 1, 0.25, 2);
            b.Num("perkCostFactor", "Coût des améliorations de runes (×)", 1, 0.25, 2);
            b.Num("perkUpgradeRecyclingFactor", "Part rendue au recyclage des améliorations", 0.5, 0, 1, "0,5 = la moitié est rendue.");

            // ------------------------------------------------------------------ Ennemis
            b.Cat("Ennemis et boss");
            b.Num("enemyStaminaFactor", "Endurance des ennemis (×)", 1, 0.5, 2, "Hors boss.");
            b.Num("enemyPerceptionRangeFactor", "Distance à laquelle les ennemis repèrent (×)", 1, 0.5, 2, "Hors boss.");
            b.Num("threatBonus", "Agressivité des ennemis (×)", 1, 0.25, 4, "Fréquence de leurs attaques. Hors boss.");
            b.Num("bossDamageFactor", "Dégâts des boss (×)", 1, 0.2, 5);
            b.Num("bossHealthFactor", "Vie des boss (×)", 1, 0.2, 4);
            b.Choice("randomSpawnerAmount", "Nombre d'ennemis", "Normal", null,
                "Few|Peu", "Normal|Normal", "Many|Beaucoup", "Extreme|Énormément");
            b.Choice("aggroPoolAmount", "Ennemis qui attaquent en même temps", "Normal", null,
                "Few|Peu", "Normal|Normal", "Many|Beaucoup", "Extreme|Énormément");
            b.Bool("pacifyAllEnemies", "Ennemis pacifiques (n'attaquent que si on les attaque)", false, "Hors boss.");
            b.Choice("tamingStartleRepercussion", "Si l'animal à apprivoiser s'effraie", "LoseSomeProgress", null,
                "KeepProgress|On garde la progression", "LoseSomeProgress|On perd une partie", "LoseAllProgress|On perd tout");

            // ------------------------------------------------------------------ Chat
            b.Cat("Chat");
            b.In("json");
            b.Bool("enableTextChat", "Chat écrit", false);
            b.Bool("enableVoiceChat", "Chat vocal", false);
            b.Choice("voiceChatMode", "Portée du chat vocal", "Proximity", null,
                "Proximity|De proximité", "Global|Tout le serveur");
        }
    }
}
