using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Entities.Squadrons.EntityFacades
{
    public interface ISquadronMembersFacade : IEntityFacade
    {
        IReadOnlyList<IHardPointModel> Members { get; }

        /// <summary>Destroys every fighter at once.</summary>
        void Kill();
    }
}
