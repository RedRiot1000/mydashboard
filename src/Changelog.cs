using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace MyDashboard
{
    /// <summary>Une version de l'historique (NOUVEAUTES.md, intégré à l'exe).</summary>
    public class Release
    {
        public Version Version;
        public string Date = "";
        public List<string> Items = new List<string>();
        public string Name { get { return Version.ToString(); } }
    }

    /// <summary>
    /// Historique des mises à jour. Format de NOUVEAUTES.md :
    ///   ## 1.2.3 — date
    ///   - ce que fait la version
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
                else if (cur != null && (line.StartsWith("- ") || line.StartsWith("* ")))
                    cur.Items.Add(line.Substring(2).Replace("**", "").Trim());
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
