using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>A Merchant Space Dock the test hands to a player and takes away again.</summary>
    internal sealed class TestDockAccess : IDockAccess
    {
        public PlayerId Owner { get; set; } = PlayerId.None;

        public bool OwnsDock(PlayerId player) => player == Owner;
    }
}
