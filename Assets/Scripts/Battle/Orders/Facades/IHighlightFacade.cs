using EmpireAtWar.Battle.Entities;
namespace EmpireAtWar.Battle.Orders
{
    public interface IHighlightFacade : IEntityFacade
    {
        void SetHovered(bool isHovered);
        void SetAttackTargeted(bool isAttackTargeted);
    }
}
