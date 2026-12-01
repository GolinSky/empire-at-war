using EmpireAtWar.Entities.BaseEntity;

namespace EmpireAtWar.Entities.Ship.StateMachine
{
    /// <summary>
    /// The one facing rule for targets a ship picks itself (Idle, AttackMove, Guard, Hunt): the hull turns only once
    /// the same target stayed picked for <see cref="ShipEngagement.FACING_DWELL_SECONDS"/>. Guns fire at once. An
    /// explicit Attack order turns at once. Time comes from the ticks, so the same ticks give the same answer.
    /// </summary>
    public sealed class ShipFacingDwell
    {
        private IEntity _target;
        private float _age;

        /// <summary>Ages the current target (a new one restarts at this tick) and says whether the hull may turn.</summary>
        public bool Advance(IEntity target, float deltaTime)
        {
            if (target != _target)
            {
                _target = target;
                _age = 0f;
            }
            if (target == null) return false;
            _age += deltaTime;
            return _age >= ShipEngagement.FACING_DWELL_SECONDS;
        }

        public void Reset()
        {
            _target = null;
            _age = 0f;
        }
    }
}
