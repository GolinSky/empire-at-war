using EmpireAtWar.Battle.Health;
using System;
using System.Collections.Generic;
using System.IO;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Assets;
using ShipEntity = EmpireAtWar.Battle.Entities.Ships.Ship;
using SpaceStationEntity = EmpireAtWar.Battle.Entities.SpaceStations.SpaceStation;
using MiningFacilityEntity = EmpireAtWar.Battle.Entities.MiningFacilities.MiningFacility;
using DefendPlatformEntity = EmpireAtWar.Battle.Entities.DefendPlatforms.DefendPlatform;

namespace EmpireAtWar.Platform.Saves
{
    /// <summary>Verifies a save against current game data and map counts before loading the battle scene.</summary>
    public sealed class BattleSaveValidator
    {
        private const ShipAbilityId LEGACY_HOME_ONE_CONCENTRATE_FIRE = (ShipAbilityId)16;
        private const ShipAbilityId LEGACY_MC30C_TORPEDO_SALVO = (ShipAbilityId)36;
        private const ShipAbilityId LEGACY_BOTHAN_COORDINATED_ASSAULT = (ShipAbilityId)42;

        private readonly IAssetService _assets;
        private readonly MapGenerationSettings _mapSettings;

        public BattleSaveValidator(IAssetService assets, MapGenerationSettings mapSettings = null)
        {
            _assets = assets;
            _mapSettings = mapSettings;
        }

        /// <summary>
        /// Rejects saves that cannot be restored and fits ship hangars and hardpoints to current data.
        /// Changes are committed only when every check passes.
        /// </summary>
        /// <returns>One line per distinct adjustment for the player, empty when the save already matched.</returns>
        public IReadOnlyList<string> Validate(BattleSave save, BattleDefinition definition)
        {
            FactionCatalog factions = _assets.Load<FactionCatalog>(nameof(FactionCatalog));
            UnitCatalog units = _assets.Load<UnitCatalog>(nameof(UnitCatalog));
            ValidateMapCounts(save, definition);
            ValidateSurvival(save, definition, factions);
            ValidateControlGroups(save.ControlGroups);
            ValidateLosses(save.PlayerLosses, units, factions);
            ValidateLosses(save.EnemyLosses, units, factions);

            MiningFacilityCatalog mines = _assets.Load<MiningFacilityCatalog>(nameof(MiningFacilityCatalog));
            DefendPlatformCatalog platforms = _assets.Load<DefendPlatformCatalog>(nameof(DefendPlatformCatalog));
            SuperWeaponCatalog superWeapons = _assets.Load<SuperWeaponCatalog>(nameof(SuperWeaponCatalog));
            StationLevelData levels = _assets.Load<StationLevelData>(nameof(StationLevelData));
            BattleRules rules = _assets.Load<BattleRulesCatalog>(nameof(BattleRulesCatalog)).Get(definition.Ruleset);

            var rosters = new Dictionary<PlayerId, FactionRoster>();
            var players = new Dictionary<PlayerId, BattlePlayer>();
            foreach (BattlePlayer player in definition.Players)
            {
                players.Add(player.Slot.Id, player);
                if (player.Has(BattleFeatures.Economy))
                    rosters.Add(player.Slot.Id, new FactionRoster(
                        factions.Get(player.Slot.Faction), mines, platforms, superWeapons, rules, _assets, units,
                        player.Features));
            }

            var entityIds = new HashSet<long>();
            var facilityIds = new HashSet<long>();
            var squadrons = new Dictionary<long, UnitSave>();
            foreach (StructureSave structure in save.Structures)
            {
                if (!entityIds.Add(structure.Id)) throw new InvalidDataException($"Duplicate entity id {structure.Id}.");
                if (structure.Kind is not (StructureKind.SpaceStation or StructureKind.SecondStation))
                    facilityIds.Add(structure.Id);
            }
            foreach (UnitSave unit in save.Units)
            {
                if (!entityIds.Add(unit.Id)) throw new InvalidDataException($"Duplicate entity id {unit.Id}.");
                if (!unit.UnitType.IsShip) squadrons.Add(unit.Id, unit);
            }

            var siteFacilities = ValidateSitesAndZones(save, players, facilityIds);
            var adoptedSquadrons = new HashSet<long>();
            var changes = new SaveChanges(save.Header.Version < BattleSaveHeader.CURRENT_VERSION);
            foreach (StructureSave structure in save.Structures)
                ValidateStructure(structure, players, rosters, factions, siteFacilities, squadrons, adoptedSquadrons);
            foreach (UnitSave unit in save.Units)
                ValidateUnit(unit, players, rosters, factions, units, squadrons, adoptedSquadrons, save.Header.Version,
                    changes);
            ValidatePlayers(save.Players, players, rosters, levels, squadrons, units);
            ValidateCombatAndVictory(save, players, entityIds);

            // Commit only after all checks pass, so a rejected or retried load keeps the saved values.
            foreach ((UnitSave unit, UnitHealthSave health) in changes.Health)
                unit.SetMigratedHealth(health);
            foreach ((UnitSave unit, AbilitySlotSave[] slots) in changes.Abilities)
                unit.WithAbilities(slots);
            foreach ((UnitSave unit, HangarSave hangar) in changes.Hangars)
                unit.WithHangar(hangar);
            if (changes.MigratesHangarStock)
                save.Header.FinishHangarMigration();
            return changes.Notes;
        }

