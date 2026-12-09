using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MyDashboard.MonPcApp;

namespace MyDashboard.ServeursApp
{
    /// <summary>Page Serveurs : déplacer / dupliquer, alertes, accès des potes, suivi, historique des joueurs, mondes, Rust.</summary>
    public partial class ServeursPage
    {
        static readonly CultureInfo Fr = new CultureInfo("fr-FR");
        static readonly Dictionary<string, ReachResult> lastReach = new Dictionary<string, ReachResult>();

        static string Cap(string s) { return string.IsNullOrEmpty(s) ? s : s.Substring(0, 1).ToUpper() + s.Substring(1); }

        /// <summary>Travail en fond avec un texte d'état (null = réussi).</summary>
        void Job(TextBlock status, string busy, Func<string> work, string ok, Action after)
        {
            status.Text = busy; status.Foreground = Ui.Res("SubText"); status.Visibility = Visibility.Visible;
            Task.Run(() => { try { return work(); } catch (Exception ex) { return ex.Message; } })
                .ContinueWith(x => Dispatcher.BeginInvoke(new Action(() =>
                {
                    status.Text = x.Result == null ? ok : Cap(x.Result.TrimEnd('.')) + ".";
                    status.Foreground = new SolidColorBrush(x.Result == null ? Green : Amber);
                    if (after != null) after();
                })));
        }

        static TextBlock StatusText()
        {
            var t = Ui.Text("", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 8, 0, 0));
            t.Visibility = Visibility.Collapsed;
            return t;
        }

