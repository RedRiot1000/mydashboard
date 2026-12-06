using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;

namespace MyDashboard.PcAJourApp
{
    /// <summary>
    /// Une carte réseau (souvent le Wi-Fi) qui plante ou qui est en erreur : PC à Jour la répare lui-même
    /// (veille coupée, pilote réinstallé proprement, cache réseau vidé) et montre où trouver un pilote plus récent.
    /// </summary>
    public static class NetFix
    {
        public class Card
        {
            public string Name = "", Pnp, Maker = "", DriverVersion;
            public DateTime DriverDate;
            public bool Wifi;
            public int ErrorCode;
            public string HwKey;                 // VEN_xxxx&DEV_xxxx (ou VID_&PID_ en USB) : la puce exacte
            public CatalogDriver Latest;         // pilote plus récent trouvé dans le catalogue Microsoft
            public string CatalogUrl { get { return HwKey == null ? null : Catalog.SearchUrl(HwKey); } }
        }

        static string S(ManagementBaseObject o, string p) { try { var v = o[p]; return v == null ? "" : v.ToString().Trim(); } catch { return ""; } }

        public static bool LooksWifi(string name) { return Regex.IsMatch(name ?? "", @"Wi-?Fi|Wireless|WLAN|802\.11|\bAX\d{3}|\bBE\d{3}|Centrino", RegexOptions.IgnoreCase); }

        /// <summary>La carte réseau de ce nom (celui que donne le journal de Windows), avec son pilote.</summary>
        public static Card Find(string name)
        {
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, PNPDeviceID, Manufacturer FROM Win32_NetworkAdapter WHERE PNPDeviceID IS NOT NULL"))
                    foreach (ManagementObject o in s.Get())
                    {
                        var n = S(o, "Name");
                        // Windows ajoute « #2 » aux cartes en double
                        if (!n.Equals(name, StringComparison.OrdinalIgnoreCase) && !Regex.Replace(n, @"\s*#\d+$", "").Equals(Regex.Replace(name, @"\s*#\d+$", ""), StringComparison.OrdinalIgnoreCase)) continue;
                        var c = new Card { Name = n, Pnp = S(o, "PNPDeviceID"), Maker = S(o, "Manufacturer"), Wifi = LooksWifi(n) };
                        AddDriver(c);
                        AddLatest(c);
                        return c;
                    }
            }
            catch { }
            return null;
        }

