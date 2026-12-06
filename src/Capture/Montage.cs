using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace MyDashboard.CaptureApp
{
    /// <summary>Un morceau du montage : une vidéo et le passage gardé.</summary>
    public class Piece
    {
        public string Path;
        public double Start, End, Duration;
        public int W, H;
        public double Fps;
        public bool HasAudio;
        public double Length { get { return Math.Max(0, End - Start); } }

        public static Piece Of(string path)
        {
            var v = ColisApp.Video.Probe(path);
            return new Piece { Path = path, Start = 0, End = v.Duration, Duration = v.Duration, W = v.Width, H = v.Height, Fps = v.Fps, HasAudio = v.HasAudio };
        }
    }

    /// <summary>Montage par ffmpeg : couper (sans réencoder ou à l'image près), mettre bout à bout, faire un GIF.</summary>
    public static class Montage
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        static string N(double x) { return x.ToString("0.###", C); }

        static string Ff
        {
            get { var f = Session.FfmpegPath; if (f == null) throw new Exception("ffmpeg n'est pas installé (Capture › Clips et vidéo)."); return f; }
        }

        static string VCodec(double fps)
        {
            var s = CapSettings.Get();
            var e = Session.Encoder(s) ?? new EncoderInfo { Name = "libx264" };
            return Session.VideoCodec(e, 2, Math.Max(1, (int)Math.Round(fps > 0 ? fps : 30)));
        }

        /// <summary>« clip (coupé).mp4 » à côté de l'original, sans écraser.</summary>
        public static string OutName(string source, string tag, string ext)
        {
            var dir = System.IO.Path.GetDirectoryName(source);
            var b = System.IO.Path.GetFileNameWithoutExtension(source) + " (" + tag + ")";
            var p = System.IO.Path.Combine(dir, b + ext);
            for (int i = 2; File.Exists(p); i++) p = System.IO.Path.Combine(dir, b + " " + i + ext);
            return p;
        }

        // ------------------------------------------------------------------ bande d'images

        /// <summary>n images réparties sur la vidéo (gardées dans capture\bande), pour la frise du montage.</summary>
        public static List<string> Frames(string video, double duration, int n)
        {
            var l = new List<string>();
            var dir = System.IO.Path.Combine(CapSettings.Dir, "bande", System.IO.Path.GetFileNameWithoutExtension(Library.ThumbPath(video)));
            Directory.CreateDirectory(dir);
            for (int i = 0; i < n; i++)
            {
                var f = System.IO.Path.Combine(dir, n + "-" + i + ".jpg");
                if (!File.Exists(f))
                {
                    double t = duration * (i + 0.5) / n;
                    string err;
                    Session.Run(Ff, "-hide_banner -loglevel error -y -ss " + N(t) + " -i \"" + video + "\" -frames:v 1 -vf scale=192:-2 -q:v 5 \"" + f + "\"", 15000, out err);
                }
                l.Add(File.Exists(f) ? f : null);
            }
            return l;
        }

        // ------------------------------------------------------------------ couper

        /// <summary>Garde un passage. precise = réencode (coupe à l'image près) ; sinon copie sans perte (coupe sur l'image clé, à 1 s près).</summary>
        public static void Trim(Piece p, bool precise, string output, Action<double> progress, Func<bool> cancelled)
        {
            string args = "-hide_banner -y -ss " + N(p.Start) + " -i \"" + p.Path + "\" -t " + N(p.Length) + " -map 0:v:0 -map 0:a? ";
            if (precise) args += VCodec(p.Fps) + " -c:a aac -b:a 192k ";
            else args += "-c copy -avoid_negative_ts make_zero ";
            args += "-map_metadata 0 -movflags +faststart -progress pipe:1 -nostats \"" + output + "\"";
            Run(args, p.Length, output, progress, cancelled);
        }

        // ------------------------------------------------------------------ assembler

        /// <summary>Met les morceaux bout à bout (réencodé, à la taille et aux images/s du premier). Son : la première piste de chacun.</summary>
        public static void Join(List<Piece> parts, string output, Action<double> progress, Func<bool> cancelled)
        {
            if (parts.Count == 0) throw new Exception("Aucun morceau.");
            int w = parts[0].W - (parts[0].W & 1), h = parts[0].H - (parts[0].H & 1);
            double fps = Math.Min(240, Math.Round(parts[0].Fps > 0 ? parts[0].Fps : 30));
            bool audio = parts.All(x => x.HasAudio);
            var a = new StringBuilder("-hide_banner -y ");
            foreach (var p in parts) a.Append("-ss " + N(p.Start) + " -t " + N(p.Length) + " -i \"" + p.Path + "\" ");
            var f = new StringBuilder();
            var cat = new StringBuilder();
            for (int i = 0; i < parts.Count; i++)
            {
                f.Append("[" + i + ":v:0]scale=" + w + ":" + h + ":force_original_aspect_ratio=decrease,pad=" + w + ":" + h + ":(ow-iw)/2:(oh-ih)/2,setsar=1,fps=" + N(fps) + ",format=yuv420p[v" + i + "];");
                if (audio) f.Append("[" + i + ":a:0]aresample=48000,aformat=sample_fmts=fltp:channel_layouts=stereo[a" + i + "];");
                cat.Append("[v" + i + "]" + (audio ? "[a" + i + "]" : ""));
            }
            f.Append(cat + "concat=n=" + parts.Count + ":v=1:a=" + (audio ? 1 : 0) + "[v]" + (audio ? "[a]" : ""));
            a.Append("-filter_complex \"" + f + "\" -map \"[v]\" " + (audio ? "-map \"[a]\" -c:a aac -b:a 192k " : "-an "));
            a.Append(VCodec(fps) + " -movflags +faststart -progress pipe:1 -nostats \"" + output + "\"");
            Run(a.ToString(), parts.Sum(x => x.Length), output, progress, cancelled);
        }

        // ------------------------------------------------------------------ GIF

        /// <summary>GIF en deux temps (palette calculée sur le passage, puis appliquée) : net et léger.</summary>
        public static void Gif(Piece p, int width, int fps, string output, Action<double> progress, Func<bool> cancelled)
        {
            var args = "-hide_banner -y -ss " + N(p.Start) + " -t " + N(p.Length) + " -i \"" + p.Path + "\" -filter_complex \"fps=" + fps + ",scale=" + width
                + ":-2:flags=lanczos,split[s0][s1];[s0]palettegen=max_colors=192:stats_mode=diff[pl];[s1][pl]paletteuse=dither=bayer:bayer_scale=4:diff_mode=rectangle\" -loop 0 -progress pipe:1 -nostats \"" + output + "\"";
            Run(args, p.Length, output, progress, cancelled);
        }

        /// <summary>Taille approximative d'un GIF (pour prévenir avant de le faire).</summary>
        public static long GifEstimate(Piece p, int width, int fps)
        {
            double h = p.W > 0 ? width * (double)p.H / p.W : width * 9 / 16.0;
            return (long)(width * h * fps * p.Length * 0.09);
        }

        // ------------------------------------------------------------------ lancement

        static void Run(string args, double length, string output, Action<double> progress, Func<bool> cancelled)
        {
            var partial = output + ".partiel" + System.IO.Path.GetExtension(output);
            args = args.Replace("\"" + output + "\"", "\"" + partial + "\"");
            var psi = new ProcessStartInfo(Ff, args)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            var err = new Queue<string>();
            try
            {
                using (var proc = Process.Start(psi))
                {
                    proc.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (err) { err.Enqueue(e.Data); while (err.Count > 12) err.Dequeue(); } };
                    proc.BeginErrorReadLine();
                    try { proc.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                    string line;
                    while ((line = proc.StandardOutput.ReadLine()) != null)
                    {
                        if (cancelled()) { try { proc.Kill(); } catch { } proc.WaitForExit(3000); throw new OperationCanceledException(); }
                        if (line.StartsWith("out_time_us=") || line.StartsWith("out_time_ms="))
                        {
                            long us;
                            if (long.TryParse(line.Substring(line.IndexOf('=') + 1), out us) && length > 0 && progress != null) progress(Math.Max(0, Math.Min(1, us / 1e6 / length)));
                        }
                    }
                    proc.WaitForExit();
                    if (cancelled()) throw new OperationCanceledException();
                    if (proc.ExitCode != 0 || !File.Exists(partial))
                    {
                        string msg;
                        lock (err) msg = err.Count > 0 ? err.Last() : "code " + proc.ExitCode;
                        throw new Exception("ffmpeg a échoué : " + msg);
                    }
                }
                if (File.Exists(output)) File.Delete(output);
                File.Move(partial, output);
                if (progress != null) progress(1);
            }
            finally
            {
                try { if (File.Exists(partial)) File.Delete(partial); } catch { }
            }
        }
    }
}
