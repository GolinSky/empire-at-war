using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Camera;
using EmpireAtWar.Platform.Diagnostics;
using UnityEngine;

namespace EmpireAtWar.Battle.Flow
{
    // Loads what the battle needs before Running in three batches; each batch starts every load at once and needs
    // only data from the batches before it. Normally BattleAssetWarmup handles later spawns and deaths, except
    // for the packed first-use waits measured above a frame. Restores and simulations need every prefab up front.
    public static class BattleAssetPreload
    {
        public static async Awaitable LoadAsync(CachedAssetService assets, BattleDefinition battle, bool restoresSave,
            IBattlePreloadContribution ui, CancellationToken cancellationToken)
        {
            BeginShared(assets, battle, ui);
            await assets.CompletePreloadsAsync(cancellationToken);
            LoadingCheckpoints.Mark(LoadingCheckpoint.PreloadBatch1Done);

            FactionCatalog factions = assets.Load<FactionCatalog>(nameof(FactionCatalog));
            UnitCatalog units = assets.Load<UnitCatalog>(nameof(UnitCatalog));
            BeginStructureData(assets, battle);
            foreach (FactionType faction in Factions(battle))
            {
                FactionDefinition factionDefinition = factions.Get(faction);
                assets.BeginPreloadComponent<SpaceStation>(SpaceStationAssets.GetViewKey(factionDefinition));
                foreach (ShipType ship in factionDefinition.Ships.Keys)
                {
                    ShipDefinition definition = units.GetShip(ship);
                    assets.BeginPreload<ShipData>(definition.Data.AssetGUID);
                    if (definition.PreloadView) assets.BeginPreloadComponent<Ship>(definition.View.AssetGUID);
                }
            }
            foreach (string key in PreviewKeys(assets, battle, factions, units)) assets.BeginPreloadComponent<UnitSpawnView>(key);
            await assets.CompletePreloadsAsync(cancellationToken);
            LoadingCheckpoints.Mark(LoadingCheckpoint.PreloadBatch2Done);

            foreach (SquadronType squadron in Squadrons(assets, battle))
            {
                SquadronDefinition definition = units.GetSquadron(squadron);
                assets.BeginPreload<SquadronData>(definition.Data.AssetGUID);
                assets.BeginPreloadComponent<Squadron>(definition.View.AssetGUID);
            }
            if (restoresSave || battle.Mode == GameMode.BattleSimulation)
            {
                foreach (string key in DeferredPrefabKeys(assets, battle)) assets.BeginPreloadPrefab(key);
            }
            await assets.CompletePreloadsAsync(cancellationToken);
            LoadingCheckpoints.Mark(LoadingCheckpoint.PreloadBatch3Done);
        }

        // The planet depends on the map, not on the players: it loads when the battle starts, after LoadAsync, so a
        // setup screen can change the planet without loading the battle's assets again.
        public static async Awaitable LoadPlanetAsync(CachedAssetService assets, PlanetCatalog planets,
            BattleDefinition battle, CancellationToken cancellationToken)
        {
            assets.BeginPreloadPrefab(planets.Get(battle.Map.Planet).PrefabKey);
            await assets.CompletePreloadsAsync(cancellationToken);
        }

