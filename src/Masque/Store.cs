using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace MyDashboard.MasqueApp
{
    public static class MasqueInfo
    {
        public const string Version = MyDashboard.AppInfo.Version;
        public static readonly string Dir = Path.Combine(MyDashboard.AppInfo.Dir, "masque");
        static readonly string OldDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Masque");

        /// <summary>Première ouverture : reprend les identités et réglages de l'ancien logiciel Masque (copie ; même
        /// chiffrement DPAPI, même utilisateur Windows, donc lisibles tels quels). L'original reste intact.</summary>
        public static void MigrateFromStandalone()
        {
            try
            {
                if (Directory.Exists(Dir) || !Directory.Exists(OldDir)) return;
                Directory.CreateDirectory(Dir);
                foreach (var f in new[] { "identites.dat", "reglages.json" })
                {
                    var src = Path.Combine(OldDir, f);
                    if (File.Exists(src)) File.Copy(src, Path.Combine(Dir, f));
                }
            }
            catch { }
        }
    }

    public class Identity
    {
        public string Id { get; set; }
        public string Created { get; set; }
        public string Site { get; set; }
        public string Pseudo { get; set; }
        public string Genre { get; set; }
        public string Prenom { get; set; }
        public string Nom { get; set; }
        public string Naissance { get; set; }
        public string Adresse { get; set; }
        public string CodePostal { get; set; }
        public string Ville { get; set; }
        public string Mdp { get; set; }
        public string Email { get; set; }
        public string EmailMode { get; set; }   // "tm" (boîte jetable mail.tm) ou "alias"
        public string MailPw { get; set; }
        public string MailId { get; set; }

        public DateTime CreatedDate()
        {
            DateTime d;
            if (!string.IsNullOrEmpty(Created) && DateTime.TryParse(Created, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out d)) return d;
            return DateTime.Now;
        }

        public Identity Clone() { return (Identity)MemberwiseClone(); }
    }

    public class Settings
    {
        public int PwLen { get; set; }
        public bool PwSymbols { get; set; }
        public string AliasBase { get; set; }
        public Settings() { PwLen = 16; PwSymbols = true; AliasBase = ""; }
    }

    public static class Store
    {
        static string SettingsPath { get { return Path.Combine(MasqueInfo.Dir, "reglages.json"); } }
        static string IdsPath { get { return Path.Combine(MasqueInfo.Dir, "identites.dat"); } }
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Masque.v1.identites");

        public static Settings LoadSettings()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var s = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(SettingsPath, Encoding.UTF8));
                    if (s != null) return s;
                }
            }
            catch { }
            return new Settings();
        }
        public static void Save(Settings s) { WriteBytes(SettingsPath, new UTF8Encoding(false).GetBytes(new JavaScriptSerializer().Serialize(s))); }

        // Les identités sont chiffrées avec DPAPI : lisibles seulement par ce compte Windows sur ce PC
        public static string LoadProblem;   // message à montrer une fois si le fichier des identités était illisible
        public static List<Identity> LoadIdentities()
        {
            try
            {
                if (File.Exists(IdsPath))
                {
                    var raw = ProtectedData.Unprotect(File.ReadAllBytes(IdsPath), Entropy, DataProtectionScope.CurrentUser);
                    var l = new JavaScriptSerializer().Deserialize<List<Identity>>(Encoding.UTF8.GetString(raw));
                    if (l != null) return l;
                }
            }
            catch (IOException) { return new List<Identity>(); }   // fichier occupé : on ne touche à rien
            catch
            {
                // fichier illisible (autre PC, mot de passe Windows réinitialisé, abîmé) : on le met de côté au lieu de l'écraser
                try
                {
                    var keep = IdsPath + ".illisible-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    File.Move(IdsPath, keep);
                    LoadProblem = "Les identités enregistrées n'ont pas pu être lues : le fichier a été mis de côté (" + Path.GetFileName(keep) + ").";
                }
                catch { }
            }
            return new List<Identity>();
        }

        public static void Save(List<Identity> ids)
        {
            try
            {
                var json = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(ids));
                WriteBytes(IdsPath, ProtectedData.Protect(json, Entropy, DataProtectionScope.CurrentUser));
            }
            catch { }
        }

        static void WriteBytes(string path, byte[] data)
        {
            try
            {
                Directory.CreateDirectory(MasqueInfo.Dir);
                var tmp = path + ".tmp";
                File.WriteAllBytes(tmp, data);
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
            }
            catch { }
        }
    }

    public static class Fmt
    {
        static readonly CultureInfo Fr = new CultureInfo("fr-FR");
        public static string Ago(DateTime d)
        {
            var t = DateTime.Now - d;
            if (t.TotalMinutes < 1) return "à l'instant";
            if (t.TotalMinutes < 60) return "il y a " + (int)t.TotalMinutes + " min";
            if (t.TotalHours < 24) return "il y a " + (int)t.TotalHours + " h";
            if (t.TotalDays < 2) return "hier à " + d.ToString("HH:mm", Fr);
            if (t.TotalDays < 7) return d.ToString("dddd HH:mm", Fr);
            return d.ToString("d MMM yyyy", Fr);
        }
    }
}
