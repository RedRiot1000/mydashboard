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
                            Meteo = "meteo", Poste = "poste", Texte = "texte", Image = "image", Groupe = "groupe";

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
            D(Serveur, "Un serveur", "Serveurs", 6, 5),
            D(Note, "Note épinglée", "Infos", 6, 6), D(Veille, "Veille de sites", "Infos", 8, 6), D(Meteo, "Météo", "Infos", 5, 4), D(Poste, "Poste de la semaine", "Infos", 5, 3),
            D(Texte, "Texte libre", "Infos", 6, 2), D(Image, "Image", "Infos", 6, 6),
        };

        public static WDef Def(string kind) { return All.FirstOrDefault(d => d.Kind == kind); }

        public static readonly string[] Families = { "Blocs", "Groupes", "Temps", "Jeu", "Son", "PC", "Serveurs", "Infos" };

        public static string Get(BlockPlace b, string key, string def = "")
        {
            string v;
            return b != null && b.Opt != null && b.Opt.TryGetValue(key, out v) && v != null ? v : def;
        }

        static readonly string[][] Measures =
        {
            new[] { "ping", "Ping Internet" }, new[] { "box", "Ping de la box" }, new[] { "gpu", "Charge de la carte graphique" }, new[] { "gpuc", "Température carte graphique" },
            new[] { "cpuc", "Température processeur" }, new[] { "ram", "Mémoire libre" }, new[] { "vram", "Mémoire graphique" }, new[] { "cpu", "Charge du processeur" },
        };
        public static string MeasureLabel(string m) { var x = Measures.FirstOrDefault(z => z[0] == m); return x == null ? "Mesure" : x[1]; }
        public static string MeasureShort(string m)
        {
            switch (m)
            {
                case "ping": return "Internet"; case "box": return "Box"; case "gpu": return "Graphique"; case "gpuc": return "T° graph.";
                case "cpuc": return "T° proc."; case "ram": return "RAM libre"; case "vram": return "VRAM"; case "cpu": return "Processeur";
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
                case Disque: return "Espace libre " + Get(b, "d", "C") + ":";
                case Groupe: return Get(b, "titre").Length > 0 ? "Groupe : " + Get(b, "titre") : "Groupe";
                case Rebours: case Alarme: case Chrono: case Texte:
                    return Get(b, "nom").Length > 0 ? Get(b, "nom") : Def(kind).Title;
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
            l.Add(P(Debit, "Débit internet", "PC", "Ce que le PC reçoit et envoie en ce moment"));
            l.Add(P(Disque, "Espace libre", "PC", "L'espace libre d'un disque", "d", "C"));
            l.Add(P(Batteries, "Batteries", "PC", "Casque, manette, souris : ce que le module Batteries a relevé"));
            l.Add(P(Temoin, "Témoin de blocage", "PC", "Allumé ou éteint (PC à Jour)"));
            l.Add(P(Serveur, "Un serveur", "Serveurs", "Un de tes serveurs : état, joueurs, démarrer, arrêter"));
            l.Add(P(Note, "Note épinglée", "Infos", "Le texte d'une de tes notes"));
            l.Add(P(Veille, "Veille de sites", "Infos", "Les derniers changements trouvés"));
            l.Add(P(Meteo, "Météo", "Infos", "Le temps qu'il fait dans ta ville (open-meteo.com)"));
            l.Add(P(Poste, "Poste de la semaine", "Infos", "Matin, après-midi ou nuit, selon ta rotation"));
            l.Add(P(Texte, "Texte libre", "Infos", "Un titre, un pense-bête"));
            l.Add(P(Image, "Image", "Infos", "Une image de ton PC"));
            return l;
        }

        static OptDef O(string key, string label, string type, string hint = null, params string[] choices) { return new OptDef { Key = key, Label = label, Type = type, Hint = hint, Choices = choices }; }

        /// <summary>Les réglages d'un exemplaire.</summary>
        public static List<OptDef> Options(BlockPlace b)
        {
            switch (Blocks.KindOf(b.Id))
            {
                case Act: return Acts.Options(b);
                case Heure: return new List<OptDef> { O("sec", "Secondes", "choice", null, "|Sans", "1|Avec") };
                case Chrono: return new List<OptDef> { O("nom", "Nom", "text") };
                case Rebours: return new List<OptDef> { O("nom", "Nom", "text", "Wipe, sortie du jeu…"), O("date", "Date et heure", "text", "Exemples : 25/12/2026 18:00, ou 25/12 pour minuit") };
                case Alarme: return new List<OptDef> { O("nom", "Nom", "text"), O("h", "Heure", "text", "Exemple : 21:20"), O("on", "État", "choice", null, "|Allumée", "0|Éteinte") };
                case Mesure: return new List<OptDef> { O("m", "Mesure", "choice", null, Measures.Select(m => m[0] + "|" + m[1]).ToArray()) };
                case Courbe: return new List<OptDef> { O("m", "Courbe", "choice", null, "ping|Ping", "temp|Température de la carte graphique") };
                case VolApp: return new List<OptDef> { O("app", "Appli", "pick:app", "Les applis qui font du son en ce moment") };
                case Disque: return new List<OptDef> { O("d", "Disque", "pick:drive") };
                case Serveur: return new List<OptDef> { O("srv", "Serveur", "pick:server") };
                case Note: return new List<OptDef> { O("note", "Note", "pick:note") };
                case Meteo: return new List<OptDef> { O("ville", "Ville", "text", "La ville est envoyée à open-meteo.com pour avoir la météo") };
                case Poste: return new List<OptDef>
                {
                    O("cette", "Cette semaine, je suis de", "choice", null, "0|Matin", "1|Après-midi", "2|Nuit"),
                    O("sens", "La semaine suivante", "choice", null, "|Matin → Après-midi → Nuit", "1|Matin → Nuit → Après-midi"),
                };
                case Texte: return new List<OptDef> { O("nom", "Texte", "text"), O("taille", "Taille", "choice", null, "|Normale", "g|Grande", "p|Petite") };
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
        public const string Chain = "chaine", Wait = "attendre";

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
            // ---- son et Discord
            A("micro", "Couper / remettre mon micro", "Micro", "", "Son et Discord"), A("casque", "Couper / remettre mon casque", "Casque", "", "Son et Discord"),
            A("tous100", "Tout le vocal à 100 %", "Tous 100 %", "", "Son et Discord"),
            A("mutegen", "Sourdine générale", "Sourdine", "", "Son et Discord"),
            A("volplus", "Volume général +", "Vol +", "", "Son et Discord"), A("volmoins", "Volume général −", "Vol −", "", "Son et Discord"),
            A("muteapp", "Couper / remettre le son d'une appli", "Couper", "", "Son et Discord", null, "pick:app", "Appli"),
            A("preset", "Appliquer un préréglage de volume", "Préréglage", "", "Son et Discord", null, "pick:preset", "Préréglage"),
            A("seul", "Couper tout sauf le jeu", "Jeu seul", "", "Son et Discord"),
            A("sortie", "Changer de sortie audio", "Sortie", "", "Son et Discord", "Passe à la sortie suivante (casque, enceintes, écran)."),
            A("lecture", "Musique : lecture / pause", "Lecture", "", "Son et Discord"), A("suivant", "Musique : titre suivant", "Suivant", "", "Son et Discord"),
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
            A("note", "Nouvelle note rapide", "Note", "", "MyDashboard"),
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
            return All.Select(a => new PalItem { Kind = Widgets.Act, Title = a.Title, Family = a.Family, Tip = a.Tip, Opt = new Dictionary<string, string> { { "a", a.Id } } }).ToList();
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
            if (d.Id == "eteindredans" && p.Length > 0) return "Éteindre " + p + " min";
            if ((d.Id == "preset" || d.Id == "dispo" || d.Id == "outil" || d.Id == "muteapp") && p.Length > 0) return p;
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
            l.Add(O("nom", "Texte du bouton", "text", "Vide : celui de l'action"));
            l.Add(O("ico", "Icône", "choice", null, Glyphs));
            l.Add(O("coul", "Couleur", "choice", null, Colors));
            l.Add(O("aff", "Affichage", "choice", null, "|Icône et texte", "i|Icône seule", "t|Texte seul"));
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
        public static string Shift(int refShift, DateTime refMonday, bool reverse, DateTime day)
        {
            int weeks = (int)Math.Round((Monday(day) - Monday(refMonday)).TotalDays / 7.0);
            int i = ((refShift + (reverse ? -weeks : weeks)) % 3 + 3) % 3;
            return Shifts[i];
        }
    }
}
