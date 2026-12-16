using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MyDashboard.RegieApp
{
    /// <summary>
    /// Suite des blocs de la Régie : colonnes à tirer, dispositions « au repos » et « en jeu », musique, messages gardés,
    /// serveurs (démarrer, message, sauvegarde), minuteurs nommés, raccourcis clavier.
    /// </summary>
    public partial class RegieBoard
    {
        /// <summary>Un champ de texte va être utilisé : la fenêtre de l'écran 2 doit accepter le clavier.</summary>
        public event Action KeyboardWanted;
        void WantKeyboard() { var h = KeyboardWanted; if (h != null) h(); }

        static TextBox SmallBox(double width, string tip)
        {
            return new TextBox
            {
                Width = width, Background = Ui.Bg, Foreground = Ui.Text, BorderBrush = Ui.PanelLine, CaretBrush = Ui.Text, FontSize = 12.5,
                Padding = new Thickness(7, 4, 7, 4), Margin = new Thickness(0, 0, 6, 6), VerticalContentAlignment = VerticalAlignment.Center, ToolTip = tip
            };
        }

        /// <summary>Un champ posé sur une carte à l'encre choisie (papier clair…) : même encre, fond à peine marqué.</summary>
        static void OnCard(TextBox box, BlockPlace b)
        {
            Color c;
            if (!Look.TextColor(b, out c)) return;
            box.Foreground = box.CaretBrush = new SolidColorBrush(c);
            box.Background = new SolidColorBrush(Color.FromArgb(0x14, c.R, c.G, c.B)); box.BorderBrush = new SolidColorBrush(Color.FromArgb(0x24, c.R, c.G, c.B));
        }

        /// <summary>Champ avec un texte d'aide gris tant qu'il est vide.</summary>
        static Grid Hinted(TextBox box, string hint)
        {
            var g = new Grid { Margin = box.Margin };
            box.Margin = new Thickness(0);
            var t = new TextBlock { Text = hint, Foreground = Ui.Faint, FontSize = 12, Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            box.TextChanged += (s, e) => t.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            g.Children.Add(box); g.Children.Add(t);
            return g;
        }

        // ===================== Musique =====================

        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        const byte VkNext = 0xB0, VkPrev = 0xB1, VkPlay = 0xB3;

        static void MediaKey(byte vk)
        {
            keybd_event(vk, 0, 0, UIntPtr.Zero);
            keybd_event(vk, 0, 2, UIntPtr.Zero);
        }

        TextBlock musicTitle;

        UIElement BuildMusicPanel()
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.SectionTitle("MUSIQUE"));
            musicTitle = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 10), MaxHeight = 36, TextTrimming = TextTrimming.CharacterEllipsis };
            sp.Children.Add(Part("musique.titre", musicTitle));
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(MusicButton("", "Titre précédent", VkPrev));
            row.Children.Add(MusicButton("", "Lecture / pause", VkPlay));
            row.Children.Add(MusicButton("", "Titre suivant", VkNext));
            sp.Children.Add(Part("musique.boutons", row));
            ShowMusic(null, false);
            return Ui.Card(sp);
        }

        Border MusicButton(string glyph, string tip, byte vk)
        {
            var b = Ui.Button(Ui.Glyph(glyph, 15, Ui.Text), () => { if (!still) { try { MediaKey(vk); } catch { } } }, Ui.Hover, Ui.Track, 9);
            b.Width = 52; b.Height = 34; b.Margin = new Thickness(0, 0, 6, 0); b.ToolTip = tip;
            return b;
        }

        /// <summary>Titre en cours : seul Spotify le donne (dans le titre de sa fenêtre). Les boutons, eux, commandent ce qui joue, quel que soit le programme.</summary>
        void RefreshMusic()
        {
            if (still || !Blocks.Shown(layout, Blocks.Musique)) return;
            Task.Run(() =>
            {
                string title = null; bool open = false;
                foreach (var name in new[] { "Spotify", "vlc", "chrome", "msedge", "firefox", "opera", "brave", "vivaldi" })
                {
                    try
                    {
                        foreach (var p in Process.GetProcessesByName(name))
                        {
                            try
                            {
                                if (name == "Spotify") open = true;
                                if (title == null) title = Music.FromWindow(name, p.MainWindowTitle);
                            }
                            catch { }
                            p.Dispose();
                        }
                    }
                    catch { }
                    if (title != null) break;
                }
                return new KeyValuePair<string, bool>(title, open);
            }).ContinueWith(t => Ui_(() => ShowMusic(t.Result.Key, t.Result.Value)));
        }

        void ShowMusic(string title, bool spotifyOpen)
        {
            musicTitle.Text = title ?? (spotifyOpen ? "Spotify est en pause." : "Les boutons commandent ce qui joue sur le PC. Le titre s'affiche pour Spotify, VLC, et YouTube quand son onglet est affiché.");
            musicTitle.Foreground = title != null ? Ui.Text : Ui.Dim;
        }

        // ===================== Messages Discord gardés =====================

        readonly List<KeptMessage> kept = new List<KeptMessage>();
        StackPanel msgList;

        UIElement BuildMessagesPanel()
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.SectionTitle("MESSAGES DISCORD"));
            msgList = new StackPanel();
            sp.Children.Add(new ScrollViewer { Content = msgList, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 230 });
            RenderMessages();
            return Ui.Card(sp);
        }

        void KeepMessage(DiscordNotification n)
        {
            if (n == null) return;
            if (Recent.Add(kept, new KeptMessage { Title = n.Title ?? "Discord", Body = n.Body ?? "", IconUrl = n.IconUrl, When = DateTime.Now })) RenderMessages();
        }

        void RenderMessages()
        {
            if (msgList == null) return;
            msgList.Children.Clear();
            if (kept.Count == 0)
            {
                msgList.Children.Add(new TextBlock { Text = "Aucun message reçu depuis l'ouverture de MyDashboard.", Foreground = Ui.Dim, FontSize = 12.5, TextWrapping = TextWrapping.Wrap });
                return;
            }
            var now = DateTime.Now;
            foreach (var m in kept)
            {
                var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 9) };
                var top = new Grid();
                top.ColumnDefinitions.Add(new ColumnDefinition());
                top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var who = Ui.Label(m.Title, 12.5, Ui.Text, FontWeights.SemiBold);
                who.TextTrimming = TextTrimming.CharacterEllipsis;
                top.Children.Add(who);
                var ago = Ui.Label(Recent.Ago(m.When, now), 10.5, Ui.Faint, FontWeights.Normal);
                ago.Margin = new Thickness(8, 0, 0, 0); ago.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(ago, 1); top.Children.Add(ago);
                sp.Children.Add(top);
                var text = m.Body.Length > 240 ? m.Body.Substring(0, 240) + "…" : m.Body;
                sp.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12, Margin = new Thickness(0, 1, 0, 0) });
                msgList.Children.Add(sp);
            }
        }

        // ===================== Mes serveurs =====================

        StackPanel serverList;
        TextBlock serverNote;
        string armedStop, openServer, sayFor;
        DateTime armedAt;
        List<SrvRow> lastServers = new List<SrvRow>();

        public class SrvRow { public string Id, Name, Info; public bool Busy, Off, CanSay; public List<ServeursApp.PlayerInfo> Players; }

        UIElement BuildServersPanel()
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.SectionTitle("MES SERVEURS"));
            serverList = new StackPanel();
            sp.Children.Add(new ScrollViewer { Content = serverList, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 230 });
            serverNote = Note();
            sp.Children.Add(serverNote);
            ShowServers(new List<SrvRow>());
            return Ui.Card(sp);
        }

        /// <summary>Serveurs installés : ceux qui tournent d'abord (joueurs, mémoire), puis les éteints.</summary>
        static List<SrvRow> ReadServers()
        {
            var res = new List<SrvRow>();
            List<ServeursApp.ServerEntry> all;
            lock (ServeursApp.Servers.Gate) all = ServeursApp.Servers.Data.Servers.ToList();
            foreach (var e in all)
            {
                var rt = ServeursApp.Servers.Rt(e.Id);
                var st = rt.State;
                if (st == ServeursApp.ServerState.NotInstalled) continue;
                var row = new SrvRow { Id = e.Id, Name = e.Name };
                if (st == ServeursApp.ServerState.Online)
                {
                    var players = rt.Players ?? rt.LogPlayers;
                    row.Info = players != null ? ServerPlayers(players.Count, e.MaxPlayers) : "En ligne";
                    if (players != null) row.Players = players.ToList();
                    var g = ServeursApp.Catalog.Get(e.Game);
                    row.CanSay = g != null && g.SayCommand != null && g.Rcon != ServeursApp.RconKind.None;
                }
                else if (st == ServeursApp.ServerState.Stopped || st == ServeursApp.ServerState.Crashed)
                {
                    row.Off = true;
                    row.Info = st == ServeursApp.ServerState.Crashed ? "Planté" : "Éteint";
                }
                else
                {
                    row.Busy = true;
                    row.Info = st == ServeursApp.ServerState.Starting ? "Démarrage…" : st == ServeursApp.ServerState.Stopping ? "Arrêt en cours…" : "Installation…";
                }
                if (!row.Off && rt.Ram > 0) row.Info += "  ·  " + ServeursApp.Servers.Gb(rt.Ram);
                res.Add(row);
            }
            return res.OrderBy(r => r.Off ? 1 : 0).ToList();
        }

        public static string ServerPlayers(int n, int max)
        {
            return n + (max > 0 ? "/" + max : "") + (n > 1 ? " joueurs" : " joueur");
        }

        void RefreshServers()
        {
            if (still || !Blocks.Shown(layout, Blocks.Serveurs)) return;
            if (sayFor != null) return;   // un message est en train d'être tapé : on ne redessine pas sous les doigts
            Task.Run(() => { try { return ReadServers(); } catch { return new List<SrvRow>(); } })
                .ContinueWith(t => Ui_(() => { if (sayFor == null) ShowServers(t.Result); }));
        }

        void ShowServers(List<SrvRow> rows)
        {
            lastServers = rows;
            if (!PartOn("serveurs.eteints")) rows = rows.Where(x => !x.Off).ToList();
            serverList.Children.Clear();
            if (rows.Count == 0)
            {
                serverList.Children.Add(new TextBlock { Text = "Aucun serveur installé.", Foreground = Ui.Dim, FontSize = 12.5 });
                return;
            }
            foreach (var row in rows)
            {
                var r = row;
                var box = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
                var g = new Grid { Background = Brushes.Transparent, Cursor = r.Busy ? Cursors.Arrow : Cursors.Hand };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = r.Off ? Ui.Faint : r.Busy ? Orange : Ui.Green, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) });
                var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var nm = Ui.Label(r.Name, 13.5, r.Off ? Ui.Dim : Ui.Text, FontWeights.SemiBold);
                nm.TextTrimming = TextTrimming.CharacterEllipsis;
                mid.Children.Add(nm);
                mid.Children.Add(Ui.Label(r.Info, 11.5, Ui.Dim, FontWeights.Normal));
                Grid.SetColumn(mid, 1); g.Children.Add(mid);
                bool open = openServer == r.Id && !r.Busy;
                if (!r.Busy)
                {
                    var chev = Ui.Glyph(open ? "" : "", 10, Ui.Faint);
                    chev.VerticalAlignment = VerticalAlignment.Center; chev.Margin = new Thickness(8, 0, 2, 0);
                    Grid.SetColumn(chev, 2); g.Children.Add(chev);
                    g.ToolTip = "Cliquer pour voir les actions";
                    g.MouseLeftButtonUp += (s, e) => { openServer = openServer == r.Id ? null : r.Id; sayFor = null; ShowServers(lastServers); };
                }
                box.Children.Add(g);
                if (open)
                {
                    var acts = new WrapPanel { Margin = new Thickness(17, 7, -6, -6) };
                    if (sayFor == r.Id)
                    {
                        var tb = SmallBox(150, "Message affiché à tous les joueurs");
                        tb.MaxLength = 120;
                        Action send = () => SendSay(r, tb.Text);
                        tb.KeyDown += (s, e) =>
                        {
                            if (e.Key == Key.Enter) { e.Handled = true; send(); }
                            else if (e.Key == Key.Escape) { e.Handled = true; sayFor = null; ShowServers(lastServers); }
                        };
                        tb.Loaded += (s, e) => { WantKeyboard(); tb.Focus(); };
                        acts.Children.Add(tb);
                        acts.Children.Add(Chip("Envoyer", send, true));
                        acts.Children.Add(Chip("Annuler", () => { sayFor = null; ShowServers(lastServers); }, false));
                    }
                    else if (r.Off)
                    {
                        acts.Children.Add(Chip("Démarrer", () => StartServer(r), true, "Lance ce serveur"));
                    }
                    else
                    {
                        if (r.CanSay) acts.Children.Add(Chip("Message", () => { sayFor = r.Id; ShowServers(lastServers); }, false, "Écrire un message à tous les joueurs"));
                        acts.Children.Add(Chip("Sauvegarder", () => BackupServer(r), false, "Sauvegarde le monde maintenant, sans arrêter le serveur"));
                        bool armed = armedStop == r.Id && (DateTime.Now - armedAt).TotalSeconds < 5;
                        acts.Children.Add(Chip(armed ? "Confirmer l'arrêt" : "Arrêter", () => StopServer(r), armed, "Arrêt propre : le monde est sauvegardé avant"));
                    }
                    box.Children.Add(acts);
                    if (!r.Off && sayFor != r.Id && PartOn("serveurs.joueurs")) AddPlayers(box, r);
                }
                serverList.Children.Add(box);
            }
        }

        void ServerTask(SrvRow r, string doing, Func<ServeursApp.ServerEntry, string> work, string done, string failed)
        {
            if (still) return;
            var e = ServeursApp.Servers.Find(r.Id);
            if (e == null) return;
            Say(serverNote, doing, false);
            Task.Run(() => { try { return work(e); } catch (Exception ex) { return ex.Message; } })
                .ContinueWith(t => Ui_(() =>
                {
                    if (string.IsNullOrEmpty(t.Result)) Say(serverNote, done, false);
                    else Say(serverNote, failed + t.Result, true);
                    RefreshServers();
                }));
        }

        void StartServer(SrvRow r)
        {
            ServerTask(r, "Démarrage de « " + r.Name + " » demandé…", e => ServeursApp.Servers.Start(e),
                "« " + r.Name + " » démarre.", "« " + r.Name + " » n'a pas démarré : ");
        }

        void BackupServer(SrvRow r)
        {
            ServerTask(r, "Sauvegarde de « " + r.Name + " » en cours…", e => ServeursApp.Maintenance.Backup(e, "regie"),
                "Sauvegarde de « " + r.Name + " » faite.", "Sauvegarde de « " + r.Name + " » impossible : ");
        }

        void SendSay(SrvRow r, string text)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) return;
            sayFor = null;
            ShowServers(lastServers);
            ServerTask(r, "Envoi du message à « " + r.Name + " »…", e => { ServeursApp.Care.Say(e, text); return null; },
                "Message transmis à « " + r.Name + " ».", "Message non envoyé : ");
        }

        /// <summary>Deux clics : le premier arme (5 s), le second arrête proprement.</summary>
        void StopServer(SrvRow r)
        {
            if (still) return;
            if (armedStop != r.Id || (DateTime.Now - armedAt).TotalSeconds >= 5)
            {
                armedStop = r.Id; armedAt = DateTime.Now;
                ShowServers(lastServers);
                return;
            }
            armedStop = null;
            ServerTask(r, "Arrêt de « " + r.Name + " » demandé…", e => ServeursApp.Servers.Stop(e),
                "« " + r.Name + " » s'arrête.", "« " + r.Name + " » : ");
        }

        // ===================== Horloge et minuteurs =====================

        TextBlock bigClock, dateText, timerNote;
        TextBox timerName, timerBox;
        StackPanel timerList;
        Border timerCard, repeatChip;
        bool timerRepeat;
        List<RTimer> rtimers = new List<RTimer>();
        readonly Dictionary<RTimer, TextBlock> timerTexts = new Dictionary<RTimer, TextBlock>();

        UIElement BuildTimerPanel()
        {
            rtimers = still ? new List<RTimer>() : Timers.Clean(config.Timers);
            var sp = new StackPanel();
            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition());
            bigClock = Ui.Label(DateTime.Now.ToString("HH:mm"), 30, Ui.Text, FontWeights.SemiBold);
            top.Children.Add(bigClock);
            dateText = Ui.Label(DateText(DateTime.Now), 12.5, Ui.Dim, FontWeights.Normal);
            dateText.VerticalAlignment = VerticalAlignment.Bottom; dateText.Margin = new Thickness(12, 0, 0, 6);
            Grid.SetColumn(dateText, 1); top.Children.Add(dateText);
            sp.Children.Add(Part("minuteur.horloge", top));

            timerList = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            sp.Children.Add(timerList);

            var quick = new WrapPanel { Margin = new Thickness(0, 4, -6, 0) };
            foreach (var min in new[] { 5, 10, 15, 30 }) { int m = min; quick.Children.Add(Chip(m + " min", () => StartTimer(m * 60), false)); }
            sp.Children.Add(Part("minuteur.rapides", quick));

            var setup = new WrapPanel { Margin = new Thickness(0, 0, -6, -6) };
            timerName = SmallBox(92, "Un nom pour ce minuteur (facultatif) : wipe, four…");
            timerName.MaxLength = 24;
            setup.Children.Add(Hinted(timerName, "Nom"));
            timerBox = SmallBox(66, "Une durée : 20 (minutes), 2:30, 1h15, 90s");
            setup.Children.Add(Hinted(timerBox, "Durée"));
            KeyEventHandler enter = (s, e) => { if (e.Key == Key.Enter) { StartTimer(Countdown.Parse(timerBox.Text)); e.Handled = true; } };
            timerName.KeyDown += enter; timerBox.KeyDown += enter;
            repeatChip = Chip("Répéter", () => { timerRepeat = !timerRepeat; PaintRepeat(); }, false, "Le minuteur repart tout seul à chaque fin, jusqu'à ce que tu le retires");
            setup.Children.Add(repeatChip);
            setup.Children.Add(Chip("Lancer", () => StartTimer(Countdown.Parse(timerBox.Text)), true));
            sp.Children.Add(Part("minuteur.nouveau", setup));
            timerNote = Note();
            timerNote.Margin = new Thickness(0, 8, 0, 0);
            sp.Children.Add(timerNote);
            timerCard = Ui.Card(sp);
            RenderTimers();
            return timerCard;
        }

        void PaintRepeat()
        {
            repeatChip.BorderBrush = timerRepeat ? Ui.Accent : Brushes.Transparent;
            repeatChip.BorderThickness = new Thickness(1.5);
            ((TextBlock)repeatChip.Child).Text = (timerRepeat ? "✓ " : "") + "Répéter";
        }

        static string DateText(DateTime d)
        {
            var s = d.ToString("dddd d MMMM", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"));
            return char.ToUpper(s[0]) + s.Substring(1);
        }

        void TickClock()
        {
            var now = DateTime.Now;
            bigClock.Text = now.ToString("HH:mm");
            dateText.Text = DateText(now);
            CheckNudges();
            if (rtimers.Count == 0) return;
            var done = Timers.Tick(rtimers, now);
            if (done.Count > 0)
            {
                foreach (var t in done) Ring(t);
                SaveTimers();
                RenderTimers();
                return;
            }
            if (Timers.Insist(rtimers, now, config.TimerInsist).Count > 0) PlayRing();   // rappel tant que ce n'est pas « vu »
            foreach (var kv in timerTexts) if (kv.Key.EndTime != null) kv.Value.Text = Countdown.Format(Timers.Left(kv.Key, now));
        }

        void SaveTimers()
        {
            if (still) return;
            config.Timers = rtimers;
            config.Save();
        }

        void StartTimer(int seconds)
        {
            if (still) return;
            if (seconds <= 0) { Say(timerNote, "Durée non comprise. Exemples : 20, 2:30, 1h15, 90s.", true); return; }
            var t = Timers.Start(rtimers, timerName.Text, seconds, timerRepeat, DateTime.Now);
            if (t == null) { Say(timerNote, "Six minuteurs au plus : retires-en un d'abord.", true); return; }
            config.LastTimer = seconds;
            timerName.Text = ""; timerBox.Text = "";
            Say(timerNote, null, false);
            SaveTimers();
            RenderTimers();
        }

        void Ring(RTimer t)
        {
            if (still) return;
            PlayRing();
            Toast(new DiscordNotification { Title = Timers.Label(t), Body = t.Repeat ? "Temps écoulé. Il repart pour " + Countdown.Format(t.Seconds) + "." : "Le temps est écoulé." });
        }

        void RenderTimers()
        {
            timerList.Children.Clear();
            timerTexts.Clear();
            var now = DateTime.Now;
            bool any = false;
            foreach (var timer in rtimers.ToList())
            {
                var t = timer;
                any |= t.Ringing;
                var g = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var nm = Ui.Label(Timers.Label(t), 13, Ui.Text, FontWeights.SemiBold);
                nm.TextTrimming = TextTrimming.CharacterEllipsis;
                left.Children.Add(nm);
                if (t.Repeat) left.Children.Add(Ui.Label("Se répète toutes les " + Countdown.Format(t.Seconds), 10.5, Ui.Dim, FontWeights.Normal));
                g.Children.Add(left);
                var time = Ui.Label(t.EndTime != null ? Countdown.Format(Timers.Left(t, now)) : "Terminé", 17, t.Ringing ? Orange : Ui.Text, FontWeights.SemiBold);
                time.VerticalAlignment = VerticalAlignment.Center; time.Margin = new Thickness(8, 0, 0, 0);
                Grid.SetColumn(time, 1); g.Children.Add(time);
                timerTexts[t] = time;
                if (t.Ringing)
                {
                    var seen = Chip("Vu", () => { Timers.Seen(rtimers, t); SaveTimers(); RenderTimers(); }, true, "Arrête de signaler ce minuteur");
                    seen.Margin = new Thickness(8, 0, 0, 0); seen.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(seen, 2); g.Children.Add(seen);
                }
                var x = Ui.IconButton("", () => { rtimers.Remove(t); SaveTimers(); RenderTimers(); }, "Retirer ce minuteur");
                x.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(x, 3); g.Children.Add(x);
                timerList.Children.Add(g);
            }
            timerCard.BorderBrush = any ? Orange : Ui.PanelLine;
        }

        // ===================== Vocal : tout le monde à 100 % =====================

        Border resetVol;

        FrameworkElement BuildResetVolumes()
        {
            resetVol = Chip("Tous à 100 %", ResetVolumes, false, "Remet le volume de chaque personne à 100 % et enlève les sourdines (pour toi seulement)");
            resetVol.Margin = new Thickness(8, 0, 0, 0); resetVol.VerticalAlignment = VerticalAlignment.Center;
            return resetVol;
        }

        void ResetVolumes()
        {
            if (still) return;
            var d = discord;
            if (d == null || !d.CanWrite) { Say(voiceNote, "Il manque l'accord de Discord : clique sur « Autoriser le contrôle du vocal ».", true); return; }
            int n = 0;
            foreach (var kv in members)
            {
                if (kv.Key == d.SelfId) continue;
                var row = kv.Value;
                row.LocalMute = false;
                if (row.Vol != null) { row.Vol.Muted = false; row.Vol.Value = 0.5; row.VolPct.Text = "100 %"; }
                QueueUser(kv.Key, 100, false);
                n++;
            }
            Say(voiceNote, n == 0 ? "Personne d'autre dans le salon." : "Volume remis à 100 % pour " + n + (n > 1 ? " personnes." : " personne."), false);
        }

        // ===================== Raccourcis clavier =====================

        int presetAt = -1;

        /// <summary>Raccourci clavier de la Régie : 0 micro, 1 casque, 2 préréglage suivant, 3 minuteur, 4 tout couper sauf le jeu, 5 à 7 préréglage n° 1 à 3.</summary>
        public void RunKey(int i)
        {
            if (still) return;
            if (i == 0) ToggleSelf(true, true);
            else if (i == 1) ToggleSelf(false, true);
            else if (i == 2)
            {
                if (config.Presets.Count == 0) { KeySay("Régie : aucun préréglage de volume. Crée-en un avec « + Garder ces volumes »."); return; }
                presetAt = (presetAt + 1) % config.Presets.Count;
                RefreshApps();
                ApplyPreset(config.Presets[presetAt]);
                KeySay("Régie : volumes « " + config.Presets[presetAt].Name + " »");
            }
            else if (i == 4)
            {
                RefreshApps();
                ToggleOnlyGame();
                KeySay(volumeNote.Text);
            }
            else if (i >= 5 && i <= 7)
            {
                int at = i - 5;
                if (at >= config.Presets.Count) { KeySay("Régie : pas de préréglage de volume n° " + (at + 1) + "."); return; }
                presetAt = at;
                RefreshApps();
                ApplyPreset(config.Presets[at]);
                KeySay("Régie : volumes « " + config.Presets[at].Name + " »");
            }
            else if (i == 3)
            {
                var ringing = rtimers.Where(t => t.Ringing).ToList();
                if (ringing.Count > 0)
                {
                    foreach (var t in ringing) Timers.Seen(rtimers, t);
                    SaveTimers(); RenderTimers();
                    KeySay("Régie : minuteur vu");
                    return;
                }
                int sec = config.LastTimer > 0 ? config.LastTimer : 300;
                var made = Timers.Start(rtimers, "", sec, false, DateTime.Now);
                if (made == null) { KeySay("Régie : six minuteurs au plus"); return; }
                SaveTimers(); RenderTimers();
                KeySay("Régie : minuteur lancé, " + Countdown.Format(sec));
            }
        }

        // ===================== Démo (rendus) =====================

        void LoadDemoMore()
        {
            ShowMusic("Daft Punk - Around the World", true);
            ShowSelfVoice(true, false);
            var now = DateTime.Now;
            Timers.Start(rtimers, "Four", 754, false, now);
            var w = Timers.Start(rtimers, "Wipe", 1800, true, now.AddSeconds(-1795));
            Timers.Tick(rtimers, now.AddSeconds(6));
            RenderTimers();
            Recent.Add(kept, new KeptMessage { Title = "Kévin (#général)", Body = "regardez mon stream, j'ai trouvé un truc de fou", When = now.AddMinutes(-7) });
            Recent.Add(kept, new KeptMessage { Title = "Léa", Body = "on lance une partie dans 5 min ?", When = now.AddMinutes(-2) });
            RenderMessages();
            openServer = "a";
            ShowServers(new List<SrvRow>
            {
                new SrvRow { Id = "a", Name = "Valheim des potes", Info = ServerPlayers(3, 10) + "  ·  2,4 Go", CanSay = true, Players = new List<ServeursApp.PlayerInfo>
                {
                    new ServeursApp.PlayerInfo { Id = "1", Name = "Kévin", Ping = 38 }, new ServeursApp.PlayerInfo { Id = "2", Name = "Léa", Ping = 51 }, new ServeursApp.PlayerInfo { Id = "3", Name = "Max" },
                } },
                new SrvRow { Id = "b", Name = "Zomboid B42", Info = "Démarrage…", Busy = true },
                new SrvRow { Id = "c", Name = "Rust du week-end", Info = "Éteint", Off = true },
            });
        }
    }
}
