using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;

namespace MyDashboard.PcAJourApp
{
    /// Un périphérique que Windows signale en erreur, ou qui a mal démarré.
    public class BadDevice
    {
        public string Name, Class, Id;
        public int Code;          // code du Gestionnaire de périphériques (0 = pas en erreur)
        public int StartFails;    // « problème de démarrage » notés par Windows ces 14 derniers jours
        public DateTime LastFail;
        public bool Usb { get { return (Id ?? "").StartsWith("USB\\", StringComparison.OrdinalIgnoreCase) || (Id ?? "").StartsWith("HID\\", StringComparison.OrdinalIgnoreCase); } }
    }

    /// Périphériques : ce qui est en erreur, en clair, et quoi faire.
    public static class Devices
    {
        public const string UsbFix = "usb:nosuspend";
        public const int Days = 14;

        /// Le genre d'appareil, en mots simples, d'après sa classe Windows.
        public static string Kind(string cls)
        {
            switch ((cls ?? "").ToLowerInvariant())
            {
                case "keyboard": return "clavier";
                case "mouse": return "souris";
                case "hidclass": return "appareil USB (souris, clavier, manette…)";
                case "usb": return "port ou appareil USB";
                case "bluetooth": return "Bluetooth";
                case "camera": case "image": return "webcam ou scanner";
                case "printer": case "printqueue": return "imprimante";
                case "monitor": return "écran";
                case "media": case "audioendpoint": return "son";
                case "display": return "carte graphique";
                case "biometric": return "lecteur d'empreinte";
                case "diskdrive": case "scsiadapter": case "hdc": return "disque";
                case "net": return "réseau";
                case "system": return "composant de la carte mère";
                case "": return "appareil sans pilote";
                default: return "périphérique";
            }
        }

        public static string Why(int code)
        {
            switch (code)
            {
                case 1: case 18: return "son pilote est mal installé (code " + code + ")";
                case 10: return "Windows n'arrive pas à le démarrer (code 10)";
                case 12: return "il est en conflit avec un autre appareil (code 12)";
                case 14: return "il attend un redémarrage du PC (code 14)";
                case 28: return "il n'a pas de pilote (code 28)";
                case 31: case 39: return "son pilote ne se charge pas (code " + code + ")";
                case 43: return "il s'est arrêté après un problème (code 43)";
                case 45: return "il n'est plus détecté (code 45)";
                default: return "Windows le signale en erreur (code " + code + ")";
            }
        }

        public static string Advice(BadDevice d)
        {
            switch (d.Code)
            {
                case 14: return "Redémarre le PC.";
                case 28: return "Installe son pilote : Windows Update › Mises à jour facultatives, sinon le site du fabricant.";
                case 43:
                case 10:
                case 45:
                    return d.Usb
                        ? "Débranche-le et rebranche-le sur un autre port, directement sur le PC (sans rallonge ni multiprise USB). Si ça revient : Gestionnaire de périphériques, clic droit dessus › Désinstaller l'appareil, puis rebranche-le. S'il fait pareil sur un autre PC, c'est l'appareil ou son câble."
                        : "Gestionnaire de périphériques, clic droit dessus › Désinstaller l'appareil, puis redémarre : Windows le réinstalle. Si ça revient, installe le pilote du fabricant.";
                default: return "Gestionnaire de périphériques, clic droit dessus › Désinstaller l'appareil, puis redémarre : Windows le réinstalle. Si ça revient, installe le pilote du fabricant.";
            }
        }

