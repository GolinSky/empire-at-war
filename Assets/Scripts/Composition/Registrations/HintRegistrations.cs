using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Entities.TutorialUi;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Tutorial.Card;
using EmpireAtWar.Tutorial.Hints;
using EmpireAtWar.Ui.Hud.Economy;
using global::VContainer;

namespace EmpireAtWar.Composition
{
    /// <summary>In-match hints for the local human player. Hint progress lives in the project scope.</summary>
    public static class HintRegistrations
    {
        /// <param name="hasCheatPanel">The economy module registers the cheat panel; its Tutorial tab restarts hints.</param>
        public static void Register(IContainerBuilder builder, IAssetService assets, bool hasCheatPanel)
        {
            if (hasCheatPanel) builder.Register<HintCheatPresenter>(Lifetime.Singleton).AsImplementedInterfaces();
            AssetRegistrations.RegisterShared<HintTrack>(builder, assets);
            builder.Register<SettingsHintVisibility>(Lifetime.Singleton).As<IHintVisibility>();
            RegisterEngine(builder);
        }

        /// <summary>
        /// The hint engine and card without a track, visibility or progress; the caller registers those.
        /// </summary>
        public static void RegisterEngine(IContainerBuilder builder)
        {
            // Optional features resolve to null when the battle mode has none (TryResolve also reads parent scopes;
            // an injected IReadOnlyList<T> would not, because a child scope makes its own empty list).
            builder.Register<HintConditionFactory>(Lifetime.Singleton)
                .WithParameter(ResolveOptional<IBuildQueueCancelObserver>)
                .WithParameter(ResolveOptional<IReinforcementPanelObserver>)
                .WithParameter(ResolveOptional<IEconomyModelObserver>)
                .WithParameter(ResolveOptional<ICaptureSiteDirectory>)
                .WithParameter(ResolveOptional<SurvivalModel>);
            builder.Register<ScoutUnits>(Lifetime.Singleton);
            builder.Register<HintStates>(Lifetime.Singleton)
                .WithParameter(ResolveOptional<ICaptureSiteBuildSelection>);
            builder.Register<HintTargets>(Lifetime.Singleton)
                .WithParameter(ResolveOptional<ICaptureSiteDirectory>);
            builder.Register<LocalUnitDamageTracker>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<HintService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<HintUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
        }

        private static T ResolveOptional<T>(IObjectResolver resolver) where T : class =>
            resolver.TryResolve(typeof(T), out object instance) ? (T)instance : null;
    }
}
