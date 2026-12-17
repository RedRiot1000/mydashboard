using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MyDashboard
{
    /// <summary>--animations-test rapport [film.png] : les animations, jouées pour de vrai sur une surface jamais affichée à l'écran.</summary>
    public static class AnimTest
    {
        static void Wait(int ms)
        {
            var f = new DispatcherFrame();
            var t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += (s, e) => { t.Stop(); f.Continue = false; };
            t.Start(); Dispatcher.PushFrame(f);
        }

        /// <summary>Attend l'instant où la prochaine image va être dessinée : ce qu'on lit alors est ce qui se verra.</summary>
        static void Frame(Action read)
        {
            var f = new DispatcherFrame(); EventHandler h = null;
            h = (s, e) => { CompositionTarget.Rendering -= h; read(); f.Continue = false; };
            CompositionTarget.Rendering += h; Dispatcher.PushFrame(f);
        }

        static void Mouse_(UIElement e, RoutedEvent ev)
        {
            e.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = ev });
        }

        static Border Card(double h, UIElement child) { var c = Ui.Card(child, new Thickness(12)); c.Height = h; c.Margin = new Thickness(0, 0, 0, 10); return c; }

        static RenderTargetBitmap Shot(Visual v, int w, int h) { var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); b.Render(v); return b; }

        public static void Run(string report, string film)
        {
            var sb = new StringBuilder(); int ok = 0, n = 0;
            Action<bool, string> check = (c, name) => { n++; if (c) ok++; sb.AppendLine((c ? "OK    " : "ÉCHEC ") + name); };
            var th = new System.Threading.Thread(() =>
            {
                HwndSource src = null;
                try
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    app.Resources.MergedDictionaries.Add((ResourceDictionary)Program.LoadXaml("Theme.xaml"));
                    Anim.Hook();

                    check(Anim.FromSetting(null) == Anim.Full && Anim.FromSetting("") == Anim.Full && Anim.FromSetting("l") == Anim.Light && Anim.FromSetting("0") == Anim.Off
                        && new[] { 0, 1, 2 }.All(x => Anim.FromSetting(Anim.ToSetting(x)) == x), "Réglage : complètes d'origine, et chaque choix est gardé");
                    check(Anim.Choice == Anim.Off, "Sans fenêtre (rendus, tests) : aucune animation");
                    check(Anim.At("64 %", .5) == "32 %" && Anim.At("12,4 Go", .5) == "6,2 Go" && Anim.At("34 ms", 0) == "0 ms" && Anim.At("71 °C", 1) == "71 °C" && Anim.At("7", 1) == "7" && Anim.At("118,3 Go libres", 1) == "118,3 Go libres", "Chiffres : le compte garde l'unité et les décimales");
                    check(new[] { "—", "", null, "5 j 12 h", "17 décembre", "0.7.9", "2026", "0 %", "Rust", "12:34" }.All(x => Anim.At(x, .5) == null), "Chiffres : dates, versions, durées et textes sont laissés tranquilles");
                    check(Anim.Step(1) == 0 && Anim.Step(4) == 35 && Anim.Step(40) * 39 + 240 < 500 && Anim.Step(8) * 7 + 240 < 500, "Arrivée d'une page : finie en moins d'une demi-seconde");
                    check(Anim.Depth(400, 40) > .98 && Anim.Depth(30, 30) < .9 && Anim.Depth(10, 10) >= .88, "Boutons : un grand s'enfonce à peine, un petit un peu plus");

                    // une page d'exemple : un titre, quatre cartes (dont une sous la partie visible), un chiffre, une jauge
                    var num = Ui.Text("64 %", 24, FontWeights.Bold, "Text", new Thickness(0));
                    var gauge = new Border { Height = 4, Width = 120, HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.Red };
                    var inner = new StackPanel(); inner.Children.Add(num); inner.Children.Add(new Grid { Children = { gauge } });
                    var dim = Card(100, new TextBlock { Text = "b" }); dim.Opacity = .6;
                    var tog = Ui.Toggle("Réglage", false, v => { });
                    var btn = Ui.Button("Primary", "Bouton", null);
                    var list = new StackPanel();
                    list.Children.Add(Ui.Text("Titre", 22, FontWeights.Bold, "Text", new Thickness(0, 0, 0, 10)));
                    foreach (var c in new UIElement[] { Card(120, inner), dim, Card(60, tog), btn, Card(700, new TextBlock { Text = "grande" }), Card(100, new TextBlock { Text = "hors de vue" }) }) list.Children.Add(c);
                    var view = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                    var host = new Grid { Width = 600, Height = 500, Children = { view } };
                    // surface sans le style « visible » : elle existe pour Windows, mais rien ne s'affiche
                    src = new HwndSource(new HwndSourceParameters("essai") { Width = 600, Height = 500, WindowStyle = 0 }) { RootVisual = host };
                    Wait(100);
                    var blocks = Anim.Blocks(view);
                    check(blocks.Count == 6 && blocks[0] is TextBlock && blocks[2] == dim && blocks.Contains(btn) && !blocks.Contains(list), "Arrivée : le titre puis les blocs visibles, dans l'ordre (" + blocks.Count + ")");

                    Anim.Force = Anim.Full;
                    Anim.Arrive(view);
                    bool zero = false; Frame(() => zero = blocks.All(x => x.Opacity == 0) && num.Text == "0 %");
                    check(zero, "Arrivée : rien ne clignote, tout part de zéro dès la première image");
                    Wait(230);
                    bool moving = blocks.Any(x => x.Opacity > 0 && x.Opacity < (x == dim ? .6 : 1)) || num.Text != "64 %";
                    check(moving, "Arrivée : les blocs sont en chemin (" + num.Text + ")");
                    Wait(900);
                    check(blocks.All(x => Math.Abs(x.Opacity - (x == dim ? .6 : 1)) < .001 && x.RenderTransform.Value.IsIdentity) && num.Text == "64 %" && gauge.RenderTransform.Value.IsIdentity && gauge.ActualWidth == 120, "Arrivée : à la fin tout est exactement comme avant");

                    Anim.Arrive(view); Wait(120); num.Text = "71 %"; Wait(700);
                    check(num.Text == "71 %", "Chiffres : une nouvelle valeur arrivée en route gagne");
                    Anim.Arrive(view); Wait(80); Anim.Arrive(view); Wait(900);
                    check(num.Text == "71 %" && blocks.All(x => x.RenderTransform.Value.IsIdentity && x.Opacity > .5), "Arrivée relancée en plein milieu : rien ne reste de travers");

                    var face = (FrameworkElement)VisualTreeHelper.GetChild(btn, 0);
                    Mouse_(btn, UIElement.PreviewMouseLeftButtonDownEvent); Wait(160);
                    double low = face.RenderTransform.Value.M11;
                    Mouse_(btn, UIElement.PreviewMouseLeftButtonUpEvent); Wait(600);
                    check(low < 1 && low > .85 && face.RenderTransform.Value.IsIdentity, "Bouton : s'enfonce puis revient à sa taille (" + low.ToString("0.000") + ")");

                    var knob = (FrameworkElement)tog.Template.FindName("knob", tog);
                    tog.IsChecked = true; double start = 0; Frame(() => start = knob.RenderTransform.Value.OffsetX); Wait(500);
                    check(Math.Abs(start + 16) < .5 && knob.RenderTransform.Value.IsIdentity && knob.HorizontalAlignment == HorizontalAlignment.Right, "Interrupteur : le rond glisse d'un bord à l'autre (" + start + ")");

                    // deux cartes échangées
                    Func<string, Border> tagged = k => new Border { Tag = k, Width = 100, Height = 50, RenderTransform = new TransformGroup { Children = { new ScaleTransform(), new TranslateTransform() } } };
                    var wrap = new WrapPanel { Children = { tagged("a"), tagged("b") } };
                    host.Children.Add(wrap); Wait(50);
                    var was = Anim.Places(wrap);
                    wrap.Children.Clear(); var na = tagged("a"); wrap.Children.Add(tagged("b")); wrap.Children.Add(na);
                    Anim.Moved(wrap, was);
                    double off = 0; Frame(() => off = na.RenderTransform.Value.OffsetX); Wait(600);
                    check(was.Count == 2 && off == -100 && na.RenderTransform.Value.IsIdentity, "Cartes : elles partent de leur ancienne place (" + off + ")");
                    Anim.Hover(na, 1.02); Wait(300); double hov = na.RenderTransform.Value.M11; Anim.Hover(na, 1); Wait(300);
                    check(Math.Abs(hov - 1.02) < .001 && na.RenderTransform.Value.IsIdentity, "Cartes : le survol marche toujours");

                    Anim.Force = Anim.Light;
                    Anim.Arrive(view);
                    double faint = 1; Frame(() => faint = view.Opacity);
                    check(faint < .1 && blocks.All(x => x.RenderTransform.Value.IsIdentity) && num.Text == "71 %", "Légères : un simple fondu");
                    Wait(400);
                    Anim.Force = Anim.Off;
                    Anim.Arrive(view); Anim.Pop(face); Anim.Slide(view); Mouse_(btn, UIElement.PreviewMouseLeftButtonDownEvent); tog.IsChecked = false;
                    check(view.Opacity == 1 && face.RenderTransform.Value.IsIdentity && knob.RenderTransform.Value.IsIdentity && blocks.All(x => x.Opacity > .5), "Arrêtées : rien ne bouge");
                    var msg = new Border { Opacity = 0 }; Anim.Toast(msg, true); double up = msg.Opacity; Anim.Toast(msg, false);
                    check(up == 1 && msg.Opacity == 0, "Arrêtées : les messages s'affichent et partent quand même");

                    if (film != null) { src.Dispose(); src = new HwndSource(new HwndSourceParameters("essai2") { Width = 1180, Height = 780, WindowStyle = 0 }); Film(src, film, check); }
                }
                catch (Exception ex) { check(false, "EXCEPTION " + ex); }
                finally { Anim.Force = null; if (src != null) src.Dispose(); }
            });
            th.SetApartmentState(System.Threading.ApartmentState.STA);
            th.Start(); th.Join();
            sb.AppendLine(ok + "/" + n);
            File.WriteAllText(report, sb.ToString(), Encoding.UTF8);
        }

        static FrameworkElement SettingsView(Shell shell)
        {
            return ((Panel)((FrameworkElement)shell.AllModules.First(m => m.Id == "home").View).Parent).Children.OfType<FrameworkElement>().First(x => x.Visibility == Visibility.Visible);
        }

        static byte[] Pixels(RenderTargetBitmap b) { var p = new byte[b.PixelWidth * b.PixelHeight * 4]; b.CopyPixels(p, b.PixelWidth * 4, 0); return p; }

        /// <summary>L'accueil en train d'arriver, image par image, collées côte à côte.</summary>
        static void Film(HwndSource src, string path, Action<bool, string> check)
        {
            var shell = new Shell(true);
            var root = (FrameworkElement)shell.Content; shell.Content = null;
            const int W = 1180, H = 780;
            var box = new Grid { Width = W, Height = H, Children = { root } };
            src.RootVisual = box; shell.Navigate("home"); Wait(300);
            Anim.Force = Anim.Full;
            var v = shell.AllModules.First(m => m.Id == "home").View;
            var t0 = DateTime.UtcNow; Anim.Arrive(v); double start = (DateTime.UtcNow - t0).TotalMilliseconds;
            var shots = new List<RenderTargetBitmap>(); var at = new List<int>(); t0 = DateTime.UtcNow;
            foreach (int ms in new[] { 60, 190, 320, 900 })
            {
                int left = ms - (int)(DateTime.UtcNow - t0).TotalMilliseconds; if (left > 0) Wait(left);
                at.Add((int)(DateTime.UtcNow - t0).TotalMilliseconds); shots.Add(Shot(box, W, H));
            }
            check(start < 150, "Accueil : mise en route de l'arrivée en " + (int)start + " ms, images à " + string.Join(", ", at) + " ms");
            foreach (var id in new[] { "settings", "home", "batteries" })
            {
                Anim.Force = Anim.Off; shell.Navigate(id); Wait(250);
                var page = shell.AllModules.Concat(new Module[0]).Where(m => m.Id == id).Select(m => m.View).FirstOrDefault() ?? SettingsView(shell);
                var a = Pixels(Shot(box, W, H)); Anim.Force = Anim.Full; Anim.Arrive(page); Wait(1000);
                var b = Pixels(Shot(box, W, H)); int diff = 0; for (int i = 0; i < a.Length; i++) if (Math.Abs(a[i] - b[i]) > 2) diff++;
                check(diff == 0, "Page « " + id + " » : pareille au pixel près une fois posée (" + diff + " différences, " + Anim.Blocks(page).Count + " blocs)");
            }
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) for (int i = 0; i < shots.Count; i++) dc.DrawImage(shots[i], new Rect(i % 2 * 800, i / 2 * 530, 790, 522));
            var all = Shot(dv, 1590, 1052);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(all));
            using (var fs = File.Create(path)) enc.Save(fs);
        }
    }
}
