using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.SystemeApp
{
    /// <summary>Onglets « Programmes » (gestionnaire des tâches léger) et « Mode jeu ».</summary>
    public partial class SystemePage
    {
        // =============================================================== PROGRAMMES

        readonly DispatcherTimer taskTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        StackPanel taskRows;
        TextBlock taskSummary, taskNote;
        string taskSort = "cpu";
        bool taskAll, sampling;
        List<ProcRow> lastRows = new List<ProcRow>();
        readonly Dictionary<string, DateTime> closing = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        static readonly Color CpuC = Modules.C("#F472B6"), RamC = Modules.C("#A78BFA"), DiskC = Modules.C("#FBBF24"), NetC = Modules.C("#22D3EE");

        void BuildTasks()
        {
            var head = new StackPanel();
            var top = new DockPanel();
            var sort = Chips("task-sort", new[] { new[] { "cpu", "Processeur" }, new[] { "ram", "Mémoire" }, new[] { "disk", "Disque" }, new[] { "net", "Réseau" } }, taskSort, v => { taskSort = v; ShowTasks(); });
            DockPanel.SetDock(sort, Dock.Right); top.Children.Add(sort);
            taskSummary = Ui.Text("Lecture…", 15, FontWeights.SemiBold, "Text", new Thickness(0, 4, 0, 0));
            top.Children.Add(taskSummary);
            head.Children.Add(top);
            taskNote = Small("");
            head.Children.Add(taskNote);
            var all = Ui.Toggle("Montrer aussi les processus de Windows (sans bouton Fermer)", false, v => { taskAll = v; ShowTasks(); });
            all.Margin = new Thickness(0, 10, 0, 0);
            head.Children.Add(all);
            var hc = Ui.Card(head, new Thickness(20, 14, 20, 14)); hc.Margin = new Thickness(0, 0, 0, 12);
            taskView.Children.Add(hc);
            taskRows = new StackPanel();
            taskView.Children.Add(Ui.Card(taskRows, new Thickness(0, 6, 0, 6)));
            taskTimer.Tick += (s, e) => SampleTasks();
        }

        void TasksShown()
        {
            if (still) return;
            SampleTasks();
            taskTimer.Start();
        }
        void TasksHidden() { taskTimer.Stop(); }

        void SampleTasks()
        {
            if (sampling) return;
            sampling = true;
            Task.Run(() => TaskSampler.Sample()).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                sampling = false;
                if (!t.IsFaulted) { lastRows = t.Result; ShowTasks(); }
            })));
        }

        void ShowTasks()
        {
            if (taskRows == null) return;
            var rows = lastRows;
            double cpu = Math.Min(100, rows.Sum(r => r.Cpu));
            long total = 0, free = 0;
            try { var ci = new Microsoft.VisualBasic.Devices.ComputerInfo(); total = (long)ci.TotalPhysicalMemory; free = (long)ci.AvailablePhysicalMemory; } catch { }
            taskSummary.Text = "Processeur " + Math.Round(cpu) + " %   ·   Mémoire " + TaskSampler.Size(total - free) + " sur " + TaskSampler.Size(total) + "   ·   Disque " + TaskSampler.Rate(rows.Sum(r => r.Disk));
            bool net = rows.Any(r => r.Net >= 0);
            taskNote.Text = (net ? "" : "Colonne Réseau : allume « Trafic réseau › Programmes » pour la voir. ")
                + "« Fermer » ferme proprement, comme la croix de la fenêtre ; si le programme ne répond pas, « Forcer » l'arrête tout de suite (ce qui n'est pas enregistré est perdu).";
            Func<ProcRow, double> key = taskSort == "ram" ? (Func<ProcRow, double>)(r => r.Ram) : taskSort == "disk" ? (Func<ProcRow, double>)(r => r.Disk) : taskSort == "net" ? (Func<ProcRow, double>)(r => r.Net) : r => r.Cpu;
            var shown = rows.Where(r => taskAll || !r.Protected).OrderByDescending(key).ThenByDescending(r => r.Ram).Take(30).ToList();
            taskRows.Children.Clear();
            var g = new Grid { Margin = new Thickness(20, 6, 20, 6) };
            double[] w = { -1, 90, 100, 100, 100, 120 };
            foreach (var x in w) g.ColumnDefinitions.Add(new ColumnDefinition { Width = x < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(x) });
            string[] heads = { "Programme", "Processeur", "Mémoire", "Disque", "Réseau", "" };
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int c = 0; c < heads.Length; c++) { var t = Ui.Text(heads[c], 11.5, FontWeights.SemiBold, "FaintText", new Thickness(0, 0, 8, 6)); Grid.SetColumn(t, c); g.Children.Add(t); }
            double maxCpu = Math.Max(5, shown.Select(r => r.Cpu).DefaultIfEmpty(0).Max()), maxRam = Math.Max(1, shown.Select(r => (double)r.Ram).DefaultIfEmpty(0).Max());
            int row = 0;
            foreach (var r in shown)
            {
                row++;
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var name = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 8, 4) };
                var lbl = Ui.Text(r.Label, 13, FontWeights.SemiBold, "Text", new Thickness(0)); lbl.TextTrimming = TextTrimming.CharacterEllipsis; lbl.MaxWidth = 300;
                name.Children.Add(lbl);
                name.Children.Add(Ui.Text((r.Pids.Count > 1 ? r.Pids.Count + " processus · " : "") + r.Name, 11.5, FontWeights.Normal, "FaintText", new Thickness(8, 1, 0, 0)));
                name.ToolTip = r.Path;
                g.Children.Add(Placed(name, row, 0));
                g.Children.Add(Placed(Cell(r.Cpu < 0.1 ? "0 %" : r.Cpu.ToString(r.Cpu < 10 ? "0.0" : "0", Fr) + " %", r.Cpu / maxCpu, CpuC, r.Cpu >= 25), row, 1));
                g.Children.Add(Placed(Cell(TaskSampler.Size(r.Ram), r.Ram / maxRam, RamC, r.Ram >= 2L << 30), row, 2));
                g.Children.Add(Placed(Cell(TaskSampler.Rate(r.Disk), Math.Min(1, r.Disk / (50 << 20)), DiskC, r.Disk >= 50 << 20), row, 3));
                g.Children.Add(Placed(Cell(r.Net < 0 ? "—" : TaskSampler.Rate(r.Net), r.Net < 0 ? 0 : Math.Min(1, r.Net / (5 << 20)), NetC, r.Net >= 5 << 20), row, 4));
                if (!r.Protected) g.Children.Add(Placed(CloseButton(r), row, 5));
            }
            taskRows.Children.Add(g);
        }

        static UIElement Placed(UIElement e, int row, int col) { Grid.SetRow(e, row); Grid.SetColumn(e, col); return e; }

        static UIElement Cell(string text, double frac, Color c, bool hot)
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 12, 4) };
            var t = Ui.Text(text, 12.5, hot ? FontWeights.SemiBold : FontWeights.Normal, hot ? "Text" : "SubText", new Thickness(0));
            if (hot) t.Foreground = new SolidColorBrush(c);
            sp.Children.Add(t);
            var track = new Grid { Height = 3, Margin = new Thickness(0, 3, 0, 0) };
            track.Children.Add(new Border { CornerRadius = new CornerRadius(1.5), Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)) });
            track.Children.Add(new Border { CornerRadius = new CornerRadius(1.5), Background = new SolidColorBrush(c), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(0, Math.Min(1, frac)) * 70 });
            sp.Children.Add(track);
            return sp;
        }

        UIElement CloseButton(ProcRow r)
        {
            DateTime since;
            bool asked = closing.TryGetValue(r.Name, out since);
            if (asked && (DateTime.Now - since).TotalSeconds >= 4)
            {
                var force = Ui.Button("Ghost", Ui.IconLabel("", "Forcer"), () =>
                {
                    TaskSampler.Kill(r.Pids); closing.Remove(r.Name);
                    Shell.Current.Toast("« " + r.Label + " » arrêté", "");
                    SampleTasks();
                });
                force.Foreground = new SolidColorBrush(Red); force.IsEnabled = !still; force.VerticalAlignment = VerticalAlignment.Center;
                force.ToolTip = "Il ne s'est pas fermé (peut-être une question à l'écran, ou il ne répond plus) : l'arrêter de force.";
                return force;
            }
            var b = Ui.Button("Ghost", Ui.IconLabel(asked ? "" : "", asked ? "Fermeture…" : "Fermer"), () =>
            {
                int n = TaskSampler.CloseGently(r.Pids);
                closing[r.Name] = n == 0 ? DateTime.Now.AddSeconds(-4) : DateTime.Now;   // sans fenêtre : on propose « Forcer » tout de suite
                ShowTasks();
            });
            b.IsEnabled = !still && !asked; b.VerticalAlignment = VerticalAlignment.Center;
            return b;
        }

        // =============================================================== MODE JEU

        StackPanel gmStatus, gmApps;
        TextBlock gmMsg;
        bool gmWorking;

        void BuildGame()
        {
            gmStatus = new StackPanel();
            gameView.Children.Add(gmStatus);
            var apps = new StackPanel();
            var top = new DockPanel();
            var rf = Ui.Button("Link", Ui.IconLabel("", "Actualiser"), () => FillGameApps()); rf.IsEnabled = !still;
            DockPanel.SetDock(rf, Dock.Right); top.Children.Add(rf);
            top.Children.Add(Small("Coche ce qui peut être fermé pendant que tu joues. La mémoire indiquée est celle utilisée en ce moment.", "SubText"));
            apps.Children.Add(top);
            gmApps = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            apps.Children.Add(gmApps);
            gameView.Children.Add(Section("Applis à couper", null, apps));
            var opts = new StackPanel();
            var auto = Ui.Toggle("Tout relancer tout seul à la fin de la partie", GameMode.Settings.AutoRestore, v => { GameMode.Settings.AutoRestore = v; GameMode.SaveSettings(); });
            auto.IsEnabled = !still;
            opts.Children.Add(auto);
            opts.Children.Add(Small("Quand un jeu plein écran a tourné puis s'est fermé depuis une minute et demie, les applis reviennent."));
            var force = Ui.Toggle("Arrêter aussi les applis sans fenêtre (zone de notification)", GameMode.Settings.Force, v => { GameMode.Settings.Force = v; GameMode.SaveSettings(); });
            force.IsEnabled = !still; force.Margin = new Thickness(0, 10, 0, 0);
            opts.Children.Add(force);
            opts.Children.Add(Small("Elles n'ont pas de croix à cliquer : sans ça, OneDrive, Spotify réduit ou un navigateur en fond restent ouverts. Les navigateurs rouvrent leurs onglets au retour."));
            gameView.Children.Add(Section("Réglages", null, opts));
            RefreshGame();
        }

        void GameShown() { RefreshGame(); FillGameApps(); }

        void RefreshGame()
        {
            gmStatus.Children.Clear();
            var sp = new StackPanel();
            var h = new DockPanel();
            bool on = GameMode.Active;
            var btn = on
                ? Ui.Button("Ghost", Ui.IconLabel("", "Tout relancer"), () => RunGame(false))
                : Ui.Button("Primary", Ui.IconLabel("", "Activer le mode jeu"), () => RunGame(true));
            btn.IsEnabled = !still && !gmWorking; btn.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(btn, Dock.Right); h.Children.Add(btn);
            var ic = Ui.GlyphTile("", 46, 21, 14, Palette); ic.Margin = new Thickness(0, 0, 14, 0); DockPanel.SetDock(ic, Dock.Left); h.Children.Add(ic);
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            int n = GameMode.Settings.Apps.Count;
            tx.Children.Add(Ui.Text(on ? "Mode jeu actif" : "Mode jeu", 18, FontWeights.SemiBold, "Text", new Thickness(0)));
            var sub = Ui.Text(on
                ? GameMode.Closed.Count + " appli" + (GameMode.Closed.Count > 1 ? "s" : "") + " coupée" + (GameMode.Closed.Count > 1 ? "s" : "") + " : " + string.Join(", ", GameMode.Closed.Select(c => c.Label)) + (GameMode.Settings.AutoRestore ? ". Elles reviendront toutes seules à la fin de la partie." : ".")
                : n == 0 ? "Coche d'abord les applis à couper, plus bas." : "Ferme d'un clic " + n + " appli" + (n > 1 ? "s" : "") + " gourmande" + (n > 1 ? "s" : "") + " pour laisser la mémoire, le processeur et la connexion au jeu.", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 3, 0, 0));
            sub.TextWrapping = TextWrapping.Wrap;
            tx.Children.Add(sub);
            h.Children.Add(tx);
            sp.Children.Add(h);
            gmMsg = Small(""); gmMsg.Foreground = new SolidColorBrush(Green);
            sp.Children.Add(gmMsg);
            var card = Ui.Card(sp, new Thickness(20, 16, 20, 16)); card.Margin = new Thickness(0, 0, 0, 12);
            if (on) { card.BorderBrush = new SolidColorBrush(Color.FromArgb(0x90, Green.R, Green.G, Green.B)); card.BorderThickness = new Thickness(1); }
            gmStatus.Children.Add(card);
        }

        void RunGame(bool activate)
        {
            if (still || gmWorking) return;
            gmWorking = true; RefreshGame();
            gmMsg.Foreground = Ui.Res("SubText");
            gmMsg.Text = activate ? "Fermeture des applis…" : "Relance des applis…";
            Task.Run(() => activate ? GameMode.Activate() : GameMode.Restore()).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                gmWorking = false;
                RefreshGame();
                gmMsg.Foreground = new SolidColorBrush(t.IsFaulted ? Red : Green);
                gmMsg.Text = t.IsFaulted ? t.Exception.InnerException.Message : t.Result;
                FillGameApps();
            })));
        }

        /// <summary>Applis cochées + applis connues ouvertes + programmes avec fenêtre, avec leur mémoire.</summary>
        void FillGameApps()
        {
            gmApps.Children.Clear();
            var mem = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (still)
            {
                foreach (var d in new[] { new { N = "chrome", L = "Google Chrome", M = 2.4 }, new { N = "Spotify", L = "Spotify", M = 0.41 }, new { N = "OneDrive", L = "OneDrive", M = 0.12 }, new { N = "EpicGamesLauncher", L = "Epic Games", M = 0.33 }, new { N = "iCUE", L = "Corsair iCUE", M = 0.28 }, new { N = "Discord", L = "Discord", M = 0.62 }, new { N = "WhatsApp", L = "WhatsApp", M = 0.3 } })
                { mem[d.N] = (long)(d.M * (1L << 30)); labels[d.N] = d.L; }
            }
            else
            {
                foreach (var p in Process.GetProcesses())
                {
                    try { long m; mem.TryGetValue(p.ProcessName, out m); mem[p.ProcessName] = m + p.WorkingSet64; } catch { }
                    finally { p.Dispose(); }
                }
                foreach (var w in Planner.WindowedPrograms()) labels[w[0]] = w[1];
            }
            var items = new List<string[]>();   // nom, libellé
            foreach (var a in GameMode.Settings.Apps) items.Add(new[] { a.Name, a.Label });
            foreach (var k in GameMode.Known) if (mem.ContainsKey(k[0]) && !items.Any(x => x[0].Equals(k[0], StringComparison.OrdinalIgnoreCase))) items.Add(new[] { k[0], k[1] });
            foreach (var l in labels.OrderByDescending(x => mem.ContainsKey(x.Key) ? mem[x.Key] : 0))
                if (!items.Any(x => x[0].Equals(l.Key, StringComparison.OrdinalIgnoreCase)) && !TaskSampler.Critical.Contains(l.Key) && !l.Key.Equals("steam", StringComparison.OrdinalIgnoreCase) && !l.Key.Equals("steamwebhelper", StringComparison.OrdinalIgnoreCase))
                    items.Add(new[] { l.Key, l.Value });
            var wrap = new WrapPanel();
            foreach (var it in items)
            {
                var name = it[0]; var label = it[1];
                bool chosen = GameMode.Settings.Apps.Any(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                long m; bool open = mem.TryGetValue(name, out m);
                var cb = new CheckBox { IsChecked = chosen, VerticalAlignment = VerticalAlignment.Center };
                cb.SetResourceReference(FrameworkElement.StyleProperty, "Tick");
                var cp = new StackPanel { Orientation = Orientation.Horizontal, Width = 260, Margin = new Thickness(0, 0, 12, 8), Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand };
                cp.Children.Add(cb);
                var lt = Ui.Text(label, 12.5, FontWeights.Normal, "Text", new Thickness(10, 1, 0, 0)); lt.MaxWidth = 150; lt.TextTrimming = TextTrimming.CharacterEllipsis;
                cp.Children.Add(lt);
                cp.Children.Add(Ui.Text(open ? TaskSampler.Size(m) : "fermée", 11.5, FontWeights.Normal, "FaintText", new Thickness(8, 2, 0, 0)));
                cp.MouseLeftButtonUp += (s, e) => { if (!still && !cb.IsMouseOver) cb.IsChecked = cb.IsChecked != true; };
                cb.IsEnabled = !still;
                cb.Checked += (s, e) => { if (!GameMode.Settings.Apps.Any(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) GameMode.Settings.Apps.Add(new GmApp { Name = name, Label = label }); GameMode.SaveSettings(); RefreshGame(); };
                cb.Unchecked += (s, e) => { GameMode.Settings.Apps.RemoveAll(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); GameMode.SaveSettings(); RefreshGame(); };
                wrap.Children.Add(cp);
            }
            if (items.Count == 0) gmApps.Children.Add(Small("Aucune appli ouverte à proposer."));
            gmApps.Children.Add(wrap);
            gmApps.Children.Add(Small("Discord et Steam ne sont pas proposés d'office : on en a souvent besoin en jeu. Coche-les quand même s'ils apparaissent et que tu veux les couper."));
        }

        // =============================================================== rendus

        void DemoTabs(int i)
        {
            if (i == 5) { SetTab(2); lastRows = TaskSampler.Sample(); System.Threading.Thread.Sleep(1500); lastRows = TaskSampler.Sample(); ShowTasks(); }
            else if (i == 6)
            {
                SetTab(3);
                GameMode.Settings.Apps = new List<GmApp> { new GmApp { Name = "chrome", Label = "Google Chrome" }, new GmApp { Name = "Spotify", Label = "Spotify" }, new GmApp { Name = "OneDrive", Label = "OneDrive" }, new GmApp { Name = "EpicGamesLauncher", Label = "Epic Games" } };
                GameMode.Closed.Clear();
                GameMode.Closed.AddRange(GameMode.Settings.Apps.Take(3).Select(a => new GmApp { Name = a.Name, Label = a.Label }));
                RefreshGame();
                gmMsg.Text = "3 applis coupées (Google Chrome, Spotify, OneDrive), environ 2,9 Go de mémoire libérée.";
                FillGameApps();
            }
            else if (i == 7) { SetTab(0); draft = new Plan { Trigger = Trigger.SteamDone }; BuildForm(); if (calmLive != null) calmLive.Text = "En ce moment dans Steam : Rust, Counter-Strike 2."; }
        }
    }
}
