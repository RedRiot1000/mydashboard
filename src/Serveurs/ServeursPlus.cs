using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MyDashboard.ServeursApp
{
    /// <summary>Console boostée, « Ménager le PC », messages aux joueurs.</summary>
    public partial class ServeursPage
    {
        // ================================================================== console

        void ConsoleInput(StackPanel cp, ServerEntry e, GameDef g, out TextBox cmdOut, out Button sendOut, out WrapPanel quickOut)
        {
            var defs = Commands.For(e.Game);
            var quick = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            var cmdRow = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var cmd = Field("");
            cmd.FontFamily = new FontFamily("Consolas");
            cmd.ToolTip = "Tape une commande. ↑ ↓ : celles déjà tapées. Tab : compléter.";
            var sugg = new StackPanel { Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
            var reply = Ui.Text("", 12, FontWeights.Normal, "SubText", new Thickness(0, 8, 0, 0));
            reply.FontFamily = new FontFamily("Consolas"); reply.TextWrapping = TextWrapping.Wrap;
            reply.Visibility = Visibility.Collapsed;
            int histPos = -1;
            bool filling = false;
            List<CmdDef> shown = new List<CmdDef>();

            Action<string> run = c =>
            {
                Commands.Remember(e, c);
                reply.Visibility = Visibility.Visible; reply.Text = "> " + c + "\n…";
                Task.Run(() => { try { var rep = RemoteConsole.Send(g.Rcon, e.RconPort, e.RconPassword, c); return string.IsNullOrWhiteSpace(rep) ? "(pas de réponse)" : rep; } catch (Exception ex) { return "Erreur : " + ex.Message; } })
                    .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                    {
                        var txt = t.Result; if (txt.Length > 1500) txt = txt.Substring(0, 1500) + "…";
                        reply.Text = "> " + c + "\n" + txt;
                    })));
            };
            Action<string> fillText = text =>
            {
                filling = true;
                cmd.Text = text; cmd.Focus();
                int a = text.IndexOf('<');
                if (a >= 0) { int b = text.IndexOf('>', a); cmd.Select(a, (b > a ? b : text.Length - 1) - a + 1); }
                else cmd.CaretIndex = text.Length;
                filling = false;
                sugg.Visibility = Visibility.Collapsed;
            };
            Action doSend = () =>
            {
                var c = cmd.Text.Trim(); if (c.Length == 0) return;
                if (System.Text.RegularExpressions.Regex.IsMatch(c, "<[^<>]+>"))
                {
                    reply.Visibility = Visibility.Visible; reply.Text = "Remplace d'abord les <…> par les vraies valeurs (nom du joueur, objet…).";
                    int a = c.IndexOf('<'); int b = c.IndexOf('>', a); cmd.Focus(); cmd.Select(a, b - a + 1);
                    return;
                }
                filling = true; cmd.Text = ""; filling = false;
                histPos = -1; sugg.Visibility = Visibility.Collapsed;
                run(c);
            };
            Action refreshSugg = () =>
            {
                sugg.Children.Clear();
                shown = Commands.Suggest(e, cmd.Text, 6);
                foreach (var d in shown)
                {
                    var dd = d;
                    var row = new DockPanel { Cursor = Cursors.Hand, Background = Brushes.Transparent, Margin = new Thickness(0, 1, 0, 1) };
                    var ct = Ui.Text(d.Cmd, 12, FontWeights.SemiBold, "Text", new Thickness(4, 2, 12, 2));
                    ct.FontFamily = new FontFamily("Consolas");
                    row.Children.Add(ct);
                    row.Children.Add(Ui.Text(d.Desc, 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 3, 0, 2)));
                    row.MouseLeftButtonUp += (s, ev) => fillText(dd.Cmd);
                    sugg.Children.Add(row);
                }
                sugg.Visibility = shown.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            };
            cmd.TextChanged += (s, ev) => { if (!filling) { histPos = -1; refreshSugg(); } };
            cmd.PreviewKeyDown += (s, ev) =>
            {
                var hist = e.CmdHistory ?? new List<string>();
                if (ev.Key == Key.Enter) { doSend(); ev.Handled = true; }
                else if (ev.Key == Key.Tab && shown.Count > 0 && sugg.Visibility == Visibility.Visible) { fillText(shown[0].Cmd); ev.Handled = true; }
                else if (ev.Key == Key.Escape) { sugg.Visibility = Visibility.Collapsed; ev.Handled = true; }
                else if (ev.Key == Key.Up && hist.Count > 0)
                {
                    histPos = histPos < 0 ? hist.Count - 1 : Math.Max(0, histPos - 1);
                    filling = true; cmd.Text = hist[histPos]; cmd.CaretIndex = cmd.Text.Length; filling = false;
                    sugg.Visibility = Visibility.Collapsed; ev.Handled = true;
                }
                else if (ev.Key == Key.Down && histPos >= 0)
                {
                    histPos++;
                    filling = true;
                    if (histPos >= hist.Count) { histPos = -1; cmd.Text = ""; } else cmd.Text = hist[histPos];
                    cmd.CaretIndex = cmd.Text.Length; filling = false; ev.Handled = true;
                }
            };

            foreach (var d in defs.Where(x => x.Quick != null))
            {
                var dd = d;
                var b = Ui.Button("Ghost", d.Quick, () => { if (dd.NeedsInput) fillText(dd.Cmd); else run(dd.Cmd); });
                b.Margin = new Thickness(0, 0, 6, 6); b.Padding = new Thickness(10, 4, 10, 4); b.FontSize = 12;
                b.ToolTip = d.Desc + "\n" + d.Cmd;
                quick.Children.Add(b);
            }
            if (quick.Children.Count > 0) cp.Children.Add(quick);

            var send = Ui.Button("Ghost", Ui.IconLabel("", "Envoyer"), doSend);
            send.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(send, Dock.Right);
            cmdRow.Children.Add(send); cmdRow.Children.Add(cmd);
            cp.Children.Add(cmdRow);
            cp.Children.Add(sugg);
            cp.Children.Add(Ui.Text("↑ ↓ : commandes déjà tapées   ·   Tab : compléter   ·   " + defs.Length + " commandes connues, tape le début ou un mot (« météo », « donner »…)", 11, FontWeights.Normal, "FaintText", new Thickness(0, 5, 0, 0)));
            cp.Children.Add(reply);
            cmdOut = cmd; sendOut = send; quickOut = quick;
        }

        // ================================================================== ménager le PC

        Border CareCard(ServerEntry e, GameDef g, out Action tick)
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text("Ménager le PC", 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            sp.Children.Add(Ui.Text("Pour que le serveur ne fasse pas ramer tes jeux. Appliqué tout de suite, même serveur allumé.", 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0)));

            sp.Children.Add(Ui.Text("Priorité du serveur", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 12, 0, 6)));
            sp.Children.Add(Chips("prio-" + e.Id, new[] { new[] { "normal", "Normale" }, new[] { "jeu", "Plus basse quand je joue" }, new[] { "basse", "Toujours plus basse" } },
                e.Priority ?? "normal", v => { if (still) return; e.Priority = v; Servers.Save(); }));
            sp.Children.Add(Ui.Text("« Quand je joue » = un jeu en plein écran. Le serveur passe après ton jeu, sans ralentir s'il reste du processeur.", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 0, 0, 0)));

            int n = Environment.ProcessorCount;
            var opts = new List<string[]> { new[] { "0", "Aucun (tous les cœurs)" } };
            foreach (var k in new[] { 2, 4, n / 2 }.Distinct().Where(k => k > 0 && k < n).OrderBy(k => k)) opts.Add(new[] { k.ToString(), k + " cœurs" });
            if (!opts.Any(o => o[0] == e.CoresLeft.ToString())) opts.Add(new[] { e.CoresLeft.ToString(), e.CoresLeft + " cœurs" });
            sp.Children.Add(Ui.Text("Cœurs gardés pour tes jeux", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 12, 0, 6)));
            sp.Children.Add(Chips("cores-" + e.Id, opts.ToArray(), e.CoresLeft.ToString(), v => { if (still) return; int c; int.TryParse(v, out c); e.CoresLeft = c; Servers.Save(); }));
            sp.Children.Add(Ui.Text("Ton processeur a " + n + " cœurs logiques. Le serveur n'utilise pas les premiers, laissés à tes jeux.", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 0, 0, 0)));

            var ramOpts = new List<string[]> { new[] { "0", "Jamais" } };
            foreach (var go in new[] { 4, 6, 8, 12, 16, 24, 32 }) ramOpts.Add(new[] { go.ToString(), go + " Go" });
            if (!ramOpts.Any(o => o[0] == e.RamLimitGo.ToString())) ramOpts.Add(new[] { e.RamLimitGo.ToString(), e.RamLimitGo + " Go" });
            sp.Children.Add(Ui.Text("Redémarrer s'il prend plus de", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 12, 0, 6)));
            sp.Children.Add(Chips("ram-" + e.Id, ramOpts.ToArray(), e.RamLimitGo.ToString(), v => { if (still) return; int c; int.TryParse(v, out c); e.RamLimitGo = c; Servers.Save(); }));
            var ramNow = Ui.Text("", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 0, 0, 0));
            sp.Children.Add(ramNow);
            tick = () =>
            {
                var r = Servers.Rt(e.Id);
                ramNow.Text = "Pendant 2 minutes de suite : redémarrage, avec 5 minutes pour prévenir les joueurs connectés. Utile contre les serveurs qui grossissent avec le temps (Palworld, Ark…)."
                    + (r.Pids.Count > 0 ? "  En ce moment : " + Servers.Gb(r.Ram) + "." : "");
            };
            tick();
            var c2 = Ui.Card(sp, new Thickness(18, 14, 18, 16)); c2.Margin = new Thickness(0, 12, 0, 0);
            return c2;
        }

        // ================================================================== messages aux joueurs

        Border MessagesCard(ServerEntry e, GameDef g)
        {
            bool say = Care.CanSay(e);
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text("Messages aux joueurs et mises à jour", 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            if (!say) sp.Children.Add(Ui.Text(g.Name + " n'a pas de console à distance : MyDashboard ne peut pas écrire aux joueurs. Le reste marche quand même.", 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0)));

            var upd = Ui.Toggle("Quand une mise à jour du jeu sort : redémarrer le serveur pour la faire", e.SayUpdate, on => { e.SayUpdate = on; Servers.Save(); });
            upd.Margin = new Thickness(0, 12, 0, 0); upd.IsEnabled = !still;
            sp.Children.Add(upd);
            sp.Children.Add(Ui.Text(say ? "S'il y a du monde, les joueurs sont prévenus pendant 15 minutes avant. Sinon, tout de suite. Tes potes restent ainsi à jour avec le serveur."
                : "Tout de suite, que des joueurs soient là ou non. Tes potes restent ainsi à jour avec le serveur.", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 4, 0, 0)));

            if (say)
            {
                var w = e.WarnBefore ?? new List<int>();
                string cur = string.Join(",", w.OrderByDescending(x => x));
                var warnOpts = new[] { new[] { "", "Rien" }, new[] { "1", "1 min avant" }, new[] { "5,1", "5 et 1 min" }, new[] { "15,5,1", "15, 5 et 1 min" }, new[] { "30,15,5,1", "30, 15, 5 et 1 min" } };
                if (!warnOpts.Any(o => o[0] == cur)) cur = "5,1";
                sp.Children.Add(Ui.Text("Prévenir avant le redémarrage quotidien", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 14, 0, 6)));
                sp.Children.Add(Chips("warn-" + e.Id, warnOpts, cur, v =>
                {
                    if (still) return;
                    e.WarnBefore = v.Length == 0 ? new List<int>() : v.Split(',').Select(int.Parse).ToList();
                    Servers.Save();
                }));
                var bk = Ui.Toggle("Prévenir pendant une sauvegarde automatique (petit ralentissement)", e.SayBackup, on => { e.SayBackup = on; Servers.Save(); });
                bk.Margin = new Thickness(0, 6, 0, 0); bk.IsEnabled = !still;
                sp.Children.Add(bk);

                // messages répétés
                sp.Children.Add(Ui.Text("Messages répétés", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 16, 0, 2)));
                sp.Children.Add(Ui.Text("Envoyés régulièrement quand il y a du monde : règles du serveur, lien Discord, rappel de sauvegarder une base…", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 0, 0, 4)));
                var list = new StackPanel();
                sp.Children.Add(list);
                Action rebuild = null;
                rebuild = () =>
                {
                    list.Children.Clear();
                    if (e.Announces == null) e.Announces = new List<TimedMessage>();
                    foreach (var a in e.Announces.ToList())
                    {
                        var aa = a;
                        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
                        var del = Ui.Button("Link", "Retirer", () => { e.Announces.Remove(aa); Servers.Save(); rebuild(); });
                        del.Margin = new Thickness(10, 0, 0, 0); del.VerticalAlignment = VerticalAlignment.Center; del.IsEnabled = !still;
                        DockPanel.SetDock(del, Dock.Right); row.Children.Add(del);
                        var every = Field(aa.Every.ToString()); every.Width = 70; every.IsEnabled = !still;
                        every.LostFocus += (s, ev) => { int m; if (int.TryParse(every.Text.Trim(), out m) && m >= 5 && m <= 1440) { aa.Every = m; Servers.Save(); } else every.Text = aa.Every.ToString(); };
                        var lbl = Ui.Text("toutes les", 12, FontWeights.Normal, "SubText", new Thickness(10, 0, 6, 0)); lbl.VerticalAlignment = VerticalAlignment.Center;
                        var min = Ui.Text("min", 12, FontWeights.Normal, "SubText", new Thickness(6, 0, 0, 0)); min.VerticalAlignment = VerticalAlignment.Center;
                        DockPanel.SetDock(min, Dock.Right); DockPanel.SetDock(every, Dock.Right); DockPanel.SetDock(lbl, Dock.Right);
                        row.Children.Add(min); row.Children.Add(every); row.Children.Add(lbl);
                        var text = Field(aa.Text); text.IsEnabled = !still;
                        text.LostFocus += (s, ev) => { aa.Text = text.Text.Trim(); Servers.Save(); };
                        row.Children.Add(text);
                        list.Children.Add(row);
                    }
                    if (e.Announces.Count < 6)
                    {
                        var add = Ui.Button("Link", Ui.IconLabel("", "Ajouter un message répété"), () =>
                        {
                            e.Announces.Add(new TimedMessage { Text = "", Every = 60 }); rebuild();
                        });
                        add.HorizontalAlignment = HorizontalAlignment.Left; add.Margin = new Thickness(0, 8, 0, 0); add.IsEnabled = !still;
                        list.Children.Add(add);
                    }
                };
                rebuild();
            }
            var c = Ui.Card(sp, new Thickness(18, 14, 18, 16)); c.Margin = new Thickness(0, 12, 0, 0);
            return c;
        }

        // ================================================================== mises à jour des mods

        UIElement ModUpdatesPanel(ServerEntry e, bool running, Action refresh)
        {
            var sp = new StackPanel { Width = 640, HorizontalAlignment = HorizontalAlignment.Left };
            var auto = Ui.Toggle("Les mettre à jour tout seuls, juste avant chaque démarrage du serveur", e.ModsAuto, on => { e.ModsAuto = on; Servers.Save(); });
            auto.Margin = new Thickness(0, 8, 0, 0); auto.IsEnabled = !still;
            sp.Children.Add(auto);
            sp.Children.Add(Ui.Text("L'ancienne version de chaque mod est gardée. Si le serveur ne démarre plus après la mise à jour, MyDashboard remet les anciennes versions, le relance et ne repropose plus ces versions-là."
                + (e.Game == "rust" ? " Pour Rust, ce sont les plugins Oxide de uMod." : " Les mods viennent de Thunderstore."), 12, FontWeights.Normal, "FaintText", new Thickness(0, 4, 0, 0)));

            var list = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            sp.Children.Add(list);
            var status = Ui.Text("", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 8, 0, 0));
            status.TextWrapping = TextWrapping.Wrap; status.Visibility = Visibility.Collapsed;
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            var check = Ui.Button("Ghost", Ui.IconLabel("", "Vérifier maintenant"), null);
            var apply = Ui.Button("Primary", Ui.IconLabel("", "Tout mettre à jour"), null);
            check.Margin = new Thickness(0, 0, 8, 0); check.IsEnabled = !still;
            apply.IsEnabled = false;
            row.Children.Add(check); row.Children.Add(apply);
            sp.Children.Add(row);
            sp.Children.Add(status);
            List<ModUpdate> found = null;

            Action show = () =>
            {
                list.Children.Clear();
                var lines = e.ModsPending ?? new List<string>();
                if (e.ModsChecked == null) list.Children.Add(Ui.Text("Pas encore vérifié.", 12.5, FontWeights.Normal, "FaintText", new Thickness(0)));
                else if (lines.Count == 0) list.Children.Add(Ui.Text("Tous les mods sont à jour (vérifié le " + e.ModsChecked.Value.ToString("dd/MM à HH:mm") + ").", 12.5, FontWeights.Normal, "SubText", new Thickness(0)));
                else
                {
                    list.Children.Add(Ui.Text(lines.Count + (lines.Count > 1 ? " mises à jour disponibles" : " mise à jour disponible") + " (vérifié le " + e.ModsChecked.Value.ToString("dd/MM à HH:mm") + ")", 12.5, FontWeights.SemiBold, "Text", new Thickness(0, 0, 0, 4)));
                    foreach (var l in lines)
                    {
                        var p = l.Split('|');
                        if (p.Length < 3) continue;
                        list.Children.Add(Ui.Text("•  " + p[0] + "   " + p[1] + "  →  " + p[2], 12.5, FontWeights.Normal, "SubText", new Thickness(4, 2, 0, 0)));
                    }
                }
                if (e.ModsBlocked != null && e.ModsBlocked.Count > 0)
                {
                    var bl = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
                    var clear = Ui.Button("Link", "Les reproposer", () => { e.ModsBlocked.Clear(); Servers.Save(); status.Visibility = Visibility.Collapsed; });
                    clear.IsEnabled = !still; DockPanel.SetDock(clear, Dock.Right); bl.Children.Add(clear);
                    var t = Ui.Text("Versions écartées (le serveur ne démarrait plus) : " + string.Join(", ", e.ModsBlocked.Select(x => x.Replace("|", " "))), 12, FontWeights.Normal, null, new Thickness(0));
                    t.Foreground = new SolidColorBrush(Amber); t.TextWrapping = TextWrapping.Wrap;
                    bl.Children.Add(t);
                    list.Children.Add(bl);
                }
                apply.IsEnabled = !still && !running && found != null && found.Count > 0;
                apply.ToolTip = running ? "Arrête d'abord le serveur (ou allume la mise à jour automatique : elle se fera au prochain démarrage)." : null;
            };
            Action<string, bool> say = (t, good) => { status.Text = t; status.Foreground = good ? Ui.Res("SubText") : new SolidColorBrush(Amber); status.Visibility = Visibility.Visible; };
            check.Click += (s, ev) =>
            {
                check.IsEnabled = false; apply.IsEnabled = false;
                say("Vérification…", true);
                Action<string> log = line => Dispatcher.BeginInvoke(new Action(() => say(line, true)));
                Task.Run(() => { try { return (object)ModUpdates.Check(e, log); } catch (Exception ex) { return ex.Message; } })
                    .ContinueWith(x => Dispatcher.BeginInvoke(new Action(() =>
                    {
                        check.IsEnabled = !still;
                        found = x.Result as List<ModUpdate>;
                        if (found == null) say("Vérification impossible : " + x.Result, false);
                        else status.Visibility = Visibility.Collapsed;
                        show();
                    })));
            };
            apply.Click += (s, ev) =>
            {
                var todo = found; if (todo == null || todo.Count == 0) return;
                check.IsEnabled = false; apply.IsEnabled = false;
                say("Mise à jour…", true);
                Action<string> log = line => Dispatcher.BeginInvoke(new Action(() => say(line, true)));
                Task.Run(() => { string b; var errs = ModUpdates.Apply(e, todo, log, out b); return errs; })
                    .ContinueWith(x => Dispatcher.BeginInvoke(new Action(() =>
                    {
                        check.IsEnabled = !still;
                        var errs = x.Result;
                        found = todo.Where(u => errs.Any(er => er.StartsWith(u.Display + " : ", StringComparison.Ordinal))).ToList();
                        say(errs.Count == 0 ? "Mods à jour. Les anciennes versions sont gardées dans « " + ModUpdates.BackupRoot(e) + " »." : "Pas tout mis à jour : " + string.Join(" ; ", errs), errs.Count == 0);
                        show(); refresh();
                    })));
            };
            show();
            return sp;
        }

        /// <summary>Arrêt ou redémarrage demandé avec des joueurs connectés : on propose de les prévenir 5 minutes avant.</summary>
        bool AskCountdown(ServerEntry e, bool restart)
        {
            var r = Servers.Rt(e.Id);
            int n = r.Players != null ? r.Players.Count : r.LogPlayers != null ? r.LogPlayers.Count : 0;
            if (n == 0 || !Care.CanSay(e)) return false;
            var res = MessageBox.Show(Window.GetWindow(this), n + (n > 1 ? " joueurs sont connectés." : " joueur est connecté.") + "\n\nOui : les prévenir et " + (restart ? "redémarrer" : "arrêter") + " dans 5 minutes (annulable)\nNon : " + (restart ? "redémarrer" : "arrêter") + " tout de suite",
                "Serveurs", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (res == MessageBoxResult.Cancel || res == MessageBoxResult.None) return true;
            if (res == MessageBoxResult.No) return false;
            Care.Countdown(e, 5, restart, false, null);
            if (live != null) live();
            return true;
        }
    }
}