        internal static void ValidateControlGroups(ControlGroupSave[] groups)
        {
            var slots = new HashSet<(PlayerId Owner, int Slot)>();
            foreach (ControlGroupSave group in groups)
            {
                if (group.Slot < 0 || group.Slot >= ControlGroupModel.SLOT_COUNT)
                    throw new InvalidDataException($"Saved squad slot {group.Slot} is outside 0–9.");
                if (!slots.Add((group.Owner, group.Slot)))
                    throw new InvalidDataException($"Duplicate saved squad slot {group.Slot} for player {group.Owner}.");
            }
        }

        private static void ValidateLosses(IReadOnlyList<BattleUnitLoss> losses, UnitCatalog units,
            FactionCatalog factions)
        {
            var types = new HashSet<(BattleLossKind, int, int)>();
            foreach (BattleUnitLoss loss in losses)
            {
                if (loss == null || loss.Count <= 0)
                    throw new InvalidDataException("Saved battle losses must have positive counts.");
                bool validType = loss.Kind switch
                {
                    BattleLossKind.Ship => units.TryGetShip(loss.TypeId, out _),
                    BattleLossKind.Squadron => units.TryGetSquadron(loss.TypeId, out _),
                    BattleLossKind.SpaceStation => factions.Contains(loss.StationFaction),
                    BattleLossKind.DefendPlatform => Enum.IsDefined(typeof(DefendPlatformType), loss.DefendPlatformType),
                    BattleLossKind.MiningFacility => Enum.IsDefined(typeof(MiningFacilityType), loss.MiningFacilityType),
                    _ => false
                };
                bool validLevel = loss.Kind == BattleLossKind.SpaceStation ? loss.StationLevel > 0 : loss.StationLevel == 0;
                if (!validType || !validLevel || !types.Add((loss.Kind, loss.TypeId, loss.StationLevel)))
                    throw new InvalidDataException("Saved battle losses contain an invalid or duplicate type.");
            }
        }

        private void ValidateMapCounts(BattleSave save, BattleDefinition definition)
        {
            if (_mapSettings == null) return;
            MapSizeSettings size = _mapSettings.GetSize(definition.Map.Size);
            if (definition.Map.Type == MapType.Full)
            {
                PlanetMapProfileEntry profile = _mapSettings.Profiles.Get(definition.Map.Planet);
                if (profile.Archetype.Kind != MapArchetypeKind.OpenField || definition.Slots.Count > 4)
                    size = size.ForArchetype(profile, definition.Slots.Count);
            }
            int expectedZones = definition.Map.Type == MapType.Full ? 1 + 2 * size.AdditionalZonePairCount : 0;
            if (save.ReinforcementZones.Length != expectedZones)
                throw new InvalidDataException($"Saved {save.ReinforcementZones.Length} reinforcement zones; the map has {expectedZones}.");
            int expectedSites = 0;
            int optionalDocks = 0;
            if (definition.HasFeature(BattleFeatures.CaptureSites) && definition.HasFeature(BattleFeatures.MiningSites))
            {
                if (definition.Map.Type == MapType.Survival)
                {
                    if (save.CaptureSites.Length == SurvivalSiteCounts.GetSiteCount(size, true)) return;
                    expectedSites = SurvivalSiteCounts.GetSiteCount(size, false);
                }
                else if (definition.Map.Type == MapType.Full)
                {
                    // Only the first Merchant Space Dock is guaranteed; the map may hold fewer than it aims for.
                    int docks = Math.Min(definition.Map.DockLimit, size.DockCount);
                    optionalDocks = Math.Max(0, docks - 1);
                    expectedSites = definition.Slots.Count * (1 + _mapSettings.HomeSatelliteCount) +
                        _mapSettings.MainZoneMiningCount + _mapSettings.MainZoneSatelliteCount +
                        2 * size.AdditionalZonePairCount * (1 + _mapSettings.AdditionalZoneSatelliteCount) +
                        size.FreeSatelliteCount + docks - optionalDocks;
                }
            }
            if (save.CaptureSites.Length < expectedSites || save.CaptureSites.Length > expectedSites + optionalDocks)
                throw new InvalidDataException($"Saved {save.CaptureSites.Length} capture sites; the map has " +
                    (optionalDocks > 0 ? $"{expectedSites} to {expectedSites + optionalDocks}." : $"{expectedSites}."));
        }

