using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Threading;

namespace MyDashboard.SuggestionsApp
{
    public class Notice { public string Title, Text; public long Id; }

    /// <summary>
    /// Ce qui a changé depuis la dernière fois : nouvelles idées (pour l'admin), statut ou réponse sur mes idées,
    /// nouveaux commentaires. « Known » = l'état déjà signalé, par idée (Sugg.Stamp).
    /// </summary>
    public static class Changes
    {
        public static List<Notice> Diff(Dictionary<string, string> known, List<Sugg> list, bool admin, bool first)
        {
            var notes = new List<Notice>();
            foreach (var s in list)
            {
                var key = s.Id.ToString();
                string old;
                if (!known.TryGetValue(key, out old))
                {
                    if (!first && admin && !s.Mine) notes.Add(new Notice { Id = s.Id, Title = "Nouvelle suggestion de " + s.Author, Text = "« " + s.Title + " »" });
                }
                else if (old != s.Stamp && !first)
                {
                    var p = old.Split('|');
                    string oStatus = p.Length > 0 ? p[0] : "", oVersion = p.Length > 1 ? p[1] : "";
                    int oComments = 0, oNote = 0;
                    if (p.Length > 2) int.TryParse(p[2], out oComments);
                    if (p.Length > 3) int.TryParse(p[3], out oNote);
                    if (s.Mine && !admin && (oStatus != s.Status || oVersion != s.Version))
                        notes.Add(new Notice { Id = s.Id, Title = "Ta suggestion a avancé", Text = "« " + s.Title + " » : " + Api.StatusLabel(s.Status) + (s.Version.Length > 0 && s.Status == "prevue" ? " (version " + s.Version + ")" : s.Version.Length > 0 && s.Status == "faite" ? " dans la " + s.Version : "") });
                    else if (s.Mine && !admin && oNote != s.AdminNote.Length && s.AdminNote.Length > 0)
                        notes.Add(new Notice { Id = s.Id, Title = "L'admin a répondu", Text = "sur « " + s.Title + " »" });
                    if (s.Comments > oComments && (admin || s.Mine))
                    {
                        int n = s.Comments - oComments;
                        notes.Add(new Notice { Id = s.Id, Title = n > 1 ? n + " nouveaux commentaires" : "Nouveau commentaire", Text = "sur « " + s.Title + " »" });
                    }
                }
                known[key] = s.Stamp;
            }
            foreach (var k in known.Keys.ToList()) if (!list.Any(s => s.Id.ToString() == k)) known.Remove(k);
            return notes;
        }
    }

    /// <summary>Vérification en fond (toutes les 10 minutes tant que MyDashboard est ouvert) et état partagé avec la page.</summary>
    public static class Feed
    {
        static string Dir { get { return Path.Combine(AppInfo.Dir, "suggestions"); } }
        static string KnownFile { get { return Path.Combine(Dir, "signale.json"); } }
        static string SeenFile { get { return Path.Combine(Dir, "vu.json"); } }

        public static List<Sugg> Last;
        public static event Action Updated;
        static DispatcherTimer timer;
        static Shell shell;
        static bool checking;

        static Dictionary<string, string> known, seen;
        public static Dictionary<string, string> Known { get { if (known == null) known = (Api.NoDisk ? null : Json.Load<Dictionary<string, string>>(KnownFile)); return known; } }
        /// <summary>Ce que la page a déjà montré (pour marquer « du nouveau »). null = jamais ouverte.</summary>
        public static Dictionary<string, string> Seen { get { if (seen == null) seen = (Api.NoDisk ? null : Json.Load<Dictionary<string, string>>(SeenFile)); return seen; } }

        public static void Start(Shell s)
        {
            shell = s;
            if (s.Still || timer != null) return;
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(25) };
            timer.Tick += (a, b) => { timer.Interval = TimeSpan.FromMinutes(10); Check(); };
            timer.Start();
        }

        static bool Visible { get { return shell != null && shell.VisibleModules.Any(m => m.Id == "suggestions"); } }

        public static void Check()
        {
            if (checking || !Api.Configured || !Visible) return;
            checking = true;
            System.Threading.Tasks.Task.Run(() => Api.List()).ContinueWith(t => shell.Dispatcher.BeginInvoke(new Action(() =>
            {
                checking = false;
                if (t.IsFaulted) return;
                Remember(t.Result, true);
            })));
        }

        /// <summary>Nouvelle liste reçue : signale ce qui a changé (si notify), retient l'état, prévient la page.</summary>
        public static void Remember(List<Sugg> list, bool notify)
        {
            Last = list;
            bool first = Known == null;
            if (known == null) known = new Dictionary<string, string>();
            var notes = Changes.Diff(known, list, Api.IsAdmin, first || !notify);
            if (!Api.NoDisk) Json.Save(KnownFile, known);
            if (shell != null && !shell.Still)
            {
                if (notes.Count > 3) shell.Notify("Suggestions", notes.Count + " nouveautés (idées, réponses, commentaires)", "suggestions");
                else foreach (var n in notes) shell.Notify(n.Title, n.Text, "suggestions");
            }
            var h = Updated; if (h != null) h();
        }

        public static void MarkSeen(List<Sugg> list)
        {
            seen = list.ToDictionary(s => s.Id.ToString(), s => s.Stamp);
            if (!Api.NoDisk) Json.Save(SeenFile, seen);
        }
    }
}
