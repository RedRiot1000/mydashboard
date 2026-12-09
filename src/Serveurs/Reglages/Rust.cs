namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // Rust vanilla (sans plugin) : convars du serveur écrites dans server.cfg.
        static void Game_rust(SetBuilder b)
        {
            b.DeclareFile("cfg", "cfg", "server\\mydashboard\\cfg\\server.cfg").Bools("true", "false");

            // ------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.Old("worldsize");
            b.Old("description");
            b.Old("pve");
            b.Old("decay");
            b.In("cfg");
            b.Int("relationshipmanager.maxteamsize", "Joueurs par équipe au maximum", 8, 0, 128, "0 = pas d'équipes.");
            b.Bool("server.radiation", "Radiations dans les monuments", true, "Éteint : plus besoin de combinaison anti-radiations.");
            b.Bool("server.stability", "Stabilité des constructions", true, "Éteint : on peut construire dans le vide sans que ça s'effondre.");
            b.Bool("craft.instant", "Fabrication instantanée", false);
            b.Bool("server.events", "Événements du monde (hélicoptère, cargo, largages…)", true);
            b.Text("server.motd", "Message du jour", "", "Affiché aux joueurs à la connexion.");
            b.Bool("chat.globalchat", "Chat global (tout le monde se lit)", true);
            b.Int("server.max_sleeping_bags", "Sacs de couchage par joueur au maximum", 15, 0, 1000);

            // ------------------------------------------------------------ Joueurs
            b.Cat("Joueurs");
            b.Bool("server.woundingenabled", "Les joueurs tombent à terre avant de mourir", true, "Éteint : mort directe, sans phase « blessé ».");
            b.Bool("server.crawlingenabled", "Les joueurs à terre peuvent ramper", true);
            b.Num("server.woundedrecoverchance", "Chance de se relever seul quand on rampe (0 à 1)", 0.2, 0, 1, "0,2 = 20 %.");
            b.Num("server.incapacitatedrecoverchance", "Chance de se relever seul quand on est inconscient (0 à 1)", 0.1, 0, 1, "0,1 = 10 %.");
            b.Bool("player.woundforever", "L'état « blessé » ne s'arrête jamais", false, "Allumé : on reste à terre jusqu'à être relevé ou achevé.");
            b.Int("server.respawnresetrange", "Distance mini entre deux sacs de couchage (mètres)", 50, 0, 1000);
            b.Bool("server.respawnatdeathposition", "Réapparaître là où on est mort", false);
            b.Bool("server.respawnwithloadout", "Réapparaître avec son équipement enregistré", false);
            b.Int("server.respawntimeadditionbag", "Attente en plus avant de réapparaître sur un sac (secondes)", 0, 0, 3600);
            b.Int("server.respawntimeadditionbed", "Attente en plus avant de réapparaître dans un lit (secondes)", 0, 0, 3600);
            b.Bool("player.dropbackpackondeath", "Le sac à dos tombe à la mort", true);
            b.Bool("player.dropbackpackondowned", "Le sac à dos tombe quand on est à terre", true);
            b.Bool("global.disablebagdropping", "Pas de sac de butin quand un cadavre disparaît", false);
            b.Bool("server.mapenabled", "Carte du jeu utilisable", true);
            b.Bool("server.compassenabled", "Boussole à l'écran", true);
            b.Bool("server.fogofwar", "Brouillard sur la carte (zones à découvrir)", false);
            b.Int("server.maximummapmarkers", "Repères sur la carte par joueur", 5, 0, 100);
            b.Int("server.maximumpings", "Signaux (pings) par joueur", 5, 0, 100);
            b.Bool("server.tutorialenabled", "Île du tutoriel pour les nouveaux joueurs", false);

            // ------------------------------------------------------------ Combat et dégâts
            b.Cat("Combat et dégâts");
            b.Num("server.bulletdamage", "Dégâts des balles (×)", 1, 0, 100, "1 = normal, 2 = deux fois plus.");
            b.Num("server.meleedamage", "Dégâts au corps à corps (×)", 1, 0, 100);
            b.Num("server.arrowdamage", "Dégâts des flèches (×)", 1, 0, 100);
            b.Num("server.bleedingdamage", "Dégâts du saignement (×)", 1, 0, 100);
            b.Num("server.bulletarmor", "Protection des armures contre les balles (×)", 1, 0, 100);
            b.Num("server.meleearmor", "Protection des armures au corps à corps (×)", 1, 0, 100);
            b.Num("server.arrowarmor", "Protection des armures contre les flèches (×)", 1, 0, 100);
            b.Num("server.bleedingarmor", "Protection des armures contre le saignement (×)", 1, 0, 100);
            b.Int("server.combatlogsize", "Lignes gardées dans le journal de combat", 30, 0, 1000);
            b.Bool("sentry.targetall", "Les tourelles tirent sur tout le monde (même autorisés)", false);
            b.Int("sentry.hostileduration", "Durée « hostile » après une attaque (secondes)", 120, 0, 3600, "Pendant ce temps, les tourelles des zones sûres vous visent.");

            // ------------------------------------------------------------ Constructions et usure
            b.Cat("Constructions et usure");
            b.Bool("decay.upkeep", "Entretien des bases (coût dans l'armoire à outils)", true, "Éteint : plus besoin de remplir l'armoire.");
            b.Int("decay.upkeep_period_minutes", "Période de l'entretien (minutes)", 1440, 1, 100000, "Plus long = l'entretien coûte moins cher.");
            b.Int("decay.upkeep_grief_protection", "Protection contre l'usure provoquée (minutes)", 1440, 0, 100000);
            b.Num("decay.upkeep_heal_scale", "Vitesse de réparation par l'entretien (×)", 1, 0, 100);
            b.Num("decay.upkeep_inside_decay_scale", "Usure des pièces à l'intérieur (×)", 0.1, 0, 10);
            b.Int("decay.tick", "Intervalle de calcul de l'usure (secondes)", 600, 10, 86400);
            b.Num("decay.duration_twig", "Durée avant ruine : paille (heures)", 1, 0, 1000);
            b.Num("decay.duration_wood", "Durée avant ruine : bois (heures)", 3, 0, 1000);
            b.Num("decay.duration_stone", "Durée avant ruine : pierre (heures)", 5, 0, 1000);
            b.Num("decay.duration_metal", "Durée avant ruine : métal (heures)", 8, 0, 1000);
            b.Num("decay.duration_toptier", "Durée avant ruine : métal blindé (heures)", 12, 0, 1000);
            b.Num("decay.delay_twig", "Délai avant usure : paille (heures)", 0, 0, 1000);
            b.Num("decay.delay_wood", "Délai avant usure : bois (heures)", 0, 0, 1000);
            b.Num("decay.delay_stone", "Délai avant usure : pierre (heures)", 0, 0, 1000);
            b.Num("decay.delay_metal", "Délai avant usure : métal (heures)", 0, 0, 1000);
            b.Num("decay.delay_toptier", "Délai avant usure : métal blindé (heures)", 0, 0, 1000);
            b.Num("decay.build_twig_cost_multiplier", "Coût de la paille (×)", 1, 0, 100);
            b.Num("decay.upgrade_wood_cost_multiplier", "Coût d'amélioration en bois (×)", 1, 0, 100);
            b.Num("decay.upgrade_stone_cost_multiplier", "Coût d'amélioration en pierre (×)", 1, 0, 100);
            b.Num("decay.upgrade_metal_cost_multiplier", "Coût d'amélioration en métal (×)", 1, 0, 100);
            b.Num("decay.upgrade_hqm_cost_multiplier", "Coût d'amélioration en métal blindé (×)", 1, 0, 100);
            b.Bool("decay.upgrade_wood_enabled", "Amélioration en bois permise", true);
            b.Bool("decay.upgrade_stone_enabled", "Amélioration en pierre permise", true);
            b.Bool("decay.upgrade_metal_enabled", "Amélioration en métal permise", true);
            b.Bool("decay.upgrade_hqm_enabled", "Amélioration en métal blindé permise", true);
            b.Bool("ioentity.infiniteiopower", "Électricité infinie (sans générateur)", false, "Tout appareil électrique posé reçoit du courant sans être branché.");

            // ------------------------------------------------------------ Recherche et artisanat
            b.Cat("Recherche et artisanat");
            b.Int("server.defaultblueprintresearchcost", "Ferraille pour rechercher un plan", 10, 0, 10000);
            b.Int("server.workbenchtaxrate1", "Taxe sur l'établi niveau 1", 0, 0, 1000, "Ferraille en plus pour débloquer une technologie (0 = aucune).");
            b.Int("server.workbenchtaxrate2", "Taxe sur l'établi niveau 2", 0, 0, 1000);
            b.Int("server.workbenchtaxrate3", "Taxe sur l'établi niveau 3", 0, 0, 1000);
            b.Bool("server.foodspoiling", "La nourriture pourrit", true);
            b.Bool("npcvendingmachine.dynamicpricingenabled", "Prix variables chez les marchands", true, "Les prix montent quand un objet se vend beaucoup.");

            // ------------------------------------------------------------ Butin et objets
            b.Cat("Butin et objets");
            b.Num("spawn.min_rate", "Vitesse de réapparition du butin, serveur vide (×)", 0.5, 0, 100);
            b.Num("spawn.max_rate", "Vitesse de réapparition du butin, serveur plein (×)", 1, 0, 100);
            b.Num("spawn.min_density", "Quantité de butin et ressources, serveur vide (×)", 0.5, 0, 100);
            b.Num("spawn.max_density", "Quantité de butin et ressources, serveur plein (×)", 1, 0, 100);
            b.Int("spawn.player_base", "Joueurs pour atteindre le « serveur plein » du butin", 100, 1, 1000);
            b.Int("server.itemdespawn", "Disparition des objets au sol (secondes)", 300, 0, 86400);
            b.Int("server.itemdespawn_quick", "Disparition des objets sans valeur au sol (secondes)", 30, 0, 86400);
            b.Int("server.corpsedespawn", "Disparition des cadavres (secondes)", 300, 0, 86400);
            b.Int("server.debrisdespawn", "Disparition des débris (secondes)", 30, 0, 86400);
            b.Bool("server.corpses", "Les morts laissent un cadavre", true);
            b.Bool("server.dropitems", "Les morts lâchent leurs objets", true);
            b.Num("server.npcammolootmultiplier", "Munitions sur les PNJ (×)", 1, 0, 100);

            // ------------------------------------------------------------ Événements
            b.Cat("Événements");
            b.Bool("bradley.enabled", "Char Bradley au site de lancement", true);
            b.Int("bradley.respawndelayminutes", "Retour du Bradley après destruction (minutes)", 60, 0, 10000);
            b.Int("heli.lifetimeminutes", "Durée de patrouille de l'hélicoptère (minutes)", 30, 1, 1000);
            b.Num("heli.bulletdamagescale", "Dégâts de l'hélicoptère d'attaque (×)", 1, 0, 100);
            b.Bool("cargoship.event_enabled", "Cargo (bateau)", true);
            b.Int("cargoship.loot_rounds", "Vagues de caisses sur le cargo", 3, 0, 100);
            b.Int("cargoship.event_duration_minutes", "Durée du cargo (minutes)", 50, 1, 1000);
            b.Int("hackablelockedcrate.requiredhackseconds", "Temps de piratage d'une caisse verrouillée (secondes)", 900, 0, 36000);
            b.Int("hackablelockedcrate.decayseconds", "Disparition d'une caisse verrouillée (secondes)", 7200, 0, 86400);
            b.Bool("travellingvendor.should_spawn", "Marchand ambulant", true);
            b.Bool("halloween.enabled", "Événement d'Halloween", false);
            b.Bool("xmas.enabled", "Événement de Noël", false);
            b.Int("xmas.giftsperplayer", "Cadeaux de Noël par joueur", 2, 0, 100);
            b.Int("xmas.spawnrange", "Distance d'apparition des cadeaux (mètres)", 40, 1, 1000);

            // ------------------------------------------------------------ Animaux et PNJ
            b.Cat("Animaux et PNJ");
            b.Bool("ai.think", "Les animaux et PNJ réfléchissent", true, "Éteint : ils restent immobiles et passifs.");
            b.Bool("ai.move", "Les animaux et PNJ se déplacent", true);
            b.Bool("ai.npc_enable", "Scientifiques et autres PNJ", true);
            b.Bool("ai.ignoreplayers", "Les PNJ ignorent les joueurs", false);
            b.Num("ai.npchealthmultiplier", "Vie des PNJ (×)", 1, 0, 100);
            b.Bool("ai.npc_spawn_on_cargo_ship", "Scientifiques sur le cargo", true);
            b.Num("bear.population", "Ours (par km²)", 2, 0, 100);
            b.Num("polarbear.population", "Ours polaires (par km²)", 1, 0, 100);
            b.Num("wolf.population", "Loups (par km²)", 2, 0, 100);
            b.Num("boar.population", "Sangliers (par km²)", 5, 0, 100);
            b.Num("stag.population", "Cerfs (par km²)", 3, 0, 100);
            b.Num("chicken.population", "Poulets (par km²)", 3, 0, 100);
            b.Num("crocodile.population", "Crocodiles (par km²)", 1, 0, 100);
            b.Num("panther.population", "Panthères (par km²)", 0.5, 0, 100);
            b.Num("tiger.population", "Tigres (par km²)", 0.5, 0, 100);
            b.Num("ridablehorse.population", "Chevaux (par km²)", 2, 0, 100);

            // ------------------------------------------------------------ Véhicules
            b.Cat("Véhicules");
            b.Num("modularcar.population", "Voitures sur la carte", 3, 0, 100, "Densité d'apparition ; 0 = aucune.");
            b.Num("minicopter.population", "Minicoptères sur la carte", 0, 0, 100);
            b.Num("scraptransporthelicopter.population", "Hélicoptères de transport sur la carte", 0, 0, 100);
            b.Num("motorrowboat.population", "Bateaux à moteur sur la carte", 1, 0, 100);
            b.Num("rhib.rhibpopulation", "Vedettes (RHIB) sur la carte", 0, 0, 100);
            b.Num("hotairballoon.population", "Montgolfières sur la carte", 1, 0, 100);
            b.Num("traincar.population", "Wagons sur les rails", 2.3, 0, 100);
            b.Num("bike.pedalroadsidepopulation", "Vélos au bord des routes", 1, 0, 100);
            b.Int("modularcar.outsidedecayminutes", "Usure des voitures dehors (minutes avant destruction)", 864, 1, 100000);
            b.Int("motorrowboat.outsidedecayminutes", "Usure des bateaux dehors (minutes)", 180, 1, 100000);
            b.Int("hotairballoon.outsidedecayminutes", "Usure des montgolfières dehors (minutes)", 180, 1, 100000);
            b.Int("playerhelicopter.outsidedecayminutes", "Usure des hélicoptères dehors (minutes)", 480, 1, 100000);
            b.Int("playerhelicopter.insidedecayminutes", "Usure des hélicoptères à l'abri (minutes)", 2880, 1, 100000);
            b.Int("snowmobile.outsidedecayminutes", "Usure des motoneiges dehors (minutes)", 1440, 1, 100000);
            b.Int("bike.outsidedecayminutes", "Usure des vélos et motos dehors (minutes)", 1440, 1, 100000);
            b.Int("tugboat.tugdecayminutes", "Usure des remorqueurs dehors (minutes)", 2160, 1, 100000);
            b.Int("ridablehorse.decayminutes", "Mort d'un cheval laissé seul (minutes)", 180, 1, 100000);
            b.Bool("vehicle.vehiclesdroploot", "Les véhicules détruits lâchent leur contenu", true);
            b.Bool("vehicle.carwrecks", "Les voitures détruites laissent une épave", true);

            // ------------------------------------------------------------ Chat et communauté
            b.Cat("Chat et communauté");
            b.Bool("chat.enabled", "Chat activé", true);
            b.Bool("chat.localchat", "Chat de proximité", false);
            b.Int("chat.localchatrange", "Portée du chat de proximité (mètres)", 100, 1, 10000);
            b.Int("global.maxspraysperplayer", "Graffitis par joueur au maximum", 40, 0, 1000, "0 = illimité.");
            b.Int("global.sprayduration", "Durée des graffitis (secondes)", 10800, 0, 10000000);
            b.Text("server.headerimage", "Image de bannière (adresse)", "", "Lien vers une image 512×256, affichée dans la liste des serveurs.");
            b.Text("server.logoimage", "Logo (adresse)", "", "Lien vers une image carrée.");
            b.Text("server.url", "Site web du serveur", "", null);
            b.Text("server.tags", "Étiquettes de la liste des serveurs", "", "Séparées par des virgules (ex. monthly,vanilla).");

            // ------------------------------------------------------------ Serveur et administration
            b.Cat("Serveur et administration");
            b.Int("server.idlekick", "Expulsion des joueurs inactifs après (minutes)", 30, 0, 10000, "0 = jamais.");
            b.Choice("server.idlekickmode", "Quand expulser les inactifs", "1", null, "0|Jamais", "1|Seulement si le serveur est plein", "2|Toujours");
            b.Choice("server.idlekickadmins", "Expulser aussi les admins inactifs", "0", null, "0|Non", "1|Oui");
            b.Bool("server.censorplayerlist", "Masquer les noms dans la liste publique des joueurs", true);
            b.Int("server.maxconnectionsperip", "Connexions par adresse IP au maximum", 5, 1, 500);
            b.Int("server.tickrate", "Fréquence du serveur (calculs par seconde)", 10, 1, 100, "Plus haut = plus précis, mais plus lourd.");
            b.Int("fps.limit", "Images par seconde du serveur au maximum", 240, 10, 1000);
            b.Int("server.playertimeout", "Déconnexion d'un joueur qui ne répond plus (secondes)", 60, 5, 3600);
        }
    }
}
