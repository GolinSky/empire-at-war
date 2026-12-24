namespace EmpireAtWar.Platform.Diagnostics
{
    /// <summary>A wait the player sees; one row of <c>transitions.csv</c>. The names are the CSV values.</summary>
    public enum LoadingTransition
    {
        LaunchToMenu,
        SkirmishScreenOpen,
        MenuToBattle,
        BattleReveal,
        BattleToMenu
    }
}
