using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace MyDashboard
{
    /// <summary>--securite-test "rapport" "dossier" : les garde-fous ajoutés après l'audit de sécurité (0.6.7).
    /// Tout se passe dans le dossier donné (effacé et recréé) ; rien n'est lancé, rien ne passe par le réseau.</summary>
    public static class SecurityTest
    {
        public static void Run(string report, string dir)
        {
            var log = new List<string>();
            int ok = 0, total = 0;
            Action<bool, string> check = (c, what) => { total++; if (c) ok++; log.Add((c ? "OK    " : "ÉCHEC ") + what); };
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Directory.CreateDirectory(dir);

                // ---------------------------------------------------------------- mods de serveur
                check(ServeursApp.Mods.SafeModName("Auteur-SuperMod") == "Auteur-SuperMod", "Nom de mod normal gardé");
                var bad = ServeursApp.Mods.SafeModName("x-\\..\\..\\victime");
                check(bad == null || (bad.IndexOf('\\') < 0 && bad.IndexOf('/') < 0 && !bad.Contains("..")), "Nom de mod piégé : plus de « ..\\ »");

                string srv = Path.Combine(dir, "serveur"), victim = Path.Combine(dir, "victime");
                Directory.CreateDirectory(srv); Directory.CreateDirectory(victim);
                File.WriteAllText(Path.Combine(victim, "important.txt"), "à garder");
                var e = new ServeursApp.ServerEntry { Id = "t-sec", Game = "valheim", Name = "Test", Dir = srv };
                string modZip = Path.Combine(dir, "SuperMod.zip");
                using (var fs = new FileStream(modZip, FileMode.Create))
                using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    Put(z, "manifest.json", "{\"name\":\"\\\\..\\\\..\\\\..\\\\..\\\\victime\"}");
                    Put(z, "plugins/piege.dll", "x");
                }
                using (var z = ZipFile.OpenRead(modZip)) ServeursApp.Mods.InstallThunderstoreZip(e, z, "SuperMod");
                check(File.Exists(Path.Combine(victim, "important.txt")), "Zip de mod piégé : le dossier voisin n'est pas effacé");
                check(!File.Exists(Path.Combine(victim, "piege.dll")) && !File.Exists(Path.Combine(victim, "plugins", "piege.dll")), "Zip de mod piégé : rien n'est écrit hors du serveur");

                // ---------------------------------------------------------------- restauration d'une sauvegarde
                check(!ServeursApp.Maintenance.TargetAllowed(e, "%USERPROFILE%\\Documents"), "Restauration : cible %USERPROFILE% refusée");
                check(!ServeursApp.Maintenance.TargetAllowed(e, victim), "Restauration : chemin absolu refusé");
                check(!ServeursApp.Maintenance.TargetAllowed(e, "..\\victime"), "Restauration : « ..\\ » refusé");
                check(ServeursApp.Maintenance.TargetAllowed(e, "mondes\\a"), "Restauration : dossier du serveur accepté");
                var g = ServeursApp.Catalog.Get("valheim");
                check(g != null && g.SaveDirs != null && g.SaveDirs.All(x => ServeursApp.Maintenance.TargetAllowed(e, x)), "Restauration : emplacements du jeu acceptés");
                string bak = Path.Combine(dir, "monde.zip");
                using (var fs = new FileStream(bak, FileMode.Create))
                using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    Put(z, ServeursApp.Maintenance.Manifest, "MyDashboard test\n0|dossier|" + victim + "\n");
                    Put(z, "0/piege.txt", "x");
                }
                string err = ServeursApp.Maintenance.Extract(e, bak);
                check(err != null && File.Exists(Path.Combine(victim, "important.txt")) && !File.Exists(Path.Combine(victim, "piege.txt")), "Sauvegarde piégée : refusée, rien d'effacé ni d'écrit");

                // ---------------------------------------------------------------- liste blanche et commandes
                e.Allowed = new List<ServeursApp.AllowEntry> { new ServeursApp.AllowEntry { Key = "76561198000000002", Name = "Kévin" }, new ServeursApp.AllowEntry { Key = "Ragnar", Name = "Ragnar" } };
                check(ServeursApp.History.Allowed(e, "76561198000000002", "Kévin"), "Liste blanche : le bon numéro de compte passe");
                check(!ServeursApp.History.Allowed(e, "76561198000000999", "76561198000000002"), "Liste blanche : un pseudo égal au numéro d'un autre ne passe plus");
                check(ServeursApp.History.Allowed(e, "76561198000000555", "ragnar"), "Liste blanche : une entrée tapée comme un nom marche encore");
                check(ServeursApp.History.LooksLikeId("Steam_76561198000000002") && !ServeursApp.History.LooksLikeId("Kévin le viking"), "Numéro de compte reconnu, pseudo non");
                var p7 = ServeursApp.Players.Parse7d("0. id=171, pltfmid=Steam_76561198000000002, pos=(1.0, 2.0, 3.0), rot=(0,0,0), remote=True, health=100, pltfmid=Steam_76561198000000999, crossid=EOS_abc, ip=1.2.3.4, ping=12");
                check(p7.Count == 1 && p7[0].BanId == "Steam_76561198000000999", "7 Days to Die : l'identifiant vient du jeu, pas du pseudo");
                string t = ServeursApp.Players.Tidy("Bob\" Blacklisted\nquit; say x");
                check(t.IndexOf('"') < 0 && t.IndexOf('\n') < 0 && t.IndexOf(';') < 0, "Pseudo nettoyé avant une commande (guillemet, retour à la ligne, point-virgule)");

                // ---------------------------------------------------------------- XML et liens venus d'ailleurs
                string secret = Path.Combine(dir, "secret.txt");
                File.WriteAllText(secret, "CONTENU-SECRET");
                string xxe = "<?xml version=\"1.0\"?><!DOCTYPE a [<!ENTITY x SYSTEM \"" + new Uri(secret).AbsoluteUri + "\">]><a>&x;</a>";
                bool leaked = false;
                try { leaked = SafeXml.Parse(xxe).ToString().Contains("CONTENU-SECRET"); } catch { }
                check(!leaked, "XML piégé : le fichier local n'est pas lu");
                var sw = Stopwatch.StartNew();
                try { SafeXml.Parse("<?xml version=\"1.0\"?><!DOCTYPE a SYSTEM \"http://192.0.2.1/x.dtd\"><a>ok</a>"); } catch { }
                check(sw.ElapsedMilliseconds < 2000, "XML piégé : aucune adresse contactée (" + sw.ElapsedMilliseconds + " ms)");
                check(SafeXml.Parse("<a><b c=\"1\">x</b></a>").Root.Element("b").Value == "x", "XML normal lu comme avant");

                check(Links.IsWeb("https://exemple.fr/page?a=1"), "Lien web accepté");
                check(!Links.IsWeb("http\\..\\..\\..\\Windows\\System32\\calc.exe"), "Faux lien « http\\..\\ » refusé");
                check(!Links.IsWeb("\\\\serveur\\partage\\x.exe") && !Links.IsWeb("file:///C:/Windows/notepad.exe") && !Links.IsWeb("C:\\Windows\\notepad.exe"), "Chemin local ou réseau refusé comme lien");

                check(GarageApp.Oiv.Inside(Path.Combine(dir, "a", "b.txt"), dir) && !GarageApp.Oiv.Inside(Path.Combine(dir, "..", "b.txt"), dir) && !GarageApp.Oiv.Inside("C:\\Windows\\win.ini", dir), "Garage : un fichier du paquet reste dans le paquet");

                // ---------------------------------------------------------------- suggestions
                check(SuggestionsApp.Api.CleanImage("0123456789abcdef0123456789abcdef.png") != null, "Suggestions : nom d'image normal accepté");
                check(SuggestionsApp.Api.CleanImage("../../../../rest/v1/suggestions?id=gt.0") == null && SuggestionsApp.Api.CleanImage("a.png\n") == null && SuggestionsApp.Api.ImageUrl("../x.png") == null, "Suggestions : nom d'image piégé ignoré");

                // ---------------------------------------------------------------- veille : pages piégées
                string page = "<html><head><title>T</title><style>a{}</style></head><body><header>Entête</header><!-- caché --><p>Prix : 12 €</p><script>var x = '</p>';</script  ><p>Fin</p></body></html>";
                var lines = VeilleApp.Watcher.TextLines(page);
                string flat = string.Join("|", lines);
                check(flat.Contains("Entête") && flat.Contains("Prix : 12 €") && flat.Contains("Fin") && !flat.Contains("caché") && !flat.Contains("var x") && !flat.Contains("a{}"), "Veille : texte visible gardé, scripts et commentaires retirés (" + flat + ")");
                var big = new StringBuilder();
                for (int i = 0; i < 150000; i++) big.Append("<!-- <script ");
                sw = Stopwatch.StartNew();
                VeilleApp.Watcher.CutBlocks(VeilleApp.Watcher.CutBlocks(big.ToString(), "<!--", "-->", false), "<script", "</script", true);
                check(sw.ElapsedMilliseconds < 3000, "Veille : page piégée de 2 Mo traitée vite (" + sw.ElapsedMilliseconds + " ms)");

                // ---------------------------------------------------------------- coffre
                check(CoffreApp.CoffreCore.InsecurePage("http://banque.fr/login", "banque.fr"), "Coffre : page http d'un site d'internet repérée");
                check(!CoffreApp.CoffreCore.InsecurePage("https://banque.fr/login", "banque.fr") && !CoffreApp.CoffreCore.InsecurePage("http://192.168.1.254/", "192.168.1.254") && !CoffreApp.CoffreCore.InsecurePage("http://localhost:8080/", "localhost"), "Coffre : https, box et localhost non concernés");

                // ---------------------------------------------------------------- parties administrateur
                string helper = MonPcApp.Sensors.HelperExe;
                string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                check(helper.StartsWith(pf, StringComparison.OrdinalIgnoreCase), "Tâche planifiée : la copie lancée est dans Program Files (" + helper + ")");
                check(MonPcApp.Sensors.TaskTargetsHelper("<Exec><Command>" + System.Security.SecurityElement.Escape(helper) + "</Command></Exec>", helper), "Tâche planifiée : une tâche qui lance la copie protégée est reconnue");
                check(!MonPcApp.Sensors.TaskTargetsHelper("<Exec><Command>C:\\Users\\moi\\Desktop\\MyDashboard.exe</Command></Exec>", helper), "Tâche planifiée : une tâche d'avant (exe du Bureau) ne compte plus");
                string netsh = SysExe.Of("netsh.exe");
                check(netsh.StartsWith(Environment.SystemDirectory, StringComparison.OrdinalIgnoreCase) && File.Exists(netsh), "netsh lancé par son chemin complet (" + netsh + ")");
                check(Path.IsPathRooted(SysExe.Of("powershell")) && Path.IsPathRooted(SysExe.Of("schtasks.exe")) && Path.IsPathRooted(SysExe.Of("pnputil")), "powershell, schtasks et pnputil par leur chemin complet");
                check(SysExe.Of("C:\\x\\y.exe") == "C:\\x\\y.exe", "Un chemin complet n'est pas changé");
                var job = Encoding.UTF8.GetBytes("{\"Kind\":\"sauvegarde\"}");
                var job2 = Encoding.UTF8.GetBytes("{\"Kind\":\"effacer-disque\"}");
                check(FormatageApp.Admin.Print(job) == FormatageApp.Admin.Print(job) && FormatageApp.Admin.Print(job) != FormatageApp.Admin.Print(job2) && FormatageApp.Admin.Print(job).Length == 64, "Formatage : un travail modifié n'a plus la même empreinte");
            }
            catch (Exception ex) { total++; log.Add("ÉCHEC exception : " + ex); }
            log.Add("");
            log.Add(ok + "/" + total);
            File.WriteAllLines(report, log, new UTF8Encoding(true));
        }

        static void Put(ZipArchive z, string name, string text)
        {
            var en = z.CreateEntry(name);
            using (var w = new StreamWriter(en.Open(), new UTF8Encoding(false))) w.Write(text);
        }
    }
}
