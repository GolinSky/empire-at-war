using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Networking;
using EmpireAtWar.Platform.Saves;
using EmpireAtWar.Ui.Hud.Flow;
using global::VContainer;

namespace EmpireAtWar.Composition
{
    public sealed class SkirmishMode : IBattleMode
    {
        private readonly BattleDefinition _battle;
        private readonly OnlineMatchService _online;

        public SkirmishMode(BattleDefinition battle, OnlineMatchService online)
        {
            _battle = battle;
            _online = online;
        }

        public void ConfigureBattle(IContainerBuilder builder)
        {
            if (_battle.IsSpectated)
            {
                // Offline only: the lobby offers spectating to the offline local row.
                builder.RegisterInstance<IMatchSession>(new OfflineSession(PlayerId.None));
                builder.Register<SpectatorLocalPlayer>(Lifetime.Singleton).AsImplementedInterfaces();
            }
            else
            {
                builder.Register<IMatchSession>(resolver => _online.CreateSession(
                    () => OfflineSession.ForHuman(resolver.Resolve<IPlayerRoster>())), Lifetime.Singleton);
                builder.Register<LocalPlayer>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            }
            builder.Register<BattleSaveInput>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<BattleAutosave>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            if (_battle.IsSpectated)
            {
                builder.Register<EliminationOutcomeRule>(Lifetime.Singleton).AsSelf();
                builder.Register<SpectatorOutcomeRule>(Lifetime.Singleton).As<IBattleOutcomeRule>();
            }
            else
            {
                builder.Register<EliminationOutcomeRule>(Lifetime.Singleton).As<IBattleOutcomeRule>().AsSelf();
            }
            builder.Register<BattleVictorySaveSource>(Lifetime.Singleton).As<IBattleSaveSource>();
            builder.Register<BattleVictoryReplicatedState>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<EnemyBaseFogLift>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<SpawnFacingService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            if (_battle.IsSpectated)
            {
                builder.Register<SpectatorFogLift>(Lifetime.Singleton).AsImplementedInterfaces();
                builder.Register<SpectatorHud>(Lifetime.Singleton).AsImplementedInterfaces();
            }
        }
    }
}
