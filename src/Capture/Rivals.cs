using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Microsoft.Win32;

namespace MyDashboard.CaptureApp
{
    /// <summary>Les autres logiciels qui peuvent garder les dernières secondes du jeu en même temps que notre tampon.
    /// Deux tampons à la fois font filmer et encoder la carte graphique deux fois.</summary>
    public static class Rivals
    {
        // nom du processus (sans .exe, minuscules ; « * » à la fin : début du nom) → nom montré
        static readonly string[][] Known =
        {
            new[] { "nvsphelper64", "NVIDIA (Instant Replay)" }, new[] { "nvsphelper", "NVIDIA (Instant Replay)" },
            new[] { "nvidia share", "NVIDIA (Instant Replay)" }, new[] { "nvidia overlay", "NVIDIA (Instant Replay)" },
            new[] { "steelseriescapture*", "SteelSeries Moments" }, new[] { "steelseriesmoments*", "SteelSeries Moments" },
            new[] { "obs64", "OBS" }, new[] { "obs32", "OBS" }, new[] { "streamlabs obs", "Streamlabs" },
            new[] { "medal", "Medal" }, new[] { "medalencoder", "Medal" },
            new[] { "ow-obs", "Outplayed (Overwolf)" },
            new[] { "bdcam", "Bandicam" }, new[] { "fraps", "Fraps" },
        };

        /// <summary>Les logiciels de clips reconnus parmi ces processus (chacun une seule fois).</summary>
        public static List<string> Find(IEnumerable<string> processNames, bool gameBarBackground)
        {
            var res = new List<string>();
            var names = new HashSet<string>((processNames ?? new string[0]).Where(n => !string.IsNullOrEmpty(n)).Select(n => n.ToLowerInvariant()));
            foreach (var k in Known)
            {
                bool hit = k[0].EndsWith("*") ? names.Any(n => n.StartsWith(k[0].TrimEnd('*'))) : names.Contains(k[0]);
                if (hit && !res.Contains(k[1])) res.Add(k[1]);
            }
            if (gameBarBackground) res.Add("Xbox Game Bar (enregistrement en arrière-plan)");
            return res;
        }

        static List<string> cache; static DateTime cacheAt;

        /// <summary>Ce qui tourne en ce moment sur ce PC (lecture seule, gardé 10 s).</summary>
        public static List<string> Running()
        {
            if (cache != null && (DateTime.Now - cacheAt).TotalSeconds < 10) return cache;
            var names = new List<string>();
            try
            {
                foreach (var p in Process.GetProcesses())
                {
                    try { names.Add(p.ProcessName); } catch { }
                    try { p.Dispose(); } catch { }
                }
            }
            catch { }
            bool bar = false;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\GameDVR"))
                    if (k != null) { var v = k.GetValue("HistoricalCaptureEnabled"); bar = v is int && (int)v == 1; }
            }
            catch { }
            cache = Find(names, bar); cacheAt = DateTime.Now;
            return cache;
        }

        /// <summary>La phrase à montrer, ou rien.</summary>
        public static string Message(List<string> found)
        {
            if (found == null || found.Count == 0) return null;
            return string.Join(", ", found) + (found.Count > 1 ? " sont ouverts" : " est ouvert") + " en même temps. "
                + (found.Count > 1 ? "S'ils gardent eux aussi" : "S'il garde lui aussi") + " les dernières secondes du jeu, la carte graphique filme et encode deux fois : "
                + "garde un seul tampon (éteins celui-ci, ou la capture dans l'autre logiciel).";
        }
    }
}
