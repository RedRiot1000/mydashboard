using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace MyDashboard
{
    /// <summary>Réglages à emporter : un seul fichier « .mydashboard » à garder ou à donner, puis à remettre sur un autre PC.
    /// Jamais de mot de passe ni de secret : le Coffre-fort, les identités de Masque et les jetons Discord n'y vont pas.
    /// Différent de Formatage, qui copie tout le dossier pour le même PC.</summary>
    public static class Carry
    {
        public const string Format = "mydashboard-reglages";
        public const string Ext = ".mydashboard";
        const long MaxBytes = 60L * 1024 * 1024;

        /// <summary>Dossiers de base (changés par le test).</summary>
        public static string Roaming = AppInfo.Dir;
        public static string Local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard");

        public class Part
        {
            public string Id, Label, Blurb, Glyph;
            public string[] Files;   // « r/… » sous Roaming, « l/… » sous Local ; finissant par « / » : tout le dossier
        }

        public static readonly Part[] Parts =
        {
            new Part { Id = "base", Label = "Style, barre et raccourcis", Glyph = "\uE790", Blurb = "Le style, les outils visibles, leur ordre, les favoris et les raccourcis clavier.", Files = new[] { "r/reglages.json", "r/raccourcis.json" } },
            new Part { Id = "regie", Label = "Régie", Glyph = "\uE7F4", Blurb = "Tes tableaux, widgets, thèmes et réglages (sans la connexion Discord, à refaire).", Files = new[] { "r/regie/config.json" } },
            new Part { Id = "automate", Label = "Automate", Glyph = "\uE962", Blurb = "Tes clics, macros et touches remplacées, avec leurs profils de jeu.", Files = new[] { "l/automate/regles.json" } },
            new Part { Id = "capture", Label = "Capture et Colis", Glyph = "\uE714", Blurb = "Raccourcis des clips et des captures, qualité vidéo, réglages d'envoi.", Files = new[] { "l/capture/reglages.json", "r/colis/reglages.json", "r/colis/capture.json" } },
            new Part { Id = "veille", Label = "Veille de sites", Glyph = "\uE7B3", Blurb = "Les pages et les produits que tu surveilles, avec leur historique de prix.", Files = new[] { "l/veille/veille.json" } },
            new Part { Id = "notes", Label = "Notes", Glyph = "\uE70B", Blurb = "Tes notes et tableaux blancs.", Files = new[] { "r/notes/" } },
            new Part { Id = "pcajour", Label = "PC à Jour", Glyph = "\uE895", Blurb = "Les lignes que tu as choisi d'ignorer.", Files = new[] { "r/pcajour/ignores.txt" } },
        };

        // réglages propres à ce PC (taille et place de la fenêtre…) : ils restent sur place
        static readonly string[] LocalKeys = { "Width", "Height", "Maximized", "HasPos", "Left", "Top", "IconVersion", "LastSeenVersion", "Welcome" };
        // secrets de la Régie (chiffrés pour ce compte Windows : inutiles ailleurs, et jamais à transporter)
        static readonly string[] RegieSecrets = { "ClientSecretEnc", "RefreshTokenEnc" };

        public class Package
        {
            public DateTime Made;
            public string Version = "";
            public Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
            /// <summary>Les parties présentes dans le fichier, dans l'ordre de Parts.</summary>
            public List<Part> Present { get { return Parts.Where(p => Files.Keys.Any(k => Owns(p, k))).ToList(); } }
        }

        static bool Owns(Part p, string key) { return p.Files.Any(f => f.EndsWith("/") ? key.StartsWith(f) && key.Length > f.Length : key == f); }

        /// <summary>Chemin sur ce PC d'une clé « r/… » ou « l/… », ou null si elle sort de son dossier (fichier piégé).</summary>
        public static string PathOf(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length < 3 || key[1] != '/') return null;
            string root = key[0] == 'r' ? Roaming : key[0] == 'l' ? Local : null;
            if (root == null) return null;
            string rel = key.Substring(2);
            if (rel.Contains("..") || rel.Contains(":") || rel.StartsWith("/") || rel.StartsWith("\\")) return null;
            string full = Path.GetFullPath(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)));
            string rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase) ? full : null;
        }

        /// <summary>Les parties qui ont quelque chose à emporter sur ce PC.</summary>
        public static List<Part> Available()
        {
            return Parts.Where(p => Collect(p).Count > 0).ToList();
        }

        static Dictionary<string, string> Collect(Part p)
        {
            var res = new Dictionary<string, string>();
            foreach (var f in p.Files)
            {
                if (f.EndsWith("/"))
                {
                    var dir = PathOf(f + "x"); if (dir == null) continue; dir = Path.GetDirectoryName(dir);
                    if (!Directory.Exists(dir)) continue;
                    foreach (var file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                    {
                        var name = Path.GetFileName(file);
                        if (name.EndsWith(".bak") || name.EndsWith(".tmp") || name.Contains(".illisible-")) continue;
                        var rel = file.Substring(dir.Length).TrimStart(Path.DirectorySeparatorChar).Replace(Path.DirectorySeparatorChar, '/');
                        res[f + rel] = file;
                    }
                }
                else { var path = PathOf(f); if (path != null && File.Exists(path)) res[f] = path; }
            }
            return res;
        }

        /// <summary>Écrit le fichier à emporter avec ces parties. Renvoie le nombre de fichiers mis dedans.</summary>
        public static int Export(string target, IEnumerable<string> partIds)
        {
            var ids = new HashSet<string>(partIds);
            var files = new Dictionary<string, string>();
            long total = 0;
            foreach (var p in Parts.Where(x => ids.Contains(x.Id)))
                foreach (var kv in Collect(p))
                {
                    byte[] data = SafeFile.Load(kv.Value, b => b);   // fichier occupé : quelques essais ; abîmé : sa copie de secours
                    if (data == null) continue;
                    data = Clean(kv.Key, data);
                    total += data.Length;
                    if (total > MaxBytes) throw new IOException("Trop gros (plus de " + (MaxBytes / 1024 / 1024) + " Mo) : enlève les notes.");
                    files[kv.Key] = Convert.ToBase64String(data);
                }
            var pack = new Dictionary<string, object> { { "format", Format }, { "v", 1 }, { "version", AppInfo.Version }, { "made", DateTime.Now.ToString("o") }, { "files", files } };
            var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(pack);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(target)));
            SafeFile.Write(target, new UTF8Encoding(false).GetBytes(json));
            return files.Count;
        }

        /// <summary>Retire ce qui ne doit pas voyager : la place de la fenêtre, les secrets de la Régie.</summary>
        static byte[] Clean(string key, byte[] data)
        {
            string[] drop = key == "r/reglages.json" ? LocalKeys : key == "r/regie/config.json" ? RegieSecrets : null;
            if (drop == null) return data;
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var d = js.DeserializeObject(SafeFile.Text(data)) as Dictionary<string, object>;
            if (d == null) return data;
            foreach (var k in drop) { if (key == "r/regie/config.json") { if (d.ContainsKey(k)) d[k] = ""; } else d.Remove(k); }
            return new UTF8Encoding(false).GetBytes(js.Serialize(d));
        }

        /// <summary>Lit un fichier à emporter. Message clair si ce n'en est pas un.</summary>
        public static Package Read(string file)
        {
            var fi = new FileInfo(file);
            if (!fi.Exists) throw new IOException("Fichier introuvable.");
            if (fi.Length > MaxBytes * 2) throw new IOException("Ce fichier est bien trop gros pour des réglages.");
            Dictionary<string, object> d;
            try { d = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(SafeFile.Text(File.ReadAllBytes(file))) as Dictionary<string, object>; }
            catch { d = null; }
            if (d == null || !(d.ContainsKey("format") && (d["format"] as string) == Format) || !(d.ContainsKey("files") && d["files"] is Dictionary<string, object>))
                throw new IOException("Ce n'est pas un fichier de réglages de MyDashboard.");
            var p = new Package();
            DateTime made; if (d.ContainsKey("made") && DateTime.TryParse(d["made"] as string, null, System.Globalization.DateTimeStyles.RoundtripKind, out made)) p.Made = made;
            p.Version = (d.ContainsKey("version") ? d["version"] as string : null) ?? "";
            foreach (var kv in (Dictionary<string, object>)d["files"])
            {
                // seulement les fichiers prévus, et jamais en dehors des dossiers de MyDashboard
                if (!Parts.Any(x => Owns(x, kv.Key)) || PathOf(kv.Key) == null) continue;
                try { p.Files[kv.Key] = Convert.FromBase64String(kv.Value as string ?? ""); } catch { }
            }
            if (p.Files.Count == 0) throw new IOException("Ce fichier ne contient aucun réglage à remettre.");
            return p;
        }

        /// <summary>Remet ces parties. Chaque fichier remplacé garde sa version d'avant en « .bak ». Renvoie le nombre de fichiers remis.
        /// MyDashboard doit redémarrer ensuite (les outils ouverts gardent les anciens réglages en mémoire).</summary>
        public static int Import(Package pack, IEnumerable<string> partIds)
        {
            var ids = new HashSet<string>(partIds);
            int n = 0;
            foreach (var p in Parts.Where(x => ids.Contains(x.Id)))
                foreach (var kv in pack.Files.Where(f => Owns(p, f.Key)))
                {
                    var path = PathOf(kv.Key); if (path == null) continue;
                    var data = Merge(kv.Key, path, kv.Value);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    SafeFile.Write(path, data);
                    n++;
                }
            return n;
        }

        /// <summary>Ce qui est propre à ce PC reste celui d'ici : la fenêtre, et la connexion Discord de la Régie.</summary>
        static byte[] Merge(string key, string path, byte[] incoming)
        {
            bool settings = key == "r/reglages.json", regie = key == "r/regie/config.json";
            if (!settings && !regie) return incoming;
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            Dictionary<string, object> inc, here = null;
            try { inc = js.DeserializeObject(SafeFile.Text(incoming)) as Dictionary<string, object>; } catch { inc = null; }
            if (inc == null) return incoming;
            try { if (File.Exists(path)) here = SafeFile.Load(path, b => js.DeserializeObject(SafeFile.Text(b)) as Dictionary<string, object>); } catch { }
            var keep = settings ? LocalKeys : RegieSecrets;
            foreach (var k in keep)
            {
                inc.Remove(k);
                if (here != null && here.ContainsKey(k)) inc[k] = here[k];
            }
            if (settings) inc["Welcome"] = false;
            return new UTF8Encoding(false).GetBytes(js.Serialize(inc));
        }

        // ----------------------------------------------------------- remise au prochain lancement
        // Les outils ouverts réenregistrent leurs réglages en se fermant : on remet donc les fichiers au démarrage suivant,
        // avant que quoi que ce soit ne soit chargé.

        public static string PendingFile { get { return Path.Combine(Roaming, "reglages-a-remettre" + Ext); } }
        /// <summary>Nombre de fichiers remis à ce lancement (0 si rien), pour le dire à l'écran.</summary>
        public static int JustApplied;
        public static string ApplyError;

        /// <summary>Garde les parties choisies de côté, pour les remettre au prochain lancement.</summary>
        public static void Schedule(Package pack, IEnumerable<string> partIds)
        {
            var ids = new HashSet<string>(partIds);
            var files = pack.Files.Where(f => Parts.Any(p => ids.Contains(p.Id) && Owns(p, f.Key))).ToDictionary(f => f.Key, f => Convert.ToBase64String(f.Value));
            if (files.Count == 0) throw new IOException("Rien à remettre.");
            var d = new Dictionary<string, object> { { "format", Format }, { "v", 1 }, { "version", pack.Version }, { "made", pack.Made.ToString("o") }, { "files", files } };
            Directory.CreateDirectory(Roaming);
            SafeFile.Write(PendingFile, new UTF8Encoding(false).GetBytes(new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(d)));
        }

        /// <summary>Au démarrage, avant tout : remet les réglages mis de côté, puis efface la demande.</summary>
        public static void ApplyPending()
        {
            try
            {
                if (!File.Exists(PendingFile)) return;
                var pack = Read(PendingFile);
                JustApplied = Import(pack, Parts.Select(p => p.Id));
            }
            catch (Exception ex) { ApplyError = ex.Message; Program.LogError("Réglages à emporter : remise", ex); }
            try { File.Delete(PendingFile); File.Delete(PendingFile + ".bak"); } catch { }
        }

        /// <summary>Nom proposé pour le fichier : MyDashboard-reglages-2026-12-18.mydashboard</summary>
        public static string SuggestedName() { return "MyDashboard-reglages-" + DateTime.Now.ToString("yyyy-MM-dd") + Ext; }
    }
}
