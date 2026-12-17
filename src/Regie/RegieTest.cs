using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Media;

namespace MyDashboard.RegieApp
{
    /// <summary>--regie-test "rapport" : les règles de la Régie (blocs, préréglages, minuteur, rythme avec Discord) et la
    /// construction du tableau en mode démo. Rien n'est envoyé à Discord, aucun volume n'est changé, rien n'est enregistré.</summary>
    public static class RegieTest
    {
        static List<BlockPlace> bareL2()
        {
            var l = Blocks.Normalize(null);
            foreach (var z in l.Where(x => Blocks.OnGrid(x.Id))) z.Hidden = true;
            return l;
        }

        public static void Run(string report)
        {
            var log = new List<string>();
            int ok = 0, total = 0;
            Action<bool, string> check = (c, what) => { total++; if (c) ok++; log.Add((c ? "OK    " : "ÉCHEC ") + what); };
            try
            {
                // ---------------------------------------------------------------- blocs
                var l = Blocks.Normalize(null);
                check(l.Count == Blocks.All.Length && l.Select(b => b.Id).Distinct().Count() == l.Count, "Disposition d'origine : chaque bloc une fois");
                check(Blocks.Text(l) == "vocal:0,0,6,8 partie:0,8,6,8 serveurs:0,16,6,8 streams:6,0,10,24 actions:16,0,8,6 volume:16,6,8,8 minuteur:16,14,8,6 musique:16,20,8,4", "Grille d'origine : " + Blocks.Text(l));
                check(!Blocks.Broken(l) && Blocks.Shown(l, Blocks.Streams) && Blocks.Shown(l, Blocks.Alertes) && !Blocks.Shown(l, Blocks.Messages), "Grille d'origine : rien ne se chevauche, streams et alertes affichés, messages cachés");

                var old = new List<BlockPlace> { new BlockPlace { Id = "volume", Col = 0 }, new BlockPlace { Id = "inconnu" }, new BlockPlace { Id = "volume", Col = 1 }, null, new BlockPlace { Id = "vocal", Col = 7, Hidden = true } };
                var n = Blocks.Normalize(old);
                check(n.Count == Blocks.All.Length && n.Count(b => b.Id == "volume") == 1 && !n.Any(b => b.Id == "inconnu"), "Réglages abîmés : doublon et bloc inconnu retirés, manquants ajoutés");
                check(Blocks.Find(n, "vocal").Hidden && !Blocks.Broken(n), "Réglages abîmés : un bloc caché le reste, rien ne se chevauche");

                // une disposition en colonnes (version d'avant) devient une grille, dans le même ordre
                var cols = new List<BlockPlace> { new BlockPlace { Id = "volume", Col = 0 }, new BlockPlace { Id = "partie", Col = 0 }, new BlockPlace { Id = "streams" }, new BlockPlace { Id = "vocal", Col = 1 } };
                foreach (var hid in new[] { "serveurs", "actions", "minuteur", "musique", "messages" }) cols.Add(new BlockPlace { Id = hid, Hidden = true });
                check(Blocks.Text(Blocks.Normalize(cols)) == "volume:0,0,6,12 partie:0,12,6,12 streams:6,0,10,24 vocal:16,0,8,24", "Ancienne disposition en colonnes reprise : " + Blocks.Text(Blocks.Normalize(cols)));
                var oneSide = new List<BlockPlace> { new BlockPlace { Id = "streams" } };
                foreach (var id in Blocks.All.Where(x => x != "streams" && x != "alertes")) oneSide.Add(new BlockPlace { Id = id, Col = 0 });
                var os = Blocks.Normalize(oneSide);
                check(!Blocks.Broken(os) && Blocks.Find(os, "streams").W == 18 && Blocks.Placed(os).Count >= 7, "Huit blocs dans une seule colonne d'avant : tous replacés sans chevauchement (" + Blocks.Placed(os).Count + " affichés)");
                check(Blocks.Text(Blocks.Normalize(Blocks.Normalize(cols))) == Blocks.Text(Blocks.Normalize(cols)), "Une disposition déjà en grille n'est plus touchée");

                // déplacer
                l = Blocks.Normalize(null);
                Blocks.Find(l, "serveurs").Hidden = true;
                check(Blocks.MoveTo(l, "partie", 0, 16) && Blocks.Find(l, "partie").Y == 16, "Déplacer un bloc vers une place libre");
                check(!Blocks.MoveTo(l, "partie", 0, 16), "Lâché à sa place : rien ne change");
                check(Blocks.MoveTo(l, "musique", 16, 0) && Blocks.Text(l).Contains("musique:16,0,8,6") && Blocks.Text(l).Contains("actions:16,20,8,4"), "Lâché sur un autre bloc : ils échangent place et taille");
                string before0 = Blocks.Text(l), hitId;
                check(!Blocks.MoveTo(l, "vocal", 12, 10) && Blocks.Text(l) == before0 && Blocks.DropKind(l, "vocal", 12, 10, out hitId) == 0, "Lâché à cheval sur plusieurs blocs : refusé");
                check(Blocks.DropKind(l, "partie", 0, 8, out hitId) == 1 && Blocks.DropKind(l, "partie", 6, 16, out hitId) == 2 && hitId == "streams", "Aperçu : place libre ou échange annoncé");
                var alone = Blocks.Normalize(null);
                foreach (var b in alone) b.Hidden = b.Id != "partie";
                check(Blocks.MoveTo(alone, "partie", 50, 50) && Blocks.Find(alone, "partie").X == 18 && Blocks.Find(alone, "partie").Y == 16 && Blocks.MoveTo(alone, "partie", -5, -5) && Blocks.Find(alone, "partie").X == 0, "Hors de la grille : ramené au bord");
                check(!Blocks.MoveTo(l, "alertes", 0, 0) && !Blocks.Resize(l, "alertes", 4, 4), "La bande des alertes ne se déplace pas");

                // redimensionner
                l = Blocks.Normalize(null);
                check(!Blocks.Resize(l, "vocal", 8, 8) && Blocks.Find(l, "vocal").W == 6, "Agrandir par-dessus un autre bloc : refusé");
                Blocks.Find(l, "streams").Hidden = true;
                check(Blocks.Resize(l, "vocal", 16, 8) && Blocks.Find(l, "vocal").W == 16, "Agrandir dans la place libre");
                check(Blocks.Resize(l, "vocal", 1, 1) && Blocks.Find(l, "vocal").W == 1 && Blocks.Find(l, "vocal").H == 2, "Taille minimale : une case de large, deux de haut");
                check(!Blocks.Resize(l, "vocal", 99, 99) && !Blocks.Broken(l), "Agrandir au-delà de la grille : limité au bord, refusé si un bloc gêne");

                // afficher, cacher
                l = Blocks.Normalize(null);
                check(!Blocks.Show(l, "messages") && Blocks.Find(l, "messages").Hidden, "Afficher un bloc sans place libre : refusé, il reste caché");
                Blocks.Find(l, "serveurs").Hidden = true;
                check(Blocks.Show(l, "messages") && !Blocks.Broken(l) && Blocks.Text(l).Contains("messages:0,16,6,8"), "Afficher un bloc : il prend la place libre, rétréci s'il le faut (" + Blocks.Text(l) + ")");
                check(!Blocks.Show(l, "serveurs"), "Sa place d'avant est prise et il n'y en a pas d'autre : refusé");
                l = Blocks.Normalize(null);
                Blocks.Find(l, "vocal").Hidden = true;
                check(Blocks.Show(l, "vocal") && Blocks.Text(l).Contains("vocal:0,0,6,8"), "Un bloc caché puis réaffiché retrouve sa place");
                var clash = Blocks.Normalize(null);
                Blocks.Find(clash, "partie").Y = 2;
                var fixedL = Blocks.Normalize(clash);
                check(!Blocks.Broken(fixedL), "Deux blocs enregistrés l'un sur l'autre : remis d'aplomb (" + Blocks.Text(fixedL) + ")");
                var cp = Blocks.Copy(l);
                check(Blocks.Text(cp) == Blocks.Text(l) && cp[0] != l[0], "Copie : mêmes places, autre liste");

                // ---------------------------------------------------------------- préréglages de volume
                var p = Presets.Capture(" En jeu ", 0.8, new[] { new KeyValuePair<string, double>("RustClient.exe", 1.0), new KeyValuePair<string, double>("Discord", 0.6), new KeyValuePair<string, double>("spotify", 1.7) }, new[] { "Spotify" });
                check(p.Name == "En jeu" && Math.Abs(p.Master - 0.8) < 0.001 && p.Apps.Count == 3 && Math.Abs(p.Apps["spotify"] - 1) < 0.001, "Préréglage gardé : nom nettoyé, volumes bornés à 100 %");
                var plan = Presets.Plan(p, new[] { "rustclient", "Discord", "chrome" });
                check(plan.Count == 2 && plan.Any(t => t.Key == "rustclient" && Math.Abs(t.Volume - 1) < 0.001) && plan.Any(t => t.Key == "Discord" && Math.Abs(t.Volume - 0.6) < 0.001), "Préréglage appliqué : seules ses applis ouvertes changent");
                check(!plan.Any(t => t.Key == "chrome"), "Une appli absente du préréglage n'est pas touchée");
                check(Presets.Plan(p, new[] { "Spotify.exe" }).Single().Mute == true, "Une appli coupée dans le préréglage est recoupée");
                p.Others = 0.2;
                check(Math.Abs(Presets.Plan(p, new[] { "chrome" }).Single().Volume - 0.2) < 0.001, "Volume « des autres » appliqué aux applis hors préréglage");
                check(Presets.Plan(null, new[] { "a" }).Count == 0 && Presets.Plan(p, null).Count == 0, "Préréglage ou liste vide : rien à faire");
                var cut = Presets.AllButGame(new[] { new KeyValuePair<string, bool>("RustClient", false), new KeyValuePair<string, bool>("Discord", false), new KeyValuePair<string, bool>("chrome", true) }, "rustclient.exe");
                check(cut.Count == 1 && cut[0] == "Discord", "Couper tout sauf le jeu : le jeu reste, ce qui était déjà coupé n'est pas noté");
                check(Presets.AllButGame(new[] { new KeyValuePair<string, bool>("Discord", false) }, "RustClient").Count == 0, "Jeu sans son : rien n'est coupé");
                check(Presets.AllButGame(new[] { new KeyValuePair<string, bool>("Discord", false) }, null).Count == 0, "Pas de jeu : rien n'est coupé");
                check(Presets.FreeName(new[] { new VolPreset { Name = "Préréglage 1" }, new VolPreset { Name = "préréglage 2" } }) == "Préréglage 3", "Nom libre pour un nouveau préréglage");

                // ---------------------------------------------------------------- minuteur
                check(Countdown.Parse("5") == 300 && Countdown.Parse(" 20 min ") == 1200, "Minuteur : « 5 » et « 20 min » en minutes");
                check(Countdown.Parse("2:30") == 150 && Countdown.Parse("1:02:03") == 3723, "Minuteur : « 2:30 » et « 1:02:03 »");
                check(Countdown.Parse("1h") == 3600 && Countdown.Parse("1h15") == 4500 && Countdown.Parse("90s") == 90 && Countdown.Parse("1h5m10s") == 3910, "Minuteur : « 1h », « 1h15 », « 90s », « 1h5m10s »");
                check(Countdown.Parse("") == 0 && Countdown.Parse("abc") == 0 && Countdown.Parse("0") == 0 && Countdown.Parse("2:75") == 0 && Countdown.Parse("-5") == 0, "Minuteur : texte vide ou faux refusé");
                check(Countdown.Parse("999h") == 0 && Countdown.Parse("24h") == 86400, "Minuteur : 24 h au plus");
                check(Countdown.Format(299) == "4:59" && Countdown.Format(3723) == "1:02:03" && Countdown.Format(0) == "0:00" && Countdown.Format(-4) == "0:00", "Temps restant affiché");
                check(Countdown.Span(TimeSpan.FromMinutes(72)) == "1 h 12" && Countdown.Span(TimeSpan.FromMinutes(12)) == "12 min" && Countdown.Span(TimeSpan.FromSeconds(20)) == "moins d'une minute", "Durée de partie affichée");

                // ---------------------------------------------------------------- dispositions « au repos » et « en jeu »
                var d0 = Blocks.Normalize(null);
                check(Blocks.Find(d0, "messages").Hidden && !Blocks.Find(d0, "musique").Hidden, "Nouveaux blocs : musique affichée, messages gardés cachés d'origine");
                var withOld = Blocks.Normalize(new List<BlockPlace> { new BlockPlace { Id = "volume", Col = 0 }, new BlockPlace { Id = "vocal", Col = 0 } });
                check(Blocks.Find(withOld, "messages").Hidden && Blocks.Find(withOld, "volume").Y < Blocks.Find(withOld, "vocal").Y && Blocks.Find(withOld, "musique").X == 16 && !Blocks.Broken(withOld), "Disposition d'une version d'avant : son ordre est gardé, les nouveaux blocs ajoutés");
                var gd = Blocks.GameDefault();
                check(Blocks.Text(gd) == "vocal:0,0,6,12 partie:0,12,6,12 streams:6,0,10,24 actions:16,0,8,6 volume:16,6,8,12 musique:16,18,8,6", "Grille « en jeu » d'origine : " + Blocks.Text(gd));
                check(Blocks.Shown(gd, "partie") && Blocks.Shown(gd, "vocal") && !Blocks.Shown(gd, "serveurs") && !Blocks.Shown(gd, "minuteur"), "Disposition « en jeu » d'origine : partie et vocal, sans serveurs ni minuteur");
                var restL = new List<BlockPlace> { new BlockPlace { Id = "partie", Hidden = true } };
                var gameL = new List<BlockPlace> { new BlockPlace { Id = "volume", Hidden = true } };
                check(!Blocks.Shown(Blocks.Pick(restL, gameL, true, false), "partie") && Blocks.Shown(Blocks.Pick(restL, gameL, true, false), "volume"), "Hors partie : disposition « au repos »");
                check(Blocks.Shown(Blocks.Pick(restL, gameL, true, true), "partie") && !Blocks.Shown(Blocks.Pick(restL, gameL, true, true), "volume"), "En partie : disposition « en jeu »");
                check(!Blocks.Shown(Blocks.Pick(restL, gameL, false, true), "partie"), "Changement automatique éteint : toujours « au repos »");
                check(!Blocks.Shown(Blocks.Pick(restL, null, true, true), "serveurs") && !Blocks.Shown(Blocks.Pick(restL, new List<BlockPlace>(), true, true), "minuteur"), "En partie sans disposition choisie : celle d'origine");

                // ---------------------------------------------------------------- minuteurs nommés et répétés
                var t0 = new DateTime(2026, 12, 13, 20, 0, 0);
                var tl = new List<RTimer>();
                var four = Timers.Start(tl, "  Four  ", 600, false, t0);
                var wipe = Timers.Start(tl, "Wipe", 300, true, t0);
                check(four != null && four.Name == "Four" && tl.Count == 2 && Timers.Left(four, t0) == 600 && Timers.Left(four, t0.AddSeconds(599.5)) == 1, "Minuteur lancé : nom nettoyé, temps restant");
                check(Timers.Start(tl, "x", 0, false, t0) == null && Timers.Start(tl, "x", 999999, false, t0) == null && tl.Count == 2, "Minuteur : durée nulle ou de plus de 24 h refusée");
                check(Timers.Tick(tl, t0.AddSeconds(299)).Count == 0, "Avant la fin : rien ne sonne");
                var rang = Timers.Tick(tl, t0.AddSeconds(301));
                check(rang.Count == 1 && rang[0] == wipe && wipe.Ringing && Timers.Left(wipe, t0.AddSeconds(301)) == 299, "Minuteur répété : il sonne et repart pour un tour");
                Timers.Seen(tl, wipe);
                check(!wipe.Ringing && tl.Contains(wipe), "« Vu » sur un minuteur répété : il continue");
                rang = Timers.Tick(tl, t0.AddSeconds(601));
                check(rang.Count == 2 && four.Ringing && four.EndTime == null && Timers.Left(four, t0.AddSeconds(601)) == 0, "Minuteur simple : il sonne et s'arrête");
                Timers.Seen(tl, four);
                check(!tl.Contains(four) && tl.Count == 1, "« Vu » sur un minuteur simple : il disparaît");
                rang = Timers.Tick(tl, t0.AddSeconds(900 + 3 * 300 + 10));
                check(rang.Count == 1 && Timers.Left(wipe, t0.AddSeconds(900 + 3 * 300 + 10)) == 290, "PC éteint pendant plusieurs tours : une seule sonnerie, et le rythme est gardé");
                var many = new List<RTimer>();
                for (int i = 0; i < 9; i++) Timers.Start(many, "t" + i, 60, false, t0);
                check(many.Count == Timers.MaxCount, "Six minuteurs au plus");
                check(Timers.Label(new RTimer()) == "Minuteur" && Timers.Label(four) == "Four", "Minuteur sans nom : « Minuteur »");
                var json0 = new System.Web.Script.Serialization.JavaScriptSerializer();
                var tb = json0.Deserialize<List<RTimer>>(json0.Serialize(new List<RTimer> { wipe }));
                check(tb.Count == 1 && tb[0].Name == "Wipe" && tb[0].Repeat && tb[0].EndTime == wipe.EndTime, "Minuteur relu après un redémarrage : même heure de fin");
                check(Timers.Clean(new List<RTimer> { null, new RTimer { Seconds = 0, End = "x" }, new RTimer { Seconds = 60, End = "abîmé" }, wipe }).Count == 1 && Timers.Clean(null).Count == 0, "Minuteurs abîmés retirés à la relecture");

                // ---------------------------------------------------------------- largeur des colonnes, musique, messages, courbe
                check(Sizes.Width(0, 280) == 280 && Sizes.Width(double.NaN, 280) == 280 && Sizes.Width(50, 280) == Sizes.Min && Sizes.Width(5000, 280) == Sizes.Max && Sizes.Width(312.4, 280) == 312, "Largeur de colonne : d'origine si absente, bornée sinon");
                check(Music.Title("Daft Punk - Around the World") == "Daft Punk - Around the World" && Music.Title("Spotify Premium") == null && Music.Title("Spotify") == null && Music.Title("") == null && Music.Title(null) == null, "Musique : titre lu quand Spotify joue, rien en pause");
                var kept = new List<KeptMessage>();
                for (int i = 0; i < 14; i++) Recent.Add(kept, new KeptMessage { Title = "A", Body = "m" + i, When = t0.AddMinutes(i) });
                check(kept.Count == Recent.Max && kept[0].Body == "m13" && kept[kept.Count - 1].Body == "m4", "Messages gardés : les dix derniers, le plus récent en tête");
                check(!Recent.Add(kept, new KeptMessage { Title = "A", Body = "m13", When = t0.AddMinutes(13).AddSeconds(2) }) && !Recent.Add(kept, new KeptMessage()) && !Recent.Add(kept, null), "Messages : doublon immédiat et message vide ignorés");
                check(Recent.Ago(t0, t0.AddSeconds(20)) == "à l'instant" && Recent.Ago(t0, t0.AddMinutes(7)) == "il y a 7 min" && Recent.Ago(t0, t0.AddHours(3)) == "20:00", "Messages : ancienneté affichée");
                var sp = Spark.Points(new List<double> { 30, 60, -1, 200 }, 300, 36);
                check(sp.Count == 4 && sp[0].Key == 0 && sp[3].Key == 300 && Math.Abs(sp[3].Value) < 0.01 && Math.Abs(sp[2].Value) < 0.01 && sp[0].Value > sp[1].Value, "Courbe du ping : de gauche à droite, un ping haut ou perdu monte");
                check(Math.Abs(Spark.Points(new List<double> { 20, 20 }, 300, 36)[0].Value - 28.8) < 0.01, "Courbe : échelle d'au moins 100 ms (un ping stable reste plat et bas)");
                check(Spark.Points(new List<double> { 20 }, 300, 36).Count == 0 && Spark.Points(null, 300, 36).Count == 0, "Courbe : pas tracée avec moins de deux mesures");
                check(Spark.Worst(new List<double> { 30, -1, 87 }) == 87 && Spark.Lost(new List<double> { 30, -1, 87 }) == 1 && Spark.Worst(new List<double> { -1 }) == 0, "Courbe : pire ping et mesures perdues");
                check(RegieKeys.Ids.Length == RegieKeys.Labels.Length && RegieKeys.Ids.Distinct().Count() == RegieKeys.Ids.Length, "Raccourcis de la Régie : un numéro par action");

                // ---------------------------------------------------------------- rappel des minuteurs, musique du navigateur, volumes retenus
                var il = new List<RTimer>();
                var it = Timers.Start(il, "Pâtes", 60, false, t0);
                Timers.Tick(il, t0.AddSeconds(61));
                check(it.Rings == 1 && Timers.Insist(il, t0.AddSeconds(80), true).Count == 0, "Rappel : pas avant 30 s");
                check(Timers.Insist(il, t0.AddSeconds(92), true).Count == 1 && it.Rings == 2 && Timers.Insist(il, t0.AddSeconds(93), true).Count == 0, "Rappel : le minuteur resonne après 30 s, une fois");
                check(Timers.Insist(il, t0.AddSeconds(500), false).Count == 0, "Rappel éteint : rien ne resonne");
                int rings = 0; for (int i = 0; i < 40; i++) rings += Timers.Insist(il, t0.AddSeconds(200 + i * 31), true).Count;
                check(it.Rings == Timers.InsistMax && rings == Timers.InsistMax - 2, "Rappel : dix sonneries au plus");
                var seenT = Timers.Start(il, "x", 10, true, t0); Timers.Tick(il, t0.AddSeconds(11)); Timers.Seen(il, seenT);
                check(Timers.Insist(il, t0.AddSeconds(100), true).All(x => x != seenT), "Rappel : un minuteur « vu » ne resonne plus");
                check(Music.FromWindow("chrome", "(3) Daft Punk - Around the World - YouTube - Google Chrome") == "Daft Punk - Around the World  ·  YouTube", "Musique : titre d'un onglet YouTube, sans le compteur de notifications");
                check(Music.FromWindow("firefox", "Veridis Quo - YouTube Music — Mozilla Firefox") == "Veridis Quo  ·  YouTube Music", "Musique : YouTube Music reconnu avant YouTube");
                check(Music.FromWindow("chrome", "Boîte de réception - Gmail - Google Chrome") == null && Music.FromWindow("notepad", "x - YouTube") == null && Music.FromWindow("chrome", "") == null, "Musique : un autre onglet ou un autre programme ne donne rien");
                check(Music.FromWindow("vlc", "Concert.mkv - Lecteur multimédia VLC") == "Concert.mkv" && Music.FromWindow("vlc", "Lecteur multimédia VLC") == null, "Musique : titre lu dans VLC");
                check(Music.FromWindow("Spotify", "Daft Punk - One More Time") == "Daft Punk - One More Time" && Music.FromWindow("Spotify", "Spotify Free") == null, "Musique : Spotify comme avant");
                var vols = new Dictionary<string, int>();
                Voices.Remember(vols, "42", 140); Voices.Remember(vols, "7", 100); Voices.Remember(vols, "9", 500);
                check(vols.Count == 2 && vols["42"] == 140 && vols["9"] == 200, "Volume d'une personne retenu (100 % n'a pas besoin de l'être, 200 % au plus)");
                check(Voices.ToApply(vols, "42", 100) == 140 && Voices.ToApply(vols, "42", 140) == null && Voices.ToApply(vols, "inconnu", 100) == null && Voices.ToApply(null, "42", 100) == null, "Volume remis à l'arrivée de la personne, seulement s'il diffère");
                Voices.Remember(vols, "42", 100);
                check(!vols.ContainsKey("42"), "Remise à 100 % : le volume retenu est oublié");
                var jv = new System.Web.Script.Serialization.JavaScriptSerializer();
                var cv = jv.Deserialize<Config>(jv.Serialize(new Config { UserVolumes = new Dictionary<string, int> { { "42", 140 } }, TimerSound = 1, TimerInsist = false }));
                check(cv.UserVolumes["42"] == 140 && cv.TimerSound == 1 && !cv.TimerInsist, "Réglages : volumes retenus et sonnerie relus après enregistrement");
                var jt = jv.Deserialize<List<RTimer>>(jv.Serialize(new List<RTimer> { it }));
                check(jt[0].Rings == 0, "Minuteur relu : le compteur de rappels n'est pas enregistré");
                check(RegieBoard.SoundNames.Length == 3, "Trois sonneries au choix");

                // ---------------------------------------------------------------- rythme avec Discord
                check(!Pace.ShouldScan(true, true, false), "Hors salon vocal : l'interface de Discord n'est pas fouillée");
                check(!Pace.ShouldScan(false, true, true) && !Pace.ShouldScan(true, false, true), "Discord fermé ou pas encore connecté : pas de fouille");
                check(Pace.ShouldScan(true, true, true), "En vocal : les lives sont cherchés");
                check(Pace.WatchDelay(true, true, true, true) == 2000 && Pace.WatchDelay(true, true, true, false) == 6000, "En vocal : 2 s avec le rangement des lives, 6 s sans");
                check(Pace.WatchDelay(true, true, false, true) >= 8000 && Pace.WatchDelay(false, true, true, true) >= 15000, "Hors vocal ou Discord fermé : on attend plus longtemps");
                check(Pace.RetryDelay(1, true) == 5000 && Pace.RetryDelay(9, true) == 5000, "Discord ouvert : nouvelle tentative toutes les 5 s");
                check(Pace.RetryDelay(1, false) == 5000 && Pace.RetryDelay(3, false) == 15000 && Pace.RetryDelay(50, false) == 30000, "Discord fermé : tentatives de plus en plus espacées, 30 s au plus");

                // ---------------------------------------------------------------- droits et commandes Discord
                check(Scopes.CanWrite("identify rpc rpc.voice.read rpc.voice.write") && !Scopes.CanWrite("identify rpc rpc.voice.read") && !Scopes.CanWrite(null) && !Scopes.CanWrite(""), "Droit de contrôle du vocal reconnu");
                check(Scopes.Attempts[0].Contains(Scopes.Write) && !Scopes.Attempts.Last().Contains(Scopes.Write) && Scopes.Attempts.All(a => a.Contains("rpc.voice.read")), "Autorisation : le contrôle est demandé d'abord, puis on se replie sans lui");
                var sa = DiscordRpc.SelfArgs(true, null);
                check(sa.Count == 1 && (bool)sa["mute"], "Couper le micro : seul le micro est envoyé");
                var ua = DiscordRpc.UserArgs("42", 350, null);
                check((string)ua["user_id"] == "42" && (int)ua["volume"] == 200 && !ua.ContainsKey("mute"), "Volume de quelqu'un : borné à 200 %");
                check((int)DiscordRpc.UserArgs("42", -5, true)["volume"] == 0 && (bool)DiscordRpc.UserArgs("42", null, true)["mute"], "Volume négatif ramené à 0, sourdine envoyée");
                var vm = DiscordRpc.ParseMember(new Dictionary<string, object>
                {
                    { "nick", "Kévin" }, { "volume", 140.4 }, { "mute", false },
                    { "user", new Dictionary<string, object> { { "id", "42" }, { "username", "kev" } } },
                    { "voice_state", new Dictionary<string, object> { { "self_mute", true } } },
                });
                check(vm.Name == "Kévin" && vm.Username == "kev" && vm.Volume == 140 && vm.Muted && !vm.Deaf, "Personne en vocal lue : nom, volume chez moi, micro coupé");
                check(DiscordRpc.ParseMember(new Dictionary<string, object> { { "user", new Dictionary<string, object> { { "id", "7" }, { "username", "x" } } } }).Volume == 100, "Volume absent : 100 %");

                // ---------------------------------------------------------------- textes du bloc « Partie en cours »
                check(GameText.Ms(34.4, 0) == "34 ms" && GameText.Ms(34, 2) == "Coupé", "Ping affiché, ou « Coupé » en cas de perte");
                check(GameText.PingLevel(30, 0) == 0 && GameText.PingLevel(90, 0) == 1 && GameText.PingLevel(200, 0) == 2 && GameText.PingLevel(10, 1) == 2, "Ping : normal, à surveiller, mauvais");
                check(GameText.Deg(71.6) == "72 °C" && GameText.Deg(-1) == "—" && GameText.TempLevel(96, true) == 2 && GameText.TempLevel(82, false) == 1 && GameText.TempLevel(60, true) == 0, "Températures affichées et colorées");
                check(GameText.Go(6300) == "6,2 Go" && GameText.Pct(140) == "100 %", "Mémoire et charge affichées");
                check(RegieBoard.ServerPlayers(1, 10) == "1/10 joueur" && RegieBoard.ServerPlayers(3, 0) == "3 joueurs", "Joueurs d'un serveur affichés");

                // ---------------------------------------------------------------- le tableau se construit (mode démo, rien de réel)
                var jr0 = new System.Web.Script.Serialization.JavaScriptSerializer();
                var cfg = new Config();
                var custom = Blocks.Normalize(null);
                Blocks.Find(custom, "partie").Hidden = true;
                Blocks.MoveTo(custom, "vocal", 0, 4);
                cfg.Layout = custom;
                var board = new RegieBoard(cfg, true);
                check(board.BlockCount == 10, "Tableau construit avec ses 10 blocs de grille");
                // le geste de la souris, sans souris : appuyer, glisser, lâcher
                var free = Blocks.Normalize(null);
                Blocks.Find(free, "serveurs").Hidden = true;
                var dragBoard = new RegieBoard(new Config { Layout = free }, true);
                dragBoard.ToggleEdit();
                check(dragBoard.TestDrag("partie", false, 0, 8) && dragBoard.LayoutText.Contains("partie:0,16,6,8"), "Organiser : glisser un bloc de 8 cases vers le bas le déplace (" + dragBoard.LayoutText + ")");
                check(dragBoard.TestDrag("partie", true, 0, -2) && dragBoard.LayoutText.Contains("partie:0,16,6,6"), "Organiser : tirer le coin change la taille");
                check(dragBoard.TestDrag("musique", false, 0, -20) && dragBoard.LayoutText.Contains("musique:16,0,8,6"), "Organiser : lâché sur un autre bloc, ils échangent");
                check(!dragBoard.TestDrag("vocal", true, 3, 0), "Organiser : agrandir par-dessus un voisin est refusé");
                // palette, dispositions, morceaux de blocs
                var pl = Blocks.Normalize(null);
                check(Blocks.FitAt(pl, "messages", 10, 10) == null, "Palette : pas de place sur un tableau plein");
                Blocks.Find(pl, "streams").Hidden = true;
                var spot = Blocks.FitAt(pl, "messages", 10, 10);
                check(spot != null && Blocks.PlaceAt(pl, "messages", spot[0], spot[1], spot[2], spot[3]) && Blocks.Shown(pl, "messages") && !Blocks.Broken(pl), "Palette : un widget glissé sur une place libre s'y pose (" + Blocks.Text(pl) + ")");
                check(!Blocks.PlaceAt(pl, "dispos", 0, 0, 3, 2) && !Blocks.Shown(pl, "dispos"), "Palette : lâché sur un bloc, refusé");
                var bare = Blocks.Normalize(null); foreach (var z in bare) z.Hidden = true;
                var corner = Blocks.FitAt(bare, "streams", 23, 23);
                check(corner != null && corner[0] + corner[2] <= Blocks.Cols && corner[1] + corner[3] <= Blocks.Rows, "Palette : dans un coin, le widget reste dans la grille");
                check(Blocks.All.Where(Blocks.OnGrid).Count(x => Parts.For(x).Count > 0) == 8 && Parts.For("partie").Count == 9 && Parts.For("inconnu").Count == 0, "Chaque bloc a sa liste d'éléments à afficher ou cacher");
                check(Blocks.All.SelectMany(x => Parts.For(x)).Select(d => d.Key).Distinct().Count() == Blocks.All.SelectMany(x => Parts.For(x)).Count(), "Éléments de blocs : aucune clé en double");
                var partBoard = new RegieBoard(new Config { PartsOff = Blocks.All.SelectMany(x => Parts.For(x)).Select(d => d.Key).ToList(), ToastPlace = 3, ToastFrom = 2 }, true);
                check(partBoard.BlockCount == 10, "Tableau construit avec tous les éléments cachés et les notifications en haut à gauche");
                check(RegieBoard.ToastPlaces.Length == 6 && RegieBoard.ToastSides.Length == 5 && new Config().ToastPlace == 4, "Notifications : six places, cinq arrivées");
                check(board.LayoutText == Blocks.Text(custom) && board.LayoutText.Contains("vocal:0,4,6,8") && !board.LayoutText.Contains("partie"), "Tableau : la disposition enregistrée est respectée (" + board.LayoutText + ")");
                check(new RegieBoard(new Config(), true).LayoutText == Blocks.Text(Blocks.Normalize(null)), "Tableau : disposition d'origine sans réglages");
                // ---------------------------------------------------------------- petits widgets : un widget, une chose, en plusieurs exemplaires
                check(Blocks.KindOf("act#3") == "act" && Blocks.KindOf("vocal") == "vocal" && Blocks.IsWidget("act#3") && !Blocks.IsWidget("vocal") && !Blocks.IsWidget("truc#1"), "Widgets : « act#3 » est un exemplaire du genre « act »");
                var wl = Blocks.Normalize(null);
                Blocks.Find(wl, "streams").Hidden = true;
                var w1 = Blocks.Add(wl, Widgets.Heure, null);
                var w2 = Blocks.Add(wl, Widgets.Heure, new Dictionary<string, string> { { "sec", "1" } });
                check(w1 != null && w2 != null && w1.Id == "heure#1" && w2.Id == "heure#2" && w1.Hidden && w2.Opt["sec"] == "1", "Widgets : deux exemplaires du même genre, chacun ses réglages");
                check(Blocks.Show(wl, w1.Id) && Blocks.Show(wl, w2.Id) && !Blocks.Broken(wl) && w1.W == Widgets.Def(Widgets.Heure).W, "Widgets : posés à une place libre, à leur taille d'origine");
                var w3 = Blocks.Add(wl, Widgets.Date, null);
                var wn = Blocks.Normalize(Blocks.Copy(wl));
                check(Blocks.Find(wn, "heure#2") != null && Blocks.Find(wn, "heure#2").Opt["sec"] == "1" && Blocks.Find(wn, w3.Id) == null && !Blocks.Broken(wn), "Widgets : gardés avec leurs réglages à la relecture ; un widget jamais posé est oublié");
                Blocks.Remove(wl, w1.Id);
                check(Blocks.Find(wl, "heure#1") == null && Blocks.Add(wl, Widgets.Heure, null).Id == "heure#1" && Blocks.Add(wl, "inconnu", null) == null, "Widgets : enlevé, son numéro redevient libre ; genre inconnu refusé");
                var manyW = new List<BlockPlace>();
                for (int i = 0; i < 70; i++) Blocks.Add(manyW, Widgets.Act, null);
                check(manyW.Count == 60, "Widgets : soixante au plus");
                var up = new List<BlockPlace> { new BlockPlace { Id = "vocal", X = 1, Y = 2, W = 3, H = 4 } };
                Blocks.Upscale(up);
                check(Blocks.Text(up) == "vocal:2,4,6,8" && new Config().Grid == 2, "Ancienne grille de 12 : chaque case en devient quatre");
                var oldCfg = new Config { Grid = 1, Layout = new List<BlockPlace> { new BlockPlace { Id = "vocal", X = 0, Y = 2, W = 3, H = 4 }, new BlockPlace { Id = "streams", X = 3, Y = 0, W = 5, H = 12 } } };
                foreach (var hid in new[] { "partie", "serveurs", "actions", "volume", "minuteur", "musique", "messages", "dispos" }) oldCfg.Layout.Add(new BlockPlace { Id = hid, Hidden = true });
                var oldBoard = new RegieBoard(oldCfg, true);
                check(oldBoard.LayoutText == "vocal:0,4,6,8 streams:6,0,10,24" && oldCfg.Grid == 2, "Réglages d'avant la grille fine : repris à la même place (" + oldBoard.LayoutText + ")");

                // le catalogue
                check(Widgets.Palette().All(x => Widgets.Def(x.Kind) != null && Widgets.Families.Contains(x.Family)) && Widgets.All.Select(x => x.Kind).Distinct().Count() == Widgets.All.Count, "Catalogue : chaque widget de la palette a son genre et sa famille");
                check(Acts.All.Select(x => x.Id).Distinct().Count() == Acts.All.Count && Acts.All.All(x => Acts.Families.Contains(x.Family)) && Acts.Palette().Count == Acts.All.Count + 1 && Acts.All.Count >= 50, "Catalogue : " + Acts.All.Count + " actions, sans doublon, chacune dans une famille");
                check(Acts.All.Where(x => x.Pick != null).All(x => x.PickLabel != null) && Acts.Def("taper").Warn && Acts.Def("touche").Warn && Acts.Def("eteindre").Danger && Acts.Def("srvstop").Danger && !Acts.Def("clip").Danger, "Catalogue : actions risquées en deux clics, avertissement sur les touches simulées");
                var ab = new BlockPlace { Id = "act#1", Opt = new Dictionary<string, string> { { "a", "clip" } } };
                bool lbl1 = Acts.Label(ab) == "Clip" && Blocks.TitleOf(ab) == "Clip";
                ab.Opt["nom"] = "Mon clip";
                var ab2 = new BlockPlace { Id = "act#2", Opt = new Dictionary<string, string> { { "a", "preset" }, { "p", "En jeu" } } };
                check(lbl1 && Acts.Label(ab) == "Mon clip" && Acts.Label(ab2) == "En jeu" && Acts.Label(new BlockPlace { Id = "act#9" }) == "Action", "Bouton : son texte est celui de l'action, de ce qu'elle vise, ou celui qu'on a tapé");
                check(Widgets.Title(new BlockPlace { Id = "mesure#1", Opt = new Dictionary<string, string> { { "m", "gpuc" } } }) == "Température carte graphique" && Widgets.Options(ab).Any(o => o.Key == "key") && Widgets.Options(new BlockPlace { Id = "jeu#1" }).All(o => o.Key == "allure" || Look.IsLookKey(o.Key) || o.Key == Moments.Key), "Widgets : nom et réglages selon le genre");

                // enchaînements
                var steps = new List<Acts.Step> { new Acts.Step { A = "jeu", P = "steam://rungameid/252490" }, new Acts.Step { A = Acts.Wait, P = "5" }, new Acts.Step { A = "preset", P = "En jeu", Pn = "En jeu" }, new Acts.Step { A = "tampon" } };
                var again = Acts.ParseSteps(Acts.FormatSteps(steps));
                check(again.Count == 4 && again[0].P == "steam://rungameid/252490" && again[1].A == Acts.Wait && Acts.WaitSeconds(again[1]) == 5 && again[2].Pn == "En jeu", "Enchaînement : relu tel qu'il a été enregistré");
                check(Acts.ParseSteps("inconnue\t\t\t\nchaine\t\t\t\ntampon\t\t\t").Count == 1 && Acts.ParseSteps(null).Count == 0, "Enchaînement : action inconnue ou enchaînement imbriqué écartés");
                check(Acts.ParseSteps(string.Join("\n", Enumerable.Range(0, 30).Select(i => "tampon\t\t\t"))).Count == 12, "Enchaînement : douze étapes au plus");
                check(Acts.Risky(Acts.Chain, "tampon\t\t\t\neteindre\t\t\t") && !Acts.Risky(Acts.Chain, "tampon\t\t\t") && Acts.Risky("eteindre", null) && !Acts.Risky("clip", null), "Enchaînement : en deux clics dès qu'une étape est risquée");
                check(Acts.StepText(again[1]) == "Attendre 5 s" && Acts.StepText(again[2]) == "Appliquer un préréglage de volume : En jeu" && Acts.WaitSeconds(new Acts.Step { A = Acts.Wait, P = "9999" }) == 600, "Enchaînement : chaque étape a son texte, l'attente est bornée");
                check(Acts.FormatSteps(new List<Acts.Step> { new Acts.Step { A = "taper", P = "a\tb\nc" } }).Split('\n').Length == 1, "Enchaînement : un texte avec tabulation ou retour à la ligne ne casse pas l'enregistrement");

                // adresses et textes
                check(Acts.SiteUrl("exemple.fr") == "https://exemple.fr/" && Acts.SiteUrl("http://a.fr/x?y=1") == "http://a.fr/x?y=1", "Site : adresse complétée en https");
                check(Acts.SiteUrl("javascript:alert(1)") == null && Acts.SiteUrl("file:///C:/x.exe") == null && Acts.SiteUrl("C:\\x.exe") == null && Acts.SiteUrl("\\\\pc\\x") == null && Acts.SiteUrl("a b.fr") == null && Acts.SiteUrl("") == null, "Site : tout ce qui n'est pas une adresse web est refusé");
                check(Acts.SendKeysText("a+b{c}~") == "a{+}b{{}c{}}{~}" && Acts.SendKeysText("gg\nwp") == "gg{ENTER}wp", "Texte à taper : les caractères spéciaux sont tapés tels quels");

                // chrono
                var cb = new BlockPlace { Id = "chrono#1" };
                var ct0 = new DateTime(2026, 12, 13, 20, 0, 0);
                Stopwatches.Toggle(cb, ct0);
                bool run1 = Stopwatches.Running(cb) && Math.Abs(Stopwatches.Elapsed(cb, ct0.AddSeconds(5)) - 5) < 0.01;
                Stopwatches.Lap(cb, ct0.AddSeconds(5));
                Stopwatches.Toggle(cb, ct0.AddSeconds(8));
                bool paused = !Stopwatches.Running(cb) && Math.Abs(Stopwatches.Elapsed(cb, ct0.AddHours(1)) - 8) < 0.01;
                Stopwatches.Toggle(cb, ct0.AddHours(2));
                check(run1 && paused && Math.Abs(Stopwatches.Elapsed(cb, ct0.AddHours(2).AddSeconds(2)) - 10) < 0.01 && Stopwatches.Laps(cb).Count == 1 && Math.Abs(Stopwatches.Laps(cb)[0] - 5) < 0.01, "Chrono : départ, tour, pause, reprise");
                Stopwatches.Reset(cb);
                check(!Stopwatches.Running(cb) && Stopwatches.Elapsed(cb, ct0) == 0 && Stopwatches.Laps(cb).Count == 0 && Stopwatches.Format(75.34) == "1:15,3" && Stopwatches.Format(3725) == "1:02:05,0", "Chrono : remise à zéro et affichage");

                // dates, alarme, poste
                var now0 = new DateTime(2026, 12, 13, 12, 0, 0);
                check(WidgetTime.ParseDate("25/12/2026 18:00", now0) == new DateTime(2026, 12, 25, 18, 0, 0) && WidgetTime.ParseDate("25/12", now0) == new DateTime(2026, 12, 25) && WidgetTime.ParseDate("1/1 8h30", now0) == new DateTime(2027, 1, 1, 8, 30, 0) && WidgetTime.ParseDate("demain", now0) == null, "Compte à rebours : dates comprises, une date sans année est la prochaine");
                check(WidgetTime.Until(new TimeSpan(2, 4, 10, 0)) == "2 j 4 h" && WidgetTime.Until(new TimeSpan(3, 5, 0)) == "3 h 05" && WidgetTime.Until(TimeSpan.FromSeconds(45)) == "45 s" && WidgetTime.Until(TimeSpan.FromSeconds(-1)) == "C'est l'heure", "Compte à rebours : temps restant affiché");
                check(WidgetTime.ParseClock("21h20") == 1280 && WidgetTime.ParseClock("7:05") == 425 && WidgetTime.ParseClock("9") == 540 && WidgetTime.ParseClock("25:00") == -1 && WidgetTime.ParseClock("abc") == -1, "Alarme : heure comprise");
                check(WidgetTime.AlarmDue(1280, new DateTime(2026, 12, 13, 21, 20, 30), "") && !WidgetTime.AlarmDue(1280, new DateTime(2026, 12, 13, 21, 20, 30), "2026-12-13") && !WidgetTime.AlarmDue(1280, new DateTime(2026, 12, 13, 21, 19, 59), "") && !WidgetTime.AlarmDue(1280, new DateTime(2026, 12, 13, 22, 0, 0), "") && !WidgetTime.AlarmDue(-1, now0, ""), "Alarme : sonne une fois par jour, à son heure");
                var mon = new DateTime(2026, 12, 7);
                check(WidgetTime.Monday(new DateTime(2026, 12, 13)) == mon && WidgetTime.Shift(0, mon, false, mon.AddDays(3)) == "Matin" && WidgetTime.Shift(0, mon, false, mon.AddDays(7)) == "Après-midi" && WidgetTime.Shift(0, mon, false, mon.AddDays(14)) == "Nuit" && WidgetTime.Shift(0, mon, false, mon.AddDays(21)) == "Matin", "Poste : la rotation avance d'un cran par semaine");
                check(WidgetTime.Shift(0, mon, true, mon.AddDays(7)) == "Nuit" && WidgetTime.Shift(1, mon, false, mon.AddDays(-7)) == "Matin", "Poste : rotation inversée, et semaines passées");

                // le tableau avec des widgets (mode démo : rien de réel n'est exécuté)
                var bareL = Blocks.Normalize(null); foreach (var z2 in bareL.Where(x => Blocks.OnGrid(x.Id))) z2.Hidden = true;
                var wb = new RegieBoard(new Config { Layout = bareL }, true);
                string hid1 = wb.TestAddWidget(Widgets.Heure, null), hid2 = wb.TestAddWidget(Widgets.Heure, null);
                string aid = wb.TestAddWidget(Widgets.Act, new Dictionary<string, string> { { "a", "clip" } });
                check(hid1 != null && hid2 != null && hid1 != hid2 && aid != null && wb.WidgetCount == 3 && wb.BlockCount == 13 && wb.LayoutText.Contains("heure#1:0,0,4,3"), "Tableau : trois widgets posés, dont deux fois le même (" + wb.LayoutText + ")");
                check(wb.TestDrag(hid1, false, 10, 10) && wb.LayoutText.Contains("heure#1:10,10,4,3") && wb.TestDrag(hid1, true, -3, 0) && wb.LayoutText.Contains("heure#1:10,10,1,3"), "Tableau : un widget se déplace et se rétrécit jusqu'à une case de large");
                wb.TestRemove(hid2);
                check(wb.WidgetCount == 2 && !wb.LayoutText.Contains("heure#2") && wb.BlockCount == 12, "Tableau : un widget enlevé disparaît pour de bon");
                wb.ToggleEdit(); wb.ToggleEdit();
                check(wb.WidgetCount == 2 && wb.LayoutText.Contains("heure#1:10,10,1,3"), "Tableau : les widgets restent en place après « Organiser »");
                int built = 0;
                foreach (var pal in Widgets.Palette().Concat(Acts.Palette()))
                {
                    string made = wb.TestAddWidget(pal.Kind, pal.Opt);
                    if (made == null) continue;
                    built++;
                    wb.TestRemove(made);
                }
                check(built == Widgets.Palette().Count + Acts.Palette().Count && wb.WidgetFailures == 0 && wb.WidgetCount == 2, "Tableau : chaque widget et chaque bouton de la palette se construit (" + built + ", " + wb.WidgetFailures + " en panne)");
                var relu2 = jr0.Deserialize<Config>(jr0.Serialize(new Config { Layout = new List<BlockPlace> { new BlockPlace { Id = "act#1", X = 2, Y = 2, W = 2, H = 3, Opt = new Dictionary<string, string> { { "a", "chaine" }, { "steps", Acts.FormatSteps(steps) } } } } }));
                var rb = Blocks.Find(Blocks.Normalize(relu2.Layout), "act#1");
                check(rb != null && rb.X == 2 && rb.W == 2 && Acts.ParseSteps(rb.Opt["steps"]).Count == 4, "Réglages : un bouton et son enchaînement sont relus après enregistrement");

                // ---------------------------------------------------------------- groupes : une grille dans un widget
                var gi = Groups.Preset("Partie en cours");
                var giBack = Groups.Parse(Groups.Format(gi));
                check(gi.Count == 9 && giBack.Count == 9 && Blocks.Text(giBack) == Blocks.Text(gi) && giBack[1].Opt["m"] == "ping" && !Blocks.Broken(giBack), "Groupe : son contenu est relu tel qu'il a été enregistré");
                check(Groups.Presets.All(n2 => Groups.Preset(n2).Count > 0 && Groups.Parse(Groups.Format(Groups.Preset(n2))).Count == Groups.Preset(n2).Count), "Groupes tout faits : aucun élément ne déborde ni n'en recouvre un autre");
                check(Groups.Parse("pas du json").Count == 0 && Groups.Parse(null).Count == 0 && Groups.Parse("[null,{\"Id\":\"vocal\",\"W\":4,\"H\":4},{\"Id\":\"groupe#1\",\"W\":4,\"H\":4},{\"Id\":\"heure#a\",\"X\":50,\"Y\":-3,\"W\":99,\"H\":0}]").Count == 1, "Groupe abîmé : rien ne plante, pas de grand bloc ni de groupe dans un groupe");
                var gFix = Groups.Parse("[{\"Id\":\"heure#a\",\"X\":50,\"Y\":-3,\"W\":99,\"H\":0},{\"Id\":\"date#b\",\"X\":2,\"Y\":0,\"W\":4,\"H\":4},{\"Id\":\"heure#a\",\"X\":0,\"Y\":10,\"W\":4,\"H\":4}]");
                check(gFix.Count == 1 && gFix[0].X == 0 && gFix[0].Y == 0 && gFix[0].W == 24 && gFix[0].H == 2, "Groupe abîmé : tailles ramenées dans la grille, doublons et chevauchements écartés");
                var gl = new List<BlockPlace>();
                var gk = Groups.Add(gl, Widgets.Heure, null);
                check(gk != null && gk.W == 12 && gk.H == 9 && Blocks.Show(gl, gk.Id) && Groups.Add(gl, Widgets.Groupe, null) == null && Groups.Add(gl, "inconnu", null) == null, "Groupe : un widget ajouté y est plus grand qu'au tableau, à proportion");
                var gk2 = Groups.Add(gl, Widgets.Date, null);
                check(Blocks.Show(gl, gk2.Id) && !Blocks.Broken(gl) && Blocks.MoveTo(gl, gk2.Id, 0, 12) && Blocks.Resize(gl, gk.Id, 24, 9) && !Blocks.Resize(gl, gk.Id, 24, 20) && Blocks.MoveTo(gl, gk.Id, 0, 12) && gk.Y == 12 && gk2.Y == 0, "Groupe : dedans, déplacer, redimensionner et échanger marchent comme sur le tableau");
                var gb = new RegieBoard(new Config { Layout = bareL2() }, true);
                string gid = gb.TestAddWidget(Widgets.Groupe, new Dictionary<string, string> { { "items", Groups.Format(Groups.Preset("Actions")) } });
                string gid0 = gb.TestAddWidget(Widgets.Groupe, null);
                check(gid != null && gid0 != null && gb.WidgetCount == 2 && gb.WidgetFailures == 0, "Tableau : un groupe tout fait et un groupe vide se construisent");
                check(gb.TestGroupAdd(gid0, Widgets.Chrono, null) == 1 && gb.TestGroupAdd(gid0, Widgets.Act, new Dictionary<string, string> { { "a", "shot" } }) == 2 && gb.TestGroupAdd(gid0, Widgets.Groupe, null) == -1 && gb.WidgetFailures == 0, "Tableau : des widgets ajoutés dans un groupe s'y posent ; pas de groupe dans un groupe");
                gb.ToggleEdit(); gb.OpenGroup(gid); gb.OpenGroup(gid0); gb.ToggleEdit();
                check(gb.WidgetCount == 2 && gb.WidgetFailures == 0 && gb.TestDrag(gid, false, 12, 12), "Tableau : le contenu d'un groupe s'ouvre, et le groupe se déplace d'un bloc");

                // ---------------------------------------------------------------- apparence, musique
                Color lc;
                check(Look.Hex("#5865F2", out lc) && lc == Color.FromRgb(0x58, 0x65, 0xF2) && Look.Hex("1db954", out lc) && Look.Hex("#fa0", out lc) && lc == Color.FromRgb(0xFF, 0xAA, 0x00), "Apparence : un code couleur est compris, avec ou sans #, court ou long");
                check(!Look.Hex("rouge", out lc) && !Look.Hex("#12345", out lc) && !Look.Hex("", out lc) && !Look.Hex(null, out lc) && !Look.Hex("#GGGGGG", out lc), "Apparence : un code couleur faux est refusé");
                check(Look.Pick("rouge", "#000000", out lc) && lc == Color.FromRgb(0, 0, 0) && Look.Pick("discord", "n'importe quoi", out lc) && lc == Color.FromRgb(0x58, 0x65, 0xF2) && !Look.Pick("", "", out lc), "Apparence : le code précis passe avant le nom ; rien de choisi = allure d'origine");
                check(Widgets.Palette().Concat(Acts.Palette()).All(x2 => { var bp = new BlockPlace { Id = x2.Kind + "#t", Opt = x2.Opt }; return Widgets.Options(bp).Any(o2 => o2.Key == "lkcadre") && Widgets.Options(bp).Select(o2 => o2.Key).Distinct().Count() == Widgets.Options(bp).Count; }), "Apparence : chaque widget et chaque bouton a ses réglages de cadre et de logo, sans doublon");
                var ms1 = MediaWatch.ParseLine("S\t4\t60000\t200000\t1500\tSpotify.exe\tTwenty One Pilots\tStressed Out\t1", new DateTime(2026, 1, 1, 12, 0, 0));
                check(ms1 != null && ms1.Playing && ms1.Artist == "Twenty One Pilots" && ms1.Title == "Stressed Out" && ms1.Current && ms1.PositionNow(new DateTime(2026, 1, 1, 12, 0, 10)) == 71500, "Musique : une ligne est comprise, et la position avance pendant la lecture");
                var ms2 = MediaWatch.ParseLine("S\t5\t60000\t200000\t999999999\tchrome.exe\t\tUne vidéo\t0", new DateTime(2026, 1, 1, 12, 0, 0));
                check(ms2 != null && !ms2.Playing && ms2.PositionNow(new DateTime(2026, 1, 1, 13, 0, 0)) == 60000 && ms1.PositionNow(new DateTime(2026, 1, 1, 13, 0, 0)) == 200000, "Musique : en pause la position ne bouge pas, et elle ne dépasse jamais la durée");
                check(MediaWatch.ParseLine("S\tabc", DateTime.Now) == null && MediaWatch.ParseLine(null, DateTime.Now) == null && MediaWatch.ParseLine("E", DateTime.Now) == null, "Musique : une ligne abîmée est ignorée");
                var msAll = new List<MediaWatch.Session> { ms2, ms1 };
                check(MediaWatch.Pick(msAll, "") == ms1 && MediaWatch.Pick(new List<MediaWatch.Session> { ms2 }, "") == ms2 && MediaWatch.Pick(new List<MediaWatch.Session> { ms2 }, "spotify") == null && MediaWatch.Pick(null, "") == null, "Musique : ce qui joue passe avant ce qui est en pause ; « Spotify seulement » ignore le reste");
                check(MediaWatch.Clock(83000) == "1:23" && MediaWatch.Clock(0) == "0:00" && MediaWatch.Clock(3725000) == "1:02:05" && MediaWatch.AppName("Spotify.exe") == "Spotify" && MediaWatch.AppName("chrome.exe") == "Chrome", "Musique : durées et nom de l'appli lisibles");
                var lb = new RegieBoard(new Config { Layout = bareL2() }, true);
                string lk1 = lb.TestAddWidget(Widgets.Heure, new Dictionary<string, string> { { "lkfondx", "#102030" }, { "lkcadre", "discord" }, { "lkep", "3" }, { "lklogo", "discord" }, { "lkpos", "bg" } });
                string lk2 = lb.TestAddWidget(Widgets.Act, new Dictionary<string, string> { { "a", "micro" }, { "coulx", "#5865F2" }, { "lklogo", "fichier" }, { "lklogof", "Z:\\nulle\\part.png" } });
                string lk3 = lb.TestAddWidget(Widgets.Morceau, new Dictionary<string, string> { { "btn", "1" }, { "art", "0" }, { "cbx", "#FF8800" } });
                string lk4 = lb.TestAddWidget(Widgets.Logo, new Dictionary<string, string> { { "lklogo", "spotify" } });
                check(lk1 != null && lk2 != null && lk3 != null && lk4 != null && lb.WidgetCount == 4 && lb.WidgetFailures == 0, "Tableau : widgets avec fond, cadre et logo, musique en cours et logo seul se construisent (même avec une image introuvable)");

                board.ToggleEdit();
                bool wasEditing = board.Editing;
                board.ToggleEdit();
                check(wasEditing && !board.Editing && board.LayoutText == Blocks.Text(custom), "Mode « Organiser » : s'ouvre et se referme sans rien déplacer");
                var jr = new System.Web.Script.Serialization.JavaScriptSerializer();
                var relu = jr.Deserialize<Config>(jr.Serialize(new Config { Layout = custom, LayoutGame = Blocks.GameDefault() }));
                check(Blocks.Text(Blocks.Normalize(relu.Layout)) == Blocks.Text(custom) && Blocks.Text(Blocks.Normalize(relu.LayoutGame)) == Blocks.Text(Blocks.GameDefault()), "Réglages : les places des blocs sont relues après enregistrement");
                var json = new System.Web.Script.Serialization.JavaScriptSerializer();
                var back = json.Deserialize<Config>(json.Serialize(new Config { Layout = Blocks.Normalize(null), Presets = new List<VolPreset> { p } }));
                check(back.Layout.Count == Blocks.All.Length && back.Presets.Count == 1 && back.Presets[0].Apps.Count == 3 && back.Presets[0].Muted.Contains("spotify"), "Réglages : blocs et préréglages relus après enregistrement");
var auto = new Config { AutoLayout = true, LayoutGame = new List<BlockPlace> { new BlockPlace { Id = "volume", Hidden = true } } };
                check(new RegieBoard(auto, true).LayoutText.Contains("volume"), "Tableau : hors partie, la disposition « en jeu » n'est pas utilisée");
                // ---------------- streams : copie en direct
                var crop = StreamMirror.ParseCrop("22, 0;4 x");
                check(crop[0] == 22 && crop[1] == 0 && crop[2] == 4 && crop[3] == 0 && StreamMirror.CropText(StreamMirror.ParseCrop(null)) == "0,0,0,0", "Stream : rognage relu, texte abîmé = 0");
                var cell = new StreamTiler.RECT { Left = 100, Top = 50, Right = 100 + 800, Bottom = 50 + 600 };
                StreamTiler.RECT fs, fd;
                StreamMirror.Fit(1280, 742, new[] { 22, 0, 0, 0 }, cell, out fs, out fd);
                check(fs.Top == 22 && fs.Width == 1280 && fs.Height == 720 && fd.Width == 800 && fd.Height == 450 && fd.Left == 100 && fd.Top == 125, "Stream : copie 16:9 rognée, centrée dans la case (" + fd.Width + "x" + fd.Height + " en " + fd.Left + "," + fd.Top + ")");
                StreamMirror.Fit(300, 200, new[] { 150, 40, 0, 0 }, cell, out fs, out fd);
                check(fs.Top == 0 && fs.Height == 200 && fd.Height == 533, "Stream : un rognage qui ne laisse rien est ignoré");
                var win = StreamTiler.WindowFor(cell, 1, 22);
                check(win.Width == 800 && win.Height == 472 && win.Left == 100 && StreamTiler.WindowFor(cell, 0, 22).Height == 600, "Stream : fenêtre cachée en 16:9 plus la barre rognée, fenêtre collée sur toute la case");
                var tall = StreamTiler.WindowFor(new StreamTiler.RECT { Left = 0, Top = 0, Right = 1600, Bottom = 450 }, 2, 0);
                check(tall.Width == 800 && tall.Height == 450, "Stream : case très large, la fenêtre cachée suit la hauteur");
                check(new Config().StreamMode == 0 && new Config().StreamCrop == "22,0,0,0", "Stream : copie dans le widget par défaut");
                var onScr = new Config { OnScreen = true }; var atBoot = new Config { AutoStart = true };
                check(RegieModule.OpenAtStartup(false, false, onScr) && !RegieModule.OpenAtStartup(false, false, new Config()), "Démarrage : la Régie revient sur l'écran 2 si elle y était");
                check(!new Config().AutoStart && !RegieModule.OpenAtStartup(false, true, onScr) && !RegieModule.OpenAtStartup(true, false, onScr) && RegieModule.OpenAtStartup(false, true, atBoot) && RegieModule.OpenAtStartup(true, false, atBoot), "Démarrage du PC : la Régie ne s'ouvre toute seule que si c'est coché");
                var before = json.Deserialize<Config>("{\"ClientId\":\"x\",\"AutoWatch\":false}");
                check(before.PartsOff != null && before.LayoutPresets != null && before.DispoHidden != null && before.ToastPlace == 4 && before.Layout != null && before.Presets != null && before.Timers != null && before.LayoutGame != null && before.NoFocus && before.TimerInsist && before.TimerSound == 0 && before.UserVolumes != null && !before.AutoLayout && !before.DebugVoice && Blocks.Normalize(before.Layout).Count == Blocks.All.Length, "Réglages d'une version d'avant : relus sans erreur, disposition d'origine");

                // ---------------- réglages : un fichier abîmé ne fait rien perdre
                var dir = Path.Combine(Path.GetTempPath(), "mydashboard-regie-test-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var cf = Path.Combine(dir, "config.json");
                    check(Config.LoadFrom(cf) == null, "Réglages : pas de fichier = rien à lire");
                    new Config { ClientId = "abc" }.SaveTo(cf);
                    new Config { ClientId = "def" }.SaveTo(cf);
                    var r1 = Config.LoadFrom(cf);
                    check(r1 != null && r1.ClientId == "def" && r1.Grid == 2, "Réglages : enregistrés et relus");
                    File.WriteAllText(cf, "{\"ClientId\":\"de");
                    var r2 = Config.LoadFrom(cf);
                    check(r2 != null && r2.ClientId == "abc", "Réglages : fichier abîmé, la copie de secours est reprise");
                    File.Delete(cf + ".bak");
                    bool none = Config.LoadFrom(cf) == null;
                    new Config { ClientId = "neuf" }.SaveTo(cf);
                    var aside = Directory.GetFiles(dir, "config.json.illisible-*");
                    check(none && aside.Length == 1 && File.ReadAllText(aside[0]).Contains("\"de") && Config.LoadFrom(cf).ClientId == "neuf", "Réglages : sans copie de secours, le fichier abîmé est mis de côté, pas écrasé");
                    File.WriteAllText(cf, "{\"ClientId\":\"x\"}");
                    check(Config.LoadFrom(cf).Grid == 1, "Réglages : un fichier d'avant la grille fine est reconnu");
                }
                finally { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { } }

                // ---------------- alarmes
                Func<string, string, string, BlockPlace> alarm = (h, nom, on) => new BlockPlace { Id = "alarme#1", W = 4, H = 3, Opt = new Dictionary<string, string> { { "h", h }, { "nom", nom }, { "on", on } } };
                var at = new DateTime(2026, 12, 15, 21, 20, 10);
                var ac = new Config { AutoLayout = true, LayoutGame = new List<BlockPlace> { new BlockPlace { Id = "volume", W = 4, H = 4 } }, Layout = new List<BlockPlace> { alarm("21:20", "Médoc", "") } };
                var rung = Alarms.Check(ac, at, true);
                check(rung.Count == 1 && rung[0].Name == "Médoc" && Alarms.Check(ac, at.AddSeconds(30), true).Count == 0 && Alarms.Check(ac, at.AddDays(1), false).Count == 1 && ac.AlarmRang.Count == 1, "Alarme : absente de la disposition « en jeu », elle sonne quand même, une fois par jour");
                ac = new Config { AutoLayout = true, Layout = new List<BlockPlace> { alarm("21:20", "Médoc", "") }, LayoutGame = new List<BlockPlace> { alarm("21:20", "Médoc", "") } };
                check(Alarms.Check(ac, at, true).Count == 1, "Alarme : posée dans les deux dispositions, elle ne sonne qu'une fois");
                ac = new Config { AutoLayout = true, Layout = new List<BlockPlace> { alarm("21:20", "Médoc", "0") }, LayoutGame = new List<BlockPlace> { alarm("21:20", "Médoc", "") } };
                check(Alarms.Check(ac, at, false).Count == 0 && Alarms.Check(ac, at, true).Count == 1, "Alarme : éteinte sur le tableau affiché, elle se tait");
                ac = new Config { Layout = new List<BlockPlace>(), LayoutGame = new List<BlockPlace> { alarm("21:20", "Médoc", "") } };
                check(Alarms.Check(ac, at, false).Count == 0 && Alarms.Check(new Config { Layout = null }, at, false).Count == 0, "Alarme : la disposition « en jeu » ne compte pas si elle ne sert pas");
                ac = new Config { Layout = new List<BlockPlace> { new BlockPlace { Id = "groupe#1", W = 8, H = 8, Opt = new Dictionary<string, string> { { "items", Groups.Format(new List<BlockPlace> { alarm("21:20", "", "") }) } } } } };
                check(Alarms.Check(ac, at, false).Count == 1 && Alarms.Check(ac, at.AddSeconds(20), false).Count == 0, "Alarme : rangée dans un groupe, elle sonne une fois");

                // ---------------- poste de la semaine
                var po = new BlockPlace { Id = "poste#1", Opt = new Dictionary<string, string>() };
                WidgetTime.Rebase(po, mon.AddDays(2));
                check(WidgetTime.ShiftRef(po) == mon && Widgets.Get(po, "cette", "0") == "0", "Poste : jamais réglé, il part de la semaine en cours");
                foreach (var sens in new[] { "", "1" })
                {
                    po.Opt["cette"] = "0"; po.Opt["ref"] = "2026-12-07"; po.Opt["sens"] = sens;
                    bool rev = sens == "1";
                    string expected = WidgetTime.Shift(0, mon, rev, mon.AddDays(16));
                    WidgetTime.Rebase(po, mon.AddDays(9));   // réglages rouverts la semaine suivante, pour une couleur
                    check(WidgetTime.Shift(int.Parse(po.Opt["cette"]), WidgetTime.ShiftRef(po).Value, rev, mon.AddDays(16)) == expected && WidgetTime.ShiftRef(po) == mon.AddDays(7), "Poste : rouvrir les réglages une autre semaine ne décale rien" + (rev ? " (rotation inversée)" : ""));
                }

                // ---------------- copie de stream et notification
                Func<int, int, int, int, StreamTiler.RECT> rc = (x0, y0, x1, y1) => new StreamTiler.RECT { Left = x0, Top = y0, Right = x1, Bottom = y1 };
                var s1 = rc(0, 22, 1600, 922); var d1 = rc(100, 100, 900, 550);
                check(StreamMirror.Avoid(ref s1, ref d1, rc(0, 0, 0, 0)) && d1.Bottom == 550 && StreamMirror.Avoid(ref s1, ref d1, rc(950, 100, 1200, 300)) && d1.Right == 900 && s1.Bottom == 922, "Stream : sans notification dessus, la copie reste entière");
                check(StreamMirror.Avoid(ref s1, ref d1, rc(300, 450, 660, 600)) && d1.Top == 100 && d1.Bottom == 450 && d1.Width == 800 && s1.Top == 22 && s1.Bottom == 722 && s1.Width == 1600, "Stream : une notification en bas coupe la copie à son bord, sans la déformer");
                var s2 = rc(0, 0, 800, 450); var d2 = rc(0, 0, 800, 450);
                check(StreamMirror.Avoid(ref s2, ref d2, rc(600, 0, 800, 450)) && d2.Width == 600 && s2.Width == 600 && !StreamMirror.Avoid(ref s2, ref d2, rc(-10, -10, 900, 900)), "Stream : coupé sur le côté si c'est mieux ; éteint s'il est entièrement recouvert");

                // ---------------- annuler, rétablir
                var ub = new RegieBoard(new Config(), true);
                string u0 = ub.LayoutText;
                ub.ToggleEdit();
                ub.TestClear();
                bool emptied = ub.LayoutText.Length == 0;
                ub.TestUndo();
                bool undoOk = ub.LayoutText == u0;
                ub.TestRedo();
                bool redoOk = ub.LayoutText.Length == 0;
                ub.TestUndo(); ub.TestUndo(); ub.TestUndo();
                check(emptied && undoOk && redoOk && ub.LayoutText == u0, "Organiser : « Tout enlever » s'annule et se rétablit ; annuler de trop ne fait rien");
                string uw = ub.TestAddWidget(Widgets.Heure, null);
                check(uw == null || (ub.LayoutText != u0), "Organiser : un widget ajouté change le tableau");
                ub.TestClear(); string uh = ub.TestAddWidget(Widgets.Alarme, new Dictionary<string, string> { { "h", "7:00" } });
                ub.TestRemove(uh); ub.TestUndo();
                check(ub.WidgetCount == 1 && ub.WidgetFailures == 0 && ub.LayoutText.Contains("alarme#"), "Organiser : un widget enlevé par erreur revient avec ses réglages");

                // ---------------- ce qui tourne souvent
                var vl = bareL2();
                check(!RegieBoard.NeedsVolume(vl) && RegieBoard.NeedsVolume(Blocks.Normalize(null)), "Volume : jauges arrêtées quand aucun volume n'est sur le tableau");
                vl.Add(new BlockPlace { Id = "groupe#1", W = 8, H = 8, Opt = new Dictionary<string, string> { { "items", Groups.Format(Groups.Preset("Volume")) } } });
                check(RegieBoard.NeedsVolume(vl), "Volume : un groupe qui contient un volume compte");

                // ---------------- éditeur : chercher, dupliquer, copier l'apparence
                check(RegieBoard.SearchPalette("TEMPERATURE").Count > 0 && RegieBoard.SearchPalette("clip").Count > 0 && RegieBoard.SearchPalette("  ").Count == 0 && RegieBoard.SearchPalette("zzzz").Count == 0, "Recherche : sans accents ni majuscules");
                check(RegieBoard.Fold(RegieBoard.SearchPalette("meteo")[0].Title).Contains("meteo"), "Recherche : le nom passe avant l'explication");
                var du = new RegieBoard(new Config { Layout = bareL2() }, true);
                du.ToggleEdit();
                string da = du.TestAddWidget(Widgets.Act, new Dictionary<string, string> { { "a", "clip" }, { "key", "Ctrl+Alt+F1" }, { "coul", "vert" } });
                string da2 = du.Duplicate(da);
                string dg = du.TestAddWidget(Widgets.Groupe, new Dictionary<string, string> { { "items", Groups.Format(Groups.Preset("Actions")) } });
                string dg2 = du.Duplicate(dg);
                check(da2 != null && da2 != da && dg2 != null && du.WidgetCount == 4 && du.WidgetFailures == 0, "Dupliquer : un bouton et un groupe");
                du.TestUndo();
                check(du.WidgetCount == 3, "Dupliquer : s'annule");
                var srcAct = new BlockPlace { Id = "act#1", Opt = new Dictionary<string, string> { { "a", "clip" }, { "key", "F13" }, { "coul", "vert" }, { "lkcadre", "rouge" }, { "lklogo", "discord" } } };
                var co = Groups.CopyOptions(srcAct);
                check(co["a"] == "clip" && !co.ContainsKey("key") && srcAct.Opt.ContainsKey("key"), "Dupliquer : le raccourci clavier reste au premier");
                var gs = new BlockPlace { Id = "groupe#1", Opt = new Dictionary<string, string> { { "items", Groups.Format(Groups.Preset("Actions")) } } };
                var ids1 = Groups.Parse(gs.Opt["items"]).Select(x3 => x3.Id).ToList(); var ids2 = Groups.Parse(Groups.CopyOptions(gs)["items"]).Select(x3 => x3.Id).ToList();
                check(ids1.Count > 0 && ids1.Count == ids2.Count && !ids1.Intersect(ids2).Any(), "Dupliquer : les widgets d'un groupe copié ont leurs propres noms");
                var dst1 = new BlockPlace { Id = "heure#1", Opt = new Dictionary<string, string> { { "sec", "1" }, { "lkep", "5" } } };
                Look.Paste(dst1, Look.Copy(srcAct));
                check(Look.Value(dst1, "fond") == "#1F8A4C" && Look.Value(dst1, "cadre") == "#B83235" && dst1.Opt["sec"] == "1" && !dst1.Opt.ContainsKey("lkep") && !dst1.Opt.ContainsKey("lklogo"), "Apparence copiée d'un bouton vers un widget : fond et cadre, pas le logo ni les réglages");
                var dst2 = new BlockPlace { Id = "act#2", Opt = new Dictionary<string, string> { { "a", "shot" } } };
                Look.Paste(dst2, Look.Copy(dst1));
                bool backAct = dst2.Opt["coulx"] == "#1F8A4C" && !dst2.Opt.ContainsKey("lkfond");
                Look.Paste(dst2, new Dictionary<string, string> { { "fond", "0" } });
                check(backAct && !dst2.Opt.ContainsKey("coulx"), "Apparence copiée d'un widget vers un bouton : sa couleur suit");
                check(dst2.Opt["a"] == "shot" && Look.Value(dst2, "fond") == "0" && Look.Copy(dst2).Count == 1, "Un bouton peut aussi être sans fond, et garde son action");
                Look.Paste(dst1, new Dictionary<string, string> { { "fond", "#102030" }, { "lkpol", "Impact" } }, "texte");
                check(Look.Value(dst1, "fond") == "#1F8A4C" && Look.Value(dst1, "lkpol") == "Impact", "Coller seulement le texte : le fond et le cadre restent");

                // ---------------- personnaliser : décors, cadres, styles
                var pz = Blocks.Normalize(null);
                foreach (var pq in pz.Where(x7 => Blocks.OnGrid(x7.Id))) pq.Hidden = true;
                var pcf = new Config { Layout = pz };
                var per = new RegieBoard(pcf, true);
                string pa = per.TestAddWidget(Widgets.Heure, null), pb = per.TestAddWidget(Widgets.Date, null), pfar = per.TestAddWidget(Widgets.Note, null);
                per.ToggleEdit();
                per.TestDrag(pa, false, 2, 2); per.TestDrag(pb, false, 4, 2); per.TestDrag(pfar, false, 14, 14);
                var plz = Pages.Load(pcf, "");
                string fr1 = per.FrameAround(new[] { pa, pb });
                plz = Pages.Load(pcf, "");
                var pfb = Blocks.Find(plz, fr1); var pab = Blocks.Find(plz, pa); var pbb = Blocks.Find(plz, pb);
                check(fr1 != null && !Blocks.Broken(plz) && Blocks.Carried(plz, fr1).OrderBy(x7 => x7).SequenceEqual(new[] { pa, pb }.OrderBy(x7 => x7)) && pfb.X < Math.Min(pab.X, pbb.X) && pfb.Y < pab.Y, "Encadrer : un cadre autour des deux éléments, derrière eux, sans rien pousser");
                int ax0 = pab.X, ay0 = pab.Y, fx0 = pfb.X;
                bool went = per.TestDrag(fr1, false, 3, 5);
                plz = Pages.Load(pcf, ""); pab = Blocks.Find(plz, pa);
                check(went && pab.X == ax0 + 3 && pab.Y == ay0 + 5 && Blocks.Find(plz, fr1).X == fx0 + 3 && !Blocks.Broken(plz), "Cadre : le déplacer emmène ce qu'il entoure");
                per.Restyle(new[] { fr1 }, x7 => Look.Set(x7, "mob", "0"));
                per.TestDrag(fr1, false, -3, 0);
                plz = Pages.Load(pcf, "");
                check(Blocks.Find(plz, fr1).X == fx0 && Blocks.Find(plz, pa).X == ax0 + 3, "Cadre : réglé pour bouger seul, il laisse les widgets en place");
                string sh1 = per.AddDecor(Widgets.Forme, "f", "etoile", "nom", "GG"), im1 = per.AddDecor(Widgets.Image, "img", "Z:\\nulle\\part.png", "der", "1");
                plz = Pages.Load(pcf, "");
                check(sh1 != null && im1 != null && Blocks.Find(plz, im1).W == Blocks.Cols && Blocks.Find(plz, im1).H == Blocks.Rows && !Blocks.Broken(plz) && per.WidgetFailures == 0, "Décors : une forme prend sa place, une image derrière couvre tout le tableau");
                check(per.SetBehind(sh1, true) && Blocks.Back(Blocks.Find(Pages.Load(pcf, ""), sh1)) && per.SetBehind(sh1, false) && !Blocks.Broken(Pages.Load(pcf, "")) && !per.SetBehind(im1, false) && Blocks.Back(Blocks.Find(Pages.Load(pcf, ""), im1)), "Décors : derrière puis devant ; refusé quand il n'y a pas la place");
                int stylesOk = 0;
                foreach (var rd in Look.Ready) { var rdo = rd.Opt; per.Restyle(new[] { pa, sh1, fr1 }, x7 => Look.Paste(x7, rdo)); if (Look.Copy(Blocks.Find(Pages.Load(pcf, ""), pa)).Count == rdo.Count) stylesOk++; }
                check(stylesOk == Look.Ready.Count && per.WidgetFailures == 0, "Styles tout prêts : les " + stylesOk + " se posent sans panne");
                per.CopyLook(pa); per.PasteLook(new[] { pb, pfar });
                plz = Pages.Load(pcf, "");
                check(Look.Copy(Blocks.Find(plz, pb)).Count == Look.Copy(Blocks.Find(plz, pa)).Count && Look.Value(Blocks.Find(plz, pfar), "fond") == Look.Value(Blocks.Find(plz, pa), "fond"), "Copier puis coller un style sur plusieurs éléments");
                per.TestUndo();
                check(Look.Copy(Blocks.Find(Pages.Load(pcf, ""), pb)).Count == 0, "Coller un style : s'annule en une fois");
                check(per.SavedText.StartsWith("✓ Enregistré") && !new Config().SaveTo(System.IO.Path.Combine(System.Reflection.Assembly.GetExecutingAssembly().Location, "c.json")), "« ✓ Enregistré » s'affiche après un changement, et un fichier impossible à écrire est signalé");
                check(per.KeepStyle(pa, "Moi") == null && per.KeepStyle(pb, "moi") == null && pcf.Looks.Count == 1 && pcf.Looks[0].Opt.Count == 0 && per.KeepStyle(pa, " ") != null, "Mes styles : gardés sous un nom, un nom repris est remplacé");
                var rgb = new RegieBoard(new Config(), true); rgb.ToggleEdit();
                rgb.Restyle(new[] { Blocks.Partie, Blocks.Streams }, x7 => Look.Paste(x7, Look.Ready[6].Opt));
                check(rgb.BlockCount > 5 && rgb.LayoutText.Contains("partie:"), "Les grands blocs se personnalisent aussi, et restent en place");
                foreach (var pn in new[] { "styles", "palettes", "fond", "cadre", "texte", "image", "effets" }) { per.SelectOnly(sh1); per.TestPanel(1, pn); per.SelectOnly(im1); per.SelectOnly(fr1); per.PickOne(pa); }
                check(per.WidgetFailures == 0, "Onglet « Personnaliser » : chaque partie s'affiche pour une forme, une image, un cadre et plusieurs éléments");
                foreach (var sn in Look.Shapes.Concat(Look.Boxes)) { var gg = Look.Shape(sn.Split('|')[0], new System.Windows.Rect(0, 0, 100, 60), 12).Bounds; if (gg.Width < 60 || gg.Right > 100.5 || gg.Bottom > 60.5) stylesOk = -1; }
                check(stylesOk > 0 && Look.Ready.Count >= 40 && Look.Shapes.Length >= 32 && Look.Ready.Select(x7 => x7.Name).Distinct().Count() == Look.Ready.Count, "Formes : toutes tiennent dans leur case ; " + Look.Ready.Count + " styles, " + Look.Shapes.Length + " formes");
                check(Look.Ready.All(x7 => x7.Opt.Keys.All(Look.AllKeys.Contains) && x7.Opt.All(kv => !Look.IsColor(kv.Key) || Look.Hex(kv.Value, out lc)) && Look.StyleKinds.Contains(x7.Kind)), "Styles tout prêts : réglages connus, couleurs justes");
                var allOpt = Widgets.Options(new BlockPlace { Id = "heure#1" });
                int tried = 0;
                foreach (var od in allOpt.Where(x7 => x7.Type == "choice" && x7.Key.StartsWith("lk") && x7.Key != "lklogo")) foreach (var cho in od.Choices) { string k9 = od.Key, v9 = cho.Split('|')[0]; per.Restyle(new[] { pa, sh1 }, x7 => { Look.Set(x7, "cadre", "#FF0000"); Look.Set(x7, "lktit", "Titre"); x7.Opt[k9] = v9; }); tried++; }
                check(tried > 120 && per.WidgetFailures == 0, "Chaque choix d'apparence se construit (" + tried + ")");
                per.ApplyPalette(new[] { pa, pb, pfar, fr1 }, Look.Palettes[0].Colors);
                var pp = Pages.Load(pcf, "");
                check(new[] { pa, pb, pfar }.Select(x7 => Look.Value(Blocks.Find(pp, x7), "fond")).Distinct().Count() == 3 && Look.Palettes.All(x7 => x7.Colors.Length == 5 && x7.Colors.All(c9 => Look.Hex(c9, out lc))), "Palette : une couleur différente par élément, le cadre n'en prend pas");
                bool clear = true;
                for (int q9 = 0; q9 < 60; q9++) { var su = Look.Surprise(); Look.Hex(su["fond"], out lc); if ((Themes.Light(lc) > 0.6 && !su.ContainsKey("lkop")) || su.Keys.Any(x7 => !Look.AllKeys.Contains(x7))) clear = false; }
                // ---------------- widgets dessinés
                string[] gone = { "Brique", "Métal", "Ticket", "Plan", "Chantier", "BD", "Arcade" };
                check(Look.Ready.All(x9 => !gone.Contains(x9.Name)) && Look.StyleKinds.All(k9 => Look.Ready.Count(x9 => x9.Kind == k9) >= 5), "Styles : les sept refusés ont disparu, au moins cinq par famille");
                int faces = 0, bad9 = 0;
                foreach (var d9 in Widgets.All)
                {
                    var o9 = Widgets.Options(new BlockPlace { Id = d9.Kind + "#1" }).FirstOrDefault(x9 => x9.Key == "allure");
                    if (o9 == null) continue;
                    foreach (var c9 in o9.Choices)
                    {
                        var bd9 = new RegieBoard(new Config { Layout = new List<BlockPlace> { new BlockPlace { Id = d9.Kind + "#1", X = 0, Y = 0, W = 6, H = 5, Opt = new Dictionary<string, string> { { "allure", c9.Split('|')[0] } } } } }, true);
                        bd9.Measure(new System.Windows.Size(900, 700)); bd9.Arrange(new System.Windows.Rect(0, 0, 900, 700)); bd9.UpdateLayout();
                        faces++; if (bd9.WidgetFailures > 0 || bd9.WidgetCount != 1) bad9++;
                    }
                }
                check(faces >= 35 && bad9 == 0, "Présentations : les " + faces + " se dessinent (" + bad9 + " en panne)");
                var bd8 = new RegieBoard(new Config { Layout = new List<BlockPlace>() }, true);
                foreach (var pl9 in Widgets.Palette()) { string m9 = bd8.TestAddWidget(pl9.Kind, pl9.Opt); bd8.Measure(new System.Windows.Size(900, 700)); bd8.Arrange(new System.Windows.Rect(0, 0, 900, 700)); bd8.UpdateLayout(); if (m9 != null) bd8.TestRemove(m9); }
                check(bd8.WidgetFailures == 0, "Palette : chaque widget se dessine aussi à sa taille d'origine");
                check(string.Join(" ", RegieBoard.InWords(new DateTime(2026, 1, 1, 21, 42, 0))) == "vingt et une heures quarante-deux" && string.Join(" ", RegieBoard.InWords(new DateTime(2026, 1, 1, 0, 0, 0))) == "minuit pile" && string.Join(" ", RegieBoard.InWords(new DateTime(2026, 1, 1, 1, 51, 0))) == "une heure cinquante et une" && string.Join(" ", RegieBoard.InWords(new DateTime(2026, 1, 1, 12, 17, 0))) == "midi dix-sept", "Heure en lettres");
                check(Math.Abs(RegieBoard.Number("6,2 Go") - 6.2) < .001 && double.IsNaN(RegieBoard.Number("perdu")) && RegieBoard.Share01("gpu", 50) == .5 && RegieBoard.Share01("ping", 900) == 1 && RegieBoard.Share01("ping", double.NaN) == 0, "Jauges : la part d'une mesure sur son échelle");
                int ce9, at9;
                check(Math.Abs(RegieBoard.Elapsed("", new DateTime(2026, 12, 15, 12, 0, 0), out ce9, out at9) - .5) < .001 && ce9 == 24 && at9 == 12 && RegieBoard.Elapsed("semaine", new DateTime(2026, 12, 13, 23, 59, 0), out ce9, out at9) < 1 && at9 == 6 && RegieBoard.Elapsed("annee", new DateTime(2028, 12, 31, 23, 59, 59), out ce9, out at9) < 1 && at9 == 11, "Progression : jour, semaine et année bissextile");
                check(string.Join("/", RegieBoard.LuckOf("liste", " Rust, CS2 ;; Valheim ,")) == "Rust/CS2/Valheim" && RegieBoard.LuckOf("", null).Length == 6 && RegieBoard.LuckOf("liste", null).Length == 0, "Tirage : la liste est découpée proprement");
                // ---------------- lune, soleil, listes, concentration, parties
                Func<DateTime, string> utc9 = d8 => d8.ToString("yyyy-MM-dd");
                check(utc9(Sky.NextMoon(new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc), 180)) == "2026-12-24" && utc9(Sky.NextMoon(new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc), 0)) == "2026-08-12" && utc9(Sky.NextMoon(new DateTime(2027, 2, 1, 0, 0, 0, DateTimeKind.Utc), 180)) == "2027-02-20", "Lune : pleine le 24/12/2026, nouvelle le 12/08/2026 (éclipse), pleine le 20/02/2027");
                DateTime up9, dn9;
                bool sun9 = Sky.Sun(new DateTime(2026, 6, 21), 48.85, 2.35, out up9, out dn9) && Math.Abs((up9 - new DateTime(2026, 6, 21, 3, 47, 0)).TotalMinutes) < 4 && Math.Abs((dn9 - new DateTime(2026, 6, 21, 19, 58, 0)).TotalMinutes) < 4;
                sun9 &= Sky.Sun(new DateTime(2026, 12, 21), 48.85, 2.35, out up9, out dn9) && Math.Abs((up9 - new DateTime(2026, 12, 21, 7, 41, 0)).TotalMinutes) < 4 && Math.Abs((dn9 - new DateTime(2026, 12, 21, 15, 56, 0)).TotalMinutes) < 4;
                check(sun9 && !Sky.Sun(new DateTime(2026, 12, 21), 75, 20, out up9, out dn9), "Soleil : lever et coucher à Paris aux deux solstices, et nuit polaire");
                check(Widgets.Towns.All(t8 => { double a8, o8; var q8 = t8.Split('|')[0].Split(','); return double.TryParse(q8[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out a8) && double.TryParse(q8[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out o8) && a8 > 41 && a8 < 52 && o8 > -6 && o8 < 10; }), "Soleil : les villes sont bien placées");
                var todo9 = RegieBoard.ParseTodo("1|Pain\n0|Max | Léa\n\nabc\n0|  ");
                check(todo9.Count == 2 && todo9[0].Done && todo9[1].Text == "Max | Léa" && RegieBoard.FormatTodo(todo9) == "1|Pain\n0|Max | Léa", "Liste à cocher : relue à l'identique, les lignes abîmées sont ignorées");
                var pm9 = new Pomo { Work = 25, Pause = 5 }; pm9.Next(); bool short9 = pm9.Rest && pm9.Minutes == 5; for (int q8 = 0; q8 < 6; q8++) pm9.Next();
                check(short9 && pm9.Rest && pm9.Done == 4 && pm9.Minutes == 15, "Concentration : pause courte, puis pause triple après la quatrième");
                var gs9 = new List<RustDiagApp.GameSession> { new RustDiagApp.GameSession { Game = "x", Start = new DateTime(2026, 12, 1, 23, 0, 0), End = new DateTime(2026, 12, 2, 1, 30, 0) } };
                check(RegieBoard.MinutesIn(gs9, new DateTime(2026, 12, 1), new DateTime(2026, 12, 2)) == 60 && RegieBoard.MinutesIn(gs9, new DateTime(2026, 12, 2), new DateTime(2026, 12, 3)) == 90 && RegieBoard.Span2(186) == "3 h 06" && RegieBoard.Span2(59.6) == "1 h", "Temps de jeu : une partie à cheval sur minuit compte des deux côtés");
                var sl9 = Blocks.Normalize(null); foreach (var q8 in sl9.Where(x8 => Blocks.OnGrid(x8.Id))) q8.Hidden = true; Blocks.Show(sl9, Blocks.Add(sl9, Widgets.Soleil, new Dictionary<string, string> { { "coin", "45.76,4.84" } }).Id); Blocks.Show(sl9, Blocks.Add(sl9, Widgets.Liste, new Dictionary<string, string> { { "li", "0|SECRET" } }).Id); Blocks.Show(sl9, Blocks.Add(sl9, Widgets.Diapo, new Dictionary<string, string> { { "dos", "C:\\SECRET" } }).Id);
                string st9 = json.Serialize(Share.Import(Share.Export(sl9)));
                check(st9.Contains("soleil#") && st9.Contains("liste#") && !st9.Contains("45.76") && !st9.Contains("SECRET"), "Partage : ni ta ville, ni ta liste, ni ton dossier d'images");

                // ---------------- prix, score, roue, habitude, anniversaires, météo des heures
                var sc5 = RegieBoard.ScoreOf("Kévin, Léa ,, Max", "3,x"); var se5 = RegieBoard.ScoreOf("", "");
                check(sc5.Count == 3 && sc5[0].Value == 3 && sc5[1].Value == 0 && sc5[1].Key == "Léa" && sc5[2].Value == 0 && se5.Count == 2 && RegieBoard.ScoreOf("a,b", "0").All(z5 => z5.Value == 0), "Score : noms et points lus, deux équipes au moins, 0 remet tout à zéro");
                check(RegieBoard.WheelAt(0, 4) == 0 && RegieBoard.WheelAt(10, 4) == 3 && RegieBoard.WheelAt(350, 4) == 0 && RegieBoard.WheelAt(100, 4) == 2 && RegieBoard.WheelAt(-80, 4) == 0 && RegieBoard.WheelAt(5, 0) == -1, "Roue : la part sous la flèche est la bonne");
                var hd5 = RegieBoard.HabitDays("2026-12-14,2026-12-15,n'importe quoi,2026-12-12");
                check(hd5.Count == 3 && RegieBoard.Streak(hd5, new DateTime(2026, 12, 15)) == 2 && RegieBoard.Streak(hd5, new DateTime(2026, 12, 16)) == 2 && RegieBoard.Streak(hd5, new DateTime(2026, 12, 17)) == 0, "Habitude : la série tient tant que la journée n'est pas finie");
                var bd5 = RegieBoard.ParseBirthdays("Léa 12/03, Jean-Max : 29/02/2000; Raté 31/02, x, Max 4/11");
                check(bd5.Count == 3 && bd5[1].Name == "Jean-Max" && bd5[1].Year == 2000 && bd5[1].Next(new DateTime(2026, 2, 1)) == new DateTime(2026, 2, 28) && bd5[1].Next(new DateTime(2028, 1, 1)) == new DateTime(2028, 2, 29) && bd5[0].Next(new DateTime(2026, 3, 12)) == new DateTime(2026, 3, 12) && bd5[0].Next(new DateTime(2026, 3, 13)).Year == 2027, "Anniversaires : dates lues, 29 février compris, le jour même compte");
                var wh5 = RegieBoard.ParseHours("{\"hourly\":{\"time\":[\"2026-12-16T08:00\",\"2026-12-16T09:00\",\"2026-12-16T10:00\",\"2026-12-16T11:00\"],\"temperature_2m\":[1.2,2.6,3,null],\"weather_code\":[0,61,3,3],\"precipitation_probability\":[0,70,null,5]}}", new DateTime(2026, 12, 16, 9, 40, 0));
                check(wh5.Count == 2 && wh5[0].At.Hour == 9 && wh5[0].Temp == 3 && wh5[0].Rain == 70 && wh5[1].Rain == 0, "Météo des heures : part de l'heure en cours, s'arrête à un trou");
                check(RegieBoard.ReflexWord(214) == "Très rapide" && RegieBoard.ReflexWord(900) == "Va te coucher", "Réflexes : le mot suit le temps");
                var pv5 = Blocks.Normalize(null); foreach (var q5 in pv5.Where(x5 => Blocks.OnGrid(x5.Id))) q5.Hidden = true;
                foreach (var kv5 in new[] { "anniv|liste", "roue|liste", "score|eq", "heures|ville", "prix|vw", "habitude|js" }) Blocks.Show(pv5, Blocks.Add(pv5, kv5.Split('|')[0], new Dictionary<string, string> { { kv5.Split('|')[1], "SECRET" } }).Id);
                string se6 = json.Serialize(Share.Import(Share.Export(pv5)));
                check(se6.Contains("anniv#") && se6.Contains("habitude#") && !se6.Contains("SECRET"), "Partage : ni tes anniversaires, ni tes potes, ni ta ville, ni tes prix");

                // ---------------- notes de mise à jour
                var nt9 = Changelog.Parse("# x\n## 1.2.3 — 4 mai\n> En bref.\n\n### Nouveau\n- **Un.** deux\n  - détail\n## 1.2.2 — 3 mai\n- **Vieux titre.** Suite\n- autre chose\n");
                check(nt9.Count == 2 && nt9[0].Short == "En bref." && string.Join(",", nt9[0].Lines.Select(x8 => x8.Level)) == "0,1,2" && nt9[1].Short == "Vieux titre  ·  autre chose", "Notes de mise à jour : résumé, genres et détail sont reconnus");
                check(Changelog.All.Count > 60 && Changelog.All.All(x8 => x8.Short.Length > 5 && x8.Lines.Any(y8 => y8.Level == 1)) && Changelog.All.Take(20).All(x8 => x8.Summary.Length > 20 && x8.Summary.Length < 190), "Notes de mise à jour : toutes les versions se lisent, les récentes ont leur résumé");

                // ---------------- noms des jeux
                string gd9 = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mydashboard-noms-" + Guid.NewGuid().ToString("N"));
                try
                {
                    string jeu9 = System.IO.Path.Combine(gd9, "steamapps", "common", "Rob Run");
                    System.IO.Directory.CreateDirectory(System.IO.Path.Combine(jeu9, "EasyAntiCheat"));
                    System.IO.File.WriteAllText(System.IO.Path.Combine(gd9, "steamapps", "appmanifest_1.acf"), "\"AppState\"\n{\n\t\"name\"\t\t\"ROB RUN™\"\n\t\"installdir\"\t\t\"Rob Run\"\n}");
                    System.IO.File.WriteAllText(System.IO.Path.Combine(jeu9, "EasyAntiCheat", "Settings.json"), "{ \"executable\": \"ROB RUN.exe\" }");
                    foreach (var f8 in new[] { "start_protected_game.exe", "ROB RUN.exe" }) System.IO.File.WriteAllText(System.IO.Path.Combine(jeu9, f8), "");
                    string la9 = System.IO.Path.Combine(jeu9, "start_protected_game.exe"), vr9 = System.IO.Path.Combine(jeu9, "ROB RUN.exe");
                    check(GameNames.Of(la9, null) == "ROB RUN" && GameNames.SteamName(vr9) == "ROB RUN" && GameNames.RealExe(la9) == vr9 && GameNames.RealExe(vr9) == vr9, "Noms des jeux : le nom de Steam, et le vrai programme derrière l'anti-triche");
                    check(GameNames.Label(la9, "x") == "ROB RUN (anti-triche)" && GameNames.Label(System.IO.Path.Combine(jeu9, "UnityCrashHandler64.exe"), "Unity") == "Unity" && GameNames.Label("C:\\Windows\\notepad.exe", "Bloc-notes") == "Bloc-notes", "Noms des jeux : les programmes annexes gardent le leur");
                }
                finally { try { System.IO.Directory.Delete(gd9, true); } catch { } }
                check(GameNames.IsLauncher("start_protected_game.exe") && GameNames.IsLauncher("DayZ_BE") && !GameNames.IsLauncher("RustClient") && GameNames.Canon("rust") == "Rust" && GameNames.Canon("cs2.exe") == "Counter-Strike 2" && GameNames.Canon("HalfSwordUE5-Win64-Shipping") == "HalfSwordUE5" && !GameNames.Canon("start_protected_game").Contains("protected"), "Noms des jeux : noms de fichiers remis au propre");
                var seen9 = new Config { GamesSeen = new Dictionary<string, string> { { "start_protected_game", "start_protected_game" }, { "cs2", "cs2" } } }; Pages.Clean(seen9);
                check(seen9.GamesSeen.Count == 1 && Pages.GameName(seen9, "start_protected_game") != "start_protected_game", "Dispositions : le lanceur de l'anti-triche n'est plus proposé comme un jeu");
                check(Widgets.Zones.All(z9 => { try { return TimeZoneInfo.FindSystemTimeZoneById(z9.Split('|')[0]) != null; } catch { return false; } }), "Heure d'ailleurs : Windows connaît tous les fuseaux");
                var dr9 = new RegieBoard(new Config { Layout = Boards.Make("Flottant") }, true);
                dr9.DropCards();
                check(dr9.WidgetFailures == 0 && dr9.LayoutText.Contains("ciel#1:0,0,24,24"), "Enlever toutes les cartes : le tableau reste en place");
                check(clear, "Au hasard : le texte blanc reste lisible, réglages connus");
                var hsvOk = new[] { "#FF0000", "#1DB954", "#102030", "#FFFFFF", "#000000", "#9B6CFF" }.All(x7 => { Color c7; double hh, hs7, hv; Look.Hex(x7, out c7); Look.ToHsv(c7, out hh, out hs7, out hv); var b9 = Look.Hsv(hh, hs7, hv); return Math.Abs(b9.R - c7.R) <= 1 && Math.Abs(b9.G - c7.G) <= 1 && Math.Abs(b9.B - c7.B) <= 1; });
                for (int q9 = 0; q9 < 14; q9++) per.RememberColor("#0000" + q9.ToString("X2"));
                check(hsvOk && pcf.LastColors.Count == 10 && pcf.LastColors[0] == "#00000D", "Choix libre : aller-retour juste, dix dernières couleurs gardées");
                var px = System.Windows.Media.Imaging.BitmapSource.Create(200, 100, 96, 96, PixelFormats.Bgra32, null, Enumerable.Range(0, 80000).Select(x7 => (byte)(x7 % 4 == 3 ? 255 : x7 % 4 == 2 ? 200 : 10)).ToArray(), 800);
                check(new[] { "g", "s", "i", "c", "f", "ff", "p" }.All(x7 => Look.Filter(px, x7) != null && !ReferenceEquals(Look.Filter(px, x7), px)), "Filtres d'image : tous rendent une image");
                var shr = Blocks.Normalize(null);
                Look.Set(shr.First(x7 => x7.Id == Blocks.Vocal), "fond", "#123456"); Look.Set(shr.First(x7 => x7.Id == Blocks.Vocal), "lkfimg", "C:\\secret.png");
                var shf = Blocks.Add(shr, Widgets.Image, new Dictionary<string, string> { { "img", "C:\\secret.png" }, { "der", "1" }, { "lktxt", "pas une couleur" }, { "lktit", "Photo" } }); shf.Hidden = false;
                var bk = Share.Import(Share.Export(shr));
                var bki = bk.FirstOrDefault(x7 => x7.Id == shf.Id);
                check(Look.Value(Blocks.Find(bk, Blocks.Vocal), "fond") == "#123456" && bki != null && bki.Opt["der"] == "1" && bki.Opt["lktit"] == "Photo" && !bki.Opt.ContainsKey("lktxt") && !bk.Any(x7 => x7.Opt != null && x7.Opt.Values.Any(v7 => v7.Contains("secret"))), "Partage : les styles et les cadres voyagent, jamais les chemins d'images");

                // ---------------- vocal et streams en petits widgets
                Func<int, long[], int[], string> give = (count, picks, wants) => string.Join(",", StreamTiler.Assign(Enumerable.Range(1, count).Select(x4 => x4 * 10L).ToList(), picks.ToList(), wants.ToList()));
                check(give(3, new long[] { 0, 0 }, new[] { 0, 0 }) == "0,1" && give(1, new long[] { 0, 0 }, new[] { 0, 0 }) == "0,-1" && give(0, new long[] { 0 }, new[] { 0 }) == "-1", "Streams : chaque widget prend le premier libre");
                check(give(3, new long[] { 0, 0 }, new[] { 0, 1 }) == "1,0" && give(1, new long[] { 0, 0 }, new[] { 2, 0 }) == "-1,0", "Streams : un rang fixe passe avant, et attend si ce stream n'est pas ouvert");
                check(give(3, new long[] { 30, 0 }, new[] { 1, 0 }) == "2,0" && give(2, new long[] { 99, 0 }, new[] { 0, 0 }) == "0,1" && give(2, new long[] { 20, 20 }, new[] { 0, 0 }) == "1,0", "Streams : le choix des flèches passe avant ; un stream fermé ou pris deux fois est remplacé");
                int vcols, vfits;
                int big1 = VoiceGrid.Size(300, 200, 2, 1.35, 16, 72, out vcols, out vfits);
                check(big1 == 72 && vfits == 2, "Vocal : peu de monde, grandes photos");
                int small1 = VoiceGrid.Size(120, 60, 12, 1.35, 16, 72, out vcols, out vfits);
                check(small1 == 16 && vcols == 5 && vfits == 10, "Vocal : trop de monde, les photos rapetissent et le reste est compté");
                var hs = bareL2();
                bool noStream = !RegieBoard.HasStreams(hs) && RegieBoard.HasStreams(Blocks.Normalize(null));
                hs.Add(new BlockPlace { Id = "groupe#s", W = 8, H = 8, Opt = new Dictionary<string, string> { { "items", Groups.Format(new List<BlockPlace> { new BlockPlace { Id = "stream#1", W = 12, H = 12 } }) } } });
                check(noStream && RegieBoard.HasStreams(hs), "Streams : repérés dans le grand bloc, un widget ou un groupe");
                var vb = new RegieBoard(new Config { Layout = bareL2() }, true);
                foreach (var sty in new[] { "", "rond", "nom" }) vb.TestAddWidget(Widgets.Salon, new Dictionary<string, string> { { "style", sty }, { "vus", "parle" } });
                vb.TestAddWidget(Widgets.Personne, new Dictionary<string, string> { { "qui", "2" }, { "pn", "Kévin" } }); vb.TestAddWidget(Widgets.Stream, null);
                vb.Measure(new System.Windows.Size(1400, 900)); vb.Arrange(new System.Windows.Rect(0, 0, 1400, 900)); vb.UpdateLayout();
                check(vb.WidgetCount == 5 && vb.WidgetFailures == 0, "Vocal et stream : tous les widgets se construisent à leur vraie taille");
                check(vb.TestRecentTalkers == 1, "Vocal : arriver dans le salon ne compte pas comme parler");
                check(Blocks.TitleOf(new BlockPlace { Id = "personne#1", Opt = new Dictionary<string, string> { { "qui", "42" }, { "pn", "Max" } } }) == "Vocal : Max", "Vocal : le widget d'une personne porte son nom");

                // ---------------- tous les streams
                foreach (var wst in new[] { "", "grand", "cote", "pile" })
                {
                    bool wallOk = true;
                    foreach (var wsz in new[] { new[] { 1600, 900 }, new[] { 500, 1000 }, new[] { 1200, 260 } })
                        for (int wnb = 1; wnb <= 9; wnb++)
                        {
                            var wc = StreamWall.Cells(new StreamTiler.RECT { Left = 100, Top = 50, Right = 100 + wsz[0], Bottom = 50 + wsz[1] }, wnb, wst, wst == "grand" ? wnb - 1 : -1, 8, 20);
                            wallOk &= wc.Count == wnb && wc.All(z1 => z1.Left >= 100 && z1.Top >= 50 && z1.Right <= 101 + wsz[0] && z1.Bottom + 20 <= 51 + wsz[1] && Math.Abs(z1.Width * 9 / 16 - z1.Height) <= 1);
                            for (int wi1 = 0; wi1 < wnb; wi1++) for (int wi2 = wi1 + 1; wi2 < wnb; wi2++) wallOk &= wc[wi1].Right <= wc[wi2].Left || wc[wi2].Right <= wc[wi1].Left || wc[wi1].Bottom + 20 <= wc[wi2].Top || wc[wi2].Bottom + 20 <= wc[wi1].Top;
                            if (wst == "grand" && wnb > 1) wallOk &= wc.Take(wnb - 1).All(z1 => z1.Width < wc[wnb - 1].Width);
                        }
                    check(wallOk, "Tous les streams : de 1 à 9, en 16:9, dans le widget, sans se toucher (" + (wst == "" ? "auto" : wst) + ")");
                }
                var wpt = new List<DiscordWatcher.Part> { new DiscordWatcher.Part { Hwnd = new IntPtr(5), User = "a", W = 600, H = 338, WinW = 1300, WinH = 800 }, new DiscordWatcher.Part { Hwnd = new IntPtr(5), User = "b", X = 650, W = 600, H = 338, WinW = 1300, WinH = 800 } };
                check(StreamWall.Usable(wpt, new IntPtr(5), 1300, 800).Count == 2 && StreamWall.Usable(wpt, new IntPtr(5), 1000, 800).Count == 0 && StreamWall.Usable(wpt, new IntPtr(6), 1300, 800).Count == 0 && StreamWall.Usable(null, new IntPtr(5), 1, 1).Count == 0, "Tous les streams : deux lives découpés dans la même fenêtre, rien si elle a changé de taille");
                wpt.RemoveAt(1); bool oneSmall = StreamWall.Usable(wpt, new IntPtr(5), 1300, 800).Count == 1; wpt[0].W = 1290; wpt[0].H = 790;
                check(oneSmall && StreamWall.Usable(wpt, new IntPtr(5), 1300, 800).Count == 0, "Tous les streams : un seul live qui remplit la fenêtre n'est pas découpé");
                check(StreamWall.NeedsGrid(2, new List<double> { 900, 100 }) && StreamWall.NeedsGrid(2, new List<double> { 900 }) && !StreamWall.NeedsGrid(2, new List<double> { 500, 510 }) && !StreamWall.NeedsGrid(1, new List<double> { 900 }) && !StreamWall.NeedsGrid(2, new List<double>()), "Tous les streams : Discord remis en grille seulement s'il montre un live en grand");
                var wab = new RegieBoard(new Config { Layout = bareL2() }, true);
                wab.TestAddWidget(Widgets.Mur, null);
                wab.Measure(new System.Windows.Size(1400, 900)); wab.Arrange(new System.Windows.Rect(0, 0, 1400, 900)); wab.UpdateLayout();
                check(wab.WidgetCount == 1 && wab.WidgetFailures == 0 && RegieBoard.HasStreams(new List<BlockPlace> { new BlockPlace { Id = "mur#1", W = 8, H = 8 } }), "Tous les streams : le widget se construit et lance la surveillance");

                // ---------------- volumes réglés dans un bouton
                var mxa = Mix.Parse("jeu=100;discord=90;spotify=20;navigateur=0;app:vlc=35;autres=10;n'importe quoi;x=abc;general=250");
                check(mxa.Count == 7 && mxa["general"] == 100 && mxa["navigateur"] == 0 && Mix.Parse(null).Count == 0 && Mix.Format(Mix.Parse(Mix.LowMusic)) == Mix.LowMusic, "Volumes d'un bouton : relus tels quels, l'illisible est ignoré");
                check(Mix.VolumeFor(mxa, "RustClient", true) == 100 && Mix.VolumeFor(mxa, "Discord", false) == 90 && Mix.VolumeFor(mxa, "Spotify.exe", false) == 20 && Mix.VolumeFor(mxa, "brave", false) == 0 && Mix.VolumeFor(mxa, "VLC", false) == 35 && Mix.VolumeFor(mxa, "truc", false) == 10 && Mix.VolumeFor(mxa, "#system", false) == -1, "Volumes d'un bouton : chaque appli a le sien");
                check(Mix.VolumeFor(Mix.Parse(Mix.InGame), "vlc", false) == -1 && Mix.VolumeFor(Mix.Parse("spotify=5"), "RustClient", true) == -1 && Mix.VolumeFor(Mix.Parse("jeu=50;app:rustclient=70"), "RustClient", true) == 70, "Volumes d'un bouton : ce qui n'est pas coché ne bouge pas");
                check(Mix.IsGame("RustClient", null, "RustClient.exe", null) && Mix.IsGame("cs2", "E:\\Steam\\steamapps\\common\\cs2.exe", "", null) && Mix.IsGame("truc", null, "", new[] { "truc" }) && !Mix.IsGame("Discord", null, "Discord", null) && !Mix.IsGame("wallpaper64", "E:\\Steam\\steamapps\\common\\w.exe", "", null) && !Mix.IsGame("vlc", "C:\\VLC\\vlc.exe", "", null) && !Mix.IsGame("#system", null, "", null), "Volumes d'un bouton : le jeu est reconnu, pas Discord ni un fond d'écran animé");
                // ---------------- boutons qui s'appuient tout seuls, musique qui baisse
                var t076 = new DateTime(2026, 1, 1, 20, 0, 0);
                var ed76 = new Auto.Edge(1, 15);
                string run76 = "";
                foreach (var s76 in new[] { "0:1", "2:1", "4:0", "10:0", "12:1", "20:0", "36:0", "40:1", "42:1", "44:?", "46:0", "90:0", "92:1", "94:1" })
                {
                    var q76 = s76.Split(':');
                    run76 += ed76.Update(q76[1] == "?" ? (bool?)null : q76[1] == "1", t076.AddSeconds(int.Parse(q76[0]))) + " ";
                }
                check(run76 == "0 0 0 0 0 0 -1 0 1 0 0 0 0 1 ", "Tout seul : le premier état ne compte pas, une coupure courte non plus (" + run76 + ")");
                check(Auto.Wants("pjeu", "jeu", Mix.Id) == 1 && Auto.Wants("pjeu", "finjeu", Mix.Id) == 2 && Auto.Wants("finjeu", "finjeu", Mix.Id) == 1 && Auto.Wants("finvocal", "finvocal", "micro") == 2 && Auto.Wants("", "jeu", "micro") == 0 && Auto.Wants("jeu", "vocal", "clip") == 0 && Auto.Wants("pvocal", "vocal", "tampon") == 1, "Tout seul : chaque bouton réagit au bon moment");
                check(!Auto.Can("eteindre", "") && !Auto.Can("taper", "") && !Auto.Can("lienshot", "") && !Auto.Can("fermerjeu", "") && Auto.Can(Mix.Id, "") && Auto.Can("tampon", "") && Auto.Can(Acts.Chain, "tampon\nmicro") && !Auto.Can(Acts.Chain, "micro\neteindre"), "Tout seul : jamais pour une action risquée, même dans un enchaînement");
                Func<string, string, string, BlockPlace> bt76 = (i76, a76, w76) => new BlockPlace { Id = i76, X = 0, Y = 0, W = 2, H = 3, Opt = new Dictionary<string, string> { { "a", a76 }, { "auto", w76 } } };
                var ba76 = new List<BlockPlace> { bt76("act#1", "tampon", "pjeu"), bt76("act#2", "eteindre", "jeu"), bt76("act#3", "micro", "vocal"), bt76("act#4", Mix.Id, "jeu") };
                var bb76 = new List<BlockPlace> { bt76("act#7", "tampon", "pjeu"), new BlockPlace { Id = "groupe#1", W = 8, H = 8, Opt = new Dictionary<string, string> { { "items", Groups.Format(new List<BlockPlace> { bt76("act#g1", "duck", "jeu") }) } } } };
                check(string.Join(",", RegieBoard.AutoPlaces(new[] { ba76, bb76 }, "jeu").Select(x76 => x76.Id)) == "act#1,act#g1", "Tout seul : toutes les dispositions et les groupes, sans doublon, sans bouton à régler ni risqué");
                var sh76 = Share.Import(Share.Export(ba76));
                check(sh76 != null && sh76.Any(x76 => Widgets.Get(x76, "a") == "tampon") && sh76.All(x76 => Widgets.Get(x76, "auto") == ""), "Tout seul : un tableau reçu n'appuie sur rien");
                check(RegieBoard.NeedsBackground(new Config { Layout = new List<BlockPlace> { bt76("act#1", "tampon", "pjeu") } }) && !RegieBoard.NeedsBackground(new Config { Layout = new List<BlockPlace> { bt76("act#1", "tampon", "") } }) && !RegieBoard.NeedsBackground(new Config()), "Tout seul : la Régie démarre en fond seulement si un bouton en a besoin");
                var dk76 = new Ducker(); double vo76 = .8; int down76 = 0, up76 = 0;
                while (down76 < 100) { double n76 = dk76.Step(vo76, true, .3); if (n76 < 0 || Math.Abs(n76 - vo76) < 1e-9 && down76 > 0) break; vo76 = n76; down76++; }
                double low76 = vo76; bool act76 = dk76.Active;
                while (dk76.Active && up76 < 200) { vo76 = dk76.Step(vo76, false, .3); up76++; }
                check(act76 && Math.Abs(low76 - .24) < 1e-6 && Math.Abs(vo76 - .8) < 1e-6 && down76 <= 8 && up76 > down76, "Musique basse : elle descend vite à 30 %, remonte doucement à son volume exact");
                dk76.Step(.8, true, .3); double hand76 = dk76.Step(.5, true, .3), hold76 = dk76.Step(.5, true, .3); dk76.Step(.5, false, .3);
                check(hand76 < 0 && hold76 < 0 && !dk76.Active && dk76.Step(.5, true, .3) > 0 && dk76.Base == .5 && new Ducker().Step(0, true, .3) < 0, "Musique basse : un volume bougé à la main est respecté");
                Func<string, bool, double, Mix.Open> mo75 = (k75, g75, v75) => new Mix.Open { Key = k75, Game = g75, Volume = v75 };
                var op75 = new List<Mix.Open> { mo75("RustClient", true, 1), mo75("Discord", false, 1), mo75("Spotify", false, .2), mo75("brave", false, 0) };
                var no75 = new Dictionary<string, int>();
                check(Mix.Active(Mix.Parse(Mix.LowMusic), op75, 1, no75) && !Mix.Active(Mix.Parse(Mix.InGame), op75, 1, no75) && Mix.Active(Mix.Parse("navigateur=0"), op75, 1, no75) && !Mix.Active(Mix.Parse("navigateur=100"), op75, 1, no75) && !Mix.Active(Mix.Parse("general=100;jeu=100"), op75, .6, no75) && !Mix.Active(no75, op75, 1, no75), "Volumes d'un bouton : il s'allume d'après les vrais volumes");
                op75[2].Volume = .35;
                check(!Mix.Active(Mix.Parse(Mix.LowMusic), op75, 1, Mix.Parse(Mix.LowMusic)), "Volumes d'un bouton : un volume changé à la main l'éteint");
                op75.RemoveAt(2);
                check(Mix.Active(Mix.Parse(Mix.LowMusic), op75, 1, Mix.Parse(Mix.LowMusic)) && !Mix.Active(Mix.Parse(Mix.InGame), op75, 1, Mix.Parse(Mix.LowMusic)) && !Mix.Active(Mix.Parse(Mix.InGame), op75, 1, no75), "Volumes d'un bouton : Spotify fermé, seul le dernier demandé s'allume");
                var mg75 = Mix.Parse(Mix.Merge(Mix.LowMusic, "navigateur=100"));
                check(mg75.Count == 4 && mg75["jeu"] == 100 && mg75["spotify"] == 20 && mg75["navigateur"] == 100 && Mix.Merge("", "jeu=50") == "jeu=50" && !Mix.Parse(Mix.Merge("app:vlc=35;jeu=80", "autres=100")).ContainsKey("app:vlc"), "Volumes d'un bouton : deux boutons à la suite s'ajoutent");
                var rt75 = Mix.Parse(Mix.Retake("general=100;jeu=50;spotify=20;navigateur=80", op75, .7));
                check(rt75.Count == 4 && rt75["general"] == 70 && rt75["jeu"] == 100 && rt75["spotify"] == 20 && rt75["navigateur"] == 0, "Volumes d'un bouton : reprendre les volumes du moment, sans toucher aux applis fermées");
                var vv75 = new BlockPlace { Id = "volapp#1", Opt = new Dictionary<string, string> { { "lkfond", "spotify" } } };
                var vd75 = new BlockPlace { Id = "volapp#2", Opt = new Dictionary<string, string> { { "lkfondx", "#080C14" } } };
                check(Look.Vivid(vv75) && !Look.Vivid(vd75) && !Look.Vivid(new BlockPlace { Id = "volapp#3" }), "Apparence : un fond coloré est reconnu, pas un fond sombre");
                var pb75 = new RegieBoard(new Config { Layout = new List<BlockPlace>() }, true);
                int seen75 = 0, none75 = 0; string lay75 = pb75.LayoutText;
                foreach (var pi75 in Widgets.Palette().Concat(Acts.Palette())) { var fe75 = pb75.Preview(pi75); if (fe75 == null) { none75++; continue; } fe75.Measure(new System.Windows.Size(340, 230)); fe75.Arrange(new System.Windows.Rect(0, 0, 340, 230)); fe75.UpdateLayout(); seen75++; }
                check(seen75 > 100 && none75 <= 4 && pb75.LayoutText == lay75 && pb75.WidgetCount == 0, "Palette : " + seen75 + " aperçus au survol, sans rien poser sur le tableau (" + none75 + " sans aperçu)");
                var mxp = Acts.Palette().Where(x8 => x8.Opt["a"] == Mix.Id).ToList();
                check(mxp.Count == 3 && mxp.Any(x8 => x8.Opt.ContainsKey("nom") && x8.Opt["nom"] == "Low Spotify" && Mix.Text(x8.Opt["p"]).Contains("Spotify 20 %")), "Volumes d'un bouton : deux modèles prêts à poser");

                // ---------------- pages
                var pc1 = new Config { Layout = bareL2() };
                var pRust = Pages.Add(pc1, null); var pFilm = Pages.Add(pc1, Blocks.Normalize(null));
                check(pRust != null && pFilm != null && pRust.Id != pFilm.Id && pRust.Name == "Nouvelle" && pFilm.Name == "Nouvelle 2" && Blocks.Placed(Pages.Load(pc1, pRust.Id)).Count == 0 && Blocks.Placed(Pages.Load(pc1, pFilm.Id)).Count > 0, "Pages : une vide, une copiée");
                check(Pages.AddGame(pc1, pRust.Id, "C:\\Jeux\\RustClient.exe") && pRust.Games[0] == "RustClient" && !Pages.AddGame(pc1, pRust.Id, "  ") && !Pages.AddGame(pc1, "", "cs2"), "Pages : un jeu est noté par le nom de son programme");
                check(Pages.Auto(pc1, new[] { "rustclient" }, true) == pRust.Id && Pages.Auto(pc1, new[] { "rustclient.exe" }, false) == pRust.Id && Pages.Auto(pc1, new[] { "cs2" }, true) == null && Pages.Auto(pc1, null, false) == null, "Pages : le bon jeu ouvre la bonne page");
                pc1.AutoLayout = true;
                check(Pages.Auto(pc1, new[] { "cs2" }, true) == Pages.Game && Pages.Auto(pc1, new[] { "RustClient" }, true) == pRust.Id, "Pages : « en jeu » sert aux jeux sans page");
                Pages.AddGame(pc1, pFilm.Id, "rustclient");
                check(pRust.Games.Count == 0 && pFilm.Games.Count == 1, "Pages : un jeu n'ouvre qu'une page");
                pc1.AutoLayout = false; pRust.Games.Add("RustClient"); pFilm.Games.Clear();
                var pgb = new RegieBoard(pc1, true);
                string mainText = pgb.LayoutText;
                pgb.TestGame(true, "RustClient"); bool opened = pgb.PageShown == pRust.Id;
                pgb.GoPage(pFilm.Id); bool byHand = pgb.PageShown == pFilm.Id && pc1.PageAt == "";
                pgb.TestGame(true, "RustClient"); bool stays = pgb.PageShown == pFilm.Id;
                pgb.TestGame(false);
                check(opened && byHand && stays && pgb.PageShown == "" && pgb.LayoutText == mainText, "Pages : le jeu ouvre la sienne, on peut en changer, et tout revient à la fin");
                pgb.GoPage(pRust.Id); pgb.TestGame(false);
                check(pgb.PageShown == pRust.Id && pc1.PageAt == pRust.Id && new RegieBoard(pc1, true).PageShown == pRust.Id, "Pages : celle choisie hors partie est retenue");
                pgb.ToggleEdit();
                pgb.TestAddWidget(Widgets.Heure, null);
                check(Blocks.Placed(pRust.Blocks).Count == 1 && Blocks.Text(Pages.Load(pc1, "")) == mainText, "Pages : un changement ne touche que la page affichée");
                pgb.GoPage(""); pgb.TestUndo();
                check(pgb.PageShown == pRust.Id && Blocks.Placed(pRust.Blocks).Count == 0, "Pages : annuler revient sur la page concernée");
                var pback = json.Deserialize<Config>(json.Serialize(pc1)); Pages.Clean(pback);
                check(pback.Pages.Count == 2 && pback.Pages[0].Games[0] == "RustClient" && Pages.Rest(pback) == pRust.Id, "Pages : relues après enregistrement");
                var pbad = json.Deserialize<Config>("{\"Pages\":[null,{\"Id\":\"\"},{\"Id\":\"a\",\"Blocks\":null,\"Games\":null}],\"PageAt\":\"disparue\",\"GamesSeen\":null}"); Pages.Clean(pbad);
                check(pbad.Pages.Count == 1 && Pages.Rest(pbad) == "" && new RegieBoard(pbad, true).PageShown == "" && pbad.GamesSeen != null, "Pages : des réglages abîmés ne bloquent rien");
                int pageMax = 2; while (Pages.Add(pc1, null) != null) pageMax++;
                check(pageMax == Pages.Max, "Pages : seize de plus au maximum");
                var pAlarm = new Config { Layout = bareL2() }; Pages.Add(pAlarm, new List<BlockPlace> { alarm("21:20", "Médoc", "") });
                check(Alarms.Check(pAlarm, at, false).Count == 1, "Alarme : celle d'une autre page sonne aussi");

                // ---------------- thèmes
                var tc = new Config { Theme = "foret" }; Themes.Apply(tc);
                check(((System.Windows.Media.SolidColorBrush)Ui.Accent).Color == Themes.Get("foret").Accent && ((System.Windows.Media.SolidColorBrush)Ui.Bg).Color == Themes.Get("foret").Bg, "Thème : les couleurs changent sur place");
                System.Windows.Media.Color themeBg, themeA, themeA2;
                Themes.Pick(new Config { ThemeBg = "#FFFFFF", ThemeAccent = "#FFFF00" }, out themeBg, out themeA, out themeA2);
                check(Themes.Light(themeBg) < 0.17 && Themes.Light(themeA) < 0.56, "Thème : une couleur trop claire est assombrie");
                check(Themes.All.All(x5 => Themes.Light(x5.Accent) < 0.56 && Themes.Light(x5.Bg) < 0.16) && Themes.Get("inconnu").Id == "", "Thèmes : tous lisibles, un inconnu donne celui d'origine");
                Themes.Apply(new Config());
                check(((System.Windows.Media.SolidColorBrush)Ui.Accent).Color == Ui.Rgb(0x6C, 0x72, 0xF7) && ((System.Windows.Media.SolidColorBrush)Ui.Hover).Color == Ui.Rgb(0x1E, 0x25, 0x33) && ((System.Windows.Media.SolidColorBrush)Ui.Panel).Color.A == 0x0D, "Thème : celui d'origine redonne exactement les couleurs d'avant");

                // ---------------- derniers ajouts : météo, pochette, actions
                var wf = RegieBoard.ParseForecast("{\"current\":{\"temperature_2m\":6.6,\"weather_code\":61},\"daily\":{\"time\":[\"2026-12-15\",\"2026-12-16\",\"2026-12-17\"],\"weather_code\":[61,3,null],\"temperature_2m_max\":[8.4,7,6],\"temperature_2m_min\":[-1.6,2,1]}}", "Lille");
                check(wf.Now == "7 °C" && wf.Sky.StartsWith("Pluie") && wf.Days.Count == 2 && wf.Days[0].Min == -2 && wf.Days[1].Day.Day == 16 && wf.City == "Lille", "Météo : plusieurs jours, un jour incomplet est ignoré");
                check(!MediaWatch.TakeCover("T\ta\tb\tc\tpas une image") && !MediaWatch.TakeCover(null) && MediaWatch.Cover(null) == null, "Pochette : une image abîmée est ignorée");
                check(MediaWatch.TakeCover("T\tSpotify.exe\tA\tB\tiVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==")
                    && MediaWatch.Cover(new MediaWatch.Session { App = "Spotify.exe", Artist = "A", Title = "B" }) != null && MediaWatch.Cover(new MediaWatch.Session { App = "Spotify.exe", Artist = "A", Title = "C" }) == null, "Pochette : celle du bon morceau");
                check(new[] { "lienclip", "veillesites", "analysepc", "page", "pagesuiv" }.All(x6 => Acts.Def(x6) != null) && Acts.Def("lienclip").Danger, "Actions : les nouvelles sont au catalogue, l'envoi d'un clip se confirme");

                // ---------------- pousser les voisins, tirer un bord
                var pu = Boards.Make("Essentiel");
                foreach (var z7 in pu.Where(x => x.W > 0 && Blocks.IsWidget(x.Id)).Skip(6).ToList()) pu.Remove(z7);
                string pu0 = Blocks.Text(pu);
                check(Blocks.Push(pu, "heure#1", 4, 4, 8, 6) && !Blocks.Broken(pu) && Blocks.Find(pu, "heure#1").X == 4 && Blocks.Text(pu) != pu0, "Pousser : les voisins s'écartent sans se chevaucher");
                string pu1 = Blocks.Text(pu);
                check(!Blocks.Push(pu, "heure#1", 0, 0, 24, 24) && Blocks.Text(pu) == pu1 && !Blocks.Push(pu, "heure#1", 20, 0, 8, 6), "Pousser : sans place pour les voisins, rien ne bouge");
                var eb = new RegieBoard(new Config { Layout = Boards.Make("Essentiel") }, true);
                check(eb.TestDrag("volgen#1", true, 2, 0, "g") && eb.LayoutText.Contains("volgen#1:2,9,10,4"), "Organiser : tirer le bord gauche (" + eb.LayoutText + ")");

                // ---------------- tableaux tout prêts
                check(Boards.All.All(x => { var m7 = Boards.Make(x.Name); var n7 = Blocks.Normalize(m7); return !Blocks.Broken(m7) && Blocks.Text(m7) == Blocks.Text(n7) && m7.Count(y => Blocks.IsWidget(y.Id)) >= (x.Text == null ? 6 : 3); }), "Tableaux tout prêts : rien ne se chevauche ni ne dépasse");
                check(Boards.All.All(x => new RegieBoard(new Config { Layout = Boards.Make(x.Name) }, true).WidgetFailures == 0), "Tableaux tout prêts : tous les widgets se construisent");

                // ---------------- partager une disposition
                var sh = Boards.Make("Jeu");
                check(Blocks.Text(Share.Import("tiens :\n" + Share.Export(sh) + "\nvoilà")) == Blocks.Text(Blocks.Normalize(sh)), "Partage : la disposition revient à l'identique");
                foreach (var z8 in sh.Where(x => Blocks.OnGrid(x.Id))) z8.Hidden = true;
                sh = Blocks.Normalize(sh);
                Action<string, string[]> put7 = (k7, o7) => { var b7 = Blocks.Add(sh, k7, null); for (int i7 = 0; i7 + 1 < o7.Length; i7 += 2) b7.Opt[o7[i7]] = o7[i7 + 1]; };
                put7(Widgets.Meteo, new[] { "ville", "SECRET", "jours", "3" }); put7(Widgets.Note, new[] { "note", "SECRET" }); put7(Widgets.Alarme, new[] { "h", "21:20", "nom", "SECRET" });
                put7(Widgets.Image, new[] { "img", "C:\\SECRET.png" }); put7(Widgets.Act, new[] { "a", "prog", "p", "C:\\SECRET.exe", "key", "Ctrl+SECRET" });
                put7(Widgets.Act, new[] { "a", "eteindre", "nom", "SECRET" }); put7(Widgets.Act, new[] { "a", "minuteur", "p", "20", "nom", "Soupe" });
                put7(Widgets.Act, new[] { "a", Acts.Chain, "steps", "prog\tC:\\SECRET.exe\t\t\neteindre\t\t\t\nshot\tSECRET\t\t" });
                put7(Widgets.Groupe, new[] { "titre", "Mon groupe", "items", Groups.Format(new List<BlockPlace> { new BlockPlace { Id = "act#z", W = 8, H = 8, Opt = new Dictionary<string, string> { { "a", "site" }, { "p", "https://SECRET" } } } }) });
                foreach (var z9 in sh.Where(x => Blocks.IsWidget(x.Id)).ToList()) Blocks.Show(sh, z9.Id);
                var sh2 = Share.Import(Share.Export(sh));
                string shj = json.Serialize(sh2);
                check(sh2.Count(x => Blocks.IsWidget(x.Id)) == 9 && !shj.Contains("SECRET") && shj.Contains("Mon groupe") && shj.Contains("Soupe"), "Partage : ni ville, ni note, ni fichier, ni raccourci, ni programme à lancer");
                check(sh2.Any(x => Widgets.Get(x, "steps").StartsWith("shot")) && !shj.Contains("21:20") && sh2.Any(x => Widgets.Get(x, "jours") == "3"), "Partage : les réglages sans danger restent");
                check(Share.Import(null) == null && Share.Import("bonjour") == null && Share.Import("REGIE1:abcd") == null && Share.Import("REGIE1:") == null, "Partage : un texte abîmé est refusé");
                var ms7 = new RegieBoard(new Config { Layout = Boards.Make("Discord") }, true);
                check(ms7.LayoutText.Contains("msgs#1") && ms7.WidgetFailures == 0 && !new Config().Welcomed, "Messages Discord en petit widget");

                // ---------------- plusieurs widgets à la fois
                var mm = Boards.Make("Essentiel"); Blocks.Remove(mm, "salon#1");
                check(Blocks.MoveMany(mm, new[] { "heure#1", "date#1" }, 0, 4) && Blocks.Find(mm, "heure#1").Y == 4 && Blocks.Find(mm, "date#1").Y == 10 && !Blocks.Broken(mm), "Plusieurs : ils bougent ensemble, les autres se poussent");
                check(!Blocks.MoveMany(mm, new[] { "heure#1", "date#1" }, -5, 0) && !Blocks.MoveMany(mm, new string[0], 1, 1), "Plusieurs : au bord, ils ne sortent pas");
                var mb = new RegieBoard(new Config { Layout = Boards.Make("Bureau") }, true);
                mb.ToggleEdit(); mb.PickOne("batteries#1"); mb.PickOne("veille#1");
                int mbN = mb.WidgetCount;
                check(mb.TestDrag("batteries#1", false, 8, 0) && mb.LayoutText.Contains("batteries#1:8,13,7,11") && mb.LayoutText.Contains("veille#1:15,13,9,11") && mb.WidgetCount == mbN, "Organiser : glisser un widget choisi emmène les autres (" + mb.LayoutText + ")");
                mb.HidePicked();
                check(mb.WidgetCount == mbN - 2 && !mb.LayoutText.Contains("veille"), "Organiser : enlever tous ceux qui sont choisis");

                // ---------------- tous les serveurs, images par seconde, note
                var sb7 = new RegieBoard(new Config(), true); sb7.TestRemove("streams");
                check(sb7.TestAddWidget(Widgets.SrvList, null) != null && sb7.TestAddWidget(Widgets.Mesure, new Dictionary<string, string> { { "m", "fps" } }) != null && sb7.WidgetFailures == 0, "Tous mes serveurs et images par seconde en petits widgets");
                var fr7 = new TraficApp.FrameSnapshot { Rates = new List<TraficApp.FrameRate> { new TraficApp.FrameRate { Pid = 5, Name = "RustClient", Fps = 143.6 }, new TraficApp.FrameRate { Pid = 9, Name = "brave", Fps = 60 } } };
                check(TraficApp.Frames.Pick(fr7, "rustclient", 9) == 143.6 && TraficApp.Frames.Pick(fr7, "cs2", 9) == 60 && TraficApp.Frames.Pick(fr7, null, 1) < 0 && TraficApp.Frames.Pick(null, "x", 1) < 0, "Images par seconde : celles du jeu suivi, sinon de la fenêtre au premier plan");
                check(!new TraficApp.Traffic.Prefs().Frames && TraficApp.EtwReader.IsFrame(new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9"), 42) && !TraficApp.EtwReader.IsFrame(new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9"), 43), "Images par seconde : éteintes d'origine, une image comptée une fois");
                string nd7 = Path.Combine(Path.GetTempPath(), "regie-note-" + Guid.NewGuid().ToString("N"));
                try
                {
                    NotesApp.Store.DirOverride = nd7; NotesApp.Store.Reset();
                    var np7 = NotesApp.Store.QuickPage();
                    string e1 = RegieBoard.AddToNote(np7.Id, "première ligne"), e2 = RegieBoard.AddToNote(np7.Id, "seconde ligne");
                    check(e1 == null && e2 == null && np7.Preview.Contains("première ligne") && np7.Preview.Contains("seconde ligne") && RegieBoard.AddToNote("inconnue", "x") != null, "Note : une ligne s'ajoute à la fin, sans effacer l'ancienne");
                }
                finally { NotesApp.Store.DirOverride = null; NotesApp.Store.Reset(); try { Directory.Delete(nd7, true); } catch { } }

                // ---------------- les dispositions en onglets
                var dBase = Boards.Make("Essentiel"); var dJeux = Boards.Make("Jeu");
                var dc = new Config { Layout = Blocks.Copy(dBase), DispoHidden = new List<string> { "Jeux" }, LayoutPresets = new List<LayoutPreset> { new LayoutPreset { Name = "LaBase", Blocks = Blocks.Copy(dBase) }, new LayoutPreset { Name = "Jeux", Blocks = Blocks.Copy(dJeux) } } };
                var dBtn = Blocks.Add(dc.Layout, Widgets.Act, new Dictionary<string, string> { { "a", "dispo" }, { "p", "Jeux" }, { "pn", "Jeux" } });
                dc.Layout.Remove(dBtn);
                var dBoard = new RegieBoard(dc, true);
                check(dc.Pages.Count == 1 && dc.Pages[0].Name == "Jeux" && Pages.Name(dc, "") == "LaBase" && Blocks.Text(dc.Pages[0].Blocks) == Blocks.Text(dJeux) && dc.DispoHidden[0] == dc.Pages[0].Id, "Onglets : les dispositions enregistrées sont reprises, sans doublon de celle affichée");
                check(dc.LayoutPresets.Count == 2 && !Pages.TakeOver(dc) && dc.Pages.Count == 1, "Onglets : reprises une seule fois, et les anciennes restent dans les réglages");
                string dj = dc.Pages[0].Id;
                check(Pages.Resolve(dc, "Jeux") == dj && Pages.Resolve(dc, "LaBase") == "" && Pages.Resolve(dc, "principale") == "" && Pages.Resolve(dc, dj) == dj && Pages.Resolve(dc, "rien") == null, "Onglets : les boutons d'avant trouvent la leur");
                dBoard.ToggleEdit(); dBoard.GoPage(dj);
                string baseBefore = Blocks.Text(dc.Layout);
                string added = dBoard.TestAddWidget(Widgets.Texte, null) ?? "";
                dBoard.GoPage(""); dBoard.GoPage(dj);
                check(dBoard.Editing && Blocks.Text(dc.Layout) == baseBefore && (added.Length == 0 || dBoard.LayoutText.Contains(added)), "Onglets : dans « Organiser », un changement reste dans l'onglet ouvert");
                dc.Layout.Add(dBtn);
                check(dBoard.RenamePage(dj, "  Soirée   jeux ") == null && Pages.Name(dc, dj) == "Soirée jeux" && dBtn.Opt["pn"] == "Soirée jeux" && Pages.Resolve(dc, "Jeux") == dj, "Onglets : renommer, et les boutons suivent");
                check(dBoard.RenamePage(dj, "labase") != null && dBoard.RenamePage(dj, " ") != null && Pages.Name(dc, dj) == "Soirée jeux", "Onglets : nom vide ou déjà pris refusé");
                string d3 = dBoard.AddPage(dJeux, "Soirée jeux"), d4 = dBoard.AddPage(null, null);
                check(Pages.Name(dc, d3) == "Soirée jeux 2" && dBoard.PageShown == d4 && Blocks.Placed(Pages.Load(dc, d4)).Count == 0, "Onglets : dupliquer ou partir de vide, puis l'ouvrir");
                dBoard.MoveTab(d4, dj);
                check(string.Join(",", Pages.Keys(dc, false)) == "," + d4 + "," + dj + "," + d3 && !Pages.Move(dc, "", dj), "Onglets : on les range, la principale reste en tête");
                Pages.AddGame(dc, d3, "*"); Pages.AddGame(dc, dj, "cs2");
                check(Pages.Auto(dc, new[] { "rust" }, true) == d3 && Pages.Auto(dc, new[] { "cs2" }, true) == dj && Pages.Auto(dc, new[] { "rust" }, false) == null, "Onglets : une disposition pour toute partie, sauf si le jeu a la sienne");
                dBoard.DeletePage(d3); dBoard.DeletePage("");
                check(Pages.Keys(dc, false).Count == 2 && Pages.Name(dc, "") == "Nouvelle" && Pages.Resolve(dc, d4) == "" && dBoard.PageShown == "", "Onglets : supprimer la première, la suivante prend sa place");
                dBoard.DeletePage("");
                check(Pages.Keys(dc, false).Count == 2, "Onglets : il en reste toujours une sans jeu");

                // ---------------- volumes en douceur, alertes, veille, rangement
                var t77 = new DateTime(2026, 1, 5, 12, 0, 0);   // un lundi
                var gl77 = new Glider(); gl77.Go("spotify", 1, 0.2, t77);
                double g1 = gl77.Step("spotify", 1, t77.AddMilliseconds(100)), g2 = gl77.Step("spotify", g1, t77.AddMilliseconds(250)), g3 = gl77.Step("spotify", g2, t77.AddMilliseconds(600));
                check(g1 < 1 && g2 < g1 && Math.Abs(g2 - 0.6) < 0.01 && g3 == 0.2 && !gl77.Busy, "Volumes en douceur : une demi-seconde pour arriver, pile au bon volume");
                gl77.Go("spotify", 1, 0, t77); gl77.Step("spotify", 1, t77.AddMilliseconds(100));
                check(gl77.Target("Spotify", 0.9) == 0 && gl77.Target("discord", 0.9) == 0.9 && gl77.Step("spotify", 0.4, t77.AddMilliseconds(200)) == -1 && !gl77.Busy, "Volumes en douceur : un volume bougé à la main gagne");

                var gt77 = new Auto.GameTurns();
                Func<string, double, string> turn77 = (exe, sec) => string.Join(" ", gt77.Update(exe, t77.AddSeconds(sec)).Select(x => x.Ev + ":" + x.Exe + (x.Only ? "*" : "")));
                string tr77 = turn77(null, 0) + turn77(null, 20) + turn77("RustClient", 22);
                check(tr77 == "" && turn77("RustClient", 24) == "jeu:RustClient" && turn77("cs2", 26) == "" && turn77("cs2", 28) == "finjeu:RustClient* jeu:cs2*" && turn77(null, 30) == "" && turn77(null, 46) == "finjeu:cs2", "Profil par jeu : début, passage d'un jeu à l'autre, fin");
                Func<string, string, BlockPlace> mix77 = (au77, ga77) => new BlockPlace { Id = "act#" + au77 + ga77, W = 2, H = 2, Opt = new Dictionary<string, string> { { "a", Mix.Id }, { "p", "jeu=60" }, { Auto.Key, au77 }, { Auto.Game, ga77 } } };
                var bd77 = new[] { new List<BlockPlace> { mix77("pjeu", "RustClient"), mix77("pjeu", "cs2"), mix77("pjeu", "") } };
                Func<string, string, bool, string> who77 = (ev, exe, only) => string.Join(",", RegieBoard.AutoPlaces(bd77, ev, exe, only).Select(x => Widgets.Get(x, Auto.Game)));
                check(who77("jeu", "RustClient", false) == ",RustClient" && who77("finjeu", "RustClient", false) == "RustClient," && who77("jeu", "cs2", true) == "cs2" && who77("jeu", "valheim", false) == "", "Profil par jeu : le réglage du jeu passe après le général, et se défait avant");
                check(RegieBoard.AutoPlaces(bd77, "jeu").Count == 3, "Profil par jeu : la Régie tourne en fond pour lui aussi");

                var hb77 = new BlockPlace { Id = "act#h", W = 2, H = 2, Opt = new Dictionary<string, string> { { "a", Mix.Id }, { "p", "spotify=20" }, { Auto.Key, "heure" }, { Auto.Hour, "23h" }, { Auto.Days, "12345" } } };
                var hc77 = new Config { Layout = new List<BlockPlace> { hb77 } }; var hl77 = new[] { hc77.Layout };
                var soir77 = t77.Date.AddHours(23);
                check(RegieBoard.AutoDue(hc77, hl77, soir77.AddMinutes(-1)).Count == 0 && RegieBoard.AutoDue(hc77, hl77, soir77.AddSeconds(5)).Count == 1 && RegieBoard.AutoDue(hc77, hl77, soir77.AddSeconds(20)).Count == 0 && RegieBoard.AutoDue(hc77, hl77, soir77.AddDays(1)).Count == 1, "Heure donnée : une fois par jour");
                check(RegieBoard.AutoDue(hc77, hl77, soir77.AddDays(5)).Count == 0 && RegieBoard.AutoDue(hc77, hl77, soir77.AddDays(7).AddMinutes(10)).Count == 0, "Heure donnée : pas le samedi, et pas en retard");
                check(Auto.Full(hb77, x => x) == "À 23:00, du lundi au vendredi" && Auto.Full(bd77[0][0], x => "Rust") == "Pendant une partie (Rust)" && Auto.DaysText("17") == "lundi, dimanche" && Auto.DayOk("", t77) && Auto.DayOk("7", t77.AddDays(6)), "Heure et jeu : dits en clair dans l'infobulle");
                check(Auto.Useful(Auto.Game, "pjeu") && !Auto.Useful(Auto.Game, "vocal") && Auto.Useful(Auto.Hour, "heure") && !Auto.Useful(Auto.Days, "jeu"), "Réglages montrés seulement quand ils servent");

                var ar77 = new Arrivals(); ar77.Entered(t77);
                check(!ar77.Say("1", t77.AddSeconds(1)) && ar77.Say("1", t77.AddSeconds(3)) && !ar77.Say("1", t77.AddSeconds(9)) && ar77.Say("2", t77.AddSeconds(9)) && ar77.Say("1", t77.AddSeconds(30)), "Arrivées : pas ceux déjà là, et sans répéter une connexion qui saute");
                var mt77 = new MicTalk(); int said77 = 0, noise77 = 0;
                for (int i = 0; i < 100; i++) if (mt77.Update(i % 12 == 0 ? 0.4 : 0.01, t77.AddSeconds(i / 10.0))) noise77++;       // des clics de clavier
                for (int i = 100; i < 400; i++) if (mt77.Update(i % 3 == 0 ? 0.02 : 0.25, t77.AddSeconds(i / 10.0))) said77++;       // une voix, trente secondes
                check(noise77 == 0 && said77 == 1, "Micro coupé : une voix prévient une seule fois, le clavier non (" + noise77 + ", " + said77 + ")");
                var hw77 = new HeatWatch();
                check(!hw77.Update(91, 85, t77) && hw77.Update(91, 85, t77.AddSeconds(11)) && !hw77.Update(92, 85, t77.AddSeconds(60)) && !hw77.Update(70, 85, t77.AddSeconds(70)) && !hw77.Update(90, 85, t77.AddSeconds(80)) && hw77.Update(90, 85, t77.AddSeconds(91)) && !new HeatWatch().Update(99, 0, t77), "Température : dix secondes au-dessus, une alerte, puis de nouveau après être redescendue");
                var bw77 = new BatteryWatch();
                check(!bw77.Update("c", 25, false, false, 20) && bw77.Update("c", 18, false, false, 20) && !bw77.Update("c", 17, false, false, 20) && !bw77.Update("c", 17, true, false, 20) && bw77.Update("c", 17, false, false, 20) && !bw77.Update("m", 5, false, true, 20) && !bw77.Update("m", -1, false, false, 20), "Batterie : une alerte, puis seulement après une recharge");
                var gr77 = new GameReport { Game = "Rust", Started = t77 };
                gr77.Add(t77.AddMinutes(1), t77.AddMinutes(1), 20, 70, 60, 0); gr77.Add(t77.AddMinutes(1), t77.AddMinutes(1), 900, 99, 60, 0); gr77.Add(t77.AddMinutes(84), t77.AddMinutes(84), 40, 78, 65, 2); gr77.Add(t77.AddMinutes(84), t77.AddMinutes(85), -1, 70, 60, 2);
                check(string.Join("|", gr77.Lines().Select(x => x.Key)) == "1 h 24|30 ms|78 °C|65 °C|2" && gr77.Worth && !new GameReport { Started = t77, Last = t77.AddMinutes(2) }.Worth, "Bilan de partie : durée, ping moyen, températures, lags (" + string.Join("|", gr77.Lines().Select(x => x.Key)) + ")");
                check(Rest.Wants(10, 600, true, false, false, false) && !Rest.Wants(10, 599, true, false, false, false) && !Rest.Wants(0, 9999, true, false, false, false) && !Rest.Wants(10, 600, false, false, false, false) && !Rest.Wants(10, 600, true, true, false, false) && !Rest.Wants(10, 600, true, false, true, false), "Veille : seulement sur l'écran 2, jamais en partie ni avec un stream");

                var red77 = new byte[400]; for (int i = 0; i < 400; i += 4) { bool r = i < 160; red77[i] = (byte)(r ? 20 : 60); red77[i + 1] = (byte)(r ? 30 : 60); red77[i + 2] = (byte)(r ? 120 : 60); red77[i + 3] = 255; }
                var cc77 = CoverColor.Of(red77); var gray77 = new byte[400]; for (int i = 0; i < 400; i++) gray77[i] = 128;
                check(cc77 != null && cc77.Value.R >= 188 && cc77.Value.G < 70 && CoverColor.Of(gray77) == null && CoverColor.Of(new byte[0]) == null, "Pochette : sa couleur vive, éclaircie ; rien pour une pochette grise");
                Color cb77, ca77, cd77; Themes.Cover = cc77;
                Themes.Pick(new Config { Theme = "ocean", MusicAccent = true }, out cb77, out ca77, out cd77); bool follows77 = ca77.R > 150;
                Themes.Pick(new Config { Theme = "ocean" }, out cb77, out ca77, out cd77); Themes.Cover = null;
                check(follows77 && ca77 == Themes.Get("ocean").Accent, "Pochette : suivie seulement si c'est choisi");

                Func<string, int, int, int, int, BlockPlace> at77 = (id, x, y, w, h) => new BlockPlace { Id = id, X = x, Y = y, W = w, H = h };
                var ta77 = new List<BlockPlace> { at77("heure#1", 2, 0, 4, 3), at77("heure#2", 5, 4, 3, 3), at77("heure#3", 3, 12, 2, 4) };
                var ids77 = new[] { "heure#1", "heure#2", "heure#3" };
                check(Tidy.Align(ta77, ids77, 'g') && ta77.All(b => b.X == 2) && !Tidy.Align(ta77, ids77, 'h') && Tidy.Space(ta77, ids77, false) && ta77[1].Y == 6 && ta77[2].Y == 12 && !Blocks.Broken(ta77), "Ranger : aligner, espacer, et rien ne bouge si ça se chevauche");
                check(Tidy.SameSize(ta77, ids77) && ta77.All(b => b.W == 4 && b.H == 3) && Tidy.Space(ta77, ids77, true) && ta77[1].Y == 3 && ta77[2].Y == 6, "Ranger : même taille, puis collés");
                var tf77 = new List<BlockPlace> { at77("heure#1", 0, 0, 12, 24), at77("heure#2", 14, 0, 10, 10), at77("heure#3", 14, 12, 10, 12) };
                int n77 = Tidy.Fill(tf77);
                check(n77 > 0 && !Blocks.Broken(tf77) && tf77.Sum(b => b.W * b.H) == Blocks.Cols * Blocks.Rows && Tidy.Fill(tf77) == 0, "Remplir les trous : tout le tableau est occupé, sans chevauchement");
                var tg77 = new List<BlockPlace> { at77("cadre#1", 0, 0, 10, 10), at77("heure#1", 2, 2, 4, 4), at77("heure#2", 14, 14, 4, 4) };
                Tidy.Fill(tg77);
                check(tg77[1].X == 0 && tg77[1].Y == 0 && tg77[1].W == 10 && tg77[1].H == 10 && tg77[2].W > 4, "Remplir les trous : un widget ne sort pas de son cadre");

                var ub77 = new RegieBoard(new Config { Layout = Boards.Make("Jeu") }, true);
                ub77.ToggleEdit(); ub77.UniformBoard(0);
                var un77 = new BlockPlace { Id = "heure#1", Opt = new Dictionary<string, string>() }; Look.Set(un77, "fond", "#1DB954"); Look.Set(un77, "lkforme", "etoile"); Look.Set(un77, "lktit", "Musique");
                Uniform.Put(un77, 2, "", "", "#C8324F");
                check(Look.Value(un77, "fond") == "#1DB954" && Look.Value(un77, "cadre") == "#C8324F" && Widgets.Get(un77, "lkforme") == "" && Widgets.Get(un77, "lktit") == "Musique" && ub77.WidgetFailures == 0, "Style commun : coins et cadre changent, la couleur et le titre restent");
                var kid77 = new BlockPlace { Id = "act#k", W = 4, H = 4, Opt = new Dictionary<string, string> { { "a", "micro" } } }; Look.Set(kid77, "fond", "#EF484B"); Look.Set(kid77, "cadre", "#5865F2");
                var grp77 = new BlockPlace { Id = Widgets.Groupe + "#1", Opt = new Dictionary<string, string> { { "items", Groups.Format(new List<BlockPlace> { kid77 }) } } };
                Uniform.Put(grp77, 0, "", "", "#C8324F");
                var kids77 = Groups.Parse(Widgets.Get(grp77, "items"));
                check(kids77.Count == 1 && Look.Value(kids77[0], "fond") == "#EF484B" && Look.Value(kids77[0], "cadre") == "0" && Widgets.Get(kids77[0], "a") == "micro", "Style commun : les boutons d'un groupe suivent aussi");
                var dc77 = new Config();
                // ---- records, limite, ping, parole, morceaux, copies, soir
                DateTime t78 = new DateTime(2026, 12, 16, 20, 0, 0);
                Func<int, double, double, double, RustDiagApp.GameSession> gs78 = (d, len, ms, heat) => new RustDiagApp.GameSession { Game = "Rust", Start = t78.AddDays(-d), End = t78.AddDays(-d).AddMinutes(len), HasNet = true, NetMs = ms, HasGpu = true, GpuTempMax = heat };
                var past78 = new List<RustDiagApp.GameSession> { gs78(3, 60, 40, 70), gs78(2, 120, 35, 75), gs78(1, 5, 10, 60) };
                var rec78 = GameRecords.Of(past78, "rust");
                check(rec78.Count == 3 && rec78.Long == 120 && rec78.Ping == 35 && rec78.Heat == 75, "Records : calculés par jeu, une partie trop courte ne compte pas pour le ping");
                var rp78 = new GameReport { Game = "Rust", Started = t78 };
                for (int i78 = 0; i78 < 200; i78++) rp78.Add(t78.AddMinutes(i78), t78.AddMinutes(i78), 30, 72, 0, 0);
                check(rec78.Beaten(rp78).Count == 2 && GameRecords.Of(past78.Take(2), "Rust").Beaten(rp78).Count == 0, "Records : battus annoncés, jamais avant trois parties");

                var pc78 = new Config(); var clk78 = new PlayClock();
                clk78.Tick(pc78, true, t78.AddMinutes(-30), t78); clk78.Tick(pc78, true, t78.AddMinutes(-30), t78.AddMinutes(2));
                bool count78 = Math.Abs(pc78.PlayMinutes - 32) < .01;
                new PlayClock().Tick(pc78, true, t78.AddMinutes(-30), t78.AddMinutes(3));
                check(count78 && Math.Abs(pc78.PlayMinutes - 33) < .01, "Temps joué : repris après un redémarrage sans compter deux fois");
                clk78.Tick(pc78, true, t78, t78.AddHours(2)); bool slept78 = pc78.PlayMinutes < 34;
                clk78.Tick(pc78, false, t78, t78.AddHours(8)); double late78 = pc78.PlayMinutes;
                clk78.Tick(pc78, false, t78, t78.AddHours(10));
                check(slept78 && late78 > 0 && pc78.PlayMinutes == 0, "Temps joué : la veille du PC ne compte pas, la journée change à 5 h");
                var lim78 = new Config { StopAt = "23:30", StopMorning = "22:00", StopNight = "01:00" };
                check(PlayClock.Stop(lim78, -1, t78) == t78.Date.AddHours(23.5) && PlayClock.Stop(lim78, 0, t78) == t78.Date.AddHours(22) && PlayClock.Stop(lim78, 1, t78) == t78.Date.AddHours(23.5) && PlayClock.Stop(lim78, 2, t78.AddHours(4.5)) == t78.Date.AddHours(25) && PlayClock.Stop(new Config(), 0, t78) == null, "Heure de fin : selon le poste, et après minuit c'est encore la même soirée");
                var po78 = new BlockPlace { Id = "poste#1", Opt = new Dictionary<string, string> { { "cette", "0" }, { "ref", "2026-12-14" } } };
                check(PlayClock.Tomorrow(po78, t78) == 0 && PlayClock.Tomorrow(po78, new DateTime(2026, 12, 18, 20, 0, 0)) == -1 && PlayClock.Tomorrow(po78, new DateTime(2026, 12, 20, 20, 0, 0)) == 1 && PlayClock.Tomorrow(null, t78) == -1, "Poste du lendemain : semaine, veille de week-end, dimanche soir");
                var gu78 = new PlayGuard();
                check(gu78.Check("a", 30) == 0 && gu78.Check("a", 15) == 1 && gu78.Check("a", 10) == 0 && gu78.Check("a", 0) == 2 && gu78.Check("a", -5) == 0 && gu78.Check("b", -5) == 2 && gu78.Check("b", 5) == 0, "Limite : une fois avant, une fois à la fin");

                Func<Func<int, double[]>, List<PingWatch.Fault>> ping78 = f78 =>
                {
                    var w78 = new PingWatch(); var l78 = new List<PingWatch.Fault>();
                    for (int i78 = 0; i78 < 80; i78++) { var v78 = i78 < 50 ? new double[] { 30, 0, 2, 0 } : f78(i78); var r78 = w78.Update(t78.AddSeconds(i78 * 2), v78[0], v78[1] > 0, v78[2], v78[3] > 0, t78.AddSeconds(i78 * 2)); if (r78 != PingWatch.Fault.None) l78.Add(r78); }
                    return l78;
                };
                check(ping78(x78 => new double[] { 34, 0, 2, 0 }).Count == 0 && ping78(x78 => new double[] { x78 % 10 == 0 ? 300 : 30, 0, 2, 0 }).Count == 0, "Ping : ni une variation normale ni un pic seul ne dérangent");
                check(ping78(x78 => new double[] { 180, 0, 2, 0 }).SequenceEqual(new[] { PingWatch.Fault.NetSlow }) && ping78(x78 => new double[] { 180, 0, 60, 0 }).SequenceEqual(new[] { PingWatch.Fault.BoxSlow })
                    && ping78(x78 => new double[] { 30, x78 % 2, 2, 0 }).SequenceEqual(new[] { PingWatch.Fault.NetLost }) && ping78(x78 => new double[] { 30, x78 % 2, 2, x78 % 2 }).SequenceEqual(new[] { PingWatch.Fault.BoxLost }), "Ping : la box ou plus loin, dit une seule fois");

                var tk78 = new TalkClock();
                tk78.Set("1", "Léa", true, t78); tk78.Set("1", "Léa", true, t78.AddSeconds(5)); tk78.Set("1", "Léa", false, t78.AddSeconds(10)); tk78.Set("2", "Max", true, t78); tk78.Quiet(t78.AddSeconds(4)); tk78.Set("3", "Kévin", false, t78);
                var tt78 = tk78.Top(t78.AddSeconds(60));
                check(tt78.Count == 2 && tt78[0].Key == "Léa" && tt78[0].Value == 10 && tt78[1].Value == 4, "Temps de parole : durées justes, arrêtées en quittant le salon");
                tk78.Set("1", "Léa", true, t78.AddHours(10)); check(tk78.Top(t78.AddHours(10)).Count == 0, "Temps de parole : repart de zéro le lendemain");

                var di78 = new Diary(); int songs78 = 0;
                for (int i78 = 0; i78 < 10; i78++) if (di78.Hear("A", "x", "Spotify.exe", true, t78.AddSeconds(i78 * 4))) songs78++;
                di78.Hear("B", "x", "Spotify.exe", true, t78.AddSeconds(40)); di78.Hear("C", "x", "Spotify.exe", true, t78.AddSeconds(44));
                for (int i78 = 0; i78 < 10; i78++) di78.Hear("C", "x", "Spotify.exe", false, t78.AddSeconds(48 + i78 * 4));
                check(songs78 == 1 && di78.Songs.Count == 1 && di78.Songs[0].Title == "A", "Morceaux : notés une fois après dix secondes, pas ceux qu'on passe ni en pause");
                for (int i78 = 0; i78 < 80; i78++) di78.Note("n" + i78, "", 1, t78);
                var dj78 = new System.Web.Script.Serialization.JavaScriptSerializer();
                var back78 = dj78.Deserialize<Diary>(dj78.Serialize(di78)).Clean();
                check(di78.Lines.Count == Diary.Max && di78.Lines[0].Title == "n79" && back78.Songs[0].At == di78.Songs[0].At && Diary.When(back78.Songs[0].At, t78.AddDays(1)).StartsWith("hier"), "Historique : soixante lignes au plus, relu tel quel");

                string cd78 = Path.Combine(Path.GetTempPath(), "regie-copies-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var cc78 = new Config { Layout = new List<BlockPlace> { new BlockPlace { Id = "heure#1", W = 4, H = 3 } }, Theme = "ocean", ClientId = "SECRET1", RefreshTokenEnc = "SECRET2" };
                    bool first78 = Copies.Daily(cd78, cc78, t78), same78 = Copies.Daily(cd78, cc78, t78.AddDays(1));
                    cc78.Layout.Add(new BlockPlace { Id = "date#1", W = 4, H = 3 }); cc78.Theme = "rubis";
                    bool next78 = Copies.Daily(cd78, cc78, t78.AddDays(1));
                    check(first78 && !same78 && next78 && Copies.Names(cd78).Count == 2 && !Directory.GetFiles(cd78).Any(x78 => File.ReadAllText(x78).Contains("SECRET")), "Copies du tableau : une par jour s'il a changé, sans rien de Discord");
                    Copies.Write(cd78, Copies.Before, cc78);
                    Copies.Read(cd78, "2026-12-16").Put(cc78);
                    check(cc78.Layout.Count == 1 && cc78.Theme == "ocean" && cc78.ClientId == "SECRET1" && Copies.Names(cd78)[0] == Copies.Before && Copies.Read(cd78, Copies.Before).Layout.Count == 2, "Copies du tableau : reprise, et l'actuel reste gardé");
                    for (int i78 = 2; i78 < 30; i78++) { cc78.ThemeCards = i78; Copies.Daily(cd78, cc78, t78.AddDays(i78)); }
                    check(Copies.Names(cd78).Count == 21 && Copies.Names(cd78)[1] == "2027-01-14", "Copies du tableau : vingt jours au plus");
                }
                finally { try { Directory.Delete(cd78, true); } catch { } }

                var nc78 = new Config { NightMode = 1 };
                check(NightTime.Is(nc78, t78.Date.AddHours(22)) && NightTime.Is(nc78, t78.Date.AddHours(3)) && !NightTime.Is(nc78, t78.Date.AddHours(12)) && NightTime.Is(new Config(), t78.Date.AddHours(20)) && !NightTime.Is(new Config(), t78.Date.AddHours(12)), "Le soir : heures fixes à cheval sur minuit, et coucher du soleil");
                var nt78 = new Config { Theme = "ocean", ThemeAccent = "#FF0000", NightThemeOn = true, NightTheme = "braise" };
                Color bg78, ac78, ad78; Themes.Night = true; Themes.Pick(nt78, out bg78, out ac78, out ad78); Themes.Night = false;
                check(ac78 == Themes.Get("braise").Accent && bg78 == Themes.Get("braise").Bg, "Thème du soir : il remplace tout, même une couleur précise");

                check(Wheel.Target(Mix.Id, "x") == "" && Wheel.Target("muteapp", "rust") == "app:rust" && Wheel.Target("muteapp", "") == null && Wheel.Target("lecture", "") == "spotify" && Wheel.Target("eteindre", "") == null && Wheel.Target("micro", "") == null, "Molette : le bon volume selon le bouton");
                var lp78 = new BlockPlace { Id = "act#1", W = 3, H = 3, Opt = new Dictionary<string, string> { { "a", "shot" }, { Acts.Long, "eteindre\t\t\t" } } };
                check(Widgets.Options(lp78).Any(x78 => x78.Key == Acts.Long) && !Share.Import(Share.Export(new List<BlockPlace> { lp78 })).Any(x78 => Widgets.Get(x78, Acts.Long).Length > 0) && Acts.Risky(Acts.Chain, Widgets.Get(lp78, Acts.Long)), "Appui long : réglable, confirmé s'il est risqué, jamais partagé");
                var no78 = new List<NotesApp.NotePage> { new NotesApp.NotePage { Kind = "note", Title = "Rusty" }, new NotesApp.NotePage { Kind = "board", Title = "Rust" }, new NotesApp.NotePage { Kind = "note", Title = "Rust : codes" }, new NotesApp.NotePage { Kind = "note", Title = "rust" } };
                check(RegieBoard.MemoFor(no78, "Rust") == no78[3] && RegieBoard.MemoFor(no78.Take(3), "Rust") == no78[2] && RegieBoard.MemoFor(no78.Take(2), "Rust") == null, "Aide-mémoire : la note du jeu, pas celle d'un nom voisin");
                var df78 = new Config();
                check(df78.PlayMax == 0 && df78.StopAt == "" && df78.Dim == 0 && df78.DimNight == -1 && !df78.NightThemeOn && !RegieBoard.NeedsBackground(df78) && RegieBoard.NeedsBackground(new Config { PlayMax = 3 }), "D'origine : pas de limite, pas d'assombrissement, pas de thème du soir");

                // ---- pile, moments, réactions, semaine, avant partie, messages, lanceur, arrêt de la musique, recherche
                check(Moments.Ok("", false, false, false, false) && Moments.Ok("jeu", true, false, false, false) && !Moments.Ok("jeu", false, true, true, true) && Moments.Ok("horsjeu", false, false, false, false) && Moments.Ok("vocal", false, true, false, false) && !Moments.Ok("musique", true, true, false, true) && Moments.Ok("soir", false, false, false, true), "Moments : chacun le sien");
                Func<string, string, BlockPlace> me79 = (k79, o79) => new BlockPlace { Id = k79 + "#1", W = 3, H = 3, Opt = o79.Split(';').Where(x79 => x79.Contains("=")).ToDictionary(x79 => x79.Split('=')[0], x79 => x79.Split('=')[1]) };
                check(Reactions.Level(me79("mesure", "m=ping"), 30) == 0 && Reactions.Level(me79("mesure", "m=ping"), 70) == 1 && Reactions.Level(me79("mesure", "m=ping;rea2=50"), 70) == 2 && Reactions.Level(me79("mesure", "m=ram"), 1.5) == 2 && Reactions.Level(me79("batteries", ""), 30) == 1 && Reactions.Level(me79("disque", "rea1=100,5"), 100) == 1 && Reactions.Level(me79("mesure", ""), -1) == -1 && Reactions.Level(me79("mesure", "m=ping;rea1=abc"), 70) == 1, "Couleur selon la valeur : limites choisies ou d'origine, dans le bon sens");

                DateTime mo79 = new DateTime(2026, 12, 14);
                check(WeekStats.MondayOf(new DateTime(2026, 12, 14, 3, 0, 0)) == mo79.AddDays(-7) && WeekStats.MondayOf(new DateTime(2026, 12, 14, 6, 0, 0)) == mo79 && WeekStats.MondayOf(new DateTime(2026, 12, 20, 23, 0, 0)) == mo79, "Semaine : du lundi 5 h au lundi 5 h");
                var ws79 = new List<RustDiagApp.GameSession> { gs78(0, 120, 30, 70), gs78(1, 60, 60, 80), gs78(7, 60, 90, 90) };
                ws79[1].Game = "CS2";
                var wk79 = WeekStats.Of(ws79, mo79);
                check(wk79.Total == 180 && wk79.Before == 60 && wk79.Games[0].Key == "Rust" && wk79.BestDay == t78.Date && Math.Round(wk79.Ping) == 40 && wk79.Heat == 80 && wk79.Compare() == "2 h de plus que la semaine d'avant" && WeekStats.Of(null, mo79).Compare() == "", "Bilan de la semaine : temps, comparaison, plus grosse journée");

                var eat79 = new List<Eater> { new Eater { Name = "Rust", Value = 60 }, new Eater { Name = "Brave", Value = 22 }, new Eater { Name = "Discord", Value = 3 }, new Eater { Name = "MyDashboard", Value = 30 } };
                var none79 = new List<KeyValuePair<string, double>> { new KeyValuePair<string, double>("C", 200) };
                check(PreGame.Lines(100000, eat79.Take(1), 8, null, none79, "Rust").Count == 0 && PreGame.Lines(-1, null, -1, null, null, null).Count == 0, "Avant partie : rien à dire quand tout va bien");
                var pl79 = PreGame.Lines(8400000, eat79, 1.5, new Eater { Name = "Brave", Value = 3 }, new List<KeyValuePair<string, double>> { new KeyValuePair<string, double>("C", 4) }, "Rust");
                check(pl79.Count == 4 && pl79[0].Contains("8,4 Mo") && pl79[1].StartsWith("Brave prend 22") && pl79[2].Contains("Brave en prend 3,0"), "Avant partie : téléchargement, programme, mémoire, disque");

                check(QuietChat.Shown("Léa, Kévin", "Lea (#général, Les potes)") && QuietChat.Shown("Léa", "Léa") && !QuietChat.Shown("Léa", "Léandre") && !QuietChat.Shown("", "Léa") && QuietChat.Summary(new[] { new KeptMessage { Title = "Max (#a)" }, new KeptMessage { Title = "Léa" }, new KeptMessage { Title = "Max" } }) == "Max 2, Léa 1", "Messages en jeu : seulement les personnes choisies, les autres résumés");

                var sl79 = new SleepTimer(); sl79.Go(t78.AddMinutes(30));
                bool far79 = sl79.Step(.8, t78) == -1; double v79 = .8, low79 = 1;
                for (int i79 = 0; i79 < 89; i79++) { double n79 = sl79.Step(v79, t78.AddMinutes(30).AddSeconds(-45 + i79 * .5)); if (n79 < 0) { low79 = -9; break; } v79 = n79; low79 = Math.Min(low79, n79); }
                check(far79 && low79 >= 0 && low79 < .01 && sl79.Start == .8 && sl79.Step(v79, t78.AddMinutes(30)) == -2, "Arrêt de la musique : descend en douceur, puis coupe, et garde le volume d'avant");
                sl79.Go(t78.AddSeconds(30)); sl79.Step(.5, t78);
                check(sl79.Step(.9, t78.AddSeconds(1)) == -3 && SleepTimer.Minutes("") == 30 && SleepTimer.Minutes("45 min") == 45 && SleepTimer.Minutes("99999") == 600, "Arrêt de la musique : la main gagne, durée comprise");

                string st79 = Path.Combine(Path.GetTempPath(), "regie-steam-" + Guid.NewGuid().ToString("N"));
                try
                {
                    string lib79 = Path.Combine(st79, "autre");
                    Directory.CreateDirectory(Path.Combine(st79, "steamapps")); Directory.CreateDirectory(Path.Combine(lib79, "steamapps"));
                    File.WriteAllText(Path.Combine(st79, "steamapps", "libraryfolders.vdf"), "\"libraryfolders\" { \"1\" { \"path\"\t\"" + lib79.Replace("\\", "\\\\") + "\" } }");
                    Action<string, string, string, string> man79 = (dir79, id79, n79, lp79) => File.WriteAllText(Path.Combine(dir79, "steamapps", "appmanifest_" + id79 + ".acf"), "\"AppState\"\n{\n\t\"appid\"\t\t\"" + id79 + "\"\n\t\"name\"\t\t\"" + n79 + "\"\n\t\"LastPlayed\"\t\t\"" + lp79 + "\"\n}");
                    man79(st79, "252490", "Rust", "5"); man79(lib79, "427520", "Factorio", "9"); man79(st79, "228980", "Steamworks Common Redistributables", "99"); man79(st79, "777", "Jamais lancé", "0");
                    var in79 = SteamGame.Installed(st79);
                    var li79 = LaunchItem.List(ws79, DateTime.MinValue, in79, new Dictionary<string, string> { { "cs2", "CS2" } }, new Dictionary<string, string> { { "cs2", @"C:\Jeux\cs2.exe" } }, 10);
                    check(in79.Count == 3 && li79.Count == 3 && li79[0].Target == "steam://rungameid/252490" && li79[1].Target == @"C:\Jeux\cs2.exe" && li79[2].Name == "Factorio", "Lanceur : les plus joués, puis les derniers de Steam, sans les outils");
                }
                finally { try { Directory.Delete(st79, true); } catch { } }

                var pb79 = new RegieBoard(new Config { Layout = Blocks.Normalize(null), Welcomed = true }, true);
                pb79.Measure(new System.Windows.Size(1600, 900)); pb79.Arrange(new System.Windows.Rect(0, 0, 1600, 900));
                foreach (var z79 in Blocks.All.ToList()) if (Blocks.OnGrid(z79)) pb79.TestRemove(z79);
                string pi79 = pb79.TestAddWidget(Widgets.Groupe, new Dictionary<string, string> { { "pile", "1" }, { "items", Groups.Format(Groups.Stack()) } });
                check(pi79 != null && pb79.TestPile(pi79, 0) == 1 && pb79.WidgetFailures == 0, "Pile : un seul widget montré à la fois");
                foreach (var k79 in new[] { Widgets.Lanceur, Widgets.Bilan }) pb79.TestAddWidget(k79, null);
                pb79.TestAddWidget(Widgets.Mesure, new Dictionary<string, string> { { "m", "gpuc" }, { "rea", "fond" }, { "lkfond", "rouge" } });
                check(pb79.WidgetFailures == 0 && pb79.WidgetCount == 4, "Lanceur, bilan et couleur selon la valeur : construits");
                check(pb79.TestFind("micro") > 0 && pb79.TestFind("ecran") > 2 && pb79.TestFind("luminosite") > 0 && pb79.TestFind("zzzz") == 0, "Recherche dans les réglages : sans accents, et vide si rien");
                var mp79 = new BlockPlace { Id = Widgets.Groupe + "#1", W = 8, H = 6, Opt = new Dictionary<string, string> { { "pile", "1" }, { "mom", "jeu" }, { "items", Groups.Format(Groups.Stack()) } } };
                var bk79 = Share.Import(Share.Export(new List<BlockPlace> { mp79 })).First(x79 => Blocks.KindOf(x79.Id) == Widgets.Groupe);
                check(Widgets.Get(bk79, "pile") == "1" && Widgets.Get(bk79, "mom") == "jeu" && Groups.Parse(Widgets.Get(bk79, "items")).Count == 3, "Pile et moment : partagés avec le tableau");
                var dn79 = new Config();
                check(!dn79.QuietChat && !dn79.GameAccent && dn79.GameCheck && dn79.WeekReport, "D'origine : tous les messages, couleurs du thème");

                // ---------------- galerie de tableaux tout prêts, thème d'une disposition
                string wrong80 = "";
                foreach (var d80 in Boards.All.Where(x => x.Text != null))
                    foreach (var b80 in Boards.Make(d80.Name).Where(x => !x.Hidden && Blocks.IsWidget(x.Id)))
                        foreach (var w80 in new[] { b80 }.Concat(Blocks.KindOf(b80.Id) == Widgets.Groupe ? Groups.Parse(Widgets.Get(b80, "items")) : new List<BlockPlace>()))
                        {
                            if (Blocks.KindOf(w80.Id) == Widgets.Act && Acts.Def(Widgets.Get(w80, "a")) == null) wrong80 += d80.Name + " bouton " + Widgets.Get(w80, "a") + " ; ";
                            var o80 = Widgets.Options(w80);
                            foreach (var kv80 in w80.Opt)
                            {
                                if (kv80.Key == "der" || kv80.Key == "items" || kv80.Key == "pile" || kv80.Key == "lkfondx" || kv80.Key == "lkcadrex" || kv80.Key == "coulx" || (kv80.Key == "a" && Blocks.KindOf(w80.Id) == Widgets.Act)) continue;
                                var f80 = o80.FirstOrDefault(x => x.Key == kv80.Key);
                                if (f80 == null) wrong80 += d80.Name + " " + w80.Id + " " + kv80.Key + " inconnu ; ";
                                else if (f80.Type == "choice" && f80.Choices != null && !f80.Choices.Any(x => x.Split('|')[0] == kv80.Value)) wrong80 += d80.Name + " " + w80.Id + " " + kv80.Key + "=" + kv80.Value + " ; ";
                            }
                        }
                check(wrong80.Length == 0, "Galerie : chaque réglage des tableaux existe (" + wrong80 + ")");
                check(Boards.All.Length >= 40 && Boards.All.Select(x => x.Name).Distinct().Count() == Boards.All.Length && Boards.All.All(x => Models.Families.Contains(x.Family) && x.Name.Length <= 24 && x.Tip.Length > 10 && Themes.Get(x.Theme).Id == x.Theme), "Galerie : noms uniques, familles et thèmes connus");
                check(Models.Families.All(f => Boards.All.Count(x => x.Family == f) >= 3), "Galerie : au moins trois tableaux par famille");
                var gb80 = new RegieBoard(new Config { Theme = "ocean", Layout = Boards.Make("Jeu") }, true);
                string mine80 = gb80.LayoutText; Color ocean80 = Themes.Get("ocean").Accent;
                Func<Color> now80 = () => ((System.Windows.Media.SolidColorBrush)Ui.Accent).Color;
                gb80.TakeBoard(Boards.All.First(x => x.Name == "Cockpit"), true, null);
                string page80 = gb80.PageShown;
                check(page80 != Pages.Main && gb80.LayoutText != mine80 && now80() == Themes.Get("braise").Accent, "Galerie : « Ajouter » ouvre un onglet avec ses couleurs");
                gb80.GoPage(Pages.Main);
                check(gb80.LayoutText == mine80 && now80() == ocean80, "Galerie : les autres dispositions gardent leur thème");
                gb80.TakeBoard(Boards.All.First(x => x.Name == "Terminal"), false, null);
                bool put80 = gb80.LayoutText != mine80 && now80() == Themes.Get("terminal").Accent;
                gb80.TestUndo(); bool undo80 = gb80.LayoutText == mine80 && now80() == ocean80;
                gb80.TestRedo(); bool redo80 = now80() == Themes.Get("terminal").Accent;
                check(put80 && undo80 && redo80, "Galerie : « Remplacer » puis « Annuler » remet le tableau et ses couleurs");
                gb80.DeletePage(Pages.Main);
                check(gb80.PageShown == Pages.Main && now80() == Themes.Get("braise").Accent, "Thème d'une disposition : il suit celle qui devient la principale");
                var cfg80 = new Config(); Pages.SetTheme(cfg80, Pages.Main, "or"); var js80 = new System.Web.Script.Serialization.JavaScriptSerializer();
                var rd80 = js80.Deserialize<Config>(js80.Serialize(cfg80)); Pages.SetTheme(cfg80, Pages.Main, null);
                check(Pages.ThemeOf(rd80, Pages.Main) == "or" && Pages.ThemeOf(cfg80, Pages.Main) == null && Pages.ThemeOf(new Config { PageThemes = null }, "x") == null, "Thème d'une disposition : enregistré, et enlevé sans trace");
                for (int i80 = 0; i80 < 20; i80++) gb80.TakeBoard(Boards.All[0], true, null);
                check(gb80.Dispositions80 == Pages.Max, "Galerie : seize dispositions de plus, pas davantage");
                Themes.Apply(new Config());

                // ---------------- présentations animées
                int n81 = 0; var bad81 = new List<string>();
                var all81 = Widgets.All.SelectMany(d81 => Widgets.Options(new BlockPlace { Id = d81.Kind + "#1" }).Where(x81 => x81.Key == Shows.Key(d81.Kind)).SelectMany(x81 => x81.Choices).Select(c81 => new[] { d81.Kind, c81.Split('|')[0] })).ToList();
                // plusieurs par tableau : un tableau par présentation prendrait des minutes ; seuls ceux d'un tableau en panne sont repris un par un
                Func<List<string[]>, int, int, bool> fine81 = (l81, w81, h81) =>
                {
                    int cols81 = 24 / w81, was81 = Face.Failed;
                    var bd81 = new RegieBoard(new Config { Layout = l81.Select((x81, i81) => new BlockPlace { Id = x81[0] + "#" + (i81 + 1), X = i81 % cols81 * w81, Y = i81 / cols81 * h81, W = w81, H = h81, Opt = RegieBoard.LookDemo(x81[0], x81[1]) }).ToList() }, true);
                    bd81.Measure(new System.Windows.Size(900, 700)); bd81.Arrange(new System.Windows.Rect(0, 0, 900, 700)); bd81.UpdateLayout();
                    n81 += l81.Count; if (l81.Count == 1 && Face.Failed > was81) log.Add("info : " + l81[0][0] + " " + l81[0][1] + " : " + Face.LastError); return bd81.WidgetFailures == 0 && bd81.WidgetCount == l81.Count && Face.Failed == was81;
                };
                Action<List<string[]>, int, int> hunt81 = null;   // en panne : on coupe en deux jusqu'au coupable
                hunt81 = (l81, w81, h81) =>
                {
                    if (fine81(l81, w81, h81)) return;
                    if (l81.Count == 1) { bad81.Add(l81[0][0] + ":" + l81[0][1] + " " + w81 + "x" + h81); return; }
                    hunt81(l81.Take(l81.Count / 2).ToList(), w81, h81); hunt81(l81.Skip(l81.Count / 2).ToList(), w81, h81);
                };
                foreach (var z81 in new[] { new[] { 2, 2 }, new[] { 8, 3 }, new[] { 4, 8 } })
                {
                    int per81 = 24 / z81[0] * (24 / z81[1]);
                    for (int s81 = 0; s81 < all81.Count; s81 += per81)
                    {
                        var part81 = all81.Skip(s81).Take(per81).ToList();
                        hunt81(part81, z81[0], z81[1]);
                    }
                }
                check(Shows.Count > 180 && n81 > 800 && bad81.Count == 0, "Présentations animées : " + Shows.Count + " nouvelles, " + n81 + " dessins sans panne" + (bad81.Count > 0 ? " sauf " + string.Join(", ", bad81.Distinct()) : ""));
                check(Shows.All().Select(x81 => x81[0] + x81[1]).Distinct().Count() == Shows.Count && Widgets.All.All(d81 => { var o81 = Widgets.Options(new BlockPlace { Id = d81.Kind + "#1" }).FirstOrDefault(x81 => x81.Key == Shows.Key(d81.Kind)); return o81 == null || o81.Choices.Select(c81 => c81.Split('|')[0]).Distinct().Count() == o81.Choices.Length; }), "Présentations : aucune en double");
                var dull81 = Widgets.All.Where(d81 => Shows.For(d81.Kind).Length == 0 && !Blocks.Decor(d81.Kind + "#1")).Select(d81 => d81.Title).ToList();
                log.Add("info : sans nouvelle présentation : " + string.Join(", ", dull81));
                int v81 = 0; foreach (var c81 in Look.Vie.Choices) foreach (var k81 in new[] { Widgets.Mesure, Widgets.Act, Widgets.Note })
                {
                    var o81 = RegieBoard.LookDemo(k81, ""); o81["lkvie"] = c81.Split('|')[0]; if (k81 == Widgets.Act) { o81["clic"] = "ecl"; o81["surv"] = "gro"; }
                    var bd81 = new RegieBoard(new Config { Layout = new List<BlockPlace> { new BlockPlace { Id = k81 + "#1", X = 0, Y = 0, W = 6, H = 5, Opt = o81 } } }, true);
                    bd81.Measure(new System.Windows.Size(900, 700)); bd81.Arrange(new System.Windows.Rect(0, 0, 900, 700)); bd81.UpdateLayout(); if (bd81.WidgetFailures > 0 || bd81.WidgetCount != 1) v81++;
                }
                check(v81 == 0 && Look.PartEffet.Contains("lkvie") && new Config().Motion == "", "Effets animés : chacun se dessine, et se copie avec l'apparence");

                // ---------------- un sous-menu a besoin d'un volet dans le style du menu : sans lui, cliquer dessus n'ouvre rien
                var theme82 = (System.Windows.ResourceDictionary)Program.LoadXaml("Theme.xaml");
                var fam82 = new System.Windows.Controls.MenuItem { Header = "Jeu", Style = (System.Windows.Style)theme82[typeof(System.Windows.Controls.MenuItem)] };
                fam82.Items.Add(new System.Windows.Controls.MenuItem { Header = "Cockpit" });
                fam82.ApplyTemplate();
                var pop82 = fam82.Template.FindName("PART_Popup", fam82) as System.Windows.Controls.Primitives.Popup;
                var bind82 = pop82 == null ? null : System.Windows.Data.BindingOperations.GetBinding(pop82, System.Windows.Controls.Primitives.Popup.IsOpenProperty);
                var panel82 = pop82 == null ? null : ((System.Windows.Controls.Border)pop82.Child).Child as System.Windows.Controls.Panel;
                check(bind82 != null && bind82.Path.Path == "IsSubmenuOpen" && panel82 != null && panel82.IsItemsHost, "Menus : un sous-menu a son volet et peut s'ouvrir");

                check(string.Join(",", Modules.CreateAll().Where(m83 => m83.HiddenByDefault).Select(m83 => m83.Id).OrderBy(x83 => x83)) == "garage,masque", "Première installation : la Régie est dans la barre, Masque et Garage sont à activer");

                // ---------------- partage : le nom et les couleurs voyagent, la lecture d'un message d'ami, l'ajout dans un nouvel onglet
                var sc83 = new Config { Theme = "rubis", Layout = Boards.Make("Cockpit"), MainPage = "LaBase" };
                string msg83 = Share.Message(Boards.Make("Cockpit"), "Soirée « Rust »", "rubis");
                var got83 = Share.Read("regarde :\r\n" + msg83 + "\r\nça te plaît ?");
                check(got83 != null && got83.Name == "Soirée « Rust »" && got83.Theme == "rubis" && Blocks.Text(got83.Blocks) == Blocks.Text(Share.Import(Share.Export(Boards.Make("Cockpit")))), "Partage : le message garde le nom, les couleurs et les widgets");
                var old83 = Share.Read(Share.Export(Boards.Make("Jeu"))); var bad83 = Share.Read(Share.Export(Boards.Make("Jeu")) + "\nREGIE-INFO:pasdubase64!");
                check(old83 != null && old83.Name == "" && old83.Theme == null && bad83 != null && bad83.Theme == null && Share.Read("bonjour") == null && Share.Read(Share.Message(Boards.Make("Jeu"), "x", "inconnu")).Theme == null, "Partage : un ancien code marche encore, un ajout abîmé est ignoré");
                check(Blocks.Text(Share.Import(msg83)) == Blocks.Text(got83.Blocks), "Partage : les versions d'avant lisent aussi le nouveau message");
                var sb83 = new RegieBoard(sc83, true);
                sb83.TakeShared(got83, true);
                check(sc83.Pages.Count == 1 && sc83.Pages[0].Name == "Soirée « Rust »" && sb83.PageShown == sc83.Pages[0].Id && Blocks.Text(sc83.Layout) == Blocks.Text(Boards.Make("Cockpit")) && sb83.WidgetFailures == 0, "Partage : une disposition reçue s'ouvre dans un nouvel onglet, sans toucher aux autres");
                check(Share.FileName("Jeu : n° 1 / ?") == "Jeu n° 1.regie" && Share.FileName("  ") == "Disposition.regie", "Partage : le nom du fichier est toujours permis par Windows");

                check(dc77.SmoothVolumes && !dc77.MicAlert && dc77.RestMinutes == 0 && !dc77.MusicAccent, "D'origine : micro jamais ouvert, pas de veille, couleurs du thème");
            }
            catch (Exception ex) { total++; log.Add("ÉCHEC exception : " + ex); }
            log.Add("");
            log.Add(ok + "/" + total);
            File.WriteAllLines(report, log, new UTF8Encoding(true));
        }
    }
}
