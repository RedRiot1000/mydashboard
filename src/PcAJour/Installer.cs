using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace MyDashboard.PcAJourApp
{
    /// Exécute les mises à jour choisies. Tourne dans un second processus lancé en administrateur.
    public class Installer
    {
        readonly Action<string> log;
        readonly Action<double> progress;
        readonly bool dryRun;
        public bool RebootNeeded;
        public int Failures;

        public Installer(Action<string> log, Action<double> progress, bool dryRun)
        { this.log = log; this.progress = progress; this.dryRun = dryRun; }

        public void Run(List<string> jobs)
        {
            var winget = jobs.Where(j => j.StartsWith("winget=")).Select(j => j.Substring(7)).ToList();
            var wu = jobs.Where(j => j.StartsWith("wu=")).Select(j => j.Substring(3)).ToList();
            var nv = jobs.Where(j => j.StartsWith("nv=")).Select(j => j.Substring(3)).ToList();
            var fix = jobs.Where(j => j.StartsWith("fix=")).Select(j => j.Substring(4)).ToList();

            if (wu.Count + nv.Count + fix.Count > 0) RestorePoint();
            foreach (var f in fix)
            {
                var current = f;
                if (current.StartsWith("net:")) Guarded("réparation de la carte réseau", () => FixNet(current.Substring(4)));
                if (current == FreezePlan.PowerFix) Guarded("mise en veille des disques", FixFreezePower);
                if (current == FreezePlan.ScanFix) Guarded("contrôle du disque", FixFreezeScan);
                if (current == Devices.UsbFix) Guarded("ports USB", () =>
                {
                    log(""); log("Mise en veille des ports USB…");
                    if (dryRun) { log("  (test : rien n'est changé)"); return; }
                    int a = Quiet("powercfg", "/setacvalueindex SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0");
                    Quiet("powercfg", "/setdcvalueindex SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0");
                    Quiet("powercfg", "/setactive SCHEME_CURRENT");
                    if (a != 0) throw new InvalidOperationException("Windows a refusé le réglage");
                    log("  Fait : Windows ne coupe plus l'alimentation des ports USB.");
                });
                if (current == Mic.UnmuteFix) Guarded("micro", () =>
                {
                    log(""); log("Micro par défaut…");
                    if (dryRun) { log("  (test : rien n'est changé)"); return; }
                    log("  Fait : " + Sound.Unmute(1) + ".");
                });
                if (current == Sound.UnmuteFix) Guarded("son", () =>
                {
                    log(""); log("Son de la sortie par défaut…");
                    if (dryRun) { log("  (test : rien n'est changé)"); return; }
                    log("  Fait : " + Sound.Unmute() + ".");
                });
            }
            if (wu.Count > 0) Guarded("Windows Update", () => WindowsUpdate(wu));
            // App Installer porte winget lui-même : il passe en dernier
            foreach (var id in winget.OrderBy(i => i == "Microsoft.AppInstaller" ? 1 : 0))
            {
                var current = id;
                Guarded(current, () => Winget(current));
            }
            foreach (var url in nv)
            {
                var current = url;
                Guarded("pilote NVIDIA", () => Nvidia(current));
            }

            log("");
            log(Failures == 0 ? "Terminé, tout s'est bien passé." : "Terminé avec " + Failures + " échec(s), voir ci-dessus.");
            if (RebootNeeded) log("Redémarre le PC pour finir l'installation.");
        }

        void Guarded(string name, Action a)
        {
            try { a(); }
            catch (Exception e) { Failures++; log("ÉCHEC " + name + " : " + e.Message); }
        }

        void RestorePoint()
        {
            log("Création d'un point de restauration…");
            if (dryRun) { log("  (test : ignoré)"); return; }
            int code = -1;
            try { code = Stream("powershell", "-NoProfile -Command \"Checkpoint-Computer -Description 'PC a Jour' -RestorePointType MODIFY_SETTINGS\""); }
            catch { }
            log(code == 0 ? "  Terminé (Windows n'en crée qu'un par 24 h)." : "  Pas de point de restauration : la protection système est peut-être désactivée.");
        }

        void Winget(string id)
        {
            if (!Regex.IsMatch(id, @"^[\w.\-+]+$")) throw new InvalidOperationException("identifiant invalide");
            log("");
            log("Mise à jour de " + id + "…");
            string args = "upgrade --id " + id + " --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity";
            if (dryRun) { log("  (test) winget " + args); return; }
            int code = Stream("winget", args);
            if (code == 0) log("  OK");
            else if (code == unchecked((int)0x8A15002B)) log("  Déjà à jour.");
            else if (code == unchecked((int)0x8A150109)) { RebootNeeded = true; log("  OK (redémarrage nécessaire pour finir)."); }
            else { Failures++; log("  ÉCHEC (code " + code + "). Si l'appli est ouverte, ferme-la et réessaie."); }
        }

        void WindowsUpdate(List<string> ids)
        {
            log("");
            log("Windows Update : recherche…");
            dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session"));
            dynamic searcher = session.CreateUpdateSearcher();
            dynamic found = searcher.Search("IsInstalled=0 and IsHidden=0");
            dynamic coll = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl"));
            var titles = new List<string>();
            foreach (dynamic u in found.Updates)
            {
                string uid = u.Identity.UpdateID;
                if (!ids.Contains(uid)) continue;
                if (!dryRun && !(bool)u.EulaAccepted) u.AcceptEula();
                coll.Add(u);
                titles.Add((string)u.Title);
            }
            foreach (var t in titles) log("  " + t);
            if (titles.Count == 0) { log("  Plus rien à installer."); return; }
            if (dryRun) { log("  (test : téléchargement et installation ignorés)"); return; }

            log("Téléchargement…");
            dynamic dl = session.CreateUpdateDownloader();
            dl.Updates = coll;
            dl.Download();
            log("Installation…");
            dynamic inst = session.CreateUpdateInstaller();
            inst.Updates = coll;
            dynamic result = inst.Install();
            for (int i = 0; i < titles.Count; i++)
            {
                int code = (int)result.GetUpdateResult(i).ResultCode;   // 2 = réussi, 3 = réussi avec des avertissements
                if (code != 2 && code != 3) Failures++;
                log("  " + (code == 2 ? "OK" : code == 3 ? "OK (avec avertissements)" : "ÉCHEC") + " : " + titles[i]);
            }
            if ((bool)result.RebootRequired) RebootNeeded = true;
        }

        void Nvidia(string url)
        {
            var uri = new Uri(url);
            if (uri.Scheme != "https" || !uri.Host.EndsWith(".nvidia.com", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("adresse refusée : " + uri.Host);
            string dir = Path.Combine(Path.GetTempPath(), "PCaJour");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, Path.GetFileName(uri.LocalPath));
            log("");
            if (File.Exists(file) && Trust.IsSignedBy(file, "NVIDIA Corporation")) log("Pilote NVIDIA déjà téléchargé.");
            else Download(url, file);

            log("Vérification de la signature NVIDIA…");
            // tenu ouvert sans partage d'écriture jusqu'au lancement : le fichier vérifié est bien celui qui est lancé
            var hold = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (!Trust.IsSignedBy(file, "NVIDIA Corporation"))
            {
                hold.Dispose();
                try { File.Delete(file); } catch { }
                throw new InvalidOperationException("signature invalide, fichier supprimé sans être lancé");
            }
            log("  Signature valide.");
            if (dryRun) { hold.Dispose(); log("  (test : installateur non lancé) " + file); return; }
            log("Ouverture de l'installateur NVIDIA : suis ses étapes.");
            Process started;
            try { started = Process.Start(file); } finally { hold.Dispose(); }
            using (var p = started)
            {
                p.WaitForExit();
                log("  Installateur fermé (code " + p.ExitCode + ").");
            }
            try { File.Delete(file); } catch { }
        }

        void Download(string url, string file)
        {
            log("Téléchargement de " + Path.GetFileName(file) + "…");
            string part = file + ".part";
            using (var wc = new WebClient())
            {
                wc.Headers[HttpRequestHeader.UserAgent] = Util.UserAgent;
                wc.DownloadProgressChanged += (s, e) => progress(e.ProgressPercentage / 100.0);
                wc.DownloadFileTaskAsync(new Uri(url), part).GetAwaiter().GetResult();
            }
            progress(1);
            if (File.Exists(file)) File.Delete(file);
            File.Move(part, file);
        }

        /// <summary>Carte réseau qui plante : plus de mise en veille, pilote réinstallé proprement, cache réseau vidé.</summary>
        void FixNet(string payload)
        {
            // « identifiant de la carte|identifiant du pilote dans le catalogue Microsoft » (le second est facultatif)
            string pnp = payload, driverId = null;
            int bar = payload.IndexOf('|');
            if (bar >= 0) { pnp = payload.Substring(0, bar); driverId = payload.Substring(bar + 1); }
            if (!NetFix.Valid(pnp)) throw new InvalidOperationException("identifiant de carte invalide");
            log("");
            log("Réparation de la carte réseau " + pnp + "…");
            if (dryRun) { log("  (test : rien n'est changé)"); return; }

            // 0. Le pilote exact le plus récent, pris chez Microsoft et installé avant de réinstaller la carte
            if (driverId != null)
            {
                try { NetDriver(driverId); }
                catch (Exception e) { log("  Pilote plus récent : pas installé (" + e.Message + "). On continue la réparation."); }
            }

            // 1. Windows ne doit plus éteindre la carte pour économiser l'énergie (cause n° 1 des décrochages du Wi-Fi)
            int c1 = Quiet("powershell", "-NoProfile -Command \"$a = Get-NetAdapter -IncludeHidden | Where-Object { $_.PnPDeviceID -eq '" + pnp + "' }; if (-not $a) { exit 3 }; Disable-NetAdapterPowerManagement -Name $a.Name -NoRestart -ErrorAction Stop\"");
            log(c1 == 0 ? "  Mise en veille de la carte coupée." : c1 == 3 ? "  Carte introuvable pour la mise en veille (elle est peut-être désactivée) : on continue." : "  Mise en veille : réglage refusé par le pilote, on continue.");

            // 2a. Les réseaux Wi-Fi enregistrés sont rattachés à la carte : sans ça, la carte redétectée ne les reconnaît plus
            //     (« Impossible de se connecter à ce réseau »). Copie à part, remise juste après, puis effacée.
            // Dossier fixe (et plus un dossier de Temp au nom aléatoire) : si la remise échoue ou si la fenêtre est fermée en route,
            // MyDashboard retrouve la copie à son prochain démarrage, la remet puis l'efface (WifiKeep.Later).
            string wlan = WifiKeep.Dir;
            bool saved = false;
            try
            {
                Directory.CreateDirectory(wlan);
                Quiet("netsh", "wlan export profile key=clear folder=\"" + wlan + "\"");
                saved = Directory.GetFiles(wlan, "*.xml").Length > 0;
            }
            catch { }

            // 2. Pilote réinstallé : la carte est retirée puis Windows la redétecte avec son pilote (rien n'est téléchargé ni supprimé du PC)
            int c2 = Quiet("pnputil", "/remove-device \"" + pnp + "\"");
            System.Threading.Thread.Sleep(1500);
            int c3 = Quiet("pnputil", "/scan-devices");
            System.Threading.Thread.Sleep(4000);
            log(c2 == 0 && c3 == 0 ? "  Pilote réinstallé : Windows a redétecté la carte." : "  Réinstallation du pilote : " + (c2 != 0 ? "retrait refusé (code " + c2 + ")" : "redétection en erreur (code " + c3 + ")") + ". Un redémarrage la fera redétecter.");

            if (saved)
            {
                // La carte met parfois du temps à revenir : plusieurs essais, et chaque copie n'est effacée qu'une fois son réseau remis.
                int back = 0, left = 0;
                for (int tryNo = 0; tryNo < 8; tryNo++)
                {
                    System.Threading.Thread.Sleep(tryNo == 0 ? 3000 : 5000);
                    foreach (var f in Directory.GetFiles(wlan, "*.xml"))
                        if (Quiet("netsh", "wlan add profile filename=\"" + f + "\" user=all") == 0) { back++; WifiKeep.Erase(f); }
                    left = Directory.GetFiles(wlan, "*.xml").Length;
                    if (left == 0) break;
                }
                log("  " + back + " réseau(x) Wi-Fi enregistré(s) remis sur la carte.");
                if (left > 0) log("  " + left + " réseau(x) pas encore remis (la carte n'est pas prête) : MyDashboard réessaiera tout seul à son prochain démarrage, puis effacera sa copie.");
            }
            try { if (Directory.Exists(wlan) && Directory.GetFileSystemEntries(wlan).Length == 0) Directory.Delete(wlan); } catch { }

            // 3. Cache réseau
            Quiet("ipconfig", "/flushdns");
            int c4 = Quiet("netsh", "winsock reset");
            log("  Cache réseau vidé" + (c4 == 0 ? " et réglages Internet de Windows remis à neuf." : "."));
            log("  IMPORTANT : redémarre le PC maintenant, Internet ne remarche correctement qu'après.");
            log("  Si le Wi-Fi dit encore « Impossible de se connecter » après le redémarrage : Paramètres › Wi-Fi › Gérer les réseaux connus ›");
            log("  « Oublier » ta box, puis reconnecte-toi avec le mot de passe.");
            RebootNeeded = true;
        }

        /// <summary>Télécharge le pilote (.cab) depuis les serveurs de Windows Update, le décompresse et l'ajoute à Windows (pnputil vérifie sa signature).</summary>
        void NetDriver(string id)
        {
            log("  Recherche du lien du pilote dans le catalogue Microsoft…");
            var url = Catalog.DownloadUrl(id);
            var work = Path.Combine(Path.GetTempPath(), "md-pilote-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(work);
            try
            {
                var cab = Path.Combine(work, "pilote.cab");
                log("  Téléchargement du pilote…");
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                using (var wc = new WebClient()) wc.DownloadFile(url, cab);
                var dir = Path.Combine(work, "pilote");
                Directory.CreateDirectory(dir);
                int x = Quiet("expand.exe", "\"" + cab + "\" -F:* \"" + dir + "\"");
                var infs = Directory.GetFiles(dir, "*.inf", SearchOption.AllDirectories);
                if (x != 0 || infs.Length == 0) throw new Exception("fichier du pilote illisible");
                int c = Quiet("pnputil", "/add-driver \"" + Path.Combine(dir, "*.inf") + "\" /subdirs /install");
                // 0 = installé, 3010 = installé, redémarrage nécessaire, 259 = déjà à jour
                if (c == 0 || c == 3010) log("  Pilote plus récent installé.");
                else if (c == 259) log("  Le pilote était déjà le plus récent.");
                else throw new Exception("Windows l'a refusé (code " + c + ")");
            }
            finally
            {
                for (int i = 0; i < 5; i++) { try { if (Directory.Exists(work)) Directory.Delete(work, true); break; } catch { System.Threading.Thread.Sleep(500); } }
            }
        }

        // PC qui se fige : Windows ne met plus en veille la liaison des disques et des cartes, ni les disques au repos
        void FixFreezePower()
        {
            log("");
            log("Mise en veille des disques et des cartes…");
            if (dryRun) { log("  (test : rien n'est changé)"); return; }
            int a = Quiet("powercfg", "/setacvalueindex SCHEME_CURRENT SUB_PCIEXPRESS ASPM 0");
            int b = Quiet("powercfg", "/setdcvalueindex SCHEME_CURRENT SUB_PCIEXPRESS ASPM 0");
            log(a == 0 && b == 0 ? "  Économie d'énergie de la liaison (PCI Express) : désactivée." : "  Économie d'énergie de la liaison : réglage refusé par Windows.");
            // gestion de l'alimentation des liaisons SATA (réglage caché de Windows) : 0 = toujours actif
            int c = Quiet("powercfg", "/setacvalueindex SCHEME_CURRENT SUB_DISK 0b2d69d7-a2a1-449c-9680-f91c70521c60 0");
            Quiet("powercfg", "/setdcvalueindex SCHEME_CURRENT SUB_DISK 0b2d69d7-a2a1-449c-9680-f91c70521c60 0");
            log(c == 0 ? "  Économie d'énergie des disques SATA : désactivée." : "  Économie d'énergie des disques SATA : ce PC n'a pas ce réglage, rien à faire.");
            int d = Quiet("powercfg", "/change disk-timeout-ac 0");
            log(d == 0 ? "  Arrêt des disques au repos (sur secteur) : jamais." : "  Arrêt des disques au repos : réglage refusé par Windows.");
            Quiet("powercfg", "/setactive SCHEME_CURRENT");
            if (a != 0 && c != 0 && d != 0) throw new InvalidOperationException("Windows a refusé tous les réglages");
            log("  Fait. Pour revenir en arrière : Options d'alimentation › Paramètres avancés.");
        }

        // PC qui se fige : contrôle du disque système sans rien effacer (chkdsk /scan, Windows reste utilisable)
        void FixFreezeScan()
        {
            log("");
            log("Contrôle du disque C: (quelques minutes, tu peux continuer à te servir du PC)…");
            if (dryRun) { log("  (test : rien n'est lancé)"); return; }
            int code = Quiet("chkdsk", "C: /scan", 45 * 60000);
            if (code == 0) log("  Aucune erreur trouvée sur C:. Le disque peut quand même se figer par moments : continue les étapes.");
            else if (code == 1) log("  Des erreurs ont été trouvées et corrigées sur C:. Sauvegarde ce qui compte : un disque qui fait des erreurs peut lâcher.");
            else if (code == -1) log("  Le contrôle a pris plus de 45 minutes et a été arrêté : un disque aussi lent est suspect.");
            else { log("  Des erreurs ont été trouvées sur C: et demandent un redémarrage pour être corrigées. Sauvegarde ce qui compte, puis redémarre."); RebootNeeded = true; }
        }

        int Quiet(string exe, string args, int timeoutMs = 120000)
        {
            try
            {
                var psi = new ProcessStartInfo(SysExe.Of(exe), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                using (var p = Process.Start(psi))
                {
                    p.OutputDataReceived += (s, e) => { }; p.ErrorDataReceived += (s, e) => { };
                    p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return -1; }
                    return p.ExitCode;
                }
            }
            catch { return -1; }
        }

        int Stream(string exe, string args)
        {
            var psi = new ProcessStartInfo(SysExe.Of(exe), args)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            using (var p = new Process { StartInfo = psi })
            {
                DataReceivedEventHandler h = (s, e) =>
                {
                    if (e.Data == null) return;
                    var t = e.Data.Trim();
                    // winget dessine des barres de progression qu'on ne veut pas dans le journal
                    if (t.Length < 3 || t.IndexOfAny(new[] { '█', '▒' }) >= 0 || Regex.IsMatch(t, @"^[\s\-\\|/]+$")) return;
                    log("  " + t);
                };
                p.OutputDataReceived += h;
                p.ErrorDataReceived += h;
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                p.WaitForExit();
                return p.ExitCode;
            }
        }
    }
}
