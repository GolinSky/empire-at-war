using System;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemyProductionStrategy"/>'s purchase telemetry: rows for units bought outside the main choice, the unit
    /// being saved for and since when, and the N5 cap-spend row.
    /// </summary>
    internal sealed class EnemyPurchaseRecorder
    {
        private readonly IEnemyPurchaseProcessor _purchaseProcessor;
        private readonly IEconomyModelObserver _economyModel;
        private readonly IEnemyAiStateProvider _stateProvider;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly PlayerSlot _owner;

        private string _savingUnit = "";
        private float _savingSince = -1f;
        private string _lastCapSpend;

        internal EnemyPurchaseRecorder(
            IEnemyPurchaseProcessor purchaseProcessor,
            IEconomyModelObserver economyModel,
            IEnemyAiStateProvider stateProvider,
            EnemyStationPressureTracker stationPressure,
            PlayerSlot owner)
        {
            _purchaseProcessor = purchaseProcessor;
            _economyModel = economyModel;
            _stateProvider = stateProvider;
            _stationPressure = stationPressure;
            _owner = owner;
        }

        /// <summary>The unit being saved for; empty when none.</summary>
        internal string SavingUnit => _savingUnit;

        internal void TrackSaving(string unit)
        {
            if (_savingUnit == unit)
            {
                return;
            }

            _savingUnit = unit;
            _savingSince = BattleClock.CurrentElapsed;
        }

        /// <summary>A ship or a level was bought: nothing is saved for any more.</summary>
        internal void ClearSaving()
        {
            _savingUnit = "";
            _savingSince = -1f;
        }

        internal float GetSavingForSeconds() =>
            _savingSince >= 0f ? Mathf.Max(0f, BattleClock.CurrentElapsed - _savingSince) : 0f;

        /// <summary>A purchase row for a unit bought outside the main choice (surplus ship, scout, patrol wing, interceptor).</summary>
        internal void RecordExtraPurchase(UnitRequest request) =>
            EnemyAiTelemetry.RecordPurchase(_owner.Id, _owner.Faction, _stateProvider.CurrentState,
                EnemyProductionCategory.Ship, false, request.Id, request.FactionData.Price, _economyModel.Money,
                _stationPressure.IsStationCritical, 0f, _stationPressure.EstimatedTimeToLossSeconds,
                _savingUnit, GetSavingForSeconds());

        // N5: at the unit cap money buys no ship, so the platform interval no longer holds it back
        // (2026-11-26: an ally at 120/120 banked 67k → 256k in 530 s while placing three platforms).
        /// <summary>N5: at the unit cap, why money is not going into platforms; one row per change.</summary>
        internal void RecordCapSpend(bool hasDefenseSelection, bool canBuildDefense)
        {
            string key = FormattableString.Invariant(
                $"platformSelected={hasDefenseSelection};canBuild={canBuildDefense};inProgress={_purchaseProcessor.HasPlatformInProgress}");
            if (key == _lastCapSpend)
            {
                return;
            }

            _lastCapSpend = key;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "capSpend",
                FormattableString.Invariant($"{key};money={_economyModel.Money:F0}"));
        }
    }
}
