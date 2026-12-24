namespace EmpireAtWar.Tests.Editor
{
    /// <summary>
    /// "id key" of every unit that saves and online matches may already name. A row is never edited or removed, also
    /// when the unit retires; a new unit needs no row until a build with it has shipped.
    /// </summary>
    public static class ReleasedUnits
    {
        public static readonly string[] SHIPS =
        {
            "0 Venator", "1 Acclamator", "2 Arquitens", "5 HeavyDreadnought", "7 Rothana", "8 Resolute",
            "9 Mandator", "10 Imperator", "11 StealthCorvette", "12 VenatorII", "13 CR70", "14 Pelta",
            "15 Carrack", "16 Centax", "17 Secutor", "19 Praetor", "100 Providence", "101 Recusant",
            "102 Munificent", "103 Lucrehulk", "104 Malevolence", "105 Captor", "106 PatrolFrigate", "107 C9979",
            "108 Dispatcher", "109 Invincible", "110 Peleset", "111 Wavecrest", "112 Bulwark", "113 Recalcitrant",
            "114 RecusantDreadnought", "115 DHOmni", "116 BulwarkII", "117 Diamond", "118 Lupus",
            "119 InvisibleHand", "200 Victory", "201 ISDI", "202 VictoryI", "203 VictoryII",
            "204 ArquitensImperialCruiser", "205 ISDII", "207 Executor", "208 RaiderCorvette",
            "209 AcclamatorAssault", "210 Tector", "211 ImperialVenator", "212 Procursator", "213 Allegiance",
            "214 Titan", "215 Tartan", "216 Gladiator", "217 InterdictorStarDestroyer", "218 Chimaera",
            "219 Devastator", "220 Xyston", "221 Resurgent", "300 NebulonB", "301 CorellianCorvette",
            "302 MonCalCruiser", "303 HomeOne", "304 MC75Profundity", "305 MC80Independence",
            "306 CorellianBattlecruiser", "307 MC30c", "308 CD273", "309 AssaultFrigateMkII", "310 Dauntless",
            "311 MC50", "312 BothanAssaultCruiser", "320 QuasarFire", "321 Liberator", "322 Endurance",
            "323 MC80Justice", "324 MC80Freedom", "325 MC80bRemonda", "326 MediatorBattlecruiser", "330 Nebula",
            "331 ViscountPrototype", "332 ViscountDreadnought", "333 SunderedHeart", "334 Profundity",
            "400 Crusader", "401 InterceptorIV", "402 Vengeance", "403 Aggressor", "404 Keldabe", "405 Merciless",
            "406 Kandosii", "407 TaggeBattlecruiser", "408 Dorbulla", "409 Qunaalac", "410 Bloodstar",
            "500 InterceptorFrigate", "501 IPV1", "502 MandalorianKeldabe"
        };

        public static readonly string[] SQUADRONS =
        {
            "0 Delta7", "1 AWing", "2 ARC170", "3 YWing", "4 NTB630", "5 V19Torrent", "6 VWing",
            "7 PloKoonDelta7B", "8 ObiWanKenobiEta2", "9 MaceWinduEta2", "10 AnakinSkywalkerEta2", "11 A6",
            "12 CloneZ95", "13 NabooN1", "100 Belbullab22", "101 DroidBomber", "102 Vulture",
            "103 JangoFettSlaveI", "104 AsajjVentressGinivex", "105 SevranceTannGinivex", "106 HyenaBomber",
            "107 TriFighter", "108 Mankvim", "109 CoyoteBomber", "200 TIEFighter", "201 TIEBomber",
            "202 TIEAvenger", "203 TIEInterceptor", "204 TIEBrute", "205 TIEPunisher", "206 BobaFettSlaveI",
            "207 TIEDefender", "208 DarthVaderTIEAdvanced", "300 XWing", "301 YWingBomber",
            "302 HanSoloMillenniumFalcon", "303 LukeRedSquadron", "304 TWing", "305 EWing", "306 BWing",
            "307 UWing", "400 StarViper", "401 SkiprayBlastboat", "402 AssaultFighter", "403 BosskHoundsTooth",
            "404 IG88IG2000"
        };
    }
}
