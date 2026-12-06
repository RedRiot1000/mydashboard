using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace MyDashboard.ColisApp
{
    /// <summary>--telephone-test &lt;rapport&gt; &lt;dossier&gt; : QR code (norme + relecture) et serveur (page, téléchargement, reprise, envoi depuis le téléphone).</summary>
    public static class PhoneTest
    {
        public static void Run(string outFile, string dir)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            try
            {
                // ---- QR : valeurs de la norme
                var rs = Qr.ReedSolomon(new byte[] { 32, 91, 11, 120, 209, 114, 220, 77, 67, 64, 236, 17, 236, 17, 236, 17 }, 10);
                check(rs.SequenceEqual(new byte[] { 196, 35, 39, 119, 235, 215, 231, 226, 93, 23 }), "Reed-Solomon : exemple « HELLO WORLD » 1-M (thonky)");
                check(Convert.ToString(Qr.FormatBits(0), 2).PadLeft(15, '0') == "101010000010010" && Convert.ToString(Qr.FormatBits(1), 2).PadLeft(15, '0') == "101000100100101", "Bits de format M (motifs 0 et 1) conformes à la table");
                var cw = Qr.Codewords(Encoding.ASCII.GetBytes("ab"), 1);
                check(cw.Length == 16 && cw[0] == 0x40 && cw[1] == 0x26 && cw[2] == 0x16 && cw[3] == 0x20 && cw[4] == 0xEC && cw[5] == 0x11, "Données en mode octets : en-tête, longueur, remplissage EC/11");
                // ---- relecture de QR de toutes tailles et tous motifs
                var rnd = new Random(3);
                int good = 0, total = 0;
                foreach (int len in new[] { 1, 10, 14, 26, 40, 60, 84, 106, 122, 152, 180, 213 })
                    for (int mask = 0; mask < 8; mask++)
                    {
                        var s = new string(Enumerable.Range(0, len).Select(k => "abcdefghijklmnopqrstuvwxyz0123456789:/."[rnd.Next(39)]).ToArray());
                        var m = Qr.Encode(s, mask);
                        total++;
                        if (Qr.Decode(m) == s) good++;
                    }
                check(good == total, "Relecture : " + good + "/" + total + " QR codes (1 à 213 caractères, versions 1 à 10, 8 motifs)");
                var url = "http://192.168.1.23:8765/k7Hq2mXa9pLw";
                var best = Qr.Encode(url);
                check(Qr.Decode(best) == url && best.GetLength(0) == 29, "Adresse de partage → QR version 3 (29×29), relu à l'identique");

                // ---- serveur
                Directory.CreateDirectory(dir);
                var recv = Path.Combine(dir, "recus");
                if (Directory.Exists(recv)) foreach (var f in Directory.GetFiles(recv)) File.Delete(f);
                PhoneShare.ReceiveDirOverride = recv;
                var a = Path.Combine(dir, "photo été.bin");
                var data = new byte[3 * 1024 * 1024 + 123]; rnd.NextBytes(data);
                File.WriteAllBytes(a, data);
                PhoneShare.SetFiles(new[] { a });
                PhoneShare.Start();
                check(PhoneShare.Running && PhoneShare.Url.StartsWith("http://" + PhoneShare.Ip + ":"), "Partage lancé : " + PhoneShare.Url.Replace(PhoneShare.Token, "<jeton>"));
                var wc = new WebClient();
                var page = Encoding.UTF8.GetString(wc.DownloadData(PhoneShare.Url));
                check(page.Contains("photo été.bin") && page.Contains("/f/0") && page.Contains("Envoyer vers le PC"), "Page du téléphone : fichier listé + envoi vers le PC");
                int code = 0;
                try { wc.DownloadData("http://" + PhoneShare.Ip + ":" + PhoneShare.Port + "/mauvais"); } catch (WebException ex) { code = (int)((HttpWebResponse)ex.Response).StatusCode; }
                check(code == 404, "Sans le bon jeton → refusé (404)");
                var t = DateTime.Now;
                var got = wc.DownloadData(PhoneShare.Url + "/f/0");
                double secs = (DateTime.Now - t).TotalSeconds;
                check(got.SequenceEqual(data) && wc.ResponseHeaders["Content-Disposition"].Contains("filename*=UTF-8''photo%20%C3%A9t%C3%A9.bin"), "Téléchargement identique (3 Mo en " + secs.ToString("0.00") + " s), nom accentué gardé");
                var rq = (HttpWebRequest)WebRequest.Create(PhoneShare.Url + "/f/0");
                rq.AddRange(1000000);
                using (var resp = (HttpWebResponse)rq.GetResponse())
                using (var ms = new MemoryStream())
                {
                    resp.GetResponseStream().CopyTo(ms);
                    check((int)resp.StatusCode == 206 && ms.ToArray().SequenceEqual(data.Skip(1000000)), "Reprise d'un téléchargement coupé (Range) → 206, bons octets");
                }
                System.Threading.Thread.Sleep(300);
                check(PhoneShare.Files[0].Downloads >= 1, "Téléchargement compté (" + PhoneShare.Files[0].Downloads + ")");

                // envoi depuis le téléphone : 2 fichiers, dont un piégé (contient des bouts de séparateur)
                string boundary = "----WebKitFormBoundaryAbC123";
                var up1 = new byte[2 * 1024 * 1024]; rnd.NextBytes(up1);
                var trap = Encoding.ASCII.GetBytes("\r\n--\r\n------WebKitFormBoundary\r\n--" + boundary.Substring(0, 10));
                Array.Copy(trap, 0, up1, 777, trap.Length);
                var up2 = Encoding.UTF8.GetBytes("bonjour\r\n");
                var body = new MemoryStream();
                Action<string> w = x => { var b = Encoding.UTF8.GetBytes(x); body.Write(b, 0, b.Length); };
                w("--" + boundary + "\r\nContent-Disposition: form-data; name=\"f\"; filename=\"VID_0001.mp4\"\r\nContent-Type: video/mp4\r\n\r\n"); body.Write(up1, 0, up1.Length);
                w("\r\n--" + boundary + "\r\nContent-Disposition: form-data; name=\"f\"; filename=\"note éà.txt\"\r\nContent-Type: text/plain\r\n\r\n"); body.Write(up2, 0, up2.Length);
                w("\r\n--" + boundary + "--\r\n");
                var post = (HttpWebRequest)WebRequest.Create(PhoneShare.Url + "/up");
                post.Method = "POST"; post.ContentType = "multipart/form-data; boundary=" + boundary; post.AllowAutoRedirect = false;
                var bb = body.ToArray(); post.ContentLength = bb.Length;
                using (var rs2 = post.GetRequestStream()) rs2.Write(bb, 0, bb.Length);
                using (var resp = (HttpWebResponse)post.GetResponse())
                    check((int)resp.StatusCode == 303 && resp.Headers["Location"].EndsWith("?recu=2"), "Envoi depuis le téléphone → « 2 fichiers reçus »");
                var f1 = Path.Combine(recv, "VID_0001.mp4"); var f2 = Path.Combine(recv, "note éà.txt");
                check(File.Exists(f1) && File.ReadAllBytes(f1).SequenceEqual(up1), "Vidéo reçue identique (2 Mo, malgré les faux séparateurs dedans)");
                check(File.Exists(f2) && File.ReadAllBytes(f2).SequenceEqual(up2), "Texte reçu identique, nom accentué gardé");
                check(!Directory.GetFiles(recv, "*.partiel").Any(), "Aucun fichier « .partiel » qui traîne");
                // même nom renvoyé → pas d'écrasement
                post = (HttpWebRequest)WebRequest.Create(PhoneShare.Url + "/up");
                post.Method = "POST"; post.ContentType = "multipart/form-data; boundary=" + boundary; post.AllowAutoRedirect = false; post.ContentLength = bb.Length;
                using (var rs3 = post.GetRequestStream()) rs3.Write(bb, 0, bb.Length);
                using (var resp = (HttpWebResponse)post.GetResponse()) { }
                check(File.Exists(Path.Combine(recv, "VID_0001 (2).mp4")), "Même nom renvoyé → « VID_0001 (2).mp4 », rien d'écrasé");
                check(PhoneShare.LocalAddress(IPAddress.Parse("192.168.1.40")) && PhoneShare.LocalAddress(IPAddress.Parse("10.0.0.5")) && !PhoneShare.LocalAddress(IPAddress.Parse("8.8.8.8")), "Seuls les appareils du réseau local sont servis");
                PhoneShare.IdleStop = TimeSpan.FromSeconds(1);
                System.Threading.Thread.Sleep(1600);
                check(!PhoneShare.Running, "Arrêt tout seul après un temps sans activité");
                PhoneShare.Stop();
                File.Delete(a);
                foreach (var f in Directory.GetFiles(recv)) File.Delete(f);
                Directory.Delete(recv);
            }
            catch (Exception ex) { ko++; sb.AppendLine("EXCEPTION " + ex); }
            PhoneShare.Stop();
            File.WriteAllText(outFile, ok + " OK, " + ko + " échec(s)\r\n\r\n" + sb, new UTF8Encoding(false));
        }
    }
}
