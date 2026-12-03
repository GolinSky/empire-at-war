namespace EmpireAtWar.Battle.Orders
{
    /// <summary>One human's production queue on the authority.</summary>
    public interface IProductionCommandHandler
    {
        void Purchase(PurchaseUnitCommand command);
        void Cancel(CancelPurchaseCommand command);
    }
}
