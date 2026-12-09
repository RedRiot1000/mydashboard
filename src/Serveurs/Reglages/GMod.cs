namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // Garry's Mod : convars écrites dans garrysmod\cfg\server.cfg (les sbox_* concernent le mode Sandbox et ses dérivés).
        static void Game_gmod(SetBuilder b)
        {
            b.DeclareFile("cfg", "cfg", "garrysmod\\cfg\\server.cfg");

            // ------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.Old("gamemode");
            b.Old("collection");
            b.Old("authkey");
            b.In("cfg");
            b.Int("sbox_maxprops", "Objets (props) par joueur au maximum", 500, 0, 100000);
            b.Bool("sbox_noclip", "Les joueurs peuvent voler à travers les murs (noclip)", true);
            b.Bool("sbox_godmode", "Tous les joueurs sont invincibles", false);
            b.Bool("sbox_playershurtplayers", "Les joueurs peuvent se blesser entre eux", true);
            b.Bool("sbox_weapons", "Armes de Half-Life 2 données à chaque apparition", false);
            b.Bool("sv_allowcslua", "Les joueurs peuvent lancer leurs propres scripts Lua", false, "À laisser éteint : ça permet de tricher.");
            b.Bool("mp_falldamage", "Dégâts de chute réalistes", false, "Éteint : une chute fait toujours 10 dégâts.");
            b.Int("sv_gravity", "Gravité", 600, -10000, 10000, "600 = normal ; plus bas = on saute plus haut.");
            b.Bool("sv_alltalk", "Tout le monde s'entend au micro (sans équipes)", false);
            b.Int("mp_timelimit", "Durée d'une carte (minutes)", 0, 0, 10000, "0 = pas de limite. Respecté seulement par certains modes de jeu.");

            // ------------------------------------------------------------ Limites par joueur
            b.Cat("Limites par joueur");
            b.Int("sbox_maxragdolls", "Poupées de chiffon (ragdolls)", 10, 0, 10000);
            b.Int("sbox_maxnpcs", "PNJ", 5, 0, 10000);
            b.Int("sbox_maxvehicles", "Véhicules", 5, 0, 10000);
            b.Int("sbox_maxsents", "Entités (objets scriptés)", 50, 0, 10000);
            b.Int("sbox_maxeffects", "Effets", 200, 0, 10000);
            b.Int("sbox_maxballoons", "Ballons", 50, 0, 10000);
            b.Int("sbox_maxdynamite", "Dynamites", 10, 0, 10000);
            b.Int("sbox_maxlamps", "Lampes", 5, 0, 10000);
            b.Int("sbox_maxlights", "Lumières", 10, 0, 10000);
            b.Int("sbox_maxwheels", "Roues", 25, 0, 10000);
            b.Int("sbox_maxthrusters", "Propulseurs", 50, 0, 10000);
            b.Int("sbox_maxhoverballs", "Boules de lévitation", 15, 0, 10000);
            b.Int("sbox_maxbuttons", "Boutons", 25, 0, 10000);
            b.Int("sbox_maxemitters", "Émetteurs", 5, 0, 10000);
            b.Int("sbox_maxcameras", "Caméras", 10, 0, 10000);
            b.Int("sbox_maxconstraints", "Liaisons (soudures, axes…)", 2000, 0, 100000);
            b.Int("sbox_maxropeconstraints", "Cordes", 1000, 0, 100000);

            // ------------------------------------------------------------ Bac à sable
            b.Cat("Bac à sable");
            b.Text("sbox_persist", "Objets permanents (nom de la sauvegarde)", "", "Rempli : l'option « Rendre permanent » garde les objets d'une partie à l'autre.");
            b.Bool("sbox_bonemanip_player", "On peut déformer les joueurs (os)", false);
            b.Bool("sbox_bonemanip_npc", "On peut déformer les PNJ (os)", false);
            b.Bool("sbox_bonemanip_misc", "On peut déformer les autres objets (os)", false);
            b.Bool("physgun_limited", "Le pistolet physique ne prend pas certains objets de la carte", false);
            b.Int("physgun_maxrange", "Portée du pistolet physique", 4096, 0, 100000);
            b.Bool("sv_playerpickupallowed", "Ramasser des objets avec la touche Utiliser", true);
            b.Num("phys_timescale", "Vitesse de la physique (×)", 1, 0, 10);
            b.Int("g_ragdoll_maxcount", "Cadavres (ragdolls) affichés en même temps", 32, 0, 1000);
            b.Bool("ai_serverragdolls", "Les cadavres sont solides (gérés par le serveur)", false);

            // ------------------------------------------------------------ Joueurs et armes
            b.Cat("Joueurs et armes");
            b.Int("gmod_maxammo", "Munitions portées au maximum (par type)", 9999, 0, 100000, "0 = limite normale de chaque munition.");
            b.Bool("gmod_suit", "Énergie de la combinaison HEV (sprint et lampe limités)", false);
            b.Bool("mp_flashlight", "Lampe torche autorisée", false, "Certains modes de jeu l'autorisent d'eux-mêmes.");
            b.Bool("mp_footsteps", "Bruits de pas", true);
            b.Bool("mp_weaponstay", "On ne peut pas reprendre une arme qu'on a déjà", false);
            b.Bool("mp_weaponrespawn", "Les armes et objets de la carte réapparaissent", false);
            b.Int("sv_hl2mp_weapon_respawn_time", "Réapparition des armes de la carte (secondes)", 20, 0, 3600);
            b.Int("sv_hl2mp_item_respawn_time", "Réapparition des objets de la carte (secondes)", 30, 0, 3600);
            b.Bool("mp_show_voice_icons", "Icône au-dessus de ceux qui parlent", true);

            // ------------------------------------------------------------ PNJ
            b.Cat("PNJ");
            b.Bool("ai_disabled", "PNJ figés (intelligence coupée)", false);
            b.Bool("ai_ignoreplayers", "Les PNJ ignorent les joueurs", false);
            b.Choice("skill", "Difficulté des PNJ", "2", null, "1|Facile", "2|Normale", "3|Difficile");
            b.Bool("gmod_sneak_attack", "Tir dans la tête d'un PNJ qui ne vous a pas vu = mort", true);

            // ------------------------------------------------------------ Mouvements
            b.Cat("Mouvements");
            b.Int("sv_noclipspeed", "Vitesse du vol noclip", 5, 1, 1000);
            b.Int("sv_noclipaccelerate", "Accélération du vol noclip", 5, 1, 1000);
            b.Num("sv_friction", "Adhérence au sol", 8, 0, 100);
            b.Num("sv_accelerate", "Accélération au sol", 10, 0, 1000);
            b.Num("sv_airaccelerate", "Contrôle en l'air", 10, 0, 10000, "Plus haut = on dirige mieux ses sauts.");
            b.Num("sv_stopspeed", "Vitesse d'arrêt", 10, 0, 1000);
            b.Int("sv_maxvelocity", "Vitesse maximum des objets", 3500, 0, 100000);
            b.Bool("sv_sticktoground", "Rester collé au sol dans les pentes", true);

            // ------------------------------------------------------------ Réseau et téléchargements
            b.Cat("Réseau et téléchargements");
            b.Text("sv_loadingurl", "Écran de chargement personnalisé (adresse)", "", "Page web affichée aux joueurs pendant qu'ils se connectent (http:// ou https://).");
            b.Text("sv_downloadurl", "Serveur de téléchargement rapide (FastDL)", "", "Adresse d'où les joueurs téléchargent les fichiers manquants.");
            b.Bool("sv_allowdownload", "Les joueurs téléchargent les fichiers depuis le serveur", true);
            b.Bool("sv_allowupload", "Les joueurs envoient leurs sprays et logos", true);
            b.Int("net_maxfilesize", "Taille max d'un fichier envoyé (Mo)", 16, 0, 64);
            b.Int("sv_kickerrornum", "Expulser un joueur après N erreurs Lua", 0, 0, 10000, "0 = jamais.");
            b.Int("sv_timeout", "Déconnexion d'un joueur qui ne répond plus (secondes)", 180, 5, 3600);
            b.Int("sv_minrate", "Débit minimum par joueur (octets/s)", 3500, 0, 1000000, "0 = sans limite.");
            b.Int("sv_maxrate", "Débit maximum par joueur (octets/s)", 0, 0, 1000000, "0 = sans limite.");
            b.Int("sv_minupdaterate", "Mises à jour par seconde au minimum", 10, 1, 1000);
            b.Int("sv_maxupdaterate", "Mises à jour par seconde au maximum", 66, 1, 1000);
            b.Int("sv_mincmdrate", "Commandes par seconde au minimum", 10, 0, 1000);
            b.Int("sv_maxcmdrate", "Commandes par seconde au maximum", 66, 1, 1000);

            // ------------------------------------------------------------ Serveur
            b.Cat("Serveur");
            b.Choice("sv_region", "Région affichée dans la liste des serveurs", "-1", null,
                "-1|Non précisée", "0|Est des États-Unis", "1|Ouest des États-Unis", "2|Amérique du Sud", "3|Europe", "4|Asie", "5|Australie", "6|Moyen-Orient", "7|Afrique", "255|Monde entier");
            b.Text("sv_location", "Pays affiché (code à deux lettres)", "", "Ex. fr pour la France.");
            b.Bool("hide_server", "Caché de la liste publique des serveurs", false);
            b.Bool("sv_lan", "Serveur réservé au réseau local", false, "Allumé : les amis par Internet ne peuvent plus entrer.");
            b.Int("sv_visiblemaxplayers", "Places affichées dans la liste des serveurs", -1, -1, 128, "-1 = le vrai nombre.");
            b.Text("sv_steamgroup", "Groupe Steam du serveur (numéro)", "", null);
            b.Bool("sv_voiceenable", "Chat vocal", true);
            b.Bool("sv_cheats", "Triches autorisées (sv_cheats)", false);
            b.Bool("sv_hibernate_think", "Le serveur continue de tourner quand il est vide", false, "Utile pour certains addons ; consomme plus.");
            b.Bool("sv_turbophysics", "Physique allégée (plus rapide, moins précise)", false);
            b.Int("mp_mapcycle_empty_timeout_seconds", "Changer de carte si vide depuis (secondes)", 0, 0, 100000, "0 = jamais.");
            b.Bool("sv_logbans", "Noter les bannissements dans les journaux", false);
        }
    }
}
