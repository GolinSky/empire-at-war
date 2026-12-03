namespace EmpireAtWar.Battle.Entities
{
    /// <summary>Instantly destroys the entity. Used by cheats.</summary>
    public interface IDestroyFacade : IEntityFacade
    {
        void Destroy();
    }
}
