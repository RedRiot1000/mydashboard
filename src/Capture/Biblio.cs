using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;

namespace MyDashboard.CaptureApp
{
    /// <summary>Ce qu'on retient d'une vidéo : favori, jeu, durée (gardée tant que la taille ne change pas).</summary>
    public class LibEntry
    {
        public bool Fav;
        public string Game;
        public double Duration;
        public long Size;
    }

    /// <summary>Index de la bibliothèque (%LOCALAPPDATA%\MyDashboard\capture\bibliotheque.json).</summary>
    public static class LibIndex
    {
        static Dictionary<string, LibEntry> map;
        static readonly object gate = new object();
        static string PathOf { get { return Path.Combine(CapSettings.Dir, "bibliotheque.json"); } }
        static readonly Regex Stamp = new Regex(@"^(.*?)\s+\d{4}-\d{2}-\d{2} \d{2}-\d{2}-\d{2}(\s+\(\d+\))?$");

        static string Key(string p) { try { return Path.GetFullPath(p).ToLowerInvariant(); } catch { return (p ?? "").ToLowerInvariant(); } }

        static void Load()
        {
            if (map != null) return;
            try
            {
                if (File.Exists(PathOf))
                    map = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, LibEntry>>(File.ReadAllText(PathOf, Encoding.UTF8));
            }
            catch { }
            if (map == null) map = new Dictionary<string, LibEntry>();
        }

        public static void Save()
        {
            lock (gate)
            {
                Load();
                try
                {
                    // on oublie les vidéos qui n'existent plus
                    foreach (var k in map.Keys.Where(k => !File.Exists(k)).ToList()) map.Remove(k);
                    Directory.CreateDirectory(CapSettings.Dir);
                    var tmp = PathOf + ".tmp";
                    File.WriteAllText(tmp, new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(map), new UTF8Encoding(false));
                    if (File.Exists(PathOf)) File.Replace(tmp, PathOf, null); else File.Move(tmp, PathOf);
                }
                catch { }
            }
        }

        public static LibEntry Get(string path)
        {
            lock (gate)
            {
                Load();
                LibEntry e;
                var k = Key(path);
                if (!map.TryGetValue(k, out e)) { e = new LibEntry { Game = GameFromName(Path.GetFileNameWithoutExtension(path)) }; map[k] = e; }
                return e;
            }
        }

        public static void Move(string from, string to)
        {
            lock (gate)
            {
                Load();
                LibEntry e;
                if (map.TryGetValue(Key(from), out e)) { map.Remove(Key(from)); map[Key(to)] = e; }
            }
            Save();
        }

        /// <summary>« Rust 2026-12-06 21-44-12 » → « Rust » ; null si le nom ne suit pas ce modèle.</summary>
        public static string GameFromName(string name)
        {
            var m = Stamp.Match(name ?? "");
            if (!m.Success) return null;
            var g = m.Groups[1].Value.Trim();
            if (g.Length == 0 || g == "Clip" || g == "Enregistrement") return null;
            return g;
        }
    }

    /// <summary>Partage d'une vidéo : copier le fichier, le réduire pour Discord, ou l'envoyer et copier le lien.</summary>
    public class ShareJob
    {
        public string Path;
        public string Text;                 // ce qui se passe (« Compression… 42 % »)
        public double Progress = -1;        // 0..1, -1 : sans barre
        public bool Done, Failed;
        public volatile bool Cancelled;
        ColisApp.UploadHandle up;
        public Action OnUpdate;            // la ligne affichée (une seule à la fois)

        public static readonly Dictionary<string, ShareJob> Jobs = new Dictionary<string, ShareJob>(StringComparer.OrdinalIgnoreCase);
        static System.Windows.Threading.Dispatcher D { get { return Application.Current.Dispatcher; } }

        public static readonly long[] DiscordMb = { 10, 50, 500 };
        public static string SharedDir { get { return System.IO.Path.Combine(CapSettings.Get().VideoFolder, "Partages"); } }

