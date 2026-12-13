using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace MyDashboard.FormatageApp
{
    /// <summary>Un travail confié à MyDashboard relancé en administrateur.</summary>
    public class AdminTask
    {
        public string Kind = "";          // pilotes-export, wifi-export, pilotes-import, wifi-import, formater-volume, effacer-disque, cle-usb
        public string Dir = "", Letter = "", FileSystem = "NTFS", Label = "", Iso = "";
        public int Disk = -1;
        public bool AllowVirtual;
        public bool Drivers, Wifi;        // sauvegarde-admin / restauration-admin          // tests : disque virtuel accepté comme « clé »
        public long SplitMb = 3800;
        public long Fat32Mb = 32000;
    }

    /// <summary>Avancement écrit par le travail administrateur, lu par la page.</summary>
    public class AdminState
    {
        public string Step = "", Error, Result = "";
        public double Pct = -1;
        public bool Done;
        public int Count;
    }

    public static class Admin
    {
        public const string Flag = "--formatage-admin";
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyDashboard", "formatage"); } }

        // ================================================================ côté page

        /// <summary>Lance le travail en administrateur (Windows demande l'accord) et suit son avancement. Appelle « update » sur un fil de fond.</summary>
        public static Task<AdminState> RunElevated(AdminTask t, Action<AdminState> update, bool elevate = true)
        {
            Directory.CreateDirectory(Dir);
            string id = Guid.NewGuid().ToString("N").Substring(0, 8);
            string taskFile = Path.Combine(Dir, "travail-" + id + ".json"), stateFile = Path.Combine(Dir, "etat-" + id + ".json");
            // l'empreinte du travail part sur la ligne de commande : le fichier est dans un dossier modifiable,
            // il pourrait être réécrit pendant que la fenêtre d'accord de Windows est à l'écran
            var job = new UTF8Encoding(false).GetBytes(Json.Serialize(t));
            File.WriteAllBytes(taskFile, job);
            string print = Print(job);
            return Task.Run(() =>
            {
                Process p;
                try
                {
                    var psi = new ProcessStartInfo(Updater.ExePath, Flag + " \"" + taskFile + "\" \"" + stateFile + "\" " + print) { UseShellExecute = elevate, WindowStyle = ProcessWindowStyle.Hidden, CreateNoWindow = true };
                    if (elevate) psi.Verb = "runas";
                    p = Process.Start(psi);
                }
                catch (Win32Exception) { Cleanup(taskFile, stateFile); return new AdminState { Done = true, Error = "Autorisation de Windows refusée" }; }
                AdminState last = null;
                while (!p.HasExited)
                {
                    Thread.Sleep(400);
                    var s = ReadState(stateFile); if (s != null) { last = s; update(s); }
                }
                var fin = ReadState(stateFile) ?? last ?? new AdminState();
                fin.Done = true;
                if (fin.Error == null && p.ExitCode != 0) fin.Error = "Le travail s'est arrêté (code " + p.ExitCode + ")";
                Cleanup(taskFile, stateFile);
                update(fin);
                return fin;
            });
        }

        static void Cleanup(string a, string b) { try { File.Delete(a); } catch { } try { File.Delete(b); } catch { } }

        static AdminState ReadState(string f)
        {
            for (int i = 0; i < 3; i++)
            {
                try { if (!File.Exists(f)) return null; return Json.Deserialize<AdminState>(File.ReadAllText(f)); }
                catch { Thread.Sleep(50); }
            }
            return null;
        }

        // ================================================================ côté administrateur

        public static string Print(byte[] data)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
        }

        public static int Run(string[] args)
        {
            int i = Array.IndexOf(args, Flag);
            if (i < 0 || i + 3 >= args.Length) return 2;
            string stateFile = args[i + 2];
            var st = new AdminState();
            Action save = () => { try { File.WriteAllText(stateFile + ".tmp", Json.Serialize(st)); File.Copy(stateFile + ".tmp", stateFile, true); File.Delete(stateFile + ".tmp"); } catch { } };
            Action<string, double> step = (s, p) => { st.Step = s; st.Pct = p; save(); };
            try
            {
                var job = File.ReadAllBytes(args[i + 1]);
                if (!string.Equals(Print(job), args[i + 3], StringComparison.OrdinalIgnoreCase)) throw new Exception("le travail demandé a été modifié en route : rien n'a été fait");
                var t = Json.Deserialize<AdminTask>(Encoding.UTF8.GetString(job));
                switch (t.Kind)
                {
                    case "sauvegarde-admin":
                        if (t.Drivers)
                        {
                            step("Sauvegarde des pilotes…", -1);
                            var pd = Path.Combine(t.Dir, "pilotes"); Directory.CreateDirectory(pd);
                            Backup.Run("dism", "/online /export-driver /destination:\"" + pd + "\"", 1800000);
                            st.Count = Directory.GetFiles(pd, "*.inf", SearchOption.AllDirectories).Length;
                        }
                        if (t.Wifi)
                        {
                            step("Sauvegarde des réseaux Wi-Fi…", -1);
                            var wd = Path.Combine(t.Dir, "wifi"); Directory.CreateDirectory(wd);
                            Backup.Run("netsh", "wlan export profile key=clear folder=\"" + wd + "\"", 60000);
                            st.Result = Directory.GetFiles(wd, "*.xml").Length.ToString();
                        }
                        break;
                    case "restauration-admin":
                        if (t.Drivers && Directory.Exists(Path.Combine(t.Dir, "pilotes")))
                        {
                            step("Installation des pilotes (ça peut prendre quelques minutes)…", -1);
                            var o2 = Backup.Run("pnputil", "/add-driver \"" + Path.Combine(t.Dir, "pilotes", "*.inf") + "\" /subdirs /install", 3600000);
                            var m2 = Regex.Matches(o2, @"(?:Pilotes ajoutés|Added driver packages|Packages de pilotes ajoutés|Nombre total de pilotes ajoutés)\s*:\s*(\d+)", RegexOptions.IgnoreCase);
                            st.Count = m2.Count > 0 ? int.Parse(m2[m2.Count - 1].Groups[1].Value) : 0;
                        }
                        if (t.Wifi && Directory.Exists(Path.Combine(t.Dir, "wifi")))
                        {
                            step("Remise des réseaux Wi-Fi…", -1);
                            int w = 0;
                            // seuls les réseaux que Windows a vraiment repris sont comptés
                            foreach (var x in Directory.GetFiles(Path.Combine(t.Dir, "wifi"), "*.xml")) { Backup.Run("netsh", "wlan add profile filename=\"" + x + "\" user=all", 30000); if (Backup.LastCode == 0) w++; }
                            st.Result = w.ToString();
                        }
                        break;
                    case "pilotes-export":
                        step("Sauvegarde des pilotes…", -1);
                        Directory.CreateDirectory(t.Dir);
                        Backup.Run("dism", "/online /export-driver /destination:\"" + t.Dir.TrimEnd('\\') + "\"", 1800000);
                        st.Count = Directory.Exists(t.Dir) ? Directory.GetFiles(t.Dir, "*.inf", SearchOption.AllDirectories).Length : 0;
                        break;
                    case "wifi-export":
                        step("Sauvegarde des réseaux Wi-Fi…", -1);
                        Directory.CreateDirectory(t.Dir);
                        Backup.Run("netsh", "wlan export profile key=clear folder=\"" + t.Dir.TrimEnd('\\') + "\"", 60000);
                        st.Count = Directory.GetFiles(t.Dir, "*.xml").Length;
                        break;
                    case "pilotes-import":
                        step("Installation des pilotes…", -1);
                        var o = Backup.Run("pnputil", "/add-driver \"" + Path.Combine(t.Dir, "*.inf") + "\" /subdirs /install", 3600000);
                        var m = Regex.Matches(o, @"(?:Pilotes ajoutés|Added driver packages|Packages de pilotes ajoutés)\s*:\s*(\d+)", RegexOptions.IgnoreCase);
                        st.Count = m.Count > 0 ? int.Parse(m[m.Count - 1].Groups[1].Value) : Regex.Matches(o, @"(ajouté|added) successfully|ajouté avec succès", RegexOptions.IgnoreCase).Count;
                        st.Result = o.Length > 4000 ? o.Substring(o.Length - 4000) : o;
                        break;
                    case "wifi-import":
                        step("Remise des réseaux Wi-Fi…", -1);
                        foreach (var x in Directory.GetFiles(t.Dir, "*.xml"))
                        { Backup.Run("netsh", "wlan add profile filename=\"" + x + "\" user=all", 30000); if (Backup.LastCode == 0) st.Count++; }   // code de sortie : marche aussi sur un Windows en anglais
                        break;
                    case "formater-volume": DiskTools.FormatVolume(t, step); break;
                    case "effacer-disque": DiskTools.WipeDisk(t, step); break;
                    case "cle-usb": UsbKey.Make(t, step); st.Result = UsbKey.AdminResult ?? ""; break;
                    case "memoire-virtuelle": Unblock.MovePagefile(t, step); break;
                    default: throw new Exception("travail inconnu « " + t.Kind + " »");
                }
            }
            catch (Exception ex) { st.Error = ex.Message; }
            st.Done = true; st.Pct = 1;
            save();
            return st.Error == null ? 0 : 1;
        }
    }
}
