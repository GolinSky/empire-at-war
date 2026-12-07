using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Players;
using System.Collections.Generic;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemySquadronCommander"/>'s escorts: rates the hostile strikecraft near own ships, orders the
    /// threatened ships and picks the carrier wings that escort them.
    /// </summary>
    internal sealed class EnemyWingEscortPlanner
    {
        /// <summary>Escorts stop being added once they match the hostile strikecraft (advantage 1).</summary>
        private const float EVEN_FIGHT = 1f;

        /// <summary>Hostile strikecraft within this planar distance of an own ship count toward its escort need.</summary>
        private const float ESCORT_THREAT_RADIUS = 2000f;

        private readonly EnemyWingAssignments _assignments;
        private readonly PlayerSlot _owner;
        private readonly IEntityLocator _entityLocator;
        private readonly IPlayerRoster _playerRoster;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly HostileIntelModel _intel;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly ForceComposition _squadronForce = new ForceComposition();
        private readonly ForceComposition _escortForce = new ForceComposition();
        private readonly List<Vector3> _ownShipPositions = new List<Vector3>();
        private readonly List<KeyValuePair<ISquadronFacade, float>> _escortCandidates =
            new List<KeyValuePair<ISquadronFacade, float>>();

        internal ForceComposition HostileStrikecraft { get; } = new ForceComposition();
        internal ForceComposition HostileShips { get; } = new ForceComposition();

        internal EnemyWingEscortPlanner(
            EnemyWingAssignments assignments,
            PlayerSlot owner,
            IEntityLocator entityLocator,
            IPlayerRoster playerRoster,
            ForceCompositionBuilder forceBuilder,
            HostileIntelModel intel,
            AiWorldSnapshot worldSnapshot)
        {
            _assignments = assignments;
            _owner = owner;
            _entityLocator = entityLocator;
            _playerRoster = playerRoster;
            _forceBuilder = forceBuilder;
            _intel = intel;
            _worldSnapshot = worldSnapshot;
        }

        /// <summary>
        /// Rebuilds the hostile strikecraft and ship forces and orders own ships by how much damage
        /// the hostile strikecraft deal to their class.
        /// </summary>
        internal void AssessThreats()
        {
            PlayerId self = _owner.Id;
            float now = BattleClock.CurrentElapsed;
            _ownShipPositions.Clear();
            IReadOnlyList<AiWorldSnapshot.Entry> owned = _worldSnapshot.GetOwnedUnits(self);
            for (int i = 0; i < owned.Count; i++)
            {
                if (owned[i].UnitTypeId.IsShip)
                {
                    _ownShipPositions.Add(owned[i].Position);
                }
            }

            // Only strikecraft that can reach an own ship need escorts; distant wings are not a local threat.
            _forceBuilder.BuildKnown(HostileStrikecraft, _intel, now, sighting =>
                sighting.UnitTypeId.IsSquadron && _playerRoster.IsHostile(self, sighting.Owner) &&
                IsNearOwnShip(ToVector(sighting.Position)));
            _forceBuilder.BuildKnown(HostileShips, _intel, now, sighting => sighting.UnitTypeId.IsShip);
            List<IEntity> escortTargets = _assignments.EscortTargets;
            escortTargets.Clear();
            _assignments.NextEscortTarget = 0;
            if (HostileStrikecraft.IsEmpty)
            {
                return;
            }

            for (int i = 0; i < owned.Count; i++)
            {
                AiWorldSnapshot.Entry entry = owned[i];
                if (entry.UnitTypeId.IsShip &&
                    StrikecraftThreat(entry.Entity) > 0f &&
                    HasHostileStrikecraftNear(entry.Position, now))
                {
                    escortTargets.Add(entry.Entity);
                }
            }

            escortTargets.Sort((first, second) =>
            {
                int byThreat = StrikecraftThreat(second).CompareTo(StrikecraftThreat(first));
                return byThreat != 0
                    ? byThreat
                    : (second.Health().Hull + second.Health().Shields)
                    .CompareTo(first.Health().Hull + first.Health().Shields);
            });
        }

        /// <summary>
        /// Picks the best anti-strikecraft carrier wings, in order, until together they match the hostile strikecraft.
        /// Group wings capture and are never escorts.
        /// </summary>
        internal void AssignEscorts()
        {
            HashSet<ISquadronFacade> escorts = _assignments.Escorts;
            escorts.Clear();
            if (_assignments.EscortTargets.Count == 0)
            {
                return;
            }

            _escortCandidates.Clear();
            foreach (KeyValuePair<ISquadronFacade, CommandedSquadron> pair in _assignments.Squadrons)
            {
                if (pair.Value.IsHangarLaunched && !_assignments.Raids.ContainsKey(pair.Key) &&
                    !_assignments.IsGrouped(pair.Key) &&
                    TryRateEscort(pair.Value.Profile, out float timeToClearStrikecraft))
                {
                    _escortCandidates.Add(new KeyValuePair<ISquadronFacade, float>(pair.Key, timeToClearStrikecraft));
                }
            }

            _escortCandidates.Sort((first, second) => first.Value.CompareTo(second.Value));
            _escortForce.Clear();
            foreach (KeyValuePair<ISquadronFacade, float> candidate in _escortCandidates)
            {
                if (CombatMatchup.Advantage(_escortForce, HostileStrikecraft) >= EVEN_FIGHT)
                {
                    return;
                }

                // Damaged escorts count at their current strength, like ordinary fleet estimates.
                _forceBuilder.AddUnit(_escortForce, _entityLocator.GetEntity(candidate.Key.EntityId));
                escorts.Add(candidate.Key);
            }
        }

        private bool IsNearOwnShip(Vector3 position)
        {
            foreach (Vector3 ship in _ownShipPositions)
            {
                if (EnemyZoneGeometry.PlanarDistanceSquared(ship, position) <= ESCORT_THREAT_RADIUS * ESCORT_THREAT_RADIUS)
                {
                    return true;
                }
            }

            return false;
        }

        private bool HasHostileStrikecraftNear(Vector3 position, float now)
        {
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (sighting.UnitTypeId.IsSquadron && _playerRoster.IsHostile(_owner.Id, sighting.Owner) &&
                    _intel.GetConfidence(sighting, now) > 0f &&
                    EnemyZoneGeometry.PlanarDistanceSquared(position, ToVector(sighting.Position)) <=
                    ESCORT_THREAT_RADIUS * ESCORT_THREAT_RADIUS)
                {
                    return true;
                }
            }
            return false;
        }

        private float StrikecraftThreat(IEntity ship)
        {
            ShipClass shipClass = ship.Status.ShipClass;
            return HostileStrikecraft.HullDps(shipClass) + HostileStrikecraft.PiercingDps(shipClass);
        }

        /// <summary>A squadron suits escort duty when it clears hostile strikecraft faster than hostile ships.</summary>
        private bool TryRateEscort(UnitCombatProfile profile, out float timeToClearStrikecraft)
        {
            _squadronForce.Clear();
            _squadronForce.AddNew(profile, false);
            timeToClearStrikecraft = CombatMatchup.TimeToDestroy(_squadronForce, HostileStrikecraft);
            return HostileShips.IsEmpty ||
                   timeToClearStrikecraft <= CombatMatchup.TimeToDestroy(_squadronForce, HostileShips);
        }

    }
}
