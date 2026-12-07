using EmpireAtWar.Battle.Players;
using System.Collections.Generic;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The per-AI state every context builder of one player shares: late-game, team station pressure, end-game and
    /// press flags, fleet assault capitals, own reinforcement budget and the trade ledgers. The main builder creates it;
    /// group builders take the same instance.
    /// </summary>
    internal sealed class EnemyFleetSituation
    {
        private readonly Dictionary<TeamId, EnemyTradeLedger> _tradeLedgers = new Dictionary<TeamId, EnemyTradeLedger>();

        internal bool LateGameSituation { get; set; }
        internal bool TeamStationPressure { get; set; }
        internal bool EndGameSituation { get; set; }
        internal bool PressSituation { get; set; }
        internal int FleetAssaultCapitals { get; set; }
        internal EnemyReinforcementBudget OwnReinforcement { get; set; } = EnemyReinforcementBudget.IncomeOnly;

        internal EnemyTradeLedger GetTradeLedger(TeamId hostileTeam)
        {
            Dictionary<TeamId, EnemyTradeLedger> ledgers = _tradeLedgers;
            if (!ledgers.TryGetValue(hostileTeam, out EnemyTradeLedger ledger))
            {
                ledger = new EnemyTradeLedger();
                ledgers.Add(hostileTeam, ledger);
            }
            return ledger;
        }
    }
}
