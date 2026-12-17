using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace MyDashboard.ColisApp
{
    /// <summary>Ce qu'on sait d'une vidéo (lu par ffprobe).</summary>
    public class VideoInfo
    {
        public string Path;
        public double Duration;     // secondes
        public int Width, Height;
        public double Fps;
        public bool HasAudio;
        public long Size;
    }

    /// <summary>Réglages calculés pour tenir dans la taille visée.</summary>
    public class VideoPlan
    {
        public double Start, Length;        // secondes
        public int VideoKbps, AudioKbps;
        public int Height;                  // 0 = taille d'origine
        public double Fps;                  // 0 = d'origine
        public string Error;                // impossible (trop long pour la taille)
        public string Quality;              // « excellente », « bonne »…
    }

    /// <summary>Compression vidéo par ffmpeg, en deux passes pour tomber juste sous une taille (10 Mo pour Discord…).</summary>
    public static class Video
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        public static readonly string[] Extensions = { ".mp4", ".mkv", ".mov", ".avi", ".webm", ".wmv", ".flv", ".m4v", ".ts", ".mpg", ".mpeg", ".3gp" };
        public static bool IsVideo(string path) { return Extensions.Contains(System.IO.Path.GetExtension(path ?? "").ToLowerInvariant()); }

        // =============================================================== ffmpeg

        public static string ToolDir { get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard", "ffmpeg"); } }

        /// <summary>Chemin de ffmpeg.exe / ffprobe.exe : le nôtre, sinon celui du PATH ; null s'il manque.</summary>
        public static string Tool(string name)
        {
            var mine = System.IO.Path.Combine(ToolDir, name + ".exe");
            if (File.Exists(mine)) return mine;
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                try
                {
                    if (dir.Trim().Length == 0) continue;
                    var p = System.IO.Path.Combine(dir.Trim().Trim('"'), name + ".exe");
                    if (File.Exists(p)) return p;
                }
                catch { }
            }
            return null;
        }

        public static bool Ready { get { return Tool("ffmpeg") != null && Tool("ffprobe") != null; } }

        // archive, puis l'adresse où le même site annonce son empreinte
        static readonly string[][] Sources =
        {
            new[] { "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip", "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/checksums.sha256" },
            new[] { "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip", "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip.sha256" },
        };

        /// <summary>Télécharge ffmpeg une fois (version libre officielle compilée pour Windows) et n'en garde que ffmpeg.exe et ffprobe.exe.</summary>
        public static void Install(Action<long, long> progress, Func<bool> cancelled)
        {
            Directory.CreateDirectory(ToolDir);
            Exception last = null;
            foreach (var source in Sources)
            {
                var url = source[0];
                var zip = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MyDashboard-ffmpeg-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".zip");
                try
                {
                    string sum;
                    using (var wc = new WebClient()) { wc.Headers[HttpRequestHeader.UserAgent] = "MyDashboard/" + AppInfo.Version; sum = Updater.HashIn(wc.DownloadString(source[1]), url.Substring(url.LastIndexOf('/') + 1)); }
                    Download(url, zip, progress, cancelled);
                    if (!Updater.SameHash(zip, sum)) throw new Exception("archive abîmée ou incomplète, réessaie");
                    using (var z = ZipFile.OpenRead(zip))
                    {
                        foreach (var name in new[] { "ffmpeg.exe", "ffprobe.exe" })
                        {
                            var e = z.Entries.FirstOrDefault(x => x.FullName.Replace('\\', '/').EndsWith("/bin/" + name, StringComparison.OrdinalIgnoreCase));
                            if (e == null) throw new Exception(name + " absent de l'archive");
                            var dst = System.IO.Path.Combine(ToolDir, name);
                            var tmp = dst + ".tmp";
                            e.ExtractToFile(tmp, true);
                            var head = new byte[2];
                            using (var f = File.OpenRead(tmp)) f.Read(head, 0, 2);
                            if (head[0] != 'M' || head[1] != 'Z') throw new Exception(name + " illisible");
                            if (File.Exists(dst)) File.Delete(dst);
                            File.Move(tmp, dst);
                        }
                    }
                    return;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { last = ex; }
                finally { try { if (File.Exists(zip)) File.Delete(zip); } catch { } }
            }
            throw new Exception("Téléchargement de ffmpeg impossible (" + (last != null ? last.Message : "?") + ")");
        }

        static void Download(string url, string dest, Action<long, long> progress, Func<bool> cancelled)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "MyDashboard/" + AppInfo.Version;
            req.AllowAutoRedirect = true;
            req.Timeout = 30000; req.ReadWriteTimeout = 60000;
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var src = resp.GetResponseStream())
            using (var dst = File.Create(dest))
            {
                long total = resp.ContentLength, done = 0;
                var buf = new byte[1 << 16];
                int n;
                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                {
                    if (cancelled()) throw new OperationCanceledException();
                    dst.Write(buf, 0, n);
                    done += n;
                    progress(done, total);
                }
            }
        }

        // =============================================================== lecture

        public static VideoInfo Probe(string path)
        {
            var probe = Tool("ffprobe");
            if (probe == null) throw new Exception("ffprobe manquant");
            var outp = Run(probe, "-v error -show_entries format=duration:stream=codec_type,width,height,avg_frame_rate,r_frame_rate -of json \"" + path + "\"", 20000);
            var d = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(outp);
            var info = new VideoInfo { Path = path, Size = new FileInfo(path).Length };
            object fmt;
            if (d.TryGetValue("format", out fmt))
            {
                object dur;
                if (((Dictionary<string, object>)fmt).TryGetValue("duration", out dur)) double.TryParse(Convert.ToString(dur, C), NumberStyles.Float, C, out info.Duration);
            }
            object streams;
            if (d.TryGetValue("streams", out streams))
            {
                foreach (Dictionary<string, object> s in (object[])streams)
                {
                    var type = Get(s, "codec_type");
                    if (type == "audio") info.HasAudio = true;
                    if (type == "video" && info.Width == 0)
                    {
                        int.TryParse(Get(s, "width"), out info.Width);
                        int.TryParse(Get(s, "height"), out info.Height);
                        info.Fps = Rate(Get(s, "avg_frame_rate"));
                        if (info.Fps <= 0 || info.Fps > 240) info.Fps = Rate(Get(s, "r_frame_rate"));
                    }
                }
            }
            if (info.Width == 0 || info.Duration <= 0) throw new Exception("ce fichier n'est pas une vidéo lisible");
            return info;
        }

        static string Get(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, C) : ""; }

        static double Rate(string r)
        {
            var p = (r ?? "").Split('/');
            double a, b;
            if (p.Length == 2 && double.TryParse(p[0], NumberStyles.Float, C, out a) && double.TryParse(p[1], NumberStyles.Float, C, out b) && b > 0) return a / b;
            return 0;
        }

        // =============================================================== calcul

        /// <summary>Débits, définition et images/s pour que le fichier tienne dans targetBytes.</summary>
        public static VideoPlan Plan(VideoInfo v, long targetBytes, double start, double end, bool keepAudio)
        {
            var p = new VideoPlan();
            p.Start = Math.Max(0, Math.Min(start, v.Duration));
            double stop = end > 0 ? Math.Min(end, v.Duration) : v.Duration;
            p.Length = stop - p.Start;
            if (p.Length < 0.5) { p.Error = "La fin doit être après le début."; return p; }

            // marge pour l'enveloppe du fichier MP4 (en-têtes, index)
            double totalKbps = targetBytes * 8 * 0.965 / p.Length / 1000.0 - 6;
            p.AudioKbps = keepAudio && v.HasAudio ? (totalKbps >= 700 ? 128 : totalKbps >= 300 ? 96 : 64) : 0;
            p.VideoKbps = (int)(totalKbps - p.AudioKbps);
            if (p.VideoKbps < 90)
            {
                double maxLen = targetBytes * 8 * 0.965 / ((90 + p.AudioKbps + 6) * 1000.0);
                p.Error = "Trop long pour cette taille : garde au plus " + Clock(Math.Floor(maxLen)) + " de vidéo (ou coupe le son, ou vise plus gros).";
                return p;
            }

            // définition : on descend quand le débit est faible (une image nette en 720p vaut mieux qu'une bouillie en 1080p)
            int h = v.Height;
            int cap = p.VideoKbps >= 6000 ? 1440 : p.VideoKbps >= 2500 ? 1080 : p.VideoKbps >= 1200 ? 720 : p.VideoKbps >= 600 ? 540 : p.VideoKbps >= 300 ? 480 : 360;
            p.Height = h > cap ? cap : 0;
            p.Fps = v.Fps > 31 && p.VideoKbps < 2000 ? 30 : 0;

            int outH = p.Height > 0 ? p.Height : h;
            int outW = (int)Math.Round((double)v.Width * outH / Math.Max(1, h));
            double fps = p.Fps > 0 ? p.Fps : (v.Fps > 0 ? v.Fps : 30);
            double bpp = p.VideoKbps * 1000.0 / Math.Max(1, outW * outH * fps);
            p.Quality = bpp >= 0.09 ? "excellente" : bpp >= 0.05 ? "bonne" : bpp >= 0.025 ? "correcte" : "faible";
            return p;
        }

        public static string Clock(double s)
        {
            if (s < 0) s = 0;
            var t = TimeSpan.FromSeconds(Math.Round(s));
            return t.TotalHours >= 1 ? string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds) : string.Format("{0}:{1:00}", t.Minutes, t.Seconds);
        }

        /// <summary>« 1:23 », « 83 », « 1:02:03 », « 12,5 » → secondes ; -1 si vide ou illisible.</summary>
        public static double ParseClock(string text)
        {
            text = (text ?? "").Trim().Replace(',', '.');
            if (text.Length == 0) return -1;
            double total = 0;
            foreach (var part in text.Split(':'))
            {
                double x;
                if (!double.TryParse(part, NumberStyles.Float, C, out x) || x < 0) return -1;
                total = total * 60 + x;
            }
            return total;
        }

        // =============================================================== compression

        /// <summary>Encode en deux passes. progress(0..1). Renvoie la taille obtenue. Recommence une fois plus bas si ça dépasse.</summary>
        public static long Encode(VideoInfo v, VideoPlan p, long targetBytes, string output, Action<double, string> progress, Func<bool> cancelled)
        {
            var ffmpeg = Tool("ffmpeg");
            if (ffmpeg == null) throw new Exception("ffmpeg manquant");
            var work = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MyDashboard-video-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(work);
            var partial = output + ".partiel.mp4";
            try
            {
                int vk = p.VideoKbps;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    var log = System.IO.Path.Combine(work, "passe");
                    var filters = new List<string>();
                    if (p.Height > 0) filters.Add("scale=-2:" + p.Height);
                    if (p.Fps > 0) filters.Add("fps=" + p.Fps.ToString(C));
                    filters.Add("format=yuv420p");
                    string common = "-y -hide_banner -nostats -progress pipe:1 -ss " + p.Start.ToString("0.###", C) + " -i \"" + v.Path + "\" -t " + p.Length.ToString("0.###", C)
                        + " -map 0:v:0 -vf \"" + string.Join(",", filters) + "\" -c:v libx264 -preset medium -b:v " + vk + "k -passlogfile \"" + log + "\"";
                    string label = attempt == 0 ? "" : " (2e essai, un peu plus léger)";
                    Pass(ffmpeg, common + " -pass:v 1 -an -f null NUL", work, p.Length, x => progress(x * 0.45, "Analyse de la vidéo" + label + "…"), cancelled);
                    string audio = p.AudioKbps > 0 ? " -map 0:a:0? -c:a aac -b:a " + p.AudioKbps + "k -ac 2" : " -an";
                    Pass(ffmpeg, common + " -pass:v 2" + audio + " -movflags +faststart \"" + partial + "\"", work, p.Length, x => progress(0.45 + x * 0.55, "Compression" + label + "…"), cancelled);

                    long size = new FileInfo(partial).Length;
                    if (size <= targetBytes || attempt == 1)
                    {
                        if (File.Exists(output)) File.Delete(output);
                        File.Move(partial, output);
                        return size;
                    }
                    // un peu trop gros (rare) : on refait avec le débit réduit d'autant
                    vk = (int)(vk * (double)targetBytes / size * 0.95);
                    if (vk < 60) { if (File.Exists(output)) File.Delete(output); File.Move(partial, output); return size; }
                }
                return 0;
            }
            finally
            {
                try { if (File.Exists(partial)) File.Delete(partial); } catch { }
                try { Directory.Delete(work, true); } catch { }
            }
        }

        static void Pass(string exe, string args, string workDir, double length, Action<double> progress, Func<bool> cancelled)
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = workDir,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            var err = new Queue<string>();
            using (var proc = Process.Start(psi))
            {
                proc.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (err) { err.Enqueue(e.Data); while (err.Count > 12) err.Dequeue(); } };
                proc.BeginErrorReadLine();
                try { proc.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }   // le PC reste fluide pendant ce temps
                string line;
                while ((line = proc.StandardOutput.ReadLine()) != null)
                {
                    if (cancelled()) { try { proc.Kill(); } catch { } proc.WaitForExit(3000); throw new OperationCanceledException(); }
                    if (line.StartsWith("out_time_us=") || line.StartsWith("out_time_ms="))
                    {
                        long us;
                        if (long.TryParse(line.Substring(line.IndexOf('=') + 1), out us) && length > 0) progress(Math.Max(0, Math.Min(1, us / 1e6 / length)));
                    }
                }
                proc.WaitForExit();
                if (cancelled()) throw new OperationCanceledException();
                if (proc.ExitCode != 0)
                {
                    string msg;
                    lock (err) msg = err.Count > 0 ? err.Last() : "code " + proc.ExitCode;
                    throw new Exception("ffmpeg a échoué : " + msg);
                }
                progress(1);
            }
        }

        static string Run(string exe, string args, int timeoutMs)
        {
            var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
            using (var p = Process.Start(psi))
            {
                var o = p.StandardOutput.ReadToEndAsync();
                p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } throw new Exception("délai dépassé"); }
                return o.Result;
            }
        }

        /// <summary>Nom de sortie à côté de l'original : « clip (10 Mo).mp4 » ; dans Vidéos si le dossier est protégé.</summary>
        public static string OutputPath(string source, string tag)
        {
            var dir = System.IO.Path.GetDirectoryName(source);
            try { var t = System.IO.Path.Combine(dir, ".mydashboard-test"); File.WriteAllText(t, ""); File.Delete(t); }
            catch { dir = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos); }
            var baseName = System.IO.Path.GetFileNameWithoutExtension(source) + " (" + tag + ")";
            var path = System.IO.Path.Combine(dir, baseName + ".mp4");
            for (int i = 2; File.Exists(path); i++) path = System.IO.Path.Combine(dir, baseName + " " + i + ".mp4");
            return path;
        }

        // =============================================================== test sans fenêtre

        /// <summary>--video-test source.mp4 Mo rapport.txt [début fin] : compresse vraiment, sans fenêtre.</summary>
        public static void SelfTest(string[] a, int i)
        {
            var src = a[i + 1]; long mb = long.Parse(a[i + 2]); var report = a[i + 3];
            double start = a.Length > i + 4 && !a[i + 4].StartsWith("--") ? ParseClock(a[i + 4]) : 0, end = a.Length > i + 5 && !a[i + 5].StartsWith("--") ? ParseClock(a[i + 5]) : -1;
            var sb = new StringBuilder();
            try
            {
                if (a.Contains("--install") && !Ready) { Install((d, t) => { }, () => false); sb.AppendLine("ffmpeg installé dans " + ToolDir); }
                var v = Probe(src);
                sb.AppendLine(string.Format(C, "source : {0}x{1} {2:0.##} i/s, {3:0.0} s, son={4}, {5} o", v.Width, v.Height, v.Fps, v.Duration, v.HasAudio, v.Size));
                long target = mb * 1000 * 1000;
                var p = Plan(v, target, Math.Max(0, start), end, !a.Contains("--sans-son"));
                if (p.Error != null) { sb.AppendLine("plan : " + p.Error); }
                else
                {
                    sb.AppendLine(string.Format(C, "plan : {0:0.0} s depuis {1:0.0}, vidéo {2} kb/s, son {3} kb/s, hauteur {4}, i/s {5}, qualité {6}", p.Length, p.Start, p.VideoKbps, p.AudioKbps, p.Height, p.Fps, p.Quality));
                    var outp = OutputPath(src, mb + " Mo");
                    var sw = Stopwatch.StartNew();
                    long size = Encode(v, p, target, outp, (x, s) => { }, () => false);
                    sb.AppendLine(string.Format(C, "résultat : {0} o (visé {1}) en {2:0.0} s → {3}", size, target, sw.Elapsed.TotalSeconds, outp));
                    var back = Probe(outp);
                    sb.AppendLine(string.Format(C, "relu : {0}x{1} {2:0.##} i/s, {3:0.0} s, son={4}", back.Width, back.Height, back.Fps, back.Duration, back.HasAudio));
                }
            }
            catch (Exception ex) { sb.AppendLine("ERREUR : " + ex.Message); }
            File.WriteAllText(report, sb.ToString(), new UTF8Encoding(true));
        }
    }
}
