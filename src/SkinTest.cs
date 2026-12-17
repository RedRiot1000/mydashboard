using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace MyDashboard
{
    /// <summary>--styles-test rapport : les styles visuels se tiennent (lisibles, complets, appliqués sans relancer).</summary>
    public static class SkinTest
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
                    app.Resources.MergedDictionaries.Add((ResourceDictionary)Program.LoadXaml("Theme.xaml"));
                    Func<string, Color> col = k => ((SolidColorBrush)app.Resources[k]).Color;
                    Func<string, double> rad = k => ((CornerRadius)app.Resources[k]).TopLeft;
                    var names = new[] { "Pop", "SideFill", "CardFill", "CardLine", "SubText", "FaintText" }; var sizes = new[] { "CardRadius", "TileRadius", "BtnRadius", "SegRadius", "NavRadius" };
                    var was = names.Select(col).ToList(); var wasR = sizes.Select(rad).ToList();
                    Skin.Know(Modules.CreateAll());
                    var set = new Settings();
                    Skin.Apply(set);
                    check(names.Select(col).SequenceEqual(was) && sizes.Select(rad).SequenceEqual(wasR) && Skin.Glow == 1, "Origine : exactement les valeurs d'avant");
                    check(Skin.All.Select(x => x.Id).Distinct().Count() == Skin.All.Count && Skin.All.Select(x => x.Name).Distinct().Count() == Skin.All.Count && Skin.Get("inconnu").Id == "" && Skin.Get(null).Id == "", "Styles : noms uniques, un style inconnu redonne l'origine");

                    var low = Skin.All.Where(d => d.Bg.Any(b => Skin.Contrast(b, Modules.C("#F4F4F8")) < 12 || Skin.Contrast(b, d.Sub) < 5.5 || Skin.Contrast(b, d.Faint) < 3) || Skin.Contrast(d.Pop, d.Sub) < 5).Select(d => d.Name).ToList();
                    check(low.Count == 0, "Lisible : textes clairs et gris sur chaque fond" + (low.Count > 0 ? " (" + string.Join(", ", low) + ")" : ""));
                    var pale = Skin.All.Where(d => d.Accent != null && d.Accent.Any(a => Skin.Contrast(a, Colors.White) < 3)).Select(d => d.Name).ToList();
                    check(pale.Count == 0, "Lisible : texte blanc sur les boutons de chaque style" + (pale.Count > 0 ? " (" + string.Join(", ", pale) + ")" : ""));
                    check(new[] { "#FFFFFF", "#FFFF00", "#000000", "#00FFCC", "#101010", "#808080" }.All(h => { var c = Skin.From(Skin.Parse(h).Value)[1]; return Skin.Contrast(c, Colors.White) >= 3.2 && Skin.Contrast(c, Colors.Black) >= 2.6; }), "Ma couleur : trop claire ou trop sombre, elle est ramenée à une teinte lisible");
                    check(Skin.Parse("rouge") == null && Skin.Parse("#12345") == null && Skin.Parse("#GGGGGG") == null && Skin.Parse(null) == null && Skin.Parse("#FF8000") != null, "Ma couleur : une valeur abîmée est ignorée");

                    var tool = Modules.CreateAll().First(m => m.Id == "colis").Colors;
                    var host = new Grid(); var tile = Ui.GlyphTile("x", 40, 18, 12, tool); var alarm = Ui.GlyphTile("x", 40, 18, 12, Modules.Alarm); var card = Ui.Card(null, new Thickness(0));
                    host.Children.Add(tile); host.Children.Add(alarm); host.Children.Add(card);
                    var win = new Window { Content = host };          // jamais affichée : elle reçoit les changements comme la vraie fenêtre
                    var away = new Grid(); var lost = Ui.GlyphTile("x", 40, 18, 12, tool); var lostCard = Ui.Card(null, new Thickness(0)); away.Children.Add(lost); away.Children.Add(lostCard);   // page déjà construite, pas affichée
                    host.Children.Add(away); host.Children.Remove(away);
                    Func<Border, Color> mid = b => ((GradientBrush)b.Background).GradientStops[1].Color;
                    bool own = mid(tile) == tool[1];
                    set.Style = "ocean"; Skin.Apply(set);
                    check(own && mid(tile) == Skin.Get("ocean").Accent[1] && ((DropShadowEffect)tile.Effect).Color == Skin.Get("ocean").Accent[1], "Pastille d'un outil : déjà dessinée, elle suit le nouveau style");
                    host.Children.Add(away);
                    check(mid(lost) == Skin.Get("ocean").Accent[1], "Page cachée pendant le changement : à jour quand on la rouvre");
                    check(mid(alarm) == Modules.Alarm[1], "Pastille d'alerte : elle reste rouge");
                    set.StyleAccent = Skin.PerTool; Skin.Apply(set); bool per = mid(tile) == tool[1];
                    set.StyleAccent = "#DB2777"; Skin.Apply(set);
                    check(per && mid(tile) == Skin.From(Modules.C("#DB2777"))[1], "Couleurs : une par outil, ou la mienne partout");
                    set.StyleAccent = "n'importe quoi"; Skin.Apply(set);
                    check(mid(tile) == Skin.Get("ocean").Accent[1], "Couleurs : un réglage abîmé redonne celles du style");
                    set.StyleAccent = ""; set.StyleHalo = "0"; set.StyleCorners = "d"; Skin.Apply(set); bool flat = Skin.Glow == 0 && card.CornerRadius.TopLeft == 5 && rad("BtnRadius") == 4;
                    set.StyleHalo = "2"; set.StyleCorners = "r"; Skin.Apply(set);
                    check(flat && Skin.Glow > 2 && card.CornerRadius.TopLeft == 24, "Halos et coins : réglables par-dessus le style");
                    set.Style = "neon"; Skin.Apply(set); bool neon = Skin.PageLine(tool) != null; set.Style = "verre"; Skin.Apply(set);
                    check(neon && Skin.PageLine(tool) == null && card.Background is LinearGradientBrush, "Néon : bords colorés ; Verre : cartes en dégradé");
                    int drawn = 0; foreach (var d in Skin.All) { var v = Skin.Preview(d); v.Measure(new Size(160, 100)); v.Arrange(new Rect(0, 0, 160, 100)); drawn++; }
                    check(drawn == Skin.All.Count, "Aperçus : les " + drawn + " se dessinent");
                    set.Style = null; set.StyleHalo = null; set.StyleCorners = null; set.StyleAccent = null; Skin.Apply(set);
                    check(names.Select(col).SequenceEqual(was) && sizes.Select(rad).SequenceEqual(wasR) && mid(tile) == tool[1], "Retour à l'origine : tout revient");
                    win.Close();
                }
                catch (Exception ex) { check(false, "EXCEPTION " + ex); }
            });
            th.SetApartmentState(System.Threading.ApartmentState.STA); th.Start(); th.Join();
            sb.AppendLine(ok + "/" + n);
            File.WriteAllText(report, sb.ToString(), Encoding.UTF8);
        }
    }
}
