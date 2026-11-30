namespace EmpireAtWar.Entities.EnemyFaction.Models
{
    /// <summary>
    /// G3 (2026-11-30): the AI scuttles its own ship only when all hold: its population is needed (station under pressure
    /// or finished units wait to land), its engines are destroyed, it is alone and far from any fight or own asset. A
    /// hero or unique ship is never scuttled.
    /// </summary>
    public static class EnemyScuttleRule
    {
        public static bool ShouldScuttle(bool populationNeeded, bool isUnique, bool enginesDestroyed, bool alone,
            bool nearFightOrAsset) =>
            populationNeeded && !isUnique && enginesDestroyed && alone && !nearFightOrAsset;
    }
}
