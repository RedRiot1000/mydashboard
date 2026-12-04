using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace MyDashboard.GarageApp
{
    public class Mod
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Kind { get; set; }              // ASI, Script, Dossier mods, Base, Fichiers
        public List<string> Files { get; set; }        // chemins relatifs au dossier du jeu
        public bool Active { get; set; }
        public List<string> Provides { get; set; }     // shv, asi, shvdn, lemonui, openiv
        public List<string> Requires { get; set; }
        public List<string> Overwrote { get; set; }    // originaux sauvegardés dans backup\<id>
        public string Notes { get; set; }
        public DateTime Added { get; set; }
        public long Size { get; set; }
        public List<Patch> Patches { get; set; }       // modifications dans les archives du jeu (.oiv, add-on)
        public string Version { get; set; }

        public Mod()
        {
            Patches = new List<Patch>(); Version = "";
            Files = new List<string>(); Provides = new List<string>(); Requires = new List<string>();
            Overwrote = new List<string>(); Notes = ""; Kind = "Fichiers"; Added = DateTime.Now;
        }
    }

    public class Preset
    {
        public string Name { get; set; }
        public List<string> ModIds { get; set; }
        public Preset() { ModIds = new List<string>(); }
    }

    public class Session
    {
        public bool Running { get; set; }
        public string Label { get; set; }
        public List<string> RestoreIds { get; set; }   // mods actifs à remettre à la fin
        public DateTime Started { get; set; }
        public Session() { RestoreIds = new List<string>(); Label = ""; }
    }

    public class Data
    {
        public string GameDir { get; set; }
        public List<Mod> Mods { get; set; }
        public List<Preset> Presets { get; set; }
        public Session Session { get; set; }
        public List<PatchBase> Bases { get; set; }     // contenu d'origine des fichiers d'archive modifiés
        public Data() { Mods = new List<Mod>(); Presets = new List<Preset>(); Bases = new List<PatchBase>(); }
    }

    public static class Store
    {
        public static string Dir;
        public static string FilePath { get { return Path.Combine(Dir, "garage.json"); } }
        public static string ModStore(string id) { return Path.Combine(Dir, "store", id); }
        public static string Backup(string id) { return Path.Combine(Dir, "backup", id); }
        public static string Temp { get { return Path.Combine(Dir, "tmp"); } }
        public static string Bases { get { return Path.Combine(Dir, "bases"); } }

        public static void Init(string dir)
        {
            Dir = dir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Garage");
            Directory.CreateDirectory(Dir);
        }

        static JavaScriptSerializer Ser() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; }

        public static Data Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var d = Ser().Deserialize<Data>(File.ReadAllText(FilePath, Encoding.UTF8));
                    if (d != null)
                    {
                        if (d.Mods == null) d.Mods = new List<Mod>();
                        if (d.Presets == null) d.Presets = new List<Preset>();
                        if (d.Bases == null) d.Bases = new List<PatchBase>();
                        foreach (var m in d.Mods)
                        {
                            if (m.Files == null) m.Files = new List<string>();
                            if (m.Provides == null) m.Provides = new List<string>();
                            if (m.Requires == null) m.Requires = new List<string>();
                            if (m.Overwrote == null) m.Overwrote = new List<string>();
                            if (m.Patches == null) m.Patches = new List<Patch>();
                            foreach (var pt in m.Patches) if (pt.Nested == null) pt.Nested = new List<string>();
                        }
                        return d;
                    }
                }
            }
            catch
            {
                try { File.Copy(FilePath, FilePath + ".abime-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")); } catch { }
            }
            return new Data();
        }

        public static void Save(Data d)
        {
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, Ser().Serialize(d), new UTF8Encoding(false));
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, FilePath + ".bak");
            else File.Move(tmp, FilePath);
        }
    }
}
