using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace MyDashboard.ColisApp
{
    public class Service
    {
        public string Id, Name, Blurb;
        public long MaxBytes;          // 0 = pas de limite connue
        public string[] Expiries;      // durées au choix (null = fixée par le service)
        public bool Permanent;
    }

    /// <summary>Permet d'annuler un envoi en cours depuis un autre fil.</summary>
    public class UploadHandle
    {
        public volatile bool Cancelled;
        public volatile HttpWebRequest Request;
        public void Cancel()
        {
            Cancelled = true;
            var r = Request;
            if (r != null) try { r.Abort(); } catch { }
        }
    }

    public static class Uploader
    {
        public static readonly Service[] Services =
        {
            new Service { Id = "gofile", Name = "Gofile", MaxBytes = 0,
                Blurb = "Pas de limite de taille. Le lien reste actif tant que le fichier est téléchargé de temps en temps." },
            new Service { Id = "litterbox", Name = "Litterbox", MaxBytes = 1000L * 1000 * 1000, Expiries = new[] { "1h", "12h", "24h", "72h" },
                Blurb = "Jusqu'à 1 Go. Le fichier s'efface tout seul après la durée choisie." },
            new Service { Id = "catbox", Name = "Catbox", MaxBytes = 200L * 1000 * 1000, Permanent = true,
                Blurb = "Jusqu'à 200 Mo. Lien permanent." },
        };

        public static Service Get(string id)
        {
            foreach (var s in Services) if (s.Id == id) return s;
            return Services[0];
        }

        static Uploader()
        {
            // .NET Framework : forcer TLS 1.2 (+ 1.3 si dispo)
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)(3072 | 12288); }
            catch { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; }
            ServicePointManager.Expect100Continue = false;
            ServicePointManager.DefaultConnectionLimit = 8;
        }

        /// <summary>Envoie le fichier et renvoie le lien de partage. Lève une exception claire en cas d'échec.</summary>
        public static string Upload(Service s, string path, string expiry, Action<long, long> progress, UploadHandle h)
        {
            long size = new FileInfo(path).Length;
            if (s.MaxBytes > 0 && size > s.MaxBytes)
                throw new Exception(s.Name + " refuse les fichiers de plus de " + Fmt.Size(s.MaxBytes) + ".");

            string resp;
            switch (s.Id)
            {
                case "gofile":
                    resp = Post("https://upload.gofile.io/uploadfile", null, "file", path, progress, h);
                    var json = new JavaScriptSerializer().DeserializeObject(resp) as Dictionary<string, object>;
                    if (json == null || !"ok".Equals(json["status"] as string))
                        throw new Exception("Gofile a répondu : " + Short(resp));
                    var data = json["data"] as Dictionary<string, object>;
                    var page = data != null && data.ContainsKey("downloadPage") ? data["downloadPage"] as string : null;
                    if (string.IsNullOrEmpty(page)) throw new Exception("Gofile n'a pas renvoyé de lien.");
                    if (!page.Trim().StartsWith("https://") || !Links.IsWeb(page)) throw new Exception("Gofile a répondu : " + Short(page));
                    return page.Trim();

                case "litterbox":
                    resp = Post("https://litterbox.catbox.moe/resources/internals/api.php",
                        new Dictionary<string, string> { { "reqtype", "fileupload" }, { "time", expiry ?? "72h" } },
                        "fileToUpload", path, progress, h);
                    return CheckUrl(s, resp);

                case "catbox":
                    resp = Post("https://catbox.moe/user/api.php",
                        new Dictionary<string, string> { { "reqtype", "fileupload" } },
                        "fileToUpload", path, progress, h);
                    return CheckUrl(s, resp);
            }
            throw new Exception("Service inconnu.");
        }

        static string CheckUrl(Service s, string resp)
        {
            resp = (resp ?? "").Trim();
            if (!resp.StartsWith("https://")) throw new Exception(s.Name + " a répondu : " + Short(resp));
            return resp;
        }

        static string Short(string s)
        {
            s = (s ?? "").Trim();
            if (s.Length == 0) return "(réponse vide)";
            return s.Length > 160 ? s.Substring(0, 160) + "…" : s;
        }

        static string Post(string url, Dictionary<string, string> fields, string fileField, string path,
                            Action<long, long> progress, UploadHandle h)
        {
            string boundary = "----Colis" + Guid.NewGuid().ToString("N");
            var head = new StringBuilder();
            if (fields != null)
                foreach (var kv in fields)
                    head.Append("--").Append(boundary).Append("\r\n")
                        .Append("Content-Disposition: form-data; name=\"").Append(kv.Key).Append("\"\r\n\r\n")
                        .Append(kv.Value).Append("\r\n");
            string fname = Path.GetFileName(path).Replace("\"", "'");
            head.Append("--").Append(boundary).Append("\r\n")
                .Append("Content-Disposition: form-data; name=\"").Append(fileField).Append("\"; filename=\"").Append(fname).Append("\"\r\n")
                .Append("Content-Type: application/octet-stream\r\n\r\n");
            byte[] headB = Encoding.UTF8.GetBytes(head.ToString());
            byte[] tailB = Encoding.UTF8.GetBytes("\r\n--" + boundary + "--\r\n");
            long size = new FileInfo(path).Length;

            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "multipart/form-data; boundary=" + boundary;
            req.UserAgent = "Colis/" + ColisInfo.Version;
            req.AllowWriteStreamBuffering = false;
            req.ContentLength = headB.Length + size + tailB.Length;
            req.Timeout = System.Threading.Timeout.Infinite;
            req.ReadWriteTimeout = 10 * 60 * 1000;
            req.KeepAlive = false;
            h.Request = req;
            if (h.Cancelled) throw new OperationCanceledException();

            try
            {
                using (var rs = req.GetRequestStream())
                {
                    rs.Write(headB, 0, headB.Length);
                    var buf = new byte[256 * 1024];
                    long sent = 0;
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16))
                    {
                        int n;
                        while ((n = fs.Read(buf, 0, buf.Length)) > 0)
                        {
                            if (h.Cancelled) throw new OperationCanceledException();
                            rs.Write(buf, 0, n);
                            sent += n;
                            progress(sent, size);
                        }
                    }
                    rs.Write(tailB, 0, tailB.Length);
                }
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch (WebException ex)
            {
                if (h.Cancelled) throw new OperationCanceledException();
                var r = ex.Response as HttpWebResponse;
                if (r != null)
                {
                    string body = "";
                    try { using (var sr = new StreamReader(r.GetResponseStream())) body = sr.ReadToEnd(); } catch { }
                    throw new Exception("Le serveur a refusé l'envoi (" + (int)r.StatusCode + ") : " + Short(body));
                }
                throw new Exception("Connexion impossible : " + ex.Message);
            }
            catch (IOException ex)
            {
                if (h.Cancelled) throw new OperationCanceledException();
                throw new Exception("La connexion a été coupée : " + ex.Message);
            }
            finally { h.Request = null; }
        }
    }
}
