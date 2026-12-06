using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace MyDashboard.FormatageApp
{
    /// <summary>
    /// --formatage-test &lt;rapport&gt; &lt;dossier&gt; [--admin] : garde-fous sur les vrais disques (lecture seule), applis, copie, sauvegarde.
    /// Avec --admin (lancé en administrateur) : formatage, effacement et clé USB sur un DISQUE VIRTUEL créé pour l'occasion, puis supprimé.
    /// </summary>
    public static class SelfTest
    {
        public static void Run(string outFile, string dir, bool admin)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            Directory.CreateDirectory(dir);
            try
            {
                // ---- garde-fous sur les vrais disques (rien n'est modifié)
                var disks = Disks.Read(); var pf = Disks.PagefileLetters();
                foreach (var d in disks)
                    sb.AppendLine("(info) disque " + d.Number + " " + d.Name + " [" + d.BusText + ", " + Disks.Gb(d.Size) + (d.Boot ? ", Windows" : "") + (d.System ? ", DÉMARRAGE" : "") + "] : " + string.Join(" ", d.Volumes.Select(v => (v.Letter.Length > 0 ? v.Letter : "-") + (v.Esp ? "(EFI)" : "")))
                        + " → effacer : " + (Disks.WhyNotDisk(d, pf) ?? "possible") + " ; " + string.Join(" ; ", d.Volumes.Where(v => v.Letter.Length > 0).Select(v => v.Letter + " : " + (Disks.WhyNotVolume(d, v, pf) ?? "formatable"))));
                var sysDisk = disks.First(d => d.Volumes.Any(v => v.Letter == Disks.SystemLetter));
                check(Disks.WhyNotDisk(sysDisk, pf) != null && Disks.WhyNotVolume(sysDisk, sysDisk.Volumes.First(v => v.Letter == Disks.SystemLetter), pf) != null, "Disque et lecteur de Windows (" + Disks.SystemLetter + ") bloqués");
                var esp = disks.FirstOrDefault(d => d.System);
                if (esp != null) check(Disks.WhyNotDisk(esp, pf) != null, "Disque du démarrage (n° " + esp.Number + ", " + esp.Name + ") bloqué en entier : « " + Disks.WhyNotDisk(esp, pf) + " »");
                var me = Path.GetPathRoot(Updater.ExePath).TrimEnd('\\').ToUpperInvariant();
                var meDisk = disks.FirstOrDefault(d => d.Volumes.Any(v => v.Letter == me));
                if (meDisk != null) check(Disks.WhyNotVolume(meDisk, meDisk.Volumes.First(v => v.Letter == me), pf) != null, "Lecteur de MyDashboard (" + me + ") bloqué");

                // ---- débloquer : mémoire virtuelle (calcul seulement, rien n'est écrit)
                var pg1 = Unblock.WithoutLetter(new[] { @"D:\pagefile.sys 0 0" }, "D:", "C:");
                check(pg1.Length == 1 && pg1[0] == @"C:\pagefile.sys 0 0", "Mémoire virtuelle seule sur D: → remise sur C: (« " + string.Join(" | ", pg1) + " »)");
                var pg2 = Unblock.WithoutLetter(new[] { @"C:\pagefile.sys 0 0", @"d:\pagefile.sys 4096 8192" }, "D:", "C:");
                check(pg2.Length == 1 && pg2[0].StartsWith("C:"), "C: et D: → seulement C: gardé");
                var pg3 = Unblock.WithoutLetter(new[] { @"?:\pagefile.sys" }, "D:", "C:");
                check(pg3.Length == 1 && pg3[0] == @"?:\pagefile.sys", "« Gérée par Windows » laissée telle quelle");
                check(Unblock.HomeExe.StartsWith(Disks.SystemLetter, StringComparison.OrdinalIgnoreCase) && Unblock.HomeExe.EndsWith(@"Programs\MyDashboard\MyDashboard.exe"), "Copie de MyDashboard prévue dans " + Unblock.HomeExe);
                sb.AppendLine("(info) mémoire virtuelle réglée : " + string.Join(" | ", Unblock.PagingFiles()) + " ; utilisée sur : " + string.Join(" ", pf));
                check(Disks.UsbKeys(disks).All(d => d.Usb && !d.Boot && !d.System), "Clés USB proposées : " + Disks.UsbKeys(disks).Count + " (jamais un disque interne)");

                // ---- applis
                var t = DateTime.Now;
                List<AppItem> apps; List<string> manual;
                Backup.Apps(out apps, out manual);
                check(apps.Count >= 10, apps.Count + " applis réinstallables, " + manual.Count + " à la main (" + (int)(DateTime.Now - t).TotalSeconds + " s)");
                check(apps.Count(a => a.Name != a.Id) >= apps.Count / 2, "Noms lisibles trouvés : " + string.Join(", ", apps.Where(a => a.Name != a.Id).Take(6).Select(a => a.Name + " [" + a.Id + "]")));
                sb.AppendLine("(info) à la main : " + string.Join(" · ", manual));
                var det = Backup.Details(manual);
                foreach (var k in new[] { "steam", "pilote", "appli" }) sb.AppendLine("(info) " + k + " : " + string.Join(" · ", det.Where(x => x.Kind == k).Select(x => x.Name + (x.SteamId > 0 ? " [" + x.SteamId + "]" : "") + (x.Url.Length > 0 ? " <" + x.Url + ">" : ""))));
                var tw = DateTime.Now;
                var found = Backup.FindAll(det);
                sb.AppendLine("(info) retrouvées dans winget par leur nom : " + string.Join(" · ", found.Select(k => k.Key + " → " + k.Value.Id)));
                check(found.Count > 0 && found.Values.All(x => x.Id.Contains(".")), found.Count + " applis « à la main » retrouvées dans le catalogue par leur nom (" + (int)(DateTime.Now - tw).TotalSeconds + " s)");
                check(Backup.CleanName("Opera GX Stable 140.0.6074.73") == "Opera GX Stable" && Backup.CleanName("Wondershare Filmora 16(Build 16.0.12.22388)") == "Wondershare Filmora 16" && Backup.CleanName("CertsUpdater version 1.5") == "CertsUpdater", "Noms nettoyés des numéros de version");
                check(det.Count == manual.Count && det.Count(x => x.Kind == "steam") > 0, "Applis à la main reconnues : " + det.Count(x => x.Kind == "steam") + " jeux Steam, " + det.Count(x => x.Kind == "pilote") + " pilotes, " + det.Count(x => x.Url.Length > 0) + " avec un site");
                check(Restore.InstallArgs(new AppItem { Id = "Valve.Steam" }).Contains("--id \"Valve.Steam\" --exact --source winget --silent"), "Commande de réinstallation (silencieuse, id exact)");
                check(Backup.DriverCount() > 0, "Pilotes ajoutés comptés : " + Backup.DriverCount());

                // ---- dossiers personnels
                var pfs = Backup.PersonalFolders();
                check(pfs.Count >= 5, "Dossiers personnels : " + string.Join(", ", pfs.Select(f => f.Title + (f.Disabled ? " (" + f.Detail + ")" : ""))));

                var oth = Backup.OtherFolders();
                foreach (var o in oth) { long ob; int on; long ol; Backup.Measure(o.Path, out ob, out on, out ol); sb.AppendLine("(info) aussi effacé : [" + o.Group + "] " + o.Title + " · " + o.Path + " · " + Disks.Gb(ob) + ", " + on + " fichiers, plus gros " + Disks.Gb(ol) + (o.On ? "" : " (décoché)")); }
                check(!oth.Any(o => o.Path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase) || o.Title == "AppData" || o.Title == "Program Files"), "Dossiers « aussi effacés » : " + oth.Count + " (rien de Windows ni AppData en entier)");

                // ---- copie (reprise, garder le plus récent)
                // réglages de MyDashboard : copie (jamais de restauration ici : elle écraserait les vrais réglages)
                {
                    var dd = Path.Combine(dir, "dash"); if (Directory.Exists(dd)) Directory.Delete(dd, true);
                    int dfiles; long dbytes = DashData.Size(out dfiles);
                    int copied = DashData.Save(dd);
                    var droot = Path.Combine(dd, DashData.Folder);
                    check(copied == dfiles && File.Exists(Path.Combine(droot, "reglages", "reglages.json")), "Réglages MyDashboard copiés : " + copied + " fichiers, " + (dbytes / 1024) + " Ko");
                    check(!Directory.Exists(Path.Combine(droot, "donnees", "ffmpeg")) && !File.Exists(Path.Combine(droot, "reglages", "erreurs.log")), "ffmpeg et le journal d'erreurs laissés de côté");
                    var sec = Path.Combine(droot, "secrets.json");
                    int ids = MasqueApp.Store.LoadIdentities().Count;
                    check(ids == 0 || (File.Exists(sec) && File.ReadAllText(sec).Contains("\"Masque\"")), "Identités Masque (" + ids + ") mises à part, lisibles sur un Windows neuf");
                    check(DashData.Present(dd), "Sauvegarde des réglages reconnue");
                }
                var src = Path.Combine(dir, "source"); var dst = Path.Combine(dir, "copie");
                foreach (var x in new[] { src, dst }) if (Directory.Exists(x)) Directory.Delete(x, true);
                Directory.CreateDirectory(Path.Combine(src, "sous", "dossier"));
                var rnd = new Random(5);
                var big = new byte[3 << 20]; rnd.NextBytes(big);
                File.WriteAllBytes(Path.Combine(src, "gros.bin"), big);
                File.WriteAllText(Path.Combine(src, "sous", "dossier", "été.txt"), "bonjour");
                File.WriteAllText(Path.Combine(src, "note.txt"), "version sauvegarde");
                var failed = Backup.CopyTree(src, dst, (a, b) => { }, () => false);
                check(failed.Count == 0 && File.ReadAllBytes(Path.Combine(dst, "gros.bin")).SequenceEqual(big) && File.ReadAllText(Path.Combine(dst, "sous", "dossier", "été.txt")) == "bonjour", "Copie d'un dossier (sous-dossiers, accents) identique");
                var stamp = File.GetLastWriteTimeUtc(Path.Combine(dst, "gros.bin"));
                long seen = 0;
                Backup.CopyTree(src, dst, (a, b) => seen = a, () => false);
                check(File.GetLastWriteTimeUtc(Path.Combine(dst, "gros.bin")) == stamp && !Directory.GetFiles(dst, "*.copie-en-cours", SearchOption.AllDirectories).Any(), "Relancer la copie saute les fichiers déjà copiés");
                // restauration : un fichier plus récent sur place est gardé, un plus ancien reçoit la copie à côté
                File.WriteAllText(Path.Combine(dst, "note.txt"), "modifié après"); File.SetLastWriteTimeUtc(Path.Combine(dst, "note.txt"), DateTime.UtcNow.AddDays(1));
                Backup.CopyTree(src, dst, (a, b) => { }, () => false, true);
                check(File.ReadAllText(Path.Combine(dst, "note.txt")) == "modifié après" && !File.Exists(Path.Combine(dst, "note (sauvegarde).txt")), "Remise en place : la version plus récente déjà là est gardée");
                File.SetLastWriteTimeUtc(Path.Combine(dst, "note.txt"), DateTime.UtcNow.AddDays(-30));
                Backup.CopyTree(src, dst, (a, b) => { }, () => false, true);
                check(File.ReadAllText(Path.Combine(dst, "note.txt")) == "modifié après" && File.ReadAllText(Path.Combine(dst, "note (sauvegarde).txt")) == "version sauvegarde", "Remise en place : rien d'écrasé, la sauvegarde arrive à côté « (sauvegarde) »");

                // ---- sauvegarde complète (dans le dossier de test) et relecture
                var root = Path.Combine(dir, "racine"); if (Directory.Exists(root)) Directory.Delete(root, true); Directory.CreateDirectory(root);
                var m = new Manifest { When = DateTime.Now, Pc = Environment.MachineName, Windows = "test", Dir = Backup.NewDir(root), Apps = apps, Manual = manual };
                m.Folders.Add(new FolderItem { Key = "documents", Name = "Documents", Source = src, Saved = "Dossiers\\Documents", Bytes = big.Length, Files = 3 });
                Backup.Save(m);
                var back = Backup.Find(new[] { root });
                check(back.Count == 1 && back[0].Apps.Count == apps.Count && back[0].Folders[0].Key == "documents" && Math.Abs((back[0].When - m.When).TotalSeconds) < 2, "Sauvegarde retrouvée à la racine d'un disque, relue à l'identique (heure locale)");
                check(File.ReadAllText(Path.Combine(m.Dir, "LISEZ-MOI.txt")).Contains("APRÈS LE FORMATAGE"), "LISEZ-MOI écrit");
                check(Restore.TargetOf(back[0].Folders[0]) == Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Documents remis dans les Documents de ce PC");
                Directory.Delete(root, true); Directory.Delete(src, true); Directory.Delete(dst, true);

                if (admin) AdminPart(dir, check, sb);
            }
            catch (Exception ex) { ko++; sb.AppendLine("EXCEPTION " + ex); }
            File.WriteAllText(outFile, ok + " OK, " + ko + " échec(s)\r\n\r\n" + sb, new UTF8Encoding(false));
        }

        // ======================================================================= en administrateur, sur un disque virtuel

        static void AdminPart(string dir, Action<bool, string> check, StringBuilder sb)
        {
            string vhd = Path.Combine(dir, "disque-test-mydashboard.vhdx");
            if (File.Exists(vhd)) { try { DiskTools.Diskpart("select vdisk file=\"" + vhd + "\"\r\ndetach vdisk noerr\r\nexit\r\n"); } catch { } File.Delete(vhd); }
            var before = Disks.Read().Select(d => d.Number).ToList();
            DiskTools.Diskpart("create vdisk file=\"" + vhd + "\" maximum=1200 type=expandable\r\nselect vdisk file=\"" + vhd + "\"\r\nattach vdisk\r\nconvert gpt\r\ncreate partition primary\r\nformat fs=ntfs label=\"AVANT\" quick\r\nassign\r\nexit\r\n");
            try
            {
                var all = Disks.Read();
                var news = all.Where(d => !before.Contains(d.Number)).ToList();
                check(news.Count == 1 && news[0].Bus == 15, "Disque virtuel de test créé (n° " + (news.Count > 0 ? news[0].Number.ToString() : "?") + ", 1,2 Go)");
                if (news.Count != 1 || news[0].Bus != 15) return;
                var vd = news[0];
                var letter = vd.Volumes.First(v => v.Letter.Length > 0).Letter;
                Action<string, double> step = (s, p) => { };

                // formatage d'un lecteur
                DiskTools.FormatVolume(new AdminTask { Letter = letter, FileSystem = "exFAT", Label = "Essai été" }, step);
                var v1 = Disks.Read().First(d => d.Number == vd.Number).Volumes.First(v => v.Letter.Length > 0);
                check(v1.FileSystem == "exFAT" && v1.Label == "Essai t", "Formater " + letter + " en exFAT (nom nettoyé : « " + v1.Label + " »)");
                // refus sur les vrais disques, même en administrateur
                bool refused = false;
                try { DiskTools.FormatVolume(new AdminTask { Letter = Disks.SystemLetter, FileSystem = "NTFS" }, step); } catch (Exception ex) { refused = ex.Message.StartsWith("refusé"); }
                check(refused, "Formater " + Disks.SystemLetter + " refusé même en administrateur");
                var espDisk = Disks.Read().FirstOrDefault(d => d.System);
                refused = espDisk == null;
                if (espDisk != null) try { DiskTools.WipeDisk(new AdminTask { Disk = espDisk.Number, FileSystem = "NTFS" }, step); } catch (Exception ex) { refused = ex.Message.StartsWith("refusé"); }
                check(refused, "Effacer le disque du démarrage refusé même en administrateur");
                refused = false;
                try { UsbKey.Make(new AdminTask { Disk = Disks.Read().First(d => d.Boot).Number, Iso = vhd }, step); } catch (Exception ex) { refused = ex.Message.StartsWith("refusé"); }
                check(refused, "Clé USB sur le disque de Windows refusée");

                // effacer tout le disque virtuel
                DiskTools.WipeDisk(new AdminTask { Disk = vd.Number, FileSystem = "NTFS", Label = "Propre" }, step);
                var d2 = Disks.Read().First(d => d.Number == vd.Number);
                check(d2.Style == 2 && d2.Volumes.Count(v => v.Letter.Length > 0) == 1 && d2.Volumes.First(v => v.Letter.Length > 0).FileSystem == "NTFS", "Effacer tout le disque virtuel → une seule partition NTFS");

                // clé d'installation à partir d'un faux ISO (install.wim découpé)
                string isoDir = Path.Combine(dir, "iso"); if (Directory.Exists(isoDir)) Directory.Delete(isoDir, true);
                Directory.CreateDirectory(Path.Combine(isoDir, "efi", "boot")); Directory.CreateDirectory(Path.Combine(isoDir, "sources"));
                File.WriteAllText(Path.Combine(isoDir, "efi", "boot", "bootx64.efi"), "faux");
                File.WriteAllText(Path.Combine(isoDir, "setup.exe"), "faux");
                string cap = Path.Combine(dir, "capture"); if (Directory.Exists(cap)) Directory.Delete(cap, true); Directory.CreateDirectory(cap);
                var rnd = new Random(9);
                for (int i = 0; i < 4; i++) { var b = new byte[1500000]; rnd.NextBytes(b); File.WriteAllBytes(Path.Combine(cap, "f" + i + ".bin"), b); }
                Backup.Run("dism", "/Capture-Image /ImageFile:\"" + Path.Combine(isoDir, "sources", "install.wim") + "\" /CaptureDir:\"" + cap + "\" /Name:test /Compress:none", 300000);
                check(File.Exists(Path.Combine(isoDir, "sources", "install.wim")), "Faux install.wim fabriqué (" + new FileInfo(Path.Combine(isoDir, "sources", "install.wim")).Length / 1000 + " Ko)");
                string iso = Path.Combine(dir, "faux-windows.iso");
                MakeIso(isoDir, iso);
                check(File.Exists(iso), "Faux ISO fabriqué");
                var t = DateTime.Now; double lastPct = 0; int steps = 0;
                UsbKey.Make(new AdminTask { Disk = vd.Number, Iso = iso, AllowVirtual = true, SplitMb = 2, Fat32Mb = 1100 }, (s, p) => { steps++; if (p > lastPct) lastPct = p; });
                var key = UsbKey.AdminResult;
                var d3 = Disks.Read().First(d => d.Number == vd.Number);
                var kv = d3.Volumes.FirstOrDefault(v => v.Letter == key);
                check(kv != null && kv.FileSystem == "FAT32" && d3.Style == 1, "Clé : FAT32 sur table MBR (" + key + ")");
                check(File.Exists(key + @"\efi\boot\bootx64.efi") && File.Exists(key + @"\setup.exe") && !File.Exists(key + @"\sources\install.wim"), "Fichiers de l'ISO copiés, install.wim pas copié tel quel");
                var swm = Directory.GetFiles(key + @"\sources", "install*.swm");
                check(swm.Length >= 2, "install.wim découpé en " + swm.Length + " morceaux (" + string.Join(", ", swm.Select(Path.GetFileName)) + ")");
                check(lastPct >= 0.97 && (DateTime.Now - t).TotalSeconds < 300, "Avancement suivi jusqu'au bout (" + (int)(DateTime.Now - t).TotalSeconds + " s)");
                var still = Backup.Run("powershell", "-NoProfile -Command \"(Get-DiskImage -ImagePath '" + iso + "').Attached\"", 30000);
                check(still.Contains("False"), "ISO refermé après la copie");
                Directory.Delete(isoDir, true); Directory.Delete(cap, true); File.Delete(iso);
            }
            finally
            {
                try { DiskTools.Diskpart("select vdisk file=\"" + vhd + "\"\r\ndetach vdisk\r\nexit\r\n"); } catch { }
                try { File.Delete(vhd); } catch { }
                check(!File.Exists(vhd), "Disque virtuel de test détaché et supprimé");
            }

            // pilotes : sauvegarde réelle dans le dossier de test, puis effacée
            string pd = Path.Combine(dir, "pilotes-test"); if (Directory.Exists(pd)) Directory.Delete(pd, true);
            var t2 = DateTime.Now;
            Backup.Run("dism", "/online /export-driver /destination:\"" + pd + "\"", 1800000);
            int infs = Directory.Exists(pd) ? Directory.GetFiles(pd, "*.inf", SearchOption.AllDirectories).Length : 0;
            long size = Directory.Exists(pd) ? Directory.GetFiles(pd, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) : 0;
            check(infs > 0, "Sauvegarde des pilotes : " + infs + " pilotes, " + Disks.Gb(size) + " en " + (int)(DateTime.Now - t2).TotalSeconds + " s");
            if (Directory.Exists(pd)) Directory.Delete(pd, true);
        }

        /// <summary>Fabrique un ISO avec le service de gravure de Windows (IMAPI2).</summary>
        static void MakeIso(string folder, string iso)
        {
            dynamic fsi = Activator.CreateInstance(Type.GetTypeFromProgID("IMAPI2FS.MsftFileSystemImage"));
            fsi.FileSystemsToCreate = 4 | 2 | 1;   // UDF + Joliet + ISO9660
            fsi.VolumeName = "FAUX_WIN";
            fsi.Root.AddTree(folder, false);
            dynamic res = fsi.CreateResultImage();
            var stream = (IStream)res.ImageStream;
            using (var fs = File.Create(iso))
            {
                var buf = new byte[1 << 16];
                IntPtr pRead = Marshal.AllocHGlobal(sizeof(int));
                try
                {
                    while (true)
                    {
                        stream.Read(buf, buf.Length, pRead);
                        int n = Marshal.ReadInt32(pRead);
                        if (n <= 0) break;
                        fs.Write(buf, 0, n);
                    }
                }
                finally { Marshal.FreeHGlobal(pRead); }
            }
        }
    }
}
