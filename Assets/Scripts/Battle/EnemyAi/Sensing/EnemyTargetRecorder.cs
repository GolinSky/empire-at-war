using System;
using System.Globalization;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemyTargetFinder"/>'s telemetry: <c>objectiveSwitch</c> rows of committed targets and of the local
    /// target, and <c>huntMemory</c> rows (one per change of outcome). One per target finder; it owns the last hunt
    /// memory outcome. The local target's switch time stays with <see cref="EnemyLocalThreatPicker"/>: its squadron hold
    /// reads it.
    /// </summary>
    internal sealed class EnemyTargetRecorder
    {
        private readonly PlayerSlot _owner;
        private readonly EnemyGroupForces _group;
        private EnemyHuntMemoryOutcome? _lastHuntMemory;

        internal EnemyTargetRecorder(PlayerSlot owner, EnemyGroupForces group)
        {
            _owner = owner;
            _group = group;
        }

        // Spectator battle 20261205_182225: strike targets still switched early (59–285 per AI) as whole groups; the
        // per-ship rows cannot tell a target that left vision from a better pick. One objectiveSwitch domain=local row
        // per change of the group's local target, with why the old one was dropped.
        internal void LocalSwitch(long fromId, long pickedId, float heldSeconds, EnemyTargetDropCause previousDrop) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "objectiveSwitch", FormattableString.Invariant(
                $"group={_group.GroupId}; domain=local; fromId={(fromId == 0L ? "none" : fromId.ToString(CultureInfo.InvariantCulture))}; toId={(pickedId == 0L ? "none" : pickedId.ToString(CultureInfo.InvariantCulture))}; fromScore=na; toScore=na; margin=na; heldSeconds={heldSeconds:F1}; cause={(previousDrop == EnemyTargetDropCause.None ? "new" : previousDrop == EnemyTargetDropCause.Kept ? "overridden" : "invalid:" + EnemyTargetDropCauseLabels.ToLabel(previousDrop))}"));

        /// <summary>A committed target of <paramref name="domain"/> changed.</summary>
        internal void TargetSwitch(string domain, EnemyTargetCommitment commitment, string selected) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "objectiveSwitch", FormattableString.Invariant(
                $"group={_group.GroupId}; domain={domain}; fromId={commitment.LastFromId ?? "none"}; toId={selected ?? "none"}; fromScore={commitment.LastFromScore:F3}; toScore={commitment.LastToScore:F3}; margin={EnemyTargetCommitment.SWITCH_MARGIN:F2}; heldSeconds={commitment.LastHeldSeconds:F1}; cause={commitment.LastCause}"));

        /// <summary>One <c>huntMemory</c> row per change of the out-of-vision hunt's outcome (go or why not).</summary>
        internal void HuntMemory(EnemyHuntMemoryOutcome outcome, float now)
        {
            if (outcome == _lastHuntMemory)
            {
                return;
            }

            _lastHuntMemory = outcome;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "huntMemory", FormattableString.Invariant(
                $"group={_group.GroupId}; outcome={EnemyHuntMemoryOutcomeLabels.ToLabel(outcome)}; battleTime={now:F1}"));
        }
    }
}
