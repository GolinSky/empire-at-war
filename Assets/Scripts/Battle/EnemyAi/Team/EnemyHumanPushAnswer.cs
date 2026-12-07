using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// User 2026-12-07: the main force pushes with its human ally. When at least <see cref="HUMAN_PUSH_MIN_SHIPS"/>
    /// allied human ships fight hostiles and this fleet together with the allies there beats the hostiles there (attack
    /// ratio), the main force joins that fight. The push is kept <see cref="HUMAN_PUSH_HOLD_SECONDS"/> once taken and
    /// outlives a short lull (<see cref="EnemyArmadaAnswer.ARMADA_LOSS_GRACE_SECONDS"/>). Never while the own station is
    /// pressed or the fleet retreats.
    /// </summary>
    internal sealed class EnemyHumanPushAnswer : EnemyTeamAnswer
    {
        private const float LOCAL_ENGAGEMENT_RADIUS = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;
        private const long HUMAN_PUSH_MARKER_ID = -400L;
        /// <summary>Allied human ships in a fight before the AI joins it.</summary>
        private const int HUMAN_PUSH_MIN_SHIPS = 3;
        /// <summary>A taken push is kept this long even when the rating dips.</summary>
        private const float HUMAN_PUSH_HOLD_SECONDS = 20f;
        /// <summary>A human ship counts as fighting while its target stands within this multiple of its weapon range.</summary>
        private const float HUMAN_PUSH_REACH_SCALE = 1.5f;
        private const string HUMAN_PUSH_REASON = "Push: joining the human ally's fight; together the team beats it.";

        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly EnemyGroupForces _group;
        private readonly EnemyNearbyForces _nearby;
        private readonly ForceComposition _humanPushAllies = new ForceComposition();
        private readonly ForceComposition _humanPushHostiles = new ForceComposition();
        // Started: when the push was taken (hold). LastSeen: when the human allies were last seen fighting (grace).
        private readonly EnemyAnswerHold _hold = new EnemyAnswerHold();
        private TacticalMarker _humanPushMarker;
        private IEntity _humanPushTarget;

        public EnemyHumanPushAnswer(PlayerSlot owner, IPlayerRoster playerRoster, AiWorldSnapshot worldSnapshot,
            EnemyStationPressureTracker stationPressure, EnemyGroupForces group, EnemyNearbyForces nearby)
        {
            _owner = owner;
            _playerRoster = playerRoster;
            _worldSnapshot = worldSnapshot;
            _stationPressure = stationPressure;
            _group = group;
            _nearby = nearby;
        }

        public override EnemyTeamRequest Select(EnemyStrategicContext context, EnemyStrategicState planned, float now)
        {
            TacticalMarker marker = SelectHumanAllyPush(planned, now, out IEntity target);
            return marker == null ? null : new EnemyTeamRequest(this, marker, HUMAN_PUSH_REASON, target);
        }

        private TacticalMarker SelectHumanAllyPush(EnemyStrategicState planned, float now, out IEntity target)
        {
            target = null;
            // Battle 20261207_125225: blocked in DefendBase and AssaultBase too, the push never fired during the human's
            // 485–1011 s offensives. Only a pressed own station or a retreat keeps the fleet out now.
            if (_stationPressure.HasPressure || _group.OwnShips.Count == 0 || planned == EnemyStrategicState.RetreatValue)
            {
                ClearHumanPush("blocked");
                return null;
            }
            int fighting = 0;
            Vector3 sum = default;
            IEntity hostile = null;
            PlayerId human = PlayerId.None;
            IReadOnlyList<AiWorldSnapshot.Entry> units = _worldSnapshot.LivingUnits;
            for (int i = 0; i < units.Count; i++)
            {
                AiWorldSnapshot.Entry unit = units[i];
                if (unit.Owner == _owner.Id || !unit.UnitTypeId.IsShip || !_playerRoster.IsAllied(_owner.Id, unit.Owner) ||
                    _playerRoster.Get(unit.Owner).IsAi ||
                    !unit.Entity.TryGetFacade(out IUnitCombatObserverFacade combat) || combat.Target == null ||
                    combat.Target.Status.IsDestroyed || !_playerRoster.IsHostile(_owner.Id, combat.Target.Owner) ||
                    !combat.Target.TryGetFacade(out IEntityTransformFacade targetTransform) ||
                    EnemyZoneGeometry.PlanarDistance(unit.Position, targetTransform.Transform.position) >
                    combat.WeaponRange * HUMAN_PUSH_REACH_SCALE)
                {
                    continue;
                }

                fighting++;
                sum += unit.Position;
                hostile ??= combat.Target;
                human = unit.Owner;
            }
            bool held = _humanPushMarker != null && _hold.IsHeld(now, HUMAN_PUSH_HOLD_SECONDS);
            if (fighting < HUMAN_PUSH_MIN_SHIPS)
            {
                if (KeepsHumanPushWithoutFight(now, held))
                {
                    target = _humanPushTarget;
                    return _humanPushMarker;
                }
                ClearHumanPush("noFight");
                return null;
            }
            Vector3 center = sum / fighting;
            _nearby.BuildOwnNear(_humanPushAllies, center, LOCAL_ENGAGEMENT_RADIUS);
            _humanPushAllies.Add(_group.OwnForce);
            _nearby.BuildHostilesNear(_humanPushHostiles, center, LOCAL_ENGAGEMENT_RADIUS);
            float advantage = _humanPushHostiles.IsEmpty ? 0f
                : CombatMatchup.Advantage(_humanPushAllies, _humanPushHostiles);
            if (advantage < EnemyAiDifficultyProfile.Get(_owner.Difficulty).RequiredAttackRatio && !held)
            {
                ClearHumanPush("outmatched");
                return null;
            }
            if (_humanPushMarker == null)
            {
                _hold.Start(now);
            }

            if (_humanPushMarker == null ||
                EnemyZoneGeometry.PlanarDistance(_humanPushMarker.Point, center) > EnemyArmadaAnswer.ARMADA_REPOINT_DISTANCE)
            {
                _humanPushMarker = new TacticalMarker(HUMAN_PUSH_MARKER_ID, TacticalMarkerType.Attack, human, _owner.Team,
                    center, -1, now, now + TeamAiCooperation.STALE_SECONDS);
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "humanPush", FormattableString.Invariant(
                    $"event=push;human={human};humanShips={fighting};at=({center.x:F0} {center.z:F0});advantage={advantage:F2};target={(hostile == null ? 0 : hostile.Id)}"));
            }
            if (_humanPushTarget == null || _humanPushTarget.Status.IsDestroyed)
            {
                _humanPushTarget = hostile;
            }

            _hold.See(now);
            target = _humanPushTarget;
            return _humanPushMarker;
        }

        private bool KeepsHumanPushWithoutFight(float now, bool held) =>
            _humanPushMarker != null && (held || _hold.InGrace(now, EnemyArmadaAnswer.ARMADA_LOSS_GRACE_SECONDS)) &&
            _humanPushTarget != null && !_humanPushTarget.Status.IsDestroyed;

        private void ClearHumanPush(string cause)
        {
            if (_humanPushMarker == null)
            {
                return;
            }

            _humanPushMarker = null;
            _humanPushTarget = null;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "humanPush", "event=end;cause=" + cause);
        }
    }
}
