using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace MyDashboard.FichiersApp
{
    /// <summary>Un résultat de recherche.</summary>
    public class FoundItem
    {
        public string Path { get; set; }
        public string Name { get; set; }
        public bool IsDir { get; set; }
        public long Size { get; set; }
        public DateTime Modified { get; set; }
        public string Folder { get { var d = System.IO.Path.GetDirectoryName(Path); return d ?? Path; } }
        public string Glyph { get { return IsDir ? "" : ""; } }
        public string SizeText { get { return IsDir ? "dossier" : Size < 1024 ? Size + " o" : Size < 1048576 ? (Size / 1024) + " Ko" : Size < 1073741824 ? (Size / 1048576.0).ToString("0.0", CultureInfo.GetCultureInfo("fr-FR")) + " Mo" : (Size / 1073741824.0).ToString("0.0", CultureInfo.GetCultureInfo("fr-FR")) + " Go"; } }
        public string DateText { get { return Modified.Year < 2001 ? "" : Modified.ToString("dd/MM/yyyy HH:mm"); } }
    }

    /// <summary>
    /// Index des noms de fichiers de disques entiers, pour une recherche instantanée (façon Everything).
    /// Construit en lisant les dossiers (pas besoin des droits administrateur), gardé en mémoire de façon compacte
    /// (tous les noms dans un seul tableau de caractères), enregistré sur le disque, et tenu à jour pendant que MyDashboard tourne.
    /// </summary>
    public class FileIndex
    {
        // ------------------------------------------------------------------ stockage compact
        char[] pool = new char[1 << 20];
        int poolLen;
        int[] start = new int[1 << 16], parent = new int[1 << 16], mtime = new int[1 << 16];
        ushort[] len = new ushort[1 << 16];
        long[] size = new long[1 << 16];
        byte[] flags = new byte[1 << 16];   // 1 = dossier
        int count;
        public int Count { get { return count; } }
        public List<string> Roots = new List<string>();   // « C: », « E: »
        public DateTime Built;
        public long Bytes { get { return (long)pool.Length * 2 + (long)start.Length * (4 + 4 + 4 + 2 + 8 + 1); } }

        static readonly DateTime Epoch = new DateTime(2000, 1, 1);
        static int Minutes(DateTime d) { var m = (d - Epoch).TotalMinutes; return m < 0 ? 0 : m > int.MaxValue ? int.MaxValue : (int)m; }

        int Add(string name, int par, bool dir, long sz, DateTime when)
        {
            if (count == start.Length)
            {
                int n = start.Length * 2;
                Array.Resize(ref start, n); Array.Resize(ref parent, n); Array.Resize(ref mtime, n); Array.Resize(ref len, n); Array.Resize(ref size, n); Array.Resize(ref flags, n);
            }
            if (name.Length > ushort.MaxValue) name = name.Substring(0, ushort.MaxValue);
            if (poolLen + name.Length > pool.Length) Array.Resize(ref pool, Math.Max(pool.Length * 2, poolLen + name.Length));
            name.CopyTo(0, pool, poolLen, name.Length);
            start[count] = poolLen; len[count] = (ushort)name.Length; poolLen += name.Length;
            parent[count] = par; flags[count] = (byte)(dir ? 1 : 0); size[count] = sz; mtime[count] = Minutes(when);
            return count++;
        }

        void Trim()
        {
            Array.Resize(ref pool, poolLen);
            Array.Resize(ref start, count); Array.Resize(ref parent, count); Array.Resize(ref mtime, count); Array.Resize(ref len, count); Array.Resize(ref size, count); Array.Resize(ref flags, count);
        }

        public string Name(int i) { return new string(pool, start[i], len[i]); }
        public bool IsDir(int i) { return flags[i] == 1; }

        public string FullPath(int i)
        {
            var parts = new List<int>();
            for (int k = i; k >= 0; k = parent[k]) parts.Add(k);
            var b = new StringBuilder();
            for (int j = parts.Count - 1; j >= 0; j--)
            {
                b.Append(pool, start[parts[j]], len[parts[j]]);
                if (j > 0 || parts.Count == 1) b.Append('\\');
            }
            return b.ToString();
        }

        public FoundItem Item(int i)
        {
            return new FoundItem { Path = FullPath(i), Name = Name(i), IsDir = IsDir(i), Size = size[i], Modified = Epoch.AddMinutes(mtime[i]) };
        }

        // ------------------------------------------------------------------ construction (lecture des dossiers)

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FindData
        {
            public uint Attributes;
            public uint CreationLow, CreationHigh, AccessLow, AccessHigh, WriteLow, WriteHigh;
            public uint SizeHigh, SizeLow, Reserved0, Reserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string FileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string AltName;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr FindFirstFileExW(string name, int infoLevel, out FindData data, int searchOp, IntPtr filter, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool FindNextFileW(IntPtr h, out FindData data);
        [DllImport("kernel32.dll")]
        static extern bool FindClose(IntPtr h);
        static readonly IntPtr Invalid = new IntPtr(-1);
        const uint DirAttr = 0x10, ReparseAttr = 0x400;

        /// <summary>Lit tous les dossiers des racines données (« C:\ »…). progress reçoit le nombre d'éléments vus.</summary>
        public static FileIndex Build(IEnumerable<string> roots, Action<string, int> progress, CancellationToken ct)
        {
            var ix = new FileIndex { Built = DateTime.Now };
            foreach (var root in roots)
            {
                string r = root.TrimEnd('\\');
                ix.Roots.Add(r);
                int ri = ix.Add(r, -1, true, 0, DateTime.Now);
                var stack = new Stack<KeyValuePair<int, string>>();
                stack.Push(new KeyValuePair<int, string>(ri, @"\\?\" + r + @"\"));
                int seen = 0;
                while (stack.Count > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    var cur = stack.Pop();
                    FindData d;
                    var h = FindFirstFileExW(cur.Value + "*", 1, out d, 0, IntPtr.Zero, 2);
                    if (h == Invalid) continue;
                    try
                    {
                        do
                        {
                            var n = d.FileName;
                            if (n == "." || n == "..") continue;
                            bool dir = (d.Attributes & DirAttr) != 0;
                            long sz = dir ? 0 : ((long)d.SizeHigh << 32) | d.SizeLow;
                            DateTime w;
                            try { w = DateTime.FromFileTime(((long)d.WriteHigh << 32) | d.WriteLow); } catch { w = Epoch; }
                            int i = ix.Add(n, cur.Key, dir, sz, w);
                            // pas de descente dans les jonctions (boucles) ni dans les dossiers système fermés
                            if (dir && (d.Attributes & ReparseAttr) == 0 && !(cur.Key == ri && string.Equals(n, "System Volume Information", StringComparison.OrdinalIgnoreCase)))
                                stack.Push(new KeyValuePair<int, string>(i, cur.Value + n + @"\"));
                            if (++seen % 20000 == 0 && progress != null) progress(r, seen);
                        } while (FindNextFileW(h, out d));
                    }
                    finally { FindClose(h); }
                }
                if (progress != null) progress(r, seen);
            }
            ix.Trim();
            return ix;
        }

        /// <summary>Index fait à partir d'une liste de chemins (démonstration et tests).</summary>
        public static FileIndex FromPaths(IEnumerable<KeyValuePair<string, long>> files, DateTime when)
        {
            var ix = new FileIndex { Built = when };
            var dirs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Func<string, int> dirOf = null;
            dirOf = p =>
            {
                int i;
                if (dirs.TryGetValue(p, out i)) return i;
                var par = System.IO.Path.GetDirectoryName(p);
                if (par == null) { var r = p.TrimEnd('\\'); ix.Roots.Add(r); i = ix.Add(r, -1, true, 0, when); }
                else i = ix.Add(System.IO.Path.GetFileName(p), dirOf(par), true, 0, when);
                dirs[p] = i;
                return i;
            };
            foreach (var f in files)
            {
                if (f.Value < 0) dirOf(f.Key);
                else ix.Add(System.IO.Path.GetFileName(f.Key), dirOf(System.IO.Path.GetDirectoryName(f.Key)), false, f.Value, when.AddDays(-(f.Key.Length % 40)));
            }
            ix.Trim();
            return ix;
        }

        // ------------------------------------------------------------------ enregistrement

        const string Magic = "MDIX2";

        public void Save(string path)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            using (var fs = File.Create(tmp))
            using (var gz = new GZipStream(fs, CompressionLevel.Fastest))
            using (var w = new BinaryWriter(gz, Encoding.UTF8))
            {
                w.Write(Magic); w.Write(Built.ToBinary()); w.Write(Roots.Count); foreach (var r in Roots) w.Write(r);
                w.Write(count); w.Write(poolLen);
                WriteArr(w, pool, poolLen * 2);
                WriteArr(w, start, count * 4); WriteArr(w, parent, count * 4); WriteArr(w, mtime, count * 4);
                WriteArr(w, len, count * 2); WriteArr(w, size, count * 8); WriteArr(w, flags, count);
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        static void WriteArr(BinaryWriter w, Array a, int bytes)
        {
            var buf = new byte[1 << 20];
            for (int off = 0; off < bytes; off += buf.Length)
            {
                int n = Math.Min(buf.Length, bytes - off);
                Buffer.BlockCopy(a, off, buf, 0, n);
                w.Write(buf, 0, n);
            }
        }

        static void ReadArr(BinaryReader r, Array a, int bytes)
        {
            var buf = new byte[1 << 20];
            for (int off = 0; off < bytes; off += buf.Length)
            {
                int n = Math.Min(buf.Length, bytes - off), got = 0;
                while (got < n) { int k = r.Read(buf, got, n - got); if (k <= 0) throw new EndOfStreamException(); got += k; }
                Buffer.BlockCopy(buf, 0, a, off, n);
            }
        }

        public static FileIndex Load(string path)
        {
            if (!File.Exists(path)) return null;
            try
            {
                using (var fs = File.OpenRead(path))
                using (var gz = new GZipStream(fs, CompressionMode.Decompress))
                using (var r = new BinaryReader(gz, Encoding.UTF8))
                {
                    if (r.ReadString() != Magic) return null;
                    var ix = new FileIndex { Built = DateTime.FromBinary(r.ReadInt64()) };
                    int nr = r.ReadInt32(); for (int i = 0; i < nr; i++) ix.Roots.Add(r.ReadString());
                    ix.count = r.ReadInt32(); ix.poolLen = r.ReadInt32();
                    int c = ix.count;
                    ix.pool = new char[ix.poolLen]; ix.start = new int[c]; ix.parent = new int[c]; ix.mtime = new int[c]; ix.len = new ushort[c]; ix.size = new long[c]; ix.flags = new byte[c];
                    ReadArr(r, ix.pool, ix.poolLen * 2);
                    ReadArr(r, ix.start, c * 4); ReadArr(r, ix.parent, c * 4); ReadArr(r, ix.mtime, c * 4);
                    ReadArr(r, ix.len, c * 2); ReadArr(r, ix.size, c * 8); ReadArr(r, ix.flags, c);
                    return ix;
                }
            }
            catch { return null; }
        }

        // ------------------------------------------------------------------ recherche

        /// <summary>Minuscule sans accent, pour chaque caractère.</summary>
        static readonly char[] Fold = BuildFold();
        static char[] BuildFold()
        {
            var t = new char[65536];
            for (int c = 0; c < 65536; c++)
            {
                char ch = (char)c;
                if (char.IsSurrogate(ch)) { t[c] = ch; continue; }
                char f = ch;
                if (c >= 0x80)
                    try { var s = ch.ToString().Normalize(NormalizationForm.FormD); if (s.Length > 0 && CharUnicodeInfo.GetUnicodeCategory(s[0]) != UnicodeCategory.NonSpacingMark) f = s[0]; }
                    catch (ArgumentException) { }
                t[c] = char.ToLowerInvariant(f);
            }
            return t;
        }
        public static string FoldText(string s) { var a = s.ToCharArray(); for (int i = 0; i < a.Length; i++) a[i] = Fold[a[i]]; return new string(a); }

        bool Contains(int i, string term)
        {
            int s = start[i], n = len[i], m = term.Length;
            if (m > n) return false;
            char first = term[0];
            for (int k = 0; k <= n - m; k++)
            {
                if (Fold[pool[s + k]] != first) continue;
                int j = 1;
                while (j < m && Fold[pool[s + k + j]] == term[j]) j++;
                if (j == m) return true;
            }
            return false;
        }

        bool EndsWith(int i, string term)
        {
            int s = start[i], n = len[i], m = term.Length;
            if (m > n) return false;
            for (int j = 0; j < m; j++) if (Fold[pool[s + n - m + j]] != term[j]) return false;
            return true;
        }

        bool StartsWith(int i, string term)
        {
            int s = start[i], n = len[i], m = term.Length;
            if (m > n) return false;
            for (int j = 0; j < m; j++) if (Fold[pool[s + j]] != term[j]) return false;
            return true;
        }

        public class Query
        {
            public List<string> Terms = new List<string>();   // déjà sans accent ni majuscule
            public List<string> Exts = new List<string>();    // « .mp4 »
            public string Kind = "";   // "" tout, "f" fichiers, "d" dossiers
            public bool Empty { get { return Terms.Count == 0 && Exts.Count == 0; } }

            /// <summary>« photo vacances *.jpg », « ext:mp4;mkv », « rapport .pdf ».</summary>
            public static Query Parse(string text, string kind)
            {
                var q = new Query { Kind = kind ?? "" };
                foreach (var raw in (text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var w = FoldText(raw.Trim('"'));
                    if (w.StartsWith("ext:")) { foreach (var e in w.Substring(4).Split(';', ',', '|')) if (e.Trim('.').Length > 0) q.Exts.Add("." + e.Trim('.')); continue; }
                    if (w.StartsWith("*.") && w.Length > 2 && w.IndexOf('*', 1) < 0) { q.Exts.Add(w.Substring(1)); continue; }
                    w = w.Replace("*", "");
                    if (w.Length > 0) q.Terms.Add(w);
                }
                return q;
            }
        }

        bool Match(int i, Query q)
        {
            if (parent[i] < 0) return false;   // racine du disque
            if (q.Kind == "f" && flags[i] == 1) return false;
            if (q.Kind == "d" && flags[i] == 0) return false;
            if (q.Exts.Count > 0)
            {
                if (flags[i] == 1) return false;
                bool any = false;
                foreach (var e in q.Exts) if (EndsWith(i, e)) { any = true; break; }
                if (!any) return false;
            }
            foreach (var t in q.Terms) if (!Contains(i, t)) return false;
            return true;
        }

        /// <summary>Tous les éléments qui correspondent (indices), en parallèle sur tous les cœurs.</summary>
        public List<int> Find(Query q, CancellationToken ct)
        {
            var res = new List<int>();
            if (q.Empty) return res;
            const int chunk = 1 << 16;
            int parts = (count + chunk - 1) / chunk;
            var bags = new List<int>[parts];
            Parallel.For(0, parts, new ParallelOptions { CancellationToken = ct }, p =>
            {
                var l = new List<int>();
                int end = Math.Min(count, (p + 1) * chunk);
                for (int i = p * chunk; i < end; i++) if (Match(i, q)) l.Add(i);
                bags[p] = l;
            });
            foreach (var b in bags) res.AddRange(b);
            return res;
        }

        /// <summary>Range les résultats : « pertinence » (nom exact, puis qui commence pareil, puis plus récent), « recent », « taille », « nom ».</summary>
        public void Sort(List<int> found, Query q, string by)
        {
            if (by == "recent") { found.Sort((a, b) => mtime[b].CompareTo(mtime[a])); return; }
            if (by == "taille") { found.Sort((a, b) => size[b].CompareTo(size[a])); return; }
            if (by == "nom") { found.Sort((a, b) => string.Compare(Name(a), Name(b), StringComparison.CurrentCultureIgnoreCase)); return; }
            string first = q.Terms.Count > 0 ? q.Terms[0] : null;
            Func<int, int> rank = i =>
            {
                if (first == null) return 2;
                if (StartsWith(i, first) && (len[i] == first.Length || pool[start[i] + first.Length] == '.')) return 0;   // nom exact (avec ou sans extension)
                if (StartsWith(i, first)) return 1;
                return 2;
            };
            var ranks = new Dictionary<int, int>(found.Count);
            foreach (var i in found) ranks[i] = rank(i);
            found.Sort((a, b) => { int c = ranks[a].CompareTo(ranks[b]); return c != 0 ? c : mtime[b].CompareTo(mtime[a]); });
        }
    }

    /// <summary>L'index partagé : chargement, construction, mise à jour en direct et réglages (disques choisis).</summary>
    public static class Search
    {
        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard", "fichiers"); } }
        public static string IndexPath { get { return Path.Combine(Dir, "index.bin"); } }
        static string SettingsPath { get { return Path.Combine(Dir, "recherche.json"); } }

        public static FileIndex Index;
        public static volatile bool Building;
        public static string Progress = "";
        public static event Action Changed;
        static void Raise() { var h = Changed; if (h != null) h(); }
        static CancellationTokenSource cts;

        // ---------- changements vus depuis la construction (FileSystemWatcher)
        static readonly object gate = new object();
        public static readonly Dictionary<string, FoundItem> Added = new Dictionary<string, FoundItem>(StringComparer.OrdinalIgnoreCase);
        public static readonly HashSet<string> Removed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();

        // ---------- réglages
        public class Prefs { public List<string> Drives; public int HoursBetween = 24; }
        public static Prefs Settings()
        {
            try { if (File.Exists(SettingsPath)) return new JavaScriptSerializer().Deserialize<Prefs>(File.ReadAllText(SettingsPath)) ?? new Prefs(); } catch { }
            return new Prefs();
        }
        public static void SaveSettings(Prefs p)
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(SettingsPath, new JavaScriptSerializer().Serialize(p), new UTF8Encoding(false));
        }

        /// <summary>Disques fixes de ce PC : lettre, nom, et s'il vaut mieux l'éviter (disque malade selon « Santé des disques »).</summary>
        public static List<string[]> FixedDrives(HashSet<string> sick)
        {
            var l = new List<string[]>();
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                    var letter = d.Name.TrimEnd('\\');
                    l.Add(new[] { letter, letter + (d.VolumeLabel.Length > 0 ? " " + d.VolumeLabel : ""), sick != null && sick.Contains(letter) ? "malade" : "" });
                }
                catch { }
            }
            return l;
        }

        /// <summary>Lettres des disques que « Santé des disques » juge en mauvais état.</summary>
        public static HashSet<string> SickDrives()
        {
            var s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var disks = SanteApp.SanteModule.Cache ?? SanteApp.Health.Load(false);
                foreach (var d in disks) if (d.Level >= 2) foreach (var l in d.Letters) s.Add(l.TrimEnd('\\'));
            }
            catch { }
            return s;
        }

        public static List<string> ChosenDrives(HashSet<string> sick)
        {
            var p = Settings();
            var fixedL = FixedDrives(sick);
            if (p.Drives != null) return p.Drives.Where(d => fixedL.Any(f => f[0] == d)).ToList();
            return fixedL.Where(f => f[2] != "malade").Select(f => f[0]).ToList();
        }

        /// <summary>Charge l'index enregistré (en arrière-plan) ; le reconstruit s'il manque ou date trop.</summary>
        public static void Ensure()
        {
            if (Index != null || Building) return;
            Building = true; Progress = "Chargement de l'index…"; Raise();
            Task.Run(() =>
            {
                var ix = FileIndex.Load(IndexPath);
                Building = false;
                if (ix != null) { Index = ix; StartWatch(); Raise(); }
                var p = Settings();
                var sick = SickDrives();
                var want = ChosenDrives(sick);
                if (ix == null || (DateTime.Now - ix.Built).TotalHours >= Math.Max(1, p.HoursBetween) || !want.SequenceEqual(ix.Roots, StringComparer.OrdinalIgnoreCase)) Rebuild(want);
                else Raise();
            });
        }

        /// <summary>Relit les disques choisis (en arrière-plan) puis remplace l'index.</summary>
        public static void Rebuild(List<string> drives)
        {
            lock (gate)
            {
                if (cts != null) cts.Cancel();
                cts = new CancellationTokenSource();
            }
            var token = cts.Token;
            Building = true; Progress = "Lecture des disques…"; Raise();
            Task.Run(() =>
            {
                try
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    int before = 0;
                    var ix = FileIndex.Build(drives.Select(d => d + "\\"), (d, n) => { Progress = "Lecture de " + d + " : " + (before + n).ToString("N0", CultureInfo.GetCultureInfo("fr-FR")) + " éléments…"; Raise(); }, token);
                    lock (gate) { Added.Clear(); Removed.Clear(); }
                    Index = ix;
                    Building = false;
                    Progress = "";
                    StartWatch();
                    Raise();
                    try { ix.Save(IndexPath); } catch { }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { Building = false; Progress = "Lecture impossible : " + ex.Message; Raise(); }
            });
        }

        public static void StartWatch()
        {
            foreach (var w in watchers) { try { w.EnableRaisingEvents = false; w.Dispose(); } catch { } }
            watchers.Clear();
            if (Index == null) return;
            foreach (var r in Index.Roots)
            {
                try
                {
                    var w = new FileSystemWatcher(r + "\\") { IncludeSubdirectories = true, InternalBufferSize = 64 * 1024, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName };
                    w.Created += (s, e) => Seen(e.FullPath);
                    w.Deleted += (s, e) => Gone(e.FullPath);
                    w.Renamed += (s, e) => { Gone(e.OldFullPath); Seen(e.FullPath); };
                    w.EnableRaisingEvents = true;
                    watchers.Add(w);
                }
                catch { }
            }
        }

        public static void Seen(string path)
        {
            FoundItem it;
            try
            {
                bool dir = Directory.Exists(path);
                it = new FoundItem { Path = path, Name = Path.GetFileName(path), IsDir = dir, Modified = dir ? Directory.GetLastWriteTime(path) : File.GetLastWriteTime(path), Size = dir ? 0 : new FileInfo(path).Length };
            }
            catch { return; }
            lock (gate) { Removed.Remove(path); Added[path] = it; }
        }

        public static void Gone(string path)
        {
            lock (gate) { Added.Remove(path); Removed.Add(path); }
        }

        /// <summary>Résultats : l'index plus les changements vus depuis, sans ce qui a été supprimé ou renommé.</summary>
        public static List<FoundItem> Run(FileIndex ix, string text, string kind, string sort, int max, out int total, CancellationToken ct)
        {
            var q = FileIndex.Query.Parse(text, kind);
            total = 0;
            var res = new List<FoundItem>();
            if (q.Empty || ix == null) return res;
            var found = ix.Find(q, ct);
            if (found.Count <= 200000) ix.Sort(found, q, sort);
            List<FoundItem> extra; HashSet<string> removed;
            lock (gate)
            {
                extra = Added.Values.Where(a => MatchItem(a, q)).ToList();
                removed = Removed.Count > 0 ? new HashSet<string>(Removed, StringComparer.OrdinalIgnoreCase) : null;
            }
            var addedPaths = new HashSet<string>(extra.Select(a => a.Path), StringComparer.OrdinalIgnoreCase);
            total = found.Count + extra.Count;
            res.AddRange(extra.OrderByDescending(a => a.Modified));
            foreach (var i in found)
            {
                if (res.Count >= max) break;
                var it = ix.Item(i);
                if (removed != null && removed.Contains(it.Path)) { total--; continue; }
                if (addedPaths.Contains(it.Path)) { total--; continue; }
                res.Add(it);
            }
            return res;
        }

        static bool MatchItem(FoundItem a, FileIndex.Query q)
        {
            var n = FileIndex.FoldText(a.Name);
            if (q.Kind == "f" && a.IsDir || q.Kind == "d" && !a.IsDir) return false;
            if (q.Exts.Count > 0 && (a.IsDir || !q.Exts.Any(e => n.EndsWith(e)))) return false;
            return q.Terms.All(t => n.Contains(t));
        }
    }
}
