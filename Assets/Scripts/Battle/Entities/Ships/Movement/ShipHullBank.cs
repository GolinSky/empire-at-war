using EmpireAtWar.Battle.Navigation;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
{
    /// <summary>
    /// Visual only: rolls the hull body into every turn, under way or in place, pitches it along a dive or climb, and
    /// eases it level when the turn or dive ends. Roll and pitch follow the root's measured yaw rate and flight path,
    /// so online clients, whose roots follow host keyframes, show the same; the root, heading and navigation are never
    /// touched.
    /// </summary>
    internal sealed class ShipHullBank
    {
        // Seconds the roll takes to ease in or out: about twice this to reach ~90% of the target roll.
        private const float BANK_SMOOTH_TIME = 1.5f;
        private const float PITCH_SMOOTH_TIME = 1f;
        // Steepest nose angle shown, degrees; the dive path itself is shallower (ShipMoveModel.DiveRate).
        private const float MAXIMUM_PITCH_ANGLE = 20f;
        // Units per second in the plane below which the hull shows no pitch: a hull that barely moves has no path.
        private const float MINIMUM_PITCH_SPEED = 0.5f;

        private readonly Transform _rootTransform;
        private readonly Transform _bodyTransform;
        private readonly Quaternion _bodyRestRotation;
        private readonly float _maximumBankAngle;
        private readonly float _fullBankTurnRate;
        private float _lastHeading;
        private Vector3 _lastPosition;
        private bool _hasSample;
        private float _bank;
        private float _bankVelocity;
        private float _pitch;
        private float _pitchVelocity;

        /// <param name="maximumBankAngle">Degrees of roll at full turn rate (ShipData).</param>
        /// <param name="fullBankTurnRate">Degrees per second that bank fully: the hull's turn rate.</param>
        public ShipHullBank(Transform rootTransform, Transform bodyTransform, float maximumBankAngle,
            float fullBankTurnRate)
        {
            _rootTransform = rootTransform;
            _bodyTransform = bodyTransform;
            _bodyRestRotation = bodyTransform.localRotation;
            _maximumBankAngle = maximumBankAngle;
            _fullBankTurnRate = Mathf.Max(fullBankTurnRate, Mathf.Epsilon);
        }

        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f) return;
            float heading = _rootTransform.eulerAngles.y;
            Vector3 position = _rootTransform.position;
            if (!_hasSample)
            {
                // First frame after a start or hold: sample only, roll and pitch stay as they are.
                _lastHeading = heading;
                _lastPosition = position;
                _hasSample = true;
                return;
            }
            float yawRate = Mathf.DeltaAngle(_lastHeading, heading) / deltaTime;
            float target = ShipRotationKinematics.CalculateBankFromYawRate(yawRate, _fullBankTurnRate,
                _maximumBankAngle);
            float pitchTarget = PitchOf(position - _lastPosition, deltaTime);
            _lastHeading = heading;
            _lastPosition = position;
            // One-frame pose snaps (spawn, replica corrections) barely move the smoothed roll and pitch.
            _bank = Mathf.SmoothDamp(_bank, target, ref _bankVelocity, BANK_SMOOTH_TIME, Mathf.Infinity, deltaTime);
            _pitch = Mathf.SmoothDamp(_pitch, pitchTarget, ref _pitchVelocity, PITCH_SMOOTH_TIME, Mathf.Infinity,
                deltaTime);
            _bodyTransform.localRotation = _bodyRestRotation * Quaternion.Euler(_pitch, 0f, _bank);
        }

        /// <summary>
        /// Keeps the current roll and pitch, e.g. while ion-stunned: the hull neither levels nor snaps back when the turn
        /// resumes. The next <see cref="Tick"/> takes a fresh sample, so a change while held is not read as one fast move.
        /// </summary>
        public void Hold()
        {
            _hasSample = false;
            _bankVelocity = 0f;
            _pitchVelocity = 0f;
        }

        /// <summary>Levels the body when a view starts: a dead ship keeps its roll, and pooled views are reused.</summary>
        public void Level()
        {
            _hasSample = false;
            _bank = 0f;
            _bankVelocity = 0f;
            _pitch = 0f;
            _pitchVelocity = 0f;
            _bodyTransform.localRotation = _bodyRestRotation;
        }

        // Nose angle of the path flown this frame: down (positive, Unity's X rotation) while the hull descends.
        private static float PitchOf(Vector3 moved, float deltaTime)
        {
            float planar = new Vector2(moved.x, moved.z).magnitude;
            if (planar < MINIMUM_PITCH_SPEED * deltaTime) return 0f;
            return Mathf.Clamp(-Mathf.Atan2(moved.y, planar) * Mathf.Rad2Deg, -MAXIMUM_PITCH_ANGLE,
                MAXIMUM_PITCH_ANGLE);
        }
    }
}
