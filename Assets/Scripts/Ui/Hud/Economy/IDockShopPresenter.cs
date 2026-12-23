using EmpireAtWar.Battle.Economy;

namespace EmpireAtWar.Ui.Hud.Economy
{
    public interface IDockShopPresenter
    {
        /// <summary>Submits the purchase; false when it was rejected (the presenter already played the refusal).</summary>
        bool TryPurchaseShip(UnitRequest request);
        /// <summary>The station level allows this ship.</summary>
        bool IsUnlocked(UnitRequest request);
        bool IsQueued(UnitRequest request);
        bool IsLimitReached(UnitRequest request);
        void Close();
    }
}
