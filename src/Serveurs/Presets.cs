using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MyDashboard.ServeursApp
{
    /// <summary>Lit les valeurs déjà présentes dans les fichiers du jeu (pour afficher les vraies valeurs, pas celles par défaut).</summary>
    public static class SettingsReader
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>Valeurs trouvées dans les fichiers, ramenées au format de la page (true/false, nombres avec un point…).</summary>
        public static Dictionary<string, string> ReadAll(ServerEntry e)
        {
            var res = new Dictionary<string, string>();
            var g = Catalog.Get(e.Game);
            if (g == null || g.SetFiles == null || string.IsNullOrEmpty(e.Dir)) return res;
            foreach (var f in g.SetFiles)
            {
                if (f.Format == "arg") continue;
                string path = Path.Combine(e.Dir, f.Path);
                try
                {
                    if (!File.Exists(path)) continue;
                    var opts = g.Options.Where(o => o.File == f.Id).ToList();
                    foreach (var kv in Read(f, opts, File.ReadAllText(path))) res[kv.Key] = kv.Value;
                }
                catch { }
            }
            return res;
        }

        /// <summary>Lit un fichier (texte déjà chargé) : clé du réglage → valeur.</summary>
        public static Dictionary<string, string> Read(SetFile f, List<OptionDef> opts, string text)
        {
            var raw = new Dictionary<string, string>();
            switch (f.Format)
            {
                case "ini": foreach (var o in opts) { var v = IniGet(text, o.Section ?? "", o.Name); if (v != null) raw[o.Key] = v; } break;
                case "kv":
                case "props":
                    {
                        var lines = Lines(text);
                        foreach (var o in opts)
                        {
                            var l = lines.FirstOrDefault(x => x.StartsWith(o.Name + "=", StringComparison.Ordinal));
                            if (l == null) continue;
                            var v = l.Substring(o.Name.Length + 1);
                            if (f.Format == "props") v = PropUnescape(v);
                            raw[o.Key] = v;
                        }
                        break;
                    }
                case "lua": foreach (var kv in LuaGet(text, opts)) raw[kv.Key] = kv.Value; break;
                case "jsonall":
                    {
                        Dictionary<string, object> all;
                        try { all = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(text); } catch { break; }
                        if (all == null) break;
                        object blk;
                        var block = (all.TryGetValue("1", out blk) ? blk : null) as Dictionary<string, object> ?? all.Values.OfType<Dictionary<string, object>>().FirstOrDefault();
                        if (block == null) break;
                        foreach (var o in opts)
                        {
                            object v;
                            if (!block.TryGetValue(o.Name, out v) || v == null) continue;
                            double dv = Convert.ToDouble(v, Inv);
                            raw[o.Key] = o.Kind == OptKind.Bool ? (dv != 0 ? "true" : "false") : Settings.Fmt(dv);
                        }
                        break;
                    }
                case "dstworld":
                    foreach (var o in opts)
                    {
                        var dm = System.Text.RegularExpressions.Regex.Match(text, "(?m)^\\s*" + System.Text.RegularExpressions.Regex.Escape(o.Name) + "\\s*=\\s*\"([^\"]*)\"");
                        if (dm.Success) raw[o.Key] = dm.Groups[1].Value;
                    }
                    break;
                case "json":
                case "jsonkey":
                    {
                        Dictionary<string, object> root;
                        try { root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(text); } catch { break; }
                        if (root == null) break;
                        foreach (var o in opts)
                        {
                            var parts = f.Format == "jsonkey"
                                ? (o.Section != null ? o.Section.Split('.') : new string[0]).Concat(new[] { o.Name }).ToArray()
                                : ((o.Section != null ? o.Section + "." : "") + o.Name).Split('.');
                            object cur = root;
                            foreach (var p in parts)
                            {
                                var d = cur as Dictionary<string, object>; object nx;
                                if (d == null || !d.TryGetValue(p, out nx)) { cur = null; break; }
                                cur = nx;
                            }
                            if (cur == null || cur is Dictionary<string, object> || cur is System.Collections.ArrayList) continue;
                            if (cur is bool) raw[o.Key] = (bool)cur ? "true" : "false";
                            else if (cur is int || cur is long || cur is double || cur is decimal) raw[o.Key] = Settings.Fmt(Convert.ToDouble(cur, Inv));
                            else raw[o.Key] = Convert.ToString(cur, Inv);
                        }
                        break;
                    }
                case "pal":
                    {
                        var m = Regex.Match(text, @"OptionSettings=\((.*)\)", RegexOptions.Singleline);
                        if (!m.Success) break;
                        foreach (var o in opts)
                        {
                            var mm = Regex.Match(m.Groups[1].Value, @"(^|,)" + Regex.Escape(o.Name) + @"=(""[^""]*""|[^,]*)");
                            if (mm.Success) raw[o.Key] = mm.Groups[2].Value.Trim().Trim('"');
                        }
                        break;
                    }
                case "xml7":
                    {
                        var stripped = Regex.Replace(text, "<!--.*?-->", "", RegexOptions.Singleline);
                        foreach (var o in opts)
                        {
                            var mm = Regex.Match(stripped, @"<property\s+name=""" + Regex.Escape(o.Name) + @"""\s+value=""([^""]*)""");
                            if (mm.Success) raw[o.Key] = System.Net.WebUtility.HtmlDecode(mm.Groups[1].Value);
                        }
                        break;
                    }
                case "cfg":
                    {
                        // la dernière ligne gagne, comme dans le jeu
                        foreach (var line in Lines(text))
                        {
                            var t = line.Trim();
                            if (t.Length == 0 || t.StartsWith("//")) continue;
                            int c = t.IndexOf("//", StringComparison.Ordinal);
                            if (c > 0 && t.LastIndexOf('"', c) < 0) t = t.Substring(0, c).Trim();
                            var mm = Regex.Match(t, @"^(\S+)\s+(.*)$");
                            if (!mm.Success) continue;
                            var o = opts.FirstOrDefault(x => string.Equals(x.Name, mm.Groups[1].Value, StringComparison.OrdinalIgnoreCase));
                            if (o != null) raw[o.Key] = mm.Groups[2].Value.Trim().Trim('"');
                        }
                        break;
                    }
            }
            var res = new Dictionary<string, string>();
            foreach (var kv in raw)
            {
                var o = opts.First(x => x.Key == kv.Key);
                var v = Normalize(o, f, kv.Value);
                if (v != null) res[kv.Key] = v;
            }
            return res;
        }

        /// <summary>Valeur du fichier → valeur de la page ; null si elle ne colle pas au réglage (on garde alors l'affichage par défaut).</summary>
        public static string Normalize(OptionDef o, SetFile f, string v)
        {
            v = (v ?? "").Trim();
            switch (o.Kind)
            {
                case OptKind.Bool:
                    if (string.Equals(v, f.True, StringComparison.OrdinalIgnoreCase) || v.Equals("true", StringComparison.OrdinalIgnoreCase) || v == "1") return "true";
                    if (string.Equals(v, f.False, StringComparison.OrdinalIgnoreCase) || v.Equals("false", StringComparison.OrdinalIgnoreCase) || v == "0") return "false";
                    return null;
                case OptKind.Number:
                case OptKind.Int:
                    {
                        double d;
                        if (!double.TryParse(v.Replace(',', '.'), NumberStyles.Float, Inv, out d)) return null;
                        var s = o.Kind == OptKind.Int ? ((long)Math.Round(d)).ToString(Inv) : Settings.Fmt(d);
                        return o.Check(s) == null ? s : null;
                    }
                case OptKind.Choice:
                    {
                        if (o.Choices == null) return v;
                        var c = o.Choices.FirstOrDefault(x => x[0] == v) ?? o.Choices.FirstOrDefault(x => string.Equals(x[0], v, StringComparison.OrdinalIgnoreCase));
                        if (c == null)
                        {
                            double a, b;   // 1 et 1.0, 0.000004 et 4e-06…
                            if (double.TryParse(v, NumberStyles.Float, Inv, out a))
                                c = o.Choices.FirstOrDefault(x => double.TryParse(x[0], NumberStyles.Float, Inv, out b) && Math.Abs(a - b) <= Math.Abs(b) * 1e-9);
                        }
                        return c != null ? c[0] : null;
                    }
                default: return v;
            }
        }

        // ------------------------------------------------------------------ formats

        static List<string> Lines(string text)
        {
            if (string.IsNullOrEmpty(text)) return new List<string>();
            return text.Replace("\r\n", "\n").Split('\n').ToList();
        }

        public static string IniGet(string text, string sect, string key)
        {
            bool inside = false;
            foreach (var line in Lines(text))
            {
                var t = line.Trim();
                if (t.StartsWith("[") && t.EndsWith("]")) { inside = string.Equals(t.Substring(1, t.Length - 2), sect, StringComparison.OrdinalIgnoreCase); continue; }
                if (!inside || t.StartsWith(";") || t.StartsWith("#")) continue;
                int eq = t.IndexOf('=');
                if (eq > 0 && string.Equals(t.Substring(0, eq).Trim(), key, StringComparison.OrdinalIgnoreCase)) return t.Substring(eq + 1).Trim();
            }
            return null;
        }

        static string PropUnescape(string v)
        {
            return Regex.Replace(v, @"\\u([0-9a-fA-F]{4})|\\(.)", m => m.Groups[1].Success ? ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString() : m.Groups[2].Value);
        }

        static Dictionary<string, string> LuaGet(string text, List<OptionDef> opts)
        {
            var res = new Dictionary<string, string>();
            var lines = Lines(text);
            var stack = new List<string>();
            var open = new Regex(@"^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*\{\s*$");
            var close = new Regex(@"^\s*\}\s*,?\s*$");
            var val = new Regex(@"^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(.*?),?\s*(--.*)?$");
            var byPath = new Dictionary<string, OptionDef>();
            foreach (var o in opts) byPath["SandboxVars" + (string.IsNullOrEmpty(o.Section) ? "" : "." + o.Section) + "|" + o.Name] = o;
            foreach (var l in lines)
            {
                var m = open.Match(l);
                if (m.Success) { stack.Add(m.Groups[1].Value); continue; }
                if (close.IsMatch(l)) { if (stack.Count > 0) stack.RemoveAt(stack.Count - 1); continue; }
                var v = val.Match(l);
                if (!v.Success) continue;
                OptionDef o;
                if (!byPath.TryGetValue(string.Join(".", stack) + "|" + v.Groups[1].Value, out o) || res.ContainsKey(o.Key)) continue;
                var s = v.Groups[2].Value.Trim();
                if (s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"') s = s.Substring(1, s.Length - 2).Replace("\\\"", "\"").Replace("\\\\", "\\");
                res[o.Key] = s;
            }
            return res;
        }
    }

    /// <summary>Un préréglage : nom, explication, et les valeurs qu'il pose (nom du réglage → valeur).</summary>
    public class Preset
    {
        public string Name, Desc;
        public string[][] Values;
    }

    /// <summary>Préréglages par jeu, et copie des réglages d'un serveur à l'autre.</summary>
    public static class Presets
    {
        static Preset P(string name, string desc, params string[] kv)
        {
            var l = new List<string[]>();
            for (int i = 0; i + 1 < kv.Length; i += 2) l.Add(new[] { kv[i], kv[i + 1] });
            return new Preset { Name = name, Desc = desc, Values = l.ToArray() };
        }

        static readonly Dictionary<string, Preset[]> all = new Dictionary<string, Preset[]>
        {
            { "valheim", new[] {
                P("Détente", "Combats faciles, on garde tout en mourant, plus de ressources, peu de raids.", "combat", "easy", "deathpenalty", "casual", "resources", "more", "raids", "less"),
                P("Boosté ×2", "Deux fois plus de ressources, le reste normal.", "combat", "", "deathpenalty", "", "resources", "muchmore", "raids", ""),
                P("Normal", "Tout comme le jeu de base.", "combat", "", "deathpenalty", "", "resources", "", "raids", "", "portals", ""),
                P("Hardcore", "Combats difficiles, on perd tout en mourant, moins de ressources, raids fréquents.", "combat", "hard", "deathpenalty", "hardcore", "resources", "less", "raids", "more") } },
            { "ark", new[] {
                P("Boosté ×3", "Expérience, récolte, apprivoisement et élevage trois fois plus rapides.",
                    "XPMultiplier", "3", "HarvestAmountMultiplier", "3", "TamingSpeedMultiplier", "3", "BabyMatureSpeedMultiplier", "3", "EggHatchSpeedMultiplier", "3", "MatingIntervalMultiplier", "0.33"),
                P("Boosté ×10", "Pour avancer très vite entre potes.",
                    "XPMultiplier", "10", "HarvestAmountMultiplier", "10", "TamingSpeedMultiplier", "10", "BabyMatureSpeedMultiplier", "10", "EggHatchSpeedMultiplier", "10", "MatingIntervalMultiplier", "0.1"),
                P("Détente", "Boosté ×2, on a moins faim et soif, les créatures font moins mal.",
                    "XPMultiplier", "2", "HarvestAmountMultiplier", "2", "TamingSpeedMultiplier", "2", "PlayerCharacterFoodDrainMultiplier", "0.5", "PlayerCharacterWaterDrainMultiplier", "0.5", "DinoDamageMultiplier", "0.7"),
                P("Officiel", "Comme les serveurs officiels : créatures jusqu'au niveau 150, taux normaux.",
                    "XPMultiplier", "1", "HarvestAmountMultiplier", "1", "TamingSpeedMultiplier", "1", "OverrideOfficialDifficulty", "5", "DifficultyOffset", "1"),
                P("Hardcore", "Créatures plus fortes, faim et soif plus rapides, taux normaux.",
                    "XPMultiplier", "1", "HarvestAmountMultiplier", "1", "TamingSpeedMultiplier", "1", "OverrideOfficialDifficulty", "5", "DinoDamageMultiplier", "1.5", "PlayerCharacterFoodDrainMultiplier", "1.5", "PlayerCharacterWaterDrainMultiplier", "1.5") } },
            { "palworld", new[] {
                P("Boosté ×3", "Expérience, ressources et butin ×3, captures plus faciles, œufs plus rapides.",
                    "ExpRate", "3", "PalCaptureRate", "2", "CollectionDropRate", "3", "EnemyDropItemRate", "3", "WorkSpeedRate", "2", "PalEggDefaultHatchingTime", "2"),
                P("Détente", "On ne perd rien en mourant, on encaisse mieux, expérience ×2.",
                    "DeathPenalty", "None", "PlayerDamageRateDefense", "0.5", "ExpRate", "2", "PalEggDefaultHatchingTime", "12"),
                P("Hardcore", "On perd tout en mourant, on encaisse deux fois plus, expérience réduite.",
                    "DeathPenalty", "All", "PlayerDamageRateDefense", "2", "ExpRate", "0.5", "PalCaptureRate", "0.8") } },
            { "vrising", new[] {
                P("Détente", "Ressources et fabrication ×2, on encaisse mieux.", "MaterialYieldModifier_Global", "2", "CraftRateModifier", "2", "RefinementRateModifier", "2", "DamageReceivedModifier", "0.6"),
                P("Boosté ×3", "Ressources ×3, fabrication et raffinage ×4.", "MaterialYieldModifier_Global", "3", "CraftRateModifier", "4", "RefinementRateModifier", "4"),
                P("Hardcore", "Ressources réduites, on encaisse plus.", "MaterialYieldModifier_Global", "0.75", "CraftRateModifier", "1", "RefinementRateModifier", "1", "DamageReceivedModifier", "1.5") } },
            { "enshrouded", new[] {
                P("Détente", "Préréglage « Détente » du jeu.", "gameSettingsPreset", "Relaxed"),
                P("Normal", "Préréglage par défaut du jeu.", "gameSettingsPreset", "Default"),
                P("Difficile", "Préréglage « Difficile » du jeu.", "gameSettingsPreset", "Hard"),
                P("Survie", "Préréglage « Survie » du jeu.", "gameSettingsPreset", "Survival") } },
            { "zomboid", new[] {
                P("Détente", "Peu de zombies lents, kit de départ, nourriture qui dure, compétences ×2.",
                    "Zombies", "5", "PopulationMultiplier", "0.15", "Speed", "3", "StarterKit", "true", "FoodRotSpeed", "4", "MultiplierConfig.Global", "2"),
                P("Boosté ×3", "Compétences trois fois plus rapides, le reste normal.", "MultiplierConfig.Global", "3", "MultiplierConfig.GlobalToggle", "true"),
                P("Normal", "Zombies et compétences comme le jeu de base.", "Zombies", "4", "PopulationMultiplier", "0.65", "Speed", "4", "MultiplierConfig.Global", "1"),
                P("Hardcore", "Beaucoup de zombies rapides, blessures graves, nourriture qui pourrit vite.",
                    "Zombies", "2", "PopulationMultiplier", "1.6", "Speed", "2", "InjurySeverity", "3", "FoodRotSpeed", "2", "StarterKit", "false") } },
            { "minecraft", new[] {
                P("Paisible", "Pas de monstres.", "difficulty", "peaceful"),
                P("Facile", "Difficulté facile.", "difficulty", "easy"),
                P("Normal", "Difficulté normale.", "difficulty", "normal"),
                P("Difficile", "Difficulté difficile.", "difficulty", "hard") } },
            { "rust", new[] {
                P("Construction tranquille", "Fabrication instantanée et pas d'entretien de la base.", "craft.instant", "true", "decay.upkeep", "false"),
                P("Normal", "Fabrication et entretien comme le jeu de base.", "craft.instant", "false", "decay.upkeep", "true") } },
            { "factorio", new[] {
                P("Recherches rapides", "Recherches deux fois moins chères (monde neuf).", "technology_price_multiplier", "0.5"),
                P("Marathon", "Recherches quatre fois plus chères (monde neuf).", "technology_price_multiplier", "4") } },
        };

        public static Preset[] For(string game) { Preset[] l; return all.TryGetValue(game ?? "", out l) ? l : new Preset[0]; }

        /// <summary>Le réglage désigné par un nom de préréglage : clé exacte, sinon nom dans le fichier, sinon « Section.Nom ».</summary>
        public static OptionDef Find(GameDef g, string name)
        {
            var o = g.Options.FirstOrDefault(x => x.Key == name);
            if (o != null) return o;
            var l = g.Options.Where(x => x.Name == name).ToList();
            if (l.Count == 1) return l[0];
            l = g.Options.Where(x => x.Section != null && x.Section + "." + x.Name == name).ToList();
            return l.Count == 1 ? l[0] : null;
        }

        /// <summary>Pose un préréglage dans les valeurs affichées ; renvoie le nombre de réglages posés.</summary>
        public static int Apply(GameDef g, Preset p, Dictionary<string, string> vals)
        {
            int n = 0;
            foreach (var kv in p.Values)
            {
                var o = Find(g, kv[0]);
                if (o == null || o.Check(kv[1]) != null) continue;
                vals[o.Key] = kv[1]; n++;
            }
            return n;
        }

        /// <summary>Copie les réglages de jeu d'un autre serveur (pas les textes : nom, mot de passe, messages, graine…).</summary>
        public static int CopyFrom(GameDef g, ServerEntry from, Dictionary<string, string> vals)
        {
            int n = 0;
            var read = SettingsReader.ReadAll(from);
            foreach (var o in g.Options)
            {
                if (o.Kind == OptKind.Text) continue;
                string v;
                if (Catalog.Set(from, o.Key)) v = Catalog.O(from, o.Key);
                else if (!read.TryGetValue(o.Key, out v)) v = o.Default;
                if (vals[o.Key] != v) n++;
                vals[o.Key] = v;
            }
            return n;
        }
    }
}
