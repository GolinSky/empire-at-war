using System.Diagnostics;

namespace EmpireAtWar.Core
{
    /// <summary>
    /// A share of each frame for work that is spread over several frames, such as building pooled units behind the
    /// loading cover. The worker checks <see cref="IsSpent"/> after each piece, waits a frame when it is, and calls
    /// <see cref="Restart"/>. Several workers may share one budget.
    /// </summary>
    public sealed class FrameBudget
    {
        private const double MILLISECONDS_PER_SECOND = 1000.0;

        private readonly long _ticks;
        private long _start;

        public FrameBudget(double milliseconds)
        {
            _ticks = (long)(milliseconds * Stopwatch.Frequency / MILLISECONDS_PER_SECOND);
            Restart();
        }

        /// <summary>True once this frame's share is used. A budget of 0 is spent after every piece of work.</summary>
        public bool IsSpent => Stopwatch.GetTimestamp() - _start >= _ticks;

        public void Restart() => _start = Stopwatch.GetTimestamp();
    }
}
