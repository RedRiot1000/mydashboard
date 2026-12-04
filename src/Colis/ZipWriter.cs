using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace MyDashboard.ColisApp
{
    /// <summary>Un fichier (ou dossier vide) à mettre dans l'archive.</summary>
    public class ZipSource
    {
        public string FullPath;
        public string Name;      // chemin dans l'archive, séparé par '/'
        public long Length;
        public DateTime Modified;
        public bool IsDir;
    }

    public enum Level { Fast, Max, Store }

    /// <summary>
    /// Écrit un ZIP standard (Deflate, Zip64 si besoin) avec chiffrement AES-256 optionnel (format WinZip AE-2,
    /// lu par 7-Zip, WinRAR, PeaZip…). Pas de dépendance externe.
    /// </summary>
    public static class ZipWriter
    {
        static readonly HashSet<string> Packed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".zip", ".7z", ".rar", ".gz", ".tgz", ".bz2", ".xz", ".zst", ".lz4", ".cab",
            ".jpg", ".jpeg", ".png", ".gif", ".webp", ".avif", ".heic",
            ".mp4", ".mkv", ".avi", ".mov", ".webm", ".m4v", ".wmv",
            ".mp3", ".aac", ".ogg", ".opus", ".flac", ".m4a", ".wma",
            ".docx", ".xlsx", ".pptx", ".jar", ".apk", ".pdf"
        };

        class Rec
        {
            public byte[] Name; public long Offset; public long Comp; public long Size; public uint Crc;
            public ushort Method; public ushort Flags; public ushort Needed; public ushort Time, Date;
            public bool Enc; public ushort RealMethod; public bool IsDir;
        }

        /// <param name="progress">appelé avec le nombre d'octets source déjà lus</param>
        /// <param name="cancelled">renvoie true pour tout arrêter</param>
        public static void Create(string outPath, IList<ZipSource> items, string password, Level level,
                                  Action<long> progress, Func<bool> cancelled)
        {
            Create(outPath, items, password, level, progress, cancelled, null);
        }

        /// <param name="skipped">reçoit les fichiers impossibles à ouvrir (verrouillés, protégés) : ils sont sautés au lieu de tout faire échouer</param>
        public static void Create(string outPath, IList<ZipSource> items, string password, Level level,
                                  Action<long> progress, Func<bool> cancelled, IList<string> skipped)
        {
            if (string.IsNullOrEmpty(password)) password = null;
            var recs = new List<Rec>();
            long done = 0;
            var buf = new byte[1 << 20];
            using (var fs = new FileStream(outPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 16))
            {
                foreach (var it in items)
                {
                    if (cancelled()) throw new OperationCanceledException();
                    FileStream src = null;
                    if (!it.IsDir)
                    {
                        try { src = new FileStream(it.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16); }
                        catch (Exception ex)
                        {
                            if (skipped == null || !(ex is IOException || ex is UnauthorizedAccessException)) throw;
                            skipped.Add(it.Name);
                            done += it.Length;
                            progress(done);
                            continue;
                        }
                    }
                    var r = new Rec();
                    r.Name = Encoding.UTF8.GetBytes(it.IsDir ? it.Name.TrimEnd('/') + "/" : it.Name);
                    r.Offset = fs.Position;
                    r.IsDir = it.IsDir;
                    r.Size = it.IsDir ? 0 : it.Length;
                    bool store = it.IsDir || it.Length == 0 || level == Level.Store || Packed.Contains(Path.GetExtension(it.Name));
                    r.RealMethod = (ushort)(store ? 0 : 8);
                    r.Enc = password != null && !it.IsDir;
                    r.Method = r.Enc ? (ushort)99 : r.RealMethod;
                    r.Flags = (ushort)(0x0800 | (r.Enc ? 1 : 0));
                    bool z64 = r.Size >= 0xF0000000L;
                    r.Needed = (ushort)(r.Enc ? 51 : (z64 ? 45 : 20));
                    DosTime(it.Modified, out r.Time, out r.Date);

                    // --- en-tête local ---
                    var w = new BinaryWriter(fs, Encoding.UTF8, true);
                    w.Write(0x04034b50u);
                    w.Write(r.Needed); w.Write(r.Flags); w.Write(r.Method); w.Write(r.Time); w.Write(r.Date);
                    long crcPos = fs.Position;
                    w.Write(0u);
                    w.Write(z64 ? 0xFFFFFFFFu : 0u);
                    w.Write(z64 ? 0xFFFFFFFFu : 0u);
                    w.Write((ushort)r.Name.Length);
                    w.Write((ushort)((z64 ? 20 : 0) + (r.Enc ? 11 : 0)));
                    w.Write(r.Name);
                    long z64Pos = fs.Position;
                    if (z64) { w.Write((ushort)1); w.Write((ushort)16); w.Write(0L); w.Write(0L); }
                    if (r.Enc) WriteAesExtra(w, r.RealMethod);
                    w.Flush();

                    long dataStart = fs.Position;
                    uint crc = 0;
                    if (!it.IsDir)
                    {
                        AesCtrWriter aes = null;
                        Stream sink = new KeepOpen(fs);
                        if (r.Enc)
                        {
                            aes = new AesCtrWriter(fs, password);
                            sink = aes;
                        }
                        var crcCalc = new Crc32();
                        long read = 0;
                        using (src)
                        {
                            Stream dst = store ? sink : new DeflateStream(sink, level == Level.Fast ? CompressionLevel.Fastest : CompressionLevel.Optimal, true);
                            int n;
                            while ((n = src.Read(buf, 0, buf.Length)) > 0)
                            {
                                if (cancelled()) throw new OperationCanceledException();
                                crcCalc.Update(buf, 0, n);
                                dst.Write(buf, 0, n);
                                read += n;
                                done += n;
                                progress(done);
                            }
                            if (!store) dst.Dispose();
                        }
                        if (aes != null) aes.Finish();
                        crc = crcCalc.Value;
                        // le fichier a pu grossir ou rétrécir depuis l'inventaire (journal, sauvegarde de jeu) : on écrit la vraie taille
                        if (z64 || read < 0xFFFFFFFFL) r.Size = read;
                        else throw new IOException("« " + it.Name + " » a grossi pendant la compression ; recommence le colis.");
                    }
                    r.Comp = fs.Position - dataStart;
                    // AE-2 : le CRC n'est pas stocké (l'authentification HMAC le remplace)
                    r.Crc = r.Enc ? 0u : crc;

                    long end = fs.Position;
                    fs.Position = crcPos;
                    w.Write(r.Crc);
                    if (!z64) { w.Write((uint)r.Comp); w.Write((uint)r.Size); }
                    if (z64) { w.Flush(); fs.Position = z64Pos + 4; w.Write(r.Size); w.Write(r.Comp); }
                    w.Flush();
                    fs.Position = end;
                    recs.Add(r);
                }

                // --- répertoire central ---
                long cdStart = fs.Position;
                var cw = new BinaryWriter(fs, Encoding.UTF8, true);
                foreach (var r in recs)
                {
                    bool bigU = r.Size >= 0xFFFFFFFFL, bigC = r.Comp >= 0xFFFFFFFFL, bigO = r.Offset >= 0xFFFFFFFFL;
                    int z64Len = (bigU ? 8 : 0) + (bigC ? 8 : 0) + (bigO ? 8 : 0);
                    ushort needed = r.Needed;
                    if (z64Len > 0 && needed < 45) needed = 45;
                    cw.Write(0x02014b50u);
                    cw.Write((ushort)63); cw.Write(needed); cw.Write(r.Flags); cw.Write(r.Method); cw.Write(r.Time); cw.Write(r.Date);
                    cw.Write(r.Crc);
                    cw.Write(bigC ? 0xFFFFFFFFu : (uint)r.Comp);
                    cw.Write(bigU ? 0xFFFFFFFFu : (uint)r.Size);
                    cw.Write((ushort)r.Name.Length);
                    cw.Write((ushort)((z64Len > 0 ? 4 + z64Len : 0) + (r.Enc ? 11 : 0)));
                    cw.Write((ushort)0); cw.Write((ushort)0); cw.Write((ushort)0);
                    cw.Write(r.IsDir ? 0x10u : 0x20u);
                    cw.Write(bigO ? 0xFFFFFFFFu : (uint)r.Offset);
                    cw.Write(r.Name);
                    if (z64Len > 0)
                    {
                        cw.Write((ushort)1); cw.Write((ushort)z64Len);
                        if (bigU) cw.Write(r.Size);
                        if (bigC) cw.Write(r.Comp);
                        if (bigO) cw.Write(r.Offset);
                    }
                    if (r.Enc) WriteAesExtra(cw, r.RealMethod);
                }
                cw.Flush();
                long cdEnd = fs.Position, cdSize = cdEnd - cdStart;
                bool needZ64 = recs.Count >= 0xFFFF || cdStart >= 0xFFFFFFFFL || cdSize >= 0xFFFFFFFFL;
                if (needZ64)
                {
                    cw.Write(0x06064b50u); cw.Write(44L);
                    cw.Write((ushort)45); cw.Write((ushort)45); cw.Write(0u); cw.Write(0u);
                    cw.Write((long)recs.Count); cw.Write((long)recs.Count); cw.Write(cdSize); cw.Write(cdStart);
                    cw.Write(0x07064b50u); cw.Write(0u); cw.Write(cdEnd); cw.Write(1u);
                }
                ushort cnt = recs.Count >= 0xFFFF ? (ushort)0xFFFF : (ushort)recs.Count;
                cw.Write(0x06054b50u); cw.Write((ushort)0); cw.Write((ushort)0);
                cw.Write(cnt); cw.Write(cnt);
                cw.Write(cdSize >= 0xFFFFFFFFL ? 0xFFFFFFFFu : (uint)cdSize);
                cw.Write(cdStart >= 0xFFFFFFFFL ? 0xFFFFFFFFu : (uint)cdStart);
                cw.Write((ushort)0);
                cw.Flush();
            }
        }

        static void WriteAesExtra(BinaryWriter w, ushort realMethod)
        {
            w.Write((ushort)0x9901); w.Write((ushort)7);
            w.Write((ushort)2);               // AE-2
            w.Write((byte)'A'); w.Write((byte)'E');
            w.Write((byte)3);                 // AES-256
            w.Write(realMethod);
        }

        static void DosTime(DateTime t, out ushort time, out ushort date)
        {
            if (t.Year < 1980) t = new DateTime(1980, 1, 1);
            if (t.Year > 2107) t = new DateTime(2107, 12, 31);
            time = (ushort)((t.Hour << 11) | (t.Minute << 5) | (t.Second / 2));
            date = (ushort)(((t.Year - 1980) << 9) | (t.Month << 5) | t.Day);
        }

        /// <summary>Liste les fichiers d'une sélection (fichiers + dossiers) avec leurs chemins dans l'archive.</summary>
        public static List<ZipSource> Collect(IEnumerable<string> paths, Func<bool> cancelled)
        {
            var list = new List<ZipSource>();
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in paths)
            {
                bool isDir = Directory.Exists(p);
                string baseName = Unique(used, Path.GetFileName(p.TrimEnd('\\', '/')));
                if (!isDir)
                {
                    var fi = new FileInfo(p);
                    if (!fi.Exists) continue;
                    list.Add(new ZipSource { FullPath = fi.FullName, Name = baseName, Length = fi.Length, Modified = fi.LastWriteTime });
                    continue;
                }
                Walk(new DirectoryInfo(p), baseName, list, cancelled);
            }
            return list;
        }

        static void Walk(DirectoryInfo dir, string prefix, List<ZipSource> list, Func<bool> cancelled)
        {
            if (cancelled()) throw new OperationCanceledException();
            FileSystemInfo[] kids;
            try { kids = dir.GetFileSystemInfos(); }
            catch (UnauthorizedAccessException) { return; }
            catch (IOException) { return; }
            if (kids.Length == 0)
            {
                list.Add(new ZipSource { FullPath = dir.FullName, Name = prefix, IsDir = true, Modified = dir.LastWriteTime });
                return;
            }
            foreach (var k in kids.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                var name = prefix + "/" + k.Name;
                var d = k as DirectoryInfo;
                if (d != null)
                {
                    // on ne suit pas les jonctions / liens symboliques (boucles)
                    if ((d.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    Walk(d, name, list, cancelled);
                }
                else
                {
                    var f = (FileInfo)k;
                    list.Add(new ZipSource { FullPath = f.FullName, Name = name, Length = f.Length, Modified = f.LastWriteTime });
                }
            }
        }

        static string Unique(HashSet<string> used, string name)
        {
            string n = name; int i = 2;
            while (!used.Add(n)) n = Path.GetFileNameWithoutExtension(name) + " (" + (i++) + ")" + Path.GetExtension(name);
            return n;
        }
    }

    /// <summary>Flux qui ne ferme pas le flux sous-jacent.</summary>
    class KeepOpen : Stream
    {
        readonly Stream s;
        public KeepOpen(Stream s) { this.s = s; }
        public override bool CanRead { get { return false; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return true; } }
        public override long Length { get { throw new NotSupportedException(); } }
        public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
        public override void Flush() { s.Flush(); }
        public override int Read(byte[] b, int o, int c) { throw new NotSupportedException(); }
        public override long Seek(long o, SeekOrigin so) { throw new NotSupportedException(); }
        public override void SetLength(long v) { throw new NotSupportedException(); }
        public override void Write(byte[] b, int o, int c) { s.Write(b, o, c); }
    }

    /// <summary>Chiffrement WinZip AES-256 : PBKDF2-SHA1 (1000 tours), AES-CTR petit-boutiste, HMAC-SHA1 tronqué à 10 octets.</summary>
    class AesCtrWriter : Stream
    {
        const int Chunk = 1 << 16;
        readonly Stream outS;
        readonly ICryptoTransform ecb;
        readonly HMACSHA1 hmac;
        readonly byte[] ctrBlocks = new byte[Chunk], ks = new byte[Chunk];
        byte[] tmp = new byte[Chunk];
        int ksPos = Chunk;
        ulong counter = 0;

        public AesCtrWriter(Stream outS, string password)
        {
            this.outS = outS;
            var salt = new byte[16];
            using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(salt);
            byte[] keys;
            // (mot de passe limité à l'ASCII par l'interface : seul encodage compris par 7-Zip et WinRAR)
            using (var kdf = new Rfc2898DeriveBytes(Encoding.UTF8.GetBytes(password), salt, 1000)) keys = kdf.GetBytes(66);
            var encKey = new byte[32]; var macKey = new byte[32];
            Buffer.BlockCopy(keys, 0, encKey, 0, 32);
            Buffer.BlockCopy(keys, 32, macKey, 0, 32);
            var aes = new AesCryptoServiceProvider { Mode = CipherMode.ECB, Padding = PaddingMode.None, KeySize = 256, Key = encKey };
            ecb = aes.CreateEncryptor();
            hmac = new HMACSHA1(macKey);
            outS.Write(salt, 0, 16);
            outS.Write(keys, 64, 2);   // valeur de vérification du mot de passe
        }

        void Refill()
        {
            for (int i = 0; i < Chunk; i += 16)
            {
                counter++;
                ulong c = counter;
                for (int j = 0; j < 8; j++) { ctrBlocks[i + j] = (byte)c; c >>= 8; }
            }
            ecb.TransformBlock(ctrBlocks, 0, Chunk, ks, 0);
            ksPos = 0;
        }

        public override void Write(byte[] b, int o, int c)
        {
            if (tmp.Length < c) tmp = new byte[c];
            for (int i = 0; i < c; i++)
            {
                if (ksPos == Chunk) Refill();
                tmp[i] = (byte)(b[o + i] ^ ks[ksPos++]);
            }
            hmac.TransformBlock(tmp, 0, c, null, 0);
            outS.Write(tmp, 0, c);
        }

        public void Finish()
        {
            hmac.TransformFinalBlock(new byte[0], 0, 0);
            outS.Write(hmac.Hash, 0, 10);
        }

        public override bool CanRead { get { return false; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return true; } }
        public override long Length { get { throw new NotSupportedException(); } }
        public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
        public override void Flush() { }
        public override int Read(byte[] b, int o, int c) { throw new NotSupportedException(); }
        public override long Seek(long o, SeekOrigin so) { throw new NotSupportedException(); }
        public override void SetLength(long v) { throw new NotSupportedException(); }
    }

    class Crc32
    {
        static readonly uint[] T = Make();
        uint crc = 0xFFFFFFFF;
        static uint[] Make()
        {
            var t = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
                t[i] = c;
            }
            return t;
        }
        public void Update(byte[] b, int o, int n)
        {
            uint c = crc;
            for (int i = o; i < o + n; i++) c = T[(c ^ b[i]) & 0xFF] ^ (c >> 8);
            crc = c;
        }
        public uint Value { get { return crc ^ 0xFFFFFFFF; } }
    }
}