        private static void ValidateSurvival(BattleSave save, BattleDefinition definition, FactionCatalog factions)
        {
            if (definition.Mode != GameMode.Survival)
            {
                if (save.Survival != null) throw new InvalidDataException("Non-Survival save contains Survival wave data.");
                return;
            }
            SurvivalSave survival = save.Survival;
            if (survival == null || survival.WaveIndex < 1 || survival.DirectorWave < 0 ||
                !Enum.IsDefined(typeof(SurvivalPhase), survival.Phase))
                throw new InvalidDataException("Saved Survival wave state is invalid.");
            foreach (UnitTypeSave pending in survival.Pending)
            {
                UnitTypeId type = pending.UnitType;
                if (!IsFielded(factions, type))
                    throw new InvalidDataException($"Saved pending wave unit {type} is not valid.");
            }
        }

        private static HashSet<long> ValidateSitesAndZones(BattleSave save,
            IReadOnlyDictionary<PlayerId, BattlePlayer> players, HashSet<long> facilityIds)
        {
            foreach (ReinforcementZoneSave zone in save.ReinforcementZones)
                if ((!zone.Owner.IsNone && !players.ContainsKey(zone.Owner)) ||
                    (!zone.CapturingPlayer.IsNone && !players.ContainsKey(zone.CapturingPlayer)))
                    throw new InvalidDataException("Saved reinforcement zone references an unknown player.");
            var siteFacilities = new HashSet<long>();
            foreach (CaptureSiteSave site in save.CaptureSites)
            {
                if (!Enum.IsDefined(typeof(CaptureSiteState), site.State) ||
                    !Enum.IsDefined(typeof(SiteFacilityType), site.FacilityType) ||
                    (!site.Owner.IsNone && !players.ContainsKey(site.Owner)) ||
                    (!site.CapturingPlayer.IsNone && !players.ContainsKey(site.CapturingPlayer)))
                    throw new InvalidDataException("Saved capture site state is invalid.");
                if ((site.State == CaptureSiteState.Operational || site.State == CaptureSiteState.Constructing) &&
                    (!facilityIds.Contains(site.FacilityId) || !siteFacilities.Add(site.FacilityId)))
                    throw new InvalidDataException($"Capture site facility {site.FacilityId} is missing from restored structures.");
            }
            return siteFacilities;
        }

        private void ValidateStructure(StructureSave structure, IReadOnlyDictionary<PlayerId, BattlePlayer> players,
            IReadOnlyDictionary<PlayerId, FactionRoster> rosters, FactionCatalog factions, HashSet<long> siteFacilities,
            IReadOnlyDictionary<long, UnitSave> squadrons, HashSet<long> adoptedSquadrons)
        {
            if (!players.ContainsKey(structure.Owner))
                throw new InvalidDataException($"Structure {structure.Id} belongs to unknown player {structure.Owner}.");
            if (structure.Kind is not (StructureKind.SpaceStation or StructureKind.SecondStation) &&
                (!float.IsFinite(structure.ConstructionProgress) || structure.ConstructionProgress < 0f ||
                 structure.ConstructionProgress > 1f || !float.IsFinite(structure.ConstructionBuildTime) ||
                 structure.ConstructionBuildTime < 0f ||
                 (structure.ConstructionProgress < 1f && structure.ConstructionBuildTime == 0f)))
                throw new InvalidDataException($"Structure {structure.Id} has invalid construction progress or duration.");
            switch (structure.Kind)
            {
                case StructureKind.SpaceStation:
                case StructureKind.SecondStation:
                    if (!factions.Contains(structure.StationFaction))
                        throw new InvalidDataException($"Station {structure.Id} has unknown faction {FactionLogKeys.Get(structure.StationFaction)}.");
                    ValidateHardPoints(_assets.LoadComponent<SpaceStationEntity>(SpaceStationAssets.GetViewKey(factions.Get(structure.StationFaction))),
                        structure.Health, structure.Id);
                    ValidateHangar(structure.Hangar, 1, squadrons, adoptedSquadrons, structure.Id);
                    break;
                case StructureKind.MiningFacility:
                    MiningFacilityType mineType = structure.MiningFacilityType;
                    if (!Enum.IsDefined(typeof(MiningFacilityType), mineType) ||
                        (!siteFacilities.Contains(structure.Id) && rosters.TryGetValue(structure.Owner, out FactionRoster mineRoster) &&
                         !mineRoster.MiningFacilities.ContainsKey(mineType)))
                        throw new InvalidDataException($"Mining facility {mineType} cannot be restored for {structure.Owner}.");
                    ValidateHardPoints(_assets.LoadComponent<MiningFacilityEntity>(
                        MiningFacilityAssets.GetViewKey(mineType)),
                        structure.Health, structure.Id);
                    ValidateHangar(structure.Hangar, 0, squadrons, adoptedSquadrons, structure.Id);
                    break;
                case StructureKind.DefendPlatform:
                    DefendPlatformType platformType = structure.DefendPlatformType;
                    if (!Enum.IsDefined(typeof(DefendPlatformType), platformType) ||
                        (!siteFacilities.Contains(structure.Id) && rosters.TryGetValue(structure.Owner, out FactionRoster platRoster) &&
                         !platRoster.DefendPlatforms.ContainsKey(platformType)))
                        throw new InvalidDataException($"Defense platform {platformType} cannot be restored for {structure.Owner}.");
                    ValidateHardPoints(_assets.LoadComponent<DefendPlatformEntity>(
                        DefendPlatformAssets.GetViewName(platformType)), structure.Health, structure.Id);
                    ValidateHangar(structure.Hangar, 0, squadrons, adoptedSquadrons, structure.Id);
                    break;
                default:
                    throw new InvalidDataException($"Unknown structure kind {structure.Kind}.");
            }
        }

