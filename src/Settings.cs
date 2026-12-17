using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace MyDashboard
{
    /// <summary>Réglages du logiciel (les modules gardent leurs propres fichiers dans le même dossier).</summary>
    public class Settings
    {
        public string LastModule { get; set; }
        public List<string> Hidden { get; set; }   // modules masqués de la barre latérale
        public List<string> Known { get; set; }    // modules déjà rencontrés (un nouveau module masqué par défaut le reste)
        public bool AutoUpdate { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public bool Maximized { get; set; }
        public string LastSeenVersion { get; set; }   // dernière version dont les nouveautés ont été lues
        public string IconVersion { get; set; }
        public bool LagShown { get; set; }            // « Pourquoi ça lag ? » (ex-Surveille Rust, masquée) remise dans la barre une fois       // version pour laquelle Windows a été prévenu que l'icône de l'exe a changé
        public bool RegieShown { get; set; }          // la Régie, masquée au début, a été remise dans la barre une fois
        public string Style { get; set; }             // style visuel (Skin.All) ; null ou "" : origine
        public string StyleAccent { get; set; }       // null ou "" : couleurs du style, "outil" : une par outil, sinon "#RRGGBB"
        public string StyleHalo { get; set; }         // halos : null ou "" comme le style, "0" aucun, "1" doux, "2" forts
        public string StyleCorners { get; set; }      // coins : null ou "" comme le style, "d" droits, "r" très ronds
        public bool Welcome { get; set; }             // accueil de la toute première ouverture pas encore vu (vrai seulement sans fichier de réglages)
        public List<string> SearchRecent { get; set; } // derniers choix de la recherche (Ctrl+K)
        public string Animations { get; set; }        // mouvements de tout le logiciel : null ou "" = complètes, "l" = légères, "0" = arrêtées
        public bool HasPos { get; set; }              // position de la fenêtre retenue
        public double Left { get; set; }
        public double Top { get; set; }
        public bool CloseToTray { get; set; }         // la croix range MyDashboard près de l'horloge au lieu de le quitter
        public bool StartWithWindows { get; set; }    // lancé avec Windows, directement rangé près de l'horloge
        public List<string> Order { get; set; }       // ordre choisi des outils (accueil et barre latérale)
        public List<string> Favorites { get; set; }   // outils en favori : en haut de la barre et de l'accueil
        public List<string> OffBar { get; set; }
        public string NavKeys { get; set; }           // touche des raccourcis 1…9 / 0 dans la fenêtre : null ou "ctrl", "alt", "off"      // outils actifs mais pas dans la barre latérale (seulement à l'accueil)

        public Settings()
        {
            LastModule = "home";
            Hidden = new List<string>();
            Known = new List<string>();
            Order = new List<string>(); Favorites = new List<string>(); OffBar = new List<string>();
            AutoUpdate = true;
        }

        static string PathFile { get { return Path.Combine(AppInfo.Dir, "reglages.json"); } }

        public static Settings Load() { return Load(PathFile); }

        /// <summary>Un fichier occupé ou abîmé ne remet pas tout à zéro : copie de secours, et il n'est jamais écrasé (voir SafeFile).</summary>
        public static Settings Load(string path)
        {
            var s = Json.Load<Settings>(path);
            if (s != null) { if (s.Hidden == null) s.Hidden = new List<string>(); if (s.Known == null) s.Known = new List<string>(); if (s.Order == null) s.Order = new List<string>(); if (s.Favorites == null) s.Favorites = new List<string>(); if (s.OffBar == null) s.OffBar = new List<string>(); return s; }
            // toute première ouverture : rien à annoncer
            return new Settings { LastSeenVersion = AppInfo.Version, Welcome = !File.Exists(path) && !File.Exists(path + ".bak") };
        }

        public void Save()
        {
            Json.Save(PathFile, this);
        }
    }

    /// <summary>Lecture / écriture JSON atomique, partagée par les modules.</summary>
    public static class Json
    {
        public static T Load<T>(string path) where T : class
        {
            // fichier occupé ou abîmé : la copie de secours sert à sa place, et il ne sera pas écrasé (voir SafeFile)
            return SafeFile.Load(path, b => new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<T>(SafeFile.Text(b)));
        }

        /// <summary>Rend vrai si c'est enregistré ; un échec est signalé à l'utilisateur par SafeFile.</summary>
        public static bool Save(string path, object o)
        {
            string json;
            try { json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(o); }
            catch (InvalidOperationException)
            {
                // liste modifiée par un autre fil pendant la mise en texte : un second essai suffit presque toujours
                try { System.Threading.Thread.Sleep(30); json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(o); }
                catch (Exception ex) { SafeFile.Report(path, "« " + Path.GetFileName(path) + " » n'a pas pu être enregistré : " + ex.Message); return false; }
            }
            catch (Exception ex) { SafeFile.Report(path, "« " + Path.GetFileName(path) + " » n'a pas pu être enregistré : " + ex.Message); return false; }
            return SafeFile.TryWriteText(path, json);
        }
    }
}
