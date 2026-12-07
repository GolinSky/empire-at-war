using System;
using System.Globalization;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The main force's answer to the most dangerous armada that threatens a team station or held zone: intercept it,
    /// hold at the asset or gather under the asset's platforms. One armada at a time through
    /// <see cref="EnemyTargetCommitment"/>; an answer stands for a hold time and outlives a short loss.
    /// </summary>
    internal sealed class EnemyArmadaAnswer : EnemyTeamAnswer
    {
        private const long ARMADA_MARKER_ID = -200L;
        /// <summary>Shortest time an intercept or gather answer stands before it may flip (W37).</summary>
        private const float ARMADA_RESPONSE_HOLD_SECONDS = 15f;
        /// <summary>The intercept point follows the armada only once it moved this far: one common weapon range.</summary>
        internal const float ARMADA_REPOINT_DISTANCE = 500f;
        /// <summary>An answered armada missing for less than this keeps its answer (N4).</summary>
        internal const float ARMADA_LOSS_GRACE_SECONDS = 6f;

        private readonly PlayerSlot _owner;
        private readonly TeamAiPicture _teamPicture;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly EnemyGroupForces _group;
        // P1b: the answered armada (HostileArmada.Id, 0 = none) and its commitment; replaces N3's 15 s distance tracking.
        private readonly EnemyTargetCommitment _armadaCommitment = new EnemyTargetCommitment();
        // Started: when the current response type began (W37 hold). LastSeen: when the armada was last answered (N4).
        private readonly EnemyAnswerHold _hold = new EnemyAnswerHold();
        private TacticalMarker _armadaMarker;
        private string _lastArmadaResponse;
        private int _armadaId;
        private string _lastArmadaPick;
        private string _armadaPickCause;
        private float _armadaPickSince;
        private string _armadaReason;

        public EnemyArmadaAnswer(PlayerSlot owner, TeamAiPicture teamPicture, EnemyStationPressureTracker stationPressure,
            EnemyGroupForces group)
        {
            _owner = owner;
            _teamPicture = teamPicture;
            _stationPressure = stationPressure;
            _group = group;
        }

        public override EnemyTeamRequest Select(EnemyStrategicContext context, EnemyStrategicState planned, float now)
        {
            TacticalMarker marker = SelectArmadaResponse(planned, now, out string reason);
            return marker == null ? null : new EnemyTeamRequest(this, marker, reason, null);
        }

        /// <summary>
        /// The main force's answer to the most dangerous armada that threatens a team station or held zone (W53), rated
        /// like the fleet (W63): what each side can bring to the asset within the reach window, plus reinforcements.
        /// An Attack toward the armada only when the team's ships alone beat it by the attack ratio; else a Defend at
        /// the asset, where its platforms and stations fight too. Null under own station pressure, while hunting,
        /// assaulting, defending or retreating, or with no such armada; a null answer resets the response hold (W49).
        /// </summary>
        private TacticalMarker SelectArmadaResponse(EnemyStrategicState planned, float now, out string reason)
        {
            reason = null;
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(_owner.Difficulty);
            HostileArmada best = null;
            float bestValue = float.PositiveInfinity;
            HostileArmada current = null;
            float currentValue = 0f;
            EnemyTargetDropCause currentInvalid = _armadaId == 0 ? EnemyTargetDropCause.None : EnemyTargetDropCause.Gone;
            bool canRespond = CanRespondToArmada(planned);
            if (canRespond)
            {
                foreach (HostileArmada candidate in _teamPicture.Armadas)
                {
                    bool isCurrent = candidate.Id == _armadaId;
                    if (!IsAnswerableArmada(candidate, profile))
                    {
                        if (isCurrent)
                        {
                            currentInvalid = EnemyTargetDropCause.NoThreat;
                        }

                        continue;
                    }
                    // P1c F-d (user 2026-12-05): an answer whose way passes a hostile fleet this group does not beat is
                    // not taken (battle 145834: the group flew through the player's fleet to an ally's lost zone).
                    if (IsArmadaRouteBlocked(candidate, profile))
                    {
                        if (isCurrent)
                        {
                            currentInvalid = EnemyTargetDropCause.Blocked;
                        }

                        continue;
                    }
                    float value = RateAgainstArmada(_group.OwnForce, _group.OwnForceValue, candidate, true);
                    if (isCurrent)
                    {
                        current = candidate;
                        currentValue = value;
                        currentInvalid = EnemyTargetDropCause.Kept;
                    }
                    if (value >= bestValue)
                    {
                        continue;
                    }

                    best = candidate;
                    bestValue = value;
                }
            }
            // P1b: one armada through EnemyTargetCommitment. The weakest-rated armada was picked every cycle once the
            // 15 s hold ran out, and the answer hopped between two armadas 3,300 apart (battle 132426). Lower rating =
            // more urgent, so the rating is the cost.
            HostileArmada armada = SelectArmada(best, bestValue, current, currentValue, currentInvalid, now);
            // N4: an armada that drops below the armada test for a moment keeps its answer for a short grace;
            // the answer switched on and off every few seconds and flipped ships between orders (2026-11-26).
            if (armada == null && canRespond && _armadaMarker != null &&
                _hold.InGrace(now, ARMADA_LOSS_GRACE_SECONDS) && currentInvalid != EnemyTargetDropCause.Blocked)
            {
                reason = _armadaReason;
                return _armadaMarker;
            }
            if (armada == null)
            {
                ClearArmadaAnswer(now, "response=none");
                return null;
            }
            float advantage = armada == current ? currentValue : bestValue;
            // The platforms at the asset fight only where they stand: away from them the ships must win alone.
            float mobile = RateAgainstArmada(_group.OwnForce, _group.OwnForceValue, armada, false);
            bool wasIntercept = _armadaMarker != null && _armadaMarker.Type == TacticalMarkerType.Attack;
            bool intercept = EnemyStrikeRules.KeepsIntercept(wasIntercept, mobile, profile.RequiredAttackRatio);
            // A response is kept for ARMADA_RESPONSE_HOLD_SECONDS: gather and intercept flipped every 3–40 s (W37).
            if (_armadaMarker != null && _hold.IsHeld(now, ARMADA_RESPONSE_HOLD_SECONDS))
            {
                intercept = wasIntercept;
            }
            // A lost zone is only retaken by an intercept the ships win alone: no own platform is left to hold under.
            if (!intercept && armada.AssetKind == ArmadaAssetKind.LostZone)
            {
                ClearArmadaAnswer(now, "response=none;lostZoneOutmatched");
                return null;
            }
            // P3 step 4: a nearby fleet that threatens no asset is only intercepted; there is nothing to hold or
            // gather at (user battle 2026-12-06 12:57: "Hold … threatens its None" sent the outmatched group to it).
            if (!intercept && !armada.ThreatensAsset)
            {
                ClearArmadaAnswer(now, "response=none;noAssetOutmatched");
                return null;
            }
            TacticalMarkerType type = intercept ? TacticalMarkerType.Attack : TacticalMarkerType.Defend;
            if (_armadaMarker == null || _armadaMarker.Type != type)
            {
                _hold.Start(now);
            }

            Vector3 point = intercept || !armada.ThreatensAsset ? armada.Center : armada.AssetPosition;
            bool holds = !intercept && advantage >= profile.RetreatAdvantage;
            EnemyArmadaAnswerMode answer = intercept ? EnemyArmadaAnswerMode.Intercept
                : holds ? EnemyArmadaAnswerMode.Hold : EnemyArmadaAnswerMode.Gather;
            // Each new point re-orders every ship: keep it while the armada moves less than one weapon range.
            if (_armadaMarker == null || _armadaMarker.Type != type ||
                EnemyZoneGeometry.PlanarDistance(_armadaMarker.Point, point) > ARMADA_REPOINT_DISTANCE)
            {
                _armadaMarker = new TacticalMarker(ARMADA_MARKER_ID, type, _owner.Id, _owner.Team, point, -1, now,
                    now + TeamAiCooperation.STALE_SECONDS);
            }
            _hold.See(now);
            RecordArmadaPick(armada.Id, _armadaMarker.Point, answer, mobile, advantage, now);
            reason = intercept
                ? "Intercept: the team's ships beat the armada that threatens its " + armada.AssetKind + "."
                : holds
                    ? "Hold: the team beats the armada that threatens its " + armada.AssetKind + " only under its platforms."
                    : "Gather: an armada stronger than the team threatens its " + armada.AssetKind + "; hold under its platforms.";
            _armadaReason = reason;
            RecordArmadaResponse(FormattableString.Invariant(
                $"response={EnemyArmadaAnswerModeLabels.ToLabel(answer)};asset={armada.AssetKind};assetAt=({armada.AssetPosition.x:F0} {armada.AssetPosition.z:F0});armadaShips={armada.Ships};advantage={advantage:F2};mobile={mobile:F2}"));
            return _armadaMarker;
        }

        /// <summary>An own ship of the group stands within <see cref="EnemyStrategicContextBuilder.FIGHT_RATING_RADIUS"/> of the armada.</summary>
        private bool CanRespondToArmada(EnemyStrategicState planned) =>
            !_stationPressure.HasPressure && _group.OwnShips.Count > 0 && planned is not (
                EnemyStrategicState.HuntFleet or EnemyStrategicState.AssaultBase or EnemyStrategicState.DefendBase or
                EnemyStrategicState.RetreatValue);

        private bool IsAnswerableArmada(HostileArmada candidate, EnemyAiDifficultyProfile profile) =>
            (candidate.ThreatensAsset || BeatsNearbyArmada(candidate, profile)) &&
            EnemyStrikeRules.IsArmada(candidate, CombatMatchup.Advantage(_group.OwnForce, candidate.Strength));

        private bool BeatsNearbyArmada(HostileArmada candidate, EnemyAiDifficultyProfile profile) =>
            IsNearGroup(candidate) &&
            RateAgainstArmada(_group.OwnForce, _group.OwnForceValue, candidate, false) >= profile.RequiredAttackRatio;

        private bool IsNearGroup(HostileArmada armada)
        {
            for (int i = 0; i < _group.OwnShips.Count; i++)
            {
                if (EnemyZoneGeometry.PlanarDistance(_group.OwnShips[i].WorldPosition, armada.Center) <=
                    EnemyStrategicContextBuilder.FIGHT_RATING_RADIUS)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// P1b: <paramref name="current"/> (the armada answered so far) or <paramref name="best"/> through
        /// <see cref="EnemyTargetCommitment"/>. Ratings are costs (lower = more urgent). Null when neither is left.
        /// </summary>
        private HostileArmada SelectArmada(HostileArmada best, float bestValue, HostileArmada current, float currentValue,
            EnemyTargetDropCause currentInvalid, float now)
        {
            bool currentValid = currentInvalid == EnemyTargetDropCause.Kept;
            string selected = _armadaCommitment.Select(best == null ? null : best.Id.ToString(CultureInfo.InvariantCulture),
                -bestValue, current == null ? null : current.Id.ToString(CultureInfo.InvariantCulture), -currentValue,
                currentValid, now, EnemyTargetDropCauseLabels.ToLabel(currentInvalid));
            if (_armadaCommitment.Changed)
            {
                _armadaPickCause = _armadaCommitment.LastCause;
            }

            HostileArmada armada = currentValid && current != null &&
                selected == current.Id.ToString(CultureInfo.InvariantCulture) ? current : best;
            _armadaId = armada == null ? 0 : armada.Id;
            return armada;
        }

        /// <summary>
        /// P1c F-d: another known armada the group does not beat (attack ratio) stands within
        /// <see cref="HostileArmadaTracker.LINK_RADIUS"/> of the straight way from the group to <paramref name="target"/>.
        /// </summary>
        private bool IsArmadaRouteBlocked(HostileArmada target, EnemyAiDifficultyProfile profile)
        {
            Vector3 from = _group.LocalOrigin;
            foreach (HostileArmada other in _teamPicture.Armadas)
            {
                if (other == target || CombatMatchup.Advantage(_group.OwnForce, other.Strength) >=
                    profile.RequiredAttackRatio)
                {
                    continue;
                }

                if (EnemyStrikeRules.IsRouteBlocked(from, target.Center, other.Center, HostileArmadaTracker.LINK_RADIUS))
                {
                    return true;
                }
            }
            return false;
        }

        private void ClearArmadaAnswer(float now, string response)
        {
            _armadaMarker = null;
            _hold.Stop();
            if (_armadaId != 0)
            {
                _armadaCommitment.Select(null, 0f, null, 0f, false, now);
                RecordArmadaPick(0, Vector3.zero, EnemyArmadaAnswerMode.None, 0f, 0f, now);
            }
            _armadaId = 0;
            RecordArmadaResponse(response);
        }

        // P1b telemetry: one armadaPick row per change of armada or answer.
        private void RecordArmadaPick(int armadaId, Vector3 point, EnemyArmadaAnswerMode mode, float mobile,
            float advantage, float now)
        {
            string answer = EnemyArmadaAnswerModeLabels.ToLabel(mode);
            string key = FormattableString.Invariant($"{armadaId}/{answer}");
            if (key == _lastArmadaPick)
            {
                return;
            }

            bool armadaChanged = _lastArmadaPick == null || !_lastArmadaPick.StartsWith(armadaId + "/", StringComparison.Ordinal);
            string cause = _lastArmadaPick == null ? "new" : armadaChanged ? _armadaPickCause ?? "better" : "answer";
            float held = now - _armadaPickSince;
            _lastArmadaPick = key;
            _armadaPickSince = now;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "armadaPick", FormattableString.Invariant(
                $"group={_group.GroupId}; armada={(armadaId == 0 ? "none" : armadaId.ToString(CultureInfo.InvariantCulture))}; point=({point.x:F0} {point.z:F0}); answer={answer}; cause={cause}; heldSeconds={held:F1}; mobile={mobile:F2}; advantage={advantage:F2}"));
        }

        // W7: same rating as EnemyFleetSituationAssessor.UpdateArmadaSituation uses at the armada's asset.
        private float RateAgainstArmada(ForceComposition own, float ownValue, HostileArmada armada, bool atAsset) =>
            _group.RateReachAt(own, ownValue, armada.ThreatensAsset ? armada.AssetPosition : armada.Center, atAsset);

        // One armadaResponse row per change of response or asset; ship count and advantage drift without a new row.
        private void RecordArmadaResponse(string details)
        {
            int cut = details.IndexOf(";armadaShips=", StringComparison.Ordinal);
            string key = cut < 0 ? details : details.Substring(0, cut);
            if (key == _lastArmadaResponse)
            {
                return;
            }

            bool first = _lastArmadaResponse == null;
            _lastArmadaResponse = key;
            if (first && cut < 0)
            {
                return;
            }

            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "armadaResponse", details);
        }
    }
}
