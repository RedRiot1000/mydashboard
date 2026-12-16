using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MyDashboard.RegieApp
{
    /// <summary>Calculs de place des petits widgets du vocal.</summary>
    public static class VoiceGrid
    {
        /// <summary>La plus grande taille de rond qui fait tenir n personnes dans la place donnée (ratio = largeur d'une personne par rapport à son rond). fits = combien tiennent.</summary>
        public static int Size(double w, double h, int n, double ratio, int min, int max, out int cols, out int fits)
        {
            for (int s = max; s >= min; s -= 2)
            {
                cols = Math.Max(1, (int)(w / (s * ratio)));
                int rows = Math.Max(1, (int)(h / (s + 8)));
                if (s == min || (cols * rows >= n && h >= s + 8 && w >= s * ratio)) { fits = Math.Min(n, cols * rows); return s; }
            }
            cols = 1; fits = Math.Min(n, 1);
            return min;
        }
    }

    /// <summary>Le vocal et les streams en petits widgets : qui est là ou qui parle, une seule personne, un seul stream.</summary>
    public partial class RegieBoard
    {
        List<Widget> voiceWidgets = new List<Widget>(), streamWidgets = new List<Widget>();
        readonly Dictionary<string, DateTime> spokeAt = new Dictionary<string, DateTime>();

        /// <summary>Quelqu'un arrive, part, parle ou se coupe : les widgets du vocal suivent tout de suite.</summary>
        void VoiceChanged()
        {
            if (still || editing) return;
            foreach (var w in voiceWidgets) { try { w.Tick(); } catch { } }
        }

        static List<VoiceMember> DemoVoice()
        {
            return new List<VoiceMember>
            {
                new VoiceMember { Id = "1", Name = "Alex" }, new VoiceMember { Id = "2", Name = "Kévin", Streaming = true, Speaking = true, Volume = 130 }, new VoiceMember { Id = "3", Name = "Léa", Muted = true },
                new VoiceMember { Id = "4", Name = "Max", Speaking = true }, new VoiceMember { Id = "5", Name = "Ju", Deaf = true },
            };
        }

        static Brush VoiceColor(VoiceMember m) { return m.Speaking ? Ui.Green : m.Deaf || m.Muted ? Ui.Dim : Ui.Text; }

        /// <summary>Les gens du salon vocal, ou seulement ceux qui parlent.</summary>
        Widget BuildSalon(BlockPlace b)
        {
            string style = Widgets.Get(b, "style");
            bool talkers = Widgets.Get(b, "vus") == "parle", hideMe = Widgets.Get(b, "moi") == "0";
            var dock = new DockPanel { LastChildFill = true };
            var title = Ui.Label("", 11.5, Ui.Dim, FontWeights.SemiBold);
            title.Margin = new Thickness(0, 0, 0, 6);
            DockPanel.SetDock(title, Dock.Top);
            if (Widgets.Get(b, "titre") != "0") dock.Children.Add(title);
            var area = new Grid { Background = Brushes.Transparent, ClipToBounds = true };
            dock.Children.Add(area);
            string sig = null;
            bool demo = false;
            var rings = new Dictionary<string, Action<VoiceMember>>();

            Action paint = () =>
            {
                double aw = area.ActualWidth, ah = area.ActualHeight;
                string self = demo ? "1" : discord != null ? discord.SelfId : null;
                var now = DateTime.Now;
                var people = demo ? DemoVoice() : members.Values.Where(r => r.Data != null).Select(r => r.Data).ToList();
                if (hideMe) people = people.Where(m => m.Id != self).ToList();
                DateTime last;
                // une petite pause dans une phrase ne fait pas disparaître la personne
                if (talkers) people = people.Where(m => m.Speaking || (!demo && spokeAt.TryGetValue(m.Id, out last) && (now - last).TotalSeconds < 1.5)).ToList();
                title.Text = demo ? "Salon des potes" : channelName.Text;
                string want = aw.ToString("0") + "x" + ah.ToString("0") + "/" + demo + "/" + (people.Count == 0 ? title.Text : "")
                    + string.Join("|", people.Select(m => m.Id + "," + m.Name + "," + m.AvatarUrl + "," + m.Muted + m.Deaf + m.Streaming));
                if (want != sig)
                {
                    sig = want;
                    area.Children.Clear(); rings.Clear();
                    if (people.Count == 0)
                        area.Children.Add(Hint(!config.DiscordConfigured ? "Relie Discord dans les réglages de la Régie" : talkers && members.Count > 0 ? "Personne ne parle" : "Pas en vocal"));
                    else if (aw > 8 && ah > 8 && Shows.Is(b)) FillSalon2(area, people, style, aw, ah, self, rings, b);
                    else if (aw > 8 && ah > 8) FillSalon(area, people, style, aw, ah, self, rings);
                }
                foreach (var m in people) { Action<VoiceMember> light; if (rings.TryGetValue(m.Id, out light)) light(m); }
            };
            area.SizeChanged += (s, e) => { try { paint(); } catch { } };
            var w = new Widget { Place = b, View = Shell_(dock), Voice = true };
            w.Tick = () => { demo = false; paint(); };
            w.Demo = () => { demo = true; paint(); };
            return w;
        }

        void FillSalon(Grid area, List<VoiceMember> people, string style, double aw, double ah, string self, Dictionary<string, Action<VoiceMember>> rings)
        {
            bool round = style == "rond", namesOnly = style == "nom";
            int cols, fits;
            int size = VoiceGrid.Size(aw, ah, people.Count, round ? 1.35 : namesOnly ? 5.2 : 4.4, 16, round ? 72 : namesOnly ? 30 : 44, out cols, out fits);
            if (style.Length == 0 && fits < people.Count)
            {
                // trop petit pour les noms : les photos seules, si elles montrent plus de monde
                int cols2, fits2, size2 = VoiceGrid.Size(aw, ah, people.Count, 1.35, 16, 72, out cols2, out fits2);
                if (fits2 > fits) { round = true; cols = cols2; fits = fits2; size = size2; }
            }
            var wrap = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = round ? HorizontalAlignment.Center : HorizontalAlignment.Left };
            int shown = fits < people.Count ? Math.Max(0, fits - 1) : people.Count;   // la dernière place dit combien manquent
            double cell = round ? size * 1.35 : Math.Floor(aw / cols);
            foreach (var m in people.Take(shown))
            {
                var g = new Grid { Width = cell, Height = size + 8 };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = round ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = round ? new GridLength(0) : new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = round ? new GridLength(0) : GridLength.Auto });
                string who = m.Name + (m.Id == self ? " (toi)" : "");
                g.Background = Brushes.Transparent;
                g.ToolTip = who + (m.Deaf ? " · casque coupé" : m.Muted ? " · micro coupé" : "") + (m.Streaming ? " · en live" : "");
                Ellipse ring = null;
                TextBlock name = null;
                if (!namesOnly)
                {
                    var av = Ui.Avatar(m.Name, m.AvatarUrl, size - 4, out ring);
                    av.HorizontalAlignment = HorizontalAlignment.Center; av.VerticalAlignment = VerticalAlignment.Center;
                    if (m.Muted || m.Deaf) av.Opacity = 0.5;
                    g.Children.Add(av);
                }
                if (!round)
                {
                    name = Ui.Label(who, Math.Max(10.5, size * 0.42), Ui.Text, FontWeights.SemiBold);
                    name.VerticalAlignment = VerticalAlignment.Center; name.Margin = new Thickness(namesOnly ? 0 : 7, 0, 4, 0);
                    Grid.SetColumn(name, 1); g.Children.Add(name);
                    var marks = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                    if (m.Streaming) marks.Children.Add(Badge("LIVE", Ui.Red));
                    if (m.Muted || m.Deaf) marks.Children.Add(Ui.Glyph(m.Deaf ? "" : "", 12, Ui.Red));
                    Grid.SetColumn(marks, 2); g.Children.Add(marks);
                }
                string hushId = m.Id;
                if (m.Id != self) { g.ToolTip += "\nClic droit : le baisser quelques minutes"; g.MouseRightButtonUp += (s, e) => { if (editing) return; e.Handled = true; HushUser(hushId); }; }
                var theRing = ring; var theName = name;
                rings[m.Id] = x => { if (theRing != null) theRing.Opacity = x.Speaking ? 1 : 0; if (theName != null) theName.Foreground = VoiceColor(x); };
                wrap.Children.Add(g);
            }
            if (shown < people.Count)
            {
                var more = Ui.Label("+" + (people.Count - shown), Math.Max(11, size * 0.42), Ui.Dim, FontWeights.SemiBold);
                more.Width = cell; more.VerticalAlignment = VerticalAlignment.Center; more.TextAlignment = TextAlignment.Center;
                more.ToolTip = string.Join(", ", people.Skip(shown).Select(x => x.Name));
                wrap.Children.Add(more);
            }
            area.Children.Add(wrap);
        }

        /// <summary>Une seule personne du vocal : si elle parle, et son volume chez moi.</summary>
        Widget BuildPerson(BlockPlace b)
        {
            string id = Widgets.Get(b, "qui");
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var face = new Grid { VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(face);
            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 6, 0) };
            var name = Ui.Label("", 13.5, Ui.Text, FontWeights.SemiBold);
            var state = Ui.Label("", 11, Ui.Dim, FontWeights.Normal);
            var bar = new VolumeBar();
            mid.Children.Add(name); mid.Children.Add(state); mid.Children.Add(bar);
            Grid.SetColumn(mid, 1); g.Children.Add(mid);
            var side = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var pct = Ui.Label("", 11.5, Ui.Dim, FontWeights.SemiBold);
            pct.HorizontalAlignment = HorizontalAlignment.Center; pct.MinWidth = 38; pct.TextAlignment = TextAlignment.Center;
            var cutGlyph = Ui.Glyph("", 13, Ui.Dim);
            var cut = Ui.Button(cutGlyph, () =>
            {
                MemberRow r;
                if (still || editing || !members.TryGetValue(id, out r)) return;
                if (discord == null || !discord.CanWrite) { NeedVoiceRight(); return; }
                QueueUser(id, null, !r.LocalMute);
            }, Brushes.Transparent, Ui.Hover, 7);
            cut.Width = 28; cut.Height = 24; cut.ToolTip = "Ne plus entendre cette personne (pour toi seulement)";
            side.Children.Add(pct); side.Children.Add(cut);
            Grid.SetColumn(side, 2); g.Children.Add(side);
            bar.ValueChanged += v =>
            {
                if (still || editing || !members.ContainsKey(id)) return;
                if (discord == null || !discord.CanWrite) { if (!bar.Dragging) NeedVoiceRight(); return; }
                pct.Text = (int)Math.Round(v * 200) + " %";
                QueueUser(id, (int)Math.Round(v * 200), null);
            };
            string faceSig = null;
            Ellipse ring = null;
            var box = Shell_(g);
            box.ToolTip = "Clic droit : baisser cette personne quelques minutes";
            box.MouseRightButtonUp += (s, e) => { if (editing) return; e.Handled = true; HushUser(id); };
            Action<VoiceMember, bool> paint = (m, muted) =>
            {
                double h = box.ActualHeight > 0 ? box.ActualHeight : 70;
                double d = Math.Max(18, Math.Min(64, Math.Min(h - 28, box.ActualWidth > 0 ? box.ActualWidth * 0.3 : 64)));
                string shownName = m != null ? m.Name : Widgets.Get(b, "pn", "Personne à choisir");
                string want = shownName + "|" + (m == null ? "" : m.AvatarUrl) + "|" + d.ToString("0");
                if (want != faceSig) { faceSig = want; face.Children.Clear(); face.Children.Add(Ui.Avatar(shownName, m == null ? null : m.AvatarUrl, d, out ring)); }
                ring.Opacity = m != null && m.Speaking ? 1 : 0;
                g.Opacity = m == null ? 0.5 : 1;
                name.Text = shownName;
                state.Text = m == null ? (id.Length == 0 ? "à choisir dans ses réglages" : "pas dans ton salon") : muted ? "tu ne l'entends plus" : m.Deaf ? "casque coupé" : m.Muted ? "micro coupé" : m.Streaming ? "en live" : m.Speaking ? "parle" : "dans le salon";
                state.Foreground = m != null && m.Speaking && !muted ? Ui.Green : Ui.Dim;
                state.Visibility = h >= 78 || m == null ? Visibility.Visible : Visibility.Collapsed;
                bar.Visibility = side.Visibility = m == null ? Visibility.Collapsed : Visibility.Visible;
                cut.Visibility = h >= 66 ? Visibility.Visible : Visibility.Collapsed;
                if (m == null) return;
                if (!bar.Dragging) { bar.Value = m.Volume / 200.0; pct.Text = m.Volume + " %"; }
                bar.Muted = muted; cutGlyph.Foreground = muted ? Ui.Red : Ui.Dim;
            };
            bool demo = false;
            var w = new Widget { Place = b, View = box, Voice = true };
            Action refresh = () =>
            {
                if (demo) { var k = DemoVoice()[1]; if (id.Length > 0) k.Name = Widgets.Get(b, "pn", k.Name); paint(k, false); return; }
                MemberRow r;
                members.TryGetValue(id, out r);
                paint(r == null ? null : r.Data, r != null && r.LocalMute);
                int left = HushLeft(id);
                if (left > 0 && r != null && !r.LocalMute) { state.Text = "baissé encore " + left + " min"; state.Foreground = Orange; }
            };
            w.Tick = () => { demo = false; refresh(); };
            w.Demo = () => { demo = true; refresh(); };
            box.SizeChanged += (s, e) => { try { refresh(); } catch { } };
            return w;
        }

        DateTime rightAsked = DateTime.MinValue;

        void NeedVoiceRight()
        {
            if ((DateTime.Now - rightAsked).TotalSeconds < 10) return;
            rightAsked = DateTime.Now;
            Toast(new DiscordNotification { Title = "Volume des personnes", Body = "Discord n'a pas encore donné son accord : clique sur « Autoriser le contrôle du vocal » dans le grand bloc « En vocal »." });
        }

        // ---------------------------------------------------------------- streams

        readonly Dictionary<string, StreamTiler.Slot> streamSlots = new Dictionary<string, StreamTiler.Slot>();
        readonly Dictionary<string, IntPtr> streamPicks = new Dictionary<string, IntPtr>();   // choisis avec les flèches, tant que le stream est ouvert

        /// <summary>Y a-t-il un endroit où ranger un stream : le grand bloc, ou un petit widget, même dans un groupe ?</summary>
        public static bool HasStreams(List<BlockPlace> layout)
        {
            return Blocks.Placed(layout).Any(x => x.Id == Blocks.Streams || Blocks.KindOf(x.Id) == Widgets.Mur || Blocks.KindOf(x.Id) == Widgets.Stream
                || (Blocks.KindOf(x.Id) == Widgets.Groupe && Groups.Parse(Widgets.Get(x, "items")).Any(k => Blocks.KindOf(k.Id) == Widgets.Stream || Blocks.KindOf(k.Id) == Widgets.Mur)));
        }

        /// <summary>Un seul stream, choisi par son rang ou avec les flèches. La barre est sous l'image : la copie se dessine par-dessus tout le reste.</summary>
        Widget BuildStream(BlockPlace b)
        {
            var dock = new DockPanel();
            var line = new DockPanel { Margin = new Thickness(4, 6, 0, 0) };
            var next = Mini("›", () => StepStream(b.Id, 1), false, "Stream suivant");
            var prev = Mini("‹", () => StepStream(b.Id, -1), false, "Stream précédent");
            next.Margin = new Thickness(0);
            DockPanel.SetDock(next, Dock.Right); DockPanel.SetDock(prev, Dock.Right);
            line.Children.Add(next); line.Children.Add(prev);
            var label = Ui.Label("", 11.5, Ui.Dim, FontWeights.SemiBold);
            label.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(label);
            DockPanel.SetDock(line, Dock.Bottom);
            if (Widgets.Get(b, "barre") != "0") dock.Children.Add(line);
            var hint = Hint("");
            var screen = new Border { Background = new SolidColorBrush(Ui.Rgb(0x0B, 0x0E, 0x16)), CornerRadius = new CornerRadius(8), Child = hint };
            dock.Children.Add(screen);
            var w = new Widget { Place = b, View = Shell_(dock, 6), Screen = screen };
            Action<int, int, string> paint = (at, count, text) =>
            {
                label.Text = count == 0 ? "Aucun stream" : at < 0 ? "Stream fermé" : count == 1 ? (liveUsers.Count == 1 ? LiveName(liveUsers.First()) : "Stream") : "Stream " + (at + 1) + " / " + count;
                prev.Visibility = next.Visibility = count > 1 || (count == 1 && at < 0) ? Visibility.Visible : Visibility.Collapsed;
                hint.Text = text;
            };
            w.Tick = () =>
            {
                StreamTiler.Slot s;
                streamSlots.TryGetValue(b.Id, out s);
                int at = s == null || s.Shown == IntPtr.Zero ? -1 : tiler.Ready.IndexOf(s.Shown);
                int count = s == null ? 0 : tiler.Ready.Count;
                paint(at, count, at >= 0 ? "" : !onScreen ? "Les streams s'affichent quand la Régie est sur l'écran 2" : count > 0 || wallOn ? "Les streams ouverts sont déjà affichés ailleurs" : "Aucun stream ouvert");
            };
            w.Demo = () => paint(0, 2, "Le stream s'affiche ici");
            return w;
        }

        string LiveName(string user)
        {
            var r = members.Values.FirstOrDefault(x => x.Data != null && user.Equals(x.Data.Username, StringComparison.OrdinalIgnoreCase));
            return r == null ? user : r.Data.Name;
        }

        /// <summary>Passe au stream suivant ou précédent. S'il est déjà dans un autre widget, les deux échangent.</summary>
        void StepStream(string id, int dir)
        {
            StreamTiler.Slot me;
            if (still || editing || !streamSlots.TryGetValue(id, out me) || tiler.Ready.Count == 0) return;
            int n = tiler.Ready.Count, at = tiler.Ready.IndexOf(me.Shown);
            var want = tiler.Ready[at < 0 ? (dir > 0 ? 0 : n - 1) : (at + dir + n) % n];
            if (want == me.Shown) return;
            foreach (var other in streamSlots.Values.Where(x => x.Id != id && x.Shown != IntPtr.Zero).ToList())
                streamPicks[other.Id] = other.Shown == want && me.Shown != IntPtr.Zero ? me.Shown : other.Shown;   // les autres gardent le leur
            streamPicks[id] = want;
            TileStreams();
        }

        /// <summary>Pour les tests : ceux qui seraient montrés par « Qui parle ».</summary>
        public int TestRecentTalkers { get { return spokeAt.Count; } }

        void PaintStreams() { foreach (var w in streamWidgets) { try { if (!editing) w.Tick(); } catch { } } }
    }
}
