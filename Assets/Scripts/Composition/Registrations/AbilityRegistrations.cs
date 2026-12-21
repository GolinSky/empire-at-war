using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Ui.Base.Tooltip;
using EmpireAtWar.Ui.Hud.ShipSelection;
using global::VContainer;

namespace EmpireAtWar.Composition
{
    /// <summary>
    /// BattleScope run: ability data, bombs, repair, ability service, combat rating, auto-power and super-weapon
    /// targeting (order kept; the tick-order snapshot covers it).
    /// </summary>
    public static class AbilityRegistrations
    {
        public static void Register(IContainerBuilder builder, IAssetService assets, UnityEngine.Camera sceneCamera,
            bool isPlayerMatch)
        {
            AssetRegistrations.RegisterShared<ShipUiData>(builder, assets);
            AssetRegistrations.RegisterShared<ShipAbilityCatalog>(builder, assets);
            builder.Register<HarmonicBombEffects>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter(sceneCamera);
            builder.Register<HarmonicBombService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<RepairService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<FieldRepairService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<GravityWellEffects>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter(sceneCamera);
            builder.Register<AbilityEffectPool>(Lifetime.Singleton);
            builder.Register<ShipAbilityDependencies>(Lifetime.Singleton);
            builder.Register<ShipAbilityAutoUse>(Lifetime.Singleton);
            builder.Register<ShipAbilityFactory>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ShipAbilityService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<UnitCombatProfileCatalog>(Lifetime.Singleton);
            builder.Register<UnitSheetCatalog>(Lifetime.Singleton).AsSelf();
            builder.Register<UnitRosterTooltips>(Lifetime.Singleton);
            builder.Register<ForceCompositionBuilder>(Lifetime.Singleton);
            builder.Register<AutoPowerCombatSnapshot>(Lifetime.Singleton);
            builder.Register<AbilityTargetCoordinator>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            if (isPlayerMatch)
                builder.Register<PlayerAutoPowerService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SuperWeaponTargetingModel>(Lifetime.Singleton);
            builder.Register<SuperWeaponOriginRegistry>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
        }
    }
}
