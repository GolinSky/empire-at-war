using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Economy
{
    /// <summary>For battles without capture sites: nobody ever holds a dock.</summary>
    public sealed class NoDockAccess : IDockAccess
    {
        public bool OwnsDock(PlayerId player) => false;
    }
}
