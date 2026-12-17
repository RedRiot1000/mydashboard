using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace MyDashboard
{
    /// <summary>Page d'accueil : l'état du PC en direct, les nouveautés, puis une tuile par outil avec son état.</summary>
    public class HomeModule : Module
    {
        public override string Id { get { return "home"; } }
        public override string Title { get { return "Accueil"; } }
        public override string Blurb { get { return "Tous tes outils au même endroit."; } }
        public override string Glyph { get { return ""; } }
        public override Color[] Colors { get { return Modules.Brand; } }

        const double ContentWidth = 836;   // 3 tuiles de 268 + 2 espaces de 16

        StackPanel root;
        TextBlock hello, date, toolsCount;
        StackPanel tiles;
        Button customBtn;
        Border customHelp;
        bool editing;
        readonly Border news = new Border();
        readonly Border todo = new Border { Visibility = Visibility.Collapsed };
        readonly Dictionary<string, HomeStatus> todos = new Dictionary<string, HomeStatus>();
        readonly DispatcherTimer live = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        Stat cpu, mem, disk, uptime;

        protected override FrameworkElement Build()
        {
            root = new StackPanel { Margin = new Thickness(44, 38, 44, 36) };

            // salutation
            hello = Ui.Text("", 30, FontWeights.Bold, "Text", new Thickness(0));
            date = Ui.Text("", 13.5, FontWeights.Normal, "SubText", new Thickness(2, 4, 0, 22));
            root.Children.Add(hello);
            root.Children.Add(date);

            // état du PC en direct
            var strip = new UniformGrid { Columns = 4, HorizontalAlignment = HorizontalAlignment.Left, Width = ContentWidth + 16, Margin = new Thickness(0, 0, 0, 26) };
            cpu = new Stat("", "Processeur", Modules.C("#38BDF8"));
            mem = new Stat("", "Mémoire", Modules.C("#A78BFA"));
            disk = new Stat("", "Disque système", Modules.C("#34D399"));
            uptime = new Stat("", "Allumé depuis", Modules.C("#FBBF24"));
            foreach (var s in new[] { cpu, mem, disk, uptime }) strip.Children.Add(s.Root);
            root.Children.Add(strip);

            // nouveautés (après une mise à jour)
            var newsHost = new Grid { HorizontalAlignment = HorizontalAlignment.Left, Width = ContentWidth };
            newsHost.Children.Add(news);
            root.Children.Add(newsHost);

            // ce qui attend une action, d'après l'état de chaque outil
            var todoHost = new Grid { HorizontalAlignment = HorizontalAlignment.Left, Width = ContentWidth };
            todoHost.Children.Add(todo);
            root.Children.Add(todoHost);

            // outils
            var head = new DockPanel { Width = ContentWidth, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 0, 0, 12) };
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(right, Dock.Right);
            toolsCount = Ui.Text("", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 0, 14, 0));
            toolsCount.VerticalAlignment = VerticalAlignment.Center;
            right.Children.Add(toolsCount);
            customBtn = Ui.Button("Ghost", Ui.IconLabel("\uE70F", "Personnaliser"), () => Customize(!editing));
            customBtn.Padding = new Thickness(12, 6, 12, 7); customBtn.FontSize = 12.5;
            right.Children.Add(customBtn);
            head.Children.Add(right);
            var ht = Ui.Text("TES OUTILS", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(0)); ht.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(ht);
            root.Children.Add(head);
            customHelp = new Border { Width = ContentWidth, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 16), Padding = new Thickness(18, 14, 18, 14), CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFB, 0xBF, 0x24)), Background = new SolidColorBrush(Color.FromArgb(0x12, 0xFB, 0xBF, 0x24)), Visibility = Visibility.Collapsed };
            root.Children.Add(customHelp);
            tiles = new StackPanel();
            root.Children.Add(tiles);

            // applis maison à part (pas dans MyDashboard), à télécharger
            root.Children.Add(Ui.Text("AUTRES APPLIS MAISON", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(2, 14, 0, 12)));
            root.Children.Add(ExtraApps.PasseMainCard(Shell.Current != null && Shell.Current.Still, ContentWidth));

            live.Tick += (s, e) => RefreshStats();
            return new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        }

        public override void OnShown()
        {
            var now = DateTime.Now;
            hello.Text = now.Hour < 5 ? "Bonne nuit" : now.Hour < 12 ? "Bonjour" : now.Hour < 18 ? "Salut" : "Bonsoir";
            var fr = new CultureInfo("fr-FR");
            var d = now.ToString("dddd d MMMM", fr);
            date.Text = char.ToUpper(d[0]) + d.Substring(1) + "  ·  tous tes outils au même endroit";

            ShowNews();

            FillTiles();

            RefreshStats();
            if (!Shell.Current.Still) live.Start();
        }

        public override void OnHidden() { live.Stop(); }

        // =============================================================== état du PC

        void RefreshStats()
        {
            double c = Sys.CpuPercent();
            if (c < 0) { System.Threading.Thread.Sleep(250); c = Sys.CpuPercent(); }   // 1re mesure : il faut deux relevés
            cpu.Set(c < 0 ? "—" : Math.Round(c) + " %", Environment.ProcessorCount + " cœurs logiques", c < 0 ? 0 : c / 100);

            ulong total, avail;
            if (Sys.Memory(out total, out avail))
            {
                double used = total - avail;
                mem.Set(Math.Round(used / total * 100) + " %", Go(used) + " sur " + Go(total), used / total);
            }

            try
            {
                var dr = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
                double u = 1 - (double)dr.AvailableFreeSpace / dr.TotalSize;
                disk.Set(Size(dr.AvailableFreeSpace) + " libres", dr.Name.TrimEnd('\\') + " · " + Size(dr.TotalSize), u);
            }
            catch { }

            var up = TimeSpan.FromMilliseconds(Sys.Uptime());
            uptime.Set(up.TotalDays >= 1 ? (int)up.TotalDays + " j " + up.Hours + " h" : up.Hours + " h " + up.Minutes.ToString("00"),
                "depuis " + (DateTime.Now - up).ToString(up.TotalDays >= 1 ? "dddd HH:mm" : "HH:mm", new CultureInfo("fr-FR")), -1);
        }

        static string Go(double b) { return (b / (1L << 30)).ToString("0.0", CultureInfo.GetCultureInfo("fr-FR")) + " Go"; }
        static string Size(long b)
        {
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            double g = b / (double)(1L << 30);
            return g >= 1024 ? (g / 1024).ToString("0.00", fr) + " To" : g.ToString(g >= 100 ? "0" : "0.0", fr) + " Go";
        }

        /// <summary>Une carte du bandeau : icône, valeur, détail et une petite jauge.</summary>
        class Stat
        {
            public readonly Border Root;
            readonly TextBlock value, sub;
            readonly Border bar, track;

            public Stat(string glyph, string label, Color color)
            {
                var sp = new StackPanel();
                var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
                var chip = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(7), Background = new SolidColorBrush(Ui.Alpha(color, 0x2E)) };
                var ic = Ui.Icon(glyph, 12);
                ic.Foreground = new SolidColorBrush(Ui.Lighten(color, 0.25));
                ic.HorizontalAlignment = HorizontalAlignment.Center;
                chip.Child = ic;
                top.Children.Add(chip);
                var lbl = Ui.Text(label, 12, FontWeights.Normal, "SubText", new Thickness(9, 0, 0, 0));
                lbl.VerticalAlignment = VerticalAlignment.Center;
                top.Children.Add(lbl);
                sp.Children.Add(top);
                value = Ui.Text("—", 21, FontWeights.SemiBold, "Text", new Thickness(0));
                value.TextWrapping = TextWrapping.NoWrap; value.TextTrimming = TextTrimming.CharacterEllipsis;
                sp.Children.Add(value);
                sub = Ui.Text(" ", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0));
                sub.TextWrapping = TextWrapping.NoWrap; sub.TextTrimming = TextTrimming.CharacterEllipsis;
                sp.Children.Add(sub);
                var g = new Grid { Height = 4, Margin = new Thickness(0, 10, 0, 0) };
                track = new Border { CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(0x18, 255, 255, 255)) };
                var grad = new LinearGradientBrush(Ui.Alpha(color, 0xCC), Ui.Lighten(color, 0.3), 0);
                bar = new Border { CornerRadius = new CornerRadius(2), Background = grad, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
                g.Children.Add(track); g.Children.Add(bar);
                sp.Children.Add(g);
                Root = new Border
                {
                    Child = sp, Margin = new Thickness(0, 0, 16, 0), Padding = new Thickness(16, 14, 16, 14), CornerRadius = new CornerRadius(16),
                    Background = new SolidColorBrush(Color.FromArgb(0x0B, 255, 255, 255)), BorderThickness = new Thickness(1),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)),
                };
                g.SizeChanged += (s, e) => Layout();
            }

            double frac = 0;
            public void Set(string v, string s, double fraction)
            {
                value.Text = v; sub.Text = s;
                bar.Parent.SetValue(UIElement.VisibilityProperty, fraction < 0 ? Visibility.Hidden : Visibility.Visible);
                frac = Math.Max(0, Math.Min(1, fraction));
                Anim.Width(bar, Math.Max(0, track.ActualWidth * frac));
            }

            void Layout() { bar.BeginAnimation(FrameworkElement.WidthProperty, null); bar.Width = Math.Max(0, track.ActualWidth * frac); }
        }

        /// <summary>Petites mesures système (sans droits administrateur).</summary>
        static class Sys
        {
            [StructLayout(LayoutKind.Sequential)] struct FileTime { public uint Low, High; public ulong V { get { return ((ulong)High << 32) | Low; } } }
            [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);
            [DllImport("kernel32.dll")] static extern ulong GetTickCount64();

            [StructLayout(LayoutKind.Sequential)]
            class MemStatus
            {
                public uint Length = (uint)Marshal.SizeOf(typeof(MemStatus));
                public uint Load;
                public ulong Total, Avail, TotalPage, AvailPage, TotalVirtual, AvailVirtual, AvailExtended;
            }
            [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] MemStatus s);

            static ulong lastIdle, lastBusy;

            /// <summary>Charge du processeur depuis l'appel précédent (-1 au tout premier appel).</summary>
            public static double CpuPercent()
            {
                FileTime i, k, u;
                if (!GetSystemTimes(out i, out k, out u)) return -1;
                ulong idle = i.V, busy = k.V + u.V;   // le temps noyau inclut le temps d'inactivité
                if (lastBusy == 0 || busy <= lastBusy) { lastIdle = idle; lastBusy = busy; return -1; }
                double r = 100.0 * (1 - (double)(idle - lastIdle) / (busy - lastBusy));
                lastIdle = idle; lastBusy = busy;
                return Math.Max(0, Math.Min(100, r));
            }

            public static bool Memory(out ulong total, out ulong avail)
            {
                var s = new MemStatus();
                bool ok = GlobalMemoryStatusEx(s);
                total = s.Total; avail = s.Avail;
                return ok && total > 0;
            }

            public static double Uptime() { return GetTickCount64(); }
        }

        // =============================================================== nouveautés

        /// <summary>Carte « Nouveautés » tant que l'utilisateur n'a pas lu ce que la mise à jour a apporté (la dernière version seulement).</summary>
        void ShowNews()
        {
            var settings = Shell.Current.Settings;
            var unseen = Changelog.Unseen(settings);
            news.Child = null;
            news.Visibility = unseen.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (unseen.Count == 0) return;
            var last = unseen[0];

            var sp = new StackPanel();
            var head = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(btns, 1);
            var all = Ui.Button("Ghost", Ui.IconLabel("", "Tout l'historique"), () => Shell.Current.Navigate("settings"));
            all.Padding = new Thickness(12, 7, 12, 8); all.FontSize = 12.5;
            var ok = Ui.Button("Primary", Ui.IconLabel("", "Compris"), () => { Changelog.MarkSeen(settings); ShowNews(); });
            ok.Padding = new Thickness(14, 7, 14, 8); ok.FontSize = 12.5; ok.Margin = new Thickness(8, 0, 0, 0);
            btns.Children.Add(all);
            btns.Children.Add(ok);
            head.Children.Add(btns);

            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            var star = Ui.GlyphTile("", 36, 15, 11, Modules.Brand);
            star.Margin = new Thickness(0, 0, 13, 0);
            titleRow.Children.Add(star);
            var tt = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            var title = Ui.Text("Nouveau dans la version " + last.Name, 16, FontWeights.SemiBold, "Text", new Thickness(0));
            tt.Children.Add(title);
            tt.Children.Add(Ui.Text((last.Date.Length > 0 ? last.Date : "Mise à jour installée"), 12, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)));
            titleRow.Children.Add(tt);
            head.Children.Add(titleRow);
            sp.Children.Add(head);

            sp.Children.Add(NotesView.Body(last, true, false));
            if (unseen.Count > 1)
            {
                // versions sautées : leur résumé suffit, le reste est dans l'historique
                var old = new StackPanel { Margin = new Thickness(0, 6, 0, 6) };
                old.Children.Add(Ui.Text("Arrivé aussi depuis ta dernière visite", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 0, 0, 6)));
                foreach (var r in unseen.Skip(1).Take(4)) old.Children.Add(Bullet("**" + r.Name + "** : " + r.Short));
                if (unseen.Count > 5) old.Children.Add(Bullet("Et " + (unseen.Count - 5) + " autre" + (unseen.Count > 6 ? "s" : "") + ", dans l'historique."));
                sp.Children.Add(old);
            }

            news.Child = sp;
            news.Padding = new Thickness(22, 18, 22, 12);
            news.Margin = new Thickness(0, 0, 0, 28);
            news.CornerRadius = new CornerRadius(18);
            news.BorderThickness = new Thickness(1);
            news.BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0x81, 0x8C, 0xF8));
            var bg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            bg.GradientStops.Add(new GradientStop(Color.FromArgb(0x26, 0x63, 0x66, 0xF1), 0));
            bg.GradientStops.Add(new GradientStop(Color.FromArgb(0x0C, 0xA8, 0x55, 0xF7), 1));
            news.Background = bg;
        }

        /// <summary>Une ligne à puce (aussi utilisée par l'historique des Réglages).</summary>
        public static UIElement Bullet(string text)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var dot = new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 7, 0, 0) };
            dot.SetResourceReference(Border.BackgroundProperty, "AccentLight");
            g.Children.Add(dot);
            var t = NotesView.Rich(text, 13, "SubText");
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            return g;
        }

        // =============================================================== tuiles

        /// <summary>Mode « Personnaliser » : glisser les tuiles, étoiles des favoris, présence dans la barre latérale.</summary>
        public void Customize(bool on)
        {
            editing = on;
            if (tiles == null) return;
            FillTiles();
            if (on && !Shell.Current.Still) Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() => customHelp.BringIntoView()), DispatcherPriority.Loaded);
        }

        /// <summary>Refait les tuiles (ordre ou favoris changés depuis la barre latérale).</summary>
        public void Refresh() { if (tiles != null) Refill(); }

        /// <summary>Refait les tuiles en les faisant glisser de leur ancienne place à la nouvelle.</summary>
        void Refill()
        {
            var was = Anim.Places(tiles);
            FillTiles();
            Anim.Moved(tiles, was);
        }

        void FillTiles()
        {
            var shell = Shell.Current;
            tiles.Children.Clear();
            todos.Clear(); ShowTodo();
            var mods = shell.VisibleModules.Where(x => x.Id != Id).ToList();
            int hidden = shell.AllModules.Count(x => x.Id != Id) - mods.Count;
            int off = mods.Count(x => !shell.InBar(x.Id));
            toolsCount.Text = mods.Count + " outil" + (mods.Count > 1 ? "s" : "") + (off > 0 ? "  ·  " + off + " hors de la barre" : "") + (hidden > 0 ? "  ·  " + hidden + " désactivé" + (hidden > 1 ? "s" : "") + " dans Réglages" : "");
            customBtn.Content = Ui.IconLabel(editing ? "\uE73E" : "\uE70F", editing ? "Terminé" : "Personnaliser");
            customBtn.SetResourceReference(FrameworkElement.StyleProperty, editing ? "Primary" : "Ghost");
            customBtn.Padding = new Thickness(12, 6, 12, 7); customBtn.FontSize = 12.5;

            customHelp.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
            if (editing)
            {
                var hp = new DockPanel();
                var reset = Ui.Button("Link", Ui.IconLabel("\uE777", "Remettre comme à l'origine"), () => { shell.ResetLayout(); Refill(); });
                reset.VerticalAlignment = VerticalAlignment.Center; reset.FontSize = 12.5; reset.Margin = new Thickness(16, 0, 0, 0);
                DockPanel.SetDock(reset, Dock.Right); hp.Children.Add(reset);
                var lines = new StackPanel();
                lines.Children.Add(HelpLine("\uE7C2", "Glisse une tuile pour changer sa place (ou les flèches). L'ordre est le même dans la barre de gauche."));
                lines.Children.Add(HelpLine("\uE735", "L'étoile met l'outil en favori : tout en haut de la barre et de l'accueil."));
                lines.Children.Add(HelpLine("\uE73A", "Décoche « Dans la barre » pour enlever un outil de la barre de gauche : il reste ici, et continue de marcher."));
                hp.Children.Add(lines);
                customHelp.Child = hp;
            }

            if (mods.Count == 0)
            {
                tiles.Children.Add(Ui.Text("Tous les outils sont désactivés. Va dans Réglages pour en réactiver.", 13, FontWeights.Normal, "SubText", new Thickness(2, 0, 0, 0)));
                return;
            }
            var favs = mods.Where(m => shell.IsFavorite(m.Id)).ToList();
            var rest = mods.Where(m => !shell.IsFavorite(m.Id)).ToList();
            if (favs.Count > 0)
            {
                tiles.Children.Add(SubHead("\uE735", "FAVORIS", true));
                var w = new WrapPanel(); foreach (var m in favs) w.Children.Add(Tile(m)); tiles.Children.Add(w);
                if (rest.Count > 0) tiles.Children.Add(SubHead(null, "LES AUTRES", false));
            }
            var w2 = new WrapPanel(); foreach (var m in rest) w2.Children.Add(Tile(m)); tiles.Children.Add(w2);
        }

        static UIElement HelpLine(string glyph, string text)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
            var i = Ui.Icon(glyph, 12); i.Foreground = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24)); i.Margin = new Thickness(0, 2, 10, 0); i.VerticalAlignment = VerticalAlignment.Top;
            sp.Children.Add(i);
            var t = Ui.Text(text, 12.5, FontWeights.Normal, "SubText", new Thickness(0)); t.TextWrapping = TextWrapping.Wrap; t.MaxWidth = 560;
            sp.Children.Add(t);
            return sp;
        }

        static UIElement SubHead(string glyph, string text, bool first)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, first ? 0 : 6, 0, 10) };
            if (glyph != null) { var i = Ui.Icon(glyph, 10.5); i.Foreground = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24)); i.Margin = new Thickness(0, 1, 7, 0); sp.Children.Add(i); }
            sp.Children.Add(Ui.Text(text, 10.5, FontWeights.SemiBold, "FaintText", new Thickness(0)));
            return sp;
        }

        /// <summary>Déplace un outil dans l'ordre d'affichage (avant ou après un autre, ou d'un cran) ; passer dans l'autre groupe change son étoile.</summary>
        void Move(string id, string target, bool after, int step)
        {
            Shell.Current.MoveTool(id, target, after, step);
            Refill();
        }

        const string DragFormat = "mydashboard-outil";
        Point dragStart; bool dragArmed;

        UIElement Tile(Module m)
        {
            var sp = new DockPanel { LastChildFill = false };

            // état de l'outil, en bas de la tuile (rempli en tâche de fond)
            var status = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
            var dot = new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(3.5), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 8, 0), Background = new SolidColorBrush(Color.FromRgb(0x6B, 0x70, 0x86)) };
            var stext = Ui.Text("…", 12, FontWeights.SemiBold, "SubText", new Thickness(0));
            stext.TextWrapping = TextWrapping.NoWrap; stext.TextTrimming = TextTrimming.CharacterEllipsis;
            status.Children.Add(dot); status.Children.Add(stext);
            DockPanel.SetDock(status, Dock.Bottom);
            var shell = Shell.Current;
            bool fav = shell.IsFavorite(m.Id), inBar = shell.InBar(m.Id);
            if (editing)
            {
                var ctl = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
                DockPanel.SetDock(ctl, Dock.Bottom);
                var arrows = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(arrows, Dock.Right);
                var left = Ui.Button("IconBtn", Ui.Icon("\uE76B", 11), () => Move(m.Id, null, false, -1)); left.ToolTip = "Reculer d'une place";
                var rightb = Ui.Button("IconBtn", Ui.Icon("\uE76C", 11), () => Move(m.Id, null, false, 1)); rightb.ToolTip = "Avancer d'une place"; rightb.Margin = new Thickness(4, 0, 0, 0);
                arrows.Children.Add(left); arrows.Children.Add(rightb);
                ctl.Children.Add(arrows);
                var check = new Button { Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
                check.SetResourceReference(FrameworkElement.StyleProperty, "Link");
                var cl = Ui.IconLabel(inBar ? "\uE73A" : "\uE739", "Dans la barre");
                check.Content = cl; check.FontSize = 12.5; check.Opacity = inBar ? 1 : 0.6;
                check.ToolTip = inBar ? "Enlever de la barre de gauche (l'outil reste à l'accueil)" : "Remettre dans la barre de gauche";
                check.Click += (s, e) => { shell.Arrange(null, null, null, m.Id, !inBar); Refill(); };
                ctl.Children.Add(check);
                sp.Children.Add(ctl);
            }
            else sp.Children.Add(status);

            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
            var arrow = Ui.Icon("", 13, "FaintText");
            arrow.VerticalAlignment = VerticalAlignment.Top; arrow.Margin = new Thickness(0, 4, 0, 0); arrow.Opacity = 0;
            DockPanel.SetDock(arrow, Dock.Right);
            if (editing)
            {
                var star = Ui.Button("IconBtn", Ui.Icon(fav ? "\uE735" : "\uE734", 15), () => { shell.Arrange(null, m.Id, !fav, null, null); Refill(); });
                ((TextBlock)star.Content).Foreground = fav ? new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24)) : new SolidColorBrush(Color.FromArgb(0x99, 255, 255, 255));
                star.ToolTip = fav ? "Enlever des favoris" : "Mettre en favori"; star.VerticalAlignment = VerticalAlignment.Top;
                DockPanel.SetDock(star, Dock.Right); top.Children.Add(star);
            }
            else
            {
                top.Children.Add(arrow);
                if (fav) { var st = Ui.Icon("\uE735", 12); st.Foreground = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24)); st.VerticalAlignment = VerticalAlignment.Top; st.Margin = new Thickness(0, 5, 8, 0); DockPanel.SetDock(st, Dock.Right); top.Children.Add(st); }
                if (!inBar) { var nb = Ui.Icon("\uE8A0", 12, "FaintText"); nb.ToolTip = "Pas dans la barre de gauche"; nb.VerticalAlignment = VerticalAlignment.Top; nb.Margin = new Thickness(0, 5, 8, 0); DockPanel.SetDock(nb, Dock.Right); top.Children.Add(nb); }
            }
            var tile = Ui.GlyphTile(m.Glyph, 46, 20, 14, m.Colors);
            tile.HorizontalAlignment = HorizontalAlignment.Left;
            top.Children.Add(tile);
            DockPanel.SetDock(top, Dock.Top);
            sp.Children.Add(top);
            var name = Ui.Text(m.Title, 16, FontWeights.SemiBold, "Text", new Thickness(0, 0, 0, 5));
            DockPanel.SetDock(name, Dock.Top);
            sp.Children.Add(name);
            var blurb = Ui.Text(m.Blurb, 12.5, FontWeights.Normal, "SubText", new Thickness(0));
            blurb.LineHeight = 18;
            DockPanel.SetDock(blurb, Dock.Top);
            sp.Children.Add(blurb);

            // fond : léger dégradé de la couleur de l'outil dans le coin
            var glow = new RadialGradientBrush { Center = new Point(0.05, 0), GradientOrigin = new Point(0.05, 0), RadiusX = 0.9, RadiusY = 0.9 };
            glow.GradientStops.Add(new GradientStop(Ui.Alpha(m.Colors[0], 0x1F), 0));
            glow.GradientStops.Add(new GradientStop(Ui.Alpha(m.Colors[0], 0x00), 1));
            var layered = new Grid();
            layered.Children.Add(new Border { CornerRadius = new CornerRadius(18), Background = glow, Margin = new Thickness(-20, -18, -20, -18) });
            layered.Children.Add(sp);

            var normal = new SolidColorBrush(Color.FromArgb(0x0B, 255, 255, 255));
            var hover = new SolidColorBrush(Color.FromArgb(0x15, 255, 255, 255));
            var rest = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255));
            var card = new Border
            {
                Child = layered, Width = 268, MinHeight = 196, Margin = new Thickness(0, 0, 16, 16), Padding = new Thickness(20, 18, 20, 16),
                CornerRadius = new CornerRadius(18), Background = normal, BorderThickness = new Thickness(1), BorderBrush = rest, Cursor = Cursors.Hand,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new TransformGroup { Children = { new ScaleTransform(1, 1), new TranslateTransform() } }, Tag = m.Id, ClipToBounds = false,
            };
            var edge = new SolidColorBrush(Ui.Alpha(m.Colors[1], 0x88));
            if (editing)
            {
                var dash = new SolidColorBrush(Ui.Alpha(m.Colors[1], 0x66));
                card.BorderBrush = dash; card.Cursor = Cursors.SizeAll; card.AllowDrop = true;
                card.ToolTip = "Glisse pour changer la place de « " + m.Title + " »";
                if (!inBar) card.Opacity = 0.6;
                card.PreviewMouseLeftButtonDown += (s, e) => { dragStart = e.GetPosition(null); dragArmed = !(e.OriginalSource is DependencyObject && FindButton((DependencyObject)e.OriginalSource)); };
                card.PreviewMouseMove += (s, e) =>
                {
                    if (!dragArmed || e.LeftButton != MouseButtonState.Pressed) return;
                    var p = e.GetPosition(null);
                    if (Math.Abs(p.X - dragStart.X) < 6 && Math.Abs(p.Y - dragStart.Y) < 6) return;
                    dragArmed = false;
                    card.Opacity = 0.4;
                    DragDrop.DoDragDrop(card, new DataObject(DragFormat, m.Id), DragDropEffects.Move);
                    card.Opacity = inBar ? 1 : 0.6;
                };
                var mark = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24));
                card.DragOver += (s, e) =>
                {
                    if (!e.Data.GetDataPresent(DragFormat)) return;
                    e.Effects = DragDropEffects.Move; e.Handled = true;
                    bool after = e.GetPosition(card).X > card.ActualWidth / 2;
                    card.BorderBrush = mark; card.BorderThickness = after ? new Thickness(1, 1, 4, 1) : new Thickness(4, 1, 1, 1);
                };
                card.DragLeave += (s, e) => { card.BorderBrush = dash; card.BorderThickness = new Thickness(1); };
                card.Drop += (s, e) =>
                {
                    if (!e.Data.GetDataPresent(DragFormat)) return;
                    e.Handled = true;
                    card.BorderBrush = dash; card.BorderThickness = new Thickness(1);
                    var id = (string)e.Data.GetData(DragFormat);
                    bool after = e.GetPosition(card).X > card.ActualWidth / 2;
                    var mid = m.Id;
                    card.Dispatcher.BeginInvoke(new Action(() => Move(id, mid, after, 0)));
                };
                return card;
            }
            card.MouseEnter += (s, e) => { card.Background = hover; card.BorderBrush = edge; arrow.Opacity = 1; Anim.Hover(card, 1.02); };
            card.MouseLeave += (s, e) => { card.Background = normal; card.BorderBrush = rest; arrow.Opacity = 0; Anim.Hover(card, 1); };
            card.MouseLeftButtonUp += (s, e) => Shell.Current.Navigate(m.Id);

            FillStatus(m, dot, stext, (mod, hs) =>
            {
                if (hs != null && hs.Kind == HomeStatus.Tone.Warn) todos[mod.Id] = hs; else todos.Remove(mod.Id);
                ShowTodo();
            });
            return card;
        }

        static readonly Color Good = Color.FromRgb(0x34, 0xD3, 0x99), Warn = Color.FromRgb(0xFB, 0xBF, 0x24), Live = Color.FromRgb(0x38, 0xBD, 0xF8), Neutral = Color.FromRgb(0x6B, 0x70, 0x86);

        /// <summary>Ce qui attend une action : les outils dont l'état est en alerte, dans l'ordre des tuiles.</summary>
        public static List<KeyValuePair<Module, HomeStatus>> TodoList(IEnumerable<Module> order, IDictionary<string, HomeStatus> states)
        {
            var res = new List<KeyValuePair<Module, HomeStatus>>();
            foreach (var m in order)
            {
                HomeStatus st;
                if (states.TryGetValue(m.Id, out st) && st != null && st.Kind == HomeStatus.Tone.Warn && !string.IsNullOrEmpty(st.Text)) res.Add(new KeyValuePair<Module, HomeStatus>(m, st));
            }
            return res;
        }

        /// <summary>Carte « À faire » : cachée quand rien n'attend, et pendant « Personnaliser ».</summary>
        void ShowTodo()
        {
            var list = editing ? new List<KeyValuePair<Module, HomeStatus>>() : TodoList(Shell.Current.VisibleModules.Where(x => x.Id != Id), todos);
            todo.Child = null;
            todo.Visibility = list.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (list.Count == 0) return;
            var sp = new StackPanel();
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            var ic = Ui.Icon("\uE7BA", 13); ic.Foreground = new SolidColorBrush(Warn); ic.Margin = new Thickness(0, 1, 8, 0);
            head.Children.Add(ic);
            head.Children.Add(Ui.Text("À FAIRE", 11.5, FontWeights.SemiBold, "SubText", new Thickness(0)));
            head.Children.Add(Ui.Text("  ·  " + list.Count + (list.Count > 1 ? " outils te signalent quelque chose" : " outil te signale quelque chose"), 11.5, FontWeights.Normal, "FaintText", new Thickness(0)));
            sp.Children.Add(head);
            var hover = new SolidColorBrush(Color.FromArgb(0x12, 255, 255, 255));
            foreach (var kv in list)
            {
                var m = kv.Key;
                var row = new DockPanel { LastChildFill = true };
                var go = Ui.Icon("\uE76C", 11, "FaintText"); go.VerticalAlignment = VerticalAlignment.Center; go.Margin = new Thickness(10, 0, 0, 0);
                DockPanel.SetDock(go, Dock.Right); row.Children.Add(go);
                var gt = Ui.GlyphTile(m.Glyph, 26, 12, 8, m.Colors); gt.VerticalAlignment = VerticalAlignment.Center; gt.Margin = new Thickness(0, 0, 12, 0);
                DockPanel.SetDock(gt, Dock.Left); row.Children.Add(gt);
                var name = Ui.Text(m.Title, 13, FontWeights.SemiBold, "Text", new Thickness(0, 0, 12, 0)); name.VerticalAlignment = VerticalAlignment.Center; name.Width = 150;
                DockPanel.SetDock(name, Dock.Left); row.Children.Add(name);
                var what = Ui.Text(kv.Value.Text, 13, FontWeights.Normal, "SubText", new Thickness(0)); what.VerticalAlignment = VerticalAlignment.Center;
                what.TextWrapping = TextWrapping.NoWrap; what.TextTrimming = TextTrimming.CharacterEllipsis;
                row.Children.Add(what);
                var line = new Border { Child = row, Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(-10, 0, -10, 0), CornerRadius = new CornerRadius(10), Background = Brushes.Transparent, Cursor = Cursors.Hand };
                line.MouseEnter += (s, e) => line.Background = hover;
                line.MouseLeave += (s, e) => line.Background = Brushes.Transparent;
                line.MouseLeftButtonUp += (s, e) => Shell.Current.Navigate(m.Id);
                sp.Children.Add(line);
            }
            todo.Child = sp;
            todo.Margin = new Thickness(0, 0, 0, 22); todo.Padding = new Thickness(18, 14, 18, 10); todo.CornerRadius = new CornerRadius(14);
            todo.BorderThickness = new Thickness(1); todo.BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFB, 0xBF, 0x24)); todo.Background = new SolidColorBrush(Color.FromArgb(0x10, 0xFB, 0xBF, 0x24));
        }

        static void FillStatus(Module m, Border dot, TextBlock text, Action<Module, HomeStatus> seen = null)
        {
            Action<HomeStatus> apply = st =>
            {
                if (seen != null) seen(m, st);
                if (st == null) { ((FrameworkElement)text.Parent).Visibility = Visibility.Collapsed; return; }
                text.Text = st.Text;
                var c = st.Kind == HomeStatus.Tone.Good ? Good : st.Kind == HomeStatus.Tone.Warn ? Warn : st.Kind == HomeStatus.Tone.Live ? Live : Neutral;
                dot.Background = new SolidColorBrush(c);
                if (st.Kind != HomeStatus.Tone.Neutral) dot.Effect = new DropShadowEffect { Color = c, BlurRadius = 8, ShadowDepth = 0, Opacity = 0.9 };
                text.SetResourceReference(TextBlock.ForegroundProperty, st.Kind == HomeStatus.Tone.Neutral ? "FaintText" : "SubText");
            };
            if (Shell.Current.Still)
            {
                HomeStatus st = null;
                try { st = m.GetHomeStatus(); } catch { }
                apply(st);
                return;
            }
            var ui = text.Dispatcher;
            Task.Run(() => { try { return m.GetHomeStatus(); } catch { return null; } })
                .ContinueWith(t => ui.BeginInvoke(new Action(() => apply(t.Result))));
        }

        static bool FindButton(DependencyObject d)
        {
            while (d != null) { if (d is ButtonBase) return true; if (d is Border && ((Border)d).Width == 268) return false; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); }
            return false;
        }

        /// <summary>Rendus : 3 = la carte « Nouveautés » après une mise à jour, 1 = personnaliser (exemple de favoris et d'outils hors de la barre), 2 = accueil avec ces réglages.</summary>
        public override void SelectTab(int i)
        {
            var v = View;
            if (i == 3) { Shell.Current.Settings.LastSeenVersion = "0.6.8"; ShowNews(); return; }   // mode rendu : rien n'est enregistré
            if (i >= 1)
            {
                var st = Shell.Current.Settings;
                st.Favorites = new List<string> { "colis", "capture", "sante" };
                st.OffBar = new List<string> { "veille", "formatage", "batteries" };
                Shell.Current.Arrange(null, null, null, null, null);
            }
            OnShown();
            Customize(i == 1);
        }
    }
}
