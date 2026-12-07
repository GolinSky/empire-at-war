using System;
using System.Collections.Generic;

namespace EmpireAtWar.Battle.EnemyAi
{
    internal sealed class EnemyGatherPointPicker
    {
        private readonly EnemyStrategicContextBuilder _recorder;
        private readonly EnemyTargetCommitment _commitment = new EnemyTargetCommitment();
        private string _zoneId;
        private string _gatherId;
        private float _gatherSince;

        public string LastCause => _commitment.LastCause;

        public EnemyGatherPointPicker(EnemyStrategicContextBuilder recorder)
        {
            _recorder = recorder;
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
    }
}
