using System;

namespace EmpireAtWar.Battle.Orders
{
    public interface IUnitOrderInput
    {
        event Action QueueWaypointReleased;

        bool IsQueueWaypointHeld { get; }
    }
}