        private void ValidateUnit(UnitSave unit, IReadOnlyDictionary<PlayerId, BattlePlayer> players,
            IReadOnlyDictionary<PlayerId, FactionRoster> rosters, FactionCatalog factions, UnitCatalog units,
            IReadOnlyDictionary<long, UnitSave> squadrons, HashSet<long> adoptedSquadrons, int saveVersion,
            SaveChanges changes)
        {
            if (!players.ContainsKey(unit.Owner))
                throw new InvalidDataException($"Unit {unit.Id} belongs to unknown player {unit.Owner}.");
            if (unit.UnitType.IsShip)
            {
                ShipType shipType = unit.UnitType.ShipType;
                if (!IsFielded(factions, unit.UnitType) ||
                    (rosters.TryGetValue(unit.Owner, out FactionRoster roster) && !ShipRequestRestore.CanRestoreShip(roster, shipType)))
                    throw new InvalidDataException($"Ship {UnitKeys.Get(shipType)} cannot be restored for {unit.Owner}.");
                ShipDefinition ship = units.GetShip(shipType);
                ShipData data = _assets.Load<ShipData>(ship.Data.AssetGUID);
                ShipEntity view = _assets.LoadComponent<ShipEntity>(ship.View.AssetGUID);
                UnitHealthSave health = FitHardPoints(unit, shipType, view.Bindings.Health[0].ShipUnits.Count, changes);
                ValidateHardPoints(view, health, unit.Id);
                AbilitySlotSave[] slots = MigrateShipAbilities(shipType, unit.Abilities);
                ValidateAbilities(slots, data.Abilities, unit.Id);
                if (slots != unit.Abilities)
                    changes.Abilities.Add((unit, slots));
                HangarSave hangar = unit.Hangar;
                if (changes.MigratesHangarStock &&
                    HangarStockMigration.TryMigrate(unit, data.HangarBays, saveVersion, out HangarSave migrated))
                {
                    hangar = migrated;
                    changes.Hangars.Add((unit, migrated));
                }
                else
                {
                    HangarSave fitted = HangarBayFit.Fit(hangar, data.HangarBays, unit.Id, out int released);
                    if (!ReferenceEquals(fitted, hangar))
                    {
                        hangar = fitted;
                        changes.Hangars.Add((unit, fitted));
                        changes.Note($"{UnitKeys.Get(shipType)}: hangar bays updated to current data.");
                        if (released > 0)
                            changes.Note($"{UnitKeys.Get(shipType)}: squadrons from removed hangar bays now fly without a bay.");
                    }
                }
                ValidateHangar(hangar, data.HangarBays.Count, squadrons, adoptedSquadrons, unit.Id);
                return;
            }
            SquadronType squadronType = unit.UnitType.SquadronType;
            if (!IsFielded(factions, unit.UnitType))
                throw new InvalidDataException($"Squadron {unit.Id} has unknown squadron type {UnitKeys.Get(squadronType)}.");
            SquadronDefinition squadron = units.GetSquadron(squadronType);
            SquadronData squadronData = _assets.Load<SquadronData>(squadron.Data.AssetGUID);
            AbilitySlotSave[] squadronSlots = unit.Abilities;
            if (squadronType == KnownSquadrons.TIE_AVENGER && squadronSlots is { Length: 1 } &&
                squadronSlots[0] is { Id: ShipAbilityId.BoostWeaponPower })
            {
                squadronSlots = Array.Empty<AbilitySlotSave>();
                changes.Abilities.Add((unit, squadronSlots));
            }
            ValidateAbilities(squadronSlots, squadronData.Abilities, unit.Id);
            ValidateHangar(unit.Hangar, 0, squadrons, adoptedSquadrons, unit.Id);
            int fighters = _assets.LoadComponent<Squadron>(squadron.View.AssetGUID).Bindings.SquadronHealth.FighterCount;
            if (unit.Health == null || unit.Health.MemberHull.Length != fighters || unit.Health.MemberShields.Length != fighters)
                throw new InvalidDataException($"Saved {unit.Health?.MemberHull.Length ?? 0} fighters; {UnitKeys.Get(squadronType)} has {fighters}.");
        }

