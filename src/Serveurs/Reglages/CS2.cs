namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // Counter-Strike 2 : convars de partie. Le bloc est écrit dans server.cfg et recopié dans les
        // gamemode_*_server.cfg (exécutés après le fichier du mode, donc ils gagnent sur lui).
        // Défauts = valeurs du mode Compétitif (mode par défaut de MyDashboard) ; l'aide signale les autres modes quand ça change beaucoup.
        static void Game_cs2(SetBuilder b)
        {
            b.DeclareFile("cfg", "cfg", "game\\csgo\\cfg\\server.cfg").Also(
                "game\\csgo\\cfg\\gamemode_competitive_server.cfg", "game\\csgo\\cfg\\gamemode_casual_server.cfg",
                "game\\csgo\\cfg\\gamemode_deathmatch_server.cfg", "game\\csgo\\cfg\\gamemode_armsrace_server.cfg",
                "game\\csgo\\cfg\\gamemode_competitive2v2_server.cfg");

            // ------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.Old("mode");
            b.Old("bots");
            b.In("cfg");
            b.Int("mp_maxrounds", "Manches par match", 24, 0, 1000, "Compétitif 24, occasionnel 15, partenaires 16. 0 = pas de limite.");
            b.Num("mp_roundtime", "Durée d'une manche (minutes)", 1.92, 0, 60, "Compétitif 1,92 (1 min 55), occasionnel 3.");
            b.Int("mp_freezetime", "Temps d'achat immobile en début de manche (secondes)", 15, 0, 120, "Compétitif 15, occasionnel 5.");
            b.Int("mp_buytime", "Temps pour acheter après le début de manche (secondes)", 20, 0, 3600, "Compétitif 20, occasionnel 45.");
            b.Int("mp_startmoney", "Argent de départ", 800, 0, 65535, "Compétitif 800, occasionnel 1000.");
            b.Bool("mp_friendlyfire", "Tir allié (on peut blesser ses coéquipiers)", true);
            b.Int("mp_warmuptime", "Durée de l'échauffement (secondes)", 120, 0, 3600, "Compétitif 120, occasionnel 60.");
            b.Choice("bot_difficulty", "Niveau des bots", "2", "Occasionnel : normal.", "0|Facile", "1|Normal", "2|Difficile", "3|Expert");
            b.Bool("mp_autoteambalance", "Équilibrer les équipes automatiquement", true);
            b.Int("mp_limitteams", "Écart de joueurs permis entre les équipes", 2, 0, 64, "0 = pas de contrôle.");
            b.Bool("sv_cheats", "Triches autorisées (sv_cheats)", false, "Pour s'entraîner seulement.");

            // ------------------------------------------------------------ Manches et match
            b.Cat("Manches et match");
            b.Num("mp_roundtime_defuse", "Durée d'une manche sur carte à bombe (minutes)", 1.92, 0, 60, "0 = comme la durée d'une manche.");
            b.Num("mp_roundtime_hostage", "Durée d'une manche sur carte à otages (minutes)", 1.92, 0, 60, "0 = comme la durée d'une manche.");
            b.Int("mp_timelimit", "Durée max d'une carte (minutes)", 0, 0, 1000, "0 = pas de limite.");
            b.Int("mp_winlimit", "Manches gagnantes pour finir le match", 0, 0, 1000, "0 = pas de limite.");
            b.Bool("mp_halftime", "Changement de camp à la mi-temps", true, "Éteint en occasionnel.");
            b.Int("mp_halftime_duration", "Durée de la mi-temps (secondes)", 15, 0, 300);
            b.Bool("mp_match_can_clinch", "Le match finit dès qu'une équipe ne peut plus être rattrapée", true);
            b.Bool("mp_overtime_enable", "Prolongations en cas d'égalité", false);
            b.Int("mp_overtime_maxrounds", "Manches par prolongation", 6, 1, 100);
            b.Int("mp_overtime_startmoney", "Argent au début des prolongations", 10000, 0, 65535);
            b.Int("mp_overtime_limit", "Prolongations au maximum", 0, 0, 100, "0 = illimité.");
            b.Int("mp_round_restart_delay", "Pause entre deux manches (secondes)", 7, 0, 60, "Occasionnel 10.");
            b.Int("mp_match_restart_delay", "Pause avant le match suivant (secondes)", 25, 0, 600);
            b.Int("mp_win_panel_display_time", "Affichage du tableau de victoire (secondes)", 3, 0, 60);
            b.Int("mp_join_grace_time", "On peut encore rejoindre après le début de manche (secondes)", 0, 0, 600);
            b.Bool("mp_match_end_restart", "À la fin du match, recommencer sur la même carte", false);
            b.Bool("mp_match_end_changelevel", "À la fin du match, recharger la carte", false);
            b.Bool("mp_endmatch_votenextmap", "Vote pour la carte suivante en fin de match", true);
            b.Int("mp_endmatch_votenextleveltime", "Durée du vote de carte (secondes)", 20, 1, 300);
            b.Bool("mp_ignore_round_win_conditions", "Les manches ne se terminent jamais", false, "Pratique pour s'entraîner.");
            b.Int("mp_team_timeout_max", "Temps morts par équipe", 1, 0, 100);
            b.Int("mp_team_timeout_time", "Durée d'un temps mort (secondes)", 60, 1, 600);
            b.Int("mp_technical_timeout_per_team", "Pauses techniques par équipe", 1, 0, 100);

            // ------------------------------------------------------------ Échauffement
            b.Cat("Échauffement");
            b.Bool("mp_warmup_online_enabled", "Échauffement en début de match", true);
            b.Bool("mp_warmup_pausetimer", "Échauffement sans fin", false, "Allumé : on reste en échauffement jusqu'à ce qu'un admin le termine.");
            b.Int("mp_warmuptime_all_players_connected", "Échauffement quand tout le monde est là (secondes)", 15, 0, 3600, "0 = désactivé.");
            b.Int("mp_endwarmup_player_count", "Joueurs connectés pour finir l'échauffement plus tôt", 0, 0, 64, "0 = il faut le maximum de joueurs du mode.");
            b.Bool("mp_warmup_items_nocost", "Armes gratuites pendant l'échauffement", false);

            // ------------------------------------------------------------ Argent
            b.Cat("Argent");
            b.Int("mp_maxmoney", "Argent maximum", 16000, 0, 65535, "Occasionnel 10000, partenaires 8000.");
            b.Int("mp_afterroundmoney", "Argent donné à tous après chaque manche", 0, 0, 65535);
            b.Bool("mp_playercashawards", "Les joueurs gagnent de l'argent par leurs actions", true);
            b.Bool("mp_teamcashawards", "Les équipes gagnent de l'argent (victoire, défaite…)", true);
            b.Int("mp_economy_reset_rounds", "Remise à zéro de l'argent toutes les N manches", 0, 0, 100, "0 = jamais.");
            b.Int("mp_starting_losses", "Série de défaites au départ", 1, 0, 10);
            b.Int("mp_consecutive_loss_max", "Défaites d'affilée comptées au maximum pour le bonus", 4, 0, 20);
            b.Int("cash_team_loser_bonus", "Bonus de l'équipe perdante", 1400, 0, 65535);
            b.Int("cash_team_loser_bonus_consecutive_rounds", "Bonus en plus par défaite d'affilée", 500, 0, 65535);
            b.Int("cash_team_bonus_shorthanded", "Bonus de l'équipe en sous-nombre", 1000, 0, 65535);
            b.Int("cash_team_terrorist_win_bomb", "Victoire des terroristes par la bombe", 3500, 0, 65535);
            b.Int("cash_team_win_by_defusing_bomb", "Victoire des antiterroristes par désamorçage", 3500, 0, 65535);
            b.Int("cash_team_elimination_bomb_map", "Victoire par élimination (carte à bombe)", 3250, 0, 65535);
            b.Int("cash_team_win_by_time_running_out_bomb", "Victoire au temps (carte à bombe)", 3250, 0, 65535);
            b.Int("cash_team_planted_bomb_but_defused", "Bonus des terroristes si la bombe posée est désamorcée", 600, 0, 65535);
            b.Int("cash_player_killed_enemy_default", "Prime par ennemi tué", 300, 0, 65535, "Varie ensuite selon l'arme.");
            b.Num("cash_player_killed_enemy_factor", "Primes d'élimination selon l'arme (×)", 1, 0, 100);
            b.Int("cash_player_bomb_planted", "Prime pour avoir posé la bombe", 300, 0, 65535);
            b.Int("cash_player_bomb_defused", "Prime pour avoir désamorcé la bombe", 300, 0, 65535);
            b.Int("cash_player_killed_teammate", "Pénalité pour avoir tué un coéquipier", -300, -65535, 0);

            // ------------------------------------------------------------ Achats et armes
            b.Cat("Achats et armes");
            b.Choice("mp_buy_anywhere", "Acheter n'importe où (hors zone d'achat)", "0", null, "0|Non", "1|Les deux équipes", "2|Terroristes", "3|Antiterroristes");
            b.Choice("mp_buy_during_immunity", "Acheter pendant l'immunité de réapparition", "0", null, "0|Non", "1|Les deux équipes", "2|Terroristes", "3|Antiterroristes");
            b.Bool("mp_buy_allow_grenades", "Grenades en vente", true);
            b.Int("mp_buy_allow_guns", "Armes en vente (code)", 255, 0, 255, "255 = toutes. Additionne : pistolets 1, mitraillettes 2, fusils 4, fusils à pompe 8, précision 16, lourdes 32.");
            b.Int("mp_weapons_allow_zeus", "Tasers achetables par manche", 5, -1, 100, "-1 = illimité, 0 = interdit. Occasionnel 2.");
            b.Int("mp_weapons_allow_typecount", "Achats de la même arme par manche", 5, -1, 100, "-1 = illimité. Occasionnel 2.");
            b.Bool("mp_weapons_allow_heavyassaultsuit", "Armure lourde en vente", false);
            b.Bool("mp_weapons_allow_map_placed", "Garder les armes posées sur la carte", true);
            b.Choice("mp_free_armor", "Armure offerte", "0", "Occasionnel : gilet + casque.", "0|Non", "1|Gilet", "2|Gilet + casque");
            b.Choice("mp_defuser_allocation", "Kits de désamorçage offerts", "0", "Occasionnel : à tous.", "0|Aucun", "1|Au hasard", "2|À tous les antiterroristes");
            b.Text("mp_ct_default_primary", "Arme principale de départ des antiterroristes", "", "Ex. weapon_m4a1. Vide = aucune.");
            b.Text("mp_ct_default_secondary", "Pistolet de départ des antiterroristes", "weapon_hkp2000", null);
            b.Text("mp_ct_default_grenades", "Grenades de départ des antiterroristes", "", "Séparées par des espaces (ex. weapon_flashbang weapon_smokegrenade).");
            b.Text("mp_t_default_primary", "Arme principale de départ des terroristes", "", "Ex. weapon_ak47. Vide = aucune.");
            b.Text("mp_t_default_secondary", "Pistolet de départ des terroristes", "weapon_glock", null);
            b.Text("mp_t_default_grenades", "Grenades de départ des terroristes", "", "Séparées par des espaces.");
            b.Int("ammo_grenade_limit_total", "Grenades portées au maximum", 4, 0, 20, "Occasionnel 3.");
            b.Int("ammo_grenade_limit_flashbang", "Flashs portées au maximum", 2, 0, 20, "Occasionnel 1.");
            b.Choice("mp_death_drop_gun", "Arme lâchée à la mort", "1", null, "0|Aucune", "1|La meilleure", "2|Celle en main (sinon la meilleure)");
            b.Choice("mp_death_drop_grenade", "Grenades lâchées à la mort", "3", null, "0|Aucune", "1|La meilleure", "2|Celle en main (sinon la meilleure)", "3|Toutes");
            b.Bool("mp_death_drop_defuser", "Kit de désamorçage lâché à la mort", true);
            b.Bool("mp_death_drop_taser", "Taser lâché à la mort", true);
            b.Bool("mp_drop_knife_enable", "On peut lâcher son couteau", false);
            b.Bool("mp_drop_grenade_enable", "On peut lâcher ses grenades", true);

            // ------------------------------------------------------------ Bombe et otages
            b.Cat("Bombe et otages");
            b.Int("mp_c4timer", "Compte à rebours de la bombe (secondes)", 40, 10, 300);
            b.Bool("mp_give_player_c4", "Un terroriste reçoit la bombe", true);
            b.Bool("mp_anyone_can_pickup_c4", "Tout le monde peut ramasser la bombe", false);
            b.Bool("mp_plant_c4_anywhere", "La bombe se pose n'importe où", false);
            b.Bool("mp_c4_cannot_be_defused", "La bombe ne peut pas être désamorcée", false);
            b.Int("mp_hostages_max", "Otages au maximum", 2, 0, 20);
            b.Bool("mp_hostages_takedamage", "Les otages peuvent être blessés", false);
            b.Int("mp_hostages_rescuetime", "Temps ajouté quand un otage est atteint (minutes)", 1, 0, 60);

            // ------------------------------------------------------------ Réapparition et règles spéciales
            b.Cat("Réapparition et règles spéciales");
            b.Bool("mp_respawn_on_death_t", "Les terroristes réapparaissent après leur mort", false);
            b.Bool("mp_respawn_on_death_ct", "Les antiterroristes réapparaissent après leur mort", false);
            b.Choice("mp_use_respawn_waves", "Réapparition par vagues", "0", null, "0|Non", "1|Par vagues", "2|Quand toute l'équipe est morte");
            b.Int("mp_respawnwavetime_t", "Délai entre vagues, terroristes (secondes)", 10, 0, 600);
            b.Int("mp_respawnwavetime_ct", "Délai entre vagues, antiterroristes (secondes)", 10, 0, 600);
            b.Int("mp_respawn_immunitytime", "Invincibilité après réapparition (secondes)", -1, -1, 60, "-1 = aucune. Match à mort 10.");
            b.Choice("mp_randomspawn", "Points d'apparition au hasard", "0", null, "0|Non", "1|Les deux équipes", "2|Terroristes", "3|Antiterroristes");
            b.Bool("mp_teammates_are_enemies", "Chacun pour soi (les coéquipiers sont des ennemis)", false);
            b.Bool("mp_damage_headshot_only", "Seuls les tirs dans la tête blessent", false);
            b.Choice("sv_infinite_ammo", "Munitions infinies", "0", "Peut demander les triches (sv_cheats).", "0|Non", "1|Infinies (sans recharger)", "2|Chargeurs infinis (il faut recharger)");

            // ------------------------------------------------------------ Équipes et tir allié
            b.Cat("Équipes et tir allié");
            b.Choice("mp_solid_teammates", "Collision entre coéquipiers", "1", null, "0|On se traverse", "1|Solides", "2|On peut monter sur la tête");
            b.Num("ff_damage_reduction_bullets", "Dégâts des balles sur un coéquipier (0 à 1)", 0.33, 0, 1, "1 = autant qu'un ennemi. Occasionnel 0.");
            b.Num("ff_damage_reduction_grenade", "Dégâts des grenades sur un coéquipier (0 à 1)", 0.85, 0, 1);
            b.Num("ff_damage_reduction_grenade_self", "Dégâts de ses propres grenades (0 à 1)", 1, 0, 1);
            b.Num("ff_damage_reduction_other", "Autres dégâts sur un coéquipier (0 à 1)", 0.4, 0, 1);
            b.Bool("mp_autokick", "Expulser les joueurs inactifs ou qui tuent leurs coéquipiers", true);
            b.Bool("mp_tkpunish", "Punir le tueur de coéquipier à la manche suivante", false);
            b.Int("mp_spawnprotectiontime", "Expulsion si on tue un coéquipier dans les N premières secondes", 5, 0, 60);
            b.Choice("mp_humanteam", "Équipe imposée aux humains", "any", null, "any|Au choix", "CT|Antiterroristes", "T|Terroristes");
            b.Text("mp_teamname_1", "Nom de l'équipe 1", "", null);
            b.Text("mp_teamname_2", "Nom de l'équipe 2", "", null);
            b.Int("mp_spectators_max", "Spectateurs au maximum", 2, 0, 64);
            b.Choice("mp_forcecamera", "Ce que voient les morts", "1", "Occasionnel : tout le monde.", "0|Tout le monde", "1|Leur équipe seulement", "2|Rien (écran noir)");

            // ------------------------------------------------------------ Mouvements
            b.Cat("Mouvements");
            b.Int("sv_gravity", "Gravité", 800, 0, 10000, "800 = normal ; plus bas = on saute plus haut.");
            b.Num("sv_airaccelerate", "Contrôle en l'air", 12, 0, 1000, "Plus haut = on dirige mieux ses sauts (surf, bhop).");
            b.Num("sv_accelerate", "Accélération au sol", 5.5, 0, 100);
            b.Num("sv_friction", "Adhérence au sol", 5.2, 0, 100);
            b.Int("sv_maxspeed", "Vitesse de course maximum", 320, 0, 10000);
            b.Num("sv_falldamage_scale", "Dégâts de chute (×)", 1, 0, 100);
            b.Bool("sv_enablebunnyhopping", "Pas de limite de vitesse en sautant (bunny hop)", false);
            b.Bool("sv_autobunnyhopping", "Saut automatique en gardant la touche appuyée", false);
            b.Num("sv_staminamax", "Fatigue maximale", 80, 0, 100, "0 = pas de ralentissement après les sauts.");
            b.Num("sv_staminajumpcost", "Fatigue par saut", 0.08, 0, 1);
            b.Num("sv_staminalandcost", "Fatigue à l'atterrissage", 0.05, 0, 1);

            // ------------------------------------------------------------ Voix et chat
            b.Cat("Voix et chat");
            b.Bool("sv_voiceenable", "Chat vocal", true);
            b.Bool("sv_alltalk", "Les deux équipes s'entendent", false);
            b.Bool("sv_full_alltalk", "Tout le monde s'entend (spectateurs compris)", false);
            b.Bool("sv_deadtalk", "Les morts peuvent parler aux vivants", true, "Éteint en occasionnel.");
            b.Bool("sv_talk_enemy_dead", "Les morts entendent les ennemis morts", false, "Allumé en occasionnel.");
            b.Bool("sv_talk_enemy_living", "Les vivants entendent les ennemis vivants", false);
            b.Bool("sv_auto_full_alltalk_during_warmup_half_end", "Tout le monde s'entend pendant l'échauffement et la mi-temps", false);
            b.Bool("sv_allchat", "Tout le monde lit le chat écrit", true);
            b.Choice("sv_spec_hear", "Qui les spectateurs entendent", "1", null, "0|Les spectateurs", "1|Tout le monde", "2|L'équipe regardée", "3|Eux-mêmes seulement", "4|Personne");
            b.Bool("sv_ignoregrenaderadio", "Couper les annonces « Grenade ! »", false);

            // ------------------------------------------------------------ Votes
            b.Cat("Votes");
            b.Bool("sv_allow_votes", "Votes autorisés", true);
            b.Bool("sv_vote_issue_kick_allowed", "Vote pour expulser un joueur", true);
            b.Int("sv_vote_kick_ban_duration", "Bannissement après un vote d'expulsion (minutes)", 15, 0, 10000);
            b.Bool("sv_vote_issue_changelevel_allowed", "Vote pour changer de carte", true);
            b.Bool("sv_vote_to_changelevel_before_match_point", "Pas de vote de carte à la balle de match", false);
            b.Bool("sv_vote_issue_restart_game_allowed", "Vote pour recommencer la partie", false);
            b.Bool("sv_vote_issue_timeout_allowed", "Vote pour un temps mort", true);
            b.Bool("sv_vote_issue_surrrender_allowed", "Vote pour abandonner", true);
            b.Bool("sv_vote_allow_spectators", "Les spectateurs peuvent lancer un vote", false);
            b.Int("sv_vote_timer_duration", "Durée d'un vote (secondes)", 15, 1, 300);
            b.Int("sv_vote_creation_timer", "Attente entre deux votes d'un même joueur (secondes)", 120, 0, 3600);
            b.Num("sv_vote_quorum_ratio", "Part de votants nécessaire (0 à 1)", 0.501, 0, 1);

            // ------------------------------------------------------------ Bots
            b.Cat("Bots");
            b.Choice("bot_quota_mode", "Façon de compléter avec des bots", "competitive", "Le nombre de bots se règle avec « Compléter les équipes avec des bots ».",
                "normal|Nombre fixe", "fill|Compléter jusqu'au nombre de joueurs", "match|Autant de bots que d'humains", "competitive|Compétitif", "fill_with_minimum|Compléter (avec un minimum)");
            b.Choice("bot_join_team", "Équipe des bots", "any", null, "any|Les deux", "T|Terroristes", "CT|Antiterroristes");
            b.Bool("bot_join_after_player", "Les bots attendent qu'un humain arrive", true);
            b.Bool("sv_auto_adjust_bot_difficulty", "Niveau des bots ajusté selon les joueurs", true);
            b.Choice("bot_chatter", "Les bots parlent", "normal", null, "off|Jamais", "radio|Radio seulement", "minimal|Peu", "normal|Normalement");
            b.Bool("bot_defer_to_human_goals", "Les bots laissent les objectifs aux humains", true);
            b.Bool("bot_defer_to_human_items", "Les bots laissent la bombe et les kits aux humains", true);
            b.Bool("bot_allow_rogues", "Bots indisciplinés de temps en temps", true);
            b.Bool("bot_allow_pistols", "Les bots utilisent les pistolets", true);
            b.Bool("bot_allow_sub_machine_guns", "Les bots utilisent les mitraillettes", true);
            b.Bool("bot_allow_shotguns", "Les bots utilisent les fusils à pompe", true);
            b.Bool("bot_allow_rifles", "Les bots utilisent les fusils d'assaut", true);
            b.Bool("bot_allow_snipers", "Les bots utilisent les fusils de précision", true);
            b.Bool("bot_allow_machine_guns", "Les bots utilisent les mitrailleuses", true);
            b.Bool("bot_allow_grenades", "Les bots utilisent les grenades", true);

            // ------------------------------------------------------------ Entraînement et affichage
            b.Cat("Entraînement et affichage");
            b.Choice("sv_showimpacts", "Montrer les impacts de balles", "0", null, "0|Non", "1|Client et serveur", "2|Client seulement", "3|Serveur seulement");
            b.Bool("sv_grenade_trajectory_prac_pipreview", "Aperçu de la trajectoire des grenades", false);
            b.Int("sv_grenade_trajectory_prac_trailtime", "Trajectoire des grenades visible pendant (secondes)", 0, 0, 60);
            b.Choice("sv_disable_radar", "Radar", "0", null, "0|Normal", "1|Toujours désactivé", "2|Désactivé pendant l'échauffement");
            b.Bool("sv_teamid_overhead", "Noms des coéquipiers au-dessus des têtes", true);
            b.Bool("mp_display_kill_assists", "Afficher et compter les assistances", true);
            b.Bool("mp_weapons_glow_on_ground", "Les armes au sol brillent", false);

            // ------------------------------------------------------------ Serveur et diffusion
            b.Cat("Serveur et diffusion");
            b.Bool("sv_hibernate_when_empty", "Mise en veille quand le serveur est vide", true);
            b.Int("sv_visiblemaxplayers", "Places affichées dans la liste des serveurs", -1, -1, 128, "-1 = le vrai nombre.");
            b.Text("sv_tags", "Étiquettes de la liste des serveurs", "", "Séparées par des virgules.");
            b.Text("sv_steamgroup", "Groupe Steam du serveur (numéro)", "", null);
            b.Bool("sv_steamgroup_exclusive", "Réservé au groupe Steam quand le serveur est vide", false);
            b.Int("sv_kick_ban_duration", "Bannissement après une expulsion (minutes)", 15, 0, 10000);
            b.Choice("sv_kick_players_with_cooldown", "Expulser les joueurs sanctionnés", "1", null, "0|Non", "1|Non fiables ou condamnés par Overwatch", "2|Toute sanction en cours");
            b.Bool("tv_enable", "Diffusion CSTV (spectateurs en différé)", false);
            b.Int("tv_delay", "Différé de la diffusion (secondes)", 105, 0, 600, "Occasionnel 30.");
            b.Bool("tv_autorecord", "Enregistrer chaque match (démo)", false);
            b.Int("tv_maxclients", "Spectateurs CSTV au maximum", 128, 0, 255);
        }
    }
}
