using UnityEngine;

namespace EmpireAtWar.Battle.Orders
{
    public interface ISelectionComponent
    {
        Vector3 WorldPosition { get; }

        void SetActive(bool isActive);
    }
}