        /// <summary>
        /// Keeps saved hardpoint health in prefab order: added hardpoints start at full health, extra saved ones are
        /// dropped.
        /// </summary>
        private static UnitHealthSave FitHardPoints(UnitSave unit, ShipType shipType, int hardPointCount, SaveChanges changes)
        {
            UnitHealthSave health = unit.Health;
            if (health?.HardPoints == null || health.HardPoints.Length == hardPointCount) return health;
            int savedCount = health.HardPoints.Length;
            var hardPoints = new float[hardPointCount];
            int kept = Math.Min(savedCount, hardPointCount);
            Array.Copy(health.HardPoints, hardPoints, kept);
            Array.Fill(hardPoints, 1f, kept, hardPointCount - kept);
            health = UnitHealthSave.ForShip(health.Hull, health.Shields, hardPoints);
            changes.Health.Add((unit, health));
            changes.Note(hardPointCount > savedCount
                ? $"{UnitKeys.Get(shipType)}: {hardPointCount - savedCount} hardpoints added at full health."
                : $"{UnitKeys.Get(shipType)}: {savedCount - hardPointCount} hardpoints removed.");
            return health;
        }

        /// <summary>
        /// The factories spawn only units some faction roster fields; a unit retired from every roster cannot be
        /// restored, even for a player without an economy roster.
        /// </summary>
        private static bool IsFielded(FactionCatalog factions, UnitTypeId type) => type.IsShip
            ? factions.TryGetShipFactionData(type.ShipType, out _)
            : factions.TryGetSquadronFactionData(type.SquadronType, out _);

