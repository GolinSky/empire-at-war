using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Platform.Saves
{
    /// <summary>Runs the game's save migration steps by <see cref="ISaveMigrationStep.Order"/>, not by registration.</summary>
    public sealed class SaveMigrationSteps
    {
        private readonly ISaveMigrationStep[] _steps;

        public SaveMigrationSteps(IReadOnlyList<ISaveMigrationStep> steps)
        {
            _steps = steps.OrderBy(step => step.Order).ToArray();
        }

        public AbilitySlotSave[] MigrateAbilities(UnitTypeId unit, AbilitySlotSave[] slots)
        {
            foreach (ISaveMigrationStep step in _steps)
            {
                slots = step.MigrateAbilities(unit, slots);
            }

            return slots;
        }

        public bool TryMigrateHangar(UnitSave unit, IReadOnlyList<HangarBay> bays, int version, out HangarSave migrated)
        {
            foreach (ISaveMigrationStep step in _steps)
            {
                if (step.TryMigrateHangar(unit, bays, version, out migrated)) return true;
            }

            migrated = null;
            return false;
        }

        public bool TryGetShipSeller(FactionType player, ShipType ship, out FactionType seller)
        {
            foreach (ISaveMigrationStep step in _steps)
            {
                if (step.TryGetShipSeller(player, ship, out seller)) return true;
            }

            seller = default;
            return false;
        }
    }
}