        static void AddDriver(Card c)
        {
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT DriverVersion, DriverDate, Manufacturer FROM Win32_PnPSignedDriver WHERE DeviceID = '" + c.Pnp.Replace("\\", "\\\\").Replace("'", "\\'") + "'"))
                    foreach (ManagementObject o in s.Get())
                    {
                        c.DriverVersion = S(o, "DriverVersion");
                        var raw = S(o, "DriverDate");
                        if (raw.Length > 0) c.DriverDate = ManagementDateTimeConverter.ToDateTime(raw);
                        if (c.Maker == "") c.Maker = S(o, "Manufacturer");
                        break;
                    }
            }
            catch { }
        }

        /// <summary>Identifiant de la puce, puis le pilote le plus récent du catalogue Microsoft pour elle.</summary>
        static void AddLatest(Card c)
        {
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT HardwareID FROM Win32_PnPEntity WHERE DeviceID = '" + c.Pnp.Replace("\\", "\\\\").Replace("'", "\\'") + "'"))
                    foreach (ManagementObject o in s.Get())
                    {
                        var ids = o["HardwareID"] as string[];
                        if (ids != null) c.HwKey = Catalog.Key(ids);
                        break;
                    }
                if (c.HwKey == null) c.HwKey = Catalog.Key(new[] { c.Pnp });
                if (c.HwKey != null) c.Latest = Catalog.Best(c.HwKey, c.DriverVersion);
            }
            catch { }
        }

        /// <summary>Cartes réseau physiques que Windows marque en erreur (code 10, 43…).</summary>
        public static List<Card> Broken()
        {
            var l = new List<Card>();
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, PNPDeviceID, Manufacturer, ConfigManagerErrorCode, PNPClass FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0 AND ConfigManagerErrorCode <> 22"))
                    foreach (ManagementObject o in s.Get())
                    {
                        if (!S(o, "PNPClass").Equals("Net", StringComparison.OrdinalIgnoreCase)) continue;
                        var n = S(o, "Name");
                        if (Regex.IsMatch(n, "Virtual|WAN Miniport|VPN|TAP-|Hyper-V|Loopback", RegexOptions.IgnoreCase)) continue;
                        int code; int.TryParse(S(o, "ConfigManagerErrorCode"), out code);
                        var c = new Card { Name = n, Pnp = S(o, "PNPDeviceID"), Maker = S(o, "Manufacturer"), Wifi = LooksWifi(n), ErrorCode = code };
                        AddDriver(c);
                        AddLatest(c);
                        l.Add(c);
                    }
            }
            catch { }
            return l;
        }

        public static string Why(int code)
        {
            switch (code)
            {
                case 10: return "Windows n'arrive pas à la démarrer (code 10)";
                case 28: return "Elle n'a pas de pilote (code 28)";
                case 43: return "Elle s'est arrêtée après un problème (code 43)";
                case 31: return "Son pilote ne se charge pas (code 31)";
                case 45: return "Elle n'est plus détectée (code 45)";
                default: return "Windows la signale en erreur (code " + code + ")";
            }
        }

        /// <summary>Ajoute la réparation (case à cocher), le bon lien de pilote et le pas-à-pas.</summary>
        public static Item Decorate(Item it, Card c)
        {
            if (c == null) return it.Link("Gestionnaire", "devmgmt.msc");
            if (!string.IsNullOrEmpty(c.Pnp) && Valid(c.Pnp)) it.Install("fix", "net:" + c.Pnp + (c.Latest != null ? "|" + c.Latest.Id : ""), true);
            if (c.DriverVersion != null) it.Versions(c.DriverVersion, c.Latest != null ? c.Latest.Version : null);
            bool intel = (c.Maker + " " + c.Name).IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0;
            if (c.Latest != null)
            {
                it.Detail += " Pilote plus récent trouvé chez Microsoft : version " + c.Latest.Version + " du " + c.Latest.Date.ToString("dd/MM/yyyy") + " (" + c.Latest.Size + "). « Réparer » l'installe tout seul.";
                it.Link("Pilote exact", c.CatalogUrl);
            }
            else if (intel) it.Link("Pilote Intel", IntelWifi);
            else if (c.CatalogUrl != null) it.Link("Pilote exact", c.CatalogUrl);
            else it.Link("Pilotes Windows Update", "ms-settings:windowsupdate-optionalupdates");
            string card = c.Wifi ? "la carte Wi-Fi" : "la carte réseau";
            it.WithHelp(
                "1. Coche cette ligne, puis clique sur « Réparer » en haut. Windows demande l'autorisation.\n"
                + "   MyDashboard empêche Windows de mettre " + card + " en veille (la cause la plus fréquente des coupures),\n"
                + "   réinstalle son pilote proprement et vide le cache réseau. Internet coupe quelques secondes.\n\n"
                + "2. Redémarre le PC (obligatoire : Internet ne remarche bien qu'après).\n"
                + "   Si le Wi-Fi dit « Impossible de se connecter à ce réseau » : Paramètres › Réseau et Internet › Wi-Fi ›\n"
                + "   Gérer les réseaux connus › « Oublier » ta box, puis reconnecte-toi avec le mot de passe.\n\n"
                + "3. Si le problème revient, installe un pilote plus récent :\n"
                + (c.Latest != null
                    ? "   MyDashboard a trouvé le pilote exact de ta carte chez Microsoft (version " + c.Latest.Version + ") : « Réparer » l'installe tout seul.\n   « Pilote exact » ouvre sa page si tu préfères le faire à la main (bouton « Download », puis ouvre le fichier).\n"
                    : c.CatalogUrl != null && !intel
                    ? "   « Pilote exact » ouvre la liste des pilotes de ta carte chez Microsoft : prends le plus récent (bouton « Download »).\n"
                    : intel
                    ? "   « Pilote Intel » ouvre directement la page du pilote Wi-Fi d'Intel : clique sur « Télécharger », puis ouvre le fichier.\n"
                    : "   « Pilotes Windows Update » ouvre les mises à jour facultatives de Windows :\n   ouvre « Mises à jour des pilotes », coche " + card + " si elle y est, puis « Télécharger et installer ».\n   Sinon, prends le pilote sur le site du fabricant du PC ou de la carte mère.\n")
                + "\n4. Toujours pas mieux ? Une carte Wi-Fi qui plante encore avec un pilote récent est souvent abîmée :\n   une clé Wi-Fi USB ou un câble réseau dépanne en attendant.");
            return it;
        }

        public const string IntelWifi = "https://www.intel.fr/content/www/fr/fr/download/19351/windows-10-and-windows-11-wi-fi-drivers-for-intel-wireless-adapters.html";

        /// <summary>Un identifiant de périphérique Windows, rien d'autre (il part dans une ligne de commande administrateur).</summary>
        public static bool Valid(string pnp) { return Regex.IsMatch(pnp ?? "", @"^[A-Za-z0-9\\&_.\-{}#]+$"); }
    }
}
