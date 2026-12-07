using EmpireAtWar.Battle.Flow;
using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using System.Collections.Generic;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemySquadronCommander"/>'s wing groups and capture targets: collects the targets, keeps group A and
    /// the outer groups filled and on their zones, and assigns each group's wings onto its zone.
    /// </summary>
    internal sealed class EnemyWingGroupPlanner
    {
        private const float EVEN_FIGHT = 1f;
        private const int OPENING_CAPTURE_WINGS = 3;
        /// <summary>Capturing wings group A takes before any outer group gets one: two center mining spots.</summary>
        internal const int CENTER_FIRST_WINGS = 2 * EnemySquadronCaptureAssignments.MIN_SPOT_WINGS;
        /// <summary>A lone outer wing that died twice at its zone within this window leaves the zone for as long.</summary>
        private const float LONE_WING_DEATH_WINDOW = 180f;
        private const int LONE_WING_DEATHS = 2;
        /// <summary>A free mine this close to the own station is the home mine: one wing takes it first.</summary>
        private const float HOME_MINE_REACH = 1200f;
        /// <summary>Search reach around the home mine itself when its wing is assigned.</summary>
        private const float HOME_MINE_SPOT_REACH = 50f;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private const float WING_ASSIGNMENT_REPORT_INTERVAL = 6f;
        private string _lastWingAssignment;
        private float _nextWingAssignmentReport;
        private string _lastWingJobs;
        private float _nextWingJobsReport;
#endif

        private readonly EnemyWingAssignments _assignments;
        private readonly EnemyWingRaidPlanner _raidPlanner;
        private readonly EnemyWingPatrol _wingPatrol;
        private readonly PlayerSlot _owner;
        private readonly IReadOnlyList<IEnemyCaptureObjectiveSource> _captureSources;
        private readonly IReinforcementZoneSource _zones;
        private readonly IPlayerRoster _playerRoster;
        private readonly HostileIntelModel _intel;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly ForceComposition _groupForce = new ForceComposition();
        private readonly ForceComposition _zoneDefenders = new ForceComposition();
        private readonly List<ISquadronFacade> _groupWings = new List<ISquadronFacade>();
        private readonly List<ISquadronFacade> _idleBombers = new List<ISquadronFacade>();
        private readonly Predicate<ISquadronFacade> _leftGroup;
        private readonly IEntityLocator _entityLocator;
        private readonly Comparison<HostileSighting> _compareHuntTargets;
        private Vector3 _huntCenter;

        internal EnemyWingGroupPlanner(
            EnemyWingAssignments assignments,
            EnemyWingRaidPlanner raidPlanner,
            EnemyWingPatrol wingPatrol,
            PlayerSlot owner,
            IReadOnlyList<IEnemyCaptureObjectiveSource> captureSources,
            IReinforcementZoneSource zones,
            IEntityLocator entityLocator,
            IPlayerRoster playerRoster,
            HostileIntelModel intel,
            AiWorldSnapshot worldSnapshot)
        {
            _entityLocator = entityLocator;
            _compareHuntTargets = CompareHuntTargets;
            _assignments = assignments;
            _raidPlanner = raidPlanner;
            _wingPatrol = wingPatrol;
            _owner = owner;
            _captureSources = captureSources;
            _zones = zones;
            _playerRoster = playerRoster;
            _intel = intel;
            _worldSnapshot = worldSnapshot;
            _leftGroup = wing => !_assignments.Squadrons.TryGetValue(wing, out CommandedSquadron commanded) ||
                                 !EnemyWingAssignments.IsFree(commanded);
        }

        internal void CollectCaptureTargets()
        {
            EnemySquadronCaptureAssignments captureAssignments = _assignments.CaptureAssignments;
            captureAssignments.ClearTargets();
            foreach (var zone in _zones.Zones)
            {
                if (zone.IsCapturable && !_playerRoster.IsAllied(zone.Owner, _owner.Id))
                {
                    captureAssignments.AddTarget(ToVector(ToPoint(zone.Center)));
                }
            }
            foreach (IEnemyCaptureObjectiveSource source in _captureSources)
            {
                source.AddSquadronTargets(captureAssignments, _intel);
            }

            captureAssignments.RateTargets(_raidPlanner.FillTargetDefendersAction);
            foreach (AiWorldSnapshot.Entry station in _worldSnapshot.Bases)
            {
                if (station.Owner != _owner.Id && _playerRoster.IsAllied(_owner.Id, station.Owner))
                {
                    captureAssignments.DeprioritizeNear(station.Position, EnemySquadronCommander.ALLIED_BASE_SITE_RADIUS);
                }
            }
        }

        /// <summary>
        /// Keeps the wing groups filled. While the map has a center, group A first takes
        /// <see cref="CENTER_FIRST_WINGS"/> capturing wings; then a new free wing goes to the outer groups: one wing to
        /// every outer zone, then up to the outer wing count for the zone nearest home; every other wing joins group A. Bombers, carrier
        /// bombers included (<see cref="EnemyWingAssignments.IsFree"/>), join group A while the map has a center, else
        /// the outer group nearest home. A lost wing's replacement fills the gap.
        /// </summary>
        internal void UpdateGroups()
        {
            EnemyWingGroup centerGroup = _assignments.CenterGroup;
            List<EnemyWingGroup> outerGroups = _assignments.OuterGroups;
            Vector3 home = _assignments.GetHome(_worldSnapshot, _owner.Id);
            if (outerGroups.Count == 0)
            {
                CreateOuterGroups(home);
            }

            ReinforcementZone center = EnemyZoneGeometry.GetCenter(_zones.Zones);
            centerGroup.Members.RemoveAll(_leftGroup);
            foreach (EnemyWingGroup group in outerGroups)
            {
                group.Members.RemoveAll(_leftGroup);
                UpdateOuterZone(group);
            }
            _wingPatrol.UpdatePatrolWing();
            foreach (KeyValuePair<ISquadronFacade, CommandedSquadron> pair in _assignments.Squadrons)
            {
                if (!EnemyWingAssignments.IsFree(pair.Value) || _assignments.IsGrouped(pair.Key) ||
                    pair.Key == _assignments.PatrolWing || pair.Key == _assignments.PathfinderWing)
                {
                    continue;
                }
                // Bombers work the center while the map has one (its mines and satellite field come first), else
                // they raid with the outer group nearest home (battle 20261207_152659: center never had a bomber).
                // User 2026-12-07: the center first - half of its mining spots (two spots × MIN_SPOT_WINGS) before
                // the outer zones get a wing (spectator 20261207_161230: one center wing, center mines taken at 151 s+).
                EnemyWingGroup group = pair.Value.Profile.ShipClass == ShipClass.Bomber
                    ? center != null || outerGroups.Count == 0 ? centerGroup : outerGroups[0]
                    : center != null && CountCapturers(centerGroup) < CENTER_FIRST_WINGS
                        ? centerGroup : SelectGroupWithRoom() ?? centerGroup;
                group.Members.Add(pair.Key);
            }
            foreach (EnemyWingGroup group in outerGroups)
            {
                group.Peak = Mathf.Max(group.Peak, CountCapturers(group));
            }

            centerGroup.Zone = center;
            RefreshZoneSituation(centerGroup);
            foreach (EnemyWingGroup group in outerGroups)
            {
                RefreshZoneSituation(group);
            }
        }

        /// <summary>
        /// What the zone macro reads about the zone a group works (its own, else the center): whether a site is still
        /// to take, and the known hostile squadrons there in hunt order.
        /// </summary>
        private void RefreshZoneSituation(EnemyWingGroup group)
        {
            group.ZoneSquadrons.Clear();
            ReinforcementZone zone = group.Zone ?? _assignments.CenterGroup.Zone;
            group.HasCaptureWork = zone != null && HasTargetsIn(zone);
            if (zone == null)
            {
                return;
            }

            float now = BattleClock.CurrentElapsed;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (sighting.UnitTypeId.IsSquadron && _playerRoster.IsHostile(_owner.Id, sighting.Owner) &&
                    _intel.GetConfidence(sighting, now) > 0f &&
                    EnemyZoneGeometry.IsInZone(zone, ToVector(sighting.Position)))
                {
                    group.ZoneSquadrons.Add(sighting);
                }
            }

            _huntCenter = zone.Center;
            group.ZoneSquadrons.Sort(_compareHuntTargets);
        }

        private int CompareHuntTargets(HostileSighting first, HostileSighting second) =>
            EnemyWingZoneMacro.CompareHuntTargets(AttacksOwnSquadron(first),
                EnemyZoneGeometry.PlanarDistanceSquared(ToVector(first.Position), _huntCenter),
                AttacksOwnSquadron(second), EnemyZoneGeometry.PlanarDistanceSquared(ToVector(second.Position), _huntCenter));

        /// <summary>The hostile squadron's current target is a living squadron of this team.</summary>
        private bool AttacksOwnSquadron(HostileSighting sighting)
        {
            if (!_entityLocator.TryGetEntity(sighting.EntityId, out IEntity hostile) ||
                !hostile.TryGetFacade(out IUnitCombatObserverFacade combat))
            {
                return false;
            }

            IEntity target = combat.Target;
            return target != null && !target.Status.IsDestroyed && target.Status.ShipClass.IsStrikecraft() &&
                   _playerRoster.IsAllied(_owner.Id, target.Owner);
        }

        internal void AssignCaptureTargets()
        {
            EnemySquadronCaptureAssignments captureAssignments = _assignments.CaptureAssignments;
            List<ISquadronFacade> captureSquadrons = _assignments.CaptureSquadrons;
            captureAssignments.BeginAssignment();
            captureSquadrons.Clear();
            _assignments.BomberHolds.Clear();
            _assignments.BomberStrikes.Clear();
            _assignments.Hunts.Clear();
            Vector3 home = _assignments.GetHome(_worldSnapshot, _owner.Id);
            AssignHomeMine(home);
            AssignGroup(_assignments.CenterGroup, home);
            foreach (EnemyWingGroup group in _assignments.OuterGroups)
            {
                AssignGroup(group, home);
            }

            ReinforcementZone center = EnemyZoneGeometry.GetCenter(_zones.Zones);
            if (captureSquadrons.Count > 0)
            {
                ReinforcementZone neighbour = EnemyZoneGeometry.GetNeighbour(_zones.Zones, home);
                PrioritizeZone(center);
                PrioritizeZone(neighbour);
                foreach (ReinforcementZone zone in _zones.Zones)
                {
                    if (zone.IsCapturable && zone != center && zone != neighbour)
                    {
                        PrioritizeZone(zone);
                    }
                }
            }
            int captureWings = Mathf.Max(center != null ? OPENING_CAPTURE_WINGS : 1,
                captureAssignments.GetOpeningWingBudget(captureSquadrons.Count));
            _wingPatrol.AssignScout(captureWings);
            if (_assignments.Scout != null)
            {
                captureSquadrons.Remove(_assignments.Scout);
            }
            // The scout was the home mine's wing: it scouts, and the next free wing takes the mine.
            if (_assignments.Scout != null && captureAssignments.TryGetTarget(_assignments.Scout, out _))
            {
                captureAssignments.Release(_assignments.Scout);
                AssignHomeMine(home, _assignments.Scout);
            }
            captureAssignments.AssignRemaining(captureSquadrons, _raidPlanner.AddWingForceAction);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // Which wings go where: the opening race for zones is decided here, before any ship exists.
            string assignment = FormattableString.Invariant(
                $"wings={_assignments.Squadrons.Count};groupA={_assignments.CenterGroup.Members.Count};groupB={DescribeOuterGroups()};captureWings={captureSquadrons.Count};openingBudget={captureWings};escorts={_assignments.Escorts.Count};raids={_assignments.Raids.Count};scout={(_assignments.Scout != null)};targets=") +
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
#endif
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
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

            if (IsGuardingCarrier(wing))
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
#endif

        private void CreateOuterGroups(Vector3 home)
        {
            List<EnemyWingGroup> outerGroups = _assignments.OuterGroups;
            foreach (ReinforcementZone zone in _zones.Zones)
            {
                if (zone.IsCapturable && !zone.IsMain)
                {
                    outerGroups.Add(new EnemyWingGroup(EnemyWingRole.Outer, zone));
                }
            }

            outerGroups.Sort((left, right) => EnemyZoneGeometry.PlanarDistanceSquared(left.HomeZone.Center, home)
                .CompareTo(EnemyZoneGeometry.PlanarDistanceSquared(right.HomeZone.Center, home)));
        }

        /// <summary>
        /// User 2026-12-05: the free mine beside the own station is the opening income and is taken first. One fighter
        /// wing, group A's first or else an outer group's, lands on it before the groups work their zones. Battle
        /// 13:24: the ally's home mine got no wing for 168 s while 13 wings stood on a center mine.
        /// </summary>
        private void AssignHomeMine(Vector3 home, ISquadronFacade exclude = null)
        {
            EnemySquadronCaptureAssignments captureAssignments = _assignments.CaptureAssignments;
            if (!captureAssignments.TryGetFreeMineNear(home, HOME_MINE_REACH, out Vector3 mine))
            {
                return;
            }

            _groupWings.Clear();
            AddFirstCapturer(_assignments.CenterGroup, exclude);
            foreach (EnemyWingGroup group in _assignments.OuterGroups)
            {
                AddFirstCapturer(group, exclude);
            }

            if (_groupWings.Count == 0)
            {
                return;
            }

            // A wing its group already placed in this pass leaves that target for the home mine.
            captureAssignments.Release(_groupWings[0]);
            captureAssignments.AssignInZone(_groupWings, mine, HOME_MINE_SPOT_REACH, home,
                _raidPlanner.AddWingForceAction);
        }

        // Adds the group's first free fighter or interceptor wing while none is picked yet.
        private void AddFirstCapturer(EnemyWingGroup group, ISquadronFacade exclude)
        {
            if (_groupWings.Count > 0)
            {
                return;
            }

            foreach (ISquadronFacade wing in group.Members)
            {
                if (wing == exclude || _assignments.Raids.ContainsKey(wing) || _assignments.Escorts.Contains(wing) ||
                    _assignments.BomberEscorts.ContainsKey(wing) ||
                    _assignments.Squadrons[wing].Profile.ShipClass == ShipClass.Bomber)
                {
                    continue;
                }

                _groupWings.Add(wing);
                return;
            }
        }

        /// <summary>
        /// An outer group keeps its zone while the zone has something to take and the group holds at least half of its
        /// peak size. A taken zone → the next outer zone with targets (one no other group works first); a group below
        /// half → the nearest zone it beats, else it stays. Either way it commits again from its current size.
        /// </summary>
        private void UpdateOuterZone(EnemyWingGroup group)
        {
            int capturers = CountCapturers(group);
            float now = BattleClock.CurrentElapsed;
            group.ZoneDeaths.RemoveAll(time => now - time > LONE_WING_DEATH_WINDOW);
            if (group.AbandonedZone != null && now >= group.AbandonedUntil)
            {
                group.AbandonedZone = null;
            }

            if (group.Zone != null && capturers <= 1 && group.ZoneDeaths.Count >= LONE_WING_DEATHS)
            {
                // A lone wing that keeps dying at its zone takes the next outer zone with targets, else raids.
                group.AbandonedZone = group.Zone;
                group.AbandonedUntil = now + LONE_WING_DEATH_WINDOW;
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "wingZoneLeft", FormattableString.Invariant(
                    $"zone=({group.Zone.Center.x:F0} {group.Zone.Center.z:F0});deaths={group.ZoneDeaths.Count}"));
                SetZone(group, SelectNextOuterZone(group), capturers);
                return;
            }
            // A home zone already taken and now attacked is defended first, wherever the group works.
            if (group.HomeZone != group.AbandonedZone && IsHeldUnderAttack(group.HomeZone))
            {
                if (group.Zone != group.HomeZone)
                {
                    SetZone(group, group.HomeZone, capturers);
                }

                return;
            }
            bool taken = group.Zone == null || !HasTargetsIn(group.Zone);
            bool weak = capturers * 2 < group.Peak;
            if (!taken && !weak)
            {
                return;
            }

            SetZone(group, taken ? SelectNextOuterZone(group) : SelectWinnableZone(group) ?? group.Zone, capturers);
        }

        private static void SetZone(EnemyWingGroup group, ReinforcementZone zone, int capturers)
        {
            if (zone != group.Zone)
            {
                group.ZoneDeaths.Clear();
            }

            group.Zone = zone;
            group.Peak = capturers;
        }

        /// <summary>
        /// Nothing is left to take in the zone, an own mine or satellite stands in it, and known hostiles or armed
        /// hostile structures are there.
        /// </summary>
        private bool IsHeldUnderAttack(ReinforcementZone zone)
        {
            if (HasTargetsIn(zone) || !HasOwnStructureIn(zone))
            {
                return false;
            }

            _zoneDefenders.Clear();
            _raidPlanner.FillTargetDefenders(ToVector(ToPoint(zone.Center)), _zoneDefenders);
            return !_zoneDefenders.IsEmpty;
        }

        private bool HasOwnStructureIn(ReinforcementZone zone)
        {
            IReadOnlyList<AiWorldSnapshot.Entry> structures = _worldSnapshot.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                if (structures[i].Owner == _owner.Id && EnemyZoneGeometry.IsInZone(zone, structures[i].Position))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The nearest outer zone with targets that no other group works; null when none is left (the group raids).
        /// Two groups never share a zone.
        /// </summary>
        private ReinforcementZone SelectNextOuterZone(EnemyWingGroup group)
        {
            Vector3 from = (group.Zone ?? group.HomeZone).Center;
            ReinforcementZone best = null;
            float bestDistance = float.PositiveInfinity;
            foreach (EnemyWingGroup candidate in _assignments.OuterGroups)
            {
                ReinforcementZone zone = candidate.HomeZone;
                if (zone == group.AbandonedZone || !HasTargetsIn(zone) || IsWorkedByOther(zone, group))
                {
                    continue;
                }

                float distance = EnemyZoneGeometry.PlanarDistanceSquared(zone.Center, from);
                if (distance >= bestDistance)
                {
                    continue;
                }

                best = zone;
                bestDistance = distance;
            }
            return best;
        }

        /// <summary>
        /// The outer zone with targets nearest home, not worked by another group, whose defenders the group at least
        /// matches; null when none.
        /// </summary>
        private ReinforcementZone SelectWinnableZone(EnemyWingGroup group)
        {
            _groupForce.Clear();
            foreach (ISquadronFacade wing in group.Members)
            {
                _raidPlanner.AddWingForce(wing, _groupForce);
            }

            foreach (EnemyWingGroup candidate in _assignments.OuterGroups)
            {
                ReinforcementZone zone = candidate.HomeZone;
                if (zone == group.AbandonedZone || !HasTargetsIn(zone) || IsWorkedByOther(zone, group))
                {
                    continue;
                }

                _zoneDefenders.Clear();
                _raidPlanner.FillTargetDefenders(ToVector(ToPoint(zone.Center)), _zoneDefenders);
                if (_zoneDefenders.IsEmpty || CombatMatchup.Advantage(_groupForce, _zoneDefenders) >= EVEN_FIGHT)
                {
                    return zone;
                }
            }
            return null;
        }

        private bool IsWorkedByOther(ReinforcementZone zone, EnemyWingGroup group)
        {
            foreach (EnemyWingGroup other in _assignments.OuterGroups)
            {
                if (other != group && other.Zone == zone)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The outer group that still has room: every group to one capturing wing first, then the group of the zone
        /// nearest home up to the outer wing count. A group whose zones are all taken keeps its quota and raids.
        /// Null when every group is full.
        /// </summary>
        private EnemyWingGroup SelectGroupWithRoom()
        {
            List<EnemyWingGroup> outerGroups = _assignments.OuterGroups;
            int outerWingCount = _assignments.OuterWingCount;
            for (int level = 1; level <= Mathf.Max(1, outerWingCount); level++)
            {
                for (int i = 0; i < outerGroups.Count; i++)
                {
                    EnemyWingGroup group = outerGroups[i];
                    int quota = i == 0 ? outerWingCount : 1;
                    if (CountCapturers(group) < Mathf.Min(level, quota))
                    {
                        return group;
                    }
                }
            }

            return null;
        }

        private int CountCapturers(EnemyWingGroup group)
        {
            int count = 0;
            foreach (ISquadronFacade wing in group.Members)
            {
                if (_assignments.Squadrons[wing].Profile.ShipClass != ShipClass.Bomber)
                {
                    count++;
                }
            }

            return count;
        }

        private bool HasTargetsIn(ReinforcementZone zone) =>
            _assignments.CaptureAssignments.HasTargetIn(ToVector(ToPoint(zone.Center)), 2f * zone.Radius);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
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

        /// <summary>
        /// Assigns a group's wings inside its zone, onto its mining spots. Raiding wings and escorts are left out; the
        /// zone macro sends interceptors (and, with nothing left to take, fighters) after hostile squadrons there. A
        /// group without a zone and without a raid works group A's zone together with it; wings are never spread one
        /// per target. Only with no center on the map do they join the ungrouped spread.
        /// </summary>
        private void AssignGroup(EnemyWingGroup group, Vector3 home)
        {
            _groupWings.Clear();
            _idleBombers.Clear();
            bool hostileSquadrons = group.ZoneSquadrons.Count > 0;
            foreach (ISquadronFacade wing in group.Members)
            {
                if (_assignments.Raids.ContainsKey(wing) || _assignments.Escorts.Contains(wing) ||
                    _assignments.BomberEscorts.ContainsKey(wing))
                {
                    continue;
                }

                ShipClass wingClass = _assignments.Squadrons[wing].Profile.ShipClass;
                // The home mine's wing keeps it (AssignHomeMine runs first).
                bool placed = _assignments.CaptureAssignments.TryGetTarget(wing, out _);
                EnemyWingZoneJob job = placed ? EnemyWingZoneJob.Capture
                    : EnemyWingZoneMacro.PickJob(wingClass, false, 0, 0, hostileSquadrons, group.HasCaptureWork);
                // A carrier's bomber with nothing to strike stays with its carrier instead of holding.
                if (job == EnemyWingZoneJob.BomberHold && IsGuardingCarrier(wing))
                {
                    continue;
                }

                if (job == EnemyWingZoneJob.BomberHold)
                {
                    _idleBombers.Add(wing);
                }
                else if (job == EnemyWingZoneJob.HuntSquadrons)
                {
                    _assignments.Hunts[wing] = group.ZoneSquadrons[0];
                }
                else
                {
                    _groupWings.Add(wing);
                }
            }
            _raidPlanner.HoldIdleBombers(_idleBombers, home);
            // The center fallback (D5) is for fighters and interceptors only.
            ReinforcementZone zone = group.Zone ?? _assignments.CenterGroup.Zone;
            if (zone == null)
            {
                _assignments.CaptureSquadrons.AddRange(_groupWings);
                return;
            }
            _assignments.CaptureAssignments.AssignInZone(_groupWings, ToVector(ToPoint(zone.Center)), 2f * zone.Radius,
                home, _raidPlanner.AddWingForceAction, spread: group == _assignments.CenterGroup);
        }

        private bool IsGuardingCarrier(ISquadronFacade wing)
        {
            CommandedSquadron commanded = _assignments.Squadrons[wing];
            return commanded.IsHangarLaunched && commanded.Orders.CurrentOrder == UnitOrderType.Guard;
        }

        private void PrioritizeZone(ReinforcementZone zone)
        {
            if (zone != null)
            {
                _assignments.CaptureAssignments.PrioritizeArea(ToVector(ToPoint(zone.Center)), 2f * zone.Radius);
            }
        }

    }
}
