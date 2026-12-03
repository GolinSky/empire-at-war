using System;
using System.Collections.Generic;
using EmpireAtWar.Models.Players;
using EmpireAtWar.Mvc;

namespace EmpireAtWar.Entities.Game
{
    /// <summary>
    /// Players drop out one by one; a team loses when all of its players are defeated and the last
    /// team standing wins. <see cref="EvaluateTeams"/> is the viewer-independent (authority) decision;
    /// <see cref="OutcomeFor"/> reports it from one team's point of view.
    /// </summary>
    public sealed class EliminationOutcomeRule : Model, IBattleOutcomeRule
    {
        private readonly HashSet<PlayerId> _observedBases = new HashSet<PlayerId>();
        private readonly HashSet<TeamId> _survivingTeams = new HashSet<TeamId>();
        private readonly HashSet<TeamId> _teamsWithEnemyBasesDown = new HashSet<TeamId>();

        /// <summary>Players whose station has been seen alive; only they can be defeated by losing it.</summary>
        public IReadOnlyCollection<PlayerId> ObservedBases => _observedBases;

        public void RestoreObservedBases(IEnumerable<PlayerId> players) => _observedBases.UnionWith(players);

        /// <summary>Teams still in the battle after the last <see cref="EvaluateTeams"/>.</summary>
        public IReadOnlyCollection<TeamId> SurvivingTeams => _survivingTeams;

        /// <summary>True after the last <see cref="EvaluateTeams"/> when every opposing station seen alive has fallen.</summary>
        public bool AreEnemyBasesDown(TeamId team) => _teamsWithEnemyBasesDown.Contains(team);

        public BattleOutcome Evaluate(
            BattleVictoryCondition victoryCondition,
            IReadOnlyList<PlayerBattleState> players,
            TeamId localTeam)
        {
            EvaluateTeams(victoryCondition, players);
            return OutcomeFor(localTeam);
        }

        /// <summary>Per-viewer result from the surviving teams; a defeated team sees the end before the match is over.</summary>
        public BattleOutcome OutcomeFor(TeamId team)
        {
            if (_survivingTeams.Count == 0)
            {
                return BattleOutcome.Draw;
            }

            if (!_survivingTeams.Contains(team))
            {
                return BattleOutcome.EnemyVictory;
            }

            return _survivingTeams.Count == 1 ? BattleOutcome.PlayerVictory : BattleOutcome.None;
        }

        /// <summary>Authority side: which teams are still in, independent of who is viewing.</summary>
        public IReadOnlyCollection<TeamId> EvaluateTeams(
            BattleVictoryCondition victoryCondition,
            IReadOnlyList<PlayerBattleState> players)
        {
            foreach (PlayerBattleState player in players)
            {
                if (player.UnitCount < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(players), $"{player.Player} has a negative unit count.");
                }

                if (player.IsBaseAlive)
                {
                    _observedBases.Add(player.Player);
                }
            }

            _survivingTeams.Clear();
            foreach (PlayerBattleState player in players)
            {
                if (!IsDefeated(victoryCondition, player))
                {
                    _survivingTeams.Add(player.Team);
                }
            }

            _teamsWithEnemyBasesDown.Clear();
            foreach (PlayerBattleState player in players)
            {
                if (EnemyBasesDown(player.Team, players))
                {
                    _teamsWithEnemyBasesDown.Add(player.Team);
                }
            }

            return _survivingTeams;
        }

        // Opponents whose station was never seen (survival waves) do not count.
        private bool EnemyBasesDown(TeamId team, IReadOnlyList<PlayerBattleState> players)
        {
            bool anyEnemyBase = false;
            foreach (PlayerBattleState player in players)
            {
                if (player.Team == team || !_observedBases.Contains(player.Player))
                {
                    continue;
                }

                if (player.IsBaseAlive)
                {
                    return false;
                }

                anyEnemyBase = true;
            }

            return anyEnemyBase;
        }

        // A player counts only after its station was seen alive, so a slow first spawn is not a defeat.
        private bool IsDefeated(BattleVictoryCondition victoryCondition, PlayerBattleState player)
        {
            if (!_observedBases.Contains(player.Player) || player.IsBaseAlive)
            {
                return false;
            }

            return victoryCondition switch
            {
                // Destroy-all also waits for construction and undeployed reserves, not for builds still in production.
                BattleVictoryCondition.DestroyEnemyFleet =>
                    player.UnitCount == 0 && !player.HasPendingReinforcement,
                BattleVictoryCondition.DestroyOpponentBase => true,
                _ => throw new ArgumentOutOfRangeException(nameof(victoryCondition))
            };
        }
    }
}
