using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MyDashboard.ServeursApp
{
    /// <summary>
    /// Un fichier où la page Réglages écrit.
    /// Formats : ini (avec [sections]), kv (clé=valeur sans section), props (server.properties de Java),
    /// lua (SandboxVars de Zomboid, section = table), json (section = chemin a.b.c), pal (OptionSettings de Palworld),
    /// xml7 (property de 7 Days to Die), cfg (bloc « clé valeur » géré par MyDashboard), arg (ligne de lancement).
    /// </summary>
    public class SetFile
    {
        public string Id, Format, Path;
        public string True = "True", False = "False";
        public string[] AlsoPaths = new string[0];   // cfg : même bloc recopié dans ces fichiers
        public bool NeedsFile;                       // le jeu crée ce fichier au premier démarrage : on ne le crée pas
        public SetFile(string id, string format, string path)
        {
            Id = id; Format = format; Path = path;
            if (format == "kv" || format == "props" || format == "lua" || format == "xml7") { True = "true"; False = "false"; }
            if (format == "cfg") { True = "1"; False = "0"; }
            if (format == "lua") NeedsFile = true;
        }
        public SetFile Bools(string t, string f) { True = t; False = f; return this; }
        public SetFile Also(params string[] paths) { AlsoPaths = paths; return this; }
        public SetFile Needs() { NeedsFile = true; return this; }
    }

    /// <summary>Déclaration des réglages d'un jeu, catégorie par catégorie (fichiers dans Serveurs\Reglages).</summary>
    public class SetBuilder
    {
        readonly GameDef g;
        readonly Dictionary<string, OptionDef> old;
        public readonly List<OptionDef> List = new List<OptionDef>();
        public readonly List<SetFile> Files = new List<SetFile>();
        string cat = "Essentiel", file, section;

        public SetBuilder(GameDef game)
        {
            g = game;
            old = new Dictionary<string, OptionDef>();
            foreach (var o in game.Options) old[o.Key] = o;
        }

        /// <summary>Déclare un fichier (à faire avant de l'utiliser avec In).</summary>
        public SetFile DeclareFile(string id, string format, string path)
        {
            var f = new SetFile(id, format, path);
            Files.Add(f);
            return f;
        }
        /// <summary>Catégorie des réglages qui suivent.</summary>
        public SetBuilder Cat(string name) { cat = name; return this; }
        /// <summary>Fichier (id déclaré) et section / table / chemin des réglages qui suivent.</summary>
        public SetBuilder In(string fileId, string sect = null)
        {
            if (!Files.Any(f => f.Id == fileId)) throw new InvalidOperationException(g.Id + " : fichier « " + fileId + " » pas déclaré");
            file = fileId; section = sect; return this;
        }
        /// <summary>Range un réglage qui existait déjà (écrit par le code du jeu) dans la catégorie courante.</summary>
        public SetBuilder Old(string key)
        {
            OptionDef o;
            if (!old.TryGetValue(key, out o)) throw new InvalidOperationException(g.Id + " : ancien réglage « " + key + " » inconnu");
            old.Remove(key);
            o.Group = cat;
            List.Add(o);
            return this;
        }

        OptionDef Add(OptionDef o)
        {
            if (file == null) throw new InvalidOperationException(g.Id + " : « " + o.Key + " » sans fichier (appelle In d'abord)");
            o.Group = cat; o.File = file; o.Section = section; o.Name = o.Key;
            string k = o.Key;
            if (Taken(k)) k = (section ?? file) + "." + o.Key;
            if (Taken(k)) k = file + ":" + (section != null ? section + "." : "") + o.Key;
            o.Key = k;
            List.Add(o);
            return o;
        }
        bool Taken(string k) { return old.ContainsKey(k) || List.Any(x => x.Key == k); }

        public SetBuilder Bool(string key, string label, bool def, string hint = null) { Add(OptionDef.Bool(key, label, def, hint)); return this; }
        public SetBuilder Int(string key, string label, int def, int min, int max, string hint = null) { Add(OptionDef.Int(key, label, def, min, max, hint)); return this; }
        public SetBuilder Num(string key, string label, double def, double min, double max, string hint = null)
        {
            var o = OptionDef.Num(key, label, Settings.Fmt(def), hint); o.DMin = min; o.DMax = max;
            Add(o); return this;
        }
        public SetBuilder Text(string key, string label, string def, string hint = null) { Add(OptionDef.Text(key, label, def ?? "", hint)); return this; }
        /// <summary>Choix : chaque proposition s'écrit « valeur|Libellé ».</summary>
        public SetBuilder Choice(string key, string label, string def, string hint, params string[] choices)
        {
            var arr = choices.Select(c => { int i = c.IndexOf('|'); return i < 0 ? new[] { c, c } : new[] { c.Substring(0, i), c.Substring(i + 1) }; }).ToArray();
            Add(OptionDef.Choice(key, label, def, hint, arr)); return this;
        }
        /// <summary>Le dernier réglage (fichier « arg ») : modèle d'argument, {v} = valeur. Sans {v}, un interrupteur n'ajoute l'argument que s'il est allumé.</summary>
        public SetBuilder Arg(string template) { List[List.Count - 1].Arg = template; return this; }
        /// <summary>Le dernier réglage ne compte que pour un monde neuf.</summary>
        public SetBuilder NewWorld() { List[List.Count - 1].NewWorld = true; return this; }

        /// <summary>Remplace les réglages du jeu : ceux pas rangés passent en tête, dans « Essentiel ».</summary>
        public void Finish()
        {
            var rest = g.Options.Where(o => old.ContainsKey(o.Key)).ToList();
            foreach (var o in rest) if (o.Group == null) o.Group = "Essentiel";
            g.Options = rest.Concat(List).ToArray();
            g.SetFiles = Files.ToArray();
        }
    }

    /// <summary>Les listes de réglages complètes, une méthode par jeu (Serveurs\Reglages\*.cs).</summary>
    public static partial class SettingsData
    {
        public static readonly List<string> Errors = new List<string>();
        static readonly Dictionary<string, Action<SetBuilder>> games = new Dictionary<string, Action<SetBuilder>>();

        static void Register(string id, Action<SetBuilder> fill) { games[id] = fill; }

        public static void Extend(GameDef g)
        {
            if (games.Count == 0) RegisterAll();
            Action<SetBuilder> fill;
            if (!games.TryGetValue(g.Id, out fill))
            {
                foreach (var o in g.Options) if (o.Group == null) o.Group = "Essentiel";
                return;
            }
            var before = g.Options.ToArray();
            try
            {
                var b = new SetBuilder(g);
                fill(b);
                b.Finish();
            }
            catch (Exception ex)
            {
                // une liste abîmée ne doit pas empêcher MyDashboard de démarrer : on garde les anciens réglages
                var inner = ex is System.Reflection.TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                Errors.Add(g.Id + " : " + inner.Message);
                g.Options = before;
                g.SetFiles = new SetFile[0];
                foreach (var o in g.Options) { if (o.Group == null) o.Group = "Essentiel"; }
            }
        }

        /// <summary>Chaque fichier de Reglages ajoute sa ligne ici (méthodes partielles).</summary>
        static void RegisterAll()
        {
            var adders = typeof(SettingsData).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                .Where(m => m.Name.StartsWith("Game_") && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(SetBuilder));
            foreach (var m in adders)
            {
                var mm = m;
                games[m.Name.Substring(5).ToLowerInvariant()] = b => mm.Invoke(null, new object[] { b });
            }
        }
    }

    /// <summary>Écrit les réglages de la page dans les fichiers du jeu, avant chaque démarrage.</summary>
    public static class Settings
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public const string BlockStart = "// >>> MyDashboard : réglages de la page Réglages (réécrits à chaque démarrage)";
        public const string BlockEnd = "// <<< MyDashboard";

        public static string Fmt(double d) { return d.ToString("0.######", Inv); }

        static string Value(OptionDef o, SetFile f, string v)
        {
            if (o.Kind == OptKind.Bool) return v == "true" ? f.True : f.False;
            if (o.Kind == OptKind.Number)
            {
                double d;
                if (double.TryParse((v ?? "").Replace(',', '.'), NumberStyles.Float, Inv, out d)) return Fmt(d);
                return o.Default;
            }
            return v ?? "";
        }

        /// <summary>Réglages explicitement choisis pour ce fichier.</summary>
        static List<OptionDef> Chosen(ServerEntry e, GameDef g, SetFile f)
        {
            return g.Options.Where(o => o.File == f.Id && Catalog.Set(e, o.Key)).ToList();
        }

        /// <summary>Écrit tous les fichiers ; renvoie ce qui n'a pas pu l'être (ou une liste vide).</summary>
        public static List<string> Apply(ServerEntry e)
        {
            var problems = new List<string>();
            var g = Catalog.Get(e.Game);
            if (g == null || g.SetFiles == null) return problems;
            foreach (var f in g.SetFiles)
            {
                if (f.Format == "arg") continue;
                var opts = Chosen(e, g, f);
                if (opts.Count == 0) continue;
                string path = System.IO.Path.Combine(e.Dir, f.Path);
                try
                {
                    if (f.NeedsFile && !File.Exists(path)) { problems.Add(System.IO.Path.GetFileName(path) + " pas encore créé : les réglages s'appliqueront au démarrage suivant."); continue; }
                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                    string text = File.Exists(path) ? File.ReadAllText(path) : "";
                    string missing;
                    string res = Write(f, opts, e, text, out missing);
                    if (missing != null) problems.Add(missing);
                    if (res != text) File.WriteAllText(path, res, new UTF8Encoding(false));
                    foreach (var also in f.AlsoPaths)
                    {
                        string ap = System.IO.Path.Combine(e.Dir, also);
                        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ap));
                        string at = File.Exists(ap) ? File.ReadAllText(ap) : "";
                        string ar = Write(f, opts, e, at, out missing);
                        if (ar != at) File.WriteAllText(ap, ar, new UTF8Encoding(false));
                    }
                }
                catch (Exception ex) { problems.Add(System.IO.Path.GetFileName(path) + " : " + ex.Message); }
            }
            return problems;
        }

        /// <summary>Transforme le contenu d'un fichier (sans toucher au disque) : utilisé par Apply et les tests.</summary>
        public static string Write(SetFile f, List<OptionDef> opts, ServerEntry e, string text, out string missing)
        {
            missing = null;
            switch (f.Format)
            {
                case "ini": return IniWrite(text, opts.Select(o => new[] { o.Section ?? "", o.Name, Value(o, f, Catalog.O(e, o.Key)) }));
                case "kv":
                case "props":
                    {
                        var lines = Lines(text);
                        foreach (var o in opts)
                        {
                            string v = Value(o, f, Catalog.O(e, o.Key)).Replace("\r", "").Replace("\n", " ");
                            if (f.Format == "props") v = PropEscape(v);
                            int i = lines.FindIndex(x => x.StartsWith(o.Name + "=", StringComparison.Ordinal));
                            if (i >= 0) lines[i] = o.Name + "=" + v; else lines.Add(o.Name + "=" + v);
                        }
                        return Join(lines, text);
                    }
                case "lua":
                    {
                        var miss = new List<string>();
                        string r = LuaWrite(text, opts.Select(o => new[] { o.Section ?? "", o.Name, LuaValue(o, f, Catalog.O(e, o.Key)) }), miss);
                        if (miss.Count > 0) missing = "Pas trouvé dans " + System.IO.Path.GetFileName(f.Path) + " (version du jeu différente ?) : " + string.Join(", ", miss.Take(8)) + (miss.Count > 8 ? "…" : "");
                        return r;
                    }
                case "json": return JsonWrite(text, opts.Select(o => new KeyValuePair<string, object>((o.Section != null ? o.Section + "." : "") + o.Name, JsonValue(o, Catalog.O(e, o.Key)))));
                case "jsonkey":
                    // comme json, mais le nom est une clé littérale (elle peut contenir des points) ; la section reste un chemin a.b
                    return JsonWritePaths(text, opts.Select(o => new KeyValuePair<string[], object>(
                        (o.Section != null ? o.Section.Split('.') : new string[0]).Concat(new[] { o.Name }).ToArray(), JsonValue(o, Catalog.O(e, o.Key)))));
                case "jsonall":
                    // la même clé dans chaque objet de premier niveau (Soulmask) ; interrupteurs écrits 1 / 0
                    return JsonAll(text, opts.Select(o => new KeyValuePair<string, object>(o.Name,
                        o.Kind == OptKind.Bool ? (object)(Catalog.O(e, o.Key) == "true" ? 1 : 0) : JsonValue(o, Catalog.O(e, o.Key)))));
                case "dstworld": return DstWorld(f, opts.Select(o => new[] { o.Name, Value(o, f, Catalog.O(e, o.Key)) }));
                case "pal":
                    {
                        var vals = new Dictionary<string, string>();
                        foreach (var o in opts)
                        {
                            string v = Value(o, f, Catalog.O(e, o.Key));
                            if (o.Kind == OptKind.Text) v = "\"" + v.Replace("\"", "") + "\"";
                            vals[o.Name] = v;
                        }
                        if (text.IndexOf("OptionSettings=(", StringComparison.Ordinal) < 0)
                            text = "[/Script/Pal.PalGameWorldSettings]\r\nOptionSettings=()\r\n";
                        return Catalog.PalworldPatch(text, vals);
                    }
                case "xml7":
                    {
                        string x = text.Length > 0 ? text : "<?xml version=\"1.0\"?>\r\n<ServerSettings>\r\n</ServerSettings>\r\n";
                        foreach (var o in opts) x = Catalog.XmlProp(x, o.Name, Value(o, f, Catalog.O(e, o.Key)));
                        return x;
                    }
                case "cfg":
                    {
                        var b = new StringBuilder();
                        foreach (var o in opts)
                        {
                            string v = Value(o, f, Catalog.O(e, o.Key));
                            if (o.Kind == OptKind.Text || o.Kind == OptKind.Choice && v.IndexOf(' ') >= 0) v = "\"" + v.Replace("\"", "") + "\"";
                            b.Append(o.Name).Append(' ').Append(v).Append("\r\n");
                        }
                        return CfgBlock(text, b.ToString());
                    }
            }
            return text;
        }

        /// <summary>Arguments de lancement en plus (réglages des fichiers « arg »), précédés d'une espace.</summary>
        public static string Args(ServerEntry e)
        {
            var g = Catalog.Get(e.Game);
            if (g == null || g.SetFiles == null) return "";
            var b = new StringBuilder();
            foreach (var f in g.SetFiles.Where(x => x.Format == "arg"))
                foreach (var o in Chosen(e, g, f))
                {
                    string t = o.Arg ?? ("-" + o.Name + "={v}");
                    string raw = Catalog.O(e, o.Key);
                    if (o.Kind == OptKind.Bool && t.IndexOf("{v}", StringComparison.Ordinal) < 0)
                    {
                        if (raw == "true") b.Append(' ').Append(t);
                        continue;
                    }
                    string v = Value(o, f, raw);
                    if (o.Kind == OptKind.Text) { v = Catalog.Clean(v); if (v.IndexOf(' ') >= 0) v = "\"" + v + "\""; }
                    else v = Catalog.Clean(v).Replace(" ", "");
                    if (v.Length == 0) continue;   // vide = rien à passer (ex. « Normale » des modificateurs de Valheim)
                    b.Append(' ').Append(t.Replace("{v}", v));
                }
            return b.ToString();
        }

        // ------------------------------------------------------------------ formats

        static List<string> Lines(string text)
        {
            if (string.IsNullOrEmpty(text)) return new List<string>();
            var l = text.Replace("\r\n", "\n").Split('\n').ToList();
            if (l.Count > 0 && l[l.Count - 1] == "") l.RemoveAt(l.Count - 1);
            return l;
        }
        static string Join(List<string> lines, string original)
        {
            return string.Join("\r\n", lines) + "\r\n";
        }

        /// <summary>.ini à sections : change ou ajoute clé=valeur dans [section] (sans casse), crée la section au besoin.</summary>
        public static string IniWrite(string text, IEnumerable<string[]> items)
        {
            var lines = Lines(text);
            foreach (var it in items)
            {
                string sect = it[0], key = it[1], val = it[2];
                int start = -1, end = lines.Count;
                for (int i = 0; i < lines.Count; i++)
                {
                    string t = lines[i].Trim();
                    if (t.StartsWith("[") && t.EndsWith("]"))
                    {
                        if (start >= 0) { end = i; break; }
                        if (string.Equals(t.Substring(1, t.Length - 2), sect, StringComparison.OrdinalIgnoreCase)) start = i;
                    }
                }
                if (start < 0)
                {
                    if (lines.Count > 0 && lines[lines.Count - 1].Trim().Length > 0) lines.Add("");
                    lines.Add("[" + sect + "]");
                    lines.Add(key + "=" + val);
                    continue;
                }
                int found = -1;
                for (int i = start + 1; i < end; i++)
                {
                    string t = lines[i].TrimStart();
                    int eq = t.IndexOf('=');
                    if (eq > 0 && string.Equals(t.Substring(0, eq).Trim(), key, StringComparison.OrdinalIgnoreCase)) { found = i; break; }
                }
                if (found >= 0) lines[found] = key + "=" + val;
                else
                {
                    int ins = end;
                    while (ins - 1 > start && lines[ins - 1].Trim().Length == 0) ins--;
                    lines.Insert(ins, key + "=" + val);
                }
            }
            return Join(lines, text);
        }

        static string PropEscape(string v)
        {
            var b = new StringBuilder();
            foreach (char c in v)
            {
                if (c > 126) b.Append("\\u").Append(((int)c).ToString("x4"));
                else if (c == '\\') b.Append("\\\\");
                else b.Append(c);
            }
            return b.ToString();
        }

        static string LuaValue(OptionDef o, SetFile f, string v)
        {
            if (o.Kind == OptKind.Text) return "\"" + (v ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
            return Value(o, f, v);
        }

        /// <summary>Zomboid : change « Clé = valeur, » dans la table (section = « Table » ou « Table.Sous » sous SandboxVars, vide = SandboxVars).</summary>
        public static string LuaWrite(string text, IEnumerable<string[]> items, List<string> missing)
        {
            var lines = Lines(text);
            // chemin de table de chaque ligne
            var paths = new string[lines.Count];
            var stack = new List<string>();
            var open = new Regex(@"^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*\{\s*$");
            var close = new Regex(@"^\s*\}\s*,?\s*$");
            for (int i = 0; i < lines.Count; i++)
            {
                paths[i] = string.Join(".", stack);
                var m = open.Match(lines[i]);
                if (m.Success) { stack.Add(m.Groups[1].Value); continue; }
                if (close.IsMatch(lines[i]) && stack.Count > 0) stack.RemoveAt(stack.Count - 1);
            }
            foreach (var it in items)
            {
                string want = "SandboxVars" + (it[0].Length > 0 ? "." + it[0] : "");
                var rx = new Regex(@"^(\s*)" + Regex.Escape(it[1]) + @"\s*=\s*(.*?)(,?)(\s*(--.*)?)$");
                bool done = false;
                for (int i = 0; i < lines.Count && !done; i++)
                {
                    if (!string.Equals(paths[i], want, StringComparison.Ordinal)) continue;
                    var m = rx.Match(lines[i]);
                    if (!m.Success || m.Groups[2].Value.Trim() == "{") continue;
                    lines[i] = m.Groups[1].Value + it[1] + " = " + it[2] + ",";
                    done = true;
                }
                if (!done) missing.Add((it[0].Length > 0 ? it[0] + "." : "") + it[1]);
            }
            return Join(lines, text);
        }

        static object JsonValue(OptionDef o, string v)
        {
            v = v ?? "";
            double d;
            bool num = double.TryParse(v.Replace(',', '.'), NumberStyles.Float, Inv, out d);
            switch (o.Kind)
            {
                case OptKind.Bool: return v == "true";
                case OptKind.Int: { int n; return int.TryParse(v, out n) ? n : 0; }
                case OptKind.Number: return num ? d : 1.0;
                case OptKind.Choice:
                    if (v == "true" || v == "false") return v == "true";
                    if (num && Regex.IsMatch(v, @"^-?\d+(\.\d+)?$")) { if (v.IndexOf('.') < 0) { long l; if (long.TryParse(v, out l)) return l; } return d; }
                    return v;
                default: return v;
            }
        }

        /// <summary>JSON : change ou ajoute des valeurs par chemin a.b.c (le reste du fichier est gardé).</summary>
        public static string JsonWrite(string text, IEnumerable<KeyValuePair<string, object>> items)
        {
            return JsonWritePaths(text, items.Select(kv => new KeyValuePair<string[], object>(kv.Key.Split('.'), kv.Value)));
        }

        /// <summary>Don't Starve Together : worldgenoverride.lua réécrit en entier avec les réglages choisis (les grottes gardent leur préréglage).</summary>
        /// <summary>JSON dont la racine est faite de blocs identiques ("0", "1", "2") : chaque valeur est écrite dans tous les blocs.</summary>
        public static string JsonAll(string text, IEnumerable<KeyValuePair<string, object>> items)
        {
            var tops = new List<string>();
            if (!string.IsNullOrWhiteSpace(text))
            {
                var root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(text);
                if (root != null) tops.AddRange(root.Where(kv => kv.Value is Dictionary<string, object>).Select(kv => kv.Key));
            }
            if (tops.Count == 0) tops.AddRange(new[] { "0", "1", "2" });
            var list = items.ToList();
            return JsonWritePaths(text, tops.SelectMany(tk => list.Select(kv => new KeyValuePair<string[], object>(new[] { tk, kv.Key }, kv.Value))));
        }

        public static string DstWorld(SetFile f, IEnumerable<string[]> items)
        {
            bool caves = f.Path.IndexOf("\\Caves\\", StringComparison.OrdinalIgnoreCase) >= 0;
            var b = new StringBuilder();
            b.Append("-- Écrit par MyDashboard (page Réglages) : réécrit à chaque démarrage.\r\nreturn {\r\n  override_enabled = true,\r\n");
            string preset = caves ? "DST_CAVE" : "SURVIVAL_TOGETHER";
            b.Append("  worldgen_preset = \"" + preset + "\",\r\n  settings_preset = \"" + preset + "\",\r\n");
            b.Append("  overrides = {\r\n");
            foreach (var it in items)
            {
                if (!Regex.IsMatch(it[0], "^[A-Za-z_][A-Za-z0-9_]*$")) continue;
                b.Append("    ").Append(it[0]).Append(" = \"").Append((it[1] ?? "").Replace("\\", "").Replace("\"", "")).Append("\",\r\n");
            }
            b.Append("  },\r\n}\r\n");
            return b.ToString();
        }

        /// <summary>JSON : change ou ajoute des valeurs, chaque chemin donné clé par clé.</summary>
        public static string JsonWritePaths(string text, IEnumerable<KeyValuePair<string[], object>> items)
        {
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            Dictionary<string, object> root = null;
            if (!string.IsNullOrWhiteSpace(text))
            {
                root = js.Deserialize<Dictionary<string, object>>(text);   // fichier abîmé : on ne l'écrase pas (exception remontée)
            }
            if (root == null) root = new Dictionary<string, object>();
            foreach (var kv in items)
            {
                var parts = kv.Key;
                var cur = root;
                for (int i = 0; i < parts.Length - 1; i++)
                {
                    object next;
                    var sub = cur.TryGetValue(parts[i], out next) ? next as Dictionary<string, object> : null;
                    if (sub == null) { sub = new Dictionary<string, object>(); cur[parts[i]] = sub; }
                    cur = sub;
                }
                object v = kv.Value;
                // garde le type d'origine d'un nombre (entier ou décimal)
                object was;
                if (cur.TryGetValue(parts[parts.Length - 1], out was) && v is double && (was is int || was is long))
                {
                    double dv = (double)v;
                    if (Math.Abs(dv - Math.Round(dv)) < 1e-9) v = (long)Math.Round(dv);
                }
                cur[parts[parts.Length - 1]] = v;
            }
            return Catalog.Pretty(js.Serialize(root));
        }

        /// <summary>Remplace (ou ajoute à la fin) le bloc géré par MyDashboard dans un fichier .cfg.</summary>
        public static string CfgBlock(string text, string body)
        {
            var lines = Lines(text);
            int s = lines.FindIndex(x => x.StartsWith("// >>> MyDashboard", StringComparison.Ordinal));
            if (s >= 0)
            {
                int en = lines.FindIndex(s, x => x.StartsWith(BlockEnd, StringComparison.Ordinal));
                lines.RemoveRange(s, (en >= 0 ? en : lines.Count - 1) - s + 1);
                while (s > 0 && s <= lines.Count && lines[s - 1].Trim().Length == 0 && (s == lines.Count)) { lines.RemoveAt(s - 1); s--; }
            }
            if (body.Length > 0)
            {
                if (lines.Count > 0 && lines[lines.Count - 1].Trim().Length > 0) lines.Add("");
                lines.Add(BlockStart);
                lines.AddRange(Lines(body));
                lines.Add(BlockEnd);
            }
            return Join(lines, text);
        }
    }
}
