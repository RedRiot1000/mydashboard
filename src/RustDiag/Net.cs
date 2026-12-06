using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;

namespace MyDashboard.RustDiagApp
{
    public class PingResult
    {
        public DateTime Time;
        public bool Box;      // true = vers la box, false = vers Internet
        public bool Lost;
        public long Ms;
    }

    /// <summary>Envoie un ping à la box et un à Internet toutes les demi-secondes, pour voir une coupure même brève.</summary>
    public class NetWatch
    {
        public const string Internet = "1.1.1.1";
        public readonly string Gateway;
        readonly List<PingResult> results = new List<PingResult>();
        volatile bool stopped;

        /// <summary>Arrête les pings (fin de partie).</summary>
        public void Stop() { stopped = true; }

        public NetWatch()
        {
            Gateway = FindGateway();
            if (Gateway != null) StartLoop(Gateway, true);
            StartLoop(Internet, false);
        }

        static string FindGateway()
        {
            try
            {
                var outNi = PcAJourApp.NetCheck.Outgoing();
                foreach (var ni in outNi != null ? new[] { outNi } : NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    var gw = ni.GetIPProperties().GatewayAddresses.Select(g => g.Address)
                        .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));
                    if (gw != null) return gw.ToString();
                }
            }
            catch { }
            return null;
        }

        void StartLoop(string host, bool box)
        {
            var t = new Thread(() =>
            {
                using (var ping = new Ping())
                    while (!stopped)
                    {
                        var start = DateTime.Now;
                        var r = new PingResult { Time = start, Box = box };
                        try
                        {
                            var reply = ping.Send(host, 1000);
                            r.Lost = reply.Status != IPStatus.Success;
                            r.Ms = r.Lost ? 1000 : reply.RoundtripTime;
                        }
                        catch { r.Lost = true; r.Ms = 1000; }
                        lock (results)
                        {
                            results.Add(r);
                            if (results.Count > 20000) results.RemoveRange(0, 5000);
                        }
                        int wait = 500 - (int)(DateTime.Now - start).TotalMilliseconds;
                        if (wait > 0) Thread.Sleep(wait);
                    }
            }) { IsBackground = true, Name = "ping " + host };
            t.Start();
        }

        public List<PingResult> Between(DateTime from, DateTime to)
        {
            lock (results) return results.Where(r => r.Time > from && r.Time <= to).ToList();
        }

        /// <summary>Remplit les colonnes réseau d'une mesure avec les pings depuis la mesure précédente.</summary>
        public void Fill(Sample s, DateTime since)
        {
            var l = Between(since, s.Time);
            var box = l.Where(r => r.Box).ToList(); var net = l.Where(r => !r.Box).ToList();
            s.HasNet = net.Count > 0;
            s.BoxMs = box.Count == 0 ? 0 : box.Max(r => r.Ms); s.BoxLost = box.Count(r => r.Lost);
            s.NetMs = net.Count == 0 ? 0 : net.Max(r => r.Ms); s.NetLost = net.Count(r => r.Lost);
        }
    }
}
