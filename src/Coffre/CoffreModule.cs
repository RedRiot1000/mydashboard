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
using System.Windows.Threading;
using Microsoft.Win32;

namespace MyDashboard.CoffreApp
{
    /// <summary>Coffre-fort : les mots de passe de CoffreFort, dans MyDashboard, en plus simple.</summary>
    public class CoffreModule : Module
    {
        CoffrePage page;
        public override string Id { get { return "coffre"; } }
        public override string Title { get { return "Coffre-fort"; } }
        public override string Blurb { get { return "Tes mots de passe chiffrés sur ton PC : chercher, copier, ouvrir le site."; } }
        public override string Glyph { get { return "\uE72E"; } }
        public override Color[] Colors { get { return CoffrePage.Palette; } }
        protected override FrameworkElement Build() { page = new CoffrePage(Shell.Current.Still); return page; }
        public override void OnShown() { page.Shown(); }
        public override void OnHidden() { page.Hidden(); }
        public override void SelectTab(int i) { var v = View; page.Demo(i); }

        public static void AtStartup(Shell shell)
        {
            if (shell.Still || !shell.VisibleModules.Any(m => m.Id == "coffre")) return;
            CoffreCore.Start();
        }

        public override HomeStatus GetHomeStatus()
        {
            var v = CoffreCore.Vault;
            if (v == null) return File.Exists(VaultFile.DefaultPath) ? new HomeStatus("Verrouillé", HomeStatus.Tone.Neutral) : new HomeStatus("Pas encore de coffre", HomeStatus.Tone.Neutral);
            if (!v.Exists) return new HomeStatus("Pas encore de coffre", HomeStatus.Tone.Neutral);
            if (!v.Unlocked) return new HomeStatus("Verrouillé", HomeStatus.Tone.Neutral);
            int n = v.Entries.Count, bad = CoffreCore.IssueCount;
            return new HomeStatus(n + " compte" + (n > 1 ? "s" : "") + (bad > 0 ? " · " + bad + " à corriger" : ""), bad > 0 ? HomeStatus.Tone.Warn : HomeStatus.Tone.Good);
        }
    }

    public class CoffrePage : Grid
    {
        public static readonly Color[] Palette = { Modules.C("#B45309"), Modules.C("#F59E0B"), Modules.C("#FBBF24") };
        static readonly Color Green = Modules.C("#34D399"), Red = Modules.C("#F87171"), Amber = Modules.C("#FBBF24");
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        const double MasterHours = CoffreCore.MasterHours;

        readonly bool still;
        VaultFile vault;
        readonly ContentControl body = new ContentControl();
        readonly TextBlock subtitle;
        readonly StackPanel headRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        string view = "list";          // list, settings
        string query = "", filter = "all", openId;
        bool showGen;
        Dictionary<string, List<Issue>> issues { get { return CoffreCore.Issues; } }
        readonly List<Action> otpTicks = new List<Action>();
        Dictionary<string, int> pwned { get { return CoffreCore.Pwned; } set { CoffreCore.Pwned = value; } }
        readonly ContentControl pairHost = new ContentControl();
        bool busy, recoveryMode, mustNewPassword, oldAppOpen, demoHello, pwnedChecked;
        string lockError, pendingRecovery, recoveryTitle;
        string helloAsked;            // évite de redemander Hello à chaque affichage
        List<ImportItem> importItems;
        string importPath, importCat = "";
        bool wipeAfter = true;
        StackPanel listPanel;
        TextBox searchBox;
        ScrollViewer settingsScroll;
        string scrollTo;

        public CoffrePage(bool still)
        {
            this.still = still;
            System.Windows.Documents.TextElement.SetFontFamily(this, (FontFamily)Application.Current.FindResource("Ui"));
            var outer = new DockPanel { Margin = new Thickness(28, 22, 18, 0) };
            Children.Add(outer);
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
            DockPanel.SetDock(headRight, Dock.Right); head.Children.Add(headRight);
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(Ui.GlyphTile("\uE72E", 42, 20, 13, Palette));
            var tt = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            tt.Children.Add(Ui.Text("Coffre-fort", 22, FontWeights.Bold, "Text", new Thickness(0)));
            subtitle = Ui.Text("", 12, FontWeights.Normal, "FaintText", new Thickness(0, -2, 0, 0));
            tt.Children.Add(subtitle);
            titleRow.Children.Add(tt);
            head.Children.Add(titleRow);
            DockPanel.SetDock(head, Dock.Top); outer.Children.Add(head);
            DockPanel.SetDock(pairHost, Dock.Top); outer.Children.Add(pairHost);
            outer.Children.Add(body);

            if (still) { DemoSetup(); Render(); return; }

            CoffreCore.Start();
            vault = CoffreCore.Vault;
            CoffreCore.Locked += () =>
            {
                openId = null; showGen = false; importItems = null; view = "list"; pendingRecovery = null; lockError = null; recoveryMode = false;
                helloAsked = IsVisible ? "shown" : null;
                Render();
            };
            Mobile.Changed += () => Dispatcher.BeginInvoke(new Action(() => { if (phoneRefresh != null && view == "settings") phoneRefresh(); }));
            CoffreCore.Changed += () =>
            {
                ShowPair();
                if (vault.Unlocked && view == "list" && openId == null) Render();
            };
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            t.Tick += (s, e) => Tick();
            t.Start();
            // codes à 6 chiffres affichés : mis à jour chaque seconde, seulement quand la page est visible
            var ot = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            ot.Tick += (s, e) => { if (IsVisible && vault.Unlocked) foreach (var a in otpTicks.ToList()) a(); };
            ot.Start();
            Task.Run(() => OldAppRunning()).ContinueWith(r => Dispatcher.BeginInvoke(new Action(() => { oldAppOpen = r.Result; if (vault.Unlocked) Render(); })));
            Render();
        }

        // =============================================================== cycle de vie

        public void Shown()
        {
            if (still) return;
            if (vault.Unlocked) { try { if (vault.Sync()) Analyze(); } catch (Exception ex) { Toast(ex.Message); } }
            Render();
            if (vault.Suspended && CoffreSettings.Bool("hello", true) && helloAsked != "shown")
            {
                helloAsked = "shown";
                Task.Run(() => Hello.Availability()).ContinueWith(r => Dispatcher.BeginInvoke(new Action(() => { if (Hello.Available && vault.Suspended && IsVisible) UseHello(); })));
            }
            if (vault.Unlocked && searchBox != null) Dispatcher.BeginInvoke(new Action(() => searchBox.Focus()), DispatcherPriority.Input);
        }

        public void Hidden() { helloAsked = null; }

        void Tick()
        {
            if (!vault.Unlocked) return;
            if (IsVisible && !busy) { try { if (vault.Sync()) { Analyze(); if (openId == null) Render(); } } catch { } }
        }

        void AutoLock() { CoffreCore.Lock(); }

        void Opened()
        {
            lockError = null; recoveryMode = false; query = ""; filter = "all"; openId = null;
            CoffreCore.Analyze();
            Render();
            ShowPair();
            if (!still && CoffreSettings.Bool("hibp", true) && !pwnedChecked) CheckPwned(false);
            var dir = CoffreSettings.Str("backup_dir");
            if (!still && dir.Length > 0 && VaultFile.Now() - LastBackup() > 86400) AutoBackup();
            if (!still) CoffreCore.Opened();
        }

        void Analyze() { CoffreCore.Analyze(); }
        void AutoBackup() { CoffreCore.AutoBackup(); }
        void Toast(string s) { if (!still) CoffreCore.Toast(s); }
        static double LastBackup() { return CoffreCore.LastBackup(); }

        // ---------------------------------------------------------------- demande d'association d'une extension

        void ShowPair()
        {
            var p = CoffreCore.Pair;
            if (p == null || !vault.Unlocked) { pairHost.Content = null; return; }
            var sp = new StackPanel();
            var row = new DockPanel();
            var ic = Ui.Icon("\uEA86", 18); ic.Foreground = new SolidColorBrush(Amber); ic.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(ic, Dock.Left); row.Children.Add(ic);
            var t = new StackPanel();
            if (p.Phone)
            {
                ic.Text = "\uE8EA";
                t.Children.Add(Ui.Text("« " + p.Name + " » (" + p.Address + ") demande à recevoir ton coffre chiffré", 14, FontWeights.SemiBold, "Text", new Thickness(0)));
                t.Children.Add(Small("Accepte seulement si le téléphone affiche le même code. Code différent ou demande inattendue : refuse.", "SubText", 12.5));
            }
            else
            {
                t.Children.Add(Ui.Text("L'extension de « " + p.Name + " » demande l'accès à ton coffre", 14, FontWeights.SemiBold, "Text", new Thickness(0)));
                t.Children.Add(Small("Accepte seulement si l'extension affiche le même code :", "SubText", 12.5));
            }
            var code = Ui.Text(p.Code, 26, FontWeights.Bold, "Text", new Thickness(0, 6, 0, 8)); code.FontFamily = new FontFamily("Consolas");
            t.Children.Add(code);
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            btns.Children.Add(Btn("Primary", "\uE8FB", p.Phone ? "Associer" : "Autoriser", () => p.Answer(true)));
            btns.Children.Add(Btn("Ghost", "\uE711", "Refuser", () => p.Answer(false)));
            t.Children.Add(btns);
            row.Children.Add(t);
            sp.Children.Add(row);
            var b = new Border { Child = sp, CornerRadius = new CornerRadius(12), Padding = new Thickness(18, 14, 18, 14), Margin = new Thickness(0, 0, 0, 12), Background = new SolidColorBrush(Ui.Alpha(Amber, 0x1A)), BorderBrush = new SolidColorBrush(Ui.Alpha(Amber, 0x60)), BorderThickness = new Thickness(1) };
            pairHost.Content = b;
        }

        static bool OldAppRunning()
        {
            try
            {
                using (var q = new System.Management.ManagementObjectSearcher("SELECT CommandLine FROM Win32_Process WHERE Name='pythonw.exe' OR Name='python.exe'"))
                    foreach (System.Management.ManagementObject o in q.Get())
                    {
                        var c = Convert.ToString(o["CommandLine"]) ?? "";
                        if (c.IndexOf("CoffreFort", StringComparison.OrdinalIgnoreCase) >= 0 && c.IndexOf("app.pyw", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                    }
            }
            catch { }
            return false;
        }

        // =============================================================== petits outils

        static TextBlock Small(string s, string key = "FaintText", double size = 12)
        {
            var t = Ui.Text(s, size, FontWeights.Normal, key, new Thickness(0, 4, 0, 0)); t.TextWrapping = TextWrapping.Wrap; return t;
        }
        static TextBlock Colored(string s, Color c, double size = 12.5)
        {
            var t = Ui.Text(s, size, FontWeights.Normal, null, new Thickness(0, 6, 0, 0)); t.Foreground = new SolidColorBrush(c); t.TextWrapping = TextWrapping.Wrap; return t;
        }

        static TextBox Field(string placeholder, string text)
        {
            var t = new TextBox { Text = text ?? "", Tag = placeholder, Margin = new Thickness(0, 0, 0, 8) };
            t.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            return t;
        }

        static PasswordBox Pw()
        {
            var p = new PasswordBox { Margin = new Thickness(0, 0, 0, 8) };
            p.SetResourceReference(FrameworkElement.StyleProperty, "PwField");
            return p;
        }

        static Button Btn(string style, string glyph, string text, Action click)
        {
            var b = Ui.Button(style, glyph == null ? (object)text : Ui.IconLabel(glyph, text), click);
            b.Margin = new Thickness(0, 0, 8, 0);
            return b;
        }

        static Button IconBtn(string glyph, string tip, Action click)
        {
            var b = Ui.Button("IconBtn", Ui.Icon(glyph, 14), click);
            b.ToolTip = tip; b.Margin = new Thickness(2, 0, 0, 0);
            return b;
        }

        static Border Section(string title, string sub, UIElement content)
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text(title, 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            if (sub != null) sp.Children.Add(Small(sub));
            sp.Children.Add(new Border { Margin = new Thickness(0, 12, 0, 0), Child = content });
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

        static UIElement Row(string label, UIElement content, double labelWidth = 120)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var l = Ui.Text(label, 13, FontWeights.Normal, "SubText", new Thickness(0, 9, 10, 0)); l.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(l);
            Grid.SetColumn((UIElement)content, 1); g.Children.Add(content);
            return g;
        }

        /// <summary>« −  20  + » : un nombre réglable sans curseur.</summary>
        static StackPanel Stepper(int value, int min, int max, Action<int> set, string unit = "")
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 8) };
            var val = Ui.Text(value + unit, 14, FontWeights.SemiBold, "Text", new Thickness(10, 0, 10, 0)); val.VerticalAlignment = VerticalAlignment.Center; val.MinWidth = 34; val.TextAlignment = TextAlignment.Center;
            int v = value;
            Action<int> change = d => { int n = Math.Max(min, Math.Min(max, v + d)); if (n == v) return; v = n; val.Text = v + unit; set(v); };
            var minus = Ui.Button("IconBtn", Ui.Icon("", 12), () => change(-1)); var plus = Ui.Button("IconBtn", Ui.Icon("", 12), () => change(1));
            sp.Children.Add(minus); sp.Children.Add(val); sp.Children.Add(plus);
            return sp;
        }

