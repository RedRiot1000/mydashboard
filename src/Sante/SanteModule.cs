using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.SanteApp
{
    /// <summary>« Santé des disques » : état SMART, erreurs du journal, usure des SSD, et alerte quand un disque se dégrade.</summary>
    public class SanteModule : Module
    {
        SantePage page;
        public static List<DiskInfo> Cache;
        public override string Id { get { return "sante"; } }
        public override string Title { get { return "Santé des disques"; } }
        public override string Blurb { get { return "Savoir si un disque va lâcher avant qu'il lâche : secteurs abîmés, usure des SSD, erreurs."; } }
        public override string Glyph { get { return ""; } }
        public override Color[] Colors { get { return SantePage.Palette; } }
        protected override FrameworkElement Build() { page = new SantePage(Shell.Current.Still); return page; }
        public override void OnShown() { page.Reload(false); }
        public override void SelectTab(int i) { var v = View; page.Demo(i); }
        public override bool Busy { get { return page != null && page.Testing; } }
        public override string BusyText { get { return "Un test de vitesse de disque est en cours."; } }
        public override void Cancel() { if (page != null) page.StopTest(); }

        public override HomeStatus GetHomeStatus()
        {
            var l = Cache;
            if (l == null) { try { l = Health.Load(false); Cache = l; } catch { return null; } }
            if (l.Count == 0) return null;
            var bad = l.Where(d => d.Level == 2).ToList();
            var warn = l.Where(d => d.Level == 1).ToList();
            if (bad.Count > 0) return new HomeStatus(string.Join(", ", bad.Select(Short)) + (bad.Count > 1 ? " vont lâcher" : " va lâcher"), HomeStatus.Tone.Warn);
            if (warn.Count > 0) return new HomeStatus(string.Join(", ", warn.Select(Short)) + " à surveiller", HomeStatus.Tone.Warn);
            return new HomeStatus(l.Count + " disque" + (l.Count > 1 ? "s" : "") + " en bonne santé", HomeStatus.Tone.Good);
        }

        static string Short(DiskInfo d) { return d.Letters.Count > 0 ? string.Join(" ", d.Letters) : d.Model; }

        // ================================================================== alerte au démarrage

        static string SeenPath { get { return Path.Combine(Health.Dir, "vu.txt"); } }

        public static void AtStartup(Shell shell)
        {
            if (shell.Still || !shell.VisibleModules.Any(m => m.Id == "sante")) return;
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(25) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                Task.Run(() => Health.Load(false)).ContinueWith(r =>
                {
                    if (r.IsFaulted) return;
                    Cache = r.Result;
                    DateTime seen = DateTime.MinValue;
                    bool first = !File.Exists(SeenPath);
                    try { if (!first) seen = DateTime.Parse(File.ReadAllText(SeenPath).Trim(), CultureInfo.InvariantCulture); } catch { }
                    var latest = r.Result.Where(d => d.LastEvent > DateTime.MinValue).Select(d => d.LastEvent).DefaultIfEmpty(DateTime.MinValue).Max();
                    var worse = r.Result.Where(d => d.Level >= 1 && (first ? d.Level == 2 : d.LastEvent > seen)).ToList();
                    try { Directory.CreateDirectory(Health.Dir); File.WriteAllText(SeenPath, (latest > seen ? latest : seen == DateTime.MinValue ? DateTime.Now : seen).ToString("o", CultureInfo.InvariantCulture)); } catch { }
                    if (worse.Count == 0) return;
                    shell.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        var d = worse.OrderByDescending(x => x.Level).First();
                        shell.Notify("Disque " + d.Name + " : " + d.Verdict.ToLowerInvariant(), first ? "Des erreurs graves ont été trouvées. Ouvre « Santé des disques » pour savoir quoi faire." : "Nouvelles erreurs depuis la dernière fois. Ouvre « Santé des disques » pour savoir quoi faire.", "sante");
                    }));
                });
            };
            t.Start();
        }
    }

    public class SantePage : Grid
    {
        public static readonly Color[] Palette = { Modules.C("#0F766E"), Modules.C("#14B8A6"), Modules.C("#2DD4BF") };
        static readonly Color Green = Modules.C("#34D399"), Red = Modules.C("#F87171"), Amber = Modules.C("#FBBF24"), Grey = Modules.C("#9AA0B4");
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        readonly bool still;
        readonly StackPanel content = new StackPanel { Margin = new Thickness(0, 0, 10, 18) };
        List<DiskInfo> disks;
        bool loading, reading;
        string message; bool messageBad;
        DateTime smartWhen;
        List<SpeedResult> speeds = Speed.History();
        DiskInfo testing; string testStep; double testPct; bool testStop; DateTime lastDraw;
        string speedErr; DiskInfo speedErrDisk;
        public bool Testing { get { return testing != null; } }
        public void StopTest() { testStop = true; }

        public SantePage(bool still)
        {
            this.still = still;
            System.Windows.Documents.TextElement.SetFontFamily(this, (FontFamily)Application.Current.FindResource("Ui"));
            var outer = new DockPanel { Margin = new Thickness(28, 22, 18, 0) };
            Children.Add(outer);
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            titleRow.Children.Add(Ui.GlyphTile("", 42, 20, 13, Palette));
            var tt = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            tt.Children.Add(Ui.Text("Santé des disques", 22, FontWeights.Bold, "Text", new Thickness(0)));
            tt.Children.Add(Ui.Text("Savoir si un disque va lâcher, avant qu'il lâche", 12, FontWeights.Normal, "FaintText", new Thickness(0, -2, 0, 0)));
            titleRow.Children.Add(tt);
            DockPanel.SetDock(titleRow, Dock.Top); outer.Children.Add(titleRow);
            outer.Children.Add(new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            if (!still) Reload(false); else Draw();
        }

        public void Reload(bool record)
        {
            if (still || loading) return;
            loading = true;
            if (disks == null) Draw();
            Task.Run(() => Health.Load(record)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                loading = false;
                bool first = disks == null;
                if (t.IsFaulted) { message = "Lecture impossible : " + t.Exception.InnerException.Message; messageBad = true; }
                else { disks = t.Result; SanteModule.Cache = disks; var sf = Health.LoadSmart(); smartWhen = sf != null ? sf.When : DateTime.MinValue; }
                Draw();
                if (first) Anim.Arrive(content);
            })));
        }

        void ReadSmart()
        {
            if (still || reading) return;
            reading = true; message = null; Draw();
            Task.Run(() => Health.RequestSmart()).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                reading = false;
                var err = t.IsFaulted ? t.Exception.InnerException.Message : t.Result;
                if (err != null) { message = "Vérification détaillée impossible : " + err + "."; messageBad = true; Draw(); return; }
                var sf = Health.LoadSmart();
                message = sf != null && sf.Error != null ? "Lu, avec des trous : " + sf.Error : null; messageBad = false;
                Reload(true);
            })));
        }

        // =============================================================== dessin

        static TextBlock Small(string s, string key = "FaintText")
        {
            var t = Ui.Text(s, 12, FontWeights.Normal, key, new Thickness(0, 6, 8, 0)); t.TextWrapping = TextWrapping.Wrap; return t;
        }

        static string Ago(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalMinutes < 2) return "à l'instant";
            if (d.TotalHours < 1) return "il y a " + (int)d.TotalMinutes + " min";
            if (d.TotalHours < 24) return "il y a " + (int)d.TotalHours + " h";
            if (d.TotalDays < 2) return "hier";
            return "le " + t.ToString("d MMMM", Fr);
        }

        void Draw()
        {
            content.Children.Clear();

            // ---- vérification détaillée
            var top = new DockPanel();
            var go = Ui.Button("Primary", Ui.IconLabel("", reading ? "Lecture…" : "Vérification détaillée"), ReadSmart);
            go.IsEnabled = !still && !reading && !loading; go.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(go, Dock.Right); top.Children.Add(go);
            var tx = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
            tx.Children.Add(Ui.Text(smartWhen > DateTime.MinValue ? "État détaillé lu " + Ago(smartWhen) : "État détaillé jamais lu", 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            var ex = Small("Sans rien demander, MyDashboard lit l'avis de Windows et les erreurs de disque de son journal, et te prévient s'il en apparaît de nouvelles. "
                + "La vérification détaillée lit en plus ce que chaque disque sait de lui-même (secteurs abîmés, usure, température) : Windows demande l'autorisation administrateur pour ça. "
                + "Chaque lecture est gardée pour voir si un disque empire.", "SubText");
            tx.Children.Add(ex);
            top.Children.Add(tx);
            var card = Ui.Card(top, new Thickness(20, 14, 20, 16)); card.Margin = new Thickness(0, 0, 0, 12);
            content.Children.Add(card);
            if (message != null)
            {
                var m = Small(message); m.Foreground = new SolidColorBrush(messageBad ? Red : Amber); m.Margin = new Thickness(4, 0, 0, 10);
                content.Children.Add(m);
            }

            if (disks == null) { content.Children.Add(Small(loading ? "Lecture des disques…" : "")); return; }
            foreach (var d in disks.OrderByDescending(x => x.Level).ThenBy(x => x.Index)) content.Children.Add(DiskCard(d));
            var note = Ui.Text("Un disque peut aussi lâcher d'un coup sans aucun signe avant-coureur : rien ne remplace une copie de ce qui compte sur un deuxième disque.", 11.5, FontWeights.Normal, "FaintText", new Thickness(4, 2, 0, 0));
            note.TextWrapping = TextWrapping.Wrap;
            content.Children.Add(note);
        }

        UIElement DiskCard(DiskInfo d)
        {
            var col = d.Level == 2 ? Red : d.Level == 1 ? Amber : Green;
            var sp = new StackPanel();
            var top = new DockPanel();
            var badge = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 3, 10, 4), VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(Color.FromArgb(0x30, col.R, col.G, col.B)),
                Child = new TextBlock { Text = d.Verdict, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(col) } };
            DockPanel.SetDock(badge, Dock.Right); top.Children.Add(badge);
            var ic = Ui.GlyphTile("", 40, 18, 12, d.Level == 2 ? new[] { Modules.C("#DC2626"), Modules.C("#EF4444"), Modules.C("#F87171") } : d.Level == 1 ? new[] { Modules.C("#D97706"), Modules.C("#F59E0B"), Modules.C("#FBBF24") } : Palette);
            ic.Margin = new Thickness(0, 0, 13, 0); ic.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(ic, Dock.Left); top.Children.Add(ic);
            var tx = new StackPanel();
            tx.Children.Add(Ui.Text(d.Letters.Count > 0 ? string.Join(" ", d.Letters) + "   " + d.Model : d.Model, 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            var kind = (d.Media == "HDD" ? "Disque dur" : d.Media == "SSD" ? "SSD" : "Disque") + (d.Bus.Length > 0 ? " " + d.Bus : "") + "  ·  " + Health.SizeText(d.Size) + "  ·  disque n° " + d.Index;
            tx.Children.Add(Ui.Text(kind, 12, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)));
            top.Children.Add(tx);
            sp.Children.Add(top);

            var adv = Ui.Text(d.Advice, 13, FontWeights.Normal, d.Level > 0 ? "Text" : "SubText", new Thickness(53, 10, 0, 4)); adv.TextWrapping = TextWrapping.Wrap;
            sp.Children.Add(adv);

            var g = new Grid { Margin = new Thickness(53, 6, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            int row = 0;
            foreach (var f in d.Facts)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var l = Ui.Text(f.Label, 12.5, FontWeights.Normal, "SubText", new Thickness(0, 3, 10, 3));
                if (f.Hint != null) { l.ToolTip = f.Hint; l.TextDecorations = null; }
                var v = Ui.Text(f.Value, 12.5, f.Tone > 0 ? FontWeights.SemiBold : FontWeights.Normal, "Text", new Thickness(0, 3, 0, 3));
                if (f.Tone > 0) v.Foreground = new SolidColorBrush(f.Tone == 2 ? Red : Amber);
                if (f.Hint != null) v.ToolTip = f.Hint;
                Grid.SetRow(l, row); Grid.SetRow(v, row); Grid.SetColumn(v, 1);
                g.Children.Add(l); g.Children.Add(v);
                row++;
            }
            sp.Children.Add(g);
            if (d.Smart == null && smartWhen > DateTime.MinValue) sp.Children.Add(new Border { Margin = new Thickness(53, 4, 0, 0), Child = Small("Ce disque ne donne pas son état détaillé (souvent un disque USB ou derrière un contrôleur RAID).") });
            if (d.LastEvent > DateTime.MinValue) sp.Children.Add(new Border { Margin = new Thickness(53, 0, 0, 0), Child = Small("Dernière erreur dans le journal : " + d.LastEvent.ToString("dddd d MMMM à HH:mm", Fr) + (d.Recent > 0 ? "  ·  " + d.Recent + " cette semaine" : "")) });

            sp.Children.Add(SpeedRow(d));

            var c = Ui.Card(sp, new Thickness(20, 16, 20, 16)); c.Margin = new Thickness(0, 0, 0, 10);
            if (d.Level == 2) { c.BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, Red.R, Red.G, Red.B)); c.BorderThickness = new Thickness(1); }
            return c;
        }

        // =============================================================== vitesse

        UIElement SpeedRow(DiskInfo d)
        {
            var box = new DockPanel { Margin = new Thickness(53, 12, 0, 0) };
            var line = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 10, 0, 0), Margin = new Thickness(53, 10, 0, 0) };
            line.SetResourceReference(Border.BorderBrushProperty, "Line");
            box.Margin = new Thickness(0);
            line.Child = box;
            string letter = d.Letters.Count > 0 ? d.Letters[0] : null;
            bool mine = testing != null && testing.Index == d.Index;
            if (letter != null && d.Level < 2)
            {
                var b = Ui.Button("Ghost", Ui.IconLabel(mine ? "" : "", mine ? "Arrêter" : "Tester la vitesse"), () => { if (mine) testStop = true; else RunSpeed(d, letter); });
                b.IsEnabled = !still && (mine || testing == null);
                b.VerticalAlignment = VerticalAlignment.Top; b.Margin = new Thickness(12, 0, 0, 0);
                DockPanel.SetDock(b, Dock.Right); box.Children.Add(b);
            }
            var tx = new StackPanel();
            var last = Speed.Last(d, speeds);
            if (mine)
            {
                tx.Children.Add(Ui.Text("Test de vitesse en cours : " + testStep.ToLowerInvariant() + " " + (int)(testPct * 100) + " %", 13, FontWeights.SemiBold, "Text", new Thickness(0)));
                var bar = new Grid { Height = 5, Margin = new Thickness(0, 8, 0, 0), MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, Width = 420 };
                bar.Children.Add(new Border { CornerRadius = new CornerRadius(2.5), Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)) });
                int stage = testStep == "Écriture" ? 0 : testStep == "Lecture" ? 1 : 2;
                bar.Children.Add(new Border { CornerRadius = new CornerRadius(2.5), Background = Ui.Gradient(Palette), HorizontalAlignment = HorizontalAlignment.Left, Width = 420 * Math.Min(1, (stage + testPct) / 3) });
                tx.Children.Add(bar);
            }
            else if (last != null)
            {
                string verdict;
                int lv = Speed.Judge(d, last, Speed.Best(d, speeds, last), out verdict);
                var head = Ui.Text("Lecture " + Speed.Mb(last.Read) + "   ·   Écriture " + Speed.Mb(last.Write) + "   ·   Temps d'accès " + Speed.AccessText(last.Access), 13, FontWeights.SemiBold, "Text", new Thickness(0));
                tx.Children.Add(head);
                var v = Small(verdict + "  Testé " + Ago(last.When) + ".", "SubText"); v.Margin = new Thickness(0, 3, 0, 0);
                if (lv > 0) v.Foreground = new SolidColorBrush(lv == 2 ? Red : Amber);
                tx.Children.Add(v);
            }
            else if (letter == null) tx.Children.Add(Small("Pas de lettre de lecteur : vitesse pas mesurable.", "FaintText"));
            else if (d.Level == 2) tx.Children.Add(Small("Pas de test de vitesse sur un disque qui lâche : le test écrit 512 Mo et le fatiguerait encore. Copie d'abord ce qui compte.", "FaintText"));
            else tx.Children.Add(Small("Vitesse jamais testée. Le test écrit puis relit un fichier de 512 Mo (effacé tout seul), environ 10 secondes. Refais-le de temps en temps : un disque qui ralentit est souvent un disque qui fatigue.", "FaintText"));
            if (speedErr != null && speedErrDisk.Index == d.Index) { var e = Small("Test impossible : " + speedErr, "FaintText"); e.Foreground = new SolidColorBrush(Red); tx.Children.Add(e); }
            if (d.Level == 2 && last != null) tx.Children.Add(Small("Nouveau test désactivé : ce disque lâche.", "FaintText"));
            box.Children.Add(tx);
            return line;
        }

        void RunSpeed(DiskInfo d, string letter)
        {
            if (still || testing != null) return;
            testing = d; testStep = "Écriture"; testPct = 0; testStop = false; speedErr = null;
            Draw();
            System.Threading.Tasks.Task.Run(() => Speed.Run(d, letter, 512, (st, p) =>
            {
                testStep = st; testPct = p;
                if ((DateTime.Now - lastDraw).TotalMilliseconds > 250) { lastDraw = DateTime.Now; Dispatcher.BeginInvoke(new Action(Draw)); }
            }, () => testStop)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                testing = null;
                if (t.IsFaulted) { speedErr = t.Exception.InnerException.Message; speedErrDisk = d; }
                speeds = Speed.History();
                Draw();
                if (!t.IsFaulted && t.Result != null) Shell.Current.Toast("Vitesse de " + letter + " : " + Speed.Mb(t.Result.Read) + " en lecture", "");
            })));
        }

        // =============================================================== rendus

        /// <summary>0 = état réel lu en direct (journal + dernier relevé), 1 = exemple avec relevé détaillé.</summary>
        public void Demo(int i)
        {
            if (i == 0)
            {
                try { disks = Health.Load(false); var sf = Health.LoadSmart(); smartWhen = sf != null ? sf.When : DateTime.MinValue; } catch (Exception ex) { message = ex.Message; messageBad = true; }
                Draw();
                return;
            }
            var now = DateTime.Now;
            smartWhen = now.AddMinutes(-1);
            var a = new DiskInfo { Index = 0, Model = "ST2000DX001-1CM164", Media = "HDD", Bus = "SATA", Size = 2000398934016, Letters = { "D:" }, BadBlocks = 15, Paging = 230, Retries = 80, LastEvent = now.AddDays(-2), Recent = 3, SmartWhen = smartWhen };
            a.Smart = new SmartRaw { HasAta = true, Attrs = { new SmartAttr { Id = 5, Value = 90, Raw = 312 }, new SmartAttr { Id = 197, Value = 100, Raw = 8 }, new SmartAttr { Id = 198, Value = 100, Raw = 8 }, new SmartAttr { Id = 199, Value = 200, Raw = 0 }, new SmartAttr { Id = 9, Value = 40, Raw = 41230 }, new SmartAttr { Id = 194, Value = 38, Raw = 38 } } };
            a.Previous = new Snapshot { When = now.AddDays(-12), Realloc = 280, Crc = 0 };
            var b = new DiskInfo { Index = 2, Model = "CT2000BX500SSD1", Media = "SSD", Bus = "SATA", Size = 2000398934016, Letters = { "F:" } };
            b.Smart = new SmartRaw { HasAta = true, Attrs = { new SmartAttr { Id = 5, Value = 100, Raw = 0 }, new SmartAttr { Id = 197, Value = 100, Raw = 0 }, new SmartAttr { Id = 199, Value = 100, Raw = 14 }, new SmartAttr { Id = 202, Value = 91, Raw = 9 }, new SmartAttr { Id = 9, Value = 100, Raw = 6120 }, new SmartAttr { Id = 194, Value = 36, Raw = 36 } } };
            b.Previous = new Snapshot { When = now.AddDays(-12), Realloc = 0, Crc = 2 };
            var c = new DiskInfo { Index = 3, Model = "Fanxiang S880E 2TB", Media = "SSD", Bus = "NVMe", Size = 2000398934016, Letters = { "C:" } };
            c.Smart = new SmartRaw { HasCounters = true, Wear = 3, Temp = 41, TempMax = 68, Hours = 2210, ReadUnc = 0 };
            var e = new DiskInfo { Index = 1, Model = "Samsung SSD 870 EVO 500GB", Media = "SSD", Bus = "SATA", Size = 500107862016, Letters = { "E:" } };
            e.Smart = new SmartRaw { HasAta = true, Attrs = { new SmartAttr { Id = 5, Value = 100, Raw = 0 }, new SmartAttr { Id = 177, Value = 97, Raw = 31 }, new SmartAttr { Id = 199, Value = 100, Raw = 0 }, new SmartAttr { Id = 9, Value = 99, Raw = 3870 }, new SmartAttr { Id = 190, Value = 66, Raw = 34 } } };
            disks = new List<DiskInfo> { a, b, c, e };
            b.Serial = "F1"; c.Serial = "C1"; e.Serial = "E1";
            speeds = new List<SpeedResult> {
                new SpeedResult { When = now.AddDays(-40), Serial = "F1", Read = 512, Write = 468, Access = 0.11 },
                new SpeedResult { When = now.AddDays(-1), Serial = "F1", Read = 301, Write = 122, Access = 0.19 },
                new SpeedResult { When = now.AddHours(-3), Serial = "C1", Read = 2310, Write = 1650, Access = 0.06 } };
            foreach (var d in disks) Health.Judge(d);
            Draw();
        }
    }
}
