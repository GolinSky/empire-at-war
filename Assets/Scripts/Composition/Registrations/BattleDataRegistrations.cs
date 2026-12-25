using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Assets;
using global::VContainer;

namespace EmpireAtWar.Composition
{
    /// <summary>Read-only battle catalogs shared by every player and entity scope.</summary>
    public static class BattleDataRegistrations
    {
        public static void Register(IContainerBuilder builder, IAssetService assets, BattleRuleset ruleset)
        {
            AssetRegistrations.RegisterShared<StationLevelData>(builder, assets);
            AssetRegistrations.RegisterShared<MiningFacilityCatalog>(builder, assets);
            AssetRegistrations.RegisterShared<DefendPlatformCatalog>(builder, assets);
            AssetRegistrations.RegisterShared<SuperWeaponCatalog>(builder, assets);
            SuperWeaponKeys.Register(assets.Load<SuperWeaponCatalog>(nameof(SuperWeaponCatalog)));
            StructureKeys.Register(assets.Load<DefendPlatformCatalog>(nameof(DefendPlatformCatalog)),
                assets.Load<MiningFacilityCatalog>(nameof(MiningFacilityCatalog)));
            AssetRegistrations.RegisterShared<WeaponsData>(builder, assets);
            AssetRegistrations.RegisterShared<DamageMatrixData>(builder, assets);
            CombatLogKeys.Register(assets.Load<WeaponsData>(nameof(WeaponsData)),
                assets.Load<DamageMatrixData>(nameof(DamageMatrixData)));
            AssetRegistrations.RegisterShared<LayerData>(builder, assets);
            AssetRegistrations.RegisterShared<ReinforcementData>(builder, assets);
            AssetRegistrations.RegisterShared<BattleRulesCatalog>(builder, assets);
            builder.RegisterInstance(assets.Load<BattleRulesCatalog>(nameof(BattleRulesCatalog)).Get(ruleset));
            AssetRegistrations.RegisterShared<MatchupRules>(builder, assets);
        }
    }
}
