using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Flow;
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
        // The second station is placed by the same rule, so it keeps the XQ6's distance in a battle without platforms.
        private const float MIN_STRUCTURE_CLEARANCE = 47f;

        public static void RegisterRegistries(IContainerBuilder builder)
        {
            builder.Register<EntityLocator>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<UniqueIdGenerator>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<StationRegistry>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SquadronRegistry>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SquadronLauncher>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
        }

        public static void RegisterSpawning(IContainerBuilder builder, IAssetService assets, BattleDefinition battle)
        {
            builder.Register<ShipSpawnClearance>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ShipSpawnReachability>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ShipSpawnPoints>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<TeamContactService>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<ReinforcementSpawnRule>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<StructureSpawnClearance>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter(LoadStructureColliders(assets, battle)).WithParameter(MIN_STRUCTURE_CLEARANCE);
        }

        // Only the structures this battle has: the others are not loaded.
        private static BoxCollider[] LoadStructureColliders(IAssetService assets, BattleDefinition battle)
        {
            var colliders = new List<BoxCollider>();
            if (battle.HasFeature(BattleFeatures.DefendPlatforms))
            {
                colliders.Add(assets.LoadComponent<BoxCollider>(
                    assets.Load<DefendPlatformCatalog>(nameof(DefendPlatformCatalog)).BasicPlatform.ViewAddress));
            }

            if (battle.HasFeature(BattleFeatures.MiningSites))
            {
                colliders.Add(assets.LoadComponent<BoxCollider>(
                    assets.Load<MiningFacilityCatalog>(nameof(MiningFacilityCatalog)).BasicFacility.ViewAddress));
            }

            return colliders.ToArray();
        }
    }
}
