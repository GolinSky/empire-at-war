using System;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Game.Content;
using EmpireAtWar.Platform.Saves;

namespace EmpireAtWar.Game.Saves
{
    /// <summary>Ability slots of ships and squadrons whose abilities changed since the save.</summary>
    public sealed class UnitAbilityMigration : ISaveMigrationStep
    {
        private const ShipAbilityId LEGACY_HOME_ONE_CONCENTRATE_FIRE = (ShipAbilityId)16;
        private const ShipAbilityId LEGACY_MC30C_TORPEDO_SALVO = (ShipAbilityId)36;
        private const ShipAbilityId LEGACY_BOTHAN_COORDINATED_ASSAULT = (ShipAbilityId)42;

        public int Order => 0;

        public AbilitySlotSave[] MigrateAbilities(UnitTypeId unit, AbilitySlotSave[] slots) => unit.IsShip
            ? MigrateShip(unit.ShipType, slots)
            : MigrateSquadron(unit.SquadronType, slots);

        private static AbilitySlotSave[] MigrateSquadron(SquadronType squadronType, AbilitySlotSave[] slots) =>
            squadronType == KnownSquadrons.TIE_AVENGER && slots is { Length: 1 } &&
            slots[0] is { Id: ShipAbilityId.BoostWeaponPower }
                ? Array.Empty<AbilitySlotSave>()
                : slots;

        private static AbilitySlotSave[] MigrateShip(ShipType shipType, AbilitySlotSave[] slots)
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
    }
}
