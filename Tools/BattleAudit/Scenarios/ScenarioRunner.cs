using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Composition;
using EmpireAtWar.Services.Cheats;
using EmpireAtWar.Ui.Menu.Skirmish;
using Newtonsoft.Json;
using UnityEngine;
using VContainer;
using Object = UnityEngine.Object;

// Scripted battle scenarios for avoidance telemetry. Not part of the game: lives outside Assets/ and runs through
// `unity command script run --file Tools/BattleAudit/Scenarios/ScenarioRunner.cs --entry ScenarioRunner.<Entry>`.
// Every entry is one short call; run_battle.sh chains them. State between calls lives in <outDir>/manifest.json.
// JSON goes through Newtonsoft: JsonUtility cannot see types of this in-memory script assembly.
public static class ScenarioRunner
{
    private const string MANIFEST_FILE = "manifest.json";
    private const string MOVE_API = "IPlayerUnitOrders.IssueMove(receivers, point, MovePace.Formation)";
    private const string ATTACK_MOVE_API = "IPlayerUnitOrders.IssueAttackMove(receivers, point, MovePace.Formation)";
    private const string LINEUP_API = "IPlayerUnitOrders.IssueWaypointMove([one ship], [approach, slot])";
    private const float POLL_SECONDS = 0.1f;
    private const float STILL_STEP_PER_GAME_SECOND = 2.5f;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ---- entries ----

    /// <summary>"menu" once MainMenuScope is up, "battle Running|..." inside a battle, else "loading".</summary>
    public static string Ready()
    {
        if (Object.FindAnyObjectByType<BattleScope>() != null) return "battle " + Clock();
        return Object.FindAnyObjectByType<MainMenuScope>() != null ? "menu" : "loading";
    }

    public static string Clock()
    {
        BattleScope scope = Object.FindAnyObjectByType<BattleScope>();
        if (scope == null) return "noBattle time=" + F(Time.time);
        SkirmishStateModel state = scope.Container.Resolve<SkirmishStateModel>();
        return state.State + " " + state.Speed + " time=" + F(Time.time) + " clock=" + F(BattleClock.CurrentElapsed) + " ts=" + F(Time.timeScale);
    }

    /// <summary>Sets up the skirmish lobby from the file's "battle" block and starts the battle on its fixed map seed.</summary>
    public static string StartBattle(string scenarioFile)
    {
        BattleSetup battle = Load(scenarioFile).battle;
        IObjectResolver container = Object.FindAnyObjectByType<MainMenuScope>().Container;
        SkirmishModel model = container.Resolve<SkirmishModel>();
        for (int slot = 0; slot < 8; slot++)
        {
            if (slot >= battle.players.Length)
            {
                model.SelectSlotOccupant(slot, SkirmishSlotOccupant.Closed);
                continue;
            }
            PlayerSetup player = battle.players[slot];
            SkirmishSlotOccupant occupant = Parse<SkirmishSlotOccupant>(player.occupant);
            model.SelectSlotOccupant(slot, occupant);
            if (occupant == SkirmishSlotOccupant.Spectator) continue;
            model.SelectSlotFaction(slot, Parse<FactionType>(player.faction));
            model.SelectSlotTeam(slot, player.team);
        }
        model.SelectMapSize(Parse<MapSize>(battle.mapSize));
        model.SelectPlanet(Parse<PlanetType>(battle.planet));
        if (!model.CanStart) throw new InvalidOperationException("Skirmish lobby cannot start with this setup.");
        var definition = SkirmishPreset.Create(model.CreatePlayers(), model.Planet, model.MapSize,
            model.VictoryCondition, model.StartingMoney, model.SuperWeapons, battle.seed).Build();
        container.Resolve<IGameFlow>().StartBattle(definition);
        return "started " + battle.mapSize + " " + battle.planet + " seed=" + battle.seed;
    }

