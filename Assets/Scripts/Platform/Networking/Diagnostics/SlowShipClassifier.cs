using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Platform.Networking
{
    /// <summary>
    /// Host speed telemetry rules (Multiplayer Slow Ships). A speed multiplier below 1 counts as the ship's own
    /// ability while one of its abilities is active, otherwise as an enemy effect (tractor beam, super weapon).
    /// </summary>
    public static class SlowShipClassifier
    {
        public const float SLOW_SPEED_RATIO = 0.7f;

        public static bool IsSlow(in ShipSpeedSample sample) =>
            sample.IsMoving && sample.DataSpeed > 0f && sample.CurrentSpeed < sample.DataSpeed * SLOW_SPEED_RATIO;

        public static SlowShipCause Classify(in ShipSpeedSample sample, bool hasActiveAbility)
        {
            SlowShipCause causes = SlowShipCause.None;
            if (sample.IsTurningToRoute) causes |= SlowShipCause.Turn;
            if (sample.IsIonDisabled || sample.IsAnchored) causes |= SlowShipCause.EnemyEffect;
            if (sample.SpeedMultiplier < 1f) causes |= hasActiveAbility ? SlowShipCause.Ability : SlowShipCause.EnemyEffect;
            if (sample.EngineCoefficient < 1f) causes |= SlowShipCause.Engine;
            if (sample.SpeedCap < sample.OwnSpeed) causes |= SlowShipCause.Pace;
            return causes == SlowShipCause.None ? SlowShipCause.Other : causes;
        }
    }
}
