using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Editor;
using EmpireAtWar.Editor.Rendering;
using EmpireAtWar.Editor.Ship;
using EmpireAtWar.Game.Content;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// Builds and registers the Awakening of the Rebellion capitals in Specs.json from the staged FBX and textures. Every
/// entry point takes the ship name: Build, SetPowerAbility, Register, SetRoles, in that order (see README.md). All are
/// safe to rerun. The pirate ship's roster rows and jobs come from Tools/DockShop/PirateShipRosters.cs.
/// </summary>
public static class AotrCapitalsBuilder
{
    private const string FOLDER = "Tools/Blender/AotrCapitals/";
    private const string UNDERWORLD = "Underworld", PIRATE = "Pirate";
    private const string SHIP_LIT = "EmpireAtWar/Ship Lit";
    // Same donor as the Keldabe and the Kandosii: a capital with a hangar component.
    private const string DONOR_VIEW = "Assets/Prefabs/Models/Ships/Separatist/View/BulwarkIIShipView.prefab";
    private const string DONOR_VISUAL_CHILD = "BulwarkII";
    private const string DONOR_DATA = "Assets/Settings/Data/Ship/Separatist/BulwarkIIShipData.asset";
    private const string DONOR_WRECK = "Assets/Settings/Data/Models/Wrecks/Separatist/BulwarkIIWreckData.asset";
    private const string DONOR_PREVIEW = "Assets/Prefabs/Ui/Reinforcement/BulwarkIIReinforcementView.prefab";
    private const string SHIELD_REGEN_TIERS = "Assets/Settings/Data/Ship/Underworld/UnderworldShipShieldRegenTiersData.asset";
    private const float RING_VISIBLE_FRACTION = 1038f / 1254f;
    private const float RING_MARGIN = 1.15f;
    private const float MUZZLE_CLEARANCE = 0.3f;
    // UNIT_LIGHT_BRIGHTNESS: overlay offset 1.5 per mille of the hull radius.
    private const float LIGHT_OFFSET_SHARE = 0.0015f;
    // HullDamageMarkScaleTool: Victory's hull radius is the reference for mark scale 1.3.
    private const string MARK_REFERENCE_VIEW = "Assets/Prefabs/Models/Ships/Empire/View/VictoryShipView.prefab";
    private const float MARK_REFERENCE_SCALE = 1.3f;
    private const float GLOW_INTENSITY = 1.6f;
    // Every capital banks 23.4 degrees; the narrow Bulwark II is the exception.
    private const float BANK_ANGLE = 23.4f;
    // Squadrons appear this far outside the hangar hardpoint.
    private const float HANGAR_LAUNCH_DISTANCE = 12f;

    private enum Yaw { Side, Fore, Aft }
    /// <summary>Direction a socket inside the hull moves until it is outside it.</summary>
    private enum Push { None, Side, Up, Down, Fore, Aft }

    /// <summary>Guns of one kind; a socket is a source bone, two bones ("A+B", their middle) or "deck:x,z" / "keel:x,z".</summary>
    private sealed class Guns
    {
        public string Name;
        public WeaponType Type;
        public Yaw Yaw;
        public Push Push;
        public float HalfArc;
        public bool MainBattery;
        public string[] Sockets;

        public Guns(string name, WeaponType type, Yaw yaw, Push push, float halfArc, bool mainBattery, params string[] sockets)
        {
            Name = name; Type = type; Yaw = yaw; Push = push; HalfArc = halfArc; MainBattery = mainBattery; Sockets = sockets;
        }

