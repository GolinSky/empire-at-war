using System;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;
using UnityEngine;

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
            SiteFacilityCost cost = _data.GetCost(facilityType);
            IEntity facility = cost.Builds switch
            {
                StructureKind.MiningFacility => _miningFacilityFactory.Create(
                    _owner, cost.MiningFacility, position, entityId, buildDuration: cost.BuildTime),
                StructureKind.DefendPlatform => _defendPlatformFactory.Create(
                    _owner, cost.DefendPlatform, position, entityId, buildDuration: cost.BuildTime),
                _ => throw new ArgumentOutOfRangeException(nameof(facilityType), facilityType,
                    $"A capture site cannot build a {cost.Builds}.")
            };
            facility.GetFacade<IUnitDestroyedFacade>().Destroyed += onDestroyed;
            facility.GetFacade<IConstructionFacade>().ProgressChanged += onConstructionProgress;
            onConstructionProgress(facility.GetFacade<IConstructionFacade>().Progress);

            return entityId;
        }
    }
}
