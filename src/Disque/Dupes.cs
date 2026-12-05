using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace MyDashboard.DisqueApp
{
    public class DupeFile
    {
        public string Path;
        public DateTime Modified;
        public bool Keep;          // proposé comme l'exemplaire à garder
    }

    public class DupeGroup
    {
        public long Size;
        public List<DupeFile> Files = new List<DupeFile>();
        public long Wasted { get { return Size * (Files.Count - 1); } }
    }

    public class DupeProgress
    {
        public string Stage = "";
        public long Files, Candidates, BytesDone, BytesTotal;
    }

    /// <summary>Trouve les fichiers identiques (même taille, puis même début/fin, puis même contenu complet).
    /// Ne touche à rien : la suppression se fait ailleurs, par la Corbeille.</summary>
    public static class Dupes
    {
        /// <summary>Dossiers jamais parcourus : système, programmes, jeux, projets (des copies y sont normales et nécessaires).</summary>
        static readonly HashSet<string> SkipNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Windows", "Program Files", "Program Files (x86)", "ProgramData", "$Recycle.Bin", "System Volume Information", "Recovery",
            "$WinREAgent", "WindowsApps", "AppData", "steamapps", "SteamLibrary", "Epic Games", "GOG Galaxy", "Riot Games", "XboxGames",
            "node_modules", ".git", ".svn", ".vs", "__pycache__", "venv", ".venv", "OneDriveTemp",
        };

        public static bool Skipped(string dirName) { return SkipNames.Contains(dirName); }

        public static List<DupeGroup> Find(IEnumerable<string> roots, long minSize, Func<bool> cancelled, Action<DupeProgress> progress)
        {
            var pr = new DupeProgress { Stage = "Inventaire des fichiers" };
            var bySize = new Dictionary<long, List<FileInfo>>();
            var seenDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var tick = DateTime.UtcNow;
            Action report = () => { if ((DateTime.UtcNow - tick).TotalMilliseconds > 150) { tick = DateTime.UtcNow; progress(pr); } };

            // 1. inventaire (dossiers en double dans la liste et liens de dossiers ignorés)
            foreach (var root in roots.Where(Directory.Exists).Select(r => System.IO.Path.GetFullPath(r).TrimEnd('\\') + "\\").Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var stack = new Stack<DirectoryInfo>();
                stack.Push(new DirectoryInfo(root));
                while (stack.Count > 0)
                {
                    if (cancelled()) throw new OperationCanceledException();
                    var d = stack.Pop();
                    if (!seenDirs.Add(d.FullName.TrimEnd('\\'))) continue;
                    FileSystemInfo[] items;
                    try { items = d.GetFileSystemInfos(); } catch { continue; }
                    foreach (var it in items)
                    {
                        var a = it.Attributes;
                        if ((a & FileAttributes.ReparsePoint) != 0) continue;
                        if ((a & FileAttributes.Directory) != 0)
                        {
                            if ((a & FileAttributes.System) != 0 && (a & FileAttributes.Hidden) != 0) continue;
                            if (!Skipped(it.Name)) stack.Push((DirectoryInfo)it);
                            continue;
                        }
                        if ((a & (FileAttributes.System | FileAttributes.Offline)) != 0) continue;
                        if ((a & (FileAttributes)0x400000) != 0 || (a & (FileAttributes)0x40000) != 0) continue;   // fichiers OneDrive « à la demande » : pas sur le disque
                        var f = (FileInfo)it;
                        long len;
                        try { len = f.Length; } catch { continue; }
                        if (len < Math.Max(1, minSize)) continue;
                        List<FileInfo> l;
                        if (!bySize.TryGetValue(len, out l)) bySize[len] = l = new List<FileInfo>();
                        l.Add(f);
                        pr.Files++;
                    }
                    report();
                }
            }

            // 2. début + fin (rapide) parmi les fichiers de même taille
            var sameSize = bySize.Where(kv => kv.Value.Count > 1).ToList();
            pr.Candidates = sameSize.Sum(kv => kv.Value.Count);
            pr.Stage = "Comparaison rapide";
            pr.BytesTotal = sameSize.Sum(kv => kv.Value.Count * Math.Min(kv.Key, 2 * Chunk));
            pr.BytesDone = 0;
            var candidates = new List<KeyValuePair<long, List<FileInfo>>>();
            foreach (var kv in sameSize)
            {
                var byHead = new Dictionary<string, List<FileInfo>>();
                var ids = new HashSet<string>();
                foreach (var f in kv.Value)
                {
                    if (cancelled()) throw new OperationCanceledException();
                    string id, h;
                    try { h = HeadTail(f.FullName, kv.Key, out id); } catch { continue; }
                    pr.BytesDone += Math.Min(kv.Key, 2 * Chunk);
                    report();
                    if (id != null && !ids.Add(id)) continue;     // lien physique vers le même fichier : rien à libérer
                    List<FileInfo> l;
                    if (!byHead.TryGetValue(h, out l)) byHead[h] = l = new List<FileInfo>();
                    l.Add(f);
                }
                foreach (var l in byHead.Values) if (l.Count > 1) candidates.Add(new KeyValuePair<long, List<FileInfo>>(kv.Key, l));
            }

            // 3. contenu complet
            pr.Stage = "Vérification du contenu";
            pr.BytesDone = 0;
            pr.BytesTotal = candidates.Sum(kv => kv.Key > 2 * Chunk ? kv.Key * kv.Value.Count : 0);
            var groups = new List<DupeGroup>();
            foreach (var kv in candidates)
            {
                if (kv.Key <= 2 * Chunk) { groups.Add(Make(kv.Key, kv.Value)); continue; }   // déjà lu en entier
                var byFull = new Dictionary<string, List<FileInfo>>();
                foreach (var f in kv.Value)
                {
                    if (cancelled()) throw new OperationCanceledException();
                    string h;
                    long baseDone = pr.BytesDone;
                    try { h = FullHash(f.FullName, n => { pr.BytesDone = baseDone + n; report(); }, cancelled); }
                    catch (OperationCanceledException) { throw; }
                    catch { pr.BytesDone = baseDone + kv.Key; continue; }
                    pr.BytesDone = baseDone + kv.Key;
                    List<FileInfo> l;
                    if (!byFull.TryGetValue(h, out l)) byFull[h] = l = new List<FileInfo>();
                    l.Add(f);
                }
                foreach (var l in byFull.Values) if (l.Count > 1) groups.Add(Make(kv.Key, l));
            }
            pr.Stage = "Terminé";
            progress(pr);
            return groups.OrderByDescending(g => g.Wasted).ToList();
        }

        const int Chunk = 64 * 1024;

        static DupeGroup Make(long size, List<FileInfo> files)
        {
            var g = new DupeGroup { Size = size };
            foreach (var f in files) g.Files.Add(new DupeFile { Path = f.FullName, Modified = SafeTime(f) });
            ChooseKeeper(g);
            return g;
        }

        static DateTime SafeTime(FileInfo f) { try { return f.LastWriteTime; } catch { return DateTime.MaxValue; } }

        /// <summary>L'exemplaire à garder : hors Téléchargements et dossiers temporaires, sans « copie » / « (1) » dans le nom, le plus ancien, au chemin le plus court.</summary>
        public static void ChooseKeeper(DupeGroup g)
        {
            var best = g.Files.OrderBy(Penalty).ThenBy(f => f.Modified).ThenBy(f => f.Path.Length).ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase).First();
            foreach (var f in g.Files) f.Keep = f == best;
        }

        static readonly string Downloads = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

        static int Penalty(DupeFile f)
        {
            int p = 0;
            var path = f.Path;
            if (path.StartsWith(Downloads + "\\", StringComparison.OrdinalIgnoreCase) || path.IndexOf("\\Downloads\\", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("\\Téléchargements\\", StringComparison.OrdinalIgnoreCase) >= 0) p += 4;
            if (path.IndexOf("\\Temp\\", StringComparison.OrdinalIgnoreCase) >= 0 || path.IndexOf("\\Corbeille", StringComparison.OrdinalIgnoreCase) >= 0) p += 4;
            var name = System.IO.Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            if (name.Contains("copie") || name.Contains("copy") || name.Contains("- copie")) p += 2;
            if (System.Text.RegularExpressions.Regex.IsMatch(name, @"\(\d+\)$")) p += 2;
            return p;
        }

        // ---------- lecture ----------

        [StructLayout(LayoutKind.Sequential)]
        struct BY_HANDLE_FILE_INFORMATION
        {
            public uint Attr; public long Created, Accessed, Written; public uint VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandle(SafeFileHandle h, out BY_HANDLE_FILE_INFORMATION info);

        static string HeadTail(string path, long size, out string fileId)
        {
            fileId = null;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan))
            {
                BY_HANDLE_FILE_INFORMATION bi;
                if (GetFileInformationByHandle(fs.SafeFileHandle, out bi) && bi.Links > 1) fileId = bi.VolumeSerial + ":" + bi.IndexHigh + ":" + bi.IndexLow;
                using (var md5 = MD5.Create())
                {
                    var buf = new byte[Chunk];
                    int n = ReadFull(fs, buf, (int)Math.Min(Chunk, size));
                    md5.TransformBlock(buf, 0, n, null, 0);
                    if (size > Chunk)
                    {
                        long tailStart = Math.Max(Chunk, size - Chunk);
                        fs.Seek(tailStart, SeekOrigin.Begin);
                        n = ReadFull(fs, buf, (int)(size - tailStart));
                        md5.TransformBlock(buf, 0, n, null, 0);
                    }
                    md5.TransformFinalBlock(new byte[0], 0, 0);
                    return Convert.ToBase64String(md5.Hash);
                }
            }
        }

        static int ReadFull(Stream s, byte[] buf, int count)
        {
            int done = 0;
            while (done < count) { int r = s.Read(buf, done, count - done); if (r <= 0) break; done += r; }
            return done;
        }

        static string FullHash(string path, Action<long> progress, Func<bool> cancelled)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20, FileOptions.SequentialScan))
            using (var md5 = MD5.Create())
            {
                var buf = new byte[1 << 20];
                long total = 0; int n;
                while ((n = fs.Read(buf, 0, buf.Length)) > 0)
                {
                    if (cancelled()) throw new OperationCanceledException();
                    md5.TransformBlock(buf, 0, n, null, 0);
                    total += n;
                    progress(total);
                }
                md5.TransformFinalBlock(new byte[0], 0, 0);
                return Convert.ToBase64String(md5.Hash);
            }
        }

        // ---------- suppression ----------

        /// <summary>Met les fichiers à la Corbeille. Refuse de toucher au dernier exemplaire d'un groupe.</summary>
        public static int Trash(IList<DupeGroup> groups, Func<DupeFile, bool> chosen, Action<int, string> progress, out long freed, out List<string> failed)
        {
            freed = 0; failed = new List<string>();
            int done = 0;
            foreach (var g in groups)
            {
                var pick = g.Files.Where(chosen).ToList();
                if (pick.Count >= g.Files.Count) pick.RemoveAt(0);     // garde-fou : au moins un exemplaire reste
                foreach (var f in pick)
                {
                    progress(done, f.Path);
                    try
                    {
                        if (!File.Exists(f.Path)) { done++; continue; }
                        if (new FileInfo(f.Path).Length != g.Size) { failed.Add(System.IO.Path.GetFileName(f.Path) + " : modifié depuis la recherche, laissé en place"); continue; }
                        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f.Path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                        freed += g.Size; done++;
                    }
                    catch (Exception ex) { failed.Add(System.IO.Path.GetFileName(f.Path) + " : " + ex.Message); }
                }
            }
            return done;
        }

        // ---------- test sans fenêtre ----------

        /// <summary>--doublons-test &lt;dossier contenant « test »&gt; rapport.txt : crée des fichiers d'essai, cherche, vérifie, efface le dossier d'essai.</summary>
        public static void SelfTest(string dir, string report)
        {
            var sb = new StringBuilder();
            int fails = 0;
            Action<bool, string> check = (ok, what) => { sb.AppendLine((ok ? "OK    " : "ÉCHEC ") + what); if (!ok) fails++; };
            try
            {
                if (dir.IndexOf("test", StringComparison.OrdinalIgnoreCase) < 0) throw new Exception("le dossier doit contenir « test »");
                if (Directory.Exists(dir)) throw new Exception("le dossier existe déjà : choisis un nom neuf");
                var rnd = new Random(7);
                Func<int, byte[]> data = n => { var b = new byte[n]; rnd.NextBytes(b); return b; };
                Directory.CreateDirectory(System.IO.Path.Combine(dir, "Photos", "Vacances"));
                Directory.CreateDirectory(System.IO.Path.Combine(dir, "Downloads"));
                Directory.CreateDirectory(System.IO.Path.Combine(dir, "Jeu", "steamapps"));
                Directory.CreateDirectory(System.IO.Path.Combine(dir, "Projet", "node_modules"));
                var big = data(3 * 1024 * 1024);
                File.WriteAllBytes(System.IO.Path.Combine(dir, "Photos", "Vacances", "plage.jpg"), big);
                File.WriteAllBytes(System.IO.Path.Combine(dir, "Downloads", "plage (1).jpg"), big);
                File.WriteAllBytes(System.IO.Path.Combine(dir, "Photos", "plage - Copie.jpg"), big);
                // même taille, même début et même fin, mais un octet différent au milieu
                var near = (byte[])big.Clone(); near[big.Length / 2] ^= 0xFF;
                File.WriteAllBytes(System.IO.Path.Combine(dir, "Photos", "presque.jpg"), near);
                // petits fichiers identiques (sous le seuil de 1 Ko pour le 2e passage)
                var small = data(500);
                File.WriteAllBytes(System.IO.Path.Combine(dir, "a.txt"), small);
                File.WriteAllBytes(System.IO.Path.Combine(dir, "Downloads", "a.txt"), small);
                // copies dans des dossiers protégés : ignorées
                File.WriteAllBytes(System.IO.Path.Combine(dir, "Jeu", "steamapps", "plage.jpg"), big);
                File.WriteAllBytes(System.IO.Path.Combine(dir, "Projet", "node_modules", "plage.jpg"), big);
                // vides : ignorés
                File.WriteAllBytes(System.IO.Path.Combine(dir, "vide1.txt"), new byte[0]);
                File.WriteAllBytes(System.IO.Path.Combine(dir, "vide2.txt"), new byte[0]);
                // fichier moyen (< 128 Ko : comparé en entier dès la passe rapide)
                var mid = data(100 * 1024);
                File.WriteAllBytes(System.IO.Path.Combine(dir, "doc.pdf"), mid);
                File.WriteAllBytes(System.IO.Path.Combine(dir, "Downloads", "doc.pdf"), mid);
                // lien physique : même fichier, rien à libérer
                CreateHardLink(System.IO.Path.Combine(dir, "lien-physique.pdf"), System.IO.Path.Combine(dir, "doc.pdf"), IntPtr.Zero);

                var g = Find(new[] { dir, dir }, 1, () => false, p => { });
                foreach (var x in g) sb.AppendLine("  groupe " + x.Size + " o : " + string.Join(" | ", x.Files.Select(f => (f.Keep ? "[garder] " : "") + f.Path.Substring(dir.Length + 1))));
                var photo = g.FirstOrDefault(x => x.Size == big.Length);
                check(photo != null && photo.Files.Count == 3, "les 3 copies de la photo sont trouvées, pas les copies dans steamapps / node_modules");
                check(photo != null && photo.Files.All(f => !f.Path.EndsWith("presque.jpg")), "le fichier presque identique (1 octet de différence au milieu) n'est pas pris");
                check(photo != null && photo.Files.Single(f => f.Keep).Path.EndsWith("Vacances\\plage.jpg"), "on propose de garder l'original (pas « (1) », pas « Copie », pas Téléchargements)");
                var pdf = g.FirstOrDefault(x => x.Size == mid.Length);
                check(pdf != null && pdf.Files.Count == 2, "le lien physique n'est pas compté comme un doublon de plus (" + (pdf == null ? 0 : pdf.Files.Count) + ")");
                check(pdf != null && !pdf.Files.Single(f => f.Keep).Path.Contains("Downloads"), "pour le PDF, on garde celui hors Téléchargements");
                check(g.Any(x => x.Size == 500), "les petits fichiers identiques sont trouvés sans seuil");
                check(!g.Any(x => x.Size == 0), "les fichiers vides sont ignorés");
                var g2 = Find(new[] { dir }, 1024, () => false, p => { });
                check(!g2.Any(x => x.Size == 500), "le seuil de taille écarte les petits fichiers");
                check(g.Sum(x => x.Wasted) == 2L * big.Length + mid.Length + 500, "place récupérable correcte : " + g.Sum(x => x.Wasted) + " o");
                bool threw = false;
                try { Find(new[] { dir }, 1, () => true, p => { }); } catch (OperationCanceledException) { threw = true; }
                check(threw, "l'arrêt en cours de route fonctionne");
            }
            catch (Exception ex) { sb.AppendLine("ERREUR : " + ex.Message); fails++; }
            finally
            {
                try { if (dir.IndexOf("test", StringComparison.OrdinalIgnoreCase) >= 0 && Directory.Exists(dir)) Directory.Delete(dir, true); sb.AppendLine("dossier d'essai effacé"); } catch (Exception ex) { sb.AppendLine("nettoyage : " + ex.Message); }
            }
            sb.Insert(0, (fails == 0 ? "TOUT BON" : fails + " échec(s)") + "\r\n");
            File.WriteAllText(report, sb.ToString(), new UTF8Encoding(true));
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool CreateHardLink(string link, string existing, IntPtr sec);

        /// <summary>--doublons-mesure rapport.txt dossier… : cherche pour de vrai (lecture seule) et résume, sans lister les noms.</summary>
        public static void Measure(string report, IEnumerable<string> dirs, long minSize)
        {
            var sb = new StringBuilder();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            DupeProgress last = null;
            try
            {
                var g = Find(dirs, minSize, () => false, p => last = p);
                sb.AppendLine("dossiers : " + string.Join(" ; ", dirs));
                sb.AppendLine("fichiers vus : " + (last != null ? last.Files : 0) + ", candidats même taille : " + (last != null ? last.Candidates : 0));
                sb.AppendLine("groupes de doublons : " + g.Count + ", fichiers en trop : " + g.Sum(x => x.Files.Count - 1) + ", place récupérable : " + Fmt.Size(g.Sum(x => x.Wasted)));
                sb.AppendLine("durée : " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s");
                foreach (var x in g.Take(5)) sb.AppendLine("  " + Fmt.Size(x.Size) + " × " + x.Files.Count + "  (" + System.IO.Path.GetExtension(x.Files[0].Path) + ")");
            }
            catch (Exception ex) { sb.AppendLine("ERREUR : " + ex); }
            File.WriteAllText(report, sb.ToString(), new UTF8Encoding(true));
        }
    }
}
