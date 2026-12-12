using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MyDashboard.ServeursApp
{
    public partial class ServeursPage
    {
        /// <summary>Mods du Workshop Steam d'un serveur : ajout par lien ou numéro, liste, ordre, mise à jour.</summary>
        UIElement WorkshopPanel(ServerEntry e, ModsDef d, bool running)
        {
            var sp = new StackPanel { Width = 640, HorizontalAlignment = HorizontalAlignment.Left };
            sp.Children.Add(Ui.Text("Colle le lien de la page du mod sur le Workshop (ou son numéro). Plusieurs d'un coup : sépare-les par un espace.", 12, FontWeights.Normal, "FaintText", new Thickness(0, 8, 0, 6)));
            var status = Ui.Text("", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 10, 0, 0));
            status.Visibility = Visibility.Collapsed; status.TextWrapping = TextWrapping.Wrap;
            Action<string, int> say = (t, kind) =>
            {
                status.Text = t; status.Visibility = Visibility.Visible;
                status.Foreground = kind == 0 ? Ui.Res("SubText") : new SolidColorBrush(kind == 1 ? Green : Amber);
            };
            var list = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            Action refresh = null;
            bool busy = false;

            var row = new DockPanel();
            var q = Field("");
            Button go = null, upd = null;
            Action add = () =>
            {
                string text = q.Text.Trim();
                if (text.Length == 0 || busy) return;
                busy = true; go.IsEnabled = false; if (upd != null) upd.IsEnabled = false;
                q.Text = "";
                say(d.WorkshopDownload ? "Téléchargement par SteamCMD… (ça peut prendre quelques minutes)" : "Recherche du mod sur Steam…", 0);
                Action<string> log = line => Dispatcher.BeginInvoke(new Action(() => say(line, 0)));
                Task.Run(() =>
                {
                    int n; string err;
                    try { err = Workshop.Add(e, text, log, out n); } catch (Exception ex) { err = ex.Message; n = 0; }
                    return new KeyValuePair<int, string>(n, err);
                }).ContinueWith(x => Dispatcher.BeginInvoke(new Action(() =>
                {
                    busy = false; go.IsEnabled = !still; if (upd != null) upd.IsEnabled = !still && !running;
                    int n = x.Result.Key; string err = x.Result.Value;
                    string ok = n == 0 ? "" : (n > 1 ? n + " mods ajoutés." : "Mod ajouté.") + (running ? " Il comptera au prochain démarrage." : "");
                    say(err == null ? ok : (ok.Length > 0 ? ok + " " : "") + "Raté : " + err + ".", err == null ? 1 : 2);
                    refresh();
                })));
            };
            go = Ui.Button("Primary", Ui.IconLabel("", "Ajouter"), add);
            go.Margin = new Thickness(8, 0, 0, 0); go.IsEnabled = !still;
            DockPanel.SetDock(go, Dock.Right);
            q.KeyDown += (s, ev) => { if (ev.Key == Key.Enter) { add(); ev.Handled = true; } };
            row.Children.Add(go); row.Children.Add(q);
            sp.Children.Add(row);

            var links = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            var browse = Ui.Button("Link", Ui.IconLabel("", "Parcourir le Workshop"), () => { try { Process.Start("https://steamcommunity.com/app/" + d.WorkshopApp + "/workshop/"); } catch { } });
            browse.IsEnabled = !still; browse.Margin = new Thickness(0, 0, 14, 0);
            links.Children.Add(browse);
            if (d.WorkshopDownload)
            {
                upd = Ui.Button("Link", Ui.IconLabel("", "Mettre à jour tous les mods"), () =>
                {
                    if (busy) return;
                    busy = true; go.IsEnabled = false; upd.IsEnabled = false;
                    say("Mise à jour des mods par SteamCMD…", 0);
                    Action<string> log = line => Dispatcher.BeginInvoke(new Action(() => say(line, 0)));
                    Task.Run(() => { try { return Workshop.UpdateAll(e, log); } catch (Exception ex) { return ex.Message; } })
                        .ContinueWith(x => Dispatcher.BeginInvoke(new Action(() =>
                        {
                            busy = false; go.IsEnabled = !still; upd.IsEnabled = !still && !running;
                            say(x.Result == null ? "Mods à jour." : "Raté : " + x.Result + ".", x.Result == null ? 1 : 2);
                            refresh();
                        })));
                });
                upd.IsEnabled = !still && !running;
                links.Children.Add(upd);
            }
            sp.Children.Add(links);
            sp.Children.Add(status);
            sp.Children.Add(list);

            refresh = () =>
            {
                list.Children.Clear();
                var all = e.Workshop ?? new List<WorkshopMod>();
                if (all.Count == 0) { list.Children.Add(Ui.Text("Aucun mod du Workshop pour l'instant.", 12.5, FontWeights.Normal, "FaintText", new Thickness(0, 4, 0, 0))); return; }
                int idx = 0;
                foreach (var m in all.ToList())
                {
                    var mm = m; int pos = idx++;
                    var line = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
                    var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    if (d.WorkshopOrder)
                    {
                        var up = Ui.Button("Link", Ui.IconLabel("", ""), () => { Workshop.Move(e, mm, -1); refresh(); });
                        up.ToolTip = "Charger plus tôt"; up.IsEnabled = !still && pos > 0;
                        var down = Ui.Button("Link", Ui.IconLabel("", ""), () => { Workshop.Move(e, mm, 1); refresh(); });
                        down.ToolTip = "Charger plus tard"; down.IsEnabled = !still && pos < all.Count - 1; down.Margin = new Thickness(2, 0, 8, 0);
                        right.Children.Add(up); right.Children.Add(down);
                    }
                    var tg = Ui.Toggle("", mm.On, on => { try { Workshop.SetOn(e, mm, on); } catch (Exception ex) { say("Raté : " + ex.Message, 2); } refresh(); });
                    tg.IsEnabled = !still; tg.ToolTip = mm.On ? "Activé (décocher le garde dans la liste sans le charger)" : "Pas chargé";
                    right.Children.Add(tg);
                    var page = Ui.Button("Link", Ui.IconLabel("", "Page"), () => { try { Process.Start("https://steamcommunity.com/sharedfiles/filedetails/?id=" + mm.Id); } catch { } });
                    page.Margin = new Thickness(10, 0, 0, 0); page.IsEnabled = !still;
                    right.Children.Add(page);
                    var rm = Ui.Button("Link", Ui.IconLabel("", "Retirer"), () =>
                    {
                        if (MessageBox.Show(Window.GetWindow(this), "Retirer « " + mm.Title + " » de " + e.Name + " ?", "Serveurs", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                        try { Workshop.Remove(e, mm); } catch (Exception ex) { say("Raté : " + ex.Message, 2); }
                        refresh();
                    });
                    rm.Margin = new Thickness(10, 0, 0, 0); rm.IsEnabled = !still;
                    right.Children.Add(rm);
                    DockPanel.SetDock(right, Dock.Right); line.Children.Add(right);
                    var who = new StackPanel();
                    var name = Ui.Text((d.WorkshopOrder ? (pos + 1) + ". " : "") + mm.Title, 13.5, FontWeights.SemiBold, mm.On ? "Text" : "FaintText", new Thickness(0));
                    name.TextTrimming = TextTrimming.CharacterEllipsis;
                    who.Children.Add(name);
                    who.Children.Add(Ui.Text((mm.On ? "" : "pas chargé  ·  ") + "numéro " + mm.Id + (mm.Added.Year > 2000 ? "  ·  ajouté le " + mm.Added.ToString("dd/MM/yyyy") : "")
                        + (mm.Updated != null ? "  ·  téléchargé le " + mm.Updated.Value.ToString("dd/MM/yyyy") : ""), 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)));
                    line.Children.Add(who);
                    list.Children.Add(line);
                }
            };
            refresh();
            return sp;
        }
    }
}