        public static ShareJob Running(string path)
        {
            ShareJob j;
            return Jobs.TryGetValue(path, out j) && !j.Done ? j : null;
        }

        public static ShareJob Last(string path)
        {
            ShareJob j;
            return Jobs.TryGetValue(path, out j) ? j : null;
        }

        void Set(string text, double progress)
        {
            Text = text; Progress = progress;
            D.BeginInvoke(new Action(() => { var h = OnUpdate; if (h != null) h(); }));
        }

        void Finish(string text, bool failed)
        {
            Done = true; Failed = failed;
            Set(text, -1);
        }

        public void Cancel()
        {
            Cancelled = true;
            var u = up; if (u != null) u.Cancel();
        }

        /// <summary>Met le fichier dans le presse-papiers : un Ctrl+V dans Discord, un mail ou l'Explorateur le colle.</summary>
        public static bool CopyFile(string path)
        {
            try
            {
                var l = new StringCollection(); l.Add(path);
                Clipboard.SetFileDropList(l);
                return true;
            }
            catch { return false; }
        }

        /// <summary>Le fichier réduit déjà fait pour cette taille (et plus récent que l'original), sinon null.</summary>
        public static string Reduced(string path, long mb)
        {
            var p = ReducedPath(path, mb);
            try { return File.Exists(p) && File.GetLastWriteTimeUtc(p) >= File.GetLastWriteTimeUtc(path) ? p : null; } catch { return null; }
        }

        static string ReducedPath(string path, long mb)
        {
            return System.IO.Path.Combine(SharedDir, System.IO.Path.GetFileNameWithoutExtension(path) + " (" + mb + " Mo).mp4");
        }

        /// <summary>Réduit la vidéo sous mb Mo (deux passes, Colis), puis copie le fichier obtenu.</summary>
        public static ShareJob Reduce(string path, long mb)
        {
            if (Running(path) != null) return Running(path);
            var j = new ShareJob { Path = path };
            Jobs[path] = j;
            j.Set("Préparation…", 0);
            Task.Run(() =>
            {
                try
                {
                    var ready = Reduced(path, mb);
                    if (ready == null)
                    {
                        var v = ColisApp.Video.Probe(path);
                        long target = mb * 1000 * 1000;
                        if (v.Size <= target * 0.98)
                        {
                            ready = path;   // déjà assez petite
                        }
                        else
                        {
                            var plan = ColisApp.Video.Plan(v, target, 0, 0, true);
                            if (plan.Error != null) throw new Exception(plan.Error.Replace("garde au plus", "coupe-la à"));
                            Directory.CreateDirectory(SharedDir);
                            var output = ReducedPath(path, mb);
                            ColisApp.Video.Encode(v, plan, target, output, (x, stage) => j.Set(stage.TrimEnd('…', '.') + "  " + (int)(x * 100) + " %", x), () => j.Cancelled);
                            if (j.Cancelled) { j.Finish("Annulé", true); return; }
                            ready = output;
                        }
                    }
                    var size = new FileInfo(ready).Length;
                    D.Invoke(new Action(() => CopyFile(ready)));
                    j.Finish("Prête (" + Library.Size(size) + ") et copiée : colle-la dans Discord avec Ctrl+V", false);
                }
                catch (Exception ex)
                {
                    j.Finish(j.Cancelled ? "Annulé" : "Réduction impossible : " + ex.Message, true);
                }
            });
            return j;
        }

