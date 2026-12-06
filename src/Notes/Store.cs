using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace MyDashboard.NotesApp
{
    /// <summary>Une page du carnet : une note (texte mis en forme) ou un tableau blanc (dessin, formes, post-it, images).</summary>
    public class NotePage
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Kind { get; set; }        // "note" ou "board"
        public string Folder { get; set; }      // "" = sans dossier
        public string Color { get; set; }       // "" ou une couleur #RRGGBB (pastille dans la liste)
        public bool Pinned { get; set; }
        public string Created { get; set; }     // ISO
        public string Modified { get; set; }    // ISO
        public string Preview { get; set; }     // texte brut, pour la recherche et l'aperçu dans la liste

        public bool IsBoard { get { return Kind == "board"; } }

        public DateTime ModifiedTime()
        {
            DateTime d;
            return DateTime.TryParse(Modified, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out d) ? d : DateTime.MinValue;
        }

        public void Touch() { Modified = DateTime.Now.ToString("o", CultureInfo.InvariantCulture); }
    }

    public class NotesIndex
    {
        public List<NotePage> Pages { get; set; }
        public List<string> Folders { get; set; }
    }

    /// <summary>
    /// Le carnet est rangé dans %APPDATA%\MyDashboard\notes : index.json (liste des pages et des dossiers),
    /// puis un fichier par page dans « pages » (note : .note, FlowDocument XamlPackage ; tableau blanc : .board.json)
    /// et les images collées d'un tableau dans « pages\&lt;id&gt;-images ». Sauvegardé avec le reste par Formatage.
    /// </summary>
    public static class Store
    {
        public static bool IsDemo;
        static NotesIndex index;
        public static event Action Changed;

        public static string DirOverride;      // tests : un dossier temporaire
        public static string Dir { get { return DirOverride ?? Path.Combine(AppInfo.Dir, "notes"); } }
        public static void Reset() { index = null; }
        public static string PagesDir { get { return Path.Combine(Dir, "pages"); } }
        static string IndexFile { get { return Path.Combine(Dir, "index.json"); } }

        public static NotesIndex Index
        {
            get
            {
                if (index == null) index = (IsDemo ? null : Json.Load<NotesIndex>(IndexFile)) ?? new NotesIndex();
                if (index.Pages == null) index.Pages = new List<NotePage>();
                if (index.Folders == null) index.Folders = new List<string>();
                return index;
            }
        }

        public static List<NotePage> Pages { get { return Index.Pages; } }
        public static List<string> Folders { get { return Index.Folders; } }

        public static void Save()
        {
            if (!IsDemo) { Directory.CreateDirectory(Dir); Json.Save(IndexFile, Index); }
            var h = Changed; if (h != null) try { h(); } catch { }
        }

        /// <summary>Le fichier de contenu de la page (note : .note ; tableau : .board.json).</summary>
        public static string ContentFile(NotePage p)
        {
            return Path.Combine(PagesDir, p.Id + (p.IsBoard ? ".board.json" : ".note"));
        }

        /// <summary>Le dossier des images collées dans un tableau blanc.</summary>
        public static string ImagesDir(NotePage p) { return Path.Combine(PagesDir, p.Id + "-images"); }

        public static NotePage Create(string kind, string folder)
        {
            var now = DateTime.Now.ToString("o", CultureInfo.InvariantCulture);
            var p = new NotePage
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 12), Kind = kind, Folder = folder ?? "", Color = "", Created = now, Modified = now, Preview = "",
                Title = kind == "board" ? "Tableau du " + DateTime.Now.ToString("dd/MM") : "Note du " + DateTime.Now.ToString("dd/MM")
            };
            Pages.Insert(0, p);
            Save();
            return p;
        }

        /// <summary>Supprime la page : ses fichiers partent à la corbeille de Windows (récupérables).</summary>
        public static void Delete(NotePage p)
        {
            Pages.Remove(p);
            if (!IsDemo)
            {
                foreach (var f in new[] { ContentFile(p) })
                    try { if (File.Exists(f)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); } catch { }
                var d = ImagesDir(p);
                try { if (Directory.Exists(d)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(d, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); } catch { }
            }
            Save();
        }

        /// <summary>Ajoute une ligne à la page « Notes rapides » (créée au besoin) : utilisé par la note rapide.</summary>
        public static NotePage QuickPage()
        {
            var p = Pages.FirstOrDefault(x => x.Kind == "note" && x.Title == "Notes rapides");
            if (p == null)
            {
                p = Create("note", "");
                p.Title = "Notes rapides";
                p.Pinned = true;
                Save();
            }
            return p;
        }

        /// <summary>Pages triées : épinglées d'abord, puis les plus récemment modifiées.</summary>
        public static List<NotePage> Sorted(IEnumerable<NotePage> l)
        {
            return l.OrderByDescending(p => p.Pinned).ThenByDescending(p => p.ModifiedTime()).ToList();
        }

        public static bool Matches(NotePage p, string q)
        {
            if (string.IsNullOrWhiteSpace(q)) return true;
            var words = q.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var hay = Fold((p.Title ?? "") + " " + (p.Folder ?? "") + " " + (p.Preview ?? ""));
            return words.All(w => hay.Contains(Fold(w)));
        }

        /// <summary>Minuscules sans accents, pour chercher « idee » et trouver « Idée ».</summary>
        public static string Fold(string s)
        {
            var n = (s ?? "").ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
            var sb = new System.Text.StringBuilder(n.Length);
            foreach (var c in n) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString();
        }
    }
}
