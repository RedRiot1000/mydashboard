using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace MyDashboard.CaptureApp
{
    /// <summary>Un fichier posé dans le montage : une vidéo (avec ses pistes son) ou un son seul (musique).</summary>
    public class TSource
    {
        public string Path;
        public double Duration, Fps;
        public int W, H;
        public bool HasVideo;
        public List<string> Audio = new List<string>();   // nom de chaque piste son, dans l'ordre du fichier
        public string Name { get { return System.IO.Path.GetFileNameWithoutExtension(Path); } }

        static readonly CultureInfo C = CultureInfo.InvariantCulture;

        public static TSource Of(string path)
        {
            var probe = ColisApp.Video.Tool("ffprobe");
            if (probe == null) throw new Exception("ffmpeg n'est pas installé (Capture › Clips et vidéo).");
            var psi = new ProcessStartInfo(probe, "-v error -show_entries format=duration:stream=codec_type,width,height,avg_frame_rate,r_frame_rate:stream_tags=title:stream_disposition=attached_pic -of json \"" + path + "\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
            string outp;
            using (var p = Process.Start(psi)) { p.StandardError.ReadToEndAsync(); outp = p.StandardOutput.ReadToEnd(); p.WaitForExit(20000); }
            var d = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(outp);
            var s = new TSource { Path = path };
            object fmt, dur, streams;
            if (d.TryGetValue("format", out fmt) && ((Dictionary<string, object>)fmt).TryGetValue("duration", out dur))
                double.TryParse(Convert.ToString(dur, C), NumberStyles.Float, C, out s.Duration);
            if (d.TryGetValue("streams", out streams))
                foreach (Dictionary<string, object> st in (object[])streams)
                {
                    var type = Get(st, "codec_type");
                    if (type == "audio")
                    {
                        string title = null;
                        object tags;
                        if (st.TryGetValue("tags", out tags) && tags is Dictionary<string, object>) title = Get((Dictionary<string, object>)tags, "title");
                        s.Audio.Add(string.IsNullOrWhiteSpace(title) ? null : title.Trim());
                    }
                    else if (type == "video" && !s.HasVideo)
                    {
                        object disp;   // pochette d'un MP3 : pas une vraie image animée
                        if (st.TryGetValue("disposition", out disp) && disp is Dictionary<string, object> && Get((Dictionary<string, object>)disp, "attached_pic") == "1") continue;
                        s.HasVideo = true;
                        int.TryParse(Get(st, "width"), out s.W);
                        int.TryParse(Get(st, "height"), out s.H);
                        s.Fps = Rate(Get(st, "avg_frame_rate"));
                        if (s.Fps <= 0 || s.Fps > 240) s.Fps = Rate(Get(st, "r_frame_rate"));
                    }
                }
            if (s.Duration <= 0 || (!s.HasVideo && s.Audio.Count == 0)) throw new Exception("fichier illisible");
            // noms lisibles des pistes son
            for (int i = 0; i < s.Audio.Count; i++)
                if (s.Audio[i] == null) s.Audio[i] = !s.HasVideo ? "Musique" : s.Audio.Count == 1 ? "Son" : i == 0 ? "Son du PC" : "Son " + (i + 1);
            return s;
        }

        static string Get(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, C) : ""; }
        static double Rate(string r)
        {
            var p = (r ?? "").Split('/');
            double a, b;
            if (p.Length == 2 && double.TryParse(p[0], NumberStyles.Float, C, out a) && double.TryParse(p[1], NumberStyles.Float, C, out b) && b > 0) return a / b;
            return 0;
        }
    }

    /// <summary>Un morceau sur la frise. Stream = -1 : l'image ; sinon le numéro de la piste son du fichier.</summary>
    public class TClip
    {
        public int Id, Track, Stream = -1, Link;
        public TSource Src;
        public double At, In, Out, Volume = 1;
        public bool IsVideo { get { return Stream < 0; } }
        public double Length { get { return Math.Max(0, Out - In); } }
        public double End { get { return At + Length; } }
        public TClip Copy() { return (TClip)MemberwiseClone(); }
    }

    public class TTrack { public string Name; public bool Video, Muted; }

    /// <summary>
    /// La frise du montage : une piste image « aimantée » (les morceaux se suivent sans trou, on les réordonne en les glissant)
    /// et des pistes son. Le son d'une vidéo est lié à son image (il la suit) jusqu'à ce qu'on le détache.
    /// </summary>
    public class Timeline
    {
        public const double MinLen = 0.1;
        public List<TTrack> Tracks = new List<TTrack> { new TTrack { Name = "Image", Video = true } };
        public List<TClip> Clips = new List<TClip>();
        int nextId = 1, nextLink = 1;

        public Timeline Clone()
        {
            var t = new Timeline { nextId = nextId, nextLink = nextLink };
            t.Tracks = Tracks.Select(x => new TTrack { Name = x.Name, Video = x.Video, Muted = x.Muted }).ToList();
            t.Clips = Clips.Select(c => c.Copy()).ToList();
            return t;
        }

        public List<TClip> Video { get { return Clips.Where(c => c.IsVideo).OrderBy(c => c.At).ToList(); } }
        public double Duration { get { var v = Clips.Where(c => c.IsVideo).ToList(); return v.Count == 0 ? 0 : v.Max(c => c.End); } }
        public TClip Find(int id) { return Clips.FirstOrDefault(c => c.Id == id); }
        public TClip VideoAt(double t) { return Clips.FirstOrDefault(c => c.IsVideo && t >= c.At && t < c.End); }

        /// <summary>L'image et ses sons liés (ou le morceau seul s'il est détaché).</summary>
        public List<TClip> Group(TClip c)
        {
            if (c == null) return new List<TClip>();
            if (c.Link == 0) return new List<TClip> { c };
            return Clips.Where(x => x.Link == c.Link).ToList();
        }

        int AudioTrack(string name)
        {
            for (int i = 0; i < Tracks.Count; i++) if (!Tracks[i].Video && Tracks[i].Name == name) return i;
            Tracks.Add(new TTrack { Name = name });
            return Tracks.Count - 1;
        }

        /// <summary>Ajoute une vidéo au bout de la piste image, chacune de ses pistes son sur la piste du même nom.</summary>
        public void AddVideo(TSource s)
        {
            double at = Duration;
            int link = nextLink++;
            Clips.Add(new TClip { Id = nextId++, Src = s, Track = 0, At = at, In = 0, Out = s.Duration, Link = link });
            for (int i = 0; i < s.Audio.Count; i++)
                Clips.Add(new TClip { Id = nextId++, Src = s, Track = AudioTrack(s.Audio[i]), Stream = i, At = at, In = 0, Out = s.Duration, Link = link });
        }

        /// <summary>Ajoute un son seul (musique…) à l'endroit donné, sur une piste libre à ce moment-là.</summary>
        public TClip AddSound(TSource s, double at)
        {
            TClip first = null;
            for (int i = 0; i < s.Audio.Count; i++)
            {
                var c = new TClip { Id = nextId++, Src = s, Stream = i, At = Math.Max(0, at), In = 0, Out = s.Duration };
                c.Track = FreeTrack("Musique", c.At, c.End, null);
                Clips.Add(c);
                if (first == null) first = c;
            }
            return first;
        }

        int FreeTrack(string name, double a, double b, TClip except)
        {
            for (int i = 0; i < Tracks.Count; i++)
                if (!Tracks[i].Video && Tracks[i].Name.StartsWith(name) && !Clips.Any(c => c != except && c.Track == i && c.At < b - 0.01 && c.End > a + 0.01)) return i;
            int n = Tracks.Count(t => t.Name.StartsWith(name));
            Tracks.Add(new TTrack { Name = n == 0 ? name : name + " " + (n + 1) });
            return Tracks.Count - 1;
        }

        /// <summary>Un son posé par-dessus un autre sur la même piste passe sur une piste libre du même nom.</summary>
        public void Unstack(TClip c)
        {
            if (c == null || c.IsVideo || !Clips.Any(x => x != c && x.Track == c.Track && x.At < c.End - 0.01 && x.End > c.At + 0.01)) return;
            var name = System.Text.RegularExpressions.Regex.Replace(Tracks[c.Track].Name, @" \d+$", "");
            c.Track = FreeTrack(name, c.At, c.End, c);
        }

        /// <summary>La piste image se resserre : plus de trou, et chaque son lié suit son image.</summary>
        public void Pack() { Pack(Video); }

        public void Pack(List<TClip> order)
        {
            double at = 0;
            foreach (var v in order)
            {
                double d = at - v.At;
                if (Math.Abs(d) > 1e-9)
                    foreach (var c in Group(v)) c.At += d;
                at += v.Length;
            }
        }

        /// <summary>Coupe en deux au temps t de la frise (le son lié est coupé au même endroit). Renvoie le morceau de droite.</summary>
        public TClip Split(TClip c, double t)
        {
            if (c == null || t <= c.At + MinLen || t >= c.End - MinLen) return null;
            int link = c.Link == 0 ? 0 : nextLink++;
            TClip right = null;
            foreach (var x in Group(c))
            {
                if (t <= x.At + MinLen || t >= x.End - MinLen) continue;
                var r = x.Copy();
                r.Id = nextId++;
                r.In = x.In + (t - x.At);
                r.At = t;
                r.Link = link;
                x.Out = r.In;
                Clips.Add(r);
                if (x == c) right = r;
            }
            return right;
        }

        /// <summary>Supprime le morceau (avec son son lié) ; sur la piste image, la suite se resserre.</summary>
        public void Delete(TClip c)
        {
            if (c == null) return;
            bool video = Group(c).Any(x => x.IsVideo);
            foreach (var x in Group(c)) Clips.Remove(x);
            if (video)
            {
                // les sons détachés posés après le trou reculent aussi
                double gapAt = c.At, gap = c.Length;
                var order = Video;
                Pack(order);
                foreach (var x in Clips.Where(k => !k.IsVideo && k.Link == 0 && k.At >= gapAt + gap - 0.01)) x.At -= gap;
            }
            Clips.RemoveAll(x => x.Length < 0.01);
        }

        /// <summary>Le son ne suit plus l'image : on peut le déplacer, le raccourcir ou le supprimer seul.</summary>
        public void Detach(TClip c)
        {
            foreach (var x in Group(c)) if (!x.IsVideo) x.Link = 0;
        }

        public bool Linked(TClip c) { return c != null && c.Link != 0 && Clips.Count(x => x.Link == c.Link) > 1; }

        /// <summary>Place une image (et ses sons liés) à la position index de la piste image.</summary>
        public void MoveVideo(TClip v, int index)
        {
            var order = Video;
            order.Remove(v);
            order.Insert(Math.Max(0, Math.Min(order.Count, index)), v);
            Pack(order);
        }

        /// <summary>Tire le bord gauche : delta &gt; 0 raccourcit. L'image se resserre ensuite.</summary>
        public void TrimLeft(TClip c, double newIn)
        {
            var g = Group(c);
            bool video = g.Any(x => x.IsVideo);
            double d = newIn - c.In;
            d = Math.Max(d, -g.Min(x => x.In));
            if (!video) d = Math.Max(d, -c.At);
            d = Math.Min(d, g.Min(x => x.Length) - MinLen);
            foreach (var x in g) { x.In += d; x.At += d; }
            if (video) Pack();
        }

        public void TrimRight(TClip c, double newOut)
        {
            var g = Group(c);
            double d = newOut - c.Out;
            d = Math.Min(d, g.Min(x => x.Src.Duration - x.Out));
            d = Math.Max(d, -(g.Min(x => x.Length) - MinLen));
            foreach (var x in g) x.Out += d;
            if (g.Any(x => x.IsVideo)) Pack();
        }

        /// <summary>Déplace un son détaché (temps et piste).</summary>
        public void MoveSound(TClip c, double at, int track)
        {
            c.At = Math.Max(0, at);
            if (track > 0 && track < Tracks.Count && !Tracks[track].Video) c.Track = track;
        }

        /// <summary>Retire les pistes son vides (sauf celles des vidéos encore là).</summary>
        public void Tidy()
        {
            for (int i = Tracks.Count - 1; i >= 1; i--)
                if (!Clips.Any(c => c.Track == i))
                {
                    Tracks.RemoveAt(i);
                    foreach (var c in Clips) if (c.Track > i) c.Track--;
                }
        }

        /// <summary>Morceaux qui s'entendent à l'export (piste et morceau pas coupés, pas après la fin de l'image).</summary>
        public List<TClip> Audible()
        {
            double end = Duration;
            return Clips.Where(c => !c.IsVideo && c.Volume > 0 && !Tracks[c.Track].Muted && c.At < end - 0.01 && c.Length > 0.01).OrderBy(c => c.At).ToList();
        }

        public List<TSource> Sources { get { return Clips.Select(c => c.Src).Distinct().ToList(); } }
    }

    /// <summary>Montage par ffmpeg : images de la frise, extraits son pour l'aperçu, export de la frise en vidéo ou en GIF.</summary>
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

        /// <summary>« clip (montage).mp4 » à côté de l'original, sans écraser.</summary>
        public static string OutName(string source, string tag, string ext)
        {
            var dir = System.IO.Path.GetDirectoryName(source);
            var b = System.IO.Path.GetFileNameWithoutExtension(source) + " (" + tag + ")";
            var p = System.IO.Path.Combine(dir, b + ext);
            for (int i = 2; File.Exists(p); i++) p = System.IO.Path.Combine(dir, b + " " + i + ext);
            return p;
        }

        static string Cache(string kind, string video)
        {
            var dir = System.IO.Path.Combine(CapSettings.Dir, kind, System.IO.Path.GetFileNameWithoutExtension(Library.ThumbPath(video)));
            Directory.CreateDirectory(dir);
            return dir;
        }

        /// <summary>Nombre d'images de la frise pour une vidéo (une toutes les 2 s, entre 12 et 90).</summary>
        public static int FrameCount(double duration) { return Math.Max(12, Math.Min(90, (int)Math.Round(duration / 2))); }

        /// <summary>n images réparties sur la vidéo (gardées dans capture\bande), pour la frise du montage.</summary>
        public static List<string> Frames(string video, double duration, int n)
        {
            var l = new List<string>();
            var dir = Cache("bande", video);
            for (int i = 0; i < n; i++)
            {
                var f = System.IO.Path.Combine(dir, n + "-" + i + ".jpg");
                if (!File.Exists(f))
                {
                    double t = duration * (i + 0.5) / n;
                    string err;
                    Session.Run(Ff, "-hide_banner -loglevel error -y -ss " + N(t) + " -i \"" + video + "\" -frames:v 1 -vf scale=160:-2 -q:v 6 \"" + f + "\"", 15000, out err);
                }
                l.Add(File.Exists(f) ? f : null);
            }
            return l;
        }

        /// <summary>Une piste son en fichier à part (pour l'écouter pendant l'aperçu). Un MP3 / WAV / M4A seul est pris tel quel.</summary>
        public static string SoundFile(TSource s, int stream)
        {
            var ext = System.IO.Path.GetExtension(s.Path).ToLowerInvariant();
            if (!s.HasVideo && s.Audio.Count == 1 && (ext == ".mp3" || ext == ".wav" || ext == ".m4a" || ext == ".wma" || ext == ".aac")) return s.Path;
            var f = System.IO.Path.Combine(Cache("son", s.Path), "piste" + stream + ".m4a");
            if (File.Exists(f) && new FileInfo(f).Length > 0) return f;
            string err;
            var tmp = f + ".partiel.m4a";
            int code = Session.Run(Ff, "-hide_banner -loglevel error -y -i \"" + s.Path + "\" -map 0:a:" + stream + " -vn -c:a copy \"" + tmp + "\"", 300000, out err);
            if (code != 0 || !File.Exists(tmp) || new FileInfo(tmp).Length == 0)
                code = Session.Run(Ff, "-hide_banner -loglevel error -y -i \"" + s.Path + "\" -map 0:a:" + stream + " -vn -c:a aac -b:a 160k \"" + tmp + "\"", 600000, out err);
            if (code != 0 || !File.Exists(tmp)) { try { File.Delete(tmp); } catch { } return null; }
            if (File.Exists(f)) File.Delete(f);
            File.Move(tmp, f);
            return f;
        }

        public const int PeaksPerSecond = 20;

        /// <summary>Forme d'onde : le volume le plus fort de chaque vingtième de seconde, de 0 à 1.</summary>
        public static float[] Peaks(TSource s, int stream)
        {
            var psi = new ProcessStartInfo(Ff, "-hide_banner -loglevel error -i \"" + s.Path + "\" -map 0:a:" + stream + " -vn -ac 1 -ar 4000 -f s16le pipe:1")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            var peaks = new List<float>();
            using (var p = Process.Start(psi))
            {
                p.StandardError.ReadToEndAsync();
                var st = p.StandardOutput.BaseStream;
                var buf = new byte[4000 / PeaksPerSecond * 2];
                int fill = 0, r;
                while ((r = st.Read(buf, fill, buf.Length - fill)) > 0)
                {
                    fill += r;
                    if (fill < buf.Length) continue;
                    int m = 0;
                    for (int i = 0; i + 1 < buf.Length; i += 2) { int v = Math.Abs((int)(short)(buf[i] | (buf[i + 1] << 8))); if (v > m) m = v; }
                    peaks.Add(Math.Min(1f, m / 32768f));
                    fill = 0;
                }
                p.WaitForExit(5000);
            }
            return peaks.ToArray();
        }

        // ------------------------------------------------------------------ export

        /// <summary>Entrées et filtres ffmpeg de la frise. videoOnly : sans le son (GIF).</summary>
        static string Graph(Timeline tl, bool videoOnly, out string inputs, out bool audio, out double fps, out double total)
        {
            var vids = tl.Video;
            if (vids.Count == 0) throw new Exception("La piste image est vide.");
            var first = vids[0].Src;
            int w = first.W - (first.W & 1), h = first.H - (first.H & 1);
            fps = Math.Min(240, Math.Round(first.Fps > 0 ? first.Fps : 30));
            total = tl.Duration;
            var a = new StringBuilder();
            var f = new StringBuilder();
            var cat = new StringBuilder();
            int k = 0;
            foreach (var v in vids)
            {
                a.Append("-ss " + N(v.In) + " -t " + N(v.Length) + " -i \"" + v.Src.Path + "\" ");
                f.Append("[" + k + ":v:0]scale=" + w + ":" + h + ":force_original_aspect_ratio=decrease,pad=" + w + ":" + h + ":(ow-iw)/2:(oh-ih)/2,setsar=1,fps=" + N(fps) + ",format=yuv420p,trim=duration=" + N(v.Length) + ",setpts=PTS-STARTPTS[v" + k + "];");
                cat.Append("[v" + k + "]");
                k++;
            }
            f.Append(cat + "concat=n=" + vids.Count + ":v=1:a=0[v]");
            audio = false;
            if (!videoOnly)
            {
                var sounds = tl.Audible();
                var mix = new StringBuilder();
                int n = 0;
                foreach (var c in sounds)
                {
                    double len = Math.Min(c.Length, total - c.At);
                    if (len <= 0.01) continue;
                    a.Append("-ss " + N(c.In) + " -t " + N(len) + " -i \"" + c.Src.Path + "\" ");
                    long ms = (long)Math.Round(c.At * 1000);
                    f.Append(";[" + k + ":a:" + c.Stream + "]aresample=48000,aformat=sample_fmts=fltp:channel_layouts=stereo,atrim=duration=" + N(len) + ",asetpts=PTS-STARTPTS"
                        + (Math.Abs(c.Volume - 1) > 0.001 ? ",volume=" + N(c.Volume) : "") + (ms > 0 ? ",adelay=" + ms + ":all=1" : "") + "[a" + n + "]");
                    mix.Append("[a" + n + "]");
                    k++; n++;
                }
                if (n > 0)
                {
                    audio = true;
                    f.Append(";" + mix + (n > 1 ? "amix=inputs=" + n + ":normalize=0:dropout_transition=0," : "anull,") + "apad,atrim=duration=" + N(total) + "[a]");
                }
            }
            inputs = a.ToString();
            return f.ToString();
        }

        /// <summary>Enregistre la frise en MP4 (taille et images/s du premier morceau, tous les sons mélangés en une piste).</summary>
        public static void Render(Timeline tl, string output, Action<double> progress, Func<bool> cancelled)
        {
            string inputs; bool audio; double fps, total;
            var graph = Graph(tl, false, out inputs, out audio, out fps, out total);
            var args = "-hide_banner -y " + inputs + "-filter_complex \"" + graph + "\" -map \"[v]\" " + (audio ? "-map \"[a]\" -c:a aac -b:a 192k " : "-an ")
                + VCodec(fps) + " -t " + N(total) + " -movflags +faststart -progress pipe:1 -nostats \"" + output + "\"";
            Run(args, total, output, progress, cancelled);
        }

        /// <summary>GIF de la frise en deux temps (palette calculée puis appliquée) : net et léger.</summary>
        public static void Gif(Timeline tl, int width, int gfps, string output, Action<double> progress, Func<bool> cancelled)
        {
            string inputs; bool audio; double fps, total;
            var graph = Graph(tl, true, out inputs, out audio, out fps, out total);
            graph += ";[v]fps=" + gfps + ",scale=" + width + ":-2:flags=lanczos,split[s0][s1];[s0]palettegen=max_colors=192:stats_mode=diff[pl];[s1][pl]paletteuse=dither=bayer:bayer_scale=4:diff_mode=rectangle[g]";
            var args = "-hide_banner -y " + inputs + "-filter_complex \"" + graph + "\" -map \"[g]\" -loop 0 -progress pipe:1 -nostats \"" + output + "\"";
            Run(args, total, output, progress, cancelled);
        }

        /// <summary>Taille approximative d'un GIF (pour prévenir avant de le faire).</summary>
        public static long GifEstimate(Timeline tl, int width, int fps)
        {
            var v = tl.Video; if (v.Count == 0) return 0;
            var s = v[0].Src;
            double h = s.W > 0 ? width * (double)s.H / s.W : width * 9 / 16.0;
            return (long)(width * h * fps * tl.Duration * 0.09);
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
