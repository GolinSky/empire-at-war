namespace EmpireAtWar.Battle.Entities
{
    /// <summary>Online client: the host reported this entity's death; play it locally. Not used by gameplay.</summary>
    public interface IDeathReplicaFacade : IEntityFacade
    {
        void Die();
    }
}
