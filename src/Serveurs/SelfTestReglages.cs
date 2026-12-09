using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace MyDashboard.ServeursApp
{
    public static partial class SelfTest
    {
        /// <summary>Page Réglages : écriture dans chaque format + contrôle des listes de chaque jeu.</summary>
        static void SettingsTests(string root, Func<string, ServerEntry> S, Action<bool, string> check)
        {
            // ---------- formats
            string ini = "[ServerSettings]\r\nxpmultiplier=1.0\r\nOther=5\r\n\r\n[SessionSettings]\r\nSessionName=X\r\n";
            string r = Settings.IniWrite(ini, new[] { new[] { "ServerSettings", "XPMultiplier", "3" }, new[] { "ServerSettings", "NewKey", "True" }, new[] { "/script/shootergame.shootergamemode", "BabyMatureSpeedMultiplier", "10" } });
            check(r.Contains("XPMultiplier=3") && !r.Contains("xpmultiplier=1.0") && r.Contains("Other=5") && r.IndexOf("NewKey=True") < r.IndexOf("[SessionSettings]")
                && r.Contains("[/script/shootergame.shootergamemode]\r\nBabyMatureSpeedMultiplier=10") && r.Contains("SessionName=X"), "Réglages : .ini à sections (remplacé sans casse, ajouté dans la bonne section, section créée)");

            string lua = "SandboxVars = {\r\n    VERSION = 5,\r\n    Zombies = 4,\r\n    Speed = 9,\r\n    ZombieLore = {\r\n        -- vitesse\r\n        Speed = 2,\r\n        Strength = 2,\r\n    },\r\n    ZombieConfig = {\r\n        PopulationMultiplier = 1.0,\r\n    },\r\n}\r\n";
            var miss = new List<string>();
            r = Settings.LuaWrite(lua, new[] { new[] { "ZombieLore", "Speed", "1" }, new[] { "", "Zombies", "2" }, new[] { "ZombieConfig", "PopulationMultiplier", "2.5" }, new[] { "ZombieLore", "Inconnu", "3" } }, miss);
            check(r.Contains("        Speed = 1,") && r.Contains("    Speed = 9,") && r.Contains("    Zombies = 2,") && r.Contains("PopulationMultiplier = 2.5,") && r.Contains("-- vitesse")
                && miss.Count == 1 && miss[0] == "ZombieLore.Inconnu", "Réglages : SandboxVars de Zomboid (bonne table, clé absente signalée)");

            string json = "{\"name\":\"X\",\"gameSettings\":{\"playerHealthFactor\":1,\"enemyDamageFactor\":1.5},\"userGroups\":[{\"name\":\"Admin\"}]}";
            r = Settings.JsonWrite(json, new[] { new KeyValuePair<string, object>("gameSettings.playerHealthFactor", 2.0), new KeyValuePair<string, object>("a.b.c", true), new KeyValuePair<string, object>("gameSettings.enemyDamageFactor", 0.5) });
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(r);
            var gs = d["gameSettings"] as Dictionary<string, object>;
            check(Convert.ToInt32(gs["playerHealthFactor"]) == 2 && !r.Contains("2.0") && Math.Abs(Convert.ToDouble(gs["enemyDamageFactor"]) - 0.5) < 1e-9 && (bool)((d["a"] as Dictionary<string, object>)["b"] as Dictionary<string, object>)["c"]
                && (d["userGroups"] as System.Collections.ArrayList).Count == 1 && (string)d["name"] == "X", "Réglages : JSON par chemin (le reste gardé, entier gardé entier)");

            string cfg = "hostname \"X\"\r\nsv_cheats 0\r\n";
            r = Settings.CfgBlock(cfg, "mp_maxrounds 16\r\n");
            string r2 = Settings.CfgBlock(r, "mp_maxrounds 30\r\nsv_gravity 400\r\n");
            string r3 = Settings.CfgBlock(r2, "mp_maxrounds 30\r\nsv_gravity 400\r\n");
            check(r.Contains("mp_maxrounds 16") && r2.Contains("mp_maxrounds 30") && !r2.Contains("mp_maxrounds 16") && r2 == r3 && r2.StartsWith("hostname \"X\"\r\nsv_cheats 0")
                && r2.Split(new[] { Settings.BlockEnd }, StringSplitOptions.None).Length == 2, "Réglages : bloc .cfg remplacé à chaque démarrage, sans doublon");
            check(Settings.CfgBlock(r2, "").Trim() == cfg.Trim(), "Réglages : bloc .cfg retiré quand plus rien n'est réglé");

            // ---------- chaque jeu : liste propre, et tout écrire sans erreur
            check(SettingsData.Errors.Count == 0, "Listes de réglages chargées" + (SettingsData.Errors.Count > 0 ? " : " + string.Join(" | ", SettingsData.Errors) : ""));
            var js = new JavaScriptSerializer();
            int totalOpts = 0;
            foreach (var g in Catalog.Visible)
            {
                totalOpts += g.Options.Length;
                var probs = new List<string>();
                var keys = new HashSet<string>();
                foreach (var o in g.Options)
                {
                    if (!keys.Add(o.Key)) probs.Add("clé en double " + o.Key);
                    if (string.IsNullOrWhiteSpace(o.Group)) probs.Add(o.Key + " sans catégorie");
                    if (string.IsNullOrWhiteSpace(o.Label)) probs.Add(o.Key + " sans libellé");
                    if (o.File != null && !g.SetFiles.Any(f => f.Id == o.File)) probs.Add(o.Key + " : fichier " + o.File + " inconnu");
                    if (o.Kind == OptKind.Choice && (o.Choices == null || !o.Choices.Any(c => c[0] == o.Default))) probs.Add(o.Key + " : défaut absent des choix");
                    if (o.Kind == OptKind.Choice && o.Choices != null && o.Choices.Select(c => c[0]).Distinct().Count() != o.Choices.Length) probs.Add(o.Key + " : choix en double");
                    if (o.Check(o.Default) != null) probs.Add(o.Key + " : défaut refusé");
                    if (o.Kind == OptKind.Int && o.Min > o.Max) probs.Add(o.Key + " : bornes inversées");
                    if (o.Kind == OptKind.Number && o.DMin > o.DMax) probs.Add(o.Key + " : bornes inversées");
                    if (o.Arg != null && o.Kind != OptKind.Bool && o.Arg.IndexOf("{v}", StringComparison.Ordinal) < 0) probs.Add(o.Key + " : argument sans {v}");
                }
                check(probs.Count == 0, g.Name + " : " + g.Options.Length + " réglages en " + g.Options.Select(o => o.Group).Distinct().Count() + " catégories" + (probs.Count > 0 ? " — " + string.Join(", ", probs.Take(6)) : ""));
                if (g.SetFiles.Length == 0) continue;

                // tout changer (autre valeur que le défaut), puis écrire dans un dossier vide
                string dir = Path.Combine(root, "reglages-" + g.Id);
                Directory.CreateDirectory(dir);
                var e = new ServerEntry { Id = "reglages-" + g.Id, Game = g.Id, Name = "Essai", Dir = dir, Port = g.DefaultPort, RconPort = g.DefaultRcon, MaxPlayers = 4, Options = new Dictionary<string, string>() };
                foreach (var o in g.Options.Where(x => x.File != null))
                {
                    string v;
                    switch (o.Kind)
                    {
                        case OptKind.Bool: v = o.Default == "true" ? "false" : "true"; break;
                        case OptKind.Int: v = (o.Default == o.Max.ToString() ? o.Min : o.Max).ToString(); break;
                        case OptKind.Number: v = Settings.Fmt(Math.Abs(Convert.ToDouble(o.Default, System.Globalization.CultureInfo.InvariantCulture) - o.DMax) < 1e-9 ? o.DMin : o.DMax); break;
                        case OptKind.Choice: v = o.Choices.Select(c => c[0]).FirstOrDefault(c => c != o.Default) ?? o.Default; break;
                        default: v = "Essai é \"ok\""; break;
                    }
                    e.Options[o.Key] = v;
                }
                var problems = Settings.Apply(e).Where(p => !p.Contains("pas encore créé")).ToList();
                bool jsonOk = true;
                foreach (var f in g.SetFiles.Where(f => f.Format == "json"))
                {
                    string p = Path.Combine(dir, f.Path);
                    try { if (File.Exists(p)) js.Deserialize<Dictionary<string, object>>(File.ReadAllText(p)); } catch { jsonOk = false; }
                }
                string args = Settings.Args(e);
                bool argsOk = args.IndexOf("{v}", StringComparison.Ordinal) < 0;
                int written = g.SetFiles.Where(f => f.Format != "arg").Count(f => File.Exists(Path.Combine(dir, f.Path)));
                check(problems.Count == 0 && jsonOk && argsOk, g.Name + " : tous les réglages changés puis écrits (" + written + " fichier" + (written > 1 ? "s" : "") + (args.Length > 0 ? ", " + args.Trim().Split(' ').Count(a => a.StartsWith("-") || a.StartsWith("+")) + " arguments" : "") + ")"
                    + (problems.Count > 0 ? " — " + string.Join(" | ", problems) : "") + (jsonOk ? "" : " — JSON abîmé"));

                // relire les fichiers écrits : on doit retrouver chaque valeur
                var back = SettingsReader.ReadAll(e);
                var wrong = new List<string>(); int compared = 0;
                foreach (var o in g.Options.Where(x => x.File != null))
                {
                    var f = g.SetFiles.First(x => x.Id == o.File);
                    if (f.Format == "arg" || !File.Exists(Path.Combine(dir, f.Path))) continue;
                    compared++;
                    string want = e.Options[o.Key], got;
                    if (!back.TryGetValue(o.Key, out got)) { wrong.Add(o.Key + " absent"); continue; }
                    if (o.Kind == OptKind.Text) { if (got.Replace("\"", "") != want.Replace("\"", "")) wrong.Add(o.Key + " = " + got); continue; }
                    if (o.Kind == OptKind.Number) want = Settings.Fmt(Convert.ToDouble(want.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture));
                    if (got != want) wrong.Add(o.Key + " = " + got + " au lieu de " + want);
                }
                if (compared > 0)
                    check(wrong.Count == 0, g.Name + " : " + compared + " valeurs relues dans les fichiers" + (wrong.Count > 0 ? " — " + wrong.Count + " fausses : " + string.Join(", ", wrong.Take(6)) : ""));
            }
            check(totalOpts > 0, "Réglages au total : " + totalOpts);

            // ---------- les réglages déjà gérés par MyDashboard ne sont pas écrasés par une liste
            var managed = new Dictionary<string, string[]> {
                { "ark", new[] { "SessionName", "ServerPassword", "ServerAdminPassword", "RCONPort", "RCONEnabled", "MaxPlayers" } },
                { "zomboid", new[] { "PublicName", "Password", "MaxPlayers", "DefaultPort", "UDPPort", "RCONPort", "RCONPassword" } },
                { "palworld", new[] { "ServerName", "ServerPassword", "AdminPassword", "RCONPort", "PublicPort", "ServerPlayerMaxNum" } },
                { "7dtd", new[] { "ServerName", "ServerPassword", "ServerPort", "ServerMaxPlayerCount", "TelnetPassword", "TelnetPort", "UserDataFolder" } },
                { "minecraft", new[] { "server-port", "rcon.password", "rcon.port", "max-players", "level-name", "motd" } },
                { "vrising", new[] { "Name", "Password", "Port", "MaxConnectedUsers", "SaveName" } },
                { "enshrouded", new[] { "name", "password", "slotCount", "queryPort" } },
                { "factorio", new[] { "name", "game_password", "max_players" } },
                { "rust", new[] { "server.hostname", "server.port", "server.maxplayers", "rcon.password", "server.seed", "server.worldsize" } },
                { "cs2", new[] { "hostname", "sv_password", "rcon_password" } },
                { "gmod", new[] { "hostname", "sv_password", "rcon_password" } } };
            var clash = new List<string>();
            foreach (var kv in managed)
            {
                var g = Catalog.Get(kv.Key);
                foreach (var o in g.Options) if (o.File != null && kv.Value.Contains(o.Name ?? o.Key) && (o.Section == null || o.Section == "ServerSettings" || o.Section == "SessionSettings")) clash.Add(g.Id + ":" + o.Name);
            }
            check(clash.Count == 0, "Réglages gérés par MyDashboard (nom, mot de passe, ports…) absents des listes" + (clash.Count > 0 ? " : " + string.Join(", ", clash) : ""));
        }
    }
}
