using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Ellipse = System.Windows.Shapes.Ellipse;

namespace MyDashboard.MasqueApp
{
    /// <summary>Le module Masque dans MyDashboard (enveloppe la page).</summary>
    public class MasqueModule : Module
    {
        MasquePage page;
        public override string Id { get { return "masque"; } }
        public override string Title { get { return "Masque"; } }
        public override string Blurb { get { return "Identités jetables : faux profil, vraie boîte mail temporaire et alias."; } }
        public override string Glyph { get { return ""; } }
        public override Color[] Colors { get { return new[] { Modules.C("#A21CAF"), Modules.C("#D946EF"), Modules.C("#E879F9") }; } }
        public override bool HiddenByDefault { get { return true; } }
        public override HomeStatus GetHomeStatus()
        {
            if (!Shell.Current.Still) MasqueInfo.MigrateFromStandalone();
            int n = Store.LoadIdentities().Count;
            return n == 0 ? new HomeStatus("Aucune identité enregistrée", HomeStatus.Tone.Neutral)
                          : new HomeStatus(n + " identité" + (n > 1 ? "s" : "") + " enregistrée" + (n > 1 ? "s" : ""), HomeStatus.Tone.Good);
        }
        protected override FrameworkElement Build()
        {
            if (!Shell.Current.Still) MasqueInfo.MigrateFromStandalone();
            page = new MasquePage(Shell.Current.Still);
            return page.Root;
        }
        public override void OnShown() { page.Start(); page.SetPolling(true); }
        public override void OnHidden() { page.SetPolling(false); }
        public override void OnDisabled() { page.Stop(); }
    }

    public class MasquePage
    {
        public FrameworkElement Root { get { return root; } }
        Dispatcher Dispatcher { get { return root.Dispatcher; } }
        static readonly DependencyProperty OpacityProperty = UIElement.OpacityProperty;
        bool started;

        /// <summary>Première visite : prépare une identité (et sa boîte mail).</summary>
        public void Start()
        {
            if (!pollTimer.IsEnabled && started) pollTimer.Start();
            if (started) return;
            started = true;
            if (Store.LoadProblem != null) { MyDashboard.Shell.Current.Toast(Store.LoadProblem, ""); Store.LoadProblem = null; }
            NewIdentity();
        }

        /// <summary>Page affichée : relève toutes les 10 s ; cachée : toutes les minutes (le code d'un mail arrive quand même).</summary>
        public void SetPolling(bool visible)
        {
            pollTimer.Interval = TimeSpan.FromSeconds(visible ? 10 : 60);
            if (visible && started && !pollTimer.IsEnabled) { pollTimer.Start(); Poll(); }
        }

        /// <summary>Page désactivée dans Réglages : plus aucune requête.</summary>
        public void Stop()
        {
            pollTimer.Stop();
        }

        static readonly string[][] FieldDefs = {
            new[] { "pseudo", "Pseudo" }, new[] { "prenom", "Prénom" }, new[] { "nom", "Nom" }, new[] { "naissance", "Naissance" },
            new[] { "adresse", "Adresse" }, new[] { "cp", "Code postal" }, new[] { "ville", "Ville" },
            new[] { "email", "E-mail" }, new[] { "mdp", "Mot de passe" } };

        readonly FrameworkElement root;
        readonly Settings st;
        readonly List<Identity> ids;
        readonly bool demo;
        readonly Dictionary<string, TextBox> boxes = new Dictionary<string, TextBox>();
        bool loading;

        Identity cur;
        string token;          // jeton mail.tm de la boîte courante
        int gen;               // change à chaque identité / boîte : invalide les réponses en retard
        bool creating, polling;
        string mailError;
        List<MailMsg> msgs = new List<MailMsg>();
        readonly Dictionary<string, MailMsg> cache = new Dictionary<string, MailMsg>();
        string selId;

        readonly DispatcherTimer pollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        readonly DispatcherTimer saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };

        T F<T>(string name) where T : class { return (T)root.FindName(name); }
        static Brush B(string hex) { return (Brush)new BrushConverter().ConvertFromString(hex); }

        public MasquePage(bool demo)
        {
            this.demo = demo;
            root = (FrameworkElement)MyDashboard.Program.LoadXaml("MasqueView.xaml");

            st = demo ? new Settings() : Store.LoadSettings();
            ids = demo ? DemoIds() : Store.LoadIdentities();

            BuildFields();
            Wire();

            pollTimer.Tick += (s, e) => Poll();
            pollTimer.Start();
            saveTimer.Tick += (s, e) => { saveTimer.Stop(); if (IsSaved()) SaveCurrent(false); };
            var minute = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            minute.Tick += (s, e) => { RefreshHist(); RenderMsgs(); };
            minute.Start();
        }

        // =============================================================== construction / câblage

