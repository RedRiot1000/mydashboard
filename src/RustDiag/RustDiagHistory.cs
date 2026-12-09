using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MyDashboard.RustDiagApp
{
    /// <summary>Historique des parties et comparaison avant / après un changement.</summary>
    public partial class RustDiagPage
    {
        readonly StackPanel historyBox = new StackPanel();
        List<GameSession> history = new List<GameSession>();
        List<LagMarker> markers = new List<LagMarker>();
        int shortCount;
        bool historyAll;
        string cmpGame, cmpPoint;   // jeu comparé ; repère (ticks) ou « last »
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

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

        /// <summary>Relit les enregistrements (en arrière-plan) puis redessine.</summary>
        void LoadHistory()
        {
            if (still) { RenderHistory(); return; }
            Task.Run(() => { int n; var l = LagHistory.All(out n); return new KeyValuePair<int, List<GameSession>>(n, l); })
                .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (t.IsFaulted) return;
                    shortCount = t.Result.Key; history = t.Result.Value;
                    markers = LagHistory.Markers();
                    RenderHistory();
                })));
        }

        static string When(DateTime d) { return d.ToString("ddd d MMM HH'h'mm", Fr); }

        void RenderHistory()
        {
            historyBox.Children.Clear();
            historyBox.Children.Add(HistoryCard());
            historyBox.Children.Add(CompareCard());
        }

        UIElement HistoryCard()
        {
            var p = new StackPanel();
            var head = new DockPanel();
            var open = MyDashboard.Ui.Button("Link", MyDashboard.Ui.IconLabel("", "Dossier des enregistrements"), () =>
            {
                System.IO.Directory.CreateDirectory(Recorder.Folder);
                try { Process.Start("explorer.exe", "\"" + Recorder.Folder + "\""); } catch { }
            });
            DockPanel.SetDock(open, Dock.Right); head.Children.Add(open);
            head.Children.Add(RUi.Text("Historique des parties", 15, "Text", FontWeights.SemiBold));
            p.Children.Add(head);
            p.Children.Add(RUi.Text(history.Count == 0 ? "Aucune partie d'au moins " + LagHistory.MinMinutes + " minutes pour l'instant. Chaque partie suivie s'ajoute ici toute seule."
                : history.Count + " partie" + (history.Count > 1 ? "s" : "") + " suivie" + (history.Count > 1 ? "s" : "") + (shortCount > 0 ? " (" + shortCount + " de moins de " + LagHistory.MinMinutes + " minutes ignorées : lanceurs, menus…)" : "")
                + ". Les images par seconde ne sont pas mesurées : rien n'entre dans le jeu.", 12, "Faint"));

            // parties et repères mêlés, du plus récent au plus ancien
            var items = history.Select(g => new KeyValuePair<DateTime, object>(g.Start, g)).Concat(markers.Select(m => new KeyValuePair<DateTime, object>(m.When, m)))
                .OrderByDescending(x => x.Key).ToList();
            int shown = 0, max = historyAll ? 200 : 10;
            foreach (var it in items)
            {
                if (shown >= max) break;
                var m = it.Value as LagMarker;
                if (m != null)
                {
                    var mr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
                    var ic = MyDashboard.Ui.Icon("", 13); ic.Foreground = RUi.Color("#A78BFA"); ic.VerticalAlignment = VerticalAlignment.Center;
                    mr.Children.Add(ic);
                    var mt = RUi.Text("Repère : " + m.Text + "  ·  " + When(m.When), 12.5, "Text", FontWeights.SemiBold);
                    mt.Foreground = RUi.Color("#A78BFA"); mt.Margin = new Thickness(8, 0, 0, 0);
                    mr.Children.Add(mt);
                    p.Children.Add(mr);
                    continue;
                }
                shown++;
                p.Children.Add(SessionRow((GameSession)it.Value));
            }
            if (history.Count > 10)
            {
                var more = MyDashboard.Ui.Button("Link", historyAll ? "Moins" : "Voir les " + history.Count + " parties", () => { historyAll = !historyAll; RenderHistory(); });
                more.HorizontalAlignment = HorizontalAlignment.Left; more.Margin = new Thickness(0, 10, 0, 0);
                p.Children.Add(more);
            }
            return RUi.Card(p, new Thickness(0, 0, 0, 14));
        }

        UIElement SessionRow(GameSession g)
        {
            var row = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            var top = new DockPanel();
            var lag = RUi.Text(LagHistory.LagText(g), 12.5, "SubText", FontWeights.SemiBold);
            lag.Foreground = RUi.Color(g.Lags == 0 ? "#34D399" : g.Verdicts.Contains("net") && !g.Verdicts.Contains("pc") ? "#38BDF8" : "#FBBF24");
            DockPanel.SetDock(lag, Dock.Right); top.Children.Add(lag);
            var name = RUi.Text(g.Game, 13.5, "Text", FontWeights.SemiBold);
            name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis;
            var t = new StackPanel { Orientation = Orientation.Horizontal };
            t.Children.Add(name);
            var w = RUi.Text("   " + When(g.Start) + "  ·  " + LagHistory.Duration(g.Minutes), 12, "Faint");
            w.VerticalAlignment = VerticalAlignment.Bottom;
            t.Children.Add(w);
            top.Children.Add(t);
            row.Children.Add(top);
            var bits = new List<string>();
            bits.Add("fil principal " + g.Main.ToString("0", Fr) + " %" + (g.MainFull >= 1 ? " (saturé " + g.MainFull.ToString("0", Fr) + " % du temps)" : ""));
            if (g.HasCpuTotal) bits.Add("processeur " + g.CpuTotal.ToString("0", Fr) + " %");
            if (g.HasGpu) bits.Add("carte graphique " + g.Gpu.ToString("0", Fr) + " %" + (g.GpuTempMax > 0 ? ", " + g.GpuTempMax.ToString("0", Fr) + " °C au plus" : "") + (g.SharedMax >= 500 ? ", mémoire vidéo débordée (" + g.SharedMax.ToString("0", Fr) + " Mo)" : ""));
            bits.Add("RAM libre " + (g.RamFreeMin / 1024).ToString("0.0", Fr) + " Go au plus bas");
            if (g.HasNet) bits.Add("ping " + g.NetMs.ToString("0", Fr) + " ms" + (g.NetLossPct > 0 ? ", pertes " + g.NetLossPct.ToString("0.0", Fr) + " %" : ""));
            row.Children.Add(RUi.Text(string.Join("  ·  ", bits), 11.5, "Faint"));
            return row;
        }

        UIElement CompareCard()
        {
            var p = new StackPanel();
            p.Children.Add(RUi.Text("Avant / après un changement", 15, "Text", FontWeights.SemiBold));
            p.Children.Add(RUi.Text("Tu changes un pilote, un réglage, passes au câble ? Pose un repère : les parties d'avant et d'après sont comparées, jeu par jeu.", 12, "Faint"));

            // poser un repère
            var addRow = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var field = new TextBox { Margin = new Thickness(0) };
            field.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            field.ToolTip = "Ce que tu as changé (ex. nouveau pilote NVIDIA, Wi-Fi → câble, ombres en bas)";
            Action add = () =>
            {
                var tx = field.Text.Trim(); if (tx.Length == 0 || still) return;
                markers.Insert(0, new LagMarker { When = DateTime.Now, Text = tx });
                try { LagHistory.SaveMarkers(markers); } catch { }
                cmpPoint = markers[0].When.Ticks.ToString();
                RenderHistory();
            };
            field.KeyDown += (s, ev) => { if (ev.Key == Key.Enter) { add(); ev.Handled = true; } };
            var addBtn = MyDashboard.Ui.Button("Ghost", MyDashboard.Ui.IconLabel("", "Poser un repère maintenant"), add);
            addBtn.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(addBtn, Dock.Right);
            addRow.Children.Add(addBtn); addRow.Children.Add(field);
            p.Children.Add(addRow);
            foreach (var m in markers.Take(6))
            {
                var mm = m;
                var r = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
                var del = MyDashboard.Ui.Button("Link", "Retirer", () => { markers.Remove(mm); if (!still) try { LagHistory.SaveMarkers(markers); } catch { } RenderHistory(); });
                DockPanel.SetDock(del, Dock.Right); r.Children.Add(del);
                r.Children.Add(RUi.Text(When(m.When) + "  ·  " + m.Text, 12.5, "SubText"));
                p.Children.Add(r);
            }

            // jeu et point de comparaison
            var games = history.GroupBy(g => g.Game).OrderByDescending(x => x.Max(g => g.Start)).Select(x => x.Key).ToList();
            if (games.Count == 0) return RUi.Card(p, new Thickness(0, 0, 0, 14));
            if (cmpGame == null || !games.Contains(cmpGame)) cmpGame = games[0];
            var points = new List<string[]> { new[] { "last", "Dernière partie / les 5 d'avant" } };
            points.AddRange(markers.Take(5).Select(m => new[] { m.When.Ticks.ToString(), "Repère « " + (m.Text.Length > 28 ? m.Text.Substring(0, 28) + "…" : m.Text) + " »" }));
            if (cmpPoint == null || !points.Any(x => x[0] == cmpPoint)) cmpPoint = markers.Count > 0 ? markers[0].When.Ticks.ToString() : "last";
            p.Children.Add(RUi.Text("Jeu", 12.5, "SubText", FontWeights.SemiBold));
            ((FrameworkElement)p.Children[p.Children.Count - 1]).Margin = new Thickness(0, 14, 0, 6);
            p.Children.Add(Chips("lag-game", games.Take(8).Select(x => new[] { x, x }).ToArray(), cmpGame, v => { cmpGame = v; RenderHistory(); }));
            p.Children.Add(RUi.Text("Comparer", 12.5, "SubText", FontWeights.SemiBold));
            ((FrameworkElement)p.Children[p.Children.Count - 1]).Margin = new Thickness(0, 4, 0, 6);
            p.Children.Add(Chips("lag-point", points.ToArray(), cmpPoint, v => { cmpPoint = v; RenderHistory(); }));

            var of = history.Where(g => g.Game == cmpGame).OrderByDescending(g => g.Start).ToList();
            List<GameSession> before, after; string bLabel, aLabel;
            if (cmpPoint == "last")
            {
                after = of.Take(1).ToList(); before = of.Skip(1).Take(5).ToList();
                aLabel = "Dernière"; bLabel = "Les " + before.Count + " d'avant";
            }
            else
            {
                var at = new DateTime(long.Parse(cmpPoint));
                after = of.Where(g => g.Start >= at).ToList(); before = of.Where(g => g.End <= at).Take(5).ToList();
                aLabel = "Après"; bLabel = "Avant";
            }
            if (before.Count == 0 || after.Count == 0)
            {
                p.Children.Add(RUi.Text(after.Count == 0 ? "Pas encore de partie de " + cmpGame + " après ce repère : joue une partie et reviens ici."
                    : "Pas de partie de " + cmpGame + " avant ce point pour comparer.", 12.5, "SubText"));
                return RUi.Card(p, new Thickness(0, 0, 0, 14));
            }
            var rows = LagHistory.Compare(before, after);
            var sum = RUi.Text(LagHistory.Summary(rows), 14, "Text", FontWeights.SemiBold);
            int up = rows.Count(r => r.Verdict > 0), down = rows.Count(r => r.Verdict < 0);
            sum.Foreground = RUi.Color(down == 0 && up > 0 ? "#34D399" : up == 0 && down > 0 ? "#F87171" : "#60A5FA");
            sum.Margin = new Thickness(0, 6, 0, 4);
            p.Children.Add(sum);
            p.Children.Add(RUi.Text(bLabel + " : " + before.Count + " partie" + (before.Count > 1 ? "s" : "") + " (" + LagHistory.Duration(before.Sum(g => g.Minutes)) + ")   ·   "
                + aLabel + " : " + after.Count + " partie" + (after.Count > 1 ? "s" : "") + " (" + LagHistory.Duration(after.Sum(g => g.Minutes)) + ")", 12, "Faint"));

            var grid = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            Action<int, int, UIElement> put = (r, c, el) => { Grid.SetRow(el, r); Grid.SetColumn(el, c); grid.Children.Add(el); };
            grid.RowDefinitions.Add(new RowDefinition());
            put(0, 1, RUi.Text(bLabel, 11.5, "Faint", FontWeights.SemiBold));
            put(0, 2, RUi.Text(aLabel, 11.5, "Faint", FontWeights.SemiBold));
            int i = 1;
            foreach (var r in rows)
            {
                grid.RowDefinitions.Add(new RowDefinition());
                var l = RUi.Text(r.Label, 12.5, "SubText"); l.Margin = new Thickness(0, 6, 0, 0);
                var b = RUi.Text(r.Before + r.Unit, 12.5, "SubText"); b.Margin = l.Margin;
                var a = RUi.Text(r.After + r.Unit, 12.5, "Text", FontWeights.SemiBold); a.Margin = l.Margin;
                int v = r.Verdict;
                var mark = RUi.Text(v > 0 ? "mieux" : v < 0 ? "moins bien" : "", 12, "Faint", FontWeights.SemiBold); mark.Margin = l.Margin;
                if (v != 0) { var col = RUi.Color(v > 0 ? "#34D399" : "#F87171"); a.Foreground = col; mark.Foreground = col; }
                put(i, 0, l); put(i, 1, b); put(i, 2, a); put(i, 3, mark);
                i++;
            }
            p.Children.Add(grid);
            return RUi.Card(p, new Thickness(0, 0, 0, 14));
        }

        /// <summary>Démo (rendu hors écran) : parties inventées et un repère.</summary>
        void DemoHistory()
        {
            var now = DateTime.Today.AddHours(21);
            Func<string, int, double, double, double, double, double, int, GameSession> s = (game, daysAgo, minutes, main, mainFull, ping, loss, lags) =>
            {
                var g = new GameSession { Game = game, Start = now.AddDays(-daysAgo), HasGpu = true, HasNet = true, HasCpuTotal = true, Gpu = 88, GpuTempMax = 71, VramMax = 7000, SharedMax = 150,
                    Main = main, MainFull = mainFull, CpuTotal = main * 0.6, RamFreeMin = 9500, NetMs = ping, NetLossPct = loss, BoxLossPct = loss * 0.8, NetHigh = loss * 2 };
                g.End = g.Start.AddMinutes(minutes);
                for (int k = 0; k < lags; k++) g.Verdicts.Add(k % 2 == 0 ? "net" : "pc");
                return g;
            };
            history = new List<GameSession> { s("Rust", 0, 95, 61, 2, 17, 0, 0), s("Rust", 1, 140, 63, 3, 18, 0.1, 1), s("cs2", 1, 48, 44, 0, 9, 0, 0),
                s("Rust", 3, 120, 66, 6, 31, 2.4, 4), s("Rust", 4, 75, 64, 5, 29, 1.9, 3), s("Factorio", 5, 210, 38, 0, 0, 0, 0) };
            markers = new List<LagMarker> { new LagMarker { When = now.AddDays(-2), Text = "Câble Ethernet au lieu du Wi-Fi" } };
            shortCount = 14;
            cmpGame = "Rust";
            RenderHistory();
        }
    }
}
