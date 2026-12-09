using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace MyDashboard.DisqueApp
{
    /// <summary>Un dossier à vider : son contenu (fichiers correspondant au filtre) est supprimé, le dossier lui-même reste.</summary>
    public class CleanTarget
    {
        public string Dir;
        public string Pattern = "*";
        public bool Recurse = true;
        public CleanTarget(string dir) { Dir = dir; }
    }

    /// <summary>Une catégorie du Nettoyeur (temporaires, caches…), avec ce que la mesure a trouvé.</summary>
    public class CleanCat
    {
        public string Id, Title, Desc, Glyph;
        public bool DefaultOn;
        public bool Careful;          // utile à savoir avant (corbeille, shaders…) : décochée par défaut
        public TimeSpan MinAge;       // fichiers plus récents laissés (installations ou travaux en cours)
        public bool RecycleBin;       // cas spécial : la Corbeille passe par l'API de Windows
        public Func<List<CleanTarget>> Targets;

        // résultat de la mesure
        public long Size;
        public int Files;
        public int Denied;            // dossiers illisibles (droits administrateur)
        public bool Measured;
    }

    public class CleanResult
    {
        public long Freed;
        public int Deleted, Locked;
    }

    /// <summary>
    /// Le Nettoyeur : ne touche qu'à des dossiers de caches et de temporaires connus, jamais à des fichiers personnels.
    /// Ne suit jamais un lien de dossier (jonction, lien symbolique) et laisse en place ce qui est en cours d'utilisation.
    /// </summary>
    public static class Cleaner
    {
        static string L { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }
        static string R { get { return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData); } }
        static string PD { get { return Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData); } }
        static string W { get { return Environment.GetFolderPath(Environment.SpecialFolder.Windows); } }
        static string LocalLow { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow"); } }
        static string SysRoot { get { return Path.GetPathRoot(W); } }

        static List<CleanTarget> T(params string[] dirs) { return dirs.Where(d => !string.IsNullOrEmpty(d)).Select(d => new CleanTarget(d)).ToList(); }

        /// <summary>Le dossier temporaire de l'utilisateur, seulement s'il s'appelle bien « Temp » (sinon rien).</summary>
        static string UserTemp()
        {
            try
            {
                var t = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
                return string.Equals(Path.GetFileName(t), "Temp", StringComparison.OrdinalIgnoreCase) ? t : null;
            }
            catch { return null; }
        }

        /// <summary>Dossiers de cache de chaque profil d'un navigateur basé sur Chromium (Chrome, Edge, Brave…).</summary>
        static IEnumerable<CleanTarget> Chromium(string userData)
        {
            if (!Directory.Exists(userData)) yield break;
            foreach (var shared in new[] { "ShaderCache", "GrShaderCache" })
                yield return new CleanTarget(Path.Combine(userData, shared));
            string[] profiles;
            try { profiles = Directory.GetDirectories(userData); } catch { yield break; }
            foreach (var p in profiles)
            {
                var n = Path.GetFileName(p);
                if (n != "Default" && !n.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var c in new[] { "Cache", "Code Cache", "GPUCache" })
                    yield return new CleanTarget(Path.Combine(p, c));
            }
        }

        static IEnumerable<CleanTarget> Firefox()
        {
            var root = Path.Combine(L, "Mozilla", "Firefox", "Profiles");
            string[] profiles;
            try { profiles = Directory.Exists(root) ? Directory.GetDirectories(root) : new string[0]; } catch { yield break; }
            foreach (var p in profiles)
            {
                yield return new CleanTarget(Path.Combine(p, "cache2"));
                yield return new CleanTarget(Path.Combine(p, "startupCache"));
            }
        }

        public static List<CleanCat> Categories()
        {
            return new List<CleanCat>
            {
                new CleanCat { Id = "temp", Glyph = "\uE81C", Title = "Fichiers temporaires", DefaultOn = true, MinAge = TimeSpan.FromDays(1),
                    Desc = "Fichiers de travail laissés par les programmes. Ceux de moins d'un jour sont gardés (installation en cours…).",
                    Targets = () => T(UserTemp(), Path.Combine(W, "Temp")) },
                new CleanCat { Id = "browsers", Glyph = "\uE774", Title = "Caches des navigateurs", DefaultOn = true,
                    Desc = "Pages et images gardées par Chrome, Edge, Brave, Opera et Firefox. Mots de passe, historique et connexions ne sont pas touchés.",
                    Targets = () => Chromium(Path.Combine(L, "Google", "Chrome", "User Data"))
                        .Concat(Chromium(Path.Combine(L, "Microsoft", "Edge", "User Data")))
                        .Concat(Chromium(Path.Combine(L, "BraveSoftware", "Brave-Browser", "User Data")))
                        .Concat(Chromium(Path.Combine(L, "Vivaldi", "User Data")))
                        .Concat(T(Path.Combine(L, "Opera Software", "Opera Stable", "Cache"), Path.Combine(L, "Opera Software", "Opera GX Stable", "Cache")))
                        .Concat(Firefox()).ToList() },
                new CleanCat { Id = "apps", Glyph = "\uE8F2", Title = "Caches de Discord, Steam, Spotify…", DefaultOn = true,
                    Desc = "Images, vidéos et pages déjà vues dans ces applis. Elles les retéléchargent au besoin.",
                    Targets = () => T(Path.Combine(R, "discord", "Cache"), Path.Combine(R, "discord", "Code Cache"), Path.Combine(R, "discord", "GPUCache"),
                        Path.Combine(L, "Steam", "htmlcache"), Path.Combine(L, "Spotify", "Data"),
                        Path.Combine(L, "EpicGamesLauncher", "Saved", "webcache"), Path.Combine(L, "EpicGamesLauncher", "Saved", "webcache_4147"),
                        Path.Combine(L, "EpicGamesLauncher", "Saved", "webcache_4430")) },
                new CleanCat { Id = "thumbs", Glyph = "\uE91B", Title = "Miniatures de l'Explorateur", DefaultOn = true,
                    Desc = "Aperçus des photos et vidéos dans les dossiers. Windows les recrée en les affichant.",
                    Targets = () => new List<CleanTarget> {
                        new CleanTarget(Path.Combine(L, "Microsoft", "Windows", "Explorer")) { Pattern = "thumbcache_*.db", Recurse = false },
                        new CleanTarget(Path.Combine(L, "Microsoft", "Windows", "Explorer")) { Pattern = "iconcache_*.db", Recurse = false } } },
                new CleanCat { Id = "crash", Glyph = "\uE7BA", Title = "Rapports de plantage", DefaultOn = true,
                    Desc = "Copies mémoire et rapports créés quand un programme, le pilote graphique ou Windows plante.",
                    Targets = () => T(Path.Combine(L, "CrashDumps"), Path.Combine(L, "Microsoft", "Windows", "WER"),
                        Path.Combine(PD, "Microsoft", "Windows", "WER"), Path.Combine(W, "Minidump"), Path.Combine(W, "LiveKernelReports")) },
                new CleanCat { Id = "wu", Glyph = "\uE895", Title = "Mises à jour Windows déjà installées", DefaultOn = true,
                    Desc = "Téléchargements de Windows Update et de l'optimisation de la distribution, gardés après installation.",
                    Targets = () => T(Path.Combine(W, "SoftwareDistribution", "Download"),
                        Path.Combine(W, "ServiceProfiles", "NetworkService", "AppData", "Local", "Microsoft", "Windows", "DeliveryOptimization", "Cache")) },
                new CleanCat { Id = "drivers", Glyph = "\uE964", Title = "Restes d'installation de pilotes", DefaultOn = true,
                    Desc = "Pilotes NVIDIA et AMD décompressés pour l'installation (C:\\NVIDIA, C:\\AMD) et anciens téléchargements de pilotes.",
                    Targets = () => T(Path.Combine(SysRoot, "NVIDIA"), Path.Combine(SysRoot, "AMD"), Path.Combine(PD, "NVIDIA Corporation", "Downloader")) },
                new CleanCat { Id = "shaders", Glyph = "\uE7FC", Title = "Caches de shaders des jeux", Careful = true,
                    Desc = "Se recrée tout seul, mais les premières parties après le nettoyage peuvent saccader. Utile surtout après une mise à jour du pilote graphique. S'il dépasse 10 Go : Panneau de configuration NVIDIA → « Taille du cache du shader » → 10 Go.",
                    Targets = () => T(Path.Combine(L, "D3DSCache"), Path.Combine(L, "NVIDIA", "DXCache"), Path.Combine(L, "NVIDIA", "GLCache"),
                        Path.Combine(LocalLow, "NVIDIA", "PerDriverVersion", "DXCache"), Path.Combine(L, "AMD", "DxCache"), Path.Combine(L, "AMD", "DxcCache"),
                        Path.Combine(L, "AMD", "VkCache"), Path.Combine(L, "AMD", "GLCache")) },
                new CleanCat { Id = "recycle", Glyph = "\uE74D", Title = "Corbeille", Careful = true, RecycleBin = true,
                    Desc = "Ce que tu as supprimé et pas encore effacé. Une fois vidée, plus moyen de le récupérer." },
            };
        }

        // =============================================================== mesure

        public static void Measure(CleanCat c, Func<bool> cancelled)
        {
            c.Size = 0; c.Files = 0; c.Denied = 0;
            if (c.RecycleBin)
            {
                long size, count;
                if (QueryRecycleBin(out size, out count)) { c.Size = size; c.Files = (int)Math.Min(count, int.MaxValue); }
                c.Measured = true;
                return;
            }
            var cutoff = DateTime.Now - c.MinAge;
            foreach (var t in Distinct(c.Targets()))
            {
                if (cancelled()) return;
                Walk(t.Dir, t, cutoff, cancelled, (path, len) => { c.Size += len; c.Files++; }, () => c.Denied++, true);
            }
            c.Measured = true;
        }

        // =============================================================== nettoyage

        public static CleanResult Clean(CleanCat c, Func<bool> cancelled, Action<long> progress)
        {
            var res = new CleanResult();
            if (c.RecycleBin)
            {
                long size, count;
                QueryRecycleBin(out size, out count);
                // SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND
                if (count > 0 && SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4) == 0) { res.Freed = size; res.Deleted = (int)Math.Min(count, int.MaxValue); }
                progress(res.Freed);
                return res;
            }
            var cutoff = DateTime.Now - c.MinAge;
            foreach (var t in Distinct(c.Targets()))
            {
                if (cancelled()) break;
                Walk(t.Dir, t, cutoff, cancelled, (path, len) =>
                {
                    try
                    {
                        var a = File.GetAttributes(path);
                        if ((a & FileAttributes.ReadOnly) != 0) File.SetAttributes(path, a & ~FileAttributes.ReadOnly);
                        File.Delete(path);
                        res.Freed += len; res.Deleted++;
                        progress(res.Freed);
                    }
                    catch { res.Locked++; }   // en cours d'utilisation, ou protégé : on le laisse
                }, null, true);
                if (t.Recurse) PruneEmpty(t.Dir, true);
            }
            return res;
        }

        static IEnumerable<CleanTarget> Distinct(IEnumerable<CleanTarget> targets)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // garde-fou : jamais une racine de disque ni un grand dossier (variable TEMP mal réglée, chemin vide…)
            var forbidden = new HashSet<string>(new[] { W, L, R, PD, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Environment.GetFolderPath(Environment.SpecialFolder.Desktop) }
                .Where(x => !string.IsNullOrEmpty(x)).Select(x => x.TrimEnd('\\')), StringComparer.OrdinalIgnoreCase);
            foreach (var t in targets)
            {
                string full;
                try { full = Path.GetFullPath(t.Dir).TrimEnd('\\'); } catch { continue; }
                if (full.Length <= 3 || forbidden.Contains(full)) continue;
                if (seen.Add(full + "|" + t.Pattern)) { t.Dir = full; yield return t; }
            }
        }

        /// <summary>Parcourt les fichiers d'un dossier (sans jamais traverser un lien de dossier).</summary>
        static void Walk(string dir, CleanTarget t, DateTime cutoff, Func<bool> cancelled, Action<string, long> onFile, Action onDenied, bool top)
        {
            if (cancelled()) return;
            try
            {
                if (!Directory.Exists(dir)) return;
                var info = new DirectoryInfo(dir);
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0) return;
                foreach (var f in info.EnumerateFiles(top ? t.Pattern : "*"))
                {
                    if ((f.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    // récent par l'une ou l'autre date : on garde (un journal ancien encore écrit aujourd'hui, un fichier tout juste extrait d'une archive)
                    if (f.LastWriteTime > cutoff || f.CreationTime > cutoff) continue;
                    onFile(f.FullName, f.Length);
                }
                if (!t.Recurse) return;
                foreach (var d in info.EnumerateDirectories())
                {
                    if ((d.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    Walk(d.FullName, t, cutoff, cancelled, onFile, onDenied, false);
                }
            }
            catch (UnauthorizedAccessException) { if (onDenied != null) onDenied(); }
            catch (IOException) { }
            catch (System.Security.SecurityException) { if (onDenied != null) onDenied(); }
        }

        /// <summary>Retire les sous-dossiers devenus vides (jamais le dossier visé lui-même, jamais à travers un lien).</summary>
        static void PruneEmpty(string dir, bool top)
        {
            try
            {
                var info = new DirectoryInfo(dir);
                if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0) return;
                foreach (var d in info.EnumerateDirectories().ToList())
                {
                    if ((d.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    PruneEmpty(d.FullName, false);
                }
                if (!top && !info.EnumerateFileSystemInfos().Any()) info.Delete();
            }
            catch { }
        }

        // =============================================================== Corbeille

        [StructLayout(LayoutKind.Sequential, Pack = 8)]
        struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHQueryRecycleBin(string pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, uint dwFlags);

        static bool QueryRecycleBin(out long size, out long count)
        {
            size = 0; count = 0;
            try
            {
                var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO)) };
                if (SHQueryRecycleBin(null, ref info) != 0) return false;
                size = info.i64Size; count = info.i64NumItems;
                return true;
            }
            catch { return false; }
        }

        // =============================================================== test sans fenêtre

        /// <summary>--nettoyeur-bac dossier f.txt : vide un dossier de test comme une vraie catégorie (vérifier liens, âge, fichiers verrouillés).</summary>
        public static void SandboxTest(string dir, string outFile)
        {
            if (dir.IndexOf("bac", StringComparison.OrdinalIgnoreCase) < 0) { File.WriteAllText(outFile, "refusé : le dossier de test doit contenir « bac »"); return; }
            var c = new CleanCat { Id = "bac", Title = "bac", MinAge = TimeSpan.FromDays(1), Targets = () => T(dir) };
            Measure(c, () => false);
            var sb = new StringBuilder();
            sb.AppendLine("mesure : " + c.Size + " o, " + c.Files + " fichiers");
            var r = Clean(c, () => false, f => { });
            sb.AppendLine("nettoyage : " + r.Freed + " o libérés, " + r.Deleted + " supprimés, " + r.Locked + " laissés");
            File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(true));
        }

        /// <summary>--nettoyeur-test f.txt : mesure tout (lecture seule, rien n'est supprimé) et écrit le résultat.</summary>
        public static void SelfTest(string outFile)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Nettoyeur : mesure seule, aucun fichier supprimé");
            long total = 0;
            foreach (var c in Categories())
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                Measure(c, () => false);
                total += c.Size;
                sb.AppendLine(string.Format("{0,-10} {1,12} {2,8} fichiers {3,4} refusés  {4,6} ms  {5}", c.Id, Fmt.Size(c.Size), c.Files, c.Denied, sw.ElapsedMilliseconds,
                    c.RecycleBin ? "(Corbeille)" : string.Join(" ; ", Distinct(c.Targets()).Where(t => Directory.Exists(t.Dir)).Select(t => t.Dir + (t.Pattern != "*" ? "\\" + t.Pattern : "")))));
            }
            sb.AppendLine("TOTAL " + Fmt.Size(total));
            File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(true));
        }
    }
}
