using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace MyDashboard.RustDiagApp
{
    public enum CheckTone { Good, Info, Warn, Bad }

    public class CheckItem
    {
        public bool Net;            // partie « Connexion » (sinon « PC »)
        public CheckTone Tone;
        public string Title, Detail;
        public CheckItem(bool net, CheckTone tone, string title, string detail) { Net = net; Tone = tone; Title = title; Detail = detail; }
    }

    public class CheckResult
    {
        public DateTime When;
        public List<CheckItem> Items = new List<CheckItem>();
        public bool Cancelled;

        public CheckTone Worst(bool net)
        {
            var l = Items.Where(i => i.Net == net).ToList();
            return l.Count == 0 ? CheckTone.Good : l.Max(i => i.Tone);
        }

        /// <summary>Une phrase de bilan pour le haut de la carte.</summary>
        public string Summary
        {
            get
            {
                var pc = Worst(false); var net = Worst(true);
                if (pc <= CheckTone.Info && net <= CheckTone.Info) return "Rien d'anormal en ce moment, côté PC comme côté connexion.";
                if (pc == CheckTone.Bad && net == CheckTone.Bad) return "Il y a des choses à corriger des deux côtés : le PC et la connexion.";
                if (pc == CheckTone.Bad) return "C'est le PC qui peut faire laguer (saccades d'image).";
                if (net == CheckTone.Bad) return "C'est la connexion qui peut faire laguer (téléportations, retours en arrière).";
                return "Rien de grave, mais quelques points à surveiller.";
            }
        }
    }

    /// <summary>
    /// « Vérifier maintenant » : un bilan d'une vingtaine de secondes, en lecture seule (rien n'est modifié).
    /// PC : processeur, mémoire, disques, programmes gourmands, températures, mode d'alimentation.
    /// Connexion : câble ou Wi-Fi, ping box et Internet (pertes, gigue), programmes qui utilisent Internet.
    /// </summary>
    public static class QuickCheck
    {
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        static IEnumerable<ManagementBaseObject> Wmi(string query)
        {
            using (var q = new ManagementObjectSearcher(query))
            using (var r = q.Get())
                return r.Cast<ManagementBaseObject>().ToList();
        }

        public static CheckResult Run(Action<string> progress, Func<bool> cancelled)
        {
            var res = new CheckResult { When = DateTime.Now };
            Action<string> say = t => { if (progress != null) progress(t); };
            Func<bool> stop = () => cancelled != null && cancelled();

            // les pings tournent pendant qu'on regarde le PC (20 s en tout, 2 par seconde)
            say("Mesure de la connexion et du PC…");
            PcAJourApp.NetLink link = null;
            try { link = PcAJourApp.NetCheck.Current(); } catch { }
            PcAJourApp.PingStats box = null, inet = null;
            var tBox = link == null || link.Gateway == null ? null : Task.Run(() => PcAJourApp.NetCheck.PingMany(link.Gateway, 30, 500, stop, null));
            var tNet = Task.Run(() => PcAJourApp.NetCheck.PingMany(PcAJourApp.NetCheck.Internet, 30, 500, stop, null));

            // les capteurs de température (Mon PC) se réveillent en quelques secondes : on les prévient tout de suite
            bool sensors = false;
            try { sensors = MonPcApp.Sensors.IsActive(); if (sensors) MonPcApp.Sensors.Ping(); } catch { }

            // le jeu en cours (s'il y en a un) ne compte pas comme « programme en fond »
            string game = null, gameLabel = null;
            try
            {
                var w = CaptureApp.GameWatch.Find(CaptureApp.CapSettings.Get());
                if (w != null) { game = w.Exe; gameLabel = CaptureApp.Screens.Pretty(w.Exe); }
                else
                {
                    int fp; string fl;
                    if (MonPcApp.TempRecorder.FullscreenApp(out fl, out fp)) using (var gp = Process.GetProcessById(fp)) { game = gp.ProcessName; gameLabel = fl; }
                }
            }
            catch { }
            if (game != null) res.Items.Add(new CheckItem(false, CheckTone.Info, "Jeu en cours : " + gameLabel, "Il n'est pas compté parmi les programmes qui tournent en fond."));

            // ---- processus : deux relevés à 4 s d'écart
            List<SystemeApp.ProcRow> procs = null;
            try
            {
                SystemeApp.TaskSampler.Sample();
                for (int i = 0; i < 8 && !stop(); i++) Thread.Sleep(500);
                procs = SystemeApp.TaskSampler.Sample();
                if (game != null) procs = procs.Where(x => !string.Equals(x.Name, game, StringComparison.OrdinalIgnoreCase)).ToList();
            }
            catch { }
            if (stop()) { res.Cancelled = true; return res; }

            say("Regarde le processeur, la mémoire et les disques…");
            CheckCpu(res, procs);
            CheckRam(res, procs);
            CheckDisks(res, procs);
            CheckTemps(res, sensors, game != null, stop);
            CheckPower(res);
            CheckBackground(res);
            if (stop()) { res.Cancelled = true; return res; }

            say("Termine les pings…");
            try { if (tBox != null) box = tBox.Result; } catch { }
            try { inet = tNet.Result; } catch { }
            if (stop()) { res.Cancelled = true; return res; }
            CheckLink(res, link);
            CheckPings(res, link, box, inet);
            CheckBandwidth(res);
            return res;
        }

        static string Pct(double v) { return v.ToString("0", Fr) + " %"; }

        static string Names(IEnumerable<SystemeApp.ProcRow> rows, Func<SystemeApp.ProcRow, string> figure)
        {
            return string.Join(", ", rows.Select(r => r.Label + " (" + figure(r) + ")"));
        }

        // ================================================================ PC

        static void CheckCpu(CheckResult res, List<SystemeApp.ProcRow> procs)
        {
            double total = -1;
            try { total = Convert.ToDouble(Wmi("SELECT PercentProcessorTime FROM Win32_PerfFormattedData_PerfOS_Processor WHERE Name='_Total'").First()["PercentProcessorTime"]); } catch { }
            if (procs != null)
            {
                double sum = procs.Where(p => p.Name != "Idle").Sum(p => p.Cpu);
                if (total < 0 || sum > total) total = Math.Min(100, sum);
            }
            var hogs = procs == null ? new List<SystemeApp.ProcRow>() : procs.Where(p => !p.Protected && p.Cpu >= 8).OrderByDescending(p => p.Cpu).Take(3).ToList();
            if (total < 0) return;
            if (total >= 85)
                res.Items.Add(new CheckItem(false, CheckTone.Bad, "Le processeur est presque à fond (" + Pct(total) + ")",
                    hogs.Count > 0 ? "Ce qui le prend le plus : " + Names(hogs, r => Pct(r.Cpu)) + ". Ferme-les avant de jouer (Système › Programmes)."
                                   : "Il n'a plus de marge : le jeu va manquer de processeur."));
            else if (hogs.Count > 0 && hogs[0].Cpu >= 15)
                res.Items.Add(new CheckItem(false, CheckTone.Warn, "Des programmes occupent le processeur en fond",
                    Names(hogs, r => Pct(r.Cpu)) + ". Ça peut prendre des images au jeu : ferme-les, ou active le Mode jeu (Système)."));
            else
                res.Items.Add(new CheckItem(false, CheckTone.Good, "Processeur libre (" + Pct(total) + ")", "Rien ne l'occupe vraiment en dehors du jeu."));
        }

        static void CheckRam(CheckResult res, List<SystemeApp.ProcRow> procs)
        {
            double freeMo = -1, totalMo = -1;
            try { freeMo = Convert.ToDouble(Wmi("SELECT AvailableMBytes FROM Win32_PerfFormattedData_PerfOS_Memory").First()["AvailableMBytes"]); } catch { }
            try { totalMo = Convert.ToDouble(Wmi("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem").First()["TotalPhysicalMemory"]) / 1048576.0; } catch { }
            if (freeMo < 0 || totalMo <= 0) return;
            var big = procs == null ? new List<SystemeApp.ProcRow>() : procs.Where(p => !p.Protected).OrderByDescending(p => p.Ram).Take(3).ToList();
            string who = big.Count == 0 ? "" : " Les plus gros : " + Names(big, r => SystemeApp.TaskSampler.Size(r.Ram)) + ".";
            string figs = (freeMo / 1024).ToString("0.0", Fr) + " Go libres sur " + (totalMo / 1024).ToString("0", Fr) + " Go";
            if (freeMo < 2048 || freeMo / totalMo < 0.12)
                res.Items.Add(new CheckItem(false, CheckTone.Bad, "La mémoire est presque pleine (" + figs + ")",
                    "Le jeu devra attendre le disque : saccades garanties." + who));
            else if (freeMo < 4096)
                res.Items.Add(new CheckItem(false, CheckTone.Warn, "Peu de mémoire libre (" + figs + ")",
                    "Un gros jeu en demande souvent 8 Go ou plus." + who));
            else
                res.Items.Add(new CheckItem(false, CheckTone.Good, "Mémoire suffisante (" + figs + ")", "De quoi faire tourner le jeu sans passer par le disque."));
        }

        static void CheckDisks(CheckResult res, List<SystemeApp.ProcRow> procs)
        {
            var busy = new List<string>();
            try
            {
                foreach (var d in Wmi("SELECT Name, PercentIdleTime FROM Win32_PerfFormattedData_PerfDisk_PhysicalDisk WHERE Name <> '_Total'"))
                {
                    double idle = Convert.ToDouble(d["PercentIdleTime"]);
                    if (idle < 25) busy.Add(Convert.ToString(d["Name"]).Trim() + " à " + Pct(100 - idle));
                }
            }
            catch { }
            var hogs = procs == null ? new List<SystemeApp.ProcRow>() : procs.Where(p => p.Disk >= 5 * 1048576).OrderByDescending(p => p.Disk).Take(3).ToList();
            if (busy.Count > 0)
                res.Items.Add(new CheckItem(false, CheckTone.Bad, "Un disque travaille à fond (" + string.Join(", ", busy) + ")",
                    (hogs.Count > 0 ? "Qui l'occupe : " + Names(hogs, r => SystemeApp.TaskSampler.Rate(r.Disk)) + ". " : "")
                    + "Un téléchargement (Steam, Windows Update) ou une analyse antivirus fait ramer les chargements du jeu."));
            else if (hogs.Count > 0 && hogs[0].Disk >= 30 * 1048576)
                res.Items.Add(new CheckItem(false, CheckTone.Warn, "Le disque est sollicité", "Qui l'occupe : " + Names(hogs, r => SystemeApp.TaskSampler.Rate(r.Disk)) + "."));
            else
                res.Items.Add(new CheckItem(false, CheckTone.Good, "Disques calmes", "Aucun disque n'est occupé en ce moment."));
        }

        static void CheckTemps(CheckResult res, bool active, bool inGame, Func<bool> stop)
        {
            if (!active)
            {
                res.Items.Add(new CheckItem(false, CheckTone.Info, "Températures non mesurées",
                    "Active les capteurs dans Mon PC pour que MyDashboard voie aussi la chaleur du processeur (un processeur trop chaud ralentit tout seul)."));
                return;
            }
            MonPcApp.SensorSnapshot snap = null;
            try
            {
                for (int i = 0; i < 24 && snap == null && !stop(); i++)
                {
                    if (i % 4 == 0) MonPcApp.Sensors.Ping();
                    snap = MonPcApp.Sensors.Latest();
                    if (snap == null) Thread.Sleep(500);
                }
            }
            catch { }
            if (snap == null) return;
            var v = MonPcApp.TempRecorder.Extract(snap);
            double cpu, gpu;
            v.TryGetValue("cpu.temp", out cpu); v.TryGetValue("gpu.temp", out gpu);
            var parts = new List<string>();
            if (cpu > 0) parts.Add("processeur " + cpu.ToString("0", Fr) + " °C");
            if (gpu > 0) parts.Add("carte graphique " + gpu.ToString("0", Fr) + " °C");
            if (parts.Count == 0) return;
            string figs = string.Join(", ", parts);
            if (inGame)
            {
                // en pleine partie : vers 95 °C le processeur se bride, vers 87 °C la carte graphique
                if (cpu >= 95 || gpu >= 87)
                    res.Items.Add(new CheckItem(false, CheckTone.Bad, "Trop chaud en jeu (" + figs + ")",
                        "À cette température, " + (cpu >= 95 ? "le processeur" : "la carte graphique") + " baisse sa vitesse pour ne pas griller : ça fait des saccades. Dépoussière les ventilateurs, vérifie qu'ils tournent (Mon PC) et que le boîtier respire."));
                else if (cpu >= 88 || gpu >= 80)
                    res.Items.Add(new CheckItem(false, CheckTone.Warn, "Ça chauffe en jeu (" + figs + ")", "Encore sous la limite, mais sans beaucoup de marge. Le Suivi en jeu de Mon PC montre l'évolution sur toute une partie."));
                else
                    res.Items.Add(new CheckItem(false, CheckTone.Good, "Températures correctes en jeu (" + figs + ")", "Pas de chaleur qui pourrait faire ralentir le PC."));
                return;
            }
            // au repos : un processeur déjà chaud n'aura aucune marge en jeu
            if (cpu >= 85 || gpu >= 80)
                res.Items.Add(new CheckItem(false, CheckTone.Bad, "Ça chauffe déjà sans jeu (" + figs + ")",
                    "En jeu il va dépasser sa limite et ralentir. Dépoussière les ventilateurs, vérifie qu'ils tournent (Mon PC) et que le boîtier respire."));
            else if (cpu >= 70 || gpu >= 70)
                res.Items.Add(new CheckItem(false, CheckTone.Warn, "Températures un peu hautes (" + figs + ")",
                    "Regarde le Suivi en jeu de Mon PC pendant une partie : au-delà de 95 °C, le processeur ralentit."));
            else
                res.Items.Add(new CheckItem(false, CheckTone.Good, "Températures normales (" + figs + ")", "Pas de chaleur qui pourrait faire ralentir le PC."));
        }

        static void CheckPower(CheckResult res)
        {
            try
            {
                var ps = System.Windows.Forms.SystemInformation.PowerStatus;
                if (ps.BatteryChargeStatus != System.Windows.Forms.BatteryChargeStatus.NoSystemBattery && ps.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline)
                    res.Items.Add(new CheckItem(false, CheckTone.Bad, "Le PC portable est sur batterie",
                        "Sur batterie, la carte graphique et le processeur sont bridés. Branche le chargeur pour jouer."));
            }
            catch { }
            string scheme = null;
            try
            {
                var psi = new ProcessStartInfo("powercfg", "/getactivescheme") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                    StandardOutputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage) };
                using (var p = Process.Start(psi))
                {
                    var read = p.StandardOutput.ReadToEndAsync();
                    if (p.WaitForExit(8000)) scheme = read.Result;
                }
            }
            catch { }
            if (scheme == null) return;
            string low = scheme.ToLowerInvariant();
            if (low.Contains("a1841308-3541-4fab-bc81-f71556f20b4a"))
                res.Items.Add(new CheckItem(false, CheckTone.Bad, "Windows est en mode économie d'énergie",
                    "Le processeur est volontairement ralenti. Passe en « Performances élevées » (PC à Jour › Optimisation, ou Paramètres › Alimentation)."));
            else
            {
                int a = scheme.IndexOf('('), b = scheme.LastIndexOf(')');
                string name = a >= 0 && b > a ? scheme.Substring(a + 1, b - a - 1) : "inconnu";
                res.Items.Add(new CheckItem(false, CheckTone.Good, "Mode d'alimentation : " + name, "Le processeur peut monter à pleine vitesse."));
            }
        }

        /// <summary>Choses connues pour voler des images ou de la connexion en jeu.</summary>
        static void CheckBackground(CheckResult res)
        {
            var found = new List<string>();
            Func<string, bool> running = n => { var l = Process.GetProcessesByName(n); foreach (var p in l) p.Dispose(); return l.Length > 0; };
            if (running("wallpaper64") || running("wallpaper32")) found.Add("Wallpaper Engine (fond d'écran animé)");
            if (running("obs64") || running("obs32")) found.Add("OBS (enregistrement ou stream)");
            if (running("MoUsoCoreWorker") || running("TiWorker")) found.Add("Windows Update qui installe quelque chose");
            if (found.Count > 0)
                res.Items.Add(new CheckItem(false, CheckTone.Warn, "Tourne en fond : " + string.Join(", ", found),
                    "Chacun prend un peu de carte graphique, de processeur ou de disque. Ferme ce qui ne sert pas pendant la partie."));
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\GameBar"))
                {
                    object v = k == null ? null : k.GetValue("AutoGameModeEnabled");
                    if (v != null && Convert.ToInt32(v) == 0)
                        res.Items.Add(new CheckItem(false, CheckTone.Info, "Le mode Jeu de Windows est désactivé",
                            "Activé, il évite que Windows Update et les tâches de fond se lancent pendant une partie (Paramètres › Jeux › Mode Jeu)."));
                }
            }
            catch { }
        }

        // ================================================================ connexion

        static void CheckLink(CheckResult res, PcAJourApp.NetLink l)
        {
            if (l == null)
            {
                res.Items.Add(new CheckItem(true, CheckTone.Bad, "Pas de connexion réseau trouvée", "Aucune carte réseau n'est reliée à une box."));
                return;
            }
            if (l.Wifi)
            {
                string sig = l.Signal >= 0 ? " (signal " + l.Signal + " %" + (string.IsNullOrEmpty(l.Band) ? "" : ", " + l.Band) + ")" : "";
                if (l.Signal >= 0 && l.Signal < 60)
                    res.Items.Add(new CheckItem(true, CheckTone.Bad, "Wi-Fi faible" + sig,
                        "Un signal faible donne des pertes et des pics de ping. Rapproche-toi de la box, passe en 5 GHz, ou mieux : un câble."));
                else
                    res.Items.Add(new CheckItem(true, CheckTone.Warn, "Tu joues en Wi-Fi" + sig,
                        "Même avec un bon signal, le Wi-Fi a des petits trous (micro-ondes, voisins, téléphone). Pour jouer, le câble Ethernet est bien plus stable."));
            }
            else if (l.Speed > 0 && l.Speed < 100000000)
                res.Items.Add(new CheckItem(true, CheckTone.Warn, "Câble branché à " + (l.Speed / 1000000) + " Mbit/s seulement",
                    "La carte devrait être à 1 Gbit/s : câble abîmé ou trop vieux (catégorie 5), ou prise mal enfoncée. Change le câble."));
            else
                res.Items.Add(new CheckItem(true, CheckTone.Good, "Câble Ethernet" + (l.Speed > 0 ? " à " + (l.Speed >= 1000000000 ? (l.Speed / 1000000000.0).ToString("0.#", Fr) + " Gbit/s" : (l.Speed / 1000000) + " Mbit/s") : ""), "La liaison la plus stable pour jouer."));
            if (l.OtherUp > 0)
                res.Items.Add(new CheckItem(true, CheckTone.Info, "Une autre carte réseau est aussi branchée",
                    "Câble et Wi-Fi en même temps : Windows peut passer de l'un à l'autre. Coupe le Wi-Fi si tu es en câble."));
            if (l.RxPackets > 100000 && l.RxErrors * 1000.0 / l.RxPackets > 1)
                res.Items.Add(new CheckItem(true, CheckTone.Warn, "La carte réseau reçoit des paquets abîmés",
                    l.RxErrors + " erreurs sur " + l.RxPackets.ToString("N0", Fr) + " paquets : câble, prise ou pilote de la carte réseau (PC à Jour peut le réparer)."));
        }

        static void CheckPings(CheckResult res, PcAJourApp.NetLink link, PcAJourApp.PingStats box, PcAJourApp.PingStats inet)
        {
            bool boxBad = false;
            if (box != null && box.Sent > 0)
            {
                string f = "moyenne " + Ms(box.Avg) + ", pire " + Ms(box.Max) + ", " + box.Lost + " perdu" + (box.Lost > 1 ? "s" : "") + " sur " + box.Sent;
                if (box.Lost > 0 || box.Max >= 60 || box.Avg >= 10)
                {
                    boxBad = true;
                    res.Items.Add(new CheckItem(true, CheckTone.Bad, "La liaison avec ta box n'est pas propre (" + f + ")",
                        "Entre ton PC et ta box, ça devrait être 1 à 2 ms sans aucune perte. Le problème est chez toi : " + (link != null && link.Wifi ? "le Wi-Fi." : "câble, prise de la box ou carte réseau.")));
                }
                else
                    res.Items.Add(new CheckItem(true, CheckTone.Good, "Liaison PC ↔ box parfaite (" + f + ")", "Rien à reprocher entre ton PC et ta box."));
            }
            if (inet != null && inet.Sent > 0)
            {
                string f = "moyenne " + Ms(inet.Avg) + ", pire " + Ms(inet.Max) + ", gigue " + Ms(inet.Jitter) + ", " + inet.Lost + " perdu" + (inet.Lost > 1 ? "s" : "") + " sur " + inet.Sent;
                string where = boxBad ? " Ça vient d'abord de la liaison avec la box (au-dessus)." : " La box répond bien : c'est la ligne ou ton fournisseur. Si ça dure, redémarre la box, puis appelle ton fournisseur.";
                if (inet.Lost == inet.Sent)
                    res.Items.Add(new CheckItem(true, CheckTone.Bad, "Internet ne répond pas", "Aucun ping n'est revenu de " + inet.Host + "." + where));
                else if (inet.Lost > 0 || inet.Jitter >= 15 || inet.Max >= 150)
                    res.Items.Add(new CheckItem(true, CheckTone.Bad, "Connexion Internet instable (" + f + ")",
                        "Des pings perdus ou qui varient beaucoup donnent des téléportations et des retours en arrière en jeu." + where));
                else if (inet.Avg >= 50)
                    res.Items.Add(new CheckItem(true, CheckTone.Warn, "Ping Internet élevé (" + f + ")",
                        "Stable mais lent : sans doute une connexion 4G/5G, satellite ou ADSL. Choisis des serveurs de jeu proches."));
                else
                    res.Items.Add(new CheckItem(true, CheckTone.Good, "Connexion Internet stable (" + f + ")", "Le ping vers Internet est bas et régulier."));
            }
        }

        static string Ms(double v) { return v < 0 ? "—" : v.ToString("0", Fr) + " ms"; }

        static void CheckBandwidth(CheckResult res)
        {
            var snap = TraficApp.Traffic.Running ? TraficApp.Traffic.Latest : null;
            if (snap == null || snap.Procs == null || !string.IsNullOrEmpty(snap.Error))
            {
                res.Items.Add(new CheckItem(true, CheckTone.Info, "Qui utilise Internet : pas mesuré",
                    "Allume Trafic réseau pour voir si un programme (Steam, Windows Update, un cloud) prend ta connexion pendant que tu joues."));
                return;
            }
            var hogs = snap.Procs.GroupBy(p => p.Label).Select(g => new KeyValuePair<string, double>(g.Key, g.Sum(p => p.Down + p.Up)))
                .Where(p => p.Value >= 500 * 1024).OrderByDescending(p => p.Value).Take(3).ToList();
            if (hogs.Count > 0)
                res.Items.Add(new CheckItem(true, hogs[0].Value >= 2 * 1048576 ? CheckTone.Bad : CheckTone.Warn, "Des programmes utilisent ta connexion",
                    string.Join(", ", hogs.Select(h => h.Key + " (" + SystemeApp.TaskSampler.Rate(h.Value) + ")")) + ". Un téléchargement remplit la ligne et fait monter le ping en jeu : mets-le en pause pendant la partie."));
            else
                res.Items.Add(new CheckItem(true, CheckTone.Good, "Personne ne prend ta connexion", "Aucun programme ne télécharge ou n'envoie beaucoup en ce moment."));
        }
    }
}
