
namespace EmpireAtWar.Battle.Economy
{
    public interface IWallet
    {
        bool TrySpend(UnitRequest unitRequest);

        void Refund(UnitRequest unitRequest);
    }
}