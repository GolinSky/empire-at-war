using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    internal sealed class EnemyGatherPointPicker
    {
        /// <summary>Team platforms this close to a station make it a last-stand station (W48).</summary>
        private const float LAST_STAND_PLATFORM_REACH = 2000f;
        /// <summary>The last-stand gather point keeps this gap from the station hull, toward the map center.</summary>
        private const float LAST_STAND_HULL_GAP = 300f;

        private readonly EnemyStrategicContextBuilder _recorder;
        private readonly PlayerId _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly IReinforcementZoneSource _zones;
        private readonly EnemyTargetCommitment _commitment = new EnemyTargetCommitment();
        private string _zoneId;
        private string _gatherId;
        private float _gatherSince;

        public string LastCause => _commitment.LastCause;

        public EnemyGatherPointPicker(EnemyStrategicContextBuilder recorder, PlayerId owner, IPlayerRoster playerRoster,
            AiWorldSnapshot worldSnapshot, IReinforcementZoneSource zones)
        {
            _recorder = recorder;
            _owner = owner;
            _playerRoster = playerRoster;
            _worldSnapshot = worldSnapshot;
            _zones = zones;
        }

        public int SelectZone(IReadOnlyList<EnemyZoneObjective> zones, int candidate, ISet<string> blockedZoneIds,
            ICollection<int> assignment, float now)
        {
            int current = EnemyZoneAllocator.RESERVE;
            for (int zone = 0; zone < zones.Count; zone++)
            {
                if (zones[zone].Id == _zoneId)
                {
                    current = zone;
                }
            }

            string invalid = _zoneId == null ? "none" : current == EnemyZoneAllocator.RESERVE ? "gone" :
                zones[current].IsHeld ? "held" : zones[current].IsDenied ? "denied" :
                blockedZoneIds.Contains(_zoneId) ? "blocked" : assignment.Contains(current) ? "served" : null;
            string selected = _commitment.Select(
                candidate == EnemyZoneAllocator.RESERVE ? null : zones[candidate].Id, 0f,
                _zoneId, 0f, invalid == null, now, invalid ?? "none");
            _zoneId = selected;
            return selected == null ? EnemyZoneAllocator.RESERVE :
                invalid == null && selected == zones[current].Id ? current : candidate;
        }

        public void NoteSwitch(string gatherId, string cause, float now)
        {
            if (gatherId == _gatherId)
            {
                return;
            }

            if (_gatherId != null)
            {
                _recorder.RecordStabilityEvent("objectiveSwitch", FormattableString.Invariant(
                    $"domain=gather; fromId={_gatherId}; toId={gatherId}; fromScore=na; toScore=na; margin=na; heldSeconds={now - _gatherSince:F1}; cause={cause}"));
            }

            _gatherId = gatherId;
            _gatherSince = now;
        }

        /// <summary>
        /// W48: where a last stand gathers: beside the living team station with the most team platforms within
        /// 2000 units (ties: the nearest to <paramref name="origin"/>), on its side toward the map center and clear of its
        /// hull. False when the team has no living station.
        /// </summary>
        public bool TryGetLastStandPoint(Vector3 origin, out Vector3 point)
        {
            point = default;
            AiWorldSnapshot.Entry best = default;
            int bestPlatforms = -1;
            float bestDistance = float.PositiveInfinity;
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                AiWorldSnapshot.Entry station = bases[i];
                if (!_playerRoster.IsAllied(_owner, station.Owner) || station.Entity.Status.IsDestroyed)
                {
                    continue;
                }

                int platforms = CountTeamPlatforms(station.Position);
                float distance = EnemyZoneGeometry.PlanarDistance(station.Position, origin);
                if (platforms < bestPlatforms || platforms == bestPlatforms && distance >= bestDistance)
                {
                    continue;
                }

                best = station;
                bestPlatforms = platforms;
                bestDistance = distance;
            }
            if (bestPlatforms < 0)
            {
                return false;
            }

            Vector3 toCenter = (EnemyZoneGeometry.GetCenterPosition(_zones.Zones) ?? origin) - best.Position;
            toCenter.y = 0f;
            float clearance = best.Entity.GetFacade<INavigationFootprintFacade>().NavigationRadius + LAST_STAND_HULL_GAP;
            point = toCenter.sqrMagnitude < 1f ? best.Position : best.Position + toCenter.normalized * clearance;
            return true;
        }

        private int CountTeamPlatforms(Vector3 station)
        {
            int count = 0;
            IReadOnlyList<AiWorldSnapshot.Entry> structures = _worldSnapshot.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = structures[i];
                if (_playerRoster.IsAllied(_owner, entry.Owner) && !entry.Entity.Status.IsDestroyed &&
                    entry.Entity.TryGetFacade(out IStructureKindFacade structure) &&
                    structure.Kind == StructureKind.DefendPlatform &&
                    EnemyZoneGeometry.PlanarDistance(entry.Position, station) <= LAST_STAND_PLATFORM_REACH)
                {
                    count++;
                }
            }
            return count;
        }
    }
}
