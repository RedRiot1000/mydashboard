using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyDashboard.DisqueApp
{
    /// <summary>Choix gardés d'une fois sur l'autre (catégories cochées).</summary>
    public class CleanPrefs
    {
        public List<string> On { get; set; }
        public List<string> Off { get; set; }
        public CleanPrefs() { On = new List<string>(); Off = new List<string>(); }
        static string FilePath { get { return Path.Combine(AppInfo.Dir, "disque", "nettoyeur.json"); } }
        public static CleanPrefs Load() { return Json.Load<CleanPrefs>(FilePath) ?? new CleanPrefs(); }
        public void Save() { Json.Save(FilePath, this); }
    }

    /// <summary>L'écran « Nettoyer » d'Espace disque : catégories mesurées, cochées, puis vidées en un clic.</summary>
    public class CleanView : Grid
    {
        class Row
        {
            public CleanCat Cat;
            public CheckBox Check;
            public TextBlock Size, Status;
            public bool Selected { get { return Check.IsChecked == true; } }
        }

        readonly bool demo, isAdmin;
        readonly Action relaunchAdmin;
        readonly List<Row> rows = new List<Row>();
        readonly CleanPrefs prefs;
        readonly TextBlock bigText, bigSub, status;
        readonly Button cleanBtn, measureBtn;
        readonly TextBlock cleanText;
        readonly ProgressBar bar;
        readonly Border adminBar;
        volatile bool cancel;
        bool measuring, cleaning, measuredOnce;

        public bool Busy { get { return cleaning; } }
        public void Cancel() { cancel = true; }

        public CleanView(bool demo, bool isAdmin, Action relaunchAdmin)
        {
            this.demo = demo; this.isAdmin = isAdmin; this.relaunchAdmin = relaunchAdmin;
            prefs = demo ? new CleanPrefs() : CleanPrefs.Load();
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());

            // --- résumé + boutons ---
            var head = new DockPanel();
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(btns, Dock.Right);
            measureBtn = Ui.Button("Ghost", Ui.IconLabel("", "Remesurer"), () => StartMeasure(false));
            measureBtn.Margin = new Thickness(0, 0, 10, 0);
            btns.Children.Add(measureBtn);
            cleanText = new TextBlock { Text = "Nettoyer" };
            var cl = new StackPanel { Orientation = Orientation.Horizontal };
            var cg = Ui.Icon("", 13); cg.Margin = new Thickness(0, 1, 9, 0); cg.Foreground = Brushes.White;
            cl.Children.Add(cg); cl.Children.Add(cleanText);
            cleanBtn = Ui.Button("Primary", cl, OnCleanClick);
            btns.Children.Add(cleanBtn);
            head.Children.Add(btns);

            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            bigText = Ui.Text("…", 26, FontWeights.Bold, "Text", new Thickness(0));
            line.Children.Add(bigText);
            bigSub = Ui.Text("à libérer", 13.5, FontWeights.Normal, "SubText", new Thickness(10, 0, 0, 3));
            bigSub.VerticalAlignment = VerticalAlignment.Bottom;
            line.Children.Add(bigSub);
            left.Children.Add(line);
            status = Ui.Text("Mesure de ce qui peut être nettoyé…", 12.5, FontWeights.Normal, "FaintText", new Thickness(1, 3, 0, 0));
            status.TextTrimming = TextTrimming.CharacterEllipsis;
            left.Children.Add(status);
            head.Children.Add(left);

            var headStack = new StackPanel();
            headStack.Children.Add(head);
            bar = new ProgressBar { Height = 6, Margin = new Thickness(0, 12, 0, 0), Maximum = 1, Visibility = Visibility.Collapsed, BorderThickness = new Thickness(0), Background = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)) };
            bar.SetResourceReference(Control.ForegroundProperty, "AccentSolid");
            headStack.Children.Add(bar);
            var headCard = new Border { Child = headStack, Padding = new Thickness(20, 16, 20, 16), Margin = new Thickness(0, 0, 0, 12) };
            headCard.SetResourceReference(StyleProperty, "CardBox");
            Children.Add(headCard);

            // --- droits administrateur ---
            var adm = new DockPanel();
            var ab = new Button { Content = "Relancer en administrateur", VerticalAlignment = VerticalAlignment.Center };
            ab.SetResourceReference(StyleProperty, "Ghost");
            ab.Padding = new Thickness(12, 6, 12, 6);
            ab.Click += (s, e) => { if (relaunchAdmin != null) relaunchAdmin(); };
            DockPanel.SetDock(ab, Dock.Right);
            adm.Children.Add(ab);
            var ai = Ui.Icon("", 14); ai.Foreground = new SolidColorBrush(Modules.C("#FBBF24")); ai.Margin = new Thickness(0, 0, 10, 0); ai.VerticalAlignment = VerticalAlignment.Center;
            adm.Children.Add(ai);
            var at = new TextBlock { Text = "Mode normal : les fichiers de Windows (mises à jour, temporaires système, rapports de plantage) ne peuvent pas être nettoyés sans les droits administrateur.",
                FontSize = 12.5, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Modules.C("#E8DCC4")) };
            adm.Children.Add(at);
            adminBar = new Border { Child = adm, CornerRadius = new CornerRadius(11), Padding = new Thickness(14, 9, 14, 9), Margin = new Thickness(0, 0, 0, 12),
                Background = new SolidColorBrush(Color.FromArgb(0x1A, 0xF5, 0x9E, 0x0B)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xF5, 0x9E, 0x0B)),
                BorderThickness = new Thickness(1), Visibility = Visibility.Collapsed };
            SetRow(adminBar, 1);
            Children.Add(adminBar);

            // --- catégories ---
            var list = new StackPanel { Margin = new Thickness(6, 8, 6, 8) };
            bool first = true;
            foreach (var c in Cleaner.Categories())
            {
                var r = new Row { Cat = c };
                bool on = prefs.On.Contains(c.Id) || (c.DefaultOn && !prefs.Off.Contains(c.Id));
                var g = new Grid { Margin = new Thickness(10, 9, 14, 9) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
                var row = r;
                r.Check = Ui.Toggle("", on, v => { Remember(row.Cat.Id, v); UpdateTotals(); });
                r.Check.VerticalAlignment = VerticalAlignment.Center;
                r.Check.Margin = new Thickness(0, 0, 14, 0);
                g.Children.Add(r.Check);
                var tile = Ui.GlyphTile(c.Glyph, 34, 15, 10, c.Careful ? new[] { Modules.C("#64748B"), Modules.C("#475569"), Modules.C("#334155") } : null);
                tile.Effect = null;
                tile.Margin = new Thickness(0, 0, 14, 0);
                Grid.SetColumn(tile, 1);
                g.Children.Add(tile);
                var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
                var tl = new StackPanel { Orientation = Orientation.Horizontal };
                tl.Children.Add(Ui.Text(c.Title, 14, FontWeights.SemiBold, "Text", new Thickness(0)));
                if (c.Careful)
                {
                    var pill = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                        Background = new SolidColorBrush(Color.FromArgb(0x26, 0xF5, 0x9E, 0x0B)) };
                    pill.Child = new TextBlock { Text = "à savoir", FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Modules.C("#FCD34D")) };
                    tl.Children.Add(pill);
                }
                txt.Children.Add(tl);
                var d = Ui.Text(c.Desc, 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0));
                d.TextWrapping = TextWrapping.Wrap;
                txt.Children.Add(d);
                Grid.SetColumn(txt, 2);
                g.Children.Add(txt);
                var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
                r.Size = Ui.Text("…", 15, FontWeights.SemiBold, "Text", new Thickness(0), TextAlignment.Right);
                r.Status = Ui.Text("", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0), TextAlignment.Right);
                right.Children.Add(r.Size); right.Children.Add(r.Status);
                Grid.SetColumn(right, 3);
                g.Children.Add(right);

                UIElement item = g;
                if (!first)
                {
                    var b = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = g };
                    b.SetResourceReference(Border.BorderBrushProperty, "Line");
                    item = b;
                }
                first = false;
                list.Children.Add(item);
                rows.Add(r);
            }
            var foot = Ui.Text("Seuls des caches et des fichiers temporaires connus sont supprimés : jamais tes documents, photos, jeux ou sauvegardes. "
                + "Ce qui est en cours d'utilisation est laissé en place.", 11.5, FontWeights.Normal, "FaintText", new Thickness(16, 6, 16, 8));
            foot.TextWrapping = TextWrapping.Wrap;
            list.Children.Add(foot);
            var sv = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            var listCard = new Border { Child = sv, Padding = new Thickness(0) };
            listCard.SetResourceReference(StyleProperty, "CardBox");
            SetRow(listCard, 2);
            Children.Add(listCard);

            if (demo) FillDemo();
            UpdateTotals();
        }

        void Remember(string id, bool on)
        {
            prefs.On.Remove(id); prefs.Off.Remove(id);
            (on ? prefs.On : prefs.Off).Add(id);
            if (!demo) prefs.Save();
        }

        /// <summary>Page affichée : première mesure.</summary>
        public void Shown()
        {
            if (!measuredOnce && !demo) StartMeasure(false);
        }

        // =============================================================== mesure

        void StartMeasure(bool afterClean)
        {
            if (measuring || cleaning || demo) return;
            measuring = true; cancel = false; measuredOnce = true;
            SetButtons();
            if (!afterClean) { status.Tag = null; status.Text = "Mesure de ce qui peut être nettoyé…"; }
            foreach (var r in rows) { r.Size.Text = "…"; r.Status.Text = ""; r.Cat.Measured = false; }
            UpdateTotals();
            var list = rows.ToList();
            Task.Run(() =>
            {
                foreach (var r in list)
                {
                    if (cancel) break;
                    try { Cleaner.Measure(r.Cat, () => cancel); } catch { r.Cat.Measured = true; }
                    var row = r;
                    Dispatcher.BeginInvoke(new Action(() => { ShowRow(row); UpdateTotals(); }));
                }
            }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                measuring = false;
                SetButtons();
                UpdateTotals();
            })));
        }

        void ShowRow(Row r)
        {
            var c = r.Cat;
            r.Size.Text = c.Size > 0 ? Fmt.Size(c.Size) : "—";
            r.Size.Opacity = c.Size > 0 ? 1 : 0.5;
            if (c.RecycleBin) r.Status.Text = c.Files > 0 ? c.Files + " élément" + (c.Files > 1 ? "s" : "") : "vide";
            else if (c.Denied > 0 && !isAdmin) r.Status.Text = c.Size > 0 ? "en partie : admin requis" : "admin requis";
            else r.Status.Text = c.Files > 0 ? Fmt.Num(c.Files) + " fichier" + (c.Files > 1 ? "s" : "") : "rien à nettoyer";
        }

        void UpdateTotals()
        {
            long all = rows.Where(r => r.Cat.Measured).Sum(r => r.Cat.Size);
            long sel = rows.Where(r => r.Cat.Measured && r.Selected).Sum(r => r.Cat.Size);
            if (!cleaning)
            {
                bigText.Text = rows.Any(r => r.Cat.Measured) ? Fmt.Size(sel) : "…";
                bigSub.Text = "à libérer avec la sélection" + (all > sel ? "  ·  " + Fmt.Size(all) + " en tout" : "");
                if (!measuring && measuredOnce && status.Tag == null) status.Text = sel > 0 ? "Coche ce que tu veux nettoyer, puis clique sur « Nettoyer »." : "Rien à nettoyer dans la sélection.";
            }
            cleanText.Text = sel > 0 ? "Nettoyer  ·  " + Fmt.Size(sel) : "Nettoyer";
            adminBar.Visibility = !isAdmin && rows.Any(r => r.Cat.Measured && r.Cat.Denied > 0) ? Visibility.Visible : Visibility.Collapsed;
            SetButtons();
        }

        void SetButtons()
        {
            long sel = rows.Where(r => r.Cat.Measured && r.Selected).Sum(r => r.Cat.Size);
            cleanBtn.IsEnabled = !measuring && !cleaning && sel > 0;
            measureBtn.IsEnabled = !measuring && !cleaning;
            foreach (var r in rows) r.Check.IsEnabled = !cleaning;
        }

        // =============================================================== nettoyage

        void OnCleanClick()
        {
            var chosen = rows.Where(r => r.Selected && r.Cat.Measured && r.Cat.Size > 0).ToList();
            if (chosen.Count == 0 || demo) return;
            long total = chosen.Sum(r => r.Cat.Size);
            var msg = "Nettoyer " + Fmt.Size(total) + " ?\n\n" + string.Join("\n", chosen.Select(r => "•  " + r.Cat.Title + "  (" + Fmt.Size(r.Cat.Size) + ")"))
                + "\n\nCes fichiers sont supprimés définitivement (pas de passage par la Corbeille). Ce qui est en cours d'utilisation reste en place.";
            if (MessageBox.Show(Window.GetWindow(this), msg, "Espace disque", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            cleaning = true; cancel = false;
            status.Tag = null;
            SetButtons();
            bar.Visibility = Visibility.Visible; bar.Value = 0;
            var tb = Shell.Current.TaskbarItemInfo;
            if (tb != null) tb.ProgressState = System.Windows.Shell.TaskbarItemProgressState.Normal;
            long freedTotal = 0; int locked = 0, deleted = 0;
            Task.Run(() =>
            {
                long before = 0;
                foreach (var r in chosen)
                {
                    if (cancel) break;
                    var row = r;
                    Dispatcher.BeginInvoke(new Action(() => { status.Text = "Nettoyage : " + row.Cat.Title + "…"; }));
                    long baseFreed = before;
                    CleanResult res;
                    try
                    {
                        res = Cleaner.Clean(r.Cat, () => cancel, f => Dispatcher.BeginInvoke(new Action(() =>
                        {
                            double v = total > 0 ? Math.Min(1, (double)(baseFreed + f) / total) : 1;
                            bar.Value = v;
                            if (tb != null) tb.ProgressValue = v;
                            bigText.Text = Fmt.Size(baseFreed + f);
                            bigSub.Text = "libérés";
                        })));
                    }
                    catch { res = new CleanResult(); }
                    before += res.Freed;
                    freedTotal += res.Freed; locked += res.Locked; deleted += res.Deleted;
                }
            }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                cleaning = false;
                bar.Visibility = Visibility.Collapsed;
                if (tb != null) tb.ProgressState = System.Windows.Shell.TaskbarItemProgressState.None;
                var done = Fmt.Size(freedTotal) + " libérés" + (cancel ? " (arrêté)" : "")
                    + (locked > 0 ? "  ·  " + Fmt.Num(locked) + " fichier" + (locked > 1 ? "s" : "") + " en cours d'utilisation laissé" + (locked > 1 ? "s" : "") + " en place" : "");
                Shell.Current.Toast(Fmt.Size(freedTotal) + " libérés", "");
                status.Text = "Terminé : " + done + ".";
                status.Tag = "done";
                StartMeasure(true);
            })));
        }

        // =============================================================== rendus de vérification

        void FillDemo()
        {
            var fake = new Dictionary<string, long> { { "temp", 3200L << 20 }, { "browsers", 1450L << 20 }, { "apps", 870L << 20 }, { "thumbs", 210L << 20 },
                { "crash", 1900L << 20 }, { "wu", 4100L << 20 }, { "drivers", 1300L << 20 }, { "shaders", 2600L << 20 }, { "recycle", 760L << 20 } };
            foreach (var r in rows)
            {
                long v; fake.TryGetValue(r.Cat.Id, out v);
                r.Cat.Size = v; r.Cat.Files = (int)(v >> 16); r.Cat.Measured = true;
                if (r.Cat.Id == "wu" || r.Cat.Id == "crash") r.Cat.Denied = 2;
                ShowRow(r);
            }
            measuredOnce = true;
        }
    }
}
