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
                check(string.Join(",", Blocks.Column(l, 0).Select(b => b.Id)) == "vocal,partie,serveurs", "Colonne de gauche d'origine : vocal, partie, serveurs");
                check(string.Join(",", Blocks.Column(l, 1).Select(b => b.Id)) == "actions,volume,minuteur", "Colonne de droite d'origine : actions, volume, minuteur");
                check(Blocks.Shown(l, Blocks.Streams) && Blocks.Shown(l, Blocks.Alertes), "Streams et alertes affichés d'origine");

                var old = new List<BlockPlace> { new BlockPlace { Id = "volume", Col = 0 }, new BlockPlace { Id = "inconnu" }, new BlockPlace { Id = "volume", Col = 1 }, null, new BlockPlace { Id = "vocal", Col = 7, Hidden = true } };
                var n = Blocks.Normalize(old);
                check(n.Count == Blocks.All.Length && n.Count(b => b.Id == "volume") == 1 && !n.Any(b => b.Id == "inconnu"), "Réglages abîmés : doublon et bloc inconnu retirés, manquants ajoutés");
                check(Blocks.Find(n, "volume").Col == 0 && Blocks.Find(n, "vocal").Hidden && Blocks.Find(n, "vocal").Col == 0, "Réglages abîmés : les choix valides sont gardés, la colonne fausse corrigée");
                check(Blocks.Find(Blocks.Normalize(new List<BlockPlace> { new BlockPlace { Id = "partie", Big = true }, new BlockPlace { Id = "vocal", Big = true } }), "partie").Big == false, "« Grand » ignoré pour un bloc qui ne s'étire pas");

                l = Blocks.Normalize(null);
                check(Blocks.Move(l, "partie", -1) && string.Join(",", Blocks.Column(l, 0).Select(b => b.Id)) == "partie,vocal,serveurs", "Monter un bloc");
                check(!Blocks.Move(l, "partie", -1), "Monter le premier bloc : refusé");
                check(Blocks.Move(l, "partie", 1) && Blocks.Move(l, "partie", 1) && !Blocks.Move(l, "partie", 1) && Blocks.Column(l, 0).Last().Id == "partie", "Descendre jusqu'en bas, puis refusé");
                check(string.Join(",", Blocks.Column(l, 1).Select(b => b.Id)) == "actions,volume,minuteur", "Déplacer à gauche ne touche pas la colonne de droite");
                check(Blocks.SetCol(l, "partie", 1) && Blocks.Column(l, 1).Last().Id == "partie" && !Blocks.Column(l, 0).Any(b => b.Id == "partie"), "Changer de colonne : arrive en bas de l'autre");
                check(!Blocks.Move(l, "streams", 1) && !Blocks.SetCol(l, "alertes", 1), "Streams et alertes ne se déplacent pas");
                Blocks.Find(l, "vocal").Hidden = true;
                check(!Blocks.Column(l, 0).Any(b => b.Id == "vocal") && Blocks.Normalize(l).Count == Blocks.All.Length, "Un bloc caché sort de sa colonne mais reste dans les réglages");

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
                cfg.Layout = new List<BlockPlace> { new BlockPlace { Id = "volume", Col = 0 }, new BlockPlace { Id = "partie", Hidden = true } };
                var board = new RegieBoard(cfg, true);
                check(board.BlockCount == 6, "Tableau construit avec ses 6 blocs de colonne");
                check(board.LayoutText.StartsWith("volume,") && !board.LayoutText.Contains("partie"), "Tableau : la disposition enregistrée est respectée (" + board.LayoutText + ")");
                check(new RegieBoard(new Config(), true).LayoutText == "vocal,partie,serveurs | actions,volume,minuteur", "Tableau : disposition d'origine sans réglages");
                var json = new System.Web.Script.Serialization.JavaScriptSerializer();
                var back = json.Deserialize<Config>(json.Serialize(new Config { Layout = Blocks.Normalize(null), Presets = new List<VolPreset> { p } }));
                check(back.Layout.Count == Blocks.All.Length && back.Presets.Count == 1 && back.Presets[0].Apps.Count == 3 && back.Presets[0].Muted.Contains("spotify"), "Réglages : blocs et préréglages relus après enregistrement");
                var before = json.Deserialize<Config>("{\"ClientId\":\"x\",\"AutoWatch\":false}");
                check(before.Layout != null && before.Presets != null && !before.DebugVoice && Blocks.Normalize(before.Layout).Count == Blocks.All.Length, "Réglages d'une version d'avant : relus sans erreur, disposition d'origine");
            }
            catch (Exception ex) { total++; log.Add("ÉCHEC exception : " + ex); }
            log.Add("");
            log.Add(ok + "/" + total);
            File.WriteAllLines(report, log, new UTF8Encoding(true));
        }
    }
}
