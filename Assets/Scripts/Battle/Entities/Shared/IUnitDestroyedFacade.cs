using System;

namespace EmpireAtWar.Battle.Entities
{
    /// <summary>
    /// A ship, mining facility, defense platform or space station died. Raised once, inside the unit's own death
    /// handling (before its explosion and wreck; a station after its release). Never raised on battle teardown,
    /// simulation reset or takeover rebuild, which release the unit without a death.
    /// </summary>
    public interface IUnitDestroyedFacade : IEntityFacade
    {
        event Action Destroyed;
    }
}
