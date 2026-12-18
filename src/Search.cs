using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace MyDashboard
{
    /// <summary>
    /// La recherche partout (Ctrl+K) : on tape quelques lettres et on arrive au bon outil, au bon onglet, au bon réglage,
    /// ou on lance une action. Aucun réseau, rien d'enregistré à part les derniers choix.
    /// </summary>
    public static class Search
    {
        public class Hit
        {
            public string Id, Kind, Label, Sub, ModuleId, Target, Keys, Glyph, Blurb;
            public Color[] Colors;
            public bool Click, Off;          // Click : la cible est un bouton à presser ; Off : outil désactivé dans les Réglages
            public Action Run;                // action à part (sinon : ouvrir l'outil puis atteindre la cible)
            public double Score;
        }

        // ---------------------------------------------------------------- catalogue
        // outil | ce qu'on voit | texte de l'onglet, du titre ou du bouton à atteindre (vide : l'outil) | mots en plus
        // Un « ! » devant la cible : c'est un bouton à presser.
        static readonly string[] Places =
        {
            "monpc|Résumé de mon PC|Résumé|config configuration materiel composants fiche",
            "monpc|Processeur|Processeur|cpu ryzen intel coeurs frequence",
            "monpc|Carte mère|Carte mère|bios carte mere motherboard",
            "monpc|Mémoire vive|Mémoire|ram barrettes ddr",
            "monpc|Carte graphique|Graphique|gpu nvidia amd radeon geforce pilote",
            "monpc|Écrans|Écrans|moniteur hz frequence resolution",
            "monpc|Disques et stockage|Stockage|ssd hdd nvme",
            "monpc|Version de Windows|Windows|build systeme",
            "monpc|Carte réseau|Réseau|ethernet wifi ip",
            "monpc|Son et périphériques|Son et périphériques|casque micro souris clavier audio",
            "monpc|Températures et capteurs|Capteurs|temperature chaleur chauffe ventilateur fan watts",
            "monpc|Suivi en jeu|Suivi en jeu|temperatures partie fps enregistrement",
            "systeme|Éteindre le PC plus tard|Extinction programmée|extinction arret minuterie veille redemarrer shutdown",
            "systeme|Programmes ouverts|Programmes|processus gestionnaire taches ram fermer",
            "systeme|Mode jeu|Mode jeu|couper applis partie performance",
            "systeme|Plantages et écrans bleus|Plantages|crash bsod ecran bleu erreur freeze",
            "capture|Clips de jeu et vidéo|Clips et vidéo|enregistrer clip replay tampon filmer obs",
            "capture|Mes vidéos|Mes vidéos|clips montage couper",
            "capture|Images et captures d'écran|Images|screenshot capture ecran texte ocr",
            "capture|Pipette et règle|Pipette et règle|couleur mesurer pixels",
            "pcajour|Vérifier les mises à jour du PC|Vérifier|pilotes drivers windows update applis",
            "pcajour|Programmes au démarrage|Démarrage|demarrage lancement boot lent",
            "pcajour|Désinstaller un programme|Désinstaller|desinstaller supprimer logiciel",
            "pcajour|Optimisation|Optimisation|performance reglages plan alimentation",
            "pcajour|Activation de Windows|Activation|licence cle",
            "fichiers|Chercher un fichier|Rechercher|trouver retrouver everything",
            "fichiers|Renommer des fichiers|Renommer|renommer masse lot",
            "fichiers|Convertir des fichiers|Convertir|conversion format pdf image word",
            "fichiers|Fichier bloqué|Fichier bloqué|utilise impossible supprimer verrou",
            "formatage|Avant un formatage|Avant|sauvegarde reinstaller",
            "formatage|Après un formatage|Après|remettre restaurer",
            "formatage|Clé USB d'installation|Clé USB|windows iso bootable",
            "formatage|Formater un disque|Formater un disque|effacer partition",
            "disque|Ce qui remplit le disque|Analyser|place espace plein gros dossiers",
            "disque|Faire de la place|Nettoyer|nettoyage temporaires cache vider",
            "disque|Fichiers en double|Doublons|doublon copies identiques",
            "colis|Envoyer un fichier|Envoyer|partager lien zip compresser gofile",
            "colis|Envoyer une vidéo|Vidéo|compresser video discord 10 mo",
            "colis|Partager une capture|Capture|screenshot lien image",
            "colis|Envoyer vers le téléphone|Téléphone|portable mobile qr",
            "garage|Mes mods GTA|Mes mods|gta mods",
            "garage|Presets de mods|Presets|gta",
            "garage|Jeu propre pour le online|Jeu propre|gta online nettoyer",
            "garage|Parties sauvegardées GTA|Parties|sauvegardes gta",
            "trafic|Programmes qui utilisent Internet|Programmes|connexion debit bande passante",
            "trafic|Qualité de connexion|Qualité de connexion|ping latence debit test speedtest coupure",
            "trafic|Réseau pendant mes parties|En partie|ping jeu serveur lag",
            "veille|Suivre un prix|Un produit, au meilleur prix|prix baisse moins cher produit boutique",
            "coffre|À corriger dans le coffre|À corriger|mots passe faibles reutilises securite",
            "settings|Changer de style|Style|theme couleurs apparence fond look sombre",
            "settings|Pages visibles|Pages visibles|masquer cacher activer outils modules",
            "settings|Fenêtre et démarrage|Fenêtre|horloge demarrage windows lancer reduire",
            "settings|Animations|Animations|mouvements effets",
            "settings|Droits administrateur|Droits administrateur|admin uac",
            "settings|Raccourcis clavier|Raccourcis clavier|touches hotkeys",
            "settings|Mises à jour de MyDashboard|Mises à jour|version update",
            "settings|Vérifier les mises à jour de MyDashboard|!Vérifier maintenant|update nouvelle version",
            "settings|Historique des mises à jour|Historique des mises à jour|nouveautes changelog notes",
            "settings|Désinstaller MyDashboard|Désinstaller MyDashboard|desinstaller supprimer enlever retirer effacer tout uninstall",
            "settings|Partager MyDashboard|Partager MyDashboard|partager donner ami pote lien telecharger telechargement envoyer installer copier",
            "settings|Ce que MyDashboard consomme|Ce que MyDashboard consomme|memoire ram processeur cpu leger lourd gourmand performances consommation liberer",
            "settings|Réglages à emporter|Réglages à emporter|exporter importer sauvegarder transferer autre pc formatage fichier copier ami",
        };

        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        /// <summary>Lettres sans accent, minuscules, ponctuation remplacée par des espaces.</summary>
        public static string Plain(string s)
        {
            var d = (s ?? "").Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(d.Length);
            foreach (var c in d)
            {
                var cat = CharUnicodeInfo.GetUnicodeCategory(c);
                if (cat == UnicodeCategory.NonSpacingMark) continue;
                if (c == 'œ') { sb.Append("oe"); continue; }
                sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
            }
            return sb.ToString();
        }

        static string[] Words(string s) { return Plain(s).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); }

        /// <summary>Tout ce qu'on peut trouver, pour cette liste d'outils (hidden : ceux désactivés dans les Réglages).</summary>
        public static List<Hit> Catalogue(IList<Module> modules, Func<Module, bool> shown)
        {
            var l = new List<Hit>();
            var byId = modules.ToDictionary(m => m.Id);
            foreach (var m in modules)
            {
                if (!m.Ready) continue;
                bool off = !shown(m);
                l.Add(new Hit { Id = "outil:" + m.Id, Kind = "Outil", Label = m.Title, Sub = off ? "Désactivé : clique pour l'activer dans Réglages" : m.Blurb, ModuleId = m.Id, Keys = "", Blurb = m.Blurb, Glyph = m.Glyph, Colors = m.Colors, Off = off });
            }
            foreach (var line in Places)
            {
                var p = line.Split('|');
                Module m;
                if (!byId.TryGetValue(p[0], out m) || !m.Ready) continue;
                bool click = p[2].StartsWith("!");
                l.Add(new Hit { Id = "lieu:" + p[0] + ":" + p[1], Kind = click ? "Action" : m.Id == "settings" ? "Réglage" : "Onglet", Label = p[1], Sub = m.Title + (click ? "" : "  ›  " + p[2]),
                    ModuleId = m.Id, Target = click ? p[2].Substring(1) : p[2], Click = click, Keys = p[3], Glyph = m.Glyph, Colors = m.Colors, Off = !shown(m) });
            }
            Module notes;
            if (byId.TryGetValue("notes", out notes))
            {
                var nm = notes as NotesApp.NotesModule;
                l.Add(new Hit { Id = "action:note", Kind = "Action", Label = "Nouvelle note", Sub = "Notes", ModuleId = "notes", Keys = "ecrire noter memo texte liste", Glyph = "\uE70B", Colors = notes.Colors, Off = !shown(notes),
                    Run = () => { Shell.Current.Navigate("notes"); nm.NewPage("note"); } });
                l.Add(new Hit { Id = "action:tableau", Kind = "Action", Label = "Nouveau tableau blanc", Sub = "Notes", ModuleId = "notes", Keys = "dessin schema plan dessiner", Glyph = "\uEE56", Colors = notes.Colors, Off = !shown(notes),
                    Run = () => { Shell.Current.Navigate("notes"); nm.NewPage("board"); } });
            }
            Module regie;
            if (byId.TryGetValue("regie", out regie))
            {
                var rm = regie as RegieApp.RegieModule;
                l.Add(new Hit { Id = "action:regie", Kind = "Action", Label = "Mettre la Régie sur l'écran 2", Sub = "Régie", ModuleId = "regie", Keys = "second ecran deuxieme afficher ouvrir", Glyph = regie.Glyph, Colors = regie.Colors, Off = !shown(regie),
                    Run = () => rm.OpenOnScreen() });
            }
            Module set;
            if (byId.TryGetValue("settings", out set))
                l.Add(new Hit { Id = "action:accueil", Kind = "Action", Label = "Revoir l'accueil", Sub = "Réglages", ModuleId = "settings", Keys = "bienvenue premiere ouverture visite decouverte aide debut", Glyph = "\uE8BC", Colors = set.Colors,
                    Run = () => Shell.Current.OpenWelcome() });
            // mots en plus pour trouver les outils eux-mêmes
            foreach (var h in l.Where(x => x.Kind == "Outil"))
            {
                string more;
                if (ToolKeys.TryGetValue(h.ModuleId, out more)) h.Keys += " " + more;
            }
            return l;
        }

        static readonly Dictionary<string, string> ToolKeys = new Dictionary<string, string>
        {
            { "coffre", "mdp mot passe password identifiants comptes" },
            { "rustdiag", "lag ralentissements freeze saccades rust fps" },
            { "regie", "ecran 2 discord volume streams dashboard" },
            { "colis", "envoyer partager zip lien" },
            { "masque", "mail jetable faux profil alias" },
            { "trafic", "internet connexion ping debit" },
            { "sante", "smart disque mourir panne hdd ssd" },
            { "systeme", "eteindre extinction programmes plantages" },
            { "automate", "macro clic auto touches" },
            { "veille", "prix surveiller site page" },
            { "capture", "clip video screenshot enregistrer" },
            { "serveurs", "serveur minecraft valheim jeu heberger" },
            { "batteries", "manette casque batterie charge" },
            { "home", "accueil debut" },
            { "settings", "reglages options parametres preferences" },
        };

                // petits mots qui ne départagent rien
        static readonly HashSet<string> Small = new HashSet<string> { "de", "du", "des", "la", "le", "les", "l", "d", "un", "une", "et", "a", "au", "aux", "en", "mon", "ma", "mes", "pour", "sur" };

        /// <summary>Note de 0 (rien à voir) à beaucoup : chaque mot tapé doit se retrouver quelque part.</summary>
        public static double Score(Hit h, string query)
        {
            var all = Words(query);
            var q = all.Where(w => !Small.Contains(w)).ToArray();
            if (q.Length == 0) q = all;
            if (q.Length == 0) return 0;
            bool tool = h.Kind == "Outil";
            var label = Words(h.Label); var blurb = Words(h.Blurb); var keys = Words((h.Keys ?? "") + " " + (tool ? "" : h.Sub));
            double total = 0; bool named = false;
            foreach (var t in q)
            {
                double inLabel = Match(t, label) * 1.5, inKeys = Math.Max(Match(t, keys) * (tool ? .8 : 1), Prefix(t, blurb) * .6);
                if (inLabel > 0) named = true;
                double best = Math.Max(inLabel, inKeys);
                if (best <= 0) return 0;
                total += best;
            }
            var pl = Plain(h.Label).Trim(); var pq = Plain(query).Trim();
            if (pl == pq) total += 12;
            else if (pl.StartsWith(pq)) total += 8;
            if (q.Length > 1 && (" " + string.Join(" ", keys) + " ").Contains(" " + string.Join(" ", q) + " ")) total += 8;   // l'expression entière, dans l'ordre
            if (tool && named) total += 3;
            if (h.Off) { if (!named) return 0; total -= 4; }   // un outil désactivé ne sort que si on tape son nom
            return Math.Max(.1, total);
        }

        /// <summary>Dans une phrase de description : seulement le début des mots, pour ne pas sortir n'importe quoi.</summary>
        static double Prefix(string t, string[] words)
        {
            double best = 0;
            foreach (var w in words) if (w == t) best = Math.Max(best, 10); else if (t.Length >= 3 && w.StartsWith(t)) best = Math.Max(best, 6 + 3.0 * t.Length / w.Length);
            return best;
        }

        static double Match(string t, string[] words)
        {
            double best = 0;
            foreach (var w in words)
            {
                double s = 0;
                if (w == t) s = 10;
                else if (w.StartsWith(t)) s = 6 + 3.0 * t.Length / w.Length;
                else if (t.Length >= 3 && w.Contains(t)) s = 4;
                else if (t.Length >= 4 && Near(t, w.Length > t.Length ? w.Substring(0, t.Length) : w)) s = 3;   // une faute de frappe
                if (s > best) best = s;
            }
            return best;
        }

        /// <summary>Une seule lettre de différence (changée, en trop, en moins ou deux lettres inversées).</summary>
        public static bool Near(string a, string b)
        {
            if (Math.Abs(a.Length - b.Length) > 1) return false;
            int i = 0, j = 0, diff = 0;
            while (i < a.Length && j < b.Length)
            {
                if (a[i] == b[j]) { i++; j++; continue; }
                if (++diff > 1) return false;
                if (a.Length == b.Length)
                {
                    if (i + 1 < a.Length && a[i] == b[j + 1] && a[i + 1] == b[j]) { i += 2; j += 2; continue; }
                    i++; j++;
                }
                else if (a.Length > b.Length) i++; else j++;
            }
            return diff + (a.Length - i) + (b.Length - j) <= 1;
        }

        /// <summary>Les meilleurs résultats, du plus proche au moins proche.</summary>
        public static List<Hit> Find(IEnumerable<Hit> all, string query, int max)
        {
            var l = new List<Hit>();
            foreach (var h in all) { h.Score = Score(h, query); if (h.Score > 0) l.Add(h); }
            return l.OrderByDescending(h => h.Score).ThenBy(h => h.Label.Length).Take(max).ToList();
        }

        // ---------------------------------------------------------------- aller à la cible

        /// <summary>Le premier élément de la page dont le texte commence par « target » : onglet, bouton ou titre.</summary>
        public static FrameworkElement Locate(DependencyObject root, string target, bool button)
        {
            var want = Plain(target).Trim();
            FrameworkElement title = null;
            var todo = new Queue<DependencyObject>(); todo.Enqueue(root);
            while (todo.Count > 0)
            {
                var d = todo.Dequeue();
                var fe = d as FrameworkElement;
                if (fe != null && fe.Visibility != Visibility.Visible) continue;
                var bb = d as ButtonBase;
                if (bb != null)
                {
                    if ((button ? !(bb is ToggleButton) : bb is RadioButton) && Plain(SearchDump.Words(bb)).Trim().StartsWith(want)) return bb;
                    continue;
                }
                var t = d as TextBlock;
                if (!button && t != null && title == null && Plain(t.Text).Trim() == want && t.FontSize >= 14) title = t;
                int n = VisualTreeHelper.GetChildrenCount(d);
                for (int i = 0; i < n; i++) todo.Enqueue(VisualTreeHelper.GetChild(d, i));
            }
            return title;
        }

        /// <summary>Ouvre l'outil, puis l'onglet, le titre ou le bouton voulu. Vrai si la cible a été trouvée.</summary>
        public static bool Reach(FrameworkElement view, Hit h)
        {
            if (string.IsNullOrEmpty(h.Target)) return true;
            view.UpdateLayout();
            var e = Locate(view, h.Target, h.Click);
            if (e == null) return false;
            var rb = e as RadioButton;
            if (rb != null) { rb.IsChecked = true; rb.Focus(); return true; }
            var b = e as Button;
            if (b != null) { if (b.IsEnabled) b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, b)); return true; }
            e.BringIntoView(new Rect(0, -24, Math.Max(1, e.ActualWidth), e.ActualHeight + 160));
            Flash(e);
            return true;
        }

        static void Flash(FrameworkElement e)
        {
            if (Shell.Current == null || Shell.Current.Still) return;
            var a = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames();
            for (int i = 0; i < 3; i++)
            {
                a.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(.35, TimeSpan.FromMilliseconds(i * 360 + 180)));
                a.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(i * 360 + 360)));
            }
            e.BeginAnimation(UIElement.OpacityProperty, a);
        }
    }

    /// <summary>La petite fenêtre de recherche, posée au-dessus de la page (pas une vraie fenêtre).</summary>
    public class SearchPanel : Grid
    {
        readonly Shell shell;
        readonly TextBox box;
        readonly StackPanel list;
        readonly TextBlock empty;
        List<Search.Hit> all, shown = new List<Search.Hit>();
        int sel;

        public SearchPanel(Shell shell)
        {
            this.shell = shell;
            Visibility = Visibility.Collapsed;
            Background = new SolidColorBrush(Color.FromArgb(0x8C, 0x04, 0x06, 0x0C));
            MouseLeftButtonDown += (s, e) => { if (e.OriginalSource == this) Close(); };

            var card = new Border { Width = 620, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 86, 0, 40),
                CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)),
                Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 8, Opacity = .6, Color = Colors.Black } };
            card.SetResourceReference(Border.BackgroundProperty, "Pop");
            Children.Add(card);
            var sp = new StackPanel();
            card.Child = sp;

            var top = new Grid { Margin = new Thickness(18, 14, 18, 12) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition());
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var lens = Ui.Icon("\uE721", 16); lens.VerticalAlignment = VerticalAlignment.Center; lens.Margin = new Thickness(0, 0, 12, 0); lens.SetResourceReference(TextBlock.ForegroundProperty, "SubText");
            top.Children.Add(lens);
            box = new TextBox { FontSize = 17, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Brushes.White, CaretBrush = Brushes.White, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(0) };
            Grid.SetColumn(box, 1); top.Children.Add(box);
            var hint = Ui.Text("Un outil, un onglet, un réglage…", 17, FontWeights.Normal, "FaintText", new Thickness(2, 0, 0, 0));
            hint.IsHitTestVisible = false; hint.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(hint, 1); top.Children.Add(hint);
            box.TextChanged += (s, e) => { hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Fill(); };
            var esc = KeyCap("Échap"); esc.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(esc, 2); top.Children.Add(esc);
            sp.Children.Add(top);
            sp.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(0x16, 255, 255, 255)) });

            list = new StackPanel { Margin = new Thickness(8, 8, 8, 8) };
            sp.Children.Add(list);
            empty = Ui.Text("", 13, FontWeights.Normal, "FaintText", new Thickness(14, 10, 14, 14));
            empty.TextWrapping = TextWrapping.Wrap;
            sp.Children.Add(empty);

            var foot = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 2, 18, 12) };
            foot.Children.Add(KeyCap("↑ ↓")); foot.Children.Add(Ui.Text("choisir", 11.5, FontWeights.Normal, "FaintText", new Thickness(6, 0, 16, 0)));
            foot.Children.Add(KeyCap("Entrée")); foot.Children.Add(Ui.Text("ouvrir", 11.5, FontWeights.Normal, "FaintText", new Thickness(6, 0, 16, 0)));
            foot.Children.Add(KeyCap("Ctrl K")); foot.Children.Add(Ui.Text("rouvrir de n'importe où dans MyDashboard", 11.5, FontWeights.Normal, "FaintText", new Thickness(6, 0, 0, 0)));
            foreach (UIElement c in foot.Children) { var fe = c as FrameworkElement; if (fe != null) fe.VerticalAlignment = VerticalAlignment.Center; }
            sp.Children.Add(foot);

            PreviewKeyDown += OnKey;
        }

        static Border KeyCap(string text)
        {
            var b = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 1, 6, 2), Background = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x24, 255, 255, 255)), BorderThickness = new Thickness(1) };
            b.Child = Ui.Text(text, 11, FontWeights.SemiBold, "SubText", new Thickness(0));
            return b;
        }

        public bool IsOpen { get { return Visibility == Visibility.Visible; } }

        public void Open(string text = "")
        {
            all = Search.Catalogue(shell.AllModules.Concat(new[] { shell.Find("settings") }).Where(m => m != null).Distinct().ToList(), shell.IsShown);
            AddNotes();
            Visibility = Visibility.Visible;
            box.Text = text ?? ""; box.CaretIndex = box.Text.Length;
            Fill();
            Anim.Pop(Children[0] as FrameworkElement);
            Dispatcher.BeginInvoke(new Action(() => { box.Focus(); Keyboard.Focus(box); }), DispatcherPriority.Input);
        }

        void AddNotes()
        {
            var notes = shell.Find("notes");
            if (notes == null || !shell.IsShown(notes)) return;
            try
            {
                foreach (var p in NotesApp.Store.Pages.Where(x => !string.IsNullOrWhiteSpace(x.Title)).Take(300))
                {
                    var page = p;
                    all.Add(new Search.Hit { Id = "note:" + p.Id, Kind = "Note", Label = p.Title, Sub = "Notes" + (string.IsNullOrEmpty(p.Folder) ? "" : "  ›  " + p.Folder), ModuleId = "notes",
                        Glyph = p.Kind == "board" ? "\uEE56" : "\uE70B", Colors = notes.Colors, Keys = p.Folder,
                        Run = () => { shell.Navigate("notes"); ((NotesApp.NotesModule)notes).OpenPage(page); } });
                }
            }
            catch { }
        }

        public void Close()
        {
            if (!IsOpen) return;
            Visibility = Visibility.Collapsed;
        }

        /// <summary>Pour les rendus et les tests : les résultats affichés.</summary>
        public List<Search.Hit> Shown { get { return shown; } }
        public string Query { get { return box.Text; } }

        void Fill()
        {
            list.Children.Clear();
            var q = box.Text.Trim();
            var recent = shell.Settings.SearchRecent ?? new List<string>();
            if (q.Length == 0)
            {
                // derniers choix, puis quelques idées
                shown = recent.Select(id => all.FirstOrDefault(h => h.Id == id)).Where(h => h != null).Take(5).ToList();
                foreach (var id in new[] { "lieu:monpc:Températures et capteurs", "lieu:systeme:Éteindre le PC plus tard", "lieu:fichiers:Chercher un fichier", "lieu:settings:Changer de style", "lieu:disque:Faire de la place" })
                {
                    if (shown.Count >= 7) break;
                    var h = all.FirstOrDefault(x => x.Id == id && !x.Off);
                    if (h != null && !shown.Contains(h)) shown.Add(h);
                }
                if (shown.Count > 0) list.Children.Add(Ui.Text(recent.Count > 0 ? "RÉCENTS ET IDÉES" : "QUELQUES IDÉES", 10.5, FontWeights.SemiBold, "FaintText", new Thickness(10, 4, 0, 6)));
            }
            else
            {
                shown = Search.Find(all, q, 8);
                // les derniers choix passent un peu devant à score égal
                shown = shown.OrderByDescending(h => h.Score + (recent.Contains(h.Id) ? 2 : 0)).ToList();
                var files = shell.Find("fichiers");
                if (q.Length >= 2 && files != null && shell.IsShown(files))
                    shown.Add(new Search.Hit { Id = "fichier", Kind = "Fichiers", Label = "Chercher « " + q + " » dans mes fichiers", Sub = "Sur tous les disques", ModuleId = "fichiers",
                        Glyph = "\uE721", Colors = files.Colors, Run = () => { shell.Navigate("fichiers"); ((FichiersApp.FichiersModule)files).FindFile(q); } });
            }
            empty.Text = shown.Count == 0 ? (q.Length == 0 ? "" : "Rien trouvé pour « " + q + " ». Essaie un autre mot : « température », « clip », « mot de passe »…") : "";
            empty.Visibility = empty.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            sel = 0;
            for (int i = 0; i < shown.Count; i++) list.Children.Add(Row(shown[i], i));
            Paint();
        }

        FrameworkElement Row(Search.Hit h, int index)
        {
            var g = new Grid { Margin = new Thickness(0, 1, 0, 1) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var tile = Ui.GlyphTile(h.Glyph, 32, 15, 9, h.Colors); tile.Effect = null; tile.Margin = new Thickness(0, 0, 12, 0);
            if (h.Off) tile.Opacity = .45;
            g.Children.Add(tile);
            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var name = Ui.Text(h.Label, 13.5, FontWeights.SemiBold, "Text", new Thickness(0)); name.TextTrimming = TextTrimming.CharacterEllipsis;
            var sub = Ui.Text(h.Sub ?? "", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)); sub.TextTrimming = TextTrimming.CharacterEllipsis;
            txt.Children.Add(name); if (!string.IsNullOrEmpty(h.Sub)) txt.Children.Add(sub);
            Grid.SetColumn(txt, 1); g.Children.Add(txt);
            var kind = Ui.Text(h.Kind, 11, FontWeights.Normal, "FaintText", new Thickness(12, 0, 4, 0)); kind.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(kind, 2); g.Children.Add(kind);
            var row = new Border { Child = g, CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 7, 10, 7), Cursor = Cursors.Hand, Background = Brushes.Transparent, Tag = index };
            row.MouseEnter += (s, e) => { sel = index; Paint(); };
            row.MouseLeftButtonUp += (s, e) => Choose(h);
            return row;
        }

        void Paint()
        {
            foreach (var b in list.Children.OfType<Border>())
            {
                bool on = b.Tag is int && (int)b.Tag == sel;
                if (on) b.SetResourceReference(Border.BackgroundProperty, "NavSel"); else b.Background = Brushes.Transparent;
                if (on) b.BringIntoView();
            }
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { Close(); e.Handled = true; return; }
            if (e.Key == Key.Down || e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None) { if (shown.Count > 0) sel = (sel + 1) % shown.Count; Paint(); e.Handled = true; return; }
            if (e.Key == Key.Up || e.Key == Key.Tab) { if (shown.Count > 0) sel = (sel + shown.Count - 1) % shown.Count; Paint(); e.Handled = true; return; }
            if (e.Key == Key.Enter) { if (sel < shown.Count) Choose(shown[sel]); e.Handled = true; }
        }

        void Choose(Search.Hit h)
        {
            Close();
            if (h.Id != "fichier")
            {
                var st = shell.Settings;
                if (st.SearchRecent == null) st.SearchRecent = new List<string>();
                st.SearchRecent.Remove(h.Id); st.SearchRecent.Insert(0, h.Id);
                if (st.SearchRecent.Count > 8) st.SearchRecent.RemoveRange(8, st.SearchRecent.Count - 8);
                if (!shell.Still) st.Save();
            }
            Go(shell, h);
        }

        /// <summary>Fait ce que le résultat promet.</summary>
        public static void Go(Shell shell, Search.Hit h)
        {
            if (h.Off)
            {
                shell.Navigate("settings");
                var s = shell.Find("settings");
                Later(shell, () => Search.Reach(s.View, new Search.Hit { Target = "Pages visibles" }));
                shell.Toast("« " + (shell.Find(h.ModuleId) ?? s).Title + " » est désactivé : active-le dans « Pages visibles »", "");
                return;
            }
            if (h.Run != null) { h.Run(); return; }
            shell.Navigate(h.ModuleId);
            var m = shell.Find(h.ModuleId);
            if (m == null || string.IsNullOrEmpty(h.Target)) return;
            Later(shell, () => Search.Reach(m.View, h));
        }

        /// <summary>Une fois la page affichée et mise en page.</summary>
        static void Later(Shell shell, Func<bool> act)
        {
            if (shell.Still) { act(); return; }
            shell.Dispatcher.BeginInvoke(new Action(() => act()), DispatcherPriority.Loaded);
        }
    }
}
