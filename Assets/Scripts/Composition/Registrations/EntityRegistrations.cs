using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Platform.Assets;
using global::VContainer;
using UnityEngine;

namespace EmpireAtWar.Composition
{
    /// <summary>BattleScope runs: entity registries, and spawn clearance/points (order kept).</summary>
    public static class EntityRegistrations
    {
        public static void RegisterRegistries(IContainerBuilder builder)
        {
            builder.Register<EntityLocator>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<UniqueIdGenerator>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<StationRegistry>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SquadronRegistry>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SquadronLauncher>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
        }

        public static void RegisterSpawning(IContainerBuilder builder, IAssetService assets)
        {
            builder.Register<ShipSpawnClearance>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ShipSpawnReachability>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ShipSpawnPoints>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<TeamContactService>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<ReinforcementSpawnRule>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<StructureSpawnClearance>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter(new[]
                {
                    assets.LoadComponent<BoxCollider>(DefendPlatformAssets.GetViewName(DefendPlatformType.Xq6)),
                    assets.LoadComponent<BoxCollider>(MiningFacilityAssets.GetViewKey(MiningFacilityType.CommonMiner))
                });
        }
    }
}
