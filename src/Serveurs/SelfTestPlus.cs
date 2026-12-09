using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MyDashboard.ServeursApp
{
    /// <summary>Tests de la 0.5.2 : préréglages, lecture des fichiers, console, ménager le PC, compte à rebours, mises à jour des mods.</summary>
    public static partial class SelfTest
    {
        static void PlusTests(string root, Action<bool, string> check)
        {
            // ---------- lecture des fichiers
            string ini = "[ServerSettings]\r\n; commentaire\r\nXPMultiplier = 2.50\r\nbAllowFlyerCarryPvE=True\r\n[Autre]\r\nXPMultiplier=9\r\n";
            check(SettingsReader.IniGet(ini, "serversettings", "xpmultiplier") == "2.50" && SettingsReader.IniGet(ini, "Autre", "XPMultiplier") == "9" && SettingsReader.IniGet(ini, "Absente", "X") == null,
                "Lecture : .ini (section et clé sans casse, la bonne section)");
            var zg = Catalog.Get("zomboid");
            var sandbox = zg.SetFiles.FirstOrDefault(f => f.Format == "lua");
            if (sandbox != null)
            {
                string lua = "SandboxVars = {\r\n    Zombies = 2,\r\n    ZombieLore = {\r\n        Speed = 1,\r\n    },\r\n    ZombieConfig = {\r\n        PopulationMultiplier = 1.6,\r\n    },\r\n    MultiplierConfig = {\r\n        Global = 3.0,\r\n    },\r\n}\r\n";
                var got = SettingsReader.Read(sandbox, zg.Options.Where(o => o.File == sandbox.Id).ToList(), lua);
                Func<string, string> val = n => { var o = Presets.Find(zg, n); string v; return o != null && got.TryGetValue(o.Key, out v) ? v : null; };
                check(val("Zombies") == "2" && val("Speed") == "1" && val("PopulationMultiplier") == "1.6" && val("MultiplierConfig.Global") == "3", "Lecture : SandboxVars de Zomboid (tables imbriquées, 3.0 lu 3)");
            }
            var pg = Catalog.Get("palworld");
            var palF = pg.SetFiles.FirstOrDefault(f => f.Format == "pal");
            if (palF != null)
            {
                string pal = "[/Script/Pal.PalGameWorldSettings]\r\nOptionSettings=(Difficulty=None,CollectionDropRate=3.000000,bIsPvP=True,ServerDescription=\"Salut, toi\")\r\n";
                var got = SettingsReader.Read(palF, pg.Options.Where(o => o.File == palF.Id).ToList(), pal);
                var cd = Presets.Find(pg, "CollectionDropRate"); var pvp = Presets.Find(pg, "bIsPvP");
                check(cd != null && got[cd.Key] == "3" && pvp != null && got[pvp.Key] == "true", "Lecture : OptionSettings de Palworld (3.000000 lu 3, True lu oui)");
            }
            var badChoice = OptionDef.Choice("x", "X", "a", null, new[] { "a", "A" }, new[] { "b", "B" });
            var anyFile = new SetFile("t", "kv", "t.txt");
            check(SettingsReader.Normalize(badChoice, anyFile, "B") == "b" && SettingsReader.Normalize(badChoice, anyFile, "zzz") == null
                && SettingsReader.Normalize(OptionDef.Bool("b", "B", false, null), anyFile, "abc") == null, "Lecture : valeur inconnue ignorée (le défaut reste affiché)");

            // ---------- préréglages
            var bad = new List<string>(); int nPresets = 0;
            foreach (var g in Catalog.Visible)
                foreach (var p in Presets.For(g.Id))
                {
                    nPresets++;
                    foreach (var v in p.Values)
                    {
                        var o = Presets.Find(g, v[0]);
                        if (o == null) bad.Add(g.Id + "/" + p.Name + " : " + v[0] + " introuvable");
                        else if (o.Check(v[1]) != null) bad.Add(g.Id + "/" + p.Name + " : " + v[0] + "=" + v[1] + " refusé (" + o.Check(v[1]) + ")");
                    }
                    var vals = g.Options.ToDictionary(o => o.Key, o => o.Default);
                    if (Presets.Apply(g, p, vals) != p.Values.Length) bad.Add(g.Id + "/" + p.Name + " : pas tout posé");
                }
            check(bad.Count == 0 && nPresets >= 20, nPresets + " préréglages, chaque valeur trouvée et valide" + (bad.Count > 0 ? " — " + string.Join(" | ", bad.Take(6)) : ""));

            // copie d'un serveur à l'autre : pas les textes
            var ag = Catalog.Get("ark");
            var src = new ServerEntry { Id = "copie-src", Game = "ark", Dir = Path.Combine(root, "copie-src"), Options = new Dictionary<string, string> { { "XPMultiplier", "4" } } };
            var textOpt = ag.Options.FirstOrDefault(o => o.Kind == OptKind.Text);
            if (textOpt != null) src.Options[textOpt.Key] = "Texte de l'autre";
            var dst = ag.Options.ToDictionary(o => o.Key, o => o.Default);
            if (textOpt != null) dst[textOpt.Key] = "Le mien";
            int copied = Presets.CopyFrom(ag, src, dst);
            check(copied == 1 && dst["XPMultiplier"] == "4" && (textOpt == null || dst[textOpt.Key] == "Le mien"), "Copier depuis un autre serveur : réglages repris, textes gardés");

            // ---------- console
            var noCmd = Catalog.Visible.Where(g => g.Rcon != RconKind.None && Commands.For(g.Id).Length == 0).Select(g => g.Id).ToList();
            var badCmd = Catalog.Visible.SelectMany(g => Commands.For(g.Id).Where(c => string.IsNullOrWhiteSpace(c.Cmd) || string.IsNullOrWhiteSpace(c.Desc)).Select(c => g.Id + ":" + c.Cmd)).ToList();
            check(noCmd.Count == 0 && badCmd.Count == 0, "Console : commandes connues pour chaque jeu avec console (" + Catalog.Visible.Sum(g => Commands.For(g.Id).Length) + ")" + (noCmd.Count > 0 ? " — sans : " + string.Join(", ", noCmd) : "") + (badCmd.Count > 0 ? " — vides : " + string.Join(", ", badCmd) : ""));
            var ce = new ServerEntry { Id = "console-test", Game = "rust", CmdHistory = new List<string> { "say coucou", "status" } };
            var sg = Commands.Suggest(ce, "s", 6);
            var sg2 = Commands.Suggest(ce, "météo", 6);
            check(sg.Count == 6 && sg[0].Cmd == "status" && sg[1].Cmd == "say coucou" && Commands.Suggest(ce, "", 6).Count == 0, "Console : propositions (déjà tapées d'abord, puis connues)");
            check(Commands.Suggest(ce, "tempête", 6).Any(c => c.Cmd == "weather.load Storm") && Commands.Suggest(ce, "donner", 6).Any(c => c.Cmd.StartsWith("inventory.giveto")), "Console : recherche par mot (« tempête », « donner »)");
            for (int i = 0; i < 60; i++) Commands.Remember(ce, "cmd " + (i % 55));
            Commands.Remember(ce, "cmd 3");
            check(ce.CmdHistory.Count == 50 && ce.CmdHistory[49] == "cmd 3" && ce.CmdHistory.Count(x => x == "cmd 3") == 1, "Console : historique (50 au plus, sans doublon, la dernière en bas)");
            var giv = Commands.For("rust").First(c => c.Quick == "Donner…");
            check(giv.NeedsInput && !Commands.For("rust").First(c => c.Quick == "Sauvegarder").NeedsInput, "Console : les boutons à trous remplissent la case au lieu d'envoyer");

            // ---------- ménager le PC
            check(Care.Mask(0, 8) == 0xFF && Care.Mask(2, 8) == 0xFC && Care.Mask(4, 8) == 0xF0 && Care.Mask(8, 8) == 0xFF && Care.Mask(20, 8) == 0xFF, "Cœurs gardés : masque des cœurs (les premiers laissés libres, jamais zéro cœur)");
            check(Care.Plain("Arrêt « là » dans 5 minutes") == "Arret \"la\" dans 5 minutes", "Messages : accents enlevés pour la console du jeu");
            check(Care.Delay(300) == "5 minutes" && Care.Delay(60) == "1 minute" && Care.Delay(10) == "10 secondes", "Messages : durées écrites en clair");

            // compte à rebours (jeu sans console : rien n'est envoyé)
            var ve = new ServerEntry { Id = "care-test", Game = "valheim", Name = "Essai" };
            Care.Countdown(ve, 5, true, false, null);
            var cs = Care.Of(ve.Id);
            bool planned = cs.CountdownAt != null && Math.Abs((cs.CountdownAt.Value - DateTime.Now).TotalMinutes - 5) < 0.1 && cs.CountdownRestart;
            Care.Cancel(ve);
            check(planned && cs.CountdownAt == null && Servers.Rt(ve.Id).Message.Contains("annulé"), "Compte à rebours : prévu dans 5 minutes puis annulé");
            Care.Countdown(ve, 1, false, false, "essai");
            Care.Stopped(ve);
            check(Care.Of(ve.Id).CountdownAt == null, "Compte à rebours : oublié quand le serveur s'arrête");

            // réglages enregistrés avec le serveur
            var js = new System.Web.Script.Serialization.JavaScriptSerializer();
            var se = new ServerEntry { Id = "x", Game = "ark", Priority = "jeu", CoresLeft = 4, RamLimitGo = 12, ModsAuto = true, WarnBefore = new List<int> { 15, 5, 1 } };
            se.Announces.Add(new TimedMessage { Text = "Discord : …", Every = 30 });
            var se2 = js.Deserialize<ServerEntry>(js.Serialize(se));
            check(se2.Priority == "jeu" && se2.CoresLeft == 4 && se2.RamLimitGo == 12 && se2.ModsAuto && se2.WarnBefore.Count == 3 && se2.Announces.Count == 1 && se2.Announces[0].Every == 30, "Nouveaux réglages du serveur enregistrés et relus");
            var old = js.Deserialize<ServerEntry>("{\"Id\":\"y\",\"Game\":\"ark\"}");
            check(old.Priority == "normal" && old.CoresLeft == 0 && old.RamLimitGo == 0 && old.WarnBefore.SequenceEqual(new[] { 5, 1 }) && old.SayBackup && !old.ModsAuto, "Ancien serveur : valeurs par défaut (rien ne change pour lui)");

            // ---------- mises à jour des mods (sans réseau)
            check(ModUpdates.Newer("1.10.0", "1.9.9") && !ModUpdates.Newer("1.2.0", "1.2") && ModUpdates.Newer("2.0", "1.99.99") && !ModUpdates.Newer("1.0.0", "1.0.1") && !ModUpdates.Newer(null, "1.0"),
                "Mods : comparaison des versions (1.10 > 1.9, 1.2.0 = 1.2)");
            check(ModUpdates.UmodVersion("namespace Oxide.Plugins {\n [Info(\"Kits\", \"k1lly0u\", \"4.4.2\")]\n [Description(\"x\")] class Kits {}") == "4.4.2"
                && ModUpdates.UmodVersion("[Info( \"A b\" ,\"Moi\", 1.0 )]") == "1.0" && ModUpdates.UmodVersion("class X {}") == null, "Mods : version d'un plugin Oxide lue dans son code");

            string vdir = Path.Combine(root, "mods-maj");
            var me = new ServerEntry { Id = "mods-maj", Game = "valheim", Name = "Essai mods", Dir = vdir, BackupRoot = Path.Combine(root, "mods-maj-sauv") };
            string plug = Path.Combine(vdir, "BepInEx", "plugins", "Auteur-SuperMod");
            Directory.CreateDirectory(plug);
            File.WriteAllText(Path.Combine(plug, "SuperMod.dll"), "v1");
            File.WriteAllText(Path.Combine(plug, "manifest.json"), "{\"name\":\"SuperMod\",\"version_number\":\"1.0.0\"}");
            var upd = new List<ModUpdate> { new ModUpdate { Kind = "ts", Key = "Auteur-SuperMod", Display = "SuperMod", Have = "1.0.0", Latest = "1.1.0", Owner = "Auteur", Name = "SuperMod" } };
            string bk = ModUpdates.Backup(me, upd);
            // « mise à jour » simulée
            File.WriteAllText(Path.Combine(plug, "SuperMod.dll"), "v2");
            File.WriteAllText(Path.Combine(plug, "Nouveau.dll"), "v2");
            check(File.ReadAllText(Path.Combine(bk, "Auteur-SuperMod", "SuperMod.dll")) == "v1" && bk.StartsWith(ModUpdates.BackupRoot(me)), "Mods : ancienne version copiée avant la mise à jour");
            check(!ModUpdates.Rollback(me), "Mods : pas de retour en arrière sans mise à jour récente");
            ModUpdates.Remember(me, bk, upd);
            ModUpdates.Confirm(me);
            check(!ModUpdates.Rollback(me), "Mods : serveur en ligne après la mise à jour → la copie n'est plus utilisée");
            ModUpdates.Remember(me, bk, upd);
            bool rolled = ModUpdates.Rollback(me);
            check(rolled && File.ReadAllText(Path.Combine(plug, "SuperMod.dll")) == "v1" && !File.Exists(Path.Combine(plug, "Nouveau.dll")) && me.ModsBlocked.Contains("SuperMod|1.1.0"),
                "Mods : le serveur ne démarre plus → ancienne version remise, version écartée");
            for (int i = 0; i < 7; i++) { Directory.CreateDirectory(Path.Combine(ModUpdates.BackupRoot(me), "2020-01-0" + (i + 1) + "_00-00-00")); }
            ModUpdates.Backup(me, upd);
            check(Directory.GetDirectories(ModUpdates.BackupRoot(me)).Length == 5, "Mods : 5 copies gardées au plus");
            check(ModUpdates.Supported("valheim") && ModUpdates.Supported("rust") && !ModUpdates.Supported("ark"), "Mods : mise à jour proposée pour Valheim, V Rising et Rust");
        }
    }
}
