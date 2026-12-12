namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // Terraria (serveur officiel TerrariaServer.exe, 1.4.6.2) : lignes clé=valeur du fichier passé par -config.
        // Noms vérifiés sur terraria.wiki.gg (pages « Server », partie « Server config file », et « Guide:Setting up a Terraria server »)
        // et sur le serverconfig.txt d'exemple (copie publiée dans le dépôt GitHub tModLoader/tModLoader, release_extras).
        // Valeurs par défaut = celles du serverconfig.txt d'exemple (npcstream=60, priority=1, journeypermission_*=2).
        // secure s'écrit 0 ou 1 (pas true/false), d'où des choix et non des interrupteurs.
        // Laissés de côté : world, autocreate, worldname, worldpath, difficulty, seed, maxplayers, port, password, motd, upnp, language
        // (écrits par MyDashboard), et ce qui n'existe qu'en argument de lancement (-ip, -steam, -lobby, -forcepriority,
        // -disableannouncementbox, -announcementboxrange). « slowliquids » n'existe pas dans le fichier de config du serveur.
        static void Game_terraria(SetBuilder b)
        {
            b.DeclareFile("cfg", "kv", "mydashboard-config.txt");

            // ------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.Old("autocreate");
            b.Old("difficulty");
            b.Old("seed");
            b.Old("tversion");
            b.In("cfg");
            b.Choice("secure", "Protection anti-triche renforcée", "0", "Le serveur surveille de plus près ce que font les joueurs. À couper si des joueurs honnêtes se font expulser.",
                "0|Non", "1|Oui");
            b.Int("npcstream", "Fluidité des monstres (envoi de leur position)", 60, 0, 600, "Plus le nombre est petit, moins les monstres se téléportent, mais le serveur envoie plus de données. 0 = coupé.");

            // ------------------------------------------------------------ Voyage : heure
            b.Cat("Voyage : heure");
            b.Choice("journeypermission_time_setfrozen", "Figer l'heure", "2", "Les pouvoirs du mode Voyage ne comptent que dans un monde en difficulté Voyage.",
                "0|Verrouillé pour tous", "1|L'hôte seulement", "2|Tout le monde");
            b.Choice("journeypermission_time_setdawn", "Passer à l'aube", "2", null,
                "0|Verrouillé pour tous", "1|L'hôte seulement", "2|Tout le monde");
            b.Choice("journeypermission_time_setnoon", "Passer à midi", "2", null,
                "0|Verrouillé pour tous", "1|L'hôte seulement", "2|Tout le monde");
            b.Choice("journeypermission_time_setdusk", "Passer au crépuscule", "2", null,
                "0|Verrouillé pour tous", "1|L'hôte seulement", "2|Tout le monde");
            b.Choice("journeypermission_time_setmidnight", "Passer à minuit", "2", null,
                "0|Verrouillé pour tous", "1|L'hôte seulement", "2|Tout le monde");
            b.Choice("journeypermission_time_setspeed", "Changer la vitesse du temps", "2", null,
                "0|Verrouillé pour tous", "1|L'hôte seulement", "2|Tout le monde");

            // ------------------------------------------------------------ Voyage : météo
            b.Cat("Voyage : météo");
            b.Choice("journeypermission_wind_setstrength", "Régler la force du vent", "2", null,
                "0|Verrouillé pour tous", "1|L'hôte seulement", "2|Tout le monde");
            b.Choice("journeypermission_wind_setfrozen", "Figer le vent", "2", null,
                "0|Verrouillé pour tous", "1|L'hôte seulement", "2|Tout le monde");
            b.Choice("journeypermission_rain_setstrength", "Régler la pluie", "2", null,
                "0|Verrouillé pour tous", "1|L'hôte seulement", "2|Tout le monde");
            b.Choice("journeypermission_rain_setfrozen", "Figer la pluie", "2", null,
                "0|Verrouillé pour tous", "1|L'hôte seulement", "2|Tout le monde");

            // ------------------------------------------------------------ Voyage : joueurs et monde
            b.Cat("Voyage : joueurs et monde");
            b.Choice("journeypermission_godmode", "Se rendre invincible (mode dieu)", "2", null,
                "0|Verrouillé pour tous", "1|L'hôte seulement", "2|Tout le monde");
            b.Choice("journeypermission_increaseplacementrange", "Poser des blocs de plus loin", "2", null,
                "0|Verrouillé pour tous", "1|L'hôte seulement", "2|Tout le monde");
            b.Choice("journeypermission_setdifficulty", "Régler la difficulté des ennemis", "2", "Le curseur qui va de la moitié de la difficulté normale jusqu'à Maître.",
                "0|Verrouillé pour tous", "1|L'hôte seulement", "2|Tout le monde");
            b.Choice("journeypermission_setspawnrate", "Régler le nombre d'ennemis qui apparaissent", "2", null,
                "0|Verrouillé pour tous", "1|L'hôte seulement", "2|Tout le monde");
            b.Choice("journeypermission_biomespread_setfrozen", "Arrêter la propagation de la Corruption, du Carmin et du Sacré", "2", null,
                "0|Verrouillé pour tous", "1|L'hôte seulement", "2|Tout le monde");

            // ------------------------------------------------------------ Serveur
            b.Cat("Serveur");
            b.Choice("priority", "Priorité du serveur sur ce PC", "1", "Plus elle est haute, plus Windows fait passer le serveur avant les autres programmes. « Temps réel » peut figer le PC.",
                "0|Temps réel", "1|Haute", "2|Au-dessus de la normale", "3|Normale", "4|En dessous de la normale", "5|Basse");
            b.Text("banlist", "Fichier de la liste des bannis", "banlist.txt", "À laisser tel quel : MyDashboard sauvegarde et affiche banlist.txt, dans le dossier du serveur.");
        }
    }
}
