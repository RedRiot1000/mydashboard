using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace MyDashboard.ServeursApp
{
    /// <summary>--serveurs-test &lt;fichier&gt; : vérifie le catalogue et pilote un faux serveur (aucun téléchargement).</summary>
    public static class SelfTest
    {
        public static void Run(string outFile)
        {
            var log = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (cond, what) => { if (cond) ok++; else ko++; log.AppendLine((cond ? "OK   " : "ÉCHEC ") + what); };
            string root = Path.Combine(Path.GetTempPath(), "md-serveurs-test-" + DateTime.Now.ToString("HHmmss"));
            Directory.CreateDirectory(root);
            Servers.UseDataDir(Path.Combine(root, "donnees"));
            try
            {
                // ---------------------------------------------------------- catalogue
                foreach (var g in Catalog.Visible)
                {
                    string dir = Path.Combine(root, g.Id);
                    Directory.CreateDirectory(dir);
                    var e = Servers.Create(g, "Serveur de Scotty & co", dir, "secret123", g.DefaultPlayers, g.WorldDefault, null, null);
                    try
                    {
                        if (g.Id == "zomboid")
                            File.WriteAllText(Path.Combine(dir, "StartServer64.bat"), "@setlocal enableextensions\r\n@cd /d \"%~dp0\"\r\n\".\\jre64\\bin\\java.exe\" -Djava.awt.headless=true -Dzomboid.steam=1 -Xms16g -Xmx16g -Djava.library.path=natives/;. -cp java/;java/projectzomboid.jar zombie.network.GameServer -statistic 0 %1 %2\r\nPAUSE\r\n");
                        if (g.Id == "palworld")
                            File.WriteAllText(Path.Combine(dir, "DefaultPalWorldSettings.ini"), "; This configuration file is a sample\r\n[/Script/Pal.PalGameWorldSettings]\r\nOptionSettings=(Difficulty=None,ServerPlayerMaxNum=32,ServerName=\"Default Palworld Server\",ServerDescription=\"\",AdminPassword=\"\",ServerPassword=\"\",PublicPort=8211,PublicIP=\"\",RCONEnabled=False,RCONPort=25575,Region=\"\")\r\n");
                        if (g.Id == "7dtd")
                            File.WriteAllText(Path.Combine(dir, "serverconfig.xml"), "<?xml version=\"1.0\"?>\r\n<ServerSettings>\r\n\t<property name=\"ServerName\" value=\"My Game Host\"/>\r\n\t<property name=\"ServerPort\" value=\"26900\"/>\r\n\t<!-- <property name=\"UserDataFolder\" value=\"absolute path\" /> -->\r\n\t<property name=\"TelnetEnabled\" value=\"false\"/>\r\n</ServerSettings>\r\n");
                        if (g.Prepare != null) g.Prepare(e);
                        string a = g.Args(e);
                        check(a != null && (a.Length == 0 || g.Id == "zomboid" || a.Contains(e.Port.ToString()) || g.Id == "enshrouded" || g.Id == "7dtd" || g.Id == "vrising"), g.Name + " : ligne de commande → " + (a.Length > 160 ? a.Substring(0, 160) + "…" : a));
                        check(!a.Contains("&"), g.Name + " : caractères dangereux retirés du nom");
                    }
                    catch (Exception ex) { check(false, g.Name + " : " + ex.Message); }
                }
                var pz = Servers.Data.Servers.First(s => s.Game == "zomboid");
                var pzArgs = Catalog.ZomboidArgs(pz);
                check(pzArgs.Contains("-Xmx8g") && pzArgs.Contains("-Xms2g") && !pzArgs.Contains("%1") && pzArgs.Contains("deployment.user.cachedir") && pzArgs.Contains("-adminpassword"), "Zomboid : mémoire, dossier et mot de passe admin dans la ligne java");
                var pzIni = File.ReadAllText(Path.Combine(pz.Dir, "Zomboid", "Server", "mydashboard.ini"));
                check(pzIni.Contains("RCONPassword=" + pz.RconPassword) && pzIni.Contains("Password=secret123"), "Zomboid : fichier ini écrit");
                var pw = Servers.Data.Servers.First(s => s.Game == "palworld");
                var pwIni = File.ReadAllText(Path.Combine(pw.Dir, "Pal", "Saved", "Config", "WindowsServer", "PalWorldSettings.ini"));
                check(pwIni.Contains("RCONEnabled=True") && pwIni.Contains("ServerPassword=\"secret123\"") && pwIni.Contains("AdminPassword=\"" + pw.RconPassword + "\"") && pwIni.Contains("ServerName=\"Serveur de Scotty  co\""), "Palworld : réglages modifiés dans OptionSettings");
                var sd = Servers.Data.Servers.First(s => s.Game == "7dtd");
                var sdX = File.ReadAllText(Path.Combine(sd.Dir, "mydashboard_config.xml"));
                check(sdX.Contains("\"TelnetEnabled\" value=\"true\"") && sdX.Contains("name=\"UserDataFolder\" value=\"" + Path.Combine(sd.Dir, "UserData")) && sdX.Contains("<!-- <property name=\"UserDataFolder\""), "7 Days : config copiée et modifiée (commentaires intacts)");
                var en = Servers.Data.Servers.First(s => s.Game == "enshrouded");
                var enJ = File.ReadAllText(Path.Combine(en.Dir, "enshrouded_server.json"));
                check(enJ.Contains("\"queryPort\": " + (en.Port + 1)) && enJ.Contains("\"Friend\""), "Enshrouded : json écrit");
                Catalog.EnshroudedPrepare(en);
                check(File.ReadAllText(Path.Combine(en.Dir, "enshrouded_server.json")).Contains("secret123"), "Enshrouded : json relu et modifié");
                var vr = Servers.Data.Servers.First(s => s.Game == "vrising");
                var vrJ = File.ReadAllText(Path.Combine(vr.Dir, "save-data", "Settings", "ServerHostSettings.json"));
                check(vrJ.Contains("\"Rcon\"") && vrJ.Contains(vr.RconPassword), "V Rising : réglages + console à distance");
                var cs = Servers.Data.Servers.First(s => s.Game == "cs2"); var gm = Servers.Data.Servers.First(s => s.Game == "gmod");
                check(cs.RconPort == cs.Port && gm.Port != cs.Port, "CS2 et Garry's Mod : ports différents (" + cs.Port + " / " + gm.Port + ")");
                var used = new HashSet<int>(); bool clash = false;
                foreach (var s in Servers.Data.Servers) { var u = Servers.UsedPorts(s); if (u.Overlaps(used)) clash = true; used.UnionWith(u); }
                check(!clash, "Aucun port partagé entre les " + Servers.Data.Servers.Count + " serveurs");

                // ---------------------------------------------------------- options de l'étape 2
                Func<string, ServerEntry> S = id => Servers.Data.Servers.First(s => s.Game == id);
                var ru = S("rust");
                check(Catalog.Get("rust").Args(ru).Contains("+server.worldsize 3500") && !Catalog.Get("rust").Args(ru).Contains("pve"), "Rust : valeurs par défaut sans réglage");
                ru.Options = new Dictionary<string, string> { { "worldsize", "4250" }, { "pve", "true" }, { "decay", "false" }, { "description", "Salut \"les\" potes" } };
                var ra = Catalog.Get("rust").Args(ru);
                check(ra.Contains("+server.worldsize 4250") && ra.Contains("+server.pve true") && ra.Contains("+decay.scale 0") && ra.Contains("+server.description \"Salut les potes\""), "Rust : options dans la ligne de lancement");
                pw.Options = new Dictionary<string, string> { { "ExpRate", "2,5" }, { "DeathPenalty", "Item" }, { "bEnableInvaderEnemy", "false" } };
                Catalog.PalworldPrepare(pw);
                pwIni = File.ReadAllText(Path.Combine(pw.Dir, "Pal", "Saved", "Config", "WindowsServer", "PalWorldSettings.ini"));
                check(pwIni.Contains("ExpRate=2.5") && pwIni.Contains("DeathPenalty=Item") && pwIni.Contains("bEnableInvaderEnemy=False") && pwIni.Contains("RCONEnabled=True"), "Palworld : options écrites (ExpRate=2.5, DeathPenalty=Item)");
                sd.Options = new Dictionary<string, string> { { "GameWorld", "RWG" }, { "WorldGenSize", "8192" }, { "BloodMoonFrequency", "3" } };
                Catalog.SevenDaysPrepare(sd);
                sdX = File.ReadAllText(Path.Combine(sd.Dir, "mydashboard_config.xml"));
                check(sdX.Contains("name=\"GameWorld\" value=\"RWG\"") && sdX.Contains("name=\"WorldGenSize\" value=\"8192\"") && sdX.Contains("name=\"BloodMoonFrequency\" value=\"3\"") && sdX.Contains("\"ServerName\" value=\"Serveur de Scotty  co\""), "7 Days : options écrites dans la config");
                var csE = S("cs2"); csE.Options = new Dictionary<string, string> { { "mode", "deathmatch" }, { "bots", "false" } };
                var csA = Catalog.Get("cs2").Args(csE);
                check(csA.Contains("+game_type 1 +game_mode 2") && csA.Contains("+bot_quota 0"), "CS2 : mode match à mort sans bots");
                var gmE = S("gmod"); gmE.Options = new Dictionary<string, string> { { "gamemode", "terrortown" }, { "collection", "123456789" }, { "authkey", "ABCDEF0123" } };
                var gmA = Catalog.Get("gmod").Args(gmE);
                check(gmA.Contains("+gamemode terrortown") && gmA.Contains("+host_workshop_collection 123456789") && gmA.Contains("-authkey ABCDEF0123"), "Garry's Mod : mode + collection Workshop");
                var arE = S("ark"); arE.Options = new Dictionary<string, string> { { "pve", "true" }, { "XPMultiplier", "3" }, { "mods", "928708, 929420" }, { "nobattleye", "true" } };
                var arA = Catalog.Get("ark").Args(arE);
                check(arA.Contains("?ServerPVE=True") && arA.Contains("?XPMultiplier=3.0") && arA.Contains("-mods=928708,929420") && arA.Contains("-NoBattlEye"), "Ark : PvE, multiplicateur, mods CurseForge, sans BattlEye");
                var sfE = S("satisfactory"); sfE.MaxPlayers = 8;
                check(Catalog.Get("satisfactory").Args(sfE).Contains("MaxPlayers=8"), "Satisfactory : nombre de joueurs");
                var vhE = S("valheim"); vhE.Options = new Dictionary<string, string> { { "public", "false" }, { "preset", "hard" }, { "crossplay", "true" } };
                var vhA = Catalog.Get("valheim").Args(vhE);
                check(vhA.Contains("-public 0") && vhA.Contains("-preset hard") && vhA.Contains("-crossplay") && vhA.Contains("-saveinterval 1800"), "Valheim : options");
                var zE = S("zomboid"); zE.Options = new Dictionary<string, string> { { "PVP", "false" }, { "WorkshopItems", "2392709985;2169435993" } };
                File.AppendAllText(Path.Combine(zE.Dir, "Zomboid", "Server", "mydashboard.ini"), "SpawnItems=\r\nMods=ancienmod\r\n");
                Catalog.Get("zomboid").Prepare(zE);
                pzIni = File.ReadAllText(Path.Combine(zE.Dir, "Zomboid", "Server", "mydashboard.ini"));
                check(pzIni.Contains("PVP=false") && pzIni.Contains("WorkshopItems=2392709985;2169435993") && pzIni.Contains("Mods=ancienmod"), "Zomboid : options écrites, Mods pas touché s'il n'est pas réglé");
                foreach (var gg in Catalog.Visible)
                    foreach (var o in gg.Options)
                        if (o.Check(o.Default) != null) check(false, gg.Name + " : valeur par défaut refusée pour " + o.Key);
                check(new OptionDef { Label = "X", Kind = OptKind.Int, Min = 1, Max = 5 }.Check("9") != null && OptionDef.Num("a", "A", "1", null).Check("2,5") == null, "Vérification des valeurs saisies");

                // ---------------------------------------------------------- réseau (sans toucher à la box)
                check(NetAccess.SsdpLocation("HTTP/1.1 200 OK\r\nCACHE-CONTROL: max-age=1800\r\nLocation: http://192.168.1.254:5678/desc.xml\r\nST: urn:x\r\n\r\n") == "http://192.168.1.254:5678/desc.xml", "UPnP : adresse de la box lue dans la réponse SSDP");
                var descXml = "<?xml version=\"1.0\"?><root xmlns=\"urn:schemas-upnp-org:device-1-0\"><device><friendlyName>Freebox Server</friendlyName><manufacturer>Free</manufacturer><modelName>fbxgw</modelName>"
                    + "<deviceList><device><serviceList><service><serviceType>urn:schemas-upnp-org:service:WANCommonInterfaceConfig:1</serviceType><controlURL>/ctl/CmnIfCfg</controlURL></service>"
                    + "<service><serviceType>urn:schemas-upnp-org:service:WANIPConnection:1</serviceType><controlURL>/ctl/IPConn</controlURL></service></serviceList></device></deviceList></device></root>";
                var igd = NetAccess.ParseDescription(descXml, "http://192.168.1.254:5678/desc.xml");
                check(igd != null && igd.ControlUrl == "http://192.168.1.254:5678/ctl/IPConn" && igd.ServiceType.EndsWith("WANIPConnection:1") && igd.Name == "Freebox Server", "UPnP : description de la box comprise (" + (igd == null ? "rien" : igd.Name + ", " + igd.ControlUrl) + ")");
                int fc; string fd;
                check(NetAccess.ParseFault("<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\"><s:Body><s:Fault><detail><UPnPError xmlns=\"urn:schemas-upnp-org:control-1-0\"><errorCode>718</errorCode><errorDescription>ConflictInMappingEntry</errorDescription></UPnPError></detail></s:Fault></s:Body></s:Envelope>", out fc, out fd) && fc == 718 && fd == "ConflictInMappingEntry", "UPnP : erreur de la box comprise (718)");
                var vals = NetAccess.ParseValues("<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\"><s:Body><u:GetExternalIPAddressResponse xmlns:u=\"urn:x\"><NewExternalIPAddress>82.64.1.2</NewExternalIPAddress></u:GetExternalIPAddressResponse></s:Body></s:Envelope>");
                check(vals.ContainsKey("NewExternalIPAddress") && vals["NewExternalIPAddress"] == "82.64.1.2", "UPnP : réponse de la box lue");
                check(NetAccess.IsPrivate("192.168.1.10") && NetAccess.IsPrivate("100.70.3.4") && NetAccess.IsPrivate("10.0.0.1") && !NetAccess.IsPrivate("82.64.1.2") && !NetAccess.IsPrivate("172.32.0.1"), "Adresses privées et CGNAT reconnues");
                var en2 = Servers.Data.Servers.First(s => s.Game == "enshrouded");
                check(NetAccess.PortList(S("7dtd")).Count == 4 && Catalog.Get("enshrouded").JoinOffset == 1, "Ports à ouvrir : 7 Days en a 4 (TCP+UDP), Enshrouded donne le port de requête");

                // ---------------------------------------------------------- mods (hors ligne : zips fabriqués ici)
                Func<string, string[], string> mkzip = (name, items) =>
                {
                    var zp = Path.Combine(root, name);
                    using (var fs = new FileStream(zp, FileMode.Create))
                    using (var za = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create))
                        for (int k = 0; k < items.Length; k += 2)
                            using (var w = new StreamWriter(za.CreateEntry(items[k]).Open())) w.Write(items[k + 1]);
                    return zp;
                };
                var vh = S("valheim");
                var tz = mkzip("Auteur-Better_Things-1.2.0.zip", new[] { "manifest.json", "{\"name\":\"Better_Things\",\"version_number\":\"1.2.0\",\"dependencies\":[]}",
                    "icon.png", "x", "README.md", "# lis-moi", "plugins/BetterThings.dll", "dll", "config/better.cfg", "reglage=1" });
                string me = Mods.AddFile(vh, tz);
                string tsDir = Path.Combine(vh.Dir, "BepInEx", "plugins", "Auteur-Better_Things");
                check(me == null && File.Exists(Path.Combine(tsDir, "BetterThings.dll")) && File.Exists(Path.Combine(tsDir, "manifest.json")) && !File.Exists(Path.Combine(tsDir, "icon.png"))
                    && File.Exists(Path.Combine(vh.Dir, "BepInEx", "config", "better.cfg")), "Mod Thunderstore rangé comme un gestionnaire de mods (plugins, config)" + (me == null ? "" : " — " + me));
                File.WriteAllText(Path.Combine(vh.Dir, "BepInEx", "config", "better.cfg"), "reglage=2");
                Mods.AddFile(vh, tz);
                check(File.ReadAllText(Path.Combine(vh.Dir, "BepInEx", "config", "better.cfg")) == "reglage=2", "Réinstaller un mod garde sa config réglée");
                var ml = Mods.List(vh);
                check(ml.Count == 1 && ml[0].Display == "Better Things" && ml[0].Version == "1.2.0" && ml[0].Enabled, "Liste des mods : nom et version lus dans le manifeste");
                check(Mods.SetEnabled(vh, ml[0], false) == null && !Directory.Exists(tsDir) && Mods.List(vh).Single().Enabled == false, "Mettre un mod de côté (rien d'effacé)");
                check(Mods.SetEnabled(vh, Mods.List(vh)[0], true) == null && Directory.Exists(tsDir) && Mods.List(vh).Single().Enabled, "Le réactiver");
                var lz = mkzip("bep.zip", new[] { "BepInExPack_Valheim/BepInEx/core/BepInEx.Preloader.dll", "x", "BepInExPack_Valheim/winhttp.dll", "x", "icon.png", "x" });
                using (var za = System.IO.Compression.ZipFile.OpenRead(lz)) Mods.ExtractLoader(za, vh.Dir, "BepInExPack_Valheim/");
                check(Mods.Def("valheim").Loader.IsInstalled(vh) && File.Exists(Path.Combine(vh.Dir, "winhttp.dll")) && !File.Exists(Path.Combine(vh.Dir, "icon.png")), "Chargeur BepInEx : contenu du paquet posé à la racine du serveur");

                var m7d = S("7dtd");
                string e1 = Mods.AddFile(m7d, mkzip("Plus de zombies.zip", new[] { "ModInfo.xml", "<xml><DisplayName value=\"Plus de zombies\" /><Version value=\"2.1\" /></xml>", "Config/entityclasses.xml", "<x/>" }));
                string e2 = Mods.AddFile(m7d, mkzip("cool.zip", new[] { "CoolMod/ModInfo.xml", "<xml/>", "CoolMod/Config/a.xml", "<x/>" }));
                string e3 = Mods.AddFile(m7d, mkzip("piege.zip", new[] { "../../evade.txt", "x", "Piege/ModInfo.xml", "<xml/>" }));
                var sl = Mods.List(m7d);
                check(e1 == null && e2 == null && File.Exists(Path.Combine(m7d.Dir, "Mods", "Plus de zombies", "ModInfo.xml")) && File.Exists(Path.Combine(m7d.Dir, "Mods", "CoolMod", "Config", "a.xml"))
                    && sl.Any(m => m.Display == "Plus de zombies" && m.Version == "2.1"), "7 Days : zip à plat rangé dans un dossier, zip avec dossier gardé tel quel");
                check(!File.Exists(Path.Combine(root, "evade.txt")) && !File.Exists(Path.Combine(m7d.Dir, "evade.txt")), "Zip piégé (« ..\\ ») : rien n'est écrit en dehors du dossier des mods");

                var mru = S("rust");
                string mcs = Path.Combine(root, "Kits.cs"); File.WriteAllText(mcs, "// plugin");
                string tx = Path.Combine(root, "notes.txt"); File.WriteAllText(tx, "x");
                check(Mods.AddFile(mru, mcs) == null && File.Exists(Path.Combine(mru.Dir, "oxide", "plugins", "Kits.cs")) && Mods.AddFile(mru, tx) != null, "Rust : plugin .mcs ajouté, fichier inconnu refusé");
                var um = Mods.ParseUmod("{\"current_page\":1,\"data\":[{\"name\":\"Kits\",\"title\":\"Kits\",\"description\":\"Create kits\",\"author\":\"k1lly0u\",\"latest_release_version\":\"4.4.0\",\"downloads_shortened\":\"1.2M\",\"download_url\":\"https://umod.org/plugins/Kits.cs\"},{\"name\":\"NoUrl\",\"title\":\"No Url\"}]}");
                check(um.Count == 2 && um[0].Version == "4.4.0" && um[1].DownloadUrl == "https://umod.org/plugins/NoUrl.cs", "uMod : résultats de recherche lus");
                string po, pn;
                check(Mods.ParsePackage("https://thunderstore.io/c/valheim/p/ValheimModding/Jotunn/", out po, out pn) && po == "ValheimModding" && pn == "Jotunn"
                    && Mods.ParsePackage("denikson-BepInExPack_Valheim-5.4.2202", out po, out pn) && po == "denikson" && pn == "BepInExPack_Valheim"
                    && Mods.ParsePackage("Azumatt-AzuCraftyBoxes", out po, out pn) && pn == "AzuCraftyBoxes" && !Mods.ParsePackage("n'importe quoi", out po, out pn), "Thunderstore : lien ou « Auteur-Nom » compris");

                bool gch;
                string gi = "\"GameInfo\"\r\n{\r\n\tFileSystem\r\n\t{\r\n\t\tSearchPaths\r\n\t\t{\r\n\t\t\tGame_LowViolence\tcsgo_lv // Perfect World content override\r\n\t\t\tGame\tcsgo\r\n\t\t}\r\n\t}\r\n}\r\n";
                var gi2 = Mods.PatchGameInfoText(gi, out gch);
                bool gch2; Mods.PatchGameInfoText(gi2, out gch2);
                check(gch && !gch2 && gi2.Contains("csgo_lv // Perfect World content override\r\n\t\t\tGame\tcsgo/addons/metamod\r\n\t\t\tGame\tcsgo\r\n"), "CS2 : Metamod ajouté dans gameinfo.gi, une seule fois");
                var c2 = S("cs2");
                Directory.CreateDirectory(Path.Combine(c2.Dir, "game", "csgo"));
                File.WriteAllText(Path.Combine(c2.Dir, "game", "csgo", "gameinfo.gi"), gi);
                var upLog = new List<string>();
                c2.ModLoader = false; Mods.AfterUpdate(c2, upLog.Add);
                bool untouched = !File.ReadAllText(Path.Combine(c2.Dir, "game", "csgo", "gameinfo.gi")).Contains("metamod");
                c2.ModLoader = true; Mods.AfterUpdate(c2, upLog.Add);
                check(untouched && File.ReadAllText(Path.Combine(c2.Dir, "game", "csgo", "gameinfo.gi")).Contains("csgo/addons/metamod"), "Après une mise à jour de CS2 : gameinfo.gi recorrigé (seulement si Metamod a été installé)");
                check(Mods.Def("zomboid") == null && Catalog.Get("satisfactory").ModsNote.Contains("Mod Manager") && Mods.Folder(S("palworld")).EndsWith("~mods"), "Jeux sans chargeur : explication (Zomboid, Ark, Satisfactory), Palworld en .pak");

                // ---------------------------------------------------------- ports déjà pris par d'autres appareils
                var pp1 = Servers.ParsePorts("2456-2458, 27015;x, 70000, 9-3");
                check(pp1.Count == 4 && pp1.Contains(2457) && pp1.Contains(27015), "Ports notés « pris » lus (2456-2458, 27015)");
                Servers.Data.Reserved = "2456-2458";
                var vh2 = Servers.Create(Catalog.Get("valheim"), "Deuxième Valheim", Path.Combine(root, "valheim2"), "motdepasse", 10, "Monde2", null, null);
                check(!Servers.UsedPorts(vh2).Overlaps(Servers.ParsePorts("2456-2458")), "Nouveau serveur Valheim : évite les ports pris par l'autre appareil (port " + vh2.Port + ")");
                var vhOld = S("valheim");
                check(NetAccess.Conflict(vhOld) != null && NetAccess.Open(vhOld).StartsWith("rien n'a été ouvert") && NetAccess.Conflict(vh2) == null, "Un serveur sur un port pris : MyDashboard refuse de l'ouvrir sur la box (sans rien demander à la box)");
                Servers.Data.Reserved = "";
                Servers.Remove(vh2, false);

                // ---------------------------------------------------------- Freebox et serveurs déjà allumés
                string fm;
                check(FreeboxApi.ApiBase("{\"box_model_name\":\"Freebox v9 (r1)\",\"api_base_url\":\"/api/\",\"api_version\":\"16.1\",\"device_name\":\"Freebox Server\"}", out fm) == "/api/v16/" && fm == "Freebox v9 (r1)", "Freebox : version de l'API lue (/api/v16/)");
                check(FreeboxApi.Hmac("key", "The quick brown fox jumps over the lazy dog") == "de7c9b85b8b78aa6bc8a7a36f70a90701c9db4d9", "Freebox : mot de passe de session (HMAC-SHA1)");
                var fbr = FreeboxApi.ParseRedirects("{\"success\":true,\"result\":[{\"id\":1,\"enabled\":true,\"ip_proto\":\"udp\",\"wan_port_start\":2456,\"wan_port_end\":2457,\"lan_ip\":\"192.168.1.42\",\"lan_port\":2456,\"hostname\":\"PC-Papa\",\"comment\":\"Valheim\"},{\"id\":2,\"enabled\":false,\"ip_proto\":\"tcp\",\"wan_port_start\":8080,\"wan_port_end\":8080,\"lan_ip\":\"192.168.1.42\",\"lan_port\":80}]}");
                check(fbr.Count == 2 && fbr[0].WanEnd == 2457 && fbr[0].Proto == "UDP" && fbr[0].Host == "PC-Papa" && !fbr[1].Enabled && FreeboxApi.ParseRedirects("{\"success\":true}").Count == 0, "Freebox : redirections lues (plage, protocole, appareil, désactivées)");
                var fbVal = S("valheim");
                FreeboxApi.Redirects = fbr;
                var fbConf = NetAccess.Conflict(fbVal);
                bool fbAvoid = NetAccess.ForeignPorts().Contains(2457) && !NetAccess.ForeignPorts().Contains(8080);
                var vh3 = Servers.Create(Catalog.Get("valheim"), "Troisième Valheim", Path.Combine(root, "valheim3"), "motdepasse", 10, "Monde3", null, null);
                check(fbConf != null && fbConf.Contains("PC-Papa") && fbAvoid && !Servers.UsedPorts(vh3).Overlaps(new[] { 2456, 2457 }) && NetAccess.Open(fbVal).StartsWith("rien n'a été ouvert"),
                    "Redirection faite à la main sur la Freebox (PC-Papa) : port évité et jamais ouvert" + (fbConf == null ? "" : " — " + fbConf));
                FreeboxApi.Redirects = null;
                Servers.Remove(vh3, false);
                var a2s = new List<byte> { 0xFF, 0xFF, 0xFF, 0xFF, 0x49, 0x11 }; a2s.AddRange(Encoding.UTF8.GetBytes("Serveur de Papa")); a2s.Add(0); a2s.AddRange(Encoding.UTF8.GetBytes("Midgard")); a2s.Add(0);
                check(NetAccess.ParseA2S(a2s.ToArray()) == "Serveur de Papa" && NetAccess.ParseA2S(new byte[] { 1, 2, 3 }) == null, "Réponse d'un serveur de jeu déjà allumé comprise (nom du serveur)");

                // ---------------------------------------------------------- SteamCMD
                double pct; string step; long done, total;
                check(Servers.ParseProgress(" Update state (0x61) downloading, progress: 42.17 (4528910336 / 10739871232)", out pct, out step, out done, out total)
                    && Math.Abs(pct - 42.17) < 0.001 && step == "Téléchargement" && total == 10739871232L, "SteamCMD : progression lue (" + step + " " + pct + " %)");
                check(Servers.Slug("Serveur d'Été #1") == "serveur-d-ete-1", "Nom de dossier : " + Servers.Slug("Serveur d'Été #1"));

                // ---------------------------------------------------------- faux serveur
                var tg = Catalog.Get("test");
                string fdir = Path.Combine(root, "faux");
                Directory.CreateDirectory(fdir);
                File.Copy(Updater.ExePath, Path.Combine(fdir, "fauxserveur.exe"));
                var fe = Servers.Create(tg, "Faux", fdir, "", 4, null, null, null);
                fe.Installed = true;
                var rt = Servers.Rt(fe.Id);
                Servers.Tick();

                string err;
                var squat = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, fe.RconPort);
                try
                {
                    squat.Start();
                    err = Servers.Start(fe);
                    check(err != null && err.Contains("déjà utilisé"), "Port déjà utilisé par un autre programme de ce PC : démarrage refusé" + (err == null ? " (PAS REFUSÉ)" : ""));
                    if (err == null) Servers.ForceStop(fe);
                }
                finally { squat.Stop(); }
                err = Servers.Start(fe);
                check(err == null, "Faux serveur : lancé" + (err == null ? "" : " — " + err));
                bool online = WaitState(fe, ServerState.Online, 25);
                check(online, "Faux serveur : « en ligne » repéré dans le journal (" + rt.State + ", " + rt.Pids.Count + " processus)");
                check(rt.Ram > 0, "Faux serveur : mémoire mesurée (" + Servers.Gb(rt.Ram) + ")");
                string reply = "";
                try { reply = RemoteConsole.Send(RconKind.Source, fe.RconPort, fe.RconPassword, "say bonjour"); } catch (Exception ex) { reply = ex.Message; }
                check(reply.Contains("écho : say bonjour"), "Console à distance : réponse « " + reply + " »");
                try { RemoteConsole.Send(RconKind.Source, fe.RconPort, "mauvais", "say x"); check(false, "Mauvais mot de passe refusé"); }
                catch (UnauthorizedAccessException) { check(true, "Mauvais mot de passe refusé"); }
                catch (Exception ex) { check(false, "Mauvais mot de passe : " + ex.Message); }
                Servers.Stop(fe);
                var logTxt = Servers.Tail(tg.LogPath(fe), 65536);
                check(Servers.Alive(fe).Count == 0 && logTxt.Contains("Sauvegarde du monde"), "Arrêt propre par la console (journal : sauvegarde vue) — " + rt.Message);

                // ---------------------------------------------------------- entretien : sauvegardes
                var bks = Maintenance.List(fe);
                check(bks.Count == 1 && bks[0].Label == "arret", "Sauvegarde faite à l'arrêt (" + bks.Count + " zip, " + (bks.Count > 0 ? bks[0].Label : "—") + ")");
                if (bks.Count > 0)
                    using (var z = System.IO.Compression.ZipFile.OpenRead(bks[0].Path))
                    {
                        var man = new StreamReader(z.GetEntry(Maintenance.Manifest).Open()).ReadToEnd();
                        check(z.GetEntry("0/monde.txt") != null && man.Contains("0|dossier|monde") && man.Contains("1|absent|config.txt"), "Zip : monde.txt et le manifeste dedans");
                    }
                string monde = Path.Combine(fdir, "monde", "monde.txt");
                string first = File.Exists(monde) ? File.ReadAllText(monde) : "";
                Thread.Sleep(1100);
                Servers.Start(fe);
                WaitState(fe, ServerState.Online, 25);
                check(Maintenance.Restore(fe, bks[0].Path) == "arrête d'abord le serveur", "Restaurer refusé tant que le serveur tourne");
                string be = Maintenance.Backup(fe, "manuelle");
                logTxt = Servers.Tail(tg.LogPath(fe), 65536);
                check(be == null && logTxt.Contains("Commande recue : save") && File.ReadAllText(monde).StartsWith("sauvegarde 1 "), "Sauvegarde à chaud : le serveur a d'abord sauvegardé par la console" + (be == null ? "" : " — " + be));
                Maintenance.Say(fe, "Redemarrage du serveur dans 5 minutes");
                Thread.Sleep(300);
                check(Servers.Tail(tg.LogPath(fe), 65536).Contains("Commande recue : say Redemarrage du serveur dans 5 minutes"), "Message aux joueurs envoyé");
                // sauvegarde automatique échue
                Thread.Sleep(1100);
                fe.BackupHours = 1; fe.LastBackup = DateTime.Now.AddHours(-2);
                Maintenance.Tick(fe, rt);
                var until0 = DateTime.Now.AddSeconds(15);
                while (DateTime.Now < until0 && !Maintenance.List(fe).Any(b => b.Label == "auto")) Thread.Sleep(300);
                while (DateTime.Now < until0 && rt.Backing) Thread.Sleep(200);
                check(Maintenance.List(fe).Any(b => b.Label == "auto"), "Sauvegarde automatique déclenchée à l'heure");
                // redémarrage quotidien (heure juste passée)
                var since0 = rt.Since;
                fe.RestartAt = DateTime.Now.AddMinutes(-1).ToString("HH:mm"); fe.LastDailyRestart = null;
                Thread.Sleep(1100);
                Maintenance.Tick(fe, rt);
                check(rt.Maintaining, "Redémarrage quotidien déclenché");
                until0 = DateTime.Now.AddSeconds(60);
                while (DateTime.Now < until0 && rt.Maintaining) { Thread.Sleep(500); Servers.Tick(); }
                WaitState(fe, ServerState.Online, 25);
                check(!rt.Maintaining && rt.State == ServerState.Online && rt.Message != null && rt.Message.StartsWith("Redémarrage quotidien fait"), "Redémarrage quotidien : arrêté puis reparti — " + rt.Message);
                Maintenance.Tick(fe, rt);
                check(!rt.Maintaining, "Pas de deuxième redémarrage le même jour");
                fe.RestartAt = ""; fe.BackupHours = 0;
                Thread.Sleep(1100);
                Servers.Stop(fe);
                // restauration
                File.WriteAllText(monde, "abime");
                File.WriteAllText(Path.Combine(fdir, "monde", "intrus.txt"), "x");
                File.WriteAllText(Path.Combine(fdir, "config.txt"), "nouveau");
                Thread.Sleep(1100);
                string re = Maintenance.Restore(fe, bks[0].Path);
                check(re == null && File.ReadAllText(monde) == first && !File.Exists(Path.Combine(fdir, "monde", "intrus.txt")), "Restauration : le monde est revenu tel quel" + (re == null ? "" : " — " + re));
                check(Maintenance.List(fe).Any(b => b.Label == "avant-restauration"), "Restauration : le monde d'avant est gardé (« avant une restauration »)");
                // nettoyage
                string bdir = Maintenance.BackupDir(fe);
                for (int d = 1; d <= 6; d++) File.WriteAllText(Path.Combine(bdir, "2020-01-0" + d + "_00-00-00_auto.zip"), "");
                fe.BackupKeep = 3;
                Maintenance.Prune(fe);
                var left = Maintenance.List(fe);
                check(left.Count(b => b.Label != "avant-restauration") == 3 && left.Count(b => b.Label == "avant-restauration") == 1 && !left.Any(b => b.When.Year == 2020), "Nettoyage : garde les 3 plus récentes (" + left.Count + " en tout)");
                fe.BackupKeep = 10;
                // programmation
                var day = new DateTime(2026, 12, 5);
                check(Maintenance.RestartDue("04:00", day.AddHours(4).AddMinutes(10), null) && !Maintenance.RestartDue("04:00", day.AddHours(4).AddMinutes(10), "2026-12-05")
                    && !Maintenance.RestartDue("04:00", day.AddHours(4).AddMinutes(40), null) && !Maintenance.RestartDue("04:00", day.AddHours(3).AddMinutes(59), null) && !Maintenance.RestartDue("", day, null),
                    "Redémarrage quotidien : heure, fenêtre de 30 min, une fois par jour");
                check(Math.Abs(Maintenance.MinutesBefore("04:00", day.AddHours(3).AddMinutes(56)) - 4) < 0.01 && Maintenance.MinutesBefore("04:00", day.AddHours(5)) < 0, "Minutes avant le redémarrage");
                Thread.Sleep(1100);

                // ---------------------------------------------------------- joueurs : réponses de chaque jeu
                var pr = Players.ParseRust("[{\"SteamID\":\"76561198000000001\",\"OwnerSteamID\":\"0\",\"DisplayName\":\"Scotty\",\"Ping\":24,\"Address\":\"1.2.3.4:5\",\"ConnectedSeconds\":3725,\"VoiationLevel\":0.0,\"CurrentLevel\":0.0,\"UnspentXp\":0.0,\"Health\":100.0}]");
                check(pr.Count == 1 && pr[0].Id == "76561198000000001" && pr[0].Name == "Scotty" && pr[0].Ping == 24 && pr[0].Time.Value.TotalSeconds == 3725, "Joueurs Rust (JSON de playerlist)");
                var pzo = Players.ParseDashList("Players connected (2): \n-Scotty\n-Bob le bricoleur\n");
                check(pzo.Count == 2 && pzo[1].Name == "Bob le bricoleur", "Joueurs Zomboid");
                var pp = Players.ParsePalworld("name,playeruid,steamid\nScotty,1234567890,76561198000000001\nNouveau,00000000,00000000\n");
                check(pp.Count == 1 && pp[0].Id == "76561198000000001", "Joueurs Palworld (ceux pas encore chargés ignorés)");
                var p7 = Players.Parse7d("0. id=171, Scotty, pos=(-1.2, 61.1, 3.4), rot=(0.0, 12.6, 0.0), remote=True, health=100, deaths=0, zombies=3, players=0, score=3, level=1, pltfmid=Steam_76561198000000001, crossid=EOS_0002abc, ip=1.2.3.4, ping=17\nTotal of 1 in the game\n");
                check(p7.Count == 1 && p7[0].Id == "171" && p7[0].BanId == "Steam_76561198000000001" && p7[0].Ping == 17, "Joueurs 7 Days (lp)");
                var pa = Players.ParseArk("0. Scotty, 0002b3c4d5e6f708192a3b4c5d6e7f80 \n1. Bob, 00027c8d9e0f1a2b3c4d5e6f7a8b9c0d\n");
                check(pa.Count == 2 && pa[1].Id == "00027c8d9e0f1a2b3c4d5e6f7a8b9c0d" && pa[0].Name == "Scotty" && Players.ParseArk("No Players Connected").Count == 0, "Joueurs Ark (ListPlayers)");
                var pc = Players.ParseCs2("Server:  Running [0.0.0.0:27015]\n---------players--------\n  id     time ping loss      state   rate adr name\n     0      BOT    0    0     active      0 'Bot Albert'\n65535 [NO USER]   0    0 challenging      0 unknown ''\n     2    01:02   21    0     active 786432 92.1.2.3:27005 'Scotty'\n#end\n");
                check(pc.Count == 1 && pc[0].Id == "2" && pc[0].Name == "Scotty" && pc[0].Ping == 21 && pc[0].Time.Value.TotalSeconds == 62, "Joueurs CS2 (status, bots ignorés)");
                var pg = Players.ParseGmod("hostname: Serveur\n# userid name                uniqueid            connected ping loss state  adr\n#      2 \"Scotty\"          STEAM_0:1:1234567   12:34       30    0 active 1.2.3.4:27005\n#      3 \"Bot01\"           BOT                             0    0 active\n");
                check(pg.Count == 1 && pg[0].Id == "2" && pg[0].BanId == "STEAM_0:1:1234567" && pg[0].Ping == 30, "Joueurs Garry's Mod (status, bots ignorés)");
                check(Players.Def("valheim") == null && Players.NoListNote("valheim") != null && Players.Def("cs2").Ban == null, "Jeux sans liste : explication à la place");

                // ---------------------------------------------------------- joueurs : faux serveur
                Servers.Start(fe);
                WaitState(fe, ServerState.Online, 25);
                rt.PlayersAt = DateTime.MinValue;
                Servers.Tick();
                until0 = DateTime.Now.AddSeconds(10);
                while (DateTime.Now < until0 && rt.Players == null) Thread.Sleep(200);
                check(rt.Players != null && rt.Players.Count == 3 && rt.Players[2].Name == "Charlie Dupont", "Liste des joueurs lue toute seule (" + (rt.Players == null ? "rien" + (rt.PlayersError != null ? " : " + rt.PlayersError : "") : rt.Players.Count + " joueurs") + ")");
                if (rt.Players != null && rt.Players.Count == 3)
                {
                    string ke = Players.Kick(fe, rt.Players[1]);
                    var after = Players.Fetch(fe);
                    check(ke == null && after.Count == 2 && !after.Any(x => x.Name == "Bob") && rt.Players.Count == 2, "Expulser : Bob n'est plus là");
                    string bne = Players.Ban(fe, after.First(x => x.Name == "Charlie Dupont"));
                    string bl = RemoteConsole.Send(RconKind.Source, fe.RconPort, fe.RconPassword, "bannis");
                    check(bne == null && fe.Bans.Count == 1 && fe.Bans[0].Name == "Charlie Dupont" && bl.Contains("Charlie Dupont") && Players.Fetch(fe).Count == 1, "Bannir : retiré du serveur et noté dans MyDashboard");
                    string ue = Players.Unban(fe, fe.Bans[0]);
                    bl = RemoteConsole.Send(RconKind.Source, fe.RconPort, fe.RconPassword, "bannis");
                    check(ue == null && fe.Bans.Count == 0 && !bl.Contains("Charlie"), "Débannir");
                }
                Servers.Stop(fe);
                Servers.Tick();
                check(rt.Players == null, "Serveur arrêté : plus de liste");
                Thread.Sleep(1100);

                // Ctrl+C
                tg.Stop = StopKind.CtrlC;
                err = Servers.Start(fe);
                WaitState(fe, ServerState.Online, 25);
                Servers.Stop(fe);
                logTxt = Servers.Tail(tg.LogPath(fe), 65536);
                check(Servers.Alive(fe).Count == 0 && logTxt.Contains("Ctrl+C recu"), "Arrêt propre par Ctrl+C — " + rt.Message);
                tg.Stop = StopKind.SourceRcon;

                // plantage → relance
                fe.Extra = "--plante 2"; fe.AutoRestart = true;
                Servers.Start(fe);
                var until = DateTime.Now.AddSeconds(30);
                while (DateTime.Now < until && rt.Restarts.Count < 1) { Thread.Sleep(500); Servers.Tick(); }
                check(rt.Restarts.Count >= 1, "Plantage repéré et serveur relancé (" + rt.Restarts.Count + " relance) — " + rt.Message);
                until = DateTime.Now.AddSeconds(40);
                while (DateTime.Now < until && rt.State != ServerState.Crashed) { Thread.Sleep(500); Servers.Tick(); }
                check(rt.State == ServerState.Crashed && rt.Restarts.Count == 3, "Après 3 plantages en 10 min, il reste arrêté (" + rt.State + ")");
                Servers.ForceStop(fe);
                check(Servers.Alive(fe).Count == 0, "Arrêt forcé");

                // retirer
                fe.Extra = null;
                string rm = Servers.Remove(fe, true);
                check(rm == null && !Directory.Exists(fdir), "Serveur retiré et fichiers supprimés");
            }
            catch (Exception ex) { check(false, "Exception : " + ex); }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
            log.Insert(0, ok + " OK, " + ko + " échec(s)\r\n\r\n");
            File.WriteAllText(outFile, log.ToString(), new UTF8Encoding(true));
        }

        /// <summary>
        /// --serveurs-vrai &lt;jeu&gt; &lt;dossier&gt; &lt;fichier&gt; : vrai serveur, ajouté à la liste de MyDashboard.
        /// Installe, règle le pare-feu (accord de Windows), démarre, attend « en ligne », arrête proprement.
        /// </summary>
        public static void RealRun(string game, string dir, string outFile)
        {
            Action<string> say = line => { try { File.AppendAllText(outFile, DateTime.Now.ToString("HH:mm:ss") + "  " + line + "\r\n", new UTF8Encoding(false)); } catch { } };
            try
            {
                var g = Catalog.Get(game);
                var e = Servers.Data.Servers.FirstOrDefault(s => string.Equals(s.Dir, dir, StringComparison.OrdinalIgnoreCase));
                if (e == null)
                {
                    e = Servers.Create(g, "Test " + g.Name, dir, "test" + Servers.Secret(6).ToLowerInvariant(), g.DefaultPlayers, g.WorldDefault == "" ? null : "Test", null, null);
                    say("Serveur ajouté : " + e.Id + " (port " + e.Port + ", mot de passe " + e.Password + ")");
                }
                if (g.Options != null && g.Options.Any(o => o.Key == "public")) { e.Options["public"] = "false"; Servers.Save(); say("Serveur pas affiché dans la liste publique (essai)"); }
                var r = Servers.Rt(e.Id);
                Servers.Tick();
                if (!e.Installed)
                {
                    int lastTen = -1;
                    var t0 = DateTime.Now;
                    string err = Servers.Install(e, line =>
                    {
                        double pct; string step; long d, tot;
                        if (Servers.ParseProgress(line, out pct, out step, out d, out tot))
                        {
                            int ten = (int)(pct / 10);
                            if (ten != lastTen) { lastTen = ten; say("  " + step + " " + pct.ToString("0.0") + " % (" + Servers.Gb(d) + " / " + Servers.Gb(tot) + ")"); }
                        }
                        else say("  steamcmd : " + line);
                    });
                    say(err == null ? "INSTALLÉ en " + (int)(DateTime.Now - t0).TotalSeconds + " s, version " + e.Build + ", exe présent : " + File.Exists(g.InstalledExe(e)) : "ÉCHEC installation : " + err);
                    if (err != null) return;
                }
                if (!e.FirewallDone)
                {
                    say("Pare-feu : demande d'accord à Windows…");
                    e.FirewallDone = true; Servers.Save();
                    try
                    {
                        var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Updater.ExePath, Servers.FirewallFlag + " " + e.Id) { UseShellExecute = true, Verb = "runas", WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden });
                        p.WaitForExit(60000);
                        say("Pare-feu : code " + (p.HasExited ? p.ExitCode.ToString() : "pas fini"));
                    }
                    catch (Exception ex) { say("Pare-feu refusé : " + ex.Message); }
                }
                var t1 = DateTime.Now;
                string se = Servers.Start(e);
                say(se == null ? "Démarrage lancé" : "ÉCHEC démarrage : " + se);
                if (se != null) return;
                bool online = false;
                while ((DateTime.Now - t1).TotalSeconds < 240)
                {
                    Thread.Sleep(1000); Servers.Tick();
                    if (r.State == ServerState.Online) { online = true; break; }
                    if (r.State == ServerState.Crashed || r.State == ServerState.Stopped) break;
                }
                say(online ? "EN LIGNE en " + (int)(DateTime.Now - t1).TotalSeconds + " s" : "PAS EN LIGNE (état " + r.State + ") " + r.Message);
                say("Processus : " + r.Pids.Count + ", mémoire " + Servers.Gb(r.Ram) + ", processeur " + r.Cpu.ToString("0.0") + " %");
                var udp = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Select(x => x.Port).ToList();
                foreach (var pd in g.Ports) say("Port " + (e.Port + pd.Offset) + " UDP à l'écoute : " + udp.Contains(e.Port + pd.Offset));
                Thread.Sleep(15000); Servers.Tick();
                say("Après 15 s : mémoire " + Servers.Gb(r.Ram) + ", processeur " + r.Cpu.ToString("0.0") + " %");
                if (online)
                {
                    var be = Maintenance.Backup(e, "manuelle");
                    say("Sauvegarde à chaud : " + (be ?? "OK"));
                }
                var t2 = DateTime.Now;
                Servers.Stop(e);
                say("ARRÊT en " + (int)(DateTime.Now - t2).TotalSeconds + " s : " + r.Message + " (encore vivants : " + Servers.Alive(e).Count + ")");
                foreach (var b in Maintenance.List(e)) say("Sauvegarde : " + b.When.ToString("HH:mm:ss") + " " + Maintenance.LabelText(b.Label) + " " + Maintenance.Size(b.Size) + " — " + b.Path);
                say("----- fin du journal du serveur -----");
                foreach (var l in Servers.Tail(g.LogPath(e), 6000).Split('\n').Select(x => x.TrimEnd()).Where(x => x.Length > 0).Reverse().Take(25).Reverse()) say("  | " + l);
            }
            catch (Exception ex) { say("EXCEPTION " + ex); }
            finally { say("FIN"); }
        }

        /// <summary>--mods-vrai &lt;dossier du serveur&gt; &lt;Auteur-Paquet&gt; &lt;fichier&gt; : chargeur + mod Thunderstore sur un vrai serveur, démarrage, vérif du chargement, arrêt.</summary>
        public static void ModsReal(string dir, string package, string outFile)
        {
            Action<string> say = line => { try { File.AppendAllText(outFile, DateTime.Now.ToString("HH:mm:ss") + "  " + line + Environment.NewLine, new UTF8Encoding(false)); } catch { } };
            try
            {
                var e = Servers.Data.Servers.FirstOrDefault(s => string.Equals(s.Dir, dir, StringComparison.OrdinalIgnoreCase));
                if (e == null) { say("Aucun serveur dans ce dossier"); return; }
                var g = Catalog.Get(e.Game);
                var r = Servers.Rt(e.Id);
                Servers.Tick();
                if (Servers.Alive(e).Count > 0) { say("Le serveur tourne : test annulé"); return; }
                var d = Mods.Def(e.Game);
                if (!d.Loader.IsInstalled(e))
                {
                    var le = Mods.InstallLoader(e, m => say("  " + m));
                    say(le == null ? "Chargeur " + d.Loader.Name + " installé" : "ÉCHEC chargeur : " + le);
                    if (le != null) return;
                }
                else say("Chargeur déjà là");
                string o, n;
                if (!Mods.ParsePackage(package, out o, out n)) { say("Paquet illisible"); return; }
                var me = Mods.InstallThunderstore(e, o, n, m => say("  " + m));
                say(me == null ? "Mod installé" : "ÉCHEC mod : " + me);
                if (me != null) return;
                foreach (var m in Mods.List(e)) say("Mod : " + m.Display + " " + m.Version + (m.Enabled ? "" : " (de côté)") + " — " + Maintenance.Size(m.Size));
                var bepLog = Path.Combine(e.Dir, "BepInEx", "LogOutput.log");
                var t1 = DateTime.Now;
                string se = Servers.Start(e);
                say(se == null ? "Démarrage lancé" : "ÉCHEC démarrage : " + se);
                if (se != null) return;
                bool online = false;
                while ((DateTime.Now - t1).TotalSeconds < 240)
                {
                    Thread.Sleep(1000); Servers.Tick();
                    if (r.State == ServerState.Online) { online = true; break; }
                    if (r.State == ServerState.Crashed || r.State == ServerState.Stopped) break;
                }
                say(online ? "EN LIGNE en " + (int)(DateTime.Now - t1).TotalSeconds + " s" : "PAS EN LIGNE (état " + r.State + ") " + r.Message);
                Thread.Sleep(10000); Servers.Tick();
                say("Mémoire " + Servers.Gb(r.Ram));
                if (File.Exists(bepLog) && File.GetLastWriteTime(bepLog) > t1)
                {
                    string txt;
                    using (var fs = new FileStream(bepLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (var sr = new StreamReader(fs)) txt = sr.ReadToEnd();
                    foreach (var l in txt.Split((char)10).Select(x => x.TrimEnd()).Where(x => x.Contains("Loading [") || x.Contains("Chainloader") || x.Contains("BepInEx 5") || x.Contains("Error") || x.Contains("Exception")).Take(25)) say("  BepInEx | " + l);
                }
                else say("Pas de journal BepInEx récent : BepInEx ne s'est pas chargé");
                var t2 = DateTime.Now;
                Servers.Stop(e);
                say("ARRÊT en " + (int)(DateTime.Now - t2).TotalSeconds + " s : " + r.Message + " (encore vivants : " + Servers.Alive(e).Count + ")");
                say("----- fin du journal du serveur -----");
                foreach (var l in Servers.Tail(g.LogPath(e), 6000).Split((char)10).Select(x => x.TrimEnd()).Where(x => x.Length > 0).Reverse().Take(12).Reverse()) say("  | " + l);
            }
            catch (Exception ex) { say("EXCEPTION " + ex); }
            finally { say("FIN"); }
        }

        /// <summary>--freebox-autoriser &lt;fichier&gt; : demande l'autorisation à la Freebox (flèche sur son écran), puis lit ses redirections. Écrit au fil de l'eau.</summary>
        public static void FreeboxAuth(string outFile)
        {
            Action<string> say = m => { try { File.AppendAllText(outFile, DateTime.Now.ToString("HH:mm:ss") + "  " + m + Environment.NewLine, Encoding.UTF8); } catch { } };
            try
            {
                if (FreeboxApi.HasToken) say("Déjà autorisé : lecture directe.");
                else
                {
                    say("Demande envoyée à la Freebox…");
                    var err = FreeboxApi.Authorize(say);
                    if (err != null) { say("ÉCHEC : " + err); return; }
                    say("Autorisation accordée, jeton enregistré.");
                }
                FreeboxApi.Refresh();
                say("État : " + FreeboxApi.State + (FreeboxApi.Error != null ? " — " + FreeboxApi.Error : ""));
                if (FreeboxApi.Redirects != null)
                {
                    say(FreeboxApi.Redirects.Count + " redirection(s) :");
                    foreach (var r in FreeboxApi.Redirects)
                        say("  " + (r.WanStart == r.WanEnd ? r.WanStart.ToString() : r.WanStart + "-" + r.WanEnd) + " " + r.Proto + " → " + r.LanIp + ":" + r.LanPort + "  " + r.Host + "  « " + r.Comment + " »" + (r.Enabled ? "" : " (désactivée)"));
                    NetAccess.Refresh();
                    say("Ports évités désormais : " + string.Join(", ", NetAccess.ForeignPorts().OrderBy(p => p).Take(60)));
                }
            }
            catch (Exception ex) { say("ERREUR : " + ex.Message); }
            finally { say("FIN"); }
        }

        /// <summary>--box-test &lt;fichier&gt; : interroge la box et Internet SANS rien modifier (lecture seule).</summary>
        public static void BoxTest(string outFile)
        {
            var sb = new StringBuilder();
            try
            {
                var t0 = DateTime.Now;
                var n = NetAccess.Refresh();
                sb.AppendLine("Durée : " + (int)(DateTime.Now - t0).TotalMilliseconds + " ms");
                sb.AppendLine("IP locale : " + n.LocalIp + "  ·  passerelle : " + n.Gateway);
                sb.AppendLine("IP publique (ipify) : " + (n.PublicIp ?? "inconnue"));
                sb.AppendLine("Box UPnP : " + (n.Box == null ? "aucune réponse" + (n.BoxError != null ? " (" + n.BoxError + ")" : "") : n.Box.Name + "  ·  " + n.Box.ServiceType + "  ·  " + n.Box.ControlUrl));
                sb.AppendLine("IP de la box côté Internet : " + (n.WanIp ?? "—") + "  ·  CGNAT / double box : " + n.Cgnat);
                FreeboxApi.Refresh();
                sb.AppendLine("Freebox : " + FreeboxApi.State + (FreeboxApi.Model != null ? " (" + FreeboxApi.Model + ")" : "") + (FreeboxApi.Error != null ? " — " + FreeboxApi.Error : "")
                    + (FreeboxApi.Redirects != null ? ", " + FreeboxApi.Redirects.Count + " redirection(s) : " + string.Join(" ; ", FreeboxApi.Redirects.Select(r => r.WanStart + "-" + r.WanEnd + " " + r.Proto + " → " + r.LanIp + " " + r.Host + " " + r.Comment)) : ""));
                sb.AppendLine("Redirections UPnP : " + (n.Mappings.Count == 0 ? "aucune" : string.Join(" ; ", n.Mappings.Select(m => m[0] + " " + m[1] + " → " + m[2] + " " + m[3]))));
                var t1 = DateTime.Now;
                var probe = NetAccess.ProbeSteam(new[] { 2456, 2457, 2458, 26900, 27015, 27016, 28015, 28017 }, true);
                sb.AppendLine("Serveurs de jeu qui répondent déjà (" + (int)(DateTime.Now - t1).TotalMilliseconds + " ms) : " + (probe.Count == 0 ? "aucun" : string.Join(" ; ", probe.Select(p => p.Key + " : " + p.Value))));
                if (n.Box != null)
                    foreach (var port in new[] { 2456, 28015, 39999 })
                        sb.AppendLine("Redirection existante pour " + port + " UDP : " + (NetAccess.MappedTo(n.Box, port, "UDP") ?? "aucune"));
            }
            catch (Exception ex) { sb.AppendLine("EXCEPTION " + ex); }
            File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(true));
        }

        /// <summary>--box-essai &lt;fichier&gt; : ouvre le port 39999 UDP+TCP vers ce PC sur la box, vérifie, puis le referme et vérifie.</summary>
        public static void BoxTry(string outFile)
        {
            var sb = new StringBuilder();
            Action<string> say = l => sb.AppendLine(DateTime.Now.ToString("HH:mm:ss.fff") + "  " + l);
            var n = NetAccess.Refresh();
            try
            {
                if (n.Box == null) { say("Pas de box UPnP"); return; }
                say("Box : " + n.Box.Name + "  ·  ce PC : " + n.LocalIp);
                foreach (var proto in new[] { "UDP", "TCP" })
                {
                    say(proto + " 39999 avant : " + (NetAccess.MappedTo(n.Box, 39999, proto) ?? "aucune redirection"));
                    try { NetAccess.Map(n.Box, 39999, proto, n.LocalIp, "MyDashboard essai"); say(proto + " 39999 : ouverture demandée"); }
                    catch (Exception ex) { say(proto + " 39999 : ouverture REFUSÉE : " + ex.Message); }
                    say(proto + " 39999 après ouverture : " + (NetAccess.MappedTo(n.Box, 39999, proto) ?? "aucune redirection"));
                }
            }
            catch (Exception ex) { say("EXCEPTION " + ex.Message); }
            finally
            {
                // toujours refermer, même si quelque chose a raté
                foreach (var proto in new[] { "UDP", "TCP" })
                {
                    try
                    {
                        if (n.Box != null && NetAccess.MappedTo(n.Box, 39999, proto) == n.LocalIp) { NetAccess.Unmap(n.Box, 39999, proto); say(proto + " 39999 : fermeture demandée"); }
                        if (n.Box != null) say(proto + " 39999 après fermeture : " + (NetAccess.MappedTo(n.Box, 39999, proto) ?? "aucune redirection"));
                    }
                    catch (Exception ex) { say(proto + " 39999 : fermeture en erreur : " + ex.Message); }
                }
                File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(true));
            }
        }

        /// <summary>--mods-essai &lt;fichier&gt; : vrais téléchargements de mods dans un dossier temporaire (effacé à la fin), 20 Mo au plus par fichier.</summary>
        public static void ModsTry(string outFile, string only = null)
        {
            var sb = new StringBuilder();
            Action<string> say = l => { sb.AppendLine(DateTime.Now.ToString("HH:mm:ss") + "  " + l); try { File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(true)); } catch { } };
            string root = Path.Combine(Path.GetTempPath(), "md-mods-essai-" + DateTime.Now.ToString("HHmmss"));
            Directory.CreateDirectory(root);
            Servers.UseDataDir(Path.Combine(root, "donnees"));
            long Max = (only == null ? 20L : 60L) * 1024 * 1024;   // 60 Mo quand on vise un jeu précis (accord de Scotty pour V Rising et CounterStrikeSharp)
            Func<string, Dictionary<string, object>> json = url =>
            {
                System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
                using (var wc = new System.Net.WebClient { Encoding = Encoding.UTF8 })
                {
                    wc.Headers[System.Net.HttpRequestHeader.UserAgent] = "MyDashboard/" + AppInfo.Version;
                    return new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(wc.DownloadString(url)) as Dictionary<string, object>;
                }
            };
            Func<string, string> dirSize = d => Directory.Exists(d) ? Maintenance.Size(Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length)) : "—";
            Action<string, Action> step = (name, a) => { if (only != null && only != name) return; try { a(); } catch (Exception ex) { say("ÉCHEC " + name + " : " + ex.GetType().Name + " " + ex.Message); } };
            try
            {
                // ---------------- Rust : Oxide + un plugin uMod
                step("Oxide", () =>
                {
                    var rel = json("https://api.github.com/repos/OxideMod/Oxide.Rust/releases/latest");
                    var asset = ((object[])rel["assets"]).OfType<Dictionary<string, object>>().FirstOrDefault(a => Convert.ToString(a["name"]) == "Oxide.Rust.zip");
                    long size = asset == null ? -1 : Convert.ToInt64(asset["size"]);
                    say("Oxide " + rel["tag_name"] + " : Oxide.Rust.zip " + (asset == null ? "INTROUVABLE" : Maintenance.Size(size)));
                    if (asset == null || size > Max) return;
                    var e = Servers.Create(Catalog.Get("rust"), "Essai Rust", Path.Combine(root, "rust"), "", 10, null, null, null);
                    var err = Mods.InstallLoader(e, l => say("   " + l));
                    say(err == null && Mods.Def("rust").Loader.IsInstalled(e) ? "OK Oxide installé (" + dirSize(e.Dir) + " extraits)" : "ÉCHEC Oxide : " + (err ?? "Oxide.Rust.dll absent"));
                    var hits = Mods.SearchUmod("kits");
                    say("uMod « kits » : " + hits.Count + " résultat(s)" + (hits.Count > 0 ? " — 1er : " + hits[0].Title + " " + hits[0].Version + " par " + hits[0].Author + " (" + hits[0].DownloadUrl + ")" : ""));
                    if (hits.Count > 0)
                    {
                        var ie = Mods.InstallUmod(e, hits[0]);
                        var f = Path.Combine(Mods.Folder(e), hits[0].Name + ".cs");
                        bool okCs = ie == null && File.Exists(f) && File.ReadAllText(f).Contains("namespace Oxide.Plugins");
                        say(okCs ? "OK plugin " + hits[0].Name + ".cs téléchargé (" + Maintenance.Size(new FileInfo(f).Length) + ", c'est bien un plugin Oxide)" : "ÉCHEC plugin uMod : " + (ie ?? "fichier absent ou pas un plugin"));
                    }
                });

                // ---------------- Valheim : BepInEx + Jotunn (Thunderstore)
                step("Valheim", () =>
                {
                    var info = Mods.PackageInfo("denikson", "BepInExPack_Valheim");
                    long size = info.ContainsKey("file_size") ? Convert.ToInt64(info["file_size"]) : -1;
                    say("BepInExPack_Valheim " + info["version_number"] + " : " + (size < 0 ? "taille inconnue" : Maintenance.Size(size)));
                    if (size > Max) return;
                    var e = Servers.Create(Catalog.Get("valheim"), "Essai Valheim", Path.Combine(root, "valheim"), "essai12345", 10, "Essai", null, null);
                    var err = Mods.InstallLoader(e, l => say("   " + l));
                    say(err == null && Mods.Def("valheim").Loader.IsInstalled(e) && File.Exists(Path.Combine(e.Dir, "winhttp.dll")) ? "OK BepInEx installé (winhttp.dll et BepInEx\\core à la racine)" : "ÉCHEC BepInEx : " + (err ?? "fichiers pas au bon endroit : " + string.Join(", ", Directory.GetFileSystemEntries(e.Dir).Select(Path.GetFileName))));
                    var j = Mods.PackageInfo("ValheimModding", "Jotunn");
                    say("Jotunn " + j["version_number"] + " : " + (j.ContainsKey("file_size") ? Maintenance.Size(Convert.ToInt64(j["file_size"])) : "?") + ", dépendances : " + string.Join(", ", ((object[])j["dependencies"]).Select(Convert.ToString)));
                    var je = Mods.InstallThunderstore(e, "ValheimModding", "Jotunn", l => say("   " + l));
                    var jd = Path.Combine(e.Dir, "BepInEx", "plugins", "ValheimModding-Jotunn");
                    bool okJ = je == null && Directory.Exists(jd) && Directory.EnumerateFiles(jd, "*.dll", SearchOption.AllDirectories).Any();
                    say(okJ ? "OK Jotunn installé : " + string.Join(", ", Directory.EnumerateFiles(jd, "*", SearchOption.AllDirectories).Select(f => f.Substring(jd.Length + 1))) : "ÉCHEC Jotunn : " + (je ?? "pas de dll dans " + jd));
                    var l2 = Mods.List(e);
                    say("Liste des mods : " + string.Join(" ; ", l2.Select(m => m.Display + " " + m.Version)));
                });

                // ---------------- V Rising : BepInEx (taille d'abord)
                step("V Rising", () =>
                {
                    var info = Mods.PackageInfo("BepInEx", "BepInExPack_V_Rising");
                    long size = info.ContainsKey("file_size") ? Convert.ToInt64(info["file_size"]) : -1;
                    if (size < 0)
                        try
                        {
                            var hr = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(Convert.ToString(info["download_url"]));
                            hr.Method = "HEAD"; hr.UserAgent = "MyDashboard/" + AppInfo.Version;
                            using (var resp = hr.GetResponse()) size = resp.ContentLength;
                        }
                        catch (Exception ex) { say("   taille pas obtenue : " + ex.Message); }
                    say("BepInExPack_V_Rising " + info["version_number"] + " (" + info["date_created"] + ") : " + (size < 0 ? "taille inconnue" : Maintenance.Size(size)));
                    if (size < 0 || size > Max) { say("   pas téléchargé (plus de 20 Mo ou taille inconnue)"); return; }
                    var e = Servers.Create(Catalog.Get("vrising"), "Essai V Rising", Path.Combine(root, "vrising"), "", 10, null, null, null);
                    var err = Mods.InstallLoader(e, l => say("   " + l));
                    say(err == null && Mods.Def("vrising").Loader.IsInstalled(e) ? "OK BepInEx V Rising installé : " + string.Join(", ", Directory.GetFileSystemEntries(e.Dir).Select(Path.GetFileName)) + " (" + dirSize(e.Dir) + ")" : "ÉCHEC BepInEx V Rising : " + (err ?? "fichiers pas au bon endroit : " + string.Join(", ", Directory.GetFileSystemEntries(e.Dir).Select(Path.GetFileName)) + " / core : " + (Directory.Exists(Path.Combine(e.Dir, "BepInEx", "core")) ? string.Join(", ", Directory.GetFiles(Path.Combine(e.Dir, "BepInEx", "core")).Select(Path.GetFileName).Take(12)) : "absent")));
                });

                // ---------------- CS2 : Metamod (téléchargé) + CounterStrikeSharp (vérifié seulement s'il est gros)
                step("CS2", () =>
                {
                    string mm;
                    using (var wc = new System.Net.WebClient()) { wc.Headers[System.Net.HttpRequestHeader.UserAgent] = "MyDashboard/" + AppInfo.Version; mm = wc.DownloadString("https://mms.alliedmods.net/mmsdrop/2.0/mmsource-latest-windows").Trim(); }
                    say("Metamod : dernière version « " + mm + " »");
                    var csgo = Path.Combine(root, "cs2", "game", "csgo");
                    Directory.CreateDirectory(csgo);
                    var zp = Path.Combine(root, mm);
                    using (var wc = new System.Net.WebClient()) { wc.Headers[System.Net.HttpRequestHeader.UserAgent] = "MyDashboard/" + AppInfo.Version; wc.DownloadFile("https://mms.alliedmods.net/mmsdrop/2.0/" + mm, zp); }
                    say("   téléchargé : " + Maintenance.Size(new FileInfo(zp).Length));
                    using (var z = System.IO.Compression.ZipFile.OpenRead(zp)) Mods.ExtractLoader(z, csgo, null);
                    bool okMm = File.Exists(Path.Combine(csgo, "addons", "metamod.vdf")) || Directory.Exists(Path.Combine(csgo, "addons", "metamod"));
                    say(okMm ? "OK Metamod extrait dans game\\csgo\\addons (" + string.Join(", ", Directory.GetFileSystemEntries(Path.Combine(csgo, "addons")).Select(Path.GetFileName)) + ")" : "ÉCHEC Metamod : contenu " + string.Join(", ", Directory.GetFileSystemEntries(csgo).Select(Path.GetFileName)));
                    var rel = json("https://api.github.com/repos/roflmuffin/CounterStrikeSharp/releases/latest");
                    var assets = ((object[])rel["assets"]).OfType<Dictionary<string, object>>().ToList();
                    var win = assets.FirstOrDefault(a => { var n = Convert.ToString(a["name"]); return n.Contains("with-runtime") && n.Contains("windows") && n.EndsWith(".zip"); });
                    say("CounterStrikeSharp " + rel["tag_name"] + " : " + (win == null ? "ÉCHEC pas de zip Windows avec runtime parmi " + string.Join(", ", assets.Select(a => Convert.ToString(a["name"]))) : "OK " + win["name"] + " (" + Maintenance.Size(Convert.ToInt64(win["size"])) + ")"));
                    if (win != null && Convert.ToInt64(win["size"]) > Max) { say("   pas téléchargé (trop gros pour cet essai)"); return; }
                    // installation complète comme dans l'appli : Metamod + CounterStrikeSharp + gameinfo.gi
                    var e = Servers.Create(Catalog.Get("cs2"), "Essai CS2", Path.Combine(root, "cs2b"), "", 10, null, null, null);
                    var gdir = Path.Combine(e.Dir, "game", "csgo"); Directory.CreateDirectory(gdir);
                    File.WriteAllText(Path.Combine(gdir, "gameinfo.gi"), "\"GameInfo\"\r\n{\r\n\tFileSystem\r\n\t{\r\n\t\tSearchPaths\r\n\t\t{\r\n\t\t\tGame_LowViolence\tcsgo_lv // Perfect World content override\r\n\t\t\tGame\tcsgo\r\n\t\t}\r\n\t}\r\n}\r\n");
                    var err = Mods.InstallLoader(e, l => say("   " + l));
                    var cssDir = Path.Combine(gdir, "addons", "counterstrikesharp");
                    bool okCss = err == null && Mods.Def("cs2").Loader.IsInstalled(e) && File.ReadAllText(Path.Combine(gdir, "gameinfo.gi")).Contains("csgo/addons/metamod");
                    say(okCss ? "OK Metamod + CounterStrikeSharp installés, gameinfo.gi corrigé ; counterstrikesharp contient : " + string.Join(", ", Directory.GetFileSystemEntries(cssDir).Select(Path.GetFileName)) + " (" + dirSize(cssDir) + ")"
                        : "ÉCHEC CS2 : " + (err ?? "addons : " + string.Join(", ", Directory.Exists(Path.Combine(gdir, "addons")) ? Directory.GetFileSystemEntries(Path.Combine(gdir, "addons")).Select(Path.GetFileName) : new string[0])));
                    say("   dossier des plugins attendu par MyDashboard : " + (Directory.Exists(Path.GetDirectoryName(Mods.Folder(e))) ? "parent présent" : "ABSENT") + " (" + Catalog.Get("cs2").ModsFolder + ")");
                });
            }
            catch (Exception ex) { say("EXCEPTION " + ex); }
            finally
            {
                try { Directory.Delete(root, true); say("Dossier temporaire effacé : " + !Directory.Exists(root)); } catch (Exception ex) { say("Dossier temporaire pas effacé : " + ex.Message); }
            }
        }

        static bool WaitState(ServerEntry e, ServerState want, int seconds)
        {
            var until = DateTime.Now.AddSeconds(seconds);
            while (DateTime.Now < until)
            {
                Servers.Tick();
                if (Servers.Rt(e.Id).State == want) return true;
                Thread.Sleep(400);
            }
            return false;
        }
    }
}
