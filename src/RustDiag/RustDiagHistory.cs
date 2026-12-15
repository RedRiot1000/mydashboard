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
        string openSheet;                                                   // la partie dont la fiche est ouverte (clé)
        readonly Dictionary<string, GameSheet> sheets = new Dictionary<string, GameSheet>();
        static string SheetKey(GameSession g) { return g.Game + "|" + g.Start.Ticks; }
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
            Task.Run(() => { int n; var l = LagHistory.All(out n); try { Sheets.AttachServers(l, TraficApp.GameNet.Load()); } catch { } return new KeyValuePair<int, List<GameSession>>(n, l); })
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
            if (history.Count > 0) historyBox.Children.Add(OverviewCard());   // d'abord la vue de haut, puis le détail partie par partie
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
                    var mt = RUi.Text((m.Auto ? "Repère automatique : " : "Repère : ") + m.Text + "  ·  " + When(m.When), 12.5, "Text", FontWeights.SemiBold);
                    mt.Foreground = RUi.Color("#A78BFA"); mt.Margin = new Thickness(8, 0, 0, 0);
                    mr.Children.Add(mt);
                    p.Children.Add(mr);
                    // ce que ça a donné sur les parties d'après, dès qu'il y en a une
                    int ev;
                    var effect = AutoMarks.Effect(m, history, out ev);
                    if (effect != null)
                    {
                        var et = RUi.Text(effect, 12, "Faint");
                        et.Margin = new Thickness(21, 2, 0, 0);
                        if (ev != 0) et.Foreground = RUi.Color(ev > 0 ? "#34D399" : "#F87171");
                        p.Children.Add(et);
                    }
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
            if (!g.NoMain) bits.Add("fil principal " + g.Main.ToString("0", Fr) + " %" + (g.MainFull >= 1 ? " (saturé " + g.MainFull.ToString("0", Fr) + " % du temps)" : ""));
            if (g.HasCpuTotal) bits.Add("processeur " + g.CpuTotal.ToString("0", Fr) + " %");
            if (g.HasGpu) bits.Add("carte graphique " + g.Gpu.ToString("0", Fr) + " %" + (g.GpuTempMax > 0 ? ", " + g.GpuTempMax.ToString("0", Fr) + " °C au plus" : "") + (g.SharedMax >= 500 ? ", mémoire vidéo débordée (" + g.SharedMax.ToString("0", Fr) + " Mo)" : ""));
            bits.Add("RAM libre " + (g.RamFreeMin / 1024).ToString("0.0", Fr) + " Go au plus bas");
            if (!string.IsNullOrEmpty(g.Server)) bits.Add("serveur " + g.Server);
            if (g.HasNet) bits.Add("ping " + g.NetMs.ToString("0", Fr) + " ms" + (g.NetLossPct > 0 ? ", pertes " + g.NetLossPct.ToString("0.0", Fr) + " %" : ""));
            row.Children.Add(RUi.Text(string.Join("  ·  ", bits), 11.5, "Faint"));
            string key = SheetKey(g);
            bool isOpen = openSheet == key;
            var link = MyDashboard.Ui.Button("Link", isOpen ? "Fermer la fiche" : "Fiche de la partie", () => ToggleSheet(g));
            link.HorizontalAlignment = HorizontalAlignment.Left; link.Margin = new Thickness(0, 2, 0, 0);
            row.Children.Add(link);
            if (isOpen) row.Children.Add(SheetView(g));
            return row;
        }

        void ToggleSheet(GameSession g)
        {
            string key = SheetKey(g);
            if (openSheet == key) { openSheet = null; RenderHistory(); return; }
            openSheet = key;
            RenderHistory();
            if (sheets.ContainsKey(key) || still) return;
            var marks = markers.ToList();
            Task.Run(() => Sheets.Build(g, marks)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (t.IsFaulted) return;
                sheets[key] = t.Result;
                if (openSheet == key) RenderHistory();
            })));
        }

        /// <summary>La fiche d'une partie : bilan, frise de toute la partie, lags un par un, autres programmes sur la connexion.</summary>
        UIElement SheetView(GameSession g)
        {
            var box = new StackPanel { Margin = new Thickness(0, 8, 0, 4) };
            var frame = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 12, 14, 12), Background = RUi.Color("#0DFFFFFF"), Child = box };
            GameSheet sh;
            if (!sheets.TryGetValue(SheetKey(g), out sh)) { box.Children.Add(RUi.Text("Lecture de la partie…", 12.5, "Faint")); return frame; }

            var sum = RUi.Text(Sheets.Summary(sh), 13.5, "Text", FontWeights.SemiBold);
            sum.TextWrapping = TextWrapping.Wrap;
            box.Children.Add(sum);

            if (sh.Samples.Count > 1)
            {
                var legend = new WrapPanel { Margin = new Thickness(0, 10, 0, 2) };
                Action<string, string> leg = (color, label) =>
                {
                    var dot = new Border { Width = 12, Height = 3, CornerRadius = new CornerRadius(1.5), Background = RUi.Color(color), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
                    var tx = RUi.Text(label, 11.5, "SubText"); tx.Margin = new Thickness(0, 0, 16, 0);
                    legend.Children.Add(dot); legend.Children.Add(tx);
                };
                leg(Chart.Colors[0], "Carte graphique"); leg(Chart.Colors[1], "Fil principal du jeu"); leg(Chart.Colors[2], "Mémoire vidéo");
                if (sh.CpuTemp.Count > 1) leg(Chart.TempColor, "Température du processeur (°C)");
                leg("#EF4444", "Lag signalé"); leg("#F87171", "Ping perdu");
                box.Children.Add(legend);
                box.Children.Add(new Chart { Height = 150, Whole = true, Samples = sh.Samples, Drops = sh.Drops, Temp = sh.CpuTemp });
            }

            var lags = Sheets.LagLines(sh);
            if (lags.Count > 0)
            {
                var h = RUi.Text("Les lags, un par un", 12.5, "SubText", FontWeights.SemiBold); h.Margin = new Thickness(0, 10, 0, 2);
                box.Children.Add(h);
                foreach (var l in lags.Take(10)) box.Children.Add(RUi.Text(l, 12.5, "SubText"));
                if (lags.Count > 10) box.Children.Add(RUi.Text("… et " + (lags.Count - 10) + " de plus", 12, "Faint"));
                var cause = Sheets.MainCause(sh);
                if (cause != null) { var ct = RUi.Text(cause, 12.5, "Text"); ct.TextWrapping = TextWrapping.Wrap; ct.Margin = new Thickness(0, 6, 0, 0); ct.Foreground = RUi.Color("#FBBF24"); box.Children.Add(ct); }
            }

            var srvLine = Sheets.ServerLine(sh);
            if (srvLine != null) { var st = RUi.Text(srvLine, 12.5, "SubText"); st.Margin = new Thickness(0, 10, 0, 0); box.Children.Add(st); }
            var h2 = RUi.Text("Les autres programmes sur la connexion", 12.5, "SubText", FontWeights.SemiBold); h2.Margin = new Thickness(0, 10, 0, 2);
            box.Children.Add(h2);
            var nets = Sheets.NetLines(sh);
            if (sh.Net == null) box.Children.Add(RUi.Text("Trafic réseau n'a pas suivi cette partie (sa surveillance n'était pas activée, ou la partie est trop ancienne : il garde les 30 dernières).", 12, "Faint"));
            else if (nets.Count == 0) box.Children.Add(RUi.Text("Aucun autre programme n'a échangé plus d'1 Mo pendant la partie.", 12, "Faint"));
            else foreach (var l in nets) box.Children.Add(RUi.Text(l, 12.5, "SubText"));
            if (sh.CpuTemp.Count == 0) { var nt = RUi.Text("Température du processeur : pas de suivi pendant cette partie (Mon PC › suivi des températures, démarrage automatique en jeu).", 12, "Faint"); nt.Margin = new Thickness(0, 8, 0, 0); nt.TextWrapping = TextWrapping.Wrap; box.Children.Add(nt); }
            return frame;
        }

        string ovGame;   // jeu de la vue d'ensemble

        /// <summary>Toutes les parties d'un jeu vues de haut : total, tendance par semaine, moments où ça lag, causes qui reviennent.</summary>
        UIElement OverviewCard()
        {
            var p = new StackPanel();
            p.Children.Add(RUi.Text("Vue d'ensemble par jeu", 15, "Text", FontWeights.SemiBold));
            var games = history.GroupBy(g => g.Game).OrderByDescending(x => x.Sum(g => g.Minutes)).Select(x => x.Key).ToList();
            if (ovGame == null || !games.Contains(ovGame)) ovGame = games[0];
            var chips = Chips("lag-ov", games.Take(8).Select(x => new[] { x, x }).ToArray(), ovGame, v => { ovGame = v; RenderHistory(); });
            chips.Margin = new Thickness(0, 8, 0, 4);
            p.Children.Add(chips);
            var o = Overviews.Build(ovGame, history, DateTime.Now);
            var head = RUi.Text(Overviews.Headline(o), 14, "Text", FontWeights.SemiBold); head.TextWrapping = TextWrapping.Wrap;
            p.Children.Add(head);
            var origin = Overviews.Origin(o);
            if (origin != null) p.Children.Add(RUi.Text(origin, 12.5, "SubText"));
            int tv;
            var trend = Overviews.Trend(o, out tv);
            if (trend != null) { var tt = RUi.Text(trend, 12.5, "SubText", FontWeights.SemiBold); if (tv != 0) tt.Foreground = RUi.Color(tv > 0 ? "#34D399" : "#F87171"); tt.Margin = new Thickness(0, 4, 0, 0); p.Children.Add(tt); }
            var worst = Overviews.WorstMoment(o);
            if (worst != null) { var wt = RUi.Text(worst, 12.5, "SubText", FontWeights.SemiBold); wt.Foreground = RUi.Color("#FBBF24"); wt.Margin = new Thickness(0, 4, 0, 0); p.Children.Add(wt); }

            // lags par heure, semaine par semaine
            var wl = RUi.Text("Lags signalés par heure de jeu, semaine par semaine", 12, "Faint"); wl.Margin = new Thickness(0, 12, 0, 4);
            p.Children.Add(wl);
            p.Children.Add(Bars(o.Weeks, 8, 64, s => s.Label));
            // moments de la journée, semaine / week-end
            var ml = RUi.Text("Selon le moment", 12, "Faint"); ml.Margin = new Thickness(0, 12, 0, 4);
            p.Children.Add(ml);
            var short4 = new[] { "nuit", "matin", "après-midi", "soirée" };
            var slots = o.Moments.Select((s, i) => new OverviewSlot { Label = short4[i], Hours = s.Hours, Lags = s.Lags }).ToList();
            slots.Add(new OverviewSlot { Label = "semaine", Hours = o.Week.Hours, Lags = o.Week.Lags });
            slots.Add(new OverviewSlot { Label = "week-end", Hours = o.Weekend.Hours, Lags = o.Weekend.Lags });
            p.Children.Add(Bars(slots, 6, 48, s => s.Label));

            if (o.Servers.Count > 0)
            {
                var sl = RUi.Text("Par serveur", 12.5, "SubText", FontWeights.SemiBold); sl.Margin = new Thickness(0, 12, 0, 2);
                p.Children.Add(sl);
                foreach (var s in Overviews.ServerLines(o)) p.Children.Add(RUi.Text(s, 12.5, "SubText"));
                var ws = Overviews.WorstServer(o);
                if (ws != null) { var wst = RUi.Text(ws, 12.5, "SubText", FontWeights.SemiBold); wst.Foreground = RUi.Color("#FBBF24"); wst.Margin = new Thickness(0, 4, 0, 0); p.Children.Add(wst); }
            }
            if (o.Causes.Count > 0)
            {
                var cl = RUi.Text("Les causes qui reviennent", 12.5, "SubText", FontWeights.SemiBold); cl.Margin = new Thickness(0, 12, 0, 2);
                p.Children.Add(cl);
                foreach (var c in o.Causes) p.Children.Add(RUi.Text(c.Value + " fois  —  " + c.Key, 12.5, "SubText"));
            }
            return RUi.Card(p, new Thickness(0, 0, 0, 14));
        }

        /// <summary>Petites barres : hauteur = lags par heure ; une tranche trop peu jouée est grisée.</summary>
        UIElement Bars(List<OverviewSlot> slots, int columns, double height, Func<OverviewSlot, string> label)
        {
            var grid = new Grid();
            double max = Math.Max(0.5, slots.Where(s => s.Hours >= 0.5).Select(s => s.PerHour).DefaultIfEmpty(0).Max());
            for (int i = 0; i < slots.Count; i++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                var s = slots[i];
                bool played = s.Hours >= 0.5;
                var col = new StackPanel { Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Bottom };
                var val = RUi.Text(played ? s.PerHour.ToString("0.0", Fr) : "—", 11.5, played ? "SubText" : "Faint", FontWeights.SemiBold);
                val.HorizontalAlignment = HorizontalAlignment.Center;
                col.Children.Add(val);
                col.Children.Add(new Border
                {
                    Height = played ? Math.Max(3, s.PerHour / max * height) : 3, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 2, 0, 3),
                    Background = RUi.Color(!played ? "#22FFFFFF" : s.Lags == 0 ? "#34D399" : s.Hours < Overviews.MinHours ? "#66FBBF24" : "#FBBF24")
                });
                var lb = RUi.Text(label(s), 11, "Faint"); lb.HorizontalAlignment = HorizontalAlignment.Center;
                col.Children.Add(lb);
                var hrs = RUi.Text(played ? LagHistory.Duration(s.Hours * 60) : "pas joué", 10.5, "Faint"); hrs.HorizontalAlignment = HorizontalAlignment.Center;
                col.Children.Add(hrs);
                Grid.SetColumn(col, i);
                grid.Children.Add(col);
            }
            return grid;
        }

        UIElement CompareCard()
        {
            var p = new StackPanel();
            p.Children.Add(RUi.Text("Avant / après un changement", 15, "Text", FontWeights.SemiBold));
            p.Children.Add(RUi.Text("Un nouveau pilote graphique ou réseau, une mise à jour de Windows ou du jeu : le repère se pose tout seul au début de la partie suivante. Pour le reste (un réglage, le passage au câble), pose-le toi-même. Les parties d'avant et d'après sont comparées, jeu par jeu.", 12, "Faint"));

            // poser un repère
            var addRow = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var field = new TextBox { Margin = new Thickness(0) };
            field.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            field.ToolTip = "Ce que tu as changé (ex. nouveau pilote NVIDIA, Wi-Fi → câble, ombres en bas)";
            Action add = () =>
            {
                var tx = field.Text.Trim(); if (tx.Length == 0 || still) return;
                var nm = LagHistory.NewMarker(tx, DateTime.Now);
                try { LagHistory.AddMarker(nm); markers = LagHistory.Markers(); } catch { markers.Insert(0, nm); }
                cmpPoint = nm.When.Ticks.ToString();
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
                var del = MyDashboard.Ui.Button("Link", "Retirer", () =>
                {
                    markers.Remove(mm);
                    if (!still) try { LagHistory.RemoveMarker(mm); markers = LagHistory.Markers(); } catch { }
                    RenderHistory();
                });
                DockPanel.SetDock(del, Dock.Right); r.Children.Add(del);
                r.Children.Add(RUi.Text(When(m.When) + "  ·  " + m.Text + (m.Auto ? "  (automatique)" : ""), 12.5, "SubText"));
                p.Children.Add(r);
            }

            // jeu et point de comparaison
            var games = history.GroupBy(g => g.Game).OrderByDescending(x => x.Max(g => g.Start)).Select(x => x.Key).ToList();
            if (games.Count == 0) return RUi.Card(p, new Thickness(0, 0, 0, 14));
            if (cmpGame == null || !games.Contains(cmpGame)) cmpGame = games[0];
            var points = new List<string[]> { new[] { "last", "Dernière partie / les 5 d'avant" } };
            // un repère « mise à jour de tel jeu » ne sert qu'à ce jeu
            points.AddRange(markers.Where(m => m.Game == null || m.Game == cmpGame).Take(5).Select(m => new[] { m.When.Ticks.ToString(), "Repère « " + (m.Text.Length > 28 ? m.Text.Substring(0, 28) + "…" : m.Text) + " »" }));
            if (cmpPoint == null || !points.Any(x => x[0] == cmpPoint)) cmpPoint = points.Count > 1 ? points[1][0] : "last";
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
                for (int k = 0; k < lags; k++)
                {
                    g.Verdicts.Add(k % 2 == 0 ? "net" : "pc");
                    g.LagTimes.Add(g.Start.AddMinutes(20 + 25 * k));
                    g.Causes.Add(k % 2 == 0 ? "Ta connexion Internet a coupé" : "Le processeur n'arrivait plus à suivre le jeu");
                }
                return g;
            };
            history = new List<GameSession> { s("Rust", 0, 95, 61, 2, 17, 0, 0), s("Rust", 1, 140, 63, 3, 18, 0.1, 1), s("cs2", 1, 48, 44, 0, 9, 0, 0),
                s("Rust", 3, 120, 66, 6, 31, 2.4, 4), s("Rust", 4, 75, 64, 5, 29, 1.9, 3), s("Factorio", 5, 210, 38, 0, 0, 0, 0) };
            history.AddRange(new[] { s("Rust", 9, 130, 65, 5, 30, 2.1, 4), s("Rust", 12, 100, 66, 6, 32, 2.6, 3), s("Rust", 17, 150, 64, 4, 30, 2.0, 5), s("Rust", 24, 110, 65, 5, 31, 2.2, 3), s("Rust", 33, 90, 63, 4, 29, 1.8, 2) });
            markers = new List<LagMarker> { new LagMarker { When = now.AddDays(-2), Text = "Câble Ethernet au lieu du Wi-Fi" },
                new LagMarker { When = now.AddDays(-0.5), Text = "Pilote graphique 560.94 → 566.36 (NVIDIA GeForce RTX 3070)", Auto = true } };
            shortCount = 14;
            cmpGame = "Rust";
            var dg = history[3];
            var rnd = new Random(5);
            var ds = new List<Sample>();
            for (int k = 0; k < 2400; k++)
            {
                bool bad = (k > 700 && k < 730) || (k > 1500 && k < 1540) || (k > 1900 && k < 1925);
                ds.Add(new Sample { Time = dg.Start.AddSeconds(3 * k), HasGpu = true, Gpu = (bad ? 58 : 90) + rnd.Next(6), Main = (bad ? 92 : 62) + rnd.Next(6), VramMo = 7000 + rnd.Next(200), VramTotalMo = 8192,
                    NetMs = 30, NetLost = k > 1505 && k < 1512 ? 1 : 0, HasNet = true });
            }
            var dd = new List<Drop>();
            foreach (var at in new[] { 715, 1520, 1912 })
            {
                var d0 = new Drop { Start = dg.Start.AddSeconds(3 * at - 20), End = dg.Start.AddSeconds(3 * at + 25) };
                bool net0 = at == 1520;
                d0.Findings.Add(new Finding { Score = 80, Net = net0, Title = net0 ? "Ta connexion Internet a coupé" : "Le processeur n'arrivait plus à suivre le jeu",
                    Detail = net0 ? "" : "Le fil principal du jeu était à 95 % et la carte graphique attendait. Baisse la distance d'affichage." });
                dd.Add(d0);
            }
            var dsh = new GameSheet { S = dg, Samples = ds, Drops = dd };
            dsh.Net = new TraficApp.GameNetLog { Game = "Rust", Start = dg.Start, End = dg.End, GameDown = 90L << 20, GameUp = 30L << 20 };
            dsh.Net.Others.Add(new TraficApp.NetProc { Name = "steam", Desc = "Steam", TotDown = 343L << 20, TotUp = 2L << 20, Down = 2.1 * 1048576 });
            dsh.Net.Others.Add(new TraficApp.NetProc { Name = "Discord", TotDown = 9L << 20, TotUp = 8L << 20, Down = 60000 });
            for (int k = 0; k < 240; k++) dsh.CpuTemp.Add(new KeyValuePair<DateTime, double>(dg.Start.AddSeconds(30 * k), 64 + 10 * Math.Sin(k / 18.0) + rnd.Next(3)));
            dsh.Changes.Add(new LagMarker { Auto = true, Text = "Mise à jour de Rust" });
            dsh.Line = new TraficApp.GSession { Game = "Rust", Server = "51.38.112.47", Start = dg.Start, End = dg.End };
            for (int k = 0; k < 7200; k++) { bool dl = k > 4540 && k < 4600; dsh.Line.Load.Add(dl ? 2600 + rnd.Next(400) : 110 + rnd.Next(60)); dsh.Line.Srv.Add(dl ? 140 + rnd.Next(60) : 28 + rnd.Next(8)); }
            dsh.Line.Spikes.Add(new TraficApp.GSpike { At = 4550, Seconds = 30, Procs = new List<string> { "Steam 2,6 Mo/s" } });
            foreach (var hg in history.Where(x => x.Game == "Rust")) hg.Server = hg.Lags >= 3 ? "51.38.112.47" : "92.222.14.9";
            sheets[SheetKey(dg)] = dsh;
            openSheet = SheetKey(dg);
            RenderHistory();
        }
    }
}
