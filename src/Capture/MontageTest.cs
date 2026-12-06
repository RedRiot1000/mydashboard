using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace MyDashboard.CaptureApp
{
    /// <summary>--montage-test rapport dossier : bibliothèque (jeu lu dans le nom, ménage), couper, assembler, GIF, frise.
    /// Fabrique ses propres vidéos de test dans le dossier, rien n'est affiché ni envoyé.</summary>
    public static class MontageTest
    {
        public static void Run(string outFile, string dir)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            try
            {
                Directory.CreateDirectory(dir);
                // ---- noms
                check(LibIndex.GameFromName("Rust 2026-12-06 21-44-12") == "Rust", "Jeu lu dans « Rust 2026-12-06 21-44-12 »");
                check(LibIndex.GameFromName("Counter-Strike 2 2026-12-06 21-44-12 (2)") == "Counter-Strike 2", "Jeu lu avec un numéro de doublon");
                check(LibIndex.GameFromName("Le raid de la base nord") == null && LibIndex.GameFromName("Enregistrement 2026-12-06 21-44-12") == null, "Pas de jeu pour un nom libre ou « Enregistrement »");

                // ---- vidéos de test : 10 s, 1280×720 60 i/s, deux pistes son (comme les pistes séparées)
                var ff = Session.FfmpegPath;
                var a = Path.Combine(dir, "Testjeu 2026-12-06 10-00-00.mp4");
                var b = Path.Combine(dir, "Autre 2026-12-06 11-00-00.mp4");
                string err;
                Session.Run(ff, "-hide_banner -loglevel error -y -f lavfi -i testsrc2=size=1280x720:rate=60:duration=10 -f lavfi -i sine=frequency=440:duration=10 -f lavfi -i sine=frequency=880:duration=10 "
                    + "-map 0:v -map 1:a -map 2:a -c:v libx264 -preset ultrafast -g 60 -pix_fmt yuv420p -c:a aac -metadata:s:a:0 title=Tout -metadata:s:a:1 title=Micro \"" + a + "\"", 60000, out err);
                Session.Run(ff, "-hide_banner -loglevel error -y -f lavfi -i testsrc=size=1920x1080:rate=30:duration=6 -f lavfi -i sine=frequency=220:duration=6 -c:v libx264 -preset ultrafast -pix_fmt yuv420p -c:a aac \"" + b + "\"", 60000, out err);
                check(File.Exists(a) && File.Exists(b), "Vidéos de test fabriquées");

                var pa = Piece.Of(a);
                check(Math.Abs(pa.Duration - 10) < 0.2 && pa.W == 1280 && pa.HasAudio, "Lecture d'une vidéo : " + pa.Duration.ToString("0.00") + " s, " + pa.W + "×" + pa.H);

                // ---- frise
                var frames = Montage.Frames(a, pa.Duration, 12);
                check(frames.Count == 12 && frames.All(f => f != null && File.Exists(f)), "Frise : 12 images");

                // ---- couper sans réencoder
                pa.Start = 2; pa.End = 6.5;
                var o1 = Montage.OutName(a, "coupé", ".mp4");
                double last = 0;
                Montage.Trim(pa, false, o1, x => last = x, () => false);
                var v1 = ColisApp.Video.Probe(o1);
                check(Math.Abs(v1.Duration - 4.5) <= 1.05, "Coupe rapide 2 → 6,5 s : " + v1.Duration.ToString("0.00") + " s (à une seconde près)");
                check(Tracks(ff, o1) == 2, "Coupe rapide : les 2 pistes son sont gardées");

                // ---- couper à l'image près
                var o2 = Montage.OutName(a, "coupé", ".mp4");
                check(o2 != o1, "Pas d'écrasement : " + Path.GetFileName(o2));
                Montage.Trim(pa, true, o2, null, () => false);
                var v2 = ColisApp.Video.Probe(o2);
                check(Math.Abs(v2.Duration - 4.5) < 0.15, "Coupe précise : " + v2.Duration.ToString("0.00") + " s");
                check(Tracks(ff, o2) == 2, "Coupe précise : les 2 pistes son sont gardées");

                // ---- assembler (tailles et images/s différentes)
                var pb = Piece.Of(b); pb.Start = 1; pb.End = 4;
                var o3 = Montage.OutName(a, "montage", ".mp4");
                last = 0;
                Montage.Join(new List<Piece> { pa, pb }, o3, x => last = x, () => false);
                var v3 = ColisApp.Video.Probe(o3);
                check(Math.Abs(v3.Duration - 7.5) < 0.3, "Bout à bout 4,5 s + 3 s : " + v3.Duration.ToString("0.00") + " s");
                check(v3.Width == 1280 && v3.Height == 720 && v3.HasAudio, "Bout à bout à la taille du premier, avec le son : " + v3.Width + "×" + v3.Height);
                check(last >= 0.99, "Progression jusqu'à 100 %");

                // ---- passage enlevé au milieu : deux morceaux de la même vidéo (« Couper ici »)
                var m1 = Piece.Of(a); m1.Start = 0; m1.End = 3;
                var m2 = Piece.Of(a); m2.Start = 6; m2.End = 10;
                var o6 = Montage.OutName(a, "montage", ".mp4");
                Montage.Join(new List<Piece> { m1, m2 }, o6, null, () => false);
                var v6 = ColisApp.Video.Probe(o6);
                check(Math.Abs(v6.Duration - 7) < 0.3, "Passage du milieu enlevé (3 à 6 s) : " + v6.Duration.ToString("0.00") + " s restent sur 10");

                // ---- annulation
                bool threw = false;
                var o4 = Montage.OutName(a, "annulé", ".mp4");
                try { Montage.Join(new List<Piece> { pa, pb }, o4, null, () => true); } catch (OperationCanceledException) { threw = true; }
                check(threw && !File.Exists(o4) && !Directory.GetFiles(dir, "*.partiel*").Any(), "Annuler : rien ne reste");

                // ---- GIF
                var o5 = Montage.OutName(a, "GIF", ".gif");
                Montage.Gif(pa, 480, 15, o5, null, () => false);
                var gi = new FileInfo(o5);
                check(gi.Exists && gi.Length > 1000, "GIF : " + (gi.Exists ? Library.Size(gi.Length) : "absent") + " (estimé " + Library.Size(Montage.GifEstimate(pa, 480, 15)) + ")");

                // ---- bibliothèque + ménage, sur le dossier de test
                var s = CapSettings.Get();
                var keepFolder = s.Folder; var keepClean = s.CleanGb;
                try
                {
                    s.Folder = dir;
                    var items = Library.List(int.MaxValue);
                    check(items.Count == 6, "Bibliothèque : " + items.Count + " vidéos dans le dossier de test");
                    var it = items.First(x => x.Path == a);
                    check(it.Game == "Testjeu", "Jeu de la vidéo : " + it.Game);
                    Library.MeasureDurations(items);
                    check(items.All(x => x.Duration > 0), "Durées mesurées et gardées");
                    LibIndex.Get(a).Fav = true;
                    items = Library.List(int.MaxValue);
                    s.CleanGb = 1;
                    var plan = Cleanup.Compute(s, items.Sum(x => x.Size) / 3, TimeSpan.Zero);
                    check(plan.Files.Count > 0 && !plan.Files.Contains(a), "Ménage : " + plan.Files.Count + " vidéo(s) à enlever, jamais le favori");
                    var oldest = items.Where(x => !x.Fav).OrderBy(x => x.When).First().Path;
                    check(plan.Files.Count == 0 || plan.Files[0] == oldest, "Ménage : la plus vieille d'abord");
                    s.CleanGb = 0;
                    check(Cleanup.Compute(s).Files.Count == 0, "Ménage éteint : rien à enlever");
                }
                finally { s.Folder = keepFolder; s.CleanGb = keepClean; }
            }
            catch (Exception ex) { ko++; sb.AppendLine("ÉCHEC exception : " + ex); }
            finally
            {
                try { foreach (var f in Directory.GetFiles(dir)) File.Delete(f); } catch { }
                LibIndex.Save();
            }
            sb.Insert(0, "Montage : " + ok + "/" + (ok + ko) + " réussis\r\n\r\n");
            File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(true));
        }

        static int Tracks(string ff, string file)
        {
            var probe = Path.Combine(Path.GetDirectoryName(ff), "ffprobe.exe");
            string err;
            var psi = new System.Diagnostics.ProcessStartInfo(probe, "-v error -select_streams a -show_entries stream=index -of csv=p=0 \"" + file + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using (var p = System.Diagnostics.Process.Start(psi)) { var o = p.StandardOutput.ReadToEnd(); p.WaitForExit(); err = null; return o.Split('\n').Count(l => l.Trim().Length > 0); }
        }
    }
}
