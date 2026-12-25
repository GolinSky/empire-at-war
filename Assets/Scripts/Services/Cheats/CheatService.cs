using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Utils;
using UnityEngine;

namespace EmpireAtWar.Services.Cheats
{
    public sealed class CheatService : ICheatService
    {
        private readonly IShipSpawnPoints _shipSpawnPoints;
        private readonly IEntityLocator _entityLocator;

        private readonly EconomyModel _economyModel;
        private readonly PlayerSlot _owner;
        private readonly ReinforcementModel _reinforcementModel;
        private readonly ShipFactory _shipFactory;
        private readonly SuperWeaponModel _superWeaponModel;
        private readonly RangeDebugModel _rangeDebugModel;
        private readonly ISelectionService _selectionService;
        private readonly ShipNavigationService _navigation;
        private readonly DebugRangeCircleFactory _rangeCircleFactory;
        private readonly GameDefaultsData _defaults;
        private ShipSpeedPlanDebugBoxes _avoidanceRings;
        private readonly List<IEntity> _ownEntities = new List<IEntity>();
        private readonly List<IEntity> _selectedEntities = new List<IEntity>();

        public CheatService(
            IShipSpawnPoints shipSpawnPoints,
            IEntityLocator entityLocator,
            EconomyModel economyModel,
            ReinforcementModel reinforcementModel,
            ShipFactory shipFactory,
            SuperWeaponModel superWeaponModel,
            RangeDebugModel rangeDebugModel,
            ISelectionService selectionService,
            ShipNavigationService navigation,
            DebugRangeCircleFactory rangeCircleFactory,
            PlayerSlot owner,
            GameDefaultsData defaults)
        {
            _defaults = defaults;
            _owner = owner;
            _navigation = navigation;
            _rangeCircleFactory = rangeCircleFactory;
            _economyModel = economyModel;
            _reinforcementModel = reinforcementModel;
            _shipFactory = shipFactory;
            _shipSpawnPoints = shipSpawnPoints;
            _entityLocator = entityLocator;
            _superWeaponModel = superWeaponModel;
            _rangeDebugModel = rangeDebugModel;
            _selectionService = selectionService;
        }

        public void AddMoney(float amount)
        {
            if (amount <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(amount));
            }

            _economyModel.AddMoney(amount);
        }

        public void AddShipReinforcement(ShipUnitRequest request)
        {

            _reinforcementModel.UpdateShipData(request);
            _reinforcementModel.AddReinforcement(request);
        }

        public bool ForceSpawnShipAtDefaultZone(ShipUnitRequest request)
        {

            if (!_shipSpawnPoints.TryGetDefaultZoneSpawnPosition(
                    _owner.Id,
                    request.Key,
                    ShipLandingFacing.Station,
                    out Vector3 spawnPosition))
            {
                return false;
            }

            _reinforcementModel.UpdateShipData(request);
            IEntity ship = _shipFactory.Create(_owner.Id, request.Key, spawnPosition);
            if (ship == null)
            {
                throw new InvalidOperationException($"Failed to create ship {request.Id}.");
            }

            ship.GetFacade<IUnitDestroyedFacade>().Destroyed += () => HandleShipDestroying(request.Key);
            _reinforcementModel.AddUnitCapacity(request.Key);
            return true;
        }

        /// <summary>Makes the weapon ready to fire for free. A weapon already charging or ready is left alone.</summary>
        public bool GrantSuperWeapon(SuperWeaponType type)
        {
            if (!_superWeaponModel.CanPurchase(type))
            {
                return false;
            }

            _superWeaponModel.StartCharging(type);
            _superWeaponModel.CompleteCharging(type);
            return true;
        }

        public void SetSuperWeaponCooldownDisabled(bool isDisabled)
        {
            _superWeaponModel.SetCooldownDisabled(isDisabled);
        }

        public void SetRangeDebug(bool isEnabled)
        {
            _rangeDebugModel.IsEnabled = isEnabled;
        }

        public void SetShipAvoidance(bool isEnabled) => _navigation.IsAvoidanceEnabled = isEnabled;

        public void SetShipHeightSeparation(bool isEnabled) => _navigation.IsHeightSeparationEnabled = isEnabled;

        public void SetAvoidanceDebug(bool isEnabled)
        {
            if (isEnabled && _avoidanceRings == null) _avoidanceRings = new ShipSpeedPlanDebugBoxes(_rangeCircleFactory);
            _navigation.AvoidanceDebugView = isEnabled ? _avoidanceRings : null;
        }

        /// <summary>Destroys every ship the player owns. Returns how many were destroyed.</summary>
        public int DestroyOwnShips() => DestroyOwn(EntityRoles.IsShip);

        /// <summary>Destroys every squadron the player owns. Returns how many were destroyed.</summary>
        public int DestroyOwnSquadrons() => DestroyOwn(EntityRoles.IsSquadron);

        private int DestroyOwn(Func<IEntity, bool> isTarget)
        {
            // Copied first: destroyed units leave the locator while we iterate.
            _ownEntities.Clear();
            foreach (IEntity entity in _entityLocator.Entities)
            {
                if (entity.Owner == _owner.Id && isTarget(entity)) _ownEntities.Add(entity);
            }

            int destroyed = 0;
            foreach (IEntity entity in _ownEntities)
            {
                if (!entity.Status.IsDestroyed &&
                    entity.TryGetFacade(out IDestroyFacade destroyFacade))
                {
                    destroyFacade.Destroy();
                    destroyed++;
                }
            }

            _ownEntities.Clear();
            return destroyed;
        }

        public int DamageSelectedUnits(float hullFraction)
        {
            if (hullFraction <= 0f) throw new ArgumentOutOfRangeException(nameof(hullFraction));

            // Copied first: a unit killed by the hit leaves the selection while we iterate.
            _selectedEntities.Clear();
            _selectedEntities.AddRange(_selectionService.PlayerSelectionContext.Entities);
            int damaged = 0;
            foreach (IEntity entity in _selectedEntities)
            {
                IHealthModelObserver health = entity.Health();
                if (health.IsDestroyed || health.HullPercentage <= 0f ||
                    !entity.TryGetFacade(out IDamageableFacade healthFacade)) continue;

                float maxHull = health.Hull / health.HullPercentage;
                // Hull strike damage goes straight to the hull: no shields, no hardpoints.
                healthFacade.ApplyDamage(maxHull * hullFraction, _defaults.HullStrikeDamage, 0);
                damaged++;
            }

            _selectedEntities.Clear();
            return damaged;
        }

        private void HandleShipDestroying(ShipType shipType)
        {
            _reinforcementModel.RemoveUnitCapacity(shipType);
        }
    }
}
