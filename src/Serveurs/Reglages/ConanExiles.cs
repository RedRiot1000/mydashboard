namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // Conan Exiles (serveur dédié 443030, version « Enhanced » sous Unreal Engine 5 depuis mai 2026).
        // Noms vérifiés sur la référence officielle exiles-enhanced.inflexion.io (Server INI Settings, Regions),
        // sur le wiki officiel conanexiles.fandom.com (Server Configuration) et sur des ServerSettings.ini publiés
        // (github W4RdZ/Conan-Exiles de mai 2026, joshua88wa/ConanExiles, modèle AMP de CubeCoders).
        // Valeurs par défaut : celles de la référence officielle, sinon celles communes aux fichiers publiés.
        // Laissés dans « Fichiers de config » : les listes (BuildingPVPWhitelist, ServerBlacklistedFeatIDs,
        // ItemRepairDurabilityLossByRepairkitTier, ServerTransferServersWhitelist, IPBlackList), les réglages
        // réseau internes (LQAVP, navmesh, undermesh) et les anciens réglages de purge (PurgeLevel, ClanPurgeTrigger)
        // qui ne servent plus. Le jeu n'a pas de réglage de taille des piles ni de pluie de météores.
        static void Game_conan(SetBuilder b)
        {
            b.DeclareFile("server", "ini", "ConanSandbox\\Saved\\Config\\WindowsServer\\ServerSettings.ini");
            b.DeclareFile("engine", "ini", "ConanSandbox\\Saved\\Config\\WindowsServer\\Engine.ini");

            const string S = "ServerSettings";

            // ------------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.In("server", S);
            b.Bool("PVPEnabled", "Les joueurs peuvent se battre entre eux (PvP)", false, "Éteint = serveur PvE. Demande un redémarrage.");
            b.Num("PlayerXPRateMultiplier", "Expérience gagnée (×)", 1, 0, 1000, "S'ajoute aux réglages par activité de la catégorie suivante.");
            b.Num("HarvestAmountMultiplier", "Quantité récoltée (×)", 1, 0, 1000, "2 = deux fois plus de bois, de pierre, etc. à chaque coup.");
            b.Num("ResourceRespawnSpeedMultiplier", "Vitesse de repousse des ressources (×)", 1, 0, 1000);
            b.Num("ItemConvertionMultiplier", "Durée de fabrication (×)", 1, 0, 100, "Plus bas = plus rapide. 0,5 = deux fois plus vite.");
            b.Num("ThrallConversionMultiplier", "Durée de dressage des serviteurs (×)", 1, 0, 100, "Roue de la souffrance. Plus bas = plus rapide.");
            b.Num("DayCycleSpeedScale", "Vitesse du cycle jour / nuit (×)", 1, 0.01, 100, "Plus bas = journées plus longues.");
            b.Num("NightTimeSpeedScale", "Vitesse de la nuit (×)", 1, 0.01, 100, "2 = nuits deux fois plus courtes.");
            b.Choice("DropEquipmentOnDeath", "On perd ses affaires en mourant", "1", "Éteint : on réapparaît avec tout son équipement.", "1|Oui", "0|Non");
            b.Bool("LogoutCharactersRemainInTheWorld", "Le personnage reste endormi dans le monde quand on se déconnecte", true, "Éteint : le corps disparaît, il ne peut pas être attaqué ni fouillé.");
            b.Bool("DisableBuildingAbandonment", "Les bâtiments ne se délabrent pas avec le temps", true, "Demande un redémarrage.");
            b.Bool("DisableThrallDecay", "Les serviteurs ne disparaissent pas quand on ne joue plus", true);
            b.Int("clanMaxSize", "Membres par clan au maximum", 30, 1, 1000);
            b.Text("ServerMessageOfTheDay", "Message d'accueil", "", "Affiché aux joueurs à la connexion.");

            // ------------------------------------------------------------------ Expérience, récolte et artisanat
            b.Cat("Expérience, récolte et artisanat");
            b.Num("PlayerXPKillMultiplier", "Expérience des combats (×)", 1, 0, 1000);
            b.Num("PlayerXPHarvestMultiplier", "Expérience de la récolte (×)", 1, 0, 1000);
            b.Num("PlayerXPCraftMultiplier", "Expérience de la fabrication (×)", 1, 0, 1000);
            b.Num("PlayerXPTimeMultiplier", "Expérience gagnée avec le temps (×)", 1, 0, 1000);
            b.Num("CraftingCostMultiplier", "Coût en matériaux des fabrications (×)", 1, 0, 100, "Plus bas = moins de matériaux demandés.");
            b.Num("FuelBurnTimeMultiplier", "Durée d'un carburant (×)", 1, 0, 1000, "Plus haut = le carburant dure plus longtemps.");
            b.Num("ItemSpoilRateScale", "Vitesse à laquelle la nourriture pourrit (×)", 1, 0, 100, "Plus bas = se conserve plus longtemps.");
            b.Num("DurabilityMultiplier", "Usure des armes, outils et armures (×)", 1, 0, 100, "Plus bas = l'équipement dure plus longtemps. 0 = ne s'use pas.");
            b.Num("AnimalPenCraftingTimeMultiplier", "Durée d'élevage dans les enclos (×)", 1, 0, 100, "Plus bas = les familiers grandissent plus vite.");
            b.Int("CraftFromStorageRadius", "Les établis puisent dans les coffres proches (distance)", 6000, 0, 100000, "En centimètres. 0 = coupé.");
            b.Int("PersonalCraftFromStorageRadius", "L'inventaire puise dans les coffres proches (distance)", 6000, 0, 100000, "En centimètres. 0 = coupé.");
            b.Int("BuildFromStorageRadius", "La construction puise dans les coffres proches (distance)", 6000, 0, 100000, "En centimètres. 0 = coupé.");

            // ------------------------------------------------------------------ Survie
            b.Cat("Survie");
            b.Num("PlayerActiveHungerMultiplier", "Faim quand on bouge (×)", 1, 0, 100, "Plus bas = on a faim moins vite.");
            b.Num("PlayerIdleHungerMultiplier", "Faim quand on ne fait rien (×)", 1, 0, 100);
            b.Num("PlayerActiveThirstMultiplier", "Soif quand on bouge (×)", 1, 0, 100, "Plus bas = on a soif moins vite.");
            b.Num("PlayerIdleThirstMultiplier", "Soif quand on ne fait rien (×)", 1, 0, 100);
            b.Num("StaminaCostMultiplier", "Endurance dépensée par action (×)", 1, 0, 100, "Plus bas = on se fatigue moins.");
            b.Num("PlayerStaminaCostSprintMultiplier", "Endurance dépensée en courant (×)", 1, 0, 100);
            b.Num("PlayerStaminaRegenSpeedScale", "Vitesse de récupération de l'endurance (×)", 1, 0, 100);
            b.Num("StaminaStaticRegenRateMultiplier", "Récupération de l'endurance à l'arrêt (×)", 1, 0, 100);
            b.Num("StaminaMovingRegenRateMultiplier", "Récupération de l'endurance en marchant (×)", 1, 0, 100);
            b.Num("StaminaRegenerationTime", "Temps pour récupérer toute l'endurance (secondes)", 3.75, 0, 600);
            b.Num("StaminaExhaustionTime", "Temps d'épuisement quand l'endurance est vide (secondes)", 3.75, 0, 600);
            b.Num("PlayerHealthRegenSpeedScale", "Récupération de vie des joueurs (×)", 1, 0, 100, "Réglage d'origine du jeu, parfois sans effet.");
            b.Num("PlayerEncumbranceMultiplier", "Poids des objets portés (×)", 1, 0, 100, "Plus bas = on porte plus avant d'être surchargé.");
            b.Num("PlayerEncumbrancePenaltyMultiplier", "Gêne quand on est surchargé (×)", 1, 0, 100);
            b.Num("PlayerMovementSpeedScale", "Vitesse de déplacement des joueurs (×)", 1, 0.1, 10, "Réglage d'origine du jeu, parfois sans effet.");
            b.Num("PlayerSprintSpeedScale", "Vitesse de course des joueurs (×)", 1, 0.1, 10, "Réglage d'origine du jeu, parfois sans effet.");
            b.Num("PlayerCorruptionGainMultiplier", "Corruption reçue par les joueurs (×)", 1, 0, 100);
            b.Num("PlayerCorruptionGainFromSorceryMultiplier", "Corruption reçue en pratiquant la sorcellerie (×)", 1, 0, 100);
            b.Num("ThrallCorruptionRemovalMultiplier", "Vitesse à laquelle les danseurs enlèvent la corruption (×)", 1, 0, 100);
            b.Bool("EverybodyCanLootCorpse", "Tout le monde peut fouiller le cadavre d'un joueur", true, "Éteint : seul le joueur mort récupère ses affaires.");
            b.Int("PlayerCorpseLifeTime", "Durée d'un cadavre de joueur (secondes)", 1800, 0, 604800, "1800 = 30 minutes.");
            b.Int("NPCCorpseLifeTime", "Durée d'un cadavre de PNJ ou d'animal (secondes)", 600, 0, 604800);
            b.Int("CorpsesPerPlayer", "Cadavres gardés par joueur au maximum", 10, 0, 1000);
            b.Int("OfflinePlayersUnconsciousBodiesHours", "Le corps endormi d'un joueur absent reste (heures)", 168, 0, 100000, "168 = 7 jours. Ne compte que si les personnages restent dans le monde.");

            // ------------------------------------------------------------------ Combat et PNJ
            b.Cat("Combat et PNJ");
            b.Num("PlayerDamageMultiplier", "Dégâts des joueurs (×)", 1, 0, 1000);
            b.Num("PlayerDamageTakenMultiplier", "Dégâts reçus par les joueurs (×)", 1, 0, 1000, "Plus bas = les joueurs encaissent mieux.");
            b.Num("NPCDamageMultiplier", "Dégâts des PNJ et des monstres (×)", 1, 0, 1000);
            b.Num("NPCDamageTakenMultiplier", "Dégâts reçus par les PNJ et les monstres (×)", 1, 0, 1000);
            b.Num("NPCHealthMultiplier", "Vie des PNJ et des monstres (×)", 1, 0, 1000, "Réglage d'origine du jeu, parfois sans effet.");
            b.Num("NPCRespawnMultiplier", "Délai de réapparition des PNJ (×)", 1, 0, 1000, "Certains PNJ n'en tiennent pas compte.");
            b.Num("NPCMaxSpawnCapMultiplier", "Nombre de PNJ présents en même temps (×)", 1, 0, 100, "Plus haut = monde plus peuplé, serveur plus chargé.");
            b.Int("MaxAggroRange", "Distance maximum à laquelle les ennemis attaquent", 9000, 0, 100000, "En centimètres.");
            b.Num("FriendlyFireDamageMultiplier", "Dégâts entre membres du même clan (×)", 0.25, 0, 100, "0 = on ne peut pas blesser ses alliés.");
            b.Num("PlayerKnockbackMultiplier", "Recul subi par les joueurs (×)", 1, 0, 100);
            b.Num("NPCKnockbackMultiplier", "Recul subi par les PNJ (×)", 1, 0, 100);
            b.Num("ConciousnessDamageMultiplier", "Dégâts d'assommage (×)", 1, 0, 100, "Plus haut = on assomme les futurs serviteurs plus vite.");
            b.Int("UnconsciousTimeSeconds", "Durée pendant laquelle un PNJ reste assommé (secondes)", 1800, 0, 86400);
            b.Num("PvPMountEnduranceDamageMultiplier", "Dégâts à l'endurance des montures en PvP (×)", 1, 0, 100);
            b.Bool("EnableTargetLock", "Verrouillage de cible autorisé", true);
            b.Bool("EnableFatalities", "Mises à mort (coups de grâce) sur les PNJ humains", true);
            b.Int("HealthbarVisibilityDistance", "Distance d'affichage des barres de vie", 15000, 0, 1000000, "En centimètres.");
            b.Bool("DogsOfTheDesertSpawnWithDogs", "Les Chiens du désert apparaissent avec des loups", false);

            // ------------------------------------------------------------------ Jour et nuit
            b.Cat("Jour et nuit");
            b.Num("DayTimeSpeedScale", "Vitesse du jour (×)", 1, 0.01, 100, "De 7 h à 17 h en jeu. Plus bas = jour plus long.");
            b.Num("DawnDuskSpeedScale", "Vitesse de l'aube et du crépuscule (×)", 1, 0.01, 100, "De 5 h à 7 h et de 17 h à 19 h en jeu.");
            b.Bool("UseClientCatchUpTime", "Les nouveaux personnages commencent à une heure choisie", true, "Ils restent à cette heure jusqu'à ce que le serveur les rattrape.");
            b.Num("ClientCatchUpTime", "Heure de départ des nouveaux personnages", 14, 0, 24, "En heures de jeu : 14 = début d'après-midi.");

            // ------------------------------------------------------------------ PvP et raids
            b.Cat("PvP et raids");
            b.Choice("CombatModeModifier", "Type de PvP", "0", "PvE-Conflit : on se bat entre joueurs mais les bases ne se détruisent qu'aux heures prévues. Demande le PvP allumé.", "0|Normal", "1|PvE-Conflit");
            b.Bool("bCanBeDamaged", "Les joueurs peuvent être blessés", true);
            b.Bool("CanDamagePlayerOwnedStructures", "On peut détruire les bâtiments des autres joueurs", false, "Demande le PvP allumé.");
            b.Bool("DynamicBuildingDamage", "Bâtiments destructibles seulement quand leur propriétaire est en ligne", false, "Et encore un moment après sa déconnexion (réglage suivant).");
            b.Int("DynamicBuildingDamagePeriod", "Bâtiments encore destructibles après la déconnexion (secondes)", 1800, 0, 604800);
            b.Bool("NoOwnership", "Plus de propriété : tout le monde utilise et démonte tout", false, "Demande un redémarrage.");
            b.Bool("ContainersIgnoreOwnership", "Tous les coffres sont ouverts aux autres joueurs", true, "Les coffres qui se verrouillent peuvent quand même être fermés à clé.");
            b.Bool("RestrictPVPTime", "PvP seulement aux jours et heures choisis", false, "Les jours et heures se règlent juste en dessous.");
            b.Bool("RestrictPVPBuildingDamageTime", "Dégâts aux bâtiments seulement aux jours et heures choisis", false, "Les jours et heures se règlent plus bas.");
            b.Bool("DisableBuildingDuringTimeRestrictedPVP", "Interdit de construire pendant les heures de raid", false);
            string[] days = { "Monday|lundi", "Tuesday|mardi", "Wednesday|mercredi", "Thursday|jeudi", "Friday|vendredi", "Saturday|samedi", "Sunday|dimanche" };
            foreach (string d in days)
            {
                string en = d.Substring(0, d.IndexOf('|')), fr = d.Substring(d.IndexOf('|') + 1);
                b.Bool("PVPEnabled" + en, "PvP autorisé le " + fr, false);
                b.Int("PVPTime" + en + "Start", "PvP le " + fr + " : heure de début", 0, 0, 2359, "Quatre chiffres : 1800 = 18 h 00.");
                b.Int("PVPTime" + en + "End", "PvP le " + fr + " : heure de fin", 0, 0, 2359, "Quatre chiffres : 2230 = 22 h 30.");
            }
            foreach (string d in days)
            {
                string en = d.Substring(0, d.IndexOf('|')), fr = d.Substring(d.IndexOf('|') + 1);
                b.Bool("PVPBuildingDamageEnabled" + en, "Dégâts aux bâtiments autorisés le " + fr, false);
                b.Int("PVPBuildingDamageTime" + en + "Start", "Dégâts aux bâtiments le " + fr + " : heure de début", 0, 0, 2359, "Quatre chiffres : 1800 = 18 h 00.");
                b.Int("PVPBuildingDamageTime" + en + "End", "Dégâts aux bâtiments le " + fr + " : heure de fin", 0, 0, 2359, "Quatre chiffres : 2230 = 22 h 30.");
            }

            // ------------------------------------------------------------------ Bâtiments
            b.Cat("Bâtiments");
            b.Num("BuildingDamageMultiplier", "Dégâts reçus par les bâtiments (×)", 1, 0, 1000);
            b.Num("StructureDamageMultiplier", "Dégâts des défenses (pieux, pièges) (×)", 1, 0, 1000, "Réglage d'origine du jeu, parfois sans effet.");
            b.Num("StructureHealthMultiplier", "Solidité des bâtiments (×)", 1, 0, 1000, "Réglage d'origine du jeu, parfois sans effet.");
            b.Num("StabilityLossMultiplier", "Perte de stabilité des constructions (×)", 1, 0, 100, "0 = plus aucune limite de stabilité, on construit dans le vide.");
            b.Bool("BuildingValidationEnabled", "Supprimer au chargement les pièces qui ne tiennent pas", false, "Conseillé en PvP contre les bases flottantes.");
            b.Num("LandClaimRadiusMultiplier", "Taille du terrain réservé autour des constructions (×)", 1, 0, 100, "Bloque aussi la repousse des ressources et des PNJ. Demande un redémarrage.");
            b.Bool("DisableLandclaimNotifications", "Pas de message en entrant sur le terrain d'un autre", true);
            b.Bool("AllowBuildingAnywhere", "Construire même dans les lieux importants de la carte", false);
            b.Bool("CampsIgnoreLandclaim", "Les camps de PNJ réapparaissent même sur un terrain réservé", true);
            b.Bool("BuildingPickupEnabled", "On peut reprendre une pièce déjà posée", true);
            b.Num("BuildingDecayTimeMultiplier", "Temps avant le délabrement des bâtiments (×)", 1, 0, 1000, "Plus haut = les bâtiments tiennent plus longtemps sans leur propriétaire.");
            b.Int("BuildingDecayTimePerScore", "Temps de délabrement gagné par pièce posée (secondes)", 5400, 0, 10000000, "Plus un bâtiment est gros, plus il tient longtemps.");
            b.Int("MaxBuildingDecayTime", "Temps de délabrement maximum (secondes)", 1296000, 0, 100000000, "1296000 = 15 jours.");
            b.Int("MaxDecayTimeToAutoDemolish", "Temps maximum avant la destruction d'une ruine (secondes)", 604800, 0, 100000000, "604800 = 7 jours.");
            b.Num("DecayCleanupTimeMultiplier", "Temps de destruction d'un bâtiment abandonné (×)", 2, 0, 1000);
            b.Bool("DecayShowBuildingScore", "Afficher le score du bâtiment avec le marteau de réparation", false);
            b.Num("AltarModuleActiveTimeMultiplier", "Durée des défenses des sanctuaires telluriques (×)", 1, 0, 100, "Palissades et volets de l'île de Siptah.");
            b.Choice("BuildingReplicationDistance", "Distance d'affichage des constructions", "0", "Plus loin = plus beau mais plus lourd. Demande un redémarrage.", "0|Normale", "1|Lointaine", "2|Cinématique (pour les captures)");

            // ------------------------------------------------------------------ Serviteurs et familiers
            b.Cat("Serviteurs et familiers");
            b.Num("ThrallDamageToNPCsMultiplier", "Dégâts des serviteurs sur les PNJ (×)", 0.5, 0, 1000);
            b.Num("ThrallDamageToPlayersMultiplier", "Dégâts des serviteurs sur les joueurs (×)", 0.5, 0, 1000);
            b.Num("MinionDamageMultiplier", "Dégâts des serviteurs et familiers (×)", 1, 0, 1000, "Réglage d'origine du jeu, parfois sans effet.");
            b.Num("MinionDamageTakenMultiplier", "Dégâts reçus par les serviteurs et familiers (×)", 1, 0, 1000, "Réglage d'origine du jeu, parfois sans effet.");
            b.Bool("EnableFollowerDbno", "Serviteurs et familiers à terre mais pas morts (on peut les relever)", true, "Au troisième K.-O. rapproché, ils meurent pour de bon.");
            b.Bool("UseMinionPopulationLimit", "Limiter le nombre de serviteurs et familiers par clan", false);
            b.Int("MinionPopulationBaseValue", "Serviteurs et familiers pour un joueur seul", 50, 0, 100000, "Ne compte que si la limite est allumée.");
            b.Int("MinionPopulationPerPlayer", "Serviteurs et familiers en plus par membre du clan", 5, 0, 100000);
            b.Int("MinionOverpopulationAllowed", "Dépassement toléré de la limite", 10, 0, 100000);
            b.Int("MinionOverpopulationCleanup", "Suppression des serviteurs en trop toutes les (minutes)", 60, 1, 100000);
            b.Int("ThrallDecayTime", "Un serviteur disparaît si son maître ne joue plus depuis (secondes)", 1296000, 0, 100000000, "1296000 = 15 jours. Ne compte que si la disparition est allumée.");
            b.Num("FeedBoxRangeMultiplier", "Portée des mangeoires (×)", 1, 0, 100);
            b.Bool("AmbientLifeEnabled", "Les serviteurs vivent leur vie dans la base (mangent, dorment, discutent)", true, "Demande un redémarrage.");
            b.Bool("EnableFollowerRescueOnLandClaimOnly", "Rappeler un serviteur seulement depuis son propre terrain", true);
            b.Bool("EnableFollowerRescueInBuildExclusionZone", "Rappeler un serviteur dans les zones où on ne peut pas construire", false);
            b.Int("FollowerRescueCooldown", "Attente entre deux rappels de serviteur (secondes)", 3600, 0, 604800, "Partagée par tout le clan.");
            b.Int("DamageCooldownBeforeRescue", "Pas de rappel après avoir pris des dégâts pendant (secondes)", 600, 0, 86400);

            // ------------------------------------------------------------------ Purge, avatars et événements
            b.Cat("Purge, avatars et événements");
            b.Bool("EnablePurge", "Purge (attaques de PNJ contre les bases)", true);
            b.Int("PurgePreparationTime", "Délai entre l'annonce de la purge et l'attaque (minutes)", 10, 0, 1440);
            b.Int("PurgeDuration", "Durée maximum d'une purge (minutes)", 30, 0, 1440, "Elle finit plus tôt si toutes les vagues sont battues.");
            b.Int("MinPurgeOnlinePlayers", "Joueurs en ligne au minimum pour une purge", 0, 0, 1000);
            b.Bool("AllowBuilding", "Construire pendant une purge", true);
            b.Bool("EnableSandStorm", "Tempêtes de sable", true);
            b.Bool("EventSystemEnabled", "Événements du monde", true);
            b.Bool("AvatarsDisabled", "Interdire l'invocation des avatars des dieux", false);
            b.Int("AvatarLifetime", "Durée de vie d'un avatar (secondes)", 600, 0, 86400);
            b.Int("AvatarSummonTime", "Temps d'invocation d'un avatar (secondes)", 60, 0, 86400);
            b.Num("AvatarDomeDurationMultiplier", "Durée des dômes de protection contre les avatars (×)", 1, 0, 100);
            b.Num("AvatarDomeDamageMultiplier", "Dégâts des dômes sur les avatars (×)", 1, 0, 100);
            b.Bool("RestrictAvatarSummoningTime", "Avatars seulement aux heures choisies", false);
            b.Int("AvatarSummoningTimeWeekdayStart", "Avatars en semaine : heure de début", 0, 0, 2359, "Quatre chiffres : 1800 = 18 h 00.");
            b.Int("AvatarSummoningTimeWeekdayEnd", "Avatars en semaine : heure de fin", 0, 0, 2359);
            b.Int("AvatarSummoningTimeWeekendStart", "Avatars le week-end : heure de début", 0, 0, 2359);
            b.Int("AvatarSummoningTimeWeekendEnd", "Avatars le week-end : heure de fin", 0, 0, 2359);
            b.Bool("StormEnabled", "Maelström de l'île de Siptah", true);
            b.Num("StormCooldown", "Temps entre deux maelströms (minutes)", 105, 0, 100000);
            b.Num("StormDuration", "Durée d'un maelström (minutes)", 15, 0, 100000);
            b.Num("StormAccumulationTime", "Montée en puissance du maelström (minutes)", 1, 0, 1000);
            b.Num("StormDissipationTime", "Temps pour que le maelström se dissipe (minutes)", 1, 0, 1000);
            b.Int("StormMinimumOnlinePlayers", "Joueurs en ligne au minimum pour un maelström", 0, 0, 1000);
            b.Bool("StormMapBlocker", "Maelström affiché sur la carte", true);
            b.Bool("StormBuildingAllowed", "Construire dans la zone du maelström", true);
            b.Bool("StormBuildingDamageEnabled", "Le maelström abîme les bâtiments", false);
            b.Num("StormBuildingDamageMultiplier", "Dégâts du maelström sur les bâtiments (×)", 1, 0, 1000);
            b.Num("StormBuildingDamageRateMultiplier", "Fréquence des dégâts du maelström sur les bâtiments (×)", 1, 0, 1000);
            b.Int("MinimumStormDamageBuildingPieces", "Pièces au minimum pour qu'un bâtiment soit abîmé par le maelström", 0, 0, 100000);
            b.Num("StormEnduranceDrainMultiplier", "Endurance perdue à cheval dans le maelström (×)", 0, 0, 100);
            b.Bool("ElderThingsEnabled", "Créatures du maelström qui attaquent les joueurs", true);
            b.Num("ElderThingSpawnRate", "Fréquence d'apparition des créatures du maelström (×)", 1, 0, 100);
            b.Num("ElderThingsIdleLifespan", "Les créatures du maelström disparaissent hors combat après (minutes)", 30, 0, 10000);
            b.Int("MaxAmbushElderThings", "Créatures du maelström sur les joueurs au maximum", 200, 0, 10000);
            b.Bool("SiegeElderThingsEnabled", "Créatures du maelström qui attaquent les bâtiments", false);
            b.Int("MaxSiegeElderThings", "Créatures de siège au maximum", 5, 0, 1000);
            b.Int("MinimumBuildingSizeToBeSieged", "Taille d'un bâtiment pour être assiégé (pièces)", 41, 0, 100000);
            b.Num("SiegeElderThingRespawnRate", "Fréquence de réapparition des créatures de siège (×)", 1, 0, 100);
            b.Num("ElderThingSiegeDamageMultiplier", "Dégâts des créatures du maelström sur les bâtiments (×)", 1, 0, 1000);
            b.Num("ElderThingSiegeBuildingSizeMultiplier", "Attirance des gros bâtiments pour les grandes créatures (×)", 1, 0, 100, "Plus haut = des bâtiments plus petits attirent les grandes créatures.");
            b.Bool("SiegeElderThingMapMarkers", "Créatures de siège marquées sur la carte", false);
            b.Int("SurgeDespawnTimer", "Une invocation (surge) non détruite disparaît après (minutes)", 90, 0, 100000);
            b.Num("SurgeSacrificeRequirementMultiplier", "Coût des invocations (surges) (×)", 1, 0, 100);
            b.Int("VaultRefreshTime", "Remise à zéro des caveaux de Siptah après (minutes)", 10, 0, 100000);
            b.Int("VaultRefreshDeviation", "Écart au hasard sur ce délai (minutes)", 2, 0, 100000);

            // ------------------------------------------------------------------ Serveur et chat
            b.Cat("Serveur et chat");
            b.Choice("serverRegion", "Région affichée dans la liste des serveurs", "0", null,
                "0|Europe", "1|Amérique du Nord", "2|Asie", "3|Australie", "4|Amérique du Sud", "5|Japon");
            b.Choice("ServerCommunity", "Style de communauté affiché dans la liste", "0", null,
                "0|Non précisé", "1|Puriste", "2|Détendu", "3|Hardcore", "4|Jeu de rôle", "5|Expérimental");
            b.Choice("MaxNudity", "Nudité maximale", "2", "Les joueurs ne peuvent pas dépasser ce niveau, même avec leur propre réglage.", "0|Aucune", "1|Partielle", "2|Complète");
            b.Choice("serverVoiceChat", "Chat vocal du jeu", "1", null, "1|Activé", "0|Coupé");
            b.Bool("ChatHasGlobal", "Canal de discussion global", true);
            b.Int("ChatLocalRadius", "Portée du chat local", 5000, 0, 1000000, "En centimètres : 5000 = 50 mètres.");
            b.Int("ChatMaxMessageLength", "Longueur maximum d'un message (caractères)", 512, 1, 10000);
            b.Bool("DisableChatFormatting", "Pas de mise en forme dans le chat", false);
            b.Bool("EnableClanMarkers", "Membres du clan visibles sur la carte", true);
            b.Bool("IsBattlEyeEnabled", "Protection anti-triche BattlEye", false, "Les joueurs doivent alors lancer le jeu avec BattlEye.");
            b.Bool("EnableWhitelist", "Seuls les joueurs de la liste blanche peuvent entrer", false, "La liste se remplit par la console à distance (whitelistplayer).");
            b.Bool("AllowFamilySharedAccount", "Comptes en partage familial Steam autorisés", true);
            b.Int("MaxAllowedPing", "Ping maximum autorisé (ms)", 0, 0, 10000, "0 = pas de limite.");
            b.Int("KickAFKTime", "Expulser un joueur inactif après (secondes)", 2700, 0, 604800, "2700 = 45 minutes.");
            b.Int("KickAFKPercentage", "N'expulser les inactifs que si le serveur est rempli à (%)", 80, 0, 100);
            b.Bool("EnableLoginQueue", "File d'attente quand le serveur est plein", true);
            b.Int("DisconnectionGraceTime", "Place gardée après une déconnexion (secondes)", 180, 0, 86400, "Le joueur retrouve sa place sans refaire la file d'attente.");
            b.Bool("IsLoadErrorsFatal", "Arrêter le serveur si la sauvegarde se charge mal", false);
            b.Bool("RegionAllowWesternEurope", "Accepter les joueurs d'Europe de l'Ouest", true, "D'après le pays de leur adresse IP.");
            b.Bool("RegionAllowCentralEurope", "Accepter les joueurs d'Europe centrale", true);
            b.Bool("RegionAllowEasternEurope", "Accepter les joueurs d'Europe de l'Est", true);
            b.Bool("RegionAllowNorthAmerica", "Accepter les joueurs d'Amérique du Nord", true);
            b.Bool("RegionAllowSouthAmerica", "Accepter les joueurs d'Amérique du Sud", true);
            b.Bool("RegionAllowAsia", "Accepter les joueurs d'Asie", true);
            b.Bool("RegionAllowOceania", "Accepter les joueurs d'Océanie", true);
            b.Bool("RegionAllowAfrica", "Accepter les joueurs d'Afrique", true);
            b.Text("RegionBlockList", "Pays refusés (codes à deux lettres)", "", "Codes ISO des pays, ex. US.");
            b.In("engine", "Regions");
            b.Text("ExcludedRegions", "Partie de la carte à ne pas charger", "", "Écris IsleOfSiptah pour retirer l'île de Siptah : le serveur prend moins de mémoire. Vide = toute la carte.");
        }
    }
}
