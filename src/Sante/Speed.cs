using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

namespace MyDashboard.SanteApp
{
    /// <summary>Un test de vitesse d'un disque (Mo/s, accès en ms).</summary>
    public class SpeedResult
    {
        public DateTime When;
        public string Serial = "", Model = "", Letter = "";
        public double Read, Write, Access;   // Mo/s, Mo/s, ms
        public int SizeMb;
    }

    /// <summary>
    /// « Vitesse des disques » : écrit un fichier de test (512 Mo de données au hasard) sans passer par le cache de Windows,
    /// le relit, puis lit des petits morceaux au hasard pour le temps d'accès. Le fichier s'efface tout seul à la fermeture.
    /// Chaque résultat est gardé pour voir si un disque ralentit avec le temps.
    /// </summary>
    public static class Speed
    {
        static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        static string FileOf { get { return Path.Combine(Health.Dir, "vitesse.json"); } }
        public const string TestName = "MyDashboard-test-vitesse.tmp";
        public static bool NoSave;

        public static List<SpeedResult> History()
        {
            try
            {
                if (!File.Exists(FileOf)) return new List<SpeedResult>();
                var l = new JavaScriptSerializer().Deserialize<List<SpeedResult>>(File.ReadAllText(FileOf)) ?? new List<SpeedResult>();
                foreach (var r in l) r.When = r.When.ToLocalTime();
                return l;
            }
            catch { return new List<SpeedResult>(); }
        }

        static void Save(SpeedResult r)
        {
            if (NoSave) return;
            try
            {
                var l = History(); l.Add(r);
                if (l.Count > 200) l = l.Skip(l.Count - 200).ToList();
                Directory.CreateDirectory(Health.Dir);
                File.WriteAllText(FileOf, new JavaScriptSerializer().Serialize(l));
            }
            catch { }
        }

        static string Key(DiskInfo d) { return d.Serial.Length > 0 ? d.Serial : d.Model; }

        public static SpeedResult Last(DiskInfo d, List<SpeedResult> h) { var k = Key(d); return h.Where(r => (r.Serial.Length > 0 ? r.Serial : r.Model) == k).OrderByDescending(r => r.When).FirstOrDefault(); }
        public static SpeedResult Best(DiskInfo d, List<SpeedResult> h, SpeedResult except) { var k = Key(d); return h.Where(r => r != except && (r.Serial.Length > 0 ? r.Serial : r.Model) == k).OrderByDescending(r => r.Read).FirstOrDefault(); }

        /// <summary>Vitesse normale en lecture et écriture suivie (Mo/s) pour ce genre de disque, mesurée comme ici (blocs de 8 Mo).</summary>
        public static void Expected(DiskInfo d, out double read, out double write, out string kind)
        {
            // seuils bas exprès : un disque très en dessous a un vrai souci ; un léger écart vient souvent d'un autre programme qui lit en même temps
            if (d.Media == "HDD") { read = 110; write = 100; kind = "un disque dur"; }
            else if (d.Bus == "NVMe") { read = 800; write = 450; kind = "un SSD NVMe"; }
            else if (d.Media == "SSD") { read = 380; write = 300; kind = "un SSD SATA"; }
            else { read = 0; write = 0; kind = "ce disque"; }
        }

        /// <summary>Avis sur un résultat : niveau 0 normal, 1 lent, 2 très lent, et la phrase à afficher.</summary>
        public static int Judge(DiskInfo d, SpeedResult r, SpeedResult best, out string text)
        {
            double er, ew; string kind;
            Expected(d, out er, out ew, out kind);
            int level = 0;
            var parts = new List<string>();
            if (er > 0)
            {
                double ratio = Math.Min(r.Read / er, r.Write / ew);
                if (ratio < 0.35) { level = 2; parts.Add("Très lent pour " + kind + " (on attend au moins " + Mb(er) + " en lecture)"); }
                else if (ratio < 0.6) { level = 1; parts.Add("Plus lent que la normale pour " + kind + " (on attend au moins " + Mb(er) + " en lecture)"); }
                else parts.Add("Vitesse normale pour " + kind);
            }
            if (best != null && best.Read > 0 && r.Read < best.Read * 0.7)
            {
                level = Math.Max(level, 1);
                parts.Add("plus lent qu'avant : " + Mb(best.Read) + " en lecture le " + best.When.ToString("d MMMM", Fr) + " (−" + Math.Round(100 - r.Read * 100 / best.Read) + " %)");
            }
            text = string.Join(" ; ", parts) + ".";
            if (text.Length > 1) text = char.ToUpper(text[0]) + text.Substring(1);
            return level;
        }

        public static string Mb(double v) { return v >= 1000 ? (v / 1000).ToString("0.0", Fr) + " Go/s" : Math.Round(v) + " Mo/s"; }
        public static string AccessText(double ms) { return ms < 1 ? ms.ToString("0.00", Fr) + " ms" : ms.ToString("0.#", Fr) + " ms"; }

        // ======================================================================= test

