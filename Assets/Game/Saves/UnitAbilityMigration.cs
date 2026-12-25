using System;
using System.IO;
using System.Linq;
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

        public AbilitySlotSave[] MigrateAbilities(UnitTypeId unit, AbilitySlotSave[] slots)
        {
            slots = ReplaceRetiredVariants(slots);
            slots = unit.IsShip
                ? MigrateShip(unit.ShipType, slots)
                : MigrateSquadron(unit.SquadronType, slots);
            if (slots != null && slots.Count(slot => slot.Id == KnownAbilities.BOOST_SHIELD_POWER) > 1)
            {
                throw new InvalidDataException("A saved unit has multiple shield power slots after legacy migration.");
            }

            return slots;
        }

        // Ships once had their own copies of the three power abilities; one shared entry replaced each group.
        private static AbilitySlotSave[] ReplaceRetiredVariants(AbilitySlotSave[] slots) =>
            slots == null || slots.All(slot => GetCurrentId(slot.Id) == slot.Id)
                ? slots
                : slots.Select(slot => slot.WithId(GetCurrentId(slot.Id))).ToArray();

        private static ShipAbilityId GetCurrentId(ShipAbilityId saved) => (int)saved switch
        {
            13 or 15 or 17 or 26 or 34 or 45 or 53 => KnownAbilities.BOOST_SHIELD_POWER,
            14 or 21 or 37 => KnownAbilities.BOOST_ENGINE_POWER,
            12 or 20 or 23 or 31 or 32 or 38 or 40 => KnownAbilities.BOOST_WEAPON_POWER,
            _ => saved
        };

        private static AbilitySlotSave[] MigrateSquadron(SquadronType squadronType, AbilitySlotSave[] slots) =>
            squadronType == KnownSquadrons.TIE_AVENGER && slots is { Length: 1 } &&
            slots[0] is { Id: KnownAbilities.BOOST_WEAPON_POWER }
                ? Array.Empty<AbilitySlotSave>()
                : slots;

        private static AbilitySlotSave[] MigrateShip(ShipType shipType, AbilitySlotSave[] slots)
        {
            if (slots == null || slots.Length == 0)
            {
                if (shipType is KnownShips.SECUTOR or KnownShips.KELDABE)
                    return new[]
                    {
                        AbilitySlotSave.Ready(KnownAbilities.BOOST_SHIELD_POWER),
                        AbilitySlotSave.Ready(KnownAbilities.BOOST_WEAPON_POWER)
                    };
                if (shipType == KnownShips.AGGRESSOR)
                    return new[] { AbilitySlotSave.Ready(KnownAbilities.FULL_SALVO) };
                return slots;
            }
            return shipType switch
            {
                KnownShips.QUASAR_FIRE when slots.Length == 2 && slots[0] is { Id: KnownAbilities.BOOST_WEAPON_POWER } &&
                    slots[1] is { Id: KnownAbilities.TRACTOR_BEAM } => new[] { slots[0] },
                KnownShips.HOME_ONE when slots.Length == 2 && slots[0] is { Id: LEGACY_HOME_ONE_CONCENTRATE_FIRE } &&
                    slots[1] is { Id: KnownAbilities.BOOST_SHIELD_POWER }
                    => new[] { slots[0].WithId(KnownAbilities.CONCENTRATE_FIRE), slots[1] },
                KnownShips.BOTHAN_ASSAULT_CRUISER when slots[0] is { Id: LEGACY_BOTHAN_COORDINATED_ASSAULT } &&
                    (slots.Length == 1 || (slots.Length == 2 && slots[1] is { Id: KnownAbilities.TRACTOR_BEAM }))
                    => new[] { slots[0].WithId(KnownAbilities.FULL_SALVO) },
                KnownShips.MC30C when slots.Length == 1 && slots[0] is { Id: LEGACY_MC30C_TORPEDO_SALVO }
                    => new[] { slots[0].WithId(KnownAbilities.FULL_SALVO) },
                KnownShips.VICTORY or KnownShips.LUPUS or KnownShips.RECALCITRANT
                    when slots.Length == 1 &&
                    slots[0] is { Id: KnownAbilities.BOOST_WEAPON_POWER }
                    => new[] { slots[0].WithId(KnownAbilities.FULL_SALVO) },
                KnownShips.PELESET when slots.Length == 2 && slots[0] is { Id: KnownAbilities.BOOST_SHIELD_POWER } &&
                    slots[1] is { Id: KnownAbilities.BOOST_WEAPON_POWER }
                    => new[] { slots[0], slots[1].WithId(KnownAbilities.FULL_SALVO) },
                KnownShips.XYSTON when slots.Length == 2 && slots[0] is { Id: KnownAbilities.XYSTON_SUPERLASER } &&
                    slots[1] is { Id: KnownAbilities.TRACTOR_BEAM }
                    => new[] { slots[0], AbilitySlotSave.Ready(KnownAbilities.FULL_SALVO) },
                KnownShips.XYSTON when slots.Length == 3 && slots[0] is { Id: KnownAbilities.XYSTON_SUPERLASER } &&
                    slots[1] is { Id: KnownAbilities.TRACTOR_BEAM } && slots[2] is { Id: KnownAbilities.FULL_SALVO }
                    => new[] { slots[0], slots[2] },
                KnownShips.EXECUTOR when slots.Length == 2 && slots[0] is { Id: KnownAbilities.EXECUTOR_LASER_BEAM } &&
                    slots[1] is { Id: KnownAbilities.TRACTOR_BEAM }
                    => new[] { slots[1], AbilitySlotSave.Ready(KnownAbilities.BOOST_WEAPON_POWER) },
                KnownShips.EXECUTOR when slots.Length == 3 && slots[0] is { Id: KnownAbilities.EXECUTOR_LASER_BEAM } &&
                    slots[1] is { Id: KnownAbilities.TRACTOR_BEAM } && slots[2] is { Id: KnownAbilities.BOOST_WEAPON_POWER }
                    => new[] { slots[1], slots[2] },
                KnownShips.ARQUITENS_IMPERIAL_CRUISER when slots.Length == 1 && slots[0] is { Id: KnownAbilities.FULL_SALVO }
                    => new[] { slots[0].WithId(KnownAbilities.BOOST_WEAPON_POWER) },
                KnownShips.IMPERIAL_VENATOR when slots.Length == 1 && slots[0] is { Id: KnownAbilities.IMPERIAL_VENATOR_INTENSIFY_FIREPOWER }
                    => new[] { slots[0].WithId(KnownAbilities.POWER_TO_MAIN_BATTERIES) },
                KnownShips.NEBULON_B when slots.Length == 1 && slots[0] is { Id: KnownAbilities.BOOST_SHIELD_POWER }
                    => new[] { slots[0], AbilitySlotSave.Ready(KnownAbilities.BOOST_WEAPON_POWER) },
                KnownShips.ALLEGIANCE when slots.Length == 2 && slots[0] is { Id: KnownAbilities.POWER_TO_MAIN_BATTERIES } &&
                    slots[1] is { Id: KnownAbilities.TRACTOR_BEAM }
                    => new[] { slots[0].WithId(KnownAbilities.BOOST_SHIELD_POWER), slots[1] },
                KnownShips.INTERDICTOR_STAR_DESTROYER when slots.Length == 1 && slots[0] is { Id: KnownAbilities.BOOST_WEAPON_POWER }
                    => new[] { slots[0].WithId(KnownAbilities.DAUNTLESS_SENSOR_JAMMING), AbilitySlotSave.Ready(KnownAbilities.INTERDICT) },
                KnownShips.INTERDICTOR_STAR_DESTROYER when slots.Length == 2 && slots[0] is { Id: KnownAbilities.BOOST_WEAPON_POWER } &&
                    slots[1] is { Id: KnownAbilities.DAUNTLESS_SENSOR_JAMMING }
                    => new[] { slots[1], AbilitySlotSave.Ready(KnownAbilities.INTERDICT) },
                KnownShips.HEAVY_DREADNOUGHT when slots.Length == 1 && slots[0] is { Id: KnownAbilities.ASSAULT }
                    => new[] { slots[0], AbilitySlotSave.Ready(KnownAbilities.DAUNTLESS_SENSOR_JAMMING) },
                KnownShips.MUNIFICENT when slots.Length == 1 && slots[0] is { Id: KnownAbilities.BOOST_WEAPON_POWER }
                    => new[] { slots[0], AbilitySlotSave.Ready(KnownAbilities.DAUNTLESS_SENSOR_JAMMING) },
                KnownShips.PRAETOR when slots.Length == 1 && slots[0] is { Id: KnownAbilities.FULL_SALVO }
                    => new[] { slots[0].WithId(KnownAbilities.BOOST_WEAPON_POWER), AbilitySlotSave.Ready(KnownAbilities.BOOST_SHIELD_POWER) },
                KnownShips.PRAETOR when (slots.Length == 2 ||
                    (slots.Length == 3 && slots[2] is { Id: KnownAbilities.BOOST_WEAPON_POWER })) &&
                    slots[0] is { Id: KnownAbilities.FULL_SALVO } && slots[1] is { Id: KnownAbilities.BOOST_SHIELD_POWER }
                    => new[] { slots[0].WithId(KnownAbilities.BOOST_WEAPON_POWER), slots[1] },
                KnownShips.MC80_JUSTICE or KnownShips.ASSAULT_FRIGATE_MK_II when slots.Length == 1 &&
                    slots[0] is { Id: KnownAbilities.BOOST_SHIELD_POWER }
                    => new[] { slots[0].WithId(KnownAbilities.BOOST_WEAPON_POWER) },
                KnownShips.MON_CAL_CRUISER or KnownShips.MC80B_REMONDA when slots.Length == 1 &&
                    slots[0] is { Id: KnownAbilities.BOOST_SHIELD_POWER }
                    => new[] { slots[0], AbilitySlotSave.Ready(KnownAbilities.BOOST_WEAPON_POWER) },
                KnownShips.VENATOR or KnownShips.VENATOR_II when slots.Length == 2 && slots[0] is { Id: KnownAbilities.BOOST_SHIELD_POWER } &&
                    slots[1] is { Id: KnownAbilities.BOOST_WEAPON_POWER }
                    => new[] { slots[0], slots[1].WithId(KnownAbilities.POWER_TO_MAIN_BATTERIES) },
                _ => slots
            };
        }
    }
}
