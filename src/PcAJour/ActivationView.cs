using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyDashboard.PcAJourApp
{
    public class License { public string Name, Channel, State, Remaining, Partial; public bool Ok; }

    /// <summary>
    /// L'état réel des licences Windows et Office (lecture seule), la clé intégrée au BIOS, et la saisie d'une clé que l'on possède.
    /// Ne contourne aucune licence. (Repris du PC à Jour 1.1 de l'ami.)
    /// </summary>
    public static class Activation
    {
        public const string WindowsApp = "55c92734-d682-4d71-983e-d6ec3f16059f";
        public const string OfficeApp = "0ff1ce15-a989-479d-af46-f275c6370663";

        static string StateName(int s, out bool ok)
        {
            ok = s == 1;
            switch (s)
            {
                case 0: return "Non activé";
                case 1: return "Activé";
                case 2: case 3: return "Période de grâce";
                case 4: return "Non authentique";
                case 5: return "Notification";
                case 6: return "Période de grâce étendue";
                default: return "Inconnu";
            }
        }

        static string ChannelName(string c)
        {
            string u = c.ToUpperInvariant();
            if (u.StartsWith("RETAIL")) return "Licence commerce (clé achetée ou licence numérique)";
            if (u.StartsWith("OEM")) return "Licence OEM (fournie avec le PC)";
            if (u.StartsWith("VOLUME")) return "Licence en volume (entreprise ou école)";
            return c;
        }

        public static List<License> Query(string appId)
        {
            var res = new List<License>();
            using (var s = new ManagementObjectSearcher(@"root\cimv2",
                "SELECT Name,Description,LicenseStatus,PartialProductKey,GracePeriodRemaining FROM SoftwareLicensingProduct WHERE ApplicationId='" + appId + "' AND PartialProductKey IS NOT NULL"))
                foreach (ManagementObject o in s.Get())
                {
                    bool ok;
                    var l = new License { Name = Convert.ToString(o["Name"]), State = StateName(Convert.ToInt32(o["LicenseStatus"]), out ok), Ok = ok, Partial = Convert.ToString(o["PartialProductKey"]) };
                    var m = Regex.Match(Convert.ToString(o["Description"]) ?? "", @",\s*([\w\-]+)\s+channel", RegexOptions.IgnoreCase);
                    l.Channel = m.Success ? ChannelName(m.Groups[1].Value) : "";
                    long minutes = 0;
                    try { minutes = Convert.ToInt64(o["GracePeriodRemaining"]); } catch { }
                    if (minutes > 0 && !ok) l.Remaining = (minutes / 1440) + " jour(s) restant(s)";
                    res.Add(l);
                }
            return res;
        }

        public static string OemKey()
        {
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\cimv2", "SELECT OA3xOriginalProductKey FROM SoftwareLicensingService"))
                    foreach (ManagementObject o in s.Get()) { var k = Convert.ToString(o["OA3xOriginalProductKey"]); if (!string.IsNullOrWhiteSpace(k)) return k.Trim(); }
            }
            catch { }
            return null;
        }

        /// <summary>Processus administrateur : enregistre la clé dans Windows. Renvoie null si Windows l'accepte.</summary>
        public static string InstallKey(string key)
        {
            if (!SilentAdmin.KeyRx.IsMatch(key ?? "")) return "clé au mauvais format";
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\cimv2", "SELECT * FROM SoftwareLicensingService"))
                    foreach (ManagementObject o in s.Get())
                    {
                        o.InvokeMethod("InstallProductKey", new object[] { key });
                        o.InvokeMethod("RefreshLicenseStatus", new object[0]);
                    }
                return null;
            }
            catch (Exception e) { return "clé refusée par Windows (" + e.Message.Trim() + ")"; }
        }
    }

    /// <summary>L'écran « Activation » de PC à Jour.</summary>
    public class ActivationView : Grid
    {
        readonly bool demo;
        readonly StackPanel list = new StackPanel { Margin = new Thickness(0, 0, 10, 10) };
        readonly TextBlock bigText, subText;
        readonly TextBox keyBox = new TextBox { FontFamily = new FontFamily("Consolas"), FontSize = 14, MaxLength = 29, Width = 340, VerticalAlignment = VerticalAlignment.Center };
        bool loaded, busy;

        public ActivationView(bool demo)
        {
            this.demo = demo;
            keyBox.SetResourceReference(FrameworkElement.StyleProperty, "Field");
            keyBox.Tag = "XXXXX-XXXXX-XXXXX-XXXXX-XXXXX";
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());
            var sum = new StackPanel();
            var top = new DockPanel();
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(btns, Dock.Right);
            var refresh = Ui.Button("Ghost", Ui.IconLabel("", "Actualiser"), () => Load());
            refresh.Margin = new Thickness(0, 0, 10, 0);
            btns.Children.Add(refresh);
            btns.Children.Add(Ui.Button("Ghost", Ui.IconLabel("", "Paramètres d'activation"), () => Open("ms-settings:activation")));
            top.Children.Add(btns);
            var left = new StackPanel();
            bigText = Ui.Text("…", 20, FontWeights.Bold, "Text", new Thickness(0));
            subText = Ui.Text("État de tes licences Windows et Office. Lecture seule : rien n'est modifié sans ton clic.", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 3, 0, 0));
            subText.TextWrapping = TextWrapping.Wrap;
            left.Children.Add(bigText); left.Children.Add(subText);
            top.Children.Add(left);
            sum.Children.Add(top);
            var card = Ui.Card(sum, new Thickness(20, 16, 20, 14));
            card.Margin = new Thickness(0, 0, 0, 6);
            Children.Add(card);
            var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, -10, 0) };
            SetRow(scroll, 1);
            Children.Add(scroll);
        }

        public void Shown() { if (!loaded) Load(); }

        void Load()
        {
            if (busy) return;
            loaded = true;
            if (demo)
            {
                Render(new List<License> { new License { Name = "Windows(R), Professional edition", Channel = "Licence commerce (clé achetée ou licence numérique)", Partial = "3V66T", State = "Activé", Ok = true } },
                       new List<License>(), "XXXXX-XXXXX-XXXXX-XXXXX-7B4KQ", null);
                return;
            }
            busy = true;
            bigText.Text = "Lecture des licences…";
            List<License> win = null, office = null;
            string oem = null;
            Task.Run(() => { win = Activation.Query(Activation.WindowsApp); try { office = Activation.Query(Activation.OfficeApp); } catch { office = new List<License>(); } oem = Activation.OemKey(); })
                .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    busy = false;
                    Render(win, office, oem, t.IsFaulted ? t.Exception.GetBaseException().Message : null);
                })));
        }

        void Header(string text) { list.Children.Add(Ui.Text(text, 11.5, FontWeights.SemiBold, "FaintText", new Thickness(4, 16, 0, 8))); }

        static UIElement Sep(UIElement child, bool separator)
        {
            if (!separator) return child;
            var b = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = child };
            b.SetResourceReference(Border.BorderBrushProperty, "Line");
            return b;
        }

        void Render(List<License> win, List<License> office, string oem, string error)
        {
            list.Children.Clear();
            if (error != null) { bigText.Text = "Lecture impossible"; subText.Text = error; return; }
            bool ok = win != null && win.Count > 0 && win.All(l => l.Ok);
            bigText.Text = ok ? "Windows est activé" : "Windows n'est pas activé";
            subText.Text = ok ? "Tout est en règle. Rien à faire." : "Si tu as une clé, saisis-la plus bas ; si le PC en a une dans le BIOS, elle est affichée.";

            Licenses("WINDOWS", win, "Aucune licence Windows détectée.");
            Licenses("OFFICE", office, "Office n'est pas installé, ou n'utilise pas ce système de licence.");

            Header("CLÉ INTÉGRÉE AU PC (BIOS)");
            var inner = new StackPanel();
            if (string.IsNullOrWhiteSpace(oem))
                inner.Children.Add(Wrap(Ui.Text("Aucune clé dans le BIOS : le PC n'en avait pas à l'origine, ou la licence est numérique (liée à ton compte Microsoft).", 12.5, FontWeights.Normal, "SubText", new Thickness(0))));
            else
            {
                var line = new DockPanel();
                var copy = Ui.Button("Ghost", Ui.IconLabel("", "Copier"), () => { try { Clipboard.SetText(oem); Shell.Current.Toast("Clé copiée", ""); } catch { } });
                DockPanel.SetDock(copy, Dock.Right);
                line.Children.Add(copy);
                var k = Ui.Text(oem, 15, FontWeights.SemiBold, "Text", new Thickness(0)); k.FontFamily = new FontFamily("Consolas"); k.VerticalAlignment = VerticalAlignment.Center;
                line.Children.Add(k);
                inner.Children.Add(line);
                inner.Children.Add(Wrap(Ui.Text("La clé d'origine du PC, gravée par le fabricant. Utile pour réinstaller Windows sur ce PC.", 12, FontWeights.Normal, "FaintText", new Thickness(0, 6, 0, 0))));
            }
            list.Children.Add(Ui.Card(inner, new Thickness(16, 12, 16, 12)));

            Header("SAISIR UNE CLÉ QUE TU POSSÈDES");
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(keyBox);
            var apply = Ui.Button("Primary", Ui.IconLabel("", "Appliquer la clé"), ApplyKey);
            apply.Margin = new Thickness(10, 0, 0, 0);
            row.Children.Add(apply);
            var kc = new StackPanel();
            kc.Children.Add(row);
            kc.Children.Add(Wrap(Ui.Text("Format : XXXXX-XXXXX-XXXXX-XXXXX-XXXXX. Windows demande ton accord pour l'enregistrer.", 12, FontWeights.Normal, "FaintText", new Thickness(0, 8, 0, 0))));
            list.Children.Add(Ui.Card(kc, new Thickness(16, 12, 16, 12)));
        }

        static TextBlock Wrap(TextBlock t) { t.TextWrapping = TextWrapping.Wrap; return t; }

        void Licenses(string title, List<License> items, string empty)
        {
            Header(title);
            var inner = new StackPanel();
            if (items == null || items.Count == 0)
            {
                list.Children.Add(Ui.Card(Wrap(Ui.Text(empty, 12.5, FontWeights.Normal, "SubText", new Thickness(0))), new Thickness(16, 12, 16, 12)));
                return;
            }
            for (int i = 0; i < items.Count; i++)
            {
                var l = items[i];
                var g = new DockPanel { Margin = new Thickness(16, 11, 16, 11) };
                var c = l.Ok ? Modules.C("#34D399") : Modules.C("#FB923C");
                var pill = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 2, 8, 3), VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(Ui.Alpha(c, 0x26)),
                    Child = new TextBlock { Text = l.State + (l.Remaining != null ? " · " + l.Remaining : ""), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(c) } };
                DockPanel.SetDock(pill, Dock.Right);
                g.Children.Add(pill);
                var mid = new StackPanel();
                mid.Children.Add(Ui.Text(l.Name, 14, FontWeights.SemiBold, "Text", new Thickness(0)));
                mid.Children.Add(Ui.Text((l.Channel != "" ? l.Channel : "Type de licence inconnu") + "  ·  clé se terminant par " + l.Partial, 12, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0)));
                g.Children.Add(mid);
                inner.Children.Add(Sep(g, i > 0));
            }
            list.Children.Add(Ui.Card(inner, new Thickness(0)));
        }

        async void ApplyKey()
        {
            string key = (keyBox.Text ?? "").Trim().ToUpperInvariant();
            if (!SilentAdmin.KeyRx.IsMatch(key))
            {
                MessageBox.Show(Window.GetWindow(this), "Clé invalide : 5 groupes de 5 lettres ou chiffres séparés par des tirets.", "PC à Jour", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (MessageBox.Show(Window.GetWindow(this), "Enregistrer cette clé dans Windows ?\n\nWindows va demander ton accord. Si la clé n'est pas faite pour ton édition de Windows, elle sera refusée et rien ne change.",
                    "PC à Jour : activation", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
            if (demo) return;
            string err = await Task.Run(() => SilentAdmin.Elevate(new[] { "key=" + key }));
            keyBox.Text = "";
            if (err == null) Shell.Current.Toast("Clé enregistrée : regarde l'état de Windows", "");
            else MessageBox.Show(Window.GetWindow(this), "La clé n'a pas été enregistrée : " + err, "PC à Jour", MessageBoxButton.OK, MessageBoxImage.Information);
            Load();
        }

        static void Open(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
        }
    }
}
