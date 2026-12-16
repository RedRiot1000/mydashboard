using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;

namespace MyDashboard.RegieApp
{
    /// <summary>Les boutons qui s'appuient tout seuls : quand une partie commence ou se termine, quand on arrive en vocal ou qu'on le quitte.</summary>
    public static class Auto
    {
        public const string Key = "auto", Duck = "duck", Game = "ag", Hour = "ah", Days = "aj";
        static readonly string[] Switches = { "micro", "casque", "mutegen", "muteapp", "seul", "tampon", "video", Duck };
        static readonly string[] Never = { "shotzone", "texte", "lienshot", "lienclip", "fermerjeu" };   // elles prennent l'écran ou envoient en ligne

        /// <summary>Un bouton marche / arrêt : il s'allume au début et s'éteint à la fin.</summary>
        public static bool IsSwitch(string a) { return Switches.Contains(a); }

        /// <summary>Une action sans risque à lancer sans personne devant : ni arrêt du PC, ni texte tapé, ni envoi en ligne.</summary>
        public static bool Can(string a, string steps)
        {
            if (Acts.Risky(a, steps)) return false;
            var ids = a == Acts.Chain ? Acts.ParseSteps(steps).Select(s => s.A).Where(x => x != Acts.Wait).ToList() : new List<string> { a };
            return ids.All(x => { var d = Acts.Def(x); return d != null && !d.Warn && !Never.Contains(x); });
        }

        public static OptDef Option(string a)
        {
            bool span = IsSwitch(a) || a == Mix.Id;
            var l = new List<string> { "|Jamais, seulement au clic", "jeu|Quand une partie commence", "finjeu|Quand la partie se termine" };
            if (span) l.Add("pjeu|Pendant une partie");
            l.Add("vocal|Quand j'arrive en vocal"); l.Add("finvocal|Quand je quitte le vocal");
            if (span) l.Add("pvocal|Pendant le vocal");
            l.Add("heure|À une heure donnée");
            return new OptDef
            {
                Key = Key, Label = "S'appuie tout seul", Type = "choice", Choices = l.ToArray(),
                Hint = a == Mix.Id ? "« Pendant » : les volumes d'avant reviennent à la fin." : IsSwitch(a) ? "« Pendant » : allumé au début, éteint à la fin." : "Même si la Régie n'est pas affichée."
            };
        }

        /// <summary>Ce qu'un bouton doit faire quand il se passe quelque chose (jeu, finjeu, vocal, finvocal) : 0 rien, 1 appuyer ou allumer, 2 éteindre ou revenir.</summary>
        public static int Wants(string auto, string ev, string a)
        {
            if (string.IsNullOrEmpty(auto)) return 0;
            bool end = ev.StartsWith("fin");
            string what = end ? ev.Substring(3) : ev;
            if (auto == "p" + what) return end ? 2 : 1;
            return auto != ev ? 0 : end && IsSwitch(a) ? 2 : 1;
        }

        public static string Text(string auto)
        {
            foreach (var c in Option(Mix.Id).Choices) if (c.Split('|')[0] == auto && auto.Length > 0) return c.Split('|')[1];
            return "";
        }

        /// <summary>Les réglages qui dépendent du choix : quel jeu, ou quelle heure et quels jours.</summary>
        public static readonly OptDef[] More =
        {
            new OptDef { Key = Game, Label = "Pour quel jeu", Type = "pick:game", Hint = "Un bouton par jeu : Rust à 60 %, un autre à 100 %… Un jeu apparaît ici après une première partie suivie." },
            new OptDef { Key = Hour, Label = "Heure", Type = "text", Hint = "Par exemple 23:00. Seulement si MyDashboard est ouvert à ce moment-là." },
            new OptDef { Key = Days, Label = "Jours", Type = "days", Hint = "Aucun jour choisi : tous les jours." },
        };

        public static bool ForGame(string auto) { return auto == "jeu" || auto == "finjeu" || auto == "pjeu"; }

        /// <summary>Ce réglage sert-il avec ce choix ?</summary>
        public static bool Useful(string opt, string auto) { return opt == Game ? ForGame(auto) : opt != Hour && opt != Days || auto == "heure"; }

