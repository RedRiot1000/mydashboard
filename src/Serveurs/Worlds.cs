using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace MyDashboard.ServeursApp
{
    /// <summary>Plusieurs mondes par serveur : le monde actuel est en place, les autres attendent dans des zips (dossier « mondes »).</summary>
    public static class Worlds
    {
        public static string Dir(ServerEntry e) { return Path.Combine(Maintenance.RootOf(e), "mondes", e.Id); }
        public static string ZipOf(ServerEntry e, string name) { return Path.Combine(Dir(e), Servers.Slug(name) + ".zip"); }

        public static bool Supported(GameDef g) { return g != null && g.SaveDirs != null && g.SaveDirs.Length > 0 && !g.NoWorlds; }

        /// <summary>La liste, avec le monde actuel créé s'il n'existe pas encore (« Monde 1 »).</summary>
        public static List<WorldSlot> List(ServerEntry e)
        {
            lock (Servers.Gate)
            {
                if (e.Worlds == null) e.Worlds = new List<WorldSlot>();
                if (e.CurrentWorld == null || !e.Worlds.Any(w => w.Name == e.CurrentWorld))
                {
                    string n = e.CurrentWorld ?? "Monde 1";
                    e.Worlds.Insert(0, new WorldSlot { Name = n, Value = e.World, Options = WorldOpts(e), Created = e.Created == default(DateTime) ? DateTime.Now : e.Created, LastUsed = DateTime.Now });
                    e.CurrentWorld = n;
                }
                return e.Worlds.ToList();
            }
        }

        static Dictionary<string, string> WorldOpts(ServerEntry e)
        {
            var g = Catalog.Get(e.Game);
            var d = new Dictionary<string, string>();
            if (g.WorldOptions != null) foreach (var k in g.WorldOptions) if (Catalog.Set(e, k)) d[k] = Catalog.O(e, k);
            return d;
        }

        /// <summary>
        /// Range le monde actuel dans son zip, efface les fichiers du monde, puis remet celui demandé (ou rien pour un monde neuf).
        /// Serveur arrêté. Bloquant. Renvoie null ou le problème (rien n'est effacé si le rangement échoue).
        /// </summary>
        public static string Switch(ServerEntry e, string target)
        {
            var g = Catalog.Get(e.Game);
            if (!Supported(g)) return "pas de mondes pour ce jeu";
            if (Servers.Alive(e).Count > 0) return "arrête d'abord le serveur";
            var all = List(e);
            var cur = all.First(w => w.Name == e.CurrentWorld);
            var to = all.FirstOrDefault(w => w.Name == target);
            if (to == null) return "monde introuvable";
            if (to == cur) return null;
            var r = Servers.Rt(e.Id);
            r.Maintaining = true;
            try
            {
                // 1. ranger le monde actuel
                string zip = ZipOf(e, cur.Name), tmp = zip + ".part";
                int files, skipped;
                Maintenance.ZipWorld(e, tmp, out files, out skipped, g.WorldDirs);
                if (skipped > 0) { File.Delete(tmp); return skipped + " fichier(s) du monde actuel illisibles : rien n'a changé"; }
                if (File.Exists(zip)) File.Delete(zip);
                File.Move(tmp, zip);
                cur.Value = e.World; cur.Options = WorldOpts(e); cur.LastUsed = DateTime.Now;
                // 2. place nette, 3. remettre l'autre monde
                Maintenance.ClearWorld(e, g.WorldDirs);
                string other = ZipOf(e, to.Name);
                if (File.Exists(other))
                {
                    var err = Maintenance.Extract(e, other);
                    if (err != null)
                    {
                        Maintenance.Extract(e, zip);   // on revient au monde d'avant
                        return "le monde « " + to.Name + " » n'a pas pu être remis (" + err + ") : retour au monde « " + cur.Name + " »";
                    }
                }
                lock (Servers.Gate)
                {
                    e.CurrentWorld = to.Name;
                    if (to.Value != null) e.World = to.Value;
                    if (to.Options != null && g.WorldOptions != null)
                    {
                        if (e.Options == null) e.Options = new Dictionary<string, string>();
                        foreach (var k in g.WorldOptions) { if (to.Options.ContainsKey(k)) e.Options[k] = to.Options[k]; else e.Options.Remove(k); }
                    }
                    to.LastUsed = DateTime.Now;
                }
                Servers.Save();
                return null;
            }
            catch (Exception ex) { return ex.Message; }
            finally { r.Maintaining = false; }
        }

        /// <summary>Ajoute un monde neuf (vide) et y passe. value = graine / nom du monde pour le jeu (null : on garde l'actuel).</summary>
        public static string New(ServerEntry e, string name, string value, Dictionary<string, string> opts)
        {
            name = Catalog.Clean(name);
            if (name.Length < 2) return "donne un nom au monde";
            var all = List(e);
            if (all.Any(w => string.Equals(w.Name, name, StringComparison.OrdinalIgnoreCase) || Servers.Slug(w.Name) == Servers.Slug(name))) return "un monde porte déjà ce nom";
            lock (Servers.Gate) e.Worlds.Add(new WorldSlot { Name = name, Value = string.IsNullOrWhiteSpace(value) ? e.World : value.Trim(), Options = opts ?? WorldOpts(e), Created = DateTime.Now, LastUsed = DateTime.Now });
            var err = Switch(e, name);
            if (err != null) lock (Servers.Gate) e.Worlds.RemoveAll(w => w.Name == name);
            Servers.Save();
            return err;
        }

        public static string Rename(ServerEntry e, string oldName, string newName)
        {
            newName = Catalog.Clean(newName);
            if (newName.Length < 2) return "donne un nom au monde";
            var all = List(e);
            var w = e.Worlds.FirstOrDefault(x => x.Name == oldName); if (w == null) return "monde introuvable";
            if (all.Any(x => x != w && Servers.Slug(x.Name) == Servers.Slug(newName))) return "un monde porte déjà ce nom";
            string a = ZipOf(e, oldName), b = ZipOf(e, newName);
            try { if (File.Exists(a) && a != b) File.Move(a, b); } catch (Exception ex) { return ex.Message; }
            lock (Servers.Gate) { if (e.CurrentWorld == oldName) e.CurrentWorld = newName; w.Name = newName; }
            Servers.Save();
            return null;
        }

        /// <summary>Met le zip d'un monde rangé à la corbeille (jamais le monde actuel).</summary>
        public static string Delete(ServerEntry e, string name)
        {
            List(e);
            if (name == e.CurrentWorld) return "c'est le monde actuel : passe d'abord sur un autre";
            string z = ZipOf(e, name);
            try { if (File.Exists(z)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(z, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
            catch (Exception ex) { return ex.Message; }
            lock (Servers.Gate) e.Worlds.RemoveAll(w => w.Name == name);
            Servers.Save();
            return null;
        }

        public static long ZipSize(ServerEntry e, string name) { try { var f = new FileInfo(ZipOf(e, name)); return f.Exists ? f.Length : -1; } catch { return -1; } }
    }

    /// <summary>Rust : wipe (carte, plans) et carte personnalisée servie par MyDashboard.</summary>
    public static class RustTools
    {
        public static string Identity(ServerEntry e) { return Path.Combine(e.Dir, "server", "mydashboard"); }

        /// <summary>Fichiers qu'un wipe retire (noms seulement), selon le type de wipe.</summary>
        public static List<string> WipeFiles(ServerEntry e, bool blueprints)
        {
            var l = new List<string>();
            var dir = Identity(e);
            if (!Directory.Exists(dir)) return l;
            foreach (var f in Directory.GetFiles(dir))
            {
                string n = Path.GetFileName(f).ToLowerInvariant();
                bool map = n.EndsWith(".map") || n.Contains(".sav") || n.StartsWith("sv.files.") || n.StartsWith("player.states.") || n.StartsWith("player.deaths.");
                bool bp = n.StartsWith("player.blueprints.");
                if (map || (blueprints && bp)) l.Add(f);
            }
            return l;
        }

        /// <summary>
        /// Wipe : sauvegarde « avant un wipe », puis retire la carte (et les plans si demandé). Nouvelle graine / taille si données.
        /// Serveur arrêté. Bloquant. Renvoie null ou le problème.
        /// </summary>
        public static string Wipe(ServerEntry e, bool blueprints, string seed, string size)
        {
            if (e.Game != "rust") return "seulement pour Rust";
            if (Servers.Alive(e).Count > 0) return "arrête d'abord le serveur";
            var bk = Maintenance.Backup(e, "avant-wipe");
            if (bk != null && !bk.StartsWith("sauvegarde faite") && !bk.StartsWith("le serveur n'a encore rien")) return "sauvegarde avant le wipe impossible (" + bk + ") : rien n'a été effacé";
            var bad = new List<string>();
            foreach (var f in WipeFiles(e, blueprints))
                try { File.Delete(f); } catch (Exception ex) { bad.Add(Path.GetFileName(f) + " : " + ex.Message); }
            lock (Servers.Gate)
            {
                if (!string.IsNullOrWhiteSpace(seed)) e.World = new string(seed.Where(char.IsDigit).ToArray());
                int sz;
                if (int.TryParse(size ?? "", out sz) && sz >= 1000 && sz <= 6000)
                {
                    if (e.Options == null) e.Options = new Dictionary<string, string>();
                    e.Options["worldsize"] = sz.ToString();
                }
                e.LastWipe = DateTime.Now; e.LastWipeKind = blueprints ? "carte et plans" : "carte";
            }
            Servers.Save();
            return bad.Count == 0 ? null : "certains fichiers n'ont pas été effacés : " + string.Join(" ; ", bad);
        }

        public static string LevelFile(ServerEntry e) { var f = Catalog.O(e, "levelfile"); return f.Length > 0 ? f : null; }
        public static string LevelUrl(ServerEntry e) { var u = Catalog.O(e, "levelurl").Trim(); return u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || u.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? u : null; }
        public static int MapPort(ServerEntry e) { return e.Port + 5; }

        /// <summary>Lien de la carte donné au serveur et aux joueurs.</summary>
        public static string MapLink(ServerEntry e)
        {
            var url = LevelUrl(e);
            if (url != null) return url;
            var f = LevelFile(e);
            if (f == null) return null;
            var n = NetAccess.Info;
            string host = n != null && n.PublicIp != null && !n.Cgnat ? n.PublicIp : Servers.LocalIp();
            return "http://" + host + ":" + MapPort(e) + "/" + Uri.EscapeDataString(Path.GetFileName(f));
        }

        // ------------------------------------------------------------------ petit serveur HTTP pour la carte

        static readonly Dictionary<string, MapHost> hosts = new Dictionary<string, MapHost>();

        /// <summary>Lance (ou relance) le partage de la carte de ce serveur. Renvoie null ou le problème.</summary>
        public static string StartHost(ServerEntry e)
        {
            var f = LevelFile(e);
            lock (hosts)
            {
                MapHost h;
                if (hosts.TryGetValue(e.Id, out h)) { if (h.File == f && h.Port == MapPort(e) && h.Running) return null; h.Stop(); hosts.Remove(e.Id); }
                if (f == null || LevelUrl(e) != null) return null;
                if (!File.Exists(f)) return "carte introuvable : " + f;
                h = new MapHost(f, MapPort(e));
                var err = h.Start();
                if (err == null) hosts[e.Id] = h;
                return err;
            }
        }

        public static void StopHost(ServerEntry e)
        {
            lock (hosts) { MapHost h; if (hosts.TryGetValue(e.Id, out h)) { h.Stop(); hosts.Remove(e.Id); } }
        }

        public static bool Hosting(ServerEntry e) { lock (hosts) { MapHost h; return hosts.TryGetValue(e.Id, out h) && h.Running; } }
        public static int Downloads(ServerEntry e) { lock (hosts) { MapHost h; return hosts.TryGetValue(e.Id, out h) ? h.Served : 0; } }

        /// <summary>Lecture rapide : une carte Rust est un fichier compressé non vide (on ne la décode pas).</summary>
        public static string CheckMap(string path)
        {
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists) return "fichier introuvable";
                if (!fi.Name.EndsWith(".map", StringComparison.OrdinalIgnoreCase)) return "ce n'est pas un fichier .map";
                if (fi.Length < 64 * 1024) return "fichier trop petit pour une carte (" + Maintenance.Size(fi.Length) + ")";
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }
    }

    /// <summary>Serveur HTTP minimal (un seul fichier) : TcpListener, donc pas besoin des droits administrateur.</summary>
    public class MapHost
    {
        public readonly string File; public readonly int Port;
        TcpListener l; volatile bool stop; int live;
        public volatile int Served;
        public bool Running { get { return l != null && !stop; } }

        public MapHost(string file, int port) { File = file; Port = port; }

        public static IPAddress Bind = IPAddress.Any;   // les tests écoutent seulement sur ce PC

        public string Start()
        {
            try { l = new TcpListener(Bind, Port); l.Start(); }
            catch (Exception ex) { l = null; return "le port " + Port + " TCP est pris (" + ex.Message + ")"; }
            new Thread(Loop) { IsBackground = true, Name = "carte-rust" }.Start();
            return null;
        }

        public void Stop() { stop = true; try { if (l != null) l.Stop(); } catch { } }

        void Loop()
        {
            while (!stop)
            {
                TcpClient c;
                try { c = l.AcceptTcpClient(); } catch { if (stop) return; Thread.Sleep(200); continue; }
                if (Interlocked.Increment(ref live) > 16) { Interlocked.Decrement(ref live); try { c.Close(); } catch { } continue; }
                var cl = c;
                new Thread(() => { try { Serve(cl); } finally { Interlocked.Decrement(ref live); } }) { IsBackground = true, Name = "carte-rust-client" }.Start();
            }
        }

        void Serve(TcpClient c)
        {
            using (c)
            {
                try
                {
                    c.ReceiveTimeout = 8000; c.SendTimeout = 60000;
                    var s = c.GetStream();
                    var req = new StringBuilder(); var b = new byte[1];
                    var asked = System.Diagnostics.Stopwatch.StartNew();
                    while (req.Length < 8192 && asked.ElapsedMilliseconds < 10000 && !req.ToString().EndsWith("\r\n\r\n")) { int n = s.Read(b, 0, 1); if (n <= 0) break; req.Append((char)b[0]); }
                    if (!req.ToString().EndsWith("\r\n\r\n")) return;
                    var first = req.ToString().Split('\n')[0].Trim().Split(' ');
                    bool head = first.Length > 0 && first[0] == "HEAD";
                    string path = first.Length > 1 ? Uri.UnescapeDataString(first[1].Split('?')[0]).TrimStart('/') : "";
                    if (!string.Equals(path, Path.GetFileName(File), StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(File))
                    {
                        var nf = Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                        s.Write(nf, 0, nf.Length); return;
                    }
                    using (var f = new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        var hd = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: " + f.Length + "\r\nConnection: close\r\n\r\n");
                        s.Write(hd, 0, hd.Length);
                        if (!head) { f.CopyTo(s); Served++; }
                    }
                }
                catch { }
            }
        }
    }
}
