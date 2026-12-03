using System;

namespace EmpireAtWar.Platform.Input
{
    public interface IControlGroupInput
    {
        event Action<int, bool> SlotRequested;
        bool IsPreviewHeld { get; }
    }
}
