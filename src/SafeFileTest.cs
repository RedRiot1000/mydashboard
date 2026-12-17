using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace MyDashboard
{
    /// <summary>--fichiers-surs-test rapport.txt dossier : un fichier de données occupé ou abîmé n'est jamais écrasé par une liste vide.</summary>
    public static class SafeFileTest
    {
        public class Box { public List<string> Items = new List<string>(); }

        public static void Run(string report, string dir)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            var problems = new List<string>();
            SafeFile.Problem += (p, m) => { lock (problems) problems.Add(Path.GetFileName(p) + " : " + m); };
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Directory.CreateDirectory(dir);
                Func<string, Box> make = s => new Box { Items = s.Split(',').ToList() };
                Func<string, string> aside = f => Directory.GetFiles(dir, Path.GetFileName(f) + ".illisible-*").FirstOrDefault();

                // cas normal
                var a = Path.Combine(dir, "a.json");
                check(Json.Load<Box>(a) == null && problems.Count == 0, "Fichier absent : rien à lire, pas d'alerte");
                check(Json.Save(a, make("un")) && Json.Load<Box>(a).Items.SequenceEqual(new[] { "un" }) && !File.Exists(a + ".tmp"), "Enregistré puis relu, sans fichier temporaire oublié");
                Json.Save(a, make("un,deux"));
                check(File.Exists(a + ".bak") && File.ReadAllText(a + ".bak").Contains("un") && !File.ReadAllText(a + ".bak").Contains("deux"), "L'ancienne version reste à côté en .bak");

                // fichier abîmé, avec copie de secours
                File.WriteAllText(a, "{ ceci n'est plus du JSON");
                var back = Json.Load<Box>(a);
                check(back != null && back.Items.SequenceEqual(new[] { "un" }) && problems.Count == 1, "Fichier abîmé : la copie de secours est reprise, et c'est signalé (" + problems.Count + " alerte)");
                back.Items.Add("trois");
                Json.Save(a, back);
                var kept = aside(a);
                check(kept != null && File.ReadAllText(kept).StartsWith("{ ceci") && Json.Load<Box>(a).Items.Count == 2, "Au prochain enregistrement, le fichier abîmé est mis de côté (" + (kept == null ? "?" : Path.GetFileName(kept)) + "), pas effacé");
                check(File.ReadAllText(a + ".bak").Contains("un") && !File.ReadAllText(a + ".bak").Contains("ceci"), "… et la bonne copie de secours n'est pas remplacée par le fichier abîmé");

                // fichier abîmé, sans copie de secours
                var b = Path.Combine(dir, "b.json");
                File.WriteAllText(b, "\0\0\0\0\0\0");
                bool failed;
                var none = SafeFile.Load<Box>(b, x => new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Box>(SafeFile.Text(x)), out failed);
                check(none == null && failed && problems.Count == 2, "Fichier abîmé sans copie : lecture en échec, signalée, et l'appelant le sait (failed)");
                Json.Save(b, make("neuf"));   // ce que fait un module qui repart d'une liste vide
                kept = aside(b);
                check(kept != null && File.ReadAllBytes(kept).Length == 6 && Json.Load<Box>(b).Items[0] == "neuf", "Il n'est pas écrasé pour autant : son contenu est gardé de côté");

                // fichier vide (coupure de courant) avec copie de secours
                var c0 = Path.Combine(dir, "c.json");
                Json.Save(c0, make("avant")); Json.Save(c0, make("avant,apres"));
                File.WriteAllBytes(c0, new byte[0]);
                var fromBak = Json.Load<Box>(c0);
                check(fromBak != null && fromBak.Items.SequenceEqual(new[] { "avant" }), "Fichier vidé (coupure de courant) : la copie de secours est reprise");

                // fichier occupé par un autre programme
                var d = Path.Combine(dir, "d.json");
                Json.Save(d, make("precieux"));
                int before = problems.Count;
                using (File.Open(d, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    check(Json.Load<Box>(d) == null && problems.Count == before + 1, "Fichier occupé (et pas de copie) : lecture en échec, signalée");
                    check(!Json.Save(d, make("vide")) && problems.Count == before + 2, "Enregistrer par-dessus un fichier occupé : refusé, signalé, et Json.Save rend faux");
                }
                check(File.ReadAllText(d).Contains("precieux"), "Une fois libéré, le fichier occupé a toujours son contenu");
                Json.Save(d, make("suite"));
                kept = aside(d);
                check(kept != null && File.ReadAllText(kept).Contains("precieux") && Json.Load<Box>(d).Items[0] == "suite", "Et s'il est remplacé ensuite, l'ancien contenu est gardé de côté");

                // lecture qui réussit après un court blocage
                var e = Path.Combine(dir, "e.json");
                Json.Save(e, make("patient"));
                var hold = File.Open(e, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                var free = new System.Threading.Timer(o => hold.Dispose(), null, 150, System.Threading.Timeout.Infinite);
                before = problems.Count;
                var late = Json.Load<Box>(e);
                check(late != null && late.Items[0] == "patient" && problems.Count == before, "Fichier occupé un court instant : relu après quelques essais, sans alerte");
                free.Dispose();

                // pas d'avalanche d'alertes
                before = problems.Count;
                for (int i = 0; i < 5; i++) SafeFile.Report(a, "même message");
                check(problems.Count == before + 1, "Le même problème répété n'est signalé qu'une fois par minute");

                // copies des réseaux Wi-Fi (réparation de carte réseau) : remises puis toujours effacées
                var wd = Path.Combine(dir, "wifi");
                Directory.CreateDirectory(wd);
                File.WriteAllText(Path.Combine(wd, "un.xml"), "<WLANProfile><name>Box &amp; Co</name><keyMaterial>secret</keyMaterial></WLANProfile>");
                File.WriteAllText(Path.Combine(wd, "deux.xml"), "<WLANProfile><name>Maison</name><keyMaterial>secret</keyMaterial></WLANProfile>");
                var lost = PcAJourApp.WifiKeep.Finish(wd, f => Path.GetFileName(f) == "deux.xml");
                check(lost.Count == 1 && lost[0] == "Box & Co", "Wi-Fi : le réseau pas remis est nommé (" + string.Join(", ", lost) + ")");
                check(!Directory.Exists(wd), "Wi-Fi : les copies (mots de passe en clair) sont effacées, remises ou non");

                // commandes de Formatage : le délai arrête vraiment une commande bloquée
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var outp = FormatageApp.Backup.Run("ping", "-n 30 127.0.0.1", 1500);
                check(sw.ElapsedMilliseconds < 12000 && FormatageApp.Backup.LastCode == -1 && outp.Contains("Délai dépassé"), "Commande trop longue : arrêtée après le délai (" + sw.ElapsedMilliseconds + " ms)");
                FormatageApp.Backup.Run("cmd", "/c exit 3", 10000);
                check(FormatageApp.Backup.LastCode == 3, "Le code de sortie d'une commande est connu (3)");

                // réglages du logiciel : abîmés ou occupés, ils ne repartent pas de zéro
                var rs = Path.Combine(dir, "reglages.json");
                check(Settings.Load(rs).LastSeenVersion == AppInfo.Version, "Réglages : première ouverture, valeurs de départ");
                Json.Save(rs, new Settings { Style = "ocean" }); Json.Save(rs, new Settings { Style = "neon" });
                File.WriteAllText(rs, "{\"Style\":\"ne");
                var rb = Settings.Load(rs);
                check(rb.Style == "ocean" && rb.Order != null && rb.Hidden != null, "Réglages abîmés : la copie de secours est reprise");
                Json.Save(rs, rb);
                kept = aside(rs);
                check(kept != null && Settings.Load(rs).Style == "ocean", "Réglages abîmés : mis de côté, puis enregistrés normalement");

                // empreintes des téléchargements
                var hf = Path.Combine(dir, "abc.bin"); File.WriteAllText(hf, "abc", new UTF8Encoding(false));
                const string abc = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
                check(Updater.SameHash(hf, abc) && Updater.SameHash(hf, "sha256:" + abc.ToUpperInvariant()) && !Updater.SameHash(hf, "0" + abc.Substring(1)) && !Updater.SameHash(hf, null), "Téléchargement : un fichier abîmé ou sans empreinte est refusé");
                check(Updater.HashIn(new string('1', 64) + "  autre.zip\r\n" + abc + " *abc.bin\r\n", "abc.bin") == abc && Updater.HashIn(abc + "\n", "abc.bin") == abc && Updater.HashIn("<html>introuvable</html>", "abc.bin") == null, "Téléchargement : l'empreinte est lue dans la liste du site");

                // mise à jour : l'ancien exe mis de côté est encore tenu par une autre instance ouverte
                var ud = Path.Combine(dir, "maj"); Directory.CreateDirectory(ud);
                var uexe = Path.Combine(ud, "App.exe"); var utmp = uexe + ".download";
                File.WriteAllText(uexe, "v2"); File.WriteAllText(uexe + ".old", "v1"); File.WriteAllText(utmp, "v3");
                using (var held = new FileStream(uexe + ".old", FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    string err = null;
                    try { Updater.Swap(uexe, utmp); } catch (Exception ex) { err = ex.Message; }
                    check(err == null && File.ReadAllText(uexe) == "v3" && File.Exists(uexe + ".old2") && File.ReadAllText(uexe + ".old2") == "v2" && !File.Exists(utmp),
                        "Mise à jour : l'ancien exe encore ouvert ailleurs n'empêche plus d'installer la nouvelle version" + (err != null ? " (" + err + ")" : ""));
                    Updater.CleanupOld(uexe);
                    check(File.Exists(uexe + ".old") && !File.Exists(uexe + ".old2"), "Mise à jour : le ménage efface ce qui est libre et laisse l'exe encore ouvert");
                }
                Updater.CleanupOld(uexe);
                check(Directory.GetFiles(ud).Length == 1 && File.ReadAllText(uexe) == "v3", "Mise à jour : une fois l'autre instance fermée, il ne reste que le nouvel exe");
            }
            catch (Exception ex) { ko++; sb.AppendLine("ÉCHEC exception : " + ex); }
            sb.Insert(0, "Fichiers de données sûrs : " + ok + "/" + (ok + ko) + " réussis\r\n\r\n");
            File.WriteAllText(report, sb.ToString(), new UTF8Encoding(true));
        }
    }
}
