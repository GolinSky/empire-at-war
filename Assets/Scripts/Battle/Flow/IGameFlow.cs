using EmpireAtWar.Entities.Game;
using EmpireAtWar.Services.Saves;

namespace EmpireAtWar.Commands.Game
{
    /// <summary>The game's top-level navigation: start or load a battle, exit the game.</summary>
    public interface IGameFlow
    {
        void StartBattle(BattleDefinition definition);
        void LoadBattle(BattleSave save);

        void ExitGame();
    }
}
