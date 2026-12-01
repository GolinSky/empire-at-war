namespace EmpireAtWar.Entities.EnemyFaction.Models.FleetPlan
{
    public static class FleetJobExtensions
    {
        /// <summary>The job is filled by squadrons, not ships.</summary>
        public static bool IsWing(this FleetJob job) => job is FleetJob.BomberStrike or FleetJob.FighterCover;
    }
}
