using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Web.Script.Serialization;

namespace MyDashboard.ServeursApp
{
    /// <summary>Une étape du test « Mes potes peuvent entrer ? ».</summary>
    public class ReachStep
    {
        public string Title, Detail;
        public int Tone;          // 0 bon, 1 à surveiller, 2 bloquant, 3 pas vérifiable
        public string Fix;        // action proposée : "start", "ports", "firewall", "update"
        public ReachStep(int tone, string title, string detail, string fix = null) { Tone = tone; Title = title; Detail = detail; Fix = fix; }
    }

    public class ReachResult
    {
        public List<ReachStep> Steps = new List<ReachStep>();
        public string Verdict;
        public int Tone;
        public DateTime When = DateTime.Now;
    }

    /// <summary>Vérifie, de ce PC, tout ce qui peut empêcher les potes d'entrer. Rien n'est modifié.</summary>
    public static class Reach
    {
        static byte[] A2S(byte[] challenge)
        {
            var b = new List<byte> { 0xFF, 0xFF, 0xFF, 0xFF, 0x54 };
            b.AddRange(Encoding.ASCII.GetBytes("Source Engine Query")); b.Add(0);
            if (challenge != null) b.AddRange(challenge);
            return b.ToArray();
        }

        /// <summary>Pose la question Steam (A2S_INFO) à une adresse ; renvoie le nom du serveur ou null.</summary>
        public static string Query(string ip, int port, int timeoutMs)
        {
            try
            {
                using (var u = new UdpClient(0))
                {
                    u.Client.ReceiveTimeout = timeoutMs;
                    var to = new IPEndPoint(IPAddress.Parse(ip), port);
                    var q = A2S(null);
                    u.Send(q, q.Length, to);
                    var until = DateTime.Now.AddMilliseconds(timeoutMs);
                    while (DateTime.Now < until)
                    {
                        var from = new IPEndPoint(IPAddress.Any, 0);
                        byte[] r;
                        try { r = u.Receive(ref from); } catch (SocketException) { return null; }
                        if (r.Length >= 9 && r[4] == 0x41) { var q2 = A2S(r.Skip(5).Take(4).ToArray()); u.Send(q2, q2.Length, to); continue; }
                        var name = NetAccess.ParseA2S(r);
                        if (name != null) return name;
                    }
                }
            }
            catch { }
            return null;
        }

        /// <summary>Serveurs que Steam connaît à cette adresse : port de jeu → numéro d'appli.</summary>
        public static Dictionary<int, int> ParseSteamList(string json)
        {
            var d = new Dictionary<int, int>();
            try
            {
                var root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
                object resp; if (root == null || !root.TryGetValue("response", out resp)) return d;
                var r = resp as Dictionary<string, object>;
                object servers; if (r == null || !r.TryGetValue("servers", out servers)) return d;
                foreach (var o in (servers as object[]) ?? new object[0])
                {
                    var s = o as Dictionary<string, object>; if (s == null) continue;
                    object gp, app;
                    if (s.TryGetValue("gameport", out gp) && s.TryGetValue("appid", out app)) d[Convert.ToInt32(gp)] = Convert.ToInt32(app);
                }
            }
            catch { }
            return d;
        }

