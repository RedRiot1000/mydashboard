namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // Soulmask (WSServer.exe / WS\Binaries\Win64\WSServer-Win64-Shipping.exe), serveur dédié Windows 3017310.
        // Ici : seulement les arguments de la ligne de lancement.
        // Noms vérifiés sur le guide du serveur dédié de saraserenity.net (dedicated_server_guide.php, liste complète des arguments),
        // recoupés avec xgamingserver.com/docs/soulmask (server-config, cluster-setup), gamesomg.com (soulmask-server-config-generator)
        // et le StartServer.bat d'origine recopié par ionos.com (soulmask-server).
        // Les réglages de jeu (plus de 270 clés : expérience, récolte, faim, invasions...) sont dans
        // WS\Saved\GameplaySettings\GameXishu.json. Ce fichier n'est PAS déclaré : il contient trois blocs « 0 », « 1 », « 2 »
        // avec les mêmes clés, et il faut écrire la même valeur dans les trois (le serveur dédié lit le bloc « 1 » d'après saraserenity).
        // Le format « json » de MyDashboard n'écrit qu'un seul chemin par réglage.
        // Laissés de côté (arguments) : -SteamServerName, -PSW, -adminpsw, -MaxPlayers, -Port, -QueryPort, -EchoPort, -MULTIHOME,
        // la carte et -mod (gérés par MyDashboard), -server, -log, -UTF8Output, -forcepassthrough (obligatoires, dans la ligne de base),
        // -rconpsw / -rconport / -rconaddr (console à distance, mot de passe), -serverpm (format du masque pas documenté),
        // -gamedistindex (remplacé par les réglages de jeu), ?ND= (préréglage de difficulté, écrit un fichier de réglages faux).
        static void Game_soulmask(SetBuilder b)
        {
            b.DeclareFile("arg", "arg", "");
            b.DeclareFile("game", "jsonall", "WS\\Saved\\GameplaySettings\\GameXishu.json").Needs();

            // ------------------------------------------------------------------ Essentiel
            b.Cat("Essentiel");
            b.In("arg");
            b.Choice("mode", "Mode de jeu", "pve", "PvE : les joueurs ne peuvent pas se blesser entre eux. Change aussi quelques réglages de jeu.",
                "pve|PvE (joueurs contre le monde)", "pvp|PvP (joueurs contre joueurs)").Arg("-{v}");
            b.Int("saving", "Enregistrement du monde en mémoire, toutes les", 600, 60, 86400,
                "En secondes. 600 = toutes les 10 minutes. Ce n'est pas encore écrit sur le disque.").Arg("-saving={v}");
            b.Int("backup", "Écriture du monde sur le disque, toutes les", 900, 60, 86400,
                "En secondes. 900 = toutes les 15 minutes. Si le serveur plante, tu perds ce qui s'est passé depuis la dernière écriture.").Arg("-backup={v}");

            // ------------------------------------------------------------------ Copies de secours
            b.Cat("Copies de secours");
            b.Bool("initbackup", "Faire une copie du monde à chaque démarrage", false).Arg("-initbackup");
            b.Text("backupinterval", "Copie automatique du monde, toutes les", "",
                "En minutes. Vide = pas de copie automatique. Le serveur n'efface jamais les anciennes copies : pense à faire le ménage.").Arg("-backupinterval={v}");

            // ------------------------------------------------------------------ Réglages de jeu
            b.Cat("Réglages de jeu");
            b.Text("coef", "Modèle de réglages à charger", "",
                "Nom d'un modèle fourni avec le serveur dans WS\\Config\\GameplaySettings, par exemple PvE_10P_3x. Vide = réglages du serveur.").Arg("-coef={v}");

            // ------------------------------------------------------------------ Groupe de serveurs
            b.Cat("Groupe de serveurs");
            b.Text("serverid", "Numéro de ce serveur dans le groupe", "",
                "Pour relier plusieurs serveurs (voyage entre les cartes). Un numéro différent par serveur. Ne le change plus ensuite : les personnages y sont rattachés. Vide = serveur seul.").Arg("-serverid={v}");
            b.Text("mainserverport", "Serveur principal : port d'écoute du groupe", "",
                "À remplir seulement sur le serveur principal. Port TCP à garder privé : ne l'ouvre pas sur ta box.").Arg("-mainserverport={v}");
            b.Text("clientserverconnect", "Serveur secondaire : adresse du serveur principal", "",
                "À remplir seulement sur les autres serveurs du groupe, sous la forme adresse:port (le port d'écoute du serveur principal).").Arg("-clientserverconnect={v}");


            b.Cat("Jeu : essentiel");
            b.In("game");
            b.Num("ExpRatio", "Expérience gagnée (×)", 1, 0.1, 100, "Niveau de conscience du personnage.");
            b.Num("CaiJiDiaoLuoRatio", "Récolte à la main : quantité (×)", 1, 1, 10);
            b.Num("FaMuDiaoLuoRatio", "Bois récolté (×)", 1, 1, 10);
            b.Num("CaiKuangDiaoLuoRatio", "Minerai récolté (×)", 1, 1, 10);
            b.Num("ZhiZuoTimeRatio", "Vitesse de fabrication (×)", 1, 0.1, 1000, "Plus haut = plus rapide.");
            b.Num("ShiWuXiaoHaoRatio", "Faim (×)", 1, 0, 2, "Plus bas = on a faim moins vite.");
            b.Num("ShuiXiaoHaoRatio", "Soif (×)", 1, 0, 2, "Plus bas = on a soif moins vite.");
            b.Num("NaiJiuXiShu", "Usure de l'équipement (×)", 1, 0, 2, "0 = rien ne s'use.");
            b.Num("MaxFuZhongRatio", "Poids transportable (×)", 1, 1, 100);
            b.Bool("RuQinKaiGuan", "Invasions de barbares sur la base", true);
            b.Bool("JianZhuFuLanKaiGuan", "Les constructions se dégradent avec le temps", true);
            b.Int("GongHuiMaxMember", "Joueurs par tribu, au plus", 20, 1, 100);
            b.Bool("PlayerDeathCantDropItemKaiGuan", "On garde ses objets en mourant", false);

            b.Cat("Expérience et niveaux");
            b.In("game");
            b.Num("ChengZhangExpRatio", "Expérience de croissance du personnage (×)", 1, 0.1, 100);
            b.Num("MJExpRatio", "Expérience du masque (×)", 1, 0.1, 100);
            b.Num("ShuLianDuExpRatio", "Expérience des métiers et des armes (×)", 1, 0.1, 100, "Les maîtrises.");
            b.Num("CaiJiExpRatio", "Expérience de récolte (×)", 1, 0, 100);
            b.Num("ZhiZuoExpRatio", "Expérience de fabrication (×)", 1, 0, 100);
            b.Num("ShaGuaiExpRatio", "Expérience des ennemis tués (×)", 1, 0, 100);
            b.Num("QiTaExpRatio", "Expérience des autres sources (×)", 1, 0, 100);
            b.Num("TrainingExpRatio", "Expérience au terrain d'entraînement (×)", 1, 0.1, 100);
            b.Num("ShaGuaiExpShareRatio", "Part d'expérience donnée aux joueurs de la tribu proches", 0.2, 0, 1, "De 0 à 1.");
            b.Num("ChuZhanZuRenShaGuaiExpShareRatio", "Expérience partagée avec les membres de tribu qui t'accompagnent (×)", 1, 0, 10);
            b.Num("OtherShaGuaiExpShareRatio", "Expérience partagée avec les autres suiveurs (×)", 1, 0, 10);
            b.Int("MaxLevel", "Niveau de conscience maximum", 60, 1, 60);
            b.Int("InitialDefaultAwarenessLevel", "Niveau de conscience d'un nouveau personnage", 1, 1, 60);
            b.Int("FirstDayMaxAwarenessLevel", "Niveau maximum le 1er jour du serveur", 60, 1, 60);
            b.Int("SecondDayMaxAwarenessLevel", "Niveau maximum le 2e jour du serveur", 60, 1, 60);
            b.Int("ThirdDayMaxAwarenessLevel", "Niveau maximum le 3e jour du serveur", 60, 1, 60);
            b.Int("FourthDayMaxAwarenessLevel", "Niveau maximum le 4e jour du serveur", 60, 1, 60);
            b.Int("FifthDayMaxAwarenessLevel", "Niveau maximum le 5e jour du serveur", 60, 1, 60);
            b.Int("SixthDayMaxAwarenessLevel", "Niveau maximum le 6e jour du serveur", 60, 1, 60);
            b.Int("SeventhDayMaxAwarenessLevel", "Niveau maximum le 7e jour du serveur", 60, 1, 60);
            b.Int("EighthDayMaxAwarenessLevel", "Niveau maximum le 8e jour du serveur", 60, 1, 60);
            b.Int("NinthDayMaxAwarenessLevel", "Niveau maximum le 9e jour du serveur", 60, 1, 60);
            b.Int("TenthDayMaxAwarenessLevel", "Niveau maximum le 10e jour du serveur", 60, 1, 60);
            b.Num("BeiDongYiJiShuXingRatio", "Joueurs : gain d'attributs passifs par niveau (×)", 1, 0, 10);
            b.Num("ZhuDongYiJiShuXingRatio", "Joueurs : gain d'attributs actifs par niveau (×)", 1, 0, 10);
            b.Num("ErJiShuXingRatio", "Joueurs : gain d'attributs secondaires par niveau (×)", 1, 0.5, 10);
            b.Bool("IsOpenGuideTask", "Missions du tutoriel", true);

            b.Cat("Récolte et butin");
            b.In("game");
            b.Num("DongWuShiTiDiaoLuoRatio", "Ressources sur les animaux tués (×)", 1, 1, 10);
            b.Num("DongWuShiTiZhongYaoDiaoLuoRatio", "Matériaux rares sur les animaux tués (×)", 1, 1, 10);
            b.Num("CaiJiShengChanJianZhuDiaoLuoRatio", "Production des bâtiments de récolte automatique (×)", 1, 0.5, 10);
            b.Num("PuTongRenDiaoLuoRatio", "Butin des ennemis ordinaires (×)", 1, 1, 10);
            b.Num("JingYingRenDiaoLuoRatio", "Butin des ennemis d'élite (×)", 1, 1, 10);
            b.Num("BossRenDiaoLuoRatio", "Butin des boss (×)", 1, 1, 10);
            b.Num("BaoXiangDropRatio", "Contenu des coffres (×)", 1, 1, 10);
            b.Int("BaoXiangDiaoLuoDengJi", "Niveau du contenu des coffres", 0, 0, 4, "De 0 à 4.");
            b.Bool("ChestDropEquipmentMaxQualitySwitch", "L'équipement des coffres est toujours de la meilleure qualité", false);
            b.Bool("TeShuDaoJuDropXiShuJiaChengKaiGuan", "Les multiplicateurs de butin comptent aussi pour les objets spéciaux", false);
            b.Num("NormalEquipDropRatioCorrection", "Équipement lâché par les ennemis ordinaires (×)", 1, 0, 5);
            b.Num("EliteEquipDropRatioCorrection", "Équipement lâché par les ennemis d'élite (×)", 1, 0, 5);
            b.Num("BossEquipDropRatioCorrection", "Équipement lâché par les boss (×)", 1, 0, 5);
            b.Num("NormalEquipDurabilityCorrection", "Solidité de l'équipement lâché par les ennemis ordinaires (×)", 1, 0, 5);
            b.Num("EliteEquipDurabilityCorrection", "Solidité de l'équipement lâché par les ennemis d'élite (×)", 1, 0, 5);
            b.Num("BossEquipDurabilityCorrection", "Solidité de l'équipement lâché par les boss (×)", 1, 0, 5);
            b.Num("CaiJiDamageRatio", "Efficacité de la récolte (×)", 1, 0, 5, "Dégâts faits aux arbres, rochers, etc.");
            b.Num("ZiYuanShengMingRatio", "Solidité des ressources (×)", 1, 0.1, 10, "Plus haut = on tape plus longtemps, on récolte plus de fois.");
            b.Num("ZhiBeiChongShengRatio", "Repousse de la végétation (×)", 1, 0.1, 10);
            b.Num("WanJiaZiYuanJinShuaBanJing", "Distance autour des joueurs où rien ne repousse (×)", 1, 0, 100);
            b.Num("JianZhuZiYuanJinShuaBanJing", "Distance autour des constructions où rien ne repousse (×)", 1, 0, 100);
            b.Bool("ShuaXinNPCKaiGuan", "Les camps ennemis se repeuplent même avec un joueur à côté", false);

            b.Cat("Survie et personnage");
            b.In("game");
            b.Num("QiXiXiaoHaoRatio", "Consommation de souffle (×)", 1, 0, 2);
            b.Num("ShengMingHuiFuRatio", "Récupération de vie (×)", 1, 0, 10);
            b.Num("TiLiHuiFuRatio", "Récupération d'endurance (×)", 1, 0, 5);
            b.Num("QiXiHuiFuRatio", "Récupération de souffle (×)", 1, 0, 5);
            b.Num("PhysicalRecoveryIntervalRate", "Délai avant que l'endurance remonte (×)", 1, 0, 5);
            b.Num("MentalRecoveryRate", "Récupération du moral (×)", 1, 0, 10);
            b.Bool("JingShenNoXiaoHao", "Le moral ne baisse jamais", false);
            b.Num("JiaSiHuiFuRatio", "Récupération de vie quand on est à terre (×)", 1, 0, 10);
            b.Bool("BinSiKaiGuan", "On tombe à terre avant de mourir", true);
            b.Num("ChongsuRatio", "Attente avant de réapparaître (×)", 1, 0.1, 100, "Plus haut = plus long.");
            b.Bool("FuHuoMoveSiWangBaoKaiGuan", "Le sac laissé à la mort revient à ton point de réapparition", false);
            b.Num("WuPinXiaoHuiTime", "Durée de vie du sac laissé à la mort (×)", 1, 0, 100);
            b.Bool("PVEOnlyTongGuiShuCanOpenKaiGuan", "En PvE, seule ta tribu peut ouvrir ton sac de mort", true);
            b.Bool("DungeonReborn", "On peut réapparaître dans les donjons", true);
            b.Int("RoleBagCapacity", "Cases du sac du joueur", 60, 30, 256);
            b.Num("XiuLiXuYaoCaiLiaoRatio", "Matériaux demandés pour réparer (×)", 1, 0, 1, "De 0 à 1.");
            b.Num("XiuLiJiangNaiJiuShangXianRatio", "Solidité maximale perdue à chaque réparation (×)", 1, 0, 1, "De 0 à 1. 0 = réparer n'abîme pas.");
            b.Num("WuPinFuHuaiRatio", "Vitesse à laquelle les objets pourrissent (×)", 1, 0, 5, "0 = rien ne pourrit.");
            b.Num("RanLiaoXiaoHaoRatio", "Consommation de combustible (×)", 1, 0, 2);
            b.Num("YingHuoRanShaoSuDuRatio", "Vitesse à laquelle le feu de camp brûle son combustible (×)", 1, 0, 5);
            b.Bool("MakeUseAroundRongQiKaiGuan", "Fabriquer avec ce qui est dans les coffres voisins", true);
            b.Bool("PanpaKaiGuan", "Escalade autorisée", true);
            b.Bool("BanGlider", "Deltaplane interdit", false);
            b.Bool("WanMeiChongSu", "Remodelage parfait du personnage", true);
            b.Num("RollingInvincibleTimeRatio", "Durée d'invincibilité pendant la roulade (×)", 1, 0.5, 1, "De 0,5 à 1.");
            b.Num("ConverPropsSpeedRatio", "Vitesse du convertisseur mystérieux (×)", 5, 1, 100);
            b.Int("MaxConvertCount", "Objets convertis en une fois, au plus", 3, 1, 100);
            b.Bool("OpenEscMenuInfJianZao", "Construction sans limite dans le menu Échap", false);

            b.Cat("Combat et ennemis");
            b.In("game");
            b.Num("DongWuDamageRatio", "Dégâts des animaux et des machines sur les joueurs (×)", 1, 0, 10);
            b.Num("MaRenDamageRatio", "Dégâts des barbares sur les joueurs (×)", 1, 0, 10);
            b.Num("BeDamageByYeShengRatio", "Dégâts reçus des créatures sauvages (×)", 1, 0, 10);
            b.Num("WanJiaBeiXiaoRenRatio", "Dégâts reçus des petits ennemis humains (×)", 0.8, 0, 1, "De 0 à 1.");
            b.Num("WanJiaBeiXiaoTiRatio", "Dégâts reçus des petites créatures (×)", 0.8, 0, 1, "De 0 à 1.");
            b.Num("ManRenTiLiDamageRatio", "Barbares : endurance perdue quand tu pares (×)", 1, 0, 5);
            b.Num("ManRenTenacityDamageRatio", "Barbares : ténacité perdue par les joueurs (×)", 1, 0, 5);
            b.Num("ManRenBossTiLiDamageRatio", "Boss barbares : endurance perdue quand tu pares (×)", 1, 0, 5);
            b.Num("ManRenBossTenacityDamageRatio", "Boss barbares : ténacité perdue par les joueurs (×)", 1, 0, 5);
            b.Num("DongWuTiLiDamageRatio", "Animaux : endurance perdue quand tu pares (×)", 1, 0, 5);
            b.Num("DongWuTenacityDamageRatio", "Animaux : ténacité perdue par les joueurs (×)", 1, 0, 5);
            b.Num("DongWuBossTiLiDamageRatio", "Boss animaux : endurance perdue quand tu pares (×)", 1, 0, 5);
            b.Num("DongWuBossTenacityDamageRatio", "Boss animaux : ténacité perdue par les joueurs (×)", 1, 0, 5);
            b.Int("AIDengJi", "Niveau d'intelligence des ennemis", 1, 1, 3, "De 1 à 3.");
            b.Int("ReboundDifficulty", "Difficulté de la parade (PvE)", 1, 0, 2, "De 0 à 2.");
            b.Num("PlayerSweepRangeScale", "Portée des coups de balayage des joueurs en PvE (×)", 1, 0.1, 10);
            b.Bool("DynamicBossStats", "Force des boss adaptée au nombre de joueurs", true);
            b.Bool("IsPlayBossAppearanceSequence", "Scène d'arrivée des boss", true);
            b.Bool("SpecialBossSwitch", "Boss spéciaux", true);
            b.Num("CurProfInitRatio", "Maîtrise de départ des élites et des boss", 0, 0, 1, "De 0 à 1. 0 = normale, 1 = au maximum.");
            b.Num("MaRenBeiDongYiJiShuXingRatio", "Barbares : gain d'attributs passifs (×)", 1, 1, 10);
            b.Num("MaRenZhuDongYiJiShuXingRatio", "Barbares : gain d'attributs actifs (×)", 1, 1, 10);
            b.Num("MaRenErJiShuXingRatio", "Barbares : gain d'attributs secondaires (×)", 1, 0.5, 10);
            b.Num("ManRenPinZhiRatio", "Qualité des barbares (×)", 1, 0, 5);
            b.Num("MainGunUseTimeCD", "Temps de recharge du canon principal", 1, 0, 10, "En minutes.");

            b.Cat("Tribu et membres");
            b.In("game");
            b.Int("GongHuiMaxZhaoMuCount", "Membres recrutés par tribu, au plus", 40, 1, 1000);
            b.Int("GeRenMaxZhaoMuCount", "Membres recrutés par joueur, masque niveau 1", 6, 1, 100);
            b.Int("GeRenMaxZhaoMuCount_Two", "Membres recrutés par joueur, masque niveau 2", 10, 1, 200);
            b.Int("GeRenMaxZhaoMuCount_Three", "Membres recrutés par joueur, masque niveau 3", 15, 1, 1000);
            b.Num("AddRenKeDuRatio", "Vitesse de recrutement des barbares (×)", 1, 0.1, 1000);
            b.Int("ManRenChuZhanCount", "Membres de tribu qui t'accompagnent en même temps", 1, 1, 100);
            b.Bool("JiQiChuZhanKaiGuan", "Les machines peuvent t'accompagner", true);
            b.Bool("ZuRenDirectCunQu", "Les membres de tribu prennent et rangent à distance", true);
            b.Num("XinQingZengZhang", "Hausse de l'humeur des membres (×)", 1, 0, 10);
            b.Num("XinQingJianShao", "Baisse de l'humeur des membres (×)", 1, 0, 10);
            b.Num("TiaoWuLengQueTime", "Attente entre deux danses au feu de camp", 4, 0, 24, "En heures.");
            b.Int("XinXiLuRu", "Membres de tribu enregistrés pour être ramenés à la vie, au plus", 5, 1, 10);
            b.Int("XiuMianOfflineDays", "Jours d'absence avant que tes membres s'endorment", 7, 0, 360);
            b.Int("MaxXiuMianCangCount", "Capsules de sommeil, au plus", 50, 1, 100);
            b.Num("ZhaoHuanDisRatio", "Distance d'appel de la monture ou des membres (×)", 1, 1, 100);
            b.Int("GeRenBiaoJiMaxCount", "Repères personnels sur la carte, au plus", 20, 1, 100);
            b.Int("GongHuiBiaoJiMaxCount", "Repères de tribu sur la carte, au plus", 20, 1, 100);
            b.Bool("YunXuOtherDaKaiGongZuoTai", "Les autres joueurs peuvent ouvrir tes ateliers", false);
            b.Bool("YunXuOtherDaKaiXiangZi", "Les autres joueurs peuvent ouvrir tes coffres", false);
            b.Bool("TribalExplorationKaiGuan", "Événements d'exploration de tribus", true);
            b.Bool("RuinsExplorationKaiGuan", "Événements d'exploration de ruines", true);
            b.Bool("TribalTransportSwitch", "Événements de convoi de tribu", true);
            b.Bool("RelicChestEventSwitch", "Événements de coffre de relique", false);
            b.Bool("BossDeathEventSwitch", "Événements à la mort d'un boss", false);

            b.Cat("Animaux et cultures");
            b.In("game");
            b.Int("GongHuiMaxDongWuCount", "Animaux par tribu, au plus", 50, 1, 1000);
            b.Int("GeRenMaxDongWuCount", "Animaux par joueur, au plus", 10, 1, 1000);
            b.Int("GongHuiMaxSpecDongWuCount", "Animaux spéciaux par tribu, au plus", 1, 1, 100);
            b.Int("GeRenMaxSpecDongWuCount", "Animaux spéciaux par joueur, au plus", 1, 1, 100);
            b.Int("AnimalFollowerMaxCount", "Animaux qui te suivent en même temps", 1, 0, 100);
            b.Int("DongWuChuZhanCount", "Animaux qui combattent avec toi en même temps", 1, 1, 100);
            b.Num("DongWuShengZhangRatio", "Croissance des animaux (×)", 1, 0, 1000);
            b.Num("FanZhiJianGeRatio", "Attente entre deux reproductions (×)", 1, 0, 100);
            b.Num("DongWuShengChanJianGeRatio", "Attente entre deux productions des animaux (×)", 1, 0, 100);
            b.Num("DongWuChanChuRatio", "Quantité produite par les animaux (×)", 1, 0, 10);
            b.Num("DongWuXiaoHaoShiWuRatio", "Faim des animaux (×)", 1, 0, 2);
            b.Num("DongWuXiaoHaoShuiRatio", "Soif des animaux (×)", 1, 0, 2);
            b.Num("FuHuaSpeed", "Vitesse d'éclosion des œufs (×)", 1, 0, 1000);
            b.Num("DongWuPinZhiRatio", "Qualité des animaux (×)", 1, 0, 5);
            b.Num("DongWuBeiDongYiJiShuXingRatio", "Animaux : gain d'attributs passifs (×)", 1, 1, 10);
            b.Num("DongWuZhuDongYiJiShuXingRatio", "Animaux : gain d'attributs actifs (×)", 1, 1, 10);
            b.Num("DongWuErJiShuXingRatio", "Animaux : gain d'attributs secondaires (×)", 1, 0.5, 10);
            b.Num("KurmaFuZhongRatio", "Poids porté par les animaux plateformes (×)", 1, 0, 10);
            b.Num("ZuoWuDropRatio", "Récolte des cultures (×)", 1, 0.5, 10);
            b.Num("ZuoWuShengZhangRatio", "Pousse des cultures (×)", 1, 0.1, 1000);
            b.Num("ZuoWuFeiLiaoXiaoHaoRatio", "Engrais consommé par les cultures (×)", 1, 0, 2);
            b.Num("ZuoWuShuiXiaoHaoRatio", "Eau consommée par les cultures (×)", 1, 0, 2);
            b.Num("ZuoWuXiaoHuiRatio", "Vitesse à laquelle une culture pas récoltée se perd (×)", 1, 0, 10);

            b.Cat("Construction");
            b.In("game");
            b.Num("JianZhuFuLanMul", "Vitesse de dégradation des constructions (×)", 1, 0, 5);
            b.Num("JianZhuXiuLiMul", "Vitesse de réparation des constructions (×)", 1, 0, 10);
            b.Bool("KaiQiJianZhuHuiXueBuilding", "Les constructions se réparent toutes seules", true);
            b.Bool("JianZhuGaoDuLimit", "Limite de hauteur des constructions", true);
            b.Bool("JianZhuAroundNumLimit", "Limite de constructions par zone", true);
            b.Bool("JinJianQuKaiGuan", "Zones où il est interdit de construire", true);
            b.Bool("JianZhuMirageKaiGuan", "Plans fantômes (pré-construction)", true);
            b.Bool("ProtectJianZhuInYingHuoSwitch", "Constructions protégées autour du feu de camp", false);
            b.Int("MaxGenRenYingHuoNumber", "Feux de camp par joueur, au plus", 6, 1, 100);
            b.Int("MaxGongHuiYingHuoNumber", "Feux de camp par tribu, au plus", 6, 6, 100);
            b.Int("MaxChuanSongMenNumber", "Portails de téléportation, au plus", 10, 10, 100);
            b.Bool("JianZhuChuanSongMenPlusKaiGuan", "On passe les portails avec ses objets", false);
            b.Bool("TransDoorInterworkKaiGuan", "Portails reliés entre eux", true);
            b.Int("MaxConveyorCount", "Tapis roulants, au plus", 1000, 1, 10000, "Par joueur ou par tribu.");
            b.Int("MaxDongLiKuangChangCount", "Mines motorisées, au plus", 10, 1, 1000, "Par joueur ou par tribu.");
            b.Int("MaxDiCiCount", "Pièges à pointes, au plus", 400, 1, 1000);
            b.Bool("PingTaiBuildRangeLimit", "Limite de zone de construction sur les éléphants et les bateaux", true);
            b.Bool("PingTaiJianZhuNumLimit", "Limite de pièces posées sur les éléphants et les bateaux", true);
            b.Num("MaxPingTaiJianZhuNumMul", "Pièces posées sur les éléphants et les bateaux, au plus (×)", 0.1, 0, 10);
            b.Int("GeRenMaxRaftSpaceCount", "Bateaux par joueur, au plus", 2, 1, 10);
            b.Int("GongHuiMaxRaftSpaceCount", "Bateaux par tribu, au plus", 10, 1, 20);
            b.Int("GeRenMaxSpecRaftSpaceCount", "Bateaux spéciaux par joueur, au plus", 1, 1, 10);
            b.Int("GongHuiMaxSpecRaftSpaceCount", "Bateaux spéciaux par tribu, au plus", 2, 2, 20);
            b.Num("CrewCountRatio", "Taille des équipages (×)", 1, 0, 10);
            b.Bool("ShipBlueprintBuildConsumeSwitch", "Construire un bateau d'après un plan consomme les matériaux", true);

            b.Cat("Invasions");
            b.In("game");
            b.Bool("SuiJiRuQinKaiGuan", "Invasions au hasard", true);
            b.Num("ReDuXiShu", "Vitesse à laquelle la base attire les invasions (×)", 1, 0.1, 100, "Plus haut = invasions plus fréquentes.");
            b.Num("RuQinGuiMoXiShu", "Taille des invasions (×)", 1, 0, 10);
            b.Num("RuQinQiangDuXiShu", "Force des envahisseurs (×)", 1, 0, 10);
            b.Num("RuQinGuaiLevelXiShu", "Niveau des envahisseurs (×)", 1, 0, 10);
            b.Int("RuQinGuaiCountMin", "Envahisseurs par invasion, au moins", 8, 1, 50);
            b.Int("RuQinGuaiCountMax", "Envahisseurs par invasion, au plus", 128, 2, 256);
            b.Int("RuQinPerBoGuaiMin", "Envahisseurs par vague, au moins", 3, 1, 50);
            b.Int("RuQinPerBoGuaiMax", "Envahisseurs par vague, au plus", 16, 1, 256);
            b.Int("TanChaMinuteLimit", "Durée de l'alerte avant l'invasion", 20, 1, 100, "En minutes.");
            b.Int("JinGongMinuteLimit", "Durée maximale d'une invasion", 90, 30, 120, "En minutes.");
            b.Int("LengQueMinuteLimit", "Attente entre deux invasions d'une même tribu", 1440, 1, 14400, "En minutes. 1440 = un jour.");
            b.Int("RuQinMaxChangCiCount", "Invasions en même temps sur le serveur, au plus", 2, 1, 5);
            b.Int("RuQinBeginHour", "Heure à partir de laquelle une invasion peut commencer", 0, 0, 23);
            b.Int("RuQinEndHour", "Heure après laquelle plus aucune invasion ne commence", 24, 1, 24);
            b.Int("RuQinSucceedPrizeTimes", "Défenses réussies entre deux récompenses", 3, 1, 10);
            b.Bool("ManageModeRuQin", "Règles d'invasion du mode gestion", false);
            b.Num("ManageModeRuQinCountDownTimeRatio", "Compte à rebours des invasions en mode gestion (×)", 1, 0, 10);
            b.Num("YeShengHitJianZhuShangHaiRatio", "Dégâts des ennemis sauvages sur les constructions (×)", 4, 0, 10);

            b.Cat("Monde et PvP");
            b.In("game");
            b.Num("GameWorldTimePower", "Vitesse du temps", 24, 1, 288, "24 = normal. Plus haut = journées plus courtes.");
            b.Num("GameWorldDayTimePortion", "Part du jour dans une journée", 0.8, 0, 1, "De 0 à 1. 0,8 = 80 % de jour, 20 % de nuit.");
            b.Bool("HuXIangShangHaiKaiGuan", "Les joueurs peuvent se blesser entre eux (PvP)", false);
            b.Bool("YouFangShangHaiKaiGuan", "Tirs alliés", false);
            b.Bool("PlayerYouFangShangHaiKaiGuan", "Tirs alliés entre joueurs en PvP", true);
            b.Num("PVP_ShangHaiRatio_JinZhan", "PvP : dégâts au corps à corps (×)", 0.4, 0, 1, "De 0 à 1.");
            b.Num("PVP_ShangHaiRatio_YuanCheng", "PvP : dégâts à distance (×)", 0.4, 0, 1, "De 0 à 1.");
            b.Num("PVP_ShangHaiRatio_PlayerToPlayer_DiFang", "PvP : dégâts entre joueurs ennemis (×)", 1, 0, 5);
            b.Num("PVP_ShangHaiRatio_PlayerToPlayer_YouFang", "PvP : dégâts entre joueurs alliés (×)", 0.06, 0, 1, "De 0 à 1.");
            b.Num("PVP_GAPVPDamageRatio", "PvP : dégâts entre tribus (×)", 1, 0, 5);
            b.Num("GongJiJianZhuDamageRatio", "Dégâts des joueurs et de leurs troupes quand ils attaquent une construction (×)", 1, 0, 5);
            b.Num("WanJiaHitJianZhuShangHaiRatio", "Dégâts des joueurs et de leurs troupes sur les constructions (×)", 1, 0, 5);
            b.Bool("IgnoreEnemyJianZhuInSelfYingHuo", "Les constructions ennemies dans la zone de ton feu de camp sont ignorées", true);
            b.Int("PVPTimeEuropeWorkStartTime", "PvP en semaine (région Europe) : heure de début", 0, 0, 24, "Heure UTC.");
            b.Int("PVPTimeEuropeWorkEndTime", "PvP en semaine (région Europe) : heure de fin", 24, 0, 24, "Heure UTC.");
            b.Int("PVPTimeEuropeNoWorkStartTime", "PvP le week-end (région Europe) : heure de début", 0, 0, 24, "Heure UTC.");
            b.Int("PVPTimeEuropeNoWorkEndTime", "PvP le week-end (région Europe) : heure de fin", 24, 0, 24, "Heure UTC.");
            b.Int("PVPTimeAmericaWorkStartTime", "PvP en semaine (région Amérique) : heure de début", 0, 0, 24, "Heure UTC.");
            b.Int("PVPTimeAmericaWorkEndTime", "PvP en semaine (région Amérique) : heure de fin", 24, 0, 24, "Heure UTC.");
            b.Int("PVPTimeAmericaNoWorkStartTime", "PvP le week-end (région Amérique) : heure de début", 0, 0, 24, "Heure UTC.");
            b.Int("PVPTimeAmericaNoWorkEndTime", "PvP le week-end (région Amérique) : heure de fin", 24, 0, 24, "Heure UTC.");
            b.Int("PVPTimeAsiaWorkStartTime", "PvP en semaine (région Asie) : heure de début", 0, 0, 24, "Heure UTC.");
            b.Int("PVPTimeAsiaWorkEndTime", "PvP en semaine (région Asie) : heure de fin", 24, 0, 24, "Heure UTC.");
            b.Int("PVPTimeAsiaNoWorkStartTime", "PvP le week-end (région Asie) : heure de début", 0, 0, 24, "Heure UTC.");
            b.Int("PVPTimeAsiaNoWorkEndTime", "PvP le week-end (région Asie) : heure de fin", 24, 0, 24, "Heure UTC.");
            b.Int("XiuMianDistance", "Distance où les créatures s'endorment loin des joueurs", 10000, 3000, 16000, "Performance. Doit rester au-dessus de la distance de réveil.");
            b.Int("HuanXingDistance", "Distance où les créatures se réveillent près des joueurs", 9000, 2000, 15100, "Performance.");
            b.Bool("WuLiYouHuaKaiGuan", "Physique allégée au loin", true, "Performance.");
            b.Int("WuLiYouHuaDist", "Distance à partir de laquelle la physique est allégée", 6666, 5000, 16000, "Performance.");
        }
    }
}
