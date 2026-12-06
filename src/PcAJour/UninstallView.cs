using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fmt = MyDashboard.DisqueApp.Fmt;

namespace MyDashboard.PcAJourApp
{
    /// <summary>L'écran « Désinstaller » de PC à Jour : programmes installés triés par taille, désinstallation par leur propre désinstalleur, puis ménage des restes.</summary>
    public class UninstallView : Grid
    {
        readonly bool demo;
        readonly StackPanel list = new StackPanel { Margin = new Thickness(0, 0, 10, 10) };
        readonly TextBlock bigText, subText;
        readonly TextBox search;
        readonly Button refreshBtn;
        readonly RadioButton sortSize, sortName, sortDate;
        readonly Border statusCard;
        readonly StackPanel statusBox = new StackPanel();
        List<ProgEntry> entries = new List<ProgEntry>();
        readonly Dictionary<ProgEntry, TextBlock> sizeTexts = new Dictionary<ProgEntry, TextBlock>();
        readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        bool loaded, loading, waiting, stopWait;
        int generation;

        /// <summary>Une désinstallation est suivie (MyDashboard prévient avant de fermer).</summary>
        public bool Busy { get { return waiting; } }

        public UninstallView(bool demo)
        {
            this.demo = demo;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());

            // ---------- résumé + recherche + tri
            var sum = new StackPanel();
            var top = new DockPanel();
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(btns, Dock.Right);
            refreshBtn = Ui.Button("Ghost", Ui.IconLabel("\uE72C", "Actualiser"), () => Load());
            btns.Children.Add(refreshBtn);
            top.Children.Add(btns);
            var left = new StackPanel();
            bigText = Ui.Text("…", 20, FontWeights.Bold, "Text", new Thickness(0));
            subText = Ui.Text("", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 3, 0, 0));
            subText.TextWrapping = TextWrapping.Wrap;
            left.Children.Add(bigText); left.Children.Add(subText);
            top.Children.Add(left);
            sum.Children.Add(top);

            var tools = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            var sorts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(sorts, Dock.Right);
            sorts.Children.Add(Ui.Text("Trier par", 12, FontWeights.Normal, "FaintText", new Thickness(14, 0, 8, 0)));
            ((TextBlock)sorts.Children[0]).VerticalAlignment = VerticalAlignment.Center;
            sortSize = SortRadio("Taille", true); sortName = SortRadio("Nom", false); sortDate = SortRadio("Date", false);
            sorts.Children.Add(sortSize); sorts.Children.Add(sortName); sorts.Children.Add(sortDate);
            tools.Children.Add(sorts);
            search = new TextBox { Tag = "Chercher un programme ou un éditeur…", Height = 34 };
            search.SetResourceReference(StyleProperty, "Field");
            search.TextChanged += (s, e) => Render();
            tools.Children.Add(search);
            sum.Children.Add(tools);

            var note = Ui.Text("Chaque programme est retiré par son propre désinstalleur, comme depuis les Paramètres de Windows. Ensuite, je regarde ce qu'il a laissé (dossiers de réglages, d'installation) et tu choisis quoi mettre à la Corbeille.",
                12, FontWeights.Normal, "FaintText", new Thickness(0, 10, 0, 0));
            note.TextWrapping = TextWrapping.Wrap;
            sum.Children.Add(note);
            var card = Ui.Card(sum, new Thickness(20, 16, 20, 14));
            card.Margin = new Thickness(0, 0, 0, 6);
            Children.Add(card);

            // ---------- désinstallation en cours / restes
            statusCard = Ui.Card(statusBox, new Thickness(20, 14, 20, 14));
            statusCard.Margin = new Thickness(0, 4, 0, 6);
            statusCard.Visibility = Visibility.Collapsed;
            SetRow(statusCard, 1);
            Children.Add(statusCard);

