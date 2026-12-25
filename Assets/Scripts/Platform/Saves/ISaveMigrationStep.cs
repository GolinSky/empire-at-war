using System.Collections.Generic;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Platform.Saves
{
    /// <summary>
    /// One step that fits a save from an older version of a game to its current units. A game registers its steps in
    /// its project scope; <see cref="SaveMigrationSteps"/> runs them. A step implements only what it changes and never
    /// writes to the save it reads.
    /// </summary>
    public interface ISaveMigrationStep
    {
        /// <summary>Steps run in ascending order; every step of a game has its own number.</summary>
        int Order { get; }

        /// <returns>The slots the unit has now, or <paramref name="slots"/> itself when nothing changed.</returns>
        AbilitySlotSave[] MigrateAbilities(UnitTypeId unit, AbilitySlotSave[] slots) => slots;

        /// <summary>
        /// Asked only for saves older than the current save version. The first step that returns true decides; without
        /// one the hangar is fitted bay by bay.
        /// </summary>
        bool TryMigrateHangar(UnitSave unit, IReadOnlyList<HangarBay> bays, int version, out HangarSave migrated)
        {
            migrated = null;
            return false;
        }

        /// <summary>
        /// The faction whose roster still sells a ship that <paramref name="player"/>'s faction sold when the battle was
        /// saved.
        /// </summary>
        bool TryGetShipSeller(FactionType player, ShipType ship, out FactionType seller)
        {
            seller = default;
            return false;
        }
    }
}
