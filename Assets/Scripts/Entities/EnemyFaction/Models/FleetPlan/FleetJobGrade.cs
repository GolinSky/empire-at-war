namespace EmpireAtWar.Entities.EnemyFaction.Models.FleetPlan
{
    /// <summary>How good a unit is at its job; the plan steps down from Quality by level, money and capacity.</summary>
    public enum FleetJobGrade
    {
        Quality = 0,
        Standard = 1,
        Cheap = 2,
        /// <summary>
        /// A unit whose own job is another one. Used only by a Poor fleet or when the job has no unlocked other entry;
        /// then it counts for its own job and this one.
        /// </summary>
        LastResort = 3
    }
}
