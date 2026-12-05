using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyDashboard.GarageApp
{
    /// <summary>L'onglet « Parties » de Garage : les parties du mode histoire, leurs copies, et la restauration.</summary>
    public class SavesView : Grid
    {
        readonly bool demo;
        readonly StackPanel list = new StackPanel { Margin = new Thickness(0, 0, 6, 10) };
        readonly TextBlock bigText, subText;
        readonly Button saveBtn;
        bool working;
        static readonly CultureInfo Fr = new CultureInfo("fr-FR");

        Window Owner { get { return Window.GetWindow(this) ?? Shell.Current; } }

        public SavesView(bool demo)
        {
            this.demo = demo;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());

            var sum = new StackPanel();
            var top = new DockPanel();
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(btns, Dock.Right);
            var open = Ui.Button("Ghost", Ui.IconLabel("", "Dossier des copies"), () => { try { Directory.CreateDirectory(Saves.BackupRoot); Process.Start("explorer.exe", "\"" + Saves.BackupRoot + "\""); } catch { } });
            open.Margin = new Thickness(0, 0, 10, 0);
            btns.Children.Add(open);
            saveBtn = Ui.Button("Primary", Ui.IconLabel("", "Copier maintenant"), SaveNow);
            btns.Children.Add(saveBtn);
            top.Children.Add(btns);
            var left = new StackPanel();
            bigText = Ui.Text("…", 20, FontWeights.Bold, "Text", new Thickness(0));
            subText = Ui.Text("", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 3, 0, 0));
            subText.TextWrapping = TextWrapping.Wrap;
            left.Children.Add(bigText); left.Children.Add(subText);
            top.Children.Add(left);
            sum.Children.Add(top);

            var settings = demo ? new SaveSettings() : Saves.LoadSettings();
            var tg = Ui.Toggle("Copie automatique avant chaque partie lancée par Garage, et quand j'ouvre Garage si elles ont changé", settings.Auto, v =>
            {
                if (demo) return;
                var s = Saves.LoadSettings(); s.Auto = v; Saves.SaveSettingsFile(s);
            });
            tg.Margin = new Thickness(0, 14, 0, 0);
            sum.Children.Add(tg);
            var note = Ui.Text("Les copies automatiques gardent les " + Saves.KeepAuto + " plus récentes ; celles faites à la main restent. Seules les parties du mode histoire sont concernées (GTA Online est enregistré chez Rockstar).",
                12, FontWeights.Normal, "FaintText", new Thickness(0, 10, 0, 0));
            note.TextWrapping = TextWrapping.Wrap;
            sum.Children.Add(note);
            var card = Ui.Card(sum, new Thickness(20, 16, 20, 14));
            card.Margin = new Thickness(0, 0, 0, 6);
            Children.Add(card);

            var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            SetRow(scroll, 1);
            Children.Add(scroll);
        }

        /// <summary>Affichage de l'onglet (ou ouverture de Garage) : copie auto si les parties ont changé, puis liste.</summary>
        public void Shown(bool autoCopy)
        {
            if (demo) { Render(DemoSlots(), DemoSnaps()); return; }
            if (working) return;
            working = true;
            Task.Run(() =>
            {
                SaveSnapshot made = autoCopy ? Saves.AutoBackup("À l'ouverture de Garage") : null;
                return Tuple.Create(Saves.Current(), Saves.Snapshots(), made);
            }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                working = false;
                if (t.IsFaulted) { bigText.Text = "Lecture impossible"; subText.Text = t.Exception.GetBaseException().Message; return; }
                Render(t.Result.Item1, t.Result.Item2);
            })));
        }

        // =============================================================== affichage

        static string Pct(double p) { return p < 0 ? "" : p.ToString("0.#", Fr) + " %"; }
        static string When(DateTime d)
        {
            var days = (DateTime.Today - d.Date).TotalDays;
            if (days == 0) return "aujourd'hui à " + d.ToString("HH:mm");
            if (days == 1) return "hier à " + d.ToString("HH:mm");
            return d.ToString(days < 300 ? "d MMM 'à' HH:mm" : "d MMM yyyy", Fr);
        }

        void Render(List<SaveSlot> slots, List<SaveSnapshot> snaps)
        {
            list.Children.Clear();
            if (slots.Count == 0)
            {
                bigText.Text = "Aucune partie trouvée";
                subText.Text = "Les parties du mode histoire sont normalement dans Documents\\Rockstar Games\\GTA V\\Profiles.";
            }
            else
            {
                var best = slots.OrderByDescending(s => s.Percent).First();
                var last = slots.Where(s => s.Saved.HasValue).OrderByDescending(s => s.Saved).FirstOrDefault();
                bigText.Text = slots.Count + " partie" + (slots.Count > 1 ? "s" : "") + " en mode histoire";
                var parts = new List<string>();
                if (best.Percent >= 0) parts.Add("la plus avancée : " + best.Mission + " (" + Pct(best.Percent) + ")");
                if (last != null) parts.Add("dernière sauvegarde " + When(last.Saved.Value));
                parts.Add(snaps.Count == 0 ? "aucune copie pour l'instant" : snaps.Count + " copie" + (snaps.Count > 1 ? "s" : "") + ", la dernière " + When(snaps[0].Info.When));
                subText.Text = string.Join("  ·  ", parts);
            }
            saveBtn.IsEnabled = slots.Count > 0;

            if (slots.Count > 0)
            {
                bool several = slots.Select(s => s.Game + s.Profile).Distinct().Count() > 1;
                list.Children.Add(Ui.Text("TES PARTIES", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(4, 16, 0, 8)));
                var inner = new StackPanel();
                for (int i = 0; i < slots.Count; i++) inner.Children.Add(SlotRow(slots[i], several, i > 0));
                list.Children.Add(Ui.Card(inner, new Thickness(0)));
            }

            list.Children.Add(Ui.Text("COPIES", 11.5, FontWeights.SemiBold, "FaintText", new Thickness(4, 18, 0, 8)));
            if (snaps.Count == 0)
                list.Children.Add(Ui.Text("Pas encore de copie. « Copier maintenant », ou lance une partie depuis Garage.", 13, FontWeights.Normal, "SubText", new Thickness(4, 0, 0, 0)));
            else
            {
                var inner = new StackPanel();
                for (int i = 0; i < snaps.Count; i++) inner.Children.Add(SnapRow(snaps[i], i > 0));
                list.Children.Add(Ui.Card(inner, new Thickness(0)));
            }
            var cloud = Ui.Text("Si les sauvegardes dans le cloud sont activées dans le Rockstar Games Launcher, il peut remettre sa propre version au lancement suivant : coupe-les dans ses paramètres avant de restaurer une copie.",
                12, FontWeights.Normal, "FaintText", new Thickness(4, 12, 0, 0));
            cloud.TextWrapping = TextWrapping.Wrap;
            list.Children.Add(cloud);
        }

        static UIElement Sep(UIElement g, bool separator)
        {
            if (!separator) return g;
            var b = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = g };
            b.SetResourceReference(Border.BorderBrushProperty, "Line");
            return b;
        }

        UIElement SlotRow(SaveSlot s, bool several, bool separator)
        {
            var g = new Grid { Margin = new Thickness(16, 10, 16, 10) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
            var c = s.Auto ? Modules.C("#38BDF8") : Modules.C("#F97316");
            var badge = new Border { CornerRadius = new CornerRadius(8), Width = 44, Height = 30, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(0x26, c.R, c.G, c.B)),
                Child = new TextBlock { Text = s.Auto ? "Auto" : "#" + (s.Slot + 1), FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(c), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            badge.ToolTip = s.Auto ? "Sauvegarde automatique du jeu" : "Emplacement " + (s.Slot + 1);
            g.Children.Add(badge);

            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            var name = Ui.Text(s.Mission ?? s.Title ?? Path.GetFileName(s.File), 14, FontWeights.SemiBold, "Text", new Thickness(0)); name.TextTrimming = TextTrimming.CharacterEllipsis;
            mid.Children.Add(name);
            var meta = new List<string>();
            if (s.Saved.HasValue) meta.Add("sauvegardée " + When(s.Saved.Value));
            if (several) meta.Add(Saves.GameLabel(s.Game) + " · profil " + s.Profile);
            var m = Ui.Text(string.Join("  ·  ", meta), 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0)); m.TextTrimming = TextTrimming.CharacterEllipsis;
            m.ToolTip = s.File;
            mid.Children.Add(m);
            Grid.SetColumn(mid, 1);
            g.Children.Add(mid);

            if (s.Percent >= 0)
            {
                var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                right.Children.Add(Ui.Text(Pct(s.Percent) + " terminé", 12.5, FontWeights.SemiBold, "SubText", new Thickness(0, 0, 0, 5), TextAlignment.Right));
                var bar = new Grid { Height = 4 };
                bar.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)) });
                var fill = new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Background = Ui.Gradient(new[] { Modules.C("#F97316"), Modules.C("#EF4444"), Modules.C("#EC4899") }) };
                fill.Width = 170 * Math.Max(0.02, Math.Min(1, s.Percent / 100));
                bar.Children.Add(fill);
                right.Children.Add(bar);
                Grid.SetColumn(right, 2);
                g.Children.Add(right);
            }
            return Sep(g, separator);
        }

        UIElement SnapRow(SaveSnapshot s, bool separator)
        {
            var g = new Grid { Margin = new Thickness(16, 10, 16, 10) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            var tl = new StackPanel { Orientation = Orientation.Horizontal };
            tl.Children.Add(Ui.Text(Capital(When(s.Info.When)), 14, FontWeights.SemiBold, "Text", new Thickness(0)));
            var c = s.Info.Auto ? Modules.C("#94A3B8") : s.Info.Label == "Avant restauration" ? Modules.C("#FBBF24") : Modules.C("#34D399");
            tl.Children.Add(new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(0x26, c.R, c.G, c.B)), Child = new TextBlock { Text = s.Info.Label, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(c) } });
            mid.Children.Add(tl);
            var meta = new List<string>();
            meta.Add(s.Info.Count + " partie" + (s.Info.Count > 1 ? "s" : ""));
            if (!string.IsNullOrEmpty(s.Info.Best)) meta.Add("la plus avancée : " + s.Info.Best + (s.Info.BestPct >= 0 ? " (" + Pct(s.Info.BestPct) + ")" : ""));
            if (s.Info.Size > 0) meta.Add(DisqueApp.Fmt.Size(s.Info.Size));
            var m = Ui.Text(string.Join("  ·  ", meta), 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0)); m.TextTrimming = TextTrimming.CharacterEllipsis;
            mid.Children.Add(m);
            g.Children.Add(mid);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var restore = Ui.Button("Ghost", Ui.IconLabel("", "Remettre"), () => RestoreSnap(s));
            restore.ToolTip = "Remet ces parties dans le jeu (les parties actuelles sont copiées d'abord)";
            btns.Children.Add(restore);
            var del = new Button { Content = Ui.Icon("", 13), ToolTip = "Mettre cette copie à la Corbeille", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            del.SetResourceReference(StyleProperty, "IconBtn");
            del.Click += (o, e) => DeleteSnap(s);
            btns.Children.Add(del);
            Grid.SetColumn(btns, 1);
            g.Children.Add(btns);
            return Sep(g, separator);
        }

        static string Capital(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1); }

        // =============================================================== actions

        void SaveNow()
        {
            if (demo || working) return;
            var name = Dlg.Prompt(Owner, "Copier mes parties", "Un nom pour t'en souvenir :", "Copie à la main");
            if (name == null) return;
            name = name.Trim();
            try
            {
                var s = Saves.Backup(name.Length > 0 ? name : "Copie à la main", false);
                if (s != null) Toast("Parties copiées");
            }
            catch (Exception ex) { Dlg.Info(Owner, "Copie impossible", ex.Message); }
            Shown(false);
        }

        void RestoreSnap(SaveSnapshot s)
        {
            if (demo || working) return;
            if (Game.IsRunning()) { Dlg.Info(Owner, "GTA V est ouvert", "Ferme le jeu avant de remettre une partie : il réécrirait par-dessus."); return; }
            List<SaveSlot> inside;
            try { inside = Saves.SlotsOf(s); } catch { inside = new List<SaveSlot>(); }
            var msg = "Remettre les parties du " + When(s.Info.When) + " :\n\n" + string.Join("\n", inside.Select(x => "•  " + (x.Auto ? "Auto" : "#" + (x.Slot + 1)) + "  " + (x.Mission ?? "?") + (x.Percent >= 0 ? " (" + Pct(x.Percent) + ")" : "")))
                + "\n\nTes parties actuelles sont d'abord copiées (« Avant restauration »), tu pourras revenir en arrière.";
            if (Dlg.Ask(Owner, "Remettre une copie", msg, "Annuler", "Remettre") != "Remettre") return;
            try
            {
                Saves.Restore(s);
                Toast("Parties remises");
            }
            catch (Exception ex) { Dlg.Info(Owner, "Restauration impossible", ex.Message); }
            Shown(false);
        }

        void DeleteSnap(SaveSnapshot s)
        {
            if (demo || working) return;
            if (Dlg.Ask(Owner, "Supprimer la copie", "Mettre à la Corbeille la copie du " + When(s.Info.When) + " (" + s.Info.Label + ") ?", "Annuler", "Corbeille") != "Corbeille") return;
            try { Saves.Delete(s); }
            catch (Exception ex) { Dlg.Info(Owner, "Suppression impossible", ex.Message); }
            Shown(false);
        }

        public delegate void GarageToast(string text);
        public GarageToast Toast = t => Shell.Current.Toast(t, "");

        // =============================================================== rendus de vérification

        static List<SaveSlot> DemoSlots()
        {
            return new List<SaveSlot>
            {
                new SaveSlot { File = "SGTA50000", Game = "GTA V", Profile = "4BCFC608", Slot = 0, Mission = "Le coup de Merryweather", Percent = 35.4, Saved = new DateTime(2023, 3, 29, 16, 26, 1) },
                new SaveSlot { File = "SGTA50001", Game = "GTA V", Profile = "4BCFC608", Slot = 1, Mission = "Le grand coup", Percent = 91.0, Saved = DateTime.Now.AddDays(-3) },
                new SaveSlot { File = "SGTA50015", Game = "GTA V", Profile = "4BCFC608", Slot = 15, Mission = "Carnage : Vagos", Percent = 69.2, Saved = DateTime.Now.AddHours(-2) },
            };
        }

        static List<SaveSnapshot> DemoSnaps()
        {
            Func<int, string, bool, int, string, double, SaveSnapshot> mk = (h, label, auto, n, best, pct) => new SaveSnapshot { Dir = "x", Info = new SnapshotInfo { When = DateTime.Now.AddHours(-h), Label = label, Auto = auto, Count = n, Best = best, BestPct = pct, Size = n * 566000L } };
            return new List<SaveSnapshot>
            {
                mk(1, "Avant une partie", true, 3, "Le grand coup", 91.0),
                mk(26, "Avant restauration", false, 3, "Le grand coup", 91.0),
                mk(30, "Avant une partie", true, 2, "Carnage : Vagos", 69.2),
                mk(200, "Avant d'installer PEV SALE", false, 2, "Carnage : Vagos", 68.9),
                mk(900, "À l'ouverture de Garage", true, 1, "Le coup de Merryweather", 35.4),
            };
        }
    }
}
