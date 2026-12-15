using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;

namespace MyDashboard.RegieApp
{
    /// <summary>Ce qui joue sur le PC (titre, artiste, avancement), d'après Windows : Spotify, navigateur, VLC… Lu par un petit PowerShell caché,
    /// lancé seulement quand un widget « Musique en cours » est affiché, et arrêté 30 s après le dernier besoin. Rien ne sort du PC.</summary>
    public static class MediaWatch
    {
        public class Session
        {
            public int Status;                 // 4 = en lecture, 5 = en pause
            public long PosMs, DurMs, AgeMs;   // AgeMs : depuis quand la position a été donnée
            public string App = "", Artist = "", Title = "";
            public bool Current;
            public DateTime At;
            public bool Playing { get { return Status == 4; } }

            /// <summary>La position à l'instant « now » : elle avance toute seule pendant la lecture.</summary>
            public long PositionNow(DateTime now)
            {
                long p = PosMs + (Playing ? AgeMs + (long)(now - At).TotalMilliseconds : 0);
                if (DurMs > 0 && p > DurMs) p = DurMs;
                return Math.Max(0, p);
            }
        }

        /// <summary>Une ligne du script : S ⇥ état ⇥ position ⇥ durée ⇥ âge ⇥ appli ⇥ artiste ⇥ titre ⇥ courante. Null si elle est abîmée.</summary>
        public static Session ParseLine(string line, DateTime at)
        {
            var p = (line ?? "").Split('\t');
            if (p.Length < 9 || p[0] != "S") return null;
            int st; long pos, dur, age;
            if (!int.TryParse(p[1], out st) || !long.TryParse(p[2], out pos) || !long.TryParse(p[3], out dur) || !long.TryParse(p[4], out age)) return null;
            if (dur < 0) dur = 0;
            if (pos < 0) pos = 0;
            if (age < 0 || age > dur + 60000) age = 0;      // certaines applis ne datent pas leur position
            return new Session { Status = st, PosMs = pos, DurMs = dur, AgeMs = age, App = p[5].Trim(), Artist = p[6].Trim(), Title = p[7].Trim(), Current = p[8].Trim() == "1", At = at };
        }

