using System;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Entities.SpaceStation
{
    public interface IStationLevelFacade : IEntityFacade
    {
        event Action<int> LevelUpgraded;
        int CurrentLevel { get; }
    }
}
