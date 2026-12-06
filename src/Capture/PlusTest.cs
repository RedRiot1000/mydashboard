using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace MyDashboard.CaptureApp
{
    /// <summary>--capture-plus-test rapport dossier : écrans, cible recadrée, jeux, son par programme, pistes séparées,
    /// micro à la touche (enregistrements de quelques secondes dans le dossier, effacés à la fin, rien n'est affiché).</summary>
    public static class PlusTest
    {
        public static void Run(string outFile, string dir)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            string rec = null, clip = null;
            try
            {
                // ---- écrans
                var outs = Screens.List();
                check(outs.Count > 0, "Écrans vus par la carte graphique : " + string.Join(" ; ", outs.Select(o => o.Index + "=" + o.Device + " " + o.Bounds)));
                var o0 = outs[0];
                var s = new CapSettings { Fps = 60, Quality = 1, PcSound = true, Mic = false, ClipSeconds = 5, Source = "region", Region = new[] { o0.Bounds.X + 101, o0.Bounds.Y + 51, 801, 601 } };
                var t = Screens.Resolve(s);
                check(t.Output == o0.Index && t.X == 101 && t.Y == 51 && t.W == 800 && t.H == 600 && t.OutH == 0, "Zone : recadrage pair " + t.W + "×" + t.H + " à " + t.X + "," + t.Y);
                s.Scale = 480;
                t = Screens.Resolve(s);
                check(t.OutH == 480 && t.OutW == 640, "Taille de sortie : " + t.OutW + "×" + t.OutH);
                s.Source = "window"; s.WindowExe = "programme-qui-n-existe-pas";
                t = Screens.Resolve(s);
                check(t.W == 0 && t.Note != null, "Fenêtre introuvable : tout l'écran (" + t.Note + ")");
                var wins = Screens.Windows();
                sb.AppendLine("(info) fenêtres : " + string.Join(", ", wins.Select(w => w.Exe).Take(12)));

                // ---- jeux
                var cs = new CapSettings();
                check(GameWatch.IsGame(new Screens.Win { Exe = "RustClient", Path = @"D:\SteamLibrary\steamapps\common\Rust\RustClient.exe" }, cs), "Jeu Steam reconnu");
                check(!GameWatch.IsGame(new Screens.Win { Exe = "steamwebhelper", Path = @"C:\Program Files (x86)\Steam\bin\cef\steamwebhelper.exe" }, cs), "Le navigateur de Steam n'est pas un jeu");
                cs.GameSkip.Add("RustClient");
                check(!GameWatch.IsGame(new Screens.Win { Exe = "RustClient", Path = @"D:\SteamLibrary\steamapps\common\Rust\RustClient.exe" }, cs), "Jeu ignoré à la main");
                cs.GameExtra.Add("monjeu");
                check(GameWatch.IsGame(new Screens.Win { Exe = "monjeu", Path = @"C:\Jeux\monjeu.exe" }, cs), "Jeu ajouté à la main");
                var g = GameWatch.Find(new CapSettings());
                sb.AppendLine("(info) jeu en cours : " + (g != null ? g.Exe : "aucun"));

                // ---- son par programme
                int me = Process.GetCurrentProcess().Id;
                using (var tap = AudioTap.OpenProcess(me, false))
                using (var ms = new MemoryStream())
                {
                    tap.Attach(ms); Thread.Sleep(2000); tap.Detach();
                    double sec = tap.Frames / (double)tap.Rate;
                    check(sec > 1.8 && sec < 2.2, "Son de tout le PC sauf un programme : " + sec.ToString("0.00") + " s en 2 s (" + tap.Rate + " Hz, " + tap.Channels + " canaux, " + tap.FfmpegFormat + ")");
                }
                using (var tap = AudioTap.OpenProcess(me, true))
                using (var ms = new MemoryStream())
                {
                    tap.Attach(ms); Thread.Sleep(2000); tap.Detach();
                    double sec = tap.Frames / (double)tap.Rate;
                    check(sec > 1.8 && sec < 2.2, "Son d'un seul programme (muet ici) : " + sec.ToString("0.00") + " s de silence comblé");
                }
                int dpid = AudioPlan.DiscordRoot();
                sb.AppendLine("(info) Discord : " + (dpid != 0 ? "lancé, processus principal " + dpid : "pas lancé"));
                check(!AudioPlan.Held("F24") && !AudioPlan.Held("") && Hotkeys.Normalize("mouse4") == "Mouse4", "Touche « appuyer pour parler » lue sans erreur");

                // ---- enregistrement recadré, réduit, pistes séparées, micro coupé (touche jamais tenue)
                var enc = Session.Encoder(CapSettings.Get()) ?? Session.Detect(new CapSettings(), null);
                if (enc == null) throw new Exception("pas d'encodeur");
                bool mic = AudioTap.DefaultName(false) != null;
                var rs = new CapSettings { Fps = 30, Quality = 0, PcSound = true, Mic = mic, MicMode = "ptt", PttKey = "F24", SplitTracks = true, DiscordTrack = true,
                    Source = "region", Region = new[] { o0.Bounds.X + 100, o0.Bounds.Y + 100, 960, 540 }, Scale = 360, ClipSeconds = 5 };
                Directory.CreateDirectory(dir);
                rec = Path.Combine(dir, "test-plus.mp4");
                var ses = Session.Start(rs, enc, false, rec);
                Thread.Sleep(4000);
                bool alive = ses.Running;
                var tracks = ses.Tracks.ToList();
                ses.Stop();
                rec = ses.Output;
                check(alive && ses.Error == null, "Enregistrement 4 s" + (ses.Error != null ? " — " + ses.Error + " | " + ses.Log : "") + (ses.Warning != null ? " (" + ses.Warning + ")" : ""));
                var info = Streams(rec);
                sb.AppendLine("(info) pistes annoncées : " + string.Join(", ", tracks));
                foreach (var l in info) sb.AppendLine("   " + l);
                int audio = info.Count(l => l.Contains("codec_type=audio"));
                int want = 1 + (tracks.Count > 1 ? tracks.Count - 1 : 0);
                check(audio == tracks.Count && audio == want, "Pistes son dans le fichier : " + audio + " (" + string.Join(", ", tracks) + ")");
                check(info.Any(l => l.Contains("width=640") && l.Contains("height=360")), "Image recadrée puis réduite en 640×360");
                if (mic && tracks.Contains("Micro"))
                {
                    double vol = MeanVolume(rec, tracks.IndexOf("Micro"));
                    check(vol < -80, "Micro coupé tant que la touche n'est pas tenue : " + vol.ToString("0.0") + " dB");
                }

                // ---- clip depuis le tampon : les pistes restent
                var buf = Path.Combine(dir, "tampon-plus");
                var b = Session.Start(rs, enc, true, buf);
                Thread.Sleep(7000);
                clip = Path.Combine(dir, "test-plus-clip.mp4");
                b.SaveClip(5, clip);
                b.Stop();
                var ci = Streams(clip);
                int ca = ci.Count(l => l.Contains("codec_type=audio"));
                check(ca == audio, "Clip : " + ca + " piste(s) son gardée(s)" + (b.Error != null ? " — " + b.Error : ""));
                try { Directory.Delete(buf, true); } catch { }

                // ---- un ffmpeg laissé par un ancien MyDashboard (parent disparu) qui écrit encore dans le tampon
                Directory.CreateDirectory(buf);
                var ffm = Session.FfmpegPath;
                var cmd = Process.Start(new ProcessStartInfo("cmd.exe", "/c start \"\" /b \"" + ffm + "\" -hide_banner -loglevel error -re -f lavfi -i anullsrc=r=48000 -t 120 -metadata title=md-capture-orphelin -f mpegts \"" + Path.Combine(buf, "orphelin.ts") + "\"")
                    { UseShellExecute = false, CreateNoWindow = true });
                cmd.WaitForExit(5000);
                Thread.Sleep(1500);
                Func<List<int>> orphans = () =>
                {
                    var l = new List<int>();
                    using (var q = new System.Management.ManagementObjectSearcher("SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name='ffmpeg.exe'"))
                        foreach (System.Management.ManagementObject p in q.Get())
                            using (p) if (((p["CommandLine"] as string) ?? "").Contains("md-capture-orphelin")) l.Add(Convert.ToInt32(p["ProcessId"]));
                    return l;
                };
                var before = orphans();
                var ob = Session.Start(rs, enc, true, buf);
                var after = orphans();
                check(before.Count == 1 && after.Count == 0, "Ancien ffmpeg orphelin arrêté au lancement du tampon (" + before.Count + " avant, " + after.Count + " après)");
                bool inJob = false;
                using (var q = new System.Management.ManagementObjectSearcher("SELECT ProcessId, ParentProcessId, CommandLine FROM Win32_Process WHERE Name='ffmpeg.exe'"))
                    foreach (System.Management.ManagementObject p in q.Get())
                        using (p)
                            if (Convert.ToInt32(p["ParentProcessId"]) == me && (((p["CommandLine"] as string) ?? "").Contains(buf)))
                                try { using (var pr = Process.GetProcessById(Convert.ToInt32(p["ProcessId"]))) inJob = ChildJob.Has(pr); } catch { }
                check(inJob, "Le ffmpeg du tampon est rattaché à MyDashboard (il s'arrête avec lui)");
                Thread.Sleep(4000);
                var oclip = Path.Combine(dir, "test-plus-orphelin.mp4");
                string oerr = null;
                try { ob.SaveClip(3, oclip); } catch (Exception ex) { oerr = ex.Message; }
                ob.Stop();
                check(oerr == null && File.Exists(oclip), "Clip après ménage de l'orphelin" + (oerr != null ? " — " + oerr : ""));
                foreach (var pid in orphans()) try { Process.GetProcessById(pid).Kill(); } catch { }
                try { File.Delete(oclip); Directory.Delete(buf, true); } catch { }

                // ---- au-delà de 60 images/s, si l'écran le permet
                int hz = Screens.Refresh(o0.Index);
                sb.AppendLine("(info) fréquence de l'écran 1 : " + hz + " Hz");
                if (hz > 61)
                {
                    int fast = new[] { 240, 200, 165, 144, 120, 100, 90, 75 }.First(f => f <= hz + 1);
                    var fs = new CapSettings { Fps = fast, Quality = 1, PcSound = true, Mic = false, Source = "screen", Screen = o0.Index, ClipSeconds = 4 };
                    var fb = Session.Start(fs, enc, true, buf);
                    Thread.Sleep(6000);
                    var fclip = Path.Combine(dir, "test-plus-rapide.mp4");
                    fb.SaveClip(4, fclip);
                    fb.Stop();
                    var fi = ColisApp.Video.Probe(fclip);
                    check(Math.Abs(fi.Fps - fast) < 2, "Clip à " + fast + " i/s : le fichier est à " + fi.Fps.ToString("0.#") + " i/s" + (fb.Error != null ? " — " + fb.Error : ""));
                    try { File.Delete(fclip); Directory.Delete(buf, true); } catch { }
                }
            }
            catch (Exception ex) { ko++; sb.AppendLine("EXCEPTION " + ex); }
            finally { foreach (var f in new[] { rec, clip }) if (f != null) try { File.Delete(f); } catch { } }
            File.WriteAllText(outFile, ok + " OK, " + ko + " échec(s)\r\n\r\n" + sb, new UTF8Encoding(false));
        }

        static System.Collections.Generic.List<string> Streams(string f)
        {
            var l = new System.Collections.Generic.List<string>();
            if (f == null || !File.Exists(f)) return l;
            var psi = new ProcessStartInfo(ColisApp.Video.Tool("ffprobe"), "-v error -show_entries stream=index,codec_type,codec_name,width,height:stream_tags=title -of compact \"" + f + "\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var p = Process.Start(psi)) { var o = p.StandardOutput.ReadToEnd(); p.WaitForExit(15000); l.AddRange(o.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0)); }
            return l;
        }

        static double MeanVolume(string f, int audioIndex)
        {
            string err;
            Session.Run(ColisApp.Video.Tool("ffmpeg"), "-hide_banner -i \"" + f + "\" -map 0:a:" + audioIndex + " -af volumedetect -f null -", 30000, out err);
            var m = Regex.Match(err ?? "", @"mean_volume:\s*(-?[\d.]+|-inf)");
            if (!m.Success) return 0;
            return m.Groups[1].Value == "-inf" ? -999 : double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