        /// <summary>La session à afficher. src : "" = ce qui joue (sinon celle que Windows met en avant), "spotify" = Spotify seulement.</summary>
        public static Session Pick(List<Session> all, string src)
        {
            var l = (all ?? new List<Session>()).Where(s => s != null && s.Title.Length > 0).ToList();
            if (src == "spotify") l = l.Where(s => s.App.IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            return l.OrderByDescending(s => s.Playing).ThenByDescending(s => s.Current).FirstOrDefault();
        }

        public static string Clock(long ms)
        {
            long s = Math.Max(0, ms) / 1000;
            return s >= 3600 ? (s / 3600) + ":" + ((s % 3600) / 60).ToString("00") + ":" + (s % 60).ToString("00") : (s / 60) + ":" + (s % 60).ToString("00");
        }

        /// <summary>Le nom lisible de l'appli (« Spotify.exe » → « Spotify »).</summary>
        public static string AppName(string app)
        {
            var a = app ?? "";
            if (a.IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0) return "Spotify";
            foreach (var b in new[] { "chrome|Chrome", "msedge|Edge", "firefox|Firefox", "brave|Brave", "opera|Opera", "vlc|VLC", "vivaldi|Vivaldi" })
                if (a.IndexOf(b.Split('|')[0], StringComparison.OrdinalIgnoreCase) >= 0) return b.Split('|')[1];
            if (a.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) a = a.Substring(0, a.Length - 4);
            return a.Length > 24 ? "" : a;
        }

        const string Script = @"$ErrorActionPreference='SilentlyContinue'
[Console]::OutputEncoding=[Text.Encoding]::UTF8
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null=[Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager,Windows.Media.Control,ContentType=WindowsRuntime]
$asTask=([System.WindowsRuntimeSystemExtensions].GetMethods()|Where-Object{$_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'})[0]
function Await($op,$type){$t=$asTask.MakeGenericMethod($type).Invoke($null,@($op));$null=$t.Wait(3000);$t.Result}
$mgr=Await ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager]::RequestAsync()) ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager])
$null=[Windows.Storage.Streams.IRandomAccessStreamWithContentType,Windows.Storage.Streams,ContentType=WindowsRuntime]
$seen=@{};$tries=@{};$got=@{}
$tab=[string][char]9
while($true){
  if(-not (Get-Process -Id %PID%)){break}
  $cur=$mgr.GetCurrentSession(); $curId=''; if($cur){$curId=$cur.SourceAppUserModelId}
  foreach($s in $mgr.GetSessions()){
    $id=$s.SourceAppUserModelId
    $p=Await ($s.TryGetMediaPropertiesAsync()) ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionMediaProperties])
    $tl=$s.GetTimelineProperties(); $pb=$s.GetPlaybackInfo()
    $age=([DateTimeOffset]::Now - $tl.LastUpdatedTime).TotalMilliseconds
    $f=@([int]$pb.PlaybackStatus,[long]$tl.Position.TotalMilliseconds,[long]$tl.EndTime.TotalMilliseconds,[long]$age,$s.SourceAppUserModelId,$p.Artist,$p.Title,[int]($s.SourceAppUserModelId -eq $curId))
    $k=[string]$p.Artist+'|'+[string]$p.Title
    if($seen[$id] -ne $k){$seen[$id]=$k;$tries[$id]=0;$got[$id]=$false}
    if(-not $got[$id] -and $tries[$id] -lt 5){
      $tries[$id]++
      if($p.Thumbnail){
        $st=Await ($p.Thumbnail.OpenReadAsync()) ([Windows.Storage.Streams.IRandomAccessStreamWithContentType])
        $sz=0; if($st){$sz=[Windows.Storage.Streams.IRandomAccessStream].GetProperty('Size').GetValue($st)}
        if($sz -gt 0 -and $sz -lt 4000000){
          $ms=New-Object IO.MemoryStream; $ns=[IO.WindowsRuntimeStreamExtensions].GetMethod('AsStreamForRead',[Type[]]@([Windows.Storage.Streams.IInputStream])).Invoke($null,@($st)); $ns.CopyTo($ms); $ns.Dispose()
          if($ms.Length -gt 0){$got[$id]=$true;[Console]::Out.WriteLine((('T',($id -replace '[\t\r\n]',' '),($p.Artist -replace '[\t\r\n]',' '),($p.Title -replace '[\t\r\n]',' ')) -join $tab)+$tab+[Convert]::ToBase64String($ms.ToArray()))}
          $ms.Dispose()
        }
      }
    }
    [Console]::Out.WriteLine('S'+$tab+(($f|ForEach-Object{([string]$_ -replace '[\t\r\n]',' ')}) -join $tab))
  }
  [Console]::Out.WriteLine('E'); [Console]::Out.Flush()
  Start-Sleep -Milliseconds 1500
}";

        /// <summary>Ce qui relie une pochette à son morceau.</summary>
        static string CoverKey(string app, string artist, string title) { return (app ?? "").Trim() + "\t" + (artist ?? "").Trim() + "\t" + (title ?? "").Trim(); }

        static readonly Dictionary<string, System.Windows.Media.ImageSource> covers = new Dictionary<string, System.Windows.Media.ImageSource>();
        static readonly List<string> coverOrder = new List<string>();

        /// <summary>La pochette de ce morceau (null si l'appli n'en donne pas).</summary>
        public static System.Windows.Media.ImageSource Cover(Session s)
        {
            System.Windows.Media.ImageSource img;
            lock (covers) return s != null && covers.TryGetValue(CoverKey(s.App, s.Artist, s.Title), out img) ? img : null;
        }

        /// <summary>Une pochette : T ⇥ appli ⇥ artiste ⇥ titre ⇥ image. Les six dernières sont gardées. Faux si la ligne est abîmée.</summary>
        public static bool TakeCover(string line)
        {
            var p = (line ?? "").Split('\t');
            if (p.Length != 5 || p[0] != "T") return false;
            try
            {
                var img = new System.Windows.Media.Imaging.BitmapImage();
                using (var ms = new MemoryStream(Convert.FromBase64String(p[4])))
                {
                    img.BeginInit(); img.DecodePixelWidth = 320; img.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; img.StreamSource = ms; img.EndInit();
                }
                img.Freeze();
                string key = CoverKey(p[1], p[2], p[3]);
                lock (covers)
                {
                    covers[key] = img; coverOrder.Remove(key); coverOrder.Add(key);
                    while (coverOrder.Count > 6) { covers.Remove(coverOrder[0]); coverOrder.RemoveAt(0); }
                }
                return true;
            }
            catch { return false; }
        }

        static readonly object gate = new object();
        static List<Session> last = new List<Session>();
        static DateTime lastAt = DateTime.MinValue, wanted = DateTime.MinValue;
        static Process proc;

        /// <summary>Les sessions lues il y a moins de 6 s (vide sinon).</summary>
        public static List<Session> Latest()
        {
            lock (gate) return (DateTime.Now - lastAt).TotalSeconds < 6 ? last : new List<Session>();
        }

        /// <summary>À appeler tant qu'un widget en a besoin : lance la lecture si elle ne tourne pas.</summary>
        public static void Want()
        {
            lock (gate)
            {
                wanted = DateTime.Now;
                try { if (proc != null && !proc.HasExited) return; } catch { }
                try
                {
                    var script = Script.Replace("%PID%", Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture));
                    var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)))
                    {
                        UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8
                    };
                    var p = Process.Start(psi);
                    proc = p;
                    var th = new Thread(() => Read(p)) { IsBackground = true, Name = "regie-musique" };
                    th.Start();
                }
                catch { proc = null; }
            }
        }

        static void Read(Process p)
        {
            var cur = new List<Session>();
            try
            {
                string line;
                while ((line = p.StandardOutput.ReadLine()) != null)
                {
                    if (line == "E")
                    {
                        bool stop;
                        lock (gate) { last = cur; lastAt = DateTime.Now; stop = (DateTime.Now - wanted).TotalSeconds > 30; }
                        cur = new List<Session>();
                        if (stop) break;
                        continue;
                    }
                    if (line.StartsWith("T\t")) { TakeCover(line); continue; }
                    var s = ParseLine(line, DateTime.Now);
                    if (s != null && cur.Count < 20) cur.Add(s);
                }
            }
            catch { }
            try { if (!p.HasExited) p.Kill(); } catch { }
            try { p.Dispose(); } catch { }
            lock (gate) { if (proc == p) proc = null; }
        }

        /// <summary>Arrête la lecture tout de suite (fermeture de la Régie).</summary>
        public static void Stop()
        {
            lock (gate) { wanted = DateTime.MinValue; try { if (proc != null && !proc.HasExited) proc.Kill(); } catch { } proc = null; }
        }
    }

    /// <summary>Le débit de la connexion, lu une fois par seconde en tâche de fond pour tous les widgets à la fois (lire les cartes réseau peut prendre du temps).</summary>
    public static class NetRate
    {
        static long lastIn, lastOut;
        static DateTime at = DateTime.MinValue;
        static int busy;
        static double rateIn = -1, rateOut = -1;
        public static double In { get { return Volatile.Read(ref rateIn); } }
        public static double Out { get { return Volatile.Read(ref rateOut); } }

        public static void Want()
        {
            if ((DateTime.UtcNow - at).TotalSeconds < 0.8 || Interlocked.Exchange(ref busy, 1) == 1) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    long i = 0, o = 0;
                    foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                    {
                        if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback || n.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                        var st = n.GetIPv4Statistics();
                        i += st.BytesReceived; o += st.BytesSent;
                    }
                    var now = DateTime.UtcNow;
                    double secs = (now - at).TotalSeconds;
                    if (secs < 30 && i >= lastIn && o >= lastOut) { Volatile.Write(ref rateIn, (i - lastIn) / secs); Volatile.Write(ref rateOut, (o - lastOut) / secs); }
                    lastIn = i; lastOut = o; at = now;
                }
                catch { }
                finally { Interlocked.Exchange(ref busy, 0); }
            });
        }
    }

    /// <summary>Les mesures du PC quand aucune partie n'est suivie : ping, processeur, mémoire, carte graphique (NVIDIA).
    /// Ne tourne que tant qu'un widget « mesure » est affiché hors partie ; pendant une partie, c'est « Pourquoi ça lag ? » qui mesure.</summary>
    public static class IdleProbe
    {
        public class Snap
        {
            public DateTime At;
            public double NetMs = -1, BoxMs = -1, Cpu = -1, RamFreeMo = -1, Gpu = -1, GpuC = -1, VramPct = -1;
            public bool NetLost, BoxLost, HasNet, HasBox;
        }

        static readonly object gate = new object();
        static Snap last;
        static Thread th;
        static DateTime wantNet = DateTime.MinValue, wantGpu = DateTime.MinValue, wantPc = DateTime.MinValue;

        public static Snap Latest { get { var s = last; return s != null && (DateTime.Now - s.At).TotalSeconds < 15 ? s : null; } }

        /// <summary>La mesure « m » est affichée : la garder à jour.</summary>
        public static void Want(string m)
        {
            lock (gate)
            {
                var now = DateTime.Now;
                if (m == "ping" || m == "box") wantNet = now;
                else if (m == "gpu" || m == "gpuc" || m == "vram") wantGpu = now;
                else wantPc = now;
                if (th != null && th.IsAlive) return;
                th = new Thread(Loop) { IsBackground = true, Name = "regie-mesures" };
                th.Start();
            }
        }

        static bool Fresh(DateTime t) { return (DateTime.Now - t).TotalSeconds < 20; }

        static void Loop()
        {
            PerformanceCounter cpu = null, ram = null;
            string gateway = null; bool gatewayAsked = false;
            int turn = 0;
            Snap prev = null;
            try
            {
                while (true)
                {
                    bool net, gpu, pc;
                    lock (gate) { net = Fresh(wantNet); gpu = Fresh(wantGpu); pc = Fresh(wantPc); if (!net && !gpu && !pc) { th = null; return; } }
                    var s = new Snap { At = DateTime.Now };
                    if (prev != null) { s.Gpu = prev.Gpu; s.GpuC = prev.GpuC; s.VramPct = prev.VramPct; }
                    if (pc)
                    {
                        try
                        {
                            if (cpu == null)
                            {
                                try { cpu = new PerformanceCounter("Processor Information", "% Processor Utility", "_Total"); cpu.NextValue(); }
                                catch { cpu = new PerformanceCounter("Processor", "% Processor Time", "_Total"); cpu.NextValue(); }
                                Thread.Sleep(400);
                            }
                            s.Cpu = Math.Max(0, Math.Min(100, cpu.NextValue()));
                        }
                        catch { }
                        try { if (ram == null) ram = new PerformanceCounter("Memory", "Available MBytes"); s.RamFreeMo = ram.NextValue(); } catch { }
                    }
                    if (net)
                    {
                        if (!gatewayAsked) { gatewayAsked = true; gateway = FindGateway(); }
                        double ms; bool lost;
                        if (PingOnce("1.1.1.1", out ms, out lost)) { s.HasNet = true; s.NetMs = ms; s.NetLost = lost; }
                        if (gateway != null && PingOnce(gateway, out ms, out lost)) { s.HasBox = true; s.BoxMs = ms; s.BoxLost = lost; }
                    }
                    if (gpu && turn % 2 == 0) ReadNvidia(s);
                    last = s; prev = s; turn++;
                    Thread.Sleep(3000);
                }
            }
            catch { lock (gate) th = null; }
            finally { try { if (cpu != null) cpu.Dispose(); } catch { } try { if (ram != null) ram.Dispose(); } catch { } }
        }

        static bool PingOnce(string host, out double ms, out bool lost)
        {
            ms = -1; lost = false;
            try
            {
                using (var p = new Ping())
                {
                    var r = p.Send(host, 1000);
                    if (r != null && r.Status == IPStatus.Success) ms = r.RoundtripTime; else lost = true;
                    return true;
                }
            }
            catch { return false; }
        }

        static string FindGateway()
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    var gw = ni.GetIPProperties().GatewayAddresses.Select(g => g.Address)
                        .FirstOrDefault(a => a != null && a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && a.ToString() != "0.0.0.0");
                    if (gw != null) return gw.ToString();
                }
            }
            catch { }
            return null;
        }

        /// <summary>Température, occupation et mémoire de la carte graphique par nvidia-smi (jamais plus de 3 s). Sans carte NVIDIA : rien.</summary>
        static void ReadNvidia(Snap s)
        {
            try
            {
                var exe = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
                if (!File.Exists(exe)) return;
                var psi = new ProcessStartInfo(exe, "--query-gpu=temperature.gpu,utilization.gpu,memory.used,memory.total --format=csv,noheader,nounits")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                using (var p = Process.Start(psi))
                {
                    var o = p.StandardOutput.ReadToEndAsync();
                    if (!p.WaitForExit(3000)) { try { p.Kill(); } catch { } return; }
                    var f = (o.Result ?? "").Split('\n')[0].Split(',').Select(x => x.Trim()).ToArray();
                    Func<int, double> n = i => { double v; return i < f.Length && double.TryParse(f[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : -1; };
                    s.GpuC = n(0); s.Gpu = n(1);
                    s.VramPct = n(2) >= 0 && n(3) > 0 ? n(2) / n(3) * 100 : -1;
                }
            }
            catch { }
        }
    }
}
