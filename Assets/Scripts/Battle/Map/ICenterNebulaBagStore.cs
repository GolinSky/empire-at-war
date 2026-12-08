namespace EmpireAtWar.Battle.Map
{
    /// <summary>Keeps the player's <see cref="CenterNebulaBag"/> between battles and sessions.</summary>
    public interface ICenterNebulaBagStore
    {
        /// <summary>Loads once, then returns the same instance. A fresh bag when nothing is saved or the file is unreadable.</summary>
        CenterNebulaBag Load();

        /// <summary>Throws <see cref="System.IO.IOException"/> or <see cref="System.UnauthorizedAccessException"/> when the file cannot be written.</summary>
        void Save(CenterNebulaBag bag);
    }
}
