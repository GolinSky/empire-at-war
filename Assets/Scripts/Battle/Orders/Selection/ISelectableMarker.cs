using UnityEngine;

namespace EmpireAtWar.Battle.Orders
{
    /// <summary>
    /// What selection reads from a battle marker: identity and the displayed screen rectangle. Owned by Selection,
    /// its consumer; the battle markers implement it.
    /// </summary>
    public interface ISelectableMarker
    {
        long EntityId { get; }
        bool IsSquadron { get; }
        bool IsShown { get; }
        Rect ScreenRect { get; }
        int DrawOrder { get; }
    }
}
