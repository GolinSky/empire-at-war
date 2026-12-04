using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    public interface ISquadronMembersFacade : IEntityFacade
    {
        IReadOnlyList<IHardPointTarget> Members { get; }

        /// <summary>Destroys every fighter at once.</summary>
        void Kill();
    }
}
