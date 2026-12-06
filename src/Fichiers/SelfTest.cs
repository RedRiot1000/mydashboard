using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;

namespace MyDashboard.FichiersApp
{
    /// <summary>--fichiers-test &lt;fichier&gt; : tests sans fenêtre dans un dossier temporaire (effacé à la fin).</summary>
    public static class SelfTest
    {
        public static void Run(string outFile)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            var root = Path.Combine(Path.GetTempPath(), "md-fichiers-test-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(root);
            var t0 = DateTime.Now;
            try
            {
                // ------------------------------------------------------------------ documents (LibreOffice)
                check(Converter.KindOf("a.DOCX") == Kind.Doc && Converter.KindOf("b.xlsx") == Kind.Sheet && Converter.KindOf("c.pptx") == Kind.Slides && Converter.KindOf("d.pdf") == Kind.Pdf
                    && Converter.KindOf("e.odt") == Kind.Doc && Converter.KindOf("f.csv") == Kind.Sheet && Converter.KindOf("g.zip") == Kind.Other, "Documents reconnus (Word, Excel, PowerPoint, PDF, LibreOffice)");
                var oc = new ConvOptions();
                check(new[] { Kind.Doc, Kind.Sheet, Kind.Slides, Kind.Pdf }.All(k => Converter.Targets(k).Any(t => t[0] == Converter.TargetExt(k, oc))), "Format proposé par défaut pour chaque sorte de document");
                var so = Office.Soffice();
                sb.AppendLine("(info) LibreOffice : " + (so ?? "pas installé"));
                if (so != null)
                {
                    var txt = Path.Combine(root, "Lettre à Zoé, été.txt");
                    File.WriteAllText(txt, "Bonjour Zoé,\r\nCeci est un essai de conversion.\r\n", new UTF8Encoding(false));   // sans signature, comme le Bloc-notes
                    foreach (var to in new[] { "pdf", "docx", "odt" })
                    {
                        var dj = new ConvJob { Source = txt, Kind = Kind.Doc };
                        var o2 = new ConvOptions { DocTo = to };
                        try { Converter.Convert(dj, o2, p => { }, () => false); check(File.Exists(dj.Output) && new FileInfo(dj.Output).Length > 200, "Texte → " + to.ToUpperInvariant() + " : " + Path.GetFileName(dj.Output) + " (" + new FileInfo(dj.Output).Length + " o)"); }
                        catch (Exception ex) { check(false, "Texte → " + to + " : " + ex.Message); }
                    }
                    var docx = Directory.GetFiles(root, "*.docx").FirstOrDefault();
                    if (docx != null)
                        using (var z = System.IO.Compression.ZipFile.OpenRead(docx))
                        using (var r = new StreamReader(z.GetEntry("word/document.xml").Open(), Encoding.UTF8))
                            check(r.ReadToEnd().Contains("Zoé"), "Accents gardés (texte UTF-8 sans signature → Word)");
                    var csv = Path.Combine(root, "tableau.csv");
                    File.WriteAllText(csv, "nom,prix\r\npomme,2\r\npoire,3\r\n");
                    foreach (var to in new[] { "xlsx", "ods", "pdf" })
                    {
                        var sj = new ConvJob { Source = csv, Kind = Kind.Sheet };
                        try { Converter.Convert(sj, new ConvOptions { SheetTo = to }, p => { }, () => false); check(File.Exists(sj.Output) && new FileInfo(sj.Output).Length > 200, "Tableur → " + to.ToUpperInvariant()); }
                        catch (Exception ex) { check(false, "Tableur → " + to + " : " + ex.Message); }
                    }
                    var pdf = Directory.GetFiles(root, "*.pdf").FirstOrDefault(p => Path.GetFileName(p).StartsWith("Lettre"));
                    if (pdf != null)
                    {
                        var pj = new ConvJob { Source = pdf, Kind = Kind.Pdf };
                        try { Converter.Convert(pj, new ConvOptions { PdfTo = "docx" }, p => { }, () => false); check(File.Exists(pj.Output) && new FileInfo(pj.Output).Length > 200, "PDF → Word : " + Path.GetFileName(pj.Output)); }
                        catch (Exception ex) { check(false, "PDF → Word : " + ex.Message); }
                    }
                }

                // ------------------------------------------------------------------ renommage
                var nat = new List<string> { "photo 10.jpg", "photo 2.jpg", "Photo 1.jpg" }; nat.Sort(Natural.Instance);
                check(string.Join("|", nat) == "Photo 1.jpg|photo 2.jpg|photo 10.jpg", "Tri naturel (2 avant 10)");

                var d = Path.Combine(root, "ren"); Directory.CreateDirectory(d);
                Func<string, string, string> mk = (nm, c) => { var p = Path.Combine(d, nm); File.WriteAllText(p, c); return p; };
                mk("IMG_001.JPG", "a"); mk("IMG_002.JPG", "b"); mk("IMG_010.JPG", "c");
                File.SetLastWriteTime(Path.Combine(d, "IMG_010.JPG"), new DateTime(2024, 1, 5, 10, 0, 0));
                File.SetLastWriteTime(Path.Combine(d, "IMG_001.JPG"), new DateTime(2024, 1, 6, 10, 0, 0));
                File.SetLastWriteTime(Path.Combine(d, "IMG_002.JPG"), new DateTime(2024, 1, 7, 10, 0, 0));
                Func<List<RenameItem>> items = () => Directory.GetFiles(d).Select(Renamer.Item).ToList();
                var pv = Renamer.Preview(items(), new RenameRules { Find = "IMG_", Replace = "Vacances ", Ext = 1 });
                check(string.Join("|", pv.Select(i => i.NewName)) == "Vacances 001.jpg|Vacances 002.jpg|Vacances 010.jpg", "Remplacer + extension en minuscules : " + string.Join("|", pv.Select(i => i.NewName)));
                pv = Renamer.Preview(items(), new RenameRules { Number = 3, Prefix = "Plage ", NumberDigits = 2, Order = 1 });
                check(string.Join("|", pv.Select(i => i.Name + ">" + i.NewName)) == "IMG_010.JPG>Plage 01.JPG|IMG_001.JPG>Plage 02.JPG|IMG_002.JPG>Plage 03.JPG", "Numéroter à la place du nom, dans l'ordre des dates");
                pv = Renamer.Preview(items(), new RenameRules { Date = 1, DateTaken = true, Number = 2, Find = @"IMG_\d+", UseRegex = true, Replace = "Ski", Sep = "_" });
                check(pv[0].NewName == "2024-01-06_Ski_01.JPG", "Date (repli sur la modification sans EXIF) + expression régulière + séparateur : " + pv[0].NewName);
                check(Renamer.ApplyCase("le SEIGNEUR des anneaux", 3) == "Le Seigneur Des Anneaux" && Renamer.ApplyCase("ÉTÉ indien", 4) == "Été indien", "Majuscules (chaque mot, première lettre)");
                pv = Renamer.Preview(items(), new RenameRules { Find = @"\d", UseRegex = true, Replace = "" });
                check(pv.All(i => i.Problem != null && i.Problem.Contains("même nom")), "Deux fichiers qui finiraient avec le même nom : bloqués");
                mk("Vacances 001.JPG", "x");
                pv = Renamer.Preview(items(), new RenameRules { Find = "IMG_", Replace = "Vacances " });
                check(pv.Single(i => i.Name == "IMG_001.JPG").Problem != null && pv.Single(i => i.Name == "IMG_002.JPG").Problem == null, "Nom déjà pris dans le dossier : ce fichier-là n'est pas renommé");
                File.Delete(Path.Combine(d, "Vacances 001.JPG"));
                pv = Renamer.Preview(items(), new RenameRules { Suffix = "?" });
                check(pv.All(i => i.Problem != null && i.Problem.Contains("interdit")), "Caractère interdit repéré");
                pv = Renamer.Preview(items(), new RenameRules { Find = "(", UseRegex = true });
                check(pv.All(i => i.Problem != null && i.Problem.StartsWith("expression invalide")), "Expression régulière invalide : rien n'est renommé");

                // échange a ↔ b + changement de casse seule
                var d2 = Path.Combine(root, "swap"); Directory.CreateDirectory(d2);
                File.WriteAllText(Path.Combine(d2, "a.txt"), "AAA"); File.WriteAllText(Path.Combine(d2, "b.txt"), "BBB"); File.WriteAllText(Path.Combine(d2, "Casse.TXT"), "CCC");
                var it2 = Directory.GetFiles(d2).Select(Renamer.Item).ToList();
                foreach (var it in it2) it.NewName = it.Name == "a.txt" ? "b.txt" : it.Name == "b.txt" ? "a.txt" : "casse.txt";
                var errs = new List<string>();
                int n = Renamer.Apply(it2, errs);
                var names = Directory.GetFiles(d2).Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal).ToList();
                check(n == 3 && errs.Count == 0 && File.ReadAllText(Path.Combine(d2, "a.txt")) == "BBB" && File.ReadAllText(Path.Combine(d2, "b.txt")) == "AAA" && names.Contains("casse.txt"),
                    "Renommage réel : échange a ↔ b et casse seule (" + string.Join(", ", names) + (errs.Count > 0 ? " — " + string.Join(" ; ", errs) : "") + ")");
                DateTime when;
                check(Renamer.LastSteps(out when).Count == 3 && (DateTime.Now - when).TotalMinutes < 1, "Dernier renommage mémorisé pour l'annuler");
                errs.Clear();
                n = Renamer.Undo(errs);
                names = Directory.GetFiles(d2).Select(Path.GetFileName).ToList();
                check(n == 3 && File.ReadAllText(Path.Combine(d2, "a.txt")) == "AAA" && names.Contains("Casse.TXT") && Renamer.LastSteps(out when) == null, "Annuler remet les anciens noms");
                check(!Directory.GetFiles(d2).Any(f => Path.GetFileName(f).StartsWith(".md-renommage")), "Aucun nom provisoire qui traîne");

                // ------------------------------------------------------------------ images
                var di = Path.Combine(root, "img"); Directory.CreateDirectory(di);
                var png = Path.Combine(di, "logo.png");
                using (var b = new Bitmap(400, 200, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(b)) { g.Clear(Color.Transparent); g.FillEllipse(Brushes.OrangeRed, 150, 50, 100, 100); }
                    b.Save(png, ImageFormat.Png);
                }
                var o = new ConvOptions { ImageTo = "jpg", ImageMax = 100 };
                var j = new ConvJob { Source = png, Kind = Kind.Image };
                Converter.Convert(j, o, p => { }, () => false);
                using (var r = new Bitmap(j.Output))
                    check(Path.GetFileName(j.Output) == "logo.jpg" && r.Width == 100 && r.Height == 50 && r.GetPixel(2, 2).R > 240 && r.GetPixel(2, 2).G > 240, "PNG transparent → JPG réduit à 100 px, fond blanc (" + r.Width + "×" + r.Height + ")");
                var j2 = new ConvJob { Source = png, Kind = Kind.Image };
                Converter.Convert(j2, o, p => { }, () => false);
                check(Path.GetFileName(j2.Output) == "logo (2).jpg", "Nom déjà pris : « logo (2).jpg »");
                var j3 = new ConvJob { Source = png, Kind = Kind.Image };
                Converter.Convert(j3, new ConvOptions { ImageTo = "ico" }, p => { }, () => false);
                var ico = File.ReadAllBytes(j3.Output);
                check(ico[2] == 1 && BitConverter.ToInt16(ico, 4) == 7 && ico.Length > 2000, "Icône .ico (7 tailles de 16 à 256 px)");
                foreach (var f in new[] { "png", "bmp", "gif", "tiff" })
                {
                    var jj = new ConvJob { Source = j.Output, Kind = Kind.Image };
                    Converter.Convert(jj, new ConvOptions { ImageTo = f }, p => { }, () => false);
                    using (var r = Image.FromFile(jj.Output)) check(r.Width == 100, "JPG → " + f.ToUpperInvariant());
                }
                check(File.Exists(png) && !Directory.GetFiles(di).Any(f => f.Contains(".partiel")), "L'original est intact et aucun fichier partiel ne reste");

                // ------------------------------------------------------------------ ffmpeg
                if (!ColisApp.Video.Ready) sb.AppendLine("(ffmpeg absent : tests vidéo et son sautés)");
                else
                {
                    var webp = new ConvJob { Source = png, Kind = Kind.Image };
                    Converter.Convert(webp, new ConvOptions { ImageTo = "webp", ImageQuality = 80 }, p => { }, () => false);
                    var hdr = Encoding.ASCII.GetString(File.ReadAllBytes(webp.Output), 8, 4);
                    check(hdr == "WEBP", "PNG → WebP (" + new FileInfo(webp.Output).Length + " octets)");
                    var back = new ConvJob { Source = webp.Output, Kind = Kind.Image };
                    Converter.Convert(back, new ConvOptions { ImageTo = "png" }, p => { }, () => false);
                    using (var r = Image.FromFile(back.Output)) check(r.Width == 400, "WebP → PNG");

                    var da = Path.Combine(root, "son"); Directory.CreateDirectory(da);
                    var wav = Path.Combine(da, "bip.wav");
                    WriteWav(wav, 2.0);
                    foreach (var f in new[] { "mp3", "flac", "ogg", "m4a", "opus" })
                    {
                        var jj = new ConvJob { Source = wav, Kind = Kind.Audio };
                        var t = DateTime.Now;
                        try
                        {
                            Converter.Convert(jj, new ConvOptions { AudioTo = f, AudioKbps = 128 }, p => { }, () => false);
                            double dur = Converter.Duration(jj.Output);
                            check(Math.Abs(dur - 2.0) < 0.15, "WAV → " + f.ToUpperInvariant() + " (" + dur.ToString("0.00") + " s, " + new FileInfo(jj.Output).Length / 1024 + " Ko, " + (int)(DateTime.Now - t).TotalMilliseconds + " ms)");
                        }
                        catch (Exception ex) { check(false, "WAV → " + f + " : " + ex.Message); }
                    }

                    var dv = Path.Combine(root, "video"); Directory.CreateDirectory(dv);
                    var mkv = Path.Combine(dv, "essai.mkv");
                    Converter.Ffmpeg("-y -hide_banner -f lavfi -i testsrc2=size=640x360:rate=30:duration=3 -f lavfi -i sine=frequency=440:duration=3 -c:v libx264 -preset ultrafast -pix_fmt yuv420p -c:a aac -shortest \"" + mkv + "\"", 0, null, () => false);
                    check(File.Exists(mkv), "Vidéo d'essai créée (3 s, 640×360)");
                    var cases = new[] {
                        new { To = "mp4", Q = 0, H = 0, Label = "MKV → MP4 sans réencoder" },
                        new { To = "mp4", Q = 3, H = 240, Label = "MKV → MP4 réencodé en 240p" },
                        new { To = "webm", Q = 2, H = 0, Label = "MKV → WebM" },
                        new { To = "gif", Q = 1, H = 0, Label = "MKV → GIF animé" },
                        new { To = "mp3", Q = 1, H = 0, Label = "MKV → son seul (MP3)" } };
                    foreach (var c in cases)
                    {
                        var jj = new ConvJob { Source = mkv, Kind = Kind.Video };
                        var t = DateTime.Now; double last = 0; int calls = 0;
                        try
                        {
                            Converter.Convert(jj, new ConvOptions { VideoTo = c.To, VideoQuality = c.Q, VideoHeight = c.H }, p => { last = p; calls++; }, () => false);
                            double dur = Converter.Duration(jj.Output);
                            check(new FileInfo(jj.Output).Length > 1000 && (c.To == "gif" || Math.Abs(dur - 3) < 0.3), c.Label + " (" + Path.GetFileName(jj.Output) + ", " + new FileInfo(jj.Output).Length / 1024 + " Ko, " + dur.ToString("0.0") + " s, " + (int)(DateTime.Now - t).TotalMilliseconds + " ms, progression " + calls + "×)");
                        }
                        catch (Exception ex) { check(false, c.Label + " : " + ex.Message); }
                    }
                    // arrêt en cours de route : pas de fichier partiel
                    var big = new ConvJob { Source = mkv, Kind = Kind.Video };
                    bool stop = false;
                    try { Converter.Convert(big, new ConvOptions { VideoTo = "webm", VideoQuality = 1 }, p => { stop = true; }, () => stop); check(false, "Arrêt : la conversion aurait dû s'arrêter"); }
                    catch (OperationCanceledException) { check(!Directory.GetFiles(dv).Any(f => f.Contains(".partiel")), "Arrêter une conversion ne laisse pas de fichier partiel"); }
                    catch (Exception ex) { check(false, "Arrêt : " + ex.Message); }
                }

                // ------------------------------------------------------------------ fichier bloqué
                var dl = Path.Combine(root, "bloque"); Directory.CreateDirectory(Path.Combine(dl, "sous"));
                var lf = Path.Combine(dl, "sous", "tenu.txt");
                File.WriteAllText(lf, "x");
                int sc;
                using (var hold = new FileStream(lf, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    var t = DateTime.Now;
                    var l = Locks.Find(lf, out sc);
                    check(l.Count == 1 && l[0].IsSelf && l[0].Pid == Process.GetCurrentProcess().Id, "Fichier tenu ouvert : le programme qui le tient est trouvé (" + string.Join(", ", l.Select(x => x.Name + " n°" + x.Pid)) + ", " + (int)(DateTime.Now - t).TotalMilliseconds + " ms)");
                    l = Locks.Find(dl, out sc);
                    check(l.Any(x => x.IsSelf) && sc == 1, "Dossier : un fichier tenu dans un sous-dossier est trouvé");
                    check(Locks.Kill(l.First(x => x.IsSelf)) != null, "MyDashboard refuse de se fermer lui-même");
                }
                check(Locks.Find(lf, out sc).Count == 0, "Fichier relâché : plus personne ne le tient");
                var win = Locks.Find(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + @"\explorer.exe", out sc);
                sb.AppendLine("(info) explorer.exe est tenu par : " + (win.Count == 0 ? "personne" : string.Join(", ", win.Select(x => x.Name))));
            }
            catch (Exception ex) { ko++; sb.AppendLine("EXCEPTION " + ex); }
            finally
            {
                try { Directory.Delete(root, true); } catch (Exception ex) { sb.AppendLine("(nettoyage : " + ex.Message + ")"); }
            }
            sb.AppendLine("Durée : " + (int)(DateTime.Now - t0).TotalMilliseconds + " ms");
            File.WriteAllText(outFile, ok + " OK, " + ko + " échec(s)\r\n\r\n" + sb, new UTF8Encoding(false));
        }

        static void WriteWav(string path, double seconds)
        {
            int rate = 44100, n = (int)(rate * seconds);
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n * 2);
                for (int i = 0; i < n; i++) w.Write((short)(Math.Sin(2 * Math.PI * 440 * i / rate) * 8000));
            }
        }
    }
}
