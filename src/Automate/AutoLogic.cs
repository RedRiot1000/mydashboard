using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace MyDashboard.AutomateApp
{
    public class Pt { public int X; public int Y; }

    /// <summary>Une étape de macro. T : attente, touche+, touche-, frappe, clic+, clic-, clic, bouge, molette, texte, pixel.</summary>
    public class Step
    {
        public string T = "attente";
        public int Vk;          // touche ou bouton de souris (1, 2, 4, 5, 6)
        public int X = -1, Y = -1; // -1 = là où est la souris
        public int Ms;          // attente : durée ; frappe / clic : durée d'appui ; pixel : délai maximal
        public int D;           // molette : crans (positif = vers le haut)
        public string Txt;      // texte à taper
        public Step Copy() { return (Step)MemberwiseClone(); }
    }

    /// <summary>Une règle : un déclencheur et ce qu'il lance.</summary>
    public class Rule
    {
        public string Id = Guid.NewGuid().ToString("N").Substring(0, 8);
        public string Name = "";
        public bool On = true;
        public string Kind = "clic";        // clic, touche, macro, remap
        public string Trigger = "";         // « Ctrl+F6 », « Souris gauche »…
        public string Mode = "bascule";     // bascule, maintien, une
        public bool Block;                  // le déclencheur n'arrive pas au jeu

        // cadence (clic et touches)
        public double Ms = 100, MsMax;      // intervalle ; MsMax > Ms = au hasard entre les deux
        public double PressMs = 10, PressMsMax; // durée d'appui
        public int Count;                   // s'arrête après N répétitions (0 = sans limite)
        public int MaxSec;                  // s'arrête après N secondes (0 = sans limite)
        public int StartMs;                 // délai avant de commencer

        // clic
        public int Button = 1;              // 1 gauche, 2 droit, 4 milieu, 5 et 6 latéraux
        public string Click = "simple";     // simple, double, triple, maintenu
        public string Where = "souris";     // souris, point, liste
        public List<Pt> Points = new List<Pt>();
        public int Jitter;                  // écart au hasard autour du point, en pixels
        public bool Return = true;          // la souris revient où elle était

        // touches
        public List<int> Keys = new List<int>();
        public string KeyMode = "repeter";  // repeter (toutes ensemble), suite (l'une après l'autre), maintenir

        // macro
        public List<Step> Steps = new List<Step>();
        public double Speed = 1;
        public int Loops = 1;               // 0 = en boucle

        // remap
        public int To;

        public Rule Copy()
        {
            var r = (Rule)MemberwiseClone();
            r.Points = Points.Select(p => new Pt { X = p.X, Y = p.Y }).ToList();
            r.Keys = Keys.ToList();
            r.Steps = Steps.Select(s => s.Copy()).ToList();
            return r;
        }
    }

    public class Profile
    {
        public string Id = Guid.NewGuid().ToString("N").Substring(0, 8);
        public string Name = "";
        public bool On = true;
        public List<string> Exes = new List<string>(); // vide = partout
        public List<Rule> Rules = new List<Rule>();
    }

    public class Data
    {
        public bool Enabled = true;
        public string Panic = "Ctrl+F12";
        public bool StopOnSwitch = true;
        public int MaxMinutes = 30;
        public bool Indicator = true;
        public bool Guard = true;
        public List<string> GuardExes;
        public List<Profile> Profiles = new List<Profile>();
    }

    public class Trig { public int Mods; public int Vk; }

    public static class Logic
    {
        public const string Everywhere = "tous";
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        /// <summary>Jeux en ligne dont l'anti-triche peut bannir pour des clics ou touches envoyés par un programme.</summary>
        public static readonly string[] DefaultGuard =
        {
            "RustClient", "cs2", "csgo", "VALORANT-Win64-Shipping", "FortniteClient-Win64-Shipping", "r5apex", "r5apex_dx12",
            "EscapeFromTarkov", "TslGame", "RainbowSix", "RainbowSix_Vulkan", "Overwatch", "cod", "ModernWarfare", "destiny2",
            "DayZ_x64", "GTA5", "GTA5_Enhanced", "PUBG", "bf2042", "bf6", "EADesktop_Battlefield", "Marvel-Win64-Shipping",
            "LeagueClient", "League of Legends", "dota2", "RocketLeague", "DeadByDaylight-Win64-Shipping", "ArcRaiders", "PioneerGame",
            "TheFinals", "Discovery", "HuntGame", "SquadGame", "arma3_x64", "ArmaReforger", "RobloxPlayerBeta", "FiveM", "FiveM_GTAProcess",
        };

        // ------------------------------------------------------------------ données

        public static Data Normalize(Data d)
        {
            if (d == null) d = new Data();
            if (d.Profiles == null) d.Profiles = new List<Profile>();
            d.Profiles.RemoveAll(p => p == null);
            if (!d.Profiles.Any(p => p.Id == Everywhere)) d.Profiles.Insert(0, new Profile { Id = Everywhere, Name = "Partout" });
            if (d.GuardExes == null) d.GuardExes = DefaultGuard.ToList();
            if (ParseTrigger(d.Panic) == null) d.Panic = "Ctrl+F12";
            if (d.MaxMinutes < 0) d.MaxMinutes = 0;
            foreach (var p in d.Profiles)
            {
                if (p.Exes == null) p.Exes = new List<string>();
                if (p.Rules == null) p.Rules = new List<Rule>();
                p.Rules.RemoveAll(r => r == null);
                if (string.IsNullOrWhiteSpace(p.Name)) p.Name = p.Id == Everywhere ? "Partout" : "Profil";
                p.Exes = p.Exes.Select(CleanExe).Where(e => e.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                foreach (var r in p.Rules) Clamp(r);
            }
            d.GuardExes = d.GuardExes.Select(CleanExe).Where(e => e.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return d;
        }

        public static string CleanExe(string s)
        {
            s = (s ?? "").Trim().Trim('"');
            try { s = Path.GetFileName(s); } catch { }
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
            return s.Trim();
        }

        public static void Clamp(Rule r)
        {
            if (r.Points == null) r.Points = new List<Pt>();
            if (r.Keys == null) r.Keys = new List<int>();
            if (r.Steps == null) r.Steps = new List<Step>();
            r.Steps.RemoveAll(s => s == null || s.T == null);
            if (double.IsNaN(r.Ms) || r.Ms < 1) r.Ms = 1;
            if (r.Ms > 3600000) r.Ms = 3600000;
            if (double.IsNaN(r.MsMax) || r.MsMax < 0) r.MsMax = 0;
            if (r.MsMax > 3600000) r.MsMax = 3600000;
            if (double.IsNaN(r.PressMs) || r.PressMs < 0) r.PressMs = 0;
            if (r.PressMs > 60000) r.PressMs = 60000;
            if (double.IsNaN(r.PressMsMax) || r.PressMsMax < 0) r.PressMsMax = 0;
            if (r.PressMsMax > 60000) r.PressMsMax = 60000;
            if (r.Count < 0) r.Count = 0;
            if (r.MaxSec < 0) r.MaxSec = 0;
            if (r.StartMs < 0) r.StartMs = 0;
            if (r.Jitter < 0) r.Jitter = 0;
            if (r.Loops < 0) r.Loops = 0;
            if (double.IsNaN(r.Speed) || r.Speed < 0.1) r.Speed = 0.1;
            if (r.Speed > 20) r.Speed = 20;
            if (!IsMouse(r.Button)) r.Button = 1;
            if (Array.IndexOf(new[] { "clic", "touche", "macro", "remap" }, r.Kind) < 0) r.Kind = "clic";
            if (Array.IndexOf(new[] { "bascule", "maintien", "une" }, r.Mode) < 0) r.Mode = "bascule";
            if (Array.IndexOf(new[] { "simple", "double", "triple", "maintenu" }, r.Click) < 0) r.Click = "simple";
            if (Array.IndexOf(new[] { "souris", "point", "liste" }, r.Where) < 0) r.Where = "souris";
            if (Array.IndexOf(new[] { "repeter", "suite", "maintenir" }, r.KeyMode) < 0) r.KeyMode = "repeter";
            if (r.Steps.Count > 5000) r.Steps = r.Steps.Take(5000).ToList();
        }

        /// <summary>Les règles qui valent quand ce programme est au premier plan.</summary>
        public static List<Rule> Active(Data d, string exe)
        {
            var res = new List<Rule>();
            if (d == null || !d.Enabled) return res;
            foreach (var p in d.Profiles)
            {
                if (!p.On) continue;
                bool all = p.Id == Everywhere || p.Exes.Count == 0;
                if (!all && !p.Exes.Contains(exe ?? "", StringComparer.OrdinalIgnoreCase)) continue;
                res.AddRange(p.Rules.Where(r => r.On && Problem(r) == null));
            }
            return res;
        }

        public static bool Guarded(Data d, string exe)
        {
            return d != null && d.Guard && !string.IsNullOrEmpty(exe) && d.GuardExes.Contains(exe, StringComparer.OrdinalIgnoreCase);
        }

        // ------------------------------------------------------------------ touches et déclencheurs

        static readonly Dictionary<int, string> Names = BuildNames();
        static Dictionary<int, string> BuildNames()
        {
            var n = new Dictionary<int, string>
            {
                { 1, "Souris gauche" }, { 2, "Souris droite" }, { 4, "Souris milieu" }, { 5, "Souris 4" }, { 6, "Souris 5" },
                { 0x20, "Espace" }, { 0x0D, "Entrée" }, { 0x1B, "Échap" }, { 0x09, "Tab" }, { 0x08, "Retour arrière" },
                { 0x2E, "Suppr" }, { 0x2D, "Inser" }, { 0x24, "Début" }, { 0x23, "Fin" }, { 0x21, "Page haut" }, { 0x22, "Page bas" },
                { 0x25, "Gauche" }, { 0x26, "Haut" }, { 0x27, "Droite" }, { 0x28, "Bas" },
                { 0xA0, "Maj" }, { 0xA1, "Maj droite" }, { 0xA2, "Ctrl" }, { 0xA3, "Ctrl droite" }, { 0xA4, "Alt" }, { 0xA5, "Alt Gr" },
                { 0x14, "Verr Maj" }, { 0x13, "Pause" }, { 0x2C, "Impr écran" }, { 0x90, "Verr Num" }, { 0x91, "Arrêt défil" },
                { 0x6A, "Pavé fois" }, { 0x6B, "Pavé plus" }, { 0x6D, "Pavé moins" }, { 0x6E, "Pavé point" }, { 0x6F, "Pavé divisé" },
                { 0x5B, "Windows" }, { 0x5D, "Menu" },
            };
            for (int i = 0; i < 26; i++) n[0x41 + i] = ((char)('A' + i)).ToString();
            for (int i = 0; i < 10; i++) { n[0x30 + i] = i.ToString(); n[0x60 + i] = "Pavé " + i; }
            for (int i = 1; i <= 24; i++) n[0x6F + i] = "F" + i;
            return n;
        }

        public static bool IsMouse(int vk) { return vk == 1 || vk == 2 || vk == 4 || vk == 5 || vk == 6; }
        public static bool IsModifier(int vk) { return vk >= 0xA0 && vk <= 0xA5 || vk == 0x10 || vk == 0x11 || vk == 0x12; }

        public static string KeyName(int vk)
        {
            string s;
            return Names.TryGetValue(vk, out s) ? s : vk > 0 && vk < 256 ? "Code " + vk : "";
        }

        public static int KeyCode(string name)
        {
            name = (name ?? "").Trim();
            foreach (var kv in Names) if (kv.Value.Equals(name, StringComparison.OrdinalIgnoreCase)) return kv.Key;
            int v;
            if (name.StartsWith("Code ", StringComparison.OrdinalIgnoreCase) && int.TryParse(name.Substring(5), out v) && v > 0 && v < 256) return v;
            return 0;
        }

        /// <summary>« Ctrl+Maj+F6 » → modificateurs et touche. Rend null si ce n'est pas un déclencheur.</summary>
        public static Trig ParseTrigger(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var parts = s.Split('+').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            if (parts.Count == 0) return null;
            var t = new Trig();
            for (int i = 0; i < parts.Count - 1; i++)
            {
                var m = parts[i].ToLowerInvariant();
                if (m == "ctrl") t.Mods |= 1; else if (m == "maj") t.Mods |= 2; else if (m == "alt") t.Mods |= 4; else return null;
            }
            t.Vk = KeyCode(parts[parts.Count - 1]);
            return t.Vk == 0 ? null : t;
        }

        public static string FormatTrigger(int mods, int vk)
        {
            if (vk == 0) return "";
            return ((mods & 1) != 0 ? "Ctrl+" : "") + ((mods & 2) != 0 ? "Maj+" : "") + ((mods & 4) != 0 ? "Alt+" : "") + KeyName(vk);
        }

        /// <summary>Vrai si l'appui (touche + modificateurs enfoncés) lance ce déclencheur. Un déclencheur sans modificateur accepte qu'il y en ait.</summary>
        public static bool Matches(Trig t, int vk, int modsDown)
        {
            if (t == null || t.Vk != vk) return false;
            return t.Mods == 0 || (modsDown & t.Mods) == t.Mods;
        }

        // ------------------------------------------------------------------ cadence

        public static double CpsOf(double ms) { return ms <= 0 ? 0 : Math.Round(1000.0 / ms, 2); }
        public static double MsOf(double cps) { return cps <= 0 ? 1000 : Math.Max(1, Math.Round(1000.0 / cps, 2)); }

        public static double Between(double a, double b, Random rnd)
        {
            if (b <= a) return a;
            return a + rnd.NextDouble() * (b - a);
        }

        public static double NextDelay(Rule r, Random rnd) { return Math.Max(1, Between(r.Ms, r.MsMax, rnd)); }
        public static double NextPress(Rule r, Random rnd) { return Math.Max(0, Between(r.PressMs, r.PressMsMax, rnd)); }

        public static Pt Jittered(Pt p, int jitter, Random rnd)
        {
            if (jitter <= 0) return p;
            return new Pt { X = p.X + rnd.Next(-jitter, jitter + 1), Y = p.Y + rnd.Next(-jitter, jitter + 1) };
        }

        // ------------------------------------------------------------------ textes

        public static string Num(double v) { return v.ToString(v == Math.Floor(v) ? "0" : "0.##", Fr); }

        public static bool ParseNum(string s, out double v)
        {
            s = (s ?? "").Trim().Replace(" ", "").Replace(',', '.');
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v);
        }

        public static string Duration(double ms)
        {
            if (ms < 1000) return Num(Math.Round(ms)) + " ms";
            if (ms < 60000) return Num(Math.Round(ms / 1000, 1)) + " s";
            return (int)(ms / 60000) + " min " + (int)(ms % 60000 / 1000) + " s";
        }

        static string Rate(Rule r)
        {
            if (r.MsMax > r.Ms) return "toutes les " + Num(r.Ms) + " à " + Num(r.MsMax) + " ms";
            double cps = CpsOf(r.Ms);
            return cps >= 1 ? Num(cps) + " par seconde" : "toutes les " + Duration(r.Ms);
        }

        static string ButtonWord(int b) { return b == 1 ? "gauche" : b == 2 ? "droit" : b == 4 ? "milieu" : b == 5 ? "latéral 4" : "latéral 5"; }

        public static string What(Rule r)
        {
            switch (r.Kind)
            {
                case "touche":
                    var keys = r.Keys.Count == 0 ? "aucune touche" : string.Join(r.KeyMode == "suite" ? " puis " : " + ", r.Keys.Select(KeyName));
                    if (r.KeyMode == "maintenir") return "Maintient " + keys;
                    return "Touche " + keys + ", " + Rate(r);
                case "macro":
                    return "Macro de " + r.Steps.Count + " étape" + (r.Steps.Count > 1 ? "s" : "") + " (" + Duration(MacroMs(r.Steps, r.Speed)) + ")"
                        + (r.Loops == 0 ? ", en boucle" : r.Loops > 1 ? ", " + r.Loops + " fois" : "") + (Math.Abs(r.Speed - 1) > 0.001 ? ", vitesse ×" + Num(r.Speed) : "");
                case "remap":
                    return "Devient " + (r.To == 0 ? "…" : KeyName(r.To));
                default:
                    string c = r.Click == "maintenu" ? "Clic " + ButtonWord(r.Button) + " maintenu"
                        : (r.Click == "double" ? "Double clic " : r.Click == "triple" ? "Triple clic " : "Clic ") + ButtonWord(r.Button) + ", " + Rate(r);
                    if (r.Where == "point" && r.Points.Count > 0) c += ", en " + r.Points[0].X + " × " + r.Points[0].Y;
                    else if (r.Where == "liste") c += ", sur " + r.Points.Count + " point" + (r.Points.Count > 1 ? "s" : "");
                    return c;
            }
        }

        public static string When(Rule r)
        {
            if (string.IsNullOrEmpty(r.Trigger)) return "pas de déclencheur";
            if (r.Kind == "remap") return "quand tu appuies sur " + r.Trigger;
            if (r.Mode == "maintien") return "tant que " + r.Trigger + " est enfoncé";
            if (r.Mode == "une") return "une fois à chaque " + r.Trigger;
            return r.Trigger + " démarre et arrête";
        }

        /// <summary>La règle en une phrase, telle qu'on la dirait à quelqu'un.</summary>
        public static string Sentence(Rule r)
        {
            if (ParseTrigger(r.Trigger) == null) return "Choisis d'abord la touche ou le bouton qui lance la règle.";
            if (r.Kind == "remap") return r.To == 0 ? "Choisis par quoi remplacer " + r.Trigger + "." : "Quand tu appuies sur " + r.Trigger + ", c'est " + KeyName(r.To) + " qui est envoyé à la place.";
            string what = What(r);
            what = char.ToLower(what[0]) + what.Substring(1);
            string s = r.Mode == "maintien" ? "Tant que tu gardes " + r.Trigger + " enfoncé : " + what + "."
                : r.Mode == "une" ? "À chaque appui sur " + r.Trigger + " : " + what + ", une seule série."
                : "Un appui sur " + r.Trigger + " démarre, un autre arrête : " + what + ".";
            string lim = Limits(r);
            return lim.Length > 0 ? s + " (" + lim + ")" : s;
        }

        public static string Limits(Rule r)
        {
            var l = new List<string>();
            if (r.Kind == "remap") return "";
            if (r.StartMs > 0) l.Add("après " + Duration(r.StartMs));
            if (r.Count > 0 && r.Kind != "macro") l.Add("arrêt après " + r.Count + " fois");
            if (r.MaxSec > 0) l.Add("arrêt après " + Duration(r.MaxSec * 1000.0));
            return string.Join(", ", l);
        }

        /// <summary>Ce qui empêche la règle de tourner, ou null.</summary>
        public static string Problem(Rule r)
        {
            var t = ParseTrigger(r.Trigger);
            if (t == null) return "Choisis un déclencheur.";
            if (r.Kind == "touche" && r.Keys.Count == 0) return "Choisis au moins une touche à envoyer.";
            if (r.Kind == "macro" && r.Steps.Count == 0) return "La macro est vide : enregistre-la ou ajoute des étapes.";
            if (r.Kind == "remap" && r.To == 0) return "Choisis la touche ou le bouton de remplacement.";
            if (r.Kind == "remap" && r.To == t.Vk) return "Le remplacement est la même touche.";
            if (r.Kind == "clic" && r.Where != "souris" && r.Points.Count == 0) return "Ajoute au moins un point où cliquer.";
            if (r.Kind == "clic" && r.Mode != "maintien" && !r.Block && t.Mods == 0 && t.Vk == r.Button && r.Click != "maintenu")
                return "Ce bouton de souris lance et envoie le même clic : choisis « tant que j'appuie », ou un autre déclencheur.";
            return null;
        }

        // ------------------------------------------------------------------ macros

        public static double MacroMs(List<Step> steps, double speed)
        {
            double t = 0;
            foreach (var s in steps)
            {
                if (s.T == "attente") t += s.Ms / Math.Max(0.1, speed);
                else if (s.T == "frappe" || s.T == "clic") t += s.Ms;
                else if (s.T == "texte") t += (s.Txt ?? "").Length * 8;
            }
            return t;
        }

        public static string StepText(Step s)
        {
            string at = s.X >= 0 ? " en " + s.X + " × " + s.Y : "";
            switch (s.T)
            {
                case "attente": return "Attendre " + Duration(s.Ms);
                case "touche+": return "Enfoncer " + KeyName(s.Vk);
                case "touche-": return "Relâcher " + KeyName(s.Vk);
                case "frappe": return "Appuyer sur " + KeyName(s.Vk) + (s.Ms > 0 ? " (" + s.Ms + " ms)" : "");
                case "clic+": return "Enfoncer le bouton " + ButtonWord(s.Vk) + at;
                case "clic-": return "Relâcher le bouton " + ButtonWord(s.Vk) + at;
                case "clic": return "Clic " + ButtonWord(s.Vk) + at;
                case "bouge": return "Déplacer la souris" + at;
                case "molette": return "Molette " + Math.Abs(s.D) + " cran" + (Math.Abs(s.D) > 1 ? "s" : "") + (s.D >= 0 ? " vers le haut" : " vers le bas");
                case "texte": return "Taper « " + (s.Txt ?? "") + " »";
                case "pixel": return "Attendre que le point " + s.X + " × " + s.Y + " change" + (s.Ms > 0 ? " (" + Duration(s.Ms) + " au plus)" : "");
            }
            return s.T;
        }

        /// <summary>Simplifie un enregistrement : appui + relâchement immédiat = une frappe ou un clic, déplacements qui se suivent fusionnés.</summary>
        public static List<Step> Tidy(List<Step> steps, bool keepMoves)
        {
            var a = steps.Select(s => s.Copy()).ToList();
            if (!keepMoves)
            {
                // sans les déplacements : leurs attentes s'ajoutent à la suivante
                var b = new List<Step>();
                foreach (var s in a)
                {
                    if (s.T == "bouge") continue;
                    if (s.T == "attente" && b.Count > 0 && b[b.Count - 1].T == "attente") { b[b.Count - 1].Ms += s.Ms; continue; }
                    b.Add(s);
                }
                a = b;
            }
            var res = new List<Step>();
            for (int i = 0; i < a.Count; i++)
            {
                var s = a[i];
                bool down = s.T == "touche+" || s.T == "clic+";
                if (down && i + 2 < a.Count + 0 && a[i + 1].T == "attente" && a[i + 1].Ms <= 400
                    && a[i + 2].T == (s.T == "touche+" ? "touche-" : "clic-") && a[i + 2].Vk == s.Vk
                    && (s.T == "touche+" || Math.Abs(a[i + 2].X - s.X) <= 4 && Math.Abs(a[i + 2].Y - s.Y) <= 4))
                {
                    res.Add(new Step { T = s.T == "touche+" ? "frappe" : "clic", Vk = s.Vk, X = s.X, Y = s.Y, Ms = a[i + 1].Ms });
                    i += 2; continue;
                }
                if (down && i + 1 < a.Count && a[i + 1].T == (s.T == "touche+" ? "touche-" : "clic-") && a[i + 1].Vk == s.Vk)
                {
                    res.Add(new Step { T = s.T == "touche+" ? "frappe" : "clic", Vk = s.Vk, X = s.X, Y = s.Y, Ms = 0 });
                    i += 1; continue;
                }
                res.Add(s);
            }
            res.RemoveAll(s => s.T == "attente" && s.Ms <= 0);
            return res;
        }
    }

    /// <summary>Transforme ce que l'écoute voit en étapes, avec les attentes entre deux gestes.</summary>
    public class Recording
    {
        public readonly List<Step> Steps = new List<Step>();
        long last = -1; int lastX = int.MinValue, lastY = int.MinValue; long lastMove = -1;
        public bool Moves = true;

        void Wait(long tick)
        {
            if (last >= 0 && tick > last) Steps.Add(new Step { T = "attente", Ms = (int)Math.Min(600000, tick - last) });
            last = tick;
        }

        public void Key(int vk, bool down, long tick) { Wait(tick); Steps.Add(new Step { T = down ? "touche+" : "touche-", Vk = vk }); }
        public void Button(int vk, bool down, int x, int y, long tick) { Wait(tick); Steps.Add(new Step { T = down ? "clic+" : "clic-", Vk = vk, X = x, Y = y }); lastX = x; lastY = y; }
        public void Wheel(int notches, long tick) { if (notches == 0) return; Wait(tick); Steps.Add(new Step { T = "molette", D = notches }); }

        public void Move(int x, int y, long tick)
        {
            if (!Moves) return;
            // un point tous les 20 ms au plus, et seulement si la souris a vraiment bougé
            if (lastMove >= 0 && tick - lastMove < 20) return;
            if (Math.Abs(x - lastX) < 3 && Math.Abs(y - lastY) < 3) return;
            Wait(tick); Steps.Add(new Step { T = "bouge", X = x, Y = y });
            lastMove = tick; lastX = x; lastY = y;
        }

        /// <summary>Retire le dernier clic (celui sur « Arrêter ») et ce qui le suit.</summary>
        public void DropLastClick()
        {
            int i = Steps.FindLastIndex(s => s.T == "clic+");
            if (i < 0) return;
            Steps.RemoveRange(i, Steps.Count - i);
            while (Steps.Count > 0 && (Steps[Steps.Count - 1].T == "attente" || Steps[Steps.Count - 1].T == "bouge")) Steps.RemoveAt(Steps.Count - 1);
        }
    }
}
