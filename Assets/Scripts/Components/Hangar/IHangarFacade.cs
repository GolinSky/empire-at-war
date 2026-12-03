using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Entities.Squadrons;

namespace EmpireAtWar.Components.Hangar
{
    public interface IHangarFacade : IEntityFacade
    {
        /// <summary>Launches a squadron outside the bay reserve, e.g. one bought at the space station.</summary>
        ISquadronFacade Launch(SquadronType squadronType);

        bool CanRequestReplacement { get; }
        bool TryLaunchReplacement();
        bool CanLaunchImmediately { get; }
        bool TryLaunchImmediately();
    }
}
