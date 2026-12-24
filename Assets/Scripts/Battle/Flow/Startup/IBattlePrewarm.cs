namespace EmpireAtWar.Battle.Flow
{
    /// <summary>
    /// Loads the assets of the battle the player is setting up while the setup screen is still open, so the loading
    /// screen finds them loaded. A setup screen requests on every settled choice and cancels when the player closes it.
    /// </summary>
    public interface IBattlePrewarm
    {
        /// <summary>A request for other assets replaces the previous one; the same assets again change nothing.</summary>
        void Request(BattleDefinition battle);

        /// <summary>Releases what was requested. Ignored once the battle is starting.</summary>
        void Cancel();
    }
}
