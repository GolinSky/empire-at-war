#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using global::VContainer;

namespace EmpireAtWar.Composition
{
    /// <summary>Scripted battles for telemetry (<c>Tools/BattleAudit/Scenarios</c>); no tick callbacks.</summary>
    public static class ScenarioRegistrations
    {
        public static void RegisterMenu(IContainerBuilder builder)
        {
            builder.Register<ScenarioBattleLauncher>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
        }

        public static void RegisterBattle(IContainerBuilder builder)
        {
            // Built only when a scripted battle asks for it.
            builder.Register<ScenarioSpawner>(Lifetime.Singleton);
            builder.Register<ScenarioOrders>(Lifetime.Singleton);
            builder.Register<ScenarioBattleSteps>(Lifetime.Singleton);
            if (ScenarioArguments.TryParse(Environment.GetCommandLineArgs(), out ScenarioArguments arguments))
            {
                builder.RegisterInstance(arguments);
                builder.Register<ScenarioBattleRunner>(Lifetime.Singleton).AsImplementedInterfaces();
            }
        }
    }
}
#endif
