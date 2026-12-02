using UnityEngine;

namespace EmpireAtWar.Components.Ship.Audio
{
    public interface IAudioDialogShipComponent
    {
        void HandleEnemyDetected();

        void HandleMove(Vector3 position);

        void HandleAttack(Vector3 target);

        void HandleSelection(bool isSelected);
    }
}
