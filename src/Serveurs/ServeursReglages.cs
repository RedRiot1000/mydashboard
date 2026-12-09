using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.ServeursApp
{
    /// <summary>Page Réglages : toutes les options du jeu, rangées par catégorie, avec recherche.</summary>
    public partial class ServeursPage
    {
        static string Fold(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var d = s.Normalize(NormalizationForm.FormD);
            var b = new StringBuilder();
            foreach (var c in d) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(char.ToLowerInvariant(c));
            return b.ToString();
        }

        static bool Same(OptionDef o, string v)
        {
            if (o.Kind == OptKind.Number)
            {
                double a, b;
                if (double.TryParse((v ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out a)
                    && double.TryParse((o.Default ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out b)) return Math.Abs(a - b) < 1e-9;
            }
            return (v ?? "").Trim() == (o.Default ?? "");
        }

        static string Shown(OptionDef o, string v)
        {
            if (o.Kind == OptKind.Bool) return v == "true" ? "oui" : "non";
            if (o.Kind == OptKind.Choice && o.Choices != null)
            {
                var c = o.Choices.FirstOrDefault(x => x[0] == v);
                if (c != null) return c[1];
            }
            return string.IsNullOrEmpty(v) ? "vide" : v;
        }

        /// <summary>Le bloc des options du jeu ; vals contient la valeur affichée de chaque réglage (lue à l'enregistrement).</summary>
        UIElement OptionsPanel(ServerEntry e, GameDef g, Dictionary<string, string> vals, int fromFiles = 0)
        {
            var outer = new StackPanel();
            var groups = new List<string>();
            foreach (var o in g.Options) if (!groups.Contains(o.Group ?? "Essentiel")) groups.Add(o.Group ?? "Essentiel");
            var open = new HashSet<string> { groups[0] };
            string query = "";
            bool onlyChanged = false;
            Action render = null;

            // ---------- en-tête : recherche, filtre, remise à zéro
            var top = new StackPanel();
            int total = g.Options.Length;
            var count = Ui.Text("", 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0));
            top.Children.Add(Ui.Text("Options de " + g.Name, 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            top.Children.Add(count);
            var bar = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            var all = Ui.Button("Link", "Tout remettre par défaut", null);
            all.VerticalAlignment = VerticalAlignment.Center; all.Margin = new Thickness(14, 0, 0, 0); all.IsEnabled = !still;
            DockPanel.SetDock(all, Dock.Right); bar.Children.Add(all);
            var changedOnly = Ui.Toggle("Seulement ceux que j'ai changés", false, on => { });
            changedOnly.VerticalAlignment = VerticalAlignment.Center; changedOnly.Margin = new Thickness(14, 0, 0, 0); changedOnly.IsEnabled = !still;
            DockPanel.SetDock(changedOnly, Dock.Right); bar.Children.Add(changedOnly);
            var search = Field(still ? (Environment.GetEnvironmentVariable("MYDASHBOARD_REGLAGES_RECHERCHE") ?? "") : "");
            search.ToolTip = "Chercher un réglage (nom, description ou nom dans le fichier)";
            bar.Children.Add(search);
            top.Children.Add(bar);
            top.Children.Add(Ui.Text("Seuls les réglages que tu changes sont écrits dans la config du jeu (à chaque démarrage) : le reste garde la valeur du fichier."
                + (fromFiles > 0 ? " " + fromFiles + (fromFiles > 1 ? " valeurs ont été lues" : " valeur a été lue") + " dans les fichiers du jeu (changées à la main ou par le jeu) : ce sont elles qui s'affichent." : ""), 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 8, 0, 0)));

            // ---------- préréglages et copie depuis un autre serveur
            Action<string> applied = t => { render(); Shell.Current.Toast(t, "Rien n'est enregistré tant que tu n'appuies pas sur « Enregistrer »."); };
            var presets = Presets.For(e.Game);
            if (presets.Length > 0)
            {
                var pr = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
                var pl = Ui.Text("Préréglages", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 5, 12, 0));
                pr.Children.Add(pl);
                foreach (var p in presets)
                {
                    var pp = p;
                    var b = Ui.Button("Ghost", p.Name, () => { int n = Presets.Apply(g, pp, vals); applied("Préréglage « " + pp.Name + " » : " + n + (n > 1 ? " réglages posés" : " réglage posé")); });
                    b.Margin = new Thickness(0, 0, 6, 6); b.Padding = new Thickness(10, 4, 10, 4); b.FontSize = 12; b.IsEnabled = !still;
                    b.ToolTip = p.Desc + "\n" + string.Join("\n", p.Values.Select(v => { var o = Presets.Find(g, v[0]); return o == null ? v[0] + " = " + v[1] : o.Label + " : " + Shown(o, v[1]); }));
                    pr.Children.Add(b);
                }
                top.Children.Add(pr);
            }
            List<ServerEntry> others; lock (Servers.Gate) others = Servers.Data.Servers.Where(x => x.Game == e.Game && x.Id != e.Id).ToList();
            if (others.Count > 0)
            {
                var cr = new WrapPanel { Margin = new Thickness(0, presets.Length > 0 ? 2 : 12, 0, 0) };
                cr.Children.Add(Ui.Text("Copier depuis", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 5, 12, 0)));
                foreach (var o in others.Take(6))
                {
                    var from = o;
                    var b = Ui.Button("Ghost", Ui.IconLabel("", o.Name), () =>
                    {
                        if (MessageBox.Show(Window.GetWindow(this), "Reprendre tous les réglages de jeu de « " + from.Name + " » ?\n\nLes textes (nom, mot de passe, messages, graine…) ne sont pas copiés.\nRien n'est enregistré tant que tu n'appuies pas sur « Enregistrer ».",
                            "Serveurs", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                        int n = Presets.CopyFrom(g, from, vals);
                        applied("Réglages de « " + from.Name + " » repris : " + n + (n > 1 ? " différences" : " différence"));
                    });
                    b.Margin = new Thickness(0, 0, 6, 6); b.Padding = new Thickness(10, 4, 10, 4); b.FontSize = 12; b.IsEnabled = !still;
                    cr.Children.Add(b);
                }
                top.Children.Add(cr);
            }
            var topCard = Ui.Card(top, new Thickness(20, 14, 20, 16)); topCard.Margin = new Thickness(0, 0, 0, 12);
            outer.Children.Add(topCard);

            var list = new StackPanel();
            outer.Children.Add(list);

            Func<OptionDef, bool> matches = o =>
            {
                if (onlyChanged && Same(o, vals[o.Key])) return false;
                if (query.Length == 0) return true;
                return Fold(o.Label).Contains(query) || Fold(o.Hint).Contains(query) || Fold(o.Name ?? o.Key).Contains(query) || Fold(o.Group).Contains(query);
            };
            Action updateCount = () =>
            {
                int ch = g.Options.Count(o => !Same(o, vals[o.Key]));
                count.Text = total + " réglages en " + groups.Count + (groups.Count > 1 ? " catégories" : " catégorie") + (ch > 0 ? "   ·   " + ch + (ch > 1 ? " changés" : " changé") : "");
            };

            Func<OptionDef, Action, UIElement> rowOf = (o, changed) =>
            {
                var sp = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
                var head = new DockPanel();
                var reset = Ui.Button("Link", "Par défaut (" + Shown(o, o.Default) + ")", null);
                reset.FontSize = 11.5; reset.VerticalAlignment = VerticalAlignment.Center; reset.Margin = new Thickness(12, 0, 0, 0); reset.IsEnabled = !still;
                reset.Visibility = Same(o, vals[o.Key]) ? Visibility.Collapsed : Visibility.Visible;
                DockPanel.SetDock(reset, Dock.Right); head.Children.Add(reset);
                Action mark = () => { reset.Visibility = Same(o, vals[o.Key]) ? Visibility.Collapsed : Visibility.Visible; changed(); };
                UIElement control;
                Action toDefault;
                if (o.Kind == OptKind.Bool)
                {
                    var t = Ui.Toggle(o.Label, vals[o.Key] == "true", on => { vals[o.Key] = on ? "true" : "false"; mark(); });
                    t.IsEnabled = !still;
                    head.Children.Add(t);
                    control = null;
                    toDefault = () => t.IsChecked = o.Default == "true";
                }
                else
                {
                    head.Children.Add(Ui.Text(o.Label, 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 0, 0, 0)));
                    if (o.Kind == OptKind.Choice)
                    {
                        var w = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                        var radios = new List<RadioButton>();
                        string grp = "rg-" + e.Id + "-" + o.Key;
                        foreach (var ch in o.Choices)
                        {
                            var rb = new RadioButton { Content = ch[1], GroupName = grp, IsChecked = ch[0] == vals[o.Key], Margin = new Thickness(0, 0, 8, 6), Tag = ch[0], IsEnabled = !still };
                            rb.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
                            var val = ch[0];
                            rb.Checked += (s, ev) => { vals[o.Key] = val; mark(); };
                            w.Children.Add(rb); radios.Add(rb);
                        }
                        control = w;
                        toDefault = () => { foreach (var rb in radios) if ((string)rb.Tag == o.Default) rb.IsChecked = true; };
                    }
                    else
                    {
                        var f = Field(vals[o.Key]);
                        f.IsEnabled = !still;
                        f.TextChanged += (s, ev) => { vals[o.Key] = f.Text.Trim(); mark(); };
                        toDefault = () => f.Text = o.Default;
                        if (o.Kind != OptKind.Text)
                        {
                            // nombre : sur la même ligne que son libellé
                            f.Width = 130; f.Margin = new Thickness(12, 0, 0, 0);
                            var lbl = head.Children[head.Children.Count - 1];
                            head.Children.Remove(lbl);
                            DockPanel.SetDock(f, Dock.Right);
                            head.Children.Insert(0, f);
                            ((FrameworkElement)lbl).VerticalAlignment = VerticalAlignment.Center;
                            head.Children.Add(lbl);
                            control = null;
                        }
                        else { f.Margin = new Thickness(0, 6, 0, 0); control = f; }
                    }
                }
                reset.Click += (s, ev) => toDefault();
                sp.Children.Add(head);
                if (control != null) sp.Children.Add(control);
                string hint = o.Hint;
                if (o.Kind == OptKind.Int) hint = (hint != null ? hint + "  " : "") + "(" + o.Min + " à " + o.Max + ")";
                else if (o.Kind == OptKind.Number) hint = (hint != null ? hint + "  " : "") + "(" + Settings.Fmt(o.DMin) + " à " + Settings.Fmt(o.DMax) + ")";
                if (o.NewWorld) hint = (hint != null ? hint + "  " : "") + "· seulement pour un monde neuf";
                if (hint != null) sp.Children.Add(Ui.Text(hint, 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 4, 0, 0)));
                return sp;
            };

            render = () =>
            {
                list.Children.Clear();
                bool filtering = query.Length > 0 || onlyChanged;
                int shown = 0;
                foreach (var grpName in groups)
                {
                    var gname = grpName;
                    var opts = g.Options.Where(o => (o.Group ?? "Essentiel") == gname).ToList();
                    var hits = opts.Where(matches).ToList();
                    if (filtering && hits.Count == 0) continue;
                    shown += hits.Count;
                    bool isOpen = filtering || open.Contains(gname);
                    var card = new StackPanel();
                    var hd = new DockPanel { Cursor = Cursors.Hand, Background = Brushes.Transparent };
                    var chev = Ui.Text(isOpen ? "" : "", 12, FontWeights.Normal, "FaintText", new Thickness(0, 0, 10, 0));
                    chev.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"); chev.VerticalAlignment = VerticalAlignment.Center;
                    hd.Children.Add(chev);
                    int ch = opts.Count(o => !Same(o, vals[o.Key]));
                    var info = Ui.Text(opts.Count + (opts.Count > 1 ? " réglages" : " réglage") + (ch > 0 ? "  ·  " + ch + (ch > 1 ? " changés" : " changé") : "")
                        + (filtering && hits.Count < opts.Count ? "  ·  " + hits.Count + " trouvé" + (hits.Count > 1 ? "s" : "") : ""), 12, FontWeights.Normal, ch > 0 ? "Text" : "FaintText", new Thickness(12, 0, 0, 0));
                    info.VerticalAlignment = VerticalAlignment.Center;
                    DockPanel.SetDock(info, Dock.Right); hd.Children.Add(info);
                    hd.Children.Add(Ui.Text(gname, 14.5, FontWeights.SemiBold, "Text", new Thickness(0)));
                    card.Children.Add(hd);
                    if (isOpen)
                    {
                        var body = new StackPanel { Width = 680, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(22, 0, 0, 0) };
                        // fichiers pas encore créés par le jeu, monde neuf
                        var files = opts.Where(o => o.File != null).Select(o => o.File).Distinct().Select(id => g.SetFiles.FirstOrDefault(f => f.Id == id)).Where(f => f != null).ToList();
                        var waiting = files.Where(f => f.NeedsFile && !File.Exists(Path.Combine(e.Dir, f.Path))).ToList();
                        if (waiting.Count > 0)
                        {
                            var wt = Ui.Text("Le jeu crée " + string.Join(", ", waiting.Select(f => Path.GetFileName(f.Path))) + " à son premier démarrage : ces réglages s'appliqueront au démarrage suivant.", 12, FontWeights.SemiBold, null, new Thickness(0, 10, 0, 0));
                            wt.Foreground = new SolidColorBrush(Amber); wt.TextWrapping = TextWrapping.Wrap;
                            body.Children.Add(wt);
                        }
                        if (opts.Count > 0 && opts.All(o => o.NewWorld))
                        {
                            var nw = Ui.Text("Ces réglages servent à créer un monde : ils ne changent pas un monde déjà commencé (crée un nouveau monde dans « Mondes » pour en profiter).", 12, FontWeights.Normal, "SubText", new Thickness(0, 10, 0, 0));
                            nw.TextWrapping = TextWrapping.Wrap; body.Children.Add(nw);
                        }
                        var names = files.Where(f => f.Format != "arg").Select(f => Path.GetFileName(f.Path)).Distinct().ToList();
                        if (files.Any(f => f.Format == "arg")) names.Add("ligne de lancement");
                        if (names.Count > 0) body.Children.Add(Ui.Text("Écrit dans : " + string.Join(", ", names), 11, FontWeights.Normal, "FaintText", new Thickness(0, 6, 0, 0)));
                        var gg = gname;
                        foreach (var o in hits)
                            body.Children.Add(rowOf(o, () =>
                            {
                                updateCount();
                                int c2 = opts.Count(x => !Same(x, vals[x.Key]));
                                info.Text = opts.Count + (opts.Count > 1 ? " réglages" : " réglage") + (c2 > 0 ? "  ·  " + c2 + (c2 > 1 ? " changés" : " changé") : "");
                            }));
                        card.Children.Add(body);
                    }
                    hd.MouseLeftButtonUp += (s, ev) =>
                    {
                        if (filtering) return;
                        if (open.Contains(gname)) open.Remove(gname); else open.Add(gname);
                        render();
                    };
                    var c = Ui.Card(card, new Thickness(20, 13, 20, isOpen ? 18 : 13)); c.Margin = new Thickness(0, 0, 0, 8);
                    list.Children.Add(c);
                }
                if (filtering && shown == 0)
                    list.Children.Add(Ui.Text(onlyChanged && query.Length == 0 ? "Tu n'as encore rien changé : tout est aux valeurs du jeu." : "Aucun réglage ne correspond à « " + search.Text.Trim() + " ».", 12.5, FontWeights.Normal, "SubText", new Thickness(4, 4, 0, 12)));
                updateCount();
            };

            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
            timer.Tick += (s, ev) => { timer.Stop(); query = Fold(search.Text.Trim()); render(); };
            search.TextChanged += (s, ev) => { timer.Stop(); timer.Start(); };
            changedOnly.Checked += (s, ev) => { onlyChanged = true; render(); };
            changedOnly.Unchecked += (s, ev) => { onlyChanged = false; render(); };
            all.Click += (s, ev) =>
            {
                int ch = g.Options.Count(o => !Same(o, vals[o.Key]));
                if (ch == 0) { Shell.Current.Toast("Tout est déjà aux valeurs du jeu", ""); return; }
                if (MessageBox.Show(Window.GetWindow(this), "Remettre les " + ch + " réglage" + (ch > 1 ? "s" : "") + " changé" + (ch > 1 ? "s" : "") + " de " + g.Name + " à leur valeur par défaut ?\n\nRien n'est enregistré tant que tu n'appuies pas sur « Enregistrer ».",
                    "Serveurs", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                foreach (var o in g.Options) vals[o.Key] = o.Default;
                render();
            };
            query = Fold(search.Text.Trim());
            if (still && Environment.GetEnvironmentVariable("MYDASHBOARD_REGLAGES_OUVRIR") == "tout") foreach (var gr in groups) open.Add(gr);
            render();
            return outer;
        }
    }
}
