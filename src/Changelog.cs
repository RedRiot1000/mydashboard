using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace MyDashboard
{
    /// <summary>Une ligne des notes. Niveau 0 : un genre (« Nouveau », « Corrigé »…), 1 : un changement, 2 et plus : son détail.</summary>
    public class NoteLine { public int Level; public string Text; }

    /// <summary>Une version de l'historique (NOUVEAUTES.md, intégré à l'exe).</summary>
    public class Release
    {
        public Version Version;
        public string Date = "";
        public string Summary = "";                       // la ligne « > … » : l'essentiel en une phrase
        public List<NoteLine> Lines = new List<NoteLine>();

        /// <summary>Le résumé ; pour les vieilles versions qui n'en ont pas, les titres de leurs changements.</summary>
        public string Short
        {
            get
            {
                if (Summary.Length > 0) return Summary;
                var titles = Lines.Where(l => l.Level == 1).Select(l =>
                {
                    var m = Regex.Match(l.Text, @"^\*\*(.+?)\*\*");
                    string s = (m.Success ? m.Groups[1].Value : l.Text).Replace("**", "").Replace("`", "").Trim().TrimEnd('.', ':', ' ');
                    if (s.Length <= 90) return s;
                    int cut = s.LastIndexOf(' ', 88);
                    return s.Substring(0, cut > 40 ? cut : 88).TrimEnd(',', ' ') + "…";
                }).ToList();
                return string.Join("  ·  ", titles.Take(4)) + (titles.Count > 4 ? "  ·  …" : "");
            }
        }
        public string Name { get { return Version.ToString(); } }
    }

    /// <summary>
    /// Historique des mises à jour. Format de NOUVEAUTES.md :
    ///   ## 1.2.3 — date
    ///   > l'essentiel en une phrase
    ///   ### Nouveau (ou Amélioré, Corrigé, Bon à savoir)
    ///   - **un changement.** Ce que ça change pour l'utilisateur
    ///     - un détail
    /// Le résumé et les genres sont facultatifs (les vieilles versions n'en ont pas toutes).
    /// </summary>
    public static class Changelog
    {
        static List<Release> all;

        /// <summary>Versions déjà sorties (jusqu'à celle-ci), la plus récente d'abord.</summary>
        public static List<Release> All
        {
            get
            {
                if (all == null)
                {
                    var current = new Version(AppInfo.Version);
                    all = Parse(Read()).Where(r => r.Version <= current).OrderByDescending(r => r.Version).ToList();
                }
                return all;
            }
        }

        static string Read()
        {
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("MyDashboard.NOUVEAUTES.md"))
                using (var r = new StreamReader(s, Encoding.UTF8))
                    return r.ReadToEnd();
            }
            catch { return ""; }
        }

        public static List<Release> Parse(string text)
        {
            var list = new List<Release>();
            Release cur = null;
            foreach (var raw in text.Replace("\r", "").Split('\n'))
            {
                var line = raw.Trim();
                if (line.StartsWith("## "))
                {
                    cur = null;
                    var head = line.Substring(3).Trim();
                    int cut = head.IndexOfAny(new[] { '—', '–', '-' });
                    var ver = (cut > 0 ? head.Substring(0, cut) : head).Trim().TrimStart('v', 'V');
                    Version v;
                    if (!Version.TryParse(ver, out v)) continue;
                    cur = new Release { Version = v, Date = cut > 0 ? head.Substring(cut + 1).Trim() : "" };
                    list.Add(cur);
                }
                else if (cur == null || line.Length == 0) continue;
                else if (line.StartsWith("### ")) cur.Lines.Add(new NoteLine { Text = line.Substring(4).Trim() });
                else if (line.StartsWith("> ")) cur.Summary = (cur.Summary + " " + line.Substring(2)).Trim();
                else if (line.StartsWith("- ") || line.StartsWith("* "))
                    cur.Lines.Add(new NoteLine { Level = 1 + (raw.Length - raw.TrimStart().Length) / 2, Text = line.Substring(2).Trim() });
                else if (cur.Lines.Count == 0) cur.Summary = (cur.Summary + " " + line).Trim();   // une phrase seule sous le titre
            }
            return list;
        }

        /// <summary>Versions installées depuis la dernière fois que l'utilisateur a lu les nouveautés.</summary>
        public static List<Release> Unseen(Settings s)
        {
            Version seen;
            // réglages d'avant l'historique : on considère la 0.1.0 comme déjà vue
            if (string.IsNullOrEmpty(s.LastSeenVersion) || !Version.TryParse(s.LastSeenVersion, out seen)) seen = new Version(0, 1, 0);
            return All.Where(r => r.Version > seen).ToList();
        }

        public static void MarkSeen(Settings s)
        {
            s.LastSeenVersion = AppInfo.Version;
            if (!Shell.Current.Still) s.Save();
        }
    }
}
