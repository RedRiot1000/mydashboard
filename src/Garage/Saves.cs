using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MyDashboard.GarageApp
{
    /// <summary>Une partie du mode histoire (fichier SGTA5000x d'un profil).</summary>
    public class SaveSlot
    {
        public string File, Game, Profile;
        public int Slot;                      // 0 à 14 = emplacements, 15 = sauvegarde auto
        public bool Auto { get { return Slot == 15; } }
        public string Title, Mission;
        public double Percent = -1;
        public DateTime? Saved;
        public long Size;
    }

    public class SnapshotInfo
    {
        public string Label;
        public bool Auto;
        public DateTime When;
        public string Signature;
        public int Count;
        public long Size;
        public string Best;
        public double BestPct = -1;
    }

    public class SaveSnapshot
    {
        public string Dir;
        public SnapshotInfo Info;
    }

    public class SaveSettings { public bool Auto = true; }

    /// <summary>Copies des parties de GTA V (mode histoire) : liste, copie, restauration, ménage des copies automatiques.</summary>
    public static class Saves
    {
        /// <summary>Dossier « Rockstar Games » des Documents (remplacé par un dossier d'essai dans les tests).</summary>
        public static string DocsRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Rockstar Games");
        public static readonly string[] Games = { "GTA V", "GTAV Enhanced" };
        public const int KeepAuto = 30;
        public static string BackupRoot { get { return Path.Combine(Store.Dir, "parties"); } }
        static string SettingsFile { get { return Path.Combine(BackupRoot, "reglages.json"); } }
        static JavaScriptSerializer Ser() { return new JavaScriptSerializer(); }

        public static string GameLabel(string g) { return g == "GTAV Enhanced" ? "GTA V Enhanced" : "GTA V Legacy"; }

        // =============================================================== lecture

        static bool IsSaveFile(string name) { return Regex.IsMatch(name, @"^SGTA5\d{4}(\.bak)?$", RegexOptions.IgnoreCase); }

        /// <summary>Dossiers de profils : &lt;Rockstar Games&gt;\&lt;jeu&gt;\Profiles\&lt;id&gt;.</summary>
        public static List<string[]> ProfileDirs(string root)
        {
            var l = new List<string[]>();
            foreach (var g in Games)
            {
                var p = Path.Combine(root, g, "Profiles");
                if (!Directory.Exists(p)) continue;
                foreach (var d in Directory.GetDirectories(p))
                    if (Directory.GetFiles(d).Any(f => IsSaveFile(Path.GetFileName(f)))) l.Add(new[] { g, Path.GetFileName(d), d });
            }
            return l;
        }

        public static List<SaveSlot> Current() { return Read(DocsRoot); }

        public static List<SaveSlot> Read(string root)
        {
            var res = new List<SaveSlot>();
            foreach (var p in ProfileDirs(root))
                foreach (var f in Directory.GetFiles(p[2]))
                {
                    var n = Path.GetFileName(f);
                    var m = Regex.Match(n, @"^SGTA5(\d{4})$", RegexOptions.IgnoreCase);
                    if (!m.Success) continue;
                    var s = new SaveSlot { File = f, Game = p[0], Profile = p[1], Slot = int.Parse(m.Groups[1].Value), Size = new FileInfo(f).Length };
                    ParseTitle(s);
                    if (!s.Saved.HasValue) s.Saved = File.GetLastWriteTime(f);
                    res.Add(s);
                }
            return res.OrderBy(s => s.Game).ThenBy(s => s.Auto ? 1 : 0).ThenBy(s => s.Slot).ToList();
        }

        /// <summary>L'en-tête commence par 00 00 00 01 puis le titre en UTF-16 : « (Auto) Mission (69.2%) - 10/23/26 00:35:17 ».</summary>
        public static void ParseTitle(SaveSlot s)
        {
            try
            {
                var buf = new byte[260];
                int got;
                using (var fs = new FileStream(s.File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) got = fs.Read(buf, 0, buf.Length);
                if (got < 8 || buf[0] != 0 || buf[1] != 0 || buf[2] != 0 || buf[3] != 1) return;
                int end = 4;
                while (end + 1 < got && (buf[end] != 0 || buf[end + 1] != 0)) end += 2;
                s.Title = Encoding.Unicode.GetString(buf, 4, end - 4).Trim();
                var m = Regex.Match(s.Title, @"^(?:\([^)]*\)\s*)?(?<m>.*?)\s*\((?<p>[\d.,]+)\s*%\)\s*-\s*(?<d>\d{1,2}/\d{1,2}/\d{2,4}\s+\d{1,2}:\d{2}(:\d{2})?)\s*$");
                if (!m.Success) { s.Mission = s.Title; return; }
                s.Mission = m.Groups["m"].Value.Trim();
                double pct;
                if (double.TryParse(m.Groups["p"].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out pct)) s.Percent = pct;
                DateTime dt;
                if (DateTime.TryParseExact(m.Groups["d"].Value, new[] { "MM/dd/yy HH:mm:ss", "M/d/yy H:mm:ss", "MM/dd/yyyy HH:mm:ss", "MM/dd/yy HH:mm" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) s.Saved = dt;
            }
            catch { }
        }

        /// <summary>Empreinte des fichiers de parties : sert à ne pas recopier ce qui n'a pas changé.</summary>
        static string Signature(string root)
        {
            var sb = new StringBuilder();
            foreach (var p in ProfileDirs(root))
                foreach (var f in Directory.GetFiles(p[2]).Where(x => IsSaveFile(Path.GetFileName(x))).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    var fi = new FileInfo(f);
                    sb.Append(p[0]).Append('/').Append(p[1]).Append('/').Append(fi.Name).Append('|').Append(fi.Length).Append('|').Append(fi.LastWriteTimeUtc.Ticks).Append('\n');
                }
            using (var h = SHA1.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()))).Replace("-", "");
        }

        // =============================================================== copies

        public static List<SaveSnapshot> Snapshots()
        {
            var l = new List<SaveSnapshot>();
            if (!Directory.Exists(BackupRoot)) return l;
            foreach (var d in Directory.GetDirectories(BackupRoot))
            {
                var f = Path.Combine(d, "copie.json");
                if (!File.Exists(f)) continue;
                try { l.Add(new SaveSnapshot { Dir = d, Info = Ser().Deserialize<SnapshotInfo>(File.ReadAllText(f, Encoding.UTF8)) }); } catch { }
            }
            return l.OrderByDescending(s => s.Info.When).ToList();
        }

        /// <summary>Copie toutes les parties. Pour une copie automatique, rien n'est fait si elles n'ont pas changé depuis la dernière copie (renvoie null).</summary>
        public static SaveSnapshot Backup(string label, bool auto)
        {
            var slots = Current();
            if (slots.Count == 0) return null;
            var sig = Signature(DocsRoot);
            var last = Snapshots().FirstOrDefault();
            if (auto && last != null && last.Info.Signature == sig) return null;
            var when = DateTime.Now;
            var name = when.ToString("yyyy-MM-dd_HH-mm-ss");
            var dir = Path.Combine(BackupRoot, name);
            for (int i = 2; Directory.Exists(dir); i++) dir = Path.Combine(BackupRoot, name + "_" + i);
            var tmp = dir + ".tmp";
            Directory.CreateDirectory(tmp);
            long size = 0;
            foreach (var p in ProfileDirs(DocsRoot))
            {
                var to = Path.Combine(tmp, p[0], p[1]);
                Directory.CreateDirectory(to);
                foreach (var f in Directory.GetFiles(p[2]).Where(x => IsSaveFile(Path.GetFileName(x))))
                {
                    var dst = Path.Combine(to, Path.GetFileName(f));
                    // le jeu peut avoir le fichier ouvert : lecture partagée
                    using (var src = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var o = File.Create(dst)) src.CopyTo(o);
                    File.SetLastWriteTimeUtc(dst, File.GetLastWriteTimeUtc(f));
                    size += new FileInfo(dst).Length;
                }
            }
            var best = slots.OrderByDescending(s => s.Percent).ThenByDescending(s => s.Saved).First();
            var info = new SnapshotInfo { Label = label, Auto = auto, When = when, Signature = sig, Count = slots.Count, Size = size, Best = best.Mission, BestPct = best.Percent };
            File.WriteAllText(Path.Combine(tmp, "copie.json"), Ser().Serialize(info), Encoding.UTF8);
            Directory.Move(tmp, dir);
            if (auto) Prune();
            return new SaveSnapshot { Dir = dir, Info = info };
        }

        /// <summary>Garde les copies faites à la main, et les 30 copies automatiques les plus récentes.</summary>
        public static int Prune()
        {
            int n = 0;
            foreach (var s in Snapshots().Where(x => x.Info.Auto).Skip(KeepAuto).ToList())
                if (Inside(s.Dir)) { try { Directory.Delete(s.Dir, true); n++; } catch { } }
            return n;
        }

        static bool Inside(string dir)
        {
            var root = Path.GetFullPath(BackupRoot).TrimEnd('\\') + "\\";
            return Path.GetFullPath(dir).StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Parties contenues dans une copie (titres relus dans les fichiers copiés).</summary>
        public static List<SaveSlot> SlotsOf(SaveSnapshot s)
        {
            var res = new List<SaveSlot>();
            foreach (var g in Games)
            {
                var gd = Path.Combine(s.Dir, g);
                if (!Directory.Exists(gd)) continue;
                foreach (var pd in Directory.GetDirectories(gd))
                    foreach (var f in Directory.GetFiles(pd))
                    {
                        var m = Regex.Match(Path.GetFileName(f), @"^SGTA5(\d{4})$", RegexOptions.IgnoreCase);
                        if (!m.Success) continue;
                        var x = new SaveSlot { File = f, Game = g, Profile = Path.GetFileName(pd), Slot = int.Parse(m.Groups[1].Value), Size = new FileInfo(f).Length };
                        ParseTitle(x);
                        res.Add(x);
                    }
            }
            return res.OrderBy(x => x.Game).ThenBy(x => x.Auto ? 1 : 0).ThenBy(x => x.Slot).ToList();
        }

        /// <summary>Remet les parties d'une copie. Les parties actuelles sont d'abord copiées (« Avant restauration »), donc rien n'est perdu.</summary>
        public static SaveSnapshot Restore(SaveSnapshot s)
        {
            if (Game.IsRunning()) throw new GarageException("GTA V est ouvert : ferme le jeu avant de remettre une partie.");
            if (!Inside(s.Dir) || !Directory.Exists(s.Dir)) throw new GarageException("Copie introuvable.");
            var safety = Backup("Avant restauration", false);
            foreach (var g in Games)
            {
                var gd = Path.Combine(s.Dir, g);
                if (!Directory.Exists(gd)) continue;
                foreach (var pd in Directory.GetDirectories(gd))
                {
                    var target = Path.Combine(DocsRoot, g, "Profiles", Path.GetFileName(pd));
                    Directory.CreateDirectory(target);
                    foreach (var f in Directory.GetFiles(target).Where(x => IsSaveFile(Path.GetFileName(x)))) File.Delete(f);
                    foreach (var f in Directory.GetFiles(pd).Where(x => IsSaveFile(Path.GetFileName(x))))
                    {
                        var dst = Path.Combine(target, Path.GetFileName(f));
                        File.Copy(f, dst, true);
                        File.SetLastWriteTimeUtc(dst, File.GetLastWriteTimeUtc(f));
                    }
                }
            }
            return safety;
        }

        /// <summary>Supprime une copie (à la Corbeille).</summary>
        public static void Delete(SaveSnapshot s)
        {
            if (!Inside(s.Dir)) throw new GarageException("Dossier inattendu.");
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(s.Dir, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }

        public static SaveSettings LoadSettings()
        {
            try { if (File.Exists(SettingsFile)) return Ser().Deserialize<SaveSettings>(File.ReadAllText(SettingsFile, Encoding.UTF8)) ?? new SaveSettings(); } catch { }
            return new SaveSettings();
        }

        public static void SaveSettingsFile(SaveSettings s)
        {
            try { Directory.CreateDirectory(BackupRoot); File.WriteAllText(SettingsFile, Ser().Serialize(s), Encoding.UTF8); } catch { }
        }

        /// <summary>Copie automatique (si activée et si les parties ont changé). Ne lève jamais d'erreur.</summary>
        public static SaveSnapshot AutoBackup(string label)
        {
            try { return LoadSettings().Auto ? Backup(label, true) : null; }
            catch { return null; }
        }

        // =============================================================== test sans fenêtre

        static byte[] FakeSave(string title, int size)
        {
            var b = new byte[size];
            b[3] = 1;
            var t = Encoding.Unicode.GetBytes(title);
            Array.Copy(t, 0, b, 4, t.Length);
            for (int i = 0x104; i < size; i++) b[i] = (byte)(i * 7 + title.Length);
            return b;
        }

        /// <summary>--garage-saves-test rapport --docs &lt;dossier d'essai&gt; --data &lt;dossier d'essai&gt; : les deux chemins doivent contenir « test ».</summary>
        public static int SelfTest(string report, string docs, string data)
        {
            var sb = new StringBuilder();
            int fails = 0;
            Action<bool, string> check = (c, what) => { sb.AppendLine((c ? "OK    " : "ÉCHEC ") + what); if (!c) fails++; };
            try
            {
                if (docs == null || data == null || docs.IndexOf("test", StringComparison.OrdinalIgnoreCase) < 0 || data.IndexOf("test", StringComparison.OrdinalIgnoreCase) < 0)
                    throw new Exception("--docs et --data doivent être des dossiers d'essai (avec « test » dans le nom)");
                if (Directory.Exists(docs) && Directory.EnumerateFileSystemEntries(docs).Any()) throw new Exception("--docs doit être un dossier neuf");
                if (Directory.Exists(data) && Directory.EnumerateFileSystemEntries(data).Any()) throw new Exception("--data doit être un dossier neuf");
                DocsRoot = docs; Store.Init(data);

                // lecture seule des vraies parties : juste les titres
                var real = Read(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Rockstar Games"));
                sb.AppendLine("Vraies parties (lecture seule) : " + real.Count);
                foreach (var r in real) sb.AppendLine("  " + GameLabel(r.Game) + " " + r.Profile + " #" + r.Slot + " : " + r.Mission + " · " + r.Percent + " % · " + r.Saved);

                var prof = Path.Combine(docs, "GTA V", "Profiles", "ABCD1234");
                Directory.CreateDirectory(prof);
                File.WriteAllBytes(Path.Combine(prof, "SGTA50000"), FakeSave("Le coup de Merryweather (35.4%) - 03/29/23 16:26:01", 4000));
                File.WriteAllBytes(Path.Combine(prof, "SGTA50015"), FakeSave("(Auto) Carnage : Vagos (69.2%) - 10/23/26 00:35:17", 4100));
                File.WriteAllBytes(Path.Combine(prof, "SGTA50015.bak"), FakeSave("(Auto) Carnage : Vagos (69.0%) - 10/23/26 00:05:00", 4100));
                File.WriteAllText(Path.Combine(prof, "pc_settings.bin"), "réglages");

                var cur = Current();
                check(cur.Count == 2, "2 parties lues (le .bak et les réglages ne comptent pas)");
                var a = cur.FirstOrDefault(s => s.Slot == 0); var au = cur.FirstOrDefault(s => s.Auto);
                check(a != null && a.Mission == "Le coup de Merryweather" && Math.Abs(a.Percent - 35.4) < 0.01 && a.Saved == new DateTime(2023, 3, 29, 16, 26, 1), "titre, % et date lus");
                check(au != null && au.Mission == "Carnage : Vagos" && Math.Abs(au.Percent - 69.2) < 0.01, "sauvegarde auto : « (Auto) » retiré du nom");

                var s1 = Backup("Faite à la main", false);
                check(s1 != null && File.Exists(Path.Combine(s1.Dir, "GTA V", "ABCD1234", "SGTA50000")) && File.Exists(Path.Combine(s1.Dir, "GTA V", "ABCD1234", "SGTA50015.bak")), "copie faite (avec le .bak)");
                check(!File.Exists(Path.Combine(s1.Dir, "GTA V", "ABCD1234", "pc_settings.bin")), "les réglages du jeu ne sont pas copiés");
                check(s1 != null && s1.Info.Best == "Carnage : Vagos" && s1.Info.Count == 2, "résumé de la copie : meilleure partie");
                check(Backup("Avant une partie", true) == null, "copie auto sautée si rien n'a changé");

                var oldBytes = File.ReadAllBytes(Path.Combine(prof, "SGTA50000"));
                File.WriteAllBytes(Path.Combine(prof, "SGTA50000"), FakeSave("Le grand coup (91.0%) - 11/30/26 21:00:00", 4200));
                File.SetLastWriteTime(Path.Combine(prof, "SGTA50000"), DateTime.Now.AddMinutes(5));
                File.WriteAllBytes(Path.Combine(prof, "SGTA50003"), FakeSave("Nouvelle partie (2.0%) - 11/30/26 22:00:00", 3000));
                System.Threading.Thread.Sleep(1100);
                var s2 = Backup("Avant une partie", true);
                check(s2 != null && s2.Info.Auto && s2.Info.Count == 3, "copie auto faite quand une partie change");

                System.Threading.Thread.Sleep(1100);
                var safety = Restore(s1);
                check(oldBytes.SequenceEqual(File.ReadAllBytes(Path.Combine(prof, "SGTA50000"))), "restauration : l'ancienne partie est revenue");
                check(!File.Exists(Path.Combine(prof, "SGTA50003")), "restauration : la partie créée après la copie est retirée");
                check(File.Exists(Path.Combine(prof, "pc_settings.bin")), "restauration : les réglages du jeu ne sont pas touchés");
                check(safety != null && safety.Info.Label == "Avant restauration" && File.Exists(Path.Combine(safety.Dir, "GTA V", "ABCD1234", "SGTA50003")), "copie « Avant restauration » avec la partie retirée");
                check(SlotsOf(s2).Any(x => x.Mission == "Le grand coup"), "titres relus dans une copie");

                // ménage : 30 copies auto gardées, les manuelles jamais supprimées
                for (int i = 0; i < 34; i++)
                {
                    var d = Path.Combine(BackupRoot, "2020-01-01_00-00-" + i.ToString("00"));
                    Directory.CreateDirectory(d);
                    File.WriteAllText(Path.Combine(d, "copie.json"), Ser().Serialize(new SnapshotInfo { Label = "Avant une partie", Auto = true, When = new DateTime(2020, 1, 1).AddMinutes(i), Signature = "x" + i }), Encoding.UTF8);
                }
                int removed = Prune();
                var all = Snapshots();
                check(all.Count(x => x.Info.Auto) == KeepAuto && removed == 5, "ménage : " + KeepAuto + " copies auto gardées (" + removed + " anciennes retirées)");
                check(all.Any(x => x.Info.Label == "Faite à la main") && all.Any(x => x.Info.Label == "Avant restauration"), "ménage : copies manuelles gardées");
                check(all.Any(x => x.Dir == s2.Dir), "ménage : la copie auto la plus récente est gardée");
                check(!Inside(Path.Combine(docs, "GTA V")), "jamais rien supprimé hors du dossier des copies");
            }
            catch (Exception ex) { fails++; sb.AppendLine("ERREUR " + ex); }
            File.WriteAllText(report, (fails == 0 ? "TOUT BON" : fails + " ÉCHEC(S)") + Environment.NewLine + sb, new UTF8Encoding(true));
            return fails == 0 ? 0 : 1;
        }
    }
}
