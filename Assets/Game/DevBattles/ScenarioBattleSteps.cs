#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using UnityEngine;

namespace EmpireAtWar.Game.DevBattles
{
    /// <summary>
    /// The steps of a scripted battle: spawn the groups, bring them to a fixed line-up, give the orders and wait until
    /// the ships settle. <see cref="ScenarioBattleRunner"/> chains them in a player;
    /// <c>Tools/BattleAudit/Scenarios/ScenarioRunner.cs</c> calls them one by one in the Editor. Each step fills the
    /// manifest and returns one log line; the caller saves the manifest.
    /// </summary>
    public sealed class ScenarioBattleSteps
    {
        private const string END_SETTLED = "settled";
        private const string END_MAX_SECONDS = "maxSeconds";
        private const int POLL_MILLISECONDS = 100;
        private const int ORDER_POLL_MILLISECONDS = 20;

        private readonly SkirmishStateModel _state;
        private readonly BattleOrchestrator _orchestrator;
        private readonly EnemyAiScheduler _enemyAi;
        private readonly ShipNavigationService _navigation;
        private readonly IEntityLocator _locator;
        private readonly ScenarioSpawner _spawner;
        private readonly ScenarioOrders _orders;

        public ScenarioBattleSteps(SkirmishStateModel state, BattleOrchestrator orchestrator, EnemyAiScheduler enemyAi,
            ShipNavigationService navigation, IEntityLocator locator, ScenarioSpawner spawner, ScenarioOrders orders)
        {
            _state = state;
            _orchestrator = orchestrator;
            _enemyAi = enemyAi;
            _navigation = navigation;
            _locator = locator;
            _spawner = spawner;
            _orders = orders;
        }

        public string Clock() => $"{_state.State} {_state.Speed} time={Format(Time.time)} " +
            $"clock={Format(BattleClock.CurrentElapsed)} ts={Format(Time.timeScale)}";

        /// <summary>
        /// Fast speed (4x, the HUD toggle), freezes the enemy AI, spawns the groups and makes the stations of a battle
        /// with steps invulnerable.
        /// </summary>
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
            int spawned = _spawner.SpawnGroups(file, manifest);
            // A spectated battle plays to its own end.
            if (file.steps.Length > 0)
            {
                _spawner.ProtectStations(manifest);
            }

            return $"spawned={spawned} heightSeparation={file.battle.heightSeparation} {Clock()}";
        }

        /// <summary>Gives each group member its entity id once the spawned ships are registered.</summary>
        public string AssignGroups(ScenarioFile file, ScenarioManifest manifest)
        {
            _spawner.AssignGroups(file, manifest);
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
            var routeEnds = new ScenarioRouteEnds(_locator);
            foreach (ScenarioFile.OrderSetup order in step.orders.OrderBy(order => order.at))
            {
                while (Time.time - record.startTime < order.at)
                {
                    await PollAsync(ORDER_POLL_MILLISECONDS, cancellationToken);
                    routeEnds.Poll();
                }

                GiveOrder(order, manifest, record, ordered, routeEnds);
            }

            await SettleAsync(file.SettleOf(step), record, ordered, routeEnds, cancellationToken);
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

        private Dictionary<long, Vector3> OrderLineup(ScenarioFile.LineupSetup lineup, ScenarioManifest manifest,
            ScenarioManifest.StepRecord record)
        {
            var targets = new Dictionary<long, Vector3>();
            var apis = new HashSet<string>();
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
                apis.Add(_orders.MoveAlone(ship,
                    new[] { new Vector3(slot.approach[0], height, slot.approach[1]), target }));
                targets[id] = target;
            }

            record.lineupApi = string.Join("; ", apis);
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
            ScenarioManifest.StepRecord record, HashSet<long> ordered, ScenarioRouteEnds routeEnds)
        {
            ScenarioManifest.OrderRecord given = _orders.Give(order, manifest);
            record.orders.Add(given);
            ordered.UnionWith(given.entityIds);
            routeEnds.Track(given);
        }

        private async Task SettleAsync(ScenarioFile.Settle rule, ScenarioManifest.StepRecord record,
            HashSet<long> ordered, ScenarioRouteEnds routeEnds, CancellationToken cancellationToken)
        {
            float lastOrder = Time.time;
            var still = new ScenarioStillTracker();
            record.endReason = END_MAX_SECONDS;
            while (Time.time - lastOrder < rule.maxSeconds)
            {
                await PollAsync(POLL_MILLISECONDS, cancellationToken);
                routeEnds.Poll();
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
