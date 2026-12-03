using System.Collections.Generic;

namespace EmpireAtWar.Battle.Entities
{
    /// <summary>Selection's read-only view of the battle marker layer.</summary>
    public interface ISelectableMarkers
    {
        IReadOnlyList<ISelectableMarker> Markers { get; }
    }
}
