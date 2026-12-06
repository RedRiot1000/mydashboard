using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MyDashboard.ColisApp;

namespace MyDashboard.FichiersApp
{
    public enum Kind { Image, Video, Audio, Doc, Sheet, Slides, Pdf, Other }

    public class ConvJob
    {
        public string Source, Output, Error;
        public Kind Kind;
        public long Size;
        public double Progress;      // 0..1
        public string State = "attente";   // attente, encours, fini, erreur, annule
    }

    /// <summary>Réglages choisis dans la page, par sorte de fichier.</summary>
    public class ConvOptions
    {
        public string ImageTo = "jpg", VideoTo = "mp4", AudioTo = "mp3", DocTo = "pdf", SheetTo = "pdf", SlidesTo = "pdf", PdfTo = "docx";
        public int ImageMax;          // côté le plus long, 0 = taille d'origine
        public int ImageQuality = 90; // JPG / WebP
        public int VideoHeight;       // 0 = d'origine
        public int VideoQuality = 1;  // 0 sans réencoder (si possible), 1 haute, 2 normale, 3 légère
        public int AudioKbps = 192;
    }

    public static class Converter
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        public static readonly string[] ImageExt = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".ico", ".jfif" };
        public static readonly string[] AudioExt = { ".mp3", ".wav", ".ogg", ".flac", ".m4a", ".aac", ".opus", ".wma", ".aiff", ".aif" };

        public static readonly string[] DocExt = { ".doc", ".docx", ".docm", ".dot", ".dotx", ".odt", ".ott", ".rtf", ".txt", ".wps", ".wpd", ".fodt" };
        public static readonly string[] SheetExt = { ".xls", ".xlsx", ".xlsm", ".xlsb", ".ods", ".ots", ".csv", ".fods" };
        public static readonly string[] SlidesExt = { ".ppt", ".pptx", ".pptm", ".pps", ".ppsx", ".odp", ".otp", ".fodp" };

        public static Kind KindOf(string path)
        {
            var e = Path.GetExtension(path ?? "").ToLowerInvariant();
            if (ImageExt.Contains(e)) return Kind.Image;
            if (Video.Extensions.Contains(e)) return Kind.Video;
            if (AudioExt.Contains(e)) return Kind.Audio;
            if (DocExt.Contains(e)) return Kind.Doc;
            if (SheetExt.Contains(e)) return Kind.Sheet;
            if (SlidesExt.Contains(e)) return Kind.Slides;
            if (e == ".pdf") return Kind.Pdf;
            return Kind.Other;
        }

        public static bool IsOffice(Kind k) { return k == Kind.Doc || k == Kind.Sheet || k == Kind.Slides || k == Kind.Pdf; }
        public static bool NeedsOffice(string src) { return IsOffice(KindOf(src)); }

        public static readonly string[][] DocTargets = { new[] { "pdf", "PDF" }, new[] { "docx", "Word (DOCX)" }, new[] { "odt", "LibreOffice (ODT)" }, new[] { "doc", "Ancien Word (DOC)" }, new[] { "rtf", "RTF" }, new[] { "txt", "Texte (TXT)" } };
        public static readonly string[][] SheetTargets = { new[] { "pdf", "PDF" }, new[] { "xlsx", "Excel (XLSX)" }, new[] { "ods", "LibreOffice (ODS)" }, new[] { "xls", "Ancien Excel (XLS)" }, new[] { "csv", "CSV" } };
        public static readonly string[][] SlidesTargets = { new[] { "pdf", "PDF" }, new[] { "pptx", "PowerPoint (PPTX)" }, new[] { "odp", "LibreOffice (ODP)" }, new[] { "ppt", "Ancien PowerPoint (PPT)" } };
        public static readonly string[][] PdfTargets = { new[] { "docx", "Word (DOCX)" }, new[] { "odt", "LibreOffice (ODT)" }, new[] { "txt", "Texte (TXT)" } };

        public static string[][] Targets(Kind k)
        {
            switch (k)
            {
                case Kind.Image: return ImageTargets;
                case Kind.Video: return VideoTargets;
                case Kind.Doc: return DocTargets;
                case Kind.Sheet: return SheetTargets;
                case Kind.Slides: return SlidesTargets;
                case Kind.Pdf: return PdfTargets;
                default: return AudioTargets;
            }
        }

        /// <summary>Formats proposés pour chaque sorte : clé, libellé.</summary>
        public static readonly string[][] ImageTargets = { new[] { "jpg", "JPG" }, new[] { "png", "PNG" }, new[] { "webp", "WebP" }, new[] { "ico", "ICO (icône)" }, new[] { "bmp", "BMP" }, new[] { "gif", "GIF" }, new[] { "tiff", "TIFF" } };
        public static readonly string[][] VideoTargets = { new[] { "mp4", "MP4" }, new[] { "mkv", "MKV" }, new[] { "webm", "WebM" }, new[] { "gif", "GIF animé" }, new[] { "mp3", "Son seul (MP3)" }, new[] { "wav", "Son seul (WAV)" } };
        public static readonly string[][] AudioTargets = { new[] { "mp3", "MP3" }, new[] { "wav", "WAV" }, new[] { "flac", "FLAC" }, new[] { "ogg", "OGG" }, new[] { "m4a", "M4A (AAC)" }, new[] { "opus", "Opus" } };

        public static string TargetExt(Kind k, ConvOptions o)
        {
            switch (k)
            {
                case Kind.Image: return o.ImageTo;
                case Kind.Video: return o.VideoTo;
                case Kind.Doc: return o.DocTo;
                case Kind.Sheet: return o.SheetTo;
                case Kind.Slides: return o.SlidesTo;
                case Kind.Pdf: return o.PdfTo;
                default: return o.AudioTo;
            }
        }

        /// <summary>Faut-il ffmpeg pour ce fichier ? (les images classiques se font sans)</summary>
        public static bool NeedsFfmpeg(string src, ConvOptions o)
        {
            var k = KindOf(src);
            if (k == Kind.Video || k == Kind.Audio) return true;
            return k == Kind.Image && (o.ImageTo == "webp" || Path.GetExtension(src).ToLowerInvariant() == ".webp");
        }

        /// <summary>Nom de sortie à côté de l'original : « photo.png » → « photo.jpg » ; « photo (2).jpg » si déjà pris.</summary>
        public static string OutputPath(string src, string ext)
        {
            var dir = Path.GetDirectoryName(src);
            var b = Path.GetFileNameWithoutExtension(src);
            var p = Path.Combine(dir, b + "." + ext);
            for (int i = 2; File.Exists(p) || string.Equals(p, src, StringComparison.OrdinalIgnoreCase); i++) p = Path.Combine(dir, b + " (" + i + ")." + ext);
            return p;
        }

        /// <summary>Convertit un fichier. Lève une exception en cas d'échec ; progress reçoit 0..1.</summary>
        public static void Convert(ConvJob j, ConvOptions o, Action<double> progress, Func<bool> cancelled)
        {
            string ext = TargetExt(j.Kind, o);
            j.Output = OutputPath(j.Source, ext);
            string part = j.Output + ".partiel" + Path.GetExtension(j.Output);
            try
            {
                if (j.Kind == Kind.Image) ConvertImage(j.Source, part, ext, o);
                else if (IsOffice(j.Kind)) { progress(0.5); Office.Convert(j.Source, part, ext, cancelled); }
                else ConvertMedia(j, part, ext, o, progress, cancelled);
                if (!File.Exists(part) || new FileInfo(part).Length == 0) throw new Exception("rien n'a été produit");
                File.Move(part, j.Output);
            }
            finally { try { if (File.Exists(part)) File.Delete(part); } catch { } }
            progress(1);
        }

        // ================================================================== images (GDI+, ffmpeg pour le WebP)

        static void ConvertImage(string src, string dst, string ext, ConvOptions o)
        {
            string tmpIn = null;
            try
            {
                string input = src;
                if (Path.GetExtension(src).ToLowerInvariant() == ".webp")
                {
                    tmpIn = Path.Combine(Path.GetTempPath(), "md-conv-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".png");
                    Ffmpeg("-y -hide_banner -i \"" + src + "\" -frames:v 1 \"" + tmpIn + "\"", 0, null, () => false);
                    input = tmpIn;
                }
                using (var orig = LoadOriented(input))
                {
                    int w = orig.Width, h = orig.Height;
                    if (ext == "ico") { WriteIco(orig, dst); return; }
                    if (o.ImageMax > 0 && Math.Max(w, h) > o.ImageMax)
                    {
                        double k = (double)o.ImageMax / Math.Max(w, h);
                        w = Math.Max(1, (int)Math.Round(w * k)); h = Math.Max(1, (int)Math.Round(h * k));
                    }
                    bool opaque = ext == "jpg" || ext == "bmp";
                    using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                    {
                        using (var g = Graphics.FromImage(bmp))
                        {
                            if (opaque) g.Clear(Color.White);   // la transparence devient du blanc (et pas du noir)
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.CompositingQuality = CompositingQuality.HighQuality;
                            using (var ia = new ImageAttributes()) { ia.SetWrapMode(WrapMode.TileFlipXY); g.DrawImage(orig, new Rectangle(0, 0, w, h), 0, 0, orig.Width, orig.Height, GraphicsUnit.Pixel, ia); }
                        }
                        switch (ext)
                        {
                            case "jpg":
                                var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
                                using (var ep = new EncoderParameters(1)) { ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)o.ImageQuality); bmp.Save(dst, codec, ep); }
                                break;
                            case "png": bmp.Save(dst, ImageFormat.Png); break;
                            case "bmp": using (var b24 = bmp.Clone(new Rectangle(0, 0, w, h), PixelFormat.Format24bppRgb)) b24.Save(dst, ImageFormat.Bmp); break;
                            case "gif": bmp.Save(dst, ImageFormat.Gif); break;
                            case "tiff": bmp.Save(dst, ImageFormat.Tiff); break;
                            case "webp":
                                var tmp = Path.Combine(Path.GetTempPath(), "md-conv-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".png");
                                try
                                {
                                    bmp.Save(tmp, ImageFormat.Png);
                                    Ffmpeg("-y -hide_banner -i \"" + tmp + "\" -c:v libwebp -quality " + o.ImageQuality + " -f webp \"" + dst + "\"", 0, null, () => false);
                                }
                                finally { try { File.Delete(tmp); } catch { } }
                                break;
                            default: throw new Exception("format inconnu : " + ext);
                        }
                    }
                }
            }
            finally { if (tmpIn != null) try { File.Delete(tmpIn); } catch { } }
        }

        /// <summary>Charge l'image en mémoire (sans garder le fichier ouvert) et la tourne selon l'EXIF des photos de téléphone.</summary>
        static Bitmap LoadOriented(string path)
        {
            Bitmap b;
            using (var fs = File.OpenRead(path))
            using (var img = Image.FromStream(fs))
            {
                int orient = 1;
                try { if (img.PropertyIdList.Contains(0x0112)) orient = BitConverter.ToUInt16(img.GetPropertyItem(0x0112).Value, 0); } catch { }
                b = new Bitmap(img);
                var rf = orient == 2 ? RotateFlipType.RotateNoneFlipX : orient == 3 ? RotateFlipType.Rotate180FlipNone : orient == 4 ? RotateFlipType.Rotate180FlipX
                    : orient == 5 ? RotateFlipType.Rotate90FlipX : orient == 6 ? RotateFlipType.Rotate90FlipNone : orient == 7 ? RotateFlipType.Rotate270FlipX
                    : orient == 8 ? RotateFlipType.Rotate270FlipNone : RotateFlipType.RotateNoneFlipNone;
                if (rf != RotateFlipType.RotateNoneFlipNone) b.RotateFlip(rf);
            }
            return b;
        }

        /// <summary>Icône Windows : 16, 24, 32, 48, 64, 128 et 256 px (image carrée, centrée), en PNG dans le .ico.</summary>
        public static void WriteIco(Image src, string dst)
        {
            var sizes = new[] { 16, 24, 32, 48, 64, 128, 256 };
            var pngs = new List<byte[]>();
            foreach (var s in sizes)
                using (var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Transparent);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        double k = (double)s / Math.Max(src.Width, src.Height);
                        int w = Math.Max(1, (int)Math.Round(src.Width * k)), h = Math.Max(1, (int)Math.Round(src.Height * k));
                        g.DrawImage(src, (s - w) / 2, (s - h) / 2, w, h);
                    }
                    using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); pngs.Add(ms.ToArray()); }
                }
            using (var f = File.Create(dst))
            using (var w = new BinaryWriter(f))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
                    w.Write(pngs[i].Length); w.Write(offset);
                    offset += pngs[i].Length;
                }
                foreach (var p in pngs) w.Write(p);
            }
        }

        // ================================================================== vidéos et sons (ffmpeg)

        public static double Duration(string path)
        {
            var probe = Video.Tool("ffprobe");
            if (probe == null) return 0;
            try
            {
                var psi = new ProcessStartInfo(probe, "-v error -show_entries format=duration -of csv=p=0 \"" + path + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                using (var p = Process.Start(psi))
                {
                    var o = p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
                    p.WaitForExit(15000);
                    double d; return double.TryParse(o.Trim(), NumberStyles.Float, C, out d) ? d : 0;
                }
            }
            catch { return 0; }
        }

        public static string MediaArgs(Kind k, string ext, ConvOptions o, bool copy)
        {
            int crf = o.VideoQuality <= 1 ? 20 : o.VideoQuality == 2 ? 23 : 28;
            string scale = o.VideoHeight > 0 ? "scale=-2:'min(" + o.VideoHeight + ",ih)'" : null;
            string ab = " -b:a " + o.AudioKbps + "k";
            if (k == Kind.Video)
                switch (ext)
                {
                    case "mp4":
                    case "mkv":
                        if (copy) return "-map 0:v? -map 0:a? -c copy" + (ext == "mp4" ? " -movflags +faststart" : "");
                        return "-map 0:v:0 -map 0:a? -c:v libx264 -preset medium -crf " + crf + " -pix_fmt yuv420p" + (scale != null ? " -vf \"" + scale + "\"" : "")
                            + " -c:a aac -b:a 192k" + (ext == "mp4" ? " -movflags +faststart" : "");
                    case "webm":
                        return "-map 0:v:0 -map 0:a? -c:v libvpx-vp9 -crf " + (crf + 10) + " -b:v 0 -row-mt 1 -deadline good -cpu-used 4" + (scale != null ? " -vf \"" + scale + "\"" : "") + " -c:a libopus -b:a 128k";
                    case "gif":
                        int gh = o.VideoHeight > 0 ? Math.Min(o.VideoHeight, 720) : 480;
                        return "-filter_complex \"fps=15,scale=-2:'min(" + gh + ",ih)':flags=lanczos,split[a][b];[a]palettegen=stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=4\" -loop 0";
                    case "mp3": return "-vn -c:a libmp3lame" + ab;
                    case "wav": return "-vn -c:a pcm_s16le";
                }
            switch (ext)
            {
                case "mp3": return "-vn -c:a libmp3lame" + ab;
                case "wav": return "-vn -c:a pcm_s16le";
                case "flac": return "-vn -c:a flac";
                case "ogg": return "-vn -c:a libvorbis" + ab;
                case "m4a": return "-vn -c:a aac" + ab;
                case "opus": return "-vn -c:a libopus -b:a " + Math.Min(o.AudioKbps, 256) + "k";
            }
            throw new Exception("format inconnu : " + ext);
        }

        static void ConvertMedia(ConvJob j, string part, string ext, ConvOptions o, Action<double> progress, Func<bool> cancelled)
        {
            double len = Duration(j.Source);
            string fmt = ext == "m4a" ? "ipod" : ext == "mkv" ? "matroska" : ext == "opus" ? "opus" : ext;
            Func<bool, string> args = copy => "-y -hide_banner -nostats -progress pipe:1 -i \"" + j.Source + "\" " + MediaArgs(j.Kind, ext, o, copy) + " -f " + fmt + " \"" + part + "\"";
            if (j.Kind == Kind.Video && o.VideoQuality == 0 && (ext == "mp4" || ext == "mkv"))
            {
                // sans réencoder : instantané, mais certains codecs ne rentrent pas dans un MP4 → on réencode alors
                try { Ffmpeg(args(true), len, progress, cancelled); return; }
                catch (OperationCanceledException) { throw; }
                catch { try { if (File.Exists(part)) File.Delete(part); } catch { } }
            }
            Ffmpeg(args(false), len, progress, cancelled);
        }

        public static void Ffmpeg(string args, double length, Action<double> progress, Func<bool> cancelled)
        {
            var exe = Video.Tool("ffmpeg");
            if (exe == null) throw new Exception("ffmpeg manquant");
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            var err = new Queue<string>();
            using (var proc = Process.Start(psi))
            {
                proc.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (err) { err.Enqueue(e.Data); while (err.Count > 12) err.Dequeue(); } };
                proc.BeginErrorReadLine();
                try { proc.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                string line;
                while ((line = proc.StandardOutput.ReadLine()) != null)
                {
                    if (cancelled()) { try { proc.Kill(); } catch { } proc.WaitForExit(3000); throw new OperationCanceledException(); }
                    if (progress != null && (line.StartsWith("out_time_us=") || line.StartsWith("out_time_ms=")))
                    {
                        long us;
                        if (long.TryParse(line.Substring(line.IndexOf('=') + 1), out us) && length > 0) progress(Math.Max(0, Math.Min(0.99, us / 1e6 / length)));
                    }
                }
                proc.WaitForExit();
                if (cancelled()) throw new OperationCanceledException();
                if (proc.ExitCode != 0)
                {
                    string msg;
                    lock (err) msg = err.Count > 0 ? err.Last() : "code " + proc.ExitCode;
                    throw new Exception("ffmpeg : " + msg);
                }
            }
        }
    }
}
