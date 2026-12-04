namespace EmpireAtWar.Battle.EnemyAi
{
    public enum EnemyStrategicState
    {
        RebuildFleet = 0,
        CaptureZone = 1,
        HuntFleet = 2,
        AssaultBase = 3,
        DefendBase = 4,
        Hold = 5,
        RetreatValue = 6,
        /// <summary>Attacks hostiles near the fleet.</summary>
        EngageLocal = 7,
        /// <summary>Attacks a known, undefended hostile structure when nothing better is available.</summary>
        RaidStructures = 8,
        GuardSite = 9,
        Consolidate = 10
    }
}
