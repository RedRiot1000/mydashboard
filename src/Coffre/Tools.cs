using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.CoffreApp
{
    // ====================================================================== générateur

    /// <summary>Générateur de mots de passe (mêmes réglages que CoffreFort : caractères, mots français ou code PIN). Aléa cryptographique.</summary>
    public static class Gen
    {
        public const string Symbols = "!@#$%^&*()-_=+[]{};:,.<>/?~";
        const string Ambiguous = "Il1O0o|`'\"";
        static readonly RandomNumberGenerator Rng = RandomNumberGenerator.Create();

        public static Dictionary<string, object> Defaults()
        {
            return new Dictionary<string, object>
            {
                { "mode", "chars" }, { "length", 20 }, { "lower", true }, { "upper", true }, { "digits", true }, { "symbols", true }, { "symbol_set", Symbols },
                { "min_upper", 1 }, { "min_lower", 1 }, { "min_digits", 2 }, { "min_symbols", 2 }, { "digits_pos", "partout" }, { "symbols_pos", "partout" },
                { "avoid_ambiguous", false }, { "exclude", "" }, { "start_letter", false }, { "no_repeat", false },
                { "words", 5 }, { "separator", "-" }, { "separator_custom", "+" }, { "case", "initiale" }, { "word_digits", 2 }, { "word_digits_pos", "fin" },
                { "word_symbols", 1 }, { "word_symbols_pos", "fin" }, { "min_word", 3 }, { "max_word", 9 }, { "pin_length", 6 }
            };
        }

        /// <summary>Réglages enregistrés (ceux de CoffreFort), complétés par les valeurs de départ.</summary>
        public static Dictionary<string, object> Options()
        {
            var o = Defaults();
            foreach (var kv in CoffreSettings.Dict("generator"))
                if (o.ContainsKey(kv.Key) && kv.Value != null && (kv.Value.GetType() == o[kv.Key].GetType() || (o[kv.Key] is int && kv.Value is int))) o[kv.Key] = kv.Value;
            return o;
        }

        public static void SaveOptions(Dictionary<string, object> o) { CoffreSettings.Set("generator", o); }

        static string S(Dictionary<string, object> o, string k) { return Convert.ToString(o[k], CultureInfo.InvariantCulture); }
        static int N(Dictionary<string, object> o, string k) { return Convert.ToInt32(o[k], CultureInfo.InvariantCulture); }
        static bool B(Dictionary<string, object> o, string k) { return o[k] is bool && (bool)o[k]; }

        public static int Below(int n)
        {
            if (n <= 1) return 0;
            var b = new byte[4];
            uint limit = uint.MaxValue - uint.MaxValue % (uint)n;
            while (true) { Rng.GetBytes(b); uint x = BitConverter.ToUInt32(b, 0); if (x < limit) return (int)(x % (uint)n); }
        }
        static char Pick(string s) { return s[Below(s.Length)]; }
        static void Shuffle<T>(List<T> l) { for (int i = l.Count - 1; i > 0; i--) { int j = Below(i + 1); var t = l[i]; l[i] = l[j]; l[j] = t; } }

        static string Pool(string chars, Dictionary<string, object> o)
        {
            var bad = S(o, "exclude") + (B(o, "avoid_ambiguous") ? Ambiguous : "");
            return new string(chars.Where(c => bad.IndexOf(c) < 0).Distinct().ToArray());
        }

        static Dictionary<string, string> Families(Dictionary<string, object> o)
        {
            var f = new Dictionary<string, string>();
            if (B(o, "lower")) f["lower"] = Pool("abcdefghijklmnopqrstuvwxyz", o);
            if (B(o, "upper")) f["upper"] = Pool("ABCDEFGHIJKLMNOPQRSTUVWXYZ", o);
            if (B(o, "digits")) f["digits"] = Pool("0123456789", o);
            if (B(o, "symbols")) f["symbols"] = Pool(S(o, "symbol_set").Length > 0 ? S(o, "symbol_set") : Symbols, o);
            return f.Where(kv => kv.Value.Length > 0).ToDictionary(kv => kv.Key, kv => kv.Value);
        }

        static List<char> Place(List<char> body, List<char> block, string pos)
        {
            if (pos == "debut") return block.Concat(body).ToList();
            if (pos == "fin") return body.Concat(block).ToList();
            if (pos == "milieu") { int mid = body.Count / 2; return body.Take(mid).Concat(block).Concat(body.Skip(mid)).ToList(); }
            int half = (block.Count + 1) / 2;
            return block.Take(half).Concat(body).Concat(block.Skip(half)).ToList();
        }

        public static string Make(Dictionary<string, object> o = null)
        {
            o = o ?? Options();
            var mode = S(o, "mode");
            if (mode == "pin") return new string(Enumerable.Range(0, Math.Max(4, N(o, "pin_length"))).Select(i => Pick("0123456789")).ToArray());
            if (mode == "words") return MakeWords(o);
            var fam = Families(o);
            if (fam.Count == 0) throw new ArgumentException("Choisis au moins un type de caractères.");
            int length = N(o, "length");
            var need = new Dictionary<string, int>();
            foreach (var k in new[] { "lower", "upper", "digits", "symbols" }) need[k] = fam.ContainsKey(k) ? Math.Max(N(o, "min_" + k), 1) : 0;
            var grouped = new Dictionary<string, string>();
            foreach (var k in new[] { "digits", "symbols" }) if (fam.ContainsKey(k) && S(o, k + "_pos") != "partout") grouped[k] = S(o, k + "_pos");
            if (need.Values.Sum() > length) throw new ArgumentException("Longueur trop courte pour les minimums demandés.");
            if (grouped.Count > 0 && fam.Keys.All(grouped.ContainsKey)) throw new ArgumentException("Il faut au moins un type de caractères « mélangés partout ».");
            var blocks = grouped.ToDictionary(kv => kv.Key, kv => Enumerable.Range(0, need[kv.Key]).Select(i => Pick(fam[kv.Key])).ToList());
            var free = fam.Where(kv => !grouped.ContainsKey(kv.Key)).ToList();
            var body = new List<char>();
            foreach (var kv in free) for (int i = 0; i < need[kv.Key]; i++) body.Add(Pick(kv.Value));
            var alphabet = string.Concat(free.Select(kv => kv.Value));
            int rest = length - body.Count - blocks.Values.Sum(b => b.Count);
            for (int i = 0; i < rest; i++) body.Add(Pick(alphabet));
            for (int t = 0; t < 200; t++)
            {
                Shuffle(body);
                if (B(o, "start_letter") && !(body.Count > 0 && char.IsLetter(body[0])) && body.Any(char.IsLetter)) continue;
                if (B(o, "no_repeat") && Enumerable.Range(1, Math.Max(0, body.Count - 1)).Any(i => body[i] == body[i - 1])) continue;
                break;
            }
            var chars = body;
            foreach (var kv in grouped) chars = Place(chars, blocks[kv.Key], kv.Value);
            return new string(chars.ToArray());
        }

        static List<string> WordList(Dictionary<string, object> o)
        {
            int lo = Math.Min(N(o, "min_word"), N(o, "max_word")), hi = Math.Max(N(o, "min_word"), N(o, "max_word"));
            var w = Words.All.Where(x => x.Length >= lo && x.Length <= hi).ToList();
            if (w.Count < 100) throw new ArgumentException("Trop peu de mots avec ces longueurs : élargis la plage.");
            return w;
        }

        static string Case(string w, string mode)
        {
            if (mode == "initiale") return char.ToUpperInvariant(w[0]) + w.Substring(1).ToLowerInvariant();
            if (mode == "maj") return w.ToUpperInvariant();
            if (mode == "hasard") return Below(2) == 1 ? w.ToUpperInvariant() : Below(2) == 1 ? Case(w, "initiale") : w;
            return w;
        }

        static string MakeWords(Dictionary<string, object> o)
        {
            var list = WordList(o);
            var cas = S(o, "case");
            var picked = Enumerable.Range(0, Math.Max(2, N(o, "words"))).Select(i => Case(list[Below(list.Count)], cas)).ToList();
            if (cas == "une")
            {
                int total = picked.Sum(p => p.Length), k = Below(total);
                for (int i = 0; i < picked.Count; i++) { if (k < picked[i].Length) { picked[i] = picked[i].Substring(0, k) + char.ToUpperInvariant(picked[i][k]) + picked[i].Substring(k + 1); break; } k -= picked[i].Length; }
            }
            var sym = S(o, "symbol_set").Length > 0 ? S(o, "symbol_set") : Symbols;
            var sep = S(o, "separator");
            var seps = Enumerable.Range(0, picked.Count - 1).Select(i => sep == "chiffre" ? Pick("0123456789").ToString() : sep == "symbole" ? Pick(sym).ToString() : sep == "perso" ? S(o, "separator_custom") : sep).ToList();
            foreach (var x in new[] { new { A = "0123456789", C = N(o, "word_digits"), P = S(o, "word_digits_pos") }, new { A = sym, C = N(o, "word_symbols"), P = S(o, "word_symbols_pos") } })
            {
                var add = new string(Enumerable.Range(0, Math.Max(0, x.C)).Select(i => Pick(x.A)).ToArray());
                if (add.Length == 0) continue;
                if (x.P == "debut") picked[0] = add + picked[0];
                else if (x.P == "fin") picked[picked.Count - 1] += add;
                else if (x.P == "milieu") picked[picked.Count / 2] = add + picked[picked.Count / 2];
                else if (x.P == "mots" && picked.Count > 1) foreach (var c in add) picked[Below(picked.Count - 1)] += c;
                else foreach (var c in add) { int k = Below(picked.Count); int cut = Below(picked[k].Length + 1); picked[k] = picked[k].Substring(0, cut) + c + picked[k].Substring(cut); }
            }
            var sb = new StringBuilder(picked[0]);
            for (int i = 1; i < picked.Count; i++) sb.Append(seps[i - 1]).Append(picked[i]);
            return sb.ToString();
        }

        /// <summary>Aléa réel du réglage, en bits (ce qui mesure vraiment la solidité ; sous-estimé quand le calcul exact est compliqué).</summary>
        public static double Bits(Dictionary<string, object> o)
        {
            var mode = S(o, "mode");
            if (mode == "pin") return N(o, "pin_length") * Math.Log(10, 2);
            if (mode == "words")
            {
                int n = N(o, "words");
                double bits;
                try { bits = n * Math.Log(WordList(o).Count, 2); } catch { return 0; }
                var cas = S(o, "case");
                if (cas == "hasard") bits += n * 1.5; else if (cas == "une") bits += Math.Log(n * 6, 2);
                int sym = (S(o, "symbol_set").Length > 0 ? S(o, "symbol_set") : Symbols).Length;
                var sep = S(o, "separator");
                if (sep == "chiffre" || sep == "symbole") bits += (n - 1) * Math.Log(sep == "chiffre" ? 10 : sym, 2);
                return bits + N(o, "word_digits") * Math.Log(10, 2) + N(o, "word_symbols") * Math.Log(sym, 2);
            }
            var fam = Families(o);
            if (fam.Count == 0) return 0;
            var grouped = new[] { "digits", "symbols" }.Where(k => fam.ContainsKey(k) && S(o, k + "_pos") != "partout").ToList();
            var free = string.Concat(fam.Where(kv => !grouped.Contains(kv.Key)).Select(kv => kv.Value));
            int nGrouped = grouped.Sum(k => Math.Max(N(o, "min_" + k), 1));
            double b = (N(o, "length") - nGrouped) * Math.Log(Math.Max(free.Length, 1), 2);
            b += grouped.Sum(k => Math.Max(N(o, "min_" + k), 1) * Math.Log(fam[k].Length, 2));
            if (B(o, "start_letter")) b -= 1;
            return Math.Max(b, 0);
        }

        /// <summary>Estimation grossière d'un mot de passe quelconque (familles présentes, répétitions).</summary>
        public static double Estimate(string pw)
        {
            if (string.IsNullOrEmpty(pw)) return 0;
            int size = (pw.Any(char.IsLower) ? 26 : 0) + (pw.Any(char.IsUpper) ? 26 : 0) + (pw.Any(char.IsDigit) ? 10 : 0) + (pw.Any(c => !char.IsLetterOrDigit(c)) ? 32 : 0);
            if (size == 0) return 0;
            double bits = pw.Length * Math.Log(size, 2);
            double unique = pw.Distinct().Count() / (double)pw.Length;
            return bits * Math.Min(1, 0.5 + unique);
        }

        public static string Strength(double bits, out Color color)
        {
            if (bits < 40) { color = Modules.C("#F87171"); return "Très faible"; }
            if (bits < 60) { color = Modules.C("#FB923C"); return "Faible"; }
            if (bits < 80) { color = Modules.C("#FBBF24"); return "Correct"; }
            if (bits < 110) { color = Modules.C("#34D399"); return "Fort"; }
            color = Modules.C("#10B981"); return "Très fort";
        }
    }

    // ====================================================================== santé

    public class Issue { public string Kind, Text; }

    /// <summary>Mots de passe faibles, réutilisés, anciens, et (en option) vus dans des fuites. Tout est analysé sur le PC.</summary>
    public static class Health
    {
        public const int OldDays = 365, MinLength = 10, MinBits = 60;
        static readonly string[] Common = { "password", "motdepasse", "azerty", "qwerty", "123456", "654321", "111111", "000000", "abc123", "iloveyou", "jetaime", "soleil", "bonjour",
            "doudou", "chouchou", "loulou", "marseille", "football", "dragon", "monkey", "letmein", "welcome", "admin", "princess", "superman", "batman", "azertyuiop", "qwertyuiop",
            "nicolas", "camille", "0123", "1234", "2345", "abcd" };
        public static readonly string[] Kinds = { "pwned", "reused", "weak", "old" };
        public static readonly Dictionary<string, string> Labels = new Dictionary<string, string> { { "pwned", "Dans une fuite" }, { "reused", "Réutilisé" }, { "weak", "Faible" }, { "old", "Ancien" } };

        public static string Weakness(Entry e)
        {
            var pw = e.Password; var low = pw.ToLowerInvariant();
            if (pw.Length < MinLength) return "seulement " + pw.Length + " caractères";
            var w = Common.FirstOrDefault(low.Contains);
            if (w != null) return "contient « " + w + " », très courant";
            var site = Regex.Replace(e.Site.ToLowerInvariant(), "[^a-z0-9]", "");
            if (site.Length >= 4 && Regex.Replace(low, "[^a-z0-9]", "").Contains(site)) return "contient le nom du site";
            if (Regex.IsMatch(pw, @"(.)\1\1\1")) return "même caractère répété";
            if (Gen.Estimate(pw) < MinBits) return "trop simple (peu de types de caractères)";
            return null;
        }

        static string Base(string pw) { return Regex.Replace(pw.ToLowerInvariant(), @"[\d\W_]+$", ""); }

        public static double AgeDays(Entry e)
        {
            double t = e.PwChanged > 0 ? e.PwChanged : e.Created > 0 ? e.Created : e.Modified;
            return t > 0 ? (VaultFile.Now() - t) / 86400 : 0;
        }

        static string Names(List<Entry> others)
        {
            var n = others.Take(2).Select(o => o.Site + (o.Login.Length > 0 ? " (" + o.Login + ")" : "")).ToList();
            int more = others.Count - 2;
            return string.Join(", ", n) + (more > 0 ? " et " + more + " autre" + (more > 1 ? "s" : "") : "");
        }

        /// <summary>Problèmes par compte (id → liste), du plus grave au moins grave.</summary>
        public static Dictionary<string, List<Issue>> Analyze(List<Entry> entries, Dictionary<string, int> pwned)
        {
            var with = entries.Where(e => e.Password.Length > 0).ToList();
            var same = with.GroupBy(e => e.Password).ToDictionary(g => g.Key, g => g.ToList());
            var similar = with.Where(e => Base(e.Password).Length >= 5).GroupBy(e => Base(e.Password)).ToDictionary(g => g.Key, g => g.ToList());
            var res = new Dictionary<string, List<Issue>>();
            foreach (var e in with)
            {
                var f = new List<Issue>();
                int seen;
                if (pwned != null && pwned.TryGetValue(e.Id, out seen) && seen > 0) f.Add(new Issue { Kind = "pwned", Text = "vu " + seen.ToString("N0", CultureInfo.InvariantCulture).Replace(",", " ") + " fois dans des fuites" });
                var twins = same[e.Password].Where(o => o != e).ToList();
                List<Entry> sim;
                var near = similar.TryGetValue(Base(e.Password), out sim) ? sim.Where(o => o != e && !twins.Contains(o)).ToList() : new List<Entry>();
                if (twins.Count > 0) f.Add(new Issue { Kind = "reused", Text = "même mot de passe que " + Names(twins) });
                else if (near.Count > 0) f.Add(new Issue { Kind = "reused", Text = "presque identique à " + Names(near) });
                var why = Weakness(e);
                if (why != null) f.Add(new Issue { Kind = "weak", Text = why });
                double age = AgeDays(e);
                if (age > OldDays) f.Add(new Issue { Kind = "old", Text = "pas changé depuis " + (int)(age / 30) + " mois" });
                if (f.Count > 0) res[e.Id] = f;
            }
            return res;
        }

        /// <summary>Note sur 100 : une fuite ou une réutilisation pèse plus qu'un mot de passe ancien.</summary>
        public static int Score(List<Entry> entries, Dictionary<string, List<Issue>> issues)
        {
            int total = entries.Count(e => e.Password.Length > 0);
            if (total == 0) return 100;
            var w = new Dictionary<string, double> { { "pwned", 1.0 }, { "reused", 0.7 }, { "weak", 0.6 }, { "old", 0.25 } };
            double penalty = issues.Values.Sum(f => f.Max(i => w[i.Kind]));
            return Math.Max(0, (int)Math.Round(100 * (1 - penalty / total), MidpointRounding.ToEven));
        }

        /// <summary>
        /// Fuites connues (Have I Been Pwned, « k-anonymité ») : seuls les 5 premiers caractères de l'empreinte SHA-1 partent sur Internet,
        /// la comparaison se fait ici. Ni le mot de passe ni son empreinte complète ne quittent le PC.
        /// </summary>
        public static Dictionary<string, int> Pwned(List<Entry> entries)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var byPrefix = new Dictionary<string, List<KeyValuePair<string, string>>>();
            using (var sha = SHA1.Create())
                foreach (var e in entries.Where(x => x.Password.Length > 0))
                {
                    var h = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(e.Password))).Replace("-", "");
                    List<KeyValuePair<string, string>> l;
                    if (!byPrefix.TryGetValue(h.Substring(0, 5), out l)) byPrefix[h.Substring(0, 5)] = l = new List<KeyValuePair<string, string>>();
                    l.Add(new KeyValuePair<string, string>(h.Substring(5), e.Id));
                }
            var res = new Dictionary<string, int>();
            foreach (var kv in byPrefix)
            {
                var req = (HttpWebRequest)WebRequest.Create("https://api.pwnedpasswords.com/range/" + kv.Key);
                req.UserAgent = "MyDashboard"; req.Headers["Add-Padding"] = "true"; req.Timeout = 10000;
                string text;
                using (var resp = req.GetResponse()) using (var r = new StreamReader(resp.GetResponseStream(), Encoding.ASCII)) text = r.ReadToEnd();
                var found = new Dictionary<string, int>();
                foreach (var line in text.Split('\n'))
                {
                    var p = line.Trim().Split(':');
                    int n;
                    if (p.Length == 2 && int.TryParse(p[1], out n) && n > 0) found[p[0].ToUpperInvariant()] = n;
                }
                foreach (var it in kv.Value) { int n; if (found.TryGetValue(it.Key, out n)) res[it.Value] = n; }
            }
            return res;
        }
    }

    // ====================================================================== import CSV

    public class ImportItem
    {
        public string Site = "", Url = "", Username = "", Email = "", Password = "", Notes = "", Totp = "";
        public string State = "new";      // new, same (déjà là), changed (même compte, autre mot de passe)
        public Entry Twin;
        public bool Checked;
        public string Choice = "skip";   // compte déjà là avec un autre mot de passe : skip, replace (remplacer), both (garder les deux)
        public Dictionary<string, string> ToDict() { return new Dictionary<string, string> { { "site", Site }, { "url", Url }, { "username", Username }, { "email", Email }, { "password", Password }, { "notes", Notes }, { "totp", Totp } }; }
    }

    /// <summary>Import des mots de passe exportés par un navigateur (Chrome, Brave, Opera, Edge, Firefox, Bitwarden, LastPass…) au format CSV.</summary>
    public static class Importer
    {
        static readonly Dictionary<string, string[]> Columns = new Dictionary<string, string[]>
        {
            { "url", new[] { "url", "login_uri", "website", "origin", "web site", "site web", "adresse" } },
            { "username", new[] { "username", "login_username", "login", "user", "user name", "identifiant", "nom d'utilisateur" } },
            { "password", new[] { "password", "login_password", "pass", "mot de passe" } },
            { "totp", new[] { "totp", "login_totp", "otpauth", "otp", "2fa", "one-time password", "authenticator key" } },
            { "name", new[] { "name", "title", "titre", "nom" } },
            { "notes", new[] { "note", "notes", "extra", "comment", "comments" } },
            { "email", new[] { "email", "e-mail", "mail" } },
        };
        public static readonly string[][] Browsers =
        {
            new[] { "Chrome", "chrome://password-manager/settings", "Exporter les mots de passe" },
            new[] { "Brave", "brave://password-manager/settings", "Exporter les mots de passe" },
            new[] { "Opera / Opera GX", "opera://password-manager/settings", "Exporter les mots de passe" },
            new[] { "Edge", "edge://wallet/passwords", "⋯ › Exporter les mots de passe" },
            new[] { "Firefox", "about:logins", "⋯ › Exporter les identifiants" },
        };

        public static string Host(string url)
        {
            url = (url ?? "").Trim();
            if (url.Length == 0) return "";
            Uri u;
            if (!Uri.TryCreate(url.Contains("://") ? url : "https://" + url, UriKind.Absolute, out u)) return "";
            if (u.Scheme != "http" && u.Scheme != "https") return "";
            var h = u.Host.ToLowerInvariant();
            return h.StartsWith("www.") ? h.Substring(4) : h;
        }

        /// <summary>L'adresse (ou le nom s'il ressemble à un domaine) du compte correspond-elle au site ?</summary>
        public static bool Matches(Entry e, string host)
        {
            foreach (var c in new[] { e.Url.Trim(), e.Site.Trim() })
            {
                if (c.Length == 0 || c.Contains(" ") || !c.Contains(".")) continue;
                var h = Host(c);
                if (h.Length > 0 && (host == h || host.EndsWith("." + h))) return true;
            }
            return false;
        }

        public static string SiteName(string name, string url)
        {
            name = (name ?? "").Trim();
            if (url.StartsWith("android://"))
            {
                var package = url.Substring(url.IndexOf('@') + 1).Trim('/');
                var words = package.Split('.').Where(p => !new[] { "com", "android", "app", "apps", "mobile", "org", "net", "fr" }.Contains(p)).ToList();
                return (words.Count > 0 ? char.ToUpperInvariant(words[0][0]) + words[0].Substring(1) : package) + " (appli)";
            }
            var host = Host(url);
            if (name.Length > 0 && name.ToLowerInvariant() != host && name.ToLowerInvariant() != "www." + host && name.ToLowerInvariant() != url.ToLowerInvariant()) return name;
            var labels = host.Split('.').ToList();
            while (labels.Count > 2 && new[] { "accounts", "account", "login", "signin", "auth", "secure", "id", "m", "web" }.Contains(labels[0])) labels.RemoveAt(0);
            var r = string.Join(".", labels);
            return r.Length > 0 ? r : name.Length > 0 ? name : url.Length > 0 ? url : "Sans nom";
        }

        static List<List<string>> Parse(string text, char sep)
        {
            var rows = new List<List<string>>();
            var row = new List<string>(); var cell = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (quoted)
                {
                    if (c == '"') { if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; } else quoted = false; }
                    else cell.Append(c);
                }
                else if (c == '"') quoted = true;
                else if (c == sep) { row.Add(cell.ToString()); cell.Clear(); }
                else if (c == '\n' || c == '\r')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    row.Add(cell.ToString()); cell.Clear();
                    if (row.Any(x => x.Length > 0)) rows.Add(row);
                    row = new List<string>();
                }
                else cell.Append(c);
            }
            row.Add(cell.ToString());
            if (row.Any(x => x.Length > 0)) rows.Add(row);
            return rows;
        }

        public static List<ImportItem> Read(string path)
        {
            if (new FileInfo(path).Length > 20 * 1024 * 1024) throw new VaultError("Fichier trop gros pour un export de mots de passe.");
            var raw = File.ReadAllBytes(path);
            string text;
            try { text = new UTF8Encoding(false, true).GetString(raw); } catch { text = Encoding.GetEncoding(1252).GetString(raw); }
            if (text.Length > 0 && text[0] == '﻿') text = text.Substring(1);
            var first = text.Split('\n')[0];
            char sep = new[] { ',', ';', '\t' }.OrderByDescending(c => first.Count(x => x == c)).First();
            var rows = Parse(text, sep);
            if (rows.Count == 0) throw new VaultError("Fichier vide.");
            var header = rows[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
            var col = new Dictionary<string, int>();
            foreach (var kv in Columns) foreach (var n in kv.Value) { int i = header.IndexOf(n); if (i >= 0) { col[kv.Key] = i; break; } }
            if (!col.ContainsKey("password") || (!col.ContainsKey("url") && !col.ContainsKey("name")))
                throw new VaultError("Ce fichier ne ressemble pas à un export de mots de passe (il faut au moins les colonnes « url » ou « name », et « password »).");
            var res = new List<ImportItem>();
            var seen = new HashSet<string>();
            foreach (var row in rows.Skip(1))
            {
                Func<string, string> get = f => { int i; return col.TryGetValue(f, out i) && i < row.Count ? row[i].Trim() : ""; };
                var pw = get("password");
                if (pw.Length == 0) continue;
                string url = get("url"), user = get("username"), mail = get("email");
                if (mail.Length == 0 && user.Contains("@") && !user.Contains(" ") && user.Split('@').Last().Contains(".")) { mail = user; user = ""; }
                var it = new ImportItem { Site = SiteName(get("name"), url), Url = url, Username = user, Email = mail, Password = pw, Notes = get("notes"), Totp = get("totp") };
                var k = (Host(url).Length > 0 ? Host(url) : it.Site.ToLowerInvariant()) + "\u0001" + user.ToLowerInvariant() + "\u0001" + mail.ToLowerInvariant() + "\u0001" + pw;
                if (!seen.Add(k)) continue;
                res.Add(it);
            }
            return res.OrderBy(i => i.Site, StringComparer.CurrentCultureIgnoreCase).ThenBy(i => i.Username.Length > 0 ? i.Username : i.Email).ToList();
        }

        /// <summary>État de chaque ligne par rapport au coffre. Les comptes déjà là sont décochés.</summary>
        public static void Compare(List<ImportItem> items, List<Entry> entries)
        {
            foreach (var it in items)
            {
                var host = Host(it.Url);
                var login = (it.Username.Length > 0 ? it.Username : it.Email).ToLowerInvariant();
                var twins = entries.Where(e => ((host.Length > 0 && Matches(e, host)) || string.Equals(e.Site, it.Site, StringComparison.OrdinalIgnoreCase))
                    && (e.Username.ToLowerInvariant() == login || e.Email.ToLowerInvariant() == login)).ToList();
                it.Twin = twins.FirstOrDefault(e => e.Password == it.Password) ?? twins.FirstOrDefault();
                it.State = twins.Any(e => e.Password == it.Password) ? "same" : twins.Count > 0 ? "changed" : "new";
                it.Checked = it.State == "new";
            }
        }

        /// <summary>
        /// Comptes déjà dans le coffre (identiques, ou dont on remplace le mot de passe) pour lesquels le fichier apporte une clé de double authentification
        /// valide alors que le coffre n'en a pas : la clé est à ajouter. Une clé déjà enregistrée n'est jamais remplacée.
        /// </summary>
        public static List<ImportItem> KeysToAdd(IEnumerable<ImportItem> items)
        {
            return items.Where(i => i.Totp.Length > 0 && i.Twin != null && i.Twin.Totp.Length == 0
                && (i.State == "same" || (i.State == "changed" && i.Choice == "replace")) && Otp.Parse(i.Totp) != null).ToList();
        }

        /// <summary>Efface le fichier exporté (en clair) : contenu écrasé puis fichier supprimé, sans passer par la corbeille.</summary>
        public static void Wipe(string path)
        {
            long size = new FileInfo(path).Length;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Write))
            {
                var junk = VaultFile.Random((int)Math.Min(size, 1 << 20));
                for (long done = 0; done < size; done += junk.Length) fs.Write(junk, 0, (int)Math.Min(junk.Length, size - done));
                fs.Flush(true);
            }
            File.Delete(path);
        }
    }

    // ====================================================================== presse-papiers, Hello, inactivité

    /// <summary>Copie un secret hors de l'historique du presse-papiers (Win+V) et du cloud, et l'efface au bout de 30 s s'il y est encore.</summary>
    public static class SecureClip
    {
        static DispatcherTimer timer;
        static string last;
        public const int Seconds = 30;

        public static bool Copy(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            try
            {
                var o = new DataObject();
                o.SetText(text, TextDataFormat.UnicodeText);
                o.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[] { 1, 0, 0, 0 }));
                o.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[] { 0, 0, 0, 0 }));
                o.SetData("CanUploadToCloudClipboard", new MemoryStream(new byte[] { 0, 0, 0, 0 }));
                Clipboard.SetDataObject(o, false);
            }
            catch { return false; }
            last = text;
            if (timer == null)
            {
                timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Seconds) }; timer.Tick += (s, e) => { timer.Stop(); Clear(false); };
                // MyDashboard fermé avant les 30 s : le secret ne reste pas dans le presse-papiers
                if (Application.Current != null) Application.Current.Exit += (s, e) => Clear(false);
            }
            timer.Stop(); timer.Start();
            return true;
        }

        /// <summary>Vide le presse-papiers s'il contient encore le secret copié (force : même sans vérifier).</summary>
        public static void Clear(bool force)
        {
            if (last == null) return;
            try { if (force || (Clipboard.ContainsText() && Clipboard.GetText() == last)) Clipboard.Clear(); } catch { }
            last = null;
        }
    }

    /// <summary>Windows Hello (code PIN, empreinte, visage) par l'API Windows UserConsentVerifier, appelée par PowerShell.</summary>
    public static class Hello
    {
        const string Script = @"$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$asTask = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' } | Select-Object -First 1
function Await($op, $type) { $t = $asTask.MakeGenericMethod($type).Invoke($null, @($op)); $t.Wait(-1) | Out-Null; $t.Result }
$V = [Windows.Security.Credentials.UI.UserConsentVerifier, Windows.Security.Credentials.UI, ContentType = WindowsRuntime]
$avail = Await ($V::CheckAvailabilityAsync()) ([Windows.Security.Credentials.UI.UserConsentVerifierAvailability])
if (""$avail"" -ne 'Available' -or '__MODE__' -eq 'check') { Write-Output ""RESULT:$avail""; exit }
$r = Await ($V::RequestVerificationAsync('__MSG__')) ([Windows.Security.Credentials.UI.UserConsentVerificationResult])
Write-Output ""RESULT:$r""";

        static string Run(string mode, string message, int timeoutMs)
        {
            var s = Script.Replace("__MODE__", mode).Replace("__MSG__", (message ?? "").Replace("'", "''"));
            var enc = Convert.ToBase64String(Encoding.Unicode.GetBytes(s));
            try
            {
                var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + enc)
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                using (var p = Process.Start(psi))
                {
                    p.StandardError.ReadToEndAsync();
                    var o = p.StandardOutput.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return "Error"; }
                    var line = o.Result.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("RESULT:"));
                    return line == null ? "Error" : line.Substring(7).Trim();
                }
            }
            catch { return "Error"; }
        }

        static string availability;
        /// <summary>« Available » si Windows Hello est configuré (gardé en mémoire après la première question).</summary>
        public static string Availability() { if (availability == null) availability = Run("check", "", 30000); return availability; }
        public static bool Available { get { return availability == "Available"; } }
        public static Task<string> VerifyAsync(string message) { return Task.Run(() => Run("verify", message, 120000)); }
    }

    public static class Idle
    {
        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public int cbSize; public uint dwTime; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
        /// <summary>Temps depuis la dernière action au clavier ou à la souris.</summary>
        public static TimeSpan Since()
        {
            var i = new LASTINPUTINFO { cbSize = Marshal.SizeOf(typeof(LASTINPUTINFO)) };
            if (!GetLastInputInfo(ref i)) return TimeSpan.Zero;
            return TimeSpan.FromMilliseconds((uint)Environment.TickCount - i.dwTime);
        }
    }
}