        void BuildFields()
        {
            var panel = F<StackPanel>("Fields");
            foreach (var def in FieldDefs)
            {
                var key = def[0];
                var g = new Grid { Margin = new Thickness(0, 0, 0, 7) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var lbl = new TextBlock { Text = def[1], FontSize = 12.5, Foreground = (Brush)FindRes("SubText"), VerticalAlignment = VerticalAlignment.Center };
                g.Children.Add(lbl);

                var tb = new TextBox { Style = (Style)FindRes("Field"), Height = 36 };
                if (key == "mdp" || key == "email") tb.FontFamily = new FontFamily("Consolas");
                if (key == "email") { tb.IsReadOnly = true; tb.Tag = "Création de la boîte…"; }
                Grid.SetColumn(tb, 1);
                g.Children.Add(tb);
                boxes[key] = tb;
                tb.TextChanged += (s, e) => FieldEdited(key);

                var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 0) };
                var reroll = new Button { Style = (Style)FindRes("IconBtn"), Content = "", ToolTip = key == "email" ? "Nouvelle adresse" : "Tirer au sort" };
                reroll.Click += (s, e) => Reroll(key);
                var copy = new Button { Style = (Style)FindRes("IconBtn"), Content = "", ToolTip = "Copier" };
                copy.Click += (s, e) => CopyField(key, def[1]);
                btns.Children.Add(reroll);
                btns.Children.Add(copy);
                Grid.SetColumn(btns, 2);
                g.Children.Add(btns);
                panel.Children.Add(g);
            }
        }

        object FindRes(string k) { return root.TryFindResource(k) ?? Application.Current.TryFindResource(k); }

        void Wire()
        {
            F<Button>("BtnNew").Click += (s, e) => NewIdentity();
            F<Button>("BtnSave").Click += (s, e) => { SaveCurrent(true); };
            F<Button>("BtnCopyAll").Click += (s, e) => CopyAll();
            F<Button>("BtnRefresh").Click += (s, e) => Poll();
            F<Button>("BtnCode").Click += (s, e) => { var m = Sel(); if (m != null && m.Code != null) Copy(m.Code, "Code " + m.Code + " copié"); };
            F<Button>("BtnLink").Click += (s, e) => { var m = Sel(); if (m != null && m.Link != null) OpenUrl(m.Link); };
            F<Button>("BtnCopyLink").Click += (s, e) => { var m = Sel(); if (m != null && m.Link != null) Copy(m.Link, "Lien copié"); };
            F<TextBox>("SiteBox").TextChanged += (s, e) => FieldEdited("site");
            F<TextBox>("HistFilter").TextChanged += (s, e) => RefreshHist();

            F<Button>("BtnAliasToggle").Click += (s, e) =>
            {
                var p = F<Border>("AliasPanel");
                p.Visibility = p.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            };
            F<TextBox>("AliasBase").Text = st.AliasBase ?? "";
            F<Button>("BtnUseAlias").Click += (s, e) => UseAlias();
            F<Button>("BtnBackToTm").Click += (s, e) => { cur.EmailMode = "tm"; StartMailbox(); };

            var lenBtn = st.PwLen <= 12 ? "Len12" : st.PwLen >= 24 ? "Len24" : "Len16";
            F<RadioButton>(lenBtn).IsChecked = true;
            F<CheckBox>("SymToggle").IsChecked = st.PwSymbols;
            foreach (var n in new[] { "Len12", "Len16", "Len24" })
            {
                var name = n;
                F<RadioButton>(n).Checked += (s, e) => { st.PwLen = int.Parse(name.Substring(3)); SaveSettings(); Reroll("mdp"); };
            }
            F<CheckBox>("SymToggle").Checked += (s, e) => { st.PwSymbols = true; SaveSettings(); Reroll("mdp"); };
            F<CheckBox>("SymToggle").Unchecked += (s, e) => { st.PwSymbols = false; SaveSettings(); Reroll("mdp"); };
        }

        void SaveSettings() { if (!demo) Store.Save(st); }

        // =============================================================== identité

        void NewIdentity()
        {
            cur = Gen.NewIdentity(st.PwLen, st.PwSymbols);
            F<TextBox>("SiteBox").Text = "";
            ShowIdentity();
            StartMailbox();
        }

        void LoadIdentity(Identity saved)
        {
            if (cur != null && cur.Id == saved.Id) return;
            cur = saved.Clone();
            ShowIdentity();
            if (cur.EmailMode == "alias") { UpdateInboxView(); return; }
            if (!Mail.HasBox(cur))
            {
                // identité enregistrée sans boîte réutilisable : on ne remplace pas son adresse en douce
                if (!string.IsNullOrEmpty(cur.Email)) { token = null; creating = false; mailError = "Cette boîte n'est plus accessible ici. Clique sur la flèche du champ E-mail pour en créer une nouvelle."; UpdateInboxView(); return; }
                StartMailbox(); return;
            }
            Login();
        }

        void ShowIdentity()
        {
            loading = true;
            F<TextBox>("SiteBox").Text = cur.Site ?? "";
            foreach (var kv in boxes) kv.Value.Text = Get(kv.Key) ?? "";
            loading = false;
            gen++;
            token = null; creating = false; mailError = null; polling = false;
            msgs = new List<MailMsg>(); cache.Clear(); selId = null;
            RenderMsgs();
            UpdateInboxView();
            UpdateSaveState();
            RefreshHist();
        }

        string Get(string key)
        {
            switch (key)
            {
                case "pseudo": return cur.Pseudo;
                case "prenom": return cur.Prenom;
                case "nom": return cur.Nom;
                case "naissance": return cur.Naissance;
                case "adresse": return cur.Adresse;
                case "cp": return cur.CodePostal;
                case "ville": return cur.Ville;
                case "email": return cur.Email;
                case "mdp": return cur.Mdp;
            }
            return "";
        }

        void Set(string key, string v)
        {
            switch (key)
            {
                case "pseudo": cur.Pseudo = v; break;
                case "prenom": cur.Prenom = v; break;
                case "nom": cur.Nom = v; break;
                case "naissance": cur.Naissance = v; break;
                case "adresse": cur.Adresse = v; break;
                case "cp": cur.CodePostal = v; break;
                case "ville": cur.Ville = v; break;
                case "email": cur.Email = v; break;
                case "mdp": cur.Mdp = v; break;
            }
        }

        void Show(string key) { loading = true; boxes[key].Text = Get(key) ?? ""; loading = false; }

        void FieldEdited(string key)
        {
            if (loading || cur == null) return;
            if (key == "site") cur.Site = F<TextBox>("SiteBox").Text.Trim();
            else if (key != "email") Set(key, boxes[key].Text);
            if (IsSaved()) { saveTimer.Stop(); saveTimer.Start(); }
        }

        void Reroll(string key)
        {
            if (cur == null) return;
            switch (key)
            {
                case "pseudo": cur.Pseudo = Gen.Pseudo(cur); Show("pseudo"); break;
                case "prenom": Gen.RerollFirst(cur); Show("prenom"); break;
                case "nom": Gen.RerollLast(cur); Show("nom"); break;
                case "naissance": cur.Naissance = Gen.Birth(); Show("naissance"); break;
                case "adresse": case "cp": case "ville": Gen.RerollAddress(cur); Show("adresse"); Show("cp"); Show("ville"); break;
                case "mdp": cur.Mdp = Gen.Password(st.PwLen, st.PwSymbols); Show("mdp"); break;
                case "email":
                    if (cur.EmailMode == "alias") UseAlias();
                    else
                    {
                        bool savedAddr = IsSaved() && !string.IsNullOrEmpty(cur.Email);
                        if ((msgs.Count > 0 || savedAddr) && MessageBox.Show(Shell.Current,
                                savedAddr ? "Remplacer l'adresse enregistrée " + cur.Email + " par une nouvelle ?\n\nSi tu t'en sers comme identifiant sur un site, note-la avant : elle ne sera plus gardée ici."
                                          : "Créer une nouvelle adresse ? Les mails reçus sur l'actuelle ne seront plus affichés ici.",
                                "Masque", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                        StartMailbox();
                    }
                    return;
            }
            if (IsSaved()) SaveCurrent(false);
        }

        bool IsSaved() { return cur != null && ids.Any(x => x.Id == cur.Id); }

        void SaveCurrent(bool explicitClick)
        {
            if (cur == null) return;
            cur.Site = F<TextBox>("SiteBox").Text.Trim();
            int i = ids.FindIndex(x => x.Id == cur.Id);
            if (i >= 0) ids[i] = cur.Clone(); else ids.Insert(0, cur.Clone());
            bool written = demo || Store.Save(ids);
            UpdateSaveState();
            RefreshHist();
            if (explicitClick) ToastMsg(written ? "Identité enregistrée" : "L'identité n'a pas pu être enregistrée sur le disque");
        }

        void UpdateSaveState()
        {
            bool saved = IsSaved();
            F<TextBlock>("SaveText").Text = saved ? "Enregistrée" : "Enregistrer";
            F<TextBlock>("SaveGlyph").Text = saved ? "" : "";
        }

        // =============================================================== boîte mail

        // mail.tm n'autorise qu'une création de boîte par minute et par connexion :
        // on attend le temps qu'il faut, avec un compte à rebours, puis on crée tout seul.
        // Une tentative refusée relance le délai : on n'essaie mail.tm qu'une fois par 65 s.
        static DateTime lastTmTry = DateTime.MinValue;
        int waitLeft;
        DispatcherTimer waitTimer;

        void StartMailbox()
        {
            var g = ++gen;
            token = null; creating = true; mailError = null;
            msgs = new List<MailMsg>(); cache.Clear(); selId = null;
            cur.EmailMode = "tm"; cur.Email = ""; cur.MailPw = null; cur.MailId = null;
            Show("email");
            RenderMsgs();
            CreateNow(g);
        }

        void WaitThenCreate(int g, int seconds)
        {
            if (waitTimer != null) waitTimer.Stop();
            waitLeft = seconds;
            UpdateInboxView();
            waitTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            var t = waitTimer;
            t.Tick += (s, e) =>
            {
                if (g != gen) { t.Stop(); waitLeft = 0; return; }
                waitLeft--;
                if (waitLeft <= 0) { t.Stop(); waitLeft = 0; CreateNow(g); }
                else UpdateInboxView();
            };
            t.Start();
        }

        void CreateNow(int g)
        {
            if (g != gen) return;
            if (demo)
            {
                // rendu hors écran : aucune vraie boîte créée, adresse et mails factices
                creating = false; waitLeft = 0;
                cur.EmailMode = "tm"; cur.Email = Gen.MailLocal(cur) + "@fldubai.com";
                Show("email");
                DemoMail();
                return;
            }
            creating = true; waitLeft = 0;
            UpdateInboxView();
            var id = cur;
            bool tmLimited = false;
            // mail.tm d'abord ; s'il refuse (limite d'une boîte par minute) ou ne répond pas, Guerrilla Mail prend le relais
            Task.Run(() =>
            {
                if ((DateTime.Now - lastTmTry).TotalSeconds > 65)
                {
                    lastTmTry = DateTime.Now;
                    try { return Tuple.Create(MailTm.Create(() => Gen.MailLocal(id)), "tm"); }
                    catch (MailTm.ApiError e) { if (e.Status == 429) tmLimited = true; }
                }
                else tmLimited = true;
                return Tuple.Create(Guerrilla.Open(Gen.MailLocal(id)), "gm");
            }).ContinueWith(t =>
            {
                if (g != gen) return;
                if (t.IsFaulted)
                {
                    if (tmLimited) { WaitThenCreate(g, 70); return; }   // les deux refusent : on retente après la minute
                    creating = false; mailError = Err(t.Exception); UpdateInboxView(); return;
                }
                creating = false;
                var mb = t.Result.Item1;
                cur.EmailMode = t.Result.Item2;
                cur.Email = mb.Address; cur.MailPw = mb.Password; cur.MailId = mb.AccountId;
                token = mb.Token;
                Show("email");
                if (IsSaved()) SaveCurrent(false);
                UpdateInboxView();
                if (demo) DemoMail();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void Login()
        {
            var g = ++gen;
            creating = false; mailError = null; token = null;
            UpdateInboxView();
            var snap = cur.Clone();
            Task.Run(() => Mail.Login(snap)).ContinueWith(t =>
            {
                if (g != gen) return;
                if (t.IsFaulted)
                {
                    var ae = t.Exception.InnerException as MailTm.ApiError;
                    if (ae != null && ae.Status == 429)
                    {
                        var retry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
                        retry.Tick += (s, e) => { retry.Stop(); if (g == gen) Login(); };
                        retry.Start();
                        return;
                    }
                    mailError = ae != null && ae.Status == 401 ? "Cette boîte n'existe plus (supprimée ou expirée)." : Err(t.Exception);
                    UpdateInboxView(); return;
                }
                token = t.Result;
                UpdateInboxView();
                Poll();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        static string Err(AggregateException e)
        {
            var x = e.InnerException ?? e;
            return x is MailTm.ApiError ? x.Message : "Service de boîte jetable injoignable (" + x.Message + ")";
        }

        int relogins;   // reconnexions d'affilée après un refus : évite de boucler

        async void Poll()
        {
            if (polling || token == null || demo) return;
            polling = true;
            var g = gen; var tok = token; var mode = cur.EmailMode;
            try
            {
                var list = await Task.Run(() => Mail.List(mode, tok));
                if (g != gen) return;
                mailError = null;
                var fresh = list.Where(m => !cache.ContainsKey(m.Id)).ToList();
                bool firstLoad = cache.Count == 0 && msgs.Count == 0;
                string prevNewest = msgs.Count > 0 ? msgs[0].Id : null;
                relogins = 0;
                foreach (var m in list) if (!cache.ContainsKey(m.Id)) cache[m.Id] = m;
                msgs = list.Select(m => cache[m.Id]).ToList();
                RenderMsgs();
                if (fresh.Count > 0)
                {
                    // on ne saute sur le nouveau mail que si on ne lisait rien, ou le précédent plus récent
                    if (selId == null || selId == prevNewest) Select(fresh[0]);
                    if (!firstLoad)
                    {
                        ToastMsg("Nouveau mail : " + Trim(fresh[0].Subject, 50));
                        FlashWindow();
                    }
                    if (!IsSaved() && !demo) SaveCurrent(false);   // un mail est arrivé : l'identité sert, on la garde
                }
                UpdateInboxView();
            }
            catch (MailTm.ApiError e)
            {
                if (g != gen) return;
                if (e.Status == 401 && Mail.HasBox(cur) && relogins++ < 1) { polling = false; Login(); return; }
                if (e.Status == 401) { mailError = "Le service refuse l'accès à cette boîte (expirée ?). Nouvel essai dans un moment."; relogins = 0; UpdateInboxView(); return; }
                if (e.Status == 429) return;   // trop de requêtes : on réessaiera au prochain tour, sans alarmer
                mailError = e.Message;
                UpdateInboxView();
            }
            catch (Exception e)
            {
                if (g != gen) return;
                mailError = "Service de boîte jetable injoignable (" + e.Message + ")";
                UpdateInboxView();
            }
            finally { polling = false; }
        }

        MailMsg Sel() { MailMsg m; return selId != null && cache.TryGetValue(selId, out m) ? m : null; }

        async void Select(MailMsg m)
        {
            selId = m.Id;
            RenderMsgs();
            ShowDetail(m);
            if (m.Full || token == null) return;
            var tok = token; var g = gen; var mode = cur.EmailMode;
            try
            {
                await Task.Run(() => Mail.Fill(mode, tok, m));
                if (g == gen && selId == m.Id) ShowDetail(m);
            }
            catch (Exception e)
            {
                if (g == gen && selId == m.Id) F<TextBox>("DetBody").Text = "Impossible de charger ce mail : " + e.Message;
            }
        }

        void ShowDetail(MailMsg m)
        {
            F<Grid>("MsgDetail").Visibility = Visibility.Visible;
            F<StackPanel>("InboxEmpty").Visibility = Visibility.Collapsed;
            F<TextBlock>("DetSubject").Text = string.IsNullOrEmpty(m.Subject) ? "(sans objet)" : m.Subject;
            F<TextBlock>("DetFrom").Text = "De : " + (string.IsNullOrEmpty(m.FromName) ? m.FromAddr : m.FromName + "  <" + m.FromAddr + ">") + "  ·  " + m.Date.ToString("dd/MM HH:mm");
            F<Button>("BtnCode").Visibility = m.Full && m.Code != null ? Visibility.Visible : Visibility.Collapsed;
            F<TextBlock>("CodeText").Text = m.Code ?? "";
            var hasLink = m.Full && m.Link != null;
            F<Button>("BtnLink").Visibility = hasLink ? Visibility.Visible : Visibility.Collapsed;
            F<Button>("BtnCopyLink").Visibility = hasLink ? Visibility.Visible : Visibility.Collapsed;
            F<TextBlock>("LinkText").Text = m.LinkIsConfirm ? "Ouvrir le lien de confirmation" : "Ouvrir le lien";
            F<Button>("BtnLink").Style = (Style)FindRes(m.Code == null && m.LinkIsConfirm ? "Primary" : "Ghost");
            F<Button>("BtnLink").ToolTip = m.Link;
            F<WrapPanel>("DetActions").Visibility = m.Full && (m.Code != null || m.Link != null) ? Visibility.Visible : Visibility.Collapsed;
            F<TextBox>("DetBody").Text = m.Full ? m.Text : (m.Intro + "\n\nChargement…");
            F<TextBox>("DetBody").ScrollToHome();
        }

        void RenderMsgs()
        {
            var list = F<StackPanel>("MsgList");
            list.Children.Clear();
            foreach (var m in msgs)
            {
                var msg = m;
                bool sel = m.Id == selId;
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.RowDefinitions.Add(new RowDefinition());
                g.RowDefinitions.Add(new RowDefinition());
                var from = new TextBlock { Text = string.IsNullOrEmpty(m.FromName) ? m.FromAddr : m.FromName, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindRes("Text"), TextTrimming = TextTrimming.CharacterEllipsis };
                var when = new TextBlock { Text = Fmt.Ago(m.Date), FontSize = 11.5, Foreground = (Brush)FindRes("FaintText"), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                var subj = new TextBlock { Text = string.IsNullOrEmpty(m.Subject) ? "(sans objet)" : m.Subject, FontSize = 12.5, Foreground = (Brush)FindRes("SubText"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) };
                Grid.SetColumn(when, 1);
                Grid.SetRow(subj, 1); Grid.SetColumnSpan(subj, 2);
                g.Children.Add(from); g.Children.Add(when); g.Children.Add(subj);
                list.Children.Add(Clickable(g, sel, () => Select(msg), new Thickness(12, 8, 12, 8)));
            }
            F<Border>("MsgListBox").Visibility = msgs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        Border Clickable(UIElement content, bool selected, Action onClick, Thickness pad)
        {
            var normal = selected ? B("#268B5CF6") : Brushes.Transparent;
            var b = new Border { Child = content, CornerRadius = new CornerRadius(10), Padding = pad, Margin = new Thickness(0, 1, 0, 1), Background = normal, Cursor = Cursors.Hand };
            if (selected) { b.BorderBrush = B("#558B5CF6"); b.BorderThickness = new Thickness(1); }
            b.MouseEnter += (s, e) => { if (!selected) b.Background = B("#0DFFFFFF"); };
            b.MouseLeave += (s, e) => b.Background = normal;
            b.MouseLeftButtonUp += (s, e) => { if (!(e.OriginalSource is FrameworkElement && IsInButton((FrameworkElement)e.OriginalSource))) onClick(); };
            return b;
        }

        static bool IsInButton(DependencyObject d)
        {
            while (d != null) { if (d is Button) return true; d = VisualTreeHelper.GetParent(d); }
            return false;
        }

        void UpdateInboxView()
        {
            var dot = F<Ellipse>("StatusDot");
            var status = F<TextBlock>("StatusText");
            bool alias = cur != null && cur.EmailMode == "alias";
            F<Button>("BtnBackToTm").Visibility = alias ? Visibility.Visible : Visibility.Collapsed;
            F<TextBlock>("AliasToggleText").Text = alias ? "Mode alias activé" : "Le site refuse cette adresse e-mail ?";
            F<Button>("BtnRefresh").Visibility = alias ? Visibility.Collapsed : Visibility.Visible;
            boxes["email"].Tag = creating ? "Création de la boîte…" : mailError != null && !alias ? "Échec : clique sur la flèche pour réessayer" : "";

            if (alias)
            {
                dot.Fill = B("#A78BFA"); status.Text = "Mode alias : les mails arrivent dans ta propre boîte";
                EmptyState("", "Les mails vont dans ta boîte perso", "Avec un alias, la confirmation arrive dans ta messagerie habituelle, à l'adresse " + cur.Email + ".");
                F<Border>("MsgListBox").Visibility = Visibility.Collapsed;
                return;
            }
            if (creating && waitLeft > 0)
            {
                dot.Fill = B("#FBBF24"); status.Text = "Nouvelle boîte dans " + waitLeft + " s";
                EmptyState("", "Création de la boîte dans " + waitLeft + " s",
                    "Les services de boîtes jetables limitent les nouvelles adresses. La boîte se crée toute seule à la fin du compte à rebours : tu peux déjà copier les autres champs.");
                return;
            }
            if (creating) { dot.Fill = B("#FBBF24"); status.Text = "Création de la boîte jetable…"; }
            else if (mailError != null) { dot.Fill = B("#F87171"); status.Text = mailError; }
            else if (token != null) { dot.Fill = B("#34D399"); status.Text = "Connectée (" + (cur.EmailMode == "gm" ? "Guerrilla Mail" : "mail.tm") + ") · vérification toutes les 10 s"; }
            else { dot.Fill = B("#FBBF24"); status.Text = "Connexion à la boîte…"; }

            if (msgs.Count > 0 && selId != null) return;   // le détail est affiché
            if (mailError != null && token == null)
                EmptyState("", "Boîte indisponible", mailError + "\n\nClique sur la flèche à côté du champ E-mail pour créer une nouvelle adresse.");
            else if (msgs.Count > 0)
                EmptyState("", msgs.Count + " mail" + (msgs.Count > 1 ? "s" : ""), "Clique sur un mail pour l'ouvrir.");
            else
                EmptyState("", "En attente de mails", "Inscris-toi sur le site avec l'adresse e-mail de gauche. Le mail de confirmation apparaîtra ici tout seul, avec le code ou le lien prêt à l'emploi.");
        }

        void EmptyState(string glyph, string title, string text)
        {
            F<Grid>("MsgDetail").Visibility = Visibility.Collapsed;
            F<StackPanel>("InboxEmpty").Visibility = Visibility.Visible;
            F<TextBlock>("EmptyGlyph").Text = glyph;
            F<TextBlock>("EmptyTitle").Text = title;
            F<TextBlock>("EmptyText").Text = text;
        }

        // =============================================================== alias perso

        void UseAlias()
        {
            var baseAddr = F<TextBox>("AliasBase").Text.Trim();
            int at = baseAddr.IndexOf('@');
            if (at < 1 || at == baseAddr.Length - 1 || baseAddr.IndexOf('.', at) < 0)
            {
                F<Border>("AliasPanel").Visibility = Visibility.Visible;
                F<TextBox>("AliasBase").Focus();
                ToastMsg("Entre d'abord ton adresse e-mail");
                return;
            }
            st.AliasBase = baseAddr; SaveSettings();
            var local = baseAddr.Substring(0, at);
            int plus = local.IndexOf('+'); if (plus >= 0) local = local.Substring(0, plus);
            var tag = Gen.SiteSlug(F<TextBox>("SiteBox").Text);
            if (tag.Length == 0) tag = Gen.Plain(cur.Pseudo).ToLowerInvariant();
            if (tag.Length == 0) tag = "site" + Gen.Next(1000);
            gen++;
            token = null; creating = false; mailError = null; msgs = new List<MailMsg>(); cache.Clear(); selId = null;
            cur.EmailMode = "alias"; cur.MailPw = null; cur.MailId = null;
            cur.Email = local + "+" + tag + baseAddr.Substring(at);
            Show("email");
            RenderMsgs(); UpdateInboxView();
            if (IsSaved()) SaveCurrent(false);
        }

        // =============================================================== mes identités

        void RefreshHist()
        {
            var list = F<StackPanel>("HistList");
            list.Children.Clear();
            var q = F<TextBox>("HistFilter").Text.Trim().ToLowerInvariant();
            var shown = ids.Where(x => q.Length == 0 || new[] { x.Site, x.Pseudo, x.Email, x.Prenom, x.Nom }.Any(v => (v ?? "").ToLowerInvariant().Contains(q))).ToList();
            F<TextBlock>("HistCount").Text = ids.Count == 0 ? "" : ids.Count.ToString();

            if (ids.Count == 0)
            {
                list.Children.Add(new TextBlock
                {
                    Text = "Aucune identité enregistrée pour l'instant.\n\nElles s'ajoutent ici dès que tu copies un champ, qu'un mail arrive, ou quand tu cliques sur Enregistrer.",
                    TextWrapping = TextWrapping.Wrap, FontSize = 12, LineHeight = 17, Foreground = (Brush)FindRes("FaintText"), Margin = new Thickness(4, 6, 4, 0)
                });
                return;
            }
            if (shown.Count == 0)
            {
                list.Children.Add(new TextBlock { Text = "Rien ne correspond.", FontSize = 12, Foreground = (Brush)FindRes("FaintText"), Margin = new Thickness(4, 6, 4, 0) });
                return;
            }

            foreach (var x in shown)
            {
                var item = x;
                bool sel = cur != null && cur.Id == x.Id;
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var title = string.IsNullOrEmpty(x.Site) ? "Sans nom de site" : x.Site;
                var avatar = new Grid { Width = 34, Height = 34, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 11, 0) };
                avatar.Children.Add(new Ellipse { Fill = (Brush)FindRes("AccentSoft") });
                avatar.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrEmpty(x.Site) ? "?" : x.Site.Trim().Substring(0, 1).ToUpperInvariant(),
                    FontWeight = FontWeights.Bold, FontSize = 14, Foreground = (Brush)FindRes("AccentLight"),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                });
                g.Children.Add(avatar);

                var texts = new StackPanel();
                texts.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = string.IsNullOrEmpty(x.Site) ? (Brush)FindRes("SubText") : (Brush)FindRes("Text") });
                texts.Children.Add(new TextBlock { Text = x.Email ?? "", FontSize = 11.5, Foreground = (Brush)FindRes("SubText"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) });
                texts.Children.Add(new TextBlock { Text = (x.Pseudo ?? "") + "  ·  " + Fmt.Ago(x.CreatedDate()), FontSize = 11, Foreground = (Brush)FindRes("FaintText"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) });
                Grid.SetColumn(texts, 1);
                g.Children.Add(texts);

                var del = new Button { Style = (Style)FindRes("IconBtn"), Content = "", Tag = "danger", ToolTip = "Supprimer", Width = 28, Height = 28, VerticalAlignment = VerticalAlignment.Top };
                del.Click += (s, e) => Delete(item);
                Grid.SetColumn(del, 2);
                g.Children.Add(del);

                list.Children.Add(Clickable(g, sel, () => LoadIdentity(item), new Thickness(10, 9, 6, 9)));
            }
        }

        void Delete(Identity x)
        {
            var name = string.IsNullOrEmpty(x.Site) ? x.Pseudo : x.Site;
            var extra = Mail.HasBox(x)
                ? "\n\nLa boîte jetable " + x.Email + " sera supprimée aussi : tu ne pourras plus y recevoir de mails (ni réinitialiser le mot de passe du site)."
                : "";
            if (MessageBox.Show(Shell.Current, "Supprimer l'identité « " + name + " » ?" + extra, "Masque", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            ids.RemoveAll(i => i.Id == x.Id);
            if (!demo) Store.Save(ids);
            if (Mail.HasBox(x) && !demo)
            {
                var copy = x.Clone();
                Task.Run(() => { try { Mail.Delete(copy); } catch { } });
            }
            if (cur != null && cur.Id == x.Id) NewIdentity();
            else RefreshHist();
            ToastMsg("Identité supprimée");
        }

        // =============================================================== copier / ouvrir

        void CopyField(string key, string label)
        {
            var v = boxes[key].Text;
            if (string.IsNullOrEmpty(v)) return;
            bool wasSaved = IsSaved();
            bool ok = SetClip(v);
            if (!ok) { ToastMsg("Presse-papiers occupé, réessaie"); return; }
            if (!wasSaved && !string.IsNullOrEmpty(cur.Email)) SaveCurrent(false);
            ToastMsg(label + " copié" + (!wasSaved && IsSaved() ? " · identité enregistrée" : ""));
        }

        void CopyAll()
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(F<TextBox>("SiteBox").Text)) sb.AppendLine("Site : " + F<TextBox>("SiteBox").Text.Trim());
            foreach (var def in FieldDefs) sb.AppendLine(def[1] + " : " + boxes[def[0]].Text);
            bool wasSaved = IsSaved();
            if (!SetClip(sb.ToString().TrimEnd())) { ToastMsg("Presse-papiers occupé, réessaie"); return; }
            if (!wasSaved && !string.IsNullOrEmpty(cur.Email)) SaveCurrent(false);
            ToastMsg("Identité complète copiée");
        }

        void Copy(string text, string msg) { ToastMsg(SetClip(text) ? msg : "Presse-papiers occupé, réessaie"); }

        static bool SetClip(string t)
        {
            for (int i = 0; i < 6; i++)
            {
                try { Clipboard.SetText(t); return true; }
                catch { Thread.Sleep(60); }
            }
            return false;
        }

        void OpenUrl(string url)
        {
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u) || (u.Scheme != "http" && u.Scheme != "https")) { ToastMsg("Lien invalide"); return; }
            try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); }
            catch { Copy(u.AbsoluteUri, "Impossible d'ouvrir : lien copié"); }
        }

        // =============================================================== divers

        static string Trim(string s, int n) { s = s ?? ""; return s.Length <= n ? s : s.Substring(0, n - 1) + "…"; }

        static void ToastMsg(string text) { Shell.Current.Toast(text, null); }

        [StructLayout(LayoutKind.Sequential)]
        struct FLASHWINFO { public uint cbSize; public IntPtr hwnd; public uint dwFlags; public uint uCount; public uint dwTimeout; }
        [DllImport("user32.dll")] static extern bool FlashWindowEx(ref FLASHWINFO pwfi);

        void FlashWindow()
        {
            if (Shell.Current.IsActive) return;
            var f = new FLASHWINFO { hwnd = new WindowInteropHelper(Shell.Current).Handle, dwFlags = 3 | 12, uCount = 3 };
            f.cbSize = (uint)Marshal.SizeOf(f);
            FlashWindowEx(ref f);
        }

        void DemoMail()
        {
            var a = new MailMsg { Id = "d1", FromName = "Promo Incroyable", FromAddr = "no-reply@promo-incroyable.com", Subject = "Ton code de vérification : 482913",
                Date = DateTime.Now.AddMinutes(-1), Full = true, Code = "482913", Link = "https://promo-incroyable.com/verify?token=abc", LinkIsConfirm = true,
                Text = "Bonjour " + cur.Prenom + ",\n\nMerci pour ton inscription !\n\nTon code de vérification : 482913\n\nOu clique sur ce lien pour activer ton compte :\nhttps://promo-incroyable.com/verify?token=abc\n\nÀ bientôt,\nL'équipe Promo Incroyable" };
            var b = new MailMsg { Id = "d2", FromName = "Promo Incroyable", FromAddr = "news@promo-incroyable.com", Subject = "Bienvenue ! -50 % sur ta première commande",
                Date = DateTime.Now.AddMinutes(-3), Full = true, Text = "Bienvenue !" };
            cache["d1"] = a; cache["d2"] = b;
            msgs = new List<MailMsg> { a, b };
            Select(a);
            UpdateInboxView();
        }

        static List<Identity> DemoIds()
        {
            var l = new List<Identity>();
            var sites = new[] { "promo-incroyable.com", "forum-astuces.fr", "", "concours-gagnant.net" };
            for (int i = 0; i < sites.Length; i++)
            {
                var x = Gen.NewIdentity(16, true);
                x.Site = sites[i];
                x.Email = Gen.MailLocal(x) + "@fldubai.com";
                x.Created = DateTime.Now.AddHours(-(i * 30 + 2)).ToString("o");
                l.Add(x);
            }
            return l;
        }
    }
}
