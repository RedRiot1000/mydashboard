using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace MyDashboard.MonPcApp
{
    public enum SpecTone { None, Good, Info, Check, Fix }

    public class SpecItem
    {
        public string Key, Value, Tip;
        public SpecTone Tone;
        public SpecItem(string k, string v, SpecTone t = SpecTone.None, string tip = null) { Key = k; Value = v; Tone = t; Tip = tip; }
    }

    public class SpecGroup
    {
        public string Title, Sub;
        public double Bar = -1;               // 0..1 : barre de remplissage (disque, RAM)
        public List<SpecItem> Items = new List<SpecItem>();
        public List<SpecLink> Links = new List<SpecLink>();   // « Fiche ASUS », « Pilotes NVIDIA »…
        public SpecGroup Link(string text, string url) { if (!string.IsNullOrEmpty(url)) Links.Add(new SpecLink(text, url)); return this; }
        public SpecGroup Add(string k, string v, SpecTone t = SpecTone.None, string tip = null)
        {
            if (!string.IsNullOrWhiteSpace(v)) Items.Add(new SpecItem(k, v.Trim(), t, tip));
            return this;
        }
    }

    public class SpecSection
    {
        public string Id, Title, Glyph, Headline, Sub;
        public List<SpecGroup> Groups = new List<SpecGroup>();
        public SpecGroup Group(string title, string sub = null) { var g = new SpecGroup { Title = title, Sub = sub }; Groups.Add(g); return g; }
    }

    public class SpecAdvice
    {
        public SpecTone Tone;
        public string Title, Detail, Section;
        public SpecAdvice(SpecTone t, string section, string title, string detail) { Tone = t; Section = section; Title = title; Detail = detail; }
    }

    public class SpecReport
    {
        public DateTime When = DateTime.Now;
        public List<SpecSection> Sections = new List<SpecSection>();
        public List<SpecAdvice> Advice = new List<SpecAdvice>();
        public double BaseMhz;
        public bool HasNvidia;
        public bool PeripheralsDetailed;
        public SpecSection this[string id] { get { return Sections.FirstOrDefault(s => s.Id == id); } }
    }

    /// <summary>Mesures qui bougent (rafraîchies toutes les 2 s quand la page est affichée).</summary>
    public class LiveSample
    {
        public double CpuLoad = -1, CpuMhz = -1, RamUsedPct = -1, RamUsedGb = -1, RamTotalGb = -1;
        public List<double> Cores = new List<double>();
        public double GpuTemp = -1, GpuLoad = -1, GpuMemUsed = -1, GpuMemTotal = -1, GpuClock = -1, GpuPower = -1, GpuFan = -1;
    }

    /// <summary>Santé détaillée des disques (lue par un processus administrateur).</summary>
    public class DiskHealth
    {
        public string Id;
        public int Temp = -1, TempMax = -1, Wear = -1;
        public long Hours = -1, ReadErrors = -1, WriteErrors = -1, Starts = -1;
    }

    /// <summary>« Mon PC » : lecture de tout le matériel et de Windows (WMI, registre, nvidia-smi), avec des conseils.</summary>
    public static class Specs
    {
        static readonly CultureInfo Fr = new CultureInfo("fr-FR");

        // =============================================================== aides

        static List<ManagementBaseObject> Q(string query, string ns = @"root\cimv2")
        {
            var l = new List<ManagementBaseObject>();
            try
            {
                using (var s = new ManagementObjectSearcher(ns, query))
                using (var r = s.Get())
                    foreach (var o in r) l.Add(o);
            }
            catch { }
            return l;
        }

        static string S(ManagementBaseObject o, string p)
        {
            try { var v = o[p]; return v == null ? null : v.ToString().Trim(); } catch { return null; }
        }

        static long L(ManagementBaseObject o, string p)
        {
            try { var v = o[p]; return v == null ? -1 : Convert.ToInt64(v); } catch { return -1; }
        }

        static DateTime? D(ManagementBaseObject o, string p)
        {
            var s = S(o, p);
            if (string.IsNullOrEmpty(s)) return null;
            try { return ManagementDateTimeConverter.ToDateTime(s); } catch { return null; }
        }

        static object Reg(RegistryKey hive, string path, string name)
        {
            try { using (var k = hive.OpenSubKey(path)) return k == null ? null : k.GetValue(name); } catch { return null; }
        }

        public static string Size(long b)
        {
            if (b <= 0) return "?";
            if (b >= 1000L * 1000 * 1000 * 1000) return (b / 1e12).ToString("0.##", Fr) + " To";
            if (b >= 1000L * 1000 * 1000) return (b / 1e9).ToString("0.#", Fr) + " Go";
            return (b / 1e6).ToString("0", Fr) + " Mo";
        }

        static string Gib(long b) { return (b / (double)(1L << 30)).ToString("0.#", Fr) + " Go"; }
        static string Ghz(double mhz) { return (mhz / 1000).ToString("0.00", Fr) + " GHz"; }
        static string Date(DateTime d) { return d.ToString("d MMMM yyyy", Fr); }
        static string Clean(string s) { return s == null ? null : Regex.Replace(s.Replace("(R)", "").Replace("(TM)", "").Replace("(tm)", ""), @"\s+", " ").Trim(); }

        static bool Placeholder(string s)
        {
            return string.IsNullOrWhiteSpace(s) || Regex.IsMatch(s, @"To Be Filled|System manufacturer|System Product|Default string|O\.?E\.?M|Not Specified|Not Applicable|^Unknown$|^0+$", RegexOptions.IgnoreCase);
        }

        // =============================================================== lecture complète

        public static SpecReport Read()
        {
            var r = new SpecReport();
            Action<Action> safe = a => { try { a(); } catch (Exception ex) { r.Advice.Add(new SpecAdvice(SpecTone.Info, null, "Lecture incomplète", ex.Message)); } };
            safe(() => Cpu(r));
            safe(() => Board(r));
            safe(() => Ram(r));
            safe(() => Gpu(r));
            safe(() => Displays(r));
            safe(() => Storage(r));
            safe(() => Windows(r));
            safe(() => Network(r));
            safe(() => Devices(r));
            return r;
        }

        // =============================================================== processeur

        static void Cpu(SpecReport r)
        {
            var s = new SpecSection { Id = "cpu", Title = "Processeur", Glyph = "" };
            r.Sections.Add(s);
            var cpus = Q("SELECT * FROM Win32_Processor");
            if (cpus.Count == 0) { s.Headline = "Introuvable"; return; }
            var c = cpus[0];
            var name = Clean(S(c, "Name"));
            name = Regex.Replace(name ?? "", @"\s+\d+-Core Processor$|\s+Processor$", "", RegexOptions.IgnoreCase).Trim();
            long cores = cpus.Sum(x => Math.Max(0, L(x, "NumberOfCores"))), threads = cpus.Sum(x => Math.Max(0, L(x, "NumberOfLogicalProcessors")));
            r.BaseMhz = L(c, "MaxClockSpeed");
            s.Headline = name;
            s.Sub = cores + " cœurs, " + threads + " threads · " + Ghz(r.BaseMhz) + " de base";
            var maker = S(c, "Manufacturer");
            maker = maker == "AuthenticAMD" ? "AMD" : maker == "GenuineIntel" ? "Intel" : maker;
            var g = s.Group("Caractéristiques");
            g.Add("Modèle", name).Add("Fabricant", maker).Add("Cœurs / threads", cores + " / " + threads);
            g.Add("Fréquence de base", Ghz(r.BaseMhz), SpecTone.None, "La fréquence monte bien au-dessus en jeu (boost) : regarde la fréquence réelle en direct.");
            long l2 = L(c, "L2CacheSize"), l3 = L(c, "L3CacheSize");
            if (l2 > 0) g.Add("Cache L2", (l2 >= 1024 ? (l2 / 1024.0).ToString("0.#", Fr) + " Mo" : l2 + " Ko"));
            if (l3 > 0) g.Add("Cache L3", (l3 / 1024.0).ToString("0.#", Fr) + " Mo" + (Regex.IsMatch(name, "X3D", RegexOptions.IgnoreCase) ? " (3D V-Cache : idéal pour les jeux)" : ""));
            g.Add("Socket", S(c, "SocketDesignation"));
            g.Add("Architecture", S(c, "Caption"));
            var virt = S(c, "VirtualizationFirmwareEnabled");
            if (virt != null) g.Add("Virtualisation (SVM / VT-x)", virt == "True" ? "Activée" : "Désactivée", SpecTone.None, "Utile pour les machines virtuelles, WSL ou certains anti-triche. Se règle dans le BIOS.");
            if (cpus.Count > 1) g.Add("Processeurs", cpus.Count.ToString());
            Makers.Fiche(g, maker, name);
            Makers.Pilotes(g, maker);
        }

        // =============================================================== carte mère, BIOS, sécurité

        [DllImport("kernel32.dll")] static extern bool GetFirmwareType(ref int type);

        static void Board(SpecReport r)
        {
            var s = new SpecSection { Id = "board", Title = "Carte mère", Glyph = "" };
            r.Sections.Add(s);
            var b = Q("SELECT * FROM Win32_BaseBoard").FirstOrDefault();
            var cs = Q("SELECT * FROM Win32_ComputerSystem").FirstOrDefault();
            var bios = Q("SELECT * FROM Win32_BIOS").FirstOrDefault();
            string maker = b != null ? S(b, "Manufacturer") : null, model = b != null ? S(b, "Product") : null;
            var shortMaker = maker == null ? "" : maker.Contains("Micro-Star") ? "MSI" : maker.Contains("ASUSTeK") ? "ASUS" : maker.Contains("Gigabyte") ? "Gigabyte" : maker.Contains("ASRock") ? "ASRock" : maker;
            s.Headline = (shortMaker + " " + (model ?? "")).Trim();
            var g = s.Group("Carte mère");
            g.Add("Fabricant", maker).Add("Modèle", model);
            if (!Placeholder(model)) Makers.Fiche(g, maker, model);
            if (b != null && !Placeholder(S(b, "Version"))) g.Add("Révision", S(b, "Version"));
            if (cs != null)
            {
                string smk = S(cs, "Manufacturer"), smo = S(cs, "Model");
                if (!Placeholder(smo) && smo != model) g.Add("Ordinateur", (Placeholder(smk) ? "" : smk + " ") + smo);
                var pcType = L(cs, "PCSystemType");
                g.Add("Type", pcType == 2 ? "Portable" : "PC fixe");
            }
            var gb = s.Group("BIOS / UEFI");
            if (bios != null)
            {
                var ver = S(bios, "SMBIOSBIOSVersion");
                var date = D(bios, "ReleaseDate");
                gb.Add("Version", ver).Add("Éditeur", S(bios, "Manufacturer"));
                if (date.HasValue)
                {
                    var age = (DateTime.Now - date.Value).TotalDays / 365.25;
                    if (!Placeholder(model)) gb.Link("BIOS plus récent ?", Makers.Find(maker) != null ? Makers.Search(Makers.Find(maker).Domain, model + " BIOS") : Makers.Web(maker + " " + model + " BIOS"));
                    gb.Add("Date", Date(date.Value) + (age >= 1 ? " (il y a " + (age >= 2 ? (int)age + " ans" : "plus d'un an") + ")" : ""), age >= 1.5 ? SpecTone.Check : SpecTone.None);
                    s.Sub = "BIOS " + ver + " du " + date.Value.ToString("dd/MM/yyyy");
                    if (age >= 1.5) r.Advice.Add(new SpecAdvice(SpecTone.Check, "board", "BIOS ancien (" + date.Value.ToString("MMMM yyyy", Fr) + ")",
                        "Les mises à jour du BIOS corrigent souvent la stabilité, la mémoire et la compatibilité (surtout sur AM5). PC à Jour te dit s'il y en a une plus récente."));
                }
            }
            int ft = 0;
            try { GetFirmwareType(ref ft); } catch { }
            gb.Add("Mode de démarrage", ft == 2 ? "UEFI" : ft == 1 ? "Ancien BIOS (Legacy)" : null, ft == 1 ? SpecTone.Check : SpecTone.None);
            var sb = Reg(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled");
            if (sb != null) gb.Add("Secure Boot", Convert.ToInt32(sb) == 1 ? "Activé" : "Désactivé", SpecTone.None, "Demandé par certains jeux (anti-triche) et par Windows 11.");
            // le nom dépend de la langue (« Trusted Platform Module 2.0 », « Module de plateforme sécurisée 2.0 ») : on reconnaît aussi l'identifiant ACPI MSFT0101
            var tpm = Q("SELECT Name, DeviceID FROM Win32_PnPEntity WHERE PNPClass = 'SecurityDevices'")
                .Where(x => { var n = S(x, "Name") ?? ""; var id = S(x, "DeviceID") ?? "";
                              return id.IndexOf("MSFT0101", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Trusted Platform", StringComparison.OrdinalIgnoreCase) >= 0
                                  || n.IndexOf("plateforme sécurisée", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("TPM", StringComparison.Ordinal) >= 0; })
                .Select(x => S(x, "Name") ?? "TPM").FirstOrDefault();
            gb.Add("TPM", tpm != null ? (Regex.Match(tpm, @"\d\.\d").Success ? "Présent (version " + Regex.Match(tpm, @"\d\.\d").Value + ")" : "Présent") : "Pas trouvé", tpm == null ? SpecTone.Check : SpecTone.None);
            // comme Windows 11 le vérifie : TPM 2.0, démarrage UEFI et Secure Boot
            var tpmVer = tpm == null ? null : Regex.Match(tpm, @"\d\.\d").Value;
            bool tpmOk = tpm != null && (tpmVer == "" || tpmVer.StartsWith("2"));
            bool sbOn = sb != null && Convert.ToInt32(sb) == 1;
            var missing = new List<string>();
            if (!tpmOk) missing.Add(tpm == null ? "TPM 2.0 (cherche « fTPM », « PTT » ou « Security Device » dans le BIOS)" : "TPM 2.0 (celui-ci est en " + tpmVer + ")");
            if (ft != 2) missing.Add("démarrage en UEFI");
            if (!sbOn) missing.Add("Secure Boot (menu Boot ou Security du BIOS)");
            gb.Add("Prérequis Windows 11", missing.Count == 0 ? "Remplis (TPM 2.0, UEFI et Secure Boot)" : "Manque : " + string.Join(", ", missing), missing.Count == 0 ? SpecTone.Good : SpecTone.Check,
                "Ce que Windows 11 exige, et que certains anti-triche (Valorant, Battlefield 6…) demandent aussi.");
        }

        // =============================================================== mémoire

        static readonly string[][] RamMakers =
        {
            new[] { "CMK", "Corsair" }, new[] { "CMH", "Corsair" }, new[] { "CMT", "Corsair" }, new[] { "CMW", "Corsair" }, new[] { "CMN", "Corsair" }, new[] { "CMS", "Corsair" },
            new[] { "F4-", "G.Skill" }, new[] { "F5-", "G.Skill" }, new[] { "KF", "Kingston Fury" }, new[] { "KHX", "Kingston HyperX" }, new[] { "KVR", "Kingston" },
            new[] { "BL", "Crucial Ballistix" }, new[] { "CT", "Crucial" }, new[] { "TF", "TeamGroup" }, new[] { "TED", "TeamGroup" }, new[] { "FF", "TeamGroup" },
            new[] { "M3", "Samsung" }, new[] { "M4", "Samsung" }, new[] { "HMA", "SK Hynix" }, new[] { "HMC", "SK Hynix" }, new[] { "PSD", "Patriot" }, new[] { "PVS", "Patriot" },
            new[] { "AX", "ADATA XPG" }, new[] { "MD", "Micron" }, new[] { "LD", "Lexar" },
        };

        static string RamMaker(string maker, string part)
        {
            if (!Placeholder(maker) && !Regex.IsMatch(maker, @"^[0-9A-F]{4}$")) return maker;
            foreach (var m in RamMakers) if (part != null && part.StartsWith(m[0], StringComparison.OrdinalIgnoreCase)) return m[1];
            return null;
        }

        static void Ram(SpecReport r)
        {
            var s = new SpecSection { Id = "ram", Title = "Mémoire", Glyph = "" };
            r.Sections.Add(s);
            var sticks = Q("SELECT * FROM Win32_PhysicalMemory");
            var arr = Q("SELECT * FROM Win32_PhysicalMemoryArray").FirstOrDefault();
            long total = sticks.Sum(x => Math.Max(0, L(x, "Capacity")));
            long slots = arr != null ? L(arr, "MemoryDevices") : -1;
            var type = sticks.Select(x => L(x, "SMBIOSMemoryType")).FirstOrDefault();
            string typeName = type == 34 ? "DDR5" : type == 26 ? "DDR4" : type == 24 ? "DDR3" : null;
            long cfg = sticks.Count == 0 ? 0 : sticks.Min(x => L(x, "ConfiguredClockSpeed"));
            // vitesse annoncée sur la boîte : dans la référence (CMK32GX5M2E6000Z36 → 6000), sinon le champ Speed
            long rated = 0;
            foreach (var x in sticks)
            {
                var m = Regex.Matches(S(x, "PartNumber") ?? "", @"(?<!\d)(\d{4})(?!\d)").Cast<Match>().Select(mm => long.Parse(mm.Value)).Where(v => v >= 2133 && v <= 9600).ToList();
                rated = Math.Max(rated, Math.Max(L(x, "Speed"), m.Count > 0 ? m.Max() : 0));
            }
            s.Headline = Gib(total) + (typeName != null ? " " + typeName : "") + (cfg > 0 ? " à " + cfg + " MT/s" : "");
            s.Sub = sticks.Count + " barrette" + (sticks.Count > 1 ? "s" : "") + (slots > 0 ? " sur " + slots + " emplacements" : "");
            var g = s.Group("Ensemble");
            g.Add("Total", Gib(total)).Add("Type", typeName).Add("Vitesse actuelle", cfg > 0 ? cfg + " MT/s" : null);
            if (rated > 0) g.Add("Vitesse prévue (boîte)", rated + " MT/s");
            if (slots > 0) g.Add("Emplacements", sticks.Count + " utilisés sur " + slots);
            var channels = sticks.Select(x => Regex.Match(S(x, "BankLabel") ?? "", @"CHANNEL\s*([A-Z])", RegexOptions.IgnoreCase).Groups[1].Value).Where(v => v != "").Distinct().ToList();
            if (sticks.Count >= 2 && channels.Count >= 2) g.Add("Canaux", "Double canal", SpecTone.Good);
            else if (sticks.Count == 1) g.Add("Canaux", "Simple canal", SpecTone.Check);
            else if (sticks.Count >= 2 && channels.Count == 1) g.Add("Canaux", "Simple canal (barrettes sur le même canal)", SpecTone.Fix);

            if (cfg > 0 && rated > cfg + 200)
                r.Advice.Add(new SpecAdvice(SpecTone.Fix, "ram", "Ta RAM tourne à " + cfg + " au lieu de " + rated + " MT/s",
                    "Le profil " + (type == 34 ? "EXPO / XMP" : "XMP / DOCP") + " n'est pas activé dans le BIOS : tu perds des performances (souvent 5 à 15 % d'images par seconde dans les jeux). Active-le dans le BIOS, rubrique mémoire / overclocking."));
            else if (cfg > 0 && rated > 0) g.Items.First(i => i.Key == "Vitesse actuelle").Tone = SpecTone.Good;
            if (sticks.Count == 1)
                r.Advice.Add(new SpecAdvice(SpecTone.Check, "ram", "Une seule barrette de RAM", "La mémoire marche en simple canal : deux barrettes identiques (double canal) donnent nettement plus de bande passante, sensible en jeu et avec la puce graphique du processeur."));
            if (sticks.Count >= 2 && channels.Count == 1)
                r.Advice.Add(new SpecAdvice(SpecTone.Fix, "ram", "Barrettes sur le même canal", "Elles ne sont pas dans les bons emplacements : regarde le manuel de la carte mère (en général A2 et B2, les 2e et 4e en partant du processeur)."));

            foreach (var x in sticks.OrderBy(x => S(x, "DeviceLocator")))
            {
                var part = S(x, "PartNumber");
                var gs = s.Group(S(x, "DeviceLocator") ?? "Barrette", Gib(L(x, "Capacity")));
                gs.Add("Fabricant", RamMaker(S(x, "Manufacturer"), part)).Add("Référence", part).Add("Capacité", Gib(L(x, "Capacity")));
                gs.Add("Vitesse", L(x, "ConfiguredClockSpeed") > 0 ? L(x, "ConfiguredClockSpeed") + " MT/s" : null);
                var mv = L(x, "ConfiguredVoltage");
                if (mv > 0) gs.Add("Tension", (mv / 1000.0).ToString("0.00", Fr) + " V");
                gs.Add("Emplacement", S(x, "BankLabel"));
                if (!string.IsNullOrEmpty(part)) Makers.Fiche(gs, RamMaker(S(x, "Manufacturer"), part), part);
            }
        }

        // =============================================================== carte graphique

        static string Integrated(string name)
        {
            return Regex.IsMatch(name ?? "", @"^AMD Radeon(\(TM\))? Graphics$|Radeon\(TM\) (Vega|\d+M) Graphics|Intel.*(UHD|Iris|HD Graphics|Arc\(TM\) Graphics)", RegexOptions.IgnoreCase) ? "Intégrée au processeur" : "Carte graphique";
        }

        static Dictionary<string, long> RegistryVram()
        {
            var d = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                    if (cls != null)
                        foreach (var n in cls.GetSubKeyNames())
                            try
                            {
                                using (var k = cls.OpenSubKey(n))
                                {
                                    if (k == null) continue;
                                    var desc = k.GetValue("DriverDesc") as string;
                                    var v = k.GetValue("HardwareInformation.qwMemorySize");
                                    if (desc == null || v == null) continue;
                                    long size = v is long ? (long)v : v is byte[] && ((byte[])v).Length >= 8 ? BitConverter.ToInt64((byte[])v, 0) : Convert.ToInt64(v);
                                    if (size > 0) d[desc] = size;
                                }
                            }
                            catch { }
            }
            catch { }
            return d;
        }

        public static string NvidiaSmi(string query)
        {
            var exe = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
            if (!File.Exists(exe)) return null;
            try
            {
                var psi = new ProcessStartInfo(exe, "--query-gpu=" + query + " --format=csv,noheader,nounits") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                using (var p = Process.Start(psi))
                {
                    var o = p.StandardOutput.ReadToEndAsync();
                    if (!p.WaitForExit(3000)) { try { p.Kill(); } catch { } return null; }
                    return o.Result.Trim();
                }
            }
            catch { return null; }
        }

        static void Gpu(SpecReport r)
        {
            var s = new SpecSection { Id = "gpu", Title = "Graphique", Glyph = "" };
            r.Sections.Add(s);
            var vram = RegistryVram();
            var gpus = Q("SELECT * FROM Win32_VideoController").Where(x => !Regex.IsMatch(S(x, "Name") ?? "", "Microsoft Basic|Remote Display|Parsec|Virtual|Meta Virtual|Mirage|Citrix", RegexOptions.IgnoreCase)).ToList();
            var ordered = gpus.OrderBy(x => Integrated(S(x, "Name")) == "Carte graphique" ? 0 : 1).ToList();
            bool first = true;
            foreach (var x in ordered)
            {
                var name = Clean(S(x, "Name"));
                var kind = Integrated(S(x, "Name"));
                long mem;
                if (!vram.TryGetValue(S(x, "Name") ?? "", out mem)) mem = L(x, "AdapterRAM");
                var g = s.Group(name, kind);
                g.Add("Type", kind).Add("Mémoire vidéo", mem > 0 ? Gib(mem) : null);
                var drv = S(x, "DriverVersion");
                var dd = D(x, "DriverDate");
                bool nv = (S(x, "PNPDeviceID") ?? "").Contains("VEN_10DE");
                if (nv)
                {
                    r.HasNvidia = true;
                    var o = NvidiaSmi("driver_version,pcie.link.gen.max,pcie.link.width.max,vbios_version,power.limit");
                    if (o != null)
                    {
                        var p = o.Split(',').Select(t => t.Trim()).ToArray();
                        if (p.Length >= 5)
                        {
                            drv = p[0] + "  (" + drv + ")";
                            g.Add("Liaison PCIe", "Gen " + p[1] + " ×" + p[2]);
                            g.Add("BIOS de la carte", p[3]);
                            double pl;
                            if (double.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out pl)) g.Add("Puissance max", Math.Round(pl) + " W");
                        }
                    }
                }
                g.Add("Pilote", drv + (dd.HasValue ? " du " + dd.Value.ToString("dd/MM/yyyy") : ""), dd.HasValue && (DateTime.Now - dd.Value).TotalDays > 240 ? SpecTone.Check : SpecTone.None);
                var ven = Regex.Match(S(x, "PNPDeviceID") ?? "", @"VEN_([0-9A-F]{4})&DEV_([0-9A-F]{4})");
                if (ven.Success) g.Add("Identifiant", ven.Groups[1].Value + ":" + ven.Groups[2].Value);
                Makers.Fiche(g, S(x, "AdapterCompatibility") + " " + name, name);
                Makers.Pilotes(g, S(x, "AdapterCompatibility") + " " + name);
                if (dd.HasValue && (DateTime.Now - dd.Value).TotalDays > 240 && kind == "Carte graphique")
                    r.Advice.Add(new SpecAdvice(SpecTone.Check, "gpu", "Pilote graphique de plus de 8 mois", "Les nouveaux pilotes apportent souvent des gains dans les jeux récents. PC à Jour sait les installer."));
                if (first) { s.Headline = name; s.Sub = (mem > 0 ? Gib(mem) + " · " : "") + kind; first = false; }
            }
            if (first) s.Headline = "Introuvable";
        }

        // =============================================================== écrans

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);
        const int ENUM_CURRENT_SETTINGS = -1;

        static string Edid(ushort[] v) { return v == null ? null : new string(v.Where(c => c != 0).Select(c => (char)c).ToArray()).Trim(); }

        static void Displays(SpecReport r)
        {
            var s = new SpecSection { Id = "screens", Title = "Écrans", Glyph = "" };
            r.Sections.Add(s);
            // noms et tailles (EDID) par identifiant matériel (MSI3CB4…)
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var sizes = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var makers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in Q("SELECT * FROM WmiMonitorID", @"root\wmi"))
            {
                var hw = HwId(S(m, "InstanceName"));
                if (hw == null) continue;
                try { names[hw] = Edid((ushort[])m["UserFriendlyName"]); } catch { }
                try { makers[hw] = Edid((ushort[])m["ManufacturerName"]); } catch { }
            }
            foreach (var m in Q("SELECT * FROM WmiMonitorBasicDisplayParams", @"root\wmi"))
            {
                var hw = HwId(S(m, "InstanceName"));
                long w = L(m, "MaxHorizontalImageSize"), h = L(m, "MaxVerticalImageSize");
                if (hw != null && w > 0 && h > 0) sizes[hw] = Math.Sqrt(w * w + h * h) / 2.54;
            }
            var adapters = new List<string>();
            int count = 0;
            var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) };
            for (uint i = 0; EnumDisplayDevices(null, i, ref dd, 0); i++, dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)))
            {
                if ((dd.StateFlags & 1) == 0) continue;   // pas relié au bureau
                var adapterName = dd.DeviceName; var adapterString = dd.DeviceString; bool primary = (dd.StateFlags & 4) != 0;
                var mon = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) };
                string hw = null;
                if (EnumDisplayDevices(adapterName, 0, ref mon, 0)) hw = HwId(mon.DeviceID);
                var cur = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                if (!EnumDisplaySettings(adapterName, ENUM_CURRENT_SETTINGS, ref cur)) continue;
                int maxHzHere = 0, nativeW = 0, nativeH = 0;
                var mode = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                for (int k = 0; EnumDisplaySettings(adapterName, k, ref mode); k++)
                {
                    if (mode.dmPelsWidth == cur.dmPelsWidth && mode.dmPelsHeight == cur.dmPelsHeight) maxHzHere = Math.Max(maxHzHere, mode.dmDisplayFrequency);
                    if ((long)mode.dmPelsWidth * mode.dmPelsHeight > (long)nativeW * nativeH) { nativeW = mode.dmPelsWidth; nativeH = mode.dmPelsHeight; }
                }
                count++;
                string nm = hw != null && names.ContainsKey(hw) && !string.IsNullOrEmpty(names[hw]) ? names[hw] : mon.DeviceString;
                string mk = hw != null && makers.ContainsKey(hw) ? makers[hw] : null;
                if (mk == "MSI") nm = "MSI " + nm;
                var g = s.Group(nm, primary ? "Écran principal" : "Écran " + count);
                g.Add("Résolution", cur.dmPelsWidth + " × " + cur.dmPelsHeight + (nativeW > 0 && (nativeW != cur.dmPelsWidth || nativeH != cur.dmPelsHeight) ? "  (l'écran va jusqu'à " + nativeW + " × " + nativeH + ")" : ""),
                    nativeW > 0 && (long)nativeW * nativeH > (long)cur.dmPelsWidth * cur.dmPelsHeight ? SpecTone.Check : SpecTone.None);
                bool lowHz = maxHzHere > 0 && cur.dmDisplayFrequency < maxHzHere - 5;
                g.Add("Fréquence", cur.dmDisplayFrequency + " Hz" + (maxHzHere > cur.dmDisplayFrequency ? "  (jusqu'à " + maxHzHere + " Hz possible)" : ""), lowHz ? SpecTone.Fix : SpecTone.Good);
                double inch;
                if (hw != null && sizes.TryGetValue(hw, out inch)) g.Add("Taille", Math.Round(inch).ToString("0") + " pouces");
                g.Add("Branché sur", Clean(adapterString));
                g.Add("Couleurs", cur.dmBitsPerPel + " bits");
                string mkName;
                if (mk != null && Makers.MonitorMakers.TryGetValue(mk, out mkName)) { g.Add("Fabricant", mkName); Makers.Fiche(g, mkName, nm.StartsWith(mkName, StringComparison.OrdinalIgnoreCase) ? nm : mkName + " " + nm); }
                else if (!string.IsNullOrEmpty(nm) && !Regex.IsMatch(nm, "^(Generic|Écran|Moniteur)", RegexOptions.IgnoreCase)) Makers.Fiche(g, nm, nm);
                adapters.Add(adapterString);
                if (lowHz)
                    r.Advice.Add(new SpecAdvice(SpecTone.Fix, "screens", nm + " est réglé à " + cur.dmDisplayFrequency + " Hz au lieu de " + maxHzHere,
                        "Tu ne profites pas de la fluidité de ton écran. Paramètres > Système > Écran > Écran avancé > Choisir une fréquence d'actualisation : prends " + maxHzHere + " Hz."));
                if (Integrated(adapterString) != "Carte graphique" && r["gpu"] != null && r["gpu"].Groups.Any(gg => gg.Sub == "Carte graphique"))
                    r.Advice.Add(new SpecAdvice(SpecTone.Fix, "screens", nm + " est branché sur la carte mère",
                        "Il utilise la puce graphique du processeur, pas ta carte graphique : en jeu c'est beaucoup moins puissant. Branche le câble sur les sorties de la carte graphique (en bas du boîtier, à l'horizontale)."));
            }
            s.Headline = count == 0 ? "Aucun écran" : count + " écran" + (count > 1 ? "s" : "");
            s.Sub = string.Join(" · ", s.Groups.Select(gg => gg.Items.Where(i => i.Key == "Fréquence").Select(i => i.Value.Split(' ')[0] + " Hz").FirstOrDefault()).Where(v => v != null));
        }

        static string HwId(string id)
        {
            var m = Regex.Match(id ?? "", @"(?:DISPLAY|MONITOR)\\([^\\]+)\\", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : null;
        }

        // =============================================================== stockage

        public static string HealthFile { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard", "monpc", "sante-disques.json"); } }

        static void Storage(SpecReport r)
        {
            var s = new SpecSection { Id = "disks", Title = "Stockage", Glyph = "" };
            r.Sections.Add(s);
            const string ns = @"root\Microsoft\Windows\Storage";
            var disks = Q("SELECT * FROM MSFT_PhysicalDisk", ns);
            var parts = Q("SELECT DiskNumber, DriveLetter FROM MSFT_Partition", ns);
            var logical = Q("SELECT DeviceID, Size, FreeSpace, VolumeName, FileSystem FROM Win32_LogicalDisk WHERE DriveType = 3").ToDictionary(x => S(x, "DeviceID"), x => x, StringComparer.OrdinalIgnoreCase);
            var health = ReadHealth();
            string sysDrive = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\');
            long total = 0;
            foreach (var d in disks.OrderBy(x => L(x, "DeviceId")))
            {
                var id = S(d, "DeviceId");
                long size = L(d, "Size"); total += Math.Max(0, size);
                long media = L(d, "MediaType"), bus = L(d, "BusType"), hs = L(d, "HealthStatus");
                string type = bus == 17 ? "SSD NVMe" : bus == 7 ? "Disque USB" : media == 4 ? "SSD SATA" : media == 3 ? "Disque dur" : "Disque";
                var name = S(d, "FriendlyName");
                if (name != null && Regex.IsMatch(name, @"^ST\d+DX", RegexOptions.IgnoreCase)) type = "Disque hybride (SSHD)";
                var letters = parts.Where(p => S(p, "DiskNumber") == id).Select(p => S(p, "DriveLetter")).Where(l => !string.IsNullOrEmpty(l) && l != "\0" && char.IsLetter(l[0])).Select(l => l[0] + ":").ToList();
                bool sys = letters.Any(l => l.Equals(sysDrive, StringComparison.OrdinalIgnoreCase));
                var g = s.Group(name, type + " · " + Size(size) + (sys ? " · Windows" : ""));
                g.Add("Type", type).Add("Capacité", Size(size));
                g.Add("Santé (Windows)", hs == 0 ? "Bonne" : hs == 1 ? "Avertissement" : hs == 2 ? "Mauvaise" : "Inconnue", hs == 0 ? SpecTone.Good : hs == 1 ? SpecTone.Check : hs == 2 ? SpecTone.Fix : SpecTone.None);
                g.Add("Micrologiciel", S(d, "FirmwareVersion"));
                if (bus != 7) Makers.Fiche(g, name, name);
                DiskHealth h;
                if (health != null && health.TryGetValue(id ?? "", out h))
                {
                    if (h.Temp > 0) g.Add("Température", h.Temp + " °C" + (h.TempMax > 0 ? " (max " + h.TempMax + " °C)" : ""), h.Temp >= 60 ? SpecTone.Fix : h.Temp >= 50 ? SpecTone.Check : SpecTone.Good);
                    if (h.Wear >= 0 && type.StartsWith("SSD")) g.Add("Usure", h.Wear + " %" + " (reste ~" + (100 - h.Wear) + " % de durée de vie)", h.Wear >= 80 ? SpecTone.Fix : h.Wear >= 50 ? SpecTone.Check : SpecTone.Good);
                    if (h.Hours > 0) g.Add("Heures d'utilisation", h.Hours.ToString("N0", Fr) + " h (≈ " + (h.Hours / 24.0 / 365).ToString("0.#", Fr) + " ans allumé)");
                    if (h.Starts > 0) g.Add("Démarrages", h.Starts.ToString("N0", Fr));
                    long errs = Math.Max(0, h.ReadErrors) + Math.Max(0, h.WriteErrors);
                    if (h.ReadErrors >= 0 || h.WriteErrors >= 0) g.Add("Erreurs non corrigées", errs.ToString("N0", Fr), errs > 0 ? SpecTone.Fix : SpecTone.Good);
                    if (errs > 0) r.Advice.Add(new SpecAdvice(SpecTone.Fix, "disks", name + " a des erreurs de lecture / écriture", "Sauvegarde dès maintenant ce qu'il contient d'important : un disque qui commence à faire des erreurs peut lâcher sans prévenir."));
                    if (h.Wear >= 80) r.Advice.Add(new SpecAdvice(SpecTone.Fix, "disks", name + " est usé à " + h.Wear + " %", "Prévois de le remplacer et garde une sauvegarde de son contenu."));
                }
                if (hs == 1 || hs == 2) r.Advice.Add(new SpecAdvice(SpecTone.Fix, "disks", "Windows signale un souci sur " + name, "Sauvegarde son contenu important dès maintenant, puis lis la santé détaillée."));
                if (sys && (type == "Disque dur" || type.StartsWith("Disque hybride"))) r.Advice.Add(new SpecAdvice(SpecTone.Check, "disks", "Windows est sur un disque dur", "Un SSD rend Windows et les jeux bien plus rapides à démarrer."));
                foreach (var l in letters)
                {
                    ManagementBaseObject v;
                    if (!logical.TryGetValue(l, out v)) continue;
                    long vs = L(v, "Size"), vf = L(v, "FreeSpace");
                    if (vs <= 0) continue;
                    var vol = s.Group("  " + l + (string.IsNullOrEmpty(S(v, "VolumeName")) ? "" : " " + S(v, "VolumeName")), "sur " + name);
                    vol.Bar = 1 - vf / (double)vs;
                    double freePct = vf * 100.0 / vs;
                    vol.Add("Libre", Size(vf) + " sur " + Size(vs) + " (" + freePct.ToString("0", Fr) + " %)", freePct < 8 ? SpecTone.Fix : freePct < 15 ? SpecTone.Check : SpecTone.None);
                    vol.Add("Système de fichiers", S(v, "FileSystem"));
                    if (freePct < 10) r.Advice.Add(new SpecAdvice(freePct < 5 ? SpecTone.Fix : SpecTone.Check, "disks", l + " est presque plein (" + Size(vf) + " libres)", "Espace disque te montre ce qui prend la place et ce qui peut partir sans risque."));
                }
            }
            s.Headline = disks.Count + " disque" + (disks.Count > 1 ? "s" : "") + " · " + Size(total);
            s.Sub = health == null ? "Santé détaillée : à lire (droits administrateur)" : "Santé détaillée lue " + When(File.GetLastWriteTime(HealthFile));
        }

        static string When(DateTime d)
        {
            var days = (DateTime.Today - d.Date).TotalDays;
            return days == 0 ? "aujourd'hui à " + d.ToString("HH:mm") : days == 1 ? "hier à " + d.ToString("HH:mm") : "le " + d.ToString("d MMMM", Fr);
        }

        static Dictionary<string, DiskHealth> ReadHealth()
        {
            try
            {
                if (!File.Exists(HealthFile)) return null;
                var l = new JavaScriptSerializer().Deserialize<List<DiskHealth>>(File.ReadAllText(HealthFile, Encoding.UTF8));
                return l == null ? null : l.Where(x => x.Id != null).GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First());
            }
            catch { return null; }
        }

        public const string AdminFlag = "--monpc-sante";

        /// <summary>Processus administrateur : lit les compteurs de fiabilité des disques et les écrit dans HealthFile (chemin fixe).</summary>
        public static int RunAdmin()
        {
            try
            {
                var ps = "$ErrorActionPreference='SilentlyContinue'; Get-PhysicalDisk | ForEach-Object { $c = $_ | Get-StorageReliabilityCounter; " +
                         "[pscustomobject]@{ Id = [string]$_.DeviceId; Temp = $c.Temperature; TempMax = $c.TemperatureMax; Wear = $c.Wear; Hours = $c.PowerOnHours; " +
                         "ReadErrors = $c.ReadErrorsUncorrected; WriteErrors = $c.WriteErrorsUncorrected; Starts = $c.StartStopCycleCount } } | ConvertTo-Json -Compress";
                var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + ps.Replace("\"", "\\\"") + "\"")
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
                string json;
                using (var p = Process.Start(psi))
                {
                    var o = p.StandardOutput.ReadToEndAsync();
                    if (!p.WaitForExit(60000)) { try { p.Kill(); } catch { } return 2; }
                    json = o.Result.Trim();
                }
                if (json.StartsWith("{")) json = "[" + json + "]";
                var raw = new JavaScriptSerializer().Deserialize<List<Dictionary<string, object>>>(json) ?? new List<Dictionary<string, object>>();
                Func<Dictionary<string, object>, string, long> num = (d, k) => { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToInt64(v) : -1; };
                var list = raw.Select(d => new DiskHealth
                {
                    Id = d.ContainsKey("Id") && d["Id"] != null ? d["Id"].ToString() : null,
                    Temp = (int)num(d, "Temp"), TempMax = (int)num(d, "TempMax"), Wear = (int)num(d, "Wear"),
                    Hours = num(d, "Hours"), ReadErrors = num(d, "ReadErrors"), WriteErrors = num(d, "WriteErrors"), Starts = num(d, "Starts"),
                }).ToList();
                Directory.CreateDirectory(Path.GetDirectoryName(HealthFile));
                File.WriteAllText(HealthFile, new JavaScriptSerializer().Serialize(list), Encoding.UTF8);
                return 0;
            }
            catch { return 1; }
        }

        // =============================================================== Windows

        static void Windows(SpecReport r)
        {
            var s = new SpecSection { Id = "windows", Title = "Windows", Glyph = "" };
            r.Sections.Add(s);
            var os = Q("SELECT * FROM Win32_OperatingSystem").FirstOrDefault();
            const string cv = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            var disp = Reg(Registry.LocalMachine, cv, "DisplayVersion") as string;
            var build = Reg(Registry.LocalMachine, cv, "CurrentBuildNumber") as string;
            var ubr = Reg(Registry.LocalMachine, cv, "UBR");
            var caption = os != null ? S(os, "Caption") : "Windows";
            caption = (caption ?? "").Replace("Microsoft ", "");
            if (build != null && int.Parse(build) >= 22000) caption = caption.Replace("Windows 10", "Windows 11");
            s.Headline = caption + (disp != null ? " " + disp : "");
            s.Sub = "build " + build + (ubr != null ? "." + ubr : "");
            var g = s.Group("Système");
            g.Add("Édition", caption).Add("Version", disp).Add("Build", build + (ubr != null ? "." + ubr : ""));
            if (os != null)
            {
                g.Add("Architecture", S(os, "OSArchitecture"));
                var inst = D(os, "InstallDate");
                if (inst.HasValue) g.Add("Installé le", Date(inst.Value));
                var boot = D(os, "LastBootUpTime");
                if (boot.HasValue)
                {
                    var up = DateTime.Now - boot.Value;
                    g.Add("Allumé depuis", (up.TotalDays >= 1 ? (int)up.TotalDays + " j " : "") + up.Hours + " h " + up.Minutes.ToString("00") + (up.TotalDays >= 7 ? "  (un redémarrage fait du bien)" : ""), up.TotalDays >= 14 ? SpecTone.Check : SpecTone.None);
                }
                g.Add("Nom du PC", S(os, "CSName"));
            }
            g.Add("Compte", Environment.UserName);
            var lic = Q("SELECT LicenseStatus FROM SoftwareLicensingProduct WHERE PartialProductKey IS NOT NULL AND ApplicationID = '55c92734-d682-4d71-983e-d6ec3f16059f'").FirstOrDefault();
            if (lic != null)
            {
                bool act = L(lic, "LicenseStatus") == 1;
                g.Add("Activation", act ? "Activé" : "Pas activé", act ? SpecTone.Good : SpecTone.Check);
            }

            var p = s.Group("Réglages qui jouent sur les jeux");
            string plan = null;
            try { var o = PcAJourApp.Util.Capture("powercfg.exe", "/getactivescheme", 5000); var m = Regex.Match(o, @"\((.+)\)"); if (m.Success) plan = m.Groups[1].Value.Trim(); } catch { }
            p.Add("Mode d'alimentation", plan);
            var gm = Reg(Registry.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled");
            p.Add("Mode Jeu", gm == null || Convert.ToInt32(gm) == 1 ? "Activé" : "Désactivé");
            var hags = Reg(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode");
            if (hags != null) p.Add("Planification GPU matérielle", Convert.ToInt32(hags) == 2 ? "Activée" : "Désactivée");
            var hvci = Reg(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled");
            if (hvci != null) p.Add("Intégrité de la mémoire", Convert.ToInt32(hvci) == 1 ? "Activée (protège, coûte un peu en jeu)" : "Désactivée");
        }

        // =============================================================== réseau

        static void Network(SpecReport r)
        {
            var s = new SpecSection { Id = "network", Title = "Réseau", Glyph = "" };
            r.Sections.Add(s);
            PcAJourApp.NetLink main = null;
            try { main = PcAJourApp.NetCheck.Current(); } catch { }
            s.Headline = main == null ? "Pas connecté" : main.Kind + " · " + (main.Wifi && main.Signal >= 0 ? "signal " + main.Signal + " %" : PcAJourApp.NetCheck.SpeedText(main.Speed));
            s.Sub = main != null ? main.Description : null;
            var nics = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback && n.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Tunnel)
                .Where(n => !Regex.IsMatch(n.Description + " " + n.Name, "virtual|hyper-v|vmware|virtualbox|wan miniport|kernel debug|bluetooth|tap-|wintun|vpn|teredo|isatap|zerotier|tailscale|radmin|hamachi", RegexOptions.IgnoreCase))
                .OrderBy(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up ? 0 : 1).ToList();
            foreach (var n in nics)
            {
                bool up = n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up;
                bool wifi = n.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211;
                var g = s.Group(n.Description, (wifi ? "Wi-Fi" : "Câble") + (up ? (main != null && main.Description == n.Description ? " · utilisée pour Internet" : " · branchée") : " · pas branchée"));
                g.Add("Type", wifi ? "Wi-Fi" : "Ethernet").Add("État", up ? "Connectée" : "Débranchée / coupée", up ? SpecTone.Good : SpecTone.None);
                if (up && n.Speed > 0) g.Add("Vitesse de liaison", PcAJourApp.NetCheck.SpeedText(n.Speed));
                try
                {
                    var ip = n.GetIPProperties().UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);
                    if (ip != null && up) g.Add("Adresse IP", ip.Address.ToString());
                }
                catch { }
                Makers.Fiche(g, n.Description, n.Description);
                Makers.Pilotes(g, n.Description);
                var mac = n.GetPhysicalAddress().ToString();
                if (mac.Length == 12) g.Add("Adresse MAC", string.Join(":", Enumerable.Range(0, 6).Select(i => mac.Substring(i * 2, 2))));
                if (main != null && main.Description == n.Description && main.Wifi)
                {
                    g.Add("Réseau Wi-Fi", main.Ssid).Add("Signal", main.Signal >= 0 ? main.Signal + " %" : null).Add("Bande", main.Band).Add("Norme", main.Radio);
                }
            }
        }

        // =============================================================== son et périphériques

        static void Devices(SpecReport r)
        {
            var s = new SpecSection { Id = "devices", Title = "Son et périphériques", Glyph = "" };
            r.Sections.Add(s);
            var all = Q("SELECT Name, PNPClass, Status, Present FROM Win32_PnPEntity WHERE PNPClass = 'AudioEndpoint' OR PNPClass = 'Keyboard' OR PNPClass = 'Mouse' OR PNPClass = 'Camera' OR PNPClass = 'Image' OR PNPClass = 'Bluetooth' OR PNPClass = 'MEDIA'");
            Func<string, List<string>> names = cls => all.Where(x => S(x, "PNPClass") == cls && S(x, "Status") == "OK").Select(x => S(x, "Name")).Where(n => !string.IsNullOrEmpty(n)).Distinct().OrderBy(n => n).ToList();
            var endpoints = names("AudioEndpoint");
            var outs = endpoints.Where(n => !Regex.IsMatch(n, "micro|mic|entrée|input|line in|ligne", RegexOptions.IgnoreCase)).ToList();
            var ins = endpoints.Except(outs).ToList();
            var cards = names("MEDIA").Where(n => !Regex.IsMatch(n, "NVIDIA Virtual|Steam Streaming|Virtual Audio|Voicemeeter", RegexOptions.IgnoreCase)).ToList();
            var g = s.Group("Son");
            for (int i = 0; i < outs.Count; i++) g.Add(i == 0 ? "Sorties" : "", outs[i]);
            for (int i = 0; i < ins.Count; i++) g.Add(i == 0 ? "Entrées (micros)" : "", ins[i]);
            for (int i = 0; i < cards.Count; i++) g.Add(i == 0 ? "Puces son" : "", cards[i]);
            foreach (var c in cards) Makers.Pilotes(g, c);
            var p = s.Group("Périphériques");
            Action<string, List<string>> list = (k, l) => { for (int i = 0; i < l.Count; i++) p.Add(i == 0 ? k : "", l[i]); };
            list("Claviers", names("Keyboard"));
            list("Souris", names("Mouse"));
            list("Caméras", names("Camera").Concat(names("Image")).Distinct().ToList());
            var bt = names("Bluetooth").Where(n => !Regex.IsMatch(n, "Enumerator|Énumérateur|RFCOMM|LE Generic|Service|Device \\(", RegexOptions.IgnoreCase)).ToList();
            list("Bluetooth", bt);
            p.Sub = "liste détaillée en lecture…";
            var bat = Q("SELECT * FROM Win32_Battery").FirstOrDefault();
            if (bat != null) s.Group("Batterie").Add("Charge", L(bat, "EstimatedChargeRemaining") + " %").Add("Nom", S(bat, "Name"));
            s.Headline = outs.Count + " sortie" + (outs.Count > 1 ? "s" : "") + " son · " + ins.Count + " micro" + (ins.Count > 1 ? "s" : "");
            s.Sub = names("Keyboard").Count + " clavier(s), " + names("Mouse").Count + " souris";
        }

        // =============================================================== en direct

        static PerformanceCounter cpuTotal, cpuPerf;
        static List<PerformanceCounter> cores;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        class MEMORYSTATUSEX { public uint dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)); public uint dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)] static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        /// <summary>Une mesure (appelée sur un fil de fond). Le premier appel prépare les compteurs.</summary>
        public static LiveSample Live(double baseMhz, bool nvidia)
        {
            var l = new LiveSample();
            try
            {
                if (cpuTotal == null)
                {
                    cpuTotal = new PerformanceCounter("Processor Information", "% Processor Utility", "_Total");
                    try { cpuPerf = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total"); cpuPerf.NextValue(); } catch { cpuPerf = null; }
                    cores = new PerformanceCounterCategory("Processor Information").GetInstanceNames().Where(n => Regex.IsMatch(n, @"^\d+,\d+$"))
                        .OrderBy(n => int.Parse(n.Split(',')[0])).ThenBy(n => int.Parse(n.Split(',')[1]))
                        .Select(n => new PerformanceCounter("Processor Information", "% Processor Utility", n)).ToList();
                    cpuTotal.NextValue(); foreach (var c in cores) c.NextValue();
                    System.Threading.Thread.Sleep(400);
                }
                l.CpuLoad = Math.Min(100, cpuTotal.NextValue());
                if (cpuPerf != null && baseMhz > 0) l.CpuMhz = baseMhz * cpuPerf.NextValue() / 100;
                foreach (var c in cores) l.Cores.Add(Math.Min(100, c.NextValue()));
            }
            catch { }
            try
            {
                var m = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(m)) { l.RamUsedPct = m.dwMemoryLoad; l.RamTotalGb = m.ullTotalPhys / (double)(1L << 30); l.RamUsedGb = (m.ullTotalPhys - m.ullAvailPhys) / (double)(1L << 30); }
            }
            catch { }
            if (nvidia)
            {
                var o = NvidiaSmi("temperature.gpu,utilization.gpu,memory.used,memory.total,clocks.gr,power.draw,fan.speed");
                if (o != null)
                {
                    var p = o.Split('\n')[0].Split(',').Select(t => t.Trim()).ToArray();
                    Func<int, double> n = i => { double v; return i < p.Length && double.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : -1; };
                    l.GpuTemp = n(0); l.GpuLoad = n(1); l.GpuMemUsed = n(2); l.GpuMemTotal = n(3); l.GpuClock = n(4); l.GpuPower = n(5); l.GpuFan = n(6);
                }
            }
            return l;
        }

        // =============================================================== rapport texte

        public static string Text(SpecReport r)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Fiche du PC — " + r.When.ToString("dd/MM/yyyy HH:mm") + " (MyDashboard " + AppInfo.Version + ")");
            sb.AppendLine();
            foreach (var s in r.Sections)
            {
                sb.AppendLine("=== " + s.Title.ToUpperInvariant() + " : " + s.Headline + (string.IsNullOrEmpty(s.Sub) ? "" : " (" + s.Sub + ")"));
                foreach (var g in s.Groups)
                {
                    sb.AppendLine("  " + g.Title.Trim() + (string.IsNullOrEmpty(g.Sub) ? "" : " — " + g.Sub));
                    foreach (var i in g.Items) sb.AppendLine("    " + (i.Key == "" ? "".PadRight(30) : (i.Key + " : ").PadRight(30)) + i.Value);
                    foreach (var l in g.Links) sb.AppendLine("    → " + l.Text + " : " + l.Url);
                }
                sb.AppendLine();
            }
            if (r.Advice.Count > 0)
            {
                sb.AppendLine("=== À VOIR");
                foreach (var a in r.Advice.OrderBy(a => a.Tone == SpecTone.Fix ? 0 : 1)) sb.AppendLine("  • " + a.Title + " — " + a.Detail);
            }
            return sb.ToString();
        }

        // =============================================================== test sans fenêtre

        /// <summary>--monpc-test rapport.txt : lit tout (sans droits administrateur) et écrit la fiche + quelques contrôles.</summary>
        public static void SelfTest(string report)
        {
            var sb = new StringBuilder();
            int fails = 0;
            Action<bool, string> check = (c, w) => { sb.AppendLine((c ? "OK    " : "ÉCHEC ") + w); if (!c) fails++; };
            try
            {
                var sw = Stopwatch.StartNew();
                var r = Read();
                sb.AppendLine("Lecture en " + sw.ElapsedMilliseconds + " ms");
                foreach (var id in new[] { "cpu", "board", "ram", "gpu", "screens", "disks", "windows", "network", "devices" })
                    check(r[id] != null && !string.IsNullOrEmpty(r[id].Headline) && r[id].Groups.Count > 0, "section " + id + " : " + (r[id] != null ? r[id].Headline : "absente"));
                sw.Restart();
                var l1 = Live(r.BaseMhz, r.HasNvidia);
                System.Threading.Thread.Sleep(1000);
                var l2 = Live(r.BaseMhz, r.HasNvidia);
                sb.AppendLine("Direct en " + sw.ElapsedMilliseconds + " ms : CPU " + Math.Round(l2.CpuLoad) + " % à " + Math.Round(l2.CpuMhz) + " MHz, " + l2.Cores.Count + " threads, RAM " + Math.Round(l2.RamUsedPct) + " %, GPU " + l2.GpuTemp + " °C " + l2.GpuLoad + " %");
                check(l2.CpuLoad >= 0 && l2.Cores.Count > 0, "charge du processeur lue");
                check(l2.RamUsedPct > 0, "RAM utilisée lue");
                if (r.HasNvidia) check(l2.GpuTemp > 0, "température de la carte graphique lue (nvidia-smi)");
                // conseils sur des cas inventés
                var fake = new SpecReport();
                check(RamMaker("Unknown", "CMK32GX5M2E6000Z36") == "Corsair" && RamMaker("Unknown", "F5-6000J3038F16G") == "G.Skill", "fabricant de RAM déduit de la référence");
                check(Integrated("AMD Radeon(TM) Graphics") != "Carte graphique" && Integrated("NVIDIA GeForce RTX 4060") == "Carte graphique", "puce graphique intégrée reconnue");
                check(HwId(@"DISPLAY\MSI3CB4\5&2a0c8f3e&0&UID4352_0") == "MSI3CB4" && HwId(@"MONITOR\MSI3CB4\{4d36e96e-e325-11ce-bfc1-08002be10318}\0003") == "MSI3CB4", "écran retrouvé par son identifiant");
                sw.Restart();
                var per = Makers.ReadPeripherals();
                sb.AppendLine("Périphériques détaillés en " + sw.ElapsedMilliseconds + " ms : " + (per == null ? "échec" : per.Count + " — " + string.Join(" | ", per.Select(g => g.Title + " [" + g.Sub + "]"))));
                check(per != null, "périphériques USB / Bluetooth lus");
                Makers.Merge(r, per);
                var demo = Makers.Peripherals(Makers.ParseRows("[{\"Id\":\"USB/VID_046D&PID_C33A/166531543433\",\"Src\":\"USB\",\"Name\":\"G413\",\"Desc\":\"G413 Carbon Mechanical Gaming Keyboard\",\"Kinds\":\"HIDClass;Keyboard\"},"
                    + "{\"Id\":\"USB/VID_174C&PID_2074/8\",\"Src\":\"USB\",\"Name\":\"Concentrateur USB générique\",\"Desc\":\"ASM107x\",\"Kinds\":\"USB\"},"
                    + "{\"Id\":\"USB/VID_9999&PID_0001/X\",\"Src\":\"USB\",\"Name\":\"Périphérique USB composite\",\"Desc\":\"\",\"Kinds\":\"HIDClass;Mouse\"}]"));
                check(demo.Count == 2 && demo[1].Title == "Logitech G413 Carbon Mechanical Gaming Keyboard" && demo[1].Links.Any(l => l.Text == "Fiche Logitech") && demo[0].Sub.StartsWith("Souris") && demo[0].Links.Any(l => l.Text == "Identifier le fabricant"), "périphériques : fabricant par VID, hub ignoré, liens");
                check(demo.All(g => g.Items.All(i => i.Value.IndexOf("166531543433") < 0)), "périphériques : pas de numéro de série");
                check(Makers.Find("Micro-Star International Co., Ltd.").Name == "MSI" && Makers.Find("NVIDIA GeForce RTX 4070").Name == "NVIDIA" && Makers.Find("Samsung SSD 990 PRO 2TB").Name == "Samsung", "fabricants reconnus");
                check(r["board"].Groups.Any(g => g.Items.Any(i => i.Key == "Prérequis Windows 11")), "prérequis Windows 11");
                check(r.Sections.Count(x => x.Groups.Any(g => g.Links.Count > 0)) >= 4, "liens Fiche / Pilotes sur les pièces");
                sb.AppendLine();
                sb.AppendLine(Text(r));
            }
            catch (Exception ex) { fails++; sb.AppendLine("ERREUR " + ex); }
            File.WriteAllText(report, (fails == 0 ? "TOUT BON" : fails + " ÉCHEC(S)") + Environment.NewLine + sb, new UTF8Encoding(true));
        }
    }
}
