namespace EmpireAtWar.Battle.Entities
{
    public interface IHighlightFacade : IEntityFacade
    {
        void SetHovered(bool isHovered);
        void SetAttackTargeted(bool isAttackTargeted);
    }
}
