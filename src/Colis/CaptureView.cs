using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyDashboard.ColisApp
{
    /// <summary>Le mode « Capture » de Colis : capturer une zone, une fenêtre ou un écran, puis copier, partager en lien ou envoyer.</summary>
    public class CaptureView : Grid
    {
        readonly bool demo;
        readonly Action<string> sendWithColis;
        readonly CaptureSettings cs;
        int delay;
        string selected;
        bool uploading;

        readonly Border previewBox;
        readonly Image preview;
        readonly StackPanel emptyState;
        readonly TextBlock infoName, infoMeta, hotkeyNote;
        readonly Border infoTag;
        readonly WrapPanel strip;
        readonly DockPanel actions;
        readonly Button linkBtn;
        readonly TextBlock linkLabel;

        public CaptureView(bool demo, Action<string> sendWithColis)
        {
            this.demo = demo; this.sendWithColis = sendWithColis;
            cs = demo ? new CaptureSettings() : CaptureSettings.Load();
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // ---------- 1. capturer + réglages ----------
            var top = new StackPanel();
            var go = new DockPanel();
            var zone = Ui.Button("Primary", Ui.IconLabel("", "Zone ou fenêtre"), () => Shoot(false));
            zone.Padding = new Thickness(18, 11, 18, 11); zone.Margin = new Thickness(0, 0, 8, 0);
            zone.ToolTip = "Glisse pour une zone, ou clique sur une fenêtre";
            var whole = Ui.Button("Ghost", Ui.IconLabel("", "Écran entier"), () => Shoot(true));
            whole.Padding = new Thickness(14, 11, 14, 11);
            whole.ToolTip = "L'écran où se trouve la souris";
            var gb = new StackPanel { Orientation = Orientation.Horizontal };
            gb.Children.Add(zone); gb.Children.Add(whole);
            DockPanel.SetDock(gb, Dock.Left);
            go.Children.Add(gb);
            var dl = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            foreach (var d in new[] { 0, 3, 5 })
            {
                int v = d;
                var rb = Seg("cdelay", d == 0 ? "Tout de suite" : "Dans " + d + " s", d == 0, () => delay = v);
                rb.Margin = new Thickness(6, 0, 0, 0);
                dl.Children.Add(rb);
            }
            go.Children.Add(dl);
            top.Children.Add(go);

            var sep = new Border { Height = 1, Margin = new Thickness(0, 16, 0, 2), Background = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)) };
            top.Children.Add(sep);
            top.Children.Add(Label("RACCOURCI, MÊME QUAND MYDASHBOARD EST EN FOND"));
            var hk = new WrapPanel();
            foreach (var k in new[] { "ctrlprint", "ctrlaltc", "off" })
            {
                var id = k;
                var rb = Seg("chotkey", k == "off" ? "Aucun" : Capture.HotkeyName(k), cs.Hotkey == k, () => { cs.Hotkey = id; SaveSettings(); if (!demo) Capture.ApplyHotkey(); RefreshNote(); });
                rb.Margin = new Thickness(0, 0, 8, 8);
                hk.Children.Add(rb);
            }
            top.Children.Add(hk);
            top.Children.Add(Label("APRÈS UNE CAPTURE AU RACCOURCI"));
            var af = new WrapPanel();
            var afters = new[] { "copy", "link", "none" };
            var afterNames = new[] { "Copier l'image", "Copier un lien", "Juste l'enregistrer" };
            for (int i = 0; i < afters.Length; i++)
            {
                var id = afters[i];
                var rb = Seg("cafter", afterNames[i], cs.After == id, () => { cs.After = id; SaveSettings(); RefreshNote(); });
                rb.Margin = new Thickness(0, 0, 8, 8);
                af.Children.Add(rb);
            }
            top.Children.Add(af);
            hotkeyNote = Ui.Text("", 12, FontWeights.Normal, "FaintText", new Thickness(0, 2, 0, 0));
            hotkeyNote.TextWrapping = TextWrapping.Wrap;
            top.Children.Add(hotkeyNote);
            var topCard = new Border { Child = top };
            topCard.SetResourceReference(StyleProperty, "CardBox");
            Children.Add(topCard);

            // ---------- 2. aperçu + dernières captures ----------
            var mid = new Grid();
            mid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            mid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var pv = new Grid();
            preview = new Image { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(14) };
            RenderOptions.SetBitmapScalingMode(preview, BitmapScalingMode.HighQuality);
            pv.Children.Add(preview);
            emptyState = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var circle = new Grid { Width = 70, Height = 70, HorizontalAlignment = HorizontalAlignment.Center };
            var el = new System.Windows.Shapes.Ellipse(); el.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "AccentSoft");
            circle.Children.Add(el);
            var ic = Ui.Icon("", 28, "AccentLight"); ic.HorizontalAlignment = HorizontalAlignment.Center; ic.VerticalAlignment = VerticalAlignment.Center;
            circle.Children.Add(ic);
            emptyState.Children.Add(circle);
            emptyState.Children.Add(Ui.Text("Aucune capture pour l'instant", 17, FontWeights.SemiBold, "Text", new Thickness(0, 14, 0, 4), TextAlignment.Center));
            emptyState.Children.Add(Ui.Text("Elles sont rangées dans Images › Captures et apparaissent ici.", 12.5, FontWeights.Normal, "SubText", new Thickness(0), TextAlignment.Center));
            pv.Children.Add(emptyState);
            var it = new StackPanel();
            infoName = new TextBlock { Foreground = Brushes.White, FontSize = 12.5, FontWeight = FontWeights.SemiBold };
            infoMeta = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xCE, 0xDA)), FontSize = 11.5, Margin = new Thickness(0, 1, 0, 0) };
            it.Children.Add(infoName); it.Children.Add(infoMeta);
            infoTag = new Border { Child = it, CornerRadius = new CornerRadius(9), Padding = new Thickness(10, 6, 10, 7), Margin = new Thickness(22),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x0F, 0x14, 0x22)), Visibility = Visibility.Collapsed };
            pv.Children.Add(infoTag);
            mid.Children.Add(pv);
            strip = new WrapPanel { Margin = new Thickness(14, 0, 14, 12), Height = 62, ClipToBounds = true };
            Grid.SetRow(strip, 1);
            mid.Children.Add(strip);
            previewBox = new Border { Child = mid, Margin = new Thickness(0, 16, 0, 0), CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromArgb(0x08, 255, 255, 255)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x24, 255, 255, 255)) };
            SetRow(previewBox, 1);
            Children.Add(previewBox);

            // ---------- 3. actions ----------
            actions = new DockPanel { Margin = new Thickness(0, 16, 0, 0) };
            SetRow(actions, 2);
            var copy = Ui.Button("Primary", Ui.IconLabel("", "Copier l'image"), CopySelected);
            copy.Padding = new Thickness(18, 12, 18, 12); copy.Margin = new Thickness(0, 0, 8, 0);
            copy.ToolTip = "Colle-la ensuite (Ctrl+V) dans Discord, un mail, Word…";
            var lp = new StackPanel { Orientation = Orientation.Horizontal };
            lp.Children.Add(new TextBlock { Text = "", FontFamily = (FontFamily)Application.Current.FindResource("Glyph"), FontSize = 13, Margin = new Thickness(0, 1, 8, 0) });
            linkLabel = new TextBlock { Text = "Copier un lien" };
            lp.Children.Add(linkLabel);
            linkBtn = Ui.Button("Ghost", lp, LinkSelected);
            linkBtn.Padding = new Thickness(14, 12, 14, 12); linkBtn.Margin = new Thickness(0, 0, 8, 0);
            linkBtn.ToolTip = "Met l'image en ligne (Litterbox, effacée au bout de 3 jours) et copie son lien";
            var send = Ui.Button("Ghost", Ui.IconLabel("", "Envoyer avec Colis"), () => { if (selected != null && sendWithColis != null) sendWithColis(selected); });
            send.Padding = new Thickness(14, 12, 14, 12); send.Margin = new Thickness(0, 0, 8, 0);
            send.ToolTip = "L'ajoute à un colis (avec d'autres fichiers, un mot de passe…)";
            var ab = new StackPanel { Orientation = Orientation.Horizontal };
            ab.Children.Add(copy); ab.Children.Add(linkBtn); ab.Children.Add(send);
            actions.Children.Add(ab);
            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var folder = Ui.Button("Ghost", Ui.Icon("", 14), ShowInFolder);
            folder.Padding = new Thickness(13, 12, 13, 12); folder.Margin = new Thickness(0, 0, 8, 0); folder.ToolTip = "Montrer dans le dossier";
            var del = Ui.Button("Ghost", Ui.Icon("", 14), DeleteSelected);
            del.Padding = new Thickness(13, 12, 13, 12); del.ToolTip = "Mettre à la Corbeille";
            right.Children.Add(folder); right.Children.Add(del);
            actions.Children.Add(right);
            Children.Add(actions);

            if (!demo) Capture.Taken += OnTaken;
            RefreshNote();
            Reload(null);
        }

        // =============================================================== petits morceaux

        static TextBlock Label(string t)
        {
            var l = new TextBlock { Text = t, Margin = new Thickness(0, 12, 0, 7) };
            l.SetResourceReference(StyleProperty, "Label");
            return l;
        }

        static RadioButton Seg(string group, string text, bool on, Action picked)
        {
            var rb = new RadioButton { GroupName = group, Content = text, IsChecked = on };
            rb.SetResourceReference(StyleProperty, "Seg");
            rb.Checked += (s, e) => picked();
            return rb;
        }

        void SaveSettings() { if (!demo) cs.Save(); }

        void RefreshNote()
        {
            if (cs.Hotkey == "off") { hotkeyNote.Text = "Sans raccourci, capture depuis ici avec les boutons du haut."; hotkeyNote.Foreground = (Brush)Application.Current.FindResource("FaintText"); return; }
            if (!demo && Capture.HotkeyProblem != null) { hotkeyNote.Text = Capture.HotkeyProblem; hotkeyNote.Foreground = new SolidColorBrush(Modules.C("#FCD34D")); return; }
            var what = cs.After == "copy" ? "l'image est copiée, prête à coller" : cs.After == "link" ? "elle est mise en ligne et son lien est copié" : "elle est simplement enregistrée";
            hotkeyNote.Text = "Appuie sur " + Capture.HotkeyName(cs.Hotkey) + " n'importe quand : tu choisis la zone, " + what + ". Tout est gardé dans Images › Captures.";
            hotkeyNote.Foreground = (Brush)Application.Current.FindResource("FaintText");
        }

        // =============================================================== captures

        void Shoot(bool whole)
        {
            if (demo) return;
            Capture.Start(whole, false, delay);
        }

        void OnTaken(string path)
        {
            Reload(path);
        }

        public void Shown()
        {
            RefreshNote();
            Reload(selected);
        }

        void Reload(string select)
        {
            var list = demo ? new List<string>() : Capture.Recent(9);
            if (select == null || !list.Contains(select)) select = list.FirstOrDefault();
            strip.Children.Clear();
            foreach (var p in list) strip.Children.Add(Thumb(p, p == select));
            Select(select);
        }

        UIElement Thumb(string path, bool on)
        {
            BitmapSource img = null;
            try { img = Capture.LoadImage(path, 180); } catch { }
            var b = new Border { Width = 92, Height = 56, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 4, 8, 0), Cursor = System.Windows.Input.Cursors.Hand,
                BorderThickness = new Thickness(2), Tag = path, ToolTip = Path.GetFileNameWithoutExtension(path),
                Background = img != null ? (Brush)new ImageBrush(img) { Stretch = Stretch.UniformToFill } : new SolidColorBrush(Color.FromArgb(0x18, 255, 255, 255)) };
            b.BorderBrush = on ? (Brush)Application.Current.FindResource("AccentLight") : new SolidColorBrush(Color.FromArgb(0x20, 255, 255, 255));
            b.MouseLeftButtonUp += (s, e) => { Select(path); foreach (Border o in strip.Children) o.BorderBrush = (string)o.Tag == path ? (Brush)Application.Current.FindResource("AccentLight") : new SolidColorBrush(Color.FromArgb(0x20, 255, 255, 255)); };
            return b;
        }

        void Select(string path)
        {
            selected = path;
            bool has = path != null && (demo || File.Exists(path));
            emptyState.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
            infoTag.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            strip.Visibility = strip.Children.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            actions.IsEnabled = has;
            actions.Opacity = has ? 1 : 0.45;
            if (!has) { preview.Source = null; return; }
            if (demo) return;
            try
            {
                var img = Capture.LoadImage(path);
                preview.Source = img;
                var fi = new FileInfo(path);
                infoName.Text = Path.GetFileNameWithoutExtension(path);
                infoMeta.Text = img.PixelWidth + " × " + img.PixelHeight + "  ·  " + Fmt.Size(fi.Length) + "  ·  " + Fmt.Ago(fi.LastWriteTime);
            }
            catch { preview.Source = null; infoName.Text = Path.GetFileName(path); infoMeta.Text = "Image illisible"; }
        }

        // =============================================================== actions

        void CopySelected()
        {
            if (selected == null || demo) return;
            if (Capture.CopyImage(selected)) Shell.Current.Toast("Image copiée : colle-la (Ctrl+V) où tu veux", "");
            else Shell.Current.Toast("Le presse-papiers est occupé, réessaie", "");
        }

        void LinkSelected()
        {
            if (selected == null || demo || uploading) return;
            uploading = true;
            linkLabel.Text = "Envoi…";
            linkBtn.IsEnabled = false;
            var path = selected;
            Capture.UploadLink(path).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                uploading = false;
                linkLabel.Text = "Copier un lien";
                linkBtn.IsEnabled = true;
                if (t.IsFaulted)
                {
                    MessageBox.Show(Window.GetWindow(this), "L'image n'a pas pu être mise en ligne :\n\n" + t.Exception.GetBaseException().Message, "Colis", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                try { Clipboard.SetText(t.Result); Shell.Current.Toast("Lien copié (valable 3 jours)", ""); }
                catch { Shell.Current.Toast("Lien prêt dans l'historique, à droite", ""); }
            })));
        }

        void ShowInFolder()
        {
            if (selected == null || demo) return;
            try { Process.Start("explorer.exe", "/select,\"" + selected + "\""); } catch { }
        }

        void DeleteSelected()
        {
            if (selected == null || demo) return;
            try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(selected, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
            catch (Exception ex) { if (!(ex is OperationCanceledException)) MessageBox.Show(Window.GetWindow(this), "Impossible de la supprimer :\n\n" + ex.Message, "Colis"); return; }
            Shell.Current.Toast("Capture mise à la Corbeille", "");
            Reload(null);
        }

        // =============================================================== rendus de vérification

        /// <summary>1 = des captures (images d'exemple).</summary>
        public void DemoState(int i)
        {
            if (i != 1) return;
            var colors = new[] { "#2563EB", "#7C3AED", "#059669", "#DB2777", "#D97706" };
            strip.Children.Clear();
            for (int k = 0; k < colors.Length; k++)
            {
                var b = new Border { Width = 92, Height = 56, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 4, 8, 0), BorderThickness = new Thickness(2),
                    Background = new LinearGradientBrush(Modules.C(colors[k]), Modules.C("#111827"), 30),
                    BorderBrush = k == 0 ? (Brush)Application.Current.FindResource("AccentLight") : new SolidColorBrush(Color.FromArgb(0x20, 255, 255, 255)) };
                strip.Children.Add(b);
            }
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x31, 0x33, 0x38)), null, new Rect(0, 0, 1100, 640));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x58, 0x65, 0xF2)), null, new Rect(0, 0, 1100, 56));
                for (int r = 0; r < 7; r++)
                {
                    dc.DrawEllipse(new SolidColorBrush(Modules.C(colors[r % colors.Length])), null, new Point(60, 110 + r * 76), 20, 20);
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x8E, 0x92, 0x97)), null, new Rect(100, 92 + r * 76, 160, 12));
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xDB, 0xDE, 0xE1)), null, new Rect(100, 114 + r * 76, 420 + (r * 97) % 380, 12));
                }
            }
            var rt = new RenderTargetBitmap(1100, 640, 96, 96, PixelFormats.Pbgra32);
            rt.Render(dv); rt.Freeze();
            preview.Source = rt;
            selected = "demo";
            emptyState.Visibility = Visibility.Collapsed;
            infoTag.Visibility = Visibility.Visible;
            infoName.Text = "Capture 2026-12-05 14h32m10";
            infoMeta.Text = "1100 × 640  ·  186 Ko  ·  à l'instant";
            strip.Visibility = Visibility.Visible;
            actions.IsEnabled = true; actions.Opacity = 1;
        }
    }
}
