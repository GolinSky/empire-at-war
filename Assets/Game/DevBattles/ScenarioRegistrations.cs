#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using global::VContainer;

namespace EmpireAtWar.Game.DevBattles
{
    /// <summary>
    /// Scripted battles for telemetry (<c>Tools/BattleAudit/Scenarios</c>) and loading tours
    /// (<c>Tools/LoadingAudit</c>); no tick callbacks.
    /// </summary>
    public static class ScenarioRegistrations
    {
        /// <summary>A loading tour's battles are measurements: they report no match to the analytics dashboards.</summary>
        public static bool IsLoadingTour => TryParseTour(out _);

        public static void RegisterProject(IContainerBuilder builder)
        {
            if (TryParseTour(out ScenarioArguments arguments))
            {
                builder.RegisterInstance(arguments);
                builder.Register<LoadingTourRunner>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            }
        }

        public static void RegisterMenu(IContainerBuilder builder)
        {
            builder.Register<ScenarioBattleLauncher>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            if (TryParseTour(out _))
            {
                builder.Register<LoadingTourMenu>(Lifetime.Singleton).AsImplementedInterfaces();
            }
        }

        public static void RegisterBattle(IContainerBuilder builder)
        {
            // Built only when a scripted battle asks for it.
            builder.Register<ScenarioSpawner>(Lifetime.Singleton);
            builder.Register<ScenarioOrders>(Lifetime.Singleton);
            builder.Register<ScenarioBattleSteps>(Lifetime.Singleton);
            if (TryParseTour(out _))
            {
                builder.Register<LoadingTourBattle>(Lifetime.Singleton).AsImplementedInterfaces();
            }
            else if (ScenarioArguments.TryParse(Environment.GetCommandLineArgs(), out ScenarioArguments arguments))
            {
                builder.RegisterInstance(arguments);
                builder.Register<ScenarioBattleRunner>(Lifetime.Singleton).AsImplementedInterfaces();
            }
        }

        private static bool TryParseTour(out ScenarioArguments arguments) =>
            ScenarioArguments.TryParse(Environment.GetCommandLineArgs(), out arguments) && arguments.IsLoadingTour;
    }
}
#endif
