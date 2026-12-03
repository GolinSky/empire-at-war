using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Mvc;
using UnityEngine.Rendering;

namespace EmpireAtWar.Battle.Vision
{
    public interface IRadarModelObserver : IModelObserver
    {
        float Range { get; }
        float Delay { get; }
        ObservableList<IEntity> Enemies { get; }
    }
}
