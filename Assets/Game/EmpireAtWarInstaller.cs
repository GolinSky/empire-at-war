using EmpireAtWar.Composition;
using EmpireAtWar.Game.Saves;
using EmpireAtWar.Platform.Saves;
using global::VContainer;
using UnityEngine;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
using EmpireAtWar.Game.DevBattles;
#endif

namespace EmpireAtWar.Game
{
    /// <summary>What only Empire at War registers: its save history and, in development builds, its scripted battles.</summary>
    [CreateAssetMenu(fileName = nameof(EmpireAtWarInstaller), menuName = "Data/Empire At War Installer")]
    public sealed class EmpireAtWarInstaller : GameInstaller
    {
#if DEVELOPMENT_BUILD
        /// <summary>A loading tour's battles are measurements, not matches.</summary>
        public override bool SendsAnalytics => !ScenarioRegistrations.IsLoadingTour;
#endif

        public override void InstallProject(IContainerBuilder builder)
        {
            builder.Register<UnitAbilityMigration>(Lifetime.Singleton).As<ISaveMigrationStep>();
            builder.Register<HangarStockMigration>(Lifetime.Singleton).As<ISaveMigrationStep>();
            builder.Register<RebelQuasarFirePurchase>(Lifetime.Singleton).As<ISaveMigrationStep>();
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            ScenarioRegistrations.RegisterProject(builder);
#endif
        }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        public override void InstallMainMenu(IContainerBuilder builder) => ScenarioRegistrations.RegisterMenu(builder);

        public override void InstallBattle(IContainerBuilder builder) => ScenarioRegistrations.RegisterBattle(builder);
#endif
    }
}
