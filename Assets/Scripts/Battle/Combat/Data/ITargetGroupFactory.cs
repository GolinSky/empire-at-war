using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Combat
{
    public interface ITargetGroupFactory
    {
        TargetGroup ConstructData(IEntity entity, HardPointType hardPointType = HardPointType.Any);

        TargetGroup ConstructHardPointData(IEntity entity, int hardPointId);
    }
}
