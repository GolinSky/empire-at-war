using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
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
    /// Own and known hostile forces around a point for one context builder: units, armed structures, stations and
    /// repairers. An instance: its cached predicate reads the centre scratch below.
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
        private readonly Predicate<GameEntity> _includeNearbyOwn;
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
        /// <paramref name="center"/> (ground plane), healed by the allied repairers covering the centre.
        /// </summary>
        internal void BuildOwnNear(ForceComposition force, Vector3 center, float radius)
        {
            _nearbyCenter = center;
            _nearbyRadiusSquared = radius * radius;
            _forceBuilder.Build(force, _includeNearbyOwn);
            EnemyZoneObjectiveCollector.AddAlliedArmedStructures(force, _worldSnapshot, _playerRoster, _forceBuilder,
                _owner.Id, center, radius);
            AddTeamStations(force, center, radius);
            EnemyZoneObjectiveCollector.AddAlliedRepairSources(force, _worldSnapshot, _playerRoster, _owner.Id, center);
        }

        /// <summary>
        /// Known hostile ships, squadrons, armed structures and stations within <paramref name="radius"/> of
        /// <paramref name="center"/> (ground plane), healed by the known hostile repairers covering the centre. Without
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
            EnemyZoneObjectiveCollector.AddArmedStructures(force, _worldSnapshot, _playerRoster, _vision, _forceBuilder,
                _intel, _owner.Id, center, radius);
            AddHostileStations(force, center, radius);
            EnemyZoneObjectiveCollector.AddHostileRepairSources(force, _worldSnapshot, _playerRoster, _vision, _intel,
                _owner.Id, center);
        }

        /// <summary>W62: the team's stations within <paramref name="radius"/> fight in a local fight there.</summary>
        internal void AddTeamStations(ForceComposition force, Vector3 center, float radius)
        {
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                AiWorldSnapshot.Entry station = bases[i];
                if (_playerRoster.IsAllied(_owner.Id, station.Owner) && !station.Entity.Status.IsDestroyed &&
                    PlanarDistance(station.Position, center) <= radius) _forceBuilder.AddStation(force, station.Entity);
            }
        }

        /// <summary>
        /// W62: known hostile stations within <paramref name="radius"/> fight in a local fight there. A station seen
        /// once stays known while it stands, like a platform.
        /// </summary>
        internal void AddHostileStations(ForceComposition force, Vector3 center, float radius)
        {
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                AiWorldSnapshot.Entry station = bases[i];
                if (!_playerRoster.IsHostile(_owner.Id, station.Owner) || station.Entity.Status.IsDestroyed ||
                    PlanarDistance(station.Position, center) > radius) continue;
                if (_vision.IsVisible(_owner.Id, station.Entity)) _intel.RememberStructure(station.Id);
                else if (!_intel.IsStructureKnown(station.Id)) continue;
                _forceBuilder.AddStation(force, station.Entity);
            }
        }

        private bool IncludeNearbyOwn(GameEntity entity)
        {
            if (!_playerRoster.IsAllied(_owner.Id, entity.Owner)) return false;
            Vector3 offset = entity.GetFacade<IEntityTransformFacade>().Transform.position - _nearbyCenter;
            offset.y = 0f;
            return offset.sqrMagnitude <= _nearbyRadiusSquared;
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
