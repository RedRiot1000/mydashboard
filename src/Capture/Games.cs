using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace MyDashboard.CaptureApp
{
    /// <summary>
    /// Repère un jeu lancé (dossier Steam, Epic, Riot, Xbox, GOG, Ubisoft, EA, Rockstar, ou ajouté à la main) et,
    /// si l'option est cochée, allume le tampon de clips le temps de la partie.
    /// </summary>
    public static class GameWatch
    {
        static readonly string[] Folders =
        {
            @"\steamapps\common\", @"\epic games\", @"\riot games\", @"\xboxgames\", @"\gog galaxy\games\", @"\gog games\",
            @"\ubisoft game launcher\games\", @"\ea games\", @"\electronic arts\", @"\rockstar games\", @"\battle.net\", @"\blizzard\",
            @"\amazon games\library\", @"\itch\apps\",
        };

        static readonly HashSet<string> NotGames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "steam", "steamwebhelper", "steamservice", "EpicGamesLauncher", "EpicWebHelper", "RiotClientServices", "RiotClientUx", "RiotClientUxRender",
            "UnrealCEFSubProcess", "CrashReportClient", "UplayWebCore", "upc", "UbisoftConnect", "EADesktop", "EABackgroundService", "Battle.net",
            "GalaxyClient", "RockstarService", "Launcher", "LauncherPatcher", "SocialClubHelper", "vc_redist.x64", "dxsetup", "UnityCrashHandler64",
            "wallpaper32", "wallpaper64", "XboxPcApp", "GamingServices",
        };

        public static string Current;          // nom du programme du jeu en cours (null : aucun)
        public static string CurrentName;      // nom lisible
        public static event Action Changed;
        static bool autoStarted, checking;
        static int missing;
        static DispatcherTimer timer;

        public static bool IsGame(Screens.Win w, CapSettings s)
        {
            if (w.Exe == null || NotGames.Contains(w.Exe) || GameNames.IsLauncher(w.Exe)) return false;   // le lanceur de l'anti-triche reste ouvert à côté du vrai jeu
            if (s.GameSkip.Any(x => string.Equals(x, w.Exe, StringComparison.OrdinalIgnoreCase))) return false;
            if (s.GameExtra.Any(x => string.Equals(x, w.Exe, StringComparison.OrdinalIgnoreCase))) return true;
            var p = (w.Path ?? "").ToLowerInvariant();
            return Folders.Any(f => p.Contains(f));
        }

        /// <summary>Le jeu dont la fenêtre est la plus grande (null s'il n'y en a pas).</summary>
        public static Screens.Win Find(CapSettings s)
        {
            return Screens.Windows().Where(w => IsGame(w, s)).OrderByDescending(w => (long)w.Rect.Width * w.Rect.Height).FirstOrDefault();
        }

        public static void Start(Shell shell)
        {
            if (shell.Still || timer != null) return;
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            timer.Tick += (a, b) => Check();
            timer.Start();
        }

        static void Check()
        {
            if (checking) return;
            var s = CapSettings.Get();
            if (!s.AutoGame && Current == null) return;
            checking = true;
            Task.Run(() => Find(s)).ContinueWith(t => Application.Current.Dispatcher.BeginInvoke(new Action(() =>
            {
                checking = false;
                var g = t.IsFaulted ? null : t.Result;
                var before = Current;
                if (g != null)
                {
                    missing = 0;
                    if (Current != g.Exe) { Current = g.Exe; CurrentName = GameNames.Of(g.Path, g.Exe); }
                    if (s.AutoGame && !s.BufferOn && !Capturer.BufferOn && !Capturer.Starting && ColisApp.Video.Ready)
                    {
                        autoStarted = true;
                        Capturer.StartBuffer().ContinueWith(x => Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (Capturer.BufferOn) Capturer.Banner("Clips prêts pour " + CurrentName, Capturer.HotName(s.HotClip, true) + " garde " + CapturePage.Last(s.ClipSeconds));
                        })));
                    }
                }
                else if (Current != null && ++missing >= 3)          // ~15 s sans le jeu
                {
                    Current = null; CurrentName = null; missing = 0;
                    if (autoStarted && !s.BufferOn && Capturer.BufferOn) Capturer.StopBuffer();
                    autoStarted = false;
                }
                if (before != Current) { var h = Changed; if (h != null) h(); }
            })));
        }

        /// <summary>Le tampon a-t-il été allumé par la détection (et non à la main) ?</summary>
        public static bool AutoStarted { get { return autoStarted && Capturer.BufferOn; } }
    }
}
