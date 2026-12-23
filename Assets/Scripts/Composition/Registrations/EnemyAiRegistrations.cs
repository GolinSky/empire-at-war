using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Platform.Assets;
using global::VContainer;

namespace EmpireAtWar.Composition
{
    /// <summary>BattleScope run: battle-wide AI intel, world snapshot and scheduler (order kept).</summary>
    public static class EnemyAiRegistrations
    {
        public static void Register(IContainerBuilder builder, IAssetService assets)
        {
            builder.Register<TeamIntelRegistry>(Lifetime.Singleton).AsSelf().As<IBattleResettable>();
            builder.Register<AiWorldSnapshot>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<TeamHostileIntelService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<TeamAiPictureRegistry>(Lifetime.Singleton).AsSelf().As<IBattleResettable>();
            builder.Register<EnemyAiScheduler>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.RegisterInstance<IEnemyHitAndRunSettings>(
                assets.Load<EnemyHitAndRunSettings>(nameof(EnemyHitAndRunSettings)));
            builder.RegisterInstance(assets.Load<EnemyDockSettings>(nameof(EnemyDockSettings)));
        }
    }
}
