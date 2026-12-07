using System.Collections.Generic;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The group states and the one order in which their rules are scored. The order decides ties: the decision keeps
    /// the first rule with the highest score, so an earlier rule wins an equal score (AssaultBase 0.75 before HuntFleet
    /// 0.75, AssaultBase 0.5 before HuntFleet 0.5).
    /// </summary>
    internal sealed class EnemyGroupStateMachine
    {
        // Indexed by the EnemyStrategicState int.
        private static readonly EnemyGroupState[] _states =
        {
            new EnemyRebuildFleetState(),
            new EnemyCaptureZoneState(),
            new EnemyHuntFleetState(),
            new EnemyAssaultBaseState(),
            new EnemyDefendBaseState(),
            new EnemyHoldState(),
            new EnemyRetreatState(),
            new EnemyEngageLocalState(),
            new EnemyRaidStructuresState(),
            new EnemyGuardSiteState(),
            new EnemyConsolidateState()
        };

        private static readonly EnemyStrategicRule[] _rules =
        {
            EnemyRebuildFleetState.NoShips,
            EnemyDefendBaseState.UnderAttack,
            EnemyAssaultBaseState.EndGame,
            EnemyHuntFleetState.MustSpend,
            EnemyCaptureZoneState.MustSpend,
            EnemyRaidStructuresState.MustSpend,
            EnemyAssaultBaseState.MustSpend,
            EnemyHuntFleetState.MustSpendLastResort,
            EnemyAssaultBaseState.StrikeGroupReady,
            EnemyAssaultBaseState.PressAdvantage,
            EnemyHuntFleetState.PressAdvantage,
            EnemyCaptureZoneState.ContestedSite,
            EnemyRaidStructuresState.ExposedIncome,
            EnemyRaidStructuresState.Sabotage,
            EnemyCaptureZoneState.Expand,
            EnemyEngageLocalState.LocalThreat,
            EnemyAssaultBaseState.OutmatchesDefenders,
            EnemyHuntFleetState.FleetObjective,
            EnemyHuntFleetState.NothingToCapture,
            EnemyAssaultBaseState.LastTarget,
            EnemyRaidStructuresState.Undefended,
            EnemyGuardSiteState.GuardSite,
            EnemyHoldState.NoTarget
        };

        /// <summary>Every scored rule in decision order; the last one (Hold) wins when nothing scores.</summary>
        internal static IReadOnlyList<EnemyStrategicRule> Rules => _rules;

        internal static EnemyGroupState State(EnemyStrategicState id) => _states[(int)id];
    }
}
