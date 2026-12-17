using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace MyDashboard
{
    /// <summary>Accueil de la toute première ouverture : le style, les outils à garder, le démarrage, trois choses à savoir.
    /// Montré une seule fois (Settings.Welcome vaut vrai seulement quand aucun fichier de réglages n'existait).</summary>
    public class WelcomePanel : Grid
    {
        readonly Shell shell;
        readonly Border card;
        readonly StackPanel dots, body;
        readonly Button back, next;
        int step;
        public const int Steps = 4;

        public WelcomePanel(Shell shell)
        {
            this.shell = shell;
            Visibility = Visibility.Collapsed;
            Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x04, 0x06, 0x0C));

            card = new Border { Width = 820, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(30, 60, 30, 30),
                CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)),
                Effect = new DropShadowEffect { BlurRadius = 50, ShadowDepth = 10, Opacity = .6, Color = Colors.Black } };
            card.SetResourceReference(Border.BackgroundProperty, "Pop");
            Children.Add(card);

            var root = new DockPanel { Margin = new Thickness(34, 26, 34, 26) };
            card.Child = root;

            // haut : avancée et « Passer »
            var top = new Grid { Margin = new Thickness(0, 0, 0, 18) };
            DockPanel.SetDock(top, Dock.Top);
            dots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            top.Children.Add(dots);
            var skip = Ui.Button("Link", "Passer", Finish); skip.HorizontalAlignment = HorizontalAlignment.Right; skip.ToolTip = "Garder les réglages d'origine : tout se change plus tard dans Réglages";
            top.Children.Add(skip);
            root.Children.Add(top);

            // bas : retour / suivant
            var bottom = new Grid { Margin = new Thickness(0, 22, 0, 0) };
            DockPanel.SetDock(bottom, Dock.Bottom);
            back = Ui.Button("Ghost", "Retour", () => Go(step - 1)); back.HorizontalAlignment = HorizontalAlignment.Left;
            next = Ui.Button("Primary", "Suivant", () => { if (step + 1 >= Steps) Finish(); else Go(step + 1); }); next.HorizontalAlignment = HorizontalAlignment.Right; next.MinWidth = 130;
            bottom.Children.Add(back); bottom.Children.Add(next);
            root.Children.Add(bottom);

            body = new StackPanel();
            root.Children.Add(body);

            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { Finish(); e.Handled = true; }
                else if (e.Key == Key.Right && !(e.OriginalSource is TextBox)) { next.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); e.Handled = true; }
                else if (e.Key == Key.Left && step > 0 && !(e.OriginalSource is TextBox)) { Go(step - 1); e.Handled = true; }
            };
        }

        public bool IsOpen { get { return Visibility == Visibility.Visible; } }
        public int Step { get { return step; } }

        public void Open(int at = 0)
        {
            Visibility = Visibility.Visible;
            Go(at);
            Anim.Pop(card);
            Dispatcher.BeginInvoke(new Action(() => next.Focus()), System.Windows.Threading.DispatcherPriority.Input);
        }

        /// <summary>Fin de l'accueil (bouton « C'est parti », « Passer » ou Échap) : il ne reviendra plus.</summary>
        public void Finish()
        {
            shell.Settings.Welcome = false;
            if (!shell.Still) shell.Settings.Save();
            Visibility = Visibility.Collapsed;
        }

        void Go(int s)
        {
            step = Math.Max(0, Math.Min(Steps - 1, s));
            dots.Children.Clear();
            for (int i = 0; i < Steps; i++)
            {
                var d = new Border { Height = 6, Width = i == step ? 26 : 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 6, 0) };
                if (i <= step) d.SetResourceReference(Border.BackgroundProperty, "AccentLight"); else d.Background = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255));
                dots.Children.Add(d);
            }
            dots.Children.Add(Ui.Text("Étape " + (step + 1) + " sur " + Steps, 11.5, FontWeights.Normal, "FaintText", new Thickness(8, 0, 0, 0)));
            back.Visibility = step == 0 ? Visibility.Hidden : Visibility.Visible;
            next.Content = step == Steps - 1 ? "C'est parti" : "Suivant";
            body.Children.Clear();
            if (step == 0) StyleStep();
            else if (step == 1) ToolsStep();
            else if (step == 2) StartStep();
            else TipsStep();
            Anim.Arrive(body);
        }

        void Head(string title, string text)
        {
            body.Children.Add(Ui.Text(title, 24, FontWeights.SemiBold, "Text", new Thickness(0, 0, 0, 6)));
            var t = Ui.Text(text, 13.5, FontWeights.Normal, "SubText", new Thickness(0, 0, 0, 20)); t.TextWrapping = TextWrapping.Wrap;
            body.Children.Add(t);
        }

        // ---------------------------------------------------------------- 1. le style
        void StyleStep()
        {
            Head("Bienvenue dans MyDashboard", "Tous tes outils au même endroit. Pour commencer, choisis l'allure qui te plaît : tout change aussitôt. Tu pourras en changer quand tu veux dans Réglages.");
            var grid = new UniformGrid { Columns = 6, Margin = new Thickness(0, 0, -10, 0) };
            foreach (var d in Skin.All)
            {
                var def = d; bool on = Skin.Get(shell.Settings.Style) == def;
                var pic = Skin.Preview(def);
                var clip = new RectangleGeometry(new Rect(0, 0, 160, 100), 8, 8); clip.Freeze(); pic.Clip = clip;
                var frame = new Border { CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(2), Padding = new Thickness(2), Child = new Viewbox { Child = pic, Stretch = Stretch.Uniform } };
                if (on) frame.SetResourceReference(Border.BorderBrushProperty, "AccentLight"); else frame.BorderBrush = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255));
                var box = new StackPanel { Margin = new Thickness(0, 0, 10, 12), Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = def.Blurb };
                box.Children.Add(frame);
                box.Children.Add(Ui.Text(def.Name, 12.5, on ? FontWeights.SemiBold : FontWeights.Normal, on ? "Text" : "SubText", new Thickness(3, 5, 0, 0)));
                box.MouseEnter += (s, e) => { if (!on) frame.BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 255, 255, 255)); };
                box.MouseLeave += (s, e) => { if (!on) frame.BorderBrush = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)); };
                box.MouseLeftButtonUp += (s, e) => PickStyle(def.Id);
                grid.Children.Add(box);
            }
            body.Children.Add(grid);
        }

        public void PickStyle(string id)
        {
            shell.Settings.Style = id;
            if (!shell.Still) shell.Settings.Save();
            shell.Restyle();
            Go(0);
        }

        // ---------------------------------------------------------------- 2. les outils
        void ToolsStep()
        {
            Head("Garde les outils qui te servent", "Décoche ceux dont tu n'as pas besoin : ils disparaissent de la barre de gauche et ne tournent plus. Rien n'est effacé, tu pourras les rallumer dans Réglages › Pages visibles.");
            var grid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -8, 0) };
            foreach (var m in shell.AllModules.Where(x => x.Ready && x.Id != "home"))
            {
                var mod = m; bool on = shell.IsShown(mod);
                var tile = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 8, 8), Cursor = Cursors.Hand,
                    BorderThickness = new Thickness(1), Background = new SolidColorBrush(Color.FromArgb((byte)(on ? 0x12 : 0x05), 255, 255, 255)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb((byte)(on ? 0x28 : 0x0C), 255, 255, 255)), ToolTip = mod.Blurb, Opacity = on ? 1 : .55 };
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var ic = Ui.GlyphTile(mod.Glyph, 28, 13, 8, mod.Colors); ic.Effect = null; ic.Margin = new Thickness(0, 0, 10, 0);
                g.Children.Add(ic);
                var name = Ui.Text(mod.Title, 13, FontWeights.SemiBold, "Text", new Thickness(0)); name.VerticalAlignment = VerticalAlignment.Center; name.TextTrimming = TextTrimming.CharacterEllipsis;
                Grid.SetColumn(name, 1); g.Children.Add(name);
                var tick = Ui.Icon(on ? "\uE73E" : "\uE711", 12, on ? "AccentLight" : "FaintText"); tick.VerticalAlignment = VerticalAlignment.Center; tick.Margin = new Thickness(8, 0, 0, 0);
                Grid.SetColumn(tick, 2); g.Children.Add(tick);
                tile.Child = g;
                tile.MouseLeftButtonUp += (s, e) => { SetTool(mod.Id, !shell.IsShown(mod)); Go(1); };
                grid.Children.Add(tile);
            }
            body.Children.Add(grid);
        }

        public void SetTool(string id, bool show)
        {
            if (shell.Still) { shell.Settings.Hidden.Remove(id); if (!show) shell.Settings.Hidden.Add(id); return; }
            shell.SetHidden(id, !show);
        }

        // ---------------------------------------------------------------- 3. le démarrage
        void StartStep()
        {
            Head("Au démarrage", "Comment MyDashboard se comporte avec Windows. Tout se rechange dans Réglages › Fenêtre et Mises à jour.");
            var st = shell.Settings;
            Row("\uE7E8", "Lancer MyDashboard avec Windows", "Il démarre rangé près de l'horloge : les outils qui surveillent (prix, disques, alertes) tournent sans fenêtre.",
                st.StartWithWindows, on => { st.StartWithWindows = on; Apply(); });
            Row("\uE8BB", "La croix range près de l'horloge", "Au lieu de quitter. Pour fermer vraiment : clic droit sur l'icône près de l'horloge › Quitter.",
                st.CloseToTray, on => { st.CloseToTray = on; Apply(); });
            Row("\uE895", "Mises à jour automatiques", "Une nouvelle version s'installe toute seule au lancement. Tu vois ce qui a changé sur l'accueil.",
                st.AutoUpdate, on => { st.AutoUpdate = on; Apply(); });
        }

        void Apply()
        {
            if (shell.Still) return;
            shell.Settings.Save(); shell.ApplyStartWithWindows(); shell.UpdateTray();
        }

        void Row(string glyph, string title, string text, bool on, Action<bool> changed)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = Ui.Icon(glyph, 18, "AccentLight"); ic.Margin = new Thickness(2, 2, 16, 0); ic.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(ic);
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text(title, 14, FontWeights.SemiBold, "Text", new Thickness(0)));
            var t = Ui.Text(text, 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 20, 0)); t.TextWrapping = TextWrapping.Wrap;
            sp.Children.Add(t);
            Grid.SetColumn(sp, 1); g.Children.Add(sp);
            var tg = Ui.Toggle("", on, changed); tg.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(tg, 2); g.Children.Add(tg);
            body.Children.Add(g);
        }

        // ---------------------------------------------------------------- 4. trois choses à savoir
        void TipsStep()
        {
            Head("Trois choses à savoir", "Et c'est tout : bonne découverte !");
            string nav = shell.Settings.NavKeys == "alt" ? "Alt" : "Ctrl";
            var grid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -12, 0) };
            grid.Children.Add(Tip("\uE721", "Ctrl K", "Tout retrouver", "Un outil, un onglet, un réglage ou une note : tape quelques lettres, puis Entrée."));
            if (shell.Settings.NavKeys != "off")
                grid.Children.Add(Tip("\uE765", nav + " 1 … 9", "Passer d'un outil à l'autre", "Les outils de la barre de gauche, dans l'ordre. Clic droit sur la barre pour les ranger."));
            grid.Children.Add(Tip("\uE713", "Réglages", "Tout se change", "Style, outils visibles, raccourcis, démarrage. La cloche en haut à gauche garde les alertes."));
            body.Children.Add(grid);
        }

        FrameworkElement Tip(string glyph, string key, string title, string text)
        {
            var b = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 14, 16, 16), Margin = new Thickness(0, 0, 12, 0), BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromArgb(0x0C, 255, 255, 255)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x1C, 255, 255, 255)) };
            var sp = new StackPanel();
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            var ic = Ui.Icon(glyph, 16, "AccentLight"); ic.VerticalAlignment = VerticalAlignment.Center; ic.Margin = new Thickness(0, 0, 10, 0);
            row.Children.Add(ic);
            var k = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 1, 7, 2), Background = new SolidColorBrush(Color.FromArgb(0x1C, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Center };
            k.Child = Ui.Text(key, 11.5, FontWeights.SemiBold, "Text", new Thickness(0));
            row.Children.Add(k);
            sp.Children.Add(row);
            sp.Children.Add(Ui.Text(title, 14, FontWeights.SemiBold, "Text", new Thickness(0, 0, 0, 4)));
            var t = Ui.Text(text, 12, FontWeights.Normal, "FaintText", new Thickness(0)); t.TextWrapping = TextWrapping.Wrap;
            sp.Children.Add(t);
            b.Child = sp;
            return b;
        }
    }
}
