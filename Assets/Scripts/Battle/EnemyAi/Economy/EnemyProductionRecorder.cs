using System;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemyProductionService"/>'s telemetry: accepted and rejected purchases, the station row (every 15 s and
    /// on a change of station), reserve and queue refunds. One per production service; it owns the station row's next
    /// report time and the last station state.
    /// </summary>
    internal sealed class EnemyProductionRecorder
    {
        private const float STATION_REPORT_SECONDS = 15f;

        private readonly PlayerSlot _owner;
        private float _stationTelemetryAt;
        private bool _hadStation;
        private bool _ownedDock;

        internal EnemyProductionRecorder(PlayerSlot owner)
        {
            _owner = owner;
        }

        internal void PurchaseUnavailable(UnitRequest unitRequest) =>
            Record("purchaseRejected",
                $"unit={unitRequest.Id};reason=queue or production unavailable");

        internal void PurchaseAccepted(UnitRequest unitRequest, int population) =>
            Record("purchaseAccepted",
                $"unit={unitRequest.Id};population={population}");

        /// <summary>A second row beside <c>purchaseAccepted</c> for a ship only the Merchant Space Dock sells.</summary>
        internal void DockShipAccepted(UnitRequest unitRequest, EnemyFactionModel model)
        {
            if (EnemyAiTelemetry.Writes(EnemyAiTelemetry.DOCK_EVENT) && unitRequest is ShipUnitRequest ship && model.IsDockShip(ship.Key))
            {
                Record(EnemyAiTelemetry.DOCK_EVENT, FormattableString.Invariant(
                    $"event=bought;unit={ship.Id};price={ship.FactionData.Price};level={model.CurrentLevel}"));
            }
        }

        /// <summary>One row when this AI captures the Merchant Space Dock and one when it loses it.</summary>
        internal void DockOwnership(bool ownsDock, int level)
        {
            if (ownsDock == _ownedDock)
            {
                return;
            }

            _ownedDock = ownsDock;
            Record(EnemyAiTelemetry.DOCK_EVENT, FormattableString.Invariant(
                $"event={(ownsDock ? "captured" : "lost")};level={level}"));
        }

        internal void PurchaseOverCapacity(UnitRequest unitRequest, int population, int required) =>
            Record("purchaseRejected",
                $"unit={unitRequest.Id};reason=capacity or unit limit;population={population};required={required}");

        internal void PurchaseUnaffordable(UnitRequest unitRequest) =>
            Record("purchaseRejected",
                $"unit={unitRequest.Id};reason=insufficient credits");

        /// <summary>The station row: every <see cref="STATION_REPORT_SECONDS"/> and whenever the station appears or is lost.</summary>
        internal void Station(bool hasStation, IEntity station, bool defendHome, SecondStationLevelModel secondStation)
        {
            if (BattleClock.CurrentElapsed >= _stationTelemetryAt || hasStation != _hadStation)
            {
                Record("station",
                    hasStation ? FormattableString.Invariant($"entity={station.Id};hull={station.Health().Hull};shields={station.Health().Shields};defendHome={defendHome};secondLevel={(secondStation.IsBuilt ? secondStation.CurrentLevel : 0)}") : "No living production station.");
                _stationTelemetryAt = BattleClock.CurrentElapsed + STATION_REPORT_SECONDS;
                _hadStation = hasStation;
            }
        }

        internal void ReserveRefund(int needed, int freed, int refunded, float money) =>
            Record("reserveRefund", FormattableString.Invariant(
                $"needed={needed};freed={freed};ships={refunded};money={money:F0}"));

        internal void QueueRefund(float needed, float freed, int refunded, float savedPrice, float money) =>
            Record("queueRefund", FormattableString.Invariant(
                $"needed={needed:F0};freed={freed:F0};ships={refunded};savedPrice={savedPrice:F0};money={money:F0}"));

        private void Record(string kind, string details) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, kind, details);
    }
}
