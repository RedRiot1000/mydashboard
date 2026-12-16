using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MyDashboard.RegieApp
{
    /// <summary>Le contenu d'un groupe : des widgets posés sur la grille du groupe (24 × 24, comme le tableau), enregistrés dans ses réglages.</summary>
    public static class Groups
    {
        public const int Max = 40;

        /// <summary>Les réglages d'un widget pour en faire un second : sans raccourci clavier (il resterait au premier), chrono à zéro, et de nouveaux noms dans un groupe.</summary>
        public static Dictionary<string, string> CopyOptions(BlockPlace b)
        {
            var c = new BlockPlace { Id = b.Id, Opt = new Dictionary<string, string>(b.Opt ?? new Dictionary<string, string>()) };
            c.Opt.Remove("key");
            if (Blocks.KindOf(b.Id) == Widgets.Chrono) Stopwatches.Reset(c);
            if (Blocks.KindOf(b.Id) == Widgets.Groupe)
            {
                var items = Parse(Widgets.Get(b, "items"));
                foreach (var k in items) { k.Opt = CopyOptions(k); k.Id = NewId(Blocks.KindOf(k.Id)); }
                c.Opt["items"] = Format(items);
            }
            return c.Opt;
        }

        public static string NewId(string kind) { return kind + "#" + Guid.NewGuid().ToString("N").Substring(0, 8); }

        /// <summary>Relit le contenu d'un groupe. Ce qui est abîmé, inconnu, en double ou posé sur un autre est écarté ; un groupe ne contient pas de groupe.</summary>
        public static List<BlockPlace> Parse(string s)
        {
            var res = new List<BlockPlace>();
            List<BlockPlace> raw = null;
            try { if (!string.IsNullOrEmpty(s)) raw = new JavaScriptSerializer().Deserialize<List<BlockPlace>>(s); } catch { }
            foreach (var b in raw ?? new List<BlockPlace>())
            {
                if (res.Count >= Max) break;
                if (b == null || !Blocks.IsWidget(b.Id) || Blocks.KindOf(b.Id) == Widgets.Groupe || Blocks.KindOf(b.Id) == Widgets.Cadre || res.Any(o => o.Id == b.Id)) continue;
                int w = Math.Max(Blocks.MinW, Math.Min(Blocks.Cols, b.W)), h = Math.Max(Blocks.MinH, Math.Min(Blocks.Rows, b.H));
                int x = Math.Max(0, Math.Min(Blocks.Cols - w, b.X)), y = Math.Max(0, Math.Min(Blocks.Rows - h, b.Y));
                if (res.Any(o => x < o.X + o.W && o.X < x + w && y < o.Y + o.H && o.Y < y + h)) continue;
                res.Add(new BlockPlace { Id = b.Id, X = x, Y = y, W = w, H = h, Opt = b.Opt == null ? new Dictionary<string, string>() : new Dictionary<string, string>(b.Opt) });
                res[res.Count - 1].Opt.Remove("der");
            }
            return res;
        }

        public static string Format(List<BlockPlace> items)
        {
            return new JavaScriptSerializer().Serialize((items ?? new List<BlockPlace>()).Where(b => b != null && !b.Hidden).Take(Max).ToList());
        }

        /// <summary>Ajoute un widget au groupe (caché : il reste à le poser). Dans un groupe, il est trois fois plus grand que sur le tableau, à proportion.</summary>
        public static BlockPlace Add(List<BlockPlace> items, string kind, Dictionary<string, string> opt)
        {
            var d = Widgets.Def(kind);
            if (d == null || kind == Widgets.Groupe || kind == Widgets.Cadre || items.Count >= Max) return null;
            var b = new BlockPlace { Id = NewId(kind), Hidden = true, W = Math.Min(Blocks.Cols, d.W * 3), H = Math.Min(Blocks.Rows, d.H * 3), Opt = opt == null ? new Dictionary<string, string>() : new Dictionary<string, string>(opt) };
            items.Add(b);
            return b;
        }

        /// <summary>De quoi commencer une pile : l'heure, le ping et la musique.</summary>
        public static List<BlockPlace> Stack() { return new List<BlockPlace> { K(Widgets.Heure, 0, 0, 12, 8), K(Widgets.Mesure, 12, 0, 12, 8, "m", "ping"), K(Widgets.Morceau, 0, 8, 24, 10) }; }

        static BlockPlace K(string kind, int x, int y, int w, int h, params string[] opt)
        {
            var b = new BlockPlace { Id = NewId(kind), X = x, Y = y, W = w, H = h };
            for (int i = 0; i + 1 < opt.Length; i += 2) b.Opt[opt[i]] = opt[i + 1];
            return b;
        }

        public static readonly string[] Presets = { "Partie en cours", "Actions", "Horloge et minuteurs", "Volume", "Vocal" };

        /// <summary>Un groupe tout fait, à modifier ensuite : les grands blocs d'origine refaits en petits widgets.</summary>
        public static List<BlockPlace> Preset(string name)
        {
            switch (name)
            {
                case "Partie en cours":
                    return new List<BlockPlace>
                    {
                        K(Widgets.Jeu, 0, 0, 24, 6),
                        K(Widgets.Mesure, 0, 6, 8, 6, "m", "ping"), K(Widgets.Mesure, 8, 6, 8, 6, "m", "box"), K(Widgets.Mesure, 16, 6, 8, 6, "m", "gpu"),
                        K(Widgets.Mesure, 0, 12, 8, 6, "m", "gpuc"), K(Widgets.Mesure, 8, 12, 8, 6, "m", "cpuc"), K(Widgets.Mesure, 16, 12, 8, 6, "m", "ram"),
                        K(Widgets.Courbe, 0, 18, 12, 6, "m", "ping"), K(Widgets.Courbe, 12, 18, 12, 6, "m", "temp"),
                    };
                case "Actions":
                    return new List<BlockPlace>
                    {
                        K(Widgets.Act, 0, 0, 8, 12, "a", "clip"), K(Widgets.Act, 8, 0, 8, 12, "a", "shot"), K(Widgets.Act, 16, 0, 8, 12, "a", "lag"),
                        K(Widgets.Act, 0, 12, 8, 12, "a", "texte"), K(Widgets.Act, 8, 12, 8, 12, "a", "video"), K(Widgets.Act, 16, 12, 8, 12, "a", "micro"),
                    };
                case "Horloge et minuteurs":
                    return new List<BlockPlace>
                    {
                        K(Widgets.Heure, 0, 0, 12, 7), K(Widgets.Date, 12, 0, 12, 7), K(Widgets.Minuteurs, 0, 7, 24, 11),
                        K(Widgets.Act, 0, 18, 6, 6, "a", "minuteur", "p", "5", "nom", "5 min"), K(Widgets.Act, 6, 18, 6, 6, "a", "minuteur", "p", "10", "nom", "10 min"),
                        K(Widgets.Act, 12, 18, 6, 6, "a", "minuteur", "p", "15", "nom", "15 min"), K(Widgets.Act, 18, 18, 6, 6, "a", "minuteur", "p", "30", "nom", "30 min"),
                    };
                case "Vocal":
                    return new List<BlockPlace>
                    {
                        K(Widgets.Salon, 0, 0, 24, 16),
                        K(Widgets.Act, 0, 16, 8, 8, "a", "micro"), K(Widgets.Act, 8, 16, 8, 8, "a", "casque"), K(Widgets.Act, 16, 16, 8, 8, "a", "sortie"),
                    };
                case "Volume":
                    return new List<BlockPlace>
                    {
                        K(Widgets.VolGen, 0, 0, 24, 8), K(Widgets.VolApp, 0, 8, 24, 8),
                        K(Widgets.Act, 0, 16, 8, 8, "a", "seul"), K(Widgets.Act, 8, 16, 8, 8, "a", "mutegen"), K(Widgets.Act, 16, 16, 8, 8, "a", "sortie"),
                    };
            }
            return new List<BlockPlace>();
        }
    }

    /// <summary>Le widget « Groupe » : une carte qui contient sa propre grille de widgets.</summary>
    public partial class RegieBoard
    {
        readonly Dictionary<string, List<Widget>> groupKids = new Dictionary<string, List<Widget>>();

        IEnumerable<Widget> AllWidgets() { return widgets.Values.Concat(groupKids.Values.SelectMany(x => x)).ToList(); }

        /// <summary>Tous les boutons d'action affichés : ceux du tableau et ceux rangés dans un groupe.</summary>
        List<BlockPlace> ActPlaces()
        {
            var res = new List<BlockPlace>();
            foreach (var p in layout.Where(z => !z.Hidden && z.W > 0))
            {
                if (Blocks.KindOf(p.Id) == Widgets.Act) res.Add(p);
                else if (Blocks.KindOf(p.Id) == Widgets.Groupe) res.AddRange(Groups.Parse(Widgets.Get(p, "items")).Where(k => Blocks.KindOf(k.Id) == Widgets.Act));
            }
            return res;
        }

        static void SetCell(FrameworkElement el, BlockPlace b)
        {
            Grid.SetColumn(el, b.X); Grid.SetColumnSpan(el, b.W); Grid.SetRow(el, b.Y); Grid.SetRowSpan(el, b.H);
        }

        static Grid InnerGrid()
        {
            var g = new Grid();
            for (int i = 0; i < Blocks.Cols; i++) g.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < Blocks.Rows; i++) g.RowDefinitions.Add(new RowDefinition());
            return g;
        }

        Widget BuildGroup(BlockPlace b)
        {
            var items = Groups.Parse(Widgets.Get(b, "items"));
            var kids = new List<Widget>();
            var inner = InnerGrid();
            foreach (var c in items)
            {
                var k = BuildWidget(c);
                k.View.Margin = new Thickness(2);
                SetCell(k.View, c);
                inner.Children.Add(k.View);
                kids.Add(k);
            }
            groupKids[b.Id] = kids;
            var dock = new DockPanel();
            string title = Widgets.Get(b, "titre");
            if (title.Length > 0)
            {
                var head = Ui.SectionTitle(title.ToUpper());
                head.Margin = new Thickness(6, 2, 0, 4);
                DockPanel.SetDock(head, Dock.Top);
                dock.Children.Add(head);
            }
            if (items.Count == 0) dock.Children.Add(Hint("Groupe vide. Dans « Organiser », sa roue ouvre son contenu : tu y poses des widgets et tu les ranges comme sur le tableau."));
            else dock.Children.Add(inner);
            var w = new Widget { Place = b, View = Shell_(dock, 5) };
            GroupMoments(kids);
            w.Tick = () => { GroupMoments(kids); foreach (var k in kids) { try { if (k.Tick != null) k.Tick(); } catch { } } };
            w.Demo = () => { foreach (var k in kids) { try { if (k.Demo != null) k.Demo(); else if (k.Tick != null) k.Tick(); } catch { } } };
            return w;
        }

        // ---------------------------------------------------------------- l'éditeur d'un groupe : sa grille en grand

        string grpFamily = "w:Temps";

        /// <summary>Pour les tests et les rendus : ouvre le contenu d'un groupe.</summary>
        public void OpenGroup(string id) { var g = Blocks.Find(layout, id); if (g != null) ShowGroupEditor(g); }

        /// <summary>Pour les tests : ajoute un widget à un groupe, comme un clic dans sa palette. Rend le nombre de widgets du groupe (-1 si refusé).</summary>
        public int TestGroupAdd(string id, string kind, Dictionary<string, string> opt)
        {
            var g = Blocks.Find(layout, id);
            if (g == null) return -1;
            var items = Groups.Parse(Widgets.Get(g, "items"));
            if (!GroupAdd(g, items, kind, opt)) return -1;
            return groupKids.ContainsKey(id) ? groupKids[id].Count : -1;
        }

        void GroupSave(BlockPlace g, List<BlockPlace> items)
        {
            g.Opt["items"] = Groups.Format(items);
            SaveLayout();
            RebuildWidget(g.Id);
            ApplyLayout();
        }

        bool GroupAdd(BlockPlace g, List<BlockPlace> items, string kind, Dictionary<string, string> opt)
        {
            var c = Groups.Add(items, kind, opt);
            if (c == null) return false;
            if (!Blocks.Show(items, c.Id)) { items.Remove(c); return false; }
            GroupSave(g, items);
            return true;
        }

        void ShowGroupEditor(BlockPlace g)
        {
            overlay.Children.Clear();
            var items = Groups.Parse(Widgets.Get(g, "items"));
            var sp = new StackPanel();
            sp.Children.Add(Ui.Label("Contenu du groupe", 17, Ui.Text, FontWeights.SemiBold));
            sp.Children.Add(new TextBlock
            {
                Text = "C'est la grille du groupe, en grand. Clique un widget ci-dessous pour l'ajouter ; glisse-le pour le déplacer, tire son coin pour changer sa taille, "
                     + "lâche-le sur un autre pour échanger leurs places. Au survol : sa roue le règle, sa croix l'enlève.",
                TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12, Margin = new Thickness(0, 6, 0, 8)
            });

            var titleBox = SmallBox(240, "Titre affiché en haut du groupe (facultatif)");
            titleBox.Text = Widgets.Get(g, "titre"); titleBox.MaxLength = 30; titleBox.Margin = new Thickness(0);
            var more = new Dictionary<string, Func<string[]>>();
            Action commit = () =>
            {
                string t = titleBox.Text.Trim(); if (t.Length == 0) g.Opt.Remove("titre"); else g.Opt["titre"] = t;
                foreach (var kv in more) { string v = kv.Value()[0]; if (v.Length == 0) g.Opt.Remove(kv.Key); else g.Opt[kv.Key] = v; }
            };
            var show = new Grid();
            show.ColumnDefinitions.Add(new ColumnDefinition()); show.ColumnDefinitions.Add(new ColumnDefinition());
            StackPanel showL = new StackPanel { Margin = new Thickness(0, 0, 12, 0) }, showR = new StackPanel(), showDelay = new StackPanel();
            Grid.SetColumn(showR, 1); show.Children.Add(showL); show.Children.Add(showR);
            foreach (var od in Widgets.Options(g).Where(x => !Look.IsLookKey(x.Key)))
            {
                if (od.Key == "piledef") showL.Children.Add(showDelay);
                more[od.Key] = AddField(od.Key == Moments.Key ? showR : od.Key == "piledef" ? showDelay : showL, od, Widgets.Get(g, od.Key));
            }
            Action showPile = () => showDelay.Visibility = more["pile"]()[0] == "1" ? Visibility.Visible : Visibility.Collapsed;
            show.AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler((s, e) => showPile()), true);
            showPile();
            var note = Note();
            Action reopen = () => { commit(); ShowGroupEditor(g); };

            // --- la palette
            var fam = new WrapPanel();
            foreach (var f in Widgets.Families.Where(x => x != "Blocs" && x != "Groupes").Select(x => "w:" + x).Concat(Acts.Families.Select(x => "a:" + x)))
            {
                string key = f;
                var chip = Mini((key.StartsWith("a:") ? "Bouton : " : "") + key.Substring(2), () => { grpFamily = key; reopen(); }, grpFamily == key);
                chip.Margin = new Thickness(0, 0, 5, 5);
                fam.Children.Add(chip);
            }
            sp.Children.Add(fam);
            var pal = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) };
            string famName = grpFamily.Substring(2);
            foreach (var palItem in (grpFamily.StartsWith("a:") ? Acts.Palette() : Widgets.Palette()).Where(x => x.Family == famName && x.Kind != Widgets.Cadre))
            {
                var it = palItem;
                var chip = Mini("+ " + it.Title, () =>
                {
                    commit();
                    if (!GroupAdd(g, items, it.Kind, it.Opt))
                    {
                        Say(note, items.Count >= Groups.Max ? "Quarante widgets au plus dans un groupe." : "Plus de place dans le groupe : rétrécis ou enlève un widget d'abord.", true);
                        return;
                    }
                    var added = items[items.Count - 1];
                    if (NeedsSetup(added)) ShowWidgetOptions(added, () => { GroupSave(g, items); ShowGroupEditor(g); });
                    else ShowGroupEditor(g);
                }, false);
                chip.ToolTip = PreviewTip(chip, it, "Clique pour l'ajouter au groupe.");
                chip.Margin = new Thickness(0, 0, 5, 5);
                pal.Children.Add(chip);
            }
            sp.Children.Add(pal);

            // --- la grille, aux proportions du groupe sur le tableau
            double ratio = board.ActualWidth > 0 && board.ActualHeight > 0 ? (g.W * board.ActualWidth) / (g.H * board.ActualHeight) : (g.W * 1.75) / g.H;
            double cw = 700, chh = cw / ratio;
            if (chh > 400) { chh = 400; cw = Math.Max(240, chh * ratio); }
            var canvas = InnerGrid();
            canvas.Width = cw; canvas.Height = chh; canvas.Background = Ui.Bg; canvas.HorizontalAlignment = HorizontalAlignment.Center;
            var frame = new Border { BorderBrush = Ui.PanelLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(4), Background = Ui.Bg, HorizontalAlignment = HorizontalAlignment.Center, Child = canvas };
            var mark = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(2), IsHitTestVisible = false, Visibility = Visibility.Collapsed };
            Panel.SetZIndex(mark, 50);
            canvas.Children.Add(mark);
            if (items.Count == 0)
            {
                var empty = Hint("Groupe vide : choisis une famille au-dessus, puis clique un widget.");
                Grid.SetColumnSpan(empty, Blocks.Cols); Grid.SetRowSpan(empty, Blocks.Rows);
                canvas.Children.Add(empty);
            }

            string moving = null;
            bool sizing = false, fits = false;
            Point fromPt = new Point();
            int ox = 0, oy = 0, ow = 0, oh = 0, tx = 0, ty = 0, tw = 0, th = 0;
            Action<int, int, int, int, bool> showMark = (mx, my, mw, mh, good) =>
            {
                var col = good ? Color.FromRgb(0x34, 0xD3, 0x99) : Color.FromRgb(0xEF, 0x44, 0x44);
                mark.BorderBrush = new SolidColorBrush(col);
                mark.Background = new SolidColorBrush(Color.FromArgb(0x38, col.R, col.G, col.B));
                Grid.SetColumn(mark, mx); Grid.SetColumnSpan(mark, mw); Grid.SetRow(mark, my); Grid.SetRowSpan(mark, mh);
                mark.Visibility = Visibility.Visible;
            };

            foreach (var child in items)
            {
                var c = child;
                var kid = BuildWidget(c);
                try { if (kid.Demo != null) kid.Demo(); } catch { }
                var slot = new Grid { Margin = new Thickness(2) };
                slot.Children.Add(kid.View);
                var cover = new Grid { Background = new SolidColorBrush(Color.FromArgb(0x01, 0, 0, 0)), Cursor = Cursors.SizeAll, ToolTip = Blocks.TitleOf(c) + "  ·  " + c.W + " × " + c.H };
                cover.Children.Add(new Border { BorderBrush = Ui.Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), IsHitTestVisible = false, Opacity = 0.6 });
                var tools = new StackPanel { Orientation = Orientation.Horizontal };
                if (Widgets.Options(c).Count > 0)
                {
                    var gear = Ui.IconButton("", () => { commit(); ShowWidgetOptions(c, () => { GroupSave(g, items); ShowGroupEditor(g); }); }, "Régler ce widget");
                    gear.Cursor = Cursors.Hand;
                    tools.Children.Add(gear);
                }
                var del = Ui.IconButton("", () => { items.Remove(c); commit(); GroupSave(g, items); ShowGroupEditor(g); }, "Enlever du groupe");
                del.Cursor = Cursors.Hand;
                tools.Children.Add(del);
                var toolBox = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x14, 0x16, 0x28)), CornerRadius = new CornerRadius(0, 12, 0, 10), Child = tools, Opacity = 0,
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.Arrow
                };
                cover.Children.Add(toolBox);
                var grip = new Border
                {
                    Width = 20, Height = 20, Background = Ui.Accent, CornerRadius = new CornerRadius(8, 0, 12, 0), Cursor = Cursors.SizeNWSE, Opacity = 0,
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, ToolTip = "Tirer pour changer la taille"
                };
                cover.Children.Add(grip);
                cover.MouseEnter += (s, e) => { toolBox.Opacity = 1; grip.Opacity = 1; };
                cover.MouseLeave += (s, e) => { if (moving != c.Id) { toolBox.Opacity = 0; grip.Opacity = 0; } };
                cover.MouseLeftButtonDown += (s, e) =>
                {
                    if (Inside(e.OriginalSource as DependencyObject, toolBox)) return;
                    moving = c.Id; sizing = Inside(e.OriginalSource as DependencyObject, grip); fits = false;
                    fromPt = e.GetPosition(canvas);
                    ox = tx = c.X; oy = ty = c.Y; ow = tw = c.W; oh = th = c.H;
                    cover.CaptureMouse();
                    e.Handled = true;
                };
                cover.MouseMove += (s, e) =>
                {
                    if (moving != c.Id || !cover.IsMouseCaptured) return;
                    var at = e.GetPosition(canvas);
                    int dx = (int)Math.Round((at.X - fromPt.X) / (cw / Blocks.Cols)), dy = (int)Math.Round((at.Y - fromPt.Y) / (chh / Blocks.Rows));
                    int gx, gy, gw, gh;
                    if (sizing)
                    {
                        tx = ox; ty = oy;
                        tw = Math.Max(Blocks.MinW, Math.Min(Blocks.Cols - ox, ow + dx));
                        th = Math.Max(Blocks.MinH, Math.Min(Blocks.Rows - oy, oh + dy));
                        fits = (tw != ow || th != oh) && Blocks.Free(items, tx, ty, tw, th, c.Id);
                        gx = tx; gy = ty; gw = tw; gh = th;
                    }
                    else
                    {
                        tw = ow; th = oh;
                        tx = Math.Max(0, Math.Min(Blocks.Cols - ow, ox + dx));
                        ty = Math.Max(0, Math.Min(Blocks.Rows - oh, oy + dy));
                        string other;
                        int kind = Blocks.DropKind(items, c.Id, tx, ty, out other);
                        fits = kind != 0;
                        gx = tx; gy = ty; gw = tw; gh = th;
                        if (kind == 2) { var o = Blocks.Find(items, other); gx = o.X; gy = o.Y; gw = o.W; gh = o.H; }
                    }
                    if (tx == ox && ty == oy && tw == ow && th == oh) { mark.Visibility = Visibility.Collapsed; return; }
                    showMark(gx, gy, gw, gh, fits);
                };
                cover.MouseLeftButtonUp += (s, e) =>
                {
                    if (moving != c.Id) return;
                    moving = null;                       // d'abord poser, ensuite lâcher la souris (sinon le geste est annulé)
                    mark.Visibility = Visibility.Collapsed;
                    bool done = fits && (sizing ? Blocks.Resize(items, c.Id, tw, th) : Blocks.MoveTo(items, c.Id, tx, ty));
                    cover.ReleaseMouseCapture();
                    e.Handled = true;
                    if (!done) return;
                    commit(); GroupSave(g, items); ShowGroupEditor(g);
                };
                cover.LostMouseCapture += (s, e) => { if (moving == c.Id) { moving = null; mark.Visibility = Visibility.Collapsed; } };
                slot.Children.Add(cover);
                SetCell(slot, c);
                canvas.Children.Add(slot);
            }
            sp.Children.Add(frame);
            sp.Children.Add(show);
            note.Margin = new Thickness(0, 8, 0, 0);
            sp.Children.Add(note);

            var bottom = new DockPanel { Margin = new Thickness(0, 12, 0, 0), LastChildFill = false };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            var titleLbl = Ui.Label("Titre :", 12, Ui.Dim, FontWeights.SemiBold);
            titleLbl.VerticalAlignment = VerticalAlignment.Center; titleLbl.Margin = new Thickness(0, 0, 8, 0);
            titleRow.Children.Add(titleLbl); titleRow.Children.Add(titleBox);
            DockPanel.SetDock(titleRow, Dock.Left);
            bottom.Children.Add(titleRow);
            var close = Ui.TextButton("Terminé", () => { commit(); GroupSave(g, items); overlay.Visibility = Visibility.Collapsed; }, true);
            DockPanel.SetDock(close, Dock.Right);
            bottom.Children.Add(close);
            var lookBtn = Ui.TextButton("Apparence…", () => { commit(); GroupSave(g, items); ShowWidgetOptions(g, () => { SaveLayout(); RebuildWidget(g.Id); ApplyLayout(); ShowGroupEditor(g); }, true); }, false);
            lookBtn.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(lookBtn, Dock.Right);
            bottom.Children.Add(lookBtn);
            if (items.Count > 0)
            {
                var clear = Ui.TextButton("Vider le groupe", () => { items.Clear(); commit(); GroupSave(g, items); ShowGroupEditor(g); }, false);
                clear.Margin = new Thickness(0, 0, 8, 0);
                DockPanel.SetDock(clear, Dock.Right);
                bottom.Children.Add(clear);
            }

            // « Terminé » reste sous les yeux, même quand le reste défile
            var whole = new DockPanel();
            DockPanel.SetDock(bottom, Dock.Bottom);
            whole.Children.Add(bottom);
            whole.Children.Add(new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 740 });
            overlay.Children.Add(new Border
            {
                Background = Ui.Raised, BorderBrush = Ui.Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(24, 20, 24, 20), Width = 780,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = whole
            });
            overlay.Visibility = Visibility.Visible;
            WantKeyboard();
        }
    }
}
