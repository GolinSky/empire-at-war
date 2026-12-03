using EmpireAtWar.Components.Ship.Health;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;
using EmpireAtWar.Models.Health;

namespace EmpireAtWar.Components.AttackComponent
{
    public interface ITargetGroupFactory
    {
        TargetGroup ConstructData(IEntity entity, HardPointType hardPointType = HardPointType.Any);

        TargetGroup ConstructHardPointData(IEntity entity, int hardPointId);
    }
    public class TargetGroupFactory: ITargetGroupFactory
    {
        public TargetGroup ConstructData(IEntity entity, HardPointType hardPointType = HardPointType.Any)
        {
            return new TargetGroup(
                entity.HealthModel,
                entity.GetFacade<IDamageableFacade>(),
                hardPointType, entity);
        }

        public TargetGroup ConstructHardPointData(IEntity entity, int hardPointId)
        {
            return new TargetGroup(
                entity.HealthModel,
                entity.GetFacade<IDamageableFacade>(),
                entity.GetFacade<IHardPointsFacade>().HardPoints[hardPointId], entity);
        }
    }
}
