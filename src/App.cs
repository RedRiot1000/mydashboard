using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Markup;

namespace MyDashboard
{
    public static class Program
    {
        const string PipeName = "MyDashboard.Instance.v1";
        static Mutex mutex;

        [STAThread]
        public static void Main(string[] args)
        {
            // Coffre-fort : lancé par le navigateur comme hôte de l'extension (messagerie native) — rien d'autre ne démarre
            if (CoffreApp.Bridge.IsHostLaunch(args)) { Environment.Exit(CoffreApp.Bridge.RunHost(args)); return; }
            // .NET Framework : forcer TLS 1.2 (+ 1.3 si dispo) pour GitHub et les services en ligne
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)(3072 | 12288); }
            catch { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; }

            // les DLL de LibreHardwareMonitor (capteurs de Mon PC) sont rangées dans l'exe
            MonPcApp.EmbeddedLibs.Install();
            // Mon PC : lecteur de capteurs (lancé en administrateur par la tâche planifiée), activation / désactivation, test
            if (args.Contains(MonPcApp.Sensors.HelperFlag)) { Environment.Exit(MonPcApp.Sensors.RunHelper()); return; }
            if (args.Contains(MonPcApp.Sensors.ActivateFlag)) { Environment.Exit(MonPcApp.Sensors.RunActivate()); return; }
            if (args.Contains(MonPcApp.Sensors.DeactivateFlag)) { Environment.Exit(MonPcApp.Sensors.RunDeactivate()); return; }
            // désinstallation, partie administrateur
            int unF = Array.IndexOf(args, Uninstall.FinishFlag);
            if (unF >= 0 && unF + 1 < args.Length) { Environment.Exit(Uninstall.Finish(args[unF + 1])); return; }
            int unA = Array.IndexOf(args, Uninstall.AdminFlag);
            if (unA >= 0 && unA + 1 < args.Length) { Environment.Exit(Uninstall.AdminMain(args[unA + 1])); return; }
            // Trafic réseau : lecteur administrateur (tâche planifiée), autorisation, test
            if (args.Contains(TraficApp.Traffic.HelperFlag)) { Environment.Exit(TraficApp.Traffic.RunHelper()); return; }
            if (args.Contains(TraficApp.Traffic.ActivateFlag)) { Environment.Exit(TraficApp.Traffic.RunActivate()); return; }
            if (args.Contains(TraficApp.Traffic.DeactivateFlag)) { Environment.Exit(TraficApp.Traffic.RunDeactivate()); return; }
            // Serveurs : Ctrl+C dans la console d'un serveur, pare-feu (administrateur), faux serveur et tests
            if (args.Contains(ServeursApp.Servers.CtrlCFlag)) { Environment.Exit(ServeursApp.Servers.RunCtrlC(args)); return; }
            if (args.Contains(ServeursApp.ConsoleTyper.Flag)) { Environment.Exit(ServeursApp.ConsoleTyper.Run(args)); return; }
            if (args.Contains(FormatageApp.Admin.Flag)) { Environment.Exit(FormatageApp.Admin.Run(args)); return; }
            int fmt = Array.IndexOf(args, "--formatage-test");
            if (fmt >= 0 && fmt + 2 < args.Length) { FormatageApp.SelfTest.Run(args[fmt + 1], args[fmt + 2], args.Contains("--admin")); return; }
            if (args.Contains(CoffreApp.Mobile.FirewallFlag)) { Environment.Exit(CoffreApp.Mobile.RunFirewall()); return; }
            if (args.Contains(ColisApp.PhoneShare.FirewallFlag)) { Environment.Exit(ColisApp.PhoneShare.RunFirewall()); return; }
            if (args.Contains(ServeursApp.Servers.FirewallFlag)) { Environment.Exit(ServeursApp.Servers.RunFirewall(args)); return; }
            if (args.Contains(ServeursApp.Servers.FakeFlag)) { Environment.Exit(ServeursApp.Servers.RunFake(args)); return; }
            int svr = Array.IndexOf(args, "--serveurs-vrai");
            if (svr >= 0 && svr + 3 < args.Length) { ServeursApp.SelfTest.RealRun(args[svr + 1], args[svr + 2], args[svr + 3]); return; }
            int mde = Array.IndexOf(args, "--mods-essai");
            if (mde >= 0 && mde + 1 < args.Length) { ServeursApp.SelfTest.ModsTry(args[mde + 1], mde + 2 < args.Length ? args[mde + 2] : null); return; }
            int bxe = Array.IndexOf(args, "--box-essai");
            if (bxe >= 0 && bxe + 1 < args.Length) { ServeursApp.SelfTest.BoxTry(args[bxe + 1]); return; }
            int syt = Array.IndexOf(args, "--systeme-test");
            if (syt >= 0 && syt + 1 < args.Length) { SystemeApp.SelfTest.Run(args[syt + 1]); return; }
            int cpl = Array.IndexOf(args, "--capture-plus-test");
            if (cpl >= 0 && cpl + 2 < args.Length) { CaptureApp.PlusTest.Run(args[cpl + 1], args[cpl + 2]); return; }
            int imt = Array.IndexOf(args, "--images-test");
            if (imt >= 0 && imt + 2 < args.Length) { CaptureApp.ShotsTest.Run(args[imt + 1], args[imt + 2]); return; }
            int anr = Array.IndexOf(args, "--annotate-render");
            if (anr >= 0 && anr + 1 < args.Length) { CaptureApp.ShotsTest.Render(args[anr + 1]); return; }
            int ctel = Array.IndexOf(args, "--coffre-tel-test");
            if (ctel >= 0 && ctel + 2 < args.Length) { CoffreApp.MobileTest.Run(args[ctel + 1], args[ctel + 2]); return; }
            int cpont = Array.IndexOf(args, "--coffre-pont-test");
            if (cpont >= 0 && cpont + 2 < args.Length) { CoffreApp.BridgeTest.Run(args[cpont + 1], args[cpont + 2]); return; }
            int cft = Array.IndexOf(args, "--coffre-test");
            if (cft >= 0 && cft + 2 < args.Length) { CoffreApp.CoffreTest.Run(args[cft + 1], args[cft + 2]); return; }
            int mtg = Array.IndexOf(args, "--montage-test");
            if (mtg >= 0 && mtg + 2 < args.Length) { CaptureApp.MontageTest.Run(args[mtg + 1], args[mtg + 2]); return; }
            int ent = Array.IndexOf(args, "--enregistreur-test");
            if (ent >= 0 && ent + 2 < args.Length) { CaptureApp.SelfTest.Run(args[ent + 1], args[ent + 2]); return; }
            int sme = Array.IndexOf(args, SanteApp.Health.Flag);
            if (sme >= 0 && sme + 1 < args.Length) { SanteApp.Health.ElevatedMain(args[sme + 1]); return; }
            int tlt = Array.IndexOf(args, "--telephone-test");
            if (tlt >= 0 && tlt + 2 < args.Length) { ColisApp.PhoneTest.Run(args[tlt + 1], args[tlt + 2]); return; }
            int bat = Array.IndexOf(args, "--batteries-test");
            if (bat >= 0 && bat + 1 < args.Length) { BatteriesApp.SelfTest.Run(args[bat + 1]); return; }
            int unTest = Array.IndexOf(args, "--desinstaller-test");
            if (unTest >= 0 && unTest + 2 < args.Length) { UninstallTest.Run(args[unTest + 1], args[unTest + 2]); return; }
            int sgTest = Array.IndexOf(args, "--signature-test");
            if (sgTest >= 0 && sgTest + 1 < args.Length) { Sign.Test(args[sgTest + 1], sgTest + 2 < args.Length ? args[sgTest + 2] : null); return; }
            int sgn = Array.IndexOf(args, "--signer");
            if (sgn >= 0 && sgn + 4 < args.Length) { Environment.ExitCode = Sign.RunSign(args[sgn + 1], args[sgn + 2], args[sgn + 3], args[sgn + 4]); return; }
            int liTest = Array.IndexOf(args, "--legerete-test");
            if (liTest >= 0 && liTest + 1 < args.Length) { LightTest.Run(args[liTest + 1]); return; }
            int caTest = Array.IndexOf(args, "--emporter-test");
            if (caTest >= 0 && caTest + 2 < args.Length) { CarryTest.Run(args[caTest + 1], args[caTest + 2]); return; }
            int bwTest = Array.IndexOf(args, "--bienvenue-test");
            if (bwTest >= 0 && bwTest + 1 < args.Length) { WelcomeTest.Run(args[bwTest + 1]); return; }
            int srTest = Array.IndexOf(args, "--recherche-partout-test");
            if (srTest >= 0 && srTest + 1 < args.Length) { SearchTest.Run(args[srTest + 1]); return; }
            int styTest = Array.IndexOf(args, "--styles-test");
            if (styTest >= 0 && styTest + 1 < args.Length) { SkinTest.Run(args[styTest + 1]); return; }
            int animTest = Array.IndexOf(args, "--animations-test");
            if (animTest >= 0 && animTest + 1 < args.Length) { AnimTest.Run(args[animTest + 1], animTest + 2 < args.Length ? args[animTest + 2] : null); return; }
            int autoTest = Array.IndexOf(args, "--automate-test");
            if (autoTest >= 0 && autoTest + 1 < args.Length) { AutomateApp.AutoTest.Run(args[autoTest + 1]); return; }
            int regieTest = Array.IndexOf(args, "--regie-test");
            if (regieTest >= 0 && regieTest + 1 < args.Length) { RegieApp.RegieTest.Run(args[regieTest + 1]); return; }
            int sct = Array.IndexOf(args, "--securite-test");
            if (sct >= 0 && sct + 2 < args.Length) { SecurityTest.Run(args[sct + 1], args[sct + 2]); return; }
            int sft = Array.IndexOf(args, "--fichiers-surs-test");
            if (sft >= 0 && sft + 2 < args.Length) { SafeFileTest.Run(args[sft + 1], args[sft + 2]); return; }
            int rct = Array.IndexOf(args, "--raccourcis-test");
            if (rct >= 0 && rct + 1 < args.Length) { HotkeysTest.Run(args[rct + 1]); return; }
            int sgl = Array.IndexOf(args, "--suggestions-live");
            if (sgl >= 0 && sgl + 1 < args.Length) { SuggestionsApp.LiveTest.Run(args[sgl + 1]); return; }
            int sgt = Array.IndexOf(args, "--suggestions-test");
            if (sgt >= 0 && sgt + 1 < args.Length) { SuggestionsApp.SelfTest.Run(args[sgt + 1]); return; }
            int dbt = Array.IndexOf(args, "--debit-test");
            if (dbt >= 0 && dbt + 1 < args.Length) { TraficApp.QualityTest.RunSpeed(args[dbt + 1]); return; }
            int qut = Array.IndexOf(args, "--qualite-test");
            if (qut >= 0 && qut + 1 < args.Length) { TraficApp.QualityTest.Run(args[qut + 1]); return; }
            int gnt = Array.IndexOf(args, "--gamenet-test");
            if (gnt >= 0 && gnt + 1 < args.Length) { TraficApp.GameNetTest.Run(args[gnt + 1]); return; }
            int dgt = Array.IndexOf(args, "--pc-diag-test");
            if (dgt >= 0 && dgt + 1 < args.Length) { PcAJourApp.DiagTest.Run(args[dgt + 1]); return; }
            int fig = Array.IndexOf(args, "--pc-fige-test");
            if (fig >= 0 && fig + 1 < args.Length) { PcAJourApp.Freeze.Test(args[fig + 1]); return; }
            int sat = Array.IndexOf(args, "--sante-test");
            if (sat >= 0 && sat + 1 < args.Length) { SanteApp.SelfTest.Run(args[sat + 1]); return; }
            int vet = Array.IndexOf(args, "--veille-test");
            if (vet >= 0 && vet + 1 < args.Length) { VeilleApp.SelfTest.Run(args[vet + 1], vet + 2 < args.Length ? args[vet + 2] : null); return; }
            int rsh = Array.IndexOf(args, "--recherche-test");
            if (rsh >= 0 && rsh + 2 < args.Length) { FichiersApp.SearchTest.Run(args[rsh + 1], args[rsh + 2], rsh + 3 < args.Length ? args[rsh + 3] : null); return; }
            int fit = Array.IndexOf(args, "--fichiers-test");
            if (fit >= 0 && fit + 1 < args.Length) { FichiersApp.SelfTest.Run(args[fit + 1]); return; }
            int mvr = Array.IndexOf(args, "--mods-vrai");
            if (mvr >= 0 && mvr + 3 < args.Length) { ServeursApp.SelfTest.ModsReal(args[mvr + 1], args[mvr + 2], args[mvr + 3]); return; }
            int fba = Array.IndexOf(args, "--freebox-autoriser");
            if (fba >= 0 && fba + 1 < args.Length) { ServeursApp.SelfTest.FreeboxAuth(args[fba + 1]); return; }
            int bxt = Array.IndexOf(args, "--box-test");
            if (bxt >= 0 && bxt + 1 < args.Length) { ServeursApp.SelfTest.BoxTest(args[bxt + 1]); return; }
            int svt = Array.IndexOf(args, "--serveurs-test");
            if (svt >= 0 && svt + 1 < args.Length) { ServeursApp.SelfTest.Run(args[svt + 1]); return; }
            int trt = Array.IndexOf(args, "--trafic-test");
            if (trt >= 0 && trt + 1 < args.Length) { TraficApp.Traffic.SelfTest(args[trt + 1], args.Contains("--reseau")); return; }
            int sut = Array.IndexOf(args, "--suivi-test");
            if (sut >= 0 && sut + 1 < args.Length) { MonPcApp.TempRecorder.SelfTest(args[sut + 1]); return; }
            int sur = Array.IndexOf(args, "--suivi-record");
            if (sur >= 0 && sur + 2 < args.Length) { MonPcApp.TempRecorder.RecordFor(int.Parse(args[sur + 1]), "Test", args[sur + 2]); return; }
            int cpt = Array.IndexOf(args, "--capteurs-test");
            if (cpt >= 0 && cpt + 1 < args.Length) { MonPcApp.Sensors.SelfTest(args[cpt + 1]); return; }
            // --pcajour-do … : processus administrateur qui installe les mises à jour de PC à Jour (pas d'instance unique)
            // --disque-admin travail.json : retire le registre orphelin et les périphériques fantômes choisis dans le Nettoyeur (administrateur)
            if (args.Contains(DisqueApp.RegClean.AdminFlag)) { DisqueApp.RegClean.RunAdmin(args); return; }
            int ctt = Array.IndexOf(args, "--carnet-test");
            if (ctt >= 0 && ctt + 1 < args.Length) { NotesApp.CarnetTest.Run(args[ctt + 1]); return; }
            int ntt = Array.IndexOf(args, "--notes-test");
            if (ntt >= 0 && ntt + 1 < args.Length) { NotesApp.BoardView.SelfTest(args[ntt + 1]); return; }
            int rgt = Array.IndexOf(args, "--registre-test");
            if (rgt >= 0 && rgt + 1 < args.Length) { DisqueApp.RegClean.SelfTest(args[rgt + 1]); return; }
            if (args.Contains(PcAJourApp.AdminRun.Flag)) { PcAJourApp.AdminRun.Run(args.ToList()); return; }
            // tests de Garage sans fenêtre
            if (args.Contains("--garage-selftest") || args.Contains("--garage-scan") || args.Contains("--garage-saves-test")) { GarageApp.GarageModule.TestMain(args); return; }
            // test de l'analyse de « Pourquoi ça lag ? » sans fenêtre
            int rt = Array.IndexOf(args, "--rustdiag-selftest");
            if (rt >= 0 && rt + 1 < args.Length) { RustDiagApp.RustDiagModule.SelfTest(args[rt + 1]); return; }
            // « Vérifier maintenant » + deux mesures réelles, sans fenêtre (lecture seule)
            int lht = Array.IndexOf(args, "--lag-historique-test");
            if (lht >= 0 && lht + 2 < args.Length) { RustDiagApp.HistoryTest.Run(args[lht + 1], args[lht + 2]); return; }
            int lt = Array.IndexOf(args, "--lag-test");
            if (lt >= 0 && lt + 1 < args.Length) { RustDiagApp.RustDiagModule.LagTest(args[lt + 1]); return; }

