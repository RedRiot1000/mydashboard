using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace MyDashboard.CoffreApp
{
    /// <summary>Une clé de double authentification lue (clé secrète seule ou lien otpauth://).</summary>
    public class OtpKey
    {
        public byte[] Secret;
        public int Digits = 6, Period = 30;
        public string Algo = "SHA1";
        public string Issuer = "", Account = "";
    }

    /// <summary>
    /// Codes de double authentification (TOTP, RFC 6238), comme Google Authenticator : calculés ici à partir de la clé, sans Internet.
    /// Facultatif, compte par compte.
    /// </summary>
    public static class Otp
    {
        const string B32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

        public static byte[] Base32(string s)
        {
            s = (s ?? "").ToUpperInvariant().Replace(" ", "").Replace("-", "").TrimEnd('=');
            if (s.Length == 0) return null;
            var res = new List<byte>();
            int buf = 0, bits = 0;
            foreach (char c in s)
            {
                int v = B32.IndexOf(c);
                if (v < 0) return null;
                buf = (buf << 5) | v; bits += 5;
                if (bits >= 8) { bits -= 8; res.Add((byte)((buf >> bits) & 0xFF)); }
            }
            return res.ToArray();
        }

        static string Param(string query, string name)
        {
            foreach (var p in query.Split('&'))
            {
                int i = p.IndexOf('=');
                if (i > 0 && string.Equals(p.Substring(0, i), name, StringComparison.OrdinalIgnoreCase)) return Uri.UnescapeDataString(p.Substring(i + 1).Replace('+', ' '));
            }
            return null;
        }

        /// <summary>Lit une clé ; null si ce n'en est pas une (why dit pourquoi).</summary>
        public static OtpKey Parse(string text, out string why)
        {
            why = null;
            text = (text ?? "").Trim();
            if (text.Length == 0) { why = "vide"; return null; }
            var k = new OtpKey();
            if (text.StartsWith("otpauth://", StringComparison.OrdinalIgnoreCase))
            {
                var rest = text.Substring(10);
                if (rest.StartsWith("hotp", StringComparison.OrdinalIgnoreCase)) { why = "codes à compteur (HOTP) pas pris en charge, seulement ceux qui changent toutes les 30 s"; return null; }
                if (!rest.StartsWith("totp/", StringComparison.OrdinalIgnoreCase)) { why = "lien otpauth:// inconnu"; return null; }
                rest = rest.Substring(5);
                int q = rest.IndexOf('?');
                string label = Uri.UnescapeDataString(q >= 0 ? rest.Substring(0, q) : rest), query = q >= 0 ? rest.Substring(q + 1) : "";
                int colon = label.IndexOf(':');
                if (colon >= 0) { k.Issuer = label.Substring(0, colon).Trim(); k.Account = label.Substring(colon + 1).Trim(); } else k.Account = label.Trim();
                var iss = Param(query, "issuer"); if (!string.IsNullOrEmpty(iss)) k.Issuer = iss;
                k.Secret = Base32(Param(query, "secret"));
                int n;
                if (int.TryParse(Param(query, "digits"), out n)) k.Digits = n;
                if (int.TryParse(Param(query, "period"), out n)) k.Period = n;
                var a = Param(query, "algorithm"); if (!string.IsNullOrEmpty(a)) k.Algo = a.ToUpperInvariant();
            }
            else k.Secret = Base32(text);
            if (k.Secret == null || k.Secret.Length < 5) { why = "ce n'est pas une clé : il faut les lettres A à Z et chiffres 2 à 7 donnés par le site (ou un lien otpauth://)"; return null; }
            if (k.Digits < 6 || k.Digits > 8) { why = "nombre de chiffres bizarre (" + k.Digits + ")"; return null; }
            if (k.Period < 10 || k.Period > 300) { why = "durée bizarre (" + k.Period + " s)"; return null; }
            if (k.Algo != "SHA1" && k.Algo != "SHA256" && k.Algo != "SHA512") { why = "algorithme inconnu (" + k.Algo + ")"; return null; }
            return k;
        }

        public static OtpKey Parse(string text) { string w; return Parse(text, out w); }

        static long Unix(DateTime utc) { return (long)Math.Floor((utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds); }

        /// <summary>Le code à l'instant donné (UTC).</summary>
        public static string Code(OtpKey k, DateTime utc)
        {
            long counter = Unix(utc) / k.Period;
            var msg = new byte[8];
            for (int i = 7; i >= 0; i--) { msg[i] = (byte)(counter & 0xFF); counter >>= 8; }
            HMAC h = k.Algo == "SHA256" ? (HMAC)new HMACSHA256(k.Secret) : k.Algo == "SHA512" ? (HMAC)new HMACSHA512(k.Secret) : new HMACSHA1(k.Secret);
            byte[] hash;
            using (h) hash = h.ComputeHash(msg);
            int off = hash[hash.Length - 1] & 0x0F;
            int bin = ((hash[off] & 0x7F) << 24) | (hash[off + 1] << 16) | (hash[off + 2] << 8) | hash[off + 3];
            int mod = 1; for (int i = 0; i < k.Digits; i++) mod *= 10;
            return (bin % mod).ToString(new string('0', k.Digits));
        }

        public static string Now(OtpKey k) { return Code(k, DateTime.UtcNow); }

        /// <summary>Secondes avant le code suivant.</summary>
        public static int Left(OtpKey k) { return k.Period - (int)(Unix(DateTime.UtcNow) % k.Period); }

        /// <summary>« 123 456 » plus lisible.</summary>
        public static string Pretty(string code)
        {
            if (code.Length == 6) return code.Substring(0, 3) + " " + code.Substring(3);
            if (code.Length == 8) return code.Substring(0, 4) + " " + code.Substring(4);
            return code;
        }
    }
}
