using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MyDashboard.GarageApp
{
    public class ImportItem
    {
        public string Source;     // chemin complet du fichier extrait
        public string Shown;      // chemin dans l'archive
        public string Target;     // chemin relatif dans le jeu
        public bool Include;
        public string Note = "";
    }

    public class ImportResult
    {
        public string Name;
        public string WorkDir;
        public List<ImportItem> Items = new List<ImportItem>();
        public List<string> Warnings = new List<string>();
        public List<string> OivFiles = new List<string>();
        public List<Patch> Patches = new List<Patch>();   // Blob = chemin complet de la source
        public string Version = "";
        public bool Blocked;                              // les modifs d'archives ne peuvent pas être appliquées
    }

    /// Ouvre une archive (ou un dossier, ou des fichiers) et devine où chaque fichier va dans le jeu.
    public static class Importer
    {
        static readonly Regex Doc = new Regex(@"(^readme|^lisez|^license|^licence|^changelog|^install|\.url$|\.pdf$|\.md$|\.html?$|\.(png|jpe?g|gif|bmp|webp)$)", RegexOptions.IgnoreCase);
        static readonly string[] ArchiveExt = { ".zip", ".rar", ".7z" };

        public static string SevenZip()
        {
            foreach (var p in new[] { @"C:\Program Files\7-Zip\7z.exe", @"C:\Program Files (x86)\7-Zip\7z.exe" })
                if (File.Exists(p)) return p;
            return null;
        }

        public static bool IsArchive(string p) { return ArchiveExt.Contains(Path.GetExtension(p).ToLowerInvariant()); }

        public static ImportResult Open(IList<string> paths) { return Open(paths, null); }

        public static ImportResult Open(IList<string> paths, Library lib)
        {
            var work = Path.Combine(Store.Temp, "import-" + DateTime.Now.Ticks);
            Directory.CreateDirectory(work);
            var r = new ImportResult { WorkDir = work };
            string first = paths[0];
            r.Name = CleanName(Directory.Exists(first) ? Path.GetFileName(first.TrimEnd('\\')) : Path.GetFileNameWithoutExtension(first));

            if (paths.Count == 1 && IsArchive(first)) Extract(first, work);
            else if (paths.Count == 1 && Directory.Exists(first)) CopyDir(first, work);
            else foreach (var p in paths)
                {
                    if (Directory.Exists(p)) CopyDir(p, Path.Combine(work, Path.GetFileName(p.TrimEnd('\\'))));
                    else if (IsArchive(p)) Extract(p, Path.Combine(work, Path.GetFileNameWithoutExtension(p)));
                    else File.Copy(p, Path.Combine(work, Path.GetFileName(p)), true);
                }
            // archives dans l'archive (fréquent : « mod.zip » contenant « mod.rar »)
            for (int pass = 0; pass < 2; pass++)
            {
                var inner = Game.AllFiles(work).Where(IsArchive).ToList();
                if (inner.Count == 0 || inner.Count > 3) break;
                foreach (var a in inner)
                {
                    Extract(a, Path.Combine(Path.GetDirectoryName(a), Path.GetFileNameWithoutExtension(a)));
                    File.Delete(a);
                }
            }
            var oivs = Game.AllFiles(work).Where(f => f.EndsWith(".oiv", StringComparison.OrdinalIgnoreCase)).ToList();
            if (oivs.Count == 1) LoadOiv(r, oivs[0]);
            else
            {
                Analyze(r);
                if (oivs.Count > 1) r.Warnings.Insert(0, "L'archive contient plusieurs paquets .oiv (variantes ?) : glisse dans Garage celui que tu veux, un par un.");
            }
            if (lib != null) CheckArchives(r, lib);
            return r;
        }

        static void LoadOiv(ImportResult r, string oiv)
        {
            var pkg = Oiv.Load(oiv, Path.Combine(r.WorkDir, "_oiv"));
            if (pkg.Name.Length > 0) r.Name = pkg.Name;
            r.Version = pkg.Version;
            r.OivFiles = new List<string> { Game.Rel(r.WorkDir, oiv) };
            foreach (var kv in pkg.DiskFiles)
                r.Items.Add(new ImportItem { Source = kv.Key, Shown = Game.Rel(Path.Combine(r.WorkDir, "_oiv", "content"), kv.Key), Target = kv.Value, Include = true });
            // un paquet piégé ne doit jamais viser un fichier hors du dossier du jeu (« ..\ », chemin absolu)
            int bad = pkg.Patches.RemoveAll(p => !SafeRel(p.Archive));
            if (bad > 0) r.Warnings.Add(bad + " modification(s) du paquet visaient des fichiers hors du jeu : ignorées.");
            r.Patches = pkg.Patches;
            r.Warnings.AddRange(pkg.Warnings);
            if (pkg.Author.Length > 0 || pkg.Version.Length > 0)
                r.Warnings.Insert(0, "Paquet OIV" + (pkg.Version.Length > 0 ? " v" + pkg.Version : "") + (pkg.Author.Length > 0 ? " par " + pkg.Author : "") + " : " + pkg.Patches.Count + " modification(s) dans les archives du jeu, suivies par Garage.");
        }

        static void CheckArchives(ImportResult r, Library lib)
        {
            var provided = r.Items.Where(i => i.Include).Select(i => i.Target).ToList();
            foreach (var grp in r.Patches.GroupBy(p => p.Archive, StringComparer.OrdinalIgnoreCase))
            {
                var problem = lib.ArchiveProblem(grp.Key, grp.Any(p => p.Create), provided);
                if (problem != null) { r.Warnings.Add(problem); r.Blocked = true; }
            }
        }

        static void Extract(string archive, string dest)
        {
            Directory.CreateDirectory(dest);
            var sz = SevenZip();
            if (sz != null)
            {
                var psi = new ProcessStartInfo(sz, "x -y -bso0 -bsp0 \"-o" + dest + "\" \"" + archive + "\"")
                { CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true };
                using (var p = Process.Start(psi))
                {
                    var err = p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    if (p.ExitCode > 1) throw new GarageException("7-Zip n'a pas pu ouvrir l'archive :\n" + err.Trim());
                }
                return;
            }
            if (Path.GetExtension(archive).Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                System.IO.Compression.ZipFile.ExtractToDirectory(archive, dest);
                return;
            }
            throw new GarageException("Installe 7-Zip (gratuit) pour ouvrir les .rar et .7z.");
        }

        static void CopyDir(string src, string dst)
        {
            foreach (var f in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
            {
                var t = Path.Combine(dst, Game.Rel(src, f));
                Directory.CreateDirectory(Path.GetDirectoryName(t));
                File.Copy(f, t, true);
            }
        }

        public static string CleanName(string n)
        {
            n = Regex.Replace(n, @"_+|(?<!\d)\.|\.(?!\d)", " ");
            n = Regex.Replace(n, @"\s+", " ").Trim();
            return n.Length == 0 ? "Nouveau mod" : n;
        }

        static void Analyze(ImportResult r)
        {
            var files = Game.AllFiles(r.WorkDir).Select(f => Game.Rel(r.WorkDir, f)).ToList();
            r.OivFiles = files.Where(f => f.EndsWith(".oiv", StringComparison.OrdinalIgnoreCase)).ToList();

            // 1) ancres « racine du jeu » : un dossier scripts\ ou mods\, ou un .asi
            var roots = new List<string>();
            foreach (var f in files)
            {
                var parts = f.Split('\\');
                for (int i = 0; i < parts.Length - 1; i++)
                    if (parts[i].Equals("scripts", StringComparison.OrdinalIgnoreCase) || parts[i].Equals("mods", StringComparison.OrdinalIgnoreCase)
                        || (parts[i].Equals("update", StringComparison.OrdinalIgnoreCase) && i + 1 < parts.Length - 1 && parts[i + 1].Equals("x64", StringComparison.OrdinalIgnoreCase)))
                    { roots.Add(string.Join("\\", parts.Take(i))); break; }
                if (f.EndsWith(".asi", StringComparison.OrdinalIgnoreCase)) roots.Add(Path.GetDirectoryName(f) ?? "");
            }
            string root = roots.Count == 0 ? null : roots.GroupBy(x => x, StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key.Count(c => c == '\\') + (g.Key.Length == 0 ? 0 : 1)).ThenByDescending(g => g.Count()).First().Key;

            // 2) sans ancre : les .dll/.cs SHVDN vont dans scripts\
            string scriptRoot = null;
            if (root == null)
            {
                var dll = files.Where(f => Regex.IsMatch(f, @"\.(dll|cs|vb)$", RegexOptions.IgnoreCase))
                    .Where(f => !Path.GetFileName(f).StartsWith("LemonUI", StringComparison.OrdinalIgnoreCase) || files.Count(x => x.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) == 1)
                    .Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? Game.RequiresOf("x.dll", Path.Combine(r.WorkDir, f)).Contains("shvdn") || Path.GetFileName(f).StartsWith("LemonUI", StringComparison.OrdinalIgnoreCase) : true)
                    .OrderBy(f => f.Count(c => c == '\\')).FirstOrDefault();
                if (dll != null) scriptRoot = Path.GetDirectoryName(dll) ?? "";
            }

            foreach (var f in files)
            {
                var it = new ImportItem { Source = Path.Combine(r.WorkDir, f), Shown = f };
                var name = Path.GetFileName(f);
                string baseDir = root ?? scriptRoot;
                bool inside = baseDir != null && (baseDir.Length == 0 || f.StartsWith(baseDir + "\\", StringComparison.OrdinalIgnoreCase));
                if (inside)
                {
                    var rel = baseDir.Length == 0 ? f : f.Substring(baseDir.Length + 1);
                    it.Target = root != null ? rel : "scripts\\" + rel;
                    it.Include = true;
                }
                else
                {
                    it.Target = name;
                    it.Include = false;
                    it.Note = baseDir == null ? "emplacement inconnu" : "hors du dossier principal";
                }
                if (Doc.IsMatch(name) || (name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) && !it.Target.Contains("\\") && Regex.IsMatch(name, "read|lis|install|info", RegexOptions.IgnoreCase)))
                { it.Include = false; it.Note = "documentation"; }
                if (name.EndsWith(".oiv", StringComparison.OrdinalIgnoreCase)) { it.Include = false; it.Note = "paquet OpenIV"; }
                // un Target qui sortirait du jeu ou réécrirait un fichier d'origine
                if (it.Target.Contains("..") || Path.IsPathRooted(it.Target)) { it.Include = false; it.Note = "chemin refusé"; }
                else if (Game.IsVanilla(it.Target)) { it.Include = false; it.Note = "fichier d'origine du jeu"; }
                r.Items.Add(it);
            }


            if (root == null && scriptRoot == null && r.OivFiles.Count == 0)
            {
                var dlcs = files.Where(f => Path.GetFileName(f).Equals("dlc.rpf", StringComparison.OrdinalIgnoreCase)).ToList();
                if (dlcs.Count > 0)
                {
                    foreach (var dlc in dlcs)
                    {
                        var dir = Path.GetDirectoryName(dlc) ?? "";
                        var pack = Regex.Replace((dir.Length > 0 ? Path.GetFileName(dir) : r.Name).ToLowerInvariant(), "[^a-z0-9_]+", "_").Trim('_');
                        if (pack.Length == 0) pack = "addon";
                        var it = r.Items.First(i => i.Shown == dlc);
                        it.Target = @"mods\update\x64\dlcpacks\" + pack + @"\dlc.rpf";
                        it.Include = true; it.Note = "pack add-on « " + pack + " »";
                        r.Patches.Add(Oiv.DlcListPatch(pack));
                    }
                    r.Warnings.Add("DLC « add-on » détecté : Garage le range dans le dossier mods et l'ajoute à dlclist.xml (retiré proprement à la désactivation).");
                }
                else
                    r.Warnings.Add("Je n'ai pas reconnu la structure de ce mod. Choisis toi-même les fichiers et leur destination.");
            }
        }

        static bool SafeRel(string rel)
        {
            if (string.IsNullOrEmpty(rel) || System.IO.Path.IsPathRooted(rel) || rel.Contains(":")) return false;
            foreach (var part in rel.Replace('/', '\\').Split('\\'))
                if (part == "..") return false;
            return true;
        }

        public static void Cleanup(ImportResult r)
        {
            try { if (r != null && Directory.Exists(r.WorkDir)) Directory.Delete(r.WorkDir, true); } catch { }
        }

        public static string OpenIvExe()
        {
            var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "New Technology Studio", "Apps", "OpenIV", "OpenIV.exe");
            return File.Exists(p) ? p : null;
        }
    }
}
