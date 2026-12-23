using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Economy
{
    /// <summary>Who may buy at a Merchant Space Dock.</summary>
    public interface IDockAccess
    {
        /// <summary>True while this player itself holds a dock; an ally's dock does not count.</summary>
        bool OwnsDock(PlayerId player);
    }
}
