using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Entities.Squadrons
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