        static Dictionary<int, int> SteamList(string ip)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var rq = (HttpWebRequest)WebRequest.Create("https://api.steampowered.com/ISteamApps/GetServersAtAddress/v1/?addr=" + ip + "&format=json");
                rq.Timeout = 8000; rq.UserAgent = "MyDashboard";
                using (var rs = rq.GetResponse()) using (var sr = new StreamReader(rs.GetResponseStream())) return ParseSteamList(sr.ReadToEnd());
            }
            catch { return null; }
        }

        /// <summary>La règle du pare-feu de Windows existe-t-elle pour les programmes réseau du serveur ? (lecture, sans droits admin)</summary>
        public static bool? FirewallOk(ServerEntry e, GameDef g)
        {
            try
            {
                foreach (var rel in g.NetExes ?? new string[0])
                {
                    string name = "MyDashboard serveur - " + Catalog.Clean(e.Name) + " - " + Path.GetFileName(rel);
                    var psi = new ProcessStartInfo("netsh.exe", "advfirewall firewall show rule name=\"" + name + "\" verbose") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.Default };
                    using (var p = Process.Start(psi))
                    {
                        var txt = p.StandardOutput.ReadToEnd(); p.WaitForExit(10000);
                        if (p.ExitCode != 0) return false;
                        // la règle doit viser le dossier actuel (après un déplacement, l'ancienne règle ne sert plus)
                        if (txt.IndexOf(Path.Combine(e.Dir, rel), StringComparison.OrdinalIgnoreCase) < 0) return false;
                    }
                }
                return true;
            }
            catch { return null; }
        }

        public static ReachResult Check(ServerEntry e)
        {
            var g = Catalog.Get(e.Game);
            var r = Servers.Rt(e.Id);
            var res = new ReachResult();
            Action<ReachStep> add = s => res.Steps.Add(s);

            // 1. le serveur tourne
            if (r.State != ServerState.Online)
            {
                add(new ReachStep(2, "Le serveur n'est pas en ligne", r.State == ServerState.Starting ? "Il démarre : refais le test dans une minute." : "Démarre-le, puis refais le test.", r.State == ServerState.Starting ? null : "start"));
                res.Verdict = "Non : le serveur n'est pas en ligne."; res.Tone = 2;
                return res;
            }
            add(new ReachStep(0, "Le serveur est en ligne", r.Since != null ? "Depuis " + r.Since.Value.ToString("HH:mm") + "." : null));

            // 2. à jour
            if (Watch.UpdateAvailable(e))
                add(new ReachStep(2, "Le serveur n'est pas à jour", "Steam a sorti la version " + e.LatestBuild + " (le serveur a la " + e.Build + ") : les potes à jour seront refusés. Arrête-le puis « Mettre à jour ».", "update"));

            // 3. il écoute bien ses ports sur ce PC
            var listening = Servers.LocalListeners();
            var ports = NetAccess.PortList(e);
            var deaf = ports.Where(p => !listening.Contains(p.Key)).ToList();
            if (deaf.Count == 0) add(new ReachStep(0, "Il écoute ses ports sur ce PC", string.Join(", ", ports.Select(p => p.Key + " " + p.Value))));
            else add(new ReachStep(1, "Port pas ouvert par le serveur", "Rien n'écoute " + string.Join(", ", deaf.Select(p => p.Key + " " + p.Value)) + " : le serveur n'a peut-être pas fini de démarrer, ou il utilise un autre port (regarde sa console)."));

            var n = NetAccess.Refresh();
            int q = g.QueryOffset >= 0 ? e.Port + g.QueryOffset : -1;
            if (q > 0)
            {
                var name = Query(n.LocalIp ?? "127.0.0.1", q, 1500) ?? Query("127.0.0.1", q, 1500);
                add(name != null ? new ReachStep(0, "Il répond sur le réseau de la maison", "« " + name + " » sur " + (n.LocalIp ?? "127.0.0.1") + ":" + q + ".")
                                 : new ReachStep(1, "Il ne répond pas à la question des listes de serveurs", "Sur " + (n.LocalIp ?? "") + ":" + q + ". Il est peut-être encore en train de charger."));
            }

            // 4. pare-feu de Windows
            var fw = FirewallOk(e, g);
            if (fw == true) add(new ReachStep(0, "Pare-feu de Windows réglé", "Une règle laisse entrer les joueurs vers ce serveur."));
            else if (fw == false) add(new ReachStep(1, "Pare-feu de Windows pas réglé pour ce dossier", "Windows peut bloquer les joueurs venus d'Internet. Arrête puis redémarre le serveur depuis MyDashboard : il redemande l'autorisation (une fenêtre de Windows).", "firewall"));
            else add(new ReachStep(3, "Pare-feu de Windows", "Pas pu le lire."));

            // 5. la box
            if (n.PublicIp == null) { add(new ReachStep(2, "Pas d'accès à Internet", "Ton adresse publique n'a pas pu être lue.")); }
            else if (n.Cgnat) add(new ReachStep(2, "Ta box n'a pas d'adresse publique à elle (CGNAT)", "Personne ne peut entrer depuis Internet, même ports ouverts. Demande une IPv4 « full stack » à ton opérateur (souvent gratuit)."));
            else
            {
                string detail;
                string st = NetAccess.PortState(e, out detail);
                var fb = FreeboxApi.Redirects;
                bool fbOk = fb != null && ports.All(p => fb.Any(x => x.Enabled && x.LanIp == n.LocalIp && p.Key >= x.WanStart && p.Key <= x.WanEnd && string.Equals(x.Proto, p.Value, StringComparison.OrdinalIgnoreCase)));
                if (st == "open" || fbOk) add(new ReachStep(0, "Ports ouverts sur la box", "Ils vont bien vers ce PC (" + n.LocalIp + ")."));
                else if (st == "conflict") add(new ReachStep(2, "Port déjà pris par un autre appareil de la maison", detail + ". Change le port de ce serveur dans ses Réglages."));
                else if (st == "nobox") add(new ReachStep(3, "Redirection des ports pas vérifiable", "Ta box ne répond pas à l'UPnP : vérifie dans son interface que " + string.Join(", ", ports.Select(p => p.Key + " " + p.Value)) + " vont vers " + n.LocalIp + "."));
                else if (st == "partial") add(new ReachStep(2, "Ports à moitié ouverts", (detail ?? "") + ".", "ports"));
                else if (st == "closed") add(new ReachStep(2, "Ports fermés sur la box", "Seul ton réseau local peut entrer.", "ports"));
                else add(new ReachStep(3, "La box n'a pas répondu comme prévu", detail));

                // 6. le vrai test : par l'adresse publique (si la box sait renvoyer vers la maison) et par Steam
                if (q > 0)
                {
                    var pubName = Query(n.PublicIp, q, 2500);
                    if (pubName != null) add(new ReachStep(0, "Il répond sur ton adresse publique", n.PublicIp + ":" + q + " → « " + pubName + " ». C'est ce que voient tes potes."));
                    else add(new ReachStep(3, "Pas de réponse sur ton adresse publique depuis ce PC", "Beaucoup de box ne renvoient pas vers la maison : ce n'est pas forcément un problème. Le test de Steam ci-dessous compte plus."));
                }
                if (q > 0)
                {
                    var list = SteamList(n.PublicIp);
                    if (list == null) add(new ReachStep(3, "Liste de Steam pas lue", "Les serveurs de Steam n'ont pas répondu."));
                    else if (list.ContainsKey(e.Port + g.JoinOffset) || list.ContainsKey(e.Port)) add(new ReachStep(0, "Steam voit ton serveur", "Il est dans la liste de Steam à ton adresse : tes potes peuvent le trouver et s'y connecter."));
                    else add(new ReachStep(1, "Steam ne voit pas (encore) ton serveur", "Il faut parfois quelques minutes après le démarrage. S'il n'y apparaît jamais, les ports ne sont sans doute pas ouverts jusqu'à ce PC."));
                }
            }

            // 7. ce qu'il faut leur donner
            if (g.HasPassword && !string.IsNullOrEmpty(e.Password)) add(new ReachStep(0, "Mot de passe", "Tes potes devront taper « " + e.Password + " »."));
            if (e.Whitelist) add(new ReachStep(1, "Liste blanche active", "Seuls les " + (e.Allowed ?? new List<AllowEntry>()).Count + " joueur(s) de la liste peuvent rester."));

            int worst = res.Steps.Max(s => s.Tone == 3 ? 0 : s.Tone);
            bool confirmed = res.Steps.Any(s => s.Tone == 0 && (s.Title.StartsWith("Steam voit") || s.Title.StartsWith("Il répond sur ton adresse publique")));
            var block = res.Steps.FirstOrDefault(s => s.Tone == 2);
            if (block != null) { res.Tone = 2; res.Verdict = "Non : " + block.Title.Substring(0, 1).ToLower() + block.Title.Substring(1) + "."; }
            else if (confirmed) { res.Tone = worst == 1 ? 1 : 0; res.Verdict = "Oui, tes potes peuvent entrer."; }
            else { res.Tone = 1; res.Verdict = "Sans doute, mais ce n'est pas vérifiable d'ici : demande à un pote d'essayer."; }
            return res;
        }
    }
}
