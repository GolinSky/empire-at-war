using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Flow
{
    public sealed class SurvivalOutcomeRule : IBattleOutcomeRule
    {
        private readonly SurvivalModel _model;
        private readonly IMatchSession _session;
        private readonly HashSet<PlayerId> _stationOwners;
        public SurvivalOutcomeRule(SurvivalModel model, BattleDefinition battle, IMatchSession session)
        {
            _model = model;
            _session = session;
            _stationOwners = new HashSet<PlayerId>(battle.Humans.Select(human => human.Slot.Id));
        }

        /// <summary>
        /// The defenders lose once every human station has fallen. Only the authority decides; clients read the
        /// phase the host replicates (<c>SurvivalReplicatedState</c>).
        /// </summary>
        public BattleOutcome Evaluate(BattleVictoryCondition condition,
            IReadOnlyList<PlayerBattleState> players, TeamId localTeam)
        {
            if (_session.IsAuthority)
            {
                bool anyStationAlive = false;
                foreach (PlayerBattleState player in players)
                    if (_stationOwners.Contains(player.Player) && player.IsBaseAlive) anyStationAlive = true;
                if (!anyStationAlive) _model.Lose();
            }
            return _model.Phase == SurvivalPhase.Lost ? BattleOutcome.EnemyVictory :
                _model.Phase == SurvivalPhase.Won ? BattleOutcome.PlayerVictory : BattleOutcome.None;
        }
    }
}
