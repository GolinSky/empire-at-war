using EmpireAtWar.Battle.Map;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Networking;
using EmpireAtWar.Platform.Saves;
using global::VContainer;
using global::VContainer.Unity;

namespace EmpireAtWar.Composition
{
    public static class MapRegistrations
    {
        public static void Register(IContainerBuilder builder, MapGenerationSettings settings, IAssetService assets,
            BattleMapBuilder mapLayoutView, ReinforcementZonesSystem reinforcementZonesSystem,
            BattleAtmosphere atmosphereView)
        {
            builder.RegisterInstance(settings);
            AssetRegistrations.RegisterShared<PlanetCatalog>(builder, assets);
            builder.RegisterComponent(mapLayoutView).AsImplementedInterfaces().AsSelf();
            builder.Register<MapModel>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<BattleMapLoader>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.RegisterComponent(reinforcementZonesSystem).AsImplementedInterfaces().AsSelf();
            builder.Register<ReinforcementZonesSaveSource>(Lifetime.Singleton).As<IBattleSaveSource>();
            builder.Register<ReinforcementZonesReplicatedState>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<PlanetFactory>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<PlanetSpawner>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.RegisterComponent(atmosphereView);
            builder.Register<PlanetAtmosphereApplier>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<AsteroidSpawnBlockers>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
        }
    }
}
