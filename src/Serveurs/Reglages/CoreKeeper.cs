namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // Core Keeper (CoreKeeperServer.exe) : presque tout passe par la ligne de lancement.
        // Arguments vérifiés sur l'ARGUMENTS.txt fourni avec le serveur (repris par gameserverkings.com pour la 1.3 et, mot pour mot,
        // par le guide bilibili opus/1101193013010366473) et sur compile-parameters.sh de l'image Docker escapingnetwork/core-keeper-dedicated.
        // Clés de ServerConfig.json vérifiées sur core-keeper.fandom.com (Server Config) et les fichiers par défaut publiés par les hébergeurs.
        // Les arguments l'emportent sur ServerConfig.json : seuls les deux réglages réseau sans argument sont rangés dans le fichier.
        // Laissés de côté : -world, -worldname, -maxplayers, -datapath, -port, -ip, -gameid, -password, -logfile, -batchmode (gérés par MyDashboard),
        // et les paramètres de génération du monde (taille, minerais...) qui ne se règlent pas ici : il faut copier un fichier
        // worldgenparams\<numéro>.json fait avec le jeu dans le dossier de données du serveur.
        static void Game_corekeeper(SetBuilder b)
        {
            b.DeclareFile("arg", "arg", "");
            b.DeclareFile("json", "json", "donnees\\ServerConfig.json").Needs();

            // ------------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.In("arg");
            b.Choice("worldmode", "Mode du monde", "0", "Créatif ne se choisit qu'à la création : on ne peut pas passer de créatif à un autre mode ensuite, ni l'inverse.",
                "0|Normal", "1|Difficile", "2|Créatif", "4|Décontracté").Arg("-worldmode {v}");
            b.Text("worldseed", "Graine du monde", "", "Un texte au choix, comme dans le jeu. Vide = monde au hasard.").Arg("-worldseed {v}").NewWorld();
            b.Choice("season", "Fête de saison", "", "Par défaut le serveur suit la date du PC.",
                "|Selon la date du jour", "0|Aucune fête", "1|Pâques", "2|Halloween", "3|Noël", "4|Saint-Valentin",
                "5|Anniversaire du jeu", "6|Cerisiers en fleurs", "7|Nouvel An lunaire").Arg("-season {v}");
            b.Choice("allowonlyplatform", "Boutiques autorisées à rejoindre", "", "Ne compte qu'en connexion directe (par adresse IP et port).",
                "|Toutes (Steam, Epic, Microsoft, GOG)", "1|Steam seulement", "2|Epic seulement", "3|Microsoft Store seulement", "4|GOG seulement").Arg("-allowonlyplatform {v}");

            // ------------------------------------------------------------------ Monde
            b.Cat("Monde");
            b.Text("hashedworldseed", "Graine en chiffres (graine déjà calculée)", "", "Un nombre de 0 à 4294967295, utile quand tu n'as que le numéro de graine affiché par le jeu. Ignorée si la graine du dessus est remplie.").Arg("-hashedworldseed {v}").NewWorld();

            // ------------------------------------------------------------------ Contenu ajouté
            b.Cat("Contenu des mises à jour");
            b.Bool("activateallcontent", "Ajouter tout le nouveau contenu à un ancien monde", false, "Pour un monde créé avant les mises à jour. Impossible à annuler ensuite.").Arg("-activateallcontent");
            b.Text("activatecontent", "Ajouter seulement certains contenus", "", "Noms séparés par des virgules, sans espace : GiantCicadaBossDungeon, NatureBiomeCicadas, GuaranteedOases, BiomeStatues, AbioticFactor. Impossible à annuler ensuite.").Arg("-activatecontent {v}");

            // ------------------------------------------------------------------ Réseau
            b.Cat("Réseau");
            b.In("json");
            b.Int("networkSendRate", "Envois de l'état du monde par seconde", 20, 1, 60, "Plus haut = jeu plus fluide pour les joueurs mais plus de débit. À laisser à 20 sauf besoin précis.");
            b.Int("maxNumberPacketsSentPerFrame", "Paquets réseau envoyés par image au maximum", 1, 1, 20, "À laisser à 1 sauf besoin précis.");
        }
    }
}
