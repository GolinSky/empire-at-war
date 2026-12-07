using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using System.Collections.Generic;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// G3 scuttle: picks a ship with every engine destroyed that <see cref="EnemyScuttleRule"/> lets the AI destroy, so
    /// its population lands a working ship while the station is pressed or finished ships wait for room.
    /// </summary>
    internal sealed class EnemyScuttlePicker
    {
        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly IEntityLocator _entityLocator;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly HostileIntelModel _intel;
        private readonly IEnemyEconomyObserver _faction;
        private readonly EnemyStationPressureTracker _stationPressure;

        public EnemyScuttlePicker(PlayerSlot owner, IPlayerRoster playerRoster, IEntityLocator entityLocator,
            AiWorldSnapshot worldSnapshot, HostileIntelModel intel, IEnemyEconomyObserver faction,
            EnemyStationPressureTracker stationPressure)
        {
            _owner = owner;
            _playerRoster = playerRoster;
            _entityLocator = entityLocator;
            _worldSnapshot = worldSnapshot;
            _intel = intel;
            _faction = faction;
            _stationPressure = stationPressure;
        }

        /// <summary>
        /// G3 scuttle: the first of <paramref name="ships"/> that <see cref="EnemyScuttleRule"/> allows to destroy, so its
        /// population lands a working ship; false when none.
        /// </summary>
        public bool TryFindScuttleShip(IReadOnlyList<IShipEntity> ships, out IEntity scuttled)
        {
            scuttled = null;
            bool populationNeeded = _stationPressure.HasPressure || _faction.ReserveReadyCapacity > 0;
            if (!populationNeeded)
            {
                return false;
            }

            float now = BattleClock.CurrentElapsed;
            for (int i = 0; i < ships.Count; i++)
            {
                if (!_entityLocator.TryGetEntity(ships[i].EntityId, out IEntity ship) ||
                    ship.Status.IsDestroyed || !ship.TryGetFacade(out IUnitTypeFacade type) ||
                    !type.UnitTypeId.IsShip ||
                    !_faction.ShipFactionData.TryGetValue(type.UnitTypeId.ShipType, out FactionData data))
                {
                    continue;
                }

                IHardPointTarget[] engines = ship.Health().GetShipUnits(HardPointType.Engines);
                bool enginesDestroyed = engines.Length > 0;
                for (int e = 0; e < engines.Length && enginesDestroyed; e++)
                {
                    enginesDestroyed = engines[e].IsDestroyed;
                }

                if (!enginesDestroyed)
                {
                    continue;
                }

                Vector3 position = ship.GetFacade<IEntityTransformFacade>().Transform.position;
                if (!EnemyScuttleRule.ShouldScuttle(true, data.IsUnique, true, IsAloneAmongAllies(ship, position),
                        IsNearFightOrAsset(position, now)))
                {
                    continue;
                }

                scuttled = ship;
                return true;
            }
            return false;
        }

        private bool IsAloneAmongAllies(IEntity ship, Vector3 position)
        {
            IReadOnlyList<AiWorldSnapshot.Entry> units = _worldSnapshot.LivingUnits;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].Id != ship.Id && units[i].UnitTypeId.IsShip &&
                    _playerRoster.IsAllied(_owner.Id, units[i].Owner) &&
                    EnemyZoneGeometry.PlanarDistance(units[i].Position, position) <= FleetCohesion.RADIUS)
                {
                    return false;
                }
            }

            return true;
        }

        private bool IsNearFightOrAsset(Vector3 position, float now)
        {
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (_intel.GetConfidence(sighting, now) > 0f &&
                    EnemyZoneGeometry.PlanarDistance(ToVector(sighting.Position), position) <=
                    EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS)
                {
                    return true;
                }
            }

            IReadOnlyList<AiWorldSnapshot.Entry> structures = _worldSnapshot.Structures;
            for (int i = 0; i < structures.Count; i++)
            {
                if (_playerRoster.IsAllied(_owner.Id, structures[i].Owner) &&
                    EnemyZoneGeometry.PlanarDistance(structures[i].Position, position) <=
                    EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS)
                {
                    return true;
                }
            }

            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                if (_playerRoster.IsAllied(_owner.Id, bases[i].Owner) &&
                    EnemyZoneGeometry.PlanarDistance(bases[i].Position, position) <=
                    EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
