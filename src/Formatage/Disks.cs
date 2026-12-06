using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;

namespace MyDashboard.FormatageApp
{
    public class PVolume
    {
        public string Letter = "", Label = "", FileSystem = "";
        public long Size, Free;
        public int Disk, Partition;
        public bool Esp, Boot, System;
    }

    public class PDisk
    {
        public int Number, Bus;
        public string Name = "";
        public long Size;
        public bool Boot, System, HasEsp, Offline;
        public int Style;   // 1 MBR, 2 GPT
        public List<PVolume> Volumes = new List<PVolume>();
        public string BusText { get { return Bus == 7 ? "USB" : Bus == 17 ? "NVMe" : Bus == 11 ? "SATA" : Bus == 15 ? "virtuel" : Bus == 12 ? "carte SD" : "disque"; } }
        public bool Usb { get { return Bus == 7 || Bus == 12; } }
    }

    /// <summary>Disques et partitions (lecture sans droits admin, via les classes de stockage de Windows).</summary>
    public static class Disks
    {
        public const string EspGuid = "{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}";

        public static List<PDisk> Read()
        {
            var disks = new List<PDisk>();
            var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
            using (var s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT Number, FriendlyName, BusType, Size, IsBoot, IsSystem, PartitionStyle, IsOffline FROM MSFT_Disk")))
                foreach (ManagementObject d in s.Get())
                    disks.Add(new PDisk
                    {
                        Number = Convert.ToInt32(d["Number"]), Name = Convert.ToString(d["FriendlyName"] ?? "").Trim(), Bus = Convert.ToInt32(d["BusType"] ?? 0),
                        Size = Convert.ToInt64(d["Size"] ?? 0L), Boot = d["IsBoot"] is bool && (bool)d["IsBoot"], System = d["IsSystem"] is bool && (bool)d["IsSystem"],
                        Style = Convert.ToInt32(d["PartitionStyle"] ?? 0), Offline = d["IsOffline"] is bool && (bool)d["IsOffline"]
                    });
            var vols = new Dictionary<string, ManagementObject>(StringComparer.OrdinalIgnoreCase);
            using (var s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT DriveLetter, FileSystemLabel, FileSystem, Size, SizeRemaining FROM MSFT_Volume")))
                foreach (ManagementObject v in s.Get()) { var l = Letter(v["DriveLetter"]); if (l.Length > 0) vols[l] = v; }
            using (var s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT DiskNumber, PartitionNumber, DriveLetter, Size, GptType, IsBoot, IsSystem FROM MSFT_Partition")))
                foreach (ManagementObject p in s.Get())
                {
                    var d = disks.FirstOrDefault(x => x.Number == Convert.ToInt32(p["DiskNumber"]));
                    if (d == null) continue;
                    var v = new PVolume
                    {
                        Disk = d.Number, Partition = Convert.ToInt32(p["PartitionNumber"]), Letter = Letter(p["DriveLetter"]), Size = Convert.ToInt64(p["Size"] ?? 0L),
                        Esp = string.Equals(Convert.ToString(p["GptType"] ?? ""), EspGuid, StringComparison.OrdinalIgnoreCase),
                        Boot = p["IsBoot"] is bool && (bool)p["IsBoot"], System = p["IsSystem"] is bool && (bool)p["IsSystem"]
                    };
                    ManagementObject mv;
                    if (v.Letter.Length > 0 && vols.TryGetValue(v.Letter, out mv))
                    { v.Label = Convert.ToString(mv["FileSystemLabel"] ?? ""); v.FileSystem = Convert.ToString(mv["FileSystem"] ?? ""); v.Free = Convert.ToInt64(mv["SizeRemaining"] ?? 0L); }
                    if (v.System) d.HasEsp = true;
                    d.Volumes.Add(v);
                }
            foreach (var d in disks) d.Volumes = d.Volumes.OrderBy(v => v.Partition).ToList();
            return disks.OrderBy(d => d.Number).ToList();
        }

        static string Letter(object o)
        {
            if (o == null) return "";
            char c = Convert.ToChar(o);
            return char.IsLetter(c) ? char.ToUpperInvariant(c) + ":" : "";
        }

        public static string SystemLetter { get { return Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\').ToUpperInvariant(); } }

        public static List<string> PagefileLetters()
        {
            var l = new List<string>();
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name FROM Win32_PageFileUsage"))
                    foreach (ManagementObject o in s.Get()) { var n = Convert.ToString(o["Name"] ?? ""); if (n.Length >= 2) l.Add(n.Substring(0, 2).ToUpperInvariant()); }
            }
            catch { }
            return l;
        }

        /// <summary>Pourquoi ce disque ne doit pas être effacé (null = possible).</summary>
        public static string WhyNotDisk(PDisk d, List<string> pagefiles)
        {
            string me = Path.GetPathRoot(Updater.ExePath).TrimEnd('\\').ToUpperInvariant();
            if (d.Boot || d.Volumes.Any(v => v.Letter == SystemLetter)) return "Windows est installé sur ce disque";
            if (d.System) return "le démarrage du PC (partition EFI) est sur ce disque : l'effacer empêcherait le PC de démarrer";
            if (d.Volumes.Any(v => v.Letter == me)) return "MyDashboard lui-même est sur ce disque";
            if (d.Volumes.Any(v => pagefiles.Contains(v.Letter))) return "Windows y garde son fichier d'échange (mémoire virtuelle)";
            return null;
        }

        public static string WhyNotVolume(PDisk d, PVolume v, List<string> pagefiles)
        {
            string me = Path.GetPathRoot(Updater.ExePath).TrimEnd('\\').ToUpperInvariant();
            if (v.Letter.Length == 0) return "pas de lettre";
            if (v.Letter == SystemLetter || v.Boot) return "Windows est installé dessus";
            if (v.System || v.Esp) return "c'est la partition de démarrage";
            if (v.Letter == me) return "MyDashboard lui-même est dessus";
            if (pagefiles.Contains(v.Letter)) return "Windows y garde son fichier d'échange (mémoire virtuelle)";
            return null;
        }

        /// <summary>Clés USB utilisables pour une clé d'installation.</summary>
        public static List<PDisk> UsbKeys(List<PDisk> all, bool allowVirtual = false)
        {
            return all.Where(d => (d.Usb || (allowVirtual && d.Bus == 15)) && !d.Boot && !d.System && d.Size >= 7L * 1000 * 1000 * 1000 && !d.Volumes.Any(v => v.Letter == SystemLetter)).ToList();
        }

        public static string Gb(long b)
        {
            var fr = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
            if (b >= 1000L * 1000 * 1000 * 1000) return (b / 1e12).ToString("0.#", fr) + " To";
            if (b >= 1000L * 1000 * 1000) return (b / 1e9).ToString(b >= 100e9 ? "0" : "0.#", fr) + " Go";
            return (b / 1e6).ToString("0", fr) + " Mo";
        }
    }
}
