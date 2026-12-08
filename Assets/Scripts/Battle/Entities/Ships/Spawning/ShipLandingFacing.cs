using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
{
    /// <summary>
    /// The heading a ship lands with, resolved at each candidate point: the spawn searches test the hull turned exactly
    /// as the ship will land there. The default is the owner's station heading.
    /// </summary>
    public readonly struct ShipLandingFacing
    {
        private readonly Mode _mode;
        private readonly Vector3 _point;

        private ShipLandingFacing(Mode mode, Vector3 point)
        {
            _mode = mode;
            _point = point;
        }

        /// <summary>The owner's station heading (<see cref="ISpawnFacing.GetRotation"/>).</summary>
        public static ShipLandingFacing Station => default;

        /// <summary>The shared landing rule (<see cref="ISpawnFacing.GetLandingFacing"/>).</summary>
        public static ShipLandingFacing LandingRule => new ShipLandingFacing(Mode.LandingRule, default);

        /// <summary>Always toward <paramref name="point"/> (a flank faces the enemy it flanks).</summary>
        public static ShipLandingFacing Toward(Vector3 point) => new ShipLandingFacing(Mode.Toward, point);

        /// <summary>Toward the visible hostile ships near the landing point; with none, toward <paramref name="point"/>.</summary>
        public static ShipLandingFacing HostilesOr(Vector3 point) => new ShipLandingFacing(Mode.HostilesOr, point);

        public bool IsStation => _mode == Mode.Station;

        /// <summary>
        /// The point a ship landing at <paramref name="position"/> faces; false when it takes the station heading or,
        /// with no point (or one on the position), the landing rule's enemy-spawn heading.
        /// </summary>
        public bool TryGetTarget(ISpawnFacing spawnFacing, PlayerId owner, Vector3 position, out Vector3 target)
        {
            switch (_mode)
            {
                case Mode.Toward:
                    target = _point;
                    return IsApart(position, target);
                case Mode.HostilesOr:
                    if (spawnFacing.TryGetHostileCenter(owner, position, out target))
                    {
                        return true;
                    }

                    target = _point;
                    return IsApart(position, target);
                case Mode.LandingRule:
                    return spawnFacing.TryGetHostileCenter(owner, position, out target);
                default:
                    target = default;
                    return false;
            }
        }

        public Quaternion GetRotation(ISpawnFacing spawnFacing, PlayerId owner, Vector3 position)
        {
            if (TryGetTarget(spawnFacing, owner, position, out Vector3 target))
            {
                Vector3 direction = target - position;
                direction.y = 0f;
                return Quaternion.LookRotation(direction, Vector3.up);
            }

            return _mode == Mode.Station
                ? spawnFacing.GetRotation(owner)
                : spawnFacing.GetLandingFacing(owner, position);
        }

        private static bool IsApart(Vector3 position, Vector3 target)
        {
            float x = target.x - position.x;
            float z = target.z - position.z;
            return x * x + z * z > SpawnFacingService.MIN_FACING_DISTANCE * SpawnFacingService.MIN_FACING_DISTANCE;
        }

        private enum Mode
        {
            Station = 0,
            LandingRule = 1,
            Toward = 2,
            HostilesOr = 3,
        }
    }
}
