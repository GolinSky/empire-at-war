using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Networking;
using EmpireAtWar.Platform.Saves;
using EmpireAtWar.Ui.Base.Tooltip;
using EmpireAtWar.Ui.Hud.Economy;
using EmpireAtWar.Ui.Hud.Map;
using EmpireAtWar.Ui.Hud.Notifications;
using global::VContainer;
using global::VContainer.Unity;
using UnityEngine;

namespace EmpireAtWar.Composition
{
    public sealed class CaptureSitesModule : IBattleModule
    {
        private readonly IAssetService _assets;
        private readonly CaptureSitesSystem _sites;
        public BattleFeatures Feature => BattleFeatures.CaptureSites;
        public CaptureSitesModule(IAssetService assets, CaptureSitesSystem sites)
        {
            _assets = assets;
            _sites = sites;
        }

        public void ConfigureBattle(IContainerBuilder builder)
        {
            AssetRegistrations.RegisterShared<CaptureSiteData>(builder, _assets);
            builder.Register<CaptureSiteBuildSelection>(Lifetime.Singleton).As<ICaptureSiteBuildSelection>().AsSelf();
            builder.RegisterComponent(_sites).AsImplementedInterfaces().AsSelf();
            builder.Register<CaptureSiteTooltipSource>(Lifetime.Singleton).As<IWorldTooltipSource>();
            builder.Register<ConstructingSitesSurvival>(Lifetime.Singleton).As<IBattleSurvivalSource>();
            builder.Register<CaptureSiteMiniMapMarks>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<CaptureSiteBuildUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<CaptureSitesSaveSource>(Lifetime.Singleton).As<IBattleSaveSource>();
            builder.Register<CaptureSitesReplicatedState>(Lifetime.Singleton).AsImplementedInterfaces();
        }

        public void ConfigureDisabled(IContainerBuilder builder)
        {
            AssetRegistrations.RegisterShared<CaptureSiteData>(builder, _assets);
            builder.Register<NoDockAccess>(Lifetime.Singleton).As<IDockAccess>();
            _sites.gameObject.SetActive(false);
        }

        public void ConfigurePlayer(IContainerBuilder builder, BattlePlayer player, Transform playerRoot, bool runsAi)
        {
            if (runsAi)
                builder.Register<EnemySiteObjectives>(Lifetime.Singleton).As<IEnemyCaptureObjectiveSource>();
            if (!player.Has(BattleFeatures.Economy)) return;
            builder.Register<SiteFacilityBuilder>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            if (runsAi)
            {
                builder.Register<EnemyDefenseStrategy>(Lifetime.Singleton);
                builder.Register<EnemyDefenseSnapshotBuilder>(Lifetime.Singleton);
                builder.Register<EnemySiteConstructionController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            }
        }

        public void ConfigureLocalPlayer(IContainerBuilder builder, BattlePlayer player, Transform playerRoot)
        {
            builder.Register<CaptureSiteNotifier>(Lifetime.Singleton)
                .AsImplementedInterfaces();
            if (!player.Has(BattleFeatures.Economy)) return;
            builder.Register<CaptureSiteAnnouncer>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<DockShopUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
        }
    }
}
