using System;

namespace EmpireAtWar.Battle.Flow
{
    public interface ISkirmishFlow
    {
        /// <summary>
        /// The player chose <see cref="UserNotifierState.RestartBattle"/> or <see cref="UserNotifierState.ExitGame"/>
        /// in the pause menu; raised before the battle leaves the scene.
        /// </summary>
        event Action<UserNotifierState> MenuExitChosen;

        void TogglePause();

        void ToggleSpeedUp();

        void ExitSkirmish();

        /// <summary>Offline, the open pause menu pauses the battle; closing it restores the state the player left.</summary>
        void SetMenuOpen(bool isOpen);

        void RestartFromMenu();

        void ExitFromMenu();
    }
}
