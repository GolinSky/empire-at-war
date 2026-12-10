using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Target picks for one context builder: last-stand target, assault target, station attacker and the focus enemy;
    /// the local threat (<see cref="EnemyLocalThreatPicker"/>), the fleet hunt (<see cref="EnemyFleetHunt"/>) and the
    /// raid target (<see cref="EnemyRaidTargetPicker"/>) live with their pickers and are reached through this class.
    /// Shared by every pick: near a hostile base, target score and <see cref="Commit"/>.
    /// </summary>
    internal sealed class EnemyTargetFinder
    {
        private const float LOCAL_ENGAGEMENT_RADIUS = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;
        private const float BASE_EXCLUSION_MARGIN = 900f;

        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly TeamAiPicture _teamPicture;
        private readonly HostileIntelModel _intel;
        private readonly IVisionService _vision;
        private readonly IEntityLocator _entityLocator;
        private readonly EnemyGroupForces _group;
        private readonly EnemyRouteSafety _routeSafety;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly EnemyTargetRecorder _recorder;
        private readonly EnemyLocalThreatPicker _local;
        private readonly EnemyFleetHunt _hunt;
        private readonly EnemyRaidTargetPicker _raid;
        private readonly EnemyTargetCommitment _lastStandCommitment = new EnemyTargetCommitment();
        private readonly EnemyTargetCommitment _assaultCommitment = new EnemyTargetCommitment();
        // The ship last picked by FindLastStandTarget / FindAssaultTarget, kept by its commitment.
        private IEntity _lastStandShip;
        private IEntity _assaultShip;

        public EnemyTargetFinder(PlayerSlot owner, IPlayerRoster playerRoster, AiWorldSnapshot worldSnapshot,
            TeamAiPicture teamPicture, HostileIntelModel intel, IVisionService vision, IEntityLocator entityLocator,
            EnemyGroupForces group, EnemyRouteSafety routeSafety, ForceCompositionBuilder forceBuilder)
        {
            _forceBuilder = forceBuilder;
            _owner = owner;
            _playerRoster = playerRoster;
            _worldSnapshot = worldSnapshot;
            _teamPicture = teamPicture;
            _intel = intel;
            _vision = vision;
            _entityLocator = entityLocator;
            _group = group;
            _routeSafety = routeSafety;
            _recorder = new EnemyTargetRecorder(owner, group);
            _local = new EnemyLocalThreatPicker(owner, playerRoster, intel, vision, entityLocator, group, routeSafety,
                forceBuilder, _recorder, this);
            _hunt = new EnemyFleetHunt(owner, teamPicture, intel, vision, entityLocator, routeSafety, _recorder, this);
            _raid = new EnemyRaidTargetPicker(owner, playerRoster, worldSnapshot, teamPicture, intel, vision,
                routeSafety, this);
            IsNearHostileBaseCheck = IsNearHostileBase;
        }

        // Targets stay picked while still valid: a new pick re-orders every committed ship, and each order makes
        // the ship's weapons re-sort their candidates. Each lives with its picker.
        internal IEntity LocalThreat
        {
            get => _local.LocalThreat;
            set => _local.LocalThreat = value;
        }

        /// <inheritdoc cref="EnemyLocalThreatPicker.FocusQueue"/>
        internal IReadOnlyList<IEntity> LocalFocusQueue => _local.FocusQueue;

        internal IEntity RaidTarget
        {
            get => _raid.RaidTarget;
            set => _raid.RaidTarget = value;
        }

        internal IEntity FleetTarget
        {
            get => _hunt.FleetTarget;
            set => _hunt.FleetTarget = value;
        }

        /// <inheritdoc cref="EnemyLocalThreatPicker.SiegeFight"/>
        internal bool SiegeFight
        {
            get => _local.SiegeFight;
            set => _local.SiegeFight = value;
        }

        /// <summary>Cached <see cref="IsNearHostileBase"/> for the zone collector.</summary>
        internal Func<Vector3, bool> IsNearHostileBaseCheck { get; }

        /// <summary>
        /// The closest visible hostile within <see cref="LOCAL_ENGAGEMENT_RADIUS"/>; ships win over squadrons.
        /// The previous pick stays while visible in range and no ship replaces a squadron pick.
        /// </summary>
        internal IEntity FindLocalThreat(Vector3 origin, float now) => _local.FindLocalThreat(origin, now);

        /// <summary>
        /// The weakest visible hostile ship the group can destroy, kept through its commitment; else the nearest visible
        /// hostile mine in reach.
        /// </summary>
        internal IEntity FindLastStandTarget(Vector3 origin, float now)
        {
            IEntity weakest = null;
            float durability = float.PositiveInfinity;
            float previousDurability = 0f;
            EnemyTargetDropCause previousInvalid = _lastStandShip == null ? EnemyTargetDropCause.None : EnemyTargetDropCause.Removed;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsHostile(_owner.Id, sighting.Owner) ||
                    _intel.GetConfidence(sighting, now) <= 0f ||
                    EnemyZoneGeometry.PlanarDistance(origin, ToVector(sighting.Position)) > LOCAL_ENGAGEMENT_RADIUS ||
                    !_entityLocator.TryGetEntity(sighting.EntityId, out IEntity entity) ||
                    entity.Status.IsDestroyed || entity.IsCloaked() || !_vision.IsVisible(_owner.Id, entity))
                {
                    continue;
                }

                IHealthModelObserver health = entity.Health();
                float remaining = health.Hull + health.Shields;
                if (CombatMatchup.TimeToDestroyTarget(_group.LocalOwnForce, health.ShipClass, health.Hull, health.Shields,
                        null) >= CombatMatchup.MAX_TIME)
                {
                    continue;
                }

                if (ReferenceEquals(entity, _lastStandShip))
                {
                    previousInvalid = EnemyTargetDropCause.Kept;
                    previousDurability = remaining;
                }
                if (remaining >= durability)
                {
                    continue;
                }

                durability = remaining;
                weakest = entity;
            }
            // P1c: the weakest ship changes as damage lands; through EnemyTargetCommitment the focus stays on one
            // ship until it dies or another is clearly weaker (battle 145834: losing fights retargeted every cycle).
            _lastStandShip = Commit("lastStand", _lastStandCommitment, weakest, durability, _lastStandShip,
                previousDurability, previousInvalid, now);
            if (_lastStandShip != null)
            {
                return _lastStandShip;
            }

            IEntity mine = null;
            float distance = LOCAL_ENGAGEMENT_RADIUS;
            foreach (AiWorldSnapshot.Entry entry in _worldSnapshot.RaidStructures)
            {
                if (!entry.IsMiningFacility || !_playerRoster.IsHostile(_owner.Id, entry.Owner) ||
                    entry.Entity.Status.IsDestroyed || !_vision.IsVisible(_owner.Id, entry.Entity))
                {
                    continue;
                }

                float candidate = EnemyZoneGeometry.PlanarDistance(origin, entry.Position);
                if (candidate > distance)
                {
                    continue;
                }

                distance = candidate;
                mine = entry.Entity;
            }
            return mine;
        }

        /// <summary>
        /// The closest visible hostile structure (not a base), with no known hostile ship within
        /// <see cref="LOCAL_ENGAGEMENT_RADIUS"/> of it.
        /// </summary>
        internal IEntity FindRaidTarget(Vector3 origin, float now) => _raid.FindRaidTarget(origin, now);

        /// <summary>
        /// Picks between <paramref name="current"/> and <paramref name="candidate"/> by <paramref name="commitment"/>
        /// and records an <c>objectiveSwitch</c> row when the pick changes (P0/P1, 2026-12-05). Costs are squared
        /// distances (smaller is better); <see cref="EnemyTargetCommitment"/> takes utilities, so they are negated.
        /// <paramref name="currentInvalid"/> is <see cref="EnemyTargetDropCause.Kept"/> while <paramref name="current"/> may be kept.
        /// </summary>
        internal IEntity Commit(string domain, EnemyTargetCommitment commitment, IEntity candidate,
            float candidateCost, IEntity current, float currentCost, EnemyTargetDropCause currentInvalid, float now)
        {
            bool currentValid = currentInvalid == EnemyTargetDropCause.Kept;
            string currentId = current == null ? null : current.Id.ToString(CultureInfo.InvariantCulture);
            string selected = commitment.Select(
                candidate == null ? null : candidate.Id.ToString(CultureInfo.InvariantCulture), -candidateCost,
                currentId, current == null ? 0f : -currentCost, currentValid, now,
                EnemyTargetDropCauseLabels.ToLabel(currentInvalid));
            if (commitment.Changed)
            {
                _recorder.TargetSwitch(domain, commitment, selected);
            }
            // An invalid current target with the same id (a replaced entity) still yields the live candidate.
            return currentValid && selected == currentId ? current : candidate;
        }

        /// <summary>
        /// The team's shared focus while it keeps a living station; otherwise the hostile player whose living station
        /// is closest to <paramref name="home"/>; once every hostile station is gone, the owner of the closest hostile ship.
        /// </summary>
        internal PlayerId FindFocusEnemy(Vector3 home)
        {
            PlayerId self = _owner.Id;
            IEntity closestStation = FindClosestEntity(SpaceStationRoles.IsPlayerBase,
                owner => _playerRoster.IsHostile(self, owner),
                home);
            PlayerId focus;
            if (closestStation == null)
            {
                // Not FindClosestKnownShip: this read from home must not move the hunt commitment.
                IEntity closestShip = _hunt.ScanKnownShips(home, BattleClock.CurrentElapsed, out _, out _,
                    out EnemyTargetDropCause fleetTargetInvalid);
                if (fleetTargetInvalid == EnemyTargetDropCause.Kept)
                {
                    closestShip = FleetTarget;
                }

                focus = closestShip != null ? closestShip.Owner : PlayerId.None;
            }
            else
            {
                // Allies keep the team's focus while that enemy still has a living station.
                PlayerId shared = _teamPicture.Cooperation.FocusEnemy;
                if (!shared.IsNone && shared != closestStation.Owner && _playerRoster.IsHostile(self, shared) &&
                    FindClosestEntity(SpaceStationRoles.IsPlayerBase, owner => owner == shared, home) != null)
                {
                    return shared;
                }

                focus = closestStation.Owner;
            }

            _teamPicture.Cooperation.FocusEnemy = focus;
            return focus;
        }

        /// <summary>
        /// The nearest visible, safe known ship through <see cref="EnemyTargetCommitment"/> (P1, 2026-12-05): a valid
        /// <see cref="FleetTarget"/> stays for the minimum time and yields only past the switch margin.
        /// </summary>
        internal IEntity FindClosestKnownShip(Vector3 origin, float now) => _hunt.FindClosestKnownShip(origin, now);

        /// <summary>One <c>huntMemory</c> row per change of the out-of-vision hunt's outcome (go or why not).</summary>
        internal void RecordHuntMemory(EnemyHuntMemoryOutcome outcome, float now) => _hunt.RecordHuntMemory(outcome, now);

        internal int CountKnownShips(PlayerId focusEnemy, float now)
        {
            int count = 0;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (sighting.UnitTypeId.IsShip &&
                    focusEnemy != PlayerId.None &&
                    _playerRoster.IsAllied(focusEnemy, sighting.Owner) &&
                    _intel.GetConfidence(sighting, now) > 0f)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// S1a / S1b assault target order: a hostile ship fighting near the fleet and no farther from the station than the
        /// fleet (on the way or at the base), else the
        /// known hostile ship inside <see cref="BASE_EXCLUSION_MARGIN"/> of <paramref name="station"/> nearest the fleet,
        /// else the visible armed platform there nearest the fleet, else the station.
        /// </summary>
        internal IEntity FindAssaultTarget(IEntity station, Vector3 origin, float now)
        {
            Vector3 stationPosition = station.GetFacade<IEntityTransformFacade>().Transform.position;
            // N2: only a fight on the way: a threat farther from the station than the fleet pinned an ally
            // assault at another base for minutes (2026-11-26).
            if (LocalThreat != null && LocalThreat.TryGetFacade(out IUnitTypeFacade threatType) &&
                threatType.UnitTypeId.IsShip &&
                EnemyZoneGeometry.PlanarDistance(LocalThreat.GetFacade<IEntityTransformFacade>().Transform.position, stationPosition) <=
                EnemyZoneGeometry.PlanarDistance(origin, stationPosition))
            {
                return LocalThreat;
            }

            IEntity best = null;
            float bestDistance = float.PositiveInfinity;
            float previousDistance = 0f;
            EnemyTargetDropCause previousInvalid = _assaultShip == null ? EnemyTargetDropCause.None : EnemyTargetDropCause.Removed;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                Vector3 position = ToVector(sighting.Position);
                if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsHostile(_owner.Id, sighting.Owner) ||
                    EnemyZoneGeometry.PlanarDistance(position, stationPosition) > BASE_EXCLUSION_MARGIN ||
                    _intel.GetConfidence(sighting, now) <= 0f ||
                    !_entityLocator.TryGetEntity(sighting.EntityId, out IEntity entity) ||
                    entity.Status.IsDestroyed || entity.IsCloaked())
                {
                    continue;
                }
                // User 2026-12-07: a siege focuses its heavy ships and artillery first; distance divides by the weight².
                float weight = GetSiegeWeight(_forceBuilder.GetProfile(sighting.UnitTypeId));
                float distance = EnemyZoneGeometry.PlanarDistance(origin, position) / (weight * weight);
                if (ReferenceEquals(entity, _assaultShip))
                {
                    previousInvalid = EnemyTargetDropCause.Kept;
                    previousDistance = distance;
                }
                if (distance >= bestDistance)
                {
                    continue;
                }

                best = entity;
                bestDistance = distance;
            }
            // P1c: the nearest defender changes as the fleet moves; through EnemyTargetCommitment the strike keeps one
            // defender until it dies or leaves, or another is clearly nearer (battle 145834: 26 group retargets).
            _assaultShip = Commit("assault", _assaultCommitment, best, bestDistance, _assaultShip, previousDistance,
                previousInvalid, now);
            if (_assaultShip != null)
            {
                return _assaultShip;
            }

            IReadOnlyList<AiWorldSnapshot.Entry> structures = _worldSnapshot.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = structures[i];
                if (!_playerRoster.IsHostile(_owner.Id, entry.Owner) || entry.Entity.Status.IsDestroyed ||
                    EnemyZoneGeometry.PlanarDistance(entry.Position, stationPosition) > BASE_EXCLUSION_MARGIN ||
                    !entry.Entity.TryGetFacade(out IStructureKindFacade structure) ||
                    structure.Kind != StructureKind.DefendPlatform || !_vision.IsVisible(_owner.Id, entry.Entity))
                {
                    continue;
                }

                float distance = EnemyZoneGeometry.PlanarDistance(origin, entry.Position);
                if (distance >= bestDistance)
                {
                    continue;
                }

                best = entry.Entity;
                bestDistance = distance;
            }
            return best ?? station;
        }

        /// <summary>The known, visible hostile ship within <see cref="LOCAL_ENGAGEMENT_RADIUS"/> of the station nearest it.</summary>
        internal IEntity FindStationAttacker(Vector3 station, float now, out float distance)
        {
            IEntity nearest = null;
            distance = float.PositiveInfinity;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsHostile(_owner.Id, sighting.Owner) ||
                    _intel.GetConfidence(sighting, now) <= 0f)
                {
                    continue;
                }

                float candidate = EnemyZoneGeometry.PlanarDistance(station, ToVector(sighting.Position));
                if (candidate > LOCAL_ENGAGEMENT_RADIUS || candidate >= distance ||
                    !_entityLocator.TryGetEntity(sighting.EntityId, out IEntity entity) ||
                    entity.Status.IsDestroyed || entity.IsCloaked() || !_vision.IsVisible(_owner.Id, entity))
                {
                    continue;
                }

                nearest = entity;
                distance = candidate;
            }
            return nearest;
        }

        internal bool IsNearHostileBase(Vector3 position)
        {
            // Indexed: foreach over IReadOnlyList boxes an enumerator, and this runs per candidate point.
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                if (_playerRoster.IsHostile(_owner.Id, bases[i].Owner) &&
                    EnemyZoneGeometry.PlanarDistance(position, bases[i].Position) <= BASE_EXCLUSION_MARGIN)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// H1: <paramref name="position"/> lies inside <paramref name="station"/>'s gun reach
        /// (<see cref="EnemyTeamAssaultStaging.GetStationReach"/>), at least the <see cref="IsNearHostileBase"/> margin;
        /// false without a station. Battle 20261210_175810: 49 of 92 must-spend hunt points lay 1,000–1,500 from a
        /// station, outside the 900 margin but under a level-5 station's guns (reach about 1,240).
        /// </summary>
        internal bool IsNearBase(Vector3 position, IEntity station)
        {
            if (station == null)
            {
                return false;
            }

            Vector3 stationPosition = station.GetFacade<IEntityTransformFacade>().Transform.position;
            return EnemyZoneGeometry.PlanarDistance(position, stationPosition) <= Mathf.Max(BASE_EXCLUSION_MARGIN,
                EnemyTeamAssaultStaging.GetStationReach(station, stationPosition));
        }

        internal IEntity FindClosestEntity(Predicate<IEntity> hasRole, Predicate<PlayerId> includeOwner, Vector3 origin)
        {
            IEntity closest = null;
            float closestDistance = float.MaxValue;
            IReadOnlyList<AiWorldSnapshot.Entry> all = _worldSnapshot.AllLiving;
            for (int i = 0; i < all.Count; i++)
            {
                AiWorldSnapshot.Entry entry = all[i];
                if (!entry.HasUnits || entry.Entity.Status.IsDestroyed ||
                    !includeOwner(entry.Owner) || !hasRole(entry.Entity))
                {
                    continue;
                }

                float distance = (entry.Position - origin).sqrMagnitude;
                if (distance < closestDistance)
                {
                    closest = entry.Entity;
                    closestDistance = distance;
                }
            }
            return closest;
        }

        /// <summary>Squared distance, raised by the ion-storm risk at <paramref name="position"/> (a cost: smaller is nearer).</summary>
        internal float GetTargetScore(Vector3 origin, Vector3 position)
        {
            return (position - origin).sqrMagnitude * (1f + _group.IonRiskWeight * _routeSafety.GetIonRisk(position));
        }

        /// <summary>
        /// User 2026-12-07: in a siege focus fire goes to dreadnoughts, battlecruisers, capitals and artillery first.
        /// </summary>
        internal static float GetSiegeWeight(UnitCombatProfile profile)
        {
            float weight = profile.ShipClass switch
            {
                ShipClass.Dreadnought => 3f,
                ShipClass.BattleCruiser => 2.5f,
                ShipClass.Capital => 2f,
                ShipClass.HeavyCruiser => 1.5f,
                _ => 1f
            };
            return (profile.Roles & UnitRole.Artillery) != 0 ? weight * 1.5f : weight;
        }

        internal static float ShieldShare(HostileSighting sighting)
        {
            float durability = sighting.Hull + sighting.Shields;
            return durability > 0f ? sighting.Shields / durability : 0f;
        }

        /// <inheritdoc cref="EnemyFleetHunt.TryGetRememberedFleet"/>
        internal bool TryGetRememberedFleet(float now, out HostileArmada fleet, out float confidence) =>
            _hunt.TryGetRememberedFleet(now, out fleet, out confidence);
    }
}
