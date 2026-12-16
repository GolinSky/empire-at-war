using EmpireAtWar.Battle.Navigation;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
{
    /// <summary>
    /// Visual only: rolls the hull body into every turn, under way or in place, and eases it level when the turn
    /// ends. The roll follows the root's measured yaw rate, so online clients, whose roots follow host keyframes,
    /// bank the same way; the root, heading and navigation are never touched.
    /// </summary>
    internal sealed class ShipHullBank
    {
        // Seconds the roll takes to ease in or out: about twice this to reach ~90% of the target roll.
        private const float BANK_SMOOTH_TIME = 1.5f;

        private readonly Transform _rootTransform;
        private readonly Transform _bodyTransform;
        private readonly Quaternion _bodyRestRotation;
        private readonly float _maximumBankAngle;
        private readonly float _fullBankTurnRate;
        private float _lastHeading;
        private bool _hasSample;
        private float _bank;
        private float _bankVelocity;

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
            if (!_hasSample)
            {
                // First frame after a start or hold: sample only, the roll stays as it is.
                _lastHeading = heading;
                _hasSample = true;
                return;
            }
            float yawRate = Mathf.DeltaAngle(_lastHeading, heading) / deltaTime;
            float target = ShipRotationKinematics.CalculateBankFromYawRate(yawRate, _fullBankTurnRate,
                _maximumBankAngle);
            _lastHeading = heading;
            // One-frame pose snaps (spawn, replica corrections) barely move the smoothed roll.
            _bank = Mathf.SmoothDamp(_bank, target, ref _bankVelocity, BANK_SMOOTH_TIME, Mathf.Infinity, deltaTime);
            _bodyTransform.localRotation = _bodyRestRotation * Quaternion.Euler(0f, 0f, _bank);
        }

        /// <summary>
        /// Keeps the current roll, e.g. while ion-stunned: the hull neither levels nor snaps back when the turn resumes.
        /// The next <see cref="Tick"/> takes a fresh sample, so a heading change while held is not read as one fast turn.
        /// </summary>
        public void Hold()
        {
            _hasSample = false;
            _bankVelocity = 0f;
        }

        /// <summary>Levels the body when a view starts: a dead ship keeps its roll, and pooled views are reused.</summary>
        public void Level()
        {
            _hasSample = false;
            _bank = 0f;
            _bankVelocity = 0f;
            _bodyTransform.localRotation = _bodyRestRotation;
        }
    }
}
