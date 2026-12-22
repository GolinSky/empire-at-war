using System;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>The group destroys a known, exposed hostile structure: income, a sabotage target or an undefended one.</summary>
    internal sealed class EnemyRaidStructuresState : EnemyGroupState
    {
        public static readonly EnemyStrategicRule MustSpend = new EnemyStrategicRule(EnemyStrategicState.RaidStructures, 0.86f,
            "Must spend: the reserve is full, so the whole fleet raids hostile income.",
            (s, p) => ResponseCurve.When(s.MustSpend && !s.JoinsAllyAssault && s.HasRaidTarget));

        public static readonly EnemyStrategicRule ExposedIncome = new EnemyStrategicRule(EnemyStrategicState.RaidStructures, 0.66f,
            "Destroy exposed hostile income before expanding to another objective.",
            (s, p) => ResponseCurve.When(s.HasRaidTarget && s.HasEconomyRaidTarget && !s.HasThreatenedSite &&
                (!s.IsCenterGuardGoal || s.RaidWhenBehind)));

        // User 2026-12-06: a zone the fleet cannot capture still loses its exposed structures. Above plain
        // expansion; below an exposed mine (0.66) and a contested own site (0.7).
        public static readonly EnemyStrategicRule Sabotage = new EnemyStrategicRule(EnemyStrategicState.RaidStructures, 0.62f,
            "Sabotage: nothing can be captured, so the fleet destroys exposed structures in a hostile zone.",
            (s, p) => ResponseCurve.When(s.HasSabotageTarget && s.HasRaidTarget && !s.HasThreatenedSite));

        // Too weak to hunt and nothing to capture: hit structures the enemy left undefended.
        public static readonly EnemyStrategicRule Undefended = new EnemyStrategicRule(EnemyStrategicState.RaidStructures, 0.1f,
            "The enemy fleet is too strong, so the fleet raids an undefended structure.",
            (s, p) => ResponseCurve.When(s.HasRaidTarget && (!s.IsCenterGuardGoal || s.RaidWhenBehind ||
                s.HasSecuredCenter && s.HasEconomyRaidTarget && s.OwnShipCount >= 6)));

        public override EnemyStrategicState Id => EnemyStrategicState.RaidStructures;
        public override bool PrefersAssaultCapitals => true;
        public override bool IsFighting => true;

        public override bool Allows(in EnemyGroupStateInput input) =>
            CanRaid(input) && (input.Snapshot.MustSpend || !IsHeldByLocalThreat(input));

        /// <summary>
        /// A raid that would outrank the local fight was refused only because of the hostiles near the group
        /// (<c>raidRefused=</c> telemetry).
        /// </summary>
        public static bool IsRefusedForLocalThreat(in EnemyGroupStateInput input) =>
            !input.CaptureDetachment && !input.Snapshot.MustSpend && IsHeldByLocalThreat(input) && CanRaid(input) &&
            (ExposedIncome.Score(input.Snapshot, input.Profile) > 0f || Sabotage.Score(input.Snapshot, input.Profile) > 0f);

        /// <summary>
        /// Battle 20261222_182615: a group beside a hostile fleet flipped between raid and local fight 23 times. A new
        /// raid under a local fight needs the clear local margin a new capture needs; a raid under way continues.
        /// </summary>
        private static bool IsHeldByLocalThreat(in EnemyGroupStateInput input) =>
            !input.WasRaiding && !input.HasClearLocalMargin;

        /// <summary>The raid gates apart from the hostiles near the group.</summary>
        private static bool CanRaid(in EnemyGroupStateInput input)
        {
            EnemyStrategicSnapshot snapshot = input.Snapshot;
            // A secured center expands before it raids.
            if (snapshot.HasSecuredCenter && snapshot.HasCaptureTarget)
            {
                return false;
            }
            if (snapshot.MustSpend)
            {
                return true;
            }
            // F7 (battle 20261214_190313): the ally raided with 1–3 ships and retreated at local ratings of 0.03–0.4
            // as soon as defenders arrived. A group smaller than the minimum raid body does not raid.
            if (snapshot.OwnShipCount < MIN_RAID_SHIPS)
            {
                return false;
            }
            // The offense is held back because no force can assemble; too weak to raid late in the battle.
            return input.AllowOffense &&
                !(snapshot.IsLateGame && snapshot.FleetAdvantage < input.Profile.RetreatAdvantage);
        }

        public override int CommittedShips(in EnemyGroupStateInput input)
        {
            EnemyStrategicSnapshot snapshot = input.Snapshot;
            // G3: the whole fleet goes.
            if (snapshot.MustSpend)
            {
                return snapshot.OwnShipCount;
            }
            return Math.Min(snapshot.OwnShipCount, Math.Max(MIN_RAID_SHIPS,
                snapshot.HasSecuredCenter ? MIN_RAID_SHIPS : FleetShare(input, keepOneBack: false)));
        }

        /// <summary>F7: the smallest body that raids; a secured center sends exactly this many.</summary>
        internal const int MIN_RAID_SHIPS = 3;

        public override void Execute(EnemyTaskForceExecutor executor, EnemyStrategicDecision decision,
            EnemyStrategicContext context, float? now) =>
            executor.Strike.IssueAttackOrHunt(context, decision.CommittedShipCount, context.RaidTarget, allowHunt: false,
                attackNow: EnemyTaskForceExecutor.AttacksNow(Id, context));
    }
}
