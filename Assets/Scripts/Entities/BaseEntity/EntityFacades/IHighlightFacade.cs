namespace EmpireAtWar.Entities.BaseEntity.EntityFacades
{
    public interface IHighlightFacade : IEntityFacade
    {
        void SetHovered(bool isHovered);
        void SetAttackTargeted(bool isAttackTargeted);
    }
}
