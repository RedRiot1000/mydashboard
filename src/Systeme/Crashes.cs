using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MyDashboard.SystemeApp
{
    /// <summary>Un incident lu dans les journaux de Windows, expliqué en clair.</summary>
    public class CrashEvent
    {
        public DateTime When;
        public string Cat;        // bsod, coupure, appli, gel, gpu, materiel, disque
        public string Title, Explain, Advice, Detail;
        public string App, AppPath, Module, Code;
        public int Severity;      // 0 info, 1 à surveiller, 2 grave
        public string Source;     // fournisseur + n° (pour les détails)
    }

    public static class Crashes
    {
        public static readonly string[][] Categories = {
            new[] { "bsod", "Écrans bleus" }, new[] { "coupure", "Arrêts brutaux" }, new[] { "appli", "Applis et jeux plantés" },
            new[] { "gel", "Applis figées" }, new[] { "gpu", "Carte graphique" }, new[] { "materiel", "Matériel" }, new[] { "disque", "Disques" } };

        public static string CatName(string c) { var x = Categories.FirstOrDefault(k => k[0] == c); return x == null ? c : x[1]; }

        // ================================================================== lecture

        /// <summary>Lit les journaux Système et Application des derniers jours. Erreurs de lecture ajoutées à errors.</summary>
        public static List<CrashEvent> Read(int days, List<string> errors)
        {
            var list = new List<CrashEvent>();
            long ms = (long)days * 86400000L;
            string time = " and TimeCreated[timediff(@SystemTime) <= " + ms + "]";
            string sys = "*[System[(" +
                "(Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting'] and EventID=1001)" +
                " or (Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41)" +
                " or (Provider[@Name='Display'] and EventID=4101)" +
                " or (Provider[@Name='nvlddmkm'] and (EventID=13 or EventID=14 or EventID=153))" +
                " or (Provider[@Name='amdkmdag'])" +
                " or (Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (EventID=1 or EventID=17 or EventID=18 or EventID=19 or EventID=47))" +
                " or (Provider[@Name='disk'] and (EventID=7 or EventID=11 or EventID=51 or EventID=153))" +
                " or (Provider[@Name='Ntfs'] and EventID=55)" +
                ")" + time + "]]";
            string app = "*[System[((Provider[@Name='Application Error'] and EventID=1000) or (Provider[@Name='Application Hang'] and EventID=1002))" + time + "]]";
            ReadLog("System", sys, list, errors);
            ReadLog("Application", app, list, errors);
            // un écran bleu laisse aussi un « arrêt brutal » (Kernel-Power 41) au redémarrage : on garde l'écran bleu
            var bsods = list.Where(e => e.Cat == "bsod" && e.Source.StartsWith("WER")).Select(e => e.When).ToList();
            list.RemoveAll(e => e.Source.StartsWith("Kernel-Power") && e.Cat == "bsod" && bsods.Any(b => Math.Abs((b - e.When).TotalMinutes) < 20));
            // quel disque ? (« disque 0 », « Harddisk0 ») → modèle et lettres
            if (list.Any(e => e.Cat == "disque"))
            {
                var names = DiskNames();
                foreach (var e in list.Where(x => x.Cat == "disque"))
                {
                    int n = DiskNumber(e.Detail);
                    string nm;
                    if (n >= 0 && names.TryGetValue(n, out nm)) { e.Module = nm; e.Title += " : " + nm; }
                }
            }
            return list.OrderByDescending(e => e.When).ToList();
        }

        public static int DiskNumber(string msg)
        {
            var m = Regex.Match(msg ?? "", @"Harddisk(\d+)|(?:disque|disk)\s+(\d+)", RegexOptions.IgnoreCase);
            if (!m.Success) return -1;
            return int.Parse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
        }

        /// <summary>Numéro de disque → « ST2000DX001 (D:) ».</summary>
        public static Dictionary<int, string> DiskNames()
        {
            var d = new Dictionary<int, string>();
            try
            {
                using (var s = new System.Management.ManagementObjectSearcher("SELECT DeviceID, Index, Model FROM Win32_DiskDrive"))
                    foreach (System.Management.ManagementObject disk in s.Get())
                    {
                        var letters = new List<string>();
                        try
                        {
                            foreach (System.Management.ManagementObject part in disk.GetRelated("Win32_DiskPartition"))
                                foreach (System.Management.ManagementObject ld in part.GetRelated("Win32_LogicalDisk"))
                                    letters.Add(Convert.ToString(ld["DeviceID"]));
                        }
                        catch { }
                        d[Convert.ToInt32(disk["Index"])] = Convert.ToString(disk["Model"]).Trim() + (letters.Count > 0 ? " (" + string.Join(" ", letters.OrderBy(x => x)) + ")" : "");
                    }
            }
            catch { }
            return d;
        }

        static void ReadLog(string log, string query, List<CrashEvent> list, List<string> errors)
        {
            try
            {
                using (var r = new EventLogReader(new EventLogQuery(log, PathType.LogName, query) { ReverseDirection = true }))
                {
                    int n = 0;
                    for (var rec = r.ReadEvent(); rec != null && n < 3000; rec = r.ReadEvent(), n++)
                        using (rec)
                        {
                            string[] props;
                            try { props = rec.Properties.Select(p => p.Value == null ? "" : Convert.ToString(p.Value, CultureInfo.InvariantCulture)).ToArray(); } catch { props = new string[0]; }
                            string msg = null;
                            try { msg = rec.FormatDescription(); } catch { }
                            var e = Parse(rec.ProviderName, rec.Id, props, msg);
                            if (e == null) continue;
                            e.When = rec.TimeCreated ?? DateTime.MinValue;
                            list.Add(e);
                        }
                }
            }
            catch (Exception ex) { errors.Add("journal " + log + " : " + ex.Message); }
        }

        // ================================================================== explication

        /// <summary>Transforme un événement brut en incident expliqué (null si on l'ignore).</summary>
        public static CrashEvent Parse(string provider, int id, string[] p, string msg)
        {
            Func<int, string> P = i => p != null && i < p.Length ? p[i] ?? "" : "";
            var e = new CrashEvent { Detail = Clean(msg), Source = ShortProvider(provider) + " " + id };
            switch (provider)
            {
                case "Microsoft-Windows-WER-SystemErrorReporting":
                    {
                        var m = Regex.Match(P(0) + " " + (msg ?? ""), @"0x([0-9a-fA-F]{8})");
                        uint code = m.Success ? uint.Parse(m.Groups[1].Value, NumberStyles.HexNumber) : 0;
                        Bugcheck(e, code);
                        var dump = p != null ? p.FirstOrDefault(x => x != null && x.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase)) : null;
                        if (dump != null) e.Detail = "Fichier de vidage : " + dump + "\n" + e.Detail;
                        return e;
                    }
                case "Microsoft-Windows-Kernel-Power":
                    {
                        long code; long.TryParse(P(0), out code);
                        if (code != 0) { Bugcheck(e, (uint)code); return e; }
                        e.Cat = "coupure"; e.Severity = 2;
                        e.Title = "Arrêt brutal : le PC s'est éteint ou a redémarré sans prévenir";
                        e.Explain = "Windows n'a pas pu s'arrêter proprement : coupure de courant, bouton maintenu enfoncé, PC figé qu'on a dû redémarrer, ou l'alimentation qui lâche sous la charge.";
                        e.Advice = "Si ça arrive en jeu sans que tu touches à rien : surchauffe ou alimentation trop juste (regarde « Mon PC » → Suivi en jeu), ou réglages d'overclocking trop poussés.";
                        return e;
                    }
                case "Display":
                    e.Cat = "gpu"; e.Severity = 1; e.Module = Regex.Match(msg ?? "", @"\b(\w+)\b(?= a cessé| stopped)").Value;
                    e.Title = "Le pilote de la carte graphique a planté puis est reparti";
                    e.Explain = "L'écran a pu devenir noir ou figer quelques secondes : Windows a relancé le pilote graphique qui ne répondait plus.";
                    e.Advice = "Mets à jour (ou réinstalle proprement) le pilote graphique, enlève l'overclocking de la carte, et vérifie sa température en jeu.";
                    return e;
                case "nvlddmkm":
                case "amdkmdag":
                    e.Cat = "gpu"; e.Severity = id == 153 ? 1 : 1;
                    e.Module = provider == "nvlddmkm" ? "pilote NVIDIA" : "pilote AMD";
                    e.Title = id == 153 ? "La carte graphique NVIDIA a été réinitialisée (elle ne répondait plus)" : "Erreur du " + e.Module;
                    e.Explain = "Le pilote de la carte graphique a signalé une erreur : souvent un jeu qui plante, un écran noir ou un retour au bureau.";
                    e.Advice = "Mets à jour le pilote graphique (« PC à Jour »), retire tout overclocking ou undervolting de la carte, et surveille sa température.";
                    return e;
                case "Microsoft-Windows-WHEA-Logger":
                    e.Cat = "materiel";
                    if (id == 17 || id == 47)
                    {
                        e.Severity = 0;
                        e.Title = id == 17 ? "Erreur matérielle corrigée (liaison PCIe)" : "Erreur mémoire corrigée";
                        e.Explain = "Le matériel a détecté une petite erreur et l'a corrigée tout seul. Sans conséquence si c'est rare.";
                        e.Advice = id == 17 ? "Si ça se répète beaucoup : mets à jour le BIOS et les pilotes du chipset ; c'est souvent la carte graphique ou un SSD NVMe." : "Si ça se répète : teste la RAM (outil « Diagnostic de mémoire Windows ») et enlève le profil XMP/EXPO pour voir.";
                    }
                    else
                    {
                        e.Severity = 2;
                        e.Title = "Erreur matérielle grave signalée par le processeur";
                        e.Explain = "Le processeur ou la carte mère a signalé une erreur qu'il n'a pas pu corriger. Ça mène souvent à un écran bleu WHEA.";
                        e.Advice = "Retire tout overclocking (processeur, RAM/XMP), mets à jour le BIOS, vérifie les températures. Si ça continue : processeur ou alimentation à faire tester.";
                    }
                    return e;
                case "disk":
                    e.Cat = "disque"; e.Severity = id == 153 ? 1 : 2;
                    e.Title = id == 7 ? "Secteur défectueux sur un disque" : id == 51 ? "Erreur d'écriture d'un disque" : id == 11 ? "Erreur de contrôleur de disque" : "Un disque a mis trop de temps à répondre";
                    e.Explain = id == 153 ? "Windows a dû réessayer une lecture ou une écriture : le disque (ou son câble) répond mal par moments. Ça peut causer des micro-gels." : "Le disque a du mal à lire ou écrire certaines zones : risque de perte de fichiers.";
                    e.Advice = "Sauvegarde ce qui compte sur ce disque, vérifie son état de santé (« Mon PC » montre la santé des disques), et rebranche ou change son câble SATA.";
                    return e;
                case "Ntfs":
                    e.Cat = "disque"; e.Severity = 2;
                    e.Title = "Système de fichiers abîmé sur un disque";
                    e.Explain = "La structure du disque est endommagée (souvent après un arrêt brutal).";
                    e.Advice = "Dans l'invite de commandes en administrateur : chkdsk X: /f (X = la lettre du disque), puis redémarre.";
                    return e;
                case "Application Error":
                    {
                        e.Cat = "appli"; e.Severity = 1;
                        e.App = P(0); e.Module = P(3); e.Code = NormCode(P(6)); e.AppPath = P(10);
                        e.Title = Pretty(e.App) + " a planté";
                        string why = ModuleHint(e.Module), code = CodeHint(e.Code);
                        if (why == null && string.Equals(e.Module, e.App, StringComparison.OrdinalIgnoreCase)) why = "Le plantage vient du programme lui-même (un bug du jeu ou d'un de ses mods).";
                        e.Explain = (why ?? "Le plantage vient de « " + e.Module + " ».") + (code != null ? " " + code : "");
                        e.Advice = ModuleAdvice(e.Module) ?? "Si ça se répète : mets le jeu ou l'appli à jour, vérifie ses fichiers (Steam : Propriétés → Fichiers installés → Vérifier), et mets à jour le pilote graphique.";
                        return e;
                    }
                case "Application Hang":
                    e.Cat = "gel"; e.Severity = 0;
                    e.App = P(0);
                    e.AppPath = p != null ? p.FirstOrDefault(x => x != null && x.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && x.Contains("\\")) : null;
                    e.Title = Pretty(e.App) + " ne répondait plus et a été fermé";
                    e.Explain = "La fenêtre était figée (« Ne répond pas ») et elle a été fermée, par toi ou par Windows.";
                    e.Advice = "Une fois de temps en temps, ce n'est rien. Si c'est souvent : manque de mémoire, disque saturé, ou mise à jour de l'appli.";
                    return e;
            }
            return null;
        }

        static string ShortProvider(string p)
        {
            if (p == null) return "?";
            if (p.StartsWith("Microsoft-Windows-")) p = p.Substring(18);
            return p;
        }

        static string Clean(string msg)
        {
            if (string.IsNullOrWhiteSpace(msg)) return "";
            msg = Regex.Replace(msg.Trim(), @"\r?\n\s*\r?\n", "\n");
            return msg.Length > 900 ? msg.Substring(0, 900) + "…" : msg;
        }

        public static string NormCode(string c)
        {
            c = (c ?? "").Trim().ToLowerInvariant();
            if (c.StartsWith("0x")) c = c.Substring(2);
            uint v;
            if (uint.TryParse(c, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return "0x" + v.ToString("x8");
            long d;
            if (long.TryParse(c, out d)) return "0x" + ((uint)d).ToString("x8");
            return c;
        }

        /// <summary>« RustClient.exe » → « RustClient ».</summary>
        public static string Pretty(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return "Un programme";
            return exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe.Substring(0, exe.Length - 4) : exe;
        }

        // ------------------------------------------------------------------ écrans bleus

        static readonly Dictionary<uint, string[]> Bugchecks = new Dictionary<uint, string[]>
        {
            { 0x0A, new[] { "IRQL_NOT_LESS_OR_EQUAL", "Un pilote a accédé à la mémoire au mauvais moment.", "Souvent un pilote (réseau, son, carte graphique) ou la RAM. Mets les pilotes à jour, enlève le profil XMP/EXPO de la RAM pour tester." } },
            { 0xD1, new[] { "DRIVER_IRQL_NOT_LESS_OR_EQUAL", "Un pilote a accédé à une zone mémoire interdite.", "Presque toujours un pilote : réseau (Wi-Fi, Realtek, Killer) en tête. Mets-le à jour depuis le site du fabricant." } },
            { 0x1A, new[] { "MEMORY_MANAGEMENT", "Windows a trouvé une erreur dans la gestion de la mémoire.", "Souvent la RAM : enlève l'XMP/EXPO, puis teste-la (Diagnostic de mémoire Windows ou MemTest86)." } },
            { 0x1E, new[] { "KMODE_EXCEPTION_NOT_HANDLED", "Un pilote a fait une erreur que Windows n'a pas pu rattraper.", "Mets à jour les pilotes récemment installés ; si ça a commencé après une installation, désinstalle-la." } },
            { 0x3B, new[] { "SYSTEM_SERVICE_EXCEPTION", "Un pilote ou un composant de Windows a planté.", "Souvent le pilote graphique ou un antivirus. Mets à jour le pilote graphique et Windows." } },
            { 0x50, new[] { "PAGE_FAULT_IN_NONPAGED_AREA", "Accès à une adresse mémoire qui n'existe pas.", "RAM instable (XMP/EXPO) ou pilote défectueux. Teste sans XMP, puis la RAM." } },
            { 0x7E, new[] { "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", "Un pilote a planté.", "Mets à jour les pilotes, en commençant par la carte graphique et le chipset." } },
            { 0x1000007E, new[] { "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", "Un pilote a planté.", "Mets à jour les pilotes, en commençant par la carte graphique et le chipset." } },
            { 0x7F, new[] { "UNEXPECTED_KERNEL_MODE_TRAP", "Le processeur a rencontré une erreur grave.", "Overclocking trop poussé ou surchauffe ; parfois la RAM." } },
            { 0x9F, new[] { "DRIVER_POWER_STATE_FAILURE", "Un pilote n'a pas suivi la mise en veille ou le réveil.", "Mets à jour les pilotes (souvent réseau ou carte graphique) ; désactive le démarrage rapide pour tester." } },
            { 0xC2, new[] { "BAD_POOL_CALLER", "Un pilote a mal utilisé la mémoire.", "Un pilote récent ou un antivirus. Mets-les à jour ou désinstalle le dernier installé." } },
            { 0x19, new[] { "BAD_POOL_HEADER", "La mémoire utilisée par les pilotes est abîmée.", "Pilote défectueux ou RAM. Teste la RAM et mets les pilotes à jour." } },
            { 0xEF, new[] { "CRITICAL_PROCESS_DIED", "Un processus indispensable de Windows s'est arrêté.", "Fichiers de Windows abîmés ou disque en mauvais état : lance « sfc /scannow » en administrateur et vérifie la santé du disque." } },
            { 0x101, new[] { "CLOCK_WATCHDOG_TIMEOUT", "Un cœur du processeur ne répondait plus.", "Overclocking ou undervolting du processeur trop poussé, ou BIOS à mettre à jour." } },
            { 0x116, new[] { "VIDEO_TDR_FAILURE", "La carte graphique ne répondait plus et Windows n'a pas réussi à relancer son pilote.", "Pilote graphique à réinstaller proprement, overclocking de la carte à enlever, température et alimentation à vérifier." } },
            { 0x117, new[] { "VIDEO_TDR_TIMEOUT_DETECTED", "La carte graphique ne répondait plus.", "Pilote graphique à mettre à jour, overclocking de la carte à enlever." } },
            { 0x119, new[] { "VIDEO_SCHEDULER_INTERNAL_ERROR", "Le gestionnaire de la carte graphique a fait une erreur.", "Pilote graphique à réinstaller proprement." } },
            { 0x124, new[] { "WHEA_UNCORRECTABLE_ERROR", "Le matériel a signalé une erreur grave (processeur, RAM ou alimentation).", "Enlève tout overclocking et l'XMP/EXPO, mets à jour le BIOS, vérifie les températures. Si ça continue : alimentation ou processeur." } },
            { 0x133, new[] { "DPC_WATCHDOG_VIOLATION", "Un pilote a bloqué le système trop longtemps.", "Souvent le pilote d'un SSD, du stockage (SATA/NVMe) ou du son. Mets à jour le firmware du SSD et les pilotes du chipset." } },
            { 0x139, new[] { "KERNEL_SECURITY_CHECK_FAILURE", "Windows a détecté une donnée corrompue dans le cœur du système.", "Pilote incompatible ou RAM. Mets à jour les pilotes, teste la RAM." } },
            { 0x13A, new[] { "KERNEL_MODE_HEAP_CORRUPTION", "La mémoire du cœur de Windows est abîmée.", "Souvent le pilote graphique : réinstalle-le proprement." } },
            { 0x154, new[] { "UNEXPECTED_STORE_EXCEPTION", "Erreur en lisant la mémoire compressée ou le disque.", "Vérifie la santé du disque système et mets à jour son firmware." } },
            { 0x7A, new[] { "KERNEL_DATA_INPAGE_ERROR", "Windows n'a pas pu relire des données depuis le disque.", "Disque ou câble en mauvais état : vérifie sa santé, sauvegarde tes fichiers." } },
            { 0x77, new[] { "KERNEL_STACK_INPAGE_ERROR", "Windows n'a pas pu relire des données depuis le disque.", "Disque ou câble en mauvais état : vérifie sa santé, sauvegarde tes fichiers." } },
            { 0xC000021A, new[] { "WINLOGON_FATAL_ERROR", "Un composant clé de la session Windows s'est arrêté.", "Fichiers de Windows abîmés : « sfc /scannow » en administrateur." } },
        };

        public static void Bugcheck(CrashEvent e, uint code)
        {
            e.Cat = "bsod"; e.Severity = 2; e.Code = "0x" + code.ToString("x8");
            string[] b;
            if (Bugchecks.TryGetValue(code, out b))
            {
                e.Title = "Écran bleu : " + b[0];
                e.Explain = b[1]; e.Advice = b[2];
            }
            else
            {
                e.Title = "Écran bleu (code " + e.Code + ")";
                e.Explain = "Windows s'est arrêté pour éviter d'abîmer quelque chose.";
                e.Advice = "Cherche le code " + e.Code + " sur Internet ; mets à jour les pilotes et Windows, et enlève tout overclocking.";
            }
        }

        // ------------------------------------------------------------------ applis

        public static string CodeHint(string code)
        {
            switch (code)
            {
                case "0xc0000005": return "(lecture d'une zone mémoire interdite : bug du programme, d'un mod, d'un overlay ou du pilote graphique)";
                case "0xc0000409": return "(le programme s'est arrêté lui-même en détectant une erreur ; souvent un overlay, un mod ou un anti-triche)";
                case "0xc0000374": return "(mémoire du programme abîmée)";
                case "0xe0434352": return "(erreur d'un programme .NET)";
                case "0x80000003": return "(arrêt volontaire du programme sur une erreur interne)";
                case "0xc000001d": return "(instruction refusée par le processeur : overclocking instable, ou processeur trop ancien pour ce jeu)";
                case "0xc0000096": return "(instruction privilégiée refusée)";
                case "0xc00000fd": return "(dépassement de pile : bug du programme)";
                case "0xc0000142": return "(le programme n'a pas pu démarrer : fichiers manquants ou Visual C++ à réinstaller)";
                case "0xc0000417": return "(paramètre invalide dans le programme)";
                case "0xc000041d": return "(erreur dans un rappel du programme : souvent un overlay ou un mod)";
                case "0xc0000602": return "(arrêt immédiat demandé par le programme)";
                case "0xe06d7363": return "(erreur C++ non rattrapée dans le programme)";
            }
            return null;
        }

        static readonly string[][] Modules = {
            new[] { "nvwgf2um", "le pilote graphique NVIDIA (DirectX)", "Mets à jour (ou réinstalle proprement) le pilote NVIDIA, et retire l'overclocking de la carte." },
            new[] { "nvoglv", "le pilote graphique NVIDIA (OpenGL)", "Mets à jour (ou réinstalle proprement) le pilote NVIDIA." },
            new[] { "nvlddmkm", "le pilote graphique NVIDIA", "Mets à jour (ou réinstalle proprement) le pilote NVIDIA." },
            new[] { "nvgpucomp", "le compilateur de shaders NVIDIA", "Mets à jour le pilote NVIDIA et vide le cache de shaders du jeu." },
            new[] { "amdxx", "le pilote graphique AMD", "Mets à jour (ou réinstalle proprement) le pilote AMD." },
            new[] { "atiumd", "le pilote graphique AMD", "Mets à jour (ou réinstalle proprement) le pilote AMD." },
            new[] { "atidxx", "le pilote graphique AMD", "Mets à jour (ou réinstalle proprement) le pilote AMD." },
            new[] { "igxelpicd", "le pilote graphique Intel", "Mets à jour le pilote graphique Intel." },
            new[] { "igd", "le pilote graphique Intel", "Mets à jour le pilote graphique Intel." },
            new[] { "d3d11", "DirectX 11", "Mets à jour le pilote graphique ; si ça continue, essaie le jeu en DirectX 12 ou Vulkan." },
            new[] { "d3d12", "DirectX 12", "Mets à jour le pilote graphique ; si ça continue, essaie le jeu en DirectX 11." },
            new[] { "dxgi", "DirectX", "Mets à jour le pilote graphique." },
            new[] { "vulkan-1", "Vulkan", "Mets à jour le pilote graphique." },
            new[] { "gameoverlayrenderer", "l'overlay Steam", "Désactive l'overlay Steam pour ce jeu (Propriétés → Général)." },
            new[] { "discordhook", "l'overlay Discord", "Désactive l'overlay de Discord (Paramètres → Overlay de jeu)." },
            new[] { "rtsshooks", "RivaTuner / MSI Afterburner", "Ferme RivaTuner (l'affichage des FPS de MSI Afterburner) ou ajoute une exception pour ce jeu." },
            new[] { "owclient", "Overwolf", "Ferme Overwolf ou désactive-le pour ce jeu." },
            new[] { "nvspcap", "l'overlay NVIDIA (ShadowPlay)", "Désactive l'overlay NVIDIA (application NVIDIA → Paramètres)." },
            new[] { "mono-2.0", "le moteur Unity (souvent un mod)", "Si le jeu a des mods (BepInEx, Oxide…), enlève le dernier ajouté ; sinon vérifie les fichiers du jeu." },
            new[] { "unityplayer", "le moteur Unity du jeu", "Vérifie les fichiers du jeu (Steam : Propriétés → Fichiers installés) et mets à jour le pilote graphique." },
            new[] { "gameassembly", "le code du jeu", "Bug du jeu : vérifie ses fichiers et attends un correctif ; enlève les mods s'il en a." },
            new[] { "ucrtbase", "les bibliothèques de Windows (C++)", "Bug du programme le plus souvent ; réinstaller « Visual C++ Redistributable » peut aider." },
            new[] { "vcruntime", "les bibliothèques Visual C++", "Réinstalle « Visual C++ Redistributable » (x64 et x86) depuis le site de Microsoft." },
            new[] { "msvcp", "les bibliothèques Visual C++", "Réinstalle « Visual C++ Redistributable » (x64 et x86) depuis le site de Microsoft." },
            new[] { "clr.dll", "le moteur .NET", "Mets à jour le programme ; réinstaller .NET Framework peut aider." },
            new[] { "coreclr", "le moteur .NET", "Mets à jour le programme." },
            new[] { "xinput", "la gestion des manettes", "Débranche les manettes et accessoires, puis réessaie." },
            new[] { "easyanticheat", "l'anti-triche EasyAntiCheat", "Répare EasyAntiCheat (dossier du jeu → EasyAntiCheat → EasyAntiCheat_Setup.exe → Réparer)." },
            new[] { "beclient", "l'anti-triche BattlEye", "Réinstalle BattlEye depuis le dossier du jeu, ou vérifie les fichiers du jeu." },
        };

        public static string ModuleHint(string module)
        {
            if (string.IsNullOrEmpty(module)) return null;
            var m = module.ToLowerInvariant();
            if (m == "unknown" || m == "inconnu") return "Le plantage ne pointe vers aucun fichier précis (souvent un overlay ou un anti-triche qui s'est glissé dans le jeu).";
            foreach (var x in Modules) if (m.StartsWith(x[0])) return "Le plantage vient de " + x[1] + " (" + module + ").";
            if (m == "ntdll.dll" || m == "kernelbase.dll" || m == "kernel32.dll") return "Le plantage passe par Windows (" + module + "), mais la vraie cause est en général le programme lui-même, un mod ou un overlay.";
            return null;
        }

        static string ModuleAdvice(string module)
        {
            if (string.IsNullOrEmpty(module)) return null;
            var m = module.ToLowerInvariant();
            foreach (var x in Modules) if (m.StartsWith(x[0])) return x[2];
            return null;
        }

        // ================================================================== résumé

        /// <summary>Les programmes qui plantent le plus, avec la cause la plus fréquente.</summary>
        public static List<string> TopApps(List<CrashEvent> list)
        {
            return list.Where(e => e.Cat == "appli" && !string.IsNullOrEmpty(e.App))
                .GroupBy(e => e.App.ToLowerInvariant())
                .Where(g => g.Count() >= 2)
                .OrderByDescending(g => g.Count())
                .Take(5)
                .Select(g =>
                {
                    var mod = g.GroupBy(e => (e.Module ?? "").ToLowerInvariant()).OrderByDescending(x => x.Count()).First();
                    var hint = ModuleHint(mod.First().Module);
                    return Pretty(g.First().App) + " : " + g.Count() + " plantages" + (hint != null ? " — " + char.ToLower(hint[0]) + hint.Substring(1) : "");
                })
                .ToList();
        }

        /// <summary>Fichiers de vidage des écrans bleus (C:\Windows\Minidump), s'ils sont lisibles.</summary>
        public static List<FileInfo> Minidumps()
        {
            try
            {
                var d = new DirectoryInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Minidump"));
                return d.Exists ? d.GetFiles("*.dmp").OrderByDescending(f => f.LastWriteTime).ToList() : new List<FileInfo>();
            }
            catch { return null; }
        }
    }
}
