using System.Collections.Generic;

namespace EmpireAtWar.Battle.Orders
{
    /// <summary>Selection's read-only view of the battle marker layer. Owned by Selection; the marker layer implements it.</summary>
    public interface ISelectableMarkers
    {
        IReadOnlyList<ISelectableMarker> Markers { get; }
    }
}
