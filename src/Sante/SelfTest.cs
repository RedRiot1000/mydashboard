using System;
using System.IO;
using System.Linq;
using System.Text;

namespace MyDashboard.SanteApp
{
    /// <summary>--sante-test &lt;rapport&gt; : règles du verdict + lecture réelle sans droits admin (rien n'est enregistré).</summary>
    public static class SelfTest
    {
        public static void Run(string outFile)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            var t0 = DateTime.Now;
            try
            {
                Func<long[], DiskInfo> hdd = attrs =>
                {
                    var d = new DiskInfo { Model = "X", Media = "HDD", Smart = new SmartRaw { HasAta = true } };
                    for (int i = 0; i + 1 < attrs.Length; i += 2) d.Smart.Attrs.Add(new SmartAttr { Id = (int)attrs[i], Value = 100, Raw = attrs[i + 1] });
                    Health.Judge(d); return d;
                };
                check(hdd(new long[] { 5, 0, 197, 0, 198, 0, 199, 0 }).Level == 0, "Disque propre → en bonne santé");
                check(hdd(new long[] { 5, 4, 197, 0 }).Level == 1, "Quelques secteurs remplacés → à surveiller");
                check(hdd(new long[] { 5, 0, 197, 3 }).Level == 2, "Secteurs illisibles → va lâcher");
                check(hdd(new long[] { 5, 250 }).Level == 2, "Plus de 100 secteurs remplacés → va lâcher");
                var grow = new DiskInfo { Model = "X", Media = "HDD", Smart = new SmartRaw { HasAta = true }, Previous = new Snapshot { When = DateTime.Now.AddDays(-10), Realloc = 2 } };
                grow.Smart.Attrs.Add(new SmartAttr { Id = 5, Raw = 6 });
                Health.Judge(grow);
                check(grow.Level == 2 && grow.Facts.Any(f => f.Value.Contains("+4")), "Secteurs qui augmentent → va lâcher (« " + grow.Facts[0].Value + " »)");
                var cable = new DiskInfo { Model = "X", Media = "SSD", Smart = new SmartRaw { HasAta = true }, Previous = new Snapshot { When = DateTime.Now.AddDays(-5), Crc = 1 } };
                cable.Smart.Attrs.Add(new SmartAttr { Id = 199, Raw = 9 });
                Health.Judge(cable);
                check(cable.Level == 1 && cable.Advice.StartsWith("Change le câble"), "Erreurs de câble en hausse → conseil de changer le câble");
                var worn = new DiskInfo { Model = "X", Media = "SSD", Smart = new SmartRaw { HasAta = true } };
                worn.Smart.Attrs.Add(new SmartAttr { Id = 177, Value = 12 });
                Health.Judge(worn);
                check(Health.Life(worn) == 12 && worn.Level == 1, "SSD usé à 88 % → à surveiller");
                var nvme = new DiskInfo { Model = "X", Media = "SSD", Bus = "NVMe", Smart = new SmartRaw { HasCounters = true, Wear = 3, Temp = 41 } };
                Health.Judge(nvme);
                check(Health.Life(nvme) == 97 && nvme.Level == 0 && Health.Temp(nvme) == 41, "NVMe : vie 97 %, 41 °C, en bonne santé");
                var thr = new DiskInfo { Model = "X", Media = "HDD", Smart = new SmartRaw { HasAta = true } };
                thr.Smart.Attrs.Add(new SmartAttr { Id = 184, Value = 1, Thresh = 99, Raw = 786 });
                Health.Judge(thr);
                check(thr.Level == 2 && thr.Facts.Any(f => f.Label == "Seuil de panne dépassé"), "Attribut sous son seuil de panne (184 : 1 / 99) → va lâcher");
                var sata = new DiskInfo { Model = "X", Media = "SSD", Bus = "SATA", Smart = new SmartRaw { HasAta = true, HasCounters = true, Wear = 0 } };
                sata.Smart.Attrs.Add(new SmartAttr { Id = 177, Value = 92 });
                check(Health.Life(sata) == 92, "SSD SATA : vie lue dans ses attributs (92 %), pas dans le compteur Windows vide");
                var log = new DiskInfo { Model = "X", Media = "HDD", BadBlocks = 2 };
                Health.Judge(log);
                check(log.Level == 2, "Blocs défectueux dans le journal → va lâcher (même sans relevé détaillé)");
                var a188 = new DiskInfo { Model = "X", Smart = new SmartRaw { HasAta = true } };
                a188.Smart.Attrs.Add(new SmartAttr { Id = 188, Raw = 0x0003000200010005L });
                a188.Smart.Attrs.Add(new SmartAttr { Id = 194, Raw = 0x0016000F0024L });
                check(Health.Raw(a188, 188) == 5 && Health.Temp(a188) == 36, "Valeurs brutes Seagate décodées (188, température)");

                // ---- lecture réelle (sans droits admin)
                var t = DateTime.Now;
                var disks = Health.Load(false);
                check(disks.Count > 0, "Disques trouvés : " + disks.Count + " (" + (int)(DateTime.Now - t).TotalMilliseconds + " ms)");
                foreach (var d in disks)
                {
                    sb.AppendLine("(info) n°" + d.Index + " " + d.Name + " — " + d.Media + " " + d.Bus + ", " + Health.SizeText(d.Size) + ", Windows " + d.WinHealth
                        + ", journal : " + d.BadBlocks + " blocs, " + d.Paging + " lecture, " + d.Retries + " relances, " + d.Resets + " reset → " + d.Verdict
                        + (d.Smart != null ? " [relevé détaillé du " + d.SmartWhen.ToString("dd/MM HH:mm") + "]" : ""));
                    foreach (var f in d.Facts) sb.AppendLine("      " + f.Label + " : " + f.Value + (f.Tone > 0 ? "  (!" + f.Tone + ")" : ""));
                }
                var dd = disks.FirstOrDefault(x => x.Letters.Contains("D:"));
                if (dd != null) check(dd.Level == 2, "Le disque D: (qui lâche) est bien repéré : " + dd.Verdict);

                // ---- vitesse : avis
                string txt;
                var ssd = new DiskInfo { Model = "X", Media = "SSD", Bus = "SATA" };
                check(Speed.Judge(ssd, new SpeedResult { Read = 520, Write = 480 }, null, out txt) == 0 && txt.StartsWith("Vitesse normale pour un SSD SATA"), "SSD SATA à 520 Mo/s → normal");
                check(Speed.Judge(ssd, new SpeedResult { Read = 210, Write = 190 }, null, out txt) == 1, "SSD SATA à 210 Mo/s → plus lent que la normale");
                check(Speed.Judge(new DiskInfo { Media = "HDD" }, new SpeedResult { Read = 30, Write = 25 }, null, out txt) == 2, "Disque dur à 30 Mo/s → très lent");
                var old = new SpeedResult { When = DateTime.Now.AddDays(-30), Read = 500, Write = 450 };
                check(Speed.Judge(ssd, new SpeedResult { Read = 300, Write = 400 }, old, out txt) == 1 && txt.Contains("plus lent qu'avant") && txt.Contains("−40 %"), "Ralenti de 40 % depuis le dernier test → signalé (« " + txt + " »)");

                // ---- vitesse : vrais tests courts (64 Mo, rien n'est gardé)
                Speed.NoSave = true;
                foreach (var letter in new[] { "C:", "F:" })
                {
                    var disk = disks.FirstOrDefault(x => x.Letters.Contains(letter));
                    if (disk == null) continue;
                    var t1 = DateTime.Now;
                    var r = Speed.Run(disk, letter, 256, (st, p) => { }, () => false);
                    string why; Speed.Judge(disk, r, null, out why);
                    var leftover = Path.Combine(Speed.Folder(letter), Speed.TestName);
                    check(r != null && r.Read > 0 && r.Write > 0 && !File.Exists(leftover), letter + " " + disk.Model + " : lecture " + Speed.Mb(r.Read) + ", écriture " + Speed.Mb(r.Write) + ", accès " + Speed.AccessText(r.Access)
                        + " (" + (int)(DateTime.Now - t1).TotalSeconds + " s, fichier de test effacé) → " + why);
                }
                var none = Speed.Run(disks[0], "C:", 64, (st, p) => { }, () => true);
                check(none == null && !File.Exists(Path.Combine(Speed.Folder("C:"), Speed.TestName)), "Test arrêté → rien de gardé, fichier effacé");
            }
            catch (Exception ex) { ko++; sb.AppendLine("EXCEPTION " + ex); }
            sb.AppendLine("Durée : " + (int)(DateTime.Now - t0).TotalMilliseconds + " ms");
            File.WriteAllText(outFile, ok + " OK, " + ko + " échec(s)\r\n\r\n" + sb, new UTF8Encoding(false));
        }
    }
}
