using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace MyDashboard.ColisApp
{
    /// <summary>Le mode « Téléphone » de Colis : un QR code à viser, le téléphone télécharge les fichiers (et peut en envoyer) par le Wi-Fi.</summary>
    public class PhoneView : Grid
    {
        static readonly Color Green = Modules.C("#34D399"), Red = Modules.C("#F87171"), Amber = Modules.C("#FBBF24");
        readonly bool demo;
        readonly List<string> paths = new List<string>();
        readonly StackPanel content = new StackPanel { Margin = new Thickness(0, 0, 10, 16) };
        readonly DispatcherTimer redraw = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        string error; bool starting;
        // rendus
        bool demoRunning; List<PhoneShare.Activity> demoLog; string demoProgress;

        public PhoneView(bool demo)
        {
            this.demo = demo;
            Children.Add(new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            PhoneShare.Changed += () => Dispatcher.BeginInvoke(new Action(() => { if (!redraw.IsEnabled) redraw.Start(); }));
            redraw.Tick += (s, e) => { redraw.Stop(); Draw(); };
            Draw();
        }

        public void Shown() { Draw(); }
        bool Running { get { return demo ? demoRunning : PhoneShare.Running; } }

        public void AddPaths(IEnumerable<string> l)
        {
            foreach (var p in l)
            {
                if (Directory.Exists(p)) { foreach (var f in Directory.GetFiles(p)) if (!paths.Contains(f)) paths.Add(f); }
                else if (File.Exists(p) && !paths.Contains(p)) paths.Add(p);
            }
            if (!demo) PhoneShare.SetFiles(paths);
            Draw();
        }

        static Border Section(string title, string sub, UIElement body)
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text(title, 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            if (sub != null) sp.Children.Add(Ui.Text(sub, 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0)));
            sp.Children.Add(new Border { Margin = new Thickness(0, 12, 0, 0), Child = body });
            var c = Ui.Card(sp, new Thickness(20, 14, 20, 18)); c.Margin = new Thickness(0, 0, 0, 12);
            return c;
        }

        void Draw()
        {
            content.Children.Clear();
            bool run = Running;

            // ---- 1. fichiers
            var files = new StackPanel();
            if (paths.Count == 0)
            {
                var zone = new Grid { Height = 118 };
                zone.Children.Add(new Rectangle { RadiusX = 14, RadiusY = 14, Stroke = new SolidColorBrush(Color.FromArgb(0x2E, 255, 255, 255)), StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 5, 4 } });
                var zs = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                zs.Children.Add(Ui.Text("Glisse tes fichiers ici, sur la fenêtre", 14, FontWeights.SemiBold, "Text", new Thickness(0), TextAlignment.Center));
                var bs = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
                var add = Ui.Button("Ghost", Ui.IconLabel("", "Choisir des fichiers"), Pick); add.Margin = new Thickness(0, 0, 8, 0); add.IsEnabled = !demo;
                bs.Children.Add(add);
                zs.Children.Add(bs);
                zone.Children.Add(zs);
                files.Children.Add(zone);
                files.Children.Add(Ui.Text("Facultatif : sans fichier, le téléphone pourra quand même t'en envoyer.", 12, FontWeights.Normal, "FaintText", new Thickness(2, 8, 0, 0)));
            }
            else
            {
                var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                var acts = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(acts, Dock.Right);
                var more = Ui.Button("Link", Ui.IconLabel("", "Ajouter"), Pick); more.Margin = new Thickness(0, 0, 14, 0); more.IsEnabled = !demo;
                var clear = Ui.Button("Link", Ui.IconLabel("", "Tout retirer"), () => { paths.Clear(); if (!demo) PhoneShare.SetFiles(paths); Draw(); });
                acts.Children.Add(more); acts.Children.Add(clear);
                head.Children.Add(acts);
                long total = paths.Where(File.Exists).Sum(p => new FileInfo(p).Length);
                head.Children.Add(Ui.Text(paths.Count + " fichier" + (paths.Count > 1 ? "s" : "") + "  ·  " + PhoneShare.Size(total), 12.5, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0)));
                files.Children.Add(head);
                List<PhoneShare.Shared> shared; lock (PhoneShare.Files) shared = PhoneShare.Files.ToList();
                foreach (var p in paths.ToList())
                {
                    var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                    var path = p;
                    var x = Ui.Button("IconBtn", Ui.Icon("", 11), () => { paths.Remove(path); if (!demo) PhoneShare.SetFiles(paths); Draw(); });
                    DockPanel.SetDock(x, Dock.Right); row.Children.Add(x);
                    var sh = shared.FirstOrDefault(f => f.Path == p);
                    var right = Ui.Text((File.Exists(p) ? PhoneShare.Size(new FileInfo(p).Length) : "") + (sh != null && sh.Downloads > 0 ? "  ·  ✓ téléchargé" + (sh.Downloads > 1 ? " " + sh.Downloads + " fois" : "") : ""), 12, FontWeights.Normal, "FaintText", new Thickness(10, 1, 10, 0));
                    if (sh != null && sh.Downloads > 0) right.Foreground = new SolidColorBrush(Green);
                    DockPanel.SetDock(right, Dock.Right); row.Children.Add(right);
                    var n = Ui.Text(System.IO.Path.GetFileName(p), 13, FontWeights.Normal, "Text", new Thickness(0)); n.TextWrapping = TextWrapping.NoWrap; n.TextTrimming = TextTrimming.CharacterEllipsis;
                    row.Children.Add(n);
                    files.Children.Add(row);
                }
            }
            content.Children.Add(Section("1.  Les fichiers à mettre sur le téléphone", null, files));

            // ---- 2. partager
            var share = new StackPanel();
            if (!run)
            {
                var go = Ui.Button("Primary", Ui.IconLabel("", starting ? "Préparation…" : "Afficher le QR code"), StartShare);
                go.Padding = new Thickness(18, 11, 18, 11); go.HorizontalAlignment = HorizontalAlignment.Left; go.IsEnabled = !demo && !starting;
                share.Children.Add(go);
                share.Children.Add(Ui.Text("Le téléphone doit être sur le même réseau que le PC (le Wi-Fi de ta box). Rien ne passe par Internet, il n'y a pas de limite de taille. "
                    + "La première fois, Windows demande l'autorisation d'ouvrir le pare-feu, seulement pour les appareils de ta maison.", 12, FontWeights.Normal, "FaintText", new Thickness(0, 12, 0, 0)));
                if (error != null) { var e = Ui.Text(error, 12.5, FontWeights.SemiBold, "Text", new Thickness(0, 10, 0, 0)); e.Foreground = new SolidColorBrush(Red); share.Children.Add(e); }
                content.Children.Add(Section("2.  Montre le QR code au téléphone", null, share));
            }
            else
            {
                string url = demo ? "http://192.168.1.23:8765/k7Hq2mXa9pLw" : PhoneShare.Url;
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                var img = new Image { Source = Qr.Image(Qr.Encode(url), 6), Width = 210, Height = 210, SnapsToDevicePixels = true };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
                var qb = new Border { CornerRadius = new CornerRadius(12), Background = Brushes.White, Padding = new Thickness(4), Child = img, VerticalAlignment = VerticalAlignment.Top };
                g.Children.Add(qb);
                var tx = new StackPanel { Margin = new Thickness(22, 2, 0, 0) };
                Grid.SetColumn(tx, 1);
                tx.Children.Add(Ui.Text("Vise ce code avec l'appareil photo du téléphone", 16, FontWeights.SemiBold, "Text", new Thickness(0)));
                tx.Children.Add(Ui.Text("Une page s'ouvre : touche « Télécharger » à côté de chaque fichier. Sur la même page, « Envoyer vers le PC » fait le chemin inverse (photos, vidéos…).", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 6, 0, 0)));
                var u = new TextBox { Text = url, IsReadOnly = true, Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 300 };
                u.SetResourceReference(FrameworkElement.StyleProperty, "Field");
                tx.Children.Add(u);
                tx.Children.Add(Ui.Text("Ou tape cette adresse dans le navigateur du téléphone.", 11.5, FontWeights.Normal, "FaintText", new Thickness(2, 4, 0, 0)));
                var bs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
                var stop = Ui.Button("Ghost", Ui.IconLabel("", "Arrêter le partage"), () => { if (!demo) PhoneShare.Stop(); Draw(); }); stop.Margin = new Thickness(0, 0, 8, 0);
                var open = Ui.Button("Ghost", Ui.IconLabel("", "Fichiers reçus"), () => { try { Directory.CreateDirectory(PhoneShare.ReceiveDir); Process.Start("explorer.exe", "\"" + PhoneShare.ReceiveDir + "\""); } catch { } });
                bs.Children.Add(stop); bs.Children.Add(open);
                tx.Children.Add(bs);
                tx.Children.Add(Ui.Text("S'arrête tout seul après 30 minutes sans activité, ou à la fermeture de MyDashboard.", 11.5, FontWeights.Normal, "FaintText", new Thickness(2, 10, 0, 0)));
                g.Children.Add(tx);
                share.Children.Add(g);

                var prog = demo ? demoProgress : PhoneShare.Progress;
                if (prog != null) { var pt = Ui.Text("● " + prog, 13, FontWeights.SemiBold, "Text", new Thickness(0, 16, 0, 0)); pt.Foreground = new SolidColorBrush(Green); share.Children.Add(pt); }
                List<PhoneShare.Activity> log; if (demo) log = demoLog ?? new List<PhoneShare.Activity>(); else lock (PhoneShare.Log) log = PhoneShare.Log.ToList();
                if (log.Count > 0)
                {
                    var lp = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
                    foreach (var a in log.Take(8))
                    {
                        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                        if (a.Received && a.Path != null)
                        {
                            var ap = a.Path;
                            var b = Ui.Button("Link", Ui.IconLabel("", "Ouvrir"), () => { try { Process.Start("explorer.exe", "/select,\"" + ap + "\""); } catch { } });
                            DockPanel.SetDock(b, Dock.Right); row.Children.Add(b);
                        }
                        var t = Ui.Text(a.When.ToString("HH:mm") + "   " + a.Text, 12.5, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0));
                        if (a.Received) t.SetResourceReference(TextBlock.ForegroundProperty, "Text");
                        row.Children.Add(t);
                        lp.Children.Add(row);
                    }
                    share.Children.Add(lp);
                }
                var c = Section("2.  Montre le QR code au téléphone", null, share);
                c.BorderBrush = new SolidColorBrush(Color.FromArgb(0x70, Green.R, Green.G, Green.B)); c.BorderThickness = new Thickness(1);
                content.Children.Add(c);
            }
        }

        void Pick()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Fichiers à mettre sur le téléphone" };
            if (d.ShowDialog(Window.GetWindow(this)) == true) AddPaths(d.FileNames);
        }

        void StartShare()
        {
            if (demo || starting) return;
            error = null; starting = true; Draw();
            Task.Run(() => PhoneShare.FirewallReady()).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (t.Result) { Begin(); return; }
                Process p;
                try { p = Process.Start(new ProcessStartInfo(Updater.ExePath, PhoneShare.FirewallFlag) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }); }
                catch (Win32Exception) { starting = false; error = "Autorisation du pare-feu refusée : le téléphone ne pourra pas joindre le PC."; Draw(); return; }
                catch (Exception ex) { starting = false; error = ex.Message; Draw(); return; }
                Task.Run(() => { p.WaitForExit(60000); return p.HasExited ? p.ExitCode : -1; }).ContinueWith(t2 => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (t2.Result != 0) { starting = false; error = "Le pare-feu n'a pas pu être ouvert : le téléphone risque de ne pas joindre le PC."; Draw(); return; }
                    Begin();
                })));
            })));
        }

        void Begin()
        {
            starting = false;
            try { PhoneShare.SetFiles(paths); PhoneShare.Start(); }
            catch (Exception ex) { error = "Partage impossible : " + ex.Message; }
            Draw();
        }

        /// <summary>Rendus : 0 = vide, 1 = QR affiché avec des fichiers et de l'activité.</summary>
        public void DemoState(int i)
        {
            paths.Clear();
            if (i == 0) { demoRunning = false; Draw(); return; }
            var dir = System.IO.Path.GetDirectoryName(Updater.ExePath);
            paths.Add(Updater.ExePath);
            foreach (var f in Directory.GetFiles(dir).Where(f => f != Updater.ExePath).Take(2)) paths.Add(f);
            demoRunning = true;
            demoProgress = "Réception de « VID_20261206_181204.mp4 » : 62 %";
            demoLog = new List<PhoneShare.Activity> {
                new PhoneShare.Activity { When = DateTime.Now.AddMinutes(-1), Text = "« IMG_20261206_175512.jpg » reçu du téléphone", Received = true, Path = Updater.ExePath },
                new PhoneShare.Activity { When = DateTime.Now.AddMinutes(-3), Text = "« " + System.IO.Path.GetFileName(Updater.ExePath) + " » téléchargé par le téléphone" } };
            Draw();
        }
    }
}
