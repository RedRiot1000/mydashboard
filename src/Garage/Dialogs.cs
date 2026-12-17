using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace MyDashboard.GarageApp
{
    /// Petites fenêtres au thème sombre.
    public class Dlg : Window
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        protected readonly DockPanel Body = new DockPanel { Margin = new Thickness(24, 20, 24, 20) };
        protected readonly StackPanel Buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        public string Choice;

        public Dlg(Window owner, string title, double width)
        {
            Title = title;
            Owner = owner;
            // mêmes couleurs que la page Garage (l'accent de MyDashboard change selon la page)
            if (MyDashboard.Shell.Current != null) MyDashboard.Shell.Current.CopyAccentTo(Resources);
            Width = width;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x15, 0x1C));
            Foreground = Res("Text") as Brush;
            FontFamily = Res("Ui") as FontFamily;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                int on = 1, round = 2;
                DwmSetWindowAttribute(h, 20, ref on, 4);
                DwmSetWindowAttribute(h, 33, ref round, 4);
            };
            DockPanel.SetDock(Buttons, Dock.Bottom);
            Body.Children.Add(Buttons);
            Content = new Border { Background = Background, Child = Body };
            Loaded += (s, e) => MyDashboard.Anim.Pop(Body);
            KeyDown += (s, e) => { if (e.Key == Key.Escape) { Choice = null; Close(); } };
        }

        public static object Res(string k) { return Application.Current.TryFindResource(k); }

        public Button AddButton(string label, string choice, bool primary)
        {
            var b = new Button { Content = label, Style = (Style)Res(primary ? "Primary" : "Ghost"), Margin = new Thickness(10, 0, 0, 0), MinWidth = 96 };
            b.Click += (s, e) => { Choice = choice; Close(); };
            Buttons.Children.Add(b);
            return b;
        }

        public static TextBlock Text(string s, double size, Brush b)
        {
            return new TextBlock { Text = s, FontSize = size, Foreground = b ?? (Brush)Res("Text"), TextWrapping = TextWrapping.Wrap };
        }

        /// Question avec boutons ; renvoie le choix (null si fermée).
        public static string Ask(Window owner, string title, string message, params string[] buttons)
        {
            var d = new Dlg(owner, title, 500);
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap });
            var msg = Text(message, 13, (Brush)Res("SubText"));
            msg.LineHeight = 19;
            sp.Children.Add(new ScrollViewer { Content = msg, MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            d.Body.Children.Add(sp);
            buttons = buttons.Where(b => b != null).ToArray();
            for (int i = 0; i < buttons.Length; i++) d.AddButton(buttons[i], buttons[i], i == buttons.Length - 1);
            d.ShowDialog();
            return d.Choice;
        }

        public static void Info(Window owner, string title, string message) { Ask(owner, title, message, "OK"); }

        public static string Prompt(Window owner, string title, string label, string value)
        {
            var d = new Dlg(owner, title, 440);
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) });
            sp.Children.Add(new TextBlock { Text = label, Style = (Style)Res("Label") });
            var tb = new TextBox { Text = value ?? "", Style = (Style)Res("Field") };
            sp.Children.Add(tb);
            d.Body.Children.Add(sp);
            d.AddButton("Annuler", null, false);
            d.AddButton("OK", "ok", true);
            tb.KeyDown += (s, e) => { if (e.Key == Key.Enter) { d.Choice = "ok"; d.Close(); } };
            d.Loaded += (s, e) => { tb.Focus(); tb.SelectAll(); };
            d.ShowDialog();
            return d.Choice == "ok" && tb.Text.Trim().Length > 0 ? tb.Text.Trim() : null;
        }
    }

    /// Aperçu d'un import : quels fichiers vont où.
    public class ImportDialog : Dlg
    {
        readonly ImportResult r;
        public TextBox NameBox;
        public CheckBox ActivateNow;
        readonly List<KeyValuePair<CheckBox, TextBox>> rows = new List<KeyValuePair<CheckBox, TextBox>>();

        public ImportDialog(Window owner, ImportResult r, Library lib) : base(owner, "Ajouter un mod", 760)
        {
            this.r = r;
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = "Ajouter un mod", FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 14) });
            sp.Children.Add(new TextBlock { Text = "NOM", Style = (Style)Res("Label") });
            NameBox = new TextBox { Text = r.Name, Style = (Style)Res("Field"), Margin = new Thickness(0, 0, 0, 14) };
            sp.Children.Add(NameBox);

            foreach (var w in r.Warnings)
            {
                var b = new Border { CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromArgb(0x1F, 0xF5, 0x9E, 0x0B)), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 10) };
                b.Child = Text(w, 12.5, new SolidColorBrush(Color.FromRgb(0xFD, 0xE6, 0x8A)));
                sp.Children.Add(b);
            }

            // fichiers déjà fournis par un mod de base (LemonUI, SHVDN… souvent livrés avec le mod)
            var baseFiles = new Dictionary<string, Mod>(StringComparer.OrdinalIgnoreCase);
            Func<IEnumerable<string>, IEnumerable<string>> tools = ps => ps.Where(p => !p.StartsWith("file:"));
            foreach (var m in lib.D.Mods.Where(x => tools(x.Provides).Any())) foreach (var f in m.Files) baseFiles[f] = m;
            foreach (var it in r.Items)
            {
                Mod owner2;
                var prov = tools(Game.ProvidesOf(it.Target)).ToList();
                if (it.Include && (baseFiles.TryGetValue(it.Target, out owner2) || (prov.Count > 0 && (owner2 = lib.D.Mods.FirstOrDefault(m => m.Provides.Intersect(prov).Any())) != null)))
                { it.Include = false; it.Note = "déjà fourni par « " + owner2.Name + " »"; }
            }

            var head = new Grid { Margin = new Thickness(0, 4, 0, 6) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.Children.Add(new TextBlock { Text = "FICHIER DE L'ARCHIVE", Style = (Style)Res("Label") });
            var h2 = new TextBlock { Text = "DESTINATION DANS LE JEU", Style = (Style)Res("Label"), Margin = new Thickness(8, 0, 0, 6) };
            Grid.SetColumn(h2, 1); head.Children.Add(h2);
            sp.Children.Add(head);

            var list = new StackPanel();
            foreach (var it in r.Items.OrderBy(i => i.Include ? 0 : 1).ThenBy(i => i.Shown))
            {
                var g = new Grid { Margin = new Thickness(0, 1, 0, 1) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var label = new StackPanel();
                label.Children.Add(new TextBlock { Text = it.Shown, FontSize = 12.5, Foreground = (Brush)Res("Text"), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = it.Shown });
                if (it.Note.Length > 0) label.Children.Add(new TextBlock { Text = it.Note, FontSize = 11, Foreground = (Brush)Res("FaintText") });
                var cb = new CheckBox { Style = (Style)Res("RowCheck"), IsChecked = it.Include, Content = label };
                var tb = new TextBox { Text = it.Target, Style = (Style)Res("Field"), Height = 32, FontSize = 12, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                tb.IsEnabled = it.Include;
                cb.Checked += (s, e) => tb.IsEnabled = true;
                cb.Unchecked += (s, e) => tb.IsEnabled = false;
                Grid.SetColumn(tb, 1);
                g.Children.Add(cb); g.Children.Add(tb);
                list.Children.Add(g);
                rows.Add(new KeyValuePair<CheckBox, TextBox>(cb, tb));
                cb.Tag = it;
            }
            if (rows.Count > 1)
            {
                var tg = new Button { Style = (Style)Res("Link"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) };
                Action sync = () => { tg.Content = rows.All(x => x.Key.IsChecked == true) ? "Tout décocher" : "Tout cocher"; };
                tg.Click += (s, e) => { bool all = rows.All(x => x.Key.IsChecked == true); foreach (var x in rows) x.Key.IsChecked = !all; };
                foreach (var x in rows) { x.Key.Checked += (s, e) => sync(); x.Key.Unchecked += (s, e) => sync(); }
                sync();
                sp.Children.Add(tg);
            }
            if (r.Items.Count == 0) list.Children.Add(new TextBlock { Text = "Aucun fichier à poser directement.", FontSize = 12.5, Foreground = (Brush)Res("FaintText"), Margin = new Thickness(4, 2, 0, 6) });
            sp.Children.Add(new ScrollViewer { Content = list, MaxHeight = r.Patches.Count > 0 ? 220 : 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            if (r.Patches.Count > 0)
            {
                sp.Children.Add(new TextBlock { Text = "MODIFICATIONS DANS LES ARCHIVES DU JEU (" + r.Patches.Count + ")", Style = (Style)Res("Label"), Margin = new Thickness(0, 14, 0, 6) });
                var pl = new StackPanel();
                foreach (var p in r.Patches.Take(300))
                    pl.Children.Add(new TextBlock { Text = p.Label, FontSize = 12, Foreground = (Brush)Res("SubText"), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = p.Label, Margin = new Thickness(4, 1, 0, 1) });
                sp.Children.Add(new ScrollViewer { Content = pl, MaxHeight = 150, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            }

            ActivateNow = new CheckBox { Style = (Style)Res("Toggle"), IsChecked = true, Content = "Activer tout de suite dans le jeu", Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            sp.Children.Add(ActivateNow);
            Body.Children.Add(sp);

            if (r.OivFiles.Count > 0 && (r.Blocked || r.Patches.Count == 0) && Importer.OpenIvExe() != null)
            {
                var b = new Button { Content = "Ouvrir avec OpenIV", Style = (Style)Res("Ghost"), Margin = new Thickness(0, 0, 10, 0) };
                b.Click += (s, e) =>
                {
                    try { Process.Start(new ProcessStartInfo(Importer.OpenIvExe(), "\"" + Path.Combine(r.WorkDir, r.OivFiles[0]) + "\"") { UseShellExecute = true }); } catch { }
                    Choice = "oiv"; Close();
                };
                Buttons.Children.Add(b);
            }
            AddButton("Annuler", null, false);
            var add = AddButton("Ajouter", "ok", true);
            if (r.Blocked) { add.IsEnabled = false; add.Opacity = 0.45; add.ToolTip = "Les modifications d'archives ne peuvent pas être appliquées (voir l'avertissement)."; }
        }

        /// (source, destination) choisis.
        public List<KeyValuePair<string, string>> Selected()
        {
            var res = new List<KeyValuePair<string, string>>();
            foreach (var kv in rows)
            {
                if (kv.Key.IsChecked != true) continue;
                var it = (ImportItem)kv.Key.Tag;
                var t = kv.Value.Text.Trim().Replace('/', '\\').TrimStart('\\');
                if (t.Length == 0 || t.Contains("..") || Path.IsPathRooted(t) || t.IndexOfAny(Path.GetInvalidPathChars()) >= 0) continue;
                res.Add(new KeyValuePair<string, string>(it.Source, t));
            }
            return res;
        }
    }

    /// Range les fichiers posés à la main : chaque fichier reçoit un nom de groupe = un mod.
    public class AdoptDialog : Dlg
    {
        readonly List<KeyValuePair<string, TextBox>> rows = new List<KeyValuePair<string, TextBox>>();

        public AdoptDialog(Window owner, List<string> files) : base(owner, "Ranger les mods existants", 780)
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = "Ranger les mods déjà installés", FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
            sp.Children.Add(Text("Les fichiers restent en place. Ceux qui ont le même nom de mod sont regroupés : renomme pour fusionner ou séparer.", 12.5, (Brush)Res("SubText")));
            var groups = Library.SuggestGroups(files);
            var list = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            foreach (var grp in files.GroupBy(f => groups[f]).OrderBy(g => g.Key))
            {
                list.Children.Add(new TextBlock { Text = grp.Key.ToUpperInvariant(), Style = (Style)Res("Label"), Margin = new Thickness(0, 10, 0, 4) });
                foreach (var f in grp)
                {
                    var g = new Grid { Margin = new Thickness(0, 1, 0, 1) };
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    g.Children.Add(new TextBlock { Text = f, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = f });
                    var tb = new TextBox { Text = grp.Key, Style = (Style)Res("Field"), Height = 30, FontSize = 12, Margin = new Thickness(10, 0, 0, 0) };
                    Grid.SetColumn(tb, 1);
                    g.Children.Add(tb);
                    list.Children.Add(g);
                    rows.Add(new KeyValuePair<string, TextBox>(f, tb));
                }
            }
            sp.Children.Add(new ScrollViewer { Content = list, MaxHeight = 440, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Body.Children.Add(sp);
            AddButton("Annuler", null, false);
            AddButton("Ranger " + files.Count + " fichier(s)", "ok", true);
        }

        public Dictionary<string, List<string>> Groups()
        {
            var d = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in rows)
            {
                var k = kv.Value.Text.Trim();
                if (k.Length == 0) k = "Sans nom";
                if (!d.ContainsKey(k)) d[k] = new List<string>();
                d[k].Add(kv.Key);
            }
            return d;
        }
    }
}