        // Prefabs first instantiated after startup: ship and structure views, then every wreck. Needs the data
        // loaded by LoadAsync.
        public static List<string> DeferredPrefabKeys(CachedAssetService assets, BattleDefinition battle)
        {
            FactionCatalog factions = assets.Load<FactionCatalog>(nameof(FactionCatalog));
            UnitCatalog units = assets.Load<UnitCatalog>(nameof(UnitCatalog));
            SpaceStationData stations = assets.Load<SpaceStationData>(nameof(SpaceStationData));
            List<string> views = new List<string>();
            List<string> wrecks = new List<string>();
            foreach (FactionType faction in Factions(battle))
            {
                foreach (ShipType ship in factions.Get(faction).Ships.Keys)
                {
                    ShipDefinition definition = units.GetShip(ship);
                    if (!definition.PreloadView) views.Add(definition.View.AssetGUID);
                    AddWreck(wrecks, assets.Load<ShipData>(definition.Data.AssetGUID).Wreck);
                }
                if (stations.TryGetWrecks(faction, out StationLevelWrecks stationWrecks))
                    foreach (UnitWreckData stationWreck in stationWrecks.Levels) AddWreck(wrecks, stationWreck);
            }
            string basicFacilityView = assets.Load<MiningFacilityCatalog>(nameof(MiningFacilityCatalog)).BasicFacility.ViewAddress;
            foreach (MiningFacilityDefinition facility in MiningFacilities(assets, battle))
            {
                // The basic facility view is required while the battle scope builds.
                if (facility.ViewAddress != basicFacilityView) views.Add(facility.ViewAddress);
                AddWreck(wrecks, assets.Load<MiningFacilityData>(facility.DataAddress).Wreck);
            }
            DefendPlatformDefinition basicPlatform = assets.Load<DefendPlatformCatalog>(nameof(DefendPlatformCatalog)).BasicPlatform;
            foreach (DefendPlatformDefinition platform in DefendPlatforms(assets, battle))
            {
                if (platform != basicPlatform) views.Add(platform.ViewAddress);
                AddWreck(wrecks, assets.Load<DefendPlatformData>(platform.DataAddress).Wreck);
            }
            views.AddRange(wrecks);
            return views;
        }

        private static HashSet<FactionType> Factions(BattleDefinition battle)
        {
            HashSet<FactionType> factions = new HashSet<FactionType>();
            foreach (var slot in battle.Slots) factions.Add(slot.Faction);
            return factions;
        }

        // Reinforcement placement previews for the factions whose units the local player places: their own and any
        // hosted ally's. Other factions never show a preview, so their art stays unloaded.
        private static HashSet<string> PreviewKeys(CachedAssetService assets, BattleDefinition battle, FactionCatalog factions,
            UnitCatalog units)
        {
            ReinforcementData reinforcement = assets.Load<ReinforcementData>(nameof(ReinforcementData));
            HashSet<string> keys = new HashSet<string>();
            foreach (BattlePlayer player in battle.Players)
            {
                if (player.Role != PlayerRole.Human && !player.IsHosted) continue;
                FactionDefinition faction = factions.Get(player.Slot.Faction);
                foreach (ShipType ship in faction.Ships.Keys)
                {
                    keys.Add(units.GetShip(ship).ReinforcementPreview.AssetGUID);
                }
                foreach (SquadronType squadron in faction.Squadrons.Keys)
                {
                    keys.Add(units.GetSquadron(squadron).ReinforcementPreview.AssetGUID);
                }
                keys.UnionWith(reinforcement.GetStructurePreviewKeys(faction.FactionType, battle.Features));
            }
            return keys;
        }

        // Squadrons the factions can build plus every type a ship or station hangar launches; SquadronPool
        // prewarms them during startup.
        internal static HashSet<SquadronType> Squadrons(IAssetService assets, BattleDefinition battle)
        {
            FactionCatalog factions = assets.Load<FactionCatalog>(nameof(FactionCatalog));
            UnitCatalog units = assets.Load<UnitCatalog>(nameof(UnitCatalog));
            SpaceStationData stations = assets.Load<SpaceStationData>(nameof(SpaceStationData));
            HashSet<SquadronType> squadrons = new HashSet<SquadronType>();
            foreach (FactionType faction in Factions(battle))
            {
                FactionDefinition definition = factions.Get(faction);
                AddBay(squadrons, stations.GetHangarBay(faction));
                foreach (ShipType ship in definition.Ships.Keys)
                {
                    ShipData shipData = assets.Load<ShipData>(units.GetShip(ship).Data.AssetGUID);
                    if (shipData.HangarMaxActive == 0) continue;
                    foreach (HangarBay bay in shipData.HangarBays)
                        AddBay(squadrons, bay);
                }
                foreach (SquadronType squadron in definition.Squadrons.Keys) squadrons.Add(squadron);
            }
            return squadrons;
        }

