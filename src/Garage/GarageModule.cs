using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace MyDashboard.GarageApp
{
    /// <summary>Le module Garage dans MyDashboard (enveloppe la page).</summary>
    public class GarageModule : Module
    {
        GaragePage page;
        public override string Id { get { return "garage"; } }
        public override string Title { get { return "Garage"; } }
        public override string Blurb { get { return "Tes mods GTA V : bibliothèque, presets, partie temporaire et jeu propre pour le online."; } }
        public override string Glyph { get { return "\uE804"; } }
        public override Color[] Colors { get { return new[] { Modules.C("#F97316"), Modules.C("#EF4444"), Modules.C("#EC4899") }; } }
        /// <summary>Outil perso (mods GTA V) : page masquée par défaut, à activer dans Réglages.</summary>
        public override bool HiddenByDefault { get { return true; } }
        public override bool Busy { get { return page != null && page.IsBusy; } }
        public override HomeStatus GetHomeStatus()
        {
            // lecture seule de la bibliothèque (rien n'est créé si Garage n'a jamais servi)
            var f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Garage", "garage.json");
            if (!File.Exists(f)) return new HomeStatus("Bibliothèque vide", HomeStatus.Tone.Neutral);
            var d = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Data>(File.ReadAllText(f));
            if (d == null || d.Mods == null || d.Mods.Count == 0) return new HomeStatus("Bibliothèque vide", HomeStatus.Tone.Neutral);
            if (d.Session != null) return new HomeStatus("Partie temporaire en cours", HomeStatus.Tone.Live);
            int on = d.Mods.Count(m => m.Active);
            return on == 0 ? new HomeStatus("Jeu d'origine · " + d.Mods.Count + " mods rangés", HomeStatus.Tone.Good)
                           : new HomeStatus(on + " mod" + (on > 1 ? "s" : "") + " actif" + (on > 1 ? "s" : "") + " sur " + d.Mods.Count, HomeStatus.Tone.Good);
        }
        public override string BusyText { get { return page != null ? page.BusyText : base.BusyText; } }
        public override bool AcceptsFiles { get { return true; } }
        public override void ReceiveFiles(IList<string> paths) { var v = View; page.Import(paths); }
        protected override FrameworkElement Build()
        {
            page = new GaragePage(Shell.Current.Still);
            return page.Root;
        }
        public override void OnShown() { page.Shown(); }
        public override void SelectTab(int i)
        {
            if (page != null && i >= 0 && i < 4) page.ShowPage(new[] { "PageMods", "PagePresets", "PageClean", "PageSaves" }[i]);
        }

        /// <summary>Tests sans fenêtre, comme dans Garage.exe : --garage-selftest rapport --game faux --data faux,
        /// --garage-scan rapport (lecture seule du vrai jeu).</summary>
        public static int TestMain(string[] args)
        {
            Func<string, string> arg = n => { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; };
            // parties : avant tout, pour ne jamais ouvrir la vraie bibliothèque
            var sv = arg("--garage-saves-test");
            if (sv != null) return Saves.SelfTest(sv, arg("--docs"), arg("--data"));
            Store.Init(arg("--data"));
            var data = Store.Load();
            var game = arg("--game");
            if (game != null) data.GameDir = game;
            if (game == null && !Game.IsGameDir(data.GameDir)) data.GameDir = Game.Detect() ?? data.GameDir;
            var lib = new Library(data);
            var st = arg("--garage-selftest");
            if (st != null) return SelfTest.Run(lib, st);
            var scan = arg("--garage-scan");
            if (scan != null) return SelfTest.Scan(lib, scan);
            return 1;
        }
    }

    public class GaragePage
    {
        public FrameworkElement Root { get { return root; } }
        Window Owner { get { return Shell.Current; } }
        Dispatcher Dispatcher { get { return root.Dispatcher; } }

        readonly FrameworkElement root;
        Library lib;
        readonly bool still;
        List<string> unmanaged = new List<string>();
        string chosenPreset;            // null = mods actuels
        bool busy, started, locked;
        SavesView saves;                // onglet « Parties », créé à la première visite
        static Mutex mutex;             // même verrou que Garage.exe : jamais deux Garage sur la même bibliothèque

        // surveillance du jeu : 0 rien, 1 attente du lancement, 2 en cours, 3 fermé (confirmation)
        int watch;
        DateTime watchSince;
        readonly DispatcherTimer watchTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };

        T F<T>(string name) where T : class { return (T)root.FindName(name); }
        object R(string k) { return root.TryFindResource(k); }

        /// <summary>Travail en cours, ou partie temporaire dont les mods doivent revenir à la fermeture du jeu.</summary>
        public bool IsBusy { get { return busy || (lib.SessionRunning && watch != 0); } }
        public string BusyText
        {
            get
            {
                return busy ? "Garage est en train de déplacer des fichiers du jeu."
                    : "Une partie GTA V temporaire est en cours : si MyDashboard se ferme, tes mods ne seront pas remis tout seuls (Garage te le proposera à la prochaine ouverture).";
            }
        }

        public GaragePage(bool still)
        {
            this.still = still;
            // bibliothèque partagée avec l'ancien Garage.exe (%LOCALAPPDATA%\Garage, plusieurs Go : on ne la copie pas)
            Store.Init(null);
            lib = new Library(LoadData());

            root = (FrameworkElement)MyDashboard.Program.LoadXaml("GarageView.xaml");
            Wire();
            watchTimer.Tick += (s, e) => WatchTick();
            if (!still)
            {
                var spin = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1)) { RepeatBehavior = RepeatBehavior.Forever };
                ((RotateTransform)F<TextBlock>("BusySpin").RenderTransform).BeginAnimation(RotateTransform.AngleProperty, spin);
            }
            F<Button>("BtnRetry").Click += (s, e) => { if (TakeLock()) { Refresh(); Dispatcher.BeginInvoke(new Action(StartupChecks), DispatcherPriority.ContextIdle); } };
            Refresh();
        }

        /// <summary>Bibliothèque lue sur le disque. Le dossier du jeu n'est cherché ailleurs que si aucun mod n'est actif :
        /// sinon on retirerait des mods d'une autre installation que celle où ils sont posés.</summary>
        static Data LoadData()
        {
            var data = Store.Load();
            if (!Game.IsGameDir(data.GameDir) && !data.Mods.Any(m => m.Active)) data.GameDir = Game.Detect() ?? data.GameDir;
            return data;
        }

        /// <summary>Prend le verrou de Garage.exe ; si l'ancien Garage est ouvert, la page reste bloquée.</summary>
        bool TakeLock()
        {
            if (still) return true;
            if (mutex == null)
            {
                bool first;
                try { mutex = new Mutex(true, "Garage.SingleInstance.v1", out first); }
                catch { first = false; }
                if (!first)
                {
                    if (mutex != null) { mutex.Dispose(); mutex = null; }
                    locked = true;
                    F<Border>("Locked").Visibility = Visibility.Visible;
                    return false;
                }
                // l'ancien Garage a pu changer la bibliothèque pendant qu'il était ouvert : on la relit
                if (!busy && watch == 0) lib = new Library(LoadData());
            }
            locked = false;
            F<Border>("Locked").Visibility = Visibility.Collapsed;
            return true;
        }

        /// <summary>Première ouverture de la page : verrou puis questions de démarrage (partie non terminée, mods à ranger…).</summary>
        public void Shown()
        {
            if (started) { if (!busy && !locked) Refresh(); return; }
            started = true;
            Refresh();   // l'accent de la page est maintenant en place
            // copie des parties du mode histoire si elles ont changé depuis la dernière (rapide : quelques Mo)
            if (!still) System.Threading.Tasks.Task.Run(() => Saves.AutoBackup("À l'ouverture de Garage"));
            if (!TakeLock()) return;
            Dispatcher.BeginInvoke(new Action(StartupChecks), DispatcherPriority.ContextIdle);
        }

        // =============================================================== câblage

        void Wire()
        {
            F<RadioButton>("NavMods").Checked += (s, e) => ShowPage("PageMods");
            F<RadioButton>("NavPresets").Checked += (s, e) => ShowPage("PagePresets");
            F<RadioButton>("NavClean").Checked += (s, e) => { ShowPage("PageClean"); Refresh(); };
            F<RadioButton>("NavSaves").Checked += (s, e) => ShowPage("PageSaves");
            F<Button>("BtnAdd").Click += (s, e) => BrowseAndImport();
            F<TextBox>("Search").TextChanged += (s, e) => { if (!busy) RenderMods(); };   // pendant un travail, la bibliothèque bouge sur un autre fil
            F<Button>("BtnAdoptBanner").Click += (s, e) => AdoptFlow();
            F<Button>("BtnAdopt").Click += (s, e) => AdoptFlow();
            F<Button>("BtnMakeClean").Click += (s, e) => MakeClean();
            F<Button>("BtnRescan").Click += (s, e) => { Refresh(); Toast("Analyse terminée"); };
            F<Button>("BtnNewPreset").Click += (s, e) => SavePreset();
            F<TextBox>("PresetName").KeyDown += (s, e) => { if (e.Key == Key.Enter) SavePreset(); };
            F<Button>("BtnPlay").Click += (s, e) => Play();
            F<Button>("BtnOnline").Click += (s, e) => PlayOnline();
            F<Button>("BtnChoose").Click += (s, e) => ChooseMenu();
            F<CheckBox>("TempToggle").Checked += (s, e) => RenderLaunch();
            F<CheckBox>("TempToggle").Unchecked += (s, e) => RenderLaunch();
            F<Button>("BtnGameDir").Click += (s, e) => PickGameDir();

            var r = F<Grid>("Root");
            r.DragEnter += (s, e) => { if (CanDrop(e)) F<Border>("DropOverlay").Visibility = Visibility.Visible; };
            r.DragOver += (s, e) => { e.Effects = CanDrop(e) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            r.DragLeave += (s, e) => { if (!IsMouseOverWindow(e)) F<Border>("DropOverlay").Visibility = Visibility.Collapsed; };
            r.Drop += (s, e) =>
            {
                F<Border>("DropOverlay").Visibility = Visibility.Collapsed;
                e.Handled = true;
                if (!CanDrop(e)) return;
                var paths = (string[])e.Data.GetData(DataFormats.FileDrop);
                Dispatcher.BeginInvoke(new Action(() => Import(paths)));
            };
        }

        bool CanDrop(DragEventArgs e) { return !busy && !locked && e.Data.GetDataPresent(DataFormats.FileDrop); }
        bool IsMouseOverWindow(DragEventArgs e)
        {
            var p = e.GetPosition(root);
            return p.X > 2 && p.Y > 2 && p.X < root.ActualWidth - 2 && p.Y < root.ActualHeight - 2;
        }

        public void ShowPage(string name)
        {
            foreach (var p in new[] { "PageMods", "PagePresets", "PageClean", "PageSaves" })
                F<Grid>(p).Visibility = p == name ? Visibility.Visible : Visibility.Collapsed;
            var nav = name == "PageMods" ? "NavMods" : name == "PagePresets" ? "NavPresets" : name == "PageSaves" ? "NavSaves" : "NavClean";
            F<RadioButton>(nav).IsChecked = true;
            if (name == "PageSaves")
            {
                if (saves == null) { saves = new SavesView(still); F<Grid>("PageSaves").Children.Add(saves); }
                saves.Shown(false);
            }
        }

        // =============================================================== rendu

        public void Refresh()
        {
            try { unmanaged = Game.IsGameDir(lib.GameDir) ? lib.Unmanaged() : new List<string>(); }
            catch { unmanaged = new List<string>(); }
            RenderMods();
            RenderPresets();
            RenderClean();
            RenderState();
            RenderLaunch();
        }

        static string Size(long b)
        {
            if (b < 1024) return b + " o";
            if (b < 1024 * 1024) return (b / 1024.0).ToString("0") + " Ko";
            if (b < 1024L * 1024 * 1024) return (b / 1048576.0).ToString("0.#") + " Mo";
            return (b / 1073741824.0).ToString("0.##") + " Go";
        }

        static string KindGlyph(string kind)
        {
            switch (kind)
            {
                case "Base": return "\uE90F";
                case "ASI": return "\uE7FC";
                case "Script": return "\uE943";
                case "Dossier mods": return "\uE8B7";
                case "OIV": return "\uE7B8";
            }
            return "\uE8A5";
        }

        void RenderMods()
        {
            var list = F<StackPanel>("ModList");
            list.Children.Clear();
            var q = (F<TextBox>("Search").Text ?? "").Trim();
            var mods = lib.D.Mods.Where(m => q.Length == 0 || m.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(m => m.Kind == "Base" ? 0 : 1).ThenBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

            bool firstBase = true, firstOther = true;
            foreach (var m in mods)
            {
                if (m.Kind == "Base" && firstBase) { list.Children.Add(Section("OUTILS DE BASE")); firstBase = false; }
                if (m.Kind != "Base" && firstOther) { list.Children.Add(Section("MODS")); firstOther = false; }
                list.Children.Add(ModCard(m));
            }
            int act = lib.ActiveMods.Count();
            F<TextBlock>("ModsSub").Text = lib.D.Mods.Count == 0 ? "Ta bibliothèque est vide." : lib.D.Mods.Count + " dans la bibliothèque · " + act + " actif" + (act > 1 ? "s" : "");
            F<TextBlock>("NavModsCount").Text = lib.D.Mods.Count > 0 ? act + "/" + lib.D.Mods.Count : "";
            bool empty = lib.D.Mods.Count == 0;
            F<Border>("ModsEmpty").Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            if (empty && unmanaged.Count > 0)
            {
                F<TextBlock>("EmptyTitle").Text = "Commence par ranger tes mods déjà installés";
                F<TextBlock>("EmptySub").Text = "Bouton « Les ranger » ci-dessus, ou glisse l'archive d'un nouveau mod ici.";
            }
            else
            {
                F<TextBlock>("EmptyTitle").Text = "Glisse l'archive d'un mod ici";
                F<TextBlock>("EmptySub").Text = ".zip, .rar, .7z, un dossier ou des fichiers .asi / .dll";
            }
            F<Border>("UnmanagedBanner").Visibility = unmanaged.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            F<TextBlock>("UnmanagedText").Text = unmanaged.Count > 1
                ? unmanaged.Count + " fichiers moddés dans le jeu ne sont pas encore rangés : Garage ne peut les retirer qu'une fois dans ta bibliothèque."
                : "1 fichier moddé dans le jeu n'est pas encore rangé : Garage ne peut le retirer qu'une fois dans ta bibliothèque.";
        }

        TextBlock Section(string t)
        {
            return new TextBlock { Text = t, Style = (Style)R("Label"), Margin = new Thickness(4, 8, 0, 8) };
        }

        FrameworkElement ModCard(Mod m)
        {
            var card = new Border { Style = (Style)R("CardBox"), Padding = new Thickness(14, 11, 10, 11), Margin = new Thickness(0, 0, 0, 8) };
            if (m.Active) card.BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xF9, 0x73, 0x16));
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var ic = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(11), Margin = new Thickness(0, 0, 14, 0),
                Background = m.Active ? (Brush)R("AccentSoft") : new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)) };
            ic.Child = new TextBlock { Text = KindGlyph(m.Kind), FontFamily = (FontFamily)R("Glyph"), FontSize = 16,
                Foreground = m.Active ? (Brush)R("AccentLight") : (Brush)R("FaintText"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(ic);

            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            txt.Children.Add(new TextBlock { Text = m.Name, FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = m.Active ? (Brush)R("Text") : (Brush)R("SubText"), TextTrimming = TextTrimming.CharacterEllipsis });
            var bits = new List<string> { m.Kind, m.Files.Count + " fichier" + (m.Files.Count > 1 ? "s" : ""), Size(m.Size) };
            var needs = m.Requires.Select(Game.NeedLabel).ToList();
            if (m.Patches.Count > 0) bits.Add(m.Patches.Count + " modif(s) d'archive");
            if (m.Version.Length > 0) bits.Insert(1, "v" + m.Version);
            if (needs.Count > 0) bits.Add("nécessite " + string.Join(", ", needs));
            txt.Children.Add(new TextBlock { Text = string.Join("  ·  ", bits), FontSize = 12, Foreground = (Brush)R("FaintText"), TextTrimming = TextTrimming.CharacterEllipsis });
            var missing = lib.MissingFiles(m);
            if (missing.Count > 0)
                txt.Children.Add(new TextBlock { Text = missing.Count + " fichier(s) introuvable(s) — " + (m.Active ? "supprimé(s) du jeu à la main ?" : "bibliothèque abîmée ?"), FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5)) });
            Grid.SetColumn(txt, 1);
            g.Children.Add(txt);

            var tg = new CheckBox { Style = (Style)R("Toggle"), IsChecked = m.Active, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 6, 0), ToolTip = m.Active ? "Désactiver" : "Activer" };
            tg.Click += (s, e) => { tg.IsChecked = m.Active; Toggle(m); };
            Grid.SetColumn(tg, 2);
            g.Children.Add(tg);

            var more = new Button { Style = (Style)R("IconBtn"), Content = "\uE712", VerticalAlignment = VerticalAlignment.Center };
            more.Click += (s, e) => ModMenu(m, more);
            Grid.SetColumn(more, 3);
            g.Children.Add(more);
            card.Child = g;
            return card;
        }

        void ModMenu(Mod m, FrameworkElement anchor)
        {
            var cm = new ContextMenu { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            cm.Items.Add(Item("\uE8AC", "Renommer", () =>
            {
                var n = Dlg.Prompt(Owner, "Renommer", "NOM DU MOD", m.Name);
                if (n != null) { m.Name = n; lib.Save(); Refresh(); }
            }));
            cm.Items.Add(Item("\uE8A5", "Voir les fichiers", () =>
                Dlg.Info(Owner, m.Name, (m.Active ? "Dans le jeu :\n" : "Rangés dans la bibliothèque :\n") + string.Join("\n", m.Files.OrderBy(f => f).Take(200)) + (m.Files.Count > 200 ? "\n…" : "")
                    + (m.Patches.Count > 0 ? "\n\nModifications dans les archives :\n" + string.Join("\n", m.Patches.Select(p => p.Label).Take(200)) : ""))));
            cm.Items.Add(Item("\uE838", "Ouvrir l'emplacement", () =>
            {
                var dir = m.Active ? lib.GameDir : Store.ModStore(m.Id);
                var f = m.Files.FirstOrDefault();
                if (f != null && File.Exists(Path.Combine(dir, f))) Process.Start("explorer.exe", "/select,\"" + Path.Combine(dir, f) + "\"");
                else if (Directory.Exists(dir)) Process.Start("explorer.exe", "\"" + dir + "\"");
            }));
            var packs = lib.DetachablePacks(m);
            if (packs.Count > 0)
                cm.Items.Add(Item("", "Séparer les packs DLC (" + string.Join(", ", packs) + ")", () => DetachPacks(m, packs)));
            cm.Items.Add(new Separator { Style = (Style)R("MenuSep") });
            cm.Items.Add(Item("", "Supprimer de la bibliothèque", () => DeleteMod(m)));
            cm.IsOpen = true;
        }

        void DeleteMod(Mod m)
        {
            if (busy || !GameClosedOrWarn()) return;
            // protection : d'autres mods en ont besoin
            var needers = lib.NeededBy(m);
            if (needers.Count > 0)
            {
                Dlg.Info(Owner, "Suppression bloquée", "« " + m.Name + " » est nécessaire à : " + string.Join(", ", needers.Select(x => x.Name)) +
                    ".\n\nSi tu ne veux plus l'avoir dans le jeu, désactive-le avec son interrupteur : il reste rangé dans ta bibliothèque et revient d'un clic.");
                return;
            }
            var warn = new List<string>();
            if (lib.HoldsOpenIvCopy(m))
                warn.Add("Il contient une copie d'archive faite par OpenIV (ex. update.rpf du dossier mods). Garage ne sait pas la recréer : sans elle, les paquets .oiv qui la modifient seront bloqués jusqu'à ce que tu la refasses avec OpenIV.");
            if (m.Size > 1024L * 1024 * 1024)
                warn.Add("Il pèse " + Size(m.Size) + " : c'est peut-être trop gros pour la corbeille, Windows pourrait le supprimer définitivement.");
            var msg = (m.Active ? "Il sera d'abord retiré du jeu. " : "") + "Ses fichiers partent dans la corbeille de Windows.";
            if (warn.Count > 0) msg += "\n\n⚠ " + string.Join("\n\n⚠ ", warn) + "\n\nPour juste l'enlever du jeu, désactive-le plutôt.";
            var ok = warn.Count > 0 ? "Supprimer quand même" : "Supprimer";
            if (Dlg.Ask(Owner, "Supprimer « " + m.Name + " » ?", msg, "Annuler", ok) != ok) return;
            Run("Suppression…", () => lib.Delete(m), () => Toast("« " + m.Name + " » supprimé"));
        }

        void DetachPacks(Mod m, List<string> packs)
        {
            if (busy || !GameClosedOrWarn()) return;
            if (Dlg.Ask(Owner, "Séparer les packs DLC ?", "Chaque pack (" + string.Join(", ", packs) + ") devient un mod à part, avec son interrupteur : son dossier dans dlcpacks et sa ligne dans dlclist.xml vont et viennent avec lui.\n\n" +
                "Rien ne change dans le jeu tout de suite (les packs restent actifs). Seule limite : si l'installateur d'origine d'un pack avait aussi modifié d'autres fichiers d'update.rpf, ces modifs-là restent en place.",
                "Annuler", "Séparer") != "Séparer") return;
            List<Mod> made = null;
            Run("Séparation des packs…", () => made = lib.DetachPacks(m, packs), () => Toast(made.Count + " pack(s) séparé(s) : " + string.Join(", ", made.Select(x => x.Name))));
        }

        MenuItem Item(string glyph, string text, Action a)
        {
            var mi = new MenuItem { Header = text, FontFamily = (FontFamily)R("Ui"), Icon =new TextBlock { Text = glyph, FontFamily = (FontFamily)R("Glyph"), FontSize = 13 } };
            mi.Click += (s, e) => a();
            return mi;
        }

        void RenderPresets()
        {
            var list = F<StackPanel>("PresetList");
            list.Children.Clear();
            F<TextBlock>("NavPresetsCount").Text = lib.D.Presets.Count > 0 ? lib.D.Presets.Count.ToString() : "";
            if (lib.D.Presets.Count == 0)
            {
                list.Children.Add(new TextBlock { Text = "Aucun preset pour l'instant. Active les mods que tu veux, donne un nom ci-dessus et enregistre.",
                    Foreground = (Brush)R("FaintText"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 6, 0, 0) });
                return;
            }
            var activeSet = new HashSet<string>(lib.ActiveMods.Select(x => x.Id));
            foreach (var p in lib.D.Presets.OrderBy(x => x.Name))
            {
                var preset = p;
                var mods = p.ModIds.Select(lib.Find).Where(x => x != null).ToList();
                bool current = new HashSet<string>(lib.WithDeps(p.ModIds, null, null)).SetEquals(activeSet);
                var card = new Border { Style = (Style)R("CardBox"), Padding = new Thickness(16, 12, 12, 12), Margin = new Thickness(0, 0, 0, 8) };
                if (current) card.BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xF9, 0x73, 0x16));
                var dp = new DockPanel();
                var more = new Button { Style = (Style)R("IconBtn"), Content = "\uE712", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
                more.Click += (s, e) => PresetMenu(preset, more);
                DockPanel.SetDock(more, Dock.Right); dp.Children.Add(more);
                var play = new Button { Style = (Style)R("Ghost"), Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                    Content = "Jouer une partie avec", ToolTip = "Applique le preset, lance le jeu, et remet tes mods actuels à la fermeture" };
                play.Click += (s, e) => { chosenPreset = preset.Name; F<CheckBox>("TempToggle").IsChecked = true; RenderLaunch(); Play(); };
                DockPanel.SetDock(play, Dock.Right); dp.Children.Add(play);
                var apply = new Button { Style = (Style)R(current ? "Ghost" : "Primary"), Padding = new Thickness(14, 7, 14, 7), VerticalAlignment = VerticalAlignment.Center,
                    Content = current ? "Actif" : "Appliquer", IsEnabled = !current };
                apply.Click += (s, e) => ApplyPreset(preset);
                DockPanel.SetDock(apply, Dock.Right); dp.Children.Add(apply);
                var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                txt.Children.Add(new TextBlock { Text = p.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = (Brush)R("Text") });
                txt.Children.Add(new TextBlock { Text = mods.Count == 0 ? "Aucun mod (jeu d'origine)" : string.Join(" · ", mods.Select(x => x.Name)),
                    FontSize = 12, Foreground = (Brush)R("SubText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 12, 0) });
                dp.Children.Add(txt);
                card.Child = dp;
                list.Children.Add(card);
            }
        }

        void PresetMenu(Preset p, FrameworkElement anchor)
        {
            var cm = new ContextMenu { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            cm.Items.Add(Item("\uE74E", "Remplacer par les mods actifs", () =>
            {
                p.ModIds = lib.ActiveMods.Select(m => m.Id).ToList(); lib.Save(); RenderPresets(); Toast("Preset mis à jour");
            }));
            cm.Items.Add(Item("\uE8AC", "Renommer", () =>
            {
                var n = Dlg.Prompt(Owner, "Renommer le preset", "NOM", p.Name);
                if (n == null) return;
                if (chosenPreset == p.Name) chosenPreset = n;
                p.Name = n; lib.Save(); RenderPresets(); RenderLaunch();
            }));
            cm.Items.Add(new Separator { Style = (Style)R("MenuSep") });
            cm.Items.Add(Item("\uE74D", "Supprimer", () =>
            {
                lib.D.Presets.Remove(p); if (chosenPreset == p.Name) chosenPreset = null;
                lib.Save(); RenderPresets(); RenderLaunch();
            }));
            cm.IsOpen = true;
        }

        void RenderClean()
        {
            int act = lib.ActiveMods.Count();
            F<TextBlock>("CleanActive").Text = act.ToString();
            F<TextBlock>("CleanUnmanaged").Text = unmanaged.Count.ToString();
            F<Border>("NavCleanDot").Visibility = unmanaged.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            var list = F<StackPanel>("UnmanagedList");
            list.Children.Clear();
            if (unmanaged.Count == 0)
                list.Children.Add(new TextBlock { Text = act == 0 ? "Aucun fichier moddé : ton jeu est d'origine." : "Tous les fichiers moddés sont rangés dans ta bibliothèque.",
                    Foreground = (Brush)R("SubText"), FontSize = 13, Margin = new Thickness(2, 4, 0, 0) });
            else
            {
                var groups = Library.SuggestGroups(unmanaged);
                foreach (var grp in unmanaged.GroupBy(f => groups[f]).OrderBy(x => x.Key))
                {
                    list.Children.Add(new TextBlock { Text = grp.Key, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)R("Text"), Margin = new Thickness(0, 6, 0, 2) });
                    foreach (var f in grp.Take(6))
                        list.Children.Add(new TextBlock { Text = f, FontSize = 12, Foreground = (Brush)R("FaintText"), Margin = new Thickness(12, 0, 0, 0) });
                    if (grp.Count() > 6) list.Children.Add(new TextBlock { Text = "+ " + (grp.Count() - 6) + " autre(s)", FontSize = 12, Foreground = (Brush)R("FaintText"), Margin = new Thickness(12, 0, 0, 0) });
                }
            }
            F<Button>("BtnAdopt").Visibility = unmanaged.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            F<Button>("BtnMakeClean").IsEnabled = act > 0 || unmanaged.Count > 0;
            var blockers = Game.IsGameDir(lib.GameDir) ? Game.OnlineBlockers(lib.GameDir).Where(b => b == "commandline.txt").ToList() : new List<string>();
            var warn = F<TextBlock>("CleanWarn");
            warn.Visibility = blockers.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            warn.Text = "commandline.txt contient un argument qui coupe BattlEye (-nobattleye) : retire-le avant de jouer en ligne.";
        }

        void RenderState()
        {
            int act = lib.ActiveMods.Count();
            var dot = F<System.Windows.Shapes.Ellipse>("StateDot");
            if (!Game.IsGameDir(lib.GameDir))
            {
                dot.Fill = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
                F<TextBlock>("StateTitle").Text = "Jeu introuvable";
                F<TextBlock>("StateSub").Text = "Indique le dossier de GTA V.";
            }
            else if (lib.SessionRunning)
            {
                dot.Fill = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8));
                F<TextBlock>("StateTitle").Text = "Partie temporaire";
                F<TextBlock>("StateSub").Text = "« " + lib.D.Session.Label + " » — tes mods reviendront à la fermeture du jeu.";
            }
            else if (act == 0 && unmanaged.Count == 0)
            {
                dot.Fill = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E));
                F<TextBlock>("StateTitle").Text = "Jeu d'origine";
                F<TextBlock>("StateSub").Text = "Aucun mod : prêt pour GTA Online.";
            }
            else
            {
                dot.Fill = new SolidColorBrush(Color.FromRgb(0xF9, 0x73, 0x16));
                F<TextBlock>("StateTitle").Text = "Jeu moddé";
                F<TextBlock>("StateSub").Text = act + " mod" + (act > 1 ? "s" : "") + " actif" + (act > 1 ? "s" : "") +
                    (unmanaged.Count > 0 ? " · " + unmanaged.Count + " fichier(s) non rangé(s)" : "");
            }
            F<TextBlock>("GameDirText").Text = lib.GameDir ?? "Choisir le dossier…";
        }

        void RenderLaunch()
        {
            bool temp = F<CheckBox>("TempToggle").IsChecked == true;
            F<TextBlock>("ChooseText").Text = chosenPreset == null ? "Mods actuels" : "Preset : " + chosenPreset;
            F<CheckBox>("TempToggle").IsEnabled = chosenPreset != null;
            if (chosenPreset == null && temp) F<CheckBox>("TempToggle").IsChecked = temp = false;
            string title, sub;
            if (watch == 1) { title = "Lancement du jeu…"; sub = "En attente de GTA V"; }
            else if (watch >= 2) { title = "GTA V est ouvert"; sub = lib.SessionRunning ? "Tes mods seront remis à la fermeture du jeu." : "Bon jeu !"; }
            else if (chosenPreset == null) { title = "Prêt"; sub = "Lance le jeu avec les " + lib.ActiveMods.Count() + " mod(s) actif(s)."; }
            else { title = temp ? "Une partie avec « " + chosenPreset + " »" : "Appliquer « " + chosenPreset + " »"; sub = temp ? "Puis retour à tes mods actuels." : "Le preset reste actif après la partie."; }
            F<TextBlock>("LaunchTitle").Text = title;
            F<TextBlock>("LaunchSub").Text = sub;
            bool canPlay = watch == 0 && Game.IsGameDir(lib.GameDir);
            F<Button>("BtnPlay").IsEnabled = canPlay;
            F<Button>("BtnOnline").IsEnabled = canPlay;
            F<Button>("BtnPlay").Opacity = canPlay ? 1 : 0.5;
            F<Button>("BtnOnline").Opacity = canPlay ? 1 : 0.5;
        }

        void ChooseMenu()
        {
            var btn = F<Button>("BtnChoose");
            var cm = new ContextMenu { PlacementTarget = btn, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };
            cm.Items.Add(Item(chosenPreset == null ? "\uE73E" : "", "Mods actuels", () => { chosenPreset = null; RenderLaunch(); }));
            if (lib.D.Presets.Count > 0) cm.Items.Add(new Separator { Style = (Style)R("MenuSep") });
            foreach (var p in lib.D.Presets.OrderBy(x => x.Name))
            {
                var name = p.Name;
                cm.Items.Add(Item(chosenPreset == name ? "\uE73E" : "", name, () => { chosenPreset = name; F<CheckBox>("TempToggle").IsChecked = true; RenderLaunch(); }));
            }
            cm.IsOpen = true;
        }

        // =============================================================== actions

        void Run(string label, Action work, Action done)
        {
            if (busy) return;
            busy = true;
            F<TextBlock>("BusyText").Text = label;
            F<Border>("Busy").Visibility = Visibility.Visible;
            var t = new Thread(() =>
            {
                Exception err = null;
                try { work(); } catch (Exception ex) { err = ex; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    busy = false;
                    F<Border>("Busy").Visibility = Visibility.Collapsed;
                    Refresh();
                    if (err != null) Dlg.Info(Owner, "Impossible", err is GarageException ? err.Message : "Erreur : " + err.Message);
                    else if (done != null) done();
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        bool GameClosedOrWarn()
        {
            if (!Game.IsRunning()) return true;
            Dlg.Info(Owner, "GTA V est ouvert", "Ferme le jeu avant d'activer ou de retirer des mods (les fichiers sont verrouillés pendant la partie).");
            return false;
        }

        /// Vérifie un ensemble voulu (conflits, besoins manquants) en posant les questions. Renvoie null si annulé.
        List<string> ConfirmWanted(List<string> wanted, Mod focus)
        {
            var plan = lib.PlanSet(wanted, true);
            if (plan.Conflicts.Count > 0 && focus != null)
            {
                var clash = lib.Clashing(focus, lib.WithDeps(wanted, null, null)).Where(x => x.Active).ToList();
                if (clash.Count > 0)
                {
                    if (Dlg.Ask(Owner, "Conflit de fichiers", "« " + focus.Name + " » remplace des fichiers de : " + string.Join(", ", clash.Select(c => c.Name)) +
                        ".\n\nLe(s) désactiver pour activer « " + focus.Name + " » ?", "Annuler", "Désactiver et continuer") != "Désactiver et continuer") return null;
                    wanted = wanted.Where(i => !clash.Any(c => c.Id == i)).ToList();
                    plan = lib.PlanSet(wanted, true);
                }
            }
            if (plan.Conflicts.Count > 0)
            {
                Dlg.Info(Owner, "Conflit de fichiers", "Ces mods posent les mêmes fichiers, ils ne peuvent pas être actifs ensemble :\n\n" + string.Join("\n", plan.Conflicts.Take(8)));
                return null;
            }
            if (plan.Missing.Count > 0)
            {
                if (Dlg.Ask(Owner, "Il manque quelque chose", "Ce mod a besoin de : " + string.Join(", ", plan.Missing.Select(Game.NeedLabel)) +
                    "\n\nAjoute-le à ta bibliothèque (glisse son archive dans Garage) pour qu'il s'active tout seul. Continuer quand même ?", "Annuler", "Continuer") != "Continuer") return null;
            }
            return lib.WithDeps(wanted, null, null).ToList();
        }

        void Toggle(Mod m)
        {
            if (busy || !GameClosedOrWarn()) return;
            if (lib.SessionRunning && Dlg.Ask(Owner, "Partie temporaire en cours", "Tes mods doivent être remis comme avant à la fin de la partie temporaire. Modifier quand même ?", "Annuler", "Modifier") != "Modifier") return;
            var active = lib.ActiveMods.Select(x => x.Id).ToList();
            if (!m.Active)
            {
                var wanted = ConfirmWanted(active.Concat(new[] { m.Id }).ToList(), m);
                if (wanted == null) return;
                var extra = wanted.Where(i => i != m.Id && !active.Contains(i)).Select(i => lib.Find(i).Name).ToList();
                Run("Activation de « " + m.Name + " »…", () => lib.ApplySet(wanted, false),
                    () => Toast("« " + m.Name + " » activé" + (extra.Count > 0 ? " (+ " + string.Join(", ", extra) + ")" : "")));
            }
            else
            {
                var remaining = active.Where(i => i != m.Id).ToList();
                var deps = lib.Dependants(m, remaining);
                if (deps.Count > 0)
                {
                    var c = Dlg.Ask(Owner, "D'autres mods en ont besoin", string.Join(", ", deps.Select(d => d.Name)) + " " + (deps.Count > 1 ? "ont" : "a") +
                        " besoin de « " + m.Name + " ». Sans lui, ils ne marcheront pas.", "Annuler", "Seulement celui-ci", "Les désactiver aussi");
                    if (c == null || c == "Annuler") return;
                    if (c == "Les désactiver aussi") remaining = remaining.Where(i => !deps.Any(d => d.Id == i)).ToList();
                }
                Run("Retrait de « " + m.Name + " »…", () => lib.ApplySet(remaining, false), () => Toast("« " + m.Name + " » retiré du jeu"));
            }
        }

        void ApplyPreset(Preset p)
        {
            if (busy || !GameClosedOrWarn()) return;
            var wanted = ConfirmWanted(p.ModIds.ToList(), null);
            if (wanted == null) return;
            Run("Application de « " + p.Name + " »…", () => lib.ApplySet(wanted, false), () => Toast("Preset « " + p.Name + " » appliqué"));
        }

        void SavePreset()
        {
            var tb = F<TextBox>("PresetName");
            var name = tb.Text.Trim();
            if (name.Length == 0) { tb.Focus(); return; }
            var ex = lib.D.Presets.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (ex != null && Dlg.Ask(Owner, "Remplacer « " + ex.Name + " » ?", "Un preset porte déjà ce nom.", "Annuler", "Remplacer") != "Remplacer") return;
            if (ex == null) { ex = new Preset { Name = name }; lib.D.Presets.Add(ex); }
            ex.ModIds = lib.ActiveMods.Select(m => m.Id).ToList();
            lib.Save();
            tb.Text = "";
            RenderPresets();
            Toast("Preset « " + name + " » enregistré (" + ex.ModIds.Count + " mods)");
        }

        // --------------------------------------------------------------- import

        void BrowseAndImport()
        {
            var d = new OpenFileDialog { Title = "Choisir un mod", Multiselect = true,
                Filter = "Mods GTA V|*.zip;*.rar;*.7z;*.asi;*.dll;*.cs;*.vb;*.ini;*.oiv|Tous les fichiers|*.*" };
            var dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            if (Directory.Exists(dl)) d.InitialDirectory = dl;
            if (d.ShowDialog(Owner) == true) Import(d.FileNames);
        }

        public void Import(IList<string> paths)
        {
            if (busy || paths == null || paths.Count == 0) return;
            if (locked) { Toast("Ferme d'abord l'ancien Garage"); return; }
            ImportResult res = null;
            Run("Ouverture de l'archive…", () => { res = Importer.Open(paths, lib); }, () =>
            {
                var dlg = new ImportDialog(Owner, res, lib);
                dlg.ShowDialog();
                if (dlg.Choice != "ok") { Importer.Cleanup(res); if (dlg.Choice == "oiv") Toast("Paquet ouvert dans OpenIV"); return; }
                var sel = dlg.Selected();
                var name = dlg.NameBox.Text.Trim();
                if (name.Length == 0) name = res.Name;
                if (sel.Count == 0 && res.Patches.Count == 0) { Importer.Cleanup(res); Dlg.Info(Owner, "Rien à ajouter", "Aucun fichier n'était coché."); return; }
                bool activate = dlg.ActivateNow.IsChecked == true;
                Mod added = null;
                Run("Ajout de « " + name + " »…", () => { added = lib.AddFromFiles(name, sel, "", res.Patches, res.Version); Importer.Cleanup(res); }, () =>
                {
                    Toast("« " + added.Name + " » ajouté à la bibliothèque");
                    ShowPage("PageMods");
                    if (activate) Dispatcher.BeginInvoke(new Action(() => Toggle(added)));
                });
            });
        }

        // --------------------------------------------------------------- jeu propre

        void AdoptFlow()
        {
            if (busy || unmanaged.Count == 0) return;
            var d = new AdoptDialog(Owner, unmanaged);
            d.ShowDialog();
            if (d.Choice != "ok") return;
            var groups = d.Groups();
            Run("Rangement…", () => lib.Adopt(groups), () => { Toast(groups.Count + " mod(s) rangé(s) dans ta bibliothèque"); ShowPage("PageMods"); CheckPacks(); });
        }

        /// Propose de confier à Garage la ligne dlclist.xml des packs DLC qui n'en ont pas.
        void CheckPacks()
        {
            List<Mod> packs;
            try { packs = lib.UnmanagedPackMods(); } catch { return; }
            if (packs.Count == 0 || Game.IsRunning()) return;
            var missing = new List<Mod>();
            try { missing = packs.Where(m => !lib.PackListed(m)).ToList(); } catch { return; }
            var msg = missing.Count > 0
                ? string.Join(", ", missing.Select(m => m.Name)) + (missing.Count > 1 ? " ne sont PAS déclarés" : " n'est PAS déclaré") + " dans dlclist.xml : le jeu ne le charge pas (ex. plus de flics si un mod de police compte dessus).\n\n"
                : "";
            msg += "Confier à Garage la ligne dlclist.xml de : " + string.Join(", ", packs.Select(m => m.Name)) + " ? Elle sera ajoutée quand le pack est actif et retirée quand il est désactivé (presets compris).";
            if (Dlg.Ask(Owner, missing.Count > 0 ? "Pack DLC non chargé par le jeu" : "Packs DLC à suivre", msg, "Plus tard", "Oui, les gérer") != "Oui, les gérer") return;
            Run("Mise à jour de dlclist.xml…", () => lib.RegisterPacks(packs), () => Toast("dlclist.xml : " + string.Join(", ", packs.Select(m => m.Name)) + " gérés par Garage"));
        }

        void MakeClean()
        {
            if (busy || !GameClosedOrWarn()) return;
            if (lib.SessionRunning) { Dlg.Info(Owner, "Partie temporaire en cours", "Attends la fin de la partie temporaire."); return; }
            var msg = "Tous les mods actifs sont retirés du jeu et gardés dans ta bibliothèque. Tu pourras les remettre d'un clic (ou avec un preset).";
            if (unmanaged.Count > 0) msg += "\n\nLes " + unmanaged.Count + " fichier(s) non rangé(s) seront d'abord rangés automatiquement.";
            var c = Dlg.Ask(Owner, "Rendre le jeu propre ?", msg, "Annuler", lib.ActiveMods.Any() || unmanaged.Count > 0 ? "Créer un preset puis nettoyer" : null, "Nettoyer");
            if (c == null || c == "Annuler") return;
            if (c == "Créer un preset puis nettoyer")
            {
                var n = Dlg.Prompt(Owner, "Sauvegarder ta config", "NOM DU PRESET", "Ma config " + DateTime.Now.ToString("dd/MM"));
                if (n == null) return;
                var keep = unmanaged.ToList();
                Run("Rangement…", () =>
                {
                    if (keep.Count > 0) lib.Adopt(Library.SuggestGroups(keep).GroupBy(kv => kv.Value).ToDictionary(g => g.Key, g => g.Select(kv => kv.Key).ToList()));
                    var p = lib.D.Presets.FirstOrDefault(x => x.Name == n);
                    if (p == null) { p = new Preset { Name = n }; lib.D.Presets.Add(p); }
                    p.ModIds = lib.ActiveMods.Select(m => m.Id).ToList();
                    lib.ApplySet(new string[0], false);
                }, () => Toast("Jeu propre — config gardée dans « " + n + " »"));
                return;
            }
            var all = unmanaged.ToList();
            Run("Nettoyage…", () =>
            {
                if (all.Count > 0) lib.Adopt(Library.SuggestGroups(all).GroupBy(kv => kv.Value).ToDictionary(g => g.Key, g => g.Select(kv => kv.Key).ToList()));
                lib.ApplySet(new string[0], false);
            }, () => Toast("Jeu propre : plus aucun mod dans le dossier du jeu"));
        }

        // --------------------------------------------------------------- lancement

        void Play()
        {
            if (busy || watch != 0) return;
            if (Game.IsRunning()) { Dlg.Info(Owner, "Déjà lancé", "GTA V est déjà ouvert."); return; }
            bool temp = F<CheckBox>("TempToggle").IsChecked == true;
            if (chosenPreset == null) { LaunchNow(); return; }
            var p = lib.D.Presets.FirstOrDefault(x => x.Name == chosenPreset);
            if (p == null) { chosenPreset = null; RenderLaunch(); return; }
            var wanted = ConfirmWanted(p.ModIds.ToList(), null);
            if (wanted == null) return;
            if (temp)
            {
                if (lib.SessionRunning) { Dlg.Info(Owner, "Partie temporaire en cours", "Une partie temporaire n'est pas encore terminée."); return; }
                Run("Préparation de la partie…", () => lib.StartSession(wanted, p.Name, false), LaunchNow);
            }
            else Run("Application de « " + p.Name + " »…", () => lib.ApplySet(wanted, false), LaunchNow);
        }

        void PlayOnline()
        {
            if (busy || watch != 0) return;
            if (Game.IsRunning()) { Dlg.Info(Owner, "Déjà lancé", "GTA V est déjà ouvert."); return; }
            var cl = Game.OnlineBlockers(lib.GameDir).Where(b => b == "commandline.txt").ToList();
            if (cl.Count > 0 && Dlg.Ask(Owner, "Attention à BattlEye", "commandline.txt contient -nobattleye : GTA Online refusera de se connecter. Retire cet argument du fichier avant de jouer en ligne.",
                "Annuler", "Lancer quand même") != "Lancer quand même") return;
            int act = lib.ActiveMods.Count();
            if (act == 0 && unmanaged.Count == 0) { LaunchNow(); return; }
            if (lib.SessionRunning) { Dlg.Info(Owner, "Partie temporaire en cours", "Une partie temporaire n'est pas encore terminée."); return; }
            var msg = "Garage retire les " + act + " mod(s) actif(s) le temps de la partie, puis les remet tout seul quand tu fermes le jeu.";
            if (unmanaged.Count > 0) msg += "\n\n" + unmanaged.Count + " fichier(s) posé(s) à la main seront d'abord rangés dans ta bibliothèque (ils reviendront aussi).";
            msg += "\n\nGarde Garage ouvert pendant la partie.";
            if (Dlg.Ask(Owner, "Jouer en ligne avec un jeu propre", msg, "Annuler", "Nettoyer et lancer") != "Nettoyer et lancer") return;
            var all = unmanaged.ToList();
            Run("Rangement des mods…", () =>
            {
                if (all.Count > 0) lib.Adopt(Library.SuggestGroups(all).GroupBy(kv => kv.Value).ToDictionary(g => g.Key, g => g.Select(kv => kv.Key).ToList()));
                lib.StartSession(new string[0], "GTA Online", false);
                if (lib.Unmanaged().Count > 0)
                {
                    // on remet les mods tout de suite : sinon ils resteraient retirés sans que rien ne les ramène
                    try { lib.EndSession(); } catch { }
                    throw new GarageException("Des fichiers moddés sont encore là, lancement annulé. Tes mods ont été remis.");
                }
            }, LaunchNow);
        }

        void LaunchNow()
        {
            if (!still) Saves.AutoBackup("Avant une partie");   // ne lève jamais d'erreur
            try { Game.Launch(lib.GameDir); }
            catch (Exception ex)
            {
                Dlg.Info(Owner, "Lancement impossible", ex.Message);
                if (lib.SessionRunning) EndSessionNow("Mods remis comme avant");
                return;
            }
            watch = 1; watchSince = DateTime.Now;
            watchTimer.Start();
            RenderLaunch();
        }

        void WatchTick()
        {
            bool running = Game.IsRunning();
            if (watch == 1)
            {
                if (running) { watch = 2; RenderLaunch(); }
                else if ((DateTime.Now - watchSince).TotalMinutes > 5)
                {
                    watch = 0; watchTimer.Stop(); RenderLaunch();
                    if (lib.SessionRunning && Dlg.Ask(Owner, "Le jeu ne s'est pas lancé ?", "GTA V n'est pas apparu depuis 5 minutes. Remettre tes mods comme avant ?", "Attendre encore", "Remettre mes mods") == "Remettre mes mods")
                        EndSessionNow("Mods remis comme avant");
                    else if (lib.SessionRunning) { watch = 1; watchSince = DateTime.Now; watchTimer.Start(); RenderLaunch(); }
                }
            }
            else if (watch == 2) { if (!running) { watch = 3; watchSince = DateTime.Now; } }
            else if (watch == 3)
            {
                if (running) { watch = 2; return; }
                if ((DateTime.Now - watchSince).TotalSeconds < 8) return;   // le launcher relance parfois le jeu
                watch = 0; watchTimer.Stop(); RenderLaunch();
                if (lib.SessionRunning) EndSessionNow("Partie terminée : tes mods sont revenus");
            }
        }

        void EndSessionNow(string msg)
        {
            Run("Remise en place de tes mods…", () => lib.EndSession(), () => Toast(msg));
        }

        void StartupChecks()
        {
            if (still || locked) return;
            if (!Game.IsGameDir(lib.GameDir))
            {
                Dlg.Info(Owner, "Où est GTA V ?", "Je n'ai pas trouvé le jeu automatiquement. Choisis le dossier qui contient GTA5.exe.");
                PickGameDir();
                return;
            }
            if (Game.IsRunning())
            {
                watch = 2; watchTimer.Start(); RenderLaunch();
                return;
            }
            if (lib.SessionRunning)
            {
                var c = Dlg.Ask(Owner, "Partie temporaire non terminée", "La dernière partie (« " + lib.D.Session.Label + " ») ne s'est pas terminée proprement. Remettre tes mods comme avant ?", "Garder l'état actuel", "Remettre mes mods");
                if (c == "Remettre mes mods") EndSessionNow("Mods remis comme avant");
                else if (c == "Garder l'état actuel") { lib.ForgetSession(); Refresh(); }
                return;
            }
            if (lib.D.Mods.Count == 0 && unmanaged.Count > 0)
            {
                if (Dlg.Ask(Owner, "Bienvenue dans Garage", "Ton jeu contient déjà " + unmanaged.Count + " fichier(s) moddé(s) posé(s) à la main.\n\nLes ranger dans ta bibliothèque maintenant ? Ils restent installés, mais tu pourras ensuite les activer ou les retirer d'un clic.",
                    "Plus tard", "Les ranger") == "Les ranger") AdoptFlow();
                return;
            }
            CheckPacks();
        }

        void PickGameDir()
        {
            var p = FolderPicker.Pick(Owner, "Dossier de GTA V (celui qui contient GTA5.exe)", lib.GameDir ?? @"C:\Program Files\Rockstar Games");
            if (p == null) return;
            if (!Game.IsGameDir(p)) { Dlg.Info(Owner, "Pas le bon dossier", "Ce dossier ne contient pas GTA5.exe."); return; }
            if (lib.ActiveMods.Any() && !string.Equals(p.TrimEnd('\\'), (lib.GameDir ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            { Dlg.Info(Owner, "Mods actifs", "Rends d'abord le jeu propre (onglet Jeu propre) avant de changer de dossier."); return; }
            lib.D.GameDir = p.TrimEnd('\\');
            lib.Save();
            Refresh();
        }

        // --------------------------------------------------------------- toast

        public void Toast(string text)
        {
            Shell.Current.Toast(text, "\uE804");
        }
    }
}
