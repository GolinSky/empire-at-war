using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;

namespace EmpireAtWar.Battle.EnemyAi
{
    public interface IEnemyPurchaseProcessor
    {
        /// <summary>A station upgrade is building; another cannot be bought until it completes.</summary>
        bool IsUpgradingStation { get; }
        /// <summary>A second-station upgrade is building; the next one waits until it completes.</summary>
        bool IsUpgradingSecondStation => false;
        bool HasActiveProduction => false;
        bool PriorityConstructionPending { get; set; }

        bool CanQueue(string requestId, int maxCount);
        float GetQueueRemainingTime(string requestId);

        /// <summary>
        /// A paid build of this ID waits behind the one in production. Builds of one ID run one at a time, so another
        /// purchase would only hold money and unit capacity until the queue reaches it.
        /// </summary>
        bool HasWaitingBuild(string requestId) => false;

        /// <summary>Paid builds: in production, waiting for a pipeline, or finished and waiting to land.</summary>
        IReadOnlyList<EnemyPendingBuild> PendingBuilds => Array.Empty<EnemyPendingBuild>();

        /// <summary>
        /// <see cref="CanQueue"/> as if the queued <paramref name="order"/> were cancelled first: its pipeline and queue
        /// slot count as free.
        /// </summary>
        bool CanQueueInPlaceOf(ShipUnitRequest order, string requestId, int maxCount) => CanQueue(requestId, maxCount);

        /// <summary>
        /// Cancels a ship order still in the queue (not finished): it leaves the queue, its reservation is released and
        /// its full price is refunded, as the queue refund for a saved fleet plan ship does.
        /// </summary>
        void CancelQueuedShip(ShipUnitRequest order) =>
            throw new NotSupportedException("This purchase processor keeps no build queue to cancel from.");

        void ReserveExternalPipeline(string requestId);
        void ReleaseExternalPipeline(string requestId);

        /// <summary>A station-bought platform is queued or under on-site construction (W50: one at a time).</summary>
        bool HasPlatformInProgress => false;

        void Purchase(UnitRequest unitRequest);

        /// <summary>
        /// Buys a platform; when its build completes, placement uses these purchase-time flags (see
        /// <see cref="IEnemyStructurePlacementService.TryGetDefensePosition(bool, bool, bool, out UnityEngine.Vector3)"/>).
        /// </summary>
        void PurchaseDefense(UnitRequest unitRequest, bool allowExtra, bool firstOnly) => Purchase(unitRequest);

        /// <summary>G5.4: a platform placed behind a besieged allied station when it is built.</summary>
        void PurchaseAllySiegePlatform(UnitRequest unitRequest) => Purchase(unitRequest);
    }
}
