using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>One unit's grade in one job of a faction's job list.</summary>
    public readonly struct FleetJobEntry
    {
        public FleetJob Job { get; }
        public FleetJobGrade Grade { get; }
        public UnitTypeId Unit { get; }

        public FleetJobEntry(FleetJob job, FleetJobGrade grade, UnitTypeId unit)
        {
            Job = job;
            Grade = grade;
            Unit = unit;
        }
    }
}
