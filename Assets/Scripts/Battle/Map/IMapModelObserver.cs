using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    public interface IMapModelObserver : IModelObserver
    {
        Vector2Range SizeRange { get; }

        Vector3 GetStationPosition(PlayerId owner);
    }
}
