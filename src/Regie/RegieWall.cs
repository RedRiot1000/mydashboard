using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyDashboard.RegieApp
{
    /// <summary>Le rangement des streams : des images 16:9 les plus grandes possible, serrées et centrées, avec la place d'un nom sous chacune.</summary>
    public static class StreamWall
    {
        public const string Auto = "", Grand = "grand", Cote = "cote", Pile = "pile";

        /// <summary>Les images (sans leur nom) de « n » streams dans la zone. « big » : celui affiché en grand, les autres en bande ; -1 = tous pareils.</summary>
        public static List<StreamTiler.RECT> Cells(StreamTiler.RECT a, int n, string style, int big, int gap, int label)
        {
            var res = new List<StreamTiler.RECT>();
            if (n <= 0 || a.Width < 8 || a.Height < 8) return res;
            if (n > 1 && big >= 0 && big < n) return WithBig(a, n, big, gap, label);
            int cols = 1; double w = -1;
            for (int c = 1; c <= n; c++)
            {
                if ((style == Cote && c != n) || (style == Pile && c != 1)) continue;
                int r = (n + c - 1) / c;
                double fit = Wide((a.Width - (c - 1) * gap) / (double)c, (a.Height - (r - 1) * gap) / (double)r - label);
                if (fit > w) { w = fit; cols = c; }
            }
            int rows = (n + cols - 1) / cols, iw = Math.Max(1, (int)w), ih = Math.Max(1, (int)(w * 9 / 16));
            int top = a.Top + (a.Height - rows * (ih + label) - (rows - 1) * gap) / 2;
            for (int i = 0; i < n; i++)
            {
                int row = i / cols, inRow = Math.Min(cols, n - row * cols);
                int left = a.Left + (a.Width - inRow * iw - (inRow - 1) * gap) / 2;
                res.Add(Box(left + (i % cols) * (iw + gap), top + row * (ih + label + gap), iw, ih));
            }
            return res;
        }

        static double Wide(double w, double h) { return Math.Max(1, Math.Min(w, h * 16 / 9)); }
        static StreamTiler.RECT Box(int x, int y, int w, int h) { return new StreamTiler.RECT { Left = x, Top = y, Right = x + Math.Max(1, w), Bottom = y + Math.Max(1, h) }; }

        static List<StreamTiler.RECT> WithBig(StreamTiler.RECT a, int n, int big, int gap, int label)
        {
            int k = n - 1;
            // la bande à droite, ou en dessous : ce qui laisse la plus grande image
            double sideW = Wide(a.Width * 0.28, (a.Height - (k - 1) * gap) / (double)k - label);
            double bigSide = Wide(a.Width - gap - sideW, a.Height - label);
            double underW = Wide((a.Width - (k - 1) * gap) / (double)k, a.Height * 0.28 - label);
            double bigUnder = Wide(a.Width, a.Height - gap - label - (underW * 9 / 16 + label));
            bool side = bigSide >= bigUnder;
            int bw = (int)(side ? bigSide : bigUnder), bh = bw * 9 / 16, sw = (int)(side ? sideW : underW), sh = sw * 9 / 16;
            int x0, y0, sx, sy;
            if (side)
            {
                x0 = a.Left + (a.Width - bw - gap - sw) / 2; y0 = a.Top + (a.Height - bh - label) / 2;
                sx = x0 + bw + gap; sy = a.Top + (a.Height - k * (sh + label) - (k - 1) * gap) / 2;
            }
            else
            {
                x0 = a.Left + (a.Width - bw) / 2; y0 = a.Top + (a.Height - bh - label - gap - sh - label) / 2;
                sx = a.Left + (a.Width - k * sw - (k - 1) * gap) / 2; sy = y0 + bh + label + gap;
            }
            var res = new List<StreamTiler.RECT>();
            int at = 0;
            for (int i = 0; i < n; i++)
            {
                if (i == big) { res.Add(Box(x0, y0, bw, bh)); continue; }
                res.Add(side ? Box(sx, sy + at * (sh + label + gap), sw, sh) : Box(sx + at * (sw + gap), sy, sw, sh));
                at++;
            }
            return res;
        }

        /// <summary>
        /// Les lives à découper dans la fenêtre de l'appel : Discord n'en ouvre qu'une pour tous. Vide = montrer la fenêtre entière
        /// (positions lues avant un changement de taille, ou un seul live qui la remplit déjà).
        /// </summary>
        public static List<DiscordWatcher.Part> Usable(IEnumerable<DiscordWatcher.Part> parts, IntPtr window, int clientW, int clientH)
        {
            var mine = (parts ?? new List<DiscordWatcher.Part>()).Where(p => p.Hwnd == window && Math.Abs(p.WinW - clientW) <= 2 && Math.Abs(p.WinH - clientH) <= 2).ToList();
            if (mine.Count == 1 && mine[0].W * (double)mine[0].H > 0.7 * clientW * clientH) mine.Clear();
            return mine;
        }

        /// <summary>Discord montre-t-il un live en grand (les autres tout petits ou absents) au lieu de la grille ?</summary>
        public static bool NeedsGrid(int lives, List<double> areas)
        {
            return lives >= 2 && areas.Count > 0 && (areas.Count < lives || areas.Max() > 1.7 * areas.Min());
        }
    }

    public partial class RegieBoard
    {
        /// <summary>Une image à montrer : toute la fenêtre de Discord, ou le live d'une personne découpé dedans.</summary>
        class Shot { public IntPtr Source; public string User; public int[] Crop; }

        readonly List<string> wallOrder = new List<string>();   // l'ordre d'arrivée : les images ne changent pas de place toutes seules
        readonly Dictionary<string, string> wallBig = new Dictionary<string, string>();   // widget -> le live agrandi d'un clic
        volatile bool wallOn;   // un endroit qui montre tous les lives à la fois (lu par le fil qui surveille Discord)

        /// <summary>Tous les lives de l'appel, rangés tout seuls. Un clic sur une image l'agrandit.</summary>
        Widget BuildWall(BlockPlace b)
        {
            bool names = Widgets.Get(b, "noms") != "0";
            var hint = Hint("");
            var labels = new Canvas { ClipToBounds = true, IsHitTestVisible = false };
            var inner = new Grid { Background = Brushes.Transparent };
            inner.Children.Add(hint); inner.Children.Add(labels);
            var screen = new Border { Child = inner, Background = Brushes.Transparent };
            var w = new Widget { Place = b, View = Shell_(screen, 6), Screen = screen };
            string painted = null;   // rien à redessiner tant que rien ne bouge
            var cells = new List<Rect>(); var keys = new List<string>();
            Action<List<string>, List<StreamTiler.RECT>, double, double> paint = (users, rects, sx, sy) =>
            {
                string now = sx + "|" + onScreen + "|" + liveUsers.Count + "|" + string.Join("|", users.Select((u, i) => LiveName(u) + " " + rects[i].Left + " " + rects[i].Top + " " + rects[i].Width));
                if (now == painted) return;
                painted = now;
                cells.Clear(); keys.Clear(); labels.Children.Clear();
                for (int i = 0; i < rects.Count; i++)
                {
                    var r = new Rect(rects[i].Left / sx, rects[i].Top / sy, rects[i].Width / sx, rects[i].Height / sy);
                    cells.Add(r); keys.Add(users[i]);
                    var back = new Border { Width = r.Width, Height = r.Height, Background = new SolidColorBrush(Ui.Rgb(0x0B, 0x0E, 0x16)), CornerRadius = new CornerRadius(4) };
                    if (still) back.Child = Hint("Le stream s'affiche ici");
                    Canvas.SetLeft(back, r.X); Canvas.SetTop(back, r.Y); labels.Children.Add(back);
                    if (!names) continue;
                    var t = Ui.Label(users[i].Length == 0 ? "Stream" : LiveName(users[i]), 11.5, Ui.Dim, FontWeights.SemiBold);
                    t.Width = r.Width; t.TextAlignment = TextAlignment.Center; t.TextTrimming = TextTrimming.CharacterEllipsis;
                    Canvas.SetLeft(t, r.X); Canvas.SetTop(t, r.Bottom + 2); labels.Children.Add(t);
                }
                inner.Cursor = rects.Count > 1 ? System.Windows.Input.Cursors.Hand : null;
                hint.Text = rects.Count > 0 ? "" : !onScreen && !still ? "Les streams s'affichent quand la Régie est sur l'écran 2"
                    : liveUsers.Count > 0 ? "Live repéré, j'attends que Discord l'ouvre" : "Aucun stream ouvert";
            };
            inner.MouseLeftButtonUp += (s, e) =>
            {
                if (still || editing || cells.Count < 2) return;
                var p = e.GetPosition(inner);
                int at = cells.FindIndex(c => c.Contains(p));
                if (at < 0) return;
                string chosen; wallBig.TryGetValue(b.Id, out chosen);
                wallBig[b.Id] = chosen == keys[at] ? null : keys[at];
                e.Handled = true;
                Dispatcher.BeginInvoke(new Action(() => { if (started) TileStreams(); }), System.Windows.Threading.DispatcherPriority.Background);
            };
            w.Wall = paint;
            w.Tick = () => { if (mirror.Count == 0 && !wallOn) paint(new List<string>(), new List<StreamTiler.RECT>(), 1, 1); };
            Action demo = () =>
            {
                if (screen.ActualWidth < 8) return;
                var users = new List<string> { "Kévin", "Léa", "Max" };
                var area = new StreamTiler.RECT { Right = (int)screen.ActualWidth, Bottom = (int)screen.ActualHeight };
                paint(users, StreamWall.Cells(area, 3, Widgets.Get(b, "style"), Widgets.Get(b, "style") == StreamWall.Grand ? 0 : -1, 8, names ? 20 : 0), 1, 1);
            };
            w.Demo = demo;
            if (still) screen.SizeChanged += (s, e) => demo();
            return w;
        }

        /// <summary>Les images à montrer pour ces fenêtres : chaque live à part quand on sait où il est.</summary>
        List<Shot> Shots(IEnumerable<IntPtr> windows, bool cut)
        {
            var res = new List<Shot>();
            var parts = watcher == null || !cut ? null : watcher.Parts;
            foreach (var h in windows)
            {
                int cw, ch; StreamMirror.ClientSize(h, out cw, out ch);
                var mine = StreamWall.Usable(parts, h, cw, ch);
                if (mine.Count == 0) res.Add(new Shot { Source = h, User = liveUsers.Count == 1 ? liveUsers.First() : "" });
                foreach (var p in mine)
                {
                    // 2 px de moins de chaque côté : le liseré vert de celui qui parle
                    int l = Math.Max(0, p.X + 2), t = Math.Max(0, p.Y + 2);
                    res.Add(new Shot { Source = h, User = p.User, Crop = new[] { t, Math.Max(0, ch - p.Y - p.H + 2), l, Math.Max(0, cw - p.X - p.W + 2) } });
                }
            }
            wallOrder.RemoveAll(u => !res.Any(x => x.User == u));
            foreach (var x in res) if (!wallOrder.Contains(x.User)) wallOrder.Add(x.User);
            return res.OrderBy(x => wallOrder.IndexOf(x.User)).ToList();
        }

        /// <summary>La place de chaque image dans le widget « Tous les streams », ou dans le grand bloc (wall = null).</summary>
        List<StreamTiler.RECT> WallCells(Widget wall, StreamTiler.RECT area, List<Shot> shots, double sx, double sy)
        {
            if (wall == null) return StreamWall.Cells(area, shots.Count, "", -1, 8, 0);
            string style = Widgets.Get(wall.Place, "style"), chosen;
            wallBig.TryGetValue(wall.Place.Id, out chosen);
            int big = string.IsNullOrEmpty(chosen) ? -1 : shots.FindIndex(x => x.User == chosen);
            if (big < 0 && style == StreamWall.Grand) big = 0;
            var cells = StreamWall.Cells(area, shots.Count, style, big, (int)(8 * sx), Widgets.Get(wall.Place, "noms") == "0" ? 0 : (int)(20 * sy));
            wall.Wall(shots.Select(x => x.User).ToList(), cells.Select(c => new StreamTiler.RECT { Left = c.Left - area.Left, Top = c.Top - area.Top, Right = c.Right - area.Left, Bottom = c.Bottom - area.Top }).ToList(), sx, sy);
            return cells;
        }
    }
}
