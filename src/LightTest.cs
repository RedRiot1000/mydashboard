using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;

namespace MyDashboard
{
    /// <summary>--legerete-test rapport : temps de construction, mémoire de toutes les pages, mémoire rendue une fois rangé.</summary>
    public static class LightTest
    {
        public static void Run(string report)
        {
            var sb = new StringBuilder(); int ok = 0, n = 0;
            Action<bool, string> check = (c, name) => { n++; if (c) ok++; sb.AppendLine((c ? "OK    " : "ÉCHEC ") + name); };
            var th = new System.Threading.Thread(() =>
            {
                try
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    var clock = Stopwatch.StartNew();
                    app.Resources.MergedDictionaries.Add((ResourceDictionary)Program.LoadXaml("Theme.xaml"));
                    var shell = new Shell(true);
                    shell.Navigate("home");
                    var v = shell.Find("home").View; v.Measure(new Size(1240, 800)); v.Arrange(new Rect(0, 0, 1240, 800)); v.UpdateLayout();
                    long start = clock.ElapsedMilliseconds;
                    int built = shell.AllModules.Count(m => m.Built);
                    sb.AppendLine("mesure  fenêtre et accueil construits en " + start + " ms ; pages construites au départ : " + built + " sur " + shell.AllModules.Count);
                    check(built <= 3, "Au lancement, seules quelques pages sont construites (les autres attendent qu'on les ouvre)");
                    long homeMem = Light.Mine();

                    foreach (var m in shell.AllModules.Where(x => x.Ready))
                    {
                        try { shell.Navigate(m.Id); var mv = m.View; mv.Measure(new Size(1240, 800)); mv.Arrange(new Rect(0, 0, 1240, 800)); mv.UpdateLayout(); } catch { }
                    }
                    long allMem = Light.Mine();
                    sb.AppendLine("mesure  mémoire : " + homeMem + " Mo avec l'accueil, " + allMem + " Mo avec toutes les pages ouvertes une fois");
                    var r = Light.Trim();
                    sb.AppendLine("mesure  rangé près de l'horloge : " + r.Item1 + " Mo → " + r.Item2 + " Mo");
                    check(r.Item2 > 0 && r.Item2 < r.Item1 / 2, "Rangé : la mémoire rendue à Windows (moins de la moitié reste)");
                    check(Light.LastTrim > DateTime.Now.AddMinutes(-1), "L'heure du dernier rangement est notée");
                    var w = new Window { Width = 100, Height = 100, ShowInTaskbar = false, WindowStyle = WindowStyle.None };
                    check(Light.Away(w), "Fenêtre jamais montrée : comptée comme rangée");
                    w.WindowState = WindowState.Minimized;
                    check(Light.Away(w), "Fenêtre réduite : comptée comme rangée");
                    double c = Light.CpuAverage();
                    check(c >= 0 && c <= 100, "Processeur moyen lisible : " + c.ToString("0.0") + " %");
                    check(Light.Children() != null, "Programmes lancés à côté : lecture sans erreur");
                }
                catch (Exception ex) { check(false, "EXCEPTION " + ex); }
            });
            th.SetApartmentState(System.Threading.ApartmentState.STA); th.Start(); th.Join();
            sb.AppendLine(ok + "/" + n);
            File.WriteAllText(report, sb.ToString(), new UTF8Encoding(true));
        }
    }
}
