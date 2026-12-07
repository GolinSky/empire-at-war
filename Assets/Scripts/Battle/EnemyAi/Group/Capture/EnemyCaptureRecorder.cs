using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemyCapturePlanner"/>'s telemetry: capture objective switches, <c>zoneEval</c> rows (one per zone
    /// whenever its verdict changes) and <c>captureBlocked</c> rows with the filter counts of the cycle. One per capture
    /// planner; it owns the reported verdicts, the filter counts and the next blocked-report time.
    /// </summary>
    internal sealed class EnemyCaptureRecorder
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private const float CAPTURE_BLOCKED_REPORT_INTERVAL = 15f;
#endif

        private readonly PlayerSlot _owner;
        private readonly EnemyGroupForces _group;
        private readonly Dictionary<string, EnemyZoneVerdict> _reportedVerdicts = new Dictionary<string, EnemyZoneVerdict>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private readonly Dictionary<string, int> _captureFilterCounts = new Dictionary<string, int>();
        private float _nextCaptureBlockedReport;
#endif

        internal EnemyCaptureRecorder(PlayerSlot owner, EnemyGroupForces group)
        {
            _owner = owner;
            _group = group;
        }

        internal void CaptureSwitch(EnemyTargetCommitment commitment, string selected, float retainedScore) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "objectiveSwitch", FormattableString.Invariant(
                $"domain=capture; fromId={commitment.LastFromId ?? "none"}; toId={selected ?? "none"}; fromScore={retainedScore:F3}; toScore={commitment.LastToScore:F3}; margin={EnemyTargetCommitment.SWITCH_MARGIN:F2}; heldSeconds={commitment.LastHeldSeconds:F1}; cause={commitment.LastCause}"));

        /// <summary>True once per change of <paramref name="zoneId"/>'s verdict; remembers it.</summary>
        internal bool TakeVerdictChange(string zoneId, EnemyZoneVerdict verdict)
        {
            if (_reportedVerdicts.TryGetValue(zoneId, out EnemyZoneVerdict last) && last == verdict)
            {
                return false;
            }

            _reportedVerdicts[zoneId] = verdict;
            return true;
        }

        /// <summary>One <c>zoneEval</c> row for a zone whose verdict changed (<see cref="TakeVerdictChange"/>).</summary>
        internal void ZoneEval(EnemyZoneObjective zone, EnemyZoneAssessment assessment, int i, int selectedArea,
            Vector3 staging, bool behindOnZones) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "zoneEval", FormattableString.Invariant(
                $"group={_group.GroupId};zone={zone.Id};verdict={assessment.Verdict};selected={i == selectedArea};required={assessment.RequiredScale:F2};advantage={assessment.Advantage:F2};assigned={_group.OwnShips.Count};defenders={zone.Defenders.UnitCount};statics={zone.StaticDefenders};eta={zone.TravelSeconds:F1};score={assessment.Score:F0};priority={zone.Priority:F0};staging=({staging.x:F0} {staging.z:F0});mainForce={_group.PreferStrategicObjectives};assignedZone={_group.AssignedZoneId ?? "none"};behind={behindOnZones};reason={assessment.Reason};battleTime={BattleClock.CurrentElapsed:F1}"));

        /// <summary>A rule removed a capture candidate this cycle (editor and development builds count it).</summary>
        internal void CaptureFilter(string reason)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _captureFilterCounts.TryGetValue(reason, out int count);
            _captureFilterCounts[reason] = count + 1;
#endif
        }

        // Safety reasons embed the measured numbers; the text before the first digit names the rule.
        internal static string GetSafetyReasonKey(string reason)
        {
            int end = 0;
            while (end < reason.Length && !char.IsDigit(reason[end]))
            {
                end++;
            }

            return reason.Substring(0, end).Trim();
        }

        /// <summary>
        /// Every rule that removed a capture candidate from this group, with counts, when no objective is left.
        /// The decision reason is cut at 512 characters and omits the silent filters.
        /// </summary>
        internal void CaptureBlocked(bool blocked, int candidates, int ranked, float now)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (blocked && _group.OwnShips.Count > 0 && now >= _nextCaptureBlockedReport)
            {
                _nextCaptureBlockedReport = now + CAPTURE_BLOCKED_REPORT_INTERVAL;
                var text = new System.Text.StringBuilder();
                text.Append(FormattableString.Invariant(
                    $"ships={_group.OwnShips.Count};mainForce={_group.PreferStrategicObjectives};assignedZone={_group.AssignedZoneId ?? "none"};candidates={candidates};ranked={ranked}"));
                foreach (KeyValuePair<string, int> pair in _captureFilterCounts)
                {
                    text.Append(';').Append(pair.Key).Append('=').Append(pair.Value);
                }

                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "captureBlocked", text.ToString());
            }
            _captureFilterCounts.Clear();
#endif
        }
    }
}