            var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, -10, 0) };
            SetRow(scroll, 2);
            Children.Add(scroll);
        }

        RadioButton SortRadio(string text, bool on)
        {
            var rb = new RadioButton { GroupName = "unsort", Content = text, IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
            rb.SetResourceReference(StyleProperty, "Seg");
            rb.Checked += (s, e) => { if (loaded) Render(); };
            return rb;
        }

        public void Shown() { if (!loaded) Load(); }

        void Load()
        {
            if (loading) return;
            loaded = true;
            int gen = ++generation;
            if (demo) { entries = Demo(); Render(); return; }
            loading = true;
            bigText.Text = "Lecture des programmes…"; subText.Text = ""; refreshBtn.IsEnabled = false;
            Task.Run(() => Programs.List()).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                loading = false; refreshBtn.IsEnabled = true;
                entries = t.IsFaulted ? new List<ProgEntry>() : t.Result;
                Render();
                if (t.IsFaulted) subText.Text = "Lecture impossible : " + t.Exception.GetBaseException().Message;
                else MeasureSizes(gen);
            })));
        }

        /// <summary>Les programmes qui n'annoncent pas leur taille : on mesure leur dossier, en fond.</summary>
        void MeasureSizes(int gen)
        {
            var snapshot = entries.ToList();
            Task.Run(() => Programs.MeasureMissing(snapshot, () => gen != generation, p => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (gen != generation) return;
                TextBlock tb;
                if (sizeTexts.TryGetValue(p, out tb)) tb.Text = SizeLabel(p);
                Summary();
            }))));
        }

        // =============================================================== affichage

        void Summary()
        {
            long total = entries.Where(e => e.Size > 0).Sum(e => e.Size);
            bigText.Text = entries.Count + " programme" + (entries.Count > 1 ? "s installés" : " installé");
            var parts = new List<string>();
            if (total > 0) parts.Add("≈ " + Fmt.Size(total) + " au total");
            int store = entries.Count(e => e.Store);
            if (store > 0) parts.Add(store + " appli" + (store > 1 ? "s" : "") + " du Store");
            int machine = entries.Count(e => e.Machine);
            if (machine > 0) parts.Add(machine + " pour tous les comptes (Windows demandera ton accord)");
            subText.Text = string.Join("  ·  ", parts);
        }

        void Render()
        {
            list.Children.Clear();
            sizeTexts.Clear();
            Summary();
            var q = (search.Text ?? "").Trim();
            IEnumerable<ProgEntry> rows = entries;
            if (q.Length > 0) rows = rows.Where(e => Has(e.Name, q) || Has(e.Publisher, q));
            if (sortName.IsChecked == true) rows = rows.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase);
            else if (sortDate.IsChecked == true) rows = rows.OrderByDescending(e => e.Installed ?? DateTime.MinValue).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase);
            else rows = rows.OrderByDescending(e => e.Size).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase);
            var shown = rows.ToList();
            if (shown.Count == 0)
            {
                list.Children.Add(Ui.Text(entries.Count == 0 ? "" : "Aucun programme ne correspond à « " + q + " ».", 13, FontWeights.Normal, "SubText", new Thickness(4, 18, 0, 0)));
                return;
            }
            var inner = new StackPanel();
            for (int i = 0; i < shown.Count; i++) inner.Children.Add(Row(shown[i], i > 0));
            var c = Ui.Card(inner, new Thickness(0));
            c.Margin = new Thickness(0, 10, 0, 0);
            list.Children.Add(c);
        }

        static bool Has(string s, string q) { return s != null && s.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0; }

        static string SizeLabel(ProgEntry e)
        {
            if (e.Size <= 0) return "—";
            return (e.SizeMeasured ? "≈ " : "") + Fmt.Size(e.Size);
        }

        UIElement Row(ProgEntry e, bool separator)
        {
            var g = new Grid { Margin = new Thickness(16, 9, 16, 9) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = IconOf(e);
            FrameworkElement ic;
            if (icon != null) ic = new Image { Source = icon, Width = 30, Height = 30, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            else { var t = Ui.GlyphTile(e.Store ? "\uE719" : "\uE7B8", 32, 15, 9); t.Effect = null; t.HorizontalAlignment = HorizontalAlignment.Left; ic = t; }
            g.Children.Add(ic);

            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            var tl = new StackPanel { Orientation = Orientation.Horizontal };
            var name = Ui.Text(e.Name, 14, FontWeights.SemiBold, "Text", new Thickness(0)); name.TextTrimming = TextTrimming.CharacterEllipsis; name.MaxWidth = 460;
            name.ToolTip = e.Name;
            tl.Children.Add(name);
            if (e.Machine && !e.Store)
            {
                var sh = new TextBlock { Text = "\uEA18", FontFamily = (FontFamily)Application.Current.FindResource("Glyph"), FontSize = 11, Margin = new Thickness(8, 2, 0, 0), Foreground = (Brush)Application.Current.FindResource("FaintText"),
                    ToolTip = "Installé pour tous les comptes du PC : Windows demandera ton accord pour le désinstaller" };
                tl.Children.Add(sh);
            }
            mid.Children.Add(tl);
            var who = new List<string>();
            if (!string.IsNullOrEmpty(e.Publisher)) who.Add(e.Publisher);
            if (!string.IsNullOrEmpty(e.Version)) who.Add("version " + e.Version);
            who.Add(e.Kind);
            if (e.Installed.HasValue) who.Add("installé le " + e.Installed.Value.ToString("d MMM yyyy", new System.Globalization.CultureInfo("fr-FR")));
            var meta = Ui.Text(string.Join("  ·  ", who), 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0)); meta.TextTrimming = TextTrimming.CharacterEllipsis;
            if (!string.IsNullOrEmpty(e.InstallLocation)) meta.ToolTip = e.InstallLocation;
            mid.Children.Add(meta);
            Grid.SetColumn(mid, 1);
            g.Children.Add(mid);

            var size = Ui.Text(SizeLabel(e), 13, FontWeights.SemiBold, e.Size > 0 ? "SubText" : "FaintText", new Thickness(0, 0, 14, 0), TextAlignment.Right);
            size.VerticalAlignment = VerticalAlignment.Center;
            if (e.SizeMeasured) size.ToolTip = "Taille de son dossier (le programme ne l'annonce pas)";
            sizeTexts[e] = size;
            Grid.SetColumn(size, 2);
            g.Children.Add(size);

            var btn = Ui.Button("Ghost", Ui.IconLabel("\uE74D", "Désinstaller"), () => Uninstall(e));
            btn.VerticalAlignment = VerticalAlignment.Center;
            btn.IsEnabled = !waiting;
            Grid.SetColumn(btn, 3);
            g.Children.Add(btn);

            if (!separator) return g;
            var b = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = g };
            b.SetResourceReference(Border.BorderBrushProperty, "Line");
            return b;
        }

        ImageSource IconOf(ProgEntry e)
        {
            if (demo || e.Store || string.IsNullOrEmpty(e.IconPath)) return null;
            var path = e.IconPath.Trim().Trim('"');
            int comma = path.LastIndexOf(',');
            if (comma > 2) path = path.Substring(0, comma).Trim().Trim('"');
            path = Environment.ExpandEnvironmentVariables(path);
            ImageSource s;
            if (icons.TryGetValue(path, out s)) return s;
            s = null;
            try
            {
                if (File.Exists(path))
                    using (var ico = System.Drawing.Icon.ExtractAssociatedIcon(path))
                    {
                        s = Imaging.CreateBitmapSourceFromHIcon(ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        s.Freeze();
                    }
            }
            catch { s = null; }
            icons[path] = s;
            return s;
        }

        // =============================================================== désinstaller

        async void Uninstall(ProgEntry e)
        {
            if (waiting) return;
            var msg = "Désinstaller « " + e.Name + " » ?\n\nSon propre désinstalleur va s'ouvrir : suis ses étapes jusqu'au bout."
                + (e.Machine && !e.Store ? "\n\nIl est installé pour tous les comptes : Windows va demander ton accord." : "")
                + (e.Store ? "\n\nC'est une appli du Store : elle part directement, sans fenêtre." : "");
            if (MessageBox.Show(Window.GetWindow(this), msg, "PC à Jour", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (demo) { ShowWaiting(e); return; }
            try { Programs.StartUninstall(e); }
            catch (Win32Exception ex)
            {
                MessageBox.Show(Window.GetWindow(this), ex.NativeErrorCode == 1223 ? "Accord de Windows refusé : rien n'a été désinstallé." : "Le désinstalleur n'a pas pu se lancer :\n" + ex.Message, "PC à Jour", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            catch (Exception ex)
            {
                MessageBox.Show(Window.GetWindow(this), "Le désinstalleur n'a pas pu se lancer :\n" + ex.Message, "PC à Jour", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            waiting = true; stopWait = false;
            ShowWaiting(e);
            Render();
            var started = DateTime.Now;
            bool gone = false;
            while (!stopWait && (DateTime.Now - started).TotalMinutes < 15)
            {
                await Task.Delay(e.Store ? 2500 : 1500);
                if (stopWait) break;
                bool still = await Task.Run(() => Programs.StillInstalled(e));
                if (!still) { gone = true; break; }
            }
            waiting = false;
            if (!gone)
            {
                HideStatus();
                Render();
                if (!stopWait) Shell.Current.Toast("« " + e.Name + " » est toujours installé", "\uE946");
                return;
            }

            entries.Remove(e);
            Render();
            Shell.Current.Toast("« " + e.Name + " » est désinstallé", "\uE74D");
            var others = entries.ToList();
            ShowSearching(e);
            var left = await Task.Run(() => Programs.Leftovers(e, others));
            if (left.Count == 0) { HideStatus(); return; }
            ShowLeftovers(e, left);
        }

        void HideStatus() { statusBox.Children.Clear(); statusCard.Visibility = Visibility.Collapsed; }

        void StatusHead(string glyph, string title, string text)
        {
            statusBox.Children.Clear();
            statusCard.Visibility = Visibility.Visible;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Ui.Icon(glyph, 16, "Accent"); ic.Margin = new Thickness(0, 2, 10, 0); ic.VerticalAlignment = VerticalAlignment.Top;
            row.Children.Add(ic);
            var col = new StackPanel();
            col.Children.Add(Ui.Text(title, 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            var t = Ui.Text(text, 12.5, FontWeights.Normal, "SubText", new Thickness(0, 3, 0, 0)); t.TextWrapping = TextWrapping.Wrap; t.MaxWidth = 760;
            col.Children.Add(t);
            row.Children.Add(col);
            statusBox.Children.Add(row);
        }

        void ShowWaiting(ProgEntry e)
        {
            StatusHead("\uE916", "Désinstallation de « " + e.Name + " » en cours",
                e.Store ? "Windows retire l'appli, ça prend quelques secondes."
                        : "Termine-la dans la fenêtre de son désinstalleur. Dès qu'il aura disparu de la liste, je regarde ce qu'il a laissé.");
            var stop = Ui.Button("Ghost", Ui.IconLabel("\uE711", "Arrêter d'attendre"), () => { stopWait = true; if (demo) HideStatus(); });
            stop.HorizontalAlignment = HorizontalAlignment.Left;
            stop.Margin = new Thickness(26, 12, 0, 0);
            statusBox.Children.Add(stop);
        }

        void ShowSearching(ProgEntry e)
        {
            StatusHead("\uE721", "« " + e.Name + " » est désinstallé", "Je cherche ce qu'il a laissé…");
        }

        void ShowLeftovers(ProgEntry e, List<Leftover> left)
        {
            long total = left.Sum(l => l.Size);
            StatusHead("\uE74D", "« " + e.Name + " » est désinstallé : il reste " + left.Count + " dossier" + (left.Count > 1 ? "s" : "") + (total > 0 ? " (" + Fmt.Size(total) + ")" : ""),
                "Ses réglages et fichiers oubliés. Décoche ce que tu veux garder (par exemple des sauvegardes de jeu) ; le reste part à la Corbeille, tu peux l'en ressortir.");
            var checks = new List<KeyValuePair<CheckBox, Leftover>>();
            var box = new StackPanel { Margin = new Thickness(26, 10, 0, 0) };
            foreach (var l in left)
            {
                var line = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                var sz = Ui.Text(l.Size > 0 ? Fmt.Size(l.Size) : "vide", 12, FontWeights.SemiBold, "SubText", new Thickness(12, 0, 0, 0));
                sz.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(sz, Dock.Right);
                line.Children.Add(sz);
                var lbl = new StackPanel();
                var p = Ui.Text(l.Path, 12.5, FontWeights.Normal, "Text", new Thickness(0)); p.TextTrimming = TextTrimming.CharacterEllipsis; p.ToolTip = l.Path;
                lbl.Children.Add(p);
                lbl.Children.Add(Ui.Text(l.Why, 11, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)));
                var cb = new CheckBox { Content = lbl, IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
                cb.SetResourceReference(StyleProperty, "RowCheck");
                line.Children.Add(cb);
                box.Children.Add(line);
                checks.Add(new KeyValuePair<CheckBox, Leftover>(cb, l));
            }
            statusBox.Children.Add(box);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(26, 12, 0, 0) };
            var trash = Ui.Button("Primary", Ui.IconLabel("\uE74D", "Mettre à la Corbeille"), () => TrashLeftovers(checks.Where(c => c.Key.IsChecked == true).Select(c => c.Value).ToList()));
            btns.Children.Add(trash);
            var keep = Ui.Button("Ghost", Ui.IconLabel("\uE711", "Tout garder"), HideStatus);
            keep.Margin = new Thickness(10, 0, 0, 0);
            btns.Children.Add(keep);
            if (checks.Count > 1)
            {
                var tg = Ui.Button("Link", Ui.IconLabel("", "Tout décocher"), null);
                tg.Margin = new Thickness(16, 0, 0, 0); tg.VerticalAlignment = VerticalAlignment.Center;
                Action sync = () =>
                {
                    bool all = checks.All(c => c.Key.IsChecked == true);
                    tg.Content = Ui.IconLabel(all ? "" : "", all ? "Tout décocher" : "Tout cocher");
                    trash.IsEnabled = checks.Any(c => c.Key.IsChecked == true);
                };
                tg.Click += (s2, e2) => { bool all = checks.All(c => c.Key.IsChecked == true); foreach (var c in checks) c.Key.IsChecked = !all; };
                foreach (var c in checks) { c.Key.Checked += (s2, e2) => sync(); c.Key.Unchecked += (s2, e2) => sync(); }
                btns.Children.Add(tg);
            }
            statusBox.Children.Add(btns);
        }

        void TrashLeftovers(List<Leftover> what)
        {
            if (what.Count == 0) { HideStatus(); return; }
            if (demo) { HideStatus(); return; }
            var failed = new List<Leftover>();
            int ok = 0;
            foreach (var l in what)
            {
                try { Programs.Trash(l.Path); ok++; }
                catch { if (Directory.Exists(l.Path)) failed.Add(l); else ok++; }
            }
            HideStatus();
            if (ok > 0) Shell.Current.Toast(ok + " dossier" + (ok > 1 ? "s mis" : " mis") + " à la Corbeille", "\uE74D");
            if (failed.Count > 0)
            {
                var r = MessageBox.Show(Window.GetWindow(this), "Pas pu mettre à la Corbeille (fichier ouvert, ou dossier protégé qui demande les droits administrateur) :\n\n"
                    + string.Join("\n", failed.Select(f => "•  " + f.Path)) + "\n\nOuvrir " + (failed.Count > 1 ? "ces dossiers" : "ce dossier") + " pour le faire toi-même ?",
                    "PC à Jour", MessageBoxButton.YesNo, MessageBoxImage.Information);
                if (r == MessageBoxResult.Yes) foreach (var f in failed) try { Process.Start("explorer.exe", "\"" + f.Path + "\""); } catch { }
            }
        }

        // =============================================================== rendus de vérification

        /// <summary>1 = désinstallation en cours, 2 = restes trouvés.</summary>
        public void DemoState(int s)
        {
            if (!loaded) Load();
            if (s == 1) ShowWaiting(entries[1]);
            if (s == 2) ShowLeftovers(entries[1], new List<Leftover>
            {
                new Leftover { Path = @"C:\Users\Moi\AppData\Roaming\Epic Games", Size = 412L << 20, Why = "Réglages / données à son nom" },
                new Leftover { Path = @"C:\Users\Moi\AppData\Local\Epic Games", Size = 1288L << 20, Why = "Réglages / données à son nom" },
                new Leftover { Path = @"C:\ProgramData\Epic Games", Size = 23L << 20, Why = "Réglages / données à son nom" },
            });
        }

        static List<ProgEntry> Demo()
        {
            Func<string, string, string, long, bool, bool, int, ProgEntry> mk = (n, pub, v, mo, machine, store, days) =>
                new ProgEntry { Name = n, Publisher = pub, Version = v, Size = mo << 20, Machine = machine, Store = store, Installed = DateTime.Today.AddDays(-days) };
            var l = new List<ProgEntry>
            {
                mk("Call of Duty HQ", "Activision", "1.0", 148000, true, false, 40),
                mk("Epic Games Launcher", "Epic Games, Inc.", "1.3.93", 1200, true, false, 300),
                mk("Microsoft Office Famille et Petite Entreprise 2021", "Microsoft Corporation", "16.0", 3900, true, false, 700),
                mk("Discord", "Discord Inc.", "1.0.9172", 410, false, false, 12),
                mk("Spotify", "Spotify AB", "1.2.50", 380, false, true, 90),
                mk("NVIDIA App", "NVIDIA Corporation", "11.0.1", 690, true, false, 25),
                mk("7-Zip 24.08 (x64)", "Igor Pavlov", "24.08", 6, true, false, 400),
                mk("WinRAR 7.01 (64-bit)", "win.rar GmbH", "7.01", 9, true, false, 220),
                mk("Steam", "Valve Corporation", "2.10.91.91", 820, true, false, 900),
                mk("TikTok", "TikTok Pte. Ltd.", "1.0", 210, false, true, 3),
            };
            l[3].SizeMeasured = true;
            return l;
        }
    }
}
