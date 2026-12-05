# Module « Serveurs » — plan

Héberger des serveurs de jeux sur le PC de Scotty, depuis MyDashboard.
Décidé le 2026-12-05 : serveurs sur ce PC (ils s'arrêtent quand le PC s'éteint, c'est normal),
UPnP si la box l'accepte sinon l'appli dit quels ports ouvrir, pas de gestion par les potes.

## Jeux (catalogue de départ)

| Jeu | App Steam | Exécutable | Ports (défaut) | Arrêt propre | Console à distance |
|---|---|---|---|---|---|
| Rust | 258550 | RustDedicated.exe | 28015 UDP, 28016 TCP (rcon), 28017 UDP (query) | WebRCON `quit` | WebRCON |
| Project Zomboid | 380870 | java (StartServer64.bat) | 16261-16262 UDP | RCON `quit` | RCON Source |
| Valheim | 896660 | valheim_server.exe | 2456-2457 UDP | Ctrl+C | — |
| Palworld | 2394010 | PalServer.exe | 8211 UDP | RCON `Save` puis `DoExit` | RCON Source |
| Enshrouded | 2278520 | enshrouded_server.exe | 15636-15637 UDP | Ctrl+C | — |
| 7 Days to Die | 294420 | 7DaysToDieServer.exe | 26900 TCP+UDP, 26901-26902 UDP | Telnet `saveworld` puis `shutdown` | Telnet |
| Satisfactory | 1690800 | FactoryServer.exe | 7777 UDP+TCP, 8888 TCP | Ctrl+C | — (API HTTPS plus tard) |
| Ark: Survival Ascended | 2430930 | ArkAscendedServer.exe | 7777 UDP, 27020 TCP (rcon) | RCON `SaveWorld` puis `DoExit` | RCON Source |
| Counter-Strike 2 | 730 | cs2.exe -dedicated | 27015 UDP+TCP | RCON `quit` | RCON Source |
| Garry's Mod | 4020 | srcds.exe | 27015 UDP+TCP | RCON `quit` | RCON Source |
| V Rising | 1829350 | VRisingServer.exe | 9876-9877 UDP | Ctrl+C | RCON Source |

Tous s'installent avec SteamCMD en connexion anonyme.
Plus tard : Minecraft (jar Mojang + Java portable), Factorio (le jeu acheté sert de serveur sous Windows).

## Principes

- Un serveur = un dossier choisi par Scotty (les serveurs sont gros : CS2 ~60 Go, Rust ~12 Go).
  SteamCMD est partagé dans `<dossier des serveurs>\steamcmd`.
- Le serveur tourne sans fenêtre (console cachée), sa sortie va dans un fichier journal que la page lit.
  Rust garde sa console réduite (sans elle il se bloque à « Spawning World », vu sur le Banc d'Essai).
- Fermer MyDashboard ne coupe pas les serveurs : l'appli les retrouve au prochain lancement (PID + heure de départ).
- Arrêt propre selon le jeu (commande à distance ou Ctrl+C envoyé à sa console), puis arrêt forcé après un délai.
- Redémarrage automatique si le serveur plante (tant que MyDashboard est ouvert), 3 essais en 10 minutes au plus.
- Pare-feu Windows : une règle par serveur créée avec l'accord de Windows (UAC), pour éviter la fenêtre
  « Autoriser l'accès » qui surgirait en pleine partie.
- Mots de passe de console à distance générés et gardés dans `%LOCALAPPDATA%\MyDashboard\serveurs\serveurs.json`.

## Jalons

1. **Socle** : catalogue, SteamCMD, installer / mettre à jour avec progression, démarrer / arrêter / forcer,
   console en direct, retrouver les serveurs après fermeture, redémarrage auto, règle de pare-feu.
   Page « Serveurs » : liste en cartes, ajout d'un serveur, page d'un serveur avec sa console.
2. **Réglages** : formulaire par jeu (nom, mot de passe, joueurs, monde/carte, options principales)
   + accès aux fichiers de config pour le reste.
3. **Réseau** : UPnP (ouvrir les ports sur la box), IP publique, adresse à donner aux potes,
   liste des ports à ouvrir à la main si la box refuse, alerte si la box est derrière un CGNAT.
4. **Entretien** (fait le 2026-12-05) : sauvegardes automatiques du monde (+ restauration), mises à jour et redémarrages programmés.
   Zips dans `<racine>\sauvegardes\<id>` avec un manifeste (`mydashboard-sauvegarde.txt`) ; dossiers par jeu dans `GameDef.SaveDirs`.
5. **Joueurs** (fait le 2026-12-05) : liste des connectés, kick / ban, annonces et commandes via la console à distance.
   `Players.cs` : commande + lecture de la réponse par jeu, bannis notés dans `ServerEntry.Bans` pour débannir.
6. **Mods** (demandé par Scotty le 2026-12-05, fait le jour même ; SML et UE4SS laissés de côté : SMM gère les serveurs, UE4SS serveur expérimental) : installeurs en un clic des chargeurs de mods
   (Oxide/uMod pour Rust, BepInEx + Thunderstore pour Valheim et V Rising, Metamod + CounterStrikeSharp pour CS2,
   Satisfactory Mod Loader, UE4SS pour Palworld), liste des mods installés, ajout / retrait.
   Déjà dans l'étape 2 : mods téléchargés par le serveur lui-même (Workshop Zomboid, CurseForge Ark,
   collection Workshop Garry's Mod) et bouton « dossier des mods » (7 Days, Rust, Valheim, GMod, V Rising).
