using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Telemetry rows of the squadron planners: <c>wingAssignment</c>, <c>wingJobs</c> and <c>wingZoneLeft</c>
    /// (<see cref="EnemyWingGroupPlanner"/>), <c>raidSkip</c> and <c>zoneStrikeSkip</c> (<see cref="EnemyWingRaidPlanner"/>),
    /// <c>patrolWing</c>, <c>pathfinder</c> and <c>spawnBeacon</c> (<see cref="EnemyWingPatrol"/>). Each planner builds its
    /// own instance, so the "one row per change" memory lives as long as the planner that owned it before.
    /// </summary>
    internal sealed class EnemyWingRecorder
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private const float WING_ASSIGNMENT_REPORT_INTERVAL = 6f;
        private string _lastWingAssignment;
        private float _nextWingAssignmentReport;
        private string _lastWingJobs;
        private float _nextWingJobsReport;
#endif

        private readonly PlayerSlot _owner;
        private readonly EnemyWingAssignments _assignments;
        private readonly HostileIntelModel _intel;
        private readonly Dictionary<EnemyWingGroup, string> _raidSkipReasons = new Dictionary<EnemyWingGroup, string>();
        private readonly Dictionary<EnemyWingGroup, string> _strikeSkipReasons = new Dictionary<EnemyWingGroup, string>();

        internal EnemyWingRecorder(PlayerSlot owner, EnemyWingAssignments assignments, HostileIntelModel intel)
        {
            _owner = owner;
            _assignments = assignments;
            _intel = intel;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>
        /// Which wings go where (the opening race for zones is decided here, before any ship exists), then the zone
        /// macro's pick per wing; each row when it changed and its report interval passed.
        /// </summary>
        internal void WingAssignment(int captureWings, int openingBudget, EnemySquadronCaptureAssignments captureAssignments)
        {
            // Which wings go where: the opening race for zones is decided here, before any ship exists.
            string assignment = FormattableString.Invariant(
                $"wings={_assignments.Squadrons.Count};groupA={_assignments.CenterGroup.Members.Count};groupB={DescribeOuterGroups()};captureWings={captureWings};openingBudget={openingBudget};escorts={_assignments.Escorts.Count};raids={_assignments.Raids.Count};scout={(_assignments.Scout != null)};targets=") +
                captureAssignments.Describe();
            if (assignment != _lastWingAssignment && BattleClock.CurrentElapsed >= _nextWingAssignmentReport)
            {
                _lastWingAssignment = assignment;
                _nextWingAssignmentReport = BattleClock.CurrentElapsed + WING_ASSIGNMENT_REPORT_INTERVAL;
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "wingAssignment", assignment);
            }
            // The zone macro's pick per wing: group, wing id and class, job.
            string jobs = DescribeWingJobs();
            if (jobs != _lastWingJobs && BattleClock.CurrentElapsed >= _nextWingJobsReport)
            {
                _lastWingJobs = jobs;
                _nextWingJobsReport = BattleClock.CurrentElapsed + WING_ASSIGNMENT_REPORT_INTERVAL;
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "wingJobs", jobs);
            }
        }

        // "A:12/Fighter=capture 13/Bomber=strikeStructure B0:14/Fighter=escort13 free:15/Fighter=carrierEscort".
        private string DescribeWingJobs()
        {
            var text = new System.Text.StringBuilder();
            text.Append("A:");
            foreach (ISquadronFacade wing in _assignments.CenterGroup.Members)
            {
                AppendJob(text, wing);
            }

            List<EnemyWingGroup> outerGroups = _assignments.OuterGroups;
            for (int i = 0; i < outerGroups.Count; i++)
            {
                text.Append(FormattableString.Invariant($"B{i}:"));
                foreach (ISquadronFacade wing in outerGroups[i].Members)
                {
                    AppendJob(text, wing);
                }
            }
            text.Append("free:");
            foreach (ISquadronFacade wing in _assignments.Squadrons.Keys)
            {
                if (!_assignments.IsGrouped(wing))
                {
                    AppendJob(text, wing);
                }
            }

            return text.ToString();
        }

        private void AppendJob(System.Text.StringBuilder text, ISquadronFacade wing) =>
            text.Append(FormattableString.Invariant(
                $"{wing.EntityId}/{_assignments.Squadrons[wing].Profile.ShipClass}={DescribeJob(wing)} "));

        private string DescribeJob(ISquadronFacade wing)
        {
            if (wing == _assignments.Scout)
            {
                return "scout";
            }

            if (wing == _assignments.PatrolWing)
            {
                return "patrol";
            }

            if (wing == _assignments.PathfinderWing)
            {
                return "pathfinder";
            }

            if (_assignments.Raids.TryGetValue(wing, out HostileSighting raid))
            {
                return _intel.TryGetMine(raid.EntityId, out _) ? "strikeMine" : "strikeStructure";
            }

            if (_assignments.BomberEscorts.TryGetValue(wing, out ISquadronFacade bomber))
            {
                return FormattableString.Invariant($"escort{bomber.EntityId}");
            }

            if (_assignments.Hunts.TryGetValue(wing, out HostileSighting prey))
            {
                return FormattableString.Invariant($"hunt{prey.EntityId}");
            }

            if (_assignments.Escorts.Contains(wing))
            {
                return "carrierEscort";
            }

            if (_assignments.IsGuardingCarrier(wing))
            {
                return "carrier";
            }

            if (_assignments.BomberStrikes.ContainsKey(wing))
            {
                return "shipStrike";
            }

            if (_assignments.BomberHolds.ContainsKey(wing))
            {
                return "hold";
            }

            if (_assignments.CaptureAssignments.TryGetTarget(wing, out _))
            {
                return "capture";
            }

            return "idle";
        }

        // Per outer group: wings @ zone worked, or "raid" when it has no zone.
        private string DescribeOuterGroups()
        {
            var text = new System.Text.StringBuilder();
            foreach (EnemyWingGroup group in _assignments.OuterGroups)
            {
                text.Append(group.Zone != null
                    ? FormattableString.Invariant($"{group.Members.Count}@({group.Zone.Center.x:F0} {group.Zone.Center.z:F0}) ")
                    : $"{group.Members.Count}@raid ");
            }

            return text.ToString();
        }
