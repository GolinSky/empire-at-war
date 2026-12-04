using EmpireAtWar.Battle.Flow;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    public sealed class SquadronLaunchSlots : ISquadronLaunchSlots
    {
        // At most ten reserve launches per second across the whole battle.
        private const float LAUNCH_INTERVAL = 0.1f;

        private readonly BattleClock _clock;
        private float _nextLaunchTime = float.NegativeInfinity;

        public SquadronLaunchSlots(BattleClock clock)
        {
            _clock = clock;
        }

        /// <summary>While false, no hangar launches squadrons.</summary>
        public bool IsEnabled { get; set; } = true;

        public bool IsAvailable => IsEnabled && _clock.Elapsed >= _nextLaunchTime;

        public void Take() => _nextLaunchTime = _clock.Elapsed + LAUNCH_INTERVAL;
    }
}
