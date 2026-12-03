using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Platform.Networking
{
    /// <summary>One _speed.csv row: a moving host ship below <see cref="SlowShipClassifier.SLOW_SPEED_RATIO"/> of its data speed.</summary>
    public readonly struct SlowShipSample
    {
        public readonly long EntityId;
        public readonly string Owner;
        public readonly string ShipClass;
        public readonly ShipSpeedSample Speed;
        public readonly string Order;
        /// <summary>Active ability ids joined with ';'.</summary>
        public readonly string ActiveAbilities;
        public readonly SlowShipCause Causes;

        public SlowShipSample(long entityId, string owner, string shipClass, ShipSpeedSample speed, string order,
            string activeAbilities, SlowShipCause causes)
        {
            EntityId = entityId;
            Owner = owner;
            ShipClass = shipClass;
            Speed = speed;
            Order = order;
            ActiveAbilities = activeAbilities;
            Causes = causes;
        }
    }
}
