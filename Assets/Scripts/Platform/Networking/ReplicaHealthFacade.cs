using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Platform.Networking
{
    /// <summary>Online client: weapons still fire for the visuals, but damage is the host's; health arrives replicated.</summary>
    public sealed class ReplicaHealthFacade : IDamageableFacade
    {
        public static readonly ReplicaHealthFacade Instance = new ReplicaHealthFacade();

        public void ApplyDamage(float damage, DamageType damageType, int id)
        {
        }
    }
}
