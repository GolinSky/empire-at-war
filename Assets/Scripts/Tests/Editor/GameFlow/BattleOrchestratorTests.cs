using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using System.Threading;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Input;
using EmpireAtWar.Platform.Saves;
using EmpireAtWar.Ui.Hud.Flow;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace EmpireAtWar.Tests.Editor
{
    [Category("GameFlow")]
    public sealed class BattleOrchestratorTests
    {
        private BattleOrchestrator _orchestrator;
        private SkirmishStateModel _stateModel;
        private GameCommandStub _gameCommand;
        private InputLockStub _inputLock;
        private StateRecorder _state;
        private SpeedRecorder _speed;
        private SkirmishFlowSubscriptions _subscriptions;
        private NotifierStub<BattleResult> _battleVictoryNotifier;

        [SetUp]
        public void SetUp()
        {
            _gameCommand = new GameCommandStub();
            _inputLock = new InputLockStub();
            _stateModel = new SkirmishStateModel();
            _orchestrator = new BattleOrchestrator(
                gameCommand: _gameCommand,
                startupSequence: new CompletedStartupStub(),
                inputLock: _inputLock,
                stateModel: _stateModel, battle: SkirmishPreset.Default(TestGameDefaults.Load()),
                session: new OfflineSession(PlayerId.None));
            _battleVictoryNotifier = new NotifierStub<BattleResult>();
            _subscriptions = new SkirmishFlowSubscriptions(_orchestrator, _battleVictoryNotifier);
            _state = new StateRecorder();
            _speed = new SpeedRecorder();
            _stateModel.AddObserver(_state);
            _stateModel.AddObserver(_speed);
            _subscriptions.Initialize();
            _orchestrator.Initialize();
        }

        [Test]
        public void Skirmish_CannotRestartInsideTheScene()
        {
            Assert.Throws<InvalidOperationException>(() => _orchestrator.BeginSimulationRestart());
        }

        [Test]
        public void Simulation_RestartsEndedThroughLoadingAndRestoresRequestedSpeed()
        {
            var entry = new SimulationFleetEntry(UnitTypeId.Ship(TestUnits.VENATOR), 1);
            var setup = new SimulationSetup(TestFactions.REPUBLIC, TestFactions.SEPARATIST,
                new[] { entry }, new[] { entry }, 1000, 30, true);
            var state = new SkirmishStateModel();
            var flow = new BattleOrchestrator(_gameCommand, new CompletedStartupStub(), _inputLock,
                state, SimulationPreset.Create(setup, TestPlanets.CORUSCANT).Build(), new OfflineSession(PlayerId.None));
            try
            {
                state.SetState(BattleState.Ended);
                flow.BeginSimulationRestart();
                Assert.That(state.State, Is.EqualTo(BattleState.Loading));
                Assert.That(Time.timeScale, Is.Zero);
                flow.CompleteSimulationRestart(true);
                Assert.That(state.State, Is.EqualTo(BattleState.Running));
                Assert.That(state.Speed, Is.EqualTo(GameSpeed.Fast));
                Assert.That(Time.timeScale, Is.EqualTo(4));
            }
            finally { flow.LateDispose(); }
        }

        [TearDown]
        public void TearDown()
        {
            _subscriptions.LateDispose();
            _orchestrator.LateDispose();
            Time.timeScale = 1f;
        }

        [Test]
        public void Startup_RunsBattleAndReleasesInputLock()
        {
            Assert.That(_state.Value, Is.EqualTo(BattleState.Running));
            Assert.That(_inputLock.ActiveHandles, Is.Zero);
            Assert.That(_inputLock.AcquireCount, Is.EqualTo(1));
            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }

        [Test]
        public void Startup_FreezesBattleUntilSequenceCompletes()
        {
            var startup = new PendingStartupStub();
            var state = new SkirmishStateModel();
            var flow = new BattleOrchestrator(_gameCommand, startup, _inputLock,
                state, SkirmishPreset.Default(TestGameDefaults.Load()), new OfflineSession(PlayerId.None));
            try
            {
                flow.Initialize();
                Assert.That(state.State, Is.EqualTo(BattleState.Loading));
                Assert.That(Time.timeScale, Is.Zero);
                Assert.That(_inputLock.IsLocked, Is.True);
                startup.Completion.SetResult();
                Assert.That(state.State, Is.EqualTo(BattleState.Running));
                Assert.That(Time.timeScale, Is.EqualTo(1f));
                Assert.That(_inputLock.IsLocked, Is.False);
            }
            finally { flow.LateDispose(); }
        }

        [Test]
        public void Startup_WhenSequenceThrows_ReleasesInputLockRestoresTimeAndExitsToMenu()
        {
            var startup = new PendingStartupStub();
            var state = new SkirmishStateModel();
            var flow = new BattleOrchestrator(_gameCommand, startup, _inputLock,
                state, SkirmishPreset.Default(TestGameDefaults.Load()), new OfflineSession(PlayerId.None));
            bool observedUnobservedException = false;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                flow.Initialize();
                Assert.That(state.State, Is.EqualTo(BattleState.Loading));
                Assert.That(Time.timeScale, Is.Zero);
                Assert.That(_inputLock.IsLocked, Is.True);
                try
                {
                    startup.Completion.SetException(new InvalidOperationException("Corrupt battle save."));
                }
                catch (InvalidOperationException)
                {
                    observedUnobservedException = true;
                }

                Assert.That(observedUnobservedException, Is.False);
                Assert.That(_inputLock.IsLocked, Is.False);
                Assert.That(Time.timeScale, Is.EqualTo(1f));
                Assert.That(_gameCommand.ExitCount, Is.EqualTo(1));
            }
            finally
            {
                LogAssert.ignoreFailingMessages = false;
                flow.LateDispose();
            }
        }

        [Test]
        public void Simulation_FailedRestartExitsToMenuAndRestoresTime()
        {
            var entry = new SimulationFleetEntry(UnitTypeId.Ship(TestUnits.VENATOR), 1);
            var setup = new SimulationSetup(TestFactions.REPUBLIC, TestFactions.SEPARATIST,
                new[] { entry }, new[] { entry }, 1000, 30, false);
            var state = new SkirmishStateModel();
            var flow = new BattleOrchestrator(_gameCommand, new CompletedStartupStub(), _inputLock,
                state, SimulationPreset.Create(setup, TestPlanets.CORUSCANT).Build(), new OfflineSession(PlayerId.None));
            var director = new SimulationDirector(null, state, flow,
                null, null, null, null, null, null, null, null, null);
            try
            {
                state.SetState(BattleState.Ended);
                Assert.Throws<NullReferenceException>(() => director.RestartAsync(setup).GetAwaiter().GetResult());
                Assert.That(_gameCommand.ExitCount, Is.EqualTo(1));
                Assert.That(Time.timeScale, Is.EqualTo(1f));
            }
            finally { director.LateDispose(); flow.LateDispose(); }
        }

        private sealed class PendingStartupStub : IBattleStartupSequence
        {
            public AwaitableCompletionSource Completion { get; } = new AwaitableCompletionSource();
            /// <summary>Never completed: the battle runs while the in-battle step is still working.</summary>
            public AwaitableCompletionSource InBattle { get; } = new AwaitableCompletionSource();
            public Awaitable RunAsync(CancellationToken cancellationToken) => Completion.Awaitable;
            public CancellationToken InBattleCancellation { get; private set; }

            public Awaitable FinishInBattleAsync(CancellationToken cancellationToken)
            {
                InBattleCancellation = cancellationToken;
                return InBattle.Awaitable;
            }
        }

        // The restart closes the player scopes the in-battle step is still building squadrons for.
        [Test]
        public void Simulation_RestartStopsTheInBattleStartupStepWithoutLeavingTheBattle()
        {
            var entry = new SimulationFleetEntry(UnitTypeId.Ship(TestUnits.VENATOR), 1);
            var setup = new SimulationSetup(TestFactions.REPUBLIC, TestFactions.SEPARATIST,
                new[] { entry }, new[] { entry }, 1000, 30, false);
            var startup = new PendingStartupStub();
            var state = new SkirmishStateModel();
            var flow = new BattleOrchestrator(_gameCommand, startup, _inputLock,
                state, SimulationPreset.Create(setup, TestPlanets.CORUSCANT).Build(), new OfflineSession(PlayerId.None));
            try
            {
                flow.Initialize();
                startup.Completion.SetResult();
                Assert.That(startup.InBattleCancellation.IsCancellationRequested, Is.False);

                flow.BeginSimulationRestart();
                Assert.That(startup.InBattleCancellation.IsCancellationRequested, Is.True);
                startup.InBattle.SetCanceled();
                flow.CompleteSimulationRestart(false);

                Assert.That(state.State, Is.EqualTo(BattleState.Running));
                Assert.That(_gameCommand.ExitCount, Is.Zero);
            }
            finally { flow.LateDispose(); }
        }

        [Test]
        public void AddObserver_ReplaysCurrentValues()
        {
            StateRecorder lateState = new StateRecorder();
            SpeedRecorder lateSpeed = new SpeedRecorder();

            _stateModel.AddObserver(lateState);
            _stateModel.AddObserver(lateSpeed);

            Assert.That(lateState.Value, Is.EqualTo(BattleState.Running));
            Assert.That(lateSpeed.Value, Is.EqualTo(GameSpeed.Normal));
        }

        [Test]
        public void TogglePause_SwitchesBetweenRunningAndPaused()
        {
            _orchestrator.TogglePause();
            Assert.That(_state.Value, Is.EqualTo(BattleState.Paused));
            Assert.That(Time.timeScale, Is.Zero);

            _orchestrator.TogglePause();
            Assert.That(_state.Value, Is.EqualTo(BattleState.Running));
            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }

        [Test]
        public void ToggleSpeedUp_SwitchesSpeedAndKeepsPause()
        {
            _orchestrator.ToggleSpeedUp();
            Assert.That(_speed.Value, Is.EqualTo(GameSpeed.Fast));
            Assert.That(Time.timeScale, Is.EqualTo(4f));

            _orchestrator.TogglePause();
            _orchestrator.ToggleSpeedUp();
            Assert.That(_state.Value, Is.EqualTo(BattleState.Paused));
            Assert.That(_speed.Value, Is.EqualTo(GameSpeed.Normal));
            Assert.That(Time.timeScale, Is.Zero);

            _orchestrator.ToggleSpeedUp();
            _orchestrator.TogglePause();
            Assert.That(Time.timeScale, Is.EqualTo(4f));
        }

        [Test]
        public void TimeControls_DoNothingAfterBattleEnds()
        {
            _orchestrator.UpdateState(new BattleResult(
                outcome: default, victoryCondition: default, planet: default, playerFaction: default, enemyFactions: default, playerShipCount: 0, enemyShipCount: 0, isPlayerBaseAlive: false, isEnemyBaseAlive: false));

            _orchestrator.TogglePause();
            _orchestrator.ToggleSpeedUp();

            Assert.That(_state.Value, Is.EqualTo(BattleState.Ended));
            Assert.That(_speed.Value, Is.EqualTo(GameSpeed.Normal));
            Assert.That(Time.timeScale, Is.Zero);
        }

        [Test]
        public void MenuPause_BlocksTimeControls()
        {
            _orchestrator.ToggleSpeedUp();
            _orchestrator.SetMenuOpen(true);
            Assert.That(_state.Value, Is.EqualTo(BattleState.Paused));
            Assert.That(Time.timeScale, Is.Zero);

            _orchestrator.TogglePause();
            _orchestrator.ToggleSpeedUp();

            Assert.That(_state.Value, Is.EqualTo(BattleState.Paused));
            Assert.That(_speed.Value, Is.EqualTo(GameSpeed.Fast));
            Assert.That(Time.timeScale, Is.Zero);
        }

        [TestCase(false, 4f)]
        [TestCase(true, 0f)]
        public void MenuClose_RestoresStateBeforeMenu(bool isPaused, float scale)
        {
            _orchestrator.ToggleSpeedUp();
            if (isPaused)
            {
                _orchestrator.TogglePause();
            }

            _orchestrator.SetMenuOpen(true);
            _orchestrator.SetMenuOpen(false);

            Assert.That(_state.Value, Is.EqualTo(isPaused ? BattleState.Paused : BattleState.Running));
            Assert.That(Time.timeScale, Is.EqualTo(scale));
        }

[TestCase(0f)]
        [TestCase(4f)]
        public void FollowHost_AppliesTheHostScaleOnlyWhileTheBattleIsPlayed(float hostScale)
        {
            _stateModel.SetState(BattleState.Loading);
            Time.timeScale = 0f;
            _orchestrator.FollowHost(hostScale);
            Assert.That(Time.timeScale, Is.Zero, "Startup keeps its own scale.");

            _stateModel.SetState(BattleState.Running);
            Time.timeScale = 1f;
            _orchestrator.FollowHost(hostScale);
            Assert.That(Time.timeScale, Is.EqualTo(hostScale));

            _stateModel.SetState(BattleState.Ended);
            Time.timeScale = 0f;
            _orchestrator.FollowHost(hostScale);
            Assert.That(Time.timeScale, Is.Zero, "An ended battle stays stopped.");
        }

        [Test]
        public void LeavingTheBattle_RestoresNormalTime()
        {
            var orchestrator = new BattleOrchestrator(
                gameCommand: new GameCommandStub(),
                startupSequence: new CompletedStartupStub(),
                inputLock: new InputLockStub(),
                stateModel: new SkirmishStateModel(), battle: SkirmishPreset.Default(TestGameDefaults.Load()),
                session: new OfflineSession(PlayerId.None));
            orchestrator.Initialize();
            orchestrator.TogglePause();
            Assert.That(Time.timeScale, Is.Zero);

            orchestrator.LateDispose();

            Assert.That(Time.timeScale, Is.EqualTo(1f), "Exit, host-left and load leave the battle at normal speed.");
        }

        [Test]
        public void ExitSkirmish_RestoresNormalTimeAndExitsGame()
        {
            _orchestrator.TogglePause();

            _orchestrator.ExitSkirmish();

            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(_gameCommand.ExitCount, Is.EqualTo(1));
        }

        [Test]
        public void MenuExit_ReportsTheChoiceBeforeLeaving()
        {
            var choices = new List<UserNotifierState>();
            int exitsWhenReported = -1;
            _orchestrator.MenuExitChosen += choice =>
            {
                choices.Add(choice);
                exitsWhenReported = _gameCommand.ExitCount;
            };

            _orchestrator.ExitFromMenu();

            Assert.That(choices, Is.EqualTo(new[] { UserNotifierState.ExitGame }));
            Assert.That(exitsWhenReported, Is.Zero, "Analytics reads the choice before the scene changes.");
            Assert.That(_gameCommand.ExitCount, Is.EqualTo(1));
            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }

        [Test]
        public void BattleResultSubscription_EndsBattleAndStopsAfterDisposal()
        {
            BattleResult result = new BattleResult(
                outcome: default, victoryCondition: default, planet: default, playerFaction: default,
                enemyFactions: default, playerShipCount: 0, enemyShipCount: 0,
                isPlayerBaseAlive: false, isEnemyBaseAlive: false);
            _subscriptions.LateDispose();
            _battleVictoryNotifier.Publish(result);
            Assert.That(_state.Value, Is.EqualTo(BattleState.Running));

            _subscriptions.Initialize();
            _battleVictoryNotifier.Publish(result);

            Assert.That(_state.Value, Is.EqualTo(BattleState.Ended));
        }

        [Test]
        public void StateModel_ReplaysInitialStateBeforeStartup()
        {
            SkirmishStateModel model = new SkirmishStateModel();
            StateRecorder state = new StateRecorder();
            SpeedRecorder speed = new SpeedRecorder();

            model.AddObserver(state);
            model.AddObserver(speed);

            Assert.That(state.Value, Is.EqualTo(BattleState.NotInitialized));
            Assert.That(speed.Value, Is.EqualTo(GameSpeed.Normal));
        }

        private sealed class CompletedStartupStub : IBattleStartupSequence
        {
            public Awaitable RunAsync(CancellationToken cancellationToken)
            {
                AwaitableCompletionSource source = new AwaitableCompletionSource();
                source.SetResult();
                return source.Awaitable;
            }

            public Awaitable FinishInBattleAsync(CancellationToken cancellationToken)
            {
                AwaitableCompletionSource source = new AwaitableCompletionSource();
                source.SetResult();
                return source.Awaitable;
            }
        }

        private sealed class StateRecorder : IObserver<BattleState>
        {
            public BattleState Value { get; private set; }

            public void UpdateState(BattleState value) => Value = value;
        }

        private sealed class SpeedRecorder : IObserver<GameSpeed>
        {
            public GameSpeed Value { get; private set; }

            public void UpdateState(GameSpeed value) => Value = value;
        }

        private sealed class InputLockStub : IInputLock
        {
            public event Action<bool> LockChanged { add { } remove { } }

            public int AcquireCount { get; private set; }
            public int ActiveHandles { get; private set; }
            public bool IsLocked => ActiveHandles > 0;

            public IDisposable Acquire()
            {
                AcquireCount++;
                ActiveHandles++;
                return new Handle(this);
            }

            public IDisposable AcquireBattle() => throw new NotSupportedException();

            private sealed class Handle : IDisposable
            {
                private readonly InputLockStub _owner;

                public Handle(InputLockStub owner) => _owner = owner;

                public void Dispose() => _owner.ActiveHandles--;
            }
        }

        private class NotifierStub<T> : INotifier<T>
        {
            private readonly List<IObserver<T>> _observers = new List<IObserver<T>>();

            public void AddObserver(IObserver<T> observer) => _observers.Add(observer);

            public void RemoveObserver(IObserver<T> observer) => _observers.Remove(observer);

            public void Publish(T value)
            {
                foreach (IObserver<T> observer in _observers)
                {
                    observer.UpdateState(value);
                }
            }
        }

        private sealed class GameCommandStub : IGameFlow
        {
            public int ExitCount { get; private set; }

            public void ExitGame() => ExitCount++;

            public void StartBattle(BattleDefinition definition) { }
            public void LoadBattle(BattleSave save) { }
        }
    }
}
