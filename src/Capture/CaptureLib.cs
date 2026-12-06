using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MyDashboard.CaptureApp
{
    /// <summary>Onglet « Mes vidéos » : recherche, filtres, favoris, renommer, partager, ménage automatique.</summary>
    public partial class CapturePage
    {
        string libSearch = "", libFilter = "all", libGame;
        int libShown = 30;
        bool measuring;
        StackPanel libList;
        TextBlock libCount;
        readonly Dictionary<string, Action> renamers = new Dictionary<string, Action>();

        void BuildLib()
        {
            if (editing) { ShowEditor(); return; }
            libView.Children.Clear();
            var s = CapSettings.Get();
            var all = demo ? dItems : Library.List(int.MaxValue);

            // ---- en-tête : recherche + dossier
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var op = Ui.Button("Ghost", Ui.IconLabel("", "Ouvrir le dossier"), () => { Directory.CreateDirectory(s.VideoFolder); Library.Open(s.VideoFolder); }); op.IsEnabled = !still;
            op.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(op, Dock.Right); head.Children.Add(op);
            var search = new TextBox { Text = libSearch, Tag = "Rechercher un nom ou un jeu…", Width = 380, HorizontalAlignment = HorizontalAlignment.Left };
            search.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            search.TextChanged += (o, e) => { libSearch = search.Text; libShown = 30; FillLib(all); };
            head.Children.Add(search);
            libView.Children.Add(head);

            // ---- filtres
            var fl = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) };
            int nClips = all.Count(x => x.Clip), nFav = all.Count(x => x.Fav);
            fl.Children.Add(Chips("lib-kind", new[]
            {
                new[] { "all", "Tout (" + all.Count + ")" }, new[] { "clips", "Clips (" + nClips + ")" },
                new[] { "videos", "Vidéos (" + (all.Count - nClips) + ")" }, new[] { "fav", "Favoris (" + nFav + ")" },
            }, libFilter, v => { libFilter = v; libShown = 30; FillLib(all); }));
            var sortBox = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 0, 0, 0) };
            sortBox.Children.Add(Ui.Text("Trier :", 12, FontWeights.Normal, "FaintText", new Thickness(0, 7, 8, 0)));
            sortBox.Children.Add(Chips("lib-sort", new[] { new[] { "recent", "Récentes" }, new[] { "long", "Longues" }, new[] { "big", "Lourdes" } }, s.LibSort ?? "recent",
                v => { s.LibSort = v; s.Save(); FillLib(all); }));
            fl.Children.Add(sortBox);
            libView.Children.Add(fl);
            var games = all.Where(x => x.Game != null).GroupBy(x => x.Game, StringComparer.OrdinalIgnoreCase)
                           .OrderByDescending(g => g.Count()).Select(g => new[] { g.Key, g.Key + " (" + g.Count() + ")" }).ToList();
            if (libGame != null && !games.Any(g => string.Equals(g[0], libGame, StringComparison.OrdinalIgnoreCase))) libGame = null;
            if (games.Count > 0)
            {
                var gl = new List<string[]> { new[] { "", "Tous les jeux" } };
                gl.AddRange(games);
                libView.Children.Add(Chips("lib-game", gl.ToArray(), libGame ?? "", v => { libGame = v.Length == 0 ? null : v; libShown = 30; FillLib(all); }));
            }

            libCount = Ui.Text("", 12, FontWeights.Normal, "FaintText", new Thickness(2, 6, 0, 10));
            libView.Children.Add(libCount);
            libList = new StackPanel();
            libView.Children.Add(libList);
            FillLib(all);

            libView.Children.Add(new Border { Height = 8 });
            libView.Children.Add(CleanBlock(s, all));
        }

        List<Library.Item> Filtered(List<Library.Item> all)
        {
            var s = CapSettings.Get();
            IEnumerable<Library.Item> q = all;
            if (libFilter == "clips") q = q.Where(x => x.Clip);
            else if (libFilter == "videos") q = q.Where(x => !x.Clip);
            else if (libFilter == "fav") q = q.Where(x => x.Fav);
            if (libGame != null) q = q.Where(x => string.Equals(x.Game, libGame, StringComparison.OrdinalIgnoreCase));
            var words = (libSearch ?? "").Trim().ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 0)
                q = q.Where(x => { var hay = (Path.GetFileNameWithoutExtension(x.Path) + " " + x.Game).ToLowerInvariant(); return words.All(w => hay.Contains(w)); });
            if (s.LibSort == "long") q = q.OrderByDescending(x => x.Duration).ThenByDescending(x => x.When);
            else if (s.LibSort == "big") q = q.OrderByDescending(x => x.Size);
            else q = q.OrderByDescending(x => x.When);
            return q.ToList();
        }

        void FillLib(List<Library.Item> all)
        {
            if (libList == null) return;
            libList.Children.Clear();
            renamers.Clear();
            var s = CapSettings.Get();
            var items = Filtered(all);
            libCount.Text = all.Count == 0 ? "" :
                (items.Count == all.Count ? "" : items.Count + " sur ") + all.Count + " vidéo" + (all.Count > 1 ? "s" : "") + "  ·  " + Library.Size(all.Sum(x => x.Size)) + " en tout";
            if (all.Count == 0)
            {
                libList.Children.Add(Small("Les clips (" + Capturer.HotName(s.HotClip, true) + ") et les vidéos de l'écran apparaîtront ici. Elles sont rangées dans " + s.VideoFolder + "."));
                return;
            }
            if (items.Count == 0) { libList.Children.Add(Small("Rien ne correspond.")); return; }
            foreach (var it in items.Take(libShown)) libList.Children.Add(VideoRow(it, all));
            if (items.Count > libShown)
            {
                var more = Ui.Button("Ghost", "Afficher " + Math.Min(30, items.Count - libShown) + " de plus (" + (items.Count - libShown) + " restantes)", () => { libShown += 30; FillLib(all); });
                more.HorizontalAlignment = HorizontalAlignment.Left;
                libList.Children.Add(more);
            }
            // durées manquantes (tri « Longues », badges) : mesurées une fois puis gardées
            if (!demo && !measuring && all.Any(x => x.Duration <= 0))
            {
                measuring = true;
                Task.Run(() => Library.MeasureDurations(all)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    measuring = false;
                    if (!t.IsFaulted && t.Result && tab == 1) FillLib(all);
                })));
            }
        }

        static readonly CultureInfo FrC = CultureInfo.GetCultureInfo("fr-FR");

        UIElement VideoRow(Library.Item it, List<Library.Item> all)
        {
            var dp = new DockPanel();
            var thumb = new Border { Width = 208, Height = 117, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 16, 0), ClipToBounds = true, Cursor = Cursors.Hand,
                Background = new LinearGradientBrush(Modules.C("#1E293B"), Modules.C("#3B1D2E"), 30), ToolTip = "Voir la vidéo" };
            thumb.MouseLeftButtonUp += (o, e) => { if (!still) Library.Open(it.Path); };
            var tg = new Grid();
            tg.Children.Add(Badge(it.Clip ? "CLIP" : "VIDÉO", HorizontalAlignment.Left));
            if (it.Duration > 0) tg.Children.Add(Badge(ColisApp.Video.Clock(it.Duration), HorizontalAlignment.Right));
            thumb.Child = tg;
            if (!demo)
            {
                var path = it.Path;
                Task.Run(() => { var bmp = Library.Thumb(path, 416); if (bmp != null) bmp.Freeze(); return bmp; })
                    .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => { if (t.Result != null) thumb.Background = new ImageBrush(t.Result) { Stretch = Stretch.UniformToFill }; })));
            }
            DockPanel.SetDock(thumb, Dock.Left); dp.Children.Add(thumb);

            // actions
            var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            var play = Ui.Button("Ghost", Ui.IconLabel("", "Voir"), () => Library.Open(it.Path));
            var cut = Ui.Button("Ghost", Ui.IconLabel("", "Monter"), () => OpenEditor(it.Path)); cut.ToolTip = "Couper, assembler, faire un GIF";
            Button share = null;
            share = Ui.Button("Ghost", Ui.IconLabel("", "Partager"), () => ShareMenu(share, it));
            Button more = null;
            more = Ui.Button("Ghost", Ui.IconLabel("", ""), () => MoreMenu(more, it)); more.ToolTip = "Plus";
            foreach (var bt in new[] { play, cut, share, more }) { bt.Margin = new Thickness(0, 0, 6, 0); bt.IsEnabled = !still; acts.Children.Add(bt); }
            DockPanel.SetDock(acts, Dock.Right); dp.Children.Add(acts);

            // texte
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var titleRow = new DockPanel();
            var star = Ui.Button("IconBtn", Ui.Icon(it.Fav ? "" : "", 15), () =>
            {
                var e = LibIndex.Get(it.Path); e.Fav = !it.Fav; LibIndex.Save(); it.Fav = e.Fav; BuildLib();
            });
            star.ToolTip = it.Fav ? "Retirer des favoris" : "Favori (jamais effacé par le ménage)";
            if (it.Fav) star.Foreground = new SolidColorBrush(Modules.C("#FBBF24"));
            star.IsEnabled = !still; star.Margin = new Thickness(-6, -4, 2, 0);
            DockPanel.SetDock(star, Dock.Left); titleRow.Children.Add(star);
            var nm = Ui.Text(Path.GetFileNameWithoutExtension(it.Path), 14, FontWeights.SemiBold, "Text", new Thickness(0, 2, 0, 0)); nm.TextTrimming = TextTrimming.CharacterEllipsis;
            nm.ToolTip = "Double-clic pour renommer";
            titleRow.Children.Add(nm);
            tx.Children.Add(titleRow);
            nm.MouseLeftButtonDown += (o, e) => { if (e.ClickCount == 2 && !still) StartRename(titleRow, nm, it); };
            renamers[it.Path] = () => StartRename(titleRow, nm, it);

            var parts = new List<string>();
            if (it.Game != null) parts.Add(it.Game);
            parts.Add(it.When.ToString("dddd d MMMM à HH:mm", FrC));
            parts.Add(Library.Size(it.Size));
            tx.Children.Add(Ui.Text(string.Join("  ·  ", parts), 12, FontWeights.Normal, "SubText", new Thickness(0, 3, 0, 0)));

            // partage en cours ou terminé
            var status = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            tx.Children.Add(status);
            var job = demo ? DemoJob(it) : ShareJob.Last(it.Path);
            if (job != null)
            {
                Action draw = () => DrawJob(status, job);
                job.OnUpdate = draw;
                draw();
            }
            dp.Children.Add(tx);
            var card = Ui.Card(dp, new Thickness(12, 12, 16, 12)); card.Margin = new Thickness(0, 0, 0, 8);
            return card;
        }

        static Border Badge(string text, HorizontalAlignment h)
        {
            return new Border
            {
                CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 1, 6, 2), Margin = new Thickness(6), HorizontalAlignment = h, VerticalAlignment = VerticalAlignment.Bottom,
                Background = new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)), Child = new TextBlock { Text = text, FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = Brushes.White }
            };
        }

        void DrawJob(StackPanel host, ShareJob job)
        {
            host.Children.Clear();
            var row = new DockPanel();
            if (!job.Done)
            {
                var stop = Ui.Button("Link", "Annuler", () => job.Cancel()); stop.Margin = new Thickness(10, 0, 0, 0);
                DockPanel.SetDock(stop, Dock.Right); row.Children.Add(stop);
            }
            else
            {
                var x = Ui.Button("IconBtn", Ui.Icon("", 10), () => { ShareJob.Jobs.Remove(job.Path); host.Children.Clear(); }); x.ToolTip = "Masquer"; x.Width = 22; x.Height = 22;
                DockPanel.SetDock(x, Dock.Right); row.Children.Add(x);
            }
            var t = Ui.Text(job.Text ?? "", 12, FontWeights.Normal, job.Failed ? "SubText" : "Text", new Thickness(0, 2, 0, 0)); t.TextTrimming = TextTrimming.CharacterEllipsis;
            if (job.Done && !job.Failed) t.Foreground = new SolidColorBrush(Modules.C("#34D399"));
            if (job.Failed) t.Foreground = new SolidColorBrush(Modules.C("#FBBF24"));
            t.ToolTip = job.Text;
            row.Children.Add(t);
            host.Children.Add(row);
            if (!job.Done && job.Progress >= 0)
                host.Children.Add(new ProgressBar { Height = 4, Maximum = 1, Value = job.Progress, Margin = new Thickness(0, 6, 0, 0), BorderThickness = new Thickness(0), Background = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)) });
        }

        // ---- renommer

        void StartRename(DockPanel row, TextBlock nm, Library.Item it)
        {
            var box = new TextBox { Text = Path.GetFileNameWithoutExtension(it.Path), Height = 30 };
            box.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            box.Height = 30;
            row.Children.Remove(nm); row.Children.Add(box);
            box.Focus(); box.SelectAll();
            bool done = false;
            Action<bool> finish = ok =>
            {
                if (done) return; done = true;
                if (ok) Rename(it, box.Text);
                BuildLib();
            };
            box.KeyDown += (o, e) => { if (e.Key == Key.Enter) { e.Handled = true; finish(true); } else if (e.Key == Key.Escape) { e.Handled = true; finish(false); } };
            box.LostKeyboardFocus += (o, e) => finish(true);
        }

        void Rename(Library.Item it, string name)
        {
            name = Session.Clean(name ?? "");
            if (name == null || name == Path.GetFileNameWithoutExtension(it.Path)) return;
            if (ShareJob.Running(it.Path) != null) { Shell.Current.Toast("Attends la fin du partage pour renommer", ""); return; }
            var to = Path.Combine(Path.GetDirectoryName(it.Path), name + Path.GetExtension(it.Path));
            if (File.Exists(to)) { Shell.Current.Toast("Ce nom est déjà pris", ""); return; }
            try
            {
                LibIndex.Get(it.Path);          // garde le jeu lu dans l'ancien nom
                File.Move(it.Path, to);
                LibIndex.Move(it.Path, to);
            }
            catch (Exception ex) { Shell.Current.Toast("Renommage impossible : " + ex.Message, ""); }
        }

        // ---- menus

        void ShareMenu(FrameworkElement anchor, Library.Item it)
        {
            var menu = new ContextMenu { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            Action<string, bool, Action> add = (h, on, a) => { var mi = new MenuItem { Header = h, IsEnabled = on }; mi.Click += (o, e) => a(); menu.Items.Add(mi); };
            bool busy = ShareJob.Running(it.Path) != null;
            add("Copier le fichier (" + Library.Size(it.Size) + ")  ·  à coller avec Ctrl+V", true, () =>
            {
                if (ShareJob.CopyFile(it.Path)) Shell.Current.Toast("Vidéo copiée : colle-la avec Ctrl+V", "");
            });
            menu.Items.Add(new Separator());
            var names = new[] { "Discord", "Discord Nitro Basic", "Discord Nitro" };
            for (int i = 0; i < ShareJob.DiscordMb.Length; i++)
            {
                long mb = ShareJob.DiscordMb[i];
                if (it.Size <= mb * 1000 * 1000 * 0.98) continue;
                bool ready = ShareJob.Reduced(it.Path, mb) != null;
                add((ready ? "Copier la version " : "Réduire sous ") + mb + " Mo et copier  ·  " + names[i], !busy, () => { ShareJob.Reduce(it.Path, mb); FillAgain(); });
            }
            if (it.Size <= 10L * 1000 * 1000) add("Assez petite pour Discord : copie simplement le fichier", false, () => { });
            menu.Items.Add(new Separator());
            foreach (var sv in ColisApp.Uploader.Services)
            {
                var svc = sv;
                bool fits = svc.MaxBytes == 0 || it.Size <= svc.MaxBytes;
                string what = svc.Id == "gofile" ? "sans limite de taille" : svc.Id == "litterbox" ? "efface au bout de 72 h" : "lien permanent, 200 Mo max";
                add("Envoyer sur " + svc.Name + " et copier le lien  ·  " + what + (fits ? "" : " (trop lourde)"), fits && !busy, () => { ShareJob.Upload(it.Path, svc.Id); FillAgain(); });
            }
            menu.Items.Add(new Separator());
            add("Ouvrir dans Colis (plus de choix)", true, () => SendToColis(it.Path));
            menu.IsOpen = true;
        }

        void MoreMenu(FrameworkElement anchor, Library.Item it)
        {
            var menu = new ContextMenu { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            Action<string, Action> add = (h, a) => { var mi = new MenuItem { Header = h }; mi.Click += (o, e) => a(); menu.Items.Add(mi); };
            add(it.Fav ? "Retirer des favoris" : "Mettre en favori", () => { var e = LibIndex.Get(it.Path); e.Fav = !it.Fav; LibIndex.Save(); BuildLib(); });
            add("Renommer", () => { Action r; if (renamers.TryGetValue(it.Path, out r)) r(); });
            add("Montrer dans le dossier", () => Library.Reveal(it.Path));
            add("Mettre à la corbeille", () => Delete(it.Path));
            menu.IsOpen = true;
        }

        void FillAgain() { if (tab == 1) BuildLib(); }

        // ---- ménage automatique

        UIElement CleanBlock(CapSettings s, List<Library.Item> all)
        {
            var sp = new StackPanel();
            long total = all.Sum(x => x.Size);
            sp.Children.Add(Row("Garder au plus", Chips("lib-clean", new[] { new[] { "0", "Sans limite" }, new[] { "20", "20 Go" }, new[] { "50", "50 Go" }, new[] { "100", "100 Go" }, new[] { "200", "200 Go" } },
                s.CleanGb.ToString(), v => { s.CleanGb = int.Parse(v); s.Save(); BuildLib(); }),
                Small("Au-delà, les plus vieilles vidéos partent à la corbeille, au démarrage et après chaque clip. Les favoris ne sont jamais touchés.")));
            if (s.CleanGb > 0 && !demo)
            {
                var p = Cleanup.Compute(s);
                if (p.Files.Count == 0)
                    sp.Children.Add(Small("En ce moment : " + Library.Size(p.Total) + " sur " + s.CleanGb + " Go, rien à faire.", "SubText"));
                else
                {
                    sp.Children.Add(Small("En ce moment : " + Library.Size(p.Total) + ". Le ménage enverrait " + p.Files.Count + " vidéo" + (p.Files.Count > 1 ? "s" : "") + " à la corbeille (" + Library.Size(p.Freed) + ").", "SubText"));
                    var go = Ui.Button("Ghost", Ui.IconLabel("", "Faire le ménage maintenant"), () => { Cleanup.Soon(); });
                    go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 8, 0, 0); go.IsEnabled = !still;
                    sp.Children.Add(go);
                }
            }
            else if (demo && s.CleanGb > 0) sp.Children.Add(Small("En ce moment : 38 Go sur 50 Go, rien à faire.", "SubText"));
            if (Cleanup.Last != null) sp.Children.Add(Small("Dernier ménage : " + Cleanup.Last));
            return Section("Ménage automatique", "Place prise par les vidéos : " + Library.Size(total) + ".", sp);
        }

        ShareJob DemoJob(Library.Item it)
        {
            if (it.Path.Contains("21-12-40")) return new ShareJob { Path = it.Path, Text = "Compression  58 %", Progress = 0.58 };
            if (it.Path.Contains("Valheim")) return new ShareJob { Path = it.Path, Text = "Lien copié : https://gofile.io/d/AbC123", Done = true };
            return null;
        }
    }
}
