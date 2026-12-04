using IEntity = EmpireAtWar.Battle.Entities.IEntity;
using UnityEngine.Rendering;

namespace EmpireAtWar.Battle.Vision
{
    public interface IRadarComponent
    {
        ObservableList<IEntity> Enemies { get; }
        bool HasEnemy(IEntity entity);
    }
}
