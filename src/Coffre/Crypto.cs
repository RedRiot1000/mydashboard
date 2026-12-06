using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace MyDashboard.CoffreApp
{
    /// <summary>BLAKE2b (RFC 7693), utilisé par Argon2.</summary>
    public sealed class Blake2b
    {
        static readonly ulong[] IV =
        {
            0x6a09e667f3bcc908UL, 0xbb67ae8584caa73bUL, 0x3c6ef372fe94f82bUL, 0xa54ff53a5f1d36f1UL,
            0x510e527fade682d1UL, 0x9b05688c2b3e6c1fUL, 0x1f83d9abfb41bd6bUL, 0x5be0cd19137e2179UL
        };
        static readonly byte[,] Sigma =
        {
            { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 },
            { 14, 10, 4, 8, 9, 15, 13, 6, 1, 12, 0, 2, 11, 7, 5, 3 },
            { 11, 8, 12, 0, 5, 2, 15, 13, 10, 14, 3, 6, 7, 1, 9, 4 },
            { 7, 9, 3, 1, 13, 12, 11, 14, 2, 6, 5, 10, 4, 0, 15, 8 },
            { 9, 0, 5, 7, 2, 4, 10, 15, 14, 1, 11, 12, 6, 8, 3, 13 },
            { 2, 12, 6, 10, 0, 11, 8, 3, 4, 13, 7, 5, 15, 14, 1, 9 },
            { 12, 5, 1, 15, 14, 13, 4, 10, 0, 7, 6, 3, 9, 2, 8, 11 },
            { 13, 11, 7, 14, 12, 1, 3, 9, 5, 0, 15, 4, 8, 6, 2, 10 },
            { 6, 15, 14, 9, 11, 3, 0, 8, 12, 2, 13, 7, 1, 4, 10, 5 },
            { 10, 2, 8, 4, 7, 6, 1, 5, 15, 11, 9, 14, 3, 12, 13, 0 },
            { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 },
            { 14, 10, 4, 8, 9, 15, 13, 6, 1, 12, 0, 2, 11, 7, 5, 3 }
        };

        readonly ulong[] h = new ulong[8];
        readonly byte[] buf = new byte[128];
        readonly ulong[] m = new ulong[16], v = new ulong[16];
        int len;
        ulong t0, t1;
        readonly int outLen;

        public Blake2b(int outLen)
        {
            if (outLen < 1 || outLen > 64) throw new ArgumentException("outLen");
            this.outLen = outLen;
            Array.Copy(IV, h, 8);
            h[0] ^= 0x01010000UL ^ (ulong)outLen;
        }

        public void Update(byte[] data) { Update(data, 0, data.Length); }

        public void Update(byte[] data, int off, int count)
        {
            while (count > 0)
            {
                if (len == 128) { Count(128); Compress(false); len = 0; }
                int n = Math.Min(128 - len, count);
                Buffer.BlockCopy(data, off, buf, len, n);
                len += n; off += n; count -= n;
            }
        }

        public void UpdateLE32(uint x) { Update(new[] { (byte)x, (byte)(x >> 8), (byte)(x >> 16), (byte)(x >> 24) }); }

        void Count(int n) { t0 += (ulong)n; if (t0 < (ulong)n) t1++; }

        public byte[] Final()
        {
            Count(len);
            for (int i = len; i < 128; i++) buf[i] = 0;
            Compress(true);
            var o = new byte[outLen];
            for (int i = 0; i < outLen; i++) o[i] = (byte)(h[i >> 3] >> (8 * (i & 7)));
            return o;
        }

        static ulong R(ulong x, int n) { return (x >> n) | (x << (64 - n)); }

        void Compress(bool last)
        {
            for (int i = 0; i < 16; i++) m[i] = BitConverter.ToUInt64(buf, i * 8);
            for (int i = 0; i < 8; i++) { v[i] = h[i]; v[i + 8] = IV[i]; }
            v[12] ^= t0; v[13] ^= t1;
            if (last) v[14] = ~v[14];
            for (int r = 0; r < 12; r++)
            {
                G(r, 0, 4, 8, 12, 0); G(r, 1, 5, 9, 13, 2); G(r, 2, 6, 10, 14, 4); G(r, 3, 7, 11, 15, 6);
                G(r, 0, 5, 10, 15, 8); G(r, 1, 6, 11, 12, 10); G(r, 2, 7, 8, 13, 12); G(r, 3, 4, 9, 14, 14);
            }
            for (int i = 0; i < 8; i++) h[i] ^= v[i] ^ v[i + 8];
        }

        void G(int r, int a, int b, int c, int d, int s)
        {
            v[a] = v[a] + v[b] + m[Sigma[r, s]]; v[d] = R(v[d] ^ v[a], 32);
            v[c] = v[c] + v[d]; v[b] = R(v[b] ^ v[c], 24);
            v[a] = v[a] + v[b] + m[Sigma[r, s + 1]]; v[d] = R(v[d] ^ v[a], 16);
            v[c] = v[c] + v[d]; v[b] = R(v[b] ^ v[c], 63);
        }

        public static byte[] Hash(int outLen, params byte[][] parts)
        {
            var b = new Blake2b(outLen);
            foreach (var p in parts) b.Update(p);
            return b.Final();
        }
    }

    /// <summary>Argon2id (RFC 9106, version 0x13), identique à argon2-cffi de CoffreFort. Les voies tournent en parallèle.</summary>
    public static class Argon2id
    {
        const int Words = 128;   // un bloc = 1024 octets = 128 mots de 64 bits

        static byte[] LE32(int x) { return new[] { (byte)x, (byte)(x >> 8), (byte)(x >> 16), (byte)(x >> 24) }; }

        /// <summary>H' : hachage de longueur variable.</summary>
        static byte[] Hp(byte[] x, int T)
        {
            if (T <= 64) return Blake2b.Hash(T, LE32(T), x);
            int r = (T + 31) / 32 - 2;
            var o = new byte[T];
            var v = Blake2b.Hash(64, LE32(T), x);
            Buffer.BlockCopy(v, 0, o, 0, 32);
            for (int i = 1; i < r; i++) { v = Blake2b.Hash(64, v); Buffer.BlockCopy(v, 0, o, i * 32, 32); }
            v = Blake2b.Hash(T - 32 * r, v);
            Buffer.BlockCopy(v, 0, o, r * 32, v.Length);
            return o;
        }

        public static byte[] Hash(byte[] password, byte[] salt, int passes, int memoryKiB, int lanes, int tagLen)
        {
            if (lanes < 1 || passes < 1 || memoryKiB < 8 * lanes) throw new ArgumentException("Paramètres Argon2 invalides");
            var h0 = new Blake2b(64);
            foreach (var x in new[] { lanes, tagLen, memoryKiB, passes, 0x13, 2 }) h0.UpdateLE32((uint)x);
            h0.UpdateLE32((uint)password.Length); h0.Update(password);
            h0.UpdateLE32((uint)salt.Length); h0.Update(salt);
            h0.UpdateLE32(0); h0.UpdateLE32(0);
            var H0 = h0.Final();

            int blocks = 4 * lanes * (memoryKiB / (4 * lanes));
            int laneLen = blocks / lanes, segLen = laneLen / 4;
            var mem = new ulong[(long)blocks * Words];
            try
            {
                var seed = new byte[72];
                Buffer.BlockCopy(H0, 0, seed, 0, 64);
                for (int l = 0; l < lanes; l++)
                    for (int k = 0; k < 2; k++)
                    {
                        Buffer.BlockCopy(LE32(k), 0, seed, 64, 4);
                        Buffer.BlockCopy(LE32(l), 0, seed, 68, 4);
                        var b = Hp(seed, 1024);
                        Buffer.BlockCopy(b, 0, mem, (l * laneLen + k) * 1024, 1024);
                        Array.Clear(b, 0, b.Length);
                    }
                Array.Clear(seed, 0, seed.Length);

                for (int pass = 0; pass < passes; pass++)
                    for (int slice = 0; slice < 4; slice++)
                    {
                        int p = pass, s = slice;
                        if (lanes == 1) FillSegment(mem, p, 0, s, lanes, laneLen, segLen, blocks, passes);
                        else Parallel.For(0, lanes, l => FillSegment(mem, p, l, s, lanes, laneLen, segLen, blocks, passes));
                    }

                var fin = new ulong[Words];
                for (int l = 0; l < lanes; l++)
                {
                    int off = (l * laneLen + laneLen - 1) * Words;
                    for (int i = 0; i < Words; i++) fin[i] ^= mem[off + i];
                }
                var fb = new byte[1024];
                Buffer.BlockCopy(fin, 0, fb, 0, 1024);
                var tag = Hp(fb, tagLen);
                Array.Clear(fb, 0, fb.Length); Array.Clear(fin, 0, fin.Length);
                return tag;
            }
            finally { Array.Clear(mem, 0, mem.Length); Array.Clear(H0, 0, H0.Length); }
        }

        static void FillSegment(ulong[] mem, int pass, int lane, int slice, int lanes, int laneLen, int segLen, int blocks, int passes)
        {
            bool indep = pass == 0 && slice < 2;   // Argon2id : adresses indépendantes des données au début
            var r = new ulong[Words]; var tmp = new ulong[Words];
            ulong[] addr = null, input = null, zero = null;
            if (indep)
            {
                addr = new ulong[Words]; input = new ulong[Words]; zero = new ulong[Words];
                input[0] = (ulong)pass; input[1] = (ulong)lane; input[2] = (ulong)slice; input[3] = (ulong)blocks; input[4] = (ulong)passes; input[5] = 2;
            }
            int start = 0;
            if (pass == 0 && slice == 0) { start = 2; if (indep) NextAddresses(addr, input, zero, r, tmp); }
            int cur = lane * laneLen + slice * segLen + start;
            int prev = cur % laneLen == 0 ? cur + laneLen - 1 : cur - 1;
            for (int i = start; i < segLen; i++, cur++, prev++)
            {
                if (cur % laneLen == 1) prev = cur - 1;
                ulong rnd;
                if (indep)
                {
                    if (i % Words == 0) NextAddresses(addr, input, zero, r, tmp);
                    rnd = addr[i % Words];
                }
                else rnd = mem[(long)prev * Words];
                int refLane = (int)((rnd >> 32) % (ulong)lanes);
                if (pass == 0 && slice == 0) refLane = lane;
                int refIdx = IndexAlpha(pass, slice, i, (uint)rnd, refLane == lane, laneLen, segLen);
                Fill(mem, prev * Words, mem, (refLane * laneLen + refIdx) * Words, mem, cur * Words, pass != 0, r, tmp);
            }
        }

        static int IndexAlpha(int pass, int slice, int index, uint rnd, bool sameLane, int laneLen, int segLen)
        {
            long area;
            if (pass == 0)
            {
                if (slice == 0) area = index - 1;
                else if (sameLane) area = slice * segLen + index - 1;
                else area = slice * segLen + (index == 0 ? -1 : 0);
            }
            else
            {
                if (sameLane) area = laneLen - segLen + index - 1;
                else area = laneLen - segLen + (index == 0 ? -1 : 0);
            }
            ulong rel = rnd;
            rel = (rel * rel) >> 32;
            rel = (ulong)area - 1 - (((ulong)area * rel) >> 32);
            ulong startPos = 0;
            if (pass != 0) startPos = slice == 3 ? 0UL : (ulong)((slice + 1) * segLen);
            return (int)((startPos + rel) % (ulong)laneLen);
        }

        static void NextAddresses(ulong[] addr, ulong[] input, ulong[] zero, ulong[] r, ulong[] tmp)
        {
            input[6]++;
            Fill(zero, 0, input, 0, addr, 0, false, r, tmp);
            Fill(zero, 0, addr, 0, addr, 0, false, r, tmp);
        }

        /// <summary>next = G(prev, ref) (XOR l'ancien contenu de next à partir du 2e passage).</summary>
        static void Fill(ulong[] pa, int po, ulong[] ra, int ro, ulong[] na, int no, bool withXor, ulong[] r, ulong[] tmp)
        {
            for (int i = 0; i < Words; i++) { r[i] = ra[ro + i] ^ pa[po + i]; tmp[i] = r[i]; }
            if (withXor) for (int i = 0; i < Words; i++) tmp[i] ^= na[no + i];
            for (int i = 0; i < 8; i++)
            {
                int b = 16 * i;
                Round(r, b, b + 1, b + 2, b + 3, b + 4, b + 5, b + 6, b + 7, b + 8, b + 9, b + 10, b + 11, b + 12, b + 13, b + 14, b + 15);
            }
            for (int i = 0; i < 8; i++)
            {
                int b = 2 * i;
                Round(r, b, b + 1, b + 16, b + 17, b + 32, b + 33, b + 48, b + 49, b + 64, b + 65, b + 80, b + 81, b + 96, b + 97, b + 112, b + 113);
            }
            for (int i = 0; i < Words; i++) na[no + i] = tmp[i] ^ r[i];
        }

        static void Round(ulong[] v, int i0, int i1, int i2, int i3, int i4, int i5, int i6, int i7, int i8, int i9, int i10, int i11, int i12, int i13, int i14, int i15)
        {
            ulong v0 = v[i0], v1 = v[i1], v2 = v[i2], v3 = v[i3], v4 = v[i4], v5 = v[i5], v6 = v[i6], v7 = v[i7],
                  v8 = v[i8], v9 = v[i9], v10 = v[i10], v11 = v[i11], v12 = v[i12], v13 = v[i13], v14 = v[i14], v15 = v[i15];
            G(ref v0, ref v4, ref v8, ref v12); G(ref v1, ref v5, ref v9, ref v13); G(ref v2, ref v6, ref v10, ref v14); G(ref v3, ref v7, ref v11, ref v15);
            G(ref v0, ref v5, ref v10, ref v15); G(ref v1, ref v6, ref v11, ref v12); G(ref v2, ref v7, ref v8, ref v13); G(ref v3, ref v4, ref v9, ref v14);
            v[i0] = v0; v[i1] = v1; v[i2] = v2; v[i3] = v3; v[i4] = v4; v[i5] = v5; v[i6] = v6; v[i7] = v7;
            v[i8] = v8; v[i9] = v9; v[i10] = v10; v[i11] = v11; v[i12] = v12; v[i13] = v13; v[i14] = v14; v[i15] = v15;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void G(ref ulong a, ref ulong b, ref ulong c, ref ulong d)
        {
            a = a + b + 2 * (ulong)(uint)a * (uint)b; d ^= a; d = (d >> 32) | (d << 32);
            c = c + d + 2 * (ulong)(uint)c * (uint)d; b ^= c; b = (b >> 24) | (b << 40);
            a = a + b + 2 * (ulong)(uint)a * (uint)b; d ^= a; d = (d >> 16) | (d << 48);
            c = c + d + 2 * (ulong)(uint)c * (uint)d; b ^= c; b = (b >> 63) | (b << 1);
        }
    }

    /// <summary>AES-256-GCM par la cryptographie de Windows (CNG). Sortie = chiffré + étiquette de 16 octets, comme AESGCM de Python.</summary>
    public static class AesGcm
    {
        [StructLayout(LayoutKind.Sequential)]
        struct AuthInfo
        {
            public int cbSize, dwInfoVersion;
            public IntPtr pbNonce; public int cbNonce;
            public IntPtr pbAuthData; public int cbAuthData;
            public IntPtr pbTag; public int cbTag;
            public IntPtr pbMacContext; public int cbMacContext;
            public int cbAAD; public ulong cbData; public int dwFlags;
        }

        [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)] static extern uint BCryptOpenAlgorithmProvider(out IntPtr alg, string id, string impl, uint flags);
        [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)] static extern uint BCryptSetProperty(IntPtr obj, string prop, byte[] input, int cb, uint flags);
        [DllImport("bcrypt.dll")] static extern uint BCryptGenerateSymmetricKey(IntPtr alg, out IntPtr key, IntPtr keyObj, int cbKeyObj, byte[] secret, int cbSecret, uint flags);
        [DllImport("bcrypt.dll")] static extern uint BCryptEncrypt(IntPtr key, byte[] input, int cbInput, ref AuthInfo pad, byte[] iv, int cbIv, byte[] output, int cbOutput, out int result, uint flags);
        [DllImport("bcrypt.dll")] static extern uint BCryptDecrypt(IntPtr key, byte[] input, int cbInput, ref AuthInfo pad, byte[] iv, int cbIv, byte[] output, int cbOutput, out int result, uint flags);
        [DllImport("bcrypt.dll")] static extern uint BCryptDestroyKey(IntPtr key);
        [DllImport("bcrypt.dll")] static extern uint BCryptCloseAlgorithmProvider(IntPtr alg, uint flags);
        const uint AuthTagMismatch = 0xC000A002;

        public static byte[] Encrypt(byte[] key, byte[] nonce, byte[] plain, byte[] aad)
        {
            var output = new byte[plain.Length];
            var tag = new byte[16];
            Run(true, key, nonce, plain, aad, output, tag);
            var all = new byte[output.Length + 16];
            Buffer.BlockCopy(output, 0, all, 0, output.Length);
            Buffer.BlockCopy(tag, 0, all, output.Length, 16);
            return all;
        }

        /// <summary>Lève CryptographicException si la clé est fausse ou si les données ont été modifiées.</summary>
        public static byte[] Decrypt(byte[] key, byte[] nonce, byte[] sealedData, byte[] aad)
        {
            if (sealedData.Length < 16) throw new CryptographicException("Données trop courtes.");
            var ct = new byte[sealedData.Length - 16];
            var tag = new byte[16];
            Buffer.BlockCopy(sealedData, 0, ct, 0, ct.Length);
            Buffer.BlockCopy(sealedData, ct.Length, tag, 0, 16);
            var output = new byte[ct.Length];
            Run(false, key, nonce, ct, aad, output, tag);
            return output;
        }

        static void Run(bool enc, byte[] key, byte[] nonce, byte[] input, byte[] aad, byte[] output, byte[] tag)
        {
            if (key.Length != 32 || nonce.Length != 12) throw new ArgumentException("Clé ou nonce de mauvaise taille.");
            IntPtr alg = IntPtr.Zero, k = IntPtr.Zero;
            var hNonce = GCHandle.Alloc(nonce, GCHandleType.Pinned);
            var hTag = GCHandle.Alloc(tag, GCHandleType.Pinned);
            var hAad = aad != null && aad.Length > 0 ? GCHandle.Alloc(aad, GCHandleType.Pinned) : default(GCHandle);
            try
            {
                Check(BCryptOpenAlgorithmProvider(out alg, "AES", null, 0));
                var mode = Encoding.Unicode.GetBytes("ChainingModeGCM\0");
                Check(BCryptSetProperty(alg, "ChainingMode", mode, mode.Length, 0));
                Check(BCryptGenerateSymmetricKey(alg, out k, IntPtr.Zero, 0, key, key.Length, 0));
                var info = new AuthInfo
                {
                    cbSize = Marshal.SizeOf(typeof(AuthInfo)), dwInfoVersion = 1,
                    pbNonce = hNonce.AddrOfPinnedObject(), cbNonce = nonce.Length,
                    pbAuthData = hAad.IsAllocated ? hAad.AddrOfPinnedObject() : IntPtr.Zero, cbAuthData = hAad.IsAllocated ? aad.Length : 0,
                    pbTag = hTag.AddrOfPinnedObject(), cbTag = 16
                };
                int n;
                uint st = enc ? BCryptEncrypt(k, input, input.Length, ref info, null, 0, output, output.Length, out n, 0)
                              : BCryptDecrypt(k, input, input.Length, ref info, null, 0, output, output.Length, out n, 0);
                if (st == AuthTagMismatch) throw new CryptographicException("Clé incorrecte ou données modifiées.");
                Check(st);
            }
            finally
            {
                if (k != IntPtr.Zero) BCryptDestroyKey(k);
                if (alg != IntPtr.Zero) BCryptCloseAlgorithmProvider(alg, 0);
                hNonce.Free(); hTag.Free(); if (hAad.IsAllocated) hAad.Free();
            }
        }

        static void Check(uint st) { if (st != 0) throw new CryptographicException("Chiffrement Windows : erreur 0x" + st.ToString("X8")); }
    }

    /// <summary>JSON « canonique » comme json.dumps(sort_keys=True, separators=(",", ":")) de Python (pour les données authentifiées).</summary>
    public static class Canon
    {
        public static byte[] Bytes(object o) { var sb = new StringBuilder(); Write(sb, o); return Encoding.UTF8.GetBytes(sb.ToString()); }

        static void Write(StringBuilder sb, object o)
        {
            if (o == null) { sb.Append("null"); return; }
            if (o is string) { Str(sb, (string)o); return; }
            if (o is bool) { sb.Append((bool)o ? "true" : "false"); return; }
            if (o is int || o is long || o is short || o is byte || o is uint || o is ulong) { sb.Append(Convert.ToString(o, CultureInfo.InvariantCulture)); return; }
            if (o is decimal || o is double || o is float)
            {
                double d = Convert.ToDouble(o, CultureInfo.InvariantCulture);
                if (d == Math.Floor(d) && Math.Abs(d) < 1e15 && !(o is decimal && ((decimal)o).ToString(CultureInfo.InvariantCulture).Contains("."))) sb.Append(((long)d).ToString(CultureInfo.InvariantCulture));
                else sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
                return;
            }
            var dict = o as IDictionary<string, object>;
            if (dict != null)
            {
                sb.Append('{');
                bool first = true;
                foreach (var k in dict.Keys.OrderBy(x => x, StringComparer.Ordinal))
                {
                    if (!first) sb.Append(','); first = false;
                    Str(sb, k); sb.Append(':'); Write(sb, dict[k]);
                }
                sb.Append('}');
                return;
            }
            var list = o as IEnumerable;
            if (list != null)
            {
                sb.Append('[');
                bool first = true;
                foreach (var x in list) { if (!first) sb.Append(','); first = false; Write(sb, x); }
                sb.Append(']');
                return;
            }
            throw new ArgumentException("Type non pris en charge : " + o.GetType());
        }

        static void Str(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20 || c > 0x7E) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
