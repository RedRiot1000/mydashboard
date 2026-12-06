using System;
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
                Thread.Sleep(8000);
                double kept = b.Buffered;
                check(kept >= 5, "Tampon : " + kept.ToString("0.0") + " s gardées après 8 s (5 s demandées + marge)");
                var files = Directory.GetFiles(buf, "*.ts").Length;
                check(files <= s.ClipSeconds + 4, "Tampon tournant : " + files + " morceaux au plus (" + (s.ClipSeconds + 4) + " max)");
                clip = Path.Combine(dir, "test-clip.mp4");
                var tc = DateTime.Now;
                b.SaveClip(5, clip);
                sb.AppendLine("(info) clip écrit en " + (int)(DateTime.Now - tc).TotalMilliseconds + " ms");
                b.Stop();
                check(b.Error == null, "Tampon arrêté proprement" + (b.Error != null ? " — " + b.Error + " | " + b.Log : ""));
                Probe(clip, sb, check, 5, true);
                try { Directory.Delete(buf, true); } catch { }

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
