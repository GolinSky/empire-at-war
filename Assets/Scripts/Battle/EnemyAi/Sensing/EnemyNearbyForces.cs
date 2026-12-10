using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Own and known hostile forces around a point for one context builder: units, armed structures, stations and
    /// repairers. An instance: its cached predicate reads the center scratch below.
    /// </summary>
    internal sealed class EnemyNearbyForces
    {
        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly TeamAiPicture _teamPicture;
        private readonly IVisionService _vision;
        private readonly HostileIntelModel _intel;
        // ForceCompositionBuilder consumes this predicate synchronously.
        private readonly Predicate<IEntity> _includeNearbyOwn;
        private Vector3 _nearbyCenter;
        private float _nearbyRadiusSquared;

        public EnemyNearbyForces(PlayerSlot owner, IPlayerRoster playerRoster, ForceCompositionBuilder forceBuilder,
            AiWorldSnapshot worldSnapshot, TeamAiPicture teamPicture, IVisionService vision, HostileIntelModel intel)
        {
            _owner = owner;
            _playerRoster = playerRoster;
            _forceBuilder = forceBuilder;
            _worldSnapshot = worldSnapshot;
            _teamPicture = teamPicture;
            _vision = vision;
            _intel = intel;
            _includeNearbyOwn = IncludeNearbyOwn;
        }

        /// <summary>
        /// Allied ships, squadrons, armed structures and stations within <paramref name="radius"/> of
        /// <paramref name="center"/> (ground plane), healed by the allied repairers covering the center.
        /// </summary>
        internal void BuildOwnNear(ForceComposition force, Vector3 center, float radius)
        {
            _nearbyCenter = center;
            _nearbyRadiusSquared = radius * radius;
            _forceBuilder.Build(force, _includeNearbyOwn);
            EnemyStructureScan.AddAlliedArmedStructures(force, _worldSnapshot, _playerRoster, _forceBuilder,
                _owner.Id, center, radius);
            AddTeamStations(force, center, radius);
            EnemyStructureScan.AddAlliedRepairSources(force, _worldSnapshot, _playerRoster, _owner.Id, center);
        }

        /// <summary>
        /// Known hostile ships, squadrons, armed structures and stations within <paramref name="radius"/> of
        /// <paramref name="center"/> (ground plane), healed by the known hostile repairers covering the center. Without
        /// the structures a fight under hostile platforms reads as even.
        /// </summary>
        internal void BuildHostilesNear(ForceComposition force, Vector3 center, float radius)
        {
            float radiusSquared = radius * radius;
            _teamPicture.BuildKnownFromConfident(force, sighting =>
            {
                Vector3 offset = ToVector(sighting.Position) - center;
                offset.y = 0f;
                return offset.sqrMagnitude <= radiusSquared;
            });
            EnemyStructureScan.AddArmedStructures(force, _worldSnapshot, _playerRoster, _vision, _forceBuilder,
                _intel, _owner.Id, center, radius);
            AddHostileStations(force, center, radius);
            EnemyStructureScan.AddHostileRepairSources(force, _worldSnapshot, _playerRoster, _vision, _intel,
                _owner.Id, center);
        }

        /// <summary>
        /// W62: the team's stations within <paramref name="radius"/> fight in a local fight there; each one's durability
        /// counts up to what <paramref name="force"/> already holds.
        /// </summary>
        internal void AddTeamStations(ForceComposition force, Vector3 center, float radius)
        {
            // Battle 20261207_125225: a level-5 station (1.3M hull + 0.9M shields) rated 8 defenders 1.7–2.0× against
            // 38 attackers, who killed ~55 defenders before the station. Attackers kill the fleet first: a station's
            // guns count in full, its hull and shields only up to the ships' and platforms' own durability there.
            float maxDurability = force.Durability;
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                AiWorldSnapshot.Entry station = bases[i];
                if (_playerRoster.IsAllied(_owner.Id, station.Owner) && !station.Entity.Status.IsDestroyed &&
                    EnemyZoneGeometry.PlanarDistance(station.Position, center) <= radius)
                {
                    _forceBuilder.AddStation(force, station.Entity, maxDurability);
                }
            }
        }

        /// <summary>
        /// W62: known hostile stations within <paramref name="radius"/> fight in a local fight there. A station seen
        /// once stays known while it stands, like a platform. The base-defense ratings use
        /// <see cref="AddStandingHostileBases"/> instead.
        /// </summary>
        internal void AddHostileStations(ForceComposition force, Vector3 center, float radius)
        {
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                AiWorldSnapshot.Entry station = bases[i];
                if (!_playerRoster.IsHostile(_owner.Id, station.Owner) || station.Entity.Status.IsDestroyed ||
                    EnemyZoneGeometry.PlanarDistance(station.Position, center) > radius)
                {
                    continue;
                }

                if (_vision.IsVisible(_owner.Id, station.Entity))
                {
                    _intel.RememberStructure(station.Id);
                }
                else if (!_intel.IsStructureKnown(station.Id))
                {
                    continue;
                }

                _forceBuilder.AddStation(force, station.Entity);
            }
        }

        /// <summary>
        /// H2: every standing hostile player base within <paramref name="radius"/>, seen or not, for the base-defense
        /// ratings (assault, intercept). The AI is given the base as its assault target and knows where it stands; battle
        /// 20261210_171153 rated a never-seen 4.2M station <c>assaultRaw</c> 24–58 while it skipped it.
        /// H3: <paramref name="byStationReach"/> widens the radius to each station's own reach
        /// (<see cref="EnemyTeamAssaultStaging.GetStationReach"/>) where that is larger.
        /// </summary>
        internal void AddStandingHostileBases(ForceComposition force, Vector3 center, float radius, bool byStationReach)
        {
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                AiWorldSnapshot.Entry station = bases[i];
                if (!_playerRoster.IsHostile(_owner.Id, station.Owner) || station.Entity.Status.IsDestroyed)
                {
                    continue;
                }

                float reach = byStationReach
                    ? Mathf.Max(radius, EnemyTeamAssaultStaging.GetStationReach(station.Entity, station.Position))
                    : radius;
                if (EnemyZoneGeometry.PlanarDistance(station.Position, center) <= reach)
                {
                    _forceBuilder.AddStation(force, station.Entity);
                }
            }
        }

        private bool IncludeNearbyOwn(IEntity entity)
        {
            if (!_playerRoster.IsAllied(_owner.Id, entity.Owner))
            {
                return false;
            }

            Vector3 offset = entity.GetFacade<IEntityTransformFacade>().Transform.position - _nearbyCenter;
            offset.y = 0f;
            return offset.sqrMagnitude <= _nearbyRadiusSquared;
        }

    }
}
