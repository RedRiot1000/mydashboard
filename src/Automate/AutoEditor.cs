using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyDashboard.AutomateApp
{
    /// <summary>
    /// Réglages d'une règle. En haut, la règle dite en une phrase et les deux ou trois choix qui comptent ;
    /// tout le reste (cadence irrégulière, durée d'appui, points, arrêt automatique…) est replié sous « Réglages avancés ».
    /// </summary>
    public partial class AutomatePage
    {
        bool recording; bool recMoves; bool advanced; bool showSteps;
        TextBlock sentenceText, problemText;
        DispatcherTimer live;

        void CloseEditor(bool save)
        {
            if (recording) { Engine.StopRecording(false); recording = false; }
            if (save)
            {
                Logic.Clamp(edit);
                var prof = Current;
                int i = prof.Rules.FindIndex(r => r.Id == edit.Id);
                if (i >= 0) prof.Rules[i] = edit; else prof.Rules.Add(edit);
                Commit();
            }
            edit = null; showSteps = false; Render();
        }

        void LiveTexts()
        {
            if (edit == null || sentenceText == null) return;
            sentenceText.Text = Logic.Sentence(edit);
            string pb = Logic.Problem(edit);
            problemText.Text = pb ?? "";
            problemText.Visibility = pb == null || Logic.ParseTrigger(edit.Trigger) == null ? Visibility.Collapsed : Visibility.Visible;
        }

        void RenderEditor()
        {
            var r = edit;
            var back = Ui.Button("Link", "← Retour sans enregistrer", () => CloseEditor(false));
            back.HorizontalAlignment = HorizontalAlignment.Left; back.Margin = new Thickness(0, 0, 0, 8);
            content.Children.Add(back);
            headRight.Children.Add(Ui.Button("Primary", Ui.IconLabel("", "Enregistrer"), () => CloseEditor(true)));

            // ---------------- la règle en une phrase
            var top = new StackPanel();
            top.Children.Add(Ui.Text("CETTE RÈGLE", 10.5, FontWeights.SemiBold, "FaintText", new Thickness(0, 0, 0, 4)));
            sentenceText = Ui.Text("", 16, FontWeights.SemiBold, "Text", new Thickness(0));
            sentenceText.TextWrapping = TextWrapping.Wrap; top.Children.Add(sentenceText);
            problemText = Ui.Text("", 12.5, FontWeights.SemiBold, null, new Thickness(0, 6, 0, 0));
            problemText.Foreground = new SolidColorBrush(Amber); problemText.TextWrapping = TextWrapping.Wrap; top.Children.Add(problemText);
            content.Children.Add(CardOf(top));
            LiveTexts();
            if (live == null && !still)
            {
                // la phrase suit ce qu'on tape, sans reconstruire la page
                live = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                live.Tick += (s, e) => LiveTexts();
                live.Start();
            }

            // ---------------- l'essentiel
            var main = new StackPanel();
            if (r.Kind == "remap")
            {
                Row(main, "Cette touche", KeyPick(r.Trigger, true, (m, vk) => r.Trigger = Logic.FormatTrigger(m, vk)), "Clique, puis appuie sur la touche ou le bouton de souris à remplacer.");
                Row(main, "Devient", KeyPick(r.To == 0 ? "" : Logic.KeyName(r.To), false, (m, vk) => r.To = vk), "Tant que la première est enfoncée, celle-ci l'est à sa place.");
            }
            else
            {
                Row(main, "1.  Je lance avec", KeyPick(r.Trigger, true, (m, vk) => r.Trigger = Logic.FormatTrigger(m, vk)),
                    "Clique sur le bouton, puis appuie sur une touche ou un bouton de souris.");
                Row(main, "2.  Ça marche", Choice(new[] { "maintien", "bascule", "une" }, new[] { "Tant que j'appuie", "Marche / arrêt", "Une fois par appui" }, r.Mode, m => { r.Mode = m; Render(); }),
                    r.Mode == "maintien" ? "Ça tourne tant que tu gardes la touche ou le bouton enfoncé, et ça s'arrête quand tu lâches."
                    : r.Mode == "une" ? "Chaque appui lance une seule fois." : "Un appui démarre, un deuxième appui arrête.");
                if (r.Kind == "clic") ClickMain(main, r);
                else if (r.Kind == "touche") KeysMain(main, r);
                else MacroMain(main, r);
            }
            content.Children.Add(CardOf(main));

            // ---------------- le reste, replié
            var adv = Ui.Button("Link", (advanced ? "▾  Masquer les réglages avancés" : "▸  Réglages avancés") + (advanced ? "" : "  (nom, " + AdvancedHint(r) + ")"), () => { advanced = !advanced; Render(); });
            adv.HorizontalAlignment = HorizontalAlignment.Left; adv.Margin = new Thickness(2, 0, 0, 12);
            content.Children.Add(adv);
            if (advanced)
            {
                var more = new StackPanel();
                Row(more, "Nom", Field(r.Name, 300, t => r.Name = t), "Facultatif : sans nom, la règle s'appelle par ce qu'elle fait.");
                Row(more, "Sorte de règle", Choice(new[] { "clic", "touche", "macro", "remap" }, new[] { "Clics", "Touches", "Macro", "Remplacer une touche" }, r.Kind, k => { r.Kind = k; Render(); }));
                if (r.Kind == "clic") ClickMore(more, r);
                else if (r.Kind == "touche") KeysMore(more, r);
                else if (r.Kind == "macro") MacroMore(more, r);
                if (r.Kind != "remap")
                {
                    Row(more, "Le jeu voit ma touche", Ui.Toggle("Cacher au jeu la touche qui lance la règle", r.Block, on => r.Block = on),
                        "À laisser décoché pour « clic gauche enfoncé = rafale de clics gauches ».");
                    Row(more, "Délai avant de commencer", Line(NumField(r.StartMs, v => r.StartMs = (int)Math.Max(0, v)), Small("ms")));
                    if (r.Kind != "macro")
                        Row(more, "S'arrêter après", Line(NumField(r.Count, v => r.Count = (int)Math.Max(0, v)), Small(r.Kind == "clic" ? "clics (0 = sans limite)" : "appuis (0 = sans limite)")));
                    Row(more, "Durée maximale", Line(NumField(r.MaxSec, v => r.MaxSec = (int)Math.Max(0, v)), Small("secondes (0 = sans limite)")));
                }
                content.Children.Add(CardOf(more));
            }

            var foot = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            var save2 = Ui.Button("Primary", "Enregistrer", () => CloseEditor(true)); save2.Margin = new Thickness(0, 0, 8, 0);
            foot.Children.Add(save2);
            var cancel = Ui.Button("Ghost", "Annuler", () => CloseEditor(false)); cancel.Margin = new Thickness(0, 0, 8, 0);
            foot.Children.Add(cancel);
            if (r.Kind != "remap")
            {
                Button tryB = null;
                tryB = Ui.Button("Ghost", Ui.IconLabel("", "Essayer dans 3 s"), () =>
                {
                    if (Engine.IsRunning(r.Id)) { Engine.Stop(r.Id); return; }
                    if (Logic.Problem(r) != null) return;
                    Engine.Start(r, r.Mode == "une", 3000);
                });
                tryB.IsEnabled = !still; tryB.Margin = new Thickness(0, 0, 8, 0);
                tryB.ToolTip = "Lance la règle sans sa touche, dans 3 secondes : le temps d'aller dans une autre fenêtre. " + data.Panic + " l'arrête.";
                foot.Children.Add(tryB);
            }
            if (!editNew)
                foot.Children.Add(Ui.Button("Ghost", "Dupliquer", () =>
                {
                    var c = r.Copy(); c.Id = new Rule().Id; c.Name = (string.IsNullOrWhiteSpace(r.Name) ? Logic.What(r) : r.Name) + " (copie)";
                    Current.Rules.Add(c); Commit(); edit = c.Copy(); editNew = false; Render();
                }));
            content.Children.Add(foot);
        }

        static string AdvancedHint(Rule r)
        {
            return r.Kind == "clic" ? "double clic, vitesse irrégulière, cliquer sur un point précis, arrêt après N clics…"
                : r.Kind == "touche" ? "vitesse irrégulière, durée d'appui, arrêt après N appuis…"
                : r.Kind == "macro" ? "vitesse, étapes une par une, durée maximale…" : "sorte de règle";
        }

        // ================================================================== vitesse

        /// <summary>La vitesse en clair : quatre choix tout faits et une case pour le chiffre exact.</summary>
        void SpeedRow(Panel into, Rule r, string label, string unit)
        {
            TextBox cps = null;
            cps = NumField(Logic.CpsOf(r.Ms), v => r.Ms = Logic.MsOf(v), 66);
            var wp = new WrapPanel();
            foreach (var kv in new[] { new KeyValuePair<string, int>("Lent", 5), new KeyValuePair<string, int>("Normal", 10), new KeyValuePair<string, int>("Rapide", 20), new KeyValuePair<string, int>("Très rapide", 50) })
            {
                int n = kv.Value;
                var b = Ui.Button("Ghost", kv.Key + "  " + n + "/s", () => cps.Text = n.ToString());
                b.Margin = new Thickness(0, 0, 6, 4); wp.Children.Add(b);
            }
            var exact = Line(Small("ou exactement"), cps, Small(unit + " par seconde"));
            exact.Margin = new Thickness(6, 0, 0, 4); wp.Children.Add(exact);
            Row(into, label, wp);
        }

        void SpeedMore(Panel into, Rule r)
        {
            Row(into, "Vitesse irrégulière", Line(Small("un toutes les"), NumField(r.Ms, v => r.Ms = Math.Max(1, v)), Small("à"), NumField(r.MsMax, v => r.MsMax = Math.Max(0, v)), Small("ms, au hasard (0 = régulière)")),
                "Pour ne pas cliquer comme une horloge. La première case est la vitesse normale, en millisecondes entre deux.");
            Row(into, "Durée de chaque appui", Line(NumField(r.PressMs, v => r.PressMs = Math.Max(0, v)), Small("ms, au hasard jusqu'à"), NumField(r.PressMsMax, v => r.PressMsMax = Math.Max(0, v)), Small("ms (0 = fixe)")),
                "Si un jeu ignore tes clics ou tes touches, monte à 20 ou 40 ms.");
        }

        // ================================================================== clics

        void ClickMain(Panel into, Rule r)
        {
            Row(into, "3.  Ça clique avec", Choice(new[] { "1", "2", "4" }, new[] { "Clic gauche", "Clic droit", "Clic milieu" }, r.Button > 4 ? "" : r.Button.ToString(), b => r.Button = int.Parse(b)));
            if (r.Click == "maintenu") Row(into, "4.  Comment", Small("Le bouton reste enfoncé jusqu'à l'arrêt. (Pour des clics répétés : réglages avancés, « Type de clic ».)"));
            else SpeedRow(into, r, "4.  À quelle vitesse", "clics");
        }

        void ClickMore(Panel into, Rule r)
        {
            Row(into, "Bouton", Choice(new[] { "1", "2", "4", "5", "6" }, new[] { "Gauche", "Droit", "Milieu", "Latéral 4", "Latéral 5" }, r.Button.ToString(), b => r.Button = int.Parse(b)));
            Row(into, "Type de clic", Choice(new[] { "simple", "double", "triple", "maintenu" }, new[] { "Simple", "Double", "Triple", "Bouton gardé enfoncé" }, r.Click, c => { r.Click = c; Render(); }));
            if (r.Click != "maintenu") SpeedMore(into, r);
            Row(into, "Où cliquer", Choice(new[] { "souris", "point", "liste" }, new[] { "Là où est la souris", "Sur un point fixe", "Sur plusieurs points, à la suite" }, r.Where, w => { r.Where = w; Render(); }));
            if (r.Where != "souris")
            {
                var pts = new StackPanel();
                int shown = r.Where == "point" ? Math.Min(1, r.Points.Count) : r.Points.Count;
                for (int i = 0; i < shown; i++)
                {
                    var p = r.Points[i];
                    var del = Ui.Button("Link", "retirer", () => { r.Points.Remove(p); Render(); });
                    var line = Line(Small((i + 1) + "."), NumField(p.X, v => p.X = (int)v, 66), Small("×"), NumField(p.Y, v => p.Y = (int)v, 66), del);
                    line.Margin = new Thickness(0, 0, 0, 5); pts.Children.Add(line);
                }
                if (r.Where == "liste" || r.Points.Count == 0)
                {
                    Button grab = null;
                    grab = Ui.Button("Ghost", "+ Prendre la position de la souris dans 3 s", () => After3s(grab, "Place la souris :", () => { r.Points.Add(Engine.Cursor()); Render(); }));
                    grab.HorizontalAlignment = HorizontalAlignment.Left; pts.Children.Add(grab);
                }
                Row(into, r.Where == "point" ? "Point" : "Points", pts, "Clique sur le bouton, place la souris à l'endroit voulu et attends 3 secondes.");
                Row(into, "Écart au hasard", Line(NumField(r.Jitter, v => r.Jitter = (int)Math.Max(0, v), 66), Small("pixels autour du point")));
                Row(into, "Après le clic", Ui.Toggle("La souris revient où elle était", r.Return, on => r.Return = on));
            }
        }

        // ================================================================== touches

        void KeysMain(Panel into, Rule r)
        {
            var keys = new WrapPanel();
            foreach (int k in r.Keys.ToList())
            {
                int kk = k;
                var chip = Ui.Button("Ghost", Logic.KeyName(kk) + "   ✕", () => { r.Keys.Remove(kk); Render(); });
                chip.Margin = new Thickness(0, 0, 6, 4); chip.ToolTip = "Retirer"; keys.Children.Add(chip);
            }
            keys.Children.Add(KeyPick("+ Ajouter une touche", false, (m, vk) => { if (!r.Keys.Contains(vk) && r.Keys.Count < 12) r.Keys.Add(vk); Render(); }));
            Row(into, "3.  Ça envoie", keys, "Clique sur « + Ajouter une touche », puis appuie sur la touche.");
            Row(into, "4.  Comment", Choice(new[] { "repeter", "maintenir", "suite" }, new[] { "En rafale", "Gardée enfoncée", "L'une après l'autre" }, r.KeyMode, m => { r.KeyMode = m; Render(); }),
                r.KeyMode == "maintenir" ? "La touche reste enfoncée jusqu'à l'arrêt (avancer tout seul, sprinter)."
                : r.KeyMode == "suite" ? "À chaque fois la touche suivante de la liste, puis on recommence." : "La touche est appuyée encore et encore.");
            if (r.KeyMode != "maintenir") SpeedRow(into, r, "5.  À quelle vitesse", "appuis");
        }

        void KeysMore(Panel into, Rule r)
        {
            if (r.KeyMode != "maintenir") SpeedMore(into, r);
        }

        // ================================================================== macro

        void MacroMain(Panel into, Rule r)
        {
            if (recording)
            {
                var rec = new StackPanel();
                var t = Ui.Text("Enregistrement en cours", 14, FontWeights.Bold, null, new Thickness(0, 0, 0, 3)); t.Foreground = new SolidColorBrush(Red); rec.Children.Add(t);
                var t2 = Ui.Text("Fais tes gestes dans le jeu ou la fenêtre de ton choix, puis appuie sur " + data.Panic + " pour finir. Tu peux aussi revenir cliquer sur « Arrêter » : ce dernier clic ne sera pas gardé.", 12.5, FontWeights.Normal, "SubText", new Thickness(0, 0, 0, 8));
                t2.TextWrapping = TextWrapping.Wrap; rec.Children.Add(t2);
                var stopB = Ui.Button("Primary", Ui.IconLabel("", "Arrêter l'enregistrement"), () => RecordingDone(Engine.StopRecording(true)));
                stopB.HorizontalAlignment = HorizontalAlignment.Left; rec.Children.Add(stopB);
                Row(into, "3.  Mes gestes", rec);
                return;
            }
            Button recB = null;
            recB = Ui.Button("Primary", Ui.IconLabel("", r.Steps.Count == 0 ? "Enregistrer mes gestes" : "Enregistrer la suite"), () => After3s(recB, "Début dans", () =>
            {
                Engine.StartRecording(recMoves); recording = true; Indicator.Update(); Render();
            }));
            recB.IsEnabled = !still;
            var line = Line(recB);
            if (r.Steps.Count > 0)
            {
                var clear = Ui.Button("Link", confirmId == "etapes" ? "Confirmer : tout effacer" : "Tout effacer et recommencer", () =>
                {
                    if (confirmId != "etapes") { confirmId = "etapes"; Render(); return; }
                    r.Steps.Clear(); confirmId = null; Render();
                });
                clear.Margin = new Thickness(14, 0, 0, 0); clear.VerticalAlignment = VerticalAlignment.Center; line.Children.Add(clear);
            }
            Row(into, "3.  Mes gestes", line, r.Steps.Count == 0
                ? "Clique, va dans ton jeu pendant le décompte, fais tes gestes, puis appuie sur " + data.Panic + " pour finir."
                : r.Steps.Count + " étape" + (r.Steps.Count > 1 ? "s" : "") + " enregistrée" + (r.Steps.Count > 1 ? "s" : "") + ", " + Logic.Duration(Logic.MacroMs(r.Steps, r.Speed)) + " par passage.");
            Row(into, "4.  Combien de fois", Line(NumField(r.Loops, v => r.Loops = (int)Math.Max(0, v), 60), Small("fois de suite (0 = en boucle jusqu'à l'arrêt)")));
        }

        void MacroMore(Panel into, Rule r)
        {
            Row(into, "Vitesse", Line(Small("×"), NumField(r.Speed, v => r.Speed = v, 60), Small("(2 = deux fois plus vite)")));
            Row(into, "Enregistrement", Ui.Toggle("Garder aussi les déplacements de la souris", recMoves, on => recMoves = on),
                "Décoché, la macro est plus courte et plus simple à relire : les clics gardent quand même leur position.");

            var add = new WrapPanel();
            Action<string, Func<Step>> plus = (label, make) =>
            {
                var b = Ui.Button("Link", "+ " + label, () => { r.Steps.Add(make()); showSteps = true; Render(); });
                b.Margin = new Thickness(0, 0, 14, 4); add.Children.Add(b);
            };
            plus("Attente", () => new Step { T = "attente", Ms = 200 });
            plus("Touche", () => new Step { T = "frappe", Vk = 0x20, Ms = 30 });
            plus("Clic", () => new Step { T = "clic", Vk = 1, Ms = 30 });
            plus("Déplacement", () => new Step { T = "bouge", X = 0, Y = 0 });
            plus("Molette", () => new Step { T = "molette", D = 1 });
            plus("Texte", () => new Step { T = "texte", Txt = "" });
            plus("Enfoncer une touche", () => new Step { T = "touche+", Vk = 0xA0 });
            plus("Relâcher une touche", () => new Step { T = "touche-", Vk = 0xA0 });
            plus("Attendre un changement à l'écran", () => new Step { T = "pixel", X = 0, Y = 0, Ms = 5000 });
            Row(into, "Ajouter une étape à la main", add);

            var tools = new WrapPanel();
            var show = Ui.Button("Link", showSteps ? "▾  Masquer les étapes" : "▸  Voir et modifier les " + r.Steps.Count + " étapes", () => { showSteps = !showSteps; Render(); });
            show.Margin = new Thickness(0, 0, 14, 0); tools.Children.Add(show);
            var noMoves = Ui.Button("Link", "Retirer les déplacements", () => { r.Steps = Logic.Tidy(r.Steps, false); Render(); });
            tools.Children.Add(noMoves);
            Row(into, "Étapes", tools);
            if (!showSteps) return;
            const int Max = 150;
            for (int i = 0; i < r.Steps.Count && i < Max; i++) into.Children.Add(StepRow(r, i));
            if (r.Steps.Count > Max)
                into.Children.Add(Small("… et " + (r.Steps.Count - Max) + " autres étapes, qui seront jouées mais ne sont pas affichées. « Retirer les déplacements » raccourcit la liste."));
        }

        void RecordingDone(List<Step> steps)
        {
            recording = false;
            if (edit != null && steps != null) edit.Steps.AddRange(Logic.Tidy(steps, recMoves));
            Indicator.Update();
            Render();
        }

        UIElement StepRow(Rule r, int index)
        {
            var s = r.Steps[index];
            var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            var num = Ui.Text((index + 1).ToString(), 11.5, FontWeights.SemiBold, "FaintText", new Thickness(0, 6, 8, 0), TextAlignment.Right);
            num.Width = 26; DockPanel.SetDock(num, Dock.Left); dp.Children.Add(num);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            Action<string, string, Action> mini = (glyph, tip, act) =>
            {
                var b = Ui.Button("Link", Ui.Icon(glyph, 11), act); b.ToolTip = tip; b.Margin = new Thickness(8, 5, 0, 0); btns.Children.Add(b);
            };
            if (index > 0) mini("", "Monter", () => { r.Steps.RemoveAt(index); r.Steps.Insert(index - 1, s); Render(); });
            if (index < r.Steps.Count - 1) mini("", "Descendre", () => { r.Steps.RemoveAt(index); r.Steps.Insert(index + 1, s); Render(); });
            mini("", "Dupliquer", () => { r.Steps.Insert(index + 1, s.Copy()); Render(); });
            mini("", "Retirer", () => { r.Steps.RemoveAt(index); Render(); });
            DockPanel.SetDock(btns, Dock.Right); dp.Children.Add(btns);

            var label = Ui.Text(Logic.StepText(s), 12.5, FontWeights.Normal, "Text", new Thickness(0, 5, 12, 0));
            label.Width = 250; label.TextTrimming = TextTrimming.CharacterEllipsis;
            Action relabel = () => label.Text = Logic.StepText(s);
            DockPanel.SetDock(label, Dock.Left); dp.Children.Add(label);

            var f = new WrapPanel();
            Action position = () =>
            {
                f.Children.Add(NumField(s.X, v => { s.X = (int)v; relabel(); }, 60)); f.Children.Add(Small("×"));
                f.Children.Add(NumField(s.Y, v => { s.Y = (int)v; relabel(); }, 60));
                Button grab = null;
                grab = Ui.Button("Link", "souris dans 3 s", () => After3s(grab, "Place la souris :", () => { var c = Engine.Cursor(); s.X = c.X; s.Y = c.Y; Render(); }));
                grab.Margin = new Thickness(0, 0, 10, 0); grab.VerticalAlignment = VerticalAlignment.Center; f.Children.Add(grab);
            };
            switch (s.T)
            {
                case "attente":
                    f.Children.Add(NumField(s.Ms, v => { s.Ms = (int)Math.Max(0, v); relabel(); })); f.Children.Add(Small("ms")); break;
                case "frappe": case "touche+": case "touche-":
                    f.Children.Add(KeyPick(Logic.KeyName(s.Vk), false, (m, vk) => { if (!Logic.IsMouse(vk)) { s.Vk = vk; relabel(); } }));
                    if (s.T == "frappe") { f.Children.Add(Small("appui de")); f.Children.Add(NumField(s.Ms, v => { s.Ms = (int)Math.Max(0, v); relabel(); }, 60)); f.Children.Add(Small("ms")); }
                    break;
                case "clic": case "clic+": case "clic-":
                    f.Children.Add(KeyPick(Logic.KeyName(s.Vk), false, (m, vk) => { if (Logic.IsMouse(vk)) { s.Vk = vk; relabel(); } }));
                    position();
                    break;
                case "bouge": position(); break;
                case "molette":
                    f.Children.Add(NumField(s.D, v => { s.D = (int)v; relabel(); }, 60)); f.Children.Add(Small("crans (négatif = vers le bas)")); break;
                case "texte":
                    f.Children.Add(Field(s.Txt, 260, t => { s.Txt = t; relabel(); })); break;
                case "pixel":
                    position();
                    f.Children.Add(Small("au plus")); f.Children.Add(NumField(s.Ms, v => { s.Ms = (int)Math.Max(0, v); relabel(); }, 70)); f.Children.Add(Small("ms (0 = sans limite)"));
                    break;
            }
            dp.Children.Add(f);
            return dp;
        }
    }
}
