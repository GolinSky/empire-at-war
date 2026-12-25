using EmpireAtWar.Battle.Health;
using System.Collections.Generic;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Platform.Diagnostics;
using UnityEngine;
using EmpireAtWar.Core;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Buys superweapon charges from spare money once the station level allows it, and fires a ready weapon
    /// after a difficulty-based delay at one of the most valuable visible player targets.
    /// </summary>
    public sealed class EnemySuperWeaponController : ITickable
    {
        private const float DECISION_INTERVAL = 5f;
        // Keep enough money aside that the superweapons never starve fleet production.
        private const float MONEY_RESERVE_MULTIPLIER = 2f;
        // Superweapons may take at most this share of everything the AI has earned, so players meet similar fleets.
        private const float MAX_SPEND_SHARE = 0.2f;

        private readonly ISuperWeaponFireService _superWeaponFireService;
        private readonly IEntityLocator _entities;
        private readonly IVisionService _vision;
        private readonly IProductionAccess _productionAccess;
        private readonly IEnemyPurchaseProcessor _production;
        private readonly SuperWeaponData _data;
        private readonly IPlayerRelations _relations;
        private readonly EnemyStationPressureTracker _stationPressure;

        private readonly SuperWeaponModel _model;
        private readonly PlayerSlot _owner;
        private readonly IEnemyEconomyObserver _factionModel;
        private readonly EconomyModel _economyModel;
        private readonly Dictionary<SuperWeaponType, float> _chargeTimeLeft =
            new Dictionary<SuperWeaponType, float>();
        private readonly List<SuperWeaponType> _charging = new List<SuperWeaponType>();
        private readonly List<(IEntity Entity, Vector3 Position, float Score)> _targets =
            new List<(IEntity, Vector3, float)>();

        private float _decisionTimer;
        private float _spent;
        private bool _hasFireDelay;
        private float _fireDelayLeft;

        public EnemySuperWeaponController(ISuperWeaponFireService superWeaponFireService, IEntityLocator entities,
            IVisionService vision,
            IProductionAccess productionAccess, SuperWeaponModel model, IEnemyEconomyObserver factionModel,
            EconomyModel economyModel,
            PlayerSlot owner, IEnemyPurchaseProcessor production, SuperWeaponData data,
            IPlayerRelations relations, EnemyStationPressureTracker stationPressure)
        {
            _owner = owner;
            _model = model;
            _factionModel = factionModel;
            _economyModel = economyModel;
            _superWeaponFireService = superWeaponFireService;
            _entities = entities;
            _vision = vision;
            _productionAccess = productionAccess;
            _production = production;
            _data = data;
            _relations = relations;
            _stationPressure = stationPressure;
        }

        public void Tick()
        {
            AdvanceCharging(Time.deltaTime);
            if (_hasFireDelay)
            {
                _fireDelayLeft -= Time.deltaTime;
            }

            _decisionTimer -= Time.deltaTime;
            if (_decisionTimer > 0f)
            {
                return;
            }

            _decisionTimer = DECISION_INTERVAL;

            foreach (KeyValuePair<SuperWeaponType, FactionData> option in _factionModel.SuperWeapons)
            {
                SuperWeaponState state = _model.GetState(option.Key);
                if (_model.CanFire(option.Key))
                {
                    TryFireAfterDelay(option.Key);
                }
                else if (state == SuperWeaponState.Unavailable && TryPurchase(option.Key, option.Value))
                {
                    // One purchase per decision so production gets the next look at the money.
                    return;
                }
            }
        }

        public float GetChargeTimeRemaining(SuperWeaponType type) => _chargeTimeLeft[type];

        public void RestoreCharging(SuperWeaponType type, float? timeLeft)
        {
            // Older saves kept the charging state but not its timer; restart the paid charge.
            _chargeTimeLeft[type] = timeLeft ?? _factionModel.SuperWeapons[type].BuildTime;
            _production.ReserveExternalPipeline(SuperWeaponKeys.Get(type));
        }

        public void AdvanceCharging(float deltaTime)
        {
            _charging.Clear();
            _charging.AddRange(_chargeTimeLeft.Keys);
            foreach (SuperWeaponType type in _charging)
            {
                float timeLeft = _chargeTimeLeft[type] - deltaTime;
                if (timeLeft > 0f)
                {
                    _chargeTimeLeft[type] = timeLeft;
                    continue;
                }

                _chargeTimeLeft.Remove(type);
                _production.ReleaseExternalPipeline(SuperWeaponKeys.Get(type));
                if (_productionAccess.HasHostBase)
                {
                    _model.CompleteCharging(type);
                    continue;
                }

                // Same rule as player production: a charge that completes without a station is refunded.
                _model.CancelCharging(type);
                _economyModel.Refund(_factionModel.SuperWeapons[type].Price);
                _spent -= _factionModel.SuperWeapons[type].Price;
            }
        }

        private bool TryPurchase(SuperWeaponType type, FactionData data)
        {
            if (_stationPressure.IsStationCritical || _production.PriorityConstructionPending || !_productionAccess.HasHostBase ||
                !_production.CanQueue(SuperWeaponKeys.Get(type), data.MaxCount) ||
                data.AvailableLevel > _factionModel.CurrentLevel ||
                _economyModel.Money < data.Price * MONEY_RESERVE_MULTIPLIER ||
                !IsWithinSpendShare(_spent, data.Price, _economyModel.TotalEarned, _factionModel.IsAtUnitCap) ||
                !_economyModel.TrySpend(data.Price))
            {
                return false;
            }

            _spent += data.Price;
            _model.StartCharging(type);
            _chargeTimeLeft[type] = data.BuildTime;
            _production.ReserveExternalPipeline(SuperWeaponKeys.Get(type));
            if (DiagnosticsSwitches.DetailedConsoleLogs)
            {
                Debug.Log($"[EnemyAI:SuperWeapon] BattleTime={BattleClock.CurrentElapsed:F1}, Player={_owner.Id}:{FactionLogKeys.Get(_owner.Faction)}, Purchased {SuperWeaponKeys.Get(type)}, Cost={data.Price}, Money={_economyModel.Money}, SpentShare={_spent / _economyModel.TotalEarned:F2}");
            }

            return true;
        }

        /// <summary>
        /// Superweapons take at most <see cref="MAX_SPEND_SHARE"/> of the earnings, except at the unit cap: money there
        /// buys no ship, so the share no longer keeps fleets even (2026-11-29 F8: 307k banked at 120/120, share 0.11).
        /// </summary>
        internal static bool IsWithinSpendShare(float spent, float price, float totalEarned, bool atUnitCap) =>
            atUnitCap || spent + price <= totalEarned * MAX_SPEND_SHARE;

        /// <summary>Waits like a player who has to notice the ready weapon and pick a target before firing.</summary>
        private void TryFireAfterDelay(SuperWeaponType type)
        {
            if (!_hasFireDelay)
            {
                EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(_owner.Difficulty);
                _fireDelayLeft = Random.Range(profile.SuperWeaponMinFireDelay, profile.SuperWeaponMaxFireDelay);
                _hasFireDelay = true;
                return;
            }

            if (_fireDelayLeft > 0f || !TryFire(type))
            {
                return;
            }

            _hasFireDelay = false;
        }

        private bool TryFire(SuperWeaponType type)
        {
            IEntity target = SelectTarget(type);
            if (target == null)
            {
                return false;
            }

            _model.Consume(type);
            _superWeaponFireService.Fire(_owner.Id, type, target);
            if (DiagnosticsSwitches.DetailedConsoleLogs)
            {
                Debug.Log($"[EnemyAI:SuperWeapon] BattleTime={BattleClock.CurrentElapsed:F1}, Player={_owner.Id}:{FactionLogKeys.Get(_owner.Faction)}, Fired {SuperWeaponKeys.Get(type)} at {target.Status.ShipClass} ({target.Id})");
            }

            return true;
        }

        /// <summary>
        /// A shield stripper picks the strongest shields; the other weapons hit the toughest hull, and area weapons
        /// also count the visible targets inside their blast. The pick is random among the best few by difficulty.
        /// </summary>
        private IEntity SelectTarget(SuperWeaponType type)
        {
            SuperWeaponProfile profile = _data.GetProfile(type);
            _targets.Clear();
            foreach (IEntity entity in _entities.Entities)
            {
                if (!_superWeaponFireService.CanTarget(_owner.Id, entity))
                {
                    continue;
                }

                Vector3 position = entity.GetFacade<IEntityTransformFacade>().Transform.position;
                if (!_vision.IsVisible(_owner.Id, entity))
                {
                    continue;
                }

                float score = profile.AiTargetsShields
                    ? entity.Health().Shields
                    : entity.Health().Hull;
                _targets.Add((entity, position, score));
            }

            if (_targets.Count == 0)
            {
                return null;
            }

            AddAreaScores(profile);
            _targets.Sort((a, b) => b.Score.CompareTo(a.Score));
            int choices = Mathf.Min(EnemyAiDifficultyProfile.Get(_owner.Difficulty).SuperWeaponTargetChoices,
                _targets.Count);
            return _targets[Random.Range(0, choices)].Entity;
        }

        private void AddAreaScores(SuperWeaponProfile profile)
        {
            if (profile.AreaDamage <= 0f)
            {
                return;
            }

            for (int i = 0; i < _targets.Count; i++)
            {
                (IEntity entity, Vector3 position, float score) = _targets[i];
                foreach ((IEntity other, Vector3 otherPosition, _) in _targets)
                {
                    if (other == entity || !_relations.IsAllied(other.Owner, entity.Owner) ||
                        PlanarGeometry.Distance(position, otherPosition) > profile.AreaRadius)
                    {
                        continue;
                    }

                    score += Mathf.Min(profile.AreaDamage, other.Health().Hull);
                }

                _targets[i] = (entity, position, score);
            }
        }
    }
}
