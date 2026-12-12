using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;

namespace MyDashboard.PcAJourApp
{
    public class BtState
    {
        public string Adapter;            // null = pas de Bluetooth sur ce PC
        public bool Usb;                  // adaptateur branché en USB (clé ou carte Wi-Fi/Bluetooth reliée en USB)
        public bool ServiceRunning = true;
        public int Crashes; public DateTime LastCrash;
        public string HandsFreeOut;       // la sortie son par défaut est le mode « mains libres » d'un casque Bluetooth
        public string StereoOut;          // la sortie stéréo du même casque, si elle existe
    }

    /// Bluetooth : adaptateur qui plante, service arrêté, casque coincé en mode « mains libres ».
    public static class Bluetooth
    {
        public const int Days = 14;
        static readonly Regex HandsFree = new Regex(@"Hands-?Free|Mains[- ]libres|AG Audio", RegexOptions.IgnoreCase);

        public static bool IsHandsFree(string name) { return HandsFree.IsMatch(name ?? ""); }

        public static List<Item> Diagnose(BtState s)
        {
            var res = new List<Item>();
            if (s.HandsFreeOut != null)
                res.Add(new Item(Sections.Health, "Bluetooth : casque en mode « mains libres »", St.Tune,
                    "Le son sort sur « " + s.HandsFreeOut + " ». Dans ce mode, prévu pour les appels, le son est étouffé et en mono. Il s'enclenche dès qu'un programme utilise le micro du casque. "
                    + (s.StereoOut != null ? "Choisis la sortie « " + s.StereoOut + " »" : "Choisis la sortie stéréo du casque")
                    + " (haut-parleur en bas à droite, puis la flèche à côté du volume), et prends un autre micro que celui du casque dans Discord ou le jeu : le Bluetooth ne sait pas faire bon son et micro en même temps.")
                    .Link("Choisir la sortie", "ms-settings:sound"));

            if (s.Adapter == null) return res;
            bool bad = s.HandsFreeOut != null;
            if (!s.ServiceRunning)
            {
                bad = true;
                res.Add(new Item(Sections.Health, "Bluetooth : son service est arrêté", St.Tune,
                    "Sans lui, aucun appareil Bluetooth ne se connecte. Redémarre le PC. Si ça revient : touche Windows, tape « Services », ouvre « Service de prise en charge Bluetooth » et mets le démarrage sur Automatique.")
                    .Link("Services", "services.msc"));
            }
            if (s.Crashes >= 3)
            {
                bad = true;
                res.Add(new Item(Sections.Health, "Bluetooth : l'adaptateur plante", St.Check,
                    "« " + s.Adapter + " » a signalé une erreur " + s.Crashes + " fois en " + Days + " jours, la dernière le " + s.LastCrash.ToString("dd/MM 'à' HH'h'mm") + ". C'est ce qui fait décrocher une manette, un casque ou une souris Bluetooth. Mets son pilote à jour"
                    + (s.Usb ? ", et s'il est branché en USB, mets-le sur un port à l'avant ou au bout d'une rallonge, loin des ports USB 3 (bleus) qui brouillent le Bluetooth." : "."))
                    .Link("Gestionnaire", "devmgmt.msc"));
            }
            if (!bad)
                res.Add(new Item(Sections.Health, "Bluetooth", St.Ok, "Adaptateur : " + s.Adapter + ". Aucune erreur depuis " + Days + " jours."));
            return res;
        }

        // ---------- lecture de Windows ----------