#endif

        /// <summary>A lone outer wing that kept dying at its zone leaves it.</summary>
        internal void WingZoneLeft(EnemyWingGroup group) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "wingZoneLeft", FormattableString.Invariant(
                $"zone=({group.Zone.Center.x:F0} {group.Zone.Center.z:F0});deaths={group.ZoneDeaths.Count}"));

        /// <summary>Why a group's mine raid did not start; one row each time the reason changes.</summary>
        internal void RaidSkip(EnemyWingGroup group, string reason)
        {
            if (_raidSkipReasons.TryGetValue(group, out string last) && last == reason)
            {
                return;
            }

            _raidSkipReasons[group] = reason;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "raidSkip",
                FormattableString.Invariant(
                    $"reason={reason};group={GroupLabel(group)};wings={group.Members.Count};knownMines={_intel.Mines.Count}"));
        }

        /// <summary>The group's mine raid started: the next skip writes a row again.</summary>
        internal void RaidStarted(EnemyWingGroup group) => _raidSkipReasons.Remove(group);

        /// <summary>Why a group's bombers struck nothing in their zone; one row each time the reason changes.</summary>
        internal void StrikeSkip(EnemyWingGroup group, string reason, int bombers, int escorts, int targets)
        {
            if (_strikeSkipReasons.TryGetValue(group, out string last) && last == reason)
            {
                return;
            }

            _strikeSkipReasons[group] = reason;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "zoneStrikeSkip",
                FormattableString.Invariant(
                    $"reason={reason};group={GroupLabel(group)};bombers={bombers};escorts={escorts};targets={targets}"));
        }

        /// <summary>The group's bombers struck in their zone: the next skip writes a row again.</summary>
        internal void StrikeStarted(EnemyWingGroup group) => _strikeSkipReasons.Remove(group);

        // "A" for the center group, "B<index>" for an outer group, as in the wingJobs row.
        private string GroupLabel(EnemyWingGroup group) => group == _assignments.CenterGroup
            ? "A"
            : FormattableString.Invariant($"B{_assignments.OuterGroups.IndexOf(group)}");

        internal void PatrolWingReleased(ISquadronFacade patrolWing, string reason) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "patrolWing",
                $"wing={patrolWing.EntityId};action=released;reason={reason}");

        internal void PatrolWingAssigned(ISquadronFacade wing, string source) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "patrolWing",
                $"wing={wing.EntityId};action=assigned;source={source}");

        /// <summary>P5: a hero wing's duty or target changed (<see cref="EnemyHeroWingDuty"/>).</summary>
        /// <param name="reason"><c>fight</c>, <c>fleet</c>, <c>noFleet</c> or <c>held</c> (the switch hold kept the duty).</param>
        internal void HeroWingDuty(ISquadronFacade wing, string duty, long target, Vector3 point, string reason) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "heroWingDuty", FormattableString.Invariant(
                $"unit={wing.EntityId};duty={duty};target={target};point=({point.x:F0} {point.z:F0});reason={reason}"));

        internal void Pathfinder(string action, long unit, string kind, string reason, Vector3? pathfinderStaging,
            Vector3? pathfinderTask)
        {
            string point = pathfinderStaging is Vector3 staging
                ? FormattableString.Invariant($"({staging.x:F0} {staging.z:F0})") : "none";
            Vector3 task = pathfinderTask ?? default;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "pathfinder", FormattableString.Invariant(
                $"action={action};unit={unit};kind={kind};point={point};task=({task.x:F0} {task.z:F0})") +
                (reason != null ? $";reason={reason}" : ""));
        }

        internal void SpawnBeacon(ISquadronFacade wing, Vector3 beacon, int ships) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "spawnBeacon", FormattableString.Invariant(
                $"wing={wing.EntityId};beacon=({beacon.x:F0} {beacon.z:F0});ships={ships}"));
    }
}
