using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Services.Networking
{
    /// <summary>Online client: attack data whose hits never damage (see <see cref="ReplicaHealthFacade"/>).</summary>
    public sealed class ClientAttackDataFactory : ITargetGroupFactory
    {
        public TargetGroup ConstructData(IEntity entity, HardPointType hardPointType = HardPointType.Any) =>
            new TargetGroup(entity.HealthModel, ReplicaHealthFacade.Instance, hardPointType, entity);

        public TargetGroup ConstructHardPointData(IEntity entity, int hardPointId) =>
            new TargetGroup(entity.HealthModel, ReplicaHealthFacade.Instance,
                entity.GetFacade<IHardPointsFacade>().HardPoints[hardPointId], entity);
    }
}
