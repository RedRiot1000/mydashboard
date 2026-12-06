using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace MyDashboard.CoffreApp
{
    /// <summary>
    /// --coffre-tel-test rapport dossier : le serveur téléphone face à un faux téléphone écrit avec le code de
    /// référence de CoffreFort (scratchpad\coffre\phone.py → mobile.py). Coffre et réglages de TEST dans « dossier ».
    /// </summary>
    public static class MobileTest
    {
        const string Ref = @"C:\Users\scott\AppData\Local\Temp\claude\s\354859243012\scratchpad\coffre";
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        static Dictionary<string, object> Phone(string cmd, Dictionary<string, object> args)
        {
            var arg = Json.Serialize(args).Replace("\"", "\\\"");
            var psi = new ProcessStartInfo("python", "\"" + Path.Combine(Ref, "phone.py") + "\" " + cmd + " \"" + arg + "\"")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
            psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            using (var p = Process.Start(psi))
            {
                var err = p.StandardError.ReadToEndAsync();
                var o = p.StandardOutput.ReadToEnd();
                p.WaitForExit(120000);
                var d = Json.DeserializeObject(o) as Dictionary<string, object>;
                if (d == null) throw new Exception("Python : " + err.Result);
                return d;
            }
        }

        static Dictionary<string, object> A(params object[] kv) { var d = new Dictionary<string, object>(); for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return d; }
        static Dictionary<string, object> D(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) ? v as Dictionary<string, object> : null; }
        static string S(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : ""; }
        static bool B(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v is bool && (bool)v; }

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
            Directory.CreateDirectory(VaultFile.DataDir);
            var apkDir = Path.Combine(dir, "apk");
            Directory.CreateDirectory(apkDir);
            var apkBytes = Encoding.ASCII.GetBytes("faux apk de test " + Guid.NewGuid());
            File.WriteAllBytes(Path.Combine(apkDir, "CoffreFort.apk"), apkBytes);
            File.WriteAllText(Path.Combine(apkDir, "version.json"), "{\"version_code\": 7, \"version_name\": \"1.7\", \"sha256\": \"" + Mobile.Sha(apkBytes) + "\"}");
            Mobile.ApkDirOverride = apkDir;
            CoffreCore.Still = true;
            var settingsPath = Path.Combine(VaultFile.DataDir, "settings.json");

            var v = new VaultFile(VaultFile.DefaultPath);
            step("coffre de test", () => { v.Create("MotDePasseTest1!"); v.Add("Steam", "scotty", "S3cret!"); CoffreCore.Vault = v; check(File.Exists(VaultFile.DefaultPath), "Coffre de test créé"); });

            string pcId = Mobile.PcId;
            bool accept = true; string pcCode = null; string pcAddr = null;
            Mobile.ConfirmHook = info => { pcCode = info.Code; pcAddr = info.Address; if (accept) Mobile.StorePhone(info.Id, info.Name, info.Secret); return accept; };

            step("démarrage", () =>
            {
                check(Mobile.Start() && Mobile.Port >= Mobile.FirstPort && Mobile.Port <= Mobile.LastPort, "Serveur démarré sur le port " + Mobile.Port + " (TCP + UDP)");
            });
            int port = Mobile.Port;

            step("découverte", () =>
            {
                var r = Phone("discover", A());
                var mine = ((object[])r["found"]).OfType<Dictionary<string, object>>().FirstOrDefault(x => S(x, "pc") == pcId);
                check(mine != null && S(mine, "port") == port.ToString() && S(mine, "coffrefort") == "1" && !B(mine, "pairing"), "Découverte UDP « COFFREFORT? » : le PC répond (nom, port, pas en association)");
                var h = Phone("hello", A("port", port));
                check(S(h, "pc") == pcId && S(h, "name") == Mobile.PcName, "Adresse tapée à la main (« hello ») : c'est bien ce PC");
            });

            step("association fermée", () =>
            {
                var r = Phone("pair", A("port", port));
                check(S(D(r, "first"), "error") == "not_pairing", "Association sans clic sur « Associer » : refusée (« not_pairing »)");
            });

            string phoneId = null, secret = null;
            step("association", () =>
            {
                Mobile.StartPairing();
                var r = Phone("pair", A("port", port, "name", "A53 de test é"));
                var second = D(r, "second");
                phoneId = S(second, "phone"); secret = S(r, "secret");
                check(pcCode != null && pcCode == S(r, "code") && pcAddr == "127.0.0.1", "Même code à 6 chiffres des deux côtés (" + pcCode + ")");
                check(B(second, "ok") && B(r, "mac_ok"), "Associé : le téléphone vérifie la signature du PC");
                check(!Mobile.Pairing, "Le mode association se ferme tout seul ensuite");
                var py = Phone("load", A("settings", settingsPath));
                var ph = ((object[])py["phones"]).OfType<Dictionary<string, object>>().FirstOrDefault(x => S(x, "id") == phoneId);
                check(ph != null && S(ph, "secret") == secret && S(ph, "name") == "A53 de test é", "L'ancien CoffreFort relit ce téléphone (secret chiffré par Windows identique)");
            });

            step("refus", () =>
            {
                accept = false; Mobile.StartPairing();
                var r = Phone("pair", A("port", port));
                check(S(D(r, "second"), "error") == "denied" && Mobile.LoadPhones().Count == 1, "Code refusé : « denied », rien d'enregistré");
                accept = true; Mobile.StopPairing();
            });

            string sha = null;
            step("synchro", () =>
            {
                var r = Phone("sync", A("port", port, "phone", phoneId, "secret", secret, "pc", pcId, "have", "", "file", VaultFile.DefaultPath));
                var rep = D(r, "reply");
                sha = S(rep, "sha");
                check(B(r, "mac_ok") && B(r, "data_sha_ok") && B(r, "same_as_file"), "Synchro : le fichier du coffre (chiffré) arrive intact et signé");
                check(S(rep, "apk") == "7" && S(rep, "apk_name") == "1.7" && S(rep, "pc_name") == Mobile.PcName, "Version de l'appli proposée au téléphone (1.7)");
                var r2 = Phone("sync", A("port", port, "phone", phoneId, "secret", secret, "pc", pcId, "have", sha));
                check(S(D(r2, "reply"), "size") == "0" && B(r2, "mac_ok"), "Rien de changé : rien n'est renvoyé");
                check(Mobile.LoadPhones().First(p => p.Id == phoneId).LastSync > 0, "Heure de la dernière synchro notée");
                v.Add("Nouveau", "moi", "x");
                var r3 = Phone("sync", A("port", port, "phone", phoneId, "secret", secret, "have", sha, "file", VaultFile.DefaultPath));
                check(S(D(r3, "reply"), "sha") != sha && B(r3, "same_as_file"), "Compte ajouté : la nouvelle version part au téléphone");
                v.Lock();
                var r4 = Phone("sync", A("port", port, "phone", phoneId, "secret", secret, "have", ""));
                check(B(r4, "data_sha_ok"), "Coffre verrouillé : la synchro marche quand même (fichier chiffré)");
                v.Unlock("MotDePasseTest1!");
            });

            step("appli", () =>
            {
                var r = Phone("apk", A("port", port, "phone", phoneId, "secret", secret));
                check(B(r, "mac_ok") && B(r, "data_sha_ok") && S(D(r, "reply"), "size") == apkBytes.Length.ToString(), "Mise à jour de l'appli envoyée au téléphone, signée");
            });

            step("attaques", () =>
            {
                var bad = Phone("sync", A("port", port, "phone", phoneId, "secret", secret, "tamper", true));
                check(S(D(bad, "reply"), "error") == "bad_mac", "Signature fausse : « bad_mac »");
                var other = Phone("sync", A("port", port, "phone", phoneId, "secret", new string('a', 64)));
                check(S(D(other, "reply"), "error") == "bad_mac", "Mauvais secret (autre appareil du Wi-Fi) : rien");
                var unknown = Phone("sync", A("port", port, "phone", "inconnu", "secret", secret));
                check(S(D(unknown, "reply"), "error") == "unknown_phone", "Téléphone inconnu : « unknown_phone »");
                var n = "rejeu-" + Guid.NewGuid().ToString("N");
                var first = Phone("sync", A("port", port, "phone", phoneId, "secret", secret, "nonce", n, "have", sha));
                var again = Phone("sync", A("port", port, "phone", phoneId, "secret", secret, "nonce", n, "have", sha));
                check(B(first, "mac_ok") && S(D(again, "reply"), "error") == "replay", "Demande rejouée : « replay »");
                var clock = Phone("sync", A("port", port, "phone", phoneId, "secret", secret, "skew", 3600));
                check(S(D(clock, "reply"), "error") == "clock", "Horloge décalée d'1 h : « clock »");
                var pc = Phone("sync", A("port", port, "phone", phoneId, "secret", secret, "pc", "autrepc"));
                check(S(D(pc, "reply"), "error") == "other_pc", "Demande pour un autre PC : « other_pc »");
            });

            step("téléphone de l'ancien CoffreFort", () =>
            {
                var sec = "11223344556677889900aabbccddeeff11223344556677889900aabbccddeeff";
                Phone("store", A("settings", settingsPath, "id", "pyphone", "name", "Vieux téléphone", "secret", sec));
                var r = Phone("sync", A("port", port, "phone", "pyphone", "secret", sec, "have", ""));
                check(B(r, "mac_ok") && B(r, "data_sha_ok"), "Téléphone associé par l'ancien CoffreFort : synchronisé par MyDashboard sans rien refaire");
                Mobile.RemovePhone("pyphone");
                var r2 = Phone("sync", A("port", port, "phone", "pyphone", "secret", sec));
                check(S(D(r2, "reply"), "error") == "unknown_phone", "Retiré : il ne reçoit plus rien");
            });

            step("arrêt", () =>
            {
                Mobile.Stop();
                var r = Phone("discover", A());
                check(!((object[])r["found"]).OfType<Dictionary<string, object>>().Any(x => S(x, "pc") == pcId), "Synchro coupée : le PC ne répond plus");
            });

            Mobile.ConfirmHook = null; Mobile.ApkDirOverride = null;
            sb.Insert(0, "Coffre-fort, téléphone : " + ok + "/" + (ok + ko) + " réussis (" + (int)sw.Elapsed.TotalSeconds + " s)\r\n\r\n");
            File.WriteAllText(outFile, sb.ToString(), Encoding.UTF8);
        }
    }
}
