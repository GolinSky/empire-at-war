#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Services.Cheats;
using UnityEngine;
using global::VContainer;

namespace EmpireAtWar.Composition
{
    /// <summary>
    /// The steps of a scripted battle: spawn the groups, bring them to a fixed line-up, give the orders and wait until
    /// the ships settle. <see cref="ScenarioBattleRunner"/> chains them in a player;
    /// <c>Tools/BattleAudit/Scenarios/ScenarioRunner.cs</c> calls them one by one in the Editor. Each step fills the
    /// manifest and returns one log line; the caller saves the manifest.
    /// </summary>
    public sealed class ScenarioBattleSteps
    {
        private const string MOVE_ORDER = "move";
        private const string ATTACK_ORDER = "attack";
        private const string MOVE_API = "IPlayerUnitOrders.IssueMove(receivers, point, MovePace.Formation)";
        private const string ATTACK_MOVE_API = "IPlayerUnitOrders.IssueAttackMove(receivers, point, MovePace.Formation)";
        private const string LINEUP_API = "IPlayerUnitOrders.IssueWaypointMove([one ship], [approach, slot])";
        private const string END_SETTLED = "settled";
        private const string END_MAX_SECONDS = "maxSeconds";
        private const int POLL_MILLISECONDS = 100;
        private const int ORDER_POLL_MILLISECONDS = 20;

        private readonly SkirmishStateModel _state;
        private readonly BattleOrchestrator _orchestrator;
        private readonly EnemyAiScheduler _enemyAi;
        private readonly ShipNavigationService _navigation;
        private readonly IEntityLocator _locator;
        private readonly IBattleAreaService _areas;
        private readonly IPlayerUnitOrders _orders;
        private readonly FactionCatalog _factions;
        private readonly ILocalPlayer _localPlayer;
        private readonly PlayerScopeBootstrap _playerScopes;

        public ScenarioBattleSteps(SkirmishStateModel state, BattleOrchestrator orchestrator, EnemyAiScheduler enemyAi,
            ShipNavigationService navigation, IEntityLocator locator, IBattleAreaService areas, IPlayerUnitOrders orders,
            FactionCatalog factions, ILocalPlayer localPlayer, PlayerScopeBootstrap playerScopes)
        {
            _state = state;
            _orchestrator = orchestrator;
            _enemyAi = enemyAi;
            _navigation = navigation;
            _locator = locator;
            _areas = areas;
            _orders = orders;
            _factions = factions;
            _localPlayer = localPlayer;
            _playerScopes = playerScopes;
        }

        public string Clock() => $"{_state.State} {_state.Speed} time={Format(Time.time)} " +
            $"clock={Format(BattleClock.CurrentElapsed)} ts={Format(Time.timeScale)}";

        /// <summary>Fast speed (4x, the HUD toggle), freezes the enemy AI and spawns the groups.</summary>
        public string Prepare(ScenarioFile file, ScenarioManifest manifest)
        {
            if (_state.Speed != GameSpeed.Fast)
            {
                _orchestrator.ToggleSpeedUp();
            }

            FreezeEnemyAi(file);
            _navigation.IsHeightSeparationEnabled = file.battle.heightSeparation;
            manifest.battleStartTime = Time.time - BattleClock.CurrentElapsed;
            manifest.heightSeparation = file.battle.heightSeparation;
            int spawned = file.groups.Length == 0 ? 0 : SpawnGroups(file);
            return $"spawned={spawned} heightSeparation={file.battle.heightSeparation} {Clock()}";
        }

        /// <summary>
        /// Gives each group member its entity id: the lowest unused local ship id of that type, in group order.
        /// </summary>
        public string AssignGroups(ScenarioFile file, ScenarioManifest manifest)
        {
            manifest.groups.Clear();
            List<IEntity> mine = _locator.Entities
                .Where(entity => entity.IsShip() && _localPlayer.IsLocal(entity.Owner))
                .OrderBy(entity => entity.Id).ToList();
            foreach (ScenarioFile.GroupSetup group in file.groups)
            {
                var ids = new List<long>();
                foreach (string typeName in group.types)
                {
                    ShipType type = ScenarioFile.ParseEnum<ShipType>(typeName);
                    IEntity ship = mine.First(entity =>
                        entity.GetFacade<IUnitTypeFacade>().UnitTypeId.ShipType == type);
                    mine.Remove(ship);
                    ids.Add(ship.Id);
                }

                manifest.groups.Add(new ScenarioManifest.GroupIds
                    { name = group.name, types = group.types, entityIds = ids.ToArray() });
            }

            return "groups " + string.Join(" ",
                manifest.groups.Select(group => group.name + "=" + string.Join(",", group.entityIds)));
        }

