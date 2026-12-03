using EmpireAtWar.Battle.Economy;

namespace EmpireAtWar.Ui.Hud.Economy
{
    public interface IReinforcementPresenter
    {
        void TrySpawnReinforcement(UnitRequest request);

        void Show();

        void Hide();
    }
}
