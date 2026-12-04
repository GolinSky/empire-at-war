namespace EmpireAtWar.Battle.Economy
{
    public interface IProductionService
    {
        bool ForceUpgradeStation();

        void TryPurchaseUnit(UnitRequest unitRequest);

        void CancelBuilding(string id);
    }
}
