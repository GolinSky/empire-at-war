using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The hunt for the enemy fleet: the nearest visible known ship (ships of the largest known armada cost less), kept
    /// through its commitment, and the remembered out-of-vision fleet with its <c>huntMemory</c> rows. Owns the fleet
    /// target and the armadas seen empty. One per <see cref="EnemyTargetFinder"/>.
    /// </summary>
    internal sealed class EnemyFleetHunt
    {
        /// <summary>P3: a fleet ship's squared-distance cost share (0.25 = a fleet twice as far ties with a lone ship).</summary>
        internal const float HUNT_FLEET_COST_SCALE = 0.25f;
        internal const float HUNT_FLEET_RADIUS = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;
        internal const int HUNT_FLEET_MIN_SHIPS = 3;

        private readonly PlayerSlot _owner;
        private readonly TeamAiPicture _teamPicture;
        private readonly HostileIntelModel _intel;
        private readonly IVisionService _vision;
        private readonly IEntityLocator _entityLocator;
        private readonly EnemyRouteSafety _routeSafety;
        private readonly EnemyTargetRecorder _recorder;
        private readonly EnemyTargetFinder _targets;
        private readonly EnemyTargetCommitment _huntCommitment = new EnemyTargetCommitment();
        // P3: armada ids whose last known center was seen empty; skipped by the out-of-vision hunt until resighted.
        private readonly HashSet<int> _emptyFleetIds = new HashSet<int>();

        internal EnemyFleetHunt(PlayerSlot owner, TeamAiPicture teamPicture, HostileIntelModel intel, IVisionService vision,
            IEntityLocator entityLocator, EnemyRouteSafety routeSafety, EnemyTargetRecorder recorder,
            EnemyTargetFinder targets)
        {
            _owner = owner;
            _teamPicture = teamPicture;
            _intel = intel;
            _vision = vision;
            _entityLocator = entityLocator;
            _routeSafety = routeSafety;
            _recorder = recorder;
            _targets = targets;
        }

        internal IEntity FleetTarget { get; set; }

        /// <summary>
        /// The nearest visible, safe known ship through <see cref="EnemyTargetCommitment"/> (P1, 2026-12-05): a valid
        /// <see cref="FleetTarget"/> stays for the minimum time and yields only past the switch margin.
        /// </summary>
        internal IEntity FindClosestKnownShip(Vector3 origin, float now)
        {
            IEntity closest = ScanKnownShips(origin, now, out float closestCost, out float previousCost,
                out EnemyTargetDropCause previousInvalid);
            // P3 (review 2026-12-06): a hunted ship of the largest known fleet that left vision is followed to the
            // fleet's last known center (HuntPoint), not swapped for another visible ship (invalid:notVisible
            // 192 / 47 / 181 times; the memory hunt ran once in three battles).
            if (previousInvalid == EnemyTargetDropCause.NotVisible && FleetTarget != null &&
                IsInRememberedFleet(FleetTarget, now))
            {
                closest = null;
                RecordHuntMemory(EnemyHuntMemoryOutcome.TargetLeftVision, now);
            }
            return _targets.Commit("hunt", _huntCommitment, closest, closestCost, FleetTarget, previousCost,
                previousInvalid, now);
        }

        /// <summary>The ship's last sighting stands in the remembered (out-of-vision) largest fleet.</summary>
        private bool IsInRememberedFleet(IEntity ship, float now)
        {
            if (!TryGetRememberedFleet(now, out HostileArmada fleet, out _))
            {
                return false;
            }

            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (sighting.EntityId == ship.Id)
                {
                    return IsFleetShip(fleet, ToVector(sighting.Position));
                }
            }

            return false;
        }

        /// <summary>One <c>huntMemory</c> row per change of the out-of-vision hunt's outcome (go or why not).</summary>
        internal void RecordHuntMemory(EnemyHuntMemoryOutcome outcome, float now) => _recorder.HuntMemory(outcome, now);

        /// <summary>
        /// The nearest visible, uncloaked known ship by <see cref="EnemyTargetFinder.GetTargetScore"/> (a cost: smaller
        /// is nearer). <paramref name="previousInvalid"/> is <see cref="EnemyTargetDropCause.Kept"/> while
        /// <see cref="FleetTarget"/> is visible and ion-safe, else why it is not.
        /// </summary>
        internal IEntity ScanKnownShips(Vector3 origin, float now, out float closestCost, out float previousCost,
            out EnemyTargetDropCause previousInvalid)
        {
            _teamPicture.EnsureRefreshed(now);
            IEntity closest = null;
            closestCost = float.MaxValue;
            previousCost = 0f;
            previousInvalid = FleetTarget == null ? EnemyTargetDropCause.None : EnemyTargetDropCause.Kept;
            bool previousSeen = false;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (!sighting.UnitTypeId.IsShip ||
                    _intel.GetConfidence(sighting, now) <= 0f ||
                    !_entityLocator.TryGetEntity(sighting.EntityId, out IEntity entity))
                {
                    continue;
                }

                bool isPrevious = ReferenceEquals(entity, FleetTarget);
                EnemyTargetDropCause invalid = entity.Status.IsDestroyed || !entity.Status.HasUnits
                    ? EnemyTargetDropCause.Destroyed
                    : entity.IsCloaked() ? EnemyTargetDropCause.Cloaked
                    : !_vision.IsVisible(_owner.Id, entity) ? EnemyTargetDropCause.NotVisible : EnemyTargetDropCause.Kept;
                Vector3 position = ToVector(sighting.Position);
                if (isPrevious)
                {
                    previousSeen = true;
                    previousInvalid = invalid != EnemyTargetDropCause.Kept ? invalid
                        : _routeSafety.AvoidsIonFight(position, EnemyTargetFinder.ShieldShare(sighting))
                            ? EnemyTargetDropCause.IonStorm
                        : EnemyTargetDropCause.Kept;
                }
                if (invalid != EnemyTargetDropCause.Kept)
                {
                    continue;
                }

                float cost = _targets.GetTargetScore(origin, position) * GetFleetFocusScale(position);
                if (isPrevious)
                {
                    previousCost = cost;
                }

                if (cost < closestCost)
                {
                    closest = entity;
                    closestCost = cost;
                }
            }

            if (FleetTarget != null && !previousSeen)
            {
                previousInvalid = _entityLocator.TryGetEntity(FleetTarget.Id, out IEntity live) &&
                    ReferenceEquals(live, FleetTarget) ? EnemyTargetDropCause.NoIntel : EnemyTargetDropCause.Removed;
            }

            return closest;
        }

        /// <summary>
        /// P3 step 1: the hunt is for the enemy fleet, not the nearest ship. A ship inside the team's largest known
        /// armada (most ships, within <see cref="HUNT_FLEET_RADIUS"/> of its center) costs <see cref="HUNT_FLEET_COST_SCALE"/>
        /// of its distance cost, so a fresh spawn or a lone scout nearer the group no longer wins the hunt.
        /// </summary>
        private float GetFleetFocusScale(Vector3 position)
        {
            HostileArmada largest = null;
            IReadOnlyList<HostileArmada> armadas = _teamPicture.Armadas;
            for (int i = 0; i < armadas.Count; i++)
            {
                if (largest == null || armadas[i].Ships > largest.Ships)
                {
                    largest = armadas[i];
                }
            }

            return IsFleetShip(largest, position) ? HUNT_FLEET_COST_SCALE : 1f;
        }

        /// <summary>The position stands in <paramref name="fleet"/>, a group of at least <see cref="HUNT_FLEET_MIN_SHIPS"/>.</summary>
        internal static bool IsFleetShip(HostileArmada fleet, Vector3 position) =>
            fleet != null && fleet.Ships >= HUNT_FLEET_MIN_SHIPS &&
            EnemyZoneGeometry.PlanarDistance(position, fleet.Center) <= HUNT_FLEET_RADIUS;

        /// <summary>
        /// P3: the team's largest known armada when none of its ships is visible now: the hunt goes to its last known
        /// center. <paramref name="confidence"/> is the mean intel confidence of the sightings there (0..1), so an old
        /// sighting rates weaker (P3 step 2).
        /// </summary>
        internal bool TryGetRememberedFleet(float now, out HostileArmada fleet, out float confidence)
        {
            fleet = null;
            confidence = 0f;
            IReadOnlyList<HostileArmada> armadas = _teamPicture.Armadas;
            for (int i = 0; i < armadas.Count; i++)
            {
                if (armadas[i].Ships >= HUNT_FLEET_MIN_SHIPS && !_emptyFleetIds.Contains(armadas[i].Id) &&
                    (fleet == null || armadas[i].Ships > fleet.Ships))
                {
                    fleet = armadas[i];
                }
            }

            if (fleet == null)
            {
                return false;
            }

            float sum = 0f;
            int count = 0;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (!sighting.UnitTypeId.IsShip || !IsFleetShip(fleet, ToVector(sighting.Position)))
                {
                    continue;
                }

                if (_entityLocator.TryGetEntity(sighting.EntityId, out IEntity entity) &&
                    _vision.IsVisible(_owner.Id, entity))
                {
                    // Seen again: the normal hunt takes it; a fleet dropped as empty counts again.
                    _emptyFleetIds.Remove(fleet.Id);
                    return false;
                }
                sum += _intel.GetConfidence(sighting, now);
                count++;
            }
            // P3: the team sees the last known center and none of the fleet's ships: it left; drop it instead of
            // sending the hunt to an empty point again.
            if (_vision.IsVisible(_owner.Id, fleet.Center))
            {
                _emptyFleetIds.Add(fleet.Id);
                return false;
            }
            if (count == 0)
            {
                return false;
            }

            confidence = sum / count;
            return confidence > 0f;
        }
    }
}
