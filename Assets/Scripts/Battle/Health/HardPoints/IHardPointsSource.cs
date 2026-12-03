using System.Collections.Generic;

namespace EmpireAtWar.Battle.Health
{
    /// <summary>Every hardpoint of one unit, indexed by hardpoint id, plus the unit's shared shield capacity.</summary>
    public interface IHardPointsSource
    {
        IReadOnlyList<IHardPointStatus> HardPoints { get; }
    }
}