    /// <summary>Fast speed (4x, the HUD toggle), freezes the enemy AI and spawns the groups; creates the manifest.</summary>
    public static string Prepare(string scenarioFile, string outDir)
    {
        ScenarioFile file = Load(scenarioFile);
        IObjectResolver battle = Battle();
        if (battle.Resolve<SkirmishStateModel>().Speed != GameSpeed.Fast) battle.Resolve<BattleOrchestrator>().ToggleSpeedUp();
        if (file.battle.freezeEnemyAi) FreezeEnemyAi();
        // The cheat panel's height separation toggle (plan Ship_Height_Separation); off unless the scenario asks.
        battle.Resolve<ShipNavigationService>().IsHeightSeparationEnabled = file.battle.heightSeparation;
        Directory.CreateDirectory(outDir);
        Save(outDir, new Manifest { scenarioFile = Path.GetFullPath(scenarioFile), battleStartTime = Time.time - BattleClock.CurrentElapsed, heightSeparation = file.battle.heightSeparation });
        if (file.groups == null || file.groups.Length == 0) return "no groups heightSeparation=" + file.battle.heightSeparation + " " + Clock();

        IObjectResolver human = Human();
        ICheatService cheats = human.Resolve<ICheatService>();
        FactionType faction = human.Resolve<ILocalPlayer>().Slot.Faction;
        var catalog = Object.FindAnyObjectByType<BattleScope>().Factions.Get(faction);
        int spawned = 0;
        foreach (GroupSetup group in file.groups)
            foreach (string typeName in group.types)
            {
                ShipType type = Parse<ShipType>(typeName);
                if (!cheats.ForceSpawnShipAtDefaultZone(new ShipUnitRequest(catalog.Ships[type], type)))
                    throw new InvalidOperationException("Spawn refused: " + typeName);
                spawned++;
            }
        return "spawned=" + spawned + " heightSeparation=" + file.battle.heightSeparation + " " + Clock();
    }

    /// <summary>Gives each group member its entity id (lowest unused local ship id of that type, in group order)
    /// and records the telemetry stem and map seed.</summary>
    public static string AssignGroups(string scenarioFile, string outDir)
    {
        ScenarioFile file = Load(scenarioFile);
        Manifest manifest = LoadManifest(outDir);
        ReadTelemetry(manifest);
        manifest.groups = new List<GroupIds>();
        if (file.groups == null || file.groups.Length == 0)
        {
            Save(outDir, manifest);
            return "stem=" + manifest.telemetryStem + " seed=" + manifest.mapSeed + " no groups";
        }
        ILocalPlayer local = Human().Resolve<ILocalPlayer>();
        List<IEntity> mine = Battle().Resolve<IEntityLocator>().Entities
            .Where(e => e.IsShip() && local.IsLocal(e.Owner)).OrderBy(e => e.Id).ToList();
        var used = new HashSet<long>();
        foreach (GroupSetup group in file.groups)
        {
            var ids = new List<long>();
            foreach (string typeName in group.types)
            {
                ShipType type = Parse<ShipType>(typeName);
                IEntity ship = mine.First(e => !used.Contains(e.Id) && e.GetFacade<IUnitTypeFacade>().UnitTypeId.ShipType == type);
                used.Add(ship.Id);
                ids.Add(ship.Id);
            }
            manifest.groups.Add(new GroupIds { name = group.name, types = group.types, entityIds = ids.ToArray() });
        }
        Save(outDir, manifest);
        return "stem=" + manifest.telemetryStem + " seed=" + manifest.mapSeed + " " +
               string.Join(" ", manifest.groups.Select(g => g.name + "=" + string.Join(",", g.entityIds)));
    }

