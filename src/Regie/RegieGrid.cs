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
        bool layoutIsGame;          // la disposition affichée est celle « en jeu »
        Grid board;
        StackPanel editBar;
        FrameworkElement streamsCard;
        readonly Dictionary<string, FrameworkElement> blockViews = new Dictionary<string, FrameworkElement>();
        readonly Dictionary<string, Grid> slots = new Dictionary<string, Grid>();
        readonly Dictionary<string, Grid> covers = new Dictionary<string, Grid>();
        readonly Dictionary<string, Border> previewHosts = new Dictionary<string, Border>();
        readonly Dictionary<string, TextBlock> coverSizes = new Dictionary<string, TextBlock>();
        readonly List<UIElement> cellMarks = new List<UIElement>();
        Border ghost;

        /// <summary>Blocs affichés et leur place (pour les tests) : « vocal:0,0,3,4 partie:0,4,3,4 … ».</summary>
        public string LayoutText { get { return Blocks.Text(layout); } }
        public int BlockCount { get { return slots.Count; } }
        public bool Editing { get { return editing; } }

        void BuildBody()
        {
            layout = Blocks.Pick(config.Layout, config.LayoutGame, false, false);
            body = new Grid();
            Grid.SetRow(body, 1);
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            body.RowDefinitions.Add(new RowDefinition());
            editBar = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 10) };
            body.Children.Add(editBar);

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
            SyncWidgets();
            bool preview = editing && !still;
            foreach (var kv in slots)
            {
                var b = Blocks.Find(layout, kv.Key);
                bool shown = b != null && !b.Hidden && b.W > 0;
                bool small = Blocks.IsWidget(kv.Key);
                kv.Value.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
                covers[kv.Key].Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
                // pendant « Organiser », l'aperçu d'exemple remplace le vrai contenu (un petit widget montre lui-même son exemple)
                kv.Value.Children[0].Visibility = preview && !small ? Visibility.Hidden : Visibility.Visible;
                if (!shown) continue;
                Grid.SetColumn(kv.Value, b.X); Grid.SetColumnSpan(kv.Value, b.W);
                Grid.SetRow(kv.Value, b.Y); Grid.SetRowSpan(kv.Value, b.H);
                coverSizes[kv.Key].Text = small ? (b.W >= 4 ? Blocks.TitleOf(b) : "") : Blocks.Title(kv.Key) + "  ·  " + b.W + " × " + b.H;
                covers[kv.Key].ToolTip = small ? Blocks.TitleOf(b) + "  ·  " + b.W + " × " + b.H : null;
            }
            if (alertsStrip != null && !Blocks.Shown(layout, Blocks.Alertes)) alertsStrip.Visibility = Visibility.Collapsed;
            DrawCells();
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

        // ===================== Dispositions « au repos » et « en jeu » =====================

        bool gameLayout;

        /// <summary>Passe à la disposition « en jeu » quand une partie est suivie (si le réglage est allumé), et revient après.</summary>
        void PickLayout(bool inGame)
        {
            if (inGame == gameLayout) return;
            gameLayout = inGame;
            if (!config.AutoLayout || editing) return;   // pendant « Organiser », rien ne bouge tout seul
            LoadLayout(inGame);
        }

        void LoadLayout(bool game)
        {
            layoutIsGame = game && config.AutoLayout;
            layout = Blocks.Pick(config.Layout, config.LayoutGame, config.AutoLayout, game);
            ApplyLayout();
            RefreshServers(); RefreshAlerts(); RefreshMusic(); RenderMessages();
        }

        void SaveLayout()
        {
            if (layoutIsGame) config.LayoutGame = Blocks.Copy(layout); else config.Layout = Blocks.Copy(layout);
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
            var list = Layouts.Visible(config.LayoutPresets, config.DispoHidden);
            foreach (var preset in list)
            {
                var p = preset;
                disposRow.Children.Add(Chip(p.Name, () => ApplyDispo(p), false, "Ranger le tableau comme « " + p.Name + " »"));
            }
            Say(disposNote, list.Count > 0 ? null : "Aucune disposition enregistrée. Bouton « Organiser », puis « Enregistrer cette disposition ».", false);
        }

        /// <summary>Range le tableau comme une disposition enregistrée (elle remplace celle du moment, « au repos » ou « en jeu »).</summary>
        void ApplyDispo(LayoutPreset p)
        {
            if (still || p == null) return;
            layout = Blocks.Normalize(Blocks.Copy(p.Blocks));
            SaveLayout();
            ApplyLayout();
            RefreshServers(); RefreshAlerts(); RefreshMusic(); RenderMessages();
        }

        // ===================== Mode « Organiser » =====================

        bool editing;
        TextBlock editNote;
        bool namingDispo;

        public void ToggleEdit()
        {
            editing = !editing;
            namingDispo = false;
            overlay.Visibility = Visibility.Collapsed;
            editBar.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
            if (editing) { BuildPreview(); ApplyLayout(); }
            else
            {
                foreach (var h in previewHosts.Values) h.Child = null;
                LoadLayout(gameLayout);   // retour à la disposition du moment (en jeu ou au repos)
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
        }

        static FrameworkElement RowLabel(string text)
        {
            var t = Ui.Label(text, 11.5, Ui.Faint, FontWeights.SemiBold);
            t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 10, 6); t.Width = 86;
            return t;
        }

        void RenderEditBar(string problem)
        {
            editBar.Children.Clear();
            var card = new Border { Background = Ui.Panel, BorderBrush = Ui.Accent, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 10, 14, 6) };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = "Glisse un bloc pour le déplacer, tire son coin en bas à droite pour changer sa taille. Lâché sur un autre bloc, ils échangent leur place. "
                     + "La roue d'un bloc le règle, sa croix l'enlève (sur un petit widget, elles apparaissent au survol). Choisis une famille ci-dessous, puis glisse un widget sur le tableau : tu peux poser le même plusieurs fois.",
                TextWrapping = TextWrapping.Wrap, Foreground = Ui.Text, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 8)
            });

            // --- la palette : tous les widgets ; ceux qui ne sont pas sur le tableau se glissent dessus
            var famRow = new WrapPanel();
            famRow.Children.Add(RowLabel("Widgets"));
            famRow.Children.Add(Chip("Grands blocs", () => { palFamily = "blocs"; RenderEditBar(null); }, palFamily == "blocs", "Les blocs d'origine : vocal, streams, volume, serveurs…"));
            foreach (var fam in Widgets.Families.Skip(1))
            {
                string key = "w:" + fam;
                famRow.Children.Add(Chip(fam, () => { palFamily = key; RenderEditBar(null); }, palFamily == key));
            }
            sp.Children.Add(famRow);
            var actRow = new WrapPanel();
            actRow.Children.Add(RowLabel("Boutons"));
            foreach (var fam in Acts.Families)
            {
                string key = "a:" + fam;
                actRow.Children.Add(Chip(fam, () => { palFamily = key; RenderEditBar(null); }, palFamily == key, "Des boutons d'action à poser un par un"));
            }
            sp.Children.Add(actRow);
            var pal = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
            pal.Children.Add(RowLabel(""));
            if (palFamily == "blocs")
                foreach (var place in layout.Where(x => Blocks.OnGrid(x.Id) && !Blocks.IsWidget(x.Id)))
                    pal.Children.Add(PaletteChip(place.Id, !place.Hidden && place.W > 0));
            else
            {
                string name = palFamily.Substring(2);
                var items = palFamily.StartsWith("a:") ? Acts.Palette() : Widgets.Palette();
                foreach (var it in items.Where(x => x.Family == name)) pal.Children.Add(PaletteItemChip(it));
            }
            sp.Children.Add(pal);

            // --- les dispositions enregistrées
            var dis = new WrapPanel();
            dis.Children.Add(RowLabel("Dispositions"));
            foreach (var preset in config.LayoutPresets.ToList())
            {
                var p = preset;
                var inner = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 5, 4, 5) };
                inner.Children.Add(Ui.Label(p.Name, 12, Ui.Text, FontWeights.SemiBold));
                var x = Ui.Glyph("", 9, Ui.Faint);
                x.Margin = new Thickness(8, 1, 4, 0); x.Cursor = Cursors.Hand; x.ToolTip = "Supprimer cette disposition enregistrée"; x.Background = Brushes.Transparent;
                x.MouseLeftButtonDown += (s, e) => e.Handled = true;
                x.MouseLeftButtonUp += (s, e) => { e.Handled = true; config.LayoutPresets.Remove(p); SaveConfig(); RenderDispos(); RenderEditBar(null); };
                inner.Children.Add(x);
                var chip = Ui.Button(inner, () => { layout = Blocks.Normalize(Blocks.Copy(p.Blocks)); SaveLayout(); ApplyLayout(); }, Ui.Hover, Ui.Track, 8);
                chip.Margin = new Thickness(0, 0, 6, 6);
                chip.ToolTip = "Reprendre cette disposition";
                dis.Children.Add(chip);
            }
            if (namingDispo)
            {
                var box = SmallBox(150, "Un nom pour cette disposition, puis Entrée");
                box.MaxLength = 24;
                box.KeyDown += (s, e) =>
                {
                    if (e.Key == Key.Escape) { namingDispo = false; RenderEditBar(null); e.Handled = true; return; }
                    if (e.Key != Key.Enter) return;
                    e.Handled = true;
                    var saved = Layouts.Save(config.LayoutPresets, box.Text, Blocks.Copy(layout));
                    if (saved == null) { RenderEditBar(Layouts.Clean(box.Text).Length == 0 ? "Donne un nom à la disposition." : "Douze dispositions au plus : supprimes-en une d'abord."); return; }
                    namingDispo = false;
                    SaveConfig(); RenderDispos(); RenderEditBar(null);
                };
                var hinted = Hinted(box, "Nom, puis Entrée");
                ((FrameworkElement)hinted).Margin = new Thickness(0, 0, 6, 6);
                dis.Children.Add(hinted);
                WantKeyboard();
                box.Loaded += (s, e) => box.Focus();
            }
            else dis.Children.Add(Chip("+ Enregistrer cette disposition", () => { namingDispo = true; RenderEditBar(null); }, false, "Garde la disposition actuelle sous un nom, pour y revenir d'un clic"));
            sp.Children.Add(dis);

            // --- le reste
            var row = new WrapPanel();
            row.Children.Add(RowLabel("Tableau"));
            if (config.AutoLayout)
            {
                row.Children.Add(Chip("Au repos", () => { if (layoutIsGame) EditOther(false); }, !layoutIsGame, "Disposition hors partie"));
                row.Children.Add(Chip("En jeu", () => { if (!layoutIsGame) EditOther(true); }, layoutIsGame, "Disposition pendant une partie"));
            }
            bool alerts = Blocks.Shown(layout, Blocks.Alertes);
            row.Children.Add(Chip(alerts ? "✓ Alertes en bas" : "Alertes en bas", () => { Blocks.Find(layout, Blocks.Alertes).Hidden = alerts; SaveLayout(); ApplyLayout(); RefreshAlerts(); }, false, "La bande des alertes des autres outils, en bas du tableau"));
            row.Children.Add(Chip("Notifications…", ShowSettings, false, "Où les messages apparaissent, et de quel côté ils arrivent"));
            row.Children.Add(Chip("Tout enlever", ClearLayout, false, "Vide le tableau, pour le refaire en glissant les widgets un par un"));
            row.Children.Add(Chip("Disposition d'origine", ResetLayout, false, "Remet tous les blocs à leur place de départ"));
            row.Children.Add(Chip("Terminé", ToggleEdit, true));
            sp.Children.Add(row);
            editNote = Note();
            editNote.Margin = new Thickness(0, 0, 0, 6);
            sp.Children.Add(editNote);
            Say(editNote, problem, true);
            card.Child = sp;
            editBar.Children.Add(card);
        }

        void EditOther(bool game)
        {
            layoutIsGame = game;
            layout = game ? (config.LayoutGame == null || config.LayoutGame.Count == 0 ? Blocks.GameDefault() : Blocks.Normalize(config.LayoutGame)) : Blocks.Normalize(config.Layout);
            ApplyLayout();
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
            foreach (var m in cellMarks) board.Children.Remove(m);
            cellMarks.Clear();
            if (!editing) return;
            for (int y = 0; y < Blocks.Rows; y++)
                for (int x = 0; x < Blocks.Cols; x++)
                {
                    var m = new Border { BorderBrush = Ui.PanelLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Margin = new Thickness(1), IsHitTestVisible = false, Opacity = 0.55 };
                    Grid.SetColumn(m, x); Grid.SetRow(m, y);
                    Panel.SetZIndex(m, -1);
                    cellMarks.Add(m);
                    board.Children.Add(m);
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

        /// <summary>Un widget de la palette : chaque clic ou glisser en pose un nouvel exemplaire.</summary>
        FrameworkElement PaletteItemChip(PalItem it)
        {
            var t = Ui.Label("+ " + it.Title, 12, Ui.Text, FontWeights.SemiBold);
            t.Margin = new Thickness(10, 5, 10, 5);
            var chip = new Border
            {
                Background = Ui.Hover, BorderBrush = Ui.Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 6, 6), Child = t, Cursor = Cursors.Hand,
                ToolTip = (string.IsNullOrEmpty(it.Tip) ? "" : it.Tip + "\n") + "Glisse-le sur le tableau, ou clique pour le poser à la première place libre."
            };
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
            if (at.X < 0 || at.Y < 0 || at.X >= board.ActualWidth || at.Y >= board.ActualHeight) { palOk = false; ghost.Visibility = Visibility.Collapsed; return; }
            palMoved = true;
            int cx = (int)(at.X / cw), cy = (int)(at.Y / ch);
            var r = Blocks.FitAt(layout, id, cx, cy);
            palOk = r != null;
            if (r != null) { palX = r[0]; palY = r[1]; palW = r[2]; palH = r[3]; ShowGhost(palX, palY, palW, palH, true); }
            else ShowGhost(Math.Min(cx, Blocks.Cols - Blocks.MinW), Math.Min(cy, Blocks.Rows - Blocks.MinH), Blocks.MinW, Blocks.MinH, false);
        }

        // ---------------------------------------------------------------- déplacer et redimensionner à la souris

        string dragId;
        bool dragResize;
        Point dragStart;
        int dragX, dragY, dragW, dragH;      // place au départ
        int candX, candY, candW, candH;      // place visée
        bool candOk;

        Grid MakeCover(string id)
        {
            var cover = new Grid { Visibility = Visibility.Collapsed, Cursor = Cursors.SizeAll };
            var host = new Border { IsHitTestVisible = false };
            previewHosts[id] = host;
            cover.Children.Add(host);
            // une vitre presque invisible : on voit le bloc dessous, mais les clics vont à l'éditeur
            cover.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x30, 0x14, 0x16, 0x28)), BorderBrush = Ui.Accent, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(14) });

            var size = Ui.Label("", 11.5, Brushes.White, FontWeights.SemiBold);
            size.Margin = new Thickness(9, 3, 9, 4);
            coverSizes[id] = size;
            cover.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x4F, 0x55, 0xD8)), CornerRadius = new CornerRadius(0, 10, 0, 13), Child = size, IsHitTestVisible = false,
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

            cover.MouseLeftButtonDown += (s, e) =>
            {
                if (Inside(e.OriginalSource as DependencyObject, toolBox)) return;
                StartDrag(id, Inside(e.OriginalSource as DependencyObject, grip), e.GetPosition(board));
                cover.CaptureMouse();
                e.Handled = true;
            };
            cover.MouseMove += (s, e) => { if (dragId == id && cover.IsMouseCaptured) DragTo(e.GetPosition(board)); };
            cover.MouseLeftButtonUp += (s, e) =>
            {
                if (dragId != id) return;
                EndDrag(true);                 // d'abord poser le bloc : lâcher la souris avant annulait le geste
                cover.ReleaseMouseCapture();
                e.Handled = true;
            };
            cover.LostMouseCapture += (s, e) => { if (dragId == id) EndDrag(false); };
            return cover;
        }

        static bool Inside(DependencyObject o, DependencyObject parent)
        {
            while (o != null)
            {
                if (o == parent) return true;
                o = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o);
            }
            return false;
        }

        void StartDrag(string id, bool resize, Point at)
        {
            var b = Blocks.Find(layout, id);
            if (b == null) return;
            dragId = id; dragResize = resize; dragStart = at;
            dragX = candX = b.X; dragY = candY = b.Y; dragW = candW = b.W; dragH = candH = b.H;
            candOk = false;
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
            if (dragResize)
            {
                candX = dragX; candY = dragY;
                candW = Math.Max(Blocks.MinW, Math.Min(Blocks.Cols - dragX, dragW + dx));
                candH = Math.Max(Blocks.MinH, Math.Min(Blocks.Rows - dragY, dragH + dy));
                candOk = (candW != dragW || candH != dragH) && Blocks.Free(layout, candX, candY, candW, candH, dragId);
                gx = candX; gy = candY; gw = candW; gh = candH;
            }
            else
            {
                candW = dragW; candH = dragH;
                candX = Math.Max(0, Math.Min(Blocks.Cols - dragW, dragX + dx));
                candY = Math.Max(0, Math.Min(Blocks.Rows - dragH, dragY + dy));
                string other;
                int kind = Blocks.DropKind(layout, dragId, candX, candY, out other);
                candOk = kind != 0;
                gx = candX; gy = candY; gw = candW; gh = candH;
                if (kind == 2) { var o = Blocks.Find(layout, other); gx = o.X; gy = o.Y; gw = o.W; gh = o.H; }   // échange : le cadre entoure l'autre bloc
            }
            if (candX == dragX && candY == dragY && candW == dragW && candH == dragH) { ghost.Visibility = Visibility.Collapsed; return; }
            ShowGhost(gx, gy, gw, gh, candOk);
        }

        void EndDrag(bool apply)
        {
            string id = dragId;
            dragId = null;
            ghost.Visibility = Visibility.Collapsed;
            if (id == null || !apply || !candOk) return;
            bool done = dragResize ? Blocks.Resize(layout, id, candW, candH) : Blocks.MoveTo(layout, id, candX, candY);
            if (!done) return;
            SaveLayout();
            ApplyLayout();
        }

        /// <summary>Pour les tests : le même geste que la souris (appuyer, glisser de dx / dy cases, lâcher), sans souris.</summary>
        public bool TestDrag(string id, bool resize, int dx, int dy)
        {
            string before = LayoutText;
            StartDrag(id, resize, new Point(0, 0));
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
                foreach (var p in config.LayoutPresets) rows.Add(new KeyValuePair<string, string>(p.Name, p.Name));
                if (rows.Count == 0) sp.Children.Add(new TextBlock { Text = "Aucune disposition enregistrée pour l'instant.", Foreground = Ui.Faint, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 10) });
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
        FrameworkElement BuildBlockSettings(out Func<bool> auto, out Func<int> toastPlace, out Func<int> toastFrom)
        {
            bool autoOn = config.AutoLayout;
            var host = new StackPanel { Width = 336 };
            var title = Ui.SectionTitle("BLOCS DU TABLEAU"); title.Margin = new Thickness(0, 0, 0, 6);
            host.Children.Add(title);
            host.Children.Add(new TextBlock
            {
                Text = "Les blocs se placent comme des widgets : bouton « Organiser » (la grille, en haut du tableau). Tu y glisses les blocs, changes leur taille, choisis ce que chacun affiche et enregistres des dispositions.",
                TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12, Margin = new Thickness(0, 0, 0, 10)
            });
            var go = Ui.TextButton("Organiser les blocs", () => { overlay.Visibility = Visibility.Collapsed; if (!editing) ToggleEdit(); }, false);
            go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 0, 0, 14);
            host.Children.Add(go);

            var autoLbl = Ui.Label("", 13, Ui.Text, FontWeights.Normal);
            autoLbl.Margin = new Thickness(12, 7, 12, 7);
            var autoBox = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.5), Background = Ui.Bg, Child = autoLbl, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left };
            Action paint = () => { autoLbl.Text = (autoOn ? "✓  " : "") + "Autre disposition pendant une partie"; autoBox.BorderBrush = autoOn ? Ui.Accent : Ui.PanelLine; };
            autoBox.MouseLeftButtonUp += (s, e) => { autoOn = !autoOn; paint(); };
            paint();
            host.Children.Add(autoBox);
            host.Children.Add(new TextBlock
            {
                Text = "Allumé, la Régie passe toute seule à une seconde disposition quand une partie commence, et revient à la fin. Dans « Organiser », tu choisis laquelle tu ranges.",
                TextWrapping = TextWrapping.Wrap, Foreground = Ui.Faint, FontSize = 11.5, Margin = new Thickness(0, 8, 0, 0)
            });

            var nTitle = Ui.SectionTitle("NOTIFICATIONS"); nTitle.Margin = new Thickness(0, 20, 0, 6);
            host.Children.Add(nTitle);
            host.Children.Add(new TextBlock { Text = "Où les messages de Discord et de la Régie apparaissent :", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12, Margin = new Thickness(0, 0, 0, 8) });
            toastPlace = Choice(host, ToastPlaces, config.ToastPlace);
            host.Children.Add(new TextBlock { Text = "De quel côté ils arrivent :", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 12, Margin = new Thickness(0, 4, 0, 8) });
            toastFrom = Choice(host, ToastSides, config.ToastFrom);
            auto = () => autoOn;
            return host;
        }
    }
}
