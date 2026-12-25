using System;
using System.Threading;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Input;
using EmpireAtWar.Ui.Hud.Flow;

namespace EmpireAtWar.Battle.Flow
{
    /// <summary>
    /// Runs the battle startup and owns <see cref="BattleState"/>, <see cref="GameSpeed"/> and the time scale.
    /// </summary>
    public class BattleOrchestrator : ISkirmishFlow, IHostTimeScaleFollower, IInitializable, ILateDisposable,
        IObserver<BattleResult>
    {
        private const float FAST_TIME_SCALE = 4f;
        private const float NORMAL_TIME_SCALE = 1f;
        private const float PAUSE_TIME_SCALE = 0f;

        private readonly IGameFlow _gameCommand;
        private readonly IBattleStartupSequence _startupSequence;
        private readonly IInputLock _inputLock;
        private readonly IMatchSession _session;

        private readonly SkirmishStateModel _stateModel;
        private readonly BattleDefinition _battle;
        private readonly CancellationTokenSource _startupCancellation = new CancellationTokenSource();

        private IDisposable _loadingInputLock;
        private bool _isMenuOpen;
        private bool _isPausedBeforeMenu;

        public event Action<UserNotifierState> MenuExitChosen;

        public BattleOrchestrator(
            IGameFlow gameCommand,
            IBattleStartupSequence startupSequence,
            IInputLock inputLock,
            SkirmishStateModel stateModel, BattleDefinition battle,
            IMatchSession session)
        {
            _gameCommand = gameCommand;
            _startupSequence = startupSequence;
            _inputLock = inputLock;
            _session = session;
            _stateModel = stateModel;
            _battle = battle;
        }

        public void Initialize()
        {
            _ = RunStartupAsync(_startupCancellation.Token);
        }

        public void LateDispose()
        {
            _startupCancellation.Cancel();
            _startupCancellation.Dispose();
            if (_loadingInputLock != null)
            {
                _loadingInputLock.Dispose();
            }

            // Leaving the battle (exit, host left, loading a save) never carries a paused or fast scale out of it.
            Time.timeScale = NORMAL_TIME_SCALE;
        }

        public void FollowHost(float hostTimeScale)
        {
            // Startup sets its own scale after the baseline arrives; the host's scale applies once gameplay starts.
            if (_stateModel.State == BattleState.Running || _stateModel.State == BattleState.Paused)
                Time.timeScale = hostTimeScale;
        }

        public void TogglePause()
        {
            if (_isMenuOpen)
            {
                return;
            }

            if (_stateModel.State == BattleState.Running)
            {
                SetState(BattleState.Paused);
            }
            else if (_stateModel.State == BattleState.Paused)
            {
                SetState(BattleState.Running);
            }
        }

        public void ToggleSpeedUp()
        {
            if (_isMenuOpen || !IsPlaying())
            {
                return;
            }

            _stateModel.SetSpeed(_stateModel.Speed == GameSpeed.Normal ? GameSpeed.Fast : GameSpeed.Normal);
            ApplyTimeScale();
        }

        public void RestartFromMenu()
        {
            MenuExitChosen?.Invoke(UserNotifierState.RestartBattle);
            Time.timeScale = NORMAL_TIME_SCALE;
            _startupCancellation.Cancel();
            _gameCommand.StartBattle(_battle);
        }

        public void ExitFromMenu()
        {
            MenuExitChosen?.Invoke(UserNotifierState.ExitGame);
            ExitSkirmish();
        }

        public void SetMenuOpen(bool isMenuOpen)
        {
            // Online battles share one time scale: the menu never pauses them.
            if (_session.IsOnline)
            {
                return;
            }

            if (isMenuOpen == _isMenuOpen || !IsPlaying())
            {
                return;
            }

            // The menu pauses the battle; closing it restores the state the player left.
            _isMenuOpen = isMenuOpen;
            if (isMenuOpen)
            {
                _isPausedBeforeMenu = _stateModel.State == BattleState.Paused;
            }

            SetState(isMenuOpen || _isPausedBeforeMenu ? BattleState.Paused : BattleState.Running);
        }

        public void UpdateState(BattleResult result)
        {
            SetState(BattleState.Ended);
        }

        public void ExitSkirmish()
        {
            Time.timeScale = NORMAL_TIME_SCALE;
            _startupCancellation.Cancel();
            _gameCommand.ExitGame();
        }

        public void BeginSimulationRestart()
        {
            if (_battle.Mode != GameMode.BattleSimulation)
                throw new InvalidOperationException("Only simulations can restart inside the battle scene.");
            // The restart closes every player scope, so the squadrons still being built for them are dropped. The new
            // scopes build theirs on demand.
            _startupCancellation.Cancel();
            _isMenuOpen = false;
            _stateModel.SetState(BattleState.Loading);
            ApplyTimeScale();
        }

        public void CompleteSimulationRestart(bool fastSpeed)
        {
            if (_battle.Mode != GameMode.BattleSimulation || _stateModel.State != BattleState.Loading)
                throw new InvalidOperationException("No simulation restart is loading.");
            _stateModel.SetSpeed(fastSpeed ? GameSpeed.Fast : GameSpeed.Normal);
            SetState(BattleState.Running);
        }

        private async Awaitable RunStartupAsync(CancellationToken cancellationToken)
        {
            try
            {
                SetState(BattleState.Loading);
                _loadingInputLock = _inputLock.Acquire();
                await _startupSequence.RunAsync(cancellationToken);
                SetState(BattleState.Running);
                ReleaseLoadingInputLock();
                await _startupSequence.FinishInBattleAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                // The scene is closing; no step may run after teardown.
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                ExitSkirmish();
            }
            finally
            {
                ReleaseLoadingInputLock();
            }
        }

        private void ReleaseLoadingInputLock()
        {
            if (_loadingInputLock == null)
            {
                return;
            }

            _loadingInputLock.Dispose();
            _loadingInputLock = null;
        }

        private bool IsPlaying()
        {
            return _stateModel.State == BattleState.Running || _stateModel.State == BattleState.Paused;
        }

        private void SetState(BattleState state)
        {
            // The battle stays ended even if the startup finishes afterwards.
            if (_stateModel.State == BattleState.Ended)
            {
                return;
            }

            _stateModel.SetState(state);
            ApplyTimeScale();
        }

        private void ApplyTimeScale()
        {
            switch (_stateModel.State)
            {
                case BattleState.Running:
                    Time.timeScale = _stateModel.Speed == GameSpeed.Fast ? FAST_TIME_SCALE : NORMAL_TIME_SCALE;
                    break;
                case BattleState.Loading:
                case BattleState.Paused:
                case BattleState.Ended:
                    Time.timeScale = PAUSE_TIME_SCALE;
                    break;
                default:
                    Time.timeScale = NORMAL_TIME_SCALE;
                    break;
            }
        }
    }
}
