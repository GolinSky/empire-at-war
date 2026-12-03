using System;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;
using UnityEngine;
using DefendPlatformEntity = EmpireAtWar.Battle.Entities.DefendPlatforms.DefendPlatform;
using MiningFacilityEntity = EmpireAtWar.Battle.Entities.MiningFacilities.MiningFacility;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>Lives in one player's container and registers itself so scene-wide capture sites can reach it.</summary>
    public sealed class SiteFacilityBuilder : ISiteFacilityBuilder, IInitializable, ILateDisposable
    {
        private readonly IPlayerRegistry _playerRegistry;

        private readonly EconomyModel _economyModel;
        private readonly MiningFacilityFactory _miningFacilityFactory;
        private readonly DefendPlatformFactory _defendPlatformFactory;
        private readonly IUniqueIdGenerator _ids;
        private readonly CaptureSiteData _data;

        private readonly PlayerId _owner;

        public SiteFacilityBuilder(
            IPlayerRegistry playerRegistry,
            PlayerSlot owner,
            EconomyModel economyModel,
            MiningFacilityFactory miningFacilityFactory,
            DefendPlatformFactory defendPlatformFactory,
            IUniqueIdGenerator ids,
            CaptureSiteData data)
        {
            _ids = ids;
            _data = data;
            _owner = owner.Id;
            _playerRegistry = playerRegistry;
            _economyModel = economyModel;
            _miningFacilityFactory = miningFacilityFactory;
            _defendPlatformFactory = defendPlatformFactory;
        }

        public void Initialize()
        {
            _playerRegistry.RegisterSiteBuilder(_owner, this);
        }

        public void LateDispose()
        {
            _playerRegistry.UnregisterSiteBuilder(_owner);
        }

        public bool CanAfford(float price)
        {
            return _economyModel.Money >= price;
        }

        public bool TrySpend(float price)
        {
            return _economyModel.TrySpend(price);
        }

        public long Build(SiteFacilityType facilityType, Vector3 position, Action onDestroyed,
            Action<float> onConstructionProgress)
        {
            long entityId = _ids.GenerateUniqueId();
            switch (facilityType)
            {
                case SiteFacilityType.Mining:
                    MiningFacilityEntity facility = _miningFacilityFactory.Create(
                        _owner, MiningFacilityType.AsteroidMiner, position, entityId, buildDuration: _data.GetCost(facilityType).BuildTime);
                    facility.GetFacade<IUnitDestroyedFacade>().Destroyed += onDestroyed;
                    facility.GetFacade<IConstructionFacade>().ProgressChanged += onConstructionProgress;
                    onConstructionProgress(facility.GetFacade<IConstructionFacade>().Progress);
                    break;
                case SiteFacilityType.BattleAsteroid:
                    DefendPlatformEntity battleAsteroid = _defendPlatformFactory.Create(
                        _owner, DefendPlatformType.BattleAsteroid, position, entityId, buildDuration: _data.GetCost(facilityType).BuildTime);
                    battleAsteroid.GetFacade<IUnitDestroyedFacade>().Destroyed += onDestroyed;
                    battleAsteroid.GetFacade<IConstructionFacade>().ProgressChanged += onConstructionProgress;
                    onConstructionProgress(battleAsteroid.GetFacade<IConstructionFacade>().Progress);
                    break;
                case SiteFacilityType.QuadLaserSatellite:
                case SiteFacilityType.TurbolaserSatellite:
                case SiteFacilityType.IonSatellite:
                case SiteFacilityType.MassDriverSatellite:
                case SiteFacilityType.MissileSatellite:
                case SiteFacilityType.RepairSatellite:
                    var satellite = _defendPlatformFactory.Create(_owner, facilityType.ToSatelliteType(), position, entityId,
                        buildDuration: _data.GetCost(facilityType).BuildTime);
                    satellite.GetFacade<IUnitDestroyedFacade>().Destroyed += onDestroyed;
                    satellite.GetFacade<IConstructionFacade>().ProgressChanged += onConstructionProgress;
                    onConstructionProgress(satellite.GetFacade<IConstructionFacade>().Progress);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(facilityType), facilityType, null);
            }

            return entityId;
        }
    }
}
