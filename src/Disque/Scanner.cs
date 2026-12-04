using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace MyDashboard.DisqueApp
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct WIN32_FIND_DATA
        {
            public uint dwFileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastWriteTime;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
            public uint dwReserved0;
            public uint dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string cAlternateFileName;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr FindFirstFileExW(string lpFileName, int fInfoLevelId, out WIN32_FIND_DATA lpFindFileData,
            int fSearchOp, IntPtr lpSearchFilter, int dwAdditionalFlags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool FindNextFileW(IntPtr hFindFile, out WIN32_FIND_DATA lpFindFileData);

        [DllImport("kernel32.dll")]
        public static extern bool FindClose(IntPtr hFindFile);

        public static readonly IntPtr INVALID_HANDLE = new IntPtr(-1);
        public const uint ATTR_DIRECTORY = 0x10;
        public const uint ATTR_REPARSE = 0x400;
        // Fichiers OneDrive "à la demande" : ils n'occupent pas de place sur le disque
        public const uint ATTR_CLOUD = 0x1000 | 0x40000 | 0x400000;
    }

    class DirNode
    {
        public string Name;
        public DirNode Parent;
        public List<DirNode> Children = new List<DirNode>();
        public long Size;
        public long FilesSize;
        public int FileCount;
        public bool Denied;

        public string FullPath
        {
            get
            {
                if (Parent == null) return Name;
                string p = Parent.FullPath;
                return p.EndsWith("\\") ? p + Name : p + "\\" + Name;
            }
        }
    }

    class FileEntry
    {
        public string Name;
        public DirNode Dir;
        public long Size;
        public DateTime Modified;

        public string FullPath
        {
            get
            {
                string p = Dir.FullPath;
                return p.EndsWith("\\") ? p + Name : p + "\\" + Name;
            }
        }
    }

    class ExtStat
    {
        public string Ext;
        public long Size;
        public long Count;
    }

    class Scanner
    {
        public long FilesScanned;
        public long DirsScanned;
        public long DeniedDirs;
        public volatile string CurrentPath = "";
        public volatile bool Cancel;

        public DirNode Root;
        public List<FileEntry> BigFiles = new List<FileEntry>();
        public List<FileEntry> SpecialFiles = new List<FileEntry>();   // disques virtuels, vidages mémoire
        public List<FileEntry> RootFiles = new List<FileEntry>();      // hiberfil.sys, pagefile.sys...
        public Dictionary<string, ExtStat> Extensions = new Dictionary<string, ExtStat>();

        const int BigFilesKeep = 300;
        long bigThreshold = 5L * 1024 * 1024;
        readonly object bigLock = new object();
        readonly object extLock = new object();

        static readonly HashSet<string> VirtualDiskExt = new HashSet<string> { ".vhdx", ".vhd", ".avhdx", ".vmdk", ".vdi", ".qcow2" };

        public void Scan(string driveRoot)
        {
            Root = new DirNode { Name = driveRoot };
            ScanDir(Root, driveRoot, 0);
            lock (bigLock)
            {
                BigFiles = BigFiles.OrderByDescending(f => f.Size).Take(BigFilesKeep).ToList();
            }
        }

        long ScanDir(DirNode node, string path, int depth)
        {
            if (Cancel) return 0;
            Interlocked.Increment(ref DirsScanned);
            CurrentPath = path;

            string prefix = path.EndsWith("\\") ? path : path + "\\";
            Native.WIN32_FIND_DATA d;
            // FindExInfoBasic (1) + FIND_FIRST_EX_LARGE_FETCH (2) : énumération rapide
            IntPtr h = Native.FindFirstFileExW("\\\\?\\" + prefix + "*", 1, out d, 0, IntPtr.Zero, 2);
            if (h == Native.INVALID_HANDLE)
            {
                node.Denied = true;
                Interlocked.Increment(ref DeniedDirs);
                return 0;
            }

            long files = 0;
            int count = 0;
            var localExt = new Dictionary<string, ExtStat>();
            try
            {
                do
                {
                    string name = d.cFileName;
                    if ((d.dwFileAttributes & Native.ATTR_DIRECTORY) != 0)
                    {
                        if (name == "." || name == "..") continue;
                        // Jonctions et liens : on ne les suit pas (sinon on compterait deux fois)
                        if ((d.dwFileAttributes & Native.ATTR_REPARSE) != 0) continue;
                        node.Children.Add(new DirNode { Name = name, Parent = node });
                        continue;
                    }

                    long size = ((long)d.nFileSizeHigh << 32) | d.nFileSizeLow;
                    if ((d.dwFileAttributes & Native.ATTR_CLOUD) != 0) size = 0;
                    files += size;
                    count++;

                    int dot = name.LastIndexOf('.');
                    string ext = dot > 0 && name.Length - dot <= 12 ? name.Substring(dot).ToLowerInvariant() : "(sans extension)";
                    ExtStat es;
                    if (!localExt.TryGetValue(ext, out es)) { es = new ExtStat { Ext = ext }; localExt[ext] = es; }
                    es.Size += size;
                    es.Count++;

                    bool special = (VirtualDiskExt.Contains(ext) && size >= 100L * 1024 * 1024)
                                   || (ext == ".dmp" && size >= 50L * 1024 * 1024);
                    if (size >= Interlocked.Read(ref bigThreshold) || special || depth == 0)
                    {
                        var fe = new FileEntry { Name = name, Dir = node, Size = size, Modified = ToDate(d.ftLastWriteTime) };
                        lock (bigLock)
                        {
                            if (depth == 0) RootFiles.Add(fe);
                            if (special) SpecialFiles.Add(fe);
                            if (size >= bigThreshold)
                            {
                                BigFiles.Add(fe);
                                if (BigFiles.Count > BigFilesKeep * 4)
                                {
                                    BigFiles = BigFiles.OrderByDescending(f => f.Size).Take(BigFilesKeep).ToList();
                                    Interlocked.Exchange(ref bigThreshold, BigFiles[BigFiles.Count - 1].Size);
                                }
                            }
                        }
                    }
                } while (Native.FindNextFileW(h, out d));
            }
            finally
            {
                Native.FindClose(h);
            }

            Interlocked.Add(ref FilesScanned, count);
            if (localExt.Count > 0)
            {
                lock (extLock)
                {
                    foreach (var kv in localExt)
                    {
                        ExtStat g;
                        if (!Extensions.TryGetValue(kv.Key, out g)) { g = new ExtStat { Ext = kv.Key }; Extensions[kv.Key] = g; }
                        g.Size += kv.Value.Size;
                        g.Count += kv.Value.Count;
                    }
                }
            }

            node.FilesSize = files;
            node.FileCount = count;
            long total = files;
            var subs = node.Children;
            if (depth < 3 && subs.Count > 1)
            {
                long[] sizes = new long[subs.Count];
                Parallel.For(0, subs.Count, new ParallelOptions { MaxDegreeOfParallelism = 6 },
                    i => { sizes[i] = ScanDir(subs[i], prefix + subs[i].Name, depth + 1); });
                total += sizes.Sum();
            }
            else
            {
                foreach (var c in subs) total += ScanDir(c, prefix + c.Name, depth + 1);
            }
            node.Size = total;
            return total;
        }

        static DateTime ToDate(System.Runtime.InteropServices.ComTypes.FILETIME ft)
        {
            long v = ((long)(uint)ft.dwHighDateTime << 32) | (uint)ft.dwLowDateTime;
            try { return DateTime.FromFileTime(v); } catch { return DateTime.MinValue; }
        }
    }
}