        public static Guns PointDefense(params string[] sockets) =>
            new Guns("PointDefense", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), Yaw.Fore, Push.Up, 180f, false, sockets);
    }

    private sealed class Definition
    {
        public ShipType Type;
        public string DisplayName, FullName, Role;
        public ShipClass Class = ShipClass.Capital;
        public ShipHeightTier Height = ShipHeightTier.Low;
        public float Hull, Shields, Speed, Turn, Damage, Range = 1125f, HardPointBudget = 1.5f, Bank = BANK_ANGLE;
        public int RegenTier = 3;
        public bool IgnoresMapObstacles, Hero;
        public int Price, BuildTime, Capacity, Level, MaxCount;
        public ShipAbilityId[] Abilities;
        public HangarBay[] Bays = { };
        public ShipType AudioDonor;
        public FleetJob Job;
        public FleetJobGrade Grade;
        public Guns[] Guns;
        public (string Name, HardPointType Type, string Socket, Push Push)[] Systems;
        public string Hangar;
        public float LightIntensity = 1.6f, SailIntensity = 0.5f;
    }

    // Balance values are provisional; sizes, guns and hardpoint places come from the mod (Mounts/<Ship>.json).
    // Arcs are the project's own: side batteries reach across the bow (105 degrees around the beam).
    private static readonly Dictionary<string, Definition> SHIPS = new Dictionary<string, Definition>
    {
        ["TaggeBattlecruiser"] = new Definition
        {
            Type = KnownShips.TAGGE_BATTLECRUISER, DisplayName = "Tagge", FullName = "Tagge Battlecruiser",
            LightIntensity = 2.15f, Role = "Battlecruiser / Heavy broadside", Class = ShipClass.BattleCruiser,
            // 183 units wide: above 12 degrees its wingtips reach the Low tier's hulls (DH-Omni, Bloodstar, Keldabe).
            Height = ShipHeightTier.Lowest, Bank = 12f,
            Hull = 100000f, Shields = 100000f, Speed = 22f, Turn = 6f, Damage = 1.8f, Range = 1275f, RegenTier = 4,
            IgnoresMapObstacles = true, Price = 18000, BuildTime = 81, Capacity = 20, Level = 5, MaxCount = 3,
            Abilities = new[] { EmpireAtWar.Editor.EditorAbilityCatalog.Ability("BoostWeaponPower"), EmpireAtWar.Editor.EditorAbilityCatalog.Ability("TractorBeam") },
            Bays = new[] { new HangarBay(KnownSquadrons.ASSAULT_FIGHTER, 6, 1), new HangarBay(KnownSquadrons.STAR_VIPER, 5, 1),
                new HangarBay(KnownSquadrons.SKIPRAY_BLASTBOAT, 5, 1) },
            AudioDonor = KnownShips.AGGRESSOR, Job = FleetJob.Anchor, Grade = FleetJobGrade.Quality,
            Guns = new[]
            {
                new Guns("QuadTurbolaser", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyQuadTurbolaser"), Yaw.Side, Push.None, 105f, true,
                    "Main_01.FP_01", "Main_02.FP_01", "Main_03.FP_01", "Main_04.FP_01", "Main_05.FP_01",
                    "Main_08.FP_01", "Main_09.FP_01", "Main_10.FP_01", "Main_11.FP_01", "Main_12.FP_01"),
                new Guns("HeavyTurbolaser", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualHeavyTurboLaser"), Yaw.Fore, Push.None, 150f, true,
                    "Center_01.MUZZLEA_00", "Center_02.MUZZLEA_00", "Center_03.MUZZLEA_00"),
                new Guns("HeavyTurbolaser", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualHeavyTurboLaser"), Yaw.Side, Push.None, 105f, true,
                    "Main_06.MUZZLEA_00", "Main_07.MUZZLEA_00"),
                new Guns("MediumTurbolaser", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumQuadTurbolaser"), Yaw.Side, Push.Side, 105f, true,
                    "MuzzleA_00", "MuzzleA_01", "MuzzleA_02", "MuzzleA_03", "MuzzleA_04", "MuzzleA_05", "MuzzleB_08", "MuzzleB_09"),
                new Guns("FlakLaser", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualLaser"), Yaw.Aft, Push.None, 150f, false, "Aft_01.MuzzleA_00", "Aft_02.MuzzleA_00"),
                new Guns("PointDefense", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), Yaw.Fore, Push.Side, 180f, false,
                    "MuzzleB_00", "MuzzleB_01", "MuzzleB_02", "MuzzleB_03", "MuzzleB_04", "MuzzleB_05", "MuzzleB_06", "MuzzleB_07"),
            },
            Systems = new[]
            {
                ("ShieldGenerator_Port", HardPointType.ShieldGenerator, "HP_S_BONE_01", Push.Up),
                ("ShieldGenerator_Starboard", HardPointType.ShieldGenerator, "HP_S_BONE_02", Push.Up),
                ("Engine_Center", HardPointType.Engines, "HP_E_BONE", Push.Aft),
                ("Engine_Port", HardPointType.Engines, "HP_E_BONE_02", Push.Aft),
                ("Engine_Starboard", HardPointType.Engines, "HP_E_BONE_03", Push.Aft),
                ("TractorBeam", HardPointType.TractorBeam, "HP_TRACTOR_00", Push.Down),
            },
            Hangar = "Spawn_00",
        },
        ["Dorbulla"] = new Definition
        {
            Type = KnownShips.DORBULLA, DisplayName = "Dor'bulla", FullName = "Dor'bulla-class Capital Ship",
            LightIntensity = 3.4f, Role = "Capital / Shielded carrier", Hull = 32000f, Shields = 24000f, Speed = 28f, Turn = 12f, Damage = 1f,
            Price = 5500, BuildTime = 45, Capacity = 8, Level = 3, MaxCount = 10,
            Abilities = new[] { EmpireAtWar.Editor.EditorAbilityCatalog.Ability("BoostShieldPower") },
            Bays = new[] { new HangarBay(KnownSquadrons.ASSAULT_FIGHTER, 4, 1), new HangarBay(KnownSquadrons.STAR_VIPER, 3, 1),
                new HangarBay(KnownSquadrons.SKIPRAY_BLASTBOAT, 3, 1) },
            AudioDonor = KnownShips.AGGRESSOR, Job = FleetJob.CapitalCarrier, Grade = FleetJobGrade.Standard,
            Guns = new[]
            {
                new Guns("HeavyTurbolaser", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualHeavyTurboLaser"), Yaw.Fore, Push.None, 90f, true,
                    "HP_01_FP_01+HP_01_FP_02", "HP_02_FP_01+HP_02_FP_02", "HP_03_FP_01+HP_03_FP_02"),
                new Guns("MediumTurbolaser", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumQuadTurbolaser"), Yaw.Side, Push.Side, 105f, true,
                    "IC_01_FP_01", "IC_02_FP_01", "IC_03_FP_01", "IC_04_FP_01", "TL_01_FP_02", "TL_02_FP_02", "IC_03_FP_02", "IC_04_FP_02"),
                new Guns("LightTurbolaser", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("LightQuadTurbolaser"), Yaw.Side, Push.Side, 105f, true,
                    "IC_01_FP_02", "IC_02_FP_02", "TL_01_FP_01", "TL_02_FP_01", "IC_07_FP_01", "IC_08_FP_01",
                    "TL_03_FP_01+TL_03_FP_02", "TL_04_FP_01+TL_04_FP_02", "IC_05_FP_01+IC_05_FP_02", "IC_06_FP_01+IC_06_FP_02"),
                new Guns("LaserCannon", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualLaser"), Yaw.Side, Push.None, 120f, false,
                    "QTL_01.FP_01", "QTL_02.FP_01", "QTL_03.FP_01", "QTL_04.FP_01"),
                new Guns("KeelLauncher", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualMissileLauncher"), Yaw.Fore, Push.None, 90f, true, "MSL_01_FP_01+MSL_01_FP_02"),
                new Guns("DeckLauncher", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualMissileLauncher"), Yaw.Fore, Push.None, 90f, true, "MSL_02_FP_01+MSL_02_FP_02"),
                // No source hardpoint: the faction's capitals carry point defense.
                Guns.PointDefense("deck:-6,50", "deck:6,50", "deck:-9,-55", "deck:9,-55", "keel:0,25", "keel:0,-50"),
            },
            Systems = new[]
            {
                ("ShieldGenerator_Port", HardPointType.ShieldGenerator, "HP_SG_02", Push.Up),
                ("ShieldGenerator_Starboard", HardPointType.ShieldGenerator, "HP_SG_01", Push.Up),
                ("Engine_Port", HardPointType.Engines, "HP_E_L", Push.Aft),
                ("Engine_Starboard", HardPointType.Engines, "HP_E_R", Push.Aft),
            },
            Hangar = "HP_Hangar",
        },
        ["Qunaalac"] = new Definition
        {
            Type = KnownShips.QUNAALAC, DisplayName = "Qunaalac", FullName = "Qunaalac-class Destroyer",
            LightIntensity = 2.4f, SailIntensity = 1f, Role = "Capital / Fast attack", Hull = 25000f, Shields = 22000f, Speed = 38f, Turn = 18f, Damage = 1.7f,
            Price = 6000, BuildTime = 50, Capacity = 8, Level = 4, MaxCount = 10,
            Abilities = new[] { EmpireAtWar.Editor.EditorAbilityCatalog.Ability("Pursuit") },
            AudioDonor = KnownShips.KELDABE, Job = FleetJob.Line, Grade = FleetJobGrade.Quality,
            Guns = new[]
            {
                new Guns("HeavyTurbolaser", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualHeavyTurboLaser"), Yaw.Side, Push.None, 105f, true,
                    "DTL_01.FP_01", "DTL_02.FP_01", "DTL_03.FP_01", "DTL_04.FP_01", "DTL_05.FP_01", "DTL_06.FP_01", "DTL_07.FP_01", "DTL_08.FP_01"),
                new Guns("MediumTurbolaser", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumQuadTurbolaser"), Yaw.Fore, Push.None, 90f, true,
                    "TT_01_FP_01+TT_01_FP_02", "TT_02_FP_01+TT_02_FP_02", "TT_03_FP_01+TT_03_FP_02"),
                new Guns("LaserCannon", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualLaser"), Yaw.Fore, Push.None, 150f, false, "QTL_01.FP_01"),
                new Guns("LaserCannon", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualLaser"), Yaw.Aft, Push.None, 150f, false, "QTL_02.FP_01"),
                new Guns("LaserCannon", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualLaser"), Yaw.Side, Push.None, 120f, false, "QTL_03.FP_01", "QTL_04.FP_01"),
                // No source hardpoint: the faction's capitals carry point defense.
                Guns.PointDefense("deck:0,40", "deck:-5,-24", "deck:5,-24", "keel:0,35", "keel:0,10", "keel:0,-28"),
            },
            Systems = new[]
            {
                ("ShieldGenerator_Port", HardPointType.ShieldGenerator, "SG_01", Push.Up),
                ("ShieldGenerator_Starboard", HardPointType.ShieldGenerator, "SG_02", Push.Up),
                ("Engine", HardPointType.Engines, "HP_Engine", Push.Aft),
            },
        },
        // Bar-Kooda's flagship: the mod builds one and gives it a fleet-wide command bonus.
        ["Bloodstar"] = new Definition
        {
            Type = KnownShips.BLOODSTAR, DisplayName = "Bloodstar", FullName = "Bloodstar (Bar-Kooda)",
            Role = "Hero capital ship / Command carrier", Hero = true,
            Hull = 55000f, Shields = 35000f, Speed = 26f, Turn = 10f, Damage = 1.5f,
            Price = 12000, BuildTime = 63, Capacity = 10, Level = 4, MaxCount = 1,
            Abilities = new[] { EmpireAtWar.Editor.EditorAbilityCatalog.Ability("ConcentrateFire"), EmpireAtWar.Editor.EditorAbilityCatalog.Ability("BoostShieldPower") },
            Bays = new[] { new HangarBay(KnownSquadrons.ASSAULT_FIGHTER, 5, 1), new HangarBay(KnownSquadrons.STAR_VIPER, 4, 1),
                new HangarBay(KnownSquadrons.SKIPRAY_BLASTBOAT, 5, 1) },
            AudioDonor = KnownShips.AGGRESSOR, Job = FleetJob.Anchor, Grade = FleetJobGrade.Quality,
            LightIntensity = 1.6f,
            Guns = new[]
            {
                new Guns("SiegeTurbolaser", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualHeavyTurboLaserDby827"), Yaw.Fore, Push.None, 120f, true,
                    "T_01.FP_01", "T_02.FP_01", "T_03.FP_01", "T_04.FP_01"),
                new Guns("QuadTurbolaser", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyQuadTurbolaser"), Yaw.Side, Push.Side, 105f, true,
                    "MuzzleA_07", "MuzzleA_08", "MuzzleA_09", "MuzzleA_10", "MuzzleA_11", "MuzzleA_12"),
                new Guns("HeavyTurbolaser", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualHeavyTurboLaser"), Yaw.Side, Push.Side, 105f, true,
                    "MuzzleA_01", "MuzzleA_02", "MuzzleA_03", "MuzzleA_04", "MuzzleA_05", "MuzzleA_06"),
                new Guns("MediumTurbolaser", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumQuadTurbolaser"), Yaw.Side, Push.Side, 105f, true,
                    "MuzzleB_01", "MuzzleB_02", "MuzzleB_03", "MuzzleB_04", "MuzzleB_05", "MuzzleB_06", "MuzzleB_07", "MuzzleB_08"),
                // The mod arms the first four of its eight point-defense mounts.
                Guns.PointDefense("MuzzleC_01", "MuzzleC_02", "MuzzleC_03", "MuzzleC_04", "MuzzleC_05", "MuzzleC_06", "MuzzleC_07", "MuzzleC_08"),
            },
            Systems = new[]
            {
                ("ShieldGenerator", HardPointType.ShieldGenerator, "HP_S_Bone", Push.Up),
                ("Engine", HardPointType.Engines, "HP_E_Bone", Push.Aft),
            },
            Hangar = "HP_Spawn_00",
        },
        ["MandalorianKeldabe"] = new Definition
        {
            LightIntensity = 1.33f,
            Type = KnownShips.MANDALORIAN_KELDABE, Hull = 56000f, Shields = 32000f, Speed = 28f, Turn = 15f, Damage = 2f,
            HardPointBudget = 1f, Abilities = new[] { EmpireAtWar.Editor.EditorAbilityCatalog.Ability("BoostWeaponPower") }, AudioDonor = KnownShips.KELDABE,
            Guns = new[]
            {
                new Guns("HeavyTurbolaser", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualHeavyTurboLaser"), Yaw.Side, Push.None, 105f, true,
                    "TLT_01.FP_01", "TLT_02.FP_01", "TLT_03.FP_01", "TLT_04.FP_01", "TLT_05.FP_01", "TLT_06.FP_01"),
                new Guns("IonCannon", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualIonCannon"), Yaw.Side, Push.None, 105f, true,
                    "ICT_01.FP_01", "ICT_02.FP_01", "ICT_03.FP_01", "ICT_04.FP_01"),
                new Guns("MassDriver", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyQuadMassDriver"), Yaw.Side, Push.Side, 105f, true, "Blast_01", "Blast_02"),
                new Guns("QuadTurbolaser", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumQuadTurbolaser"), Yaw.Fore, Push.None, 90f, true, "MD_03+MD_02", "MD_04+MD_01"),
                new Guns("BowIonCannon", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumIonCannon"), Yaw.Fore, Push.None, 90f, true, "MD_05+MD_06"),
                new Guns("LightTurbolaser", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("LightQuadTurbolaser"), Yaw.Side, Push.Side, 105f, true,
                    "TL_03_FP_01+TL_03_FP_02", "TL_04_FP_01+TL_04_FP_02", "TL_05_FP_01+TL_05_FP_02", "TL_06_FP_01+TL_06_FP_02"),
                new Guns("LaserCannon", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyLaser"), Yaw.Side, Push.Side, 120f, false,
                    "TL_01_FP_01+TL_01_FP_02", "TL_02_FP_01+TL_02_FP_02"),
                // No source hardpoint: the faction's capitals carry point defense.
                Guns.PointDefense("deck:0,40", "deck:-14,-45", "deck:14,-45", "keel:0,45", "keel:-14,-45", "keel:14,-45"),
            },
            Systems = new[]
            {
                ("ShieldGenerator", HardPointType.ShieldGenerator, "Shield_Gen", Push.Up),
                ("Engine_Port", HardPointType.Engines, "HP_E_BONE_01", Push.Aft),
                ("Engine_Starboard", HardPointType.Engines, "HP_E_BONE_00", Push.Aft),
            },
        },
    };

    // ---------- The ship being built ----------

    private static string _name, _faction;
    private static Definition _ship;
    private static JObject _spec, _mounts;

    private static string Model => $"Assets/Art/Models/{_faction}Ships/{_name}/{_name}.fbx";
    private static string Textures => $"Assets/Art/Textures/Models/{_faction}Ships/{_name}";
    private static string Materials => $"Assets/Art/Materials/Models/{_faction}Ships/{_name}";
    private static string Visual => $"Assets/Prefabs/Models/Ships/{_faction}/Models/{_name}.prefab";
    private static string View => $"Assets/Prefabs/Models/Ships/{_faction}/View/{_name}ShipView.prefab";
    private static string Data => $"Assets/Settings/Data/Ship/{_faction}/{_name}ShipData.asset";
    private static string WreckData => $"Assets/Settings/Data/Models/Wrecks/{_faction}/{_name}WreckData.asset";
    private static string Preview => $"Assets/Prefabs/Ui/Reinforcement/{_name}ReinforcementView.prefab";
    private static string Icon => $"Assets/Art/Textures/Ui/Icons/ShipIcon/{_faction}/{_name}Icon.png";
    private static IEnumerable<string> HullParts => ((JObject)_spec["parts"]).Properties().Select(p => p.Name);
    private static IEnumerable<string> LightParts => ((JObject)_spec["lights"]).Properties().Select(p => p.Name);

    private static void Select(string ship)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        _name = ship;
        _ship = SHIPS[ship];
        _spec = (JObject)JObject.Parse(File.ReadAllText(FOLDER + "Specs.json"))[ship];
        _mounts = JObject.Parse(File.ReadAllText($"{FOLDER}Mounts/{ship}.json"));
        _faction = (string)_spec["faction"];
    }

    public static string Build(string ship)
    {
        Select(ship);
        AssetDatabase.Refresh();
        foreach (string path in new[] { Visual, View, Data, WreckData, Icon, Materials + "/x" })
            EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
        ConfigureArt(ship);
        Vector3 size = BuildVisual();
        string view = BuildView();
        BuildData();
        if (_ship.Class == ShipClass.BattleCruiser) view += " | " + BakePickHull();
        BuildPreview();
        RenderIcon();
        AssetDatabase.SaveAssets();
        return $"size={size} | {view}";
    }

    // ---------- Art ----------

    /// <summary>Import settings and materials; run alone after changing only textures or material values.</summary>
    public static string ConfigureArt(string ship)
    {
        Select(ship);
        foreach (string path in Directory.GetFiles(Textures, "*.png").Select(p => p.Replace('\\', '/')))
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            bool normal = path.EndsWith("_Normal.png", StringComparison.Ordinal);
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.flipGreenChannel = normal; // ALAMO normals
            importer.sRGBTexture = !normal && !path.EndsWith("_TeamMask.png", StringComparison.Ordinal) &&
                                   !path.EndsWith("_AO.png", StringComparison.Ordinal);
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled = true;
            if (path.EndsWith("_EngineGlow.png", StringComparison.Ordinal)) importer.wrapMode = TextureWrapMode.Clamp;
            var desktop = importer.GetPlatformTextureSettings("Standalone");
            desktop.overridden = true;
            desktop.format = TextureImporterFormat.BC7;
            importer.SetPlatformTextureSettings(desktop);
            importer.SaveAndReimport();
        }

        var materials = new List<Material>();
        foreach (string part in HullParts)
        {
            Material hull = GetMaterial($"{_name}_{part}", SHIP_LIT);
            hull.SetTexture("_BaseMap", Texture(part + "_Albedo"));
            hull.SetTexture("_BumpMap", Texture(part + "_Normal"));
            JToken tint = _spec["tints"][part];
            hull.SetColor("_BaseColor", tint == null ? Color.white : Tint(tint, 1f));
            bool painted = File.Exists($"{Textures}/{_name}_{part}_TeamMask.png");
            if (painted) hull.SetTexture("_TeamMaskMap", Texture(part + "_TeamMask"));
            hull.SetFloat("_TeamMaskStrength", painted ? 1f : 0f);
            hull.SetFloat("_TeamLiveryStrength", 0f);
            hull.SetFloat("_Smoothness", 0.25f);
            hull.SetFloat("_Metallic", 0.1f);
            EditorUtility.SetDirty(hull);
            materials.Add(hull);
        }
        foreach (string part in LightParts)
        {
            bool sails = part == "Sails";
            Material lights = GetMaterial($"{_name}_{part}", UnitLightsSetup.OVERLAY_SHADER_NAME);
            lights.SetTexture("_BaseMap", Texture(part));
            lights.SetFloat("_UseTextureAlpha", 0f);
            // Energy sails are single sheets seen from both sides, tinted as in the mod.
            lights.SetFloat("_Cull", sails ? (float)CullMode.Off : (float)CullMode.Back);
            lights.SetColor("_BaseColor", sails ? Tint(_spec["sailColor"], _ship.SailIntensity) : Tint(null, _ship.LightIntensity));
            EditorUtility.SetDirty(lights);
            materials.Add(lights);
        }
        Material glow = GetMaterial($"{_name}_EngineGlow", AssetDatabase.LoadAssetAtPath<Shader>(ShipEngineGlowSetup.SHADER_PATH).name);
        glow.SetTexture("_BaseMap", Texture("EngineGlow"));
        glow.SetColor("_BaseColor", Tint(null, GLOW_INTENSITY));
        EditorUtility.SetDirty(glow);
        materials.Add(glow);
        AssetDatabase.SaveAssets();

        var model = (ModelImporter)AssetImporter.GetAtPath(Model);
        model.globalScale = 1f;
        model.importAnimation = false;
        model.importCameras = model.importLights = false;
        model.isReadable = true;
        model.weldVertices = false;
        model.meshCompression = ModelImporterMeshCompression.Off;
        model.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        foreach (Material material in materials)
            model.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), material.name), material);
        model.SaveAndReimport();
        return _name + " materials saved";
    }

    private static Color Tint(JToken rgb, float intensity) => rgb == null
        ? new Color(intensity, intensity, intensity, 1f)
        : new Color((float)rgb[0] * intensity, (float)rgb[1] * intensity, (float)rgb[2] * intensity, 1f);

    private static Material GetMaterial(string name, string shader)
    {
        string path = $"{Materials}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        material = new Material(Shader.Find(shader));
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static Texture2D Texture(string stem)
    {
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Textures}/{_name}_{stem}.png");
        if (texture == null) throw new InvalidOperationException("Missing staged texture " + stem);
        return texture;
    }

    private static Vector3 BuildVisual()
    {
        var root = new GameObject(_name);
        try
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Model), root.transform);
            MeshRenderer[] hull = HullRenderers(model);
            if (hull.Length != HullParts.Count()) throw new InvalidOperationException($"{hull.Length} hull meshes");
            foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                int triangles = renderer.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3;
                if (triangles != (int)_mounts["triangles"][renderer.name])
                    throw new InvalidOperationException($"{renderer.name}: {triangles} triangles");
                if (hull.Contains(renderer)) continue;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            // The converter bakes final size and centers the hull along its length, and its core parts in width and
            // height: the import must not move or scale anything.
            string[] core = _spec["core"].Select(part => $"{_name}_{part}").ToArray();
            Vector3 center = BoundsOf(Points(root.transform, hull.Where(r => core.Contains(r.name)).ToArray())).center;
            Bounds bounds = BoundsOf(Points(root.transform, hull));
            if (Mathf.Abs(bounds.size.z - (float)_spec["length"]) > 0.01f || Mathf.Abs(bounds.center.z) > 0.01f ||
                Mathf.Abs(center.x) > 0.01f || Mathf.Abs(center.y) > 0.01f)
                throw new InvalidOperationException($"Hull bounds {bounds}, core center {center}, expected length {_spec["length"]}");

            float radius = bounds.extents.magnitude;
            float reference = HullRadius(AssetDatabase.LoadAssetAtPath<GameObject>(MARK_REFERENCE_VIEW));
            float mark = MARK_REFERENCE_SCALE * radius / reference;
            float opacity = hull[0].sharedMaterial.GetFloat(UnitLightsHullPairing.OPACITY_SCALE_PROPERTY);
            foreach (Material material in hull.Select(r => r.sharedMaterial))
            {
                material.SetFloat(UnitLightsHullPairing.MARK_SCALE_PROPERTY, mark);
                EditorUtility.SetDirty(material);
            }
            foreach (string part in LightParts)
            {
                Material lights = AssetDatabase.LoadAssetAtPath<Material>($"{Materials}/{_name}_{part}.mat");
                lights.SetFloat(UnitLightsHullPairing.MARK_SCALE_PROPERTY, mark);
                lights.SetFloat(UnitLightsHullPairing.OPACITY_SCALE_PROPERTY, opacity);
                lights.SetFloat("_SurfaceOffset", radius * LIGHT_OFFSET_SHARE);
                EditorUtility.SetDirty(lights);
            }
            PrefabUtility.SaveAsPrefabAsset(root, Visual);
            AssetDatabase.SaveAssets();
            return bounds.size;
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static float HullRadius(GameObject view)
    {
        Object[] listed = Refs(Component(view, "UnitRenderStateComponent"), "meshRenderers");
        Bounds bounds = listed.Cast<MeshRenderer>().Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
        return bounds.extents.magnitude;
    }

    // ---------- Gameplay view ----------

    private static string BuildView()
    {
        CopyAsset(DONOR_VIEW, View);
        GameObject root = PrefabUtility.LoadPrefabContents(View);
        string summary;
        try
        {
            root.name = _name + "ShipView";
            root.transform.localScale = Vector3.one;
            var move = Config(root, "ShipMoveComponent");
            var body = (Transform)move.FindProperty("bodyTransform").objectReferenceValue;
            body.localPosition = Vector3.zero;
            body.localRotation = Quaternion.identity;
            body.localScale = Vector3.one;
            Object.DestroyImmediate(body.Find(DONOR_VISUAL_CHILD).gameObject);

            // The donor's alert lamps go; SetPowerAbility places the ship's own.
            var bindings = Config(root, "EntityBindings");
            bindings.FindProperty("<WeaponPowerBeacons>k__BackingField").objectReferenceValue = null;
            if (_ship.Hangar == null) bindings.FindProperty("<Hangar>k__BackingField").objectReferenceValue = null;
            Save(bindings);
            Object.DestroyImmediate(Component(root, "WeaponPowerBeaconComponent").gameObject);

            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Visual), body);
            MeshRenderer[] hull = HullRenderers(visual);
            MeshRenderer[] visible = visual.GetComponentsInChildren<MeshRenderer>(true);
            Vector3[] points = Points(root.transform, hull);
            Vector3[] triangles = Triangles(root.transform, hull);
            Bounds bounds = BoundsOf(points);

            HardPoint[] donorPoints = root.GetComponentsInChildren<HardPoint>(true);
            WeaponHardPoint weaponTemplate = donorPoints.OfType<WeaponHardPoint>().First(p => !PrefabUtility.IsPartOfPrefabInstance(p));
            HardPoint Template(HardPointType type) => donorPoints.First(p => !(p is WeaponHardPoint) && p.HardPointType == type);
            Transform weaponRoot = Component(root, "WeaponComponent").transform;
            var all = new List<HardPoint>();
            foreach (Guns guns in _ship.Guns)
            {
                foreach (string socket in guns.Sockets)
                {
                    Vector3 position = Place(socket, guns.Push, triangles, out string place);
                    if (guns.Yaw == Yaw.Side) place = position.x < 0f ? "Port" : "Starboard";
                    else if (guns.Yaw == Yaw.Aft) place = "Aft";
                    float yaw = guns.Yaw == Yaw.Side ? Mathf.Sign(position.x) * 90f : guns.Yaw == Yaw.Aft ? 180f : 0f;
                    string prefix = $"{guns.Name}_{place}";
                    int number = all.Count(p => p.name.StartsWith(prefix, StringComparison.Ordinal)) + 1;
                    all.Add(AddWeapon(weaponTemplate, weaponRoot, $"{prefix}{number}", guns.Type, all.Count, position, points,
                        yaw, guns.HalfArc, guns.MainBattery));
                }
            }

            foreach (var system in _ship.Systems)
            {
                HardPoint point = Object.Instantiate(Template(
                    system.Type == HardPointType.Engines ? HardPointType.Engines : HardPointType.ShieldGenerator), body);
                Configure(point, system.Name, all.Count, system.Type, Place(system.Socket, system.Push, triangles, out _), points);
                all.Add(point);
            }
            var hangarConfig = Config(root, "HangarComponent");
            var launchPoint = (Transform)hangarConfig.FindProperty("launchPoint").objectReferenceValue;
            if (_ship.Hangar == null)
            {
                Object.DestroyImmediate(launchPoint.gameObject);
                Object.DestroyImmediate(Component(root, "HangarComponent").gameObject);
            }
            else
            {
                HardPoint hangar = Object.Instantiate(Template(HardPointType.Hangar), body);
                Vector3 hangarPosition = Place(_ship.Hangar, Push.Down, triangles, out _); // both bays open in the keel
                Configure(hangar, "HangarBay", all.Count, HardPointType.Hangar, hangarPosition, points);
                all.Add(hangar);
                hangarConfig.FindProperty("hangarHardPoint").objectReferenceValue = hangar;
                launchPoint.position = hangarPosition + Vector3.down * HANGAR_LAUNCH_DISTANCE;
                Save(hangarConfig);
            }
            foreach (HardPoint old in donorPoints)
            {
                if (old == null) continue; // went with the hangar component
                Transform parent = old.transform.parent;
                Object.DestroyImmediate(old.gameObject);
                if (parent.name.EndsWith("_Arc", StringComparison.Ordinal)) Object.DestroyImmediate(parent.gameObject);
            }

            MonoBehaviour health = Component(root, "HealthComponent");
            SetReferences(health, "<ShipUnits>k__BackingField", all.ToArray());
            SetReferences(Component(root, "WeaponComponent"), "hardPoints", all.OfType<WeaponHardPoint>().ToArray());
            MonoBehaviour entity = Component(root, "EntityBindings");
            Object[] kept = Refs(entity, "<Injectables>k__BackingField").Where(o => o != null && !(o is HardPoint)).ToArray();
            SetReferences(entity, "<Injectables>k__BackingField", all.Cast<Object>().Concat(kept).ToArray());
            SetReferences(Component(root, "Ship"), "explosionHullRenderers", hull);
            var shield = (Shield)new SerializedObject(health).FindProperty("shieldView").objectReferenceValue;
            ShieldHullBaker.Bake(root.transform, shield);
            SetReferences(Component(root, "UnitRenderStateComponent"), "meshRenderers", visible.Append(shield.GetComponent<MeshRenderer>()).ToArray());
            var problems = new StringBuilder();
            UnitLightsSetup.AssignLightRenderers(root, problems);
            if (problems.Length > 0) throw new InvalidOperationException(problems.ToString());
            SetReferences(Component(root, "FogVisibilityComponent"), "renderers",
                root.GetComponentsInChildren<Renderer>(true).Where(r => !(r is SpriteRenderer) && !(r is TrailRenderer)).ToArray());

            var collider = root.GetComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;
            float bottom = new[] { -BANK_ANGLE, 0f, BANK_ANGLE }.Min(angle => points.Min(p => (Quaternion.Euler(0f, 0f, angle) * p).y));

            // Selection ring: the visible part spans the hull length × 1.15.
            var selection = Config(root, "SelectionComponent");
            float ring = Mathf.Max(bounds.size.x, bounds.size.z) * RING_MARGIN / RING_VISIBLE_FRACTION;
            selection.FindProperty("ringSize").vector2Value = Vector2.one * ring;
            ((Transform)selection.FindProperty("selectionRoot").objectReferenceValue).localPosition = new Vector3(0f, bottom - 2f, 0f);
            var selected = (SpriteRenderer)selection.FindProperty("selectedRenderer").objectReferenceValue;
            Vector3 sprite = selected.sprite.bounds.size;
            selected.transform.localScale = new Vector3(ring / sprite.x, ring / sprite.y, 1f);
            Save(selection);
            summary = string.Join("; ", all.Select(p => $"{p.Id} {p.name} {root.transform.InverseTransformPoint(p.transform.position):F1}"));
            PrefabUtility.SaveAsPrefabAsset(root, View);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        ShipEnginePlumeSetup.Apply(View, _mounts["plumes"].Select(plume => Vector(plume["center"])).ToArray(),
            _mounts["plumes"].Select(plume => (float)plume["width"]).ToArray());
        return summary + " |" + ShipEngineGlowSetup.Apply(View);
    }

    /// <summary>A source socket, pair or deck/keel point in ship space, moved out of the hull when it sits inside it.</summary>
    private static Vector3 Place(string socket, Push push, Vector3[] triangles, out string place)
    {
        place = "Bow";
        int colon = socket.IndexOf(':');
        if (colon >= 0)
        {
            bool deck = socket.StartsWith("deck", StringComparison.Ordinal);
            place = deck ? "Deck" : "Keel";
            float[] xz = socket.Substring(colon + 1).Split(',')
                .Select(value => float.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            // From far below or above, so the last exit is the outer skin.
            var from = new Vector3(xz[0], deck ? -500f : 500f, xz[1]);
            Vector3 skin = Surface(from, deck ? Vector3.up : Vector3.down, triangles);
            if (skin == from) throw new InvalidOperationException($"{_name}: no hull at {socket}");
            return skin;
        }
        Vector3 position = socket.Split('+').Select(Socket).Aggregate((a, b) => a + b) / socket.Split('+').Length;
        switch (push)
        {
            case Push.None: return position;
            case Push.Side: return Surface(position, position.x < 0f ? Vector3.left : Vector3.right, triangles);
            case Push.Up: return Surface(position, Vector3.up, triangles);
            case Push.Down: return Surface(position, Vector3.down, triangles);
            case Push.Fore: return Surface(position, Vector3.forward, triangles);
            default: return Surface(position, Vector3.back, triangles);
        }
    }

    private static WeaponHardPoint AddWeapon(WeaponHardPoint template, Transform weaponRoot, string name, WeaponType type, int id,
        Vector3 position, Vector3[] hull, float pivotYaw, float halfArc, bool mainBattery)
    {
        var pivot = new GameObject(name + "_Arc").transform;
        pivot.SetParent(weaponRoot, false);
        pivot.localRotation = Quaternion.Euler(0f, pivotYaw, 0f);
        WeaponHardPoint point = Object.Instantiate(template, pivot);
        Configure(point, name, id, HardPointType.Weapon, position, hull);
        var config = new SerializedObject(point);
        config.FindProperty("<WeaponType>k__BackingField").intValue = (int)type;
        config.FindProperty("yAxisRange.<Min>k__BackingField").floatValue = -halfArc;
        config.FindProperty("yAxisRange.<Max>k__BackingField").floatValue = halfArc;
        config.FindProperty("mainBattery").boolValue = mainBattery;
        Save(config);
        return point;
    }

    private static void Configure(HardPoint point, string name, int id, HardPointType type, Vector3 position, Vector3[] hull)
    {
        point.name = name;
        point.transform.localScale = Vector3.one;
        point.transform.localRotation = Quaternion.identity;
        point.transform.position = position; // the contents root sits at the origin with unit scale
        var config = new SerializedObject(point);
        config.FindProperty("<Id>k__BackingField").intValue = id;
        config.FindProperty("<HardPointType>k__BackingField").intValue = (int)type;
        config.FindProperty("healthOverride").floatValue = 0f;
        config.FindProperty("healthWeight").floatValue = 1f;
        config.FindProperty("unlockLevel").intValue = 1;
        config.FindProperty("destroyedVfxScale").floatValue = 1f;
        var anchor = (Transform)config.FindProperty("destroyedVfxAnchor").objectReferenceValue;
        anchor.position = hull.OrderBy(vertex => (vertex - position).sqrMagnitude).First();
        anchor.localScale = Vector3.one;
        Save(config);
    }

    /// <summary>The socket, moved out of the hull along <paramref name="direction"/> when it sits inside it.</summary>
    private static Vector3 Surface(Vector3 socket, Vector3 direction, Vector3[] triangles)
    {
        float exit = 0f;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Vector3 ab = triangles[i + 1] - triangles[i], ac = triangles[i + 2] - triangles[i];
            Vector3 p = Vector3.Cross(direction, ac);
            float determinant = Vector3.Dot(ab, p);
            if (Mathf.Abs(determinant) < 1e-7f) continue;
            Vector3 t = socket - triangles[i];
            float u = Vector3.Dot(t, p) / determinant;
            Vector3 q = Vector3.Cross(t, ab);
            float v = Vector3.Dot(direction, q) / determinant;
            if (u < 0f || v < 0f || u + v > 1f) continue;
            exit = Mathf.Max(exit, Vector3.Dot(ac, q) / determinant);
        }
        return exit > 0f ? socket + direction * (exit + MUZZLE_CLEARANCE) : socket;
    }

    private static Vector3[] Triangles(Transform space, MeshRenderer[] renderers) => renderers.SelectMany(renderer =>
    {
        Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
        Vector3[] vertices = mesh.vertices;
        return mesh.triangles.Select(index => space.InverseTransformPoint(renderer.transform.TransformPoint(vertices[index])));
    }).ToArray();

    // ---------- Data, wreck, preview, icon ----------

    private static void BuildData()
    {
        UnitWreckVfx wreckView = ShipWreckBuilder.Build(View);
        CopyAsset(DONOR_WRECK, WreckData);
        var wreck = Load(WreckData);
        wreck.FindProperty("prefab.m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(wreckView));
        Save(wreck);

        CopyAsset(DONOR_DATA, Data);
        var data = Load(Data);
        Set(data, "Hull", _ship.Hull);
        Set(data, "Shields", _ship.Shields);
        Set(data, "HardPointBudgetMultiplier", _ship.HardPointBudget);
        Set(data, "Speed", _ship.Speed);
        Set(data, "RotationSpeed", _ship.Turn);
        Set(data, "TurnAcceleration", _ship.Turn * 0.5f);
        Set(data, "Range", _ship.Range);
        Set(data, "BodyRotationMaxAngle", _ship.Bank);
        Set(data, "WeaponDamageMultiplier", _ship.Damage);
        data.FindProperty("<ShieldRegenTier>k__BackingField").intValue = _ship.RegenTier;
        data.FindProperty("<IgnoresMapObstacles>k__BackingField").boolValue = _ship.IgnoresMapObstacles;
        data.FindProperty("<ShowBattleMarker>k__BackingField").boolValue = _ship.Hero; // every hero ship shows its icon
        data.FindProperty("<ShipClass>k__BackingField").intValue = (int)_ship.Class;
        data.FindProperty("<HeightTier>k__BackingField").intValue = (int)_ship.Height;
        data.FindProperty("<Wreck>k__BackingField").objectReferenceValue = wreck.targetObject;
        data.FindProperty("shieldRegenTiers").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ScriptableObject>(SHIELD_REGEN_TIERS);
        SetAbilities(data);
        SerializedProperty bays = data.FindProperty("hangarBays");
        bays.arraySize = _ship.Bays.Length;
        for (int i = 0; i < _ship.Bays.Length; i++)
        {
            SerializedProperty bay = bays.GetArrayElementAtIndex(i);
            bay.FindPropertyRelative("squadronType").intValue = (int)_ship.Bays[i].SquadronType;
            bay.FindPropertyRelative("reserve").intValue = _ship.Bays[i].Reserve;
            bay.FindPropertyRelative("maxActive").intValue = _ship.Bays[i].MaxActive;
        }
        data.FindProperty("<HangarMaxActive>k__BackingField").intValue = _ship.Bays.Sum(bay => bay.MaxActive);
        SerializedProperty loadout = data.FindProperty("weaponLoadout");
        var groups = _ship.Guns.GroupBy(guns => guns.Type).ToArray();
        loadout.arraySize = groups.Length;
        for (int i = 0; i < groups.Length; i++)
        {
            loadout.GetArrayElementAtIndex(i).FindPropertyRelative("weaponType").intValue = (int)groups[i].Key;
            loadout.GetArrayElementAtIndex(i).FindPropertyRelative("count").intValue = groups[i].Sum(guns => guns.Sockets.Length);
        }

        // Same measurements as the Bake Hull Heights / Bake Vision Hulls tools, for this ship only.
        GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(View);
        MethodInfo measure = typeof(ShipHullHeightBaker).GetMethod("MeasureHull", BindingFlags.NonPublic | BindingFlags.Static);
        object[] arguments = { view, _ship.Bank, null };
        var banked = (Bounds)measure.Invoke(null, arguments);
        var level = (Bounds)arguments[2];
        Set(data, "HullBottom", banked.min.y);
        Set(data, "HullTop", banked.max.y);
        Set(data, "HullHalfLength", Mathf.Max(-level.min.z, level.max.z));
        Set(data, "HullHalfWidth", Mathf.Max(-level.min.x, level.max.x));
        Vector2[] vision = ShipVisionHullBaker.MeasureHull(view);
        SerializedProperty visionHull = data.FindProperty("visionHull");
        visionHull.arraySize = vision.Length;
        for (int i = 0; i < vision.Length; i++) visionHull.GetArrayElementAtIndex(i).vector2Value = vision[i];
        Set(data, "NavigationRadius", Mathf.Ceil(vision.Max(p => p.magnitude)) + 2f);
        Save(data);
        AssetDatabase.SaveAssets();
    }

    // Battlecruisers are picked by a convex hull (ShipPickHullBaker.NeedsPickHull); bake only this ship.
    private static string BakePickHull()
    {
        MethodInfo bake = typeof(ShipPickHullBaker).GetMethod("Bake", BindingFlags.NonPublic | BindingFlags.Static);
        var mesh = (Mesh)bake.Invoke(null, new object[] { AssetDatabase.LoadAssetAtPath<ShipData>(Data), View });
        return $"pick hull {mesh.vertexCount} points -> {AssetDatabase.GetAssetPath(mesh)}";
    }

    private static void BuildPreview()
    {
        CopyAsset(DONOR_PREVIEW, Preview);
        GameObject root = PrefabUtility.LoadPrefabContents(Preview);
        try
        {
            root.name = _name + "ReinforcementView";
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            root.transform.localScale = Vector3.one;
            foreach (Transform child in root.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Visual), root.transform);
            var hologram = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Vfx/Hologram.mat");
            MeshRenderer[] hull = HullRenderers(visual);
            foreach (MeshRenderer renderer in visual.GetComponentsInChildren<MeshRenderer>(true))
            {
                renderer.enabled = hull.Contains(renderer);
                if (renderer.enabled) renderer.sharedMaterial = hologram;
            }
            MonoBehaviour spawn = Component(root, "UnitSpawnView");
            var config = new SerializedObject(spawn);
            config.FindProperty("hologramMaterial").objectReferenceValue = hologram;
            Save(config);
            SetReferences(spawn, "meshRenderers", hull);
            Bounds bounds = BoundsOf(Points(root.transform, hull));
            var collider = root.GetComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;
            collider.isTrigger = true;
            PrefabUtility.SaveAsPrefabAsset(root, Preview);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    /// <summary>Same camera angle, field of view and light as ShipIconGenerator, in a preview scene.</summary>
    private static void RenderIcon()
    {
        const int SIZE = 512;
        var scene = EditorSceneManager.NewPreviewScene();
        var target = new RenderTexture(SIZE, SIZE, 24, RenderTextureFormat.ARGB32);
        var texture = new Texture2D(SIZE, SIZE, TextureFormat.RGBA32, false);
        try
        {
            var ship = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Visual), scene);
            Bounds bounds = HullRenderers(ship).Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
            Camera camera = AddToScene<Camera>("IconCamera", scene);
            camera.scene = scene;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.fieldOfView = 35f;
            float extent = Mathf.Max(bounds.extents.x, bounds.extents.y, bounds.extents.z);
            camera.nearClipPlane = extent * 0.01f;
            camera.farClipPlane = extent * 20f;
            camera.transform.rotation = Quaternion.Euler(40.76f, 125f, 0f);
            float distance = extent / Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.02f;
            camera.transform.position = bounds.center - camera.transform.forward * distance;
            Light light = AddToScene<Light>("IconLight", scene);
            light.type = LightType.Directional;
            light.intensity = 1.6f;
            light.transform.rotation = Quaternion.Euler(45f, 140f, 0f);
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, SIZE, SIZE), 0, 0);
            File.WriteAllBytes(Icon, texture.EncodeToPNG());
            camera.targetTexture = null;
        }
        finally
        {
            RenderTexture.active = null;
            EditorSceneManager.ClosePreviewScene(scene);
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(texture);
        }
        AssetDatabase.ImportAsset(Icon, ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(Icon);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.sRGBTexture = true;
        importer.SaveAndReimport();
    }

    private static T AddToScene<T>(string name, UnityEngine.SceneManagement.Scene scene) where T : Component
    {
        var gameObject = new GameObject(name);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(gameObject, scene);
        return gameObject.AddComponent<T>();
    }

    // ---------- Registration ----------

    public static string Register(string ship)
    {
        Select(ship);
        int type = (int)_ship.Type;
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(Icon);
        if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(icon, out string iconGuid, out long localId))
            throw new InvalidOperationException("Missing icon sprite " + Icon);
        string iconKey = iconGuid + ":" + localId;

        var audio = Load("Assets/Settings/Data/Models/Audio/ShipSfxData.asset");
        CloneRow(audio.FindProperty("ships.keyValue"), (int)_ship.AudioDonor, type);
        Save(audio);

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        void Address(string path, string group, string address)
        {
            var owner = settings.FindGroup(group);
            settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), owner).address = address;
            EditorUtility.SetDirty(owner);
        }
        string views = _faction == PIRATE ? "View" : _faction + "UnitViews";
        Address(View, views, _name + "ShipView");
        Address(Preview, views, _name + "ReinforcementView");
        Address($"Assets/Prefabs/Models/Wrecks/{_name}WreckView.prefab", views, _name + "WreckView");
        Address(Data, "Data", _name + "ShipData");
        Address(Icon, "SharedIcons", Icon);
        EditorUtility.SetDirty(settings.FindGroup("View")); // ShipWreckBuilder put the wreck there first
        EditorUtility.SetDirty(settings);

        var mapping = Load("Assets/Settings/AssetMappingData.asset");
        foreach (string path in new[] { View, Data })
            Entry(mapping.FindProperty("assetMappings.keyValue"), Path.GetFileNameWithoutExtension(path))
                .FindPropertyRelative("m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(path);
        Save(mapping);

        var ships = Load("Assets/Settings/Data/Ship/Shared/ShipsData.asset");
        Entry(ships.FindProperty("shipsData.keyValue"), type).FindPropertyRelative("m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(Data);
        Save(ships);

        var ui = Load("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset");
        Entry(ui.FindProperty("shipIconWrapper.keyValue"), type).objectReferenceValue = icon;
        Save(ui);

        var tooltip = Load("Assets/Settings/Data/Tooltip/TooltipIconData.asset");
        SerializedProperty icons = tooltip.FindProperty("icons");
        int index = Enumerable.Range(0, icons.arraySize)
            .Where(i => icons.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == iconKey).DefaultIfEmpty(-1).First();
        if (index < 0) index = icons.arraySize++;
        icons.GetArrayElementAtIndex(index).FindPropertyRelative("key").stringValue = iconKey;
        icons.GetArrayElementAtIndex(index).FindPropertyRelative("sprite").objectReferenceValue = icon;
        Save(tooltip);

        var reinforcement = Load("Assets/Settings/Data/Reinforcement/ReinforcementData.asset");
        Entry(reinforcement.FindProperty("spawnShipWrapper.keyValue"), type).FindPropertyRelative("m_AssetGUID").stringValue =
            AssetDatabase.AssetPathToGUID(Preview);
        Save(reinforcement);

        if (_faction == UNDERWORLD) RegisterInFaction(type, icon, iconKey);
        AssetDatabase.SaveAssets();
        string synced = ShipReinforcementPreviewSync.Sync(_ship.Type, AssetDatabase.LoadAssetAtPath<GameObject>(View));
        return $"Registered {_name} {type}; preview sync: {synced}";
    }

    private static void RegisterInFaction(int type, Sprite icon, string iconKey)
    {
        var faction = Load("Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset");
        SerializedProperty unit = Entry(faction.FindProperty("ships.keyValue"), type);
        unit.FindPropertyRelative("displayName").stringValue = _ship.DisplayName;
        unit.FindPropertyRelative("<Name>k__BackingField").stringValue = _ship.FullName;
        unit.FindPropertyRelative("role").stringValue = _ship.Role;
        unit.FindPropertyRelative("description").stringValue = string.Empty; // as every current roster entry
        unit.FindPropertyRelative("iconKey").stringValue = iconKey;
        unit.FindPropertyRelative("<Icon>k__BackingField").objectReferenceValue = icon;
        unit.FindPropertyRelative("isHero").boolValue = _ship.Hero;
        unit.FindPropertyRelative("isUnique").boolValue = false; // as the other hero ships: the limit of 1 is enough
        unit.FindPropertyRelative("<MaxCount>k__BackingField").intValue = _ship.MaxCount;
        unit.FindPropertyRelative("<AvailableLevel>k__BackingField").intValue = _ship.Level;
        unit.FindPropertyRelative("<Price>k__BackingField").intValue = _ship.Price;
        unit.FindPropertyRelative("<BuildTime>k__BackingField").intValue = _ship.BuildTime;
        unit.FindPropertyRelative("<UnitCapacity>k__BackingField").intValue = _ship.Capacity;
        Save(faction);

        // FleetJobsDataTests wants grades in price order within a job.
        var jobs = Load("Assets/Settings/Data/AI/FleetJobs/UnderworldFleetJobs.asset");
        SerializedProperty entries = jobs.FindProperty("entries");
        int job = Enumerable.Range(0, entries.arraySize)
            .Where(i => entries.GetArrayElementAtIndex(i).FindPropertyRelative("ship").intValue == type).DefaultIfEmpty(-1).First();
        if (job < 0) job = entries.arraySize++;
        SerializedProperty fleetJob = entries.GetArrayElementAtIndex(job);
        fleetJob.FindPropertyRelative("job").intValue = (int)_ship.Job;
        fleetJob.FindPropertyRelative("grade").intValue = (int)_ship.Grade;
        fleetJob.FindPropertyRelative("ship").intValue = type;
        fleetJob.FindPropertyRelative("squadron").intValue = 0;
        Save(jobs);
    }

    /// <summary>
    /// The alert lamps Boost Weapon Power needs. Run after <see cref="Build"/>, which rebuilds the view without lamps.
    /// </summary>
    public static string SetPowerAbility(string ship)
    {
        Select(ship);
        if (!_ship.Abilities.Contains(EmpireAtWar.Editor.EditorAbilityCatalog.Ability("BoostWeaponPower"))) return "no lamps needed";
        GameObject root = PrefabUtility.LoadPrefabContents(View);
        try
        {
            // WeaponPowerBeaconSetup parents the lamps to a body with this name, so they bank with the hull.
            ((Transform)Config(root, "ShipMoveComponent").FindProperty("bodyTransform").objectReferenceValue).name = "BankingBody";
            PrefabUtility.SaveAsPrefabAsset(root, View);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        var lamps = (string)typeof(WeaponPowerBeaconSetup).GetMethod("Apply", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { View });
        AssetDatabase.SaveAssets();
        return lamps;
    }

    private static void SetAbilities(SerializedObject data)
    {
        SerializedProperty abilities = data.FindProperty("abilities");
        abilities.arraySize = _ship.Abilities.Length;
        for (int i = 0; i < _ship.Abilities.Length; i++) abilities.GetArrayElementAtIndex(i).intValue = (int)_ship.Abilities[i];
    }

    /// <summary>Role flags from the shared rules. Needs every registered roster entry, so run it for all ships last.</summary>
    public static string SetRoles(string ship)
    {
        Select(ship);
        List<ShipRoleEntry> roster = ShipRoleRoster.Load();
        ShipRoleEntry entry = roster.Single(e => e.IsOwner && e.Ship.name == _name + "ShipData");
        var weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        UnitRole roles = ShipRoleRules.Propose(entry, ShipRoleRoster.ClassMates(roster, entry), weapons);
        var data = Load(Data);
        data.FindProperty("roles").intValue = (int)roles;
        Save(data);
        AssetDatabase.SaveAssets();
        return $"Roles {roles}; {ShipRoleRules.TotalDamage(entry.Ship, weapons):F0} damage/s before the multiplier";
    }

    // ---------- Helpers ----------

    private static Vector3 Vector(JToken row) => new Vector3((float)row[0], (float)row[1], (float)row[2]);

    private static Vector3 Socket(string name) => Vector(((JObject)_mounts["sockets"]).Properties()
        .Single(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).Value);

    private static void Set(SerializedObject data, string name, float value) =>
        data.FindProperty("<" + name + ">k__BackingField").floatValue = value;

    private static MeshRenderer[] HullRenderers(GameObject root) => root.GetComponentsInChildren<MeshRenderer>(true)
        .Where(r => r.enabled && r.sharedMaterials.All(m => m != null && m.shader.name == SHIP_LIT)).ToArray();

    private static Vector3[] Points(Transform space, MeshRenderer[] renderers) => renderers
        .SelectMany(r => r.GetComponent<MeshFilter>().sharedMesh.vertices
            .Select(vertex => space.InverseTransformPoint(r.transform.TransformPoint(vertex)))).ToArray();

    private static Bounds BoundsOf(Vector3[] points)
    {
        var bounds = new Bounds(points[0], Vector3.zero);
        foreach (Vector3 point in points) bounds.Encapsulate(point);
        return bounds;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string[] parts = path.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }

    /// <summary>A rerun overwrites the target in place, so its GUID and every registration stay valid.</summary>
    private static void CopyAsset(string source, string target)
    {
        if (!File.Exists(target))
        {
            if (!AssetDatabase.CopyAsset(source, target)) throw new InvalidOperationException($"CopyAsset failed: {source} -> {target}");
        }
        else if (target.EndsWith(".prefab", StringComparison.Ordinal))
        {
            GameObject donor = PrefabUtility.LoadPrefabContents(source);
            try { PrefabUtility.SaveAsPrefabAsset(donor, target); }
            finally { PrefabUtility.UnloadPrefabContents(donor); }
        }
        else
        {
            var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(target);
            EditorUtility.CopySerialized(AssetDatabase.LoadAssetAtPath<ScriptableObject>(source), asset);
            asset.name = Path.GetFileNameWithoutExtension(target);
            EditorUtility.SetDirty(asset);
        }
    }

    private static MonoBehaviour Component(GameObject root, string typeName) =>
        root.GetComponentsInChildren<MonoBehaviour>(true).Single(c => c != null && c.GetType().Name == typeName);

    private static SerializedObject Config(GameObject root, string typeName) => new SerializedObject(Component(root, typeName));

    private static Object[] Refs(Object target, string field)
    {
        SerializedProperty property = new SerializedObject(target).FindProperty(field);
        return Enumerable.Range(0, property.arraySize).Select(i => property.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
    }

    private static void SetReferences(Object target, string field, Object[] values)
    {
        var config = new SerializedObject(target);
        SerializedProperty refs = config.FindProperty(field);
        refs.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) refs.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        Save(config);
    }

    private static void CloneRow(SerializedProperty array, int source, int target)
    {
        for (int i = 0; i < array.arraySize; i++)
            if (array.GetArrayElementAtIndex(i).FindPropertyRelative("key").intValue == target) return;
        int donor = Enumerable.Range(0, array.arraySize)
            .Single(i => array.GetArrayElementAtIndex(i).FindPropertyRelative("key").intValue == source);
        array.InsertArrayElementAtIndex(donor);
        array.GetArrayElementAtIndex(donor + 1).FindPropertyRelative("key").intValue = target;
    }

    private static SerializedProperty Entry(SerializedProperty array, object key)
    {
        for (int i = 0; i < array.arraySize; i++)
        {
            SerializedProperty row = array.GetArrayElementAtIndex(i);
            SerializedProperty k = row.FindPropertyRelative("key");
            if (key is int n ? k.intValue == n : k.stringValue == (string)key) return row.FindPropertyRelative("value");
        }
        int index = array.arraySize;
        array.arraySize++;
        SerializedProperty entry = array.GetArrayElementAtIndex(index);
        if (key is int number) entry.FindPropertyRelative("key").intValue = number;
        else entry.FindPropertyRelative("key").stringValue = (string)key;
        return entry.FindPropertyRelative("value");
    }

    private static SerializedObject Load(string path) => new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(path));

    private static void Save(SerializedObject data)
    {
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data.targetObject);
        // DictionaryWrapper caches its dictionary; clear it so the next read reflects the serialized rows.
        foreach (var field in data.targetObject.GetType()
                     .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                     .Where(f => f.FieldType.IsGenericType &&
                                 f.FieldType.GetGenericTypeDefinition() == typeof(Utilities.ScriptUtils.EditorSerialization.DictionaryWrapper<,>)))
        {
            var dictionary = field.FieldType.GetField("dictionary", BindingFlags.Instance | BindingFlags.NonPublic);
            object wrapper = field.GetValue(data.targetObject);
            if (dictionary != null && wrapper != null) dictionary.SetValue(wrapper, null);
        }
    }
}
