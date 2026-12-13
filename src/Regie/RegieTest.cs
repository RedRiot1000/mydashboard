using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace MyDashboard.RegieApp
{
    /// <summary>--regie-test "rapport" : les règles de la Régie (blocs, préréglages, minuteur, rythme avec Discord) et la
    /// construction du tableau en mode démo. Rien n'est envoyé à Discord, aucun volume n'est changé, rien n'est enregistré.</summary>
    public static class RegieTest
    {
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
                check(Blocks.Text(l) == "vocal:0,0,3,4 partie:0,4,3,4 serveurs:0,8,3,4 streams:3,0,5,12 actions:8,0,4,3 volume:8,3,4,4 minuteur:8,7,4,3 musique:8,10,4,2", "Grille d'origine : " + Blocks.Text(l));
                check(!Blocks.Broken(l) && Blocks.Shown(l, Blocks.Streams) && Blocks.Shown(l, Blocks.Alertes) && !Blocks.Shown(l, Blocks.Messages), "Grille d'origine : rien ne se chevauche, streams et alertes affichés, messages cachés");

                var old = new List<BlockPlace> { new BlockPlace { Id = "volume", Col = 0 }, new BlockPlace { Id = "inconnu" }, new BlockPlace { Id = "volume", Col = 1 }, null, new BlockPlace { Id = "vocal", Col = 7, Hidden = true } };
                var n = Blocks.Normalize(old);
                check(n.Count == Blocks.All.Length && n.Count(b => b.Id == "volume") == 1 && !n.Any(b => b.Id == "inconnu"), "Réglages abîmés : doublon et bloc inconnu retirés, manquants ajoutés");
                check(Blocks.Find(n, "vocal").Hidden && !Blocks.Broken(n), "Réglages abîmés : un bloc caché le reste, rien ne se chevauche");

                // une disposition en colonnes (version d'avant) devient une grille, dans le même ordre
                var cols = new List<BlockPlace> { new BlockPlace { Id = "volume", Col = 0 }, new BlockPlace { Id = "partie", Col = 0 }, new BlockPlace { Id = "streams" }, new BlockPlace { Id = "vocal", Col = 1 } };
                foreach (var hid in new[] { "serveurs", "actions", "minuteur", "musique", "messages" }) cols.Add(new BlockPlace { Id = hid, Hidden = true });
                check(Blocks.Text(Blocks.Normalize(cols)) == "volume:0,0,3,6 partie:0,6,3,6 streams:3,0,5,12 vocal:8,0,4,12", "Ancienne disposition en colonnes reprise : " + Blocks.Text(Blocks.Normalize(cols)));
                var oneSide = new List<BlockPlace> { new BlockPlace { Id = "streams" } };
                foreach (var id in Blocks.All.Where(x => x != "streams" && x != "alertes")) oneSide.Add(new BlockPlace { Id = id, Col = 0 });
                var os = Blocks.Normalize(oneSide);
                check(!Blocks.Broken(os) && Blocks.Find(os, "streams").W == 9 && Blocks.Placed(os).Count >= 7, "Huit blocs dans une seule colonne d'avant : tous replacés sans chevauchement (" + Blocks.Placed(os).Count + " affichés)");
                check(Blocks.Text(Blocks.Normalize(Blocks.Normalize(cols))) == Blocks.Text(Blocks.Normalize(cols)), "Une disposition déjà en grille n'est plus touchée");

                // déplacer
                l = Blocks.Normalize(null);
                Blocks.Find(l, "serveurs").Hidden = true;
                check(Blocks.MoveTo(l, "partie", 0, 8) && Blocks.Find(l, "partie").Y == 8, "Déplacer un bloc vers une place libre");
                check(!Blocks.MoveTo(l, "partie", 0, 8), "Lâché à sa place : rien ne change");
                check(Blocks.MoveTo(l, "musique", 8, 0) && Blocks.Text(l).Contains("musique:8,0,4,3") && Blocks.Text(l).Contains("actions:8,10,4,2"), "Lâché sur un autre bloc : ils échangent place et taille");
                string before0 = Blocks.Text(l), hitId;
                check(!Blocks.MoveTo(l, "vocal", 6, 5) && Blocks.Text(l) == before0 && Blocks.DropKind(l, "vocal", 6, 5, out hitId) == 0, "Lâché à cheval sur plusieurs blocs : refusé");
                check(Blocks.DropKind(l, "partie", 0, 4, out hitId) == 1 && Blocks.DropKind(l, "partie", 3, 8, out hitId) == 2 && hitId == "streams", "Aperçu : place libre ou échange annoncé");
                var alone = Blocks.Normalize(null);
                foreach (var b in alone) b.Hidden = b.Id != "partie";
                check(Blocks.MoveTo(alone, "partie", 50, 50) && Blocks.Find(alone, "partie").X == 9 && Blocks.Find(alone, "partie").Y == 8 && Blocks.MoveTo(alone, "partie", -5, -5) && Blocks.Find(alone, "partie").X == 0, "Hors de la grille : ramené au bord");
                check(!Blocks.MoveTo(l, "alertes", 0, 0) && !Blocks.Resize(l, "alertes", 4, 4), "La bande des alertes ne se déplace pas");

                // redimensionner
                l = Blocks.Normalize(null);
                check(!Blocks.Resize(l, "vocal", 4, 4) && Blocks.Find(l, "vocal").W == 3, "Agrandir par-dessus un autre bloc : refusé");
                Blocks.Find(l, "streams").Hidden = true;
                check(Blocks.Resize(l, "vocal", 8, 4) && Blocks.Find(l, "vocal").W == 8, "Agrandir dans la place libre");
                check(Blocks.Resize(l, "vocal", 1, 1) && Blocks.Find(l, "vocal").W == 2 && Blocks.Find(l, "vocal").H == 2, "Deux cases au moins");
                check(!Blocks.Resize(l, "vocal", 99, 99) && !Blocks.Broken(l), "Agrandir au-delà de la grille : limité au bord, refusé si un bloc gêne");

                // afficher, cacher
                l = Blocks.Normalize(null);
                check(!Blocks.Show(l, "messages") && Blocks.Find(l, "messages").Hidden, "Afficher un bloc sans place libre : refusé, il reste caché");
                Blocks.Find(l, "serveurs").Hidden = true;
                check(Blocks.Show(l, "messages") && !Blocks.Broken(l) && Blocks.Text(l).Contains("messages:0,8,3,4"), "Afficher un bloc : il prend la place libre, rétréci s'il le faut (" + Blocks.Text(l) + ")");
                check(!Blocks.Show(l, "serveurs"), "Sa place d'avant est prise et il n'y en a pas d'autre : refusé");
                l = Blocks.Normalize(null);
                Blocks.Find(l, "vocal").Hidden = true;
                check(Blocks.Show(l, "vocal") && Blocks.Text(l).Contains("vocal:0,0,3,4"), "Un bloc caché puis réaffiché retrouve sa place");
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
                check(Blocks.Find(withOld, "messages").Hidden && Blocks.Find(withOld, "volume").Y < Blocks.Find(withOld, "vocal").Y && Blocks.Find(withOld, "musique").X == 8 && !Blocks.Broken(withOld), "Disposition d'une version d'avant : son ordre est gardé, les nouveaux blocs ajoutés");
                var gd = Blocks.GameDefault();
                check(Blocks.Text(gd) == "vocal:0,0,3,6 partie:0,6,3,6 streams:3,0,5,12 actions:8,0,4,3 volume:8,3,4,6 musique:8,9,4,3", "Grille « en jeu » d'origine : " + Blocks.Text(gd));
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
                check(dragBoard.TestDrag("partie", false, 0, 4) && dragBoard.LayoutText.Contains("partie:0,8,3,4"), "Organiser : glisser un bloc de 4 cases vers le bas le déplace (" + dragBoard.LayoutText + ")");
                check(dragBoard.TestDrag("partie", true, 0, -2) && dragBoard.LayoutText.Contains("partie:0,8,3,2"), "Organiser : tirer le coin change la taille");
                check(dragBoard.TestDrag("musique", false, 0, -10) && dragBoard.LayoutText.Contains("musique:8,0,4,3"), "Organiser : lâché sur un autre bloc, ils échangent");
                check(!dragBoard.TestDrag("vocal", true, 3, 0), "Organiser : agrandir par-dessus un voisin est refusé");
                // palette, dispositions, morceaux de blocs
                var pl = Blocks.Normalize(null);
                check(Blocks.FitAt(pl, "messages", 5, 5) == null, "Palette : pas de place sur un tableau plein");
                Blocks.Find(pl, "streams").Hidden = true;
                var spot = Blocks.FitAt(pl, "messages", 5, 5);
                check(spot != null && Blocks.PlaceAt(pl, "messages", spot[0], spot[1], spot[2], spot[3]) && Blocks.Shown(pl, "messages") && !Blocks.Broken(pl), "Palette : un widget glissé sur une place libre s'y pose (" + Blocks.Text(pl) + ")");
                check(!Blocks.PlaceAt(pl, "dispos", 0, 0, 3, 2) && !Blocks.Shown(pl, "dispos"), "Palette : lâché sur un bloc, refusé");
                var bare = Blocks.Normalize(null); foreach (var z in bare) z.Hidden = true;
                var corner = Blocks.FitAt(bare, "streams", 11, 11);
                check(corner != null && corner[0] + corner[2] <= Blocks.Cols && corner[1] + corner[3] <= Blocks.Rows, "Palette : dans un coin, le widget reste dans la grille");
                var lp = new List<LayoutPreset>();
                check(Layouts.Save(lp, "  Soirée   Rust ", pl) != null && lp[0].Name == "Soirée Rust" && Layouts.Save(lp, "", pl) == null, "Disposition enregistrée sous un nom propre ; nom vide refusé");
                check(Layouts.Save(lp, "soirée rust", Blocks.Normalize(null)) != null && lp.Count == 1 && !Blocks.Shown(lp[0].Blocks, "messages"), "Même nom : la disposition est remplacée");
                for (int i = 0; i < 20; i++) Layouts.Save(lp, "D" + i, pl);
                check(lp.Count == Layouts.Max, "Douze dispositions au plus");
                check(Layouts.Visible(lp, new List<string> { "D0" }).Count == Layouts.Max - 1 && Layouts.Visible(null, null).Count == 0, "Widget Dispositions : seulement celles qu'on lui laisse");
                check(Blocks.All.Where(Blocks.OnGrid).Count(x => Parts.For(x).Count > 0) == 8 && Parts.For("partie").Count == 9 && Parts.For("inconnu").Count == 0, "Chaque bloc a sa liste d'éléments à afficher ou cacher");
                check(Blocks.All.SelectMany(x => Parts.For(x)).Select(d => d.Key).Distinct().Count() == Blocks.All.SelectMany(x => Parts.For(x)).Count(), "Éléments de blocs : aucune clé en double");
                var partBoard = new RegieBoard(new Config { PartsOff = Blocks.All.SelectMany(x => Parts.For(x)).Select(d => d.Key).ToList(), ToastPlace = 3, ToastFrom = 2 }, true);
                check(partBoard.BlockCount == 10, "Tableau construit avec tous les éléments cachés et les notifications en haut à gauche");
                check(RegieBoard.ToastPlaces.Length == 6 && RegieBoard.ToastSides.Length == 5 && new Config().ToastPlace == 4, "Notifications : six places, cinq arrivées");
                check(board.LayoutText == Blocks.Text(custom) && board.LayoutText.Contains("vocal:0,4,3,4") && !board.LayoutText.Contains("partie"), "Tableau : la disposition enregistrée est respectée (" + board.LayoutText + ")");
                check(new RegieBoard(new Config(), true).LayoutText == Blocks.Text(Blocks.Normalize(null)), "Tableau : disposition d'origine sans réglages");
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
                var before = json.Deserialize<Config>("{\"ClientId\":\"x\",\"AutoWatch\":false}");
                check(before.PartsOff != null && before.LayoutPresets != null && before.DispoHidden != null && before.ToastPlace == 4 && before.Layout != null && before.Presets != null && before.Timers != null && before.LayoutGame != null && before.NoFocus && before.TimerInsist && before.TimerSound == 0 && before.UserVolumes != null && !before.AutoLayout && !before.DebugVoice && Blocks.Normalize(before.Layout).Count == Blocks.All.Length, "Réglages d'une version d'avant : relus sans erreur, disposition d'origine");
            }
            catch (Exception ex) { total++; log.Add("ÉCHEC exception : " + ex); }
            log.Add("");
            log.Add(ok + "/" + total);
            File.WriteAllLines(report, log, new UTF8Encoding(true));
        }
    }
}
