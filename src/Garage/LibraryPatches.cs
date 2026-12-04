using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace MyDashboard.GarageApp
{
    /// Modifications à l'intérieur des archives : chaque fichier touché = contenu d'origine + modifs des mods actifs (dans l'ordre d'installation).
    /// Désactiver un mod = recalculer sans lui ; rien n'est jamais « défait » à la main.
    public partial class Library
    {
        IEnumerable<Mod> PatchMods { get { return D.Mods.Where(m => m.Patches.Count > 0); } }

        static string Hash(string s)
        {
            using (var sha = SHA1.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-", "").ToLowerInvariant();
        }

        PatchBase BaseOf(string key) { return D.Bases.FirstOrDefault(b => b.Key == key); }

        void CaptureBase(string key, byte[] current)
        {
            if (BaseOf(key) != null) return;
            var b = new PatchBase { Key = key, Exists = current != null };
            if (current != null)
            {
                Directory.CreateDirectory(Store.Bases);
                b.File = Hash(key) + ".bin";
                File.WriteAllBytes(Path.Combine(Store.Bases, b.File), current);
            }
            D.Bases.Add(b);
        }

        byte[] ReadBase(PatchBase b) { return b.Exists ? File.ReadAllBytes(Path.Combine(Store.Bases, b.File)) : null; }

        void WriteBase(PatchBase b, byte[] content)
        {
            b.Exists = content != null;
            if (content == null) return;
            Directory.CreateDirectory(Store.Bases);
            if (b.File == null) b.File = Hash(b.Key) + ".bin";
            File.WriteAllBytes(Path.Combine(Store.Bases, b.File), content);
        }

        byte[] ComposeFrom(byte[] start, string key, IList<Mod> mods)
        {
            var cur = start;
            foreach (var m in mods)
            {
                var store = Store.ModStore(m.Id);
                foreach (var p in m.Patches.Where(x => x.Key == key))
                    cur = Oiv.Apply(p, cur, blob => File.ReadAllBytes(Path.Combine(store, blob)));
            }
            return cur;
        }

        byte[] Compose(string key, byte[] current, IList<Mod> active)
        {
            CaptureBase(key, current);
            var b = BaseOf(key);
            var baseContent = ReadBase(b);
            // Le fichier a-t-il été modifié par quelqu'un d'autre (OpenIV…) depuis notre dernière écriture ?
            // Si oui, son contenu actuel devient la nouvelle origine (moins nos propres modifs) : on n'écrase jamais.
            var applied = b.Applied != null ? Ordered(b.Applied) : ActiveMods.Where(m => m.Patches.Any(p => p.Key == key)).OrderBy(m => m.Added).ThenBy(m => m.Id).ToList();
            byte[] expected;
            try { expected = ComposeFrom(baseContent, key, applied); } catch { expected = null; }
            if (!Same(expected, current))
            {
                var nb = current;
                for (int i = applied.Count - 1; i >= 0; i--)
                {
                    var store = Store.ModStore(applied[i].Id);
                    foreach (var p in applied[i].Patches.Where(x => x.Key == key).Reverse())
                        nb = Oiv.Unapply(p, nb, baseContent, blob => File.ReadAllBytes(Path.Combine(store, blob)));
                }
                WriteBase(b, nb);
                baseContent = nb;
            }
            var want = ComposeFrom(baseContent, key, active);
            b.Applied = active.Select(m => m.Id).ToList();
            return want;
        }

        static bool Same(byte[] a, byte[] b)
        {
            if (a == null || b == null) return a == b;
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// Ouvre une chaîne d'archives (disque › imbriquée › …), applique l'action, réenregistre tout.
        public static void WithChain(string diskPath, IList<string> nested, bool create, Action<Rpf7> act)
        {
            var temps = new List<string>();
            try
            {
                if (!File.Exists(diskPath))
                {
                    if (!create) throw new GarageException("Archive introuvable : " + diskPath);
                    Rpf7.CreateEmpty(diskPath);
                }
                using (var r = Rpf7.Open(diskPath, true))
                {
                    Nest(r, nested, 0, create, act, temps);
                    r.Save();
                }
            }
            finally { foreach (var t in temps) try { File.Delete(t); } catch { } }
        }

        static void Nest(Rpf7 parent, IList<string> nested, int i, bool create, Action<Rpf7> act, List<string> temps)
        {
            if (i >= nested.Count) { act(parent); return; }
            var e = parent.Find(nested[i]);
            Directory.CreateDirectory(Store.Temp);
            var tmp = Path.Combine(Store.Temp, "nest-" + Guid.NewGuid().ToString("N") + ".rpf");
            temps.Add(tmp);
            if (e == null)
            {
                if (!create) throw new GarageException("Archive imbriquée introuvable : " + nested[i]);
                Rpf7.CreateEmpty(tmp);
            }
            else parent.ExtractRaw(e, tmp);
            bool changed;
            using (var r = Rpf7.Open(tmp, true))
            {
                Nest(r, nested, i + 1, create, act, temps);
                changed = r.Dirty || e == null;
                r.Save();
            }
            if (changed) parent.PutRawFile(nested[i], tmp);
        }

        List<Mod> Ordered(ICollection<string> ids)
        {
            return D.Mods.Where(m => ids.Contains(m.Id) && m.Patches.Count > 0).OrderBy(m => m.Added).ThenBy(m => m.Id).ToList();
        }

        /// Met les archives présentes dans le jeu dans l'état voulu.
        /// archiveActive(archive) donne l'ensemble de mods à composer pour cette archive (vide = contenu d'origine).
        void SyncPatches(Func<string, ICollection<string>> archiveActive, Func<string, bool> filter)
        {
            var groups = PatchMods.SelectMany(m => m.Patches)
                .GroupBy(p => (p.Archive + "|" + string.Join("|", p.Nested)).ToLowerInvariant()).ToList();
            foreach (var grp in groups)
            {
                var sample = grp.First();
                if (!filter(sample.Archive)) continue;
                var disk = G(sample.Archive);
                if (!File.Exists(disk)) continue;
                var active = Ordered(archiveActive(sample.Archive));
                var keys = grp.Select(p => p.Key).Distinct().ToList();
                if (sample.Inner == null)
                {
                    // fichier texte/XML directement sur le disque
                    foreach (var key in keys)
                    {
                        var cur = File.ReadAllBytes(disk);
                        var want = Compose(key, cur, active);
                        if (Same(cur, want)) continue;
                        if (want == null) File.Delete(disk); else File.WriteAllBytes(disk, want);
                    }
                    continue;
                }
                bool create = grp.Any(p => p.Create);
                WithChain(disk, sample.Nested, create, r =>
                {
                    foreach (var key in keys)
                    {
                        var inner = grp.First(p => p.Key == key).Inner;
                        var cur = r.Read(inner);
                        var want = Compose(key, cur, active);
                        if (Same(cur, want)) continue;
                        if (want == null) r.Delete(inner); else r.Put(inner, want);
                    }
                });
            }
        }

        Mod OwnerOfFile(string rel)
        {
            return D.Mods.FirstOrDefault(m => m.Files.Any(f => f.Equals(rel, StringComparison.OrdinalIgnoreCase)));
        }

        /// Avant les déplacements : les archives qui restent reçoivent l'état final, celles qui partent reviennent à l'origine.
        HashSet<string> SyncBefore(HashSet<string> final)
        {
            var present = new HashSet<string>(PatchMods.SelectMany(m => m.Patches).Select(p => p.Archive).Where(a => File.Exists(G(a))), StringComparer.OrdinalIgnoreCase);
            SyncPatches(a =>
            {
                var owner = OwnerOfFile(a);
                bool stays = owner == null || final.Contains(owner.Id);
                return stays ? (ICollection<string>)final : new string[0];
            }, a => true);
            return present;
        }

        /// Après les déplacements : les archives qui viennent d'arriver reçoivent l'état final.
        void SyncAfter(HashSet<string> final, HashSet<string> presentBefore)
        {
            SyncPatches(a => final, a => !presentBefore.Contains(a));
        }

        /// Installe les modifs d'un paquet dans ses propres archives (celles qu'il apporte) au moment de l'import.
        void Bake(Mod mod)
        {
            var store = Store.ModStore(mod.Id);
            var own = mod.Patches.Where(p => p.Inner != null && (mod.Files.Any(f => f.Equals(p.Archive, StringComparison.OrdinalIgnoreCase))
                || (p.Create && p.Nested.Count == 0 && !File.Exists(G(p.Archive)) && OwnerOfFile(p.Archive) == null))).ToList();
            foreach (var grp in own.GroupBy(p => (p.Archive + "|" + string.Join("|", p.Nested)).ToLowerInvariant()))
            {
                var s = grp.First();
                var disk = Path.Combine(store, s.Archive);
                if (!mod.Files.Contains(s.Archive, StringComparer.OrdinalIgnoreCase)) mod.Files.Add(s.Archive);
                WithChain(disk, s.Nested, true, r =>
                {
                    foreach (var p in grp)
                    {
                        var cur = r.Read(p.Inner);
                        var want = Oiv.Apply(p, cur, blob => File.ReadAllBytes(Path.Combine(store, blob)));
                        if (want == null) r.Delete(p.Inner); else r.Put(p.Inner, want);
                    }
                });
            }
            mod.Patches = mod.Patches.Except(own).ToList();
        }

        // ================================================================ protection et séparation des packs

        /// Mods (actifs ou non) qui ont besoin de m et que rien d'autre ne satisfait.
        public List<Mod> NeededBy(Mod m)
        {
            var others = D.Mods.Where(x => x.Id != m.Id).ToList();
            return others.Where(x => x.Requires.Any(r => m.Provides.Contains(r) && !others.Any(o => o.Provides.Contains(r)))).ToList();
        }

        /// Contient une copie d'archive d'origine faite par OpenIV (que Garage ne sait pas recréer).
        public bool HoldsOpenIvCopy(Mod m)
        {
            return m.Files.Any(f => f.StartsWith("mods\\", StringComparison.OrdinalIgnoreCase) && f.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && Game.IsVanilla(f.Substring(5)));
        }

        const string UpdateRpf = @"mods\update\update.rpf";
        const string PackDir = @"mods\update\x64\dlcpacks\";

        static string PackOf(string f)
        {
            if (!f.StartsWith(PackDir, StringComparison.OrdinalIgnoreCase)) return null;
            var rest = f.Substring(PackDir.Length);
            int i = rest.IndexOf('\\');
            return i > 0 ? rest.Substring(0, i) : null;
        }

        /// Packs DLC ajoutés qu'on peut sortir de ce mod pour en faire des mods à part.
        public List<string> DetachablePacks(Mod m)
        {
            if (!m.Active) return new List<string>();
            var packs = m.Files.Select(PackOf).Where(p => p != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (packs.Count == 0 || m.Files.All(f => PackOf(f) != null)) return new List<string>();
            return packs;
        }

        public List<Mod> DetachPacks(Mod m, List<string> packs)
        {
            EnsureGameClosed();
            var disk = G(UpdateRpf);
            if (!File.Exists(disk)) throw new GarageException("update.rpf du dossier mods introuvable.");
            var problem = ArchiveProblem(UpdateRpf, false, new string[0]);
            if (problem != null) throw new GarageException(problem);
            var made = new List<Mod>();
            var key = Oiv.DlcListPatch("x").Key;
            byte[] current = null;
            using (var r = Rpf7.Open(disk, false)) current = r.Read(@"common\data\dlclist.xml");
            if (current == null) throw new GarageException("dlclist.xml introuvable dans update.rpf.");
            var listed = Oiv.DlcListPacks(current);

            var b = BaseOf(key);
            byte[] baseContent = b == null ? current : (b.Exists ? File.ReadAllBytes(Path.Combine(Store.Bases, b.File)) : null);
            var now = DateTime.Now;
            foreach (var pack in packs)
            {
                var files = m.Files.Where(f => string.Equals(PackOf(f), pack, StringComparison.OrdinalIgnoreCase)).ToList();
                if (files.Count == 0) continue;
                var exact = listed.FirstOrDefault(x => x.Equals(pack, StringComparison.OrdinalIgnoreCase));
                var mod = new Mod { Id = NewId(pack, D.Mods), Name = pack + " (DLC)", Files = files, Active = true, Added = now, Notes = "Séparé du dossier mods" };
                if (exact != null)
                {
                    mod.Patches.Add(Oiv.DlcListPatch(exact));
                    if (baseContent != null) baseContent = Oiv.RemoveDlcPack(baseContent, exact);
                }
                m.Files = m.Files.Except(files).ToList();
                D.Mods.Add(mod);
                made.Add(mod);
                now = now.AddMilliseconds(1);
            }
            // l'origine de dlclist.xml ne contient plus ces packs : ce sont leurs mods qui les ajoutent
            if (b == null) { CaptureBase(key, baseContent); b = BaseOf(key); }
            else if (b.Exists && baseContent != null) File.WriteAllBytes(Path.Combine(Store.Bases, b.File), baseContent);
            // le contenu actuel = origine + mods déjà appliqués + ces packs
            var prev = b.Applied ?? ActiveMods.Where(x => x.Patches.Any(p => p.Key == key) && !made.Contains(x)).Select(x => x.Id).ToList();
            b.Applied = prev.Concat(made.Where(x => x.Patches.Count > 0).Select(x => x.Id)).Distinct().ToList();
            foreach (var mod in made) Describe(mod);
            Describe(m);
            foreach (var p in D.Presets.Where(p => p.ModIds.Contains(m.Id))) p.ModIds.AddRange(made.Select(x => x.Id));
            var active = new HashSet<string>(ActiveMods.Select(x => x.Id));
            SyncPatches(a => active, a => a.Equals(UpdateRpf, StringComparison.OrdinalIgnoreCase));
            Save();
            return made;
        }

        /// Mods qui ne sont qu'un pack DLC du dossier mods, sans ligne dlclist gérée par Garage.
        public List<Mod> UnmanagedPackMods()
        {
            return D.Mods.Where(m => m.Active && m.Patches.Count == 0 && m.Files.Count > 0 && m.Files.All(f => PackOf(f) != null)
                && m.Files.Select(PackOf).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1).ToList();
        }

        /// Est-ce que le pack est déclaré dans le dlclist.xml actuel ?
        public bool PackListed(Mod m)
        {
            var pack = PackOf(m.Files[0]);
            using (var r = Rpf7.Open(G(UpdateRpf), false))
            {
                var dl = r.Read(@"common\data\dlclist.xml");
                return dl != null && Oiv.DlcListPacks(dl).Any(x => x.Equals(pack, StringComparison.OrdinalIgnoreCase));
            }
        }

        /// Confie à Garage la ligne dlclist.xml d'un pack : elle suivra l'interrupteur du mod.
        public void RegisterPacks(IList<Mod> mods)
        {
            EnsureGameClosed();
            var problem = ArchiveProblem(UpdateRpf, false, new string[0]);
            if (problem != null) throw new GarageException(problem);
            var key = Oiv.DlcListPatch("x").Key;
            var active = new HashSet<string>(ActiveMods.Select(x => x.Id));
            // 1) on se cale sur l'état actuel du fichier (modifs d'OpenIV comprises)
            SyncPatches(a => active, a => a.Equals(UpdateRpf, StringComparison.OrdinalIgnoreCase));
            byte[] current;
            using (var r = Rpf7.Open(G(UpdateRpf), false)) current = r.Read(@"common\data\dlclist.xml");
            if (current == null) throw new GarageException("dlclist.xml introuvable dans update.rpf.");
            CaptureBase(key, current);
            var b = BaseOf(key);
            var baseContent = ReadBase(b);
            var listed = Oiv.DlcListPacks(current);
            foreach (var m in mods)
            {
                var pack = PackOf(m.Files[0]);
                var exact = listed.FirstOrDefault(x => x.Equals(pack, StringComparison.OrdinalIgnoreCase)) ?? pack;
                // 2) la ligne quitte l'origine… 3) …et devient une modif du mod
                if (baseContent != null) baseContent = Oiv.RemoveDlcPack(baseContent, exact);
                m.Patches.Add(Oiv.DlcListPatch(exact));
                Describe(m);
            }
            WriteBase(b, baseContent);
            // le contenu actuel compte comme « avec ces mods appliqués » (s'ils n'y sont pas, le recalcul s'en rend compte)
            b.Applied = (b.Applied ?? new List<string>()).Concat(mods.Select(m => m.Id)).Distinct().ToList();
            SyncPatches(a => active, a => a.Equals(UpdateRpf, StringComparison.OrdinalIgnoreCase));
            Save();
        }

        /// Une archive visée est-elle modifiable ? (dans le jeu, ou rangée avec son mod)
        public string ArchiveProblem(string archiveRel, bool create, ICollection<string> providedByPackage)
        {
            if (providedByPackage.Contains(archiveRel, StringComparer.OrdinalIgnoreCase)) return null;
            string path = G(archiveRel);
            if (!File.Exists(path))
            {
                var owner = OwnerOfFile(archiveRel);
                if (owner != null && !owner.Active) path = Path.Combine(Store.ModStore(owner.Id), archiveRel);
            }
            if (!File.Exists(path))
            {
                if (create && !Game.IsVanilla(archiveRel.StartsWith("mods\\", StringComparison.OrdinalIgnoreCase) ? archiveRel.Substring(5) : archiveRel)) return null;
                return Path.GetFileName(archiveRel) + " n'est pas encore dans ton dossier mods. Garage ne sait pas déchiffrer les archives d'origine de Rockstar : installe ce paquet avec OpenIV (ou copie d'abord l'archive dans le dossier mods avec OpenIV).";
            }
            if (!archiveRel.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase)) return null;
            if (!Rpf7.IsEditable(Rpf7.PeekEncryption(path)))
                return Path.GetFileName(archiveRel) + " du dossier mods est encore chiffrée (copie brute de l'archive d'origine) : modifie-la une fois avec OpenIV ou installe ce paquet avec OpenIV.";
            return null;
        }
    }
}
