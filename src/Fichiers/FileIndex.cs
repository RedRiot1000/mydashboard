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
        // suivi en direct : quand l'élément a été vu (ticks UTC), s'il peut aussi être dans l'index, et son nom replié (calculé une fois)
        public long SeenAt;
        public bool Reborn;
        public string Folded;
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
        /// <summary>Chemins disparus (supprimés, renommés, déplacés) et quand (ticks UTC). Un dossier disparu cache aussi tout ce qu'il contenait.</summary>
        public static readonly Dictionary<string, long> Removed = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        static readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
        static readonly object watchGate = new object();
        /// <summary>Au-delà de ce nombre de changements notés, les disques sont relus pour repartir d'un index propre.</summary>
        public static int MaxChanges = 200000;
        /// <summary>Tests : pas de dossiers ignorés (le dossier de test est dans Temp) ni de relecture automatique des disques.</summary>
        public static bool Testing;
        /// <summary>Vrai quand une relecture automatique a été demandée (trop de changements, ou surveillance débordée).</summary>
        public static bool RebuildAsked { get { lock (gate) return rebuildAsked; } }
        static bool rebuildAsked;
        static DateTime lastAuto = DateTime.MinValue;
        static Timer autoTimer;

        /// <summary>Dossiers où des fichiers naissent et meurent sans arrêt (temporaires, caches) : pas suivis en direct.</summary>
        static readonly string[] Noise = { @"\AppData\Local\Temp\", @"\Windows\Temp\", @"\$Recycle.Bin\", @"\Windows\Prefetch\", @"\Windows\SoftwareDistribution\", @"\Windows\Logs\",
            @"\System Volume Information\", @"\Cache\", @"\Code Cache\", @"\GPUCache\", @"\Cache_Data\" };
        static bool Noisy(string path)
        {
            if (Testing) return false;
            foreach (var n in Noise) if (path.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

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
                if (ix != null) { Index = ix; StartWatch(ix.Roots); Raise(); }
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
            CancellationToken token;
            lock (gate)
            {
                if (cts != null) cts.Cancel();
                cts = new CancellationTokenSource();
                token = cts.Token;
                rebuildAsked = false;
            }
            Building = true; Progress = "Lecture des disques…"; Raise();
            // la surveillance tourne dès avant la lecture : ce qui change pendant qu'on lit les disques n'est pas perdu
            long since = DateTime.UtcNow.Ticks;
            StartWatch(drives);
            Task.Run(() =>
            {
                try
                {
                    var ix = FileIndex.Build(drives.Select(d => d + "\\"), (d, n) => { Progress = "Lecture de " + d + " : " + n.ToString("N0", CultureInfo.GetCultureInfo("fr-FR")) + " éléments…"; Raise(); }, token);
                    lock (gate)
                    {
                        token.ThrowIfCancellationRequested();   // une autre relecture a pris le relais
                        KeepSince(since);
                        Index = ix;
                    }
                    Building = false;
                    Progress = "";
                    Raise();
                    try { ix.Save(IndexPath); } catch { }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { Building = false; Progress = "Lecture impossible : " + ex.Message; Raise(); }
            });
        }

        /// <summary>Après une relecture des disques : ne garde que les changements vus depuis son début (le reste est dans le nouvel index).</summary>
        public static void KeepSince(long since)
        {
            lock (gate)
            {
                foreach (var k in Added.Where(a => a.Value.SeenAt < since).Select(a => a.Key).ToList()) Added.Remove(k);
                foreach (var k in Removed.Where(a => a.Value < since).Select(a => a.Key).ToList()) Removed.Remove(k);
                foreach (var v in Added.Values) v.Reborn = true;   // ils peuvent aussi être dans le nouvel index
                ghosts.Clear();
            }
        }

        public static void StartWatch() { var ix = Index; StartWatch(ix == null ? new List<string>() : ix.Roots); }

        /// <summary>Surveille les créations, suppressions et renommages sur les racines données (« C: »…).</summary>
        public static void StartWatch(IEnumerable<string> roots)
        {
            var list = roots.ToList();
            lock (watchGate)
            {
                foreach (var w in watchers) { try { w.EnableRaisingEvents = false; w.Dispose(); } catch { } }
                watchers.Clear();
                foreach (var r in list)
                {
                    try
                    {
                        var w = new FileSystemWatcher(r + "\\") { IncludeSubdirectories = true, InternalBufferSize = 64 * 1024, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size };
                        w.Created += (s, e) => Seen(e.FullPath);
                        w.Deleted += (s, e) => Gone(e.FullPath);
                        w.Changed += (s, e) => Touched(e.FullPath);   // modifié : taille et date à relire
                        w.Renamed += (s, e) =>
                        {
                            Gone(e.OldFullPath);
                            var it = Seen(e.FullPath);
                            if (it != null && it.IsDir) ScanMoved(e.FullPath);   // son contenu a changé de chemin sans prévenir
                        };
                        // trop de changements d'un coup : des événements sont perdus, seule une relecture remet l'index d'aplomb
                        w.Error += (s, e) => AskRebuild();
                        w.EnableRaisingEvents = true;
                        watchers.Add(w);
                    }
                    catch { }
                }
            }
        }

        /// <summary>Un fichier ou dossier vient d'apparaître. Rend l'élément noté, ou null (ignoré, déjà disparu).</summary>
        public static FoundItem Seen(string path)
        {
            if (Noisy(path)) return null;
            FoundItem it;
            try
            {
                var fi = new FileInfo(path);
                var at = fi.Attributes;   // une seule lecture du disque pour tout
                if ((int)at == -1) { Ghost(path); return null; }
                bool dir = (at & FileAttributes.Directory) != 0;
                it = new FoundItem { Path = path, Name = Path.GetFileName(path), IsDir = dir, Modified = fi.LastWriteTime, Size = dir ? 0 : fi.Length };
            }
            catch (FileNotFoundException) { Ghost(path); return null; }
            catch (DirectoryNotFoundException) { Ghost(path); return null; }
            catch { return null; }
            Put(it);
            return it;
        }

        /// <summary>Fichiers déjà disparus quand leur création nous arrive (temporaires éclair) : leur suppression, qui suit, n'a pas à être retenue.</summary>
        static readonly HashSet<string> ghosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static void Ghost(string path)
        {
            lock (gate) { if (ghosts.Count >= 10000) ghosts.Clear(); ghosts.Add(path); }
        }

        static void Put(FoundItem it)
        {
            it.SeenAt = DateTime.UtcNow.Ticks;
            bool tooMany;
            lock (gate)
            {
                FoundItem old;
                if (Removed.Remove(it.Path) || (Added.TryGetValue(it.Path, out old) && old.Reborn)) it.Reborn = true;
                Added[it.Path] = it;
                tooMany = Added.Count + Removed.Count > MaxChanges;
            }
            if (tooMany) AskRebuild();
        }

        public static void Gone(string path)
        {
            if (Noisy(path)) return;
            bool tooMany;
            lock (gate)
            {
                FoundItem it;
                if (ghosts.Remove(path)) return;   // né et mort avant qu'on le voie : jamais dans l'index
                if (Added.TryGetValue(path, out it))
                {
                    Added.Remove(path);
                    // créé puis supprimé depuis la lecture : il n'est pas dans l'index, rien à retenir (sauf un dossier, qui cache ce qu'il contenait)
                    if (!it.IsDir && !it.Reborn) return;
                }
                Removed[path] = DateTime.UtcNow.Ticks;
                tooMany = Added.Count + Removed.Count > MaxChanges;
            }
            if (tooMany) AskRebuild();
        }

        /// <summary>Dossier renommé ou déplacé : note son contenu sous le nouveau chemin (en arrière-plan).</summary>
        static void ScanMoved(string path)
        {
            Task.Run(() =>
            {
                try
                {
                    int n = 0;
                    var stack = new Stack<DirectoryInfo>();
                    stack.Push(new DirectoryInfo(path));
                    while (stack.Count > 0)
                    {
                        var d = stack.Pop();
                        try
                        {
                            foreach (var f in d.EnumerateFileSystemInfos())
                            {
                                if (Noisy(f.FullName)) continue;
                                bool dir = (f.Attributes & FileAttributes.Directory) != 0;
                                var fi = f as FileInfo;
                                Put(new FoundItem { Path = f.FullName, Name = f.Name, IsDir = dir, Modified = f.LastWriteTime, Size = fi != null ? fi.Length : 0 });
                                if (dir && (f.Attributes & FileAttributes.ReparsePoint) == 0) stack.Push((DirectoryInfo)f);
                                if (++n >= 50000) { AskRebuild(); return; }   // trop gros pour être suivi à la main
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            });
        }

        /// <summary>Demande une relecture des disques, une minute plus tard (et pas plus d'une toutes les dix minutes).</summary>
        static void AskRebuild()
        {
            lock (gate)
            {
                if (rebuildAsked) return;
                rebuildAsked = true;
                if (Testing) return;
                if (autoTimer == null) autoTimer = new Timer(o => AutoRebuild(), null, Timeout.Infinite, Timeout.Infinite);
                autoTimer.Change(60000, Timeout.Infinite);
            }
        }

        static void AutoRebuild()
        {
            var ix = Index;
            double wait = 10 - (DateTime.UtcNow - lastAuto).TotalMinutes;
            if (Building || ix == null || wait > 0)
            {
                lock (gate) autoTimer.Change(Building || ix == null ? 60000 : (int)(wait * 60000) + 1000, Timeout.Infinite);
                return;
            }
            lastAuto = DateTime.UtcNow;
            Rebuild(new List<string>(ix.Roots));
        }

        /// <summary>Vrai si le chemin (self) ou l'un des dossiers qui le contiennent a disparu. À appeler sous le verrou.</summary>
        static bool UnderGone(string path, bool self)
        {
            if (self && Removed.ContainsKey(path)) return true;
            for (int i = path.LastIndexOf('\\'); i > 2; i = path.LastIndexOf('\\', i - 1))
                if (Removed.ContainsKey(path.Substring(0, i))) return true;
            return false;
        }

        // ---------- fichiers modifiés (taille, date) : seul le chemin est noté ; le disque n'est relu que quand une recherche les concerne
        static readonly Dictionary<string, string> touched = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // chemin → nom replié

        /// <summary>Un fichier vient d'être modifié : sa taille et sa date dans l'index ne sont plus bonnes.</summary>
        public static void Touched(string path)
        {
            if (Noisy(path)) return;
            lock (gate)
            {
                if (touched.ContainsKey(path)) return;
                if (touched.Count >= 50000) touched.Clear();
                touched[path] = FileIndex.FoldText(Path.GetFileName(path));
            }
        }

        static bool MatchName(string folded, FileIndex.Query q)
        {
            if (q.Exts.Count > 0 && !q.Exts.Any(e => folded.EndsWith(e, StringComparison.Ordinal))) return false;
            return q.Terms.All(t => folded.Contains(t));
        }

        /// <summary>Relit taille et date des fichiers modifiés que cette recherche concerne (300 au plus par recherche).</summary>
        static void Refresh(FileIndex.Query q)
        {
            List<string> paths;
            lock (gate)
            {
                if (touched.Count == 0) return;
                paths = touched.Where(t => MatchName(t.Value, q)).Select(t => t.Key).Take(300).ToList();
                foreach (var p in paths) touched.Remove(p);
            }
            foreach (var p in paths)
            {
                try
                {
                    var fi = new FileInfo(p);
                    var at = fi.Attributes;
                    if ((int)at == -1) continue;
                    bool dir = (at & FileAttributes.Directory) != 0;
                    // Reborn : il est sans doute aussi dans l'index, sa suppression devra être retenue
                    Put(new FoundItem { Path = p, Name = Path.GetFileName(p), IsDir = dir, Modified = fi.LastWriteTime, Size = dir ? 0 : fi.Length, Reborn = true });
                }
                catch { }
            }
        }

        /// <summary>Le même ordre que FileIndex.Sort, pour ranger les changements récents parmi les résultats de l'index.</summary>
        static Comparison<FoundItem> Order(FileIndex.Query q, string by)
        {
            if (by == "recent") return (a, b) => b.Modified.CompareTo(a.Modified);
            if (by == "taille") return (a, b) => b.Size.CompareTo(a.Size);
            if (by == "nom") return (a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            string first = q.Terms.Count > 0 ? q.Terms[0] : null;
            Func<FoundItem, int> rank = f =>
            {
                if (first == null) return 2;
                var n = f.Folded ?? (f.Folded = FileIndex.FoldText(f.Name));
                if (!n.StartsWith(first, StringComparison.Ordinal)) return 2;
                return n.Length == first.Length || n[first.Length] == '.' ? 0 : 1;
            };
            return (a, b) => { int c = rank(a).CompareTo(rank(b)); return c != 0 ? c : b.Modified.CompareTo(a.Modified); };
        }

        /// <summary>Résultats : l'index plus les changements vus depuis, sans ce qui a été supprimé, renommé ou déplacé (dossiers compris).</summary>
        public static List<FoundItem> Run(FileIndex ix, string text, string kind, string sort, int max, out int total, CancellationToken ct)
        {
            var q = FileIndex.Query.Parse(text, kind);
            total = 0;
            var res = new List<FoundItem>();
            if (q.Empty || ix == null) return res;
            Refresh(q);
            var found = ix.Find(q, ct);
            bool sorted = found.Count <= 200000;
            if (sorted) ix.Sort(found, q, sort);
            var cmp = Order(q, sort);
            lock (gate)
            {
                bool anyGone = Removed.Count > 0;
                var extra = Added.Values.Where(a => MatchItem(a, q) && !(anyGone && UnderGone(a.Path, false))).ToList();
                extra.Sort(cmp);
                var addedPaths = new HashSet<string>(extra.Select(a => a.Path), StringComparer.OrdinalIgnoreCase);
                total = found.Count + extra.Count;
                int x = 0, k = 0;
                // résultats trop nombreux pour être rangés : les changements récents d'abord, comme ils viennent
                if (!sorted) while (x < extra.Count && res.Count < max) res.Add(extra[x++]);
                for (; k < found.Count && res.Count < max; k++)
                {
                    var it = ix.Item(found[k]);
                    if ((anyGone && UnderGone(it.Path, true)) || addedPaths.Contains(it.Path)) { total--; continue; }
                    // les changements récents prennent leur place selon le tri choisi
                    while (x < extra.Count && res.Count < max && cmp(extra[x], it) <= 0) res.Add(extra[x++]);
                    if (res.Count < max) res.Add(it);
                }
                while (x < extra.Count && res.Count < max) res.Add(extra[x++]);
                // le reste n'est pas affiché, mais ce qui a disparu ou fait doublon ne doit pas être compté (tant que ça reste rapide)
                if ((anyGone || addedPaths.Count > 0) && found.Count - k <= 20000)
                    for (; k < found.Count; k++)
                    {
                        var path = ix.FullPath(found[k]);
                        if ((anyGone && UnderGone(path, true)) || addedPaths.Contains(path)) total--;
                    }
            }
            return res;
        }

        static bool MatchItem(FoundItem a, FileIndex.Query q)
        {
            var n = a.Folded ?? (a.Folded = FileIndex.FoldText(a.Name));
            if (q.Kind == "f" && a.IsDir || q.Kind == "d" && !a.IsDir) return false;
            if (q.Exts.Count > 0 && (a.IsDir || !q.Exts.Any(e => n.EndsWith(e)))) return false;
            return q.Terms.All(t => n.Contains(t));
        }
    }
}
