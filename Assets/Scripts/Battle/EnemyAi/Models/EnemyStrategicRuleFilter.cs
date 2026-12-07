namespace EmpireAtWar.Battle.EnemyAi
{
    internal readonly struct EnemyStrategicRuleFilter
    {
        private readonly EnemyStrategicSnapshot _snapshot;
        private readonly EnemyAiDifficultyProfile _profile;
        private readonly bool _captureDetachment;
        private readonly bool _allowOffense;
        private readonly bool _assaultRetryWait;
        private readonly bool _wasCapturing;

        public EnemyStrategicRuleFilter(EnemyStrategicSnapshot snapshot, EnemyAiDifficultyProfile profile,
            bool captureDetachment, bool allowOffense, bool assaultRetryWait, bool wasCapturing)
        {
            _snapshot = snapshot;
            _profile = profile;
            _captureDetachment = captureDetachment;
            _allowOffense = allowOffense;
            _assaultRetryWait = assaultRetryWait;
            _wasCapturing = wasCapturing;
        }

        public bool Allows(EnemyStrategicState state) =>
            !IsIdleDuringMustSpend(state) &&
            !IsAssaultWaitingForRetry(state) &&
            !IsBelowStrengthGate(state) &&
            !IsRaidWhileCenterCanExpand(state) &&
            !IsOffenseHeldBack(state) &&
            !IsOutsideDetachmentTask(state) &&
            !IsTooWeakToExpand(state) &&
            !IsNewCaptureUnderLocalFight(state);

        private bool IsMustSpendOffense(EnemyStrategicState state) =>
            _snapshot.MustSpend && state is EnemyStrategicState.AssaultBase or EnemyStrategicState.HuntFleet or
                EnemyStrategicState.RaidStructures or EnemyStrategicState.CaptureZone;

        private bool IsIdleDuringMustSpend(EnemyStrategicState state) =>
            _snapshot.MustSpend && state is EnemyStrategicState.Hold or EnemyStrategicState.GuardSite;

        private bool IsAssaultWaitingForRetry(EnemyStrategicState state) =>
            _assaultRetryWait && state == EnemyStrategicState.AssaultBase;

        private bool IsBelowStrengthGate(EnemyStrategicState state)
        {
            if (IsMustSpendOffense(state))
            {
                return false;
            }
            return state == EnemyStrategicState.AssaultBase && !_snapshot.CanAssaultBase ||
                state == EnemyStrategicState.HuntFleet && !_snapshot.CanHuntFleet;
        }

        private bool IsRaidWhileCenterCanExpand(EnemyStrategicState state) =>
            state == EnemyStrategicState.RaidStructures && _snapshot.HasSecuredCenter && _snapshot.HasCaptureTarget;

        private bool IsOffenseHeldBack(EnemyStrategicState state) =>
            !_allowOffense && !_snapshot.MustSpend && state is EnemyStrategicState.HuntFleet or
                EnemyStrategicState.AssaultBase or EnemyStrategicState.RaidStructures;

        private bool IsOutsideDetachmentTask(EnemyStrategicState state) =>
            _captureDetachment && state is not (EnemyStrategicState.CaptureZone or EnemyStrategicState.EngageLocal or
                EnemyStrategicState.GuardSite or EnemyStrategicState.RebuildFleet or EnemyStrategicState.Hold);

        private bool IsTooWeakToExpand(EnemyStrategicState state) =>
            !IsMustSpendOffense(state) && _snapshot.IsLateGame &&
            _snapshot.FleetAdvantage < _profile.RetreatAdvantage &&
            state is EnemyStrategicState.CaptureZone or EnemyStrategicState.RaidStructures;

        private bool IsNewCaptureUnderLocalFight(EnemyStrategicState state) =>
            !IsMustSpendOffense(state) && state == EnemyStrategicState.CaptureZone && !_wasCapturing &&
            _snapshot.HasLocalThreat &&
            _snapshot.LocalAdvantage < _profile.RetreatAdvantage * EnemyStrategicDecisionModel.CAPTURE_LOCAL_MARGIN;
    }
}
