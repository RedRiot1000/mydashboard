using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Win32;

namespace MyDashboard.CoffreApp
{
    /// <summary>Demande d'association d'une extension, en attente de la réponse de Scotty.</summary>
    public class PairRequest
    {
        public string Name, Code, Token, Address;
        public bool Phone;
        public DateTime At;
        public Action<bool> Answer;
    }

    /// <summary>
    /// Le coffre vit ici, hors de la page : il sert aussi l'extension du navigateur et Ctrl+Alt+L
    /// même quand la page Coffre-fort n'a jamais été ouverte.
    /// </summary>
    public static class CoffreCore
    {
        public const double MasterHours = 12;
        public static VaultFile Vault;
        public static bool Started, Still;
        public static Dispatcher Ui;
        /// <summary>Le coffre vient d'être verrouillé (la page remet son affichage à zéro).</summary>
        public static event Action Locked;
        /// <summary>Quelque chose a changé hors de la page (extension, association…) : la page se redessine.</summary>
        public static event Action Changed;
        public static Dictionary<string, List<Issue>> Issues = new Dictionary<string, List<Issue>>();
        public static Dictionary<string, int> Pwned;
        public static PairRequest Pair;
        static DispatcherTimer timer;

        public static int IssueCount { get { return Issues.Count; } }

        /// <summary>Démarrage (fil de l'interface) : coffre, verrouillages automatiques, pont du navigateur, Ctrl+Alt+L.</summary>
        public static void Start()
        {
            if (Started) return;
            Started = true;
            Ui = Dispatcher.CurrentDispatcher;
            Vault = new VaultFile(VaultFile.DefaultPath);
            Vault.Saved += AutoBackup;
            Task.Run(() => Hello.Availability());
            SystemEvents.SessionSwitch += (s, e) => { if (e.Reason == SessionSwitchReason.SessionLock && CoffreSettings.Bool("lock_on_session", true)) Ui.BeginInvoke(new Action(Lock)); };
            SystemEvents.PowerModeChanged += (s, e) => { if (e.Mode == PowerModes.Suspend && CoffreSettings.Bool("lock_on_session", true)) Ui.BeginInvoke(new Action(Lock)); };
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            timer.Tick += (s, e) =>
            {
                if (!Vault.Unlocked) return;
                int idle = CoffreSettings.Int("md_idle_minutes", 15);
                if (idle > 0 && Idle.Since().TotalMinutes >= idle) Lock();
            };
            timer.Start();
            try { ExtHost.Refresh(); } catch { }
            try { Bridge.Start(); } catch (Exception ex) { Program.LogError("coffre : pont du navigateur", ex); }
            // téléphone : même réglage que l'ancien CoffreFort (un téléphone déjà associé continue de se synchroniser)
            if (CoffreSettings.Bool("mobile_sync", false)) try { Mobile.Start(); } catch (Exception ex) { Mobile.Error = ex.Message; }
            AutoType.Apply();
        }

        public static void RaiseChanged() { var h = Changed; if (h != null) h(); }

        /// <summary>Verrouillage (PC verrouillé, veille, inactivité, bouton) : Windows Hello suffira pour rouvrir pendant 12 h.</summary>
        public static void Lock()
        {
            if (Vault == null || !Vault.Unlocked) return;
            SecureClip.Clear(false);
            bool keep = CoffreSettings.Bool("hello", true) && Hello.Available && (DateTime.Now - Vault.MasterAt).TotalHours < MasterHours;
            if (keep) Vault.Suspend(); else Vault.Lock();
            Issues = new Dictionary<string, List<Issue>>();
            if (Pair != null) { var p = Pair; Pair = null; p.Answer(false); }
            AutoType.Forget();
            Mobile.StopPairing();
            var h = Locked; if (h != null) h();
        }

        /// <summary>Juste après l'ouverture du coffre.</summary>
        public static void Opened()
        {
            Analyze();
            AutoType.ResumePending();
        }

        public static void Analyze()
        {
            Issues = Vault != null && Vault.Unlocked ? Health.Analyze(Vault.Entries, Pwned) : new Dictionary<string, List<Issue>>();
        }

        public static double LastBackup()
        {
            var v = CoffreSettings.Raw("last_backup");
            double x;
            return v != null && double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out x) ? x : 0;
        }

