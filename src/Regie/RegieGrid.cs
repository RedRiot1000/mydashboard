using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace MyDashboard.RegieApp
{
    /// <summary>
    /// La grille du tableau : chaque bloc a sa place et sa taille, comme des widgets.
    /// Le mode « Organiser » est l'éditeur : aperçu réel des blocs, palette à glisser, options de chaque bloc, dispositions enregistrées.
    /// </summary>
    public partial class RegieBoard
    {
        List<BlockPlace> layout;
        Grid board;
        StackPanel editBar;      // le contenu du panneau de l'éditeur
        Border editPanel;        // … qui flotte au-dessus du tableau : celui-ci garde sa vraie taille
        bool editFolded;
        FrameworkElement streamsCard;
        readonly Dictionary<string, FrameworkElement> blockViews = new Dictionary<string, FrameworkElement>();
        readonly Dictionary<string, Grid> slots = new Dictionary<string, Grid>();
        readonly Dictionary<string, Grid> covers = new Dictionary<string, Grid>();
        readonly Dictionary<string, Border> previewHosts = new Dictionary<string, Border>();
        readonly Dictionary<string, TextBlock> coverSizes = new Dictionary<string, TextBlock>();
        CellGrid cells;
        Border ghost;

        /// <summary>Blocs affichés et leur place (pour les tests) : « vocal:0,0,3,4 partie:0,4,3,4 … ».</summary>
        public string LayoutText { get { return Blocks.Text(layout); } }
        public int BlockCount { get { return slots.Count; } }
        public bool Editing { get { return editing; } }

        void BuildBody()
        {
            layoutKey = Pages.Rest(config);
            config.PageTheme = Pages.ThemeOf(config, layoutKey);
            layout = Pages.Load(config, layoutKey);
            body = new Grid();
            Grid.SetRow(body, 1);
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            body.RowDefinitions.Add(new RowDefinition());

            board = new Grid { Margin = new Thickness(-4), Background = Brushes.Transparent };   // chaque bloc a 4 px de marge : les bords restent alignés
            for (int i = 0; i < Blocks.Cols; i++) board.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < Blocks.Rows; i++) board.RowDefinitions.Add(new RowDefinition());
            Grid.SetRow(board, 1);
            body.Children.Add(board);

            blockViews[Blocks.Vocal] = (FrameworkElement)BuildVoicePanel();
            blockViews[Blocks.Partie] = (FrameworkElement)BuildGamePanel();
            blockViews[Blocks.Serveurs] = (FrameworkElement)BuildServersPanel();
            blockViews[Blocks.Actions] = (FrameworkElement)BuildActionsPanel();
            blockViews[Blocks.Volume] = (FrameworkElement)BuildVolumePanel();
            blockViews[Blocks.Minuteur] = (FrameworkElement)BuildTimerPanel();
            blockViews[Blocks.Musique] = (FrameworkElement)BuildMusicPanel();
            blockViews[Blocks.Messages] = (FrameworkElement)BuildMessagesPanel();
            blockViews[Blocks.Dispos] = (FrameworkElement)BuildDisposPanel();
            streamsCard = (FrameworkElement)BuildStreamsPanel();
            foreach (var kv in blockViews) AddSlot(kv.Key, kv.Value, true);
            AddSlot(Blocks.Streams, streamsCard, false);   // les streams gardent leur vraie taille : les fenêtres de live se rangent dessus

            ghost = new Border { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), Margin = new Thickness(4), IsHitTestVisible = false, Visibility = Visibility.Collapsed };
            Panel.SetZIndex(ghost, 50);
            board.Children.Add(ghost);
            Children.Add(body);

            var strip = BuildAlertsStrip();
            Grid.SetRow(strip, 2);
            Children.Add(strip);
            Children.Add(BuildEditPanel());
            HookDecor();
            ApplyParts();
            ApplyLayout();
        }

        /// <summary>La case d'un bloc. Un bloc plus haut que sa case défile dedans ; plus petit, il la remplit.</summary>
        void AddSlot(string id, FrameworkElement view, bool scroll)
        {
            var slot = new Grid { Margin = new Thickness(4) };
            view.Margin = new Thickness(0);
            if (scroll)
            {
                var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
                // la molette fait défiler le bloc entier (sinon les listes à l'intérieur l'avalent sans bouger)
                sv.PreviewMouseWheel += (s, e) =>
                {
                    if (sv.ScrollableHeight <= 0) return;
                    sv.ScrollToVerticalOffset(sv.VerticalOffset - e.Delta / 2.0);
                    e.Handled = true;
                };
                // le défilement se fait à l'intérieur de la carte : elle remplit sa case et garde ses coins ronds
                var card = view as Border;
                if (card != null && card.Child is FrameworkElement)
                {
                    var inner = (FrameworkElement)card.Child;
                    card.Child = null;
                    inner.SetBinding(FrameworkElement.MinHeightProperty, new Binding("ViewportHeight") { Source = sv });
                    sv.Content = inner;
                    card.Child = sv;
                    slot.Children.Add(card);
                }
                else
                {
                    view.SetBinding(FrameworkElement.MinHeightProperty, new Binding("ViewportHeight") { Source = sv });
                    sv.Content = view;
                    slot.Children.Add(sv);
                }
            }
            else slot.Children.Add(view);
            var cover = MakeCover(id);
            slot.Children.Add(cover);
            covers[id] = cover;
            slots[id] = slot;
            board.Children.Add(slot);
        }

        /// <summary>Sort la vue d'un bloc de sa case (pour l'aperçu de l'éditeur : un second tableau, rempli d'exemples, prête ses blocs).</summary>
        FrameworkElement Detach(string id)
        {
            var slot = slots[id];
            var v = (FrameworkElement)slot.Children[0];
            slot.Children.RemoveAt(0);
            return v;
        }

        /// <summary>Retire la case d'un widget (il a été enlevé, ou ses réglages ont changé : il sera refait).</summary>
        void DropSlot(string id)
        {
            Grid slot;
            if (slots.TryGetValue(id, out slot)) { board.Children.Remove(slot); slots.Remove(id); }
            covers.Remove(id); previewHosts.Remove(id); coverSizes.Remove(id); widgets.Remove(id); actPress.Remove(id); groupKids.Remove(id);
        }

        void RebuildWidget(string id) { DropSlot(id); }

        /// <summary>Les petits widgets n'ont une case que tant qu'ils sont sur le tableau : on crée celles qui manquent, on retire les autres.</summary>
        void SyncWidgets()
        {
            foreach (var id in widgets.Keys.ToList())
            {
                var b = Blocks.Find(layout, id);
                if (b == null || b.Hidden || b.W <= 0 || !ReferenceEquals(widgets[id].Place, b)) DropSlot(id);
            }
            foreach (var b in layout.Where(x => Blocks.IsWidget(x.Id) && !x.Hidden && x.W > 0).ToList())
            {
                if (widgets.ContainsKey(b.Id)) continue;
                var w = BuildWidget(b);
                widgets[b.Id] = w;
                AddSlot(b.Id, w.View, false);
            }
        }

        string actKeySig;

        /// <summary>Les raccourcis clavier des boutons suivent la disposition affichée.</summary>
        void SyncActKeys()
        {
            if (still || !started) return;
            string sig = string.Join("|", ActPlaces().Where(x => Widgets.Get(x, "key").Length > 0).Select(x => x.Id + "=" + Widgets.Get(x, "key")));
            if (sig == actKeySig) return;
            actKeySig = sig;
            ApplyActKeys();
        }

        /// <summary>Pose chaque bloc affiché à sa place sur la grille.</summary>
        void ApplyLayout()
        {
            streamsShown = HasStreams(layout);
            SyncWidgets();
            bool preview = editing && !still;
            foreach (var kv in slots)
            {
                var b = Blocks.Find(layout, kv.Key);
                bool shown = b != null && !b.Hidden && b.W > 0;
                bool small = Blocks.IsWidget(kv.Key);
                kv.Value.Visibility = shown && (!small || MomentOk(b)) ? Visibility.Visible : Visibility.Collapsed;
                covers[kv.Key].Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
                // pendant « Organiser », l'aperçu d'exemple remplace le vrai contenu (un petit widget montre lui-même son exemple)
                kv.Value.Children[0].Visibility = preview && !small ? Visibility.Hidden : Visibility.Visible;
                if (!shown) continue;
                if (!small)
                {
                    DressCard((kv.Key == Blocks.Streams ? streamsCard : blockViews[kv.Key]) as Border, b);
                    DressCard(previewHosts[kv.Key].Child as Border, b);
                }
                bool back = Blocks.Back(b);
                kv.Value.Margin = new Thickness(back ? 0 : 4);      // un décor posé derrière dépasse un peu des widgets qu'il entoure
                Panel.SetZIndex(kv.Value, back ? -2 - b.W * b.H : 0);   // le plus grand tout au fond
                Grid.SetColumn(kv.Value, b.X); Grid.SetColumnSpan(kv.Value, b.W);
                Grid.SetRow(kv.Value, b.Y); Grid.SetRowSpan(kv.Value, b.H);
                coverSizes[kv.Key].Text = small ? (b.W >= 4 ? Blocks.TitleOf(b) : "") : Blocks.Title(kv.Key) + "  ·  " + b.W + " × " + b.H;
                covers[kv.Key].ToolTip = small ? Blocks.TitleOf(b) + "  ·  " + b.W + " × " + b.H : null;
            }
            if (alertsStrip != null && !Blocks.Shown(layout, Blocks.Alertes)) alertsStrip.Visibility = Visibility.Collapsed;
            momentSig = null;
            SortWidgets();
            DrawCells();
            if (!editing) picked.Clear();
            if (editing) { DemoWidgets(); RenderEditBar(null); }
            else if (!still) foreach (var w in widgets.Values.ToList()) { try { if (w.Tick != null) w.Tick(); } catch { } }
            SyncActKeys();
        }

        /// <summary>Nombre de petits widgets affichés (pour les tests).</summary>
        public int WidgetCount { get { return widgets.Count; } }

        /// <summary>Pour les tests : pose un widget à la première place libre et rend son identifiant (null si refusé).</summary>
        public string TestAddWidget(string kind, Dictionary<string, string> opt)
        {
            var b = Blocks.Add(layout, kind, opt);
            if (b == null) return null;
            if (!Blocks.Show(layout, b.Id)) { Blocks.Remove(layout, b.Id); return null; }
            SaveLayout(); ApplyLayout();
            return b.Id;
        }

        public void TestRemove(string id) { HideBlock(id); }

        /// <summary>Rendus de vérification : un tableau fait de petits widgets (0), son éditeur sur une famille de boutons (1), les réglages d'un enchaînement (2).</summary>
        public void DemoWidgetLayout(int mode)
        {
            if (!still) return;
            var l = Blocks.Normalize(null);
            foreach (var z in l.Where(x => Blocks.OnGrid(x.Id))) z.Hidden = true;
            Action<string, int, int, int, int, string[]> put = (kind, x, y, w, h, opt) =>
            {
                var b = Blocks.Add(l, kind, null);
                if (b == null) return;
                for (int i = 0; opt != null && i + 1 < opt.Length; i += 2) b.Opt[opt[i]] = opt[i + 1];
                b.X = x; b.Y = y; b.W = w; b.H = h; b.Hidden = false;
            };
            put(Widgets.Heure, 0, 0, 4, 3, null); put(Widgets.Date, 4, 0, 6, 3, null); put(Widgets.Jeu, 10, 0, 6, 3, null);
            put(Widgets.Mesure, 16, 0, 3, 3, new[] { "m", "ping" }); put(Widgets.Mesure, 19, 0, 3, 3, new[] { "m", "gpuc" }); put(Widgets.Mesure, 22, 0, 2, 3, new[] { "m", "cpuc" });
            string[] acts = { "clip", "shot", "video", "micro", "casque", "sortie", "lag" };
            for (int n = 0; n < acts.Length; n++) put(Widgets.Act, n * 2, 3, 2, 3, new[] { "a", acts[n] });
            put(Widgets.Act, 14, 3, 2, 3, new[] { "a", Acts.Chain, "nom", "Soirée Rust", "coul", "violet", "ico", "\uE7FC",
                "steps", "jeu\tsteam://rungameid/252490\t\t\npreset\tEn jeu\t\tEn jeu\nattendre\t5\t\t\ntampon\t\t\t\ndispo\tEn jeu\t\tEn jeu" });
            put(Widgets.Courbe, 16, 3, 8, 3, new[] { "m", "ping" });
            put(Widgets.VolGen, 0, 6, 8, 3, null); put(Widgets.VolApp, 8, 6, 8, 3, null); put(Widgets.Debit, 16, 6, 5, 3, null); put(Widgets.Disque, 21, 6, 3, 3, null);
            put(Widgets.Chrono, 0, 9, 6, 5, null); put(Widgets.Minuteurs, 6, 9, 6, 5, null); put(Widgets.Serveur, 12, 9, 6, 5, null); put(Widgets.Batteries, 18, 9, 6, 5, null);
            put(Widgets.Note, 0, 14, 6, 6, null); put(Widgets.Veille, 6, 14, 8, 6, null); put(Widgets.Meteo, 14, 14, 5, 4, null); put(Widgets.Poste, 19, 14, 5, 3, null);
            put(Widgets.Rebours, 14, 18, 5, 3, new[] { "nom", "Wipe" }); put(Widgets.Alarme, 19, 17, 5, 3, new[] { "h", "21:20", "nom", "Médoc" });
            put(Widgets.Texte, 0, 20, 6, 2, new[] { "nom", "Soirée du samedi" }); put(Widgets.TempsJeu, 6, 20, 5, 3, null); put(Widgets.Temoin, 11, 20, 3, 3, null);
            put(Widgets.Act, 19, 20, 2, 3, new[] { "a", "eteindre", "coul", "rouge" }); put(Widgets.Act, 21, 20, 3, 3, new[] { "a", "srvstart", "p", "a", "pn", "Valheim" });
            layout = l;
            ApplyLayout();
            if (mode == 3 || mode == 4)
            {
                // deux groupes tout faits, et le contenu du premier ouvert
                l = Blocks.Normalize(null);
                foreach (var z in l.Where(x => Blocks.OnGrid(x.Id))) z.Hidden = true;
                put(Widgets.Groupe, 0, 0, 10, 12, new[] { "items", Groups.Format(Groups.Preset("Partie en cours")), "titre", "Partie en cours" });
                put(Widgets.Groupe, 10, 0, 7, 8, new[] { "items", Groups.Format(Groups.Preset("Actions")) });
                put(Widgets.Groupe, 17, 0, 7, 12, new[] { "items", Groups.Format(Groups.Preset("Horloge et minuteurs")) });
                put(Widgets.Groupe, 10, 8, 7, 8, new[] { "items", Groups.Format(Groups.Preset("Volume")) });
                layout = l;
                ApplyLayout();
            }
            if (mode == 24)
            {
                // un bouton « Régler les volumes » et ses réglages
                var mixBtn = layout.First(x => Widgets.Get(x, "a") == "clip");
                mixBtn.Opt["a"] = Mix.Id; mixBtn.Opt["p"] = Mix.LowMusic; mixBtn.Opt["nom"] = "Low Spotify"; mixBtn.Opt[Auto.Key] = "pjeu";
                ApplyLayout(); ShowWidgetOptions(mixBtn);
                return;
            }
            if (mode == 23)
            {
                // « Tous les streams » : automatique, un grand et les autres, l'un sous l'autre
                l = Blocks.Normalize(null);
                foreach (var z in l.Where(x => Blocks.OnGrid(x.Id))) z.Hidden = true;
                put(Widgets.Mur, 0, 0, 14, 13, null); put(Widgets.Mur, 14, 0, 10, 11, new[] { "style", "grand" }); put(Widgets.Mur, 0, 13, 14, 10, new[] { "style", "cote", "noms", "0" }); put(Widgets.Mur, 14, 11, 10, 12, new[] { "style", "pile" });
                layout = l; ApplyLayout();
                return;
            }
            if (mode >= 25) { DemoFaces(mode); return; }
            if (mode >= 16) { DemoStyles(mode); return; }
            if (mode >= 9)
            {
                // 9 : première ouverture ; 10 à 13 : les tableaux tout prêts
                layout = Boards.Make(Boards.All[Math.Max(0, Math.Min(3, mode - 10))].Name);
                ApplyLayout();
                if (mode == 15)
                {
                    // plusieurs widgets choisis, la liste des serveurs et les images par seconde
                    l = layout;
                    foreach (var z in l.Where(x => x.X < 12 && x.Y >= 13).ToList()) l.Remove(z);
                    put(Widgets.SrvList, 0, 13, 8, 8, null); put(Widgets.Mesure, 8, 13, 4, 4, new[] { "m", "fps" }); put(Widgets.SrvList, 8, 17, 4, 4, new[] { "vus", "on" });
                    ApplyLayout(); ToggleEdit(); PickOne("heure#1"); PickOne("date#1"); PickOne("srvs#1");
                }
                if (mode == 9) ShowWelcome();
                return;
            }
            if (mode == 7 || mode == 8)
            {
                // pages et thème : une page « Rust » ouverte (7), et ses réglages dans l'éditeur (8)
                config.Theme = "braise"; ApplyTheme();
                config.GamesSeen["RustClient"] = "Rust";
                config.Pages.Clear();
                var rust = Pages.Add(config, l); rust.Name = "Rust"; rust.Games.Add("RustClient");
                Pages.Add(config, null).Name = "Soirée film";
                l = Blocks.Normalize(null);
                foreach (var z in l.Where(x => Blocks.OnGrid(x.Id))) z.Hidden = true;
                put(Widgets.Heure, 0, 0, 5, 3, null); put(Widgets.Courbe, 5, 0, 8, 3, new[] { "m", "ping" }); put(Widgets.Salon, 13, 0, 5, 6, null); put(Widgets.VolGen, 5, 3, 8, 3, null);
                put(Widgets.Act, 0, 3, 2, 3, new[] { "a", "clip" }); put(Widgets.Act, 2, 3, 3, 3, new[] { "a", "page", "p", rust.Id, "pn", "Rust" }); put(Widgets.Stream, 0, 6, 13, 13, null);
                rust.Blocks = l;
                GoPage(rust.Id);
                if (mode == 8) { panelTab = 2; ToggleEdit(); pickGame = true; RenderEditBar(null); }
                return;
            }
            if (mode == 6)
            {
                // le vocal et les streams en petits widgets
                l = Blocks.Normalize(null);
                foreach (var z in l.Where(x => Blocks.OnGrid(x.Id))) z.Hidden = true;
                put(Widgets.Stream, 0, 0, 12, 12, null); put(Widgets.Stream, 12, 0, 6, 6, new[] { "barre", "0" });
                put(Widgets.Salon, 18, 0, 6, 8, null); put(Widgets.Salon, 12, 6, 6, 2, new[] { "style", "rond", "titre", "0" });
                put(Widgets.Salon, 12, 8, 6, 4, new[] { "vus", "parle", "titre", "0" }); put(Widgets.Salon, 18, 8, 6, 4, new[] { "style", "nom", "moi", "0" });
                put(Widgets.Personne, 0, 12, 8, 4, new[] { "qui", "2", "pn", "Kévin" }); put(Widgets.Personne, 8, 12, 7, 2, new[] { "qui", "2", "pn", "Léa" });
                put(Widgets.Personne, 8, 14, 5, 2, null); put(Widgets.Salon, 15, 12, 3, 2, null);
                put(Widgets.Groupe, 18, 12, 6, 10, new[] { "items", Groups.Format(Groups.Preset("Vocal")) });
                layout = l;
                ApplyLayout();
                return;
            }
            if (mode == 5)
            {
                // apparence : couleurs, cadres, logos, musique en cours
                l = Blocks.Normalize(null);
                foreach (var z in l.Where(x => Blocks.OnGrid(x.Id))) z.Hidden = true;
                put(Widgets.Morceau, 0, 0, 9, 6, new[] { "btn", "1", "app", "1", "lkcadre", "spotify", "lkep", "2", "lklogo", "spotify", "lktaille", "p" });
                put(Widgets.Morceau, 9, 0, 7, 4, new[] { "al", "g", "temps", "0", "cbx", "#FF8800" });
                put(Widgets.Logo, 16, 0, 2, 4, new[] { "lklogo", "discord" });
                put(Widgets.Act, 18, 0, 2, 4, new[] { "a", "micro", "lklogo", "discord", "lkcadre", "discord", "lkep", "2" });
                put(Widgets.Act, 20, 0, 2, 4, new[] { "a", "casque", "lklogo", "discord", "coulx", "#5865F2" });
                put(Widgets.Act, 22, 0, 2, 4, new[] { "a", "mutegen", "lkpos", "bg", "lklogo", "discord", "lktaille", "g" });
                put(Widgets.Heure, 9, 4, 4, 3, new[] { "lkfondx", "#3B1D5E", "lkcadre", "violet", "lkep", "3" });
                put(Widgets.Mesure, 13, 4, 3, 3, new[] { "m", "ping", "lkfond", "0", "lkcadre", "0" });
                put(Widgets.Mesure, 16, 4, 3, 3, new[] { "m", "gpuc", "lkfond", "noir", "lkcadre", "orange", "lkep", "2" });
                put(Widgets.Logo, 19, 4, 2, 3, new[] { "lklogo", "spotify" });
                put(Widgets.Texte, 0, 6, 9, 2, new[] { "nom", "Discord", "lkfond", "discord", "lkcadre", "0" });
                put(Widgets.Groupe, 0, 8, 5, 6, new[] { "items", Groups.Format(Groups.Preset("Volume")) });
                put(Widgets.Groupe, 5, 8, 4, 4, new[] { "items", Groups.Format(Groups.Preset("Volume")) });
                put(Widgets.Groupe, 9, 8, 3, 3, new[] { "items", Groups.Format(Groups.Preset("Volume")) });
                put(Widgets.VolGen, 12, 8, 6, 2, new string[0]);
                put(Widgets.VolApp, 12, 10, 3, 2, new string[0]);
                put(Widgets.Meteo, 0, 14, 8, 6, new[] { "ville", "Lille", "jours", "5" }); put(Widgets.Meteo, 8, 14, 4, 4, new[] { "ville", "Lille", "jours", "3" }); put(Widgets.Meteo, 12, 14, 4, 3, new[] { "ville", "Lille" });
                put(Widgets.Note, 16, 12, 8, 6, new[] { "note", "x" }); put(Widgets.Morceau, 16, 18, 8, 3, new[] { "poch", "0" }); put(Widgets.Morceau, 12, 17, 4, 4, new string[0]);
                layout = l;
                ApplyLayout();
                return;
            }
            if (mode == 0 || mode == 4) return;
            palFamily = mode == 1 ? "a:Capture" : mode == 3 ? "w:Groupes" : "w:Temps";
            if (!editing) ToggleEdit(); else ApplyLayout();
            if (mode == 2) ShowWidgetOptions(layout.First(x => Widgets.Get(x, "a") == Acts.Chain));
            if (mode == 3) ShowGroupEditor(layout.First(x => Blocks.KindOf(x.Id) == Widgets.Groupe));
        }

        // ===================== Ce que chaque bloc affiche =====================

        readonly Dictionary<string, List<FrameworkElement>> partViews = new Dictionary<string, List<FrameworkElement>>();

        bool PartOn(string key) { return config.PartsOff == null || !config.PartsOff.Contains(key); }

        /// <summary>Un morceau d'un bloc qu'on peut cacher depuis « Personnaliser ». Son enveloppe se cache sans toucher à ce que le bloc fait de lui.</summary>
        FrameworkElement Part(string key, UIElement el)
        {
            var w = new Border { Child = el, Visibility = PartOn(key) ? Visibility.Visible : Visibility.Collapsed };
            List<FrameworkElement> l;
            if (!partViews.TryGetValue(key, out l)) partViews[key] = l = new List<FrameworkElement>();
            l.Add(w);
            return w;
        }

        void ApplyParts()
        {
            foreach (var kv in partViews)
                foreach (var w in kv.Value) w.Visibility = PartOn(kv.Key) ? Visibility.Visible : Visibility.Collapsed;
            if (lastServers != null) ShowServers(lastServers);
            RenderDispos();
        }

        // ---------- annuler et rétablir (gardé jusqu'à la fermeture de MyDashboard, 30 changements au plus)

        class LayoutStep { public string Key, Theme; public bool WithTheme; public List<BlockPlace> Blocks; }     // WithTheme : le changement touchait aussi le thème de la disposition
        readonly List<LayoutStep> undone = new List<LayoutStep>(), redone = new List<LayoutStep>();

        static string Sig(List<BlockPlace> l) { return new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(Blocks.Copy(l)); }

        bool CanStep(List<LayoutStep> l) { return l.Any(x => Pages.Exists(config, x.Key)); }

        /// <summary>Reprend la dernière disposition de « from » et garde celle du moment dans « to ».</summary>
        void StepLayout(List<LayoutStep> from, List<LayoutStep> to)
        {
            int i = from.FindLastIndex(x => Pages.Exists(config, x.Key));
            if (i < 0) return;
            var step = from[i];
            from.RemoveAt(i);
            to.Add(new LayoutStep { Key = step.Key, Blocks = Pages.Load(config, step.Key), WithTheme = step.WithTheme, Theme = Pages.ThemeOf(config, step.Key) });
            Pages.Store(config, step.Key, step.Blocks);
            if (step.WithTheme) Pages.SetTheme(config, step.Key, step.Theme);
            SaveConfig();
            GoPage(step.Key);   // on voit ce qui vient de changer, même si c'était sur une autre page
        }

        /// <summary>Pour les tests : vider le tableau, annuler, rétablir.</summary>
        public void TestClear() { ClearLayout(); }
        public void TestUndo() { StepLayout(undone, redone); }
        public void TestRedo() { StepLayout(redone, undone); }

        /// <summary>« remember » : pouvoir revenir en arrière même hors de « Organiser » (une disposition enregistrée qu'on applique).</summary>
        void SaveLayout(bool remember = false)
        {
            if ((editing || remember) && !sameStep)
            {
                var old = Pages.Load(config, layoutKey);
                if (Sig(old) != Sig(layout))
                {
                    undone.Add(new LayoutStep { Key = layoutKey, Blocks = old });
                    if (undone.Count > 30) undone.RemoveAt(0);
                    redone.Clear();
                }
            }
            Pages.Store(config, layoutKey, layout);
            SaveConfig();
        }

        // ===================== Widget « Dispositions » =====================

        WrapPanel disposRow;
        TextBlock disposNote;

        UIElement BuildDisposPanel()
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.SectionTitle("DISPOSITIONS"));
            disposRow = new WrapPanel { Margin = new Thickness(0, 0, -6, -6) };
            sp.Children.Add(disposRow);
            disposNote = Note();
            sp.Children.Add(disposNote);
            return Ui.Card(sp);
        }

        void RenderDispos()
        {
            if (disposRow == null) return;
            disposRow.Children.Clear();
            var list = Pages.Keys(config, false).Where(k => !config.DispoHidden.Contains(k)).ToList();
            foreach (var k in list)
            {
                string key = k;
                disposRow.Children.Add(Chip(Pages.Name(config, key), () => { if (key != layoutKey) GoPage(key); }, key == layoutKey, "Afficher cette disposition"));
            }
            Say(disposNote, config.Pages.Count > 0 ? null : "Une seule disposition pour l'instant. « Organiser », puis « + » à côté des onglets.", false);
        }

        // ===================== Mode « Organiser » =====================

        bool editing;
        TextBlock editNote;

        public void ToggleEdit()
        {
            editing = !editing;
            tabNaming = null;
            savedMark.Text = "";
            overlay.Visibility = Visibility.Collapsed;
            editPanel.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
            pickGame = false;
            if (editing) { BuildPreview(); ApplyLayout(); RenderTabs(); }
            else
            {
                foreach (var h in previewHosts.Values) h.Child = null;
                if (autoKey == null && manualKey == Pages.Game) manualKey = null;   // « en jeu » rangée hors partie : on revient à la page d'avant
                LoadLayout();
            }
        }

        /// <summary>
        /// L'aperçu de l'éditeur : un second tableau rempli d'exemples (vocal avec des gens, partie en cours, serveurs…) prête ses blocs,
        /// pour voir à quoi chaque widget ressemble vraiment à la taille choisie. Il travaille sur une copie des réglages : rien de réel n'est touché.
        /// </summary>
        void BuildPreview()
        {
            if (still) return;
            try
            {
                var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                var copy = ser.Deserialize<Config>(ser.Serialize(config));
                var demo = new RegieBoard(copy, true);
                foreach (var kv in previewHosts) if (!Blocks.IsWidget(kv.Key) && demo.slots.ContainsKey(kv.Key)) kv.Value.Child = demo.Detach(kv.Key);
            }
            catch { foreach (var h in previewHosts.Values) h.Child = null; }
            ApplyTheme();   // la copie a posé les couleurs de sa page à elle
        }

        // ---------------------------------------------------------------- le panneau de l'éditeur

        FrameworkElement BuildEditPanel()
        {
            editBar = new StackPanel();
            var sv = new ScrollViewer { Content = editBar, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Padding = new Thickness(14, 0, 8, 8) };
            var dock = new DockPanel();
            var head = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.SizeAll, ToolTip = "Tirer pour déplacer ce panneau" };
            var done = Mini("Terminé", ToggleEdit, true);
            done.Margin = new Thickness(6, 8, 10, 8); done.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(done, Dock.Right); head.Children.Add(done);
            Border fold = null;
            fold = Mini("Replier", () =>
            {
                editFolded = !editFolded;
                sv.Visibility = editFolded ? Visibility.Collapsed : Visibility.Visible;
                ((TextBlock)fold.Child).Text = editFolded ? "Déplier" : "Replier";
            }, false, "Ne garder que cette barre, pour voir tout le tableau");
            fold.Margin = new Thickness(0, 8, 0, 8); fold.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(fold, Dock.Right); head.Children.Add(fold);
            var title = Ui.Label("Organiser", 14, Ui.Text, FontWeights.SemiBold);
            title.Margin = new Thickness(14, 0, 0, 0); title.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(title, Dock.Left);
            head.Children.Add(title);
            savedMark = Ui.Label("", 11.5, Ui.Faint, FontWeights.Normal);
            savedMark.Margin = new Thickness(10, 1, 4, 0); savedMark.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(savedMark);
            DockPanel.SetDock(head, Dock.Top);
            dock.Children.Add(head); dock.Children.Add(sv);
            editPanel = new Border
            {
                Width = 372, Background = Ui.Raised, BorderBrush = Ui.Accent, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(14), Child = dock,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 52, 8, 0), Visibility = Visibility.Collapsed,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Opacity = 0.55 }
            };
            Grid.SetRowSpan(editPanel, 3);
            Point grab = new Point();
            head.MouseLeftButtonDown += (s, e) => { grab = e.GetPosition(editPanel); head.CaptureMouse(); e.Handled = true; };
            head.MouseMove += (s, e) =>
            {
                if (!head.IsMouseCaptured) return;
                var at = e.GetPosition(this);
                MoveEditPanel(at.X - grab.X, at.Y - grab.Y);
            };
            head.MouseLeftButtonUp += (s, e) => head.ReleaseMouseCapture();
            SizeChanged += (s, e) =>
            {
                sv.MaxHeight = Math.Max(160, ActualHeight - 130);
                if (editPanel.HorizontalAlignment == HorizontalAlignment.Left) MoveEditPanel(editPanel.Margin.Left, editPanel.Margin.Top);   // écran plus petit : il reste dedans
            };
            return editPanel;
        }

        void MoveEditPanel(double x, double y)
        {
            editPanel.HorizontalAlignment = HorizontalAlignment.Left;
            editPanel.Margin = new Thickness(Math.Max(0, Math.Min(Math.Max(0, ActualWidth - editPanel.Width), x)), Math.Max(0, Math.Min(Math.Max(0, ActualHeight - 48), y)), 0, 0);
        }

        /// <summary>Ce point du tableau est-il caché par le panneau ? (on n'y pose rien)</summary>
        bool UnderPanel(Point at)
        {
            if (editPanel == null || !editPanel.IsVisible) return false;
            var p = board.TranslatePoint(at, editPanel);
            return p.X >= 0 && p.Y >= 0 && p.X <= editPanel.ActualWidth && p.Y <= editPanel.ActualHeight;
        }

        string palSearch = "";
        WrapPanel palFams, palActs, palHost;

        /// <summary>Sans majuscules ni accents : « Température » se trouve en tapant « temperature ».</summary>
        public static string Fold(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in (s ?? "").Normalize(System.Text.NormalizationForm.FormD))
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
            return sb.ToString().Trim();
        }

        /// <summary>Les widgets et les boutons qui répondent à une recherche : chaque mot doit être dans le nom, la famille ou l'explication. Les noms d'abord.</summary>
        public static List<PalItem> SearchPalette(string text)
        {
            var words = Fold(text).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return new List<PalItem>();
            return Widgets.Palette().Concat(Acts.Palette())
                .Where(it => { string all = Fold(it.Title + " " + it.Family + " " + it.Tip); return words.All(all.Contains); })
                .OrderBy(it => { string n = Fold(it.Title); return words.All(n.Contains) ? 0 : 1; }).ToList();
        }

        /// <summary>La palette : les familles, ou ce que la recherche trouve.</summary>
        void RenderPalette()
        {
            palFams.Children.Clear(); palActs.Children.Clear(); palHost.Children.Clear();
            bool search = Fold(palSearch).Length > 0;
            Action<WrapPanel, string, string, string> family = (row, key, name, tip) =>
            {
                var c = Mini(name, () => { palFamily = key; if (search) { palSearch = ""; RenderEditBar(null); } else RenderPalette(); }, !search && palFamily == key, tip);
                c.Margin = new Thickness(0, 0, 5, 5);
                row.Children.Add(c);
            };
            family(palFams, "blocs", "Grands blocs", "Les blocs d'origine : vocal, streams, volume, serveurs…");
            foreach (var fam in Widgets.Families.Skip(1)) family(palFams, "w:" + fam, fam, null);
            foreach (var fam in Acts.Families) family(palActs, "a:" + fam, fam, "Des boutons d'action à poser un par un");
            var big = layout.Where(x => Blocks.OnGrid(x.Id) && !Blocks.IsWidget(x.Id));
            if (search)
            {
                string f = Fold(palSearch);
                foreach (var place in big.Where(x => Fold(Blocks.Title(x.Id)).Contains(f))) palHost.Children.Add(PaletteChip(place.Id, !place.Hidden && place.W > 0));
                foreach (var it in SearchPalette(palSearch).Take(40)) palHost.Children.Add(PaletteItemChip(it));
                SearchElsewhere(palHost, palSearch);
                if (palHost.Children.Count == 0) palHost.Children.Add(new TextBlock { Text = "Rien de ce nom. Essaie un mot plus court.", Foreground = Ui.Faint, FontSize = 12, Margin = new Thickness(0, 2, 0, 8) });
            }
            else if (palFamily == "blocs") foreach (var place in big) palHost.Children.Add(PaletteChip(place.Id, !place.Hidden && place.W > 0));
            else
            {
                string name = palFamily.Substring(2);
                foreach (var it in (palFamily.StartsWith("a:") ? Acts.Palette() : Widgets.Palette()).Where(x => x.Family == name)) palHost.Children.Add(PaletteItemChip(it));
            }
        }

        static TextBlock PanelTitle(string text)
        {
            var t = Ui.Label(text, 11.5, Ui.Faint, FontWeights.SemiBold);
            t.Margin = new Thickness(0, 8, 0, 6);
            return t;
        }

        void RenderEditBar(string problem)
        {
            if (holdPanel) { PaintPicked(); return; }      // on est en train d'écrire dans un champ du panneau
            editBar.Children.Clear();
            var sp = editBar;
            var tabs = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 6) };
            string[] names = { "Widgets", "Personnaliser", "Disposition" }, tips = { "Ajouter des widgets et des boutons", "Couleurs, cadres, textes, images, formes, thème", "L'onglet ouvert, les tableaux tout prêts, le partage" };
            for (int i = 0; i < names.Length; i++)
            {
                int at = i;
                var t = Chip(names[i], () => { panelTab = at; RenderEditBar(null); }, panelTab == i, tips[i]);
                t.Margin = new Thickness(0, 0, 4, 0);
                ((FrameworkElement)t.Child).HorizontalAlignment = HorizontalAlignment.Center;
                tabs.Children.Add(t);
            }
            sp.Children.Add(tabs);
            if (CanStep(undone) || CanStep(redone))
            {
                var steps = new WrapPanel();
                if (CanStep(undone)) steps.Children.Add(Chip("Annuler", () => StepLayout(undone, redone), false, "Ctrl+Z. Revient à avant le dernier changement"));
                if (CanStep(redone)) steps.Children.Add(Chip("Rétablir", () => StepLayout(redone, undone), false, "Ctrl+Y. Refait le changement annulé"));
                sp.Children.Add(steps);
            }
            editNote = Note();
            editNote.Margin = new Thickness(0, 0, 0, 6);
            sp.Children.Add(editNote);
            Say(editNote, problem, true);
            pickBar = null;
            if (panelTab == 1) { PaintPicked(); RenderStyleTools(sp); return; }
            pickBar = new StackPanel();
            sp.Children.Add(pickBar);
            PaintPicked();
            if (panelTab == 0) RenderWidgetTools(sp); else RenderLayoutTools(sp);
        }

        void RenderWidgetTools(StackPanel sp)
        {
            sp.Children.Add(new TextBlock
            {
                Text = "Glisse un widget d'ici vers le tableau. Sur le tableau : clique pour choisir, glisse pour déplacer (sur un autre, ils échangent leur place ; sur plusieurs, ils se poussent), "
                     + "tire un bord ou un coin pour la taille, Ctrl + clic pour en choisir plusieurs.",
                TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12, Margin = new Thickness(0, 0, 0, 8)
            });

            // --- la palette : tous les widgets ; ceux qui ne sont pas sur le tableau se glissent dessus
            var find = SmallBox(330, "Chercher un widget, un bouton ou un réglage");
            find.Text = palSearch;
            var hintedFind = Hinted(find, "Chercher : volume, clip, météo…");
            if (palSearch.Length > 0) hintedFind.Children[1].Visibility = Visibility.Collapsed;
            find.TextChanged += (s, e) => { palSearch = find.Text; RenderPalette(); };
            sp.Children.Add(hintedFind);
            palFams = new WrapPanel(); palActs = new WrapPanel(); palHost = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            sp.Children.Add(PanelTitle("Widgets")); sp.Children.Add(palFams);
            sp.Children.Add(PanelTitle("Boutons")); sp.Children.Add(palActs);
            sp.Children.Add(new Border { Height = 1, Background = Ui.PanelLine, Margin = new Thickness(0, 6, 0, 2) });
            sp.Children.Add(palHost);
            RenderPalette();
        }

        void RenderLayoutTools(StackPanel sp)
        {
            RenderPageTools(sp);
            RenderBoardTools(sp);

            // --- le reste
            var row = new WrapPanel();
            sp.Children.Add(PanelTitle("Tableau"));
            bool alerts = Blocks.Shown(layout, Blocks.Alertes);
            row.Children.Add(Chip("Remplir les trous", FillBoard, true, "Les widgets s'agrandissent pour occuper les cases vides, les petits d'abord"));
            row.Children.Add(Chip(alerts ? "✓ Alertes en bas" : "Alertes en bas", () => { Blocks.Find(layout, Blocks.Alertes).Hidden = alerts; SaveLayout(); ApplyLayout(); RefreshAlerts(); }, false, "La bande des alertes des autres outils, en bas du tableau"));
            row.Children.Add(Chip(config.TabsOff ? "Onglets en haut" : "✓ Onglets en haut", () => { config.TabsOff = !config.TabsOff; SaveConfig(); RenderEditBar(null); }, false, "Les onglets des dispositions hors de « Organiser », s'il y en a plusieurs. Sans eux : le bloc « Dispositions » ou un bouton « Ouvrir une disposition »"));
            row.Children.Add(Chip("Sauvegardes…", ShowCopies, false, "Revenir au tableau d'hier ou d'un autre jour"));
            row.Children.Add(Chip("Notifications…", () => OpenSettingsTab("Notifications"), false, "Où les messages apparaissent, et de quel côté ils arrivent"));
            row.Children.Add(ConfirmChip("Tout enlever", "Tout enlever ? Reclique", ClearLayout, "Vide le tableau, pour le refaire en glissant les widgets un par un"));
            row.Children.Add(ConfirmChip("Disposition d'origine", "Tout remettre ? Reclique", ResetLayout, "Remet tous les blocs à leur place de départ"));
            sp.Children.Add(row);
        }

        void ShowBlock(string id)
        {
            bool ok = Blocks.Show(layout, id);
            if (ok) SaveLayout();
            ApplyLayout();
            if (!ok) { RenderEditBar("Plus de place pour « " + Blocks.Title(id) + " » : rétrécis ou enlève un autre bloc d'abord."); return; }
            RefreshServers(); RefreshAlerts(); RefreshMusic(); RenderMessages();
        }

        void HideBlock(string id)
        {
            var b = Blocks.Find(layout, id);
            if (b == null) return;
            if (Blocks.IsWidget(id)) Blocks.Remove(layout, id);   // un petit widget enlevé disparaît : la palette en redonne un neuf
            else b.Hidden = true;
            SaveLayout();
            ApplyLayout();
        }

        void ClearLayout()
        {
            layout.RemoveAll(x => Blocks.IsWidget(x.Id));
            foreach (var b in layout.Where(x => Blocks.OnGrid(x.Id))) b.Hidden = true;
            SaveLayout();
            ApplyLayout();
        }

        void ResetLayout()
        {
            layout = layoutIsGame ? Blocks.GameDefault() : Blocks.Normalize(null);
            SaveLayout();
            ApplyLayout();
        }

        /// <summary>Le quadrillage, visible seulement pendant « Organiser ».</summary>
        void DrawCells()
        {
            if (cells == null)
            {
                if (!editing) return;
                cells = new CellGrid { IsHitTestVisible = false, Opacity = 0.55 };
                Grid.SetColumnSpan(cells, Blocks.Cols); Grid.SetRowSpan(cells, Blocks.Rows);
                Panel.SetZIndex(cells, -1);
                board.Children.Add(cells);
            }
            cells.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Les 576 cases dessinées d'un coup (un élément par case rendait l'éditeur lourd).</summary>
        class CellGrid : FrameworkElement
        {
            protected override void OnRender(DrawingContext dc)
            {
                double cw = ActualWidth / Blocks.Cols, ch = ActualHeight / Blocks.Rows;
                if (cw < 4 || ch < 4) return;
                var pen = new Pen(Ui.PanelLine, 1);
                for (int y = 0; y < Blocks.Rows; y++)
                    for (int x = 0; x < Blocks.Cols; x++) dc.DrawRoundedRectangle(null, pen, new Rect(x * cw + 1.5, y * ch + 1.5, cw - 3, ch - 3), 3, 3);
            }
        }

        void ShowGhost(int x, int y, int w, int h, bool ok)
        {
            var c = ok ? Color.FromRgb(0x34, 0xD3, 0x99) : Color.FromRgb(0xEF, 0x44, 0x44);
            ghost.BorderBrush = new SolidColorBrush(c);
            ghost.Background = new SolidColorBrush(Color.FromArgb(0x38, c.R, c.G, c.B));
            Grid.SetColumn(ghost, x); Grid.SetColumnSpan(ghost, w); Grid.SetRow(ghost, y); Grid.SetRowSpan(ghost, h);
            ghost.Visibility = Visibility.Visible;
        }

        // ---------------------------------------------------------------- la palette : glisser un widget sur la grille

        string palId;
        string palFamily = "blocs";
        bool palMoved, palOk;
        int palX, palY, palW, palH;

        /// <summary>Un widget de la palette tel qu'il sera sur le tableau, avec des valeurs d'exemple. Null s'il n'a rien à montrer d'avance.</summary>
        public FrameworkElement Preview(PalItem it)
        {
            var d = Widgets.Def(it.Kind);
            if (d == null || it.Kind == Widgets.Stream || it.Kind == Widgets.Mur) return null;   // ceux-là copient une vraie fenêtre
            var b = new BlockPlace { Id = it.Kind + "#apercu", W = d.W, H = d.H, Opt = new Dictionary<string, string>(it.Opt) };
            try
            {
                var w = BuildWidgetCore(b);
                ApplyLook(w); React(w);
                if (w.Demo != null) w.Demo(); else if (w.Tick != null) w.Tick();
                double cw = board.ActualWidth > 0 ? board.ActualWidth / Blocks.Cols : 60, ch = board.ActualHeight > 0 ? board.ActualHeight / Blocks.Rows : 36;
                var view = w.View;
                view.Width = d.W * cw; view.Height = d.H * ch; view.IsHitTestVisible = false; view.ToolTip = null;
                return new Viewbox { Child = view, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, MaxWidth = 340, MaxHeight = 230, HorizontalAlignment = HorizontalAlignment.Left };
            }
            catch { return null; }
            finally { actPress.Remove(b.Id); groupKids.Remove(b.Id); }
        }

        /// <summary>L'infobulle d'un élément de la palette : son aperçu et ce qu'il fait. Dessinée seulement au survol.</summary>
        ToolTip PreviewTip(FrameworkElement owner, PalItem it, string how)
        {
            var tip = new ToolTip { Placement = System.Windows.Controls.Primitives.PlacementMode.Left, HorizontalOffset = -8 };
            tip.SetResourceReference(StyleProperty, typeof(ToolTip));
            owner.ToolTipOpening += (s, e) => { tip.Content = PreviewBox(it, how); };
            tip.Closed += (s, e) => { tip.Content = " "; };   // un aperçu animé ne tourne pas dans le vide
            tip.Content = " ";
            ToolTipService.SetInitialShowDelay(owner, 250); ToolTipService.SetShowDuration(owner, 60000);
            return tip;
        }

        public StackPanel PreviewBox(PalItem it, string how)
        {
            var sp = new StackPanel { MaxWidth = 340 };
            var view = Preview(it);
            if (view != null) { view.Margin = new Thickness(0, 4, 0, 10); sp.Children.Add(view); }
            sp.Children.Add(Ui.Label(it.Title, 13, Ui.Text, FontWeights.SemiBold));
            foreach (var line in new[] { it.Tip, how })
                if (!string.IsNullOrEmpty(line)) sp.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap, Foreground = line == how ? Ui.Faint : Ui.Dim, FontSize = 12, Margin = new Thickness(0, 3, 0, 0) });
            return sp;
        }

        /// <summary>Un widget de la palette : chaque clic ou glisser en pose un nouvel exemplaire.</summary>
        FrameworkElement PaletteItemChip(PalItem it)
        {
            var t = Ui.Label("+ " + it.Title, 12, Ui.Text, FontWeights.SemiBold);
            t.Margin = new Thickness(10, 5, 10, 5);
            var chip = new Border
            {
                Background = Ui.Hover, BorderBrush = Ui.Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 6, 6), Child = t, Cursor = Cursors.Hand
            };
            chip.ToolTip = PreviewTip(chip, it, "Glisse-le sur le tableau, ou clique pour le poser à la première place libre.");
            string temp = null;
            chip.MouseLeftButtonDown += (s, e) =>
            {
                var made = Blocks.Add(layout, it.Kind, it.Opt);
                e.Handled = true;
                if (made == null) { RenderEditBar("Soixante widgets au plus : enlèves-en un d'abord."); return; }
                temp = made.Id; palId = temp; palMoved = false; palOk = false;
                chip.CaptureMouse();
            };
            chip.MouseMove += (s, e) => { if (temp != null && palId == temp && chip.IsMouseCaptured) PaletteTo(temp, e.GetPosition(board)); };
            chip.MouseLeftButtonUp += (s, e) =>
            {
                if (temp == null || palId != temp) return;
                string id = temp;
                bool moved = palMoved, ok = palOk;
                int x = palX, y = palY, w = palW, h = palH;
                palId = null; temp = null;         // avant de lâcher la souris : sinon la perte de capture annule tout
                chip.ReleaseMouseCapture();
                ghost.Visibility = Visibility.Collapsed;
                e.Handled = true;
                bool placed = moved ? ok && Blocks.PlaceAt(layout, id, x, y, w, h) : Blocks.Show(layout, id);
                if (!placed)
                {
                    Blocks.Remove(layout, id);
                    if (!moved) RenderEditBar("Plus de place sur le tableau : rétrécis ou enlève un bloc d'abord.");
                    return;
                }
                SaveLayout(); ApplyLayout();
                var place = Blocks.Find(layout, id);
                if (place != null && NeedsSetup(place)) ShowWidgetOptions(place);   // il lui manque un réglage (quel serveur, quel texte…)
            };
            chip.LostMouseCapture += (s, e) =>
            {
                if (temp == null || palId != temp) return;
                Blocks.Remove(layout, temp);
                palId = null; temp = null; ghost.Visibility = Visibility.Collapsed;
            };
            return chip;
        }

        FrameworkElement PaletteChip(string id, bool placed)
        {
            var t = Ui.Label((placed ? "✓ " : "+ ") + Blocks.Title(id), 12, placed ? Ui.Faint : Ui.Text, FontWeights.SemiBold);
            t.Margin = new Thickness(10, 5, 10, 5);
            var chip = new Border
            {
                Background = placed ? Brushes.Transparent : Ui.Hover, BorderBrush = placed ? Ui.PanelLine : Ui.Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 6, 6), Child = t, Cursor = placed ? Cursors.Arrow : Cursors.Hand,
                ToolTip = placed ? "Déjà sur le tableau (sa croix l'enlève)" : "Glisse-le sur le tableau, ou clique pour le poser à la première place libre"
            };
            if (placed) return chip;
            chip.MouseLeftButtonDown += (s, e) => { palId = id; palMoved = false; palOk = false; chip.CaptureMouse(); e.Handled = true; };
            chip.MouseMove += (s, e) => { if (palId == id && chip.IsMouseCaptured) PaletteTo(id, e.GetPosition(board)); };
            chip.MouseLeftButtonUp += (s, e) =>
            {
                if (palId != id) return;
                bool moved = palMoved, ok = palOk;
                int x = palX, y = palY, w = palW, h = palH;
                palId = null;                      // avant de lâcher la souris : sinon la perte de capture annule tout
                chip.ReleaseMouseCapture();
                ghost.Visibility = Visibility.Collapsed;
                e.Handled = true;
                if (!moved) { ShowBlock(id); return; }
                if (!ok) return;
                if (Blocks.PlaceAt(layout, id, x, y, w, h)) { SaveLayout(); ApplyLayout(); RefreshServers(); RefreshMusic(); RenderMessages(); }
            };
            chip.LostMouseCapture += (s, e) => { if (palId == id) { palId = null; ghost.Visibility = Visibility.Collapsed; } };
            return chip;
        }

        void PaletteTo(string id, Point at)
        {
            double cw = board.ActualWidth / Blocks.Cols, ch = board.ActualHeight / Blocks.Rows;
            if (cw <= 0 || ch <= 0) return;
            if (UnderPanel(at) || at.X < 0 || at.Y < 0 || at.X >= board.ActualWidth || at.Y >= board.ActualHeight) { palOk = false; ghost.Visibility = Visibility.Collapsed; return; }
            palMoved = true;
            int cx = (int)(at.X / cw), cy = (int)(at.Y / ch);
            var r = Blocks.FitAt(layout, id, cx, cy);
            palOk = r != null;
            if (r != null) { palX = r[0]; palY = r[1]; palW = r[2]; palH = r[3]; ShowGhost(palX, palY, palW, palH, true); }
            else ShowGhost(Math.Min(cx, Blocks.Cols - Blocks.MinW), Math.Min(cy, Blocks.Rows - Blocks.MinH), Blocks.MinW, Blocks.MinH, false);
        }

        // ---------------------------------------------------------------- déplacer et redimensionner à la souris

        string dragId;
        bool dragResize, dragL, dragT, dragR, dragB;   // les bords tirés
        Point dragStart;
        int dragX, dragY, dragW, dragH;      // place au départ
        int candX, candY, candW, candH;      // place visée
        bool candOk, dragMoved;

        Grid MakeCover(string id)
        {
            var cover = new Grid { Visibility = Visibility.Collapsed, Cursor = Cursors.SizeAll };
            var host = new Border { IsHitTestVisible = false };
            previewHosts[id] = host;
            cover.Children.Add(host);
            // une vitre presque invisible : on voit le bloc dessous, mais les clics vont à l'éditeur
            cover.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x10, 0x14, 0x16, 0x28)), BorderBrush = Ui.Accent, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(14) });

            var size = Ui.Label("", 11.5, Brushes.White, FontWeights.SemiBold);
            size.Margin = new Thickness(9, 3, 9, 4);
            coverSizes[id] = size;
            cover.Children.Add(new Border
            {
                Background = Ui.Accent, CornerRadius = new CornerRadius(0, 10, 0, 13), Child = size, IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom
            });

            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            Border gear = null;
            if (Parts.For(id).Count > 0 || id == Blocks.Dispos || Blocks.IsWidget(id))
            {
                gear = Ui.IconButton("", () => ShowBlockOptions(id), Blocks.KindOf(id) == Widgets.Groupe ? "Ouvrir le groupe : ranger ce qu'il contient" : Blocks.IsWidget(id) ? "Régler ce widget" : "Personnaliser : choisir ce que ce bloc affiche");
                gear.Cursor = Cursors.Hand;
                tools.Children.Add(gear);
            }
            var hide = Ui.IconButton("", () => HideBlock(id), "Enlever ce bloc du tableau");
            hide.Cursor = Cursors.Hand;
            tools.Children.Add(hide);
            var toolBox = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x14, 0x16, 0x28)), CornerRadius = new CornerRadius(0, 13, 0, 10), Child = tools,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.Arrow
            };
            cover.Children.Add(toolBox);

            var grip = new Border
            {
                Width = 26, Height = 26, Background = Ui.Accent, CornerRadius = new CornerRadius(10, 0, 13, 0), Cursor = Cursors.SizeNWSE,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, ToolTip = "Tirer pour changer la taille",
                Child = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            cover.Children.Add(grip);
            if (Blocks.IsWidget(id))
            {
                // un petit widget reste lisible pendant qu'on range : ses outils n'apparaissent qu'au survol
                grip.Width = grip.Height = 20;
                toolBox.Opacity = 0; grip.Opacity = 0;
                cover.MouseEnter += (s, e) => { toolBox.Opacity = 1; grip.Opacity = 1; };
                cover.MouseLeave += (s, e) => { if (dragId != id) { toolBox.Opacity = 0; grip.Opacity = 0; } };
            }

            cover.ContextMenu = new ContextMenu();
            cover.ContextMenuOpening += (s, e) => FillMenu(cover.ContextMenu, id);

            cover.MouseLeftButtonDown += (s, e) =>
            {
                if (Inside(e.OriginalSource as DependencyObject, toolBox)) return;
                e.Handled = true;
                if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) { PickOne(id); return; }
                bool corner = Inside(e.OriginalSource as DependencyObject, grip);
                bool[] side = corner ? new bool[4] : Edges(cover, e.GetPosition(cover));
                StartDrag(id, corner || side.Any(z => z), e.GetPosition(board));
                if (dragResize || !picked.Contains(id)) { picked.Clear(); picked.Add(id); PaintPicked(); }      // agir sur un autre widget oublie la sélection
                if (side.Any(z => z)) { dragL = side[0]; dragT = side[1]; dragR = side[2]; dragB = side[3]; }
                cover.CaptureMouse();
                e.Handled = true;
            };
            cover.MouseMove += (s, e) =>
            {
                if (dragId == id && cover.IsMouseCaptured) { DragTo(e.GetPosition(board)); return; }
                var on = Edges(cover, e.GetPosition(cover));
                cover.Cursor = (on[0] && on[1]) || (on[2] && on[3]) ? Cursors.SizeNWSE : (on[2] && on[1]) || (on[0] && on[3]) ? Cursors.SizeNESW : on[0] || on[2] ? Cursors.SizeWE : on[1] || on[3] ? Cursors.SizeNS : Cursors.SizeAll;
            };
            cover.MouseLeftButtonUp += (s, e) =>
            {
                if (dragId != id) return;
                bool moved = dragMoved;
                EndDrag(true);                 // d'abord poser le bloc : lâcher la souris avant annulait le geste
                cover.ReleaseMouseCapture();
                if (!moved) SelectOnly(id); else PickedChanged();
                e.Handled = true;
            };
            cover.LostMouseCapture += (s, e) => { if (dragId == id) EndDrag(false); };
            return cover;
        }

        // ---------------------------------------------------------------- plusieurs widgets à la fois (Ctrl + clic)

        readonly HashSet<string> picked = new HashSet<string>();
        StackPanel pickBar;

        public void PickOne(string id) { if (!picked.Remove(id)) picked.Add(id); PickedChanged(); }
        void ClearPicked() { if (picked.Count == 0) return; picked.Clear(); PickedChanged(); }

        /// <summary>Le cadre blanc des widgets choisis, et ce qu'on peut en faire dans le panneau.</summary>
        void PaintPicked()
        {
            picked.RemoveWhere(id => !Blocks.Shown(layout, id));
            foreach (var kv in covers)
            {
                var frame = kv.Value.Children.Count > 1 ? kv.Value.Children[1] as Border : null;
                if (frame == null) continue;
                bool on = editing && picked.Contains(kv.Key);
                frame.BorderBrush = on ? Brushes.White : Ui.Accent;
                // dans « Personnaliser », rien ne cache l'allure des éléments
                bool bare = panelTab == 1 && editing;
                frame.BorderThickness = new Thickness(on ? 3 : bare ? 0 : 1.5);
                frame.Background = bare ? Brushes.Transparent : new SolidColorBrush(Color.FromArgb(0x10, 0x14, 0x16, 0x28));
                if (kv.Value.Children.Count > 2) kv.Value.Children[2].Visibility = bare ? Visibility.Collapsed : Visibility.Visible;
            }
            if (pickBar == null) return;
            pickBar.Children.Clear();
            if (picked.Count == 0) return;
            pickBar.Children.Add(PanelTitle(picked.Count == 1 ? "1 choisi : Ctrl + clic pour en ajouter" : picked.Count + " choisis : glisse l'un d'eux, ils suivent"));
            var row = new WrapPanel();
            row.Children.Add(Chip("Personnaliser", () => { panelTab = 1; RenderEditBar(null); }, true, "Couleurs, cadre, texte, image"));
            if (picked.Count > 1) row.Children.Add(Chip("Encadrer ensemble", () => FrameAround(picked.ToArray()), false, "Un cadre autour, avec un titre si tu veux"));
            row.Children.Add(Chip("Enlever du tableau", HidePicked, false, "« Annuler », plus bas, les remet"));
            row.Children.Add(Chip("Ne plus choisir", ClearPicked, false));
            pickBar.Children.Add(row);
            TidyTools(pickBar);
        }

        public void HidePicked()
        {
            foreach (var id in picked.ToList())
            {
                if (Blocks.IsWidget(id)) Blocks.Remove(layout, id);
                else { var b = Blocks.Find(layout, id); if (b != null) b.Hidden = true; }
            }
            picked.Clear();
            SaveLayout(); ApplyLayout();
        }

        bool Together() { return !dragResize && picked.Count > 1 && picked.Contains(dragId); }

        Dictionary<string, string> lookClip;   // l'apparence copiée, à coller sur d'autres widgets

        void FillMenu(ContextMenu menu, string id)
        {
            menu.Items.Clear();
            bool small = Blocks.IsWidget(id);
            MenuAdd(menu, "Personnaliser (couleurs, cadre, texte…)", () => { panelTab = 1; SelectOnly(id); });
            if (Blocks.KindOf(id) != Widgets.Cadre) MenuAdd(menu, small ? "Régler…" : "Choisir ce qu'il affiche…", () => ShowBlockOptions(id), small || Parts.For(id).Count > 0 || id == Blocks.Dispos);
            if (small) MenuAdd(menu, "Dupliquer", () => Duplicate(id));
            MenuAdd(menu, picked.Contains(id) ? "Retirer de la sélection" : "Ajouter à la sélection (Ctrl + clic)", () => PickOne(id));
            menu.Items.Add(new Separator());
            MenuAdd(menu, "Copier le style", () => CopyLook(id));
            MenuAdd(menu, "Coller le style", () => PasteLook(new[] { id }), lookClip != null);
            MenuAdd(menu, "Coller le style sur tout le tableau", () => PasteLook(Blocks.Placed(layout).Where(x => !Blocks.Back(x)).Select(x => x.Id).ToArray()), lookClip != null);
            menu.Items.Add(new Separator());
            if (Blocks.Decor(id))
            {
                bool behind = Blocks.Back(Blocks.Find(layout, id));
                MenuAdd(menu, behind ? "Mettre avec les autres widgets" : "Mettre derrière les widgets", () => SetBehind(id, !behind));
            }
            if (Blocks.KindOf(id) != Widgets.Cadre) MenuAdd(menu, "Encadrer", () => FrameAround(picked.Contains(id) ? picked.ToArray() : new[] { id }));
            MenuAdd(menu, "Enlever", () => HideBlock(id));
        }

        /// <summary>Un second exemplaire du widget, avec les mêmes réglages, à la première place libre. Rend son identifiant (null s'il n'y a plus de place).</summary>
        public string Duplicate(string id)
        {
            var b = Blocks.Find(layout, id);
            if (b == null || !Blocks.IsWidget(id)) return null;
            var made = Blocks.Add(layout, Blocks.KindOf(id), Groups.CopyOptions(b));
            if (made != null)
            {
                made.W = b.W; made.H = b.H;
                if (Blocks.Back(b)) { made.X = Math.Min(Blocks.Cols - b.W, b.X + 1); made.Y = Math.Min(Blocks.Rows - b.H, b.Y + 1); }
                if (!Blocks.Show(layout, made.Id)) { Blocks.Remove(layout, made.Id); made = null; }
            }
            if (made == null) { RenderEditBar("Plus de place pour un second exemplaire : rétrécis ou enlève un widget d'abord."); return null; }
            SaveLayout(); ApplyLayout();
            return made.Id;
        }

        public void PasteLook(string[] ids) { if (lookClip != null) Restyle(ids, b => Look.Paste(b, lookClip)); }

        static bool Inside(DependencyObject o, DependencyObject parent)
        {
            while (o != null)
            {
                if (o == parent) return true;
                o = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o);
            }
            return false;
        }

        /// <summary>Les bords sous la souris : gauche, haut, droite, bas.</summary>
        static bool[] Edges(FrameworkElement el, Point at)
        {
            double mx = Math.Min(8, el.ActualWidth / 5), my = Math.Min(8, el.ActualHeight / 5);
            return new[] { at.X < mx, at.Y < my, at.X > el.ActualWidth - mx, at.Y > el.ActualHeight - my };
        }

        bool CanPush() { return Blocks.Push(Blocks.Copy(layout), dragId, candX, candY, candW, candH); }

        void StartDrag(string id, bool resize, Point at)
        {
            dragL = dragT = false; dragR = dragB = true;   // le coin ; un autre bord est choisi juste après
            var b = Blocks.Find(layout, id);
            if (b == null) return;
            dragId = id; dragResize = resize; dragStart = at;
            dragX = candX = b.X; dragY = candY = b.Y; dragW = candW = b.W; dragH = candH = b.H;
            candOk = dragMoved = false;
        }

        /// <summary>La souris bouge : la place visée suit, case par case, et le cadre dit si elle est libre.</summary>
        void DragTo(Point at)
        {
            double cw = board.ActualWidth / Blocks.Cols, ch = board.ActualHeight / Blocks.Rows;
            if (cw <= 0 || ch <= 0) return;
            PreviewDrag((int)Math.Round((at.X - dragStart.X) / cw), (int)Math.Round((at.Y - dragStart.Y) / ch));
        }

        void PreviewDrag(int dx, int dy)
        {
            int gx, gy, gw, gh;
            if (dx != 0 || dy != 0) dragMoved = true;
            if (Together())
            {
                var all = Blocks.Placed(layout).Where(b => picked.Contains(b.Id)).ToList();
                gx = all.Min(b => b.X); gy = all.Min(b => b.Y); gw = all.Max(b => b.X + b.W) - gx; gh = all.Max(b => b.Y + b.H) - gy;
                candX = Math.Max(-gx, Math.Min(Blocks.Cols - gx - gw, dx)); candY = Math.Max(-gy, Math.Min(Blocks.Rows - gy - gh, dy));   // ici : le décalage
                candOk = Blocks.MoveMany(Blocks.Copy(layout), picked, candX, candY);
                if (candX == 0 && candY == 0) ghost.Visibility = Visibility.Collapsed; else ShowGhost(gx + candX, gy + candY, gw, gh, candOk);
                return;
            }
            if (dragResize)
            {
                candX = dragX; candY = dragY; candW = dragW; candH = dragH;
                if (dragL) { candX = Math.Max(0, Math.Min(dragX + dragW - Blocks.MinW, dragX + dx)); candW = dragX + dragW - candX; }
                else if (dragR) candW = Math.Max(Blocks.MinW, Math.Min(Blocks.Cols - dragX, dragW + dx));
                if (dragT) { candY = Math.Max(0, Math.Min(dragY + dragH - Blocks.MinH, dragY + dy)); candH = dragY + dragH - candY; }
                else if (dragB) candH = Math.Max(Blocks.MinH, Math.Min(Blocks.Rows - dragY, dragH + dy));
                candOk = (candW != dragW || candH != dragH) && CanPush();
                gx = candX; gy = candY; gw = candW; gh = candH;
            }
            else
            {
                candW = dragW; candH = dragH;
                candX = Math.Max(0, Math.Min(Blocks.Cols - dragW, dragX + dx));
                candY = Math.Max(0, Math.Min(Blocks.Rows - dragH, dragY + dy));
                string other;
                int kind = Blocks.DropKind(layout, dragId, candX, candY, out other);
                candOk = kind != 0 || ((candX != dragX || candY != dragY) && CanPush());   // à cheval sur plusieurs : ils se poussent
                gx = candX; gy = candY; gw = candW; gh = candH;
                if (kind == 2) { var o = Blocks.Find(layout, other); gx = o.X; gy = o.Y; gw = o.W; gh = o.H; }   // échange : le cadre entoure l'autre bloc
            }
            if (candX == dragX && candY == dragY && candW == dragW && candH == dragH) { ghost.Visibility = Visibility.Collapsed; return; }
            ShowGhost(gx, gy, gw, gh, candOk);
        }

        void EndDrag(bool apply)
        {
            string id = dragId;
            bool together = id != null && Together();
            dragId = null;
            ghost.Visibility = Visibility.Collapsed;
            if (id == null || !apply || !candOk) return;
            bool done = together ? Blocks.MoveMany(layout, picked, candX, candY) : (!dragResize && Blocks.MoveTo(layout, id, candX, candY)) || Blocks.Push(layout, id, candX, candY, candW, candH);
            if (!done) return;
            SaveLayout();
            ApplyLayout();
        }

        /// <summary>Pour les tests : le même geste que la souris (appuyer, glisser de dx / dy cases, lâcher), sans souris.</summary>
        public bool TestDrag(string id, bool resize, int dx, int dy, string edges = null)
        {
            string before = LayoutText;
            StartDrag(id, resize, new Point(0, 0));
            if (edges != null) { dragL = edges.Contains("g"); dragT = edges.Contains("h"); dragR = edges.Contains("d"); dragB = edges.Contains("b"); }
            PreviewDrag(dx, dy);
            EndDrag(true);
            return LayoutText != before;
        }

        // ===================== Personnaliser un bloc =====================

        void ShowBlockOptions(string id)
        {
            if (Blocks.IsWidget(id))
            {
                var place = Blocks.Find(layout, id);
                if (place != null) ShowWidgetOptions(place);
                return;
            }
            overlay.Children.Clear();
            var sp = new StackPanel();
            sp.Children.Add(Ui.Label("Personnaliser : " + Blocks.Title(id), 18, Ui.Text, FontWeights.SemiBold));
            sp.Children.Add(new TextBlock
            {
                Text = id == Blocks.Dispos ? "Choisis les dispositions que ce widget propose." : "Choisis ce que ce bloc affiche. Un clic allume ou éteint chaque élément.",
                TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12.5, Margin = new Thickness(0, 6, 0, 12)
            });
            var rows = new List<KeyValuePair<string, string>>();
            List<string> off;
            if (id == Blocks.Dispos)
            {
                off = config.DispoHidden;
                foreach (var k in Pages.Keys(config, false)) rows.Add(new KeyValuePair<string, string>(k, Pages.Name(config, k)));
            }
            else
            {
                off = config.PartsOff;
                foreach (var d in Parts.For(id)) rows.Add(new KeyValuePair<string, string>(d.Key, d.Label));
            }
            foreach (var kv in rows)
            {
                string key = kv.Key;
                bool on = !off.Contains(key);
                var lbl = Ui.Label((on ? "✓  " : "") + kv.Value, 13, on ? Ui.Text : Ui.Faint, FontWeights.Normal);
                lbl.Margin = new Thickness(12, 7, 12, 7);
                var line = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.5), Background = Ui.Bg, BorderBrush = on ? Ui.Accent : Ui.PanelLine, Child = lbl, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 0, 6) };
                line.MouseLeftButtonUp += (s, e) =>
                {
                    if (off.Contains(key)) off.Remove(key); else off.Add(key);
                    SaveConfig();
                    ApplyParts();
                    if (editing) { BuildPreview(); ApplyLayout(); }
                    ShowBlockOptions(id);
                };
                sp.Children.Add(line);
            }
            var close = Ui.TextButton("Fermer", () => overlay.Visibility = Visibility.Collapsed, true);
            close.HorizontalAlignment = HorizontalAlignment.Right; close.Margin = new Thickness(0, 10, 0, 0);
            sp.Children.Add(close);
            overlay.Children.Add(new Border
            {
                Background = Ui.Panel, BorderBrush = Ui.PanelLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(26, 22, 26, 22), Width = 440,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 620 }
            });
            overlay.Visibility = Visibility.Visible;
        }

        public void OpenBlockOptions(string id) { ShowBlockOptions(id); }

        // ===================== Notifications : où elles apparaissent =====================

        public static readonly string[] ToastPlaces = { "En bas à droite", "En bas à gauche", "En haut à droite", "En haut à gauche", "En bas au milieu", "En haut au milieu" };
        public static readonly string[] ToastSides = { "Par la droite", "Par la gauche", "Par le haut", "Par le bas", "Sans glisser" };

        void ApplyToastPlace()
        {
            int p = config.ToastPlace;
            bool top = p == 2 || p == 3 || p == 5, right = p == 0 || p == 2, left = p == 1 || p == 3;
            toasts.VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            toasts.HorizontalAlignment = right ? HorizontalAlignment.Right : left ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            toasts.Margin = new Thickness(left ? 12 : 0, top ? 62 : 0, right ? 12 : 0, top ? 0 : 66);
        }

        /// <summary>D'où part une notification avant de glisser à sa place.</summary>
        TranslateTransform ToastStart()
        {
            switch (config.ToastFrom)
            {
                case 1: return new TranslateTransform(-40, 0);
                case 2: return new TranslateTransform(0, -30);
                case 3: return new TranslateTransform(0, 30);
                case 4: return new TranslateTransform(0, 0);
            }
            return new TranslateTransform(40, 0);
        }

        /// <summary>Réglages : les blocs (leur place se règle sur le tableau, avec « Organiser ») et les notifications.</summary>
        FrameworkElement BuildBlockSettings(StackPanel notes, out Func<bool> auto, out Func<int> toastPlace, out Func<int> toastFrom)
        {
            bool autoOn = config.AutoLayout;
            var host = new StackPanel();
            var title = Ui.SectionTitle("BLOCS DU TABLEAU"); title.Margin = new Thickness(0, 0, 0, 6);
            host.Children.Add(title);
            host.Children.Add(new TextBlock
            {
                Text = "Les blocs se placent comme des widgets : bouton « Organiser » (la grille, en haut du tableau). Tu y glisses les blocs, changes leur taille et choisis ce que chacun affiche. Chaque onglet, en haut, est une disposition à part.",
                TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12, Margin = new Thickness(0, 0, 0, 10)
            });
            var go = Ui.TextButton("Organiser les blocs", () => { overlay.Visibility = Visibility.Collapsed; if (!editing) ToggleEdit(); }, false);
            go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 0, 0, 14);
            host.Children.Add(go);

            var autoLbl = Ui.Label("", 13, Ui.Text, FontWeights.Normal);
            autoLbl.Margin = new Thickness(12, 7, 12, 7);
            var autoBox = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.5), Background = Ui.Bg, Child = autoLbl, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left };
            Action paint = () => { autoLbl.Text = (autoOn ? "✓  " : "") + "Disposition « En jeu » toute faite pendant une partie"; autoBox.BorderBrush = autoOn ? Ui.Accent : Ui.PanelLine; };
            autoBox.MouseLeftButtonUp += (s, e) => { autoOn = !autoOn; paint(); };
            paint();
            host.Children.Add(autoBox);
            host.Children.Add(new TextBlock
            {
                Text = "Allumé, la Régie passe toute seule à « En jeu » quand une partie commence, et revient à la fin. Une de tes dispositions peut aussi s'ouvrir pour un jeu ou pour toute partie : « Organiser », son onglet, puis « + Jeu ».",
                TextWrapping = TextWrapping.Wrap, Foreground = Ui.Faint, FontSize = 11.5, Margin = new Thickness(0, 8, 0, 0)
            });

            var nTitle = Ui.SectionTitle("NOTIFICATIONS"); nTitle.Margin = new Thickness(0, 0, 0, 6);
            notes.Children.Add(nTitle);
            notes.Children.Add(new TextBlock { Text = "Où les messages de Discord et de la Régie apparaissent :", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12, Margin = new Thickness(0, 0, 0, 8) });
            toastPlace = Choice(notes, ToastPlaces, config.ToastPlace);
            notes.Children.Add(new TextBlock { Text = "De quel côté ils arrivent :", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12, Margin = new Thickness(0, 4, 0, 8) });
            toastFrom = Choice(notes, ToastSides, config.ToastFrom);
            auto = () => autoOn;
            return host;
        }
    }
}
