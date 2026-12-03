using UnityEngine;

namespace EmpireAtWar.Ui.Hud.Map
{
    public interface IMiniMapPresenter
    {
        void MoveCamera(Vector3 worldPoint);
        void OrderMove(Vector3 worldPoint);
    }
}
