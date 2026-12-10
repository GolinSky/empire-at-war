using System;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The parts a decision cycle appends to <see cref="EnemyStrategicContext.AssaultGate"/> after the builder's gate
    /// rating (W43 decision-row telemetry), one named method per part. Each call appends at once, so the text keeps the
    /// order of the calls: builder mark → group <c>canAssemble</c>, <c>assaultRetryIn</c> → request deferral → team
    /// assault role and staging.
    /// </summary>
    internal static class EnemyAssaultGateText
    {
        /// <summary>
        /// The builder's strength mark, must-spend flag and (H1) whether the enemy fleet shelters at the base target,
        /// appended to its gate rating.
        /// </summary>
        internal static string Mark(float strengthRatio, bool mustSpend, bool fleetAtBase) =>
            FormattableString.Invariant($";mark={strengthRatio:F2};mustSpend={mustSpend};fleetAtBase={fleetAtBase}");

        internal static void CanAssemble(EnemyStrategicContext context, bool canAssemble) =>
            context.AssaultGate += $";canAssemble={canAssemble}";

        internal static void AssaultRetry(EnemyStrategicContext context, float retrySeconds) =>
            context.AssaultGate += FormattableString.Invariant($";assaultRetryIn={retrySeconds:F0}");

        internal static void RequestDeferred(EnemyStrategicContext context, string reason) =>
            context.AssaultGate += ";requestDeferred=" + reason;

        internal static void TeamAssault(EnemyStrategicContext context, TeamAssaultRole role) =>
            context.AssaultGate += $";teamAssault={role}";

        /// <summary>
        /// <c>humanInFight</c>: the human lead fires on the station or fights its defenders (starts the final leg).
        /// G2: <c>inStandOff</c>: the force is inside the stand-off and fights without a staging point;
        /// <c>stageStart</c>: why the staging clock last started (or <c>kept</c> after a rejoin); <c>stageAge</c>: its
        /// age in seconds.
        /// </summary>
        internal static void Staged(EnemyStrategicContext context, bool staged, bool finalLeg, bool humanInFight,
            bool inStandOff, string stageStart, float stageAge) =>
            context.AssaultGate += FormattableString.Invariant(
                $";staged={staged};finalLeg={finalLeg};humanInFight={humanInFight};inStandOff={inStandOff};stageStart={stageStart};stageAge={stageAge:F0}");
    }
}
