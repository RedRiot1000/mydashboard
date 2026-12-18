using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace MyDashboard
{
    /// <summary>--desinstaller-test rapport dossier : un faux PC dans un dossier d'essai, un faux lancement avec Windows
    /// dans une clé d'essai, puis le vrai script de désinstallation. Rien de réel n'est touché.</summary>
    public static class UninstallTest
    {
        const string RegRoot = @"Software\MyDashboardTestDesinstaller\";

        public static void Run(string report, string dir)
        {
            var sb = new StringBuilder(); int ok = 0, n = 0;
            Action<bool, string> check = (c, name) => { n++; if (c) ok++; sb.AppendLine((c ? "OK    " : "ÉCHEC ") + name); };
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Func<string, string> P = rel => Path.Combine(dir, rel);
                Action<string> mk = rel => { Directory.CreateDirectory(Path.GetDirectoryName(P(rel))); File.WriteAllText(P(rel), "essai"); };
                mk(@"AppData\MyDashboard\settings.json"); mk(@"AppData\MyDashboard\Coffre\coffre.dat"); mk(@"AppData\Autre\garder.txt");
                mk(@"Local\MyDashboard\automate\a.json"); mk(@"Local\Garage\mods\m.rpf"); mk(@"Local\Programs\PasseMain\PasseMain.exe");
                mk(@"Temp\mydashboard-ocr-1.png"); mk(@"Temp\md-conv-1.png"); mk(@"Temp\Colis\abc\x.zip"); mk(@"Temp\MyDashboard-video-1\y.mp4");
                mk(@"Temp\autre.txt"); mk(@"Temp\md-pas-a-nous.txt");
                mk(@"Videos\MyDashboard\Rust\clip.mp4"); mk(@"Videos\Vacances\film.mp4");
                mk(@"Bureau\garder.txt"); Directory.CreateDirectory(P("EnvoyerVers"));
                mk(@"Telechargements\MyDashboard.exe"); mk(@"Telechargements\MyDashboard.exe.old"); mk(@"Telechargements\photo.jpg");
                var r = new Uninstall.Roots
                {
                    AppData = P("AppData"), LocalAppData = P("Local"), Temp = P("Temp"), Videos = P("Videos"), Desktop = P("Bureau"),
                    SendTo = P("EnvoyerVers"), Exe = P(@"Telechargements\MyDashboard.exe"), RegRoot = RegRoot, System = false,
                };
                using (var k = Registry.CurrentUser.CreateSubKey(RegRoot + @"Software\Microsoft\Windows\CurrentVersion\Run"))
                { k.SetValue("MyDashboard", "x"); k.SetValue("MyDashboard.Regie", "x"); k.SetValue("Autre", "x"); }

                var plan = Uninstall.Plan(r);
                Func<string, Uninstall.Item> find = t => plan.FirstOrDefault(i => string.Equals(i.Target, t, StringComparison.OrdinalIgnoreCase) || i.Target == t);
                check(find(P(@"AppData\MyDashboard")) != null && find(P(@"Local\MyDashboard")) != null, "Les deux dossiers de données sont trouvés");
                check(plan.Count(i => i.Kind == Uninstall.Kind.RunValue) == 2, "Les deux lancements avec Windows sont trouvés, pas celui d'un autre logiciel");
                check(find(P(@"Temp\mydashboard-ocr-1.png")) != null && find(P(@"Temp\md-conv-1.png")) != null && find(P(@"Temp\Colis")) != null && find(P(@"Temp\MyDashboard-video-1")) != null,
                    "Les fichiers temporaires de MyDashboard sont trouvés");
                check(find(P(@"Temp\autre.txt")) == null && find(P(@"Temp\md-pas-a-nous.txt")) == null, "Les fichiers temporaires des autres ne sont pas pris");
                var clips = find(P(@"Videos\MyDashboard"));
                check(clips != null && clips.Personal && !clips.Checked, "Les clips sont proposés, décochés au départ");
                check(plan.Where(i => i.Group == "Mes fichiers").All(i => !i.Checked) && plan.Count(i => i.Group == "Mes fichiers") == 3, "Garage et PasseMain aussi, décochés");
                check(find(P(@"Telechargements\MyDashboard.exe")) != null && find(P(@"Telechargements\MyDashboard.exe.old")) != null, "L'exe et sa vieille copie sont trouvés");
                check(find(P(@"AppData\MyDashboard")).Bytes > 0, "La taille est comptée");

                check(!Uninstall.SafeTarget(P("AppData"), r) && !Uninstall.SafeTarget(P("Temp"), r) && !Uninstall.SafeTarget(@"C:\Windows\notepad.exe", r) && !Uninstall.SafeTarget(@"C:\", r),
                    "Jamais un dossier racine ni un chemin hors des dossiers connus");
                plan.Add(new Uninstall.Item { Group = "Piège", Label = "piège", Target = @"C:\Windows\System32", Kind = Uninstall.Kind.Path });
                check(Uninstall.Job(plan, r, 1).IndexOf("System32", StringComparison.OrdinalIgnoreCase) < 0, "Un chemin hors des dossiers connus n'entre jamais dans la liste de travail");

                // MyDashboard qui ne se ferme pas : rien n'est effacé
                var self = Process.GetCurrentProcess().Id;
                check(RunJob(Uninstall.Job(plan, r, self), dir, "attente") == 2, "MyDashboard toujours ouvert : la fin abandonne");
                check(File.Exists(P(@"AppData\MyDashboard\settings.json")), "Si MyDashboard reste ouvert, rien n'est effacé");

                // le vrai passage, clips cochés, Garage et PasseMain non
                clips.Checked = true;
                var gone = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit") { UseShellExecute = false, CreateNoWindow = true });
                gone.WaitForExit(); int pid = gone.Id;
                check(RunJob(Uninstall.Job(plan, r, pid), dir, "vrai") == 0, "La fin se déroule");
                check(!Directory.Exists(P(@"AppData\MyDashboard")) && !Directory.Exists(P(@"Local\MyDashboard")), "Données effacées");
                check(!File.Exists(P(@"Temp\mydashboard-ocr-1.png")) && !Directory.Exists(P(@"Temp\Colis")), "Fichiers temporaires effacés");
                check(!File.Exists(P(@"Telechargements\MyDashboard.exe")) && !File.Exists(P(@"Telechargements\MyDashboard.exe.old")), "Le logiciel effacé");
                check(!Directory.Exists(P(@"Videos\MyDashboard")), "Clips effacés (cochés)");
                check(Directory.Exists(P(@"Local\Garage")) && Directory.Exists(P(@"Local\Programs\PasseMain")), "Garage et PasseMain gardés (décochés)");
                check(File.Exists(P(@"AppData\Autre\garder.txt")) && File.Exists(P(@"Temp\autre.txt")) && File.Exists(P(@"Temp\md-pas-a-nous.txt"))
                      && File.Exists(P(@"Videos\Vacances\film.mp4")) && File.Exists(P(@"Telechargements\photo.jpg")) && File.Exists(P(@"Bureau\garder.txt")),
                    "Tout le reste est intact (autres logiciels, vidéos, téléchargements)");
                using (var k = Registry.CurrentUser.OpenSubKey(RegRoot + @"Software\Microsoft\Windows\CurrentVersion\Run"))
                    check(k != null && k.GetValue("MyDashboard") == null && k.GetValue("MyDashboard.Regie") == null && k.GetValue("Autre") != null,
                        "Lancements avec Windows retirés, celui d'un autre logiciel gardé");
                check(Directory.GetFiles(Path.Combine(dir, "scripts")).Length == 0, "La liste de travail s'efface d'elle-même");
            }
            catch (Exception ex) { check(false, "EXCEPTION " + ex); }
            finally { try { Registry.CurrentUser.DeleteSubKeyTree(RegRoot.TrimEnd('\\'), false); } catch { } }
            sb.AppendLine(ok + "/" + n);
            File.WriteAllText(report, sb.ToString(), new UTF8Encoding(true));
        }

        static int RunJob(string text, string dir, string name)
        {
            var sd = Path.Combine(dir, "scripts"); Directory.CreateDirectory(sd);
            var f = Path.Combine(sd, name + ".txt");
            File.WriteAllText(f, text, new UTF8Encoding(false));
            int code = Uninstall.Finish(f);
            try { if (File.Exists(f)) File.Delete(f); } catch { }
            return code;
        }
    }
}
