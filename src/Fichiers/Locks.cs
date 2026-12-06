using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace MyDashboard.FichiersApp
{
    /// <summary>Un programme qui tient un fichier ouvert.</summary>
    public class Locker
    {
        public int Pid;
        public string Name, Exe, Service;
        public bool IsService, IsExplorer, IsSelf, RunsFromInside;
        public string Why;      // ce qu'il tient (pour un dossier)
    }

    /// <summary>
    /// « Qui bloque ce fichier ? » : demande à Windows (Gestionnaire de redémarrage, celui des installeurs)
    /// quels programmes ont ce fichier ouvert. Pour un dossier : tous ses fichiers, et les programmes lancés depuis dedans.
    /// </summary>
    public static class Locks
    {
        [StructLayout(LayoutKind.Sequential)]
        struct RM_UNIQUE_PROCESS { public int dwProcessId; public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct RM_PROCESS_INFO
        {
            public RM_UNIQUE_PROCESS Process;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strAppName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string strServiceShortName;
            public int ApplicationType;
            public uint AppStatus;
            public uint TSSessionId;
            [MarshalAs(UnmanagedType.Bool)] public bool bRestartable;
        }

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] static extern int RmStartSession(out uint handle, int flags, StringBuilder key);
        [DllImport("rstrtmgr.dll")] static extern int RmEndSession(uint handle);
        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] static extern int RmRegisterResources(uint handle, uint nFiles, string[] files, uint nApps, RM_UNIQUE_PROCESS[] apps, uint nServices, string[] services);
        [DllImport("rstrtmgr.dll")] static extern int RmGetList(uint handle, out uint needed, ref uint count, [In, Out] RM_PROCESS_INFO[] info, ref uint rebootReasons);

        const int RmService = 3, RmExplorer = 4;

        /// <summary>Programmes qui tiennent ces fichiers (pid → infos).</summary>
        static List<Locker> Query(IList<string> files)
        {
            var res = new List<Locker>();
            if (files.Count == 0) return res;
            uint h;
            var key = new StringBuilder(64);
            int rc = RmStartSession(out h, 0, key);
            if (rc != 0) throw new Exception("Windows refuse la question (code " + rc + ")");
            try
            {
                // par paquets : la liste peut être longue pour un gros dossier
                for (int i = 0; i < files.Count; i += 500)
                {
                    var part = files.Skip(i).Take(500).ToArray();
                    rc = RmRegisterResources(h, (uint)part.Length, part, 0, null, 0, null);
                    if (rc != 0) throw new Exception("Windows refuse la question (code " + rc + ")");
                }
                uint needed, count = 0, reasons = 0;
                RM_PROCESS_INFO[] info = null;
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    rc = RmGetList(h, out needed, ref count, info, ref reasons);
                    if (rc == 0) break;
                    if (rc != 234) throw new Exception("Windows refuse la question (code " + rc + ")");   // 234 : il faut plus de place
                    count = needed + 4;
                    info = new RM_PROCESS_INFO[count];
                }
                if (rc != 0 || info == null) return res;
                for (int i = 0; i < count; i++)
                {
                    var p = info[i];
                    var l = new Locker { Pid = p.Process.dwProcessId, Name = p.strAppName, Service = p.strServiceShortName, IsService = p.ApplicationType == RmService || !string.IsNullOrEmpty(p.strServiceShortName), IsExplorer = p.ApplicationType == RmExplorer };
                    Fill(l);
                    res.Add(l);
                }
            }
            finally { RmEndSession(h); }
            return res;
        }

        static void Fill(Locker l)
        {
            l.IsSelf = l.Pid == Process.GetCurrentProcess().Id;
            try
            {
                using (var pr = Process.GetProcessById(l.Pid))
                {
                    try { l.Exe = pr.MainModule.FileName; } catch { l.Exe = QueryName(l.Pid); }
                    if (string.IsNullOrEmpty(l.Name)) l.Name = pr.ProcessName;
                    if (string.Equals(pr.ProcessName, "explorer", StringComparison.OrdinalIgnoreCase)) l.IsExplorer = true;
                }
            }
            catch { }
            if (l.Exe != null)
                try
                {
                    var desc = FileVersionInfo.GetVersionInfo(l.Exe).FileDescription;
                    if (!string.IsNullOrWhiteSpace(desc) && (string.IsNullOrEmpty(l.Name) || l.Name.Equals(Path.GetFileNameWithoutExtension(l.Exe), StringComparison.OrdinalIgnoreCase))) l.Name = desc.Trim();
                }
                catch { }
            if (string.IsNullOrEmpty(l.Name)) l.Name = "Programme " + l.Pid;
        }

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        /// <summary>Chemin de l'exe même pour un programme lancé en administrateur (accès limité suffisant).</summary>
        static string QueryName(int pid)
        {
            var h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024); int n = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }

        /// <summary>Qui bloque ce fichier, ou quelque chose dans ce dossier ? (quelques dixièmes de seconde, plus pour un gros dossier)</summary>
        public static List<Locker> Find(string path, out int scanned)
        {
            scanned = 0;
            var res = new List<Locker>();
            if (File.Exists(path))
            {
                scanned = 1;
                res = Query(new[] { path });
            }
            else if (Directory.Exists(path))
            {
                var files = new List<string>();
                try { files.AddRange(EnumerateSafe(path).Take(20000)); } catch { }
                scanned = files.Count;
                res = Query(files);
                // un programme lancé depuis ce dossier le bloque aussi (son exe est « en cours d'utilisation »)
                var root = Path.GetFullPath(path).TrimEnd('\\') + "\\";
                foreach (var pr in Process.GetProcesses())
                {
                    try
                    {
                        if (res.Any(r => r.Pid == pr.Id)) continue;
                        string exe = null;
                        try { exe = pr.MainModule.FileName; } catch { exe = QueryName(pr.Id); }
                        if (exe != null && exe.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                        {
                            var l = new Locker { Pid = pr.Id, RunsFromInside = true, Why = "lancé depuis ce dossier" };
                            Fill(l); res.Add(l);
                        }
                    }
                    catch { }
                    finally { pr.Dispose(); }
                }
            }
            else throw new FileNotFoundException("introuvable : " + path);
            return res.GroupBy(r => r.Pid).Select(g => g.First()).OrderBy(r => r.IsService).ThenBy(r => r.Name).ToList();
        }

        static IEnumerable<string> EnumerateSafe(string dir)
        {
            var stack = new Stack<string>(); stack.Push(dir);
            while (stack.Count > 0)
            {
                var d = stack.Pop();
                string[] fs = null, ds = null;
                try { fs = Directory.GetFiles(d); } catch { }
                try { ds = Directory.GetDirectories(d); } catch { }
                if (fs != null) foreach (var f in fs) yield return f;
                if (ds != null) foreach (var s in ds) stack.Push(s);
            }
        }

        /// <summary>Demande au programme de se fermer comme si on cliquait sur la croix (il peut demander d'enregistrer). true s'il s'est fermé.</summary>
        public static bool AskClose(Locker l, int waitMs)
        {
            try
            {
                using (var pr = Process.GetProcessById(l.Pid))
                {
                    if (!pr.CloseMainWindow()) return false;
                    return pr.WaitForExit(waitMs);
                }
            }
            catch (ArgumentException) { return true; }   // déjà fermé
            catch { return false; }
        }

        /// <summary>Ferme de force (ce qui n'est pas enregistré est perdu). null si c'est fait, sinon la raison.</summary>
        public static string Kill(Locker l)
        {
            if (l.IsSelf) return "c'est MyDashboard lui-même";
            try
            {
                using (var pr = Process.GetProcessById(l.Pid))
                {
                    pr.Kill();
                    pr.WaitForExit(5000);
                    return null;
                }
            }
            catch (ArgumentException) { return null; }
            catch (System.ComponentModel.Win32Exception) { return Shell.IsAdmin ? "il est protégé par Windows : ferme-le toi-même, ou redémarre le PC" : "il est lancé en administrateur ou protégé par Windows : relance MyDashboard en administrateur pour le fermer, ou redémarre le PC"; }
            catch (Exception ex) { return ex.Message; }
        }
    }
}
