using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Health;
using global::VContainer;

namespace EmpireAtWar.Composition
{
    /// <summary>BattleScope runs: hull damage, and the pooled hit/blast effects (order kept).</summary>
    public static class HealthRegistrations
    {
        // Prewarmed effects; resize from the "[VfxPools]" peak/grown log line written when a battle closes.
        private const int HARD_POINT_EXPLOSION_PREWARM = 16;
        // One blast per main-battery salvo, ~2 s each.
        private const int MUZZLE_BLAST_PREWARM = 32;

        public static void RegisterHullDamage(IContainerBuilder builder, HullDamageSettings hullDamageSettings)
        {
            builder.RegisterInstance(hullDamageSettings);
            builder.Register<HullDamageService>(Lifetime.Singleton).AsImplementedInterfaces();
        }

        public static void RegisterEffectPools(IContainerBuilder builder, ExplosionVfx fighterExplosion,
            ExplosionVfx hardPointExplosion, ExplosionVfx[] hullScorchBlasts, HullBlastLimits hullBlastLimits,
            ExplosionVfx muzzleBlast, FiringHazeVfx firingHaze, UnityEngine.Camera sceneCamera)
        {
            builder.Register<FighterExplosionPool>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter(fighterExplosion);
            builder.Register<HardPointExplosionPool>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter(hardPointExplosion).WithParameter(sceneCamera)
                .WithParameter("prewarmCount", HARD_POINT_EXPLOSION_PREWARM);
            builder.Register<HullScorchBlastPool>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter(hullScorchBlasts).WithParameter(sceneCamera)
                .WithParameter(hullBlastLimits);
            builder.Register<MuzzleBlastPool>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter(muzzleBlast).WithParameter(sceneCamera)
                .WithParameter("prewarmCount", MUZZLE_BLAST_PREWARM);
            // Not ticked: registering it last keeps the order-0 tick sequence unchanged.
            builder.Register<FiringHazeService>(Lifetime.Singleton).AsImplementedInterfaces()
                .WithParameter(firingHaze).WithParameter(sceneCamera);
        }
    }
}
