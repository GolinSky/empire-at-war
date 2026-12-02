using UnityEngine;

namespace EmpireAtWar.Ui.Base
{
    public interface IUiPlacement
    {
        Transform GetParent(UiSlot slot);
        Transform ContextualSlot { get; }
        UiContentLayout FactionLayout { get; }
    }
}
