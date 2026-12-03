using EmpireAtWar.Battle.Entities;
namespace EmpireAtWar.Battle.Health
{
    /// <summary>Instantly destroys the entity. Used by cheats.</summary>
    public interface IDestroyFacade : IEntityFacade
    {
        void Destroy();
    }
}
