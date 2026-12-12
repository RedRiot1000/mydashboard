using System;
using System.Collections.Generic;
using System.Linq;

namespace MyDashboard.ServeursApp
{
    /// <summary>Une commande de console connue : modèle (les &lt;…&gt; sont à remplir), explication, et libellé si c'est un bouton rapide.</summary>
    public class CmdDef
    {
        public string Cmd, Desc, Quick;
        public CmdDef(string cmd, string desc, string quick = null) { Cmd = cmd; Desc = desc; Quick = quick; }
        /// <summary>Le modèle a des trous à remplir (&lt;joueur&gt;…) : on le met dans la case au lieu de l'envoyer.</summary>
        public bool NeedsInput { get { return Cmd.IndexOf('<') >= 0; } }
    }

    /// <summary>Commandes de console par jeu (boutons rapides + propositions pendant la frappe).</summary>
    public static class Commands
    {
        static CmdDef C(string cmd, string desc, string quick = null) { return new CmdDef(cmd, desc, quick); }

        static readonly Dictionary<string, CmdDef[]> all = new Dictionary<string, CmdDef[]>
        {
            { "rust", new[] {
                C("server.save", "Sauvegarder le monde maintenant", "Sauvegarder"),
                C("status", "Joueurs connectés, avec leur SteamID et leur ping", "Joueurs"),
                C("env.time 12", "Mettre le soleil (midi)", "Jour"),
                C("env.time 0", "Mettre la nuit (minuit)", "Nuit"),
                C("weather.load Clear", "Ciel dégagé", "Beau temps"),
                C("weather.load Storm", "Tempête"),
                C("weather.load RainHeavy", "Grosse pluie"),
                C("say <message>", "Message à tous les joueurs"),
                C("kick <joueur> <raison>", "Expulser un joueur", "Expulser…"),
                C("ban <joueur> <raison>", "Bannir un joueur"),
                C("unban <steamid>", "Lever un bannissement"),
                C("banlist", "Liste des bannis"),
                C("ownerid <steamid> <nom>", "Donner les droits d'admin à un joueur"),
                C("moderatorid <steamid> <nom>", "Donner les droits de modérateur"),
                C("removeowner <steamid>", "Retirer les droits d'admin"),
                C("inventory.giveto <joueur> <objet> <quantité>", "Donner un objet (ex. rifle.ak, wood, scrap)", "Donner…"),
                C("teleport <joueur> <joueur cible>", "Téléporter un joueur vers un autre"),
                C("server.writecfg", "Écrire les réglages actuels dans server.cfg"),
                C("restart <secondes> <raison>", "Redémarrage du jeu avec compte à rebours affiché aux joueurs"),
                C("oxide.reload *", "Recharger tous les plugins Oxide"),
                C("oxide.load <plugin>", "Charger un plugin Oxide"),
                C("oxide.unload <plugin>", "Décharger un plugin Oxide"),
                C("oxide.plugins", "Plugins Oxide chargés"),
                C("server.fps", "Images par seconde du serveur"),
                C("global.perf 1", "Afficher les performances") } },
            { "zomboid", new[] {
                C("save", "Sauvegarder le monde maintenant", "Sauvegarder"),
                C("players", "Joueurs connectés", "Joueurs"),
                C("servermsg \"<message>\"", "Message à tous les joueurs"),
                C("startrain", "Faire pleuvoir", "Pluie"),
                C("stoprain", "Arrêter la pluie", "Plus de pluie"),
                C("startstorm", "Lancer un orage"),
                C("stopweather", "Arrêter la météo en cours", "Beau temps"),
                C("chopper", "Faire passer l'hélicoptère (attire les zombies)"),
                C("gunshot", "Faire un coup de feu au hasard (attire les zombies)"),
                C("createhorde <nombre> \"<joueur>\"", "Faire apparaître une horde près d'un joueur"),
                C("additem \"<joueur>\" Base.<objet> <quantité>", "Donner un objet (ex. Base.Axe)", "Donner…"),
                C("addxp \"<joueur>\" <compétence>=<points>", "Donner de l'expérience (ex. Carpentry=500)"),
                C("addvehicle \"<véhicule>\" \"<joueur>\"", "Faire apparaître un véhicule près d'un joueur (ex. Base.PickUpTruck)"),
                C("teleport \"<joueur>\" \"<joueur cible>\"", "Téléporter un joueur vers un autre"),
                C("setaccesslevel \"<joueur>\" admin", "Passer un joueur admin (admin, moderator, none)"),
                C("kickuser \"<joueur>\"", "Expulser un joueur", "Expulser…"),
                C("banuser \"<joueur>\"", "Bannir un joueur"),
                C("unbanuser \"<joueur>\"", "Lever un bannissement"),
                C("godmod \"<joueur>\" -true", "Rendre un joueur invincible (-false pour arrêter)"),
                C("reloadoptions", "Relire servertest.ini sans redémarrer"),
                C("showoptions", "Afficher les réglages du serveur"),
                C("checkModsNeedUpdate", "Vérifier si des mods du Workshop ont été mis à jour"),
                C("quit", "Sauvegarder et arrêter le serveur") } },
            { "palworld", new[] {
                C("Save", "Sauvegarder le monde maintenant", "Sauvegarder"),
                C("ShowPlayers", "Joueurs connectés", "Joueurs"),
                C("Info", "Version du serveur", "Version"),
                C("Broadcast <message_sans_espaces>", "Message à tous (les espaces deviennent des _)"),
                C("KickPlayer <steamid>", "Expulser un joueur (SteamID ou id du joueur)", "Expulser…"),
                C("BanPlayer <steamid>", "Bannir un joueur"),
                C("UnBanPlayer <steamid>", "Lever un bannissement"),
                C("Shutdown <secondes> <message>", "Arrêt du serveur avec compte à rebours"),
                C("DoExit", "Arrêter le serveur tout de suite (sans sauvegarder)") } },
            { "ark", new[] {
                C("SaveWorld", "Sauvegarder le monde maintenant", "Sauvegarder"),
                C("ListPlayers", "Joueurs connectés", "Joueurs"),
                C("SetTimeOfDay 12:00", "Mettre midi", "Jour"),
                C("SetTimeOfDay 00:00", "Mettre minuit", "Nuit"),
                C("ServerChat <message>", "Message dans le chat"),
                C("Broadcast <message>", "Message en grand au milieu de l'écran"),
                C("GetChat", "Derniers messages du chat"),
                C("KickPlayer <steamid>", "Expulser un joueur", "Expulser…"),
                C("BanPlayer <steamid>", "Bannir un joueur"),
                C("UnbanPlayer <steamid>", "Lever un bannissement"),
                C("AllowPlayerToJoinNoCheck <steamid>", "Ajouter à la liste blanche"),
                C("DisallowPlayerToJoinNoCheck <steamid>", "Retirer de la liste blanche"),
                C("GiveItemToPlayer <id du joueur> <chemin de l'objet> <quantité> <qualité> false", "Donner un objet", "Donner…"),
                C("GiveExpToPlayer <id du joueur> <points> false false", "Donner de l'expérience"),
                C("DestroyWildDinos", "Faire disparaître toutes les créatures sauvages (elles réapparaissent)"),
                C("SetMessageOfTheDay <message>", "Changer le message d'accueil"),
                C("DoExit", "Arrêter le serveur") } },
            { "arkse", new[] {
                C("SaveWorld", "Sauvegarder le monde maintenant", "Sauvegarder"),
                C("ListPlayers", "Joueurs connectés", "Joueurs"),
                C("SetTimeOfDay 12:00", "Mettre midi", "Jour"),
                C("SetTimeOfDay 00:00", "Mettre minuit", "Nuit"),
                C("ServerChat <message>", "Message dans le chat"),
                C("Broadcast <message>", "Message en grand au milieu de l'écran"),
                C("GetChat", "Derniers messages du chat"),
                C("KickPlayer <steamid>", "Expulser un joueur", "Expulser…"),
                C("BanPlayer <steamid>", "Bannir un joueur"),
                C("UnbanPlayer <steamid>", "Lever un bannissement"),
                C("AllowPlayerToJoinNoCheck <steamid>", "Ajouter à la liste blanche"),
                C("DisallowPlayerToJoinNoCheck <steamid>", "Retirer de la liste blanche"),
                C("GiveItemToPlayer <id du joueur> <chemin de l'objet> <quantité> <qualité> false", "Donner un objet", "Donner…"),
                C("GiveExpToPlayer <id du joueur> <points> false false", "Donner de l'expérience"),
                C("DestroyWildDinos", "Faire disparaître toutes les créatures sauvages (elles réapparaissent)"),
                C("SetMessageOfTheDay <message>", "Changer le message d'accueil"),
                C("DoExit", "Arrêter le serveur") } },
            { "tf2", new[] {
                C("status", "Joueurs connectés et carte en cours", "Joueurs"),
                C("say <message>", "Message à tous les joueurs"),
                C("changelevel <carte>", "Changer de carte", "Carte…"),
                C("mp_restartgame 1", "Relancer la partie", "Relancer"),
                C("kickid <numéro> <raison>", "Expulser un joueur (numéro donné par status)"),
                C("banid 0 <numéro> kick", "Bannir pour de bon, puis writeid pour garder la liste"),
                C("removeid <STEAM_ID>", "Débannir, puis writeid"),
                C("writeid", "Enregistrer la liste des bannis"),
                C("exec server.cfg", "Relire la config sans redémarrer"),
                C("sm plugins list", "Plugins SourceMod chargés"),
                C("meta list", "Extensions Metamod chargées") } },
            { "css", new[] {
                C("status", "Joueurs connectés et carte en cours", "Joueurs"),
                C("say <message>", "Message à tous les joueurs"),
                C("changelevel <carte>", "Changer de carte", "Carte…"),
                C("mp_restartgame 1", "Relancer la partie", "Relancer"),
                C("kickid <numéro> <raison>", "Expulser un joueur (numéro donné par status)"),
                C("banid 0 <numéro> kick", "Bannir pour de bon, puis writeid pour garder la liste"),
                C("removeid <STEAM_ID>", "Débannir, puis writeid"),
                C("writeid", "Enregistrer la liste des bannis"),
                C("exec server.cfg", "Relire la config sans redémarrer"),
                C("sm plugins list", "Plugins SourceMod chargés"),
                C("meta list", "Extensions Metamod chargées") } },
            { "dods", new[] {
                C("status", "Joueurs connectés et carte en cours", "Joueurs"),
                C("say <message>", "Message à tous les joueurs"),
                C("changelevel <carte>", "Changer de carte", "Carte…"),
                C("mp_restartgame 1", "Relancer la partie", "Relancer"),
                C("kickid <numéro> <raison>", "Expulser un joueur (numéro donné par status)"),
                C("banid 0 <numéro> kick", "Bannir pour de bon, puis writeid pour garder la liste"),
                C("removeid <STEAM_ID>", "Débannir, puis writeid"),
                C("writeid", "Enregistrer la liste des bannis"),
                C("exec server.cfg", "Relire la config sans redémarrer"),
                C("sm plugins list", "Plugins SourceMod chargés"),
                C("meta list", "Extensions Metamod chargées") } },
            { "7dtd", new[] {
                C("saveworld", "Sauvegarder le monde maintenant", "Sauvegarder"),
                C("lp", "Joueurs connectés (listplayers)", "Joueurs"),
                C("gettime", "Jour et heure du monde", "Heure"),
                C("settime day", "Mettre le jour", "Jour"),
                C("settime night", "Mettre la nuit", "Nuit"),
                C("settime <jour> <heure> <minute>", "Aller à un jour et une heure précis"),
                C("say \"<message>\"", "Message à tous les joueurs"),
                C("kick <joueur> \"<raison>\"", "Expulser un joueur", "Expulser…"),
                C("ban add <joueur> <durée> <unité> \"<raison>\"", "Bannir (ex. 1 year)"),
                C("ban remove <steamid>", "Lever un bannissement"),
                C("ban list", "Liste des bannis"),
                C("admin add <joueur> 0", "Passer un joueur admin"),
                C("tele <joueur> <joueur cible>", "Téléporter un joueur vers un autre"),
                C("spawnairdrop", "Larguer une caisse de ravitaillement"),
                C("spawnscouts", "Faire venir des éclaireurs de horde"),
                C("killall", "Tuer tous les ennemis autour des joueurs"),
                C("mem", "Mémoire et performances du serveur"),
                C("shutdown", "Sauvegarder et arrêter") } },
            { "cs2", new[] {
                C("status", "Joueurs connectés et carte actuelle", "Joueurs"),
                C("mp_restartgame 1", "Recommencer la partie", "Recommencer"),
                C("mp_warmup_end", "Finir l'échauffement", "Fin d'échauffement"),
                C("mp_pause_match", "Mettre le match en pause", "Pause"),
                C("mp_unpause_match", "Reprendre le match", "Reprendre"),
                C("bot_add", "Ajouter un bot", "Ajouter un bot"),
                C("bot_kick", "Retirer tous les bots", "Retirer les bots"),
                C("changelevel <carte>", "Changer de carte (ex. de_mirage)", "Changer de carte…"),
                C("host_workshop_map <id>", "Jouer une carte du Workshop"),
                C("say <message>", "Message à tous les joueurs"),
                C("kick <joueur>", "Expulser un joueur"),
                C("banid 0 <userid>", "Bannir un joueur (numéro vu dans status)"),
                C("mp_swapteams", "Échanger les équipes"),
                C("mp_scrambleteams", "Mélanger les équipes"),
                C("exec <fichier>", "Exécuter un fichier .cfg") } },
            { "gmod", new[] {
                C("status", "Joueurs connectés et carte actuelle", "Joueurs"),
                C("changelevel <carte>", "Changer de carte (ex. gm_flatgrass)", "Changer de carte…"),
                C("gamemode <mode>", "Changer de mode de jeu (au prochain changement de carte)"),
                C("say <message>", "Message à tous les joueurs"),
                C("kick <joueur>", "Expulser un joueur", "Expulser…"),
                C("banid 0 <userid>", "Bannir un joueur (numéro vu dans status)"),
                C("writeid", "Enregistrer la liste des bannis"),
                C("sv_cheats 0", "Couper les triches"),
                C("lua_run <code>", "Exécuter du code Lua côté serveur") } },
            { "l4d2", new[] {
                C("status", "Joueurs connectés et carte actuelle", "Joueurs"),
                C("changelevel <carte>", "Changer de campagne (ex. c2m1_highway)", "Changer de carte…"),
                C("mp_gamemode <mode>", "Mode de jeu : coop, realism, versus, survival, scavenge (au prochain changement de carte)"),
                C("z_difficulty <niveau>", "Difficulté : Easy, Normal, Hard, Impossible"),
                C("say <message>", "Message à tous les joueurs"),
                C("kick <joueur>", "Expulser un joueur", "Expulser…"),
                C("banid 0 <userid>", "Bannir un joueur (numéro vu dans status)"),
                C("writeid", "Enregistrer la liste des bannis"),
                C("sv_cheats 0", "Couper les triches") } },
            { "terraria", new[] {
                C("save", "Sauvegarder le monde maintenant", "Sauvegarder"),
                C("playing", "Joueurs connectés (réponse dans le journal)", "Joueurs"),
                C("say <message>", "Message à tous les joueurs"),
                C("kick <joueur>", "Expulser un joueur", "Expulser…"),
                C("ban <joueur>", "Bannir un joueur (pour débannir : retire sa ligne de banlist.txt)"),
                C("password <mot de passe>", "Changer le mot de passe jusqu'au prochain démarrage"),
                C("motd <message>", "Changer le message d'accueil"),
                C("time", "Heure du monde", "Heure"),
                C("dawn", "Passer à l'aube", "Aube"),
                C("noon", "Passer à midi", "Midi"),
                C("dusk", "Passer au crépuscule", "Crépuscule"),
                C("midnight", "Passer à minuit", "Minuit"),
                C("settle", "Stabiliser tous les liquides"),
                C("version", "Version du serveur") } },
            { "tmodloader", new[] {
                C("save", "Sauvegarder le monde maintenant", "Sauvegarder"),
                C("playing", "Joueurs connectés (réponse dans le journal)", "Joueurs"),
                C("say <message>", "Message à tous les joueurs"),
                C("kick <joueur>", "Expulser un joueur", "Expulser…"),
                C("ban <joueur>", "Bannir un joueur (pour débannir : retire sa ligne de banlist.txt)"),
                C("password <mot de passe>", "Changer le mot de passe jusqu'au prochain démarrage"),
                C("motd <message>", "Changer le message d'accueil"),
                C("time", "Heure du monde", "Heure"),
                C("dawn", "Passer à l'aube", "Aube"),
                C("noon", "Passer à midi", "Midi"),
                C("dusk", "Passer au crépuscule", "Crépuscule"),
                C("midnight", "Passer à minuit", "Minuit"),
                C("settle", "Stabiliser tous les liquides"),
                C("version", "Version du serveur") } },
            { "dst", new[] {
                C("c_save()", "Sauvegarder le monde maintenant", "Sauvegarder"),
                C("c_listallplayers()", "Joueurs connectés (réponse dans le journal)", "Joueurs"),
                C("c_announce(\"message\")", "Message à tous les joueurs"),
                C("c_rollback(1)", "Revenir à la sauvegarde précédente (le chiffre = combien de sauvegardes en arrière)"),
                C("TheNet:Kick(\"KU_identifiant\")", "Expulser un joueur (son identifiant KU_ est dans la liste des joueurs)"),
                C("TheNet:Ban(\"KU_identifiant\")", "Bannir un joueur (pour débannir : retire sa ligne de blocklist.txt)"),
                C("c_regenerateworld()", "Recréer le monde : tout est perdu"),
                C("c_shutdown(true)", "Sauvegarder et arrêter") } },
            { "conan", new[] {
                C("listplayers", "Joueurs connectés", "Joueurs"),
                C("broadcast <message>", "Message à tous les joueurs"),
                C("listbans", "Liste des bannis"),
                C("kickplayer name <nom> <raison>", "Expulser un joueur"),
                C("banplayer name <nom> <raison>", "Bannir un joueur"),
                C("unbanplayer <identifiant>", "Débannir (identifiant de plateforme, visible dans listbans)"),
                C("whitelistplayer <identifiant>", "Ajouter à la liste blanche"),
                C("SetServerSetting <clé> <valeur>", "Changer un réglage sans redémarrer"),
                C("help", "Toutes les commandes") } },
            { "astroneer", new[] {
                C("DSSaveGame", "Sauvegarder la partie maintenant", "Sauvegarder"),
                C("DSListPlayers", "Joueurs connus du serveur", "Joueurs"),
                C("DSServerStatistics", "État du serveur : joueurs, partie en cours, images par seconde", "État"),
                C("DSListGames", "Parties enregistrées sur le serveur"),
                C("DSLoadGame <nom>", "Charger une autre partie (tous les joueurs rechargent)"),
                C("DSNewGame <nom>", "Commencer une nouvelle partie (l'ancienne reste enregistrée)"),
                C("DSSetPlayerCategoryForPlayerName \"<nom>\" Admin", "Rendre un joueur admin (Whitelisted, Blacklisted, Unlisted pour les autres rangs)"),
                C("DSSetDenyUnlisted true", "N'accepter que les joueurs en liste blanche (false pour rouvrir)"),
                C("DSKickPlayerGuid <identifiant>", "Expulser un joueur (identifiant donné par DSListPlayers)"),
                C("DSServerShutdown", "Arrêter le serveur") } },
            { "unturned", new[] {
                C("Save", "Sauvegarder maintenant", "Sauvegarder"),
                C("Players", "Joueurs connectés (réponse dans le journal)", "Joueurs"),
                C("Say <message>", "Message à tous les joueurs"),
                C("Kick <SteamID ou nom>/<raison>", "Expulser un joueur"),
                C("Ban <SteamID ou nom>/<raison>/<secondes>", "Bannir un joueur"),
                C("Unban <SteamID>", "Débannir"),
                C("Admin <SteamID ou nom>", "Rendre un joueur admin"),
                C("Unadmin <SteamID ou nom>", "Retirer les droits d'admin"),
                C("Permit <SteamID>/<nom>", "Autoriser un joueur (liste blanche)"),
                C("Day", "Passer au jour", "Jour"),
                C("Night", "Passer à la nuit", "Nuit"),
                C("Shutdown", "Sauvegarder et arrêter") } },
            { "soulmask", new[] {
                C("SaveWorld 0", "Sauvegarder le monde maintenant", "Sauvegarder"),
                C("lp", "Joueurs connectés", "Joueurs"),
                C("say <message>", "Message à tous les joueurs"),
                C("qi", "Code d'invitation du serveur", "Code"),
                C("fps", "Images par seconde du serveur"),
                C("BackupDatabase <nom>", "Faire une copie de secours du monde"),
                C("sl 1", "Bloquer les nouvelles connexions (sl 0 pour rouvrir)"),
                C("lc", "Lister les réglages de jeu en cours"),
                C("shutdown 60", "Sauvegarder et arrêter dans 60 secondes"),
                C("help", "Toutes les commandes") } },
            { "vrising", new[] {
                C("help", "Commandes disponibles", "Aide"),
                C("time", "Heure du serveur", "Heure"),
                C("announce <message>", "Message à tous les joueurs"),
                C("announcerestart <minutes>", "Annoncer un redémarrage dans N minutes") } },
            { "minecraft", new[] {
                C("save-all", "Sauvegarder le monde maintenant", "Sauvegarder"),
                C("list", "Joueurs connectés", "Joueurs"),
                C("time set day", "Mettre le jour", "Jour"),
                C("time set night", "Mettre la nuit", "Nuit"),
                C("weather clear", "Beau temps", "Beau temps"),
                C("weather rain", "Pluie"),
                C("weather thunder", "Orage"),
                C("tps", "Fluidité du serveur (Paper : 20 = parfait)", "Fluidité"),
                C("say <message>", "Message à tous les joueurs"),
                C("give <joueur> minecraft:<objet> <quantité>", "Donner un objet (ex. diamond 5)", "Donner…"),
                C("tp <joueur> <joueur cible>", "Téléporter un joueur vers un autre"),
                C("gamemode creative <joueur>", "Passer un joueur en créatif (survival pour revenir)"),
                C("op <joueur>", "Donner les droits d'admin"),
                C("deop <joueur>", "Retirer les droits d'admin"),
                C("kick <joueur> <raison>", "Expulser un joueur", "Expulser…"),
                C("ban <joueur> <raison>", "Bannir un joueur"),
                C("pardon <joueur>", "Lever un bannissement"),
                C("whitelist add <joueur>", "Ajouter à la liste blanche"),
                C("whitelist remove <joueur>", "Retirer de la liste blanche"),
                C("difficulty <peaceful|easy|normal|hard>", "Changer la difficulté"),
                C("gamerule keepInventory true", "Garder ses objets en mourant"),
                C("gamerule pvp false", "Couper le PvP (versions récentes)"),
                C("seed", "Graine du monde"),
                C("plugins", "Plugins chargés") } },
            { "factorio", new[] {
                C("/players online", "Joueurs connectés", "Joueurs"),
                C("/server-save", "Sauvegarder la partie maintenant", "Sauvegarder"),
                C("/evolution", "Évolution des ennemis", "Évolution"),
                C("/time", "Durée de la partie"),
                C("/version", "Version du jeu"),
                C("/seed", "Graine de la carte"),
                C("/admins", "Liste des admins"),
                C("/promote <joueur>", "Passer un joueur admin"),
                C("/demote <joueur>", "Retirer les droits d'admin"),
                C("/kick <joueur> <raison>", "Expulser un joueur", "Expulser…"),
                C("/ban <joueur> <raison>", "Bannir un joueur"),
                C("/unban <joueur>", "Lever un bannissement"),
                C("/whitelist add <joueur>", "Ajouter à la liste blanche"),
                C("/silent-command <lua>", "Commande Lua (désactive les succès de la partie)") } },
            { "test", new[] { C("save", "Sauvegarder", "Sauvegarder"), C("list", "Joueurs", "Joueurs") } },
        };

