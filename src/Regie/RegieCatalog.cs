using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MyDashboard.RegieApp
{
    /// <summary>Un genre de widget : son nom, sa famille dans la palette, sa taille d'origine sur la grille de 24.</summary>
    public class WDef { public string Kind, Title, Family; public int W, H; }

    /// <summary>Une entrée de la palette : un genre de widget, déjà réglé (« Mesure » réglée sur le ping, « Action » réglée sur Clip…).</summary>
    public class PalItem { public string Kind, Title, Family, Tip; public Dictionary<string, string> Opt = new Dictionary<string, string>(); }

    /// <summary>Un réglage d'un widget. Type : text, choice (Choices = « valeur|libellé »), file, folder, steps, ou pick:xxx (liste lue au moment d'ouvrir).</summary>
    public class OptDef { public string Key, Label, Type, Hint; public string[] Choices; }

    /// <summary>Le catalogue des petits widgets (ceux qu'on peut poser en plusieurs exemplaires).</summary>
    public static class Widgets
    {
        public const string Act = "act", Heure = "heure", Date = "date", Chrono = "chrono", Rebours = "rebours", Alarme = "alarme", Minuteurs = "minuteurs",
                            TempsJeu = "tempsjeu", Jeu = "jeu", Mesure = "mesure", Courbe = "courbe", VolGen = "volgen", VolApp = "volapp", Debit = "debit",
                            Disque = "disque", Batteries = "batteries", Temoin = "temoin", Serveur = "serveur", Note = "note", Veille = "veille",
                            Meteo = "meteo", Poste = "poste", Texte = "texte", Image = "image", Groupe = "groupe", Morceau = "morceau", Logo = "logo",
                            Salon = "salon", Personne = "personne", Stream = "stream", Mur = "mur", Msgs = "msgs", SrvList = "srvs",
                            Cadre = "cadre", Forme = "forme",
                            Onde = "onde", Anneaux = "anneaux", Mois = "mois", Progres = "progres", Compteur = "compteur", Tirage = "tirage", Ciel = "ciel", Ailleurs = "ailleurs",
                            Lune = "lune", Soleil = "soleil", Diapo = "diapo", Liste = "liste", Pomodoro = "pomo", Rappel = "rappel", SemaineJeu = "semjeu", TopJeux = "topjeux", Derniere = "derniere",
                            Prix = "prix", Score = "score", Roue = "roue", Habitude = "habitude", Gourmands = "gourmands", Clips = "clips", Anniv = "anniv", Heures = "heures", Reflexe = "reflexe",
                            Records = "records", Memo = "memo", Parole = "parole", Ecoutes = "ecoutes", Journal = "journal", Lumiere = "lumiere", Lanceur = "lanceur", Bilan = "bilan";

        static WDef D(string kind, string title, string family, int w, int h) { return new WDef { Kind = kind, Title = title, Family = family, W = w, H = h }; }

        public static readonly List<WDef> All = new List<WDef>
        {
            D(Act, "Action", "Actions", 2, 3),
            D(Groupe, "Groupe", "Groupes", 8, 8),
            D(Heure, "Heure", "Temps", 4, 3), D(Date, "Date", "Temps", 6, 2), D(Chrono, "Chrono", "Temps", 6, 5), D(Rebours, "Compte à rebours", "Temps", 6, 3),
            D(Alarme, "Alarme", "Temps", 5, 3), D(Minuteurs, "Minuteurs en cours", "Temps", 6, 5), D(TempsJeu, "Temps de jeu aujourd'hui", "Temps", 5, 3),
            D(Jeu, "Jeu en cours", "Jeu", 6, 3), D(Mesure, "Mesure", "Jeu", 3, 3), D(Courbe, "Courbe", "Jeu", 6, 3),
            D(VolGen, "Volume général", "Son", 8, 3), D(VolApp, "Volume d'une appli", "Son", 8, 3),
            D(Debit, "Débit internet", "PC", 5, 3), D(Disque, "Espace libre", "PC", 5, 3), D(Batteries, "Batteries", "PC", 6, 5), D(Temoin, "Témoin de blocage", "PC", 6, 3),
            D(Serveur, "Un serveur", "Serveurs", 6, 5), D(SrvList, "Tous mes serveurs", "Serveurs", 7, 6),
            D(Note, "Note épinglée", "Infos", 6, 6), D(Veille, "Veille de sites", "Infos", 8, 6), D(Meteo, "Météo", "Infos", 5, 4), D(Poste, "Poste de la semaine", "Infos", 5, 3),
            D(Texte, "Texte libre", "Décor", 6, 2), D(Image, "Image", "Décor", 6, 6), D(Forme, "Forme", "Décor", 3, 4), D(Cadre, "Cadre", "Décor", 8, 8),
            D(Morceau, "Musique en cours", "Son", 8, 5), D(Logo, "Logo", "Décor", 2, 3),
            D(Onde, "Onde du son", "Son", 8, 4), D(Anneaux, "Anneaux du PC", "PC", 8, 6), D(Mois, "Calendrier du mois", "Temps", 7, 8), D(Progres, "Progression du temps", "Temps", 7, 4), D(Ailleurs, "Heure d'ailleurs", "Temps", 5, 7),
            D(Compteur, "Compteur", "Infos", 6, 4), D(Tirage, "Tirage au sort", "Infos", 4, 5), D(Ciel, "Fond animé", "Décor", 10, 8),
            D(Lune, "Lune", "Temps", 4, 6), D(Soleil, "Soleil", "Temps", 7, 6), D(Pomodoro, "Concentration", "Temps", 5, 7), D(Rappel, "Rappel", "Temps", 7, 4),
            D(Liste, "Liste à cocher", "Infos", 7, 8), D(Diapo, "Diaporama", "Décor", 9, 8),
            D(SemaineJeu, "Temps de jeu par jour", "Jeu", 8, 6), D(TopJeux, "Mes jeux les plus joués", "Jeu", 7, 8), D(Derniere, "Dernière partie", "Jeu", 7, 4),
            D(Prix, "Prix suivi", "Infos", 7, 5), D(Anniv, "Anniversaires", "Infos", 7, 6), D(Heures, "Météo des prochaines heures", "Infos", 10, 5), D(Habitude, "Habitude de la semaine", "Temps", 7, 4),
            D(Score, "Tableau de score", "Jeu", 8, 5), D(Roue, "Roue à tourner", "Jeu", 6, 8), D(Reflexe, "Test de réflexes", "Jeu", 6, 4), D(Clips, "Mes dernières vidéos", "Jeu", 10, 6), D(Gourmands, "Programmes gourmands", "PC", 7, 7),
            D(Lanceur, "Mes jeux à lancer", "Jeu", 10, 5), D(Bilan, "Bilan de la semaine", "Jeu", 7, 9),
            D(Records, "Records du jeu", "Jeu", 7, 6), D(Memo, "Aide-mémoire du jeu", "Jeu", 7, 7), D(Parole, "Temps de parole", "Discord", 7, 7), D(Ecoutes, "Morceaux écoutés", "Son", 7, 8),
            D(Journal, "Historique des alertes", "Infos", 8, 8), D(Lumiere, "Luminosité de la Régie", "PC", 7, 3),
            D(Salon, "Qui est en vocal", "Discord", 6, 6), D(Personne, "Une personne du vocal", "Discord", 7, 3), D(Mur, "Tous les streams", "Discord", 14, 12), D(Stream, "Un stream", "Discord", 10, 9), D(Msgs, "Derniers messages", "Discord", 7, 6),
        };

        /// <summary>Les villes proposées : le nom de Windows pour leur fuseau, puis la ville.</summary>
        public static readonly string[] Zones = { "Eastern Standard Time|New York, Montréal", "Pacific Standard Time|Los Angeles", "Central Standard Time|Chicago", "E. South America Standard Time|São Paulo", "GMT Standard Time|Londres", "Romance Standard Time|Paris", "Russian Standard Time|Moscou",
            "Arabian Standard Time|Dubaï", "India Standard Time|New Delhi", "China Standard Time|Pékin", "Korea Standard Time|Séoul", "Tokyo Standard Time|Tokyo", "AUS Eastern Standard Time|Sydney", "SA Western Standard Time|Guadeloupe, Martinique", "Mauritius Standard Time|La Réunion", "UTC|Heure universelle" };
        /// <summary>Les villes du widget « Soleil » : latitude et longitude, puis le nom. Elles ne quittent pas le PC, même en partageant un tableau.</summary>
        public static readonly string[] Towns = { "48.85,2.35|Paris", "50.63,3.06|Lille", "49.44,1.10|Rouen", "48.39,-4.49|Brest", "48.11,-1.68|Rennes", "47.22,-1.55|Nantes", "47.39,0.69|Tours", "49.26,4.03|Reims", "49.12,6.18|Metz", "48.58,7.75|Strasbourg", "47.32,5.04|Dijon", "45.78,3.09|Clermont-Ferrand",
            "45.76,4.84|Lyon", "45.19,5.72|Grenoble", "44.84,-0.58|Bordeaux", "43.60,1.44|Toulouse", "43.61,3.88|Montpellier", "43.30,5.37|Marseille", "43.70,7.27|Nice", "41.93,8.74|Ajaccio", "50.85,4.35|Bruxelles", "49.61,6.13|Luxembourg", "46.20,6.14|Genève" };

        public static string ZoneName(string id) { var z = Zones.FirstOrDefault(x => x.Split('|')[0] == id); return z == null ? "Ailleurs" : z.Split('|')[1].Split(',')[0]; }

        static readonly string[] ClockLooks = { "aig|Aiguilles", "ann|Anneaux", "vol|Volets", "pile|Empilée", "let|En lettres", "geant|Géante" }, MeterLooks = { "|Carte", "ann|Anneau", "cad|Compteur", "liq|Bulle", "led|Barres", "num|Géant" };
        static OptDef Al(params string[] choices) { return O("allure", "Présentation", "choice", "Dans « Organiser », onglet « Personnaliser », les présentations se choisissent en image.", choices); }

        static string OneLine(string s) { return s.Replace("\r", "").Replace('\n', ' '); }

        public static WDef Def(string kind) { return All.FirstOrDefault(d => d.Kind == kind); }

        public static readonly string[] Families = { "Blocs", "Groupes", "Temps", "Jeu", "Son", "Discord", "PC", "Serveurs", "Infos", "Décor" };

        public static string Get(BlockPlace b, string key, string def = "")
        {
            string v;
            return b != null && b.Opt != null && b.Opt.TryGetValue(key, out v) && v != null ? v : def;
        }

        static readonly string[][] Measures =
        {
            new[] { "ping", "Ping Internet" }, new[] { "box", "Ping de la box" }, new[] { "gpu", "Charge de la carte graphique" }, new[] { "gpuc", "Température carte graphique" },
            new[] { "cpuc", "Température processeur" }, new[] { "ram", "Mémoire libre" }, new[] { "vram", "Mémoire graphique" }, new[] { "cpu", "Charge du processeur" }, new[] { "fps", "Images par seconde" },
        };
        public static string MeasureLabel(string m) { var x = Measures.FirstOrDefault(z => z[0] == m); return x == null ? "Mesure" : x[1]; }
        public static string MeasureShort(string m)
        {
            switch (m)
            {
                case "ping": return "Internet"; case "box": return "Box"; case "gpu": return "Graphique"; case "gpuc": return "T° graph.";
                case "cpuc": return "T° proc."; case "ram": return "RAM libre"; case "vram": return "VRAM"; case "cpu": return "Processeur"; case "fps": return "Images/s";
            }
            return "";
        }

        /// <summary>Le nom d'un exemplaire, tel qu'il s'affiche dans l'éditeur.</summary>
        public static string Title(BlockPlace b)
        {
            string kind = Blocks.KindOf(b.Id);
            switch (kind)
            {
                case Act: return Acts.Label(b);
                case Mesure: return MeasureLabel(Get(b, "m", "ping"));
                case Courbe: return Get(b, "m") == "temp" ? "Courbe de température" : "Courbe du ping";
                case VolApp: return Get(b, "app").Length > 0 ? "Volume : " + Get(b, "app") : "Volume d'une appli";
                case Salon: return Get(b, "vus") == "parle" ? "Qui parle" : "Qui est en vocal";
                case Personne: return Get(b, "pn").Length > 0 ? "Vocal : " + Get(b, "pn") : "Une personne du vocal";
                case Compteur: return Get(b, "nom").Length > 0 ? "Compteur : " + OneLine(Get(b, "nom")) : "Compteur";
                case Liste: case Rappel: case Score: case Habitude: return Get(b, "nom").Length > 0 ? Def(kind).Title + " : " + OneLine(Get(b, "nom")) : Def(kind).Title;
                case Ailleurs: return "Heure : " + ZoneName(Get(b, "z", "Eastern Standard Time"));
                case Disque: return "Espace libre " + Get(b, "d", "C") + ":";
                case Groupe: if (Get(b, "pile") == "1") return Get(b, "titre").Length > 0 ? "Pile : " + Get(b, "titre") : "Pile de widgets"; return Get(b, "titre").Length > 0 ? "Groupe : " + Get(b, "titre") : "Groupe";
                case Cadre: return Get(b, "lktit").Length > 0 ? "Cadre : " + Get(b, "lktit") : "Cadre";
                case Forme: return Get(b, "nom").Length > 0 ? OneLine(Get(b, "nom")) : (Look.Shapes.FirstOrDefault(s => s.Split('|')[0] == Get(b, "f", "rond")) ?? "|Forme").Split('|')[1];
                case Rebours: case Alarme: case Chrono: case Texte:
                    return Get(b, "nom").Length > 0 ? OneLine(Get(b, "nom")) : Def(kind).Title;
            }
            var d = Def(kind);
            return d == null ? b.Id : d.Title;
        }

        static PalItem P(string kind, string title, string family, string tip, params string[] opt)
        {
            var p = new PalItem { Kind = kind, Title = title, Family = family, Tip = tip };
            for (int i = 0; i + 1 < opt.Length; i += 2) p.Opt[opt[i]] = opt[i + 1];
            return p;
        }

        /// <summary>Tout ce que la palette propose, hors blocs d'origine et hors actions (voir Acts.Palette).</summary>
        public static List<PalItem> Palette()
        {
            var l = new List<PalItem>
            {
                P(Groupe, "Groupe vide", "Groupes", "Une carte avec sa propre grille : tu y ranges plusieurs widgets, et ils bougent ensemble"),
                P(Groupe, "Pile de widgets", "Groupes", "Plusieurs widgets au même endroit : la molette ou les points passent de l'un à l'autre", "pile", "1", "items", Groups.Format(Groups.Stack())),
                P(Heure, "Heure", "Temps", "L'heure, en grand"),
                P(Date, "Date", "Temps", "Le jour et la date"),
                P(Chrono, "Chrono", "Temps", "Chronomètre avec tours"),
                P(Minuteurs, "Minuteurs en cours", "Temps", "La liste des minuteurs lancés (boutons « Minuteur » dans les actions)"),
                P(Rebours, "Compte à rebours", "Temps", "Le temps restant avant une date (un wipe, une sortie)"),
                P(Alarme, "Alarme", "Temps", "Sonne chaque jour à l'heure choisie"),
                P(TempsJeu, "Temps de jeu aujourd'hui", "Temps", "D'après les parties suivies par « Pourquoi ça lag ? »"),
                P(Jeu, "Jeu en cours", "Jeu", "Le jeu suivi, sa durée, les lags signalés"),
            };
            foreach (var preset in Groups.Presets)
                l.Add(P(Groupe, preset, "Groupes", "Un groupe tout fait, à modifier : chaque élément se déplace, se règle ou s'enlève", "items", Groups.Format(Groups.Preset(preset)), "pn", preset));
            foreach (var m in Measures) l.Add(P(Mesure, m[1], "Jeu", "Une seule mesure, en grand", "m", m[0]));
            l.Add(P(Courbe, "Courbe du ping", "Jeu", "Les 60 dernières mesures", "m", "ping"));
            l.Add(P(Courbe, "Courbe de température", "Jeu", "Carte graphique, 60 dernières mesures", "m", "temp"));
            l.Add(P(VolGen, "Volume général", "Son", "Le volume de la sortie, avec sa sourdine"));
            l.Add(P(VolApp, "Volume d'une appli", "Son", "Le volume d'une seule appli (Discord, le jeu, le navigateur…)"));
            l.Add(P(Salon, "Qui est en vocal", "Discord", "Les gens de ton salon, avec un contour vert quand ils parlent"));
            l.Add(P(Salon, "Ronds des gens en vocal", "Discord", "Seulement les photos, pour prendre peu de place", "style", "rond", "titre", "0"));
            l.Add(P(Salon, "Qui parle", "Discord", "Seulement ceux qui parlent en ce moment", "vus", "parle", "titre", "0"));
            l.Add(P(Personne, "Une personne du vocal", "Discord", "Une personne au choix : si elle parle, et son volume chez toi"));
            l.Add(P(Mur, "Tous les streams", "Discord", "Tous les partages d'écran de l'appel, rangés tout seuls le plus grand possible. Un clic sur l'un l'agrandit"));
            l.Add(P(Stream, "Un stream", "Discord", "Un seul stream, avec des flèches pour en changer. Pose-en plusieurs pour les ranger à ton idée"));
            l.Add(P(Msgs, "Derniers messages", "Discord", "Les notifications Discord reçues depuis l'ouverture"));
            l.Add(P(Msgs, "Le dernier message", "Discord", "Une seule notification, pour prendre peu de place", "nb", "1"));
            l.Add(P(Debit, "Débit internet", "PC", "Ce que le PC reçoit et envoie en ce moment"));
            l.Add(P(Disque, "Espace libre", "PC", "L'espace libre d'un disque", "d", "C"));
            l.Add(P(Batteries, "Batteries", "PC", "Casque, manette, souris : ce que le module Batteries a relevé"));
            l.Add(P(Temoin, "Témoin de blocage", "PC", "Allumé ou éteint (PC à Jour)"));
            l.Add(P(Serveur, "Un serveur", "Serveurs", "Un de tes serveurs : état, joueurs, démarrer, arrêter"));
            l.Add(P(SrvList, "Tous mes serveurs", "Serveurs", "Une ligne par serveur : état, joueurs, démarrer ou arrêter"));
            l.Add(P(Note, "Note épinglée", "Infos", "Le texte d'une de tes notes"));
            l.Add(P(Veille, "Veille de sites", "Infos", "Les derniers changements trouvés"));
            l.Add(P(Meteo, "Météo", "Infos", "Le temps qu'il fait dans ta ville (open-meteo.com)"));
            l.Add(P(Meteo, "Météo sur cinq jours", "Infos", "Le temps qu'il fait, et les prochains jours (open-meteo.com)", "jours", "5"));
            l.Add(P(Poste, "Poste de la semaine", "Infos", "Matin, après-midi ou nuit, selon ta rotation"));
            l.Add(P(Texte, "Texte libre", "Décor", "Un titre, un pense-bête"));
            l.Add(P(Image, "Image", "Décor", "Une image de ton PC"));
            l.Add(P(Logo, "Logo Discord", "Décor", "Un logo seul, à poser entre les widgets", "lklogo", "discord"));
            l.Add(P(Logo, "Logo Spotify", "Décor", "Un logo seul, à poser entre les widgets", "lklogo", "spotify"));
            l.Add(P(Logo, "Logo au choix", "Décor", "Une image ou l'icône d'un programme", "lklogo", "fichier"));
            l.Add(P(Cadre, "Cadre", "Décor", "Un cadre posé derrière les widgets. Le déplacer emmène ce qu'il entoure."));
            foreach (var sh in Look.Shapes) l.Add(P(Forme, sh.Split('|')[1], "Décor", "Une forme, avec un texte dedans si tu veux", "f", sh.Split('|')[0]));
            l.Add(P(Morceau, "Musique en cours", "Son", "Titre, artiste et avancement de ce qui joue : Spotify, navigateur, VLC…"));
            l.Add(P(Heure, "Horloge à aiguilles", "Temps", "Une vraie horloge, sans carte derrière", "allure", "aig", "sec", "1"));
            l.Add(P(Heure, "Horloge en anneaux", "Temps", "Les heures, les minutes et les secondes en anneaux", "allure", "ann", "sec", "1"));
            l.Add(P(Heure, "Horloge à volets", "Temps", "Comme les vieux panneaux de gare", "allure", "vol"));
            l.Add(P(Heure, "Heure en lettres", "Temps", "« vingt heures quarante-deux »", "allure", "let"));
            l.Add(P(Date, "Feuillet du jour", "Temps", "La page d'un calendrier", "allure", "feu"));
            l.Add(P(Mois, "Calendrier du mois", "Temps", "Le mois en cours, avec aujourd'hui en couleur"));
            l.Add(P(Progres, "Progression de la journée", "Temps", "La part de la journée déjà passée"));
            l.Add(P(Progres, "Progression de l'année", "Temps", "La part de l'année déjà passée", "p", "annee", "s", "pts"));
            l.Add(P(Ailleurs, "Heure d'ailleurs", "Temps", "L'heure qu'il est dans une autre ville", "z", "Eastern Standard Time", "allure", "aig"));
            l.Add(P(Onde, "Onde du son", "Son", "Des barres qui bougent avec le son du PC"));
            l.Add(P(Onde, "Cercle du son", "Son", "Un cercle qui bouge avec le son du PC", "s", "cercle"));
            l.Add(P(VolGen, "Bouton de volume rond", "Son", "Le volume général, comme sur un ampli : glisse ou tourne la molette", "allure", "rond"));
            l.Add(P(Morceau, "Vinyle", "Son", "Le disque tourne pendant la musique, avec la pochette au milieu", "allure", "vin"));
            l.Add(P(Morceau, "Grande pochette", "Son", "La pochette en entier, le titre par-dessus", "allure", "fond"));
            l.Add(P(Anneaux, "Anneaux du PC", "PC", "Processeur, carte graphique et mémoire en trois anneaux"));
            l.Add(P(Mesure, "Compteur de température", "PC", "La carte graphique, avec une aiguille", "m", "gpuc", "allure", "cad"));
            l.Add(P(Compteur, "Compteur", "Infos", "Plus un, moins un : victoires, morts, cafés…", "nom", "Victoires"));
            l.Add(P(Tirage, "Dé", "Infos", "Un clic lance le dé"));
            l.Add(P(Tirage, "Pile ou face", "Infos", "Un clic lance la pièce", "quoi", "piece"));
            l.Add(P(Tirage, "Tirage dans ma liste", "Infos", "Un nom ou un jeu au hasard dans ta liste", "quoi", "liste"));
            l.Add(P(Meteo, "Météo dessinée", "Infos", "Soleil, nuages, pluie ou neige en dessin (open-meteo.com)", "allure", "dessin", "jours", "5"));
            l.Add(P(Lune, "Lune", "Temps", "La lune de ce soir, dessinée, et la prochaine pleine lune"));
            l.Add(P(Soleil, "Soleil", "Temps", "Lever, coucher et temps de jour restant dans ta ville, sans internet"));
            l.Add(P(Pomodoro, "Concentration", "Temps", "25 minutes de travail, 5 de pause, et ça recommence. Les durées se règlent"));
            l.Add(P(Rappel, "Rappel : boire", "Temps", "Un verre qui se vide, puis un rappel toutes les heures"));
            l.Add(P(Rappel, "Rappel : s'étirer en partie", "Temps", "Ne compte que pendant une partie suivie", "nom", "Lève-toi un peu", "min", "90", "quand", "jeu"));
            l.Add(P(Liste, "Liste à cocher", "Infos", "Ce qu'il reste à faire, avec une barre d'avancement"));
            l.Add(P(Liste, "Liste de tous les jours", "Infos", "La même chose chaque jour : elle se décoche toute seule", "nom", "Chaque jour", "raz", "jour"));
            l.Add(P(Diapo, "Diaporama", "Décor", "Les images d'un dossier, l'une après l'autre. Un clic passe à la suivante"));
            l.Add(P(SemaineJeu, "Temps de jeu par jour", "Jeu", "Tes sept derniers jours en barres, d'après « Pourquoi ça lag ? »"));
            l.Add(P(TopJeux, "Mes jeux les plus joués", "Jeu", "Le classement de la semaine, du mois ou depuis le début"));
            l.Add(P(Lanceur, "Mes jeux à lancer", "Jeu", "Tes jeux les plus joués, puis les derniers lancés dans Steam. Un clic lance le jeu"));
            l.Add(P(Bilan, "Bilan de la semaine", "Jeu", "Temps par jeu, comparé à la semaine d'avant, plus grosse journée, ping et lags"));
            l.Add(P(Records, "Records du jeu", "Jeu", "Plus longue partie, meilleur ping, carte la plus chaude : pour le jeu lancé, ou celui que tu choisis"));
            l.Add(P(Memo, "Aide-mémoire du jeu", "Jeu", "La note qui porte le nom du jeu lancé : elle change toute seule avec le jeu"));
            l.Add(P(Parole, "Temps de parole", "Discord", "Qui a le plus parlé ce soir. Seules les durées sont comptées"));
            l.Add(P(Ecoutes, "Morceaux écoutés", "Son", "Les derniers titres passés. Un clic copie le nom"));
            l.Add(P(Journal, "Historique des alertes", "Infos", "Les dernières alertes de la Régie, avec leur heure"));
            l.Add(P(Lumiere, "Luminosité de la Régie", "PC", "Un curseur qui assombrit la Régie, sans toucher à l'écran"));
            l.Add(P(Derniere, "Dernière partie", "Jeu", "À quoi tu as joué, combien de temps, et si ça a lagué"));
            l.Add(P(Prix, "Prix suivi", "Infos", "Un prix de ta Veille de sites : la courbe, et la boutique la moins chère"));
            l.Add(P(Heures, "Météo des prochaines heures", "Infos", "Température heure par heure et risque de pluie (open-meteo.com)"));
            l.Add(P(Anniv, "Anniversaires", "Infos", "Les prochains de ta liste, avec l'âge si tu mets l'année"));
            l.Add(P(Habitude, "Habitude de la semaine", "Temps", "Une pastille par jour, et le nombre de jours d'affilée", "nom", "Sport"));
            l.Add(P(Score, "Tableau de score", "Jeu", "Les points entre potes : un clic ajoute, un clic droit enlève"));
            l.Add(P(Roue, "Roue à tourner", "Jeu", "Elle tourne et choisit pour vous : un jeu, une carte, qui paie"));
            l.Add(P(Reflexe, "Test de réflexes", "Jeu", "Clique dès que ça passe au vert. Il garde ton record"));
            l.Add(P(Clips, "Mes dernières vidéos", "Jeu", "Les images de tes clips et enregistrements du module Capture. Un clic les lance"));
            l.Add(P(Gourmands, "Qui occupe le processeur", "PC", "Les programmes qui travaillent le plus en ce moment"));
            l.Add(P(Gourmands, "Qui prend la mémoire", "PC", "Les programmes qui prennent le plus de mémoire", "m", "ram"));
            l.Add(P(Morceau, "Musique sur verre", "Son", "La pochette floutée en fond, qui bouge doucement", "allure", "flou"));
            l.Add(P(Morceau, "Cassette", "Son", "Les bobines tournent pendant la musique", "allure", "cas"));
            l.Add(P(Morceau, "Égaliseur", "Son", "Le titre devant des barres qui suivent le son", "allure", "egal"));
            l.Add(P(VolGen, "Volume à aiguille", "Son", "Un vieux cadran : l'aiguille suit le son", "allure", "aiguille"));
            l.Add(P(Heure, "Heure en néon", "Temps", "Comme une enseigne allumée", "allure", "neon"));
            l.Add(P(Heure, "Heure en orbites", "Temps", "Trois planètes : heures, minutes, secondes", "allure", "orb"));
            l.Add(P(Mesure, "Thermomètre", "PC", "La température de la carte graphique", "m", "gpuc", "allure", "therm"));
            l.Add(P(TopJeux, "Podium de mes jeux", "Jeu", "Les trois jeux les plus joués", "allure", "pod"));
            l.Add(P(Meteo, "Météo en scène", "Infos", "Un vrai petit ciel : pluie, neige, soleil ou orage qui bougent (open-meteo.com)", "allure", "scene", "jours", "5"));
            l.Add(P(Salon, "Vocal en bulles", "Discord", "Les photos flottent, et s'illuminent quand ça parle", "style", "bulles"));
            foreach (var sk in new[] { "luc|Lucioles", "bra|Braises", "syn|Horizon néon", "hyp|Hyperespace", "|Étoiles", "part|Constellation", "aur|Aurore", "vag|Vagues", "bul|Bulles", "neige|Neige", "pluie|Pluie" })
                l.Add(P(Ciel, "Fond animé : " + sk.Split('|')[1].ToLowerInvariant(), "Décor", "Un décor qui bouge doucement. Il peut passer derrière les widgets", "s", sk.Split('|')[0]));
            return l;
        }

        static OptDef O(string key, string label, string type, string hint = null, params string[] choices) { return new OptDef { Key = key, Label = label, Type = type, Hint = hint, Choices = choices }; }

        /// <summary>Les réglages d'un exemplaire : les siens, puis l'apparence (fond, cadre, logo), commune à tous.</summary>
        public static List<OptDef> Options(BlockPlace b)
        {
            var l = OptionsCore(b);
            string kind = Blocks.KindOf(b.Id);
            Shows.Extend(kind, l);
            if (kind == Act) { l.Add(Look.Clic); l.Add(Look.Surv); }
            if (Reactions.Can(kind)) l.AddRange(Reactions.Options(b));
            if (kind != Cadre) l.Add(O(Moments.Key, "Quand le montrer", "choice", "Le reste du temps, sa place reste libre. Dans une pile, il passe devant à ce moment-là.", Moments.Choices));
            l.AddRange(Look.Options(Blocks.KindOf(b.Id)));
            return l;
        }

        static List<OptDef> OptionsCore(BlockPlace b)
        {
            switch (Blocks.KindOf(b.Id))
            {
                case Morceau: return new List<OptDef>
                {
                    Al("|Carte", "vin|Vinyle", "fond|Pochette"),
                    O("src", "Source", "choice", null, "|Ce qui joue (Spotify, navigateur, VLC…)", "spotify|Spotify seulement"),
                    O("poch", "Pochette", "choice", "Si l'appli en donne une, et si le widget est assez large.", "|Affichée", "0|Cachée"),
                    O("art", "Artiste", "choice", null, "|Affiché", "0|Caché"),
                    O("barre", "Barre d'avancement", "choice", null, "|Affichée", "0|Cachée"),
                    O("temps", "Temps écoulé et durée", "choice", null, "|Affichés", "0|Cachés"),
                    O("btn", "Boutons précédent, pause, suivant", "choice", null, "|Cachés", "1|Affichés"),
                    O("app", "Nom de l'appli", "choice", null, "|Caché", "1|Affiché"),
                    O("al", "Alignement", "choice", null, "|Centré", "g|À gauche"),
                    O("cb", "Couleur de la barre", "choice", null, new[] { "|Vert Spotify" }.Concat(Look.Named).ToArray()),
                    O("cbx", "Barre : couleur précise", "text", "Code couleur, par exemple #FF8800."),
                };
                case Act: return Acts.Options(b);
                case Heure: return new List<OptDef> { Al(new[] { "|Carte" }.Concat(ClockLooks).ToArray()), O("sec", "Secondes", "choice", null, "|Sans", "1|Avec") };
                case Date: return new List<OptDef> { Al("|Carte", "feu|Feuillet", "num|Grand jour") };
                case Ailleurs: return new List<OptDef> { O("z", "Ville", "choice", null, Zones), Al(ClockLooks), O("sec", "Secondes", "choice", null, "|Sans", "1|Avec") };
                case Onde: return new List<OptDef> { O("s", "Dessin", "choice", null, "|Barres au milieu", "bas|Barres en bas", "onde|Onde", "cercle|Cercle") };
                case Anneaux: return new List<OptDef> { O("nb", "Anneaux", "choice", null, "|Processeur, graphique, mémoire", "4|Avec la mémoire graphique"), O("leg", "Noms et valeurs", "choice", "S'il y a la place.", "|Affichés", "0|Cachés") };
                case Progres: return new List<OptDef> { O("p", "Période", "choice", null, "|La journée", "semaine|La semaine", "mois|Le mois", "annee|L'année"), O("s", "Dessin", "choice", null, "|Segments", "pts|Points", "ann|Anneau") };
                case Lune: return new List<OptDef> { O("leg", "Texte", "choice", null, "|Affiché", "0|La lune seule") };
                case Soleil: return new List<OptDef> { O("coin", "Ville", "choice", "La plus proche de chez toi. Tout est calculé sur ton PC.", Towns) };
                case Pomodoro: return new List<OptDef> { O("trav", "Concentration", "choice", null, "15|15 minutes", "|25 minutes", "45|45 minutes", "50|50 minutes", "90|1 h 30"), O("pau", "Pause", "choice", "Trois fois plus longue après la quatrième.", "|5 minutes", "10|10 minutes", "15|15 minutes") };
                case Rappel: return new List<OptDef> { O("nom", "Rappel", "text", "Bois un coup, étire-toi, regarde au loin…"), O("min", "Rythme", "choice", null, "20|20 minutes", "30|30 minutes", "45|45 minutes", "|Toutes les heures", "90|1 h 30", "120|2 heures", "180|3 heures"), O("quand", "Quand", "choice", null, "|Tout le temps", "jeu|Seulement pendant une partie suivie"), O("son", "Sonnerie", "choice", null, "|Avec", "0|Sans, juste le message") };
                case Liste: return new List<OptDef> { O("nom", "Titre", "text", "À faire, Courses, Wipe…"), O("raz", "Chaque matin", "choice", null, "|Garder ce qui est coché", "jour|Tout décocher") };
                case Diapo: return new List<OptDef> { O("dos", "Dossier d'images", "folder"), O("t", "Changer d'image", "choice", null, "10|Toutes les 10 secondes", "|Toutes les 30 secondes", "60|Chaque minute", "300|Toutes les 5 minutes", "1800|Toutes les 30 minutes"), O("ord", "Ordre", "choice", null, "|Au hasard", "nom|Par nom de fichier"), O("cadr", "Cadrage", "choice", null, "|Remplit tout le widget", "1|Image entière") };
                case Prix: return new List<OptDef> { O("vw", "Prix", "pick:veille", "Ceux que tu suis dans « Veille de sites ». Sans choix : le premier.") };
                case Heures: return new List<OptDef> { O("ville", "Ville", "text"), O("n", "Durée", "choice", null, "|12 heures", "24|24 heures", "48|Deux jours") };
                case Anniv: return new List<OptDef> { O("liste", "Anniversaires", "text", "Séparés par des virgules : Léa 12/03, Max 04/11/1998. L'année est facultative.") };
                case Groupe: return new List<OptDef> { O("pile", "Affichage", "choice", "En pile, la place et la taille dans la grille ne comptent pas : seulement l'ordre.", "|Tous ensemble", "1|Un à la fois (pile)"), O("piledef", "Passer au suivant", "choice", null, "|À la molette", "10|Toutes les 10 s", "30|Toutes les 30 s", "60|Chaque minute") };
                case Lanceur: return new List<OptDef> { O("p", "Les plus joués", "choice", null, "|Ce mois-ci", "semaine|Cette semaine", "tout|Depuis le début"), O("noms", "Nom sur l'affiche", "choice", null, "|Affiché", "0|Caché") };
                case Bilan: return new List<OptDef> { O("s", "Semaine", "choice", null, "|En cours", "1|La semaine dernière") };
                case Records: return new List<OptDef> { O("jeu", "Jeu", "pick:gamelive", "Un jeu apparaît ici après une première partie suivie.") };
                case Ecoutes: return new List<OptDef> { O("src", "Source", "choice", null, "|Tout ce qui joue", "spotify|Spotify seulement") };
                case Journal: return new List<OptDef> { O("quoi", "Afficher", "choice", null, "|Tout", "0|Sans les arrivées et départs", "1|Les alertes seulement") };
                case Habitude: return new List<OptDef> { O("nom", "Habitude", "text", "Sport, lecture, se coucher tôt…") };
                case Score: return new List<OptDef> { O("nom", "Titre", "text", "Facultatif"), O("eq", "Noms", "text", "De deux à six, séparés par des virgules : Kévin, Léa, Max"), O("pts", "Points", "text", "Dans le même ordre. Mets 0 pour repartir de zéro.") };
                case Roue: return new List<OptDef> { O("liste", "Les choix", "text", "Séparés par des virgules : Rust, CS2, Valheim") };
                case Reflexe: return new List<OptDef> { O("best", "Record (en millisecondes)", "text", "Vide pour l'effacer.") };
                case Clips: return new List<OptDef> { O("quoi", "Afficher", "choice", null, "|Les clips et les enregistrements", "clips|Les clips seulement") };
                case Gourmands: return new List<OptDef> { O("m", "Mesure", "choice", null, "|Processeur", "ram|Mémoire") };
                case SemaineJeu: return new List<OptDef> { O("j", "Période", "choice", null, "|7 jours", "14|14 jours", "30|30 jours") };
                case TopJeux: return new List<OptDef> { O("p", "Période", "choice", null, "|7 jours", "mois|30 jours", "tout|Depuis le début") };
                case Compteur: return new List<OptDef> { O("nom", "Nom", "text", "Victoires, morts, cafés…"), O("n", "Valeur", "text", "Mets 0 pour le remettre à zéro.") };
                case Tirage: return new List<OptDef> { O("quoi", "Tirer", "choice", null, "|Un dé", "piece|Pile ou face", "liste|Dans ma liste"), O("liste", "Ma liste", "text", "Les choix, séparés par des virgules : Rust, CS2, Valheim") };
                case Ciel: return new List<OptDef> { O("s", "Décor", "choice", "Ses couleurs : « Personnaliser », Texte, « Couleur des barres et des courbes ».", "|Étoiles", "part|Constellation", "aur|Aurore", "vag|Vagues", "bul|Bulles", "neige|Neige", "pluie|Pluie"), O("vit", "Mouvement", "choice", null, "|Doux", "v|Plus rapide", "0|Immobile") };
                case VolGen: return new List<OptDef> { Al("|Carte", "rond|Bouton rond", "led|Barres", "plein|Remplissage") };
                case Chrono: return new List<OptDef> { O("nom", "Nom", "text") };
                case Rebours: return new List<OptDef> { Al("|Carte", "num|Grands chiffres"), O("nom", "Nom", "text", "Wipe, sortie du jeu…"), O("date", "Date et heure", "text", "Exemples : 25/12/2026 18:00, ou 25/12 pour minuit") };
                case Alarme: return new List<OptDef> { O("nom", "Nom", "text"), O("h", "Heure", "text", "Exemple : 21:20"), O("on", "État", "choice", null, "|Allumée", "0|Éteinte") };
                case Mesure: return new List<OptDef> { Al(MeterLooks), O("m", "Mesure", "choice", null, Measures.Select(m => m[0] + "|" + m[1]).ToArray()) };
                case Courbe: return new List<OptDef> { Al("|Carte", "aire|Lumineuse"), O("m", "Courbe", "choice", null, "ping|Ping", "temp|Température de la carte graphique") };
                case Salon: return new List<OptDef>
                {
                    O("vus", "Afficher", "choice", null, "|Tout le monde", "parle|Seulement ceux qui parlent"),
                    O("style", "Présentation", "choice", null, "|Photo et nom", "rond|Photos seulement", "nom|Noms seulement"),
                    O("titre", "Nom du salon", "choice", null, "|Affiché", "0|Caché"),
                    O("moi", "Toi", "choice", null, "|Affiché", "0|Caché"),
                };
                case Personne: return new List<OptDef> { O("qui", "Personne", "pick:membre", "Les gens de ton salon en ce moment. Elle reste choisie quand elle n'est plus là.") };
                case Mur: return new List<OptDef>
                {
                    O("style", "Rangement", "choice", "Dans tous les cas, un clic sur une image la met en grand ; un deuxième clic revient au rangement normal.", "|Automatique (le plus grand possible)", "grand|Un grand, les autres en petit", "cote|Côte à côte", "pile|L'un sous l'autre"),
                    O("noms", "Nom sous chaque image", "choice", null, "|Affiché", "0|Caché"),
                };
                case Stream: return new List<OptDef>
                {
                    O("n", "Stream affiché", "choice", "Dans l'ordre où ils se sont ouverts. Les flèches du widget en changent jusqu'à ce que le stream se ferme.", "|Le premier libre", "1|Toujours le 1er", "2|Toujours le 2e", "3|Toujours le 3e", "4|Toujours le 4e"),
                    O("barre", "Barre sous l'image (nom et flèches)", "choice", null, "|Affichée", "0|Cachée"),
                };
                case Msgs: return new List<OptDef>
                {
                    O("nb", "Nombre de messages", "choice", null, "|Les dix derniers", "1|Le dernier", "3|Les trois derniers", "5|Les cinq derniers"),
                    O("aff", "Afficher", "choice", "Le nom seul évite de montrer le texte pendant un partage d'écran.", "|Nom et message", "nom|Nom seulement"),
                };
                case VolApp: return new List<OptDef> { Al("|Carte", "rond|Bouton rond", "led|Barres", "plein|Remplissage"), O("app", "Appli", "pick:app", "Les applis qui font du son en ce moment") };
                case Disque: return new List<OptDef> { Al(MeterLooks), O("d", "Disque", "pick:drive") };
                case SrvList: return new List<OptDef> { O("vus", "Afficher", "choice", null, "|Tous", "on|Seulement ceux qui tournent"), O("btn", "Boutons démarrer et arrêter", "choice", null, "|Affichés", "0|Cachés") };
                case Serveur: return new List<OptDef> { O("srv", "Serveur", "pick:server") };
                case Note: return new List<OptDef> { O("note", "Note", "pick:note"), O("ajout", "Champ pour ajouter une ligne", "choice", null, "|Affiché", "0|Caché") };
                case Meteo: return new List<OptDef> { Al("|Carte", "dessin|Dessinée"), O("ville", "Ville", "text", "La ville est envoyée à open-meteo.com pour avoir la météo"), O("jours", "Prévisions", "choice", null, "|Aujourd'hui seulement", "3|Trois jours", "5|Cinq jours") };
                case Poste: return new List<OptDef>
                {
                    O("cette", "Cette semaine, je suis de", "choice", null, "0|Matin", "1|Après-midi", "2|Nuit"),
                    O("sens", "La semaine suivante", "choice", null, "|Matin → Après-midi → Nuit", "1|Matin → Nuit → Après-midi"),
                };
                case Texte: return new List<OptDef> { O("nom", "Texte", "text"), O("taille", "Taille", "choice", null, "|Normale", "g|Grande", "p|Petite"), O("al", "Alignement", "choice", null, "|Au centre", "g|À gauche", "d|À droite") };
                case Forme: return new List<OptDef> { O("f", "Forme", "choice", null, Look.Shapes), O("ico", "Icône", "choice", null, new[] { "|Aucune" }.Concat(Look.Icons).ToArray()), O("nom", "Texte", "text"), O("taille", "Taille", "choice", null, "|Normale", "g|Grande", "p|Petite"),
                                                      O("al", "Alignement", "choice", null, "|Au centre", "g|À gauche", "d|À droite"), O("rot", "Tourner", "choice", null, "|0°", "45|45°", "90|90°", "135|135°", "180|180°", "270|270°") };
                case Cadre: return new List<OptDef> { O("mob", "Quand on le déplace", "choice", null, "|Il emmène ce qu'il entoure", "0|Il bouge seul") };
                case Image: return new List<OptDef> { O("img", "Image", "file") };
            }
            return new List<OptDef>();
        }
    }

    /// <summary>Une action : ce qu'un bouton fait. Pick = ce qu'il faut choisir avant (null = rien).</summary>
    public class ActDef { public string Id, Title, Short, Glyph, Family, Pick, PickLabel, Pick2Label, Tip; public bool Danger, Warn; }

    /// <summary>Le catalogue des actions.</summary>
    public static class Acts
    {
        public const string Chain = "chaine", Wait = "attendre", Long = "long";   // Long : les actions de l'appui long

        static ActDef A(string id, string title, string shortName, string glyph, string family, string tip = null, string pick = null, string pickLabel = null, bool danger = false, bool warn = false, string pick2 = null)
        {
            return new ActDef { Id = id, Title = title, Short = shortName, Glyph = glyph, Family = family, Tip = tip, Pick = pick, PickLabel = pickLabel, Danger = danger, Warn = warn, Pick2Label = pick2 };
        }

        public static readonly string[] Families = { "Capture", "Son et Discord", "Jeu", "Serveurs", "PC", "Fenêtres", "MyDashboard", "Ouvrir et lancer", "Enchaînements" };

        public static readonly List<ActDef> All = new List<ActDef>
        {
            // ---- capture
            A("clip", "Clip (durée réglée dans Capture)", "Clip", "", "Capture", "Garde les dernières secondes. Clic droit : autre durée."),
            A("clip15", "Clip de 15 s", "Clip 15 s", "", "Capture"), A("clip30", "Clip de 30 s", "Clip 30 s", "", "Capture"),
            A("clip60", "Clip de 1 min", "Clip 1 min", "", "Capture"), A("clip300", "Clip de 5 min", "Clip 5 min", "", "Capture"),
            A("tampon", "Allumer / éteindre le tampon de clips", "Tampon", "", "Capture"),
            A("video", "Lancer / arrêter la vidéo", "Vidéo", "", "Capture"),
            A("shot", "Capture de l'écran principal", "Capture", "", "Capture", "Clic droit : zone ou fenêtre."),
            A("shotzone", "Capture d'une zone", "Zone", "", "Capture"), A("shotwin", "Capture de la fenêtre active", "Fenêtre", "", "Capture"),
            A("texte", "Lire le texte d'une zone", "Texte", "", "Capture"),
            A("lastclip", "Ouvrir le dernier clip", "Dernier clip", "", "Capture"), A("lastshot", "Ouvrir la dernière capture", "Dern. capture", "", "Capture"),
            A("dossierclips", "Ouvrir le dossier des clips", "Clips", "", "Capture"), A("dossiershots", "Ouvrir le dossier des captures", "Captures", "", "Capture"),
            A("lienshot", "Envoyer la dernière capture et copier le lien", "Lien capture", "", "Capture", "L'image part sur l'hébergeur de Colis : le lien est public."),
            A("lienclip", "Envoyer le dernier clip et copier le lien", "Lien clip", "\uE71B", "Capture", "La vidéo part sur l'hébergeur de Colis (1 Go au plus, gardée 3 jours) : le lien est public.", null, null, true),
            // ---- son et Discord
            A("micro", "Couper / remettre mon micro", "Micro", "", "Son et Discord"), A("casque", "Couper / remettre mon casque", "Casque", "", "Son et Discord"),
            A("tous100", "Tout le vocal à 100 %", "Tous 100 %", "", "Son et Discord"),
            A("mutegen", "Sourdine générale", "Sourdine", "", "Son et Discord"),
            A("volplus", "Volume général +", "Vol +", "", "Son et Discord"), A("volmoins", "Volume général −", "Vol −", "", "Son et Discord"),
            A("muteapp", "Couper / remettre le son d'une appli", "Couper", "", "Son et Discord", null, "pick:app", "Appli"),
            A(Mix.Id, "Régler les volumes (jeu, Discord, Spotify…)", "Volumes", "\uE9E9", "Son et Discord", "Décoche une ligne pour ne pas toucher à cette appli. Une appli ouverte après coup prend aussi son volume.", "mix", "Volumes mis par ce bouton"),
            A("preset", "Appliquer un préréglage de volume", "Préréglage", "", "Son et Discord", null, "pick:preset", "Préréglage"),
            A(Auto.Duck, "Baisser la musique quand quelqu'un parle", "Musique basse", "\uE995", "Son et Discord", "Spotify baisse dès que quelqu'un parle dans ton salon, puis remonte. Ta propre voix ne compte pas."),
            A("seul", "Couper tout sauf le jeu", "Jeu seul", "", "Son et Discord"),
            A("sortie", "Changer de sortie audio", "Sortie", "", "Son et Discord", "Passe à la sortie suivante (casque, enceintes, écran)."),
            A("lecture", "Musique : lecture / pause", "Lecture", "", "Son et Discord"), A("suivant", "Musique : titre suivant", "Suivant", "", "Son et Discord"),
            A("dodo", "Musique : s'arrêter en douceur dans X minutes", "Arrêt musique", "\uE708", "Son et Discord", "La musique baisse pendant 45 secondes, puis se met en pause. Un deuxième appui annule.", "text", "Minutes (vide : 30)"),
            A("precedent", "Musique : titre précédent", "Précédent", "", "Son et Discord"),
            // ---- jeu
            A("lag", "Signaler un lag", "Ça lag", "", "Jeu"),
            A("jeu", "Lancer un jeu", "Jouer", "", "Jeu", "Un fichier .exe, un raccourci, ou une adresse steam://rungameid/…", "text", "Chemin du jeu ou adresse steam://"),
            A("fermerjeu", "Fermer le jeu en cours (planté)", "Fermer jeu", "", "Jeu", "Ferme de force le jeu suivi.", null, null, true),
            A("fiche", "Ouvrir « Pourquoi ça lag ? »", "Fiche", "", "Jeu"),
            // ---- serveurs
            A("srvstart", "Démarrer un serveur", "Démarrer", "", "Serveurs", null, "pick:server", "Serveur"),
            A("srvstop", "Arrêter un serveur", "Arrêter", "", "Serveurs", null, "pick:server", "Serveur", true),
            A("srvrestart", "Redémarrer un serveur", "Redémarrer", "", "Serveurs", null, "pick:server", "Serveur", true),
            A("srvsave", "Sauvegarder un serveur", "Sauvegarder", "", "Serveurs", null, "pick:server", "Serveur"),
            A("srvsay", "Message aux joueurs d'un serveur", "Message", "", "Serveurs", null, "pick:server", "Serveur", false, false, "Message (ex. : redémarrage dans 5 min)"),
            A("srvadresse", "Copier l'adresse d'un serveur", "Adresse", "", "Serveurs", "Copie l'adresse locale (même Wi-Fi). L'adresse pour tes potes est dans Serveurs.", "pick:server", "Serveur"),
            // ---- PC
            A("verrouiller", "Verrouiller le PC", "Verrouiller", "", "PC"),
            A("veille", "Mettre le PC en veille", "Veille", "", "PC", null, null, null, true),
            A("eteindre", "Éteindre le PC", "Éteindre", "", "PC", null, null, null, true),
            A("redemarrer", "Redémarrer le PC", "Redémarrer", "", "PC", null, null, null, true),
            A("eteindredans", "Éteindre le PC dans X minutes", "Éteindre…", "", "PC", null, "text", "Minutes"),
            A("annuler", "Annuler l'extinction prévue", "Annuler", "", "PC"),
            A("ecrans", "Éteindre les écrans", "Écrans", "", "PC"),
            A("taches", "Gestionnaire des tâches", "Tâches", "", "PC"),
            A("corbeille", "Vider la corbeille", "Corbeille", "", "PC", null, null, null, true),
            // ---- fenêtres
            A("versautre", "Fenêtre active sur l'autre écran", "Autre écran", "", "Fenêtres"),
            A("sansbordure", "Fenêtre active : sans bordure / normale", "Sans bordure", "", "Fenêtres"),
            A("toutreduire", "Tout réduire sauf la fenêtre active", "Réduire", "", "Fenêtres", "Sur l'écran principal seulement."),
            // ---- MyDashboard
            A("outil", "Ouvrir un outil de MyDashboard", "Outil", "", "MyDashboard", null, "pick:tool", "Outil"),
            A("autoregle", "Lancer / arrêter une règle d'Automate", "Automate", "\uE962", "MyDashboard", "Clic automatique, touches ou macro du module Automate. Lancée depuis MyDashboard, elle part après 3 secondes.", "pick:autorule", "Règle"),
            A("autostop", "Tout arrêter (Automate)", "Stop auto", "\uE71A", "MyDashboard"),
            A("veillesites", "Vérifier tous les sites de la Veille", "Vérif. sites", "\uE72C", "MyDashboard"),
            A("analysepc", "Ouvrir PC à Jour et relancer l'analyse", "Analyse PC", "\uE9D9", "MyDashboard", "Rien n'est installé sans ton clic."),
            A("note", "Nouvelle note rapide", "Note", "", "MyDashboard"),
            A("page", "Ouvrir une disposition", "Disposition", "\uE7C3", "MyDashboard", null, "pick:page", "Disposition"), A("pagesuiv", "Disposition suivante", "Suivante", "\uE72A", "MyDashboard"),
            A("dispo", "Changer de disposition", "Disposition", "", "MyDashboard", null, "pick:dispo", "Disposition"),
            A("minuteur", "Lancer un minuteur", "Minuteur", "", "MyDashboard", "Durée : 20 (minutes), 2:30, 1h15, 90s.", "text", "Durée", false, false, "Nom (facultatif)"),
            // ---- ouvrir et lancer
            A("prog", "Ouvrir un programme ou un fichier", "Ouvrir", "", "Ouvrir et lancer", null, "file", "Fichier"),
            A("dossier", "Ouvrir un dossier", "Dossier", "", "Ouvrir et lancer", null, "folder", "Dossier"),
            A("site", "Ouvrir un site", "Site", "", "Ouvrir et lancer", null, "text", "Adresse (https://…)"),
            A("taper", "Taper un texte préparé", "Texte", "", "Ouvrir et lancer", "Le texte est tapé dans la fenêtre active.", "text", "Texte à taper", false, true),
            A("touche", "Envoyer une touche ou un raccourci", "Touche", "", "Ouvrir et lancer", "Exemples : F5, Ctrl+Alt+T, Alt+F4.", "text", "Touche ou raccourci", false, true),
            // ---- enchaînements
            A(Chain, "Enchaînement d'actions", "Enchaîner", "", "Enchaînements", "Plusieurs actions à la suite, dans l'ordre que tu choisis."),
        };

        public static ActDef Def(string id) { return All.FirstOrDefault(a => a.Id == id); }

        public static List<PalItem> Palette()
        {
            return All.Where(a => a.Id != "dispo").Select(a => new PalItem { Kind = Widgets.Act, Title = a.Title, Family = a.Family, Tip = a.Tip, Opt = new Dictionary<string, string> { { "a", a.Id } } })
                .Concat(new[] { Volumes("InGame", "Jeu et Discord à fond, Spotify et navigateur à 0", Mix.InGame), Volumes("Low Spotify", "Jeu et Discord à fond, Spotify à 20 %, navigateur à 0", Mix.LowMusic) }).ToList();
        }

        static PalItem Volumes(string name, string tip, string mix)
        {
            return new PalItem { Kind = Widgets.Act, Title = "Volumes « " + name + " »", Family = "Son et Discord", Tip = tip, Opt = new Dictionary<string, string> { { "a", Mix.Id }, { "p", mix }, { "pn", Mix.Text(mix) }, { "nom", name } } };
        }

        /// <summary>Le texte du bouton : celui choisi, sinon celui de l'action (avec ce qu'elle vise quand c'est court).</summary>
        public static string Label(BlockPlace b)
        {
            string own = Widgets.Get(b, "nom");
            if (own.Length > 0) return own;
            var d = Def(Widgets.Get(b, "a"));
            if (d == null) return "Action";
            string p = Widgets.Get(b, "pn", Widgets.Get(b, "p"));   // pn = nom lisible de ce qui est choisi (serveur, préréglage…)
            if (d.Id == "minuteur" && p.Length > 0) return Widgets.Get(b, "p2").Length > 0 ? Widgets.Get(b, "p2") : "Min. " + p;
            if (d.Id == "dodo") return "Musique " + SleepTimer.Minutes(p) + " min";
            if (d.Id == "eteindredans" && p.Length > 0) return "Éteindre " + p + " min";
            if ((d.Id == "preset" || d.Id == "dispo" || d.Id == "page" || d.Id == "outil" || d.Id == "muteapp") && p.Length > 0) return p;
            return d.Short;
        }

        public static readonly string[] Colors = { "|D'origine", "bleu|Bleu", "vert|Vert", "rouge|Rouge", "orange|Orange", "violet|Violet", "rose|Rose", "gris|Gris" };

        public static readonly string[] Glyphs =
        {
            "|Celle de l'action", "|Caméra", "|Appareil photo", "|Drapeau", "|Manette", "|Micro", "|Casque", "|Son", "|Lecture",
            "|Marche / arrêt", "|Cadenas", "|Dossier", "|Globe", "|Clavier", "|Éclair", "|Étoile", "|Cœur", "|Maison",
            "|Chrono", "|Message", "|Recharger", "|Disquette", "|Écran", "|Engrenage", "|Musique", "|Personne", "|Monde",
        };

        static OptDef O(string key, string label, string type, string hint = null, params string[] choices) { return new OptDef { Key = key, Label = label, Type = type, Hint = hint, Choices = choices }; }

        public static List<OptDef> Options(BlockPlace b)
        {
            var l = new List<OptDef>();
            var d = Def(Widgets.Get(b, "a"));
            if (d != null && d.Id == Chain) l.Add(O("steps", "Actions à enchaîner", "steps"));
            if (d != null && d.Pick != null) l.Add(O("p", d.PickLabel ?? "Réglage", d.Pick, d.Tip));
            if (d != null && d.Pick2Label != null) l.Add(O("p2", d.Pick2Label, "text"));
            if (d != null && d.Id == Auto.Duck) l.Add(O("p", "La musique passe à", "choice", "Une part de son volume du moment.", "10|10 %", "20|20 %", "|30 %", "50|50 %", "70|70 %"));
            if (d != null && (d.Id == Chain || Auto.Can(d.Id, ""))) { l.Add(Auto.Option(d.Id)); l.AddRange(Auto.More); }
            l.Add(O("nom", "Texte du bouton", "text", "Vide : celui de l'action"));
            l.Add(O("ico", "Icône", "choice", null, Glyphs));
            l.Add(O("coul", "Couleur", "choice", null, Colors));
            l.Add(O("aff", "Affichage", "choice", null, "|Icône et texte", "i|Icône seule", "t|Texte seul"));
            l.Add(O(Long, "En restant appuyé", "steps"));
            l.Add(O("key", "Raccourci clavier", "text", "Exemples : Ctrl+Alt+F1, F13. Vide : aucun."));
            return l;
        }

        // ---------------------------------------------------------------- enchaînements

        public class Step { public string A = "", P = "", P2 = "", Pn = ""; }

        /// <summary>Les étapes d'un enchaînement : une par ligne, « action ⇥ réglage ⇥ réglage 2 ⇥ nom lisible ».</summary>
        public static List<Step> ParseSteps(string s)
        {
            var res = new List<Step>();
            foreach (var line in (s ?? "").Split('\n'))
            {
                var p = line.Split('\t');
                if (p[0].Trim().Length == 0) continue;
                if (p[0] != Wait && (Def(p[0]) == null || p[0] == Chain)) continue;   // inconnue, ou un enchaînement dans un enchaînement
                res.Add(new Step { A = p[0], P = p.Length > 1 ? p[1] : "", P2 = p.Length > 2 ? p[2] : "", Pn = p.Length > 3 ? p[3] : "" });
                if (res.Count >= 12) break;
            }
            return res;
        }

        static string Clean(string s) { return (s ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " "); }

        public static string FormatSteps(List<Step> steps)
        {
            return string.Join("\n", (steps ?? new List<Step>()).Take(12).Select(x => x.A + "\t" + Clean(x.P) + "\t" + Clean(x.P2) + "\t" + Clean(x.Pn)));
        }

        public static string StepText(Step s)
        {
            if (s.A == Wait) return "Attendre " + WaitSeconds(s) + " s";
            var d = Def(s.A);
            if (d == null) return s.A;
            string p = s.Pn.Length > 0 ? s.Pn : s.P;
            return d.Title + (p.Length > 0 ? " : " + (p.Length > 40 ? p.Substring(0, 40) + "…" : p) : "");
        }

        public static int WaitSeconds(Step s)
        {
            int n;
            return int.TryParse(s.P, out n) ? Math.Max(1, Math.Min(600, n)) : 2;
        }

        /// <summary>Un enchaînement demande-t-il deux clics (une de ses actions est risquée) ?</summary>
        public static bool Risky(string a, string steps)
        {
            if (a != Chain) { var d = Def(a); return d != null && d.Danger; }
            return ParseSteps(steps).Any(s => { var d = Def(s.A); return d != null && d.Danger; });
        }

        // ---------------------------------------------------------------- textes et touches

        /// <summary>Une adresse de site sûre à ouvrir : http ou https seulement (« exemple.fr » devient « https://exemple.fr »). Null sinon.</summary>
        public static string SiteUrl(string s)
        {
            s = (s ?? "").Trim();
            if (s.Length == 0 || s.IndexOfAny(new[] { ' ', '"', '\n', '\r' }) >= 0) return null;
            if (!s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                if (s.Contains("://") || s.IndexOf(':') == 1 || s.StartsWith("\\") || !s.Contains(".")) return null;
                s = "https://" + s;
            }
            Uri u;
            return Uri.TryCreate(s, UriKind.Absolute, out u) && (u.Scheme == "http" || u.Scheme == "https") ? u.AbsoluteUri : null;
        }

        /// <summary>Un texte à taper, écrit pour SendKeys : ses caractères spéciaux sont pris tels quels.</summary>
        public static string SendKeysText(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in (s ?? "").Replace("\r", ""))
            {
                if (c == '\n') sb.Append("{ENTER}");
                else if ("+^%~(){}[]".IndexOf(c) >= 0) sb.Append('{').Append(c).Append('}');
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }

    /// <summary>Chronomètre : le temps écoulé tient dans les réglages du widget, pour survivre à un redémarrage.</summary>
    public static class Stopwatches
    {
        const string F = "yyyy-MM-dd HH:mm:ss";

        public static bool Running(BlockPlace b) { return Widgets.Get(b, "t0").Length > 0; }

        public static double Elapsed(BlockPlace b, DateTime now)
        {
            double done;
            double.TryParse(Widgets.Get(b, "el", "0"), NumberStyles.Float, CultureInfo.InvariantCulture, out done);
            DateTime t0;
            if (DateTime.TryParseExact(Widgets.Get(b, "t0"), F, CultureInfo.InvariantCulture, DateTimeStyles.None, out t0)) done += Math.Max(0, (now - t0).TotalSeconds);
            return Math.Min(done, 99 * 3600 + 59 * 60 + 59);
        }

        public static void Toggle(BlockPlace b, DateTime now)
        {
            if (Running(b)) { b.Opt["el"] = Elapsed(b, now).ToString("0.###", CultureInfo.InvariantCulture); b.Opt.Remove("t0"); }
            else b.Opt["t0"] = now.ToString(F, CultureInfo.InvariantCulture);
        }

        public static void Reset(BlockPlace b) { b.Opt.Remove("t0"); b.Opt.Remove("el"); b.Opt.Remove("tours"); }

        /// <summary>Note un tour (dix au plus, le plus récent d'abord).</summary>
        public static void Lap(BlockPlace b, DateTime now)
        {
            var laps = Laps(b);
            laps.Insert(0, Elapsed(b, now));
            b.Opt["tours"] = string.Join(";", laps.Take(10).Select(x => x.ToString("0.###", CultureInfo.InvariantCulture)));
        }

        public static List<double> Laps(BlockPlace b)
        {
            var res = new List<double>();
            foreach (var p in Widgets.Get(b, "tours").Split(';')) { double v; if (double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) res.Add(v); }
            return res;
        }

        public static string Format(double seconds)
        {
            int t = (int)Math.Floor(seconds * 10);
            int h = t / 36000, m = t / 600 % 60, s = t / 10 % 60, d = t % 10;
            return (h > 0 ? h + ":" + m.ToString("00") : m.ToString()) + ":" + s.ToString("00") + "," + d;
        }
    }

    /// <summary>Les alarmes posées sur le tableau, affichées ou non : celles des dispositions « au repos » et « en jeu », et celles rangées dans un groupe.</summary>
    public static class Alarms
    {
        public class Due { public string Name; public int Minutes; }

        static IEnumerable<BlockPlace> Of(List<BlockPlace> list)
        {
            foreach (var b in list ?? new List<BlockPlace>())
            {
                if (b == null || b.Hidden) continue;
                string kind = Blocks.KindOf(b.Id);
                if (kind == Widgets.Alarme) yield return b;
                else if (kind == Widgets.Groupe)
                {
                    string items = Widgets.Get(b, "items");
                    if (items.IndexOf(Widgets.Alarme + "#", StringComparison.Ordinal) < 0) continue;
                    foreach (var k in Groups.Parse(items)) if (Blocks.KindOf(k.Id) == Widgets.Alarme) yield return k;
                }
            }
        }

        /// <summary>Les alarmes à faire sonner maintenant, notées comme sonnées (à l'appelant d'enregistrer). La même alarme posée dans les deux
        /// dispositions ne sonne qu'une fois, et c'est celle du tableau affiché (« gameFirst ») qui dit si elle est allumée.</summary>
        public static List<Due> Check(Config c, DateTime now, bool gameFirst) { return Check(c, now, gameFirst ? Pages.Game : Pages.Rest(c)); }

        /// <summary>« shown » : la page affichée ; les alarmes des autres pages sonnent aussi.</summary>
        public static List<Due> Check(Config c, DateTime now, string shown)
        {
            var res = new List<Due>();
            var lists = Pages.Keys(c, true).OrderBy(k => k == shown ? 0 : 1).Select(k => k == Pages.Main ? c.Layout : k == Pages.Game ? c.LayoutGame : Pages.Find(c, k).Blocks).ToList();
            if (c.AlarmRang == null) c.AlarmRang = new Dictionary<string, string>();
            var seen = new HashSet<string>();
            string today = now.ToString("yyyy-MM-dd");
            foreach (var b in lists.SelectMany(Of))
            {
                int min = WidgetTime.ParseClock(Widgets.Get(b, "h"));
                string name = Widgets.Get(b, "nom"), key = min + "|" + name.Trim().ToLowerInvariant(), last;
                if (min < 0 || !seen.Add(key) || Widgets.Get(b, "on") == "0") continue;
                c.AlarmRang.TryGetValue(key, out last);
                if (!WidgetTime.AlarmDue(min, now, last ?? "")) continue;
                foreach (var old in c.AlarmRang.Where(x => x.Value != today).Select(x => x.Key).ToList()) c.AlarmRang.Remove(old);
                c.AlarmRang[key] = today;
                res.Add(new Due { Name = name.Length > 0 ? name : "Alarme", Minutes = min });
            }
            return res;
        }
    }

    /// <summary>Dates des widgets : compte à rebours, alarme, poste de la semaine.</summary>
    public static class WidgetTime
    {
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        /// <summary>« 25/12/2026 18:00 », « 25/12/2026 », « 25/12 18:00 », « 25/12 » (prochaine occurrence). Null si ce n'est pas une date.</summary>
        public static DateTime? ParseDate(string s, DateTime now)
        {
            s = (s ?? "").Trim().Replace("h", ":");
            if (s.EndsWith(":")) s += "00";
            DateTime d;
            foreach (var f in new[] { "d/M/yyyy H:mm", "d/M/yyyy", "yyyy-MM-dd HH:mm", "yyyy-MM-dd" })
                if (DateTime.TryParseExact(s, f, Fr, DateTimeStyles.None, out d)) return d;
            foreach (var f in new[] { "d/M H:mm", "d/M" })
                if (DateTime.TryParseExact(s + "|" + now.Year, f + "|yyyy", Fr, DateTimeStyles.None, out d)) return d < now ? d.AddYears(1) : d;
            return null;
        }

        /// <summary>« 2 j 4 h », « 3 h 12 », « 12 min », « 45 s ».</summary>
        public static string Until(TimeSpan t)
        {
            if (t.TotalSeconds <= 0) return "C'est l'heure";
            if (t.TotalDays >= 1) return (int)t.TotalDays + " j " + t.Hours + " h";
            if (t.TotalHours >= 1) return (int)t.TotalHours + " h " + t.Minutes.ToString("00");
            if (t.TotalMinutes >= 1) return (int)t.TotalMinutes + " min";
            return (int)t.TotalSeconds + " s";
        }

        /// <summary>« 21:20 » ou « 21h20 » en minutes depuis minuit ; -1 si ce n'est pas une heure.</summary>
        public static int ParseClock(string s)
        {
            var p = (s ?? "").Trim().ToLowerInvariant().Replace("h", ":").Split(':');
            int h, m = 0;
            if (p.Length < 1 || p.Length > 2 || !int.TryParse(p[0], out h)) return -1;
            if (p.Length == 2 && p[1].Length > 0 && !int.TryParse(p[1], out m)) return -1;
            return h < 0 || h > 23 || m < 0 || m > 59 ? -1 : h * 60 + m;
        }

        /// <summary>L'alarme doit-elle sonner ? Une fois par jour, dans les deux minutes qui suivent son heure.</summary>
        public static bool AlarmDue(int minutes, DateTime now, string lastDay)
        {
            if (minutes < 0) return false;
            double late = now.TimeOfDay.TotalMinutes - minutes;
            return late >= 0 && late < 2 && lastDay != now.ToString("yyyy-MM-dd");
        }

        public static DateTime Monday(DateTime d) { return d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7)); }

        static readonly string[] Shifts = { "Matin", "Après-midi", "Nuit" };

        /// <summary>Le poste d'une semaine : celui choisi pour la semaine de référence, puis la rotation (0 : matin → après-midi → nuit ; 1 : l'inverse).</summary>
        public static string Shift(int refShift, DateTime refMonday, bool reverse, DateTime day) { return Shifts[ShiftIndex(refShift, refMonday, reverse, day)]; }

        public static int ShiftIndex(int refShift, DateTime refMonday, bool reverse, DateTime day)
        {
            int weeks = (int)Math.Round((Monday(day) - Monday(refMonday)).TotalDays / 7.0);
            return ((refShift + (reverse ? -weeks : weeks)) % 3 + 3) % 3;
        }

        /// <summary>La semaine de référence du widget « poste », ou null si elle n'a jamais été notée.</summary>
        public static DateTime? ShiftRef(BlockPlace b)
        {
            DateTime d;
            return DateTime.TryParseExact(Widgets.Get(b, "ref"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? (DateTime?)d : null;
        }

        /// <summary>Ramène le réglage du poste à la semaine en cours, sans changer la rotation : « cette semaine » dit alors vrai dans les réglages,
        /// et les enregistrer (même pour une couleur) ne décale plus rien. Jamais réglé : la semaine en cours devient la référence.</summary>
        public static void Rebase(BlockPlace b, DateTime today)
        {
            int shift; int.TryParse(Widgets.Get(b, "cette", "0"), out shift);
            var at = ShiftRef(b);
            if (at != null) b.Opt["cette"] = ShiftIndex(shift, at.Value, Widgets.Get(b, "sens") == "1", today).ToString(CultureInfo.InvariantCulture);
            b.Opt["ref"] = Monday(today).ToString("yyyy-MM-dd");
        }
    }
}
