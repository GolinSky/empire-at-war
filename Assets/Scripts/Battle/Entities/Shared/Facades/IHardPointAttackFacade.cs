using UnityEngine;
using EmpireAtWar.Battle.Orders;

namespace EmpireAtWar.Battle.Entities
{
    public interface IHardPointAttackFacade : IEntityFacade
    {
        /// <param name="pace">Shared by the moving units of one spatial cluster; units that do not pace ignore it.</param>
        void AttackHardPoint(IEntity target, int hardPointId, Vector3 formationOffset, PaceCluster pace = null);
    }
}
