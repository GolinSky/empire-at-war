using UnityEngine;

namespace EmpireAtWar.Battle.Orders
{
    public interface ISelectionPositionProvider
    {
        Vector3 WorldPosition { get; }
    }
}