            // mesure du Nettoyeur sans fenêtre (lecture seule, rien n'est supprimé)
            int nt = Array.IndexOf(args, "--nettoyeur-test");
            if (nt >= 0 && nt + 1 < args.Length) { DisqueApp.Cleaner.SelfTest(args[nt + 1]); return; }
            int ct = Array.IndexOf(args, "--capture-test");
            if (ct >= 0 && ct + 1 < args.Length) { ColisApp.Capture.SelfTest(args[ct + 1]); return; }
            int co = Array.IndexOf(args, "--capture-overlay-render");
            if (co >= 0 && co + 2 < args.Length) { ColisApp.CaptureOverlay.RenderDemo(args[co + 1], args[co + 2] == "fenetre"); return; }
            int dt = Array.IndexOf(args, "--doublons-test");
            if (dt >= 0 && dt + 2 < args.Length) { DisqueApp.Dupes.SelfTest(args[dt + 1], args[dt + 2]); return; }
            int dm = Array.IndexOf(args, "--doublons-mesure");
            if (dm >= 0 && dm + 2 < args.Length) { DisqueApp.Dupes.Measure(args[dm + 1], args.Skip(dm + 2).ToList(), 1L << 20); return; }
            int sa = Array.IndexOf(args, PcAJourApp.Startup.AdminFlag);
            if (sa >= 0) { Environment.Exit(PcAJourApp.Startup.RunAdmin(args.Skip(sa + 1).ToArray())); return; }
            int st = Array.IndexOf(args, "--demarrage-test");
            if (st >= 0 && st + 1 < args.Length) { PcAJourApp.Startup.SelfTest(args[st + 1]); return; }
            int ut = Array.IndexOf(args, "--desinstall-test");
            if (ut >= 0 && ut + 1 < args.Length) { PcAJourApp.Programs.SelfTest(args[ut + 1]); return; }
            // Mon PC : processus administrateur qui lit la santé des disques, et test sans fenêtre
            if (args.Contains(MonPcApp.Specs.AdminFlag)) { Environment.Exit(MonPcApp.Specs.RunAdmin()); return; }
            int mpt = Array.IndexOf(args, "--monpc-test");
            if (mpt >= 0 && mpt + 1 < args.Length) { MonPcApp.Specs.SelfTest(args[mpt + 1]); return; }
            int netTest = Array.IndexOf(args, "--reseau-test");
            if (netTest >= 0 && netTest + 1 < args.Length) { PcAJourApp.NetCheck.SelfTest(args[netTest + 1], Array.IndexOf(args, "--debit") >= 0); return; }
            int vt = Array.IndexOf(args, "--video-test");
            if (vt >= 0 && vt + 3 < args.Length) { ColisApp.Video.SelfTest(args, vt); return; }
            int nb = Array.IndexOf(args, "--nettoyeur-bac");
            if (nb >= 0 && nb + 2 < args.Length) { DisqueApp.Cleaner.SandboxTest(args[nb + 1], args[nb + 2]); return; }

