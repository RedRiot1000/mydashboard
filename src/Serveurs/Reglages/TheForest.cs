namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // The Forest (TheForestDedicatedServer.exe, appli Steam 556450) : tout passe par la ligne de lancement.
        // Noms vérifiés sur le guide officiel d'Endnight « Dedicated Server Tutorial » (steamcommunity.com/sharedfiles/filedetails/?id=907906289,
        // jeu v1.07, liste « The available command lines parameters are ») et recoupés avec le config.cfg publié par l'image Docker
        // jammsen/docker-the-forest-dedicated-server (configs/server.cfg.example). Les arguments l'emportent sur le fichier de config.
        // Attention : les arguments ne portent PAS tous le nom de la clé du fichier. Les interrupteurs sont des arguments sans valeur
        // (-veganmode, pas « -veganmode on »), et deux changent de nom : allowBuildingDestruction on (fichier) devient l'inverse
        // -nobuildingdestruction, allowEnemiesCreativeMode devient -allowenemiescreative.
        // Laissés de côté : -servername, -serverpassword, -serverpassword_admin, -serverplayers, -serverip, les trois ports,
        // -serversteamaccount, -savefolderpath, -configfilepath, -batchmode, -nographics (gérés par MyDashboard),
        // les trois clés du fichier qui n'ont aucun argument documenté (serverContact, targetFpsIdle, targetFpsActive),
        // et la difficulté HardSurvival, citée par le wiki mais absente de la liste officielle des arguments.
        static void Game_theforest(SetBuilder b)
        {
            b.DeclareFile("arg", "arg", "");

            // ------------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.In("arg");
            b.Choice("difficulty", "Difficulté", "Normal", "Paisible = aucun ennemi.",
                "Peaceful|Paisible", "Normal|Normale", "Hard|Difficile").Arg("-difficulty {v}");
            b.Choice("inittype", "Au démarrage du serveur", "Continue", "« Nouvelle partie » repart de zéro à chaque démarrage et écrase la sauvegarde de l'emplacement choisi : à ne mettre que pour recommencer.",
                "Continue|Reprendre la partie sauvegardée", "New|Nouvelle partie").Arg("-inittype {v}");
            b.Choice("slot", "Emplacement de sauvegarde", "1", "Chaque emplacement est une partie à part. En changer charge une autre partie.",
                "1|Emplacement 1", "2|Emplacement 2", "3|Emplacement 3", "4|Emplacement 4", "5|Emplacement 5").Arg("-slot {v}");
            b.Int("serverautosaveinterval", "Sauvegarde automatique toutes les (minutes)", 15, 15, 1440, "15 minutes est le minimum accepté par le serveur.").Arg("-serverautosaveinterval {v}");

            // ------------------------------------------------------------------ Ennemis
            b.Cat("Ennemis");
            b.Bool("veganmode", "Aucun ennemi (mode vegan)", false).Arg("-veganmode");
            b.Bool("vegetarianmode", "Pas d'ennemis le jour (mode végétarien)", false, "Les ennemis ne sortent que la nuit.").Arg("-vegetarianmode");
            b.Bool("allowenemiescreative", "Ennemis présents en partie créative", false).Arg("-allowenemiescreative");

            // ------------------------------------------------------------------ Monde et constructions
            b.Cat("Monde et constructions");
            b.Bool("nobuildingdestruction", "Constructions indestructibles", false, "Ni les ennemis ni les joueurs ne peuvent casser ce que vous avez construit.").Arg("-nobuildingdestruction");
            b.Bool("treeregrowmode", "Les arbres repoussent", false, "Une partie des arbres coupés (10 %) repousse quand vous dormez, si la souche est encore là.").Arg("-treeregrowmode");
            b.Bool("resetholesmode", "Reboucher les trous au chargement", false, "Efface tous les trous découpés dans les sols et les murs à chaque chargement de la partie. À éteindre une fois la réparation faite.").Arg("-resetholesmode");

            // ------------------------------------------------------------------ Joueurs et triche
            b.Cat("Joueurs et triche");
            b.Bool("realisticPlayerDamage", "Dégâts réalistes entre joueurs", false, "Les armes font leurs vrais dégâts sur les autres joueurs : un coup fait beaucoup plus mal.").Arg("-realisticPlayerDamage");
            b.Bool("allowcheats", "Autoriser la console de triche des joueurs", false, "Les joueurs peuvent utiliser la console du jeu (touche F1) et ses codes.").Arg("-allowcheats");
            b.Bool("enableVAC", "Protection anti-triche de Steam (VAC)", false, "Les joueurs bannis par VAC ne peuvent plus entrer. Peut refuser les joueurs qui ont des mods.").Arg("-enableVAC");

            // ------------------------------------------------------------------ Serveur
            b.Cat("Serveur");
            b.Bool("showlogs", "Afficher le journal des événements", false, "Le serveur écrit ce qui se passe (connexions, sauvegardes, erreurs). Utile pour chercher une panne.").Arg("-showlogs");
        }
    }
}
