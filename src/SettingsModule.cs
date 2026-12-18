using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyDashboard
{
    /// <summary>Réglages : pages visibles, mises à jour, à propos.</summary>
    public class SettingsModule : Module
    {
        CarryCard carryCard;
        UninstallCard uninstallCard;
        public UninstallCard UninstallCard { get { var v = View; return uninstallCard; } }
        public CarryCard CarryCard { get { var v = View; return carryCard; } }
        public override string Id { get { return "settings"; } }
        public override string Title { get { return "Réglages"; } }
        public override string Blurb { get { return "Pages visibles, mises à jour et infos."; } }
        public override string Glyph { get { return ""; } }
        public override Color[] Colors { get { return new[] { Modules.C("#475569"), Modules.C("#64748B"), Modules.C("#94A3B8") }; } }

        StackPanel pagesList, keysList;
        TextBlock updateStatus;
        Button checkBtn;

        protected override FrameworkElement Build()
        {
            var shell = Shell.Current;
            var root = new StackPanel { Margin = new Thickness(44, 40, 44, 36), MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
            root.Children.Add(Ui.Text("Réglages", 30, FontWeights.Bold, "Text", new Thickness(0)));
            root.Children.Add(Ui.Text("MyDashboard " + AppInfo.Version, 13.5, FontWeights.Normal, "SubText", new Thickness(2, 4, 0, 28)));

            // --- Style ---
            var look = new StackPanel();
            look.Children.Add(Section("\uE790", "Style"));
            look.Children.Add(Ui.Text("L'allure de tout MyDashboard. Clique pour essayer : ça change tout de suite. La Régie garde ses propres thèmes.",
                12.5, FontWeights.Normal, "FaintText", new Thickness(0, 0, 0, 12)));
            styleBox = new StackPanel();
            look.Children.Add(styleBox);
            FillStyles();
            root.Children.Add(Spaced(Ui.Card(look, new Thickness(22, 18, 22, 18))));

            // --- Pages visibles ---
            var pages = new StackPanel();
            pages.Children.Add(Section("", "Pages visibles"));
            pages.Children.Add(Ui.Text("Masque les outils dont tu ne te sers pas : ils disparaissent de la barre latérale et de l'accueil.",
                12.5, FontWeights.Normal, "FaintText", new Thickness(0, 0, 0, 12)));
            pagesList = new StackPanel();
            pages.Children.Add(pagesList);
            root.Children.Add(Spaced(Ui.Card(pages, new Thickness(22, 18, 22, 14))));

            // --- Fenêtre ---
            var win = new StackPanel();
            win.Children.Add(Section("", "Fenêtre"));
            win.Children.Add(Ui.Toggle("La croix range MyDashboard près de l'horloge au lieu de le quitter", shell.Settings.CloseToTray,
                on => { shell.Settings.CloseToTray = on; shell.Settings.Save(); shell.UpdateTray(); }));
            win.Children.Add(Ui.Text("Pratique pour laisser tourner Régie, Pourquoi ça lag ? ou la boîte mail de Masque. Clic droit sur l'icône pour ouvrir un outil ou quitter.",
                12.5, FontWeights.Normal, "FaintText", new Thickness(0, 8, 0, 10)));
            var boot = Ui.Toggle("Lancer MyDashboard avec Windows, rangé près de l'horloge", shell.Settings.StartWithWindows,
                on => { shell.Settings.StartWithWindows = on; shell.Settings.Save(); shell.ApplyStartWithWindows(); shell.UpdateTray(); });
            boot.Margin = new Thickness(0, 4, 0, 0);
            win.Children.Add(boot);
            win.Children.Add(Ui.Text("Aucune fenêtre ne s'ouvre au démarrage : il surveille en fond (disques, sites, serveurs, batteries, températures) et te prévient par une bulle près de l'horloge. La croix le range au lieu de le quitter.",
                12.5, FontWeights.Normal, "FaintText", new Thickness(0, 8, 0, 10)));
            win.Children.Add(Ui.Text("Des fichiers lâchés sur la fenêtre partent dans l'outil affiché s'il sait les prendre, sinon dans Colis.",
                12.5, FontWeights.Normal, "FaintText", new Thickness(0)));
            root.Children.Add(Spaced(Ui.Card(win, new Thickness(22, 18, 22, 18))));

            // --- Animations ---
            var mov = new StackPanel();
            mov.Children.Add(Section("\uE768", "Animations"));
            var choices = new WrapPanel();
            var hint = Ui.Text("", 12.5, FontWeights.Normal, "FaintText", new Thickness(0, 10, 0, 0));
            var hints = new[] { "Rien ne bouge : tout s'affiche d'un coup. Les effets de la Régie s'arrêtent aussi.",
                "Un simple fondu en changeant de page, et les boutons s'enfoncent.",
                "Les pages se mettent en place bloc par bloc, les chiffres montent, les jauges se remplissent, les boutons et interrupteurs rebondissent." };
            const string pause = " Elles se mettent en pause pendant que tu joues, pour ne rien prendre au jeu.";
            foreach (int lv in new[] { Anim.Full, Anim.Light, Anim.Off })
            {
                int level = lv;
                var rb = new RadioButton { Content = level == Anim.Full ? "Complètes" : level == Anim.Light ? "Légères" : "Arrêtées", GroupName = "animations", IsChecked = Anim.FromSetting(shell.Settings.Animations) == level };
                rb.SetResourceReference(FrameworkElement.StyleProperty, "Seg");
                rb.Checked += (s, e) =>
                {
                    shell.Settings.Animations = Anim.ToSetting(level); shell.Settings.Save();
                    hint.Text = hints[level] + (level == Anim.Off ? "" : pause);
                    Anim.Arrive((FrameworkElement)root.Parent);   // on voit tout de suite ce qu'on a choisi
                };
                choices.Children.Add(rb);
            }
            int now = Anim.FromSetting(shell.Settings.Animations);
            hint.Text = hints[now] + (now == Anim.Off ? "" : pause);
            mov.Children.Add(choices); mov.Children.Add(hint);
            root.Children.Add(Spaced(Ui.Card(mov, new Thickness(22, 18, 22, 18))));

            // --- Droits administrateur ---
            var adm = new StackPanel();
            adm.Children.Add(Section("", "Droits administrateur"));
            adm.Children.Add(Ui.Text(Shell.IsAdmin ? "MyDashboard tourne en administrateur jusqu'à sa fermeture. Il repart en mode normal la fois suivante."
                : "MyDashboard tourne en mode normal : Windows te demande ton accord seulement pour les actions qui en ont besoin.",
                13, FontWeights.Normal, "Text", new Thickness(0, 0, 0, 6)));
            var admWhy = Ui.Text("Le mode administrateur sert à : remplir avec Ctrl+Alt+L une appli lancée en administrateur, analyser et nettoyer les dossiers de Windows (Espace disque), "
                + "fermer un programme administrateur qui bloque un fichier (Fichiers), donner la priorité haute à un jeu lancé en administrateur (Mode jeu). "
                + "En contrepartie, tant qu'il est en administrateur, Windows empêche de glisser des fichiers depuis l'Explorateur vers MyDashboard.",
                12.5, FontWeights.Normal, "FaintText", new Thickness(0, 0, 0, 10));
            admWhy.TextWrapping = TextWrapping.Wrap;
            adm.Children.Add(admWhy);
            adm.Children.Add(Shell.AdminButton("settings"));
            root.Children.Add(Spaced(Ui.Card(adm, new Thickness(22, 18, 22, 18))));

            // --- Raccourcis clavier ---
            var keys = new StackPanel();
            keys.Children.Add(Section("", "Raccourcis clavier"));
            keys.Children.Add(Ui.Text("Clique sur une touche, puis appuie sur la combinaison que tu veux (Échap annule, Retour arrière n'en met aucune). Ceux-là marchent même en jeu ou quand MyDashboard est rangé.",
                12.5, FontWeights.Normal, "FaintText", new Thickness(0, 0, 0, 10)));
            keysList = new StackPanel();
            keys.Children.Add(keysList);
            root.Children.Add(Spaced(Ui.Card(keys, new Thickness(22, 18, 22, 18))));

            // --- Mises à jour ---
            var up = new StackPanel();
            up.Children.Add(Section("", "Mises à jour"));
            var auto = Ui.Toggle("Installer automatiquement les nouvelles versions au lancement", shell.Settings.AutoUpdate,
                on => { shell.Settings.AutoUpdate = on; shell.Settings.Save(); });
            up.Children.Add(auto);
            var row = new DockPanel { Margin = new Thickness(0, 14, 0, 2) };
            checkBtn = Ui.Button("Ghost", Ui.IconLabel("", "Vérifier maintenant"), CheckNow);
            DockPanel.SetDock(checkBtn, Dock.Left);
            row.Children.Add(checkBtn);
            updateStatus = Ui.Text("", 12.5, FontWeights.Normal, "SubText", new Thickness(14, 0, 0, 0));
            updateStatus.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(updateStatus);
            up.Children.Add(row);
            root.Children.Add(Spaced(Ui.Card(up, new Thickness(22, 18, 22, 18))));

            // --- Partager MyDashboard ---
            var share = new StackPanel();
            share.Children.Add(Section("\uE72D", "Partager MyDashboard"));
            share.Children.Add(Ui.Text("Pour le donner à un ami : envoie-lui ce lien. En l'ouvrant, il télécharge directement la dernière version.", 13, FontWeights.Normal, "SubText", new Thickness(0, 0, 0, 10)));
            var link = new TextBox { Text = AppInfo.DownloadUrl, IsReadOnly = true, FontSize = 13, Padding = new Thickness(10, 7, 10, 7) };
            link.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            share.Children.Add(link);
            var srow = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            srow.Children.Add(Ui.Button("Primary", Ui.IconLabel("\uE8C8", "Copier le lien"), () =>
            {
                try { Clipboard.SetText(AppInfo.DownloadUrl); shell.Toast("Lien de téléchargement copié", "\uE8C8"); } catch { shell.Toast("Le presse-papiers était occupé, réessaie", "\uE7BA"); }
            }));
            var msgBtn = Ui.Button("Ghost", Ui.IconLabel("\uE8BD", "Copier un message tout prêt"), () =>
            {
                try { Clipboard.SetText(AppInfo.ShareMessage); shell.Toast("Message copié : colle-le dans Discord ou ailleurs", "\uE8BD"); } catch { shell.Toast("Le presse-papiers était occupé, réessaie", "\uE7BA"); }
            });
            msgBtn.Margin = new Thickness(10, 0, 0, 0);
            srow.Children.Add(msgBtn);
            share.Children.Add(srow);
            share.Children.Add(Ui.Text("Au premier lancement, Windows peut afficher un avertissement bleu : il faut cliquer sur « Informations complémentaires » puis « Exécuter quand même ». Le message tout prêt l'explique.", 12, FontWeights.Normal, "SubText", new Thickness(0, 12, 0, 0)));
            root.Children.Add(Spaced(Ui.Card(share, new Thickness(22, 18, 22, 18))));

            // --- Ce que MyDashboard consomme ---
            var light = new StackPanel();
            light.Children.Add(Section("\uE9D9", "Ce que MyDashboard consomme"));
            light.Children.Add(new LightCard());
            root.Children.Add(Spaced(Ui.Card(light, new Thickness(22, 18, 22, 18))));

            // --- Réglages à emporter ---
            var carry = new StackPanel();
            carry.Children.Add(Section("\uE8B7", "Réglages à emporter"));
            carryCard = new CarryCard();
            carry.Children.Add(carryCard);
            root.Children.Add(Spaced(Ui.Card(carry, new Thickness(22, 18, 22, 18))));

            // --- Désinstaller ---
            var un = new StackPanel();
            un.Children.Add(Section("\uE74D", "Désinstaller MyDashboard"));
            uninstallCard = new UninstallCard();
            un.Children.Add(uninstallCard);
            root.Children.Add(Spaced(Ui.Card(un, new Thickness(22, 18, 22, 18))));

            // --- Historique des mises à jour ---
            var hist = new StackPanel();
            hist.Children.Add(Section("\uE81C", "Historique des mises à jour"));
            hist.Children.Add(Ui.Text("Chaque version en une phrase, la plus récente en haut. Clique sur une version pour tout lire.",
                12.5, FontWeights.Normal, "FaintText", new Thickness(0, 0, 0, 10)));
            bool first = true;
            foreach (var r in Changelog.All)
            {
                var rel = new StackPanel { Margin = new Thickness(0, 4, 0, 4) };
                rel.Children.Add(NotesView.Row(r, first));
                if (!first)
                {
                    var b = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 8, 0, 4), Child = rel };
                    b.SetResourceReference(Border.BorderBrushProperty, "Line");
                    hist.Children.Add(b);
                }
                else hist.Children.Add(rel);
                first = false;
            }
            if (Changelog.All.Count == 0)
                hist.Children.Add(Ui.Text("Historique indisponible.", 12.5, FontWeights.Normal, "SubText", new Thickness(0)));
            root.Children.Add(Spaced(Ui.Card(hist, new Thickness(22, 18, 22, 12))));

            // --- À propos ---
            var about = new StackPanel();
            about.Children.Add(Section("", "À propos"));
            about.Children.Add(Ui.Text("Un seul logiciel pour tous tes outils maison. Chaque page est un ancien logiciel indépendant, "
                + "regroupé ici avec ses propres réglages.", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 0, 0, 14)));
            var links = new StackPanel { Orientation = Orientation.Horizontal };
            links.Children.Add(Ui.Button("Ghost", Ui.IconLabel("", "Dossier des données"), () =>
            {
                Directory.CreateDirectory(AppInfo.Dir);
                try { Process.Start("explorer.exe", "\"" + AppInfo.Dir + "\""); } catch { }
            }));
            var gh = Ui.Button("Ghost", Ui.IconLabel("", "Page GitHub"), () =>
            {
                try { Process.Start(new ProcessStartInfo("https://github.com/" + AppInfo.Repo) { UseShellExecute = true }); } catch { }
            });
            gh.Margin = new Thickness(10, 0, 0, 0);
            links.Children.Add(gh);
            var log = Ui.Button("Ghost", Ui.IconLabel("", "Journal d'erreurs"), () =>
            {
                if (!File.Exists(Program.ErrorLogPath)) { shell.Toast("Aucune erreur enregistrée", ""); return; }
                try { Process.Start(new ProcessStartInfo(Program.ErrorLogPath) { UseShellExecute = true }); } catch { }
            });
            log.Margin = new Thickness(10, 0, 0, 0);
            links.Children.Add(log);
            about.Children.Add(links);
            root.Children.Add(Spaced(Ui.Card(about, new Thickness(22, 18, 22, 18))));


            return new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        }

        StackPanel styleBox;

        static readonly string[] Swatches = { "#2563EB", "#0891B2", "#0D9488", "#16A34A", "#65A30D", "#CA8A04", "#EA580C", "#DC2626", "#DB2777", "#9333EA", "#6366F1", "#64748B" };

        /// <summary>Change un réglage de style, l'applique partout et l'enregistre.</summary>
        void SetStyle(Action<Settings> change)
        {
            var shell = Shell.Current;
            change(shell.Settings);
            if (!shell.Still) shell.Settings.Save();
            shell.Restyle();
            FillStyles();
        }

        void FillStyles()
        {
            var st = Shell.Current.Settings;
            styleBox.Children.Clear();
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(0, 0, -12, 0) };
            foreach (var d in Skin.All)
            {
                var def = d; bool on = Skin.Get(st.Style) == def;
                var pic = Skin.Preview(def);
                var clip = new RectangleGeometry(new Rect(0, 0, 160, 100), 8, 8); clip.Freeze(); pic.Clip = clip;
                var frame = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2), Padding = new Thickness(2), Child = new Viewbox { Child = pic, Stretch = Stretch.Uniform } };
                if (on) frame.SetResourceReference(Border.BorderBrushProperty, "AccentLight"); else frame.BorderBrush = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255));
                var box = new StackPanel { Margin = new Thickness(0, 0, 12, 12), Cursor = System.Windows.Input.Cursors.Hand, Background = Brushes.Transparent };
                box.Children.Add(frame);
                box.Children.Add(Ui.Text(def.Name, 13, FontWeights.SemiBold, "Text", new Thickness(3, 6, 0, 0)));
                box.Children.Add(Ui.Text(def.Blurb, 11, FontWeights.Normal, "FaintText", new Thickness(3, 0, 0, 0)));
                box.MouseEnter += (s, e) => { if (!on) frame.BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 255, 255, 255)); };
                box.MouseLeave += (s, e) => { if (!on) frame.BorderBrush = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)); Anim.Press(frame, false); };
                box.MouseLeftButtonDown += (s, e) => Anim.Press(frame, true);
                box.MouseLeftButtonUp += (s, e) => SetStyle(x => x.Style = def.Id);
                grid.Children.Add(box);
            }
            styleBox.Children.Add(grid);

            // couleurs
            styleBox.Children.Add(Ui.Text("Couleurs", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 4, 0, 8)));
            string ac = st.StyleAccent ?? "";
            var cols = new WrapPanel();
            cols.Children.Add(StyleSeg("Celles du style", "couleurs", ac == "", x => x.StyleAccent = ""));
            cols.Children.Add(StyleSeg("Une par outil", "couleurs", ac == Skin.PerTool, x => x.StyleAccent = Skin.PerTool));
            foreach (var h in Swatches.Concat(Skin.Parse(ac) != null && !Swatches.Contains(ac) ? new[] { ac } : new string[0]))
            {
                var hex = h; bool on = hex == ac;
                var dot = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Margin = new Thickness(3, 3, 5, 3), Cursor = System.Windows.Input.Cursors.Hand,
                    Background = Ui.Gradient(Skin.From(Skin.Parse(hex).Value)), BorderThickness = new Thickness(on ? 2.5 : 0), BorderBrush = Brushes.White, ToolTip = "Cette couleur partout" };
                dot.MouseLeftButtonUp += (s, e) => SetStyle(x => x.StyleAccent = hex);
                cols.Children.Add(dot);
            }
            var other = Ui.Button("Link", "Autre…", () =>
            {
                using (var dlg = new System.Windows.Forms.ColorDialog { FullOpen = true })
                {
                    var now = Skin.Parse(Shell.Current.Settings.StyleAccent);
                    if (now != null) dlg.Color = System.Drawing.Color.FromArgb(now.Value.R, now.Value.G, now.Value.B);
                    if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                    var c = dlg.Color; SetStyle(x => x.StyleAccent = "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"));
                }
            });
            other.VerticalAlignment = VerticalAlignment.Center; other.Margin = new Thickness(6, 0, 0, 0);
            cols.Children.Add(other);
            styleBox.Children.Add(cols);

            // halos et coins
            var two = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            string ha = st.StyleHalo ?? "", co = st.StyleCorners ?? "";
            var left = new StackPanel { Margin = new Thickness(0, 0, 30, 0) };
            left.Children.Add(Ui.Text("Halos de couleur", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 0, 0, 8)));
            var hr = new WrapPanel(); left.Children.Add(hr);
            foreach (var o in new[] { new[] { "", "Du style" }, new[] { "0", "Aucun" }, new[] { "1", "Doux" }, new[] { "2", "Forts" } }) { var v = o[0]; hr.Children.Add(StyleSeg(o[1], "halos", ha == v, x => x.StyleHalo = v)); }
            var right = new StackPanel();
            right.Children.Add(Ui.Text("Coins", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 0, 0, 8)));
            var cr = new WrapPanel(); right.Children.Add(cr);
            foreach (var o in new[] { new[] { "", "Du style" }, new[] { "d", "Droits" }, new[] { "r", "Très ronds" } }) { var v = o[0]; cr.Children.Add(StyleSeg(o[1], "coins", co == v, x => x.StyleCorners = v)); }
            two.Children.Add(left); two.Children.Add(right);
            styleBox.Children.Add(two);
        }

        RadioButton StyleSeg(string text, string group, bool on, Action<Settings> change)
        {
            var rb = new RadioButton { Content = text, GroupName = "style-" + group, IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
            rb.SetResourceReference(FrameworkElement.StyleProperty, "Seg");
            rb.Checked += (s, e) => SetStyle(change);
            return rb;
        }

        public override void OnShown()
        {
            var shell = Shell.Current;
            pagesList.Children.Clear();
            foreach (var m in shell.AllModules)
            {
                if (m.Id == "home") continue;
                var mod = m;
                var line = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
                var tg = Ui.Toggle("", !shell.Settings.Hidden.Contains(m.Id), on => shell.SetHidden(mod.Id, !on));
                tg.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(tg, Dock.Right);
                line.Children.Add(tg);
                var tile = Ui.GlyphTile(m.Glyph, 30, 13, 9, m.Colors);
                tile.Margin = new Thickness(0, 0, 12, 0);
                tile.Effect = null;
                line.Children.Add(tile);
                var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                txt.Children.Add(Ui.Text(m.Title + (m.Ready ? "" : "  ·  bientôt"), 13.5, FontWeights.SemiBold, "Text", new Thickness(0)));
                txt.Children.Add(Ui.Text(m.Blurb, 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)));
                line.Children.Add(txt);
                pagesList.Children.Add(line);
            }
            FillKeys();
            if (shell.UpdatedTo != null) updateStatus.Text = "Version " + shell.UpdatedTo + " installée : elle démarre au prochain lancement.";
        }

        void FillKeys()
        {
            var shell = Shell.Current;
            keysList.Children.Clear();
            Func<string, bool> shown = id => shell.VisibleModules.Any(m => m.Id == id);
            bool live = !shell.Still;
            if (shown("colis") || shown("capture"))
            {
                var cs = ColisApp.CaptureSettings.Load();
                KeyRow(shown("capture") ? "Capture" : "Colis", "Capture d'écran (choisir une zone)", new HotkeyBox(cs.Hotkey, "Ctrl+Snapshot", ColisApp.Capture.HotId, v => { var c = ColisApp.CaptureSettings.Load(); c.Hotkey = v.Length == 0 ? "off" : v; c.Save(); ColisApp.Capture.ApplyHotkey(); }, live));
            }
            if (shown("capture"))
            {
                var s = CaptureApp.CapSettings.Get();
                KeyRow("Capture", "Garder un clip des dernières secondes", new HotkeyBox(s.HotClip, CaptureApp.Capturer.DefClip, CaptureApp.Capturer.IdClip, v => { s.HotClip = v.Length == 0 ? "off" : v; s.Save(); CaptureApp.Capturer.ApplyHotkeys(); }, live));
                KeyRow("Capture", "Lancer / arrêter une vidéo de l'écran", new HotkeyBox(s.HotRecord, CaptureApp.Capturer.DefRecord, CaptureApp.Capturer.IdRecord, v => { s.HotRecord = v.Length == 0 ? "off" : v; s.Save(); CaptureApp.Capturer.ApplyHotkeys(); }, live));
                KeyRow("Capture", "Capture de la fenêtre active", new HotkeyBox(s.HotShotWin, CaptureApp.Capturer.DefShotWin, CaptureApp.Capturer.IdShotWin, v => { s.HotShotWin = v.Length == 0 ? "off" : v; s.Save(); CaptureApp.Capturer.ApplyHotkeys(); }, live));
                KeyRow("Capture", "Capture défilante (page entière)", new HotkeyBox(s.HotShotScroll, CaptureApp.Capturer.DefShotScroll, CaptureApp.Capturer.IdShotScroll, v => { s.HotShotScroll = v.Length == 0 ? "off" : v; s.Save(); CaptureApp.Capturer.ApplyHotkeys(); }, live));
                KeyRow("Capture", "Lire le texte d'une zone de l'écran", new HotkeyBox(s.HotShotText, CaptureApp.Capturer.DefShotText, CaptureApp.Capturer.IdShotText, v => { s.HotShotText = v.Length == 0 ? "off" : v; s.Save(); CaptureApp.Capturer.ApplyHotkeys(); }, live));
                KeyRow("Capture", "Pipette, loupe et règle", new HotkeyBox(s.HotPicker, CaptureApp.Capturer.DefPicker, CaptureApp.Capturer.IdPicker, v => { s.HotPicker = v.Length == 0 ? "off" : v; s.Save(); CaptureApp.Capturer.ApplyHotkeys(); }, live));
            }
            if (shown("notes"))
                KeyRow("Notes", "Note rapide", new HotkeyBox(NotesApp.NotesModule.HotkeyCombo, NotesApp.NotesModule.DefaultKey, NotesApp.NotesModule.HotId, v => NotesApp.NotesModule.SetHotkey(v), live));
            if (shown("coffre"))
                KeyRow("Coffre-fort", "Remplir l'identifiant d'une appli Windows", new HotkeyBox(CoffreApp.AutoType.Combo, CoffreApp.AutoType.DefaultKey, CoffreApp.AutoType.HotId, v => CoffreApp.AutoType.SetKey(v), live));
            if (shown("rustdiag"))
                KeyRow("Pourquoi ça lag ?", "Signaler un lag (pendant une partie)", new HotkeyBox(RustDiagApp.RustDiagPage.KeyCombo, RustDiagApp.RustDiagPage.DefaultKey, RustDiagApp.RustDiagPage.HotkeyId, v => RustDiagApp.RustDiagPage.SetKey(v), live));

            if (shown("regie"))
                for (int regieKey = 0; regieKey < RegieApp.RegieKeys.Labels.Length; regieKey++)
                {
                    int rk = regieKey;
                    KeyRow("Régie", RegieApp.RegieKeys.Labels[rk], new HotkeyBox(RegieApp.RegieKeys.Combo(rk), "", RegieApp.RegieKeys.Ids[rk], combo => RegieApp.RegieKeys.Set(rk, combo), live));
                }

            // dans la fenêtre
            var nav = new WrapPanel();
            var cur = shell.Settings.NavKeys ?? "ctrl";
            foreach (var o in new[] { new[] { "ctrl", "Ctrl + 1 à 9" }, new[] { "alt", "Alt + 1 à 9" }, new[] { "off", "Aucun" } })
            {
                var id = o[0];
                var b = Ui.Button(cur == id ? "Primary" : "Ghost", o[1], () => { shell.Settings.NavKeys = id == "ctrl" ? null : id; shell.Settings.Save(); FillKeys(); });
                b.Margin = new Thickness(0, 0, 8, 0); b.Padding = new Thickness(12, 5, 12, 6); b.FontSize = 12.5;
                nav.Children.Add(b);
            }
            KeyRow("Dans la fenêtre", "Ouvrir les outils dans l'ordre de la barre (0 = Réglages)", nav);
        }

        void KeyRow(string module, string what, UIElement box)
        {
            var g = new Grid { Margin = new Thickness(0, 6, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 4, 12, 0) };
            t.Children.Add(Ui.Text(what, 13.5, FontWeights.SemiBold, "Text", new Thickness(0)));
            t.Children.Add(Ui.Text(module, 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)));
            g.Children.Add(t);
            Grid.SetColumn(box, 1); g.Children.Add(box);
            keysList.Children.Add(g);
        }

        async void CheckNow()
        {
            checkBtn.IsEnabled = false;
            updateStatus.Text = "Recherche…";
            string result;
            try
            {
                var v = await Task.Run(() => Updater.CheckAndInstall());
                if (v != null) { Shell.Current.OnUpdated(v); result = "Version " + v + " installée : elle démarre au prochain lancement."; }
                else result = "Tu as déjà la dernière version.";
            }
            catch (Exception ex)
            {
                result = ex.Message.Contains("404") ? "Aucune version publiée pour l'instant." : "Impossible de vérifier : " + ex.Message;
            }
            updateStatus.Text = result;
            checkBtn.IsEnabled = true;
        }

        static UIElement Section(string glyph, string title)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            var ic = Ui.Icon(glyph, 14, "AccentLight");
            ic.Margin = new Thickness(0, 1, 10, 0);
            sp.Children.Add(ic);
            sp.Children.Add(Ui.Text(title, 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            return sp;
        }

        static UIElement Spaced(FrameworkElement e) { e.Margin = new Thickness(0, 0, 0, 16); return e; }
    }
}
