using System;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Services.Player;
using EmpireAtWar.Models.Players;
using EmpireAtWar.Entities.CaptureSites;
using EmpireAtWar.Models.Economy;
using UnityEngine;
using DefendPlatformEntity = EmpireAtWar.Battle.Entities.DefendPlatforms.DefendPlatform;
using MiningFacilityEntity = EmpireAtWar.Battle.Entities.MiningFacilities.MiningFacility;

namespace EmpireAtWar.Services.CaptureSites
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

        public static bool IsSatellite(SiteFacilityType type) => type is SiteFacilityType.QuadLaserSatellite or
            SiteFacilityType.TurbolaserSatellite or SiteFacilityType.IonSatellite or
            SiteFacilityType.MassDriverSatellite or SiteFacilityType.MissileSatellite or
            SiteFacilityType.RepairSatellite;

        public long Build(SiteFacilityType facilityType, Vector3 position, Action onDestroyed,
            Action<float> onConstructionProgress)
        {
            long entityId = _ids.GenerateUniqueId();
            switch (facilityType)
            {
                case SiteFacilityType.Mining:
                    MiningFacilityEntity facility = _miningFacilityFactory.Create(
                        _owner, MiningFacilityType.AsteroidMiner, position, entityId, buildDuration: _data.GetCost(facilityType).BuildTime);
                    facility.OnRelease += onDestroyed;
                    facility.ConstructionProgressChanged += onConstructionProgress;
                    onConstructionProgress(facility.ConstructionProgress);
                    break;
                case SiteFacilityType.BattleAsteroid:
                    DefendPlatformEntity battleAsteroid = _defendPlatformFactory.Create(
                        _owner, DefendPlatformType.BattleAsteroid, position, entityId, buildDuration: _data.GetCost(facilityType).BuildTime);
                    battleAsteroid.OnRelease += onDestroyed;
                    battleAsteroid.ConstructionProgressChanged += onConstructionProgress;
                    onConstructionProgress(battleAsteroid.ConstructionProgress);
                    break;
                case SiteFacilityType.QuadLaserSatellite:
                case SiteFacilityType.TurbolaserSatellite:
                case SiteFacilityType.IonSatellite:
                case SiteFacilityType.MassDriverSatellite:
                case SiteFacilityType.MissileSatellite:
                case SiteFacilityType.RepairSatellite:
                    var satellite = _defendPlatformFactory.Create(_owner, facilityType.ToSatelliteType(), position, entityId,
                        buildDuration: _data.GetCost(facilityType).BuildTime);
                    satellite.OnRelease += onDestroyed;
                    satellite.ConstructionProgressChanged += onConstructionProgress;
                    onConstructionProgress(satellite.ConstructionProgress);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(facilityType), facilityType, null);
            }

            return entityId;
        }
    }
}
