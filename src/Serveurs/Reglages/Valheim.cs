namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        /// <summary>Valheim : pas de fichier de réglages, tout passe par la ligne de lancement (guide officiel des serveurs dédiés d'Iron Gate).
        /// Les modificateurs viennent après -preset (ajoutés en fin de ligne), donc ils l'emportent sur lui.
        /// Valeur « Normale » = valeur vide : aucun argument n'est passé (Valheim n'a pas de valeur « normal » documentée).</summary>
        static void Game_valheim(SetBuilder b)
        {
            b.DeclareFile("arg", "arg", "");

            b.Cat("Essentiel");
            b.Old("public");
            b.Old("crossplay");
            b.Old("preset");
            b.Old("saveinterval");

            b.Cat("Modificateurs du monde");
            b.In("arg");
            // le monde garde un modificateur une fois appliqué : « Normale » ne le retire pas (la difficulté du monde, dans Essentiel, remet tout à zéro)
            b.Choice("combat", "Difficulté des combats", "", "Dégâts reçus et santé des ennemis. Remplace ce que donne la difficulté du monde.",
                "veryeasy|Très facile", "easy|Facile", "|Normale", "hard|Difficile", "veryhard|Très difficile").Arg("-modifier combat {v}");
            b.Choice("deathpenalty", "Pénalité à la mort", "", "Ce qu'on perd en mourant (objets laissés sur la tombe, compétences).",
                "casual|Détente (on garde tout)", "veryeasy|Très légère", "easy|Légère", "|Normale", "hard|Lourde", "hardcore|Hardcore (on perd tout)").Arg("-modifier deathpenalty {v}");
            b.Choice("resources", "Ressources récoltées", "", null,
                "muchless|Beaucoup moins (×0,5)", "less|Moins (×0,75)", "|Normales (×1)", "more|Plus (×1,5)", "muchmore|Beaucoup plus (×2)", "most|Énormément (×3)").Arg("-modifier resources {v}");
            b.Choice("raids", "Raids sur la base", "", null,
                "none|Aucun", "muchless|Très rares", "less|Rares", "|Normaux", "more|Fréquents", "muchmore|Très fréquents").Arg("-modifier raids {v}");
            b.Choice("portals", "Portails", "", null,
                "casual|Tout passe (minerais compris)", "|Normaux (pas de minerais)", "hard|Pas de portail vers les boss", "veryhard|Aucun portail").Arg("-modifier portals {v}");

            b.Cat("Options du monde");
            b.Bool("nobuildcost", "Construire sans matériaux", false, "Les constructions ne coûtent rien.").Arg("-setkey nobuildcost");
            b.Bool("playerevents", "Raids selon la progression de chaque joueur", false, "Les raids suivent les boss battus par le joueur visé, pas ceux du monde.").Arg("-setkey playerevents");
            b.Bool("passivemobs", "Les ennemis n'attaquent pas les premiers", false).Arg("-setkey passivemobs");
            b.Bool("nomap", "Pas de carte (ni minicarte)", false).Arg("-setkey nomap");

            b.Cat("Sauvegardes automatiques");
            b.Int("backups", "Copies de sauvegarde gardées", 4, 0, 100, "La 1re suit l'écart court, les autres l'écart long.").Arg("-backups {v}");
            b.Int("backupshort", "Écart avant la 1re copie (secondes)", 7200, 60, 604800, "7200 = 2 heures.").Arg("-backupshort {v}");
            b.Int("backuplong", "Écart entre les copies suivantes (secondes)", 43200, 60, 2592000, "43200 = 12 heures.").Arg("-backuplong {v}");

            b.Cat("Réseau");
            b.Text("instanceid", "Identifiant d'instance (crossplay)", "", "Seulement si plusieurs serveurs crossplay tournent sur ce PC : une valeur différente pour chacun (ex. 1, 2…).").Arg("-instanceid {v}");
        }
    }
}
