using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>What production knows about one unit type right now; the fleet plan reads it to fill its jobs.</summary>
    public interface IFleetUnitStatus
    {
        /// <summary>In the faction roster and unlocked: the station level, and the dock for a dock ship.</summary>
        bool IsUnlocked(UnitTypeId unit);

        /// <summary>In the faction roster and at its station level, but sold only at the dock, which the AI does not own.</summary>
        bool IsLockedByDock(UnitTypeId unit);

        /// <summary>
        /// May be bought at all: unlocked, within its type limit and able to land. A full queue or a build that waits
        /// to deploy does not change it, so a job stays in the wave count while its units are busy.
        /// </summary>
        bool IsOffered(UnitTypeId unit);

        /// <summary><see cref="IsOffered"/> and may be queued now (queue limit, no build of the type waiting).</summary>
        bool CanOrder(UnitTypeId unit);

        float GetPrice(UnitTypeId unit);

        /// <summary>Combat value (durability × damage) of one unit, for value per credit within a job.</summary>
        float GetCombatValue(UnitTypeId unit);

        int GetCapacity(UnitTypeId unit);

        /// <summary>Units of this type alive or bought.</summary>
        int GetOwned(UnitTypeId unit);

        /// <summary>Hangar wings of owned ships that count toward a wing job (D4).</summary>
        int GetHangarWings(FleetJob job);

        /// <summary>A hero unit in its faction data: a hero ship in a job is bought before the job's other entries.</summary>
        bool IsHero(UnitTypeId unit);
    }
}
