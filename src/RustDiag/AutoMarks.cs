using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace MyDashboard.RustDiagApp
{
    /// <summary>
    /// Repères posés tout seuls : au début de chaque partie, MyDashboard regarde ce qui a changé sur le PC depuis la dernière
    /// (pilote graphique, pilote réseau, version de Windows, mise à jour du jeu) et pose un repère pour la comparaison avant / après.
    /// Lecture seule du registre et du fichier de Steam : rien n'est modifié, rien n'entre dans le jeu.
    /// </summary>
    public static class AutoMarks
    {
        const string GpuClass = "{4d36e968-e325-11ce-bfc1-08002be10318}";
        const string NetClass = "{4d36e972-e325-11ce-bfc1-08002be10318}";
        static readonly object gate = new object();

        public static string StatePath { get { return Path.Combine(Path.GetDirectoryName(Recorder.Folder), "etat-pc.json"); } }

        /// <summary>L'état du PC : « windows », « gpu|nom de la carte », « net|nom de la carte », « jeu|nom du jeu » → version.</summary>
        public static Dictionary<string, string> Read(string game, string exe)
        {
            var d = new Dictionary<string, string>();
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                    if (k != null)
                    {
                        var build = Convert.ToString(k.GetValue("CurrentBuild"));
                        var ubr = k.GetValue("UBR");
                        if (!string.IsNullOrEmpty(build)) d["windows"] = build + (ubr != null ? "." + ubr : "");
                    }
            }
            catch { }
            Drivers(GpuClass, "gpu", false, d);
            Drivers(NetClass, "net", true, d);
            try
            {
                var v = GameVersion(exe);
                if (v != null && !string.IsNullOrWhiteSpace(game)) d["jeu|" + game] = v;
            }
            catch { }
            return d;
        }

        static void Drivers(string cls, string prefix, bool physicalOnly, Dictionary<string, string> d)
        {
            try
            {
                using (var root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + cls))
                {
                    if (root == null) return;
                    foreach (var name in root.GetSubKeyNames())
                    {
                        if (!Regex.IsMatch(name, @"^\d{4}$")) continue;
                        try
                        {
                            using (var k = root.OpenSubKey(name))
                            {
                                if (k == null) continue;
                                var desc = Convert.ToString(k.GetValue("DriverDesc"));
                                var ver = Convert.ToString(k.GetValue("DriverVersion"));
                                if (string.IsNullOrWhiteSpace(desc) || string.IsNullOrWhiteSpace(ver)) continue;
                                if (desc.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase)) continue;   // affichage de base, cartes virtuelles de Windows
                                if (physicalOnly)
                                {
                                    int ch = 0;
                                    try { ch = Convert.ToInt32(k.GetValue("Characteristics", 0)); } catch { }
                                    if ((ch & 0x4) == 0) continue;   // carte virtuelle (VPN, machine virtuelle…)
                                }
                                d[prefix + "|" + desc.Trim()] = ver.Trim();
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        /// <summary>Version du jeu : numéro de build de Steam s'il est rangé dans Steam, sinon la date de son programme.</summary>
        public static string GameVersion(string exe)
        {
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe)) return null;
            const string mark = @"\steamapps\common\";
            int i = exe.IndexOf(mark, StringComparison.OrdinalIgnoreCase);
            if (i >= 0)
            {
                string apps = exe.Substring(0, i) + @"\steamapps";
                string rest = exe.Substring(i + mark.Length);
                int j = rest.IndexOf('\\');
                string folder = j > 0 ? rest.Substring(0, j) : rest;
                try
                {
                    foreach (var f in Directory.GetFiles(apps, "appmanifest_*.acf"))
                    {
                        var t = File.ReadAllText(f);
                        var dir = Regex.Match(t, "\"installdir\"\\s+\"([^\"]*)\"");
                        if (!dir.Success || !dir.Groups[1].Value.Equals(folder, StringComparison.OrdinalIgnoreCase)) continue;
                        var b = Regex.Match(t, "\"buildid\"\\s+\"(\\d+)\"");
                        if (b.Success) return "build " + b.Groups[1].Value;
                    }
                }
                catch { }
            }
            return "du " + File.GetLastWriteTime(exe).ToString("dd/MM/yyyy HH:mm");
        }

        /// <summary>« 32.0.15.6094 » → « 560.94 » pour NVIDIA (le numéro que tout le monde connaît) ; sinon la version telle quelle.</summary>
        public static string Nice(string desc, string version)
        {
            if (desc != null && desc.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var digits = (version ?? "").Replace(".", "");
                if (digits.Length >= 5 && digits.All(char.IsDigit))
                {
                    var last = digits.Substring(digits.Length - 5);
                    return last.Substring(0, 3) + "." + last.Substring(3);
                }
            }
            return version;
        }

        /// <summary>Ce qui a changé entre deux états. Une entrée absente de l'ancien état (première fois, nouveau jeu) ne compte pas.</summary>
        public static List<LagMarker> Diff(Dictionary<string, string> old, Dictionary<string, string> cur, DateTime now)
        {
            var res = new List<LagMarker>();
            if (old == null || cur == null) return res;
            foreach (var kv in cur.OrderBy(x => x.Key))
            {
                string was;
                if (!old.TryGetValue(kv.Key, out was) || was == kv.Value) continue;
                string text, game = null;
                int bar = kv.Key.IndexOf('|');
                string kind = bar < 0 ? kv.Key : kv.Key.Substring(0, bar), name = bar < 0 ? "" : kv.Key.Substring(bar + 1);
                if (kind == "windows") text = "Mise à jour de Windows (" + was + " → " + kv.Value + ")";
                else if (kind == "gpu") text = "Pilote graphique " + Nice(name, was) + " → " + Nice(name, kv.Value) + " (" + name + ")";
                else if (kind == "net") text = "Pilote réseau " + was + " → " + kv.Value + " (" + name + ")";
                else if (kind == "jeu") { text = "Mise à jour de " + name; game = name; }
                else continue;
                var m = LagHistory.NewMarker(text, now);
                m.Auto = true; m.Game = game;
                res.Add(m);
            }
            return res;
        }

        /// <summary>
        /// Au début d'une partie : compare l'état du PC au dernier connu, pose les repères, retient le nouvel état.
        /// Renvoie les repères posés. Les dossiers ne sont donnés que par les tests.
        /// </summary>
        public static List<LagMarker> Check(string game, string exe, string statePath = null, string markersPath = null, Dictionary<string, string> forced = null)
        {
            lock (gate)
            {
                statePath = statePath ?? StatePath;
                var old = Json.Load<Dictionary<string, string>>(statePath);
                var cur = forced ?? Read(game, exe);
                if (cur.Count == 0) return new List<LagMarker>();
                // un peu avant « maintenant » : la partie qui commence doit tomber après le repère
                var added = Diff(old, cur, DateTime.Now.AddSeconds(-5));
                foreach (var m in added) LagHistory.AddMarker(m, markersPath);
                var merged = old ?? new Dictionary<string, string>();
                foreach (var kv in cur) merged[kv.Key] = kv.Value;
                if (old == null || added.Count > 0 || merged.Count != old.Count || cur.Any(kv => !old.ContainsKey(kv.Key))) Json.Save(statePath, merged);
                return added;
            }
        }

        /// <summary>Parties d'un jeu avant et après un repère (5 d'avant au plus). Le jeu : celui du repère, sinon le plus joué depuis.</summary>
        public static bool Split(LagMarker m, List<GameSession> history, out string game, out List<GameSession> before, out List<GameSession> after)
        {
            before = new List<GameSession>(); after = new List<GameSession>();
            game = m.Game;
            if (game == null)
            {
                var g = history.Where(x => x.Start >= m.When).GroupBy(x => x.Game).OrderByDescending(x => x.Sum(y => y.Minutes)).FirstOrDefault();
                if (g == null) return false;
                game = g.Key;
            }
            string name = game;
            var of = history.Where(x => x.Game == name).OrderByDescending(x => x.Start).ToList();
            after = of.Where(x => x.Start >= m.When).ToList();
            before = of.Where(x => x.End <= m.When).Take(5).ToList();
            return before.Count > 0 && after.Count > 0;
        }

        /// <summary>« Rust, 3 parties depuis : c'est moins bien après… » ; null s'il n'y a pas encore de quoi comparer.</summary>
        public static string Effect(LagMarker m, List<GameSession> history, out int verdict)
        {
            verdict = 0;
            string game; List<GameSession> before, after;
            if (!Split(m, history, out game, out before, out after)) return null;
            var rows = LagHistory.Compare(before, after);
            int up = rows.Count(r => r.Verdict > 0), down = rows.Count(r => r.Verdict < 0);
            verdict = down == 0 && up > 0 ? 1 : up == 0 && down > 0 ? -1 : 0;
            return game + ", " + after.Count + " partie" + (after.Count > 1 ? "s" : "") + " depuis : " + LagHistory.Summary(rows);
        }

        /// <summary>
        /// Repères automatiques pas encore jugés qui ont assez de recul (3 parties après, 2 avant) : ils sont marqués jugés,
        /// et ceux où c'est nettement moins bien sont renvoyés avec leur phrase, pour une alerte (une seule fois par repère).
        /// </summary>
        public static List<KeyValuePair<LagMarker, string>> Judge(List<GameSession> history, string markersPath = null)
        {
            var bad = new List<KeyValuePair<LagMarker, string>>();
            foreach (var m in LagHistory.Markers(markersPath).Where(x => x.Auto && !x.Judged))
            {
                string game; List<GameSession> before, after;
                if (!Split(m, history, out game, out before, out after) || after.Count < 3 || before.Count < 2) continue;
                int v;
                var text = Effect(m, history, out v);
                var mm = m;
                LagHistory.EditMarkers(l => { foreach (var x in l.Where(y => LagHistory.Same(y, mm))) x.Judged = true; }, markersPath);
                if (v < 0) bad.Add(new KeyValuePair<LagMarker, string>(m, text));
            }
            return bad;
        }

        /// <summary>Début de partie, en arrière-plan : repères, puis alerte si un changement récent a nettement dégradé les parties.</summary>
        public static void AtGameStart(string game, string exe)
        {
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    Check(game, exe);
                    int n;
                    foreach (var b in Judge(LagHistory.All(out n)))
                    {
                        var bb = b;
                        var app = System.Windows.Application.Current;
                        if (app != null) app.Dispatcher.BeginInvoke(new Action(() =>
                            Alerts.Add("Depuis « " + bb.Key.Text + " »", bb.Value + " Le détail est dans Pourquoi ça lag ? › Historique.", "rustdiag")));
                    }
                }
                catch { }
            });
        }
    }
}
