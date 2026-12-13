using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace MyDashboard.PcAJourApp
{
    /// <summary>
    /// Mémorise l'état d'origine de chaque réglage AVANT de le modifier, pour pouvoir tout rétablir.
    /// Une valeur d'origine n'est jamais écrasée : même après plusieurs applications, « rétablir » revient à l'état de départ.
    /// (Repris du PC à Jour 1.1 de l'ami.)
    /// </summary>
    public static class OptBackup
    {
        static Dictionary<string, string> data;
        static readonly object gate = new object();
        public static string Dir { get { return Path.Combine(AppInfo.Dir, "pcajour"); } }
        static string FilePath { get { return Path.Combine(Dir, "optimisation-sauvegarde.txt"); } }

        static void Load()
        {
            if (data != null) return;
            data = new Dictionary<string, string>();
            try
            {
                foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int t = line.IndexOf('\t');
                    if (t > 0) data[line.Substring(0, t)] = line.Substring(t + 1);
                }
            }
            catch { }
        }

        /// <summary>Relit le fichier (le processus administrateur a pu l'écrire entre-temps).</summary>
        public static void Reload() { lock (gate) data = null; }

        static void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllLines(FilePath, data.Select(kv => kv.Key + "\t" + kv.Value), Encoding.UTF8);
            }
            catch { }
        }

        public static void Remember(string key, string value) { lock (gate) { Load(); if (!data.ContainsKey(key)) { data[key] = value; Save(); } } }
        public static string Get(string key) { lock (gate) { Load(); string v; return data.TryGetValue(key, out v) ? v : null; } }
        public static void Forget(string key) { lock (gate) { Load(); if (data.Remove(key)) Save(); } }
        public static List<string> Keys(string prefix) { lock (gate) { Load(); return data.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList(); } }
    }

    /// <summary>Lecture et écriture du registre avec sauvegarde de la valeur d'origine.</summary>
    public static class RegOps
    {
        static RegistryKey Hive(bool machine) { return machine ? Registry.LocalMachine : Registry.CurrentUser; }

        public static string Id(bool machine, string path, string name) { return "reg|" + (machine ? "HKLM" : "HKCU") + "|" + path + "|" + name; }

        public static object Read(bool machine, string path, string name)
        {
            try { using (var k = Hive(machine).OpenSubKey(path)) return k == null ? null : k.GetValue(name); }
            catch { return null; }
        }

        static string Encode(bool machine, string path, string name)
        {
            using (var k = Hive(machine).OpenSubKey(path))
            {
                if (k == null) return "none";
                object v = k.GetValue(name);
                if (v == null) return "none";
                return k.GetValueKind(name) + ":" + Convert.ToString(v, CultureInfo.InvariantCulture);
            }
        }

        static string Fail(Exception e)
        {
            if (e is UnauthorizedAccessException || e is System.Security.SecurityException)
                return Shell.IsAdmin ? "Windows protège ce réglage, même en administrateur" : "droits administrateur requis";
            return e.Message;
        }

        /// <summary>Écrit une valeur après avoir mémorisé l'original. Renvoie un message d'erreur, ou null si tout va bien.</summary>
        public static string Set(bool machine, string path, string name, object value)
        {
            try
            {
                OptBackup.Remember(Id(machine, path, name), Encode(machine, path, name));
                var kind = value is int ? RegistryValueKind.DWord : RegistryValueKind.String;
                using (var k = Hive(machine).CreateSubKey(path)) k.SetValue(name, value, kind);
                return null;
            }
            catch (Exception e) { return Fail(e); }
        }

        public static string Restore(bool machine, string path, string name) { return RestoreId(Id(machine, path, name)); }

        /// <summary>Remet une valeur dans son état d'origine d'après la sauvegarde.</summary>
        public static string RestoreId(string id)
        {
            string saved = OptBackup.Get(id);
            if (saved == null) return "aucune sauvegarde de la valeur d'origine";
            try
            {
                var parts = id.Split(new[] { '|' }, 4);          // reg | HKLM | chemin | nom
                bool machine = parts[1] == "HKLM";
                string path = parts[2], name = parts[3];
                if (saved == "none")
                {
                    using (var k = Hive(machine).OpenSubKey(path, true))
                        if (k != null) k.DeleteValue(name, false);
                }
                else
                {
                    int c = saved.IndexOf(':');
                    var kind = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), saved.Substring(0, c));
                    string raw = saved.Substring(c + 1);
                    object v = kind == RegistryValueKind.DWord ? (object)int.Parse(raw, CultureInfo.InvariantCulture) : raw;
                    using (var k = Hive(machine).CreateSubKey(path)) k.SetValue(name, v, kind);
                }
                OptBackup.Forget(id);
                return null;
            }
            catch (Exception e) { return Fail(e); }
        }
    }

    public class Tweak
    {
        public string Id, Group, Title, Detail;
        public bool NeedsAdmin, NeedsReboot, Turbo;
        public Func<bool> IsApplied;
        public Func<string> Apply, Revert;      // renvoient un message d'erreur, ou null si tout va bien
        public bool Applied;                    // dernier état lu
    }

    /// <summary>Catalogue des réglages. Tous sont réversibles ; aucun ne touche aux pilotes ni aux fichiers système.</summary>
    public static class Tweaks
    {
        public const string GSys = "Allègement du système";
        public const string GNet = "Réseau";
        public const string GHw = "Matériel et graphique";

        const string Adv = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        const string HighPerf = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
        const string Ultimate = "e9a42b02-d5df-448d-aa00-03f14749eb61";
        const string IfPath = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces";
        static readonly Regex GuidRx = new Regex("[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}");

        static Tweak Reg(string id, string group, string title, string detail, bool machine, string path, string name, object on, bool admin, bool reboot, bool turbo)
        {
            return new Tweak
            {
                Id = id, Group = group, Title = title, Detail = detail, NeedsAdmin = admin, NeedsReboot = reboot, Turbo = turbo,
                IsApplied = () =>
                {
                    object v = RegOps.Read(machine, path, name);
                    return v != null && Convert.ToString(v, CultureInfo.InvariantCulture) == Convert.ToString(on, CultureInfo.InvariantCulture);
                },
                Apply = () => RegOps.Set(machine, path, name, on),
                Revert = () => RegOps.Restore(machine, path, name)
            };
        }

        const string Dsh = @"SOFTWARE\Policies\Microsoft\Dsh";
        const string WidgetsViaPolicy = "widgets_btn|par-strategie";

        /// <summary>
        /// Bouton Widgets : la valeur TaskbarDa est verrouillée par le pilote UCPD de Windows 11 récent (refusée même en administrateur).
        /// Dans ce cas on passe par la stratégie Windows des Widgets, qui retire aussi le bouton (droits administrateur).
        /// </summary>
        static Tweak WidgetsButton()
        {
            return new Tweak
            {
                Id = "widgets_btn", Group = GSys, Title = "Masquer le bouton Widgets (Windows 11)",
                Detail = "Retire le bouton de la barre des tâches. Si Windows protège ce réglage, MyDashboard passe par la stratégie Windows des Widgets (accord administrateur demandé).",
                NeedsAdmin = false, NeedsReboot = false, Turbo = true,
                IsApplied = () =>
                {
                    object a = RegOps.Read(false, Adv, "TaskbarDa"), b = RegOps.Read(true, Dsh, "AllowNewsAndInterests");
                    return (a != null && Convert.ToString(a, CultureInfo.InvariantCulture) == "0") || (b != null && Convert.ToString(b, CultureInfo.InvariantCulture) == "0");
                },
                Apply = () =>
                {
                    if (RegOps.Set(false, Adv, "TaskbarDa", 0) == null) return null;
                    OptBackup.Forget(RegOps.Id(false, Adv, "TaskbarDa"));    // rien n'a été écrit : rien à rétablir de ce côté
                    object b = RegOps.Read(true, Dsh, "AllowNewsAndInterests");
                    if (b != null && Convert.ToString(b, CultureInfo.InvariantCulture) == "0") return null;
                    string err = Shell.IsAdmin ? RegOps.Set(true, Dsh, "AllowNewsAndInterests", 0) : SilentAdmin.Elevate(new[] { "tweak=on:widgets_policy" });
                    OptBackup.Reload();     // le processus administrateur a pu y noter la valeur d'origine
                    if (err != null) return "Windows protège ce réglage, et la stratégie Windows des Widgets n'a pas pu être posée (" + err + ")";
                    OptBackup.Remember(WidgetsViaPolicy, "1");
                    return null;
                },
                Revert = () =>
                {
                    string err = null;
                    if (OptBackup.Get(RegOps.Id(false, Adv, "TaskbarDa")) != null) err = RegOps.Restore(false, Adv, "TaskbarDa");
                    if (OptBackup.Get(WidgetsViaPolicy) != null)
                    {
                        string e2 = Shell.IsAdmin ? RegOps.Restore(true, Dsh, "AllowNewsAndInterests") : SilentAdmin.Elevate(new[] { "tweak=off:widgets_policy" });
                        OptBackup.Reload();
                        if (e2 == null) OptBackup.Forget(WidgetsViaPolicy); else err = e2;
                    }
                    return err;
                }
            };
        }

        public static List<Tweak> All()
        {
            var l = new List<Tweak>();
            l.Add(Reg("vfx_transp", GSys, "Désactiver les transparences (Mica / Acrylique)",
                "Fenêtres et barre des tâches opaques : moins de travail pour la carte graphique. Visible après reconnexion à Windows.",
                false, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0, false, false, true));
            l.Add(Reg("vfx_minanim", GSys, "Désactiver les animations des fenêtres",
                "Plus d'effet à l'ouverture, la fermeture et la réduction des fenêtres. Visible après reconnexion.",
                false, @"Control Panel\Desktop\WindowMetrics", "MinAnimate", "0", false, false, true));
            l.Add(Reg("vfx_taskanim", GSys, "Désactiver les animations de la barre des tâches",
                "Visible après reconnexion à Windows.", false, Adv, "TaskbarAnimations", 0, false, false, true));
            l.Add(Reg("vfx_shadow", GSys, "Désactiver les ombres des icônes", "Visible après reconnexion à Windows.", false, Adv, "ListviewShadow", 0, false, false, true));
            l.Add(WidgetsButton());
            l.Add(Reg("widgets_policy", GSys, "Neutraliser les Widgets et l'actualité en continu",
                "Stratégie Windows : les Widgets ne se chargent plus.", true, Dsh, "AllowNewsAndInterests", 0, true, false, false));
            l.Add(Reg("feeds_policy", GSys, "Désactiver « Actualités et centres d'intérêt » (Windows 10)",
                "Retire le bloc météo / actualités de la barre des tâches.", true, @"SOFTWARE\Policies\Microsoft\Windows\Windows Feeds", "EnableFeeds", 0, true, false, false));
            l.Add(Reg("telemetry", GSys, "Réduire la télémétrie Windows au minimum",
                "Windows Famille et Pro appliquent le niveau minimal autorisé (les éditions Entreprise vont jusqu'à zéro).",
                true, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0, true, false, false));
            l.Add(Reg("adid", GSys, "Désactiver l'identifiant publicitaire", "Windows ne suit plus tes usages pour les publicités ciblées.", false,
                @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0, false, false, true));
            l.Add(Reg("suggestions", GSys, "Désactiver les suggestions et publicités du menu Démarrer", "Plus d'applications sponsorisées proposées dans Windows.", false,
                @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", 0, false, false, true));

            l.Add(new Tweak
            {
                Id = "nagle", Group = GNet, Title = "Désactiver l'algorithme de Nagle (latence réseau)",
                Detail = "Envoie les petits paquets TCP sans attendre. Utile surtout pour les jeux en TCP ; les jeux en UDP changent peu. Appliqué aux cartes réseau actives.",
                NeedsAdmin = true, NeedsReboot = true, IsApplied = NagleApplied, Apply = NagleApply, Revert = NagleRevert
            });

            l.Add(Reg("hags", GHw, "Activer la planification GPU matérielle (HAGS)",
                "Réduit la latence entre processeur et carte graphique, et sert à la génération d'images (DLSS / FSR Frame Generation). Demande une carte et un pilote compatibles.",
                true, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2, true, true, false));
            l.Add(Reg("gamemode", GHw, "Activer le Mode Jeu de Windows", "Windows donne la priorité au jeu au premier plan.", false,
                @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1, false, false, true));
            l.Add(Reg("gamedvr", GHw, "Désactiver l'enregistrement en arrière-plan (Xbox Game Bar)",
                "Arrête la capture vidéo permanente, qui coûte quelques % de performances. La Game Bar reste utilisable à la main.",
                false, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0, false, false, true));
            l.Add(new Tweak
            {
                Id = "power", Group = GHw, Title = "Plan d'alimentation hautes performances",
                Detail = "Le processeur ne descend plus en veille profonde : moins de latence de réveil, plus de consommation. Sur un portable, à réserver au branché.",
                Turbo = true, IsApplied = PowerApplied, Apply = PowerApply, Revert = PowerRevert
            });
            return l;
        }

        public static Tweak Find(string id) { return All().FirstOrDefault(t => t.Id == id); }

        // ---------- outils

        public static int RunQuiet(string file, string args, int timeoutMs)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(SysExe.Of(file), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true }))
                {
                    p.OutputDataReceived += (s, e) => { }; p.ErrorDataReceived += (s, e) => { };
                    p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return -1; }
                    return p.ExitCode;
                }
            }
            catch { return -1; }
        }

        static string Capture(string file, string args) { try { return Util.Capture(file, args, 20000) ?? ""; } catch { return ""; } }

        // ---------- plan d'alimentation

        static string ActiveScheme()
        {
            var m = GuidRx.Match(Capture("powercfg", "/getactivescheme"));
            return m.Success ? m.Value.ToLowerInvariant() : null;
        }

        static bool PowerApplied()
        {
            string cur = ActiveScheme();
            if (cur == null) return false;
            if (cur == Ultimate || cur == HighPerf) return true;
            return cur == OptBackup.Get("power|target");
        }

        static string PowerApply()
        {
            string cur = ActiveScheme();
            if (cur == null) return "plan d'alimentation illisible";
            if (cur == Ultimate || cur == HighPerf) return null;
            OptBackup.Remember("power|scheme", cur);
            string list = Capture("powercfg", "/list").ToLowerInvariant();
            string target = null;
            if (list.Contains(Ultimate)) target = Ultimate;
            else if (list.Contains(HighPerf)) target = HighPerf;
            else
            {
                // « Performances ultimes » est caché sur beaucoup de PC : on le crée, sinon « Hautes performances »
                var m = GuidRx.Match(Capture("powercfg", "-duplicatescheme " + Ultimate));
                if (!m.Success) m = GuidRx.Match(Capture("powercfg", "-duplicatescheme " + HighPerf));
                if (m.Success) target = m.Value.ToLowerInvariant();
            }
            if (target == null) return "aucun plan hautes performances disponible sur ce PC";
            OptBackup.Remember("power|target", target);
            return RunQuiet("powercfg", "/setactive " + target, 15000) == 0 ? null : "powercfg a refusé le changement";
        }

        static string PowerRevert()
        {
            string saved = OptBackup.Get("power|scheme");
            if (saved == null) return "aucune sauvegarde du plan d'origine";
            if (!GuidRx.IsMatch(saved)) return "sauvegarde illisible";
            if (RunQuiet("powercfg", "/setactive " + saved, 15000) != 0) return "powercfg a refusé le changement";
            OptBackup.Forget("power|scheme"); OptBackup.Forget("power|target");
            return null;
        }

        // ---------- Nagle

        static List<string> ActiveInterfaces()
        {
            var res = new List<string>();
            try
            {
                using (var root = Registry.LocalMachine.OpenSubKey(IfPath))
                {
                    if (root == null) return res;
                    foreach (var n in root.GetSubKeyNames())
                        using (var k = root.OpenSubKey(n))
                        {
                            if (k == null) continue;
                            string dhcp = k.GetValue("DhcpIPAddress") as string;
                            var fixedIp = k.GetValue("IPAddress") as string[];
                            bool has = (!string.IsNullOrEmpty(dhcp) && dhcp != "0.0.0.0") || (fixedIp != null && fixedIp.Any(x => !string.IsNullOrEmpty(x) && x != "0.0.0.0"));
                            if (has) res.Add(IfPath + "\\" + n);
                        }
                }
            }
            catch { }
            return res;
        }

        static bool NagleApplied()
        {
            var ifs = ActiveInterfaces();
            if (ifs.Count == 0) return false;
            foreach (var p in ifs)
            {
                object a = RegOps.Read(true, p, "TcpAckFrequency"), d = RegOps.Read(true, p, "TCPNoDelay");
                if (!(a is int && (int)a == 1 && d is int && (int)d == 1)) return false;
            }
            return true;
        }

        static string NagleApply()
        {
            var ifs = ActiveInterfaces();
            if (ifs.Count == 0) return "aucune carte réseau active";
            foreach (var p in ifs)
            {
                string err = RegOps.Set(true, p, "TcpAckFrequency", 1) ?? RegOps.Set(true, p, "TCPNoDelay", 1);
                if (err != null) return err;
            }
            return null;
        }

        static string NagleRevert()
        {
            var keys = OptBackup.Keys("reg|HKLM|" + IfPath);
            if (keys.Count == 0) return "aucune sauvegarde";
            foreach (var id in keys)
            {
                string err = RegOps.RestoreId(id);
                if (err != null) return err;
            }
            return null;
        }
    }

    // =====================================================================
    //  Applications préinstallées
    // =====================================================================

    public class BloatApp { public string Package, Title; public bool Selected; }

    /// <summary>
    /// Liste volontairement prudente : jamais Xbox, Microsoft Store, Photos, Calculatrice, Terminal ni les composants système.
    /// La désinstallation concerne ton compte (pas besoin d'administrateur) ; réinstallation possible depuis le Microsoft Store.
    /// </summary>
    public static class Bloat
    {
        static readonly string[][] Known =
        {
            new[] { "Microsoft.BingNews", "Actualités (Microsoft News)" }, new[] { "Microsoft.BingWeather", "Météo" }, new[] { "Microsoft.BingSearch", "Recherche Bing" },
            new[] { "Microsoft.GetHelp", "Obtenir de l'aide" }, new[] { "Microsoft.Getstarted", "Conseils (Tips)" },
            new[] { "Microsoft.MicrosoftSolitaireCollection", "Solitaire Collection" }, new[] { "Microsoft.MicrosoftOfficeHub", "Office (hub de promotion)" },
            new[] { "Microsoft.WindowsFeedbackHub", "Hub de commentaires" }, new[] { "Microsoft.YourPhone", "Liaison avec le téléphone" },
            new[] { "Microsoft.People", "Contacts (People)" }, new[] { "Microsoft.MixedReality.Portal", "Portail de réalité mixte" },
            new[] { "Microsoft.Microsoft3DViewer", "Visionneuse 3D" }, new[] { "Microsoft.Print3D", "Print 3D" }, new[] { "Microsoft.SkypeApp", "Skype" },
            new[] { "Microsoft.549981C3F5F10", "Cortana" }, new[] { "Microsoft.Todos", "Microsoft To Do" }, new[] { "Microsoft.PowerAutomateDesktop", "Power Automate" },
            new[] { "Microsoft.WindowsMaps", "Cartes" }, new[] { "Microsoft.Windows.DevHome", "Dev Home" }, new[] { "Clipchamp.Clipchamp", "Clipchamp" },
            new[] { "MicrosoftTeams", "Microsoft Teams (grand public)" }, new[] { "MSTeams", "Microsoft Teams (grand public)" },
            new[] { "king.com.CandyCrushSaga", "Candy Crush Saga" }, new[] { "king.com.CandyCrushSodaSaga", "Candy Crush Soda Saga" },
            new[] { "BytedancePte.Ltd.TikTok", "TikTok" }, new[] { "Facebook.Facebook", "Facebook" }, new[] { "Disney.37853FC22B2CE", "Disney+" },
            new[] { "AmazonVideo.PrimeVideo", "Prime Video" }
        };

        public static List<BloatApp> Scan()
        {
            var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string o = Util.Capture("powershell", "-NoProfile -NonInteractive -Command \"Get-AppxPackage | Select-Object -ExpandProperty Name\"", 60000) ?? "";
                foreach (var line in o.Split('\n')) { var t = line.Trim(); if (t.Length > 0) installed.Add(t); }
            }
            catch { }
            return Known.Where(k => installed.Contains(k[0])).Select(k => new BloatApp { Package = k[0], Title = k[1] }).ToList();
        }

        public static string Remove(BloatApp app)
        {
            if (!Regex.IsMatch(app.Package, @"^[\w.\-]+$")) return "nom de paquet invalide";
            int code = Tweaks.RunQuiet("powershell", "-NoProfile -NonInteractive -Command \"Get-AppxPackage -Name '" + app.Package + "' | Remove-AppxPackage\"", 180000);
            return code == 0 ? null : "échec (code " + code + ")";
        }

        public static List<BloatApp> Demo()
        {
            return new List<BloatApp>
            {
                new BloatApp { Package = "Microsoft.BingNews", Title = "Actualités (Microsoft News)", Selected = true },
                new BloatApp { Package = "Microsoft.MicrosoftSolitaireCollection", Title = "Solitaire Collection" },
                new BloatApp { Package = "Clipchamp.Clipchamp", Title = "Clipchamp", Selected = true },
                new BloatApp { Package = "king.com.CandyCrushSaga", Title = "Candy Crush Saga", Selected = true },
            };
        }
    }

    // =====================================================================
    //  Actions administrateur sans fenêtre (réglages HKLM, clé de produit)
    // =====================================================================

    /// <summary>
    /// MyDashboard.exe --pcajour-do --silencieux "tweak=on:hags" "tweak=off:nagle" "key=XXXXX-…" : fait le travail sans fenêtre,
    /// le code de sortie donne le nombre d'échecs. Seuls les identifiants du catalogue et une clé au format strict sont acceptés.
    /// </summary>
    public static class SilentAdmin
    {
        public const string Flag = "--silencieux";
        public static readonly Regex KeyRx = new Regex(@"^[A-Z0-9]{5}(-[A-Z0-9]{5}){4}$");

        public static int Run(IEnumerable<string> jobs)
        {
            int fails = 0;
            var log = new List<string>();
            foreach (var j in jobs)
            {
                int eq = j.IndexOf('=');
                if (eq < 0) continue;
                string kind = j.Substring(0, eq), val = j.Substring(eq + 1);
                string err;
                if (kind == "tweak")
                {
                    bool on = val.StartsWith("on:"), off = val.StartsWith("off:");
                    var t = (on || off) ? Tweaks.Find(val.Substring(val.IndexOf(':') + 1)) : null;
                    if (t == null) err = "réglage inconnu";
                    else err = on ? t.Apply() : t.Revert();
                }
                else if (kind == "key") err = Activation.InstallKey(val);
                else continue;
                if (err != null) { fails++; log.Add(j.Split(':')[0] + " : " + err); }
            }
            try { File.WriteAllLines(Path.Combine(OptBackup.Dir, "admin-dernier.txt"), log, Encoding.UTF8); } catch { }
            return fails;
        }

        public static string LastErrors()
        {
            try { return string.Join("\n", File.ReadAllLines(Path.Combine(OptBackup.Dir, "admin-dernier.txt"), Encoding.UTF8)); } catch { return ""; }
        }

        /// <summary>Lance le processus administrateur (Windows demande l'accord) et attend. Renvoie null si tout va bien.</summary>
        public static string Elevate(IEnumerable<string> jobs)
        {
            var args = AdminRun.Flag + " " + Flag + " " + string.Join(" ", jobs.Select(j => "\"" + j.Replace("\"", "") + "\""));
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(Updater.ExePath, args) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }))
                {
                    if (!p.WaitForExit(120000)) return "le processus administrateur ne répond pas";
                    OptBackup.Reload();
                    if (p.ExitCode == 0) return null;
                    var e = LastErrors();
                    return e.Length > 0 ? e : p.ExitCode + " échec(s)";
                }
            }
            catch (System.ComponentModel.Win32Exception) { return "accord de Windows refusé"; }
        }
    }
}
