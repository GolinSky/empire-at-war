using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Entities.EnemyFaction.Models.FleetPlan
{
    /// <summary>The next unit the fleet plan wants, and why.</summary>
    public readonly struct FleetPlanPick
    {
        public FleetJob Job { get; }
        public FleetJobGrade Grade { get; }
        public UnitTypeId Unit { get; }
        /// <summary>False: nothing in a short job fits the free capacity; this unit is saved for until slots free up.</summary>
        public bool FitsCapacity { get; }

        public FleetPlanPick(FleetJob job, FleetJobGrade grade, UnitTypeId unit, bool fitsCapacity)
        {
            Job = job;
            Grade = grade;
            Unit = unit;
            FitsCapacity = fitsCapacity;
        }
    }
}
