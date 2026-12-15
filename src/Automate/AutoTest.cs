using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace MyDashboard.AutomateApp
{
    /// <summary>Contrôles de la logique d'Automate. Rien n'est écouté ni envoyé : ni clic, ni touche.</summary>
    public static class AutoTest
    {
        public static void Run(string report)
        {
            var sb = new StringBuilder(); int ok = 0, total = 0;
            Action<string, bool> check = (name, pass) => { total++; if (pass) ok++; sb.AppendLine((pass ? "OK    " : "ÉCHEC ") + name); };
            try
            {
                // ---- données
                var d = Logic.Normalize(null);
                check("Données vides : profil « Partout », liste des jeux protégés, arrêt d'urgence", d.Profiles.Count == 1 && d.Profiles[0].Id == Logic.Everywhere && d.GuardExes.Count > 10 && d.Panic == "Ctrl+F12");
                var broken = new Data { Panic = "nimporte", Profiles = new List<Profile> { null, new Profile { Name = " ", Exes = null, Rules = new List<Rule> { null, new Rule { Ms = -5, Kind = "x", Mode = "y", Button = 9, Speed = 0, Loops = -3, Steps = null } } } } };
                Logic.Normalize(broken);
                var br = broken.Profiles[1].Rules[0];
                check("Données abîmées : remises d'aplomb sans planter", broken.Profiles.Count == 2 && broken.Profiles[0].Id == Logic.Everywhere && broken.Panic == "Ctrl+F12"
                    && br.Ms == 1 && br.Kind == "clic" && br.Mode == "bascule" && br.Button == 1 && br.Speed == 0.1 && br.Loops == 0 && br.Steps != null);
                var json = new JavaScriptSerializer();
                var again = Logic.Normalize(json.Deserialize<Data>(json.Serialize(Demo())));
                check("Enregistrement puis relecture : règles, points, touches et étapes gardés", again.Profiles.Count == 2 && again.Profiles[0].Rules.Count == 3
                    && again.Profiles[0].Rules[0].Points.Count == 2 && again.Profiles[0].Rules[1].Keys.SequenceEqual(new[] { 0x5A, 0xA0 }) && again.Profiles[1].Rules[0].Steps.Count == 4);
                check("Nom de programme nettoyé", Logic.CleanExe(" \"C:\\Jeux\\Rust\\RustClient.exe\" ") == "RustClient" && Logic.CleanExe("factorio") == "factorio" && Logic.CleanExe(null) == "");

                // ---- déclencheurs
                var t = Logic.ParseTrigger("Ctrl+Maj+F6");
                check("Déclencheur « Ctrl+Maj+F6 »", t != null && t.Mods == 3 && t.Vk == 0x75);
                check("Déclencheur souris", Logic.ParseTrigger("Souris gauche").Vk == 1 && Logic.ParseTrigger("Alt+Souris 5").Vk == 6 && Logic.ParseTrigger("Alt+Souris 5").Mods == 4);
                check("Déclencheur inconnu refusé", Logic.ParseTrigger("") == null && Logic.ParseTrigger("+") == null && Logic.ParseTrigger("Truc+A") == null && Logic.ParseTrigger("Bidule") == null);
                bool round = true;
                for (int vk = 1; vk < 256; vk++)
                {
                    string n = Logic.KeyName(vk);
                    if (n.Length == 0 || Logic.KeyCode(n) != vk) round = false;
                    var back = Logic.ParseTrigger(Logic.FormatTrigger(5, vk));
                    if (back == null || back.Vk != vk || back.Mods != 5) round = false;
                }
                check("Chaque touche : nom, puis retour au même code", round);
                check("Un déclencheur sans Ctrl marche aussi Ctrl enfoncé", Logic.Matches(Logic.ParseTrigger("F6"), 0x75, 1) && Logic.Matches(Logic.ParseTrigger("F6"), 0x75, 0));
                check("Un déclencheur avec Ctrl exige Ctrl", !Logic.Matches(Logic.ParseTrigger("Ctrl+F6"), 0x75, 2) && Logic.Matches(Logic.ParseTrigger("Ctrl+F6"), 0x75, 3) && !Logic.Matches(Logic.ParseTrigger("Ctrl+F6"), 0x76, 1));

                // ---- cadence
                check("Cadence : 10 par seconde = 100 ms, et retour", Logic.MsOf(10) == 100 && Logic.CpsOf(100) == 10 && Logic.CpsOf(Logic.MsOf(15)) > 14.9 && Logic.CpsOf(Logic.MsOf(15)) < 15.1);
                check("Cadence : bornes (0 par seconde, 5000 par seconde)", Logic.MsOf(0) == 1000 && Logic.MsOf(5000) == 1 && Logic.CpsOf(0) == 0);
                var rnd = new Random(7);
                var rr = new Rule { Ms = 80, MsMax = 140, PressMs = 10, PressMsMax = 30 };
                bool inRange = true, varied = false; double first = Logic.NextDelay(rr, rnd);
                for (int i = 0; i < 500; i++)
                {
                    double v = Logic.NextDelay(rr, rnd), p = Logic.NextPress(rr, rnd);
                    if (v < 80 || v > 140 || p < 10 || p > 30) inRange = false;
                    if (Math.Abs(v - first) > 1) varied = true;
                }
                check("Cadence irrégulière : toujours entre les deux valeurs, et variable", inRange && varied);
                check("Cadence régulière quand le maximum est plus petit", Logic.NextDelay(new Rule { Ms = 50, MsMax = 20 }, rnd) == 50 && Logic.NextDelay(new Rule { Ms = 50 }, rnd) == 50);
                bool jit = true;
                for (int i = 0; i < 300; i++) { var p = Logic.Jittered(new Pt { X = 100, Y = 200 }, 4, rnd); if (Math.Abs(p.X - 100) > 4 || Math.Abs(p.Y - 200) > 4) jit = false; }
                check("Écart au hasard : dans la limite, et nul à zéro", jit && Logic.Jittered(new Pt { X = 5, Y = 6 }, 0, rnd).X == 5);
                check("Nombres : virgule ou point acceptés, texte refusé", Num("12,5") == 12.5 && Num("12.5") == 12.5 && Num(" 1 000 ") == 1000 && double.IsNaN(Num("abc")) && double.IsNaN(Num("")));

                // ---- ce qui empêche une règle
                var hold = new Rule { Kind = "clic", Trigger = "Souris gauche", Mode = "maintien", Button = 1, Ms = Logic.MsOf(15) };
                check("« Clic gauche enfoncé = rafale de clics gauches » est valable", Logic.Problem(hold) == null);
                check("Même bouton en bascule : refusé (il se relancerait)", Logic.Problem(new Rule { Kind = "clic", Trigger = "Souris gauche", Mode = "bascule", Button = 1 }) != null
                    && Logic.Problem(new Rule { Kind = "clic", Trigger = "Souris gauche", Mode = "bascule", Button = 2 }) == null);
                check("Règle sans déclencheur, touches, étapes ou point : signalée", Logic.Problem(new Rule()) != null && Logic.Problem(new Rule { Kind = "touche", Trigger = "F6" }) != null
                    && Logic.Problem(new Rule { Kind = "macro", Trigger = "F6" }) != null && Logic.Problem(new Rule { Kind = "clic", Trigger = "F6", Where = "point" }) != null
                    && Logic.Problem(new Rule { Kind = "remap", Trigger = "F6" }) != null && Logic.Problem(new Rule { Kind = "remap", Trigger = "F6", To = 0x75 }) != null
                    && Logic.Problem(new Rule { Kind = "remap", Trigger = "Souris 4", To = 0x45 }) == null);

                // ---- textes
                check("Résumé d'un clic", Logic.What(hold) == "Clic gauche, 15 par seconde" && Logic.When(hold) == "tant que Souris gauche est enfoncé");
                check("Résumé d'une cadence irrégulière et lente", Logic.What(new Rule { Button = 2, Ms = 80, MsMax = 140 }) == "Clic droit, toutes les 80 à 140 ms"
                    && Logic.What(new Rule { Ms = 5000 }) == "Clic gauche, toutes les 5 s");
                check("Résumé de touches gardées enfoncées", Logic.What(new Rule { Kind = "touche", KeyMode = "maintenir", Keys = new List<int> { 0x5A, 0xA0 } }) == "Maintient Z + Maj");
                check("Résumé des limites", Logic.Limits(new Rule { Count = 500, MaxSec = 90, StartMs = 250 }) == "après 250 ms, arrêt après 500 fois, arrêt après 1 min 30 s");

                check("La règle en une phrase", Logic.Sentence(hold) == "Tant que tu gardes Souris gauche enfoncé : clic gauche, 15 par seconde."
                    && Logic.Sentence(new Rule()).StartsWith("Choisis d'abord")
                    && Logic.Sentence(new Rule { Kind = "remap", Trigger = "Souris 4", To = 0x45 }) == "Quand tu appuies sur Souris 4, c'est E qui est envoyé à la place."
                    && Logic.Sentence(new Rule { Kind = "touche", Trigger = "F7", KeyMode = "maintenir", Keys = new List<int> { 0x5A } }) == "Un appui sur F7 démarre, un autre arrête : maintient Z.");

                // ---- profils et jeux protégés
                var demo = Demo();
                check("« Partout » vaut dans n'importe quelle fenêtre", Logic.Active(demo, "notepad").Count == 3);
                check("Un profil de jeu s'ajoute quand le jeu est au premier plan, majuscules ou non", Logic.Active(demo, "FACTORIO").Count == 4 && Logic.Active(demo, "factorio2").Count == 3);
                demo.Profiles[0].Rules[0].On = false; demo.Profiles[1].On = false;
                check("Règle ou profil éteint : ignoré", Logic.Active(demo, "factorio").Count == 2);
                demo.Enabled = false;
                check("Automate désactivé : aucune règle", Logic.Active(demo, "factorio").Count == 0);
                var bad = Demo(); bad.Profiles[0].Rules[1].Keys.Clear();
                check("Une règle incomplète ne tourne pas", Logic.Active(bad, "x").Count == 2);
                check("Jeu protégé reconnu, majuscules ou non", Logic.Guarded(d, "RustClient") && Logic.Guarded(d, "rustclient") && Logic.Guarded(d, "cs2") && !Logic.Guarded(d, "factorio") && !Logic.Guarded(d, ""));
                d.Guard = false;
                check("Protection décochée : plus de jeu protégé", !Logic.Guarded(d, "RustClient"));

                // ---- enregistrement d'une macro
                var rec = new Recording();
                rec.Key(0x41, true, 1000); rec.Key(0x41, false, 1060); rec.Button(1, true, 300, 400, 1500); rec.Button(1, false, 301, 401, 1540); rec.Wheel(-2, 2000);
                check("Enregistrement : gestes et attentes dans l'ordre", string.Join(",", rec.Steps.Select(s => s.T)) == "touche+,attente,touche-,attente,clic+,attente,clic-,attente,molette"
                    && rec.Steps[1].Ms == 60 && rec.Steps[3].Ms == 440 && rec.Steps[4].X == 300);
                var tidy = Logic.Tidy(rec.Steps, true);
                check("Rangement : appui + relâchement = une frappe, un clic", string.Join(",", tidy.Select(s => s.T)) == "frappe,attente,clic,attente,molette" && tidy[0].Ms == 60 && tidy[2].X == 300 && tidy[2].Ms == 40);
                var mv = new Recording();
                mv.Move(10, 10, 0); mv.Move(11, 11, 5); mv.Move(50, 50, 10); mv.Move(60, 60, 40); mv.Move(61, 61, 80); mv.Button(1, true, 61, 61, 100);
                check("Déplacements : un point toutes les 20 ms au plus, et seulement si la souris bouge", mv.Steps.Count(s => s.T == "bouge") == 2);
                var noMv = Logic.Tidy(mv.Steps, false);
                check("Sans les déplacements : leurs attentes sont gardées", noMv.All(s => s.T != "bouge") && noMv.Where(s => s.T == "attente").Sum(s => s.Ms) == 100);
                var off = new Recording { Moves = false }; off.Move(10, 10, 0); off.Move(90, 90, 50);
                check("Déplacements décochés : rien n'est noté", off.Steps.Count == 0);
                var drop = new Recording();
                drop.Key(0x41, true, 0); drop.Key(0x41, false, 30); drop.Move(500, 500, 200); drop.Button(1, true, 500, 500, 300); drop.Button(1, false, 500, 500, 340);
                drop.DropLastClick();
                check("Arrêt par le bouton : le dernier clic et ce qui le précède de près sont retirés", string.Join(",", drop.Steps.Select(s => s.T)) == "touche+,attente,touche-");
                var held = Logic.Tidy(new List<Step> { new Step { T = "touche+", Vk = 0x41 }, new Step { T = "attente", Ms = 900 }, new Step { T = "touche-", Vk = 0x41 } }, true);
                check("Un appui long reste un appui puis un relâchement", held.Count == 3 && held[0].T == "touche+");
                var drag = Logic.Tidy(new List<Step> { new Step { T = "clic+", Vk = 1, X = 10, Y = 10 }, new Step { T = "attente", Ms = 100 }, new Step { T = "clic-", Vk = 1, X = 300, Y = 10 } }, true);
                check("Un glisser reste un appui puis un relâchement", drag.Count == 3 && drag[2].X == 300);

                // ---- macros
                var steps = new List<Step> { new Step { T = "attente", Ms = 1000 }, new Step { T = "frappe", Vk = 0x41, Ms = 50 }, new Step { T = "attente", Ms = 500 }, new Step { T = "texte", Txt = "gg" } };
                check("Durée d'une macro, et à vitesse double", Logic.MacroMs(steps, 1) == 1566 && Logic.MacroMs(steps, 2) == 816);
                check("Texte de chaque sorte d'étape", new[] { "attente", "touche+", "touche-", "frappe", "clic+", "clic-", "clic", "bouge", "molette", "texte", "pixel" }
                    .All(k => Logic.StepText(new Step { T = k, Vk = k.StartsWith("clic") ? 1 : 0x41, X = 5, Y = 6, Ms = 20, D = -1, Txt = "a" }).Length > 5));
                check("Résumé d'une macro", Logic.What(new Rule { Kind = "macro", Steps = steps, Loops = 0, Speed = 2 }) == "Macro de 4 étapes (816 ms), en boucle, vitesse ×2");
                var copy = Demo().Profiles[0].Rules[0].Copy(); copy.Points[0].X = 999;
                check("Copie d'une règle : indépendante de l'original", Demo().Profiles[0].Rules[0].Points[0].X == 640 && copy.Points.Count == 2);

                // ---- le moteur reste éteint sans règle
                check("Sans démarrage, rien n'est écouté et rien ne tourne", !Engine.Listening && Engine.RunningCount == 0 && !Engine.Start(hold, false));
            }
            catch (Exception ex) { total++; sb.AppendLine("ÉCHEC exception : " + ex); }
            sb.AppendLine(ok + "/" + total);
            File.WriteAllText(report, sb.ToString(), new UTF8Encoding(true));
        }

        static double Num(string s) { double v; return Logic.ParseNum(s, out v) ? v : double.NaN; }

        static Data Demo()
        {
            var d = Logic.Normalize(new Data());
            d.Profiles[0].Rules.Add(new Rule { Name = "Clic rapide", Trigger = "Souris gauche", Mode = "maintien", Where = "liste", Points = new List<Pt> { new Pt { X = 640, Y = 360 }, new Pt { X = 1280, Y = 720 } } });
            d.Profiles[0].Rules.Add(new Rule { Kind = "touche", Trigger = "Ctrl+Z", KeyMode = "maintenir", Keys = new List<int> { 0x5A, 0xA0 } });
            d.Profiles[0].Rules.Add(new Rule { Kind = "remap", Trigger = "Souris 4", To = 0x45 });
            var fac = new Profile { Name = "Factorio", Exes = new List<string> { "factorio" } };
            fac.Rules.Add(new Rule { Kind = "macro", Trigger = "F7", Mode = "une", Steps = new List<Step> { new Step { T = "frappe", Vk = 0x51, Ms = 40 }, new Step { T = "attente", Ms = 120 }, new Step { T = "clic", Vk = 1, X = 960, Y = 540 }, new Step { T = "texte", Txt = "gg" } } });
            d.Profiles.Add(fac);
            return d;
        }
    }
}
