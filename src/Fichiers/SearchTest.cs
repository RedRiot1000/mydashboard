using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace MyDashboard.FichiersApp
{
    /// <summary>--recherche-test rapport dossier [lecteur] : index et recherche dans un dossier de test ; le lecteur donné (ex. C:) est seulement lu, pour mesurer la vitesse.</summary>
    public static class SearchTest
    {
        public static void Run(string outFile, string dir, string drive)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            var ct = CancellationToken.None;
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                var root = Path.Combine(dir, "racine");
                Directory.CreateDirectory(Path.Combine(root, @"Documents\Factures"));
                Directory.CreateDirectory(Path.Combine(root, @"Vidéos\Clips"));
                Directory.CreateDirectory(Path.Combine(root, @"Jeux\Rust"));
                Action<string, int> mk = (rel, bytes) => File.WriteAllBytes(Path.Combine(root, rel), new byte[bytes]);
                mk(@"Documents\Factures\Facture EDF Mars.pdf", 1200);
                mk(@"Documents\Factures\facture free.PDF", 800);
                mk(@"Documents\Écran de veille.txt", 10);
                mk(@"Documents\notes.txt", 20);
                mk(@"Vidéos\Clips\clip boss.mp4", 5000);
                mk(@"Vidéos\Clips\clip boss.mkv", 4000);
                mk(@"Jeux\Rust\facture.cfg", 5);
                mk(@"Jeux\Rust\Rust.exe", 3000);

                var ix = FileIndex.Build(new[] { root }, null, ct);
                check(ix.Count == 15 && ix.Roots.Count == 1, "Lecture du dossier : " + ix.Count + " éléments (1 racine + 6 dossiers + 8 fichiers)");
                Func<string, string, List<FoundItem>> find = (q, kind) =>
                {
                    int total;
                    var l = Search.Run(ix, q, kind, "pertinence", 500, out total, ct);
                    return l;
                };
                var f = find("facture", "");
                check(f.Count == 4 && f.Any(x => x.IsDir && x.Name == "Factures"), "« facture » : 3 fichiers + le dossier Factures (majuscules ignorées)");
                check(f[0].Name == "facture.cfg", "Pertinence : le nom exact d'abord (" + f[0].Name + "), puis ceux qui commencent par le mot");
                var pdf = find("facture *.pdf", "");
                check(pdf.Count == 2 && pdf.All(x => x.Name.ToLowerInvariant().EndsWith(".pdf")), "« facture *.pdf » : les 2 PDF");
                check(find("ext:mp4;mkv", "").Count == 2 && find("clip ext:mp4", "").Count == 1, "ext:mp4;mkv et mots combinés");
                check(find("ecran", "").Count == 1 && find("ÉCRAN veille", "").Count == 1, "Accents ignorés (« ecran » trouve « Écran de veille »)");
                check(find("facture", "d").Count == 1 && find("facture", "f").Count == 3, "Filtres Dossiers / Fichiers");
                var full = find("clip boss.mp4", "")[0];
                check(full.Path == Path.Combine(root, @"Vidéos\Clips\clip boss.mp4") && full.Size == 5000 && !full.IsDir, "Chemin complet et taille : " + full.Path.Substring(dir.Length));
                check(find("", "").Count == 0 && find("introuvable", "").Count == 0, "Recherche vide ou sans résultat");

                // enregistrement
                var bin = Path.Combine(dir, "index.bin");
                ix.Save(bin);
                var back = FileIndex.Load(bin);
                bool same = back != null && back.Count == ix.Count && Enumerable.Range(0, ix.Count).All(i => back.FullPath(i) == ix.FullPath(i) && back.Item(i).Size == ix.Item(i).Size);
                check(same && back.Roots[0] == ix.Roots[0], "Index enregistré puis relu à l'identique (" + new FileInfo(bin).Length + " octets)");
                File.WriteAllText(bin, "abîmé");
                check(FileIndex.Load(bin) == null, "Index abîmé : ignoré (il sera relu)");

                // suivi en direct
                Search.Index = ix;
                Search.StartWatch();
                mk(@"Documents\Factures\facture nouvelle.pdf", 50);
                File.Move(Path.Combine(root, @"Documents\notes.txt"), Path.Combine(root, @"Documents\notes renommées.txt"));
                File.Delete(Path.Combine(root, @"Documents\Factures\facture free.PDF"));
                var sw = Stopwatch.StartNew();
                List<FoundItem> live = null;
                while (sw.ElapsedMilliseconds < 5000)
                {
                    Thread.Sleep(200);
                    live = find("facture", "");
                    if (live.Any(x => x.Name == "facture nouvelle.pdf") && !live.Any(x => x.Name == "facture free.PDF")) break;
                }
                check(live.Any(x => x.Name == "facture nouvelle.pdf") && !live.Any(x => x.Name == "facture free.PDF") && live.Count == 4, "Fichier créé puis supprimé : vu tout de suite sans relire le disque");
                check(find("notes", "").Count == 1 && find("notes", "")[0].Name == "notes renommées.txt", "Fichier renommé : seul le nouveau nom reste");

                // jonction (boucle) : pas suivie
                var junc = Path.Combine(root, @"Jeux\boucle");
                var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + junc + "\" \"" + root + "\"") { CreateNoWindow = true, UseShellExecute = false });
                p.WaitForExit();
                if (Directory.Exists(junc))
                {
                    var ix2 = FileIndex.Build(new[] { root }, null, ct);
                    check(ix2.Count == ix.Count - 1 + 1 + 1, "Jonction vers un dossier parent : listée mais pas parcourue (" + ix2.Count + " éléments)");
                    Directory.Delete(junc);
                }

                // vrai disque : seulement lu
                if (!string.IsNullOrEmpty(drive))
                {
                    GC.Collect();
                    long mem0 = GC.GetTotalMemory(true);
                    sw.Restart();
                    var real = FileIndex.Build(new[] { drive.TrimEnd('\\') + "\\" }, null, ct);
                    long build = sw.ElapsedMilliseconds;
                    long mem = GC.GetTotalMemory(true) - mem0;
                    var times = new List<string>();
                    foreach (var q in new[] { "notepad", "e", "*.dll", "rapport 2025", "zzqqxx" })
                    {
                        sw.Restart();
                        int total;
                        Search.Run(real, q, "", "pertinence", 500, out total, ct);
                        times.Add("« " + q + " » " + total.ToString("N0") + " en " + sw.ElapsedMilliseconds + " ms");
                    }
                    var tmp = Path.Combine(dir, "reel.bin");
                    sw.Restart(); real.Save(tmp); long save = sw.ElapsedMilliseconds;
                    sw.Restart(); var rl = FileIndex.Load(tmp); long load = sw.ElapsedMilliseconds;
                    check(real.Count > 10000 && rl != null && rl.Count == real.Count,
                        "Disque " + drive + " lu (lecture seule) : " + real.Count.ToString("N0") + " éléments en " + (build / 1000.0).ToString("0.0") + " s, " + (mem / 1048576) + " Mo en mémoire, fichier "
                        + (new FileInfo(tmp).Length / 1048576) + " Mo (écrit en " + save + " ms, relu en " + load + " ms) ; " + string.Join(" ; ", times));
                    File.Delete(tmp);
                }
            }
            catch (Exception ex) { ko++; sb.AppendLine("ÉCHEC exception : " + ex); }
            sb.Insert(0, "Recherche de fichiers : " + ok + "/" + (ok + ko) + " réussis\r\n\r\n");
            File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(true));
        }
    }
}
