using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using System;
using System.Collections.Generic;
using UnityEngine;
using GameEntity = EmpireAtWar.Battle.Entities.IEntity;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Per-builder state the context pieces read: the group's ships and forces, the local fight forces, where the
    /// last build stood, the W63 reach scratch and the collections the context lends until the next build.
    /// </summary>
    internal sealed class EnemyGroupForces
    {
        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly TeamAiPicture _teamPicture;
        private readonly HostileIntelModel _intel;
        private readonly EnemyNearbyForces _nearby;
        // ForceCompositionBuilder consumes these predicates synchronously.
        private readonly Predicate<GameEntity> _includeReachableOwn;
        private readonly Predicate<HostileSighting> _includeReachableHostile;
        private readonly List<ForceComposition> _forcePool = new List<ForceComposition>();
        private int _usedForces;
        private Vector3 _reachArea;
        private bool _reachUnlimited;

        public EnemyGroupForces(PlayerSlot owner, IPlayerRoster playerRoster, ForceCompositionBuilder forceBuilder,
            AiWorldSnapshot worldSnapshot, TeamAiPicture teamPicture, HostileIntelModel intel, EnemyNearbyForces nearby)
        {
            _owner = owner;
            _playerRoster = playerRoster;
            _forceBuilder = forceBuilder;
            _worldSnapshot = worldSnapshot;
            _teamPicture = teamPicture;
            _intel = intel;
            _nearby = nearby;
            AssessedForce = OwnForce;
            _includeReachableOwn = IncludeReachableOwn;
            _includeReachableHostile = IncludeReachableHostile;
        }

        internal List<IShipEntity> OwnShips { get; } = new List<IShipEntity>();
        internal HashSet<long> OwnShipIds { get; } = new HashSet<long>();
        /// <summary>The last build rated the given ships only, not every ship of the player.</summary>
        internal bool GroupScoped { get; set; }
        internal ForceComposition OwnForce { get; } = new ForceComposition();
        /// <summary>Summed price of <see cref="OwnForce"/> at the last Build: the reference that turns credits into strength (W63).</summary>
        internal float OwnForceValue { get; set; }
        internal ForceComposition OwnTeamForce { get; } = new ForceComposition();
        internal ForceComposition FocusTeamForce { get; } = new ForceComposition();
        internal ForceComposition LocalThreatForce { get; } = new ForceComposition();
        internal ForceComposition LocalOwnForce { get; } = new ForceComposition();
        /// <summary>Zones are rated for the force that would go: the main force counts allied strike strength.</summary>
        internal ForceComposition AssessedForce { get; set; }
        internal float IonRiskWeight { get; set; } = 1f;
        internal Vector3 Home { get; set; }
        internal Vector3 StrategicCenter { get; set; }
        /// <summary>Task groups share the commander's fleet-wide decision to leave the forward station.</summary>
        internal bool PreferStrategicObjectives { get; set; }
        // Hit-and-run queries read the last build: where its local fight was rated and which station it defends.
        internal Vector3 LocalOrigin { get; set; }
        internal GameEntity BuiltOwnBase { get; set; }

        // Set by the executor through the builder.
        internal string AssignedZoneId { get; set; }
        internal bool IsReserve { get; set; }
        internal IReadOnlyList<IShipEntity> CommittedBody { get; set; }
        internal Vector3? MainBodyPoint { get; set; }

        // W63 reach rating: what can be at the rated area within EnemyFleetRating.REACH_WINDOW_SECONDS.
        internal ForceComposition ReachOwnForce { get; } = new ForceComposition();
        internal ForceComposition ReachHostileForce { get; } = new ForceComposition();
        internal ForceComposition RatedOwnForce { get; } = new ForceComposition();
        internal ForceComposition RatedHostileForce { get; } = new ForceComposition();
        internal HashSet<long> ReachExcluded { get; } = new HashSet<long>();
        internal float OwnCredits { get; set; }
        internal float HostileIncomeCredits { get; set; }

        /// <summary>Why the capture objective was chosen or dropped; capture selection and route safety append to it.</summary>
        internal string CaptureReason { get; set; }

        // Lent by the context until the next Build.
        internal Dictionary<IShipEntity, GameEntity> Receivers { get; } = new Dictionary<IShipEntity, GameEntity>();
        internal Dictionary<IShipEntity, ForceComposition> ShipForces { get; } =
            new Dictionary<IShipEntity, ForceComposition>();
        internal Dictionary<GameEntity, ForceComposition> TargetForces { get; } =
            new Dictionary<GameEntity, ForceComposition>();

        internal void AppendCaptureReason(string reason)
        {
            if (CaptureReason.Length < 512) CaptureReason += " " + reason;
        }

        /// <summary>Clears the lent collections and returns every pooled force for reuse.</summary>
        internal void ResetLent()
        {
            Receivers.Clear();
            ShipForces.Clear();
            TargetForces.Clear();
            _usedForces = 0;
        }

        internal ForceComposition NextForce()
        {
            if (_usedForces == _forcePool.Count) _forcePool.Add(new ForceComposition());
            return _forcePool[_usedForces++];
        }

        internal void AddTargetForce(GameEntity target, float now)
        {
            if (target == null || TargetForces.ContainsKey(target)) return;
            Vector3 center = target.GetFacade<IEntityTransformFacade>().Transform.position;
            ForceComposition force = NextForce();
            _forceBuilder.BuildKnown(force, _intel, now, sighting =>
                sighting.EntityId != target.Id && _playerRoster.IsHostile(_owner.Id, sighting.Owner) &&
                PlanarDistance(center, ToVector(sighting.Position)) <= EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS);
            if (target.IsUnit()) _forceBuilder.AddUnit(force, target);
            // W62: an assaulted station fights back with its own weapons; its hull is rated as the target itself.
            else if (target.IsPlayerBase()) _forceBuilder.AddStationWeapons(force, target);
            TargetForces.Add(target, force);
        }

        /// <summary>
        /// W63 rating at <paramref name="area"/> on the fleet-advantage scale: see
        /// <see cref="EnemyStrategicContextBuilder.RateReachAt"/>.
        /// </summary>
        internal float RateReachAt(ForceComposition own, float ownValue, Vector3 area, bool withStructures)
        {
            CollectReach(own, area, false);
            if (withStructures)
            {
                EnemyZoneObjectiveCollector.AddAlliedArmedStructures(ReachOwnForce, _worldSnapshot, _playerRoster,
                    _forceBuilder, _owner.Id, area, EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS);
                _nearby.AddTeamStations(ReachOwnForce, area, EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS);
            }
            return EnemyFleetRating.Rate(ReachOwnForce, ReachHostileForce, own, ownValue, OwnCredits,
                HostileIncomeCredits, RatedOwnForce, RatedHostileForce);
        }

        /// <summary>
        /// W63: fills <see cref="ReachOwnForce"/> with <paramref name="group"/> and the team's other units that reach
        /// <paramref name="area"/> (within <see cref="EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS"/>) in the
        /// reach window, and <see cref="ReachHostileForce"/> with the known hostile units that reach it. Stations and
        /// platforms never move: they are no fleet. <see cref="ReachExcluded"/> holds the group's own ids. Unlimited:
        /// everything counts.
        /// </summary>
        internal void CollectReach(ForceComposition group, Vector3 area, bool unlimited)
        {
            _reachArea = area;
            _reachUnlimited = unlimited;
            ReachOwnForce.CopyFrom(group);
            _forceBuilder.AddReachable(ReachOwnForce, _includeReachableOwn, area,
                unlimited ? float.PositiveInfinity : EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS,
                EnemyFleetRating.REACH_WINDOW_SECONDS);
            _teamPicture.BuildKnownFromConfident(ReachHostileForce, _includeReachableHostile);
        }

        private bool IncludeReachableOwn(GameEntity entity) =>
            _playerRoster.IsAllied(_owner.Id, entity.Owner) && !ReachExcluded.Contains(entity.Id);

        private bool IncludeReachableHostile(HostileSighting sighting)
        {
            if (!_playerRoster.IsHostile(_owner.Id, sighting.Owner)) return false;
            if (_reachUnlimited) return true;
            return CombatMatchup.CanReach(PlanarDistance(ToVector(sighting.Position), _reachArea),
                EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS, _forceBuilder.GetProfile(sighting.UnitTypeId).Speed,
                EnemyFleetRating.REACH_WINDOW_SECONDS);
        }

        // W7: copy of EnemyStrategicContextBuilder.PlanarDistance.
        private static float PlanarDistance(Vector3 a, Vector3 b)
        {
            Vector3 offset = a - b;
            offset.y = 0f;
            return offset.magnitude;
        }
    }
}
