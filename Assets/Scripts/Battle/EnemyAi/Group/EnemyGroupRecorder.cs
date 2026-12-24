using System;
using System.Collections.Generic;
using System.Text;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Telemetry rows of a group's decision cycle: state switches, objective switches, lost ships and the strike cycle
    /// (<see cref="EnemyShipTaskGroup"/>), the commander's per-group rows and decision row (<see cref="EnemyUnitCommander"/>)
    /// and the recovery anchor (<see cref="EnemyRecoveryAnchor"/>). It holds no memory: every row is written when asked.
    /// </summary>
    internal sealed class EnemyGroupRecorder
    {
        private const string GROUP_ROSTER = "groupRoster";

        private readonly PlayerSlot _owner;

        internal EnemyGroupRecorder(PlayerSlot owner)
        {
            _owner = owner;
        }

        internal void StateSwitch(int groupId, bool hasDecision, EnemyStrategicState from, EnemyStrategicState to,
            EnemyStrategicContext context, EnemyStrategicDecisionModel decisionModel, string fightStart)
        {
            string group = groupId.ToString();
            // J1: a main force released from the station defense says so in plain words (added last).
            Record("stateSwitch", FormattableString.Invariant(
                $"group={group}; from={(hasDecision ? from.ToString() : "none")}; to={to}; localRaw={context.Snapshot.LocalRaw:F3}; localSmoothed={context.Snapshot.LocalAdvantage:F3}; heldSeconds={decisionModel.StateHeldSeconds:F1}; bypass={EnemyStateBypassLabels.ToLabel(decisionModel.Bypass)}; bestScore={decisionModel.BestScore:F3}; runnerUp={decisionModel.RunnerUpScore:F3}; fightStart={fightStart}; strikesBack={context.Snapshot.StrikesBack}{(context.Snapshot.StrikesBack ? "; reason=" + EnemyDefendBaseState.STRIKE_BACK_REASON : "")}"));
        }

        internal void StateSwitchHeld(int groupId, EnemyStrategicState current, EnemyStrategicDecisionModel decisionModel)
        {
            string group = groupId.ToString();
            Record("stateSwitchHeld", FormattableString.Invariant(
                $"group={group}; current={current}; blocked={decisionModel.BlockedState}; scoreGap={decisionModel.BestScore - decisionModel.RunnerUpScore:F3}; heldSeconds={decisionModel.StateHeldSeconds:F1}"));
        }

        /// <summary>One objectiveSwitch row the executor collected this cycle.</summary>
        internal void ObjectiveSwitch(string group, string row) =>
            Record("objectiveSwitch", $"group={group}; " + row);

        internal void ShipLost(int groupId, long id, UnitTypeId type, bool hasDecision, EnemyStrategicState state,
            EnemyTeamAnswerKind answer, EnemyStrategicContext context, EnemyLocalFightBuilder fight) =>
            Record("shipLost", FormattableString.Invariant(
                $"group={groupId}; ship={id}; type={type}; state={(hasDecision ? state.ToString() : "none")}; answer={EnemyTeamAnswerKindLabels.ToLabel(answer)}; inFight={context.Snapshot.HasLocalThreat}; localRaw={context.Snapshot.LocalRaw:F3}; startRaw={fight.FightStartRaw:F3}"));

        internal void StrikeCycle(int groupId, EnemyStrikeCycleAssessor strikeCycle) =>
            Record("strikeCycle", FormattableString.Invariant(
                $"group={groupId};phase={strikeCycle.Phase};strikers={strikeCycle.Strikers.Count};target={(strikeCycle.Target == null ? 0 : strikeCycle.Target.Id)};reason={strikeCycle.Reason}"));

        /// <summary>P4: the main force started or ended waiting for its flagship (<see cref="EnemyFlagshipWait"/>).</summary>
        /// <param name="change"><c>start</c> or <c>end</c>.</param>
        /// <param name="reason"><c>none</c> on a start; <c>arrived</c>, <c>timeout</c> or <c>released</c> on an end.</param>
        internal void FlagshipWait(int groupId, string change, string reason, IShipEntity flagship,
            EnemyStrategicState planned, float seconds) =>
            Record("flagshipWait", FormattableString.Invariant(
                $"group={groupId};event={change};reason={reason};flagship={(flagship == null ? 0 : flagship.EntityId)};planned={planned};seconds={seconds:F1}"));

        internal void GroupOrders(EnemyShipTaskGroup group, int orders) =>
            Record("groupOrders", FormattableString.Invariant(
                $"group={group.Id};orders={orders};ships={group.Ships.Count};state={group.Decision.State};seconds={EnemyShipTaskGroup.ORDER_REPORT_INTERVAL:F0}"));

        /// <summary>
        /// The group's ships by fleet job and grade (<c>jobs=Anchor:Q=1,Line:S=4</c>) and by type, its kind and state.
        /// Built only when the row is due (<see cref="EnemyShipTaskGroup.TryTakeRosterReport"/>).
        /// </summary>
        internal void GroupRoster(EnemyShipTaskGroup group, IEntityLocator entities, IShipEntity flagship)
        {
            if (!EnemyAiTelemetry.Writes(GROUP_ROSTER))
            {
                return;
            }

            var jobs = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var types = new SortedDictionary<string, int>(StringComparer.Ordinal);
            IEnemyEconomyObserver economy = group.ContextBuilder.Economy;
            string flagshipType = "none";
            foreach (IShipEntity ship in group.Ships)
            {
                if (!entities.TryGetEntity(ship.EntityId, out IEntity entity) ||
                    !entity.TryGetFacade(out IUnitTypeFacade unit) || !unit.UnitTypeId.IsShip)
                {
                    continue;
                }

                ShipType type = unit.UnitTypeId.ShipType;
                Count(jobs, economy.GetFleetJobLabel(type));
                Count(types, UnitKeys.Get(type));
                if (ship == flagship)
                {
                    flagshipType = UnitKeys.Get(type);
                }
            }

            string kind = group.IsMainForce ? "main" : group.IsCaptureDetachment ? "capture" : "zone";
            Record(GROUP_ROSTER, FormattableString.Invariant(
                $"group={group.Id};kind={kind};zone={group.ContextBuilder.AssignedZoneId ?? "none"};state={group.Decision.State};ships={group.Ships.Count};jobs={Join(jobs)};types={Join(types)};flagship={flagshipType}"));
        }

        private static void Count(SortedDictionary<string, int> counts, string key)
        {
            counts.TryGetValue(key, out int count);
            counts[key] = count + 1;
        }

        private static string Join(SortedDictionary<string, int> counts)
        {
            var text = new StringBuilder();
            foreach (KeyValuePair<string, int> pair in counts)
            {
                text.Append(text.Length == 0 ? "" : ",").Append(pair.Key).Append('=').Append(pair.Value);
            }

            return text.ToString();
        }

        internal void ReinforcementDrop(EnemyShipTaskGroup group, Vector3 point) =>
            Record("reinforcementDrop", FormattableString.Invariant(
                $"group={group.Id};request=({point.x:F0} {point.z:F0})"));

        internal void Scuttle(IEntity ship, float hull) =>
            Record("scuttle", FormattableString.Invariant($"entity={ship.Id};hull={hull:F0}"));

        /// <summary>The decision row (or sample) of the commander's primary group.</summary>
        internal void Decision(bool hasChanged, EnemyStrategicDecision decision, EnemyStrategicSnapshot snapshot,
            int bodyCount, int rallyingCount, EnemyStrategicContext context, string actionReason, float recoverySeconds,
            EnemyShipTaskGroup primary) =>
            EnemyAiTelemetry.RecordDecision(_owner.Id, _owner.Faction, hasChanged, decision, snapshot,
                bodyCount, rallyingCount, context,
                actionReason,
                recoverySeconds,
                primary == null ? "" : System.FormattableString.Invariant(
                    $"group={primary.Id}; groupKind={(primary.IsMainForce ? "main" : "zone:" + primary.ContextBuilder.AssignedZoneId)}; "),
                raidRefused: primary != null && primary.DecisionModel.RaidRefused);

        /// <summary>The recovery anchor changed (<paramref name="commitment"/> holds the switch facts).</summary>
        internal void AnchorSwitch(EnemyTargetCommitment commitment, string selected) =>
            Record("objectiveSwitch",
                FormattableString.Invariant($"domain=anchor;fromId={commitment.LastFromId ?? "none"};toId={selected ?? "none"};fromScore={commitment.LastFromScore:F2};toScore={commitment.LastToScore:F2};margin=0.20;heldSeconds={commitment.LastHeldSeconds:F1};cause={commitment.LastCause}"));

        internal void RecoveryAnchor(string kind, string id, Vector3 position, float weight, float threatDistance,
            float oldStationDistance, int candidates, int rejectedUnsafe) =>
            Record("recoveryAnchor",
                FormattableString.Invariant($"kind={kind};id={id};pos=({position.x:F1} {position.z:F1});w={weight:F2};threatDistance={threatDistance:F1};oldStationDistance={oldStationDistance:F1};candidates={candidates};rejectedUnsafe={rejectedUnsafe}"));

        internal void RecoveryMode(bool on, string trigger, float advantage, EnemyStationPressureTracker pressure) =>
            Record("recoveryMode",
                FormattableString.Invariant($"on={on};trigger={trigger};fleetSmoothed={advantage:F2};threat=({pressure.ThreatX:F1} {pressure.ThreatZ:F1});timeToLoss={pressure.EstimatedTimeToLossSeconds:F1};{pressure.CriticalFields}"));

        /// <summary>
        /// J2: one <c>stationPressure</c> row (player builds too) on pressure on and off and at most every
        /// <see cref="EnemyStationPressureTracker.PRESSURE_ROW_SECONDS"/> while it lasts: what besieges the station.
        /// </summary>
        internal void StationPressure(EnemyStationPressureTracker pressure, EnemyBaseThreatBuilder threats) =>
            Record("stationPressure", FormattableString.Invariant(
                $"on={pressure.HasPressure};{threats.AttackerFields};{pressure.PressureRowFields}"));

        private void Record(string kind, string details) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, kind, details);
    }
}
