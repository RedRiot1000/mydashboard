using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media.Imaging;

namespace MyDashboard.NotesApp
{
    /// <summary>--carnet-test rapport.txt : le carnet dans un dossier temporaire (jamais les vraies notes).</summary>
    public static class CarnetTest
    {
        public static void Run(string report)
        {
            var log = new List<string>();
            int ok = 0, total = 0;
            Action<bool, string> check = (b, what) => { total++; if (b) ok++; log.Add((b ? "OK   " : "ÉCHEC ") + what); };
            var dir = Path.Combine(Path.GetTempPath(), "md-carnet-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                if (Application.Current == null)
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    app.Resources.MergedDictionaries.Add((ResourceDictionary)Program.LoadXaml("Theme.xaml"));
                }
                Store.DirOverride = dir; Store.Reset();

                var p = Store.Create("note", "");
                check(Store.Pages.Count == 1 && File.Exists(Path.Combine(dir, "index.json")), "Page créée, index écrit");
                var ed = new NoteEditor(p, false);
                var d = ed.Box.Document;
                d.Blocks.Clear();
                d.Blocks.Add(new Paragraph(new Run("Idée : un carnet")) { FontSize = 24, FontWeight = FontWeights.Bold });
                d.Blocks.Add(new Paragraph(new Run(NoteEditor.Unchecked + " acheter une clé USB")));
                d.Blocks.Add(new Paragraph(new Run("Accents : éàçù « ok »")));
                ed.Save(); Store.Save();
                check(File.Exists(Store.ContentFile(p)), "Note enregistrée");
                check(p.Preview.Contains("clé USB") && p.Preview.Contains("éàçù"), "Aperçu pour la recherche (accents compris)");

                var ed2 = new NoteEditor(p, false);
                var txt = NoteEditor.PlainText(ed2.Box.Document);
                check(txt.Contains("Idée : un carnet") && txt.Contains(NoteEditor.Unchecked + " acheter"), "Relue à l'identique");
                var first = ed2.Box.Document.Blocks.FirstBlock as Paragraph;
                check(first != null && first.FontSize == 24, "Titre gardé");

                Store.Reset();
                check(Store.Pages.Count == 1 && Store.Pages[0].Id == p.Id, "Index relu");
                check(Store.Matches(Store.Pages[0], "IDEE carnet") && !Store.Matches(Store.Pages[0], "fusée"), "Recherche sans accents ni majuscules");

                var q = Store.QuickPage();
                NoteEditor.Append(q, "rappeler Léo\nIP du serveur");
                Store.Save();
                var qt = NoteEditor.PlainText(new NoteEditor(q, false).Box.Document);
                check(q.Pinned && q.Title == "Notes rapides" && qt.Contains("rappeler Léo") && qt.Contains("IP du serveur"), "Note rapide ajoutée et épinglée");
                NoteEditor.Append(q, "deuxième");
                check(NoteEditor.PlainText(new NoteEditor(q, false).Box.Document).Contains("rappeler Léo"), "La 2e note rapide garde la 1re");
                check(Store.QuickPage() == q, "Une seule page « Notes rapides »");

                var pages = ed2.RenderPages(96);
                check(pages.Count >= 1 && pages[0].PixelWidth == 794, "Note rendue en page A4");
                var pdf = Path.Combine(dir, "export.pdf");
                Export.Pdf(pages, 96, pdf);
                var head = File.ReadAllBytes(pdf);
                var s = System.Text.Encoding.ASCII.GetString(head);
                check(s.StartsWith("%PDF-1.4") && s.Contains("/DCTDecode") && s.TrimEnd().EndsWith("%%EOF"), "PDF écrit (" + head.Length / 1024 + " Ko)");
                var png = Path.Combine(dir, "export.png");
                Export.Png(Export.Stack(pages), png);
                check(new FileInfo(png).Length > 1000, "PNG écrit");

                var b = Store.Create("board", "Jeux");
                var bv = new BoardView(b, false);
                bv.Save(); Store.Save();
                Rect r;
                var el = bv.ExportVisual(out r);
                var img = Export.Render(el, r, 1, System.Windows.Media.Brushes.Black);
                check(img.PixelWidth > 0, "Tableau exporté en image");

                Store.Delete(p);
                check(!Store.Pages.Contains(p) && !File.Exists(Store.ContentFile(p)), "Page supprimée (corbeille)");
                check(Export.SafeName("a/b:c?") == "a-b-c-", "Nom de fichier propre");
            }
            catch (Exception e) { check(false, "Exception : " + e); }
            finally
            {
                Store.DirOverride = null; Store.Reset();
                try { Directory.Delete(dir, true); } catch { }
            }
            log.Add(ok + "/" + total + " contrôles réussis");
            File.WriteAllLines(report, log);
        }
    }
}
