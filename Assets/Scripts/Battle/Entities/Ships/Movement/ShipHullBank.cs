using EmpireAtWar.Battle.Navigation;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
{
    /// <summary>
    /// Visual only: rolls the hull body into a turn flown under way and eases it level when the turn ends or the ship
    /// stops. The roll follows the root's measured yaw rate × planar speed, so online clients, whose roots follow host
    /// keyframes, bank the same way; the root, heading and navigation are never touched.
    /// </summary>
    internal sealed class ShipHullBank
    {
        private const float BANK_SMOOTH_TIME = 0.6f;

        private readonly Transform _rootTransform;
        private readonly Transform _bodyTransform;
        private readonly Quaternion _bodyRestRotation;
        private readonly float _maximumBankAngle;
        private readonly float _fullBankTurnRate;
        private readonly float _fullBankSpeed;
        private Vector3 _lastPosition;
        private float _lastHeading;
        private bool _hasSample;
        private float _bank;
        private float _bankVelocity;

        /// <param name="maximumBankAngle">Degrees of roll at full turn rate and full speed (ShipData).</param>
        /// <param name="fullBankTurnRate">Degrees per second that bank fully: the hull's turn rate.</param>
        /// <param name="fullBankSpeed">Units per second that bank fully: the hull's top speed.</param>
        public ShipHullBank(Transform rootTransform, Transform bodyTransform, float maximumBankAngle,
            float fullBankTurnRate, float fullBankSpeed)
        {
            _rootTransform = rootTransform;
            _bodyTransform = bodyTransform;
            _bodyRestRotation = bodyTransform.localRotation;
            _maximumBankAngle = maximumBankAngle;
            _fullBankTurnRate = Mathf.Max(fullBankTurnRate, Mathf.Epsilon);
            _fullBankSpeed = Mathf.Max(fullBankSpeed, Mathf.Epsilon);
        }

        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f) return;
            Vector3 position = _rootTransform.position;
            float heading = _rootTransform.eulerAngles.y;
            float target = 0f;
            if (_hasSample)
            {
                float yawRate = Mathf.DeltaAngle(_lastHeading, heading) / deltaTime;
                Vector3 step = position - _lastPosition;
                step.y = 0f;
                float speedFraction = Mathf.Clamp01(step.magnitude / deltaTime / _fullBankSpeed);
                target = ShipRotationKinematics.CalculateBankFromYawRate(yawRate * speedFraction,
                    _fullBankTurnRate, _maximumBankAngle);
            }
            _lastPosition = position;
            _lastHeading = heading;
            _hasSample = true;
            // One-frame pose snaps (spawn, replica corrections) barely move the smoothed roll.
            _bank = Mathf.SmoothDamp(_bank, target, ref _bankVelocity, BANK_SMOOTH_TIME, Mathf.Infinity, deltaTime);
            _bodyTransform.localRotation = _bodyRestRotation * Quaternion.Euler(0f, 0f, _bank);
        }

        /// <summary>Levels the body: pooled views are reused.</summary>
        public void Release()
        {
            _hasSample = false;
            _bank = 0f;
            _bankVelocity = 0f;
            _bodyTransform.localRotation = _bodyRestRotation;
        }
    }
}
