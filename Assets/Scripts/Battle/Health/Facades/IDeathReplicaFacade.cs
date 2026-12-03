using EmpireAtWar.Battle.Entities;
namespace EmpireAtWar.Battle.Health
{
    /// <summary>Online client: the host reported this entity's death; play it locally. Not used by gameplay.</summary>
    public interface IDeathReplicaFacade : IEntityFacade
    {
        void Die();
    }
}
