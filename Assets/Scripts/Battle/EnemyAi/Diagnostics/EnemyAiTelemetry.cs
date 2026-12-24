using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Timeline of what each AI decided and bought, to explain battle results the damage telemetry cannot.
    /// Writes persistentDataPath/BattleTelemetry/&lt;scene&gt;_&lt;time&gt;_ai.csv every few seconds and starts a new file on
    /// every scene load. Editor and development builds write every row: decisions when they change, sampled every
    /// few seconds in between. Release builds write the compact log: purchases, deployments, economy, ownership and
    /// station rows, armada responses, one state sample, one allocation row and one production-wait row per AI every
    /// <see cref="COMPACT_INTERVAL"/> seconds,
    /// and keep only the newest <see cref="COMPACT_FILE_LIMIT"/> files. The file stays on the machine that runs the AI.
    /// </summary>
    public static class EnemyAiTelemetry
    {
        /// <summary>Row kind of everything about the Merchant Space Dock; the <c>event</c> field tells the rows apart.</summary>
        public const string DOCK_EVENT = "dock";
        private const float SAMPLE_INTERVAL = 5f;
        private const float COMPACT_INTERVAL = AiTelemetryLog.COMPACT_INTERVAL;

        // The file, compact filter and throttle live in AiTelemetryLog (Battle/Flow), shared with battle-side rows.
        private static readonly bool _compact = AiTelemetryLog.IsCompact;
        private static readonly Dictionary<PlayerId, float> _nextSample = new Dictionary<PlayerId, float>();
        private static readonly Dictionary<PlayerId, string> _lastObjective = new Dictionary<PlayerId, string>();
        private static readonly Dictionary<(PlayerId, EmpireAtWar.Battle.Map.SiteFacilityType), int> _satelliteCounts = new();

        // Runs before any state exists here, so every later file reset clears it.
        static EnemyAiTelemetry() => AiTelemetryLog.Reset += ClearState;

        private static void ClearState()
        {
            _nextSample.Clear();
            _lastObjective.Clear();
            _satelliteCounts.Clear();
        }

        public static void RecordDecision(PlayerId player, FactionType faction, bool changed,
            EnemyStrategicDecision decision, EnemyStrategicSnapshot snapshot, int bodyCount, int rallyingCount,
            EnemyStrategicContext context = null, string actionReason = "", float recoverySeconds = 0f,
            string group = "", bool raidRefused = false)
        {
            // Battles only: EditMode tests drive the AI without the play-mode file setup.
            if (!Application.isPlaying)
            {
                return;
            }

            float now = Time.time;
            if (context != null && !_compact)
            {
                EnemyCaptureObjective current = context.CaptureObjective;
                string objectiveKey = (current == null ? "none" : $"{current.Kind}/{current.Id}/{current.Owner}") +
                    $"/defense:{(context.DefenseTarget == null ? 0 : context.DefenseTarget.Id)}/anchor:{context.RetreatAnchor}";
                changed |= !_lastObjective.TryGetValue(player, out string previous) || previous != objectiveKey;
                _lastObjective[player] = objectiveKey;
            }
            bool sampleDue = !_nextSample.TryGetValue(player, out float next) || now >= next;
            if (_compact ? !sampleDue : !changed && !sampleDue)
            {
                return;
            }

            _nextSample[player] = now + (_compact ? COMPACT_INTERVAL : SAMPLE_INTERVAL);
            // P1c: rows of different groups interleave; the group id tells them apart.
            string details = group + decision.Reason + string.Format(CultureInfo.InvariantCulture,
                "; localRaw={0:F3}; localSmoothed={1:F3}; fleetSmoothed={2:F3}; stateHeldSeconds={3:F1}; recoveryMode={4}",
                snapshot.LocalRaw, snapshot.LocalAdvantage, snapshot.FleetAdvantage,
                context == null ? 0f : context.StateHeldSeconds, snapshot.RecoveryMode);
            if (context != null)
            {
                // Round 9 (W43): assault gate parts, critical cause, idle group ships, local rating origin.
                int idleShips = 0;
                foreach (var ship in context.Ships)
                {
                    if (ship.CurrentOrder == UnitOrderType.None)
                    {
                        idleShips++;
                    }
                }

                details += string.Format(CultureInfo.InvariantCulture,
                    "; {0}; critical={1}; idleShips={2}; localOrigin={3}", context.AssaultGate,
                    context.StationPressure == null ? "none" : context.StationPressure.CriticalCause, idleShips,
                    context.LocalOrigin);
                // Round 10: reach-based fleet rating (W63), trade correction (W67), late-game gate (W48), retreat latch (W49).
                details += string.Format(CultureInfo.InvariantCulture,
                    "; fleetRaw={0:F3}; tradeCorrection={1:F2}; lateGame={2}; retreatPointReached={3}",
                    snapshot.FleetRaw, snapshot.TradeCorrection, snapshot.IsLateGame, snapshot.HasReachedRetreatPoint);
                // D6: what the critical cause stands on.
                if (context.StationPressure != null)
                {
                    details += string.Format(CultureInfo.InvariantCulture, "; timeToLoss={0:F1}; {1}",
                        context.StationPressure.EstimatedTimeToLossSeconds, context.StationPressure.CriticalFields);
                }
            }
            if (context != null && !_compact)
            {
                EnemyCaptureObjective objective = context.CaptureObjective;
                var target = decision.State == EnemyStrategicState.DefendBase ? context.DefenseTarget :
                    decision.State == EnemyStrategicState.EngageLocal ? context.LocalThreatTarget :
                    decision.State == EnemyStrategicState.AssaultBase ? context.AssaultTarget ?? context.EnemyBaseTarget :
                    decision.State == EnemyStrategicState.RaidStructures ? context.RaidTarget :
                    decision.State == EnemyStrategicState.HuntFleet ? context.EnemyFleetTarget : null;
                Vector3 destination = context.OrderDestination.HasValue
                    ? context.OrderDestination.Value : decision.State == EnemyStrategicState.RetreatValue && context.RetreatAnchor.HasValue
                    ? context.RetreatAnchor.Value : decision.State == EnemyStrategicState.CaptureZone
                        ? context.CaptureTarget : target == null ? Vector3.zero :
                            target.GetFacade<IEntityTransformFacade>().Transform.position;
                details += string.Format(CultureInfo.InvariantCulture,
                    "; clock=Unity.Time.time scaled seconds since play (not save battleTime); objective={0}; type={1}; owner={2}; " +
                    "destination=({3:F1} {4:F1} {5:F1}); progress={6:F3}; regrouped={7}; recoverySeconds={8:F1}; " +
                    "stationPressure={9}; defenseTarget={10}; target={11}; action={12}; selection={13}; pressureSource={14}; " +
                    "orderDestination=({3:F1} {4:F1} {5:F1}); defensePointReason={15}; heldShips={16}; " +
                    "visibleAdvantage={17:F2}; unseenInvestment={18:F0}; economyPressure={19:F2}; teamHeldZones={20}",
                    objective == null ? "none" : objective.Id, objective == null ? "none" : objective.Kind.ToString(),
                    objective == null ? "none" : objective.Owner.ToString(), destination.x, destination.y, destination.z,
                    objective == null ? 0f : objective.Progress, snapshot.IsRegrouped, recoverySeconds,
                    snapshot.HasStationPressure, context.DefenseTarget == null ? 0 : context.DefenseTarget.Id,
                    target == null ? 0 : target.Id, actionReason, context.RecoveryReason, context.StationPressureReason,
                    context.DefensePointReason, context.HeldShips, context.VisibleAdvantage,
                    context.UnseenInvestment, context.EconomyPressure, context.TeamHeldZones);
                StringBuilder assignments = new StringBuilder(details);
                foreach (var ship in context.Ships)
                {
                    Vector3 offset = ship.WorldPosition - destination;
                    offset.y = 0f;
                    assignments.AppendFormat(CultureInfo.InvariantCulture,
                        "; ship={0}/{1}/distance:{2:F1}", ship.EntityId, ship.CurrentOrder, offset.magnitude);
                }
                details = assignments.ToString();
            }
            if (context != null)
            {
                // Why the group's withdraw point search found none.
                details += "; withdraw=" + EnemyWithdrawBlockLabels.ToLabel(context.WithdrawBlock);
                // A new raid was refused for the hostiles near the group.
                details += "; raidRefused=" + (raidRefused ? "localThreat" : "none");
                // What stood on the retreat route checked last; routeReach=0 = no route was checked (last fields).
                details += string.Format(CultureInfo.InvariantCulture,
                    "; routeBlockers={0}; routeAdvantage={1:F2}; routeReach={2:F0}",
                    context.RouteCheck.BlockerShips, context.RouteCheck.Advantage, context.RouteCheck.Reach);
            }
            details = details.Replace("\"", "\"\"");
            AiTelemetryLog.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "{0:F1},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10:F2},{11:F2},{12},{13:F2},,,,,,\"{14}\"",
                now, changed ? "decision" : "sample", player, FactionLogKeys.Get(faction), decision.State, decision.CommittedShipCount,
                snapshot.OwnShipCount, bodyCount, rallyingCount, snapshot.EnemyShipCount, snapshot.FleetAdvantage,
                snapshot.LocalAdvantage, snapshot.HasLocalThreat ? 1 : 0, snapshot.BaseThreatRatio, details));
        }

        public static void RecordEvent(PlayerId player, FactionType faction, string kind, string reason) =>
            AiTelemetryLog.RecordEvent(player, faction, kind, reason);

        /// <summary>An event row of <paramref name="kind"/> is written in this build (<see cref="AiTelemetryLog.Writes"/>).</summary>
        public static bool Writes(string kind) => AiTelemetryLog.Writes(kind);

        public static void RecordPurchase(PlayerId player, FactionType faction, EnemyStrategicState state,
            EnemyProductionCategory category, bool counter, string unit, int price, float money,
            bool critical = false, float etaSeconds = 0f, float timeToLoss = float.PositiveInfinity,
            string savingUnit = "", float savingFor = 0f, string path = "", string planOff = "",
            string criticalFields = "")
        {
            if (!Application.isPlaying)
            {
                return;
            }

            // path: which buy path chose the unit (plan, counter, fallback, critical, surplus, fitting, capital); added last.
            // planOff: why the main choice of this tick did not use the fleet plan (none = it did); added after path.
            // criticalFields: defender arrival, critical window, defense rating (D6); added after planOff.
            AiTelemetryLog.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "{0:F1},purchase,{1},{2},{3},,,,,,,,,,{4},{5},{6},{7},{8:F0},critical={9};etaSeconds={10:F1};timeToLoss={11:F1};saving={12};savingFor={13:F1}{14}{15}{16}",
                Time.time, player, FactionLogKeys.Get(faction), state, category, counter ? 1 : 0, unit, price, money,
                critical, etaSeconds, timeToLoss, savingUnit, savingFor, path.Length == 0 ? "" : ";path=" + path,
                planOff.Length == 0 ? "" : ";planOff=" + planOff,
                criticalFields.Length == 0 ? "" : ";" + criticalFields));
        }

        public static void RecordSatellite(PlayerId player, FactionType faction, EnemyDefenseChoice choice,
            float money, IReadOnlyList<EnemyDefenseChoice> topChoices)
        {
            if (!Application.isPlaying)
            {
                return;
            }

            var key = (player, choice.Type);
            _satelliteCounts.TryGetValue(key, out int count);
            _satelliteCounts[key] = ++count;
            StringBuilder reason = new StringBuilder(choice.Reason);
            reason.AppendFormat(CultureInfo.InvariantCulture, "; pad={0}; built={1}; top=", choice.SiteIndex, count);
            foreach (EnemyDefenseChoice candidate in topChoices)
            {
                reason.AppendFormat(CultureInfo.InvariantCulture, " {0}/{1}:{2:F3}", candidate.SiteIndex, candidate.Type, candidate.Score);
            }

            AiTelemetryLog.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "{0:F1},satellite,{1},{2},,,,,,,,,,,Defense,,{3},{4:F0},{5:F0},\"{6}\"",
                Time.time, player, FactionLogKeys.Get(faction), choice.Type, choice.Cost, money, reason));
        }

    }
}
