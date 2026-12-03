using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
{
    public interface IAudioDialogShipComponent
    {
        void HandleEnemyDetected();

        void HandleMove(Vector3 position);

        void HandleAttack(Vector3 target);

        void HandleSelection(bool isSelected);
    }
}
