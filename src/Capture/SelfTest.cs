using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace MyDashboard.CaptureApp
{
    /// <summary>--enregistreur-test &lt;rapport&gt; &lt;dossier&gt; : capture du son, détection de l'encodeur, un enregistrement
    /// de 4 s et un clip de 5 s dans le dossier donné (effacés à la fin, rien n'est affiché).</summary>
    public static class SelfTest
    {
        public static void Run(string outFile, string dir)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            var t0 = DateTime.Now;
            var s = new CapSettings { Fps = 60, Quality = 1, PcSound = true, Mic = false, ClipSeconds = 5 };
            string rec = null, clip = null;
            try
            {
                // ------------------------------------------------------------------ son
                sb.AppendLine("(info) sortie audio : " + AudioTap.DefaultName(true) + " ; micro : " + (AudioTap.DefaultName(false) ?? "aucun"));
                using (var tap = AudioTap.Open(true))
                using (var ms = new MemoryStream())
                {
                    sb.AppendLine("(info) format : " + tap.Rate + " Hz, " + tap.Channels + " canaux, " + tap.Bits + " bits" + (tap.Float ? " flottants" : "") + " → " + tap.FfmpegFormat);
                    tap.Attach(ms);
                    Thread.Sleep(2000);
                    tap.Detach();
                    double sec = tap.Frames / (double)tap.Rate;
                    check(sec > 1.85 && sec < 2.15, "Son du PC : " + sec.ToString("0.00") + " s capturées en 2 s (silences comblés)");
                }

                // ------------------------------------------------------------------ encodeur
                var rep = new StringBuilder();
                var tt = DateTime.Now;
                var enc = Session.Detect(s, rep);
                sb.Append(rep);
                check(enc != null, "Encodeur : " + (enc == null ? "aucun" : enc.Label + (enc.Direct ? ", image envoyée directement à la carte" : ", image recopiée")) + " (" + (int)(DateTime.Now - tt).TotalMilliseconds + " ms)");
                if (enc == null) throw new Exception("pas d'encodeur, arrêt des tests");

                // ------------------------------------------------------------------ enregistrement
                Directory.CreateDirectory(dir);
                rec = Path.Combine(dir, "test-enregistrement.mp4");
                var ses = Session.Start(s, enc, false, rec);
                Thread.Sleep(4000);
                bool alive = ses.Running;
                ses.Stop();
                check(alive && ses.Error == null, "Enregistrement de 4 s sans erreur" + (ses.Error != null ? " — " + ses.Error + " | " + ses.Log : "") + (ses.Warning != null ? " (" + ses.Warning + ")" : ""));
                rec = ses.Output;
                Probe(rec, sb, check, 4, true);

                // ------------------------------------------------------------------ tampon de clips
                var buf = Path.Combine(dir, "tampon");
                var b = Session.Start(s, enc, true, buf);
                Thread.Sleep(2500);
                var early = Path.Combine(dir, "test-clip-tot.mp4");
                try { b.SaveClip(5, early); check(File.Exists(early), "Clip demandé avant la fin du premier morceau : écrit quand même"); }
                catch (Exception ex) { check(false, "Clip demandé avant la fin du premier morceau — " + ex.Message); }
                try { File.Delete(early); } catch { }
                Thread.Sleep(14000);
                double kept = b.Buffered;
                check(kept >= 5, "Tampon : " + kept.ToString("0.0") + " s gardées après 16 s (morceaux de " + s.Block + " s)");
                var files = Directory.GetFiles(buf, "*.ts").Length;
                sb.AppendLine("(info) santé du tampon : " + b.Health.Dup + " images répétées, " + b.Health.Drop + " perdues, " + b.Health.Jerks + " à-coup(s), " + b.Health.Stalls + " arrêt(s) en 16 s");
                check(b.Health.Stalls == 0 && b.Health.Jerks <= 1, "Tampon sain sur ce PC : pas de décrochage compté");
                check(files <= Session.BufferWrap(s), "Tampon tournant : " + files + " morceaux au plus (" + Session.BufferWrap(s) + " max)");
                clip = Path.Combine(dir, "test-clip.mp4");
                var tc = DateTime.Now;
                b.SaveClip(5, clip);
                sb.AppendLine("(info) clip écrit en " + (int)(DateTime.Now - tc).TotalMilliseconds + " ms");
                b.Stop();
                check(b.Error == null, "Tampon arrêté proprement" + (b.Error != null ? " — " + b.Error + " | " + b.Log : ""));
                Probe(clip, sb, check, 5, true);
                check(Directory.GetDirectories(buf).Length == 0, "Aucun dossier de préparation laissé dans le tampon");
                try { Directory.Delete(buf, true); } catch { }


                // ------------------------------------------------------------------ réglages du tampon (sans rien lancer)
                var c1 = new CapSettings { ClipSeconds = 30 };
                check(c1.Block == 5 && Session.BufferWrap(c1) == 8, "30 s en morceaux de 5 s : " + Session.BufferWrap(c1) + " morceaux");
                c1.BufferBlock = 1; check(Session.BufferWrap(c1) == 32, "Morceaux d'une seconde : " + Session.BufferWrap(c1));
                c1.BufferBlock = 60; check(c1.Block == 10, "Morceau borné à 10 s");
                c1.BufferBlock = 0; check(c1.Block == 5, "Réglage absent : 5 s");
                check(c1.BufferDir == Path.Combine(CapSettings.Dir, "tampon") && !c1.BufferFolderLost, "Dossier du tampon par défaut");
                c1.BufferFolder = dir;
                check(c1.BufferDir == Path.Combine(dir, "MyDashboard tampon"), "Dossier choisi : un sous-dossier à part, jamais le dossier lui-même");
                c1.BufferFolder = Path.Combine(dir, "n-existe-pas");
                check(c1.BufferFolderLost && c1.BufferDir == Path.Combine(CapSettings.Dir, "tampon"), "Dossier choisi introuvable : retour à l'emplacement habituel");

                // ------------------------------------------------------------------ santé du tampon (sans rien lancer)
                var tr = new BufferHealth.Tracker();
                var t1 = new DateTime(2026, 12, 13, 21, 0, 0);
                var seen = new List<string>();
                for (int k = 0; k < 20; k++) seen.Add(tr.Feed(t1.AddSeconds(k), 60 * k, k < 3 ? 40 * k : 80 + k, 60));
                check(seen.All(x => x == null), "Écran immobile (images répétées), démarrage et petites pertes : rien de compté");
                check(tr.Feed(t1.AddSeconds(20), 1200, 99 + 45, 60) == "jerk" && tr.Jerks == 1, "45 images perdues en une seconde à 60 i/s : un à-coup");
                check(tr.Feed(t1.AddSeconds(27), 1200, 144, 60) == "stall" && tr.Stalls == 1, "Plus rien pendant 7 s : le tampon s'est figé");
                check(tr.Feed(t1.AddSeconds(27 + 3600), 1200, 144, 60) == null && tr.Stalls == 1, "Une heure sans nouvelles : PC en veille, pas compté");
                var tl = new BufferHealth.Tracker();
                string got = null;
                for (int k = 0; k < 6; k++)
                    foreach (var l in new[] { "frame=" + (k * 60), "dup_frames=" + (k * 60), "drop_frames=" + (k == 5 ? 40 : 0), "speed=1x", "progress=continue" })
                    { var r1 = tl.Line(l, t1.AddSeconds(k), 60); if (r1 != null) got = r1; }
                check(got == "jerk" && tl.Drop == 40 && tl.Dup == 300, "Lignes de progression de ffmpeg lues");
                check(BufferHealth.Message(new BufDay { Jerks = 2 }) == null && !BufferHealth.Worth(new BufDay()), "Deux à-coups isolés : rien de signalé");
                var bm = BufferHealth.Message(new BufDay { Stalls = 2, Jerks = 4, Crashes = 1, LastAt = "21:14" });
                check(bm != null && bm.Contains("7 fois") && bm.Contains("21h14") && bm.Contains("figé 2 fois") && bm.Contains("arrêté tout seul 1 fois"), "Phrase de santé du tampon");

                // ------------------------------------------------------------------ autres logiciels de clips
                check(Rivals.Find(new[] { "chrome", "nvcontainer", "SteelSeriesGG", "AMDRSServ", "RadeonSoftware", "steam" }, false).Count == 0, "Pilotes et logiciels sans tampon : rien de signalé");
                var rf = Rivals.Find(new[] { "nvsphelper64", "NVIDIA Share", "SteelSeriesCaptureSvc", "explorer" }, true);
                check(rf.Count == 3 && rf[0] == "NVIDIA (Instant Replay)" && rf[1] == "SteelSeries Moments", "NVIDIA, Moments et Game Bar reconnus, chacun une fois : " + string.Join(" | ", rf));
                check(Rivals.Message(new List<string>()) == null && Rivals.Message(rf).Contains("sont ouverts") && Rivals.Message(new List<string> { "OBS" }).StartsWith("OBS est ouvert"), "Phrase d'alerte");
                sb.AppendLine("(info) autres logiciels de clips ouverts ici : " + (Rivals.Running().Count == 0 ? "aucun" : string.Join(", ", Rivals.Running())));

                sb.AppendLine("(info) premier plan : " + (Session.ForegroundName() ?? "rien"));
                check(Session.Clean("Rust™: Edition?") == "Rust  Edition", "Nom de fichier nettoyé");
            }
            catch (Exception ex) { ko++; sb.AppendLine("EXCEPTION " + ex); }
            finally
            {
                foreach (var f in new[] { rec, clip }) if (f != null) try { File.Delete(f); } catch { }
            }
            sb.AppendLine("Durée : " + (int)(DateTime.Now - t0).TotalMilliseconds + " ms");
            File.WriteAllText(outFile, ok + " OK, " + ko + " échec(s)\r\n\r\n" + sb, new UTF8Encoding(false));
        }

        static void Probe(string f, StringBuilder sb, Action<bool, string> check, double want, bool audio)
        {
            if (f == null || !File.Exists(f)) { check(false, "Fichier écrit : rien"); return; }
            var probe = ColisApp.Video.Tool("ffprobe");
            string outp;
            var psi = new System.Diagnostics.ProcessStartInfo(probe, "-v error -show_entries stream=codec_type,codec_name,width,height,start_time,duration,nb_frames -show_entries format=duration -of compact \"" + f + "\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var p = System.Diagnostics.Process.Start(psi)) { outp = p.StandardOutput.ReadToEnd(); p.WaitForExit(15000); }
            sb.AppendLine("(info) " + Path.GetFileName(f) + " — " + (new FileInfo(f).Length / 1024) + " Ko");
            foreach (var l in outp.Split('\n').Where(x => x.Trim().Length > 0)) sb.AppendLine("   " + l.Trim());
            var info = ColisApp.Video.Probe(f);
            check(info != null && info.Duration > want - 1.2 && info.Duration < want + 2.2, Path.GetFileName(f) + " : " + (info == null ? "illisible" : info.Duration.ToString("0.00") + " s, " + info.Width + "×" + info.Height + ", " + info.Fps.ToString("0") + " i/s"));
            if (audio) check(info != null && info.HasAudio, Path.GetFileName(f) + " : son présent");
        }
    }
}
