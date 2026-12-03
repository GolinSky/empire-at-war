using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Platform.Saves;
using global::VContainer;

namespace EmpireAtWar.Composition
{
    /// <summary>BattleScope run: clock, losses, outcome, saving and restoring (order kept; it is the save-source order).</summary>
    public static class FlowRegistrations
    {
        public static void RegisterOutcomeAndSaves(IContainerBuilder builder)
        {
            builder.Register<BattleClock>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<BattleLossTracker>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            // Same slot in the save-source order the tracker held (registration order = capture/restore order).
            builder.Register<BattleLossesSaveSource>(Lifetime.Singleton).As<IBattleSaveSource>();
            builder.Register<BattleOutcomeService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<UnitSaveService>(Lifetime.Singleton);
            builder.Register<PlayerSaveRegistry>(Lifetime.Singleton).AsSelf().As<IBattleSaveSource>();
            builder.Register<BattleSaveService>(Lifetime.Singleton);
            builder.Register<BattleSaveActions>(Lifetime.Singleton);
            builder.Register<BattleRestorer>(Lifetime.Singleton);
            builder.Register<BattleRestoreStep>(Lifetime.Singleton).AsSelf().As<IBattleRestoreStep>();
        }
    }
}
