using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// This AI's own base and home: the primary station it defends (the tracked or most damaged one first), the point it
    /// gathers at, and how many stations it still owns. One per context builder.
    /// </summary>
    internal sealed class EnemyHomeFinder
    {
        private const float STATION_DAMAGED_FRACTION = 0.98f;

        private readonly PlayerSlot _owner;
        private readonly IProductionAccess _productionAccess;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly IReinforcementZonesSystem _reinforcementZonesSystem;
        private readonly EnemyTargetFinder _targets;

        public EnemyHomeFinder(PlayerSlot owner, IProductionAccess productionAccess, AiWorldSnapshot worldSnapshot,
            EnemyStationPressureTracker stationPressure, IReinforcementZonesSystem reinforcementZonesSystem,
            EnemyTargetFinder targets)
        {
            _owner = owner;
            _productionAccess = productionAccess;
            _worldSnapshot = worldSnapshot;
            _stationPressure = stationPressure;
            _reinforcementZonesSystem = reinforcementZonesSystem;
            _targets = targets;
        }

        /// <summary>Living stations this AI owns.</summary>
        public int CountOwnStations()
        {
            int count = 0;
            foreach (AiWorldSnapshot.Entry station in _worldSnapshot.Bases)
            {
                if (station.Owner == _owner.Id)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>Where this AI gathers: its primary station, else a station it still owns, else its home zone.</summary>
        public Vector3 GetHome(Vector3 fallback)
        {
            IEntity ownBase = FindOwnBase(fallback);
            return ownBase != null ? ownBase.GetFacade<IEntityTransformFacade>().Transform.position :
                GetHomeWithoutStation(fallback);
        }

        /// <summary>A station this AI still owns, else its default zone center, else <paramref name="fallback"/>.</summary>
        public Vector3 GetHomeWithoutStation(Vector3 fallback)
        {
            foreach (AiWorldSnapshot.Entry station in _worldSnapshot.Bases)
            {
                if (station.Owner == _owner.Id)
                {
                    return station.Position;
                }
            }

            return _reinforcementZonesSystem.TryGetDefaultZoneCenter(_owner.Id, out Vector3 zone) ? zone : fallback;
        }

        /// <summary>
        /// The primary station of the production host: the one under pressure, else the most damaged, else the one
        /// nearest <paramref name="origin"/>; null when none stands.
        /// </summary>
        public IEntity FindOwnBase(Vector3 origin)
        {
            PlayerId productionHost = _productionAccess.ProductionHost;
            // A station already under pressure stays tracked until it is quiet or lost; the tracker resets per station.
            IEntity tracked = null;
            IEntity mostDamaged = null;
            float lowestFraction = STATION_DAMAGED_FRACTION;
            IReadOnlyList<AiWorldSnapshot.Entry> all = _worldSnapshot.AllLiving;
            for (int i = 0; i < all.Count; i++)
            {
                AiWorldSnapshot.Entry entry = all[i];
                if (!entry.HasUnits || entry.Entity.Status.IsDestroyed || entry.Owner != productionHost ||
                    !IsPrimaryStation(entry.Entity))
                {
                    continue;
                }

                if (_stationPressure.HasPressure && entry.Id == _stationPressure.StationId)
                {
                    tracked = entry.Entity;
                }

                float maximum = entry.Entity.GetFacade<IStationDurabilityFacade>().MaximumDurability;
                float fraction = maximum > 0f
                    ? (entry.Entity.Health().Hull + entry.Entity.Health().Shields) / maximum : 1f;
                if (fraction >= lowestFraction)
                {
                    continue;
                }

                lowestFraction = fraction;
                mostDamaged = entry.Entity;
            }
            if (tracked != null)
            {
                return tracked;
            }

            return mostDamaged ?? _targets.FindClosestEntity(IsPrimaryStation, owner => owner == productionHost, origin);
        }

        private static bool IsPrimaryStation(IEntity entity) =>
            entity.IsPlayerBase() && !entity.TryGetFacade(out ISecondStationFacade _);
    }
}
