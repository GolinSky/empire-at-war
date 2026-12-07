using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using System.Collections.Generic;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemySquadronCommander"/>'s raids: bombers strike their zone (anti-fighter satellites, other
    /// structures, mines; <see cref="EnemyWingZoneMacro"/>) with fighters as guard, then outer groups raid known hostile
    /// mines; idle bombers strike the ship fight or hold. Also rates the hostile force at a target
    /// and a wing's own strength for every wing planner.
    /// </summary>
    internal sealed class EnemyWingRaidPlanner
    {
        private const float EVEN_FIGHT = 1f;

        private readonly EnemyWingAssignments _assignments;
        private readonly PlayerSlot _owner;
        private readonly IReinforcementZoneSource _zones;
        private readonly IEntityLocator _entityLocator;
        private readonly IPlayerRoster _playerRoster;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly HostileIntelModel _intel;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly IVisionService _vision;
        private readonly UnitCombatProfileCatalog _profileCatalog;
        private readonly ForceComposition _raidForce = new ForceComposition();
        private readonly List<ISquadronFacade> _raidBombers = new List<ISquadronFacade>();
        private readonly List<ISquadronFacade> _raidEscorts = new List<ISquadronFacade>();
        private readonly List<StrikeTarget> _strikeTargets = new List<StrikeTarget>();
        private readonly Comparison<StrikeTarget> _compareStrikeTargets = (first, second) =>
            EnemyWingZoneMacro.CompareStrikeTargets(first.IsMine, first.FighterDps, first.Distance,
                second.IsMine, second.FighterDps, second.Distance);
        private readonly ForceComposition _raidDefenders = new ForceComposition();
        private readonly List<ISquadronFacade> _raidWings = new List<ISquadronFacade>();
        private readonly Dictionary<EnemyWingGroup, string> _raidSkipReasons = new Dictionary<EnemyWingGroup, string>();
        private readonly Dictionary<EnemyWingGroup, string> _strikeSkipReasons = new Dictionary<EnemyWingGroup, string>();
        private readonly HashSet<long> _reservedRaidTargets = new HashSet<long>();
        private readonly Predicate<HostileSighting> _includeTargetDefender;
        private Vector3 _ratedTarget;

        /// <summary>Cached <see cref="FillTargetDefenders"/> delegate, shared with the group planner.</summary>
        internal Action<Vector3, ForceComposition> FillTargetDefendersAction { get; }

        /// <summary>Cached <see cref="AddWingForce"/> delegate, shared with the group planner.</summary>
        internal Action<ISquadronFacade, ForceComposition> AddWingForceAction { get; }

        internal EnemyWingRaidPlanner(
            EnemyWingAssignments assignments,
            PlayerSlot owner,
            IReinforcementZoneSource zones,
            IEntityLocator entityLocator,
            IPlayerRoster playerRoster,
            ForceCompositionBuilder forceBuilder,
            HostileIntelModel intel,
            AiWorldSnapshot worldSnapshot,
            IVisionService vision,
            UnitCombatProfileCatalog profileCatalog)
        {
            _profileCatalog = profileCatalog;
            _assignments = assignments;
            _owner = owner;
            _zones = zones;
            _entityLocator = entityLocator;
            _playerRoster = playerRoster;
            _forceBuilder = forceBuilder;
            _intel = intel;
            _worldSnapshot = worldSnapshot;
            _vision = vision;
            FillTargetDefendersAction = FillTargetDefenders;
            AddWingForceAction = AddWingForce;
            _includeTargetDefender = IncludeTargetDefender;
        }

        /// <summary>
        /// Zone macro (<see cref="EnemyWingZoneMacro"/>): a group's bombers first strike the structures of the zone it
        /// works, anti-fighter satellites first, then the other structures, then its mines; one fighter wing per
        /// bomber wing guards them. Bombers with nothing to strike in their zone (center or outer), and outer groups
        /// without a zone, then raid known hostile mines: a group without a zone with all its wings, its fighters
        /// guarding its bombers.
        /// A wing raids a mine only when it at least matches the units and armed structures there (the power rule);
        /// no blanket structure-near-route block applies. One wing per mine, best damage per distance first.
        /// </summary>
        internal void AssignRaiders()
        {
            _assignments.Raids.Clear();
            _assignments.BomberEscorts.Clear();
            _reservedRaidTargets.Clear();
            if (_assignments.StationDefense.HasValue)
            {
                foreach (EnemyWingGroup group in _assignments.OuterGroups)
                {
                    RecordRaidSkip(group, "holding");
                }

                return;
            }
            // Zone macro rule 3: bombers strike inside their zone first (satellites before mines), then raid mines.
            AssignZoneStrike(_assignments.CenterGroup);
            foreach (EnemyWingGroup group in _assignments.OuterGroups)
            {
                AssignZoneStrike(group);
            }
            // Center bombers with nothing to strike at the center raid mines like the outer groups' bombers.
            AssignMineRaid(_assignments.CenterGroup);
            foreach (EnemyWingGroup group in _assignments.OuterGroups)
            {
                AssignMineRaid(group);
            }
        }

        /// <summary>
        /// Bombers without a raid (no known mine, holding, not winnable) attack the hostile ship nearest them that own
        /// ships are attacking. With no such ship fight they hold at the center of the nearest own held zone (home when
        /// none is held) instead of joining a fight on a defended pad.
        /// </summary>
        internal void HoldIdleBombers(List<ISquadronFacade> idleBombers, Vector3 home)
        {
            if (idleBombers.Count == 0)
            {
                return;
            }

            for (int i = idleBombers.Count - 1; i >= 0; i--)
            {
                ISquadronFacade bomber = idleBombers[i];
                if (!TryFindShipFightTarget(bomber.WorldPosition, out IEntity target))
                {
                    continue;
                }

                _assignments.BomberStrikes[bomber] = target;
                idleBombers.RemoveAt(i);
            }
            if (idleBombers.Count == 0)
            {
                return;
            }

            Vector3 hold = home;
            float nearest = float.PositiveInfinity;
            foreach (ReinforcementZone zone in _zones.Zones)
            {
                if (!zone.IsCapturable || !_playerRoster.IsAllied(zone.Owner, _owner.Id))
                {
                    continue;
                }

                float distance = EnemyZoneGeometry.PlanarDistanceSquared(zone.Center, idleBombers[0].WorldPosition);
                if (distance >= nearest)
                {
                    continue;
                }

                nearest = distance;
                hold = ToVector(ToPoint(zone.Center));
            }
            foreach (ISquadronFacade bomber in idleBombers)
            {
                _assignments.BomberHolds[bomber] = hold;
            }
        }

        /// <summary>The visible hostile ship nearest <paramref name="origin"/> that an own ship has an attack order on.</summary>
        internal bool TryFindShipFightTarget(Vector3 origin, out IEntity target)
        {
            target = null;
            float nearest = float.PositiveInfinity;
            IReadOnlyList<AiWorldSnapshot.Entry> owned = _worldSnapshot.GetOwnedUnits(_owner.Id);
            for (int i = 0; i < owned.Count; i++)
            {
                AiWorldSnapshot.Entry entry = owned[i];
                if (!entry.UnitTypeId.IsShip || entry.Entity.Status.IsDestroyed)
                {
                    continue;
                }

                IUnitOrderObserverFacade orders = entry.Entity.GetFacade<IUnitOrderObserverFacade>();
                IEntity attacked = orders.AttackTarget;
                if (orders.CurrentOrder != UnitOrderType.Attack || attacked == null || attacked.Status.IsDestroyed ||
                    !_playerRoster.IsHostile(_owner.Id, attacked.Owner) ||
                    !attacked.TryGetFacade(out IUnitTypeFacade type) || !type.UnitTypeId.IsShip ||
                    !_vision.IsVisible(_owner.Id, attacked))
                {
                    continue;
                }

                float distance = EnemyZoneGeometry.PlanarDistanceSquared(attacked.GetFacade<IEntityTransformFacade>().Transform.position, origin);
                if (distance >= nearest)
                {
                    continue;
                }

                nearest = distance;
                target = attacked;
            }
            return target != null;
        }

        /// <summary>
        /// Hostile force at a capture target: known hostile units in reach plus visible armed structures (satellites,
        /// defend platforms). Wings go in only when they are at least an even match for it.
        /// </summary>
        internal void FillTargetDefenders(Vector3 target, ForceComposition defenders)
        {
            _ratedTarget = target;
            _forceBuilder.BuildKnown(defenders, _intel, BattleClock.CurrentElapsed, _includeTargetDefender);
            EnemyStructureScan.AddArmedStructures(defenders, _worldSnapshot, _playerRoster, _vision,
                _forceBuilder, _intel, _owner.Id, target, EnemyZoneObjectiveCollector.DEFENDER_REACH);
        }

        // A wing counts at its current strength: type profile, surviving craft and remaining hull.
        internal void AddWingForce(ISquadronFacade squadron, ForceComposition force) =>
            _forceBuilder.AddUnit(force, _entityLocator.GetEntity(squadron.EntityId));

        /// <summary>
        /// A group's raiders go together to the known hostile mine with the best damage per distance that they at least
        /// match together with whatever covers it: a group without a zone with all its wings, a group holding a zone
        /// once it has a bomber. With bombers along, the fighters guard them (zone macro rule 4). One group per mine.
        /// Bombers never go alone; a mine the group cannot beat waits for the group.
        /// </summary>
        private void AssignMineRaid(EnemyWingGroup group)
        {
            _raidWings.Clear();
            float damage = 0f;
            bool hasBomber = false;
            foreach (ISquadronFacade wing in group.Members)
            {
                if (_assignments.Raids.ContainsKey(wing) || _assignments.BomberEscorts.ContainsKey(wing))
                {
                    continue;
                }

                UnitCombatProfile profile = _assignments.Squadrons[wing].Profile;
                float structureDamage = profile.HullDps(ShipClass.Structure) + profile.PiercingDps(ShipClass.Structure);
                hasBomber |= profile.ShipClass == ShipClass.Bomber && structureDamage > 0f;
                _raidWings.Add(wing);
                damage += structureDamage;
            }
            if (damage <= 0f || group.Zone != null && !hasBomber)
            {
                _raidWings.Clear();
                RecordRaidSkip(group, "noBombers");
                return;
            }
            // Zone macro rule 4: with bombers along, the fighters fly as their guard, not onto the mine.
            if (hasBomber)
            {
                CollectStrikeWings(group);
                _raidWings.Clear();
                _raidWings.AddRange(_raidBombers);
                _raidWings.AddRange(_raidEscorts);
            }

            _raidForce.Clear();
            foreach (ISquadronFacade wing in _raidWings)
            {
                AddWingForce(wing, _raidForce);
            }

            Vector3 origin = _raidWings[0].WorldPosition;
            HostileSighting best = default;
            float bestScore = 0f;
            bool anyMine = false;
            foreach (HostileSighting mine in _intel.Mines)
            {
                if (_reservedRaidTargets.Contains(mine.EntityId) ||
                    !_entityLocator.TryGetEntity(mine.EntityId, out IEntity target) ||
                    !_playerRoster.IsHostile(_owner.Id, target.Owner) || target.Status.IsDestroyed)
                {
                    continue;
                }

                anyMine = true;
                Vector3 position = ToVector(mine.Position);
                float score = damage / Mathf.Max(1f, Mathf.Sqrt(EnemyZoneGeometry.PlanarDistanceSquared(origin, position)));
                if (score <= bestScore || !WinsRaid(position))
                {
                    continue;
                }

                best = mine;
                bestScore = score;
            }
            if (bestScore <= 0f)
            {
                RecordRaidSkip(group, anyMine ? "notWinnable" : "noKnownMine");
                return;
            }
            _raidSkipReasons.Remove(group);
            _reservedRaidTargets.Add(best.EntityId);
            if (hasBomber)
            {
                AssignStrike(best);
            }
            else
            {
                foreach (ISquadronFacade wing in _raidWings)
                {
                    _assignments.Raids.Add(wing, best);
                }
            }
        }

        /// <summary>
        /// Zone macro rule 3: the group's idle bombers, guarded by its escort fighters, strike the first target of its
        /// zone they at least match together with whatever covers it: built visible armed structures before known
        /// mines, the most damage to fighters first (anti-fighter satellites), then the nearest.
        /// </summary>
        private void AssignZoneStrike(EnemyWingGroup group)
        {
            ReinforcementZone zone = group.Zone;
            if (zone == null)
            {
                return;
            }

            CollectStrikeWings(group);
            if (_raidBombers.Count == 0)
            {
                return;
            }

            Vector3 origin = _raidBombers[0].WorldPosition;
            _strikeTargets.Clear();
            IReadOnlyList<AiWorldSnapshot.Entry> structures = _worldSnapshot.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = structures[i];
                // Built and standing: a platform still without units is not worth a bomb run yet.
                if (_reservedRaidTargets.Contains(entry.Id) || !entry.Entity.Status.HasUnits ||
                    !EnemyZoneGeometry.IsInZone(zone, entry.Position) ||
                    !EnemyStructureScan.IsKnownArmedHostileStructure(entry, _playerRoster, _vision, _intel, _owner.Id))
                {
                    continue;
                }

                UnitCombatProfile platform =
                    _profileCatalog.GetPlatform(entry.Entity.GetFacade<IDefendPlatformTypeFacade>().Type);
                var sighting = new HostileSighting(entry.Id, default, entry.Owner, ToPoint(entry.Position),
                    entry.Entity.Health().Hull, entry.Entity.Health().Shields, 1f, BattleClock.CurrentElapsed);
                _strikeTargets.Add(new StrikeTarget(sighting, entry.Entity, false,
                    platform.HullDps(ShipClass.Fighter) + platform.PiercingDps(ShipClass.Fighter),
                    EnemyZoneGeometry.PlanarDistanceSquared(origin, entry.Position)));
            }
            foreach (HostileSighting mine in _intel.Mines)
            {
                Vector3 position = ToVector(mine.Position);
                if (_reservedRaidTargets.Contains(mine.EntityId) || !EnemyZoneGeometry.IsInZone(zone, position) ||
                    !_entityLocator.TryGetEntity(mine.EntityId, out IEntity target) ||
                    !_playerRoster.IsHostile(_owner.Id, target.Owner) || target.Status.IsDestroyed)
                {
                    continue;
                }

                _strikeTargets.Add(new StrikeTarget(mine, null, true, 0f,
                    EnemyZoneGeometry.PlanarDistanceSquared(origin, position)));
            }
            if (_strikeTargets.Count == 0)
            {
                RecordStrikeSkip(group, "noTarget");
                return;
            }
            _strikeTargets.Sort(_compareStrikeTargets);

            _raidForce.Clear();
            foreach (ISquadronFacade wing in _raidBombers)
            {
                AddWingForce(wing, _raidForce);
            }

            foreach (ISquadronFacade wing in _raidEscorts)
            {
                AddWingForce(wing, _raidForce);
            }

            foreach (StrikeTarget target in _strikeTargets)
            {
                Vector3 position = ToVector(target.Sighting.Position);
                if (target.Structure != null ? !WinsStrike(target.Structure, position) : !WinsRaid(position))
                {
                    continue;
                }

                _strikeSkipReasons.Remove(group);
                _reservedRaidTargets.Add(target.Sighting.EntityId);
                AssignStrike(target.Sighting);
                return;
            }
            RecordStrikeSkip(group, "notWinnable");
        }

        /// <summary>
        /// The group's bombers not yet on a raid into <see cref="_raidBombers"/>, and the fighter wings the zone macro
        /// sends as their guard into <see cref="_raidEscorts"/>. Hangar wings never escort: a guard order would hand
        /// them back to their carrier rules.
        /// </summary>
        private void CollectStrikeWings(EnemyWingGroup group)
        {
            _raidBombers.Clear();
            _raidEscorts.Clear();
            foreach (ISquadronFacade wing in group.Members)
            {
                if (!_assignments.Raids.ContainsKey(wing) &&
                    _assignments.Squadrons[wing].Profile.ShipClass == ShipClass.Bomber)
                {
                    _raidBombers.Add(wing);
                }
            }

            int wanted = EnemyWingZoneMacro.EscortsWanted(_raidBombers.Count, group.Zone != null);
            foreach (ISquadronFacade wing in group.Members)
            {
                CommandedSquadron commanded = _assignments.Squadrons[wing];
                if (commanded.Profile.ShipClass == ShipClass.Bomber || commanded.IsHangarLaunched ||
                    _assignments.Raids.ContainsKey(wing) || _assignments.BomberEscorts.ContainsKey(wing))
                {
                    continue;
                }

                if (EnemyWingZoneMacro.PickJob(commanded.Profile.ShipClass, true, _raidEscorts.Count, wanted,
                        group.ZoneSquadrons.Count > 0, group.HasCaptureWork) == EnemyWingZoneJob.EscortBombers)
                {
                    _raidEscorts.Add(wing);
                }
            }
        }

        // The collected bombers strike the target; each escort guards one of them.
        private void AssignStrike(HostileSighting target)
        {
            foreach (ISquadronFacade bomber in _raidBombers)
            {
                _assignments.Raids.Add(bomber, target);
            }

            for (int i = 0; i < _raidEscorts.Count; i++)
            {
                _assignments.BomberEscorts.Add(_raidEscorts[i], _raidBombers[i % _raidBombers.Count]);
            }
        }

        private readonly struct StrikeTarget
        {
            public readonly HostileSighting Sighting;
            /// <summary>The structure struck; null for a mine.</summary>
            public readonly IEntity Structure;
            public readonly bool IsMine;
            public readonly float FighterDps;
            public readonly float Distance;

            public StrikeTarget(HostileSighting sighting, IEntity structure, bool isMine, float fighterDps,
                float distance)
            {
                Sighting = sighting;
                Structure = structure;
                IsMine = isMine;
                FighterDps = fighterDps;
                Distance = distance;
            }
        }

        /// <summary>Why a group's mine raid did not start; one row each time the reason changes.</summary>
        private void RecordRaidSkip(EnemyWingGroup group, string reason)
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

        /// <summary>Why a group's bombers struck nothing in their zone; one row each time the reason changes.</summary>
        private void RecordStrikeSkip(EnemyWingGroup group, string reason)
        {
            if (_strikeSkipReasons.TryGetValue(group, out string last) && last == reason)
            {
                return;
            }

            _strikeSkipReasons[group] = reason;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "zoneStrikeSkip",
                FormattableString.Invariant(
                    $"reason={reason};group={GroupLabel(group)};bombers={_raidBombers.Count};escorts={_raidEscorts.Count};targets={_strikeTargets.Count}"));
        }

        // "A" for the center group, "B<index>" for an outer group, as in the wingJobs row.
        private string GroupLabel(EnemyWingGroup group) => group == _assignments.CenterGroup
            ? "A"
            : FormattableString.Invariant($"B{_assignments.OuterGroups.IndexOf(group)}");

        /// <summary>
        /// The strikers in <see cref="_raidForce"/> at least match the structure itself and the known hostile units in
        /// reach. Other platforms nearby are left out: rated against a whole satellite field (dozens at the center,
        /// all within <see cref="EnemyZoneObjectiveCollector.DEFENDER_REACH"/>) no strike ever started (battle
        /// 20261207_152659: 0 structure strikes); the anti-fighter-first order clears the worst cover first.
        /// </summary>
        private bool WinsStrike(IEntity structure, Vector3 position)
        {
            _raidDefenders.Clear();
            _ratedTarget = position;
            _forceBuilder.BuildKnown(_raidDefenders, _intel, BattleClock.CurrentElapsed, _includeTargetDefender);
            _forceBuilder.AddStructure(_raidDefenders, structure);
            return CombatMatchup.Advantage(_raidForce, _raidDefenders) >= EVEN_FIGHT;
        }

        // The raiders in _raidForce at least match the units and armed structures at the mine.
        private bool WinsRaid(Vector3 mine)
        {
            _raidDefenders.Clear();
            FillTargetDefenders(mine, _raidDefenders);
            return _raidDefenders.IsEmpty || CombatMatchup.Advantage(_raidForce, _raidDefenders) >= EVEN_FIGHT;
        }

        private bool IncludeTargetDefender(HostileSighting sighting) =>
            _playerRoster.IsHostile(_owner.Id, sighting.Owner) &&
            EnemyZoneGeometry.PlanarDistanceSquared(ToVector(sighting.Position), _ratedTarget) <=
            EnemyZoneObjectiveCollector.DEFENDER_REACH * EnemyZoneObjectiveCollector.DEFENDER_REACH;

    }
}
