using System;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Entities.SpaceStations
{
    public interface IStationLevelFacade : IEntityFacade
    {
        event Action<int> LevelUpgraded;
        int CurrentLevel { get; }
    }
}
