using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace MyDashboard.ColisApp
{
    public static class ColisInfo
    {
        public const string Version = MyDashboard.AppInfo.Version;
        public static readonly string Dir = Path.Combine(MyDashboard.AppInfo.Dir, "colis");
        static readonly string OldDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Colis");

        /// <summary>Première ouverture : reprend l'historique et les réglages de l'ancien logiciel Colis (copie, l'original reste intact).</summary>
        public static void MigrateFromStandalone()
        {
            try
            {
                if (Directory.Exists(Dir) || !Directory.Exists(OldDir)) return;
                Directory.CreateDirectory(Dir);
                foreach (var f in new[] { "historique.json", "reglages.json" })
                {
                    var src = Path.Combine(OldDir, f);
                    if (File.Exists(src)) File.Copy(src, Path.Combine(Dir, f));
                }
            }
            catch { }
        }
    }

    public class Settings
    {
        public string Service { get; set; }
        public string Expiry { get; set; }
        public bool Fallback { get; set; }
        public bool Upload { get; set; }
        public bool KeepCopy { get; set; }
        public string OutputDir { get; set; }
        public string Level { get; set; }

        public Settings()
        {
            Service = "gofile"; Expiry = "72h"; Fallback = true; Upload = true; KeepCopy = false; Level = "Max";
            OutputDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Colis");
        }
    }

    public class Sent
    {
        public string When { get; set; }       // ISO 8601 local
        public string FileName { get; set; }
        public long Size { get; set; }
        public string Service { get; set; }
        public string Url { get; set; }
        public string Expires { get; set; }    // ISO ou null
        public string LocalPath { get; set; }  // archive gardée en local (ou null)
        public bool Encrypted { get; set; }

        public DateTime WhenDate { get { return Parse(When) ?? DateTime.Now; } }
        public DateTime? ExpiresDate { get { return Parse(Expires); } }
        static DateTime? Parse(string s)
        {
            DateTime d;
            if (!string.IsNullOrEmpty(s) && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out d)) return d;
            return null;
        }
    }

    public static class Store
    {
        static string SettingsPath { get { return Path.Combine(ColisInfo.Dir, "reglages.json"); } }
        static string HistoryPath { get { return Path.Combine(ColisInfo.Dir, "historique.json"); } }

        public static Settings LoadSettings()
        {
            var s = Load<Settings>(SettingsPath);
            return s ?? new Settings();
        }
        public static void Save(Settings s) { Write(SettingsPath, s); }

        public static List<Sent> LoadHistory()
        {
            var h = Load<List<Sent>>(HistoryPath);
            return h ?? new List<Sent>();
        }
        public static void Save(List<Sent> h) { Write(HistoryPath, h); }

        static T Load<T>(string path) where T : class
        {
            try
            {
                if (!File.Exists(path)) return null;
                return new JavaScriptSerializer().Deserialize<T>(File.ReadAllText(path, Encoding.UTF8));
            }
            catch { return null; }
        }

        static void Write(string path, object o)
        {
            try
            {
                Directory.CreateDirectory(ColisInfo.Dir);
                var tmp = path + ".tmp";
                File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(o), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
            }
            catch { }
        }
    }

    public static class Fmt
    {
        static readonly CultureInfo Fr = new CultureInfo("fr-FR");

        public static string Size(long b)
        {
            if (b < 1000) return b + " o";
            string[] u = { "Ko", "Mo", "Go", "To" };
            double v = b; int i = -1;
            do { v /= 1000; i++; } while (v >= 1000 && i < u.Length - 1);
            return v.ToString(v < 10 ? "0.0" : "0", Fr) + " " + u[i];
        }

        public static string Speed(double bps) { return Size((long)bps) + "/s"; }

        public static string Duration(TimeSpan t)
        {
            if (t.TotalSeconds < 60) return Math.Max(1, (int)t.TotalSeconds) + " s";
            if (t.TotalMinutes < 60) return (int)t.TotalMinutes + " min " + t.Seconds.ToString("00") + " s";
            return (int)t.TotalHours + " h " + t.Minutes.ToString("00");
        }

        public static string Ago(DateTime d)
        {
            var t = DateTime.Now - d;
            if (t.TotalMinutes < 1) return "à l'instant";
            if (t.TotalMinutes < 60) return "il y a " + (int)t.TotalMinutes + " min";
            if (t.TotalHours < 24) return "il y a " + (int)t.TotalHours + " h";
            if (t.TotalDays < 2) return "hier à " + d.ToString("HH:mm", Fr);
            if (t.TotalDays < 7) return d.ToString("dddd HH:mm", Fr);
            return d.ToString("d MMM yyyy", Fr);
        }

        public static string Left(TimeSpan t)
        {
            if (t.TotalMinutes < 60) return Math.Max(1, (int)t.TotalMinutes) + " min";
            if (t.TotalHours < 48) return (int)t.TotalHours + " h";
            return (int)t.TotalDays + " j";
        }

        public static string Iso(DateTime d) { return d.ToString("o", CultureInfo.InvariantCulture); }

        public static TimeSpan ParseExpiry(string e)
        {
            int h;
            if (e != null && e.EndsWith("h") && int.TryParse(e.TrimEnd('h'), out h)) return TimeSpan.FromHours(h);
            return TimeSpan.FromHours(72);
        }
    }
}
