using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Where finished ships may land safely: whether a rally relay takes a capital, the defended station a defense wave
    /// lands at, and the threats a defense landing keeps away from.
    /// </summary>
    internal sealed class EnemyDeploymentSafety
    {
        /// <summary>A known hostile ship this close to a relay makes it no landing point for a capital (W38).</summary>
        public const float CAPITAL_LANDING_SAFE_RADIUS = 1000f;

        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly IEntityLocator _entityLocator;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly IReinforcementZoneSource _zones;
        private readonly TeamAiPicture _teamPicture;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly EnemyRecoveryAnchor _recovery;

        public EnemyDeploymentSafety(PlayerSlot owner, IPlayerRoster playerRoster, IEntityLocator entityLocator,
            AiWorldSnapshot worldSnapshot, IReinforcementZoneSource zones, TeamAiPicture teamPicture,
            EnemyStationPressureTracker stationPressure, EnemyRecoveryAnchor recovery)
        {
            _owner = owner;
            _playerRoster = playerRoster;
            _entityLocator = entityLocator;
            _worldSnapshot = worldSnapshot;
            _zones = zones;
            _teamPicture = teamPicture;
            _stationPressure = stationPressure;
            _recovery = recovery;
        }

        /// <summary>
        /// The allied relay nearest <paramref name="rally"/> (the one a rally landing picks unless a station is nearer)
        /// takes a capital only when it is held by the team, uncontested and no known hostile ship stands within
        /// <see cref="CAPITAL_LANDING_SAFE_RADIUS"/> of it. Executor 1 landed alone at a relay being lost (W38).
        /// </summary>
        public bool IsCapitalRallySafe(Vector3 rally)
        {
            float nearest = float.MaxValue;
            ReinforcementZone relay = null;
            foreach (ReinforcementZone zone in _zones.Zones)
            {
                if (zone.Owner.IsNone || !_playerRoster.IsAllied(_owner.Id, zone.Owner))
                {
                    continue;
                }

                float distance = EnemyZoneGeometry.PlanarDistance(zone.Center, rally);
                if (distance >= nearest)
                {
                    continue;
                }

                nearest = distance;
                relay = zone;
            }
            if (relay == null)
            {
                return true;
            }

            foreach (AiWorldSnapshot.Entry station in _worldSnapshot.Bases)
            {
                if (_playerRoster.IsAllied(_owner.Id, station.Owner) && EnemyZoneGeometry.PlanarDistance(station.Position, rally) <= nearest)
                {
                    return true;
                }
            }

            if (relay.IsContested)
            {
                return false;
            }

            _teamPicture.EnsureRefreshed(BattleClock.CurrentElapsed);
            foreach (HostileSighting sighting in _teamPicture.ConfidentSightings)
            {
                if (sighting.UnitTypeId.IsShip &&
                    EnemyZoneGeometry.PlanarDistance(ToVector(sighting.Position), relay.Center) <= CAPITAL_LANDING_SAFE_RADIUS)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>The living station under pressure; false without pressure.</summary>
        public bool TryGetDefendedStation(out Vector3 position)
        {
            position = default;
            if (!_stationPressure.HasPressure ||
                !_entityLocator.TryGetEntity(_stationPressure.StationId, out IEntity station) ||
                station.Status.IsDestroyed)
            {
                return false;
            }

            position = station.GetFacade<IEntityTransformFacade>().Transform.position;
            return true;
        }

        /// <summary>Remembered threats around the defended station; the station attacker sets the rear direction
        /// when no threat is near the station itself.</summary>
        public void FillDefenseDeploymentThreats(PlacementThreatSnapshot threats)
        {
            _recovery.FillPlacementThreats(threats);
            if (_stationPressure.HasThreatPosition)
            {
                threats.SetApproach(_stationPressure.ThreatX, _stationPressure.ThreatZ);
            }
        }
    }
}