        private static AbilitySlotSave[] MigrateShipAbilities(ShipType shipType, AbilitySlotSave[] slots)
        {
            if (slots == null || slots.Length == 0)
            {
                if (shipType is KnownShips.SECUTOR or KnownShips.KELDABE)
                    return new[]
                    {
                        AbilitySlotSave.Ready(ShipAbilityId.BoostShieldPower),
                        AbilitySlotSave.Ready(ShipAbilityId.BoostWeaponPower)
                    };
                if (shipType == KnownShips.AGGRESSOR)
                    return new[] { AbilitySlotSave.Ready(ShipAbilityId.FullSalvo) };
                return slots;
            }
            return shipType switch
            {
                KnownShips.QUASAR_FIRE when slots.Length == 2 && slots[0] is { Id: ShipAbilityId.BoostWeaponPower } &&
                    slots[1] is { Id: ShipAbilityId.TractorBeam } => new[] { slots[0] },
                KnownShips.HOME_ONE when slots.Length == 2 && slots[0] is { Id: LEGACY_HOME_ONE_CONCENTRATE_FIRE } &&
                    slots[1] is { Id: ShipAbilityId.BoostShieldPower }
                    => new[] { slots[0].WithId(ShipAbilityId.ConcentrateFire), slots[1] },
                KnownShips.BOTHAN_ASSAULT_CRUISER when slots[0] is { Id: LEGACY_BOTHAN_COORDINATED_ASSAULT } &&
                    (slots.Length == 1 || (slots.Length == 2 && slots[1] is { Id: ShipAbilityId.TractorBeam }))
                    => new[] { slots[0].WithId(ShipAbilityId.FullSalvo) },
                KnownShips.MC30C when slots.Length == 1 && slots[0] is { Id: LEGACY_MC30C_TORPEDO_SALVO }
                    => new[] { slots[0].WithId(ShipAbilityId.FullSalvo) },
                KnownShips.VICTORY or KnownShips.LUPUS or KnownShips.RECALCITRANT
                    when slots.Length == 1 &&
                    slots[0] is { Id: ShipAbilityId.BoostWeaponPower }
                    => new[] { slots[0].WithId(ShipAbilityId.FullSalvo) },
                KnownShips.PELESET when slots.Length == 2 && slots[0] is { Id: ShipAbilityId.BoostShieldPower } &&
                    slots[1] is { Id: ShipAbilityId.BoostWeaponPower }
                    => new[] { slots[0], slots[1].WithId(ShipAbilityId.FullSalvo) },
                KnownShips.XYSTON when slots.Length == 2 && slots[0] is { Id: ShipAbilityId.XystonSuperlaser } &&
                    slots[1] is { Id: ShipAbilityId.TractorBeam }
                    => new[] { slots[0], AbilitySlotSave.Ready(ShipAbilityId.FullSalvo) },
                KnownShips.XYSTON when slots.Length == 3 && slots[0] is { Id: ShipAbilityId.XystonSuperlaser } &&
                    slots[1] is { Id: ShipAbilityId.TractorBeam } && slots[2] is { Id: ShipAbilityId.FullSalvo }
                    => new[] { slots[0], slots[2] },
                KnownShips.EXECUTOR when slots.Length == 2 && slots[0] is { Id: ShipAbilityId.ExecutorLaserBeam } &&
                    slots[1] is { Id: ShipAbilityId.TractorBeam }
                    => new[] { slots[1], AbilitySlotSave.Ready(ShipAbilityId.BoostWeaponPower) },
                KnownShips.EXECUTOR when slots.Length == 3 && slots[0] is { Id: ShipAbilityId.ExecutorLaserBeam } &&
                    slots[1] is { Id: ShipAbilityId.TractorBeam } && slots[2] is { Id: ShipAbilityId.BoostWeaponPower }
                    => new[] { slots[1], slots[2] },
                KnownShips.ARQUITENS_IMPERIAL_CRUISER when slots.Length == 1 && slots[0] is { Id: ShipAbilityId.FullSalvo }
                    => new[] { slots[0].WithId(ShipAbilityId.BoostWeaponPower) },
                KnownShips.IMPERIAL_VENATOR when slots.Length == 1 && slots[0] is { Id: ShipAbilityId.ImperialVenatorIntensifyFirepower }
                    => new[] { slots[0].WithId(ShipAbilityId.PowerToMainBatteries) },
                KnownShips.NEBULON_B when slots.Length == 1 && slots[0] is { Id: ShipAbilityId.BoostShieldPower }
                    => new[] { slots[0], AbilitySlotSave.Ready(ShipAbilityId.BoostWeaponPower) },
                KnownShips.ALLEGIANCE when slots.Length == 2 && slots[0] is { Id: ShipAbilityId.PowerToMainBatteries } &&
                    slots[1] is { Id: ShipAbilityId.TractorBeam }
                    => new[] { slots[0].WithId(ShipAbilityId.BoostShieldPower), slots[1] },
                KnownShips.INTERDICTOR_STAR_DESTROYER when slots.Length == 1 && slots[0] is { Id: ShipAbilityId.BoostWeaponPower }
                    => new[] { slots[0].WithId(ShipAbilityId.DauntlessSensorJamming), AbilitySlotSave.Ready(ShipAbilityId.Interdict) },
                KnownShips.INTERDICTOR_STAR_DESTROYER when slots.Length == 2 && slots[0] is { Id: ShipAbilityId.BoostWeaponPower } &&
                    slots[1] is { Id: ShipAbilityId.DauntlessSensorJamming }
                    => new[] { slots[1], AbilitySlotSave.Ready(ShipAbilityId.Interdict) },
                KnownShips.HEAVY_DREADNOUGHT when slots.Length == 1 && slots[0] is { Id: ShipAbilityId.Assault }
                    => new[] { slots[0], AbilitySlotSave.Ready(ShipAbilityId.DauntlessSensorJamming) },
                KnownShips.MUNIFICENT when slots.Length == 1 && slots[0] is { Id: ShipAbilityId.BoostWeaponPower }
                    => new[] { slots[0], AbilitySlotSave.Ready(ShipAbilityId.DauntlessSensorJamming) },
                KnownShips.PRAETOR when slots.Length == 1 && slots[0] is { Id: ShipAbilityId.FullSalvo }
                    => new[] { slots[0].WithId(ShipAbilityId.BoostWeaponPower), AbilitySlotSave.Ready(ShipAbilityId.BoostShieldPower) },
                KnownShips.PRAETOR when (slots.Length == 2 ||
                    (slots.Length == 3 && slots[2] is { Id: ShipAbilityId.BoostWeaponPower })) &&
                    slots[0] is { Id: ShipAbilityId.FullSalvo } && slots[1] is { Id: ShipAbilityId.BoostShieldPower }
                    => new[] { slots[0].WithId(ShipAbilityId.BoostWeaponPower), slots[1] },
                KnownShips.MC80_JUSTICE or KnownShips.ASSAULT_FRIGATE_MK_II when slots.Length == 1 &&
                    slots[0] is { Id: ShipAbilityId.BoostShieldPower }
                    => new[] { slots[0].WithId(ShipAbilityId.BoostWeaponPower) },
                KnownShips.MON_CAL_CRUISER or KnownShips.MC80B_REMONDA when slots.Length == 1 &&
                    slots[0] is { Id: ShipAbilityId.BoostShieldPower }
                    => new[] { slots[0], AbilitySlotSave.Ready(ShipAbilityId.BoostWeaponPower) },
                KnownShips.VENATOR or KnownShips.VENATOR_II when slots.Length == 2 && slots[0] is { Id: ShipAbilityId.BoostShieldPower } &&
                    slots[1] is { Id: ShipAbilityId.BoostWeaponPower }
                    => new[] { slots[0], slots[1].WithId(ShipAbilityId.PowerToMainBatteries) },
                _ => slots
            };
        }

