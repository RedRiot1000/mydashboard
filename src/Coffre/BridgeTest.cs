using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MyDashboard.CoffreApp
{
    /// <summary>
    /// --coffre-pont-test rapport dossier : l'extension du navigateur de bout en bout, sans navigateur ni registre.
    /// Un coffre de TEST dans « dossier », un tube à part (jamais celui de MyDashboard ouvert), et l'hôte lancé
    /// exactement comme le fait le navigateur : cmd.exe /d /c hote-navigateur.bat chrome-extension://…/
    /// </summary>
    public static class BridgeTest
    {
        public static void Run(string outFile, string dir)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            Action<string, Action> step = (what, a) => { try { a(); } catch (Exception ex) { ko++; sb.AppendLine("ÉCHEC " + what + " : " + ex.GetType().Name + " " + ex.Message); } };
            var sw = Stopwatch.StartNew();
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            VaultFile.DataDir = Path.Combine(dir, "donnees");          // JAMAIS le vrai %LOCALAPPDATA%\CoffreFort
            ExtHost.Folder = Path.Combine(dir, "hote");                 // jamais le vrai dossier de MyDashboard
            ExtHost.TestNoRegistry = true;                              // jamais le registre
            Environment.SetEnvironmentVariable(Bridge.TestPipeVar, "mydashboard-coffre-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            CoffreCore.Still = true;                                    // ni bulles ni fenêtre
            Directory.CreateDirectory(VaultFile.DataDir);

            var token = "jeton-de-test-" + Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
            var v = new VaultFile(VaultFile.DefaultPath);
            Entry steam = null, mega = null;
            step("coffre de test", () =>
            {
                v.Create("MotDePasseTest1!");
                steam = v.Add("Steam", "scotty", "S3cret!", "https://store.steampowered.com");
                v.Add("Banque", "moi", "B4nque!", "https://www.mabanque.fr");
                mega = v.Add("MEGA", "moi@mail.fr", "M3ga!", "https://mega.nz");
                CoffreCore.Vault = v;
                check(v.Unlocked && v.Entries.Count == 3, "Coffre de test créé et ouvert");
            });

            // Le coffre répond sur le fil du test (en vrai : fil de l'interface)
            Bridge.Handler = (req, respond) =>
            {
                Dictionary<string, object> r;
                try { r = CoffreCore.Handle(req, respond); } catch (Exception ex) { r = new Dictionary<string, object> { { "error", "internal" }, { "message", ex.Message } }; }
                if (r != null) respond(r);
            };

            Func<Dictionary<string, object>, Dictionary<string, object>> ask = Bridge.Ask;
            Func<object[], Dictionary<string, object>> msg = kv => { var d = new Dictionary<string, object>(); for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return d; };
            Func<Dictionary<string, object>, string, string> S = (d, k) => d != null && d.ContainsKey(k) && d[k] != null ? Convert.ToString(d[k]) : "";

            step("hôte : fichiers", () =>
            {
                ExtHost.Install();
                check(File.Exists(ExtHost.LauncherPath) && File.ReadAllText(ExtHost.LauncherPath).Contains(ExtHost.ExePath), "Lanceur .bat écrit (chemin de MyDashboard)");
                var man = File.ReadAllText(ExtHost.ManifestPath);
                check(man.Contains("\"com.coffrefort.host\"") && man.Contains("chrome-extension://" + ExtHost.ExtensionId + "/") && man.Contains("hote-navigateur.bat"), "Manifeste de l'hôte : nom, origine autorisée, lanceur");
                check(ExtHost.ExtensionVersion() == "2.0.0" && File.Exists(Path.Combine(ExtHost.ExtensionDir, "popup.html")), "Extension sortie de l'exe (version 2.0.0)");
            });

            step("pas ouvert", () =>
            {
                var r = ask(msg(new object[] { "type", "status" }));
                check(S(r, "error") == "not_running", "MyDashboard fermé : « not_running »");
            });

            Bridge.Start();
            Thread.Sleep(300);

            step("statut", () =>
            {
                var r = ask(msg(new object[] { "type", "status", "token", token }));
                check(r.ContainsKey("ok") && (bool)r["unlocked"] && !(bool)r["paired"] && S(r, "extension_version") == "2.0.0", "Statut : ouvert, pas encore associé, version de l'extension");
                var r2 = ask(msg(new object[] { "type", "list", "token", token, "url", "https://store.steampowered.com/login" }));
                check(S(r2, "error") == "not_paired", "Extension pas associée : rien n'est donné");
            });

            step("association", () =>
            {
                var t = Task.Run(() => ask(msg(new object[] { "type", "pair", "token", token, "name", "Brave" })));
                var until = DateTime.Now.AddSeconds(10);
                while (CoffreCore.Pair == null && DateTime.Now < until) Thread.Sleep(50);
                var p = CoffreCore.Pair;
                check(p != null && p.Name == "Brave" && p.Code == CoffreCore.PairingCode(token) && p.Code.Length == 7, "Demande d'association reçue avec le code à 6 chiffres");
                var busy = ask(msg(new object[] { "type", "pair", "token", "autre-jeton-" + new string('x', 40), "name", "Intrus" }));
                check(S(busy, "error") == "busy", "Une seconde demande pendant la première : refusée");
                if (p != null) p.Answer(true);
                check(t.Wait(10000) && t.Result.ContainsKey("ok"), "Autorisée : l'extension reçoit « ok »");
                check(CoffreCore.IsPaired(token) && v.Paired.Count == 1, "Empreinte du jeton enregistrée dans le coffre");
                var v2 = new VaultFile(VaultFile.DefaultPath); v2.Unlock("MotDePasseTest1!");
                check(v2.Paired.OfType<Dictionary<string, object>>().Any(x => Convert.ToString(x["hash"]) == CoffreCore.TokenHash(token)) && !File.ReadAllText(VaultFile.DefaultPath).Contains(token), "Association relue depuis le fichier (le jeton lui-même n'y est pas)");
            });

            step("refus", () =>
            {
                var tok2 = "jeton-refuse-" + new string('y', 40);
                var t = Task.Run(() => ask(msg(new object[] { "type", "pair", "token", tok2, "name", "Chrome" })));
                var until = DateTime.Now.AddSeconds(10);
                while (CoffreCore.Pair == null && DateTime.Now < until) Thread.Sleep(50);
                if (CoffreCore.Pair != null) CoffreCore.Pair.Answer(false);
                check(t.Wait(10000) && S(t.Result, "error") == "denied" && !CoffreCore.IsPaired(tok2), "Refusée : « denied », rien d'enregistré");
            });

            step("liste et remplissage", () =>
            {
                var r = ask(msg(new object[] { "type", "list", "token", token, "url", "https://store.steampowered.com/login/?x=1" }));
                var list = r.ContainsKey("entries") ? ((System.Collections.IEnumerable)r["entries"]).Cast<Dictionary<string, object>>().ToList() : new List<Dictionary<string, object>>();
                check(list.Count == 1 && S(list[0], "username") == "scotty" && !list[0].ContainsKey("password") && S(r, "host") == "store.steampowered.com", "Liste pour store.steampowered.com : Steam seul, sans mot de passe");
                var f = ask(msg(new object[] { "type", "fill", "token", token, "url", "https://store.steampowered.com/login", "id", steam.Id }));
                check(S(f, "password") == "S3cret!" && S(f, "username") == "scotty", "Remplir : identifiant et mot de passe du bon compte");
                var wrong = ask(msg(new object[] { "type", "fill", "token", token, "url", "https://steampowered.com.arnaque.ru/login", "id", steam.Id }));
                check(S(wrong, "error") == "no_match" && !wrong.ContainsKey("password"), "Site piège (steampowered.com.arnaque.ru) : rien");
                var bad = ask(msg(new object[] { "type", "list", "token", token, "url", "file:///C:/x.html" }));
                check(S(bad, "error") == "bad_url", "Adresse non web : « bad_url »");
                var none = ask(msg(new object[] { "type", "copy", "token", token, "url", "https://store.steampowered.com", "id", "inconnu", "field", "password" }));
                check(S(none, "error") == "no_match", "Copier un compte inconnu : « no_match » (presse-papiers pas touché)");
            });

            step("page MEGA", () =>
            {
                var url = "chrome-extension://bigefpfhnfcobdlfbedofhhaibnlghod/mega/secure.html";
                var r = ask(msg(new object[] { "type", "list", "token", token, "url", url }));
                var list = r.ContainsKey("entries") ? ((System.Collections.IEnumerable)r["entries"]).Cast<Dictionary<string, object>>().ToList() : new List<Dictionary<string, object>>();
                check(list.Count == 1 && S(list[0], "id") == mega.Id && r["fillable"] is bool && !(bool)r["fillable"], "Page de l'extension MEGA : compte MEGA proposé en copie seulement");
                var f = ask(msg(new object[] { "type", "fill", "token", token, "url", url, "id", mega.Id }));
                check(S(f, "error") == "not_fillable", "… et jamais rempli (« not_fillable »)");
            });

            step("création", () =>
            {
                var r = ask(msg(new object[] { "type", "create", "token", token, "url", "https://www.nouveau-site.fr/inscription", "username", "scotty", "length", 3 }));
                var pw = S(r, "password");
                check(pw.Length == 12 && S(r, "host") == "nouveau-site.fr", "Créer : mot de passe généré (longueur ramenée à 12 au moins)");
                var v2 = new VaultFile(VaultFile.DefaultPath); v2.Unlock("MotDePasseTest1!");
                check(v2.Entries.Any(e => e.Site == "nouveau-site.fr" && e.Password == pw && e.Url == "https://nouveau-site.fr"), "Nouveau compte enregistré dans le coffre");
            });

            step("hôte lancé comme par le navigateur", () =>
            {
                var r = HostCall(ExtHost.LauncherPath, "chrome-extension://" + ExtHost.ExtensionId + "/", msg(new object[] { "type", "list", "token", token, "url", "https://store.steampowered.com/" }));
                check(r != null && r.ContainsKey("entries") && ((System.Collections.IEnumerable)r["entries"]).Cast<object>().Count() == 1, "cmd → hote-navigateur.bat → MyDashboard.exe → tube → coffre → réponse (liste)");
                var r2 = HostCall(ExtHost.LauncherPath, "chrome-extension://" + ExtHost.ExtensionId + "/", msg(new object[] { "type", "fill", "token", token, "url", "https://store.steampowered.com/", "id", steam.Id }));
                check(r2 != null && S(r2, "password") == "S3cret!", "Remplir par l'hôte : bon mot de passe");
                var r3 = HostCall(ExtHost.LauncherPath, "chrome-extension://abcdefghijklmnopabcdefghijklmnop/", msg(new object[] { "type", "status" }));
                check(r3 == null, "Autre extension (origine inconnue) : l'hôte ne répond pas");
            });

            step("programme étranger", () =>
            {
                // PowerShell se connecte au tube et envoie une demande : MyDashboard doit raccrocher sans répondre
                var json = "{\"type\":\"status\"}";
                var ps = "$c = New-Object System.IO.Pipes.NamedPipeClientStream('.', '" + Bridge.PipeName + "', [System.IO.Pipes.PipeDirection]::InOut); "
                    + "$c.Connect(3000); $b = [Text.Encoding]::UTF8.GetBytes('" + json + "'); $c.Write([BitConverter]::GetBytes($b.Length), 0, 4); $c.Write($b, 0, $b.Length); $c.Flush(); "
                    + "$buf = New-Object byte[] 4; $n = $c.Read($buf, 0, 4); Write-Output (\"LU=\" + $n)";
                var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -Command \"" + ps.Replace("\"", "\\\"") + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                using (var p = Process.Start(psi))
                {
                    var o = p.StandardOutput.ReadToEnd(); p.WaitForExit(20000);
                    check(o.Contains("LU=0"), "Un autre programme que MyDashboard sur le tube : raccroché sans réponse (" + o.Trim().Replace("\r", " ").Replace("\n", " ") + ")");
                }
            });

            step("verrouillé", () =>
            {
                v.Lock();
                var r = ask(msg(new object[] { "type", "list", "token", token, "url", "https://store.steampowered.com/" }));
                check(S(r, "error") == "locked", "Coffre verrouillé : « locked », rien d'autre");
                var st = ask(msg(new object[] { "type", "status", "token", token }));
                check(st.ContainsKey("ok") && !(bool)st["unlocked"] && !(bool)st["paired"], "Statut verrouillé : ni ouvert ni associé");
            });

            step("révocation", () =>
            {
                v.Unlock("MotDePasseTest1!");
                CoffreCore.Revoke(v.Paired.OfType<Dictionary<string, object>>().First());
                var r = ask(msg(new object[] { "type", "list", "token", token, "url", "https://store.steampowered.com/" }));
                check(S(r, "error") == "not_paired" && v.Paired.Count == 0, "Accès retiré : l'extension n'a plus rien");
            });

            step("applis Windows", () =>
            {
                var t = new AutoType.Target { Exe = "steamwebhelper.exe", Title = "Connexion à Steam" };
                var g = AutoType.Guesses(t);
                check(g.Count == 1 && g[0].Id == steam.Id, "Ctrl+Alt+L dans Steam : le compte Steam est deviné");
                AutoType.Link(steam.Id, "steamwebhelper.exe", true);
                var e = v.Entries.First(x => x.Id == steam.Id);
                check(AutoType.Apps(e).Contains("steamwebhelper.exe"), "Associer le compte à l'appli : retenu dans le coffre");
                AutoType.Link(steam.Id, "steamwebhelper.exe", false);
                check(v.Entries.First(x => x.Id == steam.Id).Apps.Count == 0, "… et dissocié");
            });

            Bridge.Stop();
            Environment.SetEnvironmentVariable(Bridge.TestPipeVar, null);
            sb.Insert(0, "Coffre-fort, pont du navigateur : " + ok + "/" + (ok + ko) + " réussis (" + (int)sw.Elapsed.TotalSeconds + " s)\r\n\r\n");
            File.WriteAllText(outFile, sb.ToString(), Encoding.UTF8);
        }

        /// <summary>Comme le navigateur : cmd.exe lance le .bat avec l'origine en argument, un message sur l'entrée, la réponse sur la sortie.</summary>
        static Dictionary<string, object> HostCall(string bat, string origin, Dictionary<string, object> message)
        {
            var psi = new ProcessStartInfo("cmd.exe", "/d /c \"\"" + bat + "\" " + origin + "\"")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            };
            using (var p = Process.Start(psi))
            {
                Bridge.Write(p.StandardInput.BaseStream, message);
                p.StandardInput.Close();
                var outTask = Task.Run(() => Bridge.Read(p.StandardOutput.BaseStream));
                if (!p.WaitForExit(30000)) { try { p.Kill(); } catch { } return null; }
                return outTask.Wait(5000) ? outTask.Result : null;
            }
        }
    }
}
