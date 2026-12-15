using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.AutomateApp
{
    /// <summary>« Automate » : clics et touches automatiques, macros enregistrées, remplacement de touches, par jeu.</summary>
    public class AutomateModule : Module
    {
        AutomatePage page;
        public override string Id { get { return "automate"; } }
        public override string Title { get { return "Automate"; } }
        public override string Blurb { get { return "Clics et touches automatiques, macros enregistrées et touches remplacées, avec des réglages par jeu."; } }
        public override string Glyph { get { return ""; } }
        public override Color[] Colors { get { return AutomatePage.Palette; } }
        protected override FrameworkElement Build() { page = new AutomatePage(Shell.Current.Still); return page; }
        public override void OnShown() { if (page != null) page.Render(); }
        /// <summary>Rendus : 0 = liste, 1 = un clic, 2 = une macro, 3 = des touches, 4 = première visite, 5 = profil de jeu, 6 = un clic avec les réglages avancés, 7 = sécurités dépliées.</summary>
        public override void SelectTab(int i) { var v = View; page.Demo(i); }
        public override bool Busy { get { return Engine.IsRecording; } }
        public override string BusyText { get { return "Une macro est en cours d'enregistrement dans « Automate »."; } }
        public override void Cancel() { Engine.Shutdown(); }
        public override void OnDisabled() { Engine.Shutdown(); Indicator.Update(); }
        public override void OnEnabled() { if (!Shell.Current.Still) Engine.Init(Engine.Data); }

        public override HomeStatus GetHomeStatus()
        {
            if (Engine.GuardedExe != null) return new HomeStatus("En pause : jeu protégé au premier plan", HomeStatus.Tone.Neutral);
            int run = Engine.RunningCount;
            if (run > 0) return new HomeStatus(run + " en cours", HomeStatus.Tone.Live);
            var d = Engine.Data;
            int n = d.Enabled ? d.Profiles.Where(p => p.On).Sum(p => p.Rules.Count(r => r.On)) : 0;
            return n == 0 ? null : new HomeStatus(n + " règle" + (n > 1 ? "s" : "") + " prête" + (n > 1 ? "s" : ""), HomeStatus.Tone.Good);
        }

        public static void AtStartup(Shell shell)
        {
            if (shell.Still) return;
            var d = Store.Load();
            Engine.Data = d;
            Engine.Changed += () => shell.Dispatcher.BeginInvoke(new Action(Indicator.Update));
            if (shell.VisibleModules.Any(m => m.Id == "automate")) Engine.Init(d);
        }
    }

    /// <summary>Petit témoin par-dessus tout, sans prendre la main ni les clics, tant qu'une règle tourne.</summary>
    static class Indicator
    {
        static Window win; static TextBlock text;

        public static void Update()
        {
            try
            {
                var names = Engine.RunningNames();
                bool rec = Engine.IsRecording;
                if (!Engine.Data.Indicator || names.Count == 0 && !rec) { if (win != null) win.Hide(); return; }
                if (win == null) Create();
                text.Text = (rec ? "Enregistrement d'une macro" : "Automate : " + string.Join(", ", names.Take(3)) + (names.Count > 3 ? "…" : ""))
                    + "   ·   " + Engine.Data.Panic + " pour arrêter";
                win.Show();
                win.Left = SystemParameters.WorkArea.Left + (SystemParameters.WorkArea.Width - win.ActualWidth) / 2;
                win.Top = SystemParameters.WorkArea.Top + 8;
            }
            catch { }
        }

        static void Create()
        {
            text = new TextBlock { Foreground = Brushes.White, FontSize = 12.5, FontWeight = FontWeights.SemiBold };
            var dot = new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, Fill = new SolidColorBrush(Modules.C("#F87171")), Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, text } };
            win = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, Topmost = true, ShowInTaskbar = false,
                ShowActivated = false, Focusable = false, IsHitTestVisible = false, SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize,
                Content = new Border { Background = new SolidColorBrush(Color.FromArgb(215, 17, 20, 34)), CornerRadius = new CornerRadius(10), Padding = new Thickness(13, 7, 14, 8), Child = sp },
            };
            win.SourceInitialized += (s, e) =>
            {
                var h = new System.Windows.Interop.WindowInteropHelper(win).Handle;
                // traversée par les clics, jamais active, absente d'Alt+Tab
                SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x20 | 0x08000000 | 0x80);
            };
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    }

    public partial class AutomatePage : Grid
    {
        public static readonly Color[] Palette = { Modules.C("#B45309"), Modules.C("#EA580C"), Modules.C("#F59E0B") };
        static readonly Color Green = Modules.C("#34D399"), Red = Modules.C("#F87171"), Amber = Modules.C("#FBBF24");
        readonly bool still;
        readonly StackPanel content = new StackPanel { Margin = new Thickness(0, 0, 10, 22) };
        readonly StackPanel headRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Data data;
        string profileId = Logic.Everywhere;
        Rule edit; bool editNew;          // règle en cours de modification (copie)
        string confirmId;                  // suppression à confirmer
        DispatcherTimer countdown;

        public AutomatePage(bool still)
        {
            this.still = still;
            System.Windows.Documents.TextElement.SetFontFamily(this, (FontFamily)Application.Current.FindResource("Ui"));
            data = still ? DemoData() : Engine.Data;
            if (still) Store.NoSave = true;
            var outer = new DockPanel { Margin = new Thickness(28, 22, 18, 0) };
            Children.Add(outer);
            var head = new DockPanel { Margin = new Thickness(0, 0, 10, 14) };
            DockPanel.SetDock(headRight, Dock.Right); head.Children.Add(headRight);
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(Ui.GlyphTile("", 42, 20, 13, Palette));
            var tt = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            tt.Children.Add(Ui.Text("Automate", 22, FontWeights.Bold, "Text", new Thickness(0)));
            tt.Children.Add(Ui.Text("Clics et touches automatiques, macros, touches remplacées", 12, FontWeights.Normal, "FaintText", new Thickness(0, -2, 0, 0)));
            titleRow.Children.Add(tt);
            head.Children.Add(titleRow);
            DockPanel.SetDock(head, Dock.Top); outer.Children.Add(head);
            outer.Children.Add(new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

            if (!still)
            {
                Engine.Changed += () => Dispatcher.BeginInvoke(new Action(() => { if (edit == null && IsVisible) Render(); }));
                Engine.RecordingEnded += steps => Dispatcher.BeginInvoke(new Action(() => RecordingDone(steps)));
            }
            Render();
        }

        void Commit()
        {
            Logic.Normalize(data);
            Store.Save(data);
            if (!still) { Engine.Data = data; Engine.Apply(); Indicator.Update(); }
        }

        Profile Current
        {
            get
            {
                var p = data.Profiles.FirstOrDefault(x => x.Id == profileId);
                if (p == null) { p = data.Profiles[0]; profileId = p.Id; }
                return p;
            }
        }

        // ================================================================== aides d'interface

        static Border CardOf(UIElement child) { var c = Ui.Card(child, new Thickness(18, 15, 18, 16)); c.Margin = new Thickness(0, 0, 0, 12); return c; }

        static TextBox Field(string text, double width, Action<string> changed)
        {
            var tb = new TextBox { Text = text ?? "", Width = width, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 8, 0) };
            tb.SetResourceReference(StyleProperty, "Field");
            tb.TextChanged += (s, e) => changed(tb.Text);
            return tb;
        }

        static TextBox NumField(double value, Action<double> set, double width = 74)
        {
            return Field(Logic.Num(value), width, t => { double v; if (Logic.ParseNum(t, out v)) set(v); });
        }

        static TextBlock Small(string text) { var t = Ui.Text(text, 12, FontWeights.Normal, "FaintText", new Thickness(0, 0, 10, 0)); t.VerticalAlignment = VerticalAlignment.Center; t.TextWrapping = TextWrapping.Wrap; return t; }

        static WrapPanel Choice(string[] ids, string[] labels, string current, Action<string> set)
        {
            var wp = new WrapPanel();
            string group = Guid.NewGuid().ToString("N");
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                var rb = new RadioButton { Content = labels[i], GroupName = group, IsChecked = id == current, Margin = new Thickness(0, 0, 6, 4) };
                rb.SetResourceReference(StyleProperty, "Chip");
                rb.Checked += (s, e) => set(id);
                wp.Children.Add(rb);
            }
            return wp;
        }

        /// <summary>Une ligne de réglage : le nom à gauche, les commandes à droite, une explication dessous.</summary>
        static void Row(Panel into, string label, UIElement control, string hint = null)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 11) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var l = Ui.Text(label, 13, FontWeights.SemiBold, "Text", new Thickness(0, 5, 10, 0));
            l.TextWrapping = TextWrapping.Wrap;
            g.Children.Add(l);
            var right = new StackPanel();
            right.Children.Add(control);
            if (hint != null) { var h = Ui.Text(hint, 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 3, 0, 0)); h.TextWrapping = TextWrapping.Wrap; right.Children.Add(h); }
            Grid.SetColumn(right, 1); g.Children.Add(right);
            into.Children.Add(g);
        }

        static StackPanel Line(params UIElement[] items)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var i in items) sp.Children.Add(i);
            return sp;
        }

        static void Title(Panel into, string text) { into.Children.Add(Ui.Text(text, 15, FontWeights.Bold, "Text", new Thickness(0, 0, 0, 12))); }

        /// <summary>Bouton qui attend la prochaine touche ou le prochain bouton de souris. withMods : garde Ctrl, Maj, Alt.</summary>
        Button KeyPick(string current, bool withMods, Action<int, int> picked)
        {
            Button b = null; bool waiting = false;
            string idle = string.IsNullOrEmpty(current) ? "Choisir…" : current;
            Action<int, int> done = (mods, vk) =>
            {
                waiting = false; b.ReleaseMouseCapture();
                if (vk != 0) { idle = Logic.FormatTrigger(withMods ? mods : 0, vk); picked(withMods ? mods : 0, vk); }
                b.Content = idle;
            };
            Func<int> mods_ = () => (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? 1 : 0) | (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 2 : 0) | (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt) ? 4 : 0);
            b = Ui.Button("Ghost", idle, () =>
            {
                if (waiting || still) return;
                waiting = true; b.Content = "Appuie sur une touche ou un bouton de souris…  (Échap : annuler)";
                b.Focus(); b.CaptureMouse();
            });
            b.MinWidth = 120; b.Margin = new Thickness(0, 0, 8, 0); b.VerticalAlignment = VerticalAlignment.Center; b.HorizontalAlignment = HorizontalAlignment.Left;
            b.PreviewKeyDown += (s, e) =>
            {
                if (!waiting) return;
                e.Handled = true;
                var k = e.Key == Key.System ? e.SystemKey : e.Key;
                if (k == Key.Escape) { done(0, 0); return; }
                int vk = KeyInterop.VirtualKeyFromKey(k);
                if (vk == 0 || Logic.IsModifier(vk)) return; // un modificateur seul se valide au relâchement
                done(mods_(), vk);
            };
            b.PreviewKeyUp += (s, e) =>
            {
                if (!waiting) return;
                var k = e.Key == Key.System ? e.SystemKey : e.Key;
                int vk = KeyInterop.VirtualKeyFromKey(k);
                if (Logic.IsModifier(vk)) { e.Handled = true; done(0, vk); }
            };
            b.PreviewMouseDown += (s, e) =>
            {
                if (!waiting) return;
                e.Handled = true;
                int vk = e.ChangedButton == MouseButton.Left ? 1 : e.ChangedButton == MouseButton.Right ? 2 : e.ChangedButton == MouseButton.Middle ? 4 : e.ChangedButton == MouseButton.XButton1 ? 5 : 6;
                done(mods_(), vk);
            };
            b.LostKeyboardFocus += (s, e) => { if (waiting) done(0, 0); };
            return b;
        }

        /// <summary>Compte 3 secondes (le temps d'aller placer la souris ou d'ouvrir le jeu), puis agit.</summary>
        void After3s(Button b, string label, Action act)
        {
            if (still) return;
            if (countdown != null) countdown.Stop();
            int left = 3;
            b.Content = label + " " + left + "…";
            countdown = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            countdown.Tick += (s, e) =>
            {
                left--;
                if (left > 0) { b.Content = label + " " + left + "…"; return; }
                countdown.Stop(); countdown = null;
                act();
            };
            countdown.Start();
        }

        // ================================================================== liste

        public void Render()
        {
            content.Children.Clear();
            headRight.Children.Clear();
            if (edit != null) { RenderEditor(); return; }

            var stopAll = Ui.Button("Ghost", Ui.IconLabel("\uE71A", "Tout arrêter"), () => Engine.StopAll());
            stopAll.Margin = new Thickness(0, 0, 12, 0); stopAll.IsEnabled = !still && Engine.RunningCount > 0;
            headRight.Children.Add(stopAll);
            headRight.Children.Add(Ui.Toggle("Activé", data.Enabled, on => { data.Enabled = on; Commit(); Render(); }));

            content.Children.Add(Banner());
            if (data.Profiles.Count > 1) content.Children.Add(ProfileBar());

            var prof = Current;
            if (prof.Rules.Count > 0) content.Children.Add(Ui.Text("Mes règles", 15, FontWeights.Bold, "Text", new Thickness(2, 2, 0, 9)));
            foreach (var r in prof.Rules) content.Children.Add(RuleCard(prof, r));

            content.Children.Add(Templates(prof.Rules.Count == 0));
            content.Children.Add(Safety());
            if (data.Profiles.Count == 1)
            {
                var one = Ui.Button("Link", "Faire des règles qui ne valent que dans un jeu précis…", () =>
                {
                    var np = new Profile { Name = "Mon jeu" };
                    data.Profiles.Add(np); profileId = np.Id; Commit(); Render();
                });
                one.HorizontalAlignment = HorizontalAlignment.Left; one.Margin = new Thickness(2, 0, 0, 0);
                content.Children.Add(one);
            }
        }

        // ---- modèles : une règle prête en un clic, à ajuster ensuite

        class Template { public string Glyph, Name, Text; public Func<Rule> Make; }

        static readonly Template[] Models =
        {
            new Template { Glyph = "\uE962", Name = "Rafale au clic gauche", Text = "Garde le clic gauche enfoncé : il clique tout seul, vite.",
                Make = () => new Rule { Kind = "clic", Trigger = "Souris gauche", Mode = "maintien", Button = 1, Ms = Logic.MsOf(15) } },
            new Template { Glyph = "\uE962", Name = "Rafale au clic droit", Text = "Pareil, avec le clic droit.",
                Make = () => new Rule { Kind = "clic", Trigger = "Souris droite", Mode = "maintien", Button = 2, Ms = Logic.MsOf(15) } },
            new Template { Glyph = "\uE768", Name = "Clic automatique", Text = "F6 démarre, F6 arrête. Clique là où est la souris.",
                Make = () => new Rule { Kind = "clic", Trigger = "F6", Mode = "bascule", Button = 1, Ms = Logic.MsOf(10) } },
            new Template { Glyph = "\uE765", Name = "Touche en rafale", Text = "Garde une touche enfoncée : elle se répète à ta vitesse.",
                Make = () => new Rule { Kind = "touche", Trigger = "E", Mode = "maintien", Keys = new List<int> { 0x45 }, Ms = Logic.MsOf(15) } },
            new Template { Glyph = "\uE765", Name = "Garder une touche enfoncée", Text = "F7 démarre, F7 arrête : la touche reste enfoncée (avancer tout seul).",
                Make = () => new Rule { Kind = "touche", Trigger = "F7", Mode = "bascule", KeyMode = "maintenir", Keys = new List<int> { 0x5A } } },
            new Template { Glyph = "\uE962", Name = "Garder le clic enfoncé", Text = "F8 démarre, F8 arrête : le clic reste enfoncé (miner, tirer).",
                Make = () => new Rule { Kind = "clic", Trigger = "F8", Mode = "bascule", Button = 1, Click = "maintenu" } },
            new Template { Glyph = "\uE7C8", Name = "Macro", Text = "Enregistre tes gestes une fois, rejoue-les avec une touche.",
                Make = () => new Rule { Kind = "macro", Trigger = "F9", Mode = "une" } },
            new Template { Glyph = "\uE8AB", Name = "Remplacer une touche", Text = "Une touche ou un bouton de souris en devient un autre.",
                Make = () => new Rule { Kind = "remap", Trigger = "Souris 4", To = 0x45 } },
        };

        UIElement Templates(bool first)
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text(first ? "Que veux-tu automatiser ?" : "Ajouter une règle", 15, FontWeights.Bold, "Text", new Thickness(0, 0, 0, 3)));
            var hint = Ui.Text("Choisis un modèle : il est prêt à marcher, tu n'as qu'à vérifier la touche et la vitesse.", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 0, 0, 12));
            hint.TextWrapping = TextWrapping.Wrap; sp.Children.Add(hint);
            var wp = new WrapPanel();
            foreach (var m in Models)
            {
                var model = m;
                var tx = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Width = 210 };
                tx.Children.Add(Ui.Text(model.Name, 13.5, FontWeights.SemiBold, "Text", new Thickness(0)));
                var d = Ui.Text(model.Text, 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)); d.TextWrapping = TextWrapping.Wrap; tx.Children.Add(d);
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(Ui.GlyphTile(model.Glyph, 34, 15, 10, Palette)); row.Children.Add(tx);
                var b = Ui.Button("Ghost", row, () => { edit = model.Make(); editNew = true; advanced = false; Render(); });
                b.Margin = new Thickness(0, 0, 10, 10); b.Padding = new Thickness(12, 10, 12, 10); b.HorizontalContentAlignment = HorizontalAlignment.Left;
                wp.Children.Add(b);
            }
            sp.Children.Add(wp);
            return CardOf(sp);
        }

        UIElement Banner()
        {
            string text; Color c;
            int ready = Logic.Active(data, still ? "" : Engine.ForegroundExe()).Count;
            if (!data.Enabled) { text = "Automate est désactivé : rien n'est écouté ni envoyé."; c = Amber; }
            else if (!still && Engine.GuardedExe != null) { text = "En pause : « " + Engine.GuardedExe + " » est un jeu protégé par un anti-triche. Rien n'est écouté ni envoyé tant qu'il est au premier plan."; c = Amber; }
            else if (!still && Engine.RunningCount > 0) { text = "En cours : " + string.Join(", ", Engine.RunningNames()) + ".  " + data.Panic + " arrête tout."; c = Red; }
            else if (still) { text = "En cours : Clic rapide.  " + data.Panic + " arrête tout."; c = Red; }
            else
            {
                int all = data.Profiles.Where(p => p.On).Sum(p => p.Rules.Count(r => r.On));
                text = all == 0 ? "Aucune règle activée : le clavier et la souris ne sont pas écoutés."
                    : all + " règle" + (all > 1 ? "s activées" : " activée") + ", dont " + ready + " pour la fenêtre au premier plan.  Arrêt d'urgence : " + data.Panic + ".";
                c = Green;
            }
            var dot = new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, Fill = new SolidColorBrush(c), Margin = new Thickness(0, 5, 10, 0), VerticalAlignment = VerticalAlignment.Top };
            var t = Ui.Text(text, 13, FontWeights.Normal, "Text", new Thickness(0)); t.TextWrapping = TextWrapping.Wrap;
            var dp = new DockPanel(); DockPanel.SetDock(dot, Dock.Left); dp.Children.Add(dot); dp.Children.Add(t);
            var card = CardOf(dp); card.Padding = new Thickness(16, 11, 16, 12);
            return card;
        }

        UIElement ProfileBar()
        {
            var box = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            var wp = new WrapPanel();
            string group = Guid.NewGuid().ToString("N");
            foreach (var p in data.Profiles)
            {
                string pid = p.Id;
                var rb = new RadioButton { Content = p.Name + (p.Rules.Count > 0 ? "  ·  " + p.Rules.Count : "") + (p.On ? "" : "  (éteint)"), GroupName = group, IsChecked = pid == Current.Id, Margin = new Thickness(0, 0, 6, 6) };
                rb.SetResourceReference(StyleProperty, "Chip");
                rb.Checked += (s, e) => { profileId = pid; confirmId = null; Render(); };
                wp.Children.Add(rb);
            }
            var plus = Ui.Button("Link", "+ Profil pour un jeu", () =>
            {
                var np = new Profile { Name = "Nouveau profil" };
                data.Profiles.Add(np); profileId = np.Id; Commit(); Render();
            });
            plus.Margin = new Thickness(4, 0, 0, 6); plus.VerticalAlignment = VerticalAlignment.Center;
            wp.Children.Add(plus);
            box.Children.Add(wp);

            var cur = Current;
            if (cur.Id == Logic.Everywhere)
            {
                box.Children.Add(Small("Les règles de « Partout » valent dans toutes les fenêtres. Un profil pour un jeu ne vaut que quand ce jeu est au premier plan."));
                return box;
            }
            var sp = new StackPanel();
            Row(sp, "Nom du profil", Field(cur.Name, 220, t => { cur.Name = t; Store.Save(data); }));
            TextBox exes = null;
            exes = Field(string.Join(", ", cur.Exes), 320, t => { cur.Exes = t.Split(',', ';').Select(Logic.CleanExe).Where(x => x.Length > 0).ToList(); Commit(); });
            Button grab = null;
            grab = Ui.Button("Ghost", "Prendre la fenêtre au premier plan dans 3 s", () => After3s(grab, "Va sur le jeu :", () =>
            {
                string exe = Engine.ForegroundExe();
                if (exe.Length > 0 && !cur.Exes.Contains(exe, StringComparer.OrdinalIgnoreCase)) cur.Exes.Add(exe);
                Commit(); Render();
            }));
            Row(sp, "Programmes du jeu", Line(exes, grab), "Le nom du programme, sans « .exe », séparés par des virgules (exemple : factorio). Vide = partout.");
            var del = Ui.Button("Link", confirmId == "profil" ? "Confirmer : supprimer ce profil et ses " + cur.Rules.Count + " règle(s)" : "Supprimer ce profil", () =>
            {
                if (confirmId != "profil") { confirmId = "profil"; Render(); return; }
                data.Profiles.Remove(cur); profileId = Logic.Everywhere; confirmId = null; Commit(); Render();
            });
            Row(sp, "Profil", Line(Ui.Toggle("Activé", cur.On, on => { cur.On = on; Commit(); Render(); }), new Border { Width = 18 }, del));
            box.Children.Add(CardOf(sp));
            return box;
        }

        static string KindGlyph(string kind) { return kind == "touche" ? "" : kind == "macro" ? "" : kind == "remap" ? "" : ""; }

        UIElement RuleCard(Profile prof, Rule r)
        {
            var dp = new DockPanel();
            var tile = Ui.GlyphTile(KindGlyph(r.Kind), 38, 17, 11, Palette);
            tile.VerticalAlignment = VerticalAlignment.Top; tile.Margin = new Thickness(0, 0, 14, 0); tile.Opacity = r.On ? 1 : 0.45;
            DockPanel.SetDock(tile, Dock.Left); dp.Children.Add(tile);

            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            bool running = !still && Engine.IsRunning(r.Id) || still && r.Name == "Clic rapide";
            var ed = Ui.Button("Ghost", Ui.IconLabel("", "Modifier"), () => { edit = r.Copy(); editNew = false; advanced = false; Render(); });
            ed.Margin = new Thickness(0, 0, 6, 0); right.Children.Add(ed);
            var del = Ui.Button("Ghost", confirmId == r.Id ? (object)"Supprimer ?" : Ui.Icon("", 13), () =>
            {
                if (confirmId != r.Id) { confirmId = r.Id; Render(); return; }
                prof.Rules.Remove(r); confirmId = null; Commit(); Render();
            });
            del.ToolTip = "Supprimer"; del.Margin = new Thickness(0, 0, 12, 0); right.Children.Add(del);
            var on = Ui.Toggle("", r.On, v => { r.On = v; Commit(); Render(); });
            on.VerticalAlignment = VerticalAlignment.Center; right.Children.Add(on);
            DockPanel.SetDock(right, Dock.Right); dp.Children.Add(right);

            var mid = new StackPanel { Opacity = r.On ? 1 : 0.55 };
            var name = Ui.Text(string.IsNullOrWhiteSpace(r.Name) ? Logic.What(r) : r.Name, 14.5, FontWeights.Bold, "Text", new Thickness(0, 0, 0, 2));
            name.TextTrimming = TextTrimming.CharacterEllipsis; mid.Children.Add(name);
            string sub = (string.IsNullOrWhiteSpace(r.Name) ? "" : Logic.What(r) + "  ·  ") + Logic.When(r);
            string lim = Logic.Limits(r); if (lim.Length > 0) sub += "  ·  " + lim;
            if (r.Block && r.Kind != "remap") sub += "  ·  le déclencheur n'arrive pas au jeu";
            var st = Ui.Text(sub, 12.5, FontWeights.Normal, "SubText", new Thickness(0)); st.TextWrapping = TextWrapping.Wrap; mid.Children.Add(st);
            string pb = Logic.Problem(r);
            if (pb != null) { var w = Ui.Text("Inactive : " + pb, 12, FontWeights.SemiBold, null, new Thickness(0, 4, 0, 0)); w.Foreground = new SolidColorBrush(Amber); w.TextWrapping = TextWrapping.Wrap; mid.Children.Add(w); }
            else if (running) { var w = Ui.Text("En cours", 12, FontWeights.SemiBold, null, new Thickness(0, 4, 0, 0)); w.Foreground = new SolidColorBrush(Red); mid.Children.Add(w); }
            dp.Children.Add(mid);
            return CardOf(dp);
        }

        bool showSafety;

        UIElement Safety()
        {
            if (!showSafety)
            {
                var txt = Ui.Text("Arrêt d'urgence : " + data.Panic + "   ·   jeux avec anti-triche : " + (data.Guard ? "protégés" : "non protégés")
                    + (data.MaxMinutes > 0 ? "   ·   arrêt tout seul après " + data.MaxMinutes + " min" : ""), 12.5, FontWeights.Normal, "SubText", new Thickness(0));
                txt.TextWrapping = TextWrapping.Wrap; txt.VerticalAlignment = VerticalAlignment.Center;
                var more = Ui.Button("Link", "Régler les sécurités", () => { showSafety = true; Render(); });
                more.Margin = new Thickness(14, 0, 0, 0);
                var dp = new DockPanel(); DockPanel.SetDock(more, Dock.Right); dp.Children.Add(more); dp.Children.Add(txt);
                var small = CardOf(dp); small.Padding = new Thickness(16, 10, 16, 11);
                return small;
            }
            var sp = new StackPanel();
            var hide = Ui.Button("Link", "Replier", () => { showSafety = false; Render(); });
            hide.HorizontalAlignment = HorizontalAlignment.Right; hide.Margin = new Thickness(0, 0, 0, -18);
            sp.Children.Add(hide);
            Title(sp, "Sécurités");
            Row(sp, "Arrêt d'urgence", KeyPick(data.Panic, true, (m, vk) => { data.Panic = Logic.FormatTrigger(m, vk); Commit(); }),
                "Arrête tout, tout de suite, dans n'importe quelle fenêtre. Cette touche n'arrive pas au jeu.");
            Row(sp, "Changement de fenêtre", Ui.Toggle("Arrêter quand je change de fenêtre", data.StopOnSwitch, on => { data.StopOnSwitch = on; Commit(); }),
                "Une règle lancée dans un jeu s'arrête si une autre fenêtre passe au premier plan.");
            Row(sp, "Durée maximale", Line(NumField(data.MaxMinutes, v => { data.MaxMinutes = (int)Math.Max(0, Math.Min(1440, v)); Commit(); }), Small("minutes (0 = sans limite)")),
                "Pour qu'un clic automatique oublié ne tourne pas toute la nuit.");
            Row(sp, "Témoin à l'écran", Ui.Toggle("Afficher un petit bandeau en haut de l'écran tant qu'une règle tourne", data.Indicator, on => { data.Indicator = on; Commit(); }),
                "Il ne prend ni la main ni les clics. Un jeu en plein écran exclusif peut le cacher.");
            Row(sp, "Jeux protégés", Ui.Toggle("Ne rien écouter ni envoyer dans les jeux avec anti-triche", data.Guard, on => { data.Guard = on; Commit(); Render(); }),
                "Un anti-triche peut bannir pour des clics ou des touches envoyés par un programme, même pour un simple clic automatique. Tant que la case est cochée, Automate se retire complètement quand un de ces jeux est au premier plan.");
            var list = new TextBox { Text = string.Join(", ", data.GuardExes), TextWrapping = TextWrapping.Wrap, AcceptsReturn = false, MaxWidth = 620, HorizontalAlignment = HorizontalAlignment.Left, Height = 128, VerticalContentAlignment = VerticalAlignment.Top };
            list.SetResourceReference(StyleProperty, "Field");
            list.LostFocus += (s, e) => { data.GuardExes = list.Text.Split(',', ';', '\n').Select(Logic.CleanExe).Where(x => x.Length > 0).ToList(); Commit(); };
            var reset = Ui.Button("Link", "Remettre la liste d'origine", () => { data.GuardExes = Logic.DefaultGuard.ToList(); Commit(); Render(); });
            reset.HorizontalAlignment = HorizontalAlignment.Left; reset.Margin = new Thickness(0, 4, 0, 0);
            var lp = new StackPanel { Opacity = data.Guard ? 1 : 0.5 }; lp.Children.Add(list); lp.Children.Add(reset);
            Row(sp, "Liste des jeux protégés", lp, "Noms des programmes, sans « .exe ». Retirer un jeu de la liste, c'est accepter le risque d'un bannissement dans ce jeu.");
            return CardOf(sp);
        }

        // ================================================================== données d'exemple (rendus)

        static Data DemoData()
        {
            var d = Logic.Normalize(new Data());
            var all = d.Profiles[0];
            all.Rules.Add(new Rule { Name = "Clic rapide", Kind = "clic", Trigger = "Souris gauche", Mode = "maintien", Ms = Logic.MsOf(15) });
            all.Rules.Add(new Rule { Kind = "clic", Trigger = "F6", Mode = "bascule", Button = 2, Ms = 80, MsMax = 140, Count = 500 });
            all.Rules.Add(new Rule { Name = "Avancer tout seul", Kind = "touche", Trigger = "Ctrl+Z", Mode = "bascule", KeyMode = "maintenir", Keys = new List<int> { 0x5A, 0xA0 } });
            all.Rules.Add(new Rule { Kind = "remap", Trigger = "Souris 4", To = 0x45, On = false });
            var fac = new Profile { Name = "Factorio", Exes = new List<string> { "factorio" } };
            fac.Rules.Add(new Rule
            {
                Name = "Poser une ligne de convoyeurs", Kind = "macro", Trigger = "F7", Mode = "une", Loops = 3,
                Steps = new List<Step>
                {
                    new Step { T = "frappe", Vk = 0x51, Ms = 40 }, new Step { T = "attente", Ms = 120 }, new Step { T = "clic", Vk = 1, X = 960, Y = 540, Ms = 30 },
                    new Step { T = "attente", Ms = 250 }, new Step { T = "bouge", X = 1100, Y = 540 }, new Step { T = "clic+", Vk = 1, X = 1100, Y = 540 },
                    new Step { T = "attente", Ms = 600 }, new Step { T = "clic-", Vk = 1, X = 1400, Y = 540 }, new Step { T = "molette", D = -2 },
                    new Step { T = "pixel", X = 200, Y = 80, Ms = 5000 }, new Step { T = "texte", Txt = "gg" },
                },
            });
            d.Profiles.Add(fac);
            return d;
        }

        public void Demo(int i)
        {
            data = DemoData(); profileId = Logic.Everywhere; edit = null; recording = false; advanced = false; showSafety = false;
            if (i == 6) { edit = data.Profiles[0].Rules[1].Copy(); advanced = true; }
            if (i == 7) showSafety = true;
            if (i == 1) { edit = data.Profiles[0].Rules[1].Copy(); edit.Where = "liste"; edit.Points = new List<Pt> { new Pt { X = 640, Y = 360 }, new Pt { X = 1280, Y = 720 } }; edit.Jitter = 4; }
            if (i == 2) { edit = data.Profiles[1].Rules[0].Copy(); profileId = data.Profiles[1].Id; }
            if (i == 3) edit = data.Profiles[0].Rules[2].Copy();
            if (i == 4) data.Profiles[0].Rules.Clear();
            if (i == 5) profileId = data.Profiles[1].Id;
            Render();
        }
    }
}
