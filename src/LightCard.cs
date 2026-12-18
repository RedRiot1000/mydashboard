using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace MyDashboard
{
    /// <summary>Carte « Ce que MyDashboard consomme » de la page Réglages : mémoire, processeur, programmes lancés à côté.</summary>
    public class LightCard : StackPanel
    {
        readonly TextBlock mem, cpu, kids, note;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        bool reading;

        public LightCard()
        {
            var t = Ui.Text("Rangé près de l'horloge ou réduit, MyDashboard rend tout seul à Windows la mémoire dont il n'a pas besoin (au bout de " + Light.AfterSeconds + " secondes), "
                + "et les pages cachées s'arrêtent. Les outils qui surveillent continuent : tampon de clips, Régie, veille de sites…", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 0, 0, 14));
            t.TextWrapping = TextWrapping.Wrap;
            Children.Add(t);
            var g = new Grid();
            for (int i = 0; i < 3; i++) g.ColumnDefinitions.Add(new ColumnDefinition());
            mem = Stat(g, 0, "Mémoire"); cpu = Stat(g, 1, "Processeur (moyenne)"); kids = Stat(g, 2, "Lancés à côté");
            Children.Add(g);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
            var b = Ui.Button("Ghost", Ui.IconLabel("\uE74D", "Libérer la mémoire maintenant"), Free);
            row.Children.Add(b);
            note = Ui.Text("", 12.5, FontWeights.Normal, "SubText", new Thickness(14, 0, 0, 0)); note.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(note);
            Children.Add(row);
            timer.Tick += (s, e) => Read();
            IsVisibleChanged += (s, e) => { if (IsVisible) { Read(); if (!Shell.Current.Still) timer.Start(); } else timer.Stop(); };
            Read();
        }

        TextBlock Stat(Grid g, int col, string label)
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text(label, 11.5, FontWeights.Normal, "FaintText", new Thickness(0, 0, 0, 2)));
            var v = Ui.Text("…", 18, FontWeights.SemiBold, "Text", new Thickness(0));
            sp.Children.Add(v);
            Grid.SetColumn(sp, col); g.Children.Add(sp);
            return v;
        }

        void Read()
        {
            mem.Text = Light.Mine() + " Mo";
            double c = Light.CpuAverage();
            cpu.Text = c < 0 ? "?" : c < 0.1 ? "moins de 0,1 %" : c.ToString("0.#") + " % du PC";
            if (reading) return;
            reading = true;
            if (Shell.Current.Still) { Show(Light.Children()); reading = false; return; }
            Task.Run(() => Light.Children()).ContinueWith(r => Dispatcher.BeginInvoke(new Action(() => { reading = false; Show(r.Result); })));
        }

        void Show(System.Collections.Generic.List<Tuple<string, long>> list)
        {
            var real = list.Where(x => !x.Item1.Equals("conhost.exe", StringComparison.OrdinalIgnoreCase)).ToList();
            if (real.Count == 0) { kids.Text = "rien"; kids.ToolTip = null; return; }
            kids.Text = real.Sum(x => x.Item2) + " Mo";
            kids.ToolTip = string.Join("\n", real.Select(x => Name(x.Item1) + " : " + x.Item2 + " Mo"));
        }

        static string Name(string exe)
        {
            return exe.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase) ? "ffmpeg (tampon de clips de Capture)" : exe;
        }

        void Free()
        {
            var r = Light.Trim();
            note.Text = r.Item1 > 0 && r.Item2 >= 0 ? "Fait : " + r.Item1 + " Mo → " + r.Item2 + " Mo." : "Fait.";
            Read();
        }
    }
}
