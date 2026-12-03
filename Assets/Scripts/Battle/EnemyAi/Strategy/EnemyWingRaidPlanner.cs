using EmpireAtWar.Battle.Health;
using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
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
    /// <see cref="EnemySquadronCommander"/>'s raids: outer groups raid known hostile mines, then the hostile
    /// satellites of their zone; idle bombers strike the ship fight or hold. Also rates the hostile force at a target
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
        private readonly ForceComposition _raidForce = new ForceComposition();
        private readonly ForceComposition _raidDefenders = new ForceComposition();
        private readonly List<ISquadronFacade> _raidWings = new List<ISquadronFacade>();
        private readonly Dictionary<EnemyWingGroup, string> _raidSkipReasons = new Dictionary<EnemyWingGroup, string>();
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
            IVisionService vision)
        {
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
        /// Outer groups raid known hostile mines: a group without a zone with all its wings, bombers at any time,
        /// always together. Bombers left without a mine then hit the hostile satellites of their zone
        /// (mine → satellites → relay).
        /// A wing raids a mine only when it at least matches the units and armed structures there (the power rule);
        /// no blanket structure-near-route block applies. One wing per mine, best damage per distance first.
        /// </summary>
        internal void AssignRaiders()
        {
            _assignments.Raids.Clear();
            _reservedRaidTargets.Clear();
            if (_assignments.StationDefense.HasValue)
            {
                foreach (EnemyWingGroup group in _assignments.OuterGroups) RecordRaidSkip(group, "holding");
                return;
            }
            foreach (EnemyWingGroup group in _assignments.OuterGroups) AssignMineRaid(group);
            foreach (EnemyWingGroup group in _assignments.OuterGroups) AssignSatelliteRaid(group);
        }

        /// <summary>
        /// Bombers without a raid (no known mine, holding, not winnable) attack the hostile ship nearest them that own
        /// ships are attacking. With no such ship fight they hold at the centre of the nearest own held zone (home when
        /// none is held) instead of joining a fight on a defended pad.
        /// </summary>
        internal void HoldIdleBombers(List<ISquadronFacade> idleBombers, Vector3 home)
        {
            if (idleBombers.Count == 0) return;
            for (int i = idleBombers.Count - 1; i >= 0; i--)
            {
                ISquadronFacade bomber = idleBombers[i];
                if (!TryFindShipFightTarget(bomber.WorldPosition, out IEntity target)) continue;
                _assignments.BomberStrikes[bomber] = target;
                idleBombers.RemoveAt(i);
            }
            if (idleBombers.Count == 0) return;
            Vector3 hold = home;
            float nearest = float.PositiveInfinity;
            foreach (ReinforcementZone zone in _zones.Zones)
            {
                if (!zone.IsCapturable || !_playerRoster.IsAllied(zone.Owner, _owner.Id)) continue;
                float distance = PlanarDistanceSquared(zone.Center, idleBombers[0].WorldPosition);
                if (distance >= nearest) continue;
                nearest = distance;
                hold = ToVector(ToPoint(zone.Center));
            }
            foreach (ISquadronFacade bomber in idleBombers) _assignments.BomberHolds[bomber] = hold;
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
                if (!entry.UnitTypeId.IsShip || entry.Entity.Status.IsDestroyed) continue;
                IUnitOrderObserverFacade orders = entry.Entity.GetFacade<IUnitOrderObserverFacade>();
                IEntity attacked = orders.AttackTarget;
                if (orders.CurrentOrder != UnitOrderType.Attack || attacked == null || attacked.Status.IsDestroyed ||
                    !_playerRoster.IsHostile(_owner.Id, attacked.Owner) ||
                    !attacked.TryGetFacade(out IUnitTypeFacade type) || !type.UnitTypeId.IsShip ||
                    !_vision.IsVisible(_owner.Id, attacked)) continue;
                float distance = PlanarDistanceSquared(attacked.GetFacade<IEntityTransformFacade>().Transform.position, origin);
                if (distance >= nearest) continue;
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
            _forceBuilder.BuildKnown(defenders, _intel, Time.time, _includeTargetDefender);
            EnemyZoneObjectiveCollector.AddArmedStructures(defenders, _worldSnapshot, _playerRoster, _vision,
                _forceBuilder, _intel, _owner.Id, target, EnemyZoneObjectiveCollector.DEFENDER_REACH);
        }

        // A wing counts at its current strength: type profile, surviving craft and remaining hull.
        internal void AddWingForce(ISquadronFacade squadron, ForceComposition force) =>
            _forceBuilder.AddUnit(force, _entityLocator.GetEntity(squadron.EntityId));

        /// <summary>
        /// A group's raiders go together to the known hostile mine with the best damage per distance that they at least
        /// match together with whatever covers it: a group without a zone with all its wings, a group holding a zone
        /// once it has a bomber, then with its fighters as escort. One group per mine. Bombers never go alone; a mine
        /// the group cannot beat waits for the group.
        /// </summary>
        private void AssignMineRaid(EnemyWingGroup group)
        {
            _raidWings.Clear();
            float damage = 0f;
            bool hasBomber = false;
            foreach (ISquadronFacade wing in group.Members)
            {
                if (_assignments.Raids.ContainsKey(wing)) continue;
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

            _raidForce.Clear();
            foreach (ISquadronFacade wing in _raidWings) AddWingForce(wing, _raidForce);
            Vector3 origin = _raidWings[0].WorldPosition;
            HostileSighting best = default;
            float bestScore = 0f;
            bool anyMine = false;
            foreach (HostileSighting mine in _intel.Mines)
            {
                if (_reservedRaidTargets.Contains(mine.EntityId) ||
                    !_entityLocator.TryGetEntity(mine.EntityId, out IEntity target) ||
                    !_playerRoster.IsHostile(_owner.Id, target.Owner) || target.Status.IsDestroyed) continue;
                anyMine = true;
                Vector3 position = ToVector(mine.Position);
                float score = damage / Mathf.Max(1f, Mathf.Sqrt(PlanarDistanceSquared(origin, position)));
                if (score <= bestScore || !WinsRaid(position)) continue;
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
            foreach (ISquadronFacade wing in _raidWings) _assignments.Raids.Add(wing, best);
        }

        /// <summary>
        /// The group's idle bombers, escorted by its idle fighters, go together after the visible hostile satellite
        /// nearest them (inside the group's zone while it has one) when together they at least match it and whatever
        /// else covers it.
        /// </summary>
        private void AssignSatelliteRaid(EnemyWingGroup group)
        {
            _raidWings.Clear();
            bool hasBomber = false;
            foreach (ISquadronFacade wing in group.Members)
            {
                if (_assignments.Raids.ContainsKey(wing)) continue;
                hasBomber |= _assignments.Squadrons[wing].Profile.ShipClass == ShipClass.Bomber;
                _raidWings.Add(wing);
            }
            if (!hasBomber) return;

            Vector3 origin = _raidWings[0].WorldPosition;
            AiWorldSnapshot.Entry best = default;
            float bestDistance = float.PositiveInfinity;
            IReadOnlyList<AiWorldSnapshot.Entry> structures = _worldSnapshot.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = structures[i];
                if (!EnemyZoneObjectiveCollector.IsArmedHostileStructure(entry, _playerRoster, _vision, _owner.Id) ||
                    group.Zone != null && !EnemyShipTaskGroupPlanner.IsInZone(group.Zone, entry.Position)) continue;
                float distance = PlanarDistanceSquared(origin, entry.Position);
                if (distance >= bestDistance) continue;
                best = entry;
                bestDistance = distance;
            }
            if (float.IsPositiveInfinity(bestDistance)) return;

            _raidForce.Clear();
            foreach (ISquadronFacade wing in _raidWings) AddWingForce(wing, _raidForce);
            _raidDefenders.Clear();
            FillTargetDefenders(best.Position, _raidDefenders);
            if (CombatMatchup.Advantage(_raidForce, _raidDefenders) < EVEN_FIGHT) return;
            var sighting = new HostileSighting(best.Id, default, best.Owner, ToPoint(best.Position),
                best.Entity.Health().Hull, best.Entity.Health().Shields, 1f, Time.time);
            foreach (ISquadronFacade wing in _raidWings) _assignments.Raids.Add(wing, sighting);
        }

        /// <summary>Why a group's mine raid did not start; one row each time the reason changes.</summary>
        private void RecordRaidSkip(EnemyWingGroup group, string reason)
        {
            if (_raidSkipReasons.TryGetValue(group, out string last) && last == reason) return;
            _raidSkipReasons[group] = reason;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "raidSkip",
                FormattableString.Invariant(
                    $"reason={reason};group={_assignments.OuterGroups.IndexOf(group)};wings={group.Members.Count};knownMines={_intel.Mines.Count}"));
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
            PlanarDistanceSquared(ToVector(sighting.Position), _ratedTarget) <=
            EnemyZoneObjectiveCollector.DEFENDER_REACH * EnemyZoneObjectiveCollector.DEFENDER_REACH;

        private static float PlanarDistanceSquared(Vector3 a, Vector3 b)
        {
            Vector3 offset = a - b;
            offset.y = 0f;
            return offset.sqrMagnitude;
        }
    }
}
