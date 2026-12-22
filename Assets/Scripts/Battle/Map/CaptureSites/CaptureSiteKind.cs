namespace EmpireAtWar.Battle.Map
{
    public enum CaptureSiteKind
    {
        Mining = 0,
        // 1 is retired.
        Satellite = 2,
        /// <summary>The Merchant Space Dock: builds nothing, cannot be destroyed, changes owner any number of times.</summary>
        Dock = 3
    }
}
