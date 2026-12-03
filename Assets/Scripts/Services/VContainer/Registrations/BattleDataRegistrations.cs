using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Components.Radar;
using EmpireAtWar.Entities.SuperWeapons;
using EmpireAtWar.Models.Factions;
using EmpireAtWar.Models.Reinforcement;
using EmpireAtWar.Mvc;
using global::VContainer;

namespace EmpireAtWar.Services.VContainer
{
    /// <summary>Read-only battle catalogs shared by every player and entity scope.</summary>
    public static class BattleDataRegistrations
    {
        public static void Register(IContainerBuilder builder, IAssetService assets)
        {
            AssetRegistrations.RegisterShared<StationLevelData>(builder, assets);
            AssetRegistrations.RegisterShared<MiningFacilityCatalog>(builder, assets);
            AssetRegistrations.RegisterShared<DefendPlatformCatalog>(builder, assets);
            AssetRegistrations.RegisterShared<SuperWeaponCatalog>(builder, assets);
            AssetRegistrations.RegisterShared<WeaponsData>(builder, assets);
            AssetRegistrations.RegisterShared<DamageMatrixData>(builder, assets);
            AssetRegistrations.RegisterShared<LayerData>(builder, assets);
            AssetRegistrations.RegisterShared<ShipsData>(builder, assets);
            AssetRegistrations.RegisterShared<ReinforcementData>(builder, assets);
            AssetRegistrations.RegisterShared<MatchupRules>(builder, assets);
        }
    }
}
