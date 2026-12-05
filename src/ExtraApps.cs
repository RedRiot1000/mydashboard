using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyDashboard
{
    /// <summary>
    /// Les applis maison qui ne sont pas (encore) dans MyDashboard, proposées en téléchargement depuis l'accueil.
    /// PasseMain : zip complet sur GitHub, installé dans %LOCALAPPDATA%\Programs\PasseMain (il se met ensuite à jour tout seul).
    /// </summary>
    public static class ExtraApps
    {
        const string PmUrl = "https://github.com/RedRiot1000/passemain/releases/latest/download/PasseMain.zip";
        static string PmDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "PasseMain"); } }
        static string PmExe { get { return Path.Combine(PmDir, "PasseMain.exe"); } }
        static bool busy;

        public static UIElement PasseMainCard(bool still, double width)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var tile = Ui.GlyphTile("", 46, 21, 13, new[] { Modules.C("#F43F5E"), Modules.C("#F97316"), Modules.C("#FACC15") });
            tile.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(tile);
            var mid = new StackPanel { Margin = new Thickness(16, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
            mid.Children.Add(Ui.Text("PasseMain", 16, FontWeights.SemiBold, "Text", new Thickness(0)));
            var d = Ui.Text("Piloter un PC à tour de rôle entre amis (façon Parsec). Appli à part, pas dans MyDashboard : elle s'installe et se met à jour toute seule.", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 3, 0, 0));
            d.TextWrapping = TextWrapping.Wrap;
            mid.Children.Add(d);
            var status = Ui.Text("", 12, FontWeights.Normal, "FaintText", new Thickness(0, 6, 0, 0));
            status.Visibility = Visibility.Collapsed;
            mid.Children.Add(status);
            Grid.SetColumn(mid, 1); g.Children.Add(mid);

            Button btn = null;
            Action refresh = () =>
            {
                bool inst = File.Exists(PmExe);
                btn.Content = Ui.IconLabel(inst ? "" : "", busy ? "Téléchargement…" : inst ? "Ouvrir PasseMain" : "Télécharger et installer");
                btn.IsEnabled = !busy && !still;
                btn.ToolTip = inst ? PmDir : "PasseMain.zip (environ 130 Mo) depuis github.com/RedRiot1000/passemain, installé dans " + PmDir + " avec un raccourci sur le bureau.";
            };
            btn = Ui.Button("Primary", "", () =>
            {
                if (File.Exists(PmExe)) { Open(); return; }
                Install(p => { status.Visibility = Visibility.Visible; status.Text = p; }, refresh);
            });
            btn.VerticalAlignment = VerticalAlignment.Center;
            refresh();
            Grid.SetColumn(btn, 2); g.Children.Add(btn);

            var card = Ui.Card(g, new Thickness(18, 16, 18, 16));
            card.Width = width;
            card.HorizontalAlignment = HorizontalAlignment.Left;
            return card;
        }

        static void Open()
        {
            try { Process.Start(new ProcessStartInfo(PmExe) { UseShellExecute = true, WorkingDirectory = PmDir }); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "PasseMain"); }
        }

        static void Install(Action<string> status, Action refresh)
        {
            if (busy) return;
            busy = true; refresh();
            var ui = Application.Current.Dispatcher;
            Action<string> say = s => ui.BeginInvoke(new Action(() => status(s)));
            string zip = Path.Combine(Path.GetTempPath(), "MyDashboard-PasseMain.zip");
            string tmp = Path.Combine(Path.GetTempPath(), "MyDashboard-PasseMain-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Task.Run(() =>
            {
                using (var wc = new WebClient())
                {
                    wc.Headers[HttpRequestHeader.UserAgent] = "MyDashboard";
                    int last = -1;
                    wc.DownloadProgressChanged += (s, e) =>
                    {
                        if (e.ProgressPercentage == last) return;
                        last = e.ProgressPercentage;
                        say("Téléchargement : " + e.ProgressPercentage + " % (" + (e.BytesReceived >> 20) + " Mo sur " + (e.TotalBytesToReceive >> 20) + " Mo)");
                    };
                    wc.DownloadFileTaskAsync(new Uri(PmUrl), zip).GetAwaiter().GetResult();
                }
                say("Installation…");
                ZipFile.ExtractToDirectory(zip, tmp);
                string src = Path.Combine(tmp, "PasseMain");
                if (!File.Exists(Path.Combine(src, "PasseMain.exe"))) throw new Exception("Le zip téléchargé ne contient pas PasseMain.exe.");
                Directory.CreateDirectory(Path.GetDirectoryName(PmDir));
                if (Directory.Exists(PmDir)) Directory.Delete(PmDir, true);   // dossier incomplet d'un essai précédent (l'exe manquait)
                Directory.Move(src, PmDir);
                try
                {
                    dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                    dynamic lnk = sh.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "PasseMain.lnk"));
                    lnk.TargetPath = PmExe;
                    lnk.WorkingDirectory = PmDir;
                    lnk.IconLocation = PmExe + ",0";
                    lnk.Description = "PasseMain";
                    lnk.Save();
                }
                catch { }
            }).ContinueWith(t => ui.BeginInvoke(new Action(() =>
            {
                busy = false;
                try { File.Delete(zip); } catch { }
                try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
                if (t.IsFaulted)
                {
                    Program.LogError("PasseMain : installation", t.Exception.GetBaseException());
                    status("Échec : " + t.Exception.GetBaseException().Message);
                }
                else
                {
                    status("Installé, raccourci posé sur le bureau. PasseMain s'ouvre…");
                    Shell.Current.Toast("PasseMain installé", "");
                    Open();
                }
                refresh();
            })));
        }
    }
}
