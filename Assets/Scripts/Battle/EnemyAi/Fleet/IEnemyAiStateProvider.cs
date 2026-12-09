using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Players;
using System;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    public interface IEnemyAiStateProvider
    {
        /// <summary>The main force's state, for telemetry and debug views; production reads the facts below.</summary>
        EnemyStrategicState CurrentState { get; }
        /// <summary>The main force's state needs ships soon (<see cref="EnemyGroupState.NeedsQuickShips"/>).</summary>
        bool NeedsQuickShips => EnemyGroupStateMachine.State(CurrentState).NeedsQuickShips;
        /// <summary>The main force defends its station (<see cref="EnemyGroupState.DefendsBase"/>).</summary>
        bool DefendsBase => EnemyGroupStateMachine.State(CurrentState).DefendsBase;
        /// <summary>The main force assaults a hostile base (<see cref="EnemyGroupState.AssaultsBase"/>).</summary>
        bool AssaultsBase => EnemyGroupStateMachine.State(CurrentState).AssaultsBase;
        /// <summary>From level 4 ship buys are assault capitals (<see cref="EnemyGroupState.PrefersAssaultCapitals"/>).</summary>
        bool PrefersAssaultCapitals => EnemyGroupStateMachine.State(CurrentState).PrefersAssaultCapitals;
        /// <summary>The main force fights or retreats (<see cref="EnemyGroupState.IsFighting"/>).</summary>
        bool IsFighting => EnemyGroupStateMachine.State(CurrentState).IsFighting;
        int ActiveShipCount { get; }
        bool HoldFinishedReinforcements => false;
        bool IsStationCritical => false;
        /// <summary>Own station's time-to-loss, defender arrival, critical window and defense rating (telemetry, D6).</summary>
        string StationCriticalFields => "";
        /// <summary>A station of this AI or of an allied AI is under pressure.</summary>
        bool HasTeamStationPressure => false;
        /// <summary>A zone this AI holds has hostiles in it.</summary>
        bool HoldsZoneUnderAttack => false;
        /// <summary>
        /// G4: the fleet is in a fight it would lose at its field share: a team station under pressure, a fleet or
        /// local fight below even, or a fleet emergency. The whole fleet cap then lands.
        /// </summary>
        bool IsFightingUnequal => false;
        /// <summary>The main force's local fight rates below even: a flank wave lands behind own ships instead.</summary>
        bool IsLocalFightLost => false;
        /// <summary>Seconds the known hostiles around <paramref name="enemyCenter"/> need to destroy a flank wave.</summary>
        float GetFlankWaveHoldSeconds(ForceComposition wave, Vector3 enemyCenter) => 0f;
        /// <summary>The pressured station's defense rating with <paramref name="wave"/> landed; infinity when not sieged.</summary>
        float RateStationDefenseWith(ForceComposition wave) => float.PositiveInfinity;
        /// <summary>
        /// Copies the hostile armada that threatens a team asset and outmatches the team's fleet while no team station is
        /// under pressure; false when there is none.
        /// </summary>
        bool TryCopyOutmatchingArmada(ForceComposition armada) => false;
        /// <summary>Outer zones this AI's ships may take; 0 for AIs that do not expand.</summary>
        int EligibleExpansionZoneCount => 0;
        /// <summary>The team holds an outer zone; until then finished ships deploy one at a time.</summary>
        bool HoldsOuterZone => true;
        bool TryGetReinforcementRally(out Vector3 rally, out bool defendHome);

        /// <summary>
        /// D2 (2026-11-29 F3): the main force defends an allied AI's pressured station: finished ships land beside that
        /// station (<paramref name="host"/> is its owner) instead of flying across the map. False otherwise.
        /// </summary>
        bool TryGetAllyDefenseLanding(out PlayerId host, out Vector3 station)
        {
            host = PlayerId.None;
            station = default;
            return false;
        }

        /// <summary>The relay a rally landing would pick may take an assault capital (W38).</summary>
        bool IsCapitalRallySafe(Vector3 rally) => true;
        void FillDefenseDeploymentThreats(PlacementThreatSnapshot threats) =>
            throw new InvalidOperationException("This AI does not provide station-defense deployment threats.");

        /// <summary>
        /// W68: the reinforcement rally is a rated zone still to be taken: finished ships land there as one planned wave
        /// beside the nearest own unit, with the relaxed escort filters. Same point as the rally; false otherwise.
        /// </summary>
        bool TryGetPlannedWave(out Vector3 target)
        {
            target = default;
            return false;
        }

        /// <summary>
        /// D3: a group ship fights on its way and the group keeps going; one finished ship held off-map lands at the
        /// nearest valid spawn point beside it. The request is consumed by this call; false when there is none.
        /// </summary>
        bool TryTakeReinforcementDrop(out Vector3 point)
        {
            point = default;
            return false;
        }

        /// <summary>W68: center of a zone a scouting wing should look at before the force commits; null when none.</summary>
        Vector3? ZoneScoutTarget => null;

        /// <summary>
        /// With no station pressure, the hostiles at the main force's fight destroy it within the emergency time of the
        /// difficulty: production buys what arrives at <paramref name="point"/> before
        /// <paramref name="timeToLossSeconds"/>, as for a critical station.
        /// </summary>
        bool TryGetFleetEmergency(out float timeToLossSeconds, out Vector3 point)
        {
            timeToLossSeconds = float.PositiveInfinity;
            point = default;
            return false;
        }

        /// <summary>W63 addendum: production reports the bank, free-capacity credits and build delay every tick.</summary>
        void ReportReinforcementBudget(EnemyReinforcementBudget budget) =>
            throw new InvalidOperationException("This AI does not rate reinforcements.");
    }
}
