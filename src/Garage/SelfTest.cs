using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace MyDashboard.GarageApp
{
    /// Scénario complet sur un faux dossier de jeu (jamais le vrai) : --selftest rapport.txt --game <faux> --data <faux>
    public static class SelfTest
    {
        static StringBuilder log = new StringBuilder();
        static int fails;

        static void Check(bool ok, string what)
        {
            log.AppendLine((ok ? "OK    " : "ECHEC ") + what);
            if (!ok) fails++;
        }

        static void W(string root, string rel, string content)
        {
            var p = Path.Combine(root, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllText(p, content);
        }

        /// Lecture seule : liste ce que Garage verrait dans le vrai jeu, sans rien toucher.
        public static int Scan(Library lib, string report)
        {
            var sb = new StringBuilder("Jeu : " + lib.GameDir + Environment.NewLine + Environment.NewLine);
            var un = lib.Unmanaged();
            var groups = Library.SuggestGroups(un);
            foreach (var g in un.GroupBy(f => groups[f]).OrderBy(x => x.Key))
            {
                var m = new Mod { Files = g.ToList(), Active = true };
                lib.Describe(m);
                sb.AppendLine("[" + g.Key + "]  " + m.Kind + "  fournit=" + string.Join(",", m.Provides) + "  besoin=" + string.Join(",", m.Requires) + "  " + m.Size / 1024 + " Ko");
                foreach (var f in g.Take(12)) sb.AppendLine("    " + f);
                if (g.Count() > 12) sb.AppendLine("    … +" + (g.Count() - 12));
            }
            sb.AppendLine();
            sb.AppendLine("Bloquants en ligne : " + string.Join(", ", Game.OnlineBlockers(lib.GameDir)));
            CheckRealArchives(lib, sb);
            File.WriteAllText(report, sb.ToString(), Encoding.UTF8);
            return 0;
        }

        public static int Run(Library lib, string report)
        {
            var g = lib.GameDir;
            try
            {
                if (g == null || !g.Contains("test")) throw new Exception("--game doit pointer vers un faux dossier de test");
                if (Directory.Exists(g)) Directory.Delete(g, true);
                if (Directory.Exists(Store.Dir) && Store.Dir.Contains("test")) { Directory.Delete(Store.Dir, true); Directory.CreateDirectory(Store.Dir); }
                lib.D.Mods.Clear(); lib.D.Presets.Clear(); lib.D.Session = null; lib.D.Bases.Clear();

                // jeu d'origine
                foreach (var f in new[] { "GTA5.exe", "PlayGTAV.exe", "x64a.rpf", "common.rpf", "commandline.txt", @"update\update.rpf", @"update\x64\dlcpacks\mp2023_01\dlc.rpf", @"x64\audio\sfx\a.rpf", @"BattlEye\BEClient.dll" })
                    W(g, f, "vanilla " + f);
                // mods posés à la main
                W(g, "ScriptHookV.dll", "shv");
                W(g, "dinput8.dll", "asi loader");
                W(g, "ScriptHookVDotNet.asi", "imports ScriptHookV.dll");
                W(g, "ScriptHookVDotNet3.dll", "shvdn3");
                W(g, "Menyoo.asi", "xx ScriptHookV.dll xx");
                W(g, @"menyooStuff\Outfit\a.xml", "<a/>");
                W(g, "menyooLog.txt", "log");
                W(g, "OpenIV.asi", "oiv");
                W(g, @"scripts\EF_Mod.dll", "ref ScriptHookVDotNet3 LemonUI");
                W(g, @"scripts\EF_Config.ini", "cfg");
                W(g, @"scripts\LemonUI.SHVDN3.dll", "lemon ScriptHookVDotNet3");
                MakeRpf(Path.Combine(g, @"mods\update\update.rpf"), new Dictionary<string, byte[]>
                {
                    { @"common\data\dlclist.xml", Encoding.UTF8.GetBytes(DlcList) },
                    { @"common\data\carcols.meta", Encoding.UTF8.GetBytes("<carcols>ORIGINE</carcols>") },
                    { @"common\data\test.txt", Encoding.UTF8.GetBytes("ligne A\r\nligne B\r\n") },
                    { @"common\data\todelete.txt", Encoding.UTF8.GetBytes("à supprimer") },
                    { @"x64\textures\vanilla.ytd", FakeResource(3000) },
                });
                MakeNested(Path.Combine(g, @"mods\update\update.rpf"), @"x64\levels\vehicles.rpf", new Dictionary<string, byte[]> { { "adder.yft", FakeResource(500) } });
                W(g, @"update\x64\dlcpacks\addoncar\dlc.rpf", "addon");
                W(g, "args.txt", "-nobattleye -noBE");
                W(g, "trainerv.ini", "MES REGLAGES");

                var un = lib.Unmanaged();
                Check(un.Count == 15, "15 fichiers non rangés détectés (trouvé " + un.Count + ") : " + string.Join(", ", un));
                Check(!un.Any(f => f.StartsWith("update\\update", StringComparison.OrdinalIgnoreCase) || f.Contains("mp2023")), "fichiers d'origine ignorés");
                Check(Game.OnlineBlockers(g).Contains("args.txt"), "args.txt -nobattleye repéré");

                var groups = Library.SuggestGroups(un);
                Check(groups["menyooLog.txt"] == "Menyoo" && groups[@"menyooStuff\Outfit\a.xml"] == "Menyoo", "Menyoo regroupé (asi + dossier + log)");
                Check(groups["dinput8.dll"] == groups["ScriptHookV.dll"], "ScriptHookV + ASI loader ensemble");
                Check(groups[@"scripts\EF_Config.ini"] == groups[@"scripts\EF_Mod.dll"], "script EF regroupé");
                Check(groups[@"scripts\LemonUI.SHVDN3.dll"] == "LemonUI", "LemonUI reconnu");
                log.AppendLine("      groupes : " + string.Join(" | ", groups.Values.Distinct()));

                // le trainerv.ini sera géré à part (test d'écrasement plus bas)
                var adopt = un.Where(f => f != "trainerv.ini").GroupBy(f => groups[f]).ToDictionary(x => x.Key, x => x.ToList());
                lib.Adopt(adopt);
                Check(lib.Unmanaged().SequenceEqual(new[] { "trainerv.ini" }), "après rangement il ne reste que trainerv.ini");
                var menyoo = lib.D.Mods.First(m => m.Name == "Menyoo");
                var ef = lib.D.Mods.First(m => m.Files.Contains(@"scripts\EF_Mod.dll"));
                var shv = lib.D.Mods.First(m => m.Provides.Contains("shv"));
                var shvdn = lib.D.Mods.First(m => m.Provides.Contains("shvdn"));
                Check(menyoo.Requires.Contains("shv") && menyoo.Requires.Contains("asi") && menyoo.Kind == "ASI", "Menyoo nécessite SHV + ASI loader");
                Check(ef.Requires.Contains("shvdn") && ef.Requires.Contains("lemonui") && ef.Kind == "Script", "EF nécessite SHVDN + LemonUI");
                Check(shv.Kind == "Base" && shv.Provides.Contains("asi"), "SHV = outil de base (shv + asi)");
                Check(shvdn.Requires.Contains("shv"), "SHVDN nécessite SHV");

                // désactiver Menyoo (+ un fichier créé par le mod pendant le jeu)
                W(g, "menyooCrash.log", "crash");
                var all = lib.ActiveMods.Select(m => m.Id).ToList();
                lib.ApplySet(all.Where(i => i != menyoo.Id).ToList(), false);
                Check(!File.Exists(Path.Combine(g, "Menyoo.asi")) && !Directory.Exists(Path.Combine(g, "menyooStuff")), "Menyoo retiré du jeu (dossier vide supprimé)");
                Check(File.Exists(Path.Combine(Store.ModStore(menyoo.Id), @"menyooStuff\Outfit\a.xml")), "Menyoo rangé dans la bibliothèque");
                Check(!File.Exists(Path.Combine(g, "menyooCrash.log")) && menyoo.Files.Contains("menyooCrash.log"), "log créé pendant le jeu récupéré avec Menyoo");
                Check(Directory.Exists(Path.Combine(g, "scripts")), "dossier scripts gardé");

                // dépendances : retirer SHV doit signaler ses dépendants
                var deps = lib.Dependants(shv, lib.ActiveMods.Where(m => m.Id != shv.Id).Select(m => m.Id).ToList());
                Check(deps.Any(d => d.Id == shvdn.Id), "retirer SHV signale ScriptHookVDotNet");

                // tout couper, puis réactiver Menyoo seul : ses dépendances suivent
                lib.ApplySet(new string[0], false);
                Check(lib.Unmanaged().SequenceEqual(new[] { "trainerv.ini" }) && Game.NonVanillaFiles(g).Count == 1, "jeu propre (hors trainerv.ini)");
                Check(File.ReadAllText(Path.Combine(g, @"update\update.rpf")) == "vanilla update\\update.rpf", "fichiers d'origine intacts");
                var plan = lib.ApplySet(new[] { menyoo.Id }, true);
                Check(menyoo.Active && shv.Active && !ef.Active && !shvdn.Active, "Menyoo réactivé avec SHV + ASI loader automatiquement");
                Check(File.ReadAllText(Path.Combine(g, "Menyoo.asi")) == "xx ScriptHookV.dll xx", "contenu de Menyoo.asi intact après aller-retour");

                // preset + partie temporaire en ligne
                lib.ApplySet(all, true);
                var before = Game.NonVanillaFiles(g).OrderBy(x => x).ToList();
                lib.StartSession(new string[0], "GTA Online", false);
                Check(lib.SessionRunning && Game.NonVanillaFiles(g).SequenceEqual(new[] { "trainerv.ini" }), "session en ligne : jeu propre");
                lib.EndSession();
                var after = Game.NonVanillaFiles(g).OrderBy(x => x).ToList();
                Check(!lib.SessionRunning && before.SequenceEqual(after), "fin de session : exactement les mêmes fichiers reviennent (" + after.Count + ")");

                // import d'une archive
                var tmp = Path.Combine(Store.Dir, "zipsrc");
                W(tmp, @"MyMod v1.2\Grand Theft Auto V\scripts\MyMod.dll", "uses ScriptHookVDotNet3");
                W(tmp, @"MyMod v1.2\Grand Theft Auto V\scripts\MyMod\config.json", "{}");
                W(tmp, @"MyMod v1.2\Grand Theft Auto V\scripts\LemonUI.SHVDN3.dll", "lemon ScriptHookVDotNet3");
                W(tmp, @"MyMod v1.2\README.txt", "lisez");
                W(tmp, @"MyMod v1.2\screenshot.png", "png");
                var zip = Path.Combine(Store.Dir, "MyMod_v1.2.zip");
                ZipFile.CreateFromDirectory(tmp, zip);
                var r = Importer.Open(new[] { zip });
                var inc = r.Items.Where(i => i.Include).Select(i => i.Target).OrderBy(x => x).ToList();
                Check(inc.SequenceEqual(new[] { @"scripts\LemonUI.SHVDN3.dll", @"scripts\MyMod.dll", @"scripts\MyMod\config.json" }), "import : destinations devinées (" + string.Join(", ", inc) + ")");
                Check(r.Items.Any(i => i.Shown.EndsWith("README.txt") && !i.Include), "import : readme ignoré");
                Check(r.Name == "MyMod v1.2", "nom proposé : " + r.Name);
                var sel = r.Items.Where(i => i.Include && !i.Target.Contains("LemonUI")).Select(i => new KeyValuePair<string, string>(i.Source, i.Target)).ToList();
                var my = lib.AddFromFiles("MyMod", sel, "");
                Importer.Cleanup(r);
                Check(!my.Active && my.Requires.Contains("shvdn") && File.Exists(Path.Combine(Store.ModStore(my.Id), @"scripts\MyMod\config.json")), "mod importé rangé, inactif, dépendance SHVDN vue");
                var p2 = lib.PlanSet(lib.ActiveMods.Select(m => m.Id).Concat(new[] { my.Id }), true);
                Check(p2.Missing.Count == 0 && p2.Conflicts.Count == 0, "activation de MyMod : rien ne manque");

                // conflit : un 2e mod qui pose le même fichier
                W(tmp, @"other\scripts\MyMod.dll", "autre version ScriptHookVDotNet3");
                var my2 = lib.AddFromFiles("MyMod (autre)", new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(Path.Combine(tmp, @"other\scripts\MyMod.dll"), @"scripts\MyMod.dll") }, "");
                var p3 = lib.PlanSet(new[] { my.Id, my2.Id }, true);
                Check(p3.Conflicts.Count == 1, "conflit détecté entre deux mods");
                Check(lib.Clashing(my2, new[] { my.Id }).Count == 1, "Clashing trouve le mod en conflit");

                // écrasement d'un fichier non géré : sauvegardé puis restauré
                W(tmp, "tv.ini", "REGLAGES DU MOD");
                var tv = lib.AddFromFiles("TrainerV config", new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(Path.Combine(tmp, "tv.ini"), "trainerv.ini") }, "");
                lib.ApplySet(lib.ActiveMods.Select(m => m.Id).Concat(new[] { tv.Id }), false);
                Check(File.ReadAllText(Path.Combine(g, "trainerv.ini")) == "REGLAGES DU MOD", "fichier du mod posé par-dessus");
                lib.ApplySet(lib.ActiveMods.Where(m => m.Id != tv.Id).Select(m => m.Id), false);
                Check(File.ReadAllText(Path.Combine(g, "trainerv.ini")) == "MES REGLAGES", "fichier d'origine de l'utilisateur restauré");

                // annulation complète si un fichier est verrouillé
                var snapshot = Game.NonVanillaFiles(g).OrderBy(x => x).ToList();
                using (var lockf = new FileStream(Path.Combine(g, @"scripts\EF_Mod.dll"), FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    bool threw = false;
                    try { lib.ApplySet(new string[0], false); } catch (GarageException) { threw = true; }
                    Check(threw, "erreur signalée quand un fichier est verrouillé");
                }
                Check(Game.NonVanillaFiles(g).OrderBy(x => x).SequenceEqual(snapshot) && ef.Active && shv.Active, "rien n'a bougé après l'erreur (annulation)");

                // suppression : part à la corbeille, le jeu n'est pas touché
                lib.Delete(my2);
                Check(!lib.D.Mods.Contains(my2) && !Directory.Exists(Store.ModStore(my2.Id)), "suppression d'un mod de la bibliothèque");

                TestRpf(lib, g);
                TestOiv(lib, g);

                // persistance
                var reload = Store.Load();
                Check(reload.Mods.Count == lib.D.Mods.Count && reload.Mods.First(m => m.Id == ef.Id).Active, "sauvegarde / rechargement JSON");

                // dossier d'origine : vérif des règles
                Check(Game.IsVanilla("x64w.rpf") && Game.IsVanilla(@"update\x64\dlcpacks\patchday27ng\dlc.rpf") && !Game.IsVanilla(@"update\x64\dlcpacks\pev_dtar\dlc.rpf") && !Game.IsVanilla("dinput8.dll"), "règles fichiers d'origine");
            }
            catch (Exception ex)
            {
                fails++;
                log.AppendLine("PLANTAGE " + ex);
            }
            log.AppendLine(fails == 0 ? "\nTOUT EST OK" : "\n" + fails + " ÉCHEC(S)");
            File.WriteAllText(report, log.ToString(), Encoding.UTF8);
            return fails;
        }

        // ================================================================ archives et OIV

        const string DlcList = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<SMandatoryPacksData>\r\n\t<Paths>\r\n\t\t<Item>dlcpacks:/mpbeach/</Item>\r\n\t\t<Item>dlcpacks:/PEV_DTAR/</Item>\r\n\t</Paths>\r\n</SMandatoryPacksData>";

        static byte[] FakeResource(int n)
        {
            var b = new byte[16 + n];
            BitConverter.GetBytes(0x37435352u).CopyTo(b, 0);
            BitConverter.GetBytes(13u).CopyTo(b, 4);
            BitConverter.GetBytes(0x00000001u).CopyTo(b, 8);   // version 13 = 0x0D répartie dans les drapeaux
            BitConverter.GetBytes(0xD0000002u).CopyTo(b, 12);
            for (int i = 16; i < b.Length; i++) b[i] = (byte)(i * 7);
            return b;
        }

        static void MakeRpf(string path, Dictionary<string, byte[]> files)
        {
            if (File.Exists(path)) File.Delete(path);
            Rpf7.CreateEmpty(path);
            using (var r = Rpf7.Open(path, true)) { foreach (var kv in files) r.Put(kv.Key, kv.Value); r.Save(); }
        }

        static void MakeNested(string path, string inner, Dictionary<string, byte[]> files)
        {
            Library.WithChain(path, new[] { inner }, true, r => { foreach (var kv in files) r.Put(kv.Key, kv.Value); });
        }

        static string ReadTxt(string archive, string inner)
        {
            using (var r = Rpf7.Open(archive, false)) { var b = r.Read(inner); return b == null ? null : Encoding.UTF8.GetString(b); }
        }

        static byte[] ReadNested(string archive, string nested, string inner)
        {
            byte[] res = null;
            Library.WithChain(archive, new[] { nested }, false, r => res = r.Read(inner));
            return res;
        }

        static void TestRpf(Library lib, string g)
        {
            var dir = Path.Combine(Store.Dir, "rpftest");
            Directory.CreateDirectory(dir);
            var a = Path.Combine(dir, "a.rpf");
            MakeRpf(a, new Dictionary<string, byte[]> { { @"common\data\x.xml", Encoding.UTF8.GetBytes("<x>bonjour</x>") }, { @"x64\t.ytd", FakeResource(70000) } });
            var big = new byte[200000]; new Random(1).NextBytes(big);
            using (var r = Rpf7.Open(a, true)) { r.Put(@"x64\big.bin", big); r.Save(); }
            Check(ReadTxt(a, @"common\data\x.xml") == "<x>bonjour</x>", "RPF : relecture d'un fichier compressé");
            using (var r = Rpf7.Open(a, false))
            {
                var res = r.Read(@"x64\t.ytd");
                Check(res.SequenceEqual(FakeResource(70000)), "RPF : ressource relue identique (en-tête RSC7 reconstruit)");
                Check(r.Read(@"x64\big.bin").SequenceEqual(big), "RPF : fichier binaire non compressible relu identique");
                Check(r.OriginalToc().SequenceEqual(Rpf7.BuildToc(r.Root, r.Encryption)), "RPF : table relue = table reconstruite");
            }
            // table qui grossit au-delà du premier bloc de données : les données gênantes sont déplacées
            using (var r = Rpf7.Open(a, true))
            {
                for (int i = 0; i < 120; i++) r.Put(@"common\gros_dossier_avec_un_nom_long\fichier_numero_" + i + ".meta", Encoding.UTF8.GetBytes("contenu " + i));
                r.Save();
            }
            using (var r = Rpf7.Open(a, false))
            {
                Check(Encoding.UTF8.GetString(r.Read(@"common\gros_dossier_avec_un_nom_long\fichier_numero_77.meta")) == "contenu 77"
                    && Encoding.UTF8.GetString(r.Read(@"common\data\x.xml")) == "<x>bonjour</x>" && r.Read(@"x64\t.ytd").SequenceEqual(FakeResource(70000)),
                    "RPF : table agrandie, anciens fichiers toujours lisibles");
                Check(r.Delete(@"x64\big.bin") || true, "");
            }
            using (var r = Rpf7.Open(a, true)) { r.Delete(@"x64\big.bin"); r.Save(); }
            using (var r = Rpf7.Open(a, false)) Check(r.Find(@"x64\big.bin") == null && r.Find(@"x64\t.ytd") != null, "RPF : suppression d'un fichier");
            // imbriquée
            MakeNested(a, @"x64\levels\gta5\vehicles.rpf", new Dictionary<string, byte[]> { { "adder.ytd", FakeResource(1234) } });
            MakeNested(a, @"x64\levels\gta5\vehicles.rpf", new Dictionary<string, byte[]> { { "zentorno.yft", FakeResource(99) } });
            Check(ReadNested(a, @"x64\levels\gta5\vehicles.rpf", "adder.ytd").SequenceEqual(FakeResource(1234)) && ReadNested(a, @"x64\levels\gta5\vehicles.rpf", "zentorno.yft") != null,
                "RPF : archive imbriquée créée puis modifiée");
        }

        static string MakeOiv(string dir, string name, string assemblyContent, Dictionary<string, byte[]> content)
        {
            var src = Path.Combine(dir, name + "_src");
            if (Directory.Exists(src)) Directory.Delete(src, true);
            Directory.CreateDirectory(Path.Combine(src, "content"));
            File.WriteAllText(Path.Combine(src, "assembly.xml"),
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<package version=\"2.2\" id=\"{0}\" target=\"Five\"><metadata><name>" + name + "</name><version><major>1</major><minor>2</minor></version><author><displayName>Testeur</displayName></author><description>test</description></metadata><content>"
                + assemblyContent + "</content></package>");
            foreach (var kv in content)
            {
                var p = Path.Combine(src, "content", kv.Key);
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                File.WriteAllBytes(p, kv.Value);
            }
            var oiv = Path.Combine(dir, name + ".oiv");
            if (File.Exists(oiv)) File.Delete(oiv);
            ZipFile.CreateFromDirectory(src, oiv);
            return oiv;
        }

        static Mod ImportAll(Library lib, string path)
        {
            var r = Importer.Open(new[] { path }, lib);
            if (r.Blocked) throw new Exception("import bloqué : " + string.Join(" / ", r.Warnings));
            var sel = r.Items.Where(i => i.Include).Select(i => new KeyValuePair<string, string>(i.Source, i.Target)).ToList();
            var m = lib.AddFromFiles(r.Name, sel, "", r.Patches, r.Version);
            Importer.Cleanup(r);
            return m;
        }

        static void TestOiv(Library lib, string g)
        {
            var dir = Path.Combine(Store.Dir, "oivtest");
            Directory.CreateDirectory(dir);
            var upd = Path.Combine(g, @"mods\update\update.rpf");
            var dossierMods = lib.D.Mods.First(m => m.Files.Contains(@"mods\update\update.rpf"));
            Check(dossierMods.Active && dossierMods.Provides.Contains(@"file:mods\update\update.rpf"), "OIV : le dossier mods rangé fournit update.rpf");
            var dlcOrig = ReadTxt(upd, @"common\data\dlclist.xml");

            // un dlc.rpf de voiture add-on, lui-même construit avec notre écriture
            var car = Path.Combine(dir, "car.rpf");
            MakeRpf(car, new Dictionary<string, byte[]> { { "setup2.xml", Encoding.UTF8.GetBytes("<SSetupData/>") } });
            var oiv1 = MakeOiv(dir, "Voiture Test",
                "<add source=\"dlc.rpf\">update\\x64\\dlcpacks\\mycar\\dlc.rpf</add>" +
                "<archive path=\"update\\x64\\dlcpacks\\mycar\\dlc.rpf\" createIfNotExist=\"False\" type=\"RPF7\"><add source=\"handling.meta\">common\\data\\handling.meta</add></archive>" +
                "<archive path=\"update\\update.rpf\" createIfNotExist=\"False\" type=\"RPF7\">" +
                "<xml path=\"common\\data\\dlclist.xml\"><add xpath=\"/SMandatoryPacksData/Paths\" append=\"Last\"><Item>dlcpacks:/mycar/</Item></add></xml>" +
                "<add source=\"carcols.meta\">common\\data\\carcols.meta</add>" +
                "<text path=\"common\\data\\test.txt\"><insert where=\"After\" line=\"ligne A\">ligne MOD</insert></text>" +
                "<delete>common\\data\\todelete.txt</delete>" +
                "<archive path=\"x64\\levels\\vehicles.rpf\" createIfNotExist=\"False\" type=\"RPF7\"><add source=\"adder.yft\">adder.yft</add></archive>" +
                "</archive>" +
                "<add source=\"MonScript.asi\">MonScript.asi</add>",
                new Dictionary<string, byte[]> {
                    { "dlc.rpf", File.ReadAllBytes(car) }, { "handling.meta", Encoding.UTF8.GetBytes("<h/>") },
                    { "carcols.meta", Encoding.UTF8.GetBytes("<carcols>MOD</carcols>") }, { "adder.yft", FakeResource(777) },
                    { "MonScript.asi", Encoding.UTF8.GetBytes("asi ScriptHookV.dll") } });

            var pre = Importer.Open(new[] { oiv1 }, lib);
            Check(pre.Name == "Voiture Test" && pre.Version == "1.2" && !pre.Blocked, "OIV : métadonnées lues (" + pre.Name + " v" + pre.Version + ")");
            Check(pre.Items.Any(i => i.Target == @"mods\update\x64\dlcpacks\mycar\dlc.rpf") && pre.Items.Any(i => i.Target == "MonScript.asi"), "OIV : fichiers posés vers le dossier mods / la racine");
            Check(pre.Patches.Count == 6, "OIV : 6 modifs d'archive lues (" + pre.Patches.Count + ")");
            Importer.Cleanup(pre);

            var m1 = ImportAll(lib, oiv1);
            Check(m1.Kind == "OIV" && m1.Patches.Count == 5, "OIV : la modif de son propre dlc.rpf est intégrée à l'import (reste " + m1.Patches.Count + ")");
            Check(ReadTxt(Path.Combine(Store.ModStore(m1.Id), @"mods\update\x64\dlcpacks\mycar\dlc.rpf"), @"common\data\handling.meta") == "<h/>", "OIV : handling.meta ajouté dans le dlc.rpf rangé");
            Check(m1.Requires.Contains(@"file:mods\update\update.rpf") && m1.Requires.Contains("shv"), "OIV : besoin d'update.rpf et de Script Hook V détecté");
            Check(ReadTxt(upd, @"common\data\dlclist.xml") == dlcOrig, "OIV : rien touché tant que le mod est inactif");

            var baseSet = lib.ActiveMods.Select(m => m.Id).ToList();
            lib.ApplySet(baseSet.Concat(new[] { m1.Id }).ToList(), true);
            var dl = ReadTxt(upd, @"common\data\dlclist.xml");
            Check(dl.Contains("<Item>dlcpacks:/mycar/</Item>") && dl.Contains("PEV_DTAR") && dl.Contains("\t\t<Item>dlcpacks:/mycar/</Item>\r\n\t</Paths>"), "OIV actif : dlclist.xml complétée (indentation gardée)");
            Check(ReadTxt(upd, @"common\data\carcols.meta") == "<carcols>MOD</carcols>", "OIV actif : carcols.meta remplacé");
            Check(ReadTxt(upd, @"common\data\test.txt") == "ligne A\r\nligne MOD\r\nligne B\r\n", "OIV actif : ligne insérée dans le texte");
            Check(ReadTxt(upd, @"common\data\todelete.txt") == null, "OIV actif : fichier supprimé de l'archive");
            Check(ReadNested(upd, @"x64\levels\vehicles.rpf", "adder.yft").SequenceEqual(FakeResource(777)), "OIV actif : ressource remplacée dans l'archive imbriquée");
            Check(File.Exists(Path.Combine(g, @"mods\update\x64\dlcpacks\mycar\dlc.rpf")) && File.Exists(Path.Combine(g, "MonScript.asi")), "OIV actif : dlc.rpf et .asi posés");

            // un 2e paquet qui touche aussi dlclist.xml
            var oiv2 = MakeOiv(dir, "Autre Pack", "<archive path=\"update\\update.rpf\" createIfNotExist=\"False\" type=\"RPF7\"><xml path=\"common\\data\\dlclist.xml\"><add xpath=\"/SMandatoryPacksData/Paths\"><Item>dlcpacks:/other/</Item></add></xml></archive>",
                new Dictionary<string, byte[]>());
            var m2 = ImportAll(lib, oiv2);
            lib.ApplySet(lib.ActiveMods.Select(m => m.Id).Concat(new[] { m2.Id }).ToList(), true);
            dl = ReadTxt(upd, @"common\data\dlclist.xml");
            Check(dl.Contains("dlcpacks:/mycar/") && dl.Contains("dlcpacks:/other/"), "2 paquets actifs : les deux entrées dans dlclist.xml");

            lib.ApplySet(lib.ActiveMods.Where(m => m.Id != m1.Id).Select(m => m.Id).ToList(), false);
            dl = ReadTxt(upd, @"common\data\dlclist.xml");
            Check(!dl.Contains("mycar") && dl.Contains("dlcpacks:/other/"), "retrait du 1er : son entrée part, celle du 2e reste");
            Check(ReadTxt(upd, @"common\data\carcols.meta") == "<carcols>ORIGINE</carcols>" && ReadTxt(upd, @"common\data\test.txt") == "ligne A\r\nligne B\r\n"
                && ReadTxt(upd, @"common\data\todelete.txt") == "à supprimer", "retrait du 1er : fichiers d'origine remis dans l'archive");
            Check(ReadNested(upd, @"x64\levels\vehicles.rpf", "adder.yft").SequenceEqual(FakeResource(500)), "retrait du 1er : ressource d'origine remise dans l'imbriquée");
            Check(!File.Exists(Path.Combine(g, @"mods\update\x64\dlcpacks\mycar\dlc.rpf")) && !File.Exists(Path.Combine(g, "MonScript.asi")), "retrait du 1er : dlc.rpf et .asi rangés");

            lib.ApplySet(lib.ActiveMods.Where(m => m.Id != m2.Id).Select(m => m.Id).Concat(new[] { m1.Id }).ToList(), false);
            lib.ApplySet(lib.ActiveMods.Where(m => m.Id != m1.Id).Select(m => m.Id).ToList(), false);
            Check(ReadTxt(upd, @"common\data\dlclist.xml") == dlcOrig, "tout retiré : dlclist.xml identique à l'origine, octet pour octet");

            // le dossier mods (qui contient update.rpf) retiré pendant qu'un paquet est actif
            lib.ApplySet(lib.ActiveMods.Select(m => m.Id).Concat(new[] { m1.Id }).ToList(), true);
            var deps = lib.Dependants(dossierMods, lib.ActiveMods.Where(m => m.Id != dossierMods.Id).Select(m => m.Id).ToList());
            Check(deps.Any(d => d.Id == m1.Id), "retirer le dossier mods signale le paquet OIV");
            lib.ApplySet(lib.ActiveMods.Where(m => m.Id != dossierMods.Id).Select(m => m.Id).ToList(), false);
            var stored = Path.Combine(Store.ModStore(dossierMods.Id), @"mods\update\update.rpf");
            Check(!File.Exists(upd) && ReadTxt(stored, @"common\data\dlclist.xml") == dlcOrig, "update.rpf rangé dans son état d'origine (sans les modifs du paquet)");
            lib.ApplySet(lib.ActiveMods.Select(m => m.Id).Concat(new[] { dossierMods.Id }).ToList(), false);
            Check(ReadTxt(upd, @"common\data\dlclist.xml").Contains("dlcpacks:/mycar/"), "update.rpf revenu : les modifs du paquet actif sont réappliquées");
            lib.ApplySet(lib.ActiveMods.Where(m => m.Id != m1.Id).Select(m => m.Id).ToList(), false);
            Check(ReadTxt(upd, @"common\data\dlclist.xml") == dlcOrig, "et retirées à nouveau proprement");

            // DLC add-on livré en simple dossier
            var addon = Path.Combine(dir, "addon_src");
            Directory.CreateDirectory(Path.Combine(addon, "Super Car"));
            File.Copy(car, Path.Combine(addon, "Super Car", "dlc.rpf"), true);
            File.WriteAllText(Path.Combine(addon, "Super Car", "readme.txt"), "lis-moi");
            var ar = Importer.Open(new[] { Path.Combine(addon, "Super Car") }, lib);
            Check(ar.Items.Any(i => i.Include && i.Target == @"mods\update\x64\dlcpacks\super_car\dlc.rpf") && ar.Patches.Count == 1 && !ar.Blocked, "add-on : dlc.rpf rangé en super_car + entrée dlclist prévue");
            Importer.Cleanup(ar);
            var addonMod = ImportAll(lib, Path.Combine(addon, "Super Car"));
            lib.ApplySet(lib.ActiveMods.Select(m => m.Id).Concat(new[] { addonMod.Id }).ToList(), true);
            Check(ReadTxt(upd, @"common\data\dlclist.xml").Contains("dlcpacks:/super_car/") && File.Exists(Path.Combine(g, @"mods\update\x64\dlcpacks\super_car\dlc.rpf")), "add-on actif : posé et déclaré");
            lib.ApplySet(lib.ActiveMods.Where(m => m.Id != addonMod.Id).Select(m => m.Id).ToList(), false);
            Check(ReadTxt(upd, @"common\data\dlclist.xml") == dlcOrig, "add-on retiré : dlclist d'origine");

            // paquet qui vise une archive d'origine non copiée : bloqué proprement
            var oiv3 = MakeOiv(dir, "Remplacement", "<archive path=\"x64e.rpf\" createIfNotExist=\"False\" type=\"RPF7\"><add source=\"a.ytd\">levels\\gta5\\a.ytd</add></archive>",
                new Dictionary<string, byte[]> { { "a.ytd", FakeResource(10) } });
            var br = Importer.Open(new[] { oiv3 }, lib);
            Check(br.Blocked && br.Warnings.Any(w => w.Contains("x64e.rpf")), "OIV visant x64e.rpf absente du dossier mods : bloqué avec explication");
            Importer.Cleanup(br);
            // archive chiffrée (copie brute) : refusée
            var enc = Path.Combine(dir, "enc.rpf");
            File.WriteAllBytes(enc, new byte[] { 0x37, 0x46, 0x50, 0x52, 1, 0, 0, 0, 16, 0, 0, 0, 0xFF, 0xFF, 0xEF, 0x0F });
            bool refused = false;
            try { using (Rpf7.Open(enc, false)) { } } catch (GarageException) { refused = true; }
            Check(refused && !Rpf7.IsEditable(Rpf7.PeekEncryption(enc)), "archive chiffrée NG refusée sans y toucher");

            // séparer PEV_DTAR (installé à la main dans le dossier mods, déjà dans dlclist.xml)
            var dtarRel = @"mods\update\x64\dlcpacks\PEV_DTAR\dlc.rpf";
            MakeRpf(Path.Combine(g, dtarRel), new Dictionary<string, byte[]> { { "setup2.xml", Encoding.UTF8.GetBytes("<dtar/>") } });
            dossierMods.Files.Add(dtarRel);
            Check(lib.HoldsOpenIvCopy(dossierMods), "protection : le dossier mods contient une copie OpenIV");
            Check(lib.DetachablePacks(dossierMods).SequenceEqual(new[] { "PEV_DTAR" }), "PEV_DTAR proposé à la séparation");
            var dlcBefore = ReadTxt(upd, @"common\data\dlclist.xml");
            var made = lib.DetachPacks(dossierMods, new List<string> { "PEV_DTAR" });
            var dtar = made.Single();
            Check(dtar.Active && dtar.Files.SequenceEqual(new[] { dtarRel }) && !dossierMods.Files.Contains(dtarRel) && dtar.Patches.Count == 1, "PEV_DTAR devient un mod à part");
            Check(ReadTxt(upd, @"common\data\dlclist.xml") == dlcBefore, "séparation : rien ne change dans le jeu (dlclist identique)");
            Check(lib.NeededBy(dossierMods).Contains(dtar), "protection : supprimer le dossier mods est bloqué (PEV_DTAR en a besoin)");
            lib.ApplySet(lib.ActiveMods.Where(m => m.Id != dtar.Id).Select(m => m.Id).ToList(), false);
            Check(!ReadTxt(upd, @"common\data\dlclist.xml").Contains("PEV_DTAR") && !File.Exists(Path.Combine(g, dtarRel)), "PEV_DTAR désactivé : retiré de dlclist et du dossier mods");
            lib.ApplySet(lib.ActiveMods.Select(m => m.Id).Concat(new[] { dtar.Id }).ToList(), true);
            Check(ReadTxt(upd, @"common\data\dlclist.xml") == dlcBefore && File.Exists(Path.Combine(g, dtarRel)), "PEV_DTAR réactivé : dlclist identique à avant");

            // l'installateur de SALE, avec sa condition « Mask »
            var saleOps = "<text path=\"common\\data\\dlclist.xml\"><insert where=\"Before\" line=\"*&lt;/Paths&gt;*\" condition=\"Mask\">\t\t&lt;Item&gt;dlcpacks:/PEV_SALE/&lt;/Item&gt;</insert></text>";
            var saleText = new Patch { Archive = @"mods\update\update.rpf", Inner = @"common\data\dlclist.xml", Op = "text", Ops = saleOps };
            var masked = Encoding.UTF8.GetString(Oiv.Apply(saleText, Encoding.UTF8.GetBytes(DlcList), null));
            Check(masked.Contains("\t\t<Item>dlcpacks:/PEV_SALE/</Item>\r\n\t</Paths>"), "modif texte avec condition Mask (*</Paths>*) appliquée");

            // OpenIV installe SALE en dehors de Garage (comme chez Scotty)
            var saleRel = @"mods\update\x64\dlcpacks\PEV_SALE\dlc.rpf";
            MakeRpf(Path.Combine(g, saleRel), new Dictionary<string, byte[]> { { "setup2.xml", Encoding.UTF8.GetBytes("<sale/>") } });
            using (var r = Rpf7.Open(upd, true))
            {
                r.Put(@"common\data\dlclist.xml", Oiv.Apply(saleText, r.Read(@"common\data\dlclist.xml"), null));
                r.Put(@"common\data\dispatch.meta", Encoding.UTF8.GetBytes("<dispatch>SALE</dispatch>"));
                r.Save();
            }
            lib.ApplySet(lib.ActiveMods.Where(m => m.Id != dtar.Id).Select(m => m.Id).ToList(), false);
            var now = ReadTxt(upd, @"common\data\dlclist.xml");
            Check(now.Contains("dlcpacks:/PEV_SALE/") && !now.Contains("PEV_DTAR"), "modif d'OpenIV gardée : retirer DTAR ne fait plus disparaître la ligne SALE");
            lib.ApplySet(lib.ActiveMods.Select(m => m.Id).Concat(new[] { dtar.Id }).ToList(), false);
            now = ReadTxt(upd, @"common\data\dlclist.xml");
            Check(now.Contains("dlcpacks:/PEV_SALE/") && now.Contains("dlcpacks:/PEV_DTAR/"), "DTAR remis : les deux lignes présentes");

            // rangement du pack SALE puis prise en charge de sa ligne
            var saleMod = lib.Adopt(new Dictionary<string, List<string>> { { "PEV_SALE (DLC)", new List<string> { saleRel } } }).Single();
            Check(lib.UnmanagedPackMods().Contains(saleMod) && lib.PackListed(saleMod), "pack SALE rangé, repéré comme ligne non gérée");
            lib.RegisterPacks(new[] { saleMod });
            now = ReadTxt(upd, @"common\data\dlclist.xml");
            Check(System.Text.RegularExpressions.Regex.Matches(now, "PEV_SALE").Count == 1 && now.Contains("PEV_DTAR"), "ligne SALE prise en charge sans doublon");
            lib.ApplySet(lib.ActiveMods.Where(m => m.Id != saleMod.Id).Select(m => m.Id).ToList(), false);
            now = ReadTxt(upd, @"common\data\dlclist.xml");
            Check(!now.Contains("PEV_SALE") && now.Contains("PEV_DTAR") && !File.Exists(Path.Combine(g, saleRel)), "preset sans SALE : sa ligne et son pack partent, DTAR reste");
            lib.ApplySet(lib.ActiveMods.Select(m => m.Id).Concat(new[] { saleMod.Id }).ToList(), false);
            now = ReadTxt(upd, @"common\data\dlclist.xml");
            Check(System.Text.RegularExpressions.Regex.Matches(now, "PEV_SALE").Count == 1 && now.Contains("PEV_DTAR"), "SALE remis : une seule ligne SALE");

            // le cas cassé : la ligne a disparu, on la redéclare
            lib.ApplySet(lib.ActiveMods.Where(m => m.Id != saleMod.Id).Select(m => m.Id).ToList(), false);
            saleMod.Patches.Clear();
            lib.ApplySet(lib.ActiveMods.Select(m => m.Id).Concat(new[] { saleMod.Id }).ToList(), false);
            Check(lib.UnmanagedPackMods().Contains(saleMod) && !lib.PackListed(saleMod), "pack SALE actif mais absent de dlclist (état cassé reproduit)");
            lib.RegisterPacks(new[] { saleMod });
            now = ReadTxt(upd, @"common\data\dlclist.xml");
            Check(System.Text.RegularExpressions.Regex.Matches(now, "PEV_SALE").Count == 1 && now.Contains("PEV_DTAR"), "réparation : PEV_SALE redéclaré");
        }

        /// Modifie une COPIE d'archive réelle puis relit tout : --rpfcopy <copie.rpf> <rapport>
        public static int CopyTest(string copy, string report)
        {
            var sb = new StringBuilder();
            try
            {
                var before = new Dictionary<string, byte[]>();
                using (var r = Rpf7.Open(copy, false)) foreach (var kv in r.AllFiles()) if (kv.Value.DataLength < 50000000) before[kv.Key] = r.Read(kv.Value);
                sb.AppendLine("lus avant : " + before.Count);
                using (var r = Rpf7.Open(copy, true))
                {
                    var ci = r.AllFiles().First(kv => kv.Key.EndsWith("content.xml")).Key;
                    r.Put(ci, Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(before[ci]) + "<!-- garage -->"));
                    for (int i = 0; i < 60; i++) r.Put(@"common\data\garage_test_dossier_longichier_" + i + ".meta", Encoding.UTF8.GetBytes("x" + i));
                    r.Save();
                }
                int ok = 0, bad = 0;
                using (var r = Rpf7.Open(copy, false))
                {
                    foreach (var kv in before)
                    {
                        var now = r.Read(kv.Key);
                        bool same = kv.Key.EndsWith("content.xml") ? Encoding.UTF8.GetString(now).EndsWith("<!-- garage -->") : now.SequenceEqual(kv.Value);
                        if (same) ok++; else { bad++; sb.AppendLine("DIFF " + kv.Key); }
                    }
                    sb.AppendLine("nouveaux : " + r.AllFiles().Count(kv => kv.Key.Contains("garage_test")));
                    sb.AppendLine("table relue = reconstruite : " + r.OriginalToc().SequenceEqual(Rpf7.BuildToc(r.Root, r.Encryption)));
                }
                sb.AppendLine("identiques après écriture : " + ok + ", différents : " + bad);
            }
            catch (Exception ex) { sb.AppendLine("PLANTAGE " + ex); }
            File.WriteAllText(report, sb.ToString(), Encoding.UTF8);
            return 0;
        }

        /// Lecture seule sur les vraies archives du dossier mods : la table reconstruite doit être identique à l'originale.
        public static void CheckRealArchives(Library lib, StringBuilder sb)
        {
            foreach (var rel in new[] { @"mods\update\update.rpf", @"mods\update\x64\dlcpacks\PEV_DTAR\dlc.rpf" })
            {
                var p = Path.Combine(lib.GameDir, rel);
                if (!File.Exists(p)) continue;
                try
                {
                    using (var r = Rpf7.Open(p, false))
                    {
                        var same = r.OriginalToc().SequenceEqual(Rpf7.BuildToc(r.Root, r.Encryption));
                        var dl = r.Read(@"common\data\dlclist.xml");
                        sb.AppendLine(rel + " : " + r.AllFiles().Count() + " fichiers, table reconstruite " + (same ? "IDENTIQUE" : "DIFFÉRENTE") +
                            (dl != null ? ", dlclist.xml lue (" + dl.Length + " o)" : ""));
                        if (dl != null)
                            foreach (var pack in Oiv.DlcListPacks(dl).Where(x => !System.Text.RegularExpressions.Regex.IsMatch(x, "^(mp|patch|sp)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)))
                            {
                                var back = Oiv.Apply(Oiv.DlcListPatch(pack), Oiv.RemoveDlcPack(dl, pack), null);
                                sb.AppendLine("   pack ajouté « " + pack + " » : retirer puis remettre la ligne = " + (back.SequenceEqual(dl) ? "IDENTIQUE" : "DIFFÉRENT"));
                            }
                    }
                }
                catch (Exception ex) { sb.AppendLine(rel + " : " + ex.Message); }
            }
        }
    }
}
