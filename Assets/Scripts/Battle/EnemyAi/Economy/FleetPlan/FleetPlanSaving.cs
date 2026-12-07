namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The fleet plan pick the AI is saving for. Each plan evaluation starts fresh, so without it a unit that is payable
    /// now always beat one that needs a wait: at 5,495 of 8,000 credits for a DH-Omni the AI bought a Captor 6 s later
    /// (2026-12-01 online battle; first capitals at minute 15, level 5 at minute 8). The pick is kept until it is
    /// bought, dropped or <see cref="TIMEOUT_SECONDS"/> old.
    /// </summary>
    public sealed class FleetPlanSaving
    {
        /// <summary>Longest wait for one pick; a pick that takes longer was a wrong choice for this income.</summary>
        public const float TIMEOUT_SECONDS = 90f;

        private FleetPlanPick _pick;
        private float _since;
        private bool _active;

        /// <summary>Starts saving for <paramref name="pick"/>; the clock keeps running while the unit stays the same.</summary>
        public void Track(FleetPlanPick pick, float now)
        {
            if (_active && _pick.Unit.Equals(pick.Unit))
            {
                return;
            }

            _pick = pick;
            _since = now;
            _active = true;
        }

        /// <summary>The pick being saved for, while it is younger than <see cref="TIMEOUT_SECONDS"/>.</summary>
        public bool TryGet(float now, out FleetPlanPick pick)
        {
            pick = _pick;
            if (_active && now - _since >= TIMEOUT_SECONDS)
            {
                _active = false;
            }

            return _active;
        }

        public void Clear() => _active = false;

        /// <summary>A unit no larger than the purchase capacity limit fits once enough own units die or land.</summary>
        public static bool CanFitAtCap(int unitCapacity, int capacityLimit) => unitCapacity <= capacityLimit;

        /// <summary>
        /// A pick is saved for while it lacks money or free room but can fit at the cap; one that is affordable and fits
        /// is bought, so the saving ends.
        /// </summary>
        public static bool IsWaitedFor(bool affordable, bool fitsFreeCapacity, int unitCapacity, int capacityLimit) =>
            (!affordable || !fitsFreeCapacity) && CanFitAtCap(unitCapacity, capacityLimit);
    }
}
