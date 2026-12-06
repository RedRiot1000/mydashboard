using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MyDashboard.SuggestionsApp
{
    /// <summary>« Suggestions » : les potes proposent des idées pour MyDashboard, votent et en discutent ; l'admin voit tout et dit ce qui est prévu.</summary>
    public class SuggestionsModule : Module
    {
        SuggPage page;
        public override string Id { get { return "suggestions"; } }
        public override string Title { get { return "Suggestions"; } }
        public override string Blurb { get { return "Propose des idées pour MyDashboard, vote pour celles des autres et discutez-en."; } }
        public override string Glyph { get { return ""; } }
        public override Color[] Colors { get { return SuggPage.Palette; } }
        protected override FrameworkElement Build() { page = new SuggPage(Shell.Current.Still); return page; }
        public override void OnShown() { page.Shown(); }
        public override void SelectTab(int i) { var v = View; page.Demo(i); }

        public static void AtStartup(Shell shell) { Feed.Start(shell); }

        public override HomeStatus GetHomeStatus()
        {
            var l = Feed.Last;
            if (!Api.Configured) return null;
            if (l == null) return new HomeStatus("Idées des potes, votes et commentaires", HomeStatus.Tone.Neutral);
            if (Api.IsAdmin)
            {
                int n = l.Count(s => s.Status == "nouvelle");
                return n > 0 ? new HomeStatus(n + " nouvelle" + (n > 1 ? "s" : "") + " à regarder", HomeStatus.Tone.Warn) : new HomeStatus(l.Count + " idée" + (l.Count > 1 ? "s" : ""), HomeStatus.Tone.Good);
            }
            int mine = l.Count(s => s.Mine);
            return new HomeStatus(l.Count + " idée" + (l.Count > 1 ? "s" : "") + (mine > 0 ? " · " + mine + " de toi" : ""), HomeStatus.Tone.Neutral);
        }
    }

    public class SuggPage : Grid
    {
        public static readonly Color[] Palette = { Modules.C("#B45309"), Modules.C("#F59E0B"), Modules.C("#FCD34D") };
        static readonly Color Green = Modules.C("#34D399"), Red = Modules.C("#F87171"), Amber = Modules.C("#FBBF24"), Blue = Modules.C("#60A5FA"), Violet = Modules.C("#A78BFA"), Grey = Modules.C("#9CA3AF");
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        readonly bool still;
        readonly StackPanel content = new StackPanel { Margin = new Thickness(0, 0, 10, 18) };
        readonly StackPanel topBox = new StackPanel(), formBox = new StackPanel(), listBox = new StackPanel(), adminBox = new StackPanel();

        List<Sugg> items;                     // null = pas encore lu
        bool loading; string error;
        string filter = "tout", sort = "votes", search = "";
        readonly HashSet<long> open = new HashSet<long>();
        readonly Dictionary<long, List<SComment>> comments = new Dictionary<long, List<SComment>>();
        readonly HashSet<long> commentsLoading = new HashSet<long>();
        readonly Dictionary<long, string> drafts = new Dictionary<long, string>();
        HashSet<long> fresh = new HashSet<long>();
        bool busy; string status;
        bool demo;

        // nouvelle idée
        bool composing; string fKind = "idee", fModule = "", fTitle = "", fBody = "", fPseudo = ""; BitmapSource fImage; string fError;
        // admin
        bool adminOpen; string adminError; string aUrl = "", aKey = "", aSecret = "";

        public SuggPage(bool still)
        {
            this.still = still;
            System.Windows.Documents.TextElement.SetFontFamily(this, (FontFamily)Application.Current.FindResource("Ui"));
            var outer = new DockPanel { Margin = new Thickness(28, 22, 18, 0) };
            Children.Add(outer);
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            titleRow.Children.Add(Ui.GlyphTile("", 42, 20, 13, Palette));
            var tt = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            tt.Children.Add(Ui.Text("Suggestions", 22, FontWeights.Bold, "Text", new Thickness(0)));
            tt.Children.Add(Ui.Text("Vos idées pour MyDashboard, en commun", 12, FontWeights.Normal, "FaintText", new Thickness(0, -2, 0, 0)));
            titleRow.Children.Add(tt);
            DockPanel.SetDock(titleRow, Dock.Top); outer.Children.Add(titleRow);
            content.Children.Add(topBox);
            content.Children.Add(formBox);
            content.Children.Add(listBox);
            content.Children.Add(adminBox);
            outer.Children.Add(new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Feed.Updated += () => { if (!demo && !busy && Feed.Last != null) { items = Feed.Last; Draw(); } };
            PreviewKeyDown += (s, e) =>
            {
                if (composing && e.Key == Key.V && (Keyboard.Modifiers & ModifierKeys.Control) != 0 && Clipboard.ContainsImage() && !(e.OriginalSource is TextBox && !Clipboard.ContainsImage()))
                { PasteImage(); e.Handled = true; }
            };
            AllowDrop = true;
            Drop += (s, e) =>
            {
                if (!composing || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                var f = ((string[])e.Data.GetData(DataFormats.FileDrop)).FirstOrDefault();
                if (f != null) LoadImageFile(f);
            };
            Draw();
        }

        public void Shown()
        {
            if (demo) return;
            if (Feed.Last != null && items == null) items = Feed.Last;
            Load();
        }

        // =============================================================== données

        void Load()
        {
            if (still || loading || !Api.Configured) { Draw(); return; }
            loading = true; error = null;
            Draw();
            Task.Run(() => Api.List()).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                loading = false;
                if (t.IsFaulted) { error = t.Exception.InnerException.Message; Draw(); return; }
                var seen = Feed.Seen;
                items = t.Result;
                fresh = new HashSet<long>(seen == null ? Enumerable.Empty<long>() : items.Where(s => { string st; return !seen.TryGetValue(s.Id.ToString(), out st) || st != s.Stamp; }).Select(s => s.Id));
                Feed.Remember(items, true);
                Feed.MarkSeen(items);
                foreach (var id in open.ToList()) LoadComments(id, true);
                Draw();
            })));
        }

        void LoadComments(long id, bool force)
        {
            if (demo || commentsLoading.Contains(id) || (!force && comments.ContainsKey(id))) return;
            commentsLoading.Add(id);
            Task.Run(() => Api.Comments(id)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                commentsLoading.Remove(id);
                comments[id] = t.IsFaulted ? new List<SComment> { new SComment { Author = "", Body = "Commentaires illisibles : " + t.Exception.InnerException.Message } } : t.Result;
                Draw();
            })));
        }

        /// <summary>Lance une action en ligne, puis relit la liste.</summary>
        void Act(string what, Func<string> work, Action after = null)
        {
            if (still || busy) return;
            busy = true; status = what; Draw();
            Task.Run(work).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                busy = false;
                status = t.IsFaulted ? "Pas fait : " + t.Exception.InnerException.Message : t.Result;
                if (!t.IsFaulted && after != null) after();
                if (!t.IsFaulted) ReloadQuiet(); else Draw();
            })));
        }

        void ReloadQuiet()
        {
            Task.Run(() => Api.List()).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!t.IsFaulted)
                {
                    items = t.Result;
                    Feed.Remember(items, false);   // mes propres actions ne déclenchent pas d'alerte
                    Feed.MarkSeen(items);
                }
                Draw();
            })));
        }

        // =============================================================== affichage

        void Draw()
        {
            DrawTop();
            DrawForm();
            DrawList();
            DrawAdmin();
        }

        static TextBlock Small(string s, string key = "FaintText", double top = 6)
        {
            var t = Ui.Text(s, 12, FontWeights.Normal, key, new Thickness(0, top, 8, 0)); t.TextWrapping = TextWrapping.Wrap; return t;
        }

        static TextBlock Colored(string s, Color c, double size = 12.5, double top = 6)
        {
            var t = Ui.Text(s, size, FontWeights.SemiBold, "Text", new Thickness(0, top, 0, 0)); t.Foreground = new SolidColorBrush(c); t.TextWrapping = TextWrapping.Wrap; return t;
        }

        static RadioButton Chip(string group, string text, bool on, Action pick)
        {
            var rb = new RadioButton { Content = text, GroupName = group, IsChecked = on, Margin = new Thickness(0, 0, 6, 6) };
            rb.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
            rb.Checked += (s, e) => pick();
            return rb;
        }

        static TextBox Field(string placeholder, string text, double width, Action<string> changed, bool multi = false)
        {
            var t = new TextBox { Text = text, Tag = placeholder, HorizontalAlignment = width > 0 ? HorizontalAlignment.Left : HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 8, 6) };
            if (width > 0) t.Width = width;
            t.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            if (multi) { t.AcceptsReturn = true; t.TextWrapping = TextWrapping.Wrap; t.MinHeight = 90; t.MaxHeight = 260; t.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; t.VerticalContentAlignment = VerticalAlignment.Top; }
            t.TextChanged += (s, e) => changed(t.Text);
            return t;
        }

        static Color StatusColor(string s)
        {
            return s == "etude" ? Blue : s == "prevue" ? Violet : s == "faite" ? Green : s == "refusee" ? Grey : Amber;
        }

        static Border Badge(string text, Color c)
        {
            var b = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 2, 9, 3), Background = new SolidColorBrush(Color.FromArgb(0x30, c.R, c.G, c.B)), VerticalAlignment = VerticalAlignment.Center };
            var t = Ui.Text(text, 11.5, FontWeights.SemiBold, "Text", new Thickness(0)); t.Foreground = new SolidColorBrush(c);
            b.Child = t;
            return b;
        }

        static string Ago(DateTime t)
        {
            if (t == DateTime.MinValue) return "";
            var d = DateTime.Now - t;
            if (d.TotalMinutes < 1) return "à l'instant";
            if (d.TotalMinutes < 60) return "il y a " + (int)d.TotalMinutes + " min";
            if (d.TotalHours < 24) return "il y a " + (int)d.TotalHours + " h";
            if (d.TotalDays < 2) return "hier";
            if (d.TotalDays < 30) return "il y a " + (int)d.TotalDays + " jours";
            return "le " + t.ToString("d MMM yyyy", Fr);
        }

        void DrawTop()
        {
            topBox.Children.Clear();
            var sp = new StackPanel();
            var head = new DockPanel();
            var btns = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(btns, Dock.Right);
            var add = Ui.Button("Primary", Ui.IconLabel("", "Nouvelle suggestion"), () => { composing = true; fError = null; Draw(); });
            add.IsEnabled = (!still || demo) && Api.Configured && !composing; add.Margin = new Thickness(0, 0, 8, 0);
            var refresh = Ui.Button("Ghost", Ui.IconLabel("", "Actualiser"), Load);
            refresh.IsEnabled = !still && Api.Configured && !loading;
            btns.Children.Add(add); btns.Children.Add(refresh);
            head.Children.Add(btns);
            var intro = Small("Propose une idée ou signale un bug, vote pour les idées des autres (le plus de votes passe en premier) et discutez-en dans les commentaires. "
                + "L'admin voit tout et indique ce qui est à l'étude, prévu ou fait." + (Api.IsAdmin ? "" : " Ton pseudo s'affiche à côté de ce que tu écris."), "SubText", 0);
            intro.Margin = new Thickness(0, 2, 16, 0);
            head.Children.Add(intro);
            sp.Children.Add(head);
            if (Api.IsAdmin)
            {
                var ab = Badge("Mode admin : tu peux changer les statuts, répondre en admin et supprimer", Violet); ab.HorizontalAlignment = HorizontalAlignment.Left; ab.Margin = new Thickness(0, 10, 0, 0);
                sp.Children.Add(ab);
            }
            if (!Api.Configured)
            {
                sp.Children.Add(Colored("Les suggestions ne sont pas encore branchées : l'admin doit d'abord créer la base en ligne.", Amber, 13, 12));
            }
            else
            {
                // filtres
                var fw = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
                var all = items ?? new List<Sugg>();
                Func<string, int> count = f => all.Count(s => Match(s, f));
                foreach (var f in new[] { new[] { "tout", "Toutes" }, new[] { "nouvelle", "Nouvelles" }, new[] { "etude", "À l'étude" }, new[] { "prevue", "Prévues" }, new[] { "faite", "Faites" }, new[] { "refusee", "Pas retenues" }, new[] { "miennes", "Les miennes" } })
                {
                    var key = f[0]; int n = count(key);
                    if (n == 0 && key != "tout" && key != filter) continue;
                    fw.Children.Add(Chip("sg-filter", f[1] + "  " + n, filter == key, () => { filter = key; DrawList(); }));
                }
                sp.Children.Add(fw);
                var sw = new DockPanel { Margin = new Thickness(0, 0, 0, 0) };
                var sorts = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(sorts, Dock.Right);
                foreach (var s in new[] { new[] { "votes", "Plus votées" }, new[] { "recentes", "Récentes" }, new[] { "activite", "Dernière activité" } })
                { var k = s[0]; sorts.Children.Add(Chip("sg-sort", s[1], sort == k, () => { sort = k; DrawList(); })); }
                sw.Children.Add(sorts);
                var q = Field("Chercher dans les idées…", search, 300, v => { search = v; DrawList(); });
                sw.Children.Add(q);
                sp.Children.Add(sw);
                if (loading) sp.Children.Add(Small("Lecture…", "SubText", 2));
                if (error != null) sp.Children.Add(Colored("Impossible de lire les suggestions : " + error, Red, 12.5, 4));
                if (status != null) sp.Children.Add(Small((busy ? "… " : "") + status, busy ? "Text" : "SubText", 2));
            }
            var c = Ui.Card(sp, new Thickness(20, 16, 20, 14)); c.Margin = new Thickness(0, 0, 0, 12);
            topBox.Children.Add(c);
        }

        static bool Match(Sugg s, string f)
        {
            if (f == "tout") return true;
            if (f == "miennes") return s.Mine;
            return s.Status == f;
        }

        // ---------------------------------------------------------------- nouvelle idée

        void DrawForm()
        {
            formBox.Children.Clear();
            if (!composing) return;
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text("Nouvelle suggestion", 15, FontWeights.SemiBold, "Text", new Thickness(0, 0, 0, 10)));
            if (Api.Me.Pseudo.Length == 0)
            {
                if (fPseudo.Length == 0) fPseudo = Environment.UserName;
                sp.Children.Add(Row("Ton pseudo", Field("comment les autres te voient", fPseudo, 220, v => fPseudo = v)));
            }
            var kinds = new WrapPanel();
            foreach (var k in Api.Kinds) { var kk = k[0]; kinds.Children.Add(Chip("sg-kind", k[1], fKind == kk, () => fKind = kk)); }
            sp.Children.Add(Row("C'est", kinds));
            var names = new List<string> { "Tout MyDashboard", "Un nouvel outil" };
            if (Shell.Current != null) names.AddRange(Shell.Current.AllModules.Where(m => m.Id != "home" && m.Id != "suggestions").Select(m => m.Title).OrderBy(x => x));
            if (!names.Contains(fModule)) fModule = names[0];
            var mods = Ui.Button("Ghost", Ui.IconLabel("", fModule), null);
            mods.HorizontalAlignment = HorizontalAlignment.Left; mods.Margin = new Thickness(0, 0, 0, 6);
            var menu = new ContextMenu();
            foreach (var n in names)
            {
                var nn = n;
                var mi = new MenuItem { Header = n, IsCheckable = true, IsChecked = n == fModule };
                mi.Click += (s, e) => { fModule = nn; DrawForm(); };
                menu.Items.Add(mi);
                if (n == "Un nouvel outil") menu.Items.Add(new Separator());
            }
            mods.ContextMenu = menu;
            mods.Click += (s, e) => { menu.PlacementTarget = mods; menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; menu.IsOpen = true; };
            sp.Children.Add(Row("Pour", mods));
            sp.Children.Add(Row("Titre", Field("en quelques mots, ex. « Mode sombre pour les notes »", fTitle, 520, v => fTitle = v)));
            sp.Children.Add(Row("Détails", Field("explique ton idée : à quoi ça servirait, comment tu l'imagines…", fBody, -1, v => fBody = v, true)));
            var img = new StackPanel();
            var ib = new WrapPanel();
            var paste = Ui.Button("Ghost", Ui.IconLabel("", "Coller une capture (Ctrl+V)"), PasteImage); paste.Margin = new Thickness(0, 0, 8, 6);
            var pick = Ui.Button("Ghost", Ui.IconLabel("", "Choisir une image"), PickImage); pick.Margin = new Thickness(0, 0, 8, 6);
            ib.Children.Add(paste); ib.Children.Add(pick);
            if (fImage != null) { var rm = Ui.Button("Link", Ui.IconLabel("", "Retirer l'image"), () => { fImage = null; DrawForm(); }); rm.Margin = new Thickness(0, 0, 0, 6); ib.Children.Add(rm); }
            img.Children.Add(ib);
            if (fImage != null)
            {
                var im = new Image { Source = fImage, MaxWidth = 360, MaxHeight = 200, HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform };
                img.Children.Add(new Border { Child = im, CornerRadius = new CornerRadius(6), ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 4) });
            }
            else img.Children.Add(Small("Facultatif. Astuce : Windows + Maj + S pour capturer une zone de l'écran, puis « Coller ». On peut aussi glisser une image ici.", "FaintText", 0));
            sp.Children.Add(Row("Capture", img));
            var br = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(130, 10, 0, 0) };
            var send = Ui.Button("Primary", Ui.IconLabel("", busy ? "Envoi…" : "Envoyer"), Submit); send.Margin = new Thickness(0, 0, 8, 0); send.IsEnabled = !still && !busy;
            var cancel = Ui.Button("Ghost", "Annuler", () => { composing = false; fError = null; Draw(); });
            br.Children.Add(send); br.Children.Add(cancel);
            sp.Children.Add(br);
            if (fError != null) { var e = Colored(fError, Red, 12.5, 8); e.Margin = new Thickness(130, 8, 0, 0); sp.Children.Add(e); }
            var c = Ui.Card(sp, new Thickness(20, 16, 20, 18)); c.Margin = new Thickness(0, 0, 0, 12);
            c.BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, Palette[1].R, Palette[1].G, Palette[1].B)); c.BorderThickness = new Thickness(1);
            formBox.Children.Add(c);
        }

        static UIElement Row(string label, params UIElement[] els)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var l = Ui.Text(label, 13, FontWeights.Normal, "SubText", new Thickness(0, 7, 10, 0)); l.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(l);
            var sp = new StackPanel();
            foreach (var e in els) sp.Children.Add(e);
            Grid.SetColumn(sp, 1); g.Children.Add(sp);
            return g;
        }

        void PasteImage()
        {
            try
            {
                if (Clipboard.ContainsImage()) { fImage = Clipboard.GetImage(); fError = null; }
                else if (Clipboard.ContainsFileDropList()) { var f = Clipboard.GetFileDropList().Cast<string>().FirstOrDefault(); if (f != null) { LoadImageFile(f); return; } }
                else fError = "Le presse-papiers ne contient pas d'image. Fais Windows + Maj + S, choisis une zone, puis recommence.";
            }
            catch (Exception ex) { fError = "Image illisible : " + ex.Message; }
            DrawForm();
        }

        void PickImage()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp|Tous les fichiers|*.*" };
            if (dlg.ShowDialog() == true) LoadImageFile(dlg.FileName);
        }

        void LoadImageFile(string f)
        {
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.UriSource = new Uri(f); bi.EndInit(); bi.Freeze();
                fImage = bi; fError = null;
            }
            catch (Exception ex) { fError = "Image illisible : " + ex.Message; }
            DrawForm();
        }

        /// <summary>La capture prête à envoyer : 1600 px de large au plus, en JPEG, moins de 2 Mo.</summary>
        public static byte[] Jpeg(BitmapSource src)
        {
            BitmapSource b = src;
            double k = Math.Min(1.0, 1600.0 / Math.Max(src.PixelWidth, src.PixelHeight));
            if (k < 1) b = new TransformedBitmap(src, new ScaleTransform(k, k));
            if (b.Format != PixelFormats.Bgr24 && b.Format != PixelFormats.Bgr32) b = new FormatConvertedBitmap(b, PixelFormats.Bgr24, null, 0);
            foreach (var q in new[] { 88, 75, 60, 45 })
            {
                var enc = new JpegBitmapEncoder { QualityLevel = q };
                enc.Frames.Add(BitmapFrame.Create(b));
                using (var ms = new MemoryStream()) { enc.Save(ms); if (ms.Length < 1900 * 1024 || q == 45) return ms.ToArray(); }
            }
            return null;
        }

        void Submit()
        {
            if (still || busy) return;
            var pseudo = Api.Me.Pseudo.Length > 0 ? Api.Me.Pseudo : fPseudo.Trim();
            if (pseudo.Length == 0) { fError = "Choisis un pseudo."; DrawForm(); return; }
            if (pseudo.Length > 40) pseudo = pseudo.Substring(0, 40);
            if (fTitle.Trim().Length < 3) { fError = "Donne un titre à ton idée (3 lettres au moins)."; DrawForm(); return; }
            if (fTitle.Trim().Length > 120) { fError = "Titre trop long (120 caractères au plus) : mets le reste dans les détails."; DrawForm(); return; }
            if (fBody.Length > 4000) { fError = "Détails trop longs (4 000 caractères au plus)."; DrawForm(); return; }
            if (Api.Me.Pseudo.Length == 0) { Api.Me.Pseudo = pseudo; Api.SaveMe(); }
            byte[] jpg = null;
            try { if (fImage != null) jpg = Jpeg(fImage); } catch (Exception ex) { fError = "Image illisible : " + ex.Message; DrawForm(); return; }
            string kind = fKind, mod = fModule, title = fTitle.Trim(), body = fBody.Trim();
            fError = null;
            Act("Envoi de ta suggestion…", () =>
            {
                string name = jpg != null ? Api.Upload(jpg, false) : null;
                Api.Add(kind, mod, title, body, name);
                return "Suggestion envoyée, merci ! Les autres peuvent maintenant voter et commenter.";
            }, () => { composing = false; fTitle = ""; fBody = ""; fImage = null; fKind = "idee"; filter = "tout"; sort = "recentes"; });
        }

        // ---------------------------------------------------------------- liste

        void DrawList()
        {
            listBox.Children.Clear();
            if (!Api.Configured) return;
            if (items == null) return;
            var q = Notes(search);
            IEnumerable<Sugg> l = items.Where(s => Match(s, filter) && (q.Length == 0 || q.All(w => Fold(s.Title + " " + s.Body + " " + s.Author + " " + s.Module).Contains(w))));
            l = sort == "recentes" ? l.OrderByDescending(s => s.Created)
              : sort == "activite" ? l.OrderByDescending(s => new[] { s.Updated, s.LastComment, s.Created }.Max())
              : l.OrderBy(s => s.Status == "faite" || s.Status == "refusee" ? 1 : 0).ThenByDescending(s => s.Votes).ThenByDescending(s => s.Created);
            var list = l.ToList();
            if (list.Count == 0)
            {
                listBox.Children.Add(Ui.Card(Small(items.Count == 0 ? "Aucune suggestion pour l'instant. Lance-toi : « Nouvelle suggestion » !" : "Rien ne correspond.", "SubText", 0), new Thickness(20, 14, 20, 14)));
                return;
            }
            foreach (var s in list) listBox.Children.Add(Item(s));
        }

        static string[] Notes(string q) { return Fold(q).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); }
        static string Fold(string s) { return NotesApp.Store.Fold(s); }

        UIElement Item(Sugg s)
        {
            bool isOpen = open.Contains(s.Id);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            g.ColumnDefinitions.Add(new ColumnDefinition());

            // vote
            var vp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var arrow = Ui.Icon("", 14); arrow.HorizontalAlignment = HorizontalAlignment.Center;
            var num = Ui.Text(s.Votes.ToString(), 15, FontWeights.Bold, "Text", new Thickness(0, 2, 0, 0), TextAlignment.Center);
            vp.Children.Add(arrow); vp.Children.Add(num);
            var vote = new Button { Content = vp, Width = 48, Height = 54, VerticalAlignment = VerticalAlignment.Top, ToolTip = s.Voted ? "Tu as voté : clique pour retirer ton vote" : "Voter pour cette idée" };
            vote.SetResourceReference(FrameworkElement.StyleProperty, "Ghost");
            if (s.Voted)
            {
                vote.Background = new SolidColorBrush(Color.FromArgb(0x40, Palette[1].R, Palette[1].G, Palette[1].B));
                arrow.Foreground = num.Foreground = new SolidColorBrush(Palette[2]);
            }
            vote.IsEnabled = !still && !busy;
            vote.Click += (a, b) => Act(s.Voted ? "Vote retiré…" : "Vote…", () => { Api.ToggleVote(s.Id); return null; });
            g.Children.Add(vote);

            // corps
            var body = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
            Grid.SetColumn(body, 1);
            var head = new DockPanel { Cursor = Cursors.Hand, Background = Brushes.Transparent };
            var badge = Badge(Api.StatusLabel(s.Status) + (s.Version.Length > 0 && (s.Status == "prevue" || s.Status == "faite") ? " · " + s.Version : ""), StatusColor(s.Status));
            DockPanel.SetDock(badge, Dock.Right); head.Children.Add(badge);
            var tp = new StackPanel();
            var tl = new StackPanel { Orientation = Orientation.Horizontal };
            if (fresh.Contains(s.Id)) { var dot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Palette[1]), Margin = new Thickness(0, 1, 8, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Du nouveau depuis ta dernière visite" }; tl.Children.Add(dot); }
            var title = Ui.Text(s.Title, 14.5, FontWeights.SemiBold, "Text", new Thickness(0)); title.TextWrapping = TextWrapping.Wrap; title.MaxWidth = 760;
            tl.Children.Add(title);
            tp.Children.Add(tl);
            var meta = new List<string> { Api.KindLabel(s.Kind) };
            if (s.Module.Length > 0) meta.Add(s.Module);
            meta.Add("par " + s.Author + (s.Mine ? " (toi)" : "") + ", " + Ago(s.Created));
            if (s.Comments > 0) meta.Add(s.Comments + " commentaire" + (s.Comments > 1 ? "s" : ""));
            if (!string.IsNullOrEmpty(s.Image)) meta.Add("capture jointe");
            tp.Children.Add(Small(string.Join("  ·  ", meta), "FaintText", 3));
            head.Children.Add(tp);
            head.MouseLeftButtonUp += (a, b) => { if (open.Contains(s.Id)) open.Remove(s.Id); else { open.Add(s.Id); LoadComments(s.Id, false); } DrawList(); };
            body.Children.Add(head);

            if (isOpen) body.Children.Add(Details(s));
            else if (s.Body.Length > 0)
            {
                var pv = Small(s.Body.Replace("\r", " ").Replace("\n", " "), "SubText", 6); pv.TextWrapping = TextWrapping.NoWrap; pv.TextTrimming = TextTrimming.CharacterEllipsis;
                body.Children.Add(pv);
            }
            g.Children.Add(body);
            var c = Ui.Card(g, new Thickness(12, 14, 20, 14)); c.Margin = new Thickness(0, 0, 0, 10);
            if (s.Status == "faite" || s.Status == "refusee") c.Opacity = 0.85;
            return c;
        }

        UIElement Details(Sugg s)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            if (s.Body.Length > 0) { var b = Ui.Text(s.Body, 13, FontWeights.Normal, "Text", new Thickness(0)); b.TextWrapping = TextWrapping.Wrap; sp.Children.Add(b); }
            var url = Api.ImageUrl(s.Image);
            if (url != null)
            {
                var im = new Image { MaxWidth = 520, MaxHeight = 320, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, Cursor = Cursors.Hand, ToolTip = "Ouvrir en grand" };
                try { if (!demo) { var bi = new BitmapImage(); bi.BeginInit(); bi.UriSource = new Uri(url); bi.CacheOption = BitmapCacheOption.OnLoad; bi.EndInit(); im.Source = bi; } } catch { }
                im.MouseLeftButtonUp += (a, e) => { try { Process.Start(url); } catch { } };
                var frame = new Border { Child = im, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(6), MinHeight = demo ? 120 : 0, MinWidth = demo ? 220 : 0 };
                frame.SetResourceReference(Border.BackgroundProperty, "Line");
                sp.Children.Add(frame);
            }
            if (s.AdminNote.Length > 0)
            {
                var np = new StackPanel();
                var nt = Ui.Text("Réponse de l'admin", 12, FontWeights.SemiBold, "Text", new Thickness(0)); nt.Foreground = new SolidColorBrush(Violet);
                np.Children.Add(nt);
                var nb = Ui.Text(s.AdminNote, 13, FontWeights.Normal, "Text", new Thickness(0, 3, 0, 0)); nb.TextWrapping = TextWrapping.Wrap;
                np.Children.Add(nb);
                sp.Children.Add(new Border { Child = np, Padding = new Thickness(12, 8, 12, 10), Margin = new Thickness(0, 10, 0, 0), CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromArgb(0x22, Violet.R, Violet.G, Violet.B)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, Violet.R, Violet.G, Violet.B)), BorderThickness = new Thickness(1, 0, 0, 0) });
            }

            // commentaires
            var cs = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            cs.Children.Add(Ui.Text("COMMENTAIRES", 11, FontWeights.SemiBold, "FaintText", new Thickness(0, 0, 0, 4)));
            List<SComment> l;
            if (!comments.TryGetValue(s.Id, out l)) cs.Children.Add(Small(s.Comments == 0 ? "Pas encore de commentaire." : "Lecture des commentaires…", "SubText", 2));
            else if (l.Count == 0) cs.Children.Add(Small("Pas encore de commentaire.", "SubText", 2));
            else foreach (var cm in l) cs.Children.Add(CommentRow(s, cm));
            string draft; drafts.TryGetValue(s.Id, out draft);
            var cb = Field(Api.Me.Pseudo.Length == 0 ? "ton commentaire (ton pseudo te sera demandé en proposant une idée ; en attendant : « " + Environment.UserName + " »)" : "ton commentaire…", draft ?? "", -1, v => drafts[s.Id] = v, true);
            cb.MinHeight = 44; cb.Margin = new Thickness(0, 8, 0, 6);
            cs.Children.Add(cb);
            var cr = new StackPanel { Orientation = Orientation.Horizontal };
            var send = Ui.Button("Ghost", Ui.IconLabel("", Api.IsAdmin ? "Répondre (admin)" : "Commenter"), () =>
            {
                string txt; drafts.TryGetValue(s.Id, out txt); txt = (txt ?? "").Trim();
                if (txt.Length == 0) return;
                if (txt.Length > 2000) { status = "Commentaire trop long (2 000 caractères au plus)."; Draw(); return; }
                if (Api.Me.Pseudo.Length == 0) { Api.Me.Pseudo = Environment.UserName; Api.SaveMe(); }
                Act("Envoi du commentaire…", () => { Api.Comment(s.Id, txt); return null; }, () => { drafts.Remove(s.Id); LoadComments(s.Id, true); });
            });
            send.IsEnabled = !still && !busy; send.Margin = new Thickness(0, 0, 8, 0);
            cr.Children.Add(send);
            if (s.Mine && s.Status == "nouvelle" && !Api.IsAdmin)
            {
                var del = Ui.Button("Link", Ui.IconLabel("", "Retirer mon idée"), () =>
                {
                    if (MessageBox.Show("Retirer « " + s.Title + " » ? Les votes et commentaires partent avec.", "Suggestions", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    Act("Retrait…", () => Api.DeleteOwn(s.Id) ? "Idée retirée." : "Pas retirée : l'admin l'a déjà prise en main.", () => open.Remove(s.Id));
                });
                del.IsEnabled = !still && !busy;
                cr.Children.Add(del);
            }
            cs.Children.Add(cr);
            sp.Children.Add(cs);

            if (Api.IsAdmin) sp.Children.Add(AdminTools(s));
            return sp;
        }

        UIElement CommentRow(Sugg s, SComment cm)
        {
            var p = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            var h = new StackPanel { Orientation = Orientation.Horizontal };
            var who = Ui.Text(cm.Author + (cm.Mine ? " (toi)" : ""), 12.5, FontWeights.SemiBold, "Text", new Thickness(0));
            if (cm.IsAdmin) who.Foreground = new SolidColorBrush(Violet);
            h.Children.Add(who);
            if (cm.IsAdmin) { var b = Badge("admin", Violet); b.Margin = new Thickness(6, 0, 0, 0); b.Padding = new Thickness(6, 0, 6, 1); h.Children.Add(b); }
            h.Children.Add(Ui.Text("  " + Ago(cm.Created), 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)));
            if ((cm.Mine && !cm.IsAdmin) || Api.IsAdmin)
            {
                var del = Ui.Button("Link", "supprimer", () =>
                {
                    Act("Suppression du commentaire…", () => { if (Api.IsAdmin) Api.DeleteComment(cm.Id); else Api.DeleteOwnComment(cm.Id); return null; }, () => LoadComments(s.Id, true));
                });
                del.Margin = new Thickness(10, -3, 0, 0); del.IsEnabled = !still && !busy; del.FontSize = 11.5;
                h.Children.Add(del);
            }
            p.Children.Add(h);
            var t = Ui.Text(cm.Body, 13, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0)); t.TextWrapping = TextWrapping.Wrap;
            p.Children.Add(t);
            return p;
        }

        UIElement AdminTools(Sugg s)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            var line = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 10, 0, 0), Child = sp };
            line.SetResourceReference(Border.BorderBrushProperty, "Line");
            var t = Ui.Text("ADMIN", 11, FontWeights.SemiBold, "Text", new Thickness(0, 0, 0, 6)); t.Foreground = new SolidColorBrush(Violet);
            sp.Children.Add(t);
            string st = s.Status, ver = s.Version, note = s.AdminNote;
            var chips = new WrapPanel();
            foreach (var x in Api.Statuses) { var k = x[0]; chips.Children.Add(Chip("sg-st-" + s.Id, x[1], st == k, () => st = k)); }
            sp.Children.Add(chips);
            var vr = new StackPanel { Orientation = Orientation.Horizontal };
            vr.Children.Add(Ui.Text("Version :", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 7, 8, 0)));
            vr.Children.Add(Field("ex. 0.3.9", ver, 100, v => ver = v));
            sp.Children.Add(vr);
            sp.Children.Add(Field("réponse visible par tous (facultatif) : pourquoi, quand, comment…", note, -1, v => note = v, true));
            var br = new StackPanel { Orientation = Orientation.Horizontal };
            var save = Ui.Button("Primary", Ui.IconLabel("", "Enregistrer"), () =>
            {
                Act("Enregistrement…", () => { Api.SetStatus(s.Id, st, ver.Trim(), note.Trim()); return "« " + s.Title + " » : " + Api.StatusLabel(st) + "."; });
            });
            save.IsEnabled = !still && !busy; save.Margin = new Thickness(0, 0, 8, 0);
            var del = Ui.Button("Ghost", Ui.IconLabel("", "Supprimer l'idée"), () =>
            {
                if (MessageBox.Show("Supprimer « " + s.Title + " » pour tout le monde, avec ses votes, ses commentaires et sa capture ?", "Suggestions", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                Act("Suppression…", () => { Api.Delete(s); return "Idée supprimée."; }, () => open.Remove(s.Id));
            });
            del.IsEnabled = !still && !busy;
            br.Children.Add(save); br.Children.Add(del);
            sp.Children.Add(br);
            return line;
        }

        // ---------------------------------------------------------------- réglages de l'admin

        void DrawAdmin()
        {
            adminBox.Children.Clear();
            var sp = new StackPanel { Margin = new Thickness(4, 6, 0, 0) };
            if (!adminOpen)
            {
                var l = Ui.Button("Link", Api.IsAdmin ? "Réglages admin" : "Je suis l'admin", () => { adminOpen = true; adminError = null; aUrl = Api.Url; aKey = Api.Key; DrawAdmin(); });
                l.HorizontalAlignment = HorizontalAlignment.Left; l.Opacity = 0.7; l.FontSize = 11.5;
                sp.Children.Add(l);
                adminBox.Children.Add(sp);
                return;
            }
            var p = new StackPanel();
            p.Children.Add(Ui.Text("Réglages admin", 15, FontWeights.SemiBold, "Text", new Thickness(0, 0, 0, 4)));
            p.Children.Add(Small("La base en ligne (Supabase) : son adresse et sa clé publique (« publishable ») sont rangées dans MyDashboard pour tout le monde. La clé secrète (« secret ») donne les droits d'admin : elle reste chiffrée sur ce PC, ne la donne à personne.", "SubText", 0));
            if (!string.IsNullOrEmpty(Api.BuiltInUrl)) p.Children.Add(Small("Adresse intégrée : " + Api.BuiltInUrl, "FaintText", 6));
            else
            {
                p.Children.Add(Row("Adresse", Field("https://xxxx.supabase.co", aUrl, 420, v => aUrl = v)));
                p.Children.Add(Row("Clé publique", Field("sb_publishable_…", aKey, 420, v => aKey = v)));
            }
            var sec = new PasswordBox { Width = 420, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 8, 6) };
            sec.SetResourceReference(FrameworkElement.StyleProperty, "PwField");
            sec.PasswordChanged += (a, b) => aSecret = sec.Password;
            p.Children.Add(Row("Clé secrète", sec, Small(Api.IsAdmin ? "Enregistrée. Laisse vide pour la garder." : "Supabase → Project Settings → API Keys → Secret keys.", "FaintText", 0)));
            var br = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(130, 6, 0, 0) };
            var ok = Ui.Button("Primary", "Enregistrer", SaveAdmin); ok.Margin = new Thickness(0, 0, 8, 0); ok.IsEnabled = !still && !busy;
            br.Children.Add(ok);
            if (Api.IsAdmin) { var off = Ui.Button("Ghost", "Quitter le mode admin", () => { Api.SetAdminKey(null); adminOpen = false; Draw(); }); off.Margin = new Thickness(0, 0, 8, 0); br.Children.Add(off); }
            br.Children.Add(Ui.Button("Ghost", "Fermer", () => { adminOpen = false; DrawAdmin(); }));
            p.Children.Add(br);
            if (adminError != null) { var e = Colored(adminError, Red, 12.5, 8); e.Margin = new Thickness(130, 8, 0, 0); p.Children.Add(e); }
            var c = Ui.Card(p, new Thickness(20, 16, 20, 16)); c.Margin = new Thickness(0, 6, 0, 0);
            adminBox.Children.Add(c);
        }

        void SaveAdmin()
        {
            if (string.IsNullOrEmpty(Api.BuiltInUrl))
            {
                if (!aUrl.Trim().StartsWith("https://", StringComparison.OrdinalIgnoreCase)) { adminError = "L'adresse doit commencer par https:// (Supabase → Project Settings → Data API → URL)."; DrawAdmin(); return; }
                if (aKey.Trim().Length < 20) { adminError = "Colle la clé publique (« publishable »)."; DrawAdmin(); return; }
                Api.SaveServer(aUrl, aKey);
            }
            var secret = aSecret.Trim();
            if (secret.Length == 0) { adminOpen = false; adminError = null; Load(); return; }
            if (secret.StartsWith("sb_publishable_", StringComparison.Ordinal)) { adminError = "Ça, c'est la clé publique : il faut la clé « secret » (sb_secret_…)."; DrawAdmin(); return; }
            busy = true; DrawAdmin();
            Task.Run(() => { string err; bool good = Api.CheckAdminKey(secret, out err); return good ? null : err; }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                busy = false;
                if (t.Result != null) { adminError = "Clé refusée : " + t.Result; DrawAdmin(); return; }
                Api.SetAdminKey(secret); aSecret = ""; adminOpen = false; adminError = null;
                status = "Mode admin activé sur ce PC.";
                Load();
            })));
        }

        // =============================================================== rendus

        /// <summary>0 : liste d'exemple ; 1 : une idée ouverte en mode admin ; 2 : nouvelle suggestion ; 3 : pas encore branché.</summary>
        public void Demo(int i)
        {
            demo = true;
            Api.NoDisk = true;
            if (i == 3) { Api.OverrideUrl = ""; Api.OverrideKey = ""; items = null; adminOpen = true; Draw(); return; }
            Api.OverrideUrl = "https://exemple.supabase.co"; Api.OverrideKey = "sb_publishable_demo";
            Api.Me.Pseudo = "Scotty";
            var now = DateTime.Now;
            items = new List<Sugg> {
                new Sugg { Id = 1, Title = "Un mode « ne pas déranger » pendant les parties", Body = "Quand un jeu est en plein écran, que MyDashboard garde ses alertes pour plus tard au lieu d'afficher des bulles.", Kind = "idee", Module = "Tout MyDashboard", Author = "Léo", Created = now.AddDays(-3), Updated = now.AddHours(-5), Votes = 5, Comments = 3, Voted = true, Status = "prevue", Version = "0.3.9", AdminNote = "Bonne idée : ce sera fait avec la détection des jeux de PC à Jour." },
                new Sugg { Id = 2, Title = "Le test de débit garde un historique en graphique", Body = "Pour voir si la connexion baisse le soir.", Kind = "amelioration", Module = "Trafic réseau", Author = "Mathis", Created = now.AddDays(-1), Votes = 3, Comments = 1, Status = "etude", Image = "x.jpg" },
                new Sugg { Id = 3, Title = "Colis : la barre de progression reste bloquée à 99 %", Body = "Sur les gros fichiers (plus de 2 Go), l'envoi finit mais la barre reste à 99 %.", Kind = "bug", Module = "Colis", Author = "Scotty", Mine = true, Created = now.AddHours(-2), Votes = 1, Comments = 0, Status = "nouvelle" },
                new Sugg { Id = 4, Title = "Thème clair", Body = "Pour ceux qui n'aiment pas le sombre.", Kind = "idee", Module = "Tout MyDashboard", Author = "Inès", Created = now.AddDays(-9), Votes = 2, Comments = 2, Status = "refusee", AdminNote = "Pas pour l'instant : tout est dessiné pour le sombre." },
                new Sugg { Id = 5, Title = "Notes : exporter un tableau en PDF", Body = "", Kind = "amelioration", Module = "Notes", Author = "Léo", Created = now.AddDays(-12), Votes = 4, Comments = 0, Status = "faite", Version = "0.3.4" },
            };
            fresh = new HashSet<long> { 1, 3 };
            if (i == 1)
            {
                Api.TestAdminKey = "sb_secret_demo";
                open.Add(1);
                comments[1] = new List<SComment> {
                    new SComment { Author = "Mathis", Created = now.AddDays(-2), Body = "Oui ! Surtout pour les alertes de Veille qui tombent en pleine partie." },
                    new SComment { Author = "Léo", Created = now.AddDays(-2).AddHours(1), Body = "Et qu'il les montre toutes d'un coup à la fin de la partie.", },
                    new SComment { Author = "Scotty", IsAdmin = true, Created = now.AddHours(-5), Body = "Noté, je le fais pour la 0.3.9." } };
                drafts[1] = "";
            }
            if (i == 2) { composing = true; fKind = "amelioration"; fModule = "Trafic réseau"; fTitle = "Le test de débit garde un historique en graphique"; fBody = "Pour voir si la connexion baisse le soir. Un petit graphique des 20 derniers tests suffirait."; }
            Draw();
        }
    }
}