        public static BtState Read()
        {
            var s = new BtState();
            try
            {
                using (var q = new ManagementObjectSearcher("SELECT Name, PNPDeviceID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE PNPClass='Bluetooth'"))
                    foreach (ManagementObject o in q.Get())
                    {
                        string id = (o["PNPDeviceID"] ?? "").ToString();
                        // l'adaptateur lui-même est sur USB, PCI ou ACPI ; les appareils appairés sont sous BTH…
                        if (id.StartsWith("BTH", StringComparison.OrdinalIgnoreCase) || id.StartsWith("SWD", StringComparison.OrdinalIgnoreCase)) continue;
                        if (s.Adapter == null) { s.Adapter = (o["Name"] ?? "Adaptateur Bluetooth").ToString().Trim(); s.Usb = id.StartsWith("USB", StringComparison.OrdinalIgnoreCase); }
                    }
            }
            catch { }
            if (s.Adapter != null)
            {
                try
                {
                    using (var q = new ManagementObjectSearcher("SELECT State FROM Win32_Service WHERE Name='bthserv'"))
                        foreach (ManagementObject o in q.Get()) s.ServiceRunning = (o["State"] ?? "").ToString() == "Running";
                }
                catch { }
                try
                {
                    var q = new EventLogQuery("System", PathType.LogName,
                        "*[System[(Provider[@Name='BTHUSB'] or Provider[@Name='BTHPORT'] or Provider[@Name='BthMini']) and (Level=1 or Level=2) and TimeCreated[timediff(@SystemTime) <= " + (Days * 86400000L) + "]]]");
                    using (var r = new EventLogReader(q))
                    {
                        EventRecord e;
                        while ((e = r.ReadEvent()) != null)
                        {
                            if (e.TimeCreated == null) continue;
                            s.Crashes++;
                            if (e.TimeCreated.Value > s.LastCrash) s.LastCrash = e.TimeCreated.Value;
                        }
                    }
                }
                catch { }
            }
            try
            {
                var outs = Sound.Endpoints(0).Where(o => o.Active).ToList();
                var def = outs.FirstOrDefault(o => o.Default);
                if (def != null && IsHandsFree(def.Name))
                {
                    s.HandsFreeOut = def.Name;
                    // même appareil (le texte entre parenthèses commence pareil), sortie stéréo
                    string dev = Regex.Match(def.Name, @"\(([^)]*)\)").Groups[1].Value;
                    string core = HandsFree.Replace(dev, "").Trim();
                    var st = outs.FirstOrDefault(o => !o.Default && !IsHandsFree(o.Name) && core.Length >= 3 && o.Name.IndexOf(core.Split(' ')[0], StringComparison.OrdinalIgnoreCase) >= 0);
                    if (st != null) s.StereoOut = st.Name;
                }
            }
            catch { }
            return s;
        }

        public static List<Item> Check() { return Diagnose(Read()); }

        // ---------- test sans fenêtre ----------
        public static void Test(Action<bool, string> check)
        {
            check(Diagnose(new BtState()).Count == 0, "PC sans Bluetooth : rien à dire");
            var ok = Diagnose(new BtState { Adapter = "Intel(R) Wireless Bluetooth(R)" });
            check(ok.Count == 1 && ok[0].Status == St.Ok && ok[0].Detail.Contains("Intel"), "Bluetooth normal : ligne verte avec le nom de l'adaptateur");
            var hf = Diagnose(new BtState { Adapter = "Intel(R) Wireless Bluetooth(R)", HandsFreeOut = "Casque (WH-1000XM4 Hands-Free AG Audio)", StereoOut = "Casque (WH-1000XM4 Stereo)" });
            check(hf.Count == 1 && hf[0].Status == St.Tune && hf[0].Detail.Contains("étouffé") && hf[0].Detail.Contains("WH-1000XM4 Stereo") && hf[0].Detail.Contains("autre micro"), "casque Bluetooth en mains libres : dit de choisir la sortie stéréo et un autre micro");
            check(IsHandsFree("Casque (WH-1000XM4 Hands-Free AG Audio)") && IsHandsFree("Écouteurs (Buds Mains libres)") && !IsHandsFree("Casque (WH-1000XM4 Stereo)") && !IsHandsFree("Haut-parleurs (Realtek(R) Audio)"), "le mode mains libres est reconnu au nom de la sortie");
            var cr = Diagnose(new BtState { Adapter = "Realtek Bluetooth 5.3 Adapter", Usb = true, Crashes = 5, LastCrash = new DateTime(2026, 12, 11, 20, 0, 0) });
            check(cr.Count == 1 && cr[0].Status == St.Check && cr[0].Detail.Contains("5 fois") && cr[0].Detail.Contains("USB 3"), "adaptateur USB qui plante : conseille de l'éloigner des ports USB 3");
            check(Diagnose(new BtState { Adapter = "X", Crashes = 2, LastCrash = DateTime.Now })[0].Status == St.Ok, "une ou deux erreurs isolées ne sont pas signalées");
            var svc = Diagnose(new BtState { Adapter = "X", ServiceRunning = false });
            check(svc.Count == 1 && svc[0].Title.Contains("service est arrêté"), "service Bluetooth arrêté signalé");
        }
    }
}
