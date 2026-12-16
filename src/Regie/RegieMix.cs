using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MyDashboard.RegieApp
{
    /// <summary>
    /// Les volumes réglés dans un bouton : « jeu=100;discord=100;spotify=20;navigateur=0 ». Une cible absente n'est pas touchée.
    /// Ici, seulement les règles : rien ne touche au son.
    /// </summary>
    public static class Mix
    {
        public const string Id = "volumes", Master = "general", Game = "jeu", Others = "autres", App = "app:";
        public const string InGame = "jeu=100;discord=100;spotify=0;navigateur=0", LowMusic = "jeu=100;discord=100;spotify=20;navigateur=0";

        static readonly string[] Browsers = { "brave", "chrome", "firefox", "msedge", "opera", "opera_gx", "vivaldi", "zen", "librewolf", "waterfox", "arc" };
        static readonly string[] Discords = { "discord", "discordptb", "discordcanary" };
        static readonly string[] NotGames = { "wallpaper32", "wallpaper64", "soundpad", "obs64", "steam", "steamwebhelper", "vrserver", "epicgameslauncher" };

        /// <summary>Les lignes toujours proposées, dans l'ordre.</summary>
        public static readonly string[] Fixed = { Master, Game, "discord", "spotify", "navigateur" };

        public static Dictionary<string, int> Parse(string s)
        {
            var d = new Dictionary<string, int>();
            foreach (var part in (s ?? "").Split(';'))
            {
                int eq = part.LastIndexOf('='), v;
                if (eq <= 0 || !int.TryParse(part.Substring(eq + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) continue;
                d[part.Substring(0, eq).Trim().ToLowerInvariant()] = Math.Max(0, Math.Min(100, v));
            }
            return d;
        }

        public static string Format(IEnumerable<KeyValuePair<string, int>> mix) { return string.Join(";", mix.Select(x => x.Key + "=" + x.Value.ToString(CultureInfo.InvariantCulture))); }

        public static string Title(string target)
        {
            switch (target)
            {
                case Master: return "Volume général";
                case Game: return "Le jeu en cours";
                case "discord": return "Discord";
                case "spotify": return "Spotify";
                case "navigateur": return "Navigateur (YouTube…)";
                case Others: return "Toutes les autres applis";
                case App + "#system": return "Sons de Windows";
            }
            return target.StartsWith(App) ? target.Substring(App.Length) : target;
        }

        /// <summary>« Jeu 100 %, Discord 100 %, Spotify 20 % » : pour l'infobulle et les enchaînements.</summary>
        public static string Text(string s)
        {
            return string.Join(", ", Parse(s).Select(x => (x.Key == Game ? "Jeu" : x.Key == Master ? "Général" : x.Key == "navigateur" ? "Navigateur" : x.Key == Others ? "Autres" : Title(x.Key)) + " " + x.Value + " %"));
        }

        static string K(string key)
        {
            key = (key ?? "").Trim().ToLowerInvariant();
            return key.EndsWith(".exe") ? key.Substring(0, key.Length - 4) : key;
        }

        /// <summary>La famille d'une appli connue : discord, spotify, navigateur ; "" sinon.</summary>
        public static string Family(string app)
        {
            string k = K(app);
            return Discords.Contains(k) ? "discord" : k == "spotify" ? "spotify" : Browsers.Contains(k) ? "navigateur" : "";
        }

        /// <summary>Est-ce un jeu ? Celui que la Régie suit, un jeu déjà suivi, ou un programme rangé dans un dossier de jeux.</summary>
        public static bool IsGame(string app, string path, string tracked, IEnumerable<string> seen)
        {
            string k = K(app), p = (path ?? "").ToLowerInvariant();
            if (k.Length == 0 || k.StartsWith("#") || Family(k).Length > 0) return false;
            if (K(tracked) == k) return true;
            if (NotGames.Contains(k)) return false;
            if ((seen ?? new string[0]).Any(x => K(x) == k)) return true;
            return new[] { "\\steamapps\\common\\", "\\epic games\\", "\\riot games\\", "\\xboxgames\\", "\\gog games\\", "\\gog galaxy\\games\\", "\\ea games\\", "\\ubisoft game launcher\\games\\", "\\rockstar games\\" }.Any(p.Contains);
        }

        /// <summary>Le volume voulu pour cette appli, ou -1 pour ne pas y toucher. L'appli nommée passe avant sa famille, et « les autres » en dernier.</summary>
        public static int VolumeFor(Dictionary<string, int> mix, string app, bool game)
        {
            int v;
            string k = K(app), fam = Family(k);
            if (mix.TryGetValue(App + k, out v)) return v;
            if (game) return mix.TryGetValue(Game, out v) ? v : -1;
            if (fam.Length > 0) return mix.TryGetValue(fam, out v) ? v : -1;
            if (k.StartsWith("#")) return -1;   // les sons de Windows : seulement si on les a choisis
            return mix.TryGetValue(Others, out v) ? v : -1;
        }

        /// <summary>Deux boutons à la suite s'ajoutent : « Ingame » puis « NoYoutube » garde le volume du jeu, et ne change que le navigateur.</summary>
        public static string Merge(string before, string then)
        {
            var d = Parse(before); var n = Parse(then);
            if (n.ContainsKey(Others)) foreach (var k in d.Keys.Where(k => k.StartsWith(App)).ToList()) d.Remove(k);
            foreach (var x in n) d[x.Key] = x.Value;
            return Format(d);
        }

        /// <summary>Une appli ouverte, et son volume réel de 0 à 1 (0 si elle est coupée).</summary>
        public class Open { public string Key; public bool Game; public double Volume; }

        static bool Same(double real, int wanted) { return Math.Abs(real * 100 - wanted) < 1.5; }

        /// <summary>
        /// Les volumes du PC sont-ils ceux de ce bouton ? Ce qui est ouvert se compare au vrai volume ; pour une appli fermée,
        /// compte ce qui a été demandé en dernier (noted), sinon deux boutons différents s'allumeraient ensemble.
        /// </summary>
        public static bool Active(Dictionary<string, int> mix, ICollection<Open> open, double master, Dictionary<string, int> noted)
        {
            if (mix.Count == 0) return false;
            int v;
            if (mix.TryGetValue(Master, out v) && !Same(master, v)) return false;
            foreach (var a in open) { v = VolumeFor(mix, a.Key, a.Game); if (v >= 0 && !Same(a.Volume, v)) return false; }
            foreach (var x in mix)
            {
                if (x.Key == Master || x.Key == Others || x.Key.StartsWith(App)) continue;
                if (open.Any(a => x.Key == Game ? a.Game : !a.Game && Family(a.Key) == x.Key)) continue;
                if (!noted.TryGetValue(x.Key, out v) || v != x.Value) return false;
            }
            return true;
        }

        /// <summary>Le même bouton, avec les volumes du moment : les lignes cochées le restent, celles des applis fermées ne bougent pas.</summary>
        public static string Retake(string text, ICollection<Open> open, double master)
        {
            var d = Parse(text);
            foreach (var k in d.Keys.ToList())
            {
                if (k == Master) { d[k] = (int)Math.Round(master * 100); continue; }
                var a = open.FirstOrDefault(x => k == Game ? x.Game : k.StartsWith(App) ? App + K(x.Key) == k : !x.Game && Family(x.Key) == k);
                if (a != null) d[k] = (int)Math.Round(a.Volume * 100);
            }
            return Format(d);
        }
    }

    public partial class RegieBoard
    {
        string mixOn = "";   // le dernier réglage appliqué par un bouton : il s'applique aussi, une fois, aux applis qui s'ouvrent ensuite
        readonly HashSet<string> mixDone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        Dictionary<string, Tuple<float, bool>> mixBack;   // les volumes d'avant le dernier bouton (« » = le général)

        List<Mix.Open> OpenNow()
        {
            string tracked = liveGame == null ? "" : liveGame.Exe ?? "";
            var res = new List<Mix.Open>();
            foreach (var a in apps.Values.Select(x => x.Data)) { try { res.Add(new Mix.Open { Key = a.Key, Game = MixGame(a, tracked), Volume = a.Muted ? 0 : ducker.Active && Mix.Family(a.Key) == "spotify" ? ducker.Base : glider.Target(a.Key, a.Volume) }); } catch { } }
            return res;
        }

        double MasterNow() { return mixer.MasterMuted ? 0 : glider.Target("", mixer.MasterVolume); }

        /// <summary>Clic droit, « Remettre les volumes d'avant ».</summary>
        void MixUndo()
        {
            if (still || mixBack == null) return;
            var back = mixBack; mixBack = null;
            MixRestore(back);
        }

        void MixRestore(Dictionary<string, Tuple<float, bool>> back)
        {
            mixOn = ""; ducker.Forget();
            RefreshApps();
            foreach (var row in apps.Values)
            {
                Tuple<float, bool> v;
                if (back.TryGetValue(row.Data.Key, out v)) { try { SetAppVolume(row, v.Item1, v.Item2); if (v.Item2) row.Data.Muted = true; SyncApp(row); } catch { } }
            }
            Tuple<float, bool> m;
            if (back.TryGetValue("", out m)) { if (m.Item2) { glider.Drop(""); mixer.MasterVolume = m.Item1; mixer.MasterMuted = true; } else SetMasterVolume(m.Item1); SyncMaster(); }
        }

        /// <summary>Le clic droit d'un bouton de volumes : y mettre les volumes du moment, ou revenir en arrière.</summary>
        ContextMenu MixMenu(BlockPlace b, Action<string, bool> say, Action<string> changed)
        {
            var menu = new ContextMenu();
            menu.Opened += (s, e) =>
            {
                menu.Items.Clear();
                string now = Widgets.Get(b, "p");
                MenuAdd(menu, "Y mettre les volumes du moment", () =>
                {
                    if (still || editing) return;
                    RefreshApps();
                    string text = Mix.Retake(now, OpenNow(), MasterNow());
                    if (text == now) { say("Déjà ces volumes", false); return; }
                    b.Opt["p"] = text; b.Opt["pn"] = Mix.Text(text);
                    SaveWidgets();
                    mixOn = Mix.Merge(mixOn, text);
                    changed(text);
                    say("Gardé", false);
                }, now.Length > 0);
                MenuAdd(menu, "Remettre les volumes d'avant", () => { MixUndo(); say("Remis", false); }, mixBack != null);
            };
            menu.Items.Add(new MenuItem());   // sans ligne, Windows n'ouvre pas le menu
            return menu;
        }

        string TrackedGame()
        {
            try { var g = RustDiagApp.RustDiagPage.Snapshot(); return g == null ? "" : g.Exe ?? ""; } catch { return ""; }
        }

        bool MixGame(AppAudio a, string tracked) { return Mix.IsGame(a.Key, a.ExePath, tracked, config.GamesSeen == null ? null : config.GamesSeen.Keys); }

        /// <summary>Règle les volumes. Rend vrai si un jeu demandé a bien été trouvé (ou n'était pas demandé).</summary>
        bool ApplyMix(string text)
        {
            if (still) return true;
            var mix = Mix.Parse(text);
            UnmuteAfterGame();
            string before = mixOn;
            mixOn = ""; RefreshApps();   // les applis ouvertes à l'instant
            var back = new Dictionary<string, Tuple<float, bool>>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in apps.Values.Select(x => x.Data)) { try { back[a.Key] = Tuple.Create(ducker.Active && Mix.Family(a.Key) == "spotify" ? (float)ducker.Base : (float)glider.Target(a.Key, a.Volume), a.Muted); } catch { } }
            back[""] = Tuple.Create((float)glider.Target("", mixer.MasterVolume), mixer.MasterMuted);
            mixBack = back;
            mixDone.Clear();
            string tracked = TrackedGame();
            bool game = !mix.ContainsKey(Mix.Game);
            foreach (var row in apps.Values) game |= MixOne(row, mix, tracked, false);
            int v;
            if (mix.TryGetValue(Mix.Master, out v)) { SetMasterVolume(v / 100.0); SyncMaster(); }
            mixOn = Mix.Merge(before, text);
            return game;
        }

        bool MixOne(AppRow row, Dictionary<string, int> mix, string tracked, bool now)
        {
            try
            {
                bool game = MixGame(row.Data, tracked);
                mixDone.Add(row.Data.Key);
                int v = Mix.VolumeFor(mix, row.Data.Key, game);
                if (v >= 0) { if (Mix.Family(row.Data.Key) == "spotify") ducker.Forget(); SetAppVolume(row, v / 100.0, now); SyncApp(row); }
                return game;
            }
            catch { return false; }
        }

        /// <summary>Une appli s'ouvre après l'appui sur le bouton : elle prend son volume, une seule fois (ensuite, tes réglages à la main restent).</summary>
        void MixNewcomers()
        {
            if (still || mixOn.Length == 0) return;
            var fresh = apps.Values.Where(a => !mixDone.Contains(a.Data.Key)).ToList();
            if (fresh.Count == 0) return;
            var mix = Mix.Parse(mixOn);
            string tracked = TrackedGame();
            foreach (var row in fresh) MixOne(row, mix, tracked, true);
        }

        /// <summary>L'éditeur : une ligne par appli, cochée ou non, avec son volume.</summary>
        Func<string[]> MixEditor(StackPanel host, string value)
        {
            var now = Mix.Parse(value.Length == 0 ? Mix.InGame : value);
            var off = new Dictionary<string, int>();   // le volume d'une ligne décochée, pour la retrouver
            string tracked = still ? "" : TrackedGame();
            var keys = Mix.Fixed.ToList();
            foreach (var a in apps.Values.Select(x => x.Data).Where(a => Mix.Family(a.Key).Length == 0 && !MixGame(a, tracked)))
            {
                string k = Mix.App + a.Key.ToLowerInvariant();
                if (!keys.Contains(k)) keys.Add(k);
            }
            foreach (var k in now.Keys) if (!keys.Contains(k) && k != Mix.Others) keys.Add(k);
            keys.Add(Mix.Others);

            var starts = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var rows = new StackPanel();
            Action render = null;
            render = () =>
            {
                rows.Children.Clear();
                foreach (var key in keys)
                {
                    string k = key;
                    bool on = now.ContainsKey(k);
                    int old;
                    var g = new Grid { Margin = new Thickness(0, 0, 0, 7), Background = Brushes.Transparent };
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(172) });
                    g.ColumnDefinitions.Add(new ColumnDefinition());
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
                    var mark = Ui.Glyph("\uE73E", 11, Brushes.White);
                    mark.HorizontalAlignment = HorizontalAlignment.Center; mark.VerticalAlignment = VerticalAlignment.Center;
                    var tick = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, Child = mark, Cursor = Cursors.Hand };
                    var name = Ui.Label(Mix.Title(k), 13, Ui.Text, FontWeights.SemiBold);
                    name.VerticalAlignment = VerticalAlignment.Center; name.TextTrimming = TextTrimming.CharacterEllipsis; name.Cursor = Cursors.Hand;
                    var row = apps.Values.FirstOrDefault(a => Mix.App + a.Data.Key.ToLowerInvariant() == k);
                    if (row != null && !k.Contains("#") && !string.IsNullOrEmpty(row.Data.Name)) name.Text = row.Data.Name;
                    var bar = new VolumeBar { VerticalAlignment = VerticalAlignment.Center };
                    bar.Value = (on ? now[k] : off.TryGetValue(k, out old) ? old : 100) / 100.0;
                    var pct = Ui.Label("", 12.5, Ui.Dim, FontWeights.SemiBold);
                    pct.VerticalAlignment = VerticalAlignment.Center; pct.HorizontalAlignment = HorizontalAlignment.Right;
                    Action show = () =>
                    {
                        bool lit = now.ContainsKey(k);
                        tick.Background = lit ? Ui.Accent : Ui.Track; tick.BorderBrush = lit ? Ui.Accent : Ui.PanelLine;
                        mark.Visibility = lit ? Visibility.Visible : Visibility.Hidden;
                        name.Opacity = lit ? 1 : 0.55; bar.Opacity = lit ? 1 : 0.35;
                        pct.Text = lit ? now[k] + " %" : "inchangé";
                    };
                    Action flip = () =>
                    {
                        if (now.ContainsKey(k)) { off[k] = now[k]; now.Remove(k); } else now[k] = (int)Math.Round(bar.Value * 100);
                        show();
                    };
                    tick.MouseLeftButtonUp += (s, e) => { flip(); e.Handled = true; };
                    name.MouseLeftButtonUp += (s, e) => { flip(); e.Handled = true; };
                    bar.ValueChanged += v => { now[k] = (int)Math.Round(v * 100); show(); };
                    show();
                    Grid.SetColumn(name, 1); Grid.SetColumn(bar, 2); Grid.SetColumn(pct, 3);
                    g.Children.Add(tick); g.Children.Add(name); g.Children.Add(bar); g.Children.Add(pct);
                    rows.Children.Add(g);
                }
            };
            Action<string, string, Func<Dictionary<string, int>>> start = (title, tip, make) =>
            {
                var c = Mini(title, () => { var d = make(); now.Clear(); foreach (var x in d) now[x.Key] = x.Value; render(); }, false, tip);
                c.Margin = new Thickness(0, 0, 5, 5);
                starts.Children.Add(c);
            };
            start("En jeu", "Jeu et Discord à fond, Spotify et navigateur à 0", () => Mix.Parse(Mix.InGame));
            start("Musique basse", "Pareil, avec Spotify à 20 %", () => Mix.Parse(Mix.LowMusic));
            start("Tout à 100 %", "Toutes les applis à fond", () => Mix.Parse("jeu=100;discord=100;spotify=100;navigateur=100;autres=100"));
            start("Comme maintenant", "Reprend les volumes du moment", () =>
            {
                var d = new Dictionary<string, int>();
                if (still) return d;
                d[Mix.Master] = (int)Math.Round(mixer.MasterVolume * 100);
                foreach (var a in apps.Values.Select(x => x.Data))
                {
                    string fam = MixGame(a, tracked) ? Mix.Game : Mix.Family(a.Key);
                    string k = fam.Length > 0 ? fam : Mix.App + a.Key.ToLowerInvariant();
                    try { d[k] = a.Muted ? 0 : (int)Math.Round(a.Volume * 100); } catch { }
                    if (!keys.Contains(k)) keys.Insert(keys.Count - 1, k);
                }
                return d;
            });
            host.Children.Add(starts);
            host.Children.Add(rows);
            var test = Mini("Essayer maintenant", () => { if (!still && now.Count > 0) ApplyMix(Mix.Format(now)); }, false, "Règle tout de suite les volumes, sans enregistrer le bouton");
            test.HorizontalAlignment = HorizontalAlignment.Left; test.Margin = new Thickness(0, 4, 0, 0);
            host.Children.Add(test);
            render();
            return () => { var text = Mix.Format(keys.Where(now.ContainsKey).Select(k => new KeyValuePair<string, int>(k, now[k]))); return new[] { text, Mix.Text(text) }; };
        }
    }
}
