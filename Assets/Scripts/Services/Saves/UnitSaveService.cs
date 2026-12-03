using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Components.Hangar;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;
using EmpireAtWar.Entities.BaseEntity.Orders;
using EmpireAtWar.Entities.CaptureSites;
using EmpireAtWar.Entities.Ship.Abilities;
using EmpireAtWar.Services.Battle;
using EmpireAtWar.Services.ShipAbilities;

namespace EmpireAtWar.Services.Saves
{
    /// <summary>
    /// Saves every living ship, squadron and structure and puts them back: everything is spawned first,
    /// then health, abilities and hangars are restored, and orders are issued last so targets and carriers exist.
    /// </summary>
    public sealed class UnitSaveService
    {
        private readonly IEntityLocator _units;
        private readonly PlayerFactoryLookup _spawner;
        private readonly ShipAbilityService _abilities;

        public UnitSaveService(IEntityLocator units, PlayerFactoryLookup spawner, ShipAbilityService abilities)
        {
            _units = units;
            _spawner = spawner;
            _abilities = abilities;
        }

        public UnitSave[] CaptureUnits()
        {
            List<UnitSave> saves = new List<UnitSave>();
            foreach (IEntity entity in _units.Entities)
            {
                // Dying squadrons stay registered through their death presentation.
                if (entity.HealthModel.IsDestroyed || !entity.TryGetFacade(out IUnitSaveFacade unit)) continue;
                UnitSave save = unit.Capture();
                if (entity.TryGetFacade(out IShipAutoPowerFacade autoPower)) save.WithAutoPower(autoPower.Enabled);
                if (entity.TryGetFacade(out IAbilityCasterFacade abilities))
                    save.WithAbilities(abilities.Slots.Select(AbilitySlotSave.From).ToArray());
                if (entity.TryGetFacade(out IHangarSaveFacade hangar)) save.WithHangar(hangar.Capture());
                saves.Add(save);
            }

            return saves.ToArray();
        }

        public StructureSave[] CaptureStructures()
        {
            List<StructureSave> saves = new List<StructureSave>();
            foreach (IEntity entity in _units.Entities)
            {
                if (entity.HealthModel.IsDestroyed || !entity.TryGetFacade(out IStructureSaveFacade structure)) continue;
                StructureSave save = structure.Capture();
                if (entity.TryGetFacade(out IConstructionFacade construction))
                    save.WithConstruction(construction.Progress, construction.BuildTime);
                if (entity.TryGetFacade(out IHangarSaveFacade hangar)) save.WithHangar(hangar.Capture());
                saves.Add(save);
            }

            return saves.ToArray();
        }

        public BattleRestoreContext Restore(BattleSave save)
        {
            BattleRestoreContext context = new BattleRestoreContext(save);
            foreach (StructureSave structure in save.Structures) Spawn(structure, context);
            foreach (UnitSave unit in save.Units)
            {
                if (unit.UnitType.IsShip)
                    context.Ships.Add(unit.Id, _spawner.SpawnRestoredShip(unit.Owner, unit.UnitType.ShipType,
                        unit.Position, unit.Rotation, unit.Id));
                else
                    context.Squadrons.Add(unit.Id, _spawner.SpawnRestoredSquadron(unit.Owner, unit.UnitType.SquadronType,
                        unit.Position, unit.Rotation, unit.Id));
            }

            foreach (StructureSave structure in save.Structures)
            {
                IEntity entity = _units.GetEntity(structure.Id);
                if (entity.TryGetFacade(out IConstructionFacade construction))
                    construction.Restore(structure.ConstructionProgress, structure.ConstructionBuildTime);
                entity.GetFacade<IStructureSaveFacade>().RestoreHealth(structure.Health);
                RestoreHangar(entity, structure.Hangar, context);
            }

            foreach (UnitSave unit in save.Units)
            {
                IEntity entity = _units.GetEntity(unit.Id);
                entity.GetFacade<IUnitSaveFacade>().RestoreHealth(unit.Health);
                if (entity.TryGetFacade(out IShipAutoPowerFacade autoPower)) autoPower.SetEnabled(unit.AutoPowerEnabled);
                RestoreAbilities(entity, unit.Abilities);
                RestoreHangar(entity, unit.Hangar, context);
            }

            foreach (CaptureSiteSave site in save.CaptureSites)
                if (site.State == CaptureSiteState.Operational || site.State == CaptureSiteState.Constructing)
                    context.SiteFacilities.Add(site.FacilityId);
            var attackMoveGroups = new Dictionary<string, AttackMoveEngagement>();
            foreach (UnitSave unit in save.Units) unit.Order.Apply(_units.GetEntity(unit.Id), _units, attackMoveGroups);
            return context;
        }

        private void Spawn(StructureSave structure, BattleRestoreContext context)
        {
            switch (structure.Kind)
            {
                case StructureKind.SpaceStation:
                    _spawner.SpawnRestoredStation(structure.Owner, structure.StationFaction, structure.Position, structure.Id);
                    break;
                case StructureKind.SecondStation:
                    context.SecondStations.Add(structure.Id, _spawner.SpawnRestoredSecondStation(structure.Owner,
                        structure.StationFaction, structure.Position, structure.Id));
                    break;
                case StructureKind.MiningFacility:
                    context.MiningFacilities.Add(structure.Id, _spawner.SpawnRestoredMiningFacility(structure.Owner,
                        structure.MiningFacilityType, structure.Position, structure.Id, structure.ConstructionBuildTime));
                    break;
                case StructureKind.DefendPlatform:
                    context.DefendPlatforms.Add(structure.Id, _spawner.SpawnRestoredDefendPlatform(structure.Owner,
                        structure.DefendPlatformType, structure.Position, structure.Rotation, structure.Id,
                        structure.ConstructionBuildTime));
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(structure), structure.Kind, "Unknown structure kind.");
            }
        }

        private static void RestoreHangar(IEntity entity, HangarSave hangar, BattleRestoreContext context)
        {
            if (!entity.TryGetFacade(out IHangarSaveFacade facade))
            {
                if (hangar != null)
                    throw new InvalidOperationException($"Entity {entity.Id} has no hangar, but hangar data was saved.");
                return;
            }
            if (hangar == null)
                throw new InvalidOperationException($"Entity {entity.Id} has a hangar, but no hangar data was saved.");
            facade.Restore(hangar, context.Squadrons);
        }

        private void RestoreAbilities(IEntity entity, IReadOnlyList<AbilitySlotSave> saves)
        {
            if (!entity.TryGetFacade(out IAbilityCasterFacade facade))
            {
                if (saves.Count != 0)
                    throw new InvalidOperationException($"Unit {entity.Id} has no abilities, but {saves.Count} were saved.");
                return;
            }
            IReadOnlyList<ShipAbilitySlot> slots = facade.Slots;
            if (slots.Count != saves.Count)
                throw new InvalidOperationException($"Saved {saves.Count} ability slots; unit {entity.Id} has {slots.Count}.");
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].Id != saves[i].Id)
                    throw new InvalidOperationException($"Saved ability {saves[i].Id} does not match slot {slots[i].Id}.");
                _abilities.Restore(slots[i], saves[i].State, saves[i].TimeLeft);
            }
        }
    }
}
