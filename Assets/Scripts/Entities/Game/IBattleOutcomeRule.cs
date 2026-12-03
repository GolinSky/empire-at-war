using System.Collections.Generic;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Entities.Game
{
    public interface IBattleOutcomeRule
    {
        BattleOutcome Evaluate(BattleVictoryCondition victoryCondition,
            IReadOnlyList<PlayerBattleState> players, TeamId localTeam);
    }
}
