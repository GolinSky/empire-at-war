using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// What this AI last saw of its allied human players: their living ships and the hostile station they siege.
    /// One writer: <see cref="EnemyHumanAllyWatch"/>, once per cycle. Readers: the team assault staging.
    /// </summary>
    internal sealed class TeamHumanAllies
    {
        private const float LOCAL_ENGAGEMENT_RADIUS = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;

        private readonly List<IEntity> _ships = new List<IEntity>();

        public IReadOnlyList<IEntity> Ships => _ships;
        /// <summary>The hostile station the human allies siege (G2 latch); 0 when none.</summary>
        public long SiegeStationId { get; private set; }
        /// <summary>The evidence the siege station showed last (<see cref="EnemyAllySiegeLatch.Evidence"/>).</summary>
        public AllySiegeEvidence SiegeEvidence { get; private set; }

        /// <summary>The human allies fire on the siege station or fight its defenders, not only order an attack.</summary>
        public bool SiegeInFight => (SiegeEvidence & (AllySiegeEvidence.Damage | AllySiegeEvidence.Fight)) != 0;

        /// <summary>Center of the allied human ships within two engagement radii of the station; null when none.</summary>
        public Vector3? GetCenterNear(Vector3 station)
        {
            Vector3 sum = Vector3.zero;
            int count = 0;
            for (int i = 0; i < _ships.Count; i++)
            {
                Vector3 position = _ships[i].GetFacade<IEntityTransformFacade>().Transform.position;
                if (EnemyZoneGeometry.PlanarDistance(position, station) > 2f * LOCAL_ENGAGEMENT_RADIUS)
                {
                    continue;
                }

                sum += position;
                count++;
            }
            return count == 0 ? null : sum / count;
        }

        internal void ClearShips() => _ships.Clear();

        internal void AddShip(IEntity ship) => _ships.Add(ship);

        internal void SetSiegeStation(long stationId, AllySiegeEvidence evidence)
        {
            SiegeStationId = stationId;
            SiegeEvidence = evidence;
        }
    }
}
