using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace MyDashboard
{
    /// <summary>Signature des mises à jour. Chaque version publiée est signée sur le PC de l'auteur, avec une clé qui ne va jamais sur GitHub :
    /// même quelqu'un qui prendrait le contrôle du compte GitHub ne pourrait pas faire installer un faux MyDashboard.
    /// La signature est publiée dans le dépôt (signatures/MyDashboard-X.Y.Z.sig) et vérifiée avant de remplacer l'exe.</summary>
    public static class Sign
    {
        // clé publique (la clé privée reste sur le PC de l'auteur, hors du dépôt)
        public const string PublicKey = "<RSAKeyValue><Modulus>r4yCE3p2v5ZM6KFF5U+eXlHYp2HAzyZw6YuAIURy/RjpQDSKFWPHa7qNcg49Wmv6KroMLe4OosiqQEMYE8/TCXB9ta3VsF9Sdhr179+4aIlxzDOe0ymtGRdux/gJWinVQD3CJMyrpk9x99r5g0ZW8GN+cgIoUY/xk+t4gwWPgsLnyDCxXDupU7gEzoT7Hu0Bcer3IcCwV/4osUQ3rbTpZwk5tkngBF+7zTmf/7jCjTXARUSRgXd4mjmUQVGV9fWh6UV5gCG82SvcBYMgxvA3vKPvDPFzbfEm1CajuqF/1EJkocZAxSs9rgtpL9U0AkSS4faUI//u4z4WTF5lgAPD/oN7vxiodsOR6iksTiohe4pi11HhOnfijge3EXOTICRUN+xHimN+GVHCmgAYP67dhbM8nfG2z1bLH5JFtSXHqkjdSu/BHSlxnMqxrF6v00XJMUbHKr6WUm6H4bVqn/qJzLabvlkSwQHpKVzMk2zkQuWQaN5i3NZmqkd0VFlnfUJ5</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";

        public static string Url(string version) { return "https://raw.githubusercontent.com/" + AppInfo.Repo + "/main/signatures/MyDashboard-" + version + ".sig"; }

        /// <summary>Ce qui est signé : le nom, la version et l'empreinte du fichier (une signature ne peut pas servir pour une autre version).</summary>
        static byte[] Message(byte[] file, string version)
        {
            string hex;
            using (var sha = SHA256.Create()) hex = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
            return Encoding.UTF8.GetBytes("MyDashboard.exe|" + version + "|" + hex);
        }

        public static string Make(byte[] file, string version, string privateKeyXml)
        {
            using (var rsa = new RSACryptoServiceProvider())
            {
                rsa.PersistKeyInCsp = false;
                rsa.FromXmlString(privateKeyXml);
                return Convert.ToBase64String(rsa.SignData(Message(file, version), CryptoConfig.MapNameToOID("SHA256")));
            }
        }

        public static bool Verify(byte[] file, string version, string signature, string publicKeyXml = PublicKey)
        {
            try
            {
                if (string.IsNullOrEmpty(signature)) return false;
                var sig = Convert.FromBase64String(signature.Trim());
                using (var rsa = new RSACryptoServiceProvider())
                {
                    rsa.PersistKeyInCsp = false;
                    rsa.FromXmlString(publicKeyXml);
                    return rsa.VerifyData(Message(file, version), CryptoConfig.MapNameToOID("SHA256"), sig);
                }
            }
            catch { return false; }
        }

        /// <summary>--signer exe version cle-privee sortie : signe une version publiée (sur le PC de l'auteur seulement).</summary>
        public static int RunSign(string exe, string version, string keyFile, string output)
        {
            var file = File.ReadAllBytes(exe);
            var sig = Make(file, version, File.ReadAllText(keyFile));
            if (!Verify(file, version, sig)) { File.WriteAllText(output + ".erreur.txt", "La clé privée ne correspond pas à la clé publique du logiciel."); return 2; }
            File.WriteAllText(output, sig + "\n", new UTF8Encoding(false));
            return 0;
        }

        /// <summary>--signature-test rapport [cle-privee] : signer, vérifier, refuser tout ce qui a été touché.</summary>
        public static void Test(string report, string keyFile)
        {
            var sb = new StringBuilder(); int ok = 0, n = 0;
            Action<bool, string> check = (c, name) => { n++; if (c) ok++; sb.AppendLine((c ? "OK    " : "ÉCHEC ") + name); };
            try
            {
                string priv, pub;
                using (var r = new RSACryptoServiceProvider(3072)) { r.PersistKeyInCsp = false; priv = r.ToXmlString(true); pub = r.ToXmlString(false); }
                var file = new byte[50000]; new Random(4).NextBytes(file); file[0] = (byte)'M'; file[1] = (byte)'Z';
                var sig = Make(file, "1.2.3", priv);
                check(Verify(file, "1.2.3", sig, pub), "Une version signée est acceptée");
                var bad = (byte[])file.Clone(); bad[30000] ^= 1;
                check(!Verify(bad, "1.2.3", sig, pub), "Un seul octet changé dans l'exe : refusé");
                check(!Verify(file, "1.2.4", sig, pub), "La signature d'une autre version : refusée");
                check(!Verify(file, "1.2.3", "", pub) && !Verify(file, "1.2.3", "pas une signature", pub) && !Verify(file, "1.2.3", Convert.ToBase64String(new byte[384]), pub), "Signature absente ou fausse : refusée");
                string otherPriv; using (var r = new RSACryptoServiceProvider(3072)) { r.PersistKeyInCsp = false; otherPriv = r.ToXmlString(true); }
                check(!Verify(file, "1.2.3", Make(file, "1.2.3", otherPriv), pub), "Signé avec une autre clé (celle d'un pirate) : refusé");
                check(!Verify(file, "1.2.3", sig), "La clé de test n'est pas celle du logiciel");
                check(Url("0.9.6") == "https://raw.githubusercontent.com/" + AppInfo.Repo + "/main/signatures/MyDashboard-0.9.6.sig", "Adresse de la signature dans le dépôt");
                if (!string.IsNullOrEmpty(keyFile) && File.Exists(keyFile))
                    check(Verify(file, "9.9.9", Make(file, "9.9.9", File.ReadAllText(keyFile))), "La vraie clé privée correspond à la clé publique du logiciel");
            }
            catch (Exception ex) { check(false, "EXCEPTION " + ex); }
            sb.AppendLine(ok + "/" + n);
            File.WriteAllText(report, sb.ToString(), new UTF8Encoding(true));
        }
    }
}
