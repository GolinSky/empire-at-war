using EmpireAtWar.Battle.Entities;
using UnityEngine;
using EmpireAtWar.Battle.Orders;

namespace EmpireAtWar.Battle.Orders
{
    public interface IAttackMoveFacade : IEntityFacade
    {
        Vector3 WorldPosition { get; }
        float NavigationRadius { get; }
        float PaceSpeed { get; }
        /// <summary>Hull size order (<c>ShipClassExtensions.HullTier</c>); 0 for strikecraft.</summary>
        int HullTier { get; }
        /// <summary>Artillery or anti-strikecraft ship below BattleCruiser: never in the front row of a group.</summary>
        bool IsBackRow { get; }
        /// <summary>Distance at which most of the loadout fires on this class; 0 for strikecraft, which close in.</summary>
        float GetEngagementRange(ShipClass targetClass);

        void AttackMoveTo(Vector3 worldPosition, AttackMoveEngagement engagement, PaceCluster pace = null);
    }
}
