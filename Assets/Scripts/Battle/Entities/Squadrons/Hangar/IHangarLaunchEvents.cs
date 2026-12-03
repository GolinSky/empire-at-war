using System;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    public interface IHangarLaunchEvents
    {
        event Action<ISquadronFacade> SquadronLaunched;
    }
}
