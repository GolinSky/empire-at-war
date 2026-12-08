using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Combat;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// How many armed platforms a place wants and already has: the station ring by level, held zones by kind (W50: only
    /// once settled), own purchasable armed platforms near a point, and repairer cover. Owns the zone hold times. One
    /// per <see cref="EnemyStructurePlacementService"/>.
    /// </summary>
    internal sealed class EnemyPlatformQuota
    {
        internal const int MAX_ZONE_PLATFORMS = 3;
        private const int CENTER_PLATFORMS = 2;
        private const int ZONE_PLATFORMS = 1;
        /// <summary>Station ring: one platform from level 2, two from level 4.</summary>
        private const int STATION_PLATFORM_LEVEL = 2;
        private const int STATION_SECOND_PLATFORM_LEVEL = 4;
        /// <summary>Station ring while ships wait on the unit limit: money the cap leaves unspent fills it (W34 a).</summary>
        private const int STATION_PLATFORMS_AT_CAP = 4;
        /// <summary>A held zone takes a platform only after it has been own and uncontested this long (W50).</summary>
        public const float PLATFORM_ZONE_HOLD_SECONDS = 60f;

        private readonly PlayerSlot _owner;
        private readonly IReinforcementZoneSource _zoneSource;
        private readonly AiWorldSnapshot _world;
        private readonly EnemyFactionModel _factionModel;
        private readonly IPlayerRelations _relations;
        // Battle time each zone became own; polled at every defense search (production evaluates at least every second).
        private readonly Dictionary<ReinforcementZone, float> _zoneHeldSince =
            new Dictionary<ReinforcementZone, float>();
        // Platforms bought and not placed yet: each holds the spot found at purchase, so one free spot is sold once.
        private readonly Dictionary<UnitRequest, (Vector3 Position, bool Repair)> _claims =
            new Dictionary<UnitRequest, (Vector3, bool)>();
        private readonly float _repairClaimReach;

        /// <param name="repairClaimReach">How far a held repair spot lies from the armed platform it was bought to cover.</param>
        internal EnemyPlatformQuota(PlayerSlot owner, IReinforcementZoneSource zoneSource, AiWorldSnapshot world,
            EnemyFactionModel factionModel, IPlayerRelations relations, float repairClaimReach)
        {
            _repairClaimReach = repairClaimReach;
            _owner = owner;
            _zoneSource = zoneSource;
            _world = world;
            _factionModel = factionModel;
            _relations = relations;
        }

        internal void UpdateZoneHolds()
        {
            float now = BattleClock.CurrentElapsed;
            foreach (ReinforcementZone zone in _zoneSource.Zones)
            {
                if (zone.Owner != _owner.Id)
                {
                    _zoneHeldSince.Remove(zone);
                }
                else
                {
                    _zoneHeldSince.TryAdd(zone, now);
                }
            }
        }

        internal void ClearZoneHolds() => _zoneHeldSince.Clear();

        /// <summary>Own for at least <see cref="PLATFORM_ZONE_HOLD_SECONDS"/>, not contested, no hostile capturing it.</summary>
        internal bool IsSettledZone(ReinforcementZone zone) =>
            _zoneHeldSince.TryGetValue(zone, out float since) &&
            BattleClock.CurrentElapsed - since >= PLATFORM_ZONE_HOLD_SECONDS &&
            !zone.IsContested &&
            (zone.CapturingPlayer == PlayerId.None || !_relations.IsHostile(_owner.Id, zone.CapturingPlayer));

        /// <summary>
        /// Platforms ringing the living base from level 2: 1 + level / 2 (one with <paramref name="firstOnly"/>), at least
        /// <see cref="STATION_PLATFORMS_AT_CAP"/> from level 4 while ships wait on the unit limit (2026-11-29 F2, D1).
        /// </summary>
        internal int GetStationRingWanted(bool firstOnly, bool allowExtra)
        {
            int level = _factionModel.CurrentLevel;
            return level < STATION_PLATFORM_LEVEL ? 0 : firstOnly ? 1 : Mathf.Max(1 + level / 2,
                allowExtra && level >= STATION_SECOND_PLATFORM_LEVEL ? STATION_PLATFORMS_AT_CAP : 0);
        }

        /// <summary>
        /// 2 at the center, 1 elsewhere (2 from level 4); up to <see cref="MAX_ZONE_PLATFORMS"/> while ships wait on the
        /// unit limit.
        /// </summary>
        internal int GetZoneLimit(ReinforcementZone zone, ReinforcementZone center,
            bool allowExtra) =>
            allowExtra ? MAX_ZONE_PLATFORMS : zone == center ? CENTER_PLATFORMS :
            _factionModel.CurrentLevel >= STATION_SECOND_PLATFORM_LEVEL ? CENTER_PLATFORMS : ZONE_PLATFORMS;

        /// <summary>
        /// Own purchasable armed platforms within reach; satellites and battle asteroids are capture-site facilities,
        /// and a repair platform supports the armed ones without taking their place.
        /// </summary>
        internal int CountPlatforms(Vector3 anchor, float reach)
        {
            Vector2 center = new Vector2(anchor.x, anchor.z);
            int count = 0;
            foreach (AiWorldSnapshot.Entry structure in _world.Structures)
            {
                if (IsOwnArmedPlatform(structure) &&
                    Vector2.Distance(center, new Vector2(structure.Position.x, structure.Position.z)) <= reach)
                {
                    count++;
                }
            }

            foreach ((Vector3 position, bool repair) in _claims.Values)
            {
                if (!repair && Vector2.Distance(center, new Vector2(position.x, position.z)) <= reach)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>A bought platform holds <paramref name="position"/> until it is placed or released.</summary>
        internal void HoldSpot(UnitRequest request, Vector3 position, bool repair) =>
            _claims[request] = (position, repair);

        internal bool TryReleaseSpot(UnitRequest request, out Vector3 position, out bool repair)
        {
            bool held = _claims.Remove(request, out var claim);
            position = claim.Position;
            repair = claim.Repair;
            return held;
        }

        internal void ClearSpots() => _claims.Clear();

        internal bool IsOwnArmedPlatform(AiWorldSnapshot.Entry structure) =>
            structure.Owner == _owner.Id &&
            structure.Entity.TryGetFacade(out IDefendPlatformTypeFacade platform) &&
            _factionModel.DefendPlatforms.ContainsKey(platform.Type) &&
            !structure.Entity.TryGetFacade(out IRepairSourceFacade _);

        internal bool IsCoveredByOwnRepairer(Vector3 position)
        {
            foreach (AiWorldSnapshot.Entry structure in _world.Structures)
            {
                if (structure.Owner == _owner.Id && structure.Entity.TryGetFacade(out IRepairSourceFacade repairer) &&
                    EnemyZoneGeometry.PlanarDistanceSquared(repairer.Position, position) <= repairer.Profile.Radius * repairer.Profile.Radius)
                {
                    return true;
                }
            }

            foreach ((Vector3 spot, bool repair) in _claims.Values)
            {
                if (repair && EnemyZoneGeometry.PlanarDistanceSquared(spot, position) <= _repairClaimReach * _repairClaimReach)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
