using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using MyDashboard.RegieApp;

namespace MyDashboard.PcAJourApp
{
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IMMDevice device);
    }

    /// Une sortie son de Windows.
    public class SoundOut
    {
        public string Name, Id;
        public int State;        // 1 active, 2 désactivée, 4 absente, 8 rien de branché
        public int Form = -1;    // 1 haut-parleurs, 3 casque, 5 casque-micro, 8 S/PDIF, 9 écran (HDMI / DisplayPort)
        public bool Default, Muted;
        public double Volume = 1;
        public List<SoundApp> Apps = new List<SoundApp>();

        public bool Active { get { return State == 1; } }
        public bool Headphones { get { return Form == 3 || Form == 5; } }
        public bool Screen { get { return Form == 9 || Form == 10; } }
    }

    /// Une application qui a ouvert une sortie son.
    public class SoundApp
    {
        public string Name; public bool Muted; public double Volume = 1; public bool Playing;
    }

    public class SoundState
    {
        public List<SoundOut> Outs = new List<SoundOut>();
        public bool ServiceRunning = true;
        public List<string> DriverErrors = new List<string>();   // cartes son en erreur dans le Gestionnaire de périphériques
        public bool GenericDriver;                               // pilote audio générique de Microsoft
    }

    /// Son : pourquoi rien ne sort, ou pas au bon endroit.
    public static class Sound
    {
        public const string UnmuteFix = "sound:unmute";

        public const string Help =
            "Si aucun son ne sort alors que Windows voit le casque :\n\n" +
            "1. Clique sur le haut-parleur en bas à droite, puis sur la flèche à côté du volume : choisis la bonne sortie.\n\n" +
            "2. Paramètres › Système › Son : clique sur la sortie puis sur « Tester ». Si la barre bouge sans aucun son, le problème est après Windows : la prise ou le casque.\n\n" +
            "3. Sur une tour, essaie la prise verte à l'arrière au lieu de celle en façade. Si ça marche derrière, c'est le câble de façade du boîtier.\n\n" +
            "4. Enfonce la fiche à fond. Un casque à une seule fiche avec micro (3 anneaux noirs) sur un PC à deux prises séparées a besoin d'un adaptateur en Y.\n\n" +
            "5. Gestionnaire de périphériques › Contrôleurs audio, vidéo et jeu : clic droit sur la carte son › Désinstaller l'appareil, puis redémarre. Windows la réinstalle.\n\n" +
            "6. Si le logiciel de la carte son demande ce qui est branché, réponds « Casque ».";

        static string Pct(double v) { return Math.Round(v * 100) + " %"; }

        public static List<Item> Diagnose(SoundState s)
        {
            var res = new List<Item>();
            bool bad = false;

            if (!s.ServiceRunning)
            {
                bad = true;
                res.Add(new Item(Sections.Health, "Son : le service audio de Windows est arrêté", St.Tune,
                    "Sans lui, aucun son ne sort. Redémarre le PC. Si ça revient : touche Windows, tape « Services », ouvre « Audio Windows » et mets le démarrage sur Automatique.")
                    .Link("Services", "services.msc"));
            }
            foreach (var d in s.DriverErrors)
            {
                bad = true;
                res.Add(new Item(Sections.Health, "Son : carte son en erreur (" + d + ")", St.Tune,
                    "Windows n'arrive pas à la faire marcher. Dans le Gestionnaire de périphériques, clic droit dessus › Désinstaller l'appareil, puis redémarre : Windows la réinstalle. Si ça ne suffit pas, installe le pilote audio depuis la page de ta carte mère.")
                    .Link("Gestionnaire", "devmgmt.msc").WithHelp(Help));
            }

            var active = s.Outs.Where(o => o.Active).ToList();
            var def = active.FirstOrDefault(o => o.Default);
            if (active.Count == 0)
            {
                bad = true;
                var unplugged = s.Outs.Where(o => o.State == 8).Select(o => o.Name).ToList();
                var off = s.Outs.Where(o => o.State == 2).Select(o => o.Name).ToList();
                res.Add(new Item(Sections.Health, "Son : aucune sortie utilisable", St.Tune,
                    (unplugged.Count > 0 ? "Windows ne voit rien de branché sur : " + string.Join(", ", unplugged.Take(3)) + ". Enfonce la fiche à fond ou essaie la prise à l'arrière de la tour. " : "")
                    + (off.Count > 0 ? "Sorties désactivées : " + string.Join(", ", off.Take(3)) + ". Réactive-les dans les paramètres de son. " : "")
                    + (unplugged.Count + off.Count == 0 ? "Aucune carte son n'est reconnue : installe le pilote audio depuis la page de ta carte mère." : ""))
                    .Link("Son", "ms-settings:sound").WithHelp(Help));
                return res;
            }

            if (def != null)
            {
                // un casque est branché, mais le son part ailleurs
                var phones = active.FirstOrDefault(o => o.Headphones && !o.Default);
                var other = active.FirstOrDefault(o => !o.Default && !o.Screen);
                if (phones != null)
                {
                    bad = true;
                    res.Add(new Item(Sections.Health, "Son : il ne sort pas sur le casque", St.Tune,
                        "Un casque est branché (" + phones.Name + "), mais Windows envoie le son sur « " + def.Name + " ». Clique sur le haut-parleur en bas à droite, puis sur la flèche à côté du volume, et choisis le casque.")
                        .Link("Choisir la sortie", "ms-settings:sound").WithHelp(Help));
                }
                else if (def.Screen && other != null)
                {
                    bad = true;
                    res.Add(new Item(Sections.Health, "Son : il sort sur l'écran", St.Check,
                        "Windows envoie le son sur « " + def.Name + " », qui est un écran. Si tu attends le son ailleurs (casque, enceintes), choisis « " + other.Name + " » : haut-parleur en bas à droite, puis la flèche à côté du volume.")
                        .Link("Choisir la sortie", "ms-settings:sound").WithHelp(Help));
                }

                if (def.Muted || def.Volume < 0.05)
                {
                    bad = true;
                    res.Add(new Item(Sections.Health, def.Muted ? "Son : la sortie est coupée" : "Son : le volume est presque à zéro", St.Tune,
                        "« " + def.Name + " » est " + (def.Muted ? "en sourdine" : "à " + Pct(def.Volume)) + ". Laisse cette ligne cochée et clique sur « Réparer » : MyDashboard retire la sourdine et remet le volume à 50 %.")
                        .Install("fix", UnmuteFix, true).Link("Mélangeur", "ms-settings:apps-volume"));
                }

                var mutedApps = def.Apps.Where(a => a.Muted || a.Volume < 0.03).Select(a => a.Name).Distinct().ToList();
                if (mutedApps.Count > 0)
                {
                    bad = true;
                    res.Add(new Item(Sections.Health, "Son : coupé pour " + string.Join(", ", mutedApps.Take(4)), St.Check,
                        "Dans le mélangeur de volume, " + (mutedApps.Count == 1 ? "cette application est" : "ces applications sont") + " en sourdine ou à zéro : aucun son n'en sortira, même si le reste marche. Remonte " + (mutedApps.Count == 1 ? "son" : "leur") + " volume dans le mélangeur.")
                        .Link("Mélangeur", "ms-settings:apps-volume"));
                }
            }
            else
            {
                bad = true;
                res.Add(new Item(Sections.Health, "Son : aucune sortie par défaut", St.Tune,
                    "Windows n'a pas de sortie choisie. Ouvre les paramètres de son et choisis-en une : " + string.Join(", ", active.Select(o => o.Name).Take(3)) + ".")
                    .Link("Son", "ms-settings:sound"));
            }

            // une application réglée sur une autre sortie que celle par défaut
            foreach (var o in active.Where(x => !x.Default))
            {
                var apps = o.Apps.Where(a => a.Playing).Select(a => a.Name).Distinct().ToList();
                if (apps.Count == 0) continue;
                bad = true;
                res.Add(new Item(Sections.Health, "Son : " + string.Join(", ", apps.Take(3)) + " joue sur une autre sortie", St.Check,
                    "Le son de " + (apps.Count == 1 ? "cette application" : "ces applications") + " part sur « " + o.Name + " » et pas sur la sortie par défaut" + (def != null ? " (« " + def.Name + " »)" : "") + ". Si tu ne l'entends pas : mélangeur de volume, remets sa sortie sur « Par défaut », ou change la sortie dans ses propres réglages audio.")
                    .Link("Mélangeur", "ms-settings:apps-volume"));
            }

            // seulement si le son passe vraiment par cette carte (pas un casque USB ou un écran)
            if (s.GenericDriver && (def == null || (!def.Screen && def.Name.IndexOf("High Definition Audio", StringComparison.OrdinalIgnoreCase) >= 0)))
                res.Add(new Item(Sections.Health, "Son : pilote audio générique", St.Check,
                    "La carte son tourne avec le pilote de base de Windows. Ça marche souvent, mais la détection des prises (casque en façade, micro) peut être mauvaise. Installe le pilote audio depuis la page de ta carte mère ou de ton PC.")
                    .Link("Pilotes Windows Update", "ms-settings:windowsupdate-optionalupdates"));

            if (!bad && def != null)
                res.Add(new Item(Sections.Health, "Son", St.Ok,
                    "Sortie : " + def.Name + ", volume " + Pct(def.Volume) + ". Rien d'anormal côté Windows. Si aucun son ne sort quand même, c'est la prise ou le branchement : « Comment faire » donne les essais.")
                    .Link("Tester", "ms-settings:sound").WithHelp(Help));
            return res;
        }

        // ---------- lecture de Windows ----------

        static readonly Guid IID_Volume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        static readonly Guid IID_Sessions = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");

        [DllImport("ole32.dll")]
        static extern int PropVariantClear(ref PropVariant v);

        static IMMDevice DefaultOut(IMMDeviceEnumerator en, int flow = 0)
        {
            IMMDevice d;
            return en.GetDefaultAudioEndpoint(flow, flow == 0 ? 1 : 0, out d) == 0 ? d : null;
        }

        /// Les sorties (flow 0) ou les micros (flow 1) que Windows connaît, branchés ou non.
        public static List<SoundOut> Endpoints(int flow)
        {
            var res = new List<SoundOut>();
            var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            string defId = null;
            var dd = DefaultOut(en, flow);
            if (dd != null) dd.GetId(out defId);
            IntPtr p;
            if (en.EnumAudioEndpoints(flow, 0xF, out p) != 0 || p == IntPtr.Zero) return res;
            var col = (IMMDeviceCollection)Marshal.GetObjectForIUnknown(p);
            Marshal.Release(p);
            int n; col.GetCount(out n);
            for (int i = 0; i < n; i++)
            {
                IMMDevice d;
                if (col.Item(i, out d) != 0 || d == null) continue;
                var o = new SoundOut();
                string id; d.GetId(out id);
                o.Id = id;
                d.GetState(out o.State);
                o.Default = id != null && id == defId;
                ReadProps(d, o);
                if (o.Active) { ReadVolume(d, o); if (flow == 0) ReadApps(d, o); }
                res.Add(o);
            }
            return res;
        }

        public static SoundState Read()
        {
            var st = new SoundState();
            try { st.Outs = Endpoints(0); } catch { }

            try
            {
                using (var q = new ManagementObjectSearcher("SELECT State FROM Win32_Service WHERE Name='Audiosrv'"))
                    foreach (ManagementObject o in q.Get()) st.ServiceRunning = (o["State"] ?? "").ToString() == "Running";
            }
            catch { }
            try
            {
                using (var q = new ManagementObjectSearcher("SELECT Name, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE PNPClass='MEDIA'"))
                    foreach (ManagementObject o in q.Get())
                    {
                        int code = o["ConfigManagerErrorCode"] == null ? 0 : Convert.ToInt32(o["ConfigManagerErrorCode"]);
                        if (code != 0 && code != 22) st.DriverErrors.Add((o["Name"] ?? "carte son").ToString());   // 22 = désactivée exprès
                    }
            }
            catch { }
            try
            {
                using (var q = new ManagementObjectSearcher("SELECT DeviceName, DriverProviderName, InfName FROM Win32_PnPSignedDriver WHERE DeviceClass='MEDIA'"))
                    foreach (ManagementObject o in q.Get())
                        if ((o["InfName"] ?? "").ToString().Equals("hdaudio.inf", StringComparison.OrdinalIgnoreCase)) st.GenericDriver = true;
            }
            catch { }
            return st;
        }

        static void ReadProps(IMMDevice d, SoundOut o)
        {
            o.Name = "Sortie audio";
            try
            {
                IPropertyStore store;
                if (d.OpenPropertyStore(0, out store) != 0) return;
                var name = new PropertyKey { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
                PropVariant v;
                if (store.GetValue(ref name, out v) == 0)
                {
                    if (v.vt == 31) o.Name = Marshal.PtrToStringUni(v.p);
                    PropVariantClear(ref v);
                }
                var form = new PropertyKey { fmtid = new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), pid = 0 };
                if (store.GetValue(ref form, out v) == 0)
                {
                    if (v.vt == 19) o.Form = (int)(v.p.ToInt64() & 0xFFFFFFFF);   // VT_UI4
                    PropVariantClear(ref v);
                }
            }
            catch { }
        }

        static void ReadVolume(IMMDevice d, SoundOut o)
        {
            try
            {
                object obj; Guid g = IID_Volume;
                if (d.Activate(ref g, 23, IntPtr.Zero, out obj) != 0) return;
                var vol = (IAudioEndpointVolume)obj;
                float level; bool mute;
                if (vol.GetMasterVolumeLevelScalar(out level) == 0) o.Volume = level;
                if (vol.GetMute(out mute) == 0) o.Muted = mute;
            }
            catch { }
        }

        static void ReadApps(IMMDevice d, SoundOut o)
        {
            try
            {
                object obj; Guid g = IID_Sessions;
                if (d.Activate(ref g, 23, IntPtr.Zero, out obj) != 0) return;
                IAudioSessionEnumerator list;
                if (((IAudioSessionManager2)obj).GetSessionEnumerator(out list) != 0) return;
                int n; list.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    IAudioSessionControl2 s;
                    if (list.GetSession(i, out s) != 0 || s == null) continue;
                    int state; s.GetState(out state);
                    if (state == 2 || s.IsSystemSoundsSession() == 0) continue;
                    uint pid; s.GetProcessId(out pid);
                    string name;
                    try { using (var pr = Process.GetProcessById((int)pid)) name = pr.ProcessName; } catch { continue; }
                    var a = new SoundApp { Name = name, Playing = state == 1 };
                    var sv = (ISimpleAudioVolume)s;
                    float level; bool mute;
                    if (sv.GetMasterVolume(out level) == 0) a.Volume = level;
                    if (sv.GetMute(out mute) == 0) a.Muted = mute;
                    o.Apps.Add(a);
                }
            }
            catch { }
        }

        public static List<Item> Check() { return Diagnose(Read()); }

        /// Réparation : retire la sourdine de la sortie par défaut et remonte un volume presque nul à 50 %.
        public static string Unmute(int flow = 0)
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            var d = DefaultOut(en, flow);
            if (d == null) throw new InvalidOperationException("aucune sortie par défaut");
            object obj; Guid g = IID_Volume;
            if (d.Activate(ref g, 23, IntPtr.Zero, out obj) != 0) throw new InvalidOperationException("volume inaccessible");
            var vol = (IAudioEndpointVolume)obj;
            Guid ctx = Guid.Empty;
            vol.SetMute(false, ref ctx);
            float level;
            bool raised = vol.GetMasterVolumeLevelScalar(out level) == 0 && level < 0.05f;
            if (raised) vol.SetMasterVolumeLevelScalar(0.5f, ref ctx);
            return raised ? "sourdine retirée, volume remis à 50 %" : "sourdine retirée";
        }

        // ---------- test sans fenêtre ----------
        public static void Test(Action<bool, string> check)
        {
            Func<string, int, int, bool, SoundOut> O = (n, state, form, def) => new SoundOut { Name = n, State = state, Form = form, Default = def, Volume = 0.6 };
            Func<List<Item>, string, Item> find = (l, t) => l.FirstOrDefault(i => i.Title.Contains(t));

            var ok = Diagnose(new SoundState { Outs = { O("Haut-parleurs (Realtek(R) Audio)", 1, 1, true) } });
            check(ok.Count == 1 && ok[0].Status == St.Ok && ok[0].Detail.Contains("60 %") && ok[0].Help != null, "tout va bien : une ligne verte, avec les essais à faire si rien ne sort");

            var wrong = Diagnose(new SoundState { Outs = { O("LG ULTRAGEAR (NVIDIA High Definition Audio)", 1, 9, true), O("Casque (Realtek(R) Audio)", 1, 3, false) } });
            check(find(wrong, "ne sort pas sur le casque") != null && find(wrong, "ne sort pas sur le casque").Status == St.Tune && wrong[0].Detail.Contains("LG ULTRAGEAR") && find(wrong, "Son") != null && !wrong.Any(i => i.Status == St.Ok), "casque branché mais son envoyé sur l'écran");

            var screen = Diagnose(new SoundState { Outs = { O("Écran (HDMI)", 1, 9, true), O("Haut-parleurs (Realtek(R) Audio)", 1, 1, false) } });
            check(find(screen, "sort sur l'écran") != null && find(screen, "sort sur l'écran").Status == St.Check, "son sur l'écran alors qu'une autre sortie existe : à vérifier");

            var muted = O("Haut-parleurs (Realtek(R) Audio)", 1, 1, true); muted.Muted = true;
            var m = Diagnose(new SoundState { Outs = { muted } });
            check(m.Count == 1 && m[0].Title.Contains("coupée") && m[0].Kind == "fix" && m[0].Payload == UnmuteFix && m[0].Selected, "sortie en sourdine : réparable d'un clic");
            var low = O("Haut-parleurs", 1, 1, true); low.Volume = 0.02;
            check(Diagnose(new SoundState { Outs = { low } })[0].Title.Contains("presque à zéro"), "volume presque à zéro signalé");

            var apps = O("Haut-parleurs", 1, 1, true); apps.Apps.Add(new SoundApp { Name = "RustClient", Muted = true }); apps.Apps.Add(new SoundApp { Name = "Discord", Volume = 0.8 });
            var other = O("Casque USB", 1, 5, false); other.Apps.Add(new SoundApp { Name = "chrome", Playing = true });
            var a = Diagnose(new SoundState { Outs = { apps, other } });
            check(find(a, "coupé pour RustClient") != null && !find(a, "coupé pour").Title.Contains("Discord") && find(a, "chrome joue sur une autre sortie") != null, "application en sourdine, et application envoyée sur une autre sortie");

            var none = Diagnose(new SoundState { Outs = { O("Casque (Realtek(R) Audio)", 8, 3, false), O("Sortie numérique", 2, 8, false) } });
            check(none.Count == 1 && none[0].Title.Contains("aucune sortie utilisable") && none[0].Detail.Contains("rien de branché sur : Casque") && none[0].Detail.Contains("désactivées"), "aucune sortie active : dit ce qui est débranché ou désactivé");

            var svc = Diagnose(new SoundState { ServiceRunning = false, DriverErrors = { "Realtek(R) Audio" }, GenericDriver = true, Outs = { O("Haut-parleurs (High Definition Audio Device)", 1, 1, true) } });
            check(find(svc, "service audio") != null && find(svc, "carte son en erreur (Realtek(R) Audio)") != null && find(svc, "pilote audio générique") != null && !svc.Any(i => i.Status == St.Ok)
                && find(Diagnose(new SoundState { GenericDriver = true, Outs = { O("Casque (Arctis Nova)", 1, 3, true) } }), "générique") == null, "service arrêté, carte en erreur et pilote générique signalés");
        }
    }
}