        public static void AutoBackup()
        {
            var dir = CoffreSettings.Str("backup_dir");
            if (Still || dir.Length == 0 || Vault == null || !Vault.Exists) return;
            var path = Vault.FilePath;
            Task.Run(() => CloudBackup.Run(path, dir)).ContinueWith(t => Ui.BeginInvoke(new Action(() =>
            {
                if (t.IsFaulted) { Toast("Sauvegarde cloud impossible : " + t.Exception.InnerException.Message); return; }
                CoffreSettings.Set("last_backup", VaultFile.Now());
            })));
        }

        public static void Toast(string s) { if (!Still && Shell.Current != null) Shell.Current.Toast(s, ""); }

        /// <summary>Montre MyDashboard sur la page du coffre.</summary>
        public static void Show()
        {
            if (Still || Shell.Current == null) return;
            Shell.Current.BringToFront();
            Shell.Current.Navigate("coffre");
        }

        // =============================================================== extension du navigateur

        public static string TokenHash(string token)
        {
            using (var s = SHA256.Create()) return BitConverter.ToString(s.ComputeHash(Encoding.UTF8.GetBytes(token))).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>Code à 6 chiffres affiché des deux côtés (même calcul que l'extension).</summary>
        public static string PairingCode(string token)
        {
            long n = Convert.ToInt64(TokenHash(token).Substring(0, 8), 16) % 1000000;
            return (n / 1000).ToString("000") + " " + (n % 1000).ToString("000");
        }

        public static bool IsPaired(object token)
        {
            var t = token as string;
            if (t == null || Vault == null || !Vault.Unlocked) return false;
            var h = TokenHash(t);
            return Vault.Paired.OfType<Dictionary<string, object>>().Any(p => p.ContainsKey("hash") && Convert.ToString(p["hash"]) == h);
        }

        // Pages d'autres extensions connues : on ne peut pas les remplir, mais on propose de copier.
        static readonly Dictionary<string, string[][]> KnownExtensions = new Dictionary<string, string[][]>
        {
            { "bigefpfhnfcobdlfbedofhhaibnlghod", new[] { new[] { "MEGA" }, new[] { "mega.nz", "mega.io", "mega.co.nz" }, new[] { "mega" } } },
        };

        /// <summary>Page en http sur un vrai site d'internet (pas la box, pas localhost, pas une adresse du réseau local).</summary>
        public static bool InsecurePage(string url, string host)
        {
            if (url == null || !url.TrimStart().StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return false;
            host = (host ?? "").ToLowerInvariant();
            if (host == "localhost" || !host.Contains(".") || host.EndsWith(".local") || host.EndsWith(".lan") || host.EndsWith(".home") || host.EndsWith(".localhost")) return false;
            System.Net.IPAddress ip;
            if (System.Net.IPAddress.TryParse(host, out ip))
            {
                var b = ip.GetAddressBytes();
                if (b.Length == 4 && (b[0] == 10 || b[0] == 127 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 169 && b[1] == 254))) return false;
            }
            return true;
        }

        static string PageHost(object url)
        {
            var u = url as string;
            Uri x;
            if (u == null || !Uri.TryCreate(u, UriKind.Absolute, out x) || (x.Scheme != "http" && x.Scheme != "https")) return null;
            var h = x.Host.ToLowerInvariant();
            if (h.StartsWith("www.")) h = h.Substring(4);
            return h.Length > 0 ? h : null;
        }

        static string[][] ExtensionPage(object url)
        {
            var u = url as string;
            Uri x;
            if (u == null || !Uri.TryCreate(u, UriKind.Absolute, out x) || (x.Scheme != "chrome-extension" && x.Scheme != "extension")) return null;
            string[][] s;
            return KnownExtensions.TryGetValue(x.Host.ToLowerInvariant(), out s) ? s : null;
        }

        static bool MatchesService(Entry e, string[][] service)
        {
            if (service[1].Any(h => Importer.Matches(e, h))) return true;
            var site = e.Site.ToLowerInvariant();
            return service[2].Any(w => Regex.IsMatch(site, @"\b" + Regex.Escape(w) + @"\b"));
        }

        static string Str(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; }

        static Dictionary<string, object> Err(string e) { return new Dictionary<string, object> { { "error", e } }; }
        static Dictionary<string, object> Ok() { return new Dictionary<string, object> { { "ok", true } }; }

        /// <summary>Une demande de l'extension (fil de l'interface). Renvoie la réponse, ou null si elle viendra plus tard par respond.</summary>
        public static Dictionary<string, object> Handle(Dictionary<string, object> req, Action<Dictionary<string, object>> respond)
        {
            var kind = Str(req, "type");
            if (kind == "focus") { Show(); return Ok(); }
            if (kind == "status")
            {
                var r = Ok();
                r["unlocked"] = Vault.Unlocked;
                r["paired"] = Vault.Unlocked && IsPaired(req.ContainsKey("token") ? req["token"] : null);
                var ver = ExtHost.ExtensionVersion();
                if (ver != null) { r["extension_version"] = ver; r["extension_dir"] = ExtHost.ExtensionDir; }
                return r;
            }
            if (!Vault.Unlocked) { Show(); return Err("locked"); }
            if (kind == "pair") return PairRequestFrom(req, respond);
            if (!IsPaired(req.ContainsKey("token") ? req["token"] : null)) return Err("not_paired");

            object url; req.TryGetValue("url", out url);
            var service = ExtensionPage(url);
            string host; bool fillable; List<Entry> matches;
            if (service != null) { host = service[1][0]; fillable = false; matches = Vault.Entries.Where(e => MatchesService(e, service)).ToList(); }
            else
            {
                host = PageHost(url); fillable = true;
                if (host == null) return Err("bad_url");
                matches = Vault.Entries.Where(e => Importer.Matches(e, host)).ToList();
            }
            var id = Str(req, "id");
            if (kind == "list")
            {
                var r = Ok();
                r["host"] = host; r["fillable"] = fillable; r["service"] = service != null ? service[0][0] : null;
                r["entries"] = matches.Select(e => new Dictionary<string, object> { { "id", e.Id }, { "site", e.Site }, { "username", e.Username }, { "email", e.Email } }).ToList();
                return r;
            }
            if (kind == "copy")
            {
                var e = matches.FirstOrDefault(x => x.Id == id);
                var field = Str(req, "field");
                var value = e == null ? "" : field == "username" ? e.Username : field == "email" ? e.Email : field == "password" ? e.Password : "";
                if (value.Length == 0) return Err("no_match");
                SecureClip.Copy(value);
                Toast((field == "password" ? "Mot de passe" : field == "email" ? "E-mail" : "Identifiant") + " de " + e.Site + " copié · effacé dans " + SecureClip.Seconds + " s");
                var r = Ok(); r["seconds"] = SecureClip.Seconds; return r;
            }
            if (!fillable && (kind == "fill" || kind == "create")) return Err("not_fillable");
            if (kind == "fill")
            {
                var e = matches.FirstOrDefault(x => x.Id == id);
                if (e == null) return Err("no_match");
                // page non chiffrée d'un site enregistré en https : sur un Wi-Fi public, n'importe qui peut servir
                // une fausse page sous le vrai nom du site. Le mot de passe se copie encore à la main.
                if (InsecurePage(url as string, host) && !(e.Url ?? "").Trim().StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return Err("insecure_page");
                Toast("Identifiants « " + e.Site + " » envoyés au navigateur (" + host + ")");
                var r = Ok();
                r["host"] = host; r["username"] = e.Username; r["email"] = e.Email; r["password"] = e.Password;
                return r;
            }
            if (kind == "create")
            {
                var username = Str(req, "username"); if (username.Length > 200) username = username.Substring(0, 200);
                var email = Str(req, "email"); if (email.Length > 200) email = email.Substring(0, 200);
                int length;
                if (!int.TryParse(Str(req, "length"), out length)) length = 24;
                length = Math.Min(Math.Max(length, 12), 64);
                var o = Gen.Defaults(); o["length"] = length;
                var pw = Gen.Make(o);
                Vault.Add(host, username, pw, "https://" + host, "", email);
                Analyze();
                Toast("Nouveau compte enregistré depuis le navigateur : " + host);
                RaiseChanged();
                var r = Ok();
                r["host"] = host; r["username"] = username; r["email"] = email; r["password"] = pw;
                return r;
            }
            return Err("unknown");
        }

        static Dictionary<string, object> PairRequestFrom(Dictionary<string, object> req, Action<Dictionary<string, object>> respond)
        {
            var token = req.ContainsKey("token") ? req["token"] as string : null;
            if (token == null || token.Length < 32) return Err("bad_token");
            if (IsPaired(token)) return Ok();
            if (Pair != null && (DateTime.Now - Pair.At).TotalSeconds < 170) return Err("busy");
            var name = Str(req, "name"); if (name.Length == 0) name = "Navigateur"; if (name.Length > 60) name = name.Substring(0, 60);
            var p = new PairRequest { Name = name, Token = token, Code = PairingCode(token), At = DateTime.Now };
            bool done = false;
            p.Answer = ok =>
            {
                if (done) return;
                done = true;
                if (Pair == p) Pair = null;
                if (ok && Vault.Unlocked)
                {
                    try
                    {
                        Vault.Sync();
                        Vault.Paired.Add(new Dictionary<string, object> { { "hash", TokenHash(token) }, { "name", name }, { "date", VaultFile.Now() } });
                        Vault.Save();
                        Toast("Extension associée : " + name);
                    }
                    catch (Exception ex) { Toast("Association pas enregistrée : " + ex.Message); ok = false; }
                }
                respond(ok ? Ok() : Err("denied"));
                RaiseChanged();
            };
            Pair = p;
            // sans réponse, l'extension abandonne au bout de 3 min : on retire la demande un peu avant
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(170) };
            t.Tick += (s, e) => { t.Stop(); p.Answer(false); };
            t.Start();
            Show();
            if (Shell.Current != null) Shell.Current.Notify("Coffre-fort", "L'extension de « " + name + " » demande l'accès : vérifie le code", "coffre");
            RaiseChanged();
            return null;
        }

        /// <summary>Un téléphone demande l'association (fil du réseau) : carte dans la page, réponse de Scotty attendue.</summary>
        public static bool AskPhone(Mobile.PairInfo info, int seconds)
        {
            if (Ui == null) return false;
            var done = new System.Threading.ManualResetEvent(false);
            bool result = false;
            PairRequest p = null;
            Ui.Invoke(new Action(() =>
            {
                if (Vault == null || !Vault.Unlocked || Pair != null) { done.Set(); return; }
                var req = new PairRequest { Name = info.Name, Code = info.Code, Address = info.Address, Phone = true, At = DateTime.Now };
                bool answered = false;
                req.Answer = ok =>
                {
                    if (answered) return;
                    answered = true;
                    if (Pair == req) Pair = null;
                    if (ok && Vault.Unlocked)
                    {
                        try { Mobile.StorePhone(info.Id, info.Name, info.Secret); Toast("Téléphone associé : " + info.Name); }
                        catch (Exception ex) { Toast("Association pas enregistrée : " + ex.Message); ok = false; }
                    }
                    else ok = false;
                    result = ok;
                    done.Set();
                    RaiseChanged();
                };
                p = req; Pair = req;
                Show();
                if (Shell.Current != null) Shell.Current.Notify("Coffre-fort", "« " + info.Name + " » demande à recevoir ton coffre : vérifie le code", "coffre");
                RaiseChanged();
            }));
            if (!done.WaitOne(seconds * 1000))
            {
                Ui.Invoke(new Action(() => { if (p != null) p.Answer(false); }));
                done.WaitOne(2000);
            }
            return result;
        }

        public static void Revoke(Dictionary<string, object> paired)
        {
            Vault.Sync();
            var h = Convert.ToString(paired["hash"]);
            Vault.Paired.RemoveAll(x => { var d = x as Dictionary<string, object>; return d != null && d.ContainsKey("hash") && Convert.ToString(d["hash"]) == h; });
            Vault.Save();
        }
    }

    /// <summary>
    /// Le branchement de l'extension : le navigateur lance « l'hôte natif » déclaré dans le registre (HKCU) sous le nom com.coffrefort.host.
    /// Brancher = déclarer MyDashboard à la place de l'ancien CoffreFort (on peut revenir en arrière).
    /// </summary>
    public static class ExtHost
    {
        public const string HostName = "com.coffrefort.host";
        public const string ExtensionId = "khinidfhnhpkompglcldhfhcnfbbafbb";
        static readonly string[] RegPaths =
        {
            @"Software\Google\Chrome\NativeMessagingHosts",            // Chrome (lu aussi par Opera / Opera GX)
            @"Software\BraveSoftware\Brave-Browser\NativeMessagingHosts",
            @"Software\Opera Software\NativeMessagingHosts",
            @"Software\Microsoft\Edge\NativeMessagingHosts",
            @"Software\Chromium\NativeMessagingHosts",
        };
        /// <summary>Les tests le déplacent pour ne jamais toucher au vrai dossier.</summary>
        public static string Folder = Path.Combine(AppInfo.Dir, "Coffre");
        public static string ManifestPath { get { return Path.Combine(Folder, HostName + ".json"); } }
        public static string LauncherPath { get { return Path.Combine(Folder, "hote-navigateur.bat"); } }
        public static string ExtensionDir { get { return Path.Combine(Folder, "extension"); } }
        public static string OldManifest { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "CoffreFort", "native", HostName + ".json"); } }
        public static bool TestNoRegistry;

