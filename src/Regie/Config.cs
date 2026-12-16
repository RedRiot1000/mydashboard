using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace MyDashboard.RegieApp
{
    /// <summary>Réglages enregistrés dans %APPDATA%\Regie\config.json (secrets chiffrés avec le compte Windows).</summary>
    public class Config
    {
        public string ClientId = "";
        public string ClientSecretEnc = "";   // DPAPI
        public string RefreshTokenEnc = "";   // DPAPI
        public bool NoScreenAtBoot;           // lancé avec Windows : la Régie reste rangée dans MyDashboard, même si elle était sur l'écran 2
        public bool AutoStart = false;        // MyDashboard s'ouvre avec Windows, Régie sur l'écran choisi
        public bool HideStreamMembers = true;  // dans la fenêtre du stream, masquer les vignettes des membres
        public int StreamMode;                 // 0 = copie dans le widget (fenêtre Discord invisible), 1 = copie (fenêtre derrière la Régie), 2 = fenêtre Discord collée par-dessus
        public string StreamCrop = "22,0,0,0";  // rognage de la copie en pixels : haut, bas, gauche, droite
        public bool AutoWatch = true;          // regarder et sortir automatiquement les lives des autres
        public string Screen = "";            // DeviceName de l'écran choisi ("" = premier écran secondaire)
        public bool OnScreen;                  // Régie était sur son écran à la fermeture : elle y revient
        public string Scopes = "";             // droits accordés par Discord (dit si on peut couper le micro, régler un volume)
        public bool DebugVoice;                // journal brut des événements vocaux (discord-vocal.log) : éteint sauf recherche de panne
        public List<BlockPlace> Layout = new List<BlockPlace>();   // ordre, colonne, caché, grand
        public List<VolPreset> Presets = new List<VolPreset>();
        public List<BlockPlace> LayoutGame = new List<BlockPlace>();   // disposition « en jeu » (vide = celle d'origine)
        public Dictionary<string, int> UserVolumes = new Dictionary<string, int>();   // volume réglé par personne du vocal (identifiant Discord)
        public List<string> PartsOff = new List<string>();          // morceaux de blocs cachés (« Personnaliser »)
        public List<LayoutPreset> LayoutPresets = new List<LayoutPreset>();   // dispositions enregistrées d'avant les onglets : gardées telles quelles, elles ne servent plus qu'à la reprise
        public List<string> LastColors = new List<string>();       // couleurs choisies à la main, les dernières d'abord
        public List<LookPreset> Looks = new List<LookPreset>();     // « Mes styles » : apparences gardées sous un nom
        public List<string> DispoHidden = new List<string>();       // dispositions que le widget « Dispositions » ne propose pas
        public List<LayoutPage> Pages = new List<LayoutPage>();     // dispositions du tableau (une par onglet), en plus de la principale (Layout)
        public bool DispoTabs;                                     // les anciennes dispositions enregistrées (LayoutPresets) sont devenues des onglets
        public List<string> MainIds = new List<string>();          // anciens noms de la principale, encore visés par des boutons
        public bool TabsOff;                                       // pas d'onglets en haut hors de « Organiser »
        public string PageAt = "", MainPage = "";                    // page affichée hors partie ; nom donné à la principale
        public Dictionary<string, string> GamesSeen = new Dictionary<string, string>();   // jeux déjà suivis : programme -> nom
        public Dictionary<string, string> PageThemes = new Dictionary<string, string>();   // thème propre à une disposition (clé de la page ; « principale » pour la principale)
        [ScriptIgnore] public string PageTheme;                      // celui de la disposition affichée, null : le thème général
        public string Theme = "", ThemeAccent = "", ThemeBg = "";    // thème, et couleurs précises par-dessus
        public int ThemeCards;                 // cartes : 0 normales, 1 sans fond, 2 marquées
        public int ToastPlace = 4, ToastFrom;  // notifications : où elles apparaissent (4 = en bas au milieu), de quel côté elles arrivent
        public int Grid = 2;                   // 2 = grille de 24 cases ; un fichier sans ce champ date de la grille de 12
        public int TimerSound;                 // 0 = trois bips, 1 = son de Windows, 2 = aucun son
        public bool TimerInsist = true;        // refaire sonner tant que le minuteur n'est pas « vu »
        public bool NoFocus = true;            // sur l'écran 2, un clic ne prend pas la main au jeu
        public bool AutoLayout;                // passer à la disposition « en jeu » quand une partie commence
        public double LeftW, RightW;           // largeur des colonnes sur l'écran 2 (0 = d'origine)
        public double LeftWPage, RightWPage;   // … et dans la page de MyDashboard
        public List<RTimer> Timers = new List<RTimer>();
        public Dictionary<string, string> AlarmRang = new Dictionary<string, string>();   // alarmes déjà sonnées : « minutes|nom » -> jour
        public List<string> MutedForGame = new List<string>();     // applis coupées par « Couper tout sauf le jeu », à remettre
        public List<string> UnmuteLater = new List<string>();      // … fermées au moment de remettre le son : remises à leur retour
        public int Duck;                       // la musique baisse quand quelqu'un parle : à quel pourcentage de son volume (0 = non)
        public double DuckSaved;               // son volume d'avant, tant qu'elle peut être baissée (remis après un arrêt brutal)
        public bool SmoothVolumes = true;      // les boutons de volumes font glisser le son au lieu d'un saut
        public int VoiceNews = 1;              // arrivées et départs du salon : 0 rien, 1 message, 2 message et petit son
        public bool MicAlert;                  // prévenir si je parle micro coupé (ouvre le micro : éteint d'origine)
        public int HeatCpu = 90, HeatGpu = 85, LowBattery = 20;   // limites des alertes (0 = pas d'alerte)
        public bool GameReport = true;         // le bilan à la fin d'une partie
        public bool MusicAccent;               // la couleur principale suit la pochette du morceau
        public int RestMinutes;                // l'écran 2 n'affiche que l'heure après ce temps sans activité (0 = jamais)
        public bool Records = true, PingAlert = true;   // un record battu ; un ping qui grimpe
        public int PlayMax;                    // heures de jeu par jour avant d'être prévenu (0 = pas de limite)
        public string StopAt = "", StopMorning = "", StopAfternoon = "", StopNight = "";   // heure où arrêter : chaque soir, ou selon le poste du lendemain
        public string PlayDay = "", PlayUntil = "";   // la journée comptée, et jusqu'où elle l'a été
        public double PlayMinutes;
        public Dictionary<string, int> Hushed = new Dictionary<string, int>();   // personnes baissées un moment : leur volume d'avant
        public int HushMinutes = 5;
        public bool WheelButtons = true;       // la molette change le volume au-dessus d'un bouton
        public bool EdgeGlow = true;           // les bords de l'écran 2 brillent pour une alerte
        public bool SmoothPages = true;        // les dispositions se fondent l'une dans l'autre
        public string Motion = "";             // animations : "" = ralenties pendant une partie, "v" = toujours fluides, "0" = arrêtées
        public int Dim, DimNight = -1;         // assombrir la Régie, de 0 à 70 % ; le soir (-1 = pareil)
        public bool NightThemeOn;              // un autre thème le soir
        public string NightTheme = "noir", NightTown = "", NightFrom = "21:00", NightTo = "07:00";
        public int NightMode;                  // le soir : 0 au coucher du soleil, 1 à heures fixes
        public bool GameCheck = true, WeekReport = true;   // ce qui gêne au lancement d'un jeu ; le bilan du lundi
        public string WeekTold = "";           // lundi de la dernière semaine annoncée
        public bool QuietChat;                 // en partie, seuls les messages de ces personnes s'affichent
        public string QuietFriends = "";
        public bool GameAccent;                // la couleur principale suit le jeu lancé
        public Dictionary<string, string> GamePaths = new Dictionary<string, string>();   // programme d'un jeu -> son chemin
        public double SleepSaved;              // la musique s'éteint : son volume d'avant, remis même après un arrêt brutal
        public string SleepKey = "";
        public bool TourTold;                  // la visite guidée a été proposée
        public bool Welcomed;                  // l'accueil de la première ouverture a été montré
        public int LastTimer = 300;            // dernière durée lancée (raccourci « minuteur »)

        public static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MyDashboard", "regie"); }
        }
        /// <summary>Dossier de l'ancienne Régie (réglages repris une fois).</summary>
        static string OldDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Regie"); }
        }
        static string FilePath { get { return Path.Combine(Dir, "config.json"); } }

        public static Config Load()
        {
            bool migrated = false;
            try
            {
                // 1re fois : on reprend la connexion Discord et les réglages de l'ancienne Régie
                var old = Path.Combine(OldDir, "config.json");
                if (!File.Exists(FilePath) && File.Exists(old))
                {
                    Directory.CreateDirectory(Dir);
                    File.Copy(old, FilePath);
                    migrated = true;
                }
            }
            catch { }
            try
            {
                var c = LoadFrom(FilePath);
                if (c != null)
                {
                    // le lancement avec Windows de l'ancienne Régie n'est pas repris : il se choisit dans la page
                    if (migrated) { c.AutoStart = false; try { c.Save(); } catch { } }
                    return c;
                }
            }
            catch { }
            return new Config();
        }

        /// <summary>Lit un fichier de réglages. Illisible, sa copie de secours sert à sa place ; sans copie : null, et le fichier abîmé
        /// sera mis de côté (pas écrasé) au prochain enregistrement. Voir SafeFile.</summary>
        public static Config LoadFrom(string path)
        {
            return SafeFile.Load(path, data =>
            {
                var raw = SafeFile.Text(data);
                var c = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Config>(raw);
                if (c != null && raw.IndexOf("\"Grid\"", StringComparison.Ordinal) < 0) c.Grid = 1;
                return c;
            });
        }

        public bool SaveTo(string path) { return Json.Save(path, this); }

        static readonly object saveGate = new object();
        /// <summary>Faux si le fichier n'a pas pu être écrit.</summary>
        public bool Save()
        {
            // appelé aussi depuis le fil Discord (nouveau jeton) : un seul à la fois, et jamais d'exception
            lock (saveGate) return SaveTo(FilePath);
        }

        [ScriptIgnore]
        public string ClientSecret { get { return Unprotect(ClientSecretEnc); } set { ClientSecretEnc = Protect(value); } }
        [ScriptIgnore]
        public string RefreshToken { get { return Unprotect(RefreshTokenEnc); } set { RefreshTokenEnc = Protect(value); } }
        [ScriptIgnore]
        public bool DiscordConfigured { get { return ClientId.Trim().Length > 0 && ClientSecret.Length > 0; } }

        static string Protect(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(s), null, DataProtectionScope.CurrentUser));
        }
        static string Unprotect(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(s), null, DataProtectionScope.CurrentUser)); }
            catch { return ""; }
        }

        // ---------- démarrage avec Windows ----------
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "MyDashboard.Regie";

        /// <summary>Lancement avec Windows : MyDashboard réduit, Régie sur son écran. Remplace celui de l'ancienne Régie.</summary>
        public void ApplyAutoStart()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    if (AutoStart && System.Reflection.Assembly.GetExecutingAssembly().Location.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase)) return;   // version d'essai
                    if (AutoStart)
                    {
                        k.SetValue(RunName, "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\" " + RegieModule.ScreenFlag);
                        if (k.GetValue("Regie") != null) k.DeleteValue("Regie");   // l'ancienne Régie ne se lance plus en double
                    }
                    else if (k.GetValue(RunName) != null) k.DeleteValue(RunName);
                }
            }
            catch { }
        }

        /// <summary>L'ancienne Régie est-elle encore lancée avec Windows ?</summary>
        public static bool OldAutoStart
        {
            get
            {
                try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("Regie") != null; }
                catch { return false; }
            }
        }
    }

    /// <summary>Choix et placement sur l'écran secondaire.</summary>
    public static class Screens
    {
        public static System.Windows.Forms.Screen Pick(string deviceName)
        {
            var all = System.Windows.Forms.Screen.AllScreens;
            var chosen = all.FirstOrDefault(s => s.DeviceName == deviceName);
            if (chosen != null) return chosen;
            return all.FirstOrDefault(s => !s.Primary) ?? System.Windows.Forms.Screen.PrimaryScreen;
        }

        /// <summary>L'écran choisi s'il est branché, sinon un écran secondaire ; null s'il ne reste que l'écran principal
        /// (Régie ne doit jamais recouvrir le jeu ou le bureau sans qu'on l'ait choisi).</summary>
        public static System.Windows.Forms.Screen PickOrNull(string deviceName)
        {
            var all = System.Windows.Forms.Screen.AllScreens;
            return all.FirstOrDefault(s => s.DeviceName == deviceName) ?? all.FirstOrDefault(s => !s.Primary);
        }

        public static string Label(System.Windows.Forms.Screen s, int index)
        {
            return "Écran " + (index + 1) + " — " + s.Bounds.Width + "×" + s.Bounds.Height + (s.Primary ? " (principal)" : "");
        }

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int w, int h, uint flags);

        /// <summary>Place la fenêtre (en pixels physiques) sur toute la zone de travail de l'écran.</summary>
        public static void Place(IntPtr hwnd, System.Windows.Forms.Screen s)
        {
            var r = s.WorkingArea;
            SetWindowPos(hwnd, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x0004 /*NOZORDER*/ | 0x0010 /*NOACTIVATE*/);
        }
    }
}
