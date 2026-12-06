using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace MyDashboard.SystemeApp
{
    /// <summary>--systeme-test &lt;fichier&gt; : tests sans fenêtre (rien n'est éteint : seules les règles sont vérifiées).</summary>
    public static class SelfTest
    {
        public static void Run(string outFile)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            var t0 = DateTime.Now;
            try
            {
                // ------------------------------------------------------------------ programmateur
                int h, m;
                check(Planner.ParseTime("23:30", out h, out m) && h == 23 && m == 30 && Planner.ParseTime("1h", out h, out m) && h == 1 && m == 0
                    && Planner.ParseTime("7h45", out h, out m) && h == 7 && m == 45 && !Planner.ParseTime("25:00", out h, out m) && !Planner.ParseTime("abc", out h, out m), "Heures comprises (23:30, 1h, 7h45 ; 25:00 refusé)");
                var now = new DateTime(2026, 12, 6, 22, 0, 0);
                check(Planner.NextAt(23, 30, now) == new DateTime(2026, 12, 6, 23, 30, 0) && Planner.NextAt(1, 0, now) == new DateTime(2026, 12, 7, 1, 0, 0), "Heure passée → le lendemain");
                var p = new Plan { Trigger = Trigger.Delay, Due = now.AddMinutes(30) };
                check(!Planner.IsDue(p, now.AddMinutes(29), 0, false) && Planner.IsDue(p, now.AddMinutes(30), 0, false), "Délai : rien avant, action à l'heure");
                check(Planner.Describe(p, now) == "Extinction à 22:30 · dans 30 min", "Phrase : « " + Planner.Describe(p, now) + " »");
                var pr = new Plan { Action = PowerAction.Restart, Trigger = Trigger.AtTime, Due = new DateTime(2026, 12, 7, 1, 0, 0) };
                check(Planner.Describe(pr, now) == "Redémarrage à 01:00 (demain) · dans 3 h 00", "Phrase : « " + Planner.Describe(pr, now) + " »");

                var c = new Plan { Trigger = Trigger.NetworkCalm, CalmKBps = 150, CalmMinutes = 5 };
                Planner.Arm(c);
                bool d1 = Planner.IsDue(c, now, 5000, false);                       // ça télécharge
                bool d2 = Planner.IsDue(c, now.AddMinutes(1), 20, false);           // calme depuis maintenant
                bool d3 = Planner.IsDue(c, now.AddMinutes(4), 20, false);           // 3 min de calme
                bool d4 = Planner.IsDue(c, now.AddMinutes(5), 900, false);          // reprise : on repart de zéro
                bool d5 = Planner.IsDue(c, now.AddMinutes(6), 10, false);
                bool d6 = Planner.IsDue(c, now.AddMinutes(11), 10, false);          // 5 min de calme
                check(!d1 && !d2 && !d3 && !d4 && !d5 && d6, "Téléchargements finis : 5 min sous 150 Ko/s, et le compteur repart si ça reprend");
                var g = new Plan { Trigger = Trigger.ProcessGone, ProcessName = "x" };
                Planner.Arm(g);
                bool g1 = Planner.IsDue(g, now, 0, false), g2 = Planner.IsDue(g, now, 0, true), g3 = Planner.IsDue(g, now, 0, false);
                check(!g1 && !g2 && g3, "Programme fermé : seulement après l'avoir vu tourner");
                Planner.Disarm();
                check(Planner.ShutdownArgs(PowerAction.Shutdown, false) == "/s /t 0" && Planner.ShutdownArgs(PowerAction.Restart, true) == "/r /t 0 /f", "Commandes d'arrêt (/s, /r, /f)");
                Planner.DownloadKBps(); Thread.Sleep(1000); var k = Planner.DownloadKBps();
                check(k >= 0, "Débit reçu mesuré : " + k.ToString("0") + " Ko/s");
                var progs = Planner.WindowedPrograms();
                sb.AppendLine("(info) programmes avec une fenêtre : " + progs.Count + (progs.Count > 0 ? " (" + string.Join(", ", progs.Take(6).Select(x => x[1])) + ")" : ""));
                check(Planner.Running(System.Diagnostics.Process.GetCurrentProcess().ProcessName) && !Planner.Running("programme-qui-n-existe-pas"), "Repérer si un programme tourne");
                sb.AppendLine("(info) veille prolongée possible : " + Planner.HibernateAvailable);

                // ------------------------------------------------------------------ nouvelles conditions
                var st = new Plan { Trigger = Trigger.SteamDone };
                Planner.Arm(st);
                bool s1 = Planner.IsDue(st, now, 0, false), s2 = Planner.IsDue(st, now, 0, true), s3 = Planner.IsDue(st, now.AddSeconds(30), 0, false), s4 = Planner.IsDue(st, now.AddSeconds(40), 0, true),
                    s5 = Planner.IsDue(st, now.AddSeconds(50), 0, false), s6 = Planner.IsDue(st, now.AddSeconds(111), 0, false);
                check(!s1 && !s2 && !s3 && !s4 && !s5 && s6, "Steam : rien tant qu'il n'a pas téléchargé, puis 1 min sans téléchargement (le compteur repart s'il enchaîne)");
                check(Planner.Describe(st, now) == "Extinction quand Steam a fini de télécharger", "Phrase : « " + Planner.Describe(st, now) + " »");
                var steam = Planner.SteamDownloading();
                sb.AppendLine("(info) Steam télécharge en ce moment : " + (steam.Count == 0 ? "rien" : string.Join(", ", steam)));
                var wd = new Plan { Trigger = Trigger.WorkDone };
                Planner.Arm(wd);
                bool w1 = Planner.IsDue(wd, now, 0, true), w2 = Planner.IsDue(wd, now.AddSeconds(5), 0, false), w3 = Planner.IsDue(wd, now.AddSeconds(21), 0, false);
                check(!w1 && !w2 && w3, "Compression finie : 15 s après la fin du travail");
                var oldIdle = Planner.IdleSeconds;
                Planner.IdleSeconds = () => 1799;
                var id = new Plan { Trigger = Trigger.Idle, IdleMinutes = 30 };
                bool i1 = Planner.IsDue(id, now, 0, false);
                Planner.IdleSeconds = () => 1800;
                bool i2 = Planner.IsDue(id, now, 0, false);
                Planner.IdleSeconds = oldIdle;
                check(!i1 && i2 && Planner.IdleSeconds() >= 0, "Inactivité : au bout de 30 min sans clavier ni souris (là : " + Planner.IdleSeconds().ToString("0") + " s)");
                Planner.Disarm();

                // ------------------------------------------------------------------ gestionnaire des tâches
                TaskSampler.Sample(); Thread.Sleep(1200);
                var rows = TaskSampler.Sample();
                var mine = rows.FirstOrDefault(r => r.Pids.Contains(System.Diagnostics.Process.GetCurrentProcess().Id));
                check(rows.Count > 20 && rows.Sum(r => r.Ram) > 500L << 20, "Programmes lus : " + rows.Count + ", mémoire " + TaskSampler.Size(rows.Sum(r => r.Ram)) + ", processeur " + rows.Sum(r => r.Cpu).ToString("0") + " %");
                check(mine != null && mine.Protected && rows.Where(r => r.Name.Equals("csrss", StringComparison.OrdinalIgnoreCase)).All(r => r.Protected), "MyDashboard et Windows protégés (pas de bouton Fermer)");
                foreach (var r in rows.OrderByDescending(x => x.Ram).Take(5)) sb.AppendLine("   " + r.Label.PadRight(40) + TaskSampler.Size(r.Ram).PadRight(9) + r.Cpu.ToString("0.0").PadLeft(5) + " %   disque " + TaskSampler.Rate(r.Disk));
                // fermer : un vrai petit programme lancé pour l'occasion (ping long), arrêté de force car sans fenêtre
                var dummy = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ping", "-n 30 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true });
                Thread.Sleep(300);
                int gentle = TaskSampler.CloseGently(new[] { dummy.Id });
                int killed = TaskSampler.Kill(new[] { dummy.Id });
                Thread.Sleep(300);
                check(gentle == 0 && killed == 1 && !TaskSampler.AnyAlive(new[] { dummy.Id }), "Fermer : sans fenêtre rien à fermer proprement, « Forcer » l'arrête");

                // ------------------------------------------------------------------ mode jeu (sur un programme de test)
                GameMode.NoSave = true;
                var keep = GameMode.Settings.Apps.ToList(); var keepForce = GameMode.Settings.Force;
                var dummy2 = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ping", "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true });
                Thread.Sleep(300);
                GameMode.Settings.Apps = new List<GmApp> { new GmApp { Name = "PING", Label = "Ping de test" } };
                GameMode.Settings.Force = true;
                var msg = GameMode.Activate();
                bool gone = !TaskSampler.AnyAlive(new[] { dummy2.Id });
                check(gone && GameMode.Active && GameMode.Closed[0].Path.EndsWith("PING.EXE", StringComparison.OrdinalIgnoreCase), "Mode jeu : l'appli est coupée et son chemin retenu (" + msg + ")");
                string launched = null;
                var oldLaunch = GameMode.Launch;
                GameMode.Launch = path => launched = path;   // pas de vraie relance : ping ouvrirait une fenêtre
                var back = GameMode.Restore();
                GameMode.Launch = oldLaunch;
                check(!GameMode.Active && launched != null && launched.EndsWith("PING.EXE", StringComparison.OrdinalIgnoreCase) && back.StartsWith("1 appli relancée"), "Mode jeu : tout relancé (" + back + ")");
                GameMode.Settings.Apps = keep; GameMode.Settings.Force = keepForce;

                // ------------------------------------------------------------------ plantages
                var b = Crashes.Parse("Microsoft-Windows-WER-SystemErrorReporting", 1001, new[] { "0x00000116 (0xffffe00b, 0xfffff80, 0x0, 0x0)", @"C:\Windows\Minidump\120526-01.dmp", "abc" }, null);
                check(b.Cat == "bsod" && b.Title.Contains("VIDEO_TDR_FAILURE") && b.Detail.Contains("Minidump"), "Écran bleu lu : " + b.Title);
                var kp = Crashes.Parse("Microsoft-Windows-Kernel-Power", 41, new[] { "0", "0" }, null);
                var kp2 = Crashes.Parse("Microsoft-Windows-Kernel-Power", 41, new[] { "278", "0" }, null);
                check(kp.Cat == "coupure" && kp2.Cat == "bsod" && kp2.Code == "0x00000116", "Arrêt brutal (code 0) et écran bleu vu au redémarrage (278 = 0x116)");
                var a = Crashes.Parse("Application Error", 1000, new[] { "RustClient.exe", "1.0", "x", "nvwgf2umx.dll", "32.0", "x", "c0000005", "0x1", "0x1", "x", @"D:\Rust\RustClient.exe" }, "message");
                check(a.Cat == "appli" && a.Title == "RustClient a planté" && a.Explain.Contains("NVIDIA") && a.Explain.Contains("mémoire interdite") && a.Advice.Contains("NVIDIA") && a.AppPath == @"D:\Rust\RustClient.exe", "Jeu planté : cause (pilote NVIDIA) et code expliqués");
                check(Crashes.NormCode("c0000005") == "0xc0000005" && Crashes.NormCode("0xC0000409") == "0xc0000409" && Crashes.NormCode("-1073741819") == "0xc0000005", "Codes d'erreur normalisés");
                check(Crashes.ModuleHint("GameOverlayRenderer64.dll").Contains("Steam") && Crashes.ModuleHint("ntdll.dll").Contains("Windows") && Crashes.ModuleHint("bizarre.dll") == null, "Modules reconnus (overlay Steam, ntdll)");
                var hang = Crashes.Parse("Application Hang", 1002, new[] { "chrome.exe", "1.0", "123", "x", "y", @"C:\Program Files\Google\Chrome\chrome.exe" }, null);
                check(hang.Cat == "gel" && hang.AppPath.EndsWith("chrome.exe"), "Appli figée");
                check(Crashes.Parse("Microsoft-Windows-WHEA-Logger", 17, new string[0], null).Severity == 0 && Crashes.Parse("Microsoft-Windows-WHEA-Logger", 18, new string[0], null).Severity == 2, "Erreurs matérielles : corrigée = info, processeur = grave");
                check(Crashes.Parse("Bidule", 1, new string[0], null) == null, "Événement inconnu ignoré");
                check(Crashes.DiskNumber(@"Le périphérique \Device\Harddisk0\DR0 comporte un bloc défectueux.") == 0 && Crashes.DiskNumber("L’opération d’E/S … pour le disque 2 (nom d’objet") == 2 && Crashes.DiskNumber("rien") == -1, "Numéro du disque lu dans le message");
                var dn = Crashes.DiskNames();
                sb.AppendLine("(info) disques : " + string.Join(" ; ", dn.OrderBy(x => x.Key).Select(x => x.Key + " = " + x.Value)));
                var many = new List<CrashEvent> { a, a, a, Crashes.Parse("Application Error", 1000, new[] { "Discord.exe", "", "", "ntdll.dll", "", "", "c0000374" }, null) };
                var top = Crashes.TopApps(many);
                check(top.Count == 1 && top[0].StartsWith("RustClient : 3 plantages"), "Ce qui revient le plus : " + (top.Count > 0 ? top[0] : "rien"));

                var t = DateTime.Now;
                var errs = new List<string>();
                var real = Crashes.Read(90, errs);
                check(errs.Count == 0, "Journaux de Windows lus sans erreur (" + (int)(DateTime.Now - t).TotalMilliseconds + " ms)" + (errs.Count > 0 ? " — " + string.Join(" ; ", errs) : ""));
                sb.AppendLine("(info) sur 90 jours : " + real.Count + " événements — " + string.Join(", ", Crashes.Categories.Select(x => x[1] + " " + real.Count(e => e.Cat == x[0])).Where(s => !s.EndsWith(" 0"))));
                foreach (var e in real.Where(e => e.Severity > 0).Take(12)) sb.AppendLine("   " + e.When.ToString("dd/MM HH:mm") + "  " + e.Title + (e.Module != null ? "  [" + e.Module + "]" : "") + (e.Code != null ? "  " + e.Code : ""));
                foreach (var l in Crashes.TopApps(real)) sb.AppendLine("   >> " + l);
                var dumps = Crashes.Minidumps();
                sb.AppendLine("(info) minidumps : " + (dumps == null ? "dossier illisible" : dumps.Count.ToString()));
            }
            catch (Exception ex) { ko++; sb.AppendLine("EXCEPTION " + ex); }
            sb.AppendLine("Durée : " + (int)(DateTime.Now - t0).TotalMilliseconds + " ms");
            File.WriteAllText(outFile, ok + " OK, " + ko + " échec(s)\r\n\r\n" + sb, new UTF8Encoding(false));
        }
    }
}
