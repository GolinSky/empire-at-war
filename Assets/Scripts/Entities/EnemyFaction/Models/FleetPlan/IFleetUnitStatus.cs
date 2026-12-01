using EmpireAtWar.Entities.Units;

namespace EmpireAtWar.Entities.EnemyFaction.Models.FleetPlan
{
    /// <summary>What production knows about one unit type right now; the fleet plan reads it to fill its jobs.</summary>
    public interface IFleetUnitStatus
    {
        /// <summary>In the faction roster and unlocked at the current level.</summary>
        bool IsUnlocked(UnitTypeId unit);

        /// <summary>Unlocked and may be queued now (type limits, landing, opening corvette rules).</summary>
        bool CanOrder(UnitTypeId unit);

        float GetPrice(UnitTypeId unit);

        int GetCapacity(UnitTypeId unit);

        /// <summary>Units of this type alive or bought.</summary>
        int GetOwned(UnitTypeId unit);

        /// <summary>Hangar wings of owned ships that count toward a wing job (D4).</summary>
        int GetHangarWings(FleetJob job);
    }
}