    /// <summary>Orders every ship of the step's line-up alone to its fixed slot (through an approach point behind it)
    /// and waits until all stand there. Does nothing for a step without a line-up.</summary>
    public static async Task<string> Lineup(string scenarioFile, string outDir, int stepIndex)
    {
        ScenarioFile file = Load(scenarioFile);
        Manifest manifest = LoadManifest(outDir);
        StepSetup step = file.steps[stepIndex];
        StepRecord record = StepAt(manifest, stepIndex, step.name);
        if (string.IsNullOrEmpty(step.lineup)) return step.name + ": no line-up";
        if (file.battle.freezeEnemyAi) FreezeEnemyAi();

        LineupSetup lineup = file.lineups.First(l => l.name == step.lineup);
        IPlayerUnitOrders orders = Human().Resolve<IPlayerUnitOrders>();
        IEntityLocator locator = Battle().Resolve<IEntityLocator>();
        record.lineup = lineup.name;
        record.lineupApi = LINEUP_API;
        record.lineupOrderTime = Time.time;
        record.lineupShips = new List<LineupRecord>();
        var targets = new Dictionary<long, Vector3>();
        foreach (LineupSlot slot in lineup.slots)
        {
            long id = Ids(manifest, slot.ship)[0];
            record.lineupShips.Add(new LineupRecord { entityId = id, type = slot.type, slot = slot.slot, approach = slot.approach });
            if (!locator.TryGetEntity(id, out IEntity ship)) continue;
            float y = ship.GetFacade<IMoveFacade>().WorldPosition.y;
            var approach = new Vector3(slot.approach[0], y, slot.approach[1]);
            var target = new Vector3(slot.slot[0], y, slot.slot[1]);
            orders.IssueWaypointMove(new[] { ship }, new[] { approach, target });
            targets[id] = target;
        }

        LineupSettle rule = file.lineupSettle;
        var still = new StillTracker();
        bool inPlace = false;
        while (Time.time - record.lineupOrderTime < rule.maxSeconds)
        {
            await Task.Delay((int)(POLL_SECONDS * 1000));
            inPlace = true;
            foreach (KeyValuePair<long, Vector3> pair in targets)
            {
                if (!locator.TryGetEntity(pair.Key, out IEntity ship)) continue;
                Vector3 p = ship.GetFacade<IMoveFacade>().WorldPosition;
                bool isStill = still.Update(pair.Key, p) >= rule.stillSeconds;
                if (!isStill || Planar(p - pair.Value) > rule.slotTolerance) inPlace = false;
            }
            if (inPlace) break;
        }
        record.lineupSettledTime = Time.time;
        record.lineupAllInPlace = inPlace;
        Save(outDir, manifest);
        return step.name + ": line-up " + lineup.name + " inPlace=" + inPlace + " waited=" + F(record.lineupSettledTime - record.lineupOrderTime);
    }

    /// <summary>Issues the step's orders (each at its "at" game seconds after the start) and waits until the ordered
    /// ships settle: every ship still for stillSeconds, at least minSeconds after the last order, at most maxSeconds.</summary>
    public static async Task<string> Scenario(string scenarioFile, string outDir, int stepIndex)
    {
        ScenarioFile file = Load(scenarioFile);
        Manifest manifest = LoadManifest(outDir);
        StepSetup step = file.steps[stepIndex];
        StepRecord record = StepAt(manifest, stepIndex, step.name);
        if (file.battle.freezeEnemyAi) FreezeEnemyAi();

        IEntityLocator locator = Battle().Resolve<IEntityLocator>();
        long[] everyShip = manifest.groups.SelectMany(g => g.entityIds).ToArray();
        record.startTime = Time.time;
        record.startPositions = Positions(locator, everyShip);
        if (record.lineupShips != null)
            foreach (LineupRecord ship in record.lineupShips)
            {
                ShipPosition at = record.startPositions.First(p => p.entityId == ship.entityId);
                ship.actualAtStart = at.position;
                ship.distanceAtStart = at.alive ? Planar(new Vector3(at.position[0] - ship.slot[0], 0f, at.position[2] - ship.slot[1])) : -1f;
            }

        IPlayerUnitOrders orders = Human().Resolve<IPlayerUnitOrders>();
        record.orders = new List<OrderRecord>();
        var ordered = new HashSet<long>();
        foreach (OrderSetup order in step.orders.OrderBy(o => o.at))
        {
            while (Time.time - record.startTime < order.at) await Task.Delay(20);
            List<IEntity> receivers = Ids(manifest, order.ships).Where(id => locator.TryGetEntity(id, out _))
                .Select(id => { locator.TryGetEntity(id, out IEntity e); return e; }).ToList();
            if (receivers.Count == 0) continue;
            Vector3 point = OrderPoint(receivers, order.to, out bool snapped);
            if (order.kind == "attack") orders.IssueAttackMove(receivers, point, MovePace.Formation);
            else if (order.kind == "move") orders.IssueMove(receivers, point, MovePace.Formation);
            else throw new ArgumentException("Unknown order kind: " + order.kind);
            ordered.UnionWith(receivers.Select(r => r.Id));
            record.orders.Add(new OrderRecord
            {
                kind = order.kind, time = Time.time, entityIds = receivers.Select(r => r.Id).ToArray(),
                destination = new[] { point.x, point.z }, snapped = snapped, api = order.kind == "attack" ? ATTACK_MOVE_API : MOVE_API,
            });
        }

        Settle rule = file.settle;
        float lastOrder = Time.time;
        var still = new StillTracker();
        record.endReason = "maxSeconds";
        while (Time.time - lastOrder < rule.maxSeconds)
        {
            await Task.Delay((int)(POLL_SECONDS * 1000));
            bool allStill = true;
            foreach (long id in ordered)
            {
                if (!locator.TryGetEntity(id, out IEntity ship)) continue;
                if (still.Update(id, ship.GetFacade<IMoveFacade>().WorldPosition) < rule.stillSeconds) allStill = false;
            }
            if (allStill && Time.time - lastOrder > rule.minSeconds)
            {
                record.endReason = "settled";
                break;
            }
        }
        record.endTime = Time.time;
        record.finalPositions = Positions(locator, everyShip);
        Save(outDir, manifest);
        return step.name + ": " + F(record.startTime) + ".." + F(record.endTime) + " " + record.endReason;
    }

