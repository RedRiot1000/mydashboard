using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MyDashboard.NotesApp
{
    /// <summary>Rappels des notes : une notification MyDashboard (et Windows si la fenêtre est cachée) à l'heure choisie.</summary>
    public static class Reminders
    {
        static DispatcherTimer timer;
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public static void Init()
        {
            if (timer != null) return;
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            timer.Tick += (s, e) => Check(DateTime.Now);
            timer.Start();
            Check(DateTime.Now);   // rappels passés pendant que MyDashboard était fermé
        }

        /// <summary>Déclenche les rappels arrivés à échéance ; renvoie les pages concernées.</summary>
        public static List<NotePage> Check(DateTime now)
        {
            var due = Store.Pages.Where(p => p.RemindTime() != null && p.RemindTime().Value <= now).ToList();
            foreach (var p in due)
            {
                var late = now - p.RemindTime().Value;
                p.Remind = "";
                var first = (p.Preview ?? "").Split('\n').Select(x => x.Trim()).FirstOrDefault(x => x.Length > 0 && x != p.Title) ?? "";
                if (first.Length > 120) first = first.Substring(0, 120) + "…";
                if (Shell.Current != null && !Shell.Current.Still)
                    Shell.Current.Notify("Rappel : " + (string.IsNullOrWhiteSpace(p.Title) ? "note sans titre" : p.Title), (late.TotalMinutes > 5 ? "(prévu à " + Label(now - late, now) + ") " : "") + first, "notes");
            }
            if (due.Count > 0) Store.Save();
            return due;
        }

        public static void Set(NotePage p, DateTime? when)
        {
            p.Remind = when == null ? "" : when.Value.ToString("o", CultureInfo.InvariantCulture);
            Store.Save();
        }

        /// <summary>« aujourd'hui à 20:00 », « demain à 9:00 », « lundi 8 déc. à 9:00 ».</summary>
        public static string Label(DateTime t, DateTime now)
        {
            string day = t.Date == now.Date ? "aujourd'hui" : t.Date == now.Date.AddDays(1) ? "demain" : t.Date == now.Date.AddDays(-1) ? "hier" : t.ToString("dddd d MMM", Fr);
            return day + " à " + t.ToString("HH:mm");
        }

        /// <summary>Choix tout faits du menu.</summary>
        public static List<KeyValuePair<string, DateTime>> Presets(DateTime now)
        {
            var l = new List<KeyValuePair<string, DateTime>>();
            l.Add(new KeyValuePair<string, DateTime>("Dans 1 heure", now.AddHours(1)));
            var evening = now.Date.AddHours(20);
            if (evening > now.AddMinutes(30)) l.Add(new KeyValuePair<string, DateTime>("Ce soir à 20:00", evening));
            l.Add(new KeyValuePair<string, DateTime>("Demain à 9:00", now.Date.AddDays(1).AddHours(9)));
            var sat = now.Date.AddDays(((int)DayOfWeek.Saturday - (int)now.DayOfWeek + 7) % 7 == 0 ? 7 : ((int)DayOfWeek.Saturday - (int)now.DayOfWeek + 7) % 7).AddHours(10);
            l.Add(new KeyValuePair<string, DateTime>("Samedi à 10:00", sat));
            var mon = now.Date.AddDays(((int)DayOfWeek.Monday - (int)now.DayOfWeek + 7) % 7 == 0 ? 7 : ((int)DayOfWeek.Monday - (int)now.DayOfWeek + 7) % 7).AddHours(9);
            l.Add(new KeyValuePair<string, DateTime>("Lundi à 9:00", mon));
            return l;
        }

        static readonly string[] Days = { "dimanche", "lundi", "mardi", "mercredi", "jeudi", "vendredi", "samedi" };

        /// <summary>
        /// Comprend « 18h », « 18:30 », « demain 9h », « lundi 14h », « 25/12 10h », « 25/12/2026 », « dans 2 h », « dans 30 min ».
        /// Une heure déjà passée aujourd'hui = demain.
        /// </summary>
        public static DateTime? Parse(string s, DateTime now)
        {
            s = Store.Fold(s ?? "").Trim();
            if (s.Length == 0) return null;
            var m = Regex.Match(s, @"^dans\s+(\d+)\s*(h|heures?|min|minutes?|j|jours?)$");
            if (m.Success)
            {
                int n = int.Parse(m.Groups[1].Value);
                var u = m.Groups[2].Value;
                return u.StartsWith("h") ? now.AddHours(n) : u.StartsWith("m") ? now.AddMinutes(n) : now.AddDays(n);
            }
            DateTime? day = null;
            var dm = Regex.Match(s, @"(\d{1,2})/(\d{1,2})(?:/(\d{2,4}))?");
            if (dm.Success)
            {
                int d = int.Parse(dm.Groups[1].Value), mo = int.Parse(dm.Groups[2].Value);
                int y = dm.Groups[3].Success ? int.Parse(dm.Groups[3].Value) : now.Year;
                if (y < 100) y += 2000;
                try { day = new DateTime(y, mo, d); } catch { return null; }
                if (!dm.Groups[3].Success && day.Value < now.Date) day = day.Value.AddYears(1);
                s = s.Remove(dm.Index, dm.Length);
            }
            else if (s.Contains("apres-demain")) { day = now.Date.AddDays(2); s = s.Replace("apres-demain", ""); }
            else if (s.Contains("demain")) { day = now.Date.AddDays(1); s = s.Replace("demain", ""); }
            else if (s.Contains("aujourd'hui") || s.Contains("ce soir")) { day = now.Date; s = s.Replace("aujourd'hui", "").Replace("ce soir", ""); }
            else
                for (int i = 0; i < 7; i++)
                    if (s.Contains(Days[i]))
                    {
                        int add = (i - (int)now.DayOfWeek + 7) % 7; if (add == 0) add = 7;
                        day = now.Date.AddDays(add); s = s.Replace(Days[i], ""); break;
                    }
            s = s.Replace("à", " ").Replace(" a ", " ").Trim();
            int h = 9, mi = 0;
            var tm = Regex.Match(s, @"(\d{1,2})\s*(?:h|:)\s*(\d{2})?");
            bool hasTime = tm.Success;
            if (hasTime)
            {
                h = int.Parse(tm.Groups[1].Value); mi = tm.Groups[2].Success ? int.Parse(tm.Groups[2].Value) : 0;
                if (h > 23 || mi > 59) return null;
                s = s.Remove(tm.Index, tm.Length).Trim();
            }
            if (s.Length > 0 && !Regex.IsMatch(s, @"^[\s,.]*$")) return null;   // des mots pas compris
            if (day == null && !hasTime) return null;
            if (day == null)
            {
                var t = now.Date.AddHours(h).AddMinutes(mi);
                return t <= now ? t.AddDays(1) : t;
            }
            return day.Value.AddHours(h).AddMinutes(mi);
        }
    }

    /// <summary>Lecture des notes sur le téléphone : des pages en plus sur le petit serveur de Colis › Téléphone (même réseau, même QR code).</summary>
    public static class NotesWeb
    {
        static readonly Dictionary<string, List<byte[]>> images = new Dictionary<string, List<byte[]>>();
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public static bool On { get { return ColisApp.PhoneShare.Extra == Route && ColisApp.PhoneShare.Running; } }
        public static string Url { get { return ColisApp.PhoneShare.Url == null ? null : ColisApp.PhoneShare.Url + "/notes"; } }

        public static void Start()
        {
            ColisApp.PhoneShare.Extra = Route;
            ColisApp.PhoneShare.Start();
        }

        public static void Stop()
        {
            if (ColisApp.PhoneShare.Extra == Route) ColisApp.PhoneShare.Extra = null;
            // le serveur reste allumé si Colis partage aussi des fichiers
            if (ColisApp.PhoneShare.Files.Count == 0) ColisApp.PhoneShare.Stop();
        }

        /// <summary>Adresses « /notes… » : la liste, une page, ses images, l'image d'un tableau blanc.</summary>
        public static bool Route(string sub, string query, out string type, out byte[] body)
        {
            type = "text/html; charset=utf-8"; body = null;
            if (!(sub == "/notes" || sub.StartsWith("/notes/"))) return false;
            var parts = sub.Substring(6).Trim('/').Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            try
            {
                var app = Application.Current;
                if (parts.Length == 0) { body = Encoding.UTF8.GetBytes(app.Dispatcher.Invoke(new Func<string>(ListHtml))); return true; }
                var page = app.Dispatcher.Invoke(new Func<NotePage>(() => Store.Pages.FirstOrDefault(p => p.Id == parts[0])));
                if (page == null) return true;
                if (parts.Length == 1) { body = Encoding.UTF8.GetBytes(app.Dispatcher.Invoke(new Func<string>(() => PageHtml(page)))); return true; }
                if (parts.Length == 3 && parts[1] == "img")
                {
                    int n; List<byte[]> l;
                    lock (images) if (int.TryParse(parts[2], out n) && images.TryGetValue(page.Id, out l) && n >= 0 && n < l.Count) { body = l[n]; type = "image/png"; }
                    return true;
                }
                if (parts.Length == 2 && parts[1] == "tableau.png" && page.IsBoard)
                {
                    body = app.Dispatcher.Invoke(new Func<byte[]>(() => BoardPng(page)));
                    type = "image/png";
                    return true;
                }
            }
            catch (Exception ex) { Program.LogError("Notes : page du téléphone", ex); body = Encoding.UTF8.GetBytes(Shell_("Souci", "<p>Impossible d'afficher cette note : " + H(ex.Message) + "</p>", false)); }
            return true;
        }

        static string H(string s) { return WebUtility.HtmlEncode(s ?? ""); }

        static string Shell_(string title, string inner, bool back)
        {
            return "<!doctype html><html lang=\"fr\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>" + H(title) + "</title><style>"
                + "body{margin:0;background:#11131b;color:#eef0f6;font:16px/1.55 -apple-system,Segoe UI,Roboto,sans-serif}main{max-width:720px;margin:0 auto;padding:18px 16px 60px}"
                + "a{color:#fbbf24;text-decoration:none}h1{font-size:24px;margin:6px 0 2px}h2{font-size:21px;margin:18px 0 6px}h3{font-size:18px;margin:14px 0 4px}.meta{color:#8a90a6;font-size:13px}"
                + ".row{display:block;padding:12px 14px;margin:8px 0;border-radius:12px;background:#1b1e2a;color:#eef0f6}.row b{display:block;font-size:16px}.row span{color:#8a90a6;font-size:13px}"
                + ".chk{display:inline-block;width:18px;color:#fbbf24}.done{color:#8a90a6;text-decoration:line-through}img{max-width:100%;border-radius:8px;margin:6px 0}"
                + "p{margin:6px 0}ul,ol{padding-left:22px}.pin{color:#fbbf24}.folder{font-size:12px;color:#8a90a6;text-transform:uppercase;letter-spacing:.06em;margin:18px 2px 2px}"
                + ".hl{background:#fde68a33;border-radius:3px}.bell{color:#f472b6}</style></head><body><main>"
                + (back ? "<a href=\"../notes\">‹ Toutes les notes</a>" : "") + inner + "</main></body></html>";
        }

        static string ListHtml()
        {
            var sb = new StringBuilder("<h1>Mes notes</h1><div class=\"meta\">Lecture seule, depuis le PC · " + DateTime.Now.ToString("HH:mm") + "</div>");
            var pages = Store.Sorted(Store.Pages);
            if (pages.Count == 0) sb.Append("<p>Aucune note pour l'instant.</p>");
            foreach (var grp in pages.GroupBy(p => p.Pinned ? "\u0001" : p.Folder ?? "").OrderBy(g => g.Key == "\u0001" ? "" : g.Key == "" ? "￿" : g.Key))
            {
                sb.Append("<div class=\"folder\">" + (grp.Key == "\u0001" ? "Épinglées" : grp.Key == "" ? "Sans dossier" : H(grp.Key)) + "</div>");
                foreach (var p in grp)
                {
                    var ck = p.Checks();
                    var r = p.RemindTime();
                    var pv = (p.Preview ?? "").Replace("\n", "  ").Replace(NoteEditor.Unchecked, "").Replace(NoteEditor.Checked, "").Trim();
                    if (pv.Length > 90) pv = pv.Substring(0, 90) + "…";
                    sb.Append("<a class=\"row\" href=\"notes/" + p.Id + "\"><b>" + (p.Pinned ? "<span class=\"pin\">★</span> " : "") + H(string.IsNullOrWhiteSpace(p.Title) ? "Sans titre" : p.Title) + "</b><span>"
                        + (p.IsBoard ? "Tableau blanc · " : "") + (ck[1] > 0 ? ck[0] + "/" + ck[1] + " faites · " : "") + (r != null ? "<span class=\"bell\">⏰ " + H(Reminders.Label(r.Value, DateTime.Now)) + "</span> · " : "") + H(pv) + "</span></a>");
                }
            }
            return Shell_("Mes notes", sb.ToString(), false);
        }

        static string PageHtml(NotePage p)
        {
            var sb = new StringBuilder("<h1>" + H(string.IsNullOrWhiteSpace(p.Title) ? "Sans titre" : p.Title) + "</h1><div class=\"meta\">Modifiée " + H(p.ModifiedTime().ToString("dddd d MMMM à HH:mm", Fr))
                + (p.RemindTime() != null ? " · <span class=\"bell\">rappel " + H(Reminders.Label(p.RemindTime().Value, DateTime.Now)) + "</span>" : "") + "</div>");
            if (p.IsBoard) sb.Append("<p><img src=\"" + p.Id + "/tableau.png\" alt=\"tableau blanc\"></p><p class=\"meta\">Touche l'image et écarte deux doigts pour zoomer.</p>");
            else
            {
                var imgs = new List<byte[]>();
                var doc = LoadDoc(p);
                foreach (var b in doc.Blocks) Block(b, sb, imgs, p.Id);
                lock (images) images[p.Id] = imgs;
            }
            return Shell_(p.Title, sb.ToString(), true);
        }

        public static FlowDocument LoadDoc(NotePage p)
        {
            var d = new FlowDocument();
            var f = Store.ContentFile(p);
            if (File.Exists(f))
                using (var s = File.Open(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    new TextRange(d.ContentStart, d.ContentEnd).Load(s, DataFormats.XamlPackage);
            return d;
        }

        static void Block(Block b, StringBuilder sb, List<byte[]> imgs, string id)
        {
            var para = b as Paragraph;
            if (para != null)
            {
                var inner = new StringBuilder();
                foreach (var il in para.Inlines) Inline(il, inner, imgs, id);
                var text = new TextRange(para.ContentStart, para.ContentEnd).Text ?? "";
                double size = para.FontSize;
                foreach (var r in para.Inlines.OfType<Run>()) if (r.FontSize > size) size = r.FontSize;
                if (text.StartsWith(NoteEditor.Checked)) sb.Append("<p class=\"done\">" + inner.ToString().Replace(H(NoteEditor.Checked), "<span class=\"chk\">☑</span>") + "</p>");
                else if (text.StartsWith(NoteEditor.Unchecked)) sb.Append("<p>" + inner.ToString().Replace(H(NoteEditor.Unchecked), "<span class=\"chk\">☐</span>") + "</p>");
                else if (size >= 22) sb.Append("<h2>" + inner + "</h2>");
                else if (size >= 17) sb.Append("<h3>" + inner + "</h3>");
                else sb.Append(text.Trim().Length == 0 && inner.ToString().IndexOf("<img", StringComparison.Ordinal) < 0 ? "<p>&nbsp;</p>" : "<p>" + inner + "</p>");
                return;
            }
            var list = b as List;
            if (list != null)
            {
                bool num = list.MarkerStyle == TextMarkerStyle.Decimal || list.MarkerStyle == TextMarkerStyle.LowerLatin || list.MarkerStyle == TextMarkerStyle.UpperLatin || list.MarkerStyle == TextMarkerStyle.LowerRoman || list.MarkerStyle == TextMarkerStyle.UpperRoman;
                sb.Append(num ? "<ol>" : "<ul>");
                foreach (var li in list.ListItems) { sb.Append("<li>"); foreach (var x in li.Blocks) Block(x, sb, imgs, id); sb.Append("</li>"); }
                sb.Append(num ? "</ol>" : "</ul>");
                return;
            }
            var buc = b as BlockUIContainer;
            if (buc != null) { var img = buc.Child as Image; if (img != null) sb.Append(Img(img, imgs, id)); return; }
            var sec = b as Section;
            if (sec != null) foreach (var x in sec.Blocks) Block(x, sb, imgs, id);
        }

        static void Inline(Inline il, StringBuilder sb, List<byte[]> imgs, string id)
        {
            var run = il as Run;
            if (run != null)
            {
                var t = H(run.Text);
                if (run.FontWeight.ToOpenTypeWeight() >= 600) t = "<b>" + t + "</b>";
                if (run.FontStyle == FontStyles.Italic) t = "<i>" + t + "</i>";
                if (run.TextDecorations != null && run.TextDecorations.Count > 0) t = "<u>" + t + "</u>";
                if (run.Background is SolidColorBrush && ((SolidColorBrush)run.Background).Color.A > 0) t = "<span class=\"hl\">" + t + "</span>";
                sb.Append(t);
                return;
            }
            if (il is LineBreak) { sb.Append("<br>"); return; }
            var span = il as Span;
            if (span != null)
            {
                var inner = new StringBuilder();
                foreach (var x in span.Inlines) Inline(x, inner, imgs, id);
                var t = inner.ToString();
                if (span is Bold || span.FontWeight.ToOpenTypeWeight() >= 600) t = "<b>" + t + "</b>";
                if (span is Italic || span.FontStyle == FontStyles.Italic) t = "<i>" + t + "</i>";
                if (span is Underline) t = "<u>" + t + "</u>";
                sb.Append(t);
                return;
            }
            var iuc = il as InlineUIContainer;
            if (iuc != null) { var img = iuc.Child as Image; if (img != null) sb.Append(Img(img, imgs, id)); }
        }

        static string Img(Image img, List<byte[]> imgs, string id)
        {
            var src = img.Source as BitmapSource;
            if (src == null) return "";
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(src));
            using (var ms = new MemoryStream()) { enc.Save(ms); imgs.Add(ms.ToArray()); }
            return "<img src=\"" + id + "/img/" + (imgs.Count - 1) + "\" alt=\"image\">";
        }

        static byte[] BoardPng(NotePage p)
        {
            var bv = new BoardView(p, false);
            Rect bounds;
            var el = bv.ExportVisual(out bounds);
            double scale = Math.Min(2, 2400 / Math.Max(1, Math.Max(bounds.Width, bounds.Height)));
            var img = Export.Render(el, bounds, scale, new SolidColorBrush(Modules.C("#14161F")));
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(img));
            using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
        }
    }
}