            // --render image.png [module] : rendu hors écran, aucune fenêtre ne s'ouvre
            int render = Array.IndexOf(args, "--render");
            bool renderMode = render >= 0 && render + 1 < args.Length;

            // --after-update / --elevated : relancé par l'instance précédente, qui est en train de se fermer.
            // On attend qu'elle libère la place au lieu de lui passer nos arguments.
            bool replacing = args.Contains("--after-update") || args.Contains("--elevated");
            var argList = args.Where(a => a != "--after-update" && a != "--elevated").ToList();
            if (!renderMode)
            {
                Updater.CleanupOld();
                bool first = true;
                try { mutex = OpenMutex(out first); }
                catch (UnauthorizedAccessException) { first = false; }   // instance d'une ancienne version ouverte en administrateur
                if (!first)
                {
                    if (replacing)
                    {
                        if (mutex != null) { try { mutex.WaitOne(15000); } catch (AbandonedMutexException) { } }
                        WaitOthersGone(15000);   // ancienne instance en administrateur : son verrou est illisible d'ici, on attend qu'elle disparaisse
                        Updater.CleanupOld();    // l'ancienne instance vient de se fermer : son exe peut maintenant être effacé
                    }
                    else if (argList.Contains(Shell.BackgroundFlag)) return;   // lancé avec Windows alors qu'il tourne déjà : rien à faire
                    else
                    {
                        // la première instance ne répond pas tout de suite (elle démarre, ou elle se ferme) : on insiste un peu
                        for (int attempt = 0; attempt < 4; attempt++)
                        {
                            if (SendToRunning(argList)) return;
                            if (OtherInstances() == 0) break;
                            Thread.Sleep(700);
                        }
                        if (OtherInstances() > 0)
                        {
                            // jamais deux MyDashboard côte à côte sans le dire : deux instances se marchent dessus (mises à jour, raccourcis, réglages)
                            var r = MessageBox.Show("MyDashboard est déjà ouvert, mais il ne répond pas (il est peut-être en train de se fermer, ou bloqué).\n\n"
                                + "Le mieux : le fermer depuis le Gestionnaire des tâches, puis relancer.\n\nEn ouvrir un second quand même ?",
                                "MyDashboard", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
                            if (r != MessageBoxResult.Yes) return;
                        }
                    }
                }
            }

            // réglages à emporter : remis maintenant, avant que le moindre outil ne lise les siens
            if (!renderMode) Carry.ApplyPending();

            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            // la fenêtre est construite (et une page affichée) avant app.Run : sans ce contexte, une page qui attend
            // une tâche « sur le fil de l'interface » plante au lancement (bogue de la 0.1.7 juste après la mise à jour)
            if (System.Threading.SynchronizationContext.Current == null)
                System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(System.Windows.Threading.Dispatcher.CurrentDispatcher));
            AppDomain.CurrentDomain.UnhandledException += (s, e) => LogError("fil de fond (fatal)", e.ExceptionObject as Exception);
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) => { LogError("tâche", e.Exception); e.SetObserved(); };
            app.DispatcherUnhandledException += (s, e) =>
            {
                LogError("interface", e.Exception);
                MessageBox.Show("Oups, une erreur inattendue :\n\n" + e.Exception.Message, "MyDashboard",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                e.Handled = true;
            };
            app.Resources.MergedDictionaries.Add((ResourceDictionary)LoadXaml("Theme.xaml"));

            if (argList.Contains(FormatageApp.Unblock.OpenFormatFlag)) FormatageApp.FormatagePage.StartTab = 3;
            var shell = new Shell(renderMode);
            if (!renderMode) Anim.Hook();

            if (renderMode)
            {
                int sdump = Array.IndexOf(args, "--recherche-dump");
                if (sdump >= 0 && sdump + 1 < args.Length) { SearchDump.Run(shell, args[sdump + 1]); return; }
                var page = render + 2 < args.Length && !args[render + 2].StartsWith("--") ? args[render + 2] : "home";
                shell.Navigate(page);
                // fichiers éventuels après « --files » : donnés au module affiché (vérifier une page remplie)
                int fi = Array.IndexOf(args, "--files");
                if (fi >= 0)
                {
                    var target = shell.AllModules.FirstOrDefault(m => m.Id == page);
                    if (target != null && target.AcceptsFiles) target.ReceiveFiles(args.Skip(fi + 1).Where(a => !a.StartsWith("--")).ToList());
                }
                // --style id [--couleur #RRGGBB|outil] : rendu dans un autre style que celui des réglages (rien n'est enregistré)
                int si = Array.IndexOf(args, "--style"), sc = Array.IndexOf(args, "--couleur");
                if (si >= 0 && si + 1 < args.Length)
                {
                    shell.Settings.Style = args[si + 1]; shell.Settings.StyleAccent = sc >= 0 && sc + 1 < args.Length ? args[sc + 1] : ""; shell.Settings.StyleHalo = shell.Settings.StyleCorners = "";
                    shell.Restyle();
                }
                // --tab n : onglet affiché (Analyse Disque)
                int ti = Array.IndexOf(args, "--tab");
                int tab;
                if (ti >= 0 && ti + 1 < args.Length && int.TryParse(args[ti + 1], out tab))
                {
                    var tm = shell.AllModules.FirstOrDefault(m => m.Id == page);
                    if (tm != null && tm.Built) tm.SelectTab(tab);
                }
                // --recherche "texte" : la recherche partout ouverte, avec ce texte tapé
                // --bienvenue N : l'accueil de la première ouverture, à l'étape N (0 à 3)
                int bw = Array.IndexOf(args, "--bienvenue");
                if (bw >= 0 && bw + 1 < args.Length) shell.OpenWelcome(int.Parse(args[bw + 1]));
                // --emporter 0 : choix de ce qui part ; --emporter "<fichier>" : ce qu'il contient, prêt à remettre
                int em = Array.IndexOf(args, "--emporter");
                if (em >= 0 && em + 1 < args.Length)
                {
                    var card = ((SettingsModule)shell.Find("settings")).CarryCard;
                    if (args[em + 1] == "0") card.ShowExport(); else card.ShowImport(Carry.Read(args[em + 1]));
                }
                // --desinstaller : la liste de ce qui serait retiré, avec des exemples
                if (args.Contains("--desinstaller")) ((SettingsModule)shell.Find("settings")).UninstallCard.Show(UninstallDemo(), Uninstall.Roots.Real(), true);
                int sq = Array.IndexOf(args, "--recherche");
                if (sq >= 0 && sq + 1 < args.Length) shell.OpenSearch(args[sq + 1] == "-" ? "" : args[sq + 1]);
                // --alertes : le panneau de la cloche ouvert, avec des alertes d'exemple
                if (args.Contains("--alertes")) shell.ShowAlertsForRender();
                // --hauteur n : rendu plus haut, pour voir le bas d'une page longue
                int rh = Array.IndexOf(args, "--hauteur");
                shell.RenderTo(args[render + 1], 1240, rh >= 0 && rh + 1 < args.Length ? int.Parse(args[rh + 1]) : 820);
                return;
            }

            // lancé avec Windows pour Régie : MyDashboard reste réduit, Régie s'ouvre sur son écran
            bool regieFlag = argList.Contains(RegieApp.RegieModule.ScreenFlag);
            if (regieFlag) shell.WindowState = WindowState.Minimized;
            // lancé avec Windows : rangé près de l'horloge, aucune fenêtre
            if (argList.Contains(Shell.BackgroundFlag)) shell.StartHidden();
            PcAJourApp.Witness.Start();   // témoin de blocage, seulement s'il est allumé

            StartPipeServer(shell);
            shell.Loaded += (s, e) =>
            {
                RegieApp.RegieModule.AtStartup(shell, regieFlag, argList.Contains(Shell.BackgroundFlag));
                RustDiagApp.RustDiagModule.AtStartup(shell);
                ColisApp.Capture.AtStartup(shell);
                CaptureApp.Capturer.AtStartup(shell);
                SanteApp.SanteModule.AtStartup(shell);
                BatteriesApp.BatteriesModule.AtStartup(shell);
                AutomateApp.AutomateModule.AtStartup(shell);
                NotesApp.NotesModule.AtStartup(shell);
                SuggestionsApp.SuggestionsModule.AtStartup(shell);
                CoffreApp.CoffreModule.AtStartup(shell);
                if (argList.Count > 0) shell.HandleArgs(argList);
                RefreshShellIcon(shell.Settings);
                shell.StartUpdateCheck();
            };
            app.Run(shell);
            // un fil oublié par un module ne doit pas laisser un MyDashboard fantôme en fond : il garderait le verrou
            // « déjà ouvert » et l'ancien exe, et bloquerait la mise à jour suivante
            try { if (mutex != null) mutex.ReleaseMutex(); } catch { }
            Environment.Exit(0);
        }

        /// <summary>Le verrou « une seule instance », ouvert à tous les comptes : une instance normale peut ainsi attendre une instance en administrateur.</summary>
        static Mutex OpenMutex(out bool first)
        {
            const string name = "MyDashboard.SingleInstance.v1";
            try
            {
                var sec = new System.Security.AccessControl.MutexSecurity();
                sec.AddAccessRule(new System.Security.AccessControl.MutexAccessRule(
                    new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.AuthenticatedUserSid, null),
                    System.Security.AccessControl.MutexRights.Synchronize | System.Security.AccessControl.MutexRights.Modify, System.Security.AccessControl.AccessControlType.Allow));
                sec.AddAccessRule(new System.Security.AccessControl.MutexAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User,
                    System.Security.AccessControl.MutexRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
                return new Mutex(true, name, out first, sec);
            }
            catch (UnauthorizedAccessException) { throw; }
            catch { return new Mutex(true, name, out first); }
        }

        /// <summary>Les autres MyDashboard ouverts (même nom d'exe), quel que soit leur niveau de droits.</summary>
        public static int OtherInstances()
        {
            try
            {
                using (var me = Process.GetCurrentProcess())
                {
                    int n = 0;
                    foreach (var p in Process.GetProcessesByName(me.ProcessName)) { if (p.Id != me.Id) n++; p.Dispose(); }
                    return n;
                }
            }
            catch { return 0; }
        }

        static void WaitOthersGone(int ms)
        {
            var sw = Stopwatch.StartNew();
            while (OtherInstances() > 0 && sw.ElapsedMilliseconds < ms) Thread.Sleep(200);
        }

        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern void SHChangeNotify(int eventId, uint flags, string item1, IntPtr item2);

        /// <summary>
        /// Une mise à jour remplace l'exe au même endroit : Windows garde alors l'ancienne icône en cache
        /// (barre des tâches, raccourcis). Une fois par version, on lui signale que le fichier a changé.
        /// </summary>
        static void RefreshShellIcon(Settings s)
        {
            try
            {
                if (s.IconVersion == AppInfo.Version) return;
                var exe = Assembly.GetExecutingAssembly().Location;
                SHChangeNotify(0x00002000, 0x0005, exe, IntPtr.Zero);       // SHCNE_UPDATEITEM, SHCNF_PATHW
                SHChangeNotify(0x08000000, 0x1000, null, IntPtr.Zero);      // SHCNE_ASSOCCHANGED, SHCNF_FLUSH
                s.IconVersion = AppInfo.Version;
                s.Save();
            }
            catch { }
        }

        /// <summary>MyDashboard est déjà ouvert : on lui passe nos arguments et on s'arrête.</summary>
        static bool SendToRunning(List<string> args)
        {
            try
            {
                using (var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out))
                {
                    c.Connect(2000);
                    var full = args.Select(a => a.StartsWith("--") || !(File.Exists(a) || Directory.Exists(a)) ? a : Path.GetFullPath(a));
                    var b = Encoding.UTF8.GetBytes(string.Join("\n", full) + "\n");
                    c.Write(b, 0, b.Length);
                    c.Flush();
                }
                return true;
            }
            catch { return false; }
        }

        static void StartPipeServer(Shell shell)
        {
            var t = new Thread(() =>
            {
                while (true)
                {
                    try
                    {
                        using (var s = CreatePipe())
                        {
                            s.WaitForConnection();
                            var ms = new MemoryStream();
                            var chunk = new byte[8192]; int got;   // borné : un autre compte du PC ne peut pas remplir la mémoire par ce tube
                            while (ms.Length < 512 * 1024 && (got = s.Read(chunk, 0, chunk.Length)) > 0) ms.Write(chunk, 0, got);
                            var lines = Encoding.UTF8.GetString(ms.ToArray()).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                            // Régie lancée avec Windows en même temps : elle s'ouvre sur son écran sans sortir MyDashboard
                            bool quiet = lines.All(l => l == Shell.BackgroundFlag || l == RegieApp.RegieModule.ScreenFlag);
                            shell.Dispatcher.BeginInvoke(new Action(() => { if (!quiet) shell.BringToFront(); shell.HandleArgs(lines); }));
                        }
                    }
                    catch { Thread.Sleep(500); }
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        public static string ErrorLogPath { get { return Path.Combine(AppInfo.Dir, "erreurs.log"); } }

        /// <summary>Journal des erreurs inattendues (détail complet), pour comprendre un plantage chez un ami.</summary>
        static System.Collections.Generic.List<Uninstall.Item> UninstallDemo()
        {
            var l = new System.Collections.Generic.List<Uninstall.Item>();
            System.Action<string, string, long, bool> add = (g, t, b, p) => l.Add(new Uninstall.Item { Group = g, Label = t, Bytes = b, Personal = p, Checked = !p });
            add("Réglages et données", "Réglages, Coffre-fort, notes, Régie, historiques…", 48L << 20, false);
            add("Réglages et données", "Données des outils, ffmpeg, aperçus…", 212L << 20, false);
            add("Windows", "Lancement avec Windows (MyDashboard)", 0, false);
            add("Windows", "Menu « Envoyer vers › Colis »", 1200, false);
            add("Fichiers temporaires", "mydashboard-ocr-3f2a.png", 90000, false);
            add("Fichiers temporaires", "Colis", 3L << 20, false);
            add("Administrateur", "Tâche planifiée MyDashboard\\Capteurs", 0, false);
            add("Administrateur", "Copie protégée (Program Files)", 9L << 20, false);
            add("Mes fichiers", "Mes clips et vidéos (Vidéos › MyDashboard)", 14L << 30, true);
            add("Le logiciel", "MyDashboard.exe", 9L << 20, false);
            return l;
        }

        public static void LogError(string where, Exception ex)
        {
            if (ex == null) return;
            try
            {
                Directory.CreateDirectory(AppInfo.Dir);
                var fi = new FileInfo(ErrorLogPath);
                if (fi.Exists && fi.Length > 512 * 1024) fi.Delete();   // reste petit
                File.AppendAllText(ErrorLogPath, "==== " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  v" + AppInfo.Version + "  (" + where + ")"
                    + Environment.NewLine + ex + Environment.NewLine + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        /// <summary>Tube ouvert en écriture aux utilisateurs connectés : une instance lancée en administrateur
        /// (Analyse Disque) reçoit quand même les « Envoyer vers » d'un Explorateur normal.</summary>
        static NamedPipeServerStream CreatePipe()
        {
            try
            {
                var sec = new PipeSecurity();
                sec.AddAccessRule(new PipeAccessRule(new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.AuthenticatedUserSid, null),
                    PipeAccessRights.ReadWrite, System.Security.AccessControl.AccessControlType.Allow));
                sec.AddAccessRule(new PipeAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User,
                    PipeAccessRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
                // jamais depuis une autre machine du réseau
                sec.AddAccessRule(new PipeAccessRule(new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.NetworkSid, null),
                    PipeAccessRights.FullControl, System.Security.AccessControl.AccessControlType.Deny));
                return new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.None, 0, 0, sec);
            }
            catch { return new NamedPipeServerStream(PipeName, PipeDirection.In, 1); }
        }

        public static object LoadXaml(string name)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("MyDashboard." + name))
                return XamlReader.Load(s);
        }
    }
}
