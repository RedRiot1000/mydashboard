using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace MyDashboard.PcAJourApp
{
    /// <summary>Réglages appliqués pendant qu'un jeu précis tourne, retirés à sa fermeture.</summary>
    public class GameProfile
    {
        public string Name { get; set; }
        public string Exe { get; set; }          // nom du fichier, par exemple RustClient.exe
        public bool Priority { get; set; }
        public bool Background { get; set; }
        public bool PCores { get; set; }
    }

    /// <summary>
    /// Profils par jeu (repris du PC à Jour 1.1 de l'ami) : quand le jeu se lance, MyDashboard monte sa priorité,
    /// ralentit les applis de fond (navigateurs, Spotify, lanceurs…) et peut le garder sur les cœurs performants ;
    /// tout est remis comme avant à la fermeture du jeu. Rien n'est jamais fermé.
    /// Sans droits administrateur : les options « services en pause », « mémoire vidée » et « QoS » de l'ami ne sont pas reprises.
    /// </summary>
    public static class GameWatch
    {
        public class Store { public bool Watching { get; set; } public List<GameProfile> Profiles { get; set; } }

        static string PathFile { get { return Path.Combine(OptBackup.Dir, "profils-jeu.json"); } }
        static Store store;
        static DispatcherTimer timer;
        static GameSession session;
        public static event Action Changed;
        public static bool IsDemo;

        public static Store Data
        {
            get
            {
                if (store == null) store = Json.Load<Store>(PathFile) ?? new Store();
                if (store.Profiles == null) store.Profiles = new List<GameProfile>();
                return store;
            }
        }

        public static void Save() { if (!IsDemo) Json.Save(PathFile, Data); Fire(); }
        static void Fire() { var h = Changed; if (h != null) try { h(); } catch { } }

        public static GameSession Current { get { return session; } }

        public static void SetWatching(bool on)
        {
            Data.Watching = on;
            Save();
            if (on) Start(); else Stop();
        }

        public static void Start()
        {
            if (IsDemo || !Data.Watching || Data.Profiles.Count == 0) return;
            if (timer == null)
            {
                timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                timer.Tick += (s, e) => Tick();
            }
            timer.Start();
        }

        public static void Stop()
        {
            if (timer != null) timer.Stop();
            EndSession();
        }

        static void EndSession()
        {
            if (session == null) return;
            try { session.End(); } catch { }
            session = null;
            Fire();
        }

        static void Tick()
        {
            if (session != null)
            {
                bool gone;
                try { session.Game.Refresh(); gone = session.Game.HasExited; } catch { gone = true; }
                if (gone) EndSession();
                return;
            }
            foreach (var p in Data.Profiles)
            {
                var name = Path.GetFileNameWithoutExtension(p.Exe ?? "");
                if (name.Length == 0) continue;
                Process[] found;
                try { found = Process.GetProcessesByName(name); } catch { continue; }
                if (found.Length == 0) continue;
                var game = found.OrderByDescending(x => { try { return x.WorkingSet64; } catch { return 0L; } }).First();
                foreach (var x in found) if (x != game) x.Dispose();
                session = GameSession.Start(p, game);
                Fire();
                return;
            }
        }
    }

    /// <summary>Une partie en cours : retient ce qui a été changé pour le remettre exactement comme avant.</summary>
    public class GameSession
    {
        // jamais fermées ni suspendues : leur priorité est seulement abaissée (un appel vocal ou un téléchargement continue)
        static readonly string[] BackgroundApps =
        {
            "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "steamwebhelper", "epicwebhelper",
            "spotify", "onedrive", "dropbox", "googledrivefs", "slack", "telegram", "whatsapp",
            "epicgameslauncher", "galaxyclient", "eadesktop"
        };
        // appels possibles : un cran en dessous seulement, mémoire non vidée
        static readonly string[] Calls = { "discord", "ms-teams", "teams", "skype" };

        [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr process);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetLogicalProcessorInformationEx(int relationship, IntPtr buffer, ref int length);

        public GameProfile Profile;
        public Process Game;
        public DateTime Since = DateTime.Now;
        public List<string> Report = new List<string>();
        readonly Dictionary<int, ProcessPriorityClass> lowered = new Dictionary<int, ProcessPriorityClass>();
        ProcessPriorityClass? gameBefore;
        IntPtr? affinityBefore;

        public static GameSession Start(GameProfile p, Process game)
        {
            var s = new GameSession { Profile = p, Game = game };
            if (p.Priority)
            {
                try { s.gameBefore = game.PriorityClass; game.PriorityClass = ProcessPriorityClass.High; s.Report.Add("priorité haute"); }   // jamais « temps réel »
                catch { s.Report.Add("priorité refusée (jeu lancé en administrateur ?)"); }
            }
            if (p.PCores)
            {
                ulong mask = PCoreMask();
                if (mask == 0) s.Report.Add("processeur non hybride : pas de cœurs à choisir");
                else
                {
                    try { var was = game.ProcessorAffinity; game.ProcessorAffinity = (IntPtr)(long)mask; s.affinityBefore = was; s.Report.Add("cœurs performants"); }
                    catch { s.Report.Add("choix des cœurs refusé"); }
                }
            }
            if (p.Background) s.LowerBackground(game.Id);
            return s;
        }

        void LowerBackground(int gamePid)
        {
            int n = 0;
            foreach (var name in BackgroundApps.Concat(Calls))
            {
                bool call = Calls.Contains(name);
                Process[] list;
                try { list = Process.GetProcessesByName(name); } catch { continue; }
                foreach (var pr in list)
                {
                    try
                    {
                        if (pr.Id == gamePid) continue;
                        var before = pr.PriorityClass;
                        if (before == ProcessPriorityClass.Idle || before == ProcessPriorityClass.BelowNormal) continue;
                        pr.PriorityClass = call ? ProcessPriorityClass.BelowNormal : ProcessPriorityClass.Idle;
                        lowered[pr.Id] = before;
                        if (!call) EmptyWorkingSet(pr.Handle);       // libère la mémoire, rechargée à la demande
                        n++;
                    }
                    catch { }
                    finally { pr.Dispose(); }
                }
            }
            Report.Add(n + " appli" + (n > 1 ? "s" : "") + " de fond ralentie" + (n > 1 ? "s" : ""));
        }

        /// <summary>Remet tout comme avant la partie.</summary>
        public void End()
        {
            foreach (var kv in lowered)
            {
                try { using (var pr = Process.GetProcessById(kv.Key)) pr.PriorityClass = kv.Value; } catch { }
            }
            lowered.Clear();
            try { if (gameBefore.HasValue && !Game.HasExited) Game.PriorityClass = gameBefore.Value; } catch { }
            try { if (affinityBefore.HasValue && !Game.HasExited) Game.ProcessorAffinity = affinityBefore.Value; } catch { }
            try { Game.Dispose(); } catch { }
        }

        /// <summary>Masque des cœurs les plus performants d'un processeur hybride (P-cores). 0 si le processeur n'est pas hybride.</summary>
        public static ulong PCoreMask()
        {
            try
            {
                if (IntPtr.Size != 8) return 0;
                int len = 0;
                GetLogicalProcessorInformationEx(0, IntPtr.Zero, ref len);      // 0 = RelationProcessorCore
                if (len <= 0) return 0;
                IntPtr buf = Marshal.AllocHGlobal(len);
                try
                {
                    if (!GetLogicalProcessorInformationEx(0, buf, ref len)) return 0;
                    var cores = new List<KeyValuePair<byte, ulong>>();
                    int off = 0;
                    while (off < len)
                    {
                        int size = Marshal.ReadInt32(buf, off + 4);
                        if (size <= 0) break;
                        // PROCESSOR_RELATIONSHIP à off + 8 : Flags, EfficiencyClass, 20 réservés, GroupCount, puis les masques
                        byte eff = Marshal.ReadByte(buf, off + 8 + 1);
                        int groups = Marshal.ReadInt16(buf, off + 8 + 22);
                        if (groups >= 1 && Marshal.ReadInt16(buf, off + 8 + 32) == 0)
                            cores.Add(new KeyValuePair<byte, ulong>(eff, (ulong)Marshal.ReadInt64(buf, off + 8 + 24)));
                        off += size;
                    }
                    if (cores.Count == 0) return 0;
                    byte max = cores.Max(c => c.Key), min = cores.Min(c => c.Key);
                    if (max == min) return 0;
                    ulong mask = 0;
                    foreach (var c in cores) if (c.Key == max) mask |= c.Value;
                    return mask;
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            catch { return 0; }
        }
    }
}