        public static CmdDef[] For(string game) { CmdDef[] l; return all.TryGetValue(game ?? "", out l) ? l : new CmdDef[0]; }

        /// <summary>Propositions pour ce qui est tapé : commandes connues puis historique, sans doublon.</summary>
        public static List<CmdDef> Suggest(ServerEntry e, string typed, int max)
        {
            var t = (typed ?? "").Trim();
            if (t.Length == 0) return new List<CmdDef>();
            var res = new List<CmdDef>();
            var known = For(e.Game);
            Func<string, bool> starts = c => c.StartsWith(t, StringComparison.OrdinalIgnoreCase) && !string.Equals(c, t, StringComparison.OrdinalIgnoreCase);
            foreach (var h in (e.CmdHistory ?? new List<string>()).AsEnumerable().Reverse())
                if (starts(h) && !res.Any(x => x.Cmd == h)) res.Add(new CmdDef(h, "déjà tapée"));
            foreach (var k in known)
                if ((starts(k.Cmd) || k.Desc.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0 && t.Length >= 3) && !res.Any(x => x.Cmd == k.Cmd)) res.Add(k);
            return res.Take(max).ToList();
        }

        /// <summary>Retient une commande envoyée (50 dernières, sans doublon consécutif).</summary>
        public static void Remember(ServerEntry e, string cmd)
        {
            lock (Servers.Gate)
            {
                if (e.CmdHistory == null) e.CmdHistory = new List<string>();
                e.CmdHistory.Remove(cmd);
                e.CmdHistory.Add(cmd);
                while (e.CmdHistory.Count > 50) e.CmdHistory.RemoveAt(0);
            }
            Servers.Save();
        }
    }
}
