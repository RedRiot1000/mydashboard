namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // Team Fortress 2 : convars écrites dans tf\cfg\server.cfg (relu à chaque changement de carte).
        // Noms, valeurs par défaut, bornes et drapeaux vérifiés sur le wiki développeur de Valve
        // (« List of Team Fortress 2 console commands and variables », révision 522751 du 12 octobre 2026, lue par archive.org).
        // Valeurs de sv_pure et de sv_region : wiki officiel TF2 (« Dedicated server configuration »).
        // Les convars au drapeau « cheat » ne sont prises que si sv_cheats vaut 1 (l'aide de chaque ligne le rappelle).
        // sv_pure et log sont des commandes, acceptées telles quelles dans server.cfg.
        // Laissé de côté : les convars « devonly » et « hidden » (tf_gamemode_*, mp_waitingforplayers_time, mp_capstyle,
        // tf_stalematechangeclasstime, tf_parachute_*…) qu'un server.cfg ne peut pas changer sans SourceMod (sm_cvar),
        // les actions (mp_restartgame, mp_scrambleteams, tf_bot_add, nextlevel…), les listes (mapcycle.txt, liste blanche
        // d'objets du tournoi, missions MvM, bannis), l'ancien matchmaking (tf_mm_*, tf_server_identity_*),
        // le port et le mot de passe de SourceTV, le détail fin des bots, de SourceTV, du ballon de PASS Time, des boss
        // d'Halloween et du réseau (sv_client_*_interp_ratio, sv_lowedict_*, net_splitpacket_maxrate…).
        static void Game_tf2(SetBuilder b)
        {
            const string T = "Exige les triches (sv_cheats 1).";

            b.DeclareFile("cfg", "cfg", "tf\\cfg\\server.cfg");

            // ------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.In("cfg");
            b.Int("mp_timelimit", "Durée d'une carte (minutes)", 0, 0, 10000, "0 = pas de limite. La carte change à la fin de la manche en cours.");
            b.Int("mp_maxrounds", "Manches jouées avant de changer de carte", 0, 0, 1000, "0 = pas de limite.");
            b.Int("mp_winlimit", "Manches gagnées par une équipe avant de changer de carte", 0, 0, 1000, "0 = pas de limite.");
            b.Bool("tf_weapon_criticals", "Coups critiques aléatoires", true);
            b.Bool("tf_damage_disablespread", "Dégâts fixes (pas de variation au hasard)", true);
            b.Bool("tf_use_fixed_weaponspreads", "Fusils à pompe : plombs toujours répartis de la même façon", false, "Éteint : dispersion au hasard à chaque tir.");
            b.Choice("mp_autoteambalance", "Équilibrage automatique des équipes", "1", null, "0|Non", "1|Oui, on déplace des joueurs d'office", "2|Oui, on demande des volontaires");
            b.Bool("mp_disable_respawn_times", "Réapparition immédiate (pas d'attente après la mort)", false);
            b.Bool("sv_alltalk", "Tout le monde s'entend au micro (les deux équipes)", false);
            b.Bool("mp_friendlyfire", "Tir ami (on peut blesser ses coéquipiers)", false);
            b.Int("tf_bot_quota", "Nombre de bots", 0, 0, 100, "Les bots ne savent jouer que sur les cartes qui ont un fichier de navigation. Voir la catégorie « Bots et tournoi ».");
            b.Choice("tf_forced_holiday", "Événement forcé toute l'année", "0", "Active les cartes et objets de la fête choisie.", "0|Aucun", "1|Anniversaire de TF2", "2|Halloween", "3|Noël (Smissmas)");
            b.Bool("sv_cheats", "Triches autorisées (sv_cheats)", false, "À allumer pour que les réglages marqués « Exige les triches » soient pris en compte. Les joueurs peuvent alors aussi utiliser les commandes de triche.");
            b.Choice("sv_pure", "Fichiers modifiés acceptés chez les joueurs (sv_pure)", "0", "Skins, sons et modèles personnalisés que les joueurs ont installés chez eux.",
                "-1|Tout est accepté", "0|Presque tout (règles minimales)", "1|Liste blanche du serveur", "2|Fichiers officiels seulement");

            // ------------------------------------------------------------ Manches et cartes
            b.Cat("Manches et cartes");
            b.Int("mp_windifference", "Écart de score entre les équipes qui fait changer de carte", 0, 0, 1000, "0 = pas de limite.");
            b.Int("mp_windifference_min", "Score minimum pour que l'écart de score compte", 0, 0, 1000);
            b.Bool("mp_match_end_at_timelimit", "Couper la manche en cours quand la durée de la carte est atteinte", false, "Éteint : on attend la fin de la manche.");
            b.Int("mp_bonusroundtime", "Temps d'humiliation après une manche (secondes)", 15, 5, 15, "Le moment où les gagnants achèvent les perdants.");
            b.Int("mp_chattime", "Temps pour discuter à la fin de la carte (secondes)", 10, 1, 120);
            b.Bool("mp_enableroundwaittime", "Pause de préparation entre les manches", true);
            b.Bool("mp_stalemate_enable", "Mort subite en cas d'égalité", false);
            b.Int("mp_stalemate_timelimit", "Durée de la mort subite (secondes)", 240, 0, 3600);
            b.Bool("mp_stalemate_meleeonly", "Mort subite au corps à corps seulement", false);
            b.Bool("tf_overtime_nag", "L'annonceuse insiste pendant la prolongation", false);
            b.Bool("tf_player_movement_restart_freeze", "Joueurs figés pendant le redémarrage d'une manche", true);
            b.Bool("tf_preround_push_from_damage_enable", "Certains dégâts font bouger les joueurs pendant le gel d'avant manche", false, "Sert aux sauts à la roquette pendant la préparation.");
            b.Bool("mp_scrambleteams_auto", "Mélanger les équipes toutes seules quand une équipe domine", true);
            b.Int("mp_scrambleteams_auto_windifference", "Manches d'avance qui déclenchent le mélange", 2, 1, 100);
            b.Int("tf_flag_caps_per_round", "Captures pour gagner une manche (drapeau et PASS Time)", 3, 0, 100, "0 = pas de limite.");
            b.Int("tf_ctf_bonus_time", "Durée des critiques d'équipe après une capture de drapeau (secondes)", 10, 0, 600);
            b.Bool("tf_flag_return_on_touch", "Ton drapeau doit être à la base pour capturer celui de l'ennemi", false, "Allumé : toucher son propre drapeau tombé le renvoie aussitôt à la base.");
            b.Num("tf_flag_return_time_credit_factor", "Secondes de retour créditées par seconde de drapeau porté", 1, 0, 100);
            b.Int("mp_time_between_capscoring", "Délai entre deux gains de points pour les points de contrôle tenus (secondes)", 30, 1, 3600);
            b.Int("tf_escort_recede_time", "Charge utile : temps avant que le chariot recule (secondes)", 30, 0, 3600);
            b.Int("tf_escort_recede_time_overtime", "Charge utile : temps avant recul pendant la prolongation (secondes)", 5, 0, 3600);
            b.Text("mapcyclefile", "Fichier de la rotation des cartes", "mapcycle.txt", "Fichier texte dans tf\\cfg, une carte par ligne. Une carte du Workshop s'écrit workshop/ suivi de son numéro.");
            b.Int("mp_mapcycle_empty_timeout_seconds", "Changer de carte si le serveur est vide depuis (secondes)", 0, 0, 100000, "0 = jamais.");

            // ------------------------------------------------------------ Équipes et réapparition
            b.Cat("Équipes et réapparition");
            b.Int("mp_teams_unbalance_limit", "Écart de joueurs toléré entre les équipes", 1, 0, 30, "0 = aucune vérification : pratique pour jouer à 1 contre 3 entre amis.");
            b.Bool("mp_forceautoteam", "Placer d'office les arrivants dans une équipe", false);
            b.Choice("mp_humans_must_join_team", "Équipe imposée aux joueurs humains", "any", "Utile pour jouer tous ensemble contre des bots.", "any|Libre", "red|Rouge", "blue|Bleue", "spectator|Spectateurs");
            b.Num("mp_respawnwavetime", "Temps entre deux vagues de réapparition (secondes)", 10, 0, 600, "Plus bas = on revient plus vite en jeu.");
            b.Int("tf_spawn_glows_duration", "Durée du contour lumineux des coéquipiers après réapparition (secondes)", 10, 0, 600);
            b.Bool("mp_allowspectators", "Mode spectateur autorisé", true);
            b.Bool("mp_spectators_restricted", "Interdire de passer spectateur si ça déséquilibre les équipes", false);
            b.Bool("mp_forcecamera", "Les morts ne peuvent regarder que leur équipe", true);
            b.Bool("mp_fadetoblack", "Écran noir à la mort", false);
            b.Choice("tf_spec_xray", "Contours des joueurs vus par les spectateurs", "1", null, "0|Aucun", "1|Leur équipe", "2|Les deux équipes");
            b.Bool("tf_gravetalk", "Les vivants entendent et lisent les morts", true);
            b.Int("mp_idlemaxtime", "Temps d'inactivité toléré (minutes)", 3, 0, 1000);
            b.Choice("mp_idledealmethod", "Sort d'un joueur inactif", "1", null, "1|Spectateur, puis expulsé s'il ne bouge toujours pas", "2|Expulsé directement");
            b.Bool("tf_avoidteammates_pushaway", "Les coéquipiers se repoussent quand ils se chevauchent", true);
            b.Bool("tf_allow_player_name_change", "Les joueurs peuvent changer de pseudo en jeu", true);
            b.Bool("tf_allow_player_use", "Touche Utiliser active pour les joueurs", false, "Sert à certaines cartes personnalisées.");
            b.Bool("mp_show_voice_icons", "Icône au-dessus de ceux qui parlent", true);
            b.Bool("sv_voiceenable", "Chat vocal", true);

            // ------------------------------------------------------------ Armes, dégâts et classes
            b.Cat("Armes, dégâts et classes");
            b.Choice("tf_weapon_criticals_melee", "Critiques aléatoires au corps à corps", "1", null, "0|Jamais", "1|Seulement si les critiques aléatoires sont allumés", "2|Toujours, même critiques aléatoires éteints");
            b.Bool("tf_fall_damage_disablespread", "Dégâts de chute fixes (pas de variation au hasard)", false);
            b.Int("tf_classlimit", "Joueurs maximum par classe et par équipe", 0, 0, 100, "0 = pas de limite.");
            b.Bool("mp_highlander", "Highlander : un seul joueur de chaque classe par équipe", false);
            b.Choice("tf_playergib", "Corps qui explosent en morceaux", "1", null, "0|Jamais", "1|Normal", "2|Toujours");
            b.Choice("tf_allow_taunt_switch", "Changer d'arme pendant une raillerie", "0", null, "0|Interdit", "1|Au début de la raillerie", "2|À tout moment");
            b.Bool("tf_allow_sliding_taunt", "On glisse un peu après une raillerie", false);
            b.Bool("tf_birthday", "Mode anniversaire (ballons, chapeaux de fête)", false);
            b.Int("tf_birthday_ball_chance", "Chance d'un ballon de plage d'anniversaire en début de manche (%)", 100, 0, 100);
            b.Bool("mp_holiday_nogifts", "Pas de cadeaux lâchés par les joueurs tués pendant les fêtes", false);
            b.Choice("tf_player_drop_bonus_ducks", "Canards bonus lâchés par les joueurs tués", "-1", null, "-1|Selon la fête en cours", "0|Jamais", "1|Toujours");
            b.Num("tf_damage_multiplier_red", "Dégâts reçus par l'équipe rouge (×)", 1, 0, 100, T);
            b.Num("tf_damage_multiplier_blue", "Dégâts reçus par l'équipe bleue (×)", 1, 0, 100, T);
            b.Bool("tf_weapon_criticals_distance_falloff", "Les coups critiques perdent des dégâts avec la distance", false, T);
            b.Bool("tf_weapon_minicrits_distance_falloff", "Les mini-critiques perdent des dégâts avec la distance", false, T);
            b.Int("tf_dropped_weapon_lifetime", "Durée d'une arme lâchée au sol (secondes)", 30, 0, 3600, T);
            b.Num("spec_freeze_time", "Durée de l'image figée sur ton tueur (secondes)", 4, 0, 60, T);
            b.Num("spec_freeze_traveltime", "Durée du zoom vers ton tueur (secondes)", 0.4, 0.01, 60, T);

            // ------------------------------------------------------------ Modes de jeu
            b.Cat("Modes de jeu");
            b.Bool("tf_medieval", "Mode médiéval (armes d'époque seulement)", false, "Pris en compte au changement de carte.");
            b.Bool("tf_medieval_autorp", "Mode médiéval : le chat est réécrit en vieux langage", true);
            b.Bool("tf_powerup_mode", "Mode Mannpower (bonus à ramasser et grappin)", false, "Incompatible avec Mann vs Machine. Pris en compte au changement de carte.");
            b.Bool("tf_grapplinghook_enable", "Grappin pour tout le monde", false);
            b.Int("tf_grapplinghook_max_distance", "Portée du grappin", 2000, 0, 100000, T);
            b.Int("tf_grapplinghook_move_speed", "Vitesse de traction du grappin", 750, 0, 10000, T);
            b.Bool("tf_arena_first_blood", "Arena : bonus de critiques pour le premier tué de la manche", true);
            b.Bool("tf_arena_use_queue", "Arena : file d'attente des spectateurs", true, "Les perdants laissent leur place à ceux qui attendent.");
            b.Int("tf_arena_max_streak", "Arena : victoires de suite avant de mélanger les équipes", 3, 1, 1000);
            b.Int("tf_arena_override_team_size", "Arena : taille maximum d'une équipe", 0, 0, 50, "0 = un tiers des places du serveur.");
            b.Int("tf_arena_preround_time", "Arena : temps de préparation (secondes)", 10, 5, 15);
            b.Int("tf_arena_round_time", "Arena : durée d'une manche (secondes)", 0, 0, 36000, "0 = pas de limite.");
            b.Int("tf_arena_override_cap_enable_time", "Arena : délai avant l'ouverture du point de contrôle (secondes)", -1, -1, 3600, "-1 = le délai prévu par la carte.");
            b.Int("tf_passtime_scores_per_round", "PASS Time : buts pour gagner une manche", 5, 0, 100);
            b.Num("tf_passtime_score_crit_sec", "PASS Time : durée des critiques de l'équipe qui marque (secondes)", 5, 0, 600);
            b.Int("tf_passtime_teammate_steal_time", "PASS Time : temps avant qu'un coéquipier puisse prendre le ballon (secondes)", 45, 0, 3600);
            b.Int("tf_passtime_ball_reset_time", "PASS Time : retour au centre d'un ballon abandonné (secondes)", 15, 0, 3600);
            b.Bool("tf_passtime_ball_takedamage", "PASS Time : on peut tirer sur le ballon pour le déplacer", true);
            b.Bool("tf_passtime_steal_on_melee", "PASS Time : vol du ballon au corps à corps", true);

            // ------------------------------------------------------------ Halloween et Mann vs Machine
            b.Cat("Halloween et Mann vs Machine");
            b.Bool("tf_spells_enabled", "Sorts d'Halloween à ramasser et à lancer", false);
            b.Bool("tf_halloween_allow_truce_during_boss_event", "Trêve entre les équipes pendant le combat contre Monoculus ou Merasmus", false, "Pour les cartes qui ne sont pas de Valve.");
            b.Bool("tf_halloween_unlimited_spells", "Sorts illimités", false, T);
            b.Int("tf_halloween_boss_spawn_interval", "Halloween : temps moyen entre deux apparitions du boss (secondes)", 480, 0, 36000, T);
            b.Int("tf_merasmus_spawn_interval", "Merasmus : temps moyen entre deux apparitions (secondes)", 180, 0, 36000, T);
            b.Int("tf_merasmus_health_base", "Merasmus : vie de base", 33750, 1, 10000000, T);
            b.Int("tf_merasmus_lifetime", "Merasmus : temps avant qu'il s'en aille (secondes)", 120, 0, 36000, T);
            b.Int("tf_eyeball_boss_health_base", "Monoculus : vie de base", 8000, 1, 10000000, T);
            b.Int("tf_eyeball_boss_lifetime", "Monoculus : temps avant qu'il s'en aille (secondes)", 120, 0, 36000, T);
            b.Int("tf_mvm_defenders_team_size", "Mann vs Machine : joueurs dans l'équipe des défenseurs", 6, 1, 32);
            b.Int("tf_mvm_max_connected_players", "Mann vs Machine : joueurs humains connectés au maximum", 10, 1, 100, "Défenseurs et spectateurs compris.");
            b.Int("tf_mvm_min_players_to_start", "Mann vs Machine : joueurs connectés pour lancer le compte à rebours", 3, 1, 32);
            b.Bool("tf_mvm_disconnect_on_victory", "Mann vs Machine : déconnecter les joueurs après la victoire", false);
            b.Num("tf_mvm_victory_disconnect_time", "Mann vs Machine : attente avant de déconnecter après la victoire (secondes)", 180, 0, 3600, "Ne compte que si la déconnexion après la victoire est allumée.");
            b.Num("tf_mvm_victory_reset_time", "Mann vs Machine : attente avant la mission suivante après la victoire (secondes)", 60, 0, 3600, "Ne compte que si la déconnexion après la victoire est éteinte.");
            b.Text("tf_mvm_missioncyclefile", "Mann vs Machine : fichier de la rotation des missions", "tf_mvm_missioncycle.res", null);
            b.Bool("tf_mvm_respec_enabled", "Mann vs Machine : on peut se faire rembourser ses améliorations", true, T);
            b.Int("tf_mvm_respec_limit", "Mann vs Machine : remboursements qu'un joueur peut gagner", 0, 0, 100, "0 = pas de limite. " + T);
            b.Int("tf_mvm_respec_credit_goal", "Mann vs Machine : argent à ramasser par l'équipe pour gagner un remboursement", 2000, 0, 1000000, "Ne compte que si la limite de remboursements est au-dessus de 0. " + T);
            b.Choice("tf_mvm_skill", "Mann vs Machine : niveau de l'armée de robots", "3", T, "1|1 (le plus facile)", "2|2", "3|3 (normal)", "4|4", "5|5 (le plus dur)");

            // ------------------------------------------------------------ Bots et tournoi
            b.Cat("Bots et tournoi");
            b.Choice("tf_bot_quota_mode", "Façon de compter les bots", "normal", null,
                "normal|Le nombre demandé, en plus des joueurs", "fill|Compléter : joueurs et bots font le nombre demandé", "match|Le nombre demandé de bots pour chaque joueur humain");
            b.Choice("tf_bot_difficulty", "Niveau des bots", "1", null, "0|Facile", "1|Normal", "2|Difficile", "3|Expert");
            b.Bool("tf_bot_join_after_player", "Les bots attendent qu'un joueur arrive pour entrer", true);
            b.Bool("tf_bot_auto_vacate", "Les bots laissent leur place quand le serveur est plein", true);
            b.Text("tf_bot_force_class", "Classe imposée à tous les bots", "", "Vide = classes variées. Sinon : scout, soldier, pyro, demoman, heavyweapons, engineer, medic, sniper ou spy.");
            b.Bool("tf_bot_keep_class_after_death", "Les bots gardent leur classe après une mort", false);
            b.Bool("tf_bot_melee_only", "Les bots ne se battent qu'au corps à corps", false);
            b.Bool("tf_bot_prefix_name_with_difficulty", "Afficher le niveau du bot dans son nom", false);
            b.Int("tf_bot_taunt_victim_chance", "Chance qu'un bot se moque de sa victime (%)", 20, 0, 100);
            b.Bool("mp_tournament", "Mode tournoi (les équipes se déclarent prêtes pour commencer)", false);
            b.Bool("mp_tournament_stopwatch", "Tournoi : mode chronomètre sur les cartes attaque et défense", true);
            b.Bool("mp_tournament_readymode", "Tournoi : chaque joueur se déclare prêt (au lieu de l'équipe)", false);
            b.Int("mp_tournament_readymode_min", "Tournoi : joueurs sur le serveur avant de pouvoir se dire prêt", 2, 0, 100);
            b.Int("mp_tournament_readymode_team_size", "Tournoi : joueurs prêts par équipe pour commencer", 0, 0, 50);
            b.Int("mp_tournament_readymode_countdown", "Tournoi : compte à rebours quand tout le monde est prêt (secondes)", 10, 0, 600);
            b.Int("mp_tournament_post_match_period", "Tournoi : attente après le match avant la remise à zéro (secondes)", 90, 5, 300);
            b.Bool("mp_tournament_allow_non_admin_restart", "Tournoi : les joueurs peuvent relancer le tournoi", true);
            b.Bool("mp_tournament_prevent_team_switch_on_readyup", "Tournoi : les équipes ne changent pas de côté entre les manches", true);
            b.Text("mp_tournament_whitelist", "Tournoi : fichier de la liste blanche d'objets", "item_whitelist.txt", "Fichier dans le dossier tf.");
            b.Bool("mp_clan_readyrestart", "La partie redémarre quand un joueur de chaque équipe écrit « ready »", false);
            b.Bool("tf_tournament_classchange_allowed", "Tournoi : changer de classe pendant la partie", true);
            b.Bool("tf_tournament_classchange_ready_allowed", "Tournoi : changer de classe après s'être dit prêt", true);
            b.Bool("tf_tournament_hide_domination_icons", "Tournoi : cacher les icônes de domination", false);
            b.Int("tf_tournament_classlimit_scout", "Tournoi : Scouts par équipe", -1, -1, 50, "-1 = pas de limite.");
            b.Int("tf_tournament_classlimit_soldier", "Tournoi : Soldiers par équipe", -1, -1, 50, "-1 = pas de limite.");
            b.Int("tf_tournament_classlimit_pyro", "Tournoi : Pyros par équipe", -1, -1, 50, "-1 = pas de limite.");
            b.Int("tf_tournament_classlimit_demoman", "Tournoi : Demomen par équipe", -1, -1, 50, "-1 = pas de limite.");
            b.Int("tf_tournament_classlimit_heavy", "Tournoi : Heavies par équipe", -1, -1, 50, "-1 = pas de limite.");
            b.Int("tf_tournament_classlimit_engineer", "Tournoi : Engineers par équipe", -1, -1, 50, "-1 = pas de limite.");
            b.Int("tf_tournament_classlimit_medic", "Tournoi : Medics par équipe", -1, -1, 50, "-1 = pas de limite.");
            b.Int("tf_tournament_classlimit_sniper", "Tournoi : Snipers par équipe", -1, -1, 50, "-1 = pas de limite.");
            b.Int("tf_tournament_classlimit_spy", "Tournoi : Spies par équipe", -1, -1, 50, "-1 = pas de limite.");

            // ------------------------------------------------------------ Votes
            b.Cat("Votes");
            b.Bool("sv_allow_votes", "Votes autorisés", true);
            b.Bool("sv_vote_issue_kick_allowed", "Vote pour expulser un joueur", false);
            b.Int("sv_vote_kick_ban_duration", "Durée du bannissement après une expulsion votée (minutes)", 20, 0, 100000, "0 = simple expulsion.");
            b.Int("sv_vote_issue_kick_namelock_duration", "La cible d'un vote ne peut plus changer de pseudo pendant (secondes)", 120, 0, 36000);
            b.Bool("sv_vote_issue_changelevel_allowed", "Vote pour changer de carte tout de suite", false);
            b.Bool("sv_vote_issue_nextlevel_allowed", "Vote pour choisir la carte suivante", true);
            b.Bool("sv_vote_issue_nextlevel_allowextend", "Le vote de carte suivante propose de prolonger la carte en cours", true);
            b.Bool("sv_vote_issue_nextlevel_choicesmode", "Le vote propose une liste des cartes les moins jouées", false);
            b.Bool("sv_vote_issue_nextlevel_prevent_change", "Pas de nouveau vote quand la carte suivante est déjà choisie", true);
            b.Bool("sv_vote_issue_extendlevel_allowed", "Vote pour prolonger la carte en cours", true);
            b.Num("sv_vote_issue_extendlevel_quorum", "Part des joueurs qui doit voter pour prolonger (0 à 1)", 0.6, 0, 1);
            b.Bool("sv_vote_issue_restart_game_allowed", "Vote pour recommencer la partie", false);
            b.Int("sv_vote_issue_restart_game_cooldown", "Attente entre deux votes pour recommencer (secondes)", 300, 0, 100000);
            b.Bool("sv_vote_issue_scramble_teams_allowed", "Vote pour mélanger les équipes", true);
            b.Int("sv_vote_issue_scramble_teams_cooldown", "Attente entre deux votes de mélange (secondes)", 1200, 0, 100000);
            b.Bool("sv_vote_issue_autobalance_allowed", "Vote pour allumer ou éteindre l'équilibrage automatique", false);
            b.Int("sv_vote_issue_autobalance_cooldown", "Attente entre deux votes d'équilibrage (secondes)", 300, 0, 100000);
            b.Bool("sv_vote_issue_classlimits_allowed", "Vote pour allumer ou éteindre la limite par classe", false);
            b.Int("sv_vote_issue_classlimits_max", "Limite par classe appliquée par ce vote (joueurs par équipe)", 4, 1, 50);
            b.Int("sv_vote_issue_classlimits_cooldown", "Attente entre deux votes de limite par classe (secondes)", 300, 0, 100000);
            b.Num("sv_vote_quorum_ratio", "Part de oui nécessaire pour qu'un vote passe (0,1 à 1)", 0.6, 0.1, 1);
            b.Int("sv_vote_timer_duration", "Durée d'un vote (secondes)", 15, 1, 600);
            b.Bool("sv_vote_timer_allow_early_finish", "Le vote s'arrête dès que tout le monde a voté", true);
            b.Int("sv_vote_creation_timer", "Attente entre deux votes lancés par le même joueur (secondes)", 150, 0, 100000);
            b.Int("sv_vote_failure_timer", "Un vote raté ne peut pas être relancé avant (secondes)", 300, 0, 100000);
            b.Int("sv_vote_late_join_time", "Délai de grâce en début de partie pour les arrivants (secondes)", 90, 0, 100000, "Passé ce délai, un joueur qui arrive doit attendre avant de lancer un vote.");
            b.Int("sv_vote_late_join_cooldown", "Attente imposée à un arrivant tardif avant de lancer un vote (secondes)", 300, 0, 100000);
            b.Bool("sv_vote_holder_may_vote_no", "Celui qui lance un vote n'est pas obligé de voter oui", false);
            b.Bool("sv_vote_allow_spectators", "Les spectateurs peuvent voter", false);
            b.Bool("sv_vote_bots_allowed", "Les bots peuvent voter", false);
            b.Bool("sv_vote_ui_hide_disabled_issues", "Cacher les votes interdits dans le menu de vote", true);
            b.Bool("sv_vote_issue_kick_allowed_mvm", "Mann vs Machine : vote pour expulser un joueur", true);
            b.Int("sv_vote_issue_kick_min_connect_time_mvm", "Mann vs Machine : temps de connexion avant de pouvoir être expulsé (secondes)", 300, 0, 100000);
            b.Bool("sv_vote_issue_kick_spectators_mvm", "Mann vs Machine : on peut expulser les spectateurs", true);
            b.Bool("sv_vote_issue_changelevel_allowed_mvm", "Mann vs Machine : vote pour changer de carte", false);
            b.Bool("sv_vote_issue_restart_game_allowed_mvm", "Mann vs Machine : vote pour recommencer la mission", true);
            b.Bool("sv_vote_issue_mvm_challenge_allowed", "Mann vs Machine : vote pour choisir la mission", true);
            b.Bool("sv_vote_issue_classlimits_allowed_mvm", "Mann vs Machine : vote pour la limite par classe", false);
            b.Int("sv_vote_issue_classlimits_max_mvm", "Mann vs Machine : limite par classe appliquée par ce vote", 2, 1, 50);
            b.Int("sv_vote_failure_timer_mvm", "Mann vs Machine : un vote raté ne peut pas être relancé avant (secondes)", 120, 0, 100000);

            // ------------------------------------------------------------ Mouvements et physique
            b.Cat("Mouvements et physique");
            b.Int("sv_gravity", "Gravité", 800, -10000, 10000, "800 = normal. Plus bas = on saute plus haut.");
            b.Num("sv_friction", "Adhérence au sol", 4, 0, 100);
            b.Num("sv_accelerate", "Accélération au sol", 10, 0, 1000);
            b.Num("sv_airaccelerate", "Contrôle en l'air", 10, 0, 10000, "Plus haut = on dirige mieux ses sauts.");
            b.Num("sv_stopspeed", "Vitesse d'arrêt", 100, 0, 1000);
            b.Int("sv_maxspeed", "Vitesse maximum des joueurs", 320, 0, 10000);
            b.Int("sv_maxvelocity", "Vitesse maximum des objets et projectiles", 3500, 0, 100000);
            b.Num("sv_wateraccelerate", "Accélération dans l'eau", 10, 0, 1000);
            b.Num("sv_waterfriction", "Résistance de l'eau", 1, 0, 100);
            b.Bool("tf_clamp_airducks", "Limiter le nombre de fois qu'on peut s'accroupir en l'air", true);
            b.Bool("tf_resolve_stuck_players", "Décoincer les joueurs bloqués les uns dans les autres", true);
            b.Bool("sv_specnoclip", "Les spectateurs traversent les murs", true);
            b.Num("sv_specspeed", "Vitesse de déplacement des spectateurs", 3, 0, 100);
            b.Num("phys_timescale", "Vitesse de la physique des objets (×)", 1, 0, 10);
            b.Bool("sv_turbophysics", "Physique allégée (plus rapide, moins précise)", false);
            b.Num("host_timescale", "Vitesse du jeu (×)", 1, 0.1, 10, "1 = normal, 0,5 = ralenti. " + T);

            // ------------------------------------------------------------ Serveur, réseau et journal
            b.Cat("Serveur, réseau et journal");
            b.Choice("sv_region", "Région affichée dans la liste des serveurs", "-1", null,
                "-1|Non précisée", "0|Est des États-Unis", "1|Ouest des États-Unis", "2|Amérique du Sud", "3|Europe", "4|Asie", "5|Australie", "6|Moyen-Orient", "7|Afrique", "255|Monde entier");
            b.Text("sv_tags", "Étiquettes de la liste des serveurs", "", "Séparées par des virgules.");
            b.Text("sv_contact", "Adresse de contact du responsable du serveur", "", null);
            b.Text("sv_steamgroup", "Groupe Steam du serveur (numéro)", "", null);
            b.Bool("sv_lan", "Serveur réservé au réseau local", false, "Allumé : les amis par Internet ne peuvent plus entrer.");
            b.Int("sv_visiblemaxplayers", "Places affichées dans la liste des serveurs", -1, -1, 101, "-1 = le vrai nombre.");
            b.Bool("sv_pausable", "Les joueurs peuvent mettre la partie en pause", false);
            b.Bool("tf_allow_server_hibernation", "Le serveur se met en veille quand il est vide", true);
            b.Text("motdfile", "Fichier du message d'accueil", "motd.txt", "Fichier dans le dossier tf.");
            b.Text("motdfile_text", "Fichier du message d'accueil en texte simple", "motd_text.txt", "Pour les joueurs qui ont coupé les pages web en jeu.");
            b.Bool("sv_allowdownload", "Les joueurs téléchargent les fichiers manquants depuis le serveur", true, "Cartes et fichiers personnalisés.");
            b.Bool("sv_allowupload", "Les joueurs envoient leurs sprays", true);
            b.Text("sv_downloadurl", "Serveur de téléchargement rapide (FastDL)", "", "Adresse d'où les joueurs téléchargent les fichiers manquants.");
            b.Int("net_maxfilesize", "Taille max d'un fichier envoyé (Mo)", 16, 0, 64);
            b.Int("decalfrequency", "Attente entre deux sprays d'un même joueur (secondes)", 10, 0, 3600);
            b.Bool("sv_pure_kick_clients", "Expulser un joueur dont les fichiers ne sont pas conformes", true, "Éteint : simple avertissement.");
            b.Choice("sv_allow_point_servercommand", "Les cartes peuvent lancer des commandes sur le serveur", "official", "Dangereux avec une carte dont tu n'es pas sûr.", "disallow|Jamais", "official|Cartes de Valve seulement", "always|Toutes les cartes");
            b.Bool("sv_allow_wait_command", "Les joueurs peuvent utiliser la commande wait dans leurs scripts", true);
            b.Bool("sv_allow_voice_from_file", "Les joueurs peuvent diffuser un fichier son dans le micro", true);
            b.Choice("sv_restrict_aspect_ratio_fov", "Limiter le champ de vision des écrans très larges", "1", null, "0|Non", "1|En mode fenêtré seulement", "2|En fenêtré et en plein écran");
            b.Choice("sv_voicecodec", "Qualité du chat vocal", "steam", null, "steam|Voix de Steam", "vaudio_celt_high|CELT haute qualité", "vaudio_celt|CELT", "vaudio_speex|Speex (ancien, la moins bonne)");
            b.Bool("sv_no_name_changes", "Interdire tout changement de pseudo", false);
            b.Num("sv_namechange_cooldown_seconds", "Attente entre deux changements de pseudo (secondes)", 30, 0, 36000);
            b.Int("sv_timeout", "Déconnexion d'un joueur qui ne répond plus (secondes)", 65, 5, 3600);
            b.Int("sv_minrate", "Débit minimum par joueur (octets/s)", 3500, 0, 1048576, "0 = sans limite.");
            b.Int("sv_maxrate", "Débit maximum par joueur (octets/s)", 0, 0, 1048576, "0 = sans limite.");
            b.Int("sv_minupdaterate", "Mises à jour par seconde au minimum", 10, 1, 1000);
            b.Int("sv_maxupdaterate", "Mises à jour par seconde au maximum", 66, 1, 1000);
            b.Int("sv_mincmdrate", "Commandes par seconde au minimum", 10, 0, 1000, "0 = sans limite.");
            b.Int("sv_maxcmdrate", "Commandes par seconde au maximum", 66, 1, 1000, "Ne compte que si le minimum est au-dessus de 0.");
            b.Int("sv_maxusrcmdprocessticks", "Commandes d'un joueur rejouées d'un coup après une perte de paquets", 24, 0, 1000, "0 = sans limite. Plus bas = moins d'abus de lag volontaire.");
            b.Int("fps_max", "Images par seconde du serveur au maximum", 300, 0, 2000, "0 = sans limite.");
            b.Bool("sv_filterban", "Bannissements par adresse IP actifs", true);
            b.Int("sv_rcon_banpenalty", "Bannissement après trop d'échecs à la console distante (minutes)", 0, 0, 100000, "0 = pour toujours.");
            b.Int("sv_rcon_maxfailures", "Échecs de mot de passe RCON avant bannissement", 10, 1, 20);
            b.Int("sv_rcon_minfailures", "Échecs RCON dans le délai ci-dessous avant bannissement", 5, 1, 20);
            b.Int("sv_rcon_minfailuretime", "Délai de comptage des échecs RCON (secondes)", 30, 1, 3600);
            b.Text("sv_rcon_whitelist_address", "Adresse jamais bannie par les échecs RCON", "", "Ex. 127.0.0.1 pour ce PC.");
            b.Bool("sv_rcon_log", "Noter les commandes de la console distante dans le journal", true);
            b.Choice("log", "Tenir un journal du serveur", "off", "Fichiers écrits dans tf\\logs.", "on|Oui", "off|Non");
            b.Bool("sv_logfile", "Écrire le journal dans un fichier", true);
            b.Bool("sv_logecho", "Afficher aussi le journal dans la console", true);
            b.Bool("sv_logbans", "Noter les bannissements dans le journal", false);
            b.Bool("sv_log_onefile", "Un seul fichier de journal (au lieu d'un par carte)", false);
            b.Text("sv_logsdir", "Dossier des journaux", "logs", "Dans le dossier tf.");
            b.Bool("tv_enable", "SourceTV (caméra de retransmission)", false, "Prend une place de joueur. Pris en compte au changement de carte.");
            b.Text("tv_name", "SourceTV : nom affiché", "SourceTV", null);
            b.Int("tv_delay", "SourceTV : retard de la retransmission (secondes)", 30, 0, 120);
            b.Int("tv_maxclients", "SourceTV : spectateurs au maximum", 128, 0, 255);
            b.Bool("tv_autorecord", "SourceTV : enregistrer toutes les parties en démo", false);
        }
    }
}
