using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace MyDashboard.PcAJourApp
{
    public class CatalogDriver
    {
        public string Id, Title, Version, Size, Products;
        public DateTime Date;
    }

    /// <summary>
    /// Le catalogue Microsoft Update (catalog.update.microsoft.com) : les pilotes officiels publiés par les fabricants,
    /// retrouvés par l'identifiant exact de la puce (VEN_xxxx&amp;DEV_xxxx). Sert quand Windows Update ne propose rien.
    /// </summary>
    public static class Catalog
    {
        const string Base = "https://www.catalog.update.microsoft.com/";

        /// <summary>La puce exacte, tirée des identifiants matériels Windows : PCI\VEN_14C3&amp;DEV_0616… → VEN_14C3&amp;DEV_0616.</summary>
        public static string Key(IEnumerable<string> hardwareIds)
        {
            foreach (var id in hardwareIds ?? new string[0])
            {
                var m = Regex.Match(id ?? "", @"(VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}|VID_[0-9A-F]{4}&PID_[0-9A-F]{4})", RegexOptions.IgnoreCase);
                if (m.Success) return m.Value.ToUpperInvariant();
            }
            return null;
        }

        public static string SearchUrl(string key) { return Base + "Search.aspx?q=" + Uri.EscapeDataString(key); }

        static string Get(string url, string post)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64)";
            req.Timeout = 25000;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            if (post != null)
            {
                req.Method = "POST";
                req.ContentType = "application/x-www-form-urlencoded";
                var b = Encoding.UTF8.GetBytes(post);
                using (var s = req.GetRequestStream()) s.Write(b, 0, b.Length);
            }
            using (var resp = req.GetResponse())
            using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return r.ReadToEnd();
        }

        static string Cell(string html, string id, int col)
        {
            var m = Regex.Match(html, "id=\"" + Regex.Escape(id) + "_C" + col + "_R\\d+\"[^>]*>(.*?)</td>", RegexOptions.Singleline);
            if (!m.Success) return "";
            var t = Regex.Replace(m.Groups[1].Value, "<[^>]+>", " ");
            return Regex.Replace(WebUtility.HtmlDecode(t), @"\s+", " ").Trim();
        }

        public static List<CatalogDriver> Search(string key)
        {
            var html = Get(SearchUrl(key), null);
            var res = new List<CatalogDriver>();
            foreach (Match m in Regex.Matches(html, "id='([0-9a-f\\-]{36})_link'"))
            {
                var id = m.Groups[1].Value;
                DateTime d;
                DateTime.TryParse(Cell(html, id, 4), CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
                var size = Regex.Match(html, "id=\"" + id + "_size\">([^<]+)<");
                res.Add(new CatalogDriver
                {
                    Id = id, Title = Cell(html, id, 1), Products = Cell(html, id, 2), Date = d, Version = Cell(html, id, 5),
                    Size = size.Success ? size.Groups[1].Value.Trim().Replace("MB", "Mo").Replace("KB", "Ko").Replace(".", ",") : ""
                });
            }
            return res;
        }

        static int Build()
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    int b; return k != null && int.TryParse(Convert.ToString(k.GetValue("CurrentBuildNumber")), out b) ? b : 19045;
                }
            }
            catch { return 19045; }
        }

        static readonly Dictionary<string, int> Releases = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "21H2", 22000 }, { "22H2", 22621 }, { "23H2", 22631 }, { "24H2", 26100 }, { "25H2", 26200 }, { "26H1", 28000 }, { "26H2", 28000 }
        };

        /// <summary>Ce pilote s'installe-t-il sur ce Windows (bonne version, pas ARM) ?</summary>
        public static bool Fits(CatalogDriver d, int build)
        {
            if (Regex.IsMatch(d.Title + " " + d.Products, "ARM64|arm64")) return false;
            bool win11 = build >= 22000;
            var parts = d.Products.Split(new[] { "Windows" }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var p in parts)
            {
                bool p11 = p.TrimStart().StartsWith("11"), p10 = p.TrimStart().StartsWith("10");
                if (!p11 && !p10) continue;
                // un pilote Windows 10 « and later » marche aussi sous Windows 11 ; l'inverse non
                if (p11 && !win11) continue;
                var v = Regex.Match(p, @"version (\w{4}) and later");
                int need;
                if (p11 && v.Success && Releases.TryGetValue(v.Groups[1].Value, out need) && need > build) continue;
                return true;
            }
            return false;
        }

        /// <summary>Le pilote le plus récent pour cette puce et ce Windows, s'il est plus récent que celui installé. null sinon (ou hors ligne).</summary>
        public static CatalogDriver Best(string key, string installed)
        {
            try
            {
                int build = Build();
                var best = Search(key).Where(d => d.Version.Length > 0 && Fits(d, build))
                    .OrderByDescending(d => d.Version, Comparer<string>.Create(Util.CompareVersions)).ThenByDescending(d => d.Date).FirstOrDefault();
                if (best == null) return null;
                if (!string.IsNullOrEmpty(installed) && Util.CompareVersions(best.Version, installed) <= 0) return null;
                return best;
            }
            catch { return null; }
        }

        /// <summary>L'adresse du fichier .cab du pilote (serveurs de Windows Update).</summary>
        public static string DownloadUrl(string id)
        {
            if (!Regex.IsMatch(id ?? "", "^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$")) throw new Exception("identifiant de pilote invalide");
            var body = "updateIDs=" + Uri.EscapeDataString("[{\"size\":0,\"languages\":\"\",\"uidInfo\":\"" + id + "\",\"updateID\":\"" + id + "\"}]");
            var html = Get(Base + "DownloadDialog.aspx", body);
            var m = Regex.Match(html, @"\.url\s*=\s*'([^']+)'");
            if (!m.Success) throw new Exception("le catalogue Microsoft ne donne pas de lien de téléchargement");
            var url = m.Groups[1].Value;
            Uri u;
            // seulement les serveurs de Microsoft
            if (!Uri.TryCreate(url, UriKind.Absolute, out u) || !(u.Host.EndsWith(".windowsupdate.com", StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith(".microsoft.com", StringComparison.OrdinalIgnoreCase)))
                throw new Exception("lien de téléchargement inattendu");
            if (u.Scheme == "http") url = "https" + url.Substring(4);
            return url;
        }
    }
}
