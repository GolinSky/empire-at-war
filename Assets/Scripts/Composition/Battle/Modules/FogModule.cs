using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Ui.Hud.Map;
using global::VContainer;
using global::VContainer.Unity;
using UnityEngine;

namespace EmpireAtWar.Composition
{
    public sealed class FogModule : IBattleModule
    {
        private readonly FogOfWarSystem _fog;
        public BattleFeatures Feature => BattleFeatures.Fog;
        public FogModule(FogOfWarSystem fog) => _fog = fog;

        public void ConfigureBattle(IContainerBuilder builder)
        {
            RegisterVision(builder, true);
            builder.RegisterComponent(_fog).AsImplementedInterfaces().AsSelf();
            builder.Register<MiniMapFogMask>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
        }

        public void ConfigureDisabled(IContainerBuilder builder)
        {
            RegisterVision(builder, false);
            _fog.gameObject.SetActive(false);
        }

        public void ConfigurePlayer(IContainerBuilder builder, BattlePlayer player, Transform playerRoot, bool runsAi) { }

        public void ConfigureLocalPlayer(IContainerBuilder builder, BattlePlayer player, Transform playerRoot) { }

        private void RegisterVision(IContainerBuilder builder, bool fogEnabled) =>
            builder.Register(resolver =>
                {
                    BattleClock clock = resolver.Resolve<BattleClock>();
                    return new VisionService(resolver.Resolve<IPlayerRelations>(), fogEnabled, () => clock.Elapsed,
                        _fog.FiringRevealSeconds);
                },
                Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
    }
}
