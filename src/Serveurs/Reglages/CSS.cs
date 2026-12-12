namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // Counter-Strike: Source : convars écrites dans cstrike\cfg\server.cfg.
        // Noms, drapeaux et valeurs par défaut vérifiés sur le wiki développeur de Valve
        // (« List of Counter-Strike: Source console commands and variables », révision 469337, lue par archive.org,
        // copie du 15/09/2026). Cette liste arrondit les décimales et vide les textes : les valeurs à virgule
        // (mp_roundtime 2.5, mp_buytime 1.5, sv_backspeed 0.6, sv_vote_quorum_ratio 0.6, mp_playerid_delay 0.5,
        // mp_playerid_hold 0.25) et les textes par défaut (bot_chatter normal, bot_join_team any, bot_quota_mode normal,
        // mp_humanteam any, tv_name SourceTV, mapcyclefile mapcycle.txt…) viennent du code source public du jeu (Source SDK 2013).
        // Les convars au drapeau « cheat » ne sont prises que si sv_cheats vaut 1 (l'aide de la ligne le rappelle).
        // Laissé de côté : les convars absentes de cette liste (sv_vote_issue_*, sv_hibernate…), celles héritées de
        // Team Fortress 2 sans effet ici (mp_tournament, mp_stalemate_*, mp_respawnwavetime, mp_waitingforplayers_*…),
        // les commandes à usage unique (mp_restartgame, bot_add, banid, exec…), les listes (mapcycle.txt, bans, motd),
        // l'éditeur de navigation des bots (nav_*) et les réglages de débogage.
        static void Game_css(SetBuilder b)
        {
            const string T = "Exige les triches (sv_cheats 1).";

            b.DeclareFile("cfg", "cfg", "cstrike\\cfg\\server.cfg");

            // ------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.In("cfg");
            b.Num("mp_roundtime", "Durée d'une manche (minutes)", 2.5, 1, 9);
            b.Int("mp_freezetime", "Temps figé au début de la manche pour acheter (secondes)", 6, 0, 60);
            b.Num("mp_buytime", "Temps pour acheter après le début de la manche (minutes)", 1.5, 0.25, 9);
            b.Int("mp_startmoney", "Argent de départ", 800, 800, 16000);
            b.Int("mp_maxrounds", "Nombre de manches avant de changer de carte", 0, 0, 1000, "0 = pas de limite.");
            b.Int("mp_timelimit", "Durée d'une carte (minutes)", 0, 0, 10000, "0 = pas de limite.");
            b.Bool("mp_friendlyfire", "Tir ami (on peut blesser ses coéquipiers)", false);
            b.Bool("mp_autoteambalance", "Équilibrage automatique des équipes", true);
            b.Bool("sv_alltalk", "Tout le monde s'entend au micro (sans équipes)", false);
            b.Int("bot_quota", "Nombre de bots", 0, 0, 64, "Voir la catégorie Bots pour la façon de compter.");
            b.Choice("bot_difficulty", "Difficulté des bots", "1", null, "0|Facile", "1|Normale", "2|Difficile", "3|Expert");
            b.Bool("sv_cheats", "Triches autorisées (sv_cheats)", false, "À allumer pour que les réglages marqués « Exige les triches » soient pris en compte. Les joueurs peuvent alors aussi utiliser les commandes de triche.");

            // ------------------------------------------------------------ Manches et fin de carte
            b.Cat("Manches et fin de carte");
            b.Int("mp_c4timer", "Délai avant l'explosion de la bombe (secondes)", 45, 10, 90);
            b.Int("mp_winlimit", "Manches gagnées par une équipe avant de changer de carte", 0, 0, 1000, "0 = pas de limite.");
            b.Int("mp_fraglimit", "Nombre d'éliminations qui termine la carte", 0, 0, 10000, "0 = pas de limite.");
            b.Int("mp_round_restart_delay", "Pause entre deux manches (secondes)", 5, 0, 10);
            b.Int("mp_chattime", "Temps pour discuter à la fin de la carte (secondes)", 10, 1, 120);
            b.Bool("mp_ignore_round_win_conditions", "La manche ne se termine jamais toute seule", false, "Utile pour s'entraîner ou pour certains modes de jeu (course, saut).");
            b.Bool("mp_clan_readyrestart", "La partie redémarre quand les deux équipes se disent prêtes", false);
            b.Text("mp_clan_ready_signal", "Mot à écrire dans le chat pour se dire prêt", "ready", null);
            b.Text("mapcyclefile", "Fichier de la rotation des cartes", "mapcycle.txt", "Fichier texte dans cstrike\\cfg, un nom de carte par ligne.");
            b.Text("nextlevel", "Carte suivante imposée", "", "Vide = la suivante dans la rotation.");
            b.Int("mp_mapcycle_empty_timeout_seconds", "Changer de carte si vide depuis (secondes)", 0, 0, 100000, "0 = jamais.");
            b.Bool("mp_holiday_nogifts", "Pas de cadeaux lâchés par les joueurs tués pendant les fêtes", false);
            b.Bool("sv_nowinpanel", "Cacher le panneau de victoire en fin de manche", false);
            b.Bool("sv_nomvp", "Pas d'étoile du meilleur joueur de la manche", false);
            b.Bool("sv_nonemesis", "Pas de « némésis » ni de « revanche »", false);
            b.Bool("sv_nostats", "Pas de statistiques ni de succès sur ce serveur", false);
            b.Bool("sv_disablefreezecam", "Pas d'arrêt sur image sur son tueur quand on meurt", false);

            // ------------------------------------------------------------ Équipes et discipline
            b.Cat("Équipes et discipline");
            b.Int("mp_limitteams", "Écart de joueurs permis entre les deux équipes", 2, 0, 30, "0 = pas de contrôle.");
            b.Choice("mp_humanteam", "Équipe imposée aux joueurs humains", "any", "Pratique pour jouer tous ensemble contre les bots.", "any|Au choix", "CT|Antiterroristes", "T|Terroristes");
            b.Bool("mp_autokick", "Expulser les joueurs inactifs et ceux qui tuent leurs coéquipiers", true);
            b.Bool("mp_tkpunish", "Qui tue un coéquipier meurt au début de la manche suivante", false);
            b.Int("mp_spawnprotectiontime", "Expulser qui tue un coéquipier dans les N premières secondes de la manche", 5, 0, 600);
            b.Int("mp_hostagepenalty", "Otages tués avant d'être expulsé", 13, 0, 1000, "0 = jamais.");
            b.Bool("mp_allowspectators", "Mode spectateur autorisé", true);
            b.Choice("mp_forcecamera", "Ce que les morts peuvent regarder", "1", null, "0|Tous les joueurs", "1|Seulement leur équipe", "2|Personne (vue fixe)");
            b.Bool("mp_fadetoblack", "Écran noir quand on meurt", false);
            b.Choice("mp_playerid", "Noms affichés quand on vise un joueur", "0", null, "0|Tous les noms", "1|Seulement son équipe", "2|Aucun nom");
            b.Num("mp_playerid_delay", "Délai avant d'afficher le nom du joueur visé (secondes)", 0.5, 0, 10);
            b.Num("mp_playerid_hold", "Temps pendant lequel le nom reste affiché (secondes)", 0.25, 0, 10);
            b.Bool("mp_flashlight", "Lampe torche autorisée", false);
            b.Bool("mp_footsteps", "Bruits de pas", true);
            b.Bool("mp_show_voice_icons", "Icône au-dessus de ceux qui parlent", true);
            b.Bool("sv_voiceenable", "Chat vocal", true);
            b.Bool("sv_ignoregrenaderadio", "Pas de message radio quand on lance une grenade", false);
            b.Bool("sv_hudhint_sound", "Son des bulles d'aide à l'écran", true);
            b.Int("decalfrequency", "Temps entre deux tags (sprays) d'un même joueur (secondes)", 10, 0, 3600);
            b.Int("sv_namechange_cooldown_seconds", "Attente entre deux changements de pseudo (secondes)", 30, 0, 3600);
            b.Bool("sv_allowminmodels", "Les joueurs peuvent afficher tout le monde avec le même modèle (cl_minmodels)", true);
            b.Bool("sv_competitive_minspec", "Imposer des réglages graphiques minimum (anti-avantage)", false, "Empêche certains réglages du jeu qui donnent un avantage en compétition.");
            b.Bool("sv_restrict_aspect_ratio_fov", "Limiter le champ de vision des écrans très larges", true);
            b.Bool("sv_allow_wait_command", "Les joueurs peuvent utiliser la commande wait dans leurs scripts", true);
            b.Bool("sv_allow_color_correction", "Les joueurs peuvent utiliser la correction des couleurs", true);
            b.Bool("sv_allow_voice_from_file", "Les joueurs peuvent diffuser un fichier son au micro", true);

            // ------------------------------------------------------------ Bots
            b.Cat("Bots");
            b.Choice("bot_quota_mode", "Façon de compter les bots", "normal", "Compléter : bots + humains = le nombre demandé. Proportionnel : N bots par humain.", "normal|Nombre fixe", "fill|Compléter jusqu'au nombre", "match|Proportionnel aux humains");
            b.Choice("bot_join_team", "Équipe des bots", "any", null, "any|Les deux", "T|Terroristes", "CT|Antiterroristes");
            b.Bool("bot_join_after_player", "Les bots attendent qu'un joueur arrive pour entrer", true);
            b.Int("bot_join_delay", "Attente des bots après un changement de carte (secondes)", 0, 0, 3600);
            b.Bool("bot_auto_vacate", "Les bots laissent leur place aux joueurs humains", true);
            b.Choice("bot_chatter", "Bavardage radio des bots", "normal", null, "off|Muets", "radio|Messages radio seulement", "minimal|Peu bavards", "normal|Normal");
            b.Text("bot_prefix", "Texte ajouté devant le nom des bots", "", "Ex. [BOT]. Tu peux écrire <difficulty> pour afficher leur niveau.");
            b.Text("bot_profile_db", "Fichier des profils de bots", "BotProfile.db", null);
            b.Bool("bot_defer_to_human", "Les bots laissent les humains s'occuper de la bombe et des otages", false);
            b.Bool("bot_auto_follow", "Les bots coopératifs suivent un joueur humain proche", false);
            b.Bool("bot_walk", "Les bots marchent toujours (ne courent jamais)", false);
            b.Bool("bot_allow_rogues", "Les bots peuvent parfois désobéir aux ordres radio", true);
            b.Int("bot_eco_limit", "Les bots n'achètent rien sous cette somme", 2000, 0, 16000, "0 = ils achètent toujours.");
            b.Bool("bot_allow_pistols", "Les bots utilisent les pistolets", true);
            b.Bool("bot_allow_shotguns", "Les bots utilisent les fusils à pompe", true);
            b.Bool("bot_allow_sub_machine_guns", "Les bots utilisent les pistolets-mitrailleurs", true);
            b.Bool("bot_allow_rifles", "Les bots utilisent les fusils d'assaut", true);
            b.Bool("bot_allow_machine_guns", "Les bots utilisent la mitrailleuse", true);
            b.Bool("bot_allow_snipers", "Les bots utilisent les fusils de précision", true);
            b.Bool("bot_allow_grenades", "Les bots utilisent les grenades", true);
            b.Bool("bot_stop", "Bots figés (intelligence coupée)", false, T);
            b.Bool("bot_zombie", "Les bots restent passifs et n'attaquent pas", false, T);
            b.Bool("bot_dont_shoot", "Les bots ne tirent pas", false, T);
            b.Bool("bot_crouch", "Les bots restent accroupis", false, T);
            b.Bool("bot_randombuy", "Les bots achètent leurs armes au hasard", false, T);

            // ------------------------------------------------------------ Mouvements et physique
            b.Cat("Mouvements et physique");
            b.Int("sv_gravity", "Gravité", 800, -10000, 10000, "800 = normal. Plus bas = on saute plus haut.");
            b.Num("sv_airaccelerate", "Contrôle en l'air", 10, 0, 10000, "Plus haut = on dirige mieux ses sauts (cartes de surf et de bunny hop : 100 à 1000).");
            b.Bool("sv_enablebunnyhopping", "Bunny hop sans limite de vitesse", false, "Éteint : le jeu freine le joueur qui enchaîne les sauts.");
            b.Bool("sv_enableboost", "Autoriser les anciennes astuces de propulsion (boost)", false);
            b.Num("sv_accelerate", "Accélération au sol", 10, 0, 1000);
            b.Num("sv_friction", "Adhérence au sol", 4, 0, 100);
            b.Num("sv_stopspeed", "Vitesse d'arrêt", 100, 0, 1000);
            b.Int("sv_maxspeed", "Vitesse maximum des joueurs", 320, 0, 10000);
            b.Num("sv_backspeed", "Vitesse en marche arrière (×)", 0.6, 0, 1);
            b.Int("sv_stepsize", "Hauteur de marche franchie sans sauter", 18, 0, 1000);
            b.Num("sv_wateraccelerate", "Accélération dans l'eau", 10, 0, 1000);
            b.Num("sv_waterfriction", "Frottement dans l'eau", 1, 0, 100);
            b.Int("sv_maxvelocity", "Vitesse maximum des objets", 3500, 0, 100000);
            b.Num("sv_bounce", "Rebond des objets (×)", 0, 0, 10);
            b.Int("sv_noclipspeed", "Vitesse du vol noclip", 5, 1, 1000);
            b.Int("sv_noclipaccelerate", "Accélération du vol noclip", 5, 1, 1000);
            b.Bool("sv_specnoclip", "Les spectateurs traversent les murs", true);
            b.Num("sv_specspeed", "Vitesse des spectateurs", 3, 0, 100);
            b.Num("sv_specaccelerate", "Accélération des spectateurs", 5, 0, 100);
            b.Bool("sv_turbophysics", "Physique allégée (plus rapide, moins précise)", false);
            b.Num("phys_timescale", "Vitesse de la physique (×)", 1, 0, 10);
            b.Num("phys_pushscale", "Force des explosions sur les objets (×)", 1, 0, 100);
            b.Int("sv_pushaway_force", "Force avec laquelle les joueurs repoussent les objets", 30000, 0, 1000000);
            b.Int("sv_pushaway_max_force", "Force maximum appliquée aux objets par les joueurs", 1000, 0, 1000000);
            b.Int("sv_pushaway_min_player_speed", "Vitesse sous laquelle un joueur ne repousse plus les objets", 75, 0, 10000, "Permet de se cacher accroupi derrière un objet sans le pousser.");
            b.Num("host_timescale", "Vitesse du jeu (×)", 1, 0.1, 10, "1 = normal, 0,5 = ralenti. " + T);
            b.Num("spec_freeze_time", "Durée de l'arrêt sur image après la mort (secondes)", 5, 0, 60, T);

            // ------------------------------------------------------------ Armes et munitions
            b.Cat("Armes et munitions");
            b.Bool("sv_legacy_grenade_damage", "Dégâts de grenade comme dans l'ancienne version du jeu", false);
            b.Int("ammo_hegrenade_max", "Grenades explosives portées au maximum", 1, 0, 100);
            b.Int("ammo_flashbang_max", "Grenades aveuglantes portées au maximum", 2, 0, 100);
            b.Int("ammo_smokegrenade_max", "Grenades fumigènes portées au maximum", 1, 0, 100);
            b.Int("ammo_9mm_max", "Réserve de balles 9 mm (Glock, MP5, TMP…)", 120, 0, 10000);
            b.Int("ammo_45acp_max", "Réserve de balles .45 ACP (USP, MAC-10, UMP)", 100, 0, 10000);
            b.Int("ammo_357sig_max", "Réserve de balles .357 SIG (P228)", 52, 0, 10000);
            b.Int("ammo_57mm_max", "Réserve de balles 5,7 mm (Five-SeveN, P90)", 100, 0, 10000);
            b.Int("ammo_50AE_max", "Réserve de balles .50 AE (Desert Eagle)", 35, 0, 10000);
            b.Int("ammo_556mm_max", "Réserve de balles 5,56 mm (M4A1, Famas, Galil, SG 552…)", 90, 0, 10000);
            b.Int("ammo_556mm_box_max", "Réserve de balles de la mitrailleuse M249", 200, 0, 10000);
            b.Int("ammo_762mm_max", "Réserve de balles 7,62 mm (AK-47, Scout, G3SG1)", 90, 0, 10000);
            b.Int("ammo_338mag_max", "Réserve de balles .338 (AWP)", 30, 0, 10000);
            b.Int("ammo_buckshot_max", "Réserve de cartouches de fusil à pompe", 32, 0, 10000);
            b.Choice("sv_showimpacts", "Montrer les impacts de balles (entraînement)", "0", "Rouge = vu par le joueur, bleu = compté par le serveur.", "0|Non", "1|Joueur et serveur", "2|Joueur seulement", "3|Serveur seulement");

            // ------------------------------------------------------------ Votes et SourceTV
            b.Cat("Votes et SourceTV");
            b.Bool("sv_allow_votes", "Votes des joueurs autorisés", true);
            b.Bool("sv_vote_allow_spectators", "Les spectateurs peuvent voter", false);
            b.Num("sv_vote_quorum_ratio", "Part de « oui » nécessaire pour qu'un vote passe (0,5 à 1)", 0.6, 0.5, 1);
            b.Int("sv_vote_creation_timer", "Attente entre deux votes d'un même joueur (secondes)", 150, 0, 36000);
            b.Int("sv_vote_failure_timer", "Attente avant de reproposer un vote refusé (secondes)", 300, 0, 36000);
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
            b.Bool("tv_autorecord", "Enregistrer toutes les parties en démo SourceTV", false, "Les fichiers .dem s'accumulent dans le dossier cstrike.");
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
            b.Int("fps_max", "Images par seconde du serveur au maximum", 300, 0, 1000, "0 = sans limite.");
            b.Int("net_splitpacket_maxrate", "Débit max des gros paquets découpés (octets/s)", 80000, 1000, 1000000);
            b.Num("net_maxcleartime", "Attente max avant l'envoi du paquet suivant (secondes)", 4, 0, 60, "0 = sans limite.");
            b.Int("sv_maxusrcmdprocessticks", "Commandes d'un joueur rejouées après une perte de paquets (ticks)", 24, 0, 1000, "0 = sans limite. Limite les tricheries de vitesse.");
            b.Int("sv_max_usercmd_future_ticks", "Avance maximum des commandes d'un joueur (ticks)", 8, 0, 1000, "Limite les tricheries de vitesse.");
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
            b.Int("sv_visiblemaxplayers", "Places affichées dans la liste des serveurs", -1, -1, 65, "-1 = le vrai nombre.");
            b.Bool("sv_pausable", "Les joueurs peuvent mettre la partie en pause", false);
            b.Choice("sv_pure", "Vérification des fichiers des joueurs (sv_pure)", "0", "Empêche les modèles, textures et sons modifiés. Pris en compte au changement de carte.", "0|Aucune", "1|Selon la liste du serveur (pure_server_whitelist.txt)", "2|Stricte : fichiers officiels seulement");
            b.Bool("sv_pure_kick_clients", "Expulser un joueur dont les fichiers ne sont pas conformes", true, "Éteint : simple avertissement. Ne compte que si la vérification des fichiers est active.");
            b.Bool("sv_pure_trace", "Noter chaque vérification de fichier dans la console", false);
            b.Choice("sv_steamblockingcheck", "Vérifier les blocages Steam entre joueurs à l'arrivée", "0", null,
                "0|Non", "1|Simple message", "2|Refuser si un membre du groupe du serveur l'a bloqué", "3|Refuser si un joueur présent l'a bloqué", "4|Refuser s'il a bloqué un joueur présent");
            b.Text("motdfile", "Fichier du message d'accueil", "motd.txt", "Fichier dans le dossier cstrike.");
            b.Text("motdfile_text", "Fichier du message d'accueil en texte simple", "motd_text.txt", "Pour les joueurs qui ont coupé les pages web d'accueil.");
            b.Bool("sv_motd_unload_on_dismissal", "Fermer vraiment la page d'accueil quand le joueur la quitte", false, "Coupe le son ou la vidéo d'une page d'accueil web.");
            b.Bool("sv_filterban", "Bannissement par adresse IP actif", true);
            b.Int("sv_rcon_banpenalty", "Bannissement après trop d'échecs à la console distante (minutes)", 0, 0, 100000, "0 = pour toujours.");
            b.Int("sv_rcon_maxfailures", "Échecs de mot de passe RCON avant bannissement", 10, 1, 1000);
            b.Int("sv_rcon_minfailures", "Échecs RCON dans le délai ci-dessous avant bannissement", 5, 1, 1000);
            b.Int("sv_rcon_minfailuretime", "Délai de comptage des échecs RCON (secondes)", 30, 1, 3600);
            b.Text("sv_rcon_whitelist_address", "Adresse jamais bannie par la console distante", "", "Ex. 127.0.0.1 pour ce PC.");
            b.Bool("sv_rcon_log", "Noter les commandes de la console distante dans le journal", true);
            b.Num("sv_maxuptimelimit", "Le serveur s'arrête en fin de carte après N heures de marche", 0, 0, 100000, "0 = jamais.");
            b.Int("sv_shutdown_timeout_minutes", "Arrêt programmé (sv_shutdown) : attente max que le serveur se vide (minutes)", 360, 0, 100000);
            b.Choice("sv_lowedict_action", "Quand le serveur manque de place pour les objets", "0", null,
                "0|Ne rien faire", "1|Le noter dans le journal", "2|Tenter de relancer la partie", "3|Relancer la carte", "4|Passer à la carte suivante", "5|Lister tous les objets dans la console");
            b.Int("sv_lowedict_threshold", "Seuil d'objets libres qui déclenche l'action ci-dessus", 8, 0, 1920);
            b.Choice("log", "Tenir un journal du serveur", "off", "Fichiers écrits dans cstrike\\logs.", "on|Oui", "off|Non");
            b.Bool("sv_logfile", "Écrire le journal dans un fichier", true);
            b.Bool("sv_logecho", "Afficher aussi le journal dans la console", true);
            b.Bool("sv_logbans", "Noter les bannissements dans le journal", false);
            b.Bool("sv_log_onefile", "Un seul fichier de journal (au lieu d'un par carte)", false);
            b.Bool("sv_logflush", "Écrire le journal sur le disque à chaque ligne (plus lent)", false);
            b.Bool("sv_logfilecompress", "Compresser chaque journal terminé (.gz)", false);
            b.Text("sv_logsdir", "Dossier des journaux", "logs", "Dans le dossier cstrike.");
            b.Bool("sv_logblocks", "Noter les demandes d'infos bloquées (journal très gros)", false);
            b.Bool("sv_logdownloadlist", "Noter la liste des fichiers à télécharger au chargement d'une carte", true);
            b.Choice("mp_logdetail", "Détail des attaques dans le journal", "0", null, "0|Rien", "1|Tirs sur les ennemis", "2|Tirs sur les coéquipiers", "3|Les deux");
            b.Bool("log_verbose_enable", "Journal détaillé (position des joueurs à intervalle régulier)", false);
            b.Num("log_verbose_interval", "Intervalle du journal détaillé (secondes)", 3, 0.1, 3600);
        }
    }
}
