using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MyDashboard
{
    /// <summary>
    /// Les mouvements de tout MyDashboard : boutons qui s'enfoncent, interrupteurs qui glissent, cartes qui arrivent l'une après l'autre…
    /// Chaque animation est courte, part d'un geste, et laisse l'élément exactement comme il était à la fin (rien ne tourne en fond).
    /// </summary>
    public static class Anim
    {
        public const int Off = 0, Light = 1, Full = 2;

        /// <summary>Pour les tests seulement : impose un niveau.</summary>
        public static int? Force;

        /// <summary>Choix des Réglages, sans tenir compte d'une partie en cours.</summary>
        public static int Choice
        {
            get
            {
                if (Force.HasValue) return Force.Value;
                var s = Shell.Current;
                if (s == null || s.Still) return Off;
                return FromSetting(s.Settings.Animations);
            }
        }

        public static int FromSetting(string v) { return v == "0" ? Off : v == "l" ? Light : Full; }
        public static string ToSetting(int level) { return level == Off ? "0" : level == Light ? "l" : ""; }

        /// <summary>Ce qui s'applique maintenant : rien pendant une partie.</summary>
        public static int Level
        {
            get
            {
                int c = Choice;
                if (c == Off || Force.HasValue) return c;
                return Playing() ? Off : c;
            }
        }

        // ---------------------------------------------------------------- en pleine partie ?

        static bool seen, looking; static DateTime looked = DateTime.MinValue;

        /// <summary>Un jeu est ouvert. Regardé en fond, au plus toutes les 8 secondes et seulement quand une animation est demandée.</summary>
        static bool Playing()
        {
            if (CaptureApp.GameWatch.Current != null) return true;
            if (!looking && (DateTime.UtcNow - looked).TotalSeconds > 8)
            {
                looking = true;
                try
                {
                    var s = CaptureApp.CapSettings.Get();
                    Task.Run(() => { try { seen = CaptureApp.GameWatch.Find(s) != null; } catch { seen = false; } looked = DateTime.UtcNow; looking = false; });
                }
                catch { looking = false; looked = DateTime.UtcNow; }
            }
            return seen;
        }

        // ---------------------------------------------------------------- outils

        static readonly DependencyProperty RunProperty = DependencyProperty.RegisterAttached("Run", typeof(int), typeof(Anim), new PropertyMetadata(0));
        static int runs;

        static TimeSpan Ms(double ms) { return TimeSpan.FromMilliseconds(ms); }
        static IEasingFunction Soft() { return new CubicEase { EasingMode = EasingMode.EaseOut }; }
        static IEasingFunction Bounce(double a) { return new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = a }; }

        /// <summary>Aller de « from » à « to » après une attente ; l'attente montre déjà la valeur de départ.</summary>
        static DoubleAnimationUsingKeyFrames Go(double from, double to, double delay, double ms, IEasingFunction ease)
        {
            var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            if (delay > 0) a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(Ms(delay))));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(Ms(delay + ms)), ease));
            return a;
        }

        static bool Plain(UIElement e) { return e.RenderTransform == null || e.RenderTransform == Transform.Identity || e.RenderTransform.Value.IsIdentity && e.RenderTransform.IsFrozen; }

        /// <summary>Le décalage qu'on peut animer : celui de l'élément s'il en a prévu un, sinon un provisoire. Null si l'élément a sa propre transformation.</summary>
        static TranslateTransform Shift(UIElement e, out bool mine)
        {
            mine = false;
            var tg = e.RenderTransform as TransformGroup;
            if (tg != null && !tg.IsFrozen) return tg.Children.OfType<TranslateTransform>().FirstOrDefault(x => !x.IsFrozen);
            var had = e.RenderTransform as TranslateTransform;
            if (had != null && !had.IsFrozen && (int)e.GetValue(RunProperty) > 0) { mine = true; return had; }
            if (!Plain(e)) return null;
            var t = new TranslateTransform(); e.RenderTransform = t; mine = true;
            return t;
        }

        /// <summary>Fait venir un élément de (dx, dy) à sa place.</summary>
        static void From(UIElement e, double dx, double dy, double delay, double ms, IEasingFunction ease)
        {
            bool mine; var t = Shift(e, out mine);
            if (t == null) return;
            int my = ++runs; if (mine) e.SetValue(RunProperty, my);
            var last = Go(dy, 0, delay, ms, ease);
            if (mine) last.Completed += (s, a) => { if ((int)e.GetValue(RunProperty) == my && e.RenderTransform == t) { e.ClearValue(RunProperty); e.ClearValue(UIElement.RenderTransformProperty); } };
            t.BeginAnimation(TranslateTransform.XProperty, dx == 0 ? null : Go(dx, 0, delay, ms, ease));
            t.BeginAnimation(TranslateTransform.YProperty, last);
        }

        static void Appear(UIElement e, double delay, double ms)
        {
            double full = (double)e.GetAnimationBaseValue(UIElement.OpacityProperty);
            if (full > 0) e.BeginAnimation(UIElement.OpacityProperty, Go(0, full, delay, ms, Soft()));
        }

        /// <summary>Fait grandir un élément depuis « from » (1 = sa taille), puis enlève toute trace.</summary>
        static void Grow(FrameworkElement e, double fromX, double fromY, Point origin, double delay, double ms, IEasingFunction ease)
        {
            if (!Plain(e)) return;
            var t = new ScaleTransform(); e.RenderTransform = t; var before = e.RenderTransformOrigin; e.RenderTransformOrigin = origin;
            var last = Go(fromY, 1, delay, ms, ease);
            last.Completed += (s, a) => { if (e.RenderTransform == t) { e.ClearValue(UIElement.RenderTransformProperty); e.RenderTransformOrigin = before; } };
            t.BeginAnimation(ScaleTransform.ScaleXProperty, Go(fromX, 1, delay, ms, ease));
            t.BeginAnimation(ScaleTransform.ScaleYProperty, last);
        }

        static readonly Point Middle = new Point(.5, .5);

        // ---------------------------------------------------------------- boutons et interrupteurs (tous, dans tous les outils)

        static bool hooked;

        /// <summary>Branche les gestes une fois pour toutes sur les boutons, interrupteurs et menus.</summary>
        public static void Hook()
        {
            if (hooked) return;
            hooked = true;
            EventManager.RegisterClassHandler(typeof(ButtonBase), UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((s, e) =>
            {
                var b = (ButtonBase)s;
                if (b is RepeatButton || Nearest(e.OriginalSource as DependencyObject) != b) return;   // un bouton dans un bouton : seul celui du dessus bouge
                var face = Face(b); if (face != null) Press(face, true);
            }));
            MouseButtonEventHandler up = (s, e) => { var face = Face((ButtonBase)s); if (face != null) Press(face, false); };
            EventManager.RegisterClassHandler(typeof(ButtonBase), UIElement.PreviewMouseLeftButtonUpEvent, up);
            EventManager.RegisterClassHandler(typeof(ButtonBase), UIElement.LostMouseCaptureEvent, new MouseEventHandler((s, e) => { var face = Face((ButtonBase)s); if (face != null) Press(face, false); }));
            RoutedEventHandler flip = (s, e) => { if (e.OriginalSource == s) Flip((ToggleButton)s); };
            EventManager.RegisterClassHandler(typeof(ToggleButton), ToggleButton.CheckedEvent, flip);
            EventManager.RegisterClassHandler(typeof(ToggleButton), ToggleButton.UncheckedEvent, flip);
            EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent, new RoutedEventHandler((s, e) => { var face = Face((ContextMenu)s); if (face != null) Pop(face); }));
        }

        static FrameworkElement Face(DependencyObject d) { return VisualTreeHelper.GetChildrenCount(d) > 0 ? VisualTreeHelper.GetChild(d, 0) as FrameworkElement : null; }

        static ButtonBase Nearest(DependencyObject d)
        {
            while (d != null && !(d is ButtonBase)) d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            return (ButtonBase)d;
        }

        static readonly DependencyProperty DownProperty = DependencyProperty.RegisterAttached("Down", typeof(ScaleTransform), typeof(Anim), new PropertyMetadata(null));

        /// <summary>De combien un bouton s'enfonce : deux à trois pixels de chaque côté, quelle que soit sa taille.</summary>
        public static double Depth(double width, double height) { return Math.Max(.88, 1 - 5 / Math.Max(1, Math.Max(width, height))); }

        /// <summary>Enfonce un bouton, ou le relâche avec un petit rebond.</summary>
        public static void Press(FrameworkElement e, bool down)
        {
            var t = (ScaleTransform)e.GetValue(DownProperty);
            if (down)
            {
                if (Level == Off) return;
                if (t == null)
                {
                    if (!Plain(e)) return;
                    t = new ScaleTransform(); e.RenderTransform = t; e.RenderTransformOrigin = Middle; e.SetValue(DownProperty, t);
                }
                double to = Depth(e.ActualWidth, e.ActualHeight);
                var a = new DoubleAnimation(to, Ms(70)) { EasingFunction = Soft() };
                t.BeginAnimation(ScaleTransform.ScaleXProperty, a); t.BeginAnimation(ScaleTransform.ScaleYProperty, a);
                return;
            }
            if (t == null) return;
            e.ClearValue(DownProperty);
            bool full = Level == Full;
            var back = new DoubleAnimation(1, Ms(full ? 280 : 120)) { EasingFunction = full ? Bounce(1.1) : Soft() };
            var end = back.Clone();
            end.Completed += (s, x) => { if (e.GetValue(DownProperty) == null && e.RenderTransform == t) e.ClearValue(UIElement.RenderTransformProperty); };
            t.BeginAnimation(ScaleTransform.ScaleXProperty, back); t.BeginAnimation(ScaleTransform.ScaleYProperty, end);
        }

        /// <summary>Un interrupteur change : son rond glisse, sa coche grandit, la marque de la barre de gauche se déplie.</summary>
        static void Flip(ToggleButton b)
        {
            if (b.Template == null || !b.IsVisible) return;
            int level = Level; if (level == Off) return;
            bool on = b.IsChecked == true;
            var knob = b.Template.FindName("knob", b) as FrameworkElement;
            if (knob != null)
            {
                var rail = VisualTreeHelper.GetParent(knob) as FrameworkElement;
                double way = rail == null ? 16 : Math.Max(0, rail.ActualWidth - knob.ActualWidth - knob.Margin.Left - knob.Margin.Right);
                From(knob, on ? -way : way, 0, 0, level == Full ? 240 : 130, level == Full ? Bounce(.5) : Soft());
            }
            if (!on || level != Full) return;
            var tick = b.Template.FindName("tick", b) as FrameworkElement;
            if (tick != null) Grow(tick, .2, .2, Middle, 0, 240, Bounce(1.2));
            var bar = b.Template.FindName("bar", b) as FrameworkElement;
            if (bar != null) Grow(bar, 1, .1, Middle, 0, 240, Bounce(.8));
        }

        // ---------------------------------------------------------------- fenêtres, menus, messages

        /// <summary>Une petite fenêtre ou un menu qui s'ouvre : il grandit un peu en apparaissant.</summary>
        public static void Pop(FrameworkElement e)
        {
            int level = Level; if (e == null || level == Off) return;
            Appear(e, 0, 130);
            if (level == Full) Grow(e, .95, .95, Middle, 0, 230, Bounce(.7));
        }

        /// <summary>Un voile qui s'ouvre par-dessus une page : le voile apparaît, la fenêtre au milieu fait « Pop ».</summary>
        public static void Overlay(Panel veil)
        {
            veil.IsVisibleChanged += (s, e) =>
            {
                if (!veil.IsVisible || Level == Off) return;
                Appear(veil, 0, 120);
                var box = veil.Children.OfType<Border>().LastOrDefault(x => x.HorizontalAlignment == HorizontalAlignment.Center);
                if (box != null && Level == Full) Grow(box, .95, .95, Middle, 0, 230, Bounce(.7));
            };
        }

        /// <summary>Le message du bas, qui monte en apparaissant.</summary>
        public static void Toast(UIElement e, bool show)
        {
            int level = Level;
            if (level == Off) { e.BeginAnimation(UIElement.OpacityProperty, null); e.Opacity = show ? 1 : 0; return; }
            if (show && level == Full && e.Opacity < .5) From(e, 0, 18, 0, 280, Bounce(.8));
            e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(show ? 1 : 0, Ms(show ? 160 : 260)));
        }

        /// <summary>Agrandit un peu une carte survolée (son premier ScaleTransform).</summary>
        public static void Hover(UIElement e, double to)
        {
            var g = e.RenderTransform as TransformGroup;
            var t = g != null ? g.Children.OfType<ScaleTransform>().FirstOrDefault() : e.RenderTransform as ScaleTransform;
            if (t == null || t.IsFrozen) return;
            if (Level == Off) to = 1;
            var a = new DoubleAnimation(to, Ms(160)) { EasingFunction = Soft() };
            t.BeginAnimation(ScaleTransform.ScaleXProperty, a); t.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }

        /// <summary>Une jauge qui va vers sa nouvelle largeur au lieu d'y sauter.</summary>
        public static void Width(FrameworkElement e, double to)
        {
            double from = e.ActualWidth;
            e.BeginAnimation(FrameworkElement.WidthProperty, null);
            e.Width = to;
            if (Level == Full && e.IsVisible && from > 0 && Math.Abs(from - to) >= 1) e.BeginAnimation(FrameworkElement.WidthProperty, Go(from, to, 0, 420, Soft()));
        }

        // ---------------------------------------------------------------- arrivée d'une page

        const int MaxBlocks = 40;

        /// <summary>La page se met en place : ses blocs arrivent l'un après l'autre, les chiffres montent, les jauges se remplissent. Moins d'une demi-seconde.</summary>
        public static void Arrive(FrameworkElement view)
        {
            int level = Level;
            if (view == null || level == Off) return;
            if (level == Light) { Appear(view, 0, 160); return; }
            List<FrameworkElement> blocks = null;
            try { view.UpdateLayout(); blocks = Blocks(view); } catch { }
            if (blocks == null || blocks.Count < 2) { Slide(view); return; }
            double step = Step(blocks.Count);
            for (int i = 0; i < blocks.Count; i++)
            {
                Appear(blocks[i], i * step, 200);
                From(blocks[i], 0, 18, i * step, 240, Soft());
                Fill(blocks[i], i * step);
            }
        }

        /// <summary>Le léger glissement de toute la page (celles qui ne se découpent pas en blocs, comme la Régie).</summary>
        public static void Slide(FrameworkElement view)
        {
            int level = Level; if (level == Off) return;
            Appear(view, 0, level == Full ? 220 : 160);
            if (level == Full) From(view, 0, 14, 0, 260, Soft());
        }

        /// <summary>Le temps entre deux blocs : 35 ms, ou moins s'il y en a beaucoup, pour que le dernier soit toujours posé avant une demi-seconde.</summary>
        public static double Step(int count) { return count < 2 ? 0 : Math.Min(35, 240.0 / (count - 1)); }

        /// <summary>Les blocs visibles d'une page, de haut en bas puis de gauche à droite.</summary>
        public static List<FrameworkElement> Blocks(FrameworkElement view)
        {
            var found = new List<KeyValuePair<FrameworkElement, Point>>();
            // une page haute défile : ce qui compte est la partie qu'on voit, celle de son conteneur
            var parent = VisualTreeHelper.GetParent(view) as FrameworkElement;
            double h = view.ActualHeight; if (parent != null && parent.ActualHeight > 0) h = Math.Min(h, parent.ActualHeight);
            Gather(view, view, h, found);
            return found.OrderBy(x => Math.Round(x.Value.Y / 24)).ThenBy(x => x.Value.X).Take(MaxBlocks).Select(x => x.Key).ToList();
        }

        static void Gather(Visual d, Visual top, double height, List<KeyValuePair<FrameworkElement, Point>> found)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var e = VisualTreeHelper.GetChild(d, i) as FrameworkElement;
                if (e == null || e.Visibility != Visibility.Visible || e.ActualWidth < 1 || e.ActualHeight < 1 || e.Opacity == 0 || e is ScrollBar || e is AdornerLayer) continue;
                var at = e.TransformToAncestor(top).Transform(new Point(0, 0));
                if (at.Y >= height || at.Y + e.ActualHeight <= 0) continue;
                bool big = e.ActualHeight > height * .75;
                if (!big && (IsCard(e) || e.ActualHeight <= 90) || VisualTreeHelper.GetChildrenCount(e) == 0) { found.Add(new KeyValuePair<FrameworkElement, Point>(e, at)); continue; }
                int before = found.Count;
                Gather(e, top, height, found);
                if (found.Count == before && !big) found.Add(new KeyValuePair<FrameworkElement, Point>(e, at));
            }
        }

        /// <summary>Un bloc qui se voit comme un seul objet : une carte arrondie avec un fond ou un bord.</summary>
        static bool IsCard(FrameworkElement e)
        {
            var b = e as Border;
            if (b == null) return e is Control && !(e is ScrollViewer) && !(e is ContentControl && !(e is ButtonBase)) && !(e is ItemsControl);
            return b.CornerRadius.TopLeft >= 6 && (b.BorderThickness.Top > 0 || b.Background != null);
        }

        /// <summary>Dans un bloc : les gros chiffres montent et les jauges se remplissent.</summary>
        static void Fill(DependencyObject d, double delay)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                var t = c as TextBlock;
                if (t != null) { if (t.FontSize >= 20) Count(t, delay); continue; }
                var b = c as Border;
                if (b != null && IsGauge(b)) { Grow(b, 0, 1, new Point(0, .5), delay, 420, Soft()); continue; }
                if (!(c is TextBoxBase)) Fill(c, delay);
            }
        }

        static bool IsGauge(Border b)
        {
            return b.Child == null && b.HorizontalAlignment == HorizontalAlignment.Left && b.ActualHeight > 0 && b.ActualHeight <= 12 && b.ActualWidth > b.ActualHeight * 2 && b.Background != null
                && VisualTreeHelper.GetParent(b) is Grid;
        }

        // ---------------------------------------------------------------- chiffres qui montent

        static readonly Regex Counted = new Regex(@"^(\d{1,3}|\d{1,6}(?=\s?(?:%|°|Go|Mo|To|Ko|ms|W|MHz|GHz))|\d{1,6}[.,]\d{1,2}(?=\s?(?:%|°|Go|Mo|To|Ko|ms|W|MHz|GHz)))(\s?(?:%|°|Go|Mo|To|Ko|ms|W|MHz|GHz)(?:\W.*|C)?)?$");

        /// <summary>« 64 % » à mi-chemin donne « 32 % ». Null si ce texte n'est pas un chiffre à compter (une date, une version, une durée…).</summary>
        public static string At(string text, double part)
        {
            var m = Counted.Match(text ?? "");
            if (!m.Success) return null;
            string num = m.Groups[1].Value; int cut = num.IndexOfAny(new[] { ',', '.' });
            double v = double.Parse(num.Replace(',', '.'), CultureInfo.InvariantCulture);
            if (v <= 0) return null;
            string s = (v * part).ToString(cut < 0 ? "0" : "0." + new string('0', num.Length - cut - 1), CultureInfo.InvariantCulture);
            return (cut >= 0 ? s.Replace('.', num[cut]) : s) + m.Groups[2].Value;
        }

        class Counter { public string End, Shown; }
        static readonly DependencyProperty CounterProperty = DependencyProperty.RegisterAttached("Counter", typeof(Counter), typeof(Anim), new PropertyMetadata(null));
        static readonly DependencyProperty PartProperty = DependencyProperty.RegisterAttached("Part", typeof(double), typeof(Anim), new PropertyMetadata(1.0, (d, e) =>
        {
            var t = (TextBlock)d; var c = (Counter)t.GetValue(CounterProperty);
            if (c == null) return;
            if (t.Text != c.Shown) { t.ClearValue(CounterProperty); return; }   // l'outil vient d'écrire une nouvelle valeur : elle a raison
            double v = (double)e.NewValue;
            t.Text = c.Shown = v >= 1 ? c.End : At(c.End, v) ?? c.End;
            if (v >= 1) t.ClearValue(CounterProperty);
        }));

        static void Count(TextBlock t, double delay)
        {
            var old = (Counter)t.GetValue(CounterProperty);
            string end = old != null && t.Text == old.Shown ? old.End : t.Text;
            if (At(end, 0) == null || t.Inlines.Count > 1 || System.Windows.Data.BindingOperations.IsDataBound(t, TextBlock.TextProperty)) return;
            t.ClearValue(CounterProperty);
            t.BeginAnimation(PartProperty, null);
            var c = new Counter { End = end, Shown = t.Text };
            t.SetValue(CounterProperty, c);
            var a = Go(0, 1, delay, 420, Soft());
            a.Completed += (s, e) => { if (t.GetValue(CounterProperty) == c) { if (t.Text == c.Shown) t.Text = c.End; t.ClearValue(CounterProperty); } };
            t.BeginAnimation(PartProperty, a);
        }

        // ---------------------------------------------------------------- cartes qui changent de place

        /// <summary>Où sont les cartes (repérées par leur Tag) avant un changement. À donner ensuite à « Moved ».</summary>
        public static Dictionary<string, Point> Places(FrameworkElement host)
        {
            var d = new Dictionary<string, Point>();
            if (Level != Full || !host.IsVisible) return d;
            foreach (var e in Tagged(host)) d[(string)e.Tag] = e.TransformToAncestor(host).Transform(new Point(0, 0));
            return d;
        }

        /// <summary>Après le changement : chaque carte glisse de son ancienne place à la nouvelle.</summary>
        public static void Moved(FrameworkElement host, Dictionary<string, Point> before)
        {
            if (before == null || before.Count == 0 || Level != Full) return;
            host.UpdateLayout();
            foreach (var e in Tagged(host).ToList())
            {
                Point was; if (!before.TryGetValue((string)e.Tag, out was)) { Appear(e, 0, 200); continue; }
                var now = e.TransformToAncestor(host).Transform(new Point(0, 0));
                if (Math.Abs(now.X - was.X) + Math.Abs(now.Y - was.Y) > 1) From(e, was.X - now.X, was.Y - now.Y, 0, 300, Soft());
            }
        }

        static IEnumerable<FrameworkElement> Tagged(DependencyObject d)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var c = VisualTreeHelper.GetChild(d, i); var e = c as Border;
                if (e != null && e.Tag is string) yield return e;
                else foreach (var x in Tagged(c)) yield return x;
            }
        }
    }
}
