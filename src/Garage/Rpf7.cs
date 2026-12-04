using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace MyDashboard.GarageApp
{
    public class RpfEntry
    {
        public string Name = "";
        public bool IsDir;
        public List<RpfEntry> Children = new List<RpfEntry>();
        // fichier
        public bool IsResource;
        public uint Size;          // binaire : taille compressée (0 = non compressé) ; ressource : taille des données
        public uint Offset;        // en blocs de 512
        public uint USize;         // binaire : taille décompressée
        public uint Enc;           // binaire : drapeau de chiffrement
        public uint SysFlags, GfxFlags;
        // contenu à écrire (nouveau ou remplacé)
        public byte[] NewData;
        public string NewDataFile;
        public long DataLength { get { return IsResource ? Size : (Size != 0 ? Size : USize); } }
    }

    /// Archives RPF7 de GTA V, seulement non chiffrées ou « OPEN » (celles qu'écrit OpenIV dans le dossier mods).
    /// Écriture sur place : les nouvelles données sont ajoutées à la fin, puis la table est réécrite au début.
    public class Rpf7 : IDisposable
    {
        public const uint Magic = 0x52504637, EncOpen = 0x4E45504F;
        const uint DirMark = 0x7FFFFF00;
        const long MaxEnd = 0x7FFFFFL * 512;   // limite des décalages de ressources (~4 Go)
        static readonly uint[] Allowed = { 0, EncOpen };

        public readonly string Path;
        FileStream fs;
        public RpfEntry Root;
        public uint Encryption;
        public bool Dirty;

        Rpf7(string path) { Path = path; }

        /// Lit l'en-tête : null si ce n'est pas une RPF7, sinon le type de chiffrement.
        public static uint? PeekEncryption(string path)
        {
            try
            {
                using (var f = File.OpenRead(path))
                {
                    var b = new byte[16];
                    if (f.Read(b, 0, 16) < 16 || BitConverter.ToUInt32(b, 0) != Magic) return null;
                    return BitConverter.ToUInt32(b, 12);
                }
            }
            catch { return null; }
        }
        public static bool IsEditable(uint? enc) { return enc.HasValue && Allowed.Contains(enc.Value); }

        public static Rpf7 Open(string path, bool write)
        {
            var r = new Rpf7(path);
            r.fs = new FileStream(path, FileMode.Open, write ? FileAccess.ReadWrite : FileAccess.Read, write ? FileShare.None : FileShare.Read);
            try { r.ReadToc(); }
            catch { r.fs.Dispose(); throw; }
            return r;
        }

        /// Crée une archive vide.
        public static void CreateEmpty(string path)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            using (var f = File.Create(path))
            {
                var toc = BuildToc(new RpfEntry { IsDir = true }, EncOpen);
                f.Write(toc, 0, toc.Length);
                f.SetLength(512);
            }
        }

        public void Dispose() { if (fs != null) fs.Dispose(); fs = null; }

        void ReadToc()
        {
            var br = new BinaryReader(fs);
            fs.Position = 0;
            if (br.ReadUInt32() != Magic) throw new GarageException(System.IO.Path.GetFileName(Path) + " n'est pas une archive RPF7.");
            uint count = br.ReadUInt32(), namesLen = br.ReadUInt32();
            Encryption = br.ReadUInt32();
            if (!Allowed.Contains(Encryption))
                throw new GarageException(System.IO.Path.GetFileName(Path) + " est chiffrée (archive d'origine de Rockstar) : Garage ne peut modifier que les copies « OPEN » du dossier mods.");
            if (count == 0 || count > 1000000 || namesLen > 16 * 1024 * 1024) throw new GarageException("Table de l'archive illisible : " + Path);
            var raw = br.ReadBytes((int)(count * 16));
            var names = br.ReadBytes((int)namesLen);
            var list = new RpfEntry[count];
            var dirInfo = new Dictionary<int, KeyValuePair<uint, uint>>();
            for (int i = 0; i < count; i++)
            {
                int o = i * 16;
                uint x = BitConverter.ToUInt32(raw, o + 4);
                var e = new RpfEntry();
                if (x == DirMark)
                {
                    e.IsDir = true;
                    e.Name = Name(names, BitConverter.ToUInt32(raw, o));
                    dirInfo[i] = new KeyValuePair<uint, uint>(BitConverter.ToUInt32(raw, o + 8), BitConverter.ToUInt32(raw, o + 12));
                }
                else if ((x & 0x80000000) == 0)
                {
                    ulong q = BitConverter.ToUInt64(raw, o);
                    e.Name = Name(names, (uint)(q & 0xFFFF));
                    e.Size = (uint)((q >> 16) & 0xFFFFFF);
                    e.Offset = (uint)((q >> 40) & 0xFFFFFF);
                    e.USize = BitConverter.ToUInt32(raw, o + 8);
                    e.Enc = BitConverter.ToUInt32(raw, o + 12);
                }
                else
                {
                    e.IsResource = true;
                    e.Name = Name(names, BitConverter.ToUInt16(raw, o));
                    e.Size = (uint)(raw[o + 2] | raw[o + 3] << 8 | raw[o + 4] << 16);
                    e.Offset = (uint)(raw[o + 5] | raw[o + 6] << 8 | raw[o + 7] << 16) & 0x7FFFFF;
                    e.SysFlags = BitConverter.ToUInt32(raw, o + 8);
                    e.GfxFlags = BitConverter.ToUInt32(raw, o + 12);
                    if (e.Size == 0xFFFFFF) throw new GarageException("Ressource géante non gérée dans " + System.IO.Path.GetFileName(Path) + " (" + e.Name + ").");
                }
                list[i] = e;
            }
            foreach (var kv in dirInfo)
                for (uint j = kv.Value.Key; j < kv.Value.Key + kv.Value.Value && j < count; j++) list[kv.Key].Children.Add(list[j]);
            Root = list[0];
            if (!Root.IsDir) throw new GarageException("Archive invalide : " + Path);
        }

        static string Name(byte[] names, uint off)
        {
            int end = (int)off;
            while (end < names.Length && names[end] != 0) end++;
            return Encoding.ASCII.GetString(names, (int)off, end - (int)off);
        }

        // ------------------------------------------------------------- navigation

        static string[] Split(string inner) { return inner.Replace('/', '\\').Trim('\\').Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries); }

        public RpfEntry Find(string inner)
        {
            var cur = Root;
            foreach (var part in Split(inner))
            {
                if (!cur.IsDir) return null;
                cur = cur.Children.FirstOrDefault(c => c.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
                if (cur == null) return null;
            }
            return cur;
        }

        public IEnumerable<KeyValuePair<string, RpfEntry>> AllFiles()
        {
            var stack = new Stack<KeyValuePair<string, RpfEntry>>();
            stack.Push(new KeyValuePair<string, RpfEntry>("", Root));
            while (stack.Count > 0)
            {
                var kv = stack.Pop();
                foreach (var c in kv.Value.Children)
                {
                    var p = kv.Key.Length == 0 ? c.Name : kv.Key + "\\" + c.Name;
                    if (c.IsDir) stack.Push(new KeyValuePair<string, RpfEntry>(p, c));
                    else yield return new KeyValuePair<string, RpfEntry>(p, c);
                }
            }
        }

        // ------------------------------------------------------------- lecture

        /// Contenu tel qu'on l'aurait en fichier (ressources : avec l'en-tête RSC7).
        public byte[] Read(string inner)
        {
            var e = Find(inner);
            if (e == null || e.IsDir) return null;
            return Read(e);
        }

        public byte[] Read(RpfEntry e)
        {
            var raw = e.NewData ?? (e.NewDataFile != null ? File.ReadAllBytes(e.NewDataFile) : RawData(e));
            if (e.IsResource)
            {
                var res = new byte[16 + raw.Length];
                BitConverter.GetBytes(0x37435352u).CopyTo(res, 0);
                BitConverter.GetBytes((((e.SysFlags >> 28) & 0xF) << 4) | ((e.GfxFlags >> 28) & 0xF)).CopyTo(res, 4);
                BitConverter.GetBytes(e.SysFlags).CopyTo(res, 8);
                BitConverter.GetBytes(e.GfxFlags).CopyTo(res, 12);
                raw.CopyTo(res, 16);
                return res;
            }
            if (e.Enc != 0 && Encryption != EncOpen && Encryption != 0) throw new GarageException("Fichier chiffré : " + e.Name);
            return e.Size != 0 ? Inflate(raw, (int)e.USize) : raw;
        }

        byte[] RawData(RpfEntry e)
        {
            fs.Position = (long)e.Offset * 512;
            var len = (int)e.DataLength;
            var b = new byte[len];
            int got = 0;
            while (got < len) { int n = fs.Read(b, got, len - got); if (n <= 0) throw new GarageException("Archive tronquée : " + Path); got += n; }
            return b;
        }

        /// Copie un fichier de l'archive (brut, non compressé — pour les .rpf imbriquées) vers le disque.
        public void ExtractRaw(RpfEntry e, string dest)
        {
            if (e.NewDataFile != null) { File.Copy(e.NewDataFile, dest, true); return; }
            if (e.NewData != null) { File.WriteAllBytes(dest, e.NewData); return; }
            if (e.IsResource || e.Size != 0) { File.WriteAllBytes(dest, Read(e)); return; }
            fs.Position = (long)e.Offset * 512;
            using (var o = File.Create(dest)) CopyN(fs, o, e.USize);
        }

        static void CopyN(Stream src, Stream dst, long n)
        {
            var buf = new byte[1 << 20];
            while (n > 0)
            {
                int r = src.Read(buf, 0, (int)Math.Min(buf.Length, n));
                if (r <= 0) throw new GarageException("Archive tronquée.");
                dst.Write(buf, 0, r); n -= r;
            }
        }

        static byte[] Inflate(byte[] data, int usize)
        {
            using (var ds = new DeflateStream(new MemoryStream(data), CompressionMode.Decompress))
            {
                var o = new MemoryStream(Math.Max(usize, 16));
                ds.CopyTo(o);
                return o.ToArray();
            }
        }

        static byte[] Deflate(byte[] data)
        {
            var o = new MemoryStream();
            using (var ds = new DeflateStream(o, CompressionLevel.Optimal, true)) ds.Write(data, 0, data.Length);
            return o.ToArray();
        }

        // ------------------------------------------------------------- écriture

        RpfEntry EnsureDir(string[] parts, int count)
        {
            var cur = Root;
            for (int i = 0; i < count; i++)
            {
                var next = cur.Children.FirstOrDefault(c => c.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
                if (next == null) { next = new RpfEntry { IsDir = true, Name = parts[i].ToLowerInvariant() }; cur.Children.Add(next); }
                else if (!next.IsDir) throw new GarageException("« " + parts[i] + " » est un fichier dans l'archive, pas un dossier.");
                cur = next;
            }
            return cur;
        }

        RpfEntry PutEntry(string inner)
        {
            var parts = Split(inner);
            if (parts.Length == 0) throw new GarageException("Chemin vide dans l'archive.");
            var dir = EnsureDir(parts, parts.Length - 1);
            var name = parts[parts.Length - 1];
            var e = dir.Children.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (e != null && e.IsDir) throw new GarageException("« " + inner + " » est un dossier dans l'archive.");
            if (e == null) { e = new RpfEntry { Name = name.ToLowerInvariant() }; dir.Children.Add(e); }
            e.NewData = null; e.NewDataFile = null;
            Dirty = true;
            return e;
        }

        /// Ajoute ou remplace un fichier (contenu « fichier » : les ressources gardent leur en-tête RSC7).
        public void Put(string inner, byte[] content)
        {
            var e = PutEntry(inner);
            if (content.Length >= 16 && BitConverter.ToUInt32(content, 0) == 0x37435352)
            {
                e.IsResource = true;
                e.SysFlags = BitConverter.ToUInt32(content, 8);
                e.GfxFlags = BitConverter.ToUInt32(content, 12);
                var data = new byte[content.Length - 16];
                Buffer.BlockCopy(content, 16, data, 0, data.Length);
                if (data.Length >= 0xFFFFFF) throw new GarageException("Ressource trop grosse (> 16 Mo) : " + inner);
                e.Size = (uint)data.Length; e.USize = 0; e.Enc = 0;
                e.NewData = data;
            }
            else if (inner.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
            {
                e.IsResource = false; e.Size = 0; e.USize = (uint)content.Length; e.Enc = 0; e.NewData = content;
            }
            else
            {
                e.IsResource = false; e.Enc = 0;
                var z = Deflate(content);
                e.USize = (uint)content.Length;
                if (z.Length < content.Length && z.Length < 0xFFFFFF) { e.Size = (uint)z.Length; e.NewData = z; }
                else { e.Size = 0; e.NewData = content; }
            }
        }

        /// Ajoute ou remplace une archive imbriquée à partir d'un fichier (sans tout charger en mémoire).
        public void PutRawFile(string inner, string file)
        {
            var e = PutEntry(inner);
            var len = new FileInfo(file).Length;
            if (len > uint.MaxValue) throw new GarageException("Fichier trop gros : " + inner);
            e.IsResource = false; e.Size = 0; e.USize = (uint)len; e.Enc = 0; e.NewDataFile = file;
        }

        public bool Delete(string inner)
        {
            var parts = Split(inner);
            var cur = Root;
            RpfEntry parent = null;
            foreach (var p in parts)
            {
                parent = cur;
                cur = cur.Children.FirstOrDefault(c => c.Name.Equals(p, StringComparison.OrdinalIgnoreCase));
                if (cur == null) return false;
            }
            parent.Children.Remove(cur);
            Dirty = true;
            return true;
        }

        static IEnumerable<RpfEntry> Flatten(RpfEntry root)
        {
            var q = new Queue<RpfEntry>();
            q.Enqueue(root);
            while (q.Count > 0)
            {
                var d = q.Dequeue();
                yield return d;
                foreach (var c in d.Children) if (c.IsDir) q.Enqueue(c); else yield return c;
            }
        }

        /// Table complète : entrées dans l'ordre « largeur d'abord », enfants triés, noms dédoublonnés.
        public static byte[] BuildToc(RpfEntry root, uint encryption)
        {
            // même disposition qu'OpenIV : chaque dossier reçoit le bloc de ses enfants, puis on descend dans ses sous-dossiers
            var order = new List<RpfEntry> { root };
            var index = new Dictionary<RpfEntry, int>();
            Action<RpfEntry> assign = null;
            assign = d =>
            {
                d.Children.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
                index[d] = order.Count;
                order.AddRange(d.Children);
                foreach (var c in d.Children) if (c.IsDir) assign(c);
            };
            assign(root);
            // noms : parcours « sous-dossiers d'abord, puis fichiers », sans doublons
            var names = new MemoryStream();
            var nameOff = new Dictionary<string, uint>(StringComparer.Ordinal);
            Action<string> emit = n =>
            {
                if (nameOff.ContainsKey(n)) return;
                nameOff[n] = (uint)names.Length;
                var b = Encoding.ASCII.GetBytes(n);
                names.Write(b, 0, b.Length); names.WriteByte(0);
            };
            Action<RpfEntry> visit = null;
            visit = d =>
            {
                foreach (var c in d.Children) if (c.IsDir) { emit(c.Name); visit(c); }
                foreach (var c in d.Children) if (!c.IsDir) emit(c.Name);
            };
            emit(root.Name);
            visit(root);
            if (names.Length > 0xFFFF) throw new GarageException("Trop de noms dans l'archive (limite du format).");
            while (names.Length % 16 != 0) names.WriteByte(0);

            var o = new MemoryStream();
            var w = new BinaryWriter(o);
            w.Write(Magic); w.Write((uint)order.Count); w.Write((uint)names.Length); w.Write(encryption);
            foreach (var e in order)
            {
                uint no = nameOff[e.Name];
                if (e.IsDir)
                {
                    w.Write(no); w.Write(DirMark); w.Write((uint)index[e]); w.Write((uint)e.Children.Count);
                }
                else if (!e.IsResource)
                {
                    ulong v = no | ((ulong)(e.Size & 0xFFFFFF) << 16) | ((ulong)(e.Offset & 0xFFFFFF) << 40);
                    w.Write(v); w.Write(e.USize); w.Write(e.Enc);
                }
                else
                {
                    w.Write((ushort)no);
                    w.Write((byte)(e.Size & 0xFF)); w.Write((byte)((e.Size >> 8) & 0xFF)); w.Write((byte)((e.Size >> 16) & 0xFF));
                    w.Write((byte)(e.Offset & 0xFF)); w.Write((byte)((e.Offset >> 8) & 0xFF)); w.Write((byte)(((e.Offset >> 16) & 0x7F) | 0x80));
                    w.Write(e.SysFlags); w.Write(e.GfxFlags);
                }
            }
            w.Write(names.ToArray());
            return o.ToArray();
        }

        /// Relit la table et la reconstruit : sert à vérifier que le format est bien compris.
        public byte[] OriginalToc()
        {
            fs.Position = 0;
            var br = new BinaryReader(fs);
            br.ReadUInt32(); uint count = br.ReadUInt32(), namesLen = br.ReadUInt32();
            fs.Position = 0;
            return br.ReadBytes((int)(16 + count * 16 + namesLen));
        }

        public void Save()
        {
            if (!Dirty) return;
            var all = Flatten(Root).Where(e => !e.IsDir).ToList();
            var toc = BuildToc(Root, Encryption);
            long tocEnd = Align(toc.Length);
            long end = Align(fs.Length);
            long pending = all.Where(e => e.NewData != null || e.NewDataFile != null).Sum(e => Align(e.DataLength));
            pending += all.Where(e => e.NewData == null && e.NewDataFile == null && (long)e.Offset * 512 < tocEnd).Sum(e => Align(e.DataLength));
            if (end + pending >= MaxEnd) { Compact(all); return; }

            // 1) données qui gênent la table agrandie : déplacées à la fin
            foreach (var e in all.Where(x => x.NewData == null && x.NewDataFile == null && (long)x.Offset * 512 < tocEnd).ToList())
            {
                var raw = RawData(e);
                e.Offset = (uint)(end / 512);
                fs.Position = end; fs.Write(raw, 0, raw.Length);
                end = Align(end + raw.Length);
            }
            // 2) nouvelles données à la fin
            foreach (var e in all.Where(x => x.NewData != null || x.NewDataFile != null))
            {
                fs.Position = end;
                if (e.NewData != null) fs.Write(e.NewData, 0, e.NewData.Length);
                else using (var src = File.OpenRead(e.NewDataFile)) src.CopyTo(fs);
                e.Offset = (uint)(end / 512);
                end = Align(end + e.DataLength);
                e.NewData = null; e.NewDataFile = null;
            }
            if (fs.Length < end) fs.SetLength(end);
            fs.Flush(true);
            // 3) la table en dernier
            toc = BuildToc(Root, Encryption);
            fs.Position = 0; fs.Write(toc, 0, toc.Length);
            fs.Flush(true);
            Dirty = false;
        }

        /// Réécrit toute l'archive sans les données mortes (quand elle approche de la limite de 4 Go).
        void Compact(List<RpfEntry> all)
        {
            var tmp = Path + ".garage-tmp";
            var tocLen = Align(BuildToc(Root, Encryption).Length);
            try
            {
            using (var o = new FileStream(tmp, FileMode.Create, FileAccess.Write))
            {
                long pos = tocLen;
                foreach (var e in all)
                {
                    o.Position = pos;
                    if (e.NewData != null) o.Write(e.NewData, 0, e.NewData.Length);
                    else if (e.NewDataFile != null) using (var src = File.OpenRead(e.NewDataFile)) src.CopyTo(o);
                    else { fs.Position = (long)e.Offset * 512; CopyN(fs, o, e.DataLength); }
                    e.Offset = (uint)(pos / 512);
                    pos = Align(pos + e.DataLength);
                    if (pos >= MaxEnd) throw new GarageException("L'archive dépasserait 4 Go.");
                }
                o.SetLength(pos);
                var toc = BuildToc(Root, Encryption);
                o.Position = 0; o.Write(toc, 0, toc.Length);
            }
            }
            catch { try { File.Delete(tmp); } catch { } throw; }   // disque plein… : l'archive d'origine n'a pas été touchée
            foreach (var e in all) { e.NewData = null; e.NewDataFile = null; }
            fs.Dispose();
            // remplacement d'un coup (même disque) : une coupure ne laisse jamais une archive à moitié copiée
            File.Replace(tmp, Path, null);
            fs = new FileStream(Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            Dirty = false;
        }

        static long Align(long v) { return (v + 511) / 512 * 512; }
    }
}
