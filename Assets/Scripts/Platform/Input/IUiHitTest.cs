using UnityEngine;

namespace EmpireAtWar.Platform.Input
{
    public interface IUiHitTest
    {
        bool IsOverUi(Vector2 screenPosition);
    }
}
