using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MyDashboard.GarageApp
{
    public class GarageException : Exception
    {
        public GarageException(string msg) : base(msg) { }
    }

    /// Résultat d'un calcul « je veux exactement ces mods actifs ».
    public class Plan
    {
        public List<Mod> ToEnable = new List<Mod>();
        public List<Mod> ToDisable = new List<Mod>();
        public List<Mod> AddedDeps = new List<Mod>();       // activés automatiquement
        public List<string> Missing = new List<string>();   // besoins introuvables dans la bibliothèque
        public List<string> Conflicts = new List<string>(); // "fichier : modA ↔ modB"
        public bool Empty { get { return ToEnable.Count == 0 && ToDisable.Count == 0; } }
    }

    /// Le moteur : bibliothèque, activation suivie, presets, sessions.
    public partial class Library
    {
        public Data D;
        public string GameDir { get { return D.GameDir; } }
        static readonly HashSet<string> SharedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "scripts", "mods" };

        public Library(Data d) { D = d; }
        public void Save() { Store.Save(D); }

        public Mod Find(string id) { return D.Mods.FirstOrDefault(m => m.Id == id); }
        public IEnumerable<Mod> ActiveMods { get { return D.Mods.Where(m => m.Active); } }

        string G(string rel) { return Path.Combine(GameDir, rel); }

        void EnsureGameClosed()
        {
            if (Game.IsRunning()) throw new GarageException("GTA V est ouvert : ferme le jeu avant de toucher aux mods.");
            if (!Game.IsGameDir(GameDir)) throw new GarageException("Dossier du jeu introuvable : " + GameDir);
        }

        // ================================================================ état du jeu

        /// rel -> mod actif qui le possède
        public Dictionary<string, Mod> Owners()
        {
            var o = new Dictionary<string, Mod>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in ActiveMods) foreach (var f in m.Files) o[f] = m;
            return o;
        }

        /// Fichiers moddés présents dans le jeu mais pas gérés par Garage.
        public List<string> Unmanaged()
        {
            var own = Owners();
            return Game.NonVanillaFiles(GameDir).Where(f => !own.ContainsKey(f)).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// Fichiers d'un mod actif qui ont disparu du jeu.
        public List<string> MissingFiles(Mod m)
        {
            if (!m.Active) return m.Files.Where(f => !File.Exists(Path.Combine(Store.ModStore(m.Id), f))).ToList();
            return m.Files.Where(f => !File.Exists(G(f))).ToList();
        }

        // ================================================================ calcul d'un plan

        public Mod ProviderOf(string need, ICollection<string> prefer)
        {
            var cands = D.Mods.Where(m => m.Provides.Contains(need)).ToList();
            return cands.FirstOrDefault(m => prefer.Contains(m.Id)) ?? cands.FirstOrDefault(m => m.Active) ?? cands.FirstOrDefault();
        }

        /// Ajoute les dépendances nécessaires à un ensemble d'ids.
        public HashSet<string> WithDeps(IEnumerable<string> ids, List<Mod> added, List<string> missing)
        {
            var set = new HashSet<string>(ids.Where(i => Find(i) != null));
            var queue = new Queue<string>(set);
            while (queue.Count > 0)
            {
                var m = Find(queue.Dequeue());
                foreach (var need in m.Requires)
                {
                    if (set.Any(i => Find(i).Provides.Contains(need))) continue;
                    if (need.StartsWith("file:") && File.Exists(G(need.Substring(5))) && OwnerOfFile(need.Substring(5)) == null) continue;
                    var p = ProviderOf(need, set);
                    if (p == null) { if (missing != null && !missing.Contains(need)) missing.Add(need); continue; }
                    set.Add(p.Id); queue.Enqueue(p.Id);
                    if (added != null) added.Add(p);
                }
            }
            return set;
        }

        public Plan PlanSet(IEnumerable<string> wantedIds, bool addDeps)
        {
            var p = new Plan();
            var wanted = addDeps ? WithDeps(wantedIds, p.AddedDeps, p.Missing) : new HashSet<string>(wantedIds.Where(i => Find(i) != null));
            p.ToDisable = ActiveMods.Where(m => !wanted.Contains(m.Id)).ToList();
            p.ToEnable = wanted.Select(Find).Where(m => !m.Active).ToList();
            p.AddedDeps = p.AddedDeps.Where(m => !m.Active).ToList();
            // conflits : deux mods voulus qui posent le même fichier
            var seen = new Dictionary<string, Mod>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in wanted.Select(Find))
                foreach (var f in m.Files)
                {
                    Mod other;
                    if (seen.TryGetValue(f, out other)) p.Conflicts.Add(f + " : " + other.Name + " ↔ " + m.Name);
                    else seen[f] = m;
                }
            return p;
        }

        /// Mods actifs qui ont besoin de ce que fournit m (et que personne d'autre de voulu ne fournit).
        public List<Mod> Dependants(Mod m, ICollection<string> remaining)
        {
            var res = new List<Mod>();
            foreach (var need in m.Provides)
            {
                if (remaining.Select(Find).Any(x => x != null && x.Id != m.Id && x.Provides.Contains(need))) continue;
                res.AddRange(remaining.Select(Find).Where(x => x != null && x.Id != m.Id && x.Requires.Contains(need)));
            }
            return res.Distinct().ToList();
        }

        /// Les autres mods (voulus) qui posent les mêmes fichiers que m.
        public List<Mod> Clashing(Mod m, IEnumerable<string> ids)
        {
            var mine = new HashSet<string>(m.Files, StringComparer.OrdinalIgnoreCase);
            return ids.Select(Find).Where(x => x != null && x.Id != m.Id && x.Files.Any(mine.Contains)).ToList();
        }

        // ================================================================ application

        /// Rend actifs exactement ces mods (après calcul du plan). Tout est annulé en cas d'erreur.
        public Plan ApplySet(IEnumerable<string> wantedIds, bool addDeps)
        {
            EnsureGameClosed();
            var plan = PlanSet(wantedIds, addDeps);
            if (plan.Conflicts.Count > 0)
                throw new GarageException("Ces mods posent les mêmes fichiers :\n\n" + string.Join("\n", plan.Conflicts.Take(8)));
            var journal = new List<KeyValuePair<string, string>>();   // déplacements faits (de, vers)
            var flags = D.Mods.ToDictionary(m => m.Id, m => m.Active);
            // listes aussi remises en cas d'erreur : sinon un mod réactivé perd la trace des fichiers d'origine qu'il remplace
            var overwrote = D.Mods.ToDictionary(m => m.Id, m => new List<string>(m.Overwrote ?? new List<string>()));
            var files = D.Mods.ToDictionary(m => m.Id, m => new List<string>(m.Files ?? new List<string>()));
            if (plan.Empty) return plan;
            var final = new HashSet<string>(ActiveMods.Select(m => m.Id).Except(plan.ToDisable.Select(m => m.Id)).Concat(plan.ToEnable.Select(m => m.Id)));
            var before = new HashSet<string>(ActiveMods.Select(m => m.Id));
            try
            {
                var present = SyncBefore(final);
                foreach (var m in plan.ToDisable) DisableOne(m, journal);
                foreach (var m in plan.ToEnable.OrderByDescending(x => x.Provides.Count)) EnableOne(m, journal);
                SyncAfter(final, present);
                Save();   // dans le try : si l'enregistrement échoue, les fichiers sont remis comme avant
            }
            catch (Exception ex)
            {
                for (int i = journal.Count - 1; i >= 0; i--)
                {
                    try { Directory.CreateDirectory(Path.GetDirectoryName(journal[i].Key)); File.Move(journal[i].Value, journal[i].Key); } catch { }
                }
                foreach (var m in D.Mods)
                {
                    bool a; if (flags.TryGetValue(m.Id, out a)) m.Active = a;
                    List<string> l;
                    if (overwrote.TryGetValue(m.Id, out l)) m.Overwrote = l;
                    if (files.TryGetValue(m.Id, out l)) m.Files = l;
                }
                try { SyncPatches(a => before, a => true); } catch { }
                try { Save(); } catch { }
                throw new GarageException("Rien n'a été changé, une erreur est survenue :\n" + ex.Message);
            }
            return plan;
        }

        void Move(string from, string to, List<KeyValuePair<string, string>> journal)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            if (File.Exists(to)) File.Delete(to);
            File.Move(from, to);
            journal.Add(new KeyValuePair<string, string>(from, to));
        }

        void EnableOne(Mod m, List<KeyValuePair<string, string>> journal)
        {
            var store = Store.ModStore(m.Id);
            var backup = Store.Backup(m.Id);
            m.Overwrote = new List<string>();
            foreach (var f in m.Files)
            {
                var src = Path.Combine(store, f);
                if (!File.Exists(src)) continue;   // fichier perdu : on ignore
                var dst = G(f);
                if (File.Exists(dst)) { Move(dst, Path.Combine(backup, f), journal); m.Overwrote.Add(f); }
                Move(src, dst, journal);
            }
            m.Active = true;
        }

        void DisableOne(Mod m, List<KeyValuePair<string, string>> journal)
        {
            SweepExtras(m);
            var store = Store.ModStore(m.Id);
            var backup = Store.Backup(m.Id);
            var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in m.Files)
            {
                var src = G(f);
                if (!File.Exists(src)) continue;
                Move(src, Path.Combine(store, f), journal);
                dirs.Add(Path.GetDirectoryName(src));
            }
            foreach (var f in m.Overwrote)
            {
                var b = Path.Combine(backup, f);
                if (File.Exists(b)) Move(b, G(f), journal);
            }
            m.Overwrote = new List<string>();
            m.Active = false;
            foreach (var d in dirs) PruneEmpty(d);
        }

        /// Supprime les dossiers vides laissés dans le jeu (jamais les dossiers d'origine ni scripts/mods).
        void PruneEmpty(string dir)
        {
            var root = GameDir.TrimEnd('\\');
            while (dir != null && dir.Length > root.Length && dir.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                var rel = Game.Rel(root, dir);
                if (Game.IsVanilla(rel + "\\x")) return;
                if (SharedDirs.Contains(rel)) return;
                try
                {
                    if (!Directory.Exists(dir) || Directory.EnumerateFileSystemEntries(dir).Any()) return;
                    Directory.Delete(dir);
                }
                catch { return; }
                dir = Path.GetDirectoryName(dir);
            }
        }

        /// Récupère les fichiers créés par le mod pendant qu'il était actif (logs, configs, dossiers).
        void SweepExtras(Mod m)
        {
            if (!Game.IsGameDir(GameDir)) return;
            var own = Owners();
            var mine = new HashSet<string>(m.Files, StringComparer.OrdinalIgnoreCase);
            var prefixes = Prefixes(m.Files);
            var topDirs = new HashSet<string>(m.Files.Where(f => f.Contains("\\")).Select(f => f.Split('\\')[0])
                .Where(d => !SharedDirs.Contains(d) && !Game.IsVanilla(d + "\\x")), StringComparer.OrdinalIgnoreCase);
            foreach (var f in Game.NonVanillaFiles(GameDir))
            {
                if (mine.Contains(f) || own.ContainsKey(f)) continue;
                var dir = Path.GetDirectoryName(f) ?? "";
                var name = Path.GetFileName(f);
                bool take = false;
                if (f.Contains("\\") && topDirs.Contains(f.Split('\\')[0])) take = true;
                else if ((dir == "" || dir.Equals("scripts", StringComparison.OrdinalIgnoreCase)) &&
                         prefixes.Any(p => p.Key.Equals(dir, StringComparison.OrdinalIgnoreCase) && name.StartsWith(p.Value, StringComparison.OrdinalIgnoreCase)))
                    take = true;
                else if (dir == "" && name.Equals("asiloader.log", StringComparison.OrdinalIgnoreCase) && m.Provides.Contains("asi")) take = true;
                if (take) { m.Files.Add(f); mine.Add(f); }
            }
        }

        /// (dossier, préfixe) qui identifient les fichiers d'un mod.
        static List<KeyValuePair<string, string>> Prefixes(IEnumerable<string> files)
        {
            var res = new List<KeyValuePair<string, string>>();
            foreach (var grp in files.GroupBy(f => Path.GetDirectoryName(f) ?? "", StringComparer.OrdinalIgnoreCase))
            {
                if (grp.Key != "" && !grp.Key.Equals("scripts", StringComparison.OrdinalIgnoreCase)) continue;
                var names = grp.Select(Path.GetFileName).ToList();
                foreach (var n in names)
                {
                    var ext = Path.GetExtension(n).ToLowerInvariant();
                    if (ext == ".asi" || ext == ".dll")
                    {
                        var b = Path.GetFileNameWithoutExtension(n);
                        if (b.Length >= 3) res.Add(new KeyValuePair<string, string>(grp.Key, b));
                    }
                }
                if (names.Count >= 2)
                {
                    var cp = names.Aggregate((a, b) => CommonPrefix(a, b));
                    if (cp.Length >= 3) res.Add(new KeyValuePair<string, string>(grp.Key, cp));
                }
            }
            return res;
        }

        static string CommonPrefix(string a, string b)
        {
            int i = 0;
            while (i < a.Length && i < b.Length && char.ToLowerInvariant(a[i]) == char.ToLowerInvariant(b[i])) i++;
            return a.Substring(0, i);
        }

        // ================================================================ création / suppression

        public static string NewId(string name, IEnumerable<Mod> existing)
        {
            var s = Regex.Replace(RemoveAccents(name ?? "mod").ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            if (s.Length == 0) s = "mod";
            if (s.Length > 40) s = s.Substring(0, 40).Trim('-');
            var ids = new HashSet<string>(existing.Select(m => m.Id));
            var id = s; int n = 2;
            while (ids.Contains(id) || Directory.Exists(Store.ModStore(id))) id = s + "-" + n++;
            return id;
        }

        static string RemoveAccents(string s)
        {
            var sb = new StringBuilder();
            foreach (var c in s.Normalize(NormalizationForm.FormD))
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString();
        }

        /// Recalcule type, dépendances et taille d'après les fichiers (là où ils sont).
        public void Describe(Mod m)
        {
            var root = m.Active ? GameDir : Store.ModStore(m.Id);
            m.Provides = m.Files.SelectMany(Game.ProvidesOf).Distinct().ToList();
            m.Requires = m.Files.SelectMany(f => Game.RequiresOf(f, Path.Combine(root, f)))
                .Concat(m.Patches.Where(p => !m.Files.Contains(p.Archive, StringComparer.OrdinalIgnoreCase)).Select(p => "file:" + p.Archive.ToLowerInvariant()))
                .Concat(m.Patches.Any(p => p.Archive.StartsWith("mods\\", StringComparison.OrdinalIgnoreCase)) ? new[] { "openiv" } : new string[0])
                .Distinct().Where(r => !m.Provides.Contains(r)).ToList();
            long size = 0;
            foreach (var f in m.Files) { try { size += new FileInfo(Path.Combine(root, f)).Length; } catch { } }
            m.Size = size;
            if (m.Patches.Count > 0) m.Kind = "OIV";
            else if (m.Provides.Count > 0 && m.Provides.Any(p => !p.StartsWith("file:"))) m.Kind = "Base";
            else if (m.Files.Any(f => f.StartsWith("mods\\", StringComparison.OrdinalIgnoreCase))) m.Kind = "Dossier mods";
            else if (m.Files.Any(f => f.EndsWith(".asi", StringComparison.OrdinalIgnoreCase))) m.Kind = "ASI";
            else if (m.Files.Any(f => f.StartsWith("scripts\\", StringComparison.OrdinalIgnoreCase))) m.Kind = "Script";
            else m.Kind = "Fichiers";
        }

        /// Range dans la bibliothèque des fichiers déjà présents dans le jeu (ils restent en place, actifs).
        public List<Mod> Adopt(Dictionary<string, List<string>> groups)
        {
            var own = Owners();
            var res = new List<Mod>();
            foreach (var g in groups)
            {
                var files = g.Value.Where(f => !own.ContainsKey(f) && File.Exists(G(f))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (files.Count == 0) continue;
                var name = string.IsNullOrWhiteSpace(g.Key) ? "Sans nom" : g.Key.Trim();
                var existing = D.Mods.FirstOrDefault(m => m.Active && m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (existing != null)
                {
                    existing.Files.AddRange(files.Where(f => !existing.Files.Contains(f)));
                    Describe(existing);
                    continue;
                }
                var mod = new Mod { Id = NewId(name, D.Mods), Name = name, Files = files, Active = true, Notes = "Adopté depuis le dossier du jeu" };
                Describe(mod);
                D.Mods.Add(mod);
                res.Add(mod);
                foreach (var f in files) own[f] = mod;
            }
            Save();
            return res;
        }

        /// Ajoute un mod importé : les fichiers sont copiés dans la bibliothèque (inactif).
        public Mod AddFromFiles(string name, List<KeyValuePair<string, string>> srcToRel, string notes)
        {
            return AddFromFiles(name, srcToRel, notes, null, "");
        }

        public Mod AddFromFiles(string name, List<KeyValuePair<string, string>> srcToRel, string notes, List<Patch> patches, string version)
        {
            var mod = new Mod { Name = name.Trim(), Notes = notes ?? "", Version = version ?? "" };
            mod.Id = NewId(mod.Name, D.Mods);
            var store = Store.ModStore(mod.Id);
            foreach (var kv in srcToRel)
            {
                var dst = Path.Combine(store, kv.Value);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.Copy(kv.Key, dst, true);
                if (!mod.Files.Contains(kv.Value, StringComparer.OrdinalIgnoreCase)) mod.Files.Add(kv.Value);
            }
            if (patches != null)
            {
                int n = 0;
                foreach (var p in patches)
                {
                    var c = new Patch { Archive = p.Archive, Nested = p.Nested.ToList(), Inner = p.Inner, Op = p.Op, Ops = p.Ops, Create = p.Create };
                    if (p.Blob != null)
                    {
                        c.Blob = "_patches\\" + (n++) + Path.GetExtension(p.Blob);
                        var dst = Path.Combine(store, c.Blob);
                        Directory.CreateDirectory(Path.GetDirectoryName(dst));
                        File.Copy(p.Blob, dst, true);
                    }
                    mod.Patches.Add(c);
                }
                Bake(mod);
            }
            Describe(mod);
            D.Mods.Add(mod);
            Save();
            return mod;
        }

        public void Delete(Mod m)
        {
            if (m.Active) ApplySet(ActiveMods.Where(x => x.Id != m.Id).Select(x => x.Id).ToList(), false);
            foreach (var dir in new[] { Store.ModStore(m.Id), Store.Backup(m.Id) })
            {
                if (!Directory.Exists(dir)) continue;
                try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(dir, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
                catch (Exception ex)
                {
                    // jamais de suppression définitive en douce : le message annonce la corbeille
                    throw new GarageException("Le mod n'a pas pu être mis à la corbeille (" + ex.Message + "). Rien n'a été supprimé de ta bibliothèque.");
                }
            }
            D.Mods.Remove(m);
            foreach (var p in D.Presets) p.ModIds.Remove(m.Id);
            Save();
        }

        // ================================================================ sessions (partie temporaire)

        public bool SessionRunning { get { return D.Session != null && D.Session.Running; } }

        public Plan StartSession(IEnumerable<string> wanted, string label, bool addDeps)
        {
            if (SessionRunning) throw new GarageException("Une partie temporaire est déjà en cours.");
            var restore = ActiveMods.Select(m => m.Id).ToList();
            var plan = ApplySet(wanted, addDeps);
            D.Session = new Session { Running = true, Label = label, RestoreIds = restore, Started = DateTime.Now };
            Save();
            return plan;
        }

        public void EndSession()
        {
            if (!SessionRunning) return;
            ApplySet(D.Session.RestoreIds.Where(i => Find(i) != null).ToList(), false);
            D.Session = null;
            Save();
        }

        public void ForgetSession() { D.Session = null; Save(); }

        // ================================================================ regroupement automatique

        static readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "ScriptHookV.dll", "Script Hook V + ASI Loader" }, { "ScriptHookV.log", "Script Hook V + ASI Loader" },
            { "dinput8.dll", "Script Hook V + ASI Loader" }, { "asiloader.log", "Script Hook V + ASI Loader" },
            { "OpenIV.asi", "OpenIV.asi" }, { "OpenIV.log", "OpenIV.asi" },
            { "args.txt", "Arguments de lancement (args.txt)" },
        };

        /// Propose un nom de groupe pour chaque fichier non géré.
        public static Dictionary<string, string> SuggestGroups(List<string> files)
        {
            var res = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // ancres : les .asi et .dll de la racine et de scripts\ donnent leur nom au groupe
            var anchors = files.Where(f => (Path.GetDirectoryName(f) ?? "") == "" && f.EndsWith(".asi", StringComparison.OrdinalIgnoreCase))
                .Select(f => Path.GetFileNameWithoutExtension(f)).Where(b => !Known.ContainsKey(b + ".asi")).ToList();
            foreach (var f in files)
            {
                var name = Path.GetFileName(f);
                var dir = Path.GetDirectoryName(f) ?? "";
                var top = f.Contains("\\") ? f.Split('\\')[0] : "";
                string g;
                if (Known.TryGetValue(name, out g) && dir == "") { }
                else if (name.StartsWith("ScriptHookVDotNet", StringComparison.OrdinalIgnoreCase) && dir == "") g = "ScriptHookVDotNet";
                else if (name.StartsWith("LemonUI", StringComparison.OrdinalIgnoreCase)) g = "LemonUI";
                else if (top.Equals("mods", StringComparison.OrdinalIgnoreCase)) g = "Dossier mods (OpenIV)";
                else if (f.IndexOf("\\dlcpacks\\", StringComparison.OrdinalIgnoreCase) >= 0 && Game.IsVanilla(top + "\\x"))
                {
                    var sub = f.Split('\\');
                    int i = Array.FindIndex(sub, x => x.Equals("dlcpacks", StringComparison.OrdinalIgnoreCase));
                    g = sub[i + 1] + " (DLC)";
                }
                else if (top.Equals("scripts", StringComparison.OrdinalIgnoreCase))
                {
                    var sub = f.Split('\\');
                    var b = sub.Length > 2 ? sub[1] : Path.GetFileNameWithoutExtension(name);
                    int us = b.IndexOf('_');
                    g = (us >= 2 ? b.Substring(0, us) : b) + " (script)";
                }
                else
                {
                    var key = dir == "" ? Path.GetFileNameWithoutExtension(name) : top;
                    var a = anchors.Where(x => key.StartsWith(x, StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(x => x.Length).FirstOrDefault();
                    g = a ?? key;
                }
                res[f] = g;
            }
            return res;
        }
    }
}
