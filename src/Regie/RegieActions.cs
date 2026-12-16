using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.RegieApp
{
    /// <summary>Les boutons d'action : un bouton, une action (ou un enchaînement), avec son état visible et son retour.</summary>
    public partial class RegieBoard
    {
        // ---------------------------------------------------------------- Windows

        [DllImport("user32.dll")] static extern bool LockWorkStation();
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr h, string root, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out WRect r);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
        [DllImport("user32.dll", EntryPoint = "GetWindowLong")] static extern int GetWindowLong32(IntPtr h, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLong")] static extern int SetWindowLong32(IntPtr h, int index, int value);
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct WRect { public int L, T, R, B; }

        [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyConfigClient { }
        /// <summary>Interface de Windows (non documentée, stable depuis Windows 7) qui choisit la sortie audio par défaut.</summary>
        [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicyConfig
        {
            [PreserveSig] int GetMixFormat(); [PreserveSig] int GetDeviceFormat(); [PreserveSig] int ResetDeviceFormat(); [PreserveSig] int SetDeviceFormat();
            [PreserveSig] int GetProcessingPeriod(); [PreserveSig] int SetProcessingPeriod(); [PreserveSig] int GetShareMode(); [PreserveSig] int SetShareMode();
            [PreserveSig] int GetPropertyValue(); [PreserveSig] int SetPropertyValue();
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int role);
            [PreserveSig] int SetEndpointVisibility();
        }

        /// <summary>Passe à la sortie audio suivante (parmi celles qui sont branchées). Rend son nom, ou null.</summary>
        static string NextAudioOutput()
        {
            var outs = PcAJourApp.Sound.Endpoints(0).Where(o => o.State == 1 && !string.IsNullOrEmpty(o.Id)).ToList();
            if (outs.Count < 2) return null;
            int cur = outs.FindIndex(o => o.Default);
            var next = outs[(cur + 1) % outs.Count];
            var pc = (IPolicyConfig)new PolicyConfigClient();
            for (int role = 0; role < 3; role++) pc.SetDefaultEndpoint(next.Id, role);
            return next.Name;
        }

        IntPtr OwnHandle() { var win = Window.GetWindow(this); return win == null ? IntPtr.Zero : new WindowInteropHelper(win).Handle; }

        /// <summary>La fenêtre active, si ce n'est pas MyDashboard lui-même.</summary>
        IntPtr ActiveOther()
        {
            var h = GetForegroundWindow();
            if (h == IntPtr.Zero) return IntPtr.Zero;
            uint pid; GetWindowThreadProcessId(h, out pid);
            return pid == (uint)Process.GetCurrentProcess().Id ? IntPtr.Zero : h;
        }

        static readonly Dictionary<IntPtr, int> savedStyles = new Dictionary<IntPtr, int>();

        string WindowAct(string a)
        {
            var h = ActiveOther();
            if (h == IntPtr.Zero) return "!Aucune fenêtre active (clique d'abord dans la fenêtre voulue).";
            if (a == "toutreduire")
            {
                int n = 0;
                var main = System.Windows.Forms.Screen.PrimaryScreen;
                uint me = (uint)Process.GetCurrentProcess().Id;
                EnumWindows((w, l) =>
                {
                    if (w == h || !IsWindowVisible(w) || IsIconic(w) || GetWindowTextLength(w) == 0) return true;
                    uint pid; GetWindowThreadProcessId(w, out pid);
                    if (pid == me) return true;
                    if ((GetWindowLong32(w, -20) & 0x80) != 0) return true;   // fenêtres outils
                    if (System.Windows.Forms.Screen.FromHandle(w).DeviceName != main.DeviceName) return true;
                    ShowWindow(w, 6); n++;
                    return true;
                }, IntPtr.Zero);
                return n + (n > 1 ? " fenêtres réduites" : " fenêtre réduite");
            }
            var screens = System.Windows.Forms.Screen.AllScreens;
            var here = System.Windows.Forms.Screen.FromHandle(h);
            if (a == "versautre")
            {
                if (screens.Length < 2) return "!Un seul écran branché.";
                int i = Array.FindIndex(screens, s => s.DeviceName == here.DeviceName);
                var to = screens[(i + 1) % screens.Length];
                bool max = IsZoomed(h);
                if (max) ShowWindow(h, 9);
                WRect r; GetWindowRect(h, out r);
                int w = Math.Min(r.R - r.L, to.WorkingArea.Width), hh = Math.Min(r.B - r.T, to.WorkingArea.Height);
                SetWindowPos(h, IntPtr.Zero, to.WorkingArea.X + (to.WorkingArea.Width - w) / 2, to.WorkingArea.Y + (to.WorkingArea.Height - hh) / 2, w, hh, 0x0014);
                if (max) ShowWindow(h, 3);
                return "Fenêtre déplacée";
            }
            // sans bordure : on retire le cadre et on prend tout l'écran ; un second clic remet le cadre
            const int Caption = 0x00C00000, Thick = 0x00040000;
            int style = GetWindowLong32(h, -16);
            int saved;
            if (savedStyles.TryGetValue(h, out saved))
            {
                savedStyles.Remove(h);
                SetWindowLong32(h, -16, saved);
                SetWindowPos(h, IntPtr.Zero, here.WorkingArea.X + 60, here.WorkingArea.Y + 60, here.WorkingArea.Width - 120, here.WorkingArea.Height - 120, 0x0034);
                return "Cadre remis";
            }
            if ((style & Caption) == 0) return "!Cette fenêtre n'a déjà pas de bordure.";
            savedStyles[h] = style;
            SetWindowLong32(h, -16, style & ~Caption & ~Thick);
            SetWindowPos(h, IntPtr.Zero, here.Bounds.X, here.Bounds.Y, here.Bounds.Width, here.Bounds.Height, 0x0034);
            return "Sans bordure";
        }

        static void Shell_Open(string target)
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }

        static void Sys(string exe, string args)
        {
            Process.Start(new ProcessStartInfo(SysExe.Of(exe), args) { UseShellExecute = false, CreateNoWindow = true });
        }

        // ---------------------------------------------------------------- exécuter une action

        /// <summary>Fait l'action. « say » reçoit un mot de retour (et vrai si ça n'a pas marché).</summary>
        void RunAct(string a, string p, string p2, Action<string, bool> say)
        {
            if (still) return;
            Action<string> ok = t => say(t, false);
            Action<string> bad = t => say(t, true);
            Action<string> result = t => { if (t != null && t.StartsWith("!")) bad(t.Substring(1)); else ok(t ?? "Fait"); };
            try
            {
                switch (a)
                {
                    // ---- capture
                    case "clip": case "clip15": case "clip30": case "clip60": case "clip300":
                        if (!CaptureApp.Capturer.BufferOn) { bad("Tampon éteint"); return; }
                        int sec = a == "clip" ? 0 : int.Parse(a.Substring(4));
                        CaptureApp.Capturer.SaveClip(sec);
                        ok("Clip gardé"); return;
                    case "tampon":
                        if (CaptureApp.Capturer.BufferOn) { CaptureApp.Capturer.StopBuffer(); ok("Tampon éteint"); } else { CaptureApp.Capturer.StartBuffer(); ok("Tampon allumé"); }
                        return;
                    case "video":
                        bool was = CaptureApp.Capturer.Recording;
                        CaptureApp.Capturer.ToggleRecord();
                        ok(was ? "Vidéo arrêtée" : "Vidéo lancée"); return;
                    case "shot": ColisApp.Capture.Start(true, true, 0, true); ok("Capture prise"); return;
                    case "shotzone": ColisApp.Capture.Start(false, true); ok("Trace la zone"); return;
                    case "shotwin": CaptureApp.Shots.ActiveWindow(true); ok("Fenêtre capturée"); return;
                    case "texte": CaptureApp.ScreenText.Read(true); ok("Trace la zone"); return;
                    case "lastclip":
                        var clip = CaptureApp.Library.List(40).Where(x => x.Clip).OrderByDescending(x => x.When).FirstOrDefault();
                        if (clip == null) { bad("Aucun clip"); return; }
                        Shell_Open(clip.Path); ok("Ouvert"); return;
                    case "lienclip":
                        if (clipSending) { bad("Déjà en cours"); return; }
                        var sendClip = CaptureApp.Library.List(40).Where(x => x.Clip).OrderByDescending(x => x.When).FirstOrDefault();
                        if (sendClip == null) { bad("Aucun clip"); return; }
                        if (new FileInfo(sendClip.Path).Length > 1000L * 1000 * 1000) { bad("Plus de 1 Go"); return; }
                        clipSending = true; ok("Envoi…");
                        ColisApp.Capture.UploadLink(sendClip.Path).ContinueWith(t => Ui_(() =>
                        {
                            clipSending = false;
                            string done = "Lien copié, valable 3 jours.";
                            if (t.IsFaulted || string.IsNullOrEmpty(t.Result)) { bad("Envoi raté"); done = "Envoi raté" + (t.Exception == null ? "." : " : " + t.Exception.GetBaseException().Message); }
                            else { try { Clipboard.SetText(t.Result); ok("Lien copié"); } catch { done = "Le presse-papiers était occupé. Le lien est dans Colis."; bad("Copie ratée"); } }
                            Toast(new DiscordNotification { Title = "Clip", Body = done });   // l'envoi peut durer : le bouton n'est plus sous les yeux
                        }));
                        return;
                    case "veillesites":
                        int sites = VeilleApp.Watcher.CheckAll(n => Ui_(() => Toast(new DiscordNotification { Title = "Veille de sites", Body = n == 0 ? "Rien n'a changé." : n == 1 ? "Un site a changé." : n + " sites ont changé." })));
                        if (sites < 0) bad("Déjà en cours"); else if (sites == 0) bad("Aucun site"); else ok("Vérification…");
                        return;
                    case "analysepc":
                        var pcMod = Shell.Current.VisibleModules.OfType<PcAJourApp.PcAJourModule>().FirstOrDefault();
                        if (pcMod == null) { bad("Module caché"); return; }
                        Shell.Current.BringToFront(); Shell.Current.Navigate(pcMod.Id);
                        pcMod.Rescan(); ok(null); return;
                    case "lastshot": case "lienshot":
                        var shot = ColisApp.Capture.Recent(1).FirstOrDefault();
                        if (shot == null) { bad("Aucune capture"); return; }
                        if (a == "lastshot") { Shell_Open(shot); ok("Ouverte"); return; }
                        ok("Envoi…");
                        ColisApp.Capture.UploadLink(shot).ContinueWith(t => Ui_(() =>
                        {
                            if (t.IsFaulted || string.IsNullOrEmpty(t.Result)) { bad("Envoi raté"); return; }
                            try { Clipboard.SetText(t.Result); ok("Lien copié"); } catch { bad("Copie ratée"); }
                        }));
                        return;
                    case "dossierclips": Directory.CreateDirectory(CaptureApp.CapSettings.Get().ClipFolder); Shell_Open(CaptureApp.CapSettings.Get().ClipFolder); ok("Ouvert"); return;
                    case "dossiershots": Directory.CreateDirectory(ColisApp.Capture.Folder); Shell_Open(ColisApp.Capture.Folder); ok("Ouvert"); return;

                    // ---- son et Discord
                    case "micro": ToggleSelf(true); ok(null); return;
                    case "casque": ToggleSelf(false); ok(null); return;
                    case "tous100": ResetVolumes(); ok("Tous à 100 %"); return;
                    case "mutegen": mixer.MasterMuted = !mixer.MasterMuted; SyncMaster(); ok(mixer.MasterMuted ? "Son coupé" : "Son remis"); return;
                    case "volplus": case "volmoins":
                        mixer.MasterVolume = mixer.MasterVolume + (a == "volplus" ? 0.05f : -0.05f); SyncMaster();
                        ok(Pct(mixer.MasterVolume)); return;
                    case "muteapp":
                        AppRow row;
                        if (!apps.TryGetValue(p ?? "", out row)) { bad("Appli sans son"); return; }
                        row.Data.Muted = !row.Data.Muted; ok(row.Data.Muted ? "Coupée" : "Remise"); return;
                    case Mix.Id:
                        ok(ApplyMix(p) ? "Réglé" : "Réglé, mais aucun jeu ouvert"); return;
                    case "preset":
                        var pr = config.Presets.FirstOrDefault(x => x.Name == p);
                        if (pr == null) { bad("Préréglage introuvable"); return; }
                        ApplyPreset(pr); ok(pr.Name); return;
                    case Auto.Duck:
                        if (config.Duck <= 0 && !config.DiscordConfigured) { bad("Relie Discord d'abord"); return; }
                        int duckTo;
                        config.Duck = config.Duck > 0 ? 0 : int.TryParse(p, out duckTo) ? Math.Max(5, Math.Min(90, duckTo)) : 30;
                        SaveConfig(); DuckKick();
                        ok(config.Duck > 0 ? "Allumé" : "Éteint"); return;
                    case "seul": ToggleOnlyGame(); ok(mutedForGame != null ? "Jeu seul" : "Son remis"); return;
                    case "sortie":
                        ok("…");
                        Task.Run(() => { try { return NextAudioOutput(); } catch { return "!"; } }).ContinueWith(t => Ui_(() =>
                        {
                            if (t.Result == "!") bad("Changement raté"); else if (t.Result == null) bad("Une seule sortie"); else ok(t.Result);
                        }));
                        return;
                    case "lecture": MediaKey(VkPlay); ok(null); return;
                    case "dodo": ok(SleepPress(p)); return;
                    case "suivant": MediaKey(VkNext); ok(null); return;
                    case "precedent": MediaKey(VkPrev); ok(null); return;

                    // ---- jeu
                    case "lag": if (RustDiagApp.RustDiagPage.MarkNow()) ok("Lag signalé"); else bad("Aucune partie"); return;
                    case "jeu":
                        if (string.IsNullOrWhiteSpace(p)) { bad("À régler"); return; }
                        Shell_Open(p.Trim().Trim('"')); ok("Lancé"); return;
                    case "fermerjeu":
                        var g = liveGame;
                        if (g == null || string.IsNullOrEmpty(g.Exe)) { bad("Aucune partie"); return; }
                        int killed = 0;
                        foreach (var proc in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(g.Exe))) { try { proc.Kill(); killed++; } catch { } }
                        if (killed > 0) ok("Jeu fermé"); else bad("Rien à fermer"); return;
                    case "fiche": Shell.Current.BringToFront(); Shell.Current.Navigate("rustdiag"); ok(null); return;

                    // ---- serveurs
                    case "srvstart": case "srvstop": case "srvrestart": case "srvsave": case "srvsay":
                        if (a == "srvsay" && string.IsNullOrWhiteSpace(p2)) { bad("Message vide"); return; }
                        ServerAct(p, a, say, p2); return;
                    case "srvadresse":
                        var e = ServeursApp.Servers.Find(p);
                        var def = e == null ? null : ServeursApp.Catalog.Get(e.Game);
                        if (e == null || def == null) { bad("Serveur introuvable"); return; }
                        Clipboard.SetText(ServeursApp.Servers.LocalIp() + ":" + (e.Port + def.JoinOffset)); ok("Adresse copiée"); return;

                    // ---- PC
                    case "verrouiller": LockWorkStation(); ok(null); return;
                    case "veille": System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend, false, false); return;
                    case "eteindre": Sys("shutdown.exe", "/s /t 0"); ok("Extinction"); return;
                    case "redemarrer": Sys("shutdown.exe", "/r /t 0"); ok("Redémarrage"); return;
                    case "eteindredans":
                        int min;
                        if (!int.TryParse((p ?? "").Trim(), out min) || min < 1 || min > 1440) { bad("Minutes ?"); return; }
                        Sys("shutdown.exe", "/s /t " + min * 60); ok("Dans " + min + " min"); return;
                    case "annuler": Sys("shutdown.exe", "/a"); ok("Annulée"); return;
                    case "ecrans": PostMessage((IntPtr)0xFFFF, 0x0112, (IntPtr)0xF170, (IntPtr)2); return;
                    case "taches": Sys("taskmgr.exe", ""); ok(null); return;
                    case "corbeille": SHEmptyRecycleBin(IntPtr.Zero, null, 7); ok("Corbeille vidée"); return;

                    // ---- fenêtres
                    case "versautre": case "sansbordure": case "toutreduire": result(WindowAct(a)); return;

                    // ---- MyDashboard
                    case "outil":
                        if (string.IsNullOrEmpty(p)) { bad("À régler"); return; }
                        Shell.Current.BringToFront(); Shell.Current.Navigate(p); ok(null); return;
                    case "note":
                        var page = NotesApp.Store.QuickPage();
                        Shell.Current.BringToFront(); Shell.Current.Navigate("notes");
                        var nm = Shell.Current.VisibleModules.OfType<NotesApp.NotesModule>().FirstOrDefault();
                        if (nm != null) nm.OpenPage(page);
                        ok(null); return;
                    case "autostop": AutomateApp.Engine.StopAll(); ok("Arrêté"); return;
                    case "autoregle":
                        var autoRule = AutomateApp.Engine.Find(p ?? "");
                        if (autoRule == null) { bad("Règle ?"); return; }
                        if (AutomateApp.Engine.IsRunning(autoRule.Id)) { AutomateApp.Engine.Stop(autoRule.Id); ok("Arrêtée"); return; }
                        if (AutomateApp.Engine.GuardedExe != null) { bad("Jeu protégé"); return; }
                        bool here = AutomateApp.Engine.ForegroundExe().Equals(System.Diagnostics.Process.GetCurrentProcess().ProcessName, StringComparison.OrdinalIgnoreCase);
                        if (!AutomateApp.Engine.Start(autoRule, autoRule.Mode == "une", here ? 3000 : 0)) { bad("Impossible"); return; }
                        ok(here ? "Dans 3 s" : "Lancée"); return;
                    case "page":
                    case "dispo":
                        string pageKey = Pages.Resolve(config, p);
                        if (pageKey == null) { bad("Disposition introuvable"); return; }
                        Ui_(() => GoPage(pageKey)); return;   // après le clic : ce bouton lui-même peut disparaître
                    case "pagesuiv": Ui_(() => NextPage(1)); return;
                    case "minuteur":
                        int secs = Countdown.Parse(p);
                        if (secs <= 0) { bad("Durée ?"); return; }
                        if (Timers.Start(rtimers, p2 ?? "", secs, false, DateTime.Now) == null) { bad("Six au plus"); return; }
                        config.LastTimer = secs; SaveTimers(); RenderTimers(); ok("Lancé"); return;

                    // ---- ouvrir et lancer
                    case "prog": case "dossier":
                        if (string.IsNullOrWhiteSpace(p) || !(File.Exists(p) || Directory.Exists(p))) { bad("Introuvable"); return; }
                        Shell_Open(p); ok("Ouvert"); return;
                    case "site":
                        var url = Acts.SiteUrl(p);
                        if (url == null) { bad("Adresse ?"); return; }
                        Shell_Open(url); ok("Ouvert"); return;
                    case "taper":
                        if (string.IsNullOrEmpty(p)) { bad("Texte vide"); return; }
                        if (ActiveOther() == IntPtr.Zero) { bad("Aucune fenêtre active"); return; }
                        System.Windows.Forms.SendKeys.SendWait(Acts.SendKeysText(p)); ok("Tapé"); return;
                    case "touche":
                        ModifierKeys mods; Key key;
                        if (!Hotkeys.TryParse(Hotkeys.Normalize(p ?? ""), out mods, out key)) { bad("Touche ?"); return; }
                        var keys = new List<byte>();
                        if ((mods & ModifierKeys.Control) != 0) keys.Add(0x11);
                        if ((mods & ModifierKeys.Alt) != 0) keys.Add(0x12);
                        if ((mods & ModifierKeys.Shift) != 0) keys.Add(0x10);
                        if ((mods & ModifierKeys.Windows) != 0) keys.Add(0x5B);
                        keys.Add((byte)KeyInterop.VirtualKeyFromKey(key));
                        foreach (var k in keys) keybd_event(k, 0, 0, UIntPtr.Zero);
                        keys.Reverse();
                        foreach (var k in keys) keybd_event(k, 0, 2, UIntPtr.Zero);
                        ok("Envoyée"); return;
                }
                bad("Action inconnue");
            }
            catch (Exception ex) { bad(ex.Message.Length > 60 ? ex.Message.Substring(0, 60) + "…" : ex.Message); }
        }

        /// <summary>Un enchaînement : chaque étape à la suite, une demi-seconde entre deux (ou l'attente demandée). Une étape ratée n'arrête pas les suivantes.</summary>
        void RunChain(List<Acts.Step> steps, Action<string, bool> say)
        {
            if (still || steps.Count == 0) { say("Vide", true); return; }
            int i = 0, failed = 0;
            string firstError = null;
            Action next = null;
            next = () =>
            {
                if (i >= steps.Count)
                {
                    if (failed == 0) say("Terminé", false); else say(failed + " raté(s) : " + firstError, true);
                    return;
                }
                var s = steps[i++];
                double wait = 0.6;
                if (s.A == Acts.Wait) wait = Acts.WaitSeconds(s);
                else
                {
                    int n = i;
                    say(n + " / " + steps.Count, false);
                    RunAct(s.A, s.P, s.P2, (t, isBad) => { if (isBad) { failed++; if (firstError == null) firstError = "étape " + n; } });
                }
                var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(wait) };
                timer.Tick += (o, e) => { timer.Stop(); next(); };
                timer.Start();
            };
            next();
        }

        /// <summary>État d'un bouton : 0 normal, 1 allumé, 2 alerte (rouge), 3 indisponible. « text » remplace le nom du bouton quand il n'est pas nul.</summary>
        bool clipSending;

        int ActState(string a, string p, out string text)
        {
            text = null;
            try
            {
                switch (a)
                {
                    case "video": if (CaptureApp.Capturer.Recording) { text = "Arrêter"; return 2; } return 0;
                    case "autoregle": return AutomateApp.Engine.IsRunning(p ?? "") ? 2 : 0;
                    case "lienclip": return clipSending ? 1 : 0;
                    case "tampon": return CaptureApp.Capturer.BufferOn ? 1 : 0;
                    case "clip": case "clip15": case "clip30": case "clip60": case "clip300": return CaptureApp.Capturer.BufferOn ? 0 : 3;
                    case "micro": return selfMute ? 2 : 0;
                    case "casque": return selfDeaf ? 2 : 0;
                    case "dodo": if (!sleeper.On) return 0; text = sleeper.End == DateTime.MaxValue ? "Chut…" : "Encore " + Math.Max(1, (int)Math.Ceiling((sleeper.End - DateTime.Now).TotalMinutes)) + " min"; return 1;
                    case "page": case "dispo": return layoutKey == Pages.Resolve(config, p) ? 1 : 0;
                    case "mutegen": return mixer.MasterMuted ? 2 : 0;
                    case "muteapp": AppRow row; return !apps.TryGetValue(p ?? "", out row) ? 3 : row.Data.Muted ? 2 : 0;
                    case Mix.Id: return !still && Mix.Active(Mix.Parse(p), OpenNow(), MasterNow(), Mix.Parse(mixOn)) ? 1 : 0;
                    case Auto.Duck: return config.Duck > 0 ? 1 : 0;
                    case "seul": return mutedForGame != null ? 1 : 0;
                    case "lag": case "fermerjeu": return liveGame == null ? 3 : 0;
                    case "srvstart": case "srvstop": case "srvrestart": case "srvsay":
                        var r = srvCache.FirstOrDefault(x => x.Id == p);
                        if (r == null) return 0;
                        if (a == "srvstart") return r.Off ? 0 : 1;
                        return r.Off || r.Busy ? 3 : 0;
                }
            }
            catch { }
            return 0;
        }

        // ---------------------------------------------------------------- le bouton

        readonly Dictionary<string, Action> actPress = new Dictionary<string, Action>();

        static Brush ActColor(string c)
        {
            switch (c)
            {
                case "bleu": return new SolidColorBrush(Ui.Rgb(0x2B, 0x5F, 0xC7)); case "vert": return new SolidColorBrush(Ui.Rgb(0x1F, 0x8A, 0x4C));
                case "rouge": return new SolidColorBrush(Ui.Rgb(0xB8, 0x32, 0x35)); case "orange": return new SolidColorBrush(Ui.Rgb(0xC0, 0x74, 0x12));
                case "violet": return new SolidColorBrush(Ui.Rgb(0x6C, 0x4A, 0xD0)); case "rose": return new SolidColorBrush(Ui.Rgb(0xC2, 0x3F, 0x8E));
                case "gris": return new SolidColorBrush(Ui.Rgb(0x3A, 0x42, 0x52));
            }
            return Ui.Hover;
        }

        Widget BuildAct(BlockPlace b)
        {
            string a = Widgets.Get(b, "a"), p = Widgets.Get(b, "p"), p2 = Widgets.Get(b, "p2"), show = Widgets.Get(b, "aff");
            var def = Acts.Def(a);
            string glyph = Widgets.Get(b, "ico", def != null ? def.Glyph : "");
            string baseLabel = Acts.Label(b);
            bool colored = Look.Value(b, "fond").Length > 1;
            Brush normal = ActColor(Widgets.Get(b, "coul"));
            Color exact;
            if (Look.Hex(Widgets.Get(b, "coulx"), out exact)) normal = new SolidColorBrush(exact);
            if (Look.Plated(b)) normal = Brushes.Transparent;      // son fond est dessiné derrière lui (LookPlate)

            var icon = Ui.Glyph(glyph, 18, Ui.Text);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            var label = Ui.Label(baseLabel, 11, colored ? Ui.Text : Ui.Dim, FontWeights.Normal);
            label.HorizontalAlignment = HorizontalAlignment.Center; label.Margin = new Thickness(0, show == "t" ? 0 : 4, 0, 0);
            label.TextAlignment = TextAlignment.Center; label.TextWrapping = TextWrapping.Wrap; label.MaxWidth = 92;
            var sp = new StackPanel { Margin = new Thickness(2), VerticalAlignment = VerticalAlignment.Center };
            if (show != "t") sp.Children.Add(icon);
            if (show != "i") sp.Children.Add(label);
            var flash = new TextBlock { Foreground = Brushes.White, FontSize = 11, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(3) };
            var flashBox = new Border { Background = new SolidColorBrush(Color.FromArgb(0xEE, 0x1F, 0x8A, 0x4C)), CornerRadius = new CornerRadius(11), Child = flash, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            var g = new Grid();
            g.Children.Add(sp);
            g.Children.Add(flashBox);
            var box = new Border { Background = normal, BorderBrush = Ui.PanelLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(5), Child = g, Cursor = Cursors.Hand };
            string tip = (def != null ? def.Title : "Action") + (Acts.Risky(a, Widgets.Get(b, "steps")) ? " (en deux clics)" : "");
            if (a == Acts.Chain) tip = "Enchaînement :\n" + string.Join("\n", Acts.ParseSteps(Widgets.Get(b, "steps")).Select((s, i) => (i + 1) + ". " + Acts.StepText(s)));
            if (a == Mix.Id && p.Length > 0) tip = Mix.Text(p);
            string alone = Auto.Full(b, exeName => Pages.GameName(config, exeName));
            if (alone.Length > 0) alone = "\nS'appuie tout seul : " + char.ToLower(alone[0]) + alone.Substring(1);
            var longSteps = Acts.ParseSteps(Widgets.Get(b, Acts.Long));
            if (longSteps.Count > 0) alone = "\nEn restant appuyé : " + string.Join(", puis ", longSteps.Select(Acts.StepText)) + alone;
            box.ToolTip = tip + alone;
            if (Widgets.Get(b, Auto.Key).Length > 0 && alone.Length > 0)
            {
                var bolt = Ui.Glyph("\uE945", 10, Ui.Dim);
                bolt.HorizontalAlignment = HorizontalAlignment.Left; bolt.VerticalAlignment = VerticalAlignment.Bottom; bolt.IsHitTestVisible = false;
                g.Children.Insert(1, bolt);
            }

            DateTime flashUntil = DateTime.MinValue, armed = DateTime.MinValue;
            Action<string, bool> say = (t, isBad) =>
            {
                if (string.IsNullOrEmpty(t)) return;
                flash.Text = t;
                flashBox.Background = new SolidColorBrush(isBad ? Color.FromArgb(0xEE, 0xB8, 0x32, 0x35) : Color.FromArgb(0xEE, 0x1F, 0x8A, 0x4C));
                flashBox.Visibility = Visibility.Visible;
                flashUntil = DateTime.Now.AddSeconds(isBad ? 3.5 : 2.2);
            };
            Action press = () =>
            {
                if (still || editing) return;
                if (def == null) { say("À régler", true); return; }
                if (NeedsSetup(b)) { say("À régler (Organiser, roue dentée)", true); return; }
                if (Acts.Risky(a, Widgets.Get(b, "steps")) && (DateTime.Now - armed).TotalSeconds > 4)
                {
                    armed = DateTime.Now;
                    flash.Text = "Confirmer ?"; flashBox.Background = new SolidColorBrush(Color.FromArgb(0xEE, 0xC0, 0x74, 0x12));
                    flashBox.Visibility = Visibility.Visible; flashUntil = DateTime.Now.AddSeconds(4);
                    return;
                }
                armed = DateTime.MinValue;
                if (a == Acts.Chain) RunChain(Acts.ParseSteps(Widgets.Get(b, "steps")), say);
                else RunAct(a, p, p2, say);
            };
            // même taille de texte pour tous les boutons de même taille : elle suit la case, pas la longueur du mot
            box.SizeChanged += (s, e) =>
            {
                double k = Math.Min(box.ActualHeight, box.ActualWidth * 1.15);
                if (k <= 0) return;
                icon.FontSize = Math.Max(13, Math.Min(46, k * (show == "i" ? 0.44 : 0.3)));
                label.FontSize = Math.Max(9.5, Math.Min(18, k * (show == "t" ? 0.19 : 0.15)));
                label.MaxWidth = Math.Max(30, box.ActualWidth - 14);
                // trop petit pour l'icône et le texte : l'icône seule, le texte passe en infobulle
                if (show == "") label.Visibility = box.ActualHeight < 44 || box.ActualWidth < 40 ? Visibility.Collapsed : Visibility.Visible;
                flash.FontSize = Math.Max(10, Math.Min(15, k * 0.12));
            };
            // rester appuyé : la deuxième action du bouton
            DispatcherTimer hold = null;
            bool held = false;
            DateTime longArmed = DateTime.MinValue;
            if (longSteps.Count > 0)
            {
                hold = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(550) };
                hold.Tick += (s, e) =>
                {
                    hold.Stop();
                    if (still || editing) return;
                    held = true;
                    if (Acts.Risky(Acts.Chain, Widgets.Get(b, Acts.Long)) && (DateTime.Now - longArmed).TotalSeconds > 6)
                    {
                        longArmed = DateTime.Now; say("Sûr ? Reste appuyé encore une fois", true);
                        return;
                    }
                    longArmed = DateTime.MinValue;
                    if (longSteps.Count == 1) RunAct(longSteps[0].A, longSteps[0].P, longSteps[0].P2, say); else RunChain(longSteps, say);
                };
                box.MouseLeftButtonDown += (s, e) => { held = false; hold.Stop(); hold.Start(); };
                box.MouseLeave += (s, e) => hold.Stop();
            }
            box.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (hold != null) hold.Stop(); if (held) { held = false; return; } press(); };
            WheelOn(box, g, a, () => p);
            box.MouseEnter += (s, e) => box.BorderBrush = Ui.Accent;
            box.MouseLeave += (s, e) => box.BorderBrush = Ui.PanelLine;
            actPress[b.Id] = press;

            // variantes au clic droit
            var variants = a == "clip" ? new[] { "clip15|15 secondes", "clip30|30 secondes", "clip60|1 minute", "clip300|5 minutes" }
                         : a == "shot" ? new[] { "shot|Écran principal", "shotzone|Une zone", "shotwin|La fenêtre active" } : null;
            if (variants != null)
            {
                var menu = new ContextMenu();
                foreach (var v in variants)
                {
                    string id = v.Split('|')[0];
                    var item = new MenuItem { Header = v.Split('|')[1] };
                    item.Click += (s, e) => { if (!still && !editing) RunAct(id, null, null, say); };
                    menu.Items.Add(item);
                }
                box.ContextMenu = menu;
            }
            if (a == Mix.Id) box.ContextMenu = MixMenu(b, say, text => { p = text; box.ToolTip = Mix.Text(text) + alone; });

            Color chosen; bool hasOwn = Look.Hex(Widgets.Get(b, "coulx"), out chosen); var named = ActColor(Widgets.Get(b, "coul")) as SolidColorBrush;
            if (!hasOwn && !ReferenceEquals(named, Ui.Hover) && named != null) { hasOwn = true; chosen = named.Color; }
            var skin = DressAct(b, box, g, sp, hasOwn ? chosen : (Color?)null);
            var w = new Widget { Place = b, View = box };
            w.Tick = () =>
            {
                if (flashBox.Visibility == Visibility.Visible && DateTime.Now > flashUntil) flashBox.Visibility = Visibility.Collapsed;
                string text;
                int st = ActState(a, p, out text);
                if (skin != null) skin(st); else box.Background = st == 1 ? Ui.Accent : st == 2 ? Ui.Red : normal;
                box.Opacity = st == 3 ? 0.45 : 1;
                label.Text = text ?? baseLabel;
                label.Foreground = st == 1 || st == 2 ? Brushes.White : colored || skin != null ? Ui.Text : Ui.Dim;
                icon.Foreground = st == 1 || st == 2 ? Brushes.White : Ui.Text;
            };
            return w;
        }

        // ---------------------------------------------------------------- raccourcis clavier des boutons

        const int ActKeyBase = 0x5F00, ActKeyMax = 60;

        /// <summary>(Ré)enregistre le raccourci clavier de chaque bouton de la disposition affichée. Rend le premier problème, ou null.</summary>
        string ApplyActKeys()
        {
            if (still) return null;
            string problem = null;
            for (int i = 0; i < ActKeyMax; i++) Hotkeys.Remove(ActKeyBase + i);
            int n = 0;
            foreach (var place in ActPlaces().Where(x => Widgets.Get(x, "key").Length > 0))
            {
                if (n >= ActKeyMax) break;
                string id = place.Id;
                var err = Hotkeys.Set(ActKeyBase + n, "Régie : " + Acts.Label(place), Widgets.Get(place, "key"), () => { Action run; if (actPress.TryGetValue(id, out run)) run(); });
                if (err != null && problem == null) problem = Hotkeys.Display(Widgets.Get(place, "key")) + " : " + err;
                n++;
            }
            return problem;
        }

        void RemoveActKeys() { for (int i = 0; i < ActKeyMax; i++) Hotkeys.Remove(ActKeyBase + i); }

        // ---------------------------------------------------------------- réglages d'un widget

        /// <summary>Les choix d'une liste lue au moment d'ouvrir les réglages : valeur enregistrée, puis nom affiché.</summary>
        List<KeyValuePair<string, string>> PickList(string type)
        {
            var l = new List<KeyValuePair<string, string>>();
            try
            {
                switch (type)
                {
                    case "pick:server":
                        foreach (var r in still ? new List<SrvRow> { new SrvRow { Id = "a", Name = "Valheim des potes" }, new SrvRow { Id = "b", Name = "Zomboid B42" } } : ReadServers()) l.Add(new KeyValuePair<string, string>(r.Id, r.Name));
                        break;
                    case "pick:preset": foreach (var p in config.Presets) l.Add(new KeyValuePair<string, string>(p.Name, p.Name)); break;
                    case "pick:page": case "pick:dispo": foreach (var k in Pages.Keys(config, false)) l.Add(new KeyValuePair<string, string>(k == Pages.Main ? "principale" : k, Pages.Name(config, k))); break;
                    case "pick:app": foreach (var a in apps.Values) l.Add(new KeyValuePair<string, string>(a.Data.Key, string.IsNullOrEmpty(a.Data.Name) ? a.Data.Key : a.Data.Name)); break;
                    case "pick:game": case "pick:gamelive":
                        l.Add(new KeyValuePair<string, string>("", type == "pick:game" ? "N'importe quel jeu" : "Celui qui est lancé, sinon le dernier"));
                        foreach (var k in config.GamesSeen.Keys.OrderBy(x => Pages.GameName(config, x), StringComparer.CurrentCultureIgnoreCase)) l.Add(new KeyValuePair<string, string>(k, Pages.GameName(config, k)));
                        break;
                    case "pick:autorule":
                        foreach (var ap in AutomateApp.Engine.Data.Profiles) foreach (var ar in ap.Rules.Where(x => x.Kind != "remap"))
                            l.Add(new KeyValuePair<string, string>(ar.Id, (string.IsNullOrWhiteSpace(ar.Name) ? AutomateApp.Logic.What(ar) : ar.Name) + (ap.Id == AutomateApp.Logic.Everywhere ? "" : "  (" + ap.Name + ")")));
                        break;
                    case "pick:tool":
                        foreach (var m in Shell.Current.VisibleModules.Where(x => x.Id != "regie")) l.Add(new KeyValuePair<string, string>(m.Id, m.Title));
                        break;
                    case "pick:note":
                        if (!still) foreach (var p in NotesApp.Store.Sorted(NotesApp.Store.Pages).Where(x => !x.IsBoard).Take(40)) l.Add(new KeyValuePair<string, string>(p.Id, string.IsNullOrEmpty(p.Title) ? "Sans titre" : p.Title));
                        break;
                    case "pick:veille":
                        if (!still) lock (VeilleApp.Watcher.All) foreach (var vw in VeilleApp.Watcher.All.Where(x => x.Mode == "prix" || x.Mode == "produit")) l.Add(new KeyValuePair<string, string>(vw.Id, vw.Name ?? "Sans nom"));
                        break;
                    case "pick:membre":
                        foreach (var r in members.Values.Where(x => x.Data != null && (discord == null || x.Data.Id != discord.SelfId))) l.Add(new KeyValuePair<string, string>(r.Data.Id, r.Data.Name));
                        // ceux déjà choisis dans un widget gardent leur nom même absents
                        foreach (var w in AllWidgets().Where(x => Widgets.Get(x.Place, "qui").Length > 0 && Widgets.Get(x.Place, "pn").Length > 0))
                            if (!l.Any(x => x.Key == Widgets.Get(w.Place, "qui"))) l.Add(new KeyValuePair<string, string>(Widgets.Get(w.Place, "qui"), Widgets.Get(w.Place, "pn")));
                        break;
                    case "pick:drive":
                        foreach (var d in DriveInfo.GetDrives().Where(x => x.DriveType == DriveType.Fixed)) l.Add(new KeyValuePair<string, string>(d.Name.Substring(0, 1), d.Name.Substring(0, 2)));
                        break;
                }
            }
            catch { }
            return l;
        }

        static TextBlock FieldLabel(string text)
        {
            var t = Ui.Label(text, 12, Ui.Dim, FontWeights.SemiBold);
            t.Margin = new Thickness(0, 10, 0, 6);
            return t;
        }

        /// <summary>Ajoute au panneau le champ d'un réglage. Rend de quoi lire sa valeur (et, pour une liste, le nom lisible du choix).</summary>
        Func<string[]> AddField(StackPanel sp, OptDef o, string value)
        {
            sp.Children.Add(FieldLabel(o.Label));
            Func<string[]> get;
            if (o.Type == "choice" || o.Type.StartsWith("pick:"))
            {
                var items = o.Type == "choice" ? o.Choices.Select(c => new KeyValuePair<string, string>(c.Split('|')[0], c.Substring(c.IndexOf('|') + 1))).ToList() : PickList(o.Type);
                if (o.Type != "choice" && value.Length > 0 && !items.Any(i => i.Key == value)) items.Insert(0, new KeyValuePair<string, string>(value, value + " (absent)"));
                if (items.Count == 0)
                {
                    sp.Children.Add(new TextBlock { Text = "Rien à choisir pour l'instant.", Foreground = Ui.Faint, FontSize = 12, Margin = new Thickness(0, 0, 0, 6) });
                    get = () => new[] { value, "" };
                }
                else
                {
                    bool icons = o.Key == "ico";
                    var pick = Choice(sp, items.Select(i => icons && i.Key.Length > 0 ? i.Value : i.Value).ToArray(), Math.Max(0, items.FindIndex(i => i.Key == value)));
                    bool forced = o.Type != "choice";   // une liste « pick » n'a pas de choix vide : il faut un clic pour valider le premier
                    get = () => { var it = items[pick()]; return new[] { it.Key, forced ? it.Value : "" }; };
                }
            }
            else if (o.Type == "days")
            {
                var on = new HashSet<char>(value);
                var row = new WrapPanel();
                var names = new[] { "Lun", "Mar", "Mer", "Jeu", "Ven", "Sam", "Dim" };
                for (int i = 0; i < 7; i++)
                {
                    char c = (char)('1' + i);
                    var lbl = Ui.Label(names[i], 12.5, Ui.Text, FontWeights.Normal); lbl.Margin = new Thickness(10, 6, 10, 6);
                    var day = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.5), Margin = new Thickness(0, 0, 6, 6), Child = lbl, Cursor = Cursors.Hand };
                    Action paint = () => { bool lit = on.Contains(c); day.BorderBrush = lit ? Ui.Accent : Ui.PanelLine; day.Background = lit ? Ui.Hover : Ui.Bg; };
                    day.MouseLeftButtonUp += (s, e) => { if (!on.Remove(c)) on.Add(c); paint(); };
                    paint(); row.Children.Add(day);
                }
                sp.Children.Add(row);
                get = () => new[] { new string(on.OrderBy(x => x).ToArray()), "" };
            }
            else if (o.Type == "mix") get = MixEditor(sp, value);
            else if (o.Type == "steps") get = StepsEditor(sp, Acts.ParseSteps(value));
            else
            {
                var box = SmallBox(o.Type == "text" ? 380 : 300, o.Hint);
                box.Text = value; box.Margin = new Thickness(0);
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };
                row.Children.Add(box);
                if (o.Type == "file" || o.Type == "folder")
                {
                    bool folder = o.Type == "folder";
                    var browse = Mini("Parcourir…", () =>
                    {
                        if (still) return;
                        try
                        {
                            if (folder) { var f = FolderPicker.Pick(Window.GetWindow(this), "Choisir un dossier", box.Text); if (!string.IsNullOrEmpty(f)) box.Text = f; }
                            else { var dlg = new Microsoft.Win32.OpenFileDialog { CheckFileExists = true }; if (dlg.ShowDialog() == true) box.Text = dlg.FileName; }
                        }
                        catch { }
                    }, false);
                    browse.Margin = new Thickness(6, 0, 0, 0);
                    row.Children.Add(browse);
                }
                sp.Children.Add(row);
                get = () => new[] { box.Text.Trim(), "" };
            }
            if (!string.IsNullOrEmpty(o.Hint) && o.Type != "steps")
                sp.Children.Add(new TextBlock { Text = o.Hint, Foreground = Ui.Faint, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
            return get;
        }

        /// <summary>L'éditeur d'un enchaînement : la liste des étapes, et de quoi en ajouter.</summary>
        Func<string[]> StepsEditor(StackPanel host, List<Acts.Step> steps)
        {
            var list = new StackPanel();
            var adder = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            host.Children.Add(list); host.Children.Add(adder);
            string family = null;
            ActDef pending = null;
            Action render = null;
            render = () =>
            {
                list.Children.Clear(); adder.Children.Clear();
                if (steps.Count == 0) list.Children.Add(new TextBlock { Text = "Aucune étape. Ajoute des actions ci-dessous : elles se feront dans cet ordre.", Foreground = Ui.Faint, FontSize = 12, TextWrapping = TextWrapping.Wrap });
                for (int n = 0; n < steps.Count; n++)
                {
                    int i = n;
                    var g = new Grid { Margin = new Thickness(0, 0, 0, 4) };
                    g.ColumnDefinitions.Add(new ColumnDefinition());
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var t = Ui.Label((i + 1) + ".  " + Acts.StepText(steps[i]), 12.5, Ui.Text, FontWeights.Normal);
                    t.TextTrimming = TextTrimming.CharacterEllipsis; t.VerticalAlignment = VerticalAlignment.Center;
                    g.Children.Add(t);
                    var tools = new StackPanel { Orientation = Orientation.Horizontal };
                    if (steps[i].A == Acts.Wait) tools.Children.Add(Mini("Durée", () => { var cyc = new[] { 1, 2, 5, 10, 30, 60 }; int at = Array.IndexOf(cyc, Acts.WaitSeconds(steps[i])); steps[i].P = cyc[(at + 1) % cyc.Length].ToString(); render(); }, false, "Change la durée de l'attente"));
                    tools.Children.Add(Mini("↑", () => { if (i == 0) return; var x = steps[i]; steps[i] = steps[i - 1]; steps[i - 1] = x; render(); }, false, "Monter"));
                    tools.Children.Add(Mini("↓", () => { if (i >= steps.Count - 1) return; var x = steps[i]; steps[i] = steps[i + 1]; steps[i + 1] = x; render(); }, false, "Descendre"));
                    tools.Children.Add(Mini("×", () => { steps.RemoveAt(i); render(); }, false, "Retirer"));
                    Grid.SetColumn(tools, 1); g.Children.Add(tools);
                    list.Children.Add(g);
                }
                if (steps.Count >= 12) { adder.Children.Add(new TextBlock { Text = "Douze étapes au plus.", Foreground = Ui.Faint, FontSize = 12 }); return; }
                if (pending != null)
                {
                    // l'action choisie demande un réglage (quel serveur, quel texte…)
                    adder.Children.Add(Ui.Label("Ajouter : " + pending.Title, 12.5, Ui.Text, FontWeights.SemiBold));
                    var g1 = AddField(adder, new OptDef { Key = "p", Label = pending.PickLabel ?? "Réglage", Type = pending.Pick, Hint = pending.Tip }, "");
                    Func<string[]> g2 = null;
                    if (pending.Pick2Label != null) g2 = AddField(adder, new OptDef { Key = "p2", Label = pending.Pick2Label, Type = "text" }, "");
                    var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
                    var chosen = pending;
                    row.Children.Add(Mini("Ajouter cette étape", () =>
                    {
                        var v = g1();
                        steps.Add(new Acts.Step { A = chosen.Id, P = v[0], Pn = v[1], P2 = g2 != null ? g2()[0] : "" });
                        pending = null; render();
                    }, true));
                    row.Children.Add(Mini("Annuler", () => { pending = null; render(); }, false));
                    adder.Children.Add(row);
                    return;
                }
                var fams = new WrapPanel();
                foreach (var fam in Acts.Families.Where(x => x != "Enchaînements"))
                {
                    string f = fam;
                    var c = Mini(f, () => { family = family == f ? null : f; render(); }, family == f);
                    c.Margin = new Thickness(0, 0, 5, 5);
                    fams.Children.Add(c);
                }
                var wait = Mini("+ Attendre", () => { steps.Add(new Acts.Step { A = Acts.Wait, P = "2" }); render(); }, false, "Une pause entre deux actions");
                wait.Margin = new Thickness(0, 0, 5, 5);
                fams.Children.Add(wait);
                adder.Children.Add(Ui.Label("Ajouter une action :", 12, Ui.Dim, FontWeights.SemiBold));
                adder.Children.Add(fams);
                if (family == null) return;
                var acts = new WrapPanel();
                foreach (var def in Acts.All.Where(x => x.Family == family && x.Id != Acts.Chain && x.Id != "dispo"))
                {
                    var d = def;
                    var c = Mini("+ " + d.Title, () =>
                    {
                        if (d.Pick != null) pending = d; else steps.Add(new Acts.Step { A = d.Id });
                        render();
                    }, false, d.Tip);
                    c.Margin = new Thickness(0, 0, 5, 5);
                    acts.Children.Add(c);
                }
                adder.Children.Add(acts);
            };
            render();
            return () => new[] { Acts.FormatSteps(steps), "" };
        }

        /// <summary>Les réglages d'un widget. « after » : pour un widget rangé dans un groupe, ce qu'il faut faire une fois fini (enregistrer le groupe, y revenir).</summary>
        void ShowWidgetOptions(BlockPlace b, Action after = null, bool lookOnly = false)
        {
            if (Blocks.KindOf(b.Id) == Widgets.Groupe && !lookOnly) { ShowGroupEditor(b); return; }
            if (Blocks.KindOf(b.Id) == Widgets.Poste) WidgetTime.Rebase(b, DateTime.Today);   // « cette semaine » parle bien de la semaine en cours
            overlay.Children.Clear();
            var sp = new StackPanel();
            sp.Children.Add(Ui.Label("Réglages : " + Blocks.Title(b.Id) + (Blocks.KindOf(b.Id) == Widgets.Act && Acts.Def(Widgets.Get(b, "a")) != null ? " « " + Acts.Def(Widgets.Get(b, "a")).Title + " »" : ""), 17, Ui.Text, FontWeights.SemiBold));
            var def = Blocks.KindOf(b.Id) == Widgets.Act ? Acts.Def(Widgets.Get(b, "a")) : null;
            if (def != null && def.Warn)
                sp.Children.Add(new TextBlock { Text = "À savoir : dans un jeu protégé par un anti-triche, des touches simulées par un programme peuvent être mal vues. À utiliser hors jeu.", Foreground = Orange, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
            var getters = new Dictionary<string, Func<string[]>>();
            var opts = Widgets.Options(b);
            bool own = after == null && editing, logoOnly = Blocks.KindOf(b.Id) == Widgets.Logo;
            if (own) opts = opts.Where(o => !Look.IsLookKey(o.Key) && o.Key != "coul" && o.Key != "ico" || (logoOnly && (o.Key == "lklogo" || o.Key == "lklogof"))).ToList();
            if (!own) opts = opts.Where(o => !Look.PanelOnly.Contains(o.Key)).Concat(new[] { new OptDef { Key = "lk_style", Label = "Style tout prêt", Type = "choice", Choices = new[] { "|Garder le mien" }.Concat(Look.Ready.Select(x => x.Name + "|" + x.Name)).ToArray() } }).ToList();
            if (lookOnly) opts = opts.Where(o => Look.IsLookKey(o.Key) || o.Key == "lk_style").ToList();   // le contenu et le moment d'un groupe se règlent dans son éditeur
            bool lookHead = own;
            var reacts = new StackPanel();   // les deux limites, montrées seulement si le widget change de couleur
            var linked = new Dictionary<string, StackPanel>();   // les réglages montrés seulement quand ils servent
            foreach (var o in opts)
            {
                if (!lookHead && Look.IsLookKey(o.Key))
                {
                    lookHead = true;
                    sp.Children.Add(new Border { Height = 1, Background = Ui.PanelLine, Margin = new Thickness(0, 16, 0, 0) });
                    sp.Children.Add(Ui.Label("Apparence", 14, Ui.Text, FontWeights.SemiBold));
                    sp.Children.Add(new TextBlock { Text = "Tout est facultatif : laissé tel quel, le widget garde son allure d'origine.", Foreground = Ui.Faint, FontSize = 11.5, Margin = new Thickness(0, 2, 0, 0) });
                }
                StackPanel into = sp;
                if (o.Key == Auto.Game || o.Key == Auto.Hour || o.Key == Auto.Days) { into = linked[o.Key] = new StackPanel(); sp.Children.Add(into); }
                if (o.Key == Reactions.Orange || o.Key == Reactions.Red) { into = reacts; if (!sp.Children.Contains(reacts)) sp.Children.Add(reacts); }
                getters[o.Key] = AddField(into, o, Widgets.Get(b, o.Key));
            }
            if (getters.ContainsKey(Reactions.Key))
            {
                Action showReacts = () => reacts.Visibility = getters[Reactions.Key]()[0].Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                sp.AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler((s, e) => showReacts()), true);
                showReacts();
            }
            if (linked.Count > 0)
            {
                Action showLinked = () => { string au = getters[Auto.Key]()[0]; foreach (var kv in linked) kv.Value.Visibility = Auto.Useful(kv.Key, au) ? Visibility.Visible : Visibility.Collapsed; };
                sp.AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler((s, e) => showLinked()), true);
                showLinked();
            }
            if (own)
            {
                var style = Ui.TextButton("Couleurs, cadre, texte, image…", () => { overlay.Visibility = Visibility.Collapsed; panelTab = 1; SelectOnly(b.Id); }, false);
                style.HorizontalAlignment = HorizontalAlignment.Left; style.Margin = new Thickness(0, 14, 0, 0);
                sp.Children.Add(style);
            }
            if (opts.Count == 0) sp.Children.Add(new TextBlock { Text = "Ce widget n'a rien à régler.", Foreground = Ui.Faint, FontSize = 12.5, Margin = new Thickness(0, 10, 0, 0) });
            var note = Note();
            note.Margin = new Thickness(0, 10, 0, 0);
            sp.Children.Add(note);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var cancel = Ui.TextButton("Annuler", () => { if (after != null) after(); else overlay.Visibility = Visibility.Collapsed; }, false);
            cancel.Margin = new Thickness(0, 0, 8, 0);
            buttons.Children.Add(cancel);
            buttons.Children.Add(Ui.TextButton("Enregistrer", () =>
            {
                var vals = getters.ToDictionary(k => k.Key, k => k.Value());
                string[] key;
                if (vals.TryGetValue("key", out key) && key[0].Length > 0)
                {
                    ModifierKeys mods; Key kk;
                    string norm = Hotkeys.Normalize(key[0]);
                    if (!Hotkeys.TryParse(norm, out mods, out kk)) { Say(note, "Raccourci non compris. Exemples : Ctrl+Alt+F1, F13.", true); return; }
                    key[0] = norm;
                }
                if (linked.Count > 0)
                {
                    string au = vals[Auto.Key][0];
                    if (au == "heure" && WidgetTime.ParseClock(vals[Auto.Hour][0]) < 0) { Say(note, "Heure non comprise. Exemple : 23:00.", true); return; }
                    foreach (var k in linked.Keys) if (!Auto.Useful(k, au)) vals[k][0] = "";
                }
                foreach (var kv in vals.Where(x => x.Key != "lk_style"))
                {
                    if (kv.Value[0].Length == 0) b.Opt.Remove(kv.Key); else b.Opt[kv.Key] = kv.Value[0];
                    if (kv.Key == "p" || kv.Key == "srv" || kv.Key == "qui") { if (kv.Value[1].Length == 0) b.Opt.Remove("pn"); else b.Opt["pn"] = kv.Value[1]; }
                }
                string[] ready;
                if (vals.TryGetValue("lk_style", out ready) && ready[0].Length > 0) Look.Paste(b, Look.Ready.First(x => x.Name == ready[0]).Opt);
                if (after != null) { after(); return; }
                SaveLayout();
                RebuildWidget(b.Id);
                ApplyLayout();
                var problem = ApplyActKeys();
                if (problem != null) { Say(note, "Raccourci " + problem, true); return; }
                overlay.Visibility = Visibility.Collapsed;
            }, true));
            sp.Children.Add(buttons);
            overlay.Children.Add(new Border
            {
                Background = Ui.Raised, BorderBrush = Ui.Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(26, 22, 26, 22), Width = 540,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 640 }
            });
            overlay.Visibility = Visibility.Visible;
            if (opts.Any(o => o.Type != "choice" && !o.Type.StartsWith("pick:"))) WantKeyboard();
        }
    }
}
