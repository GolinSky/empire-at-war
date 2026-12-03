using UnityEngine;

namespace EmpireAtWar.Battle.Entities
{
    /// <summary>What selection reads from a battle marker: identity and the displayed screen rectangle.</summary>
    public interface ISelectableMarker
    {
        long EntityId { get; }
        bool IsSquadron { get; }
        bool IsShown { get; }
        Rect ScreenRect { get; }
        int DrawOrder { get; }
    }
}