        /// <summary>Envoie la vidéo sur un hébergeur (Gofile, Litterbox, Catbox) et copie le lien.</summary>
        public static ShareJob Upload(string path, string serviceId)
        {
            if (Running(path) != null) return Running(path);
            var s = ColisApp.Uploader.Get(serviceId);
            var j = new ShareJob { Path = path, up = new ColisApp.UploadHandle() };
            Jobs[path] = j;
            j.Set("Envoi vers " + s.Name + "…", 0);
            Task.Run(() =>
            {
                try
                {
                    long len = new FileInfo(path).Length;
                    if (s.MaxBytes > 0 && len > s.MaxBytes) throw new Exception(s.Name + " accepte au plus " + Library.Size(s.MaxBytes) + ".");
                    var link = ColisApp.Uploader.Upload(s, path, s.Expiries != null ? s.Expiries[s.Expiries.Length - 1] : null,
                        (done, total) => j.Set("Envoi vers " + s.Name + "  " + (total > 0 ? (int)(done * 100 / total) : 0) + " %", total > 0 ? done / (double)total : 0), j.up);
                    D.Invoke(new Action(() => { try { Clipboard.SetText(link); } catch { } }));
                    j.Finish("Lien copié : " + link, false);
                }
                catch (Exception ex)
                {
                    j.Finish(j.Cancelled ? "Annulé" : "Envoi raté : " + ex.Message, true);
                }
            });
            return j;
        }
    }

    /// <summary>Ménage automatique : au-delà de la place choisie, les plus vieilles vidéos (hors favoris) vont à la corbeille.</summary>
    public static class Cleanup
    {
        public static string Last;          // résumé du dernier ménage
        static bool running;

        public class Plan { public List<string> Files = new List<string>(); public long Freed, Total, Limit; }

        /// <summary>Ce que le ménage enlèverait (sans rien toucher).</summary>
        public static Plan Compute(CapSettings s) { return Compute(s, s.CleanGb * (1L << 30), TimeSpan.FromMinutes(5)); }

        public static Plan Compute(CapSettings s, long limit, TimeSpan minAge)
        {
            var p = new Plan { Limit = limit };
            var items = Library.List(int.MaxValue);
            var shared = new List<FileInfo>();
            try { if (Directory.Exists(ShareJob.SharedDir)) shared = new DirectoryInfo(ShareJob.SharedDir).GetFiles("*.mp4").ToList(); } catch { }
            p.Total = items.Sum(x => x.Size) + shared.Sum(x => x.Length);
            if (s.CleanGb <= 0 || p.Total <= p.Limit) return p;
            long over = p.Total - p.Limit;
            var cutoff = DateTime.Now - minAge;
            // d'abord les copies réduites pour Discord, puis les vidéos (les plus vieilles d'abord), jamais les favoris
            var cands = shared.OrderBy(f => f.LastWriteTime).Select(f => new KeyValuePair<string, long>(f.FullName, f.Length))
                .Concat(items.Where(x => !x.Fav && x.When < cutoff).OrderBy(x => x.When).Select(x => new KeyValuePair<string, long>(x.Path, x.Size)));
            foreach (var c in cands)
            {
                if (p.Freed >= over) break;
                p.Files.Add(c.Key); p.Freed += c.Value;
            }
            return p;
        }

        /// <summary>Fait le ménage en arrière-plan (au démarrage, après chaque clip ou vidéo).</summary>
        public static void Soon()
        {
            var s = CapSettings.Get();
            if (s.CleanGb <= 0 || running) return;
            running = true;
            Task.Run(() =>
            {
                try
                {
                    var p = Compute(s);
                    int n = 0; long freed = 0;
                    foreach (var f in p.Files)
                    {
                        try
                        {
                            long len = new FileInfo(f).Length;
                            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                            try { var t = Library.ThumbPath(f); if (File.Exists(t)) File.Delete(t); } catch { }
                            n++; freed += len;
                        }
                        catch { }
                    }
                    if (n > 0)
                    {
                        LibIndex.Save();
                        Last = DateTime.Now.ToString("d MMM à HH:mm", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) + " : " + n + " vidéo" + (n > 1 ? "s" : "") + " à la corbeille (" + Library.Size(freed) + ")";
                        Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            Capturer.Refresh();
                            if (Shell.Current != null && GameWatch.Current == null) Shell.Current.Toast("Ménage des vidéos : " + Library.Size(freed) + " libérés", "");
                        }));
                    }
                }
                finally { running = false; }
            });
        }
    }
}
