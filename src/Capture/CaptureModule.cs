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
        public override void OnHidden() { if (page != null) page.PausePreview(); }
        public override void SelectTab(int i) { var v = View; page.Demo(i); }

        /// <summary>Ouvre Capture › Images (depuis Colis ou la vignette d'une capture). Faux si la page Capture est masquée.</summary>
        public static bool OpenImages()
        {
            var m = Shell.Current != null ? Shell.Current.VisibleModules.OfType<CaptureModule>().FirstOrDefault() : null;
            if (m == null) return false;
            Shell.Current.BringToFront();
            Shell.Current.Navigate("capture");
            var v = m.View;
            m.page.ShowTab(3);
            return true;
        }
        public override bool Busy { get { return Capturer.Recording; } }
        public override string BusyText { get { return "Un enregistrement de l'écran est en cours : fermer MyDashboard l'arrête (la vidéo est gardée)."; } }
        public override void Cancel() { if (Capturer.Recording) Capturer.Record.Stop(); }

        public override HomeStatus GetHomeStatus()
        {
            if (Capturer.Recording) return new HomeStatus("Enregistrement en cours · " + CapturePage.Clock(Capturer.Record.Elapsed), HomeStatus.Tone.Live);
            var s = CapSettings.Get();
            var bd = BufferHealth.Today;
            if (BufferHealth.Worth(bd)) return new HomeStatus("Le tampon de clips a décroché " + BufferHealth.Count(bd) + " fois aujourd'hui", HomeStatus.Tone.Warn);
            if (Capturer.BufferOn) return new HomeStatus("Clips prêts · " + Capturer.HotName(s.HotClip, true) + " garde " + CapturePage.Last(s.ClipSeconds), HomeStatus.Tone.Good);
            return null;
        }
    }

    public partial class CapturePage : Grid
    {
        public static readonly Color[] Palette = { Modules.C("#DC2626"), Modules.C("#EF4444"), Modules.C("#F87171") };
        static readonly Color Green = Modules.C("#34D399"), Red = Modules.C("#F87171"), Amber = Modules.C("#FBBF24");
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        readonly bool still;
        readonly StackPanel recView = new StackPanel(), libView = new StackPanel(), pickView = new StackPanel(), shotView = new StackPanel();
        readonly RadioButton[] tabs = new RadioButton[4];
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
            // ordre affiché : clips, mes vidéos, images, pipette (numéros internes : 0, 1, 3, 2)
            var names = new[] { new[] { "", "Clips et vidéo" }, new[] { "", "Mes vidéos" }, new[] { "", "Pipette et règle" }, new[] { "", "Images" } };
            for (int i = 0; i < 4; i++)
            {
                tabs[i] = Seg(names[i][0], names[i][1], i == 0);
                int k = i; tabs[i].Checked += (s, e) => SetTab(k);
            }
            foreach (var i in new[] { 0, 1, 3, 2 }) tp.Children.Add(tabs[i]);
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
            foreach (var v in new[] { recView, libView, pickView, shotView }) { v.Margin = new Thickness(0, 0, 10, 18); host.Children.Add(v); }
            outer.Children.Add(new ScrollViewer { Content = host, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            if (!still)
            {
                Capturer.Changed += () => { if (tab == 0) BuildRec(); if (tab == 1) BuildLib(); };
                GameWatch.Changed += () => { if (tab == 0 && IsVisible) BuildRec(); };
                Picker.Picked += h => { if (tab == 2) BuildPick(); };
                ScreenText.Changed += () => { if (tab == 3) BuildShots(); };
                ColisApp.Capture.Taken += p => Dispatcher.BeginInvoke(new Action(() => { if (tab == 3) BuildShots(); }));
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
            if (t != 1) StopPlayer();
            recView.Visibility = t == 0 ? Visibility.Visible : Visibility.Collapsed;
            libView.Visibility = t == 1 ? Visibility.Visible : Visibility.Collapsed;
            pickView.Visibility = t == 2 ? Visibility.Visible : Visibility.Collapsed;
            shotView.Visibility = t == 3 ? Visibility.Visible : Visibility.Collapsed;
            if (tabs[t].IsChecked != true) tabs[t].IsChecked = true;
            Refresh();
        }

        public void ShowTab(int t) { SetTab(t); }

        public void Refresh()
        {
            if (tab == 0) BuildRec(); else if (tab == 1) BuildLib(); else if (tab == 3) BuildShots(); else BuildPick();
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
            if (!demo)
            {
                var bh = BufferHealth.Message(BufferHealth.Today);
                if (bh != null)
                {
                    var hw = Small("Attention : " + bh);
                    hw.Foreground = new SolidColorBrush(Amber); hw.Margin = new Thickness(4, 0, 0, 10);
                    recView.Children.Add(hw);
                }
            }
            if (!demo && (Capturer.BufferOn || s.BufferOn || s.AutoGame))
            {
                var rv = Rivals.Message(Rivals.Running());
                if (rv != null)
                {
                    var w = Small("Attention : " + rv);
                    w.Foreground = new SolidColorBrush(Amber); w.Margin = new Thickness(4, 0, 0, 10);
                    recView.Children.Add(w);
                }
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
            cl.Children.Add(new Border { Height = 1, Margin = new Thickness(0, 12, 0, 10), Background = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)) });
            cl.Children.Add(GamesBlock(s));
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
            recView.Children.Add(Section("Ce qui est filmé", "Pour les clips comme pour les vidéos. Un changement relance le tampon de clips.", SourceBlock(s, changed)));
            // au-delà de 60 : seulement jusqu'à la fréquence de l'écran filmé
            int hz = demo ? 200 : Screens.Refresh(Screens.Resolve(s).Output);
            var fpsList = new List<string[]> { new[] { "30", "30" }, new[] { "60", "60" } };
            foreach (var f in new[] { 75, 90, 100, 120, 144, 165, 200, 240 }) if (f <= hz + 1 || f == s.Fps) fpsList.Add(new[] { f.ToString(), f.ToString() });
            var fpsEls = new List<UIElement> { Chips("cap-fps", fpsList.ToArray(), s.Fps.ToString(), v => { s.Fps = int.Parse(v); changed(); BuildRec(); }) };
            if (s.Fps > 60)
                fpsEls.Add(Small("Plus fluide mais plus lourd : environ " + Math.Round(s.Fps / 60.0, 1).ToString(Fr) + " fois la place de 60 i/s, et la carte graphique travaille plus. Discord et beaucoup de lecteurs affichent au plus 60 i/s."
                    + (s.Encoder == "libx264" ? " Ton encodeur est le processeur : au-delà de 60 i/s, le jeu risque de ralentir." : "")));
            else if (hz <= 61)
                fpsEls.Add(Small("Ton écran est à " + hz + " Hz : filmer plus vite ne ferait que doubler les images."));
            st2.Children.Add(Row("Images par seconde", fpsEls.ToArray()));
            st2.Children.Add(Row("Qualité", Chips("cap-q", new[] { new[] { "0", "Normale (fichiers légers)" }, new[] { "1", "Haute" }, new[] { "2", "Très haute" } }, s.Quality.ToString(), v => { s.Quality = int.Parse(v); changed(); })));
            var pcName = demo ? "Casque (Arctis Nova 3P Wireless)" : AudioTap.DefaultName(true);
            var micName = demo ? "Microphone sur casque (Arctis Nova 3P Wireless)" : AudioTap.DefaultName(false);
            var t1 = Ui.Toggle("Son du PC" + (pcName != null ? "  ·  " + pcName : ""), s.PcSound, v => { s.PcSound = v; changed(); });
            var t2 = Ui.Toggle("Micro" + (micName != null ? "  ·  " + micName : "  ·  aucun micro trouvé"), s.Mic, v => { s.Mic = v; changed(); }); t2.Margin = new Thickness(0, 6, 0, 0);
            var sound = new List<UIElement> { t1, t2 };
            if (s.Mic)
            {
                var mm = Chips("cap-mic", new[] { new[] { "always", "Toujours ouvert" }, new[] { "ptt", "Appuyer pour parler" } }, s.MicMode, v => { s.MicMode = v; changed(); BuildRec(); });
                mm.Margin = new Thickness(36, 6, 0, 0);
                sound.Add(mm);
                if (s.MicMode == "ptt")
                {
                    var ptt = new HotkeyBox(s.PttKey, "", 0, v => { s.PttKey = v; s.Save(); BuildRec(); }, !still || demo, true) { AllowSingle = true };
                    ptt.Margin = new Thickness(36, 2, 0, 0);
                    sound.Add(ptt);
                    sound.Add(Indent(Small("Le micro n'est enregistré que pendant que tu tiens cette touche (une touche seule ou un bouton latéral de la souris, comme dans Discord).")));
                }
            }
            var t3 = Ui.Toggle("Pistes séparées", s.SplitTracks, v => { s.SplitTracks = v; changed(); BuildRec(); }); t3.Margin = new Thickness(0, 10, 0, 0);
            sound.Add(t3);
            sound.Add(Small("La vidéo garde le mélange en première piste (lu partout), plus une piste par source : tu peux baisser le micro ou couper Discord au montage."));
            if (s.SplitTracks && s.PcSound)
            {
                bool dOn = demo || AudioPlan.DiscordRunning;
                var t4 = Ui.Toggle("Discord sur sa propre piste" + (dOn ? "" : "  ·  Discord n'est pas lancé"), s.DiscordTrack, v => { s.DiscordTrack = v; changed(); BuildRec(); }); t4.Margin = new Thickness(36, 6, 0, 0);
                sound.Add(t4);
                sound.Add(Indent(Small("Les voix de Discord vont à part, le son du jeu n'en contient plus. Windows 11 ou Windows 10 récent.")));
            }
            st2.Children.Add(Row("Son", sound.ToArray()));
            var lenEls = new List<UIElement> { Chips("cap-len", new[] { new[] { "15", "15 s" }, new[] { "30", "30 s" }, new[] { "60", "1 min" }, new[] { "120", "2 min" }, new[] { "300", "5 min" },
                new[] { "600", "10 min" }, new[] { "900", "15 min" }, new[] { "1200", "20 min" }, new[] { "1800", "30 min" } }, s.ClipSeconds.ToString(), v => { s.ClipSeconds = int.Parse(v); changed(); BuildRec(); }) };
            if (s.ClipSeconds > 300)
            {
                // place prise par le tampon : une estimation (le débit réel dépend de ce qui bouge à l'écran)
                var tg = demo ? new Target { OutH = 0 } : Screens.Resolve(s);
                double px = tg.OutH > 0 ? (double)tg.OutW * tg.OutH : tg.W > 0 ? (double)tg.W * tg.H : 2560.0 * 1440;
                double mbps = new[] { 12.0, 25.0, 45.0 }[Math.Max(0, Math.Min(2, s.Quality))] * px / (1920.0 * 1080) * Math.Pow(s.Fps / 60.0, 0.8);
                long need = (long)(mbps / 8 * 1e6 * (s.ClipSeconds + 4));
                long free = -1;
                try { free = new DriveInfo(Path.GetPathRoot(s.BufferDir)).AvailableFreeSpace; } catch { }
                lenEls.Add(Small("Le tampon garde tout ce temps sur le disque " + Path.GetPathRoot(s.BufferDir).TrimEnd('\\') + " : compte jusqu'à " + Library.Size(need) + " pendant qu'il tourne"
                    + (free >= 0 ? " (" + Library.Size(free) + " libres)" : "") + ", et chaque clip pèse autant.", free >= 0 && free < need * 2 ? "SubText" : "FaintText"));
            }
            st2.Children.Add(Row("Durée des clips", lenEls.ToArray()));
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
            // où le tampon écrit en continu
            var bufRow = new WrapPanel();
            string bufRoot = Path.GetPathRoot(s.BufferDir).TrimEnd('\\');
            bool onSystem = string.Equals(bufRoot, Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            var bl = Ui.Text(string.IsNullOrEmpty(s.BufferFolder) ? "Disque " + bufRoot + (onSystem ? " (celui de Windows)" : "") : s.BufferFolder + (onSystem ? " (disque de Windows)" : ""),
                12.5, FontWeights.Normal, "Text", new Thickness(0, 7, 10, 0)); bl.TextTrimming = TextTrimming.CharacterEllipsis; bl.MaxWidth = 420;
            bufRow.Children.Add(bl);
            var bch = Ui.Button("Ghost", "Changer", () =>
            {
                var p = FolderPicker.Pick(Window.GetWindow(this), "Dossier du tampon de clips", string.IsNullOrEmpty(s.BufferFolder) ? s.VideoFolder : s.BufferFolder);
                if (p == null) return;
                s.BufferFolder = p; changed(); BuildRec();
            }); bch.Margin = new Thickness(0, 0, 6, 0); bch.IsEnabled = !still;
            bufRow.Children.Add(bch);
            if (!string.IsNullOrEmpty(s.BufferFolder))
            {
                var bdf = Ui.Button("Ghost", "Par défaut", () => { s.BufferFolder = ""; changed(); BuildRec(); }); bdf.IsEnabled = !still;
                bufRow.Children.Add(bdf);
            }
            st2.Children.Add(Row("Disque du tampon", bufRow, Small(s.BufferFolderLost
                ? "Ce dossier est introuvable (disque débranché ?) : en attendant, le tampon écrit à son emplacement habituel."
                : "Le tampon écrit sur ce disque tant qu'il est allumé, un fichier toutes les " + s.Block + " secondes. Si le PC se fige par moments, choisis un autre disque que celui de Windows. Rien n'est gardé : le dossier « MyDashboard tampon » est vidé à l'arrêt.",
                s.BufferFolderLost ? "SubText" : "FaintText")));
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

        static UIElement Indent(FrameworkElement e) { e.Margin = new Thickness(36, e.Margin.Top, 0, 0); return e; }

        // ---- jeux

        UIElement GamesBlock(CapSettings s)
        {
            var sp = new StackPanel();
            var t = Ui.Toggle("Allumer tout seul pendant mes parties", s.AutoGame, v => { s.AutoGame = v; s.Save(); BuildRec(); });
            t.IsEnabled = !still || demo;
            sp.Children.Add(t);
            string now = demo ? "Rust" : GameWatch.CurrentName;
            sp.Children.Add(Small(s.AutoGame
                ? (now != null ? "En jeu : " + now + (BufOn ? ", les clips tournent." : ".") : "Aucun jeu en cours.") + " Le tampon s'allume au lancement d'un jeu et s'éteint 15 secondes après l'avoir quitté, avec un petit bandeau en haut de l'écran."
                : "Les jeux Steam, Epic, Riot, Xbox, GOG, Ubisoft, EA, Rockstar et Battle.net sont reconnus tout seuls.", "SubText"));
            var w = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (var g in s.GameExtra.ToList())
            {
                var name = g;
                var chip = Ui.Button("Ghost", Ui.IconLabel("\uE711", name), () => { s.GameExtra.Remove(name); s.Save(); BuildRec(); });
                chip.ToolTip = "Ne plus le compter comme un jeu"; chip.Margin = new Thickness(0, 0, 6, 6); chip.IsEnabled = !still;
                w.Children.Add(chip);
            }
            foreach (var g in s.GameSkip.ToList())
            {
                var name = g;
                var chip = Ui.Button("Ghost", Ui.IconLabel("\uE7BA", "ignoré : " + name), () => { s.GameSkip.Remove(name); s.Save(); BuildRec(); });
                chip.ToolTip = "Le reconnaître de nouveau"; chip.Margin = new Thickness(0, 0, 6, 6); chip.IsEnabled = !still;
                w.Children.Add(chip);
            }
            var add = Ui.Button("Link", Ui.IconLabel("\uE710", "Ajouter un jeu ouvert"), null);
            add.IsEnabled = !still; add.Margin = new Thickness(0, 0, 12, 6);
            add.Click += (o, e) => ProgramMenu(add, exe => { if (!s.GameExtra.Contains(exe)) s.GameExtra.Add(exe); s.GameSkip.Remove(exe); s.Save(); BuildRec(); });
            w.Children.Add(add);
            if (!demo && GameWatch.Current != null)
            {
                var cur = GameWatch.Current;
                var skip = Ui.Button("Link", Ui.IconLabel("\uE7BA", "Ce n'est pas un jeu : " + (GameWatch.CurrentName ?? cur)), () => { if (!s.GameSkip.Contains(cur)) s.GameSkip.Add(cur); s.GameExtra.Remove(cur); s.Save(); BuildRec(); });
                skip.Margin = new Thickness(0, 0, 0, 6);
                w.Children.Add(skip);
            }
            sp.Children.Add(w);
            return sp;
        }

        /// <summary>Menu des programmes qui ont une fenêtre ouverte.</summary>
        void ProgramMenu(FrameworkElement anchor, Action<string> pick)
        {
            var menu = new ContextMenu { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            var wins = Screens.Windows().GroupBy(x => x.Exe, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderBy(x => x.Exe).ToList();
            if (wins.Count == 0) menu.Items.Add(new MenuItem { Header = "Aucune fenêtre ouverte", IsEnabled = false });
            foreach (var x in wins)
            {
                var exe = x.Exe;
                var mi = new MenuItem { Header = Screens.Pretty(exe) + (Screens.Pretty(exe) != exe ? "  (" + exe + ")" : "") };
                mi.Click += (o, e) => pick(exe);
                menu.Items.Add(mi);
            }
            menu.IsOpen = true;
        }

        // ---- ce qu'on filme

        UIElement SourceBlock(CapSettings s, Action changed)
        {
            var sp = new StackPanel();
            sp.Children.Add(Row("Source", Chips("cap-src", new[] { new[] { "screen", "Écran entier" }, new[] { "window", "Une fenêtre" }, new[] { "region", "Une zone" } }, s.Source, v => { s.Source = v; changed(); BuildRec(); })));
            var outs = demo ? new List<Output> { new Output { Index = 0, Bounds = new System.Drawing.Rectangle(0, 0, 2560, 1440), Primary = true }, new Output { Index = 1, Bounds = new System.Drawing.Rectangle(2560, 0, 1920, 1080) } } : Screens.List();
            if (s.Source == "screen" && outs.Count > 1)
            {
                var ch = outs.Select((o, i) => new[] { o.Index.ToString(), o.Label(i + 1) }).ToArray();
                sp.Children.Add(Row("Écran", Chips("cap-scr", ch, s.Screen.ToString(), v => { s.Screen = int.Parse(v); changed(); BuildRec(); })));
            }
            if (s.Source == "window")
            {
                var w = new WrapPanel();
                var name = demo ? "Rust" : string.IsNullOrEmpty(s.WindowExe) ? null : Screens.Pretty(s.WindowExe);
                w.Children.Add(Ui.Text(name != null ? name + (demo ? "" : "  (" + s.WindowExe + ")") : "aucune fenêtre choisie", 12.5, FontWeights.Normal, name != null ? "Text" : "FaintText", new Thickness(0, 7, 12, 0)));
                var pickB = Ui.Button("Ghost", Ui.IconLabel("\uE8A7", "Choisir dans la liste"), null); pickB.IsEnabled = !still; pickB.Margin = new Thickness(0, 0, 6, 0);
                pickB.Click += (o, e) => ProgramMenu(pickB, exe => { s.WindowExe = exe; changed(); BuildRec(); });
                var aim = Ui.Button("Ghost", Ui.IconLabel("\uE7C9", "Viser à l'écran"), () => PickArea(true, s, changed)); aim.IsEnabled = !still;
                w.Children.Add(pickB); w.Children.Add(aim);
                sp.Children.Add(Row("Fenêtre", w, Small("Seule la fenêtre de ce programme est filmée, à l'endroit où elle est au lancement (si elle bouge ensuite, le cadre reste). Introuvable : tout l'écran.")));
            }
            if (s.Source == "region")
            {
                var w = new WrapPanel();
                var has = s.Region != null && s.Region.Length == 4;
                w.Children.Add(Ui.Text(demo ? "1280×720 à 640, 360" : has ? s.Region[2] + "×" + s.Region[3] + " à " + s.Region[0] + ", " + s.Region[1] : "aucune zone tracée", 12.5, FontWeights.Normal, has || demo ? "Text" : "FaintText", new Thickness(0, 7, 12, 0)));
                var draw = Ui.Button("Ghost", Ui.IconLabel("\uE7A8", has ? "Retracer" : "Tracer la zone"), () => PickArea(false, s, changed)); draw.IsEnabled = !still;
                w.Children.Add(draw);
                sp.Children.Add(Row("Zone", w, Small("Glisse pour tracer un rectangle (ou clique une fenêtre pour prendre son cadre). Échap annule.")));
            }
            var res = new List<UIElement> { Chips("cap-res", new[] { new[] { "0", "Comme la source" }, new[] { "1440", "1440p" }, new[] { "1080", "1080p" }, new[] { "720", "720p" } }, s.Scale.ToString(), v => { s.Scale = int.Parse(v); changed(); BuildRec(); }) };
            if (s.Scale > 0) res.Add(Small("Réduire passe par le processeur : un peu plus lourd en jeu, mais des fichiers bien plus légers. Rien n'est agrandi si la source est plus petite."));
            sp.Children.Add(Row("Taille", res.ToArray()));
            if (!demo)
            {
                Target tg = null;
                try { tg = Screens.Resolve(s); } catch { }
                if (tg != null) sp.Children.Add(Row("Résultat", Small((tg.W > 0 ? tg.W + "×" + tg.H : "écran " + (outs.FindIndex(o => o.Index == tg.Output) + 1) + " entier") + (tg.OutH > 0 ? ", enregistré en " + tg.OutW + "×" + tg.OutH : "") + (tg.Note != null ? "  ·  " + tg.Note : ""), "SubText")));
            }
            return sp;
        }

        /// <summary>Range MyDashboard, fige l'écran, et laisse tracer une zone ou viser une fenêtre.</summary>
        void PickArea(bool window, CapSettings s, Action changed)
        {
            var shell = Shell.Current;
            var was = shell.WindowState;
            shell.WindowState = WindowState.Minimized;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            t.Tick += (o, e) =>
            {
                t.Stop();
                ColisApp.Frozen fr = null;
                Action back = () => { shell.WindowState = was == WindowState.Minimized ? WindowState.Normal : was; shell.Activate(); BuildRec(); };
                try
                {
                    fr = ColisApp.Capture.Grab();
                    var vx = fr.Virtual.X; var vy = fr.Virtual.Y;
                    new ColisApp.CaptureOverlay(fr, r =>
                    {
                        fr.Dispose();
                        if (r != null)
                        {
                            var rc = r.Value;
                            int ax = rc.X + vx, ay = rc.Y + vy;
                            if (window)
                            {
                                var exe = Screens.ExeAt(ax + rc.Width / 2, ay + rc.Height / 2);
                                if (exe != null) { s.WindowExe = exe; s.Source = "window"; changed(); }
                                else shell.Toast("Pas de fenêtre de programme à cet endroit", "\uE7BA");
                            }
                            else { s.Region = new[] { ax, ay, rc.Width, rc.Height }; s.Source = "region"; changed(); }
                        }
                        back();
                    }).Show();
                }
                catch (Exception ex) { if (fr != null) fr.Dispose(); back(); MessageBox.Show("Impossible de figer l'écran :\n\n" + ex.Message, "Capture"); }
            };
            t.Start();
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

        // onglet 2 : mes vidéos → CaptureLib.cs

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

        /// <summary>0 = tampon allumé, 1 = mes vidéos, 2 = pipette, 3 = enregistrement en cours, 4 = la pipette elle-même, 5 = montage, 6 = images.</summary>
        public void Demo(int i)
        {
            demo = true;
            dBuffer = i == 0 || i == 3; dRecord = i == 3;
            var now = DateTime.Now;
            dItems = new List<Library.Item>
            {
                new Library.Item { Path = @"C:\Users\x\Videos\MyDashboard\Clips\Rust 2026-12-06 21-44-12.mp4", When = now.AddMinutes(-8), Size = 61L << 20, Clip = true, Game = "Rust", Fav = true, Duration = 30 },
                new Library.Item { Path = @"C:\Users\x\Videos\MyDashboard\Clips\Rust 2026-12-06 21-12-40.mp4", When = now.AddMinutes(-40), Size = 58L << 20, Clip = true, Game = "Rust", Duration = 30 },
                new Library.Item { Path = @"C:\Users\x\Videos\MyDashboard\Clips\Le raid de la base nord.mp4", When = now.AddHours(-20), Size = 118L << 20, Clip = true, Game = "Rust", Duration = 60 },
                new Library.Item { Path = @"C:\Users\x\Videos\MyDashboard\Valheim 2026-12-05 22-03-51.mp4", When = now.AddDays(-1), Size = 1324L << 20, Clip = false, Game = "Valheim", Duration = 764 },
            };
            if (i == 5)
            {
                DemoTimeline(dItems[0].Path, dItems[2].Path);
                editing = true; editRoot = null;
                workText = "Prêt : Rust 2026-12-06 21-44-12 (montage).mp4  ·  74 Mo"; donePath = dItems[0].Path;
            }
            SetTab(i == 1 || i == 5 ? 1 : i == 2 || i == 4 ? 2 : i == 6 ? 3 : 0);
            if (i == 4)
            {
                pickView.Children.Clear();
                pickView.Children.Add(new Image { Source = Picker.RenderDemo(900, 520), Width = 900, Height = 520, HorizontalAlignment = HorizontalAlignment.Left });
            }
        }
    }
}
