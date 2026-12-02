using EmpireAtWar.Services.Saves;
using System.Collections.Generic;
using EmpireAtWar.Entities.Planet;
using EmpireAtWar.Entities.Game;
using EmpireAtWar.Entities.Map;
using EmpireAtWar.Models.Players;

namespace EmpireAtWar.Commands.Game
{
    public interface IGameCommand//todo: review is it good name for this interface ?
    {
        void StartBattle(BattleDefinition definition);
        void LoadBattle(BattleSave save);

        void ExitGame();
    }
}
