using System;
using System.Collections.Generic;
using System.Linq;

namespace MyDashboard.RegieApp
{
    /// <summary>
    /// Les tableaux tout prêts, écrits à raison d'un widget par ligne : « genre:variante x,y,l,h style réglage=valeur|réglage=valeur ».
    /// La grille fait 24 cases sur 24 ; une case est deux fois plus large que haute. Le style est une lettre de Styles, ou « - ».
    /// Une ligne « fond:aur » pose un décor animé derrière tout ; « pol: » choisit la police de toute la suite.
    /// Rien de personnel dedans : ni ville, ni fichier, ni serveur précis.
    /// </summary>
    public static class Models
    {
        static readonly Dictionary<string, string> Styles = new Dictionary<string, string>
        {
            { "-", "" },
            { "n", "fond=0|cadre=0" },                                                                                        // rien derrière
            { "g", "fond=#FFFFFF|lkop=10|cadre=0|lkcoin=22|lkrel=g|lktxt=#F2F4F8|lkombre=1" },                                // verre clair
            { "f", "fond=#08090E|lkop=45|cadre=0|lkcoin=22|lkrel=g|lktxt=#F2F4F8|lkombre=1" },                                // verre fumé
            { "m", "fond=#151A28|lkgrad=#0A0D15|lkdir=v|cadre=#2A3245|lkcoin=22|lktxt=#E6E9EF" },                             // minuit
            { "c", "fond=0|cadre=#5A6580|lkcoin=22|lktxt=#F2F4F8" },                                                          // contour fin
            { "b", "fond=#1B4F8F|lkgrad=#0E7F95|cadre=0|lkcoin=22|lktxt=#F2FAFF|lkrel=g" },                                   // bleu profond
            { "v", "fond=#5B34C9|lkgrad=#A13BB5|cadre=0|lkcoin=22|lktxt=#FBF5FF|lkrel=g" },                                   // violet
            { "r", "fond=#B3263F|lkgrad=#E0562E|cadre=0|lkcoin=22|lktxt=#FFF6F2|lkrel=g" },                                   // braise
            { "e", "fond=#14704A|lkgrad=#1FA06A|cadre=0|lkcoin=22|lktxt=#F0FFF8|lkrel=g" },                                   // émeraude
            { "o", "fond=#A9671A|lkgrad=#D0892A|cadre=0|lkcoin=22|lktxt=#FFF9EE|lkrel=g" },                                   // ambre
            { "i", "fond=#0A1020|cadre=#3DA9FF|lkep=2|lkcoin=22|lkombre=n|lkluc=#3DA9FF|lktxt=#CFE9FF|lkacc=#3DA9FF" },       // néon bleu
            { "k", "fond=#1A0A18|cadre=#FF5FD2|lkep=2|lkcoin=22|lkombre=n|lkluc=#FF5FD2|lktxt=#FFD9F4|lkacc=#FF5FD2" },       // néon rose
            { "j", "fond=#081812|cadre=#2FE6A4|lkep=2|lkcoin=22|lkombre=n|lkluc=#2FE6A4|lktxt=#D6FFF0|lkacc=#2FE6A4" },       // néon vert
            { "p", "fond=#F4EEE2|cadre=0|lkcoin=22|lktxt=#2B2620|lkacc=#B4552D|lkombre=1" },                                  // papier
            { "t", "fond=#030603|cadre=#1F9A3C|lkcoin=0|lktxt=#7CF59A|lkacc=#3FBF5C" },                                       // terminal
        };