    /// <summary>Records the end time and telemetry stem; the driver leaves Play Mode afterwards.</summary>
    public static string Finish(string outDir)
    {
        Manifest manifest = LoadManifest(outDir);
        ReadTelemetry(manifest);
        manifest.endTime = Time.time;
        manifest.endBattleClock = BattleClock.CurrentElapsed;
        Save(outDir, manifest);
        return "stem=" + manifest.telemetryStem + " seed=" + manifest.mapSeed + " " + Clock();
    }

    // ---- helpers ----

    private static IObjectResolver Human() => Object.FindAnyObjectByType<HumanPlayerScope>().Container;
    private static IObjectResolver Battle() => Object.FindAnyObjectByType<BattleScope>().Container;

    // Stops the enemy AI's scheduler (its own UpdateState(Paused) gate) so enemy units take no new decisions.
    private static void FreezeEnemyAi() => Battle().Resolve<EnemyAiScheduler>().UpdateState(BattleState.Paused);

    // Mirrors PlayerOrderInputHandler.TryIssueMove: order snap, y = first receiver's height.
    private static Vector3 OrderPoint(List<IEntity> receivers, float[] to, out bool snapped)
    {
        var point = new Vector3(to[0], 0f, to[1]);
        snapped = Battle().Resolve<IBattleAreaService>().TryGetOrderSnap(point, out Vector3 center);
        if (snapped) point = center;
        point.y = receivers[0].GetFacade<IMoveFacade>().WorldPosition.y;
        return point;
    }

    // "G1" = whole group, "G2:4" = member 4 of G2.
    private static long[] Ids(Manifest manifest, string ships)
    {
        string[] parts = ships.Split(':');
        long[] group = manifest.groups.First(g => g.name == parts[0]).entityIds;
        return parts.Length == 1 ? group : new[] { group[int.Parse(parts[1], Inv)] };
    }

    private static List<ShipPosition> Positions(IEntityLocator locator, long[] ids)
    {
        var list = new List<ShipPosition>();
        foreach (long id in ids)
        {
            bool alive = locator.TryGetEntity(id, out IEntity ship);
            Vector3 p = alive ? ship.GetFacade<IMoveFacade>().WorldPosition : Vector3.zero;
            list.Add(new ShipPosition { entityId = id, alive = alive, position = new[] { R(p.x), R(p.y), R(p.z) } });
        }
        return list;
    }

    private static StepRecord StepAt(Manifest manifest, int index, string name)
    {
        while (manifest.steps.Count <= index) manifest.steps.Add(new StepRecord());
        manifest.steps[index].name = name;
        return manifest.steps[index];
    }

    private static void ReadTelemetry(Manifest manifest)
    {
        var folder = new DirectoryInfo(Path.Combine(Application.persistentDataPath, "BattleTelemetry"));
        FileInfo avoidance = folder.GetFiles("*_avoidance.csv").OrderByDescending(f => f.LastWriteTimeUtc).First();
        manifest.telemetryStem = avoidance.Name.Substring(0, avoidance.Name.Length - "_avoidance.csv".Length);
        FileInfo map = folder.GetFiles("Battle_*_map.csv").OrderByDescending(f => f.LastWriteTimeUtc).First();
        manifest.mapFile = map.Name;
        string seedLine = File.ReadLines(map.FullName).First(l => l.StartsWith("map,map_seed,", StringComparison.Ordinal));
        manifest.mapSeed = int.Parse(seedLine.Substring("map,map_seed,".Length), Inv);
    }

