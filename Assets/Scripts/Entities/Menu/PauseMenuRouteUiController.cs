using EmpireAtWar.Services.Saves;
using EmpireAtWar.Services.Input;
using EmpireAtWar.Entities.Saves;
using EmpireAtWar.Components.Ui.Tooltip;
using EmpireAtWar.Entities.Tooltip;
using EmpireAtWar.Services.Tooltip;
using System;
using System.Collections.Generic;
using EmpireAtWar.Controllers.Game;
using EmpireAtWar.Entities.CoreGameUi;
using EmpireAtWar.Entities.Game;
using EmpireAtWar.Entities.MainMenu.Settings;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Navigation;
using EmpireAtWar.Models.Players;
using EmpireAtWar.Mvc;
using UnityEngine;
using VContainer;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Entities.Menu
{
    public class PauseMenuRouteUiController : UiController, IUiRoute, IPauseMenuPresenter, IUserStateNotifier, IObserver<BattleState>, IInitializable, ILateDisposable
    {
        private readonly INotifier<BattleState> _battleState;
        private readonly IUiCancelRouter _cancelRouter;
        private readonly ISettingsRoute _settingsRoute;
        private PauseMenuUi _ui;

        private List<IObserver<UserNotifierState>> _observers = new List<IObserver<UserNotifierState>>();
        private readonly TooltipRequests _tooltips;
        private TooltipHoverSubscription _tooltipHover;

        private BattleState _state;
        private readonly BattleDefinition _battle;
        private readonly BattleSaveActions _saves;
        private readonly ISaveGameRoute _saveGameRoute;
        private readonly IInputLock _inputLock;
        private readonly IMatchSession _session;
        private IDisposable _menuInputLock;

        private bool CanOpen => _state == BattleState.Running || _state == BattleState.Paused ||
            (_state == BattleState.Ended && _battle.Mode == GameMode.BattleSimulation);

        public PauseMenuRouteUiController(
            IUiService uiService,
            IUiCancelRouter cancelRouter,
            ISettingsRoute settingsRoute,
            INotifier<BattleState> battleState,
            ITooltipService tooltipService, BattleSaveActions saves,
            ISaveGameRoute saveGameRoute, IInputLock inputLock, BattleDefinition battle,
            IMatchSession session) : base(uiService, cancelRouter)
        {
            _session = session;
            _cancelRouter = cancelRouter;
            _settingsRoute = settingsRoute;
            _battleState = battleState;
            _battle = battle;
            _saves = saves;
            _saveGameRoute = saveGameRoute;
            _inputLock = inputLock;
            _tooltips = new TooltipRequests(tooltipService);
        }

        public void Initialize()
        {
            _ui = CreateUi<PauseMenuUi>();
            _ui.AssignPresenter(this);
            _ui.Initialize();
            // Online battles cannot be saved yet: a load would need every PC to rejoin the restored battle.
            _ui.SetSavingAvailable(_saves.IsSupported && !_session.IsOnline);
            // Online, only the host restarts; every client then reloads with it.
            _ui.SetRestartAvailable(_session.IsAuthority);
            _ui.SetEnemyDifficulty(BattleOpponentLabels.Format(_battle, _session.LocalPlayerId, aiOnly: true));
            _tooltipHover = new TooltipHoverSubscription(
                _ui.TooltipHover, HandleTooltipHover, _tooltips);
            _ui.SetMenuVisible(false);
            _cancelRouter.CancelUnhandled += Open;
            _battleState.AddObserver(this);
        }

        public void LateDispose()
        {
            ReleaseInputLock();
            _cancelRouter.CancelUnhandled -= Open;
            _battleState.RemoveObserver(this);
            if (_tooltipHover != null) _tooltipHover.Dispose();
            if (_ui != null)
            {
                _ui.Dispose();
            }
            _ui = null;
            _tooltipHover = null;
            Unfocus();
        }

        public void Open()
        {
            SetMenuOpen(true);
        }

        public void OpenSaveGame()
        {
            _tooltips.HideAll();
            _saveGameRoute.Open();
        }

        public void Close()
        {
            SetMenuOpen(false);
        }

        // Settings opens above the pause menu and takes cancel focus; closing it returns here.
        public void OpenSettings()
        {
            _tooltips.HideAll();
            _settingsRoute.Open();
        }

        public void ExitSkirmish()
        {
            ReleaseInputLock();
            _ui.SetMenuVisible(false);
            Unfocus();
            UpdateState(UserNotifierState.ExitGame);
        }

        public void RestartBattle()
        {
            _tooltips.HideAll();
            ReleaseInputLock();
            _ui.SetMenuVisible(false);
            Unfocus();
            UpdateState(UserNotifierState.RestartBattle);
        }

        // Unconsumed Escape opens the menu; the open menu is focused, so the next Escape closes it.
        protected override bool HandleCancel()
        {
            Close();
            return true;
        }

        private void SetMenuOpen(bool isOpen)
        {
            _tooltips.HideAll();
            if (!CanOpen)
            {
                return;
            }

            _ui.SetMenuVisible(isOpen);
            if (isOpen)
            {
                if (_menuInputLock == null) _menuInputLock = _inputLock.Acquire();
                Focus();
            }
            else
            {
                ReleaseInputLock();
                Unfocus();
            }

            UpdateState(isOpen
                ? UserNotifierState.InMenu
                : UserNotifierState.InGame);
        }

        private void HandleTooltipHover(object key, TooltipAnchor anchor, object source) =>
            _tooltips.Show(source, key, anchor, () => CanOpen, () =>
                new TooltipContent(title: (string)key, description: (string)key switch
                {
                    "Resume" => "Close the pause menu and resume the battle.",
                    "Restart Battle" => "Start this battle again with the same setup and map. Current progress will be lost.",
                    "Options" => "Edit display, camera and key-binding settings.",
                    "Exit" when _session.IsOnline && _session.IsAuthority =>
                        "End the match for all players and return to the main menu.",
                    "Exit" when _session.IsOnline =>
                        "Leave the battle. You can rejoin from Multiplayer or Steam within 5 minutes. After that an AI takes your slot.",
                    "Exit" => "Exit this battle and return to the main menu.",
                    _ => throw new ArgumentOutOfRangeException(nameof(key))
                }));

        public void UpdateState(BattleState state)
        {
            _state = state;
            if (state == BattleState.Ended && !CanOpen)
            {
                _ui.SetMenuVisible(false);
                Unfocus();
                ReleaseInputLock();
            }
        }

        private void ReleaseInputLock()
        {
            if (_menuInputLock == null) return;
            _menuInputLock.Dispose();
            _menuInputLock = null;
        }

        private void UpdateState(UserNotifierState state)
        {
            foreach (IObserver<UserNotifierState> observer in _observers)
            {
                observer.UpdateState(state);
            }
        }

        public void AddObserver(IObserver<UserNotifierState> observer)
        {
            if (_observers.Contains(observer))
            {
                Debug.LogError($"{observer} is already in collection");
                return;
            }
            _observers.Add(observer);
        }

        public void RemoveObserver(IObserver<UserNotifierState> observer)
        {
            _observers.Remove(observer);
        }
    }
}