        private static void ValidateHardPoints(EntityView view, UnitHealthSave health, long entityId)
        {
            int expected = view.Bindings.Health[0].ShipUnits.Count;
            int actual = health != null && health.HardPoints != null ? health.HardPoints.Length : -1;
            if (actual != expected)
                throw new InvalidDataException($"Saved {actual} hardpoints for entity {entityId}; current prefab has {expected}.");
        }

        private static void ValidateAbilities(AbilitySlotSave[] saved, IReadOnlyList<ShipAbilityId> expected, long entityId)
        {
            int count = saved != null ? saved.Length : 0;
            bool hasShieldPower = false;
            for (int i = 0; i < count; i++)
            {
                if (saved[i].Id != ShipAbilityId.BoostShieldPower) continue;
                if (hasShieldPower)
                    throw new InvalidDataException($"Saved unit {entityId} has multiple shield power slots after legacy migration.");
                hasShieldPower = true;
            }
            if (count != expected.Count)
                throw new InvalidDataException($"Saved {count} ability slots for unit {entityId}; current data has {expected.Count}.");
            for (int i = 0; i < count; i++)
                if (saved[i].Id != expected[i] || !Enum.IsDefined(typeof(ShipAbilityState), saved[i].State))
                    throw new InvalidDataException($"Saved ability slot {i} ({saved[i].Id}) does not match {expected[i]}.");
        }

        private static void ValidateHangar(HangarSave hangar, int bayCount,
            IReadOnlyDictionary<long, UnitSave> squadrons, HashSet<long> adoptedSquadrons, long entityId)
        {
            if (bayCount == 0)
            {
                if (hangar != null) throw new InvalidDataException($"Entity {entityId} has no hangar, but hangar data was saved.");
                return;
            }
            if (hangar == null || hangar.Reserve == null || hangar.Reserve.Length != bayCount)
                throw new InvalidDataException(
                    $"Saved {hangar?.Reserve?.Length ?? 0} hangar bays for entity {entityId}; current data has {bayCount}.");
            foreach (LaunchedSquadronSave launched in hangar.Launched)
            {
                if (launched.Bay < 0 || launched.Bay >= bayCount)
                    throw new InvalidDataException($"Invalid hangar bay {launched.Bay} on entity {entityId}.");
                if (!squadrons.ContainsKey(launched.SquadronId) || !adoptedSquadrons.Add(launched.SquadronId))
                    throw new InvalidDataException($"Launched squadron {launched.SquadronId} is missing from restored units.");
            }
        }

        private static void ValidatePlayers(PlayerSave[] saves, IReadOnlyDictionary<PlayerId, BattlePlayer> players,
            IReadOnlyDictionary<PlayerId, FactionRoster> rosters, StationLevelData levels,
            IReadOnlyDictionary<long, UnitSave> squadrons, UnitCatalog units)
        {
            var seen = new HashSet<PlayerId>();
            foreach (PlayerSave save in saves)
            {
                if (!seen.Add(save.Player) || !rosters.TryGetValue(save.Player, out FactionRoster roster) ||
                    save.StationLevel < 1 || save.StationLevel > levels.MaxLevel)
                    throw new InvalidDataException($"Player {save.Player} state is invalid.");
                // More tiers than the line has now is valid: an older save, restored at the line's last tier.
                foreach (ResearchSave research in save.Research)
                    if (!Enum.IsDefined(typeof(ResearchType), research.Type) ||
                        !roster.ResearchLines.ContainsKey(research.Type) || research.CompletedTiers < 0)
                        throw new InvalidDataException($"Saved research {research.Type} is not valid for {save.Player}.");
                ValidateRequests(save.Production, roster, levels, units);
                ValidateRequests(save.Reserve, roster, levels, units);
                ValidateRequests(save.PendingBuilds, roster, levels, units);
                foreach (long id in save.PaidSquadrons)
                    if (!squadrons.TryGetValue(id, out UnitSave unit) || unit.Owner != save.Player ||
                        !roster.Squadrons.ContainsKey(unit.UnitType.SquadronType))
                        throw new InvalidDataException($"Paid squadron {id} is missing from restored units.");
                bool isAi = players[save.Player].Slot.IsAi;
                foreach (SuperWeaponSave weapon in save.SuperWeapons)
                    if (!Enum.IsDefined(typeof(SuperWeaponType), weapon.Type) ||
                        !Enum.IsDefined(typeof(SuperWeaponState), weapon.State) ||
                        (isAi && weapon.State == SuperWeaponState.Charging && !roster.SuperWeapons.ContainsKey(weapon.Type)))
                        throw new InvalidDataException($"Saved superweapon {weapon.Type} is not valid for {save.Player}.");
            }
        }