        /// <summary>
        /// Orders every ship of the step's line-up alone to its fixed slot, through an approach point behind it, and
        /// waits until all stand there. Does nothing for a step without a line-up.
        /// </summary>
        public async Task<string> LineupAsync(ScenarioFile file, ScenarioManifest manifest, int stepIndex,
            CancellationToken cancellationToken)
        {
            ScenarioFile.StepSetup step = file.steps[stepIndex];
            ScenarioManifest.StepRecord record = manifest.StepAt(stepIndex, step.name);
            if (string.IsNullOrEmpty(step.lineup))
            {
                return step.name + ": no line-up";
            }

            FreezeEnemyAi(file);
            ScenarioFile.LineupSetup lineup = file.lineups.First(candidate => candidate.name == step.lineup);
            record.lineup = lineup.name;
            record.lineupApi = LINEUP_API;
            record.lineupOrderTime = Time.time;
            Dictionary<long, Vector3> targets = OrderLineup(lineup, manifest, record);

            var still = new ScenarioStillTracker();
            while (!record.lineupAllInPlace && Time.time - record.lineupOrderTime < file.lineupSettle.maxSeconds)
            {
                await PollAsync(POLL_MILLISECONDS, cancellationToken);
                record.lineupAllInPlace = AreInPlace(targets, still, file.lineupSettle);
            }

            record.lineupSettledTime = Time.time;
            return $"{step.name}: line-up {lineup.name} inPlace={record.lineupAllInPlace} " +
                $"waited={Format(record.lineupSettledTime - record.lineupOrderTime)}";
        }

        /// <summary>
        /// Gives the step's orders, each at its "at" game seconds after the start, and waits until the ordered ships
        /// settle: every ship still for stillSeconds, at least minSeconds after the last order, at most maxSeconds.
        /// </summary>
        public async Task<string> OrdersAsync(ScenarioFile file, ScenarioManifest manifest, int stepIndex,
            CancellationToken cancellationToken)
        {
            ScenarioFile.StepSetup step = file.steps[stepIndex];
            ScenarioManifest.StepRecord record = manifest.StepAt(stepIndex, step.name);
            FreezeEnemyAi(file);
            long[] everyShip = manifest.groups.SelectMany(group => group.entityIds).ToArray();
            record.startTime = Time.time;
            record.startPositions = Positions(everyShip);
            RecordLineupError(record);

            var ordered = new HashSet<long>();
            foreach (ScenarioFile.OrderSetup order in step.orders.OrderBy(order => order.at))
            {
                while (Time.time - record.startTime < order.at)
                {
                    await PollAsync(ORDER_POLL_MILLISECONDS, cancellationToken);
                }

                GiveOrder(order, manifest, record, ordered);
            }

            await SettleAsync(file.settle, record, ordered, cancellationToken);
            record.endTime = Time.time;
            record.finalPositions = Positions(everyShip);
            return $"{step.name}: {Format(record.startTime)}..{Format(record.endTime)} {record.endReason}";
        }

        /// <summary>Records the end time and which telemetry files belong to this battle.</summary>
        public string Finish(ScenarioManifest manifest)
        {
            manifest.ReadTelemetry();
            manifest.endTime = Time.time;
            manifest.endBattleClock = BattleClock.CurrentElapsed;
            return $"stem={manifest.telemetryStem} seed={manifest.mapSeed} {Clock()}";
        }

        private int SpawnGroups(ScenarioFile file)
        {
            ICheatService cheats = _playerScopes.ContainerOf(_localPlayer.Id).Resolve<ICheatService>();
            FactionDefinition faction = _factions.Get(_localPlayer.Slot.Faction);
            int spawned = 0;
            foreach (string typeName in file.groups.SelectMany(group => group.types))
            {
                ShipType type = ScenarioFile.ParseEnum<ShipType>(typeName);
                if (!cheats.ForceSpawnShipAtDefaultZone(new ShipUnitRequest(faction.Ships[type], type)))
                {
                    throw new InvalidOperationException("Spawn refused: " + typeName);
                }

                spawned++;
            }

            return spawned;
        }

        private Dictionary<long, Vector3> OrderLineup(ScenarioFile.LineupSetup lineup, ScenarioManifest manifest,
            ScenarioManifest.StepRecord record)
        {
            var targets = new Dictionary<long, Vector3>();
            foreach (ScenarioFile.LineupSlot slot in lineup.slots)
            {
                long id = manifest.Ids(slot.ship)[0];
                record.lineupShips.Add(new ScenarioManifest.LineupRecord
                    { entityId = id, type = slot.type, slot = slot.slot, approach = slot.approach });
                if (!_locator.TryGetEntity(id, out IEntity ship))
                {
                    continue;
                }

                float height = PositionOf(ship).y;
                var target = new Vector3(slot.slot[0], height, slot.slot[1]);
                _orders.IssueWaypointMove(new[] { ship },
                    new[] { new Vector3(slot.approach[0], height, slot.approach[1]), target });
                targets[id] = target;
            }

            return targets;
        }

