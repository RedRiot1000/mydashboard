# Historique des mises à jour

Chaque version de MyDashboard et ce qu'elle change. La plus récente est en haut, et chacune commence par son résumé.
Ce fichier est aussi affiché dans le logiciel (Réglages, et à l'accueil après une mise à jour).

## 0.9.6 — 18 décembre 2026
> Les mises à jour sont maintenant signées, MyDashboard se partage en un clic et se désinstalle proprement.

### Nouveau
- **Partager MyDashboard.** Dans Réglages (ou Ctrl+K « partager »), le lien de téléchargement de la dernière version, à copier d'un clic pour un ami. Un deuxième bouton copie un message tout prêt qui explique aussi comment passer l'avertissement bleu de Windows.
- **Désinstaller MyDashboard.** Dans Réglages (ou Ctrl+K « désinstaller ») : il montre d'abord tout ce qu'il a mis sur le PC (réglages, données, lancement avec Windows, menu « Envoyer vers », fichiers temporaires, tâches planifiées, règles du pare-feu, le logiciel lui-même), puis efface tout et se ferme.
  - Tes clips, la bibliothèque de Garage et PasseMain sont proposés à part, décochés : ils restent sauf si tu les coches.
  - Rien n'est effacé tant que tu n'as pas confirmé, et le Coffre-fort est signalé en rouge.

### Amélioré
- **Mises à jour signées.** Chaque nouvelle version est signée sur le PC de l'auteur, avec une clé qui ne va jamais sur GitHub. Avant de s'installer, MyDashboard vérifie cette signature : même quelqu'un qui prendrait le contrôle du compte GitHub ne pourrait pas faire installer une version piégée.
  - Une version pas encore signée (les quelques minutes après sa sortie) attend simplement le lancement suivant.
  - Ça vaut à partir de la mise à jour qui suivra celle-ci.

## 0.9.5 — 18 décembre 2026
> MyDashboard se fait plus léger quand tu ne t'en sers pas, et te montre ce qu'il consomme.

### Amélioré
- **Plus léger en fond.** Rangé près de l'horloge ou réduit depuis 30 secondes, MyDashboard rend à Windows la mémoire dont il n'a pas besoin : de la place en plus pour tes jeux.
  - Windows la lui redonne dès que tu rouvres une page (un court instant de plus à la réouverture).
  - Pas pendant que la Régie est affichée sur l'écran 2 : elle reste vive.

### Nouveau
- **Ce que MyDashboard consomme.** Une carte dans Réglages montre sa mémoire, son processeur moyen et les programmes qu'il a lancés à côté (comme ffmpeg pour le tampon de clips), avec un bouton « Libérer la mémoire maintenant ».
  - Aussi dans Ctrl+K : « consommation », « mémoire »…

## 0.9.4 — 18 décembre 2026
> Tes réglages dans un seul fichier, à remettre sur un autre PC ou à donner à un ami.

### Nouveau
- **Réglages à emporter.** Dans Réglages, « Enregistrer mes réglages » crée un fichier `.mydashboard`. Sur un autre PC (ou après un formatage), « Remettre des réglages » le relit : tu coches ce que tu veux reprendre, et MyDashboard redémarre avec.
  - Au choix : le style, la barre et les raccourcis, la Régie, l'Automate, Capture et Colis, la Veille de sites, les notes, les lignes ignorées de PC à Jour.
  - Jamais de mot de passe : le Coffre-fort, les identités de Masque et la connexion Discord de la Régie n'y vont pas.
  - La taille et la place de la fenêtre restent celles du PC où tu remets les réglages. L'ancienne version de chaque fichier remplacé est gardée en copie de secours.
  - Aussi dans Ctrl+K : « Réglages à emporter ».

## 0.9.3 — 18 décembre 2026
> Un accueil pour bien démarrer, et « PC qui se fige » ne s'affiche plus pour une simple coupure de courant.

### Nouveau
- **Un accueil à la première ouverture.** Quatre petits écrans pour bien démarrer : choisir son style, garder les outils qui servent, régler le démarrage avec Windows, et trois astuces (Ctrl+K, Ctrl+1…9, Réglages).
  - Il n'apparaît qu'une fois, et seulement pour quelqu'un qui installe MyDashboard pour la première fois. « Passer » ou Échap le ferme en gardant les réglages d'origine.
  - Pour le revoir : Ctrl+K, puis « Revoir l'accueil ».

### Amélioré
- **PC qui se fige : les logiciels de clips des cartes graphiques.** Dans PC à Jour, le plan « PC qui se fige » propose maintenant de couper l'enregistrement d'AMD (Instant Replay) quand la carte est une Radeon, et celui de NVIDIA ou de la Xbox Game Bar quand il tourne. Ils filment en continu, même quand Capture est désactivé.

### Corrigé
- **« PC qui se fige » ne s'affiche plus pour rien.** Un seul arrêt brutal (coupure de courant, multiprise éteinte) suffisait à faire apparaître les 6 étapes dans PC à Jour, et à allumer le témoin de blocage. Maintenant, le plan n'apparaît que s'il y a au moins deux vrais gels : le PC éteint en maintenant le bouton de la tour, ou un disque ou la carte graphique qui a flanché juste avant.
  - Sinon, une seule ligne calme « Arrêts brutaux » le signale, avec le témoin à allumer soi-même si on a un doute.

## 0.9.2 — 17 décembre 2026
> Ctrl+K pour tout retrouver : un outil, un onglet, un réglage ou une note, en tapant quelques lettres.

### Nouveau
- **La recherche partout.** Appuie sur Ctrl+K (ou « Rechercher » en haut à gauche), tape « température », « clip », « éteindre » ou « mot de passe », puis Entrée : tu arrives directement au bon onglet.
  - Elle trouve les outils, une soixantaine d'onglets et de réglages, tes notes, et quelques actions comme « Nouvelle note » ou « Mettre la Régie sur l'écran 2 ».
  - Les fautes de frappe et les accents oubliés sont pardonnés.
  - Sans rien taper, elle propose tes derniers choix.
  - En bas de la liste, « Chercher … dans mes fichiers » lance la recherche de Fichiers sur tous tes disques.
  - Un outil désactivé apparaît aussi : un clic t'amène là où on l'active.

## 0.9.1 — 17 décembre 2026
> Tes réglages et tes données sont mieux protégés si un fichier est abîmé ou occupé.

### Corrigé
- **Tes réglages ne repartent plus de zéro.** Si le fichier des réglages était abîmé (coupure de courant) ou occupé au démarrage, MyDashboard pouvait tout remettre à l'origine. Il reprend maintenant sa copie de secours et te prévient.
  - Même protection pour les relevés des batteries, l'historique et les vitesses des disques, et les réglages de Capture, Fichiers, Garage, Masque et du Coffre-fort.

### Amélioré
- **Des téléchargements vérifiés.** Une mise à jour de MyDashboard, ou l'outil vidéo ffmpeg, est refusée si le fichier est arrivé abîmé ou incomplet.

## 0.9.0 — 17 décembre 2026
> MyDashboard change d'allure : douze styles à choisir en image dans les Réglages, avec tes couleurs si tu veux.

### Nouveau
- **Douze styles visuels.** Origine, Verre, Aurore, Néon, Couchant, Océan, Forêt, Cerisier, Or noir, Noir, Graphite et Terminal. Dans Réglages, clique sur une image : tout change aussitôt, sans relancer.
  - Un style change le fond, les cartes, les boutons, les textes gris, les menus et les pastilles des outils.
  - Le rouge et l'orange des alertes ne changent pas.
- **Tes réglages par-dessus.** Une couleur à toi partout ou une par outil, des halos plus doux, plus forts ou absents, des coins droits ou très ronds.
  - Une couleur trop claire ou trop sombre est ajustée pour que les boutons restent lisibles.

### Bon à savoir
- **Rien ne change tout seul.** Tu gardes l'allure actuelle (« Origine ») tant que tu ne choisis pas autre chose. La Régie garde ses propres thèmes.

## 0.8.0 — 17 décembre 2026
> Tout MyDashboard devient plus vivant : les pages se mettent en place en douceur et les boutons réagissent, avec un réglage pour choisir.

### Nouveau
- **Des pages qui se mettent en place.** En changeant d'outil, les blocs arrivent l'un après l'autre, les chiffres montent et les jauges se remplissent. C'est posé en une demi-seconde environ.
  - À l'accueil, les cartes glissent vers leur nouvelle place quand tu changes l'ordre ou les favoris.
- **Des boutons qui réagissent.** Ils s'enfoncent sous le clic, les interrupteurs glissent, les menus et les petites fenêtres s'ouvrent avec un léger rebond. C'est pareil dans tous les outils.
- **Un réglage « Animations ».** Dans Réglages : complètes, légères ou arrêtées. Elles se mettent en pause pendant que tu joues.
  - « Arrêtées » coupe aussi les effets de la Régie, qui garde à côté son propre réglage.

## 0.7.9 — 17 décembre 2026
> Tu peux envoyer une disposition de la Régie à un ami, et c'est toi qui choisis si elle s'ouvre au démarrage du PC.

### Nouveau
- **Régie : partager une disposition.** Un bouton « Partager », en haut à droite, l'envoie à un ami qui a MyDashboard : un code à coller, ou un petit fichier.
  - Le nom et le thème de couleurs partent avec. Ta ville, tes notes, tes serveurs et tes fichiers restent chez toi.
  - Pour ajouter celle d'un ami : même bouton, puis « Coller le code reçu » ou « Ouvrir un fichier reçu ». Tu la vois en image, et elle s'ouvre dans un nouvel onglet sans toucher aux tiens.
  - Aussi au clic droit sur un onglet, dans « Organiser ».

### Amélioré
- **Régie : au démarrage du PC, c'est toi qui décides.** Elle ne s'ouvre plus toute seule. Pour la mettre directement sur le deuxième écran : engrenage de la Régie, onglet « Écran », « Au démarrage du PC, mettre la Régie sur cet écran ».
  - Ce réglage remplace les deux anciens, qui se contredisaient. Si tu avais déjà choisi de l'ouvrir avec Windows, ça reste allumé.
- **La Régie est dans la liste de gauche dès l'installation.** Si elle était masquée chez toi, elle revient une fois ; tu peux la masquer à nouveau dans Réglages.
- **Masque est désactivé à l'installation.** Il s'active dans Réglages, « Pages visibles ». Si MyDashboard est déjà installé chez toi, rien ne change.

## 0.7.8 — 17 décembre 2026
> Correction : les menus à étages s'ouvrent enfin, dont celui des tableaux tout prêts de la Régie.

### Corrigé
- **Régie : le menu « + » à côté des onglets.** Choisir une famille (Jeu, Musique, Discord…) n'ouvrait rien. La liste de ses tableaux s'affiche maintenant, et un clic ouvre le tableau dans un nouvel onglet.
- **Régie : supprimer une disposition par un clic droit.** La confirmation ne s'affichait pas non plus.
- **Notes : « Couleur » et « Ranger dans », au clic droit.** Même défaut, corrigé aussi.

## 0.7.7 — 17 décembre 2026
> La Régie s'anime : 300 nouvelles présentations pour les widgets et les boutons, des effets animés, et 43 nouveaux tableaux tout prêts à choisir en image.

### Nouveau
- **300 nouvelles présentations, presque toutes animées.** Chaque widget a maintenant plusieurs allures à choisir en image, dans « Organiser », « Personnaliser », partie « Présentation ».
  - Musique en cours : cassette, radio, disque irisé, égaliseur, enseigne au néon… Heure : orbites, radar, hologramme, panneau à volets. Mesures : vague, thermomètre, ruche, pouls.
  - Listes : bulles, podium, tubes, tuiles, panneau de gare, console. Et une météo animée, un gâteau d'anniversaire, des notes sur papier.
  - Les widgets déjà posés gardent leur allure tant que tu n'en choisis pas une autre.
- **Des boutons plus vivants.** Dix nouvelles formes : néon, verre, touche de clavier, rond, liquide, hologramme…
  - Dans les réglages du bouton, choisis aussi l'effet au clic (onde, éclats, rebond, flash) et sous la souris (grossit, lueur, penche).
- **Des effets animés sur n'importe quel widget.** Comètes ou arc-en-ciel autour du cadre, braises, neige, ondes, lueur qui suit le son… Dans « Personnaliser », partie « Effets ».
- **Les animations se règlent.** Réglages de la Régie, onglet « Écran » : ralenties pendant une partie (d'origine), toujours fluides, ou arrêtées.
- **43 tableaux tout prêts de plus.** Il y en a maintenant 49, rangés par thème : pour commencer, jeu, musique, Discord, quotidien, PC, ambiances et démonstrations. Tu en prends un, puis tu changes ce que tu veux.
  - Quelques exemples : « Cockpit » et ses compteurs à aiguille, « Platine » et son vinyle, « Soirée entre potes » avec les scores et la roue, « Pourquoi ça lag ? », « Le matin », « Sous l'eau », « Terminal ».
  - « Démonstrations » montre ce que la Régie sait faire : toutes les horloges, toutes les jauges, les fonds animés, les formes de boutons, et un tableau qui change selon ce que tu fais.
- **Une galerie en image.** Chaque tableau se voit avant de le prendre, rempli avec des exemples. Un clic sur l'image l'agrandit. Pour l'ouvrir : « Organiser », « Disposition », ou le « + » à côté des onglets.
  - « Ajouter » ouvre un nouvel onglet sans toucher à tes dispositions. « Remplacer » prend la place de celle qui est ouverte, et « Annuler » la remet avec ses couleurs.
- **Un thème par disposition.** Une disposition peut avoir ses couleurs à elle, sans changer les autres.
  - Dans « Organiser », « Personnaliser », partie « Thème » : choisis « Pour toutes les dispositions » ou « Pour celle-ci seulement ».

### Corrigé
- **Compteurs à aiguille.** Le nom de la mesure n'est plus coupé quand le widget est large et bas.
- **Liste à cocher sur fond clair.** Le champ pour ajouter une ligne n'est plus un rectangle noir.

## 0.7.6 — 16 décembre 2026
> La Régie travaille toute seule : boutons automatiques, alertes utiles, records et limite de temps de jeu, thème du soir, et un tableau qu'on peut remettre comme hier.

### Nouveau
- **Régie : des boutons qui s'appuient tout seuls.** Dans les réglages d'un bouton, choisis « Quand une partie commence », « Pendant le vocal »…
  - « Pendant une partie », sur un bouton de volumes : il règle tes volumes au début, et remet ceux d'avant à la fin.
  - « Pendant », sur un bouton marche / arrêt (tampon de clips, micro…) : allumé au début, éteint à la fin.
  - Un petit éclair marque ces boutons, et un message dit quand l'un d'eux s'est appuyé.
  - Un jeu relancé dans les 15 secondes ne compte pas comme une fin de partie.
  - **Pour un jeu précis** : un bouton de volumes par jeu, par exemple Rust à 60 % et un autre à 100 %. Si un bouton général existe aussi, celui du jeu passe après.
  - **À une heure donnée** : choisis l'heure et les jours, par exemple les volumes bas à 23 h du lundi au vendredi.
- **Régie : la musique baisse quand quelqu'un parle.** Le nouveau bouton « Baisser la musique quand quelqu'un parle » est dans la famille « Son et Discord ».
  - Spotify descend à la part que tu choisis (30 % d'origine), puis remonte doucement. Ta propre voix ne compte pas.
  - Si tu touches au volume de Spotify pendant ce temps, ton réglage est respecté.
- **Régie : des alertes bien visibles.** Elles se règlent dans le nouvel onglet « Son et alertes » des réglages.
  - Quelqu'un arrive dans ton salon vocal ou le quitte, avec un petit son si tu veux.
  - Tu parles alors que ton micro est coupé dans Discord (à allumer).
  - Le processeur ou la carte graphique dépasse ta limite depuis dix secondes.
  - Le casque ou la manette passe sous 20 %, ou la limite que tu choisis.
- **Régie : un bilan à la fin de chaque partie.** Durée, ping moyen, températures maximales et nombre de lags signalés, pour les parties de trois minutes ou plus.
- **Régie : un mode veille pour l'écran 2.** Après un moment sans souris ni clavier, il n'affiche plus que l'heure. Il se choisit dans les réglages, onglet « Écran ».
  - Jamais pendant une partie suivie, ni quand un stream est affiché. Un mouvement de souris ou une alerte le réveille.
- **Régie : les couleurs suivent la musique.** Dans « Organiser », « Personnaliser », allume « Suivre la pochette de la musique ».
- **Régie : le même style partout, en un clic.** « Doux », « Net » ou « Liseré » mettent les mêmes coins, cadres et police sur tout le tableau. Tes couleurs de fond restent.
- **Régie : tes records, jeu par jeu.** Le widget « Records du jeu » montre ta plus longue partie, ton meilleur ping et la carte la plus chaude. Un message te dit quand tu en bats un.
  - Les records sont annoncés à partir de trois parties déjà suivies sur ce jeu.
- **Régie : une limite de temps de jeu.** Une durée par jour, une heure de fin, ou les deux. Tu es prévenu 15 minutes avant, puis à la fin. Le jeu n'est jamais fermé.
  - L'heure peut changer selon ton poste du lendemain (matin, après-midi, nuit), lu dans le widget « Poste de la semaine ».
  - La journée change à 5 h du matin. Tout se règle dans le nouvel onglet « Jeu ».
- **Régie : prévenu quand le ping grimpe ou que la connexion coupe**, en disant si ça vient de ta box ou de plus loin.
- **Régie : l'aide-mémoire du jeu.** Un widget qui affiche la note portant le nom du jeu lancé. Il change tout seul avec le jeu, et tu peux y ajouter une ligne.
- **Régie : le temps de parole.** Un widget qui montre qui a le plus parlé ce soir.
- **Régie : baisser quelqu'un quelques minutes.** Clic droit sur une personne du vocal : son volume descend, puis revient tout seul. Un autre clic droit le remet tout de suite.
  - La durée se choisit dans « Son et alertes » (5 minutes d'origine).
- **Régie : les morceaux écoutés.** Un widget avec les derniers titres passés. Un clic copie le nom.
- **Régie : l'historique des alertes.** Un widget qui garde les derniers messages de la Régie, avec leur heure.
- **Régie : une deuxième action par bouton.** Choisis-la dans « En restant appuyé », dans les réglages du bouton.
- **Régie : revenir au tableau d'hier.** Une copie est gardée chaque jour où il a changé. Dans « Organiser », « Disposition », clique sur « Sauvegardes… ».
  - Reprendre une copie garde d'abord le tableau actuel, donc rien n'est perdu.
- **Régie : un autre thème le soir**, au coucher du soleil ou à l'heure que tu veux. Il se choisit dans « Organiser », « Personnaliser ».
- **Régie : régler la luminosité.** Un curseur assombrit seulement la Régie sur l'écran 2, avec un niveau différent le soir si tu veux. Il existe aussi en widget.
- **Régie : les bords de l'écran 2 brillent** un instant pour une alerte, pour la voir sans quitter le jeu des yeux.
- **Régie : une pile de widgets.** Plusieurs widgets au même endroit : la molette ou les petits points passent de l'un à l'autre. Elle peut aussi défiler toute seule.
  - Un groupe que tu as déjà peut devenir une pile : sa roue, puis « Un à la fois ».
- **Régie : des widgets qui se montrent au bon moment.** En partie, hors partie, en vocal, quand de la musique joue ou le soir. Le choix est dans les réglages du widget.
- **Régie : le bilan de ta semaine de jeu.** Le lundi, un message compare avec la semaine d'avant. Le widget « Bilan de la semaine » le montre tout le temps.
- **Régie : un contrôle au lancement d'un jeu.** Un message te dit ce qui peut gêner : téléchargement, programme gourmand, peu de mémoire ou d'espace libre. S'il n'y a rien, tu ne vois rien.
- **Régie : moins de messages pendant une partie.** Seules les personnes que tu choisis s'affichent. Les autres messages t'attendent dans une liste à la fin. C'est dans les réglages, onglet « Notifications ».
- **Régie : tes jeux en un clic.** Le widget « Mes jeux à lancer » montre les affiches de tes jeux les plus joués, puis les derniers lancés dans Steam.
- **Régie : la musique s'arrête toute seule.** Le bouton « Musique : s'arrêter en douceur » la baisse pendant 45 secondes puis la met en pause, après la durée choisie. Un deuxième appui annule.
- **Régie : les couleurs du jeu lancé.** Dans « Organiser », « Personnaliser », allume « Suivre le jeu lancé ».
- **Régie : des widgets qui changent de couleur.** Vert, orange ou rouge selon des limites que tu choisis, pour les mesures, l'espace libre et les batteries.
- **Régie : chercher un réglage.** Une case « Chercher » dans les réglages, et celle d'« Organiser » trouve maintenant aussi les réglages.
- **Régie : une visite guidée** d'une minute, pour les gestes qui ne se devinent pas. Elle est dans les réglages, onglet « Tableau ».

### Amélioré
- **Régie : la molette change le volume au-dessus d'un bouton**, avec le pourcentage en grand. Ça marche sur les boutons de volumes, de son, de musique et d'applis.
- **Régie : changer de disposition se fait en fondu** au lieu d'un changement sec.
- **Régie : les boutons de volumes changent le son en douceur**, en une demi-seconde au lieu d'un saut. Si tu bouges le volume au même moment, c'est toi qui gagnes.
- **Régie : ranger ses widgets va plus vite.** Choisis-en plusieurs (Ctrl + clic) pour les aligner, les espacer ou leur donner la même taille.
  - « Remplir les trous », dans l'onglet « Disposition », agrandit les widgets pour occuper les cases vides.

### Bon à savoir
- **Les parties sont celles que suit « Pourquoi ça lag ? »**, et le vocal demande que Discord soit relié à la Régie.
- **Le temps de parole ne compte que des durées.** Rien n'est écouté ni gardé : il repart de zéro à 5 h, ou quand MyDashboard se ferme.
- **Les morceaux ne sont notés que si le widget est posé**, après dix secondes d'écoute. La liste reste sur ton PC.
- **Les messages mis de côté pendant une partie** ne changent rien dans Discord : ses sons et ses bulles se règlent chez lui.
- **Les jeux hors Steam** apparaissent dans le lanceur après une première partie suivie.
- **Les partages d'écran gardent leur luminosité** quand tu assombris la Régie.
- **L'alerte micro lit seulement le niveau du son**, et seulement pendant que ton micro est coupé en vocal. Rien n'est enregistré ni envoyé. Elle est éteinte d'origine.
- **La température du processeur demande les capteurs de « Mon PC »**, et les batteries viennent du module « Batteries ».
- **Les actions risquées ne s'appuient jamais toutes seules** : éteindre le PC, fermer un jeu, taper du texte ou envoyer un fichier en ligne.
- **Si tu utilises un de ces automatismes, la Régie démarre en fond avec MyDashboard.** Sinon, rien ne change.

## 0.7.5 — 16 décembre 2026
> Dans la Régie, les boutons de volumes disent enfin la vérité, les volumes colorés se lisent bien, et la palette montre chaque widget avant de le poser.

### Nouveau
- **Régie : un aperçu de chaque widget dans la palette.** Dans « Organiser », survole un nom : tu vois le widget avec des valeurs d'exemple.
- **Régie : clic droit sur un bouton de volumes.** Tu peux y mettre les volumes du moment, ou revenir à ceux d'avant l'appui.

### Amélioré
- **Régie : un bouton de volumes s'allume quand les volumes sont vraiment les siens.** Si tu bouges un curseur à la main, il s'éteint.
  - Plusieurs boutons peuvent être allumés ensemble, par exemple « Ingame » et « NoYoutube ».
  - Pour une appli fermée, c'est le dernier bouton utilisé qui compte.
- **Régie : les volumes d'applis sur fond coloré se lisent bien.** Le pourcentage et la barre passent en blanc, et le petit logo ne cache plus le pourcentage.
- **Régie : chaque volume d'appli montre l'icône de son appli** au lieu d'une note de musique.

### Corrigé
- **Régie : deux boutons de volumes à la suite ne s'annulent plus.** Après « Ingame » puis « NoYoutube », un jeu lancé ensuite prend bien le volume prévu par « Ingame ».

## 0.7.4 — 16 décembre 2026
> La Veille cherche un produit dans plusieurs boutiques et te prévient quand c'est moins cher ailleurs, et la Régie gagne neuf widgets.

### Nouveau
- **Veille de sites : suivre un produit, au meilleur prix.** Écris sa marque et son modèle : MyDashboard compare les boutiques et t'annonce les baisses, avec le nom de la boutique.
  - Dans « Veille de sites », choisis « Un produit, au meilleur prix ». Tu peux aussi coller l'adresse de sa page.
  - Il cherche sur achatmoinscher.com, Bing Shopping, LDLC, Rue du Commerce, E.Leclerc et Alternate. Les deux premiers donnent aussi des prix d'Amazon, Fnac, Darty, Cdiscount, Boulanger et d'autres.
  - La livraison est comptée quand le site l'indique.
  - L'occasion, les ruptures, les vendeurs inconnus et les modèles proches sont rangés à part : « C'est lui » les ajoute, « × » écarte un prix qui n'est pas le bon.
  - La recherche se refait deux fois par jour. Avec un seuil, tu n'es prévenu qu'en dessous.
- **Veille de sites : « Chercher moins cher ailleurs ».** Le bouton est sur chaque prix que tu suis déjà. Tu es prévenu si une autre boutique fait mieux que ta page.
- **Régie : neuf widgets de plus.** Ils sont dans la palette de « Organiser ».
  - **Prix suivi** : un prix de ta Veille, sa courbe et la boutique la moins chère.
  - **Météo des prochaines heures** : la température heure par heure et le risque de pluie.
  - **Anniversaires** : les prochains de ta liste, avec l'âge si tu mets l'année.
  - **Habitude de la semaine** : une pastille par jour, et le nombre de jours d'affilée.
  - **Tableau de score** : un clic ajoute un point, un clic droit en enlève un.
  - **Roue à tourner** : elle choisit un jeu, une carte ou un nom dans ta liste.
  - **Test de réflexes** : clique dès que ça passe au vert. Il garde ton record.
  - **Mes dernières vidéos** : les images de tes clips et enregistrements. Un clic les lance.
  - **Programmes gourmands** : ce qui occupe le processeur, ou la mémoire.

### Bon à savoir
- **Vérifie toujours le prix sur le site avant d'acheter.** Un prix peut avoir changé depuis la recherche, et une boutique peut modifier sa page au point de ne plus être lue.

## 0.7.3 — 16 décembre 2026
> Tes jeux portent enfin leur vrai nom partout, la Régie gagne neuf widgets, et ces notes de mise à jour se lisent plus facilement.

### Nouveau
- **Régie : neuf widgets de plus.** Ils sont dans la palette de « Organiser ».
  - **Lune** : la lune de ce soir, dessinée, avec la date de la prochaine pleine lune.
  - **Soleil** : l'heure du lever et du coucher, et le temps de jour qu'il reste. Choisis ta ville ; tout est calculé sur ton PC.
  - **Concentration** : 25 minutes de travail, 5 de pause, et ça recommence. Un clic démarre ou met en pause.
  - **Rappel** : un verre qui se vide, puis un message (« Bois un coup », ou ton texte). Il peut ne compter que pendant tes parties.
  - **Liste à cocher** : ce qu'il te reste à faire. Elle peut se décocher toute seule chaque jour.
  - **Diaporama** : les images d'un dossier, l'une après l'autre.
  - **Temps de jeu par jour**, **Mes jeux les plus joués** et **Dernière partie** : d'après les parties suivies par « Pourquoi ça lag ? ».

### Corrigé
- **Les jeux ont leur vrai nom.** ROB RUN s'appelait « start_protected_game », Counter-Strike 2 s'appelait « cs2 ».
  - Pourquoi : MyDashboard lisait le nom du fichier lancé. Pour ROB RUN, ce fichier est le lanceur de l'anti-triche, le même pour beaucoup de jeux.
  - Maintenant : il demande à Steam le nom du jeu. Ça vaut pour la Régie, « Pourquoi ça lag ? », Capture, Trafic réseau, Mon PC, Système et PC à Jour.
  - Tes anciennes parties sont renommées à l'affichage ; les fichiers enregistrés ne sont pas modifiés.
- **« Pourquoi ça lag ? » mesure le bon programme.** Avec ROB RUN, il surveillait souvent le lanceur au lieu du jeu : l'usage du processeur par le jeu était faux. Les chiffres des anciennes parties touchées ne servent plus aux comparaisons.
- **L'outil Capture d'écran de Windows** n'est plus pris pour un jeu.

### Amélioré
- **Notes de mise à jour.** Un résumé en une phrase, les changements rangés par genre, et le détail à ouvrir si ça t'intéresse. L'historique complet est dans Réglages.

### Bon à savoir
- Les nouveaux widgets ont été vérifiés en image et par des tests, pas encore pendant une vraie partie.

## 0.7.2 — 15 décembre 2026
> La Régie change de look : de nouveaux styles, des widgets dessinés et huit widgets de plus.

### Nouveau
- **Huit widgets pour la Régie.** Onde du son, anneaux du PC, calendrier du mois, progression de la journée ou de l'année, heure d'une autre ville, compteur, tirage au sort et fond animé.
- **Des widgets avec leur propre forme.** Tu la choisis en image dans « Personnaliser ».
  - Heure : aiguilles, anneaux, volets, en lettres ou géante. La date, le compte à rebours, les courbes et la météo ont aussi leur dessin.
  - Mesures et espace disque : anneau, compteur à aiguille, bulle qui se remplit ou barres.
  - Volume : bouton rond, barres ou remplissage. Musique : vinyle qui tourne ou grande pochette.
- **Deux tableaux tout prêts**, « Flottant » et « Verre », et un bouton « Enlever toutes les cartes ».

### Amélioré
- **58 styles, rangés par famille** : verre, lumières, dégradés, néons, sans carte…
  - Les styles à motifs (Brique, Métal, Ticket, Chantier, BD, Arcade, Plan…) sont retirés. Un widget qui en portait un garde son allure.
  - Nouveaux réglages : une lumière dans le fond, une matière verre, un texte en dégradé.
  - « Au hasard » ne tire plus de motifs ni de polices.

### Bon à savoir
- La fluidité du fond animé et du vinyle pendant un jeu n'a pas encore été mesurée. Si ça rame, mets le fond animé sur « Immobile ».

## 0.7.1 — 15 décembre 2026
> Un nouveau module de clics et touches automatiques, et une Régie que tu personnalises de A à Z.

### Nouveau
- **Automate, un nouveau module.** Clics et touches automatiques, macros enregistrées, touches remplacées, profils par jeu.
  - « Tant que je garde le bouton enfoncé » : les clics s'arrêtent quand tu relâches.
  - Arrêt d'urgence : Ctrl+F12.
  - D'origine, il se retire quand un jeu protégé par un anti-triche est au premier plan.
- **Régie : tout se personnalise.** « Organiser » a trois onglets : Widgets, Personnaliser, Disposition.
  - **Styles** : 42 styles prêts, les tiens à garder, « Au hasard », et copier / coller l'apparence d'un widget à l'autre (Ctrl+C, Ctrl+V).
  - **Détails** : couleurs, dégradés, images, cadres, formes, polices, effets et animations. 14 palettes colorent tout le tableau d'un clic.
  - **Décor** : images, logos, textes, formes, et cadres qui emmènent avec eux les widgets qu'ils entourent.
  - **18 thèmes** pour l'ensemble du tableau.
- **Régie : plusieurs tableaux en onglets.** Chacun peut s'ouvrir tout seul pour un jeu. Quatre sont prêts pour commencer, et tu peux partager le tien par un texte, sans tes données personnelles.
- **Régie : tous les streams Discord au même endroit.** Un widget range tout seul les partages d'écran de l'appel, le plus grand possible. Un clic sur l'un l'agrandit.
- **Régie : des boutons de volumes.** Un bouton règle d'un coup le jeu, Discord, Spotify, le navigateur et chaque appli ouverte. Deux modèles prêts : « InGame » et « Low Spotify ».
- **Régie : d'autres widgets.** Musique en cours avec pochette, qui est en vocal, une personne du vocal, derniers messages Discord, tous mes serveurs, images par seconde (à activer), météo sur 3 ou 5 jours, logo.

### Amélioré
- **Régie plus simple et plus sûre.**
  - Annuler / rétablir, dupliquer, plusieurs widgets à la fois (Ctrl + clic), recherche, et « ✓ Enregistré » quand c'est gardé.
  - Les alarmes sonnent même si leur widget n'est pas affiché.
  - Un fichier de réglages illisible n'est plus écrasé.
  - Elle travaille moins quand on ne la voit pas. Une case la laisse rangée au démarrage de Windows.
- **Les streams** sont recopiés en direct dans la Régie, sans la fenêtre de Discord par-dessus.

### Bon à savoir
- Pas encore vérifié en vrai : plusieurs streams à la fois, les boutons de volumes et les clics envoyés par Automate. Les tests ne contrôlent que leur logique.

## 0.7.0 — 13 décembre 2026
> La Régie se compose maintenant de petits widgets, un par chose, que tu places où tu veux.

### Nouveau
- **Des petits widgets.** Le même peut être posé plusieurs fois. Dans « Organiser », la palette les range par familles.
  - **Temps** : heure, date, chrono avec tours, minuteurs, compte à rebours, alarme, temps de jeu du jour.
  - **Jeu** : jeu en cours, une mesure au choix (ping, box, carte graphique, températures, mémoire), courbe du ping ou de la température.
  - **Son** : volume général, volume d'une appli.
  - **PC** : débit internet, espace libre d'un disque, batteries des périphériques, témoin de blocage.
  - **Serveurs** : un serveur précis (état, joueurs, démarrer, arrêter).
  - **Infos** : note épinglée, veille de sites, météo (le nom de ta ville est envoyé à open-meteo.com), poste de la semaine, texte libre, image.
- **Des groupes.** Une carte qui contient plusieurs widgets et les déplace ensemble. Quatre sont tout faits : Partie en cours, Actions, Horloge et minuteurs, Volume.
- **58 boutons d'action** à poser où tu veux.
  - **Familles** : Capture, Son et Discord, Jeu, Serveurs, PC (verrouiller, veille, éteindre), Fenêtres, MyDashboard, Ouvrir et lancer.
  - **État visible** : Vidéo en rouge pendant l'enregistrement, Micro en rouge quand il est coupé, Clip grisé quand le tampon est éteint.
  - **Réglages par bouton** : texte, icône, couleur, raccourci clavier. Les actions risquées demandent deux clics.
  - **Enchaînements** : un bouton qui fait jusqu'à douze actions à la suite, avec des attentes.

### Bon à savoir
- Les grands blocs d'avant restent disponibles, et ta disposition est reprise à la même place.
- « Taper un texte » et « envoyer une touche » simulent le clavier : certains anti-triche n'aiment pas ça.
- Les tests vérifient que chaque widget et chaque bouton se construit, pas que l'action s'exécute en vrai.

## 0.6.9 — 13 décembre 2026
> Les blocs de la Régie se placent et se redimensionnent librement, et la Régie gagne la musique, les messages Discord et plusieurs minuteurs.

- **Régie : les blocs se placent comme des widgets.** Plus de colonnes : une grille libre, et un éditeur (bouton « Organiser », la grille en haut du tableau).
  - **Déplacer, redimensionner, échanger** : glisse un bloc, tire son coin, lâche-le sur un autre pour échanger leur place. Pendant ce temps, les blocs se remplissent d'exemples pour voir à quoi ils ressemblent.
  - **Palette de widgets** : les blocs absents du tableau se glissent dessus, ou se posent d'un clic. « Tout enlever » vide le tableau pour le refaire.
  - **Personnaliser un bloc** : sa roue dentée choisit ce qu'il affiche (chaque mesure de la partie, chaque bouton d'action, etc.).
  - **Dispositions enregistrées** : garde un rangement sous un nom et reprends-le d'un clic. Nouveau widget « Dispositions » pour en changer depuis le tableau.
  - **Autre disposition pendant une partie** (réglages de la Régie) : le tableau change tout seul quand une partie commence.
  - **Notifications** : six places possibles et cinq sens d'arrivée, dans les réglages de la Régie.
- **Régie : nouveaux blocs et réglages.**
  - **Cliquer sans quitter le jeu** : sur l'écran 2, un clic sur la Régie ne prend plus la main au jeu (case à décocher dans les réglages si un bouton ne réagit plus).
  - **Raccourcis clavier** (Réglages › Raccourcis) : micro, casque, préréglage de volume, minuteur, « couper tout sauf le jeu ».
  - **Musique** : précédent, lecture/pause, suivant ; le titre s'affiche pour Spotify et le navigateur.
  - **Messages Discord** : les dix derniers messages reçus.
  - **Partie en cours** : courbes du ping et de la température.
  - **Minuteurs** : plusieurs à la fois, avec un nom, une répétition, une sonnerie au choix et un rappel tant que tu n'as pas cliqué sur « Vu ».
  - **Mes serveurs** : démarrer, envoyer un message, sauvegarder, voir et expulser les joueurs.
  - **Vocal** : bandeau rouge quand ton micro est coupé, « Tous à 100 % », et le volume de chaque personne est retenu.
  - Rien de tout ça n'a encore été essayé avec le vrai Discord, un vrai jeu ou un vrai serveur allumé.

## 0.6.8 — 13 décembre 2026
> La Régie devient un tableau de bord de jeu : partie en cours, boutons d'action, serveurs, alertes et vocal Discord.

- **Régie : un vrai tableau de bord de jeu.** Rien de tout ça n'a encore été essayé avec le vrai Discord, un vrai jeu ou un vrai serveur allumé.
  - **Partie en cours** : le jeu suivi par « Pourquoi ça lag ? », sa durée, les lags signalés, ping Internet et box, charge et température de la carte graphique, température du processeur, RAM libre. Orange ou rouge quand ça se dégrade.
  - **Actions** : Clip, Capture (de l'écran principal), Ça lag, Texte, Vidéo, d'un clic sur le second écran.
  - **Mes serveurs** : chaque serveur allumé avec ses joueurs et sa mémoire, et un arrêt propre en deux clics.
  - **Horloge et minuteur** : 5, 10, 15 ou 30 min, ou une durée tapée (`20`, `2:30`, `1h15`, `90s`).
  - **Alertes** : en bas, ce que les autres outils signalent (les mêmes que la carte « À faire »). Un clic ouvre l'outil.
  - **Volume** : préréglages (« + Garder ces volumes », clic droit pour renommer) et « Couper tout sauf le jeu », qui coupe aussi Discord et se défait d'un second clic.
  - **Vocal Discord** : boutons micro et casque, et le volume de chaque personne (0 à 200 %) en cliquant dessus. Il faut d'abord cliquer sur « Autoriser le contrôle du vocal » : Discord redemande ton accord.
  - **Blocs au choix** : dans les réglages de la Régie, afficher ou cacher chaque bloc, le monter, le descendre, le changer de côté.
  - **Discord moins sollicité** : son interface n'est plus fouillée hors salon vocal, et les essais de connexion s'espacent quand il est fermé.
  - À savoir : un clic sur la Régie donne la main au second écran ; un jeu en plein écran exclusif peut se réduire (pas en fenêtré sans bordure).
- **Suggestions** : le format du nom d'image est aussi vérifié côté base.

## 0.6.7 — 13 décembre 2026
> Une version de sécurité : MyDashboard résiste mieux aux fichiers piégés. Deux boutons « Activer » sont à recliquer, dans Mon PC et Trafic réseau.

- **Sécurité : corrections après une relecture complète du code.** Aucune faille ne permettait de prendre un PC à distance ; ce sont des garde-fous contre des fichiers piégés et contre un programme déjà présent sur le PC.
  - **À refaire une fois après la mise à jour : recliquer sur « Activer » dans Mon PC (capteurs) et dans Trafic réseau.** Leur tâche planifiée lance maintenant une copie de MyDashboard rangée dans `C:\Program Files\MyDashboard`, où seul un administrateur peut écrire. L'ancienne tâche ne compte plus.
  - **Mes serveurs** : un zip de mod ou une sauvegarde venus de quelqu'un d'autre ne peuvent plus effacer ni écrire hors du dossier du serveur. Liste blanche : un pseudo égal au numéro de compte d'un joueur autorisé ne passe plus. Pseudos nettoyés avant une expulsion ou un bannissement. La console à distance des jeux Source (CS2, Garry's Mod, Left 4 Dead 2, TF2, Counter-Strike: Source, Day of Defeat: Source) n'est plus ouverte sur internet. Mot de passe admin et jetons masqués dans la ligne de lancement.
  - **Suggestions** : un nom d'image piégé est ignoré, les images sont réduites à l'affichage.
  - **Garage, box, pilote NVIDIA** : un fichier XML venu d'ailleurs ne peut plus faire contacter un serveur ni lire un fichier du PC. Un `.oiv` ne peut plus désigner un fichier hors de son paquet.
  - **Notes sur téléphone** : elles ne restent plus lisibles après l'arrêt du partage ; il faut les réactiver à chaque fois.
  - **Coffre-fort** : plus de remplissage automatique sur une page non chiffrée (http) quand la fiche est en https. Le mot de passe se copie encore à la main.
  - **Veille et Colis** : seules de vraies adresses web s'ouvrent. Veille ne peut plus être bloquée par une page piégée.
  - **Parties en administrateur** : commandes de Windows lancées par leur chemin complet ; l'installateur NVIDIA et le travail de Formatage sont vérifiés jusqu'au lancement.
  - **Petits serveurs locaux** (partage téléphone, coffre sur téléphone, carte Rust) : nombre de connexions limité.
  - Pas essayé en vrai : la copie dans Program Files et la nouvelle tâche planifiée (il faut l'accord de Windows).
  - Reste à faire : mise à jour sans signature, association du téléphone au coffre, vérification de ffmpeg au téléchargement.

## 0.6.6 — 13 décembre 2026
> Le témoin de blocage note aussi ce qui tournait, Capture surveille son tampon de clips, et l'accueil liste ce qu'il y a à faire.

- **PC à Jour › Témoin de blocage : il note aussi ce qui tournait.**
  - Chaque relevé ajoute le programme au premier plan, si le tampon de clips était allumé, et les autres logiciels de clips ouverts.
  - Après un gel, la ligne dit par exemple « À ce moment : Rust au premier plan, tampon de clips allumé ».
  - D'un gel à l'autre, elle conclut : tampon allumé à chaque fois (l'éteindre quelques jours pour voir), tampon éteint lors d'un gel (il n'en est pas la cause), ou trop tôt pour conclure après un seul gel.
  - Les anciens relevés restent lisibles. Le programme au premier plan n'est pas forcément le jeu.
- **Capture : santé du tampon de clips.**
  - Capture compte, par jour, les fois où le tampon se fige plusieurs secondes, perd beaucoup d'images d'un coup ou s'arrête tout seul.
  - Une ligne orange le dit dans Capture, avec l'heure de la dernière fois et quoi essayer. Un ou deux à-coups isolés ne sont pas signalés.
  - Les images répétées quand l'écran ne bouge pas sont normales et ne comptent pas.
- **Accueil : carte « À faire ».**
  - Elle liste les outils qui signalent quelque chose (disque en danger, tampon qui décroche, étape du plan de blocage) ; un clic ouvre l'outil. Elle disparaît quand rien n'attend.
  - PC à Jour retient le résultat de sa dernière analyse : il s'affiche à l'accueil dès l'ouverture, avec la date. Quand un plan de blocage est en cours, il annonce l'étape à faire.
  - Un enregistrement en cours n'est plus affiché comme une alerte.
- Pas essayé en vrai : un vrai décrochage du tampon, le témoin après un vrai gel, et le clic sur une ligne de la carte.

## 0.6.5 — 12 décembre 2026
> Le tampon de clips fatigue moins le disque, et tu choisis sur quel disque il travaille.

- **Capture : un tampon de clips plus doux pour le disque.**
  - **Morceaux de 5 secondes** au lieu d'une : le tampon ouvre cinq fois moins de fichiers pendant qu'il tourne. Un clip fait toujours la durée demandée.
  - **Disque du tampon au choix** : nouvelle ligne dans les réglages de Capture, avec « Changer » et « Par défaut ». Elle dit quand le tampon est sur le disque de Windows. Le tampon travaille dans un sous-dossier à lui (« MyDashboard tampon »), vidé à l'arrêt ; si le disque choisi est débranché, il revient à son emplacement habituel et le dit.
  - **Alerte si un autre logiciel de clips est ouvert** en même temps que le tampon : NVIDIA (Instant Replay), SteelSeries Moments, OBS, Streamlabs, Medal, Outplayed, Bandicam, Fraps, enregistrement en arrière-plan de la Xbox Game Bar. Deux tampons à la fois font filmer la carte graphique deux fois. L'alerte voit que le logiciel est ouvert, pas s'il filme vraiment.
  - Un clip demandé dans les toutes premières secondes du tampon est maintenant écrit au lieu d'être refusé.
  - Vérifié par un vrai enregistrement sans fenêtre. Pas essayé : le tampon sur un autre disque que celui de Windows, et l'alerte avec NVIDIA ou Moments réellement ouverts.

## 0.6.4 — 12 décembre 2026
> PC à Jour repère beaucoup plus de pannes (son, micro, USB, Bluetooth, écrans…) et dit quoi faire pour chacune.

- **PC à Jour détecte beaucoup plus de pannes, et dit quoi faire pour chacune.**
  - **Son** : casque branché mais son envoyé ailleurs (écran, autre sortie), sortie en sourdine ou à zéro (réparable d'un clic), application coupée dans le mélangeur ou réglée sur une autre sortie, service audio arrêté, carte son en erreur.
  - **Micro** : coupé ou à zéro (réparable d'un clic), aucun micro choisi, accès bloqué par la confidentialité de Windows.
  - **Périphériques** : chaque appareil en erreur a sa ligne, avec le genre d'appareil, la raison et quoi faire.
  - **USB** : appareil qui démarre mal plusieurs fois, et ports que Windows met en veille (réparable d'un clic).
  - **Bluetooth** : casque coincé en mode « mains libres » (son étouffé), adaptateur qui plante, service arrêté.
  - **Écrans** : résolution en dessous de ce que l'écran sait faire, HDR disponible mais éteint, fréquence variable éteinte.
  - **Chauffe et alimentation** : processeur bridé par la carte mère, températures trop hautes (si le suivi de Mon PC tourne), batterie de portable usée.
  - **Disques** : le verdict détaillé de Santé des disques (usure, secteurs abîmés, température) apparaît dans l'analyse.
- **PC qui se fige : le témoin de blocage.**
  - Quand Windows n'écrit rien avant un gel, MyDashboard note lui-même l'état du PC toutes les 5 secondes (disque, mémoire, processeur, températures). Après le gel suivant, l'analyse dit ce qui se passait dans la dernière minute.
  - Il s'allume tout seul à partir de deux arrêts forcés en 14 jours, et s'éteint par le bouton de sa ligne. MyDashboard doit rester ouvert, même rangé près de l'horloge.
- À savoir : les réparations d'un clic et le témoin n'ont pas encore été essayés sur un vrai PC en panne.

## 0.6.3 — 12 décembre 2026
> Si ton PC se fige, PC à Jour propose d'abord d'éteindre le tampon de clips quelques jours, pour voir si c'est lui.

- **PC à Jour › PC qui se fige : une étape pour le tampon de clips.**
  - Si le tampon de clips de Capture tourne (ou s'allume tout seul en jeu), la première étape du plan propose de l'éteindre trois jours : il filme et écrit sur le disque en continu, ce qui peut déclencher le gel sur un PC dont le disque ou le pilote graphique est fragile.
  - Bouton « Ouvrir Capture » pour y aller directement.
  - Pendant cet essai, le réglage « mise en veille des disques » n'est plus coché d'avance : une seule chose à la fois.

## 0.6.2 — 12 décembre 2026
> « PC qui se fige » donne maintenant les étapes à suivre, dans l'ordre, avec un bouton pour chacune.

- **PC à Jour : « PC qui se fige » dit maintenant quoi faire.**
  - Sous le diagnostic, les étapes à suivre dans l'ordre, chacune avec son bouton.
  - Étape « empêcher Windows de mettre les disques en veille » : cochée, « Réparer » fait le réglage (il se remet dans les options d'alimentation).
  - Étape « vérifier le disque système » : « Réparer » lance le contrôle de C: par Windows, sans rien effacer.
  - Étape « tester la mémoire » : lance le diagnostic de Windows ; le résultat s'affiche à l'analyse suivante.
  - Puis l'essai sans EXPO / XMP, et quoi faire si ça continue.
  - Une étape déjà faite passe au vert.

## 0.6.1 — 12 décembre 2026
> 16 jeux de plus dans Mes serveurs, et une recherche des causes quand le PC se fige.

- **Mes serveurs : 16 jeux de plus (29 en tout).**
  - Left 4 Dead 2, Team Fortress 2, Counter-Strike: Source, Day of Defeat: Source : console à distance, joueurs, expulser et bannir, Metamod + SourceMod en un bouton.
  - Conan Exiles, Ark: Survival Evolved, Unturned, Soulmask, Terraria avec mods (tModLoader) : mods du Workshop, tu colles le lien et l'ordre se règle.
  - Don't Starve Together (surface et grottes), Sons of the Forest, The Forest, Abiotic Factor, Core Keeper, Terraria, Astroneer.
  - Chaque jeu a sa page Réglages, de 12 réglages (Core Keeper) à plus de 300 (Left 4 Dead 2).
  - Ces serveurs ont été écrits d'après la documentation de chaque jeu et n'ont pas encore tous tourné en vrai : dis-moi ce qui coince au premier lancement.
- **PC à Jour : PC qui se fige.**
  - Chaque arrêt forcé des 14 derniers jours est relié à ce que Windows a noté juste avant : disque qui ne répond plus, plantage du pilote graphique, erreur du processeur ou de la mémoire.
  - Nouvelle ligne « Disque qui ne répond plus par moments ».
  - Bouton « Comment faire » : les tests à faire pendant un blocage et les pistes à essayer une par une.

## 0.6.0 — 10 décembre 2026
> « Pourquoi ça lag ? » montre le serveur de chaque partie et ce qui chargeait la connexion pendant un lag.

- **Pourquoi ça lag ? › fiche de partie : ce qui chargeait la connexion pendant un lag.**
  - Chaque lag indique si la connexion était chargée à ce moment : « 2,9 Mo/s, contre 139 ko/s d'habitude ».
  - Le nom du programme est donné quand Trafic réseau › Programmes tournait pendant le jeu (il se met en pause en jeu par défaut, par prudence anti-triche).
  - Le bilan de la partie dit combien de lags sont tombés pendant que la connexion était chargée.
- **Pourquoi ça lag ? : le serveur de chaque partie.**
  - L'adresse du serveur s'affiche sur chaque partie de l'historique ; la fiche donne son ping moyen, le pire et les pertes.
  - La vue d'ensemble range les parties par serveur (temps joué, lags par heure) et dit quand un serveur est nettement pire que les autres.
  - Ces relevés viennent de Trafic réseau › En partie, qui doit être activé. Surtout utile quand on revient sur le même serveur (Rust) ; sur un jeu où l'adresse change à chaque match, le classement ne dit pas grand-chose.
- **Un seul MyDashboard à la fois, même en administrateur.**
  - À la fermeture, MyDashboard s'arrête pour de bon : plus d'ancien exemplaire qui reste en fond et bloque la mise à jour suivante.
  - Une relance attend correctement un exemplaire ouvert en administrateur.
  - Si MyDashboard est déjà ouvert mais ne répond pas, une fenêtre le dit au lieu d'en ouvrir un second sans prévenir.

## 0.5.9 — 10 décembre 2026
> Capture sait lire un texte affiché à l'écran, et une mise à jour ne reste plus bloquée par un ancien MyDashboard.

- **Capture › Images : « Texte à l'écran ».**
  - Trace un rectangle autour d'un texte (message d'erreur, adresse de serveur, code dans une vidéo) : il est lu et copié, prêt à coller.
  - Raccourci Ctrl + Alt + T, même quand MyDashboard est caché ; une bulle confirme. Il se change dans l'onglet ou dans Réglages.
  - « Depuis une image… » lit le texte d'une image que tu as déjà.
  - Les 20 derniers textes lus restent dans une liste : copier, ouvrir pour corriger, chercher sur le web, retirer.
  - La lecture est faite par Windows sur ton PC : aucune image n'est gardée, rien n'est envoyé. Elle n'est pas parfaite, surtout sur les polices fantaisie des jeux.
- **Mise à jour : « Impossible de créer un fichier déjà existant » corrigé.**
  - Quand un ancien MyDashboard était resté ouvert en fond, la nouvelle version ne pouvait pas s'installer, et la vérification automatique échouait sans rien dire.
  - La mise à jour contourne maintenant l'ancien fichier bloqué, et le ménage se refait une fois l'ancien MyDashboard fermé.

## 0.5.8 — 10 décembre 2026
> Tu peux relancer MyDashboard pour une mise à jour même pendant une partie.

- **Mise à jour : « Relancer maintenant » n'est plus refusé pendant une partie.**
  - Avant, dès qu'un jeu tournait, « Pourquoi ça lag ? » suivait la partie et la relance répondait seulement « Attends la fin du travail en cours ».
  - Maintenant le suivi s'arrête proprement, MyDashboard se relance, et le suivi reprend tout seul. Pareil pour les températures de Mon PC quand c'est le jeu qui a lancé l'enregistrement.
  - La partie en cours apparaît alors en deux lignes dans l'historique (avant et après la relance).
  - Si un vrai travail est en cours (compression, envoi, installation, test de disque, enregistrement de l'écran), une fenêtre dit lequel et demande s'il faut tout arrêter pour relancer.

## 0.5.7 — 10 décembre 2026
> « Pourquoi ça lag ? » donne une vue d'ensemble de chaque jeu : d'où viennent les lags, et à quels moments.

- **Pourquoi ça lag ? › vue d'ensemble par jeu** (au-dessus de l'historique des parties) :
  - Le total d'un jeu : temps joué, nombre de parties, lags signalés par heure de jeu.
  - D'où viennent les lags : part de la connexion, du PC, du jeu ou du serveur.
  - La tendance : les deux dernières semaines comparées aux six d'avant (ça s'améliore, ça se dégrade, c'est stable).
  - Des barres semaine par semaine, puis selon le moment : nuit, matin, après-midi, soirée, semaine, week-end.
  - Le moment où ça lag nettement plus que d'habitude, quand il y en a un.
  - Les causes qui reviennent le plus.
  - Tout est ramené à l'heure de jeu, et une tranche trop peu jouée est grisée au lieu de donner un chiffre trompeur.

## 0.5.6 — 10 décembre 2026
> Chaque partie a sa fiche détaillée, et un changement de pilote ou de Windows est noté tout seul pour comparer avant et après.

- **Pourquoi ça lag ? › journal de partie** :
  - **Repères automatiques** : au début d'une partie, si le pilote graphique, le pilote réseau, Windows ou le jeu lui-même a changé depuis la dernière fois, un repère se pose tout seul. Plus besoin d'y penser pour comparer avant / après.
  - Sous chaque repère de l'historique, ce que ça a donné sur les parties suivantes (mieux ou moins bien).
  - Une alerte dans la cloche si, trois parties après un changement, c'est nettement moins bien.
  - **Fiche de la partie** (lien sous chaque partie de l'historique) : un bilan en quelques phrases, une frise de toute la partie avec les lags, la température du processeur, les lags un par un avec leur cause, et les autres programmes qui ont utilisé la connexion pendant que tu jouais.
  - La fiche rapproche par l'heure ce que « Pourquoi ça lag ? », Trafic réseau et le suivi des températures de Mon PC ont enregistré. Rien de plus n'est mesuré, rien n'entre dans le jeu.
- **Veille de sites** :
  - Nouveau mode « flux » : chaque nouveauté (article, version) est annoncée avec son titre, et « Ouvrir » y mène directement.
  - Colle simplement une adresse, MyDashboard reconnaît quoi suivre : une page GitHub (nouvelles versions du projet), la fiche Steam d'un jeu (actualités et mises à jour), un mod Factorio (nouvelles versions), un objet du Workshop (ses changements), ou un flux RSS / Atom.

## 0.5.5 — 9 décembre 2026
> Tes données sont mieux protégées : un fichier occupé ou abîmé n'est plus jamais remplacé par une liste vide.

- **Tes données ne se perdent plus en silence** (Notes, Veille, Masque, Colis, Garage, Capture, Suggestions, Serveurs, réglages…) :
  - Un fichier de données occupé ou abîmé n'est plus remplacé par une liste vide : la copie de secours est reprise à sa place.
  - Chaque enregistrement garde l'ancienne version à côté (`.bak`). Un fichier resté illisible est mis de côté sous un nom daté, jamais écrasé.
  - Un échec de lecture ou d'enregistrement est signalé dans la cloche.
  - Une note illisible s'ouvre en lecture seule avec un message, au lieu de s'ouvrir vide. Masque n'annonce « Identité enregistrée » que si c'est vraiment écrit.
- **PC à Jour** :
  - Réparation de la carte réseau : les réseaux Wi-Fi enregistrés sont remis en plusieurs essais. Si la carte n'est pas prête, MyDashboard réessaie à son prochain démarrage, efface sa copie et te dit quels réseaux reconnecter.
  - Profils par jeu : si MyDashboard se ferme pendant une partie, les applis ralenties et le jeu retrouvent leur priorité et leurs cœurs d'avant.
- **Formatage** :
  - Une commande de Windows bloquée ne fige plus la sauvegarde pour toujours.
  - Si la liste des applis ne peut pas être faite (winget en panne), les dossiers sont sauvegardés quand même, avec un message.
  - Seuls les réseaux Wi-Fi vraiment remis sont comptés.
- **Serveurs** :
  - Un double clic sur Démarrer ne lance plus deux fois le même serveur.
  - Un redémarrage (bouton, quotidien, compte à rebours) qui n'a rien relancé est annoncé comme raté, plus comme « fait ».
  - Mot de passe : les caractères refusés par les jeux (`" & | < > ^ % ?`) sont retirés pour de bon, avec une alerte, au lieu d'être retirés en cachette au lancement.
  - La règle du pare-feu n'est notée comme faite que si elle existe ; sinon elle est redemandée au prochain démarrage.
- **Pourquoi ça lag ?** : une mesure qui n'a pas pu être lue ne compte plus comme un zéro. La RAM, le processeur ou la carte graphique ne sont plus accusés à tort, et le tableau affiche « — ».
- **Espace disque** : le nettoyage garde un fichier récent par sa date de création ou de modification (avant, une seule date ancienne suffisait à le supprimer).
- **Coffre-fort** : le presse-papiers est vidé si tu fermes MyDashboard moins de 30 s après avoir copié un mot de passe.
- **Régie** : Discord est moins sollicité quand « Regarder les lives automatiquement » est coupé.

## 0.5.4 — 9 décembre 2026
> Des corrections pour la recherche de fichiers et le coffre-fort.

- **Fichiers › Rechercher** :
  - Entrée n'ouvre plus un résultat de la recherche d'avant quand tu tapes vite.
  - Un dossier renommé, déplacé ou supprimé : son contenu suit (il n'apparaît plus sous l'ancien chemin).
  - Ce qui change pendant la lecture des disques n'est plus oublié.
  - Les fichiers modifiés ont leur vraie taille et leur vraie date, et les tris « Récents » et « Gros » en tiennent compte.
  - Les fichiers créés depuis la lecture sont rangés selon le tri choisi, plus toujours en tête, et le nombre de résultats est plus juste.
  - La recherche reste rapide même après des heures : les dossiers temporaires et de cache ne sont plus suivis en direct, et si trop de changements s'accumulent (grosse mise à jour d'un jeu…), les disques sont relus tout seuls, au plus une fois toutes les dix minutes.
- **Coffre-fort** :
  - La clé de double authentification n'est plus affichée en clair quand tu ouvres une fiche : elle est masquée, avec « Voir ou changer la clé » et « Retirer ».
  - Import : pour un compte déjà dans le coffre, la clé 2FA du fichier est ajoutée s'il n'en a pas (une clé déjà enregistrée n'est jamais remplacée).
- **Pourquoi ça lag ?** : le repère choisi pour la comparaison avant / après ne change plus tout seul après une partie.

## 0.5.3 — 9 décembre 2026
> Une recherche de fichiers instantanée, l'historique de tes parties et les codes 2FA dans le coffre-fort.

- **Fichiers › Rechercher** (nouvel onglet) : retrouve n'importe quel fichier ou dossier sur tes disques en tapant une partie de son nom. Les résultats tombent à chaque lettre.
  - Plusieurs mots = tous présents. Pas besoin des accents ni des majuscules. `*.pdf` ou `ext:mp4;mkv` pour un type.
  - Filtres Tout / Fichiers / Dossiers, tri par pertinence, date, taille ou nom.
  - Double-clic ou Entrée pour ouvrir, Ctrl+Entrée pour l'afficher dans son dossier, Ctrl+C pour copier le chemin (aussi au clic droit).
  - La première lecture des disques prend une à quelques minutes ; ensuite l'index est gardé et tenu à jour en direct pendant que MyDashboard est ouvert.
  - Tu choisis les disques à fouiller. Un disque en mauvais état dans « Santé des disques » est laissé de côté par défaut.
- **Pourquoi ça lag ?** :
  - **Historique des parties** : chaque partie suivie avec sa durée, ses lags signalés (PC ou connexion) et ses moyennes (fil principal, processeur, carte graphique, température, RAM, ping).
  - **Avant / après** : pose un repère quand tu changes quelque chose (pilote, réglage, câble…). Les parties d'avant et d'après sont comparées jeu par jeu, en vert ce qui va mieux, en rouge ce qui va moins bien.
- **Coffre-fort** :
  - **Codes de double authentification** (facultatifs) : colle la clé donnée par le site dans « Plus › Code 2FA ». Le code à 6 chiffres s'affiche dans la liste avec les secondes restantes, et un clic le copie. Rien ne t'oblige à en mettre, et le coffre s'ouvre toujours sans.
  - Les clés 2FA sont reprises à l'import depuis Bitwarden, 1Password et les autres gestionnaires.

## 0.5.2 — 9 décembre 2026
> Les serveurs se règlent en un clic, préviennent les joueurs et mettent leurs mods à jour tout seuls.

- **Serveurs › Réglages** :
  - **Préréglages** en un clic : Boosté ×3, Boosté ×10, Détente, Hardcore… selon le jeu (Ark, Valheim, Palworld, Zomboid, V Rising, Enshrouded, Minecraft, Rust, Factorio). Une bulle montre ce que chacun change.
  - **Copier depuis** un autre serveur du même jeu : reprend tous ses réglages de jeu, sans les textes (nom, mot de passe, messages, graine).
  - La page affiche les **vraies valeurs des fichiers du jeu** (changées à la main ou par le jeu), et plus seulement les valeurs par défaut.
- **Console boostée** :
  - Boutons rapides propres à chaque jeu : sauvegarder, joueurs, jour, nuit, météo, expulser, donner un objet…
  - Propositions pendant la frappe, y compris par mot (« tempête », « donner »).
  - Les commandes déjà tapées reviennent avec ↑ et ↓, et Tab complète.
- **Ménager le PC** (nouvelle carte sur la page du serveur) :
  - Priorité du serveur : normale, plus basse quand tu joues en plein écran, ou toujours plus basse.
  - Cœurs du processeur gardés pour tes jeux.
  - Redémarrage automatique si le serveur prend trop de mémoire pendant 2 minutes. Les joueurs connectés sont prévenus 5 minutes avant.
- **Messages aux joueurs** :
  - Tu choisis quand prévenir avant le redémarrage quotidien (de « rien » à 30, 15, 5 et 1 min).
  - Message pendant les sauvegardes automatiques.
  - Messages répétés (règles, lien Discord…).
  - Option pour redémarrer tout seul quand une mise à jour du jeu sort, après 15 minutes de préavis s'il y a du monde.
- **Compte à rebours** : arrêter ou redémarrer avec des joueurs connectés propose de les prévenir 5 minutes avant. Ça s'annule d'un clic.
- **Mods à jour tout seuls** (Valheim, V Rising, Rust) :
  - « Vérifier maintenant », « Tout mettre à jour », ou mise à jour automatique juste avant chaque démarrage.
  - L'ancienne version est gardée. Si le serveur ne démarre plus, les anciennes versions sont remises toutes seules et la version fautive n'est plus proposée.

## 0.5.1 — 9 décembre 2026
> Tous les réglages des jeux de Mes serveurs, plus de 1600, rangés par thème avec une recherche.

- **Serveurs › Réglages** : tous les réglages de chaque jeu, plus de 1600 en tout :
  - Ark : 290
  - Zomboid : 394
  - Counter-Strike 2 : 182
  - Rust : 152
  - V Rising : 144
  - Palworld : 101
  - Factorio et Garry's Mod : 86 chacun
  - 7 Days to Die : 55
  - Minecraft : 47
  - Enshrouded : 40
  - Satisfactory : 18
  - Valheim : 17
- Ils sont rangés par thème (Joueurs, Créatures, Butin, Constructions, PvP, Monde et temps…), dans des catégories qu'on ouvre d'un clic. « Essentiel » est ouvert d'office.
- **Recherche** (« dégâts », « butin », « nuit »…), filtre **« Seulement ceux que j'ai changés »**, bouton **« Par défaut »** sur chaque réglage changé et « Tout remettre par défaut ».
- Seuls les réglages changés sont écrits dans les fichiers du jeu, à chaque démarrage. Le reste du fichier, et ce que tu y as modifié à la main, est gardé.
- Les réglages qui ne servent qu'à créer un monde (carte de Factorio, type de monde Minecraft…) sont signalés comme tels.
- Minecraft : la difficulté par défaut affichée est maintenant la vraie (« facile »).
- 7 Days to Die : les réglages retirés du jeu en V3 (difficulté, durée du jour, horde, expérience, butin) sont remplacés par le code de partie (« SandboxCode »).
- Correctif : enregistrer les réglages d'un serveur Rust ne fait plus oublier sa carte personnalisée.

## 0.5.0 — 9 décembre 2026
> Mes serveurs : déplacer, dupliquer, plusieurs mondes, historique des joueurs, et un test « Mes potes peuvent entrer ? ».

- **Serveurs**, beaucoup de nouveautés :
  - **Déplacer** un serveur sur un autre disque (bouton sur sa page, serveur arrêté). Il est copié et chaque fichier est vérifié, avec ses sauvegardes et ses mondes si tu veux. L'ancien dossier n'est pas effacé : il est gardé « (ancien emplacement) », et un bouton te propose de le mettre à la corbeille une fois que tout marche.
  - **Dupliquer** un serveur : une copie avec les mêmes réglages et les mêmes mods, avec son monde ou un monde neuf. Elle a ses propres ports et peut tourner en même temps que l'original.
  - **Mes potes peuvent entrer ?** : un bouton vérifie tout ce qui peut les bloquer, depuis ce PC. Il regarde si le serveur est en ligne et à jour, ses ports, le pare-feu de Windows, la box, ton adresse publique et la liste de Steam, puis répond Oui ou Non avec la raison. Rien n'est modifié.
  - **Alertes dans la cloche** :
    - mise à jour du jeu sortie (tes potes à jour seraient refusés) ;
    - disque presque plein ;
    - disque d'un serveur qui va lâcher, d'après Santé des disques ;
    - PC qui sature (processeur à fond ou mémoire pleine) pendant que tu joues à autre chose, avec le serveur qui pèse le plus.
  - **Suivi des ressources** : processeur, mémoire et joueurs de chaque serveur, en courbes sur 6 h, 24 h ou 7 jours.
  - **Historique des joueurs** : qui est venu, quand, combien de temps en tout. Pour Valheim, c'est lu dans son journal.
  - **Liste blanche** : seuls les joueurs autorisés peuvent entrer. Pour Valheim, elle est écrite dans permittedlist.txt et marche même MyDashboard fermé. Pour les jeux avec console, MyDashboard expulse les autres tant qu'il est ouvert.
  - **Plusieurs mondes** par serveur : crée un monde neuf, passe de l'un à l'autre, renomme. Les mondes qui attendent sont zippés à part. Les listes d'admins et les réglages ne bougent pas.
  - **Rust** :
    - **wipe en un clic**, de la carte seule ou de la carte et des plans, avec une nouvelle graine et une taille au choix ; une sauvegarde est faite juste avant ;
    - **carte personnalisée** : un fichier .map, servi à tes potes par MyDashboard, ou un lien direct.
  - **Minecraft (Java)** : serveur Paper. MyDashboard télécharge Paper et la bonne version de Java dans le dossier du serveur. Il gère les plugins, la console, les joueurs, les sauvegardes et la mise à jour. Il faut cocher l'acceptation du CLUF de Minecraft à la création.
  - **Factorio** : le serveur reprend ton jeu Factorio installé, rien n'est téléchargé. Il recopie tes mods à chaque démarrage, tes mods maison compris, et gère la console, les joueurs et les sauvegardes.
  - Un disque qui va lâcher est signalé dès le formulaire de création.

## 0.4.9 — 7 décembre 2026
- Capture : les clips pouvaient échouer avec « sample rate not set ». Après une mise à jour, l'enregistreur de l'ancienne version continuait de tourner en cachette et mélangeait ses morceaux, sans son, au tampon de clips. Il est maintenant arrêté avec MyDashboard, même en cas de fermeture brutale, et un reste éventuel est nettoyé au lancement du tampon.

## 0.4.8 — 6 décembre 2026
- **Pourquoi ça lag ?** (l'ancienne Surveille Rust, maintenant pour tous les jeux et visible dans la barre) :
  - **Vérifier maintenant** : en 15 à 20 secondes, un bilan du PC (processeur, mémoire, disques, températures, mode d'alimentation, programmes en fond) et de la connexion (câble ou Wi-Fi, ping vers la box et vers Internet, pertes, programmes qui utilisent Internet), avec ce qu'il faut corriger. Rien n'est modifié.
  - **En partie** : le jeu est repéré tout seul (Steam, Epic, Riot… ou un jeu plein écran). Appuie sur **Ctrl+F9 dès que ça lag** : MyDashboard compare les 20 dernières secondes aux deux minutes d'avant et dit d'où ça vient, le PC (saccades d'image) ou la connexion (téléportations), puis la cause précise.
  - Tout se lit de l'extérieur du jeu (compteurs de Windows et pings) : l'anti-triche n'y voit rien.
- PC à Jour › Réseau signalait à tort « une autre carte réseau branchée » : corrigé.

## 0.4.7 — 6 décembre 2026
- PC à Jour › Optimisation : « Masquer le bouton Widgets » était refusé sur Windows 11 récent, même en administrateur (Windows verrouille ce réglage). MyDashboard passe maintenant par la stratégie Windows des Widgets, qui retire aussi le bouton ; « Rétablir » la retire.
- Quand Windows refuse un réglage alors que MyDashboard est déjà en administrateur, le message le dit au lieu de réclamer les droits administrateur.

## 0.4.6 — 6 décembre 2026
- Les bulles d'aide des petits boutons ronds (Coffre-fort, accueil…) s'affichaient en carrés : elles sont de nouveau lisibles.

## 0.4.5 — 6 décembre 2026
- Après une mise à jour, Windows est prévenu que l'icône de MyDashboard a changé : la barre des tâches et les raccourcis prennent le nouveau logo sans garder l'ancien.

## 0.4.4 — 6 décembre 2026
- **Coffre-fort** (nouveau module) : CoffreFort entre dans MyDashboard, en plus simple. Il ouvre **ton coffre actuel tel quel** (même fichier, même mot de passe maître, même clé de secours) : rien à convertir, et l'ancien CoffreFort comme l'appli du téléphone continuent de marcher avec.
  - Une seule liste : **cherche**, puis un clic pour **copier l'identifiant**, **copier le mot de passe** ou **ouvrir le site**. Le mot de passe copié est effacé du presse-papiers au bout de 30 s et n'entre pas dans l'historique Win+V.
  - **Ajouter** un compte : nom, identifiant, mot de passe, adresse. Le reste (e-mail, catégorie, notes, applis) est rangé sous « Plus ». Bouton dé pour un mot de passe solide.
  - **Une seule alerte** en haut quand il faut agir : pas de sauvegarde, ou des mots de passe à changer (dans une fuite, réutilisés, faibles, anciens). « Voir » les montre.
  - **Windows Hello** pour rouvrir. Le coffre se reverrouille quand tu verrouilles le PC, en veille ou après 15 min sans activité, et le mot de passe maître est redemandé toutes les 12 h.
  - **Générer** : caractères, phrase de mots français ou code PIN, avec tes réglages de CoffreFort.
  - **Réglages** : sauvegarde automatique dans le cloud (MEGA, OneDrive, Google Drive…), import depuis Chrome, Brave, Opera, Edge ou Firefox (tu vois ce qui est nouveau avant d'importer, et le fichier exporté est effacé ensuite), changement du mot de passe maître, nouvelle clé de secours, catégories.
  - Pas encore de coffre ? Le module en crée un, ou **restaure la sauvegarde** trouvée dans ton cloud.
  - **Extension du navigateur** (Chrome, Brave, Opera / Opera GX, Edge) : dans Réglages › « Navigateur et applis », un clic sur « Brancher l'extension sur MyDashboard » et ton extension remplit tes identifiants depuis MyDashboard, sans l'ancien CoffreFort (retour en arrière possible). La première fois, MyDashboard te montre un code à 6 chiffres : autorise seulement s'il est identique dans l'extension. Un mot de passe n'est donné que pour le site de l'onglet ouvert, et tu peux retirer l'accès d'un navigateur à tout moment.
  - **Ctrl+Alt+L dans les applis Windows** (Steam, Battle.net, Epic, Riot…) : clique dans le champ identifiant, appuie sur Ctrl+Alt+L, MyDashboard tape l'identifiant puis le mot de passe dans cette fenêtre seulement. La première fois, choisis le compte : il est retenu. Le raccourci se change dans les Réglages.
  - **Téléphone Android** : l'appli CoffreFort du téléphone se synchronise maintenant avec MyDashboard par le Wi-Fi (copie chiffrée du coffre, consultation seule). Un téléphone déjà associé à l'ancien CoffreFort continue tel quel, sans rien refaire. Dans Réglages › « Téléphone Android » : activer la synchro, associer un téléphone (code à 6 chiffres à comparer), retirer un téléphone, QR code pour installer l'appli, et un bouton pour autoriser le téléphone dans le pare-feu (réseau local seulement).
- **Nouveau logo** : une maison à outils (toit et cheminée blancs, quatre fenêtres de couleur, porte rouge) sur fond violet, dans la barre de gauche et sur l'icône de l'appli. Windows peut garder l'ancienne icône sur tes raccourcis quelques minutes, le temps de rafraîchir son cache.
- **Relancer en administrateur** : un bouton dans Réglages › « Droits administrateur », et là où c'est utile (Coffre-fort pour remplir une appli lancée en administrateur, Fichiers quand un programme administrateur bloque un fichier, PC à Jour › Mode jeu, Espace disque). MyDashboard se rouvre sur le même outil ; Windows demande ton accord à ce moment-là seulement. En bas à gauche, la version affiche « administrateur » quand c'est le cas.

## 0.4.3 — 6 décembre 2026
- Capture › **Montage refait comme un vrai logiciel de montage** : une frise avec une piste pour l'image et une piste par son (son du PC, micro, Discord, musique), avec la forme d'onde.
  - **Ciseaux** : clique sur un morceau pour le couper à cet endroit (ou S pour couper à la tête de lecture).
  - Clique sur un morceau pour le choisir, **Suppr** pour le supprimer : la suite se recolle toute seule. **Glisse** un morceau pour changer l'ordre, **tire ses bords** pour le raccourcir.
  - **Détacher le son** : la bande son ne suit plus l'image, tu peux la déplacer, la couper ou la supprimer seule. Supprimer un seul son (le micro par exemple) laisse l'image.
  - **Ajouter** une autre vidéo au bout, ou une **musique** à la tête de lecture.
  - **Volume par morceau** (muet à 200 %, clic droit ou « Morceau choisi ») et une piste entière coupée d'un clic.
  - **Annuler / Rétablir** (Ctrl+Z / Ctrl+Y), zoom (Ctrl + molette), aimant sur la tête de lecture et les bords des morceaux.
  - À l'enregistrement, tous les sons sont mélangés en une piste. Le GIF prend tout le montage.
- Trafic réseau › **En partie** (nouvel onglet) : pendant que tu joues, MyDashboard mesure le ping vers ta box, vers Internet et vers le serveur du jeu, chaque seconde.
  - À la fin de la partie, un **rapport** : le ping moyen, les pertes, et chaque pic de lag avec **où il vient** (ta box, ta ligne ou le serveur du jeu) et ce qui chargeait la connexion à ce moment-là. Une notification te prévient si la partie a eu des soucis.
  - **Tracer le trajet** jusqu'au serveur : chaque étape (ta box, ton opérateur, le trajet, près du serveur) avec son ping et ses pertes, et un verdict sur l'endroit où ça coince.
  - L'adresse du serveur est trouvée toute seule ; tu peux aussi l'écrire et l'enregistrer pour ce jeu.
- Système › **Programmes** (nouvel onglet) : ce qui tourne, trié par processeur, mémoire, disque ou réseau, avec un bouton **Fermer** (puis **Forcer** s'il ne répond pas). Windows et MyDashboard ne peuvent pas être fermés par erreur.
- Système › **Éteindre quand c'est fini** : trois nouveaux moments pour l'extinction programmée : quand **Steam a fini de télécharger**, quand **une compression ou un envoi est fini** (Colis, Fichiers, Capture), ou après **un temps sans toucher au PC**.
- Système › **Mode jeu** (nouvel onglet) : coche les applis à couper pendant que tu joues (navigateur, Spotify, OneDrive…), un clic pour les fermer et libérer la mémoire, et elles se **relancent toutes seules** à la fin de la partie.
- Notes › **Rappels** : la cloche en haut d'une note, puis « dans 1 heure », « ce soir », « demain à 9:00 »… ou écris le moment toi-même (« demain 18h », « lundi 14h », « 25/12 10h », « dans 2 h »). Une notification arrive à l'heure. Filtre « Rappels » dans la liste.
- Notes › **Listes à cocher** suivies : la liste montre « 2/4 » à côté de chaque note, et un filtre « À faire » garde celles qui ont encore des cases vides.
- Notes › **Recherche** : la liste montre le bout de texte où le mot a été trouvé.
- Notes › **Images dans les notes** : colle une image (Ctrl+V), glisse-la, ou bouton « Image ». Elle est gardée dans la note.
- Notes › **Lire mes notes sur le téléphone** : un QR code à viser, et tes notes s'ouvrent sur le téléphone (même Wi-Fi), avec les cases, les images et les tableaux blancs.
- Veille de sites › **Courbe des prix** : chaque prix surveillé a sa courbe dans le temps, avec le plus bas et le plus haut.
- Veille de sites › **Seuil d'alerte modifiable** sur une page déjà surveillée (« Prévenir quand le prix passe sous… »). Tu es prévenu quand le prix passe sous ton seuil, et à chaque nouvelle baisse en dessous, mais plus quand il remonte un peu tout en restant dessous.

## 0.4.2 — 6 décembre 2026
- Capture › Montage : bouton **Couper ici** (ou la touche X). Le morceau se coupe en deux à la tête de lecture : tu peux enlever un passage au milieu d'un clip, pas seulement au début et à la fin. Les autres morceaux pris dans la même vidéo apparaissent sous la frise.
- Capture : **plus de 60 images par seconde** (75 à 240, selon ce que ton écran affiche). 60 reste le réglage de départ.
- Capture : **clips plus longs**, jusqu'à 30 minutes. La place prise sur le disque est indiquée avant.
- Les clips longs s'enregistrent correctement (au-delà de quelques minutes, le clip pouvait échouer).

## 0.4.1 — 6 décembre 2026
- **Capture** fait beaucoup plus de choses.
- **Clips et vidéo**
  - **Clips automatiques en jeu** : quand un jeu se lance (Steam, Epic, Riot, Xbox, GOG, Ubisoft, EA, Rockstar, Battle.net…), le tampon de clips s'allume tout seul et une petite bannière le confirme par-dessus le jeu. Il s'éteint après la partie. Tu peux ajouter un jeu oublié ou en retirer un.
  - **Ce qui est filmé** : l'écran de ton choix, une seule fenêtre (elle est suivie si elle bouge) ou une zone dessinée à la souris. La taille de la vidéo peut être réduite (1440p, 1080p, 720p).
  - **Son en pistes séparées** : en plus du mélange habituel, le jeu, Discord et ton micro sont rangés chacun sur leur piste, pour les régler au montage.
  - **Micro « appuyer pour parler »** : le micro n'est enregistré que pendant que tu tiens la touche choisie (bouton de souris latéral possible).
- **Mes vidéos**
  - Recherche, filtres (clips, vidéos, favoris, par jeu) et tri (récentes, longues, lourdes). Vignettes plus grandes avec la durée.
  - **Favoris** (étoile) et **renommer** (double-clic sur le nom).
  - **Partager en un clic** : copier le fichier pour le coller dans Discord, le réduire sous 10, 50 ou 500 Mo puis le copier, ou l'envoyer (Gofile, Litterbox, Catbox) et copier le lien.
  - **Ménage automatique** : au-delà de la place choisie (20 à 200 Go), les plus vieilles vidéos partent à la corbeille. Les favoris ne sont jamais touchés.
- **Montage** (bouton « Monter »)
  - Couper un passage avec deux poignées sur une frise d'images, avec aperçu de la vidéo.
  - Coupe rapide sans perte, ou coupe à l'image près.
  - Mettre plusieurs clips bout à bout.
  - Faire un GIF (taille et fluidité au choix, poids estimé avant).
- **Images** (nouvel onglet, la capture d'écran de Colis y a déménagé)
  - Capture d'une zone, d'une fenêtre, de l'écran entier, de la **fenêtre active** (Alt + Impr. écran) ou **défilante** : une page web ou une conversation qui défile toute seule et est recollée en une seule image (Ctrl + Alt + Impr. écran).
  - **Annoter** avant d'envoyer : flèches, cadres, crayon, surligneur, texte, numéros, flou, recadrage, puis copier, enregistrer ou partager en lien.
  - **Lire le texte d'une image** avec la reconnaissance de Windows. Tout se fait sur le PC, rien n'est envoyé.
  - La galerie de tes captures, et un clic sur la vignette qui s'affiche après une capture ouvre l'annotation.

## 0.4.0 — 6 décembre 2026
- Tous les raccourcis clavier se choisissent librement : clique sur la touche affichée, puis appuie sur la combinaison que tu veux (Échap annule, Retour arrière n'en met aucune, « Par défaut » remet celle d'origine).
  - Capture d'écran de Colis, clip, vidéo et pipette de Capture, note rapide de Notes, « marquer un problème » de Surveille Rust.
  - Nouvelle section **Raccourcis clavier** dans les Réglages qui les regroupe tous.
  - Ctrl + 1 à 9 pour ouvrir les outils peut passer en Alt + 1 à 9, ou être coupé.
  - Si une combinaison est déjà prise par un autre logiciel ou par un autre raccourci de MyDashboard, c'est dit juste en dessous.
  - Une touche seule (une lettre, un chiffre) est refusée pour ne pas gêner quand tu écris ; F1 à F24, Impr. écran et Pause restent permises seules.

## 0.3.9 — 6 décembre 2026
- Suggestions : le bouton « Je suis l'admin » est maintenant en haut, à côté d'« Actualiser », et ses réglages s'ouvrent juste en dessous.

## 0.3.8 — 6 décembre 2026
- Nouveau module **Suggestions** : les idées d'amélioration de MyDashboard, en commun entre tous ceux qui l'utilisent.
  - Proposer une idée, une amélioration ou un bug, avec l'outil concerné, des détails et une capture d'écran (Ctrl+V après Windows + Maj + S, ou une image).
  - Voter pour les idées des autres : les plus votées passent en premier.
  - En discuter dans les commentaires.
  - L'admin indique où en est chaque idée (nouvelle, à l'étude, prévue pour telle version, faite, pas retenue) et peut y répondre.
  - Filtres, tri (plus votées, récentes, dernière activité) et recherche ; un point signale ce qui a changé depuis ta dernière visite.
  - Une alerte quand ton idée avance ou reçoit un commentaire.
- « Tout cocher / Tout décocher » là où il manquait : Formatage (tes fichiers, sauvegardes de jeux, autres dossiers), PC à Jour (mises à jour à installer), Optimisation (applications préinstallées), restes après une désinstallation, et fichiers d'un mod dans Garage.
- Formatage : la case à cocher ne chevauche plus l'icône du dossier.

## 0.3.7 — 6 décembre 2026
- **Formatage › Formater un disque** : les lecteurs bloqués ont maintenant une solution.
  - **MyDashboard est dessus** : « Libérer ce lecteur » recopie MyDashboard sur C: (dans le dossier des programmes), fait pointer tes raccourcis dessus et le relance directement sur cet onglet. Tes réglages ne bougent pas.
  - **Windows y garde sa mémoire virtuelle** : « Déplacer la mémoire virtuelle sur C: » (autorisation de Windows, puis un redémarrage), et le lecteur se formate ensuite normalement.
  - **Le lecteur de Windows** : « Réinstaller Windows proprement » explique les deux façons de faire : « Réinitialiser ce PC » (sans clé USB, avec un bouton qui l'ouvre) ou la clé USB d'installation, après avoir tout sauvegardé dans « Avant ».

## 0.3.6 — 6 décembre 2026
- **Qualité de connexion**, **PC à Jour › Réseau** et **Surveille Rust** : la bonne carte réseau est choisie, celle qui sort vraiment vers Internet. Avant, une carte virtuelle comme Radmin VPN, Hamachi ou ZeroTier pouvait être prise à la place du Wi-Fi, et les mesures vers « la box » partaient alors dans le VPN.

## 0.3.5 — 6 décembre 2026
- **Veille de sites**, choix du prix plus clair :
  - le prix du produit est trouvé tout seul (sur Amazon, le prix affiché à côté du bouton d'achat), proposé en premier et déjà coché ;
  - sans données produit, le montant écrit le plus souvent sur la page est proposé en premier ;
  - un seul choix par montant (fini les dix « 549,99 € » les uns sous les autres) ;
  - les autres prix sont rangés sous « Choisir un autre prix de la page » ;
  - les assurances, la livraison, les filtres « Moins de 10 € » et le paiement en 4 fois sont marqués « à côté du produit » et mis à la fin ;
  - un « prix » caché dans le code de la page, absent du texte, n'est plus pris pour le prix du produit.
- **Trafic réseau › Qualité de connexion** :
  - nouveau **test de débit** (réception, envoi, temps de réponse) en 20 secondes sur le serveur Cloudflare le plus proche, avec un avis en clair et les tests précédents ;
  - en Wi-Fi, le verdict le dit : « Le souci vient du Wi-Fi, pas de la ligne », avec la force du signal et la bande (2,4 ou 5 GHz) ;
  - fini les fausses alertes « le souci est chez toi » : un seul ping perdu pendant le test de 30 secondes ne suffit plus, et une box qui ignore certains pings sans gêner Internet n'est plus comptée comme un problème ;
  - les mesures en continu sont mises en pause pendant le test de débit.

## 0.3.4 — 6 décembre 2026
- Nouveau module **Notes** : un carnet de pages qui s'enregistrent toutes seules.
  - **Notes** : titres, gras, italique, surligneur, listes, cases à cocher (un clic coche et barre la ligne), date du jour.
  - **Tableaux blancs** :
    - dessin à main levée (stylo, surligneur, gomme, 8 couleurs) ;
    - rectangles, cercles, traits et flèches qui restent accrochées aux formes, avec du texte dedans ;
    - post-it de couleur et images (Ctrl+V ou glisser depuis l'Explorateur) ;
    - grille, aimant et cotes en mètres (« 1 carreau = 0,5 m ») pour faire le plan d'une pièce ou d'une base ;
    - zoom, toile infinie, annuler / rétablir, raccourcis clavier (P stylo, R rectangle, A flèche, N post-it…).
  - Rangement : dossiers, couleurs, pages épinglées en haut, recherche dans tout le carnet (sans se soucier des accents).
  - Export d'une page en image PNG ou en PDF (texte aussi pour les notes), ou « Envoyer avec Colis ».
  - **Note rapide** : Ctrl+Alt+N, de n'importe où, ou par le menu de l'icône près de l'horloge, ouvre une petite fenêtre. Le texte s'ajoute, daté, à la page « Notes rapides ».
  - Une page supprimée part dans la corbeille de Windows. Le carnet est sauvegardé avec tes réglages par Formatage.

## 0.3.3 — 6 décembre 2026
- PC à Jour, carte Wi-Fi ou réseau qui plante : MyDashboard cherche le pilote exact de ta carte chez Microsoft (catalogue officiel des pilotes, retrouvé par l'identifiant de la puce : Intel, Realtek, MediaTek, Qualcomm…).
  - S'il en trouve un plus récent, la ligne affiche sa version et sa date, et « Réparer » le télécharge et l'installe tout seul avant de réparer la carte. Plus besoin de chercher sur Internet.
  - Le bouton « Pilote exact » ouvre directement la page des pilotes de ta carte, si tu préfères le faire à la main.
  - Pour les cartes Intel sans pilote dans le catalogue, « Pilote Intel » ouvre directement la page du pilote Wi-Fi d'Intel.
- PC à Jour : les boutons « Relancer » et « Réparer » sont descendus dans le cadre du résumé, pour laisser la place aux nouveaux onglets.

## 0.3.2 — 6 décembre 2026
Nouveautés reprises du PC à Jour d'un ami.
- PC à Jour › **Optimisation** (nouvel onglet) :
  - « Mode Turbo » applique d'un coup les réglages sûrs qui ne demandent pas l'administrateur : transparences, animations, Mode Jeu de Windows, enregistrement Xbox en fond coupé, publicités du menu Démarrer, plan d'alimentation hautes performances.
  - Chaque réglage s'active ou se coupe un par un. D'autres demandent l'accord de Windows : télémétrie au minimum, Widgets neutralisés, algorithme de Nagle (latence réseau), planification GPU matérielle (HAGS).
  - L'état d'origine est sauvegardé avant chaque changement. « Tout rétablir » remet tout comme avant.
  - Applications préinstallées (Candy Crush, Clipchamp, Actualités…) : coche puis « Désinstaller la sélection ». Jamais Xbox, Store, Photos ni Calculatrice.
  - Profils par jeu : ajoute le .exe d'un jeu. Quand il se lance, MyDashboard lui donne la priorité, ralentit les applis de fond (navigateurs, Spotify, lanceurs…) et peut le garder sur les cœurs performants. Tout est remis comme avant à sa fermeture. Rien n'est jamais fermé : Discord et les appels restent actifs.
- PC à Jour › **Activation** (nouvel onglet) : état des licences Windows et Office, clé d'origine gravée dans le BIOS (avec « Copier »), et saisie d'une clé que tu possèdes.
- PC à Jour › Démarrage : bouton « BIOS », qui redémarre le PC directement dans l'écran du BIOS / UEFI.
- Espace disque › Nettoyer : nouvelle section « Registre et périphériques ».
  - Elle retrouve les entrées du registre laissées par des programmes déjà désinstallés, et les périphériques fantômes (manettes, casques, clés USB, écrans débranchés dont Windows garde la trace).
  - Coche, puis « Corriger la sélection » : point de restauration, et chaque clé sauvegardée en .reg avant d'être retirée (bouton « Sauvegardes du registre »).
  - Nouveau bouton « Simuler » : montre ce que le nettoyage ferait, sans rien toucher.
- Mon PC :
  - chaque pièce (processeur, carte mère, RAM, carte graphique, écrans, disques, réseau, son) a un lien « Fiche » vers le site du fabricant, et « Pilotes » pour Intel, NVIDIA, AMD et Realtek ;
  - périphériques en détail : souris, claviers, manettes, casques, webcams, imprimantes, en USB et Bluetooth, avec leur fabricant ;
  - ligne « Prérequis Windows 11 » : TPM 2.0, UEFI et Secure Boot en place ou non, et quoi régler dans le BIOS.
- PC à Jour, réparation Wi-Fi : les réseaux Wi-Fi enregistrés sont gardés quand la carte est réinstallée. Sans ça, Windows pouvait dire « Impossible de se connecter à ce réseau » après la réparation. La marche à suivre le rappelle aussi : redémarrer, puis « Oublier » le réseau si besoin.

## 0.3.1 — 6 décembre 2026
- Fichiers › Convertir prend aussi les documents :
  - Word (DOC, DOCX), texte (TXT, RTF) et LibreOffice Writer (ODT) → PDF, Word, LibreOffice, ancien Word, RTF ou texte ;
  - Excel (XLS, XLSX), CSV et LibreOffice Calc (ODS) → PDF, Excel, LibreOffice, ancien Excel ou CSV (point-virgule, s'ouvre bien dans Excel) ;
  - PowerPoint (PPT, PPTX) et LibreOffice Impress (ODP) → PDF, PowerPoint, LibreOffice ou ancien PowerPoint ;
  - PDF → Word, LibreOffice ou texte, pour le retoucher (la mise en page peut bouger un peu).
- Les documents sont convertis par LibreOffice, gratuit. S'il n'est pas sur le PC, il est installé une seule fois au premier clic sur Convertir (environ 350 Mo, Windows demande l'autorisation).
- PC à Jour : une carte Wi-Fi ou réseau qui plante, ou que Windows marque en panne, se répare en un clic.
  - Coche la ligne puis « Réparer » : MyDashboard empêche Windows de la mettre en veille, réinstalle son pilote proprement et vide le cache réseau. Redémarre ensuite.
  - « Pilote Intel » ouvre l'assistant d'Intel, et « Pilotes Windows Update » ouvre les pilotes proposés par Windows. Plus de renvoi vers le Gestionnaire de périphériques sans explication.
  - « Comment faire » explique la marche à suivre si le problème revient.

## 0.3.0 — 6 décembre 2026
- Une cloche à côté du nom MyDashboard, en haut de la barre latérale. Toutes les alertes des outils y arrivent :
  - un disque qui lâche ;
  - un site surveillé qui change ;
  - une batterie presque vide ;
  - un serveur qui plante ou qui est relancé ;
  - une température trop haute.
- La pastille rouge compte les alertes pas encore vues. Un clic sur une alerte ouvre l'outil concerné ; la croix l'efface ; « Tout effacer » vide la liste.
- Nouvelles alertes :
  - un serveur de jeu planté ou relancé tout seul ;
  - le processeur (96 °C ou plus) ou la carte graphique (88 °C ou plus) trop chauds pendant plus d'une minute en jeu, quand le suivi des températures enregistre.
- Réglages › Fenêtre : « Lancer MyDashboard avec Windows, rangé près de l'horloge ».
  - Aucune fenêtre ne s'ouvre au démarrage : MyDashboard surveille en fond et prévient par une bulle.
  - Un clic sur l'icône l'ouvre. Le clic droit propose les alertes, les outils et « Quitter ».
- Formatage, onglet Avant : « Tes réglages MyDashboard » est sauvegardé avec le reste.
  - Il comprend ta barre, tes favoris, tes sites surveillés, tes serveurs, l'historique de Colis, tes identités Masque, la connexion Discord de Régie et Garage.
  - Dans l'onglet Après, « Remettre mes réglages » les remet en place puis redémarre MyDashboard.
  - Les identités de Masque sont lisibles dans la sauvegarde, pour pouvoir les remettre sur un Windows neuf : garde-la pour toi.

## 0.2.9 — 6 décembre 2026
- Chaque outil a maintenant sa propre couleur, bien distincte des autres : rouge pour Capture, orange pour Surveille Rust, ambre pour Espace disque, jaune pour Fichiers, vert citron pour Batteries, vert pour PC à Jour, émeraude pour Colis, turquoise pour Santé des disques, cyan pour Veille de sites, bleu ciel pour Trafic réseau, bleu pour Serveurs, indigo pour Mon PC, violet pour Formatage, fuchsia pour Masque, rose pour Garage et framboise pour Système. Toute la page prend la couleur de l'outil ouvert.
- Accueil, bouton « Personnaliser » :
  - glisse les tuiles (ou utilise les flèches) pour choisir l'ordre des outils. Il est le même dans la barre de gauche ;
  - l'étoile met un outil en favori : il passe tout en haut de la barre (section « Favoris ») et de l'accueil ;
  - décoche « Dans la barre » pour enlever un outil de la barre de gauche. Il reste à l'accueil et continue de marcher.

  Un bouton remet tout comme à l'origine.
- Directement dans la barre de gauche : glisse un outil vers le haut ou le bas pour changer sa place (un trait jaune montre où il va tomber ; le poser parmi les favoris le met en favori). Le clic droit sur un outil permet de le mettre en favori, de le monter, de le descendre ou de l'enlever de la barre.
- Barre de gauche : un lien « Personnaliser » en bas, qui indique combien d'outils sont cachés. Les raccourcis Ctrl+1 à Ctrl+9 suivent le nouvel ordre.
- Serveurs : chaque jeu est représenté par sa vraie icône Steam (celle de ta bibliothèque) au lieu de deux lettres. Elle est prise dans Steam sur ton PC, sinon téléchargée une seule fois.
- Formatage, onglet Avant :
  - « Où ranger la sauvegarde » : chaque disque a sa carte, avec la place libre et une étiquette (clé USB, conseillé, va lâcher).
    - Une clé USB ou un disque externe branché pendant que la page est ouverte apparaît tout seul.
    - Avertissements : pas assez de place, clé en FAT32 (fichiers de plus de 4 Go impossibles), même disque que Windows.
  - « Quoi sauvegarder » est rangé en groupes, chaque élément avec sa taille et le total en haut :
    - tes fichiers ;
    - les sauvegardes de jeux (Saved Games, LocalLow pour les jeux Unity) ;
    - « Aussi effacés par le formatage » : les dossiers de C: qu'on oublie (par exemple les parties Project Zomboid dans ton dossier utilisateur, CurseForge, des projets), avec un bouton « Ajouter un dossier… » ;
    - de quoi retrouver ton PC (applis, pilotes, Wi-Fi).
  - Un rappel liste ce qui est à faire soi-même : la synchronisation des navigateurs et les mots de passe des comptes.
- Formatage, la liste de tes applis :
  - « Choisir » ouvre toutes tes applis en pastilles, rangées en quatre groupes : celles qui se réinstallent seules, les jeux Steam, les pilotes et outils du matériel, et les autres.
  - Un clic sur une pastille la garde ou l'écarte. Chaque groupe a ses liens « Tout » / « Rien ». Seules les applis gardées sont mises dans la sauvegarde.
  - La flèche d'une appli l'installe ou la télécharge tout de suite :
    - une appli du catalogue Windows s'installe sans fenêtre ;
    - un jeu Steam se lance dans l'installation de Steam ;
    - sinon, le site de l'éditeur s'ouvre, ou une recherche « où le télécharger ».
  - Les applis installées autrement (Discord, Brave, Visual Studio Code, WinRAR…) sont cherchées par leur nom dans le catalogue Windows. Celles qu'il connaît passent dans « se réinstallent seules ».
- Formatage, onglet Après : les applis à réinstaller à la main sont rangées de la même façon, et un clic propose ces mêmes choix (Steam, site de l'éditeur, recherche).

## 0.2.8 — 6 décembre 2026
- Trafic réseau, nouvel onglet « Qualité de connexion » : un ping par seconde vers ta box et vers Internet. Il dit d'où vient un souci (chez toi entre le PC et la box, ou sur la ligne), note chaque coupure avec son heure, et garde un résumé de chaque journée sur 7 jours. Il y a aussi un test rapide de 30 secondes.
- Santé des disques : bouton « Tester la vitesse » sur chaque disque (lecture, écriture, temps d'accès), comparé à la vitesse normale du disque et à ses tests précédents, pour repérer un disque qui ralentit. Le test est désactivé sur un disque qui lâche.
- Nouvelle page « Batteries » : le casque SteelSeries Arctis Nova 3P/3X, les manettes Xbox, les appareils Bluetooth et la batterie d'un PC portable, avec une estimation du temps restant et une alerte quand une batterie devient faible (seuil réglable).
- Colis, nouvel onglet « Téléphone » : un QR code à viser avec le téléphone pour télécharger des fichiers du PC par le Wi-Fi. Rien ne passe par Internet et il n'y a pas de limite de taille. Le téléphone peut aussi envoyer ses photos et vidéos vers le PC (dans Téléchargements\MyDashboard).
- Nouvelle page « Formatage », pour réinstaller Windows sans rien perdre. Elle prévient si le démarrage du PC dépend d'un autre disque que celui de Windows.
- Avant : choisis un disque où ranger la sauvegarde. Elle garde la liste de tes applis, tes pilotes, tes réseaux Wi-Fi et tes dossiers (Bureau, Documents, Images, Vidéos, Musique, Téléchargements). Une copie interrompue reprend là où elle s'était arrêtée.
- Après : MyDashboard retrouve la sauvegarde tout seul.
  - Il réinstalle les applis l'une après l'autre, sans fenêtre à valider, et liste celles à réinstaller à la main avec un bouton pour les chercher.
  - Il remet chaque dossier sans rien écraser : si un fichier existe déjà sur le PC, la version la plus récente est gardée.
  - Il remet aussi les pilotes et le Wi-Fi.
- Clé USB : fabrique une clé d'installation de Windows à partir d'un ISO. Elle démarre sur tous les PC récents, et le gros fichier de Windows est découpé si besoin. Seules les clés USB sont proposées, jamais un disque du PC.
- Formater un disque : formate un lecteur (NTFS, exFAT ou FAT32) ou efface un disque entier. Pour confirmer, il faut taper la lettre ou le numéro du disque. Les disques de Windows, du démarrage et de MyDashboard sont bloqués.

## 0.2.7 — 6 décembre 2026
- Nouvelle page « Santé des disques » : pour chaque disque, un verdict clair (en bonne santé, à surveiller, va lâcher), ce qu'il faut faire, et le détail (secteurs abîmés, usure des SSD, heures d'allumage, température, erreurs de câble, erreurs du journal de Windows).
- « Vérification détaillée » : lit ce que chaque disque sait de lui-même (demande l'autorisation administrateur). Chaque lecture est gardée pour voir si un disque empire d'un jour à l'autre.
- MyDashboard prévient tout seul quand de nouvelles erreurs de disque apparaissent.
- Fichiers, onglet Convertir : refait en trois étapes numérotées (1. choisis les fichiers, 2. choisis le format, 3. lance la conversion), avec une grande zone où glisser ses fichiers, le nom que prendra chaque fichier, une phrase qui résume ce qui va se passer et un bouton pour ouvrir le résultat. Les réglages de taille et de qualité sont rangés dans « Plus de réglages ».

## 0.2.6 — 6 décembre 2026
- Nouvelle page « Fichiers », avec trois outils.
- Renommer : des dizaines de fichiers d'un coup. Remplacer un mot (ou une expression régulière), ajouter au début ou à la fin, changer les majuscules, numéroter, ajouter la date de prise de vue des photos (ou de modification), changer l'extension. Un aperçu montre chaque nouveau nom avant de valider, les soucis (nom déjà pris, caractère interdit) sont en rouge, et le dernier renommage peut être annulé.
- Convertir : images (JPG, PNG, WebP, icône ICO, BMP, GIF, TIFF, avec réduction de taille), vidéos (MP4, MKV, WebM, GIF animé, ou juste le son) et sons (MP3, WAV, FLAC, OGG, M4A, Opus). Le fichier converti est rangé à côté de l'original, qui n'est pas touché. Les photos de téléphone sont remises à l'endroit.
- Fichier bloqué : glisse un fichier (ou un dossier) que Windows refuse de supprimer, et MyDashboard dit quel programme le tient ouvert, avec un bouton pour le fermer (proprement ou de force), puis pour le mettre à la corbeille.
- Nouvelle page « Système », avec deux outils.
- Extinction programmée : éteindre, redémarrer ou mettre en veille le PC dans un moment, à une heure précise, quand les téléchargements sont finis (la connexion redevient calme) ou quand un programme se ferme. Une minute avant, une petite fenêtre laisse annuler.
- Plantages : les écrans bleus, arrêts brutaux, jeux et applis plantés, soucis de carte graphique, de matériel et de disques des 7 derniers jours à 3 mois, expliqués en clair avec la cause probable (pilote NVIDIA, overlay, RAM…) et quoi faire. Les incidents qui reviennent sont regroupés.
- Nouvelle page « Veille de sites » : colle l'adresse d'une page et MyDashboard prévient (notification Windows) quand elle change. Trois façons de surveiller : un prix (choisi parmi ceux trouvés sur la page, avec un seuil « seulement sous 150 € » si tu veux), un texte qui apparaît ou disparaît (« Rupture de stock », « Ajouter au panier »…), ou toute la page (avec les lignes ajoutées et enlevées). Vérification de 15 minutes à 1 jour, tant que MyDashboard est ouvert, avec un historique des changements.
- Nouvelle page « Capture », avec trois outils.
- Clips de jeu : une fois allumé, MyDashboard garde en continu les 15 secondes à 5 dernières minutes de l'écran et du son ; Alt+F10 en fait un clip sans quitter le jeu (nommé d'après le jeu, avec une petite vignette pour confirmer). L'image est encodée par la carte graphique (NVIDIA, AMD ou Intel), donc presque aucun impact en jeu.
- Vidéo de l'écran : Alt+F9 lance et arrête un enregistrement de l'écran, sans limite de durée, avec le son du PC et/ou le micro. Les vidéos se retrouvent dans l'onglet « Mes vidéos » (vignettes, lecture, réduction pour Discord avec Colis, corbeille).
- Pipette, loupe et règle : Ctrl+Alt+P fige l'écran avec une loupe ; un clic copie la couleur (#RRGGBB), glisser mesure en pixels. Les couleurs prises sont gardées, copiables en HEX, RGB ou HSL.

## 0.2.5 — 5 décembre 2026
- Serveurs : les ports déjà pris par un autre appareil de la maison sont repérés tout seuls, plus besoin de les chercher et de les noter.
- Freebox : un bouton « Autoriser sur la Freebox » (une seule fois, à valider avec la flèche sur l'écran du Freebox Server) permet à MyDashboard de lire toutes les redirections de ports de la box, même celles faites à la main. Il ne modifie rien dans la box.
- Toutes les box (Orange, Bouygues, SFR…) : MyDashboard demande aux appareils du réseau, et à ton adresse Internet, si un serveur de jeu répond déjà sur ces ports. Un serveur déjà allumé ailleurs est repéré et ses ports évités.
- Les nouveaux serveurs prennent automatiquement des ports libres ; un port pris n'est jamais ouvert sur la box, et la page dit pourquoi et vers quel appareil il part.
- Pour ouvrir les ports à la main, la page indique où aller selon la box (Freebox, Livebox, Bbox, box SFR ou autre).
- La ligne « Ports déjà pris » reste là pour noter un serveur éteint que rien ne peut voir.

## 0.2.4 — 5 décembre 2026
- Serveurs : MyDashboard ne prend plus jamais un port déjà utilisé par un autre appareil de la maison. Une ligne « Ports déjà pris » en haut de la page Serveurs permet de noter ceux d'un autre serveur (par exemple 2456-2458 pour un Valheim sur un autre PC) ; les nouveaux serveurs les évitent et ils ne sont jamais ouverts sur la box.
- Avant d'ouvrir des ports sur la box, MyDashboard vérifie qu'aucune redirection ne les envoie déjà vers une autre machine ; si c'est le cas, il n'ouvre rien et le dit.
- Un serveur refuse de démarrer si son port est déjà utilisé par un autre programme de ce PC (au lieu de planter).
- Valheim : arrêt propre corrigé (le monde est bien enregistré avant l'arrêt, en quelques secondes, au lieu d'un arrêt forcé), et « en ligne » affiché seulement quand le monde est vraiment prêt.
- Pare-feu : la règle créée au premier démarrage est vérifiée pour de bon.

## 0.2.3 — 5 décembre 2026
- Nouvelle page « Serveurs » : héberge tes serveurs de jeux sur ce PC. Rust, Project Zomboid, Valheim, Palworld, Enshrouded, 7 Days to Die, Satisfactory, Ark: Survival Ascended, Counter-Strike 2, Garry's Mod et V Rising.
- Installation en un clic avec SteamCMD (l'outil officiel de Valve), avec la progression ; mise à jour du serveur avec le même bouton.
- Le serveur tourne sans fenêtre : sa console s'affiche dans la page, avec un champ pour taper des commandes quand le jeu le permet.
- Arrêt propre (le monde est sauvegardé avant), relance automatique s'il plante, et il continue de tourner si tu fermes MyDashboard.
- Au premier démarrage, Windows demande l'accord pour ouvrir son pare-feu au serveur, pour éviter que sa fenêtre surgisse en pleine partie.
- Page « Réglages » de chaque serveur : nom, mot de passe, joueurs, carte ou monde, port, et les options principales de chaque jeu (difficulté, PvE, multiplicateurs, mode de jeu CS2, horde de 7 Days…).
- Mods : ceux que le serveur télécharge lui-même se règlent dans la page (Workshop pour Zomboid, CurseForge pour Ark, collection Workshop pour Garry's Mod), et un bouton ouvre le dossier des mods pour 7 Days, Rust, Valheim, Garry's Mod et V Rising.
- Pour tout le reste : la liste des fichiers de config du jeu, à ouvrir en un clic, et la ligne de lancement du serveur (mots de passe masqués).
- Accès depuis Internet : l'adresse à donner aux potes (avec la façon de rejoindre selon le jeu) et un bouton pour la copier.
- Ouverture des ports sur la box en un clic (UPnP), ou automatiquement au démarrage du serveur avec fermeture à l'arrêt. Si la box refuse, la page explique quels ports ouvrir à la main et vers quelle adresse.
- Alerte si ta connexion n'a pas d'adresse publique à elle (CGNAT ou deux box à la suite), où les potes ne pourraient pas entrer même ports ouverts.
- Sauvegardes du monde : un bouton « Sauvegarder maintenant », une sauvegarde automatique toutes les 1 à 24 heures et une à chaque arrêt. Si le jeu le permet, le serveur enregistre d'abord la partie en cours.
- Restauration d'une sauvegarde en un clic (serveur arrêté) ; le monde actuel est gardé de côté avant, pour pouvoir revenir en arrière. Les plus anciennes sont effacées toutes seules (tu choisis combien en garder).
- Redémarrage quotidien à l'heure choisie, avec mise à jour du serveur au passage ; les joueurs sont prévenus 5 minutes puis 1 minute avant quand le jeu le permet.
- Joueurs : la liste des connectés (avec ping et temps de jeu) se met à jour toute seule pour Rust, Project Zomboid, Palworld, 7 Days to Die, Ark, Counter-Strike 2 et Garry's Mod.
- Expulser ou bannir un joueur en un clic, et le débannir plus tard depuis la liste des bannis. Message à tous les joueurs depuis la page.
- Pour les jeux qui ne donnent pas la liste (Valheim, Enshrouded, Satisfactory, V Rising), la page explique comment gérer les joueurs.
- Page « Mods » pour chaque serveur : installation en un clic du chargeur de mods (Oxide pour Rust, BepInEx pour Valheim et V Rising, Metamod + CounterStrikeSharp pour CS2), remis tout seul après chaque mise à jour du jeu quand il le faut.
- Recherche et installation des plugins Rust depuis uMod, et des mods Valheim / V Rising depuis Thunderstore (en collant le lien du mod, dépendances comprises).
- Ajout d'un mod depuis un fichier (zip ou fichier du mod) pour Rust, Valheim, V Rising, CS2, 7 Days to Die, Garry's Mod et Palworld, rangé au bon endroit.
- Liste des mods installés avec leur version : les mettre de côté sans les effacer, les réactiver, ou les retirer (corbeille).

## 0.2.2 — 5 décembre 2026
- Nouvelle page « Trafic réseau » : qui utilise ta connexion, en direct. Débit reçu et envoyé de chaque programme, total depuis le début, serveur principal contacté, courbe des 2 dernières minutes.
- Tu choisis quand elle tourne : un interrupteur pour l'allumer ou l'éteindre, et une pause automatique pendant les jeux plein écran (allumée par défaut, par prudence avec les anti-triche). MyDashboard lit seulement les compteurs de Windows, comme le Gestionnaire des tâches : aucun pilote, rien n'est bloqué.
- « Pendant tes parties » : si tu enlèves la pause, MyDashboard note ce que les autres programmes ont téléchargé ou envoyé pendant que tu jouais (mises à jour Steam, OneDrive…).
- Accueil : nouvelle rubrique « Autres applis maison » avec PasseMain. Un bouton le télécharge, l'installe (avec un raccourci sur le bureau) et le lance ; ensuite le même bouton l'ouvre.

## 0.2.1 — 5 décembre 2026
- Mon PC : nouvel onglet « Suivi en jeu ». Il enregistre les températures (processeur, carte graphique, boîtier, RAM, SSD), les ventilateurs et la consommation pendant que tu joues, une mesure toutes les 2 secondes, même MyDashboard rangé.
- Courbes à survoler pour chaque partie, chiffres clés et conseils : processeur trop chaud, ventilateur qui ne force pas, ventirad dépassé, boîtier mal aéré, pâte thermique de la carte graphique…
- Option pour démarrer tout seul quand un jeu plein écran tourne, et s'arrêter 3 minutes après l'avoir quitté.
- Capteurs : les seuils d'alerte des SSD ne sont plus affichés comme des températures.

## 0.2.0 — 5 décembre 2026
- Nouvelle page « Mon PC » : la fiche complète du PC, façon Speccy. Processeur, carte mère et BIOS, mémoire (barrettes, vitesse, canaux), carte graphique, écrans, disques et partitions, Windows, réseau, son et périphériques.
- En direct : charge de chaque thread et fréquence réelle du processeur, RAM utilisée, charge, température, mémoire et ventilateurs de la carte graphique.
- Conseils quand quelque chose cloche : RAM pas à sa vitesse (EXPO/XMP), écran pas à sa fréquence ou branché sur la mauvaise sortie, BIOS ancien, disque fatigué…
- « Santé des disques » lit la température, l'usure et les heures de marche des disques (demande les droits administrateur).
- La fiche se copie ou s'enregistre en texte, pour la donner à quelqu'un qui t'aide.
- Capteurs (facultatif) : température du processeur, ventilateurs, tensions et consommation, grâce à LibreHardwareMonitor rangé dans MyDashboard. « Activer les capteurs » installe une seule fois le pilote PawnIO (avec ton accord), ensuite ça marche tout seul quand la page est ouverte. Se désactive au même endroit.

## 0.1.9 — 5 décembre 2026
- Garage (mods GTA V) est maintenant masqué par défaut sur une nouvelle installation, comme Régie et Surveille Rust : il s'active dans Réglages. Rien ne change si tu l'avais déjà.

## 0.1.8 — 5 décembre 2026
- Correctif : la 0.1.7 ne s'ouvrait plus après la mise à jour (plantage au lancement, sur l'accueil des nouveautés). MyDashboard s'ouvre de nouveau.
- Si une page plante au lancement, MyDashboard s'ouvre quand même (et l'erreur est notée dans le journal).

## 0.1.7 — 5 décembre 2026
- PC à Jour a un mode « Démarrage » : tout ce qui se lance avec Windows (registre, dossier Démarrage, applis du Store), avec un conseil pour chacun : à garder, peut attendre, ou à voir.
- Un interrupteur par programme, ou « Couper ceux qui peuvent attendre » en un clic (lanceurs de jeux, messageries, navigateurs qui se pré-lancent, télémétrie…).
- Rien n'est supprimé : c'est le même réglage que le Gestionnaire des tâches, et tout se remet d'un clic.
- PC à Jour a aussi un mode « Désinstaller » : tous les programmes et applis du Store, triés par taille (ou nom, date), avec une recherche.
- Chaque programme part par son propre désinstalleur ; ensuite MyDashboard cherche ce qu'il a laissé (dossier d'installation, réglages dans AppData / ProgramData) et tu choisis quoi mettre à la Corbeille. Un dossier encore utilisé par un autre programme n'est jamais proposé.
- Et un mode « Réseau » : en 10 secondes, ping vers la box et vers Internet, réponse du DNS, état du câble ou du Wi-Fi, avec un verdict clair (d'où vient le problème : PC et box, ou après la box).
- « Ping en direct » trace la box et Internet toutes les demi-secondes : laisse-le tourner pendant une partie pour voir un lag au moment où il arrive. Mesure du débit sur demande, vidage du cache DNS, résumé à copier.
- Garage a un onglet « Parties » : tes parties du mode histoire (mission, avancement, date) et leurs copies. Une copie se fait toute seule avant chaque partie lancée par Garage et à l'ouverture si elles ont changé (les 30 dernières sont gardées), ou à la main avec un nom.
- « Remettre » restaure une copie ; tes parties du moment sont copiées juste avant, pour pouvoir revenir en arrière. Utile avant d'installer un gros mod.

## 0.1.6 — 5 décembre 2026
- Colis a un mode « Capture » : une zone (tu glisses), une fenêtre (tu cliques dessus) ou l'écran entier, tout de suite ou dans 3 ou 5 secondes.
- Ctrl + Impr. écran marche n'importe quand, même MyDashboard en fond : tu choisis la zone, l'image est copiée, prête à coller dans Discord. Au choix, Colis peut plutôt la mettre en ligne et copier son lien (valable 3 jours).
- Toutes les captures sont gardées dans Images › Captures, avec un aperçu des dernières pour les copier, les partager ou les envoyer avec Colis.
- Espace disque a un mode « Doublons » : il compare le contenu des fichiers (Téléchargements, Bureau, Documents, Images, Vidéos, tes autres disques ou le dossier de ton choix) et regroupe les copies identiques.
- Pour chaque groupe, l'original est proposé (pas la copie « (1) » ni celle des Téléchargements) ; les autres partent à la Corbeille en un clic. Un exemplaire reste toujours.
- Windows, les programmes, les jeux et les dossiers de projets ne sont jamais parcourus.
- Correction : les boutons Envoyer et Vidéo en haut de Colis ne réagissaient pas au clic.

## 0.1.5 — 5 décembre 2026
- Analyse Disque devient « Espace disque », avec un nouveau mode « Nettoyer » : temporaires, caches des navigateurs, de Discord, Steam et Spotify, miniatures, rapports de plantage, mises à jour Windows déjà installées, restes de pilotes.
- Chaque catégorie montre ce qu'elle libère ; tu coches, tu cliques, c'est fait. Les caches de shaders et la Corbeille sont décochés par défaut.
- Jamais de documents, photos, jeux ou sauvegardes : seulement des caches connus. Ce qui est en cours d'utilisation reste en place.
- Colis a un nouveau mode « Vidéo » : tu glisses un clip, tu choisis la taille (10 Mo pour Discord sans Nitro, 50 Mo, 500 Mo ou autre), tu peux couper le début et la fin, et Colis calcule la meilleure qualité qui rentre.
- Une fois prête : « Copier pour Discord » (tu colles directement dans la conversation), ou envoi avec Colis si elle reste trop grosse. L'originale n'est jamais modifiée.
- Le mode vidéo utilise ffmpeg, téléchargé une seule fois à la première utilisation (environ 150 Mo).

## 0.1.4 — 5 décembre 2026
- Accueil refait : l'état du PC en direct (processeur, mémoire, disque système, allumé depuis).
- Chaque outil montre son état sur sa tuile : liens Colis en ligne, identités, place libre, points à traiter, mods actifs…
- Les nouveautés n'affichent plus que la dernière version (le reste est dans l'historique).
- Barre latérale : chaque outil a son icône à ses couleurs, et la version est affichée en bas.
- Nouveau réglage : la croix peut ranger MyDashboard près de l'horloge (Régie, Surveille Rust ou la boîte mail continuent) ; clic droit sur l'icône pour ouvrir un outil ou quitter.
- Raccourcis Ctrl+1 à Ctrl+9 pour passer d'un outil à l'autre, Ctrl+0 pour les Réglages ; la fenêtre retient sa place.
- Des fichiers lâchés n'importe où sur la fenêtre partent dans l'outil affiché, ou dans Colis.
- Journal des erreurs (Réglages, À propos) pour comprendre un plantage.
- Colis : un fichier ouvert par un autre programme est sauté et signalé au lieu de faire échouer tout le colis ; plus de bascule d'un envoi éphémère vers un lien permanent.
- Masque : un fichier d'identités illisible est mis de côté au lieu d'être écrasé ; l'adresse d'une identité enregistrée n'est plus remplacée sans demander ; la relève ralentit quand la page est cachée.
- Analyse Disque : en analysant un seul dossier, plus de faux conseils (un dossier « AMD » ou « NVIDIA » n'est plus pris pour un reste de pilote).
- PC à Jour : plus de faux « tout est à jour » sans Internet ; l'analyse ne s'arrête plus sur une carte mère inconnue ; fermer l'installation en cours demande confirmation.
- Garage : retour arrière complet si une activation échoue, bibliothèque relue après l'ancien Garage, mods remis si le lancement « jeu propre » est annulé, paquets .oiv piégés bloqués, jamais de suppression définitive en douce.
- Régie : la connexion Discord n'est plus perdue quand Internet saute, plus de fenêtre d'autorisation en boucle ; Régie ne recouvre plus l'écran principal s'il n'y a qu'un écran ou si l'écran 2 est débranché.
- Surveille Rust : la carte graphique qui ne répond plus ne bloque plus la surveillance ; textes du bilan réseau plus justes.
- Mise à jour : plus d'erreur si on clique « Vérifier maintenant » après une mise à jour déjà installée ; « Envoyer vers » marche aussi quand MyDashboard tourne en administrateur.

## 0.1.3 — 4 décembre 2026
- Régie : nouvelle page avec le volume de chaque appli, qui est en vocal sur Discord et les bulles de messages.
- Régie est désactivée par défaut : active-la dans Réglages, section des pages, si tu t'en sers.
- Bouton « Mettre sur l'écran 2 » : Régie passe en plein écran sur ton 2e écran et y range les streams de ton appel ; elle y revient au lancement suivant.
- Surveille Rust : nouvelle page (désactivée par défaut, outil perso) qui enregistre le PC et la connexion pendant une partie de Rust ; Ctrl+F9 marque un lag ou une chute, analysée en comparant aux deux minutes d'avant.
- Les pages masquées par défaut se réactivent dans Réglages, section Pages visibles.
- La connexion Discord de l'ancienne Régie est reprise ; dans ses réglages, « Ouvrir MyDashboard avec Windows » remplace le lancement de l'ancienne Régie.

## 0.1.2 — 4 décembre 2026
- Garage : nouvelle page pour gérer les mods de GTA V (bibliothèque, presets, partie temporaire, jeu propre pour le online).
- Garage reprend directement la bibliothèque de l'ancien Garage ; les deux ne peuvent pas être ouverts en même temps.

## 0.1.1 — 4 décembre 2026
- Historique des mises à jour : toutes les versions et ce qu'elles changent, dans Réglages.
- Après une mise à jour, l'accueil affiche les nouveautés de la version installée.
- Les notes de chaque version apparaissent aussi sur la page GitHub des téléchargements.

## 0.1.0 — 4 décembre 2026
- Première version : un seul logiciel qui regroupe les outils maison, avec une page par outil.
- Colis : compresser des fichiers (mot de passe possible) et les envoyer sur Gofile, Litterbox ou Catbox ; l'historique de l'ancien Colis est repris.
- Masque : identité jetable avec une vraie boîte mail temporaire ; les identités de l'ancien Masque sont reprises.
- Analyse Disque : trouve ce qui remplit un disque et explique quoi libérer sans risque ; nouveau bouton « Un dossier… » pour n'analyser qu'un dossier.
- PC à Jour : vérifie Windows, pilotes, BIOS, réglages de perf, santé, disques et applis ; les éléments ignorés de l'ancien PC à Jour sont repris.
- Mise à jour automatique au lancement (désactivable dans Réglages).
