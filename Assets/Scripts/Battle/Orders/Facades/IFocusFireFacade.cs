using EmpireAtWar.Battle.Entities;
namespace EmpireAtWar.Battle.Orders
{
    public interface IFocusFireFacade : IEntityFacade
    {
        void FocusFire(IEntity target);
    }
}
