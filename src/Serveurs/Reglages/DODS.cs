namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // Day of Defeat: Source : convars écrites dans dod\cfg\server.cfg (relu à chaque changement de carte).
        // Le wiki développeur de Valve n'a pas de liste de convars pour ce jeu (vérifié par archive.org, le site bloque
        // les lectures automatiques). Noms, drapeaux et valeurs propres au jeu (dod_*, mp_limit_*, mp_*) vérifiés sur la
        // liste publiée par GameHostBros (« DoD:S Console Commands List », 1214 entrées, lue le 11/12/2026), recoupée
        // avec le générateur de server.cfg de Zap-Hosting pour les réglages de manche et de classes.
        // Cette liste arrondit les décimales, vide les textes et semble relevée sur un serveur déjà configuré : pour les
        // convars du moteur et du code commun, les valeurs par défaut viennent du code source public (Source SDK 2013,
        // branche DOD_DLL de movevars_shared.cpp, multiplay_gamerules.cpp, vote_controller.cpp, client.cpp) et de la
        // liste Counter-Strike: Source du wiki de Valve (même moteur, voir CSS.cs).
        // Les convars au drapeau « cheat » ne sont prises que si sv_cheats vaut 1 (l'aide de la ligne le rappelle).
        // sv_pure et log sont des commandes, acceptées telles quelles dans server.cfg.
        // Laissé de côté : sv_friction, sv_stopspeed, sv_turbophysics et fps_max (valeur par défaut pas sûre pour ce jeu),
        // les sujets de vote (sv_vote_issue_* n'existe pas ici), les restes de Half-Life 2 sans effet (mp_falldamage,
        // mp_weaponstay, mp_teamplay, mp_fraglimit, sk_*, ai_*…), les actions à usage unique (mp_restartgame,
        // mp_clan_restartround, mp_restartwarmup, mp_cancelwarmup, bot, banid, exec…), les listes (mapcycle.txt, bannis,
        // motd), les convars à virgule dont la liste ne donne que l'arrondi (dod_grenadespeed, dod_bulletforcescale…)
        // et les réglages de débogage. Le jeu n'a pas de vrais bots : seulement des mannequins de test (commande bot).
        static void Game_dods(SetBuilder b)
        {
            const string T = "Exige les triches (sv_cheats 1).";
            const string L = "-1 = pas de limite, 0 = classe interdite.";

            b.DeclareFile("cfg", "cfg", "dod\\cfg\\server.cfg");

            // ------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.In("cfg");
            b.Int("mp_timelimit", "Durée d'une carte (minutes)", 0, 0, 10000, "0 = pas de limite.");
            b.Int("mp_winlimit", "Manches gagnées par une équipe avant de changer de carte", 0, 0, 1000, "0 = pas de limite.");
            b.Bool("mp_friendlyfire", "Tir ami (on peut blesser ses coéquipiers)", false);
            b.Int("dod_friendlyfiresafezone", "Tir ami : distance sous laquelle on ne blesse pas ses coéquipiers", 100, 0, 10000, "En unités du jeu autour de chaque joueur. Évite de se tuer entre voisins au départ.");
            b.Bool("sv_alltalk", "Tout le monde s'entend au micro (les deux équipes)", false);
            b.Bool("dod_bonusround", "Les gagnants peuvent achever les perdants après la manche", true);
            b.Int("dod_bonusroundtime", "Temps entre la victoire et la manche suivante (secondes)", 15, 5, 15);
            b.Bool("dod_freezecam", "Arrêt sur image sur son tueur quand on meurt", true);
            b.Bool("mp_allowrandomclass", "Les joueurs peuvent choisir « classe au hasard »", true);
            b.Int("mp_limitteams", "Écart de joueurs permis entre les deux équipes", 2, 0, 30, "0 = pas de contrôle : pratique pour jouer à 1 contre 3 entre amis.");
            b.Bool("mp_flashlight", "Lampe torche autorisée", true);
            b.Bool("sv_cheats", "Triches autorisées (sv_cheats)", false, "À allumer pour que les réglages marqués « Exige les triches » soient pris en compte. Les joueurs peuvent alors aussi utiliser les commandes de triche.");

            // ------------------------------------------------------------ Manches et fin de carte
            b.Cat("Manches et fin de carte");
            b.Bool("dod_enableroundwaittime", "Pause de préparation avant chaque manche", true);
            b.Int("mp_warmup_time", "Durée de l'échauffement (secondes)", 0, 0, 3600, "0 = pas d'échauffement.");
            b.Int("mp_waitingforplayers_time", "Attente des joueurs au début de la carte (secondes)", 0, 0, 3600);
            b.Int("mp_tickpointinterval", "Délai entre deux gains de points pour les drapeaux tenus (secondes)", 30, 1, 3600);
            b.Int("mp_chattime", "Temps pour discuter à la fin de la carte (secondes)", 10, 1, 120);
            b.Bool("mp_clan_readyrestart", "La partie redémarre quand un joueur de chaque équipe se dit prêt", false);
            b.Text("mp_clan_ready_signal", "Mot à écrire dans le chat pour se dire prêt", "ready", null);
            b.Text("mapcyclefile", "Fichier de la rotation des cartes", "mapcycle.txt", "Fichier texte dans dod\\cfg, un nom de carte par ligne.");
            b.Text("nextlevel", "Carte suivante imposée", "", "Vide = la suivante dans la rotation.");
            b.Int("mp_mapcycle_empty_timeout_seconds", "Changer de carte si le serveur est vide depuis (secondes)", 0, 0, 100000, "0 = jamais.");
            b.Num("dod_waverespawnfactor", "Temps d'attente des vagues de renforts (×)", 1, 0, 100, "Plus bas = on revient plus vite en jeu. " + T);
            b.Num("dod_flagrespawnbonus", "Secondes de renfort gagnées par drapeau d'avance", 1, 0, 60, T);

            // ------------------------------------------------------------ Classes
            b.Cat("Classes");
            b.Int("mp_limit_allies_rifleman", "Alliés : fusiliers au maximum", -1, -1, 32, L);
            b.Int("mp_limit_allies_assault", "Alliés : soldats d'assaut au maximum", -1, -1, 32, L);
            b.Int("mp_limit_allies_support", "Alliés : soldats de soutien au maximum", -1, -1, 32, L);
            b.Int("mp_limit_allies_sniper", "Alliés : tireurs d'élite au maximum", -1, -1, 32, L);
            b.Int("mp_limit_allies_mg", "Alliés : mitrailleurs au maximum", -1, -1, 32, L);
            b.Int("mp_limit_allies_rocket", "Alliés : bazookas au maximum", -1, -1, 32, L);
            b.Int("mp_limit_axis_rifleman", "Axe : fusiliers au maximum", -1, -1, 32, L);
            b.Int("mp_limit_axis_assault", "Axe : soldats d'assaut au maximum", -1, -1, 32, L);
            b.Int("mp_limit_axis_support", "Axe : soldats de soutien au maximum", -1, -1, 32, L);
            b.Int("mp_limit_axis_sniper", "Axe : tireurs d'élite au maximum", -1, -1, 32, L);
            b.Int("mp_limit_axis_mg", "Axe : mitrailleurs au maximum", -1, -1, 32, L);
            b.Int("mp_limit_axis_rocket", "Axe : Panzerschrecks au maximum", -1, -1, 32, L);
            b.Bool("mp_combinemglimits", "Compter ensemble les deux mitrailleuses allemandes (MG34 et MG42)", false, "La limite devient la somme des deux limites.");

            // ------------------------------------------------------------ Équipes et discipline
            b.Cat("Équipes et discipline");
            b.Bool("mp_autokick", "Expulser les joueurs inactifs et ceux qui tirent sur leurs coéquipiers", false);
            b.Bool("mp_allowspectators", "Mode spectateur autorisé", true);
            b.Bool("mp_forcecamera", "Les morts ne peuvent regarder que leur équipe", true);
            b.Bool("mp_fadetoblack", "Écran noir quand on meurt", false);
            b.Bool("mp_show_voice_icons", "Icône au-dessus de ceux qui parlent", true);
            b.Bool("sv_voiceenable", "Chat vocal", true);
            b.Bool("sv_hudhint_sound", "Son des bulles d'aide à l'écran", true);
            b.Int("decalfrequency", "Temps entre deux tags (sprays) d'un même joueur (secondes)", 10, 0, 3600);
            b.Bool("sv_no_name_changes", "Interdire tout changement de pseudo", false);
            b.Int("sv_namechange_cooldown_seconds", "Attente entre deux changements de pseudo (secondes)", 30, 0, 3600);
            b.Int("sv_chat_bucket_size_tier1", "Anti-spam du chat : messages permis coup sur coup", 4, 1, 1000);
            b.Int("sv_chat_seconds_per_msg_tier1", "Anti-spam du chat : secondes pour regagner un message", 3, 0, 3600);
            b.Int("sv_chat_bucket_size_tier2", "Anti-spam du chat : messages permis sur la durée", 30, 1, 1000);
            b.Int("sv_chat_seconds_per_msg_tier2", "Anti-spam du chat : secondes pour regagner un message sur la durée", 10, 0, 3600);
            b.Int("sv_quota_stringcmdspersecond", "Commandes par seconde permises à un joueur", 40, 0, 1000, "0 = aucune commande acceptée. Protège contre les scripts qui inondent le serveur.");
            b.Bool("sv_consistency", "Vérifier les fichiers essentiels du jeu chez les joueurs", true);
            b.Choice("sv_restrict_aspect_ratio_fov", "Limiter le champ de vision des écrans très larges", "1", null, "0|Non", "1|En mode fenêtré seulement", "2|En fenêtré et en plein écran");
            b.Bool("sv_allow_wait_command", "Les joueurs peuvent utiliser la commande wait dans leurs scripts", true);
            b.Bool("sv_allow_color_correction", "Les joueurs peuvent utiliser la correction des couleurs", true);
            b.Bool("sv_allow_voice_from_file", "Les joueurs peuvent diffuser un fichier son au micro", true);

            // ------------------------------------------------------------ Mouvements, armes et physique
            b.Cat("Mouvements, armes et physique");
            b.Int("sv_gravity", "Gravité", 800, -10000, 10000, "800 = normal. Plus bas = on saute plus haut.");
            b.Num("sv_accelerate", "Accélération au sol", 10, 0, 1000);
            b.Num("sv_airaccelerate", "Contrôle en l'air", 10, 0, 10000, "Plus haut = on dirige mieux ses sauts.");
            b.Int("sv_maxspeed", "Vitesse maximum des joueurs", 320, 0, 10000);
            b.Num("sv_backspeed", "Vitesse en marche arrière (×)", 0.6, 0, 1);
            b.Int("sv_stepsize", "Hauteur de marche franchie sans sauter", 18, 0, 1000);
            b.Num("sv_wateraccelerate", "Accélération dans l'eau", 10, 0, 1000);
            b.Num("sv_waterfriction", "Frottement dans l'eau", 1, 0, 100);
            b.Int("sv_maxvelocity", "Vitesse maximum des objets", 3500, 0, 100000);
            b.Num("sv_bounce", "Rebond des objets (×)", 0, 0, 10);
            b.Bool("sv_footsteps", "Bruits de pas", true);
            b.Num("sv_rollangle", "Inclinaison de la vue quand on se déplace de côté (degrés)", 0, 0, 90);
            b.Int("sv_rollspeed", "Vitesse à laquelle la vue s'incline", 200, 0, 10000);
            b.Int("sv_noclipspeed", "Vitesse du vol noclip", 5, 1, 1000);
            b.Int("sv_noclipaccelerate", "Accélération du vol noclip", 5, 1, 1000);
            b.Bool("sv_specnoclip", "Les spectateurs traversent les murs", true);
            b.Num("sv_specspeed", "Vitesse des spectateurs", 3, 0, 100);
            b.Num("sv_specaccelerate", "Accélération des spectateurs", 5, 0, 100);
            b.Num("phys_timescale", "Vitesse de la physique des objets (×)", 1, 0, 10);
            b.Num("phys_pushscale", "Force des explosions sur les objets (×)", 1, 0, 100);
            b.Int("mp_rocketdamage", "Dégâts d'une roquette", 150, 0, 10000, T);
            b.Int("mp_rocketradius", "Rayon d'explosion d'une roquette", 200, 0, 10000, T);
            b.Int("dod_grenadegravity", "Gravité appliquée aux grenades", -420, -10000, 0, "Plus proche de 0 = les grenades retombent moins vite. " + T);
            b.Int("dod_grenademinspeed", "Vitesse minimum d'une grenade lancée", 500, 0, 10000, T);
            b.Int("dod_grenademaxspeed", "Vitesse maximum d'une grenade lancée", 1400, 0, 10000, T);
            b.Int("dod_stun_min_pitch", "Secousse d'une explosion proche : haut et bas, minimum", 30, 0, 360, T);
            b.Int("dod_stun_max_pitch", "Secousse d'une explosion proche : haut et bas, maximum", 50, 0, 360, T);
            b.Int("dod_stun_min_yaw", "Secousse d'une explosion proche : gauche et droite, minimum", 120, 0, 360, T);
            b.Int("dod_stun_max_yaw", "Secousse d'une explosion proche : gauche et droite, maximum", 150, 0, 360, T);
            b.Int("dod_stun_min_roll", "Secousse d'une explosion proche : inclinaison, minimum", 15, 0, 360, T);
            b.Int("dod_stun_max_roll", "Secousse d'une explosion proche : inclinaison, maximum", 30, 0, 360, T);
            b.Bool("dod_winter_always_drop_presents", "Fêtes : les joueurs tués lâchent toujours un cadeau", false, T);
            b.Bool("dod_winter_never_drop_presents", "Fêtes : les joueurs tués ne lâchent jamais de cadeau", false, T);
            b.Choice("sv_showimpacts", "Montrer les impacts de balles (entraînement)", "0", "Rouge = vu par le joueur, bleu = compté par le serveur. " + T, "0|Non", "1|Joueur et serveur", "2|Joueur seulement", "3|Serveur seulement");
            b.Num("spec_freeze_time", "Durée de l'arrêt sur image après la mort (secondes)", 4, 0, 60, T);
            b.Num("spec_freeze_traveltime", "Durée du zoom vers son tueur (secondes)", 0.4, 0.01, 60, T);
            b.Num("host_timescale", "Vitesse du jeu (×)", 1, 0.1, 10, "1 = normal, 0,5 = ralenti. " + T);
            b.Bool("bot_zombie", "Mannequins de test immobiles", false, "Les mannequins s'ajoutent avec la commande bot dans la console. Ce ne sont pas de vrais adversaires.");
            b.Bool("bot_crouch", "Mannequins de test accroupis", false);
            b.Bool("bot_flipout", "Mannequins de test qui courent au hasard", false);
            b.Bool("bot_forceattackon", "Mannequins de test : tir maintenu au lieu de tir au coup par coup", false);

            // ------------------------------------------------------------ Votes et SourceTV
            b.Cat("Votes et SourceTV");
            b.Bool("sv_allow_votes", "Votes des joueurs autorisés", true);
            b.Bool("sv_vote_allow_spectators", "Les spectateurs peuvent voter", false);
            b.Bool("sv_vote_bots_allowed", "Les bots peuvent voter", false);
            b.Num("sv_vote_quorum_ratio", "Part de « oui » nécessaire pour qu'un vote passe (0,1 à 1)", 0.6, 0.1, 1);
            b.Int("sv_vote_timer_duration", "Durée d'un vote (secondes)", 15, 1, 600);
            b.Bool("sv_vote_timer_allow_early_finish", "Le vote s'arrête dès que tout le monde a voté", true);
            b.Int("sv_vote_creation_timer", "Attente entre deux votes d'un même joueur (secondes)", 150, 0, 36000);
            b.Int("sv_vote_failure_timer", "Attente avant de reproposer un vote refusé (secondes)", 300, 0, 36000);
            b.Bool("sv_vote_holder_may_vote_no", "Celui qui lance un vote n'est pas obligé de voter oui", false);
            b.Bool("sv_vote_ui_hide_disabled_issues", "Cacher les sujets de vote désactivés dans le menu", true);
            b.Bool("tv_enable", "SourceTV (caméra spectateur pour diffuser les parties)", false, "Prend une place sur le serveur. Pris en compte au changement de carte.");
            b.Text("tv_name", "Nom du spectateur SourceTV", "SourceTV", null);
            b.Text("tv_title", "Titre affiché aux spectateurs SourceTV", "SourceTV", null);
            b.Text("tv_password", "Mot de passe des spectateurs SourceTV", "", "Vide = pas de mot de passe.");
            b.Int("tv_port", "Port de SourceTV (UDP)", 27020, 1024, 65535, "À ouvrir sur la box si tes amis regardent par Internet.");
            b.Int("tv_delay", "Retard de la diffusion SourceTV (secondes)", 30, 0, 600, "Empêche de tricher en regardant la partie en direct.");
            b.Int("tv_maxclients", "Spectateurs SourceTV au maximum", 128, 0, 255);
            b.Int("tv_maxrate", "Débit maximum par spectateur SourceTV (octets/s)", 8000, 0, 1000000, "0 = sans limite.");
            b.Int("tv_snapshotrate", "Images par seconde envoyées par SourceTV", 16, 1, 128);
            b.Bool("tv_autorecord", "Enregistrer toutes les parties en démo SourceTV", false, "Les fichiers .dem s'accumulent dans le dossier dod.");
            b.Bool("tv_transmitall", "SourceTV transmet toute la carte (pas seulement la vue du réalisateur)", false);
            b.Bool("tv_relayvoice", "SourceTV retransmet le chat vocal", true);
            b.Int("tv_chattimelimit", "Temps entre deux messages d'un spectateur SourceTV (secondes)", 8, 0, 3600);
            b.Bool("tv_delaymapchange", "Attendre la fin de la diffusion avant de changer de carte", false);
            b.Bool("tv_delaymapchange_protect", "Bloquer un changement de carte manuel tant que la diffusion est en retard", true);
            b.Bool("tv_allow_camera_man", "Un spectateur peut devenir caméraman", true);
            b.Bool("tv_allow_static_shots", "Le réalisateur automatique utilise les caméras fixes de la carte", true);
            b.Int("tv_timeout", "Déconnexion d'un spectateur SourceTV qui ne répond plus (secondes)", 30, 1, 3600);

            // ------------------------------------------------------------ Réseau et téléchargements
            b.Cat("Réseau et téléchargements");
            b.Bool("sv_allowdownload", "Les joueurs téléchargent les fichiers manquants depuis le serveur", true, "Cartes, sons et modèles que tes amis n'ont pas.");
            b.Text("sv_downloadurl", "Serveur de téléchargement rapide (FastDL)", "", "Adresse web d'où les joueurs téléchargent les fichiers manquants, bien plus vite que depuis le serveur de jeu.");
            b.Bool("sv_allowupload", "Les joueurs envoient leurs tags (sprays)", true);
            b.Int("net_maxfilesize", "Taille max d'un fichier envoyé ou téléchargé (Mo)", 16, 0, 64);
            b.Int("sv_minrate", "Débit minimum par joueur (octets/s)", 3500, 0, 1000000, "0 = sans limite.");
            b.Int("sv_maxrate", "Débit maximum par joueur (octets/s)", 0, 0, 1000000, "0 = sans limite.");
            b.Int("sv_minupdaterate", "Mises à jour par seconde au minimum", 10, 1, 1000);
            b.Int("sv_maxupdaterate", "Mises à jour par seconde au maximum", 66, 1, 1000);
            b.Int("sv_mincmdrate", "Commandes par seconde au minimum", 10, 0, 1000, "0 = sans limite.");
            b.Int("sv_maxcmdrate", "Commandes par seconde au maximum", 66, 1, 1000, "Ne compte que si le minimum est au-dessus de 0.");
            b.Int("sv_client_cmdrate_difference", "Écart permis entre commandes et mises à jour d'un joueur", 20, 0, 1000);
            b.Num("sv_client_min_interp_ratio", "Lissage réseau des joueurs, minimum (cl_interp_ratio)", 1, -1, 100, "-1 = pas de limite.");
            b.Num("sv_client_max_interp_ratio", "Lissage réseau des joueurs, maximum (cl_interp_ratio)", 5, 0, 100);
            b.Choice("sv_client_predict", "Prédiction des mouvements chez les joueurs", "-1", null, "-1|Au choix du joueur", "0|Imposée éteinte", "1|Imposée allumée");
            b.Int("sv_timeout", "Déconnexion d'un joueur qui ne répond plus (secondes)", 65, 5, 3600);
            b.Int("net_splitpacket_maxrate", "Débit max des gros paquets découpés (octets/s)", 80000, 1000, 1000000);
            b.Num("net_maxcleartime", "Attente max avant l'envoi du paquet suivant (secondes)", 4, 0, 60, "0 = sans limite.");
            b.Int("sv_maxusrcmdprocessticks", "Commandes d'un joueur rejouées après une perte de paquets (ticks)", 24, 0, 1000, "0 = sans limite. Limite les tricheries de vitesse.");
            b.Int("sv_max_usercmd_future_ticks", "Avance maximum des commandes d'un joueur (ticks)", 8, 0, 1000, "Limite les tricheries de vitesse.");
            b.Int("sv_max_dropped_packets_to_process", "Paquets perdus d'un joueur rattrapés au maximum", 10, 0, 1000, "0 = sans limite. Plus bas = un joueur qui lague ne rejoue pas trop loin dans le passé.");
            b.Int("sv_clockcorrection_msecs", "Écart d'horloge toléré entre joueur et serveur (ms)", 60, 0, 1000);
            b.Int("sv_max_connects_sec", "Connexions par seconde acceptées depuis une même adresse", 2, 0, 1000);
            b.Int("sv_max_connects_sec_global", "Connexions par seconde acceptées en tout", 0, 0, 100000, "0 = sans limite.");
            b.Int("sv_max_connects_window", "Durée de calcul de la moyenne des connexions (secondes)", 4, 1, 3600);
            b.Int("sv_max_queries_sec", "Demandes d'infos par seconde acceptées depuis une même adresse", 3, 0, 1000);
            b.Int("sv_max_queries_sec_global", "Demandes d'infos par seconde acceptées en tout", 3000, 0, 1000000);
            b.Int("sv_max_queries_window", "Durée de calcul de la moyenne des demandes d'infos (secondes)", 30, 1, 3600);

            // ------------------------------------------------------------ Serveur, sécurité et journal
            b.Cat("Serveur, sécurité et journal");
            b.Choice("sv_region", "Région affichée dans la liste des serveurs", "-1", null,
                "-1|Non précisée", "0|Est des États-Unis", "1|Ouest des États-Unis", "2|Amérique du Sud", "3|Europe", "4|Asie", "5|Australie", "6|Moyen-Orient", "7|Afrique", "255|Monde entier");
            b.Text("sv_tags", "Étiquettes de la liste des serveurs", "", "Séparées par des virgules.");
            b.Text("sv_contact", "Adresse de contact du responsable du serveur", "", null);
            b.Text("sv_steamgroup", "Groupe Steam du serveur (numéro)", "", null);
            b.Bool("sv_lan", "Serveur réservé au réseau local", false, "Allumé : les amis par Internet ne peuvent plus entrer.");
            b.Int("sv_visiblemaxplayers", "Places affichées dans la liste des serveurs", -1, -1, 33, "-1 = le vrai nombre.");
            b.Bool("sv_pausable", "Les joueurs peuvent mettre la partie en pause", false);
            b.Choice("sv_pure", "Vérification des fichiers des joueurs (sv_pure)", "0", "Empêche les modèles, textures et sons modifiés. Pris en compte au changement de carte.", "0|Aucune", "1|Selon la liste du serveur (pure_server_whitelist.txt)", "2|Stricte : fichiers officiels seulement");
            b.Bool("sv_pure_kick_clients", "Expulser un joueur dont les fichiers ne sont pas conformes", true, "Éteint : simple avertissement. Ne compte que si la vérification des fichiers est active.");
            b.Bool("sv_pure_trace", "Noter chaque vérification de fichier dans la console", false);
            b.Choice("sv_steamblockingcheck", "Vérifier les blocages Steam entre joueurs à l'arrivée", "0", null,
                "0|Non", "1|Simple message", "2|Refuser si un membre du groupe du serveur l'a bloqué", "3|Refuser si un joueur présent l'a bloqué", "4|Refuser s'il a bloqué un joueur présent");
            b.Choice("sv_allow_point_servercommand", "Les cartes peuvent lancer des commandes sur le serveur", "always", "Dangereux avec une carte dont tu n'es pas sûr.", "disallow|Jamais", "always|Toutes les cartes");
            b.Text("motdfile", "Fichier du message d'accueil", "motd.txt", "Fichier dans le dossier dod.");
            b.Text("motdfile_text", "Fichier du message d'accueil en texte simple", "motd_text.txt", "Pour les joueurs qui ont coupé les pages web d'accueil.");
            b.Bool("sv_motd_unload_on_dismissal", "Fermer vraiment la page d'accueil quand le joueur la quitte", false, "Coupe le son ou la vidéo d'une page d'accueil web.");
            b.Bool("sv_filterban", "Bannissement par adresse IP actif", true);
            b.Int("sv_rcon_banpenalty", "Bannissement après trop d'échecs à la console distante (minutes)", 0, 0, 100000, "0 = pour toujours.");
            b.Int("sv_rcon_maxfailures", "Échecs de mot de passe RCON avant bannissement", 10, 1, 20);
            b.Int("sv_rcon_minfailures", "Échecs RCON dans le délai ci-dessous avant bannissement", 5, 1, 20);
            b.Int("sv_rcon_minfailuretime", "Délai de comptage des échecs RCON (secondes)", 30, 1, 3600);
            b.Text("sv_rcon_whitelist_address", "Adresse jamais bannie par la console distante", "", "Ex. 127.0.0.1 pour ce PC.");
            b.Bool("sv_rcon_log", "Noter les commandes de la console distante dans le journal", true);
            b.Num("sv_maxuptimelimit", "Le serveur s'arrête en fin de carte après N heures de marche", 0, 0, 100000, "0 = jamais.");
            b.Int("sv_memlimit", "Le serveur s'arrête quand il est vide et dépasse N Mo de mémoire", 0, 0, 1000000, "0 = jamais.");
            b.Int("sv_shutdown_timeout_minutes", "Arrêt programmé (sv_shutdown) : attente max que le serveur se vide (minutes)", 360, 0, 100000);
            b.Choice("sv_lowedict_action", "Quand le serveur manque de place pour les objets", "0", null,
                "0|Ne rien faire", "1|Le noter dans le journal", "2|Tenter de relancer la partie", "3|Relancer la carte", "4|Passer à la carte suivante", "5|Lister tous les objets dans la console");
            b.Int("sv_lowedict_threshold", "Seuil d'objets libres qui déclenche l'action ci-dessus", 8, 0, 1920);
            b.Choice("log", "Tenir un journal du serveur", "off", "Fichiers écrits dans dod\\logs.", "on|Oui", "off|Non");
            b.Bool("sv_logfile", "Écrire le journal dans un fichier", true);
            b.Bool("sv_logecho", "Afficher aussi le journal dans la console", true);
            b.Bool("sv_logbans", "Noter les bannissements dans le journal", false);
            b.Bool("sv_log_onefile", "Un seul fichier de journal (au lieu d'un par carte)", false);
            b.Bool("sv_logflush", "Écrire le journal sur le disque à chaque ligne (plus lent)", false);
            b.Bool("sv_logfilecompress", "Compresser chaque journal terminé (.gz)", false);
            b.Text("sv_logsdir", "Dossier des journaux", "logs", "Dans le dossier dod.");
            b.Bool("sv_logblocks", "Noter les demandes d'infos bloquées (journal très gros)", false);
            b.Bool("sv_logdownloadlist", "Noter la liste des fichiers à télécharger au chargement d'une carte", true);
            b.Choice("mp_logdetail", "Détail des attaques dans le journal", "0", null, "0|Rien", "1|Tirs sur les ennemis", "2|Tirs sur les coéquipiers", "3|Les deux");
            b.Bool("log_verbose_enable", "Journal détaillé (position des joueurs à intervalle régulier)", false);
            b.Num("log_verbose_interval", "Intervalle du journal détaillé (secondes)", 3, 0.1, 3600);
        }
    }
}
