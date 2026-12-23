using System;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Priority bonus of a Merchant Space Dock the AI may capture: the higher one while the economy needs the dock
    /// (<see cref="IEnemyEconomyObserver.IsDockNeeded"/>), kept <see cref="EnemyDockSettings.NeededHoldSeconds"/> after
    /// the need ended. One <c>dock</c> telemetry row per change of the bonus.
    /// </summary>
    internal sealed class EnemyDockPriority
    {
        private readonly EnemyDockSettings _settings;
        private readonly IEnemyEconomyObserver _economy;
        private readonly PlayerSlot _owner;
        private readonly EnemyAnswerHold _need = new EnemyAnswerHold();
        private float _recordedBonus;

        internal EnemyDockPriority(EnemyDockSettings settings, IEnemyEconomyObserver economy, PlayerSlot owner)
        {
            _settings = settings;
            _economy = economy;
            _owner = owner;
        }

        internal float GetBonus(float now)
        {
            bool needed = _economy.IsDockNeeded;
            if (needed)
            {
                _need.See(now);
            }

            float bonus = needed || _need.InGrace(now, _settings.NeededHoldSeconds)
                ? _settings.NeededPriorityBonus : _settings.PriorityBonus;
            if (bonus != _recordedBonus)
            {
                _recordedBonus = bonus;
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, EnemyAiTelemetry.DOCK_EVENT,
                    FormattableString.Invariant($"event=priority;bonus={bonus:F0};needed={needed}"));
            }

            return bonus;
        }
    }
}
