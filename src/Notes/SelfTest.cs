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

                // ---- images collées : gardées dans la note
                var pi = Store.Create("note", "");
                var edi = new NoteEditor(pi, false);
                edi.Box.Document.Blocks.Clear();
                edi.Box.Document.Blocks.Add(new Paragraph(new Run("Avec une image")));
                edi.Box.CaretPosition = edi.Box.Document.ContentEnd;
                var bmp = BitmapSource.Create(64, 32, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, Enumerable.Repeat((byte)200, 64 * 32 * 4).ToArray(), 64 * 4);
                edi.InsertImage(bmp);
                edi.Box.CaretPosition.InsertTextInRun(NoteEditor.Checked + " fait");
                edi.Save(); Store.Save();
                var back = new NoteEditor(pi, false).Box.Document;
                var imgBlock = back.Blocks.OfType<BlockUIContainer>().FirstOrDefault();
                var bi = imgBlock != null ? imgBlock.Child as System.Windows.Controls.Image : null;
                check(bi != null && bi.Source is BitmapSource && ((BitmapSource)bi.Source).PixelWidth == 64, "Image collée enregistrée et relue (" + new FileInfo(Store.ContentFile(pi)).Length / 1024 + " Ko)");

                // ---- page du téléphone
                string type; byte[] body;
                check(NotesWeb.Route("/notes", "", out type, out body) && body != null && System.Text.Encoding.UTF8.GetString(body).Contains("1/1 faites") && System.Text.Encoding.UTF8.GetString(body).Contains("Notes rapides"), "Téléphone : liste des notes");
                check(NotesWeb.Route("/notes/" + pi.Id, "", out type, out body) && System.Text.Encoding.UTF8.GetString(body).Contains("<img src=\"" + pi.Id + "/img/0\"") && System.Text.Encoding.UTF8.GetString(body).Contains("class=\"done\""), "Téléphone : une note, avec son image et sa case cochée");
                check(NotesWeb.Route("/notes/" + pi.Id + "/img/0", "", out type, out body) && type == "image/png" && body.Length > 50, "Téléphone : l'image servie en PNG");
                check(NotesWeb.Route("/notes/" + b.Id + "/tableau.png", "", out type, out body) && type == "image/png" && body.Length > 200, "Téléphone : tableau blanc en image");
                check(NotesWeb.Route("/notes/inconnue", "", out type, out body) && body == null && !NotesWeb.Route("/autre", "", out type, out body), "Téléphone : page inconnue → introuvable ; autre adresse laissée à Colis");
                check(pi.Checks()[0] == 1 && pi.Checks()[1] == 1, "Cases comptées (1/1)");
                check(Store.Snippet(pi, "image") != null && Store.Snippet(pi, "image").Contains("Avec une image"), "Extrait autour du mot cherché");

                // ---- rappels
                var now = new DateTime(2026, 12, 6, 15, 0, 0);   // dimanche
                Func<string, DateTime?> parse = x => Reminders.Parse(x, now);
                check(parse("18h") == new DateTime(2026, 12, 6, 18, 0, 0) && parse("9h") == new DateTime(2026, 12, 7, 9, 0, 0), "« 18h » = ce soir ; « 9h » déjà passée = demain");
                check(parse("demain 18:30") == new DateTime(2026, 12, 7, 18, 30, 0) && parse("demain à 7h") == new DateTime(2026, 12, 7, 7, 0, 0), "« demain 18:30 », « demain à 7h »");
                check(parse("lundi 14h") == new DateTime(2026, 12, 7, 14, 0, 0) && parse("dimanche 10h") == new DateTime(2026, 12, 13, 10, 0, 0), "Jour de la semaine (« dimanche » un dimanche = le suivant)");
                check(parse("25/12 10h") == new DateTime(2026, 12, 25, 10, 0, 0) && parse("3/1") == new DateTime(2027, 1, 3, 9, 0, 0), "Date « 25/12 10h » ; « 3/1 » passée → l'an prochain à 9h");
                check(parse("dans 2 h") == now.AddHours(2) && parse("dans 30 min") == now.AddMinutes(30), "« dans 2 h », « dans 30 min »");
                check(parse("n'importe quoi") == null && parse("25h") == null && parse("") == null, "Phrases pas comprises refusées");
                Reminders.Set(pi, now.AddMinutes(-1));
                Reminders.Set(q, now.AddHours(3));
                var fired = Reminders.Check(now);
                check(fired.Count == 1 && fired[0] == pi && string.IsNullOrEmpty(pi.Remind) && q.RemindTime() == now.AddHours(3), "Rappel échu déclenché une seule fois, l'autre attend");
                check(Reminders.Check(now).Count == 0, "Pas de second déclenchement");
                check(Reminders.Presets(now).Count == 5 && Reminders.Presets(now)[1].Value == new DateTime(2026, 12, 6, 20, 0, 0), "Choix tout faits (ce soir 20:00…)");
                Store.Reset();
                check(Store.Pages.First(x => x.Id == q.Id).RemindTime() == now.AddHours(3), "Rappel enregistré dans l'index");

                Store.Delete(Store.Pages.First(x => x.Id == p.Id));
                check(!Store.Pages.Any(x => x.Id == p.Id) && !File.Exists(Store.ContentFile(p)), "Page supprimée (corbeille)");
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