        private static void BeginShared(CachedAssetService assets, BattleDefinition battle, IBattlePreloadContribution ui)
        {
            assets.BeginPreload<FactionCatalog>(nameof(FactionCatalog));
            assets.BeginPreload<UnitCatalog>(nameof(UnitCatalog));
            assets.BeginPreload<SpaceStationData>(nameof(SpaceStationData));
            assets.BeginPreload<StationLevelData>(nameof(StationLevelData));
            assets.BeginPreload<MiningFacilityCatalog>(nameof(MiningFacilityCatalog));
            assets.BeginPreload<DefendPlatformCatalog>(nameof(DefendPlatformCatalog));
            assets.BeginPreload<SuperWeaponCatalog>(nameof(SuperWeaponCatalog));
            assets.BeginPreload<WeaponsData>(nameof(WeaponsData));
            assets.BeginPreload<DamageMatrixData>(nameof(DamageMatrixData));
            assets.BeginPreload<LayerData>(nameof(LayerData));
            assets.BeginPreload<ReinforcementData>(nameof(ReinforcementData));
            assets.BeginPreload<BattleRulesCatalog>(nameof(BattleRulesCatalog));
            assets.BeginPreload<MatchupRules>(nameof(MatchupRules));
            // Same batch as before; MiniMapData now starts one slot earlier (loads in a batch run concurrently).
            ui.BeginShared(assets, battle.Mode);
            assets.BeginPreload<ShipAbilityCatalog>(nameof(ShipAbilityCatalog));
            assets.BeginPreload<CameraData>(nameof(CameraData));
            assets.BeginPreload<CinematicCameraData>(nameof(CinematicCameraData));
            assets.BeginPreload<SharedSelectionData>(nameof(SharedSelectionData));
            assets.BeginPreload<SuperWeaponData>(nameof(SuperWeaponData));
            assets.BeginPreload<EconomyData>(nameof(EconomyData));
            assets.BeginPreload<CaptureSiteData>(nameof(CaptureSiteData));
            if (battle.Mode == GameMode.Survival) assets.BeginPreload<SurvivalWaveData>(nameof(SurvivalWaveData));
        }

        internal static IEnumerable<string> PlatformDataKeys(IAssetService assets, BattleDefinition battle) =>
            DefendPlatforms(assets, battle).Select(platform => platform.DataAddress);

        // Structures of a feature the battle switches off stay unloaded; BattlePreloadKey holds these two features.
        private static IEnumerable<DefendPlatformDefinition> DefendPlatforms(IAssetService assets, BattleDefinition battle) =>
            battle.HasFeature(BattleFeatures.DefendPlatforms)
                ? assets.Load<DefendPlatformCatalog>(nameof(DefendPlatformCatalog)).Platforms
                : Array.Empty<DefendPlatformDefinition>();

        // Two rows may share one prefab; it loads once.
        private static IEnumerable<MiningFacilityDefinition> MiningFacilities(IAssetService assets, BattleDefinition battle) =>
            battle.HasFeature(BattleFeatures.MiningSites)
                ? assets.Load<MiningFacilityCatalog>(nameof(MiningFacilityCatalog)).Facilities
                    .GroupBy(facility => facility.ViewAddress).Select(sameView => sameView.First())
                : Array.Empty<MiningFacilityDefinition>();

        // BattleScope reads the basic platform and facility colliders while it builds.
        private static void BeginStructureData(CachedAssetService assets, BattleDefinition battle)
        {
            if (battle.HasFeature(BattleFeatures.DefendPlatforms))
            {
                assets.BeginPreloadComponent<DefendPlatform>(
                    assets.Load<DefendPlatformCatalog>(nameof(DefendPlatformCatalog)).BasicPlatform.ViewAddress);
            }

            if (battle.HasFeature(BattleFeatures.MiningSites))
            {
                assets.BeginPreloadComponent<MiningFacility>(
                    assets.Load<MiningFacilityCatalog>(nameof(MiningFacilityCatalog)).BasicFacility.ViewAddress);
            }

            foreach (MiningFacilityDefinition facility in MiningFacilities(assets, battle))
            {
                assets.BeginPreload<MiningFacilityData>(facility.DataAddress);
            }

            foreach (string key in PlatformDataKeys(assets, battle)) assets.BeginPreload<DefendPlatformData>(key);
        }

        private static void AddWreck(List<string> keys, UnitWreckData wreck)
        {
            if (wreck != null) keys.Add(wreck.PrefabKey);
        }

        private static void AddBay(HashSet<SquadronType> squadrons, HangarBay bay)
        {
            if (bay.Reserve > 0 && bay.MaxActive > 0) squadrons.Add(bay.SquadronType);
        }
    }
}