        public static string ExePath { get { return Assembly.GetExecutingAssembly().Location; } }

        static string Registered(string path)
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(path + "\\" + HostName)) return k == null ? null : k.GetValue("") as string; } catch { return null; }
        }

        /// <summary>"mine" (MyDashboard), "coffrefort" (l'ancienne appli), "none" (rien).</summary>
        public static string State()
        {
            var vals = RegPaths.Select(Registered).Where(v => !string.IsNullOrEmpty(v)).ToList();
            if (vals.Count == 0) return "none";
            if (vals.Any(v => string.Equals(v, ManifestPath, StringComparison.OrdinalIgnoreCase))) return "mine";
            return "coffrefort";
        }

        public static bool CanGoBack { get { return File.Exists(OldManifest); } }

        /// <summary>Écrit le lanceur et le manifeste (le chemin de MyDashboard a pu changer).</summary>
        public static void WriteFiles()
        {
            Directory.CreateDirectory(Folder);
            // Le navigateur lance l'hôte par cmd.exe : un .bat fait attendre cmd jusqu'à la réponse de MyDashboard.
            File.WriteAllText(LauncherPath, "@echo off\r\n\"" + ExePath + "\" %*\r\n", Encoding.Default);
            var manifest = "{\r\n  \"name\": \"" + HostName + "\",\r\n  \"description\": \"MyDashboard - Coffre-fort\",\r\n  \"path\": " + JsonStr(LauncherPath)
                + ",\r\n  \"type\": \"stdio\",\r\n  \"allowed_origins\": [\r\n    \"chrome-extension://" + ExtensionId + "/\"\r\n  ]\r\n}";
            File.WriteAllText(ManifestPath, manifest, new UTF8Encoding(false));
            ExtractExtension();
        }

        static string JsonStr(string s) { return new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(s); }

        public static void Install()
        {
            WriteFiles();
            if (TestNoRegistry) return;
            foreach (var p in RegPaths) using (var k = Registry.CurrentUser.CreateSubKey(p + "\\" + HostName)) k.SetValue("", ManifestPath);
        }

        /// <summary>Rend l'extension à l'ancien CoffreFort.</summary>
        public static void GiveBack()
        {
            if (!CanGoBack) throw new VaultError("L'ancien CoffreFort n'est plus installé.");
            foreach (var p in RegPaths) using (var k = Registry.CurrentUser.CreateSubKey(p + "\\" + HostName)) k.SetValue("", OldManifest);
        }

        /// <summary>Au démarrage : si l'extension est branchée ici, remet les fichiers à jour.</summary>
        public static void Refresh() { if (State() == "mine") WriteFiles(); else ExtractExtension(); }

        /// <summary>Recopie l'extension rangée dans l'exe vers ExtensionDir (si sa version a changé).</summary>
        public static void ExtractExtension()
        {
            var asm = Assembly.GetExecutingAssembly();
            const string prefix = "MyDashboard.coffre-ext/";
            var names = asm.GetManifestResourceNames().Where(n => n.StartsWith(prefix)).ToList();
            if (names.Count == 0) return;
            string want;
            using (var s = asm.GetManifestResourceStream(prefix + "manifest.json")) using (var r = new StreamReader(s, Encoding.UTF8)) want = VersionOf(r.ReadToEnd());
            if (want != null && want == ExtensionVersion()) return;
            foreach (var n in names)
            {
                var dest = Path.Combine(ExtensionDir, n.Substring(prefix.Length).Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                using (var s = asm.GetManifestResourceStream(n)) using (var f = File.Create(dest)) s.CopyTo(f);
            }
        }

        static string VersionOf(string manifest)
        {
            var m = Regex.Match(manifest ?? "", "\"version\"\\s*:\\s*\"([^\"]+)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>Version de l'extension que MyDashboard tient à jour (null s'il n'y en a pas).</summary>
        public static string ExtensionVersion()
        {
            try { var f = Path.Combine(ExtensionDir, "manifest.json"); return File.Exists(f) ? VersionOf(File.ReadAllText(f, Encoding.UTF8)) : null; } catch { return null; }
        }
    }
}
