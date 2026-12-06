using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MyDashboard.MonPcApp
{
    public class SpecLink
    {
        public string Text, Url;
        public SpecLink(string text, string url) { Text = text; Url = url; }
    }

    /// <summary>
    /// Fabricants connus et leur site : liens « Fiche » (recherche limitée au site du fabricant, la première réponse est en général la fiche du produit)
    /// et « Pilotes » pour chaque pièce du PC. Repris du PC à Jour d'un ami.
    /// </summary>
    public static class Makers
    {
        public class Maker { public Regex Rx; public string Name, Domain; }
        static readonly List<Maker> table = new List<Maker>();

        static void Add(string rx, string name, string domain)
        {
            table.Add(new Maker { Rx = new Regex(rx, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), Name = name, Domain = domain });
        }

        static Makers()
        {
            Add(@"Micro-Star|\bMSI\b", "MSI", "msi.com");
            Add(@"ASUS|\bROG\b", "ASUS", "asus.com");
            Add(@"Gigabyte|AORUS", "Gigabyte", "gigabyte.com");
            Add(@"ASRock", "ASRock", "asrock.com");
            Add(@"\bDell\b|Alienware", "Dell", "dell.com");
            Add(@"\bHP\b|Hewlett", "HP", "hp.com");
            Add(@"Lenovo|ThinkPad|IdeaPad", "Lenovo", "lenovo.com");
            Add(@"\bAcer\b|Predator", "Acer", "acer.com");
            Add(@"Samsung", "Samsung", "samsung.com");
            Add(@"\bLG\b", "LG", "lg.com");
            Add(@"BenQ|ZOWIE", "BenQ", "benq.com");
            Add(@"\bAOC\b", "AOC", "aoc.com");
            Add(@"Philips", "Philips", "philips.com");
            Add(@"ViewSonic", "ViewSonic", "viewsonic.com");
            Add(@"iiyama", "iiyama", "iiyama.com");
            Add(@"Microsoft", "Microsoft", "microsoft.com");
            Add(@"Apple", "Apple", "apple.com");
            Add(@"\bSony\b", "Sony", "sony.com");
            Add(@"Logitech", "Logitech", "logitech.com");
            Add(@"Razer", "Razer", "razer.com");
            Add(@"Corsair", "Corsair", "corsair.com");
            Add(@"SteelSeries", "SteelSeries", "steelseries.com");
            Add(@"HyperX", "HyperX", "hyperx.com");
            Add(@"Kingston", "Kingston", "kingston.com");
            Add(@"Crucial|^CT\d{3,}", "Crucial", "crucial.com");
            Add(@"Micron", "Micron", "micron.com");
            Add(@"SK ?hynix|Hynix", "SK hynix", "skhynix.com");
            Add(@"SanDisk", "SanDisk", "sandisk.com");
            Add(@"Western Digital|\bWDC?\b|WD_BLACK", "Western Digital", "westerndigital.com");
            Add(@"Seagate|\bST\d{3,}", "Seagate", "seagate.com");
            Add(@"Toshiba|Kioxia|\bKXG|\bXG\d", "Toshiba / KIOXIA", "kioxia.com");
            Add(@"Intel", "Intel", "intel.fr");
            Add(@"\bAMD\b|Radeon|Ryzen|Advanced Micro", "AMD", "amd.com");
            Add(@"NVIDIA|GeForce", "NVIDIA", "nvidia.com");
            Add(@"Realtek", "Realtek", "realtek.com");
            Add(@"MediaTek|Ralink", "MediaTek", "mediatek.com");
            Add(@"Qualcomm|Atheros", "Qualcomm", "qualcomm.com");
            Add(@"Broadcom", "Broadcom", "broadcom.com");
            Add(@"G\.?Skill", "G.Skill", "gskill.com");
            Add(@"Team ?Group|T-Force", "TeamGroup", "teamgroupinc.com");
            Add(@"ADATA|XPG", "ADATA", "adata.com");
            Add(@"Transcend", "Transcend", "transcend-info.com");
            Add(@"Patriot", "Patriot", "patriotmemory.com");
            Add(@"\bPNY\b", "PNY", "pny.com");
            Add(@"Lexar", "Lexar", "lexar.com");
            Add(@"Creative", "Creative", "creative.com");
            Add(@"\bTrust\b", "Trust", "trust.com");
            Add(@"Elgato", "Elgato", "elgato.com");
            Add(@"Wacom", "Wacom", "wacom.com");
            Add(@"Huion", "Huion", "huion.com");
            Add(@"Canon", "Canon", "canon.fr");
            Add(@"Epson", "Epson", "epson.fr");
            Add(@"Brother", "Brother", "brother.fr");
            Add(@"TP-?Link", "TP-Link", "tp-link.com");
            Add(@"Netgear", "Netgear", "netgear.com");
            Add(@"Nintendo", "Nintendo", "nintendo.com");
            Add(@"Jabra", "Jabra", "jabra.com");
            Add(@"Sennheiser", "Sennheiser", "sennheiser.com");
            Add(@"Turtle Beach|ROCCAT", "Turtle Beach", "turtlebeach.com");
            Add(@"Cooler ?Master", "Cooler Master", "coolermaster.com");
            Add(@"Thrustmaster", "Thrustmaster", "thrustmaster.com");
            Add(@"8BitDo", "8BitDo", "8bitdo.com");
            Add(@"Anker", "Anker", "anker.com");
            Add(@"Huawei", "Huawei", "huawei.com");
            Add(@"Cherry", "Cherry", "cherry.de");
        }

        static readonly Dictionary<string, string> DriverPages = new Dictionary<string, string>
        {
            { "Intel", "https://www.intel.fr/content/www/fr/fr/download-center/home.html" },
            { "NVIDIA", "https://www.nvidia.com/fr-fr/drivers/" },
            { "AMD", "https://www.amd.com/fr/support/download/drivers.html" },
            { "Realtek", "https://www.realtek.com/Download" }
        };

        /// <summary>Code de trois lettres du fabricant d'un écran (inscrit dans l'écran lui-même).</summary>
        public static readonly Dictionary<string, string> MonitorMakers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "SAM", "Samsung" }, { "GSM", "LG" }, { "DEL", "Dell" }, { "AUS", "ASUS" }, { "ACI", "ASUS" }, { "AOC", "AOC" },
            { "BNQ", "BenQ" }, { "PHL", "Philips" }, { "MSI", "MSI" }, { "GBT", "Gigabyte" }, { "ACR", "Acer" }, { "HWP", "HP" },
            { "HPN", "HP" }, { "LEN", "Lenovo" }, { "VSC", "ViewSonic" }, { "IVM", "iiyama" }, { "SNY", "Sony" }, { "APP", "Apple" },
            { "NEC", "NEC" }, { "EIZ", "EIZO" }, { "XMI", "Xiaomi" }, { "TCL", "TCL" }, { "HKC", "HKC" }, { "SHP", "Sharp" },
            { "CMN", "Innolux" }, { "AUO", "AU Optronics" }, { "BOE", "BOE" }, { "LGD", "LG Display" }, { "SDC", "Samsung Display" },
            { "IVO", "InfoVision" }, { "CSO", "CSOT" }
        };

        /// <summary>Identifiant du fabricant d'un périphérique USB (les 4 caractères après VID_).</summary>
        static readonly Dictionary<string, string> Vids = new Dictionary<string, string>
        {
            { "046D", "Logitech" }, { "1532", "Razer" }, { "1B1C", "Corsair" }, { "1038", "SteelSeries" }, { "045E", "Microsoft" },
            { "0951", "Kingston" }, { "03F0", "HP" }, { "05AC", "Apple" }, { "0B05", "ASUS" }, { "1462", "MSI" }, { "0DB0", "MSI" },
            { "2516", "Cooler Master" }, { "1E7D", "Turtle Beach" }, { "291A", "Anker" }, { "04E8", "Samsung" }, { "0781", "SanDisk" },
            { "054C", "Sony" }, { "057E", "Nintendo" }, { "0FD9", "Elgato" }, { "0B0E", "Jabra" }, { "041E", "Creative" },
            { "0BDA", "Realtek" }, { "04A9", "Canon" }, { "04B8", "Epson" }, { "04F9", "Brother" }, { "056A", "Wacom" },
            { "256C", "Huion" }, { "145F", "Trust" }, { "413C", "Dell" }, { "17EF", "Lenovo" }, { "0502", "Acer" },
            { "046A", "Cherry" }, { "2DC8", "8BitDo" }, { "044F", "Thrustmaster" }, { "8087", "Intel" }, { "0A5C", "Broadcom" },
            { "2357", "TP-Link" }, { "0846", "Netgear" }, { "12D1", "Huawei" }, { "0BC2", "Seagate" }, { "1058", "Western Digital" },
            { "154B", "PNY" }, { "0955", "NVIDIA" }, { "1395", "Sennheiser" }, { "0CF3", "Qualcomm" }, { "0E8D", "MediaTek" },
            { "3434", "Keychron" }, { "28DE", "Valve" }, { "0C45", "Microdia" }, { "0D8C", "C-Media" }
        };

        public static Maker Find(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            return table.FirstOrDefault(m => m.Rx.IsMatch(text));
        }

        public static string Search(string domain, string query)
        {
            return "https://www.google.com/search?q=" + Uri.EscapeDataString("site:" + domain + " " + query);
        }

        public static string Web(string query) { return "https://www.google.com/search?q=" + Uri.EscapeDataString(query); }

        /// <summary>« Fiche Fabricant » (ou « Chercher la fiche ») pour ce modèle.</summary>
        public static SpecGroup Fiche(SpecGroup g, string makerText, string model)
        {
            if (g == null || string.IsNullOrWhiteSpace(model)) return g;
            var m = Find(makerText) ?? Find(model);
            if (m != null) g.Link("Fiche " + m.Name, Search(m.Domain, model.Trim()));
            else g.Link("Chercher la fiche", Web(model.Trim()));
            return g;
        }

        /// <summary>« Pilotes Fabricant » quand il a une page de pilotes connue (Intel, NVIDIA, AMD, Realtek).</summary>
        public static SpecGroup Pilotes(SpecGroup g, string makerText)
        {
            if (g == null) return g;
            var m = Find(makerText);
            string url;
            if (m != null && DriverPages.TryGetValue(m.Name, out url) && !g.Links.Any(l => l.Url == url)) g.Link("Pilotes " + m.Name, url);
            return g;
        }

        // =============================================================== périphériques USB et Bluetooth

        // Lu par PowerShell (passé en base64 : pas de souci de guillemets). Lecture seule. L'identifiant complet (avec le numéro de série) ne sort jamais d'ici.
        const string PeripheralScript = @"
