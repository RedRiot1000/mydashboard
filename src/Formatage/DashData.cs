using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace MyDashboard.FormatageApp
{
    /// <summary>
    /// Les réglages de MyDashboard lui-même (barre, sites surveillés, serveurs, Colis, Masque, Régie, Garage…), sauvegardés avec le reste avant un formatage.
    /// Ce qui est chiffré par Windows (DPAPI : identités de Masque, connexion Discord de Régie) ne se relirait pas sur un Windows neuf :
    /// ces données sont donc mises en clair dans « secrets.json », puis rechiffrées à la restauration.
    /// </summary>
    public static class DashData
    {
        public const string Folder = "MyDashboard";
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        class Part { public string Key, Src; public string[] Skip; }

        static string LocalApp { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }

        static List<Part> Parts()
        {
            return new List<Part>
            {
                new Part { Key = "reglages", Src = AppInfo.Dir, Skip = new[] { "erreurs.log", "serveurs\\icones" } },
                // ffmpeg se retélécharge ; les relevés des capteurs sont refaits à chaque seconde
                new Part { Key = "donnees", Src = Path.Combine(LocalApp, "MyDashboard"), Skip = new[] { "ffmpeg", "monpc\\capteurs.json", "monpc\\ping.txt", "formatage" } },
                new Part { Key = "garage", Src = Path.Combine(LocalApp, "Garage"), Skip = new[] { "tmp" } },
            };
        }

        static bool Skipped(Part p, string rel)
        {
            if (rel.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) return true;
            return p.Skip.Any(s => rel.Equals(s, StringComparison.OrdinalIgnoreCase) || rel.StartsWith(s + "\\", StringComparison.OrdinalIgnoreCase));
        }

        static IEnumerable<KeyValuePair<string, string>> Files(Part p)
        {
            if (!Directory.Exists(p.Src)) yield break;
            IEnumerable<string> all;
            try { all = Directory.EnumerateFiles(p.Src, "*", SearchOption.AllDirectories).ToList(); } catch { yield break; }
            foreach (var f in all)
            {
                var rel = f.Substring(p.Src.Length).TrimStart('\\');
                if (!Skipped(p, rel)) yield return new KeyValuePair<string, string>(f, rel);
            }
        }

        /// <summary>Taille de ce qui serait sauvegardé.</summary>
        public static long Size(out int files)
        {
            long b = 0; files = 0;
            foreach (var p in Parts())
                foreach (var f in Files(p)) { try { b += new FileInfo(f.Key).Length; files++; } catch { } }
            return b;
        }

        public class Secrets
        {
            public List<MasqueApp.Identity> Masque;
            public string RegieSecret, RegieRefresh;
        }

        /// <summary>Copie dans « dossier de sauvegarde\MyDashboard ». Renvoie le nombre de fichiers.</summary>
        public static int Save(string backupDir)
        {
            var root = Path.Combine(backupDir, Folder);
            int n = 0;
            foreach (var p in Parts())
                foreach (var f in Files(p))
                {
                    var to = Path.Combine(root, p.Key, f.Value);
                    try { Directory.CreateDirectory(Path.GetDirectoryName(to)); CopyShared(f.Key, to); n++; } catch { }
                }
            var s = new Secrets();
            try { var ids = MasqueApp.Store.LoadIdentities(); if (ids.Count > 0) s.Masque = ids; } catch { }
            try
            {
                var c = RegieApp.Config.Load();
                if (c.ClientSecret.Length > 0) s.RegieSecret = c.ClientSecret;
                if (c.RefreshToken.Length > 0) s.RegieRefresh = c.RefreshToken;
            }
            catch { }
            if (s.Masque != null || s.RegieSecret != null || s.RegieRefresh != null)
            {
                Directory.CreateDirectory(root);
                File.WriteAllText(Path.Combine(root, "secrets.json"), Json.Serialize(s), new UTF8Encoding(false));
            }
            return n;
        }

        /// <summary>Un fichier ouvert par MyDashboard en ce moment (relevé en cours…) se lit quand même.</summary>
        static void CopyShared(string from, string to)
        {
            using (var i = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var o = new FileStream(to, FileMode.Create, FileAccess.Write))
                i.CopyTo(o);
            try { File.SetLastWriteTime(to, File.GetLastWriteTime(from)); } catch { }
        }

        public static bool Present(string backupDir)
        {
            return !string.IsNullOrEmpty(backupDir) && Directory.Exists(Path.Combine(backupDir, Folder));
        }

        /// <summary>Remet tout en place (écrase les réglages actuels). Renvoie null si tout va bien, sinon ce qui a coincé.</summary>
        public static string Restore(string backupDir)
        {
            var root = Path.Combine(backupDir, Folder);
            if (!Directory.Exists(root)) return "pas de réglages MyDashboard dans cette sauvegarde";
            Secrets s = null;
            try { var sp = Path.Combine(root, "secrets.json"); if (File.Exists(sp)) s = Json.Deserialize<Secrets>(File.ReadAllText(sp, Encoding.UTF8)); } catch { }
            int failed = 0;
            foreach (var p in Parts())
            {
                var from = Path.Combine(root, p.Key);
                if (!Directory.Exists(from)) continue;
                foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
                {
                    var rel = f.Substring(from.Length).TrimStart('\\');
                    // chiffré pour l'ancien Windows : remplacé plus bas par la version en clair, rechiffrée pour celui-ci
                    if (rel.Equals("masque\\identites.dat", StringComparison.OrdinalIgnoreCase)) continue;
                    var to = Path.Combine(p.Src, rel);
                    try { Directory.CreateDirectory(Path.GetDirectoryName(to)); File.Copy(f, to, true); } catch { failed++; }
                }
            }
            if (s != null && s.Masque != null)
            {
                try
                {
                    // le même PC (pas encore formaté) : on garde celles qui sont déjà là
                    var now = MasqueApp.Store.LoadIdentities();
                    foreach (var i in s.Masque) if (!now.Any(x => x.Id == i.Id)) now.Add(i);
                    MasqueApp.Store.Save(now);
                }
                catch { failed++; }
            }
            if (s != null && (s.RegieSecret != null || s.RegieRefresh != null))
            {
                try
                {
                    var c = RegieApp.Config.Load();
                    if (s.RegieSecret != null) c.ClientSecret = s.RegieSecret;
                    if (s.RegieRefresh != null) c.RefreshToken = s.RegieRefresh;
                    c.Save();
                }
                catch { failed++; }
            }
            return failed == 0 ? null : failed + " fichier" + (failed > 1 ? "s" : "") + " pas remis";
        }
    }
}
