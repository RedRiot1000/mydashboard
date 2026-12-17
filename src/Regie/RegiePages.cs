using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MyDashboard.RegieApp
{
    /// <summary>Une page du tableau en plus de la principale. Games : programmes (sans « .exe ») qui l'ouvrent tout seuls.</summary>
    public class LayoutPage
    {
        public string Id = "", Name = "", From = "";     // From : nom de la disposition enregistrée dont elle vient (des boutons la visent encore)
        public List<BlockPlace> Blocks = new List<BlockPlace>();
        public List<string> Games = new List<string>();
    }

    /// <summary>Les pages du tableau. Une clé désigne chacune : « » = la principale, « jeu » = la disposition « en jeu », sinon l'identifiant de la page.</summary>
    public static class Pages
    {
        public const string Main = "", Game = "jeu", AnyGame = "*";     // AnyGame : toute partie suivie
        public const int Max = 16;

        /// <summary>Après lecture des réglages : rien de nul, rien d'inutilisable.</summary>
        public static void Clean(Config c)
        {
            c.Pages = (c.Pages ?? new List<LayoutPage>()).Where(p => p != null && !string.IsNullOrEmpty(p.Id) && p.Id != Game).ToList();
            foreach (var p in c.Pages) { if (p.Blocks == null) p.Blocks = new List<BlockPlace>(); if (p.Games == null) p.Games = new List<string>(); if (string.IsNullOrEmpty(p.Name)) p.Name = "Page"; }
            if (c.MainIds == null) c.MainIds = new List<string>();
            if (c.GamesSeen == null) c.GamesSeen = new Dictionary<string, string>();
            foreach (var k in c.GamesSeen.Keys.Where(GameNames.IsLauncher).ToList()) c.GamesSeen.Remove(k);   // le lanceur de l'anti-triche, noté comme un jeu par les versions d'avant
        }

        public static LayoutPage Find(Config c, string key) { return c.Pages == null || string.IsNullOrEmpty(key) ? null : c.Pages.FirstOrDefault(p => p != null && p.Id == key); }

        public static bool Exists(Config c, string key) { return key != null && (key == Main || (key == Game ? c.AutoLayout : Find(c, key) != null)); }

        /// <summary>La page hors partie : celle qu'on regardait en dernier.</summary>
        public static string Rest(Config c) { return c.PageAt != Game && Exists(c, c.PageAt) ? c.PageAt : Main; }

        public static List<BlockPlace> Load(Config c, string key)
        {
            if (key == Game) return c.LayoutGame == null || c.LayoutGame.Count == 0 ? Blocks.GameDefault() : Blocks.Normalize(c.LayoutGame);
            var p = Find(c, key);
            return Blocks.Normalize(p == null ? c.Layout : p.Blocks);
        }

        public static void Store(Config c, string key, List<BlockPlace> blocks)
        {
            var p = Find(c, key);
            if (key == Game) c.LayoutGame = Blocks.Copy(blocks);
            else if (p != null) p.Blocks = Blocks.Copy(blocks);
            else if (string.IsNullOrEmpty(key)) c.Layout = Blocks.Copy(blocks);
            // une page supprimée entre-temps : surtout ne pas écrire dans la principale à sa place
        }

        static string ThemeKey(string key) { return string.IsNullOrEmpty(key) ? "principale" : key; }

        /// <summary>Le thème propre à cette disposition ; null : elle suit le thème général.</summary>
        public static string ThemeOf(Config c, string key)
        {
            string t;
            return c.PageThemes != null && c.PageThemes.TryGetValue(ThemeKey(key), out t) && t != null ? Themes.Get(t).Id : null;
        }

        public static void SetTheme(Config c, string key, string theme)
        {
            if (c.PageThemes == null) c.PageThemes = new Dictionary<string, string>();
            if (theme == null) c.PageThemes.Remove(ThemeKey(key)); else c.PageThemes[ThemeKey(key)] = theme;
        }

        public static string Name(Config c, string key)
        {
            if (key == Game) return "En jeu";
            var p = Find(c, key);
            return p != null ? p.Name : string.IsNullOrEmpty(c.MainPage) ? "Principale" : c.MainPage;
        }

        /// <summary>Les pages, dans l'ordre des onglets.</summary>
        public static List<string> Keys(Config c, bool withGame)
        {
            var l = new List<string> { Main };
            if (withGame && c.AutoLayout) l.Add(Game);
            if (c.Pages != null) l.AddRange(c.Pages.Select(p => p.Id));
            return l;
        }

        public static string Exe(string s)
        {
            s = (s ?? "").Trim().Trim('"');
            int cut = s.LastIndexOfAny(new[] { '\\', '/' });
            if (cut >= 0) s = s.Substring(cut + 1);
            return s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? s.Substring(0, s.Length - 4).Trim() : s.Trim();
        }

        /// <summary>La page qui s'ouvre toute seule : celle d'un jeu lancé, sinon « en jeu » pendant une partie suivie (si c'est allumé). Null = aucune.</summary>
        public static string Auto(Config c, IEnumerable<string> running, bool live)
        {
            var exes = (running ?? new string[0]).Select(Exe).Where(x => x.Length > 0).ToList();
            foreach (var exe in exes)
            {
                var p = (c.Pages ?? new List<LayoutPage>()).FirstOrDefault(x => x.Games != null && x.Games.Any(g => string.Equals(Exe(g), exe, StringComparison.OrdinalIgnoreCase)));
                if (p != null) return p.Id;
            }
            var any = !live || c.Pages == null ? null : c.Pages.FirstOrDefault(x => x.Games != null && x.Games.Contains(AnyGame));
            return any != null ? any.Id : live && c.AutoLayout ? Game : null;
        }

        /// <summary>Les dispositions enregistrées d'avant (des copies figées) deviennent des onglets, une seule fois. Vrai s'il y a quelque chose à enregistrer.
        /// Celle qui est déjà sur le tableau lui donne juste son nom, pour ne pas l'avoir en double.</summary>
        public static bool TakeOver(Config c)
        {
            if (c.DispoTabs) return false;
            c.DispoTabs = true;
            var list = (c.LayoutPresets ?? new List<LayoutPreset>()).Where(p => p != null && p.Blocks != null && !string.IsNullOrEmpty(p.Name)).ToList();
            foreach (var p in list)
            {
                string key = Main;
                if (string.IsNullOrEmpty(c.MainPage) && Same(p.Blocks, c.Layout)) { c.MainPage = p.Name; c.MainIds.Add(p.Name); }
                else
                {
                    var made = new LayoutPage { Id = NewId(), Name = Unique(c, p.Name), From = p.Name, Blocks = Blocks.Copy(p.Blocks) };
                    c.Pages.Add(made);
                    key = made.Id;
                }
                int at = c.DispoHidden == null ? -1 : c.DispoHidden.IndexOf(p.Name);
                if (at >= 0) c.DispoHidden[at] = key;
            }
            return list.Count > 0;
        }

        static bool Same(List<BlockPlace> a, List<BlockPlace> b)
        {
            var js = new System.Web.Script.Serialization.JavaScriptSerializer();
            return js.Serialize(Blocks.Normalize(a)) == js.Serialize(Blocks.Normalize(b));
        }

        static string NewId() { return "p" + Guid.NewGuid().ToString("N").Substring(0, 8); }

        /// <summary>Ce nom, suivi d'un numéro s'il est déjà pris.</summary>
        public static string Unique(Config c, string name)
        {
            name = Layouts.Clean(name);
            string n = name;
            for (int i = 2; Taken(c, n, null); i++) n = (name.Length > 21 ? name.Substring(0, 21) : name) + " " + i;
            return n;
        }

        static bool Taken(Config c, string name, string but)
        {
            return Keys(c, true).Any(k => k != but && string.Equals(Name(c, k), name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>L'onglet visé par un bouton : son identifiant, « principale », ou le nom d'une disposition (boutons d'avant). Null s'il n'existe plus.</summary>
        public static string Resolve(Config c, string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            if (s == "principale" || (c.MainIds != null && c.MainIds.Contains(s))) return Main;
            if (Exists(c, s)) return s;
            var p = c.Pages.FirstOrDefault(x => x.From == s);
            return p != null ? p.Id : Keys(c, false).FirstOrDefault(k => string.Equals(Name(c, k), s, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Donne un nom. Rend le problème, ou null. Les boutons qui ouvrent cette disposition affichent le nouveau nom.</summary>
        public static string Rename(Config c, string key, string name)
        {
            name = Layouts.Clean(name);
            if (key == Game || !Exists(c, key)) return "Celle-ci ne se renomme pas.";
            if (name.Length == 0) return "Donne un nom à la disposition.";
            if (Taken(c, name, key)) return "« " + name + " » existe déjà.";
            string old = Name(c, key);
            var p = Find(c, key);
            if (p != null) p.Name = name; else c.MainPage = name;
            foreach (var list in new[] { c.Layout, c.LayoutGame }.Concat(c.Pages.Select(x => x.Blocks)).Where(x => x != null)) Relabel(c, list, key, old, name);
            return null;
        }

        public static void Relabel(Config c, List<BlockPlace> list, string key, string old, string name)
        {
            foreach (var b in list)
            {
                string a = Widgets.Get(b, "a");
                if ((a == "page" || a == "dispo") && Widgets.Get(b, "pn") == old && Resolve(c, Widgets.Get(b, "p")) == key) b.Opt["pn"] = name;
            }
        }

        /// <summary>Déplace un onglet à la place d'un autre. La principale reste en tête.</summary>
        public static bool Move(Config c, string key, string to)
        {
            var p = Find(c, key);
            if (p == null || key == to) return false;
            int at = to == Main || to == Game ? 0 : c.Pages.IndexOf(Find(c, to)), from = c.Pages.IndexOf(p);
            if (at < 0 || at == from) return false;
            c.Pages.RemoveAt(from);
            c.Pages.Insert(at, p);
            return true;
        }

        /// <summary>Supprime un onglet. Si c'est la principale, la suivante sans jeu prend sa place. Faux s'il ne peut pas partir.</summary>
        public static bool Remove(Config c, string key)
        {
            var p = Find(c, key);
            if (p != null) { c.Pages.Remove(p); c.DispoHidden.Remove(key); SetTheme(c, key, null); return true; }
            if (key != Main || (p = Heir(c)) == null) return false;
            c.Layout = p.Blocks; c.MainPage = p.Name;
            SetTheme(c, Main, ThemeOf(c, p.Id)); SetTheme(c, p.Id, null);
            c.MainIds = new List<string> { p.Id };
            if (!string.IsNullOrEmpty(p.From)) c.MainIds.Add(p.From);
            c.Pages.Remove(p);
            c.DispoHidden.Remove(Main);
            int at = c.DispoHidden.IndexOf(p.Id);
            if (at >= 0) c.DispoHidden[at] = Main;
            return true;
        }

        public static LayoutPage Heir(Config c) { return c.Pages == null ? null : c.Pages.FirstOrDefault(x => x.Games.Count == 0); }

        /// <summary>Ajoute une disposition (null s'il y en a déjà seize de plus). Sans blocs donnés, elle est vide.</summary>
        public static LayoutPage Add(Config c, List<BlockPlace> blocks, string name = null)
        {
            if (c.Pages == null) c.Pages = new List<LayoutPage>();
            if (c.Pages.Count >= Max) return null;
            if (blocks == null)
            {
                blocks = Blocks.Normalize(null);
                foreach (var b in blocks.Where(x => Blocks.OnGrid(x.Id))) b.Hidden = true;
            }
            var p = new LayoutPage { Id = NewId(), Name = Unique(c, name ?? "Nouvelle"), Blocks = Blocks.Copy(blocks) };
            c.Pages.Add(p);
            return p;
        }

        /// <summary>Ce jeu ouvre cette page (et plus aucune autre).</summary>
        public static bool AddGame(Config c, string key, string exe)
        {
            exe = Exe(exe);
            var p = Find(c, key);
            if (p == null || exe.Length == 0) return false;
            foreach (var x in c.Pages) x.Games.RemoveAll(g => string.Equals(Exe(g), exe, StringComparison.OrdinalIgnoreCase));
            p.Games.Add(exe);
            return true;
        }

        /// <summary>Le nom lisible d'un programme : celui relevé pendant une partie, sinon le nom du programme.</summary>
        public static string GameName(Config c, string exe)
        {
            string name;
            if (exe == AnyGame) return "N'importe quelle partie suivie";
            return c.GamesSeen != null && c.GamesSeen.TryGetValue(exe, out name) && !string.IsNullOrEmpty(name) ? name : GameNames.Canon(exe);
        }
    }

    /// <summary>Les thèmes de couleurs de la Régie. Les couleurs partagées (Ui) changent sur place : tout le tableau suit aussitôt.</summary>
    public static class Themes
    {
        public class Theme { public string Id, Name; public Color Bg, Accent, Accent2; }

        static Theme T(string id, string name, int bg, int a, int a2) { return new Theme { Id = id, Name = name, Bg = C(bg), Accent = C(a), Accent2 = C(a2) }; }
        static Color C(int v) { return Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v); }

        public static readonly List<Theme> All = new List<Theme>
        {
            T("", "D'origine", 0x0C0F16, 0x6C72F7, 0x9B6CFF), T("noir", "Noir", 0x000000, 0x6C72F7, 0x9B6CFF), T("graphite", "Graphite", 0x15171B, 0x6F7C91, 0x8E9BB0),
            T("ocean", "Océan", 0x07131C, 0x1B87C9, 0x22B3C4), T("foret", "Forêt", 0x0A1410, 0x2A9258, 0x63B04A), T("braise", "Braise", 0x170D0A, 0xD2552B, 0xE0872E),
            T("rubis", "Rubis", 0x170A0F, 0xC8324F, 0xE0527E), T("neon", "Néon", 0x120A1A, 0xC13BC9, 0x7C4DFF), T("or", "Or", 0x14110A, 0xA9801F, 0xC79A34),
            T("menthe", "Menthe", 0x08140F, 0x1F9A7C, 0x4FB89A), T("lavande", "Lavande", 0x12101C, 0x8A74D6, 0xB08CE0), T("cerise", "Cerise", 0x16090C, 0xB3203F, 0xD14B8F), T("glace", "Glace", 0x0A1018, 0x3F8FC4, 0x7FB6DC),
            T("cafe", "Café", 0x15100C, 0x9A6B43, 0xBB8A5C), T("terminal", "Terminal", 0x030603, 0x1F9A3C, 0x3FBF5C), T("discord", "Discord", 0x111214, 0x5865F2, 0x7984F5), T("spotify", "Spotify", 0x0A0C0A, 0x169C46, 0x1DB954), T("rose", "Rose", 0x180C14, 0xC8488F, 0xE07AB0),
        };

        public static Theme Get(string id) { return All.FirstOrDefault(t => t.Id == (id ?? "")) ?? All[0]; }

        static Color Mix(Color a, Color b, double t)
        {
            return Color.FromRgb((byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));
        }

        /// <summary>Clarté d'une couleur, de 0 à 1.</summary>
        public static double Light(Color c) { return (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255; }

        /// <summary>Assombrit ce qu'il faut pour que le texte clair reste lisible dessus.</summary>
        public static Color Cap(Color c, double max) { double l = Light(c); return l <= max ? c : Mix(Colors.Black, c, max / l); }

        /// <summary>Fond et accent voulus : le thème, avec les couleurs précises par-dessus.</summary>
        public static void Pick(Config c, out Color bg, out Color a, out Color a2)
        {
            bool evening = Evening(c);
            bool own = c.PageTheme != null;           // la disposition affichée a ses couleurs à elle
            var t = Get(evening ? c.NightTheme : own ? c.PageTheme : c.Theme);
            bg = t.Bg; a = t.Accent; a2 = t.Accent2;
            Color x;
            if (!evening && !own && Look.Hex(c.ThemeBg, out x)) bg = Cap(x, 0.16);
            if (!evening && !own && Look.Hex(c.ThemeAccent, out x)) { a = Cap(x, 0.55); a2 = Mix(a, Colors.White, 0.22); }
            if ((c.MusicAccent || c.GameAccent) && Cover != null) { a = Cap(Cover.Value, 0.5); a2 = Mix(a, Colors.White, 0.22); }
        }

        /// <summary>La couleur de la pochette en cours, quand la Régie la suit ; null : celle du thème.</summary>
        public static Color? Cover;

        /// <summary>C'est le soir (voir NightTime) : le thème du soir remplace l'autre, s'il y en a un.</summary>
        public static bool Night;
        static bool Evening(Config c) { return Night && c.NightThemeOn; }

        static void Set(Brush b, Color c) { var s = b as SolidColorBrush; if (s != null && !s.IsFrozen && s.Color != c) s.Color = c; }

        public static bool Plain(Config c) { return Evening(c) ? string.IsNullOrEmpty(c.NightTheme) : c.PageTheme != null ? c.PageTheme.Length == 0 : string.IsNullOrEmpty(c.Theme) && string.IsNullOrEmpty(c.ThemeBg); }

        public static void Apply(Config c)
        {
            Color bg, a, a2;
            Pick(c, out bg, out a, out a2);
            bool plain = Plain(c);
            Set(Ui.Bg, bg);
            Set(Ui.Raised, plain ? Ui.Rgb(0x16, 0x1A, 0x27) : Mix(bg, Colors.White, 0.06));
            Set(Ui.Hover, plain ? Ui.Rgb(0x1E, 0x25, 0x33) : Mix(bg, Colors.White, 0.10));
            Set(Ui.Track, plain ? Ui.Rgb(0x23, 0x2A, 0x38) : Mix(bg, Colors.White, 0.15));
            byte card = (byte)(c.ThemeCards == 1 ? 0x00 : c.ThemeCards == 2 ? 0x1C : 0x0D), line = (byte)(c.ThemeCards == 1 ? 0x10 : c.ThemeCards == 2 ? 0x30 : 0x16);
            Set(Ui.Panel, Color.FromArgb(card, 0xFF, 0xFF, 0xFF));
            Set(Ui.PanelLine, Color.FromArgb(line, 0xFF, 0xFF, 0xFF));
            Set(Ui.Accent, a);
            Set(Ui.AccentHover, Mix(a, Colors.White, 0.16));
            var g = Ui.AccentFill as LinearGradientBrush;
            if (g != null && !g.IsFrozen && g.GradientStops.Count == 2)
            {
                bool own = (Evening(c) ? !string.IsNullOrEmpty(c.NightTheme) : c.PageTheme != null ? c.PageTheme.Length > 0 : !string.IsNullOrEmpty(c.Theme) || !string.IsNullOrEmpty(c.ThemeAccent)) || ((c.MusicAccent || c.GameAccent) && Cover != null);
                g.GradientStops[0].Color = own ? a : Ui.Rgb(0x58, 0x65, 0xF2); g.GradientStops[1].Color = a2;
            }
        }
    }

    /// <summary>Pages et thèmes sur le tableau.</summary>
    public partial class RegieBoard
    {
        string layoutKey = Pages.Main;             // la page affichée
        string autoKey, manualKey;                 // celle qu'un jeu a ouverte ; celle choisie à la main pendant ce temps
        bool layoutIsGame { get { return layoutKey == Pages.Game; } }
        WrapPanel pageTabs;
        bool pickGame;
        Border backdrop;
        System.Windows.Media.Effects.DropShadowEffect logoGlow;

        string WantedPage()
        {
            return Pages.Exists(config, manualKey) ? manualKey : Pages.Exists(config, autoKey) ? autoKey : Pages.Rest(config);
        }

        /// <summary>Un jeu commence ou se ferme : sa page s'ouvre, ou on revient à celle d'avant.</summary>
        void PickLayout(bool live, IEnumerable<string> running)
        {
            string want = Pages.Auto(config, running, live);
            if (want == autoKey) return;
            autoKey = want; manualKey = null;
            if (!editing) Smoothly(LoadLayout);   // pendant « Organiser », rien ne bouge tout seul
        }

        void LoadLayout()
        {
            layoutKey = WantedPage();
            PageTheme();
            picked.Clear();      // les mêmes noms de widgets existent dans d'autres dispositions
            layout = Pages.Load(config, layoutKey);
            ApplyLayout();
            RenderTabs(); RenderDispos();
            RefreshServers(); RefreshAlerts(); RefreshMusic(); RenderMessages();
        }

        /// <summary>Change de page à la main. Pendant une partie, c'est jusqu'à la fin de celle-ci.</summary>
        public void GoPage(string key)
        {
            if (!Pages.Exists(config, key)) return;
            if (autoKey == null && key != Pages.Game) { config.PageAt = key; manualKey = null; SaveConfig(); }
            else manualKey = key;
            Smoothly(LoadLayout);
        }

        void NextPage(int dir)
        {
            var keys = Pages.Keys(config, autoKey == Pages.Game);
            int at = keys.IndexOf(layoutKey);
            GoPage(keys[((at < 0 ? 0 : at + dir) + keys.Count) % keys.Count]);
        }

        public string PageShown { get { return layoutKey; } }
        public void TestGame(bool live, params string[] running) { PickLayout(live, running); }

        // ---------- les jeux des pages, même si « Pourquoi ça lag ? » ne suit pas la partie

        volatile List<string> runningGames = new List<string>();
        int gamesBusy;

        void WatchPageGames()
        {
            var want = config.Pages.SelectMany(p => p.Games).Select(Pages.Exe).Where(x => x.Length > 0 && x != Pages.AnyGame).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (want.Count == 0) { if (runningGames.Count > 0) runningGames = new List<string>(); return; }
            if (Interlocked.Exchange(ref gamesBusy, 1) == 1) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var on = new List<string>();
                    foreach (var exe in want)
                    {
                        var ps = Process.GetProcessesByName(exe);
                        if (ps.Length > 0) on.Add(exe);
                        foreach (var p in ps) p.Dispose();
                    }
                    runningGames = on;
                }
                catch { }
                finally { Interlocked.Exchange(ref gamesBusy, 0); }
            });
        }

        void GameSeen(RustDiagApp.RustDiagPage.LiveGame g)
        {
            if (g == null || string.IsNullOrEmpty(g.Exe) || string.IsNullOrEmpty(g.Game)) return;
            string exe = Pages.Exe(g.Exe), old;
            if (config.GamesSeen.TryGetValue(exe, out old) && old == g.Game) return;
            config.GamesSeen[exe] = g.Game;
            SaveConfig();
        }

        // ---------- les onglets, en haut du tableau

        string tabNaming, tabDrag;                 // l'onglet dont on écrit le nom ; celui qu'on glisse
        Point tabFrom;
        readonly Dictionary<string, FrameworkElement> tabViews = new Dictionary<string, FrameworkElement>();

        /// <summary>Hors de « Organiser » : changer de disposition (s'il y en a plusieurs). Dans « Organiser » : aussi les renommer, ranger, ajouter, supprimer.</summary>
        void RenderTabs()
        {
            if (pageTabs == null) return;
            pageTabs.Children.Clear(); tabViews.Clear();
            var keys = Pages.Keys(config, editing || layoutIsGame || autoKey == Pages.Game);
            if (!editing && (keys.Count < 2 || config.TabsOff)) return;
            foreach (var k in keys)
            {
                string key = k;
                FrameworkElement c = editing ? EditTab(key) : Mini(Pages.Name(config, key), () => { if (key != layoutKey) GoPage(key); }, key == layoutKey);
                c.Margin = new Thickness(0, 2, 5, 2);
                pageTabs.Children.Add(c);
                tabViews[key] = c;
            }
            if (!editing) return;
            Border plus = null;
            plus = Mini("+", () => { var m = AddMenu(); m.PlacementTarget = plus; m.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; m.IsOpen = true; }, false, "Ajouter une disposition");
            plus.Margin = new Thickness(0, 2, 0, 2);
            pageTabs.Children.Add(plus);
        }

        FrameworkElement EditTab(string key)
        {
            bool on = key == layoutKey;
            if (on && tabNaming == key) return NameTab(key);
            var inner = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 6, on ? 6 : 12, 6) };
            inner.Children.Add(Ui.Label(Pages.Name(config, key), 12.5, on ? Brushes.White : Ui.Text, FontWeights.SemiBold));
            if (on && key != Pages.Game)
            {
                Action<string, string, Func<TextBlock, Action>> tool = (glyph, tip, make) =>
                {
                    var g = Ui.Glyph(glyph, 10, Brushes.White);
                    g.Padding = new Thickness(5, 3, 5, 2); g.Margin = new Thickness(3, 0, 0, 0); g.Cursor = Cursors.Hand; g.ToolTip = tip; g.Background = Brushes.Transparent; g.VerticalAlignment = VerticalAlignment.Center;
                    var run = make(g);
                    g.MouseLeftButtonDown += (s, e) => e.Handled = true;
                    g.MouseLeftButtonUp += (s, e) => { e.Handled = true; run(); };
                    inner.Children.Add(g);
                };
                tool("\uE70F", "Renommer (ou double-clic sur l'onglet)", g => () => NameIt(key));
                if (key != Pages.Main || Pages.Heir(config) != null) tool("\uE711", "Supprimer cette disposition", g => TwoClicks(g, "Supprimer ?", () => DeletePage(key)));
            }
            var tab = new Border
            {
                Child = inner, CornerRadius = new CornerRadius(8), Background = on ? Ui.Accent : Ui.Hover, Cursor = Cursors.Hand,
                ToolTip = on ? "La disposition ouverte : tes changements s'y enregistrent tout seuls" : "Ouvrir et modifier. Glisse l'onglet pour le ranger, clic droit pour le reste"
            };
            tab.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                if (e.ClickCount == 2 && on) { NameIt(key); return; }
                tabDrag = key; tabFrom = e.GetPosition(pageTabs);
                tab.CaptureMouse();
            };
            tab.MouseMove += (s, e) =>
            {
                if (tabDrag != key || !tab.IsMouseCaptured) return;
                string over = TabAt(e.GetPosition(pageTabs));
                foreach (var kv in tabViews) kv.Value.Opacity = kv.Key == over && over != key ? 0.55 : 1;
            };
            tab.MouseLeftButtonUp += (s, e) =>
            {
                if (tabDrag != key) return;
                tabDrag = null; e.Handled = true;
                tab.ReleaseMouseCapture();
                var at = e.GetPosition(pageTabs);
                string over = TabAt(at);
                foreach (var v in tabViews.Values) v.Opacity = 1;
                if ((at - tabFrom).Length > 6 && over != key) { if (over != null) MoveTab(key, over); return; }
                if (key != layoutKey) { pickGame = false; tabNaming = null; GoPage(key); }
            };
            tab.LostMouseCapture += (s, e) => { if (tabDrag == key) tabDrag = null; };
            tab.ContextMenu = new ContextMenu();
            tab.ContextMenuOpening += (s, e) => FillTabMenu(tab.ContextMenu, key);
            return tab;
        }

        string TabAt(Point at)
        {
            foreach (var kv in tabViews)
            {
                var p = pageTabs.TranslatePoint(at, kv.Value);
                if (p.X >= 0 && p.Y >= 0 && p.X <= kv.Value.ActualWidth && p.Y <= kv.Value.ActualHeight) return kv.Key;
            }
            return null;
        }

        /// <summary>L'onglet pendant qu'on écrit son nom : Entrée ou un clic ailleurs valide, Échap annule.</summary>
        FrameworkElement NameTab(string key)
        {
            var box = SmallBox(150, "Entrée pour valider, Échap pour annuler");
            box.MaxLength = 24; box.Text = Pages.Name(config, key); box.FontWeight = FontWeights.SemiBold;
            bool closed = false;
            Action<bool> end = keep =>
            {
                if (closed) return;
                closed = true;
                if (tabNaming == key) tabNaming = null;
                string problem = keep && box.Text.Trim() != Pages.Name(config, key) ? RenamePage(key, box.Text) : null;
                if (problem == null && editing) RenderTabs();
                if (problem != null && editing) { RenderTabs(); Say(editNote, problem, true); editNote.BringIntoView(); }
            };
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter || e.Key == Key.Escape) { e.Handled = true; end(e.Key == Key.Enter); } };
            box.LostKeyboardFocus += (s, e) => { if (box.IsVisible) Dispatcher.BeginInvoke(new Action(() => end(true))); };
            box.Loaded += (s, e) => { WantKeyboard(); box.Focus(); box.SelectAll(); };
            return box;
        }

        void NameIt(string key)
        {
            if (key == Pages.Game) return;
            tabNaming = key;
            if (key != layoutKey) GoPage(key); else RenderTabs();
        }

        /// <summary>Renomme une disposition. Rend le problème, ou null.</summary>
        public string RenamePage(string key, string name)
        {
            string old = Pages.Name(config, key), problem = Pages.Rename(config, key, name);
            if (problem != null) return problem;
            Pages.Relabel(config, layout, key, old, Pages.Name(config, key));
            PagesChanged();
            return null;
        }

        public void MoveTab(string key, string to) { if (Pages.Move(config, key, to)) PagesChanged(); }

        void PagesChanged()
        {
            SaveConfig(); RenderTabs(); RenderDispos();
            if (editing) RenderEditBar(null);
        }

        static void MenuAdd(ItemsControl menu, string text, Action run, bool on = true)
        {
            var it = new MenuItem { Header = text.Replace("_", "__"), IsEnabled = on };
            it.Click += (s, e) => run();
            menu.Items.Add(it);
        }

        void FillTabMenu(ContextMenu menu, string key)
        {
            menu.Items.Clear();
            int at = config.Pages.FindIndex(x => x.Id == key);
            bool game = key == Pages.Game;
            MenuAdd(menu, "Renommer", () => NameIt(key), !game);
            MenuAdd(menu, "Partager…", () => ShowShare(key));
            MenuAdd(menu, "Dupliquer", () => AddPage(Pages.Load(config, key), Pages.Name(config, key), Pages.ThemeOf(config, key)));
            menu.Items.Add(new Separator());
            MenuAdd(menu, "Vers la gauche", () => MoveTab(key, config.Pages[at - 1].Id), at > 0);
            MenuAdd(menu, "Vers la droite", () => MoveTab(key, config.Pages[at + 1].Id), at >= 0 && at + 1 < config.Pages.Count);
            menu.Items.Add(new Separator());
            var del = new MenuItem { Header = "Supprimer", IsEnabled = at >= 0 || (!game && Pages.Heir(config) != null) };
            MenuAdd(del, "Oui, supprimer « " + Pages.Name(config, key) + " »", () => DeletePage(key));
            menu.Items.Add(del);
        }

        ContextMenu AddMenu()
        {
            var menu = new ContextMenu();
            MenuAdd(menu, "Disposition vide", () => AddPage(null, null));
            MenuAdd(menu, "Copie de « " + Pages.Name(config, layoutKey) + " »", () => AddPage(layout, Pages.Name(config, layoutKey), Pages.ThemeOf(config, layoutKey)));
            menu.Items.Add(new Separator());
            MenuAdd(menu, "Toutes prêtes, en image…", () => ShowGallery(""));
            MenuAdd(menu, "Reçue d'un ami…", () => ShowShare(null));
            foreach (var f in Models.Families)
            {
                string fam = f;
                var sub = new MenuItem { Header = fam };
                foreach (var d in Boards.All.Where(x => x.Family == fam)) { var def = d; MenuAdd(sub, def.Name, () => TakeBoard(def, true, null)); }
                menu.Items.Add(sub);
            }
            return menu;
        }

        // ---------- dans le panneau de « Organiser »

        void RenderPageTools(StackPanel sp)
        {
            sp.Children.Add(PanelTitle("Disposition « " + Pages.Name(config, layoutKey) + " »"));
            sp.Children.Add(new TextBlock
            {
                Text = "Chaque onglet, en haut, est une disposition. Tout ce que tu changes s'enregistre tout seul dans celle qui est ouverte." + (layoutIsGame ? " Celle-ci s'affiche pendant toute partie suivie qui n'a pas la sienne." : ""),
                TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12, Margin = new Thickness(0, 0, 0, 8)
            });
            var row = new WrapPanel();
            string shown = layoutKey;
            if (!layoutIsGame) row.Children.Add(Chip("Renommer", () => NameIt(shown), false, "Le nom s'écrit directement dans l'onglet"));
            row.Children.Add(Chip("+ Vide", () => AddPage(null, null), false, "Une nouvelle disposition, à remplir"));
            row.Children.Add(Chip("+ Copie de celle-ci", () => AddPage(layout, Pages.Name(config, shown), Pages.ThemeOf(config, shown)), false, "Une nouvelle disposition, avec les mêmes widgets pour commencer"));
            RenderShareTools(row);
            sp.Children.Add(row);

            var page = Pages.Find(config, layoutKey);
            if (page == null) return;
            var games = new WrapPanel();
            sp.Children.Add(new TextBlock { Text = "S'ouvre toute seule quand ce jeu est lancé :", Foreground = Ui.Dim, FontSize = 12, Margin = new Thickness(0, 2, 0, 6) });
            foreach (var g in page.Games.ToList())
            {
                string exe = g;
                games.Children.Add(Chip(Pages.GameName(config, exe) + "  ×", () => { page.Games.Remove(exe); SaveConfig(); RenderEditBar(null); }, false, (exe == Pages.AnyGame ? "" : exe + ".exe. ") + "Cliquer pour l'enlever"));
            }
            games.Children.Add(Chip(pickGame ? "Fermer" : "+ Jeu", () => { pickGame = !pickGame; RenderEditBar(null); }, false, "Choisir un jeu"));
            sp.Children.Add(games);
            if (!pickGame) return;
            Action<string> take = exe =>
            {
                if (!Pages.AddGame(config, page.Id, exe)) return;
                pickGame = false; SaveConfig(); RenderEditBar(null);
            };
            var found = new WrapPanel();
            if (!page.Games.Contains(Pages.AnyGame)) found.Children.Add(Chip("N'importe quelle partie suivie", () => take(Pages.AnyGame), false, "Toute partie que « Pourquoi ça lag ? » suit, si le jeu n'a pas sa propre disposition"));
            var offers = config.GamesSeen.Keys.Concat(apps.Values.Where(a => !a.Data.Key.StartsWith("#")).Select(a => a.Data.Key))
                .Where(x => !page.Games.Contains(x, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).Take(24);
            foreach (var o in offers) { string exe = o; found.Children.Add(Chip(Pages.GameName(config, exe), () => take(exe), false, exe + ".exe")); }
            sp.Children.Add(new TextBlock { Text = "Tes jeux déjà suivis et les applis qui font du son en ce moment, ou le nom d'un programme :", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Faint, FontSize = 11.5, Margin = new Thickness(0, 0, 0, 6) });
            sp.Children.Add(found);
            var typed = SmallBox(220, "Par exemple factorio.exe, puis Entrée");
            typed.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; take(typed.Text); } };
            typed.PreviewMouseLeftButtonDown += (s, e) => WantKeyboard();
            sp.Children.Add(Hinted(typed, "factorio.exe, puis Entrée"));
        }

        /// <summary>Un nouvel onglet, ouvert aussitôt, son nom prêt à être écrit. Sans blocs : vide.</summary>
        public string AddPage(List<BlockPlace> blocks, string name, string theme = null)
        {
            var p = Pages.Add(config, blocks, name);
            if (p == null) { RenderEditBar("Seize dispositions de plus au maximum : supprimes-en une d'abord."); return null; }
            if (theme != null && (theme.Length > 0 || Pages.ThemeOf(config, layoutKey) == "")) Pages.SetTheme(config, p.Id, theme);
            SaveConfig();
            pickGame = false; tabNaming = editing ? p.Id : null;
            GoPage(p.Id);
            return p.Id;
        }

        public void DeletePage(string key)
        {
            var heir = key == Pages.Main ? Pages.Heir(config) : null;
            if (!Pages.Remove(config, key)) return;
            string gone = heir != null ? heir.Id : key;       // la principale supprimée : celle qui la remplace change de clé
            undone.RemoveAll(x => x.Key == key || x.Key == gone); redone.RemoveAll(x => x.Key == key || x.Key == gone);
            if (config.PageAt == gone) config.PageAt = Pages.Main;
            if (autoKey == gone) autoKey = null;
            if (manualKey == gone) manualKey = null;
            tabNaming = null;
            SaveConfig();
            LoadLayout();
        }

        // ---------- thème

        void ApplyTheme()
        {
            Themes.Apply(config);
            Color bg, a, a2;
            Themes.Pick(config, out bg, out a, out a2);
            if (logoGlow != null) logoGlow.Color = a;
            // dans MyDashboard, le thème d'origine laisse voir le fond de la fenêtre
            if (backdrop != null) backdrop.Visibility = Themes.Plain(config) ? Visibility.Collapsed : Visibility.Visible;
        }

        void RenderThemeTools(StackPanel sp)
        {
            sp.Children.Add(PanelTitle("Thème"));
            bool own = config.PageTheme != null;
            var who = new WrapPanel();
            who.Children.Add(Chip("Pour toutes les dispositions", () => { if (own) { SetPageTheme(null); RenderEditBar(null); } }, !own, own ? "Celle-ci reprend le thème commun" : "Le thème commun, pour celles qui n'ont pas le leur"));
            who.Children.Add(Chip("Pour « " + Pages.Name(config, layoutKey) + " » seulement", () => { if (!own) { SetPageTheme(config.Theme ?? ""); RenderEditBar(null); } }, own, "Cette disposition garde ses couleurs à elle, les autres ne changent pas"));
            sp.Children.Add(who);
            sp.Children.Add(ThemeRow(own ? config.PageTheme : config.Theme, id =>
            {
                if (own) { Pages.SetTheme(config, layoutKey, id); PageTheme(); } else { config.Theme = id; config.ThemeBg = config.ThemeAccent = ""; }
                TryTheme(false);
            }));
            var follow = new WrapPanel();
            follow.Children.Add(Chip(config.MusicAccent ? "✓ Suivre la pochette de la musique" : "Suivre la pochette de la musique", () => { config.MusicAccent = !config.MusicAccent; SaveConfig(); WatchCover(); RenderEditBar(null); }, config.MusicAccent, "La couleur principale prend celle du morceau en cours ; sans musique, celle du thème revient"));
            follow.Children.Add(Chip(config.GameAccent ? "✓ Suivre le jeu lancé" : "Suivre le jeu lancé", () => { config.GameAccent = !config.GameAccent; gameTintFor = null; SaveConfig(); WatchCover(); RenderEditBar(null); }, config.GameAccent, "Pendant une partie, la couleur principale vient de l'affiche ou de l'icône du jeu. À la fin, celle du thème revient"));
            sp.Children.Add(follow);
            if (!own) ColorField(sp, "Couleur principale, par exemple #1DB954", config.ThemeAccent, v => config.ThemeAccent = v);
            if (!own) ColorField(sp, "Couleur du fond, par exemple #101820", config.ThemeBg, v => config.ThemeBg = v);
            var cards = new WrapPanel();
            string[] names = { "Cartes normales", "Cartes sans fond", "Cartes marquées" };
            for (int i = 0; i < names.Length; i++) { int v = i; cards.Children.Add(Chip(names[i], () => { config.ThemeCards = v; SaveConfig(); ApplyTheme(); RenderEditBar(null); }, config.ThemeCards == v)); }
            sp.Children.Add(cards);
            NightThemeTools(sp);
        }

        void ColorField(StackPanel sp, string hint, string value, Action<string> set)
        {
            var box = SmallBox(330, "Code couleur, puis Entrée. Vide : celle du thème. Trop claire, elle est assombrie pour que le texte reste lisible.");
            box.Text = value ?? "";
            box.PreviewMouseLeftButtonDown += (s, e) => WantKeyboard();
            box.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                Color c;
                string t = box.Text.Trim();
                if (t.Length > 0 && !Look.Hex(t, out c)) { RenderEditBar("Couleur non comprise : un code comme #1DB954."); return; }
                set(t); SaveConfig(); ApplyTheme(); RenderEditBar(null);
            };
            var h = Hinted(box, hint);
            if (box.Text.Length > 0) h.Children[1].Visibility = Visibility.Collapsed;
            sp.Children.Add(h);
        }
    }
}
