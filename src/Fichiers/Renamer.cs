using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MyDashboard.FichiersApp
{
    /// <summary>Les règles du renommage en masse (appliquées dans cet ordre).</summary>
    public class RenameRules
    {
        public string Find = "", Replace = "";
        public bool UseRegex, MatchCase;
        public string Prefix = "", Suffix = "";
        public int Case;            // 0 garder, 1 minuscules, 2 MAJUSCULES, 3 Chaque Mot, 4 Première lettre seule
        public bool Clean;          // espaces en trop, « _ » et « . » entre les mots → espaces
        public int Number;          // 0 non, 1 avant, 2 après, 3 à la place du nom
        public int NumberStart = 1, NumberDigits = 2;
        public int Date;            // 0 non, 1 avant, 2 après
        public bool DateTaken = true;   // date de prise de vue des photos (sinon date de modification)
        public string DateFormat = "yyyy-MM-dd";
        public string Sep = " ";    // entre le nom, le numéro et la date
        public int Ext;             // 0 garder, 1 minuscules, 2 changer
        public string NewExt = "";
        public int Order;           // 0 nom, 1 date de modification, 2 date de prise de vue
    }

    public class RenameItem
    {
        public string Path;
        public DateTime Modified;
        public DateTime? Taken;
        public bool TakenRead;
        public string NewName, Problem;
        public string Name { get { return System.IO.Path.GetFileName(Path); } }
        public string Dir { get { return System.IO.Path.GetDirectoryName(Path); } }
        public bool Changed { get { return NewName != null && NewName != Name; } }
    }

    public class RenameStep { public string From, To; }

    public static class Renamer
    {
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        static readonly string[] PhotoExt = { ".jpg", ".jpeg", ".tif", ".tiff", ".png", ".heic" };

        public static RenameItem Item(string path)
        {
            var it = new RenameItem { Path = path };
            try { it.Modified = File.GetLastWriteTime(path); } catch { }
            return it;
        }

        /// <summary>Date de prise de vue (EXIF) d'une photo, lue une seule fois. null si absente.</summary>
        public static DateTime? Taken(RenameItem it)
        {
            if (it.TakenRead) return it.Taken;
            it.TakenRead = true;
            if (!PhotoExt.Contains(System.IO.Path.GetExtension(it.Path).ToLowerInvariant())) return null;
            try
            {
                using (var fs = File.OpenRead(it.Path))
                using (var img = System.Drawing.Image.FromStream(fs, false, false))
                    foreach (var id in new[] { 0x9003, 0x9004, 0x0132 })
                        if (img.PropertyIdList.Contains(id))
                        {
                            var s = Encoding.ASCII.GetString(img.GetPropertyItem(id).Value).Trim('\0', ' ');
                            DateTime d;
                            if (DateTime.TryParseExact(s, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) { it.Taken = d; break; }
                        }
            }
            catch { }
            return it.Taken;
        }

        public static List<RenameItem> Sorted(List<RenameItem> items, int order)
        {
            if (order == 1) return items.OrderBy(i => i.Modified).ThenBy(i => i.Name, Natural.Instance).ToList();
            if (order == 2) return items.OrderBy(i => Taken(i) ?? i.Modified).ThenBy(i => i.Name, Natural.Instance).ToList();
            return items.OrderBy(i => i.Name, Natural.Instance).ToList();
        }

        /// <summary>Calcule le nouveau nom de chaque fichier (dans l'ordre choisi) et repère les soucis. exists : le fichier existe-t-il déjà sur le disque ?</summary>
        public static List<RenameItem> Preview(List<RenameItem> items, RenameRules r, Func<string, bool> exists = null)
        {
            if (exists == null) exists = p => File.Exists(p) || Directory.Exists(p);
            var list = Sorted(items, r.Order);
            Regex rx = null;
            string rxError = null;
            if (r.Find.Length > 0)
            {
                try { rx = new Regex(r.UseRegex ? r.Find : Regex.Escape(r.Find), r.MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase); }
                catch (ArgumentException ex) { rxError = "expression invalide : " + ex.Message; }
            }
            int n = r.NumberStart;
            int digits = Math.Max(r.NumberDigits, (r.NumberStart + list.Count - 1).ToString().Length);
            foreach (var it in list)
            {
                it.Problem = null;
                string name = it.Name;
                string ext = System.IO.Path.GetExtension(name);
                string b = name.Substring(0, name.Length - ext.Length);
                if (rxError != null) { it.NewName = name; it.Problem = rxError; continue; }
                if (rx != null) b = rx.Replace(b, r.UseRegex ? r.Replace : r.Replace.Replace("$", "$$"));
                if (r.Clean) b = Regex.Replace(Regex.Replace(b, @"[_.]+", " "), @"\s{2,}", " ").Trim();
                b = ApplyCase(b, r.Case);
                string num = r.Number > 0 ? n.ToString().PadLeft(digits, '0') : null;
                n++;
                if (r.Number == 3) b = num;
                string date = null;
                if (r.Date > 0)
                {
                    var d = r.DateTaken ? (Taken(it) ?? it.Modified) : it.Modified;
                    try { date = d.ToString(r.DateFormat, Fr); } catch { date = d.ToString("yyyy-MM-dd"); }
                }
                var parts = new List<string>();
                if (r.Date == 1) parts.Add(date);
                if (r.Number == 1) parts.Add(num);
                if (b.Length > 0) parts.Add(b);
                if (r.Number == 2) parts.Add(num);
                if (r.Date == 2) parts.Add(date);
                b = r.Prefix + string.Join(r.Sep, parts) + r.Suffix;
                if (r.Ext == 1) ext = ext.ToLowerInvariant();
                else if (r.Ext == 2) { var ne = r.NewExt.Trim().TrimStart('.'); ext = ne.Length == 0 ? "" : "." + ne; }
                it.NewName = (b + ext).TrimEnd(' ', '.');
                if (it.NewName.Length == 0 || b.Trim().Length == 0) it.Problem = "nom vide";
                else if (it.NewName.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0) it.Problem = "caractère interdit (\\ / : * ? \" < > |)";
                else if (it.NewName.Length > 240) it.Problem = "nom trop long";
            }
            // deux fichiers qui finiraient avec le même nom, ou un fichier qui existe déjà à côté
            var mine = new HashSet<string>(list.Select(i => i.Path), StringComparer.OrdinalIgnoreCase);
            foreach (var g in list.Where(i => i.Problem == null).GroupBy(i => System.IO.Path.Combine(i.Dir, i.NewName), StringComparer.OrdinalIgnoreCase))
            {
                if (g.Count() > 1) { foreach (var i in g) i.Problem = "même nom qu'un autre fichier de la liste"; continue; }
                var it = g.First();
                if (!it.Changed) continue;
                if (!mine.Contains(g.Key) && exists(g.Key) && !string.Equals(g.Key, it.Path, StringComparison.OrdinalIgnoreCase))
                    it.Problem = "un fichier de ce nom existe déjà dans le dossier";
            }
            return list;
        }

        public static string ApplyCase(string s, int mode)
        {
            switch (mode)
            {
                case 1: return s.ToLower(Fr);
                case 2: return s.ToUpper(Fr);
                case 3: return Regex.Replace(s.ToLower(Fr), @"(^|[\s\-_(\[])(\p{L})", m => m.Groups[1].Value + m.Groups[2].Value.ToUpper(Fr));
                case 4: { var l = s.ToLower(Fr); var m = Regex.Match(l, @"\p{L}"); return m.Success ? l.Substring(0, m.Index) + l.Substring(m.Index, 1).ToUpper(Fr) + l.Substring(m.Index + 1) : l; }
                default: return s;
            }
        }

        // ================================================================== appliquer / annuler

        static string Dir { get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard", "fichiers"); } }
        static string UndoFile { get { return System.IO.Path.Combine(Dir, "dernier-renommage.json"); } }

        /// <summary>Renomme pour de bon (les fichiers sans souci). Passe par des noms provisoires : « a ↔ b » marche. Renvoie le nombre fait et les erreurs.</summary>
        public static int Apply(List<RenameItem> items, List<string> errors)
        {
            var todo = items.Where(i => i.Changed && i.Problem == null).Select(i => new RenameStep { From = i.Path, To = System.IO.Path.Combine(i.Dir, i.NewName) }).ToList();
            var done = Run(todo, errors);
            if (done.Count > 0) SaveUndo(done);
            return done.Count;
        }

        static List<RenameStep> Run(List<RenameStep> todo, List<string> errors)
        {
            var tmp = new List<KeyValuePair<RenameStep, string>>();
            foreach (var s in todo)
            {
                var t = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(s.From), ".md-renommage-" + Guid.NewGuid().ToString("N").Substring(0, 10));
                try { Move(s.From, t); tmp.Add(new KeyValuePair<RenameStep, string>(s, t)); }
                catch (Exception ex) { errors.Add(System.IO.Path.GetFileName(s.From) + " : " + ex.Message); }
            }
            var done = new List<RenameStep>();
            foreach (var p in tmp)
            {
                try { Move(p.Value, p.Key.To); done.Add(p.Key); }
                catch (Exception ex)
                {
                    errors.Add(System.IO.Path.GetFileName(p.Key.From) + " : " + ex.Message);
                    try { Move(p.Value, p.Key.From); } catch { errors.Add("ATTENTION : " + System.IO.Path.GetFileName(p.Key.From) + " est resté sous le nom " + System.IO.Path.GetFileName(p.Value)); }
                }
            }
            return done;
        }

        static void Move(string a, string b)
        {
            if (Directory.Exists(a)) Directory.Move(a, b); else File.Move(a, b);
        }

        static void SaveUndo(List<RenameStep> done)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(UndoFile, new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "When", DateTime.Now.ToString("o") }, { "Steps", done } }), Encoding.UTF8);
            }
            catch { }
        }

        public static List<RenameStep> LastSteps(out DateTime when)
        {
            when = DateTime.MinValue;
            try
            {
                if (!File.Exists(UndoFile)) return null;
                var d = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(UndoFile, Encoding.UTF8)) as Dictionary<string, object>;
                DateTime.TryParse(Convert.ToString(d["When"]), null, DateTimeStyles.RoundtripKind, out when);
                return ((object[])d["Steps"]).OfType<Dictionary<string, object>>().Select(x => new RenameStep { From = Convert.ToString(x["From"]), To = Convert.ToString(x["To"]) }).ToList();
            }
            catch { return null; }
        }

        /// <summary>Remet les noms d'avant le dernier renommage (seulement les fichiers qui portent encore le nouveau nom).</summary>
        public static int Undo(List<string> errors)
        {
            DateTime when;
            var steps = LastSteps(out when);
            if (steps == null || steps.Count == 0) return 0;
            var back = new List<RenameStep>();
            foreach (var s in steps)
            {
                if (!File.Exists(s.To) && !Directory.Exists(s.To)) { errors.Add(System.IO.Path.GetFileName(s.To) + " : introuvable (déplacé ou supprimé depuis)"); continue; }
                back.Add(new RenameStep { From = s.To, To = s.From });
            }
            // un fichier a pris entre-temps l'ancien nom : on ne l'écrase pas
            var moving = new HashSet<string>(back.Select(b => b.From), StringComparer.OrdinalIgnoreCase);
            foreach (var b in back.ToList())
                if ((File.Exists(b.To) || Directory.Exists(b.To)) && !moving.Contains(b.To)) { errors.Add(System.IO.Path.GetFileName(b.To) + " : ce nom est déjà repris"); back.Remove(b); }
            int n = Run(back, errors).Count;
            try { File.Delete(UndoFile); } catch { }
            return n;
        }
    }

    /// <summary>Tri « naturel » : photo 2 avant photo 10.</summary>
    public class Natural : IComparer<string>
    {
        public static readonly Natural Instance = new Natural();
        public int Compare(string a, string b)
        {
            a = a ?? ""; b = b ?? "";
            int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                {
                    int si = i, sj = j;
                    while (i < a.Length && char.IsDigit(a[i])) i++;
                    while (j < b.Length && char.IsDigit(b[j])) j++;
                    string na = a.Substring(si, i - si).TrimStart('0'), nb = b.Substring(sj, j - sj).TrimStart('0');
                    if (na.Length != nb.Length) return na.Length - nb.Length;
                    int c = string.CompareOrdinal(na, nb);
                    if (c != 0) return c;
                }
                else
                {
                    int c = string.Compare(a[i].ToString(), b[j].ToString(), StringComparison.CurrentCultureIgnoreCase);
                    if (c != 0) return c;
                    i++; j++;
                }
            }
            return (a.Length - i) - (b.Length - j);
        }
    }
}
