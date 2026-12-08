using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
{
    /// <summary>Finds ship arrival points that pass the reinforcement spawn rule.</summary>
    public interface IShipSpawnPoints
    {
        bool TryGetRandomSpawnPosition(PlayerId owner, ShipType shipType, ShipLandingFacing facing,
            out Vector3 position);

        bool TryGetSpawnPositionNear(PlayerId owner, ShipType shipType, Vector3 target, ShipLandingFacing facing,
            out Vector3 position);

        /// <summary>Open point around any living owned station, the one nearest the home zone first.</summary>
        bool TryGetStationSpawnPosition(PlayerId owner, ShipType shipType, ShipLandingFacing facing,
            out Vector3 position);

        /// <summary>
        /// Forward arrival beside own units: per unit, 8 fixed points on a ring around it, the first straight away
        /// from <paramref name="awayFrom"/>, then alternating left and right. A point needs bounds, no hazard, vision,
        /// no hostile block circle and a clear hull; no reachability or threat test (the unit already stands there).
        /// </summary>
        bool TryGetSpawnPositionNearUnits(PlayerId owner, ShipType shipType, IReadOnlyList<Vector3> units,
            Vector3 awayFrom, ShipLandingFacing facing, out Vector3 position, out ForwardSpawnAttempt attempt);

        /// <summary>
        /// Flank arrival (user 2026-12-07): each of <paramref name="units"/> (own ships in a fight) turned around
        /// <paramref name="enemyCenter"/> by <see cref="ForwardSpawnRing.FLANK_ANGLES"/>, so the ship lands on the
        /// enemy's side at the same range. Same open and clear tests as the forward ring.
        /// </summary>
        bool TryGetFlankSpawnPosition(PlayerId owner, ShipType shipType, IReadOnlyList<Vector3> units,
            Vector3 enemyCenter, ShipLandingFacing facing, out Vector3 position)
        {
            position = default;
            return false;
        }

        /// <summary>
        /// Station defense, front line (user 2026-12-07): a point between the besieged station
        /// (<paramref name="anchor"/>) and the attackers' center, nearer the station than the attackers.
        /// </summary>
        bool TryGetFrontDefenseSpawnPosition(PlayerId owner, ShipType shipType, Vector3 anchor,
            PlacementThreatSnapshot threats, ShipLandingFacing facing, out Vector3 position)
        {
            position = default;
            return false;
        }

        /// <summary>
        /// Station defense, back line (user 2026-12-07): a threat-safe point beside an allied repair platform or
        /// satellite behind the besieged station (<paramref name="anchor"/>), inside its repair radius.
        /// </summary>
        bool TryGetRepairCoverSpawnPosition(PlayerId owner, ShipType shipType, Vector3 anchor,
            PlacementThreatSnapshot threats, ShipLandingFacing facing, out Vector3 position)
        {
            position = default;
            return false;
        }

        /// <summary>Planar hull radius, for deploying small ships first.</summary>
        float GetHullRadius(ShipType shipType);

        /// <summary>
        /// The heading a ship lands with at <paramref name="position"/>: the one the searches test its hull with.
        /// <paramref name="faceAt"/> is the point it faces; null for the station or enemy-spawn heading.
        /// </summary>
        Quaternion GetLandingRotation(PlayerId owner, Vector3 position, ShipLandingFacing facing, out Vector3? faceAt);

        bool TryGetDefaultZoneSpawnPosition(PlayerId owner, ShipType shipType, ShipLandingFacing facing,
            out Vector3 position);

        void ReserveDefenseLanding(object token, PlayerId owner, ShipType shipType, Vector3 position,
            ShipLandingFacing facing);

        void ReleaseDefenseLanding(object token);

        /// <summary>Ring search (1, 1.5, 2, 3x HomeAreaRadius) around anchor: rear half-plane, then sides, then front.</summary>
        bool TryGetRearSpawnPosition(PlayerId owner, ShipType shipType, Vector3 anchor,
            PlacementThreatSnapshot threats, bool requireThreatSafety, ShipLandingFacing facing, out Vector3 position);

        /// <summary>Finds the clear point farthest from threats on rings out to 3x HomeAreaRadius using the station-defense rule.</summary>
        bool TryGetWideDefenseSpawnPosition(PlayerId owner, ShipType shipType, Vector3 anchor,
            PlacementThreatSnapshot threats, ShipLandingFacing facing, out Vector3 position);
    }
}