    private static ScenarioFile Load(string path) => JsonConvert.DeserializeObject<ScenarioFile>(File.ReadAllText(path));
    private static Manifest LoadManifest(string outDir) => JsonConvert.DeserializeObject<Manifest>(File.ReadAllText(Path.Combine(outDir, MANIFEST_FILE)));
    private static void Save(string outDir, Manifest manifest) => File.WriteAllText(Path.Combine(outDir, MANIFEST_FILE), JsonConvert.SerializeObject(manifest, Formatting.Indented));

    private static T Parse<T>(string name) where T : struct => (T)Enum.Parse(typeof(T), name);
    private static float Planar(Vector3 v) => new Vector2(v.x, v.z).magnitude;
    private static float R(float v) => (float)Math.Round(v, 1);
    private static string F(float v) => v.ToString("0.0", Inv);

    // Game seconds each ship has moved less than STILL_STEP_PER_GAME_SECOND per poll.
    private sealed class StillTracker
    {
        private readonly Dictionary<long, Vector3> _last = new Dictionary<long, Vector3>();
        private readonly Dictionary<long, float> _stillSince = new Dictionary<long, float>();
        private readonly Dictionary<long, float> _lastTime = new Dictionary<long, float>();

        public float Update(long id, Vector3 position)
        {
            float now = Time.time;
            bool moved = !_last.TryGetValue(id, out Vector3 last) ||
                         Planar(position - last) > STILL_STEP_PER_GAME_SECOND * Mathf.Max(now - _lastTime[id], 0.01f);
            _last[id] = position;
            _lastTime[id] = now;
            if (moved) _stillSince[id] = now;
            return now - _stillSince[id];
        }
    }

    // ---- scenario file (scenarios.json) ----

    [Serializable] public class ScenarioFile { public BattleSetup battle; public GroupSetup[] groups; public LineupSetup[] lineups; public StepSetup[] steps; public Settle settle; public LineupSettle lineupSettle; }
    [Serializable] public class BattleSetup { public string mapSize; public string planet; public int seed; public bool freezeEnemyAi; public bool heightSeparation; public float minGameSeconds; public PlayerSetup[] players; }
    [Serializable] public class PlayerSetup { public string occupant; public string faction; public int team; }
    [Serializable] public class GroupSetup { public string name; public string[] types; }
    [Serializable] public class LineupSetup { public string name; public LineupSlot[] slots; }
    [Serializable] public class LineupSlot { public string ship; public string type; public float[] slot; public float[] approach; }
    [Serializable] public class StepSetup { public string name; public string lineup; public OrderSetup[] orders; }
    [Serializable] public class OrderSetup { public string kind; public string ships; public float[] to; public float at; }
    [Serializable] public class Settle { public float stillSeconds; public float minSeconds; public float maxSeconds; }
    [Serializable] public class LineupSettle { public float slotTolerance; public float stillSeconds; public float maxSeconds; }

    // ---- manifest (<outDir>/manifest.json) ----

    [Serializable] public class Manifest { public string scenarioFile; public string telemetryStem; public string mapFile; public int mapSeed; public float battleStartTime; public bool heightSeparation; public float endTime; public float endBattleClock; public List<GroupIds> groups = new List<GroupIds>(); public List<StepRecord> steps = new List<StepRecord>(); }
    [Serializable] public class GroupIds { public string name; public string[] types; public long[] entityIds; }
    [Serializable] public class StepRecord { public string name; public string lineup; public string lineupApi; public float lineupOrderTime; public float lineupSettledTime; public bool lineupAllInPlace; public List<LineupRecord> lineupShips; public float startTime; public float endTime; public string endReason; public List<OrderRecord> orders; public List<ShipPosition> startPositions; public List<ShipPosition> finalPositions; }
    [Serializable] public class LineupRecord { public long entityId; public string type; public float[] slot; public float[] approach; public float[] actualAtStart; public float distanceAtStart; }
    [Serializable] public class OrderRecord { public string kind; public float time; public long[] entityIds; public float[] destination; public bool snapped; public string api; }
    [Serializable] public class ShipPosition { public long entityId; public bool alive; public float[] position; }
}
