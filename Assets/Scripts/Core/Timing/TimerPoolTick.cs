using Utilities.ScriptUtils.Time;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Core
{
    public sealed class TimerPoolTick : ITickable
    {
        private readonly TimerPoolService _timerPoolService;

        public TimerPoolTick(TimerPoolService timerPoolService)
        {
            _timerPoolService = timerPoolService;
        }

        public void Tick()
        {
            _timerPoolService.Update();
        }
    }
}
