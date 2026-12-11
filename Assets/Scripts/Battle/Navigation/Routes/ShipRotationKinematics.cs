using System;
using Unity.Mathematics;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    public static class ShipRotationKinematics
    {
        // A turn under way keeps its side while the other side is still this far away: near 180 degrees the shorter
        // side is noise, and a target crossing astern reversed the turn mid-way (battle 2026-11-30: 223 reversals
        // with more than 135 degrees left).
        public const float COMMITTED_TURN_DEGREES = 150f;
        // Within this many degrees of the target, with the turn almost stopped, the hull settles on the heading.
        private const float SETTLE_DEGREES = 0.1f;
        // Pursuit carrot distance: this many seconds of travel, never below MIN_LOOKAHEAD...
        public const float LOOKAHEAD_SECONDS = 1.5f;
        public const float MIN_LOOKAHEAD = 8f;
        // ...and never below this share of the turning radius at the current speed: a carrot well inside the turning
        // circle made slow-turning hulls overshoot and weave (a Praetor at 5°/s circled for 95 s, battle 2026-12-01).
        public const float LOOKAHEAD_TURN_RADII = 0.5f;

        /// <summary>Burst-safe pursuit carrot distance at <paramref name="speed"/> (route follower and rollout).</summary>
        public static float PursuitLookahead(float speed, float rotationSpeed)
        {
            float turnRadius = speed / math.max(rotationSpeed * Mathf.Deg2Rad, float.Epsilon);
            return math.max(MIN_LOOKAHEAD, math.max(speed * LOOKAHEAD_SECONDS, turnRadius * LOOKAHEAD_TURN_RADII));
        }

        /// <summary>
        /// Signed yaw left to <paramref name="targetDirection"/> (+ right). A hull already turning keeps its side
        /// while the shorter way back is over <see cref="COMMITTED_TURN_DEGREES"/>: it then turns past 180 degrees.
        /// </summary>
        public static float GetRemainingYaw(Vector3 forward, Vector3 targetDirection, float angularVelocity)
        {
            return CommitTurn(Vector3.SignedAngle(forward, targetDirection, Vector3.up), angularVelocity);
        }

        /// <summary>Burst-safe committed-turn rule on a signed yaw in degrees (+ right).</summary>
        public static float CommitTurn(float remaining, float angularVelocity)
        {
            if (angularVelocity != 0f && SignOf(angularVelocity) != SignOf(remaining) &&
                math.abs(remaining) > COMMITTED_TURN_DEGREES)
            {
                remaining += 360f * SignOf(angularVelocity);
            }
            return remaining;
        }

        /// <summary>
        /// Burst-safe yaw step: accelerates the yaw rate toward the rate that still stops on the target heading.
        /// Returns the yaw to turn this step in degrees; <paramref name="reachesTarget"/> = the step lands on the
        /// target heading (the rate is then 0 and the return value is <paramref name="remaining"/>).
        /// </summary>
        public static float StepYawDegrees(float remaining, ref float angularVelocity, float maxRate,
            float acceleration, float deltaTime, out bool reachesTarget)
        {
            float velocityStep = acceleration * deltaTime;
            if (math.abs(remaining) < SETTLE_DEGREES && math.abs(angularVelocity) < velocityStep)
            {
                angularVelocity = 0f;
                reachesTarget = true;
                return remaining;
            }

            float brakingRate = math.sqrt(2f * acceleration * math.abs(remaining));
            float desiredVelocity = SignOf(remaining) * math.min(maxRate, brakingRate);
            angularVelocity = MoveTowards(angularVelocity, desiredVelocity, velocityStep);
            float yawStep = angularVelocity * deltaTime;
            if (SignOf(yawStep) == SignOf(remaining) && math.abs(yawStep) >= math.abs(remaining))
            {
                angularVelocity = 0f;
                reachesTarget = true;
                return remaining;
            }

            reachesTarget = false;
            return yawStep;
        }

        /// <summary>
        /// Burst-safe turn speed limit: the fastest speed that still makes the pursuit turn to an aim point
        /// <paramref name="aimDistance"/> away and <paramref name="bearing"/> degrees off the bow, and the route's
        /// own bend there. No limit (<paramref name="maxSpeed"/>) when neither turns.
        /// </summary>
        public static float TurnSpeedLimit(float maxSpeed, float rotationSpeed, float aimDistance, float bearing,
            float routeCurvature)
        {
            float turnRate = rotationSpeed * Mathf.Deg2Rad;
            // Pure pursuit curvature to the aim point: 2 sin(a) / d (a U-turn asks for the tightest, 2 / d).
            float pursuitCurvature = 2f * math.sin(math.min(bearing, 90f) * Mathf.Deg2Rad) / aimDistance;
            float curvature = math.max(pursuitCurvature, math.abs(routeCurvature));
            return curvature > float.Epsilon ? turnRate / curvature : maxSpeed;
        }

        /// <summary><see cref="Mathf.MoveTowards"/> in Burst-safe form.</summary>
        public static float MoveTowards(float current, float target, float maxDelta)
        {
            if (math.abs(target - current) <= maxDelta)
            {
                return target;
            }
            return current + SignOf(target - current) * maxDelta;
        }

        // Mathf.Sign semantics: 0 counts as positive.
        private static float SignOf(float value) => value >= 0f ? 1f : -1f;

        public static float CalculateMinimumTurnRadius(
            float speed,
            float degreesPerSecond)
        {
            if (speed < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(speed));
            }

            if (degreesPerSecond <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(degreesPerSecond));
            }

            return speed / (degreesPerSecond * Mathf.Deg2Rad);
        }

        public static float CalculateTurnDuration(
            Quaternion currentRotation,
            Vector3 targetDirection,
            float degreesPerSecond)
        {
            if (degreesPerSecond <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(degreesPerSecond));
            }

            if (targetDirection.sqrMagnitude <= Mathf.Epsilon)
            {
                return 0f;
            }

            Quaternion targetRotation = Quaternion.LookRotation(
                targetDirection.normalized,
                Vector3.up);
            return Quaternion.Angle(currentRotation, targetRotation) / degreesPerSecond;
        }

        public static Quaternion StepYaw(
            Quaternion current,
            Vector3 targetDirection,
            ref float angularVelocity,
            float maxRate,
            float acceleration,
            float deltaTime)
        {
            targetDirection.y = 0f;
            if (targetDirection.sqrMagnitude <= Mathf.Epsilon || deltaTime <= 0f)
            {
                return current;
            }

            float remainingAngle = GetRemainingYaw(
                current * Vector3.forward,
                targetDirection,
                angularVelocity);
            float yawStep = StepYawDegrees(remainingAngle, ref angularVelocity, maxRate, acceleration, deltaTime,
                out bool reachesTarget);
            return reachesTarget
                ? Quaternion.LookRotation(targetDirection, Vector3.up)
                : Quaternion.AngleAxis(yawStep, Vector3.up) * current;
        }

        public static float CalculateBankFromYawRate(
            float angularVelocity,
            float maxRate,
            float maximumBankAngle)
        {
            return -maximumBankAngle *
                Mathf.Clamp(angularVelocity / maxRate, -1f, 1f);
        }
    }
}
