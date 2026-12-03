using EmpireAtWar.Battle.Economy;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EmpireAtWar.Ui.Hud.Economy
{
    public interface ISpawnShipUi
    {
        UnitRequest Request { get; }

        void SetUnitCount(int count);

        void Activate(bool isActive);

        void Init(IReinforcementVisitor reinforcementVisitor, UnitRequest request, ScrollRect scrollRect);
    }
}
