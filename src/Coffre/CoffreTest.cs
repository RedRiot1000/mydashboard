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
    /// --coffre-test rapport dossier [ref] : chiffrement (vecteurs de référence calculés par Python), lecture et écriture d'un coffre
    /// de TEST au format de CoffreFort, vérifiées par le vrai code Python de CoffreFort, fusion, serrures, générateur, santé, import, sauvegarde.
    /// Tout se passe dans « dossier » : le vrai coffre et le dossier MEGA ne sont jamais touchés.
    /// </summary>
    public static class CoffreTest
    {
        const string Ref = @"F:\CLAUDE CODE\Outils\mydashboard\coffre-ref";

        static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }
        static byte[] Seq(int n) { return Enumerable.Range(0, n).Select(i => (byte)i).ToArray(); }
        static byte[] U(string s) { return Encoding.UTF8.GetBytes(s); }

        static Dictionary<string, object> Py(string vault, string secret, string mode, bool add)
        {
            var psi = new ProcessStartInfo("python", "\"" + Path.Combine(Ref, "check.py") + "\" \"" + vault + "\" \"" + secret + "\" " + mode + (add ? " add" : ""))
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
            using (var p = Process.Start(psi))
            {
                var err = p.StandardError.ReadToEndAsync();
                var o = p.StandardOutput.ReadToEnd();
                p.WaitForExit(120000);
                var d = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(o) as Dictionary<string, object>;
                if (d == null) throw new Exception("Python : " + err.Result);
                return d;
            }
        }
        static List<Dictionary<string, object>> PyEntries(Dictionary<string, object> r)
        {
            return r.ContainsKey("entries") ? ((object[])r["entries"]).Cast<Dictionary<string, object>>().ToList() : new List<Dictionary<string, object>>();
        }

        public static void Run(string outFile, string dir)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            Action<string, Action> step = (what, a) => { try { a(); } catch (Exception ex) { ko++; sb.AppendLine("ÉCHEC " + what + " : " + ex.GetType().Name + " " + ex.Message); } };
            var sw = Stopwatch.StartNew();
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            VaultFile.DataDir = Path.Combine(dir, "donnees");       // JAMAIS le vrai %LOCALAPPDATA%\CoffreFort
            var refs = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(Path.Combine(Ref, "ref.json"))) as Dictionary<string, object>;
            Func<string, string> R = k => (string)refs[k];

            // ---- chiffrement
            step("Chiffrement", () =>
            {
                check(Hex(Blake2b.Hash(64, U("abc"))) == "ba80a53f981c4d0d6a2797b69f12f6e94c212f14685ac4b74b12bb6fdbffa2d17d87c5392aab792dc252d5de4533cc9518d38aa8dbf1925ab92386edd4009923", "BLAKE2b-512(« abc ») = vecteur officiel");
                check(Hex(Argon2id.Hash(U("motdepasse"), U("saltsaltsaltsalt"), 2, 64, 1, 32)) == R("a2_small"), "Argon2id petit (1 voie) = Python");
                check(Hex(Argon2id.Hash(U("Mot de passe é€"), Seq(16), 3, 256, 4, 32)) == R("a2_p4"), "Argon2id 4 voies + accents = Python");
                check(Hex(Argon2id.Hash(U("abc"), U("0123456789abcdef"), 1, 8192, 2, 64)) == R("a2_mid"), "Argon2id 8 Mio, sortie 64 octets = Python");
                var t = Stopwatch.StartNew();
                var real = Hex(Argon2id.Hash(U("test"), U("ABCDEFGHIJKLMNOP"), 10, 262144, 4, 32));
                check(real == R("a2_real"), "Argon2id réglages réels de CoffreFort (256 Mio, 10 passes) = Python, en " + t.ElapsedMilliseconds + " ms");
                var g = AesGcm.Encrypt(Seq(32), Seq(12), U("Bonjour é"), U("{\"a\":1}"));
                check(Hex(g) == R("gcm"), "AES-256-GCM = Python");
                check(Encoding.UTF8.GetString(AesGcm.Decrypt(Seq(32), Seq(12), g, U("{\"a\":1}"))) == "Bonjour é", "AES-GCM : déchiffrement");
                g[3] ^= 1; bool refused = false;
                try { AesGcm.Decrypt(Seq(32), Seq(12), g, U("{\"a\":1}")); } catch (System.Security.Cryptography.CryptographicException) { refused = true; }
                check(refused, "AES-GCM : un octet modifié est refusé");
                check(Encoding.ASCII.GetString(Canon.Bytes(new Dictionary<string, object> { { "slot", "master" }, { "kdf", new Dictionary<string, object> { { "time_cost", 10 }, { "salt", "x" }, { "name", "é" } } } }))
                    == "{\"kdf\":{\"name\":\"\\u00e9\",\"salt\":\"x\",\"time_cost\":10},\"slot\":\"master\"}", "JSON canonique identique à Python (clés triées, \\u00e9)");
            });

            // ---- le coffre écrit par Python
            var vpath = Path.Combine(dir, "coffre.vault");
            File.Copy(Path.Combine(Ref, "test.vault"), vpath);
            step("Coffre Python", () =>
            {
                var v = new VaultFile(vpath);
                bool wrong = false;
                try { v.Unlock("mauvais"); } catch (WrongPassword) { wrong = true; }
                check(wrong && !v.Unlocked, "Mauvais mot de passe refusé");
                v.Unlock("MotDePasseTest1!");
                var steam = v.Entries.FirstOrDefault(e => e.Site == "Steam");
                check(v.Entries.Count == 2 && steam != null && steam.Username == "scotty" && steam.Password == "Abc123!" && steam.Notes == "note é" && steam.Email == "a@b.c"
                    && steam.Apps.SequenceEqual(new[] { "steam" }) && steam.Category == "Jeux" && steam.Favorite && steam.Created > 1.7e9, "Coffre de CoffreFort ouvert : 2 comptes, tous les champs lus");
                check(v.Categories.Count == 6 && v.Categories[1] == "Réseaux sociaux", "Catégories lues");
                var v2 = new VaultFile(vpath);
                v2.UnlockRecovery(R("recovery").Replace("-", "").ToLowerInvariant());
                check(v2.Entries.Count == 2, "Ouvert avec la clé de secours tapée en minuscules sans tirets");

                // écriture C# → lecture Python
                v.Add("Ajout C# é€", "moi\"\\", "P@ss \"quote\" \\ é€ 😀", "https://exemple.fr/login?a=1&b=<2>", "ligne1\nligne2", "x@y.z", "Travail", true);
                v.Update(steam, e => e.Password = "Nouveau!2026");
                var py = Py(vpath, "MotDePasseTest1!", "password", false);
                var pe = PyEntries(py);
                var add = pe.FirstOrDefault(e => (string)e["site"] == "Ajout C# é€");
                var pst = pe.FirstOrDefault(e => (string)e["site"] == "Steam");
                check(add != null && (string)add["username"] == "moi\"\\" && (string)add["password"] == "P@ss \"quote\" \\ é€ 😀" && (string)add["url"] == "https://exemple.fr/login?a=1&b=<2>"
                    && (string)add["notes"] == "ligne1\nligne2" && (bool)add["favorite"], "CoffreFort (Python) lit un compte écrit par MyDashboard, caractères spéciaux et emoji compris");
                check(pst != null && (string)pst["password"] == "Nouveau!2026" && pst.ContainsKey("pw_changed") && ((object[])pst["apps"]).Length == 1, "CoffreFort lit la modification (date du mot de passe, applis gardées)");
                check(File.Exists(vpath + ".bak"), "Copie .bak faite à l'écriture");
                var pr = Py(vpath, R("recovery"), "recovery", false);
                check(PyEntries(pr).Count == 3, "CoffreFort ouvre aussi avec la clé de secours après écriture par MyDashboard");

                // écriture Python pendant que MyDashboard a le coffre ouvert → fusion
                Py(vpath, "MotDePasseTest1!", "password", true);
                v.Update(v.Entries.First(e => e.Site == "Ma Banque"), e => e.Notes = "changé ici");
                check(v.Entries.Any(e => e.Site == "Ajout Python") && v.Entries.First(e => e.Site == "Ma Banque").Notes == "changé ici", "Compte ajouté par CoffreFort pendant que MyDashboard est ouvert : gardé, avec la modif d'ici");
                var pe2 = PyEntries(Py(vpath, "MotDePasseTest1!", "password", false));
                check(pe2.Count == 4 && pe2.Any(e => (string)e["notes"] == "changé ici"), "Le fichier fusionné relu par CoffreFort : 4 comptes");

                // deux fenêtres (deux objets) qui écrivent sans se voir
                var a = new VaultFile(vpath); a.Unlock("MotDePasseTest1!");
                var b = new VaultFile(vpath); b.Unlock("MotDePasseTest1!");
                a.Add("De A", "a", "a"); b.Add("De B", "b", "b");
                a.Delete(a.Entries.First(e => e.Site == "Ajout Python"));
                b.Sync();
                check(b.Entries.Any(e => e.Site == "De A") && b.Entries.Any(e => e.Site == "De B") && !b.Entries.Any(e => e.Site == "Ajout Python"), "Fusion : ajouts des deux côtés gardés, suppression reprise");

                // mise en veille puis Hello
                b.Suspend();
                check(!b.Unlocked && b.Suspended && b.Entries.Count == 0, "Mise en veille : contenu effacé de la mémoire, clé gardée chiffrée par Windows");
                b.Resume();
                check(b.Unlocked && b.Entries.Count == 5, "Réouverture sans mot de passe (après Windows Hello)");

                // serrures
                b.ChangePassword("MotDePasseTest1!", "Autre mdp 2!");
                var rec = b.RenewRecovery();
                check(Py(vpath, "Autre mdp 2!", "password", false).ContainsKey("entries"), "Nouveau mot de passe maître accepté par CoffreFort");
                check((string)Py(vpath, "MotDePasseTest1!", "password", false)["error"] == "WrongPassword", "Ancien mot de passe refusé par CoffreFort");
                check(Py(vpath, rec, "recovery", false).ContainsKey("entries") && (string)Py(vpath, R("recovery"), "recovery", false)["error"] == "WrongPassword", "Nouvelle clé de secours valide, l'ancienne ne marche plus");
                bool bad = false;
                try { b.ChangePassword("faux", "x"); } catch (WrongPassword) { bad = true; }
                check(bad, "Changer le mot de passe exige l'ancien");
            });

            // ---- coffre créé par MyDashboard (réglages légers pour aller vite)
            step("Coffre créé ici", () =>
            {
                VaultFile.KdfTime = 2; VaultFile.KdfMemory = 1024; VaultFile.KdfLanes = 2;
                var np = Path.Combine(dir, "neuf", "coffre.vault");
                var v = new VaultFile(np);
                var rec = v.Create("Créé ici é!");
                check(System.Text.RegularExpressions.Regex.IsMatch(rec, "^([ABCDEFGHJKMNPQRSTVWXYZ2-9]{5}-){5}[ABCDEFGHJKMNPQRSTVWXYZ2-9]{5}$"), "Clé de secours au bon format : " + rec.Substring(0, 5) + "-…");
                v.AddMany(new[] { new Dictionary<string, string> { { "site", "Import" }, { "password", "x" } } }, "Jeux");
                var py = Py(np, "Créé ici é!", "password", false);
                check(PyEntries(py).Count == 1 && ((object[])py["categories"]).Length == 6, "CoffreFort ouvre un coffre créé par MyDashboard");
                check(Py(np, rec, "recovery", false).ContainsKey("entries"), "… et avec sa clé de secours");
                VaultFile.KdfTime = 10; VaultFile.KdfMemory = 262144; VaultFile.KdfLanes = 4;
            });

            // ---- générateur
            step("Générateur", () =>
            {
                var o = Gen.Defaults();
                var all = Enumerable.Range(0, 300).Select(i => Gen.Make(o)).ToList();
                check(all.All(p => p.Length == 20 && p.Count(char.IsDigit) >= 2 && p.Count(c => Gen.Symbols.IndexOf(c) >= 0) >= 2 && p.Any(char.IsUpper) && p.Any(char.IsLower)) && all.Distinct().Count() == 300,
                    "300 mots de passe de 20 caractères avec les minimums, tous différents (ex. " + all[0] + ")");
                o["length"] = 11; o["symbol_set"] = "*"; o["digits_pos"] = "fin";
                var p2 = Gen.Make(o);
                check(p2.Length == 11 && char.IsDigit(p2[9]) && char.IsDigit(p2[10]) && p2.Count(c => c == '*') >= 2 && !p2.Substring(0, 9).Any(char.IsDigit), "Chiffres groupés à la fin, symbole « * » seulement : " + p2);
                o = Gen.Defaults(); o["mode"] = "words";
                var w = Gen.Make(o);
                check(w.Substring(0, w.Length - 1).Split('-').Length == 5 && char.IsUpper(w[0]) && char.IsDigit(w[w.Length - 3]), "Phrase de passe : " + w + " (" + (int)Gen.Bits(o) + " bits)");
                o["mode"] = "pin";
                check(System.Text.RegularExpressions.Regex.IsMatch(Gen.Make(o), "^[0-9]{6}$"), "Code PIN à 6 chiffres");
                var d = Gen.Defaults();
                check(Math.Abs(Gen.Bits(d) - 20 * Math.Log(26 + 26 + 10 + Gen.Symbols.Length, 2)) < 0.01, "Calcul de solidité du réglage (" + (int)Gen.Bits(d) + " bits)");
                var cnt = new int[10];
                for (int i = 0; i < 20000; i++) cnt[Gen.Below(10)]++;
                check(cnt.Min() > 1700 && cnt.Max() < 2300, "Tirage sans biais (" + string.Join(" ", cnt) + ")");
            });

            // ---- santé
            step("Santé", () =>
            {
                Func<string, string, double, Entry> mk = (site, pw, age) => new Entry(new Dictionary<string, object> { { "id", Guid.NewGuid().ToString("N") }, { "site", site }, { "username", "u" }, { "password", pw }, { "created", VaultFile.Now() - age * 86400 }, { "modified", VaultFile.Now() } });
                var l = new List<Entry> { mk("Amazon", "Soleil2023!", 10), mk("Fnac", "Soleil2024?", 10), mk("Steam", "court", 10), mk("Discord", "K8#pq!Zr2Lm@x9Vt", 500), mk("Netflix", "Uy7$wQ2!mN4&zL0p", 10), mk("Twitch", "Uy7$wQ2!mN4&zL0p", 10), mk("Rien", "Jx9!pL2#vB7@qR4z", 10) };
                var iss = Health.Analyze(l, new Dictionary<string, int> { { l[6].Id, 0 } });
                Func<int, string, bool> has = (i, k) => iss.ContainsKey(l[i].Id) && iss[l[i].Id].Any(x => x.Kind == k);
                check(has(0, "reused") && iss[l[0].Id][0].Text.StartsWith("presque identique"), "Réutilisation déguisée (Soleil2023! / Soleil2024?)");
                check(has(0, "weak") && iss[l[0].Id].First(x => x.Kind == "weak").Text.Contains("soleil"), "Mot courant repéré");
                check(has(2, "weak") && has(3, "old") && !has(3, "weak") && has(4, "reused") && !iss.ContainsKey(l[6].Id), "Court, ancien (16 mois), identique, et un compte sain");
                var leak = Health.Analyze(l, new Dictionary<string, int> { { l[6].Id, 12345 } });
                check(leak[l[6].Id][0].Kind == "pwned" && leak[l[6].Id][0].Text == "vu 12 345 fois dans des fuites", "Fuite affichée en premier : " + leak[l[6].Id][0].Text);
                check(Health.Score(l, iss) == (int)Math.Round(100 * (1 - (0.7 + 0.7 + 0.6 + 0.25 + 0.7 + 0.7) / 7.0)), "Note de santé calculée comme CoffreFort (" + Health.Score(l, iss) + "/100)");
            });

            // ---- import
            step("Import", () =>
            {
                var csv = Path.Combine(dir, "Chrome Passwords.csv");
                File.WriteAllText(csv, "name,url,username,password,note\r\n"
                    + "steampowered.com,https://store.steampowered.com/login/,scotty,Abc123!,\r\n"
                    + "Ma Banque,https://www.mabanque.fr/,moi,Abc123!,\r\n"
                    + "accounts.google.com,https://accounts.google.com/signin,moi@gmail.com,\"a,b\"\"c\",\"deux\r\nlignes\"\r\n"
                    + "accounts.google.com,https://accounts.google.com/signin,moi@gmail.com,\"a,b\"\"c\",\r\n"
                    + "x,android://abc@com.discord/,pseudo,motdepasse,\r\n"
                    + "vide,https://vide.fr,qui,,\r\n", new UTF8Encoding(true));
                var items = Importer.Read(csv);
                var g = items.FirstOrDefault(i => i.Site == "google.com");
                check(items.Count == 4 && g != null && g.Password == "a,b\"c" && g.Email == "moi@gmail.com" && g.Username == "" && g.Notes == "deux\r\nlignes", "CSV de Chrome lu : guillemets, virgules, retour à la ligne, doublon et ligne vide ignorés");
                check(items.Any(i => i.Site == "Discord (appli)") && items.Any(i => i.Site == "Ma Banque"), "Noms : appli Android et nom donné gardés");
                var ex = new List<Entry> { new Entry(new Dictionary<string, object> { { "id", "1" }, { "site", "Steam" }, { "url", "store.steampowered.com" }, { "username", "scotty" }, { "password", "Abc123!" } }),
                    new Entry(new Dictionary<string, object> { { "id", "2" }, { "site", "Ma Banque" }, { "username", "moi" }, { "password", "Ancien" } }) };
                Importer.Compare(items, ex);
                check(items.First(i => i.Site == "steampowered.com").State == "same" && items.First(i => i.Site == "Ma Banque").State == "changed" && g.State == "new"
                    && !items.First(i => i.Site == "steampowered.com").Checked && g.Checked, "Comparaison : déjà là / mot de passe différent / nouveau");
                var semi = Path.Combine(dir, "export;.csv");
                File.WriteAllText(semi, "Titre;Site web;Identifiant;Mot de passe\nForum;forum.fr;bob;pw1\n", Encoding.GetEncoding(1252));
                var s = Importer.Read(semi);
                check(s.Count == 1 && s[0].Url == "forum.fr" && s[0].Username == "bob" && s[0].Site == "Forum", "Séparateur « ; » et colonnes en français");
                Importer.Wipe(csv);
                check(!File.Exists(csv), "Fichier exporté effacé après import");
                check(Importer.Matches(ex[0], "store.steampowered.com") && !Importer.Matches(ex[0], "steampowered.com.evil.io") && !Importer.Matches(ex[1], "mabanque.fr"), "Correspondance site ↔ compte (sous-domaine oui, faux domaine non)");
            });

            // ---- sauvegarde cloud et réglages
            step("Sauvegarde", () =>
            {
                var cloud = Path.Combine(dir, "cloud", CloudBackup.FolderName);
                CloudBackup.Run(vpath, cloud);
                CloudBackup.Run(vpath, cloud);
                var vers = Directory.GetFiles(Path.Combine(cloud, "versions"));
                check(File.ReadAllBytes(Path.Combine(cloud, "coffre.vault")).SequenceEqual(File.ReadAllBytes(vpath)) && vers.Length == 1 && File.Exists(Path.Combine(cloud, "RESTAURER.txt")), "Copie dans le cloud + version du jour + mode d'emploi");
                for (int i = 1; i <= 35; i++) File.WriteAllText(Path.Combine(cloud, "versions", "coffre-2025-01-" + i.ToString("00") + ".vault"), "x");
                CloudBackup.Run(vpath, cloud);
                check(Directory.GetFiles(Path.Combine(cloud, "versions")).Length == CloudBackup.Keep, "30 versions gardées, les plus vieilles supprimées");
                var restored = Path.Combine(dir, "restaure", "coffre.vault");
                CloudBackup.Restore(Path.Combine(cloud, "coffre.vault"), restored);
                var r = new VaultFile(restored); r.Unlock("Autre mdp 2!");
                check(r.Entries.Count == 5, "Restauration d'une sauvegarde puis ouverture");
                bool refused = false;
                try { CloudBackup.Restore(Path.Combine(cloud, "RESTAURER.txt"), Path.Combine(dir, "x", "coffre.vault")); } catch (Exception) { refused = true; }
                check(refused, "Un fichier qui n'est pas un coffre est refusé");

                Directory.CreateDirectory(VaultFile.DataDir);
                File.WriteAllText(Path.Combine(VaultFile.DataDir, "settings.json"), "{\"backup_dir\":\"Z:\\\\x\",\"mobile_pc_id\":\"abc\",\"generator\":{\"length\":11,\"symbol_set\":\"*\",\"mode\":\"chars\"}}");
                CoffreSettings.Reload();
                check(Gen.Options()["length"].Equals(11) && (string)Gen.Options()["symbol_set"] == "*" && Gen.Options()["min_digits"].Equals(2), "Réglages du générateur de CoffreFort repris");
                CoffreSettings.Set("md_idle_minutes", 15);
                var back = File.ReadAllText(Path.Combine(VaultFile.DataDir, "settings.json"));
                check(back.Contains("\"mobile_pc_id\":\"abc\"") && back.Contains("md_idle_minutes"), "Réglages enregistrés sans perdre ceux de CoffreFort");
            });

            step("Double authentification", () =>
            {
                // vecteurs de la RFC 6238 (annexe B)
                var k1 = Otp.Parse("otpauth://totp/Essai:moi%40ici.fr?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&issuer=Essai&digits=8");
                Func<OtpKey, long, string> at = (k, t) => Otp.Code(k, new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(t));
                check(k1 != null && k1.Issuer == "Essai" && k1.Account == "moi@ici.fr" && at(k1, 59) == "94287082" && at(k1, 1111111109) == "07081804" && at(k1, 1234567890) == "89005924" && at(k1, 2000000000) == "69279037",
                    "Codes SHA-1 conformes à la RFC 6238 (lien otpauth lu : site, compte, 8 chiffres)");
                var k256 = new OtpKey { Secret = U("12345678901234567890123456789012"), Digits = 8, Algo = "SHA256" };
                var k512 = new OtpKey { Secret = U("1234567890123456789012345678901234567890123456789012345678901234"), Digits = 8, Algo = "SHA512" };
                check(at(k256, 59) == "46119246" && at(k256, 1111111109) == "68084774" && at(k512, 59) == "90693936" && at(k512, 1111111109) == "25091201", "Codes SHA-256 et SHA-512 conformes à la RFC 6238");
                var k6 = Otp.Parse("gezd gnbv gy3t qojq gezd gnbv gy3t qojq");
                check(k6 != null && k6.Digits == 6 && at(k6, 59) == "287082" && Otp.Pretty("287082") == "287 082", "Clé seule (minuscules, espaces) : code à 6 chiffres");
                string why;
                check(Otp.Parse("pas une clé !", out why) == null && why != null && Otp.Parse("otpauth://hotp/x?secret=GEZDGNBV") == null && Otp.Parse("") == null, "Clé fausse refusée avec la raison");
                check(Otp.Left(k6) >= 1 && Otp.Left(k6) <= 30, "Secondes avant le code suivant");

                // facultatif : un compte sans clé n'a pas de code ; import d'une colonne totp
                var e = new Entry(new Dictionary<string, object> { { "id", "x" }, { "site", "A" } });
                check(e.Totp == "" && !e.D.ContainsKey("totp"), "Compte sans double authentification : rien d'ajouté");
                e.Totp = "GEZDGNBVGY3TQOJQ"; e.Totp = "";
                check(!e.D.ContainsKey("totp"), "Clé retirée : le champ disparaît du compte");
                var csv = Path.Combine(dir, "import-2fa.csv");
                File.WriteAllText(csv, "name,login_uri,login_username,login_password,login_totp\r\nSteam,https://store.steampowered.com,moi,mdp1,GEZDGNBVGY3TQOJQ\r\nDiscord,https://discord.com,moi,mdp2,\r\n");
                var items = Importer.Read(csv);
                check(items.Count == 2 && items.First(i => i.Site.StartsWith("Steam", StringComparison.OrdinalIgnoreCase)).Totp == "GEZDGNBVGY3TQOJQ" && items.First(i => i.Site.StartsWith("Discord", StringComparison.OrdinalIgnoreCase)).Totp == "", "Import CSV : la colonne de double authentification est reprise");
                // comptes déjà dans le coffre : la clé du fichier s'ajoute s'il n'y en a pas, sans jamais en remplacer une
                var csv2 = Path.Combine(dir, "import-2fa-deja.csv");
                File.WriteAllText(csv2, "name,login_uri,login_username,login_password,login_totp\r\nSteam,https://store.steampowered.com,moi,mdp1,GEZDGNBVGY3TQOJQ\r\nDiscord,https://discord.com,moi,nouveau,GEZDGNBVGY3TQOJQ\r\n"
                    + "Gmail,https://mail.google.com,moi,mdp3,GEZDGNBVGY3TQOJQ\r\nEpic,https://epicgames.com,moi,mdp4,pas une clé\r\n");
                var it2 = Importer.Read(csv2);
                Func<string, string, string, string, Entry> acc = (id, site, url, pw) => new Entry(new Dictionary<string, object> { { "id", id }, { "site", site }, { "url", url }, { "username", "moi" }, { "password", pw } });
                var have = new List<Entry> { acc("1", "Steam", "store.steampowered.com", "mdp1"), acc("2", "Discord", "discord.com", "ancien"), acc("3", "Gmail", "mail.google.com", "mdp3"), acc("4", "Epic", "epicgames.com", "mdp4") };
                have[2].Totp = "JBSWY3DPEHPK3PXP";
                Importer.Compare(it2, have);
                var keys0 = Importer.KeysToAdd(it2);
                check(keys0.Count == 1 && keys0[0].Twin == have[0], "Import, compte identique sans clé : la clé 2FA du fichier est ajoutée ; mot de passe différent pas remplacé : rien");
                it2.First(i => i.Twin == have[1]).Choice = "replace";
                var keys1 = Importer.KeysToAdd(it2);
                check(keys1.Count == 2 && keys1.Any(i => i.Twin == have[1]) && !keys1.Any(i => i.Twin == have[2]) && !keys1.Any(i => i.Twin == have[3]) && have[2].Totp == "JBSWY3DPEHPK3PXP",
                    "Import, « Remplacer » : la clé suit ; clé déjà enregistrée jamais remplacée ; clé fausse ignorée");
            });

            step("Windows Hello", () =>
            {
                var h = Hello.Availability();
                check(h != "Error", "Windows Hello interrogé sans invite : " + h);
            });

            sb.Insert(0, "Coffre-fort : " + ok + "/" + (ok + ko) + " réussis (" + sw.Elapsed.TotalSeconds.ToString("0") + " s)\r\n\r\n");
            File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(true));
        }
    }
}