$ProgressPreference='SilentlyContinue'; $ErrorActionPreference='SilentlyContinue'
[Console]::OutputEncoding=[Text.Encoding]::UTF8
$all=@{}
foreach($d in (Get-PnpDevice -PresentOnly)){ $all[$d.InstanceId]=$d }
function Kids($id,$depth){
 $out=@()
 if($depth -gt 3){ return $out }
 $k=(Get-PnpDeviceProperty -InstanceId $id -KeyName 'DEVPKEY_Device_Children').Data
 foreach($c in @($k)){ if($c -and $all.ContainsKey($c)){ $out+=[string]$all[$c].Class; $out+=@(Kids $c ($depth+1)) } }
 return $out
}
$res=@()
foreach($d in $all.Values){
 $id=$d.InstanceId; $src=''
 if($id -match '^USB\\VID_[0-9A-F]{4}&PID_[0-9A-F]{4}\\'){ $src='USB' }
 elseif($id -match '^(BTHENUM|BTHLE)\\DEV_'){ $src='BT' }
 if($src -eq ''){ continue }
 $desc=(Get-PnpDeviceProperty -InstanceId $id -KeyName 'DEVPKEY_Device_BusReportedDeviceDesc').Data
 $rem=(Get-PnpDeviceProperty -InstanceId $id -KeyName 'DEVPKEY_Device_Removable').Data
 $kinds=@(Kids $id 0 | Where-Object { $_ } | Select-Object -Unique)
 $res+=[pscustomobject]@{ Id=$id; Src=$src; Class=[string]$d.Class; Name=[string]$d.FriendlyName; Desc=[string]$desc; Removable=$rem; Kinds=($kinds -join ';') }
}
ConvertTo-Json -InputObject @($res) -Compress -Depth 3
";

        static readonly string[] KindOrder = { "Souris", "Clavier", "Manette / jeu", "Audio (casque, micro, DAC)", "Webcam / scanner", "Imprimante", "Lecteur d'empreinte", "Appareil portable", "Saisie (HID)", "Périphérique Bluetooth", "Périphérique USB" };

        const string GenericName = @"^(USB Composite Device|USB Input Device|USB Audio Device|USB Mass Storage Device|Périphérique USB composite|Périphérique d.entrée USB|Périphérique audio USB|Périphérique de stockage de masse USB|Unknown USB Device.*|Périphérique USB inconnu.*|Generic.*|HID.*)$";

        static bool Has(string kinds, string k) { return kinds.IndexOf(";" + k + ";", StringComparison.OrdinalIgnoreCase) >= 0; }

        static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            return d.TryGetValue(key, out v) && v != null ? v.ToString().Trim() : "";
        }

        /// <summary>Périphériques USB et Bluetooth détaillés (un groupe par appareil), ou null si la lecture échoue. Peut prendre 15 à 30 s : jamais sur le fil de l'interface.</summary>
        public static List<SpecGroup> ReadPeripherals()
        {
            string json;
            try { json = PcAJourApp.Util.Capture("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(PeripheralScript)), 60000); }
            catch { return null; }
            List<Dictionary<string, object>> rows;
            try { rows = ParseRows(json); } catch { return null; }
            return Peripherals(rows);
        }

        public static List<SpecGroup> Peripherals(List<Dictionary<string, object>> rows)
        {
            var seen = new HashSet<string>();
            var found = new List<KeyValuePair<int, SpecGroup>>();
            foreach (var d in rows)
            {
                string id = Str(d, "Id"), src = Str(d, "Src"), name = Str(d, "Name"), desc = Str(d, "Desc");
                string kinds = ";" + Str(d, "Kinds") + ";";
                string all = name + " " + desc;
                if (Regex.IsMatch(all, @"\bhub\b|concentrateur|Root Hub", RegexOptions.IgnoreCase)) continue;

                var mm = Regex.Match(id, @"VID_([0-9A-F]{4})&PID_([0-9A-F]{4})", RegexOptions.IgnoreCase);
                string vid = mm.Success ? mm.Groups[1].Value.ToUpperInvariant() : "", pid = mm.Success ? mm.Groups[2].Value.ToUpperInvariant() : "";
                string maker;
                if (vid == "" || !Vids.TryGetValue(vid, out maker)) maker = "";

                string kind;
                if (Has(kinds, "Mouse")) kind = "Souris";
                else if (Has(kinds, "Keyboard")) kind = "Clavier";
                else if (Regex.IsMatch(all, @"controller|gamepad|manette|joystick|wheel|volant|xbox|dualsense|dualshock|flight|hotas", RegexOptions.IgnoreCase)) kind = "Manette / jeu";
                else if (Has(kinds, "Camera") || Has(kinds, "Image")) kind = "Webcam / scanner";
                else if (Has(kinds, "Printer") || Has(kinds, "PrintQueue")) kind = "Imprimante";
                else if (Has(kinds, "MEDIA") || Has(kinds, "AudioEndpoint") || (src == "BT" && Regex.IsMatch(all, @"casque|headset|headphone|buds|airpods|speaker|enceinte|soundcore|\bJBL\b|\bWH-|\bWF-", RegexOptions.IgnoreCase))) kind = "Audio (casque, micro, DAC)";
                else if (Has(kinds, "Biometric")) kind = "Lecteur d'empreinte";
                else if (Has(kinds, "WPD")) kind = "Appareil portable";
                else if (Has(kinds, "DiskDrive") || Has(kinds, "SCSIAdapter") || Has(kinds, "USBSTOR") || Has(kinds, "CDROM") || Has(kinds, "HDC")) continue;   // déjà dans « Stockage »
                else if (src == "USB" && Has(kinds, "Bluetooth")) continue;                                                                                    // l'adaptateur Bluetooth : dans « Réseau »
                else if (Has(kinds, "Net")) continue;
                else if (Has(kinds, "HIDClass")) kind = "Saisie (HID)";
                else kind = src == "BT" ? "Périphérique Bluetooth" : "Périphérique USB";

                string display = desc != "" && !Regex.IsMatch(desc, GenericName, RegexOptions.IgnoreCase) ? desc
                               : name != "" && !Regex.IsMatch(name, GenericName, RegexOptions.IgnoreCase) ? name : "";
                if (display == "") display = maker != "" ? maker + " (périphérique USB)" : "Périphérique USB inconnu";
                else if (maker != "" && display.IndexOf(maker.Split(' ')[0], StringComparison.OrdinalIgnoreCase) < 0) display = maker + " " + display;
                if (!seen.Add(display.ToLowerInvariant())) continue;

                object rem;
                bool inner = src == "USB" && d.TryGetValue("Removable", out rem) && rem is bool && !(bool)rem;

                var g = new SpecGroup { Title = display, Sub = kind + (src == "BT" ? " · Bluetooth" : " · USB") + (inner ? " · intégré au PC" : "") };
                g.Add("Type", kind);
                g.Add("Fabricant", maker);
                g.Add("Connexion", src == "BT" ? "Bluetooth (appairé)" : "USB" + (vid != "" ? "  (identifiant " + vid + ":" + pid + ")" : ""));
                if (maker == "" && vid != "") g.Link("Identifier le fabricant", Web("USB VID_" + vid + " PID_" + pid));
                Fiche(g, maker != "" ? maker : display, display);
                found.Add(new KeyValuePair<int, SpecGroup>(Math.Max(0, Array.IndexOf(KindOrder, kind)) + (inner ? 100 : 0), g));
            }
            return found.OrderBy(k => k.Key).ThenBy(k => k.Value.Title, StringComparer.CurrentCultureIgnoreCase).Select(k => k.Value).ToList();
        }

        public static List<Dictionary<string, object>> ParseRows(string json)
        {
            var rows = new List<Dictionary<string, object>>();
            json = (json ?? "").Trim();
            int start = json.IndexOfAny(new[] { '[', '{' });
            if (start < 0) return rows;
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            object parsed = js.DeserializeObject(json.Substring(start));
            var single = parsed as Dictionary<string, object>;
            if (single != null) { rows.Add(single); return rows; }
            var list = parsed as System.Collections.IEnumerable;
            if (list != null)
                foreach (var x in list)
                {
                    var d = x as Dictionary<string, object>;
                    if (d != null) rows.Add(d);
                }
            return rows;
        }

        /// <summary>Remplace la liste simple « Périphériques » de la section Son et périphériques par la liste détaillée.</summary>
        public static void Merge(SpecReport r, List<SpecGroup> detailed)
        {
            if (r == null || detailed == null || detailed.Count == 0) return;
            var s = r["devices"];
            if (s == null) return;
            int at = s.Groups.FindIndex(g => g.Title == "Périphériques");
            if (at < 0) at = s.Groups.Count; else s.Groups.RemoveAt(at);
            s.Groups.InsertRange(at, detailed);
            r.PeripheralsDetailed = true;
        }
    }
}
