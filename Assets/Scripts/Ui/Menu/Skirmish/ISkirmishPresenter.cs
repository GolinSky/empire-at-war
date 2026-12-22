using EmpireAtWar.Battle.Flow;

namespace EmpireAtWar.Ui.Menu.Skirmish
{
    public interface ISkirmishPresenter
    {
        void Close();

        void StartGame();

        void SelectSlotOccupant(int slotIndex, int occupantIndex);

        void SelectSlotFaction(int slotIndex, int factionIndex);

        void SelectSlotTeam(int slotIndex, int teamIndex);

        void SelectSlotColor(int slotIndex, int colorIndex);

        void SelectPlanet(int index);

        void SelectMapSize(int index);

        void SelectVictoryCondition(int index);

        void SelectRuleset(BattleRuleset ruleset);

        void SelectStartingMoney(float amount);
        void SelectSuperWeapons(bool enabled);
    }
}