        static Border Pill(string text, Color c)
        {
            var b = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 2, 8, 3), Background = new SolidColorBrush(Ui.Alpha(c, 0x26)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0) };
            b.Child = new TextBlock { Text = text, FontSize = 11.5, Foreground = new SolidColorBrush(c) };
            return b;
        }

        static string KindWord(string k, int n)
        {
            string pl = n > 1 ? "s" : "";
            return k == "pwned" ? "dans une fuite" : k == "reused" ? "réutilisé" + pl : k == "weak" ? "faible" + pl : "ancien" + pl;
        }

        static Color KindColor(string k) { return k == "pwned" ? Red : k == "reused" ? Modules.C("#FB923C") : k == "weak" ? Amber : Modules.C("#A3A3A3"); }

        /// <summary>Carré de couleur avec l'initiale du site (couleur stable par nom).</summary>
        static Border Letter(string site, double size = 34)
        {
            site = (site ?? "").Trim();
            uint h = 2166136261; foreach (var c in site.ToLowerInvariant()) { h ^= c; h *= 16777619; }
            var hues = new[] { "#EF4444", "#F97316", "#EAB308", "#22C55E", "#14B8A6", "#0EA5E9", "#6366F1", "#A855F7", "#EC4899", "#64748B" };
            var col = Modules.C(hues[(int)(h % (uint)hues.Length)]);
            var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.3), Background = new SolidColorBrush(Ui.Alpha(col, 0x40)), VerticalAlignment = VerticalAlignment.Center };
            var ch = site.Length > 0 ? char.ToUpper(site[0]).ToString() : "?";
            b.Child = new TextBlock { Text = ch, FontSize = size * 0.45, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Ui.Lighten(col, 0.35)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            return b;
        }

        static string When(double epoch)
        {
            if (epoch <= 0) return "jamais";
            var t = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(epoch).ToLocalTime();
            var d = DateTime.Now - t;
            if (d.TotalMinutes < 1) return "à l'instant";
            if (d.TotalHours < 1) return "il y a " + (int)d.TotalMinutes + " min";
            if (d.TotalHours < 24 && t.Date == DateTime.Today) return "aujourd'hui à " + t.ToString("HH:mm", Fr);
            return "le " + t.ToString("d MMMM yyyy", Fr);
        }

        static string Web(string url)
        {
            url = (url ?? "").Trim();
            if (url.Length == 0) return null;
            if (!url.Contains("://")) url = "https://" + url;
            Uri u;
            return Uri.TryCreate(url, UriKind.Absolute, out u) && (u.Scheme == "http" || u.Scheme == "https") ? u.AbsoluteUri : null;
        }

        void Copy(string what, string text)
        {
            if (string.IsNullOrEmpty(text)) { Toast(what + " vide"); return; }
            if (still) return;
            if (SecureClip.Copy(text)) Toast(what + " copié · effacé du presse-papiers dans " + SecureClip.Seconds + " s");
            else Toast("Presse-papiers occupé, réessaie");
        }

        void OpenSite(Entry e)
        {
            var u = Web(e.Url) ?? (e.Site.Contains(".") && !e.Site.Contains(" ") ? Web(e.Site) : null);
            if (u == null || still) return;
            try { Process.Start(new ProcessStartInfo(u) { UseShellExecute = true }); } catch { }
        }

        // =============================================================== rendu

        void Render()
        {
            headRight.Children.Clear();
            if (!vault.Exists) { subtitle.Text = "Tes mots de passe, chiffrés sur ce PC"; body.Content = pendingRecovery != null ? RecoveryShown() : Welcome(); return; }
            if (pendingRecovery != null) { subtitle.Text = "Clé de secours"; body.Content = RecoveryShown(); return; }
            if (!vault.Unlocked) { subtitle.Text = "Verrouillé"; body.Content = Locked(); return; }
            if (mustNewPassword) { subtitle.Text = "Nouveau mot de passe maître"; body.Content = NewPassword(); return; }
            int n = vault.Entries.Count;
            subtitle.Text = n + " compte" + (n > 1 ? "s" : "") + " · chiffré sur ce PC";
            if (view == "settings")
            {
                headRight.Children.Add(Btn("Ghost", "\uE72B", "Retour", () => { view = "list"; importItems = null; Render(); }));
                body.Content = Settings();
                return;
            }
            var gear = IconBtn("\uE713", "Réglages : sauvegarde, import, mot de passe maître…", () => { view = "settings"; Render(); });
            var lck = Btn("Ghost", "\uE72E", "Verrouiller", AutoLock);
            lck.Margin = new Thickness(6, 0, 0, 0);
            headRight.Children.Add(gear); headRight.Children.Add(lck);
            body.Content = Main();
        }

        // ---------------------------------------------------------------- pas encore de coffre

        UIElement Welcome()
        {
            var sp = new StackPanel { MaxWidth = 620, HorizontalAlignment = HorizontalAlignment.Left };
            var create = new StackPanel();
            create.Children.Add(Small("Choisis un mot de passe maître : c'est le seul à retenir. Il ne quitte jamais ce PC, et personne (pas même MyDashboard) ne peut le retrouver si tu l'oublies : tu recevras une clé de secours à noter.", "SubText", 12.5));
            var p1 = Pw(); var p2 = Pw();
            p1.Margin = new Thickness(0, 4, 0, 8);
            var meter = Small("");
            var err = Colored("", Red); err.Visibility = Visibility.Collapsed;
            p1.PasswordChanged += (s, e) => { Color c; var lbl = Gen.Strength(Gen.Estimate(p1.Password), out c); meter.Text = p1.Password.Length == 0 ? "" : "Solidité : " + lbl; meter.Foreground = new SolidColorBrush(c); };
            var l1 = Small("Mot de passe maître", "SubText"); l1.Margin = new Thickness(0, 14, 0, 0);
            create.Children.Add(l1);
            create.Children.Add(p1);
            create.Children.Add(Small("Encore une fois", "SubText"));
            p2.Margin = new Thickness(0, 4, 0, 4);
            create.Children.Add(p2);
            create.Children.Add(meter);
            create.Children.Add(err);
            Button go = null;
            Action make = () =>
            {
                if (busy) return;
                var why = PasswordProblem(p1.Password, p2.Password);
                if (why != null) { err.Text = why; err.Visibility = Visibility.Visible; return; }
                var pw = p1.Password;
                busy = true; go.IsEnabled = false; err.Text = "Création du coffre…"; err.Foreground = (Brush)FindResource("SubText"); err.Visibility = Visibility.Visible;
                Task.Run(() => vault.Create(pw)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    busy = false;
                    if (t.IsFaulted) { go.IsEnabled = true; err.Text = t.Exception.InnerException.Message; err.Foreground = new SolidColorBrush(Red); return; }
                    pendingRecovery = t.Result; recoveryTitle = "Ton coffre est prêt. Note ta clé de secours";
                    Analyze(); Render();
                })));
            };
            p2.KeyDown += (s, e) => { if (e.Key == Key.Enter) make(); };
            go = Btn("Primary", "\uE72E", "Créer mon coffre", make);
            go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 12, 0, 0);
            create.Children.Add(go);
            sp.Children.Add(Section("Crée ton coffre-fort", null, create));

            var rest = new StackPanel();
            var found = CloudBackup.Detect().Where(c => File.Exists(Path.Combine(c.Folder, "coffre.vault"))).ToList();
            if (still) found = new List<CloudBackup.Cloud> { new CloudBackup.Cloud { Name = "MEGA", Folder = @"C:\MEGA\CoffreFort-Sauvegarde" } };
            foreach (var c in found)
            {
                var file = Path.Combine(c.Folder, "coffre.vault");
                var date = still ? DateTime.Now.AddHours(-3) : File.GetLastWriteTime(file);
                var b = Btn("Primary", "\uE753", "Restaurer depuis " + c.Name + " (sauvegarde du " + date.ToString("d MMMM à HH:mm", Fr) + ")", () => Restore(file));
                b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 0, 0, 8);
                rest.Children.Add(b);
            }
            var pick = Btn("Ghost", "\uE8B7", "Choisir un fichier coffre.vault…", () =>
            {
                var d = new OpenFileDialog { Title = "Sauvegarde du coffre", Filter = "Coffre (*.vault)|*.vault|Tous les fichiers|*.*" };
                if (d.ShowDialog(Window.GetWindow(this)) == true) Restore(d.FileName);
            });
            pick.HorizontalAlignment = HorizontalAlignment.Left;
            rest.Children.Add(pick);
            sp.Children.Add(Section("Tu avais déjà un coffre ?", found.Count > 0 ? "Une sauvegarde a été trouvée dans ton cloud. Elle s'ouvrira avec ton mot de passe maître habituel." : "Remets en place une sauvegarde (le fichier coffre.vault de ton cloud ou d'une clé USB).", rest));
            return new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        static string PasswordProblem(string a, string b)
        {
            if (a.Length < 10) return "Au moins 10 caractères (une petite phrase marche très bien : « mon chat dort au soleil »).";
            if (a != b) return "Les deux mots de passe ne sont pas pareils.";
            if (Gen.Estimate(a) < 45) return "Trop simple : ajoute des mots, des chiffres ou des symboles.";
            return null;
        }

        void Restore(string file)
        {
            try { CloudBackup.Restore(file, vault.FilePath); Toast("Sauvegarde remise en place : ouvre-la avec ton mot de passe maître"); }
            catch (Exception ex) { Toast(ex.Message); }
            Render();
        }

        UIElement RecoveryShown()
        {
            var sp = new StackPanel { MaxWidth = 620, HorizontalAlignment = HorizontalAlignment.Left };
            var c = new StackPanel();
            c.Children.Add(Small("Si tu oublies ton mot de passe maître, cette clé est le SEUL moyen de rouvrir ton coffre. Écris-la sur papier ou garde-la sur un autre appareil, pas sur ce PC. Elle ne sera plus jamais affichée.", "SubText", 12.5));
            var key = new TextBox { Text = pendingRecovery, IsReadOnly = true, FontFamily = new FontFamily("Consolas"), FontSize = 22, Margin = new Thickness(0, 14, 0, 10), Height = 50 };
            key.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            key.FontSize = 22; key.FontFamily = new FontFamily("Consolas");
            c.Children.Add(key);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            row.Children.Add(Btn("Ghost", "\uE8C8", "Copier", () => Copy("Clé de secours", pendingRecovery)));
            c.Children.Add(row);
            Button ok = null;
            var noted = Ui.Toggle("Je l'ai notée en lieu sûr", false, v => ok.IsEnabled = v);
            c.Children.Add(noted);
            ok = Btn("Primary", "\uE8FB", "Continuer", () => { pendingRecovery = null; SecureClip.Clear(false); Opened(); });
            ok.IsEnabled = false; ok.HorizontalAlignment = HorizontalAlignment.Left; ok.Margin = new Thickness(0, 14, 0, 0);
            c.Children.Add(ok);
            sp.Children.Add(Section(recoveryTitle ?? "Clé de secours", null, c));
            return sp;
        }

        // ---------------------------------------------------------------- verrouillé

        UIElement Locked()
        {
            var card = new StackPanel { Width = 400 };
            var tile = Ui.GlyphTile("\uE72E", 64, 28, 20, Palette); tile.HorizontalAlignment = HorizontalAlignment.Center;
            card.Children.Add(tile);
            card.Children.Add(Ui.Text(recoveryMode ? "Mot de passe oublié" : "Coffre verrouillé", 20, FontWeights.Bold, "Text", new Thickness(0, 16, 0, 4), TextAlignment.Center));
            var err = Colored(lockError ?? "", Red); err.TextAlignment = TextAlignment.Center;
            if (lockError == null) err.Visibility = Visibility.Collapsed;

            if (recoveryMode)
            {
                card.Children.Add(Small("Tape la clé de secours notée à la création du coffre (30 caractères, tirets facultatifs).", "SubText", 12.5));
                var k = Field("XXXXX-XXXXX-XXXXX-XXXXX-XXXXX-XXXXX", "");
                k.Margin = new Thickness(0, 14, 0, 8); k.FontFamily = new FontFamily("Consolas"); k.CharacterCasing = CharacterCasing.Upper;
                card.Children.Add(k);
                card.Children.Add(err);
                Action go = () => Unlock(() => vault.UnlockRecovery(k.Text), true);
                k.KeyDown += (s, e) => { if (e.Key == Key.Enter) go(); };
                var b = Btn("Primary", "\uE8D7", "Ouvrir avec la clé de secours", go); b.HorizontalAlignment = HorizontalAlignment.Stretch; b.Margin = new Thickness(0, 8, 0, 0); b.IsEnabled = !busy;
                card.Children.Add(b);
                var back = Ui.Button("Link", "Retour au mot de passe", () => { recoveryMode = false; lockError = null; Render(); });
                back.HorizontalAlignment = HorizontalAlignment.Center; back.Margin = new Thickness(0, 12, 0, 0);
                card.Children.Add(back);
                Dispatcher.BeginInvoke(new Action(() => k.Focus()), DispatcherPriority.Input);
            }
            else
            {
                bool hello = (vault.Suspended && CoffreSettings.Bool("hello", true) && Hello.Available) || demoHello;
                if (hello)
                {
                    var h = Btn("Primary", "\uE928", "Ouvrir avec Windows Hello", UseHello);
                    h.HorizontalAlignment = HorizontalAlignment.Stretch; h.Margin = new Thickness(0, 14, 0, 6); h.IsEnabled = !busy;
                    card.Children.Add(h);
                    card.Children.Add(Small("ou ton mot de passe maître :", "FaintText"));
                }
                else card.Children.Add(Small(vault.MasterAt != DateTime.MinValue && (DateTime.Now - vault.MasterAt).TotalHours >= MasterHours
                    ? "Le mot de passe maître est redemandé toutes les 12 h."
                    : "Tape ton mot de passe maître.", "SubText", 12.5));
                var p = Pw(); p.Margin = new Thickness(0, 10, 0, 8);
                card.Children.Add(p);
                card.Children.Add(err);
                Action go = () => { var pw = p.Password; Unlock(() => vault.Unlock(pw), false); };
                p.KeyDown += (s, e) => { if (e.Key == Key.Enter) go(); };
                var b = Btn(hello ? "Ghost" : "Primary", null, busy ? "Ouverture…" : "Ouvrir", go); b.HorizontalAlignment = HorizontalAlignment.Stretch; b.Margin = new Thickness(0, 8, 0, 0); b.IsEnabled = !busy;
                card.Children.Add(b);
                var forgot = Ui.Button("Link", "Mot de passe oublié ?", () => { recoveryMode = true; lockError = null; Render(); });
                forgot.HorizontalAlignment = HorizontalAlignment.Center; forgot.Margin = new Thickness(0, 12, 0, 0);
                card.Children.Add(forgot);
                if (!hello) Dispatcher.BeginInvoke(new Action(() => { if (IsVisible) p.Focus(); }), DispatcherPriority.Input);
            }
            var note = Small("Il se reverrouille tout seul quand tu verrouilles le PC, en veille, ou après " + CoffreSettings.Int("md_idle_minutes", 15) + " min sans activité.", "FaintText", 11.5);
            note.TextAlignment = TextAlignment.Center; note.Margin = new Thickness(0, 18, 0, 0);
            card.Children.Add(note);
            var box = Ui.Card(card, new Thickness(28, 24, 28, 22));
            box.HorizontalAlignment = HorizontalAlignment.Center; box.VerticalAlignment = VerticalAlignment.Top; box.Margin = new Thickness(0, 30, 0, 0);
            return box;
        }

        void Unlock(Action open, bool recovery)
        {
            if (busy || still) return;
            busy = true; lockError = null; Render();
            Task.Run(open).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                busy = false;
                if (t.IsFaulted)
                {
                    var ex = t.Exception.InnerException;
                    lockError = ex is VaultError ? ex.Message : "Ouverture impossible : " + ex.Message;
                    Render();
                    return;
                }
                if (recovery) mustNewPassword = true;
                Opened();
            })));
        }

        void UseHello()
        {
            if (busy || still || !vault.Suspended) return;
            if ((DateTime.Now - vault.MasterAt).TotalHours >= MasterHours) { vault.Lock(); lockError = null; Render(); return; }
            busy = true; Render();
            Hello.VerifyAsync("Ouvrir le coffre-fort de MyDashboard").ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                busy = false;
                if (t.Result == "Verified")
                {
                    try { vault.Resume(); Opened(); return; }
                    catch (Exception ex) { vault.Lock(); lockError = ex.Message; }
                }
                else if (t.Result != "Canceled") lockError = "Windows Hello n'a pas pu vérifier (" + t.Result + "). Utilise ton mot de passe maître.";
                Render();
            })));
        }

        UIElement NewPassword()
        {
            var card = new StackPanel { Width = 420 };
            card.Children.Add(Ui.Text("Choisis un nouveau mot de passe maître", 18, FontWeights.Bold, "Text", new Thickness(0, 0, 0, 4)));
            card.Children.Add(Small("Ton coffre est ouvert grâce à la clé de secours. Elle reste valable.", "SubText", 12.5));
            var p1 = Pw(); var p2 = Pw(); p1.Margin = new Thickness(0, 14, 0, 8);
            card.Children.Add(p1); card.Children.Add(p2);
            var err = Colored("", Red); err.Visibility = Visibility.Collapsed; card.Children.Add(err);
            Button go = null;
            Action save = () =>
            {
                var why = PasswordProblem(p1.Password, p2.Password);
                if (why != null) { err.Text = why; err.Visibility = Visibility.Visible; return; }
                var pw = p1.Password; go.IsEnabled = false; busy = true;
                Task.Run(() => vault.SetPassword(pw)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    busy = false;
                    if (t.IsFaulted) { go.IsEnabled = true; err.Text = t.Exception.InnerException.Message; err.Visibility = Visibility.Visible; return; }
                    mustNewPassword = false; Toast("Nouveau mot de passe maître enregistré"); Render();
                })));
            };
            p2.KeyDown += (s, e) => { if (e.Key == Key.Enter) save(); };
            go = Btn("Primary", "\uE8FB", "Enregistrer", save); go.Margin = new Thickness(0, 10, 0, 0); go.HorizontalAlignment = HorizontalAlignment.Left;
            card.Children.Add(go);
            var box = Ui.Card(card, new Thickness(26, 22, 26, 22)); box.HorizontalAlignment = HorizontalAlignment.Left; box.VerticalAlignment = VerticalAlignment.Top;
            return box;
        }

        // ---------------------------------------------------------------- coffre ouvert

        UIElement Main()
        {
            var dock = new DockPanel();
            var top = new StackPanel();
            DockPanel.SetDock(top, Dock.Top); dock.Children.Add(top);

            // barre : recherche + ajouter + générer
            var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var add = Btn("Primary", "\uE710", "Ajouter", () => { openId = "new"; showGen = false; filter = "all"; Render(); });
            var gen = Btn("Ghost", "\uE8D7", "Générer", () => { showGen = !showGen; Render(); });
            add.Margin = new Thickness(8, 0, 0, 0); gen.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(gen, Dock.Right); DockPanel.SetDock(add, Dock.Right);
            bar.Children.Add(gen); bar.Children.Add(add);
            searchBox = Field("Rechercher un compte (site, identifiant, e-mail)…", query);
            searchBox.Margin = new Thickness(0);
            searchBox.TextChanged += (s, e) => { query = searchBox.Text; FillList(); };
            searchBox.KeyDown += (s, e) => { if (e.Key == Key.Escape) { searchBox.Text = ""; } };
            bar.Children.Add(searchBox);
            top.Children.Add(bar);

            if (showGen) top.Children.Add(GenCard());
            var banner = Banner();
            if (banner != null) top.Children.Add(banner);

            // filtres
            var used = vault.Entries.Select(e => e.Category).Where(c => c.Length > 0).Distinct().ToList();
            var cats = vault.Categories.Where(used.Contains).Concat(used.Where(c => !vault.Categories.Contains(c))).ToList();
            var choices = new List<string[]> { new[] { "all", "Tous (" + vault.Entries.Count + ")" } };
            if (vault.Entries.Any(e => e.Favorite)) choices.Add(new[] { "fav", "\u2605 Favoris" });
            if (issues.Count > 0) choices.Add(new[] { "issues", "À corriger (" + issues.Count + ")" });
            foreach (var c in cats) choices.Add(new[] { "cat:" + c, c });
            if (filter.StartsWith("cat:") && !cats.Contains(filter.Substring(4)) || filter == "issues" && issues.Count == 0) filter = "all";
            if (choices.Count > 1) { var chips = Chips("cf-filter", choices.ToArray(), filter, v => { filter = v; FillList(); }); chips.Margin = new Thickness(0, 0, 0, 4); top.Children.Add(chips); }

            listPanel = new StackPanel { Margin = new Thickness(0, 0, 10, 18) };
            dock.Children.Add(new ScrollViewer { Content = listPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            FillList();
            return dock;
        }

        /// <summary>Une seule alerte à la fois, la plus importante.</summary>
        UIElement Banner()
        {
            string text = null, action = null; Color c = Amber; Action go = null;
            if (CoffreSettings.Str("backup_dir").Length == 0 && vault.Entries.Count > 0)
            { text = "Aucune sauvegarde : si ce PC lâche, tes mots de passe sont perdus."; action = "Sauvegarder dans le cloud"; c = Red; go = () => { view = "settings"; scrollTo = "backup"; Render(); }; }
            else if (issues.Count > 0)
            {
                var counts = Health.Kinds.Select(k => new { k, n = issues.Values.Count(l => l.Any(i => i.Kind == k)) }).Where(x => x.n > 0).ToList();
                text = issues.Count + " mot" + (issues.Count > 1 ? "s" : "") + " de passe à changer : " + string.Join(", ", counts.Select(x => x.n + " " + KindWord(x.k, x.n))) + ".";
                if (counts.Any(x => x.k == "pwned")) c = Red;
                action = filter == "issues" ? null : "Voir";
                go = () => { filter = "issues"; Render(); };
            }
            else if (oldAppOpen)
            { text = "L'ancien CoffreFort est encore ouvert. Ça ne gêne pas (les changements des deux côtés sont fusionnés), mais tu peux le fermer : tout est ici."; c = Modules.C("#60A5FA"); }
            if (text == null) return null;
            var dp = new DockPanel();
            if (action != null) { var b = Ui.Button("Link", action, go); b.VerticalAlignment = VerticalAlignment.Center; b.Margin = new Thickness(12, 0, 0, 0); DockPanel.SetDock(b, Dock.Right); dp.Children.Add(b); }
            var ic = Ui.Icon("\uE7BA", 14); ic.Foreground = new SolidColorBrush(c); ic.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(ic, Dock.Left); dp.Children.Add(ic);
            var t = Ui.Text(text, 12.5, FontWeights.Normal, "Text", new Thickness(0)); t.VerticalAlignment = VerticalAlignment.Center;
            dp.Children.Add(t);
            return new Border { Child = dp, CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 9, 14, 9), Margin = new Thickness(0, 0, 0, 10), Background = new SolidColorBrush(Ui.Alpha(c, 0x1E)), BorderBrush = new SolidColorBrush(Ui.Alpha(c, 0x50)), BorderThickness = new Thickness(1) };
        }

        List<Entry> Visible()
        {
            var l = vault.Search(query);
            if (filter == "fav") l = l.Where(e => e.Favorite).ToList();
            else if (filter == "issues") l = l.Where(e => issues.ContainsKey(e.Id)).OrderBy(e => Array.IndexOf(Health.Kinds, issues[e.Id][0].Kind)).ToList();
            else if (filter.StartsWith("cat:")) { var c = filter.Substring(4); l = l.Where(e => e.Category == c).ToList(); }
            if (filter != "issues") l = l.OrderByDescending(e => e.Favorite).ToList();   // tri stable : favoris d'abord, puis par nom
            return l;
        }

        void FillList()
        {
            if (listPanel == null) return;
            listPanel.Children.Clear();
            otpTicks.Clear();
            if (openId == "new") listPanel.Children.Add(Editor(null));
            var l = Visible();
            if (vault.Entries.Count == 0 && openId != "new")
            {
                var sp = new StackPanel { Margin = new Thickness(0, 20, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 560 };
                sp.Children.Add(Ui.Text("Ton coffre est vide", 16, FontWeights.SemiBold, "Text", new Thickness(0)));
                sp.Children.Add(Small("Ajoute tes comptes un par un, ou récupère d'un coup ceux que ton navigateur (Chrome, Opera, Edge, Firefox…) a enregistrés.", "SubText", 12.5));
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
                row.Children.Add(Btn("Primary", "\uE710", "Ajouter un compte", () => { openId = "new"; Render(); }));
                row.Children.Add(Btn("Ghost", "\uE896", "Importer depuis le navigateur", () => { view = "settings"; scrollTo = "import"; Render(); }));
                sp.Children.Add(row);
                listPanel.Children.Add(sp);
                return;
            }
            if (l.Count == 0 && openId != "new") listPanel.Children.Add(Small("Aucun compte ne correspond à « " + query + " ».", "SubText", 13));
            foreach (var e in l.Take(400))
            {
                listPanel.Children.Add(EntryRow(e));
                if (openId == e.Id) listPanel.Children.Add(Editor(e));
            }
            if (l.Count > 400) listPanel.Children.Add(Small("… et " + (l.Count - 400) + " autres : affine la recherche.", "FaintText"));
        }

        UIElement EntryRow(Entry e)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(Letter(e.Site));
            var texts = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var name = Ui.Text(e.Site.Length > 0 ? e.Site : "(sans nom)", 14, FontWeights.SemiBold, "Text", new Thickness(0)); name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis;
            texts.Children.Add(name);
            var login = Ui.Text(e.Login.Length > 0 ? e.Login : "sans identifiant", 12, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)); login.TextWrapping = TextWrapping.NoWrap; login.TextTrimming = TextTrimming.CharacterEllipsis;
            texts.Children.Add(login);
            Grid.SetColumn(texts, 1); g.Children.Add(texts);
            List<Issue> iss;
            if (issues.TryGetValue(e.Id, out iss))
            {
                var p = Pill(Health.Labels[iss[0].Kind], KindColor(iss[0].Kind)); p.ToolTip = string.Join("\n", iss.Select(i => i.Text));
                Grid.SetColumn(p, 2); g.Children.Add(p);
            }
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            var otp = e.Totp.Length > 0 ? Otp.Parse(e.Totp) : null;
            if (otp != null)
            {
                // code à 6 chiffres en direct : un clic le copie
                var code = Ui.Text("", 13.5, FontWeights.SemiBold, "Text", new Thickness(0));
                code.FontFamily = new FontFamily("Consolas"); code.VerticalAlignment = VerticalAlignment.Center;
                var left = Ui.Text("", 11, FontWeights.Normal, "FaintText", new Thickness(6, 0, 0, 0)); left.VerticalAlignment = VerticalAlignment.Center;
                var cp2 = new StackPanel { Orientation = Orientation.Horizontal };
                cp2.Children.Add(Ui.Icon("", 12)); cp2.Children.Add(new Border { Width = 6 }); cp2.Children.Add(code); cp2.Children.Add(left);
                var ob = new Button { Content = cp2, Style = (Style)FindResource("Link"), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
                ob.ToolTip = "Code de double authentification : clique pour le copier";
                Action refresh = () =>
                {
                    int s = Otp.Left(otp);
                    code.Text = Otp.Pretty(Otp.Now(otp));
                    left.Text = s + " s";
                    left.Foreground = s <= 5 ? new SolidColorBrush(Amber) : (Brush)FindResource("FaintText");
                };
                refresh();
                otpTicks.Add(refresh);
                ob.Click += (s, ev) => Copy("Code à " + otp.Digits + " chiffres", Otp.Now(otp));
                btns.Children.Add(ob);
            }
            var cu = IconBtn("\uE77B", "Copier l'identifiant" + (e.Login.Length > 0 ? " (" + e.Login + ")" : ""), () => Copy("Identifiant", e.Login)); cu.IsEnabled = e.Login.Length > 0;
            var cp = IconBtn("\uE8D7", "Copier le mot de passe", () => Copy("Mot de passe", e.Password)); cp.IsEnabled = e.Password.Length > 0;
            var site = Web(e.Url) ?? (e.Site.Contains(".") && !e.Site.Contains(" ") ? Web(e.Site) : null);
            var os = IconBtn("\uE774", site == null ? "Pas d'adresse de site" : "Ouvrir " + Importer.Host(site), () => OpenSite(e)); os.IsEnabled = site != null;
            var star = IconBtn(e.Favorite ? "\uE735" : "\uE734", e.Favorite ? "Retirer des favoris" : "Mettre en favori", () => Save(e, x => x.Favorite = !x.Favorite, null));
            if (e.Favorite) star.Foreground = new SolidColorBrush(Amber);
            btns.Children.Add(cu); btns.Children.Add(cp); btns.Children.Add(os); btns.Children.Add(star);
            Grid.SetColumn(btns, 3); g.Children.Add(btns);
            bool open = openId == e.Id;
            var row = new Border { Child = g, CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 7, 8, 7), Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 0, 2),
                Background = new SolidColorBrush(open ? Color.FromArgb(0x18, 255, 255, 255) : Colors.Transparent) };
            row.MouseEnter += (s, ev) => { if (openId != e.Id) row.Background = new SolidColorBrush(Color.FromArgb(0x0C, 255, 255, 255)); };
            row.MouseLeave += (s, ev) => { if (openId != e.Id) row.Background = Brushes.Transparent; };
            row.MouseLeftButtonUp += (s, ev) => { openId = openId == e.Id ? null : e.Id; showGen = false; Render(); };
            return row;
        }

        void Save(Entry e, Action<Entry> change, string toast)
        {
            if (still) return;
            try
            {
                if (e == null) return;
                vault.Update(e, change);
                Analyze();
                if (toast != null) Toast(toast);
            }
            catch (Exception ex) { Toast("Pas enregistré : " + ex.Message); }
            Render();
        }

        // ---------------------------------------------------------------- fiche (ajout / modification)

        UIElement Editor(Entry e)
        {
            bool isNew = e == null;
            var sp = new StackPanel();
            List<Issue> iss;
            if (!isNew && issues.TryGetValue(e.Id, out iss))
                foreach (var i in iss) sp.Children.Add(Colored("\u26A0 " + Health.Labels[i.Kind] + " : " + i.Text, KindColor(i.Kind)));
            if (sp.Children.Count > 0) sp.Children.Add(new Border { Height = 10 });

            var fSite = Field("Nom du site ou du jeu (ex. Steam)", isNew ? "" : e.Site);
            var fUser = Field("Pseudo ou identifiant", isNew ? "" : e.Username);
            var fUrl = Field("Adresse du site (ex. store.steampowered.com)", isNew ? "" : e.Url);
            var fMail = Field("E-mail du compte", isNew ? "" : e.Email);
            var fNotes = Field("Notes (questions secrètes, codes de récupération…)", isNew ? "" : e.Notes);
            fNotes.AcceptsReturn = true; fNotes.TextWrapping = TextWrapping.Wrap; fNotes.Height = double.NaN; fNotes.MinHeight = 64; fNotes.VerticalContentAlignment = VerticalAlignment.Top;
            string category = isNew ? (filter.StartsWith("cat:") ? filter.Substring(4) : "") : e.Category;
            bool fav = !isNew && e.Favorite;

            // mot de passe : masqué, œil pour voir, dé pour générer
            var pwGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            pwGrid.ColumnDefinitions.Add(new ColumnDefinition());
            pwGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var pHidden = Pw(); pHidden.Margin = new Thickness(0); pHidden.Password = isNew ? "" : e.Password;
            var pShown = Field("Mot de passe", pHidden.Password); pShown.Margin = new Thickness(0); pShown.FontFamily = new FontFamily("Consolas"); pShown.Visibility = Visibility.Collapsed;
            pwGrid.Children.Add(pHidden); pwGrid.Children.Add(pShown);
            var strength = Small("");
            Func<string> pw = () => pShown.Visibility == Visibility.Visible ? pShown.Text : pHidden.Password;
            Action upd = () => { var p = pw(); if (p.Length == 0) { strength.Text = ""; return; } Color c; strength.Text = "Solidité : " + Gen.Strength(Gen.Estimate(p), out c) + " · " + p.Length + " caractères"; strength.Foreground = new SolidColorBrush(c); };
            pHidden.PasswordChanged += (s, ev) => upd();
            pShown.TextChanged += (s, ev) => upd();
            var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            Button eye = null;
            Action reveal = () =>
            {
                bool show = pShown.Visibility != Visibility.Visible;
                if (show) { pShown.Text = pHidden.Password; pShown.Visibility = Visibility.Visible; pHidden.Visibility = Visibility.Collapsed; }
                else { pHidden.Password = pShown.Text; pHidden.Visibility = Visibility.Visible; pShown.Visibility = Visibility.Collapsed; }
                eye.Content = Ui.Icon(show ? "\uED1A" : "\uE7B3", 14);
            };
            eye = IconBtn("\uE7B3", "Afficher / masquer", reveal);
            tools.Children.Add(eye);
            tools.Children.Add(IconBtn("\uE72C", "Générer un mot de passe solide (réglages du générateur)", () =>
            {
                string np;
                try { np = Gen.Make(); } catch (Exception ex) { Toast(ex.Message); return; }
                if (pShown.Visibility != Visibility.Visible) reveal();
                pShown.Text = np;
            }));
            tools.Children.Add(IconBtn("\uE8C8", "Copier le mot de passe", () => Copy("Mot de passe", pw())));
            Grid.SetColumn(tools, 1); pwGrid.Children.Add(tools);
            upd();

            var pwBox = new StackPanel(); pwBox.Children.Add(pwGrid); pwBox.Children.Add(strength);
            sp.Children.Add(Row("Site", fSite));
            sp.Children.Add(Row("Identifiant", fUser));
            sp.Children.Add(Row("Mot de passe", pwBox));
            sp.Children.Add(new Border { Height = 6 });
            sp.Children.Add(Row("Adresse", fUrl));

            // « Plus » : le reste, replié
            var more = new StackPanel { Visibility = Visibility.Collapsed };
            bool hasMore = !isNew && (e.Email.Length > 0 || e.Notes.Length > 0 || e.Apps.Count > 0 || e.Totp.Length > 0);
            more.Children.Add(Row("E-mail", fMail));
            var catChoices = new List<string[]> { new[] { "", "Aucune" } };
            catChoices.AddRange(vault.Categories.Select(c => new[] { c, c }));
            if (category.Length > 0 && !vault.Categories.Contains(category)) catChoices.Add(new[] { category, category });
            var catChips = Chips("cf-cat-" + (isNew ? "new" : e.Id), catChoices.ToArray(), category, v => category = v); catChips.Margin = new Thickness(0, 6, 0, 4);
            more.Children.Add(Row("Catégorie", catChips));
            more.Children.Add(Row("Notes", fNotes));
            var fApps = Field("Programmes Windows remplis par " + AutoType.KeyName + " (ex. steamwebhelper.exe)", isNew ? "" : string.Join(", ", e.Apps));
            more.Children.Add(Row("Applis", fApps));
            // double authentification : facultative
            var fOtp = Field("Facultatif : clé de double authentification donnée par le site (ou lien otpauth://)", isNew ? "" : e.Totp);
            fOtp.FontFamily = new FontFamily("Consolas");
            var otpInfo = Small("");
            Action otpUpd = () =>
            {
                var tx = fOtp.Text.Trim();
                if (tx.Length == 0) { otpInfo.Text = "Rien à mettre si le compte n'a pas de double authentification. Sinon, sur le site : « Ajouter une appli d'authentification » → « Je ne peux pas scanner » → copie la clé ici."; otpInfo.Foreground = (Brush)FindResource("FaintText"); return; }
                string why; var k = Otp.Parse(tx, out why);
                if (k == null) { otpInfo.Text = "Clé pas reconnue : " + why + "."; otpInfo.Foreground = new SolidColorBrush(Red); return; }
                otpInfo.Text = "Code actuel : " + Otp.Pretty(Otp.Now(k)) + " (change toutes les " + k.Period + " s). Tape-le sur le site pour finir d'activer la double authentification.";
                otpInfo.Foreground = new SolidColorBrush(Green);
            };
            fOtp.TextChanged += (s, ev) => otpUpd();
            otpUpd();
            var otpBox = new StackPanel();
            if (!isNew && e.Totp.Length > 0)
            {
                // clé déjà enregistrée : masquée comme le mot de passe (elle suffit à fabriquer les codes), visible seulement sur demande
                fOtp.Visibility = Visibility.Collapsed;
                var hidden = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 6) };
                var note = Small("Une clé est enregistrée (masquée).", "SubText"); note.VerticalAlignment = VerticalAlignment.Center; note.Margin = new Thickness(0, 0, 12, 0);
                hidden.Children.Add(note);
                Action showKey = () => { hidden.Visibility = Visibility.Collapsed; fOtp.Visibility = Visibility.Visible; };
                var seeKey = Btn("Link", null, "Voir ou changer la clé", showKey); seeKey.Margin = new Thickness(0, 0, 12, 0);
                hidden.Children.Add(seeKey);
                hidden.Children.Add(Btn("Link", null, "Retirer", () => { fOtp.Text = ""; showKey(); }));
                otpBox.Children.Add(hidden);
            }
            otpBox.Children.Add(fOtp); otpBox.Children.Add(otpInfo);
            more.Children.Add(Row("Code 2FA", otpBox));
            var favT = Ui.Toggle("Favori (en haut de la liste)", fav, v => fav = v); favT.Margin = new Thickness(0, 6, 0, 6);
            more.Children.Add(Row("", favT));
            if (!isNew)
            {
                var info = "Créé " + When(e.Created) + (e.PwChanged > 0 ? " · mot de passe changé " + When(e.PwChanged) : "") + (e.Apps.Count > 0 ? " · appli Android : " + string.Join(", ", e.Apps) : "");
                more.Children.Add(Row("", Small(info)));
            }
            Button moreBtn = null;
            moreBtn = Ui.Button("Link", hasMore ? "Moins" : "Plus : e-mail, catégorie, notes, applis, code 2FA", () =>
            {
                bool show = more.Visibility != Visibility.Visible;
                more.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                moreBtn.Content = show ? "Moins" : "Plus : e-mail, catégorie, notes, applis, code 2FA";
            });
            if (hasMore) more.Visibility = Visibility.Visible;
            moreBtn.HorizontalAlignment = HorizontalAlignment.Left; moreBtn.Margin = new Thickness(120, 0, 0, 6);
            sp.Children.Add(moreBtn);
            sp.Children.Add(more);

            var err = Colored("", Red); err.Visibility = Visibility.Collapsed; sp.Children.Add(err);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(120, 10, 0, 0) };
            Action save = () =>
            {
                var site = fSite.Text.Trim(); var url = fUrl.Text.Trim();
                if (site.Length == 0 && url.Length > 0) site = Importer.SiteName("", Web(url) ?? url);
                if (site.Length == 0) { err.Text = "Donne au moins un nom (ou l'adresse du site)."; err.Visibility = Visibility.Visible; return; }
                var otpText = fOtp.Text.Trim();
                if (otpText.Length > 0 && Otp.Parse(otpText) == null) { err.Text = "La clé de double authentification n'est pas reconnue : corrige-la ou vide la case."; err.Visibility = Visibility.Visible; return; }
                if (still) return;
                try
                {
                    var p = pw();
                    if (isNew)
                    {
                        var ne = vault.Add(site, fUser.Text.Trim(), p, url, fNotes.Text, fMail.Text.Trim(), category, fav);
                        if (fApps.Text.Trim().Length > 0 || otpText.Length > 0) vault.Update(ne, x => { x.Apps = AppList(fApps.Text); x.Totp = otpText; });
                        openId = null; query = ""; Analyze(); Toast(site + " ajouté");
                    }
                    else
                    {
                        vault.Update(e, x => { x.Site = site; x.Username = fUser.Text.Trim(); x.Password = p; x.Url = url; x.Email = fMail.Text.Trim(); x.Notes = fNotes.Text; x.Category = category; x.Favorite = fav; x.Apps = AppList(fApps.Text); x.Totp = otpText; });
                        openId = null; Analyze(); Toast(site + " enregistré");
                    }
                }
                catch (Exception ex) { err.Text = "Pas enregistré : " + ex.Message; err.Visibility = Visibility.Visible; return; }
                Render();
            };
            foreach (var tb in new[] { fSite, fUser, fUrl, fMail }) tb.KeyDown += (s, ev) => { if (ev.Key == Key.Enter) save(); };
            pHidden.KeyDown += (s, ev) => { if (ev.Key == Key.Enter) save(); };
            pShown.KeyDown += (s, ev) => { if (ev.Key == Key.Enter) save(); };
            actions.Children.Add(Btn("Primary", "\uE8FB", isNew ? "Ajouter" : "Enregistrer", save));
            actions.Children.Add(Btn("Ghost", null, "Annuler", () => { openId = null; Render(); }));
            if (!isNew)
            {
                var confirm = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed, Margin = new Thickness(10, 0, 0, 0) };
                var q = Colored("Supprimer " + e.Site + " ?", Red); q.Margin = new Thickness(0, 0, 10, 0); q.VerticalAlignment = VerticalAlignment.Center;
                confirm.Children.Add(q);
                confirm.Children.Add(Btn("Ghost", null, "Oui, supprimer", () => { if (still) return; try { vault.Delete(e); openId = null; Analyze(); Toast(e.Site + " supprimé"); } catch (Exception ex) { Toast(ex.Message); } Render(); }));
                confirm.Children.Add(Btn("Ghost", null, "Non", () => confirm.Visibility = Visibility.Collapsed));
                Button del = null;
                del = Btn("Ghost", "\uE74D", "Supprimer", () => { confirm.Visibility = Visibility.Visible; });
                actions.Children.Add(del);
                actions.Children.Add(confirm);
            }
            sp.Children.Add(actions);

            var card = Ui.Card(sp, new Thickness(20, 16, 20, 16));
            card.Margin = new Thickness(isNew ? 0 : 46, 2, 0, 10);
            if (isNew)
            {
                var wrap = new StackPanel();
                wrap.Children.Add(Ui.Text("Nouveau compte", 15, FontWeights.SemiBold, "Text", new Thickness(0, 0, 0, 10)));
                sp.Children.Insert(0, wrap);
            }
            Dispatcher.BeginInvoke(new Action(() => { if (isNew) fSite.Focus(); }), DispatcherPriority.Input);
            return card;
        }

        static List<string> AppList(string text)
        {
            return text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(a => a.Trim().ToLowerInvariant()).Select(a => a.EndsWith(".exe") ? a : a + ".exe").Distinct().ToList();
        }

        // ---------------------------------------------------------------- générateur rapide

        UIElement GenCard()
        {
            var o = Gen.Options();
            var sp = new StackPanel();
            var head = new DockPanel();
            var close = IconBtn("\uE711", "Fermer", () => { showGen = false; Render(); }); DockPanel.SetDock(close, Dock.Right); head.Children.Add(close);
            head.Children.Add(Ui.Text("Générateur", 15, FontWeights.SemiBold, "Text", new Thickness(0, 4, 0, 0)));
            sp.Children.Add(head);
            var outBox = new TextBox { IsReadOnly = true, FontFamily = new FontFamily("Consolas"), Margin = new Thickness(0, 10, 0, 6) };
            outBox.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            outBox.FontFamily = new FontFamily("Consolas"); outBox.FontSize = 18; outBox.Height = 46;
            var info = Small("");
            Action regen = () =>
            {
                try { outBox.Text = still ? DemoPassword(o) : Gen.Make(o); Color c; var lbl = Gen.Strength(Gen.Bits(o), out c); info.Text = lbl + " · " + (int)Gen.Bits(o) + " bits d'aléa"; info.Foreground = new SolidColorBrush(c); }
                catch (Exception ex) { outBox.Text = ""; info.Text = ex.Message; info.Foreground = new SolidColorBrush(Red); }
            };
            var dp = new DockPanel();
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 4, 0, 0) };
            row.Children.Add(Btn("Primary", "\uE8C8", "Copier", () => Copy("Mot de passe", outBox.Text)));
            row.Children.Add(Btn("Ghost", "\uE72C", "Un autre", regen));
            DockPanel.SetDock(row, Dock.Right); dp.Children.Add(row);
            dp.Children.Add(outBox);
            sp.Children.Add(dp);
            sp.Children.Add(info);
            var size = new ContentControl();
            Action fillSize = null;
            fillSize = () =>
            {
                var m = (string)o["mode"];
                var key = m == "words" ? "words" : m == "pin" ? "pin_length" : "length";
                int min = m == "words" ? 3 : m == "pin" ? 4 : 8, max = m == "words" ? 10 : m == "pin" ? 12 : 64;
                var st = Stepper(Convert.ToInt32(o[key]), min, max, v => { o[key] = v; if (!still) Gen.SaveOptions(o); regen(); }, m == "words" ? " mots" : m == "pin" ? " chiffres" : " caractères");
                st.Margin = new Thickness(14, 0, 0, 0);
                size.Content = st;
            };
            var modes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            foreach (var m in new[] { new[] { "chars", "Caractères" }, new[] { "words", "Mots" }, new[] { "pin", "Code PIN" } })
            {
                var rb = new RadioButton { Content = m[1], GroupName = "cf-genmode", IsChecked = (string)o["mode"] == m[0] };
                rb.SetResourceReference(FrameworkElement.StyleProperty, "Seg");
                var val = m[0];
                rb.Checked += (s, ev) => { o["mode"] = val; if (!still) Gen.SaveOptions(o); fillSize(); regen(); };
                modes.Children.Add(rb);
            }
            modes.Children.Add(size);
            var opts = Ui.Button("Link", "Toutes les options", () => { view = "settings"; scrollTo = "gen"; showGen = false; Render(); });
            opts.Margin = new Thickness(14, 0, 0, 0); opts.VerticalAlignment = VerticalAlignment.Center;
            modes.Children.Add(opts);
            sp.Children.Add(modes);
            fillSize(); regen();
            var card = Ui.Card(sp, new Thickness(20, 12, 14, 14)); card.Margin = new Thickness(0, 0, 0, 10);
            return card;
        }

        // =============================================================== réglages

        UIElement Settings()
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 10, 18), MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
            var anchors = new Dictionary<string, FrameworkElement>();
            Action<string, UIElement> add = (k, el) => { anchors[k] = (FrameworkElement)el; sp.Children.Add(el); };
            add("backup", BackupSection());
            add("browser", BrowserSection());
            add("phone", PhoneSection());
            add("import", ImportSection());
            add("security", SecuritySection());
            add("master", MasterSection());
            add("gen", GenSection());
            add("cats", CategorySection());
            settingsScroll = new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            if (scrollTo != null && anchors.ContainsKey(scrollTo))
            {
                var target = anchors[scrollTo]; scrollTo = null;
                settingsScroll.Loaded += (s, e) => Dispatcher.BeginInvoke(new Action(() => target.BringIntoView(new Rect(0, 0, 10, 400))), DispatcherPriority.Background);
            }
            return settingsScroll;
        }

        UIElement BackupSection()
        {
            var sp = new StackPanel();
            var dir = CoffreSettings.Str("backup_dir");
            if (dir.Length > 0)
            {
                sp.Children.Add(Ui.Text(dir, 13, FontWeights.SemiBold, "Text", new Thickness(0)));
                bool reach = still || Directory.Exists(Path.GetDirectoryName(dir.TrimEnd('\\')) ?? dir);
                sp.Children.Add(reach ? Small("Dernière copie : " + When(LastBackup()) + ". Une copie est faite à chaque changement, et une version par jour est gardée 30 jours.", "SubText")
                                      : Colored("Dossier introuvable : le cloud est-il toujours installé ?", Red));
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
                row.Children.Add(Btn("Primary", "\uE753", "Sauvegarder maintenant", () =>
                {
                    if (still) return;
                    try { CloudBackup.Run(vault.FilePath, dir); CoffreSettings.Set("last_backup", VaultFile.Now()); Toast("Coffre sauvegardé dans le cloud"); } catch (Exception ex) { Toast("Sauvegarde impossible : " + ex.Message); }
                    Render();
                }));
                row.Children.Add(Btn("Ghost", "\uE8B7", "Ouvrir le dossier", () => { if (!still && Directory.Exists(dir)) Process.Start("explorer.exe", "\"" + dir + "\""); }));
                sp.Children.Add(row);
            }
            var clouds = still ? new List<CloudBackup.Cloud> { new CloudBackup.Cloud { Name = "MEGA", Folder = @"C:\Users\moi\Documents\MEGA\CoffreFort-Sauvegarde" }, new CloudBackup.Cloud { Name = "OneDrive", Folder = @"C:\Users\moi\OneDrive\CoffreFort-Sauvegarde" } } : CloudBackup.Detect();
            var others = clouds.Where(c => !string.Equals(c.Folder.TrimEnd('\\'), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)).ToList();
            var choose = new WrapPanel { Margin = new Thickness(0, dir.Length > 0 ? 14 : 0, 0, 0) };
            if (dir.Length > 0 && others.Count > 0) sp.Children.Add(Small("Changer de cloud :", "SubText"));
            Action<string> use = f =>
            {
                if (still) return;
                try { CloudBackup.Run(vault.FilePath, f); CoffreSettings.Set("backup_dir", f); CoffreSettings.Set("last_backup", VaultFile.Now()); Toast("Sauvegarde activée : " + f); }
                catch (Exception ex) { Toast("Dossier inutilisable : " + ex.Message); }
                Render();
            };
            foreach (var c in others)
            {
                var b = Btn(dir.Length == 0 ? "Primary" : "Ghost", "\uE753", "Utiliser " + c.Name, () => use(c.Folder)); b.Margin = new Thickness(0, 0, 8, 8); b.ToolTip = c.Folder;
                choose.Children.Add(b);
            }
            var pick = Btn("Ghost", "\uE8B7", "Choisir un dossier…", () =>
            {
                var f = FolderPicker.Pick(Window.GetWindow(this), "Dossier de sauvegarde (de préférence synchronisé avec un cloud)", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
                if (f == null) return;
                if (!string.Equals(Path.GetFileName(f.TrimEnd('\\')), CloudBackup.FolderName, StringComparison.OrdinalIgnoreCase)) f = Path.Combine(f, CloudBackup.FolderName);
                use(f);
            });
            pick.Margin = new Thickness(0, 0, 8, 8);
            choose.Children.Add(pick);
            sp.Children.Add(choose);
            if (dir.Length > 0)
            {
                var stop = Ui.Button("Link", "Ne plus sauvegarder", () => { if (!still) { CoffreSettings.Set("backup_dir", ""); Render(); } });
                stop.HorizontalAlignment = HorizontalAlignment.Left;
                sp.Children.Add(stop);
            }
            return Section("Sauvegarde dans le cloud", dir.Length == 0 ? "Une copie CHIFFRÉE du coffre dans ton cloud (MEGA, OneDrive, Google Drive…) : si le PC lâche, tu retrouves tout avec ton mot de passe maître. Illisible pour quiconque d'autre." : null, sp);
        }

        // ---------------------------------------------------------------- navigateur et applis

        string demoExt = "mine";

        UIElement BrowserSection()
        {
            var sp = new StackPanel();
            var state = still ? demoExt : ExtHost.State();
            if (state != "mine")
            {
                sp.Children.Add(Small(state == "coffrefort"
                    ? "Ton extension Coffre-fort parle encore à l'ancien CoffreFort. Branche-la ici : elle remplira tes identifiants depuis MyDashboard (tu pourras revenir en arrière)."
                    : "L'extension remplit tes identifiants sur les sites, dans Chrome, Brave, Opera / Opera GX et Edge. Branche-la, puis charge-la dans ton navigateur.", "SubText", 12.5));
                var b = Btn("Primary", "\uEA86", "Brancher l'extension sur MyDashboard", () =>
                {
                    if (still) return;
                    try { ExtHost.Install(); Toast("Extension branchée : redémarre ton navigateur"); } catch (Exception ex) { Toast("Impossible : " + ex.Message); }
                    scrollTo = "browser"; Render();
                });
                b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 12, 0, 0);
                sp.Children.Add(b);
            }
            else
            {
                sp.Children.Add(Colored("\u2713 L'extension parle à MyDashboard.", Green, 13));
                sp.Children.Add(Small("Pas encore dans ton navigateur, ou elle signale un « mauvais dossier » ? Ouvre brave://extensions (ou opera://, chrome://, edge://), active le « Mode développeur », supprime l'ancienne extension CoffreFort puis « Charger l'extension non empaquetée » et choisis ce dossier :", "SubText", 12.5));
                var dirRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
                var dir = still ? @"C:\Users\moi\AppData\Local\MyDashboard\Coffre\extension" : ExtHost.ExtensionDir;
                var copy = Btn("Ghost", "\uE8C8", "Copier", () => { if (!still) { try { System.Windows.Clipboard.SetText(dir); Toast("Chemin copié"); } catch { } } });
                copy.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(copy, Dock.Right); dirRow.Children.Add(copy);
                var path = Field("", dir); path.IsReadOnly = true; path.Margin = new Thickness(0); path.FontFamily = new FontFamily("Consolas"); path.FontSize = 12;
                dirRow.Children.Add(path);
                sp.Children.Add(dirRow);
                if (still || ExtHost.CanGoBack)
                {
                    var back = Ui.Button("Link", "Rendre l'extension à l'ancien CoffreFort", () =>
                    {
                        if (still) return;
                        try { ExtHost.GiveBack(); Toast("L'extension parle de nouveau à l'ancien CoffreFort"); } catch (Exception ex) { Toast(ex.Message); }
                        scrollTo = "browser"; Render();
                    });
                    back.HorizontalAlignment = HorizontalAlignment.Left; back.Margin = new Thickness(0, 8, 0, 0);
                    sp.Children.Add(back);
                }
            }

            // extensions associées
            var paired = vault.Paired.OfType<Dictionary<string, object>>().ToList();
            sp.Children.Add(Ui.Text("Navigateurs autorisés", 13.5, FontWeights.SemiBold, "Text", new Thickness(0, 18, 0, 4)));
            if (paired.Count == 0) sp.Children.Add(Small("Aucun pour l'instant : ouvre l'extension et clique « Associer », MyDashboard te demandera de vérifier un code.", "FaintText"));
            foreach (var p in paired)
            {
                var pp = p;
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                var rv = Ui.Button("Link", "Retirer l'accès", () => { if (still) return; try { CoffreCore.Revoke(pp); Toast("Accès retiré"); } catch (Exception ex) { Toast(ex.Message); } scrollTo = "browser"; Render(); });
                DockPanel.SetDock(rv, Dock.Right); row.Children.Add(rv);
                double date; double.TryParse(Convert.ToString(p.ContainsKey("date") ? p["date"] : 0, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out date);
                var name = Ui.Text((p.ContainsKey("name") ? Convert.ToString(p["name"]) : "Navigateur") + "  ·  autorisé " + When(date), 13, FontWeights.Normal, "Text", new Thickness(0, 4, 0, 0));
                row.Children.Add(name);
                sp.Children.Add(row);
            }

            // Ctrl+Alt+L
            sp.Children.Add(new Border { Height = 1, Margin = new Thickness(0, 16, 0, 14), Background = (Brush)FindResource("Line") });
            var hk = new DockPanel();
            var box = new HotkeyBox(AutoType.Combo, AutoType.DefaultKey, AutoType.HotId, v => { if (!still) { AutoType.SetKey(v); scrollTo = "browser"; Render(); } }, !still, true);
            DockPanel.SetDock(box, Dock.Right); hk.Children.Add(box);
            hk.Children.Add(Ui.Text("Remplir les applis Windows", 13.5, FontWeights.SemiBold, "Text", new Thickness(0, 6, 0, 0)));
            sp.Children.Add(hk);
            sp.Children.Add(Small("Dans Steam, Battle.net, Epic, Riot… clique dans le champ identifiant puis appuie sur " + AutoType.KeyName + " : MyDashboard tape l'identifiant, Tab et le mot de passe dans cette fenêtre seulement. La première fois, choisis le compte : il est retenu pour cette appli.", "SubText", 12.5));
            if (!still && AutoType.Problem != null) sp.Children.Add(Colored(AutoType.Problem, Amber));
            if (!Shell.IsAdmin)
            {
                sp.Children.Add(Small("Une appli lancée en administrateur (certains launchers et jeux) refuse la saisie de MyDashboard : relance-le en administrateur pour la remplir aussi.", "FaintText"));
                var ab = still ? (FrameworkElement)Btn("Ghost", "", "Relancer en administrateur", () => { }) : Shell.AdminButton("coffre");
                ab.HorizontalAlignment = HorizontalAlignment.Left; ab.Margin = new Thickness(0, 6, 0, 0);
                sp.Children.Add(ab);
            }
            var linked = vault.Entries.Where(x => x.Apps.Count > 0).OrderBy(x => x.Site, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (linked.Count > 0) sp.Children.Add(Small("Déjà associés : " + string.Join(" · ", linked.Take(12).Select(x => x.Site + " (" + string.Join(", ", x.Apps) + ")")) + (linked.Count > 12 ? " …" : ""), "FaintText"));
            return Section("Navigateur et applis", null, sp);
        }

        // ---------------------------------------------------------------- téléphone Android

        bool demoPhones = true;
        Action phoneRefresh;
        bool? firewallOk;
        string confirmRemove;
        DispatcherTimer pairTimer;

        UIElement PhoneSection()
        {
            var sp = new StackPanel();
            sp.Children.Add(Small("Consulte et copie tes mots de passe sur ton téléphone Android (sans pouvoir les modifier). Il garde une copie chiffrée du coffre, qui s'ouvre avec ton mot de passe maître, et se met à jour tout seul quand il est sur le même Wi-Fi que ce PC, MyDashboard ouvert.", "SubText", 12.5));
            var live = new StackPanel();
            sp.Children.Add(live);
            Action fill = null;
            fill = () =>
            {
                live.Children.Clear();
                bool running = still || Mobile.Running;
                var phones = still ? (demoPhones ? new List<Mobile.Phone> { new Mobile.Phone { Id = "demo", Name = "A53 de Red", LastSync = Mobile.UnixNow() - 600 } } : new List<Mobile.Phone>()) : Mobile.LoadPhones();

                var tg = Ui.Toggle("Synchroniser mon coffre avec mon téléphone par le Wi-Fi", running, v =>
                {
                    if (still) return;
                    if (v) { if (!Mobile.Start()) Toast("La synchro n'a pas pu démarrer : " + Mobile.Error); }
                    else Mobile.Stop();
                    CoffreSettings.Set("mobile_sync", Mobile.Running);
                    fill();
                });
                tg.Margin = new Thickness(0, 12, 0, 4);
                live.Children.Add(tg);
                if (!still && Mobile.Error != null && !Mobile.Running) live.Children.Add(Colored("La synchro n'a pas pu démarrer : " + Mobile.Error, Red));
                if (running)
                {
                    var addrs = still ? new List<string> { "192.168.1.20" } : Mobile.LocalAddresses();
                    live.Children.Add(Small("Adresse de ce PC, à taper sur le téléphone s'il ne le trouve pas : " + (addrs.Count > 0 ? string.Join(", ", addrs) : "aucune (pas de réseau)"), "FaintText"));
                    if (!still && firewallOk == null)
                        System.Threading.Tasks.Task.Run(() => Mobile.FirewallReady()).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => { firewallOk = t.Result; fill(); })));
                    if (!still && firewallOk == false)
                    {
                        live.Children.Add(Colored("Le pare-feu de Windows peut empêcher le téléphone de joindre ce PC.", Amber));
                        var fw = Ui.Button("Link", "Autoriser le téléphone dans le pare-feu (réseau local seulement)", () =>
                        {
                            System.Diagnostics.Process p;
                            try { p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Updater.ExePath, Mobile.FirewallFlag) { UseShellExecute = true, Verb = "runas", WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden }); }
                            catch (Exception) { Toast("Autorisation du pare-feu refusée"); return; }
                            System.Threading.Tasks.Task.Run(() => { p.WaitForExit(60000); return Mobile.FirewallReady(); }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => { firewallOk = t.Result; Toast(t.Result ? "Pare-feu ouvert pour le téléphone" : "Le pare-feu n'a pas pu être ouvert"); fill(); })));
                        });
                        fw.HorizontalAlignment = HorizontalAlignment.Left; fw.Margin = new Thickness(0, 4, 0, 0);
                        live.Children.Add(fw);
                    }
                }

                if (phones.Count > 0) live.Children.Add(Ui.Text("Téléphones associés", 13.5, FontWeights.SemiBold, "Text", new Thickness(0, 16, 0, 4)));
                foreach (var ph in phones)
                {
                    var p = ph;
                    var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                    bool asking = confirmRemove == p.Id;
                    var rm = Ui.Button("Link", asking ? "Confirmer : il ne recevra plus le coffre" : "Retirer", () =>
                    {
                        if (still) return;
                        if (confirmRemove != p.Id) { confirmRemove = p.Id; fill(); return; }
                        confirmRemove = null;
                        Mobile.RemovePhone(p.Id);
                        Toast("« " + p.Name + " » retiré (la copie chiffrée reste sur le téléphone : « Dissocier » dans l'appli l'efface)");
                        fill();
                    });
                    DockPanel.SetDock(rm, Dock.Right); row.Children.Add(rm);
                    var ic = Ui.Icon("\uE8EA", 14); ic.Margin = new Thickness(0, 4, 10, 0); DockPanel.SetDock(ic, Dock.Left); row.Children.Add(ic);
                    row.Children.Add(Ui.Text(p.Name + "  ·  " + (p.LastSync > 0 ? "synchronisé " + When(p.LastSync) : "jamais synchronisé"), 13, FontWeights.Normal, "Text", new Thickness(0, 4, 0, 0)));
                    live.Children.Add(row);
                }

                if (running)
                {
                    if (!still && Mobile.Pairing)
                    {
                        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
                        var left = (int)Math.Max(0, (Mobile.PairingUntil - DateTime.Now).TotalSeconds);
                        var lbl = Ui.Text("Sur le téléphone : « Rechercher mon PC »   (" + left / 60 + ":" + (left % 60).ToString("00") + ")", 13, FontWeights.SemiBold, "Text", new Thickness(0, 4, 14, 0));
                        row.Children.Add(lbl);
                        row.Children.Add(Ui.Button("Link", "Annuler", () => { Mobile.StopPairing(); fill(); }));
                        live.Children.Add(row);
                        if (pairTimer == null)
                        {
                            pairTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                            pairTimer.Tick += (s, e) =>
                            {
                                if (!Mobile.Pairing) { pairTimer.Stop(); pairTimer = null; if (phoneRefresh != null) phoneRefresh(); return; }
                                if (phoneRefresh != null) phoneRefresh();
                            };
                            pairTimer.Start();
                        }
                    }
                    else
                    {
                        var b = Btn(phones.Count == 0 ? "Primary" : "Ghost", "\uE8EA", phones.Count == 0 ? "Associer mon téléphone" : "Associer un autre téléphone", () => { if (still) return; Mobile.StartPairing(); fill(); });
                        b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 12, 0, 0);
                        live.Children.Add(b);
                    }
                }

                // installer l'appli
                var inst = new DockPanel { Margin = new Thickness(0, 16, 0, 0) };
                var qr = new Image { Source = ColisApp.Qr.Image(ColisApp.Qr.Encode(Mobile.ApkUrl), 4), Width = phones.Count == 0 ? 132 : 92, Height = phones.Count == 0 ? 132 : 92, SnapsToDevicePixels = true, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Top };
                RenderOptions.SetBitmapScalingMode(qr, BitmapScalingMode.NearestNeighbor);
                DockPanel.SetDock(qr, Dock.Left); inst.Children.Add(qr);
                var col = new StackPanel();
                col.Children.Add(Ui.Text(phones.Count == 0 ? "Pas encore l'appli sur ton téléphone ?" : "Installer l'appli sur un autre téléphone", 13.5, FontWeights.SemiBold, "Text", new Thickness(0)));
                col.Children.Add(Small("Scanne ce code avec l'appareil photo du téléphone, télécharge CoffreFort.apk, puis ouvre-le. Android demande une seule fois d'autoriser l'installation depuis ton navigateur : accepte. Ensuite l'appli se met à jour depuis ce PC.", "SubText", 12.5));
                var cp = Ui.Button("Link", "Copier le lien", () => { if (!still) { try { System.Windows.Clipboard.SetText(Mobile.ApkUrl); Toast("Lien copié"); } catch { } } });
                cp.HorizontalAlignment = HorizontalAlignment.Left; cp.Margin = new Thickness(0, 6, 0, 0);
                col.Children.Add(cp);
                inst.Children.Add(col);
                live.Children.Add(inst);
            };
            phoneRefresh = fill;
            fill();
            return Section("Téléphone Android", null, sp);
        }

        // ---------------------------------------------------------------- import

        UIElement ImportSection()
        {
            var sp = new StackPanel();
            if (importItems == null)
            {
                sp.Children.Add(Small("1. Dans ton navigateur, exporte tes mots de passe (fichier CSV) :", "SubText", 12.5));
                foreach (var b in Importer.Browsers)
                {
                    var r = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 4, 0, 0) };
                    var name = Ui.Text(b[0], 12.5, FontWeights.SemiBold, "Text", new Thickness(0)); name.Width = 120; name.VerticalAlignment = VerticalAlignment.Center;
                    r.Children.Add(name);
                    var addr = b[1];
                    var link = Ui.Button("Link", addr, () => { if (!still) { System.Windows.Clipboard.SetText(addr); Toast("Adresse copiée : colle-la dans la barre d'adresse de " + b[0].Split(' ')[0]); } });
                    link.ToolTip = "Copier l'adresse (les navigateurs refusent qu'on ouvre ces pages depuis un autre logiciel)";
                    r.Children.Add(link);
                    r.Children.Add(Ui.Text("  › " + b[2], 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0)));
                    sp.Children.Add(r);
                }
                sp.Children.Add(Small("2. Choisis le fichier ici : tu verras ce qui est nouveau avant d'importer. Marche aussi avec Bitwarden, LastPass, Dashlane…", "SubText", 12.5));
                var go = Btn("Primary", "\uE896", "Choisir le fichier CSV…", () =>
                {
                    var d = new OpenFileDialog { Title = "Mots de passe exportés", Filter = "Fichier CSV (*.csv)|*.csv|Tous les fichiers|*.*" };
                    if (d.ShowDialog(Window.GetWindow(this)) != true) return;
                    try
                    {
                        var items = Importer.Read(d.FileName);
                        vault.Sync();
                        Importer.Compare(items, vault.Entries);
                        importItems = items; importPath = d.FileName; wipeAfter = true;
                    }
                    catch (Exception ex) { Toast(ex.Message); }
                    scrollTo = "import"; Render();
                });
                go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 12, 0, 0);
                sp.Children.Add(go);
                return Section("Importer depuis un navigateur", null, sp);
            }

            int nNew = importItems.Count(i => i.State == "new"), nSame = importItems.Count(i => i.State == "same"), nChanged = importItems.Count(i => i.State == "changed");
            sp.Children.Add(Small(Path.GetFileName(importPath) + " : " + importItems.Count + " compte" + (importItems.Count > 1 ? "s" : "") + " · " + nNew + " nouveau" + (nNew > 1 ? "x" : "") + ", " + nSame + " déjà dans le coffre, " + nChanged + " avec un autre mot de passe.", "SubText", 12.5));
            var list = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            Button doIt = null;
            Action count = () =>
            {
                int a = importItems.Count(i => i.State == "changed" ? i.Choice == "both" : i.Checked), r = importItems.Count(i => i.State == "changed" && i.Choice == "replace");
                doIt.Content = Ui.IconLabel("\uE896", a + r == 0 ? "Rien de coché" : "Importer " + (a > 0 ? a + " compte" + (a > 1 ? "s" : "") : "") + (a > 0 && r > 0 ? " et " : "") + (r > 0 ? "remplacer " + r + " mot" + (r > 1 ? "s" : "") + " de passe" : ""));
                doIt.IsEnabled = a + r > 0;
            };
            foreach (var it in importItems.OrderBy(i => i.State == "new" ? 0 : i.State == "changed" ? 1 : 2))
            {
                var item = it;
                var g = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
                if (item.State == "changed")
                {
                    var ch = Chips("cf-imp-" + importItems.IndexOf(item), new[] { new[] { "skip", "Ne pas importer" }, new[] { "replace", "Remplacer" }, new[] { "both", "Garder les deux" } }, item.Choice, v => { item.Choice = v; count(); });
                    ch.Margin = new Thickness(8, 0, 0, 0); ch.VerticalAlignment = VerticalAlignment.Center;
                    DockPanel.SetDock(ch, Dock.Right); g.Children.Add(ch);
                    var pl = Pill("autre mot de passe", Amber); DockPanel.SetDock(pl, Dock.Right); g.Children.Add(pl);
                    var lb = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(42, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                    lb.Children.Add(Ui.Text(item.Site, 13, FontWeights.SemiBold, "Text", new Thickness(0)));
                    lb.Children.Add(Ui.Text("  " + (item.Username.Length > 0 ? item.Username : item.Email), 12.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)));
                    g.Children.Add(lb);
                    list.Children.Add(g);
                    continue;
                }
                var state = item.State == "new" ? Pill("nouveau", Green) : Pill("déjà là", Modules.C("#A3A3A3"));
                DockPanel.SetDock(state, Dock.Right); g.Children.Add(state);
                var cb = new CheckBox { IsChecked = item.Checked, VerticalAlignment = VerticalAlignment.Center };
                cb.SetResourceReference(FrameworkElement.StyleProperty, "RowCheck");
                var lbl = new StackPanel { Orientation = Orientation.Horizontal };
                lbl.Children.Add(Ui.Text(item.Site, 13, FontWeights.SemiBold, "Text", new Thickness(0)));
                lbl.Children.Add(Ui.Text("  " + (item.Username.Length > 0 ? item.Username : item.Email), 12.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)));
                cb.Content = lbl;
                cb.Checked += (s, e) => { item.Checked = true; count(); };
                cb.Unchecked += (s, e) => { item.Checked = false; count(); };
                g.Children.Add(cb);
                list.Children.Add(g);
            }
            sp.Children.Add(new ScrollViewer { Content = list, MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            var catChoices = new List<string[]> { new[] { "", "Sans catégorie" } };
            catChoices.AddRange(vault.Categories.Select(c => new[] { c, c }));
            sp.Children.Add(Small("Ranger les nouveaux comptes dans :", "SubText"));
            var cats = Chips("cf-imp-cat", catChoices.ToArray(), importCat, v => importCat = v); cats.Margin = new Thickness(0, 6, 0, 0);
            sp.Children.Add(cats);
            var wipe = Ui.Toggle("Effacer le fichier exporté après l'import (il contient tes mots de passe en clair)", wipeAfter, v => wipeAfter = v);
            wipe.Margin = new Thickness(0, 8, 0, 0);
            sp.Children.Add(wipe);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
            doIt = Btn("Primary", "\uE896", "Importer", () =>
            {
                if (still) return;
                try
                {
                    var adds = importItems.Where(i => i.State == "changed" ? i.Choice == "both" : i.Checked).Select(i => i.ToDict()).ToList();
                    var repl = importItems.Where(i => i.State == "changed" && i.Choice == "replace" && i.Twin != null).ToList();
                    var keys = Importer.KeysToAdd(importItems);
                    int n = vault.AddMany(adds, importCat);
                    foreach (var r in repl) { var pw = r.Password; vault.Update(r.Twin, x => x.Password = pw); }
                    // comptes déjà là : la clé 2FA du fichier est ajoutée si le coffre n'en a pas (jamais remplacée)
                    foreach (var k in keys) { var key = k.Totp; vault.Update(k.Twin, x => x.Totp = key); }
                    string wiped = "";
                    if (wipeAfter) { try { Importer.Wipe(importPath); wiped = ", fichier exporté effacé"; } catch (Exception ex) { wiped = ". Le fichier exporté n'a pas pu être effacé (" + ex.Message + ") : supprime-le toi-même"; } }
                    Toast(n + " compte" + (n > 1 ? "s" : "") + " importé" + (n > 1 ? "s" : "") + (repl.Count > 0 ? ", " + repl.Count + " mot" + (repl.Count > 1 ? "s" : "") + " de passe remplacé" + (repl.Count > 1 ? "s" : "") : "")
                        + (keys.Count > 0 ? ", " + keys.Count + " code" + (keys.Count > 1 ? "s" : "") + " 2FA ajouté" + (keys.Count > 1 ? "s" : "") : "") + wiped);
                    importItems = null; Analyze(); view = "list"; filter = "all";
                }
                catch (Exception ex) { Toast("Import impossible : " + ex.Message); }
                Render();
            });
            row.Children.Add(doIt);
            row.Children.Add(Btn("Ghost", null, "Annuler", () => { importItems = null; scrollTo = "import"; Render(); }));
            sp.Children.Add(row);
            count();
            return Section("Importer depuis un navigateur", null, sp);
        }

        // ---------------------------------------------------------------- sécurité

        UIElement SecuritySection()
        {
            var sp = new StackPanel();
            Action<CheckBox> m = c => c.Margin = new Thickness(0, 0, 0, 8);
            var t1 = Ui.Toggle("Verrouiller quand je verrouille le PC ou qu'il se met en veille", CoffreSettings.Bool("lock_on_session", true), v => { if (!still) CoffreSettings.Set("lock_on_session", v); }); m(t1); sp.Children.Add(t1);
            var t2 = Ui.Toggle("Rouvrir avec Windows Hello (code PIN, empreinte, visage)", CoffreSettings.Bool("hello", true), v => { if (!still) CoffreSettings.Set("hello", v); }); m(t2); sp.Children.Add(t2);
            if (!still && Hello.Availability() != "Available") sp.Children.Add(Small("Windows Hello n'est pas configuré sur ce PC (Paramètres › Comptes › Options de connexion) : le mot de passe maître sera demandé.", "FaintText"));
            sp.Children.Add(Small("Verrouiller après un moment sans toucher au PC :", "SubText", 12.5));
            var idle = Chips("cf-idle", new[] { new[] { "5", "5 min" }, new[] { "15", "15 min" }, new[] { "30", "30 min" }, new[] { "60", "1 h" }, new[] { "0", "Jamais" } }, CoffreSettings.Int("md_idle_minutes", 15).ToString(), v => { if (!still) CoffreSettings.Set("md_idle_minutes", int.Parse(v)); });
            idle.Margin = new Thickness(0, 6, 0, 8);
            sp.Children.Add(idle);
            var t3 = Ui.Toggle("Chercher mes mots de passe dans les fuites connues (Have I Been Pwned)", CoffreSettings.Bool("hibp", true), v => { if (!still) CoffreSettings.Set("hibp", v); if (v && !still) CheckPwned(true); }); m(t3); sp.Children.Add(t3);
            sp.Children.Add(Small("Seuls les 5 premiers caractères d'une empreinte de chaque mot de passe partent sur Internet : ni le mot de passe, ni son empreinte complète. La comparaison se fait ici." + (pwned != null ? " Dernière vérification : " + (pwned.Count == 0 ? "aucun mot de passe trouvé dans une fuite." : pwned.Count + " trouvé" + (pwned.Count > 1 ? "s" : "") + " dans des fuites.") : ""), "FaintText"));
            var chk = Btn("Ghost", "\uE72C", "Vérifier maintenant", () => CheckPwned(true)); chk.HorizontalAlignment = HorizontalAlignment.Left; chk.Margin = new Thickness(0, 10, 0, 0);
            sp.Children.Add(chk);
            sp.Children.Add(Small("Le mot de passe maître est redemandé toutes les 12 h, même avec Windows Hello. Un mot de passe copié est effacé du presse-papiers au bout de " + SecureClip.Seconds + " s, et n'entre ni dans l'historique (Win+V) ni dans le presse-papiers cloud.", "FaintText"));
            return Section("Sécurité", null, sp);
        }

        void CheckPwned(bool manual)
        {
            if (still || !vault.Unlocked) return;
            pwnedChecked = true;
            if (manual) Toast("Vérification des fuites…");
            var list = vault.Entries.ToList();
            Task.Run(() => Health.Pwned(list)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (t.IsFaulted) { if (manual) Toast("Vérification impossible (Internet ?) : " + t.Exception.InnerException.Message); return; }
                pwned = t.Result;
                if (!vault.Unlocked) return;
                Analyze();
                if (manual) Toast(pwned.Count == 0 ? "Aucun de tes mots de passe n'apparaît dans une fuite connue" : pwned.Count + " mot" + (pwned.Count > 1 ? "s" : "") + " de passe trouvé" + (pwned.Count > 1 ? "s" : "") + " dans des fuites : change-les");
                if (openId == null) Render();
            })));
        }

        // ---------------------------------------------------------------- mot de passe maître et clé de secours

        UIElement MasterSection()
        {
            var sp = new StackPanel();
            var old = Pw(); var p1 = Pw(); var p2 = Pw();
            sp.Children.Add(Row("Actuel", old, 150));
            sp.Children.Add(Row("Nouveau", p1, 150));
            sp.Children.Add(Row("Encore une fois", p2, 150));
            var err = Colored("", Red); err.Visibility = Visibility.Collapsed; err.Margin = new Thickness(150, 0, 0, 6);
            sp.Children.Add(err);
            Button go = null;
            go = Btn("Primary", "\uE8D7", "Changer le mot de passe maître", () =>
            {
                if (still || busy) return;
                var why = PasswordProblem(p1.Password, p2.Password);
                if (why != null) { err.Text = why; err.Visibility = Visibility.Visible; return; }
                string o = old.Password, n = p1.Password;
                busy = true; go.IsEnabled = false; err.Text = "Changement…"; err.Visibility = Visibility.Visible;
                Task.Run(() => vault.ChangePassword(o, n)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    busy = false; go.IsEnabled = true;
                    if (t.IsFaulted) { err.Text = t.Exception.InnerException.Message; return; }
                    old.Password = p1.Password = p2.Password = ""; err.Visibility = Visibility.Collapsed;
                    Toast("Mot de passe maître changé (l'ancien CoffreFort et le téléphone le demanderont aussi)");
                })));
            });
            go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(150, 4, 0, 0);
            sp.Children.Add(go);

            sp.Children.Add(new Border { Height = 1, Margin = new Thickness(0, 18, 0, 14), Background = (Brush)FindResource("Line") });
            sp.Children.Add(Ui.Text("Clé de secours", 13.5, FontWeights.SemiBold, "Text", new Thickness(0)));
            sp.Children.Add(Small(vault.HasRecovery ? "Elle permet de rouvrir le coffre si tu oublies le mot de passe maître. Perdue ? Fais-en une nouvelle : l'ancienne ne marchera plus." : "Ce coffre n'a pas de clé de secours : crée-en une.", "SubText"));
            var confirm = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0) };
            var q = Colored("L'ancienne clé ne marchera plus. Continuer ?", Amber); q.VerticalAlignment = VerticalAlignment.Center; q.Margin = new Thickness(0, 0, 10, 0);
            confirm.Children.Add(q);
            confirm.Children.Add(Btn("Primary", null, "Oui, nouvelle clé", () =>
            {
                if (still || busy) return;
                busy = true;
                Task.Run(() => vault.RenewRecovery()).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    busy = false;
                    if (t.IsFaulted) { Toast(t.Exception.InnerException.Message); return; }
                    pendingRecovery = t.Result; recoveryTitle = "Ta nouvelle clé de secours"; Render();
                })));
            }));
            confirm.Children.Add(Btn("Ghost", null, "Non", () => confirm.Visibility = Visibility.Collapsed));
            var renew = Btn("Ghost", "\uE72C", vault.HasRecovery ? "Nouvelle clé de secours" : "Créer une clé de secours", () => confirm.Visibility = Visibility.Visible);
            renew.HorizontalAlignment = HorizontalAlignment.Left; renew.Margin = new Thickness(0, 10, 0, 0);
            sp.Children.Add(renew);
            sp.Children.Add(confirm);
            return Section("Mot de passe maître", null, sp);
        }

        // ---------------------------------------------------------------- générateur (toutes les options)

        UIElement GenSection()
        {
            var o = Gen.Options();
            var sp = new StackPanel();
            var preview = new TextBox { IsReadOnly = true };
            preview.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            preview.FontFamily = new FontFamily("Consolas"); preview.FontSize = 16; preview.Height = 42; preview.Margin = new Thickness(0, 0, 0, 4);
            var info = Small("");
            Action show = () =>
            {
                try { preview.Text = still ? DemoPassword(o) : Gen.Make(o); Color c; info.Text = Gen.Strength(Gen.Bits(o), out c) + " · " + (int)Gen.Bits(o) + " bits d'aléa"; info.Foreground = new SolidColorBrush(c); }
                catch (Exception ex) { preview.Text = ""; info.Text = ex.Message; info.Foreground = new SolidColorBrush(Red); }
            };
            Action<string, object> set = (k, v) => { o[k] = v; if (!still) Gen.SaveOptions(o); show(); };
            sp.Children.Add(preview); sp.Children.Add(info);
            var opts = new ContentControl { Margin = new Thickness(0, 12, 0, 0) };
            Action fill = null;
            fill = () =>
            {
                var p = new StackPanel();
                var mode = (string)o["mode"];
                if (mode == "chars")
                {
                    p.Children.Add(Row("Longueur", Stepper(Convert.ToInt32(o["length"]), 6, 64, v => set("length", v))));
                    var fam = new WrapPanel { Margin = new Thickness(0, 4, 0, 6) };
                    foreach (var f in new[] { new[] { "lower", "minuscules" }, new[] { "upper", "MAJUSCULES" }, new[] { "digits", "chiffres" }, new[] { "symbols", "symboles" } })
                    {
                        var k = f[0];
                        var t = Ui.Toggle(f[1], (bool)o[k], v => set(k, v)); t.Margin = new Thickness(0, 0, 16, 4);
                        fam.Children.Add(t);
                    }
                    p.Children.Add(Row("Avec", fam));
                    var symf = Field("Symboles permis", (string)o["symbol_set"]); symf.Width = 280; symf.HorizontalAlignment = HorizontalAlignment.Left; symf.FontFamily = new FontFamily("Consolas");
                    symf.TextChanged += (s, e) => set("symbol_set", symf.Text);
                    p.Children.Add(Row("Symboles permis", symf));
                    p.Children.Add(Row("Au moins", WithLabel(Stepper(Convert.ToInt32(o["min_digits"]), 0, 10, v => set("min_digits", v), " chiffres"), Stepper(Convert.ToInt32(o["min_symbols"]), 0, 10, v => set("min_symbols", v), " symboles"))));
                    var pos = new[] { new[] { "partout", "Mélangés" }, new[] { "debut", "Au début" }, new[] { "fin", "À la fin" }, new[] { "milieu", "Au milieu" }, new[] { "bords", "Début et fin" } };
                    p.Children.Add(Row("Chiffres", Chips("cf-dpos", pos, (string)o["digits_pos"], v => set("digits_pos", v))));
                    p.Children.Add(Row("Symboles", Chips("cf-spos", pos, (string)o["symbols_pos"], v => set("symbols_pos", v))));
                    var misc = new WrapPanel();
                    var a1 = Ui.Toggle("Éviter I l 1 O 0", (bool)o["avoid_ambiguous"], v => set("avoid_ambiguous", v)); a1.Margin = new Thickness(0, 0, 16, 4);
                    var a2 = Ui.Toggle("Commencer par une lettre", (bool)o["start_letter"], v => set("start_letter", v)); a2.Margin = new Thickness(0, 0, 16, 4);
                    misc.Children.Add(a1); misc.Children.Add(a2);
                    p.Children.Add(Row("", misc));
                }
                else if (mode == "words")
                {
                    p.Children.Add(Row("Mots", Stepper(Convert.ToInt32(o["words"]), 2, 12, v => set("words", v))));
                    p.Children.Add(Row("Séparateur", Chips("cf-sep", new[] { new[] { "-", "Tiret -" }, new[] { ".", "Point ." }, new[] { "_", "Souligné _" }, new[] { " ", "Espace" }, new[] { "", "Aucun" }, new[] { "chiffre", "Un chiffre" }, new[] { "symbole", "Un symbole" } }, (string)o["separator"], v => set("separator", v))));
                    p.Children.Add(Row("Majuscules", Chips("cf-case", new[] { new[] { "initiale", "Initiale" }, new[] { "min", "minuscules" }, new[] { "maj", "MAJUSCULES" }, new[] { "hasard", "Au hasard" }, new[] { "une", "Une seule" } }, (string)o["case"], v => set("case", v))));
                    p.Children.Add(Row("Ajouter", WithLabel(Stepper(Convert.ToInt32(o["word_digits"]), 0, 6, v => set("word_digits", v), " chiffres"), Stepper(Convert.ToInt32(o["word_symbols"]), 0, 6, v => set("word_symbols", v), " symboles"))));
                    var wpos = new[] { new[] { "fin", "À la fin" }, new[] { "debut", "Au début" }, new[] { "milieu", "Au milieu" }, new[] { "mots", "Entre les mots" }, new[] { "hasard", "N'importe où" } };
                    p.Children.Add(Row("Placés", Chips("cf-wpos", wpos, (string)o["word_digits_pos"], v => { o["word_symbols_pos"] = v; set("word_digits_pos", v); })));
                    p.Children.Add(Small(Words.All.Length + " mots français courants, sans accents (faciles à taper partout).", "FaintText"));
                }
                else p.Children.Add(Row("Chiffres", Stepper(Convert.ToInt32(o["pin_length"]), 4, 12, v => set("pin_length", v))));
                opts.Content = p;
            };
            var modes = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var m in new[] { new[] { "chars", "Caractères" }, new[] { "words", "Mots (phrase de passe)" }, new[] { "pin", "Code PIN" } })
            {
                var rb = new RadioButton { Content = m[1], GroupName = "cf-gmode", IsChecked = (string)o["mode"] == m[0] };
                rb.SetResourceReference(FrameworkElement.StyleProperty, "Seg");
                var val = m[0];
                rb.Checked += (s, ev) => { set("mode", val); fill(); };
                modes.Children.Add(rb);
            }
            sp.Children.Add(new Border { Height = 10 });
            sp.Children.Add(modes);
            sp.Children.Add(opts);
            var reset = Ui.Button("Link", "Remettre les réglages de départ", () => { o = Gen.Defaults(); if (!still) Gen.SaveOptions(o); scrollTo = "gen"; Render(); });
            reset.HorizontalAlignment = HorizontalAlignment.Left; reset.Margin = new Thickness(0, 6, 0, 0);
            sp.Children.Add(reset);
            fill(); show();
            return Section("Générateur de mots de passe", "Utilisé par « Générer » et par le bouton dé des fiches. Mêmes réglages que CoffreFort.", sp);
        }

        static StackPanel WithLabel(params UIElement[] els)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var e in els) { var f = e as FrameworkElement; if (f != null) f.Margin = new Thickness(0, 2, 18, 6); sp.Children.Add(e); }
            return sp;
        }

        // ---------------------------------------------------------------- catégories

        UIElement CategorySection()
        {
            var sp = new StackPanel();
            foreach (var cat in vault.Categories.ToList())
            {
                var c = cat;
                int n = vault.Entries.Count(e => e.Category == c);
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                var del = IconBtn("\uE74D", "Supprimer la catégorie (les comptes restent, sans catégorie)", () => RenameCategory(c, null));
                DockPanel.SetDock(del, Dock.Right); row.Children.Add(del);
                var cnt = Ui.Text(n + " compte" + (n > 1 ? "s" : ""), 12, FontWeights.Normal, "FaintText", new Thickness(10, 0, 6, 0)); cnt.VerticalAlignment = VerticalAlignment.Center; cnt.Width = 80;
                DockPanel.SetDock(cnt, Dock.Right); row.Children.Add(cnt);
                var f = Field("Nom", c); f.Margin = new Thickness(0);
                Action apply = () => { var nn = f.Text.Trim(); if (nn.Length > 0 && nn != c) RenameCategory(c, nn); };
                f.LostKeyboardFocus += (s, e) => apply();
                f.KeyDown += (s, e) => { if (e.Key == Key.Enter) apply(); };
                row.Children.Add(f);
                sp.Children.Add(row);
            }
            var addRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            var nf = Field("Nouvelle catégorie", ""); nf.Margin = new Thickness(0);
            Action addCat = () =>
            {
                var nn = nf.Text.Trim();
                if (nn.Length == 0 || still) return;
                if (vault.Categories.Contains(nn)) { Toast("Elle existe déjà"); return; }
                try { vault.Categories.Add(nn); vault.Save(); } catch (Exception ex) { Toast(ex.Message); }
                scrollTo = "cats"; Render();
            };
            nf.KeyDown += (s, e) => { if (e.Key == Key.Enter) addCat(); };
            var ab = Btn("Ghost", "\uE710", "Ajouter", addCat); ab.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(ab, Dock.Right); addRow.Children.Add(ab);
            addRow.Children.Add(nf);
            sp.Children.Add(addRow);
            return Section("Catégories", null, sp);
        }

        void RenameCategory(string old, string nw)
        {
            if (still) return;
            try
            {
                vault.Sync();
                int i = vault.Categories.IndexOf(old);
                if (nw == null) vault.Categories.Remove(old);
                else if (vault.Categories.Contains(nw)) { Toast("« " + nw + " » existe déjà"); return; }
                else if (i >= 0) vault.Categories[i] = nw;
                double now = VaultFile.Now();
                foreach (var e in vault.Entries.Where(x => x.Category == old)) { e.Category = nw ?? ""; e.D["modified"] = now; }
                if (filter == "cat:" + old) filter = nw == null ? "all" : "cat:" + nw;
                vault.Save();
            }
            catch (Exception ex) { Toast(ex.Message); }
            scrollTo = "cats"; Render();
        }

        // =============================================================== rendus de vérification (hors écran, coffre de démonstration)

        static string DemoPassword(Dictionary<string, object> o)
        {
            var m = (string)o["mode"];
            return m == "words" ? "Ronce-Chaton-Falaise-Hibou-Velours42!" : m == "pin" ? "482915" : "q7!Vz#L2m@Kp9sXe$R4w";
        }

        void DemoSetup()
        {
            var dir = Path.Combine(Path.GetTempPath(), "md-coffre-demo");
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            VaultFile.DataDir = dir;
            VaultFile.KdfTime = 1; VaultFile.KdfMemory = 256; VaultFile.KdfLanes = 1;
            CoffreSettings.Reload();
            vault = new VaultFile(VaultFile.DefaultPath);
            CoffreCore.Vault = vault; CoffreCore.Still = true;
            vault.Create("demo-demo-demo");
            double day = 86400, now = VaultFile.Now();
            var data = new[]
            {
                new object[] { "Steam", "redriot", "Kx9!vT2#pL7qZ@4m", "store.steampowered.com", "Jeux", true, 30 },
                new object[] { "Discord", "redriot", "Soleil2023!", "discord.com", "Réseaux sociaux", true, 200 },
                new object[] { "Amazon", "moi@exemple.fr", "Soleil2024?", "amazon.fr", "Achats", false, 90 },
                new object[] { "Ma Banque", "12345678", "W8$nB3!zQ6^rT1&y", "mabanque.fr", "Banque", false, 500 },
                new object[] { "Gmail", "moi@exemple.fr", "Hq4#Lm8!Zx2@Vc6%", "mail.google.com", "Mails", false, 60 },
                new object[] { "Netflix", "moi@exemple.fr", "azerty123", "netflix.com", "", false, 20 },
                new object[] { "Epic Games", "redriot", "Pz7&Tq1!Mv5#Rb9@", "epicgames.com", "Jeux", false, 15 },
                new object[] { "Battle.net", "redriot#2244", "Fj2!Kd8#Ls4@Wq6$", "battle.net", "Jeux", false, 40 },
                new object[] { "Free (box)", "0123456789", "Yb6^Nc3!Xe9&Gm1#", "subscribe.free.fr", "", false, 700 },
            };
            foreach (var d in data)
            {
                var e = new Entry(new Dictionary<string, object> { { "id", Guid.NewGuid().ToString("N") }, { "site", d[0] }, { "username", ((string)d[1]).Contains("@") ? "" : d[1] }, { "email", ((string)d[1]).Contains("@") ? d[1] : "" },
                    { "password", d[2] }, { "url", d[3] }, { "notes", "" }, { "apps", new object[0] }, { "category", d[4] }, { "favorite", d[5] }, { "created", now - (int)d[6] * day }, { "modified", now - (int)d[6] * day } });
                vault.Entries.Add(e);
            }
            foreach (var n in new[] { "Discord", "Gmail", "Epic Games" }) vault.Entries.First(e => e.Site == n).Totp = "JBSWY3DPEHPK3PXP" + n.Substring(0, 1).ToUpperInvariant();
            vault.Save();
            CoffreSettings.Set("backup_dir", Path.Combine(dir, "MEGA", CloudBackup.FolderName));
            CoffreSettings.Set("last_backup", now - 3600);
            pwned = new Dictionary<string, int> { { vault.Entries.First(e => e.Site == "Netflix").Id, 412870 } };
            Analyze();
        }

        public void Demo(int i)
        {
            if (!still) return;
            view = "list"; openId = null; showGen = false; importItems = null; pendingRecovery = null; recoveryMode = false; demoHello = false; CoffreCore.Pair = null; demoPhones = true;
            if (vault.FilePath != VaultFile.DefaultPath) vault = CoffreCore.Vault;
            if (!vault.Unlocked) vault.Unlock("demo-demo-demo");
            switch (i)
            {
                case 1: vault.Lock(); demoHello = true; break;
                case 2: vault = new VaultFile(Path.Combine(VaultFile.DataDir, "aucun", "coffre.vault")); break;
                case 3: view = "settings"; break;
                case 4: openId = vault.Entries.First(e => e.Site == "Discord").Id; break;
                case 5: showGen = true; break;
                case 6:
                    view = "settings"; importPath = @"C:\Users\moi\Downloads\Chrome Passwords.csv"; scrollTo = "import";
                    importItems = new List<ImportItem>
                    {
                        new ImportItem { Site = "twitch.tv", Username = "redriot", Password = "a", State = "new", Checked = true },
                        new ImportItem { Site = "reddit.com", Username = "redriot_fr", Password = "b", State = "new", Checked = true },
                        new ImportItem { Site = "Discord", Username = "redriot", Password = "c", State = "changed", Checked = false, Choice = "replace" },
                        new ImportItem { Site = "steampowered.com", Username = "redriot", Password = "d", State = "same", Checked = false },
                    };
                    break;
                case 7: pendingRecovery = "B6RQS-HTZKK-EZT9N-BQX79-JSNG8-QC3WN"; recoveryTitle = "Ton coffre est prêt. Note ta clé de secours"; break;
                case 8: filter = "issues"; break;
                case 9: CoffreCore.Pair = new PairRequest { Name = "Brave", Code = "482 913", At = DateTime.Now, Answer = ok => { } }; break;
                case 10: view = "settings"; scrollTo = "browser"; break;
                case 11: view = "settings"; scrollTo = "browser"; demoExt = "coffrefort"; break;
                case 12: view = "settings"; scrollTo = "phone"; break;
                case 13: view = "settings"; scrollTo = "phone"; demoPhones = false; break;
                case 14: CoffreCore.Pair = new PairRequest { Name = "A53 de Red", Address = "192.168.1.34", Phone = true, Code = "105 772", At = DateTime.Now, Answer = ok => { } }; break;
            }
            Render();
            ShowPair();
        }
    }
}