        static Border Banner(string glyph, string text, Color c, params Button[] btns)
        {
            var dp = new DockPanel();
            var bp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var b in btns) if (b != null) { b.Margin = new Thickness(8, 0, 0, 0); bp.Children.Add(b); }
            DockPanel.SetDock(bp, Dock.Right); dp.Children.Add(bp);
            var ic = Ui.Icon(glyph, 16); ic.Foreground = new SolidColorBrush(c); ic.Margin = new Thickness(0, 1, 11, 0); ic.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(ic, Dock.Left); dp.Children.Add(ic);
            var t = Ui.Text(text, 12.5, FontWeights.SemiBold, "Text", new Thickness(0)); t.VerticalAlignment = VerticalAlignment.Center;
            dp.Children.Add(t);
            return new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0x22, c.R, c.G, c.B)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x70, c.R, c.G, c.B)),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 12, 10), Margin = new Thickness(0, 0, 0, 10), Child = dp
            };
        }

        static Border CardOf(UIElement body) { var c = Ui.Card(body, new Thickness(18, 14, 18, 16)); c.Margin = new Thickness(0, 12, 0, 0); return c; }

        static DockPanel CardHead(string title, string sub, UIElement right)
        {
            var head = new DockPanel();
            if (right != null) { DockPanel.SetDock(right, Dock.Right); head.Children.Add(right); }
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text(title, 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            if (sub != null) sp.Children.Add(Ui.Text(sub, 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0)));
            head.Children.Add(sp);
            return head;
        }

        static string Ago(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalMinutes < 2) return "à l'instant";
            if (t.Date == DateTime.Today) return "aujourd'hui à " + t.ToString("HH:mm");
            if (t.Date == DateTime.Today.AddDays(-1)) return "hier à " + t.ToString("HH:mm");
            if (d.TotalDays < 7) return t.ToString("dddd", Fr) + " à " + t.ToString("HH:mm");
            return "le " + t.ToString("dd/MM/yyyy");
        }

        static bool DiskFailing(string dir) { string v; try { return Watch.DiskLevel(dir, out v) == 2; } catch { return false; } }

        static bool Stopped(Runtime r) { return r.State == ServerState.Stopped || r.State == ServerState.Crashed || r.State == ServerState.NotInstalled; }

        // ================================================================== alertes en haut de la page d'un serveur

        UIElement Alerts(ServerEntry e, GameDef g, out Action refresh)
        {
            var box = new StackPanel();
            bool asked = false;
            refresh = null;
            Action rf = null;
            rf = () =>
            {
                box.Children.Clear();
                var r = Servers.Rt(e.Id);
                string verdict;
                int lvl = Watch.DiskLevel(e.Dir, out verdict);
                if (lvl < 0 && !asked && !still)
                {
                    asked = true;
                    var all = Servers.Data.Servers.ToList();
                    Task.Run(() => { try { Watch.CheckHealth(all); } catch { } }).ContinueWith(x => Dispatcher.BeginInvoke(new Action(() => rf())));
                }
                if (lvl == 2)
                {
                    var mv = Ui.Button("Primary", Ui.IconLabel("\uE8DE", "Déplacer…"), () => ShowMove(e.Id)); mv.IsEnabled = !still;
                    box.Children.Add(Banner("\uE7BA", "Le disque " + Mover.Drive(e.Dir) + " de ce serveur va lâcher" + (string.IsNullOrEmpty(verdict) ? "" : " (" + verdict.TrimEnd('.') + ")")
                        + ". Déplace le serveur sur un autre disque avant de perdre le monde.", Red, mv));
                }
                long free = Servers.FreeBytes(e.Dir);
                if (free >= 0 && free < (5L << 30))
                    box.Children.Add(Banner("\uE7BA", "Plus que " + Servers.Gb(free) + " de libre sur " + Mover.Drive(e.Dir) + " : un serveur qui ne peut plus écrire abîme sa sauvegarde.", Amber));
                if (Watch.UpdateAvailable(e))
                {
                    Button up = null;
                    if (Stopped(r) && r.State != ServerState.NotInstalled) { up = Ui.Button("Primary", Ui.IconLabel("\uE896", "Mettre à jour"), () => DoInstall(e)); up.IsEnabled = !still; }
                    box.Children.Add(Banner("\uE896", "Mise à jour disponible (version " + e.LatestBuild + ", le serveur a la " + e.Build + ")."
                        + (up == null ? " Arrête le serveur pour le mettre à jour : sinon tes potes à jour seront refusés." : " Tes potes à jour seront refusés tant que le serveur ne l'est pas."), Amber, up));
                }
                var old = (e.OldDirs ?? new List<string>()).Where(Directory.Exists).ToList();
                if (old.Count > 0)
                {
                    var bin = Ui.Button("Ghost", Ui.IconLabel("\uE74D", "Mettre à la corbeille"), () =>
                    {
                        if (MessageBox.Show(Window.GetWindow(this), "Mettre à la corbeille l'ancien emplacement de " + e.Name + " ?\n\n" + string.Join("\n", old)
                            + "\n\nLe serveur tourne maintenant depuis " + e.Dir + ". Tant que la corbeille n'est pas vidée, tu peux encore le récupérer.",
                            "Serveurs", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                        var st = StatusText(); box.Children.Add(st);
                        Job(st, "Mise à la corbeille…", () => Mover.RecycleOld(e), "Ancien emplacement mis à la corbeille.", rf);
                    });
                    bin.IsEnabled = !still;
                    box.Children.Add(Banner("\uE8B7", "L'ancien emplacement est gardé au cas où : " + string.Join(" · ", old) + ".", Blue, bin));
                }
            };
            refresh = rf;
            rf();
            return box;
        }

        /// <summary>Bandeau de la liste : serveurs sur un disque qui lâche, mises à jour.</summary>
        UIElement ListAlerts(List<ServerEntry> list)
        {
            var box = new StackPanel();
            var failing = list.Where(e => { string v; return Watch.DiskLevel(e.Dir, out v) == 2; }).ToList();
            if (failing.Count > 0)
                box.Children.Add(Banner("\uE7BA", "Disque qui va lâcher : " + string.Join(", ", failing.Select(e => e.Name + " (" + Mover.Drive(e.Dir) + ")"))
                    + ". Ouvre le serveur et clique « Déplacer… » pour le mettre sur un autre disque.", Red));
            var upd = list.Where(Watch.UpdateAvailable).ToList();
            if (upd.Count > 0)
                box.Children.Add(Banner("\uE896", "Mise à jour disponible pour " + string.Join(", ", upd.Select(e => e.Name)) + ".", Amber));
            return box;
        }

        // ================================================================== mes potes peuvent entrer ?

        UIElement ReachCard(ServerEntry e, GameDef g)
        {
            var sp = new StackPanel();
            var go = Ui.Button("Primary", Ui.IconLabel("\uE9D9", "Vérifier"), null);
            go.IsEnabled = !still;
            sp.Children.Add(CardHead("Mes potes peuvent entrer ?", "Tout ce qui peut les bloquer, vérifié depuis ce PC : serveur, pare-feu, box, Steam. Rien n'est modifié.", go));
            var verdict = Ui.Text("", 15, FontWeights.Bold, "Text", new Thickness(0, 12, 0, 4));
            var steps = new StackPanel();
            var when = Ui.Text("", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 4, 0, 0));
            sp.Children.Add(verdict); sp.Children.Add(steps); sp.Children.Add(when);

            Action<ReachResult> show = res =>
            {
                steps.Children.Clear();
                if (res == null) { verdict.Visibility = Visibility.Collapsed; when.Text = "Clique « Vérifier » (une dizaine de secondes)."; return; }
                verdict.Visibility = Visibility.Visible;
                verdict.Text = res.Verdict;
                verdict.Foreground = new SolidColorBrush(res.Tone == 0 ? Green : res.Tone == 1 ? Amber : Red);
                foreach (var s in res.Steps)
                {
                    var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
                    Color c = s.Tone == 0 ? Green : s.Tone == 1 ? Amber : s.Tone == 2 ? Red : Grey;
                    var ic = Ui.Icon(s.Tone == 0 ? "\uE73E" : s.Tone == 1 ? "\uE7BA" : s.Tone == 2 ? "\uE711" : "\uE9CE", 13);
                    ic.Foreground = new SolidColorBrush(c); ic.Margin = new Thickness(0, 2, 10, 0); ic.VerticalAlignment = VerticalAlignment.Top;
                    DockPanel.SetDock(ic, Dock.Left); row.Children.Add(ic);
                    Button fix = null;
                    if (s.Fix == "start") fix = Ui.Button("Ghost", Ui.IconLabel("\uE768", "Démarrer"), () => DoStart(e));
                    else if (s.Fix == "update" && Stopped(Servers.Rt(e.Id))) fix = Ui.Button("Ghost", Ui.IconLabel("\uE896", "Mettre à jour"), () => DoInstall(e));
                    if (fix != null) { fix.IsEnabled = !still; fix.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(fix, Dock.Right); row.Children.Add(fix); }
                    var tx = new StackPanel();
                    tx.Children.Add(Ui.Text(s.Title, 13, FontWeights.SemiBold, "Text", new Thickness(0)));
                    if (!string.IsNullOrEmpty(s.Detail)) tx.Children.Add(Ui.Text(s.Detail, 12, FontWeights.Normal, "SubText", new Thickness(0, 1, 0, 0)));
                    row.Children.Add(tx);
                    steps.Children.Add(row);
                }
                when.Text = "Vérifié à " + res.When.ToString("HH:mm") + ". Le seul test sûr à 100 % reste un pote qui essaie.";
            };
            go.Click += (s, ev) =>
            {
                go.IsEnabled = false; verdict.Visibility = Visibility.Visible; verdict.Text = "Vérification en cours…"; verdict.Foreground = Ui.Res("SubText"); steps.Children.Clear(); when.Text = "";
                Task.Run(() => { try { return Reach.Check(e); } catch (Exception ex) { var r = new ReachResult { Verdict = "Vérification impossible : " + ex.Message, Tone = 1 }; return r; } })
                    .ContinueWith(x => Dispatcher.BeginInvoke(new Action(() => { lock (lastReach) lastReach[e.Id] = x.Result; show(x.Result); go.IsEnabled = true; })));
            };
            ReachResult last; lock (lastReach) lastReach.TryGetValue(e.Id, out last);
            if (last == null && still && Environment.GetEnvironmentVariable("MYDASHBOARD_DEMO_JOUEURS") != null)
            {
                last = new ReachResult { Verdict = "Oui, tes potes peuvent entrer.", Tone = 0 };
                last.Steps.Add(new ReachStep(0, "Le serveur est en ligne", "Depuis 20:41."));
                last.Steps.Add(new ReachStep(0, "Il écoute ses ports sur ce PC", "2456 UDP, 2457 UDP"));
                last.Steps.Add(new ReachStep(0, "Pare-feu de Windows réglé", "Une règle laisse entrer les joueurs vers ce serveur."));
                last.Steps.Add(new ReachStep(0, "Ports ouverts sur la box", "Ils vont bien vers ce PC (192.168.1.20)."));
                last.Steps.Add(new ReachStep(3, "Pas de réponse sur ton adresse publique depuis ce PC", "Beaucoup de box ne renvoient pas vers la maison : ce n'est pas forcément un problème."));
                last.Steps.Add(new ReachStep(0, "Steam voit ton serveur", "Il est dans la liste de Steam à ton adresse."));
            }
            show(last);
            return CardOf(sp);
        }

        // ================================================================== suivi des ressources

        UIElement StatsCard(ServerEntry e, out Action tick)
        {
            var sp = new StackPanel();
            double hours = 24;
            var chips = Chips("st-" + e.Id, new[] { new[] { "6", "6 h" }, new[] { "24", "24 h" }, new[] { "168", "7 jours" } }, "24", null);
            chips.Margin = new Thickness(0, 0, -8, -8);
            sp.Children.Add(CardHead("Suivi des ressources", "Ce que le serveur prend au PC, relevé chaque minute quand il tourne (8 jours gardés).", chips));
            var sum = Ui.Text("", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 10, 0, 6));
            sp.Children.Add(sum);
            var cpu = new LineChart { Unit = "%", MinY = 0, MaxY = 25, Step = 5, Height = 150 };
            var ram = new LineChart { Unit = "Go", MinY = 0, MaxY = 2, Step = 0.5, Height = 150 };
            var pl = new LineChart { Unit = "joueurs", MinY = 0, MaxY = 4, Step = 1, Height = 120 };
            var plTitle = Ui.Text("Joueurs connectés", 12, FontWeights.SemiBold, "FaintText", new Thickness(0, 8, 0, 2));
            sp.Children.Add(Ui.Text("Processeur (part de tout le processeur)", 12, FontWeights.SemiBold, "FaintText", new Thickness(0, 4, 0, 2)));
            sp.Children.Add(cpu);
            sp.Children.Add(Ui.Text("Mémoire", 12, FontWeights.SemiBold, "FaintText", new Thickness(0, 8, 0, 2)));
            sp.Children.Add(ram);
            sp.Children.Add(plTitle); sp.Children.Add(pl);
            sp.Children.Add(Ui.Text("Si ton PC sature (processeur à fond ou mémoire pleine) pendant que tu joues à autre chose, la cloche te prévient et te dit quel serveur pèse le plus.",
                12, FontWeights.Normal, "FaintText", new Thickness(0, 10, 0, 0)));

            DateTime loaded = DateTime.MinValue;
            Action load = () =>
            {
                loaded = DateTime.Now;
                var pts = Watch.Load(e, hours);
                if (pts.Count == 0 && still && Environment.GetEnvironmentVariable("MYDASHBOARD_DEMO_JOUEURS") != null)
                {
                    var rnd = new Random(4);
                    for (int i = 0; i < 24 * 60; i += 1)
                    {
                        var t = DateTime.Now.AddMinutes(-24 * 60 + i);
                        if (t.Hour >= 3 && t.Hour < 17) continue;
                        int p = t.Hour >= 20 || t.Hour < 1 ? 2 + rnd.Next(3) : rnd.Next(2);
                        pts.Add(new StatPoint { When = t, Cpu = 3 + p * 2.2 + rnd.NextDouble() * 2, RamGo = 2.1 + p * 0.25 + rnd.NextDouble() * 0.1, Players = p });
                    }
                }
                var start = DateTime.Now.AddHours(-hours);
                var x = pts.Select(p => (p.When - start).TotalSeconds).ToArray();
                Func<double, string> lab = t => { var d = start.AddSeconds(t); return hours > 24 ? d.ToString("ddd HH'h'", Fr) : d.ToString("HH:mm"); };
                foreach (var c in new[] { cpu, ram, pl }) { c.XLabel = lab; c.XSpan = hours * 3600; }
                cpu.SetData(x, new List<ChartSeries> { new ChartSeries { Name = "Processeur", Color = Blue, Values = pts.Select(p => p.Cpu).ToArray() } });
                ram.SetData(x, new List<ChartSeries> { new ChartSeries { Name = "Mémoire", Color = Modules.C("#A78BFA"), Values = pts.Select(p => p.RamGo).ToArray() } });
                bool hasPl = pts.Any(p => p.Players >= 0);
                pl.SetData(x, new List<ChartSeries> { new ChartSeries { Name = "Joueurs", Color = Green, Values = pts.Select(p => p.Players >= 0 ? (double)p.Players : double.NaN).ToArray() } });
                pl.Visibility = plTitle.Visibility = hasPl ? Visibility.Visible : Visibility.Collapsed;
                if (pts.Count == 0) { sum.Text = "Pas encore de relevés sur cette période : ils commencent dès que le serveur tourne."; return; }
                var up = TimeSpan.FromMinutes(pts.Count);
                var peak = pts.OrderByDescending(p => p.Cpu).First();
                var s = "Allumé environ " + Duration(up) + " sur la période  ·  processeur " + pts.Average(p => p.Cpu).ToString("0.0", Fr) + " % en moyenne (pic " + peak.Cpu.ToString("0", Fr) + " % " + Ago(peak.When) + ")"
                    + "  ·  mémoire jusqu'à " + pts.Max(p => p.RamGo).ToString("0.0", Fr) + " Go";
                if (hasPl) { var mp = pts.OrderByDescending(p => p.Players).First(); if (mp.Players > 0) s += "  ·  au plus " + mp.Players + " joueur" + (mp.Players > 1 ? "s" : "") + " ensemble (" + Ago(mp.When) + ")"; }
                sum.Text = s;
            };
            foreach (RadioButton rb in chips.Children)
            {
                var b = rb;
                rb.Checked += (s, ev) => { hours = b.Content as string == "6 h" ? 6 : b.Content as string == "7 jours" ? 168 : 24; load(); };
            }
            load();
            tick = () => { if ((DateTime.Now - loaded).TotalSeconds >= 60) load(); };
            return CardOf(sp);
        }

        // ================================================================== historique des joueurs + liste blanche

        UIElement HistoryCard(ServerEntry e, GameDef g, out Action tick)
        {
            var sp = new StackPanel();
            var head = CardHead("Historique des joueurs", null, null);
            sp.Children.Add(head);
            var body = new StackPanel();
            sp.Children.Add(body);
            string sig = null;
            Action rebuild = null;
            string how = History.HowItWorks(e);
            bool canList = Players.Def(e.Game) != null || e.Game == "valheim";

            rebuild = () =>
            {
                var h = History.Get(e);
                List<PlayerRec> recs; List<VisitRec> visits;
                lock (h) { recs = h.Players.ToList(); visits = h.Visits.ToList(); }
                if (recs.Count == 0 && still && Environment.GetEnvironmentVariable("MYDASHBOARD_DEMO_JOUEURS") != null)
                {
                    var n = DateTime.Now;
                    recs = new List<PlayerRec> {
                        new PlayerRec { Key = "76561198000000001", Name = "Scotty", First = n.AddDays(-20), Last = n, Seconds = 3600 * 41.5, Visits = 23 },
                        new PlayerRec { Key = "76561198000000002", Name = "Kévin le viking", First = n.AddDays(-18), Last = n.AddMinutes(-1), Seconds = 3600 * 27.2, Visits = 15 },
                        new PlayerRec { Key = "76561198000000003", Name = "Ragnar", First = n.AddDays(-3), Last = n.AddDays(-1).AddHours(-2), Seconds = 3600 * 5.1, Visits = 4 } };
                    visits = new List<VisitRec> {
                        new VisitRec { Key = "76561198000000003", Name = "Ragnar", Start = n.AddDays(-1).AddHours(-4), End = n.AddDays(-1).AddHours(-2) },
                        new VisitRec { Key = "76561198000000002", Name = "Kévin le viking", Start = n.AddMinutes(-95) },
                        new VisitRec { Key = "76561198000000001", Name = "Scotty", Start = n.AddMinutes(-83) } };
                }
                var online = new HashSet<string>(visits.Where(v => v.End == null).Select(v => v.Key));
                var allowed = e.Allowed ?? new List<AllowEntry>();
                string ns = recs.Count + "|" + visits.Count + "|" + string.Join(",", online) + "|" + allowed.Count + "|" + e.Whitelist + "|" + (recs.Count > 0 ? recs.Max(r => r.Last).ToString("HHmm") : "");
                if (ns == sig) return;
                sig = ns;
                body.Children.Clear();

                if (!canList)
                    body.Children.Add(Ui.Text(g.Name + " ne dit pas qui est connecté : pas d'historique possible pour ce jeu.", 12.5, FontWeights.Normal, "FaintText", new Thickness(0, 6, 0, 0)));
                else if (recs.Count == 0)
                    body.Children.Add(Ui.Text("Personne n'est encore venu depuis que MyDashboard tient l'historique. Il note chaque joueur (quand, combien de temps) tant que MyDashboard est ouvert.", 12.5, FontWeights.Normal, "FaintText", new Thickness(0, 6, 0, 0)));
                else
                {
                    body.Children.Add(Ui.Text(recs.Count + " joueur" + (recs.Count > 1 ? "s" : "") + " déjà venu" + (recs.Count > 1 ? "s" : "") + (online.Count > 0 ? "  ·  " + online.Count + " connecté" + (online.Count > 1 ? "s" : "") + " maintenant" : ""),
                        12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 6, 0, 8)));
                    foreach (var p in recs.OrderByDescending(x => online.Contains(x.Key)).ThenByDescending(x => x.Last).Take(15))
                    {
                        var pp = p;
                        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 7) };
                        if (how != null)
                        {
                            bool ok = History.Allowed(e, pp.Key, pp.Name);
                            var b = ok ? Ui.Button("Link", Ui.IconLabel("\uE711", "Retirer de la liste"), () => { History.Disallow(e, allowed.First(a => a.Key == pp.Key || string.Equals(a.Key, pp.Name, StringComparison.OrdinalIgnoreCase)).Key); rebuild(); })
                                       : Ui.Button("Ghost", Ui.IconLabel("\uE8FA", "Autoriser"), () => { History.Allow(e, pp.Key, pp.Name); rebuild(); });
                            b.IsEnabled = !still; b.VerticalAlignment = VerticalAlignment.Center;
                            DockPanel.SetDock(b, Dock.Right); row.Children.Add(b);
                        }
                        var dot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 6, 10, 0), VerticalAlignment = VerticalAlignment.Top,
                            Background = new SolidColorBrush(online.Contains(pp.Key) ? Green : Color.FromArgb(0x50, 0x94, 0xA3, 0xB8)) };
                        DockPanel.SetDock(dot, Dock.Left); row.Children.Add(dot);
                        var who = new StackPanel();
                        var nm = pp.Name ?? pp.Key;
                        who.Children.Add(Ui.Text(nm + (pp.Key != nm ? "   " : ""), 13.5, FontWeights.SemiBold, "Text", new Thickness(0)));
                        var info = (online.Contains(pp.Key) ? "connecté" : "vu " + Ago(pp.Last)) + "  ·  " + Duration(TimeSpan.FromSeconds(pp.Seconds)) + " de jeu en tout  ·  " + pp.Visits + " venue" + (pp.Visits > 1 ? "s" : "")
                            + "  ·  depuis le " + pp.First.ToString("dd/MM") + (pp.Key != nm ? "  ·  " + pp.Key : "");
                        who.Children.Add(Ui.Text(info, 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)));
                        row.Children.Add(who);
                        body.Children.Add(row);
                    }
                    if (recs.Count > 15) body.Children.Add(Ui.Text("… et " + (recs.Count - 15) + " autres.", 12, FontWeights.Normal, "FaintText", new Thickness(18, 0, 0, 0)));
                    var lastV = visits.Where(v => v.End != null).OrderByDescending(v => v.Start).Take(6).ToList();
                    if (lastV.Count > 0)
                    {
                        body.Children.Add(Ui.Text("Dernières venues", 13, FontWeights.SemiBold, "Text", new Thickness(0, 10, 0, 4)));
                        foreach (var v in lastV)
                            body.Children.Add(Ui.Text((v.Name ?? v.Key) + "   ·   " + v.Start.ToString("ddd dd/MM HH:mm", Fr) + " → " + v.End.Value.ToString("HH:mm") + " (" + Duration(v.End.Value - v.Start) + ")",
                                12, FontWeights.Normal, "SubText", new Thickness(0, 0, 0, 2)));
                    }
                }

                // liste blanche
                body.Children.Add(Ui.Text("Liste blanche", 13, FontWeights.SemiBold, "Text", new Thickness(0, 14, 0, 4)));
                if (how == null)
                {
                    body.Children.Add(Ui.Text("Pas possible avec " + g.Name + " depuis MyDashboard" + (g.HasPassword ? " : protège plutôt le serveur par un mot de passe (Réglages)." : "."), 12, FontWeights.Normal, "FaintText", new Thickness(0)));
                    return;
                }
                var tg = Ui.Toggle("Seuls les joueurs autorisés peuvent entrer", e.Whitelist, on =>
                {
                    if (on && (e.Allowed == null || e.Allowed.Count == 0))
                        Shell.Current.Toast("Ajoute d'abord des joueurs (bouton « Autoriser ») : avec une liste vide, tout le monde peut entrer", "\uE7BA");
                    History.SetWhitelist(e, on); sig = null; rebuild();
                });
                tg.IsEnabled = !still;
                body.Children.Add(tg);
                body.Children.Add(Ui.Text(how + (e.Whitelist && allowed.Count == 0 ? " La liste est vide : pour l'instant, tout le monde peut entrer." : ""), 12, FontWeights.Normal, "FaintText", new Thickness(0, 4, 0, 6)));
                foreach (var a in allowed)
                {
                    var aa = a;
                    var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                    var rm = Ui.Button("Link", Ui.IconLabel("\uE711", "Retirer"), () => { History.Disallow(e, aa.Key); rebuild(); });
                    rm.IsEnabled = !still;
                    DockPanel.SetDock(rm, Dock.Right); row.Children.Add(rm);
                    row.Children.Add(Ui.Text((aa.Name != aa.Key ? aa.Name + "   ·   " + aa.Key : aa.Key) + "   ·   ajouté le " + aa.Added.ToString("dd/MM"), 12.5, FontWeights.Normal, "SubText", new Thickness(0, 5, 0, 0)));
                    body.Children.Add(row);
                }
                var addRow = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
                var key = Field("");
                var add = Ui.Button("Ghost", Ui.IconLabel("\uE710", "Ajouter"), () =>
                {
                    var k = Catalog.Clean(key.Text).Trim();
                    if (k.Length < 2) return;
                    History.Allow(e, k, k); key.Text = ""; rebuild();
                });
                add.Margin = new Thickness(8, 0, 0, 0); add.IsEnabled = !still; key.IsEnabled = !still;
                DockPanel.SetDock(add, Dock.Right);
                addRow.Children.Add(add); addRow.Children.Add(key);
                body.Children.Add(Ui.Text(e.Game == "valheim" ? "Ajouter à la main (SteamID à 17 chiffres)" : "Ajouter à la main (pseudo exact" + (e.Game == "rust" || e.Game == "7dtd" || e.Game == "gmod" ? " ou SteamID" : "") + ")",
                    12, FontWeights.Normal, "FaintText", new Thickness(0, 6, 0, 4)));
                body.Children.Add(addRow);
            };
            rebuild();
            DateTime at = DateTime.Now;
            tick = () => { if ((DateTime.Now - at).TotalSeconds >= 5) { at = DateTime.Now; rebuild(); } };
            return CardOf(sp);
        }

        // ================================================================== plusieurs mondes

        UIElement WorldsCard(ServerEntry e, GameDef g, out Action tick)
        {
            var sp = new StackPanel();
            sp.Children.Add(CardHead("Mondes", "Garde plusieurs mondes et passe de l'un à l'autre. Ceux qui attendent sont zippés dans " + Worlds.Dir(e) + ".", null));
            var list = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            sp.Children.Add(list);
            var status = StatusText();
            Action rebuild = null;
            ServerState shownState = (ServerState)(-1);
            rebuild = () =>
            {
                list.Children.Clear();
                var r = Servers.Rt(e.Id);
                shownState = r.State;
                bool stopped = Stopped(r) && !r.Maintaining;
                var all = Worlds.List(e);
                foreach (var w in all.OrderByDescending(x => x.Name == e.CurrentWorld).ThenByDescending(x => x.LastUsed))
                {
                    var ww = w;
                    bool cur = w.Name == e.CurrentWorld;
                    var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                    var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    if (!cur)
                    {
                        var play = Ui.Button("Ghost", Ui.IconLabel("\uE768", "Jouer sur ce monde"), () =>
                        {
                            if (MessageBox.Show(Window.GetWindow(this), "Passer " + e.Name + " sur le monde « " + ww.Name + " » ?\n\nLe monde actuel (« " + e.CurrentWorld + " ») est rangé tel quel : tu pourras y revenir quand tu veux.",
                                "Serveurs", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                            Job(status, "Changement de monde…", () => Worlds.Switch(e, ww.Name), "Le serveur est sur « " + ww.Name + " ». Démarre-le pour y jouer.", rebuild);
                        });
                        play.IsEnabled = stopped && !still;
                        btns.Children.Add(play);
                        var del = Ui.Button("Link", Ui.IconLabel("\uE74D", "Supprimer"), () =>
                        {
                            if (MessageBox.Show(Window.GetWindow(this), "Mettre le monde « " + ww.Name + " » à la corbeille ?", "Serveurs", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                            var err = Worlds.Delete(e, ww.Name);
                            if (err != null) { status.Text = Cap(err) + "."; status.Foreground = new SolidColorBrush(Amber); status.Visibility = Visibility.Visible; }
                            rebuild();
                        });
                        del.IsEnabled = !still; del.Margin = new Thickness(6, 0, 0, 0);
                        btns.Children.Add(del);
                    }
                    var ren = Ui.Button("Link", Ui.IconLabel("\uE8AC", "Renommer"), null);
                    ren.IsEnabled = !still && (stopped || !cur); ren.Margin = new Thickness(6, 0, 0, 0);
                    btns.Children.Add(ren);
                    DockPanel.SetDock(btns, Dock.Right); row.Children.Add(btns);
                    var ic = Ui.Icon("\uE909", 15); ic.Foreground = new SolidColorBrush(cur ? Green : Grey); ic.Margin = new Thickness(0, 2, 10, 0); ic.VerticalAlignment = VerticalAlignment.Top;
                    DockPanel.SetDock(ic, Dock.Left); row.Children.Add(ic);
                    var who = new StackPanel();
                    var nameLine = new StackPanel { Orientation = Orientation.Horizontal };
                    nameLine.Children.Add(Ui.Text(w.Name, 13.5, FontWeights.SemiBold, "Text", new Thickness(0)));
                    if (cur) { var tag = Ui.Text("actuel", 11, FontWeights.SemiBold, null, new Thickness(8, 2, 0, 0)); tag.Foreground = new SolidColorBrush(Green); nameLine.Children.Add(tag); }
                    who.Children.Add(nameLine);
                    var info = new List<string>();
                    if (g.WorldLabel != null && !string.IsNullOrEmpty(w.Value)) info.Add(g.WorldLabel.ToLower(Fr) + " : " + w.Value);
                    if (w.Options != null && w.Options.ContainsKey("levelfile")) info.Add("carte " + Path.GetFileName(w.Options["levelfile"]));
                    else if (w.Options != null && w.Options.ContainsKey("worldsize")) info.Add("taille " + w.Options["worldsize"]);
                    info.Add(cur ? "en place" : "rangé, joué " + Ago(w.LastUsed));
                    long z = cur ? -1 : Worlds.ZipSize(e, w.Name);
                    if (z >= 0) info.Add(Maintenance.Size(z));
                    else if (!cur) info.Add("vide (monde neuf)");
                    who.Children.Add(Ui.Text(string.Join("  ·  ", info), 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)));
                    row.Children.Add(who);
                    ren.Click += (s, ev) =>
                    {
                        var box = Field(ww.Name);
                        var ok = Ui.Button("Ghost", "OK", null);
                        var edit = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
                        ok.Margin = new Thickness(8, 0, 0, 0);
                        DockPanel.SetDock(ok, Dock.Right); edit.Children.Add(ok); edit.Children.Add(box);
                        who.Children.Add(edit);
                        ren.IsEnabled = false;
                        Action doIt = () => { var err = Worlds.Rename(e, ww.Name, box.Text); if (err != null) { status.Text = Cap(err) + "."; status.Foreground = new SolidColorBrush(Amber); status.Visibility = Visibility.Visible; } rebuild(); };
                        ok.Click += (s2, ev2) => doIt();
                        box.KeyDown += (s2, ev2) => { if (ev2.Key == Key.Enter) { doIt(); ev2.Handled = true; } };
                        box.Focus(); box.SelectAll();
                    };
                    list.Children.Add(row);
                }

                // nouveau monde
                var nw = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                nw.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                nw.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                nw.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var nname = Field("Monde " + (all.Count + 1));
                var nval = Field(e.Game == "rust" ? new Random().Next(1, 2147483).ToString() : e.World ?? "");
                nval.Margin = new Thickness(8, 0, 0, 0);
                Grid.SetColumn(nval, 1);
                var create = Ui.Button("Primary", Ui.IconLabel("\uE710", "Créer et y passer"), () =>
                {
                    if (MessageBox.Show(Window.GetWindow(this), "Créer le monde « " + nname.Text.Trim() + " » et y passer ?\n\nLe monde actuel (« " + e.CurrentWorld + " ») est rangé tel quel. Au prochain démarrage, le jeu crée un monde neuf.",
                        "Serveurs", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    string n = nname.Text, v = g.WorldLabel != null ? nval.Text : null;
                    Job(status, "Création du monde…", () => Worlds.New(e, n, v, null), "Monde « " + Catalog.Clean(n) + " » prêt : démarre le serveur pour le créer.", rebuild);
                });
                create.Margin = new Thickness(8, 0, 0, 0); create.IsEnabled = stopped && !still;
                Grid.SetColumn(create, 2);
                nw.Children.Add(nname);
                if (g.WorldLabel != null) nw.Children.Add(nval); else Grid.SetColumnSpan(nname, 2);
                nw.Children.Add(create);
                list.Children.Add(Ui.Text("Nouveau monde" + (g.WorldLabel != null ? "  (nom, puis " + g.WorldLabel.ToLower(Fr) + ")" : ""), 13, FontWeights.SemiBold, "Text", new Thickness(0, 8, 0, 4)));
                list.Children.Add(nw);
                if (!stopped) list.Children.Add(Ui.Text("Arrête le serveur pour changer de monde.", 12, FontWeights.Normal, "FaintText", new Thickness(0, 6, 0, 0)));
            };
            rebuild();
            sp.Children.Add(status);
            tick = () => { var r = Servers.Rt(e.Id); if (r.State != shownState) rebuild(); };
            return CardOf(sp);
        }

        // ================================================================== Rust : wipe et carte personnalisée

        UIElement RustCard(ServerEntry e, out Action tick)
        {
            var sp = new StackPanel();
            sp.Children.Add(CardHead("Rust : wipe et carte", e.LastWipe != null ? "Dernier wipe " + Ago(e.LastWipe.Value) + " (" + e.LastWipeKind + ")." : "Pas encore de wipe fait depuis MyDashboard.", null));
            var status = StatusText();
            var body = new StackPanel();
            sp.Children.Add(body);
            sp.Children.Add(status);
            Action rebuild = null;
            ServerState shownState = (ServerState)(-1);
            bool bp = false, newSeed = true;
            string size = Catalog.O(e, "worldsize");
            rebuild = () =>
            {
                body.Children.Clear();
                var r = Servers.Rt(e.Id); shownState = r.State;
                bool stopped = Stopped(r);
                bool custom = RustTools.LevelFile(e) != null || RustTools.LevelUrl(e) != null;

                // ---- wipe
                body.Children.Add(Ui.Text("Wipe", 13, FontWeights.SemiBold, "Text", new Thickness(0, 10, 0, 6)));
                var kind = Chips("wk-" + e.Id, new[] { new[] { "map", "Carte seulement" }, new[] { "bp", "Carte et plans (blueprints)" } }, bp ? "bp" : "map", v => bp = v == "bp");
                body.Children.Add(kind);
                if (!custom)
                {
                    var ns = Ui.Toggle("Nouvelle carte (nouvelle graine au hasard)", newSeed, on => newSeed = on);
                    ns.IsEnabled = !still;
                    body.Children.Add(ns);
                    var sz = Chips("ws-" + e.Id, new[] { new[] { "2500", "2500" }, new[] { "3000", "3000" }, new[] { "3500", "3500" }, new[] { "4000", "4000" }, new[] { "4500", "4500" } }, size, v => size = v);
                    sz.Margin = new Thickness(0, 8, 0, 0);
                    body.Children.Add(Ui.Text("Taille de la carte", 12, FontWeights.Normal, "FaintText", new Thickness(0, 8, 0, 4)));
                    body.Children.Add(sz);
                }
                var n = RustTools.WipeFiles(e, true).Count;
                var go = Ui.Button("Primary", Ui.IconLabel("\uE74D", "Wiper maintenant"), () =>
                {
                    var files = RustTools.WipeFiles(e, bp);
                    if (MessageBox.Show(Window.GetWindow(this), (bp ? "Wipe complet (carte et plans)" : "Wipe de la carte") + " de " + e.Name + " ?\n\n"
                        + files.Count + " fichier(s) seront effacés. Une sauvegarde « avant un wipe » est faite juste avant : tu pourras revenir en arrière."
                        + (!custom && newSeed ? "\nNouvelle graine, taille " + size + "." : ""), "Serveurs", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                    string seed = !custom && newSeed ? new Random().Next(1, 2147483).ToString() : null;
                    string sz2 = custom ? null : size;
                    Job(status, "Wipe en cours (sauvegarde d'abord)…", () => RustTools.Wipe(e, bp, seed, sz2), "Wipe fait. Au prochain démarrage, Rust génère la nouvelle carte (quelques minutes).", rebuild);
                });
                go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 10, 0, 0); go.IsEnabled = stopped && !still;
                body.Children.Add(go);
                body.Children.Add(Ui.Text(!stopped ? "Arrête le serveur pour le wiper." : n == 0 ? "Aucun fichier de carte pour l'instant (le serveur n'a pas encore tourné)." : "Les joueurs gardent leurs plans avec « Carte seulement ».",
                    12, FontWeights.Normal, "FaintText", new Thickness(0, 6, 0, 0)));

                // ---- carte personnalisée
                body.Children.Add(Ui.Text("Carte personnalisée", 13, FontWeights.SemiBold, "Text", new Thickness(0, 16, 0, 4)));
                var lf = RustTools.LevelFile(e); var lu = RustTools.LevelUrl(e);
                string cur = lu != null ? "Lien : " + lu : lf != null ? "Fichier : " + lf + (File.Exists(lf) ? " (" + Maintenance.Size(new FileInfo(lf).Length) + ")" : " (introuvable !)") : "Aucune : Rust génère la carte avec la graine et la taille.";
                body.Children.Add(Ui.Text(cur, 12.5, FontWeights.Normal, "SubText", new Thickness(0, 0, 0, 6)));
                if (lf != null && lu == null)
                    body.Children.Add(Ui.Text("MyDashboard sert la carte à tes potes sur le port " + RustTools.MapPort(e) + " TCP (ouvert avec les autres ports dans « Accès depuis Internet ») pendant que le serveur tourne"
                        + (RustTools.Hosting(e) ? " · téléchargée " + RustTools.Downloads(e) + " fois depuis le démarrage" : "") + ".", 12, FontWeights.Normal, "FaintText", new Thickness(0, 0, 0, 6)));
                var row = new WrapPanel();
                var pick = Ui.Button("Ghost", Ui.IconLabel("\uE8E5", "Choisir un fichier .map…"), () =>
                {
                    var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Carte Rust (*.map)|*.map", Title = "Carte Rust personnalisée" };
                    var onegrid = @"F:\CLAUDE CODE\RustOnegrid";
                    if (Directory.Exists(onegrid)) dlg.InitialDirectory = onegrid;
                    if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
                    var bad = RustTools.CheckMap(dlg.FileName);
                    if (bad != null) { status.Text = "Carte refusée : " + bad + "."; status.Foreground = new SolidColorBrush(Amber); status.Visibility = Visibility.Visible; return; }
                    string src = dlg.FileName;
                    Job(status, "Copie de la carte dans le dossier du serveur…", () =>
                    {
                        var dir = Path.Combine(e.Dir, "cartes");
                        Directory.CreateDirectory(dir);
                        var to = Path.Combine(dir, Servers.Slug(Path.GetFileNameWithoutExtension(src)) + ".map");   // nom sans espaces ni accents : le lien reste simple
                        if (!string.Equals(Path.GetFullPath(src), Path.GetFullPath(to), StringComparison.OrdinalIgnoreCase)) File.Copy(src, to, true);
                        lock (Servers.Gate) { Catalog.Put(e, "levelfile", to); Catalog.Put(e, "levelurl", ""); }
                        Servers.Save();
                        return null;
                    }, "Carte prête : elle sera utilisée au prochain démarrage. Pense à rouvrir les ports (un port en plus pour la carte).", rebuild);
                });
                pick.IsEnabled = stopped && !still;
                row.Children.Add(pick);
                var urlBtn = Ui.Button("Ghost", Ui.IconLabel("\uE71B", "Utiliser un lien…"), null);
                urlBtn.IsEnabled = stopped && !still; urlBtn.Margin = new Thickness(8, 0, 0, 0);
                row.Children.Add(urlBtn);
                if (lf != null || lu != null)
                {
                    var none = Ui.Button("Link", Ui.IconLabel("\uE711", "Revenir à une carte générée"), () =>
                    {
                        lock (Servers.Gate) { Catalog.Put(e, "levelfile", ""); Catalog.Put(e, "levelurl", ""); }
                        Servers.Save(); rebuild();
                    });
                    none.IsEnabled = stopped && !still; none.Margin = new Thickness(8, 0, 0, 0);
                    row.Children.Add(none);
                }
                body.Children.Add(row);
                var urlRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
                var url = Field(lu ?? "https://");
                var okUrl = Ui.Button("Ghost", "OK", () =>
                {
                    var u = url.Text.Trim();
                    if (!(u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) || u.Length < 12)
                    { status.Text = "Ce n'est pas un lien (il doit commencer par https://)."; status.Foreground = new SolidColorBrush(Amber); status.Visibility = Visibility.Visible; return; }
                    lock (Servers.Gate) { Catalog.Put(e, "levelurl", u); Catalog.Put(e, "levelfile", ""); }
                    Servers.Save(); rebuild();
                });
                okUrl.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(okUrl, Dock.Right); urlRow.Children.Add(okUrl); urlRow.Children.Add(url);
                urlBtn.Click += (s, ev) => { urlRow.Visibility = Visibility.Visible; url.Focus(); url.SelectAll(); };
                body.Children.Add(urlRow);
                body.Children.Add(Ui.Text("Le lien doit donner le fichier .map directement (pas une page de téléchargement). Une carte d'un fichier est servie depuis ton adresse publique : "
                    + "si toi-même tu n'arrives pas à la charger depuis ce PC, ta box ne sait pas renvoyer vers la maison, utilise plutôt un lien.", 12, FontWeights.Normal, "FaintText", new Thickness(0, 8, 0, 0)));
            };
            rebuild();
            tick = () => { if (Servers.Rt(e.Id).State != shownState) rebuild(); };
            return CardOf(sp);
        }

        // ================================================================== déplacer un serveur

        static string DriveLine(DriveInfo d)
        {
            string v; int lvl;
            lock (Watch.DiskState) { KeyValuePair<int, string> s; lvl = Watch.DiskState.TryGetValue(d.Name.TrimEnd('\\').ToUpperInvariant(), out s) ? s.Key : -1; v = lvl >= 0 ? s.Value : null; }
            string label = ""; try { label = d.VolumeLabel; } catch { }
            return d.Name.TrimEnd('\\') + (label.Length > 0 ? " " + label : "") + "  ·  " + Servers.Gb(d.AvailableFreeSpace) + " libres" + (lvl == 2 ? "  ·  va lâcher" : lvl == 1 ? "  ·  à surveiller" : lvl == 0 ? "  ·  en bonne santé" : "");
        }

        void ShowMove(string id)
        {
            var e = Servers.Find(id);
            if (e == null) { ShowList(); return; }
            var g = Catalog.Get(e.Game);
            Reset();
            Back("Retour au serveur", () => ShowDetail(id));
            Header("Déplacer « " + e.Name + " »", "Vers un autre disque ou un autre dossier, sans rien perdre", null);

            var form = new StackPanel { Width = 680, HorizontalAlignment = HorizontalAlignment.Left };
            string v; int lvl = Watch.DiskLevel(e.Dir, out v);
            var where = Ui.Text("Aujourd'hui : " + e.Dir, 13, FontWeights.SemiBold, "Text", new Thickness(0, 4, 0, 2));
            form.Children.Add(where);
            var sizeT = Ui.Text("Calcul de la taille…", 12, FontWeights.Normal, "FaintText", new Thickness(0, 0, 0, 6));
            form.Children.Add(sizeT);
            if (lvl == 2) form.Children.Add(Banner("\uE7BA", "Ce disque va lâcher" + (string.IsNullOrEmpty(v) ? "" : " (" + v.TrimEnd('.') + ")") + " : choisis un autre disque.", Red));

            form.Children.Add(Ui.Text("Disques de ce PC", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 10, 0, 5)));
            var drives = new WrapPanel();
            form.Children.Add(drives);
            var dest = Field("");
            var pickRow = new DockPanel();
            var pick = Ui.Button("Ghost", Ui.IconLabel("\uE8DA", "Choisir…"), () =>
            {
                var p = FolderPicker.Pick(Window.GetWindow(this), "Où mettre le serveur ?", dest.Text.Length > 0 ? dest.Text : null);
                if (p != null) dest.Text = p;
            });
            pick.Margin = new Thickness(8, 0, 0, 0); pick.IsEnabled = !still;
            DockPanel.SetDock(pick, Dock.Right); pickRow.Children.Add(pick); pickRow.Children.Add(dest);
            Row(form, "Dossier où le ranger", pickRow, null);
            var finalT = Ui.Text("", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 4, 0, 0));
            form.Children.Add(finalT);
            bool withBk = true;
            var bk = Ui.Toggle("Emporter aussi ses sauvegardes et ses mondes rangés", withBk, on => withBk = on);
            bk.Margin = new Thickness(0, 12, 0, 0); bk.IsEnabled = !still;
            form.Children.Add(bk);
            form.Children.Add(Ui.Text("Le serveur est copié puis chaque fichier est vérifié. L'ancien dossier n'est pas effacé : il est renommé « … (ancien emplacement) », "
                + "et un bouton te propose de le mettre à la corbeille une fois que tout marche. Les ports, le mot de passe et les mods ne changent pas.",
                12, FontWeights.Normal, "FaintText", new Thickness(0, 10, 0, 0)));

            Action buildDrives = () =>
            {
                drives.Children.Clear();
                foreach (var d in DriveInfo.GetDrives())
                {
                    bool ok = false; try { ok = d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable); } catch { }
                    if (!ok) continue;
                    string letter = d.Name.TrimEnd('\\').ToUpperInvariant();
                    bool same = letter == Mover.Drive(e.Dir);
                    var dd = d;
                    var b = Ui.Button("Ghost", DriveLine(d) + (same ? "  ·  actuel" : ""), () => dest.Text = Path.Combine(dd.RootDirectory.FullName, "Serveurs MyDashboard"));
                    b.Margin = new Thickness(0, 0, 8, 8); b.IsEnabled = !still && !same;
                    drives.Children.Add(b);
                }
            };
            buildDrives();
            lock (Watch.DiskState) if (Watch.DiskState.Count == 0 && !still)
                {
                    var all = Servers.Data.Servers.ToList();
                    Task.Run(() => { try { Watch.CheckHealth(all); } catch { } }).ContinueWith(x => Dispatcher.BeginInvoke(new Action(buildDrives)));
                }

            long need = -1;
            Action showFinal = () =>
            {
                try
                {
                    if (dest.Text.Trim().Length == 0) { finalT.Text = "Choisis un disque ci-dessus ou un dossier."; return; }
                    var full = Path.Combine(Path.GetFullPath(dest.Text.Trim()), Path.GetFileName(e.Dir.TrimEnd('\\')));
                    long free = Servers.FreeBytes(dest.Text.Trim());
                    finalT.Text = "Le serveur sera dans : " + full + (free >= 0 ? "  ·  libre : " + Servers.Gb(free) : "") + (need >= 0 && free >= 0 && free < need ? "  ·  pas assez de place !" : "");
                    finalT.Foreground = need >= 0 && free >= 0 && free < need ? new SolidColorBrush(Red) : Ui.Res("FaintText");
                }
                catch { finalT.Text = "Ce dossier n'est pas valable."; }
            };
            dest.TextChanged += (s, ev) => showFinal();
            if (!still)
                Task.Run(() => new[] { Mover.Size(e.Dir), Mover.Size(Maintenance.BackupDir(e)) + Mover.Size(Worlds.Dir(e)) })
                    .ContinueWith(x => Dispatcher.BeginInvoke(new Action(() =>
                    {
                        need = x.Result[0];
                        sizeT.Text = "Serveur : " + Servers.Gb(x.Result[0]) + "  ·  sauvegardes et mondes : " + Servers.Gb(x.Result[1]);
                        showFinal();
                    })));
            else sizeT.Text = "Serveur : 1,9 Go  ·  sauvegardes et mondes : 312 Mo";
            showFinal();

            var progText = Ui.Text("", 12.5, FontWeights.SemiBold, "Text", new Thickness(0, 14, 0, 6));
            var track = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromArgb(0x30, 0x94, 0xA3, 0xB8)) };
            var fill = new Border { Height = 8, CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Left, Background = Ui.Gradient(ServeursModule.Accent), Width = 0 };
            var tg = new Grid { Visibility = Visibility.Collapsed }; tg.Children.Add(track); tg.Children.Add(fill);
            var status = StatusText();
            bool cancel = false, busy = false;
            double pct = 0; string ptxt = "";
            var go = Ui.Button("Primary", Ui.IconLabel("\uE8DE", "Déplacer"), null);
            var stop = Ui.Button("Ghost", Ui.IconLabel("\uE711", "Annuler"), () => cancel = true);
            stop.Visibility = Visibility.Collapsed; stop.Margin = new Thickness(8, 0, 0, 0);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
            btns.Children.Add(go); btns.Children.Add(stop);
            form.Children.Add(btns);
            form.Children.Add(progText); form.Children.Add(tg); form.Children.Add(status);
            go.Click += (s, ev) =>
            {
                string target = dest.Text.Trim();
                if (target.Length == 0) { status.Text = "Choisis d'abord où le mettre."; status.Foreground = new SolidColorBrush(Amber); status.Visibility = Visibility.Visible; return; }
                busy = true; cancel = false; go.IsEnabled = false; stop.Visibility = Visibility.Visible; tg.Visibility = Visibility.Visible; status.Visibility = Visibility.Collapsed;
                bool wb = withBk;
                Task.Run(() => Mover.Move(e, target, wb, (f, p) => { pct = p; ptxt = f; }, () => cancel))
                    .ContinueWith(x => Dispatcher.BeginInvoke(new Action(() =>
                    {
                        busy = false; stop.Visibility = Visibility.Collapsed; tg.Visibility = Visibility.Collapsed; progText.Text = "";
                        if (x.Result == null) { Shell.Current.Toast(e.Name + " déplacé dans " + e.Dir, "\uE8DE"); ShowDetail(id); return; }
                        status.Text = Cap(x.Result) + "."; status.Foreground = new SolidColorBrush(Amber); status.Visibility = Visibility.Visible;
                        go.IsEnabled = true;
                    })));
            };
            content.Children.Add(Ui.Card(form, new Thickness(20, 10, 20, 20)));
            live = () =>
            {
                var r = Servers.Rt(e.Id);
                if (busy)
                {
                    var t = ptxt ?? ""; if (t.Length > 90) t = t.Substring(0, 40) + "…" + t.Substring(t.Length - 45);
                    progText.Text = pct.ToString("0") + " %  ·  " + t;
                    fill.Width = Math.Max(8, (tg.ActualWidth > 0 ? tg.ActualWidth : 600) * pct / 100);
                    return;
                }
                bool can = Stopped(r) && r.State != ServerState.Installing && !still;
                go.IsEnabled = can;
                if (!Stopped(r)) { progText.Text = "Arrête d'abord le serveur pour le déplacer."; progText.Foreground = new SolidColorBrush(Amber); }
                else if (progText.Text.StartsWith("Arrête")) progText.Text = "";
            };
            live();
        }

        // ================================================================== dupliquer un serveur

        void ShowDuplicate(string id)
        {
            var e = Servers.Find(id);
            if (e == null) { ShowList(); return; }
            var g = Catalog.Get(e.Game);
            Reset();
            Back("Retour au serveur", () => ShowDetail(id));
            Header("Dupliquer « " + e.Name + " »", "Un deuxième serveur avec les mêmes réglages et les mêmes mods", null);
            var form = new StackPanel { Width = 640, HorizontalAlignment = HorizontalAlignment.Left };
            var name = Field("Copie de " + e.Name);
            Row(form, "Nom de la copie", name, null);
            string parent = Path.GetDirectoryName(e.Dir.TrimEnd('\\')) ?? Servers.DefaultRoot();
            var dir = Field(Path.Combine(parent, Servers.Slug(name.Text)));
            bool edited = false;
            var pickRow = new DockPanel();
            var pick = Ui.Button("Ghost", Ui.IconLabel("\uE8DA", "Choisir…"), () =>
            {
                var p = FolderPicker.Pick(Window.GetWindow(this), "Où ranger la copie ?", parent);
                if (p != null) { dir.Text = Path.Combine(p, Servers.Slug(name.Text)); edited = true; }
            });
            pick.Margin = new Thickness(8, 0, 0, 0); pick.IsEnabled = !still;
            DockPanel.SetDock(pick, Dock.Right); pickRow.Children.Add(pick); pickRow.Children.Add(dir);
            Row(form, "Dossier de la copie", pickRow, null);
            name.TextChanged += (s, ev) => { if (!edited) dir.Text = Path.Combine(Path.GetDirectoryName(dir.Text) ?? parent, Servers.Slug(name.Text)); };
            dir.TextChanged += (s, ev) => { if (dir.IsKeyboardFocused) edited = true; };
            bool withWorld = true;
            var ww = Ui.Toggle("Copier aussi le monde actuel (sinon : monde neuf)", withWorld, on => withWorld = on);
            ww.Margin = new Thickness(0, 14, 0, 0); ww.IsEnabled = !still;
            form.Children.Add(ww);
            form.Children.Add(Ui.Text("La copie a ses propres ports (choisis tout seuls) : elle peut tourner en même temps que l'original. Elle reprend les réglages, les mods, la liste blanche et l'entretien.",
                12, FontWeights.Normal, "FaintText", new Thickness(0, 10, 0, 0)));
            var status = StatusText();
            var progText = Ui.Text("", 12.5, FontWeights.SemiBold, "Text", new Thickness(0, 12, 0, 0));
            bool busy = false; double pct = 0;
            var go = Ui.Button("Primary", Ui.IconLabel("\uE8C8", "Dupliquer"), () =>
            {
                string n = Catalog.Clean(name.Text), d = dir.Text.Trim(); bool w = withWorld;
                if (n.Length < 3) { status.Text = "Donne un nom d'au moins 3 caractères."; status.Foreground = new SolidColorBrush(Amber); status.Visibility = Visibility.Visible; return; }
                if (!Path.IsPathRooted(d)) { status.Text = "Choisis un dossier complet."; status.Foreground = new SolidColorBrush(Amber); status.Visibility = Visibility.Visible; return; }
                busy = true; status.Visibility = Visibility.Collapsed;
                Task.Run(() => { string err; var c = Mover.Duplicate(e, n, d, w, (f, p) => pct = p, null, out err); return new KeyValuePair<ServerEntry, string>(c, err); })
                    .ContinueWith(x => Dispatcher.BeginInvoke(new Action(() =>
                    {
                        busy = false; progText.Text = "";
                        if (x.Result.Key != null) { Servers.EnsureTimer(); Shell.Current.Toast("Copie « " + x.Result.Key.Name + " » créée", "\uE8C8"); ShowDetail(x.Result.Key.Id); return; }
                        status.Text = Cap(x.Result.Value ?? "raté") + "."; status.Foreground = new SolidColorBrush(Amber); status.Visibility = Visibility.Visible;
                    })));
            });
            go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 16, 0, 0);
            form.Children.Add(go); form.Children.Add(progText); form.Children.Add(status);
            content.Children.Add(Ui.Card(form, new Thickness(20, 6, 20, 20)));
            live = () =>
            {
                var r = Servers.Rt(e.Id);
                if (busy) { go.IsEnabled = false; progText.Text = "Copie… " + pct.ToString("0") + " %"; return; }
                bool can = !still && r.State != ServerState.Installing && (!withWorld || Stopped(r));
                go.IsEnabled = can;
                progText.Text = withWorld && !Stopped(r) ? "Arrête l'original pour copier son monde (ou décoche « Copier aussi le monde »)." : "";
                progText.Foreground = new SolidColorBrush(Amber);
            };
            live();
        }
    }
}
