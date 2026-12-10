using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace MyDashboard
{
    // Mise à jour automatique depuis la dernière « release » GitHub du dépôt AppInfo.Repo.
    // Windows autorise à renommer un .exe en cours d'exécution : on renomme l'ancien en .old,
    // on met le nouveau à sa place, et il prend effet au prochain lancement.
    public static class Updater
    {
        public static string ExePath { get { return Assembly.GetExecutingAssembly().Location; } }
        /// <summary>Efface les anciens exe mis de côté (.old, .old2…). Un exe encore ouvert par une autre instance reste, sans gêner.</summary>
        public static void CleanupOld(string exe = null)
        {
            exe = exe ?? ExePath;
            try
            {
                foreach (var f in Directory.GetFiles(Path.GetDirectoryName(exe), Path.GetFileName(exe) + ".old*"))
                    try { File.Delete(f); } catch { }
            }
            catch { }
        }

        /// <summary>Un nom libre pour mettre l'exe actuel de côté : .old, ou .old2, .old3… si une autre instance encore ouverte tient le précédent.</summary>
        static string FreeOldPath(string exe)
        {
            for (int i = 1; i < 50; i++)
            {
                var p = exe + ".old" + (i == 1 ? "" : i.ToString());
                try { if (File.Exists(p)) File.Delete(p); } catch { }
                if (!File.Exists(p)) return p;
            }
            throw new IOException("Trop d'anciennes versions encore ouvertes : ferme les autres MyDashboard.");
        }

        /// <summary>Met le nouvel exe à la place de l'actuel (qui est renommé, Windows le permet même s'il tourne).</summary>
        public static void Swap(string exe, string tmp)
        {
            CleanupOld(exe);
            var old = FreeOldPath(exe);
            File.Move(exe, old);
            try { File.Move(tmp, exe); }
            catch { File.Move(old, exe); throw; }
        }

        /// Renvoie la nouvelle version installée, ou null s'il n'y avait rien à faire.
        public static Task<string> CheckAndInstallAsync()
        {
            return Task.Run(() =>
            {
                try { return CheckAndInstall(); }
                catch { return null; }   // pas d'Internet, dossier protégé… : on réessaiera au prochain lancement
            });
        }

        static WebClient Client()
        {
            var wc = new WebClient();
            wc.Headers[HttpRequestHeader.UserAgent] = "MyDashboard/" + AppInfo.Version;
            return wc;
        }

        static readonly object gate = new object();
        static string installed;   // version déjà mise en place pendant cette session (évite un 2e téléchargement)

        public static string CheckAndInstall()
        {
            lock (gate)
            {
                if (installed != null) return installed;
                installed = Install();
                return installed;
            }
        }

        static string Install()
        {
            string json;
            using (var wc = Client())
            {
                wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                json = wc.DownloadString("https://api.github.com/repos/" + AppInfo.Repo + "/releases/latest");
            }
            var rel = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
            var tag = (rel["tag_name"] as string ?? "").TrimStart('v', 'V');
            Version latest, current = new Version(AppInfo.Version);
            if (!Version.TryParse(tag, out latest) || latest <= current) return null;

            string url = null;
            foreach (var a in (IEnumerable)rel["assets"])
            {
                var asset = (Dictionary<string, object>)a;
                if (string.Equals(asset["name"] as string, AppInfo.ExeName, StringComparison.OrdinalIgnoreCase))
                    url = asset["browser_download_url"] as string;
            }
            if (url == null) return null;

            var exe = ExePath;
            var tmp = exe + ".download";
            using (var wc = Client()) wc.DownloadFile(url, tmp);

            // Vérifie que c'est bien un exécutable complet avant de remplacer quoi que ce soit
            var bytes = File.ReadAllBytes(tmp);
            if (bytes.Length < 20000 || bytes[0] != 'M' || bytes[1] != 'Z') { File.Delete(tmp); return null; }

            Swap(exe, tmp);
            return latest.ToString();
        }
    }
}
