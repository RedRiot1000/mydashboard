using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.ServeursApp
{
    /// <summary>« Serveurs » : héberger des serveurs de jeux sur ce PC.</summary>
    public class ServeursModule : Module
    {
        ServeursPage page;
        public static readonly Color[] Accent = { Modules.C("#1D4ED8"), Modules.C("#3B82F6"), Modules.C("#60A5FA") };
        public override string Id { get { return "serveurs"; } }
        public override string Title { get { return "Serveurs"; } }
        public override string Blurb { get { return "Héberge tes serveurs de jeux sur ce PC : installation, démarrage, console."; } }
        public override string Glyph { get { return ""; } }
        public override Color[] Colors { get { return Accent; } }
        protected override FrameworkElement Build() { page = new ServeursPage(Shell.Current.Still); return page; }
        public override void OnShown() { page.Shown(); }
        public override void OnHidden() { if (page != null) page.Hidden(); }
        public override void SelectTab(int i) { if (page != null) page.ShowTab(i); }
        public override bool Busy { get { return Servers.AnyInstalling; } }
        public override string BusyText { get { return "Une installation de serveur est en cours dans « Serveurs »."; } }
        public override void Cancel() { foreach (var e in Servers.Data.Servers.ToList()) Servers.CancelInstall(e); }

        public ServeursModule()
        {
            if (Application.Current != null)
                Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (Shell.Current != null && !Shell.Current.Still && Servers.Data.Servers.Count > 0) Servers.EnsureTimer();
                }), DispatcherPriority.ApplicationIdle);
        }

        public override HomeStatus GetHomeStatus()
        {
            int n = Servers.Data.Servers.Count;
            if (n == 0) return new HomeStatus("Aucun serveur pour l'instant", HomeStatus.Tone.Neutral);
            if (Servers.AnyInstalling) return new HomeStatus("Installation en cours", HomeStatus.Tone.Live);
            int on = Servers.OnlineCount;
            if (on > 0) return new HomeStatus(on + (on > 1 ? " serveurs en ligne" : " serveur en ligne"), HomeStatus.Tone.Good);
            return new HomeStatus(n + (n > 1 ? " serveurs, tous arrêtés" : " serveur, arrêté"), HomeStatus.Tone.Neutral);
        }
    }

    public partial class ServeursPage : Grid
    {
        readonly bool still;
        readonly StackPanel content = new StackPanel { Margin = new Thickness(0, 0, 10, 20) };
        readonly ScrollViewer scroll;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        Action live;
        static readonly Dictionary<string, List<string>> installLogs = new Dictionary<string, List<string>>();

        static readonly Color Green = Modules.C("#34D399"), Amber = Modules.C("#FBBF24"), Red = Modules.C("#F87171"), Blue = Modules.C("#60A5FA"), Grey = Modules.C("#94A3B8");

        public ServeursPage(bool still)
        {
            this.still = still;
            System.Windows.Documents.TextElement.SetFontFamily(this, (FontFamily)Application.Current.FindResource("Ui"));
            scroll = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(28, 22, 18, 0) };
            Children.Add(scroll);
            timer.Tick += (s, e) => { if (live != null) live(); };
            ShowList();
        }

        public void Shown()
        {
            if (still) { Servers.Tick(); Servers.Tick(); if (live != null) live(); return; }
            if (Servers.Data.Servers.Count > 0) Servers.EnsureTimer();
            if (live != null) live();
            timer.Start();
        }

        public void Hidden() { timer.Stop(); }

        /// <summary>Rendus de vérification : 0 liste, 1 choix du jeu, 2 formulaire, 3 page d'un serveur, 4+ réglages du serveur n° (i-4).</summary>
        public void ShowTab(int i)
        {
            if (i == 1) ShowPick();
            else if (i == 2) ShowForm(Catalog.Get("valheim"));
            else if (i == 3 && Servers.Data.Servers.Count > 0) ShowDetail(Servers.Data.Servers[0].Id);
            else if (i == 60) ShowForm(Catalog.Get("minecraft"));
            else if (i == 61) ShowForm(Catalog.Get("factorio"));
            else if (i == 62) ShowForm(Catalog.Get("terraria"));
            else if (i == 63) ShowForm(Catalog.Get("sotf"));
            else if (i == 64) ShowForm(Catalog.Get("l4d2"));
            else if (i == 65) ShowForm(Catalog.Get("dst"));
            else if (i == 40 && Servers.Data.Servers.Count > 0) ShowMove(Servers.Data.Servers[0].Id);
            else if (i == 41 && Servers.Data.Servers.Count > 0) ShowDuplicate(Servers.Data.Servers[0].Id);
            else if (i >= 42 && i < 60 && Servers.Data.Servers.Count > i - 42) ShowDetail(Servers.Data.Servers[i - 42].Id);
            else if (i >= 20 && i < 40 && Servers.Data.Servers.Count > i - 20) ShowMods(Servers.Data.Servers[i - 20].Id);
            else if (i >= 4 && i < 20 && Servers.Data.Servers.Count > i - 4) ShowSettings(Servers.Data.Servers[i - 4].Id);
            else ShowList();
            if (still) { Servers.Tick(); Servers.Tick(); if (live != null) live(); }
        }

        void Reset() { content.Children.Clear(); live = null; scroll.ScrollToTop(); }

        // ================================================================== petits éléments

        void Header(string title, string sub, UIElement right)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 16), LastChildFill = true };
            if (right != null) { DockPanel.SetDock(right, Dock.Right); row.Children.Add(right); }
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            left.Children.Add(Ui.GlyphTile("", 42, 20, 13, ServeursModule.Accent));
            var tt = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            tt.Children.Add(Ui.Text(title, 22, FontWeights.Bold, "Text", new Thickness(0)));
            tt.Children.Add(Ui.Text(sub, 12, FontWeights.Normal, "FaintText", new Thickness(0, -2, 0, 0)));
            left.Children.Add(tt);
            row.Children.Add(left);
            content.Children.Add(row);
        }

        void Back(string text, Action go)
        {
            var b = Ui.Button("Link", Ui.IconLabel("", text), go);
            b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 0, 0, 10);
            content.Children.Add(b);
        }

        static Border Badge(GameDef g, double size)
        {
            var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.3), Background = Ui.Gradient(new[] { g.Colors[0], g.Colors[1], g.Colors[1] }) };
            b.Child = new TextBlock { Text = g.Short, Foreground = Brushes.White, FontWeight = FontWeights.Bold, FontSize = size * 0.36, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            // la vraie icône Steam du jeu, dès qu'elle est là (sinon les initiales restent)
            Action<System.Windows.Media.Imaging.BitmapSource> show = img =>
            {
                var brush = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
                brush.Freeze();
                b.Background = brush; b.Child = null;
                b.BorderThickness = new Thickness(1); b.BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255));
            };
            var art = GameArt.Get(g.SteamGame, !Shell.Current.Still, show);
            if (art != null) show(art);
            return b;
        }

        static void StateInfo(ServerEntry e, Runtime r, out string text, out Color color)
        {
            switch (r.State)
            {
                case ServerState.NotInstalled: text = "Pas installé"; color = Grey; break;
                case ServerState.Installing: text = r.Progress >= 0 ? "Installation " + r.Progress.ToString("0") + " %" : "Installation…"; color = Blue; break;
                case ServerState.Starting: text = "Démarrage…"; color = Amber; break;
                case ServerState.Online: text = "En ligne"; color = Green; break;
                case ServerState.Stopping: text = "Arrêt…"; color = Amber; break;
                case ServerState.Crashed: text = "Planté"; color = Red; break;
                default: text = "Arrêté"; color = Grey; break;
            }
        }

        static Border Pill(out TextBlock text)
        {
            text = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold };
            return new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 3, 9, 4), VerticalAlignment = VerticalAlignment.Center, Child = text };
        }

        static void SetPill(Border pill, TextBlock t, ServerEntry e, Runtime r)
        {
            string s; Color c; StateInfo(e, r, out s, out c);
            t.Text = (r.State == ServerState.Online ? "● " : "") + s; t.Foreground = new SolidColorBrush(c);
            pill.Background = new SolidColorBrush(Color.FromArgb(0x26, c.R, c.G, c.B));
        }

        static string Cpu(double v) { return v.ToString(v < 10 ? "0.0" : "0") + " %"; }

        // ================================================================== liste

        void ShowList()
        {
            Reset();
            Header("Serveurs", "Tes serveurs de jeux, hébergés sur ce PC", Ui.Button("Primary", Ui.IconLabel("", "Ajouter un serveur"), ShowPick));
            var list = Servers.Data.Servers.ToList();
            if (list.Count == 0)
            {
                var sp = new StackPanel { Margin = new Thickness(6) };
                sp.Children.Add(Ui.Text("Aucun serveur pour l'instant", 16, FontWeights.SemiBold, "Text", new Thickness(0)));
                var t = Ui.Text("Choisis un jeu : MyDashboard installe son serveur officiel avec SteamCMD (l'outil de Valve), le lance sans fenêtre et te montre sa console. "
                    + "Il continue de tourner si tu fermes MyDashboard, et s'arrête quand le PC s'éteint.", 13, FontWeights.Normal, "SubText", new Thickness(0, 6, 0, 14));
                sp.Children.Add(t);
                var games = new WrapPanel();
                foreach (var g in Catalog.Visible) { var bd = Badge(g, 30); bd.Margin = new Thickness(0, 0, 8, 8); bd.ToolTip = g.Name; games.Children.Add(bd); }
                sp.Children.Add(games);
                var go = Ui.Button("Primary", Ui.IconLabel("", "Ajouter mon premier serveur"), ShowPick);
                go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 8, 0, 0);
                sp.Children.Add(go);
                content.Children.Add(Ui.Card(sp, new Thickness(18, 16, 18, 18)));
                return;
            }

            content.Children.Add(NetSummary());
            content.Children.Add(ListAlerts(list));
            var updates = new List<Action>();
            foreach (var e in list)
            {
                var g = Catalog.Get(e.Game); if (g == null) continue;
                var grid = new Grid { Margin = new Thickness(0) };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.Children.Add(Badge(g, 44));
                var names = new StackPanel { Margin = new Thickness(14, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
                var nm = Ui.Text(e.Name, 15, FontWeights.SemiBold, "Text", new Thickness(0)); nm.TextWrapping = TextWrapping.NoWrap; nm.TextTrimming = TextTrimming.CharacterEllipsis;
                names.Children.Add(nm);
                var sub = Ui.Text(g.Name + "  ·  port " + e.Port + (Watch.UpdateAvailable(e) ? "  ·  mise à jour disponible" : "") + (e.Whitelist ? "  ·  liste blanche" : "") + (!string.IsNullOrEmpty(e.CurrentWorld) && e.Worlds != null && e.Worlds.Count > 1 ? "  ·  monde « " + e.CurrentWorld + " »" : ""), 12, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)); sub.TextWrapping = TextWrapping.NoWrap; sub.TextTrimming = TextTrimming.CharacterEllipsis;
                names.Children.Add(sub);
                Grid.SetColumn(names, 1); grid.Children.Add(names);
                var stats = Ui.Text("", 12, FontWeights.Normal, "SubText", new Thickness(0)); stats.VerticalAlignment = VerticalAlignment.Center; stats.TextWrapping = TextWrapping.NoWrap;
                Grid.SetColumn(stats, 2); grid.Children.Add(stats);
                TextBlock pt; var pill = Pill(out pt); pill.HorizontalAlignment = HorizontalAlignment.Left;
                Grid.SetColumn(pill, 3); grid.Children.Add(pill);
                var act = new ContentControl { VerticalAlignment = VerticalAlignment.Center, MinWidth = 120 };
                Grid.SetColumn(act, 4); grid.Children.Add(act);
                var card = Ui.Card(grid, new Thickness(16, 12, 16, 12));
                card.Margin = new Thickness(0, 0, 0, 10); card.Cursor = Cursors.Hand;
                string id = e.Id;
                card.MouseLeftButtonUp += (s, ev) => ShowDetail(id);
                content.Children.Add(card);
                ServerState shown = (ServerState)(-1);
                var entry = e;
                updates.Add(() =>
                {
                    var r = Servers.Rt(entry.Id);
                    SetPill(pill, pt, entry, r);
                    stats.Text = r.Pids.Count > 0 ? Cpu(r.Cpu) + " · " + Servers.Gb(r.Ram) : r.State == ServerState.Installing && r.ProgressText != null ? "" : "";
                    if (r.State != shown) { shown = r.State; act.Content = MainButton(entry, r); }
                });
            }
            var foot = Ui.Text("Les serveurs continuent de tourner si tu fermes MyDashboard (il les retrouve en se rouvrant) et s'arrêtent quand le PC s'éteint. "
                + "L'adresse à donner aux potes et l'ouverture des ports de la box sont sur la page de chaque serveur.", 12, FontWeights.Normal, "FaintText", new Thickness(4, 6, 0, 0));
            content.Children.Add(foot);
            live = () => { foreach (var u in updates) u(); };
            live();
        }

        /// <summary>Le bouton principal selon l'état : Installer, Démarrer, Arrêter…</summary>
        Button MainButton(ServerEntry e, Runtime r)
        {
            Button b;
            switch (r.State)
            {
                case ServerState.NotInstalled: b = Ui.Button("Primary", Ui.IconLabel("", "Installer"), () => DoInstall(e)); break;
                case ServerState.Installing: b = Ui.Button("Ghost", Ui.IconLabel("", "Annuler"), () => Servers.CancelInstall(e)); break;
                case ServerState.Starting:
                case ServerState.Online: b = Ui.Button("Ghost", Ui.IconLabel("", "Arrêter"), () => DoStop(e)); break;
                case ServerState.Stopping: b = Ui.Button("Ghost", Ui.IconLabel("", "Arrêt…"), null); b.IsEnabled = false; break;
                default: b = Ui.Button("Primary", Ui.IconLabel("", "Démarrer"), () => DoStart(e)); break;
            }
            b.IsEnabled = b.IsEnabled && !still;
            return b;
        }

        // ================================================================== choix du jeu

        void ShowPick()
        {
            Reset();
            Back("Tous les serveurs", ShowList);
            Header("Ajouter un serveur", "Choisis le jeu", null);
            var grid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -10, 0) };
            foreach (var g in Catalog.Visible)
            {
                var sp = new StackPanel();
                var top = new StackPanel { Orientation = Orientation.Horizontal };
                top.Children.Add(Badge(g, 38));
                var nm = Ui.Text(g.Name, 14.5, FontWeights.SemiBold, "Text", new Thickness(12, 0, 0, 0)); nm.VerticalAlignment = VerticalAlignment.Center; nm.MaxWidth = 190;
                top.Children.Add(nm);
                sp.Children.Add(top);
                sp.Children.Add(Ui.Text(g.Blurb, 12, FontWeights.Normal, "SubText", new Thickness(0, 10, 0, 0)));
                sp.Children.Add(Ui.Text("≈ " + g.SizeGo + " Go sur le disque  ·  mémoire " + g.Ram, 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 6, 0, 0)));
                var card = Ui.Card(sp, new Thickness(16, 14, 16, 14));
                card.Margin = new Thickness(0, 0, 10, 10); card.Cursor = Cursors.Hand;
                var game = g;
                card.MouseLeftButtonUp += (s, ev) => ShowForm(game);
                grid.Children.Add(card);
            }
            content.Children.Add(grid);
        }

        // ================================================================== formulaire

        static TextBox Field(string text)
        {
            var t = new TextBox { Text = text ?? "" };
            t.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            return t;
        }

        void Row(Panel p, string label, UIElement control, string hint)
        {
            p.Children.Add(Ui.Text(label, 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 12, 0, 5)));
            p.Children.Add(control);
            if (hint != null) p.Children.Add(Ui.Text(hint, 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 4, 0, 0)));
        }

        void ShowForm(GameDef g)
        {
            // pendant que Scotty remplit le formulaire : on regarde si ces ports sont déjà pris ailleurs (pour que Create les évite)
            if (!still)
                Task.Run(() =>
                {
                    try
                    {
                        if (NetAccess.Info == null) NetAccess.Refresh();
                        if (FreeboxApi.HasToken) FreeboxApi.Refresh();
                        NetAccess.ProbeSteam(g.Ports.Where(p => p.Udp).Select(p => g.DefaultPort + p.Offset), true);
                    }
                    catch { }
                });
            Reset();
            Back("Choisir un autre jeu", ShowPick);
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            head.Children.Add(Badge(g, 42));
            var ht = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            ht.Children.Add(Ui.Text("Nouveau serveur " + g.Name, 22, FontWeights.Bold, "Text", new Thickness(0)));
            ht.Children.Add(Ui.Text("≈ " + g.SizeGo + " Go sur le disque  ·  mémoire " + g.Ram + "  ·  ports " + g.PortsText(new ServerEntry { Port = g.DefaultPort }), 12, FontWeights.Normal, "FaintText", new Thickness(0, -2, 0, 0)));
            head.Children.Add(ht);
            content.Children.Add(head);

            var form = new StackPanel { Width = 640, HorizontalAlignment = HorizontalAlignment.Left };
            var name = Field("Serveur " + g.Name);
            Row(form, "Nom du serveur", name, "C'est le nom que tes potes verront dans la liste des serveurs.");
            TextBox pw = null, players, world = null, token = null;
            if (g.HasPassword)
            {
                pw = Field(g.PasswordRequired ? Servers.Secret(8).ToLowerInvariant() : "");
                Row(form, g.PasswordRequired ? "Mot de passe pour entrer" : "Mot de passe pour entrer (vide = ouvert à tous)", pw,
                    g.PasswordMin > 0 ? "Au moins " + g.PasswordMin + " caractères." : null);
            }
            players = Field(g.DefaultPlayers.ToString());
            players.Width = 120; players.HorizontalAlignment = HorizontalAlignment.Left;
            Row(form, "Joueurs au maximum", players, "Entre 1 et " + g.MaxPlayersLimit + ".");
            if (g.WorldLabel != null)
            {
                world = Field(g.Id == "rust" ? new Random().Next(1, 2147483).ToString() : g.WorldDefault);
                Row(form, g.WorldLabel, world, null);
            }
            string branch = null;
            if (g.Branches != null)
            {
                var bp = new WrapPanel();
                foreach (var br in g.Branches)
                {
                    var rb = new RadioButton { Content = br[1], GroupName = "branche-" + g.Id, IsChecked = br[0] == "", Margin = new Thickness(0, 0, 8, 0) };
                    rb.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
                    var val = br[0];
                    rb.Checked += (s, ev) => branch = val;
                    bp.Children.Add(rb);
                }
                Row(form, "Version du jeu", bp, "Prends la même version que celle que vous jouez.");
            }
            if (g.HasToken)
            {
                token = Field("");
                Row(form, g.TokenLabel ?? "Jeton GSLT (facultatif)", token, g.TokenHint ?? "Sans jeton, seul ton réseau local peut se connecter.");
            }

            var dirRow = new DockPanel();
            var dir = Field(Path.Combine(Servers.DefaultRoot(), Servers.Slug(name.Text)));
            bool dirEdited = false;
            var pick = Ui.Button("Ghost", Ui.IconLabel("", "Choisir…"), () =>
            {
                var p = FolderPicker.Pick(Window.GetWindow(this), "Dans quel dossier ranger le serveur ?", Path.GetDirectoryName(dir.Text));
                if (p != null) { dir.Text = Path.Combine(p, Servers.Slug(name.Text)); dirEdited = true; }
            });
            pick.Margin = new Thickness(8, 0, 0, 0); pick.IsEnabled = !still;
            DockPanel.SetDock(pick, Dock.Right);
            dirRow.Children.Add(pick); dirRow.Children.Add(dir);
            var space = Ui.Text("", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 4, 0, 0));
            Row(form, "Dossier du serveur", dirRow, null);
            form.Children.Add(space);
            Action showSpace = () =>
            {
                long free = Servers.FreeBytes(dir.Text);
                bool low = free >= 0 && free < (long)(g.SizeGo * 1.15 * (1L << 30));
                space.Text = "Place nécessaire : environ " + g.SizeGo + " Go" + (free >= 0 ? "  ·  libre sur " + Path.GetPathRoot(Path.GetFullPath(dir.Text)) + " : " + Servers.Gb(free) : "")
                    + (low ? "  ·  pas assez de place !" : "")
                    + (DiskFailing(dir.Text) ? "  ·  ce disque va lâcher : choisis-en un autre !" : "")
                    + (File.Exists(Path.Combine(dir.Text, g.Exe)) ? "  ·  un serveur est déjà installé ici : il sera repris" : "");
                space.Foreground = low || DiskFailing(dir.Text) ? new SolidColorBrush(Red) : Ui.Res("FaintText");
            };
            name.TextChanged += (s, ev) => { if (!dirEdited) dir.Text = Path.Combine(Path.GetDirectoryName(dir.Text) ?? Servers.DefaultRoot(), Servers.Slug(name.Text)); };
            dir.TextChanged += (s, ev) => { if (dir.IsKeyboardFocused) dirEdited = true; try { showSpace(); } catch { space.Text = ""; } };
            try { showSpace(); } catch { }

            if (g.Note != null)
            {
                var note = Ui.Text(g.Note, 12.5, FontWeights.Normal, "SubText", new Thickness(0));
                var nc = Ui.Card(note, new Thickness(14, 10, 14, 10)); nc.Margin = new Thickness(0, 16, 0, 0);
                form.Children.Add(nc);
            }
            CheckBox eula = null;
            if (g.Id == "minecraft")
            {
                eula = Ui.Toggle("J'accepte le CLUF de Minecraft (les règles de Mojang pour héberger un serveur)", false, on => { });
                eula.Margin = new Thickness(0, 14, 0, 0); eula.IsEnabled = !still;
                form.Children.Add(eula);
                var read = Ui.Button("Link", Ui.IconLabel("", "Lire le CLUF (aka.ms/MinecraftEULA)"), () => { try { Process.Start("https://aka.ms/MinecraftEULA"); } catch { } });
                read.HorizontalAlignment = HorizontalAlignment.Left; read.IsEnabled = !still;
                form.Children.Add(read);
            }
            if (g.Id == "factorio" && NewGames.FactorioGame() == null)
            {
                var nf = Ui.Text("Factorio n'est pas trouvé sur ce PC : le serveur Windows de Factorio, c'est le jeu lui-même. Installe-le d'abord (Steam ou factorio.com).",
                    12.5, FontWeights.SemiBold, null, new Thickness(0, 14, 0, 0));
                nf.Foreground = new SolidColorBrush(Amber);
                form.Children.Add(nf);
            }
            var error = Ui.Text("", 12.5, FontWeights.SemiBold, null, new Thickness(0, 14, 0, 0)); error.Foreground = new SolidColorBrush(Red);
            error.Visibility = Visibility.Collapsed;
            form.Children.Add(error);
            var go = Ui.Button("Primary", Ui.IconLabel("", "Installer le serveur"), () =>
            {
                string err = null;
                string n = Catalog.Clean(name.Text);
                int pl;
                string pass = pw == null ? "" : pw.Text.Trim();
                if (n.Length < 3) err = "Donne un nom d'au moins 3 caractères au serveur.";
                else if (eula != null && eula.IsChecked != true) err = "Pour héberger un serveur Minecraft, il faut accepter le CLUF de Minecraft (case ci-dessus).";
                else if (!int.TryParse(players.Text.Trim(), out pl) || pl < 1 || pl > g.MaxPlayersLimit) err = "Le nombre de joueurs doit être entre 1 et " + g.MaxPlayersLimit + ".";
                else if (g.PasswordRequired && pass.Length < g.PasswordMin) err = "Le mot de passe doit faire au moins " + g.PasswordMin + " caractères.";
                else if (g.Id == "valheim" && pass.Length > 0 && n.IndexOf(pass, StringComparison.OrdinalIgnoreCase) >= 0) err = "Valheim refuse un mot de passe contenu dans le nom du serveur.";
                else if (string.IsNullOrWhiteSpace(dir.Text) || !Path.IsPathRooted(dir.Text) || Path.GetPathRoot(dir.Text).TrimEnd('\\') == dir.Text.TrimEnd('\\')) err = "Choisis un dossier complet (pas la racine d'un disque).";
                else if (Servers.Data.Servers.Any(s => string.Equals(Path.GetFullPath(s.Dir).TrimEnd('\\'), Path.GetFullPath(dir.Text).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)))
                    err = "Un autre serveur utilise déjà ce dossier.";
                else if (Directory.Exists(dir.Text) && Directory.EnumerateFileSystemEntries(dir.Text).Any() && !File.Exists(Path.Combine(dir.Text, g.Exe)))
                    err = "Ce dossier contient déjà autre chose : choisis un dossier vide ou nouveau.";
                if (err != null) { error.Text = err; error.Visibility = Visibility.Visible; return; }
                pl = int.Parse(players.Text.Trim());
                long free = Servers.FreeBytes(dir.Text);
                bool reuse = File.Exists(Path.Combine(dir.Text, g.Exe));
                if (!reuse && free >= 0 && free < (long)(g.SizeGo * 1.15 * (1L << 30))
                    && MessageBox.Show(Window.GetWindow(this), "Il reste " + Servers.Gb(free) + " sur ce disque et le serveur " + g.Name + " en demande environ " + g.SizeGo + " Go.\n\nInstaller quand même ?", "Serveurs", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                    return;
                var e = Servers.Create(g, n, Path.GetFullPath(dir.Text), pass, pl, world == null ? null : world.Text.Trim(), branch, token == null ? null : token.Text.Trim());
                Servers.EnsureTimer();
                if (reuse) { e.Installed = true; Servers.Save(); Shell.Current.Toast("Serveur existant repris", ""); ShowDetail(e.Id); return; }
                ShowDetail(e.Id);
                DoInstall(e);
            });
            go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 16, 0, 0); go.IsEnabled = !still;
            form.Children.Add(go);
            form.Children.Add(Ui.Text(g.InstallNote ?? "La première fois, MyDashboard télécharge SteamCMD (3 Mo, l'outil officiel de Valve), qui télécharge ensuite le serveur.", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 8, 0, 0)));
            content.Children.Add(Ui.Card(form, new Thickness(20, 6, 20, 20)));
        }

        // ================================================================== page d'un serveur

        void ShowDetail(string id)
        {
            var e = Servers.Find(id);
            if (e == null) { ShowList(); return; }
            var g = Catalog.Get(e.Game);
            Reset();
            Back("Tous les serveurs", ShowList);

            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            TextBlock pt; var pill = Pill(out pt);
            DockPanel.SetDock(pill, Dock.Right); head.Children.Add(pill);
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            left.Children.Add(Badge(g, 46));
            var ht = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            ht.Children.Add(Ui.Text(e.Name, 22, FontWeights.Bold, "Text", new Thickness(0)));
            ht.Children.Add(Ui.Text(g.Name + "  ·  " + e.Dir, 12, FontWeights.Normal, "FaintText", new Thickness(0, -2, 0, 0)));
            left.Children.Add(ht);
            head.Children.Add(left);
            content.Children.Add(head);

            var msg = Ui.Text("", 12.5, FontWeights.SemiBold, null, new Thickness(2, 0, 0, 10));
            content.Children.Add(msg);
            Action alertsRefresh;
            content.Children.Add(Alerts(e, g, out alertsRefresh));

            // installation en cours
            var prog = new StackPanel();
            var progText = Ui.Text("", 13, FontWeights.SemiBold, "Text", new Thickness(0, 0, 0, 8));
            prog.Children.Add(progText);
            var track = new Border { Height = 8, CornerRadius = new CornerRadius(4) };
            track.Background = new SolidColorBrush(Color.FromArgb(0x30, 0x94, 0xA3, 0xB8));
            var fill = new Border { Height = 8, CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Left, Background = Ui.Gradient(ServeursModule.Accent), Width = 0 };
            var trackGrid = new Grid(); trackGrid.Children.Add(track); trackGrid.Children.Add(fill);
            prog.Children.Add(trackGrid);
            var progCard = Ui.Card(prog, new Thickness(18, 14, 18, 16)); progCard.Margin = new Thickness(0, 0, 0, 12);
            content.Children.Add(progCard);

            var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            content.Children.Add(actions);

            // tuiles
            var tiles = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, -10, 0) };
            TextBlock stV, stS, cpuV, cpuS, ramV, ramS, adrV, adrS;
            tiles.Children.Add(Tile("", "État", out stV, out stS));
            tiles.Children.Add(Tile("", "Processeur", out cpuV, out cpuS));
            tiles.Children.Add(Tile("", "Mémoire", out ramV, out ramS));
            tiles.Children.Add(Tile("", "Adresse pour tes potes", out adrV, out adrS));
            content.Children.Add(tiles);
            content.Children.Add(NetCard(e, g, adrV));
            Action playersUpdate;
            content.Children.Add(PlayersCard(e, g, out playersUpdate));
            content.Children.Add(ReachCard(e, g));
            Action histTick, statsTick, worldsTick = null, rustTick = null;
            content.Children.Add(HistoryCard(e, g, out histTick));
            if (adrV.Text == "—") adrV.Text = "…";
            adrS.Text = "toi, sur ce PC : " + Servers.LocalIp() + ":" + (e.Port + g.JoinOffset);
            ramS.Text = "prévu : " + g.Ram;
            cpuS.Text = "de tout le processeur";

            if (g.Note != null)
            {
                var nc = Ui.Card(Ui.Text(g.Note, 12.5, FontWeights.Normal, "SubText", new Thickness(0)), new Thickness(16, 10, 16, 10));
                nc.Margin = new Thickness(0, 12, 0, 0);
                content.Children.Add(nc);
            }

            var auto = Ui.Toggle("Le relancer tout seul s'il plante (3 fois au plus en 10 minutes)", e.AutoRestart, on => { e.AutoRestart = on; Servers.Save(); });
            auto.Margin = new Thickness(2, 14, 0, 0); auto.IsEnabled = !still;
            content.Children.Add(auto);
            if (g.SaveDirs != null) content.Children.Add(MaintCard(e, g));
            if (Worlds.Supported(g)) content.Children.Add(WorldsCard(e, g, out worldsTick));
            if (e.Game == "rust") content.Children.Add(RustCard(e, out rustTick));
            content.Children.Add(StatsCard(e, out statsTick));
            Action careTick;
            content.Children.Add(CareCard(e, g, out careTick));
            content.Children.Add(MessagesCard(e, g));

            // console
            var cp = new StackPanel();
            var ch = new DockPanel();
            var openLog = Ui.Button("Link", Ui.IconLabel("", "Ouvrir le journal complet"), () =>
            {
                var p = g.LogPath(e);
                if (File.Exists(p)) try { Process.Start(p); } catch { }
            });
            openLog.IsEnabled = !still;
            DockPanel.SetDock(openLog, Dock.Right); ch.Children.Add(openLog);
            ch.Children.Add(Ui.Text("Console", 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            cp.Children.Add(ch);
            var console = new TextBox
            {
                IsReadOnly = true, FontFamily = new FontFamily("Consolas"), FontSize = 12, Height = 340, Margin = new Thickness(0, 10, 0, 0),
                Background = new SolidColorBrush(Modules.C("#0B1220")), Foreground = new SolidColorBrush(Modules.C("#CBD5E1")),
                BorderThickness = new Thickness(0), Padding = new Thickness(10, 8, 10, 8),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.NoWrap
            };
            cp.Children.Add(console);
            TextBox cmd = null; Button send = null; WrapPanel quick = null;
            if (g.Rcon != RconKind.None)
            {
                ConsoleInput(cp, e, g, out cmd, out send, out quick);
            }
            else cp.Children.Add(Ui.Text(g.Name + " n'a pas de console à distance : les commandes d'admin se tapent dans le jeu.", 12, FontWeights.Normal, "FaintText", new Thickness(0, 10, 0, 0)));
            var cc = Ui.Card(cp, new Thickness(18, 14, 18, 16)); cc.Margin = new Thickness(0, 14, 0, 0);
            content.Children.Add(cc);

            ServerState shown = (ServerState)(-1); DateTime? shownCd = null;
            long lastLen = -2; int lastInstallCount = -1;
            live = () =>
            {
                var r = Servers.Rt(e.Id);
                SetPill(pill, pt, e, r);
                msg.Text = r.Message ?? ""; msg.Visibility = r.Message == null ? Visibility.Collapsed : Visibility.Visible;
                msg.Foreground = new SolidColorBrush(r.MessageBad ? Amber : Green);
                progCard.Visibility = r.State == ServerState.Installing ? Visibility.Visible : Visibility.Collapsed;
                if (r.State == ServerState.Installing)
                {
                    progText.Text = r.ProgressText ?? "Installation…";
                    double w = trackGrid.ActualWidth > 0 ? trackGrid.ActualWidth : 600;
                    fill.Width = r.Progress >= 0 ? Math.Max(8, w * r.Progress / 100) : 8;
                }
                var cdAt = Care.Of(e.Id).CountdownAt;
                if (r.State != shown || cdAt != shownCd) { shown = r.State; shownCd = cdAt; FillActions(actions, e, r); alertsRefresh(); }
                careTick();
                histTick(); statsTick(); if (worldsTick != null) worldsTick(); if (rustTick != null) rustTick();
                string s; Color c; StateInfo(e, r, out s, out c);
                stV.Text = s; stV.Foreground = new SolidColorBrush(c);
                stS.Text = r.Since != null ? "depuis " + r.Since.Value.ToString("HH:mm") + (r.Since.Value.Date != DateTime.Today ? " (" + r.Since.Value.ToString("dd/MM") + ")" : "")
                    : r.State == ServerState.NotInstalled ? "à installer" : e.Build != null ? "version " + e.Build : " ";
                bool run = r.Pids.Count > 0;
                cpuV.Text = run ? Cpu(r.Cpu) : "—";
                ramV.Text = run ? Servers.Gb(r.Ram) : "—";
                if (cmd != null) { bool ok = (r.State == ServerState.Online || r.State == ServerState.Starting) && !still; cmd.IsEnabled = ok; send.IsEnabled = ok; quick.IsEnabled = ok; }
                playersUpdate();

                // console : journal d'installation, sinon celui du serveur
                List<string> il; lock (installLogs) installLogs.TryGetValue(e.Id, out il);
                string logPath = g.LogPath(e);
                bool showInstall = il != null && (r.State == ServerState.Installing || !File.Exists(logPath));
                if (showInstall)
                {
                    int n; string txt;
                    lock (installLogs) { n = il.Count; txt = string.Join("\r\n", il); }
                    if (n != lastInstallCount) { lastInstallCount = n; SetConsole(console, txt); }
                    lastLen = -2;
                }
                else
                {
                    long len = -1; try { var fi = new FileInfo(logPath); if (fi.Exists) len = fi.Length; } catch { }
                    if (len != lastLen)
                    {
                        lastLen = len;
                        string txt = len < 0 ? (r.State == ServerState.NotInstalled ? "Le serveur n'est pas encore installé." : "Rien pour l'instant : la console s'affiche ici quand le serveur tourne.")
                            : Servers.Tail(logPath, 48 * 1024);
                        SetConsole(console, txt);
                    }
                }
            };
            live();
        }

        static void SetConsole(TextBox console, string text)
        {
            var sv = console.Template != null ? console.Template.FindName("PART_ContentHost", console) as ScrollViewer : null;
            bool atEnd = sv == null || sv.VerticalOffset >= sv.ScrollableHeight - 4;
            console.Text = text;
            if (atEnd) console.ScrollToEnd();
        }

        UIElement Tile(string glyph, string label, out TextBlock value, out TextBlock sub)
        {
            var p = new StackPanel();
            var h = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Ui.Icon(glyph, 12, "FaintText"); ic.Margin = new Thickness(0, 1, 7, 0);
            h.Children.Add(ic);
            h.Children.Add(Ui.Text(label, 12, FontWeights.Normal, "FaintText", new Thickness(0)));
            p.Children.Add(h);
            value = Ui.Text("—", 20, FontWeights.Bold, "Text", new Thickness(0, 6, 0, 0)); value.TextWrapping = TextWrapping.NoWrap; value.TextTrimming = TextTrimming.CharacterEllipsis;
            sub = Ui.Text(" ", 11.5, FontWeights.Normal, "SubText", new Thickness(0, 1, 0, 0));
            sub.TextWrapping = TextWrapping.NoWrap; sub.TextTrimming = TextTrimming.CharacterEllipsis;
            p.Children.Add(value); p.Children.Add(sub);
            var card = Ui.Card(p, new Thickness(16, 12, 16, 12)); card.Margin = new Thickness(0, 0, 10, 0);
            return card;
        }

        void FillActions(WrapPanel a, ServerEntry e, Runtime r)
        {
            a.Children.Clear();
            Action<Button> add = b => { b.Margin = new Thickness(0, 0, 8, 0); if (still) b.IsEnabled = false; a.Children.Add(b); };
            add(MainButton(e, r));
            bool running = r.State == ServerState.Online || r.State == ServerState.Starting;
            if (running) add(Ui.Button("Ghost", Ui.IconLabel("", "Redémarrer"), () => DoRestart(e)));
            var cd = Care.Of(e.Id);
            if (running && cd.CountdownAt != null)
                add(Ui.Button("Ghost", Ui.IconLabel("", "Annuler " + (cd.CountdownRestart ? "le redémarrage" : "l'arrêt") + " de " + cd.CountdownAt.Value.ToString("HH:mm")), () => { Care.Cancel(e); if (live != null) live(); }));
            if (r.State == ServerState.Stopped || r.State == ServerState.Crashed) add(Ui.Button("Ghost", Ui.IconLabel("", "Mettre à jour"), () => DoInstall(e)));
            if (r.State != ServerState.Installing && (Mods.Def(e.Game) != null || Catalog.Get(e.Game).ModsNote != null)) add(Ui.Button("Ghost", Ui.IconLabel("\uE74C", "Mods"), () => ShowMods(e.Id)));
            if (r.State != ServerState.Installing) add(Ui.Button("Ghost", Ui.IconLabel("", "Réglages"), () => ShowSettings(e.Id)));
            if (r.State == ServerState.Stopped || r.State == ServerState.Crashed)
            {
                add(Ui.Button("Ghost", Ui.IconLabel("", "Déplacer…"), () => ShowMove(e.Id)));
                add(Ui.Button("Ghost", Ui.IconLabel("", "Dupliquer…"), () => ShowDuplicate(e.Id)));
            }
            add(Ui.Button("Ghost", Ui.IconLabel("", "Ouvrir le dossier"), () => { if (Directory.Exists(e.Dir)) try { Process.Start("explorer.exe", "\"" + e.Dir + "\""); } catch { } }));
            if (running || r.State == ServerState.Stopping) add(Ui.Button("Link", Ui.IconLabel("", "Forcer l'arrêt"), () =>
            {
                if (MessageBox.Show(Window.GetWindow(this), "Forcer l'arrêt coupe le serveur sans lui laisser le temps de sauvegarder.\nLe monde revient à la dernière sauvegarde automatique.\n\nForcer quand même ?", "Serveurs", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                    Task.Run(() => Servers.ForceStop(e));
            }));
            if (r.State == ServerState.Stopped || r.State == ServerState.NotInstalled || r.State == ServerState.Crashed)
                add(Ui.Button("Link", Ui.IconLabel("", "Retirer…"), () => DoRemove(e)));
        }

        // ================================================================== accès depuis Internet

        /// <summary>Résumé de la connexion en haut de la liste.</summary>
        UIElement NetSummary()
        {
            var t = Ui.Text("Vérification de ta connexion…", 12.5, FontWeights.Normal, "SubText", new Thickness(0));
            var sp = new StackPanel();
            sp.Children.Add(t);
            // redirections de la box : Freebox lue par son API (après autorisation), sinon où regarder selon la box
            var fbp = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            sp.Children.Add(fbp);
            Action<NetInfo> renderBox = null;
            renderBox = n =>
            {
                fbp.Children.Clear();
                bool isFree = FreeboxApi.State != "pas-freebox" && FreeboxApi.State != "inconnu" || (n != null && n.Box != null && (n.Box.Name ?? "").IndexOf("Freebox", StringComparison.OrdinalIgnoreCase) >= 0);
                if (!isFree)
                {
                    if (n != null) fbp.Children.Add(Ui.Text("Les redirections faites à la main dans la box ne se voient pas d'ici. Où les regarder — " + NetAccess.BoxHelp(n)
                        + " MyDashboard repère aussi tout seul un serveur de jeu déjà allumé sur ton réseau.", 11.5, FontWeights.Normal, "FaintText", new Thickness(0)));
                    return;
                }
                var line = new DockPanel();
                string msg; Color col = Grey; Button act = null;
                switch (FreeboxApi.State)
                {
                    case "autorise":
                        var others = (FreeboxApi.Redirects ?? new List<BoxRedirect>()).Where(r => r.Enabled && r.LanIp != (n != null ? n.LocalIp : Servers.LocalIp())).ToList();
                        msg = "Freebox : MyDashboard lit ses redirections (" + (FreeboxApi.Redirects ?? new List<BoxRedirect>()).Count + ")"
                            + (others.Count > 0 ? ". Déjà prises par d'autres appareils, donc évitées : " + string.Join(", ", others.Select(r => (r.WanStart == r.WanEnd ? r.WanStart.ToString() : r.WanStart + "-" + r.WanEnd) + " " + r.Proto + " → " + (r.Host.Length > 0 ? r.Host : r.LanIp)).Take(8)) + "." : ", aucune vers un autre appareil.");
                        col = Green;
                        break;
                    case "en-attente": msg = "Regarde l'écran du Freebox Server : appuie sur la flèche droite pour autoriser MyDashboard."; col = Amber; break;
                    case "droits": msg = "Freebox : MyDashboard est autorisé mais n'a pas le droit de lire les redirections. Dans Freebox OS → Paramètres de la Freebox → Gestion des accès → Applications → MyDashboard, coche « Modification des réglages de la Freebox »."; col = Amber;
                        act = Ui.Button("Ghost", "Réessayer", null); break;
                    case "refuse": msg = "Freebox : autorisation refusée sur l'écran de la box."; col = Amber; act = Ui.Button("Ghost", "Redemander", null); break;
                    case "erreur": msg = "Freebox : lecture impossible (" + FreeboxApi.Error + ")."; col = Amber; act = Ui.Button("Ghost", "Réessayer", null); break;
                    default:
                        msg = "Freebox : autorise MyDashboard à lire ses redirections de ports (une seule fois, avec la flèche droite sur l'écran du Freebox Server). Il verra alors aussi celles faites à la main, comme un autre serveur de la maison. Il ne modifie rien.";
                        act = Ui.Button("Primary", "Autoriser sur la Freebox", null); break;
                }
                if (act != null)
                {
                    act.Margin = new Thickness(10, 0, 0, 0); act.VerticalAlignment = VerticalAlignment.Top; act.IsEnabled = !still;
                    act.Click += (s, ev) =>
                    {
                        bool needAuth = FreeboxApi.State != "droits" && FreeboxApi.State != "erreur" || !FreeboxApi.HasToken;
                        FreeboxApi.State = needAuth ? "en-attente" : FreeboxApi.State;
                        renderBox(n);
                        Task.Run(() =>
                        {
                            string err = needAuth ? FreeboxApi.Authorize(m => { }) : null;
                            if (err == null) FreeboxApi.Refresh();
                            return err;
                        }).ContinueWith(x => Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (x.Result != null) Shell.Current.Toast("Freebox : " + x.Result, "\uE783");
                            renderBox(n);
                        })));
                    };
                    DockPanel.SetDock(act, Dock.Right); line.Children.Add(act);
                }
                var mt = Ui.Text(msg, 12, FontWeights.Normal, null, new Thickness(0)); mt.Foreground = new SolidColorBrush(col);
                line.Children.Add(mt);
                fbp.Children.Add(line);
            };
            // ports déjà utilisés par d'autres appareils de la maison (ex. le serveur Valheim d'un autre PC) : MyDashboard ne les prend jamais
            var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            row.Children.Add(Ui.Text("Ports déjà pris par d'autres appareils de la maison :", 12.5, FontWeights.SemiBold, "Text", new Thickness(0, 6, 10, 0)));
            DockPanel.SetDock(row.Children[0], Dock.Left);
            var resBox = Field(Servers.Data.Reserved ?? "");
            resBox.ToolTip = "Par exemple « 2456-2458, 27015 ». Les nouveaux serveurs les évitent, et MyDashboard n'ouvre jamais ces ports sur la box.";
            var resSave = Ui.Button("Ghost", "Enregistrer", () =>
            {
                Servers.Data.Reserved = string.Join(", ", Servers.ParsePorts(resBox.Text).OrderBy(x => x));
                resBox.Text = Servers.Data.Reserved;
                Servers.Save();
                Shell.Current.Toast("Ports notés comme pris : " + (Servers.Data.Reserved.Length > 0 ? Servers.Data.Reserved : "aucun"), "");
                ShowList();
            });
            resSave.Margin = new Thickness(8, 0, 0, 0);
            resBox.IsEnabled = resSave.IsEnabled = !still;
            DockPanel.SetDock(resSave, Dock.Right); row.Children.Add(resSave);
            row.Children.Add(resBox);
            sp.Children.Add(row);
            sp.Children.Add(Ui.Text("La box ne montre pas toujours les redirections faites à la main : note ici les ports d'un autre serveur de la maison (ex. 2456-2458 pour un Valheim). Les nouveaux serveurs les évitent et MyDashboard ne les ouvre jamais.",
                11.5, FontWeights.Normal, "FaintText", new Thickness(0, 4, 0, 0)));
            var card = Ui.Card(sp, new Thickness(16, 10, 16, 12)); card.Margin = new Thickness(0, 0, 0, 12);
            Action<NetInfo> show = n =>
            {
                if (n == null) return;
                string box = n.Box != null ? "box « " + n.Box.Name + " » : UPnP disponible, MyDashboard peut ouvrir les ports"
                    : "ta box ne répond pas à l'UPnP : les ports s'ouvrent à la main (expliqué sur la page de chaque serveur)";
                t.Text = "Ta connexion : IP publique " + (n.PublicIp ?? "inconnue") + "  ·  " + box + "."
                    + (n.Cgnat ? "\nAttention : ta box n'a pas d'adresse publique à elle (CGNAT ou deux box à la suite). Tes potes ne pourront pas entrer, même ports ouverts : demande une IPv4 « full stack » à ton opérateur (souvent gratuit)." : "");
                t.Foreground = n.Cgnat ? new SolidColorBrush(Amber) : Ui.Res("SubText");
                renderBox(n);
            };
            var cur = NetAccess.Info;
            if (still) { FreeboxApi.Refresh(); show(cur ?? NetAccess.Refresh()); }
            else Task.Run(() =>
            {
                var n = cur != null && (DateTime.Now - cur.CheckedAt).TotalMinutes < 5 ? cur : NetAccess.Refresh();
                FreeboxApi.Refresh();
                return n;
            }).ContinueWith(x => Dispatcher.BeginInvoke(new Action(() => show(x.Result))));
            return card;
        }

        /// <summary>Carte « Accès depuis Internet » d'un serveur : adresse, UPnP, ports à ouvrir à la main.</summary>
        UIElement NetCard(ServerEntry e, GameDef g, TextBlock adrV)
        {
            var sp = new StackPanel();
            var head = new DockPanel();
            var again = Ui.Button("Link", Ui.IconLabel("\uE72C", "Vérifier à nouveau"), null);
            again.IsEnabled = !still;
            DockPanel.SetDock(again, Dock.Right); head.Children.Add(again);
            head.Children.Add(Ui.Text("Accès depuis Internet", 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            sp.Children.Add(head);
            var status = Ui.Text("Vérification de ta box…", 13, FontWeights.SemiBold, "SubText", new Thickness(0, 8, 0, 0));
            sp.Children.Add(status);
            var how = Ui.Text("", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 6, 0, 0));
            sp.Children.Add(how);
            var btns = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            sp.Children.Add(btns);
            var auto = Ui.Toggle("Ouvrir les ports au démarrage du serveur et les refermer à l'arrêt", e.Upnp, on => { e.Upnp = on; Servers.Save(); });
            auto.Margin = new Thickness(0, 12, 0, 0); auto.IsEnabled = !still;
            sp.Children.Add(auto);
            var manual = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            sp.Children.Add(manual);

            string publicAdr = null;
            Action<NetInfo, string, string> show = null;
            Action check = null;
            Action<bool> act = open =>
            {
                status.Text = open ? "Ouverture des ports sur la box…" : "Fermeture des ports sur la box…";
                status.Foreground = Ui.Res("SubText");
                e.Upnp = open; Servers.Save(); auto.IsChecked = open;
                Task.Run(() => { try { return open ? NetAccess.Open(e) : NetAccess.Close(e); } catch (Exception ex) { return ex.Message; } })
                    .ContinueWith(x => Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (x.Result != null) Shell.Current.Toast((open ? "Ports pas tous ouverts : " : "Ports pas tous fermés : ") + x.Result, "\uE783");
                        else Shell.Current.Toast(open ? "Ports ouverts sur la box" : "Ports fermés sur la box", "\uE73E");
                        check();
                    })));
            };
            show = (n, state, detail) =>
            {
                string local = (n != null ? n.LocalIp : Servers.LocalIp()) + ":" + (e.Port + g.JoinOffset);
                publicAdr = n != null && n.PublicIp != null ? n.PublicIp + ":" + (e.Port + g.JoinOffset) : null;
                adrV.Text = publicAdr ?? "inconnue";
                if (g.JoinHow != null)
                    how.Text = "Pour tes potes — " + g.JoinHow.Replace("{a}", publicAdr ?? "(ton IP publique):" + (e.Port + g.JoinOffset)).Replace("{n}", e.Name).Replace("{g}", g.JoinCode != null ? g.JoinCode(e) : "")
                        + "\nToi, depuis ce PC, utilise plutôt " + local + " (certaines box bloquent l'adresse publique depuis la maison).";
                btns.Children.Clear();
                Action<Button> add = b => { b.Margin = new Thickness(0, 0, 8, 0); b.IsEnabled = b.IsEnabled && !still; btns.Children.Add(b); };
                if (n != null && n.Box != null)
                {
                    if (state == "conflict") { }
                    else if (state == "open") add(Ui.Button("Ghost", Ui.IconLabel("\uE72E", "Fermer les ports"), () => act(false)));
                    else add(Ui.Button("Primary", Ui.IconLabel("\uE785", "Ouvrir les ports sur la box"), () => act(true)));
                }
                var copy = Ui.Button("Ghost", Ui.IconLabel("\uE8C8", "Copier l'adresse"), () => { try { Clipboard.SetText(publicAdr); Shell.Current.Toast("Adresse copiée : " + publicAdr, "\uE8C8"); } catch { } });
                copy.IsEnabled = publicAdr != null;
                add(copy);

                Color c = Grey;
                if (n == null) { status.Text = "Vérification de ta box…"; }
                else if (n.Cgnat) { c = Red; status.Text = "Ta box n'a pas d'adresse publique à elle (CGNAT ou deux box à la suite) : tes potes ne pourront pas entrer, même avec les ports ouverts. Demande une IPv4 « full stack » à ton opérateur (souvent gratuit), ou passe par un tunnel."; }
                else if (n.Box == null) { c = Amber; status.Text = "Ta box ne répond pas à l'UPnP (désactivé ou pas pris en charge) : active l'UPnP dans l'interface de la box, ou ouvre les ports à la main (ci-dessous)."; }
                else if (state == "conflict") { c = Red; status.Text = "Port déjà pris par un autre appareil de la maison : " + detail + ". MyDashboard n'y touchera pas : change le port de ce serveur dans ses Réglages (par exemple +10)."; }
                else if (state == "open") { c = Green; status.Text = "Ports ouverts sur la box (" + n.Box.Name + ") : tes potes peuvent entrer quand le serveur tourne."; }
                else if (state == "partial") { c = Amber; status.Text = "Ports à moitié ouverts" + (detail != null ? " : " + detail : "") + "."; }
                else if (state == "error") { c = Amber; status.Text = "La box n'a pas répondu comme prévu" + (detail != null ? " (" + detail + ")" : "") + "."; }
                else { status.Text = "Ports fermés sur la box (" + n.Box.Name + ") : seul ton réseau local peut entrer."; }
                status.Foreground = new SolidColorBrush(c);

                manual.Children.Clear();
                bool showManual = n == null || n.Box == null || state != "open";
                if (showManual && n != null && !n.Cgnat)
                {
                    manual.Children.Add(Ui.Text("Ouvrir les ports à la main", 13, FontWeights.SemiBold, "Text", new Thickness(0)));
                    var ports = string.Join(", ", NetAccess.PortList(e).Select(p => p.Key + " " + p.Value));
                    var m = Ui.Text(NetAccess.BoxHelp(n) + "\nCrée une redirection de ports (NAT / PAT) vers ce PC, "
                        + n.LocalIp + ", pour : " + ports + ".\nDonne aussi une adresse fixe à ce PC dans la box (bail DHCP statique), sinon la redirection casse le jour où son adresse change."
                        + "\nSi un autre appareil de la maison héberge déjà ce jeu (un autre serveur Valheim, par exemple), ces ports sont peut-être déjà redirigés vers lui : regarde la liste des redirections de la box avant, et change le port de ce serveur s'il le faut.",
                        12, FontWeights.Normal, "FaintText", new Thickness(0, 4, 0, 0));
                    manual.Children.Add(m);
                }
            };
            check = () =>
            {
                status.Text = "Vérification de ta box…"; status.Foreground = Ui.Res("SubText");
                Task.Run(() =>
                {
                    var n = NetAccess.Info;
                    if (n == null || (DateTime.Now - n.CheckedAt).TotalMinutes > 5) n = NetAccess.Refresh();
                    NetAccess.CheckAround(e);   // Freebox + serveurs déjà allumés ailleurs sur ces ports
                    string detail = null;
                    string state = !n.Cgnat ? NetAccess.PortState(e, out detail) : null;
                    if (state == "nobox") state = null;
                    return new object[] { n, state, detail };
                }).ContinueWith(x => Dispatcher.BeginInvoke(new Action(() => show((NetInfo)x.Result[0], (string)x.Result[1], (string)x.Result[2]))));
            };
            again.Click += (s, ev) => { status.Text = "Vérification de ta box…"; Task.Run(() => NetAccess.Refresh()).ContinueWith(_ => Dispatcher.BeginInvoke(new Action(() => check()))); };
            if (still)
            {
                var n = NetAccess.Info ?? NetAccess.Refresh();
                string detail = null;
                string state = !n.Cgnat ? NetAccess.PortState(e, out detail) : null;
                if (state == "nobox") state = null;
                show(n, state, detail);
            }
            else { show(null, null, null); check(); }
            var card = Ui.Card(sp, new Thickness(18, 14, 18, 16)); card.Margin = new Thickness(0, 12, 0, 0);
            return card;
        }

        // ================================================================== mods d'un serveur

        void ShowMods(string id)
        {
            var e = Servers.Find(id);
            if (e == null) { ShowList(); return; }
            var g = Catalog.Get(e.Game);
            var d = Mods.Def(e.Game);
            var r = Servers.Rt(e.Id);
            Reset();
            Back(e.Name, () => ShowDetail(id));
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            head.Children.Add(Badge(g, 42));
            var ht = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            ht.Children.Add(Ui.Text("Mods", 22, FontWeights.Bold, "Text", new Thickness(0)));
            ht.Children.Add(Ui.Text(e.Name + "  ·  " + g.Name, 12, FontWeights.Normal, "FaintText", new Thickness(0, -2, 0, 0)));
            head.Children.Add(ht);
            content.Children.Add(head);

            if (d == null)
            {
                var np = new StackPanel { Width = 640, HorizontalAlignment = HorizontalAlignment.Left };
                np.Children.Add(Ui.Text(g.ModsNote ?? "Pas de mods pour ce jeu.", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 8, 0, 0)));
                if (g.Options != null && g.Options.Length > 0 && g.ModsFolder == null && (e.Game == "zomboid" || e.Game == "ark" || e.Game == "gmod" || e.Game == "abiotic"))
                {
                    var go = Ui.Button("Ghost", Ui.IconLabel("\uE713", "Ouvrir les réglages"), () => ShowSettings(id));
                    go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 12, 0, 0); go.IsEnabled = !still;
                    np.Children.Add(go);
                }
                content.Children.Add(Section("Mods", np, null));
                return;
            }

            bool running = r.Pids.Count > 0;
            if (running)
            {
                var warn = Ui.Text(d.HotLoad ? "Le serveur tourne : Oxide charge les plugins ajoutés tout de suite. Installer ou réinstaller Oxide demande d'arrêter le serveur."
                    : "Le serveur tourne : les mods ajoutés ou retirés comptent au prochain démarrage. Installer le chargeur demande d'arrêter le serveur.", 12.5, FontWeights.SemiBold, null, new Thickness(0));
                warn.Foreground = new SolidColorBrush(Amber);
                var wc = Ui.Card(warn, new Thickness(16, 10, 16, 10)); wc.Margin = new Thickness(0, 0, 0, 12);
                content.Children.Add(wc);
            }

            var status = Ui.Text("", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 10, 0, 0));
            status.Visibility = Visibility.Collapsed; status.TextWrapping = TextWrapping.Wrap;
            Action<string, bool> say = (t, good) => { status.Text = t; status.Foreground = good ? Ui.Res("SubText") : new SolidColorBrush(Amber); status.Visibility = Visibility.Visible; };
            Action refreshList = null;
            Action<string, Func<Action<string>, string>, string> run = (busy, work, ok) =>
            {
                say(busy, true);
                Action<string> log = line => Dispatcher.BeginInvoke(new Action(() => say(line, true)));
                Task.Run(() => { try { return work(log); } catch (Exception ex) { return ex.Message; } })
                    .ContinueWith(x => Dispatcher.BeginInvoke(new Action(() =>
                    {
                        say(x.Result == null ? ok : "Raté : " + x.Result, x.Result == null);
                        if (x.Result == null) status.Foreground = new SolidColorBrush(Green);
                        refreshList();
                    })));
            };

            // ---------- chargeur
            if (d.Loader != null)
            {
                var lp = new StackPanel { Width = 640, HorizontalAlignment = HorizontalAlignment.Left };
                bool inst = d.Loader.IsInstalled(e);
                if (inst && !e.ModLoader) { e.ModLoader = true; Servers.Save(); }
                var st = Ui.Text(inst ? d.Loader.Name + " est installé sur ce serveur." : e.ModLoader ? d.Loader.Name + " n'est plus en place (effacé par une mise à jour ?) : réinstalle-le." : (d.Loader.MissingText ?? d.Loader.Name + " n'est pas installé : les mods ne seront pas chargés."),
                    13, FontWeights.SemiBold, null, new Thickness(0, 8, 0, 0));
                st.Foreground = new SolidColorBrush(inst ? Green : Amber);
                lp.Children.Add(st);
                lp.Children.Add(Ui.Text(d.Loader.Blurb, 12.5, FontWeights.Normal, "SubText", new Thickness(0, 6, 0, 0)));
                var ib = Ui.Button(inst ? "Ghost" : "Primary", Ui.IconLabel("\uE896", inst ? "Réinstaller / mettre à jour" : "Installer " + d.Loader.Name), null);
                ib.HorizontalAlignment = HorizontalAlignment.Left; ib.Margin = new Thickness(0, 12, 0, 0); ib.IsEnabled = !still && !running;
                ib.Click += (s, ev) => run("Installation de " + d.Loader.Name + "…", log => Mods.InstallLoader(e, log), d.Loader.Name + " est installé. Démarre le serveur pour le vérifier dans la console.");
                lp.Children.Add(ib);
                if (d.Loader.AfterUpdate != null)
                {
                    var t = Ui.Toggle(d.Loader.AfterUpdateText, e.ModsReapply, on => { e.ModsReapply = on; Servers.Save(); });
                    t.Margin = new Thickness(0, 12, 0, 0); t.IsEnabled = !still;
                    lp.Children.Add(t);
                }
                content.Children.Add(Section("Chargeur de mods", lp, null));
            }

            // ---------- mises à jour des mods
            if (ModUpdates.Supported(e.Game)) content.Children.Add(Section("Mises à jour des mods", ModUpdatesPanel(e, running, () => { if (refreshList != null) refreshList(); }), null));

            // ---------- Workshop Steam
            if (d.WorkshopApp > 0) content.Children.Add(Section("Mods du Workshop Steam", WorkshopPanel(e, d, running), d.WorkshopNote));
            if (g.ModsFolder == null || d.Extensions == null)
            {
                // pas de dossier de mods à gérer à la main pour ce jeu
                refreshList = () => { };
                if (d.Loader != null) content.Children.Add(status);
                return;
            }

            // ---------- ajouter
            var ap = new StackPanel { Width = 640, HorizontalAlignment = HorizontalAlignment.Left };
            if (d.Source == "umod")
            {
                ap.Children.Add(Ui.Text("Chercher un plugin sur uMod", 13, FontWeights.SemiBold, "Text", new Thickness(0, 8, 0, 6)));
                var row = new DockPanel();
                var q = Field("");
                var results = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
                Action search = () =>
                {
                    var text = q.Text.Trim(); if (text.Length < 2) return;
                    results.Children.Clear();
                    results.Children.Add(Ui.Text("Recherche…", 12.5, FontWeights.Normal, "FaintText", new Thickness(0)));
                    Task.Run(() => { try { return (object)Mods.SearchUmod(text); } catch (Exception ex) { return ex.Message; } })
                        .ContinueWith(x => Dispatcher.BeginInvoke(new Action(() =>
                        {
                            results.Children.Clear();
                            var hits = x.Result as List<ModHit>;
                            if (hits == null) { results.Children.Add(Ui.Text("uMod ne répond pas : " + x.Result, 12.5, FontWeights.Normal, "FaintText", new Thickness(0))); return; }
                            if (hits.Count == 0) { results.Children.Add(Ui.Text("Aucun plugin trouvé.", 12.5, FontWeights.Normal, "FaintText", new Thickness(0))); return; }
                            foreach (var h in hits.Take(12)) results.Children.Add(HitRow(e, h, run));
                        })));
                };
                var go = Ui.Button("Ghost", Ui.IconLabel("\uE721", "Chercher"), search);
                go.Margin = new Thickness(8, 0, 0, 0); go.IsEnabled = !still;
                DockPanel.SetDock(go, Dock.Right);
                q.KeyDown += (s, ev) => { if (ev.Key == Key.Enter) { search(); ev.Handled = true; } };
                row.Children.Add(go); row.Children.Add(q);
                ap.Children.Add(row);
                ap.Children.Add(results);
            }
            else if (d.Thunderstore)
            {
                ap.Children.Add(Ui.Text("Installer depuis Thunderstore", 13, FontWeights.SemiBold, "Text", new Thickness(0, 8, 0, 2)));
                ap.Children.Add(Ui.Text("Colle le lien de la page du mod (ou « Auteur-NomDuMod ») : ses dépendances viennent avec.", 12, FontWeights.Normal, "FaintText", new Thickness(0, 0, 0, 6)));
                var row = new DockPanel();
                var q = Field("");
                var go = Ui.Button("Ghost", Ui.IconLabel("\uE896", "Installer"), () =>
                {
                    string o, n;
                    if (!Mods.ParsePackage(q.Text, out o, out n)) { say("Lien pas reconnu : colle l'adresse de la page du mod sur thunderstore.io.", false); return; }
                    q.Text = "";
                    run("Installation de " + n + "…", log => Mods.InstallThunderstore(e, o, n, log), n.Replace('_', ' ') + " est installé." + (running ? " Il sera chargé au prochain démarrage." : ""));
                });
                go.Margin = new Thickness(8, 0, 0, 0); go.IsEnabled = !still;
                DockPanel.SetDock(go, Dock.Right);
                row.Children.Add(go); row.Children.Add(q);
                ap.Children.Add(row);
                var browse = Ui.Button("Link", Ui.IconLabel("\uE774", "Parcourir les mods sur Thunderstore"), () => { try { Process.Start("https://thunderstore.io/c/" + d.Community + "/"); } catch { } });
                browse.HorizontalAlignment = HorizontalAlignment.Left; browse.Margin = new Thickness(0, 6, 0, 0); browse.IsEnabled = !still;
                ap.Children.Add(browse);
            }
            var btns = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
            var addFile = Ui.Button("Ghost", Ui.IconLabel("\uE8E5", "Ajouter depuis un fichier…"), () =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Ajouter un mod à " + e.Name, Multiselect = true,
                    Filter = "Mods (*.zip" + string.Concat(d.Extensions.Select(x => ";*" + x)) + ")|*.zip" + string.Concat(d.Extensions.Select(x => ";*" + x)) + "|Tous les fichiers|*.*" };
                if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
                var files = dlg.FileNames;
                run("Ajout…", log =>
                {
                    foreach (var f in files) { var err = Mods.AddFile(e, f); if (err != null) return Path.GetFileName(f) + " : " + err; }
                    return null;
                }, files.Length > 1 ? files.Length + " mods ajoutés." : Path.GetFileName(files[0]) + " ajouté.");
            });
            addFile.Margin = new Thickness(0, 0, 8, 0); addFile.IsEnabled = !still;
            btns.Children.Add(addFile);
            var openDir = Ui.Button("Ghost", Ui.IconLabel("\uE838", "Ouvrir le dossier des mods"), () =>
            {
                var md = Mods.Folder(e);
                try { Directory.CreateDirectory(md); Process.Start("explorer.exe", "\"" + md + "\""); } catch { }
            });
            openDir.IsEnabled = !still;
            btns.Children.Add(openDir);
            ap.Children.Add(btns);
            ap.Children.Add(status);
            content.Children.Add(Section("Ajouter des mods", ap, g.ModsNote));

            // ---------- installés
            var list = new StackPanel { Width = 640, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
            refreshList = () =>
            {
                list.Children.Clear();
                var all = Mods.List(e);
                if (all.Count == 0) { list.Children.Add(Ui.Text("Aucun mod pour l'instant.", 12.5, FontWeights.Normal, "FaintText", new Thickness(0, 4, 0, 0))); return; }
                foreach (var m in all)
                {
                    var mm = m;
                    var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
                    var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    var tg = Ui.Toggle("", mm.Enabled, on =>
                    {
                        var err = Mods.SetEnabled(e, mm, on);
                        if (err != null) say("Raté : " + err, false);
                        refreshList();
                    });
                    tg.IsEnabled = !still; tg.ToolTip = mm.Enabled ? "Activé (décocher le met de côté sans l'effacer)" : "Mis de côté";
                    right.Children.Add(tg);
                    var rm = Ui.Button("Link", Ui.IconLabel("\uE74D", "Retirer"), () =>
                    {
                        if (MessageBox.Show(Window.GetWindow(this), "Retirer « " + mm.Display + " » de " + e.Name + " ?\n\nIl part à la corbeille.", "Serveurs", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                        var err = Mods.Remove(mm);
                        if (err != null) say("Raté : " + err, false);
                        refreshList();
                    });
                    rm.Margin = new Thickness(10, 0, 0, 0); rm.IsEnabled = !still;
                    right.Children.Add(rm);
                    DockPanel.SetDock(right, Dock.Right); row.Children.Add(right);
                    var who = new StackPanel();
                    var name = Ui.Text(mm.Display + (mm.Version != null ? "  " + mm.Version : ""), 13.5, FontWeights.SemiBold, mm.Enabled ? "Text" : "FaintText", new Thickness(0));
                    who.Children.Add(name);
                    who.Children.Add(Ui.Text((mm.Enabled ? "" : "mis de côté  ·  ") + (mm.IsDir ? "dossier " + mm.Name : mm.Name) + "  ·  " + Maintenance.Size(mm.Size) + "  ·  " + mm.When.ToString("dd/MM/yyyy"),
                        11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)));
                    row.Children.Add(who);
                    list.Children.Add(row);
                }
            };
            refreshList();
            content.Children.Add(Section("Mods installés", list, "Décocher un mod le met de côté (dossier « " + Mods.DisabledDir + " » du serveur) sans l'effacer."));
        }

        UIElement HitRow(ServerEntry e, ModHit h, Action<string, Func<Action<string>, string>, string> run)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            bool have = File.Exists(Path.Combine(Mods.Folder(e), h.Name + ".cs"));
            var b = Ui.Button(have ? "Ghost" : "Primary", Ui.IconLabel(have ? "\uE72C" : "\uE896", have ? "Mettre à jour" : "Installer"), null);
            b.Click += (s, ev) => run("Téléchargement de " + h.Title + "…", log => Mods.InstallUmod(e, h), h.Title + " est installé" + (Servers.Rt(e.Id).Pids.Count > 0 ? " et chargé par Oxide." : "."));
            b.IsEnabled = !still; b.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(b, Dock.Right); row.Children.Add(b);
            var who = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            who.Children.Add(Ui.Text(h.Title + (h.Version != null ? "  " + h.Version : ""), 13.5, FontWeights.SemiBold, "Text", new Thickness(0)));
            var desc = h.Description ?? ""; if (desc.Length > 160) desc = desc.Substring(0, 160) + "…";
            who.Children.Add(Ui.Text((h.Author != null ? "par " + h.Author : "") + (h.Downloads != null ? "  ·  " + h.Downloads + " téléchargements" : "") + (desc.Length > 0 ? "\n" + desc : ""), 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)));
            row.Children.Add(who);
            return row;
        }

        // ================================================================== joueurs

        static string Duration(TimeSpan t)
        {
            if (t.TotalMinutes < 1) return "moins d'une minute";
            if (t.TotalHours < 1) return (int)t.TotalMinutes + " min";
            return (int)t.TotalHours + " h " + t.Minutes.ToString("00");
        }

        UIElement PlayersCard(ServerEntry e, GameDef g, out Action update)
        {
            var d = Players.Def(e.Game);
            var sp = new StackPanel();
            var head = new DockPanel();
            var count = Ui.Text("", 13, FontWeights.SemiBold, "SubText", new Thickness(0));
            var again = Ui.Button("Link", Ui.IconLabel("\uE72C", "Actualiser"), null);
            again.IsEnabled = !still && d != null;
            if (d != null) { DockPanel.SetDock(again, Dock.Right); head.Children.Add(again); }
            var title = new StackPanel { Orientation = Orientation.Horizontal };
            title.Children.Add(Ui.Text("Joueurs", 15, FontWeights.SemiBold, "Text", new Thickness(0, 0, 10, 0)));
            count.VerticalAlignment = VerticalAlignment.Bottom;
            title.Children.Add(count);
            head.Children.Add(title);
            sp.Children.Add(head);

            var list = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            sp.Children.Add(list);
            var status = Ui.Text("", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 6, 0, 0));
            status.Visibility = Visibility.Collapsed;
            Action<string, bool> say = (t, good) => { status.Text = t; status.Foreground = new SolidColorBrush(good ? Green : Amber); status.Visibility = Visibility.Visible; };

            // annonce à tous
            TextBox ann = null; Button annBtn = null;
            if (g.SayCommand != null && g.Rcon != RconKind.None)
            {
                var row = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
                ann = Field("");
                var annBox = ann;
                Action doSay = () =>
                {
                    var m = annBox.Text.Trim(); if (m.Length == 0) return;
                    annBox.Text = "";
                    Task.Run(() => { try { Maintenance.Say(e, m); return null; } catch (Exception ex) { return ex.Message; } })
                        .ContinueWith(x => Dispatcher.BeginInvoke(new Action(() => say(x.Result == null ? "Message envoyé à tous : « " + m + " »" : "Message pas envoyé : " + x.Result, x.Result == null))));
                };
                annBtn = Ui.Button("Ghost", Ui.IconLabel("\uE789", "Envoyer à tous"), doSay);
                annBtn.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(annBtn, Dock.Right);
                ann.KeyDown += (s, ev) => { if (ev.Key == Key.Enter) { doSay(); ev.Handled = true; } };
                row.Children.Add(annBtn); row.Children.Add(ann);
                sp.Children.Add(Ui.Text("Message à tous les joueurs", 13, FontWeights.SemiBold, "Text", new Thickness(0, 14, 0, 0)));
                sp.Children.Add(row);
            }
            sp.Children.Add(status);

            var bans = new StackPanel();
            sp.Children.Add(bans);
            string note = d != null ? d.Note : Players.NoListNote(e.Game);
            if (note != null) sp.Children.Add(Ui.Text(note, 12, FontWeights.Normal, "FaintText", new Thickness(0, 12, 0, 0)));

            List<PlayerInfo> shownList = null; ServerState shownState = (ServerState)(-1); string shownErr = null; int shownBans = -1;
            Action rebuild = null;
            Action<string, Func<string>, string> act = (busy, work, ok) =>
            {
                say(busy, true); status.Foreground = Ui.Res("SubText");
                Task.Run(() => { try { return work(); } catch (Exception ex) { return ex.Message; } })
                    .ContinueWith(x => Dispatcher.BeginInvoke(new Action(() =>
                    {
                        say(x.Result == null ? ok : "Raté : " + x.Result, x.Result == null);
                        Players.RefreshAsync(e, Servers.Rt(e.Id));
                        shownList = null; rebuild();
                    })));
            };
            again.Click += (s, ev) => Players.RefreshAsync(e, Servers.Rt(e.Id));

            rebuild = () =>
            {
                var r = Servers.Rt(e.Id);
                bool online = r.State == ServerState.Online;
                var pl = r.Players;
                if (still && online == false && Environment.GetEnvironmentVariable("MYDASHBOARD_DEMO_JOUEURS") != null)
                {
                    online = true;
                    pl = new List<PlayerInfo> {
                        new PlayerInfo { Id = "1", Name = "Scotty", Ping = 12, Time = TimeSpan.FromMinutes(83) },
                        new PlayerInfo { Id = "2", Name = "Kévin le viking", Ping = 38, Time = TimeSpan.FromMinutes(41) },
                        new PlayerInfo { Id = "3", Name = "Ragnar", Ping = 61, Time = TimeSpan.FromMinutes(7) } };
                }
                if (ann != null) { ann.IsEnabled = online && !still; annBtn.IsEnabled = online && !still; }
                again.IsEnabled = !still && d != null && online;
                if (pl == shownList && r.State == shownState && r.PlayersError == shownErr && e.Bans.Count == shownBans) return;
                shownList = pl; shownState = r.State; shownErr = r.PlayersError; shownBans = e.Bans.Count;

                list.Children.Clear();
                if (d == null) { count.Text = ""; list.Visibility = Visibility.Collapsed; }
                else if (!online) { count.Text = ""; list.Children.Add(Ui.Text(r.Pids.Count > 0 ? "Le serveur démarre : la liste arrive dès qu'il est en ligne." : "Le serveur est arrêté.", 12.5, FontWeights.Normal, "FaintText", new Thickness(0))); }
                else if (pl == null && r.PlayersError == null) { count.Text = ""; list.Children.Add(Ui.Text("Lecture de la liste…", 12.5, FontWeights.Normal, "FaintText", new Thickness(0))); }
                else if (pl == null) { count.Text = ""; list.Children.Add(Ui.Text("La console du serveur ne répond pas : " + r.PlayersError, 12.5, FontWeights.Normal, "FaintText", new Thickness(0))); }
                else
                {
                    count.Text = pl.Count + " / " + e.MaxPlayers + " connecté" + (pl.Count > 1 ? "s" : "");
                    if (pl.Count == 0) list.Children.Add(Ui.Text("Personne pour l'instant.", 12.5, FontWeights.Normal, "FaintText", new Thickness(0)));
                    foreach (var p in pl)
                    {
                        var pp = p;
                        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                        var btns = new StackPanel { Orientation = Orientation.Horizontal };
                        if (d.Kick != null)
                        {
                            var k = Ui.Button("Ghost", Ui.IconLabel("\uE7E8", "Expulser"), () => act("Expulsion de " + pp.Name + "…", () => Players.Kick(e, pp), pp.Name + " a été expulsé (il peut revenir)."));
                            k.IsEnabled = !still; btns.Children.Add(k);
                        }
                        if (d.Ban != null)
                        {
                            var b = Ui.Button("Link", Ui.IconLabel("\uE8F8", "Bannir"), () =>
                            {
                                if (MessageBox.Show(Window.GetWindow(this), "Bannir " + pp.Name + " de " + e.Name + " ?\n\nIl est expulsé et ne pourra plus revenir. Tu pourras le débannir plus bas dans la carte « Joueurs ».",
                                    "Serveurs", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                                act("Bannissement de " + pp.Name + "…", () => Players.Ban(e, pp), pp.Name + " est banni.");
                            });
                            b.IsEnabled = !still; b.Margin = new Thickness(6, 0, 0, 0); btns.Children.Add(b);
                        }
                        DockPanel.SetDock(btns, Dock.Right); row.Children.Add(btns);
                        var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                        who.Children.Add(Ui.Text(pp.Name, 13.5, FontWeights.SemiBold, "Text", new Thickness(0)));
                        var info = new List<string>();
                        if (pp.Time != null) info.Add("connecté depuis " + Duration(pp.Time.Value));
                        if (pp.Ping >= 0) info.Add("ping " + pp.Ping + " ms");
                        if (info.Count > 0) who.Children.Add(Ui.Text(string.Join("  ·  ", info), 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)));
                        row.Children.Add(who);
                        list.Children.Add(row);
                    }
                }

                bans.Children.Clear();
                if (d != null && d.Unban != null && e.Bans.Count > 0)
                {
                    bans.Children.Add(Ui.Text("Bannis depuis MyDashboard", 13, FontWeights.SemiBold, "Text", new Thickness(0, 14, 0, 6)));
                    foreach (var bn in e.Bans)
                    {
                        var bb = bn;
                        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                        var u = Ui.Button("Ghost", Ui.IconLabel("\uE8FB", "Débannir"), () => act("Débannissement de " + bb.Name + "…", () => Players.Unban(e, bb), bb.Name + " n'est plus banni."));
                        u.IsEnabled = online && !still;
                        u.ToolTip = online ? null : "Le serveur doit tourner pour débannir";
                        DockPanel.SetDock(u, Dock.Right); row.Children.Add(u);
                        row.Children.Add(Ui.Text(bb.Name + "   ·   banni le " + bb.When.ToString("dd/MM à HH:mm") + "   ·   " + bb.BanId, 12.5, FontWeights.Normal, "SubText", new Thickness(0, 5, 0, 0)));
                        bans.Children.Add(row);
                    }
                    if (!online) bans.Children.Add(Ui.Text("Pour débannir, démarre d'abord le serveur.", 12, FontWeights.Normal, "FaintText", new Thickness(0)));
                }
            };
            update = rebuild;
            rebuild();
            var card = Ui.Card(sp, new Thickness(18, 14, 18, 16)); card.Margin = new Thickness(0, 12, 0, 0);
            return card;
        }

        // ================================================================== sauvegardes et entretien

        UIElement MaintCard(ServerEntry e, GameDef g)
        {
            var sp = new StackPanel();
            var head = new DockPanel();
            var openDir = Ui.Button("Link", Ui.IconLabel("\uE838", "Dossier des sauvegardes"), () =>
            {
                var d = Maintenance.BackupDir(e);
                try { Directory.CreateDirectory(d); Process.Start("explorer.exe", "\"" + d + "\""); } catch { }
            });
            openDir.IsEnabled = !still;
            DockPanel.SetDock(openDir, Dock.Right); head.Children.Add(openDir);
            head.Children.Add(Ui.Text("Sauvegardes et entretien", 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            sp.Children.Add(head);
            sp.Children.Add(Ui.Text("Une sauvegarde est une copie du monde (et des réglages du jeu) dans un zip, rangée à part : "
                + Maintenance.BackupDir(e), 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 10)));

            var list = new StackPanel();
            var status = Ui.Text("", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 0, 0, 8));
            status.Visibility = Visibility.Collapsed;
            Action refresh = null;
            Action<string, Func<string>, string> run = (busy, work, ok) =>
            {
                status.Text = busy; status.Foreground = Ui.Res("SubText"); status.Visibility = Visibility.Visible;
                Task.Run(() => { try { return work(); } catch (Exception ex) { return ex.Message; } })
                    .ContinueWith(x => Dispatcher.BeginInvoke(new Action(() =>
                    {
                        bool good = x.Result == null || x.Result.StartsWith("sauvegarde faite");
                        status.Text = x.Result == null ? ok : x.Result.Substring(0, 1).ToUpper() + x.Result.Substring(1) + ".";
                        status.Foreground = new SolidColorBrush(good ? Green : Amber);
                        refresh();
                    })));
            };
            var now = Ui.Button("Primary", Ui.IconLabel("\uE74E", "Sauvegarder maintenant"), () => run("Sauvegarde en cours…", () => Maintenance.Backup(e, "manuelle"), "Sauvegarde faite."));
            now.IsEnabled = !still;
            now.Margin = new Thickness(0, 0, 0, 10); now.HorizontalAlignment = HorizontalAlignment.Left;
            sp.Children.Add(now);
            sp.Children.Add(status);

            // programmation
            var grid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            int row = 0;
            Action<string, UIElement> line = (label, el) =>
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var l = Ui.Text(label, 13, FontWeights.Normal, "SubText", new Thickness(0, 6, 12, 0));
                Grid.SetRow(l, row); grid.Children.Add(l);
                Grid.SetRow(el, row); Grid.SetColumn(el, 1); grid.Children.Add(el);
                if (still) el.IsEnabled = false;
                row++;
            };
            line("Sauvegarde automatique", Chips("bk-" + e.Id, new[] { new[] { "0", "Jamais" }, new[] { "1", "Toutes les heures" }, new[] { "3", "3 h" }, new[] { "6", "6 h" }, new[] { "12", "12 h" }, new[] { "24", "24 h" } },
                e.BackupHours.ToString(), v => { e.BackupHours = int.Parse(v); Servers.Save(); }));
            line("En garder", Chips("kp-" + e.Id, new[] { new[] { "5", "5" }, new[] { "10", "10" }, new[] { "20", "20" }, new[] { "50", "50" } },
                e.BackupKeep.ToString(), v => { e.BackupKeep = int.Parse(v); Servers.Save(); Maintenance.Prune(e); refresh(); }));
            line("Redémarrage chaque jour", Chips("rs-" + e.Id, new[] { new[] { "", "Jamais" }, new[] { "03:00", "3 h" }, new[] { "04:00", "4 h" }, new[] { "05:00", "5 h" }, new[] { "06:00", "6 h" }, new[] { "08:00", "8 h" } },
                e.RestartAt ?? "", v => { e.RestartAt = v; Servers.Save(); }));
            sp.Children.Add(grid);
            var onStop = Ui.Toggle("Sauvegarder à chaque arrêt du serveur", e.BackupOnStop, on => { e.BackupOnStop = on; Servers.Save(); });
            onStop.Margin = new Thickness(0, 4, 0, 0); onStop.IsEnabled = !still;
            sp.Children.Add(onStop);
            if (g.AppId > 0)
            {
                var upd = Ui.Toggle("Mettre le serveur à jour pendant le redémarrage quotidien", e.UpdateOnRestart, on => { e.UpdateOnRestart = on; Servers.Save(); });
                upd.Margin = new Thickness(0, 8, 0, 0); upd.IsEnabled = !still;
                sp.Children.Add(upd);
            }
            sp.Children.Add(Ui.Text(g.SayCommand != null
                ? "Les joueurs connectés sont prévenus avant le redémarrage quotidien (quand : carte « Messages aux joueurs » plus bas). Le PC doit être allumé à cette heure-là (s'il dort, c'est rattrapé dans la demi-heure)."
                : "Ce jeu ne permet pas de prévenir les joueurs avant le redémarrage quotidien. Le PC doit être allumé à cette heure-là (s'il dort, c'est rattrapé dans la demi-heure).",
                12, FontWeights.Normal, "FaintText", new Thickness(0, 8, 0, 14)));

            sp.Children.Add(Ui.Text("Dernières sauvegardes", 13, FontWeights.SemiBold, "Text", new Thickness(0, 0, 0, 6)));
            sp.Children.Add(list);
            refresh = () =>
            {
                list.Children.Clear();
                var all = Maintenance.List(e);
                if (all.Count == 0)
                {
                    list.Children.Add(Ui.Text("Aucune pour l'instant.", 12.5, FontWeights.Normal, "FaintText", new Thickness(0)));
                    return;
                }
                foreach (var b in all.Take(8))
                {
                    var bb = b;
                    var rowp = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                    var rest = Ui.Button("Ghost", Ui.IconLabel("\uE777", "Restaurer"), () =>
                    {
                        if (Servers.Alive(e).Count > 0) { Shell.Current.Toast("Arrête d'abord le serveur pour restaurer une sauvegarde", "\uE783"); return; }
                        if (MessageBox.Show(Window.GetWindow(this), "Remettre le monde de " + e.Name + " comme il était le " + bb.When.ToString("dd/MM/yyyy à HH:mm") + " ?\n\n"
                            + "Le monde actuel est d'abord sauvegardé (« avant une restauration »), tu pourras donc revenir en arrière.",
                            "Serveurs", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                        run("Restauration en cours…", () => Maintenance.Restore(e, bb.Path), "Sauvegarde du " + bb.When.ToString("dd/MM à HH:mm") + " restaurée. L'ancien monde est gardé dans « avant une restauration ».");
                    });
                    rest.IsEnabled = !still;
                    DockPanel.SetDock(rest, Dock.Right); rowp.Children.Add(rest);
                    var t = Ui.Text(bb.When.ToString("dddd dd/MM à HH:mm", new System.Globalization.CultureInfo("fr-FR")) + "   ·   " + Maintenance.Size(bb.Size) + "   ·   " + Maintenance.LabelText(bb.Label),
                        12.5, FontWeights.Normal, "SubText", new Thickness(0, 5, 0, 0));
                    rowp.Children.Add(t);
                    list.Children.Add(rowp);
                }
                if (all.Count > 8) list.Children.Add(Ui.Text("… et " + (all.Count - 8) + " plus anciennes dans le dossier.", 12, FontWeights.Normal, "FaintText", new Thickness(0)));
            };
            refresh();
            var card = Ui.Card(sp, new Thickness(18, 14, 18, 16)); card.Margin = new Thickness(0, 12, 0, 0);
            return card;
        }

        // ================================================================== réglages d'un serveur

        static Border Section(string title, UIElement body, string sub)
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text(title, 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            if (sub != null) sp.Children.Add(Ui.Text(sub, 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0)));
            sp.Children.Add(body);
            var c = Ui.Card(sp, new Thickness(20, 14, 20, 18)); c.Margin = new Thickness(0, 0, 0, 12);
            return c;
        }

        static WrapPanel Chips(string group, string[][] choices, string current, Action<string> set)
        {
            var w = new WrapPanel();
            foreach (var ch in choices)
            {
                var rb = new RadioButton { Content = ch[1], GroupName = group, IsChecked = ch[0] == (current ?? ""), Margin = new Thickness(0, 0, 8, 8) };
                rb.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
                var val = ch[0];
                rb.Checked += (s, ev) => { if (set != null) set(val); };
                w.Children.Add(rb);
            }
            return w;
        }

        void ShowSettings(string id)
        {
            var e = Servers.Find(id);
            if (e == null) { ShowList(); return; }
            var g = Catalog.Get(e.Game);
            var r = Servers.Rt(e.Id);
            Reset();
            Back(e.Name, () => ShowDetail(id));
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            head.Children.Add(Badge(g, 42));
            var ht = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            ht.Children.Add(Ui.Text("Réglages", 22, FontWeights.Bold, "Text", new Thickness(0)));
            ht.Children.Add(Ui.Text(e.Name + "  ·  " + g.Name, 12, FontWeights.Normal, "FaintText", new Thickness(0, -2, 0, 0)));
            head.Children.Add(ht);
            content.Children.Add(head);

            bool running = r.Pids.Count > 0 || r.State == ServerState.Online || r.State == ServerState.Starting;
            if (running)
            {
                var warn = Ui.Text("Le serveur tourne : les changements s'appliqueront au prochain démarrage (ou avec « Enregistrer et redémarrer » en bas).", 12.5, FontWeights.SemiBold, null, new Thickness(0));
                warn.Foreground = new SolidColorBrush(Amber);
                var wc = Ui.Card(warn, new Thickness(16, 10, 16, 10)); wc.Margin = new Thickness(0, 0, 0, 12);
                content.Children.Add(wc);
            }

            // ---------- général
            var gen = new StackPanel { Width = 640, HorizontalAlignment = HorizontalAlignment.Left };
            var name = Field(e.Name);
            Row(gen, "Nom du serveur", name, null);
            TextBox pw = null, players = null, world = null, token = null, ram = null;
            if (g.HasPassword)
            {
                pw = Field(e.Password);
                Row(gen, g.PasswordRequired ? "Mot de passe pour entrer" : "Mot de passe pour entrer (vide = ouvert à tous)", pw, g.PasswordMin > 0 ? "Au moins " + g.PasswordMin + " caractères." : null);
            }
            if (!g.PlayersInGame)
            {
                players = Field(e.MaxPlayers.ToString()); players.Width = 120; players.HorizontalAlignment = HorizontalAlignment.Left;
                Row(gen, "Joueurs au maximum", players, "Entre 1 et " + g.MaxPlayersLimit + ".");
            }
            if (g.WorldLabel != null)
            {
                world = Field(e.World ?? g.WorldDefault);
                Row(gen, g.WorldLabel, world, null);
                if (g.WorldChoices != null)
                {
                    var wb = world;
                    var chips = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                    foreach (var wch in g.WorldChoices)
                    {
                        var v = wch;
                        var b = Ui.Button("Link", v.Replace("_WP", ""), () => wb.Text = v);
                        b.Margin = new Thickness(0, 0, 10, 0); b.IsEnabled = !still;
                        chips.Children.Add(b);
                    }
                    gen.Children.Add(chips);
                }
            }
            string branch = e.Branch ?? "";
            if (g.Branches != null) Row(gen, "Version du jeu", Chips("br-" + e.Id, g.Branches, branch, v => branch = v), "Changer de version demande un « Mettre à jour » ensuite.");
            if (g.HasToken)
            {
                token = Field(e.Token);
                Row(gen, g.TokenLabel ?? "Jeton GSLT", token, g.TokenHint ?? "Sans jeton, seul ton réseau local peut se connecter. À créer sur steamcommunity.com/dev/managegameservers (appli 730).");
            }
            var port = Field(e.Port.ToString()); port.Width = 120; port.HorizontalAlignment = HorizontalAlignment.Left;
            var portHint = Ui.Text("", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 4, 0, 0));
            Action showPorts = () =>
            {
                int p;
                portHint.Text = int.TryParse(port.Text.Trim(), out p) ? "Ports utilisés : " + g.PortsText(new ServerEntry { Port = p }) : "Un nombre, par exemple " + g.DefaultPort + ".";
            };
            port.TextChanged += (s, ev) => showPorts();
            Row(gen, "Port du jeu", port, null);
            gen.Children.Add(portHint); showPorts();
            if (g.HasRam)
            {
                ram = Field((e.RamGo > 0 ? e.RamGo : 8).ToString()); ram.Width = 120; ram.HorizontalAlignment = HorizontalAlignment.Left;
                Row(gen, "Mémoire maximale (Go)", ram, "Mémoire que le serveur peut prendre au plus (entre 2 et 64 Go).");
            }
            content.Children.Add(Section("Général", gen, null));

            // ---------- options du jeu (catégories, recherche : ServeursReglages.cs)
            var vals = new Dictionary<string, string>();
            foreach (var o in g.Options) vals[o.Key] = Catalog.O(e, o.Key);
            // valeurs déjà dans les fichiers du jeu (changées à la main ou par le jeu) pour les réglages pas choisis ici
            int fromFiles = 0;
            foreach (var kv in SettingsReader.ReadAll(e))
                if (vals.ContainsKey(kv.Key) && !Catalog.Set(e, kv.Key) && vals[kv.Key] != kv.Value) { vals[kv.Key] = kv.Value; fromFiles++; }
            if (g.Options.Length > 0) content.Children.Add(OptionsPanel(e, g, vals, fromFiles));

            // ---------- mods
            if (g.ModsNote != null)
            {
                var mp = new StackPanel { Width = 640, HorizontalAlignment = HorizontalAlignment.Left };
                mp.Children.Add(Ui.Text(g.ModsNote, 12.5, FontWeights.Normal, "SubText", new Thickness(0, 8, 0, 0)));
                if (Mods.Def(e.Game) != null)
                {
                    var gm = Ui.Button("Primary", Ui.IconLabel("", "Gérer les mods"), () => ShowMods(id));
                    gm.HorizontalAlignment = HorizontalAlignment.Left; gm.Margin = new Thickness(0, 10, 0, 0); gm.IsEnabled = !still;
                    mp.Children.Add(gm);
                }
                if (g.ModsFolder != null)
                {
                    string mdir = Path.Combine(e.Dir, g.ModsFolder);
                    int n = 0;
                    try { if (Directory.Exists(mdir)) n = Directory.EnumerateFileSystemEntries(mdir).Count(); } catch { }
                    mp.Children.Add(Ui.Text(g.ModsFolder + (Directory.Exists(mdir) ? "  ·  " + n + (n > 1 ? " éléments" : " élément") : "  ·  pas encore créé"), 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 8, 0, 0)));
                    var ob = Ui.Button("Ghost", Ui.IconLabel("\uE838", "Ouvrir le dossier des mods"), () =>
                    {
                        try { Directory.CreateDirectory(mdir); Process.Start("explorer.exe", "\"" + mdir + "\""); } catch { }
                    });
                    ob.HorizontalAlignment = HorizontalAlignment.Left; ob.Margin = new Thickness(0, 10, 0, 0); ob.IsEnabled = !still;
                    mp.Children.Add(ob);
                }
                content.Children.Add(Section("Mods", mp, null));
            }

            // ---------- avancé
            var adv = new StackPanel { Width = 760, HorizontalAlignment = HorizontalAlignment.Left };
            var extra = Field(e.Extra);
            extra.FontFamily = new FontFamily("Consolas");
            Row(adv, "Arguments en plus", extra, "Ajoutés à la fin de la ligne de lancement (pour une option qui n'est pas dans cette page).");
            string line;
            try { line = "\"" + g.ExePath(e) + "\" " + g.Args(e) + Settings.Args(e); } catch (Exception ex) { line = "(pas encore calculable : " + ex.Message + ")"; }
            line = line.Replace(e.RconPassword ?? "\u0001", "••••••");
            if (!string.IsNullOrEmpty(e.Password)) line = line.Replace(e.Password, "••••••"); foreach (var secret in new[] { e.AdminPassword, e.Token, Catalog.O(e, "modiotoken"), Catalog.O(e, "authkey") }) if (!string.IsNullOrEmpty(secret) && secret.Length >= 4) line = line.Replace(secret, "••••••");
            var lt = new TextBox { Text = line, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas"), FontSize = 11.5,
                Background = new SolidColorBrush(Modules.C("#0B1220")), Foreground = new SolidColorBrush(Modules.C("#94A3B8")), BorderThickness = new Thickness(0), Padding = new Thickness(10, 8, 10, 8) };
            Row(adv, "Ligne de lancement actuelle", lt, "Mots de passe masqués.");
            content.Children.Add(Section("Avancé", adv, null));

            // ---------- fichiers de config
            if (g.ConfigFiles.Length > 0)
            {
                var fp = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
                foreach (var rel in g.ConfigFiles)
                {
                    string full = Path.Combine(e.Dir, rel);
                    bool exists = File.Exists(full);
                    var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
                    var ob = Ui.Button("Ghost", Ui.IconLabel("\uE70F", "Ouvrir"), () => { try { Process.Start("notepad.exe", "\"" + full + "\""); } catch { } });
                    ob.IsEnabled = exists && !still;
                    DockPanel.SetDock(ob, Dock.Right); row.Children.Add(ob);
                    var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    tx.Children.Add(Ui.Text(Path.GetFileName(rel), 13, FontWeights.SemiBold, exists ? "Text" : "SubText", new Thickness(0)));
                    tx.Children.Add(Ui.Text((Path.GetDirectoryName(rel).Length > 0 ? Path.GetDirectoryName(rel) + "  ·  " : "") + (exists ? "modifié le " + File.GetLastWriteTime(full).ToString("dd/MM HH:mm") : "pas encore créé (le serveur le crée en démarrant)"), 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)));
                    row.Children.Add(tx);
                    fp.Children.Add(row);
                }
                content.Children.Add(Section("Fichiers de config", fp, "Pour tout le reste. Modifie-les serveur arrêté : les réglages de cette page y sont réécrits à chaque démarrage, le reste du fichier est gardé."));
            }

            // ---------- enregistrer
            var error = Ui.Text("", 12.5, FontWeights.SemiBold, null, new Thickness(2, 0, 0, 10)); error.Foreground = new SolidColorBrush(Red); error.Visibility = Visibility.Collapsed;
            content.Children.Add(error);
            Func<bool, bool> save = restart =>
            {
                string err = null;
                string n = Catalog.Clean(name.Text);
                string pass = pw == null ? e.Password : pw.Text.Trim();
                int pl = e.MaxPlayers, p = e.Port, rg = e.RamGo;
                if (n.Length < 3) err = "Donne un nom d'au moins 3 caractères au serveur.";
                else if (players != null && (!int.TryParse(players.Text.Trim(), out pl) || pl < 1 || pl > g.MaxPlayersLimit)) err = "Le nombre de joueurs doit être entre 1 et " + g.MaxPlayersLimit + ".";
                else if (g.PasswordRequired && pass.Length < g.PasswordMin) err = "Le mot de passe doit faire au moins " + g.PasswordMin + " caractères.";
                else if (g.Id == "valheim" && pass.Length > 0 && n.IndexOf(pass, StringComparison.OrdinalIgnoreCase) >= 0) err = "Valheim refuse un mot de passe contenu dans le nom du serveur.";
                else if (!int.TryParse(port.Text.Trim(), out p) || p < 1024 || p > 64000) err = "Le port doit être un nombre entre 1024 et 64000.";
                else if (ram != null && (!int.TryParse(ram.Text.Trim(), out rg) || rg < 2 || rg > 64)) err = "La mémoire maximale doit être entre 2 et 64 Go.";
                if (err == null)
                    foreach (var o in g.Options) { err = o.Check(vals[o.Key]); if (err != null) { err += " (catégorie « " + o.Group + " »)"; break; } }
                int rcon = e.RconPort;
                if (err == null)
                {
                    int.TryParse(port.Text.Trim(), out p);
                    if (g.Rcon != RconKind.None && g.DefaultRcon == 0) rcon = p;
                    var taken = new HashSet<int>();
                    foreach (var o in Servers.Data.Servers) if (o.Id != e.Id) taken.UnionWith(Servers.UsedPorts(o));
                    var test = new ServerEntry { Game = e.Game, Port = p, RconPort = rcon };
                    if (Servers.UsedPorts(test).Overlaps(taken)) err = "Ces ports sont déjà pris par un autre de tes serveurs : choisis un autre port (par exemple " + (p + 10) + ").";
                }
                if (err != null) { error.Text = err; error.Visibility = Visibility.Visible; return false; }
                bool branchChanged = (e.Branch ?? "") != branch;
                lock (Servers.Gate)
                {
                    e.Name = n; e.Password = pass; e.MaxPlayers = pl; e.Port = p; e.RconPort = rcon; e.RamGo = rg;
                    if (world != null) e.World = world.Text.Trim();
                    if (token != null) e.Token = token.Text.Trim();
                    e.Branch = branch;
                    e.Extra = extra.Text.Trim();
                    var opts = new Dictionary<string, string>();
                    // réglages rangés ailleurs (carte Rust, etc.) : gardés tels quels
                    if (e.Options != null) foreach (var kv in e.Options) if (!g.Options.Any(o => o.Key == kv.Key)) opts[kv.Key] = kv.Value;
                    foreach (var o in g.Options)
                    {
                        string v = (vals[o.Key] ?? "").Trim();
                        if (o.Kind == OptKind.Number) v = v.Replace(',', '.');
                        if (v != o.Default || (e.Options != null && e.Options.ContainsKey(o.Key))) opts[o.Key] = v;
                    }
                    e.Options = opts;
                }
                Servers.Save();
                Shell.Current.Toast(branchChanged ? "Réglages enregistrés : lance « Mettre à jour » pour changer de version" : "Réglages enregistrés", "\uE73E");
                if (restart) DoRestart(e);
                ShowDetail(id);
                return true;
            };
            var btns = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            var sv = Ui.Button("Primary", Ui.IconLabel("\uE74E", "Enregistrer"), () => save(false));
            sv.Margin = new Thickness(0, 0, 8, 0); sv.IsEnabled = !still;
            btns.Children.Add(sv);
            if (running)
            {
                var sr = Ui.Button("Ghost", Ui.IconLabel("\uE72C", "Enregistrer et redémarrer"), () => save(true));
                sr.IsEnabled = !still; btns.Children.Add(sr);
            }
            content.Children.Add(btns);
        }

        // ================================================================== actions

        void Fail(string title, string err)
        {
            if (err == null) return;
            Shell.Current.Toast(title + " : " + err, "");
        }

        void DoInstall(ServerEntry e)
        {
            if (still) return;
            var g = Catalog.Get(e.Game);
            lock (installLogs) installLogs[e.Id] = new List<string>();
            Servers.Rt(e.Id).State = ServerState.Installing;
            Action<string> log = line => { lock (installLogs) { List<string> l; if (installLogs.TryGetValue(e.Id, out l)) { l.Add(line); if (l.Count > 400) l.RemoveRange(0, l.Count - 400); } } };
            if (live != null) live();
            Task.Run(() => Servers.Install(e, log)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (t.Result == null) Shell.Current.Toast("Serveur " + g.Name + " prêt", "");
                else Fail("Installation", t.Result);
                if (live != null) live();
            })));
        }

        void DoStart(ServerEntry e)
        {
            if (still) return;
            Servers.EnsureTimer();
            if (!e.FirewallDone)
            {
                // une seule fois : Windows demande l'accord pour laisser entrer les joueurs (sinon sa fenêtre surgirait en pleine partie)
                e.FirewallDone = true; Servers.Save();
                Process p = null;
                try { p = Process.Start(new ProcessStartInfo(Updater.ExePath, Servers.FirewallFlag + " " + e.Id) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }); }
                catch (Win32Exception) { Shell.Current.Toast("Pare-feu pas réglé : Windows te demandera lui-même d'autoriser le serveur", ""); }
                catch { }
                var proc = p;
                Task.Run(() =>
                {
                    // la règle n'est notée comme faite que si elle existe vraiment (sinon elle sera redemandée au prochain démarrage)
                    if (proc != null)
                    {
                        bool fwOk = false;
                        try { fwOk = proc.WaitForExit(30000) && proc.ExitCode == 0; } catch { }
                        if (!fwOk) { e.FirewallDone = false; Servers.Save(); Servers.Warn("Pare-feu de " + e.Name, "La règle du pare-feu n'a pas pu être créée : Windows peut bloquer les joueurs. Elle sera redemandée au prochain démarrage."); }
                    }
                    return Servers.Start(e);
                })
                    .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => { Fail("Démarrage", t.Result); if (live != null) live(); })));
                return;
            }
            Task.Run(() => Servers.Start(e)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => { Fail("Démarrage", t.Result); if (live != null) live(); })));
        }

        void DoStop(ServerEntry e)
        {
            if (still) return;
            if (AskCountdown(e, false)) return;
            var r = Servers.Rt(e.Id); r.State = ServerState.Stopping;
            if (live != null) live();
            Task.Run(() => Servers.Stop(e)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => { if (live != null) live(); })));
        }

        void DoRestart(ServerEntry e)
        {
            if (still) return;
            if (AskCountdown(e, true)) return;
            Servers.Rt(e.Id).State = ServerState.Stopping;
            Task.Run(() => { Servers.Stop(e); return Servers.StartAgain(e); })
                .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => { Fail("Redémarrage", t.Result); if (live != null) live(); })));
        }

        void DoRemove(ServerEntry e)
        {
            if (still) return;
            var res = MessageBox.Show(Window.GetWindow(this),
                "Retirer « " + e.Name + " » de MyDashboard ?\n\n"
                + "Oui : retirer ET supprimer définitivement le dossier\n" + e.Dir + "\n(le serveur et ses mondes, sans passer par la corbeille)\n\n"
                + "Non : retirer de la liste en gardant les fichiers\n\n"
                + "Dans les deux cas, ses sauvegardes restent dans\n" + Maintenance.BackupDir(e) + "\n\nAnnuler : ne rien faire",
                "Serveurs", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
            if (res == MessageBoxResult.Cancel || res == MessageBoxResult.None) return;
            bool files = res == MessageBoxResult.Yes;
            Task.Run(() => Servers.Remove(e, files)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (t.Result != null) { Fail("Retrait", t.Result); return; }
                Shell.Current.Toast(files ? "Serveur retiré et fichiers supprimés" : "Serveur retiré (fichiers gardés)", "");
                ShowList();
            })));
        }
    }
}