        private bool AreInPlace(Dictionary<long, Vector3> targets, ScenarioStillTracker still,
            ScenarioFile.LineupSettle rule)
        {
            bool inPlace = true;
            foreach (KeyValuePair<long, Vector3> pair in targets)
            {
                if (!_locator.TryGetEntity(pair.Key, out IEntity ship))
                {
                    continue;
                }

                // Every ship is polled, also after one is out of place: the tracker needs each sample.
                Vector3 position = PositionOf(ship);
                bool isStill = still.Update(pair.Key, position, Time.time) >= rule.stillSeconds;
                inPlace &= isStill && PlanarDistance(position, pair.Value) <= rule.slotTolerance;
            }

            return inPlace;
        }

        private static void RecordLineupError(ScenarioManifest.StepRecord record)
        {
            foreach (ScenarioManifest.LineupRecord ship in record.lineupShips)
            {
                ScenarioManifest.ShipPosition at = record.startPositions.First(p => p.entityId == ship.entityId);
                ship.actualAtStart = at.position;
                ship.distanceAtStart = at.alive
                    ? new Vector2(at.position[0] - ship.slot[0], at.position[2] - ship.slot[1]).magnitude
                    : -1f;
            }
        }

        private void GiveOrder(ScenarioFile.OrderSetup order, ScenarioManifest manifest,
            ScenarioManifest.StepRecord record, HashSet<long> ordered)
        {
            var receivers = new List<IEntity>();
            foreach (long id in manifest.Ids(order.ships))
            {
                if (_locator.TryGetEntity(id, out IEntity ship))
                {
                    receivers.Add(ship);
                }
            }

            if (receivers.Count == 0)
            {
                return;
            }

            // Mirrors PlayerOrderInputHandler.TryIssueMove: order snap, y = the first receiver's height.
            var point = new Vector3(order.to[0], 0f, order.to[1]);
            bool snapped = _areas.TryGetOrderSnap(point, out Vector3 center);
            if (snapped)
            {
                point = center;
            }

            point.y = PositionOf(receivers[0]).y;
            string api;
            switch (order.kind)
            {
                case ATTACK_ORDER:
                    _orders.IssueAttackMove(receivers, point, MovePace.Formation);
                    api = ATTACK_MOVE_API;
                    break;
                case MOVE_ORDER:
                    _orders.IssueMove(receivers, point, MovePace.Formation);
                    api = MOVE_API;
                    break;
                default:
                    throw new ArgumentException("Unknown order kind: " + order.kind);
            }

            long[] ids = receivers.Select(ship => ship.Id).ToArray();
            ordered.UnionWith(ids);
            record.orders.Add(new ScenarioManifest.OrderRecord
            {
                kind = order.kind, time = Time.time, entityIds = ids, destination = new[] { point.x, point.z },
                snapped = snapped, api = api
            });
        }

        private async Task SettleAsync(ScenarioFile.Settle rule, ScenarioManifest.StepRecord record,
            HashSet<long> ordered, CancellationToken cancellationToken)
        {
            float lastOrder = Time.time;
            var still = new ScenarioStillTracker();
            record.endReason = END_MAX_SECONDS;
            while (Time.time - lastOrder < rule.maxSeconds)
            {
                await PollAsync(POLL_MILLISECONDS, cancellationToken);
                bool allStill = true;
                foreach (long id in ordered)
                {
                    if (_locator.TryGetEntity(id, out IEntity ship))
                    {
                        allStill &= still.Update(id, PositionOf(ship), Time.time) >= rule.stillSeconds;
                    }
                }

                if (allStill && Time.time - lastOrder > rule.minSeconds)
                {
                    record.endReason = END_SETTLED;
                    return;
                }
            }
        }

        // An ended battle stops game time, so a wait on game seconds would never finish.
        private async Task PollAsync(int milliseconds, CancellationToken cancellationToken)
        {
            await Task.Delay(milliseconds, cancellationToken);
            if (_state.State == BattleState.Ended)
            {
                throw new InvalidOperationException("The battle ended before the step settled.");
            }
        }

        // Stops the enemy AI's scheduler (its own Paused gate) so enemy units take no new decisions.
        private void FreezeEnemyAi(ScenarioFile file)
        {
            if (file.battle.freezeEnemyAi)
            {
                _enemyAi.UpdateState(BattleState.Paused);
            }
        }

        private List<ScenarioManifest.ShipPosition> Positions(long[] ids)
        {
            var positions = new List<ScenarioManifest.ShipPosition>();
            foreach (long id in ids)
            {
                bool alive = _locator.TryGetEntity(id, out IEntity ship);
                Vector3 at = alive ? PositionOf(ship) : Vector3.zero;
                positions.Add(new ScenarioManifest.ShipPosition
                    { entityId = id, alive = alive, position = new[] { Round(at.x), Round(at.y), Round(at.z) } });
            }

            return positions;
        }

        private static Vector3 PositionOf(IEntity ship) => ship.GetFacade<IMoveFacade>().WorldPosition;

        private static float PlanarDistance(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        private static float Round(float value) => (float)Math.Round(value, 1);

        private static string Format(float value) => value.ToString("0.0", CultureInfo.InvariantCulture);
    }
}
#endif
