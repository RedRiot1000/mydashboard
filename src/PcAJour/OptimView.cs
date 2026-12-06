using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyDashboard.PcAJourApp
{
    /// <summary>
    /// L'écran « Optimisation » de PC à Jour (repris du PC à Jour 1.1 de l'ami) : Mode Turbo en un clic,
    /// réglages un par un (tous réversibles, l'état d'origine est sauvegardé), applis préinstallées, profils par jeu.
    /// </summary>
    public class OptimView : Grid
    {
        readonly bool demo;
        readonly StackPanel list = new StackPanel { Margin = new Thickness(0, 0, 10, 10) };
        readonly TextBlock bigText, subText;
        readonly Button turboBtn, revertBtn;
        List<Tweak> tweaks = new List<Tweak>();
        List<BloatApp> bloat;
        bool loaded, busy, bloatBusy;

        public bool Busy { get { return busy || bloatBusy; } }

        public OptimView(bool demo)
        {
            this.demo = demo;
            if (demo) GameWatch.IsDemo = true;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());
            var sum = new StackPanel();
            var top = new DockPanel();
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(btns, Dock.Right);
            revertBtn = Ui.Button("Ghost", Ui.IconLabel("\uE7A7", "Tout rétablir"), RevertAll);
            revertBtn.Margin = new Thickness(0, 0, 10, 0);
            revertBtn.ToolTip = "Remet chaque réglage changé ici dans son état d'origine";
            btns.Children.Add(revertBtn);
            turboBtn = Ui.Button("Primary", Ui.IconLabel("\uE945", "Mode Turbo"), Turbo);
            turboBtn.ToolTip = "Applique d'un coup les réglages sûrs qui ne demandent pas l'administrateur";
            btns.Children.Add(turboBtn);
            top.Children.Add(btns);
            var left = new StackPanel();
            bigText = Ui.Text("…", 20, FontWeights.Bold, "Text", new Thickness(0));
            subText = Ui.Text("", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 3, 0, 0));
            subText.TextWrapping = TextWrapping.Wrap;
            left.Children.Add(bigText); left.Children.Add(subText);
            top.Children.Add(left);
            sum.Children.Add(top);
            var note = Ui.Text("Des réglages pour les jeux, sûrs et réversibles : l'état d'origine de chaque réglage est sauvegardé avant d'être changé. Aucun pilote ni fichier système n'est touché.",
                12, FontWeights.Normal, "FaintText", new Thickness(0, 10, 0, 0));
            note.TextWrapping = TextWrapping.Wrap;
            sum.Children.Add(note);
            var card = Ui.Card(sum, new Thickness(20, 16, 20, 14));
            card.Margin = new Thickness(0, 0, 0, 6);
            Children.Add(card);
            var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, -10, 0) };
            SetRow(scroll, 1);
            Children.Add(scroll);
            GameWatch.Changed += () => Dispatcher.BeginInvoke(new Action(() => { if (loaded && !busy) Render(); }));
        }

        public void Shown() { if (!loaded) Load(); }

        void Load()
        {
            if (busy) return;
            loaded = true;
            tweaks = Tweaks.All();
            if (demo)
            {
                foreach (var t in tweaks) t.Applied = t.Id == "gamemode" || t.Id == "adid" || t.Id == "vfx_transp" || t.Id == "hags";
                bloat = Bloat.Demo();
                GameWatch.Data.Watching = true;
                GameWatch.Data.Profiles = new List<GameProfile>
                {
                    new GameProfile { Name = "Rust", Exe = "RustClient.exe", Priority = true, Background = true },
                    new GameProfile { Name = "Counter-Strike 2", Exe = "cs2.exe", Priority = true, Background = true, PCores = true },
                };
                Render();
                return;
            }
            busy = true;
            bigText.Text = "Lecture des réglages…";
            var copy = tweaks;
            Task.Run(() => { foreach (var t in copy) { try { t.Applied = t.IsApplied(); } catch { t.Applied = false; } } })
                .ContinueWith(_ => Dispatcher.BeginInvoke(new Action(() => { busy = false; Render(); LoadBloat(); })));
        }

        void LoadBloat()
        {
            if (bloatBusy) return;
            bloatBusy = true;
            Task.Run(() => Bloat.Scan()).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                bloatBusy = false;
                bloat = t.IsFaulted ? new List<BloatApp>() : t.Result;
                if (!busy) Render();
            })));
        }

        // =============================================================== affichage

        void Header(string text) { list.Children.Add(Ui.Text(text, 11.5, FontWeights.SemiBold, "FaintText", new Thickness(4, 16, 0, 8))); }

        static UIElement Sep(UIElement child, bool separator)
        {
            if (!separator) return child;
            var b = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = child };
            b.SetResourceReference(Border.BorderBrushProperty, "Line");
            return b;
        }

        static Border Pill(string text, string color)
        {
            var c = Modules.C(color);
            return new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Ui.Alpha(c, 0x26)), Child = new TextBlock { Text = text, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(c) } };
        }

        void Render()
        {
            list.Children.Clear();
            int on = tweaks.Count(t => t.Applied);
            var turboLeft = tweaks.Where(t => t.Turbo && !t.Applied).ToList();
            bigText.Text = on == 0 ? "Aucun réglage appliqué" : on + " réglage" + (on > 1 ? "s" : "") + " sur " + tweaks.Count + " appliqué" + (on > 1 ? "s" : "");
            var parts = new List<string>();
            parts.Add(turboLeft.Count == 0 ? "Mode Turbo actif" : turboLeft.Count + " réglage" + (turboLeft.Count > 1 ? "s" : "") + " du Mode Turbo à appliquer");
            var gs = GameWatch.Current;
            if (gs != null) parts.Add("en jeu : " + gs.Profile.Name);
            else if (GameWatch.Data.Watching && GameWatch.Data.Profiles.Count > 0) parts.Add("surveille " + GameWatch.Data.Profiles.Count + " jeu" + (GameWatch.Data.Profiles.Count > 1 ? "x" : ""));
            subText.Text = string.Join("  ·  ", parts);
            turboBtn.IsEnabled = !busy && turboLeft.Count > 0;
            revertBtn.IsEnabled = !busy && on > 0;

            foreach (var group in new[] { Tweaks.GSys, Tweaks.GNet, Tweaks.GHw })
            {
                var rows = tweaks.Where(t => t.Group == group).ToList();
                Header(group.ToUpperInvariant());
                var inner = new StackPanel();
                for (int i = 0; i < rows.Count; i++) inner.Children.Add(Sep(TweakRow(rows[i]), i > 0));
                list.Children.Add(Ui.Card(inner, new Thickness(0)));
            }
            RenderBloat();
            RenderGames();
        }

        UIElement TweakRow(Tweak t)
        {
            var g = new DockPanel { Margin = new Thickness(16, 10, 16, 10) };
            var tg = Ui.Toggle("", t.Applied, v => Set(new List<Tweak> { t }, v));
            tg.VerticalAlignment = VerticalAlignment.Center;
            tg.IsEnabled = !busy;
            DockPanel.SetDock(tg, Dock.Right);
            g.Children.Add(tg);
            var mid = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
            var tl = new StackPanel { Orientation = Orientation.Horizontal };
            tl.Children.Add(Ui.Text(t.Title, 13.5, FontWeights.SemiBold, "Text", new Thickness(0)));
            if (t.Turbo) tl.Children.Add(Pill("Turbo", "#38BDF8"));
            if (t.NeedsAdmin) tl.Children.Add(Pill("Administrateur", "#FBBF24"));
            if (t.NeedsReboot) tl.Children.Add(Pill("Redémarrage", "#A78BFA"));
            mid.Children.Add(tl);
            var d = Ui.Text(t.Detail, 12, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0)); d.TextWrapping = TextWrapping.Wrap;
            mid.Children.Add(d);
            g.Children.Add(mid);
            return g;
        }

        // =============================================================== réglages

        void Turbo()
        {
            var chosen = tweaks.Where(t => t.Turbo && !t.Applied).ToList();
            if (chosen.Count == 0) return;
            if (MessageBox.Show(Window.GetWindow(this), "Mode Turbo : appliquer ces réglages ?\n\n" + string.Join("\n", chosen.Select(t => "•  " + t.Title))
                    + "\n\nSans administrateur, tous réversibles (« Tout rétablir »). Certains effets visuels se voient après reconnexion à Windows.",
                    "PC à Jour", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            Set(chosen, true);
        }

        void RevertAll()
        {
            var chosen = tweaks.Where(t => t.Applied).ToList();
            if (chosen.Count == 0) return;
            if (MessageBox.Show(Window.GetWindow(this), "Remettre ces réglages comme à l'origine ?\n\n" + string.Join("\n", chosen.Select(t => "•  " + t.Title))
                    + (chosen.Any(t => t.NeedsAdmin) ? "\n\nCertains demandent l'accord de Windows." : ""),
                    "PC à Jour", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            Set(chosen, false);
        }

        async void Set(List<Tweak> what, bool on)
        {
            if (busy) return;
            if (demo) { foreach (var t in what) t.Applied = on; Render(); return; }
            busy = true;
            Render();
            var errors = new List<string>();
            await Task.Run(() =>
            {
                foreach (var t in what.Where(x => !x.NeedsAdmin))
                {
                    var err = on ? t.Apply() : t.Revert();
                    if (err != null) errors.Add(t.Title + " : " + err);
                }
                var admin = what.Where(x => x.NeedsAdmin).ToList();
                if (admin.Count > 0)
                {
                    var err = SilentAdmin.Elevate(admin.Select(t => "tweak=" + (on ? "on:" : "off:") + t.Id));
                    if (err != null) errors.Add(err);
                }
                foreach (var t in what) { try { t.Applied = t.IsApplied(); } catch { } }
            });
            busy = false;
            Render();
            int done = what.Count(t => t.Applied == on);
            if (done > 0) Shell.Current.Toast(on ? done + " réglage" + (done > 1 ? "s" : "") + " appliqué" + (done > 1 ? "s" : "") : done + " réglage" + (done > 1 ? "s" : "") + " rétabli" + (done > 1 ? "s" : ""), "\uE945");
            if (what.Any(t => t.NeedsReboot && t.Applied == on)) errors.Insert(0, "Redémarre le PC pour que tout soit pris en compte.");
            if (errors.Count > 0) MessageBox.Show(Window.GetWindow(this), string.Join("\n", errors), "PC à Jour", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // =============================================================== applis préinstallées

        void RenderBloat()
        {
            Header("APPLICATIONS PRÉINSTALLÉES");
            var inner = new StackPanel();
            if (bloat == null)
            {
                inner.Children.Add(Ui.Text("Recherche des applications préinstallées…", 12.5, FontWeights.Normal, "SubText", new Thickness(16, 12, 16, 12)));
                list.Children.Add(Ui.Card(inner, new Thickness(0)));
                return;
            }
            if (bloat.Count == 0)
            {
                inner.Children.Add(Ui.Text("Aucune application superflue connue n'est installée.", 12.5, FontWeights.Normal, "SubText", new Thickness(16, 12, 16, 12)));
                list.Children.Add(Ui.Card(inner, new Thickness(0)));
                return;
            }
            for (int i = 0; i < bloat.Count; i++)
            {
                var a = bloat[i];
                var cb = new CheckBox { IsChecked = a.Selected, Margin = new Thickness(16, 9, 16, 9), IsEnabled = !bloatBusy,
                    Content = new TextBlock { Text = a.Title, FontSize = 13.5, Foreground = (Brush)Application.Current.FindResource("Text") } };
                cb.SetResourceReference(FrameworkElement.StyleProperty, "RowCheck");
                cb.Checked += (s, e) => { a.Selected = true; };
                cb.Unchecked += (s, e) => { a.Selected = false; };
                inner.Children.Add(Sep(cb, i > 0));
            }
            var foot = new DockPanel { Margin = new Thickness(16, 10, 16, 12) };
            var rm = Ui.Button("Ghost", Ui.IconLabel("\uE74D", "Désinstaller la sélection"), RemoveBloat);
            rm.IsEnabled = !bloatBusy;
            DockPanel.SetDock(rm, Dock.Right);
            foot.Children.Add(rm);
            if (bloat.Count > 1)
            {
                bool all = bloat.All(x => x.Selected);
                var tg = Ui.Button("Link", Ui.IconLabel(all ? "" : "", all ? "Tout décocher" : "Tout cocher"), () => { foreach (var x in bloat) x.Selected = !all; Render(); });
                tg.IsEnabled = !bloatBusy; tg.Margin = new Thickness(0, 0, 12, 0); tg.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(tg, Dock.Right);
                foot.Children.Add(tg);
            }
            var n = Ui.Text("Pour ton compte seulement. Jamais Xbox, Store, Photos, Calculatrice ni Terminal. Réinstallables depuis le Microsoft Store.", 12, FontWeights.Normal, "FaintText", new Thickness(0, 0, 12, 0));
            n.TextWrapping = TextWrapping.Wrap; n.VerticalAlignment = VerticalAlignment.Center;
            foot.Children.Add(n);
            inner.Children.Add(Sep(foot, true));
            list.Children.Add(Ui.Card(inner, new Thickness(0)));
        }

        async void RemoveBloat()
        {
            var chosen = bloat.Where(a => a.Selected).ToList();
            if (chosen.Count == 0 || bloatBusy) return;
            if (MessageBox.Show(Window.GetWindow(this), "Désinstaller pour ton compte :\n\n" + string.Join("\n", chosen.Select(a => "•  " + a.Title))
                    + "\n\nOn ne peut pas l'annuler d'ici, mais chacune se réinstalle depuis le Microsoft Store.", "PC à Jour", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            if (demo) { bloat.RemoveAll(a => a.Selected); Render(); return; }
            bloatBusy = true;
            Render();
            var errors = new List<string>();
            await Task.Run(() => { foreach (var a in chosen) { var e = Bloat.Remove(a); if (e != null) errors.Add(a.Title + " : " + e); } });
            bloatBusy = false;
            int ok = chosen.Count - errors.Count;
            if (ok > 0) Shell.Current.Toast(ok + " appli" + (ok > 1 ? "s" : "") + " désinstallée" + (ok > 1 ? "s" : ""), "\uE74D");
            if (errors.Count > 0) MessageBox.Show(Window.GetWindow(this), string.Join("\n", errors), "PC à Jour", MessageBoxButton.OK, MessageBoxImage.Information);
            bloat = null;
            Render();
            LoadBloat();
        }

        // =============================================================== profils par jeu

        void RenderGames()
        {
            Header("PROFILS PAR JEU");
            var inner = new StackPanel();
            var d = GameWatch.Data;
            var head = new DockPanel { Margin = new Thickness(16, 12, 16, 12) };
            var add = Ui.Button("Ghost", Ui.IconLabel("\uE710", "Ajouter un jeu"), AddGame);
            DockPanel.SetDock(add, Dock.Right);
            head.Children.Add(add);
            var watch = Ui.Toggle("Surveiller mes jeux", d.Watching, v => { GameWatch.SetWatching(v); Render(); });
            watch.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(watch);
            inner.Children.Add(head);
            var gs = GameWatch.Current;
            if (gs != null)
            {
                var live = Ui.Text("En jeu : " + gs.Profile.Name + " depuis " + gs.Since.ToString("HH:mm") + "  ·  " + string.Join(", ", gs.Report), 12.5, FontWeights.SemiBold, "Text", new Thickness(16, 0, 16, 10));
                live.Foreground = new SolidColorBrush(Modules.C("#34D399"));
                live.TextWrapping = TextWrapping.Wrap;
                inner.Children.Add(live);
                if (!Shell.IsAdmin && gs.Report.Any(r => r.Contains("administrateur")))
                {
                    var ab = Shell.AdminButton("pcajour", "Relancer MyDashboard en administrateur pour donner la priorité au jeu");
                    ab.Margin = new Thickness(16, 0, 16, 10);
                    inner.Children.Add(ab);
                }
            }
            if (d.Profiles.Count == 0)
                inner.Children.Add(Sep(Wrap(Ui.Text("Ajoute un jeu (son .exe) : quand il se lance, MyDashboard lui donne la priorité et ralentit les applis de fond, puis remet tout comme avant à sa fermeture.",
                    12.5, FontWeights.Normal, "SubText", new Thickness(16, 12, 16, 12))), true));
            foreach (var p in d.Profiles.ToList()) inner.Children.Add(Sep(GameRow(p), true));
            var n = Wrap(Ui.Text("Rien n'est jamais fermé : Discord et les appels restent actifs, juste un cran en dessous. MyDashboard doit rester ouvert (ou rangé près de l'horloge) pour surveiller.",
                12, FontWeights.Normal, "FaintText", new Thickness(16, 10, 16, 12)));
            inner.Children.Add(Sep(n, true));
            list.Children.Add(Ui.Card(inner, new Thickness(0)));
        }

        static TextBlock Wrap(TextBlock t) { t.TextWrapping = TextWrapping.Wrap; return t; }

        UIElement GameRow(GameProfile p)
        {
            var g = new StackPanel { Margin = new Thickness(16, 10, 16, 10) };
            var top = new DockPanel();
            var del = new Button { Content = new TextBlock { Text = "\uE74D", FontFamily = (FontFamily)Application.Current.FindResource("Glyph"), FontSize = 12 }, ToolTip = "Retirer ce jeu", VerticalAlignment = VerticalAlignment.Center };
            del.SetResourceReference(FrameworkElement.StyleProperty, "IconBtn");
            del.Click += (s, e) => { GameWatch.Data.Profiles.Remove(p); GameWatch.Save(); if (GameWatch.Data.Profiles.Count == 0) GameWatch.Stop(); Render(); };
            DockPanel.SetDock(del, Dock.Right);
            top.Children.Add(del);
            var t = new StackPanel { Orientation = Orientation.Horizontal };
            t.Children.Add(Ui.Text(p.Name, 14, FontWeights.SemiBold, "Text", new Thickness(0)));
            t.Children.Add(Ui.Text(p.Exe, 12, FontWeights.Normal, "FaintText", new Thickness(10, 2, 0, 0)));
            var gs = GameWatch.Current;
            if (gs != null && gs.Profile == p) t.Children.Add(Pill("En cours", "#34D399"));
            top.Children.Add(t);
            g.Children.Add(top);
            var opts = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            Action<string, bool, Action<bool>, string> opt = (label, v, set, tip) =>
            {
                var o = Ui.Toggle(label, v, x => { set(x); GameWatch.Save(); });
                o.Margin = new Thickness(0, 0, 22, 0);
                o.ToolTip = tip;
                opts.Children.Add(o);
            };
            opt("Priorité haute", p.Priority, x => p.Priority = x, "Le jeu passe devant les autres programmes (jamais « temps réel »).");
            opt("Ralentir les applis de fond", p.Background, x => p.Background = x, "Navigateurs, Spotify, OneDrive, lanceurs… passent en priorité basse ; Discord et les appels un cran en dessous seulement.");
            opt("Cœurs performants", p.PCores, x => p.PCores = x, "Processeurs Intel hybrides (12e génération et plus) : garde le jeu sur les cœurs P. Sans effet sur les autres.");
            g.Children.Add(opts);
            return g;
        }

        void AddGame()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Choisis le .exe du jeu", Filter = "Programme du jeu (*.exe)|*.exe" };
            try
            {
                var steam = @"C:\Program Files (x86)\Steam\steamapps\common";
                if (Directory.Exists(steam)) dlg.InitialDirectory = steam;
            }
            catch { }
            if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
            var exe = Path.GetFileName(dlg.FileName);
            if (GameWatch.Data.Profiles.Any(x => string.Equals(x.Exe, exe, StringComparison.OrdinalIgnoreCase))) return;
            string name = null;
            try { var v = FileVersionInfo.GetVersionInfo(dlg.FileName); name = !string.IsNullOrWhiteSpace(v.ProductName) ? v.ProductName.Trim() : v.FileDescription; } catch { }
            if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileName(Path.GetDirectoryName(dlg.FileName));
            if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileNameWithoutExtension(exe);
            GameWatch.Data.Profiles.Add(new GameProfile { Name = name, Exe = exe, Priority = true, Background = true });
            if (GameWatch.Data.Profiles.Count == 1) GameWatch.Data.Watching = true;
            GameWatch.Save();
            GameWatch.Start();
            Render();
        }
    }
}
