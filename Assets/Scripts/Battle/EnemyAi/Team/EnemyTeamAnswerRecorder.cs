using System;
using System.Globalization;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Telemetry rows of the team answers (<see cref="EnemyArmadaAnswer"/>, <see cref="EnemyAllyDefenseAnswer"/>,
    /// <see cref="EnemyHumanPushAnswer"/>). Each answer builds its own instance, so the "one row per change" memory
    /// lives exactly as long as the answer.
    /// </summary>
    internal sealed class EnemyTeamAnswerRecorder
    {
        private readonly PlayerSlot _owner;
        private readonly EnemyGroupForces _group;

        private string _lastArmadaResponse;
        private string _lastArmadaPick;
        private string _armadaPickCause;
        private float _armadaPickSince;
        private string _lastAllyDefense;

        internal EnemyTeamAnswerRecorder(PlayerSlot owner, EnemyGroupForces group)
        {
            _owner = owner;
            _group = group;
        }

        /// <summary>P1b: why the armada commitment changed; the next armadaPick row for a new armada names it.</summary>
        internal void ArmadaPickCause(string cause) => _armadaPickCause = cause;

        // P1b telemetry: one armadaPick row per change of armada or answer.
        internal void ArmadaPick(int armadaId, Vector3 point, EnemyArmadaAnswerMode mode, float mobile,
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

        /// <summary>The armadaResponse row of an answer taken against <paramref name="armada"/>.</summary>
        internal void ArmadaAnswered(EnemyArmadaAnswerMode answer, HostileArmada armada, float advantage, float mobile) =>
            ArmadaResponse(FormattableString.Invariant(
                $"response={EnemyArmadaAnswerModeLabels.ToLabel(answer)};asset={armada.AssetKind};assetAt=({armada.AssetPosition.x:F0} {armada.AssetPosition.z:F0});armadaShips={armada.Ships};advantage={advantage:F2};mobile={mobile:F2}"));

        /// <summary>The armadaResponse row of a cleared answer (<paramref name="response"/> is the whole row text).</summary>
        internal void ArmadaCleared(string response) => ArmadaResponse(response);

        // One armadaResponse row per change of response or asset; ship count and advantage drift without a new row.
        private void ArmadaResponse(string details)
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

        // S7: one allyDefense row per change of requester, target or release; idle seconds drift without a new row.
        internal void AllyDefense(PlayerId requester, IEntity attacker, float distance, float idleSeconds,
            bool release, bool lastResort)
        {
            string key = FormattableString.Invariant(
                $"requester={requester};attacker={(attacker == null ? 0 : attacker.Id)};released={release};lastResort={lastResort}");
            if (key == _lastAllyDefense)
            {
                return;
            }

            _lastAllyDefense = key;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "allyDefense", FormattableString.Invariant(
                $"responder={_owner.Id};{key};attackersKnown={attacker != null};nearestAttacker={(attacker == null ? -1f : distance):F0};idleSeconds={idleSeconds:F0}"));
        }

        /// <summary>A new human-push point was taken.</summary>
        internal void HumanPush(PlayerId human, int fighting, Vector3 center, float advantage, IEntity hostile) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "humanPush", FormattableString.Invariant(
                $"event=push;human={human};humanShips={fighting};at=({center.x:F0} {center.z:F0});advantage={advantage:F2};target={(hostile == null ? 0 : hostile.Id)}"));

        /// <summary>The human push ended.</summary>
        internal void HumanPushEnded(string cause) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "humanPush", "event=end;cause=" + cause);

        /// <summary>A new push was held back after the last push ended; <paramref name="secondsLeft"/> of the hold remain.</summary>
        internal void HumanPushHeld(float secondsLeft) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "humanPush", FormattableString.Invariant(
                $"event=held;secondsLeft={secondsLeft:F1}"));
    }
}
