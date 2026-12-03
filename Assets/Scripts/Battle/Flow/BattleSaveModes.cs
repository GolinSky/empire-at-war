namespace EmpireAtWar.Battle.Flow
{
    /// <summary>Game modes whose battles can be saved and loaded.</summary>
    public static class BattleSaveModes
    {
        public static bool Supports(GameMode mode) => mode is GameMode.Skirmish or GameMode.Survival;
    }
}
