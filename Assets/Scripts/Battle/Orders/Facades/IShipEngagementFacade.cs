using EmpireAtWar.Battle.Entities;
using UnityEngine;
using EmpireAtWar.Battle.Orders;

namespace EmpireAtWar.Battle.Orders
{
    /// <summary>
    /// Read-only view of what a ship fights right now, for order filters: the AI keeps the order of a ship that has
    /// an enemy in held weapon reach (battle 2026-11-30: ~600 turn-backs followed an AI order to a fighting ship).
    /// </summary>
    public interface IShipEngagementFacade : IEntityFacade
    {
        Vector3 WorldPosition { get; }

        /// <summary>The nearest non-strikecraft enemy on radar inside held weapon reach; false when none.</summary>
        bool TryGetNearestEnemyInHeldReach(out Vector3 enemyPosition);

        /// <summary>The enemy is inside this ship's held weapon reach.</summary>
        bool IsInHeldReach(IEntity enemy);

        /// <summary>
        /// Seconds since the ship's current order was issued, by any issuer (AI, player or the ship itself).
        /// </summary>
        float CurrentOrderAge { get; }

        /// <summary>Telemetry only: an order of <paramref name="refused"/> type was not sent to this ship.</summary>
        /// <param name="reason"><c>engaged</c> (enemy in held reach) or <c>dwell</c> (order too recent).</param>
        void NoteOrderKept(UnitOrderType refused, string reason);
    }
}
