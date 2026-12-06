using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace MyDashboard
{
    public class Alert
    {
        public string When { get; set; }     // ISO
        public string Title { get; set; }
        public string Text { get; set; }
        public string Module { get; set; }   // page à ouvrir au clic
        public bool Read { get; set; }

        public DateTime Time()
        {
            DateTime d;
            return DateTime.TryParse(When, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out d) ? d : DateTime.Now;
        }
    }

    /// <summary>Toutes les alertes des outils (disque qui lâche, prix qui baisse, serveur planté…), au même endroit : la cloche de la barre latérale.</summary>
    public static class Alerts
    {
        const int Max = 60;
        static string PathFile { get { return Path.Combine(AppInfo.Dir, "alertes.json"); } }
        static List<Alert> all;
        public static event Action Changed;

        public static List<Alert> All
        {
            get
            {
                if (all == null) all = Json.Load<List<Alert>>(PathFile) ?? new List<Alert>();
                return all;
            }
        }

        public static int Unread { get { return All.Count(a => !a.Read); } }

        public static void Add(string title, string text, string module)
        {
            // la même alerte encore non lue : on la remonte au lieu de la doubler
            All.RemoveAll(a => !a.Read && a.Title == title && a.Text == text);
            All.Insert(0, new Alert { When = DateTime.Now.ToString("o", CultureInfo.InvariantCulture), Title = title, Text = text ?? "", Module = module });
            if (all.Count > Max) all.RemoveRange(Max, all.Count - Max);
            Save();
        }

        public static void MarkAllRead()
        {
            if (!All.Any(a => !a.Read)) return;
            foreach (var a in all) a.Read = true;
            Save();
        }

        public static void Remove(Alert a) { if (All.Remove(a)) Save(); }
        public static void Clear() { All.Clear(); Save(); }

        /// <summary>Rendus de vérification : quelques alertes d'exemple, rien n'est enregistré.</summary>
        public static void Demo()
        {
            var n = DateTime.Now;
            all = new List<Alert>
            {
                new Alert { When = n.AddMinutes(-3).ToString("o"), Title = "Disque D: : va lâcher", Text = "Nouvelles erreurs depuis la dernière fois. Ouvre « Santé des disques » pour savoir quoi faire.", Module = "sante" },
                new Alert { When = n.AddMinutes(-48).ToString("o"), Title = "Serveur Valheim planté", Text = "Le serveur s'est arrêté tout seul à " + n.AddMinutes(-48).ToString("HH:mm") + ".", Module = "serveurs" },
                new Alert { When = n.AddHours(-5).ToString("o"), Title = "RTX 4070 chez LDLC", Text = "Le prix est passé de 599 € à 549 €.", Module = "veille", Read = true },
                new Alert { When = n.AddDays(-1).ToString("o"), Title = "Processeur à 96 °C", Text = "Pendant Rust, depuis plus d'une minute. Regarde « Mon PC » › « Suivi en jeu ».", Module = "monpc", Read = true },
            };
        }
        static bool demo;
        public static bool IsDemo { get { return demo; } set { demo = value; if (value) Demo(); } }

        static void Save()
        {
            if (!demo) Json.Save(PathFile, all);
            var h = Changed; if (h != null) try { h(); } catch { }
        }

        public static string Ago(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalMinutes < 1) return "à l'instant";
            if (d.TotalMinutes < 60) return "il y a " + (int)d.TotalMinutes + " min";
            if (t.Date == DateTime.Today) return "aujourd'hui à " + t.ToString("HH:mm");
            if (t.Date == DateTime.Today.AddDays(-1)) return "hier à " + t.ToString("HH:mm");
            return t.ToString("dd/MM à HH:mm");
        }
    }
}
