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

                var sa = TSource.Of(a);
                check(Math.Abs(sa.Duration - 10) < 0.2 && sa.W == 1280 && sa.HasVideo && sa.Audio.Count == 2 && sa.Audio[1] == "Micro", "Lecture d'une vidéo : " + sa.Duration.ToString("0.00") + " s, " + sa.W + "×" + sa.H + ", pistes son : " + string.Join(", ", sa.Audio));
                var sb2 = TSource.Of(b);

                // ---- frise, forme d'onde, son à part
                var frames = Montage.Frames(a, sa.Duration, 12);
                check(frames.Count == 12 && frames.All(f => f != null && File.Exists(f)), "Frise : 12 images");
                var pk = Montage.Peaks(sa, 0);
                check(Math.Abs(pk.Length - 10 * Montage.PeaksPerSecond) <= 2 && pk.Max() > 0.1, "Forme d'onde : " + pk.Length + " points, crête " + pk.Max().ToString("0.00"));
                var snd = Montage.SoundFile(sa, 1);
                check(snd != null && File.Exists(snd) && new FileInfo(snd).Length > 1000, "Piste « Micro » à part pour l'aperçu");

                // ---- la frise elle-même
                var tl = new Timeline();
                tl.AddVideo(sa);
                check(tl.Clips.Count == 3 && tl.Tracks.Count == 3 && tl.Tracks[2].Name == "Micro", "Une vidéo posée : image + 2 sons liés, pistes " + string.Join(" / ", tl.Tracks.Select(x => x.Name)));
                var r1 = tl.Split(tl.Video[0], 3);
                var r2 = tl.Split(r1, 6);
                check(tl.Video.Count == 3 && tl.Clips.Count == 9 && Math.Abs(tl.Duration - 10) < 1e-6, "Ciseaux à 3 s et 6 s : 3 morceaux d'image, le son coupé avec");
                var before = tl.Clone();
                tl.Delete(r1);
                var lastSound = tl.Clips.First(c => !c.IsVideo && c.Stream == 1 && c.In > 5);
                check(Math.Abs(tl.Duration - 7) < 1e-6 && Math.Abs(lastSound.At - 3) < 1e-6 && Math.Abs(lastSound.In - 6) < 1e-6, "Supprimer le milieu : la suite se recolle (7 s), le son suit");
                check(Math.Abs(before.Duration - 10) < 1e-6 && before.Clips.Count == 9, "Annuler : l'état d'avant est intact");
                var cut = tl.Clone();
                tl.MoveVideo(tl.Video[1], 0);
                check(Math.Abs(tl.Video[0].In - 6) < 1e-6 && Math.Abs(tl.Video[0].At) < 1e-6 && Math.Abs(tl.Clips.First(c => !c.IsVideo && Math.Abs(c.In - 6) < 1e-6).At) < 1e-6, "Glisser un morceau devant : l'ordre change, son compris");
                tl = cut.Clone();
                tl.TrimLeft(tl.Video[0], 1);
                check(Math.Abs(tl.Duration - 6) < 1e-6 && Math.Abs(tl.Video[0].At) < 1e-6 && Math.Abs(tl.Video[1].At - 2) < 1e-6, "Tirer le bord gauche : 1 s de moins, tout reste collé");
                tl = cut.Clone();
                var mic = tl.Clips.First(c => c.Stream == 1 && c.At < 1);
                tl.Detach(mic);
                tl.MoveSound(mic, 2, mic.Track);
                check(tl.Group(mic).Count == 1 && Math.Abs(mic.At - 2) < 1e-6 && Math.Abs(tl.Video[0].At) < 1e-6, "Son détaché : il bouge seul, l'image ne bouge pas");
                tl.Unstack(mic);
                check(tl.Tracks[mic.Track].Name == "Micro 2", "Son posé par-dessus un autre : il passe sur « " + tl.Tracks[mic.Track].Name + " »");
                tl.Delete(mic); tl.Tidy();
                check(!tl.Tracks.Any(x => x.Name == "Micro 2"), "Piste vide retirée");
                check(tl.Video.Count == 2 && Math.Abs(tl.Duration - 7) < 1e-6, "Supprimer un son détaché : l'image reste");

                // ---- export : passage du milieu enlevé
                var o1 = Montage.OutName(a, "montage", ".mp4");
                double last = 0;
                Montage.Render(cut, o1, x => last = x, () => false);
                var v1 = ColisApp.Video.Probe(o1);
                check(Math.Abs(v1.Duration - 7) < 0.3 && v1.Width == 1280 && Tracks(ff, o1) == 1, "Export, 3 à 6 s enlevés : " + v1.Duration.ToString("0.00") + " s, les 2 pistes mélangées en 1");
                check(last >= 0.99, "Progression jusqu'à 100 %");

                // ---- autre vidéo (autre taille) + musique par-dessus
                var tl2 = cut.Clone();
                tl2.AddVideo(sb2);
                var music = new TSource { Path = b, Duration = sb2.Duration, Audio = new List<string> { "Musique" } };
                var mu = tl2.AddSound(music, 1); mu.Volume = 0.5;
                check(tl2.Tracks.Any(x => x.Name == "Musique") && Math.Abs(tl2.Duration - 13) < 1e-6, "Vidéo ajoutée au bout + musique : " + tl2.Duration + " s, pistes " + string.Join(" / ", tl2.Tracks.Select(x => x.Name)));
                var o2 = Montage.OutName(a, "montage", ".mp4");
                Montage.Render(tl2, o2, null, () => false);
                var v2 = ColisApp.Video.Probe(o2);
                check(o2 != o1 && Math.Abs(v2.Duration - 13) < 0.3 && v2.Width == 1280 && v2.HasAudio, "Export avec deux tailles et une musique : " + v2.Duration.ToString("0.00") + " s, " + v2.Width + "×" + v2.Height);

                // ---- volume
                var one = new Timeline(); one.AddVideo(sb2);
                var o3 = Montage.OutName(b, "v100", ".mp4"); Montage.Render(one, o3, null, () => false);
                foreach (var c in one.Clips) c.Volume = 2;
                var o4 = Montage.OutName(b, "v200", ".mp4"); Montage.Render(one, o4, null, () => false);
                double m3 = MeanVolume(ff, o3), m4 = MeanVolume(ff, o4);
                check(m4 - m3 > 4 && m4 - m3 < 8, "Volume à 200 % : " + m3.ToString("0.0") + " dB → " + m4.ToString("0.0") + " dB");
                foreach (var t in one.Tracks) t.Muted = true;
                var o5 = Montage.OutName(b, "muet", ".mp4"); Montage.Render(one, o5, null, () => false);
                check(Tracks(ff, o5) == 0, "Toutes les pistes coupées : vidéo sans son");

                // ---- annulation
                bool threw = false;
                var o6 = Montage.OutName(a, "annulé", ".mp4");
                try { Montage.Render(tl2, o6, null, () => true); } catch (OperationCanceledException) { threw = true; }
                check(threw && !File.Exists(o6) && !Directory.GetFiles(dir, "*.partiel*").Any(), "Annuler : rien ne reste");

                // ---- GIF
                var o7 = Montage.OutName(a, "GIF", ".gif");
                Montage.Gif(cut, 480, 15, o7, null, () => false);
                var gi = new FileInfo(o7);
                check(gi.Exists && gi.Length > 1000, "GIF du montage : " + (gi.Exists ? Library.Size(gi.Length) : "absent") + " (estimé " + Library.Size(Montage.GifEstimate(cut, 480, 15)) + ")");
                int videos = Directory.GetFiles(dir, "*.mp4").Length;

                // ---- bibliothèque + ménage, sur le dossier de test
                var s = CapSettings.Get();
                var keepFolder = s.Folder; var keepClean = s.CleanGb;
                try
                {
                    s.Folder = dir;
                    var items = Library.List(int.MaxValue);
                    check(items.Count == videos, "Bibliothèque : " + items.Count + " vidéos dans le dossier de test");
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

        static double MeanVolume(string ff, string f)
        {
            string err;
            Session.Run(ff, "-hide_banner -i \"" + f + "\" -map 0:a:0 -af volumedetect -f null -", 30000, out err);
            var m = System.Text.RegularExpressions.Regex.Match(err ?? "", @"mean_volume:\s*(-?[\d.]+)");
            return m.Success ? double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : -999;
        }

        static int Tracks(string ff, string file)
        {
            var probe = Path.Combine(Path.GetDirectoryName(ff), "ffprobe.exe");
            var psi = new System.Diagnostics.ProcessStartInfo(probe, "-v error -select_streams a -show_entries stream=index -of csv=p=0 \"" + file + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using (var p = System.Diagnostics.Process.Start(psi)) { var o = p.StandardOutput.ReadToEnd(); p.WaitForExit(); return o.Split('\n').Count(l => l.Trim().Length > 0); }
        }
    }
}
