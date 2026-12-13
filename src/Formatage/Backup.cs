using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MyDashboard.FormatageApp
{
    public class AppItem { public string Name = "", Id = "", Version = ""; public bool ByName; }   // ByName : retrouvée dans winget par son nom (installée autrement)
    /// <summary>Une appli à réinstaller à la main, avec de quoi la retrouver (lu dans le registre avant le formatage).</summary>
    public class ManualApp
    {
        public string Name = "", Publisher = "", Url = "";
        public int SteamId;
        public string Kind = "appli";   // appli, steam, pilote
    }

    public class FolderItem { public string Key = "", Name = "", Source = "", Saved = ""; public long Bytes; public int Files; }

    /// <summary>Ce qui a été sauvegardé avant un formatage (formatage.json dans le dossier de sauvegarde).</summary>
    public class Manifest
    {
        public int Format = 1;
        public DateTime When;
        public string Pc = "", User = "", Windows = "";
        public List<AppItem> Apps = new List<AppItem>();        // réinstallables par winget
        public List<string> Manual = new List<string>();        // à réinstaller à la main
        public List<ManualApp> ManualInfo = new List<ManualApp>();   // les mêmes, avec site / jeu Steam
        public List<FolderItem> Folders = new List<FolderItem>();
        public int Drivers, Wifi;
        public int Dash;   // fichiers de réglages de MyDashboard sauvegardés (dossier « MyDashboard »)
        [ScriptIgnore] public string Dir = "";
    }

    /// <summary>Une chose à sauvegarder, cochable dans la page.</summary>
    public class SaveChoice
    {
        public string Key = "", Title = "", Detail = "";
        public bool On = true, Admin, Disabled;
        public long Bytes, Largest;   // taille totale, plus gros fichier (FAT32 : 4 Go au plus)
        public string Path;   // dossier personnel
        public string Group = "fichiers";   // fichiers, jeux, autres (dossiers de C: hors des dossiers personnels), ajoute (choisi à la main)
        public string Glyph = "\uE8B7";
        public bool Measured;
    }

    /// <summary>« Avant le formatage » : inventaire, puis copie vers un autre disque.</summary>
    public static class Backup
    {
        public const string FolderPrefix = "Avant formatage ";
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        // ================================================================ applis (winget)

        /// <summary>Applis réinstallables (winget) et celles à réinstaller à la main. Quelques secondes.</summary>
        public static void Apps(out List<AppItem> apps, out List<string> manual, string exportFile = null)
        {
            apps = new List<AppItem>(); manual = new List<string>();
            string tmp = exportFile ?? Path.Combine(Path.GetTempPath(), "mydashboard-winget-" + Guid.NewGuid().ToString("N") + ".json");
            string output = Run("winget", "export -o \"" + tmp + "\" --source winget --accept-source-agreements --disable-interactivity", 180000);
            if (!File.Exists(tmp)) throw new Exception("winget n'a rien exporté. " + Last(output));
            try
            {
                var root = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(tmp));
                foreach (Dictionary<string, object> src in (System.Collections.ArrayList)root["Sources"])
                    foreach (Dictionary<string, object> p in (System.Collections.ArrayList)src["Packages"])
                    {
                        var id = Convert.ToString(p["PackageIdentifier"]);
                        object v; p.TryGetValue("Version", out v);
                        apps.Add(new AppItem { Id = id, Name = id, Version = Convert.ToString(v ?? "") });
                    }
            }
            finally { if (exportFile == null) try { File.Delete(tmp); } catch { } }
            // à la main : ce que winget ne connaît pas (il le dit en exportant)
            foreach (var line in output.Split('\n'))
            {
                var m = Regex.Match(line, @"(?:n.est pas disponible à partir d.une source|not available from any source)\s*:\s*(.+)$", RegexOptions.IgnoreCase);
                if (m.Success) { var n = m.Groups[1].Value.Trim(); if (n.Length > 0 && !manual.Contains(n) && !Noise(n)) manual.Add(n); }
            }
            // noms lisibles : « winget list » (tableau)
            try
            {
                var names = ListNames();
                foreach (var a in apps) { string n; if (names.TryGetValue(a.Id, out n)) a.Name = n; }
            }
            catch { }
            manual.Sort(StringComparer.CurrentCultureIgnoreCase);
            apps = apps.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>Composants que Windows remet tout seul : inutile de les lister.</summary>
        /// <summary>Pour chaque appli à la main : jeu Steam (n° du jeu), pilote, site de l'éditeur — d'après les programmes installés (registre).</summary>
        public static List<ManualApp> Details(IEnumerable<string> names)
        {
            var reg = new Dictionary<string, ManualApp>(StringComparer.OrdinalIgnoreCase);
            var roots = new[] { Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryHive.CurrentUser };
            foreach (var hive in roots)
                foreach (var view in new[] { Microsoft.Win32.RegistryView.Registry64, Microsoft.Win32.RegistryView.Registry32 })
                {
                    try
                    {
                        using (var bk = Microsoft.Win32.RegistryKey.OpenBaseKey(hive, view))
                        using (var u = bk.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                        {
                            if (u == null) continue;
                            foreach (var k in u.GetSubKeyNames())
                                using (var e = u.OpenSubKey(k))
                                {
                                    var dn = e == null ? null : e.GetValue("DisplayName") as string;
                                    if (string.IsNullOrEmpty(dn) || reg.ContainsKey(dn.Trim())) continue;
                                    var a = new ManualApp { Name = dn.Trim(), Publisher = (e.GetValue("Publisher") as string ?? "").Trim() };
                                    var sm = Regex.Match(k, @"^Steam App (\d+)$");
                                    if (sm.Success) { a.SteamId = int.Parse(sm.Groups[1].Value); a.Kind = "steam"; }
                                    foreach (var v in new[] { "URLInfoAbout", "URLUpdateInfo", "HelpLink" })
                                    {
                                        var url = (e.GetValue(v) as string ?? "").Trim();
                                        if (Regex.IsMatch(url, "^https?://", RegexOptions.IgnoreCase)) { a.Url = url; break; }
                                        if (Regex.IsMatch(url, @"^www\.", RegexOptions.IgnoreCase)) { a.Url = "https://" + url; break; }
                                    }
                                    reg[a.Name] = a;
                                }
                        }
                    }
                    catch { }
                }
            var res = new List<ManualApp>();
            foreach (var n in names)
            {
                ManualApp a;
                if (!reg.TryGetValue(n, out a)) a = new ManualApp { Name = n };
                else a = new ManualApp { Name = n, Publisher = a.Publisher, Url = a.Url, SteamId = a.SteamId, Kind = a.Kind };
                if (a.Kind != "steam" && (Regex.IsMatch(n, @"\b(pilote|driver|chipset)\b", RegexOptions.IgnoreCase) || Regex.IsMatch(n, @"^(NVIDIA|AMD|Realtek|Intel)\b", RegexOptions.IgnoreCase))) a.Kind = "pilote";
                if (a.Url.IndexOf("steampowered.com", StringComparison.OrdinalIgnoreCase) >= 0) a.Url = "";   // l'aide de Steam, pas le site du jeu
                res.Add(a);
            }
            return res;
        }

        /// <summary>Le nom sans numéro de version ni « (Build …) » : « Opera GX Stable 140.0.6074.73 » → « Opera GX Stable ».</summary>
        public static string CleanName(string n)
        {
            var c = Regex.Replace(n, @"\s*\((?:build|x64|x86|64-bit|32-bit)[^)]*\)", "", RegexOptions.IgnoreCase);
            c = Regex.Replace(c, @"\s+(?:version\s+)?v?\d+(?:\.\d+)+.*$", "", RegexOptions.IgnoreCase);
            return c.Trim();
        }

        static string Norm(string n) { return new string(n.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }

        /// <summary>Cherche une appli dans le catalogue winget par son nom exact (pas d'à-peu-près : on ne veut pas installer autre chose).</summary>
        public static AppItem FindInWinget(string name)
        {
            var clean = CleanName(name);
            if (clean.Length < 2) return null;
            string outp;
            try { outp = Run("winget", "search --name \"" + clean.Replace("\"", "") + "\" --source winget --accept-source-agreements --disable-interactivity", 60000); } catch { return null; }
            var lines = outp.Replace("\r", "").Split('\n').Select(l => l.TrimEnd()).ToList();
            int dash = lines.FindIndex(l => l.Length > 10 && l.Trim().All(c => c == '-'));
            if (dash < 1) return null;
            var head = lines[dash - 1];
            int idCol = Regex.Match(head, @"\s(ID|Id)\s").Index + 1;
            var vm = Regex.Match(head, @"\sVersion\b"); int verCol = vm.Success ? vm.Index + 1 : -1;
            if (idCol <= 1 || verCol <= idCol) return null;
            string want = Norm(clean);
            var hits = new List<AppItem>();
            for (int i = dash + 1; i < lines.Count; i++)
            {
                var l = lines[i];
                if (l.Length <= idCol) continue;
                string rn = l.Substring(0, idCol).Trim(), id = l.Substring(idCol, Math.Min(verCol, l.Length) - idCol).Trim();
                if (id.Contains(' ')) id = id.Split(' ')[0];
                if (id.Length == 0 || rn.EndsWith("…")) continue;
                string pub = Norm(id.Split('.')[0]), nr = Norm(rn), nc = Norm(CleanName(rn));
                // même nom, ou même nom avec l'éditeur devant (« Microsoft Visual Studio Code » = « Visual Studio Code » de Microsoft)
                if (nr == want || nc == want || nr == pub + want || want == pub + nr) hits.Add(new AppItem { Id = id, Name = CleanName(name), ByName = true });
            }
            // plusieurs paquets du même nom : celui de l'éditeur qui porte ce nom (Discord → Discord.Discord), sinon on ne devine pas
            if (hits.Count == 1) return hits[0];
            var best = hits.Where(h => want.StartsWith(Norm(h.Id.Split('.')[0])) || Norm(h.Id.Split('.')[0]) == want).ToList();
            if (best.Count > 1) best = best.Where(h => h.Id.Count(c => c == '.') == 1).ToList();
            return best.Count == 1 ? best[0] : null;
        }

        /// <summary>Cherche en parallèle les applis « à la main » (pas les jeux Steam ni les pilotes) : nom → paquet winget.</summary>
        public static Dictionary<string, AppItem> FindAll(IEnumerable<ManualApp> manual)
        {
            var res = new System.Collections.Concurrent.ConcurrentDictionary<string, AppItem>();
            var list = manual.Where(m => m.Kind == "appli").Select(m => m.Name).Distinct().ToList();
            System.Threading.Tasks.Parallel.ForEach(list, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, n =>
            {
                var a = FindInWinget(n);
                if (a != null) res[n] = a;
            });
            return res.ToDictionary(k => k.Key, v => v.Value);
        }

        static bool Noise(string n)
        {
            var l = n.ToLowerInvariant();
            if (l.StartsWith("microsoft.") || l.Contains("natural hd") || l.Contains("language experience") || l.StartsWith("windows ") || l.Contains("runtime") && l.Contains("microsoft") || l.Contains("redistributable") || l.Contains("web experience")) return true;
            // fournis avec Windows : ils reviennent tout seuls après la réinstallation
            if (l.EndsWith(" windows") || l.Contains("extension vidéo") || l.Contains("extensions vidéo") || l.Contains("extension d'image") || l.Contains("extension d’image") || l.Contains("video extension") || l.Contains("expérience locale") || l.Contains("local experience pack")
                || l.Contains("speech pack") || l.StartsWith("xbox") || l.StartsWith("winappruntime") || l.StartsWith("microsoft .net native") || l.Contains("runtime")) return true;
            return BuiltIn.Contains(l);
        }

        static readonly HashSet<string> BuiltIn = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "appareils mobiles", "application start experiences", "assistance rapide", "game bar", "game speech window", "hub de commentaires", "hôte de l'expérience du microsoft store",
            "microsoft bing", "microsoft clipchamp", "microsoft edge", "microsoft family", "microsoft store", "microsoft to do", "mobile connecté", "msn météo", "obtenir de l'aide",
            "outil capture d'écran", "paint", "pense-bêtes microsoft", "photos", "power automate", "services de jeu", "solitaire & casual games", "extensions de support web",
            "microsoft news: les actualités à ne pas manquer", "améliorations de la compatibilité des applications windows", "microsoft windows application compatibility fix database", "sécurité windows" };

        /// <summary>Id winget → nom affiché, d'après le tableau de « winget list ».</summary>
        public static Dictionary<string, string> ListNames()
        {
            var res = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var outp = Run("winget", "list --source winget --accept-source-agreements --disable-interactivity", 120000);
            var lines = outp.Replace("\r", "").Split('\n').Select(l => l.TrimEnd()).ToList();
            int dash = lines.FindIndex(l => l.Length > 20 && l.Trim().All(c => c == '-'));
            if (dash < 1) return res;
            var head = lines[dash - 1];
            int idCol = Regex.Match(head, @"\s(ID|Id)\s").Index + 1;
            var vm = Regex.Match(head, @"\sVersion\s"); int verCol = vm.Success ? vm.Index + 1 : -1;
            if (idCol <= 1 || verCol <= idCol) return res;
            for (int i = dash + 1; i < lines.Count; i++)
            {
                var l = lines[i];
                if (l.Length <= idCol) continue;
                string name = l.Substring(0, idCol).Trim(), id = l.Substring(idCol, Math.Min(verCol, l.Length) - idCol).Trim();
                if (id.Contains(' ')) id = id.Split(' ')[0];
                if (id.Length > 0 && name.Length > 0 && !name.EndsWith("…")) res[id] = name;
                else if (id.Length > 0 && name.Length > 0) res[id] = name.TrimEnd('…') + "…";
            }
            return res;
        }

        // ================================================================ dossiers personnels

        public static List<SaveChoice> PersonalFolders()
        {
            var l = new List<SaveChoice>();
            var sys = Disks.SystemLetter;
            foreach (var f in new[] {
                new { K = "bureau", N = "Bureau", P = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) },
                new { K = "documents", N = "Documents", P = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) },
                new { K = "images", N = "Images", P = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) },
                new { K = "videos", N = "Vidéos", P = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos) },
                new { K = "musique", N = "Musique", P = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic) },
                new { K = "telechargements", N = "Téléchargements", P = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads") } })
            {
                if (string.IsNullOrEmpty(f.P) || !Directory.Exists(f.P)) continue;
                var c = new SaveChoice { Key = f.K, Title = f.N, Path = f.P, Bytes = -1, Glyph = FolderGlyph(f.K) };
                if (!f.P.StartsWith(sys, StringComparison.OrdinalIgnoreCase)) { c.On = false; c.Disabled = true; c.Detail = "déjà sur " + f.P.Substring(0, 2) + " : le formatage de " + sys + " n'y touche pas"; }
                l.Add(c);
            }
            return l;
        }

        static string FolderGlyph(string k)
        {
            switch (k)
            {
                case "bureau": return "\uE7F4";
                case "documents": return "\uE8A5";
                case "images": return "\uEB9F";
                case "videos": return "\uE714";
                case "musique": return "\uE8D6";
                case "telechargements": return "\uE896";
                default: return "\uE8B7";
            }
        }

        static readonly string[] ProfileKnown = { "AppData", "Desktop", "Documents", "Pictures", "Videos", "Music", "Downloads", "Contacts", "Favorites", "Links", "Searches", "Saved Games", "3D Objects", "OneDrive", "MicrosoftEdgeBackups", "IntelGraphicsProfiles", "ansel", "Application Data", "Cookies", "Local Settings", "My Documents", "NetHood", "PrintHood", "Recent", "SendTo", "Start Menu", "Templates" };
        static readonly string[] RootKnown = { "Windows", "Program Files", "Program Files (x86)", "ProgramData", "Users", "PerfLogs", "Recovery", "System Volume Information", "Documents and Settings", "Config.Msi", "MSOCache", "Intel", "AMD", "NVIDIA", "Drivers", "OneDriveTemp", "inetpub", "ESD", "Boot", "$Recycle.Bin", "$WinREAgent", "$SysReset", "$Windows.~BT", "$Windows.~WS", "$GetCurrent", "Windows.old", "XboxGames", "msdownld.tmp" };
        static readonly string[] GameLibs = { "SteamLibrary", "Steam", "Epic Games", "EpicGames", "Riot Games", "GOG Games", "Battle.net", "Ubisoft", "EA Games", "Origin Games", "XboxGames", "Games" };

        /// <summary>
        /// Ce que le formatage de C: effacerait sans qu'on y pense : sauvegardes de jeux, dossiers du profil hors des dossiers habituels, dossiers à la racine de C:.
        /// Les tailles sont à mesurer ensuite (Bytes = -1).
        /// </summary>
        public static List<SaveChoice> OtherFolders()
        {
            var l = new List<SaveChoice>();
            var sys = Disks.SystemLetter;
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!profile.StartsWith(sys, StringComparison.OrdinalIgnoreCase)) return l;
            // sauvegardes de jeux (beaucoup de jeux écrivent hors des Documents)
            foreach (var g in new[] { new { K = "jeux-saved", N = "Saved Games", P = Path.Combine(profile, "Saved Games"), D = "sauvegardes de certains jeux" },
                                      new { K = "jeux-locallow", N = "LocalLow", P = Path.Combine(profile, "AppData", "LocalLow"), D = "sauvegardes des jeux Unity (Phasmophobia, Lethal Company…)" } })
                if (Directory.Exists(g.P)) l.Add(new SaveChoice { Key = g.K, Title = g.N, Path = g.P, Bytes = -1, Group = "jeux", Glyph = "\uE7FC", Detail = g.D });
            // dossiers du profil qui ne sont pas les dossiers habituels (projets, .ssh…)
            try
            {
                foreach (var d in Directory.GetDirectories(profile))
                {
                    var n = Path.GetFileName(d);
                    if (ProfileKnown.Any(k => string.Equals(k, n, StringComparison.OrdinalIgnoreCase)) || n.StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase)) continue;
                    if (n.StartsWith(".") && n != ".ssh") continue;   // caches d'outils (.nuget, .cache…), sauf les clés SSH
                    if ((new DirectoryInfo(d).Attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0) continue;
                    l.Add(new SaveChoice { Key = "autre:" + d, Title = n, Path = d, Bytes = -1, Group = "autres", Glyph = n == ".ssh" ? "\uE192" : "\uE8B7", Detail = "dans ton dossier " + Path.GetFileName(profile) });
                }
            }
            catch { }
            // dossiers à la racine de C:
            try
            {
                foreach (var d in Directory.GetDirectories(sys + "\\"))
                {
                    var n = Path.GetFileName(d);
                    if (RootKnown.Any(k => string.Equals(k, n, StringComparison.OrdinalIgnoreCase)) || n.StartsWith("$")) continue;
                    var at = new DirectoryInfo(d).Attributes;
                    if ((at & (FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden)) != 0) continue;
                    bool game = GameLibs.Any(k => string.Equals(k, n, StringComparison.OrdinalIgnoreCase));
                    l.Add(new SaveChoice { Key = "autre:" + d, Title = n, Path = d, Bytes = -1, Group = "autres", On = !game, Glyph = game ? "\uE7FC" : "\uE8B7",
                        Detail = game ? "à la racine de " + sys + " · des jeux : ils se retéléchargent" : "à la racine de " + sys });
                }
            }
            catch { }
            return l;
        }

        /// <summary>Un dossier choisi à la main.</summary>
        public static SaveChoice Custom(string path)
        {
            var n = Path.GetFileName(path.TrimEnd('\\'));
            return new SaveChoice { Key = "autre:" + path, Title = n.Length > 0 ? n : path, Path = path, Bytes = -1, Group = "ajoute", Glyph = "\uE8F4", Detail = path };
        }

        public static void Measure(string dir, out long bytes, out int files)
        {
            long big; Measure(dir, out bytes, out files, out big);
        }

        public static void Measure(string dir, out long bytes, out int files, out long largest)
        {
            bytes = 0; files = 0; largest = 0;
            var stack = new Stack<string>(); stack.Push(dir);
            while (stack.Count > 0)
            {
                var d = stack.Pop();
                try
                {
                    foreach (var f in new DirectoryInfo(d).EnumerateFileSystemInfos())
                    {
                        if ((f.Attributes & FileAttributes.ReparsePoint) != 0) continue;   // raccourcis de dossier (« Ma musique »…)
                        if ((f.Attributes & FileAttributes.Directory) != 0) stack.Push(f.FullName);
                        else { long l = ((FileInfo)f).Length; bytes += l; files++; if (l > largest) largest = l; }
                    }
                }
                catch { }
            }
        }

        // ================================================================ copie

        /// <summary>Copie un dossier (reprend où elle s'était arrêtée : fichiers déjà copiés à l'identique sautés). Renvoie les fichiers illisibles.</summary>
        public static List<string> CopyTree(string src, string dst, Action<long, string> progress, Func<bool> cancelled, bool keepNewer = false)
        {
            var failed = new List<string>();
            var stack = new Stack<string>(); stack.Push(src);
            long done = 0;
            var buf = new byte[1 << 20];
            while (stack.Count > 0)
            {
                if (cancelled()) return failed;
                var d = stack.Pop();
                string rel = d.Length > src.Length ? d.Substring(src.Length).TrimStart('\\') : "";
                string target = rel.Length == 0 ? dst : Path.Combine(dst, rel);
                FileSystemInfo[] items;
                try { Directory.CreateDirectory(target); items = new DirectoryInfo(d).GetFileSystemInfos(); }
                catch { failed.Add(d); continue; }
                foreach (var f in items)
                {
                    if (cancelled()) return failed;
                    if ((f.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if ((f.Attributes & FileAttributes.Directory) != 0) { stack.Push(f.FullName); continue; }
                    var fi = (FileInfo)f;
                    string to = Path.Combine(target, fi.Name);
                    try
                    {
                        var ti = new FileInfo(to);
                        if (ti.Exists && ti.Length == fi.Length && Math.Abs((ti.LastWriteTimeUtc - fi.LastWriteTimeUtc).TotalSeconds) < 3) { done += fi.Length; progress(done, fi.Name); continue; }
                        if (ti.Exists && keepNewer)
                        {
                            if (ti.LastWriteTimeUtc > fi.LastWriteTimeUtc) { done += fi.Length; continue; }   // la version en place est plus récente : on la garde
                            to = Path.Combine(target, Path.GetFileNameWithoutExtension(fi.Name) + " (sauvegarde)" + fi.Extension);
                        }
                        string part = to + ".copie-en-cours";
                        using (var a = new FileStream(fi.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
                        using (var b = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                        {
                            int n; var last = DateTime.MinValue;
                            while ((n = a.Read(buf, 0, buf.Length)) > 0)
                            {
                                b.Write(buf, 0, n); done += n;
                                if ((DateTime.Now - last).TotalMilliseconds > 250) { last = DateTime.Now; progress(done, fi.Name); if (cancelled()) break; }
                            }
                        }
                        if (cancelled()) { try { File.Delete(part); } catch { } return failed; }
                        if (File.Exists(to)) File.Delete(to);
                        File.Move(part, to);
                        File.SetLastWriteTimeUtc(to, fi.LastWriteTimeUtc);
                        File.SetCreationTimeUtc(to, fi.CreationTimeUtc);
                    }
                    catch { failed.Add(fi.FullName); try { File.Delete(to + ".copie-en-cours"); } catch { } }
                }
            }
            return failed;
        }

        // ================================================================ manifeste

        public static string NewDir(string destRoot) { return Path.Combine(destRoot, FolderPrefix + DateTime.Now.ToString("yyyy-MM-dd HH'h'mm")); }

        public static void Save(Manifest m)
        {
            Directory.CreateDirectory(m.Dir);
            File.WriteAllText(Path.Combine(m.Dir, "formatage.json"), Json.Serialize(m), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(m.Dir, "LISEZ-MOI.txt"), Readme(m), new UTF8Encoding(true));
        }

        public static Manifest Load(string dir)
        {
            var m = Json.Deserialize<Manifest>(File.ReadAllText(Path.Combine(dir, "formatage.json")));
            m.When = m.When.ToLocalTime(); m.Dir = dir;
            return m;
        }

        /// <summary>Sauvegardes trouvées à la racine des disques (les plus récentes d'abord).</summary>
        public static List<Manifest> Find(IEnumerable<string> roots = null)
        {
            var res = new List<Manifest>();
            foreach (var r in roots ?? DriveInfo.GetDrives().Where(d => d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable)).Select(d => d.RootDirectory.FullName))
            {
                try
                {
                    foreach (var dir in Directory.GetDirectories(r, FolderPrefix + "*"))
                        if (File.Exists(Path.Combine(dir, "formatage.json"))) try { res.Add(Load(dir)); } catch { }
                }
                catch { }
            }
            return res.OrderByDescending(m => m.When).ToList();
        }

        static string Readme(Manifest m)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Sauvegarde faite par MyDashboard avant un formatage, le " + m.When.ToString("dd/MM/yyyy à HH:mm") + " sur le PC « " + m.Pc + " » (" + m.Windows + ").");
            sb.AppendLine();
            sb.AppendLine("APRÈS LE FORMATAGE : réinstalle MyDashboard, ouvre « Formatage » › « Après », il retrouve ce dossier tout seul et remet tout en place.");
            sb.AppendLine();
            if (m.Folders.Count > 0)
            {
                sb.AppendLine("Dossiers copiés :");
                foreach (var f in m.Folders) sb.AppendLine("  - " + f.Name + " (" + Disks.Gb(f.Bytes) + ", " + f.Files + " fichiers) : venait de " + f.Source);
                sb.AppendLine();
            }
            if (m.Drivers > 0) sb.AppendLine("Pilotes sauvegardés : " + m.Drivers + " (dossier « pilotes »).");
            if (m.Wifi > 0) sb.AppendLine("Réseaux Wi-Fi sauvegardés : " + m.Wifi + " (dossier « wifi », avec les mots de passe : garde ce dossier pour toi).");
            if (m.Dash > 0) sb.AppendLine("Réglages de MyDashboard sauvegardés (dossier « MyDashboard » : barre, sites surveillés, serveurs, Colis, Masque, Régie, Garage ; les identités de Masque y sont lisibles : garde ce dossier pour toi).");
            sb.AppendLine();
            sb.AppendLine("Applis réinstallables automatiquement (" + m.Apps.Count + ") :");
            foreach (var a in m.Apps) sb.AppendLine("  - " + a.Name + "  [" + a.Id + "]");
            sb.AppendLine();
            sb.AppendLine("Applis à réinstaller à la main (" + m.Manual.Count + ") :");
            foreach (var a in m.Manual) sb.AppendLine("  - " + a);
            sb.AppendLine();
            sb.AppendLine("Pense aussi à : les mots de passe et favoris du navigateur (connecte-toi à ton compte pour les synchroniser), les clés de licence de tes logiciels payants.");
            return sb.ToString();
        }

        // ================================================================ outils

        public static string Run(string exe, string args, int timeoutMs)
        {
            var psi = new ProcessStartInfo(SysExe.Of(exe), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            using (var p = Process.Start(psi))
            {
                // Les deux sorties sont lues en parallèle : lire l'une jusqu'au bout avant d'attendre rendait le délai inopérant
                // (une commande bloquée bloquait la sauvegarde pour toujours).
                var err = p.StandardError.ReadToEndAsync();
                var o = p.StandardOutput.ReadToEndAsync();
                bool ended = p.WaitForExit(timeoutMs);
                if (!ended) { try { p.Kill(); } catch { } }
                try { System.Threading.Tasks.Task.WaitAll(new System.Threading.Tasks.Task[] { o, err }, 5000); } catch { }
                int code = -1;
                if (ended) { try { code = p.ExitCode; } catch { } }
                LastCode = code;
                string so = o.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? o.Result : "";
                string se = err.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? err.Result : "";
                return so + "\n" + se + (ended ? "" : "\nDélai dépassé : la commande a été arrêtée.");
            }
        }

        /// <summary>Code de sortie de la dernière commande lancée par Run sur ce fil (-1 : arrêtée après le délai).</summary>
        [ThreadStatic] public static int LastCode;

        static string Last(string s) { var l = s.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList(); return l.Count == 0 ? "" : l[l.Count - 1]; }

        /// <summary>Pilotes ajoutés (hors Windows) : nombre de « oemXX.inf ».</summary>
        public static int DriverCount()
        {
            try { return Regex.Matches(Run("pnputil", "/enum-drivers", 60000), @"oem\d+\.inf", RegexOptions.IgnoreCase).Count; } catch { return -1; }
        }

        public static int WifiCount()
        {
            try { var o = Run("netsh", "wlan show profiles", 20000); return Regex.Matches(o, @"^\s*(Profil Tous les utilisateurs|All User Profile)\s*:", RegexOptions.Multiline | RegexOptions.IgnoreCase).Count; } catch { return 0; }
        }
    }
}
