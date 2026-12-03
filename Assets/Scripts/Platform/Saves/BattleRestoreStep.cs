using System;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Platform.Camera;

namespace EmpireAtWar.Platform.Saves
{
    public sealed class BattleRestoreStep : IBattleRestoreStep
    {
        private readonly BattleSession _game;
        private readonly BattleRestorer _restorer;
        private readonly BattleClock _clock;
        private readonly SkirmishStateModel _state;
        private readonly ICameraService _camera;

        public BattleRestoreStep(BattleSession game, BattleRestorer restorer, BattleClock clock,
            SkirmishStateModel state, ICameraService camera)
        {
            _game = game;
            _restorer = restorer;
            _clock = clock;
            _state = state;
            _camera = camera;
        }

        public bool TryRestore()
        {
            BattleSave save = _game.PendingBattleSave;
            if (save == null) return false;
            _game.PendingBattleSave = null;
            try
            {
                _restorer.Restore(save);
                _clock.Restore(save.Header.BattleTime);
                _state.SetSpeed(save.Header.GameSpeed);
                _camera.RestorePose(save.Camera.Position, save.Camera.Rotation, save.Camera.ZoomTargetHeight);
                return true;
            }
            catch (Exception exception)
            {
                _game.PendingLoadError = $"Load failed: {exception.Message}";
                throw;
            }
        }
    }
}
