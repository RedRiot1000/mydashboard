using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyDashboard.ColisApp
{
    /// <summary>
    /// Petit générateur de QR code (mode octets, correction M, versions 1 à 10 : jusqu'à 213 octets, assez pour une adresse).
    /// Écrit d'après la norme ISO 18004 (même construction que la bibliothèque libre de Nayuki).
    /// </summary>
    public static class Qr
    {
        // [version] = { mots de correction par bloc, blocs groupe 1, données par bloc g1, blocs groupe 2, données par bloc g2 }
        static readonly int[][] TableM = {
            null,
            new[] { 10, 1, 16, 0, 0 }, new[] { 16, 1, 28, 0, 0 }, new[] { 26, 1, 44, 0, 0 }, new[] { 18, 2, 32, 0, 0 }, new[] { 24, 2, 43, 0, 0 },
            new[] { 16, 4, 27, 0, 0 }, new[] { 18, 4, 31, 0, 0 }, new[] { 22, 2, 38, 2, 39 }, new[] { 22, 3, 36, 2, 37 }, new[] { 26, 4, 43, 1, 44 } };
        static readonly int[][] Align = { null, new int[0], new[] { 6, 18 }, new[] { 6, 22 }, new[] { 6, 26 }, new[] { 6, 30 }, new[] { 6, 34 }, new[] { 6, 22, 38 }, new[] { 6, 24, 42 }, new[] { 6, 26, 46 }, new[] { 6, 28, 50 } };

        public static int DataCapacity(int v) { var t = TableM[v]; return t[1] * t[2] + t[3] * t[4]; }

        /// <summary>Matrice [y, x] (true = noir). mask = -1 : le meilleur des 8 motifs.</summary>
        public static bool[,] Encode(string text, int forceMask = -1) { return Encode(Encoding.UTF8.GetBytes(text), forceMask); }

        public static bool[,] Encode(byte[] data, int forceMask = -1)
        {
            int ver = 1;
            while (ver <= 10 && (4 + (ver < 10 ? 8 : 16) + data.Length * 8 + 7) / 8 > DataCapacity(ver)) ver++;
            if (ver > 10) throw new ArgumentException("texte trop long pour le QR code");
            var cw = Codewords(data, ver);
            var full = Interleave(cw, ver);
            int size = ver * 4 + 17;
            var m = new bool[size, size];
            var fn = new bool[size, size];
            DrawFunctions(m, fn, ver);
            DrawData(m, fn, full);
            int best = forceMask, bestScore = int.MaxValue;
            if (best < 0)
                for (int k = 0; k < 8; k++)
                {
                    var t = (bool[,])m.Clone();
                    ApplyMask(t, fn, k); DrawFormat(t, fn, k);
                    int sc = Penalty(t);
                    if (sc < bestScore) { bestScore = sc; best = k; }
                }
            ApplyMask(m, fn, best);
            DrawFormat(m, fn, best);
            return m;
        }

        // ------------------------------------------------------------------ données

        public static byte[] Codewords(byte[] data, int ver)
        {
            var bits = new List<bool>();
            Action<int, int> put = (val, n) => { for (int i = n - 1; i >= 0; i--) bits.Add(((val >> i) & 1) != 0); };
            put(4, 4);
            put(data.Length, ver < 10 ? 8 : 16);
            foreach (var b in data) put(b, 8);
            int cap = DataCapacity(ver) * 8;
            put(0, Math.Min(4, cap - bits.Count));
            while (bits.Count % 8 != 0) bits.Add(false);
            var res = new List<byte>();
            for (int i = 0; i < bits.Count; i += 8) { int v = 0; for (int j = 0; j < 8; j++) v = (v << 1) | (bits[i + j] ? 1 : 0); res.Add((byte)v); }
            for (bool alt = true; res.Count < DataCapacity(ver); alt = !alt) res.Add(alt ? (byte)0xEC : (byte)0x11);
            return res.ToArray();
        }

        static byte[] Interleave(byte[] data, int ver)
        {
            var t = TableM[ver];
            int ecLen = t[0];
            var blocks = new List<byte[]>();
            int pos = 0;
            for (int g = 0; g < 2; g++)
                for (int b = 0; b < t[1 + g * 2]; b++)
                {
                    int len = t[2 + g * 2];
                    var blk = new byte[len]; Array.Copy(data, pos, blk, 0, len); pos += len;
                    blocks.Add(blk);
                }
            var ecs = blocks.Select(b => ReedSolomon(b, ecLen)).ToList();
            var res = new List<byte>();
            int maxLen = blocks.Max(b => b.Length);
            for (int i = 0; i < maxLen; i++) foreach (var b in blocks) if (i < b.Length) res.Add(b[i]);
            for (int i = 0; i < ecLen; i++) foreach (var e in ecs) res.Add(e[i]);
            return res.ToArray();
        }

        static int Mul(int x, int y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--) { z = (z << 1) ^ ((z >> 7) * 0x11D); z ^= ((y >> i) & 1) * x; }
            return z & 0xFF;
        }

        public static byte[] ReedSolomon(byte[] data, int degree)
        {
            // diviseur : produit de (x - α^i), i = 0..degree-1 ; coefficients sans le terme de tête
            var div = new int[degree]; div[degree - 1] = 1;
            int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++) { div[j] = Mul(div[j], root); if (j + 1 < degree) div[j] ^= div[j + 1]; }
                root = Mul(root, 0x02);
            }
            var res = new int[degree];
            foreach (var b in data)
            {
                int factor = b ^ res[0];
                Array.Copy(res, 1, res, 0, degree - 1); res[degree - 1] = 0;
                for (int i = 0; i < degree; i++) res[i] ^= Mul(div[i], factor);
            }
            return res.Select(x => (byte)x).ToArray();
        }

        // ------------------------------------------------------------------ dessin

        static void Set(bool[,] m, bool[,] fn, int x, int y, bool dark) { m[y, x] = dark; fn[y, x] = true; }

        static void DrawFunctions(bool[,] m, bool[,] fn, int ver)
        {
            int size = m.GetLength(0);
            for (int i = 0; i < size; i++) { Set(m, fn, 6, i, i % 2 == 0); Set(m, fn, i, 6, i % 2 == 0); }
            Finder(m, fn, 3, 3); Finder(m, fn, size - 4, 3); Finder(m, fn, 3, size - 4);
            var al = Align[ver];
            for (int i = 0; i < al.Length; i++)
                for (int j = 0; j < al.Length; j++)
                {
                    if ((i == 0 && j == 0) || (i == 0 && j == al.Length - 1) || (i == al.Length - 1 && j == 0)) continue;
                    for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) Set(m, fn, al[i] + dx, al[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
                }
            DrawFormat(m, fn, 0);   // réserve les cases
            if (ver >= 7)
            {
                int rem = ver;
                for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
                long bits = ((long)ver << 12) | (uint)rem;
                for (int i = 0; i < 18; i++)
                {
                    bool bit = ((bits >> i) & 1) != 0;
                    int a = size - 11 + i % 3, b = i / 3;
                    Set(m, fn, a, b, bit); Set(m, fn, b, a, bit);
                }
            }
        }

        static void Finder(bool[,] m, bool[,] fn, int cx, int cy)
        {
            int size = m.GetLength(0);
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int dist = Math.Max(Math.Abs(dx), Math.Abs(dy)), x = cx + dx, y = cy + dy;
                    if (x >= 0 && x < size && y >= 0 && y < size) Set(m, fn, x, y, dist != 2 && dist != 4);
                }
        }

        /// <summary>Bits de format : niveau M (00) + motif, protégés (BCH) puis masqués par 0x5412.</summary>
        public static int FormatBits(int mask)
        {
            int data = (0 << 3) | mask;
            int rem = data;
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            return ((data << 10) | rem) ^ 0x5412;
        }

        static void DrawFormat(bool[,] m, bool[,] fn, int mask)
        {
            int size = m.GetLength(0);
            int bits = FormatBits(mask);
            Func<int, bool> bit = i => ((bits >> i) & 1) != 0;
            for (int i = 0; i <= 5; i++) Set(m, fn, 8, i, bit(i));
            Set(m, fn, 8, 7, bit(6)); Set(m, fn, 8, 8, bit(7)); Set(m, fn, 7, 8, bit(8));
            for (int i = 9; i < 15; i++) Set(m, fn, 14 - i, 8, bit(i));
            for (int i = 0; i < 8; i++) Set(m, fn, size - 1 - i, 8, bit(i));
            for (int i = 8; i < 15; i++) Set(m, fn, 8, size - 15 + i, bit(i));
            Set(m, fn, 8, size - 8, true);
        }

        static void DrawData(bool[,] m, bool[,] fn, byte[] data)
        {
            int size = m.GetLength(0), i = 0;
            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < size; vert++)
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        bool upward = ((right + 1) & 2) == 0;
                        int y = upward ? size - 1 - vert : vert;
                        if (!fn[y, x] && i < data.Length * 8) { m[y, x] = ((data[i >> 3] >> (7 - (i & 7))) & 1) != 0; i++; }
                    }
            }
        }

        static bool MaskAt(int k, int x, int y)
        {
            switch (k)
            {
                case 0: return (x + y) % 2 == 0;
                case 1: return y % 2 == 0;
                case 2: return x % 3 == 0;
                case 3: return (x + y) % 3 == 0;
                case 4: return (x / 3 + y / 2) % 2 == 0;
                case 5: return x * y % 2 + x * y % 3 == 0;
                case 6: return (x * y % 2 + x * y % 3) % 2 == 0;
                default: return ((x + y) % 2 + x * y % 3) % 2 == 0;
            }
        }

        static void ApplyMask(bool[,] m, bool[,] fn, int k)
        {
            int size = m.GetLength(0);
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) if (!fn[y, x] && MaskAt(k, x, y)) m[y, x] = !m[y, x];
        }

        static int Penalty(bool[,] m)
        {
            int size = m.GetLength(0), score = 0, dark = 0;
            for (int pass = 0; pass < 2; pass++)
                for (int a = 0; a < size; a++)
                {
                    int run = 1;
                    for (int b = 1; b <= size; b++)
                    {
                        bool same = b < size && (pass == 0 ? m[a, b] == m[a, b - 1] : m[b, a] == m[b - 1, a]);
                        if (same) run++;
                        else { if (run >= 5) score += 3 + run - 5; run = 1; }
                    }
                    // motif 1:1:3:1:1 avec 4 cases claires d'un côté
                    for (int b = 0; b + 11 <= size; b++)
                    {
                        Func<int, bool> at = k => pass == 0 ? m[a, b + k] : m[b + k, a];
                        bool core = at(0) && !at(1) && at(2) && at(3) && at(4) && !at(5) && at(6);
                        bool c2 = at(4) && !at(5) && at(6) && at(7) && at(8) && !at(9) && at(10);
                        if (core && !at(7) && !at(8) && !at(9) && !at(10)) score += 40;
                        if (c2 && !at(0) && !at(1) && !at(2) && !at(3)) score += 40;
                    }
                }
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    if (m[y, x]) dark++;
                    if (x + 1 < size && y + 1 < size && m[y, x] == m[y, x + 1] && m[y, x] == m[y + 1, x] && m[y, x] == m[y + 1, x + 1]) score += 3;
                }
            int total = size * size;
            int k2 = (Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1;
            return score + Math.Max(0, k2) * 10;
        }

        // ------------------------------------------------------------------ relecture (pour les tests)

        /// <summary>Relit une matrice : format, démasquage, mots de code, vérification Reed-Solomon, texte. null si illisible.</summary>
        public static string Decode(bool[,] src)
        {
            int size = src.GetLength(0), ver = (size - 17) / 4;
            if (ver < 1 || ver > 10) return null;
            int bits = 0;
            for (int i = 0; i <= 5; i++) if (src[i, 8]) bits |= 1 << i;
            if (src[7, 8]) bits |= 1 << 6; if (src[8, 8]) bits |= 1 << 7; if (src[8, 7]) bits |= 1 << 8;
            for (int i = 9; i < 15; i++) if (src[8, 14 - i]) bits |= 1 << i;
            int mask = -1;
            for (int k = 0; k < 8; k++) if (FormatBits(k) == bits) mask = k;
            if (mask < 0) return null;
            var m = (bool[,])src.Clone();
            var fn = new bool[size, size];
            var dummy = new bool[size, size];
            DrawFunctions(dummy, fn, ver);
            ApplyMask(m, fn, mask);
            var raw = new List<byte>();
            int cur = 0, n = 0;
            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < size; vert++)
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j; bool upward = ((right + 1) & 2) == 0; int y = upward ? size - 1 - vert : vert;
                        if (fn[y, x]) continue;
                        cur = (cur << 1) | (m[y, x] ? 1 : 0); n++;
                        if (n == 8) { raw.Add((byte)cur); cur = 0; n = 0; }
                    }
            }
            var t = TableM[ver];
            int nb = t[1] + t[3], ecLen = t[0];
            var lens = Enumerable.Repeat(t[2], t[1]).Concat(Enumerable.Repeat(t[4], t[3])).ToArray();
            var blocks = lens.Select(l => new List<byte>()).ToArray();
            int p = 0;
            for (int i = 0; i < lens.Max(); i++) for (int b = 0; b < nb; b++) if (i < lens[b]) blocks[b].Add(raw[p++]);
            var ecs = lens.Select(l => new List<byte>()).ToArray();
            for (int i = 0; i < ecLen; i++) for (int b = 0; b < nb; b++) ecs[b].Add(raw[p++]);
            for (int b = 0; b < nb; b++) if (!ReedSolomon(blocks[b].ToArray(), ecLen).SequenceEqual(ecs[b])) return null;
            var data = blocks.SelectMany(x => x).ToArray();
            int bi = 0;
            Func<int, int> read = cnt => { int v = 0; for (int i = 0; i < cnt; i++, bi++) v = (v << 1) | ((data[bi >> 3] >> (7 - (bi & 7))) & 1); return v; };
            if (read(4) != 4) return null;
            int len = read(ver < 10 ? 8 : 16);
            var outb = new byte[len];
            for (int i = 0; i < len; i++) outb[i] = (byte)read(8);
            return Encoding.UTF8.GetString(outb);
        }

        // ------------------------------------------------------------------ image

        /// <summary>Image du QR code (modules noirs sur fond blanc, marge de 4 modules).</summary>
        public static BitmapSource Image(bool[,] m, int scale)
        {
            int size = m.GetLength(0), q = 4, px = (size + q * 2) * scale;
            var pix = new byte[px * px];
            for (int i = 0; i < pix.Length; i++) pix[i] = 255;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    if (m[y, x])
                        for (int dy = 0; dy < scale; dy++)
                            for (int dx = 0; dx < scale; dx++) pix[((y + q) * scale + dy) * px + (x + q) * scale + dx] = 0;
            var bmp = BitmapSource.Create(px, px, 96, 96, PixelFormats.Gray8, null, pix, px);
            bmp.Freeze();
            return bmp;
        }
    }
}
