using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MyDashboard.CaptureApp
{
    /// <summary>« Capture » : clips de jeu (tampon façon ShadowPlay), enregistrement de l'écran, pipette / loupe / règle.</summary>
    public class CaptureModule : Module
    {
        CapturePage page;
        public override string Id { get { return "capture"; } }
        public override string Title { get { return "Capture"; } }
        public override string Blurb { get { return "Clips de jeu, enregistrement de l'écran, pipette et règle."; } }
        public override string Glyph { get { return "\uE714"; } }
        public override Color[] Colors { get { return CapturePage.Palette; } }
        protected override FrameworkElement Build() { page = new CapturePage(Shell.Current.Still); return page; }
        public override void OnShown() { page.Refresh(); }
        public override void SelectTab(int i) { var v = View; page.Demo(i); }
        public override bool Busy { get { return Capturer.Recording; } }
        public override string BusyText { get { return "Un enregistrement de l'écran est en cours : fermer MyDashboard l'arrête (la vidéo est gardée)."; } }
        public override void Cancel() { if (Capturer.Recording) Capturer.Record.Stop(); }

        public override HomeStatus GetHomeStatus()
        {
            if (Capturer.Recording) return new HomeStatus("Enregistrement en cours · " + CapturePage.Clock(Capturer.Record.Elapsed), HomeStatus.Tone.Warn);
            var s = CapSettings.Get();
            if (Capturer.BufferOn) return new HomeStatus("Clips prêts · " + Capturer.HotName(s.HotClip, true) + " garde " + CapturePage.Last(s.ClipSeconds), HomeStatus.Tone.Good);
            return null;
        }
    }

    public class CapturePage : Grid
    {
        public static readonly Color[] Palette = { Modules.C("#DC2626"), Modules.C("#EF4444"), Modules.C("#F87171") };
        static readonly Color Green = Modules.C("#34D399"), Red = Modules.C("#F87171"), Amber = Modules.C("#FBBF24");
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        readonly bool still;
        readonly StackPanel recView = new StackPanel(), libView = new StackPanel(), pickView = new StackPanel();
        readonly RadioButton[] tabs = new RadioButton[3];
        int tab;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };

        // état simulé pour les rendus
        bool demo, dBuffer, dRecord;
        List<Library.Item> dItems;

        public CapturePage(bool still)
        {
            this.still = still;
            System.Windows.Documents.TextElement.SetFontFamily(this, (FontFamily)Application.Current.FindResource("Ui"));
            var outer = new DockPanel { Margin = new Thickness(28, 22, 18, 0) };
            Children.Add(outer);
            var head = new DockPanel { Margin = new Thickness(0, 0, 10, 14) };
            var tp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var names = new[] { new[] { "\uE714", "Clips et vidéo" }, new[] { "\uE8B2", "Mes vidéos" }, new[] { "\uE790", "Pipette et règle" } };
            for (int i = 0; i < 3; i++)
            {
                tabs[i] = Seg(names[i][0], names[i][1], i == 0);
                int k = i; tabs[i].Checked += (s, e) => SetTab(k);
                tp.Children.Add(tabs[i]);
            }
            DockPanel.SetDock(tp, Dock.Right); head.Children.Add(tp);
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(Ui.GlyphTile("\uE714", 42, 20, 13, Palette));
            var tt = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            tt.Children.Add(Ui.Text("Capture", 22, FontWeights.Bold, "Text", new Thickness(0)));
            tt.Children.Add(Ui.Text("Clips, vidéo de l'écran, pipette", 12, FontWeights.Normal, "FaintText", new Thickness(0, -2, 0, 0)));
            titleRow.Children.Add(tt);
            head.Children.Add(titleRow);
            DockPanel.SetDock(head, Dock.Top); outer.Children.Add(head);
            var host = new Grid();
            foreach (var v in new[] { recView, libView, pickView }) { v.Margin = new Thickness(0, 0, 10, 18); host.Children.Add(v); }
            outer.Children.Add(new ScrollViewer { Content = host, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            if (!still)
            {
                Capturer.Changed += () => { if (tab == 0) BuildRec(); if (tab == 1) BuildLib(); };
                Picker.Picked += h => { if (tab == 2) BuildPick(); };
                timer.Tick += (s, e) => { if (IsVisible && tab == 0) Tick(); };
                timer.Start();
            }
            SetTab(0);
        }

        static RadioButton Seg(string glyph, string text, bool on)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = glyph, FontFamily = (FontFamily)Application.Current.FindResource("Glyph"), FontSize = 12, Margin = new Thickness(0, 1, 7, 0) });
            sp.Children.Add(new TextBlock { Text = text });
            var rb = new RadioButton { GroupName = "capture-tab", Content = sp, IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
            rb.SetResourceReference(FrameworkElement.StyleProperty, "Seg");
            return rb;
        }

        void SetTab(int t)
        {
            tab = t;
            recView.Visibility = t == 0 ? Visibility.Visible : Visibility.Collapsed;
            libView.Visibility = t == 1 ? Visibility.Visible : Visibility.Collapsed;
            pickView.Visibility = t == 2 ? Visibility.Visible : Visibility.Collapsed;
            if (tabs[t].IsChecked != true) tabs[t].IsChecked = true;
            Refresh();
        }

        public void Refresh()
        {
            if (tab == 0) BuildRec(); else if (tab == 1) BuildLib(); else BuildPick();
        }

        // =============================================================== petits outils

        static Border Section(string title, string sub, UIElement body)
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text(title, 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            if (sub != null) { var s = Ui.Text(sub, 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0)); s.TextWrapping = TextWrapping.Wrap; sp.Children.Add(s); }
            sp.Children.Add(new Border { Margin = new Thickness(0, 12, 0, 0), Child = body });
            var c = Ui.Card(sp, new Thickness(20, 14, 20, 18)); c.Margin = new Thickness(0, 0, 0, 12);
            return c;
        }

        static WrapPanel Chips(string group, string[][] choices, string current, Action<string> set)
        {
            var w = new WrapPanel();
            foreach (var ch in choices)
            {
                var rb = new RadioButton { Content = ch[1], GroupName = group, IsChecked = ch[0] == current, Margin = new Thickness(0, 0, 6, 6) };
                rb.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
                var val = ch[0];
                rb.Checked += (s, ev) => set(val);
                w.Children.Add(rb);
            }
            return w;
        }

        static TextBlock Small(string s, string key = "FaintText")
        {
            var t = Ui.Text(s, 12, FontWeights.Normal, key, new Thickness(0, 6, 8, 0)); t.TextWrapping = TextWrapping.Wrap; return t;
        }

        static UIElement Row(string label, params UIElement[] els)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var l = Ui.Text(label, 13, FontWeights.Normal, "SubText", new Thickness(0, 7, 10, 0)); l.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(l);
            var sp = new StackPanel();
            foreach (var e in els) sp.Children.Add(e);
            Grid.SetColumn(sp, 1); g.Children.Add(sp);
            return g;
        }

        public static string Clock(TimeSpan t) { return t.TotalHours >= 1 ? ((int)t.TotalHours) + ":" + t.ToString("mm\\:ss") : t.ToString("mm\\:ss"); }
        public static string Last(int s) { return s < 60 ? "les " + s + " dernières secondes" : s == 60 ? "la dernière minute" : "les " + (s / 60) + " dernières minutes"; }
        static string Cap(string s) { return char.ToUpper(s[0]) + s.Substring(1); }
        public static string Secs(int s) { return s >= 60 ? (s / 60) + " min" : s + " s"; }

        static Border Dot(Color c, double size)
        {
            return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = new SolidColorBrush(c), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) };
        }

        // =============================================================== onglet 1 : clips et vidéo

        TextBlock bufLive, recLive;

        bool BufOn { get { return demo ? dBuffer : Capturer.BufferOn; } }
        bool RecOn { get { return demo ? dRecord : Capturer.Recording; } }

        void BuildRec()
        {
            recView.Children.Clear();
            var s = CapSettings.Get();
            if (!ColisApp.Video.Ready && !demo) { recView.Children.Add(FfmpegCard()); return; }

            if (!demo && (Capturer.LastError != null || Capturer.LastWarning != null))
            {
                var e = Small(Capturer.LastError ?? ("Attention : " + Capturer.LastWarning));
                e.Foreground = new SolidColorBrush(Capturer.LastError != null ? Red : Amber); e.Margin = new Thickness(4, 0, 0, 10);
                recView.Children.Add(e);
            }

            // ---- clips
            var cl = new StackPanel();
            var top = new DockPanel();
            var act = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (BufOn)
            {
                var save = Ui.Button("Primary", Ui.IconLabel("\uE74E", "Faire un clip (" + Secs(s.ClipSeconds) + ")"), () => Capturer.SaveClip()); save.Margin = new Thickness(0, 0, 8, 0); save.IsEnabled = !still;
                act.Children.Add(save);
            }
            var onOff = Ui.Button(BufOn ? "Ghost" : "Primary", Ui.IconLabel(BufOn ? "\uE71A" : "\uE768", BufOn ? "Éteindre" : "Allumer"), () =>
            {
                var st = CapSettings.Get();
                st.BufferOn = !Capturer.BufferOn; st.Save();
                if (st.BufferOn) Capturer.StartBuffer(); else Capturer.StopBuffer();
                BuildRec();
            });
            onOff.IsEnabled = !still && !Capturer.Starting;
            act.Children.Add(onOff);
            DockPanel.SetDock(act, Dock.Right); top.Children.Add(act);
            var stl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            stl.Children.Add(Dot(BufOn ? Green : Modules.C("#5B6275"), 10));
            var stt = new StackPanel();
            stt.Children.Add(Ui.Text(BufOn ? "Tampon allumé" : !demo && Capturer.Starting ? "Démarrage…" : "Tampon éteint", 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            bufLive = Ui.Text("", 12, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0));
            stt.Children.Add(bufLive);
            stl.Children.Add(stt);
            top.Children.Add(stl);
            cl.Children.Add(top);
            cl.Children.Add(Small(BufOn
                ? Cap(Last(s.ClipSeconds)) + " de l'écran" + (s.PcSound || s.Mic ? " et du son" : "") + " " + (s.ClipSeconds == 60 ? "est gardée" : "sont gardées") + " en continu. Il s'est passé un truc en jeu ? " + Capturer.HotName(s.HotClip, true) + " en fait un clip, sans quitter le jeu."
                : "Allumé, MyDashboard garde en permanence les dernières secondes de l'écran (sans rien écrire de définitif) : un appui sur " + Capturer.HotName(s.HotClip, true) + " en fait un clip. Il reste allumé, même après un redémarrage, tant que tu ne l'éteins pas. Encodé par la carte graphique, ça ne coûte presque rien en jeu."));
            recView.Children.Add(Section("Clips de jeu", null, cl));

            // ---- enregistrement
            var rc = new DockPanel();
            var rb = Ui.Button(RecOn ? "Ghost" : "Primary", Ui.IconLabel(RecOn ? "\uE71A" : "\uE7C8", RecOn ? "Arrêter" : "Démarrer"), () => { Capturer.ToggleRecord(); BuildRec(); });
            rb.IsEnabled = !still && !Capturer.Starting; rb.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(rb, Dock.Right); rc.Children.Add(rb);
            var rl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            rl.Children.Add(Dot(RecOn ? Red : Modules.C("#5B6275"), 10));
            var rt = new StackPanel();
            rt.Children.Add(Ui.Text(RecOn ? "Enregistrement en cours" : "Enregistrer l'écran", 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            recLive = Ui.Text(RecOn ? "" : "Du début à la fin, sans limite de durée. " + Capturer.HotName(s.HotRecord, true) + " lance et arrête, même en jeu.", 12, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0));
            recLive.TextWrapping = TextWrapping.Wrap;
            rt.Children.Add(recLive);
            rl.Children.Add(rt);
            rc.Children.Add(rl);
            recView.Children.Add(Section("Vidéo de l'écran", null, rc));

            // ---- réglages
            var st2 = new StackPanel();
            Action changed = () => { s.Save(); Capturer.RestartBuffer(); };
            st2.Children.Add(Row("Images par seconde", Chips("cap-fps", new[] { new[] { "30", "30" }, new[] { "60", "60" } }, s.Fps.ToString(), v => { s.Fps = int.Parse(v); changed(); })));
            st2.Children.Add(Row("Qualité", Chips("cap-q", new[] { new[] { "0", "Normale (fichiers légers)" }, new[] { "1", "Haute" }, new[] { "2", "Très haute" } }, s.Quality.ToString(), v => { s.Quality = int.Parse(v); changed(); })));
            var pcName = demo ? "Casque (Arctis Nova 3P Wireless)" : AudioTap.DefaultName(true);
            var micName = demo ? "Microphone sur casque (Arctis Nova 3P Wireless)" : AudioTap.DefaultName(false);
            var t1 = Ui.Toggle("Son du PC" + (pcName != null ? "  ·  " + pcName : ""), s.PcSound, v => { s.PcSound = v; changed(); });
            var t2 = Ui.Toggle("Micro" + (micName != null ? "  ·  " + micName : "  ·  aucun micro trouvé"), s.Mic, v => { s.Mic = v; changed(); }); t2.Margin = new Thickness(0, 6, 0, 0);
            st2.Children.Add(Row("Son", t1, t2));
            st2.Children.Add(Row("Durée des clips", Chips("cap-len", new[] { new[] { "15", "15 s" }, new[] { "30", "30 s" }, new[] { "60", "1 min" }, new[] { "120", "2 min" }, new[] { "300", "5 min" } }, s.ClipSeconds.ToString(), v => { s.ClipSeconds = int.Parse(v); changed(); BuildRec(); })));
            var folder = new WrapPanel();
            var fl = Ui.Text(s.VideoFolder, 12.5, FontWeights.Normal, "Text", new Thickness(0, 7, 10, 0)); fl.TextTrimming = TextTrimming.CharacterEllipsis; fl.MaxWidth = 420;
            folder.Children.Add(fl);
            var ch = Ui.Button("Ghost", "Changer", () =>
            {
                var p = FolderPicker.Pick(Window.GetWindow(this), "Dossier des vidéos", s.VideoFolder);
                if (p == null) return;
                s.Folder = p; s.Save(); BuildRec();
            }); ch.Margin = new Thickness(0, 0, 6, 0); ch.IsEnabled = !still;
            var op = Ui.Button("Ghost", "Ouvrir", () => { Directory.CreateDirectory(s.VideoFolder); Library.Open(s.VideoFolder); }); op.IsEnabled = !still;
            folder.Children.Add(ch); folder.Children.Add(op);
            st2.Children.Add(Row("Dossier", folder, Small("Les clips vont dans le sous-dossier « Clips ». Ils sont nommés d'après le jeu au premier plan.")));
            st2.Children.Add(Row("Raccourci clip", new HotkeyBox(s.HotClip, Capturer.DefClip, Capturer.IdClip, v => { s.HotClip = v.Length == 0 ? "off" : v; s.Save(); Capturer.ApplyHotkeys(); BuildRec(); }, !still || demo)));
            st2.Children.Add(Row("Raccourci vidéo", new HotkeyBox(s.HotRecord, Capturer.DefRecord, Capturer.IdRecord, v => { s.HotRecord = v.Length == 0 ? "off" : v; s.Save(); Capturer.ApplyHotkeys(); BuildRec(); }, !still || demo)));
            var enc = Session.Encoder(s);
            var encRow = new WrapPanel();
            encRow.Children.Add(Ui.Text(demo ? "NVIDIA NVENC (carte graphique)" : enc != null ? enc.Label : "pas encore testé (au premier enregistrement)", 12.5, FontWeights.Normal, "Text", new Thickness(0, 7, 10, 0)));
            var re = Ui.Button("Link", "Retester", () =>
            {
                var st = CapSettings.Get(); st.Encoder = "";
                Task.Run(() => { var r = Session.Detect(st, null); st.Save(); return r; }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => { BuildRec(); Capturer.RestartBuffer(); })));
            }); re.IsEnabled = !still; re.VerticalAlignment = VerticalAlignment.Center;
            encRow.Children.Add(re);
            st2.Children.Add(Row("Encodeur", encRow));
            recView.Children.Add(Section("Réglages", null, st2));
            Tick();
        }

        UIElement Problem(string what)
        {
            string p;
            if (demo || !Capturer.HotkeyProblems.TryGetValue(what, out p)) return new Border();
            var t = Small(p); t.Foreground = new SolidColorBrush(Amber); return t;
        }

        void Tick()
        {
            if (bufLive != null)
            {
                if (demo) bufLive.Text = dBuffer ? "30 s gardées  ·  Son du PC" : "";
                else if (Capturer.BufferOn)
                {
                    var b = Capturer.Buffer; double k = 0;
                    try { k = b.Buffered; } catch { }
                    var s = CapSettings.Get();
                    bufLive.Text = Math.Min(s.ClipSeconds, (int)k) + " s gardées" + (b.Pc != null ? "  ·  Son du PC" : "") + (b.Mic != null ? "  ·  Micro" : "");
                }
                else bufLive.Text = "";
                bufLive.Visibility = bufLive.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            if (recLive != null && RecOn)
            {
                if (demo) recLive.Text = "04:17  ·  Rust 2026-12-06 21-32-08.mp4";
                else { var r = Capturer.Record; if (r != null) recLive.Text = Clock(r.Elapsed) + "  ·  " + Path.GetFileName(r.Output); }
            }
        }

        string ffStatus;

        UIElement FfmpegCard()
        {
            var sp = new StackPanel();
            sp.Children.Add(Small("Les clips et vidéos utilisent ffmpeg, un outil libre (environ 100 Mo, téléchargé une seule fois depuis GitHub). Colis s'en sert aussi pour réduire les vidéos.", "SubText"));
            var b = Ui.Button("Primary", Ui.IconLabel("\uE896", "Télécharger ffmpeg"), () =>
            {
                ffStatus = "Téléchargement…"; BuildRec();
                Task.Run(() => ColisApp.Video.Install((d, t) => Dispatcher.BeginInvoke(new Action(() => { ffStatus = "Téléchargement… " + (t > 0 ? (d * 100 / t) + " %" : Library.Size(d)); BuildRec(); })), () => false))
                    .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => { ffStatus = t.IsFaulted ? "Échec : " + t.Exception.InnerException.Message : null; BuildRec(); })));
            });
            b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 10, 0, 0); b.IsEnabled = !still && ffStatus == null;
            sp.Children.Add(b);
            if (ffStatus != null) sp.Children.Add(Small(ffStatus));
            return Section("Un outil à installer", null, sp);
        }

        // =============================================================== onglet 2 : mes vidéos

        void BuildLib()
        {
            libView.Children.Clear();
            var s = CapSettings.Get();
            var items = demo ? dItems : Library.List(60);
            var head = new DockPanel { Margin = new Thickness(4, 0, 0, 10) };
            var op = Ui.Button("Ghost", Ui.IconLabel("\uE838", "Ouvrir le dossier"), () => { Directory.CreateDirectory(s.VideoFolder); Library.Open(s.VideoFolder); }); op.IsEnabled = !still;
            DockPanel.SetDock(op, Dock.Right); head.Children.Add(op);
            head.Children.Add(Ui.Text(items.Count == 0 ? "Aucune vidéo pour l'instant" : items.Count + " vidéo" + (items.Count > 1 ? "s" : "") + "  ·  " + Library.Size(items.Sum(x => x.Size)), 13, FontWeights.Normal, "SubText", new Thickness(0, 8, 0, 0)));
            libView.Children.Add(head);
            if (items.Count == 0)
            {
                libView.Children.Add(Small("Les clips (" + Capturer.HotName(s.HotClip, true) + ") et les vidéos de l'écran apparaîtront ici. Elles sont rangées dans " + s.VideoFolder + "."));
                return;
            }
            foreach (var it in items) libView.Children.Add(VideoRow(it));
        }

        UIElement VideoRow(Library.Item it)
        {
            var dp = new DockPanel();
            var thumb = new Border { Width = 160, Height = 90, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 16, 0), ClipToBounds = true,
                Background = new LinearGradientBrush(Modules.C("#1E293B"), Modules.C("#3B1D2E"), 30) };
            var badge = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 1, 6, 2), Margin = new Thickness(6), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
                Background = new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)), Child = new TextBlock { Text = it.Clip ? "CLIP" : "VIDÉO", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Brushes.White } };
            var tg = new Grid(); tg.Children.Add(badge); thumb.Child = tg;
            if (!demo)
            {
                var path = it.Path;
                Task.Run(() => { var b = Library.Thumb(path, 320); if (b != null) b.Freeze(); return b; })
                    .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => { if (t.Result != null) thumb.Background = new ImageBrush(t.Result) { Stretch = Stretch.UniformToFill }; })));
            }
            DockPanel.SetDock(thumb, Dock.Left); dp.Children.Add(thumb);
            var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var play = Ui.Button("Ghost", Ui.IconLabel("\uE768", "Voir"), () => Library.Open(it.Path)); play.Margin = new Thickness(0, 0, 6, 0);
            var dir = Ui.Button("Ghost", Ui.IconLabel("\uE838", ""), () => Library.Reveal(it.Path)); dir.Margin = new Thickness(0, 0, 6, 0); dir.ToolTip = "Montrer dans le dossier";
            var colis = Ui.Button("Ghost", Ui.IconLabel("\uE7C3", "Réduire"), () => SendToColis(it.Path)); colis.Margin = new Thickness(0, 0, 6, 0); colis.ToolTip = "Réduire la vidéo pour Discord avec Colis";
            var del = Ui.Button("Ghost", Ui.IconLabel("\uE74D", ""), () => Delete(it.Path)); del.ToolTip = "Mettre à la corbeille";
            foreach (var b in new[] { play, dir, colis, del }) { b.IsEnabled = !still; acts.Children.Add(b); }
            DockPanel.SetDock(acts, Dock.Right); dp.Children.Add(acts);
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var nm = Ui.Text(Path.GetFileNameWithoutExtension(it.Path), 14, FontWeights.SemiBold, "Text", new Thickness(0)); nm.TextTrimming = TextTrimming.CharacterEllipsis;
            tx.Children.Add(nm);
            var meta = Ui.Text(it.When.ToString("dddd d MMMM à HH:mm", Fr) + "  ·  " + Library.Size(it.Size), 12, FontWeights.Normal, "SubText", new Thickness(0, 3, 0, 0));
            tx.Children.Add(meta);
            if (!demo)
            {
                var path = it.Path;
                Task.Run(() => ColisApp.Video.Probe(path)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!t.IsFaulted && t.Result != null) meta.Text = ColisApp.Video.Clock(t.Result.Duration) + "  ·  " + meta.Text;
                })));
            }
            else meta.Text = (it.Clip ? "0:30" : "12:44") + "  ·  " + meta.Text;
            dp.Children.Add(tx);
            var card = Ui.Card(dp, new Thickness(12, 12, 16, 12)); card.Margin = new Thickness(0, 0, 0, 8);
            return card;
        }

        void SendToColis(string path)
        {
            var colis = Shell.Current.VisibleModules.FirstOrDefault(m => m.Id == "colis");
            if (colis == null) { Shell.Current.Toast("La page Colis est masquée (Réglages)", "\uE7BA"); return; }
            Shell.Current.Navigate("colis");
            colis.ReceiveFiles(new List<string> { path });
        }

        void Delete(string path)
        {
            if (MessageBox.Show(Window.GetWindow(this), "Mettre « " + Path.GetFileName(path) + " » à la corbeille ?", "Capture", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try
            {
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                try { var t = Library.ThumbPath(path); if (File.Exists(t)) File.Delete(t); } catch { }
            }
            catch (Exception ex) { MessageBox.Show(Window.GetWindow(this), "Impossible : " + ex.Message, "Capture"); }
            BuildLib();
        }

        // =============================================================== onglet 3 : pipette et règle

        void BuildPick()
        {
            pickView.Children.Clear();
            var s = CapSettings.Get();
            var sp = new StackPanel();
            var row = new WrapPanel();
            var go = Ui.Button("Primary", Ui.IconLabel("\uEF3C", "Prendre une couleur ou mesurer"), () => Picker.Open(true)); go.IsEnabled = !still; go.Margin = new Thickness(0, 0, 10, 0);
            row.Children.Add(go);
            sp.Children.Add(row);
            sp.Children.Add(Small("L'écran est figé et une loupe suit la souris. Clic : la couleur sous la souris est copiée (code #RRGGBB, prêt à coller). Glisser : mesure la distance et la taille en pixels. Les flèches bougent d'un pixel pour viser juste, Échap ferme.", "SubText"));
            sp.Children.Add(new Border { Height = 8 });
            sp.Children.Add(Row("Raccourci", new HotkeyBox(s.HotPicker, Capturer.DefPicker, Capturer.IdPicker, v => { s.HotPicker = v.Length == 0 ? "off" : v; s.Save(); Capturer.ApplyHotkeys(); BuildPick(); }, !still || demo),
                Small("Depuis n'importe où, sans ouvrir MyDashboard.")));
            pickView.Children.Add(Section("Pipette, loupe et règle", null, sp));

            var cols = demo ? new List<string> { "#E11D48", "#22D3EE", "#0F172A", "#FBBF24", "#34D399", "#7C3AED", "#F8FAFC" } : s.Colors;
            var cs = new StackPanel();
            if (cols.Count == 0) cs.Children.Add(Small("Les couleurs prises apparaîtront ici."));
            foreach (var h in cols)
            {
                var c = Picker.FromHex(h);
                var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                var sw = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(c), Margin = new Thickness(0, 0, 14, 0), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)) };
                DockPanel.SetDock(sw, Dock.Left); dp.Children.Add(sw);
                var copies = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                foreach (var f in new[] { h, "rgb(" + c.R + ", " + c.G + ", " + c.B + ")", Picker.Hsl(c) })
                {
                    var val = f;
                    var b = Ui.Button("Ghost", val, () => { try { Clipboard.SetText(val); Shell.Current.Toast(val + " copié", "\uE8C8"); } catch { } });
                    b.Margin = new Thickness(0, 0, 6, 0); b.IsEnabled = !still; b.ToolTip = "Copier";
                    copies.Children.Add(b);
                }
                dp.Children.Add(copies);
                cs.Children.Add(dp);
            }
            if (cols.Count > 0)
            {
                var clear = Ui.Button("Link", "Effacer la liste", () => { s.Colors.Clear(); s.Save(); BuildPick(); }); clear.HorizontalAlignment = HorizontalAlignment.Left; clear.IsEnabled = !still;
                cs.Children.Add(clear);
            }
            pickView.Children.Add(Section("Couleurs prises", cols.Count > 0 ? "Clique sur un format pour le copier." : null, cs));
        }

        // =============================================================== rendus

        /// <summary>0 = tampon allumé, 1 = mes vidéos, 2 = pipette, 3 = enregistrement en cours, 4 = la pipette elle-même.</summary>
        public void Demo(int i)
        {
            demo = true;
            dBuffer = i == 0 || i == 3; dRecord = i == 3;
            var now = DateTime.Now;
            dItems = new List<Library.Item>
            {
                new Library.Item { Path = @"C:\Users\x\Videos\MyDashboard\Clips\Rust 2026-12-06 21-44-12.mp4", When = now.AddMinutes(-8), Size = 61L << 20, Clip = true },
                new Library.Item { Path = @"C:\Users\x\Videos\MyDashboard\Clips\Rust 2026-12-06 21-12-40.mp4", When = now.AddMinutes(-40), Size = 58L << 20, Clip = true },
                new Library.Item { Path = @"C:\Users\x\Videos\MyDashboard\Valheim 2026-12-05 22-03-51.mp4", When = now.AddDays(-1), Size = 1324L << 20, Clip = false },
            };
            SetTab(i == 1 ? 1 : i == 2 || i == 4 ? 2 : 0);
            if (i == 4)
            {
                pickView.Children.Clear();
                pickView.Children.Add(new Image { Source = Picker.RenderDemo(900, 520), Width = 900, Height = 520, HorizontalAlignment = HorizontalAlignment.Left });
            }
        }
    }
}