        static readonly string[] DayNames = { "lundi", "mardi", "mercredi", "jeudi", "vendredi", "samedi", "dimanche" };

        /// <summary>« 1 » = lundi… « 7 » = dimanche. Vide : tous les jours.</summary>
        public static bool DayOk(string days, DateTime day) { return string.IsNullOrEmpty(days) || days.IndexOf((char)('1' + ((int)day.DayOfWeek + 6) % 7)) >= 0; }

        public static string DaysText(string days)
        {
            days = days ?? "";
            if (days.Length == 0 || days.Length == 7) return "tous les jours";
            return days == "12345" ? "du lundi au vendredi" : days == "67" ? "le week-end" : string.Join(", ", days.Where(c => c >= '1' && c <= '7').Select(c => DayNames[c - '1']));
        }

        /// <summary>Tout le réglage en une phrase, pour l'infobulle.</summary>
        public static string Full(BlockPlace b, Func<string, string> gameName)
        {
            string auto = Widgets.Get(b, Key), t = Text(auto), g = Widgets.Get(b, Game);
            if (auto == "heure") { int m = WidgetTime.ParseClock(Widgets.Get(b, Hour)); return m < 0 ? "" : "À " + (m / 60).ToString("00") + ":" + (m % 60).ToString("00") + ", " + DaysText(Widgets.Get(b, Days)); }
            return t.Length > 0 && ForGame(auto) && g.Length > 0 ? t + " (" + gameName(g) + ")" : t;
        }