        /// usbSuspend : true = Windows peut couper les ports USB, false = non, null = illisible sur ce PC.
        public static List<Item> Diagnose(List<BadDevice> devs, bool? usbSuspend, bool otherErrors)
        {
            var res = new List<Item>();
            var errors = devs.Where(d => d.Code != 0).OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            foreach (var d in errors.Take(8))
            {
                var it = new Item(Sections.Drivers, "En erreur : " + d.Name, St.Tune,
                    "Ce " + Kind(d.Class) + " ne marche pas : " + Why(d.Code) + ". " + Advice(d)
                    + (d.StartFails > 0 ? " Il a aussi mal démarré " + d.StartFails + " fois en " + Days + " jours." : ""));
                if (d.Code == 28) it.Link("Pilotes Windows Update", "ms-settings:windowsupdate-optionalupdates"); else it.Link("Gestionnaire", "devmgmt.msc");
                res.Add(it);
            }
            if (errors.Count > 8)
                res.Add(new Item(Sections.Drivers, (errors.Count - 8) + " autre(s) périphérique(s) en erreur", St.Tune, string.Join(", ", errors.Skip(8).Take(6).Select(d => d.Name))).Link("Gestionnaire", "devmgmt.msc"));

            // pas en erreur maintenant, mais Windows a noté des démarrages ratés : appareil qui décroche
            var flaky = devs.Where(d => d.Code == 0 && d.StartFails >= 2).OrderByDescending(d => d.StartFails).Take(5).ToList();
            foreach (var d in flaky)
                res.Add(new Item(Sections.Drivers, "Démarre mal : " + d.Name, St.Check,
                    "Ce " + Kind(d.Class) + " marche en ce moment, mais Windows a noté " + d.StartFails + " démarrages ratés en " + Days + " jours, le dernier le " + d.LastFail.ToString("dd/MM 'à' HH'h'mm") + ". "
                    + (d.Usb ? "S'il décroche par moments : change de port (directement sur le PC, plutôt à l'arrière), change de câble" + (usbSuspend == true ? ", et coche la ligne « Ports USB » ci-dessous." : ".") : "S'il décroche par moments, mets son pilote à jour."))
                    .Link("Gestionnaire", "devmgmt.msc"));

            bool usbTrouble = errors.Any(d => d.Usb) || flaky.Any(d => d.Usb);
            if (usbSuspend == true)
                res.Add(new Item(Sections.Drivers, "Ports USB : Windows peut les mettre en veille", usbTrouble ? St.Tune : St.Info,
                    (usbTrouble ? "Un appareil USB a des problèmes ci-dessus : c'est une cause fréquente. " : "Rien à faire si tout marche. Si une souris, un casque ou une manette USB décroche par moments, c'est une cause fréquente. ")
                    + "Coche cette ligne et clique sur « Réparer » : MyDashboard empêche Windows de couper l'alimentation des ports USB. Ça se remet dans les options d'alimentation.")
                    .Install("fix", UsbFix, usbTrouble));

            if (errors.Count == 0 && flaky.Count == 0 && !otherErrors)
                res.Add(new Item(Sections.Drivers, "Périphériques", St.Ok, "Aucun périphérique en erreur."));
            return res;
        }

        // ---------- lecture de Windows ----------

        public static List<BadDevice> Read(ICollection<string> skipNames)
        {
            var byId = new Dictionary<string, BadDevice>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, PNPClass, PNPDeviceID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0 AND ConfigManagerErrorCode <> 22"))
                    foreach (ManagementObject o in s.Get())
                    {
                        string name = (o["Name"] ?? "Périphérique inconnu").ToString().Trim();
                        if (skipNames != null && skipNames.Contains(name)) continue;
                        string id = (o["PNPDeviceID"] ?? "").ToString();
                        byId[id] = new BadDevice { Name = name, Class = (o["PNPClass"] ?? "").ToString(), Id = id, Code = Convert.ToInt32(o["ConfigManagerErrorCode"]) };
                    }
            }
            catch { }

