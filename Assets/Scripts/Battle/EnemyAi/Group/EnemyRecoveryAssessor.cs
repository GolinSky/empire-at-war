using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Feeds the player's <see cref="EnemyRecoveryAnchor"/> from the forces of the whole fleet (no group scope): the
    /// fleet advantage, whether it is weak in a local fight, and whether it still owns its station. One per context
    /// builder; called on the main builder only.
    /// </summary>
    internal sealed class EnemyRecoveryAssessor
    {
        private readonly PlayerSlot _owner;
        private readonly EnemyGroupForces _group;
        private readonly EnemyTargetFinder _targets;
        private readonly EnemyRouteSafety _routeSafety;
        private readonly EnemyRecoveryAnchor _recovery;

        public EnemyRecoveryAssessor(PlayerSlot owner, EnemyGroupForces group, EnemyTargetFinder targets,
            EnemyRouteSafety routeSafety, EnemyRecoveryAnchor recovery)
        {
            _owner = owner;
            _group = group;
            _targets = targets;
            _routeSafety = routeSafety;
            _recovery = recovery;
        }

        public void Update(Vector3 origin, IEntity ownBase, float now)
        {
            bool hasOwnStation = ownBase != null && ownBase.Owner == _owner.Id;
            bool inLocalFight = !_group.LocalThreatForce.IsEmpty;
            float fleetAdvantage = CombatMatchup.Advantage(_group.OwnTeamForce, _group.FocusTeamForce) /
                _group.GetHostileEconomyPressure(_targets.FindFocusEnemy(origin));
            float localAdvantage = CombatMatchup.Advantage(_group.LocalOwnForce, _group.LocalThreatForce);
            if (_group.OwnShips.Count == 0 && ownBase != null)
            {
                origin = ownBase.GetFacade<IEntityTransformFacade>().Transform.position;
            }

            bool weakInLocalFight = inLocalFight &&
                localAdvantage < EnemyAiDifficultyProfile.Get(_owner.Difficulty).RetreatAdvantage;
            _recovery.Update(origin, fleetAdvantage, weakInLocalFight, hasOwnStation, now,
                (position, radius) => _group.OwnShips.Count == 0 || _routeSafety.IsObjectiveSafe(origin, position, radius, true),
                !_group.FocusTeamForce.IsEmpty);
        }
    }
}
