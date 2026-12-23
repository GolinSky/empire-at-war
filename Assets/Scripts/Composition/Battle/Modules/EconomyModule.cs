using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Networking;
using EmpireAtWar.Platform.Saves;
using EmpireAtWar.Presenters.Cheats;
using EmpireAtWar.Services.Cheats;
using EmpireAtWar.Ui.Hud.Economy;
using EmpireAtWar.Views.Cheats;
using global::VContainer;
using global::VContainer.Unity;
using UnityEngine;

namespace EmpireAtWar.Composition
{
    /// <summary>Money and everything bought with it: the human's shop and cheats, the AI's production.</summary>
    public sealed class EconomyModule : IBattleModule
    {
        private readonly IAssetService _assets;
        public BattleFeatures Feature => BattleFeatures.Economy;
        public EconomyModule(IAssetService assets) => _assets = assets;

        public void ConfigureBattle(IContainerBuilder builder) =>
            AssetRegistrations.RegisterShared<EconomyData>(builder, _assets);

        public void ConfigureDisabled(IContainerBuilder builder) { }

        public void ConfigurePlayer(IContainerBuilder builder, BattlePlayer player, Transform playerRoot, bool runsAi)
        {
            builder.Register(resolver => new EconomyModel(resolver.Resolve<EconomyData>(),
                resolver.Resolve<IGameModelObserver>().StartingMoney), Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<EconomyService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<EconomySaveSource>(Lifetime.Singleton).AsImplementedInterfaces();
            if (runsAi) ConfigureAi(builder, playerRoot);
            else ConfigureHuman(builder);
        }

        public void ConfigureLocalPlayer(IContainerBuilder builder, BattlePlayer player, Transform playerRoot)
        {
            builder.Register<EconomyUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ProductionUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ShipBuildUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<CheatService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<CheatWorldService>(Lifetime.Singleton);
            builder.Register<CheatPresenter>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<NetworkStatusCheatPresenter>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.RegisterComponentOnNewGameObject<CheatView>(Lifetime.Scoped, nameof(CheatView))
                .UnderTransform(playerRoot).AsImplementedInterfaces().AsSelf();
        }

        private static void ConfigureHuman(IContainerBuilder builder)
        {
            builder.Register<ProductionService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<HumanProductionSaveSource>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<HumanProductionCommandHandler>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<PlayerEconomyReplicatedState>(Lifetime.Singleton).AsImplementedInterfaces();
        }

        private static void ConfigureAi(IContainerBuilder builder, Transform playerRoot)
        {
            builder.Register<EnemyService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<EnemyProductionDecisionModel>(Lifetime.Singleton);
            builder.Register<EnemyCounterProductionModel>(Lifetime.Singleton);
            builder.Register(resolver => new EnemyFleetPlanModel(resolver.Resolve<FactionRoster>().Definition.FleetJobs),
                Lifetime.Singleton);
            builder.Register<EnemyUnitUnlocks>(Lifetime.Singleton);
            builder.Register<EnemyProductionStrategy>(Lifetime.Singleton);
            builder.Register<EnemyProductionService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<FactionResearchModel>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<AiProductionSaveSource>(Lifetime.Singleton).AsImplementedInterfaces();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // Nothing consumes the debug view; resolving it once creates it, disabled until enabled in the Inspector.
            builder.RegisterComponentOnNewGameObject<EnemyEconomyDebugView>(Lifetime.Scoped, nameof(EnemyEconomyDebugView))
                .UnderTransform(playerRoot).AsSelf();
            builder.RegisterBuildCallback(resolver => resolver.Resolve<EnemyEconomyDebugView>().enabled = false);
#endif
        }
    }
}
