using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace MyDashboard
{
    /// <summary>--emporter-test rapport dossier : réglages à emporter, sur des dossiers de test (jamais les vrais).</summary>
    public static class CarryTest
    {
        public static void Run(string report, string dir)
        {
            var sb = new StringBuilder(); int ok = 0, n = 0;
            Action<bool, string> check = (c, name) => { n++; if (c) ok++; sb.AppendLine((c ? "OK    " : "ÉCHEC ") + name); };
            string oldR = Carry.Roaming, oldL = Carry.Local;
            try
            {
                if (!Path.GetFileName(dir.TrimEnd('\\', '/')).ToLowerInvariant().Contains("test")) throw new Exception("le dossier doit contenir « test » dans son nom");
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                var enc = new UTF8Encoding(false);
                Action<string, string> put = (p, text) => { Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllText(p, text, enc); };
                var js = new JavaScriptSerializer();

                // le PC de départ
                string r = Path.Combine(dir, "pc1", "roaming"), l = Path.Combine(dir, "pc1", "local");
                Carry.Roaming = r; Carry.Local = l;
                put(Path.Combine(r, "reglages.json"), "{\"Style\":\"neon\",\"Width\":1234,\"Left\":5,\"Top\":6,\"Hidden\":[\"garage\"],\"Welcome\":false,\"LastSeenVersion\":\"0.9.3\"}");
                put(Path.Combine(r, "reglages.json.bak"), "{\"Style\":\"vieux\"}");
                put(Path.Combine(r, "raccourcis.json"), "{\"a\":1}");
                put(Path.Combine(r, "regie", "config.json"), "{\"ClientId\":\"123\",\"ClientSecretEnc\":\"SECRETDPAPI\",\"RefreshTokenEnc\":\"JETONDPAPI\",\"Theme\":\"nuit\"}");
                put(Path.Combine(l, "automate", "regles.json"), "{\"regles\":[1,2,3]}");
                put(Path.Combine(r, "notes", "a.json"), "{\"t\":\"Ma note\"}");
                Directory.CreateDirectory(Path.Combine(r, "notes", "images"));
                File.WriteAllBytes(Path.Combine(r, "notes", "images", "b.png"), new byte[] { 0x89, 0x50, 0x4E, 0x47, 0, 1, 2, 255 });
                put(Path.Combine(r, "masque", "identites.dat"), "IDENTITES");
                put(Path.Combine(r, "Coffre", "coffre.dat"), "COFFRE");

                var av = Carry.Available().Select(p => p.Id).ToList();
                check(av.SequenceEqual(new[] { "base", "regie", "automate", "notes" }), "Seules les parties qui ont des réglages sont proposées : " + string.Join(", ", av));

                string file = Path.Combine(dir, "MyDashboard-reglages" + Carry.Ext);
                int count = Carry.Export(file, av);
                string raw = File.ReadAllText(file);
                var pack = Carry.Read(file);
                check(count == 6 && pack.Files.Count == 6, "Export : 6 fichiers (réglages, raccourcis, Régie, Automate, 2 notes)");
                string all = string.Join("|", pack.Files.Select(f => Encoding.UTF8.GetString(f.Value)));
                check(!all.Contains("SECRETDPAPI") && !all.Contains("JETONDPAPI") && !raw.Contains("SECRET"), "Aucun secret de la Régie dans le fichier");
                check(!pack.Files.Keys.Any(k => k.Contains("masque") || k.Contains("Coffre") || k.EndsWith(".bak")), "Ni le Coffre-fort, ni Masque, ni les copies de secours");
                var st = js.DeserializeObject(Encoding.UTF8.GetString(pack.Files["r/reglages.json"])) as Dictionary<string, object>;
                check(st != null && (string)st["Style"] == "neon" && !st.ContainsKey("Width") && !st.ContainsKey("Left") && !st.ContainsKey("LastSeenVersion"), "Le style part, pas la place de la fenêtre");
                check(pack.Present.Select(p => p.Id).SequenceEqual(av) && (DateTime.Now - pack.Made.ToLocalTime()).TotalMinutes < 5 && pack.Version == AppInfo.Version, "Relu : parties, date et version");

                // un fichier piégé : chemins qui sortent du dossier, fichiers jamais prévus
                var d = js.DeserializeObject(raw) as Dictionary<string, object>;
                var files = (Dictionary<string, object>)d["files"];
                files["r/../../piege.txt"] = Convert.ToBase64String(enc.GetBytes("x"));
                files["r/notes/../../piege2.txt"] = Convert.ToBase64String(enc.GetBytes("x"));
                files["r/masque/identites.dat"] = Convert.ToBase64String(enc.GetBytes("x"));
                files["c/Windows/x.txt"] = Convert.ToBase64String(enc.GetBytes("x"));
                string bad = Path.Combine(dir, "piege" + Carry.Ext);
                File.WriteAllText(bad, js.Serialize(d), enc);
                var bp = Carry.Read(bad);
                check(bp.Files.Count == 6, "Fichier piégé : ce qui sort des dossiers de MyDashboard ou n'est pas prévu est ignoré");
                string notOne = Path.Combine(dir, "autre.mydashboard");
                File.WriteAllText(notOne, "{\"bonjour\":1}", enc);
                string msg = null; try { Carry.Read(notOne); } catch (IOException ex) { msg = ex.Message; }
                check(msg != null && msg.Contains("pas un fichier de réglages"), "Un autre fichier : message clair, rien de remis");

                // l'autre PC, qui a déjà sa fenêtre et sa connexion Discord
                string r2 = Path.Combine(dir, "pc2", "roaming"), l2 = Path.Combine(dir, "pc2", "local");
                Carry.Roaming = r2; Carry.Local = l2;
                put(Path.Combine(r2, "reglages.json"), "{\"Style\":\"\",\"Width\":800,\"Left\":10,\"Top\":20,\"Hidden\":[]}");
                put(Path.Combine(r2, "regie", "config.json"), "{\"ClientId\":\"999\",\"ClientSecretEnc\":\"MONSECRET\",\"RefreshTokenEnc\":\"MONJETON\",\"Theme\":\"jour\"}");
                int done = Carry.Import(bp, new[] { "base", "regie", "notes" });
                check(done == 5 && !File.Exists(Path.Combine(r2, "..", "piege.txt")) && !File.Exists(Path.Combine(dir, "piege.txt")) && !Directory.Exists(Path.Combine(r2, "masque")), "Import : 5 fichiers remis, rien du piège écrit");
                var s2 = Settings.Load(Path.Combine(r2, "reglages.json"));
                check(s2.Style == "neon" && s2.Width == 800 && s2.Left == 10 && s2.Hidden.Contains("garage") && !s2.Welcome, "Style et outils repris, fenêtre de ce PC gardée, pas d'accueil");
                var rc = js.DeserializeObject(File.ReadAllText(Path.Combine(r2, "regie", "config.json"))) as Dictionary<string, object>;
                check((string)rc["Theme"] == "nuit" && (string)rc["ClientSecretEnc"] == "MONSECRET" && (string)rc["RefreshTokenEnc"] == "MONJETON", "Régie reprise, sa connexion Discord d'ici gardée");
                check(File.ReadAllBytes(Path.Combine(r2, "notes", "images", "b.png")).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0, 1, 2, 255 }), "Notes reprises à l'octet près, sous-dossier compris");
                check(File.Exists(Path.Combine(r2, "reglages.json.bak")) && File.ReadAllText(Path.Combine(r2, "reglages.json.bak")).Contains("800"), "L'ancien fichier est gardé en copie de secours");
                check(!File.Exists(Path.Combine(l2, "automate", "regles.json")), "Une partie décochée (Automate) n'est pas touchée");

                // remise au prochain lancement
                Carry.Schedule(bp, new[] { "automate" });
                check(File.Exists(Carry.PendingFile), "« Remettre et redémarrer » : la demande attend le prochain lancement");
                Carry.JustApplied = 0; Carry.ApplyPending();
                check(Carry.JustApplied == 1 && File.Exists(Path.Combine(l2, "automate", "regles.json")) && !File.Exists(Carry.PendingFile), "Au lancement suivant : remis, puis la demande est effacée");
                Carry.JustApplied = 0; Carry.ApplyPending();
                check(Carry.JustApplied == 0, "Rien à remettre ensuite");
            }
            catch (Exception ex) { check(false, "EXCEPTION " + ex); }
            finally { Carry.Roaming = oldR; Carry.Local = oldL; }
            sb.AppendLine(ok + "/" + n);
            File.WriteAllText(report, sb.ToString(), new UTF8Encoding(true));
        }
    }
}
