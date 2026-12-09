using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// P5 (user 2026-12-09: hero squadrons are fast, they scout and intercept the enemy fleet): the one owner of each hero
    /// wing's duty, decided every squadron pass after the groups.
    /// <list type="bullet">
    /// <item><b>Strike</b> while an own ship fights a visible hostile ship (that ship, <c>fight</c>) or a hostile ship
    /// sighting is still confident (the strongest known hostile ship around the nearest one, <c>fleet</c>).</item>
    /// <item><b>Scout</b> while no hostile ship is known: the scout target a bought scout fighter gets
    /// (<see cref="EnemyWingPatrol.TryGetScoutTarget"/>: zone scout, ally request, build space, then the stalest area).</item>
    /// </list>
    /// A duty switch waits <see cref="DUTY_HOLD_SECONDS"/> (rule 8). The commander orders a striking wing like a bomber
    /// strike or a raid (attack within the focus fire cap, else attack-move to the last sighting).
    /// </summary>
    internal sealed class EnemyHeroWingDuty
    {
        /// <summary>A hero wing keeps its duty at least this long before it switches between scout and strike.</summary>
        public const float DUTY_HOLD_SECONDS = 10f;
        /// <summary>Known hostile ships this close to the nearest one count as its fleet; the strongest is struck.</summary>
        public const float FLEET_RADIUS = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;

        internal const string DUTY_SCOUT = "scout";
        internal const string DUTY_STRIKE = "strike";
        private const string REASON_FIGHT = "fight";
        private const string REASON_FLEET = "fleet";
        private const string REASON_NO_FLEET = "noFleet";
        private const string REASON_HELD = "held";

        private readonly EnemyWingAssignments _assignments;
        private readonly EnemyWingRaidPlanner _raidPlanner;
        private readonly EnemyWingPatrol _wingPatrol;
        private readonly HostileIntelModel _intel;
        private readonly IPlayerRoster _playerRoster;
        private readonly IEntityLocator _entityLocator;
        private readonly PlayerSlot _owner;
        private readonly EnemyWingRecorder _recorder;
        private readonly Dictionary<ISquadronFacade, WingTask> _tasks = new Dictionary<ISquadronFacade, WingTask>();
        private readonly List<ISquadronFacade> _gone = new List<ISquadronFacade>();

        internal EnemyHeroWingDuty(EnemyWingAssignments assignments, EnemyWingRaidPlanner raidPlanner,
            EnemyWingPatrol wingPatrol, HostileIntelModel intel, IPlayerRoster playerRoster,
            IEntityLocator entityLocator, PlayerSlot owner)
        {
            _assignments = assignments;
            _raidPlanner = raidPlanner;
            _wingPatrol = wingPatrol;
            _intel = intel;
            _playerRoster = playerRoster;
            _entityLocator = entityLocator;
            _owner = owner;
            _recorder = new EnemyWingRecorder(owner, assignments, intel);
        }

        /// <summary>Decides every tracked hero wing's duty for this pass.</summary>
        internal void Assign(float now)
        {
            _gone.Clear();
            foreach (ISquadronFacade wing in _tasks.Keys)
            {
                if (!_assignments.Squadrons.ContainsKey(wing))
                {
                    _gone.Add(wing);
                }
            }

            foreach (ISquadronFacade wing in _gone)
            {
                Release(wing);
            }

            foreach (KeyValuePair<ISquadronFacade, CommandedSquadron> pair in _assignments.Squadrons)
            {
                if (EnemyWingAssignments.IsHeroWing(pair.Value))
                {
                    AssignWing(pair.Key, now);
                }
            }
        }

        private void AssignWing(ISquadronFacade wing, float now)
        {
            bool hasFight = _raidPlanner.TryFindShipFightTarget(wing.WorldPosition, out IEntity fightTarget);
            HostileSighting fleetTarget = default;
            bool hasFleet = !hasFight && TryFindFleetTarget(wing.WorldPosition, now, out fleetTarget);
            bool strike = hasFight || hasFleet;
            string reason = hasFight ? REASON_FIGHT : hasFleet ? REASON_FLEET : REASON_NO_FLEET;
            bool known = _tasks.TryGetValue(wing, out WingTask task);
            if (known && task.IsStrike != strike && now - task.SwitchedAt < DUTY_HOLD_SECONDS)
            {
                strike = task.IsStrike;
                reason = REASON_HELD;
            }

            WingTask next = known ? task : new WingTask { SwitchedAt = now };
            if (!known || task.IsStrike != strike)
            {
                next.SwitchedAt = now;
                if (known && !task.IsStrike)
                {
                    _wingPatrol.ReleaseScoutTarget(wing);
                }
            }

            next.IsStrike = strike;
            if (strike && hasFight)
            {
                next.Target = fightTarget;
                next.Point = fightTarget.GetFacade<IEntityTransformFacade>().Transform.position;
            }
            else if (strike && hasFleet)
            {
                next.Target = _entityLocator.TryGetEntity(fleetTarget.EntityId, out IEntity entity) ? entity : null;
                next.Point = ToVector(fleetTarget.Position);
            }
            else if (!strike)
            {
                next.Target = null;
                if (_wingPatrol.TryGetScoutTarget(wing, out Vector3 scoutPoint))
                {
                    next.Point = scoutPoint;
                }
                else if (!known)
                {
                    // Nothing to scout yet: the wing takes the ungrouped wing orders until a target appears.
                    return;
                }
            }

            next.HasOrder = true;
            if (!known || task.IsStrike != next.IsStrike || TargetId(task) != TargetId(next) ||
                !next.IsStrike && EnemyZoneGeometry.PlanarDistance(task.Point, next.Point) >
                EnemyTaskForceExecutor.ORDER_POINT_KEEP_DISTANCE)
            {
                RecordDuty(wing, next, reason);
            }

            _tasks[wing] = next;
        }

        /// <summary>
        /// The order of a hero wing with a duty: attack <paramref name="target"/> when it is set and alive, else
        /// attack-move to <paramref name="point"/>. False for other wings and a hero wing without a duty yet.
        /// </summary>
        internal bool TryGetOrder(ISquadronFacade wing, out IEntity target, out Vector3 point)
        {
            target = null;
            point = default;
            if (!_tasks.TryGetValue(wing, out WingTask task) || !task.HasOrder)
            {
                return false;
            }

            target = task.Target != null && !task.Target.Status.IsDestroyed ? task.Target : null;
            point = task.Point;
            return true;
        }

        /// <summary>The wing's current duty (<see cref="DUTY_SCOUT"/> or <see cref="DUTY_STRIKE"/>); null without one.</summary>
        internal string GetDuty(ISquadronFacade wing) =>
            _tasks.TryGetValue(wing, out WingTask task) && task.HasOrder ? task.IsStrike ? DUTY_STRIKE : DUTY_SCOUT : null;

        /// <summary>The wing is gone: its duty and scout reservation end.</summary>
        internal void Release(ISquadronFacade wing)
        {
            if (_tasks.TryGetValue(wing, out WingTask task) && !task.IsStrike)
            {
                _wingPatrol.ReleaseScoutTarget(wing);
            }

            _tasks.Remove(wing);
        }

        /// <summary>
        /// The strongest confident hostile ship sighting within <see cref="FLEET_RADIUS"/> of the one nearest
        /// <paramref name="origin"/>.
        /// </summary>
        private bool TryFindFleetTarget(Vector3 origin, float now, out HostileSighting target)
        {
            target = default;
            bool found = false;
            float nearest = float.PositiveInfinity;
            Vector3 fleet = default;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (!IsKnownHostileShip(sighting, now))
                {
                    continue;
                }

                float distance = EnemyZoneGeometry.PlanarDistanceSquared(ToVector(sighting.Position), origin);
                if (distance < nearest)
                {
                    nearest = distance;
                    fleet = ToVector(sighting.Position);
                    found = true;
                }
            }

            if (!found)
            {
                return false;
            }

            float strongest = float.NegativeInfinity;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                float strength = sighting.Hull + sighting.Shields;
                if (IsKnownHostileShip(sighting, now) && strength > strongest &&
                    EnemyZoneGeometry.PlanarDistanceSquared(ToVector(sighting.Position), fleet) <=
                    FLEET_RADIUS * FLEET_RADIUS)
                {
                    strongest = strength;
                    target = sighting;
                }
            }

            return true;
        }

        private bool IsKnownHostileShip(HostileSighting sighting, float now) =>
            sighting.UnitTypeId.IsShip && _playerRoster.IsHostile(_owner.Id, sighting.Owner) &&
            _intel.GetConfidence(sighting, now) > 0f;

        private static long TargetId(WingTask task) => task.Target == null ? 0 : task.Target.Id;

        private void RecordDuty(ISquadronFacade wing, WingTask task, string reason) =>
            _recorder.HeroWingDuty(wing, task.IsStrike ? DUTY_STRIKE : DUTY_SCOUT, TargetId(task), task.Point, reason);

        private struct WingTask
        {
            public bool IsStrike;
            public bool HasOrder;
            public float SwitchedAt;
            public IEntity Target;
            public Vector3 Point;
        }
    }
}
