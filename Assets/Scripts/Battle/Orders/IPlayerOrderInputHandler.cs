using UnityEngine;

namespace EmpireAtWar.Battle.Orders
{
    public interface IPlayerOrderInputHandler
    {
        void FinishWaypoints();

        bool CanIssueAttackMove(Vector2 screen);

        bool TryIssueMove(Vector3 worldPoint);
    }
}
