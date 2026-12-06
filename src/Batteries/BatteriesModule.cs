using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.BatteriesApp
{
    /// <summary>« Batteries » : casque, manettes et appareils Bluetooth au même endroit, avec une alerte avant la panne.</summary>
    public class BatteriesModule : Module
    {
        BatteriesPage page;
        public override string Id { get { return "batteries"; } }
        public override string Title { get { return "Batteries"; } }
        public override string Blurb { get { return "La batterie du casque, des manettes et des appareils Bluetooth, et une alerte avant qu'ils s'éteignent."; } }
        public override string Glyph { get { return ""; } }
        public override Color[] Colors { get { return BatteriesPage.Palette; } }
        protected override FrameworkElement Build() { page = new BatteriesPage(Shell.Current.Still); return page; }
        public override void OnShown() { page.Shown(); }
        public override void OnHidden() { if (page != null) page.Hidden(); }
        /// <summary>Rendus : 0 = état réel, 1 = exemple.</summary>
        public override void SelectTab(int i) { var v = View; page.Demo(i); }

        public override HomeStatus GetHomeStatus()
        {
            var l = Store.Latest;
            if (l == null) return null;
            var on = l.Where(r => !r.Off && r.Percent >= 0).OrderBy(r => r.Percent).ToList();
            if (on.Count == 0) return new HomeStatus(l.Count == 0 ? "Aucun appareil trouvé" : "Appareils éteints", HomeStatus.Tone.Neutral);
            var low = on[0];
            var txt = string.Join("  ·  ", on.Take(2).Select(r => BatteriesPage.ShortName(r) + " " + r.Percent + " %" + (r.Charging ? " ⚡" : "")));
            return new HomeStatus(txt, low.Percent <= Store.Settings.Threshold && !low.Charging ? HomeStatus.Tone.Warn : HomeStatus.Tone.Good);
        }

        // ================================================================== relevé en fond

        static DispatcherTimer timer;
        static bool polling;
        public static event Action Polled;

        public static void AtStartup(Shell shell)
        {
            if (shell.Still || timer != null) return;
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            timer.Tick += (s, e) =>
            {
                timer.Interval = TimeSpan.FromMinutes(2);
                if (!shell.VisibleModules.Any(m => m.Id == "batteries")) return;
                PollNow(shell);
            };
            timer.Start();
        }

        public static void PollNow(Shell shell)
        {
            if (polling) return;
            polling = true;
            Task.Run(() => Store.Poll()).ContinueWith(t => shell.Dispatcher.BeginInvoke(new Action(() =>
            {
                polling = false;
                if (t.IsFaulted) return;
                foreach (var r in t.Result)
                    shell.Notify(r.Name + " : " + r.Percent + " %", "Plus beaucoup de batterie : pense à le recharger.", "batteries");
                var h = Polled; if (h != null) h();
            })));
        }
    }

    public class BatteriesPage : Grid
    {
        public static readonly Color[] Palette = { Modules.C("#84CC16"), Modules.C("#22C55E"), Modules.C("#10B981") };
        static readonly Color Green = Modules.C("#34D399"), Red = Modules.C("#F87171"), Amber = Modules.C("#FBBF24"), Grey = Modules.C("#6B7280");
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        readonly bool still;
        readonly StackPanel content = new StackPanel { Margin = new Thickness(0, 0, 10, 18) };
        readonly WrapPanel cards = new WrapPanel();
        TextBlock status;
        List<Reading> demo; List<Store.Track> demoTracks;

        public BatteriesPage(bool still)
        {
            this.still = still;
            System.Windows.Documents.TextElement.SetFontFamily(this, (FontFamily)Application.Current.FindResource("Ui"));
            var outer = new DockPanel { Margin = new Thickness(28, 22, 18, 0) };
            Children.Add(outer);
            var head = new DockPanel { Margin = new Thickness(0, 0, 10, 14) };
            var refresh = Ui.Button("Ghost", Ui.IconLabel("", "Relire"), () => { if (!still) BatteriesModule.PollNow(Shell.Current); });
            refresh.IsEnabled = !still; refresh.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(refresh, Dock.Right); head.Children.Add(refresh);
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(Ui.GlyphTile("", 42, 20, 13, Palette));
            var tt = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            tt.Children.Add(Ui.Text("Batteries", 22, FontWeights.Bold, "Text", new Thickness(0)));
            tt.Children.Add(Ui.Text("Casque, manettes, Bluetooth : avant qu'ils s'éteignent", 12, FontWeights.Normal, "FaintText", new Thickness(0, -2, 0, 0)));
            titleRow.Children.Add(tt);
            head.Children.Add(titleRow);
            DockPanel.SetDock(head, Dock.Top); outer.Children.Add(head);
            outer.Children.Add(new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

            content.Children.Add(cards);
            status = Ui.Text("", 12, FontWeights.Normal, "FaintText", new Thickness(4, 4, 0, 14));
            content.Children.Add(status);

            // ---- alerte
            var al = new StackPanel();
            var tg = Ui.Toggle("Me prévenir quand une batterie devient faible", Store.Settings.Alert, on => { Store.Settings.Alert = on; Store.SavePrefs(); });
            tg.IsEnabled = !still;
            al.Children.Add(tg);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            row.Children.Add(Ui.Text("Seuil :", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 4, 10, 0)));
            foreach (var th in new[] { 10, 15, 20, 30 })
            {
                var rb = new RadioButton { Content = th + " %", GroupName = "bat-seuil", IsChecked = Store.Settings.Threshold == th, Margin = new Thickness(0, 0, 6, 0), IsEnabled = !still };
                rb.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
                int v = th; rb.Checked += (s, e) => { Store.Settings.Threshold = v; Store.SavePrefs(); };
                row.Children.Add(rb);
            }
            al.Children.Add(row);
            var exp = Ui.Text("MyDashboard relit les batteries toutes les 2 minutes tant qu'il est ouvert, et te prévient une fois quand un appareil passe sous le seuil (une bulle en bas à droite).", 12, FontWeights.Normal, "FaintText", new Thickness(0, 10, 0, 0));
            al.Children.Add(exp);
            content.Children.Add(Ui.Card(al, new Thickness(18, 14, 18, 14)));

            // ---- ce qui est lu
            var w = new StackPanel();
            w.Children.Add(Ui.Text("Ce qui peut être lu", 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            foreach (var t in new[] {
                "Casques SteelSeries Arctis Nova 3P et 3X sans fil (par leur récepteur USB).",
                "Manettes Xbox sans fil (4 crans seulement : vide, faible, moyen, pleine).",
                "Appareils Bluetooth qui donnent leur batterie à Windows (ceux dont le pourcentage s'affiche dans Paramètres › Bluetooth).",
                "La batterie du PC, sur un portable." })
                w.Children.Add(Ui.Text("•  " + t, 12.5, FontWeights.Normal, "SubText", new Thickness(0, 5, 0, 0)));
            w.Children.Add(Ui.Text("Les souris et claviers à récepteur de marque (Logitech, Razer, MSI…) gardent leur batterie pour leur propre logiciel : ils n'apparaissent pas ici.", 12, FontWeights.Normal, "FaintText", new Thickness(0, 10, 0, 0)));
            var wc = Ui.Card(w, new Thickness(18, 14, 18, 14)); wc.Margin = new Thickness(0, 12, 0, 0);
            content.Children.Add(wc);

            BatteriesModule.Polled += () => { if (demo == null) Draw(); };
            Draw();
        }

        public void Shown() { if (still) return; Draw(); if (Store.Latest == null || (DateTime.Now - Store.LatestWhen).TotalSeconds > 20) BatteriesModule.PollNow(Shell.Current); }
        public void Hidden() { }

        public static string ShortName(Reading r)
        {
            if (r.Kind == "casque") return "Casque";
            if (r.Kind == "manette") return r.Name;
            if (r.Kind == "pc") return "PC";
            return r.Name.Length > 18 ? r.Name.Substring(0, 17) + "…" : r.Name;
        }

        static string Glyph(string kind)
        {
            switch (kind)
            {
                case "casque": return "";
                case "manette": return "";
                case "souris": return "";
                case "clavier": return "";
                case "pc": return "";
                default: return "";
            }
        }

        void Draw()
        {
            cards.Children.Clear();
            var l = demo ?? Store.Latest;
            if (l == null) { status.Text = "Lecture des batteries…"; return; }
            var known = demoTracks ?? Store.Tracks;
            if (l.Count == 0)
            {
                status.Text = "Aucun appareil à batterie trouvé pour l'instant. Allume ton casque ou ta manette, puis « Relire ».";
                return;
            }
            foreach (var r in l.OrderBy(x => x.Off ? 1 : 0).ThenBy(x => x.Percent)) cards.Children.Add(Card(r, known.FirstOrDefault(t => t.Id == r.Id)));
            status.Text = demo != null ? "Lu à l'instant." : "Lu à " + Store.LatestWhen.ToString("HH:mm") + ", relu toutes les 2 minutes.";
        }

        UIElement Card(Reading r, Store.Track t)
        {
            bool low = !r.Off && r.Percent >= 0 && r.Percent <= Store.Settings.Threshold && !r.Charging;
            var col = r.Off ? Grey : low ? Red : r.Percent >= 0 && r.Percent <= 35 ? Amber : Green;
            var sp = new StackPanel();
            var top = new DockPanel();
            var ic = Ui.GlyphTile(Glyph(r.Kind), 40, 18, 12, r.Off ? new[] { Modules.C("#4B5563"), Modules.C("#6B7280"), Modules.C("#9CA3AF") } : low ? new[] { Modules.C("#DC2626"), Modules.C("#EF4444"), Modules.C("#F87171") } : Palette);
            ic.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(ic, Dock.Left); top.Children.Add(ic);
            var nm = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var n = Ui.Text(r.Name, 14, FontWeights.SemiBold, "Text", new Thickness(0)); n.TextWrapping = TextWrapping.NoWrap; n.TextTrimming = TextTrimming.CharacterEllipsis;
            nm.Children.Add(n);
            string sub = r.Off ? (r.Detail.Length > 0 ? "Pas joignable : " + r.Detail : "Éteint ou hors de portée") : r.Charging ? (r.Percent >= 0 ? "En charge" : r.Detail) : r.Detail;
            if (sub.Length > 0) { var s = Ui.Text(sub, 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)); s.TextWrapping = TextWrapping.NoWrap; s.TextTrimming = TextTrimming.CharacterEllipsis; nm.Children.Add(s); }
            top.Children.Add(nm);
            sp.Children.Add(top);

            var big = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
            var pv = Ui.Text(r.Off || r.Percent < 0 ? "—" : r.Percent + " %", 30, FontWeights.Bold, "Text", new Thickness(0));
            pv.Foreground = new SolidColorBrush(r.Off ? Grey : col);
            big.Children.Add(pv);
            if (r.Charging && r.Percent >= 0) { var z = Ui.Icon("", 18); z.Foreground = new SolidColorBrush(Amber); z.Margin = new Thickness(8, 4, 0, 0); big.Children.Add(z); }
            sp.Children.Add(big);

            var bar = new Grid { Height = 6, Margin = new Thickness(0, 8, 0, 0) };
            bar.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)) });
            if (!r.Off && r.Percent >= 0) bar.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(col), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(4, 228 * r.Percent / 100.0) });
            sp.Children.Add(bar);

            string foot;
            if (r.Off) foot = t != null && t.Points.Count > 0 ? "Dernier relevé : " + t.Points.Last().P + " % " + When(t.Points.Last().T) : "Jamais vu allumé";
            else if (r.Charging) foot = "Se recharge";
            else
            {
                var h = Store.Remaining(t, r.Percent);
                foot = h >= 0 ? "Il reste " + Store.Hours(h) + " d'après la descente" : "Temps restant : il faut un peu de recul (une demi-heure d'utilisation)";
            }
            var f = Ui.Text(foot, 12, FontWeights.Normal, "SubText", new Thickness(0, 8, 0, 0));
            sp.Children.Add(f);
            var c = Ui.Card(sp, new Thickness(18, 16, 18, 16)); c.Width = 266; c.Margin = new Thickness(0, 0, 12, 12);
            if (low) { c.BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, Red.R, Red.G, Red.B)); c.BorderThickness = new Thickness(1); }
            return c;
        }

        static string When(DateTime t)
        {
            if (t.Date == DateTime.Today) return "à " + t.ToString("HH:mm");
            if (t.Date == DateTime.Today.AddDays(-1)) return "hier à " + t.ToString("HH:mm");
            return "le " + t.ToString("d MMMM", Fr);
        }

        public void Demo(int i)
        {
            if (i == 0) { demo = null; demoTracks = null; try { Store.NoSave = true; Store.Poll(); } catch { } Draw(); return; }
            var now = DateTime.Now;
            demo = new List<Reading> {
                new Reading { Id = "a", Name = "Casque Arctis Nova 3P Wireless", Kind = "casque", Percent = 64 },
                new Reading { Id = "b", Name = "Manette 1", Kind = "manette", Percent = 25, Detail = "niveau approximatif (la manette ne donne que 4 crans)" },
                new Reading { Id = "c", Name = "MX Keys", Kind = "clavier", Percent = 12, Detail = "Bluetooth" },
                new Reading { Id = "d", Name = "Galaxy Buds2", Kind = "bluetooth", Percent = 80, Charging = true, Detail = "Bluetooth" },
                new Reading { Id = "e", Name = "Manette 2", Kind = "manette", Off = true } };
            var ta = new Store.Track { Id = "a" };
            for (int k = 0; k <= 10; k++) ta.Points.Add(new Store.Point { T = now.AddMinutes(-100 + k * 10), P = 74 - k });
            var te = new Store.Track { Id = "e" }; te.Points.Add(new Store.Point { T = now.AddDays(-1).AddHours(-2), P = 40 });
            demoTracks = new List<Store.Track> { ta, te };
            Draw();
        }
    }
}