        /// <summary>Pose les widgets d'un texte sur une disposition vide. Une ligne incomprise est une faute de ma part : elle lève une erreur, et le test la voit.</summary>
        public static void Fill(List<BlockPlace> l, string text)
        {
            string font = "";
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("pol:")) { font = line.Substring(4).Trim(); continue; }
                var t = line.Split(new[] { ' ' }, 4, StringSplitOptions.RemoveEmptyEntries);
                string kind = t[0].Split(':')[0], sub = t[0].Contains(":") ? t[0].Substring(t[0].IndexOf(':') + 1) : "";
                var b = Blocks.Add(l, kind == "mes" ? Widgets.Mesure : kind == "app" ? Widgets.VolApp : kind == "fond" ? Widgets.Ciel : kind == "pile" ? Widgets.Groupe : kind, null);
                if (b == null) throw new FormatException("widget inconnu : " + line);
                b.Hidden = false;
                if (kind == "fond")
                {
                    b.X = b.Y = 0; b.W = Blocks.Cols; b.H = Blocks.Rows; b.Opt["der"] = "1"; b.Opt["lkcoin"] = "22";
                    if (sub != "etoiles") b.Opt["s"] = sub;
                    if (t.Length > 1) Put(b, string.Join(" ", t.Skip(1)));
                    continue;
                }
                var at = t[1].Split(',').Select(int.Parse).ToArray();
                b.X = at[0]; b.Y = at[1]; b.W = at[2]; b.H = at[3];
                Put(b, Styles[t.Length > 2 ? t[2] : "-"]);
                if (font.Length > 0) b.Opt["lkpol"] = font;
                if (kind == "act") b.Opt["a"] = sub;
                else if (kind == "mes" || kind == Widgets.Courbe) b.Opt["m"] = sub;
                else if (kind == "app") b.Opt["app"] = sub;
                else if (kind == Widgets.Ciel) { if (sub != "etoiles") b.Opt["s"] = sub; }
                else if (kind == "pile") { b.Opt["pile"] = "1"; b.Opt["items"] = Inside(sub); }
                else if (sub.Length > 0) b.Opt["allure"] = sub;
                if (t.Length > 3) Put(b, t[3]);
            }
        }

        static void Put(BlockPlace b, string opts)
        {
            foreach (var o in opts.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int i = o.IndexOf('=');
                string k = o.Substring(0, i).Trim(), v = o.Substring(i + 1).Trim();
                if (k == "fond" || k == "cadre") Look.Set(b, k, v); else b.Opt[k] = v;
            }
        }

        /// <summary>Le contenu d'une pile : « heure/mes-ping/morceau-vin@musique », le moment après le « @ ».</summary>
        static string Inside(string s)
        {
            var l = new List<BlockPlace>();
            foreach (var x in s.Split('/'))
            {
                string when = x.Contains("@") ? x.Split('@')[1] : "", what = x.Split('@')[0], kind = what.Split('-')[0], sub = what.Contains("-") ? what.Split('-')[1] : "";
                var b = new BlockPlace { Id = Groups.NewId(kind == "mes" ? Widgets.Mesure : kind), X = l.Count % 3 * 8, Y = l.Count / 3 * 8, W = 8, H = 8 };
                if (sub.Length > 0) b.Opt[kind == "mes" || kind == Widgets.Courbe ? "m" : "allure"] = sub;
                if (when.Length > 0) b.Opt[Moments.Key] = when;
                l.Add(b);
            }
            return Groups.Format(l);
        }

        static Boards.Def M(string family, string name, string theme, string tip, string text) { return new Boards.Def { Family = family, Name = name, Theme = theme, Tip = tip, Text = text }; }

        public const string Start = "Pour commencer", Play = "Jeu", Music = "Musique", Chat = "Discord", Day = "Quotidien", Pc = "PC", Mood = "Ambiances", Show = "Démonstrations";
        public static readonly string[] Families = { Start, Play, Music, Chat, Day, Pc, Mood, Show };

        public static IEnumerable<Boards.Def> More()
        {
            return new[]
            {
                // ---------------------------------------------------------------- pour commencer
                M(Start, "Très simple", "ocean", "Six grandes choses, lisibles de loin", @"
                    heure:geant 0,0,12,12 m
                    morceau 12,0,12,12 m btn=1
                    volgen 0,12,12,6 m
                    app:Discord 0,18,12,6 m
                    act:clip 12,12,4,12 b
                    act:shot 16,12,4,12 b
                    act:micro 20,12,4,12 b"),
                M(Start, "Tout en un", "", "Presque tout sur un écran, avec deux piles de widgets à faire tourner à la molette", @"
                    heure 0,0,5,5 -
                    date 0,5,5,3 -
                    morceau 5,0,9,8 - btn=1
                    volgen 14,0,10,4 -
                    app:Discord 14,4,10,4 -
                    salon 0,8,6,10 -
                    stream 6,8,12,10 -
                    pile:courbe-ping/courbe-temp/records/derniere 18,8,6,5 -
                    pile:gourmands/msgs/batteries/journal 18,13,6,11 -
                    mes:ping 0,18,3,3 - rea=bord
                    mes:gpuc 3,18,3,3 - rea=bord
                    mes:cpuc 0,21,3,3 - rea=bord
                    mes:fps 3,21,3,3 -
                    act:clip 6,18,2,6 -
                    act:shot 8,18,2,6 -
                    act:lag 10,18,2,6 -
                    act:micro 12,18,2,6 -
                    act:casque 14,18,2,6 -
                    act:sortie 16,18,2,6 -"),

                // ---------------------------------------------------------------- jeu
                M(Play, "Cockpit", "braise", "Des compteurs à aiguille, comme un tableau de bord de voiture", @"
                    fond:part
                    mes:gpuc 0,0,7,12 n allure=cad
                    mes:ping 7,0,10,15 n allure=cad
                    mes:cpuc 17,0,7,12 n allure=cad
                    mes:gpu 0,12,3,6 n allure=ann
                    mes:vram 3,12,4,6 n allure=ann
                    mes:cpu 17,12,4,6 n allure=ann
                    mes:ram 21,12,3,6 n allure=ann
                    jeu 7,15,10,3 n
                    courbe:temp 0,18,8,6 f allure=aire
                    act:clip 8,18,2,6 r
                    act:lag 10,18,2,6 r
                    act:seul 12,18,2,6 r
                    act:shot 14,18,2,6 r
                    courbe:ping 16,18,8,6 f allure=aire"),
                M(Play, "Avant de jouer", "ocean", "Tes jeux en affiches, ta dernière partie et ce qu'il faut vérifier avant de lancer", @"
                    texte 0,0,16,3 n nom=On joue à quoi ?|taille=g|al=g
                    heure 16,0,8,3 n
                    lanceur 0,3,16,9 m
                    derniere 16,3,8,5 m
                    tempsjeu 16,8,4,4 m
                    jeu 20,8,4,4 m
                    batteries 16,12,8,6 m rea=bord
                    mes:ping 0,12,4,6 m rea=fond
                    mes:gpuc 4,12,4,6 m rea=fond
                    mes:ram 8,12,4,6 m rea=fond
                    disque 12,12,4,6 m d=C|rea=fond
                    roue 16,18,8,6 n liste=Solo, À plusieurs, Un vieux jeu, Une nouveauté
                    act:sortie 0,18,4,6 b
                    act:seul 4,18,4,6 b
                    act:tampon 8,18,4,6 b
                    act:taches 12,18,4,6 b"),
                M(Play, "Soirée entre potes", "neon", "Les scores, la roue, le dé et qui parle le plus", @"
                    fond:bul
                    score 0,0,15,8 f nom=Ce soir|eq=Équipe 1, Équipe 2, Équipe 3
                    roue 15,0,9,15 n liste=On rejoue, On change de jeu, Le perdant choisit, Pause, Au hasard, Revanche
                    salon 0,8,8,9 f
                    parole 8,8,7,9 f
                    tirage 0,17,4,7 n
                    tirage 4,17,4,7 n quoi=piece
                    compteur 8,17,7,7 f nom=Fous rires
                    act:clip 15,15,3,5 v
                    act:shot 18,15,3,5 v
                    act:tous100 21,15,3,5 v
                    volgen 15,20,9,4 f"),
                M(Play, "Streameur", "rubis", "Vidéo, clips, micro, messages et temps qui passe", @"
                    act:video 0,0,6,8 r nom=Enregistrer
                    act:tampon 6,0,3,8 m
                    act:clip30 9,0,3,8 m
                    act:clip300 12,0,3,8 m
                    chrono 15,0,9,8 m nom=En direct depuis
                    act:micro 0,8,3,6 m
                    act:casque 3,8,3,6 m
                    act:mutegen 0,14,3,5 m
                    act:shot 3,14,3,5 m
                    clips 6,8,9,11 m quoi=clips
                    msgs 15,8,9,11 m
                    onde 0,19,9,5 n s=bas
                    mes:fps 9,19,3,5 m rea=bord
                    mes:gpu 12,19,3,5 m rea=bord
                    volgen:rond 15,19,3,5 m
                    app:Discord 18,19,3,5 m allure=rond
                    act:lienclip 21,19,3,5 m"),
                M(Play, "Compétition", "graphite", "Le strict utile : ping, images par seconde et rien qui distrait", @"
                    pol: Bahnschrift
                    mes:ping 0,0,12,12 n allure=num|rea=fond
                    mes:fps 12,0,12,12 n allure=num|rea=fond|rea1=120|rea2=60
                    courbe:ping 0,12,24,5 n allure=aire
                    records 0,17,7,7 c
                    memo 7,17,7,7 c
                    reflexe 14,17,4,7 c
                    act:seul 18,17,2,7 c
                    act:lag 20,17,2,7 c
                    act:clip 22,17,2,7 c"),
                M(Play, "Mes statistiques", "lavande", "Ce que tu joues, combien de temps, et tes records", @"
                    bilan 0,0,8,14 m
                    semjeu 8,0,16,8 m j=14
                    topjeux 8,8,8,10 m p=mois
                    records 16,8,8,10 m
                    derniere 0,14,8,5 m
                    tempsjeu 0,19,4,5 v
                    jeu 4,19,4,5 v
                    compteur 8,18,8,6 m nom=Victoires
                    courbe:ping 16,18,8,6 m allure=aire"),
                M(Play, "Survie", "foret", "Pour Rust, Zomboid ou Valheim : mémo du jeu, liste, serveurs et compte à rebours", @"
                    rebours:num 0,0,10,6 e nom=Prochain wipe|lkacc=#EFFFF8
                    meteo 10,0,7,6 m
                    heure 17,0,7,6 m
                    memo 0,6,8,12 m
                    liste 8,6,7,12 m nom=À faire sur la base
                    srvs 15,6,9,7 m
                    salon 15,13,9,5 m style=rond|titre=0
                    act:minuteur 0,18,2,6 e p=10|nom=10 min
                    act:minuteur 2,18,2,6 e p=30|nom=30 min
                    minuteurs 4,18,8,6 m
                    act:clip 12,18,2,6 e
                    act:shot 14,18,2,6 e
                    act:lag 16,18,2,6 e
                    mes:ping 18,18,3,6 m rea=bord
                    mes:fps 21,18,3,6 m"),
                M(Play, "Un œil dessus", "noir", "Peu de lumière, peu de choses : parfait à côté d'un jeu sombre", @"
                    heure 0,0,6,5 n
                    jeu 6,0,12,5 n
                    mes:ping 18,0,6,5 n rea=bord
                    salon 0,5,6,13 n titre=0
                    stream 6,5,12,13 - barre=0
                    mes:gpuc 18,5,6,5 n
                    mes:cpuc 18,10,6,4 n
                    mes:fps 18,14,6,4 n
                    morceau 0,18,12,6 n
                    volgen 12,18,12,3 n
                    app:Discord 12,21,12,3 n"),

                // ---------------------------------------------------------------- musique
                M(Music, "Platine", "or", "Un grand vinyle qui tourne, et les volumes comme sur un ampli", @"
                    fond:part vit=0
                    morceau:vin 0,0,16,17 n
                    volgen:rond 16,0,8,12 n
                    app:Spotify 16,12,4,7 n allure=rond
                    app:Discord 20,12,4,7 n allure=rond
                    act:precedent 0,17,3,7 f
                    act:lecture 3,17,4,7 o
                    act:suivant 7,17,3,7 f
                    onde 10,17,6,7 n s=bas
                    act:duck 16,19,4,5 f
                    act:dodo 20,19,4,5 f"),
                M(Music, "Grande pochette", "spotify", "La pochette en immense, avec les derniers morceaux à côté", @"
                    morceau:fond 0,0,14,24 -
                    heure 14,0,10,5 n
                    ecoutes 14,5,10,10 m
                    act:precedent 14,15,3,5 e
                    act:lecture 17,15,4,5 e
                    act:suivant 21,15,3,5 e
                    app:Spotify 14,20,10,4 m"),
                M(Music, "Table de mixage", "noir", "Un curseur vertical par appli, comme en studio", @"
                    volgen:plein 0,0,4,18 m
                    app:Spotify 4,0,4,18 m allure=plein|lkacc=#1DB954
                    app:Discord 8,0,4,18 m allure=plein|lkacc=#5865F2
                    onde 12,0,12,8 n
                    morceau 12,8,12,6 m btn=1
                    act:sortie 12,14,3,4 m
                    act:duck 15,14,3,4 m
                    act:seul 18,14,3,4 m
                    act:tous100 21,14,3,4 m
                    act:mutegen 0,18,4,6 r
                    act:volmoins 4,18,4,6 m
                    act:volplus 8,18,4,6 m
                    act:micro 12,18,4,6 b
                    act:casque 16,18,4,6 b
                    act:dodo 20,18,4,6 b"),
                M(Music, "Ça danse", "neon", "Tout bouge avec le son : le cercle, les barres et les vagues", @"
                    fond:vag vit=v
                    onde 0,0,8,12 n s=cercle
                    heure:ann 8,0,8,12 n sec=1
                    onde 16,0,8,12 n s=cercle|lkacc=#3DA9FF
                    morceau 4,12,16,6 f btn=1
                    onde 0,18,24,6 n s=bas
                    act:precedent 0,12,4,6 k
                    act:suivant 20,12,4,6 k"),

                // ---------------------------------------------------------------- discord
                M(Chat, "Mur de streams", "discord", "Tous les streams de l'appel rangés tout seuls, le reste sur le côté", @"
                    mur 0,0,19,24 -
                    salon 19,0,5,14 -
                    act:micro 19,14,2,4 -
                    act:casque 21,14,3,4 -
                    volgen 19,18,5,3 -
                    heure 19,21,5,3 n"),
                M(Chat, "Deux streams", "discord", "Deux streams côte à côte, les gens et les messages dessous", @"
                    stream 0,0,12,15 - n=1
                    stream 12,0,12,15 - n=2
                    salon 0,15,9,9 -
                    msgs 9,15,9,9 -
                    act:micro 18,15,3,4 -
                    act:casque 21,15,3,4 -
                    volgen 18,19,6,5 -"),
                M(Chat, "Quatre streams", "noir", "Quatre cases égales, et les photos de ceux qui sont là", @"
                    stream 0,0,12,11 - n=1
                    stream 12,0,12,11 - n=2
                    stream 0,11,12,11 - n=3
                    stream 12,11,12,11 - n=4
                    salon 0,22,18,2 n style=rond|titre=0
                    heure 18,22,6,2 n"),
                M(Chat, "Vocal en grand", "discord", "Les gens d'abord : qui parle, qui a le plus parlé, et les messages", @"
                    fond:aur
                    salon 0,0,10,8 f
                    stream 0,8,10,10 g
                    parole 10,0,7,11 g
                    msgs 17,0,7,18 g
                    heure 10,11,7,4 n
                    tirage 10,15,3,9 n quoi=piece
                    compteur 13,15,4,9 g nom=Fous rires
                    act:micro 0,18,2,6 g
                    act:casque 2,18,2,6 g
                    act:tous100 4,18,2,6 g
                    act:duck 6,18,2,6 g
                    act:sortie 8,18,2,6 g
                    app:Discord 17,18,7,3 g
                    volgen 17,21,7,3 g"),

                // ---------------------------------------------------------------- quotidien
                M(Day, "Le matin", "glace", "Météo, soleil, calendrier et ce qu'il y a à faire aujourd'hui", @"
                    meteo:dessin 0,0,10,9 b jours=5
                    heure 10,0,7,5 m
                    date:feu 17,0,7,9 n
                    soleil 10,5,7,8 m
                    heures 0,9,10,6 m
                    liste 0,15,10,9 m nom=Chaque jour|raz=jour
                    mois 17,9,7,15 m
                    poste 10,13,7,4 m
                    anniv 10,17,7,7 m"),
                M(Day, "Au travail", "cafe", "Minuterie de concentration, liste à cocher, pauses et musique basse", @"
                    pomo 0,0,9,16 m
                    liste 9,0,8,16 m nom=Aujourd'hui
                    heure 17,0,7,5 n
                    progres 17,5,7,5 m
                    rappel 17,10,7,6 m
                    act:minuteur 0,16,3,8 o p=5|nom=5 min
                    act:minuteur 3,16,3,8 o p=15|nom=15 min
                    act:minuteur 6,16,3,8 o p=45|nom=45 min
                    minuteurs 9,16,5,8 m
                    act:note 14,16,3,8 o
                    morceau 17,16,7,5 m
                    volgen 17,21,7,3 m"),
                M(Day, "Ma semaine", "menthe", "Le mois, tes habitudes, ton poste et l'avancée de l'année", @"
                    mois 0,0,10,15 m
                    habitude 10,0,14,5 m nom=Sport
                    habitude 10,5,14,5 m nom=Lecture
                    habitude 10,10,14,5 m nom=Se coucher tôt
                    progres 0,15,8,9 n p=annee|s=pts
                    progres 8,15,5,9 n p=semaine|s=ann
                    poste 13,15,6,4 e
                    rebours 13,19,6,5 m nom=Vacances
                    anniv 19,15,5,9 m"),
                M(Day, "Minuteurs", "braise", "Pour cuisiner ou ne rien rater : de gros boutons de durée", @"
                    act:minuteur 0,0,4,8 r p=3|nom=3 min
                    act:minuteur 4,0,4,8 r p=5|nom=5 min
                    act:minuteur 8,0,4,8 r p=10|nom=10 min
                    act:minuteur 0,8,4,8 o p=15|nom=15 min
                    act:minuteur 4,8,4,8 o p=20|nom=20 min
                    act:minuteur 8,8,4,8 o p=30|nom=30 min
                    minuteurs 12,0,12,8 m
                    chrono 12,8,12,11 m
                    heure 0,16,12,8 n
                    alarme 12,19,6,5 m
                    act:lecture 18,19,3,5 m
                    act:suivant 21,19,3,5 m"),
                M(Day, "Bons plans", "menthe", "Les prix et les sites que tu suis, avec la météo du jour", @"
                    prix 0,0,14,13 m
                    veille 0,13,14,11 m
                    heure 14,0,10,5 n
                    meteo 14,5,10,6 m jours=3
                    act:veillesites 14,11,5,6 e
                    act:note 19,11,5,6 e
                    liste 14,17,10,7 m nom=Courses"),
                M(Day, "Autour du monde", "ocean", "L'heure de huit villes, pour les amis et les sorties de jeux", @"
                    fond:etoiles
                    ailleurs:aig 0,0,6,11 n z=Pacific Standard Time
                    ailleurs:aig 6,0,6,11 n z=Eastern Standard Time
                    ailleurs:aig 12,0,6,11 n z=E. South America Standard Time
                    ailleurs:aig 18,0,6,11 n z=GMT Standard Time
                    ailleurs:aig 0,11,6,11 n z=Arabian Standard Time
                    ailleurs:aig 6,11,6,11 n z=Korea Standard Time
                    ailleurs:aig 12,11,6,11 n z=Tokyo Standard Time
                    ailleurs:aig 18,11,6,11 n z=AUS Eastern Standard Time
                    texte 0,22,24,2 n nom=Chaque ville se change dans ses réglages|taille=p"),

                // ---------------------------------------------------------------- pc
                M(Pc, "Surveillance", "graphite", "Températures, charge, programmes gourmands : chaque case vire au rouge si ça chauffe", @"
                    mes:cpuc 0,0,6,6 m rea=fond
                    mes:gpuc 6,0,6,6 m rea=fond
                    mes:cpu 12,0,6,6 m rea=fond
                    mes:gpu 18,0,6,6 m rea=fond
                    gourmands 0,6,8,12 m
                    gourmands 8,6,8,12 m m=ram
                    anneaux 16,6,8,12 m nb=4
                    mes:ram 0,18,4,6 m rea=fond
                    disque 4,18,4,6 m d=C|rea=fond
                    debit 8,18,5,6 m
                    temoin 13,18,5,6 m
                    act:taches 18,18,3,6 b
                    act:analysepc 21,18,3,6 b"),
                M(Pc, "Pourquoi ça lag ?", "glace", "Box, internet ou PC : de quoi voir d'où vient le problème", @"
                    mes:ping 0,0,8,8 m allure=cad|rea=bord
                    mes:box 8,0,8,8 m allure=cad|rea=bord
                    mes:gpuc 16,0,8,8 m allure=cad|rea=bord
                    courbe:ping 0,8,16,7 m allure=aire
                    debit 16,8,8,4 m
                    jeu 16,12,8,3 m
                    gourmands 0,15,8,9 m
                    journal 8,15,8,9 m quoi=1
                    act:lag 16,15,4,9 r
                    act:fiche 20,15,4,9 b"),
                M(Pc, "Mes serveurs", "terminal", "Tes serveurs de jeu, la charge du PC et l'heure", @"
                    srvs 0,0,13,9 m
                    courbe:ping 0,9,13,6 m allure=aire
                    heure:vol 13,0,11,7 n
                    mes:cpu 13,7,5,8 n allure=ann
                    mes:ram 18,7,6,8 m allure=num
                    debit 0,15,7,4 m
                    disque 0,19,7,5 m d=C|rea=bord
                    gourmands 7,15,9,9 m m=ram
                    msgs 16,15,8,9 m nb=5"),
                M(Pc, "Plein de boutons", "", "Trente boutons rangés par couleur, comme un petit clavier à côté du tien", @"
                    act:clip 0,0,4,5 v
                    act:clip60 4,0,4,5 v
                    act:shot 8,0,4,5 v
                    act:shotzone 12,0,4,5 v
                    act:video 16,0,4,5 v
                    act:texte 20,0,4,5 v
                    act:micro 0,5,4,5 b
                    act:casque 4,5,4,5 b
                    act:mutegen 8,5,4,5 b
                    act:sortie 12,5,4,5 b
                    act:tous100 16,5,4,5 b
                    act:seul 20,5,4,5 b
                    act:precedent 0,10,4,5 e
                    act:lecture 4,10,4,5 e
                    act:suivant 8,10,4,5 e
                    act:duck 12,10,4,5 e
                    act:volmoins 16,10,4,5 e
                    act:volplus 20,10,4,5 e
                    act:versautre 0,15,4,5 o
                    act:sansbordure 4,15,4,5 o
                    act:toutreduire 8,15,4,5 o
                    act:lag 12,15,4,5 o
                    act:note 16,15,4,5 o
                    act:pagesuiv 20,15,4,5 o
                    act:verrouiller 0,20,4,4 r
                    act:ecrans 4,20,4,4 r
                    act:taches 8,20,4,4 r
                    act:corbeille 12,20,4,4 r
                    act:veille 16,20,4,4 r
                    act:eteindre 20,20,4,4 r"),

                // ---------------------------------------------------------------- ambiances
                M(Mood, "Nuit étoilée", "noir", "La lune, les étoiles et une horloge : pour finir la soirée", @"
                    fond:etoiles
                    lune 0,0,9,18 n
                    heure:geant 9,3,15,9 n
                    date 9,12,15,3 n
                    act:dodo 9,16,5,6 c p=30
                    act:lecture 14,16,5,6 c
                    act:ecrans 19,16,5,6 c
                    lumiere 0,19,8,5 n"),
                M(Mood, "Aurore boréale", "menthe", "Du verre posé sur une aurore verte", @"
                    fond:aur lkacc=#2FD6A4
                    heure:let 0,0,14,8 n
                    meteo:dessin 14,0,10,8 g jours=3
                    morceau 0,8,10,8 g btn=1
                    salon 10,8,7,16 f
                    soleil 17,8,7,8 g
                    volgen 0,16,10,4 g
                    app:Discord 0,20,10,4 g
                    act:clip 17,16,2,8 g
                    act:shot 19,16,2,8 g
                    act:micro 21,16,3,8 g"),
                M(Mood, "Sous l'eau", "ocean", "Des bulles qui montent, des mesures en gouttes", @"
                    fond:bul lkacc=#22B3C4
                    mes:gpu 0,0,6,12 n allure=liq
                    mes:cpu 6,0,6,12 n allure=liq
                    mes:ram 12,0,6,12 n allure=liq
                    disque:liq 18,0,6,12 n d=C
                    heure:geant 0,12,12,7 n
                    rappel 12,12,6,7 g
                    onde 18,12,6,7 n s=onde
                    morceau 0,19,10,5 g
                    volgen 10,19,8,5 g
                    act:lecture 18,19,3,5 g
                    act:suivant 21,19,3,5 g"),
                M(Mood, "Sous la neige", "glace", "Des flocons, la météo des prochaines heures et un chocolat chaud", @"
                    fond:neige
                    heure:geant 0,0,12,9 n
                    meteo:dessin 12,0,12,9 g jours=5
                    heures 0,9,24,6 g n=24
                    rebours:num 0,15,9,9 g nom=Noël|date=25/12
                    morceau 9,15,9,9 g btn=1
                    liste 18,15,6,9 g nom=Cadeaux"),
                M(Mood, "Jour de pluie", "graphite", "La pluie derrière la vitre, une horloge calme et de la musique", @"
                    fond:pluie
                    heure:aig 0,0,9,16 n
                    morceau:vin 9,0,15,12 n
                    date:num 9,12,7,7 n
                    progres 16,12,8,7 f
                    act:minuteur 0,17,3,7 f p=20|nom=Thé
                    act:dodo 3,17,3,7 f
                    act:note 6,17,3,7 f
                    volgen 9,19,15,5 f"),
                M(Mood, "Coucher de soleil", "braise", "Des cartes orange et violettes, et la course du soleil", @"
                    fond:vag lkacc=#FF7A45
                    soleil 0,0,14,12 n
                    heure:geant 14,0,10,7 n
                    date 14,7,10,5 n
                    morceau 0,12,12,7 r btn=1
                    meteo 12,12,6,7 o
                    salon 18,12,6,12 m titre=0
                    volgen 0,19,9,5 r
                    act:clip 9,19,3,5 o
                    act:shot 12,19,3,5 o
                    act:micro 15,19,3,5 o"),
                M(Mood, "Néon", "neon", "Des traits fins qui brillent dans le noir", @"
                    pol: Bahnschrift
                    heure 0,0,8,7 k
                    morceau 8,0,16,7 i btn=1|cbx=#3DA9FF
                    salon 0,7,8,11 i
                    mes:ping 8,7,4,5 j
                    mes:gpuc 12,7,4,5 j
                    mes:fps 8,12,4,6 j
                    mes:cpu 12,12,4,6 j
                    courbe:ping 16,7,8,5 k allure=aire
                    onde 16,12,8,6 k
                    act:clip 0,18,3,6 k
                    act:shot 3,18,3,6 k
                    act:lag 6,18,3,6 k
                    volgen 9,18,9,6 i
                    act:micro 18,18,3,6 j
                    act:casque 21,18,3,6 j"),
                M(Mood, "Papier crème", "cafe", "Clair, avec une belle police : change des tableaux sombres", @"
                    pol: Georgia
                    date:feu 0,0,6,11 n
                    heure 6,0,10,6 p
                    meteo 16,0,8,6 p
                    morceau 6,6,18,5 p cbx=#B4552D
                    mois 0,11,8,13 p
                    liste 8,11,8,13 p nom=À faire
                    note 16,11,8,8 p ajout=0
                    volgen 16,19,8,5 p"),
                M(Mood, "Terminal", "terminal", "Vert sur noir, comme dans les vieux films de pirates informatiques", @"
                    pol: Consolas
                    heure 0,0,10,6 t sec=1
                    date 10,0,14,3 t
                    debit 10,3,7,3 t
                    temoin 17,3,7,3 t
                    gourmands 0,6,8,12 t
                    journal 8,6,9,12 t
                    anneaux 17,6,7,12 t
                    courbe:ping 0,18,10,6 t
                    mes:ping 10,18,4,3 t
                    mes:cpuc 10,21,4,3 t
                    act:taches 14,18,3,6 t
                    act:verrouiller 17,18,3,6 t
                    act:shot 20,18,4,6 t"),
                M(Mood, "Presque rien", "noir", "L'heure, la musique, et c'est tout", @"
                    heure:geant 3,4,18,11 n
                    date 6,15,12,3 n
                    morceau 6,19,12,5 n"),

                // ---------------------------------------------------------------- démonstrations
                M(Show, "Toutes les horloges", "lavande", "Les huit façons de montrer l'heure, côte à côte", @"
                    heure:aig 0,0,6,12 n sec=1
                    heure:ann 6,0,6,12 n sec=1
                    heure:vol 12,0,12,7 n
                    heure:let 12,7,12,5 n
                    heure:pile 0,12,5,12 n
                    heure:geant 5,12,11,7 n
                    heure 16,12,8,7 g sec=1
                    ailleurs:aig 5,19,4,5 n z=Tokyo Standard Time
                    date:num 9,19,7,5 n
                    progres 16,19,8,5 g"),
                M(Show, "Toutes les jauges", "ocean", "Une même mesure de six façons : carte, anneau, compteur, bulle, barres, géante", @"
                    mes:gpuc 0,0,8,8 m
                    mes:gpuc 8,0,8,8 m allure=ann
                    mes:gpuc 16,0,8,8 m allure=cad
                    mes:gpu 0,8,8,8 m allure=liq
                    mes:gpu 8,8,8,8 m allure=led
                    mes:gpu 16,8,8,8 m allure=num
                    anneaux 0,16,8,8 m nb=4
                    courbe:ping 8,16,8,8 m allure=aire
                    volgen:rond 16,16,4,8 m
                    volgen:led 20,16,4,8 m"),
                M(Show, "Tout bouge", "neon", "Sept décors animés en même temps, pour choisir le tien", @"
                    ciel:etoiles 0,0,8,9 - lktit=Étoiles
                    ciel:part 8,0,8,9 - lktit=Constellation
                    ciel:aur 16,0,8,9 - lktit=Aurore
                    ciel:vag 0,9,8,9 - lktit=Vagues
                    ciel:bul 8,9,8,9 - lktit=Bulles
                    ciel:neige 16,9,8,9 - lktit=Neige
                    ciel:pluie 0,18,8,6 - lktit=Pluie
                    onde 8,18,8,6 n s=onde
                    morceau:vin 16,18,8,6 n"),
                M(Show, "Boutons et formes", "rubis", "Le même bouton, douze allures : formes, dégradés, néons et verre", @"
                    fond:part vit=0
                    act:clip 0,0,4,8 v lkforme=cercle
                    act:shot 4,0,4,8 b lkforme=hexagone
                    act:micro 8,0,4,8 e lkforme=biseau
                    act:casque 12,0,4,8 r lkforme=ecusson
                    act:lecture 16,0,4,8 o lkforme=losange
                    act:lag 20,0,4,8 g lkforme=bulle
                    act:clip 0,8,4,8 i
                    act:shot 4,8,4,8 k
                    act:micro 8,8,4,8 j
                    act:casque 12,8,4,8 c
                    act:lecture 16,8,4,8 f
                    act:lag 20,8,4,8 m
                    forme 0,16,4,8 n f=etoile|fond=#E0872E
                    forme 4,16,4,8 n f=coeur|fond=#C8324F
                    forme 8,16,4,8 n f=lune|fond=#8A74D6
                    forme 12,16,4,8 n f=scintille|fond=#22B3C4
                    forme 16,16,4,8 n f=flamme|fond=#D2552B
                    forme 20,16,4,8 n f=couronne|fond=#C79A34"),
                M(Show, "Caméléon", "lavande", "Il change tout seul : la case du milieu suit ce que tu fais (jeu, musique, vocal, soir)", @"
                    fond:aur
                    heure 0,0,8,5 g
                    date 8,0,8,5 g
                    meteo 16,0,8,5 g
                    pile:mois@horsjeu/jeu@jeu/salon@vocal/morceau-fond@musique/lune@soir 6,5,12,14 f piledef=30|lkmarge=12|lkop=65
                    pile:topjeux@horsjeu/records@jeu 0,5,6,14 f lkmarge=12|lkop=65
                    pile:msgs/parole@vocal/ecoutes@musique 18,5,6,14 f lkmarge=12|lkop=65
                    act:clip 0,19,3,5 g mom=jeu
                    act:lag 3,19,3,5 g mom=jeu
                    act:lecture 6,19,3,5 g mom=musique
                    act:suivant 9,19,3,5 g mom=musique
                    act:micro 12,19,3,5 g mom=vocal
                    act:casque 15,19,3,5 g mom=vocal
                    volgen 18,19,6,5 g"),
            };
        }
    }
}
