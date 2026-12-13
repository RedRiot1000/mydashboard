using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace MyDashboard.CaptureApp
{
    /// <summary>Réglages de la page Capture (%LOCALAPPDATA%\MyDashboard\capture\reglages.json).</summary>
    public class CapSettings
    {
        public int Fps = 60;
        public int Quality = 1;                  // 0 normale, 1 haute, 2 très haute
        public bool PcSound = true, Mic = false;
        public int ClipSeconds = 30;
        public bool BufferOn;                    // garder les dernières secondes en permanence (relancé au démarrage)
        public int BufferBlock = 5;              // le tampon écrit un fichier toutes les N secondes (1 à 10)
        public string BufferFolder = "";         // dossier du tampon choisi (vide : à côté des réglages)
        public string Folder = "";
        public string HotClip = "altf10", HotRecord = "altf9", HotPicker = "ctrlaltp";
        public string HotShotText = "Ctrl+Alt+T";   // images : lire le texte d'une zone de l'écran
        public string HotShotWin = "Alt+Snapshot", HotShotScroll = "Ctrl+Alt+Snapshot";   // images : fenêtre active, défilante
        public string Encoder = "";              // encodeur trouvé (cache)
        public bool EncoderDirect;
        public int Screen;
        public List<string> Colors = new List<string>();
        // ce qu'on filme
        public string Source = "screen";         // "screen", "window" (un programme), "region"
        public string WindowExe = "";            // programme suivi en mode fenêtre
        public int[] Region;                     // zone : x, y, largeur, hauteur (pixels du bureau)
        public int Scale;                        // hauteur de sortie (0 = comme la source)
        // jeux
        public bool AutoGame;                    // allumer le tampon pendant les parties
        public List<string> GameExtra = new List<string>(), GameSkip = new List<string>();
        // son
        public bool SplitTracks;                 // pistes séparées en plus du mélange
        public bool DiscordTrack = true;         // Discord sur sa propre piste (pistes séparées)
        public string MicMode = "always";        // "always" ou "ptt"
        public string PttKey = "";
        // bibliothèque
        public int CleanGb;                      // ménage automatique au-delà de N Go (0 : jamais)
        public string LibSort = "recent";        // "recent", "long", "big"

        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard", "capture"); } }
        static string PathOf { get { return Path.Combine(Dir, "reglages.json"); } }
        static CapSettings current;

        public static CapSettings Get()
        {
            if (current != null) return current;
            current = MyDashboard.Json.Load<CapSettings>(PathOf);   // occupé ou abîmé : copie de secours, jamais écrasé par des réglages vides
            if (current == null) current = new CapSettings();
            if (current.Colors == null) current.Colors = new List<string>();
            if (current.GameExtra == null) current.GameExtra = new List<string>();
            if (current.GameSkip == null) current.GameSkip = new List<string>();
            if (string.IsNullOrEmpty(current.Source)) current.Source = "screen";
            if (string.IsNullOrEmpty(current.MicMode)) current.MicMode = "always";
            return current;
        }

        public void Save()
        {
            MyDashboard.Json.Save(PathOf, this);   // un échec est signalé par la cloche
        }

        [ScriptIgnore]
        public string VideoFolder
        {
            get { return string.IsNullOrEmpty(Folder) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "MyDashboard") : Folder; }
        }
        [ScriptIgnore]
        public string ClipFolder { get { return Path.Combine(VideoFolder, "Clips"); } }

        /// <summary>Durée d'un morceau du tampon, en secondes.</summary>
        [ScriptIgnore]
        public int Block { get { return BufferBlock <= 0 ? 5 : Math.Min(10, BufferBlock); } }

        /// <summary>Le dossier choisi pour le tampon n'est pas joignable (disque débranché, dossier supprimé).</summary>
        [ScriptIgnore]
        public bool BufferFolderLost { get { return !string.IsNullOrEmpty(BufferFolder) && !Directory.Exists(BufferFolder); } }

        /// <summary>Où le tampon écrit. Toujours un sous-dossier à lui : il est vidé au démarrage et supprimé à l'arrêt.</summary>
        [ScriptIgnore]
        public string BufferDir
        {
            get { return string.IsNullOrEmpty(BufferFolder) || BufferFolderLost ? Path.Combine(Dir, "tampon") : Path.Combine(BufferFolder, "MyDashboard tampon"); }
        }
    }

    /// <summary>Un « job » Windows qui tue ses processus quand MyDashboard disparaît, même brutalement.</summary>
    static class ChildJob
    {
        [StructLayout(LayoutKind.Sequential)]
        struct BasicLimit
        {
            public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass, SchedulingClass;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct IoCounters { public ulong a, b, c, d, e, f; }
        [StructLayout(LayoutKind.Sequential)]
        struct ExtendedLimit
        {
            public BasicLimit Basic;
            public IoCounters Io;
            public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr attr, string name);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int cls, ref ExtendedLimit info, int size);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        [DllImport("kernel32.dll")] static extern bool IsProcessInJob(IntPtr process, IntPtr job, out bool result);

        /// <summary>Pour les tests : ce processus est-il bien rattaché au job ?</summary>
        public static bool Has(Process p)
        {
            bool r;
            return job != IntPtr.Zero && IsProcessInJob(p.Handle, job, out r) && r;
        }

        static IntPtr job;      // jamais fermé : Windows le ferme (et tue ses processus) quand MyDashboard s'arrête
        static readonly object gate = new object();

        public static void Add(Process p)
        {
            try
            {
                lock (gate)
                {
                    if (job == IntPtr.Zero)
                    {
                        var j = CreateJobObject(IntPtr.Zero, null);
                        if (j == IntPtr.Zero) return;
                        var info = new ExtendedLimit();
                        info.Basic.LimitFlags = 0x2000;   // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                        if (!SetInformationJobObject(j, 9, ref info, Marshal.SizeOf(typeof(ExtendedLimit)))) return;
                        job = j;
                    }
                    AssignProcessToJobObject(job, p.Handle);
                }
            }
            catch { }
        }
    }

    public class EncoderInfo
    {
        public string Name, Label;
        public bool Gpu, Direct;
    }

    /// <summary>Un enregistrement en cours : ffmpeg (image) + son du PC / micro envoyés par des tuyaux nommés.
    /// Soit un fichier (enregistrement), soit un tampon tournant de morceaux de quelques secondes (clips).</summary>
    public class Session : IDisposable
    {
        public readonly bool IsBuffer;
        public string Output { get; private set; }        // fichier final (enregistrement) ou dossier du tampon
        public DateTime Started { get; private set; }
        public string Error { get; private set; }
        public string Warning { get; private set; }       // ex. micro introuvable (on enregistre quand même)
        public bool Running { get { return ff != null && !ended; } }
        public event Action<Session> Ended;
        /// <summary>Tampon : un décrochage vient d'être constaté ("stall" : plus rien d'écrit ; "jerk" : images perdues).</summary>
        public event Action<string> Incident;
        public readonly BufferHealth.Tracker Health = new BufferHealth.Tracker();
        public AudioTap Pc, Mic, Discord;
        public Target Target { get; private set; }
        /// <summary>Titres des pistes son, dans l'ordre du fichier.</summary>
        public List<string> Tracks = new List<string>();

        Process ff;
        bool ended, stopping;
        readonly List<NamedPipeServerStream> pipes = new List<NamedPipeServerStream>();
        readonly StringBuilder log = new StringBuilder();
        string mkv;
        int wrap;

        Session(bool buffer) { IsBuffer = buffer; }

        public TimeSpan Elapsed { get { return DateTime.Now - Started; } }

        public static string FfmpegPath { get { return ColisApp.Video.Tool("ffmpeg"); } }

        // ================================================================== encodeur

        static readonly string[][] Candidates =
        {
            new[] { "h264_nvenc", "NVIDIA NVENC (carte graphique)" },
            new[] { "h264_amf", "AMD AMF (carte graphique)" },
            new[] { "h264_qsv", "Intel Quick Sync (processeur graphique)" },
            new[] { "libx264", "x264 (processeur, plus lourd)" },
        };

        public static EncoderInfo Encoder(CapSettings s)
        {
            var c = Candidates.FirstOrDefault(x => x[0] == s.Encoder);
            if (c == null) return null;
            return new EncoderInfo { Name = c[0], Label = c[1], Gpu = c[0] != "libx264", Direct = s.EncoderDirect };
        }

        /// <summary>Essaie les encodeurs du plus léger au plus lourd sur 3 images de l'écran (rien n'est enregistré).</summary>
        public static EncoderInfo Detect(CapSettings s, StringBuilder report)
        {
            var ffmpeg = FfmpegPath;
            if (ffmpeg == null) return null;
            foreach (var c in Candidates)
                foreach (bool direct in c[0] == "libx264" ? new[] { false } : new[] { true, false })
                {
                    var args = "-hide_banner -loglevel error -f lavfi -i \"ddagrab=output_idx=" + s.Screen + ":framerate=10\" -frames:v 3 "
                        + (direct ? "" : "-vf hwdownload,format=bgra ") + "-c:v " + c[0] + (c[0] == "libx264" ? " -pix_fmt yuv420p" : "") + " -f null -";
                    string err;
                    int code = Run(ffmpeg, args, 20000, out err);
                    if (report != null) report.AppendLine("   " + c[0] + (direct ? " (direct)" : " (copie)") + " → " + (code == 0 ? "OK" : "non : " + FirstLine(err)));
                    if (code == 0)
                    {
                        s.Encoder = c[0]; s.EncoderDirect = direct;   // l'appelant enregistre
                        return Encoder(s);
                    }
                }
            return null;
        }

        static string FirstLine(string s) { s = (s ?? "").Trim(); int i = s.IndexOf('\n'); return (i > 0 ? s.Substring(0, i) : s).Trim(); }

        public static int Run(string exe, string args, int timeoutMs, out string stderr)
        {
            var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            using (var p = Process.Start(psi))
            {
                var err = p.StandardError.ReadToEndAsync();
                p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } stderr = "trop long"; return -1; }
                stderr = err.Result;
                return p.ExitCode;
            }
        }

        internal static string VideoCodec(EncoderInfo e, int quality, int fps)
        {
            int q;
            switch (e.Name)
            {
                case "h264_nvenc": q = new[] { 27, 23, 19 }[quality]; return "-c:v h264_nvenc -preset p4 -tune hq -rc vbr -cq " + q + " -b:v 0 -maxrate 90M -bufsize 180M -bf 0 -g " + fps;
                case "h264_amf": q = new[] { 26, 22, 18 }[quality]; return "-c:v h264_amf -quality balanced -rc cqp -qp_i " + q + " -qp_p " + (q + 2) + " -bf 0 -g " + fps;
                case "h264_qsv": q = new[] { 27, 23, 19 }[quality]; return "-c:v h264_qsv -preset faster -global_quality " + q + " -bf 0 -g " + fps;
                default: q = new[] { 26, 22, 19 }[quality]; return "-c:v libx264 -preset veryfast -crf " + q + " -pix_fmt yuv420p -bf 0 -g " + fps;
            }
        }

        // ================================================================== démarrer

        /// <summary>buffer = tampon de clips (dossier), sinon enregistrement dans output (.mp4).</summary>
        public static Session Start(CapSettings s, EncoderInfo enc, bool buffer, string output)
        {
            var ses = new Session(buffer);
            try { ses.Launch(s, enc, output); }
            catch { ses.Dispose(); throw; }
            return ses;
        }

        void Launch(CapSettings s, EncoderInfo enc, string output)
        {
            var ffmpeg = FfmpegPath;
            if (ffmpeg == null) throw new Exception("ffmpeg n'est pas installé");
            if (enc == null) throw new Exception("aucun encodeur vidéo trouvé");
            var warn = new List<string>();
            int discordPid = s.SplitTracks && s.DiscordTrack && s.PcSound ? AudioPlan.DiscordRoot() : 0;
            if (s.PcSound)
            {
                if (discordPid != 0)
                {
                    try { Pc = AudioTap.OpenProcess(discordPid, false); Discord = AudioTap.OpenProcess(discordPid, true); }
                    catch (Exception ex)
                    {
                        warn.Add("Discord à part : " + ex.Message);
                        if (Pc != null) { Pc.Dispose(); Pc = null; }
                        if (Discord != null) { Discord.Dispose(); Discord = null; }
                    }
                }
                if (Pc == null) try { Pc = AudioTap.Open(true); } catch (Exception ex) { warn.Add("son du PC : " + ex.Message); }
            }
            if (s.Mic)
            {
                try
                {
                    Mic = AudioTap.Open(false);
                    if (s.MicMode == "ptt") { var key = s.PttKey; Mic.Gate = () => AudioPlan.Held(key); if (Hotkeys.Normalize(key).Length == 0) warn.Add("micro : aucune touche « appuyer pour parler » choisie, il reste coupé"); }
                }
                catch (Exception ex) { warn.Add("micro : " + ex.Message); }
            }
            Target = Screens.Resolve(s);
            if (Target.Note != null) warn.Add(Target.Note);
            if (warn.Count > 0) Warning = string.Join(" ; ", warn);

            // temps zéro commun : l'heure (même horloge que ffmpeg) au lancement
            double t0 = (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            string T0 = t0.ToString("0.000000", CultureInfo.InvariantCulture);
            var a = new StringBuilder("-hide_banner -nostats -loglevel error -y " + (IsBuffer ? "-progress pipe:1 -stats_period 1 " : ""));
            a.Append("-use_wallclock_as_timestamps 1 -f lavfi -i \"" + Screens.Ddagrab(Target, s.Fps) + "\" ");
            var taps = new List<AudioTap>();
            var titles = new List<string>();
            foreach (var t in new[] { Pc, Discord, Mic })
            {
                if (t == null) continue;
                var name = "md-capture-" + Guid.NewGuid().ToString("N").Substring(0, 12);
                var pipe = new NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 1 << 20);
                pipes.Add(pipe); taps.Add(t);
                titles.Add(t == Mic ? "Micro" : t == Discord ? "Discord" : Discord != null ? "Jeu et PC (sans Discord)" : "Son du PC");
                a.Append("-use_wallclock_as_timestamps 1 -f " + t.FfmpegFormat + " -ar " + t.Rate + " -ac " + t.Channels + " -i \\\\.\\pipe\\" + name + " ");
            }
            bool scale = Target.OutH > 0;
            var g = new StringBuilder("[0:v]setpts=PTS-" + T0 + "/TB" + (enc.Direct && !scale ? "" : ",hwdownload,format=bgra") + (scale ? ",scale=" + Target.OutW + ":" + Target.OutH + ":flags=bicubic" : "") + "[v]");
            bool split = s.SplitTracks && taps.Count > 1;
            for (int i = 0; i < taps.Count; i++)
                g.Append(";[" + (i + 1) + ":a]asetpts=PTS-" + T0 + "/TB,aresample=async=1000,aformat=sample_rates=48000:channel_layouts=stereo" + (split ? ",asplit=2[m" + i + "][s" + i + "]" : "[m" + i + "]"));
            if (taps.Count > 1) { for (int i = 0; i < taps.Count; i++) g.Append(i == 0 ? ";" : "").Append("[m" + i + "]"); g.Append("amix=inputs=" + taps.Count + ":duration=longest:normalize=0[a]"); }
            a.Append("-filter_complex \"" + g + "\" -map \"[v]\" ");
            Tracks.Clear();
            if (taps.Count > 0)
            {
                a.Append("-map \"[" + (taps.Count > 1 ? "a" : "m0") + "]\" ");
                Tracks.Add(taps.Count > 1 ? "Tout" : titles[0]);
                if (split) for (int i = 0; i < taps.Count; i++) { a.Append("-map \"[s" + i + "]\" "); Tracks.Add(titles[i]); }
                a.Append("-c:a aac -b:a 160k ");
                for (int i = 0; i < Tracks.Count; i++) a.Append("-metadata:s:a:" + i + " title=\"" + Tracks[i] + "\" ");
            }
            a.Append("-fps_mode cfr -r " + s.Fps + " " + VideoCodec(scale && enc.Direct ? new EncoderInfo { Name = enc.Name, Label = enc.Label, Gpu = enc.Gpu } : enc, Math.Max(0, Math.Min(2, s.Quality)), s.Fps) + " -copyts ");
            if (IsBuffer)
            {
                Output = output;
                Directory.CreateDirectory(output);
                KillOrphans(output);
                foreach (var f in Directory.GetFiles(output)) try { File.Delete(f); } catch { }
                wrap = BufferWrap(s);
                a.Append("-f segment -segment_time " + s.Block + " -segment_format mpegts -segment_wrap " + wrap + " -segment_list \"" + Path.Combine(output, "liste.csv") + "\" -segment_list_type csv -segment_list_size " + wrap
                    + " -reset_timestamps 0 \"" + Path.Combine(output, "t%03d.ts") + "\"");
            }
            else
            {
                Output = output;
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                mkv = Path.Combine(Path.GetDirectoryName(output), Path.GetFileNameWithoutExtension(output) + ".en-cours.mkv");
                a.Append("-avoid_negative_ts make_zero \"" + mkv + "\"");
            }

            var psi = new ProcessStartInfo(ffmpeg, a.ToString()) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardError = true, RedirectStandardOutput = true };
            ff = new Process { StartInfo = psi, EnableRaisingEvents = true };
            ff.ErrorDataReceived += (o, e) => { if (e.Data != null) lock (log) { if (log.Length < 20000) log.AppendLine(e.Data); } };
            int fpsNow = s.Fps;
            ff.OutputDataReceived += (o, e) =>
            {
                if (!IsBuffer || e.Data == null) return;
                string inc = null;
                try { lock (Health) inc = Health.Line(e.Data, DateTime.Now, fpsNow); } catch { }
                if (inc != null) { var cb = Incident; if (cb != null) try { cb(inc); } catch { } }
            };
            ff.Exited += (o, e) => OnExit();
            Started = DateTime.Now;
            ff.Start();
            ChildJob.Add(ff);     // si MyDashboard se ferme d'un coup (mise à jour, plantage), ffmpeg part avec lui
            ff.BeginErrorReadLine(); ff.BeginOutputReadLine();
            try { ff.PriorityClass = ProcessPriorityClass.AboveNormal; } catch { }
            for (int i = 0; i < pipes.Count; i++)
            {
                var pipe = pipes[i]; var tap = taps[i];
                pipe.BeginWaitForConnection(ar =>
                {
                    try { pipe.EndWaitForConnection(ar); tap.Attach(pipe); } catch { }
                }, null);
            }
        }

        public string Log { get { lock (log) return log.ToString(); } }

        /// <summary>Arrête les ffmpeg laissés par un ancien MyDashboard (fermé sans les arrêter) qui écrivent encore
        /// dans ce dossier : leurs morceaux, sans son, se mélangeraient au nouveau tampon et casseraient les clips.</summary>
        static void KillOrphans(string folder)
        {
            try
            {
                var key = folder.TrimEnd('\\').ToLowerInvariant();
                using (var q = new System.Management.ManagementObjectSearcher("SELECT ProcessId, ParentProcessId, CommandLine, CreationDate FROM Win32_Process WHERE Name='ffmpeg.exe'"))
                    foreach (System.Management.ManagementObject p in q.Get())
                        using (p)
                        {
                            var cmd = (p["CommandLine"] as string ?? "").ToLowerInvariant();
                            if (cmd.IndexOf(key, StringComparison.Ordinal) < 0 || cmd.IndexOf("md-capture-", StringComparison.Ordinal) < 0) continue;
                            int pid = Convert.ToInt32(p["ProcessId"]), parent = Convert.ToInt32(p["ParentProcessId"]);
                            DateTime born = System.Management.ManagementDateTimeConverter.ToDateTime((string)p["CreationDate"]);
                            bool orphan;
                            try { using (var par = Process.GetProcessById(parent)) orphan = par.StartTime > born || !par.ProcessName.Equals("MyDashboard", StringComparison.OrdinalIgnoreCase); }
                            catch { orphan = true; }   // le parent n'existe plus
                            if (!orphan) continue;
                            try { using (var o = Process.GetProcessById(pid)) { o.Kill(); o.WaitForExit(5000); } } catch { }
                        }
            }
            catch { }
        }

        void OnExit()
        {
            foreach (var t in new[] { Pc, Discord, Mic }) if (t != null) t.Detach();
            if (!stopping)
            {
                var l = Log.Trim();
                Error = "l'enregistrement s'est arrêté tout seul" + (l.Length > 0 ? " : " + FirstLine(l.Split('\n').Last()) : "");
            }
            if (!IsBuffer) Finish();
            ended = true;
            Cleanup();
            var h = Ended; if (h != null) h(this);
        }

        /// <summary>Enregistrement : transforme le .mkv (sûr en cas de plantage) en .mp4 lisible partout.</summary>
        void Finish()
        {
            if (mkv == null || !File.Exists(mkv)) return;
            if (new FileInfo(mkv).Length < 1024) { try { File.Delete(mkv); } catch { } if (Error == null) Error = "rien n'a été enregistré"; return; }
            string err;
            int code = Run(FfmpegPath, "-hide_banner -loglevel error -y -i \"" + mkv + "\" -map 0 -c copy -movflags +faststart \"" + Output + "\"", 120000, out err);
            if (code == 0 && File.Exists(Output) && new FileInfo(Output).Length > 0) { try { File.Delete(mkv); } catch { } }
            else Output = mkv;      // on garde le .mkv, lisible lui aussi
        }

        /// <summary>Arrête proprement (ffmpeg termine le fichier). Bloque au plus quelques secondes.</summary>
        public void Stop()
        {
            if (ff == null || ended) return;
            stopping = true;
            try { ff.StandardInput.Write("q"); ff.StandardInput.Flush(); } catch { }
            if (!ff.WaitForExit(8000)) try { ff.Kill(); } catch { }
            ff.WaitForExit(3000);
            for (int i = 0; i < 2400 && !ended; i++) Thread.Sleep(50);   // la conversion en .mp4 peut prendre un moment
        }

        void Cleanup()
        {
            foreach (var t in new[] { Pc, Discord, Mic }) if (t != null) t.Dispose();
            foreach (var p in pipes) try { p.Dispose(); } catch { }
            pipes.Clear();
        }

        public void Dispose()
        {
            if (Running) Stop();
            Cleanup();
            if (ff != null) try { ff.Dispose(); } catch { }
        }

        // ================================================================== clips

        /// <summary>Durée déjà gardée dans le tampon (secondes).</summary>
        public double Buffered
        {
            get
            {
                var segs = Segments();
                return segs.Count == 0 ? 0 : segs.Last().End - segs.First().Start;
            }
        }

        class Seg { public string File; public double Start, End; }

        /// <summary>Nombre de morceaux gardés : la durée d'un clip, plus deux morceaux de marge.</summary>
        public static int BufferWrap(CapSettings s) { return (s.ClipSeconds + s.Block - 1) / s.Block + 2; }

        List<Seg> Segments()
        {
            var l = new List<Seg>();
            var csv = Path.Combine(Output, "liste.csv");
            try
            {
                string text;
                using (var fs = new FileStream(csv, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(fs)) text = r.ReadToEnd();
                foreach (var line in text.Split('\n'))
                {
                    var p = line.Trim().Split(',');
                    double st, en;
                    if (p.Length >= 3 && double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out st) && double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out en))
                        l.Add(new Seg { File = Path.Combine(Output, p[0]), Start = st, End = en });
                }
            }
            catch { }
            // la liste peut contenir d'anciens tours du tampon : on garde la suite la plus récente
            l = l.OrderBy(x => x.Start).ToList();
            return l;
        }

        /// <summary>Enregistre les dernières secondes du tampon dans un .mp4. Renvoie le chemin.</summary>
        public string SaveClip(int seconds, string output)
        {
            if (!IsBuffer || !Running) throw new Exception("le tampon de clips n'est pas lancé");
            var segs = Segments();
            var pick = new List<Seg>();
            int last; string next = null;
            if (segs.Count == 0)
            {
                // aucun morceau fini : tout est encore dans le premier, en cours d'écriture
                next = Path.Combine(Output, "t000.ts");
                if (!File.Exists(next) || new FileInfo(next).Length == 0) throw new Exception("le tampon est encore vide, réessaie dans quelques secondes");
            }
            else
            {
                double end = segs.Last().End;
                pick = segs.Where(x => x.End > end - seconds).ToList();
                // le morceau en cours d'écriture (après le dernier de la liste)
                if (int.TryParse(Path.GetFileNameWithoutExtension(pick.Last().File).Substring(1), out last))
                {
                    next = Path.Combine(Output, "t" + ((last + 1) % wrap).ToString("000") + ".ts");
                    if (!File.Exists(next) || File.GetLastWriteTimeUtc(next) < File.GetLastWriteTimeUtc(pick.Last().File)) next = null;
                }
            }
            // le clip se prépare sur le même disque que le tampon (un sous-dossier : le tampon ne touche qu'à ses propres fichiers)
            var tmp = Path.Combine(Output, "clip-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmp);
            try
            {
                // les morceaux MPEG-TS se recollent bout à bout tels quels : un seul fichier, quelle que soit la durée
                // (une liste « concat:a|b|… » dépasserait la longueur de ligne de commande de Windows au-delà de quelques minutes)
                var all = Path.Combine(tmp, "tampon.ts");
                int parts = 0;
                using (var d = File.Create(all))
                    foreach (var f in pick.Select(x => x.File).Concat(next != null ? new[] { next } : new string[0]))
                    {
                        try
                        {
                            using (var src = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) src.CopyTo(d);
                            parts++;
                        }
                        catch { }
                    }
                if (parts == 0) throw new Exception("le tampon n'a pas pu être lu");
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                string err;
                int code = Run(FfmpegPath, "-hide_banner -loglevel error -y -probesize 100M -analyzeduration 30M -sseof -" + seconds + " -i \"" + all + "\" -map 0 -c copy -avoid_negative_ts make_zero -movflags +faststart \"" + output + "\"", 900000, out err);
                if (code != 0 || !File.Exists(output)) throw new Exception("le clip n'a pas pu être écrit : " + FirstLine(err));
                return output;
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }

        // ================================================================== noms de fichiers

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);

        /// <summary>Nom du programme au premier plan (le jeu), pour nommer les clips.</summary>
        public static string ForegroundName()
        {
            try
            {
                int pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
                if (pid == 0 || pid == Process.GetCurrentProcess().Id) return null;
                using (var p = Process.GetProcessById(pid))
                {
                    if (p.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase)) return null;
                    string name = null;
                    try { name = FileVersionInfo.GetVersionInfo(p.MainModule.FileName).ProductName; } catch { }
                    if (string.IsNullOrWhiteSpace(name) || name.Length > 40 || name.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase)) name = p.ProcessName;
                    return Clean(name);
                }
            }
            catch { return null; }
        }

        public static string Clean(string s)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, ' ');
            s = s.Replace("™", "").Replace("®", "").Trim();
            return s.Length == 0 ? null : s;
        }

        public static string NewName(string folder, string prefix)
        {
            var b = Path.Combine(folder, prefix + " " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"));
            var p = b + ".mp4"; int n = 2;
            while (File.Exists(p)) p = b + " (" + (n++) + ").mp4";
            return p;
        }
    }
}
