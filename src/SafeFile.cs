using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace MyDashboard
{
    /// <summary>
    /// Lecture et enregistrement sûrs des fichiers de données des modules. Le but : qu'un fichier qui ne se lit pas
    /// (occupé, abîmé) ne finisse jamais écrasé par une liste vide.
    /// - Enregistrement : fichier temporaire puis remplacement d'un coup ; l'ancienne version reste en « .bak ».
    /// - Lecture : quelques essais si le fichier est occupé ; s'il est abîmé, la copie « .bak » sert à sa place.
    /// - Un fichier resté illisible n'est jamais détruit : au prochain enregistrement il est mis de côté en « .illisible-date ».
    /// - Tout problème est signalé (événement Problem), au plus une fois par minute et par fichier.
    /// </summary>
    public static class SafeFile
    {
        static readonly object gate = new object();
        static readonly HashSet<string> suspect = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, DateTime> told = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        [ThreadStatic] static bool telling;

        /// <summary>(chemin du fichier, message pour l'utilisateur). Peut arriver de n'importe quel fil.</summary>
        public static event Action<string, string> Problem;

        // problèmes arrivés au démarrage, avant que la fenêtre n'écoute
        static readonly List<string[]> early = new List<string[]>();

        /// <summary>Redonne les problèmes arrivés avant que quelqu'un n'écoute l'événement Problem.</summary>
        public static void TellEarly()
        {
            List<string[]> l;
            lock (gate) { l = new List<string[]>(early); early.Clear(); }
            var h = Problem;
            if (h != null) foreach (var m in l) try { h(m[0], m[1]); } catch { }
        }

        /// <summary>Signale un problème sur un fichier de données (même chemin que les échecs de lecture et d'enregistrement).</summary>
        public static void Report(string path, string message) { Tell(path, message); }

        static void Tell(string path, string message)
        {
            if (telling) return;   // un abonné qui enregistre à son tour ne doit pas boucler
            lock (gate)
            {
                DateTime last;
                string key = path + "|" + message;
                if (told.TryGetValue(key, out last) && (DateTime.UtcNow - last).TotalSeconds < 60) return;
                if (told.Count > 500) told.Clear();
                told[key] = DateTime.UtcNow;
            }
            var h = Problem;
            if (h == null) { lock (gate) if (early.Count < 20) early.Add(new[] { path, message }); return; }
            telling = true;
            try { h(path, message); } catch { } finally { telling = false; }
        }

        /// <summary>Le texte d'un fichier UTF-8, avec ou sans marque de début.</summary>
        public static string Text(byte[] data)
        {
            using (var r = new StreamReader(new MemoryStream(data), Encoding.UTF8, true)) return r.ReadToEnd();
        }

        static byte[] ReadRetry(string path)
        {
            for (int i = 0; ; i++)
            {
                try { return File.ReadAllBytes(path); }
                catch (FileNotFoundException) { throw; }
                catch (DirectoryNotFoundException) { throw; }
                catch (IOException) { if (i >= 3) throw; Thread.Sleep(120); }   // occupé par un autre programme : on réessaie
            }
        }

        /// <summary>
        /// Lit un fichier et le fait comprendre par parse (qui rend null ou lève une exception si le contenu ne va pas).
        /// Rend null si le fichier n'existe pas (failed = false) ou si ni lui ni sa copie de secours ne sont lisibles (failed = true).
        /// </summary>
        public static T Load<T>(string path, Func<byte[], T> parse, out bool failed) where T : class
        {
            failed = false;
            if (!File.Exists(path)) return null;
            string why;
            try
            {
                var v = parse(ReadRetry(path));
                if (v != null) return v;
                why = "contenu vide ou abîmé";
            }
            catch (FileNotFoundException) { return null; }
            catch (Exception ex) { why = ex.Message; }

            // le fichier est là mais ne se lit pas : il ne devra pas être écrasé
            lock (gate) suspect.Add(path);
            var bak = path + ".bak";
            if (File.Exists(bak))
            {
                try
                {
                    var v = parse(ReadRetry(bak));
                    if (v != null)
                    {
                        Tell(path, "« " + Path.GetFileName(path) + " » était illisible (" + why + ") : la copie de secours a été reprise. Le fichier abîmé sera mis de côté, pas effacé.");
                        return v;
                    }
                }
                catch { }
            }
            failed = true;
            Tell(path, "« " + Path.GetFileName(path) + " » n'a pas pu être lu (" + why + "). Il ne sera pas effacé : au prochain enregistrement il sera mis de côté dans le même dossier.");
            return null;
        }

        public static T Load<T>(string path, Func<byte[], T> parse) where T : class
        {
            bool failed;
            return Load(path, parse, out failed);
        }

        /// <summary>Enregistre d'un coup (jamais de fichier à moitié écrit) en gardant l'ancienne version à côté. Lève une exception en cas d'échec.</summary>
        public static void Write(string path, byte[] data)
        {
            lock (gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var tmp = path + ".tmp";
                try
                {
                    File.WriteAllBytes(tmp, data);
                    if (File.Exists(path))
                    {
                        // un fichier qu'on n'a pas su lire part de côté sous un nom daté ; sinon l'ancienne version devient la copie de secours
                        bool aside = suspect.Contains(path);
                        File.Replace(tmp, path, aside ? path + ".illisible-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") : path + ".bak");
                        if (aside) suspect.Remove(path);
                    }
                    else File.Move(tmp, path);
                }
                catch
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }   // pas de fichier temporaire oublié
                    throw;
                }
            }
        }

        /// <summary>Comme Write, mais signale l'échec (événement Problem) au lieu de lever une exception. Rend vrai si c'est enregistré.</summary>
        public static bool TryWrite(string path, byte[] data)
        {
            try { Write(path, data); return true; }
            catch (Exception ex)
            {
                Tell(path, "« " + Path.GetFileName(path) + " » n'a pas pu être enregistré : " + ex.Message);
                return false;
            }
        }

        public static bool TryWriteText(string path, string text) { return TryWrite(path, new UTF8Encoding(false).GetBytes(text)); }
    }
}
