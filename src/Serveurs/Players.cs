using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace MyDashboard.ServeursApp
{
    /// <summary>Un joueur connecté.</summary>
    public class PlayerInfo
    {
        public string Id;        // ce qu'il faut pour l'expulser (SteamID, numéro de connexion, nom…)
        public string BanId;     // ce qu'il faut pour le bannir (souvent le même)
        public string Name;
        public int Ping = -1;
        public TimeSpan? Time;   // connecté depuis
    }

    /// <summary>Un joueur banni depuis MyDashboard (pour pouvoir le débannir).</summary>
    public class BanEntry
    {
        public string BanId, Name;
        public DateTime When;
    }

    /// <summary>Ce qu'il faut savoir d'un jeu pour gérer ses joueurs par la console à distance.</summary>
    public class PlayerDef
    {
        public string List;                          // commande qui liste les joueurs
        public Func<string, List<PlayerInfo>> Parse;
        public string[] Kick, Ban, Unban;            // modèles : {id} {ban} {name}
        public string Note;                          // remarque affichée sous la liste
    }

    public static class Players
    {
        const string KickReason = "Expulse par l'admin";
        const string BanReason = "Banni par l'admin";

        static readonly Dictionary<string, PlayerDef> defs = new Dictionary<string, PlayerDef>
        {
            { "rust", new PlayerDef {
                List = "playerlist", Parse = ParseRust,
                Kick = new[] { "kick \"{id}\" \"" + KickReason + "\"" },
                Ban = new[] { "banid {ban} \"{name}\" \"" + BanReason + "\"", "kick \"{id}\" \"" + BanReason + "\"", "server.writecfg" },
                Unban = new[] { "unban {ban}", "server.writecfg" } } },
            { "zomboid", new PlayerDef {
                List = "players", Parse = ParseDashList,
                Kick = new[] { "kickuser \"{name}\"" }, Ban = new[] { "banuser \"{name}\"" }, Unban = new[] { "unbanuser \"{name}\"" },
                Note = "Pour nommer un admin : setaccesslevel \"nom\" admin dans le champ de la console." } },
            { "palworld", new PlayerDef {
                List = "ShowPlayers", Parse = ParsePalworld,
                Kick = new[] { "KickPlayer {id}" }, Ban = new[] { "BanPlayer {id}" }, Unban = new[] { "UnBanPlayer {ban}" } } },
            { "7dtd", new PlayerDef {
                List = "lp", Parse = Parse7d,
                Kick = new[] { "kick {id} \"" + KickReason + "\"" }, Ban = new[] { "ban add {ban} 10 years \"" + BanReason + "\"" }, Unban = new[] { "ban remove {ban}" },
                Note = "Pour nommer un admin : admin add <id> 0 dans le champ de la console." } },
            { "ark", new PlayerDef {
                List = "ListPlayers", Parse = ParseArk,
                Kick = new[] { "KickPlayer {id}" }, Ban = new[] { "BanPlayer {id}" }, Unban = new[] { "UnbanPlayer {ban}" } } },
            { "cs2", new PlayerDef {
                List = "status", Parse = ParseCs2,
                Kick = new[] { "kickid {id}" },
                Note = "Counter-Strike 2 ne garde pas de liste de bannis sans plugin : on peut seulement expulser. Les bots ne sont pas listés." } },
            { "gmod", new PlayerDef {
                List = "status", Parse = ParseGmod,
                Kick = new[] { "kickid {id} \"" + KickReason + "\"" },
                Ban = new[] { "banid 0 {ban}", "writeid", "kickid {id} \"" + BanReason + "\"" },
                Unban = new[] { "removeid {ban}", "writeid" } } },
            { "conan", new PlayerDef {
                List = "listplayers", Parse = MoreGames.ParseConan,
                Kick = new[] { "kickplayer platformid {id} Expulse" },
                Ban = new[] { "banplayer platformid {ban} Banni" },
                Unban = new[] { "unbanplayer {ban}" } } },
            { "astroneer", new PlayerDef {
                List = "DSListPlayers", Parse = MoreGames.ParseAstro,
                Kick = new[] { "DSKickPlayerGuid {id}" },
                Ban = new[] { "DSSetPlayerCategoryForPlayerName \"{ban}\" Blacklisted", "DSKickPlayerGuid {id}" },
                Unban = new[] { "DSSetPlayerCategoryForPlayerName \"{ban}\" Unlisted" },
                Note = "Bannir met le joueur sur la liste noire du serveur, par son nom." } },
            { "l4d2", new PlayerDef {
                List = "status", Parse = ParseGmod,
                Kick = new[] { "kickid {id} \"" + KickReason + "\"" },
                Ban = new[] { "banid 0 {ban}", "writeid", "kickid {id} \"" + BanReason + "\"" },
                Unban = new[] { "removeid {ban}", "writeid" } } },
            { "tf2", new PlayerDef {
                List = "status", Parse = ParseGmod,
                Kick = new[] { "kickid {id} \"" + KickReason + "\"" },
                Ban = new[] { "banid 0 {ban}", "writeid", "kickid {id} \"" + BanReason + "\"" },
                Unban = new[] { "removeid {ban}", "writeid" } } },
            { "css", new PlayerDef {
                List = "status", Parse = ParseGmod,
                Kick = new[] { "kickid {id} \"" + KickReason + "\"" },
                Ban = new[] { "banid 0 {ban}", "writeid", "kickid {id} \"" + BanReason + "\"" },
                Unban = new[] { "removeid {ban}", "writeid" } } },
            { "dods", new PlayerDef {
                List = "status", Parse = ParseGmod,
                Kick = new[] { "kickid {id} \"" + KickReason + "\"" },
                Ban = new[] { "banid 0 {ban}", "writeid", "kickid {id} \"" + BanReason + "\"" },
                Unban = new[] { "removeid {ban}", "writeid" } } },
            { "arkse", new PlayerDef {
                List = "ListPlayers", Parse = ParseArk,
                Kick = new[] { "KickPlayer {id}" }, Ban = new[] { "BanPlayer {id}" }, Unban = new[] { "UnbanPlayer {ban}" } } },
            { "minecraft", new PlayerDef {
                List = "list", Parse = ParseMinecraft,
                Kick = new[] { "kick {name} " + KickReason }, Ban = new[] { "ban {name} " + BanReason }, Unban = new[] { "pardon {name}" },
                Note = "Pour nommer un admin : op TonPseudo dans le champ de la console." } },
            { "factorio", new PlayerDef {
                List = "/players online", Parse = ParseFactorio,
                Kick = new[] { "/kick {name} " + KickReason }, Ban = new[] { "/ban {name} " + BanReason }, Unban = new[] { "/unban {name}" },
                Note = "Pour nommer un admin : /promote TonPseudo dans le champ de la console." } },
            { "test", new PlayerDef {
                List = "joueurs", Parse = ParseDashList,
                Kick = new[] { "kick {name}" }, Ban = new[] { "ban {name}" }, Unban = new[] { "unban {name}" } } },
        };

        static readonly Dictionary<string, string> noList = new Dictionary<string, string>
        {
            { "valheim", "Valheim n'a pas de console à distance, donc pas de liste des joueurs ici. Pour bannir quelqu'un ou le nommer admin, ajoute son identifiant (SteamID ou PlayFab, visible dans la console) dans bannedlist.txt ou adminlist.txt (Réglages → Fichiers de config). Un admin peut aussi taper kick / ban dans la console du jeu (F5)." },
            { "enshrouded", "Enshrouded ne donne pas la liste des joueurs. Les droits (construire, inviter, gérer) se règlent par mots de passe de groupe dans enshrouded_server.json (Réglages → Fichiers de config)." },
            { "sotf", "Sons of the Forest n'a pas de console à distance, donc pas de liste des joueurs ici. Les admins (ownerswhitelist.txt, Réglages → Fichiers de config) expulsent et bannissent depuis le jeu." },
            { "terraria", "Le serveur Terraria ne renvoie pas la liste des joueurs ici : tape « playing » dans la console, la réponse s'affiche dans le journal. Pour expulser ou bannir : « kick Pseudo » ou « ban Pseudo » dans la console. Les bannis sont dans banlist.txt (Réglages → Fichiers de config)." },
            { "tmodloader", "Le serveur ne renvoie pas la liste des joueurs ici : tape « playing » dans la console, la réponse s'affiche dans le journal. Pour expulser ou bannir : « kick Pseudo » ou « ban Pseudo » dans la console. Les bannis sont dans banlist.txt (Réglages → Fichiers de config)." },
            { "abiotic", "Abiotic Factor n'a pas de console : on gère les joueurs en jeu (Échap → gestion des joueurs), une fois admin avec le mot de passe admin. Les modérateurs et les bannis sont aussi dans Admin.ini (Réglages → Fichiers de config), à modifier serveur arrêté." },
            { "dst", "Le serveur ne renvoie pas la liste des joueurs ici : tape c_listallplayers() dans la console, la réponse s'affiche dans le journal avec l'identifiant KU_ de chacun. Expulser : TheNet:Kick(\"KU_…\"). Bannir : TheNet:Ban(\"KU_…\"). Les bannis sont dans blocklist.txt (Réglages → Fichiers de config)." },
            { "theforest", "The Forest n'a pas de console : celui qui a rejoint avec le mot de passe admin peut expulser ou bannir depuis le chat du jeu : /kick, /ban et /unban suivis de l'identifiant Steam du joueur." },
            { "unturned", "Le serveur ne renvoie pas la liste des joueurs ici : tape Players dans la console, la réponse s'affiche dans le journal avec le SteamID de chacun. Expulser : Kick SteamID/Raison. Bannir : Ban SteamID/Raison/Durée en secondes. Débannir : Unban SteamID." },
            { "soulmask", "La liste des joueurs de Soulmask ne se lit pas encore ici : tape lp dans la console pour la voir. Expulser et bannir se font en jeu, une fois admin (gm key et le mot de passe admin dans la console du jeu)." },
            { "corekeeper", "Core Keeper n'a pas de console : admin, expulsion et bannissement se font en jeu, dans le menu pause." },
            { "satisfactory", "Satisfactory se gère depuis le jeu : le premier qui se connecte réclame le serveur et en devient l'admin (Gestionnaire de serveur), avec la liste des joueurs." },
            { "vrising", "La console à distance de V Rising ne donne pas la liste des joueurs. Les admins (adminlist.txt, Réglages → Fichiers de config) expulsent et bannissent depuis la console du jeu (touche ²), après la commande adminauth." },
        };

        /// <summary>Minecraft : « There are 2 of a max of 20 players online: Steve, Alex ».</summary>
        public static List<PlayerInfo> ParseMinecraft(string reply)
        {
            var l = new List<PlayerInfo>();
            var t = Regex.Replace(reply ?? "", "§.", "");   // codes de couleur
            int i = t.IndexOf("online:", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return l;
            foreach (var n in t.Substring(i + 7).Split(new[] { ',', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var name = n.Trim();
                if (Regex.IsMatch(name, "^[A-Za-z0-9_]{2,16}$")) l.Add(new PlayerInfo { Id = name, BanId = name, Name = name });
            }
            return l;
        }

        /// <summary>Factorio : « Online players (2): » puis une ligne « Nom (online) » par joueur.</summary>
        public static List<PlayerInfo> ParseFactorio(string reply)
        {
            var l = new List<PlayerInfo>();
            foreach (var raw in (reply ?? "").Replace("\r", "").Split('\n'))
            {
                var m = Regex.Match(raw, @"^\s+(\S.*?)\s*\(online\)\s*$");
                if (m.Success) { var n = m.Groups[1].Value.Trim(); l.Add(new PlayerInfo { Id = n, BanId = n, Name = n }); }
            }
            return l;
        }

        public static PlayerDef Def(string game) { PlayerDef d; return defs.TryGetValue(game, out d) ? d : null; }
        public static string NoListNote(string game) { string n; return noList.TryGetValue(game, out n) ? n : null; }

        // ================================================================== actions

        static string[] Fill(string[] tpl, PlayerInfo p)
        {
            string name = Tidy(p.Name);
            return tpl.Select(t => t.Replace("{id}", Tidy(p.Id)).Replace("{ban}", Tidy(p.BanId ?? p.Id)).Replace("{name}", name)).ToArray();
        }

        /// <summary>Texte venu du jeu (pseudo, identifiant) avant de le mettre dans une commande : sans guillemet,
        /// point-virgule, retour à la ligne ni caractère de contrôle.</summary>
        public static string Tidy(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in s ?? "") if (c != '"' && c != ';' && !char.IsControl(c)) sb.Append(c);
            return sb.ToString();
        }

        /// <summary>Demande la liste au serveur (bloquant). Lève une exception si la console ne répond pas.</summary>
        public static List<PlayerInfo> Fetch(ServerEntry e)
        {
            var g = Catalog.Get(e.Game); var d = Def(e.Game);
            if (d == null) return null;
            var reply = RemoteConsole.Send(g.Rcon, e.RconPort, e.RconPassword, d.List);
            return d.Parse(reply ?? "");
        }

        /// <summary>Relit la liste en tâche de fond et la range dans le Runtime.</summary>
        public static void RefreshAsync(ServerEntry e, Runtime r)
        {
            if (Def(e.Game) == null || r.PlayersBusy) return;
            r.PlayersBusy = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var l = Fetch(e); r.Players = l; r.PlayersError = null;
                    if (l != null) { History.Update(e, l, DateTime.Now); History.Enforce(e, l); }
                }
                catch (Exception ex) { r.PlayersError = ex.Message; }
                finally { r.PlayersAt = DateTime.Now; r.PlayersBusy = false; }
            });
        }

        public static string Kick(ServerEntry e, PlayerInfo p)
        {
            var d = Def(e.Game); if (d == null || d.Kick == null) return "pas possible avec ce jeu";
            try { RemoteConsole.Send(Catalog.Get(e.Game).Rcon, e.RconPort, e.RconPassword, Fill(d.Kick, p)); Forget(e, p); return null; }
            catch (Exception ex) { return ex.Message; }
        }

        public static string Ban(ServerEntry e, PlayerInfo p)
        {
            var d = Def(e.Game); if (d == null || d.Ban == null) return "pas possible avec ce jeu";
            try
            {
                RemoteConsole.Send(Catalog.Get(e.Game).Rcon, e.RconPort, e.RconPassword, Fill(d.Ban, p));
                string id = p.BanId ?? p.Id;
                e.Bans.RemoveAll(b => b.BanId == id);
                e.Bans.Insert(0, new BanEntry { BanId = id, Name = p.Name, When = DateTime.Now });
                Servers.Save();
                Forget(e, p);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        /// <summary>Débannit. Le serveur doit tourner (la commande passe par sa console).</summary>
        public static string Unban(ServerEntry e, BanEntry b)
        {
            var d = Def(e.Game); if (d == null || d.Unban == null) return "pas possible avec ce jeu";
            try
            {
                RemoteConsole.Send(Catalog.Get(e.Game).Rcon, e.RconPort, e.RconPassword, Fill(d.Unban, new PlayerInfo { Id = b.BanId, BanId = b.BanId, Name = b.Name }));
                e.Bans.RemoveAll(x => x.BanId == b.BanId);
                Servers.Save();
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        static void Forget(ServerEntry e, PlayerInfo p)
        {
            var r = Servers.Rt(e.Id);
            var l = r.Players;
            if (l != null) r.Players = l.Where(x => x.Id != p.Id).ToList();
        }

        // ================================================================== lecture des réponses de chaque jeu

        static IEnumerable<string> Lines(string s) { return s.Replace("\r", "").Split('\n'); }

        static TimeSpan? Clock(string s)
        {
            var parts = s.Split(':');
            int a, b, c;
            if (parts.Length == 2 && int.TryParse(parts[0], out a) && int.TryParse(parts[1], out b)) return new TimeSpan(0, a, b);
            if (parts.Length == 3 && int.TryParse(parts[0], out a) && int.TryParse(parts[1], out b) && int.TryParse(parts[2], out c)) return new TimeSpan(a, b, c);
            return null;
        }

        /// <summary>Rust : « playerlist » renvoie un tableau JSON.</summary>
        public static List<PlayerInfo> ParseRust(string s)
        {
            var l = new List<PlayerInfo>();
            var arr = new JavaScriptSerializer().DeserializeObject(s.Trim()) as object[];
            if (arr == null) return l;
            foreach (var o in arr)
            {
                var d = o as Dictionary<string, object>; if (d == null) continue;
                object v;
                var p = new PlayerInfo
                {
                    Id = d.TryGetValue("SteamID", out v) ? Convert.ToString(v, CultureInfo.InvariantCulture) : null,
                    Name = d.TryGetValue("DisplayName", out v) ? Convert.ToString(v) : "?"
                };
                p.BanId = p.Id;
                if (d.TryGetValue("Ping", out v)) try { p.Ping = Convert.ToInt32(v); } catch { }
                if (d.TryGetValue("ConnectedSeconds", out v)) try { p.Time = TimeSpan.FromSeconds(Convert.ToDouble(v, CultureInfo.InvariantCulture)); } catch { }
                if (p.Id != null) l.Add(p);
            }
            return l;
        }

        /// <summary>Zomboid (et le faux serveur) : « Players connected (2): » puis une ligne « -nom » par joueur.</summary>
        public static List<PlayerInfo> ParseDashList(string s)
        {
            return Lines(s).Where(x => x.StartsWith("-") && x.Trim().Length > 1)
                .Select(x => x.Substring(1).Trim()).Select(n => new PlayerInfo { Id = n, BanId = n, Name = n }).ToList();
        }

        /// <summary>Palworld : « name,playeruid,steamid » puis une ligne par joueur.</summary>
        public static List<PlayerInfo> ParsePalworld(string s)
        {
            var l = new List<PlayerInfo>();
            foreach (var line in Lines(s))
            {
                var t = line.Trim(); if (t.Length == 0 || t.StartsWith("name,")) continue;
                var parts = t.Split(',');
                if (parts.Length < 3) continue;
                string steam = parts[parts.Length - 1].Trim();
                string name = string.Join(",", parts.Take(parts.Length - 2)).Trim();
                if (steam.Length == 0 || steam == "00000000") continue;   // joueur pas encore chargé
                l.Add(new PlayerInfo { Id = steam, BanId = steam, Name = name });
            }
            return l;
        }

        static readonly Regex r7d = new Regex(@"^\s*\d+\.\s*id=(\d+),\s*(.*?),\s*pos=", RegexOptions.Compiled);

        /// <summary>7 Days : « 0. id=171, Nom, pos=(…), …, pltfmid=Steam_7656…, …, ping=12 ».</summary>
        public static List<PlayerInfo> Parse7d(string s)
        {
            var l = new List<PlayerInfo>();
            foreach (var line in Lines(s))
            {
                var m = r7d.Match(line); if (!m.Success) continue;
                var p = new PlayerInfo { Id = m.Groups[1].Value, Name = m.Groups[2].Value.Trim() };
                var pf = Regex.Match(line, @"pltfmid=([^,\s]+)", RegexOptions.RightToLeft); p.BanId = pf.Success ? pf.Groups[1].Value : p.Id;
                var pg = Regex.Match(line, @"ping=(\d+)"); if (pg.Success) p.Ping = int.Parse(pg.Groups[1].Value);
                l.Add(p);
            }
            return l;
        }

        static readonly Regex rArk = new Regex(@"^\s*\d+\.\s*(.+?),\s*([0-9a-fA-F]{32})\s*$", RegexOptions.Compiled);

        /// <summary>Ark : « 0. Nom, 0002b3…(32 car.) » ou « No Players Connected ».</summary>
        public static List<PlayerInfo> ParseArk(string s)
        {
            var l = new List<PlayerInfo>();
            foreach (var line in Lines(s))
            {
                var m = rArk.Match(line); if (!m.Success) continue;
                l.Add(new PlayerInfo { Id = m.Groups[2].Value, BanId = m.Groups[2].Value, Name = m.Groups[1].Value.Trim() });
            }
            return l;
        }

        static readonly Regex rCs2 = new Regex(@"^\s*(\d+)\s+(\S+)\s+(\d+)\s+\d+\s+\S+\s+\d+\s+(\S+)\s+'(.*)'\s*$", RegexOptions.Compiled);

        /// <summary>CS2 : bloc « ---------players-------- » de « status » (les bots n'ont pas d'adresse et ne passent pas).</summary>
        public static List<PlayerInfo> ParseCs2(string s)
        {
            var l = new List<PlayerInfo>();
            foreach (var line in Lines(s))
            {
                var m = rCs2.Match(line); if (!m.Success) continue;
                if (m.Groups[1].Value == "65535" || m.Groups[5].Value.Length == 0) continue;
                var p = new PlayerInfo { Id = m.Groups[1].Value, Name = m.Groups[5].Value, Time = Clock(m.Groups[2].Value) };
                p.Ping = int.Parse(m.Groups[3].Value);
                l.Add(p);
            }
            return l;
        }

        static readonly Regex rGmod = new Regex("^#\\s*(\\d+)\\s+(?:\\d+\\s+)?\"(.*)\"\\s+(\\S+)\\s+(\\S+)\\s+(\\d+)\\s+\\d+\\s+\\w+", RegexOptions.Compiled);

        /// <summary>Garry's Mod : « # userid name uniqueid connected ping loss state adr ».</summary>
        public static List<PlayerInfo> ParseGmod(string s)
        {
            var l = new List<PlayerInfo>();
            foreach (var line in Lines(s))
            {
                var m = rGmod.Match(line); if (!m.Success) continue;
                if (m.Groups[3].Value == "BOT") continue;
                l.Add(new PlayerInfo { Id = m.Groups[1].Value, Name = m.Groups[2].Value, BanId = m.Groups[3].Value, Time = Clock(m.Groups[4].Value), Ping = int.Parse(m.Groups[5].Value) });
            }
            return l;
        }
    }
}
