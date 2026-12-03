using System.Collections.Generic;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Flow
{
    public interface IGameModelObserver : IModelObserver
    {
        GameMode GameMode { get; }
        PlanetType PlanetType { get; }
        MapSize MapSize { get; }
        IReadOnlyList<PlayerSlot> Players { get; }
        BattleVictoryCondition VictoryCondition { get; }
        float StartingMoney { get; }
    }
}
