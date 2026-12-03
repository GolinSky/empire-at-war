using System;

namespace EmpireAtWar.Platform.Input
{
    public interface ICancelInput
    {
        event Action CancelPressed;
    }
}
