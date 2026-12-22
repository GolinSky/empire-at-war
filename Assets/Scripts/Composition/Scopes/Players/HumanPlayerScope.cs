using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Platform.Networking;
using EmpireAtWar.Platform.Saves;
using EmpireAtWar.Ui.Hud.Economy;
using EmpireAtWar.Ui.Hud.Notifications;
using global::VContainer;

namespace EmpireAtWar.Composition
{
    /// <summary>
    /// A human slot. Every machine builds the simulation services; only the machine where this human sits
    /// (<see cref="IMatchSession.LocalPlayerId"/>) adds UI, input and announcements.
    /// </summary>
    public sealed class HumanPlayerScope : AssetLifetimeScope
    {
        private PlayerSlot _owner;
        private bool _isLocal;
        private bool _isOnline;

        public void ConfigurePlayer(PlayerSlot owner, bool isLocal, bool isOnline)
        {
            _owner = owner;
            _isLocal = isLocal;
            _isOnline = isOnline;
        }

        protected override void Configure(IContainerBuilder builder)
        {
            base.Configure(builder);
            BattleScope battleScope = (BattleScope)Parent;
            BattlePlayer player = battleScope.Battle.GetPlayer(_owner.Id);
            ProductionAccessRegistrations.Register(builder, battleScope.Battle, player);
            RegisterPlayerServices(builder, _owner, battleScope.Factions.Get(_owner.Faction), player.Features,
                battleScope.Battle.InitialStationLevel);
            battleScope.Modules.ConfigurePlayer(builder, player, transform, runsAi: false);
            builder.RegisterInstance(new UnitRequestFactory(player.Has(BattleFeatures.SuperWeapons)))
                .AsImplementedInterfaces().AsSelf();
            builder.Register<PlayerReserveReplicatedState>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<StationLevelReplicatedState>(Lifetime.Singleton).AsImplementedInterfaces();
            if (player.Has(BattleFeatures.Economy))
                builder.Register<HostPlayerEconomyFeedback>(Lifetime.Singleton).AsImplementedInterfaces();
            if (!_isLocal) return;
            RegisterLocalPlayerServices(builder, player.Features);
            battleScope.Modules.ConfigureLocalPlayer(builder, player, transform);
            // Simulations are a balance tool, not matches players play; online matches show no tutorial hints.
            if (battleScope.Battle.Mode == GameMode.Tutorial)
                GuidedTutorialRegistrations.Register(builder, Assets);
            else if (battleScope.Battle.IsPlayerMatch && !_isOnline)
                HintRegistrations.Register(builder, Assets,
                    hasCheatPanel: battleScope.Battle.HasFeature(BattleFeatures.Economy) && player.Has(BattleFeatures.Economy));
        }

        internal static void RegisterPlayerServices(IContainerBuilder builder, PlayerSlot owner, FactionDefinition faction,
            BattleFeatures features = BattleFeatures.All, int initialStationLevel = 1)
        {
            builder.RegisterInstance(owner);
            UnitFactoryRegistrations.Register(builder);
            builder.Register<SquadronPool>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ReinforcementModel>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            // Placement and deploy input still live inside ReinforcementDragPlacement; they move out with player commands.
            builder.Register<ReinforcementPreviewFactory>(Lifetime.Singleton);
            builder.Register<ReinforcementPlacementFactory>(Lifetime.Singleton);
            builder.Register<ReinforcementDeployInput>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<ReinforcementDeployment>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ReinforcementDragPlacement>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<FactionRoster>(Lifetime.Singleton)
                .WithParameter(faction).WithParameter(features);
            builder.Register(resolver => new ProductionModel(resolver.Resolve<StationLevelData>(), resolver.Resolve<FactionRoster>())
                { CurrentLevel = System.Math.Min(initialStationLevel, resolver.Resolve<StationLevelData>().MaxLevel) },
                Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<FactionResearchModel>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SuperWeaponModel>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SuperWeaponSaveSource>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<ReinforcementSaveSource>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<StationSpawner>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
        }

        private static void RegisterLocalPlayerServices(IContainerBuilder builder, BattleFeatures features)
        {
            builder.Register<ReinforcementUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<PlacementControlsUiController>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<HeroUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<OrbitalConstructionCancellation>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            if ((features & BattleFeatures.Economy) != 0)
            {
                builder.Register<FactionAnnouncer>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
                builder.Register<EconomyAnnouncer>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
                builder.Register<BattlefieldAnnouncer>(Lifetime.Singleton).AsImplementedInterfaces();
                builder.Register<EconomyNotifier>(Lifetime.Singleton)
                    .AsImplementedInterfaces().AsSelf();
                builder.Register<ClientPlayerEconomyFeedback>(Lifetime.Singleton).AsImplementedInterfaces();
            }
        }
    }
}