            // « L'appareil … a eu un problème de démarrage » (411), par appareil
            var fails = new Dictionary<string, List<DateTime>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var q = new EventLogQuery("Microsoft-Windows-Kernel-PnP/Configuration", PathType.LogName, "*[System[EventID=411 and TimeCreated[timediff(@SystemTime) <= " + (Days * 86400000L) + "]]]");
                using (var r = new EventLogReader(q))
                {
                    EventRecord e;
                    while ((e = r.ReadEvent()) != null)
                    {
                        if (e.TimeCreated == null || e.Properties.Count == 0) continue;
                        string id = Convert.ToString(e.Properties[0].Value);
                        if (string.IsNullOrEmpty(id)) continue;
                        List<DateTime> l;
                        if (!fails.TryGetValue(id, out l)) fails[id] = l = new List<DateTime>();
                        l.Add(e.TimeCreated.Value);
                    }
                }
            }
            catch { }
            foreach (var kv in fails)
            {
                BadDevice d;
                if (!byId.TryGetValue(kv.Key, out d))
                {
                    d = new BadDevice { Id = kv.Key, Name = null };
                    try
                    {
                        using (var s = new ManagementObjectSearcher("SELECT Name, PNPClass FROM Win32_PnPEntity WHERE PNPDeviceID='" + kv.Key.Replace("\\", "\\\\").Replace("'", "") + "'"))
                            foreach (ManagementObject o in s.Get()) { d.Name = (o["Name"] ?? "").ToString().Trim(); d.Class = (o["PNPClass"] ?? "").ToString(); }
                    }
                    catch { }
                    if (string.IsNullOrEmpty(d.Name)) continue;   // appareil qui n'est plus branché : on ne peut pas le nommer
                    if (skipNames != null && skipNames.Contains(d.Name)) continue;
                    byId[kv.Key] = d;
                }
                d.StartFails = kv.Value.Count; d.LastFail = kv.Value.Max();
            }
            return byId.Values.ToList();
        }

        /// Mise en veille sélective des ports USB : null si Windows ne montre pas ce réglage sur ce PC.
        public static bool? ReadUsbSuspend()
        {
            try
            {
                var m = Regex.Matches(Util.Capture("powercfg", "/query SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226", 8000) ?? "", "0x[0-9a-fA-F]{8}");
                if (m.Count < 2) return null;
                return Convert.ToInt32(m[m.Count - 2].Value, 16) != 0;
            }
            catch { return null; }
        }

        public static List<Item> Check(ICollection<string> skipNames, bool otherErrors)
        {
            return Diagnose(Read(skipNames), ReadUsbSuspend(), otherErrors);
        }

        // ---------- test sans fenêtre ----------
        public static void Test(Action<bool, string> check)
        {
            Func<List<Item>, string, Item> find = (l, t) => l.FirstOrDefault(i => i.Title.Contains(t));
            var ok = Diagnose(new List<BadDevice>(), null, false);
            check(ok.Count == 1 && ok[0].Status == St.Ok, "aucun périphérique en erreur : une ligne verte");
            check(Diagnose(new List<BadDevice>(), null, true).Count == 0, "pas de ligne verte quand une carte réseau est déjà signalée");

            var usb = new BadDevice { Name = "Périphérique USB inconnu (échec de demande de descripteur)", Class = "USB", Id = @"USB\VID_0000&PID_0002\5&1", Code = 43 };
            var cam = new BadDevice { Name = "HD Webcam C270", Class = "Camera", Id = @"USB\VID_046D&PID_0825\1", Code = 28 };
            var chip = new BadDevice { Name = "Contrôleur SM Bus", Class = "", Id = @"PCI\VEN_1022&DEV_790B\3", Code = 28 };
            var l1 = Diagnose(new List<BadDevice> { usb, cam, chip }, true, false);
            var u = find(l1, "USB inconnu");
            check(u != null && u.Status == St.Tune && u.Detail.Contains("port ou appareil USB") && u.Detail.Contains("code 43") && u.Detail.Contains("autre port") && u.LinkUrl == "devmgmt.msc", "appareil USB arrêté : dit de changer de port");
            check(find(l1, "Webcam").Detail.Contains("webcam") && find(l1, "Webcam").Detail.Contains("pas de pilote") && find(l1, "Webcam").LinkUrl.Contains("windowsupdate") && find(l1, "SM Bus").Detail.Contains("appareil sans pilote"), "appareil sans pilote : renvoie vers les pilotes de Windows Update");
            var p = find(l1, "Ports USB");
            check(p != null && p.Status == St.Tune && p.Kind == "fix" && p.Payload == UsbFix && p.Selected && !l1.Any(i => i.Status == St.Ok), "appareil USB en erreur : la veille des ports USB devient une réparation cochée");

            var info = find(Diagnose(new List<BadDevice>(), true, false), "Ports USB");
            check(info != null && info.Status == St.Info && !info.Selected, "sans problème USB : la veille des ports reste une simple information, pas cochée");
            check(find(Diagnose(new List<BadDevice>(), false, false), "Ports USB") == null, "veille des ports déjà coupée : rien à dire");

            var flaky = new BadDevice { Name = "Arctis Nova 3P Wireless", Class = "HIDClass", Id = @"USB\VID_1038&PID_12B4\8", StartFails = 4, LastFail = new DateTime(2026, 12, 11, 21, 5, 0) };
            var once = new BadDevice { Name = "Clavier", Class = "Keyboard", Id = @"HID\X", StartFails = 1, LastFail = DateTime.Now };
            var l2 = Diagnose(new List<BadDevice> { flaky, once }, true, false);
            check(find(l2, "Démarre mal : Arctis") != null && find(l2, "Démarre mal : Arctis").Status == St.Check && find(l2, "Démarre mal : Arctis").Detail.Contains("4 démarrages ratés") && find(l2, "Clavier") == null && find(l2, "Ports USB").Selected, "appareil qui démarre mal plusieurs fois : signalé, un seul raté ignoré");

            var many = Enumerable.Range(1, 11).Select(i => new BadDevice { Name = "Appareil " + i.ToString("00"), Class = "System", Id = "PCI\\" + i, Code = 28 }).ToList();
            var l3 = Diagnose(many, null, false);
            check(l3.Count == 9 && l3[8].Title.StartsWith("3 autre(s)"), "plus de huit appareils en erreur : les suivants sont regroupés");
            check(Kind("Mouse") == "souris" && Kind("PrintQueue") == "imprimante" && Kind("Bluetooth") == "Bluetooth" && Kind("Zzz") == "périphérique", "le genre d'appareil est dit en mots simples");
        }
    }
}
