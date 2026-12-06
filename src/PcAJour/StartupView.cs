using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyDashboard.PcAJourApp
{
    /// <summary>L'écran « Démarrage » de PC à Jour : ce qui se lance avec Windows, avec un conseil, coupé / remis d'un clic.</summary>
    public class StartupView : Grid
    {
        readonly bool demo;
        readonly StackPanel list = new StackPanel { Margin = new Thickness(0, 0, 10, 10) };
        readonly TextBlock bigText, subText, noteText;
        readonly Button bulkBtn, refreshBtn;
        readonly TextBlock bulkText;
        List<StartupEntry> entries = new List<StartupEntry>();
        readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        bool loaded, busy;

        public bool Busy { get { return busy; } }

        public StartupView(bool demo)
        {
            this.demo = demo;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());

            var sum = new StackPanel();
            var top = new DockPanel();
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(btns, Dock.Right);
            refreshBtn = Ui.Button("Ghost", Ui.IconLabel("\uE72C", "Actualiser"), () => Load());
            refreshBtn.Margin = new Thickness(0, 0, 10, 0);
            btns.Children.Add(refreshBtn);
            var biosBtn = Ui.Button("Ghost", Ui.IconLabel("", "BIOS"), RebootToFirmware);
            biosBtn.Margin = new Thickness(0, 0, 10, 0);
            biosBtn.ToolTip = "Redémarre le PC directement dans l'écran du BIOS / UEFI (TPM, Secure Boot, XMP, ordre de démarrage…)";
            btns.Children.Add(biosBtn);
            bulkText = new TextBlock { Text = "Couper ceux qui peuvent attendre" };
            var bl = new StackPanel { Orientation = Orientation.Horizontal };
            var bg = Ui.Icon("\uE7E8", 13); bg.Foreground = Brushes.White; bg.Margin = new Thickness(0, 1, 9, 0);
            bl.Children.Add(bg); bl.Children.Add(bulkText);
            bulkBtn = Ui.Button("Primary", bl, CutOptional);
            bulkBtn.ToolTip = "Désactive au démarrage les lanceurs, messageries, mises à jour en fond… Tu pourras les ouvrir toi-même quand tu veux.";
            btns.Children.Add(bulkBtn);
            top.Children.Add(btns);
            var left = new StackPanel();
            bigText = Ui.Text("…", 20, FontWeights.Bold, "Text", new Thickness(0));
            subText = Ui.Text("", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 3, 0, 0));
            subText.TextWrapping = TextWrapping.Wrap;
            left.Children.Add(bigText); left.Children.Add(subText);
            top.Children.Add(left);
            sum.Children.Add(top);
            noteText = Ui.Text("Rien n'est supprimé ni fermé : c'est le même interrupteur que dans le Gestionnaire des tâches, et ça compte au prochain démarrage. Tu peux tout remettre d'un clic.",
                12, FontWeights.Normal, "FaintText", new Thickness(0, 10, 0, 0));
            noteText.TextWrapping = TextWrapping.Wrap;
            sum.Children.Add(noteText);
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
            if (demo) { entries = Demo(); Render(); return; }
            busy = true;
            bigText.Text = "Lecture…"; refreshBtn.IsEnabled = false; bulkBtn.IsEnabled = false;
            Task.Run(() => Startup.List()).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                busy = false; refreshBtn.IsEnabled = true;
                entries = t.IsFaulted ? new List<StartupEntry>() : t.Result;
                if (t.IsFaulted) subText.Text = "Lecture impossible : " + t.Exception.GetBaseException().Message;
                Render();
            })));
        }

        // =============================================================== affichage

        void Render()
        {
            list.Children.Clear();
            var on = entries.Where(e => e.Enabled).ToList();
            var off = entries.Where(e => !e.Enabled).ToList();
            int opt = on.Count(e => e.Advice == StartAdvice.Optional);
            int keep = on.Count(e => e.Advice == StartAdvice.Keep);
            int unk = on.Count(e => e.Advice == StartAdvice.Unknown);
            bigText.Text = on.Count == 0 ? "Rien ne se lance avec Windows" : on.Count + " programme" + (on.Count > 1 ? "s se lancent" : " se lance") + " avec Windows";
            var parts = new List<string>();
            if (opt > 0) parts.Add(opt + " peu" + (opt > 1 ? "vent" : "t") + " attendre");
            if (keep > 0) parts.Add(keep + " à garder");
            if (unk > 0) parts.Add(unk + " à voir");
            if (off.Count > 0) parts.Add(off.Count + " déjà coupé" + (off.Count > 1 ? "s" : ""));
            subText.Text = string.Join("  ·  ", parts);
            bulkText.Text = opt > 0 ? "Couper ceux qui peuvent attendre (" + opt + ")" : "Couper ceux qui peuvent attendre";
            bulkBtn.IsEnabled = opt > 0 && !busy;

            Section("SE LANCENT AU DÉMARRAGE", on.OrderBy(e => Rank(e.Advice)).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList());
            Section("COUPÉS AU DÉMARRAGE", off.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList());
        }

        static int Rank(StartAdvice a) { return a == StartAdvice.Optional ? 0 : a == StartAdvice.Unknown ? 1 : 2; }

        void Section(string title, List<StartupEntry> rows)
        {
            if (rows.Count == 0) return;
            list.Children.Add(Ui.Text(title, 11.5, FontWeights.SemiBold, "FaintText", new Thickness(4, 16, 0, 8)));
            var inner = new StackPanel();
            for (int i = 0; i < rows.Count; i++) inner.Children.Add(Row(rows[i], i > 0));
            list.Children.Add(Ui.Card(inner, new Thickness(0)));
        }

        static Color AdviceColor(StartAdvice a) { return a == StartAdvice.Keep ? Modules.C("#34D399") : a == StartAdvice.Optional ? Modules.C("#38BDF8") : Modules.C("#FBBF24"); }
        static string AdviceLabel(StartupEntry e) { return e.Missing ? "Introuvable" : e.Advice == StartAdvice.Keep ? "À garder" : e.Advice == StartAdvice.Optional ? "Peut attendre" : "À voir"; }

        UIElement Row(StartupEntry e, bool separator)
        {
            var g = new Grid { Margin = new Thickness(16, 10, 16, 10) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = IconOf(e);
            FrameworkElement ic;
            if (icon != null) ic = new Image { Source = icon, Width = 30, Height = 30, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            else { var t = Ui.GlyphTile(e.Source == StartSource.Store ? "\uE719" : "\uE7AC", 32, 15, 9); t.Effect = null; t.HorizontalAlignment = HorizontalAlignment.Left; ic = t; }
            if (!e.Enabled) ic.Opacity = 0.5;
            g.Children.Add(ic);

            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            var tl = new StackPanel { Orientation = Orientation.Horizontal };
            var name = Ui.Text(e.Name, 14, FontWeights.SemiBold, "Text", new Thickness(0)); name.TextTrimming = TextTrimming.CharacterEllipsis; name.MaxWidth = 420;
            if (!e.Enabled) name.Opacity = 0.7;
            tl.Children.Add(name);
            var c = e.Missing ? Modules.C("#F87171") : AdviceColor(e.Advice);
            var pill = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(0x26, c.R, c.G, c.B)), Child = new TextBlock { Text = AdviceLabel(e), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(c) } };
            tl.Children.Add(pill);
            if (e.NeedsAdmin)
            {
                var sh = new TextBlock { Text = "\uEA18", FontFamily = (FontFamily)Application.Current.FindResource("Glyph"), FontSize = 11, Margin = new Thickness(8, 2, 0, 0), Foreground = (Brush)Application.Current.FindResource("FaintText"),
                    ToolTip = "Réglé pour tous les comptes du PC : Windows demandera ton accord pour le changer" };
                tl.Children.Add(sh);
            }
            mid.Children.Add(tl);
            var meta = Ui.Text(e.AdviceText, 12, FontWeights.Normal, "SubText", new Thickness(0, 2, 0, 0)); meta.TextTrimming = TextTrimming.CharacterEllipsis;
            mid.Children.Add(meta);
            var who = new List<string>();
            if (e.Publisher != null) who.Add(e.Publisher);
            who.Add(e.Where);
            var src = Ui.Text(string.Join("  ·  ", who), 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 1, 0, 0)); src.TextTrimming = TextTrimming.CharacterEllipsis;
            src.ToolTip = e.Command;
            mid.Children.Add(src);
            Grid.SetColumn(mid, 1);
            g.Children.Add(mid);

            var tg = Ui.Toggle("", e.Enabled, v => Toggle(e, v));
            tg.VerticalAlignment = VerticalAlignment.Center;
            tg.ToolTip = e.Enabled ? "Se lance avec Windows : clique pour le couper" : "Coupé : clique pour le relancer avec Windows";
            tg.IsEnabled = !busy;
            Grid.SetColumn(tg, 2);
            g.Children.Add(tg);

            if (!separator) return g;
            var b = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = g };
            b.SetResourceReference(Border.BorderBrushProperty, "Line");
            return b;
        }

        ImageSource IconOf(StartupEntry e)
        {
            if (e.Target == null || e.Missing || !File.Exists(e.Target) || demo) return null;
            ImageSource s;
            if (icons.TryGetValue(e.Target, out s)) return s;
            try
            {
                using (var ico = System.Drawing.Icon.ExtractAssociatedIcon(e.Target))
                {
                    s = Imaging.CreateBitmapSourceFromHIcon(ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    s.Freeze();
                }
            }
            catch { s = null; }
            icons[e.Target] = s;
            return s;
        }

        // =============================================================== changer

        void Toggle(StartupEntry e, bool on)
        {
            if (busy || demo || e.Enabled == on) { if (demo) { e.Enabled = on; Render(); } return; }
            Apply(new List<StartupEntry> { e }, on);
        }

        void CutOptional()
        {
            if (busy) return;
            var cut = entries.Where(e => e.Enabled && e.Advice == StartAdvice.Optional).ToList();
            if (cut.Count == 0) return;
            var msg = "Couper au démarrage :\n\n" + string.Join("\n", cut.Select(e => "•  " + e.Name)) + "\n\nIls ne se lanceront plus avec Windows ; tu peux toujours les ouvrir toi-même, et les remettre ici d'un clic."
                + (cut.Any(e => e.NeedsAdmin) ? "\n\nCertains sont réglés pour tous les comptes : Windows va demander ton accord." : "");
            if (MessageBox.Show(Window.GetWindow(this), msg, "PC à Jour", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (demo) { cut.ForEach(e => e.Enabled = false); Render(); return; }
            Apply(cut, false);
        }

        static bool IsAdmin()
        {
            try { return new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator); }
            catch { return false; }
        }

        async void Apply(List<StartupEntry> what, bool on)
        {
            busy = true;
            var errors = new List<string>();
            bool elevated = IsAdmin();
            foreach (var e in what.Where(x => !x.NeedsAdmin || elevated))
            {
                try { Startup.Set(e, on); } catch (Exception ex) { errors.Add(e.Name + " : " + ex.Message); }
            }
            var admin = elevated ? new List<StartupEntry>() : what.Where(x => x.NeedsAdmin).ToList();
            if (admin.Count > 0)
            {
                var args = Startup.AdminFlag + " " + string.Join(" ", admin.Select(x => "\"" + Startup.AdminArg(x, on).Replace("\"", "") + "\""));
                try
                {
                    var p = Process.Start(new ProcessStartInfo(Updater.ExePath, args) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
                    await Task.Run(() => p.WaitForExit(60000));
                    if (p.HasExited && p.ExitCode != 0) errors.Add(p.ExitCode + " réglage(s) refusé(s)");
                }
                catch (Win32Exception) { errors.Add("Accord de Windows refusé : " + string.Join(", ", admin.Select(x => x.Name)) + " inchangé" + (admin.Count > 1 ? "s" : "")); }
                foreach (var e in admin) e.Enabled = Startup.ReadApproved(Microsoft.Win32.Registry.LocalMachine, Startup.ApprovedKey(e.Source), e.ValueName);
            }
            busy = false;
            Render();
            int done = what.Count(e => e.Enabled == on);
            if (done > 0) Shell.Current.Toast(on ? (done == 1 ? what[0].Name + " se relancera avec Windows" : done + " programmes remis au démarrage")
                                                 : (done == 1 ? what[0].Name + " ne se lancera plus avec Windows" : done + " programmes coupés au démarrage"), on ? "\uE768" : "\uE7E8");
            if (errors.Count > 0) MessageBox.Show(Window.GetWindow(this), string.Join("\n", errors), "PC à Jour", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // =============================================================== BIOS

        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GetFirmwareType(ref int type);

        static bool IsUefi() { try { int t = 0; return GetFirmwareType(ref t) && t == 2; } catch { return false; } }

        /// <summary>Redémarre le PC directement dans l'écran du BIOS / UEFI, après confirmation (repris du PC à Jour 1.1 de l'ami).</summary>
        void RebootToFirmware()
        {
            var owner = Window.GetWindow(this);
            if (!IsUefi())
            {
                MessageBox.Show(owner, "Ce PC démarre en mode BIOS hérité (Legacy) : Windows ne peut pas l'envoyer directement dans le BIOS.\n\nRedémarre et appuie sur la touche du BIOS au démarrage (souvent Suppr ou F2).", "PC à Jour", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (MessageBox.Show(owner, "Le PC va redémarrer dans 10 secondes et ouvrir le BIOS.\n\nEnregistre ton travail et ferme tes applications avant de valider. Windows va demander ton accord.",
                    "PC à Jour : redémarrer vers le BIOS", MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
            if (demo) return;
            try
            {
                // /fw demande l'administrateur
                Process.Start(new ProcessStartInfo("shutdown.exe", "/r /fw /t 10") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
                Shell.Current.Toast("Redémarrage vers le BIOS dans 10 secondes", "");
            }
            catch (Win32Exception) { }
            catch (Exception e) { MessageBox.Show(owner, "Windows n'a pas pu lancer le redémarrage : " + e.Message, "PC à Jour", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        // =============================================================== rendus de vérification

        static List<StartupEntry> Demo()
        {
            Func<string, string, StartSource, bool, StartAdvice, string, StartupEntry> mk = (n, pub, src, on, adv, txt) =>
                new StartupEntry { Name = n, Publisher = pub, Source = src, Enabled = on, Advice = adv, AdviceText = txt, ValueName = n, Command = "C:\\Program Files\\" + n + "\\" + n + ".exe" };
            return new List<StartupEntry>
            {
                mk("Discord", "Discord Inc.", StartSource.RunUser, true, StartAdvice.Optional, "Messagerie : tu peux l'ouvrir toi-même"),
                mk("Steam", "Valve Corporation", StartSource.RunUser, true, StartAdvice.Optional, "Lanceur de jeux : se lance quand tu ouvres un jeu"),
                mk("EpicGamesLauncher", "Epic Games, Inc.", StartSource.RunUser, true, StartAdvice.Optional, "Lanceur de jeux : se lance quand tu ouvres un jeu"),
                mk("Spotify", null, StartSource.Store, true, StartAdvice.Optional, "Musique / vidéo : tu peux l'ouvrir toi-même"),
                mk("MicrosoftEdgeAutoLaunch", "Microsoft Corporation", StartSource.RunUser, true, StartAdvice.Optional, "Navigateur qui se pré-lance : inutile au démarrage"),
                mk("SecurityHealth", "Microsoft Corporation", StartSource.RunMachine, true, StartAdvice.Keep, "Sécurité de Windows"),
                mk("RtkAudUService", "Realtek Semiconductor", StartSource.RunMachine, true, StartAdvice.Keep, "Son de la carte mère : à garder"),
                mk("LGHUB", "Logitech", StartSource.RunMachine, true, StartAdvice.Keep, "Matériel (souris, clavier, casque, RGB) : à garder si tu le règles avec"),
                mk("helper_tool", null, StartSource.RunUser, true, StartAdvice.Unknown, "Éditeur inconnu : regarde de quoi il s'agit avant de décider"),
                mk("Teams", "Microsoft", StartSource.Store, false, StartAdvice.Optional, "Messagerie : tu peux l'ouvrir toi-même"),
            };
        }
    }
}