        public static bool SameGame(string a, string b)
        {
            a = Pages.Exe(a); b = Pages.Exe(b);
            return a.Length > 0 && b.Length > 0 && (string.Equals(a, b, StringComparison.OrdinalIgnoreCase) || string.Equals(GameNames.Canon(a), GameNames.Canon(b), StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Ce qui arrive à une partie. « Only » : on passe d'un jeu à l'autre, seuls les boutons d'un jeu précis réagissent.</summary>
        public class Turn { public string Ev, Exe; public bool Only; }

        public class GameTurns
        {
            readonly Edge edge = new Edge(1, 15);   // un jeu relancé ne compte pas
            string cur, next;

            /// <summary>« exe » : le programme du jeu suivi, null hors partie.</summary>
            public List<Turn> Update(string exe, DateTime t)
            {
                var res = new List<Turn>();
                int g = edge.Update(exe != null, t);
                if (g > 0) { cur = exe; res.Add(new Turn { Ev = "jeu", Exe = exe }); }
                else if (g < 0) { res.Add(new Turn { Ev = "finjeu", Exe = cur ?? "" }); cur = null; }
                else if (!string.IsNullOrEmpty(exe) && edge.On)
                {
                    if (string.IsNullOrEmpty(cur)) cur = exe;
                    else if (SameGame(cur, exe)) next = null;
                    else if (next != exe) next = exe;      // vu deux fois de suite avant d'y croire
                    else
                    {
                        res.Add(new Turn { Ev = "finjeu", Exe = cur, Only = true }); res.Add(new Turn { Ev = "jeu", Exe = exe, Only = true });
                        cur = exe; next = null;
                    }
                }
                return res;
            }
        }

        /// <summary>
        /// Vrai / faux dans le temps, sans s'emballer : un changement compte après quelques secondes sans bouger.
        /// Le premier état connu ne compte pas : MyDashboard ouvert en pleine partie n'appuie sur rien.
        /// </summary>
        public class Edge
        {
            readonly double on, off;
            bool? known, seen; DateTime since;
            public Edge(double on, double off) { this.on = on; this.off = off; }
            public bool On { get { return known == true; } }

            /// <summary>Rend 1 (ça commence), -1 (ça se termine) ou 0. « null » : on ne sait plus (Discord fermé), on repart de zéro.</summary>
            public int Update(bool? now, DateTime t)
            {
                if (now == null) { known = null; seen = null; return 0; }
                if (seen != now) { seen = now; since = t; }
                if (known == now || (t - since).TotalSeconds < (now.Value ? on : off)) return 0;
                bool first = known == null;
                known = now;
                return first ? 0 : now.Value ? 1 : -1;
            }
        }
    }

    /// <summary>La musique qui baisse quand quelqu'un parle, puis remonte. Ici, seulement le calcul.</summary>
    public class Ducker
    {
        double last;
        bool held;
        public bool Active { get; private set; }
        public double Base { get; private set; }      // le volume choisi, à retrouver

        /// <summary>Le volume à mettre maintenant, ou -1 pour ne pas y toucher. Un volume bougé à la main est respecté jusqu'au prochain silence.</summary>
        public double Step(double actual, bool talking, double factor)
        {
            if (!talking) held = false;
            if (Active && Math.Abs(actual - last) > 0.015) { Active = false; held = talking; return -1; }
            if (!Active)
            {
                if (!talking || held || actual < 0.02) return -1;
                Active = true; Base = last = actual;
            }
            double target = talking ? Base * factor : Base, step = Math.Max(0.01, Base * (talking ? 0.16 : 0.05));   // vite en bas, doucement en haut
            last = last > target ? Math.Max(target, last - step) : Math.Min(target, last + step);
            if (!talking && last >= Base) { last = Base; Active = false; }
            return last;
        }

        public void Forget() { Active = false; held = false; }
    }

    public partial class RegieBoard
    {
        readonly Auto.GameTurns gameTurns = new Auto.GameTurns();
        readonly Auto.Edge voiceEdge = new Auto.Edge(4, 6);   // un changement de salon ne compte pas
        int autoTick;
        readonly Dictionary<string, Dictionary<string, Tuple<float, bool>>> autoBack = new Dictionary<string, Dictionary<string, Tuple<float, bool>>>();

        /// <summary>Toutes les 2 s, que la Régie soit affichée ou non.</summary>
        void WatchAuto()
        {
            if (still) return;
            RustDiagApp.RustDiagPage.LiveGame live = null;
            try { live = RustDiagApp.RustDiagPage.Snapshot(); } catch { }
            GameSeen(live);
            WatchPc(live);
            int v = voiceEdge.Update(discord != null && discord.Ready ? (bool?)discord.InVoice : null, DateTime.Now);
            foreach (var turn in gameTurns.Update(live == null ? null : live.Exe ?? "", DateTime.Now)) AutoFire(turn.Ev, turn.Exe, turn.Only);
            if (v != 0) AutoFire(v > 0 ? "vocal" : "finvocal");
            if (autoTick++ % 5 != 0) return;
            var due = AutoDue(config, AutoBoards(), DateTime.Now);
            if (due.Count > 0) { SaveConfig(); AutoRun("heure", due); }
        }

        List<List<BlockPlace>> AutoBoards() { return Pages.Keys(config, true).Select(k => k == layoutKey ? layout : Pages.Load(config, k)).ToList(); }

        /// <summary>Les boutons dont c'est l'heure, notés comme faits pour aujourd'hui (à l'appelant d'enregistrer).</summary>
        public static List<BlockPlace> AutoDue(Config c, IEnumerable<List<BlockPlace>> boards, DateTime now)
        {
            var res = new List<BlockPlace>();
            if (c.AlarmRang == null) c.AlarmRang = new Dictionary<string, string>();
            string today = now.ToString("yyyy-MM-dd");
            foreach (var b in AutoPlaces(boards, "heure"))
            {
                string key = "auto|" + AutoSign(b), last;
                c.AlarmRang.TryGetValue(key, out last);
                if (!Auto.DayOk(Widgets.Get(b, Auto.Days), now) || !WidgetTime.AlarmDue(WidgetTime.ParseClock(Widgets.Get(b, Auto.Hour)), now, last ?? "")) continue;
                foreach (var old in c.AlarmRang.Where(x => x.Value != today).Select(x => x.Key).ToList()) c.AlarmRang.Remove(old);
                c.AlarmRang[key] = today;
                res.Add(b);
            }
            return res;
        }

        /// <summary>Les boutons qui réagissent à cet évènement, sur toutes les dispositions ; le même bouton copié sur deux dispositions ne compte qu'une fois.</summary>
        public static List<BlockPlace> AutoPlaces(IEnumerable<List<BlockPlace>> boards, string ev) { return AutoPlaces(boards, ev, null, false); }

        /// <summary>« game » : le programme du jeu (null : peu importe). « only » : seulement les boutons réglés pour un jeu précis.
        /// Au début, le réglage de ce jeu passe après le réglage général ; à la fin, il se défait avant.</summary>
        public static List<BlockPlace> AutoPlaces(IEnumerable<List<BlockPlace>> boards, string ev, string game, bool only)
        {
            var res = new List<BlockPlace>();
            var done = new HashSet<string>();
            foreach (var board in boards)
                foreach (var p in board.Where(z => !z.Hidden && z.W > 0))
                {
                    string kind = Blocks.KindOf(p.Id);
                    foreach (var b in kind == Widgets.Groupe ? Groups.Parse(Widgets.Get(p, "items")) : new List<BlockPlace> { p })
                    {
                        if (Blocks.KindOf(b.Id) != Widgets.Act) continue;
                        string a = Widgets.Get(b, "a"), steps = Widgets.Get(b, "steps");
                        if (Auto.Wants(Widgets.Get(b, Auto.Key), ev, a) == 0 || NeedsSetup(b) || !Auto.Can(a, steps)) continue;
                        string mine = Auto.ForGame(Widgets.Get(b, Auto.Key)) ? Widgets.Get(b, Auto.Game) : "";
                        if (mine.Length == 0 ? only : game != null && !Auto.SameGame(mine, game)) continue;
                        if (done.Add(AutoSign(b))) res.Add(b);
                    }
                }
            bool end = ev == "finjeu";
            return res.OrderBy(b => Auto.ForGame(Widgets.Get(b, Auto.Key)) && Widgets.Get(b, Auto.Game).Length > 0 ? (end ? 0 : 1) : (end ? 1 : 0)).ToList();
        }

        /// <summary>Un bouton s'appuie tout seul, ou la musique baisse quand on parle : la Régie doit tourner même si personne ne l'a ouverte.</summary>
        public static bool NeedsBackground(Config c)
        {
            if ((c.Duck > 0 && c.DiscordConfigured) || c.PlayMax > 0 || !string.IsNullOrEmpty(c.StopAt + c.StopMorning + c.StopAfternoon + c.StopNight)) return true;
            var boards = Pages.Keys(c, true).Select(k => Pages.Load(c, k)).ToList();
            return new[] { "jeu", "finjeu", "vocal", "finvocal", "heure" }.Any(ev => AutoPlaces(boards, ev).Count > 0);
        }

        static string AutoSign(BlockPlace b) { return Widgets.Get(b, "a") + "|" + Widgets.Get(b, "p") + "|" + Widgets.Get(b, "p2") + "|" + Widgets.Get(b, "steps") + "|" + string.Join("|", new[] { Auto.Key, Auto.Game, Auto.Hour, Auto.Days }.Select(k => Widgets.Get(b, k))); }

        void AutoFire(string ev, string game = null, bool only = false) { AutoRun(ev, AutoPlaces(AutoBoards(), ev, game, only)); }

        void AutoRun(string ev, List<BlockPlace> places)
        {
            if (places.Count == 0) return;
            var said = new List<string>();
            RefreshApps();
            foreach (var b in places)
            {
                string a = Widgets.Get(b, "a"), p = Widgets.Get(b, "p"), sign = AutoSign(b), error = null, unused;
                int want = Auto.Wants(Widgets.Get(b, Auto.Key), ev, a), st = ActState(a, p, out unused);
                Action<string, bool> say = (t, isBad) => { if (isBad) error = t; };
                if (a == Mix.Id)
                {
                    if (want == 2)
                    {
                        Dictionary<string, Tuple<float, bool>> back;
                        if (!autoBack.TryGetValue(sign, out back)) continue;
                        autoBack.Remove(sign); MixRestore(back);
                    }
                    else { ApplyMix(p); autoBack[sign] = mixBack; }
                }
                else if (Auto.IsSwitch(a))
                {
                    bool lit = st == 1 || st == 2;
                    if (st == 3 || lit == (want == 1)) continue;   // déjà comme il faut
                    RunAct(a, p, Widgets.Get(b, "p2"), say);
                }
                else if (st != 0) continue;
                else if (a == Acts.Chain) RunChain(Acts.ParseSteps(Widgets.Get(b, "steps")), (t, isBad) => { });
                else RunAct(a, p, Widgets.Get(b, "p2"), say);
                said.Add("« " + Acts.Label(b) + " »" + (error != null ? " : " + error : a == Mix.Id && want == 2 ? " : volumes d'avant remis" : ""));
            }
            if (said.Count > 0) LogLine(ev == "jeu" ? "Partie commencée" : ev == "finjeu" ? "Partie terminée" : ev == "vocal" ? "Arrivée en vocal" : ev == "heure" ? "À l'heure prévue" : "Sortie du vocal", string.Join(", ", said), 0);
            if (said.Count > 0) KeySay("Régie : " + (ev == "jeu" ? "partie commencée, " : ev == "finjeu" ? "partie terminée, " : ev == "vocal" ? "tu es en vocal, " : ev == "heure" ? "il est " + DateTime.Now.ToString("HH:mm") + ", " : "vocal quitté, ") + string.Join(", ", said));
        }

        // ---------------------------------------------------------------- la musique baisse quand quelqu'un parle

        readonly Ducker ducker = new Ducker();
        DispatcherTimer duckTimer;

        AppRow MusicRow() { return apps.Values.FirstOrDefault(a => Mix.Family(a.Data.Key) == "spotify"); }

        /// <summary>Quelqu'un d'autre que moi parle, ou vient de parler : entre deux phrases, la musique ne remonte pas.</summary>
        bool SomeoneTalks()
        {
            if (discord == null || !discord.InVoice) return false;
            var now = DateTime.Now;
            DateTime t;
            return members.Values.Any(m => m.Data != null && m.Data.Id != discord.SelfId && (m.Data.Speaking || (spokeAt.TryGetValue(m.Data.Id, out t) && (now - t).TotalSeconds < 1.5)));
        }

        void DuckKick()
        {
            if (still || (config.Duck <= 0 && !ducker.Active)) return;
            if (duckTimer == null) { duckTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) }; duckTimer.Tick += (s, e) => DuckTick(); }
            if (!duckTimer.IsEnabled) duckTimer.Start();
        }

        void DuckTick()
        {
            bool talk = config.Duck > 0 && SomeoneTalks();
            var row = MusicRow();
            try
            {
                if (row == null) { ducker.Forget(); if (!talk) duckTimer.Stop(); return; }
                if (glider.Has(row.Data.Key) || (sleeper.On && row.Data.Key == sleepKey)) return;   // un bouton est en train de la régler : on attend qu'il ait fini
                bool was = ducker.Active;
                double v = ducker.Step(row.Data.Volume, talk, Math.Max(5, config.Duck) / 100.0);
                if (v >= 0)
                {
                    if (!was && ducker.Active && Math.Abs(config.DuckSaved - ducker.Base) > 0.005) { config.DuckSaved = ducker.Base; SaveConfig(); }   // pour le remettre après une coupure
                    row.Data.Volume = (float)v; SyncApp(row);
                }
            }
            catch { ducker.Forget(); }
            if (!talk && !ducker.Active) duckTimer.Stop();
        }

        /// <summary>À la fermeture : la musique retrouve son volume tout de suite.</summary>
        void DuckStop()
        {
            if (duckTimer != null) duckTimer.Stop();
            if (still) return;
            var row = MusicRow();
            if (ducker.Active && row != null) { try { row.Data.Volume = (float)ducker.Base; } catch { } }
            ducker.Forget();
            if (config.DuckSaved > 0) { config.DuckSaved = 0; SaveConfig(); }
        }

        /// <summary>MyDashboard s'est arrêté net pendant que la musique était baissée : Windows a gardé le volume bas, on remet le bon.</summary>
        void DuckRepair(AppAudio a)
        {
            if (still || ducker.Active || config.DuckSaved <= 0 || Mix.Family(a.Key) != "spotify") return;
            double want = config.DuckSaved;
            config.DuckSaved = 0; SaveConfig();
            try { if (a.Volume < want - 0.01 && a.Volume >= want * Math.Max(5, config.Duck) / 100.0 - 0.02) a.Volume = (float)want; } catch { }
        }
    }
}
