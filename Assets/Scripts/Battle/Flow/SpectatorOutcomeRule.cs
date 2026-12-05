using System.Collections.Generic;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Flow
{
    /// <summary>
    /// Spectated skirmish: the spectator is on no team, so nothing is won or lost for it. The elimination rule still
    /// tracks the AI teams (fog lift, saves); the battle keeps running after one team is left and the spectator leaves
    /// through the pause menu.
    /// </summary>
    public sealed class SpectatorOutcomeRule : IBattleOutcomeRule
    {
        private readonly EliminationOutcomeRule _elimination;

        public SpectatorOutcomeRule(EliminationOutcomeRule elimination)
        {
            _elimination = elimination;
        }

        public BattleOutcome Evaluate(BattleVictoryCondition victoryCondition,
            IReadOnlyList<PlayerBattleState> players, TeamId localTeam)
        {
            _elimination.EvaluateTeams(victoryCondition, players);
            return BattleOutcome.None;
        }
    }
}
