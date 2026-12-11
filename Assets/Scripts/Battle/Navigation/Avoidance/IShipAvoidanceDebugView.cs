using System.Collections.Generic;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>Debug cheat: draws every registered ship's avoidance and navigation circles each frame.</summary>
    public interface IShipAvoidanceDebugView
    {
        void Draw(IReadOnlyList<ShipAvoidanceDebugShip> ships);
        void Hide();
    }
}
