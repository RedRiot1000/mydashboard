using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.RegieApp
{
    /// <summary>Volumes en douceur, alertes, bilan de partie, couleur de la musique, veille et rangement : le branchement des règles de RegieSmart.cs.</summary>
    public partial class RegieBoard
    {
        // ---------------------------------------------------------------- volumes en douceur

        readonly Glider glider = new Glider();
        DispatcherTimer glideTimer;

        /// <summary>Met une appli à ce volume, en glissant si c'est choisi. « now » : tout de suite (une appli qui vient de s'ouvrir).</summary>
        void SetAppVolume(AppRow row, double v, bool now)
        {
            string key = row.Data.Key;
            if (now || !config.SmoothVolumes) { glider.Drop(key); row.Data.Volume = (float)v; row.Data.Muted = false; return; }
            if (row.Data.Muted) { row.Data.Volume = 0; row.Data.Muted = false; }
            glider.Go(key, row.Data.Volume, v, DateTime.Now);
            GlideStart();
        }

        void SetMasterVolume(double v)
        {
            if (!config.SmoothVolumes) { glider.Drop(""); mixer.MasterVolume = (float)v; if (v > 0) mixer.MasterMuted = false; return; }
            if (v > 0 && mixer.MasterMuted) { mixer.MasterVolume = 0; mixer.MasterMuted = false; }
            glider.Go("", mixer.MasterVolume, v, DateTime.Now);
            GlideStart();
        }

        void GlideStart()
        {
            if (glideTimer == null) { glideTimer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(25) }; glideTimer.Tick += (s, e) => GlideTick(DateTime.Now); }
            if (glider.Busy && !glideTimer.IsEnabled) glideTimer.Start();
        }

        void GlideTick(DateTime now)
        {
            foreach (var key in glider.Keys)
            {
                try
                {
                    if (key.Length == 0)
                    {
                        double m = glider.Step(key, mixer.MasterVolume, now);
                        if (m >= 0) { mixer.MasterVolume = (float)m; SyncMaster(); }
                        continue;
                    }
                    AppRow row;
                    if (!apps.TryGetValue(key, out row)) { glider.Drop(key); continue; }
                    double v = glider.Step(key, row.Data.Volume, now);
                    if (v >= 0) { row.Data.Volume = (float)v; SyncApp(row); }
                }
                catch { glider.Drop(key); }
            }
            if (!glider.Busy && glideTimer != null) glideTimer.Stop();
        }

        /// <summary>À la fermeture : chaque volume va tout de suite à son but.</summary>
        void GlideStop()
        {
            if (glider.Busy) GlideTick(DateTime.Now.AddSeconds(5));
            glider.Clear();
            if (glideTimer != null) glideTimer.Stop();
        }

        // ---------------------------------------------------------------- les messages

        /// <summary>Un message bien visible : sur l'écran 2 si la Régie y est, sinon dans les notifications de Windows.</summary>
        void Warn(string title, string text, Brush color)
        {
            LogLine(title, text, 1);
            if (onScreen || still) { Wake(); Glow(color); ToastCard(WarnView(title, text, color), color, 15); return; }
            try { Shell.Current.Notify(title, text, "regie"); } catch { }
        }

        static FrameworkElement WarnView(string title, string text, Brush color, string glyph = "\uE7BA")
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var mark = Ui.Glyph(glyph, 24, color);
            mark.VerticalAlignment = VerticalAlignment.Center; mark.Margin = new Thickness(2, 0, 12, 0);
            g.Children.Add(mark);
            var sp = new StackPanel();
            sp.Children.Add(Ui.Label(title, 15.5, Ui.Text, FontWeights.Bold));
            sp.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12.5, Margin = new Thickness(0, 2, 0, 0) });
            Grid.SetColumn(sp, 1); g.Children.Add(sp);
            return g;
        }

        // ---------------------------------------------------------------- arrivées et départs

        readonly Arrivals arrivals = new Arrivals();

        void VoiceNews(string id, string name, bool came)
        {
            if (still || config.VoiceNews == 0 || string.IsNullOrEmpty(name) || (discord != null && id == discord.SelfId) || !arrivals.Say(id, DateTime.Now)) return;
            LogLine(name, came ? "est dans ton salon" : "a quitté ton salon", 2);
            if (onScreen) Toast(new DiscordNotification { Title = name, Body = came ? "est dans ton salon" : "a quitté ton salon" }, came ? Ui.Green : Ui.Faint, 5);
            else KeySay(name + (came ? " est dans ton salon" : " a quitté ton salon"));
            if (config.VoiceNews == 2) Task.Run(() => { try { Console.Beep(came ? 660 : 880, 90); Console.Beep(came ? 880 : 587, 110); } catch { } });
        }

        // ---------------------------------------------------------------- je parle micro coupé

        readonly MicTalk micTalk = new MicTalk();
        CaptureApp.AudioTap micTap;
        bool micOpening;
        DateTime micRetry = DateTime.MinValue;

        bool MicWanted { get { return started && config.MicAlert && selfMute && !selfDeaf && discord != null && discord.Ready && discord.InVoice; } }

        /// <summary>Le micro n'est ouvert que le temps où il est coupé dans Discord, en vocal. Seul son niveau est lu : aucun son n'est gardé ni envoyé.</summary>
        void WatchMic()
        {
            if (!MicWanted) { MicClose(); return; }
            if (micTap == null)
            {
                if (micOpening || DateTime.Now < micRetry) return;
                micOpening = true;
                Task.Run(() => CaptureApp.AudioTap.Open(false)).ContinueWith(t => Ui_(() =>
                {
                    micOpening = false;
                    if (t.IsFaulted) { var ignored = t.Exception; micRetry = DateTime.Now.AddSeconds(30); return; }
                    if (!MicWanted || micTap != null) { var extra = t.Result; Task.Run(() => extra.Dispose()); return; }
                    micTap = t.Result; micTalk.Reset();
                }));
                return;
            }
            if (micTap.Error != null) { MicClose(); micRetry = DateTime.Now.AddSeconds(30); return; }   // micro débranché
            if (micTalk.Update(micTap.Peak, DateTime.Now)) Warn("Ton micro est coupé", "Tu parles, mais personne ne t'entend.", Ui.Red);
        }

        void MicClose()
        {
            if (micTap == null) return;
            var t = micTap; micTap = null; micTalk.Reset();
            Task.Run(() => { try { t.Dispose(); } catch { } });
        }

        // ---------------------------------------------------------------- partie, températures, batteries

        GameReport gameLog;
        readonly HeatWatch heatCpu = new HeatWatch(), heatGpu = new HeatWatch();
        readonly BatteryWatch lowBattery = new BatteryWatch();
        DateTime heatAsked = DateTime.MinValue, heatChecked = DateTime.MinValue;
        bool heatReady;

        void WatchPc(RustDiagApp.RustDiagPage.LiveGame g)
        {
            var now = DateTime.Now;
            double cpu = -1, gpu = -1;
            if (g != null && (config.HeatCpu > 0 || config.GameReport) && (now - heatAsked).TotalSeconds > 10)
            {
                heatAsked = now;   // le lecteur de capteurs s'endort si personne ne le demande
                bool check = (now - heatChecked).TotalMinutes > 10;   // savoir s'ils sont installés lance un programme de Windows : rarement
                if (check) heatChecked = now;
                Task.Run(() => { try { if (check) heatReady = MonPcApp.Sensors.IsActive(); if (heatReady) MonPcApp.Sensors.Ping(); } catch { } });
            }
            try { var sn = MonPcApp.Sensors.Latest(); if (sn != null) cpu = sn.CpuTemp; } catch { }
            if (g != null && g.Last != null) { if (g.Last.HasGpu) gpu = g.Last.GpuC; }
            else { var idle = IdleProbe.Latest; if (idle != null) gpu = idle.GpuC; }
            if (heatCpu.Update(cpu, config.HeatCpu, now)) Warn("Processeur à " + Math.Round(cpu) + " °C", "Au-dessus de ta limite de " + config.HeatCpu + " °C depuis dix secondes.", Ui.Red);
            if (heatGpu.Update(gpu, config.HeatGpu, now)) Warn("Carte graphique à " + Math.Round(gpu) + " °C", "Au-dessus de ta limite de " + config.HeatGpu + " °C depuis dix secondes.", Ui.Red);

            if (g != null && !string.IsNullOrEmpty(g.Game))
            {
                if (gameLog != null && gameLog.Started != g.Started) ShowReport();
                if (gameLog == null) { gameLog = new GameReport { Game = g.Game, Exe = g.Exe ?? "", Started = g.Started }; GameBegins(g); }
                var s = g.Last;
                gameLog.Add(now, s == null ? DateTime.MinValue : s.Time, s != null && s.HasNet && s.NetLost <= 0 ? s.NetMs : -1, gpu, cpu, g.Lags);
            }
            else if (gameLog != null) ShowReport();
            WatchPlay(g, now);

            try
            {
                var l = BatteriesApp.Store.Latest;
                if (l != null && (now - BatteriesApp.Store.LatestWhen).TotalMinutes < 10)
                    foreach (var r in l.ToList())
                        if (lowBattery.Update(r.Id, r.Percent, r.Charging, r.Off, config.LowBattery)) Warn(r.Name + " : " + r.Percent + " %", "Plus beaucoup de batterie : pense à recharger.", Orange);
            }
            catch { }
        }

        void ShowReport()
        {
            var r = gameLog; gameLog = null;
            if (r == null) return;
            GameEnds();
            CheckRecords(r);
            if (!config.GameReport || !r.Worth) return;
            LogLine("Fin de partie : " + r.Game, string.Join("  ·  ", r.Lines().Select(x => x.Key + " " + x.Value)), 0);
            if (onScreen) { Wake(); ToastCard(ReportView(r), Ui.Accent, 25); }
            else try { Shell.Current.Notify("Fin de partie : " + r.Game, string.Join("  ·  ", r.Lines().Select(x => x.Key + " " + x.Value)), "regie"); } catch { }
        }

        static FrameworkElement ReportView(GameReport r)
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Label("Fin de partie", 11.5, Ui.Dim, FontWeights.SemiBold));
            var name = Ui.Label(r.Game, 16, Ui.Text, FontWeights.SemiBold);
            name.Margin = new Thickness(0, 1, 0, 8); sp.Children.Add(name);
            var row = new WrapPanel();
            foreach (var kv in r.Lines())
            {
                var c = new StackPanel { Margin = new Thickness(0, 0, 18, 6) };
                c.Children.Add(Ui.Label(kv.Key, 17, Ui.Text, FontWeights.Bold));
                c.Children.Add(Ui.Label(kv.Value, 11, Ui.Dim, FontWeights.Normal));
                row.Children.Add(c);
            }
            sp.Children.Add(row);
            return sp;
        }

        // ---------------------------------------------------------------- couleurs de la musique

        ImageSource coverSeen;

        bool coverOfGame;   // la couleur affichée vient du jeu lancé

        void WatchCover()
        {
            if (still || (!config.MusicAccent && !config.GameAccent && Themes.Cover == null)) return;
            Color? want = Themes.Cover, game = GameTint();
            bool ended = game == null && coverOfGame; coverOfGame = game != null;
            if (ended) { want = null; coverSeen = null; }
            if (game != null) { want = game; coverSeen = null; }   // pendant une partie, le jeu passe avant la musique
            else if (!config.MusicAccent) { want = null; coverSeen = null; }
            else
            {
                if (!Seen) return;
                MediaWatch.Want();
                var s = MediaWatch.Pick(MediaWatch.Latest(), "");
                var img = s != null && s.Playing ? MediaWatch.Cover(s) : null;
                if (s == null) { want = null; coverSeen = null; }    // plus de musique : le thème revient ; en pause, la couleur reste
                else if (img != null && !ReferenceEquals(img, coverSeen)) { coverSeen = img; want = CoverColor.Of(img); }
            }
            if (want == Themes.Cover) return;
            Themes.Cover = want;
            ApplyTheme();
        }

        // ---------------------------------------------------------------- mode veille

        [StructLayout(LayoutKind.Sequential)] struct LASTINPUT { public uint Size, Time; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUT i);

        static double IdleSeconds()
        {
            var i = new LASTINPUT { Size = 8 };
            return GetLastInputInfo(ref i) ? unchecked((uint)Environment.TickCount - i.Time) / 1000.0 : 0;
        }

        Border restVeil;
        StackPanel restFace;
        TextBlock restClock, restDate;
        DateTime wokenAt = DateTime.MinValue;

        Border BuildRest()
        {
            restClock = Ui.Label("", 110, Ui.Text, FontWeights.Light); restClock.HorizontalAlignment = HorizontalAlignment.Center;
            restDate = Ui.Label("", 21, Ui.Dim, FontWeights.Normal); restDate.HorizontalAlignment = HorizontalAlignment.Center;
            restFace = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.75 };
            restFace.Children.Add(restClock); restFace.Children.Add(restDate);
            restVeil = new Border { Background = new SolidColorBrush(Color.FromRgb(3, 4, 6)), Child = restFace, Visibility = Visibility.Collapsed };
            restVeil.MouseDown += (s, e) => { e.Handled = true; Wake(); };   // ce clic réveille, il n'appuie sur rien
            Grid.SetRowSpan(restVeil, 3);
            return restVeil;
        }

        void RestFaceNow()
        {
            var now = DateTime.Now;
            restClock.Text = now.ToString("HH:mm");
            string d = now.ToString("dddd d MMMM", CultureInfo.GetCultureInfo("fr-FR"));
            restDate.Text = char.ToUpper(d[0]) + d.Substring(1);
            restFace.Margin = Rest.Drift(now);
        }

        bool Resting { get { return restVeil.Visibility == Visibility.Visible; } }

        void Wake()
        {
            wokenAt = DateTime.Now;   // une alerte réveille aussi l'écran, même sans souris
            restVeil.Visibility = Visibility.Collapsed;
        }

        void WatchRest()
        {
            if (config.RestMinutes <= 0 && !Resting) return;
            double idle = Math.Min(IdleSeconds(), (DateTime.Now - wokenAt).TotalSeconds);
            bool want = Rest.Wants(config.RestMinutes, idle, onScreen, liveGame != null || gameLog != null, mirror.Count > 0, editing || overlay.Visibility == Visibility.Visible);
            if (want) RestFaceNow();
            if (want != Resting) restVeil.Visibility = want ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---------------------------------------------------------------- outils de l'éditeur

        void TidyTools(Panel host)
        {
            if (picked.Count < 2) return;
            host.Children.Add(PanelTitle("Les ranger"));
            var row = new WrapPanel();
            Action<string, string, Func<string[], bool>> add = (name, tip, act) => row.Children.Add(Chip(name, () => TidyRun(act), false, tip));
            add("← À gauche", "Aligner leurs bords gauches", ids => Tidy.Align(layout, ids, 'g'));
            add("À droite →", "Aligner leurs bords droits", ids => Tidy.Align(layout, ids, 'd'));
            add("↑ En haut", "Aligner leurs bords du haut", ids => Tidy.Align(layout, ids, 'h'));
            add("↓ En bas", "Aligner leurs bords du bas", ids => Tidy.Align(layout, ids, 'b'));
            add("Même taille", "Tous à la taille du premier choisi", ids => Tidy.SameSize(layout, ids));
            if (picked.Count > 2) add("Espacer pareil", "Le même vide entre chacun", ids => Tidy.Space(layout, ids, false));
            add("Coller", "Sans vide entre eux", ids => Tidy.Space(layout, ids, true));
            host.Children.Add(row);
        }

        void TidyRun(Func<string[], bool> act)
        {
            string before = Blocks.Text(layout);
            if (!act(picked.ToArray())) { RenderEditBar("Ils se chevaucheraient, ou il n'y a plus la place : rien n'a bougé."); return; }
            if (Blocks.Text(layout) == before) { RenderEditBar("C'est déjà rangé comme ça."); return; }
            SaveLayout(); ApplyLayout(); RenderEditBar(null);
        }

        public void FillBoard()
        {
            int n = Tidy.Fill(layout);
            if (n == 0) { RenderEditBar("Aucun trou à remplir."); return; }
            SaveLayout(); ApplyLayout(); RenderEditBar(null);
            Say(editNote, n + (n > 1 ? " widgets agrandis." : " widget agrandi.") + " « Annuler » revient en arrière.", false);
        }

        public void UniformBoard(int style)
        {
            var ids = WholeBoard().Where(x => !Blocks.Decor(x)).ToArray();
            var places = ids.Select(x => Blocks.Find(layout, x)).Where(x => x != null).ToList();
            string font = Uniform.Common(places, "lkpol"), weight = Uniform.Common(places, "lkgras");
            Color bg, a, a2;
            var cover = Themes.Cover; Themes.Cover = null;   // la couleur du thème, pas celle du morceau du moment
            Themes.Pick(config, out bg, out a, out a2);
            Themes.Cover = cover;
            Restyle(ids, b => Uniform.Put(b, style, font, weight, Look.Code(a)));
            RenderEditBar(null);
            Say(editNote, "Style « " + Uniform.Names[style] + " » mis partout. « Annuler » revient en arrière.", false);
        }

        void UniformTools(StackPanel sp)
        {
            sp.Children.Add(PanelTitle("Même style partout"));
            var row = new WrapPanel();
            for (int i = 0; i < Uniform.Names.Length; i++) { int n = i; row.Children.Add(Chip(Uniform.Names[i], () => UniformBoard(n), false, Uniform.Tips[i])); }
            sp.Children.Add(row);
            sp.Children.Add(new TextBlock { Text = "Mêmes coins, cadres et police. Tes couleurs de fond (Spotify, Discord…) restent.", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Faint, FontSize = 11.5, Margin = new Thickness(0, 0, 0, 8) });
        }

        // ---------------------------------------------------------------- réglages

        static void Explain(StackPanel p, string text) { p.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Faint, FontSize = 11.5, Margin = new Thickness(0, 3, 0, 10) }); }

        static Func<int> Levels(StackPanel p, string label, int[] values, string unit, int now)
        {
            p.Children.Add(Ui.Label(label, 12.5, Ui.Dim, FontWeights.Normal));
            var all = values.Contains(now) ? values : values.Concat(new[] { now }).OrderBy(x => x).ToArray();
            var pick = Choice(p, all.Select(v => v == 0 ? "Non" : v + unit).ToArray(), Array.IndexOf(all, now));
            return () => all[pick()];
        }

        Action BuildAlertSettings(StackPanel p)
        {
            var t1 = Ui.SectionTitle("SON ET VOCAL"); t1.Margin = new Thickness(0, 0, 0, 4); p.Children.Add(t1);
            var smooth = Toggle(p, "Les boutons de volumes changent le son en douceur", config.SmoothVolumes);
            p.Children.Add(new Border { Height = 10 });
            p.Children.Add(Ui.Label("Quand quelqu'un arrive dans mon salon ou le quitte", 12.5, Ui.Dim, FontWeights.Normal));
            var news = Choice(p, new[] { "Ne rien dire", "Message", "Message et petit son" }, config.VoiceNews);
            var mic = Toggle(p, "Me prévenir si je parle micro coupé", config.MicAlert);
            Explain(p, "Seul le niveau du micro est lu, pendant qu'il est coupé dans Discord : rien n'est enregistré ni envoyé. Windows affiche alors son icône de micro. C'est le micro par défaut de Windows qui est écouté.");
            p.Children.Add(Ui.Label("Clic droit sur quelqu'un du vocal : le baisser pendant", 12.5, Ui.Dim, FontWeights.Normal));
            int[] hushTimes = { 2, 5, 10, 30 };
            var hush = Choice(p, hushTimes.Select(x => x + " min").ToArray(), Math.Max(0, Array.IndexOf(hushTimes, config.HushMinutes)));
            var wheel = Toggle(p, "La molette change le volume au-dessus d'un bouton", config.WheelButtons);
            p.Children.Add(new Border { Height = 10 });
            var t2 = Ui.SectionTitle("ALERTES DU PC"); t2.Margin = new Thickness(0, 6, 0, 4); p.Children.Add(t2);
            var hc = Levels(p, "Alerte si le processeur atteint", new[] { 0, 80, 85, 90, 95 }, " °C", config.HeatCpu);
            var hg = Levels(p, "Alerte si la carte graphique atteint", new[] { 0, 75, 80, 85, 90 }, " °C", config.HeatGpu);
            var lb = Levels(p, "Alerte si le casque ou la manette passe sous", new[] { 0, 10, 20, 30 }, " %", config.LowBattery);
            var glow = Toggle(p, "Faire briller les bords de l'écran 2 pour une alerte", config.EdgeGlow);
            Explain(p, "Le processeur demande les capteurs de « Mon PC », et les batteries viennent de « Batteries ». Ces alertes marchent tant que la Régie est démarrée.");
            return () =>
            {
                config.SmoothVolumes = smooth(); config.VoiceNews = news(); config.MicAlert = mic();
                config.HeatCpu = hc(); config.HeatGpu = hg(); config.LowBattery = lb(); config.HushMinutes = hushTimes[hush()]; config.WheelButtons = wheel(); config.EdgeGlow = glow();
                if (!config.MicAlert) MicClose();
            };
        }

        Func<int> BuildRestSettings(StackPanel p)
        {
            var t = Ui.SectionTitle("MODE VEILLE"); t.Margin = new Thickness(0, 18, 0, 4); p.Children.Add(t);
            var get = Levels(p, "Sans souris ni clavier, n'afficher que l'heure après", new[] { 0, 5, 10, 20, 30 }, " min", config.RestMinutes);
            Explain(p, "Sur l'écran 2 seulement. Jamais pendant une partie suivie ni quand un stream est affiché. Un mouvement de souris ou une alerte réveille l'écran.");
            return get;
        }

        // ---------------------------------------------------------------- rendus de vérification

        public void DemoSmart(int i)
        {
            if (i >= 50) { DemoPlus(i); return; }
            if (i >= 43) DemoLife(i);
            if (i == 38) { RestFaceNow(); restVeil.Visibility = Visibility.Visible; }
            if (i == 39) OpenSettingsTab("Son et alertes");
            if (i == 40)
            {
                toasts.Children.Clear();
                Warn("Carte graphique à 91 °C", "Au-dessus de ta limite de 85 °C depuis dix secondes.", Ui.Red);
                Warn("Casque : 18 %", "Plus beaucoup de batterie : pense à recharger.", Orange);
                var t = DateTime.Now;
                var r = new GameReport { Game = "Rust", Started = t.AddMinutes(-104) };
                r.Add(t, t, 31, 74, 68, 2);
                ToastCard(ReportView(r), Ui.Accent, 25);
            }
            if (i == 41) { if (!editing) ToggleEdit(); foreach (var b in Blocks.Placed(layout).Take(3)) picked.Add(b.Id); panelTab = 0; RenderEditBar(null); }
            if (i == 42)
                ShowWidgetOptions(new BlockPlace { Id = Widgets.Act + "#h", W = 3, H = 3, Opt = new Dictionary<string, string> { { "a", Mix.Id }, { "p", Mix.LowMusic }, { Auto.Key, "heure" }, { Auto.Hour, "23:00" }, { Auto.Days, "12345" } } });
            if (i == 42) foreach (var sv in overlay.Children.OfType<Border>().Select(x => x.Child).OfType<ScrollViewer>()) sv.ScrollToVerticalOffset(330);
        }
    }
}
