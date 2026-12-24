using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Diagnostics;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Mining has no visible place to go: one fighter is bought to scout the fog for build space.
    /// The squadron commander flies a squadron to the scout target.
    /// </summary>
    internal sealed class EnemyScoutPurchase
    {
        private readonly EnemyPurchaseRules _rules;
        private readonly EnemyWingPicker _wings;
        private readonly EnemyFleetPlanPicker _plan;
        private readonly IEnemyStructurePlacementService _enemyStructurePlacementService;
        private readonly IEconomyModelObserver _economyModel;
        private readonly IUnitRequestFactory _requestFactory;
        private readonly IEnemyPurchaseProcessor _purchaseProcessor;
        private readonly EnemyPurchaseRecorder _recorder;
        private readonly PlayerSlot _owner;

        internal EnemyScoutPurchase(
            EnemyPurchaseRules rules,
            EnemyWingPicker wings,
            EnemyFleetPlanPicker plan,
            IEnemyStructurePlacementService enemyStructurePlacementService,
            IEconomyModelObserver economyModel,
            IUnitRequestFactory requestFactory,
            IEnemyPurchaseProcessor purchaseProcessor,
            EnemyPurchaseRecorder recorder,
            PlayerSlot owner)
        {
            _rules = rules;
            _wings = wings;
            _plan = plan;
            _enemyStructurePlacementService = enemyStructurePlacementService;
            _economyModel = economyModel;
            _requestFactory = requestFactory;
            _purchaseProcessor = purchaseProcessor;
            _recorder = recorder;
            _owner = owner;
        }

        internal bool TryBuy(int shipCount, bool needsMining, bool canPlaceStructure)
        {
            if (!needsMining ||
                canPlaceStructure ||
                _rules.CountReservedSquadrons() > 0 ||
                !_enemyStructurePlacementService.TryGetScoutTarget(out _) ||
                !_wings.TrySelectSquadron(shipCount, out KeyValuePair<SquadronType, FactionData> scout, captureWing: true) ||
                !_rules.IsAffordable(scout.Value) ||
                !_plan.LeavesSavedMoney("scout", UnitKeys.Get(scout.Key), scout.Value.Price))
            {
                return false;
            }

            UnitRequest request = _requestFactory.ConstructUnitRequest(scout.Value, scout.Key);
            if (DiagnosticsSwitches.DetailedConsoleLogs)
            {
                Debug.Log(
                $"[EnemyAI:Production] BattleTime={BattleClock.CurrentElapsed:F1}, Player={_owner.Id}:{FactionLogKeys.Get(_owner.Faction)}, Category=Scout, Unit={request.Id}, " +
                $"Cost={request.FactionData.Price}, Money={_economyModel.Money}");
            }

            _recorder.RecordExtraPurchase(request);
            _purchaseProcessor.Purchase(request);
            return true;
        }
    }
}
