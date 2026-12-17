using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.SystemeApp
{
    /// <summary>« Système » : programmateur d'extinction et journal des plantages.</summary>
    public class SystemeModule : Module
    {
        SystemePage page;
        public override string Id { get { return "systeme"; } }
        public override string Title { get { return "Système"; } }
        public override string Blurb { get { return "Éteindre le PC plus tard, et comprendre ses plantages et écrans bleus."; } }
        public override string Glyph { get { return "\uE7E8"; } }
        public override Color[] Colors { get { return SystemePage.Palette; } }
        protected override FrameworkElement Build() { page = new SystemePage(Shell.Current.Still); return page; }
        public override void OnShown() { page.Shown(); }
        public override void OnHidden() { if (page != null) page.Hidden(); }
        public SystemeModule()
        {
            if (Application.Current != null)
                Application.Current.Dispatcher.BeginInvoke(new Action(() => { if (Shell.Current != null && !Shell.Current.Still) GameMode.Init(); }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
        public override bool Busy { get { return Planner.Current != null; } }
        public override string BusyText { get { return "Une " + Planner.ActionName(Planner.Current != null ? Planner.Current.Action : PowerAction.Shutdown, false) + " est programmée : fermer MyDashboard l'annule."; } }
        public override void Cancel() { Planner.Disarm(); }
        public override HomeStatus GetHomeStatus()
        {
            var p = Planner.Current;
            if (p == null && GameMode.Active) return new HomeStatus("Mode jeu : " + GameMode.Closed.Count + " appli" + (GameMode.Closed.Count > 1 ? "s" : "") + " coupée" + (GameMode.Closed.Count > 1 ? "s" : ""), HomeStatus.Tone.Live);
            return p == null ? null : new HomeStatus(Planner.Describe(p, DateTime.Now), HomeStatus.Tone.Live);
        }
        /// <summary>Rendus : 0 extinction (formulaire), 1 extinction programmée, 2 plantages (vrais journaux), 3 plantages d'exemple, 4 compte à rebours, 5 programmes (réels), 6 mode jeu (exemple), 7 extinction « quand Steam a fini ».</summary>
        public override void SelectTab(int i) { var v = View; page.Demo(i); }
    }

    public partial class SystemePage : Grid
    {
        public static readonly Color[] Palette = { Modules.C("#BE123C"), Modules.C("#F43F5E"), Modules.C("#FB7185") };
        static readonly Color Green = Modules.C("#34D399"), Red = Modules.C("#F87171"), Amber = Modules.C("#FBBF24"), Grey = Modules.C("#9AA0B4");
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        readonly bool still;
        readonly StackPanel offView = new StackPanel(), crashView = new StackPanel(), taskView = new StackPanel(), gameView = new StackPanel();
        readonly RadioButton tabOff, tabCrash, tabTasks, tabGame;
        int tab;

        public SystemePage(bool still)
        {
            this.still = still;
            System.Windows.Documents.TextElement.SetFontFamily(this, (FontFamily)Application.Current.FindResource("Ui"));
            var outer = new DockPanel { Margin = new Thickness(28, 22, 18, 0) };
            Children.Add(outer);
            var head = new DockPanel { Margin = new Thickness(0, 0, 10, 14) };
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            tabOff = Seg("\uE7E8", "Extinction programmée", true); tabCrash = Seg("\uE7BA", "Plantages", false);
            tabTasks = Seg("", "Programmes", false); tabGame = Seg("", "Mode jeu", false);
            tabs.Children.Add(tabOff); tabs.Children.Add(tabTasks); tabs.Children.Add(tabGame); tabs.Children.Add(tabCrash);
            tabOff.Checked += (s, e) => SetTab(0); tabCrash.Checked += (s, e) => SetTab(1); tabTasks.Checked += (s, e) => SetTab(2); tabGame.Checked += (s, e) => SetTab(3);
            DockPanel.SetDock(tabs, Dock.Right); head.Children.Add(tabs);
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(Ui.GlyphTile("\uE7E8", 42, 20, 13, Palette));
            var tt = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            tt.Children.Add(Ui.Text("Système", 22, FontWeights.Bold, "Text", new Thickness(0)));
            tt.Children.Add(Ui.Text("Extinction programmée et plantages", 12, FontWeights.Normal, "FaintText", new Thickness(0, -2, 0, 0)));
            titleRow.Children.Add(tt);
            head.Children.Add(titleRow);
            DockPanel.SetDock(head, Dock.Top); outer.Children.Add(head);
            var host = new Grid();
            foreach (var v in new[] { offView, crashView, taskView, gameView }) { v.Margin = new Thickness(0, 0, 10, 18); host.Children.Add(v); }
            outer.Children.Add(new ScrollViewer { Content = host, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            timer.Tick += (s, e) => Tick();
            BuildOff();
            BuildCrash();
            BuildTasks();
            BuildGame();
            SetTab(0);
        }

        static RadioButton Seg(string glyph, string text, bool on)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = glyph, FontFamily = (FontFamily)Application.Current.FindResource("Glyph"), FontSize = 12, Margin = new Thickness(0, 1, 7, 0) });
            sp.Children.Add(new TextBlock { Text = text });
            var rb = new RadioButton { GroupName = "systeme-tab", Content = sp, IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
            rb.SetResourceReference(FrameworkElement.StyleProperty, "Seg");
            return rb;
        }

        void SetTab(int t)
        {
            tab = t;
            offView.Visibility = t == 0 ? Visibility.Visible : Visibility.Collapsed;
            crashView.Visibility = t == 1 ? Visibility.Visible : Visibility.Collapsed;
            taskView.Visibility = t == 2 ? Visibility.Visible : Visibility.Collapsed;
            gameView.Visibility = t == 3 ? Visibility.Visible : Visibility.Collapsed;
            var rb = t == 0 ? tabOff : t == 1 ? tabCrash : t == 2 ? tabTasks : tabGame;
            if (rb.IsChecked != true) rb.IsChecked = true;
            if (t == 1 && !crashLoaded && !still) LoadCrashes();
            if (t == 2) TasksShown(); else TasksHidden();
            if (t == 3) GameShown();
        }

        public void Shown() { if (tab == 1 && !crashLoaded && !still) LoadCrashes(); if (tab == 2) TasksShown(); if (tab == 3) GameShown(); }
        public void Hidden() { TasksHidden(); }

        // =============================================================== petits outils

        static Border Section(string title, string sub, UIElement body)
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text(title, 15, FontWeights.SemiBold, "Text", new Thickness(0)));
            if (sub != null) { var s = Ui.Text(sub, 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0)); s.TextWrapping = TextWrapping.Wrap; sp.Children.Add(s); }
            sp.Children.Add(new Border { Margin = new Thickness(0, 12, 0, 0), Child = body });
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

        static TextBox Field(string placeholder, string text, double width, Action<string> changed)
        {
            var t = new TextBox { Text = text, Tag = placeholder, Width = width, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 8, 6) };
            t.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            t.TextChanged += (s, e) => changed(t.Text);
            return t;
        }

        static TextBlock Small(string s, string key = "FaintText")
        {
            var t = Ui.Text(s, 12, FontWeights.Normal, key, new Thickness(0, 9, 8, 0)); t.TextWrapping = TextWrapping.Wrap; return t;
        }

        // =============================================================== EXTINCTION

        Plan draft = new Plan();
        int delayMin = 60;
        string atText = "23:30";
        StackPanel offForm, whenBox, activeBox;
        TextBlock formError;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        CountdownWindow countdown;

        void BuildOff()
        {
            activeBox = new StackPanel();
            offView.Children.Add(activeBox);
            offForm = new StackPanel();
            offView.Children.Add(offForm);
            BuildForm();
            RefreshActive();
        }

        void BuildForm()
        {
            offForm.Children.Clear();
            var actions = new List<string[]> { new[] { "Shutdown", "Éteindre" }, new[] { "Restart", "Redémarrer" }, new[] { "Sleep", "Mettre en veille" } };
            if (still || Planner.HibernateAvailable) actions.Add(new[] { "Hibernate", "Veille prolongée" });
            var a = new StackPanel();
            a.Children.Add(Chips("off-act", actions.ToArray(), draft.Action.ToString(), v => { draft.Action = (PowerAction)Enum.Parse(typeof(PowerAction), v); BuildForm(); }));
            if (draft.Action == PowerAction.Shutdown || draft.Action == PowerAction.Restart)
            {
                var f = Ui.Toggle("Forcer la fermeture des programmes", draft.Force, v => draft.Force = v); f.Margin = new Thickness(0, 6, 0, 0);
                a.Children.Add(f);
                a.Children.Add(Small("Sinon, un programme qui demande d'enregistrer un fichier peut bloquer l'arrêt (et le PC reste allumé). Forcer = ce qui n'est pas enregistré est perdu."));
            }
            else a.Children.Add(Small(draft.Action == PowerAction.Sleep ? "Le PC s'endort et se réveille en quelques secondes ; tes programmes restent ouverts." : "Tout est enregistré sur le disque et le PC s'éteint complètement ; au réveil, tout est comme avant."));
            offForm.Children.Add(Section("Que faire", null, a));

            var w = new StackPanel();
            w.Children.Add(Chips("off-trig", new[] { new[] { "Delay", "Dans un moment" }, new[] { "AtTime", "À une heure précise" }, new[] { "NetworkCalm", "Quand les téléchargements sont finis" }, new[] { "SteamDone", "Quand Steam a fini" }, new[] { "WorkDone", "Quand une compression est finie" }, new[] { "ProcessGone", "Quand un programme se ferme" }, new[] { "Idle", "Quand je ne touche plus au PC" } },
                draft.Trigger.ToString(), v => { draft.Trigger = (Trigger)Enum.Parse(typeof(Trigger), v); BuildWhen(); }));
            whenBox = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            w.Children.Add(whenBox);
            offForm.Children.Add(Section("Quand", null, w));
            BuildWhen();

            var go = new WrapPanel();
            var b = Ui.Button("Primary", Ui.IconLabel("\uE823", "Programmer"), Arm); b.Margin = new Thickness(0, 0, 12, 0); b.IsEnabled = !still;
            go.Children.Add(b);
            formError = Small(""); formError.Foreground = new SolidColorBrush(Red);
            go.Children.Add(formError);
            var gc = Ui.Card(go, new Thickness(20, 14, 20, 14));
            offForm.Children.Add(gc);
            var note = Ui.Text("MyDashboard doit rester ouvert jusque-là (réduit dans la zone de notification, ça suffit). Une minute avant, une petite fenêtre te laisse annuler.", 11.5, FontWeights.Normal, "FaintText", new Thickness(4, 10, 0, 0));
            note.TextWrapping = TextWrapping.Wrap;
            offForm.Children.Add(note);
        }

        TextBlock calmLive;
        WrapPanel progBox;

        void BuildWhen()
        {
            whenBox.Children.Clear();
            calmLive = null;
            switch (draft.Trigger)
            {
                case Trigger.Delay:
                    var d = new WrapPanel();
                    d.Children.Add(Chips("off-delay", new[] { new[] { "15", "15 min" }, new[] { "30", "30 min" }, new[] { "45", "45 min" }, new[] { "60", "1 h" }, new[] { "90", "1 h 30" }, new[] { "120", "2 h" }, new[] { "180", "3 h" } },
                        delayMin.ToString(), v => { delayMin = int.Parse(v); BuildWhen(); }));
                    var other = Field("autre (min)", "", 100, v => { int n; if (int.TryParse(v, out n) && n > 0 && n < 24 * 60) delayMin = n; });
                    d.Children.Add(other);
                    whenBox.Children.Add(d);
                    whenBox.Children.Add(Small("Soit vers " + DateTime.Now.AddMinutes(delayMin).ToString("HH:mm") + "."));
                    break;
                case Trigger.AtTime:
                    var t = new WrapPanel();
                    var hint = Small("");
                    Action upd = () => { int h, m; hint.Text = Planner.ParseTime(atText, out h, out m) ? "Le " + (Planner.NextAt(h, m, DateTime.Now).Date == DateTime.Today ? "aujourd'hui" : "demain") + " à " + h.ToString("00") + ":" + m.ToString("00") + "." : "Écris une heure, par exemple 23:30 ou 1h."; };
                    t.Children.Add(Field("23:30", atText, 100, v => { atText = v; upd(); }));
                    t.Children.Add(hint);
                    upd();
                    whenBox.Children.Add(t);
                    break;
                case Trigger.NetworkCalm:
                    whenBox.Children.Add(Small("Quand la connexion reçoit moins de", "SubText"));
                    whenBox.Children.Add(Chips("off-kbps", new[] { new[] { "50", "50 Ko/s" }, new[] { "150", "150 Ko/s" }, new[] { "500", "500 Ko/s" }, new[] { "2000", "2 Mo/s" } }, ((int)draft.CalmKBps).ToString(), v => draft.CalmKBps = double.Parse(v, CultureInfo.InvariantCulture)));
                    whenBox.Children.Add(Small("pendant", "SubText"));
                    whenBox.Children.Add(Chips("off-calm", new[] { new[] { "2", "2 min" }, new[] { "5", "5 min" }, new[] { "10", "10 min" }, new[] { "20", "20 min" } }, draft.CalmMinutes.ToString(), v => draft.CalmMinutes = int.Parse(v)));
                    calmLive = Small(""); whenBox.Children.Add(calmLive);
                    whenBox.Children.Add(Small("Pratique pour un jeu Steam qui se télécharge la nuit. Si rien ne télécharge, l'action a lieu au bout de ce temps."));
                    if (!timer.IsEnabled && !still) timer.Start();
                    break;
                case Trigger.SteamDone:
                    calmLive = Small(""); whenBox.Children.Add(calmLive);
                    whenBox.Children.Add(Small("MyDashboard lit dans Steam quels jeux se téléchargent ou se mettent à jour. Quand il n'y en a plus aucun pendant une minute, l'action a lieu. Plus fiable que de regarder le débit : une pause de Steam ne compte pas comme une fin."));
                    if (!timer.IsEnabled && !still) timer.Start();
                    break;
                case Trigger.WorkDone:
                    calmLive = Small(""); whenBox.Children.Add(calmLive);
                    whenBox.Children.Add(Small("Attend la fin de ce que MyDashboard est en train de faire : compression ou envoi dans Colis, vidéo réduite ou envoyée depuis Capture, conversion dans Fichiers."));
                    if (!timer.IsEnabled && !still) timer.Start();
                    break;
                case Trigger.Idle:
                    whenBox.Children.Add(Small("Sans clavier ni souris pendant", "SubText"));
                    whenBox.Children.Add(Chips("off-idle", new[] { new[] { "10", "10 min" }, new[] { "20", "20 min" }, new[] { "30", "30 min" }, new[] { "60", "1 h" }, new[] { "120", "2 h" } }, draft.IdleMinutes.ToString(), v => draft.IdleMinutes = int.Parse(v)));
                    whenBox.Children.Add(Small("Pour un PC qu'on oublie allumé. Une manette ou une vidéo plein écran ne comptent pas comme une action : évite-le si tu regardes un film."));
                    break;
                default:
                    var top = new DockPanel();
                    var rf = Ui.Button("Link", Ui.IconLabel("\uE72C", "Actualiser"), () => FillPrograms()); rf.IsEnabled = !still;
                    DockPanel.SetDock(rf, Dock.Right); top.Children.Add(rf);
                    top.Children.Add(Small("Programmes ouverts en ce moment :", "SubText"));
                    whenBox.Children.Add(top);
                    progBox = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                    whenBox.Children.Add(progBox);
                    FillPrograms();
                    whenBox.Children.Add(Small("Par exemple un installeur, un rendu vidéo, ou un jeu qu'on laisse tourner. L'action a lieu dès qu'il est fermé."));
                    break;
            }
        }

        void FillPrograms()
        {
            if (progBox == null) return;
            progBox.Children.Clear();
            var progs = still ? new List<string[]> { new[] { "steam", "Steam" }, new[] { "obs64", "OBS Studio" }, new[] { "HandBrake", "HandBrake" }, new[] { "Discord", "Discord" }, new[] { "chrome", "Google Chrome" } } : Planner.WindowedPrograms();
            if (progs.Count == 0) { progBox.Children.Add(Small("Aucun programme avec une fenêtre.")); return; }
            if (draft.ProcessName == null && still) { draft.ProcessName = "HandBrake"; draft.ProcessLabel = "HandBrake"; }
            progBox.Children.Add(Chips("off-prog", progs.Select(p => new[] { p[0], p[1] }).ToArray(), draft.ProcessName, v => { draft.ProcessName = v; draft.ProcessLabel = progs.First(p => p[0] == v)[1]; }));
        }

        void Arm()
        {
            if (still) return;
            var p = new Plan { Action = draft.Action, Trigger = draft.Trigger, Force = draft.Force, CalmKBps = draft.CalmKBps, CalmMinutes = draft.CalmMinutes, ProcessName = draft.ProcessName, ProcessLabel = draft.ProcessLabel, IdleMinutes = draft.IdleMinutes };
            var now = DateTime.Now;
            if (p.Trigger == Trigger.Delay) p.Due = now.AddMinutes(delayMin);
            else if (p.Trigger == Trigger.AtTime)
            {
                int h, m;
                if (!Planner.ParseTime(atText, out h, out m)) { formError.Text = "Heure pas comprise : écris par exemple 23:30."; return; }
                p.Due = Planner.NextAt(h, m, now);
            }
            else if (p.Trigger == Trigger.ProcessGone)
            {
                if (p.ProcessName == null) { formError.Text = "Choisis le programme à attendre."; return; }
                if (!Planner.Running(p.ProcessName)) { formError.Text = "« " + p.ProcessLabel + " » n'est plus ouvert."; return; }
            }
            else if (p.Trigger == Trigger.SteamDone && Planner.SteamDownloading().Count == 0) { formError.Text = "Steam ne télécharge rien en ce moment."; return; }
            else if (p.Trigger == Trigger.WorkDone && !Planner.WorkBusy()) { formError.Text = "MyDashboard ne compresse ni n'envoie rien en ce moment."; return; }
            formError.Text = "";
            Planner.Arm(p);
            Planner.DownloadKBps();
            timer.Start();
            RefreshActive();
            Shell.Current.Toast(Planner.Describe(p, now), "");
        }

        void Disarm()
        {
            Planner.Disarm();
            if (countdown != null) { countdown.Close(); countdown = null; }
            RefreshActive();
        }

        TextBlock activeTitle, activeLive;

        void RefreshActive()
        {
            activeBox.Children.Clear();
            var p = Planner.Current;
            offForm.Visibility = p == null ? Visibility.Visible : Visibility.Collapsed;
            if (p == null) return;
            var sp = new StackPanel();
            var h = new DockPanel();
            var cancel = Ui.Button("Ghost", Ui.IconLabel("\uE711", "Annuler"), Disarm); cancel.IsEnabled = !still; cancel.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(cancel, Dock.Right); h.Children.Add(cancel);
            var ic = Ui.GlyphTile("\uE7E8", 46, 21, 14, Palette); ic.Margin = new Thickness(0, 0, 14, 0); DockPanel.SetDock(ic, Dock.Left); h.Children.Add(ic);
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            activeTitle = Ui.Text("", 18, FontWeights.SemiBold, "Text", new Thickness(0));
            activeLive = Ui.Text("", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 3, 0, 0)); activeLive.TextWrapping = TextWrapping.Wrap;
            tx.Children.Add(activeTitle); tx.Children.Add(activeLive);
            h.Children.Add(tx);
            sp.Children.Add(h);
            var card = Ui.Card(sp, new Thickness(20, 16, 20, 16)); card.Margin = new Thickness(0, 0, 0, 12);
            activeBox.Children.Add(card);
            var note = Ui.Text("Laisse MyDashboard ouvert (réduit dans la zone de notification, ça suffit). Une minute avant, une petite fenêtre te laisse annuler.", 11.5, FontWeights.Normal, "FaintText", new Thickness(4, 0, 0, 0));
            note.TextWrapping = TextWrapping.Wrap;
            activeBox.Children.Add(note);
            UpdateLive(DateTime.Now, Planner.LastKBps);
        }

        void UpdateLive(DateTime now, double kbps)
        {
            var p = Planner.Current;
            if (p == null || activeTitle == null) return;
            activeTitle.Text = Planner.Describe(p, now);
            switch (p.Trigger)
            {
                case Trigger.NetworkCalm:
                    activeLive.Text = "En ce moment : " + Rate(kbps) + " reçus. " + (Planner.CalmSince != null
                        ? "Calme depuis " + Planner.Left(now - Planner.CalmSince.Value) + " (il faut " + p.CalmMinutes + " min sous " + Rate(p.CalmKBps) + ")."
                        : "Ça télécharge encore (au-dessus de " + Rate(p.CalmKBps) + ").");
                    break;
                case Trigger.ProcessGone:
                    activeLive.Text = "« " + p.ProcessLabel + " » est encore ouvert. L'action aura lieu dès qu'il se ferme.";
                    break;
                case Trigger.SteamDone:
                    activeLive.Text = steamNow.Count > 0 ? "En cours dans Steam : " + string.Join(", ", steamNow) + "." : Planner.CalmSince != null ? "Plus rien ne se télécharge depuis " + Planner.Left(now - Planner.CalmSince.Value) + " (il faut 1 min)." : "En attente…";
                    break;
                case Trigger.WorkDone:
                    activeLive.Text = workNow ? "MyDashboard travaille encore." : Planner.CalmSince != null ? "Travail fini, encore quelques secondes…" : "En attente…";
                    break;
                case Trigger.Idle:
                    double idle = Planner.IdleSeconds();
                    activeLive.Text = idle < 60 ? "Tu utilises le PC en ce moment : le compte repart de zéro à chaque action." : "Personne n'a touché au PC depuis " + Planner.Left(TimeSpan.FromSeconds(idle)) + " (il faut " + p.IdleMinutes + " min).";
                    break;
                default:
                    activeLive.Text = "Programmé à " + p.Armed.ToString("HH:mm") + ".";
                    break;
            }
        }

        List<string> steamNow = new List<string>();
        bool workNow;

        static string Rate(double kbps) { return kbps >= 1024 ? (kbps / 1024).ToString("0.0", Fr) + " Mo/s" : ((int)kbps) + " Ko/s"; }

        void Tick()
        {
            var now = DateTime.Now;
            double kbps = Planner.DownloadKBps();
            if (calmLive != null && Planner.Current == null && draft.Trigger == Trigger.NetworkCalm) calmLive.Text = "En ce moment : " + Rate(kbps) + " reçus.";
            var p = Planner.Current;
            var trig = p != null ? p.Trigger : draft.Trigger;
            steamNow = trig == Trigger.SteamDone ? Planner.SteamDownloading() : new List<string>();
            workNow = trig == Trigger.WorkDone && Planner.WorkBusy();
            if (calmLive != null && p == null && trig == Trigger.SteamDone) calmLive.Text = steamNow.Count > 0 ? "En ce moment dans Steam : " + string.Join(", ", steamNow) + "." : "Steam ne télécharge rien en ce moment.";
            if (calmLive != null && p == null && trig == Trigger.WorkDone) calmLive.Text = workNow ? "En ce moment : MyDashboard travaille." : "En ce moment : MyDashboard ne fait rien.";
            if (p == null) { if ((draft.Trigger != Trigger.NetworkCalm && draft.Trigger != Trigger.SteamDone && draft.Trigger != Trigger.WorkDone) || tab != 0) timer.Stop(); return; }
            bool running = p.Trigger == Trigger.ProcessGone ? Planner.Running(p.ProcessName) : p.Trigger == Trigger.SteamDone ? steamNow.Count > 0 : p.Trigger == Trigger.WorkDone && workNow;
            if (countdown == null && Planner.IsDue(p, now, kbps, running))
            {
                countdown = new CountdownWindow(p, 60);
                countdown.Done += ok =>
                {
                    countdown = null;
                    var plan = Planner.Current;
                    Planner.Disarm();
                    RefreshActive();
                    if (ok && plan != null)
                    {
                        var err = Planner.Execute(plan.Action, plan.Force);
                        if (err != null) Shell.Current.Toast(Planner.ActionName(plan.Action) + " : impossible (" + err + ")", "");
                    }
                };
                countdown.Show();
            }
            UpdateLive(now, kbps);
        }

        // =============================================================== PLANTAGES

        List<CrashEvent> crashes = new List<CrashEvent>();
        List<string> crashErrors = new List<string>();
        bool crashLoaded, crashLoading;
        int days = 30;
        string filter = "";
        StackPanel crashBody;

        void BuildCrash()
        {
            var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var refresh = Ui.Button("Ghost", Ui.IconLabel("\uE72C", "Relire"), () => { crashLoaded = false; LoadCrashes(); }); refresh.IsEnabled = !still;
            DockPanel.SetDock(refresh, Dock.Right); bar.Children.Add(refresh);
            bar.Children.Add(Chips("cr-days", new[] { new[] { "7", "7 derniers jours" }, new[] { "30", "30 jours" }, new[] { "90", "3 mois" } }, days.ToString(), v => { days = int.Parse(v); crashLoaded = false; if (!still) LoadCrashes(); }));
            crashView.Children.Add(bar);
            crashBody = new StackPanel();
            crashView.Children.Add(crashBody);
        }

        void LoadCrashes()
        {
            if (crashLoading) return;
            crashLoading = true;
            crashBody.Children.Clear();
            crashBody.Children.Add(Ui.Card(Ui.Text("Lecture des journaux de Windows…", 13, FontWeights.Normal, "SubText", new Thickness(0)), new Thickness(20, 14, 20, 14)));
            int d = days;
            Task.Run(() => { var errs = new List<string>(); var l = Crashes.Read(d, errs); return Tuple.Create(l, errs); })
                .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    crashLoading = false; crashLoaded = true;
                    if (t.IsFaulted) { crashes = new List<CrashEvent>(); crashErrors = new List<string> { t.Exception.InnerException.Message }; }
                    else { crashes = t.Result.Item1; crashErrors = t.Result.Item2; }
                    ShowCrashes();
                })));
        }

        void ShowCrashes()
        {
            crashBody.Children.Clear();
            // tuiles
            var tiles = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(0, 0, -10, 12) };
            Func<string[], int> count = cats => crashes.Count(e => cats.Contains(e.Cat) && e.Severity > 0);
            tiles.Children.Add(Tile("\uE7BA", "Écrans bleus", count(new[] { "bsod" }), "bsod"));
            tiles.Children.Add(Tile("\uE7E8", "Arrêts brutaux", count(new[] { "coupure" }), "coupure"));
            tiles.Children.Add(Tile("\uE8A7", "Applis et jeux plantés", count(new[] { "appli" }), "appli"));
            tiles.Children.Add(Tile("\uE950", "Carte graphique, matériel, disques", count(new[] { "gpu", "materiel", "disque" }), "gpu,materiel,disque"));
            crashBody.Children.Add(tiles);

            foreach (var err in crashErrors) { var e = Small("Lecture incomplète : " + err); e.Foreground = new SolidColorBrush(Amber); crashBody.Children.Add(e); }

            // ce qui revient
            var top = Crashes.TopApps(crashes);
            var codes = crashes.Where(e => e.Cat == "bsod").GroupBy(e => e.Title).Where(g => g.Count() >= 2).Select(g => g.Key + " : " + g.Count() + " fois").ToList();
            if (top.Count + codes.Count > 0)
            {
                var sp = new StackPanel();
                foreach (var l in codes.Concat(top)) { var t = Ui.Text("•  " + l, 12.5, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 2)); t.TextWrapping = TextWrapping.Wrap; sp.Children.Add(t); }
                crashBody.Children.Add(Section("Ce qui revient le plus", null, sp));
            }

            // filtre
            var present = Crashes.Categories.Where(c => crashes.Any(e => e.Cat == c[0])).ToList();
            if (present.Count > 1)
            {
                var ch = new List<string[]> { new[] { "", "Tout (" + crashes.Count + ")" } };
                ch.AddRange(present.Select(c => new[] { c[0], c[1] + " (" + crashes.Count(e => e.Cat == c[0]) + ")" }));
                if (filter != "" && !present.Any(c => c[0] == filter) && !filter.Contains(",")) filter = "";
                var w = Chips("cr-filter", ch.ToArray(), filter, v => { filter = v; ShowCrashes(); });
                w.Margin = new Thickness(0, 0, 0, 6);
                crashBody.Children.Add(w);
            }

            var shown = crashes.Where(e => filter == "" || filter.Split(',').Contains(e.Cat)).ToList();
            if (crashes.Count == 0)
            {
                var t = Ui.Text("\u2713  Aucun plantage ni écran bleu ces " + (days == 90 ? "3 derniers mois" : days + " derniers jours") + ". Rien à signaler.", 14, FontWeights.SemiBold, null, new Thickness(0));
                t.Foreground = new SolidColorBrush(Green);
                crashBody.Children.Add(Ui.Card(t, new Thickness(20, 16, 20, 16)));
            }
            else
            {
                var list = new StackPanel();
                int rows = 0;
                // une journée à la fois ; les incidents identiques d'une même journée sont regroupés (« × 37 »)
                foreach (var dayGroup in shown.GroupBy(e => e.When.Date))
                {
                    if (rows >= 200) break;
                    var dt = dayGroup.Key == DateTime.Today ? "Aujourd'hui" : dayGroup.Key == DateTime.Today.AddDays(-1) ? "Hier" : dayGroup.Key.ToString("dddd d MMMM", Fr);
                    list.Children.Add(Ui.Text(dt.Substring(0, 1).ToUpper() + dt.Substring(1), 11.5, FontWeights.SemiBold, "FaintText", new Thickness(20, list.Children.Count == 0 ? 12 : 16, 20, 4)));
                    foreach (var same in dayGroup.GroupBy(e => e.Title + "|" + (e.Module ?? "")))
                    {
                        var all = same.ToList();
                        list.Children.Add(CrashRow(all[0], all.Count, all.Last().When));
                        rows++;
                    }
                }
                if (rows >= 200) list.Children.Add(Small("… et d'autres, plus anciens."));
                var card = Ui.Card(list, new Thickness(0, 0, 0, 10));
                crashBody.Children.Add(card);
            }
            var dumps = still ? null : Crashes.Minidumps();
            if (dumps != null && dumps.Count > 0)
                crashBody.Children.Add(Small(dumps.Count + " fichier" + (dumps.Count > 1 ? "s" : "") + " de vidage d'écran bleu dans C:\\Windows\\Minidump (le plus récent : " + dumps[0].LastWriteTime.ToString("d MMMM à HH:mm", Fr) + ") : à donner à quelqu'un qui sait les lire si les écrans bleus continuent."));
            var note = Ui.Text("Lu dans les journaux de Windows (Observateur d'événements). Rien n'est envoyé nulle part.", 11.5, FontWeights.Normal, "FaintText", new Thickness(4, 6, 0, 0));
            crashBody.Children.Add(note);
        }

        UIElement Tile(string glyph, string label, int n, string cat)
        {
            var p = new StackPanel();
            var h = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Ui.Icon(glyph, 12); ic.Foreground = new SolidColorBrush(n > 0 ? Palette[0] : Grey); ic.Margin = new Thickness(0, 1, 7, 0);
            h.Children.Add(ic);
            var lt = Ui.Text(label, 12, FontWeights.Normal, "FaintText", new Thickness(0)); lt.TextTrimming = TextTrimming.CharacterEllipsis;
            h.Children.Add(lt);
            p.Children.Add(h);
            var v = Ui.Text(n.ToString(), 26, FontWeights.Bold, "Text", new Thickness(0, 4, 0, 0));
            if (n == 0) v.Foreground = new SolidColorBrush(Green);
            p.Children.Add(v);
            var c = Ui.Card(p, new Thickness(16, 12, 16, 12)); c.Margin = new Thickness(0, 0, 10, 0);
            c.Cursor = Cursors.Hand;
            c.MouseLeftButtonUp += (s, e) => { filter = filter == cat ? "" : cat; ShowCrashes(); };
            return c;
        }

        UIElement CrashRow(CrashEvent e, int count = 1, DateTime? first = null)
        {
            var row = new Border { Padding = new Thickness(20, 9, 20, 9), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            var g = new DockPanel();
            var dot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 6, 12, 0), VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(e.Severity >= 2 ? Red : e.Severity == 1 ? Amber : Grey) };
            DockPanel.SetDock(dot, Dock.Left); g.Children.Add(dot);
            var tm = count > 1 && first != null && first.Value.ToString("HH:mm") != e.When.ToString("HH:mm") ? first.Value.ToString("HH:mm") + "–" + e.When.ToString("HH:mm") : e.When.ToString("HH:mm");
            var time = Ui.Text(tm, 12, FontWeights.Normal, "FaintText", new Thickness(12, 1, 0, 0)); time.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(time, Dock.Right); g.Children.Add(time);
            var sp = new StackPanel();
            var tl = new StackPanel { Orientation = Orientation.Horizontal };
            tl.Children.Add(Ui.Text(e.Title, 13.5, FontWeights.SemiBold, "Text", new Thickness(0)));
            if (count > 1)
            {
                var badge = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                    Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFB, 0xBF, 0x24)), Child = new TextBlock { Text = "× " + count, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Amber) } };
                tl.Children.Add(badge);
            }
            sp.Children.Add(tl);
            var ex = Ui.Text(e.Explain, 12.5, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0)); ex.TextWrapping = TextWrapping.Wrap;
            sp.Children.Add(ex);
            var more = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
            if (!string.IsNullOrEmpty(e.Advice)) { var a = Ui.Text("Que faire : " + e.Advice, 12.5, FontWeights.Normal, null, new Thickness(0)); a.Foreground = new SolidColorBrush(Modules.C("#FDBA74")); a.TextWrapping = TextWrapping.Wrap; more.Children.Add(a); }
            var det = (e.AppPath != null && e.AppPath.Length > 0 ? e.AppPath + "\n" : "") + (e.Code != null ? "Code " + e.Code + "  ·  " : "") + e.Source + (string.IsNullOrEmpty(e.Detail) ? "" : "\n" + e.Detail);
            var dt = Ui.Text(det, 11, FontWeights.Normal, "FaintText", new Thickness(0, 6, 0, 0)); dt.TextWrapping = TextWrapping.Wrap; dt.FontFamily = new FontFamily("Consolas");
            more.Children.Add(dt);
            sp.Children.Add(more);
            var hint = Ui.Text("Que faire ?  ▾", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 3, 0, 0));
            sp.Children.Add(hint);
            g.Children.Add(sp);
            row.Child = g;
            row.MouseEnter += (s, ev) => row.Background = new SolidColorBrush(Color.FromArgb(0x0C, 255, 255, 255));
            row.MouseLeave += (s, ev) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (s, ev) =>
            {
                bool open = more.Visibility != Visibility.Visible;
                more.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                hint.Text = open ? "Masquer  ▴" : "Que faire ?  ▾";
            };
            return row;
        }

        // =============================================================== rendus

        public void Demo(int i)
        {
            if (i >= 5) { DemoTabs(i); return; }
            if (i == 0) { SetTab(0); draft = new Plan { Trigger = Trigger.NetworkCalm }; BuildForm(); }
            else if (i == 1)
            {
                SetTab(0);
                Planner.Current = new Plan { Action = PowerAction.Shutdown, Trigger = Trigger.NetworkCalm, Armed = DateTime.Now.AddMinutes(-12), CalmKBps = 150, CalmMinutes = 5 };
                Planner.CalmSince = DateTime.Now.AddSeconds(-95); Planner.LastKBps = 42;
                RefreshActive();
                UpdateLive(DateTime.Now, 42);
                Planner.Current = null;
            }
            else if (i == 2) { SetTab(1); crashLoaded = false; var errs = new List<string>(); crashes = Crashes.Read(days, errs); crashErrors = errs; crashLoaded = true; ShowCrashes(); }
            else if (i == 3)
            {
                SetTab(1);
                var now = DateTime.Now;
                crashes = new List<CrashEvent>();
                var b = new CrashEvent { When = now.AddHours(-3), Source = "WER-SystemErrorReporting 1001", Detail = "Fichier de vidage : C:\\Windows\\Minidump\\120526-9843-01.dmp" }; Crashes.Bugcheck(b, 0x116); crashes.Add(b);
                crashes.Add(Crashes.Parse("Application Error", 1000, new[] { "RustClient.exe", "2022.3.62.0", "", "nvwgf2umx.dll", "32.0.15.6614", "", "c0000005", "", "", "", @"D:\SteamLibrary\steamapps\common\Rust\RustClient.exe" }, null)); crashes.Last().When = now.AddHours(-3.1);
                crashes.Add(Crashes.Parse("Application Error", 1000, new[] { "RustClient.exe", "2022.3.62.0", "", "nvwgf2umx.dll", "32.0.15.6614", "", "c0000005", "", "", "", @"D:\SteamLibrary\steamapps\common\Rust\RustClient.exe" }, null)); crashes.Last().When = now.AddDays(-1).AddHours(-2);
                crashes.Add(Crashes.Parse("Display", 4101, new string[0], "Le pilote d'affichage nvlddmkm a cessé de répondre et a récupéré.")); crashes.Last().When = now.AddDays(-1).AddHours(-2.2);
                crashes.Add(Crashes.Parse("Microsoft-Windows-Kernel-Power", 41, new[] { "0" }, null)); crashes.Last().When = now.AddDays(-2);
                crashes.Add(Crashes.Parse("Application Error", 1000, new[] { "Discord.exe", "1.0.9", "", "ntdll.dll", "", "", "c0000374", "", "", "", @"C:\Users\Toi\AppData\Local\Discord\app-1.0.9\Discord.exe" }, null)); crashes.Last().When = now.AddDays(-4);
                crashes.Add(Crashes.Parse("Application Hang", 1002, new[] { "explorer.exe", "10.0", "1234" }, null)); crashes.Last().When = now.AddDays(-5);
                crashes.Add(Crashes.Parse("Microsoft-Windows-WHEA-Logger", 17, new string[0], null)); crashes.Last().When = now.AddDays(-6);
                crashErrors = new List<string>(); crashLoaded = true;
                ShowCrashes();
            }
            else if (i == 4)
            {
                // le compte à rebours, rendu dans la page (pas de fenêtre)
                SetTab(0);
                offView.Children.Clear();
                var w = new CountdownWindow(new Plan { Action = PowerAction.Shutdown }, 60, true);
                var c = w.TakeContent(); c.HorizontalAlignment = HorizontalAlignment.Left; c.Width = 440;
                offView.Children.Add(c);
            }
        }
    }

    /// <summary>La petite fenêtre « Extinction dans 60 s — Annuler », toujours au premier plan.</summary>
    public class CountdownWindow : Window
    {
        public event Action<bool> Done;   // true = agir, false = annulé
        readonly DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly Border root;
        readonly TextBlock big;
        int left;
        bool finished;

        public CountdownWindow(Plan p, int seconds, bool demo = false)
        {
            left = seconds;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            Topmost = true; ShowInTaskbar = true; SizeToContent = SizeToContent.WidthAndHeight; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Title = "MyDashboard : " + Planner.ActionName(p.Action, false);
            System.Windows.Documents.TextElement.SetFontFamily(this, (FontFamily)Application.Current.FindResource("Ui"));
            var sp = new StackPanel { Width = 380 };
            var h = new StackPanel { Orientation = Orientation.Horizontal };
            h.Children.Add(Ui.GlyphTile("\uE7E8", 38, 18, 12, SystemePage.Palette));
            var a = Planner.ActionName(p.Action, false);
            h.Children.Add(Ui.Text(char.ToUpper(a[0]) + a.Substring(1) + " du PC", 17, FontWeights.SemiBold, "Text", new Thickness(12, 7, 0, 0)));
            sp.Children.Add(h);
            big = Ui.Text("", 15, FontWeights.Normal, "SubText", new Thickness(0, 14, 0, 16)); big.TextWrapping = TextWrapping.Wrap;
            sp.Children.Add(big);
            var b = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var now = Ui.Button("Ghost", "Maintenant", () => Finish(true)); now.Margin = new Thickness(0, 0, 8, 0);
            var cancel = Ui.Button("Primary", Ui.IconLabel("\uE711", "Annuler"), () => Finish(false));
            b.Children.Add(now); b.Children.Add(cancel);
            sp.Children.Add(b);
            root = new Border { Padding = new Thickness(22, 18, 22, 18), CornerRadius = new CornerRadius(16), Child = sp, BorderThickness = new Thickness(1) };
            root.Background = new SolidColorBrush(Modules.C("#171A2B")); root.BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255));
            Content = root;
            Update();
            if (demo) return;
            t.Tick += (s, e) => { left--; Update(); if (left <= 0) Finish(true); };
            Loaded += (s, e) => { Anim.Pop(root); t.Start(); Activate(); };
            Closed += (s, e) => { if (!finished) { finished = true; t.Stop(); if (Done != null) Done(false); } };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Finish(false); };
            MouseLeftButtonDown += (s, e) => { try { DragMove(); } catch { } };
        }

        void Update() { big.Text = "Dans " + left + " seconde" + (left > 1 ? "s" : "") + ". Enregistre ce qui doit l'être, ou annule."; }

        void Finish(bool go)
        {
            if (finished) return;
            finished = true; t.Stop();
            Close();
            if (Done != null) Done(go);
        }

        /// <summary>Pour les rendus : le contenu sans la fenêtre.</summary>
        public FrameworkElement TakeContent() { var c = root; Content = null; return c; }
    }
}
