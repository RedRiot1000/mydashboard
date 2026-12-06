using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MyDashboard.SanteApp
{
    public class SmartAttr { public int Id, Value, Worst, Thresh; public long Raw; }

    /// <summary>Ce que le processus administrateur a lu pour un disque.</summary>
    public class SmartRaw
    {
        public int Index;
        public string Pnp;
        public bool HasAta, Predict;
        public List<SmartAttr> Attrs = new List<SmartAttr>();
        public int Temp = -1, TempMax = -1, Wear = -1, Hours = -1;
        public long ReadUnc = -1, WriteUnc = -1;
        public bool HasCounters;
    }

    public class SmartFile
    {
        public DateTime When;
        public string Error;
        public List<SmartRaw> Disks = new List<SmartRaw>();
    }

    /// <summary>Un relevé gardé pour voir si un disque empire.</summary>
    public class Snapshot
    {
        public DateTime When;
        public string Key;                    // modèle + numéro de série
        public long Realloc = -1, Pending = -1, Uncorr = -1, Crc = -1;
        public int Life = -1, Hours = -1;
    }

    public class Fact
    {
        public string Label, Value, Hint;
        public int Tone;                      // 0 neutre/bon, 1 à surveiller, 2 grave
        public Fact(string l, string v, int t, string h = null) { Label = l; Value = v; Tone = t; Hint = h; }
    }

    public class DiskInfo
    {
        public int Index;
        public string Model = "", Serial = "", Media = "", Bus = "", Pnp = "";
        public long Size;
        public List<string> Letters = new List<string>();
        public int WinHealth;                 // 0 bon, 1 avertissement, 2 en panne (avis de Windows)
        // journal de Windows (sans droits admin)
        public int BadBlocks, Retries, Paging, Resets, Ntfs, Recent;
        public DateTime LastEvent = DateTime.MinValue;
        // SMART (avec droits admin)
        public SmartRaw Smart;
        public DateTime SmartWhen;
        public Snapshot Previous;
        // verdict
        public int Level;
        public string Verdict, Advice;
        public List<Fact> Facts = new List<Fact>();

        public string Key { get { return (Model + "|" + Serial).Trim(); } }
        public string Name { get { return Model + (Letters.Count > 0 ? " (" + string.Join(" ", Letters) + ")" : ""); } }
        public bool IsSsd { get { return Media == "SSD"; } }
    }

    public static class Health
    {
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public const string Flag = "--sante-smart";
        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard", "sante"); } }
        public static string SmartPath { get { return Path.Combine(Dir, "smart.json"); } }
        static string HistoryPath { get { return Path.Combine(Dir, "historique.json"); } }

        // ================================================================== sans droits admin

        public static List<DiskInfo> ReadBasic()
        {
            var list = new List<DiskInfo>();
            using (var s = new ManagementObjectSearcher("SELECT DeviceID, Index, Model, SerialNumber, Size, PNPDeviceID, InterfaceType FROM Win32_DiskDrive"))
                foreach (ManagementObject disk in s.Get())
                {
                    var d = new DiskInfo
                    {
                        Index = Convert.ToInt32(disk["Index"]),
                        Model = Convert.ToString(disk["Model"]).Trim(),
                        Serial = Convert.ToString(disk["SerialNumber"] ?? "").Trim(),
                        Size = Convert.ToInt64(disk["Size"] ?? 0L),
                        Pnp = Convert.ToString(disk["PNPDeviceID"] ?? ""),
                        Bus = Convert.ToString(disk["InterfaceType"] ?? ""),
                    };
                    try
                    {
                        foreach (ManagementObject part in disk.GetRelated("Win32_DiskPartition"))
                            foreach (ManagementObject ld in part.GetRelated("Win32_LogicalDisk"))
                                d.Letters.Add(Convert.ToString(ld["DeviceID"]));
                    }
                    catch { }
                    d.Letters = d.Letters.Distinct().OrderBy(x => x).ToList();
                    list.Add(d);
                }
            try
            {
                var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
                using (var s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT DeviceId, MediaType, BusType, HealthStatus, FriendlyName FROM MSFT_PhysicalDisk")))
                    foreach (ManagementObject pd in s.Get())
                    {
                        int id; if (!int.TryParse(Convert.ToString(pd["DeviceId"]), out id)) continue;
                        var d = list.FirstOrDefault(x => x.Index == id);
                        if (d == null) continue;
                        int media = Convert.ToInt32(pd["MediaType"] ?? 0), bus = Convert.ToInt32(pd["BusType"] ?? 0), health = Convert.ToInt32(pd["HealthStatus"] ?? 0);
                        d.Media = media == 3 ? "HDD" : media == 4 ? "SSD" : media == 5 ? "SCM" : "";
                        d.Bus = bus == 17 ? "NVMe" : bus == 11 ? "SATA" : bus == 7 ? "USB" : bus == 8 ? "RAID" : bus == 10 ? "SAS" : d.Bus;
                        d.WinHealth = health == 0 ? 0 : health == 1 ? 1 : health == 2 ? 2 : 0;
                    }
            }
            catch { }
            if (list.Any(d => d.Media == "")) foreach (var d in list.Where(x => x.Media == "")) if (Regex.IsMatch(d.Model, "SSD|NVMe", RegexOptions.IgnoreCase)) d.Media = "SSD";
            return list.OrderBy(d => d.Index).ToList();
        }

        /// <summary>Erreurs de disque dans le journal Système (blocs défectueux, relances, pagination, NTFS).</summary>
        public static void ReadEvents(List<DiskInfo> disks, int days)
        {
            long ms = (long)days * 86400000L;
            var q = "*[System[((Provider[@Name='disk'] and (EventID=7 or EventID=11 or EventID=51 or EventID=153)) or (Provider[@Name='storahci'] and EventID=129) or (Provider[@Name='stornvme'] and EventID=11)) and TimeCreated[timediff(@SystemTime) <= " + ms + "]]]";
            try
            {
                using (var r = new EventLogReader(new EventLogQuery("System", PathType.LogName, q) { ReverseDirection = true }))
                {
                    int n = 0;
                    for (var rec = r.ReadEvent(); rec != null && n < 5000; rec = r.ReadEvent(), n++)
                        using (rec)
                        {
                            string msg = null;
                            try { msg = rec.FormatDescription(); } catch { }
                            if (msg == null) try { msg = string.Join(" ", rec.Properties.Select(p => Convert.ToString(p.Value))); } catch { msg = ""; }
                            int idx = SystemeApp.Crashes.DiskNumber(msg);
                            var d = idx >= 0 ? disks.FirstOrDefault(x => x.Index == idx) : null;
                            if (d == null) continue;
                            var when = rec.TimeCreated ?? DateTime.MinValue;
                            string prov = rec.ProviderName ?? "";
                            switch (rec.Id)
                            {
                                case 7: d.BadBlocks++; break;
                                case 11: d.Retries++; break;
                                case 51: d.Paging++; break;
                                case 153: d.Retries++; break;
                                case 129: d.Resets++; break;
                            }
                            if (when > d.LastEvent) d.LastEvent = when;
                            if ((DateTime.Now - when).TotalDays <= 7) d.Recent++;
                        }
                }
            }
            catch { }
        }

        // ================================================================== avec droits admin

        /// <summary>Processus administrateur : lit SMART (disques SATA) et les compteurs de fiabilité (tous), écrit un JSON.</summary>
        public static void ElevatedMain(string outFile)
        {
            var f = new SmartFile { When = DateTime.Now };
            var errs = new List<string>();
            var pnpToIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Index, PNPDeviceID FROM Win32_DiskDrive"))
                    foreach (ManagementObject d in s.Get())
                    {
                        int i = Convert.ToInt32(d["Index"]);
                        pnpToIndex[Convert.ToString(d["PNPDeviceID"])] = i;
                        f.Disks.Add(new SmartRaw { Index = i, Pnp = Convert.ToString(d["PNPDeviceID"]) });
                    }
            }
            catch (Exception ex) { errs.Add("disques : " + ex.Message); }

            Func<string, SmartRaw> byInstance = inst =>
            {
                var key = Regex.Replace(inst ?? "", @"_\d+$", "");
                return f.Disks.FirstOrDefault(x => string.Equals(x.Pnp, key, StringComparison.OrdinalIgnoreCase));
            };
            var wmi = new ManagementScope(@"\\.\root\wmi");
            try
            {
                using (var s = new ManagementObjectSearcher(wmi, new ObjectQuery("SELECT InstanceName, VendorSpecific FROM MSStorageDriver_FailurePredictData")))
                    foreach (ManagementObject o in s.Get())
                    {
                        var r = byInstance(Convert.ToString(o["InstanceName"]));
                        var b = o["VendorSpecific"] as byte[];
                        if (r == null || b == null) continue;
                        r.HasAta = true;
                        for (int i = 2; i + 12 <= b.Length && i < 2 + 30 * 12; i += 12)
                        {
                            int id = b[i];
                            if (id == 0) continue;
                            long raw = 0; for (int k = 0; k < 6; k++) raw |= (long)b[i + 5 + k] << (8 * k);
                            r.Attrs.Add(new SmartAttr { Id = id, Value = b[i + 3], Worst = b[i + 4], Raw = raw });
                        }
                    }
                using (var s = new ManagementObjectSearcher(wmi, new ObjectQuery("SELECT InstanceName, VendorSpecific FROM MSStorageDriver_FailurePredictThresholds")))
                    foreach (ManagementObject o in s.Get())
                    {
                        var r = byInstance(Convert.ToString(o["InstanceName"]));
                        var b = o["VendorSpecific"] as byte[];
                        if (r == null || b == null) continue;
                        for (int i = 2; i + 12 <= b.Length && i < 2 + 30 * 12; i += 12)
                        {
                            var a = r.Attrs.FirstOrDefault(x => x.Id == b[i]);
                            if (a != null) a.Thresh = b[i + 1];
                        }
                    }
                using (var s = new ManagementObjectSearcher(wmi, new ObjectQuery("SELECT InstanceName, PredictFailure FROM MSStorageDriver_FailurePredictStatus")))
                    foreach (ManagementObject o in s.Get())
                    {
                        var r = byInstance(Convert.ToString(o["InstanceName"]));
                        if (r != null) r.Predict = Convert.ToBoolean(o["PredictFailure"]);
                    }
            }
            catch (Exception ex) { errs.Add("SMART : " + ex.Message); }

            try
            {
                var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
                using (var s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM MSFT_PhysicalDisk")))
                    foreach (ManagementObject pd in s.Get())
                    {
                        int id; if (!int.TryParse(Convert.ToString(pd["DeviceId"]), out id)) continue;
                        var r = f.Disks.FirstOrDefault(x => x.Index == id);
                        if (r == null) continue;
                        try
                        {
                            foreach (ManagementObject c in pd.GetRelated("MSFT_StorageReliabilityCounter"))
                            {
                                r.HasCounters = true;
                                r.Temp = Int(c, "Temperature"); r.TempMax = Int(c, "TemperatureMax");
                                r.Wear = Int(c, "Wear"); r.Hours = Int(c, "PowerOnHours");
                                r.ReadUnc = Long(c, "ReadErrorsUncorrected"); r.WriteUnc = Long(c, "WriteErrorsUncorrected");
                            }
                        }
                        catch (Exception ex) { errs.Add("compteurs du disque " + id + " : " + ex.Message); }
                    }
            }
            catch (Exception ex) { errs.Add("compteurs : " + ex.Message); }

            if (errs.Count > 0) f.Error = string.Join(" ; ", errs);
            Directory.CreateDirectory(Path.GetDirectoryName(outFile));
            File.WriteAllText(outFile, new JavaScriptSerializer().Serialize(f), new UTF8Encoding(false));
        }

        static int Int(ManagementObject o, string p) { try { var v = o[p]; return v == null ? -1 : Convert.ToInt32(v); } catch { return -1; } }
        static long Long(ManagementObject o, string p) { try { var v = o[p]; return v == null ? -1 : Convert.ToInt64(v); } catch { return -1; } }

        /// <summary>Lance la lecture détaillée (demande l'autorisation administrateur). Renvoie null si tout va bien, sinon le problème.</summary>
        public static string RequestSmart()
        {
            var tmp = Path.Combine(Dir, "smart-nouveau.json");
            try
            {
                Directory.CreateDirectory(Dir);
                if (File.Exists(tmp)) File.Delete(tmp);
                var psi = new ProcessStartInfo(Updater.ExePath, Flag + " \"" + tmp + "\"") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
                using (var p = Process.Start(psi))
                {
                    if (!p.WaitForExit(60000)) { try { p.Kill(); } catch { } return "la lecture a pris trop de temps"; }
                }
                if (!File.Exists(tmp)) return "rien n'a été lu";
                File.Copy(tmp, SmartPath, true);
                File.Delete(tmp);
                return null;
            }
            catch (System.ComponentModel.Win32Exception ex) { return ex.NativeErrorCode == 1223 ? "autorisation refusée" : ex.Message; }
            catch (Exception ex) { return ex.Message; }
        }

        public static SmartFile LoadSmart()
        {
            try { if (File.Exists(SmartPath)) { var f = new JavaScriptSerializer().Deserialize<SmartFile>(File.ReadAllText(SmartPath, Encoding.UTF8)); if (f != null) f.When = f.When.ToLocalTime(); return f; } } catch { }
            return null;
        }

        // ================================================================== historique

        public static List<Snapshot> LoadHistory()
        {
            try { if (File.Exists(HistoryPath)) { var l = new JavaScriptSerializer().Deserialize<List<Snapshot>>(File.ReadAllText(HistoryPath, Encoding.UTF8)) ?? new List<Snapshot>(); foreach (var h in l) h.When = h.When.ToLocalTime(); return l; } } catch { }
            return new List<Snapshot>();
        }

        static void SaveHistory(List<Snapshot> h)
        {
            try { Directory.CreateDirectory(Dir); File.WriteAllText(HistoryPath, new JavaScriptSerializer().Serialize(h), new UTF8Encoding(false)); } catch { }
        }

        static Snapshot SnapOf(DiskInfo d, DateTime when)
        {
            return new Snapshot { When = when, Key = d.Key, Realloc = Raw(d, 5), Pending = Raw(d, 197), Uncorr = Raw(d, 198), Crc = Raw(d, 199), Life = Life(d), Hours = Hours(d) };
        }

        // ================================================================== tout lire

        /// <summary>Lit tout ce qui est possible sans droits admin + le dernier relevé SMART, et juge chaque disque.</summary>
        public static List<DiskInfo> Load(bool record)
        {
            var disks = ReadBasic();
            ReadEvents(disks, 90);
            var sf = LoadSmart();
            var hist = LoadHistory();
            foreach (var d in disks)
            {
                if (sf != null)
                {
                    var r = sf.Disks.FirstOrDefault(x => x.Index == d.Index && (string.IsNullOrEmpty(x.Pnp) || string.Equals(x.Pnp, d.Pnp, StringComparison.OrdinalIgnoreCase)));
                    if (r != null && (r.HasAta || r.HasCounters)) { d.Smart = r; d.SmartWhen = sf.When; }
                }
                if (d.Smart != null)
                {
                    // le relevé de référence : le plus ancien d'au moins un jour avant celui-ci, sinon le plus ancien
                    var mine = hist.Where(h => h.Key == d.Key).OrderBy(h => h.When).ToList();
                    d.Previous = mine.LastOrDefault(h => h.When < d.SmartWhen.AddDays(-1)) ?? mine.FirstOrDefault(h => h.When < d.SmartWhen.AddMinutes(-1));
                    if (record && !mine.Any(h => Math.Abs((h.When - d.SmartWhen).TotalSeconds) < 2))
                    {
                        // un relevé par jour suffit : on remplace celui du même jour
                        hist.RemoveAll(h => h.Key == d.Key && h.When.Date == d.SmartWhen.Date);
                        hist.Add(SnapOf(d, d.SmartWhen));
                    }
                }
                Judge(d);
            }
            if (record) SaveHistory(hist.OrderBy(h => h.When).Skip(Math.Max(0, hist.Count - 2000)).ToList());
            return disks;
        }

        public static long Raw(DiskInfo d, int id)
        {
            if (d.Smart == null) return -1;
            var a = d.Smart.Attrs.FirstOrDefault(x => x.Id == id);
            if (a == null) return -1;
            if (id == 188) return a.Raw & 0xFFFF;
            if (id == 194 || id == 190) return a.Raw & 0xFF;
            return a.Raw & 0xFFFFFFFF;
        }

        /// <summary>Vie restante d'un SSD en % (-1 si inconnue).</summary>
        public static int Life(DiskInfo d)
        {
            if (d.Smart == null) return -1;
            if (d.IsSsd)
                foreach (var id in new[] { 231, 177, 233, 202, 169 })
                {
                    var a = d.Smart.Attrs.FirstOrDefault(x => x.Id == id);
                    if (a != null && a.Value > 0 && a.Value <= 100) return a.Value;
                }
            if (d.Smart.Wear >= 0 && d.Smart.HasCounters && !d.Smart.HasAta && (d.IsSsd || d.Bus == "NVMe")) return Math.Max(0, 100 - d.Smart.Wear);
            return -1;
        }

        public static int Hours(DiskInfo d)
        {
            if (d.Smart == null) return -1;
            var r = Raw(d, 9);
            if (r > 0 && r < 1000000) return (int)r;
            return d.Smart.Hours;
        }

        public static int Temp(DiskInfo d)
        {
            if (d.Smart == null) return -1;
            if (d.Smart.Temp > 0) return d.Smart.Temp;
            var r = Raw(d, 194); if (r <= 0) r = Raw(d, 190);
            return r > 0 && r < 120 ? (int)r : -1;
        }

        public static string AttrName(int id)
        {
            switch (id)
            {
                case 1: return "Erreurs de lecture";
                case 3: return "Démarrage du moteur";
                case 4: return "Démarrages";
                case 5: return "Secteurs remplacés";
                case 7: return "Erreurs de positionnement";
                case 9: return "Temps allumé";
                case 10: return "Relances du moteur";
                case 184: return "Erreurs de bout en bout";
                case 187: return "Erreurs non corrigées";
                case 188: return "Délais dépassés";
                case 190: case 194: return "Température";
                case 197: return "Secteurs illisibles";
                case 198: return "Secteurs irrécupérables";
                case 199: return "Erreurs de câble";
                default: return "Attribut " + id;
            }
        }

        static string N(long v) { return v.ToString("#,0", Fr); }

        static string Since(Snapshot p, long now, long before)
        {
            if (p == null || before < 0 || now <= before) return null;
            return "+" + N(now - before) + " depuis le " + p.When.ToString("d MMMM", Fr);
        }

        // ================================================================== verdict

        public static void Judge(DiskInfo d)
        {
            d.Facts.Clear();
            int lvl = 0;
            var why = new List<string>();
            Action<int, string> raise = (l, w) => { if (l > lvl) lvl = l; if (w != null) why.Add(w); };

            // --- avis de Windows
            if (d.WinHealth == 2) raise(2, "Windows le signale en panne");
            else if (d.WinHealth == 1) raise(1, "Windows le signale en mauvais état");

            // --- SMART
            if (d.Smart != null)
            {
                var p = d.Previous;
                if (d.Smart.Predict) { raise(2, "le disque annonce lui-même une panne proche"); d.Facts.Add(new Fact("Alerte du disque", "panne annoncée", 2, "Le disque a dépassé un de ses seuils de sécurité.")); }
                long realloc = Raw(d, 5), pending = Raw(d, 197), uncorr = Raw(d, 198), crc = Raw(d, 199), rep = Raw(d, 187), e2e = Raw(d, 184);
                foreach (var a in d.Smart.Attrs.Where(x => x.Thresh > 0 && x.Value > 0 && x.Value <= x.Thresh))
                {
                    d.Facts.Add(new Fact("Seuil de panne dépassé", AttrName(a.Id) + " : " + a.Value + " pour un minimum de " + a.Thresh, 2, "Le fabricant considère que le disque est défaillant quand cette valeur tombe sous ce seuil."));
                    raise(2, "un seuil de panne fixé par le fabricant est dépassé (" + AttrName(a.Id).ToLowerInvariant() + ")");
                }
                if (e2e > 0) { d.Facts.Add(new Fact("Erreurs de bout en bout", N(e2e), 2, "Des données ont été abîmées en passant par la mémoire interne du disque.")); raise(2, "des données sont abîmées à l'intérieur du disque"); }
                if (realloc >= 0)
                {
                    int t = realloc == 0 ? 0 : realloc > 100 ? 2 : 1;
                    var grew = Since(p, realloc, p != null ? p.Realloc : -1);
                    if (grew != null && t < 2) t = 2;
                    d.Facts.Add(new Fact("Secteurs remplacés", N(realloc) + (grew != null ? "  (" + grew + ")" : ""), t, "Zones abîmées que le disque a remplacées par des zones de réserve."));
                    if (t > 0) raise(t, grew != null ? "des secteurs abîmés continuent d'apparaître" : realloc > 100 ? "beaucoup de secteurs ont déjà été remplacés" : "quelques secteurs ont été remplacés");
                }
                if (pending >= 0)
                {
                    d.Facts.Add(new Fact("Secteurs illisibles", N(pending), pending > 0 ? 2 : 0, "Zones que le disque n'arrive plus à lire (les données dessus sont peut-être perdues)."));
                    if (pending > 0) raise(2, "des secteurs sont devenus illisibles");
                }
                if (uncorr >= 0)
                {
                    d.Facts.Add(new Fact("Secteurs irrécupérables", N(uncorr), uncorr > 0 ? 2 : 0));
                    if (uncorr > 0) raise(2, "des secteurs sont irrécupérables");
                }
                if (rep > 0) { d.Facts.Add(new Fact("Erreurs non corrigées", N(rep), 1)); raise(1, "des erreurs de lecture n'ont pas pu être corrigées"); }
                if (crc >= 0)
                {
                    var grew = Since(p, crc, p != null ? p.Crc : -1);
                    int tc = grew != null || crc >= 50 ? 1 : 0;
                    d.Facts.Add(new Fact("Erreurs de câble", N(crc) + (grew != null ? "  (" + grew + ")" : ""), tc, "Erreurs de transmission entre le disque et la carte mère : en général le câble SATA ou le port, pas le disque."));
                    if (tc > 0) raise(1, grew != null ? "des erreurs de câble apparaissent" : "beaucoup d'erreurs de câble");
                }
                if (d.Smart.ReadUnc > 0 && !d.Smart.HasAta) { d.Facts.Add(new Fact("Erreurs de lecture non corrigées", N(d.Smart.ReadUnc), 2)); raise(2, "des erreurs de lecture n'ont pas pu être corrigées"); }
                int life = Life(d);
                if (life >= 0)
                {
                    int t = life <= 5 ? 2 : life <= 20 ? 1 : 0;
                    d.Facts.Add(new Fact("Vie restante", life + " %", t, "Usure des cellules de mémoire du SSD (l'écriture les use petit à petit)."));
                    if (t > 0) raise(t, life <= 5 ? "le SSD est en fin de vie" : "le SSD est bien usé");
                }
                int temp = Temp(d);
                if (temp > 0)
                {
                    int hot = d.IsSsd ? 70 : 52;
                    d.Facts.Add(new Fact("Température", temp + " °C" + (d.Smart.TempMax > temp && d.Smart.TempMax < 90 ? "  (max. relevé " + d.Smart.TempMax + " °C)" : ""), temp >= hot ? 1 : 0));
                    if (temp >= hot) raise(1, "il chauffe beaucoup");
                }
                int h = Hours(d);
                if (h > 0) d.Facts.Add(new Fact("Temps allumé", N(h) + " h  (≈ " + (h / 24.0 / 365).ToString("0.0", Fr) + " ans)", 0));
            }

            // --- journal de Windows (90 jours)
            if (d.BadBlocks > 0)
            {
                d.Facts.Add(new Fact("Blocs défectueux (journal)", N(d.BadBlocks) + " en 90 jours", 2, "Windows a trouvé des zones du disque qu'il n'arrive pas à lire."));
                raise(2, "Windows a trouvé des blocs défectueux");
            }
            if (d.Paging > 0)
            {
                d.Facts.Add(new Fact("Erreurs de lecture (journal)", N(d.Paging) + " en 90 jours", d.Paging >= 20 ? 2 : 1, "Windows n'a pas réussi à lire des données sur ce disque (fichier d'échange, programmes)."));
                raise(d.Paging >= 20 ? 2 : 1, "Windows n'arrive pas toujours à lire ce disque");
            }
            if (d.Retries > 0)
            {
                d.Facts.Add(new Fact("Relances (journal)", N(d.Retries) + " en 90 jours", d.Retries >= 10 ? 1 : 0, "Le disque n'a pas répondu à temps et Windows a dû réessayer."));
                if (d.Retries >= 10) raise(1, "il répond souvent en retard");
            }
            if (d.Resets > 0)
            {
                d.Facts.Add(new Fact("Réinitialisations (journal)", N(d.Resets) + " en 90 jours", d.Resets >= 5 ? 1 : 0, "Le disque a dû être relancé par Windows (souvent le câble ou l'alimentation)."));
                if (d.Resets >= 5) raise(1, "il a dû être relancé plusieurs fois");
            }
            if (d.Smart == null && d.BadBlocks == 0 && d.Paging == 0 && d.Retries == 0 && d.Resets == 0)
                d.Facts.Add(new Fact("Journal de Windows", "aucune erreur en 90 jours", 0));

            d.Level = lvl;
            if (lvl == 2)
            {
                d.Verdict = "Va lâcher";
                d.Advice = "Copie dès maintenant ce qui compte sur ce disque" + (d.Letters.Count > 0 ? " (" + string.Join(" ", d.Letters) + ")" : "") + " vers un autre disque : il peut s'arrêter sans prévenir. Ensuite, prévois de le remplacer. Pourquoi : " + string.Join(", ", why.Distinct()) + ".";
                if (Raw(d, 199) >= 50) d.Advice += " Les erreurs de câble peuvent venir du câble SATA : en changer ne coûte rien, mais ne réparera pas le reste.";
            }
            else if (lvl == 1)
            {
                d.Verdict = "À surveiller";
                bool cable = why.Any(w => w.Contains("câble") || w.Contains("relancé"));
                d.Advice = (cable ? "Change le câble SATA (ou le port sur la carte mère) : le disque lui-même va peut-être bien. " : "Sauvegarde ce qui compte sur ce disque et revérifie dans quelques semaines : si ça empire, il faudra le remplacer. ")
                    + "Pourquoi : " + string.Join(", ", why.Distinct()) + ".";
            }
            else
            {
                d.Verdict = "En bonne santé";
                d.Advice = d.Smart != null ? "Rien d'inquiétant." : "Rien d'inquiétant dans le journal de Windows. Lance la vérification détaillée pour lire l'état complet du disque.";
            }
        }

        public static string SizeText(long b)
        {
            if (b >= 1000L * 1000 * 1000 * 1000) return (b / 1e12).ToString("0.#", Fr) + " To";
            return (b / 1e9).ToString("0", Fr) + " Go";
        }
    }
}