        /// <summary>Dossier où écrire le fichier de test sur ce lecteur (« D: »).</summary>
        public static string Folder(string letter)
        {
            var sys = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\');
            if (string.Equals(sys, letter, StringComparison.OrdinalIgnoreCase)) return Path.GetTempPath();
            return letter + "\\";
        }

        /// <summary>Lance le test (long : quelques secondes). progress(étape, 0..1). Renvoie null si annulé.</summary>
        public static SpeedResult Run(DiskInfo d, string letter, int sizeMb, Action<string, double> progress, Func<bool> cancelled)
        {
            var drive = new DriveInfo(letter);
            if (!drive.IsReady) throw new Exception("le lecteur " + letter + " n'est pas prêt");
            if (drive.AvailableFreeSpace < (long)sizeMb * 2 << 20) throw new Exception("pas assez de place libre sur " + letter + " (il faut " + sizeMb * 2 + " Mo)");
            string path = Path.Combine(Folder(letter), TestName);
            const int Block = 8 << 20;   // gros blocs : le pilote les découpe et les envoie en parallèle, comme une vraie copie
            IntPtr buf = VirtualAlloc(IntPtr.Zero, (UIntPtr)Block, 0x3000, 0x04);
            if (buf == IntPtr.Zero) throw new Exception("mémoire refusée");
            IntPtr h = new IntPtr(-1);
            try
            {
                // données au hasard (un SSD qui compresse ne doit pas tricher)
                var rnd = new Random(Environment.TickCount);
                var tmp = new byte[Block]; rnd.NextBytes(tmp);
                Marshal.Copy(tmp, 0, buf, Block);
                h = CreateFile(path, 0x80000000 | 0x40000000 | 0x00010000, 0, IntPtr.Zero, 2, 0x20000000 | 0x04000000 | 0x80, IntPtr.Zero);
                if (h == new IntPtr(-1)) throw new Win32Exception(Marshal.GetLastWin32Error(), "impossible de créer le fichier de test dans " + Path.GetDirectoryName(path));
                var r = new SpeedResult { When = DateTime.Now, Serial = d.Serial, Model = d.Model, Letter = letter, SizeMb = sizeMb };
                uint n;
                // ---- écriture
                var sw = Stopwatch.StartNew();
                int chunks = sizeMb / 8;
                for (int i = 0; i < chunks; i++)
                {
                    if (cancelled()) return null;
                    if (!WriteFile(h, buf, Block, out n, IntPtr.Zero) || n != Block) throw new Win32Exception(Marshal.GetLastWin32Error(), "écriture interrompue");
                    if ((i & 1) == 0) progress("Écriture", (double)i / chunks);
                }
                FlushFileBuffers(h);   // compte le temps que le disque met à vraiment tout poser
                r.Write = chunks * 8 / sw.Elapsed.TotalSeconds;
                // ---- lecture
                long pos;
                SetFilePointerEx(h, 0, out pos, 0);
                sw.Restart();
                for (int i = 0; i < chunks; i++)
                {
                    if (cancelled()) return null;
                    if (!ReadFile(h, buf, Block, out n, IntPtr.Zero) || n != Block) throw new Win32Exception(Marshal.GetLastWin32Error(), "lecture interrompue");
                    if ((i & 1) == 0) progress("Lecture", (double)i / chunks);
                }
                r.Read = chunks * 8 / sw.Elapsed.TotalSeconds;
                // ---- accès au hasard (4 Ko), 3 secondes
                long blocks4k = (long)sizeMb * 256;
                int count = 0;
                sw.Restart();
                while (sw.ElapsedMilliseconds < 3000)
                {
                    if (cancelled()) return null;
                    long off = (long)(rnd.NextDouble() * blocks4k) * 4096;
                    SetFilePointerEx(h, off, out pos, 0);
                    if (!ReadFile(h, buf, 4096, out n, IntPtr.Zero)) throw new Win32Exception(Marshal.GetLastWin32Error(), "lecture au hasard interrompue");
                    count++;
                    if ((count & 63) == 0) progress("Temps d'accès", sw.ElapsedMilliseconds / 3000.0);
                }
                r.Access = sw.Elapsed.TotalMilliseconds / Math.Max(1, count);
                progress("Fini", 1);
                Save(r);
                return r;
            }
            finally
            {
                if (h != new IntPtr(-1)) CloseHandle(h);   // FILE_FLAG_DELETE_ON_CLOSE : le fichier disparaît ici
                VirtualFree(buf, UIntPtr.Zero, 0x8000);
            }
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool WriteFile(IntPtr h, IntPtr buf, int len, out uint written, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadFile(IntPtr h, IntPtr buf, int len, out uint read, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFilePointerEx(IntPtr h, long dist, out long newPos, uint method);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool FlushFileBuffers(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr VirtualAlloc(IntPtr addr, UIntPtr size, uint type, uint protect);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool VirtualFree(IntPtr addr, UIntPtr size, uint type);
    }
}
