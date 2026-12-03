using System.Collections.Generic;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Flow
{
    public interface IBattleOutcomeRule
    {
        BattleOutcome Evaluate(BattleVictoryCondition victoryCondition,
            IReadOnlyList<PlayerBattleState> players, TeamId localTeam);
    }
}
