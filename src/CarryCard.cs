using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyDashboard
{
    /// <summary>Carte « Réglages à emporter » de la page Réglages : enregistrer un fichier, ou en remettre un.</summary>
    public class CarryCard : StackPanel
    {
        readonly StackPanel panel;
        readonly TextBlock status;
        readonly Dictionary<string, CheckBox> ticks = new Dictionary<string, CheckBox>();
        Carry.Package pending;

        public CarryCard()
        {
            var t = Ui.Text("Un seul fichier avec tes réglages, à garder de côté ou à remettre sur un autre PC (ou celui d'un ami). Jamais de mot de passe : "
                + "le Coffre-fort, les identités de Masque et la connexion Discord n'y vont pas.", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 0, 0, 14));
            t.TextWrapping = TextWrapping.Wrap;
            Children.Add(t);
            var row = new WrapPanel();
            var exp = Ui.Button("Ghost", Ui.IconLabel("\uE74E", "Enregistrer mes réglages"), () => ShowExport()); exp.Margin = new Thickness(0, 0, 10, 0);
            var imp = Ui.Button("Ghost", Ui.IconLabel("\uE8B5", "Remettre des réglages"), PickImport);
            row.Children.Add(exp); row.Children.Add(imp);
            Children.Add(row);
            panel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            Children.Add(panel);
            status = Ui.Text("", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 10, 0, 0)); status.TextWrapping = TextWrapping.Wrap;
            status.Visibility = Visibility.Collapsed;
            Children.Add(status);
        }

        void Say(string text, bool bad = false)
        {
            status.Text = text; status.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
            if (bad) status.Foreground = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71)); else status.SetResourceReference(TextBlock.ForegroundProperty, "SubText");
        }

        void Choices(IEnumerable<Carry.Part> parts, string title)
        {
            panel.Children.Clear(); ticks.Clear();
            var box = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12, 16, 14), Margin = new Thickness(0, 10, 0, 0), BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromArgb(0x0A, 255, 255, 255)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x1C, 255, 255, 255)) };
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text(title, 13, FontWeights.SemiBold, "Text", new Thickness(0, 0, 0, 10)));
            foreach (var p in parts)
            {
                var g = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                var cb = new CheckBox { IsChecked = true, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 10, 0) };
                cb.SetResourceReference(FrameworkElement.StyleProperty, "Tick");
                ticks[p.Id] = cb;
                g.Children.Add(cb);
                var tx = new StackPanel();
                tx.Children.Add(Ui.Text(p.Label, 13, FontWeights.SemiBold, "Text", new Thickness(0)));
                var b = Ui.Text(p.Blurb, 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)); b.TextWrapping = TextWrapping.Wrap;
                tx.Children.Add(b);
                Grid.SetColumn(tx, 1); g.Children.Add(tx);
                sp.Children.Add(g);
            }
            box.Child = sp;
            panel.Children.Add(box);
        }

        List<string> Chosen { get { return ticks.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList(); } }

        // ------------------------------------------------------------------- enregistrer
        public void ShowExport()
        {
            Say("");
            var parts = Carry.Available();
            if (parts.Count == 0) { panel.Children.Clear(); Say("Rien à emporter pour l'instant : tes réglages sont encore ceux d'origine."); return; }
            Choices(parts, "Ce qui part dans le fichier");
            var go = Ui.Button("Primary", "Enregistrer le fichier…", DoExport); go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 12, 0, 0);
            panel.Children.Add(go);
        }

        void DoExport()
        {
            var ids = Chosen;
            if (ids.Count == 0) { Say("Coche au moins une ligne.", true); return; }
            if (Shell.Current.Still) return;
            var dlg = new Microsoft.Win32.SaveFileDialog { FileName = Carry.SuggestedName(), DefaultExt = Carry.Ext, Filter = "Réglages MyDashboard (*" + Carry.Ext + ")|*" + Carry.Ext,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
            if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
            try
            {
                int n = Carry.Export(dlg.FileName, ids);
                panel.Children.Clear();
                Say("Enregistré : " + n + " fichier" + (n > 1 ? "s" : "") + " de réglages dans « " + Path.GetFileName(dlg.FileName) + " ». Garde-le sur une clé USB ou dans le cloud, puis « Remettre des réglages » sur l'autre PC.");
            }
            catch (Exception ex) { Say("Impossible d'enregistrer : " + ex.Message, true); }
        }

        // ------------------------------------------------------------------- remettre
        void PickImport()
        {
            Say("");
            if (Shell.Current.Still) return;
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Réglages MyDashboard (*" + Carry.Ext + ")|*" + Carry.Ext + "|Tous les fichiers|*.*",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
            if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
            try { ShowImport(Carry.Read(dlg.FileName)); }
            catch (Exception ex) { panel.Children.Clear(); Say(ex.Message, true); }
        }

        public void ShowImport(Carry.Package pack)
        {
            pending = pack;
            Say("");
            var when = pack.Made == DateTime.MinValue ? "" : " du " + pack.Made.ToLocalTime().ToString("dd/MM/yyyy 'à' HH'h'mm");
            Choices(pack.Present, "Fichier" + when + (pack.Version.Length > 0 ? " (MyDashboard " + pack.Version + ")" : "") + " : ce que tu veux remettre");
            var note = Ui.Text("Les réglages cochés remplacent ceux d'ici (l'ancienne version de chaque fichier est gardée en copie de secours). La taille de la fenêtre reste celle de ce PC. "
                + "MyDashboard redémarre pour les remettre.", 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 10, 0, 0));
            note.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(note);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            var go = Ui.Button("Primary", "Remettre et redémarrer", DoImport); go.Margin = new Thickness(0, 0, 10, 0);
            row.Children.Add(go);
            row.Children.Add(Ui.Button("Ghost", "Annuler", () => { pending = null; panel.Children.Clear(); }));
            panel.Children.Add(row);
        }

        void DoImport()
        {
            var ids = Chosen;
            if (pending == null) return;
            if (ids.Count == 0) { Say("Coche au moins une ligne.", true); return; }
            if (Shell.Current.Still) return;
            try { Carry.Schedule(pending, ids); }
            catch (Exception ex) { Say("Impossible : " + ex.Message, true); return; }
            Shell.Current.RestartFresh();
        }
    }
}
