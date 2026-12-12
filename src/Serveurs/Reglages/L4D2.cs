namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // Left 4 Dead 2 : convars écrites dans left4dead2\cfg\server.cfg.
        // Noms, valeurs par défaut et drapeaux vérifiés sur le wiki développeur de Valve
        // (« List of Left 4 Dead 2 console commands and variables », révision 496003, lue par archive.org).
        // Presque tout le réglage du jeu (z_*, director_*, sb_*, survivor_*, versus_*…) porte le drapeau « cheat » :
        // la valeur n'est prise que si sv_cheats vaut 1 (l'aide de chaque ligne le rappelle).
        // Laissé de côté : les convars cachées (drapeau « launcher » du wiki : sv_maxupdaterate, sv_allowdownload,
        // sv_allowupload, sv_vote_issue_*, survival_*, scavenge_round_*, z_versus_*_limit, allow_all_bot_survivor_team,
        // mp_friendlyfire, sv_gravity…) qu'un server.cfg ne peut pas changer sans SourceMod (sm_cvar),
        // les commandes (sv_pure, banid, writeid…), les réglages de débogage et le détail fin de la musique et de l'IA.
        static void Game_l4d2(SetBuilder b)
        {
            const string T = "Exige les triches (sv_cheats 1).";

            b.DeclareFile("cfg", "cfg", "left4dead2\\cfg\\server.cfg");

            // ------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.Old("mode");
            b.Old("steamgroup");
            b.In("cfg");
            b.Choice("z_difficulty", "Difficulté", "Normal", null, "Easy|Facile", "Normal|Normale", "Hard|Avancée", "Impossible|Expert");
            b.Bool("sv_cheats", "Triches autorisées (sv_cheats)", false, "À allumer pour que les réglages marqués « Exige les triches » soient pris en compte. Les joueurs peuvent alors aussi utiliser les commandes de triche.");
            b.Bool("sv_alltalk", "Tout le monde s'entend au micro (survivants et infectés)", false);
            b.Bool("sv_voiceenable", "Chat vocal", true);
            b.Text("sv_search_key", "Clé de recherche du serveur", "", "Tes amis mettent la même clé (sv_search_key) dans leur jeu : leur salon tombe alors sur ton serveur.");
            b.Text("sv_gametypes", "Modes de jeu acceptés", "coop,realism,survival,versus,scavenge,dash,holdout,shootzones", "Séparés par des virgules. Un salon qui demande un autre mode ne viendra pas sur ce serveur.");
            b.Bool("sv_pausable", "Les joueurs peuvent mettre la partie en pause", false);
            b.Bool("sv_lan", "Serveur réservé au réseau local", false, "Allumé : les amis par Internet ne peuvent plus entrer.");
            b.Bool("sb_all_bot_game", "La partie continue même sans joueur humain", false, "Évite que le serveur s'arrête quand tout le monde est mort ou parti. " + T);
            b.Bool("director_no_survivor_bots", "Pas de bots pour compléter l'équipe des survivants", false, T);

            // ------------------------------------------------------------ Infectés communs et hordes
            b.Cat("Infectés communs et hordes");
            b.Int("z_common_limit", "Infectés communs en même temps au maximum", 30, 0, 200, "Au-delà de 60 environ, le serveur peut ramer. " + T);
            b.Int("z_background_limit", "Infectés communs sur une carte de fond", 20, 0, 200, T);
            b.Int("z_health", "Vie d'un infecté commun", 50, 1, 100000, T);
            b.Int("z_speed", "Vitesse de course des infectés communs", 250, 0, 2000, T);
            b.Num("z_wandering_density", "Densité des infectés qui traînent sur la carte", 0.03, 0, 1, T);
            b.Bool("director_no_mobs", "Pas de hordes", false, T);
            b.Bool("director_panic_forever", "Les alertes de horde ne finissent jamais", false, T);
            b.Int("z_mob_spawn_min_size", "Taille d'une horde, minimum", 10, 0, 200, T);
            b.Int("z_mob_spawn_max_size", "Taille d'une horde, maximum", 30, 0, 200, T);
            b.Int("z_mob_spawn_finale_size", "Taille d'une horde pendant le final", 20, 0, 200, T);
            b.Int("z_mob_spawn_min_interval_easy", "Temps entre deux hordes en facile, minimum (secondes)", 120, 0, 36000, T);
            b.Int("z_mob_spawn_max_interval_easy", "Temps entre deux hordes en facile, maximum (secondes)", 240, 0, 36000, T);
            b.Int("z_mob_spawn_min_interval_normal", "Temps entre deux hordes en normal, minimum (secondes)", 90, 0, 36000, T);
            b.Int("z_mob_spawn_max_interval_normal", "Temps entre deux hordes en normal, maximum (secondes)", 180, 0, 36000, T);
            b.Int("z_mob_spawn_min_interval_hard", "Temps entre deux hordes en avancé, minimum (secondes)", 90, 0, 36000, T);
            b.Int("z_mob_spawn_max_interval_hard", "Temps entre deux hordes en avancé, maximum (secondes)", 180, 0, 36000, T);
            b.Int("z_mob_spawn_min_interval_expert", "Temps entre deux hordes en expert, minimum (secondes)", 90, 0, 36000, T);
            b.Int("z_mob_spawn_max_interval_expert", "Temps entre deux hordes en expert, maximum (secondes)", 180, 0, 36000, T);
            b.Int("z_spawn_mobs_behind_chance", "Chance qu'une horde arrive par derrière (%)", 75, 0, 100, T);
            b.Int("z_mega_mob_size", "Taille d'une méga horde", 50, 0, 500, T);
            b.Int("z_mega_mob_spawn_min_interval", "Temps entre deux méga hordes, minimum (secondes)", 420, 0, 36000, T);
            b.Int("z_mega_mob_spawn_max_interval", "Temps entre deux méga hordes, maximum (secondes)", 900, 0, 36000, T);
            b.Num("z_non_head_damage_factor_easy", "Dégâts hors tête sur les infectés en facile (×)", 2, 0, 100, T);
            b.Num("z_non_head_damage_factor_normal", "Dégâts hors tête sur les infectés en normal (×)", 1, 0, 100, T);
            b.Num("z_non_head_damage_factor_hard", "Dégâts hors tête sur les infectés en avancé (×)", 0.75, 0, 100, T);
            b.Num("z_non_head_damage_factor_expert", "Dégâts hors tête sur les infectés en expert (×)", 0.5, 0, 100, T);
            b.Int("z_attack_incapacitated_damage", "Dégâts d'un infecté sur un survivant à terre", 10, 0, 1000, T);
            b.Num("z_hit_incap_factor_easy", "Dégâts sur un survivant à terre en facile (×)", 0.1, 0, 100, T);
            b.Num("z_hit_incap_factor_normal", "Dégâts sur un survivant à terre en normal (×)", 1, 0, 100, T);
            b.Num("z_hit_incap_factor_hard", "Dégâts sur un survivant à terre en avancé (×)", 1, 0, 100, T);
            b.Num("z_hit_incap_factor_expert", "Dégâts sur un survivant à terre en expert (×)", 1, 0, 100, T);
            b.Num("z_hit_from_behind_factor", "Dégâts d'un infecté qui frappe dans le dos (×)", 0.5, 0, 100, T);
            b.Num("z_shotgun_bonus_damage_multiplier", "Bonus du fusil à pompe à bout portant (×)", 5, 0, 100, T);
            b.Int("z_burning_lifetime", "Temps qu'un infecté en feu met à mourir (secondes)", 30, 0, 600, T);
            b.Int("z_vision_range", "Distance à laquelle un infecté te voit", 500, 0, 100000, T);
            b.Int("z_hear_gunfire_range", "Distance à laquelle un infecté entend les tirs", 200, 0, 100000, T);
            b.Int("z_brawl_chance", "Chance que deux infectés se battent entre eux", 2, 0, 100, T);
            b.Bool("z_mute_infected", "Infectés communs silencieux", false, T);
            b.Bool("z_no_cull", "Ne jamais retirer les infectés laissés derrière", false, T);
            b.Int("z_fallen_max_count", "Survivants infectés (qui lâchent des objets) au maximum", 1, 0, 100, T);
            b.Num("sv_infected_ceda_vomitjar_probability", "Chance qu'un infecté en combinaison lâche un bocal de bile (0 à 1)", 0.1, 0, 1, T);
            b.Num("sv_infected_riot_control_tonfa_probability", "Chance qu'un infecté anti-émeute lâche une matraque (0 à 1)", 0.15, 0, 1, T);
            b.Num("sv_infected_police_tonfa_probability", "Chance qu'un infecté policier lâche une matraque (0 à 1)", 0.03, 0, 1, T);

            // ------------------------------------------------------------ Infectés spéciaux
            b.Cat("Infectés spéciaux");
            b.Bool("director_no_specials", "Pas d'infectés spéciaux", false, T);
            b.Int("z_smoker_limit", "Smokers en même temps", 1, 0, 32, T);
            b.Int("z_boomer_limit", "Boomers en même temps", 1, 0, 32, T);
            b.Int("z_hunter_limit", "Hunters en même temps", 1, 0, 32, T);
            b.Int("z_spitter_limit", "Spitters en même temps", 1, 0, 32, T);
            b.Int("z_jockey_limit", "Jockeys en même temps", 1, 0, 32, T);
            b.Int("z_charger_limit", "Chargers en même temps", 1, 0, 32, T);
            b.Int("z_special_spawn_interval", "Temps entre deux infectés spéciaux (secondes)", 45, 0, 3600, T);
            b.Int("director_special_respawn_interval", "Délai de retour d'un spécial tué (secondes)", 45, 0, 3600, T);
            b.Int("director_special_initial_spawn_delay_min", "Premier spécial de la carte, délai minimum (secondes)", 30, 0, 3600, T);
            b.Int("director_special_initial_spawn_delay_max", "Premier spécial de la carte, délai maximum (secondes)", 60, 0, 3600, T);
            b.Int("z_spawn_safety_range", "Distance minimum d'apparition près des survivants", 550, 0, 100000, T);
            b.Int("z_spawn_range", "Distance maximum d'apparition autour des survivants", 1500, 0, 100000, T);
            b.Bool("z_allow_ai_to_use_abilities", "Les spéciaux gérés par l'ordinateur utilisent leurs attaques", true, "Éteint : les Hunters ne bondissent plus, les Tanks ne lancent plus de rochers. " + T);
            b.Num("z_special_burn_dmg_scale", "Dégâts du feu sur les spéciaux (×)", 3, 0, 100, T);
            b.Int("z_gas_health", "Vie du Smoker", 250, 1, 100000, T);
            b.Int("z_exploding_health", "Vie du Boomer", 50, 1, 100000, T);
            b.Int("z_hunter_health", "Vie du Hunter", 250, 1, 100000, T);
            b.Int("z_spitter_health", "Vie de la Spitter", 100, 1, 100000, T);
            b.Int("z_jockey_health", "Vie du Jockey", 325, 1, 100000, T);
            b.Int("z_charger_health", "Vie du Charger", 600, 1, 100000, T);
            b.Int("z_gas_speed", "Vitesse du Smoker", 210, 0, 2000, T);
            b.Int("z_exploding_speed", "Vitesse du Boomer", 175, 0, 2000, T);
            b.Int("z_hunter_speed", "Vitesse du Hunter", 300, 0, 2000, T);
            b.Int("z_spitter_speed", "Vitesse de la Spitter", 210, 0, 2000, T);
            b.Int("z_jockey_speed", "Vitesse du Jockey", 250, 0, 2000, T);
            b.Int("z_charge_max_speed", "Vitesse du Charger en pleine charge", 500, 0, 5000, T);
            b.Int("tongue_range", "Portée de la langue du Smoker", 750, 0, 100000, T);
            b.Int("tongue_hit_delay", "Recharge de la langue après une prise (secondes)", 20, 0, 600, T);
            b.Int("tongue_miss_delay", "Recharge de la langue après un raté (secondes)", 15, 0, 600, T);
            b.Int("tongue_choke_damage_amount", "Dégâts de l'étranglement du Smoker", 10, 0, 1000, T);
            b.Int("tongue_drag_damage_amount", "Dégâts pendant que le Smoker traîne sa victime", 3, 0, 1000, T);
            b.Int("tongue_health", "Solidité de la langue du Smoker", 100, 1, 100000, T);
            b.Int("tongue_break_from_damage_amount", "Dégâts au Smoker qui lui font lâcher prise", 50, 0, 100000, T);
            b.Bool("tongue_allow_voluntary_release", "Le Smoker peut lâcher sa victime quand il veut", false, T);
            b.Int("z_vomit_interval", "Recharge du vomi du Boomer (secondes)", 30, 0, 600, T);
            b.Int("z_vomit_range", "Portée du vomi du Boomer", 300, 0, 100000, T);
            b.Int("boomer_leaker_chance", "Chance d'un Boomer « fuyard » qui explose en flammes (%)", 0, 0, 100, T);
            b.Int("z_pounce_damage", "Dégâts du Hunter sur sa victime (par coup)", 5, 0, 1000, T);
            b.Int("z_pounce_damage_interrupt", "Dégâts qui arrêtent le bond d'un Hunter", 50, 0, 100000, T);
            b.Int("z_spit_interval", "Recharge du crachat de la Spitter (secondes)", 20, 0, 600, T);
            b.Int("z_spit_range", "Portée du crachat de la Spitter", 900, 0, 100000, T);
            b.Int("z_jockey_ride_damage", "Dégâts du Jockey sur sa victime (par coup)", 4, 0, 1000, T);
            b.Num("z_jockey_leap_again_timer", "Recharge du saut du Jockey après une chevauchée (secondes)", 5, 0, 600, T);
            b.Int("z_charge_interval", "Recharge de la charge du Charger (secondes)", 12, 0, 600, T);
            b.Num("z_charge_duration", "Durée d'une charge (secondes)", 2.5, 0, 60, T);
            b.Int("z_charge_max_damage", "Dégâts de l'impact d'une charge", 10, 0, 1000, T);
            b.Int("z_charger_pound_dmg", "Dégâts du Charger quand il martèle sa victime", 15, 0, 1000, T);
            b.Bool("z_charger_allow_shove", "On peut repousser le Charger d'un coup de crosse", false, T);

            // ------------------------------------------------------------ Tank et Witch
            b.Cat("Tank et Witch");
            b.Bool("director_no_bosses", "Pas de Tank ni de Witch", false, T);
            b.Bool("director_force_tank", "Un Tank sur chaque carte", false, T);
            b.Bool("director_force_witch", "Une Witch sur chaque carte", false, T);
            b.Int("z_tank_health", "Vie du Tank (valeur de base)", 4000, 1, 1000000, "Le jeu l'ajuste : ×0,75 en facile, ×2 en avancé et expert, ×1,5 en versus. " + T);
            b.Int("z_tank_speed", "Vitesse du Tank", 210, 0, 2000, T);
            b.Int("z_tank_speed_vs", "Vitesse du Tank en versus", 210, 0, 2000, T);
            b.Int("z_tank_walk_speed", "Vitesse de marche du Tank", 100, 0, 2000, T);
            b.Int("vs_tank_damage", "Dégâts du coup de poing du Tank en versus", 24, 0, 1000, T);
            b.Num("z_tank_attack_interval", "Temps entre deux coups de poing du Tank (secondes)", 1.5, 0, 60, T);
            b.Int("z_tank_throw_interval", "Recharge du lancer de rocher du Tank (secondes)", 5, 0, 600, T);
            b.Int("tank_throw_min_interval", "Temps minimum entre deux rochers du Tank (secondes)", 8, 0, 600, T);
            b.Int("z_tank_throw_force", "Force du lancer de rocher", 800, 0, 10000, T);
            b.Int("z_tank_throw_health", "Solidité du rocher en vol", 50, 0, 100000, "0 = on ne peut pas le casser. " + T);
            b.Int("tank_burn_duration", "Temps qu'un Tank en feu met à mourir (secondes)", 75, 0, 3600, "Facile, normal, versus et survie. " + T);
            b.Int("tank_burn_duration_hard", "Temps qu'un Tank en feu met à mourir en avancé (secondes)", 80, 0, 3600, T);
            b.Int("tank_burn_duration_expert", "Temps qu'un Tank en feu met à mourir en expert (secondes)", 85, 0, 3600, T);
            b.Int("z_tank_grenade_damage", "Dégâts d'une grenade sur le Tank", 750, 0, 100000, T);
            b.Bool("z_tanks_block_molotovs", "Le Tank arrête les cocktails Molotov qui le touchent", true, T);
            b.Bool("z_frustration", "Le Tank joueur perd le contrôle s'il n'attaque pas", true, T);
            b.Int("z_frustration_lifetime", "Temps sans attaquer avant de perdre le Tank (secondes)", 20, 0, 600, T);
            b.Int("z_frustration_spawn_delay", "Délai de grâce après l'apparition du Tank (secondes)", 10, 0, 600, T);
            b.Int("director_tank_min_interval", "Temps entre deux Tanks, minimum (secondes)", 350, 0, 36000, T);
            b.Int("director_tank_max_interval", "Temps entre deux Tanks, maximum (secondes)", 500, 0, 36000, T);
            b.Int("director_tank_checkpoint_interval", "Pas de Tank juste après la sortie du refuge (secondes)", 15, 0, 3600, T);
            b.Int("tank_stuck_time_suicide", "Un Tank coincé meurt après (secondes)", 10, 0, 3600, T);
            b.Int("z_witch_health", "Vie de la Witch", 1000, 1, 1000000, T);
            b.Int("z_witch_damage", "Dégâts d'un coup de la Witch", 100, 0, 100000, T);
            b.Int("z_witch_speed", "Vitesse de la Witch", 300, 0, 2000, T);
            b.Num("z_witch_anger_rate", "Vitesse à laquelle la Witch s'énerve", 0.2, 0, 10, T);
            b.Num("z_witch_relax_rate", "Vitesse à laquelle la Witch se calme", 0.05, 0, 10, T);
            b.Int("z_witch_personal_space", "Distance où la Witch s'énerve toujours", 100, 0, 100000, T);
            b.Int("z_witch_threat_normal_range", "Distance où la Witch te remarque", 300, 0, 100000, T);
            b.Int("z_witch_flashlight_range", "Distance où ta lampe énerve la Witch", 400, 0, 100000, T);
            b.Int("z_witch_burn_time", "Temps qu'une Witch en feu met à mourir (secondes)", 15, 0, 3600, T);
            b.Bool("z_witch_allow_change_victim", "La Witch peut changer de cible", true, T);

            // ------------------------------------------------------------ Directeur et objets
            b.Cat("Directeur et objets");
            b.Bool("director_no_death_check", "La partie ne s'arrête pas quand tous les survivants sont morts", false, T);
            b.Int("director_build_up_min_interval", "Montée de la tension, durée minimum (secondes)", 15, 0, 3600, T);
            b.Num("director_intensity_threshold", "Tension à atteindre pour déclencher un pic (0 à 1)", 0.9, 0, 1, T);
            b.Int("director_sustain_peak_min_time", "Durée d'un pic de tension, minimum (secondes)", 3, 0, 3600, T);
            b.Int("director_sustain_peak_max_time", "Durée d'un pic de tension, maximum (secondes)", 5, 0, 3600, T);
            b.Int("director_relax_min_interval", "Accalmie après un pic, minimum (secondes)", 30, 0, 3600, T);
            b.Int("director_relax_max_interval", "Accalmie après un pic, maximum (secondes)", 45, 0, 3600, T);
            b.Int("director_finale_panic_waves", "Vagues de horde par étape du final", 2, 0, 100, T);
            b.Int("director_panic_wave_pause_min", "Pause entre deux vagues, minimum (secondes)", 5, 0, 3600, T);
            b.Int("director_panic_wave_pause_max", "Pause entre deux vagues, maximum (secondes)", 7, 0, 3600, T);
            b.Int("director_transition_timeout", "Attente des joueurs au changement de carte (secondes)", 120, 0, 3600, T);
            b.Int("director_unfreeze_time", "Attente avant de libérer une équipe après la première connexion (secondes)", 55, 0, 3600, T);
            b.Bool("director_convert_pills", "Les pilules deviennent des trousses ou des défibrillateurs si l'équipe va mal", true, "Hors difficulté expert. " + T);
            b.Num("director_per_map_weapon_upgrade_chance", "Chance d'améliorations d'arme sur la carte (0 à 1)", 0.25, 0, 1, T);
            b.Num("z_holiday_gift_drop_chance", "Chance qu'un spécial lâche un cadeau pendant les fêtes (0 à 1)", 0.3, 0, 1, T);
            b.Int("scavenge_item_respawn_delay", "Retour d'un bidon détruit en mode Collecte (secondes)", 20, 0, 3600, T);
            b.Bool("director_scavenge_item_override", "Utiliser les densités d'objets ci-dessous à la place de celles de la carte", false, T);
            b.Num("director_pain_pill_density", "Densité des pilules", 6.48, 0, 100, "Objets pour 100 yards carrés. " + T);
            b.Num("director_adrenaline_density", "Densité des piqûres d'adrénaline", 6.48, 0, 100, T);
            b.Num("director_defibrillator_density", "Densité des défibrillateurs", 6.48, 0, 100, T);
            b.Num("director_molotov_density", "Densité des cocktails Molotov", 6.48, 0, 100, T);
            b.Num("director_pipe_bomb_density", "Densité des bombes artisanales", 6.48, 0, 100, T);
            b.Num("director_vomitjar_density", "Densité des bocaux de bile", 6.48, 0, 100, T);
            b.Num("director_melee_weapon_density", "Densité des armes de mêlée", 6.48, 0, 100, T);
            b.Num("director_pistol_density", "Densité des pistolets", 4, 0, 100, T);
            b.Num("director_magnum_spawn_density", "Densité des Magnums", -1, -1, 100, "-1 = tous ceux prévus par la carte. " + T);
            b.Num("director_configurable_weapon_spawn_density", "Densité des armes principales", -1, -1, 100, "-1 = toutes celles prévues par la carte. " + T);
            b.Num("director_super_weapon_density", "Densité des armes spéciales (lance-grenades, tronçonneuse…)", 6.48, 0, 100, T);
            b.Num("director_ammo_density", "Densité des tas de munitions", 6.48, 0, 100, T);
            b.Num("director_upgradepack_density", "Densité des boîtes de munitions spéciales", 6.48, 0, 100, T);
            b.Num("director_gas_can_density", "Densité des bidons d'essence", 6.48, 0, 100, T);
            b.Num("director_propane_tank_density", "Densité des bouteilles de propane", 6.48, 0, 100, T);
            b.Num("director_oxygen_tank_density", "Densité des bouteilles d'oxygène", 6.48, 0, 100, T);

            // ------------------------------------------------------------ Survivants et soins
            b.Cat("Survivants et soins");
            b.Num("survivor_friendly_fire_factor_easy", "Tir ami en facile (×)", 0, 0, 10, "0 = aucun dégât entre survivants, 1 = autant que sur un ennemi. " + T);
            b.Num("survivor_friendly_fire_factor_normal", "Tir ami en normal (×)", 0.1, 0, 10, T);
            b.Num("survivor_friendly_fire_factor_hard", "Tir ami en avancé (×)", 0.3, 0, 10, T);
            b.Num("survivor_friendly_fire_factor_expert", "Tir ami en expert (×)", 0.5, 0, 10, T);
            b.Bool("z_friendly_fire_forgiveness", "Ignorer le tir ami qui a l'air accidentel", true, T);
            b.Num("grenadelauncher_ff_scale", "Tir ami du lance-grenades (×)", 0.12, 0, 10, T);
            b.Num("survivor_burn_factor_easy", "Dégâts du feu sur les survivants en facile (×)", 0.2, 0, 10, T);
            b.Num("survivor_burn_factor_normal", "Dégâts du feu sur les survivants en normal (×)", 0.2, 0, 10, T);
            b.Num("survivor_burn_factor_hard", "Dégâts du feu sur les survivants en avancé (×)", 0.4, 0, 10, T);
            b.Num("survivor_burn_factor_expert", "Dégâts du feu sur les survivants en expert (×)", 1, 0, 10, T);
            b.Int("survivor_max_incapacitated_count", "Chutes à terre permises avant de mourir pour de bon", 2, 0, 100, "Le compteur repart à zéro avec une trousse de soins. " + T);
            b.Int("survivor_revive_health", "Vie temporaire d'un survivant relevé", 30, 1, 1000, T);
            b.Num("survivor_revive_duration", "Temps pour relever un coéquipier (secondes)", 5, 0, 60, T);
            b.Int("survivor_limp_health", "Vie en dessous de laquelle on boite", 40, 0, 1000, T);
            b.Int("survivor_speed", "Vitesse de course des survivants", 210, 0, 2000, T);
            b.Int("survivor_limp_walk_speed", "Vitesse d'un survivant qui boite", 85, 0, 2000, T);
            b.Int("survivor_crouch_speed", "Vitesse accroupi", 75, 0, 2000, T);
            b.Int("survivor_crawl_speed", "Vitesse en rampant à terre", 15, 0, 2000, T);
            b.Num("survivor_incapacitated_accuracy_penalty", "Perte de précision quand on tire à terre", 0.4, 0, 10, T);
            b.Int("survivor_it_duration", "Durée de l'effet du vomi de Boomer (secondes)", 20, 0, 600, T);
            b.Bool("z_gun_survivor_friend_push", "Les survivants peuvent se pousser d'un coup de crosse", true, T);
            b.Num("z_gun_swing_interval", "Temps entre deux coups de crosse (secondes)", 0.7, 0, 60, T);
            b.Int("z_gun_range", "Portée du coup de crosse", 75, 0, 10000, T);
            b.Bool("z_grab_ledges_solo", "Le dernier survivant peut aussi se rattraper aux rebords", false, T);
            b.Num("first_aid_heal_percent", "Part des blessures soignée par une trousse (0 à 1)", 0.8, 0, 1, T);
            b.Int("first_aid_kit_max_heal", "Vie maximum après une trousse de soins", 100, 1, 1000, T);
            b.Num("first_aid_kit_use_duration", "Temps pour utiliser une trousse de soins (secondes)", 5, 0, 60, T);
            b.Int("pain_pills_health_value", "Vie temporaire donnée par les pilules", 50, 0, 1000, T);
            b.Int("pain_pills_health_threshold", "Vie au-dessus de laquelle on ne peut pas prendre de pilules", 99, 0, 1000, T);
            b.Num("pain_pills_decay_rate", "Vitesse de fonte de la vie temporaire (points par seconde)", 0.27, 0, 100, T);
            b.Int("adrenaline_health_buffer", "Vie temporaire donnée par l'adrénaline", 25, 0, 1000, T);
            b.Num("adrenaline_duration", "Durée de l'adrénaline (secondes)", 15, 0, 600, T);
            b.Int("adrenaline_run_speed", "Vitesse de course sous adrénaline", 260, 0, 2000, T);
            b.Num("defibrillator_use_duration", "Temps pour utiliser un défibrillateur (secondes)", 3, 0, 60, T);
            b.Num("upgrade_pack_use_duration", "Temps pour déployer une boîte de munitions spéciales (secondes)", 1.9, 0, 60, T);
            b.Num("incendiary_ammo_burn_time", "Durée du feu des balles incendiaires (secondes)", 4, 0, 600, T);
            b.Int("rescue_min_dead_time", "Temps mort avant de réapparaître dans un placard (secondes)", 60, 0, 3600, T);
            b.Int("rescue_distance", "Distance à parcourir pour qu'un mort réapparaisse dans un placard", 4500, 0, 100000, T);
            b.Bool("sv_permawipe", "Si tous les survivants meurent, la campagne repart du début", false, T);
            b.Int("inferno_damage", "Dégâts du feu (par seconde)", 40, 0, 10000, T);
            b.Int("inferno_flame_lifetime", "Durée des flammes d'un Molotov (secondes)", 15, 0, 600, T);
            b.Int("vomitjar_duration_infected_bot", "Durée du bocal de bile sur un infecté (secondes)", 20, 0, 600, T);
            b.Int("vomitjar_duration_survivor", "Durée du bocal de bile sur un survivant (secondes)", 5, 0, 600, T);
            b.Int("grenadelauncher_damage", "Dégâts du lance-grenades", 400, 0, 100000, T);
            b.Int("chainsaw_damage", "Dégâts de la tronçonneuse", 100, 0, 100000, T);
            b.Int("melee_range", "Portée des armes de mêlée", 70, 0, 10000, T);

            // ------------------------------------------------------------ Bots survivants
            b.Cat("Bots survivants");
            b.Bool("sb_stop", "Bots survivants figés", false, T);
            b.Bool("sb_hold_position", "Les bots restent sur place", false, T);
            b.Bool("sb_dont_shoot", "Les bots ne tirent pas", false, T);
            b.Bool("sb_dont_bash", "Les bots ne donnent pas de coups de crosse", false, T);
            b.Bool("sb_crouch", "Les bots restent accroupis", false, T);
            b.Bool("sb_open_fire", "Les bots tirent sans arrêt", false, T);
            b.Choice("sb_flashlight", "Lampe torche des bots", "0", T, "-1|Toujours éteinte", "0|Comme ils veulent", "1|Toujours allumée");
            b.Bool("sb_friendlyfire", "Les balles des bots blessent les autres survivants", false, T);
            b.Bool("sb_allow_shoot_through_survivors", "Les bots tirent à travers leurs coéquipiers", true, T);
            b.Int("sb_max_team_melee_weapons", "Armes de mêlée que les bots peuvent porter (pour toute l'équipe)", 0, 0, 4, "0 = les bots n'en prennent jamais. " + T);
            b.Bool("sb_use_upgrades", "Les bots utilisent les améliorations d'arme", true, T);
            b.Bool("sb_unstick", "Les bots coincés sont téléportés près de l'équipe", true, T);
            b.Bool("sb_sidestep_for_horde", "Les bots se décalent pour mieux viser la horde", false, T);
            b.Int("sb_separation_range", "Distance que les bots gardent entre survivants", 200, 0, 10000, T);
            b.Int("sb_max_scavenge_separation", "Distance max dont un bot s'écarte pour ramasser un objet", 750, 0, 100000, T);
            b.Num("sb_revive_friend_distance", "Distance à laquelle un bot vient relever un coéquipier", 125, 0, 10000, T);
            b.Num("sb_friend_immobilized_reaction_time_normal", "Temps de réaction des bots quand un ami est attrapé, normal (secondes)", 2, 0, 60, T);
            b.Num("sb_friend_immobilized_reaction_time_hard", "Temps de réaction des bots quand un ami est attrapé, avancé (secondes)", 1, 0, 60, T);
            b.Num("sb_friend_immobilized_reaction_time_expert", "Temps de réaction des bots quand un ami est attrapé, expert (secondes)", 0.5, 0, 60, T);
            b.Num("sb_friend_immobilized_reaction_time_vs", "Temps de réaction des bots quand un ami est attrapé, versus (secondes)", 0.5, 0, 60, T);
            b.Int("sb_vomit_blind_time", "Temps pendant lequel un bot couvert de vomi est aveuglé (secondes)", 5, 0, 600, T);

            // ------------------------------------------------------------ Versus
            b.Cat("Versus");
            b.Bool("versus_winning_team_goes_last", "L'équipe qui perd joue les survivants en premier", true, T);
            b.Int("vs_max_team_switches", "Changements d'équipe permis par joueur", 1, 0, 100, T);
            b.Int("versus_level_restart_delay", "Délai avant de relancer la carte après un vote (secondes)", 4, 0, 600, T);
            b.Int("versus_special_respawn_interval", "Délai de retour d'un infecté spécial en versus (secondes)", 20, 0, 3600, T);
            b.Int("z_ghost_delay_min", "Attente d'un joueur infecté avant de réapparaître, minimum (secondes)", 20, 0, 3600, T);
            b.Int("z_ghost_delay_max", "Attente d'un joueur infecté avant de réapparaître, maximum (secondes)", 30, 0, 3600, T);
            b.Bool("z_ghost_spawn_in_start", "Les infectés peuvent apparaître quand les survivants sont encore au départ", false, T);
            b.Bool("director_spectate_specials", "Les infectés morts peuvent regarder les autres spéciaux", false, T);
            b.Num("versus_tank_chance", "Chance d'un Tank sur une carte normale (0 à 1)", 0.75, 0, 1, T);
            b.Num("versus_tank_chance_intro", "Chance d'un Tank sur la première carte (0 à 1)", 0.3, 0, 1, T);
            b.Num("versus_tank_chance_finale", "Chance d'un Tank sur la carte du final (0 à 1)", 0.1, 0, 1, T);
            b.Num("versus_witch_chance", "Chance d'une Witch sur une carte normale (0 à 1)", 0.75, 0, 1, T);
            b.Num("versus_witch_chance_intro", "Chance d'une Witch sur la première carte (0 à 1)", 0.3, 0, 1, T);
            b.Num("versus_witch_chance_finale", "Chance d'une Witch sur la carte du final (0 à 1)", 0.1, 0, 1, T);
            b.Num("versus_boss_flow_min", "Tank et Witch : au plus tôt à cette part du parcours (0 à 1)", 0.25, 0, 1, T);
            b.Num("versus_boss_flow_max", "Tank et Witch : au plus tard à cette part du parcours (0 à 1)", 0.9, 0, 1, T);
            b.Num("versus_wandering_zombie_density", "Densité des infectés qui traînent en versus", 0.027, 0, 1, T);
            b.Int("vs_survival_bonus", "Points par survivant arrivé au refuge", 25, 0, 10000, T);
            b.Int("vs_incap_bonus", "Points des infectés par survivant mis à terre", 10, 0, 10000, T);
            b.Int("vs_defib_penalty", "Points perdus à chaque défibrillateur utilisé", 25, 0, 10000, T);
            b.Int("vs_tiebreak_bonus", "Points pour l'équipe qui gagne le départage", 25, 0, 10000, T);
            b.Int("smoker_pz_claw_dmg", "Dégâts des griffes d'un joueur Smoker", 4, 0, 1000, T);
            b.Int("boomer_pz_claw_dmg", "Dégâts des griffes d'un joueur Boomer", 4, 0, 1000, T);
            b.Int("hunter_pz_claw_dmg", "Dégâts des griffes d'un joueur Hunter", 6, 0, 1000, T);
            b.Int("spitter_pz_claw_dmg", "Dégâts des griffes d'une joueuse Spitter", 4, 0, 1000, T);
            b.Int("jockey_pz_claw_dmg", "Dégâts des griffes d'un joueur Jockey", 4, 0, 1000, T);
            b.Int("charger_pz_claw_dmg", "Dégâts des coups d'un joueur Charger", 10, 0, 1000, T);
            b.Int("z_max_stagger_duration", "Durée max d'un infecté sonné par un coup de crosse (secondes)", 6, 0, 60, T);
            b.Int("versus_shove_hunter_fov", "Angle du coup de crosse qui touche un Hunter (degrés)", 90, 0, 360, T);

            // ------------------------------------------------------------ Votes, accueil et triches
            b.Cat("Votes, accueil et triches");
            b.Int("sv_vote_creation_timer", "Attente entre deux votes d'un même joueur (secondes)", 180, 0, 36000, T);
            b.Int("sv_vote_plr_map_limit", "Votes ratés permis par joueur et par carte", 3, 0, 1000, T);
            b.Bool("sv_vote_show_caller", "Afficher le nom de celui qui lance un vote", true, T);
            b.Bool("motd_enabled", "Afficher le message d'accueil aux joueurs qui arrivent", true);
            b.Text("motdfile", "Fichier du message d'accueil", "motd.txt", "Fichier texte dans le dossier left4dead2.");
            b.Text("hostfile", "Fichier de la bannière du serveur", "host.txt", "Fichier texte dans le dossier left4dead2.");
            b.Bool("sv_allow_wait_command", "Les joueurs peuvent utiliser la commande wait dans leurs scripts", true);
            b.Bool("god", "Survivants invincibles", false, T);
            b.Bool("buddha", "Les survivants prennent des dégâts mais ne meurent pas", false, T);
            b.Bool("sv_infinite_ammo", "Munitions infinies pour l'arme en main", false, T);
            b.Bool("sv_infinite_primary_ammo", "Réserve de munitions infinie pour l'arme principale", false, T);
            b.Num("host_timescale", "Vitesse du jeu (×)", 1, 0.1, 10, "1 = normal, 0,5 = ralenti. " + T);

            // ------------------------------------------------------------ Réseau, fichiers et journal
            b.Cat("Réseau, fichiers et journal");
            b.Choice("sv_region", "Région affichée dans la liste des serveurs", "-1", null,
                "-1|Non précisée", "0|Est des États-Unis", "1|Ouest des États-Unis", "2|Amérique du Sud", "3|Europe", "4|Asie", "5|Australie", "6|Moyen-Orient", "7|Afrique", "255|Monde entier");
            b.Text("sv_tags", "Étiquettes de la liste des serveurs", "", "Séparées par des virgules.");
            b.Text("sv_contact", "Adresse de contact du responsable du serveur", "", null);
            b.Int("sv_visiblemaxplayers", "Places affichées dans la liste des serveurs", -1, -1, 32, "-1 = le vrai nombre.");
            b.Int("sv_reservation_timeout", "Durée d'une réservation de salon sans joueur (secondes)", 120, 0, 3600);
            b.Int("sv_minrate", "Débit minimum par joueur (octets/s)", 5000, 0, 1000000, "0 = sans limite.");
            b.Int("sv_maxrate", "Débit maximum par joueur (octets/s)", 0, 0, 1000000, "0 = sans limite.");
            b.Int("sv_mincmdrate", "Commandes par seconde au minimum", 0, 0, 1000, "0 = sans limite.");
            b.Int("sv_maxcmdrate", "Commandes par seconde au maximum", 40, 1, 1000, "Ne compte que si le minimum est au-dessus de 0.");
            b.Int("fps_max", "Images par seconde du serveur au maximum", 300, 0, 1000, "0 = sans limite.");
            b.Int("net_splitpacket_maxrate", "Débit max des gros paquets découpés (octets/s)", 15000, 1000, 1000000);
            b.Int("sv_quota_stringcmdspersecond", "Commandes texte par seconde permises à un joueur", 800, 0, 100000);
            b.Bool("sv_consistency", "Vérifier que les joueurs ont les mêmes fichiers importants que le serveur", true, "À éteindre si tes amis jouent avec des mods qui changent les modèles ou les sons.");
            b.Bool("sv_pure_kick_clients", "Expulser un joueur dont les fichiers ne sont pas conformes", true, "Éteint : simple avertissement. Ne compte que si le serveur est lancé en mode « pur » (sv_pure).");
            b.Bool("sv_pure_trace", "Noter chaque vérification de fichier dans la console", false);
            b.Text("sv_downloadurl", "Serveur de téléchargement rapide (FastDL)", "", "Adresse d'où les joueurs téléchargent les fichiers manquants.");
            b.Bool("sv_banid_enabled", "Bannissement par identifiant Steam (banid) actif", true);
            b.Int("sv_rcon_banpenalty", "Bannissement après trop d'échecs à la console distante (minutes)", 0, 0, 100000, "0 = pour toujours.");
            b.Int("sv_rcon_maxfailures", "Échecs de mot de passe RCON avant bannissement", 10, 1, 1000);
            b.Int("sv_rcon_minfailures", "Échecs RCON dans le délai ci-dessous avant bannissement", 5, 1, 1000);
            b.Int("sv_rcon_minfailuretime", "Délai de comptage des échecs RCON (secondes)", 30, 1, 3600);
            b.Bool("sv_rcon_log", "Noter les commandes de la console distante dans le journal", true);
            b.Choice("log", "Tenir un journal du serveur", "off", "Fichiers écrits dans left4dead2\\logs.", "on|Oui", "off|Non");
            b.Bool("sv_logfile", "Écrire le journal dans un fichier", true);
            b.Bool("sv_logecho", "Afficher aussi le journal dans la console", true);
            b.Bool("sv_logbans", "Noter les bannissements dans le journal", false);
            b.Bool("sv_log_onefile", "Un seul fichier de journal (au lieu d'un par carte)", false);
            b.Bool("sv_logflush", "Écrire le journal sur le disque à chaque ligne (plus lent)", false);
            b.Text("sv_logsdir", "Dossier des journaux", "logs", "Dans le dossier left4dead2.");
        }
    }
}
