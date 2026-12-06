using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace MyDashboard.ServeursApp
{
    /// <summary>
    /// L'icône officielle Steam de chaque jeu (le carré de la bibliothèque Steam).
    /// Prise d'abord dans le cache de Steam sur ce PC, sinon téléchargée une fois depuis Steam, puis gardée dans %LOCALAPPDATA%\MyDashboard\serveurs\icones.
    /// </summary>
    public static class GameArt
    {
        static string Dir { get { return Path.Combine(AppInfo.Dir, "serveurs", "icones"); } }
        static readonly Dictionary<int, BitmapSource> Loaded = new Dictionary<int, BitmapSource>();
        static readonly Dictionary<int, List<Action<BitmapSource>>> Waiting = new Dictionary<int, List<Action<BitmapSource>>>();
        static readonly HashSet<int> Failed = new HashSet<int>();

        /// <summary>Donne l'icône tout de suite si elle est là, sinon appelle « ready » (sur le fil de l'interface) quand elle arrive. Rien si le jeu n'a pas d'icône.</summary>
        public static BitmapSource Get(int appId, bool allowDownload, Action<BitmapSource> ready)
        {
            if (appId <= 0) return null;
            BitmapSource b;
            if (Loaded.TryGetValue(appId, out b)) return b;
            var file = Path.Combine(Dir, appId + ".jpg");
            if (!File.Exists(file)) CopyFromSteam(appId, file);
            if (File.Exists(file)) { b = Open(file); if (b != null) { Loaded[appId] = b; return b; } }
            if (!allowDownload || Failed.Contains(appId) || ready == null) return null;

            var ui = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            List<Action<BitmapSource>> list;
            if (Waiting.TryGetValue(appId, out list)) { list.Add(ready); return null; }
            Waiting[appId] = new List<Action<BitmapSource>> { ready };
            Task.Run(() => Download(appId, file)).ContinueWith(t => ui.BeginInvoke(new Action(() =>
            {
                BitmapSource got = t.Result && File.Exists(file) ? Open(file) : null;
                if (got != null) Loaded[appId] = got; else Failed.Add(appId);
                List<Action<BitmapSource>> w;
                if (Waiting.TryGetValue(appId, out w)) { Waiting.Remove(appId); if (got != null) foreach (var a in w) try { a(got); } catch { } }
            })));
            return null;
        }

        static BitmapSource Open(string file)
        {
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;   // le fichier n'est pas gardé ouvert
                bi.UriSource = new Uri(file);
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        /// <summary>Le cache de la bibliothèque Steam : appcache\librarycache\&lt;appid&gt;\&lt;40 caractères&gt;.jpg est l'icône du jeu.</summary>
        static void CopyFromSteam(int appId, string file)
        {
            try
            {
                var steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
                if (string.IsNullOrEmpty(steam)) return;
                var d = Path.Combine(steam.Replace('/', '\\'), "appcache", "librarycache", appId.ToString());
                if (!Directory.Exists(d)) return;
                var icon = Directory.GetFiles(d, "*.jpg").FirstOrDefault(f => Regex.IsMatch(Path.GetFileNameWithoutExtension(f), "^[0-9a-f]{40}$"));
                if (icon == null) return;
                Directory.CreateDirectory(Dir);
                File.Copy(icon, file, true);
            }
            catch { }
        }

        /// <summary>Demande à Steam le nom du fichier de l'icône, puis la télécharge (quelques Ko).</summary>
        static bool Download(int appId, string file)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                using (var wc = new WebClient())
                {
                    wc.Headers[HttpRequestHeader.UserAgent] = "MyDashboard";
                    var json = wc.DownloadString("https://api.steampowered.com/ICommunityService/GetApps/v1/?appids[0]=" + appId);
                    var m = Regex.Match(json, "\"icon\"\\s*:\\s*\"([0-9a-f]{40})\"");
                    if (!m.Success) return false;
                    var data = wc.DownloadData("https://cdn.cloudflare.steamstatic.com/steamcommunity/public/images/apps/" + appId + "/" + m.Groups[1].Value + ".jpg");
                    if (data.Length < 200) return false;
                    Directory.CreateDirectory(Dir);
                    File.WriteAllBytes(file + ".tmp", data);
                    if (File.Exists(file)) File.Delete(file);
                    File.Move(file + ".tmp", file);
                    return true;
                }
            }
            catch { return false; }
        }
    }
}
