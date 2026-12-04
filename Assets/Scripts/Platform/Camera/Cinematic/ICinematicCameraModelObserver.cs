using System;

namespace EmpireAtWar.Platform.Camera.Cinematic
{
    public interface ICinematicCameraModelObserver
    {
        bool IsActive { get; }
        event Action<bool> ActiveChanged;
    }
}
