using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.FichiersApp
{
    /// <summary>Onglet « Rechercher » : retrouver un fichier sur tous les disques en tapant une partie de son nom.</summary>
    public partial class FichiersPage
    {
        Grid searchView;
        TextBox searchBox;
        ListBox results;
        TextBlock searchStatus, indexInfo;
        StackPanel drivesPanel;
        Border drivesCard;
        string searchKind = "", searchSort = "pertinence";
        readonly DispatcherTimer searchDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        CancellationTokenSource searchCts;
        FileIndex demoIndex;
        bool searchHooked;
        string shownFor;   // texte auquel correspond la liste affichée (null : aucune)
        /// <summary>Vrai si la liste affichée est bien celle du texte tapé (pas de recherche en attente ou en cours).</summary>
        bool ResultsFresh { get { return !searchDebounce.IsEnabled && shownFor != null && shownFor == searchBox.Text; } }

        const string ListXaml = @"
<ListBox xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
         Background='Transparent' BorderThickness='0' Padding='0' ScrollViewer.HorizontalScrollBarVisibility='Disabled'
         VirtualizingStackPanel.IsVirtualizing='True' VirtualizingStackPanel.VirtualizationMode='Recycling'>
  <ListBox.Template>
    <ControlTemplate TargetType='ListBox'><ScrollViewer Focusable='False'><ItemsPresenter/></ScrollViewer></ControlTemplate>
  </ListBox.Template>
  <ListBox.ItemContainerStyle>
    <Style TargetType='ListBoxItem'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/>
      <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='ListBoxItem'>
            <Border x:Name='bd' Background='Transparent' CornerRadius='9' Padding='12,6' Margin='0,0,0,2' BorderThickness='1' BorderBrush='Transparent'>
              <ContentPresenter/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='Background' Value='#0DFFFFFF'/></Trigger>
              <Trigger Property='IsSelected' Value='True'>
                <Setter TargetName='bd' Property='Background' Value='{DynamicResource AccentSoft}'/>
                <Setter TargetName='bd' Property='BorderBrush' Value='{DynamicResource AccentSolid}'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
  </ListBox.ItemContainerStyle>
  <ListBox.ItemTemplate>
    <DataTemplate>
      <Grid>
        <Grid.ColumnDefinitions><ColumnDefinition Width='28'/><ColumnDefinition Width='*'/><ColumnDefinition Width='86'/><ColumnDefinition Width='120'/></Grid.ColumnDefinitions>
        <TextBlock Text='{Binding Glyph}' FontFamily='{DynamicResource Glyph}' FontSize='15' Foreground='#EAB308' VerticalAlignment='Center'/>
        <StackPanel Grid.Column='1' Margin='0,0,10,0'>
          <TextBlock Text='{Binding Name}' FontSize='13' FontWeight='SemiBold' TextTrimming='CharacterEllipsis'/>
          <TextBlock Text='{Binding Folder}' FontSize='11' Foreground='{DynamicResource FaintText}' TextTrimming='CharacterEllipsis'/>
        </StackPanel>
        <TextBlock Grid.Column='2' Text='{Binding SizeText}' FontSize='12' Foreground='{DynamicResource SubText}' TextAlignment='Right' VerticalAlignment='Center' Margin='0,0,14,0'/>
        <TextBlock Grid.Column='3' Text='{Binding DateText}' FontSize='12' Foreground='{DynamicResource FaintText}' TextAlignment='Right' VerticalAlignment='Center'/>
      </Grid>
    </DataTemplate>
  </ListBox.ItemTemplate>
</ListBox>";

        void BuildSearch()
        {
            searchView = new Grid { Margin = new Thickness(0, 0, 10, 14), Visibility = Visibility.Collapsed };
            for (int i = 0; i < 4; i++) searchView.RowDefinitions.Add(new RowDefinition { Height = i == 3 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });

            // champ de recherche
            var top = new DockPanel();
            searchBox = new TextBox { FontSize = 15 };
            searchBox.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            searchBox.Height = 44;
            searchBox.ToolTip = "Une partie du nom (plusieurs mots = tous présents). *.mp4 ou ext:mp4;mkv pour un type. Pas besoin des accents ni des majuscules.";
            searchBox.TextChanged += (s, e) => { searchDebounce.Stop(); searchDebounce.Start(); };
            searchBox.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Down && results.Items.Count > 0) { results.SelectedIndex = 0; var it = results.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem; if (it != null) it.Focus(); e.Handled = true; }
                else if (e.Key == Key.Enter)
                {
                    // la liste affichée doit être celle du texte tapé : sinon Entrée ouvrirait un résultat de la recherche d'avant
                    if (results.Items.Count > 0 && ResultsFresh) OpenFound(results.Items[0] as FoundItem, false);
                    e.Handled = true;
                }
            };
            top.Children.Add(searchBox);
            Grid.SetRow(top, 0); searchView.Children.Add(top);

            // filtres et tri
            var filters = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var sorts = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            foreach (var k in new[] { new[] { "pertinence", "Pertinents" }, new[] { "recent", "Récents" }, new[] { "taille", "Gros" }, new[] { "nom", "Nom" } })
            {
                var rb = new RadioButton { Content = k[1], GroupName = "fichiers-sort", IsChecked = k[0] == "pertinence", Margin = new Thickness(8, 0, 0, 0) };
                rb.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
                var v = k[0];
                rb.Checked += (s, e) => { searchSort = v; RunSearch(); };
                sorts.Children.Add(rb);
            }
            DockPanel.SetDock(sorts, Dock.Right); filters.Children.Add(sorts);
            var kinds = new WrapPanel();
            foreach (var k in new[] { new[] { "", "Tout" }, new[] { "f", "Fichiers" }, new[] { "d", "Dossiers" } })
            {
                var rb = new RadioButton { Content = k[1], GroupName = "fichiers-kind", IsChecked = k[0] == "", Margin = new Thickness(0, 0, 8, 0) };
                rb.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
                var v = k[0];
                rb.Checked += (s, e) => { searchKind = v; RunSearch(); };
                kinds.Children.Add(rb);
            }
            filters.Children.Add(kinds);
            Grid.SetRow(filters, 1); searchView.Children.Add(filters);

            // état + disques
            var info = new StackPanel { Margin = new Thickness(2, 10, 0, 6) };
            var line = new DockPanel();
            var drivesBtn = Ui.Button("Link", Ui.IconLabel("\uEDA2", "Disques à fouiller"), () => { drivesCard.Visibility = drivesCard.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; if (drivesCard.Visibility == Visibility.Visible) FillDrives(); });
            DockPanel.SetDock(drivesBtn, Dock.Right); line.Children.Add(drivesBtn);
            searchStatus = Ui.Text("", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0));
            searchStatus.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(searchStatus);
            info.Children.Add(line);
            indexInfo = Ui.Text("", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0));
            indexInfo.TextWrapping = TextWrapping.Wrap;
            info.Children.Add(indexInfo);
            drivesPanel = new StackPanel();
            drivesCard = Ui.Card(drivesPanel, new Thickness(18, 14, 18, 14));
            drivesCard.Margin = new Thickness(0, 10, 0, 0);
            drivesCard.Visibility = Visibility.Collapsed;
            info.Children.Add(drivesCard);
            Grid.SetRow(info, 2); searchView.Children.Add(info);

            // résultats
            results = (ListBox)XamlReader.Parse(ListXaml);
            results.MouseDoubleClick += (s, e) => { var f = results.SelectedItem as FoundItem; if (f != null) OpenFound(f, false); };
            results.KeyDown += (s, e) =>
            {
                var f = results.SelectedItem as FoundItem; if (f == null) return;
                if (e.Key == Key.Enter) { OpenFound(f, Keyboard.Modifiers == ModifierKeys.Control); e.Handled = true; }
                else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control) { CopyPath(f); e.Handled = true; }
            };
            var menu = new ContextMenu();
            Action<string, Action<FoundItem>> mi = (text, act) =>
            {
                var m = new MenuItem { Header = text };
                m.Click += (s, e) => { var f = results.SelectedItem as FoundItem; if (f != null) act(f); };
                menu.Items.Add(m);
            };
            mi("Ouvrir", f => OpenFound(f, false));
            mi("Afficher dans le dossier   (Ctrl+Entrée)", f => OpenFound(f, true));
            mi("Copier le chemin   (Ctrl+C)", CopyPath);
            results.ContextMenu = menu;
            Grid.SetRow(results, 3); searchView.Children.Add(results);

            searchDebounce.Tick += (s, e) => { searchDebounce.Stop(); RunSearch(); };
        }

        void OpenFound(FoundItem f, bool inFolder)
        {
            if (f == null || still) return;
            try
            {
                if (inFolder || !(f.IsDir ? Directory.Exists(f.Path) : File.Exists(f.Path)))
                {
                    if (File.Exists(f.Path) || Directory.Exists(f.Path)) Process.Start("explorer.exe", "/select,\"" + f.Path + "\"");
                    else if (Directory.Exists(f.Folder)) Process.Start("explorer.exe", "\"" + f.Folder + "\"");
                    else searchStatus.Text = "Cet élément n'existe plus.";
                }
                else Process.Start(new ProcessStartInfo(f.Path) { UseShellExecute = true });
            }
            catch (Exception ex) { searchStatus.Text = "Ouverture impossible : " + ex.Message; }
        }

        void CopyPath(FoundItem f)
        {
            try { Clipboard.SetText(f.Path); searchStatus.Text = "Chemin copié : " + f.Path; } catch { }
        }

        /// <summary>À l'ouverture de l'onglet : charge l'index (ou le construit la première fois).</summary>
        void EnterSearch()
        {
            if (!still && !searchHooked)
            {
                searchHooked = true;
                Search.Changed += () => Dispatcher.BeginInvoke(new Action(() => { UpdateIndexInfo(); if (Search.Index != null && !Search.Building) RunSearch(); }));
                Search.Ensure();
            }
            UpdateIndexInfo();
            Dispatcher.BeginInvoke(new Action(() => { searchBox.Focus(); Keyboard.Focus(searchBox); }), DispatcherPriority.Input);
        }

        FileIndex CurrentIndex { get { return still ? demoIndex : Search.Index; } }

        void UpdateIndexInfo()
        {
            var ix = CurrentIndex;
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            string s;
            if (ix == null) s = Search.Building ? Search.Progress + " La première lecture prend une à quelques minutes ; ensuite, c'est instantané." : "Index pas encore prêt.";
            else
            {
                s = ix.Count.ToString("N0", fr) + " fichiers et dossiers sur " + string.Join(", ", ix.Roots) + ", lus le " + ix.Built.ToString("dd/MM 'à' HH'h'mm", fr)
                    + " et tenus à jour pendant que MyDashboard est ouvert.";
                if (Search.Building) s = Search.Progress + " (en attendant, l'ancien index sert)  ·  " + s;
            }
            indexInfo.Text = s;
            if (searchBox.Text.Trim().Length == 0) searchStatus.Text = ix == null ? "" : "Tape une partie du nom : les résultats tombent à chaque lettre.";
        }

        void RunSearch()
        {
            var ix = CurrentIndex;
            if (searchCts != null) searchCts.Cancel();
            var text = searchBox.Text;
            if (ix == null || text.Trim().Length == 0) { results.ItemsSource = null; shownFor = null; UpdateIndexInfo(); return; }
            var cts = searchCts = new CancellationTokenSource();
            string kind = searchKind, sort = searchSort;
            var sw = Stopwatch.StartNew();
            if (still)
            {
                int tot; var dl = Search.Run(ix, text, kind, sort, 500, out tot, cts.Token);
                results.ItemsSource = dl; shownFor = text;
                searchStatus.Text = tot + " résultats  ·  2 ms";
                results.SelectedIndex = 0;
                return;
            }
            Task.Run(() => { int total; var l = Search.Run(ix, text, kind, sort, 500, out total, cts.Token); return Tuple.Create(l, total); }, cts.Token)
                .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (cts.IsCancellationRequested || t.IsCanceled) return;
                    if (t.IsFaulted) { searchStatus.Text = "Recherche impossible : " + t.Exception.InnerException.Message; return; }
                    var fr = CultureInfo.GetCultureInfo("fr-FR");
                    results.ItemsSource = t.Result.Item1; shownFor = text;
                    int total = t.Result.Item2;
                    searchStatus.Text = (total == 0 ? "Aucun résultat" : total.ToString("N0", fr) + " résultat" + (total > 1 ? "s" : "") + (total > 500 ? " (les 500 premiers affichés : précise ta recherche)" : ""))
                        + "  ·  " + Math.Max(1, sw.ElapsedMilliseconds) + " ms";
                })));
        }

        void FillDrives()
        {
            drivesPanel.Children.Clear();
            drivesPanel.Children.Add(Ui.Text("Disques à fouiller", 14, FontWeights.SemiBold, "Text", new Thickness(0, 0, 0, 4)));
            var note = Ui.Text("Seuls les noms sont lus, pas le contenu des fichiers. Un disque jugé en mauvais état dans « Santé des disques » n'est pas fouillé tant que tu ne le coches pas, pour ne pas le fatiguer.", 12, FontWeights.Normal, "FaintText", new Thickness(0, 0, 0, 8));
            note.TextWrapping = TextWrapping.Wrap;
            drivesPanel.Children.Add(note);
            var host = new StackPanel();
            drivesPanel.Children.Add(host);
            host.Children.Add(Ui.Text("Recherche des disques…", 12, FontWeights.Normal, "SubText", new Thickness(0)));
            Action<HashSet<string>, List<string[]>> show = (sick, all) =>
                {
                    host.Children.Clear();
                    var chosen = still ? new List<string> { "C:", "E:", "F:" } : Search.ChosenDrives(sick);
                    var boxes = new List<KeyValuePair<string, CheckBox>>();
                    foreach (var d in all)
                    {
                        var cb = Ui.Toggle(d[1] + (d[2] == "malade" ? "   (en mauvais état : à éviter)" : ""), chosen.Contains(d[0]), v => { });
                        cb.Margin = new Thickness(0, 6, 0, 0); cb.HorizontalAlignment = HorizontalAlignment.Left;
                        if (d[2] == "malade") cb.Foreground = new SolidColorBrush(Amber);
                        host.Children.Add(cb);
                        boxes.Add(new KeyValuePair<string, CheckBox>(d[0], cb));
                    }
                    var go = Ui.Button("Primary", Ui.IconLabel("\uE72C", "Relire maintenant"), () =>
                    {
                        if (still) return;
                        var pick = boxes.Where(b => b.Value.IsChecked == true).Select(b => b.Key).ToList();
                        if (pick.Count == 0) return;
                        var p = Search.Settings(); p.Drives = pick; Search.SaveSettings(p);
                        Search.Rebuild(pick);
                        drivesCard.Visibility = Visibility.Collapsed;
                    });
                    go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 12, 0, 0);
                    host.Children.Add(go);
                };
            if (still) { show(new HashSet<string> { "D:" }, DemoDrives()); return; }
            Task.Run(() => { var sick = Search.SickDrives(); return Tuple.Create(sick, Search.FixedDrives(sick)); })
                .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => { if (!t.IsFaulted) show(t.Result.Item1, t.Result.Item2); })));
        }

        static List<string[]> DemoDrives()
        {
            return new List<string[]> { new[] { "C:", "C: Windows", "" }, new[] { "D:", "D: Données", "malade" }, new[] { "E:", "E: Samsung", "" }, new[] { "F:", "F: Projets", "" } };
        }

        /// <summary>Démonstration (rendu hors écran) : un faux index et une recherche tapée.</summary>
        void DemoSearch(bool drives)
        {
            var files = new List<KeyValuePair<string, long>>();
            string[] names = { @"C:\Users\Toi\Documents\Factures\facture EDF mars 2026.pdf", @"C:\Users\Toi\Documents\Factures\facture Free décembre.pdf", @"C:\Users\Toi\Téléchargements\Facture_Amazon_408-1123.pdf",
                @"F:\Compta\2025\factures.xlsx", @"E:\Sauvegardes\Documents\Factures\facture EDF janvier 2025.pdf", @"C:\Users\Toi\Documents\Factures", @"F:\Compta\2025\Factures fournisseurs",
                @"C:\Users\Toi\Images\vacances.jpg", @"C:\Windows\System32\notepad.exe", @"F:\Compta\2025\relevé.pdf" };
            long[] sizes = { 184000, 96000, 241000, 58000, 177000, -1, -1, 3400000, 360000, 90000 };
            for (int i = 0; i < names.Length; i++) files.Add(new KeyValuePair<string, long>(names[i], sizes[i]));
            for (int i = 0; i < 2000; i++) files.Add(new KeyValuePair<string, long>(@"C:\Program Files\Jeu\data\pack" + i + ".bin", 1000 + i));
            demoIndex = FileIndex.FromPaths(files, new DateTime(2026, 12, 9, 8, 30, 0));
            SetTab(3);
            searchBox.Text = "facture";
            RunSearch();
            if (drives) { drivesCard.Visibility = Visibility.Visible; FillDrives(); }
        }
    }
}
