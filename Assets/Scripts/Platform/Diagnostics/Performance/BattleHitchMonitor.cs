#if UNITY_EDITOR || DEVELOPMENT_BUILD
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Platform.Analytics;

namespace EmpireAtWar.Platform.Diagnostics
{
    /// <summary>
    /// Dev-only hitch gate and FPS history beside the analytics sampler. The sampler owns the histogram;
    /// this reads its worst frame and writes the window it closes.
    /// </summary>
    internal sealed class BattleHitchMonitor
    {
        private readonly BattleFpsHistory _history;

        public BattleHitchMonitor(BattleDefinition battle)
        {
            _history = new BattleFpsHistory(battle);
        }

        public void Initialize()
        {
            _history.Initialize();
        }

        public void Begin(string matchId)
        {
            _history.ResetCollectionBaseline();
            BattlePerformanceCapture.StartHitchMonitoring(matchId);
        }

        public void Stop()
        {
            BattlePerformanceCapture.StopHitchMonitoring();
        }

        /// <summary>False when the hitch gate drops the frame from analytics.</summary>
        public bool ObserveFrame(float seconds, float worstSeconds)
        {
            if (!BattlePerformanceCapture.TryObserveHitchFrame()) return false;
            _history.ObserveFrame(seconds > worstSeconds);
            return true;
        }

        public void WriteWindow(PerformanceSampleData sample, FrameTimeHistogram frames)
        {
            _history.WriteWindow(sample, frames);
        }
    }
}
#endif