        private static void ValidateRequests(UnitRequestSave[] requests, FactionRoster roster, StationLevelData levels,
            UnitCatalog units)
        {
            foreach (UnitRequestSave request in requests)
            {
                bool valid = request.Kind switch
                {
                    UnitRequestKind.Ship => units.TryGetShip(request.Key, out _) &&
                        ShipRequestRestore.CanRestoreShip(roster, (ShipType)request.Key),
                    UnitRequestKind.Squadron => units.TryGetSquadron(request.Key, out _) &&
                        roster.Squadrons.ContainsKey((SquadronType)request.Key),
                    UnitRequestKind.Level => request.Key >= 1 && levels.GetLevelFactionData(request.Key) != null,
                    UnitRequestKind.MiningFacility => Enum.IsDefined(typeof(MiningFacilityType), (MiningFacilityType)request.Key) &&
                        roster.MiningFacilities.ContainsKey((MiningFacilityType)request.Key),
                    UnitRequestKind.DefendPlatform => Enum.IsDefined(typeof(DefendPlatformType), (DefendPlatformType)request.Key) &&
                        roster.DefendPlatforms.ContainsKey((DefendPlatformType)request.Key),
                    UnitRequestKind.Research => Enum.IsDefined(typeof(ResearchType), (ResearchType)request.Key) &&
                        roster.ResearchLines.TryGetValue((ResearchType)request.Key, out ResearchLineData line) &&
                        request.Tier >= 1 && request.Tier <= line.Tiers.Length,
                    UnitRequestKind.SuperWeapon => Enum.IsDefined(typeof(SuperWeaponType), (SuperWeaponType)request.Key) &&
                        roster.SuperWeapons.ContainsKey((SuperWeaponType)request.Key),
                    UnitRequestKind.SecondStation => request.Key == 0,
                    UnitRequestKind.SecondStationLevel =>
                        request.Key >= 1 && levels.GetSecondStationLevelFactionData(request.Key) != null,
                    _ => false
                };
                if (!valid) throw new InvalidDataException($"Saved production request ({request.Kind}, {request.Key}) is not valid.");
            }
        }

        private static void ValidateCombatAndVictory(BattleSave save,
            IReadOnlyDictionary<PlayerId, BattlePlayer> players, HashSet<long> entityIds)
        {
            foreach (int baseOwner in save.ObservedBases)
                if (!players.ContainsKey(new PlayerId(baseOwner)))
                    throw new InvalidDataException($"Observed base owner {baseOwner} is not in the battle.");
            if (save.SuperWeaponSalvos != null)
                foreach (SuperWeaponSalvoSave salvo in save.SuperWeaponSalvos)
                    if (!Enum.IsDefined(typeof(SuperWeaponType), salvo.Type) || !entityIds.Contains(salvo.TargetId))
                        throw new InvalidDataException($"Superweapon salvo target {salvo.TargetId} is missing from restored units.");
            if (save.SuperWeaponStuns != null)
                foreach (SuperWeaponStunSave stun in save.SuperWeaponStuns)
                    if (!entityIds.Contains(stun.TargetId))
                        throw new InvalidDataException($"Superweapon stun target {stun.TargetId} is missing from restored units.");
        }

        /// <summary>Adjustments found while validating, committed only after every check passes.</summary>
        private sealed class SaveChanges
        {
            public readonly List<(UnitSave Unit, UnitHealthSave Health)> Health = new();
            public readonly List<(UnitSave Unit, AbilitySlotSave[] Slots)> Abilities = new();
            public readonly List<(UnitSave Unit, HangarSave Hangar)> Hangars = new();
            public readonly List<string> Notes = new();

            public SaveChanges(bool migratesHangarStock) => MigratesHangarStock = migratesHangarStock;

            /// <summary>Older saves use the per-ship stock tables of <see cref="HangarStockMigration"/>.</summary>
            public bool MigratesHangarStock { get; }

            public void Note(string note)
            {
                if (!Notes.Contains(note)) Notes.Add(note);
            }
        }
    }
}
