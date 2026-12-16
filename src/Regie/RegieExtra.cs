using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MyDashboard.RegieApp
{
    /// <summary>
    /// Troisième passe de la Régie : courbes, bandeau « micro coupé », messages des raccourcis, sonnerie des minuteurs,
    /// joueurs d'un serveur, volume des personnes retenu.
    /// </summary>
    public partial class RegieBoard
    {
        // ===================== Petites courbes =====================

        class SparkView { public Polyline Line; public TextBlock Note; public FrameworkElement Box; }

        static SparkView MakeSpark()
        {
            var v = new SparkView();
            v.Line = new Polyline { Stroke = Ui.Accent, StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round };
            var canvas = new Canvas { Width = 300, Height = 30 };
            canvas.Children.Add(v.Line);
            var host = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            host.Children.Add(new Border { Background = Ui.Hover, CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 5, 6, 5), Child = new Viewbox { Stretch = Stretch.Fill, Height = 30, Child = canvas } });
            v.Note = new TextBlock { Foreground = Ui.Dim, FontSize = 10.5, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
            host.Children.Add(v.Note);
            v.Box = host;
            return v;
        }

        static void ShowSpark(SparkView v, IList<double> values, Brush color, string text)
        {
            var pts = Spark.Points(values, 300, 30);
            v.Box.Visibility = pts.Count >= 2 ? Visibility.Visible : Visibility.Collapsed;
            if (pts.Count < 2) return;
            v.Line.Points = new PointCollection(pts.Select(p => new Point(p.Key, p.Value)));
            v.Line.Stroke = color;
            v.Note.Text = text;
        }

        // ===================== Bandeau « micro coupé » =====================

        Border mutedBanner;
        TextBlock mutedText;

        FrameworkElement BuildMutedBanner()
        {
            mutedText = new TextBlock { Foreground = Brushes.White, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            mutedBanner = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xE6, 0xDC, 0x3B, 0x3B)), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 8, 0, 0), Child = mutedText, Visibility = Visibility.Collapsed
            };
            return mutedBanner;
        }

        /// <summary>Bien visible tant que le micro ou le casque est coupé : avec un raccourci, on l'oublie vite.</summary>
        void ShowMutedBanner()
        {
            if (mutedBanner == null) return;
            bool ready = still || (discord != null && discord.Ready);
            bool on = ready && (selfMute || selfDeaf);
            mutedBanner.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (on) mutedText.Text = selfDeaf ? "Casque coupé : tu n'entends personne, et personne ne t'entend." : "Micro coupé : personne ne t'entend.";
        }

        // ===================== Messages des raccourcis =====================

        /// <summary>Sur l'écran 2, le message s'affiche sur la Régie (visible en plein jeu) ; sinon dans MyDashboard.</summary>
        void KeySay(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (onScreen)
            {
                Toast(new DiscordNotification { Title = "Régie", Body = text.StartsWith("Régie : ") ? text.Substring(8) : text });
                return;
            }
            try { Shell.Current.Toast(text.StartsWith("Régie") ? text : "Régie : " + text, ""); } catch { }
        }

        // ===================== Sonnerie des minuteurs =====================

        public static readonly string[] SoundNames = { "Trois bips", "Son de Windows", "Aucun son" };

        void PlayRing()
        {
            if (!still) PlaySound(config.TimerSound);
        }

        /// <summary>La sonnerie choisie : 0 = trois bips, 1 = son de Windows, 2 = aucun son.</summary>
        public static void PlaySound(int kind)
        {
            if (kind == 2) return;
            if (kind == 1) { try { System.Media.SystemSounds.Exclamation.Play(); } catch { } return; }
            Task.Run(() => { try { for (int i = 0; i < 3; i++) { Console.Beep(988, 180); Thread.Sleep(90); } } catch { } });
        }

        /// <summary>Choix à un seul bouton allumé (réglages).</summary>
        static Func<int> Choice(StackPanel p, string[] names, int initial)
        {
            int chosen = initial < 0 || initial >= names.Length ? 0 : initial;
            var row = new WrapPanel();
            var boxes = new List<Border>();
            Action paint = () => { for (int i = 0; i < boxes.Count; i++) { boxes[i].BorderBrush = i == chosen ? Ui.Accent : Ui.PanelLine; boxes[i].Background = i == chosen ? Ui.Hover : Ui.Bg; } };
            for (int n = 0; n < names.Length; n++)
            {
                int k = n;
                var lbl = Ui.Label(names[k], 12.5, Ui.Text, FontWeights.Normal);
                lbl.Margin = new Thickness(12, 7, 12, 7);
                var b = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.5), Margin = new Thickness(0, 0, 8, 8), Child = lbl, Cursor = Cursors.Hand };
                b.MouseLeftButtonUp += (s, e) => { chosen = k; paint(); };
                boxes.Add(b); row.Children.Add(b);
            }
            paint();
            p.Children.Add(row);
            return () => chosen;
        }

        // ===================== Joueurs d'un serveur =====================

        string armedKick;

        void AddPlayers(StackPanel box, SrvRow r)
        {
            if (r.Players == null) return;
            var list = new StackPanel { Margin = new Thickness(17, 10, 0, 0) };
            if (r.Players.Count == 0)
            {
                list.Children.Add(Ui.Label("Personne de connecté.", 11.5, Ui.Faint, FontWeights.Normal));
                box.Children.Add(list);
                return;
            }
            foreach (var player in r.Players.Take(30))
            {
                var pl = player;
                var g = new Grid { Margin = new Thickness(0, 0, 0, 4) };
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var name = Ui.Label((pl.Name ?? "?") + (pl.Ping >= 0 ? "  ·  " + pl.Ping + " ms" : ""), 12.5, Ui.Text, FontWeights.Normal);
                name.VerticalAlignment = VerticalAlignment.Center; name.TextTrimming = TextTrimming.CharacterEllipsis;
                g.Children.Add(name);
                string key = r.Id + "|" + (pl.Id ?? pl.Name);
                bool armed = armedKick == key && (DateTime.Now - armedAt).TotalSeconds < 5;
                var kick = Chip(armed ? "Confirmer" : "Expulser", () => KickPlayer(r, pl, key), armed, "Expulse ce joueur du serveur (il peut revenir)");
                kick.Margin = new Thickness(8, 0, 0, 0); kick.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(kick, 1); g.Children.Add(kick);
                list.Children.Add(g);
            }
            box.Children.Add(list);
        }

        /// <summary>Deux clics, comme l'arrêt : le premier arme (5 s), le second expulse.</summary>
        void KickPlayer(SrvRow r, ServeursApp.PlayerInfo pl, string key)
        {
            if (still) return;
            if (armedKick != key || (DateTime.Now - armedAt).TotalSeconds >= 5)
            {
                armedKick = key; armedAt = DateTime.Now;
                ShowServers(lastServers);
                return;
            }
            armedKick = null;
            string who = pl.Name ?? "Le joueur";
            ServerTask(r, "Expulsion de " + who + "…", e => ServeursApp.Players.Kick(e, pl),
                who + " a été expulsé de « " + r.Name + " ».", who + " n'a pas été expulsé : ");
        }

        // ===================== Volume des personnes retenu =====================

        bool volumesDirty;

        /// <summary>Quelqu'un arrive dans le salon : son volume réglé ici une autre fois lui est remis (Discord peut l'avoir oublié).</summary>
        void RestoreVolume(VoiceMember m)
        {
            var d = discord;
            if (still || d == null || !d.CanWrite || m == null || m.Id == d.SelfId) return;
            int was;
            if (config.Hushed.TryGetValue(m.Id, out was))
            {
                if (HushLeft(m.Id) > 0) return;      // encore baissé : il revient avec son volume bas
                config.Hushed.Remove(m.Id); hushUntil.Remove(m.Id); volumesDirty = true;
                m.Volume = was; QueueHush(m.Id, was);
                return;
            }
            var v = Voices.ToApply(config.UserVolumes, m.Id, m.Volume);
            if (v == null) return;
            m.Volume = v.Value;
            QueueUser(m.Id, v, null);
        }

        void RememberVolume(string id, int volume)
        {
            if (still || id == null) return;
            Voices.Remember(config.UserVolumes, id, volume);
            volumesDirty = true;
        }

        void FlushVolumes()
        {
            if (!volumesDirty || still) return;
            volumesDirty = false;
            config.Save();
        }
    }
}
