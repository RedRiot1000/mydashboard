using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.CaptureApp
{
    /// <summary>Onglet « Images » : captures d'écran (zone, fenêtre, écran, défilante), raccourcis, galerie avec annotation et lecture du texte.</summary>
    public partial class CapturePage
    {
        int shotDelay, shotShown = 24;

        void BuildShots()
        {
            shotView.Children.Clear();
            var s = CapSettings.Get();
            var cs = demo ? new ColisApp.CaptureSettings() : ColisApp.CaptureSettings.Load();
            bool on = !still;

            // ---- prendre
            var sp = new StackPanel();
            var row = new WrapPanel();
            Action<Button, string> tip = (b, t) => { b.ToolTip = t; b.Margin = new Thickness(0, 0, 8, 8); b.IsEnabled = on; row.Children.Add(b); };
            tip(Ui.Button("Primary", Ui.IconLabel("\uF407", "Zone ou fenêtre"), () => ColisApp.Capture.Start(false, false, shotDelay)), "Glisse pour une zone, ou clique sur une fenêtre");
            tip(Ui.Button("Ghost", Ui.IconLabel("\uE7F4", "Écran entier"), () => ColisApp.Capture.Start(true, false, shotDelay)), "L'écran où se trouve la souris");
            tip(Ui.Button("Ghost", Ui.IconLabel("\uE737", "Fenêtre active"), WindowShot), "MyDashboard se cache, puis la fenêtre qui passe devant est capturée");
            tip(Ui.Button("Ghost", Ui.IconLabel("\uE74B", "Défilante"), () => Shots.Scrolling(false)), "Choisis une zone (une page web, une conversation) : elle défile toute seule et tout est recollé en une image");
            sp.Children.Add(row);
            sp.Children.Add(Row("Délai", Chips("shot-delay", new[] { new[] { "0", "Tout de suite" }, new[] { "3", "3 s" }, new[] { "5", "5 s" }, new[] { "10", "10 s" } }, shotDelay.ToString(), v => shotDelay = int.Parse(v)),
                Small("Le temps d'ouvrir un menu avant la capture (zone, écran, fenêtre).")));
            sp.Children.Add(Small("Après une capture prise ici, l'image s'ouvre pour l'annoter : flèches, cadres, texte, numéros, flou, recadrage, puis copier, enregistrer ou partager en lien. Défilante : ne touche à rien pendant qu'elle défile, Échap l'arrête.", "SubText"));
            shotView.Children.Add(Section("Capture d'écran", null, sp));
            shotView.Children.Add(TextSection(s, on));

            // ---- raccourcis
            var hk = new StackPanel();
            hk.Children.Add(Row("Zone ou fenêtre", new HotkeyBox(cs.Hotkey, "Ctrl+Snapshot", ColisApp.Capture.HotId, v => { cs.Hotkey = v.Length == 0 ? "off" : v; cs.Save(); ColisApp.Capture.ApplyHotkey(); BuildShots(); }, on || demo)));
            hk.Children.Add(Row("Fenêtre active", new HotkeyBox(s.HotShotWin, Capturer.DefShotWin, Capturer.IdShotWin, v => { s.HotShotWin = v.Length == 0 ? "off" : v; s.Save(); Capturer.ApplyHotkeys(); BuildShots(); }, on || demo)));
            hk.Children.Add(Row("Défilante", new HotkeyBox(s.HotShotScroll, Capturer.DefShotScroll, Capturer.IdShotScroll, v => { s.HotShotScroll = v.Length == 0 ? "off" : v; s.Save(); Capturer.ApplyHotkeys(); BuildShots(); }, on || demo)));
            hk.Children.Add(Row("Lire un texte", new HotkeyBox(s.HotShotText, Capturer.DefShotText, Capturer.IdShotText, v => { s.HotShotText = v.Length == 0 ? "off" : v; s.Save(); Capturer.ApplyHotkeys(); BuildShots(); }, on || demo)));
            hk.Children.Add(Row("Après le raccourci", Chips("shot-after", new[] { new[] { "copy", "Copier l'image" }, new[] { "edit", "Annoter" }, new[] { "link", "Copier un lien" }, new[] { "none", "Juste l'enregistrer" } },
                cs.After ?? "copy", v => { cs.After = v; cs.Save(); BuildShots(); }),
                Small(cs.After == "link" ? "L'image est envoyée sur Litterbox (effacée au bout de 3 jours) et le lien est copié." :
                      cs.After == "edit" ? "La fenêtre d'annotation s'ouvre tout de suite." :
                      cs.After == "none" ? "Rangée dans Images › Captures, une vignette s'affiche : clique dessus pour l'annoter." :
                      "Prête à coller (Ctrl+V) dans Discord ou ailleurs. Clique sur la vignette qui s'affiche pour l'annoter.")));
            shotView.Children.Add(Section("Raccourcis", "Ils marchent même quand MyDashboard est en fond ou caché.", hk));

            // ---- galerie
            var files = demo ? DemoShots() : ColisApp.Capture.Recent(500);
            var gal = new StackPanel();
            if (files.Count == 0) gal.Children.Add(Small("Tes captures apparaîtront ici. Elles sont rangées dans " + ColisApp.Capture.Folder + "."));
            var wrap = new WrapPanel();
            foreach (var f in files.Take(shotShown)) wrap.Children.Add(ShotCard(f));
            gal.Children.Add(wrap);
            if (files.Count > shotShown)
            {
                var more = Ui.Button("Ghost", "Afficher plus (" + (files.Count - shotShown) + " restantes)", () => { shotShown += 24; BuildShots(); });
                more.HorizontalAlignment = HorizontalAlignment.Left; more.Margin = new Thickness(0, 6, 0, 0);
                gal.Children.Add(more);
            }
            var head = new DockPanel();
            var open = Ui.Button("Ghost", Ui.IconLabel("\uE838", "Ouvrir le dossier"), () => { Directory.CreateDirectory(ColisApp.Capture.Folder); Library.Open(ColisApp.Capture.Folder); });
            open.IsEnabled = on; DockPanel.SetDock(open, Dock.Right); head.Children.Add(open);
            head.Children.Add(Ui.Text("Mes captures", 15, FontWeights.SemiBold, "Text", new Thickness(0, 6, 0, 0)));
            var box = new StackPanel();
            box.Children.Add(head);
            var sub = Ui.Text(files.Count == 0 ? "" : files.Count + " image" + (files.Count > 1 ? "s" : "") + "  ·  clique sur une image pour l'annoter", 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 12));
            box.Children.Add(sub);
            box.Children.Add(gal);
            var card = Ui.Card(box, new Thickness(20, 14, 20, 18)); card.Margin = new Thickness(0, 0, 0, 12);
            shotView.Children.Add(card);
        }

        bool textAll;

        /// <summary>« Texte à l'écran » : lire une zone, et les derniers textes lus.</summary>
        UIElement TextSection(CapSettings s, bool on)
        {
            var sp = new StackPanel();
            var row = new WrapPanel();
            var zone = Ui.Button("Primary", Ui.IconLabel("\uE8D2", "Lire une zone de l'écran"), () => ScreenText.Read(false));
            zone.Margin = new Thickness(0, 0, 8, 8); zone.IsEnabled = on; zone.ToolTip = "Trace un rectangle autour du texte : il est lu et copié";
            row.Children.Add(zone);
            var file = Ui.Button("Ghost", Ui.IconLabel("\uE8B9", "Depuis une image…"), () =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp|Tous les fichiers|*.*" };
                if (dlg.ShowDialog(Window.GetWindow(this)) == true) ScreenText.ReadFile(dlg.FileName);
            });
            file.Margin = new Thickness(0, 0, 8, 8); file.IsEnabled = on;
            row.Children.Add(file);
            sp.Children.Add(row);
            var key = string.IsNullOrEmpty(s.HotShotText) || s.HotShotText == "off" ? "" : " Raccourci : " + s.HotShotText.Replace("+", " + ") + ", même en jeu ou quand MyDashboard est caché.";
            sp.Children.Add(Small("Un message d'erreur, une adresse de serveur, un code dans une vidéo : le texte est lu par Windows sur ton PC et copié, prêt à coller. Aucune image n'est gardée." + key, "SubText"));

            var list = demo ? DemoTexts() : ScreenText.History();
            if (list.Count > 0)
            {
                var h = Ui.Text("Derniers textes lus", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 12, 0, 4));
                sp.Children.Add(h);
                foreach (var r0 in list.Take(textAll ? ScreenText.Keep : 4))
                {
                    var r = r0;
                    var line = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                    var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
                    Action<string, string, Action, bool> add = (g, t, a, danger) =>
                    {
                        var b = Ui.Button("IconBtn", Ui.Icon(g, 13), a); b.ToolTip = t; b.IsEnabled = on; if (danger) b.Tag = "danger";
                        acts.Children.Add(b);
                    };
                    add("\uE8C8", "Copier", () => { try { Clipboard.SetText(r.Text); Shell.Current.Toast("Texte copié", "\uE8C8"); } catch { } }, false);
                    add("\uE8A7", "Ouvrir pour le corriger", () => TextWindow.Show(Window.GetWindow(this), r.Text), false);
                    add("\uE721", "Chercher sur le web", () => ScreenText.Search(r.Text), false);
                    add("\uE74D", "Retirer de la liste", () => { ScreenText.Forget(r); BuildShots(); }, true);
                    DockPanel.SetDock(acts, Dock.Right); line.Children.Add(acts);
                    var when = Ui.Text(r.When.ToString("d MMM HH:mm", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")), 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 2, 12, 0));
                    when.Width = 92; DockPanel.SetDock(when, Dock.Left); line.Children.Add(when);
                    var flat = string.Join("  ⏎  ", r.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
                    var tx = Ui.Text(flat, 12.5, FontWeights.Normal, "Text", new Thickness(0, 1, 8, 0));
                    tx.TextTrimming = TextTrimming.CharacterEllipsis; tx.ToolTip = r.Text.Length > 600 ? r.Text.Substring(0, 600) + "…" : r.Text;
                    line.Children.Add(tx);
                    sp.Children.Add(line);
                }
                if (list.Count > 4 && !textAll)
                {
                    var more = Ui.Button("Link", "Voir les " + list.Count + " textes", () => { textAll = true; BuildShots(); });
                    more.HorizontalAlignment = HorizontalAlignment.Left; more.IsEnabled = on;
                    sp.Children.Add(more);
                }
            }
            return Section("Texte à l'écran", null, sp);
        }

        static List<TextRead> DemoTexts()
        {
            var d = DateTime.Now;
            return new List<TextRead>
            {
                new TextRead { When = d.AddMinutes(-4), Text = "connect 51.38.112.47:28015" },
                new TextRead { When = d.AddMinutes(-52), Text = "Unhandled exception: 0xC0000005\r\nAccess violation reading location 0x0000000000000018" },
                new TextRead { When = d.AddHours(-26), Text = "Code promo : HIVER-2026-KX7P" },
            };
        }

        void WindowShot()
        {
            var shell = Shell.Current;
            shell.WindowState = WindowState.Minimized;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450 + shotDelay * 1000) };
            t.Tick += (o, e) => { t.Stop(); Shots.ActiveWindow(false); };
            t.Start();
        }

        UIElement ShotCard(string f)
        {
            var sp = new StackPanel { Width = 236, Margin = new Thickness(0, 0, 12, 14) };
            var th = new Border { Height = 133, CornerRadius = new CornerRadius(8), ClipToBounds = true, Cursor = Cursors.Hand, ToolTip = "Annoter",
                Background = new LinearGradientBrush(Modules.C("#1E293B"), Modules.C("#3B1D2E"), 30) };
            if (!demo)
            {
                var path = f;
                Task.Run(() => { try { return ColisApp.Capture.LoadImage(path, 472); } catch { return null; } })
                    .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => { if (t.Result != null) th.Background = new ImageBrush(t.Result) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top }; })));
                th.MouseLeftButtonUp += (o, e) => { if (!still) Annotate.Open(path); };
            }
            sp.Children.Add(th);
            var name = Ui.Text(Path.GetFileNameWithoutExtension(f), 12, FontWeights.Normal, "SubText", new Thickness(2, 6, 0, 0)); name.TextTrimming = TextTrimming.CharacterEllipsis;
            sp.Children.Add(name);
            var acts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-4, 2, 0, 0) };
            Action<string, string, Action, bool> add = (g, t, a, danger) =>
            {
                var b = Ui.Button("IconBtn", Ui.Icon(g, 13), a); b.ToolTip = t; b.IsEnabled = !still; if (danger) b.Tag = "danger";
                acts.Children.Add(b);
            };
            add("\uE70F", "Annoter", () => Annotate.Open(f), false);
            add("\uE8C8", "Copier l'image", () => { if (ColisApp.Capture.CopyImage(f)) Shell.Current.Toast("Image copiée", "\uE8C8"); }, false);
            add("\uE8D2", "Lire le texte (sur le PC)", () => ReadShot(f), false);
            add("\uE71B", "Envoyer et copier un lien (3 jours)", () => LinkShot(f), false);
            add("\uE838", "Montrer dans le dossier", () => Library.Reveal(f), false);
            add("\uE74D", "Mettre à la corbeille", () => DeleteShot(f), true);
            sp.Children.Add(acts);
            return sp;
        }

        void ReadShot(string f)
        {
            Shell.Current.Toast("Lecture du texte…", "\uE8D2");
            Task.Run(() => Shots.Ocr(f)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (t.IsFaulted) { Shell.Current.Toast("Lecture impossible : " + t.Exception.InnerException.Message, "\uE7BA"); return; }
                if (t.Result.Length == 0) { Shell.Current.Toast("Aucun texte trouvé dans l'image", "\uE7BA"); return; }
                TextWindow.Show(Window.GetWindow(this), t.Result);
            })));
        }

        void LinkShot(string f)
        {
            Shell.Current.Toast("Envoi de l'image…", "\uE71B");
            ColisApp.Capture.UploadLink(f).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (t.IsFaulted) { Shell.Current.Toast("Envoi impossible : " + t.Exception.InnerException.Message, "\uE7BA"); return; }
                try { Clipboard.SetText(t.Result); Shell.Current.Toast("Lien copié (valable 3 jours)", "\uE71B"); } catch { }
            })));
        }

        void DeleteShot(string f)
        {
            try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
            catch (Exception ex) { Shell.Current.Toast("Impossible : " + ex.Message, "\uE7BA"); }
            BuildShots();
        }

        static List<string> DemoShots()
        {
            var d = DateTime.Now;
            return Enumerable.Range(0, 7).Select(i => @"C:\Users\x\Pictures\Captures\Capture " + d.AddMinutes(-i * 37).ToString("yyyy-MM-dd HH'h'mm'm'ss") + (i == 1 ? " annotée" : "") + ".png").ToList();
        }
    }
}
