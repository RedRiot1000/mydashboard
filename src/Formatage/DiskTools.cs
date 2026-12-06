using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MyDashboard.FormatageApp
{
    /// <summary>Formater un volume, effacer un disque entier (diskpart, en administrateur) — avec les mêmes garde-fous que la page, revérifiés ici.</summary>
    public static class DiskTools
    {
        public static readonly string[] FileSystems = { "NTFS", "exFAT", "FAT32" };

        public static string Diskpart(string script)
        {
            var f = Path.Combine(Path.GetTempPath(), "mydashboard-diskpart-" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(f, script, Encoding.ASCII);
            try
            {
                var o = Backup.Run("diskpart", "/s \"" + f + "\"", 1800000);
                if (Regex.IsMatch(o, @"DiskPart a rencontré une erreur|DiskPart has encountered an error|Erreur du service de disque virtuel|Virtual Disk Service error|n'est pas valide|is not valid", RegexOptions.IgnoreCase))
                    throw new Exception("diskpart a refusé : " + Tail(o));
                return o;
            }
            finally { try { File.Delete(f); } catch { } }
        }

        static string Tail(string o)
        {
            var l = o.Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0 && !x.StartsWith("Microsoft DiskPart") && !x.StartsWith("Copyright") && !x.StartsWith("Sur l'ordinateur") && !x.StartsWith("On computer")).ToList();
            return string.Join(" ", l.Skip(Math.Max(0, l.Count - 3)));
        }

        static string CleanLabel(string s, int max)
        {
            var l = new string((s ?? "").Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_').ToArray()).Trim();
            return l.Length > max ? l.Substring(0, max) : l;
        }

        public static void FormatVolume(AdminTask t, Action<string, double> step)
        {
            var disks = Disks.Read(); var pf = Disks.PagefileLetters();
            var d = disks.FirstOrDefault(x => x.Volumes.Any(v => v.Letter == t.Letter.ToUpperInvariant()));
            if (d == null) throw new Exception("lecteur " + t.Letter + " introuvable");
            var vol = d.Volumes.First(v => v.Letter == t.Letter.ToUpperInvariant());
            var why = Disks.WhyNotVolume(d, vol, pf);
            if (why != null) throw new Exception("refusé : " + why);
            if (!FileSystems.Contains(t.FileSystem)) throw new Exception("système de fichiers inconnu");
            if (t.FileSystem == "FAT32" && vol.Size > 32L * 1024 * 1024 * 1024) throw new Exception("FAT32 n'est possible que jusqu'à 32 Go : choisis exFAT ou NTFS");
            step("Formatage de " + t.Letter + "…", -1);
            Diskpart("select volume " + t.Letter.TrimEnd(':') + "\r\nformat fs=" + t.FileSystem.ToLowerInvariant() + " label=\"" + CleanLabel(t.Label, t.FileSystem == "NTFS" ? 32 : 11) + "\" quick override\r\nexit\r\n");
        }

        public static void WipeDisk(AdminTask t, Action<string, double> step)
        {
            var disks = Disks.Read(); var pf = Disks.PagefileLetters();
            var d = disks.FirstOrDefault(x => x.Number == t.Disk);
            if (d == null) throw new Exception("disque n° " + t.Disk + " introuvable");
            var why = Disks.WhyNotDisk(d, pf);
            if (why != null) throw new Exception("refusé : " + why);
            if (!FileSystems.Contains(t.FileSystem)) throw new Exception("système de fichiers inconnu");
            string letter = (t.Letter ?? "").TrimEnd(':').ToUpperInvariant();
            step("Effacement du disque n° " + d.Number + "…", -1);
            var sb = new StringBuilder();
            sb.Append("select disk " + d.Number + "\r\nattributes disk clear readonly noerr\r\nonline disk noerr\r\nclean\r\nconvert " + (t.FileSystem == "FAT32" ? "mbr" : "gpt") + "\r\n");
            sb.Append(t.FileSystem == "FAT32" && d.Size > 32L * 1024 * 1024 * 1024 ? "create partition primary size=" + t.Fat32Mb + "\r\n" : "create partition primary\r\n");
            sb.Append("format fs=" + t.FileSystem.ToLowerInvariant() + " label=\"" + CleanLabel(t.Label, t.FileSystem == "NTFS" ? 32 : 11) + "\" quick\r\n");
            sb.Append(letter.Length == 1 && !DriveInfo.GetDrives().Any(x => x.Name.StartsWith(letter, StringComparison.OrdinalIgnoreCase)) ? "assign letter=" + letter + "\r\n" : "assign\r\n");
            sb.Append("exit\r\n");
            Diskpart(sb.ToString());
        }
    }

    /// <summary>Clé USB d'installation de Windows à partir d'un ISO : FAT32 (démarre sur tous les PC UEFI), install.wim découpé s'il dépasse 4 Go.</summary>
    public static class UsbKey
    {
        public static void Make(AdminTask t, Action<string, double> step)
        {
            var disks = Disks.Read();
            var keys = Disks.UsbKeys(disks, t.AllowVirtual);
            var d = keys.FirstOrDefault(x => x.Number == t.Disk);
            if (d == null)
            {
                var any = disks.FirstOrDefault(x => x.Number == t.Disk);
                throw new Exception(any == null ? "clé introuvable (débranchée ?)" : "refusé : le disque n° " + t.Disk + " (" + any.Name + ") n'est pas une clé USB utilisable");
            }
            if (!File.Exists(t.Iso)) throw new Exception("fichier ISO introuvable");
            step("Ouverture de l'ISO…", 0.01);
            string iso = Mount(t.Iso);
            try
            {
                string src = iso + "\\";
                string wim = File.Exists(src + @"sources\install.wim") ? src + @"sources\install.wim" : File.Exists(src + @"sources\install.esd") ? src + @"sources\install.esd" : null;
                if (wim == null || !File.Exists(src + @"efi\boot\bootx64.efi")) throw new Exception("cet ISO n'est pas un ISO d'installation de Windows (pas de sources\\install.wim ni de efi\\boot)");
                long wimLen = new FileInfo(wim).Length;
                bool split = wim.EndsWith(".wim", StringComparison.OrdinalIgnoreCase) && wimLen > t.SplitMb * 1024 * 1024;
                if (wimLen >= 4L * 1024 * 1024 * 1024 && !split) throw new Exception("install.esd de plus de 4 Go : impossible sur une clé FAT32");
                var files = Directory.GetFiles(src, "*", SearchOption.AllDirectories).Where(f => !(split && string.Equals(f, wim, StringComparison.OrdinalIgnoreCase))).ToList();
                long total = files.Sum(f => new FileInfo(f).Length) + (split ? wimLen : 0);
                if (total > d.Size * 0.95) throw new Exception("clé trop petite (" + Disks.Gb(d.Size) + " pour " + Disks.Gb(total) + ")");

                step("Préparation de la clé (tout est effacé)…", 0.03);
                long part = Math.Min(t.Fat32Mb, d.Size / (1024 * 1024) - 8);
                DiskTools.Diskpart("select disk " + d.Number + "\r\nattributes disk clear readonly noerr\r\nonline disk noerr\r\nclean\r\nconvert mbr\r\ncreate partition primary size=" + part + "\r\nformat fs=fat32 label=\"WINDOWS\" quick\r\nactive\r\nassign\r\nexit\r\n");
                string key = null;
                for (int i = 0; i < 20 && key == null; i++)
                {
                    var v = Disks.Read().First(x => x.Number == d.Number).Volumes.FirstOrDefault(x => x.Letter.Length > 0);
                    if (v != null) key = v.Letter; else System.Threading.Thread.Sleep(500);
                }
                if (key == null) throw new Exception("la clé n'a pas reçu de lettre après le formatage");
                string dst = key + "\\";

                long done = 0; var buf = new byte[4 << 20];
                foreach (var f in files)
                {
                    var rel = f.Substring(src.Length);
                    var to = Path.Combine(dst, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    using (var a = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16))
                    using (var b = new FileStream(to, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                    {
                        int n; var last = DateTime.MinValue;
                        while ((n = a.Read(buf, 0, buf.Length)) > 0)
                        {
                            b.Write(buf, 0, n); done += n;
                            if ((DateTime.Now - last).TotalMilliseconds > 500) { last = DateTime.Now; step("Copie de Windows sur la clé…", 0.05 + 0.9 * done / Math.Max(1, total)); }
                        }
                    }
                    File.SetAttributes(to, FileAttributes.Normal);
                }
                if (split)
                {
                    step("Découpage de install.wim (plus de 4 Go) en morceaux…", 0.05 + 0.9 * done / Math.Max(1, total));
                    var o = Backup.Run("dism", "/Split-Image /ImageFile:\"" + wim + "\" /SWMFile:\"" + Path.Combine(dst, @"sources\install.swm") + "\" /FileSize:" + t.SplitMb, 3600000);
                    if (!File.Exists(Path.Combine(dst, @"sources\install.swm"))) throw new Exception("découpage de install.wim impossible : " + o.Trim().Split('\n').Last().Trim());
                }
                step("Vérification…", 0.97);
                if (!File.Exists(Path.Combine(dst, @"efi\boot\bootx64.efi"))) throw new Exception("fichier de démarrage manquant sur la clé");
                AdminResult = key;
            }
            finally { Dismount(t.Iso); }
            step("Clé prête : " + AdminResult, 1);
        }

        public static string AdminResult;

        static string Mount(string iso)
        {
            var o = Backup.Run("powershell", "-NoProfile -NonInteractive -Command \"$v = Mount-DiskImage -ImagePath '" + iso.Replace("'", "''") + "' -PassThru | Get-Volume; $v.DriveLetter\"", 120000);
            var m = Regex.Match(o, @"^\s*([A-Z])\s*$", RegexOptions.Multiline);
            if (!m.Success)
            {
                // déjà monté : on retrouve sa lettre
                o = Backup.Run("powershell", "-NoProfile -NonInteractive -Command \"(Get-DiskImage -ImagePath '" + iso.Replace("'", "''") + "' | Get-Volume).DriveLetter\"", 60000);
                m = Regex.Match(o, @"^\s*([A-Z])\s*$", RegexOptions.Multiline);
            }
            if (!m.Success) throw new Exception("impossible d'ouvrir l'ISO : " + o.Trim());
            return m.Groups[1].Value + ":";
        }

        static void Dismount(string iso)
        {
            try { Backup.Run("powershell", "-NoProfile -NonInteractive -Command \"Dismount-DiskImage -ImagePath '" + iso.Replace("'", "''") + "' | Out-Null\"", 60000); } catch { }
        }
    }
}
